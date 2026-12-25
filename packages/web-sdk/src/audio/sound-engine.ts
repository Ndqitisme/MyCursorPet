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

export class SoundEngine {
  private ctx: AudioContext | null = null;
  private volume = 0.75;
  private muted = false;
  private skin: LoadedSkin | null = null;
  private preset: SoundSynthPreset = "bunny";
  private bufferCache: Map<string, AudioBuffer> = new Map();
  private loadingKeys: Set<string> = new Set();
  private unlocked = false;
  private lastPlayedAt: Map<string, number> = new Map();
  private unlockCleanup: (() => void) | null = null;

  constructor(opts: SoundEngineOptions = {}) {
    this.volume = this.clampVolume(opts.volume ?? 0.75);
    this.muted = Boolean(opts.muted);
    this.preset = opts.preset ?? "bunny";
    this.attachGestureUnlock();
  }

  private clampVolume(v: number): number {
    if (!Number.isFinite(v)) return 0.75;
    return Math.max(0, Math.min(1, v));
  }

  private attachGestureUnlock(): void {
    if (typeof window === "undefined") return;
    const handler = () => {
      this.unlock();
      if (this.unlocked && this.unlockCleanup) {
        this.unlockCleanup();
        this.unlockCleanup = null;
      }
    };
    const events: (keyof WindowEventMap)[] = ["pointerdown", "keydown", "touchstart"];
    for (const ev of events) {
      window.addEventListener(ev, handler, { passive: true, capture: true });
    }
    this.unlockCleanup = () => {
      for (const ev of events) {
        window.removeEventListener(ev, handler, { capture: true });
      }
    };
  }

  private ensureContext(): AudioContext | null {
    if (typeof window === "undefined") return null;
    if (!this.ctx) {
      const AudioCtx =
        window.AudioContext ||
        (window as unknown as { webkitAudioContext?: typeof AudioContext }).webkitAudioContext;
      if (!AudioCtx) return null;
      try {
        this.ctx = new AudioCtx();
      } catch {
        return null;
      }
    }
    return this.ctx;
  }

  unlock(): void {
    const ctx = this.ensureContext();
    if (!ctx) return;
    if (ctx.state === "suspended") {
      ctx.resume().then(() => {
        this.unlocked = true;
      }).catch(() => {});
    } else if (ctx.state === "running") {
      this.unlocked = true;
    }
  }

  setSkin(skin: LoadedSkin | null): void {
    this.skin = skin;
    this.preset = skin?.manifest.soundSynthPreset ?? "bunny";
    this.bufferCache.clear();
    this.loadingKeys.clear();
  }

  setVolume(volume: number): void {
    this.volume = this.clampVolume(volume);
  }

  getVolume(): number {
    return this.volume;
  }

  setMuted(muted: boolean): void {
    this.muted = Boolean(muted);
  }

  isMuted(): boolean {
    return this.muted;
  }

