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

/**
 * Create a clean canonical 20-bone default rig matching core-spec/schemas/rig.schema.json
 * and the screen-space bind offset + world bind angle convention of skins/snowball & skins/mochi-cat.
 */
export function createDefaultRig(skinId = "snowball"): RigData {
  const isCat = skinId.includes("cat");
  const bones: RigBoneDef[] = [
    { id: "root", parent: null, x: 128, y: 224, length: 0, rotationDeg: 0, scaleX: 1, scaleY: 1, colorHex: "#F5B731" },
    { id: "pelvis", parent: "root", x: 0, y: -26, length: 18, rotationDeg: -90, scaleX: 1, scaleY: 1, colorHex: "#F5B731" },
    { id: "spine", parent: "pelvis", x: 0, y: -20, length: 22, rotationDeg: -90, scaleX: 1, scaleY: 1, colorHex: "#F5B731" },
    { id: "chest", parent: "spine", x: 0, y: -18, length: 16, rotationDeg: -90, scaleX: 1, scaleY: 1, colorHex: "#F5B731" },
    { id: "neck", parent: "chest", x: 0, y: -12, length: 12, rotationDeg: -90, scaleX: 1, scaleY: 1, colorHex: "#F5B731" },
    { id: "head", parent: "neck", x: 0, y: -18, length: 36, rotationDeg: -90, scaleX: 1, scaleY: 1, colorHex: "#F5B731" },
    { id: "ear_l_base", parent: "head", x: isCat ? -24 : -16, y: isCat ? -26 : -32, length: isCat ? 20 : 34, rotationDeg: isCat ? -120 : -104, scaleX: 1, scaleY: 1, colorHex: "#38BDF8" },
    { id: "ear_l_tip", parent: "ear_l_base", x: isCat ? -10 : -8, y: isCat ? -18 : -32, length: isCat ? 14 : 28, rotationDeg: isCat ? -125 : -98, scaleX: 1, scaleY: 1, colorHex: "#38BDF8" },
    { id: "ear_r_base", parent: "head", x: isCat ? 24 : 16, y: isCat ? -26 : -32, length: isCat ? 20 : 34, rotationDeg: isCat ? -60 : -74, scaleX: 1, scaleY: 1, colorHex: "#F472B6" },
    { id: "ear_r_tip", parent: "ear_r_base", x: isCat ? 10 : 10, y: isCat ? -18 : -30, length: isCat ? 14 : 26, rotationDeg: isCat ? -55 : -42, scaleX: 1, scaleY: 1, colorHex: "#F472B6" },
    { id: "arm_l_shoulder", parent: "chest", x: -22, y: 4, length: 16, rotationDeg: 125, scaleX: 1, scaleY: 1, colorHex: "#4ADE80" },
    { id: "arm_l_paw", parent: "arm_l_shoulder", x: -6, y: 14, length: 14, rotationDeg: 100, scaleX: 1, scaleY: 1, colorHex: "#4ADE80" },
    { id: "arm_r_shoulder", parent: "chest", x: 22, y: 4, length: 16, rotationDeg: 55, scaleX: 1, scaleY: 1, colorHex: "#4ADE80" },
    { id: "arm_r_paw", parent: "arm_r_shoulder", x: 6, y: 14, length: 14, rotationDeg: 80, scaleX: 1, scaleY: 1, colorHex: "#4ADE80" },
    { id: "leg_l_hip", parent: "pelvis", x: -18, y: 8, length: 14, rotationDeg: 115, scaleX: 1, scaleY: 1, colorHex: "#FB923C" },
    { id: "leg_l_foot", parent: "leg_l_hip", x: -6, y: 14, length: 12, rotationDeg: 180, scaleX: 1, scaleY: 1, colorHex: "#FB923C" },
    { id: "leg_r_hip", parent: "pelvis", x: 18, y: 8, length: 14, rotationDeg: 65, scaleX: 1, scaleY: 1, colorHex: "#FB923C" },
    { id: "leg_r_foot", parent: "leg_r_hip", x: 6, y: 14, length: 12, rotationDeg: 0, scaleX: 1, scaleY: 1, colorHex: "#FB923C" },
    { id: "tail_base", parent: "pelvis", x: 28, y: 2, length: isCat ? 22 : 14, rotationDeg: isCat ? -45 : -20, scaleX: 1, scaleY: 1, colorHex: "#A78BFA" },
    { id: "tail_tip", parent: "tail_base", x: isCat ? 14 : 12, y: isCat ? -18 : -6, length: isCat ? 18 : 12, rotationDeg: isCat ? -70 : -12, scaleX: 1, scaleY: 1, colorHex: "#A78BFA" },
  ];

  const animations: Partial<Record<SkinState, RigAnimationDef>> = {
    idle: {
      fps: 60, loop: true, durationMs: 1400, expression: "neutral", interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { spine: { y: 0, scaleY: 1, scaleX: 1 }, head: { rotationDeg: 0 }, ear_l_base: { rotationDeg: 0 }, ear_r_base: { rotationDeg: 0 } } },
        { t: 0.5, bones: { spine: { y: -3, scaleY: 1.03, scaleX: 0.985 }, head: { y: -2, rotationDeg: 2 }, ear_l_base: { rotationDeg: -4 }, ear_r_base: { rotationDeg: 5 } } },
        { t: 1, bones: { spine: { y: 0, scaleY: 1, scaleX: 1 }, head: { rotationDeg: 0 }, ear_l_base: { rotationDeg: 0 }, ear_r_base: { rotationDeg: 0 } } },
      ],
    },
    walk: {
      fps: 60, loop: true, durationMs: 420, expression: "neutral", interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { pelvis: { y: 0, scaleY: 0.94, scaleX: 1.05 }, head: { rotationDeg: -3 }, leg_l_hip: { rotationDeg: -16 }, leg_r_hip: { rotationDeg: 14 }, arm_l_shoulder: { rotationDeg: 14 }, arm_r_shoulder: { rotationDeg: -14 }, ear_l_base: { rotationDeg: -8 }, ear_r_base: { rotationDeg: 8 } } },
        { t: 0.45, bones: { pelvis: { y: -12, scaleY: 1.07, scaleX: 0.95 }, head: { rotationDeg: 4 }, leg_l_hip: { rotationDeg: 20 }, leg_r_hip: { rotationDeg: -20 }, arm_l_shoulder: { rotationDeg: -18 }, arm_r_shoulder: { rotationDeg: 18 }, ear_l_base: { rotationDeg: 10 }, ear_r_base: { rotationDeg: -10 } } },
        { t: 1, bones: { pelvis: { y: 0, scaleY: 0.94, scaleX: 1.05 }, head: { rotationDeg: -3 }, leg_l_hip: { rotationDeg: -16 }, leg_r_hip: { rotationDeg: 14 }, arm_l_shoulder: { rotationDeg: 14 }, arm_r_shoulder: { rotationDeg: -14 }, ear_l_base: { rotationDeg: -8 }, ear_r_base: { rotationDeg: 8 } } },
      ],
    },
    run: {
      fps: 60, loop: true, durationMs: 260, expression: "cheeky", interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { pelvis: { y: 2, scaleY: 0.89, scaleX: 1.1 }, spine: { rotationDeg: -10 }, head: { rotationDeg: 6 }, ear_l_base: { rotationDeg: 22 }, ear_r_base: { rotationDeg: 26 }, leg_l_hip: { rotationDeg: -28 }, leg_r_hip: { rotationDeg: 24 }, arm_l_shoulder: { rotationDeg: 24 }, arm_r_shoulder: { rotationDeg: -22 } } },
        { t: 0.5, bones: { pelvis: { y: -18, scaleY: 1.1, scaleX: 0.92 }, spine: { rotationDeg: -14 }, head: { rotationDeg: 8 }, ear_l_base: { rotationDeg: 30 }, ear_r_base: { rotationDeg: 34 }, leg_l_hip: { rotationDeg: 30 }, leg_r_hip: { rotationDeg: -28 }, arm_l_shoulder: { rotationDeg: -26 }, arm_r_shoulder: { rotationDeg: 26 } } },
        { t: 1, bones: { pelvis: { y: 2, scaleY: 0.89, scaleX: 1.1 }, spine: { rotationDeg: -10 }, head: { rotationDeg: 6 }, ear_l_base: { rotationDeg: 22 }, ear_r_base: { rotationDeg: 26 }, leg_l_hip: { rotationDeg: -28 }, leg_r_hip: { rotationDeg: 24 }, arm_l_shoulder: { rotationDeg: 24 }, arm_r_shoulder: { rotationDeg: -22 } } },
      ],
    },
    sit: {
      fps: 60, loop: true, durationMs: 1800, expression: "puppy_plead", interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { pelvis: { y: 6, scaleY: 0.94, scaleX: 1.05 }, head: { rotationDeg: -4 }, ear_l_base: { rotationDeg: -10 }, ear_r_base: { rotationDeg: 12 } } },
        { t: 0.5, bones: { pelvis: { y: 8, scaleY: 0.91, scaleX: 1.07 }, head: { rotationDeg: 5 }, ear_l_base: { rotationDeg: -15 }, ear_r_base: { rotationDeg: 16 } } },
        { t: 1, bones: { pelvis: { y: 6, scaleY: 0.94, scaleX: 1.05 }, head: { rotationDeg: -4 }, ear_l_base: { rotationDeg: -10 }, ear_r_base: { rotationDeg: 12 } } },
      ],
    },
    loading: {
      fps: 60, loop: true, durationMs: 720, expression: "chaotic_rage", interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { pelvis: { y: 4, scaleY: 0.94, scaleX: 1.05 }, head: { y: 4, rotationDeg: -2 }, arm_l_shoulder: { x: -4, y: -6, rotationDeg: 105 }, arm_l_paw: { x: -6, y: -32, rotationDeg: 20 }, arm_r_shoulder: { x: 4, y: -6, rotationDeg: -105 }, arm_r_paw: { x: 6, y: -32, rotationDeg: -20 }, ear_l_base: { rotationDeg: -8 }, ear_r_base: { rotationDeg: 8 } } },
        { t: 0.5, bones: { pelvis: { y: -4, scaleY: 1.04, scaleX: 0.96 }, head: { y: 0, rotationDeg: 3 }, arm_l_shoulder: { x: -6, y: -14, rotationDeg: 140 }, arm_l_paw: { x: -4, y: -44, rotationDeg: 10 }, arm_r_shoulder: { x: 6, y: -14, rotationDeg: -140 }, arm_r_paw: { x: 4, y: -44, rotationDeg: -10 }, ear_l_base: { rotationDeg: 4 }, ear_r_base: { rotationDeg: -4 } } },
        { t: 1, bones: { pelvis: { y: 4, scaleY: 0.94, scaleX: 1.05 }, head: { y: 4, rotationDeg: -2 }, arm_l_shoulder: { x: -4, y: -6, rotationDeg: 105 }, arm_l_paw: { x: -6, y: -32, rotationDeg: 20 }, arm_r_shoulder: { x: 4, y: -6, rotationDeg: -105 }, arm_r_paw: { x: 6, y: -32, rotationDeg: -20 }, ear_l_base: { rotationDeg: -8 }, ear_r_base: { rotationDeg: 8 } } },
      ],
    },
    lie_down: {
      fps: 60, loop: true, durationMs: 2200, expression: "sleepy", interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { pelvis: { y: 18, scaleY: 0.78, scaleX: 1.18 }, spine: { rotationDeg: 12 }, head: { rotationDeg: -10 }, ear_l_base: { rotationDeg: -32 }, ear_r_base: { rotationDeg: 34 } } },
        { t: 0.5, bones: { pelvis: { y: 20, scaleY: 0.75, scaleX: 1.2 }, spine: { rotationDeg: 14 }, head: { rotationDeg: -12 }, ear_l_base: { rotationDeg: -38 }, ear_r_base: { rotationDeg: 38 } } },
        { t: 1, bones: { pelvis: { y: 18, scaleY: 0.78, scaleX: 1.18 }, spine: { rotationDeg: 12 }, head: { rotationDeg: -10 }, ear_l_base: { rotationDeg: -32 }, ear_r_base: { rotationDeg: 34 } } },
      ],
    },
    sleep: {
      fps: 60, loop: true, durationMs: 2600, expression: "sleepy", interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { pelvis: { x: 16, y: 12, scaleY: 0.82, scaleX: 1.12 }, spine: { x: -10, y: 8 }, chest: { x: -12, y: 10 }, head: { x: -20, y: 24, rotationDeg: -6 }, ear_l_base: { x: 18, y: 4, rotationDeg: 54 }, ear_r_base: { x: 8, y: 8, rotationDeg: 68 }, arm_l_shoulder: { x: -6, y: 18 }, arm_r_shoulder: { x: -16, y: 18 }, tail_base: { x: 16, y: 4 } } },
        { t: 0.5, bones: { pelvis: { x: 16, y: 9, scaleY: 0.86, scaleX: 1.09 }, spine: { x: -10, y: 6 }, chest: { x: -12, y: 8 }, head: { x: -20, y: 22, rotationDeg: -4 }, ear_l_base: { x: 18, y: 2, rotationDeg: 50 }, ear_r_base: { x: 8, y: 6, rotationDeg: 64 }, arm_l_shoulder: { x: -6, y: 18 }, arm_r_shoulder: { x: -16, y: 18 }, tail_base: { x: 16, y: 3 } } },
        { t: 1, bones: { pelvis: { x: 16, y: 12, scaleY: 0.82, scaleX: 1.12 }, spine: { x: -10, y: 8 }, chest: { x: -12, y: 10 }, head: { x: -20, y: 24, rotationDeg: -6 }, ear_l_base: { x: 18, y: 4, rotationDeg: 54 }, ear_r_base: { x: 8, y: 8, rotationDeg: 68 }, arm_l_shoulder: { x: -6, y: 18 }, arm_r_shoulder: { x: -16, y: 18 }, tail_base: { x: 16, y: 4 } } },
      ],
    },
    wake_up: {
      fps: 60, loop: false, durationMs: 550, expression: "surprised", interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { pelvis: { y: 20, scaleY: 0.78, scaleX: 1.18 }, ear_l_base: { rotationDeg: -36 }, ear_r_base: { rotationDeg: 36 } } },
        { t: 0.45, bones: { pelvis: { y: -16, scaleY: 1.12, scaleX: 0.91 }, ear_l_base: { rotationDeg: 6 }, ear_r_base: { rotationDeg: -6 }, arm_l_shoulder: { rotationDeg: 60 }, arm_r_shoulder: { rotationDeg: -60 } } },
        { t: 1, bones: { pelvis: { y: 0, scaleY: 1, scaleX: 1 }, ear_l_base: { rotationDeg: 0 }, ear_r_base: { rotationDeg: 0 } } },
      ],
    },
    stretch: {
      fps: 60, loop: false, durationMs: 800, expression: "neutral", interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { pelvis: { y: 0, scaleY: 1, scaleX: 1 } } },
        { t: 0.4, bones: { pelvis: { y: -6, scaleY: 1.16, scaleX: 0.89 }, spine: { rotationDeg: -8 }, arm_l_shoulder: { rotationDeg: 100 }, arm_r_shoulder: { rotationDeg: -100 }, ear_l_base: { rotationDeg: 8 }, ear_r_base: { rotationDeg: -8 } } },
        { t: 1, bones: { pelvis: { y: 0, scaleY: 1, scaleX: 1 }, spine: { rotationDeg: 0 }, arm_l_shoulder: { rotationDeg: 0 }, arm_r_shoulder: { rotationDeg: 0 } } },
      ],
    },
    left_paw: {
      fps: 60, loop: false, durationMs: 350, expression: "cheeky", interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { pelvis: { scaleY: 0.94, scaleX: 1.06 }, arm_l_shoulder: { rotationDeg: -24 }, head: { rotationDeg: -5 } } },
        { t: 0.35, bones: { pelvis: { y: -4, scaleY: 1.04, scaleX: 0.96 }, spine: { rotationDeg: -8 }, arm_l_shoulder: { rotationDeg: 85 }, arm_l_paw: { rotationDeg: 18 }, head: { rotationDeg: 7 } } },
        { t: 1, bones: { pelvis: { y: 0, scaleY: 1, scaleX: 1 }, spine: { rotationDeg: 0 }, arm_l_shoulder: { rotationDeg: 0 }, head: { rotationDeg: 0 } } },
      ],
    },
    right_paw: {
      fps: 60, loop: false, durationMs: 350, expression: "cheeky", interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { pelvis: { scaleY: 0.94, scaleX: 1.06 }, arm_r_shoulder: { rotationDeg: 24 }, head: { rotationDeg: 5 } } },
        { t: 0.35, bones: { pelvis: { y: -4, scaleY: 1.04, scaleX: 0.96 }, spine: { rotationDeg: 8 }, arm_r_shoulder: { rotationDeg: -85 }, arm_r_paw: { rotationDeg: -18 }, head: { rotationDeg: -7 } } },
        { t: 1, bones: { pelvis: { y: 0, scaleY: 1, scaleX: 1 }, spine: { rotationDeg: 0 }, arm_r_shoulder: { rotationDeg: 0 }, head: { rotationDeg: 0 } } },
      ],
    },
    both_paws: {
      fps: 60, loop: false, durationMs: 550, expression: "chaotic_rage", interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { pelvis: { y: 6, scaleY: 0.88, scaleX: 1.12 }, arm_l_shoulder: { rotationDeg: 105 }, arm_r_shoulder: { rotationDeg: -105 } } },
        { t: 0.4, bones: { pelvis: { y: -18, scaleY: 1.1, scaleX: 0.92 }, arm_l_shoulder: { rotationDeg: 130 }, arm_r_shoulder: { rotationDeg: -130 }, head: { rotationDeg: -6 } } },
        { t: 0.72, bones: { pelvis: { y: 5, scaleY: 0.86, scaleX: 1.14 }, arm_l_shoulder: { rotationDeg: -28 }, arm_r_shoulder: { rotationDeg: 28 } } },
        { t: 1, bones: { pelvis: { y: 0, scaleY: 1, scaleX: 1 }, arm_l_shoulder: { rotationDeg: 0 }, arm_r_shoulder: { rotationDeg: 0 } } },
      ],
    },
    drag_toy: {
      fps: 60, loop: true, durationMs: 360, expression: "cheeky", interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { pelvis: { y: 0, scaleY: 0.95, scaleX: 1.05 }, arm_l_shoulder: { rotationDeg: 38 }, arm_r_shoulder: { rotationDeg: -38 }, head: { rotationDeg: 4 } } },
        { t: 0.5, bones: { pelvis: { y: -9, scaleY: 1.05, scaleX: 0.96 }, arm_l_shoulder: { rotationDeg: 48 }, arm_r_shoulder: { rotationDeg: -48 }, head: { rotationDeg: -4 } } },
        { t: 1, bones: { pelvis: { y: 0, scaleY: 0.95, scaleX: 1.05 }, arm_l_shoulder: { rotationDeg: 38 }, arm_r_shoulder: { rotationDeg: -38 }, head: { rotationDeg: 4 } } },
      ],
    },
    roll: {
      fps: 60, loop: true, durationMs: 450, expression: "happy_purr", interpolation: "linear",
      keyframes: [
        { t: 0, bones: { pelvis: { y: 6, scaleY: 0.92, scaleX: 1.08 }, ear_l_base: { rotationDeg: -28 }, ear_r_base: { rotationDeg: 28 } } },
        { t: 0.5, bones: { pelvis: { y: 4, scaleY: 0.95, scaleX: 1.05 }, ear_l_base: { rotationDeg: -32 }, ear_r_base: { rotationDeg: 32 } } },
        { t: 1, bones: { pelvis: { y: 6, scaleY: 0.92, scaleX: 1.08 }, ear_l_base: { rotationDeg: -28 }, ear_r_base: { rotationDeg: 28 } } },
      ],
    },
    voice: {
      fps: 60, loop: false, durationMs: 700, expression: "chaotic_rage", interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { pelvis: { scaleY: 0.92, scaleX: 1.08 }, head: { rotationDeg: -5 } } },
        { t: 0.3, bones: { pelvis: { y: -10, scaleY: 1.1, scaleX: 0.92 }, head: { rotationDeg: 7 }, arm_l_shoulder: { rotationDeg: 85 }, arm_r_shoulder: { rotationDeg: -85 }, ear_l_base: { rotationDeg: -14 }, ear_r_base: { rotationDeg: 14 } } },
        { t: 0.7, bones: { pelvis: { y: -7, scaleY: 1.07, scaleX: 0.95 }, head: { rotationDeg: -5 }, arm_l_shoulder: { rotationDeg: 75 }, arm_r_shoulder: { rotationDeg: -75 } } },
        { t: 1, bones: { pelvis: { y: 0, scaleY: 1, scaleX: 1 }, head: { rotationDeg: 0 }, arm_l_shoulder: { rotationDeg: 0 }, arm_r_shoulder: { rotationDeg: 0 } } },
      ],
    },
    purr_turn: {
      fps: 60, loop: false, durationMs: 1100, expression: "happy_purr", interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { pelvis: { y: 0, scaleX: 1, scaleY: 1 }, head: { rotationDeg: 0 } } },
        { t: 0.25, bones: { pelvis: { y: -9, scaleX: 0.8, scaleY: 1.07 }, head: { rotationDeg: -10 }, ear_l_base: { rotationDeg: -18 }, ear_r_base: { rotationDeg: 18 } } },
        { t: 0.5, bones: { pelvis: { y: -12, scaleX: 1.05, scaleY: 1.04 }, head: { rotationDeg: 10 }, arm_l_shoulder: { rotationDeg: 65 }, arm_r_shoulder: { rotationDeg: -65 } } },
        { t: 0.75, bones: { pelvis: { y: -7, scaleX: 0.84, scaleY: 1.06 }, head: { rotationDeg: -8 } } },
        { t: 1, bones: { pelvis: { y: 0, scaleX: 1, scaleY: 1 }, head: { rotationDeg: 0 } } },
      ],
    },
    spin_fall: {
      fps: 60, loop: false, durationMs: 1400, expression: "dizzy", interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { pelvis: { y: 0, rotationDeg: 0 } } },
        { t: 0.35, bones: { pelvis: { y: -14, rotationDeg: 360 }, arm_l_shoulder: { rotationDeg: 90 }, arm_r_shoulder: { rotationDeg: -90 } } },
        { t: 0.65, bones: { pelvis: { y: 16, rotationDeg: 445, scaleY: 0.86, scaleX: 1.14 }, head: { rotationDeg: 16 }, ear_l_base: { rotationDeg: -36 }, ear_r_base: { rotationDeg: 38 } } },
        { t: 0.88, bones: { pelvis: { y: 14, rotationDeg: 440, scaleY: 0.88, scaleX: 1.12 }, head: { rotationDeg: 10 } } },
        { t: 1, bones: { pelvis: { y: 0, rotationDeg: 360, scaleY: 1, scaleX: 1 }, head: { rotationDeg: 0 } } },
      ],
    },
  };

  return {
    schemaVersion: "1.0.0",
    skinId,
    canvasSize: { width: 256, height: 256, baselineY: 224 },
    bones,
    springs: [
      { boneId: "ear_l_base", stiffness: 185, damping: 14, mass: 1, gravityScale: 0.35, velocityInfluence: 0.3, minAngleDeg: -42, maxAngleDeg: 42 },
      { boneId: "ear_l_tip", stiffness: 140, damping: 12, mass: 0.8, gravityScale: 0.45, velocityInfluence: 0.38, minAngleDeg: -52, maxAngleDeg: 52 },
      { boneId: "ear_r_base", stiffness: 175, damping: 13, mass: 1, gravityScale: 0.4, velocityInfluence: 0.32, minAngleDeg: -45, maxAngleDeg: 45 },
      { boneId: "ear_r_tip", stiffness: 130, damping: 11, mass: 0.85, gravityScale: 0.5, velocityInfluence: 0.42, minAngleDeg: -58, maxAngleDeg: 58 },
      { boneId: "tail_base", stiffness: 220, damping: 16, mass: 0.7, gravityScale: 0.2, velocityInfluence: 0.24, minAngleDeg: -32, maxAngleDeg: 32 },
      { boneId: "tail_tip", stiffness: 190, damping: 14, mass: 0.5, gravityScale: 0.25, velocityInfluence: 0.32, minAngleDeg: -40, maxAngleDeg: 40 },
    ],
    expressions: {
      neutral: { label: { vi: "Ngây thơ", en: "Neutral" }, overlayImage: null, eyeScaleY: 1, browAngleDeg: 0, mouthShape: "smile", blinkEnabled: true, blushAlpha: 0.14 },
      happy_purr: { label: { vi: "Nũng nịu", en: "Happy Purr" }, overlayImage: null, eyeScaleY: 0.25, browAngleDeg: -4, mouthShape: "open_happy", blinkEnabled: false, blushAlpha: 0.45 },
      puppy_plead: { label: { vi: "Mắt long lanh", en: "Puppy Plead" }, overlayImage: null, eyeScaleY: 1.25, browAngleDeg: -12, mouthShape: "plead", blinkEnabled: true, blushAlpha: 0.22 },
      cheeky: { label: { vi: "Tinh nghịch", en: "Cheeky" }, overlayImage: null, eyeScaleY: 0.92, browAngleDeg: 8, mouthShape: "smirk_teeth", blinkEnabled: true, blushAlpha: 0.16 },
      chaotic_rage: { label: { vi: "Đại ca gầm", en: "Chaotic Rage" }, overlayImage: null, eyeScaleY: 0.85, browAngleDeg: 28, mouthShape: "shout", blinkEnabled: false, blushAlpha: 0 },
      sleepy: { label: { vi: "Buồn ngủ", en: "Sleepy" }, overlayImage: null, eyeScaleY: 0.1, browAngleDeg: -6, mouthShape: "sleep", blinkEnabled: false, blushAlpha: 0.22 },
      surprised: { label: { vi: "Giật mình", en: "Surprised" }, overlayImage: null, eyeScaleY: 1.35, browAngleDeg: -16, mouthShape: "o_surprise", blinkEnabled: false, blushAlpha: 0 },
      dizzy: { label: { vi: "Choáng váng", en: "Dizzy" }, overlayImage: null, eyeScaleY: 1, browAngleDeg: 10, mouthShape: "wobbly", blinkEnabled: false, blushAlpha: 0.28 },
    },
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
  private skin: LoadedSkin | null = null;
  private defaultRig: RigData = createDefaultRig("snowball");
  private springs: Map<string, SpringState> = new Map();

  constructor(skin?: LoadedSkin | null) {
    if (skin) this.setSkin(skin);
  }

  setSkin(skin: LoadedSkin | null): void {
    this.skin = skin;
    this.defaultRig = createDefaultRig(skin?.id ?? "snowball");
    this.resetSprings();
  }

  getActiveRig(): RigData {
    return this.skin?.rig ?? this.defaultRig;
  }

  resetSprings(): void {
    this.springs.clear();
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
      let cur = this.springs.get(sp.boneId);
      if (!cur) {
        cur = { angleDeg: 0, velDeg: 0 };
        this.springs.set(sp.boneId, cur);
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

  private sampleKeyframes(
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

    const anim = rig.animations[state] ?? this.defaultRig.animations[state] ?? this.defaultRig.animations.idle;
    const sampled = this.sampleKeyframes(anim, view, progress01);
    const expression: ExpressionId =
      expressionOverride ?? sampled.expression ?? STATE_DEFS[state].expression;

    // Only apply procedural horizontal head-turn cue when skin has no view-specific head PNGs
    const hasParts = this.hasRenderableParts(rig);
    const viewShiftX = hasParts ? 0 : view === "W" ? -7 : view === "SW" || view === "NW" ? -4 : 0;

    const boneMap: Record<string, ComputedBoneWorld> = {};
    const bones: ComputedBoneWorld[] = [];

    for (const def of rig.bones) {
      const delta = sampled.deltas[def.id];
      const spring = this.springs.get(def.id);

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
    const anim = rig.animations[opts.state] ?? this.defaultRig.animations[opts.state];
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
      if (this.hasRenderableParts(rig)) {
        this.renderDecomposedParts(ctx, rig, pose);
      } else {
        this.renderProceduralCharacter(ctx, pose, opts.state, progress01, opts.timeMs ?? 0);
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

  private hasRenderableParts(rig: RigData): boolean {
    if (!this.skin || !rig.parts || rig.parts.length === 0) return false;
    const imgs = this.skin.partImages;
    return rig.parts.some((p) => {
      if (p.image && imgs[p.image]) return true;
      if (p.imagesByView) {
        return Object.values(p.imagesByView).some((src) => Boolean(src && imgs[src]));
      }
      return false;
    });
  }

  private renderDecomposedParts(
    ctx: CanvasRenderingContext2D,
    rig: RigData,
    pose: ComputedRigPose
  ): void {
    const imgs = this.skin!.partImages;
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
        const exprImg = this.skin?.expressionImages[pose.expression];
        if (exprImg) {
          img = exprImg;
        }
      }
      if (!img) continue;

      ctx.save();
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
  private renderProceduralCharacter(
    ctx: CanvasRenderingContext2D,
    pose: ComputedRigPose,
    state: SkinState,
    progress01: number,
    timeMs: number
  ): void {
    const manifest = this.skin?.manifest;
    const isCat = (this.skin?.id ?? "snowball").includes("cat");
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
      ctx.lineJoin = "round";
      ctx.lineCap = "round";

      const drawTail = () => {
        if (!tail) return;
        ctx.save();
        ctx.translate(isBack ? pelvis.x : tail.x + (isSide ? 14 : 6), tail.y + 4);
        ctx.rotate(tail.animRotDeg * DEG_TO_RAD);
        ctx.fillStyle = stickerPass ? outerHex : isCat ? patchColor : furMain;
        ctx.strokeStyle = stroke;
        ctx.lineWidth = lw;
        ctx.beginPath();
        if (isCat) {
          ctx.moveTo(0, 6);
          ctx.quadraticCurveTo(26, -18, 16, -42);
          ctx.quadraticCurveTo(8, -46, 4, -36);
          ctx.quadraticCurveTo(14, -18, -4, 4);
          ctx.closePath();
        } else {
          ctx.arc(0, 0, 17, 0, Math.PI * 2);
        }
        ctx.stroke();
        if (!stickerPass) ctx.fill();
        ctx.restore();
      };

      const drawEar = (base: ComputedBoneWorld | undefined, tip: ComputedBoneWorld | undefined, side: -1 | 1) => {
        if (!base || !tip) return;
        const angle = Math.atan2(tip.endY - base.y, tip.endX - base.x);
        const len = Math.max(28, Math.hypot(tip.endX - base.x, tip.endY - base.y));
        ctx.save();
        ctx.translate(base.x, base.y);
        ctx.rotate(angle + Math.PI * 0.5);
        ctx.fillStyle = stickerPass ? outerHex : isCat && side === 1 ? patchColor : furMain;
        ctx.strokeStyle = stroke;
        ctx.lineWidth = lw;

        ctx.beginPath();
        if (isCat) {
          ctx.moveTo(-16, 4);
          ctx.quadraticCurveTo(-8, -len * 0.95, 0, -len);
          ctx.quadraticCurveTo(10, -len * 0.9, 16, 4);
          ctx.closePath();
        } else {
          ctx.ellipse(0, -len * 0.52, 13, len * 0.56, side * 0.08, 0, Math.PI * 2);
        }
        ctx.stroke();
        if (!stickerPass) {
          ctx.fill();
          if (!isBack) {
            ctx.fillStyle = earInner;
            ctx.beginPath();
            if (isCat) {
              ctx.moveTo(-8, 0);
              ctx.lineTo(0, -len * 0.65);
              ctx.lineTo(8, 0);
              ctx.closePath();
            } else {
              ctx.ellipse(0, -len * 0.5, 6.5, len * 0.38, side * 0.08, 0, Math.PI * 2);
            }
            ctx.fill();
          }
        }
        ctx.restore();
      };

      const drawFoot = (leg: ComputedBoneWorld | undefined, offsetX: number) => {
        if (!leg) return;
        ctx.save();
        const fx = pelvis.x + offsetX + (leg.endX - leg.x) * 0.35;
        const fy = Math.min(pose.baselineY - 12, leg.y + 12);
        ctx.translate(fx, fy);
        ctx.fillStyle = stickerPass ? outerHex : furMain;
        ctx.strokeStyle = stroke;
        ctx.lineWidth = lw;
        ctx.beginPath();
        ctx.ellipse(0, 0, 17, 12, 0, 0, Math.PI * 2);
        ctx.stroke();
        if (!stickerPass) {
          ctx.fill();
          ctx.fillStyle = earInner;
          ctx.beginPath();
          ctx.arc(0, 2, 4.5, 0, Math.PI * 2);
          ctx.fill();
        }
        ctx.restore();
      };

      const drawTorso = () => {
        ctx.save();
        ctx.translate(pelvis.x, pelvis.y - 18);
        ctx.rotate(pelvis.animRotDeg * DEG_TO_RAD);
        ctx.scale(pelvis.scaleX, pelvis.scaleY);
        ctx.fillStyle = stickerPass ? outerHex : furMain;
        ctx.strokeStyle = stroke;
        ctx.lineWidth = lw;
        ctx.beginPath();
        ctx.ellipse(0, 0, 42, 38, 0, 0, Math.PI * 2);
        ctx.stroke();
        if (!stickerPass) {
          ctx.fill();
          ctx.fillStyle = furShade;
          ctx.beginPath();
          ctx.ellipse(0, 12, 34, 20, 0, 0, Math.PI);
          ctx.fill();
          if (isCat) {
            ctx.fillStyle = patchColor;
            ctx.beginPath();
            ctx.ellipse(18, -6, 14, 18, 0.3, 0, Math.PI * 2);
            ctx.fill();
          }
        }
        ctx.restore();
      };

      const drawPaw = (arm: ComputedBoneWorld | undefined, side: -1 | 1) => {
        if (!arm) return;
        ctx.save();
        ctx.translate(arm.endX, arm.endY);
        ctx.rotate(arm.animRotDeg * DEG_TO_RAD * 0.6);
        ctx.fillStyle = stickerPass ? outerHex : furMain;
        ctx.strokeStyle = stroke;
        ctx.lineWidth = lw;
        ctx.beginPath();
        ctx.ellipse(side * 2, 0, 13, 10, side * 0.25, 0, Math.PI * 2);
        ctx.stroke();
        if (!stickerPass) ctx.fill();
        ctx.restore();
      };

      const drawHead = () => {
        ctx.save();
        ctx.translate(head.x, head.y);
        ctx.rotate(head.animRotDeg * DEG_TO_RAD);
        ctx.scale(head.scaleX, head.scaleY);
        ctx.fillStyle = stickerPass ? outerHex : furMain;
        ctx.strokeStyle = stroke;
        ctx.lineWidth = lw;
        ctx.beginPath();
        ctx.ellipse(0, 0, 50, 44, 0, 0, Math.PI * 2);
        ctx.stroke();
        if (!stickerPass) {
          ctx.fill();
          ctx.fillStyle = furShade;
          ctx.beginPath();
          ctx.ellipse(0, 18, 40, 18, 0, 0, Math.PI);
          ctx.fill();
          if (isCat) {
            ctx.fillStyle = patchColor;
            ctx.beginPath();
            ctx.ellipse(-26, -24, 18, 14, -0.35, 0, Math.PI * 2);
            ctx.fill();
          }
          if (!isBack) {
            this.drawProceduralFace(ctx, pose.expression, faceOffsetX, innerHex, earInner, isCat, timeMs);
          }
        }
        ctx.restore();
      };

      const drawStateProp = () => {
        if (state === "loading" && armL && armR) {
          const cy = (armL.endY + armR.endY) * 0.5 - 6;
          const cx = (armL.endX + armR.endX) * 0.5;
          ctx.save();
          ctx.translate(cx, cy);
          ctx.strokeStyle = stroke;
          ctx.lineWidth = stickerPass ? 14 : 4.5;
          ctx.fillStyle = stickerPass ? outerHex : "#F472B6";
          ctx.beginPath();
          ctx.roundRect(-42, -5, 84, 10, 5);
          ctx.stroke();
          if (!stickerPass) ctx.fill();
          for (const px of [-46, 32]) {
            ctx.beginPath();
            ctx.roundRect(px, -16, 14, 32, 6);
            ctx.stroke();
            if (!stickerPass) {
              ctx.fillStyle = "#EC4899";
              ctx.fill();
            }
          }
          ctx.restore();
        } else if (state === "drag_toy" && armL) {
          ctx.save();
          ctx.translate(pelvis.x - 16, pelvis.y - 10);
          ctx.rotate(-0.45 + Math.sin(progress01 * Math.PI * 2) * 0.12);
          ctx.strokeStyle = stroke;
          ctx.lineWidth = stickerPass ? 12 : 4;
          ctx.fillStyle = stickerPass ? outerHex : "#F97316";
          ctx.beginPath();
          ctx.moveTo(-26, 0);
          ctx.quadraticCurveTo(4, -12, 22, -6);
          ctx.quadraticCurveTo(28, 0, 22, 6);
          ctx.quadraticCurveTo(4, 12, -26, 0);
          ctx.closePath();
          ctx.stroke();
          if (!stickerPass) {
            ctx.fill();
            ctx.fillStyle = "#22C55E";
            ctx.beginPath();
            ctx.ellipse(27, -4, 7, 4, -0.4, 0, Math.PI * 2);
            ctx.ellipse(27, 4, 7, 4, 0.4, 0, Math.PI * 2);
            ctx.fill();
          }
          ctx.restore();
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

  private drawProceduralFace(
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

    const blush = expr?.blushAlpha ?? 0.16;
    if (blush > 0) {
      ctx.fillStyle = `rgba(244, 114, 182, ${blush})`;
      ctx.beginPath();
      ctx.ellipse(-28, 12, 9, 5.5, 0, 0, Math.PI * 2);
      ctx.ellipse(28, 12, 9, 5.5, 0, 0, Math.PI * 2);
      ctx.fill();
    }

    const eyeY = -2;
    const eyeXs = [-19, 19];
    for (let i = 0; i < 2; i++) {
      const ex = eyeXs[i];
      const side = i === 0 ? -1 : 1;
      if (isBlinking || expression === "sleepy") {
        ctx.strokeStyle = inkHex;
        ctx.lineWidth = 4;
        ctx.beginPath();
        ctx.arc(ex, eyeY + 2, 8, 0.15 * Math.PI, 0.85 * Math.PI);
        ctx.stroke();
      } else if (expression === "happy_purr") {
        ctx.strokeStyle = inkHex;
        ctx.lineWidth = 4;
        ctx.beginPath();
        ctx.arc(ex, eyeY + 4, 8, 1.15 * Math.PI, 1.85 * Math.PI);
        ctx.stroke();
      } else if (expression === "dizzy") {
        ctx.strokeStyle = inkHex;
        ctx.lineWidth = 3.2;
        const spin = (timeMs / 220) % (Math.PI * 2);
        ctx.beginPath();
        ctx.arc(ex, eyeY, 9, spin, spin + Math.PI * 1.45);
        ctx.stroke();
        ctx.beginPath();
        ctx.arc(ex, eyeY, 4.5, spin + 1, spin + Math.PI * 2.2);
        ctx.stroke();
      } else {
        const rx = 10;
        const ry = 11.5 * clamp(expr?.eyeScaleY ?? 1, 0.4, 1.35);
        ctx.fillStyle = isCat ? "#2D241E" : "#1E293B";
        ctx.beginPath();
        ctx.ellipse(ex, eyeY, rx, ry, 0, 0, Math.PI * 2);
        ctx.fill();
        ctx.fillStyle = isCat ? "#92400E" : "#3B82F6";
        ctx.beginPath();
        ctx.ellipse(ex, eyeY + 2, rx * 0.65, ry * 0.55, 0, 0, Math.PI * 2);
        ctx.fill();
        ctx.fillStyle = "#0F172A";
        ctx.beginPath();
        ctx.ellipse(ex, eyeY, rx * 0.42, ry * 0.45, 0, 0, Math.PI * 2);
        ctx.fill();
        ctx.fillStyle = "#FFFFFF";
        ctx.beginPath();
        ctx.arc(ex - 3.2, eyeY - 4, expression === "puppy_plead" ? 4.4 : 3.4, 0, Math.PI * 2);
        ctx.arc(ex + 3.5, eyeY + 3.2, 1.8, 0, Math.PI * 2);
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
    if (shape === "shout") {
      ctx.fillStyle = "#9F1239";
      ctx.beginPath();
      ctx.ellipse(0, 22, 13, 10, 0, 0, Math.PI * 2);
      ctx.fill();
      ctx.stroke();
      if (!isCat) {
        ctx.fillStyle = "#FFFFFF";
        ctx.fillRect(-5.5, 13, 5, 6.5);
        ctx.fillRect(0.5, 13, 5, 6.5);
        ctx.strokeRect(-5.5, 13, 5, 6.5);
        ctx.strokeRect(0.5, 13, 5, 6.5);
      }
    } else if (shape === "o_surprise") {
      ctx.fillStyle = "#BE185D";
      ctx.beginPath();
      ctx.ellipse(0, 21, 6, 7, 0, 0, Math.PI * 2);
      ctx.fill();
      ctx.stroke();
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
        ctx.fillStyle = "#FFFFFF";
        ctx.lineWidth = 2;
        ctx.fillRect(-4.5, 18, 4.2, 5.5);
        ctx.fillRect(0.3, 18, 4.2, 5.5);
        ctx.strokeRect(-4.5, 18, 4.2, 5.5);
        ctx.strokeRect(0.3, 18, 4.2, 5.5);
      }
    }

    ctx.restore();
  }

  /**
   * Project 20-bone coordinates cleanly to match side (W), 3/4 (SW/NW), and back (N)
   * silhouettes and hero-sheet postures (loading dumbbell, curled sleep) when rendering
   * the Show Bones visualization overlay (U10).
   */
  private projectBonesForView(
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
        // Align arm bones directly onto the overhead pink dumbbell press
        const gripY = 104 - lift * 14;
        if (b.id === "arm_l_shoulder") {
          x = cx - 22;
          y = 152 - lift * 4;
        } else if (b.id === "arm_l_paw") {
          x = cx - 34;
          y = gripY + 14;
          endX = cx - 36;
          endY = gripY;
        } else if (b.id === "arm_r_shoulder") {
          x = cx + 22;
          y = 152 - lift * 4;
        } else if (b.id === "arm_r_paw") {
          x = cx + 34;
          y = gripY + 14;
          endX = cx + 36;
          endY = gripY;
        } else if (b.id === "ear_l_base") {
          x = cx - 12;
          y = 94 - lift * 3;
        } else if (b.id === "ear_l_tip") {
          x = cx - 18;
          y = 68 - lift * 3;
          endX = cx - 22;
          endY = 44 - lift * 3;
        } else if (b.id === "ear_r_base") {
          x = cx + 12;
          y = 94 - lift * 3;
        } else if (b.id === "ear_r_tip") {
          x = cx + 18;
          y = 68 - lift * 3;
          endX = cx + 22;
          endY = 44 - lift * 3;
        }
      } else if (isSheetSleep) {
        // Compact curled sleeping posture near baselineY
        const breath = Math.sin(progress01 * Math.PI * 2) * 2;
        if (b.id === "pelvis") { x = cx + 24; y = 198 + breath; }
        else if (b.id === "spine") { x = cx + 8; y = 186 + breath; }
        else if (b.id === "chest") { x = cx - 10; y = 178 + breath; }
        else if (b.id === "neck") { x = cx - 24; y = 174 + breath; }
        else if (b.id === "head") { x = cx - 34; y = 166 + breath; }
        else if (b.id === "ear_l_base") { x = cx - 20; y = 136 + breath; }
        else if (b.id === "ear_l_tip") { x = cx + 2; y = 114 + breath; endX = cx + 20; endY = 104 + breath; }
        else if (b.id === "ear_r_base") { x = cx - 8; y = 140 + breath; }
        else if (b.id === "ear_r_tip") { x = cx + 20; y = 128 + breath; endX = cx + 44; endY = 124 + breath; }
        else if (b.id.startsWith("arm_")) { x = cx - 42; y = 210; endX = cx - 54; endY = 214; }
        else if (b.id === "tail_base") { x = cx + 56; y = 194 + breath; }
        else if (b.id === "tail_tip") { x = cx + 68; y = 186 + breath; endX = cx + 74; endY = 178 + breath; }
      } else if (pose.view === "W") {
        // Side profile facing left: ear_l aligns right inside left upright ear_w.png, ear_r inside back ear_w.png
        if (b.id === "ear_l_base") {
          x = cx - 18;
          y = b.y + 4;
        } else if (b.id === "ear_l_tip") {
          x = cx - 22;
          y = b.y + 4;
          endX = cx - 22;
          endY = b.y - 24;
        } else if (b.id === "ear_r_base") {
          x = cx + 10;
          y = b.y + 2;
        } else if (b.id === "ear_r_tip") {
          x = cx + 16;
          y = b.y + 2;
          endX = cx + 22;
          endY = b.y - 22;
        } else if (b.id === "arm_l_shoulder" || b.id === "arm_l_paw") {
          x = cx - 16 + (b.x - cx) * 0.25;
          endX = x - 4;
        } else if (b.id === "arm_r_shoulder" || b.id === "arm_r_paw") {
          x = cx - 6 + (b.x - cx) * 0.25;
          endX = x - 4;
        } else if (b.id === "leg_l_hip" || b.id === "leg_l_foot") {
          x = cx - 14 + (b.x - cx) * 0.35;
          endX = x - 10;
        } else if (b.id === "leg_r_hip" || b.id === "leg_r_foot") {
          x = cx + 4 + (b.x - cx) * 0.35;
          endX = x - 8;
        } else if (b.id === "tail_base" || b.id === "tail_tip") {
          x = b.x + 8;
          endX = b.endX + 8;
        }
      } else if (pose.view === "SW" || pose.view === "NW") {
        const compress = 0.8;
        x = cx + (b.x - cx) * compress;
        endX = cx + (b.endX - cx) * compress;
        if (pose.view === "NW" && (b.id === "tail_base" || b.id === "tail_tip")) {
          x = cx + (b.x - cx) * 0.45;
          endX = cx + (b.endX - cx) * 0.45;
        }
      } else if (pose.view === "N") {
        if (b.id === "tail_base") {
          x = cx;
          y = b.y + 4;
        } else if (b.id === "tail_tip") {
          x = cx;
          y = b.y + 10;
          endX = cx;
          endY = y - 10;
        } else if (b.id.startsWith("arm_")) {
          x = cx + (b.x - cx) * 0.7;
          endX = cx + (b.endX - cx) * 0.7;
        }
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
    const { bones, boneMap } = this.projectBonesForView(pose, state, progress01, bonesOnly);

    const parentIds = new Set<string>();
    for (const b of bones) {
      if (b.parent) parentIds.add(b.parent);
    }

    ctx.save();
    ctx.lineCap = "round";
    ctx.lineJoin = "round";

    // Pass 1: Bone segments (parent->child connections + leaf bone endpoints)
    for (const b of bones) {
      if (b.parent && boneMap[b.parent]) {
        const p = boneMap[b.parent];
        ctx.strokeStyle = "rgba(15, 23, 42, 0.72)";
        ctx.lineWidth = lineW + 1.6 * inv;
        ctx.beginPath();
        ctx.moveTo(p.x, p.y);
        ctx.lineTo(b.x, b.y);
        ctx.stroke();

        ctx.strokeStyle = b.colorHex;
        ctx.lineWidth = lineW;
        ctx.beginPath();
        ctx.moveTo(p.x, p.y);
        ctx.lineTo(b.x, b.y);
        ctx.stroke();
      }
      // Draw directional tip segment for leaf bones (ears, paws, feet, tail tip)
      if (!parentIds.has(b.id) && b.length > 0) {
        ctx.strokeStyle = "rgba(15, 23, 42, 0.72)";
        ctx.lineWidth = lineW + 1.6 * inv;
        ctx.beginPath();
        ctx.moveTo(b.x, b.y);
        ctx.lineTo(b.endX, b.endY);
        ctx.stroke();

        ctx.strokeStyle = b.colorHex;
        ctx.lineWidth = lineW;
        ctx.beginPath();
        ctx.moveTo(b.x, b.y);
        ctx.lineTo(b.endX, b.endY);
        ctx.stroke();
      }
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
