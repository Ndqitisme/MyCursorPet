/**
 * @mycursorpet/web — Public API Entrypoint (Locked Contract)
 */

export {
  SCHEMA_VERSION,
  SKIN_STATES,
  DIRECTIONS,
  CANONICAL_VIEWS,
  ANGLE_SECTORS_CLOCKWISE_FROM_EAST,
  CANONICAL_DIRECTION_MAP,
  BONE_NAMES,
  EXPRESSIONS,
  EFFECTS,
  STATE_MACHINE_CONSTANTS,
  STATE_DEFS,
} from "./types.js";

export type {
  SkinState,
  ActId,
  ActClip,
  LoadedActs,
  Direction8,
  CanonicalView5,
  BoneName,
  ExpressionId,
  EffectId,
  CursorMode,
  LanguageCode,
  SoundSynthPreset,
  MouthShape,
  LocalizedText,
  LocalizedLines,
  Point2D,
  OutlineTheme,
  PropManifest,
  AnimationManifestSpec,
  SkinManifest,
  AtlasFrameRect,
  AtlasDirectionFrameMap,
  AtlasData,
  RigBoneDef,
  RigSpringParam,
  RigExpressionDef,
  RigPartDef,
  RigBonePoseDelta,
  RigKeyframe,
  RigAnimationDef,
  RigData,
  CanvasImageLike,
  LoadedSkin,
  StateSpecDef,
  MouseButtonName,
  StateMachineEvent,
  StateSnapshot,
  FollowerState,
  PropRenderState,
  TriggerStateOptions,
  PetSnapshot,
  CursorPetOptions,
  CursorPetController,
} from "./types.js";

export { CursorStateMachine } from "./engine/state-machine.js";
export { ActDirector, type ActInput, type ActOutput } from "./engine/act-director.js";
export { ThrowToy, type ToyInput, type ToyOutput } from "./engine/throw-toy.js";
export { FollowerPhysics, type FollowerPhysicsOptions } from "./engine/follower-physics.js";
export {
  Rig25DRenderer,
  createDefaultRig,
  type ComputedBoneWorld,
  type ComputedRigPose,
  type RigRenderOptions,
} from "./engine/rig-renderer.js";
export {
  AtlasRenderer,
  type AtlasRenderOptions,
  type ResolvedAtlasFrame,
  type SpeechBubbleOptions,
} from "./engine/atlas-renderer.js";
export { SoundEngine, type SoundEngineOptions } from "./audio/sound-engine.js";
export {
  loadSkinFromUrl,
  loadSkinFromZip,
  createFallbackSkin,
} from "./loader/skin-loader.js";
export { sanitizeRelativePath, isSafeRelativePath, unzipBuffer } from "./loader/unzip.js";
export { createCursorPet } from "./element/cursor-pet-controller.js";
export { CursorPetElement, registerCursorPetElement } from "./element/cursor-pet-element.js";

import { registerCursorPetElement } from "./element/cursor-pet-element.js";
// Register <cursor-pet> automatically in browser environments (idempotent)
registerCursorPetElement();
