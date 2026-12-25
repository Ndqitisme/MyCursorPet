"""Clean procedural WAV sound synthesizer for MyCursorPet skins (Snowball & Mochi-Cat).

Emits the full 12 canonical cue files defined in packages/core-spec/schemas/manifest.schema.json:
  voice, left_paw, right_paw, both_paws, purr_turn, spin_fall,
  roll, sleep, wake_up, drag_toy, loading, step

All generated cues are 44.1 kHz, 16-bit mono PCM WAV with:
- Smooth raised-cosine attack/release envelopes (zero start/end clicks or DC pops)
- Gentle warm spectral shaping (no harsh piercing square waves)
- Peak normalization to -3 dBFS (~0.70) for consistent balanced playback.
"""

from __future__ import annotations

import math
import struct
import wave
from pathlib import Path
from typing import Callable

import numpy as np

SAMPLE_RATE = 44100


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


def _normalize(signal: np.ndarray, target_peak: float = 0.70) -> np.ndarray:
    sig = signal - float(np.mean(signal))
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
) -> np.ndarray:
    n = int(SAMPLE_RATE * dur_s)
    t = np.linspace(0.0, dur_s, n, endpoint=False)
    freq = f0 + (f1 - f0) * (t / dur_s)
    if vibrato_hz > 0:
        freq = freq + vibrato_depth * np.sin(2.0 * math.pi * vibrato_hz * t)
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    sig = np.sin(phase) + 0.24 * np.sin(2.0 * phase) + 0.07 * np.sin(3.0 * phase)
    return sig * _fade_envelope(n, attack_ms=10.0, release_ms=26.0)


# -------------------- Snowball (Fluffy Boss Bunny) Cues --------------------


def _sb_voice() -> np.ndarray:
    # Expressive cute-meets-boss bunny squeak-roar ("FLUFF-Y!")
    s1 = _synth_chirp(0.11, 760.0, 1220.0, vibrato_hz=18.0, vibrato_depth=22.0)
    gap = np.zeros(int(SAMPLE_RATE * 0.03))
    s2 = _synth_chirp(0.18, 940.0, 620.0, vibrato_hz=32.0, vibrato_depth=36.0)
    return _soft_lowpass(np.concatenate([s1, gap, s2]), kernel_size=7)


def _sb_left_paw() -> np.ndarray:
    # Crisp soft karate-boop thump
    dur = 0.11
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 390.0 * np.exp(-t * 28.0) + 130.0
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    pop = np.sin(phase) * np.exp(-t * 30.0)
    rng = np.random.default_rng(42)
    puff = _soft_lowpass(rng.standard_normal(n), 15) * np.exp(-t * 55.0) * 0.22
    return (pop + puff) * _fade_envelope(n, 4.0, 18.0)


def _sb_right_paw() -> np.ndarray:
    # Slightly higher cheeky slap pop
    dur = 0.11
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 470.0 * np.exp(-t * 30.0) + 165.0
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    pop = np.sin(phase) * np.exp(-t * 30.0)
    rng = np.random.default_rng(43)
    puff = _soft_lowpass(rng.standard_normal(n), 13) * np.exp(-t * 52.0) * 0.20
    return (pop + puff) * _fade_envelope(n, 4.0, 18.0)


def _sb_both_paws() -> np.ndarray:
    # Comical dramatic double-slam + tiny boss bunny growl
    dur = 0.26
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    thump_f = 240.0 * np.exp(-t * 22.0) + 85.0
    thump = np.sin(2.0 * math.pi * np.cumsum(thump_f) / SAMPLE_RATE) * np.exp(-t * 14.0)
    growl_f = 310.0 + 70.0 * np.exp(-t * 10.0)
    growl_mod = 1.0 + 0.32 * np.sin(2.0 * math.pi * 40.0 * t)
    growl = (np.sin(2.0 * math.pi * np.cumsum(growl_f) / SAMPLE_RATE) + 0.35 * np.sin(4.0 * math.pi * np.cumsum(growl_f) / SAMPLE_RATE)) * growl_mod * 0.45
    return _soft_lowpass((thump + growl) * _fade_envelope(n, 8.0, 40.0), kernel_size=9)


def _sb_purr_turn() -> np.ndarray:
    # Cheerful playful happy-bunny rising giggle trills
    a = _synth_chirp(0.11, 660.0, 880.0, vibrato_hz=20.0, vibrato_depth=18.0)
    b = _synth_chirp(0.11, 880.0, 1175.0, vibrato_hz=22.0, vibrato_depth=22.0)
    c = _synth_chirp(0.14, 1046.0, 1318.0, vibrato_hz=18.0, vibrato_depth=16.0)
    gap = np.zeros(int(SAMPLE_RATE * 0.02))
    return _soft_lowpass(np.concatenate([a, gap, b, gap, c]), kernel_size=7)


