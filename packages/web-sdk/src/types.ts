/**
 * @mycursorpet/web — Canonical Constants & TypeScript Types
 * Strictly aligned with packages/core-spec (schemaVersion 1.0.0).
 */

export const SCHEMA_VERSION = "1.0.0" as const;

export const SKIN_STATES = [
  "idle",
  "walk",
  "run",
  "sit",
  "loading",
  "lie_down",
  "sleep",
  "wake_up",
  "stretch",
  "left_paw",
  "right_paw",
  "both_paws",
  "drag_toy",
  "roll",
  "voice",
  "purr_turn",
  "spin_fall",
] as const;

export type SkinState = (typeof SKIN_STATES)[number];

export const DIRECTIONS = ["S", "SW", "W", "NW", "N", "NE", "E", "SE"] as const;
export type Direction8 = (typeof DIRECTIONS)[number];

export const CANONICAL_VIEWS = ["S", "SW", "W", "NW", "N"] as const;
export type CanonicalView5 = (typeof CANONICAL_VIEWS)[number];

export const ANGLE_SECTORS_CLOCKWISE_FROM_EAST: readonly Direction8[] = [
  "E",
  "SE",
  "S",
  "SW",
  "W",
  "NW",
  "N",
  "NE",
] as const;

export const CANONICAL_DIRECTION_MAP: Readonly<
  Record<Direction8, Readonly<{ view: CanonicalView5; flipX: boolean }>>
> = {
  S: { view: "S", flipX: false },
  SW: { view: "SW", flipX: false },
  W: { view: "W", flipX: false },
  NW: { view: "NW", flipX: false },
  N: { view: "N", flipX: false },
  SE: { view: "SW", flipX: true },
  E: { view: "W", flipX: true },
  NE: { view: "NW", flipX: true },
};

export const BONE_NAMES = [
  "root",
  "pelvis",
  "spine",
  "chest",
  "neck",
  "head",
  "ear_l_base",
  "ear_l_tip",
  "ear_r_base",
  "ear_r_tip",
  "arm_l_shoulder",
  "arm_l_paw",
  "arm_r_shoulder",
  "arm_r_paw",
  "leg_l_hip",
  "leg_l_foot",
  "leg_r_hip",
  "leg_r_foot",
  "tail_base",
  "tail_tip",
] as const;

export type BoneName = (typeof BONE_NAMES)[number];

export const EXPRESSIONS = [
  "neutral",
  "happy_purr",
  "puppy_plead",
  "cheeky",
  "chaotic_rage",
  "sleepy",
  "surprised",
  "dizzy",
] as const;

export type ExpressionId = (typeof EXPRESSIONS)[number];

export const EFFECTS = [
  "none",
  "zzz",
  "hearts",
  "stars",
  "speech_bubble",
  "impact_left",
  "impact_right",
  "impact_both",
  "sweat",
  "dust",
] as const;

export type EffectId = (typeof EFFECTS)[number];

export type CursorMode = "companion" | "replace";
export type LanguageCode = "vi" | "en";
export type SoundSynthPreset = "bunny" | "cat" | "sheep" | "dog" | "custom";
export type MouthShape =
  | "smile"
  | "open_happy"
  | "plead"
  | "smirk_teeth"
  | "shout"
  | "sleep"
  | "o_surprise"
  | "wobbly";

export interface LocalizedText {
  vi: string;
  en: string;
  [lang: string]: string;
}

export interface LocalizedLines {
  vi: string[];
  en: string[];
  [lang: string]: string[];
}

export interface Point2D {
  x: number;
  y: number;
}

export interface OutlineTheme {
  innerHex: string;
  outerHex: string;
  innerWidthPx?: number;
  outerWidthPx?: number;
  shadowRgba: string;
}

export interface PropManifest {
  id: string;
  label: LocalizedText;
  icon: string;
  sprite: string;
  displaySizePx?: number;
  anchor?: Point2D;
}

