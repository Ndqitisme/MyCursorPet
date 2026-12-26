/**
 * Rig25DRenderer — 20-bone 2.5D skeletal renderer with damped ear/tail springs,
 * 8 facial expressions, z-order by compass view, high-craft procedural sticker
 * fallback, and vibrant Show Bones skeleton visualization (like sample1.mp4).
 *
 * Bone Coordinate Convention (unified with skins/snowball & skins/mochi-cat):
 * - Each bone's (x, y) is its screen-space bind offset relative to its parent.
 * - Each bone's rotationDeg is its world-space bind orientation (used for Show Bones vector).
 * - Keyframe deltas & damped spring angles accumulate into animRotDeg (0 deg at bind pose),
 *   which rotates child offsets and attached decomposed body-part sprites cleanly.
 */

import {
  BONE_NAMES,
  CANONICAL_DIRECTION_MAP,
  SKIN_STATES,
  STATE_DEFS,
  type CanonicalView5,
  type Direction8,
  type ExpressionId,
  type LoadedSkin,
  type RigAnimationDef,
  type RigBoneDef,
  type RigBonePoseDelta,
  type RigData,
  type RigKeyframe,
  type SkinState,
} from "../types.js";

export interface ComputedBoneWorld {
  id: string;
  parent: string | null;
  x: number;
  y: number;
  endX: number;
  endY: number;
  /** World-space bone direction (bind rotationDeg + animated rotation) */
  worldRotDeg: number;
  /** Accumulated animated rotation delta (0 deg at bind pose; used to rotate part PNGs) */
  animRotDeg: number;
  scaleX: number;
  scaleY: number;
  length: number;
  colorHex: string;
}

export interface ComputedRigPose {
  bones: ComputedBoneWorld[];
  boneMap: Record<string, ComputedBoneWorld>;
  expression: ExpressionId;
  view: CanonicalView5;
  flipX: boolean;
  canvasWidth: number;
  canvasHeight: number;
  baselineY: number;
}

export interface RigRenderOptions {
  /** Logical canvas X anchor (ground center) */
  x: number;
  /** Logical canvas Y anchor (ground baselineY) */
  y: number;
  /** Logical display size in CSS px (e.g. 64 or 220) */
  size: number;
  state: SkinState;
  direction: Direction8;
  /** Normalized progress [0..1] for deterministic scrubbing (Mechanism tab) */
  progress?: number;
  /** Playback time in ms (used when progress is omitted) */
  timeMs?: number;
  expression?: ExpressionId;
  showBones?: boolean;
  showBaseline?: boolean;
  rollAngleDeg?: number;
  flipX?: boolean;
  opacity?: number;
  /** Only render the bone overlay (useful when AtlasRenderer drew the sprite) */
  bonesOnly?: boolean;
}

/** Curled sleeping posture: x from the middle and y of a bone, then of its end where it has a fixed one. */
const CURLED_BONES: Record<string, [number, number, number?, number?]> = {
  pelvis: [24, 198],
  spine: [8, 186],
  chest: [-10, 178],
  neck: [-24, 174],
  head: [-34, 166],
  ear_l_base: [-20, 136],
  ear_l_tip: [2, 114, 20, 104],
  ear_r_base: [-8, 140],
  ear_r_tip: [20, 128, 44, 124],
  tail_base: [56, 194],
  tail_tip: [68, 186, 74, 178],
};

interface SpringState {
  angleDeg: number;
  velDeg: number;
}

const DEG_TO_RAD = Math.PI / 180;

function lerp(a: number, b: number, t: number): number {
  return a + (b - a) * t;
}

function clamp(v: number, min: number, max: number): number {
  return v < min ? min : v > max ? max : v;
}

function easeInOutQuad(t: number): number {
  return t < 0.5 ? 2 * t * t : 1 - Math.pow(-2 * t + 2, 2) / 2;
}

const BONE_COLORS = ["#F5B731", "#38BDF8", "#F472B6", "#4ADE80", "#FB923C", "#A78BFA"] as const;

type PoseTuple = readonly [boneIdx: number, y?: number | null, rot?: number | null, sx?: number | null, sy?: number | null, x?: number | null];

function buildKf(t: number, rows: readonly PoseTuple[]): RigKeyframe {
  const bones: Record<string, RigBonePoseDelta> = {};
  for (const [idx, y, rot, sx, sy, x] of rows) {
    const d: RigBonePoseDelta = {};
    if (x != null) d.x = x;
    if (y != null) d.y = y;
    if (rot != null) d.rotationDeg = rot;
    if (sx != null) d.scaleX = sx;
    if (sy != null) d.scaleY = sy;
    bones[BONE_NAMES[idx]] = d;
  }
  return { t, bones };
}

/**
 * Create a clean canonical 20-bone default rig matching core-spec/schemas/rig.schema.json
 * and the screen-space bind offset + world bind angle convention of skins/snowball & skins/mochi-cat.
 */