def _sb_spin_fall() -> np.ndarray:
    # Whimsical cartoon dizzy wobble + soft landing boop
    dur = 0.36
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 600.0 - 220.0 * (t / dur) + 105.0 * np.sin(2.0 * math.pi * 15.0 * t)
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    wobble = (np.sin(phase) + 0.16 * np.sin(2.0 * phase)) * _fade_envelope(n, 14.0, 42.0)
    return _soft_lowpass(wobble, kernel_size=7)


def _sb_roll() -> np.ndarray:
    # Soft snowball tumble whoosh-swish
    dur = 0.18
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 240.0 + 220.0 * np.sin(math.pi * t / dur)
    swish = np.sin(2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE) * 0.6
    rng = np.random.default_rng(77)
    air = _soft_lowpass(rng.standard_normal(n), 21) * 0.35
    return _soft_lowpass((swish + air) * _fade_envelope(n, 18.0, 32.0), kernel_size=11)


def _sb_sleep() -> np.ndarray:
    # Gentle cozy sigh lullaby
    dur = 0.42
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 330.0 - 75.0 * np.sin(math.pi * t / dur)
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    sig = (np.sin(phase) + 0.12 * np.sin(2.0 * phase)) * 0.65
    return _soft_lowpass(sig * _fade_envelope(n, 60.0, 90.0), kernel_size=11)


def _sb_wake_up() -> np.ndarray:
    # Surprised springy bunny wake-up boing
    dur = 0.20
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 340.0 + 580.0 * (1.0 - np.exp(-t * 16.0))
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    sig = (np.sin(phase) + 0.2 * np.sin(2.0 * phase)) * _fade_envelope(n, 8.0, 34.0)
    return _soft_lowpass(sig, kernel_size=7)


def _sb_drag_toy() -> np.ndarray:
    # Crisp cheerful 2-bite carrot crunch!
    rng = np.random.default_rng(2026)

    def bite(dur_s: float) -> np.ndarray:
        n = int(SAMPLE_RATE * dur_s)
        t = np.linspace(0.0, dur_s, n, endpoint=False)
        noise = rng.standard_normal(n)
        crisp = _soft_lowpass(noise, 5) - _soft_lowpass(noise, 31)
        body = np.sin(2.0 * math.pi * 430.0 * t) * 0.22
        return (crisp * 0.85 + body) * np.exp(-t * 24.0) * _fade_envelope(n, 4.0, 18.0)

    gap = np.zeros(int(SAMPLE_RATE * 0.055))
    return np.concatenate([bite(0.09), gap, bite(0.11)])


def _sb_loading() -> np.ndarray:
    # Cheerful cartoon pink dumbbell lift chime
    s1 = _synth_chirp(0.09, 523.0, 659.0)
    s2 = _synth_chirp(0.14, 784.0, 1046.5)
    return _soft_lowpass(np.concatenate([s1 * 0.72, s2]), kernel_size=5)


def _sb_step() -> np.ndarray:
    # Tiny soft bunny hop pad
    dur = 0.08
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    freq = 260.0 + 180.0 * (1.0 - np.exp(-t * 26.0))
    phase = 2.0 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    sig = np.sin(phase) * np.exp(-t * 28.0)
    return sig * _fade_envelope(n, 5.0, 16.0)


# -------------------- Mochi-Cat (Calico Kitty) Cues --------------------


def _mc_voice() -> np.ndarray:
    # Sweet melodic kitty meow
    dur = 0.30
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    contour = 580.0 + 270.0 * np.sin(math.pi * (t / dur) ** 0.72) - 125.0 * (t / dur)
    phase = 2.0 * math.pi * np.cumsum(contour) / SAMPLE_RATE
    sig = np.sin(phase) + 0.30 * np.sin(2.0 * phase) + 0.11 * np.sin(3.0 * phase)
    return _soft_lowpass(sig * _fade_envelope(n, 18.0, 50.0), kernel_size=9)


def _mc_purr() -> np.ndarray:
    dur = 0.40
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    carrier = np.sin(2.0 * math.pi * 118.0 * t) + 0.42 * np.sin(2.0 * math.pi * 236.0 * t)
    mod = 0.55 + 0.45 * np.sin(2.0 * math.pi * 26.0 * t)
    return _soft_lowpass(carrier * mod * _fade_envelope(n, 45.0, 65.0), kernel_size=15)