export interface AnimationManifestSpec {
  mode: "rig" | "sheet";
  fps: number;
  loop: boolean;
  frameCount: number;
  directional: boolean;
  directions?: Direction8[];
  mirrorMap?: Partial<Record<Direction8, Direction8>>;
  expression?: ExpressionId;
  effect?: EffectId;
  sound?: string;
  sheetPath?: string;
}

export interface SkinManifest {
  $schema?: string;
  schemaVersion: "1.0.0";
  id: string;
  version: string;
  author?: string;
  license?: string;
  homepage?: string;
  tags?: string[];
  name: LocalizedText;
  description: LocalizedText;
  accentColorHex?: string;
  avatar?: string;
  defaultMode: CursorMode;
  companionOffsetPx?: Point2D;
  hotspotAnchor: Point2D;
  displaySizePx: number;
  outlineTheme: OutlineTheme;
  atlasPath?: string;
  rigPath?: string;
  prop: PropManifest;
  actionLabels: Record<SkinState, LocalizedText>;
  speechLines: LocalizedLines;
  stateSpeechLines?: Partial<Record<SkinState, LocalizedLines>>;
  soundSynthPreset?: SoundSynthPreset;
  volumeScale?: number;
  sounds: Record<string, string>;
  animations: Record<SkinState, AnimationManifestSpec>;
  /** Optional extra movements played on top of the 17 states. */
  acts?: { atlasPath: string; clips: Partial<Record<ActId, ActClip>> };
}

export type ActId = "pet" | "wash" | "knead" | "ear_scratch" | "peek_bug" | "pounce" | "startle";

export interface ActClip {
  fps: number;
  loop: boolean;
  frameCount: number;
  directional: boolean;
  effect?: EffectId;
  sound?: string;
}

/** The act atlas has the shape of the main one, with frames keyed by act. */
export interface LoadedActs {
  frames: Partial<Record<ActId, AtlasDirectionFrameMap>>;
  image: CanvasImageLike;
  frameWidth: number;
  frameHeight: number;
}

export interface AtlasFrameRect {
  index: number;
  x: number;
  y: number;
  w: number;
  h: number;
  anchorX: number;
  anchorY: number;
  trimmed?: boolean;
  sourceW?: number;
  sourceH?: number;
  offsetX?: number;
  offsetY?: number;
  durationMs?: number;
}

export type AtlasDirectionFrameMap = Partial<Record<Direction8, AtlasFrameRect[]>>;

export interface AtlasData {
  $schema?: string;
  schemaVersion: "1.0.0";
  skinId: string;
  imageWebp: string;
  imagePng: string;
  atlasWidth: number;
  atlasHeight: number;
  frameWidth: number;
  frameHeight: number;
  baselineY: number;
  baselineTolerancePx?: number;
  paddingPx?: number;
  pixelRatio?: number;
  alphaCutoff?: number;
  generatedAt?: string;
  frames: Partial<Record<SkinState, AtlasDirectionFrameMap>>;
}

export interface RigBoneDef {
  id: string;
  parent: string | null;
  x: number;
  y: number;
  length: number;
  rotationDeg: number;
  scaleX?: number;
  scaleY?: number;
  colorHex: string;
}

export interface RigSpringParam {
  boneId: string;
  stiffness: number;
  damping: number;
  mass: number;
  gravityScale: number;
  velocityInfluence: number;
  minAngleDeg: number;
  maxAngleDeg: number;
}

export interface RigExpressionDef {
  label: LocalizedText;
  overlayImage: string | null;
  eyeScaleY: number;
  browAngleDeg: number;
  mouthShape: MouthShape;
  blinkEnabled: boolean;
  blushAlpha?: number;
}

export interface RigPartDef {
  id: string;
  boneId: string;
  image: string | null;
  imagesByView?: Partial<Record<Direction8, string>>;
  width: number;
  height: number;
  pivotX: number;
  pivotY: number;
  offsetX?: number;
  offsetY?: number;
}

