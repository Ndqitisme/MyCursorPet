/**
 * AtlasRenderer — Renders packed WebP/PNG sprite sheets locked to baselineY,
 * with automatic horizontal mirror (flipX) for SE/E/NE, ground shadow,
 * comic speech bubbles, vector particles (hearts/stars/Zzz/sweat/dust/impacts),
 * and draggable props.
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
  /** Frame index (if omitted, computed from timeMs & manifest fps) */
  frameIndex?: number;
  /** Playback elapsed ms (for auto frame index) */
  timeMs?: number;
  /** Optional rotation in degrees (used for roll state) */
  rollAngleDeg?: number;
  /** Explicit flipX override */
  flipX?: boolean;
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

const DEG_TO_RAD = Math.PI / 180;

export class AtlasRenderer {
  private skin: LoadedSkin | null = null;

  constructor(skin?: LoadedSkin | null) {
    if (skin) this.skin = skin;
  }

  setSkin(skin: LoadedSkin | null): void {
    this.skin = skin;
  }

  resolveFrame(
    state: SkinState,
    direction: Direction8,
    frameIndex: number,
    act: ActId | null = null
  ): ResolvedAtlasFrame | null {
    const animMap = act ? this.skin?.acts?.frames[act] : this.skin?.atlas?.frames?.[state];
    if (!animMap) return null;

    const animSpec: { loop: boolean; mirrorMap?: Partial<Record<Direction8, Direction8>> } | undefined = act
      ? this.skin?.manifest.acts?.clips[act]
      : this.skin?.manifest.animations[state];
    const cm = CANONICAL_DIRECTION_MAP[direction] ?? CANONICAL_DIRECTION_MAP.S;
    const mappedDir = animSpec?.mirrorMap?.[direction];

    let seq: AtlasFrameRect[] | undefined = animMap[direction];
    let flipX = false;
    let view: Direction8 = direction;

    if (!seq && mappedDir && animMap[mappedDir]) {
      seq = animMap[mappedDir];
      flipX = mappedDir !== direction;
      view = mappedDir;
    }
    if (!seq && animMap[cm.view]) {
      seq = animMap[cm.view];
      flipX = cm.flipX;
      view = cm.view;
    }
    if (!seq && animMap.S) {
      seq = animMap.S;
      flipX = cm.flipX;
      view = "S";
    }
    if (!seq || seq.length === 0) {
      const firstDir = Object.keys(animMap)[0] as Direction8 | undefined;
      if (!firstDir || !animMap[firstDir]?.length) return null;
      seq = animMap[firstDir]!;
      view = firstDir;
      flipX = cm.flipX;
    }

    const loop = animSpec?.loop ?? true;
    const idx = loop
      ? ((Math.floor(frameIndex) % seq.length) + seq.length) % seq.length
      : Math.max(0, Math.min(seq.length - 1, Math.floor(frameIndex)));

    return { frame: seq[idx], flipX, view, frameCount: seq.length };
  }