export function createDefaultRig(skinId = "snowball"): RigData {
  const c = skinId.includes("cat");
  // [boneIdx, parentIdx (-1=null), x, y, length, rotationDeg, colorIdx]
  const rawBones: readonly [number, number, number, number, number, number, number][] = [
    [0, -1, 128, 224, 0, 0, 0],
    [1, 0, 0, -26, 18, -90, 0],
    [2, 1, 0, -20, 22, -90, 0],
    [3, 2, 0, -18, 16, -90, 0],
    [4, 3, 0, -12, 12, -90, 0],
    [5, 4, 0, -18, 36, -90, 0],
    [6, 5, c ? -24 : -16, c ? -26 : -32, c ? 20 : 34, c ? -120 : -104, 1],
    [7, 6, c ? -10 : -8, c ? -18 : -32, c ? 14 : 28, c ? -125 : -98, 1],
    [8, 5, c ? 24 : 16, c ? -26 : -32, c ? 20 : 34, c ? -60 : -74, 2],
    [9, 8, c ? 10 : 10, c ? -18 : -30, c ? 14 : 26, c ? -55 : -42, 2],
    [10, 3, -22, 4, 16, 125, 3],
    [11, 10, -6, 14, 14, 100, 3],
    [12, 3, 22, 4, 16, 55, 3],
    [13, 12, 6, 14, 14, 80, 3],
    [14, 1, -18, 8, 14, 115, 4],
    [15, 14, -6, 14, 12, 180, 4],
    [16, 1, 18, 8, 14, 65, 4],
    [17, 16, 6, 14, 12, 0, 4],
    [18, 1, 28, 2, c ? 22 : 14, c ? -45 : -20, 5],
    [19, 18, c ? 14 : 12, c ? -18 : -6, c ? 18 : 12, c ? -70 : -12, 5],
  ];
  const bones: RigBoneDef[] = rawBones.map(([i, p, x, y, length, rotationDeg, ci]) => ({
    id: BONE_NAMES[i],
    parent: p < 0 ? null : BONE_NAMES[p],
    x,
    y,
    length,
    rotationDeg,
    colorHex: BONE_COLORS[ci],
    scaleX: 1,
    scaleY: 1,
  }));

  // Bone indices: 1=pelvis 2=spine 3=chest 5=head 6=ear_l 8=ear_r 10=arm_l 11=paw_l 12=arm_r 13=paw_r 14=leg_l 16=leg_r 18=tail
  const N = null;
  const frames: Record<SkinState, [number, ...[number, PoseTuple[]][]]> = {
    idle: [1400, [0, [[2, 0, N, 1, 1], [5, N, 0], [6, N, 0], [8, N, 0]]], [0.5, [[2, -3, N, 0.985, 1.03], [5, -2, 2], [6, N, -4], [8, N, 5]]]],
    walk: [420, [0, [[1, 0, N, 1.05, 0.94], [5, N, -3], [14, N, -16], [16, N, 14], [10, N, 14], [12, N, -14], [6, N, -8], [8, N, 8]]], [0.45, [[1, -12, N, 0.95, 1.07], [5, N, 4], [14, N, 20], [16, N, -20], [10, N, -18], [12, N, 18], [6, N, 10], [8, N, -10]]]],
    run: [260, [0, [[1, 2, N, 1.1, 0.89], [2, N, -10], [5, N, 6], [6, N, 22], [8, N, 26], [14, N, -28], [16, N, 24], [10, N, 24], [12, N, -22]]], [0.5, [[1, -18, N, 0.92, 1.1], [2, N, -14], [5, N, 8], [6, N, 30], [8, N, 34], [14, N, 30], [16, N, -28], [10, N, -26], [12, N, 26]]]],
    sit: [1800, [0, [[1, 6, N, 1.05, 0.94], [5, N, -4], [6, N, -10], [8, N, 12]]], [0.5, [[1, 8, N, 1.07, 0.91], [5, N, 5], [6, N, -15], [8, N, 16]]]],
    loading: [720, [0, [[1, 4, N, 1.05, 0.94], [5, 4, -2], [10, -6, 105, N, N, -4], [11, -32, 20, N, N, -6], [12, -6, -105, N, N, 4], [13, -32, -20, N, N, 6], [6, N, -8], [8, N, 8]]], [0.5, [[1, -4, N, 0.96, 1.04], [5, 0, 3], [10, -14, 140, N, N, -6], [11, -44, 10, N, N, -4], [12, -14, -140, N, N, 6], [13, -44, -10, N, N, 4], [6, N, 4], [8, N, -4]]]],
    lie_down: [2200, [0, [[1, 18, N, 1.18, 0.78], [2, N, 12], [5, N, -10], [6, N, -32], [8, N, 34]]], [0.5, [[1, 20, N, 1.2, 0.75], [2, N, 14], [5, N, -12], [6, N, -38], [8, N, 38]]]],
    sleep: [2600, [0, [[1, 12, N, 1.12, 0.82, 16], [2, 8, N, N, N, -10], [3, 10, N, N, N, -12], [5, 24, -6, N, N, -20], [6, 4, 54, N, N, 18], [8, 8, 68, N, N, 8], [10, 18, N, N, N, -6], [12, 18, N, N, N, -16], [18, 4, N, N, N, 16]]], [0.5, [[1, 9, N, 1.09, 0.86, 16], [2, 6, N, N, N, -10], [3, 8, N, N, N, -12], [5, 22, -4, N, N, -20], [6, 2, 50, N, N, 18], [8, 6, 64, N, N, 8], [10, 18, N, N, N, -6], [12, 18, N, N, N, -16], [18, 3, N, N, N, 16]]]],
    wake_up: [550, [0, [[1, 20, N, 1.18, 0.78], [6, N, -36], [8, N, 36]]], [0.45, [[1, -16, N, 0.91, 1.12], [6, N, 6], [8, N, -6], [10, N, 60], [12, N, -60]]], [1, [[1, 0, N, 1, 1], [6, N, 0], [8, N, 0]]]],
    stretch: [800, [0, [[1, 0, N, 1, 1]]], [0.4, [[1, -6, N, 0.89, 1.16], [2, N, -8], [10, N, 100], [12, N, -100], [6, N, 8], [8, N, -8]]], [1, [[1, 0, N, 1, 1], [2, N, 0], [10, N, 0], [12, N, 0]]]],
    left_paw: [350, [0, [[1, N, N, 1.06, 0.94], [10, N, -24], [5, N, -5]]], [0.35, [[1, -4, N, 0.96, 1.04], [2, N, -8], [10, N, 85], [11, N, 18], [5, N, 7]]], [1, [[1, 0, N, 1, 1], [2, N, 0], [10, N, 0], [5, N, 0]]]],
    right_paw: [350, [0, [[1, N, N, 1.06, 0.94], [12, N, 24], [5, N, 5]]], [0.35, [[1, -4, N, 0.96, 1.04], [2, N, 8], [12, N, -85], [13, N, -18], [5, N, -7]]], [1, [[1, 0, N, 1, 1], [2, N, 0], [12, N, 0], [5, N, 0]]]],
    both_paws: [550, [0, [[1, 6, N, 1.12, 0.88], [10, N, 105], [12, N, -105]]], [0.4, [[1, -18, N, 0.92, 1.1], [10, N, 130], [12, N, -130], [5, N, -6]]], [0.72, [[1, 5, N, 1.14, 0.86], [10, N, -28], [12, N, 28]]], [1, [[1, 0, N, 1, 1], [10, N, 0], [12, N, 0]]]],
    drag_toy: [360, [0, [[1, 0, N, 1.05, 0.95], [10, N, 38], [12, N, -38], [5, N, 4]]], [0.5, [[1, -9, N, 0.96, 1.05], [10, N, 48], [12, N, -48], [5, N, -4]]]],
    roll: [450, [0, [[1, 6, N, 1.08, 0.92], [6, N, -28], [8, N, 28]]], [0.5, [[1, 4, N, 1.05, 0.95], [6, N, -32], [8, N, 32]]]],
    voice: [700, [0, [[1, N, N, 1.08, 0.92], [5, N, -5]]], [0.3, [[1, -10, N, 0.92, 1.1], [5, N, 7], [10, N, 85], [12, N, -85], [6, N, -14], [8, N, 14]]], [0.7, [[1, -7, N, 0.95, 1.07], [5, N, -5], [10, N, 75], [12, N, -75]]], [1, [[1, 0, N, 1, 1], [5, N, 0], [10, N, 0], [12, N, 0]]]],
    purr_turn: [1100, [0, [[1, 0, N, 1, 1], [5, N, 0]]], [0.25, [[1, -9, N, 0.8, 1.07], [5, N, -10], [6, N, -18], [8, N, 18]]], [0.5, [[1, -12, N, 1.05, 1.04], [5, N, 10], [10, N, 65], [12, N, -65]]], [0.75, [[1, -7, N, 0.84, 1.06], [5, N, -8]]], [1, [[1, 0, N, 1, 1], [5, N, 0]]]],
    spin_fall: [1400, [0, [[1, 0, 0]]], [0.35, [[1, -14, 360], [10, N, 90], [12, N, -90]]], [0.65, [[1, 16, 445, 1.14, 0.86], [5, N, 16], [6, N, -36], [8, N, 38]]], [0.88, [[1, 14, 440, 1.12, 0.88], [5, N, 10]]], [1, [[1, 0, 360, 1, 1], [5, N, 0]]]],
  };
  const animations = {} as Record<SkinState, RigAnimationDef>;
  for (const state of SKIN_STATES) {
    const [durationMs, ...rows] = frames[state];
    const { loop, expression } = STATE_DEFS[state];
    const keyframes = rows.map(([t, bs]) => buildKf(t, bs));
    if (loop) keyframes.push({ t: 1, bones: keyframes[0].bones });
    animations[state] = { fps: 60, loop, durationMs, expression, interpolation: state === "roll" ? "linear" : "easeInOut", keyframes };
  }

  const springs = ([
    [6, 185, 14, 1, 0.35, 0.3, -42, 42],
    [7, 140, 12, 0.8, 0.45, 0.38, -52, 52],
    [8, 175, 13, 1, 0.4, 0.32, -45, 45],
    [9, 130, 11, 0.85, 0.5, 0.42, -58, 58],
    [18, 220, 16, 0.7, 0.2, 0.24, -32, 32],
    [19, 190, 14, 0.5, 0.25, 0.32, -40, 40],
  ] as const).map(([bi, stiffness, damping, mass, gravityScale, velocityInfluence, minAngleDeg, maxAngleDeg]) => ({
    boneId: BONE_NAMES[bi], stiffness, damping, mass, gravityScale, velocityInfluence, minAngleDeg, maxAngleDeg,
  }));

  const exprRows = [
    ["neutral", "Ngây thơ", "Neutral", 1, 0, "smile", true, 0.14],
    ["happy_purr", "Nũng nịu", "Happy Purr", 0.25, -4, "open_happy", false, 0.45],
    ["puppy_plead", "Mắt long lanh", "Puppy Plead", 1.25, -12, "plead", true, 0.22],
    ["cheeky", "Tinh nghịch", "Cheeky", 0.92, 8, "smirk_teeth", true, 0.16],
    ["chaotic_rage", "Đại ca gầm", "Chaotic Rage", 0.85, 28, "shout", false, 0],
    ["sleepy", "Buồn ngủ", "Sleepy", 0.1, -6, "sleep", false, 0.22],
    ["surprised", "Giật mình", "Surprised", 1.35, -16, "o_surprise", false, 0],
    ["dizzy", "Choáng váng", "Dizzy", 1, 10, "wobbly", false, 0.28],
  ] as const;
  const expressions = Object.fromEntries(
    exprRows.map(([id, vi, en, eyeScaleY, browAngleDeg, mouthShape, blinkEnabled, blushAlpha]) => [
      id, { label: { vi, en }, overlayImage: null, eyeScaleY, browAngleDeg, mouthShape, blinkEnabled, blushAlpha },
    ])
  ) as RigData["expressions"];

  return {
    schemaVersion: "1.0.0",
    skinId,
    canvasSize: { width: 256, height: 256, baselineY: 224 },
    bones,
    springs,
    expressions,
    parts: [],
    zOrderByView: {
      S: ["tail", "ear_r", "ear_l", "body", "arm_r", "arm_l", "head"],
      SW: ["arm_r", "ear_r", "tail", "body", "head", "ear_l", "arm_l"],
      W: ["ear_r", "body", "arm_l", "head", "ear_l"],
      NW: ["head", "ear_l", "body", "ear_r", "tail"],
      N: ["head", "body", "ear_l", "ear_r"],
    },
    animations,
  };
}