export interface RigBonePoseDelta {
  x?: number;
  y?: number;
  rotationDeg?: number;
  scaleX?: number;
  scaleY?: number;
}

export interface RigKeyframe {
  t: number;
  bones: Record<string, RigBonePoseDelta>;
  expression?: ExpressionId;
  events?: string[];
}

export interface RigAnimationDef {
  fps: number;
  loop: boolean;
  durationMs: number;
  expression: ExpressionId;
  interpolation?: "linear" | "easeInOut" | "step";
  keyframes: RigKeyframe[];
  viewOverrides?: Partial<Record<Direction8, { keyframes: RigKeyframe[] }>>;
}

export interface RigData {
  $schema?: string;
  schemaVersion: "1.0.0";
  skinId: string;
  canvasSize: {
    width: number;
    height: number;
    baselineY: number;
  };
  bones: RigBoneDef[];
  springs: RigSpringParam[];
  expressions: Record<ExpressionId, RigExpressionDef>;
  parts: RigPartDef[];
  zOrderByView: Record<CanonicalView5, string[]> &
    Partial<Record<Direction8, string[]>>;
  animations: Partial<Record<SkinState, RigAnimationDef>>;
}

export type CanvasImageLike = HTMLImageElement | ImageBitmap | HTMLCanvasElement;

export interface LoadedSkin {
  id: string;
  baseUrl?: string;
  isFallback?: boolean;
  manifest: SkinManifest;
  atlas: AtlasData | null;
  atlasImage: CanvasImageLike | null;
  /** Arrives a moment after the skin itself; absent when the skin has no extra movements. */
  acts?: LoadedActs;
  rig: RigData | null;
  /** Map of relative path (as listed in rig/manifest) -> loaded image */
  partImages: Record<string, CanvasImageLike>;
  expressionImages: Partial<Record<ExpressionId, CanvasImageLike>>;
  propImage: CanvasImageLike | null;
  propIconUrl?: string;
  avatarUrl?: string;
  /** Map of sound cue key -> resolved URL or object URL */
  soundUrls: Record<string, string>;
  /** Raw binary buffers when loaded from ZIP (useful in headless/Node or Web Audio decode) */
  soundBuffers?: Record<string, ArrayBuffer>;
  /** Release any created Blob Object URLs */
  dispose?: () => void;
}

// ---------------------------------------------------------------------------
// State Machine Specification Types & Constants
// ---------------------------------------------------------------------------

export interface StateSpecDef {
  priority: number;
  defaultDurationMs: number | null;
  loop: boolean;
  nextState: SkinState | null;
  expression: ExpressionId;
  effect: EffectId;
  entrySound: string | null;
}

export const STATE_MACHINE_CONSTANTS = {
  stillness: {
    sitAfterMs: 3000,
    lieDownAfterMs: 8000,
    sleepAfterMs: 14000,
  },
  movement: {
    directionMinDeltaPx: 2.0,
    directionLeashPx: 10.0,
    directionHysteresisDeg: 6.0,
    movementActiveThresholdPx: 2.0,
    wakeMovementThresholdPx: 4.0,
    walkSpeedPxPerSec: 40.0,
    runSpeedPxPerSec: 650.0,
    runToWalkSpeedPxPerSec: 480.0,
    locomotionStopGraceMs: 120,
  },
  shake: {
    windowMs: 600,
    hardWindowMs: 900,
    minSegmentPx: 18.0,
    gentleMinReversals: 3,
    gentleMinDistancePx: 120.0,
    hardMinReversals: 5,
    hardMinDistancePx: 420.0,
    purrCooldownMs: 800,
  },
  roll: {
    holdMs: 450,
    degPerWheelUnit: 1.5,
    minDtMsForSpeed: 16,
    maxSpeedDegPerSec: 1080.0,
  },
  durationsMs: {
    wake_up: 550,
    stretch: 800,
    left_paw: 350,
    right_paw: 350,
    both_paws: 550,
    purr_turn: 1100,
    spin_fall: 1400,
    voice: 700,
    roll: 450,
  },
} as const;

