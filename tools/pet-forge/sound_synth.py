"""Clean-room procedural DSP WAV sound synthesizer for MyCursorPet skins.

Emits the full 12 canonical cue files defined in packages/core-spec/schemas/manifest.schema.json:
  voice, left_paw, right_paw, both_paws, purr_turn, spin_fall,
  roll, sleep, wake_up, drag_toy, loading, step

All 7 built-in species banks are 100% clean-room original synthesis (additive formant-shaped
harmonics, resonant filtered noise, FM/AM envelopes) outputting 44.1 kHz, 16-bit mono PCM WAV:
- snowball : Fluffy Boss Bunny (energetic squeak-roar, karate boops, carrot crunch, dumbbell chime)
- mochi-cat: Sweet Calico Kitten (melodic high meow, gentle 26 Hz kitten purr, collar bell)
- muc      : Playful Ink-Black Cat (warm alto inquisitive meow, deep 92 Hz velvet purr, brass bell ball)
- com      : Soft Lop-Eared Bunny (dainty double nose-squeak, authentic rabbit hind-foot thump, tooth-purr, clover nibble)
- que      : Lively Red Fox (bright double fox yips, playful 5-syllable gekkering chortle, alert yip, woodland sigh)
- khoai    : Warm Bear Cub (low-chest bear cub grunt-rumble, cozy bear-cub humming, chunky paw thuds, kalimba chime)
- dau      : Playful Puppy (bright double arf-woof bark, joyful panting + play-yip, soft puppy snuffle sleep, squeaky toy)

Acoustic guarantees:
- Smooth raised-cosine attack/release envelopes + 64-sample zero-edge taper (0 start/end clicks)
- DC removal + peak normalization strictly below 0 dBFS (0 clipping)
- Distinct per-species vocalizations and SHA-256 signatures across all 7 banks.
"""

from __future__ import annotations

import math
import struct
import wave
from pathlib import Path
from typing import Callable

import numpy as np

SAMPLE_RATE = 44100


# ---------------------------------------------------------------------------
# Clean-Room DSP Primitives
# ---------------------------------------------------------------------------