def _mc_bell() -> np.ndarray:
    # Soft collar/yarn bell tinkle
    dur = 0.24
    n = int(SAMPLE_RATE * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    sig = (
        np.sin(2.0 * math.pi * 1318.5 * t)
        + 0.45 * np.sin(2.0 * math.pi * 1975.5 * t)
        + 0.25 * np.sin(2.0 * math.pi * 2637.0 * t)
    ) * np.exp(-t * 14.0)
    return _soft_lowpass(sig * _fade_envelope(n, 4.0, 35.0), kernel_size=5)


def _mc_wake_trill() -> np.ndarray:
    # Cute cat "brrrp!" wake trill
    return _soft_lowpass(_synth_chirp(0.22, 460.0, 860.0, vibrato_hz=28.0, vibrato_depth=45.0), kernel_size=7)


def _mc_double_swipe() -> np.ndarray:
    p1 = _sb_left_paw()
    gap = np.zeros(int(SAMPLE_RATE * 0.04))
    p2 = _sb_right_paw()
    return np.concatenate([p1, gap, p2])


def _repitch(fn: Callable[[], np.ndarray], factor: float) -> Callable[[], np.ndarray]:
    """Same recording, played faster (higher, factor > 1) or slower (lower)."""
    def run() -> np.ndarray:
        x = fn()
        return np.interp(np.arange(0, len(x) - 1, factor), np.arange(len(x)), x)
    return run


def _dog_woof() -> np.ndarray:
    def bark(f0: float, seconds: float) -> np.ndarray:
        t = np.arange(int(SAMPLE_RATE * seconds)) / SAMPLE_RATE
        phase = 2 * np.pi * np.cumsum(f0 * (1 + .55 * np.exp(-t / .03)) * (1 - .35 * t / seconds)) / SAMPLE_RATE
        tone = sum(np.sin(k * phase) / k ** .8 for k in range(1, 9))
        rasp = np.random.default_rng(7).normal(size=len(t)) * np.exp(-t / .03) * .8
        return (np.tanh(1.4 * tone) + rasp) * np.minimum(1, t / .006) * np.exp(-t / (seconds * .32))
    return np.concatenate([bark(250, .19), np.zeros(int(SAMPLE_RATE * .06)), bark(225, .23)])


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
        "left_paw": (_sb_left_paw, 0.60),
        "right_paw": (_sb_right_paw, 0.60),
        "both_paws": (_mc_double_swipe, 0.68),
        "purr_turn": (_mc_purr, 0.65),
        "spin_fall": (_sb_spin_fall, 0.66),
        "roll": (_sb_roll, 0.56),
        "sleep": (_mc_purr, 0.48),
        "wake_up": (_mc_wake_trill, 0.66),
        "drag_toy": (_mc_bell, 0.62),
        "loading": (_mc_bell, 0.58),
        "step": (_sb_step, 0.42),
    },
    "muc": {
        "voice": (_mc_voice, 0.70),
        "left_paw": (_sb_left_paw, 0.60),
        "right_paw": (_sb_right_paw, 0.60),
        "both_paws": (_mc_double_swipe, 0.68),
        "purr_turn": (_mc_purr, 0.65),
        "spin_fall": (_sb_spin_fall, 0.66),
        "roll": (_sb_roll, 0.56),
        "sleep": (_mc_purr, 0.48),
        "wake_up": (_mc_wake_trill, 0.66),
        "drag_toy": (_mc_bell, 0.62),
        "loading": (_mc_bell, 0.58),
        "step": (_sb_step, 0.42),
    },
}
SKIN_SOUND_BANKS["com"] = SKIN_SOUND_BANKS["snowball"]
SKIN_SOUND_BANKS["que"] = {**SKIN_SOUND_BANKS["muc"], "voice": (_repitch(_mc_voice, 1.45), .66), "wake_up": (_repitch(_mc_wake_trill, 1.3), .62)}
SKIN_SOUND_BANKS["khoai"] = {**SKIN_SOUND_BANKS["muc"], "voice": (_repitch(_mc_voice, .62), .70), "wake_up": (_repitch(_mc_wake_trill, .65), .62),
                             "purr_turn": (_repitch(_mc_purr, .8), .65), "sleep": (_repitch(_mc_purr, .8), .46)}
SKIN_SOUND_BANKS["dau"] = {**SKIN_SOUND_BANKS["muc"], "voice": (_dog_woof, .70), "wake_up": (_repitch(_dog_woof, 1.35), .55)}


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