type StateDefTuple = readonly [number, number | null, boolean, SkinState | null, ExpressionId, EffectId, string | null];
const STATE_DEF_TUPLES: Readonly<Record<SkinState, StateDefTuple>> = {
  idle: [10, null, true, null, "neutral", "none", null],
  sit: [10, null, true, null, "puppy_plead", "none", null],
  lie_down: [10, null, true, null, "sleepy", "none", null],
  sleep: [10, null, true, null, "sleepy", "zzz", "sleep"],
  walk: [20, null, true, null, "neutral", "none", null],
  run: [30, null, true, null, "cheeky", "dust", null],
  stretch: [45, 800, false, "idle", "neutral", "none", null],
  loading: [60, null, true, null, "chaotic_rage", "sweat", "loading"],
  roll: [65, 450, true, null, "happy_purr", "none", "roll"],
  voice: [70, 700, false, null, "chaotic_rage", "speech_bubble", "voice"],
  purr_turn: [75, 1100, false, null, "happy_purr", "hearts", "purr_turn"],
  left_paw: [80, 350, false, null, "cheeky", "impact_left", "left_paw"],
  right_paw: [80, 350, false, null, "cheeky", "impact_right", "right_paw"],
  both_paws: [80, 550, false, null, "chaotic_rage", "impact_both", "both_paws"],
  wake_up: [85, 550, false, "stretch", "surprised", "none", "wake_up"],
  drag_toy: [90, null, true, null, "cheeky", "none", "drag_toy"],
  spin_fall: [100, 1400, false, null, "dizzy", "stars", "spin_fall"],
};

export const STATE_DEFS: Readonly<Record<SkinState, Readonly<StateSpecDef>>> = Object.fromEntries(
  SKIN_STATES.map((st) => {
    const [priority, defaultDurationMs, loop, nextState, expression, effect, entrySound] = STATE_DEF_TUPLES[st];
    return [st, { priority, defaultDurationMs, loop, nextState, expression, effect, entrySound }];
  })
) as Record<SkinState, Readonly<StateSpecDef>>;

export type MouseButtonName = "left" | "right" | "middle";

export type StateMachineEvent =
  | { type: "tick"; dtMs: number }
  | { type: "pointer_move"; x: number; y: number; dtMs: number }
  | { type: "mouse_down"; button: MouseButtonName; dtMs: number }
  | { type: "wheel"; deltaY: number; deltaX?: number; dtMs: number }
  | { type: "drag_start"; propId?: string; dtMs: number }
  | { type: "drag_end"; dtMs: number }
  | { type: "voice_trigger"; volume?: number; dtMs: number }
  | { type: "loading_start"; durationMs?: number | null; dtMs: number }
  | { type: "loading_end"; dtMs: number }
  | { type: "force_state"; state: SkinState; direction?: Direction8; durationMs?: number | null; dtMs: number }
  | { type: "set_reduced_motion"; enabled: boolean; dtMs: number }
  | { type: "reset"; dtMs?: number };

export interface StateSnapshot {
  state: SkinState;
  direction: Direction8;
  canonicalView: CanonicalView5;
  flipX: boolean;
  expression: ExpressionId;
  effect: EffectId;
  sound: string | null;
  rollAngleDeg: number;
  rollDirection: -1 | 0 | 1;
  rollSpeedDegPerSec: number;
  stateElapsedMs: number;
  stillMs: number;
  loadingActive: boolean;
  dragging: boolean;
  reducedMotion: boolean;
}

// ---------------------------------------------------------------------------
// Controller, Physics & Public SDK API Types
// ---------------------------------------------------------------------------

