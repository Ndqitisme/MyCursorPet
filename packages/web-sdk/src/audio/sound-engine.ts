/**
 * SoundEngine — Loads WAV/OGG/MP3 from LoadedSkin with lightweight Web Audio
 * synthesis fallback, volume [0..1], mute guard, and safe first-gesture unlock.
 */

import type { LoadedSkin, SoundSynthPreset } from "../types.js";

export interface SoundEngineOptions {
  volume?: number;
  muted?: boolean;
  preset?: SoundSynthPreset;
}

/** Waveform, pitch from and to in Hz, seconds the pitch moves, seconds in all. */
type SynthTone = [OscillatorType, number, number, number, number];

export class SoundEngine {
  #ctx: AudioContext | null = null;
  #volume = 0.75;
  #muted = false;
  #skin: LoadedSkin | null = null;
  #preset: SoundSynthPreset = "bunny";
  #bufferCache: Map<string, AudioBuffer> = new Map();
  #loading = new Map<string, Promise<AudioBuffer | null>>();
  #unlocked = false;
  #lastPlayedAt: Map<string, number> = new Map();
  #unlockCleanup: (() => void) | null = null;

  constructor(opts: SoundEngineOptions = {}) {
    this.#volume = this.#clampVolume(opts.volume ?? 0.75);
    this.#muted = Boolean(opts.muted);
    this.#preset = opts.preset ?? "bunny";
    this.#attachGestureUnlock();
  }