  /**
   * Draw an atlas sprite frame locked precisely to (anchorX, anchorY) / baselineY.
   * Returns true if drawn, false if atlas/frame is unavailable (caller can fallback to Rig25DRenderer).
   */
  render(ctx: CanvasRenderingContext2D, opts: AtlasRenderOptions): boolean {
    const img = opts.act ? this.skin?.acts?.image : this.skin?.atlasImage;
    const atlas = this.skin?.atlas;
    if (!img || !atlas) return false;

    const animSpec = opts.act ? this.skin?.manifest.acts?.clips[opts.act] : this.skin?.manifest.animations[opts.state];
    const fps = animSpec?.fps ?? 16;
    const frameIdx =
      opts.frameIndex !== undefined
        ? opts.frameIndex
        : Math.floor(((opts.timeMs ?? 0) / 1000) * fps);

    const resolved = this.resolveFrame(opts.state, opts.direction, frameIdx, opts.act);
    if (!resolved) return false;

    const { frame } = resolved;
    const flipX = opts.flipX ?? resolved.flipX;
    const scale = opts.size / atlas.frameWidth;

    const drawW = frame.w * scale;
    const drawH = frame.h * scale;
    const anchorPxX = (frame.anchorX - (frame.offsetX ?? 0)) * scale;
    const anchorPxY = (frame.anchorY - (frame.offsetY ?? 0)) * scale;

    ctx.save();
    if (opts.opacity !== undefined && opts.opacity < 1) {
      ctx.globalAlpha *= opts.opacity;
    }
    ctx.translate(opts.x, opts.y);

    // Draw sprite inside its own save/restore so roll rotation NEVER rotates baselineY
    ctx.save();
    if (opts.state === "roll" && opts.rollAngleDeg !== undefined) {
      // A trimmed frame shows where the body is: spin around its middle, not around a fixed height.
      const spinY = frame.offsetY === undefined ? -opts.size * 0.42 : drawH / 2 - anchorPxY;
      const spinX = frame.offsetX === undefined ? 0 : (drawW / 2 - anchorPxX) * (flipX ? -1 : 1);
      ctx.translate(spinX, spinY);
      ctx.rotate(opts.rollAngleDeg * DEG_TO_RAD);
      ctx.translate(-spinX, -spinY);
    }

    if (flipX) {
      ctx.scale(-1, 1);
    }

    ctx.drawImage(
      img,
      frame.x,
      frame.y,
      frame.w,
      frame.h,
      -anchorPxX,
      -anchorPxY,
      drawW,
      drawH
    );
    ctx.restore();

    // Always draw baselineY strictly horizontal in unrotated ground coordinates
    if (opts.showBaseline) {
      ctx.strokeStyle = "rgba(239, 68, 68, 0.85)";
      ctx.lineWidth = 1.5;
      ctx.setLineDash([4, 3]);
      ctx.beginPath();
      ctx.moveTo(-opts.size * 0.45, 0);
      ctx.lineTo(opts.size * 0.45, 0);
      ctx.stroke();
    }

    ctx.restore();
    return true;
  }

  /**
   * Soft elliptical ground-contact shadow underneath the character.
   */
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

  /**
   * Crisp vector comic speech bubble anchored above the character.
   */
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

    ctx.font = '700 12px "Be Vietnam Pro", "Nunito", system-ui, -apple-system, sans-serif';
    const maxW = opts.maxWidth ?? 160;
    const padX = 10;
    const measured = Math.min(maxW, Math.ceil(ctx.measureText(text).width));
    const boxW = Math.max(44, measured + padX * 2);
    const boxH = 26;
    const bx = x - boxW * 0.5;
    const by = y - boxH - 10;

    // Soft shadow
    ctx.fillStyle = "rgba(15, 23, 42, 0.14)";
    ctx.beginPath();
    ctx.roundRect(bx + 1, by + 2, boxW, boxH, 10);
    ctx.fill();

    // White bubble body + crisp charcoal border
    ctx.fillStyle = "#FFFFFF";
    ctx.strokeStyle = "#2A303C";
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.roundRect(bx, by, boxW, boxH, 10);
    ctx.fill();
    ctx.stroke();

    // Comic pointer tail
    ctx.beginPath();
    ctx.moveTo(x - 5, by + boxH - 1);
    ctx.lineTo(x, by + boxH + 7);
    ctx.lineTo(x + 5, by + boxH - 1);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();

    // Seam cover inside tail top
    ctx.fillStyle = "#FFFFFF";
    ctx.fillRect(x - 4.5, by + boxH - 2.5, 9, 3);

    // Label text
    ctx.fillStyle = "#181A1F";
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    ctx.fillText(text, x, by + boxH * 0.5 + 0.5, boxW - padX * 1.4);