export interface FollowerState {
  x: number;
  y: number;
  targetX: number;
  targetY: number;
  vx: number;
  vy: number;
  speedPxPerSec: number;
  direction: Direction8;
  canonicalView: CanonicalView5;
  flipX: boolean;
}

export interface PropRenderState {
  x: number;
  y: number;
  size?: number;
  angleRad?: number;
  visible?: boolean;
}

export interface TriggerStateOptions {
  direction?: Direction8;
  durationMs?: number | null;
  speechText?: string;
  volume?: number;
  propId?: string;
  respectPriority?: boolean;
}

export interface PetSnapshot extends StateSnapshot {
  x: number;
  y: number;
  pointerX: number;
  pointerY: number;
  vx: number;
  vy: number;
  speedPxPerSec: number;
  mode: CursorMode;
  scale: number;
  volume: number;
  muted: boolean;
  language: LanguageCode;
  showBones: boolean;
  enabled: boolean;
  skinId: string;
  speechText: string | null;
  fps: number;
  /** Extra movement playing on top of the state, if any */
  act: ActId | null;
  /** The toy is out on the screen */
  toyPresent: boolean;
}

export interface CursorPetOptions {
  /** Skin ID, base URL, manifest URL, LoadedSkin object, or .petpack Blob/ArrayBuffer */
  skin?: LoadedSkin | string | Blob | ArrayBuffer;
  /** Optional base folder for named skins (e.g. "/skins" -> "/skins/snowball") */
  skinBaseUrl?: string;
  /** Default cursor mode: "companion" keeps OS cursor; "replace" hides native pointer */
  mode?: CursorMode;
  /** Logical pixel display size (default 64) */
  scale?: number;
  /** Audio gain 0..1 (default 0.75) */
  volume?: number;
  /** Mute audio initially (default false) */
  muted?: boolean;
  /** UI/speech language (default "vi") */
  language?: LanguageCode;
  /** Overlay 20-bone colored skeleton joints */
  showBones?: boolean;
  /** Mount host container (defaults to document.body / document.documentElement) */
  container?: HTMLElement;
  /** Allow mounting on touch-only coarse pointer devices (default false) */
  allowTouch?: boolean;
  /** Ignore prefers-reduced-motion media query (default false) */
  ignoreReducedMotion?: boolean;
  /** Enable global Ctrl+Alt+Shift+P emergency toggle hotkey (default true) */
  hotkey?: boolean;
  /** Companion offset override */
  companionOffsetPx?: Point2D;
  /** Initial enabled state (default true) */
  enabled?: boolean;
  /** Optional callback fired on every state transition */
  onStateChange?: (snapshot: PetSnapshot) => void;
  /** Optional callback when skin finishes loading */
  onSkinLoaded?: (skin: LoadedSkin) => void;
  /** Optional callback when skin load fails (SDK falls back to built-in rig) */
  onError?: (error: Error) => void;
}

export interface CursorPetController {
  setSkin(skinOrUrl: LoadedSkin | string | Blob | ArrayBuffer): Promise<void>;
  setSkinBaseUrl(url: string): void;
  setMode(mode: CursorMode): void;
  setScale(px: number): void;
  setVolume(volume: number): void;
  setMuted(muted: boolean): void;
  setLanguage(lang: LanguageCode): void;
  setShowBones(show: boolean): void;
  setEnabled(enabled: boolean): void;
  toggle(): boolean;
  setPropState(prop: PropRenderState | null): void;
  /** Throw the skin's own prop from the pointer, or put it away; returns whether it is now on screen. */
  toggleToy(): boolean;
  triggerState(state: SkinState, opts?: TriggerStateOptions): void;
  /** Play one of the skin's extra movements; ignored when the skin does not have it. */
  playAct(id: ActId): void;
  dispatchEvent(event: StateMachineEvent): PetSnapshot;
  getSkin(): LoadedSkin;
  getSnapshot(): PetSnapshot;
  onStateChange(cb: (snapshot: PetSnapshot) => void): () => void;
  destroy(): void;
}