export class Rig25DRenderer {
  #skin: LoadedSkin | null = null;
  #defaultRig: RigData = createDefaultRig("snowball");
  #springs: Map<string, SpringState> = new Map();

  constructor(skin?: LoadedSkin | null) {
    if (skin) this.setSkin(skin);
  }

  setSkin(skin: LoadedSkin | null): void {
    this.#skin = skin;
    this.#defaultRig = createDefaultRig(skin?.id ?? "snowball");
    this.resetSprings();
  }

  getActiveRig(): RigData {
    return this.#skin?.rig ?? this.#defaultRig;
  }

  resetSprings(): void {
    this.#springs.clear();
  }

  /**
   * Integrate secondary-motion damped springs (ears & tail) from pointer/follower velocity.
   */
  updateSprings(dtMs: number, vx: number, vy: number): void {
    if (!Number.isFinite(dtMs) || dtMs <= 0) return;
    const dt = Math.min(dtMs, 40) / 1000;
    const rig = this.getActiveRig();
    const clampedVx = clamp(vx, -1600, 1600);
    const clampedVy = clamp(vy, -1600, 1600);

    for (const sp of rig.springs) {
      let cur = this.#springs.get(sp.boneId);
      if (!cur) {
        cur = { angleDeg: 0, velDeg: 0 };
        this.#springs.set(sp.boneId, cur);
      }
      const velDrive = (-clampedVx * 0.032 + clampedVy * 0.018) * sp.velocityInfluence;
      const targetAngle = clamp(velDrive + sp.gravityScale * 3.0, sp.minAngleDeg, sp.maxAngleDeg);
      const force = (targetAngle - cur.angleDeg) * sp.stiffness - cur.velDeg * sp.damping;
      const accel = force / Math.max(0.1, sp.mass);
      cur.velDeg += accel * dt;
      cur.angleDeg += cur.velDeg * dt;
      if (cur.angleDeg < sp.minAngleDeg) {
        cur.angleDeg = sp.minAngleDeg;
        cur.velDeg *= -0.25;
      } else if (cur.angleDeg > sp.maxAngleDeg) {
        cur.angleDeg = sp.maxAngleDeg;
        cur.velDeg *= -0.25;
      }
    }
  }