    ctx.restore();
  }

  /**
   * Draw vector state particles (hearts, stars, Zzz, sweat, dust, paw impact bursts).
   */
  renderEffects(
    ctx: CanvasRenderingContext2D,
    effect: EffectId,
    x: number,
    y: number,
    size: number,
    timeMs: number,
    stateElapsedMs: number,
    flipX = false
  ): void {
    if (effect === "none" || effect === "speech_bubble") return;

    ctx.save();
    const s = size / 64;

    if (effect === "zzz") {
      ctx.font = `700 ${Math.round(11 * s)}px "Be Vietnam Pro", system-ui, sans-serif`;
      ctx.textAlign = "center";
      ctx.textBaseline = "middle";
      for (let i = 0; i < 3; i++) {
        const phase = ((timeMs / 1600) + i / 3) % 1;
        const zx = x + (14 + phase * 18 + Math.sin(phase * 6) * 4) * s;
        const zy = y - (24 + phase * 34) * s;
        const alpha = phase < 0.2 ? phase / 0.2 : phase > 0.75 ? (1 - phase) / 0.25 : 1;
        ctx.save();
        ctx.globalAlpha = Math.max(0, Math.min(1, alpha));
        ctx.translate(zx, zy);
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
        const phase = ((stateElapsedMs / 950) + i * 0.25) % 1;
        const angle = -Math.PI * 0.5 + (i - 1.5) * 0.42;
        const dist = (18 + phase * 34) * s;
        const hx = x + Math.cos(angle) * dist;
        const hy = y - 28 * s + Math.sin(angle) * dist * 0.85;
        const alpha = phase > 0.7 ? (1 - phase) / 0.3 : 1;
        const r = (4.5 + (1 - phase) * 2.5) * s;
        ctx.save();
        ctx.globalAlpha = Math.max(0, alpha);
        ctx.translate(hx, hy);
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
      const orbitY = y - 48 * s;
      for (let i = 0; i < 3; i++) {
        const a = (timeMs / 240) + (i * Math.PI * 2) / 3;
        const sx = x + Math.cos(a) * 22 * s;
        const sy = orbitY + Math.sin(a) * 6 * s;
        this.drawStar(ctx, sx, sy, 5 * s, 2.2 * s, "#F5B731", "#2A303C");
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
      for (let i = 0; i < 3; i++) {
        const phase = ((timeMs / 420) + i * 0.33) % 1;
        const dx = x - (11 + phase * 19) * s * (flipX ? 1 : -1);
        const dy = y - (3 + phase * 9) * s;
        const r = (3.4 + phase * 4.2) * s;
        ctx.globalAlpha = (1 - phase) * 0.86;
        ctx.fillStyle = "#F1F5F9";
        ctx.strokeStyle = "rgba(42, 48, 60, 0.55)";
        ctx.lineWidth = Math.max(1, 1.2 * s);
        ctx.beginPath();
        ctx.arc(dx, dy, r, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();
      }
    } else if (
      effect === "impact_left" ||
      effect === "impact_right" ||
      effect === "impact_both"
    ) {
      const p = Math.min(1, stateElapsedMs / 320);
      const alpha = 1 - p;
      const sideX = effect === "impact_left" ? -18 : effect === "impact_right" ? 18 : 0;
      const ix = x + sideX * s;
      const iy = y - 24 * s;
      const rays = effect === "impact_both" ? 8 : 5;
      ctx.globalAlpha = Math.max(0, alpha);
      ctx.strokeStyle = effect === "impact_both" ? "#F97316" : "#F5B731";
      ctx.lineWidth = 2.4 * s;
      ctx.lineCap = "round";
      for (let i = 0; i < rays; i++) {
        const ang = (i / rays) * Math.PI * 2 + 0.2;
        const r0 = (6 + p * 8) * s;
        const r1 = (13 + p * 14) * s;
        ctx.beginPath();
        ctx.moveTo(ix + Math.cos(ang) * r0, iy + Math.sin(ang) * r0);
        ctx.lineTo(ix + Math.cos(ang) * r1, iy + Math.sin(ang) * r1);
        ctx.stroke();
      }
    }

    ctx.restore();
  }

  private drawStar(
    ctx: CanvasRenderingContext2D,
    cx: number,
    cy: number,
    outerR: number,
    innerR: number,
    fill: string,
    stroke: string
  ): void {
    ctx.beginPath();
    for (let i = 0; i < 10; i++) {
      const r = i % 2 === 0 ? outerR : innerR;
      const a = (i * Math.PI) / 5 - Math.PI / 2;
      const px = cx + Math.cos(a) * r;
      const py = cy + Math.sin(a) * r;
      if (i === 0) ctx.moveTo(px, py);
      else ctx.lineTo(px, py);
    }
    ctx.closePath();
    ctx.fillStyle = fill;
    ctx.fill();
    ctx.strokeStyle = stroke;
    ctx.lineWidth = 1.2;
    ctx.stroke();
  }

  /**
   * Render a draggable prop (loaded sprite image or clean procedural carrot/yarn fallback).
   */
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
      // Crisp vector carrot fallback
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