  #clampVolume(v: number): number {
    if (!Number.isFinite(v)) return 0.75;
    return Math.max(0, Math.min(1, v));
  }

  #attachGestureUnlock(): void {
    if (typeof window === "undefined") return;
    const handler = () => {
      this.unlock();
      if (this.#unlocked && this.#unlockCleanup) {
        this.#unlockCleanup();
        this.#unlockCleanup = null;
      }
    };
    const events: (keyof WindowEventMap)[] = ["pointerdown", "keydown", "touchstart"];
    for (const ev of events) {
      window.addEventListener(ev, handler, { passive: true, capture: true });
    }
    this.#unlockCleanup = () => {
      for (const ev of events) {
        window.removeEventListener(ev, handler, { capture: true });
      }
    };
  }

  #ensureContext(): AudioContext | null {
    if (typeof window === "undefined") return null;
    if (!this.#ctx) {
      const AudioCtx =
        window.AudioContext ||
        (window as unknown as { webkitAudioContext?: typeof AudioContext }).webkitAudioContext;
      if (!AudioCtx) return null;
      try {
        this.#ctx = new AudioCtx();
      } catch {
        return null;
      }
    }
    return this.#ctx;
  }

  unlock(): void {
    const ctx = this.#ensureContext();
    if (!ctx) return;
    if (ctx.state === "suspended") {
      ctx.resume().then(() => {
        this.#unlocked = true;
        this.#preloadAll();
      }).catch(() => {});
    } else if (ctx.state === "running" && !this.#unlocked) {
      this.#unlocked = true;
      this.#preloadAll();
    }
  }

  setSkin(skin: LoadedSkin | null): void {
    this.#skin = skin;
    this.#preset = skin?.manifest.soundSynthPreset ?? "bunny";
    this.#bufferCache.clear();
    // Fresh map so an old skin's .finally() never deletes the new skin's in-flight promise.
    this.#loading = new Map();
    if (this.#unlocked) this.#preloadAll();
  }

  #preloadAll(): void {
    for (const cue of Object.keys({ ...this.#skin?.soundUrls, ...this.#skin?.soundBuffers })) void this.preloadCue(cue);
  }

  setVolume(volume: number): void {
    this.#volume = this.#clampVolume(volume);
  }

  getVolume(): number {
    return this.#volume;
  }

  setMuted(muted: boolean): void {
    this.#muted = Boolean(muted);
  }

  isMuted(): boolean {
    return this.#muted;
  }

  preloadCue(cue: string): Promise<AudioBuffer | null> {
    const cached = this.#bufferCache.get(cue);
    if (cached) return Promise.resolve(cached);
    let pending = this.#loading.get(cue);
    if (!pending) {
      const map = this.#loading;
      pending = this.#fetchCue(cue).finally(() => map.delete(cue));
      map.set(cue, pending);
    }
    return pending;
  }

  async #fetchCue(cue: string): Promise<AudioBuffer | null> {
    const skin = this.#skin;
    if (!skin) return null;

    const ctx = this.#ensureContext();
    if (!ctx) return null;

    const rawBuf = skin.soundBuffers?.[cue];
    const url = skin.soundUrls?.[cue];
    if (!rawBuf && !url) return null;

    try {
      let arrayBuf: ArrayBuffer;
      if (rawBuf) {
        arrayBuf = rawBuf.slice(0);
      } else {
        const res = await fetch(url!);
        if (!res.ok) return null;
        arrayBuf = await res.arrayBuffer();
      }
      const decoded = await ctx.decodeAudioData(arrayBuf);
      if (this.#skin !== skin) return null; // the skin changed while this was loading
      this.#bufferCache.set(cue, decoded);
      return decoded;
    } catch {
      return null;
    }
  }

  play(cue: string | null | undefined, volumeOverride?: number): boolean {
    if (!cue || this.#muted) return false;
    const skinScale = this.#skin?.manifest.volumeScale ?? 1;
    const gain = this.#clampVolume(volumeOverride ?? this.#volume) * skinScale;
    if (gain <= 0.001) return false;

    // Anti-spam throttle per cue (60ms)
    const now = typeof performance !== "undefined" ? performance.now() : Date.now();
    const prev = this.#lastPlayedAt.get(cue) ?? 0;
    if (now - prev < 60) return false;
    this.#lastPlayedAt.set(cue, now);

    const ctx = this.#ensureContext();
    if (!ctx) return false;
    if (ctx.state === "suspended") {
      ctx.resume().catch(() => {});
    }

    const cached = this.#bufferCache.get(cue);
    if (cached) {
      this.#playBuffer(ctx, cached, gain);
      return true;
    }

    // The skin's own recording first, even if it has to load; the synth covers a missing or late file.
    if (this.#skin?.soundBuffers?.[cue] || this.#skin?.soundUrls?.[cue]) {
      const skin = this.#skin;
      void this.preloadCue(cue).then((buf) => {
        if (this.#skin !== skin || this.#muted || this.#ctx !== ctx) return;
        const elapsed = (typeof performance !== "undefined" ? performance.now() : Date.now()) - now;
        if (buf && elapsed < 1500) this.#playBuffer(ctx, buf, gain);
        else if (!buf) this.#playSynthFallback(ctx, cue, gain);
      });
    } else {
      this.#playSynthFallback(ctx, cue, gain);
    }
    return true;
  }

  #playBuffer(ctx: AudioContext, buf: AudioBuffer, gainVal: number): void {
    try {
      const src = ctx.createBufferSource();
      src.buffer = buf;
      src.playbackRate.value = 0.95 + Math.random() * 0.1;
      const g = ctx.createGain();
      g.gain.value = gainVal;
      src.connect(g);
      g.connect(ctx.destination);
      src.start();
    } catch {
      // Ignore audio hardware errors gracefully
    }
  }

  #playSynthFallback(ctx: AudioContext, cue: string, gainVal: number): void {
    try {
      const t = ctx.currentTime;
      const jitter = 0.95 + Math.random() * 0.1;
      const base =
        (this.#preset === "cat" ? 560 : this.#preset === "sheep" ? 310 : this.#preset === "dog" ? 260 : 480) * jitter;
      const paw: SynthTone = ["triangle", base * 1.15, base * 0.55, 0.09, 0.095];
      const tones: Record<string, SynthTone> = {
        left_paw: paw,
        right_paw: paw,
        both_paws: ["sawtooth", base * 0.9, base * 0.35, 0.18, 0.19],
        voice: [this.#preset === "bunny" ? "triangle" : "sine", base * 0.95, base * 1.55, 0.09, 0.24],
        purr_turn: ["sine", base * 1.1, base * 1.65, 0.22, 0.25],
        spin_fall: ["sine", base * 1.5, base * 0.35, 0.32, 0.34],
        roll: ["sine", base * 0.7, base * 1.05, 0.1, 0.11],
        sleep: ["sine", 220, 170, 0.32, 0.34],
        wake_up: ["triangle", base * 0.85, base * 1.45, 0.13, 0.15],
        loading: ["triangle", 340, 480, 0.12, 0.13],
        drag_toy: ["square", 620, 420, 0.08, 0.09],
      };
      const [type, from, to, rampS, dur] = tones[cue] ?? ["sine", base, base, 0.08, 0.08];
      const osc = ctx.createOscillator();
      const g = ctx.createGain();
      osc.connect(g);
      g.connect(ctx.destination);

      const peak = Math.min(0.28, gainVal * 0.28);
      osc.type = type;
      osc.frequency.setValueAtTime(from, t);
      osc.frequency.exponentialRampToValueAtTime(to, t + rampS);
      if (cue === "voice") osc.frequency.exponentialRampToValueAtTime(base * 1.1, t + 0.22);

      g.gain.setValueAtTime(0.0001, t);
      g.gain.linearRampToValueAtTime(peak, t + 0.012);
      g.gain.exponentialRampToValueAtTime(0.0001, t + dur);

      osc.start(t);
      osc.stop(t + dur + 0.01);
    } catch {
      // Ignore synth failure in restricted environments
    }
  }

  destroy(): void {
    if (this.#unlockCleanup) {
      this.#unlockCleanup();
      this.#unlockCleanup = null;
    }
    this.#bufferCache.clear();
    this.#loading = new Map();
    if (this.#ctx) {
      this.#ctx.close().catch(() => {});
      this.#ctx = null;
    }
  }
}
