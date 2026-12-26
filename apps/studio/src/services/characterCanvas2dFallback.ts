/**
 * Graceful Canvas2D fallback renderer for CustomizeTab when WebGL2 / OffscreenCanvas is unavailable.
 * Projects the exact 3D capsule skeleton from characterRig.ts with painter's depth sorting,
 * soft shading, facial features, white sticker border, and ground shadow.
 */
import type { CanonicalView5 } from '@mycursorpet/web';
import { isDark, toRgb, type CharacterDesign } from './characterDesign';
import {
  CLIPS,
  MATERIAL,
  apply,
  buildCapsules,
  mul,
  rot,
  transpose,
  type Capsule,
  type FrameSpec,
  type Vec,
} from './characterRig';
import { BASELINE, FRAME, canvas, opaqueBounds, type TrimmedFrame } from './skinPack';

const SPAN = 1.8;
const PITCH = (16 * Math.PI) / 180;

function rgbCss(hex: string, shade = 1): string {
  const [r, g, b] = toRgb(hex);
  return `rgb(${Math.max(0, Math.min(255, Math.round(r * shade)))},${Math.max(0, Math.min(255, Math.round(g * shade)))},${Math.max(0, Math.min(255, Math.round(b * shade)))})`;
}

function mixHex(aHex: string, bHex: string, t: number): string {
  const a = toRgb(aHex);
  const b = toRgb(bHex);
  return `rgb(${Math.round(a[0] + (b[0] - a[0]) * t)},${Math.round(a[1] + (b[1] - a[1]) * t)},${Math.round(a[2] + (b[2] - a[2]) * t)})`;
}

function drawTaperedCapsule(
  ctx: CanvasRenderingContext2D,
  ax: number,
  ay: number,
  ra: number,
  bx: number,
  by: number,
  rb: number,
  fill: string | CanvasGradient,
  stroke?: string,
  lineWidth = 0
): void {
  const dx = bx - ax;
  const dy = by - ay;
  const dist = Math.hypot(dx, dy);

  ctx.beginPath();
  if (dist < 0.5 || Math.abs(ra - rb) >= dist) {
    const r = Math.max(ra, rb);
    const cx = ra >= rb ? ax : bx;
    const cy = ra >= rb ? ay : by;
    ctx.arc(cx, cy, Math.max(1, r), 0, Math.PI * 2);
  } else {
    const ang = Math.atan2(dy, dx);
    const sinTheta = Math.max(-0.98, Math.min(0.98, (ra - rb) / dist));
    const spread = Math.acos(sinTheta);
    ctx.arc(ax, ay, Math.max(1, ra), ang - spread, ang + spread, true);
    ctx.arc(bx, by, Math.max(1, rb), ang + spread, ang - spread, true);
    ctx.closePath();
  }
  ctx.fillStyle = fill;
  ctx.fill();
  if (stroke && lineWidth > 0) {
    ctx.strokeStyle = stroke;
    ctx.lineWidth = lineWidth;
    ctx.stroke();
  }
}

export class CharacterCanvas2DFallback {
  frame(
    design: CharacterDesign,
    clipId: string,
    view: CanonicalView5,
    index: number,
    unit: number,
    yawOverride?: number
  ): TrimmedFrame {
    const clip = CLIPS[clipId]!;
    const raw = clip.frame(view, index);
    const spec = yawOverride !== undefined ? { ...raw, yaw: yawOverride } : raw;
    return this.renderSpec(design, spec, clip.shadow, unit);
  }

  clip(design: CharacterDesign, clipId: string, view: CanonicalView5): TrimmedFrame[] {
    const clip = CLIPS[clipId]!;
    return Array.from({ length: clip.frames }, (_, i) =>
      this.renderSpec(design, clip.frame(view, i), clip.shadow, 2)
    );
  }