  async preloadCue(cue: string): Promise<AudioBuffer | null> {
    if (!this.skin) return null;
    const cached = this.bufferCache.get(cue);
    if (cached) return cached;
    if (this.loadingKeys.has(cue)) return null;

    const ctx = this.ensureContext();
    if (!ctx) return null;

    const rawBuf = this.skin.soundBuffers?.[cue];
    const url = this.skin.soundUrls?.[cue];
    if (!rawBuf && !url) return null;

    this.loadingKeys.add(cue);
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
      this.bufferCache.set(cue, decoded);
      return decoded;
    } catch {
      return null;
    } finally {
      this.loadingKeys.delete(cue);
    }
  }

  play(cue: string | null | undefined, volumeOverride?: number): boolean {
    if (!cue || this.muted) return false;
    const skinScale = this.skin?.manifest.volumeScale ?? 1;
    const gain = this.clampVolume(volumeOverride ?? this.volume) * skinScale;
    if (gain <= 0.001) return false;

    // Anti-spam throttle per cue (60ms)
    const now = typeof performance !== "undefined" ? performance.now() : Date.now();
    const prev = this.lastPlayedAt.get(cue) ?? 0;
    if (now - prev < 60) return false;
    this.lastPlayedAt.set(cue, now);

    const ctx = this.ensureContext();
    if (!ctx) return false;
    if (ctx.state === "suspended") {
      ctx.resume().catch(() => {});
    }

    const cached = this.bufferCache.get(cue);
    if (cached) {
      this.playBuffer(ctx, cached, gain);
      return true;
    }

    // Trigger background load for future plays, and play immediate clean synth fallback now
    if (this.skin?.soundBuffers?.[cue] || this.skin?.soundUrls?.[cue]) {
      void this.preloadCue(cue);
    }
    this.playSynthFallback(ctx, cue, gain);
    return true;
  }

  private playBuffer(ctx: AudioContext, buf: AudioBuffer, gainVal: number): void {
    try {
      const src = ctx.createBufferSource();
      src.buffer = buf;
      const g = ctx.createGain();
      g.gain.value = gainVal;
      src.connect(g);
      g.connect(ctx.destination);
      src.start();
    } catch {
      // Ignore audio hardware errors gracefully
    }
  }

  private playSynthFallback(ctx: AudioContext, cue: string, gainVal: number): void {
    try {
      const t = ctx.currentTime;
      const baseFreq =
        this.preset === "cat" ? 560 : this.preset === "sheep" ? 310 : this.preset === "dog" ? 260 : 480;
      const osc = ctx.createOscillator();
      const g = ctx.createGain();
      osc.connect(g);
      g.connect(ctx.destination);

      let dur = 0.14;
      const peak = Math.min(0.28, gainVal * 0.28);

      switch (cue) {
        case "left_paw":
        case "right_paw":
          osc.type = "triangle";
          osc.frequency.setValueAtTime(baseFreq * 1.15, t);
          osc.frequency.exponentialRampToValueAtTime(baseFreq * 0.55, t + 0.09);
          dur = 0.095;
          break;
        case "both_paws":
          osc.type = "sawtooth";
          osc.frequency.setValueAtTime(baseFreq * 0.9, t);
          osc.frequency.exponentialRampToValueAtTime(baseFreq * 0.35, t + 0.18);
          dur = 0.19;
          break;
        case "voice":
          osc.type = this.preset === "bunny" ? "triangle" : "sine";
          osc.frequency.setValueAtTime(baseFreq * 0.95, t);
          osc.frequency.exponentialRampToValueAtTime(baseFreq * 1.55, t + 0.09);
          osc.frequency.exponentialRampToValueAtTime(baseFreq * 1.1, t + 0.22);
          dur = 0.24;
          break;
        case "purr_turn":
          osc.type = "sine";
          osc.frequency.setValueAtTime(baseFreq * 1.1, t);
          osc.frequency.exponentialRampToValueAtTime(baseFreq * 1.65, t + 0.22);
          dur = 0.25;
          break;
        case "spin_fall":
          osc.type = "sine";
          osc.frequency.setValueAtTime(baseFreq * 1.5, t);
          osc.frequency.exponentialRampToValueAtTime(baseFreq * 0.35, t + 0.32);
          dur = 0.34;
          break;
        case "roll":
          osc.type = "sine";
          osc.frequency.setValueAtTime(baseFreq * 0.7, t);
          osc.frequency.linearRampToValueAtTime(baseFreq * 1.05, t + 0.1);
          dur = 0.11;
          break;
        case "sleep":
          osc.type = "sine";
          osc.frequency.setValueAtTime(220, t);
          osc.frequency.linearRampToValueAtTime(170, t + 0.32);
          dur = 0.34;
          break;
        case "wake_up":
          osc.type = "triangle";
          osc.frequency.setValueAtTime(baseFreq * 0.85, t);
          osc.frequency.exponentialRampToValueAtTime(baseFreq * 1.45, t + 0.13);
          dur = 0.15;
          break;
        case "loading":
          osc.type = "triangle";
          osc.frequency.setValueAtTime(340, t);
          osc.frequency.exponentialRampToValueAtTime(480, t + 0.12);
          dur = 0.13;
          break;
        case "drag_toy":
          osc.type = "square";
          osc.frequency.setValueAtTime(620, t);
          osc.frequency.exponentialRampToValueAtTime(420, t + 0.08);
          dur = 0.09;
          break;
        default:
          osc.type = "sine";
          osc.frequency.setValueAtTime(baseFreq, t);
          dur = 0.08;
      }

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
    if (this.unlockCleanup) {
      this.unlockCleanup();
      this.unlockCleanup = null;
    }
    this.bufferCache.clear();
    if (this.ctx) {
      this.ctx.close().catch(() => {});
      this.ctx = null;
    }
  }
}
