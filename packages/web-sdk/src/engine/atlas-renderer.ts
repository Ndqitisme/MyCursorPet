/**
 * AtlasRenderer — Renders packed WebP/PNG sprite sheets locked to baselineY,
 * with automatic horizontal mirror (flipX) for SE/E/NE, zero-RAM 70–110ms
 * clip/view crossfade, ground shadow, comic speech bubbles, vector particles
 * (hearts/stars/Zzz/sweat/dust/pointer-targeted impacts), and draggable props.
 */

import {
  CANONICAL_DIRECTION_MAP,
  type ActId,
  type AtlasFrameRect,
  type CanvasImageLike,
  type Direction8,
  type EffectId,
  type LoadedSkin,
  type SkinState,
} from "../types.js";

export interface AtlasRenderOptions {
  /** Logical canvas X anchor (horizontal ground center) */
  x: number;
  /** Logical canvas Y anchor (ground contact baseline) */
  y: number;
  /** Logical display size in CSS px */
  size: number;
  state: SkinState;
  /** Extra movement drawn in place of the state's own animation */
  act?: ActId | null;
  direction: Direction8;
  /** Frame index (if omitted, computed from phase, timeMs & manifest fps) */
  frameIndex?: number;
  /** Normalized loop phase [0, 1) for continuous distance-coupled stride playback */
  phase?: number;
  /** Playback elapsed ms (for auto frame index) */
  timeMs?: number;
  /** Optional rotation in degrees (used for roll state) */
  rollAngleDeg?: number;
  /** Explicit flipX override */
  flipX?: boolean;
  /** Optional runtime motion scaleX/scaleY/tiltDeg (e.g. flip-squeeze, squash spring, velocity bank) */
  scaleX?: number;
  scaleY?: number;
  tiltDeg?: number;
  /** Monotonic clock ms to enable zero-RAM 70-110ms clip/view transition crossfade (omit under reducedMotion) */
  nowMs?: number;
  /** Render debug red baselineY line */
  showBaseline?: boolean;
  opacity?: number;
}

export interface ResolvedAtlasFrame {
  frame: AtlasFrameRect;
  flipX: boolean;
  view: Direction8;
  frameCount: number;
}

export interface SpeechBubbleOptions {
  accentHex?: string;
  maxWidth?: number;
  opacity?: number;
}

type SpriteDraw = readonly [string, Direction8, CanvasImageLike, number, AtlasFrameRect, boolean, number | undefined];

const DEG_TO_RAD = Math.PI / 180;

export class AtlasRenderer {
  #skin: LoadedSkin | null = null;
  #last: SpriteDraw | null = null;
  #fade: readonly [SpriteDraw, number, number] | null = null;

  constructor(skin?: LoadedSkin | null) {
    if (skin) this.#skin = skin;
  }

  setSkin(skin: LoadedSkin | null): void {
    this.#skin = skin;
    this.#last = this.#fade = null;
  }

  resolveFrame(
    state: SkinState,
    direction: Direction8,
    frameIndex: number,
    act: ActId | null = null
  ): ResolvedAtlasFrame | null {
    const sk = this.#skin;
    if (!sk) return null;
    const animMap = act ? sk.acts?.frames[act] : sk.atlas?.frames?.[state];
    if (!animMap) return null;

    const animSpec: { loop: boolean; directional?: boolean; mirrorMap?: Partial<Record<Direction8, Direction8>> } | undefined = act
      ? sk.manifest.acts?.clips[act]
      : sk.manifest.animations[state];
    const cm = CANONICAL_DIRECTION_MAP[direction] ?? CANONICAL_DIRECTION_MAP.S;
    const mappedDir = animSpec?.mirrorMap?.[direction];

    let view: Direction8 = direction;
    let flipX = false;
    let seq = animMap[direction];
    if (!seq && mappedDir && animMap[mappedDir]) {
      seq = animMap[mappedDir];
      flipX = mappedDir !== direction;
      view = mappedDir;
    } else if (!seq && animMap[cm.view]) {
      seq = animMap[cm.view];
      flipX = cm.flipX;
      view = cm.view;
    } else if (!seq) {
      view = animMap.S ? "S" : (Object.keys(animMap)[0] as Direction8);
      seq = view ? animMap[view] : undefined;
      flipX = Boolean(animSpec?.directional && cm.flipX);
    }
    if (!seq?.length) return null;

    const idx = animSpec?.loop ?? true
      ? ((Math.floor(frameIndex) % seq.length) + seq.length) % seq.length
      : Math.max(0, Math.min(seq.length - 1, Math.floor(frameIndex)));
    return { frame: seq[idx], flipX, view, frameCount: seq.length };
  }