  #sampleKeyframes(
    anim: RigAnimationDef | undefined,
    view: CanonicalView5,
    progress01: number
  ): { deltas: Record<string, RigBonePoseDelta>; expression?: ExpressionId } {
    if (!anim) return { deltas: {} };
    const kfs: RigKeyframe[] = anim.viewOverrides?.[view]?.keyframes ?? anim.keyframes;
    if (!kfs || kfs.length === 0) return { deltas: {}, expression: anim.expression };
    if (kfs.length === 1) return { deltas: kfs[0].bones, expression: kfs[0].expression ?? anim.expression };

    const t = clamp(progress01, 0, 1);
    let i = 0;
    while (i < kfs.length - 2 && t > kfs[i + 1].t) i++;
    const k0 = kfs[i];
    const k1 = kfs[i + 1];
    const span = Math.max(1e-6, k1.t - k0.t);
    let alpha = clamp((t - k0.t) / span, 0, 1);

    if (anim.interpolation === "step") {
      alpha = 0;
    } else if (anim.interpolation !== "linear") {
      alpha = easeInOutQuad(alpha);
    }

    const deltas: Record<string, RigBonePoseDelta> = {};
    const keys = new Set([...Object.keys(k0.bones), ...Object.keys(k1.bones)]);
    for (const boneId of keys) {
      const a = k0.bones[boneId] ?? {};
      const b = k1.bones[boneId] ?? {};
      deltas[boneId] = {
        x: lerp(a.x ?? 0, b.x ?? 0, alpha),
        y: lerp(a.y ?? 0, b.y ?? 0, alpha),
        rotationDeg: lerp(a.rotationDeg ?? 0, b.rotationDeg ?? 0, alpha),
        scaleX: lerp(a.scaleX ?? 1, b.scaleX ?? 1, alpha),
        scaleY: lerp(a.scaleY ?? 1, b.scaleY ?? 1, alpha),
      };
    }
    return { deltas, expression: k0.expression ?? anim.expression };
  }

  computePose(
    state: SkinState,
    progress01: number,
    direction: Direction8,
    expressionOverride?: ExpressionId,
    flipXOverride?: boolean
  ): ComputedRigPose {
    const rig = this.getActiveRig();
    const cm = CANONICAL_DIRECTION_MAP[direction] ?? CANONICAL_DIRECTION_MAP.S;
    const view = cm.view;
    const flipX = flipXOverride ?? cm.flipX;

    const anim = rig.animations[state] ?? this.#defaultRig.animations[state] ?? this.#defaultRig.animations.idle;
    const sampled = this.#sampleKeyframes(anim, view, progress01);
    const expression: ExpressionId =
      expressionOverride ?? sampled.expression ?? STATE_DEFS[state].expression;

    // Only apply procedural horizontal head-turn cue when skin has no view-specific head PNGs
    const hasParts = this.#hasRenderableParts(rig);
    const viewShiftX = hasParts ? 0 : view === "W" ? -7 : view === "SW" || view === "NW" ? -4 : 0;

    const boneMap: Record<string, ComputedBoneWorld> = {};
    const bones: ComputedBoneWorld[] = [];

    for (const def of rig.bones) {
      const delta = sampled.deltas[def.id];
      const spring = this.#springs.get(def.id);

      const lx = def.x + (delta?.x ?? 0) + (def.id === "head" ? viewShiftX : 0);
      const ly = def.y + (delta?.y ?? 0);
      const localAnimRot = (delta?.rotationDeg ?? 0) + (spring?.angleDeg ?? 0);
      const lScaleX = (def.scaleX ?? 1) * (delta?.scaleX ?? 1);
      const lScaleY = (def.scaleY ?? 1) * (delta?.scaleY ?? 1);

      let wx: number;
      let wy: number;
      let animRotDeg: number;
      let scaleX: number;
      let scaleY: number;

      if (def.parent && boneMap[def.parent]) {
        const p = boneMap[def.parent];
        const pRad = p.animRotDeg * DEG_TO_RAD;
        const cos = Math.cos(pRad);
        const sin = Math.sin(pRad);
        const sx = lx * p.scaleX;
        const sy = ly * p.scaleY;
        wx = p.x + sx * cos - sy * sin;
        wy = p.y + sx * sin + sy * cos;
        animRotDeg = p.animRotDeg + localAnimRot;
        scaleX = p.scaleX * lScaleX;
        scaleY = p.scaleY * lScaleY;
      } else {
        wx = lx;
        wy = ly;
        animRotDeg = localAnimRot;
        scaleX = lScaleX;
        scaleY = lScaleY;
      }

      const worldRotDeg = def.rotationDeg + animRotDeg;
      const wRad = worldRotDeg * DEG_TO_RAD;
      const endX = wx + Math.cos(wRad) * def.length * scaleX;
      const endY = wy + Math.sin(wRad) * def.length * scaleY;

      const computed: ComputedBoneWorld = {
        id: def.id,
        parent: def.parent,
        x: wx,
        y: wy,
        endX,
        endY,
        worldRotDeg,
        animRotDeg,
        scaleX,
        scaleY,
        length: def.length,
        colorHex: def.colorHex,
      };
      boneMap[def.id] = computed;
      bones.push(computed);
    }

    return {
      bones,
      boneMap,
      expression,
      view,
      flipX,
      canvasWidth: rig.canvasSize.width,
      canvasHeight: rig.canvasSize.height,
      baselineY: rig.canvasSize.baselineY,
    };
  }

  render(ctx: CanvasRenderingContext2D, opts: RigRenderOptions): ComputedRigPose {
    const rig = this.getActiveRig();
    const anim = rig.animations[opts.state] ?? this.#defaultRig.animations[opts.state];
    const durationMs = anim?.durationMs ?? 800;
    const progress01 =
      opts.progress !== undefined
        ? clamp(opts.progress, 0, 1)
        : anim?.loop === false
          ? clamp((opts.timeMs ?? 0) / durationMs, 0, 1)
          : (((opts.timeMs ?? 0) % durationMs) / durationMs + 1) % 1;

    const pose = this.computePose(
      opts.state,
      progress01,
      opts.direction,
      opts.expression,
      opts.flipX
    );

    const scale = opts.size / pose.canvasWidth;
    const cx = pose.canvasWidth * 0.5;
    const by = pose.baselineY;

    ctx.save();
    if (opts.opacity !== undefined && opts.opacity < 1) {
      ctx.globalAlpha *= opts.opacity;
    }

    ctx.translate(opts.x, opts.y);

    // Draw character + bones inside inner save/restore so rollAngleDeg NEVER rotates baselineY
    ctx.save();
    if (opts.state === "roll" && opts.rollAngleDeg !== undefined) {
      const centerOffset = (by - pose.canvasHeight * 0.56) * scale;
      ctx.translate(0, -centerOffset);
      ctx.rotate(opts.rollAngleDeg * DEG_TO_RAD);
      ctx.translate(0, centerOffset);
    }

    ctx.scale(pose.flipX ? -scale : scale, scale);
    ctx.translate(-cx, -by);

    if (!opts.bonesOnly) {
      if (this.#hasRenderableParts(rig)) {
        this.#renderDecomposedParts(ctx, rig, pose);
      } else {
        this.#renderProceduralCharacter(ctx, pose, opts.state, progress01, opts.timeMs ?? 0);
      }
    }

    if (opts.showBones) {
      this.drawBones(ctx, pose, scale, opts.state, progress01, Boolean(opts.bonesOnly));
    }
    ctx.restore();

    // Always draw baselineY strictly horizontal in unrotated ground coordinates
    if (opts.showBaseline) {
      ctx.save();
      ctx.strokeStyle = "rgba(239, 68, 68, 0.85)";
      ctx.lineWidth = 1.5;
      ctx.setLineDash([6, 4]);
      ctx.beginPath();
      ctx.moveTo(-opts.size * 0.45, 0);
      ctx.lineTo(opts.size * 0.45, 0);
      ctx.stroke();
      ctx.restore();
    }

    ctx.restore();
    return pose;
  }

  #hasRenderableParts(rig: RigData): boolean {
    if (!this.#skin || !rig.parts || rig.parts.length === 0) return false;
    const imgs = this.#skin.partImages;
    return rig.parts.some((p) => {
      if (p.image && imgs[p.image]) return true;
      if (p.imagesByView) {
        return Object.values(p.imagesByView).some((src) => Boolean(src && imgs[src]));
      }
      return false;
    });
  }

  #renderDecomposedParts(
    ctx: CanvasRenderingContext2D,
    rig: RigData,
    pose: ComputedRigPose
  ): void {
    const imgs = this.#skin!.partImages;
    const partMap = new Map(rig.parts.map((p) => [p.id, p]));
    const order = rig.zOrderByView[pose.view] ?? rig.zOrderByView.S ?? rig.parts.map((p) => p.id);

    for (const partId of order) {
      const part = partMap.get(partId);
      if (!part) continue;
      const bone = pose.boneMap[part.boneId];
      if (!bone) continue;
      const src = part.imagesByView?.[pose.view] ?? part.image;
      let img = src ? imgs[src] : undefined;

      // On front-facing views (S / SW), swap head sprite cleanly with expression head PNG
      // (expr_*.png in skins/snowball & skins/mochi-cat are complete pixel-aligned head sprites)
      if (part.id === "head" && (pose.view === "S" || pose.view === "SW")) {
        const exprImg = this.#skin?.expressionImages[pose.expression];
        if (exprImg) {
          img = exprImg;
        }
      }
      if (!img) continue;

      ctx.save();
      ctx.imageSmoothingEnabled = true;
      ctx.imageSmoothingQuality = "high";
      ctx.translate(bone.x, bone.y);
      ctx.rotate(bone.animRotDeg * DEG_TO_RAD);
      ctx.scale(bone.scaleX, bone.scaleY);
      const dx = -part.width * part.pivotX + (part.offsetX ?? 0);
      const dy = -part.height * part.pivotY + (part.offsetY ?? 0);
      ctx.drawImage(img, dx, dy, part.width, part.height);
      ctx.restore();
    }
  }

  /**
   * High-craft procedural 2.5D vinyl-sticker character fallback (Snowball bunny or Mochi Cat)
   * with dark charcoal inner outline (#2A303C) + crisp white die-cut sticker border (#FFFFFF)
   * so it stays crystal-clear on all 4 test backgrounds (#FFF, #EDEDED, #1E1E1E, #000).
   */
  #renderProceduralCharacter(
    ctx: CanvasRenderingContext2D,
    pose: ComputedRigPose,
    state: SkinState,
    progress01: number,
    timeMs: number
  ): void {
    const manifest = this.#skin?.manifest;
    const isCat = (this.#skin?.id ?? "snowball").includes("cat");
    const innerHex = manifest?.outlineTheme.innerHex ?? "#2A303C";
    const outerHex = manifest?.outlineTheme.outerHex ?? "#FFFFFF";
    const furMain = isCat ? "#FFF5E4" : "#FAFBFD";
    const furShade = isCat ? "#F4DEC0" : "#DCE4F2";
    const earInner = isCat ? "#F9A8B8" : "#FBCFE8";
    const patchColor = "#E59856";

    const pelvis = pose.boneMap.pelvis ?? pose.bones[0];
    const head = pose.boneMap.head ?? pelvis;
    const earL = pose.boneMap.ear_l_base;
    const earLTip = pose.boneMap.ear_l_tip;
    const earR = pose.boneMap.ear_r_base;
    const earRTip = pose.boneMap.ear_r_tip;
    const armL = pose.boneMap.arm_l_shoulder;
    const armR = pose.boneMap.arm_r_shoulder;
    const legL = pose.boneMap.leg_l_hip;
    const legR = pose.boneMap.leg_r_hip;
    const tail = pose.boneMap.tail_base;

    const isBack = pose.view === "N";
    const isSide = pose.view === "W";
    const isThreeQuarter = pose.view === "SW" || pose.view === "NW";
    const faceOffsetX = isSide ? -14 : isThreeQuarter ? -7 : 0;

    const drawBodyGeometry = (stickerPass: boolean) => {
      const stroke = stickerPass ? outerHex : innerHex;
      const lw = stickerPass ? 16 : 5.5;
      const TAU = Math.PI * 2;
      ctx.lineJoin = "round";
      ctx.lineCap = "round";

      const paintEl = (fill: string, x: number, y: number, rx: number, ry: number, rot = 0, a1 = TAU) => {
        ctx.fillStyle = fill;
        ctx.beginPath();
        ctx.ellipse(x, y, rx, ry, rot, 0, a1);
        ctx.fill();
      };
      const withPart = (x: number, y: number, rot: number, fill: string, fn: () => void, sx = 1, sy = 1, w = lw) => {
        ctx.save();
        ctx.translate(x, y);
        if (rot) ctx.rotate(rot);
        if (sx !== 1 || sy !== 1) ctx.scale(sx, sy);
        ctx.fillStyle = stickerPass ? outerHex : fill;
        ctx.strokeStyle = stroke;
        ctx.lineWidth = w;
        fn();
        ctx.restore();
      };
      const strokeFill = () => {
        ctx.stroke();
        if (!stickerPass) ctx.fill();
      };

      const drawTail = () => {
        if (!tail) return;
        withPart(isBack ? pelvis.x : tail.x + (isSide ? 14 : 6), tail.y + 4, tail.animRotDeg * DEG_TO_RAD, isCat ? patchColor : furMain, () => {
          ctx.beginPath();
          if (isCat) {
            ctx.moveTo(0, 6);
            ctx.quadraticCurveTo(26, -18, 16, -42);
            ctx.quadraticCurveTo(8, -46, 4, -36);
            ctx.quadraticCurveTo(14, -18, -4, 4);
            ctx.closePath();
          } else {
            ctx.arc(0, 0, 17, 0, TAU);
          }
          strokeFill();
        });
      };

      const drawEar = (base: ComputedBoneWorld | undefined, tip: ComputedBoneWorld | undefined, side: -1 | 1) => {
        if (!base || !tip) return;
        const angle = Math.atan2(tip.endY - base.y, tip.endX - base.x);
        const len = Math.max(28, Math.hypot(tip.endX - base.x, tip.endY - base.y));
        withPart(base.x, base.y, angle + Math.PI * 0.5, isCat && side === 1 ? patchColor : furMain, () => {
          ctx.beginPath();
          if (isCat) {
            ctx.moveTo(-16, 4);
            ctx.quadraticCurveTo(-8, -len * 0.95, 0, -len);
            ctx.quadraticCurveTo(10, -len * 0.9, 16, 4);
            ctx.closePath();
          } else {
            ctx.ellipse(0, -len * 0.52, 13, len * 0.56, side * 0.08, 0, TAU);
          }
          strokeFill();
          if (!stickerPass && !isBack) {
            ctx.fillStyle = earInner;
            ctx.beginPath();
            if (isCat) {
              ctx.moveTo(-8, 0);
              ctx.lineTo(0, -len * 0.65);
              ctx.lineTo(8, 0);
              ctx.closePath();
            } else {
              ctx.ellipse(0, -len * 0.5, 6.5, len * 0.38, side * 0.08, 0, TAU);
            }
            ctx.fill();
          }
        });
      };

      const drawFoot = (leg: ComputedBoneWorld | undefined, offsetX: number) => {
        if (!leg) return;
        withPart(pelvis.x + offsetX + (leg.endX - leg.x) * 0.35, Math.min(pose.baselineY - 12, leg.y + 12), 0, furMain, () => {
          ctx.beginPath();
          ctx.ellipse(0, 0, 17, 12, 0, 0, TAU);
          strokeFill();
          if (!stickerPass) paintEl(earInner, 0, 2, 4.5, 4.5);
        });
      };

      const drawTorso = () => {
        withPart(pelvis.x, pelvis.y - 18, pelvis.animRotDeg * DEG_TO_RAD, furMain, () => {
          ctx.beginPath();
          ctx.ellipse(0, 0, 42, 38, 0, 0, TAU);
          strokeFill();
          if (!stickerPass) {
            paintEl(furShade, 0, 12, 34, 20, 0, Math.PI);
            if (isCat) paintEl(patchColor, 18, -6, 14, 18, 0.3);
          }
        }, pelvis.scaleX, pelvis.scaleY);
      };

      const drawPaw = (arm: ComputedBoneWorld | undefined, side: -1 | 1) => {
        if (!arm) return;
        withPart(arm.endX, arm.endY, arm.animRotDeg * DEG_TO_RAD * 0.6, furMain, () => {
          ctx.beginPath();
          ctx.ellipse(side * 2, 0, 13, 10, side * 0.25, 0, TAU);
          strokeFill();
        });
      };

      const drawHead = () => {
        withPart(head.x, head.y, head.animRotDeg * DEG_TO_RAD, furMain, () => {
          ctx.beginPath();
          ctx.ellipse(0, 0, 50, 44, 0, 0, TAU);
          strokeFill();
          if (!stickerPass) {
            paintEl(furShade, 0, 18, 40, 18, 0, Math.PI);
            if (isCat) paintEl(patchColor, -26, -24, 18, 14, -0.35);
            if (!isBack) this.#drawProceduralFace(ctx, pose.expression, faceOffsetX, innerHex, earInner, isCat, timeMs);
          }
        }, head.scaleX, head.scaleY);
      };

      const drawStateProp = () => {
        if (state === "loading" && armL && armR) {
          withPart((armL.endX + armR.endX) * 0.5, (armL.endY + armR.endY) * 0.5 - 6, 0, "#F472B6", () => {
            ctx.beginPath();
            ctx.roundRect(-42, -5, 84, 10, 5);
            strokeFill();
            for (const px of [-46, 32]) {
              ctx.beginPath();
              ctx.roundRect(px, -16, 14, 32, 6);
              ctx.stroke();
              if (!stickerPass) {
                ctx.fillStyle = "#EC4899";
                ctx.fill();
              }
            }
          }, 1, 1, stickerPass ? 14 : 4.5);
        } else if (state === "drag_toy" && armL) {
          withPart(pelvis.x - 16, pelvis.y - 10, -0.45 + Math.sin(progress01 * TAU) * 0.12, "#F97316", () => {
            ctx.beginPath();
            ctx.moveTo(-26, 0);
            ctx.quadraticCurveTo(4, -12, 22, -6);
            ctx.quadraticCurveTo(28, 0, 22, 6);
            ctx.quadraticCurveTo(4, 12, -26, 0);
            ctx.closePath();
            strokeFill();
            if (!stickerPass) {
              paintEl("#22C55E", 27, -4, 7, 4, -0.4);
              paintEl("#22C55E", 27, 4, 7, 4, 0.4);
            }
          }, 1, 1, stickerPass ? 12 : 4);
        }
      };

      if (!isBack) drawTail();
      drawEar(earL, earLTip, -1);
      drawEar(earR, earRTip, 1);
      drawFoot(legL, -20);
      drawFoot(legR, 20);
      drawTorso();
      drawHead();
      drawStateProp();
      drawPaw(armL, -1);
      drawPaw(armR, 1);
      if (isBack) drawTail();
    };

    drawBodyGeometry(true);
    drawBodyGeometry(false);
  }

  #drawProceduralFace(
    ctx: CanvasRenderingContext2D,
    expression: ExpressionId,
    offsetX: number,
    inkHex: string,
    pinkHex: string,
    isCat: boolean,
    timeMs: number
  ): void {
    const rig = this.getActiveRig();
    const expr = rig.expressions[expression];
    const blinkCycle = timeMs % 3800;
    const isBlinking = Boolean(expr?.blinkEnabled) && blinkCycle > 3680;

    ctx.save();
    ctx.translate(offsetX, 0);

    const TAU = Math.PI * 2;
    const fillEl = (fill: string, x: number, y: number, rx: number, ry: number) => {
      ctx.fillStyle = fill;
      ctx.beginPath();
      ctx.ellipse(x, y, rx, ry, 0, 0, TAU);
      ctx.fill();
    };
    const drawTeeth = (x0: number, x1: number, y: number, w: number, h: number) => {
      ctx.fillStyle = "#FFFFFF";
      for (const tx of [x0, x1]) {
        ctx.fillRect(tx, y, w, h);
        ctx.strokeRect(tx, y, w, h);
      }
    };

    const blush = expr?.blushAlpha ?? 0.16;
    if (blush > 0) {
      fillEl(`rgba(244, 114, 182, ${blush})`, -28, 12, 9, 5.5);
      fillEl(`rgba(244, 114, 182, ${blush})`, 28, 12, 9, 5.5);
    }

    const eyeY = -2;
    for (const side of [-1, 1] as const) {
      const ex = side * 19;
      if (isBlinking || expression === "sleepy" || expression === "happy_purr") {
        const up = expression === "happy_purr";
        ctx.strokeStyle = inkHex;
        ctx.lineWidth = 4;
        ctx.beginPath();
        ctx.arc(ex, eyeY + (up ? 4 : 2), 8, (up ? 1.15 : 0.15) * Math.PI, (up ? 1.85 : 0.85) * Math.PI);
        ctx.stroke();
      } else if (expression === "dizzy") {
        ctx.strokeStyle = inkHex;
        ctx.lineWidth = 3.2;
        const spin = (timeMs / 220) % TAU;
        for (const [r, a0, a1] of [[9, spin, spin + Math.PI * 1.45], [4.5, spin + 1, spin + Math.PI * 2.2]] as const) {
          ctx.beginPath();
          ctx.arc(ex, eyeY, r, a0, a1);
          ctx.stroke();
        }
      } else {
        const rx = 10;
        const ry = 11.5 * clamp(expr?.eyeScaleY ?? 1, 0.4, 1.35);
        fillEl(isCat ? "#2D241E" : "#1E293B", ex, eyeY, rx, ry);
        fillEl(isCat ? "#92400E" : "#3B82F6", ex, eyeY + 2, rx * 0.65, ry * 0.55);
        fillEl("#0F172A", ex, eyeY, rx * 0.42, ry * 0.45);
        ctx.fillStyle = "#FFFFFF";
        ctx.beginPath();
        ctx.arc(ex - 3.2, eyeY - 4, expression === "puppy_plead" ? 4.4 : 3.4, 0, TAU);
        ctx.arc(ex + 3.5, eyeY + 3.2, 1.8, 0, TAU);
        ctx.fill();
      }

      const browDeg = expr?.browAngleDeg ?? 0;
      if (Math.abs(browDeg) >= 6) {
        ctx.save();
        ctx.translate(ex, eyeY - 15);
        ctx.rotate(-side * browDeg * DEG_TO_RAD);
        ctx.strokeStyle = inkHex;
        ctx.lineWidth = 4.2;
        ctx.beginPath();
        ctx.moveTo(-9, 0);
        ctx.lineTo(9, 0);
        ctx.stroke();
        ctx.restore();
      }
    }

    ctx.fillStyle = pinkHex === "#FBCFE8" ? "#F472B6" : "#FB7185";
    ctx.strokeStyle = inkHex;
    ctx.lineWidth = 2.4;
    ctx.beginPath();
    ctx.moveTo(0, 12);
    ctx.lineTo(-5.5, 6);
    ctx.lineTo(5.5, 6);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();

    ctx.strokeStyle = inkHex;
    ctx.lineWidth = 3.2;
    const shape = expr?.mouthShape ?? "smile";
    if (shape === "shout" || shape === "o_surprise") {
      const shout = shape === "shout";
      fillEl(shout ? "#9F1239" : "#BE185D", 0, shout ? 22 : 21, shout ? 13 : 6, shout ? 10 : 7);
      ctx.stroke();
      if (shout && !isCat) drawTeeth(-5.5, 0.5, 13, 5, 6.5);
    } else if (shape === "sleep") {
      ctx.beginPath();
      ctx.moveTo(-5, 19);
      ctx.quadraticCurveTo(0, 22, 5, 19);
      ctx.stroke();
    } else {
      ctx.beginPath();
      ctx.moveTo(-11, 16);
      ctx.quadraticCurveTo(-5, 22, 0, 16);
      ctx.quadraticCurveTo(5, 22, 11, 16);
      ctx.stroke();
      if (!isCat && (shape === "smirk_teeth" || shape === "smile" || shape === "open_happy")) {
        ctx.lineWidth = 2;
        drawTeeth(-4.5, 0.3, 18, 4.2, 5.5);
      }
    }

    ctx.restore();
  }

  /**
   * Project 20-bone coordinates cleanly to match side (W), 3/4 (SW/NW), and back (N)
   * silhouettes and hero-sheet postures (loading dumbbell, curled sleep) when rendering
   * the Show Bones visualization overlay (U10).
   */
  #projectBonesForView(
    pose: ComputedRigPose,
    state: SkinState,
    progress01: number,
    bonesOnly: boolean
  ): {
    bones: ComputedBoneWorld[];
    boneMap: Record<string, ComputedBoneWorld>;
  } {
    const cx = pose.canvasWidth * 0.5;
    const isSheetLoading = bonesOnly && state === "loading";
    const isSheetSleep = bonesOnly && state === "sleep";

    if (pose.view === "S" && !isSheetLoading && !isSheetSleep) {
      return { bones: pose.bones, boneMap: pose.boneMap };
    }

    const lift = Math.sin(progress01 * Math.PI);
    const projectedMap: Record<string, ComputedBoneWorld> = {};
    const projected: ComputedBoneWorld[] = pose.bones.map((b) => {
      let x = b.x;
      let y = b.y;
      let endX = b.endX;
      let endY = b.endY;

      if (isSheetLoading) {
        const gripY = 104 - lift * 14;
        const side = b.id.includes("_l_") ? -1 : 1;
        if (b.id.endsWith("_shoulder")) { x = cx + 22 * side; y = 152 - lift * 4; }
        else if (b.id.endsWith("_paw")) { x = cx + 34 * side; y = gripY + 14; endX = cx + 36 * side; endY = gripY; }
        else if (b.id.startsWith("ear_") && b.id.endsWith("_base")) { x = cx + 12 * side; y = 94 - lift * 3; }
        else if (b.id.startsWith("ear_")) { x = cx + 18 * side; y = 68 - lift * 3; endX = cx + 22 * side; endY = 44 - lift * 3; }
      } else if (isSheetSleep) {
        const breath = Math.sin(progress01 * Math.PI * 2) * 2;
        const at = CURLED_BONES[b.id];
        if (at) {
          x = cx + at[0];
          y = at[1] + breath;
          if (at.length > 2) { endX = cx + at[2]!; endY = at[3]! + breath; }
        } else if (b.id.startsWith("arm_")) {
          x = cx - 42; y = 210; endX = cx - 54; endY = 214;
        }
      } else if (pose.view === "W") {
        const dx = b.x - cx;
        if (b.id === "ear_l_base") { x = cx - 18; y = b.y + 4; }
        else if (b.id === "ear_l_tip") { x = cx - 22; y = b.y + 4; endX = cx - 22; endY = b.y - 24; }
        else if (b.id === "ear_r_base") { x = cx + 10; y = b.y + 2; }
        else if (b.id === "ear_r_tip") { x = cx + 16; y = b.y + 2; endX = cx + 22; endY = b.y - 22; }
        else if (b.id.startsWith("arm_")) { x = cx + (b.id.includes("_l_") ? -16 : -6) + dx * 0.25; endX = x - 4; }
        else if (b.id.startsWith("leg_")) { x = cx + (b.id.includes("_l_") ? -14 : 4) + dx * 0.35; endX = x - (b.id.includes("_l_") ? 10 : 8); }
        else if (b.id.startsWith("tail_")) { x = b.x + 8; endX = b.endX + 8; }
      } else if (pose.view === "SW" || pose.view === "NW") {
        const k = pose.view === "NW" && b.id.startsWith("tail_") ? 0.45 : 0.8;
        x = cx + (b.x - cx) * k;
        endX = cx + (b.endX - cx) * k;
      } else if (pose.view === "N") {
        if (b.id === "tail_base") { x = cx; y = b.y + 4; }
        else if (b.id === "tail_tip") { x = cx; y = b.y + 10; endX = cx; endY = b.y; }
        else if (b.id.startsWith("arm_")) { x = cx + (b.x - cx) * 0.7; endX = cx + (b.endX - cx) * 0.7; }
      }

      const item: ComputedBoneWorld = { ...b, x, y, endX, endY };
      projectedMap[b.id] = item;
      return item;
    });

    return { bones: projected, boneMap: projectedMap };
  }

  /**
   * Draw all 20 bones + colored circular joint nodes cleanly (matching sample1.mp4 Show bones).
   */
  drawBones(
    ctx: CanvasRenderingContext2D,
    pose: ComputedRigPose,
    viewScale: number,
    state: SkinState = "idle",
    progress01 = 0,
    bonesOnly = false
  ): void {
    const inv = Math.max(0.65, 1 / Math.max(0.22, viewScale));
    const lineW = 1.9 * inv;
    const jointR = 3.1 * inv;
    const { bones, boneMap } = this.#projectBonesForView(pose, state, progress01, bonesOnly);

    const parentIds = new Set<string>();
    for (const b of bones) {
      if (b.parent) parentIds.add(b.parent);
    }

    ctx.save();
    ctx.lineCap = "round";
    ctx.lineJoin = "round";

    const segment = (x0: number, y0: number, x1: number, y1: number, colorHex: string) => {
      for (const [color, width] of [["rgba(15, 23, 42, 0.72)", lineW + 1.6 * inv], [colorHex, lineW]] as const) {
        ctx.strokeStyle = color;
        ctx.lineWidth = width;
        ctx.beginPath();
        ctx.moveTo(x0, y0);
        ctx.lineTo(x1, y1);
        ctx.stroke();
      }
    };

    // Pass 1: Bone segments (parent->child connections + leaf bone endpoints)
    for (const b of bones) {
      const p = b.parent && boneMap[b.parent];
      if (p) segment(p.x, p.y, b.x, b.y, b.colorHex);
      // Directional tip segment for leaf bones (ears, paws, feet, tail tip)
      if (!parentIds.has(b.id) && b.length > 0) segment(b.x, b.y, b.endX, b.endY, b.colorHex);
    }

    // Pass 2: Joint nodes (white center + colored inner dot + dark outer rim)
    for (const b of bones) {
      ctx.beginPath();
      ctx.arc(b.x, b.y, jointR, 0, Math.PI * 2);
      ctx.fillStyle = "#FFFFFF";
      ctx.fill();
      ctx.lineWidth = 1.6 * inv;
      ctx.strokeStyle = "#181A1F";
      ctx.stroke();

      ctx.beginPath();
      ctx.arc(b.x, b.y, jointR * 0.55, 0, Math.PI * 2);
      ctx.fillStyle = b.colorHex;
      ctx.fill();
    }

    ctx.restore();
  }
}

export { BONE_NAMES };