  private renderSpec(
    design: CharacterDesign,
    spec: FrameSpec,
    shadow: boolean,
    unit: number
  ): TrimmedFrame {
    const k = Math.max(1, unit / 2);
    const out = Math.round(FRAME * k);
    const pixel = SPAN / out;
    const cx = out * 0.5;
    const groundY = BASELINE * k - 3 * k;

    const { pose, yaw, eyes, ball } = spec;
    const tilt = rot(...(pose.br as [number, number, number]));
    const pivot =
      Math.abs(pose.br[2]!) > 0.01
        ? [0, 0.34, 0]
        : [pose.pelvis[0]!, pose.pelvis[1]! - 0.12, pose.pelvis[2]!];
    const camera = mul(rot(0, PITCH), rot((-yaw * Math.PI) / 180));
    const axes = mul(camera, tilt);
    const untilt = transpose(tilt);
    const sub = (a: Vec, b: Vec): Vec => a.map((v, i) => v - b[i]!);
    const add = (a: Vec, b: Vec): Vec => a.map((v, i) => v + b[i]!);
    const pivot2D = apply(camera, pivot);

    const project = (pt: Vec): [number, number, number] => {
      const v = add(apply(axes, sub(pt, pivot)), pivot2D);
      return [cx + v[0]! / pixel, groundY - v[1]! / pixel, v[2]!];
    };

    const capsules = buildCapsules(
      pose,
      design,
      ball && add(apply(untilt, sub(ball, pivot)), pivot)
    );

    // Draw bare character into work canvas
    const [bare, bctx] = canvas(out, out);
    const darkFur = isDark(design.colors.fur);

    type ProjectedCap = {
      cap: Capsule;
      a: [number, number, number];
      b: [number, number, number];
      ra: number;
      rb: number;
      depth: number;
    };

    const projected: ProjectedCap[] = capsules
      .filter((cap) => cap.material !== MATERIAL.notch)
      .map((cap) => {
        const a = project(cap.a);
        const b = project(cap.b);
        return {
          cap,
          a,
          b,
          ra: cap.ra / pixel,
          rb: cap.rb / pixel,
          depth: (a[2] + b[2]) * 0.5,
        };
      })
      .sort((u, v) => u.depth - v.depth);

    for (const item of projected) {
      let baseHex = design.colors.fur;
      if (item.cap.material === MATERIAL.sock || item.cap.material === MATERIAL.shin) {
        baseHex = design.colors.fur2;
      } else if (item.cap.material === MATERIAL.accessory) {
        baseHex = design.colors.acc;
      } else if (item.cap.material === MATERIAL.ball) {
        baseHex = '#F5B731';
      }

      // Soft top-lit gradient across the capsule (borderless interior blend like SDF raymarcher)
      const gx0 = (item.a[0] + item.b[0]) * 0.5;
      const gy0 = Math.min(item.a[1], item.b[1]) - Math.max(item.ra, item.rb);
      const gy1 = Math.max(item.a[1], item.b[1]) + Math.max(item.ra, item.rb);
      const grad = bctx.createLinearGradient(gx0, gy0, gx0, gy1);
      grad.addColorStop(0, darkFur ? mixHex(baseHex, '#5E657A', 0.24) : rgbCss(baseHex, 1.08));
      grad.addColorStop(0.55, baseHex);
      grad.addColorStop(1, darkFur ? rgbCss(baseHex, 0.72) : rgbCss(baseHex, 0.84));

      drawTaperedCapsule(
        bctx,
        item.a[0],
        item.a[1],
        item.ra,
        item.b[0],
        item.b[1],
        item.rb,
        grad
      );
    }

    // Belly / chest moon / patches markings when facing forward
    const headR = rot(...(pose.hr as [number, number, number]));
    const chestFwd = apply(axes, [0, 0, 1]);
    if (chestFwd[2]! > 0.15) {
      const bellyPt = project([pose.chest[0]!, pose.chest[1]! - 0.04, pose.chest[2]! + 0.14]);
      if (design.marks.belly) {
        bctx.fillStyle = design.colors.fur2;
        bctx.beginPath();
        bctx.ellipse(bellyPt[0], bellyPt[1], 0.11 / pixel, 0.13 / pixel, 0, 0, Math.PI * 2);
        bctx.fill();
      } else if (design.marks.moon) {
        bctx.fillStyle = design.colors.fur2;
        bctx.beginPath();
        bctx.arc(bellyPt[0], bellyPt[1], 0.06 / pixel, 0.2, Math.PI - 0.2);
        bctx.fill();
      }
      if (design.marks.patches) {
        const patchPt = project([pose.head[0]! - 0.12, pose.head[1]! + 0.08, pose.head[2]! + 0.1]);
        bctx.fillStyle = design.colors.patch;
        bctx.beginPath();
        bctx.ellipse(patchPt[0], patchPt[1], 0.08 / pixel, 0.06 / pixel, -0.3, 0, Math.PI * 2);
        bctx.fill();
      }
    }

    // Facial features when head faces camera
    const headFwd = apply(axes, apply(headR, [0, 0, 1]));
    if (headFwd[2]! > -0.1) {
      const H = (x: number, y: number, z: number): [number, number, number] =>
        project(add(pose.head, apply(headR, [x, y, z])));
      const eyeOpen = Math.max(0.08, pose.open[0] ?? 1);
      const eyeR = 0.058 / pixel;

      for (const side of [-1, 1]) {
        const ep = H(side * 0.105, 0.02, 0.22);
        if (eyes === 'closed' || eyeOpen < 0.2) {
          bctx.strokeStyle = design.colors.line;
          bctx.lineWidth = Math.max(1.5, 2.2 * k);
          bctx.lineCap = 'round';
          bctx.beginPath();
          bctx.arc(ep[0], ep[1] + eyeR * 0.1, eyeR * 0.85, 0.15 * Math.PI, 0.85 * Math.PI);
          bctx.stroke();
        } else if (eyes === 'happy') {
          bctx.strokeStyle = design.colors.line;
          bctx.lineWidth = Math.max(1.5, 2.4 * k);
          bctx.lineCap = 'round';
          bctx.beginPath();
          bctx.arc(ep[0], ep[1] + eyeR * 0.35, eyeR * 0.85, 1.15 * Math.PI, 1.85 * Math.PI);
          bctx.stroke();
        } else if (eyes === 'dizzy') {
          bctx.strokeStyle = design.colors.line;
          bctx.lineWidth = Math.max(1.5, 2.1 * k);
          bctx.beginPath();
          bctx.arc(ep[0], ep[1], eyeR * 0.72, 0, Math.PI * 1.75);
          bctx.stroke();
        } else {
          const eGrad = bctx.createLinearGradient(ep[0], ep[1] - eyeR, ep[0], ep[1] + eyeR);
          eGrad.addColorStop(0, design.colors.eyeTop);
          eGrad.addColorStop(1, design.colors.eyeBottom);
          bctx.fillStyle = eGrad;
          bctx.beginPath();
          bctx.ellipse(ep[0], ep[1], eyeR, eyeR * eyeOpen, 0, 0, Math.PI * 2);
          bctx.fill();

          // Pupil
          bctx.fillStyle = '#111318';
          bctx.beginPath();
          bctx.ellipse(
            ep[0],
            ep[1],
            design.pupil === 'slit' ? eyeR * 0.28 : eyeR * 0.56,
            eyeR * 0.72 * eyeOpen,
            0,
            0,
            Math.PI * 2
          );
          bctx.fill();

          // Crisp white catchlight
          bctx.fillStyle = '#FFFFFF';
          bctx.beginPath();
          bctx.arc(ep[0] - eyeR * 0.32, ep[1] - eyeR * 0.28 * eyeOpen, eyeR * 0.24, 0, Math.PI * 2);
          bctx.fill();
        }
      }

      // Nose & mouth
      const noseZ = design.muzzle === 'flat' ? 0.24 : 0.28;
      const np = H(0, -0.055, noseZ);
      bctx.fillStyle = design.colors.nose;
      bctx.beginPath();
      bctx.ellipse(np[0], np[1], 0.032 / pixel, 0.024 / pixel, 0, 0, Math.PI * 2);
      bctx.fill();

      const mp = H(0, -0.095, noseZ - 0.01);
      const mouthOpen = pose.mouth[0] ?? 0;
      if (mouthOpen > 0.15) {
        bctx.fillStyle = '#D96B78';
        bctx.beginPath();
        bctx.ellipse(mp[0], mp[1] + 2 * k, 0.036 / pixel, (0.042 * mouthOpen) / pixel, 0, 0, Math.PI * 2);
        bctx.fill();
      } else {
        bctx.strokeStyle = design.colors.line;
        bctx.lineWidth = Math.max(1.2, 1.7 * k);
        bctx.lineCap = 'round';
        bctx.beginPath();
        bctx.arc(mp[0] - 2.6 * k, mp[1] - 0.5 * k, 2.8 * k, 0.1 * Math.PI, 0.85 * Math.PI);
        bctx.stroke();
        bctx.beginPath();
        bctx.arc(mp[0] + 2.6 * k, mp[1] - 0.5 * k, 2.8 * k, 0.15 * Math.PI, 0.9 * Math.PI);
        bctx.stroke();
      }
    }

    // Re-center horizontally and ground-lock vertically onto baseline
    const rawBox = opaqueBounds(bctx);
    const [, fctx] = canvas(out, out);
    if (!rawBox) {
      return { image: new ImageData(1, 1), x: 0, y: 0 };
    }

    const shiftX = Math.round(out * 0.5 - (rawBox.x + rawBox.w * 0.5));
    const shiftY = Math.round(groundY - (rawBox.y + rawBox.h));

    // White sticker outline mask
    const [mask, mctx] = canvas(out, out);
    mctx.drawImage(bare, shiftX, shiftY);
    mctx.globalCompositeOperation = 'source-in';
    mctx.fillStyle = '#FFFFFF';
    mctx.fillRect(0, 0, out, out);

    // Ground contact shadow
    if (shadow) {
      fctx.fillStyle = 'rgba(15, 23, 42, 0.14)';
      fctx.beginPath();
      fctx.ellipse(
        out * 0.5,
        groundY + 1 * k,
        Math.max(16 * k, rawBox.w * 0.44),
        6.5 * k,
        0,
        0,
        Math.PI * 2
      );
      fctx.fill();
    }

    const borderPx = Math.max(2, Math.round(3.2 * k));
    for (let i = 0; i < 16; i++) {
      const a = (i / 16) * Math.PI * 2;
      fctx.drawImage(mask, Math.round(Math.cos(a) * borderPx), Math.round(Math.sin(a) * borderPx));
    }
    fctx.drawImage(bare, shiftX, shiftY);

    const v = opaqueBounds(fctx) ?? { x: 0, y: 0, w: out, h: out };
    return {
      image: fctx.getImageData(v.x, v.y, v.w, v.h),
      x: v.x,
      y: v.y,
    };
  }
}