  render(ctx: CanvasRenderingContext2D, opts: AtlasRenderOptions): boolean {
    const { x, y, size, state, act, direction, frameIndex, rollAngleDeg, opacity, nowMs } = opts;
    const sk = this.#skin;
    if (!sk) return false;
    const acts = act ? sk.acts : undefined;
    const img = act ? acts?.image : sk.atlasImage;
    const frameW = act ? (acts?.frameWidth ?? sk.atlas?.frameWidth) : sk.atlas?.frameWidth;
    if (!img || !frameW) return false;

    const fps = (act ? sk.manifest.acts?.clips[act] : sk.manifest.animations[state])?.fps ?? 16;
    let resolved = this.resolveFrame(state, direction, frameIndex ?? Math.floor(((opts.timeMs ?? 0) / 1000) * fps), act);
    if (!resolved) return false;

    const scrub3D = state === "roll" && !act && rollAngleDeg !== undefined && resolved.frameCount >= 12;
    const phase = frameIndex === undefined ? (scrub3D ? rollAngleDeg! / 360 : opts.phase) : undefined;
    if (phase !== undefined) {
      resolved = this.resolveFrame(state, direction, Math.floor((((phase % 1) + 1) % 1) * resolved.frameCount), act) ?? resolved;
    }

    const flipX = opts.flipX ?? resolved.flipX;
    const key = act ?? state;
    const cur: SpriteDraw = [
      key,
      resolved.view,
      img,
      frameW,
      resolved.frame,
      flipX,
      state === "roll" && rollAngleDeg !== undefined && !scrub3D ? rollAngleDeg : undefined,
    ];

    let prevA = 0;
    let curA = 1;
    if (nowMs !== undefined) {
      const prev = this.#last;
      if (prev && (prev[0] !== key || prev[1] !== cur[1] || prev[5] !== flipX)) {
        const dur = key === "roll" || prev[0] === "roll" ? 95 : key !== prev[0] ? 85 : 70;
        this.#fade = [prev, nowMs - 8, dur];
      }
      if (this.#fade) {
        const u = (nowMs - this.#fade[1]) / this.#fade[2];
        if (u >= 1 || u < 0) this.#fade = null;
        else {
          curA = u * u * (3 - 2 * u);
          prevA = 1 - curA;
        }
      }
      this.#last = cur;
    } else {
      this.#last = this.#fade = null;
    }

    ctx.save();
    if (opacity !== undefined && opacity < 1) ctx.globalAlpha *= opacity;
    ctx.translate(x, y);

    const tDeg = opts.tiltDeg ?? 0;
    const sx0 = opts.scaleX ?? 1;
    const sy0 = opts.scaleY ?? 1;
    for (let pi = this.#fade && prevA > 0.01 ? 0 : 1; pi < 2; pi++) {
      const d = pi ? cur : this.#fade![0];
      const alpha = pi ? curA : prevA;
      if (alpha <= 0.01) continue;
      const [, , dImg, dFW, f, dFlip, rDeg] = d;
      const sc = size / dFW;
      const dw = f.w * sc;
      const dh = f.h * sc;
      const ax = (f.anchorX - (f.offsetX ?? 0)) * sc;
      const ay = (f.anchorY - (f.offsetY ?? 0)) * sc;
      ctx.save();
      if (alpha < 1) ctx.globalAlpha *= alpha;
      if (rDeg !== undefined) {
        const spinY = f.offsetY === undefined ? -size * 0.42 : dh / 2 - ay;
        const spinX = f.offsetX === undefined ? 0 : (dw / 2 - ax) * (dFlip ? -1 : 1);
        ctx.translate(spinX, spinY);
        ctx.rotate(rDeg * DEG_TO_RAD);
        ctx.translate(-spinX, -spinY);
      } else if (tDeg) {
        ctx.rotate(tDeg * DEG_TO_RAD);
      }
      const sx = (dFlip ? -1 : 1) * sx0;
      if (sx !== 1 || sy0 !== 1) ctx.scale(sx, sy0);
      ctx.imageSmoothingQuality = "high";
      ctx.drawImage(dImg, f.x, f.y, f.w, f.h, -ax, -ay, dw, dh);
      ctx.restore();
    }

    if (opts.showBaseline) {
      ctx.strokeStyle = "rgba(239, 68, 68, 0.85)";
      ctx.lineWidth = 1.5;
      ctx.setLineDash([4, 3]);
      ctx.beginPath();
      ctx.moveTo(-size * 0.45, 0);
      ctx.lineTo(size * 0.45, 0);
      ctx.stroke();
    }

    ctx.restore();
    return true;
  }

  renderShadow(
    ctx: CanvasRenderingContext2D,
    x: number,
    y: number,
    size: number,
    shadowRgba = "rgba(15, 23, 42, 0.16)",
    squash = 1
  ): void {
    ctx.save();
    ctx.fillStyle = shadowRgba;
    ctx.beginPath();
    ctx.ellipse(x, y - 1, size * 0.28 * squash, size * 0.08 * squash, 0, 0, Math.PI * 2);
    ctx.fill();
    ctx.restore();
  }

  renderSpeechBubble(
    ctx: CanvasRenderingContext2D,
    x: number,
    y: number,
    text: string,
    opts: SpeechBubbleOptions = {}
  ): void {
    if (!text) return;
    ctx.save();
    if (opts.opacity !== undefined) ctx.globalAlpha *= opts.opacity;

    ctx.font = '700 12px "Be Vietnam Pro", system-ui, sans-serif';
    const boxW = Math.max(44, Math.min(opts.maxWidth ?? 160, Math.ceil(ctx.measureText(text).width)) + 20);
    const bx = x - boxW * 0.5;
    const by = y - 36;

    ctx.fillStyle = "rgba(15, 23, 42, 0.14)";
    ctx.beginPath();
    ctx.roundRect(bx + 1, by + 2, boxW, 26, 10);
    ctx.fill();

    ctx.fillStyle = "#FFFFFF";
    ctx.strokeStyle = "#2A303C";
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.roundRect(bx, by, boxW, 26, 10);
    ctx.fill();
    ctx.stroke();

    ctx.beginPath();
    ctx.moveTo(x - 5, by + 25);
    ctx.lineTo(x, by + 33);
    ctx.lineTo(x + 5, by + 25);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();

    ctx.fillRect(x - 4.5, by + 23.5, 9, 3);
    ctx.fillStyle = "#181A1F";
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    ctx.fillText(text, x, by + 13.5, boxW - 14);
    ctx.restore();
  }

  renderEffects(
    ctx: CanvasRenderingContext2D,
    effect: EffectId,
    x: number,
    y: number,
    size: number,
    timeMs: number,
    stateElapsedMs: number,
    flipX = false,
    atTarget = false
  ): void {
    if (effect === "none" || effect === "speech_bubble") return;
    ctx.save();
    const s = size / 64;

    if (effect === "zzz") {
      ctx.font = `700 ${Math.round(11 * s)}px "Be Vietnam Pro", system-ui, sans-serif`;
      ctx.textAlign = "center";
      ctx.textBaseline = "middle";
      for (let i = 0; i < 3; i++) {
        const phase = (timeMs / 1600 + i / 3) % 1;
        const alpha = phase < 0.2 ? phase / 0.2 : phase > 0.75 ? (1 - phase) / 0.25 : 1;
        ctx.save();
        ctx.globalAlpha = Math.max(0, Math.min(1, alpha));
        ctx.translate(x + (14 + phase * 18 + Math.sin(phase * 6) * 4) * s, y - (24 + phase * 34) * s);
        ctx.scale(0.75 + phase * 0.45, 0.75 + phase * 0.45);
        ctx.lineWidth = 3;
        ctx.strokeStyle = "#FFFFFF";
        ctx.strokeText("Z", 0, 0);
        ctx.fillStyle = "#475569";
        ctx.fillText("Z", 0, 0);
        ctx.restore();
      }
    } else if (effect === "hearts") {
      for (let i = 0; i < 4; i++) {
        const phase = (stateElapsedMs / 950 + i * 0.25) % 1;
        const angle = -Math.PI * 0.5 + (i - 1.5) * 0.42;
        const dist = (18 + phase * 34) * s;
        const r = (4.5 + (1 - phase) * 2.5) * s;
        ctx.save();
        ctx.globalAlpha = Math.max(0, phase > 0.7 ? (1 - phase) / 0.3 : 1);
        ctx.translate(x + Math.cos(angle) * dist, y - 28 * s + Math.sin(angle) * dist * 0.85);
        ctx.fillStyle = i % 2 === 0 ? "#F5B731" : "#F472B6";
        ctx.strokeStyle = "#FFFFFF";
        ctx.lineWidth = 1.6;
        ctx.beginPath();
        ctx.moveTo(0, r * 0.6);
        ctx.bezierCurveTo(-r * 1.4, -r * 0.4, -r * 0.7, -r * 1.4, 0, -r * 0.45);
        ctx.bezierCurveTo(r * 0.7, -r * 1.4, r * 1.4, -r * 0.4, 0, r * 0.6);
        ctx.fill();
        ctx.stroke();
        ctx.restore();
      }
    } else if (effect === "stars") {
      ctx.fillStyle = "#F5B731";
      ctx.strokeStyle = "#2A303C";
      ctx.lineWidth = 1.2;
      for (let i = 0; i < 3; i++) {
        const a = timeMs / 240 + (i * Math.PI * 2) / 3;
        const sx = x + Math.cos(a) * 22 * s;
        const sy = y - 48 * s + Math.sin(a) * 6 * s;
        ctx.beginPath();
        for (let k = 0; k < 10; k++) {
          const r = (k % 2 === 0 ? 5 : 2.2) * s;
          const t = (k * Math.PI) / 5 - Math.PI / 2;
          if (k === 0) ctx.moveTo(sx + Math.cos(t) * r, sy + Math.sin(t) * r);
          else ctx.lineTo(sx + Math.cos(t) * r, sy + Math.sin(t) * r);
        }
        ctx.closePath();
        ctx.fill();
        ctx.stroke();
      }
    } else if (effect === "sweat") {
      const phase = (timeMs / 650) % 1;
      const sx = x + 22 * s;
      const sy = y - (44 - phase * 14) * s;
      ctx.globalAlpha = 1 - phase * 0.75;
      ctx.fillStyle = "#38BDF8";
      ctx.strokeStyle = "#FFFFFF";
      ctx.lineWidth = 1.6;
      ctx.beginPath();
      ctx.moveTo(sx, sy - 5 * s);
      ctx.quadraticCurveTo(sx + 4.5 * s, sy + 2 * s, sx, sy + 5 * s);
      ctx.quadraticCurveTo(sx - 4.5 * s, sy + 2 * s, sx, sy - 5 * s);
      ctx.fill();
      ctx.stroke();
    } else if (effect === "dust") {
      ctx.fillStyle = "#F1F5F9";
      ctx.strokeStyle = "rgba(42, 48, 60, 0.55)";
      ctx.lineWidth = Math.max(1, 1.2 * s);
      for (let i = 0; i < 3; i++) {
        const phase = (timeMs / 420 + i * 0.33) % 1;
        ctx.globalAlpha = (1 - phase) * 0.86;
        ctx.beginPath();
        ctx.arc(x - (11 + phase * 19) * s * (flipX ? 1 : -1), y - (3 + phase * 9) * s, (3.4 + phase * 4.2) * s, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();
      }
    } else if (effect === "impact_left" || effect === "impact_right" || effect === "impact_both") {
      const t = stateElapsedMs - 110;
      if (t >= 0 && t <= 220) {
        const p = t / 220;
        const both = effect === "impact_both";
        const d = atTarget ? 0.12 : 0.2;
        const offsets = both ? [-d, d] : [atTarget ? 0 : effect === "impact_left" ? -d : d];
        const iy = atTarget ? y : y - 0.14 * size;
        const rk = both && atTarget ? 1.45 : 1;
        const alpha = Math.max(0, 1 - p);
        ctx.strokeStyle = both ? "#F97316" : "#F5B731";
        ctx.globalAlpha = alpha * 0.6;
        ctx.lineWidth = 1.6 * rk * s;
        ctx.beginPath();
        ctx.ellipse(x + (both ? 0 : offsets[0] * size), atTarget ? y : y - 2 * s, (8 + p * 14) * rk * s, (3 + p * 5) * rk * s, 0, 0, Math.PI * 2);
        ctx.stroke();

        ctx.globalAlpha = alpha;
        ctx.lineWidth = 2.2 * s;
        ctx.lineCap = "round";
        for (const off of offsets) {
          const ix = x + off * size;
          for (let i = 0; i < 5; i++) {
            const ang = (i / 5) * Math.PI * 2 + 0.2;
            const r0 = (4 + p * 6) * s;
            const r1 = (10 + p * 11) * s;
            ctx.beginPath();
            ctx.moveTo(ix + Math.cos(ang) * r0, iy + Math.sin(ang) * r0);
            ctx.lineTo(ix + Math.cos(ang) * r1, iy + Math.sin(ang) * r1);
            ctx.stroke();
          }
        }
      }
    }

    ctx.restore();
  }

  renderProp(
    ctx: CanvasRenderingContext2D,
    propImg: CanvasImageLike | null,
    x: number,
    y: number,
    size = 36,
    angleRad = 0,
    propId = "carrot"
  ): void {
    ctx.save();
    ctx.translate(x, y);
    ctx.rotate(angleRad);
      if (propImg) {
      ctx.imageSmoothingQuality = "high";
      ctx.drawImage(propImg, -size * 0.5, -size * 0.5, size, size);
    } else if (propId.includes("yarn")) {
      const r = size * 0.42;
      ctx.fillStyle = "#14B8A6";
      ctx.strokeStyle = "#2A303C";
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.arc(0, 0, r, 0, Math.PI * 2);
      ctx.fill();
      ctx.stroke();
      ctx.strokeStyle = "#99F6E4";
      ctx.lineWidth = 1.8;
      ctx.beginPath();
      ctx.arc(-r * 0.2, 0, r * 0.65, -0.8, 1.4);
      ctx.stroke();
    } else {
      const s = size / 36;
      ctx.fillStyle = "#F97316";
      ctx.strokeStyle = "#2A303C";
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.moveTo(-14 * s, 6 * s);
      ctx.quadraticCurveTo(0, -10 * s, 10 * s, -6 * s);
      ctx.quadraticCurveTo(14 * s, 0, 8 * s, 6 * s);
      ctx.quadraticCurveTo(-2 * s, 10 * s, -14 * s, 6 * s);
      ctx.closePath();
      ctx.fill();
      ctx.stroke();
      ctx.fillStyle = "#22C55E";
      ctx.beginPath();
      ctx.ellipse(12 * s, -5 * s, 5 * s, 3 * s, -0.5, 0, Math.PI * 2);
      ctx.ellipse(13 * s, 1 * s, 5 * s, 3 * s, 0.3, 0, Math.PI * 2);
      ctx.fill();
    }
    ctx.restore();
  }
}