def _fade_envelope(n: int, attack_ms: float = 12.0, release_ms: float = 22.0) -> np.ndarray:
    env = np.ones(n, dtype=np.float64)
    a = min(n // 2, max(1, int(SAMPLE_RATE * attack_ms / 1000.0)))
    r = min(n // 2, max(1, int(SAMPLE_RATE * release_ms / 1000.0)))
    env[:a] *= 0.5 * (1.0 - np.cos(math.pi * np.linspace(0.0, 1.0, a)))
    env[-r:] *= 0.5 * (1.0 + np.cos(math.pi * np.linspace(0.0, 1.0, r)))
    env[0] = 0.0
    env[-1] = 0.0
    return env


def _soft_lowpass(signal: np.ndarray, kernel_size: int = 9) -> np.ndarray:
    if kernel_size <= 1 or signal.size < kernel_size:
        return signal
    w = np.hanning(kernel_size + 2)[1:-1]
    w /= np.sum(w)
    return np.convolve(signal, w, mode="same")


def _bandpass_noise(n: int, f_lo: float, f_hi: float, seed: int) -> np.ndarray:
    """Deterministic zero-phase smooth bandpass noise burst via pure-NumPy spectral shaping."""
    if n <= 0:
        return np.zeros(0, dtype=np.float64)
    rng = np.random.default_rng(seed)
    x = rng.standard_normal(n)
    freqs = np.fft.rfftfreq(n, d=1.0 / SAMPLE_RATE)
    trans = max(40.0, (f_hi - f_lo) * 0.18)
    lo_w = np.clip((freqs - (f_lo - trans)) / max(trans, 1.0), 0.0, 1.0)
    hi_w = np.clip(((f_hi + trans) - freqs) / max(trans, 1.0), 0.0, 1.0)
    w = 0.5 * (1.0 - np.cos(math.pi * lo_w)) * 0.5 * (1.0 - np.cos(math.pi * hi_w))
    return np.fft.irfft(np.fft.rfft(x) * w, n=n)


def _synth_formant_harmonics(
    f0_hz: np.ndarray,
    formants: list[tuple[np.ndarray | float, float, float]],
    *,
    max_harmonics: int = 14,
    rolloff: float = 0.85,
) -> np.ndarray:
    """Additive phase-continuous harmonic voice shaped by time-varying Lorentzian vocal formants."""
    n = f0_hz.size
    phase = 2.0 * math.pi * np.cumsum(f0_hz) / SAMPLE_RATE
    sig = np.zeros(n, dtype=np.float64)
    nyq = SAMPLE_RATE * 0.45
    for k in range(1, max_harmonics + 1):
        fk = k * f0_hz
        mask = fk < nyq
        if not np.any(mask):
            break
        base_amp = (1.0 / (k**rolloff)) * mask
        gain = np.zeros(n, dtype=np.float64)
        for fc, bw, fg in formants:
            gain += fg / np.sqrt(1.0 + ((fk - fc) / (0.5 * bw)) ** 2)
        sig += base_amp * gain * np.sin(k * phase)
    return sig


def _normalize(signal: np.ndarray, target_peak: float = 0.70) -> np.ndarray:
    sig = signal.astype(np.float64) - float(np.mean(signal))
    peak = float(np.max(np.abs(sig)))
    if peak > 1e-6:
        sig = sig * (target_peak / peak)
    edge = min(64, sig.size // 4)
    if edge > 1:
        sig[:edge] *= np.linspace(0.0, 1.0, edge)
        sig[-edge:] *= np.linspace(1.0, 0.0, edge)
    return np.clip(sig, -0.98, 0.98)


def _write_wav(samples: np.ndarray, dest: Path, target_peak: float = 0.70) -> Path:
    dest.parent.mkdir(parents=True, exist_ok=True)
    norm = _normalize(samples, target_peak=target_peak)
    pcm = np.round(norm * 32767.0).astype("<i2")
    with wave.open(str(dest), "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SAMPLE_RATE)
        wf.writeframes(pcm.tobytes())
    return dest


def _synth_chirp(
    dur_s: float,
    f0: float,
    f1: float,
    vibrato_hz: float = 0.0,
    vibrato_depth: float = 0.0,
    attack_ms: float = 10.0,
    release_ms: float = 26.0,
) -> np.ndarray:
    n = int(SAMPLE_RATE * dur_s)
    t = np.linspace(0.0, dur_s, n, endpoint=False)
    freq = f0 + (f1 - f0) * (t / max(dur_s, 1e-6))
    if vibrato_hz > 0:
        freq = freq + vibrato_depth * np.sin(2.0 * math.pi * vibrato_hz * t)
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    sig = np.sin(phase) + 0.24 * np.sin(2.0 * phase) + 0.07 * np.sin(3.0 * phase)
    return sig * _fade_envelope(n, attack_ms=attack_ms, release_ms=release_ms)


def _gap(dur_s: float) -> np.ndarray:
    return np.zeros(int(SAMPLE_RATE * dur_s), dtype=np.float64)


# ---------------------------------------------------------------------------
# 1. Snowball (Fluffy Boss Bunny)
# ---------------------------------------------------------------------------


def _sb_voice() -> np.ndarray:
    # Expressive cute-meets-boss bunny squeak-roar ("FLUFF-Y!")
    s1 = _synth_chirp(0.11, 760.0, 1220.0, vibrato_hz=18.0, vibrato_depth=22.0)
    s2 = _synth_chirp(0.18, 940.0, 620.0, vibrato_hz=32.0, vibrato_depth=36.0)
    return _soft_lowpass(np.concatenate([s1, _gap(0.03), s2]), kernel_size=7)


def _sb_left_paw() -> np.ndarray:
    dur = 0.11
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 390.0 * np.exp(-t * 28.0) + 130.0
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    pop = np.sin(phase) * np.exp(-t * 30.0)
    puff = _bandpass_noise(n, 400.0, 2400.0, 42) * np.exp(-t * 55.0) * 0.22
    return (pop + puff) * _fade_envelope(n, 4.0, 18.0)


def _sb_right_paw() -> np.ndarray:
    dur = 0.11
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 470.0 * np.exp(-t * 30.0) + 165.0
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    pop = np.sin(phase) * np.exp(-t * 30.0)
    puff = _bandpass_noise(n, 500.0, 2800.0, 43) * np.exp(-t * 52.0) * 0.20
    return (pop + puff) * _fade_envelope(n, 4.0, 18.0)


def _sb_both_paws() -> np.ndarray:
    dur = 0.26
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    thump_f = 240.0 * np.exp(-t * 22.0) + 85.0
    thump = np.sin(2.0 * math.pi * np.cumsum(thump_f) / SAMPLE_RATE) * np.exp(-t * 14.0)
    growl_f = 310.0 + 70.0 * np.exp(-t * 10.0)
    growl_p = 2.0 * math.pi * np.cumsum(growl_f) / SAMPLE_RATE
    growl_mod = 1.0 + 0.32 * np.sin(2.0 * math.pi * 40.0 * t)
    growl = (np.sin(growl_p) + 0.35 * np.sin(2.0 * growl_p)) * growl_mod * 0.45
    return _soft_lowpass((thump + growl) * _fade_envelope(n, 8.0, 40.0), kernel_size=9)


def _sb_purr_turn() -> np.ndarray:
    a = _synth_chirp(0.11, 660.0, 880.0, vibrato_hz=20.0, vibrato_depth=18.0)
    b = _synth_chirp(0.11, 880.0, 1175.0, vibrato_hz=22.0, vibrato_depth=22.0)
    c = _synth_chirp(0.14, 1046.0, 1318.0, vibrato_hz=18.0, vibrato_depth=16.0)
    return _soft_lowpass(np.concatenate([a, _gap(0.02), b, _gap(0.02), c]), kernel_size=7)


def _sb_spin_fall() -> np.ndarray:
    dur = 0.36
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 600.0 - 220.0 * (t / dur) + 105.0 * np.sin(2.0 * math.pi * 15.0 * t)
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    wobble = (np.sin(phase) + 0.16 * np.sin(2.0 * phase)) * _fade_envelope(n, 14.0, 42.0)
    return _soft_lowpass(wobble, kernel_size=7)


def _sb_roll() -> np.ndarray:
    dur = 0.18
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 240.0 + 220.0 * np.sin(math.pi * t / dur)
    swish = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * 0.6
    air = _bandpass_noise(n, 250.0, 1800.0, 77) * 0.35
    return _soft_lowpass((swish + air) * _fade_envelope(n, 18.0, 32.0), kernel_size=11)


def _sb_sleep() -> np.ndarray:
    dur = 0.42
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 330.0 - 75.0 * np.sin(math.pi * t / dur)
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    sig = (np.sin(phase) + 0.12 * np.sin(2.0 * phase)) * 0.65
    return _soft_lowpass(sig * _fade_envelope(n, 60.0, 90.0), kernel_size=11)


def _sb_wake_up() -> np.ndarray:
    dur = 0.20
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 340.0 + 580.0 * (1.0 - np.exp(-t * 16.0))
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    sig = (np.sin(phase) + 0.2 * np.sin(2.0 * phase)) * _fade_envelope(n, 8.0, 34.0)
    return _soft_lowpass(sig, kernel_size=7)


def _sb_drag_toy() -> np.ndarray:
    # Crisp 2-bite carrot crunch
    def bite(dur_s: float, seed: int) -> np.ndarray:
        n = int(SAMPLE_RATE * dur_s)
        t = np.linspace(0.0, dur_s, n, endpoint=False)
        crisp = _bandpass_noise(n, 900.0, 5200.0, seed)
        body = np.sin(2.0 * math.pi * 430.0 * t) * 0.22
        return (crisp * 0.85 + body) * np.exp(-t * 24.0) * _fade_envelope(n, 4.0, 18.0)

    return np.concatenate([bite(0.09, 2026), _gap(0.055), bite(0.11, 2027)])


def _sb_loading() -> np.ndarray:
    s1 = _synth_chirp(0.09, 523.0, 659.0)
    s2 = _synth_chirp(0.14, 784.0, 1046.5)
    return _soft_lowpass(np.concatenate([s1 * 0.72, s2]), kernel_size=5)


def _sb_step() -> np.ndarray:
    dur = 0.08
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 260.0 + 180.0 * (1.0 - np.exp(-t * 26.0))
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    sig = np.sin(phase) * np.exp(-t * 28.0)
    return sig * _fade_envelope(n, 5.0, 16.0)


# ---------------------------------------------------------------------------
# 2. Mochi-Cat (Sweet Calico Kitten)
# ---------------------------------------------------------------------------


def _mc_voice() -> np.ndarray:
    # Sweet melodic calico kitten meow with /i/ -> /a/ -> /u/ formant glide
    dur = 0.32
    n = int(SAMPLE_RATE * dur)
    u = np.linspace(0.0, 1.0, n, endpoint=False)
    f0 = 610.0 + 280.0 * np.sin(math.pi * (u**0.70)) - 135.0 * u
    f1 = 720.0 + 260.0 * np.sin(math.pi * u) - 180.0 * u
    f2 = 2250.0 - 950.0 * u
    sig = _synth_formant_harmonics(f0, [(f1, 260.0, 1.0), (f2, 420.0, 0.55)], max_harmonics=10, rolloff=0.95)
    return _soft_lowpass(sig * _fade_envelope(n, 18.0, 52.0), kernel_size=7)


def _mc_left_paw() -> np.ndarray:
    dur = 0.095
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 440.0 * np.exp(-t * 32.0) + 150.0
    pop = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * np.exp(-t * 34.0)
    swish = _bandpass_noise(n, 900.0, 3600.0, 101) * np.exp(-t * 48.0) * 0.25
    return (pop * 0.8 + swish) * _fade_envelope(n, 4.0, 16.0)


def _mc_right_paw() -> np.ndarray:
    dur = 0.095
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 510.0 * np.exp(-t * 34.0) + 185.0
    pop = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * np.exp(-t * 34.0)
    swish = _bandpass_noise(n, 1100.0, 4200.0, 102) * np.exp(-t * 48.0) * 0.24
    return (pop * 0.8 + swish) * _fade_envelope(n, 4.0, 16.0)


def _mc_double_swipe() -> np.ndarray:
    return np.concatenate([_mc_left_paw(), _gap(0.038), _mc_right_paw()])


def _mc_purr() -> np.ndarray:
    dur = 0.42
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    carrier = np.sin(2.0 * math.pi * 118.0 * t) + 0.42 * np.sin(2.0 * math.pi * 236.0 * t)
    mod = 0.55 + 0.45 * np.sin(2.0 * math.pi * 26.0 * t)
    return _soft_lowpass(carrier * mod * _fade_envelope(n, 48.0, 68.0), kernel_size=15)


def _mc_sleep() -> np.ndarray:
    dur = 0.48
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    carrier = np.sin(2.0 * math.pi * 108.0 * t) + 0.35 * np.sin(2.0 * math.pi * 216.0 * t)
    mod = 0.52 + 0.48 * np.sin(2.0 * math.pi * 24.5 * t)
    swell = 0.65 + 0.35 * np.sin(math.pi * t / dur)
    return _soft_lowpass(carrier * mod * swell * _fade_envelope(n, 65.0, 90.0), kernel_size=15)


def _mc_bell() -> np.ndarray:
    dur = 0.24
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    sig = (
        np.sin(2.0 * math.pi * 1318.5 * t)
        + 0.45 * np.sin(2.0 * math.pi * 1975.5 * t)
        + 0.25 * np.sin(2.0 * math.pi * 2637.0 * t)
    ) * np.exp(-t * 14.0)
    return _soft_lowpass(sig * _fade_envelope(n, 4.0, 35.0), kernel_size=5)


def _mc_loading() -> np.ndarray:
    b1 = _mc_bell()[: int(SAMPLE_RATE * 0.11)] * _fade_envelope(int(SAMPLE_RATE * 0.11), 3.0, 24.0)
    dur2 = 0.16
    n2 = int(SAMPLE_RATE * dur2)
    t2 = np.linspace(0.0, dur2, n2, endpoint=False)
    b2 = (
        np.sin(2.0 * math.pi * 1568.0 * t2)
        + 0.42 * np.sin(2.0 * math.pi * 2349.3 * t2)
        + 0.20 * np.sin(2.0 * math.pi * 3136.0 * t2)
    ) * np.exp(-t2 * 13.0) * _fade_envelope(n2, 4.0, 30.0)
    return _soft_lowpass(np.concatenate([b1, _gap(0.025), b2]), kernel_size=5)


def _mc_wake_trill() -> np.ndarray:
    return _soft_lowpass(_synth_chirp(0.22, 460.0, 860.0, vibrato_hz=28.0, vibrato_depth=45.0), kernel_size=7)


def _mc_roll() -> np.ndarray:
    dur = 0.19
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 290.0 + 240.0 * np.sin(math.pi * t / dur)
    swish = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * 0.55
    air = _bandpass_noise(n, 450.0, 2400.0, 108) * 0.30
    return _soft_lowpass((swish + air) * _fade_envelope(n, 16.0, 34.0), kernel_size=9)


def _mc_spin_fall() -> np.ndarray:
    dur = 0.34
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 660.0 - 250.0 * (t / dur) + 95.0 * np.sin(2.0 * math.pi * 16.0 * t)
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    wobble = (np.sin(phase) + 0.18 * np.sin(2.0 * phase)) * _fade_envelope(n, 12.0, 42.0)
    return _soft_lowpass(wobble, kernel_size=7)


def _mc_step() -> np.ndarray:
    dur = 0.072
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 310.0 + 160.0 * (1.0 - np.exp(-t * 32.0))
    sig = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * np.exp(-t * 32.0)
    return sig * _fade_envelope(n, 4.0, 15.0)


# ---------------------------------------------------------------------------
# 3. Muc (Playful Ink-Black Cat — warm alto voice, velvet purr, brass bell)
# ---------------------------------------------------------------------------


def _muc_voice() -> np.ndarray:
    # Playful inquisitive ink-black cat "mrr-ow?" (lower alto with brief onset trill & curious tail rise)
    dur = 0.34
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    u = t / dur
    trill = 22.0 * np.sin(2.0 * math.pi * 30.0 * t) * np.exp(-u * 6.0)
    f0 = 420.0 + 250.0 * np.sin(math.pi * (u**0.78)) - 95.0 * u + 75.0 * np.clip((u - 0.72) / 0.28, 0.0, 1.0) + trill
    f1 = 560.0 + 310.0 * np.sin(math.pi * u) - 120.0 * u
    f2 = 1850.0 - 780.0 * u
    sig = _synth_formant_harmonics(f0, [(f1, 240.0, 1.0), (f2, 380.0, 0.62)], max_harmonics=12, rolloff=0.85)
    return _soft_lowpass(sig * _fade_envelope(n, 16.0, 48.0), kernel_size=7)


def _muc_left_paw() -> np.ndarray:
    dur = 0.10
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 320.0 * np.exp(-t * 28.0) + 115.0
    thump = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * np.exp(-t * 30.0)
    whoosh = _bandpass_noise(n, 700.0, 3200.0, 301) * np.exp(-t * 42.0) * 0.32
    return (thump * 0.75 + whoosh) * _fade_envelope(n, 4.0, 18.0)


def _muc_right_paw() -> np.ndarray:
    dur = 0.10
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 385.0 * np.exp(-t * 30.0) + 140.0
    thump = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * np.exp(-t * 30.0)
    whoosh = _bandpass_noise(n, 850.0, 3600.0, 302) * np.exp(-t * 44.0) * 0.30
    return (thump * 0.75 + whoosh) * _fade_envelope(n, 4.0, 18.0)


def _muc_both_paws() -> np.ndarray:
    return np.concatenate([_muc_left_paw(), _gap(0.032), _muc_right_paw(), _gap(0.015), _synth_chirp(0.09, 480.0, 340.0, attack_ms=6.0, release_ms=20.0) * 0.45])


def _muc_purr_turn() -> np.ndarray:
    # Deep velvet black-cat purr + affectionate rising "mrrp!"
    dur = 0.44
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    purr = (np.sin(2.0 * math.pi * 92.0 * t) + 0.48 * np.sin(2.0 * math.pi * 184.0 * t) + 0.18 * np.sin(2.0 * math.pi * 276.0 * t))
    mod = 0.48 + 0.52 * np.sin(2.0 * math.pi * 23.0 * t)
    chirp_env = np.exp(-((t - 0.31) / 0.055) ** 2)
    chirp_f = 370.0 + 310.0 * np.clip((t - 0.22) / 0.16, 0.0, 1.0)
    chirp = np.sin(2.0 * math.pi * np.cumsum(chirp_f) / SAMPLE_RATE) * chirp_env * 0.55
    return _soft_lowpass((purr * mod * 0.78 + chirp) * _fade_envelope(n, 40.0, 62.0), kernel_size=13)


def _muc_sleep() -> np.ndarray:
    dur = 0.50
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    carrier = np.sin(2.0 * math.pi * 86.0 * t) + 0.44 * np.sin(2.0 * math.pi * 172.0 * t)
    mod = 0.45 + 0.55 * np.sin(2.0 * math.pi * 21.5 * t)
    breath = 0.55 + 0.45 * np.sin(math.pi * t / dur)
    return _soft_lowpass(carrier * mod * breath * _fade_envelope(n, 70.0, 95.0), kernel_size=17)


def _muc_wake_up() -> np.ndarray:
    # Perky inquisitive "prrrt!" rising trill
    dur = 0.24
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    u = t / dur
    f0 = 365.0 + 395.0 * (u**0.85) + 42.0 * np.sin(2.0 * math.pi * 34.0 * t)
    sig = _synth_formant_harmonics(f0, [(680.0 + 220.0 * u, 260.0, 1.0), (1900.0, 420.0, 0.5)], max_harmonics=9)
    return _soft_lowpass(sig * _fade_envelope(n, 10.0, 32.0), kernel_size=7)


def _muc_bell_ball() -> np.ndarray:
    # Bright double-jingle brass cat-toy bell (inharmonic metallic modes)
    def ring(dur_s: float, base_hz: float) -> np.ndarray:
        n = int(SAMPLE_RATE * dur_s)
        t = np.linspace(0.0, dur_s, n, endpoint=False)
        sig = (
            np.sin(2.0 * math.pi * base_hz * t) * np.exp(-t * 14.0)
            + 0.55 * np.sin(2.0 * math.pi * (base_hz * 1.52) * t) * np.exp(-t * 18.0)
            + 0.34 * np.sin(2.0 * math.pi * (base_hz * 2.24) * t) * np.exp(-t * 23.0)
            + 0.18 * np.sin(2.0 * math.pi * (base_hz * 3.01) * t) * np.exp(-t * 28.0)
        )
        return sig * _fade_envelope(n, 3.0, 26.0)

    return np.concatenate([ring(0.11, 1480.0), _gap(0.03), ring(0.15, 1660.0)])


def _muc_loading() -> np.ndarray:
    def tap(dur_s: float, base_hz: float) -> np.ndarray:
        n = int(SAMPLE_RATE * dur_s)
        t = np.linspace(0.0, dur_s, n, endpoint=False)
        sig = (np.sin(2.0 * math.pi * base_hz * t) + 0.45 * np.sin(2.0 * math.pi * base_hz * 1.51 * t)) * np.exp(-t * 20.0)
        return sig * _fade_envelope(n, 3.0, 20.0)

    return np.concatenate([tap(0.085, 1396.9), _gap(0.02), tap(0.085, 1568.0), _gap(0.02), tap(0.11, 1864.7)])


def _muc_roll() -> np.ndarray:
    dur = 0.20
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 210.0 + 195.0 * np.sin(math.pi * t / dur)
    swish = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * 0.55
    air = _bandpass_noise(n, 320.0, 1700.0, 309) * 0.36
    return _soft_lowpass((swish + air) * _fade_envelope(n, 16.0, 34.0), kernel_size=11)


def _muc_spin_fall() -> np.ndarray:
    dur = 0.36
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 510.0 - 210.0 * (t / dur) + 88.0 * np.sin(2.0 * math.pi * 13.5 * t)
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    wobble = (np.sin(phase) + 0.24 * np.sin(2.0 * phase)) * _fade_envelope(n, 14.0, 44.0)
    return _soft_lowpass(wobble, kernel_size=9)


def _muc_step() -> np.ndarray:
    dur = 0.075
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 220.0 + 115.0 * (1.0 - np.exp(-t * 28.0))
    sig = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * np.exp(-t * 30.0)
    return sig * _fade_envelope(n, 4.0, 15.0)


# ---------------------------------------------------------------------------
# 4. Com (Soft Lop-Eared Brown Bunny — delicate squeaks, authentic thumps, tooth-purr)
# ---------------------------------------------------------------------------


def _com_voice() -> np.ndarray:
    # Dainty soft lop-bunny double nose-squeak ("peep-eep!") — gentle & sweet, totally distinct from Snowball
    def squeak(dur_s: float, f_start: float, f_peak: float, f_end: float, seed: int) -> np.ndarray:
        n = int(SAMPLE_RATE * dur_s)
        u = np.linspace(0.0, 1.0, n, endpoint=False)
        f0 = f_start + (f_peak - f_start) * np.sin(math.pi * (u**0.75)) + (f_end - f_start) * (u**1.4) * 0.35
        tone = _synth_formant_harmonics(f0, [(1250.0, 320.0, 1.0), (2600.0, 520.0, 0.38)], max_harmonics=6, rolloff=1.3)
        breath = _bandpass_noise(n, 1400.0, 4200.0, seed) * np.exp(-u * 6.0) * 0.14
        return (tone + breath) * _fade_envelope(n, 9.0, 22.0)

    return _soft_lowpass(np.concatenate([squeak(0.095, 920.0, 1340.0, 1080.0, 401), _gap(0.045), squeak(0.11, 1040.0, 1420.0, 890.0, 402)]), kernel_size=5)


def _com_thump(f_hi: float, f_lo: float, dur_s: float, seed: int) -> np.ndarray:
    # Authentic muffled rabbit foot thump (resonant wooden-floor low impulse + soft fur brush)
    n = int(SAMPLE_RATE * dur_s)
    t = np.linspace(0.0, dur_s, n, endpoint=False)
    freq = f_lo + (f_hi - f_lo) * np.exp(-t * 38.0)
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    body = (np.sin(phase) + 0.28 * np.sin(2.0 * phase)) * np.exp(-t * 24.0)
    brush = _bandpass_noise(n, 180.0, 1200.0, seed) * np.exp(-t * 48.0) * 0.28
    return _soft_lowpass((body + brush) * _fade_envelope(n, 3.0, 22.0), kernel_size=9)


def _com_left_paw() -> np.ndarray:
    return _com_thump(210.0, 78.0, 0.115, 411)


def _com_right_paw() -> np.ndarray:
    return _com_thump(245.0, 92.0, 0.115, 412)


def _com_both_paws() -> np.ndarray:
    # Classic bunny double-foot thump ("thump-THUMP!")
    t1 = _com_thump(185.0, 68.0, 0.105, 413) * 0.78
    t2 = _com_thump(165.0, 56.0, 0.155, 414)
    return np.concatenate([t1, _gap(0.038), t2])


def _com_purr_turn() -> np.ndarray:
    # Authentic rabbit tooth-purr (gentle soft wooden tooth-chatter + warm contented rising hum)
    dur = 0.38
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    u = t / dur
    # Gentle soft 28 Hz rhythmic tooth clicks
    pulse = np.maximum(0.0, np.sin(2.0 * math.pi * 28.0 * t)) ** 6
    chatter = _bandpass_noise(n, 1400.0, 3600.0, 420) * pulse * 0.55
    hum_f = 470.0 + 165.0 * np.sin(math.pi * u)
    hum = np.sin(2.0 * math.pi * np.cumsum(hum_f) / SAMPLE_RATE) * (0.45 + 0.25 * np.sin(2.0 * math.pi * 14.0 * t))
    return _soft_lowpass((chatter + hum * 0.72) * _fade_envelope(n, 24.0, 45.0), kernel_size=7)


def _com_sleep() -> np.ndarray:
    # Ultra-soft bunny nose-sniffle + gentle warm sigh
    dur = 0.44
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    u = t / dur
    sniff = _bandpass_noise(n, 700.0, 2400.0, 425) * (np.exp(-((u - 0.18) / 0.06) ** 2) + 0.7 * np.exp(-((u - 0.34) / 0.05) ** 2)) * 0.35
    sigh_f = 285.0 - 55.0 * u
    sigh = np.sin(2.0 * math.pi * np.cumsum(sigh_f) / SAMPLE_RATE) * np.exp(-((u - 0.65) / 0.24) ** 2) * 0.75
    return _soft_lowpass((sniff + sigh) * _fade_envelope(n, 35.0, 75.0), kernel_size=11)


def _com_wake_up() -> np.ndarray:
    # Nimble soft hop-squeak
    hop = _com_thump(190.0, 82.0, 0.075, 430) * 0.55
    pip = _synth_chirp(0.13, 620.0, 1180.0, vibrato_hz=16.0, vibrato_depth=18.0, attack_ms=8.0, release_ms=26.0)
    return _soft_lowpass(np.concatenate([hop, _gap(0.015), pip]), kernel_size=7)


def _com_drag_toy() -> np.ndarray:
    # Delicate 3-nibble clover/herb munch (crisp light treble nibbles)
    def nibble(dur_s: float, seed: int) -> np.ndarray:
        n = int(SAMPLE_RATE * dur_s)
        t = np.linspace(0.0, dur_s, n, endpoint=False)
        crisp = _bandpass_noise(n, 1800.0, 6800.0, seed) * np.exp(-t * 38.0)
        pop = np.sin(2.0 * math.pi * 620.0 * t) * np.exp(-t * 42.0) * 0.18
        return (crisp * 0.9 + pop) * _fade_envelope(n, 3.0, 14.0)

    return np.concatenate([nibble(0.065, 441), _gap(0.03), nibble(0.06, 442), _gap(0.03), nibble(0.075, 443)])


def _com_loading() -> np.ndarray:
    # Cozy earthy wooden-marimba 3-note hop motif
    def note(freq_hz: float, dur_s: float) -> np.ndarray:
        n = int(SAMPLE_RATE * dur_s)
        t = np.linspace(0.0, dur_s, n, endpoint=False)
        sig = (np.sin(2.0 * math.pi * freq_hz * t) + 0.18 * np.sin(2.0 * math.pi * 3.98 * freq_hz * t) * np.exp(-t * 36.0)) * np.exp(-t * 16.0)
        return sig * _fade_envelope(n, 3.0, 22.0)

    return np.concatenate([note(587.3, 0.085), _gap(0.018), note(740.0, 0.085), _gap(0.018), note(880.0, 0.115)])


def _com_roll() -> np.ndarray:
    dur = 0.19
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 185.0 + 160.0 * np.sin(math.pi * t / dur)
    swish = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * 0.5
    rustle = _bandpass_noise(n, 500.0, 2600.0, 450) * 0.42
    return _soft_lowpass((swish + rustle) * _fade_envelope(n, 18.0, 34.0), kernel_size=11)


def _com_spin_fall() -> np.ndarray:
    dur = 0.34
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 720.0 - 290.0 * (t / dur) + 75.0 * np.sin(2.0 * math.pi * 17.5 * t)
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    return _soft_lowpass((np.sin(phase) + 0.12 * np.sin(2.0 * phase)) * _fade_envelope(n, 12.0, 40.0), kernel_size=7)


def _com_step() -> np.ndarray:
    return _com_thump(230.0, 115.0, 0.072, 460)


# ---------------------------------------------------------------------------
# 5. Que (Lively Red Fox — unmistakable fox yips, gekkering chortles, nimble pounces)
# ---------------------------------------------------------------------------


def _fox_yip_syllable(dur_s: float, f_lo: float, f_hi: float, f_end: float, seed: int) -> np.ndarray:
    """Single crisp staccato red-fox 'YIP!' with bright nasal formant sweep & bark attack."""
    n = int(SAMPLE_RATE * dur_s)
    t = np.linspace(0.0, dur_s, n, endpoint=False)
    u = t / max(dur_s, 1e-6)
    # Sharp upward whip peaking at ~38% then crisp drop
    rise = np.clip(u / 0.38, 0.0, 1.0)
    fall = np.clip((u - 0.38) / 0.62, 0.0, 1.0)
    f0 = f_lo + (f_hi - f_lo) * np.sin(0.5 * math.pi * rise) - (f_hi - f_end) * (fall**1.2)
    f1 = 1050.0 + 380.0 * np.sin(math.pi * u)
    f2 = 2550.0 + 420.0 * np.sin(math.pi * u)
    voice = _synth_formant_harmonics(f0, [(f1, 290.0, 1.0), (f2, 480.0, 0.72)], max_harmonics=10, rolloff=0.72)
    # Slight glottal bark crunch at attack
    attack_rasp = _bandpass_noise(n, 1200.0, 4600.0, seed) * np.exp(-t * 58.0) * 0.32
    shape = np.minimum(1.0, t / 0.008) * np.exp(-np.maximum(0.0, u - 0.32) * 3.8)
    return _soft_lowpass((np.tanh(1.25 * voice) + attack_rasp) * shape * _fade_envelope(n, 4.0, 18.0), kernel_size=5)


def _que_voice() -> np.ndarray:
    # Lively red fox double "YIP-YIP!"
    y1 = _fox_yip_syllable(0.115, 620.0, 1460.0, 940.0, 501)
    y2 = _fox_yip_syllable(0.130, 690.0, 1620.0, 1020.0, 502)
    return np.concatenate([y1, _gap(0.062), y2])


def _que_purr_turn() -> np.ndarray:
    # Playful red-fox gekkering / laughing chortle ("hek-hek-hek-hi-hi!") — zero cat purr!
    parts: list[np.ndarray] = []
    pitches = [(740.0, 1140.0, 620.0), (790.0, 1210.0, 650.0), (830.0, 1280.0, 690.0), (880.0, 1360.0, 760.0), (920.0, 1440.0, 820.0)]
    for idx, (fl, fh, fe) in enumerate(pitches):
        syl = _fox_yip_syllable(0.056, fl, fh, fe, 510 + idx) * (0.82 + 0.04 * idx)
        parts.append(syl)
        if idx < len(pitches) - 1:
            parts.append(_gap(0.024))
    return np.concatenate(parts)


def _que_wake_up() -> np.ndarray:
    # Alert bright single fox "yip!" chirp
    return _fox_yip_syllable(0.15, 540.0, 1420.0, 1080.0, 520)


def _que_sleep() -> np.ndarray:
    # Cozy curled-in-tail fox breathy sigh-murmur (zero cat purr!)
    dur = 0.44
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    u = t / dur
    sigh_air = _bandpass_noise(n, 380.0, 1900.0, 525) * np.sin(math.pi * u) ** 1.4 * 0.42
    murmur_f = 265.0 - 75.0 * u
    murmur = _synth_formant_harmonics(murmur_f, [(520.0, 220.0, 1.0)], max_harmonics=5, rolloff=1.35) * np.sin(math.pi * u) * 0.58
    return _soft_lowpass((sigh_air + murmur) * _fade_envelope(n, 55.0, 85.0), kernel_size=13)


def _que_left_paw() -> np.ndarray:
    dur = 0.088
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 540.0 * np.exp(-t * 38.0) + 195.0
    snap = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * np.exp(-t * 36.0)
    whoosh = _bandpass_noise(n, 1200.0, 4800.0, 531) * np.exp(-t * 54.0) * 0.34
    return (snap * 0.72 + whoosh) * _fade_envelope(n, 3.0, 14.0)


def _que_right_paw() -> np.ndarray:
    dur = 0.088
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 620.0 * np.exp(-t * 40.0) + 230.0
    snap = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * np.exp(-t * 36.0)
    whoosh = _bandpass_noise(n, 1400.0, 5200.0, 532) * np.exp(-t * 54.0) * 0.32
    return (snap * 0.72 + whoosh) * _fade_envelope(n, 3.0, 14.0)


def _que_both_paws() -> np.ndarray:
    # Snappy fox double-pounce + short yip
    return np.concatenate([_que_left_paw(), _gap(0.025), _que_right_paw(), _gap(0.015), _fox_yip_syllable(0.09, 680.0, 1380.0, 860.0, 533) * 0.7])


def _que_drag_toy() -> np.ndarray:
    # Woodland leaf rustle + snappy fox play-squeak
    dur_r = 0.12
    nr = int(SAMPLE_RATE * dur_r)
    rustle = _bandpass_noise(nr, 1600.0, 6200.0, 540) * _fade_envelope(nr, 8.0, 24.0) * 0.65
    squeak = _fox_yip_syllable(0.095, 820.0, 1480.0, 980.0, 541) * 0.75
    return np.concatenate([rustle, _gap(0.018), squeak])


def _que_loading() -> np.ndarray:
    # Nimble staccato fox-trot bright plucks
    def pluck(hz: float, dur_s: float) -> np.ndarray:
        n = int(SAMPLE_RATE * dur_s)
        t = np.linspace(0.0, dur_s, n, endpoint=False)
        sig = (np.sin(2.0 * math.pi * hz * t) + 0.32 * np.sin(2.0 * math.pi * 2.0 * hz * t) * np.exp(-t * 28.0)) * np.exp(-t * 22.0)
        return sig * _fade_envelope(n, 2.5, 16.0)

    return np.concatenate([pluck(659.3, 0.07), _gap(0.015), pluck(880.0, 0.07), _gap(0.015), pluck(1174.7, 0.095)])


def _que_roll() -> np.ndarray:
    dur = 0.175
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 330.0 + 280.0 * np.sin(math.pi * t / dur)
    swish = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * 0.48
    tail_air = _bandpass_noise(n, 900.0, 4200.0, 550) * 0.42
    return _soft_lowpass((swish + tail_air) * _fade_envelope(n, 14.0, 28.0), kernel_size=7)


def _que_spin_fall() -> np.ndarray:
    dur = 0.34
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 860.0 - 390.0 * (t / dur) + 120.0 * np.sin(2.0 * math.pi * 18.0 * t)
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    return _soft_lowpass((np.sin(phase) + 0.22 * np.sin(2.0 * phase)) * _fade_envelope(n, 10.0, 38.0), kernel_size=7)


def _que_step() -> np.ndarray:
    dur = 0.065
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 410.0 * np.exp(-t * 45.0) + 180.0
    click = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * np.exp(-t * 42.0)
    return click * _fade_envelope(n, 3.0, 12.0)


# ---------------------------------------------------------------------------
# 6. Khoai (Warm Bear Cub — warm low-chest grunts, bear-cub humming, chunky paw thuds)
# ---------------------------------------------------------------------------


def _khoai_voice() -> np.ndarray:
    # Warm lovable bear cub "GRR-UMF!" low-chest grunt-rumble (100% distinct from cat meow!)
    dur = 0.36
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    u = t / dur
    f0 = 142.0 + 52.0 * np.sin(math.pi * (u**0.68)) - 32.0 * u
    # Low warm chest vocal-tract formants (F1 ~ 390 Hz, F2 ~ 920 Hz)
    f1 = 380.0 + 95.0 * np.sin(math.pi * u)
    f2 = 900.0 + 180.0 * np.sin(math.pi * u)
    voice = _synth_formant_harmonics(f0, [(f1, 180.0, 1.0), (f2, 320.0, 0.55)], max_harmonics=14, rolloff=0.78)
    # Warm guttural 36 Hz chest growl modulation + soft breathy huff tail
    growl_mod = 0.72 + 0.28 * np.sin(2.0 * math.pi * 36.0 * t)
    huff = _bandpass_noise(n, 220.0, 1200.0, 601) * np.exp(-((u - 0.72) / 0.20) ** 2) * 0.24
    return _soft_lowpass((np.tanh(1.15 * voice * growl_mod) + huff) * _fade_envelope(n, 20.0, 58.0), kernel_size=11)


def _khoai_purr_turn() -> np.ndarray:
    # Authentic contented bear-cub humming / chuffing ("hmm-hmm-hmm", warm 158 Hz chest motor, NOT cat purr!)
    dur = 0.46
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    u = t / dur
    f0 = 152.0 + 26.0 * np.sin(2.0 * math.pi * 3.2 * t)
    hum = _synth_formant_harmonics(f0, [(340.0, 160.0, 1.0), (760.0, 260.0, 0.42)], max_harmonics=10, rolloff=1.05)
    motor = 0.62 + 0.38 * np.sin(2.0 * math.pi * 13.5 * t)
    swell = 0.70 + 0.30 * np.sin(math.pi * u)
    return _soft_lowpass(hum * motor * swell * _fade_envelope(n, 44.0, 68.0), kernel_size=13)


def _khoai_sleep() -> np.ndarray:
    # Deep cozy bear-cub snore-sigh (low nasal rumble + gentle breath swell)
    dur = 0.52
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    u = t / dur
    f0 = 104.0 - 20.0 * u + 8.0 * np.sin(2.0 * math.pi * 16.0 * t)
    snore = _synth_formant_harmonics(f0, [(280.0, 140.0, 1.0), (680.0, 260.0, 0.35)], max_harmonics=8, rolloff=1.15)
    breath = _bandpass_noise(n, 160.0, 950.0, 610) * (np.sin(math.pi * u) ** 1.3) * 0.32
    return _soft_lowpass((snore * 0.72 + breath) * _fade_envelope(n, 70.0, 100.0), kernel_size=17)


def _khoai_wake_up() -> np.ndarray:
    # Sleepy-cute rising cub grunt ("hmm-up!")
    dur = 0.28
    n = int(SAMPLE_RATE * dur)
    u = np.linspace(0.0, 1.0, n, endpoint=False)
    f0 = 128.0 + 115.0 * (u**0.85) - 24.0 * np.clip((u - 0.75) / 0.25, 0.0, 1.0)
    sig = _synth_formant_harmonics(f0, [(400.0 + 160.0 * u, 200.0, 1.0), (960.0 + 220.0 * u, 300.0, 0.45)], max_harmonics=11, rolloff=0.9)
    return _soft_lowpass(sig * _fade_envelope(n, 16.0, 42.0), kernel_size=9)


def _khoai_paw_thud(f_hi: float, f_lo: float, dur_s: float, seed: int) -> np.ndarray:
    n = int(SAMPLE_RATE * dur_s)
    t = np.linspace(0.0, dur_s, n, endpoint=False)
    freq = f_lo + (f_hi - f_lo) * np.exp(-t * 28.0)
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    boom = (np.sin(phase) + 0.32 * np.sin(2.0 * phase)) * np.exp(-t * 18.0)
    pad = _bandpass_noise(n, 110.0, 750.0, seed) * np.exp(-t * 36.0) * 0.28
    return _soft_lowpass((boom + pad) * _fade_envelope(n, 5.0, 26.0), kernel_size=13)


def _khoai_left_paw() -> np.ndarray:
    return _khoai_paw_thud(155.0, 62.0, 0.135, 621)


def _khoai_right_paw() -> np.ndarray:
    return _khoai_paw_thud(180.0, 72.0, 0.135, 622)


def _khoai_both_paws() -> np.ndarray:
    # Chunky bear double-stomp + cute warm gruff huff
    s1 = _khoai_paw_thud(130.0, 50.0, 0.13, 623)
    s2 = _khoai_paw_thud(118.0, 46.0, 0.18, 624)
    n = s2.size
    u = np.linspace(0.0, 1.0, n, endpoint=False)
    huff = _synth_formant_harmonics(np.full(n, 138.0 - 24.0 * u), [(380.0, 180.0, 1.0)], max_harmonics=8) * np.exp(-u * 3.5) * 0.42
    return np.concatenate([s1 * 0.85, _gap(0.03), s2 + huff * _fade_envelope(n, 8.0, 32.0)])


def _khoai_drag_toy() -> np.ndarray:
    # Cozy hollow wooden honey-pot clonk + happy cub "yum" hum
    dur_c = 0.11
    nc = int(SAMPLE_RATE * dur_c)
    tc = np.linspace(0.0, dur_c, nc, endpoint=False)
    clonk = (np.sin(2.0 * math.pi * 310.0 * tc) + 0.35 * np.sin(2.0 * math.pi * 645.0 * tc)) * np.exp(-tc * 26.0) * _fade_envelope(nc, 3.0, 20.0)
    dur_h = 0.16
    nh = int(SAMPLE_RATE * dur_h)
    u = np.linspace(0.0, 1.0, nh, endpoint=False)
    hum = _synth_formant_harmonics(170.0 + 45.0 * np.sin(math.pi * u), [(410.0, 180.0, 1.0)], max_harmonics=8) * _fade_envelope(nh, 14.0, 34.0)
    return _soft_lowpass(np.concatenate([clonk, _gap(0.02), hum * 0.72]), kernel_size=9)


def _khoai_loading() -> np.ndarray:
    # Warm low wooden kalimba bounce tones
    def tine(hz: float, dur_s: float) -> np.ndarray:
        n = int(SAMPLE_RATE * dur_s)
        t = np.linspace(0.0, dur_s, n, endpoint=False)
        sig = (np.sin(2.0 * math.pi * hz * t) + 0.25 * np.sin(2.0 * math.pi * 2.0 * hz * t) * np.exp(-t * 22.0)) * np.exp(-t * 12.0)
        return sig * _fade_envelope(n, 4.0, 24.0)

    return np.concatenate([tine(261.6, 0.095), _gap(0.02), tine(329.6, 0.095), _gap(0.02), tine(392.0, 0.13)])


def _khoai_roll() -> np.ndarray:
    dur = 0.22
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 135.0 + 110.0 * np.sin(math.pi * t / dur)
    swish = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * 0.65
    air = _bandpass_noise(n, 140.0, 950.0, 640) * 0.32
    return _soft_lowpass((swish + air) * _fade_envelope(n, 22.0, 40.0), kernel_size=15)


def _khoai_spin_fall() -> np.ndarray:
    dur = 0.38
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 290.0 - 115.0 * (t / dur) + 52.0 * np.sin(2.0 * math.pi * 10.5 * t)
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    wobble = (np.sin(phase) + 0.30 * np.sin(2.0 * phase)) * _fade_envelope(n, 16.0, 48.0)
    return _soft_lowpass(wobble, kernel_size=13)


def _khoai_step() -> np.ndarray:
    return _khoai_paw_thud(130.0, 64.0, 0.092, 650)


# ---------------------------------------------------------------------------
# 7. Dau (Playful Patched Puppy — genuine puppy barks/yips/pants, ZERO cat purr!)
# ---------------------------------------------------------------------------


def _puppy_bark_syllable(dur_s: float, f_lo: float, f_peak: float, f_end: float, seed: int) -> np.ndarray:
    """Single punchy cheerful puppy bark ('ARF!' / 'WOOF!') with chest-to-muzzle formant sweep."""
    n = int(SAMPLE_RATE * dur_s)
    t = np.linspace(0.0, dur_s, n, endpoint=False)
    u = t / max(dur_s, 1e-6)
    f0 = f_lo + (f_peak - f_lo) * np.exp(-((u - 0.18) / 0.18) ** 2) - (f_lo - f_end) * (u**1.3)
    # Puppy bark closes vowel from /a/ (680/1480 Hz) toward /u/ (440/960 Hz)
    f1 = 680.0 - 240.0 * u
    f2 = 1480.0 - 520.0 * u
    voice = _synth_formant_harmonics(f0, [(f1, 240.0, 1.0), (f2, 390.0, 0.65)], max_harmonics=12, rolloff=0.76)
    snap = _bandpass_noise(n, 600.0, 3200.0, seed) * np.exp(-t * 48.0) * 0.36
    env = np.minimum(1.0, t / 0.007) * np.exp(-t / (dur_s * 0.36))
    return _soft_lowpass((np.tanh(1.35 * voice) + snap) * env * _fade_envelope(n, 4.0, 22.0), kernel_size=7)


def _dau_voice() -> np.ndarray:
    # Playful double puppy bark ("ARF! WOOF!")
    b1 = _puppy_bark_syllable(0.155, 330.0, 515.0, 245.0, 701)
    b2 = _puppy_bark_syllable(0.185, 290.0, 460.0, 210.0, 702)
    return np.concatenate([b1, _gap(0.055), b2])


def _dau_purr_turn() -> np.ndarray:
    # Joyful puppy panting ("heh-hah-heh-hah") + happy play-yip! (ZERO cat purr!)
    pants: list[np.ndarray] = []
    for idx in range(4):
        dur_p = 0.068
        np_ = int(SAMPLE_RATE * dur_p)
        u = np.linspace(0.0, 1.0, np_, endpoint=False)
        # Alternating slightly brighter inhale & warmer exhale pant
        f_lo, f_hi = (750.0, 2800.0) if idx % 2 == 0 else (520.0, 2100.0)
        pant = _bandpass_noise(np_, f_lo, f_hi, 710 + idx) * (np.sin(math.pi * u) ** 1.15)
        pants.append(pant * 0.72 * _fade_envelope(np_, 6.0, 12.0))
        pants.append(_gap(0.024))
    play_yip = _puppy_bark_syllable(0.11, 440.0, 740.0, 390.0, 715) * 0.85
    return _soft_lowpass(np.concatenate([*pants, play_yip]), kernel_size=5)


def _dau_sleep() -> np.ndarray:
    # Peaceful puppy snuffle-sigh & warm sleepy breath (ZERO cat purr!)
    dur = 0.48
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    u = t / dur
    breath = _bandpass_noise(n, 280.0, 1500.0, 720) * (np.sin(math.pi * u) ** 1.25) * 0.50
    whimper_f = 225.0 - 58.0 * u
    whimper = _synth_formant_harmonics(whimper_f, [(460.0, 200.0, 1.0)], max_harmonics=6, rolloff=1.35) * np.exp(-((u - 0.52) / 0.25) ** 2) * 0.55
    return _soft_lowpass((breath + whimper) * _fade_envelope(n, 60.0, 90.0), kernel_size=13)


def _dau_wake_up() -> np.ndarray:
    # Eager perky puppy "YIP-ARF!" jump-up greeting
    y1 = _puppy_bark_syllable(0.105, 420.0, 730.0, 380.0, 725)
    y2 = _puppy_bark_syllable(0.125, 360.0, 610.0, 310.0, 726)
    return np.concatenate([y1 * 0.85, _gap(0.032), y2])


def _dau_left_paw() -> np.ndarray:
    dur = 0.105
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 340.0 * np.exp(-t * 30.0) + 125.0
    pat = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * np.exp(-t * 28.0)
    tap = _bandpass_noise(n, 500.0, 2600.0, 731) * np.exp(-t * 48.0) * 0.26
    return (pat * 0.82 + tap) * _fade_envelope(n, 4.0, 18.0)


def _dau_right_paw() -> np.ndarray:
    dur = 0.105
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 405.0 * np.exp(-t * 32.0) + 150.0
    pat = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * np.exp(-t * 28.0)
    tap = _bandpass_noise(n, 600.0, 2900.0, 732) * np.exp(-t * 48.0) * 0.24
    return (pat * 0.82 + tap) * _fade_envelope(n, 4.0, 18.0)


def _dau_both_paws() -> np.ndarray:
    # Enthusiastic play-bow double paw slap + short playful "arf!"
    return np.concatenate([_dau_left_paw(), _gap(0.03), _dau_right_paw(), _gap(0.02), _puppy_bark_syllable(0.11, 350.0, 560.0, 275.0, 733) * 0.82])


def _dau_drag_toy() -> np.ndarray:
    # Bouncy rubber squeaky-toy double squeak!
    def squeak(dur_s: float, f0: float, f1: float) -> np.ndarray:
        n = int(SAMPLE_RATE * dur_s)
        u = np.linspace(0.0, 1.0, n, endpoint=False)
        freq = f0 + (f1 - f0) * np.sin(math.pi * u)
        phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
        sig = (np.sin(phase) + 0.32 * np.sin(2.0 * phase) + 0.12 * np.sin(3.0 * phase)) * _fade_envelope(n, 7.0, 18.0)
        return _soft_lowpass(sig, kernel_size=5)

    return np.concatenate([squeak(0.09, 1080.0, 1620.0), _gap(0.042), squeak(0.105, 1180.0, 1740.0)])


def _dau_loading() -> np.ndarray:
    # Cheerful puppy collar-tag clink + playful double bounce
    def tag(hz: float, dur_s: float) -> np.ndarray:
        n = int(SAMPLE_RATE * dur_s)
        t = np.linspace(0.0, dur_s, n, endpoint=False)
        sig = (np.sin(2.0 * math.pi * hz * t) + 0.48 * np.sin(2.0 * math.pi * (hz * 1.63) * t)) * np.exp(-t * 22.0)
        return sig * _fade_envelope(n, 3.0, 18.0)

    return np.concatenate([tag(1760.0, 0.08), _gap(0.025), tag(2093.0, 0.11)])


def _dau_roll() -> np.ndarray:
    dur = 0.195
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 250.0 + 210.0 * np.sin(math.pi * t / dur)
    swish = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * 0.56
    air = _bandpass_noise(n, 360.0, 2200.0, 745) * 0.36
    return _soft_lowpass((swish + air) * _fade_envelope(n, 16.0, 32.0), kernel_size=9)


def _dau_spin_fall() -> np.ndarray:
    # Goofy puppy dizzy "awooo-wobble"
    dur = 0.36
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    u = t / dur
    f0 = 490.0 - 205.0 * u + 78.0 * np.sin(2.0 * math.pi * 12.5 * t)
    sig = _synth_formant_harmonics(f0, [(620.0 - 140.0 * u, 250.0, 1.0), (1250.0, 360.0, 0.45)], max_harmonics=8)
    return _soft_lowpass(sig * _fade_envelope(n, 14.0, 44.0), kernel_size=9)


def _dau_step() -> np.ndarray:
    dur = 0.074
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 285.0 * np.exp(-t * 36.0) + 125.0
    sig = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * np.exp(-t * 34.0)
    return sig * _fade_envelope(n, 4.0, 14.0)


# ---------------------------------------------------------------------------
# Species Sound Bank Registry (7 Distinct Clean-Room Banks x 12 Cues = 84 WAVs)
# ---------------------------------------------------------------------------

SKIN_SOUND_BANKS: dict[str, dict[str, tuple[Callable[[], np.ndarray], float]]] = {
    "snowball": {
        "voice": (_sb_voice, 0.72),
        "left_paw": (_sb_left_paw, 0.65),
        "right_paw": (_sb_right_paw, 0.65),
        "both_paws": (_sb_both_paws, 0.72),
        "purr_turn": (_sb_purr_turn, 0.66),
        "spin_fall": (_sb_spin_fall, 0.68),
        "roll": (_sb_roll, 0.58),
        "sleep": (_sb_sleep, 0.50),
        "wake_up": (_sb_wake_up, 0.66),
        "drag_toy": (_sb_drag_toy, 0.68),
        "loading": (_sb_loading, 0.64),
        "step": (_sb_step, 0.45),
    },
    "mochi-cat": {
        "voice": (_mc_voice, 0.70),
        "left_paw": (_mc_left_paw, 0.60),
        "right_paw": (_mc_right_paw, 0.60),
        "both_paws": (_mc_double_swipe, 0.68),
        "purr_turn": (_mc_purr, 0.65),
        "spin_fall": (_mc_spin_fall, 0.66),
        "roll": (_mc_roll, 0.56),
        "sleep": (_mc_sleep, 0.48),
        "wake_up": (_mc_wake_trill, 0.66),
        "drag_toy": (_mc_bell, 0.62),
        "loading": (_mc_loading, 0.58),
        "step": (_mc_step, 0.42),
    },
    "muc": {
        "voice": (_muc_voice, 0.70),
        "left_paw": (_muc_left_paw, 0.62),
        "right_paw": (_muc_right_paw, 0.62),
        "both_paws": (_muc_both_paws, 0.68),
        "purr_turn": (_muc_purr_turn, 0.66),
        "spin_fall": (_muc_spin_fall, 0.66),
        "roll": (_muc_roll, 0.56),
        "sleep": (_muc_sleep, 0.48),
        "wake_up": (_muc_wake_up, 0.66),
        "drag_toy": (_muc_bell_ball, 0.64),
        "loading": (_muc_loading, 0.58),
        "step": (_muc_step, 0.42),
    },
    "com": {
        "voice": (_com_voice, 0.68),
        "left_paw": (_com_left_paw, 0.62),
        "right_paw": (_com_right_paw, 0.62),
        "both_paws": (_com_both_paws, 0.72),
        "purr_turn": (_com_purr_turn, 0.64),
        "spin_fall": (_com_spin_fall, 0.65),
        "roll": (_com_roll, 0.56),
        "sleep": (_com_sleep, 0.48),
        "wake_up": (_com_wake_up, 0.64),
        "drag_toy": (_com_drag_toy, 0.64),
        "loading": (_com_loading, 0.60),
        "step": (_com_step, 0.44),
    },
    "que": {
        "voice": (_que_voice, 0.70),
        "left_paw": (_que_left_paw, 0.62),
        "right_paw": (_que_right_paw, 0.62),
        "both_paws": (_que_both_paws, 0.70),
        "purr_turn": (_que_purr_turn, 0.66),
        "spin_fall": (_que_spin_fall, 0.66),
        "roll": (_que_roll, 0.56),
        "sleep": (_que_sleep, 0.48),
        "wake_up": (_que_wake_up, 0.66),
        "drag_toy": (_que_drag_toy, 0.64),
        "loading": (_que_loading, 0.60),
        "step": (_que_step, 0.44),
    },
    "khoai": {
        "voice": (_khoai_voice, 0.72),
        "left_paw": (_khoai_left_paw, 0.66),
        "right_paw": (_khoai_right_paw, 0.66),
        "both_paws": (_khoai_both_paws, 0.74),
        "purr_turn": (_khoai_purr_turn, 0.66),
        "spin_fall": (_khoai_spin_fall, 0.68),
        "roll": (_khoai_roll, 0.58),
        "sleep": (_khoai_sleep, 0.50),
        "wake_up": (_khoai_wake_up, 0.66),
        "drag_toy": (_khoai_drag_toy, 0.64),
        "loading": (_khoai_loading, 0.62),
        "step": (_khoai_step, 0.48),
    },
    "dau": {
        "voice": (_dau_voice, 0.72),
        "left_paw": (_dau_left_paw, 0.62),
        "right_paw": (_dau_right_paw, 0.62),
        "both_paws": (_dau_both_paws, 0.72),
        "purr_turn": (_dau_purr_turn, 0.66),
        "spin_fall": (_dau_spin_fall, 0.68),
        "roll": (_dau_roll, 0.58),
        "sleep": (_dau_sleep, 0.48),
        "wake_up": (_dau_wake_up, 0.68),
        "drag_toy": (_dau_drag_toy, 0.64),
        "loading": (_dau_loading, 0.60),
        "step": (_dau_step, 0.44),
    },
}


# ---------------------------------------------------------------------------
# 8. Chiikawa Cast (8 distinct clean-room kawaii vocalization & foley banks)
# ---------------------------------------------------------------------------


def _make_chiikawa_bank(
    *,
    pitch_scale: float,
    voice_shape: tuple[float, float, float, float],
    vibrato_hz: float,
    seed_base: int,
    energy: float = 1.0,
) -> dict[str, tuple[Callable[[], np.ndarray], float]]:
    f0_a, f1_a, f0_b, f1_b = voice_shape

    def _voice() -> np.ndarray:
        s1 = _synth_chirp(0.11, f0_a * pitch_scale, f1_a * pitch_scale, vibrato_hz=vibrato_hz, vibrato_depth=18.0)
        s2 = _synth_chirp(0.16, f0_b * pitch_scale, f1_b * pitch_scale, vibrato_hz=vibrato_hz * 1.15, vibrato_depth=24.0)
        return _soft_lowpass(np.concatenate([s1, _gap(0.025), s2]), kernel_size=7)

    def _paw(freq_hi: float, freq_lo: float, seed: int) -> np.ndarray:
        dur = 0.095
        n = int(SAMPLE_RATE * dur)
        t = np.linspace(0.0, dur, n, endpoint=False)
        freq = (freq_hi * pitch_scale) * np.exp(-t * 32.0) + (freq_lo * pitch_scale)
        phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
        pop = np.sin(phase) * np.exp(-t * 32.0)
        puff = _bandpass_noise(n, 450.0, 2600.0, seed) * np.exp(-t * 58.0) * 0.18
        return (pop + puff) * _fade_envelope(n, 4.0, 16.0)

    def _left_paw() -> np.ndarray:
        return _paw(380.0, 145.0, seed_base + 1)

    def _right_paw() -> np.ndarray:
        return _paw(445.0, 175.0, seed_base + 2)

    def _both_paws() -> np.ndarray:
        p1 = _paw(420.0, 140.0, seed_base + 3)
        p2 = _synth_chirp(0.13, f0_a * pitch_scale * 0.95, f1_b * pitch_scale * 1.12, vibrato_hz=vibrato_hz, vibrato_depth=20.0)
        return _soft_lowpass(np.concatenate([p1, _gap(0.015), p2]), kernel_size=7)

    def _purr_turn() -> np.ndarray:
        s1 = _synth_chirp(0.14, 520.0 * pitch_scale, 760.0 * pitch_scale, vibrato_hz=22.0, vibrato_depth=16.0)
        s2 = _synth_chirp(0.16, 680.0 * pitch_scale, 940.0 * pitch_scale, vibrato_hz=24.0, vibrato_depth=20.0)
        return _soft_lowpass(np.concatenate([s1, _gap(0.02), s2]), kernel_size=9)

    def _spin_fall() -> np.ndarray:
        dur = 0.42
        n = int(SAMPLE_RATE * dur)
        t = np.linspace(0.0, dur, n, endpoint=False)
        freq = (820.0 * pitch_scale) * np.exp(-t * 2.4) + 180.0 + 55.0 * np.sin(2.0 * math.pi * 11.0 * t)
        phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
        sig = (np.sin(phase) + 0.2 * np.sin(2.0 * phase)) * _fade_envelope(n, 10.0, 45.0)
        return _soft_lowpass(sig, kernel_size=7)

    def _roll() -> np.ndarray:
        dur = 0.24
        n = int(SAMPLE_RATE * dur)
        t = np.linspace(0.0, dur, n, endpoint=False)
        freq = (320.0 + 180.0 * np.sin(math.pi * t / dur)) * pitch_scale
        phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
        woosh = _bandpass_noise(n, 300.0, 1500.0, seed_base + 5) * 0.22
        return _soft_lowpass((np.sin(phase) * 0.65 + woosh) * _fade_envelope(n, 12.0, 35.0), kernel_size=9)

    def _sleep() -> np.ndarray:
        dur = 0.55
        n = int(SAMPLE_RATE * dur)
        t = np.linspace(0.0, dur, n, endpoint=False)
        f0 = (260.0 + 30.0 * np.sin(math.pi * t / dur)) * min(1.15, pitch_scale)
        phase = 2.0 * math.pi * np.cumsum(f0) / SAMPLE_RATE
        breath = _bandpass_noise(n, 220.0, 900.0, seed_base + 6) * 0.35
        return _soft_lowpass((0.35 * np.sin(phase) + breath) * _fade_envelope(n, 70.0, 110.0), kernel_size=13)

    def _wake_up() -> np.ndarray:
        return _soft_lowpass(
            _synth_chirp(0.18, 460.0 * pitch_scale, 920.0 * pitch_scale, vibrato_hz=16.0, vibrato_depth=14.0),
            kernel_size=7,
        )

    def _drag_toy() -> np.ndarray:
        c1 = _synth_chirp(0.09, 640.0 * pitch_scale, 880.0 * pitch_scale, attack_ms=6.0, release_ms=16.0)
        c2 = _synth_chirp(0.11, 780.0 * pitch_scale, 1080.0 * pitch_scale, attack_ms=6.0, release_ms=20.0)
        return _soft_lowpass(np.concatenate([c1, _gap(0.025), c2]), kernel_size=7)

    def _loading() -> np.ndarray:
        c1 = _synth_chirp(0.10, 520.0 * pitch_scale, 640.0 * pitch_scale)
        c2 = _synth_chirp(0.12, 660.0 * pitch_scale, 820.0 * pitch_scale)
        return _soft_lowpass(np.concatenate([c1, _gap(0.03), c2]), kernel_size=9)

    def _step() -> np.ndarray:
        dur = 0.065
        n = int(SAMPLE_RATE * dur)
        t = np.linspace(0.0, dur, n, endpoint=False)
        freq = (240.0 * pitch_scale) * np.exp(-t * 40.0) + 85.0
        phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
        tap = np.sin(phase) * np.exp(-t * 42.0)
        return tap * _fade_envelope(n, 3.0, 12.0)

    e = min(1.06, max(0.85, energy))
    return {
        "voice": (_voice, 0.68 * e),
        "left_paw": (_left_paw, 0.58 * e),
        "right_paw": (_right_paw, 0.58 * e),
        "both_paws": (_both_paws, 0.68 * e),
        "purr_turn": (_purr_turn, 0.62 * e),
        "spin_fall": (_spin_fall, 0.64 * e),
        "roll": (_roll, 0.54 * e),
        "sleep": (_sleep, 0.46),
        "wake_up": (_wake_up, 0.62 * e),
        "drag_toy": (_drag_toy, 0.60 * e),
        "loading": (_loading, 0.56 * e),
        "step": (_step, 0.42),
    }


SKIN_SOUND_BANKS.update(
    {
        "chiikawa": _make_chiikawa_bank(pitch_scale=1.18, voice_shape=(760, 1020, 880, 740), vibrato_hz=18.0, seed_base=800, energy=0.95),
        "hachiware": _make_chiikawa_bank(pitch_scale=1.08, voice_shape=(640, 960, 820, 980), vibrato_hz=16.0, seed_base=820, energy=1.00),
        "usagi": _make_chiikawa_bank(pitch_scale=1.24, voice_shape=(700, 1280, 1180, 860), vibrato_hz=26.0, seed_base=840, energy=1.05),
        "momonga": _make_chiikawa_bank(pitch_scale=1.22, voice_shape=(840, 1140, 980, 1240), vibrato_hz=24.0, seed_base=860, energy=1.00),
        "rakko": _make_chiikawa_bank(pitch_scale=0.84, voice_shape=(440, 620, 560, 480), vibrato_hz=12.0, seed_base=880, energy=1.02),
        "kurimanju": _make_chiikawa_bank(pitch_scale=0.78, voice_shape=(380, 520, 460, 340), vibrato_hz=10.0, seed_base=900, energy=0.96),
        "shisa": _make_chiikawa_bank(pitch_scale=0.96, voice_shape=(580, 880, 760, 920), vibrato_hz=17.0, seed_base=920, energy=1.02),
        "furuhonya": _make_chiikawa_bank(pitch_scale=1.14, voice_shape=(720, 940, 840, 960), vibrato_hz=15.0, seed_base=940, energy=0.94),
    }
)


def generate_skin_sounds(skin_id: str, output_dir: str | Path) -> list[dict[str, object]]:
    """Generate the complete 12-cue clean WAV sound bank for a given skin ID."""
    bank = SKIN_SOUND_BANKS.get(skin_id)
    if bank is None:
        raise ValueError(
            f"Unknown skin sound preset {skin_id!r}. Available: {sorted(SKIN_SOUND_BANKS.keys())}"
        )
    out_dir = Path(output_dir)
    manifest: list[dict[str, object]] = []
    for cue_name, (fn, peak) in bank.items():
        samples = fn()
        dest = _write_wav(samples, out_dir / f"{cue_name}.wav", target_peak=peak)
        with wave.open(str(dest), "rb") as wf:
            nframes = wf.getnframes()
            raw = wf.readframes(nframes)
            first_s = struct.unpack_from("<h", raw, 0)[0]
            last_s = struct.unpack_from("<h", raw, (nframes - 1) * 2)[0]
        manifest.append(
            {
                "cue": cue_name,
                "path": str(dest),
                "duration_ms": round(nframes * 1000.0 / SAMPLE_RATE, 1),
                "first_sample": first_s,
                "last_sample": last_s,
            }
        )
    return manifest
