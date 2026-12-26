#!/usr/bin/env node
/**
 * MyCursorPet Core Spec Validator (Zero-dependency Node 20+/26 ESM)
 *
 * Validates:
 * 1. JSON syntax and structural validity of all 3 JSON Schemas (Draft 2020-12),
 *    state-machine.spec.json, and state-machine.tests.json.
 * 2. Cross-consistency across manifest.schema.json, atlas.schema.json,
 *    rig.schema.json, state-machine.spec.json, and state-machine.tests.json
 *    (17 animation/state codes, 8 directions, 5 canonical views, 20 bones,
 *    8 expressions, 10 effects, priority ordering, durations).
 * 3. Schema conformance on realistic Snowball reference fixtures (positive)
 *    AND intentional negative fixtures (proving schemas catch typos, missing
 *    states, path traversal, invalid hex colors, broken bone hierarchy, etc.).
 * 4. Reference deterministic state-machine execution over ALL Golden Test
 *    Vectors in state-machine.tests.json (must pass 100%), plus a deliberate
 *    negative assertion check proving the test runner catches mismatches.
 * 5. Optional CLI skin-pack validation: `node validate.mjs --skin <dir>`
 */

import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);

const CANONICAL_STATES = [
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
];

const CANONICAL_DIRECTIONS = ["S", "SW", "W", "NW", "N", "NE", "E", "SE"];
const CANONICAL_VIEWS_5 = ["S", "SW", "W", "NW", "N"];
const CANONICAL_EXPRESSIONS = [
  "neutral",
  "happy_purr",
  "puppy_plead",
  "cheeky",
  "chaotic_rage",
  "sleepy",
  "surprised",
  "dizzy",
];
const CANONICAL_EFFECTS = [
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
];

const CANONICAL_BONE_PARENTS = {
  root: null,
  pelvis: "root",
  spine: "pelvis",
  chest: "spine",
  neck: "chest",
  head: "neck",
  ear_l_base: "head",
  ear_l_tip: "ear_l_base",
  ear_r_base: "head",
  ear_r_tip: "ear_r_base",
  arm_l_shoulder: "chest",
  arm_l_paw: "arm_l_shoulder",
  arm_r_shoulder: "chest",
  arm_r_paw: "arm_r_shoulder",
  leg_l_hip: "pelvis",
  leg_l_foot: "leg_l_hip",
  leg_r_hip: "pelvis",
  leg_r_foot: "leg_r_hip",
  tail_base: "pelvis",
  tail_tip: "tail_base",
};

// ---------------------------------------------------------------------------
// Minimal, strict JSON Schema Draft 2020-12 validator (no external deps)
// ---------------------------------------------------------------------------

function resolveRef(rootSchema, ref) {
  if (!ref.startsWith("#/")) {
    throw new Error(`Unsupported external $ref: ${ref}`);
  }
  const parts = ref.slice(2).split("/").map((p) => p.replace(/~1/g, "/").replace(/~0/g, "~"));
  let cur = rootSchema;
  for (const part of parts) {
    if (cur && typeof cur === "object" && part in cur) {
      cur = cur[part];
    } else {
      throw new Error(`Unresolved $ref: ${ref}`);
    }
  }
  return cur;
}

function getJsonType(val) {
  if (val === null) return "null";
  if (Array.isArray(val)) return "array";
  if (typeof val === "number") return Number.isInteger(val) ? "integer" : "number";
  return typeof val;
}

function matchesType(val, expectedType) {
  const actual = getJsonType(val);
  if (expectedType === "number") return actual === "number" || actual === "integer";
  return actual === expectedType;
}

function validateAgainstSchema(data, schema, rootSchema = schema, instancePath = "$") {
  const errors = [];
  if (!schema || typeof schema !== "object") return errors;

  if (schema.$ref) {
    const target = resolveRef(rootSchema, schema.$ref);
    return validateAgainstSchema(data, target, rootSchema, instancePath);
  }

  if (schema.anyOf) {
    const anyPassed = schema.anyOf.some(
      (sub) => validateAgainstSchema(data, sub, rootSchema, instancePath).length === 0
    );
    if (!anyPassed) {
      errors.push(`${instancePath}: value did not match anyOf branches`);
      return errors;
    }
  }

  if (schema.oneOf) {
    const matches = schema.oneOf.filter(
      (sub) => validateAgainstSchema(data, sub, rootSchema, instancePath).length === 0
    ).length;
    if (matches !== 1) {
      errors.push(`${instancePath}: expected exactly 1 oneOf match, got ${matches}`);
      return errors;
    }
  }

  if (schema.allOf) {
    for (const sub of schema.allOf) {
      errors.push(...validateAgainstSchema(data, sub, rootSchema, instancePath));
    }
  }

  if ("const" in schema && data !== schema.const) {
    errors.push(`${instancePath}: expected const ${JSON.stringify(schema.const)}, got ${JSON.stringify(data)}`);
  }

  if (schema.enum && !schema.enum.includes(data)) {
    errors.push(`${instancePath}: value ${JSON.stringify(data)} not in enum [${schema.enum.join(", ")}]`);
  }

  if (schema.type) {
    const allowed = Array.isArray(schema.type) ? schema.type : [schema.type];
    if (!allowed.some((t) => matchesType(data, t))) {
      errors.push(`${instancePath}: expected type ${allowed.join("|")}, got ${getJsonType(data)}`);
      return errors;
    }
  }

  if (typeof data === "string") {
    if (schema.minLength !== undefined && data.length < schema.minLength) {
      errors.push(`${instancePath}: string length ${data.length} < minLength ${schema.minLength}`);
    }
    if (schema.maxLength !== undefined && data.length > schema.maxLength) {
      errors.push(`${instancePath}: string length ${data.length} > maxLength ${schema.maxLength}`);
    }
    if (schema.pattern !== undefined) {
      const re = new RegExp(schema.pattern);
      if (!re.test(data)) {
        errors.push(`${instancePath}: string ${JSON.stringify(data)} does not match pattern ${schema.pattern}`);
      }
    }
  }

  if (typeof data === "number") {
    if (schema.minimum !== undefined && data < schema.minimum) {
      errors.push(`${instancePath}: ${data} < minimum ${schema.minimum}`);
    }
    if (schema.exclusiveMinimum !== undefined && data <= schema.exclusiveMinimum) {
      errors.push(`${instancePath}: ${data} <= exclusiveMinimum ${schema.exclusiveMinimum}`);
    }
    if (schema.maximum !== undefined && data > schema.maximum) {
      errors.push(`${instancePath}: ${data} > maximum ${schema.maximum}`);
    }
    if (schema.exclusiveMaximum !== undefined && data >= schema.exclusiveMaximum) {
      errors.push(`${instancePath}: ${data} >= exclusiveMaximum ${schema.exclusiveMaximum}`);
    }
  }

  if (Array.isArray(data)) {
    if (schema.minItems !== undefined && data.length < schema.minItems) {
      errors.push(`${instancePath}: array length ${data.length} < minItems ${schema.minItems}`);
    }
    if (schema.maxItems !== undefined && data.length > schema.maxItems) {
      errors.push(`${instancePath}: array length ${data.length} > maxItems ${schema.maxItems}`);
    }
    if (schema.uniqueItems) {
      const seen = new Set();
      for (const item of data) {
        const key = JSON.stringify(item);
        if (seen.has(key)) {
          errors.push(`${instancePath}: duplicate item ${key} violates uniqueItems`);
          break;
        }
        seen.add(key);
      }
    }
    if (schema.items) {
      data.forEach((item, idx) => {
        errors.push(...validateAgainstSchema(item, schema.items, rootSchema, `${instancePath}[${idx}]`));
      });
    }
  }

  if (data !== null && typeof data === "object" && !Array.isArray(data)) {
    const keys = Object.keys(data);
    if (schema.minProperties !== undefined && keys.length < schema.minProperties) {
      errors.push(`${instancePath}: property count ${keys.length} < minProperties ${schema.minProperties}`);
    }
    if (schema.required) {
      for (const reqKey of schema.required) {
        if (!(reqKey in data)) {
          errors.push(`${instancePath}: missing required property "${reqKey}"`);
        }
      }
    }
    const props = schema.properties ?? {};
    for (const key of keys) {
      if (key in props) {
        errors.push(...validateAgainstSchema(data[key], props[key], rootSchema, `${instancePath}.${key}`));
      } else if (schema.additionalProperties === false) {
        errors.push(`${instancePath}: unexpected property "${key}" (additionalProperties: false)`);
      } else if (schema.additionalProperties && typeof schema.additionalProperties === "object") {
        errors.push(
          ...validateAgainstSchema(data[key], schema.additionalProperties, rootSchema, `${instancePath}.${key}`)
        );
      }
    }
  }

  return errors;
}

// ---------------------------------------------------------------------------
// Semantic validators for skin pack files (beyond JSON Schema)
// ---------------------------------------------------------------------------

function validateAtlasSemantics(atlas) {
  const errors = [];
  if (atlas.baselineY > atlas.frameHeight) {
    errors.push(`atlas.baselineY (${atlas.baselineY}) exceeds frameHeight (${atlas.frameHeight})`);
  }
  const tol = atlas.baselineTolerancePx ?? 2;
  for (const [anim, dirMap] of Object.entries(atlas.frames)) {
    for (const [dir, seq] of Object.entries(dirMap)) {
      seq.forEach((frame, idx) => {
        if (frame.index !== idx) {
          errors.push(`atlas.frames.${anim}.${dir}[${idx}].index is ${frame.index}, expected ${idx}`);
        }
        if (frame.x + frame.w > atlas.atlasWidth || frame.y + frame.h > atlas.atlasHeight) {
          errors.push(
            `atlas.frames.${anim}.${dir}[${idx}] rect (${frame.x},${frame.y},${frame.w},${frame.h}) exceeds atlas bounds (${atlas.atlasWidth}x${atlas.atlasHeight})`
          );
        }
        if (Math.abs(frame.anchorY - atlas.baselineY) > tol) {
          errors.push(
            `atlas.frames.${anim}.${dir}[${idx}].anchorY (${frame.anchorY}) drifts from baselineY (${atlas.baselineY}) by more than ${tol}px`
          );
        }
      });
    }
  }
  return errors;
}

function validateRigSemantics(rig) {
  const errors = [];
  const declared = new Map();
  for (const bone of rig.bones) {
    if (declared.has(bone.id)) {
      errors.push(`rig.bones duplicate bone id "${bone.id}"`);
    }
    if (bone.parent !== null && !declared.has(bone.parent)) {
      errors.push(`rig.bones "${bone.id}" references parent "${bone.parent}" before parent is declared`);
    }
    declared.set(bone.id, bone.parent);
  }
  for (const [boneId, expectedParent] of Object.entries(CANONICAL_BONE_PARENTS)) {
    if (!declared.has(boneId)) {
      errors.push(`rig.bones missing canonical bone "${boneId}"`);
    } else if (declared.get(boneId) !== expectedParent) {
      errors.push(
        `rig.bones "${boneId}" parent is ${JSON.stringify(declared.get(boneId))}, expected ${JSON.stringify(expectedParent)}`
      );
    }
  }
  for (const spring of rig.springs) {
    if (!declared.has(spring.boneId)) {
      errors.push(`rig.springs references unknown boneId "${spring.boneId}"`);
    }
    if (spring.minAngleDeg > spring.maxAngleDeg) {
      errors.push(`rig.springs "${spring.boneId}" has minAngleDeg > maxAngleDeg`);
    }
  }
  const partIds = new Set();
  for (const part of rig.parts) {
    if (partIds.has(part.id)) errors.push(`rig.parts duplicate part id "${part.id}"`);
    partIds.add(part.id);
    if (!declared.has(part.boneId)) {
      errors.push(`rig.parts "${part.id}" references unknown boneId "${part.boneId}"`);
    }
  }
  for (const [view, order] of Object.entries(rig.zOrderByView)) {
    for (const pid of order) {
      if (!partIds.has(pid)) {
        errors.push(`rig.zOrderByView.${view} references unknown partId "${pid}"`);
      }
    }
  }
  const checkKeyframes = (label, keyframes) => {
    let prevT = -1;
    for (let i = 0; i < keyframes.length; i++) {
      const kf = keyframes[i];
      if (kf.t < prevT) {
        errors.push(`${label}[${i}].t (${kf.t}) is out of order`);
      }
      prevT = kf.t;
      for (const boneId of Object.keys(kf.bones)) {
        if (!declared.has(boneId)) {
          errors.push(`${label}[${i}] references unknown bone "${boneId}"`);
        }
      }
    }
    if (keyframes.length > 0 && (keyframes[0].t !== 0 || keyframes[keyframes.length - 1].t !== 1)) {
      errors.push(`${label} must start at t=0 and end at t=1`);
    }
  };
  for (const [animName, anim] of Object.entries(rig.animations)) {
    checkKeyframes(`rig.animations.${animName}.keyframes`, anim.keyframes);
    if (anim.viewOverrides) {
      for (const [view, ov] of Object.entries(anim.viewOverrides)) {
        checkKeyframes(`rig.animations.${animName}.viewOverrides.${view}.keyframes`, ov.keyframes);
      }
    }
  }
  return errors;
}

function validateManifestCrossRefs(manifest, atlas, rig) {
  const errors = [];
  if (atlas && atlas.skinId !== manifest.id) {
    errors.push(`atlas.skinId ("${atlas.skinId}") does not match manifest.id ("${manifest.id}")`);
  }
  if (rig && rig.skinId !== manifest.id) {
    errors.push(`rig.skinId ("${rig.skinId}") does not match manifest.id ("${manifest.id}")`);
  }
  for (const [animId, anim] of Object.entries(manifest.animations)) {
    if (anim.sound && !(anim.sound in manifest.sounds)) {
      errors.push(`manifest.animations.${animId}.sound ("${anim.sound}") missing from manifest.sounds`);
    }
    if (anim.mirrorMap) {
      const authoredDirs = new Set(anim.directions ?? (anim.directional ? CANONICAL_VIEWS_5 : ["S"]));
      for (const [mirroredDir, sourceDir] of Object.entries(anim.mirrorMap)) {
        if (!authoredDirs.has(sourceDir)) {
          errors.push(
            `manifest.animations.${animId}.mirrorMap.${mirroredDir} points to "${sourceDir}", which is not in authored directions [${[...authoredDirs].join(", ")}]`
          );
        }
      }
    }
    if (anim.mode === "sheet") {
      if (!atlas) {
        errors.push(`manifest.animations.${animId} uses mode="sheet" but atlas file is missing`);
      } else if (!(animId in atlas.frames)) {
        errors.push(`manifest.animations.${animId} uses mode="sheet" but is missing from atlas.frames`);
      }
    }
    if (anim.mode === "rig") {
      if (!rig) {
        errors.push(`manifest.animations.${animId} uses mode="rig" but rig file is missing`);
      } else if (!(animId in rig.animations)) {
        errors.push(`manifest.animations.${animId} uses mode="rig" but is missing from rig.animations`);
      }
    }
  }
  return errors;
}

// ---------------------------------------------------------------------------
// Reference deterministic State Machine (exact mirror of state-machine.spec.json)
// ---------------------------------------------------------------------------

class ReferenceStateMachine {
  constructor(spec) {
    this.spec = spec;
    this.reset();
  }

  reset() {
    const dir = this.spec.directions.initialDirection;
    const cm = this.spec.directions.canonicalMap[dir];
    this.state = "idle";
    this.direction = dir;
    this.canonicalView = cm.view;
    this.flipX = cm.flipX;
    this.expression = this.spec.states.idle.expression;
    this.effect = this.spec.states.idle.effect;
    this.sound = null;
    this.nowMs = 0;
    this.stateElapsedMs = 0;
    this.stateDurationMs = this.spec.states.idle.defaultDurationMs;
    this.stillMs = 0;
    this.noMoveMs = 0;
    this.hasPointer = false;
    this.pointerX = 0;
    this.pointerY = 0;
    this.anchorX = 0;
    this.anchorY = 0;
    this.shakeSamples = [];
    this.purrCooldownUntilMs = 0;
    this.rollAngleDeg = 0;
    this.rollDirection = 0;
    this.rollSpeedDegPerSec = 0;
    this.dragging = false;
    this.activePropId = null;
    this.loadingActive = false;
    this.loadingRemainingMs = null;
    this.reducedMotion = false;
  }

  snapshot() {
    return {
      state: this.state,
      direction: this.direction,
      canonicalView: this.canonicalView,
      flipX: this.flipX,
      expression: this.expression,
      effect: this.effect,
      sound: this.sound,
      rollAngleDeg: this.rollAngleDeg,
      rollDirection: this.rollDirection,
      rollSpeedDegPerSec: this.rollSpeedDegPerSec,
      stateElapsedMs: this.stateElapsedMs,
      stillMs: this.stillMs,
      loadingActive: this.loadingActive,
      dragging: this.dragging,
      reducedMotion: this.reducedMotion,
    };
  }

  setDirection(dir) {
    const cm = this.spec.directions.canonicalMap[dir];
    this.direction = dir;
    this.canonicalView = cm.view;
    this.flipX = cm.flipX;
  }

  directionFromDelta(dx, dy) {
    const angleDeg = (Math.atan2(dy, dx) * 180) / Math.PI;
    const norm = ((angleDeg % 360) + 360) % 360;
    const sector = Math.floor(((norm + 22.5) % 360) / 45);
    return this.spec.directions.angleSectorsClockwiseFromEast[sector];
  }

  /** Small motions must leave the current sector by a margin before the pet turns. */
  turnTo(dx, dy, dist) {
    const mv = this.spec.constants.movement;
    const axis = this.spec.directions.angleSectorsClockwiseFromEast.indexOf(this.direction) * 45;
    const angle = (Math.atan2(dy, dx) * 180) / Math.PI;
    const off = Math.abs(((((angle - axis) % 360) + 540) % 360) - 180);
    if (dist >= mv.directionLeashPx || off > 22.5 + mv.directionHysteresisDeg) {
      this.setDirection(this.directionFromDelta(dx, dy));
    }
  }

  currentPriority() {
    return this.spec.states[this.state].priority;
  }

  enterState(nextState, { durationMsOverride, emitSound = true, soundOverride } = {}) {
    const def = this.spec.states[nextState];
    this.state = nextState;
    this.stateElapsedMs = 0;
    this.stateDurationMs = durationMsOverride !== undefined ? durationMsOverride : def.defaultDurationMs;
    this.expression = def.expression;
    this.effect = def.effect;
    this.sound = soundOverride !== undefined ? soundOverride : emitSound ? def.entrySound : null;

    if (nextState === "spin_fall") {
      this.shakeSamples = [];
    }
    if (nextState === "purr_turn") {
      const purrDur = this.stateDurationMs ?? this.spec.constants.durationsMs.purr_turn;
      this.purrCooldownUntilMs = this.nowMs + purrDur + this.spec.constants.shake.purrCooldownMs;
    }
    if (nextState === "idle") {
      this.noMoveMs = 0;
      this.rollDirection = 0;
      this.rollSpeedDegPerSec = 0;
    }
    if (!["idle", "sit", "lie_down", "sleep"].includes(nextState)) {
      this.stillMs = 0;
    }
  }

  returnToRestingState() {
    const def = this.spec.states[this.state];
    if (def.nextState && this.stateDurationMs !== null && this.stateElapsedMs >= this.stateDurationMs) {
      this.enterState(def.nextState, { emitSound: true });
      return;
    }
    if (this.dragging) {
      this.enterState("drag_toy", { emitSound: false });
    } else if (this.loadingActive) {
      this.enterState("loading", { emitSound: false });
    } else {
      this.stillMs = 0;
      this.enterState("idle", { emitSound: false });
    }
  }

  evaluateShake(windowMs) {
    const cfg = this.spec.constants.shake;
    this.shakeSamples = this.shakeSamples.filter((s) => s.timeMs >= this.nowMs - cfg.hardWindowMs);
    const samples = this.shakeSamples.filter((s) => s.timeMs >= this.nowMs - windowMs);

    let totalDistancePx = 0;
    let accX = 0;
    let lastDirX = 0;
    let reversalsX = 0;
    let accY = 0;
    let lastDirY = 0;
    let reversalsY = 0;

    for (const s of samples) {
      totalDistancePx += s.dist;
      accX += s.dx;
      if (Math.abs(accX) >= cfg.minSegmentPx) {
        const dir = accX > 0 ? 1 : -1;
        if (lastDirX !== 0 && dir !== lastDirX) reversalsX++;
        lastDirX = dir;
        accX = 0;
      }
      accY += s.dy;
      if (Math.abs(accY) >= cfg.minSegmentPx) {
        const dir = accY > 0 ? 1 : -1;
        if (lastDirY !== 0 && dir !== lastDirY) reversalsY++;
        lastDirY = dir;
        accY = 0;
      }
    }
    return {
      reversals: Math.max(reversalsX, reversalsY),
      totalDistancePx,
    };
  }

  step(event) {
    const dtMs = event.dtMs ?? 0;
    this.sound = null;

    // 1. Reset
    if (event.type === "reset") {
      this.reset();
      return this.snapshot();
    }

    // 2. Clock & timed loading background countdown
    this.nowMs += dtMs;
    let transitionedByExpiry = false;
    if (this.loadingActive && this.loadingRemainingMs !== null) {
      this.loadingRemainingMs -= dtMs;
      if (this.loadingRemainingMs <= 0) {
        this.loadingActive = false;
        this.loadingRemainingMs = null;
        if (this.state === "loading") {
          this.returnToRestingState();
          transitionedByExpiry = true;
        }
      }
    }

    // 3. Control events
    if (event.type === "set_reduced_motion") {
      this.reducedMotion = Boolean(event.enabled);
      if (this.reducedMotion) {
        this.shakeSamples = [];
        this.dragging = false;
        this.activePropId = null;
        this.loadingActive = false;
        this.loadingRemainingMs = null;
        this.stillMs = 0;
        this.enterState("idle", { emitSound: false });
      }
      return this.snapshot();
    }

    if (event.type === "force_state") {
      if (event.direction) this.setDirection(event.direction);
      // A timed drag ends by itself; only an open-ended one waits for drag_end.
      this.dragging = event.state === "drag_toy" && !(event.durationMs > 0);
      const hasDuration = event.durationMs !== undefined && event.durationMs !== null;
      const isIndefinite = hasDuration && event.durationMs < 0;
      const resolvedDuration = !hasDuration ? undefined : isIndefinite ? null : event.durationMs;
      if (event.state === "loading") {
        this.loadingActive = true;
        this.loadingRemainingMs = hasDuration && event.durationMs > 0 ? event.durationMs : null;
      } else {
        this.loadingActive = false;
        this.loadingRemainingMs = null;
      }
      const st = this.spec.constants.stillness;
      this.stillMs =
        event.state === "sit"
          ? st.sitAfterMs
          : event.state === "lie_down"
            ? st.lieDownAfterMs
            : event.state === "sleep"
              ? st.sleepAfterMs
              : 0;
      this.enterState(event.state, {
        durationMsOverride: resolvedDuration,
        emitSound: true,
      });
      return this.snapshot();
    }

    // 4. Reduced motion guard
    if (this.reducedMotion) {
      return this.snapshot();
    }

    // 5. Advance timed state expiry
    this.stateElapsedMs += dtMs;
    if (this.stateDurationMs !== null && this.stateElapsedMs >= this.stateDurationMs) {
      this.returnToRestingState();
      transitionedByExpiry = true;
    }

    // 6. Dispatch input event
    let isStationary = false;
    const states = this.spec.states;
    const mv = this.spec.constants.movement;
    const sh = this.spec.constants.shake;
    const rl = this.spec.constants.roll;

    switch (event.type) {
      case "tick": {
        isStationary = true;
        break;
      }
      case "loading_start": {
        this.loadingActive = true;
        this.loadingRemainingMs = event.durationMs != null && event.durationMs > 0 ? event.durationMs : null;
        if (this.currentPriority() <= states.loading.priority) {
          this.enterState("loading", { durationMsOverride: null, emitSound: this.state !== "loading" });
        }
        break;
      }
      case "loading_end": {
        this.loadingActive = false;
        this.loadingRemainingMs = null;
        if (this.state === "loading") {
          this.returnToRestingState();
        }
        break;
      }
      case "drag_start": {
        this.dragging = true;
        this.activePropId = event.propId ?? "default";
        this.stillMs = 0;
        if (this.currentPriority() < states.drag_toy.priority) {
          this.enterState("drag_toy", { emitSound: true });
        }
        break;
      }
      case "drag_end": {
        this.dragging = false;
        this.activePropId = null;
        if (this.state === "drag_toy") {
          this.returnToRestingState();
        }
        break;
      }
      case "mouse_down": {
        const target = this.spec.events.mouse_down.buttonMap[event.button];
        if (!target) throw new Error(`Unknown mouse button: ${event.button}`);
        if (this.currentPriority() <= states[target].priority) {
          this.enterState(target, { emitSound: true });
        }
        break;
      }
      case "voice_trigger": {
        if (this.currentPriority() <= states.voice.priority) {
          const muted = event.volume !== undefined && event.volume <= 0;
          this.enterState("voice", {
            emitSound: !muted,
            soundOverride: muted ? null : "voice",
          });
        }
        break;
      }
      case "wheel": {
        const deltaY = event.deltaY ?? 0;
        if (deltaY !== 0 && this.currentPriority() <= states.roll.priority) {
          const dAngle = deltaY * rl.degPerWheelUnit;
          this.rollAngleDeg = (((this.rollAngleDeg + dAngle) % 360) + 360) % 360;
          this.rollDirection = deltaY > 0 ? 1 : -1;
          const effDt = Math.max(dtMs, rl.minDtMsForSpeed);
          const rawSpeed = (dAngle / effDt) * 1000;
          this.rollSpeedDegPerSec = Math.max(-rl.maxSpeedDegPerSec, Math.min(rl.maxSpeedDegPerSec, rawSpeed));
          this.stillMs = 0;
          if (this.state === "roll") {
            this.stateElapsedMs = 0;
            this.stateDurationMs = rl.holdMs;
          } else {
            this.enterState("roll", { durationMsOverride: rl.holdMs, emitSound: true });
          }
        }
        break;
      }
      case "pointer_move": {
        let dx = 0;
        let dy = 0;
        let dist = 0;
        let speedPxPerSec = 0;
        if (!this.hasPointer) {
          this.hasPointer = true;
          this.pointerX = this.anchorX = event.x;
          this.pointerY = this.anchorY = event.y;
        } else {
          dx = event.x - this.pointerX;
          dy = event.y - this.pointerY;
          dist = Math.hypot(dx, dy);
          this.pointerX = event.x;
          this.pointerY = event.y;
          speedPxPerSec = dtMs > 0 ? (dist / dtMs) * 1000 : 0;
        }

        // The anchor trails the pointer on a leash, so hand jitter does not turn the pet.
        const leashX = event.x - this.anchorX;
        const leashY = event.y - this.anchorY;
        const leash = Math.hypot(leashX, leashY);
        const taut = leash > mv.directionLeashPx;
        if ((dist >= mv.directionMinDeltaPx || taut) && leash >= mv.directionMinDeltaPx) {
          this.turnTo(leashX, leashY, dist);
        }
        if (taut) {
          this.anchorX = event.x - (leashX / leash) * mv.directionLeashPx;
          this.anchorY = event.y - (leashY / leash) * mv.directionLeashPx;
        }

        if (dist > 0 && this.state !== "spin_fall") {
          this.shakeSamples.push({ timeMs: this.nowMs, dx, dy, dist });
          const hard = this.evaluateShake(sh.hardWindowMs);
          if (hard.reversals >= sh.hardMinReversals && hard.totalDistancePx >= sh.hardMinDistancePx) {
            this.enterState("spin_fall", { emitSound: true });
            return this.snapshot();
          }
          const { reversals, totalDistancePx } = this.evaluateShake(sh.windowMs);
          if (
            reversals >= sh.gentleMinReversals &&
            totalDistancePx >= sh.gentleMinDistancePx &&
            this.nowMs >= this.purrCooldownUntilMs &&
            this.currentPriority() < states.purr_turn.priority
          ) {
            this.enterState("purr_turn", { emitSound: true });
            return this.snapshot();
          }
        }

        if (dist < mv.movementActiveThresholdPx) {
          isStationary = true;
        } else {
          if (this.state === "sleep") {
            if (dist >= mv.wakeMovementThresholdPx) {
              this.noMoveMs = 0;
              this.enterState("wake_up", { emitSound: true });
            }
          } else if (this.currentPriority() <= states.run.priority) {
            this.stillMs = 0;
            let target = this.state;
            if (speedPxPerSec >= mv.runSpeedPxPerSec) {
              this.noMoveMs = 0;
              target = "run";
            } else if (this.state === "run" && speedPxPerSec >= mv.runToWalkSpeedPxPerSec) {
              this.noMoveMs = 0;
              target = "run";
            } else if (speedPxPerSec >= mv.walkSpeedPxPerSec) {
              this.noMoveMs = 0;
              target = "walk";
            } else if (this.state === "sit" || this.state === "lie_down") {
              if (dist >= mv.wakeMovementThresholdPx) {
                this.noMoveMs = 0;
                target = "idle";
              }
            } else if (this.state === "walk" || this.state === "run") {
              isStationary = true;
            }
            if (!isStationary && target !== this.state) {
              this.enterState(target, { emitSound: true });
            }
          }
        }
        break;
      }
      default:
        throw new Error(`Unknown event type: ${event.type}`);
    }

    // 7. Stationary progression (locomotion stop grace & stillness chain)
    if (isStationary && !transitionedByExpiry) {
      if (this.state === "walk" || this.state === "run") {
        this.noMoveMs += dtMs;
        if (this.stateDurationMs === null && this.noMoveMs >= mv.locomotionStopGraceMs) {
          this.returnToRestingState();
        }
      } else if (["idle", "sit", "lie_down", "sleep"].includes(this.state)) {
        this.stillMs += dtMs;
        const st = this.spec.constants.stillness;
        if (this.stillMs >= st.sleepAfterMs && this.state !== "sleep") {
          this.enterState("sleep", { emitSound: true });
        } else if (this.stillMs >= st.lieDownAfterMs && this.stillMs < st.sleepAfterMs && this.state !== "lie_down") {
          this.enterState("lie_down", { emitSound: true });
        } else if (this.stillMs >= st.sitAfterMs && this.stillMs < st.lieDownAfterMs && this.state !== "sit") {
          this.enterState("sit", { emitSound: true });
        }
      }
    }

    return this.snapshot();
  }
}

// ---------------------------------------------------------------------------
// Reference Fixtures (Positive & Negative) to prove schemas actively validate
// ---------------------------------------------------------------------------

function buildReferenceManifest() {
  const actionLabels = {};
  const animations = {};
  for (const state of CANONICAL_STATES) {
    actionLabels[state] = { vi: `Trạng thái ${state}`, en: `State ${state}` };
    const isSheet = ["loading", "sleep", "both_paws", "roll", "spin_fall"].includes(state);
    animations[state] = {
      mode: isSheet ? "sheet" : "rig",
      fps: isSheet ? 16 : 60,
      loop: ["idle", "walk", "run", "sit", "loading", "lie_down", "sleep", "drag_toy", "roll"].includes(state),
      frameCount: isSheet ? 16 : 24,
      directional: ["idle", "walk", "run", "drag_toy"].includes(state),
      directions: ["idle", "walk", "run", "drag_toy"].includes(state) ? [...CANONICAL_VIEWS_5] : ["S"],
      mirrorMap: ["idle", "walk", "run", "drag_toy"].includes(state)
        ? { SE: "SW", E: "W", NE: "NW" }
        : undefined,
      expression: "neutral",
      effect: state === "sleep" ? "zzz" : "none",
    };
    if (!animations[state].mirrorMap) delete animations[state].mirrorMap;
  }
  return {
    schemaVersion: "1.0.0",
    id: "snowball",
    version: "1.0.0",
    author: "MyCursorPet",
    license: "Personal-Use-Only",
    name: { vi: "Snowball (Thỏ Đại Ca)", en: "Snowball" },
    description: {
      vi: "Thỏ trắng xù hai mặt: ngây thơ long lanh và đại ca gầm rú.",
      en: "Fluffy white bunny with innocent charm and chaotic boss energy.",
    },
    accentColorHex: "#F97316",
    avatar: "preview/avatar.png",
    defaultMode: "companion",
    companionOffsetPx: { x: 28, y: 24 },
    hotspotAnchor: { x: 0.5, y: 0.88 },
    displaySizePx: 64,
    outlineTheme: {
      innerHex: "#2A303C",
      outerHex: "#FFFFFF",
      innerWidthPx: 1.5,
      outerWidthPx: 3,
      shadowRgba: "rgba(15, 23, 42, 0.16)",
    },
    atlasPath: "atlas/atlas.json",
    rigPath: "rig/rig.json",
    prop: {
      id: "carrot",
      label: { vi: "Củ cà rốt", en: "Carrot" },
      icon: "props/carrot_icon.png",
      sprite: "props/carrot.png",
      displaySizePx: 36,
      anchor: { x: 0.5, y: 0.5 },
    },
    actionLabels,
    speechLines: {
      vi: ["XÙ BÔNG ĐÂY!", "GRRR!", "CÀ RỐT ĐÂU!"],
      en: ["FLUFFY!", "GRRR!", "CARROT!"],
    },
    soundSynthPreset: "bunny",
    volumeScale: 0.85,
    sounds: {
      voice: "sounds/voice.wav",
      left_paw: "sounds/left_paw.wav",
      right_paw: "sounds/right_paw.wav",
      both_paws: "sounds/both_paws.wav",
      purr_turn: "sounds/purr_turn.wav",
      spin_fall: "sounds/spin_fall.wav",
      roll: "sounds/roll.wav",
      sleep: "sounds/sleep.wav",
      wake_up: "sounds/wake_up.wav",
      drag_toy: "sounds/drag_toy.wav",
      loading: "sounds/loading.wav",
      step: "sounds/step.wav",
    },
    animations,
  };
}

function buildReferenceAtlas() {
  const sheetStates = ["loading", "sleep", "both_paws", "roll", "spin_fall"];
  const frames = {};
  let y = 0;
  for (const st of sheetStates) {
    frames[st] = {
      S: [
        { index: 0, x: 0, y, w: 256, h: 256, anchorX: 128, anchorY: 224 },
        { index: 1, x: 256, y, w: 256, h: 256, anchorX: 128, anchorY: 225 },
      ],
    };
    y += 256;
  }
  return {
    schemaVersion: "1.0.0",
    skinId: "snowball",
    imageWebp: "atlas.webp",
    imagePng: "atlas.png",
    atlasWidth: 1024,
    atlasHeight: 2048,
    frameWidth: 256,
    frameHeight: 256,
    baselineY: 224,
    baselineTolerancePx: 2,
    paddingPx: 2,
    pixelRatio: 4,
    alphaCutoff: 16,
    frames,
  };
}

function buildReferenceRig() {
  const bones = Object.entries(CANONICAL_BONE_PARENTS).map(([id, parent], idx) => ({
    id,
    parent,
    x: id === "root" ? 128 : 0,
    y: id === "root" ? 224 : -10,
    length: id === "root" ? 0 : 18 + (idx % 5) * 4,
    rotationDeg: 0,
    scaleX: 1,
    scaleY: 1,
    colorHex: id.startsWith("ear")
      ? "#F472B6"
      : id.startsWith("arm")
        ? "#38BDF8"
        : id.startsWith("leg")
          ? "#34D399"
          : id.startsWith("tail")
            ? "#A78BFA"
            : "#F5B731",
  }));
  const expressions = {
    neutral: { label: { vi: "Ngây thơ", en: "Neutral" }, overlayImage: "parts/expr_neutral.png", eyeScaleY: 1, browAngleDeg: 0, mouthShape: "smile", blinkEnabled: true, blushAlpha: 0.1 },
    happy_purr: { label: { vi: "Nũng nịu", en: "Happy Purr" }, overlayImage: "parts/expr_happy_purr.png", eyeScaleY: 0.25, browAngleDeg: -4, mouthShape: "open_happy", blinkEnabled: false, blushAlpha: 0.45 },
    puppy_plead: { label: { vi: "Mắt long lanh", en: "Puppy Plead" }, overlayImage: "parts/expr_puppy_plead.png", eyeScaleY: 1.25, browAngleDeg: -12, mouthShape: "plead", blinkEnabled: true, blushAlpha: 0.2 },
    cheeky: { label: { vi: "Tinh nghịch", en: "Cheeky" }, overlayImage: "parts/expr_cheeky.png", eyeScaleY: 0.9, browAngleDeg: 8, mouthShape: "smirk_teeth", blinkEnabled: true, blushAlpha: 0.15 },
    chaotic_rage: { label: { vi: "Đại ca gầm", en: "Chaotic Rage" }, overlayImage: "parts/expr_chaotic_rage.png", eyeScaleY: 0.85, browAngleDeg: 28, mouthShape: "shout", blinkEnabled: false, blushAlpha: 0 },
    sleepy: { label: { vi: "Buồn ngủ", en: "Sleepy" }, overlayImage: "parts/expr_sleepy.png", eyeScaleY: 0.1, browAngleDeg: -6, mouthShape: "sleep", blinkEnabled: false, blushAlpha: 0.2 },
    surprised: { label: { vi: "Giật mình", en: "Surprised" }, overlayImage: "parts/expr_surprised.png", eyeScaleY: 1.35, browAngleDeg: -16, mouthShape: "o_surprise", blinkEnabled: false, blushAlpha: 0 },
    dizzy: { label: { vi: "Choáng váng", en: "Dizzy" }, overlayImage: "parts/expr_dizzy.png", eyeScaleY: 1, browAngleDeg: 10, mouthShape: "wobbly", blinkEnabled: false, blushAlpha: 0.25 },
  };
  const parts = [
    { id: "tail", boneId: "tail_base", image: "parts/tail.png", width: 48, height: 48, pivotX: 0.5, pivotY: 0.5 },
    { id: "body", boneId: "spine", image: "parts/body.png", width: 120, height: 120, pivotX: 0.5, pivotY: 0.8 },
    { id: "head", boneId: "head", image: "parts/head.png", width: 132, height: 124, pivotX: 0.5, pivotY: 0.75 },
    { id: "ear_l", boneId: "ear_l_base", image: "parts/ear_l.png", width: 44, height: 96, pivotX: 0.5, pivotY: 0.9 },
    { id: "ear_r", boneId: "ear_r_base", image: "parts/ear_r.png", width: 44, height: 96, pivotX: 0.5, pivotY: 0.9 },
    { id: "arm_l", boneId: "arm_l_shoulder", image: "parts/arm_l.png", width: 44, height: 52, pivotX: 0.5, pivotY: 0.2 },
    { id: "arm_r", boneId: "arm_r_shoulder", image: "parts/arm_r.png", width: 44, height: 52, pivotX: 0.5, pivotY: 0.2 },
    { id: "leg_l", boneId: "leg_l_hip", image: "parts/leg_l.png", width: 48, height: 52, pivotX: 0.5, pivotY: 0.2 },
    { id: "leg_r", boneId: "leg_r_hip", image: "parts/leg_r.png", width: 48, height: 52, pivotX: 0.5, pivotY: 0.2 },
  ];
  const rigStates = CANONICAL_STATES.filter((s) => !["loading", "sleep", "both_paws", "roll", "spin_fall"].includes(s));
  const animations = {};
  for (const st of rigStates) {
    animations[st] = {
      fps: 60,
      loop: ["idle", "walk", "run", "sit", "lie_down", "drag_toy"].includes(st),
      durationMs: 600,
      expression: "neutral",
      interpolation: "easeInOut",
      keyframes: [
        { t: 0, bones: { spine: { y: 0, scaleY: 1 } } },
        { t: 0.5, bones: { spine: { y: -4, scaleY: 1.04 } } },
        { t: 1, bones: { spine: { y: 0, scaleY: 1 } } },
      ],
    };
  }
  return {
    schemaVersion: "1.0.0",
    skinId: "snowball",
    canvasSize: { width: 256, height: 256, baselineY: 224 },
    bones,
    springs: [
      { boneId: "ear_l_base", stiffness: 180, damping: 14, mass: 1, gravityScale: 0.35, velocityInfluence: 0.28, minAngleDeg: -45, maxAngleDeg: 45 },
      { boneId: "ear_l_tip", stiffness: 140, damping: 12, mass: 0.8, gravityScale: 0.45, velocityInfluence: 0.35, minAngleDeg: -55, maxAngleDeg: 55 },
      { boneId: "ear_r_base", stiffness: 180, damping: 14, mass: 1, gravityScale: 0.35, velocityInfluence: 0.28, minAngleDeg: -45, maxAngleDeg: 45 },
      { boneId: "ear_r_tip", stiffness: 140, damping: 12, mass: 0.8, gravityScale: 0.45, velocityInfluence: 0.35, minAngleDeg: -55, maxAngleDeg: 55 },
      { boneId: "tail_base", stiffness: 220, damping: 16, mass: 0.7, gravityScale: 0.2, velocityInfluence: 0.22, minAngleDeg: -35, maxAngleDeg: 35 },
      { boneId: "tail_tip", stiffness: 190, damping: 14, mass: 0.5, gravityScale: 0.25, velocityInfluence: 0.3, minAngleDeg: -40, maxAngleDeg: 40 },
    ],
    expressions,
    parts,
    zOrderByView: {
      S: ["tail", "ear_l", "ear_r", "leg_l", "leg_r", "body", "arm_l", "arm_r", "head"],
      SW: ["arm_r", "leg_r", "ear_r", "tail", "body", "head", "ear_l", "leg_l", "arm_l"],
      W: ["arm_r", "leg_r", "ear_r", "tail", "body", "head", "ear_l", "leg_l", "arm_l"],
      NW: ["arm_r", "leg_r", "head", "body", "ear_r", "ear_l", "leg_l", "arm_l", "tail"],
      N: ["arm_l", "arm_r", "leg_l", "leg_r", "head", "body", "ear_l", "ear_r", "tail"],
    },
    animations,
  };
}

// ---------------------------------------------------------------------------
// Main Runner
// ---------------------------------------------------------------------------

function readJson(filePath) {
  const raw = fs.readFileSync(filePath, "utf8");
  return JSON.parse(raw);
}

function assertEqualSet(label, actualArr, expectedArr, failures) {
  const a = [...new Set(actualArr)].sort();
  const e = [...new Set(expectedArr)].sort();
  if (a.length !== e.length || a.some((v, i) => v !== e[i])) {
    failures.push(`${label}: mismatch.\n  actual:   [${a.join(", ")}]\n  expected: [${e.join(", ")}]`);
  }
}

/** The act atlas has the same shape as the main one, but its frames are keyed by act id. */
function validateActs(manifest, skinDir, schemas) {
  const { atlasPath, clips } = manifest.acts;
  const file = path.join(skinDir, atlasPath);
  if (!fs.existsSync(file)) return [`Missing act atlas on disk: ${atlasPath}`];
  const atlas = readJson(file);
  const schema = structuredClone(schemas.atlas);
  schema.properties.frames.properties = Object.fromEntries(Object.keys(clips).map((id) => [id, { $ref: "#/$defs/directionFrameMap" }]));
  const errors = [...validateAgainstSchema(atlas, schema, schema, "acts"), ...validateAtlasSemantics(atlas)];
  if (atlas.skinId !== manifest.id) errors.push(`acts.skinId ("${atlas.skinId}") does not match manifest.id ("${manifest.id}")`);
  for (const [id, clip] of Object.entries(clips)) {
    const views = atlas.frames[id] ?? {};
    for (const view of clip.directional ? CANONICAL_VIEWS_5 : ["S"]) {
      if (views[view]?.length !== clip.frameCount) errors.push(`acts.${id}.${view} has ${views[view]?.length ?? 0} frames, manifest says ${clip.frameCount}`);
    }
    if (clip.sound && !(clip.sound in manifest.sounds)) errors.push(`acts.${id}.sound ("${clip.sound}") missing from manifest.sounds`);
  }
  for (const img of [atlas.imagePng, atlas.imageWebp]) {
    if (img && !fs.existsSync(path.join(path.dirname(file), img))) {
      errors.push(`Missing act atlas image on disk: ${img}`);
    }
  }
  return errors;
}

function validateExternalSkin(skinDir, schemas) {
  const failures = [];
  const manifestPath = path.join(skinDir, "manifest.json");
  if (!fs.existsSync(manifestPath)) {
    failures.push(`Missing manifest.json in ${skinDir}`);
    return failures;
  }
  const manifest = readJson(manifestPath);
  failures.push(...validateAgainstSchema(manifest, schemas.manifest, schemas.manifest, "manifest"));

  let atlas = null;
  const atlasRel = manifest.atlasPath ?? "atlas/atlas.json";
  const atlasPath = path.join(skinDir, atlasRel);
  if (fs.existsSync(atlasPath)) {
    atlas = readJson(atlasPath);
    failures.push(...validateAgainstSchema(atlas, schemas.atlas, schemas.atlas, "atlas"));
    failures.push(...validateAtlasSemantics(atlas));
  }

  let rig = null;
  const rigRel = manifest.rigPath ?? "rig/rig.json";
  const rigPath = path.join(skinDir, rigRel);
  if (fs.existsSync(rigPath)) {
    rig = readJson(rigPath);
    failures.push(...validateAgainstSchema(rig, schemas.rig, schemas.rig, "rig"));
    failures.push(...validateRigSemantics(rig));
  }

  failures.push(...validateManifestCrossRefs(manifest, atlas, rig));
  if (manifest.acts) failures.push(...validateActs(manifest, skinDir, schemas));

  // Verify main atlas view & frameCount completeness for sheet animations
  if (atlas && manifest.animations) {
    for (const [animId, anim] of Object.entries(manifest.animations)) {
      if (anim.mode !== "sheet") continue;
      const views = atlas.frames?.[animId] ?? {};
      const expectedDirs = anim.directions ?? (anim.directional ? CANONICAL_VIEWS_5 : ["S"]);
      for (const dir of expectedDirs) {
        if ((views[dir]?.length ?? 0) !== anim.frameCount) {
          failures.push(
            `atlas.frames.${animId}.${dir} has ${views[dir]?.length ?? 0} frames, manifest says ${anim.frameCount}`
          );
        }
      }
    }
  }

  // Verify referenced asset files exist on disk inside skinDir
  const requiredFiles = [
    manifest.avatar,
    manifest.prop?.icon,
    manifest.prop?.sprite,
    ...Object.values(manifest.animations ?? {}).map((a) => a?.sheetPath),
    ...Object.values(manifest.sounds ?? {}),
  ].filter(Boolean);
  if (atlas) {
    const atlasDir = path.dirname(atlasPath);
    for (const img of [atlas.imagePng, atlas.imageWebp]) {
      if (img && !fs.existsSync(path.join(atlasDir, img))) {
        failures.push(`Missing atlas image on disk: ${path.relative(skinDir, path.join(atlasDir, img))}`);
      }
    }
  }
  if (rig) {
    const rigDir = path.dirname(rigPath);
    const hasRigAsset = (rel) =>
      fs.existsSync(path.join(rigDir, rel)) || fs.existsSync(path.join(skinDir, rel));
    for (const part of rig.parts ?? []) {
      if (part.image && !hasRigAsset(part.image)) {
        failures.push(`Missing rig part "${part.id}" image on disk: ${part.image}`);
      }
      for (const [view, rel] of Object.entries(part.imagesByView ?? {})) {
        if (rel && !hasRigAsset(rel)) {
          failures.push(`Missing rig part "${part.id}" view "${view}" image on disk: ${rel}`);
        }
      }
    }
    for (const [exprId, expr] of Object.entries(rig.expressions ?? {})) {
      if (expr?.overlayImage && !hasRigAsset(expr.overlayImage)) {
        failures.push(`Missing rig expression "${exprId}" overlayImage on disk: ${expr.overlayImage}`);
      }
    }
  }
  for (const rel of requiredFiles) {
    if (!fs.existsSync(path.join(skinDir, rel))) {
      failures.push(`Missing referenced asset on disk: ${rel}`);
    }
  }
  return failures;
}

function main() {
  const args = process.argv.slice(2);
  const skinArgIdx = args.indexOf("--skin");
  const skinDirArg = skinArgIdx >= 0 ? args[skinArgIdx + 1] : null;

  const failures = [];
  let checksPassed = 0;

  // 1. Load & parse all core files
  const schemaFiles = {
    manifest: path.join(__dirname, "schemas", "manifest.schema.json"),
    atlas: path.join(__dirname, "schemas", "atlas.schema.json"),
    rig: path.join(__dirname, "schemas", "rig.schema.json"),
  };
  const specPath = path.join(__dirname, "state-machine.spec.json");
  const testsPath = path.join(__dirname, "state-machine.tests.json");

  const schemas = {};
  for (const [name, p] of Object.entries(schemaFiles)) {
    try {
      schemas[name] = readJson(p);
      if (schemas[name].$schema !== "https://json-schema.org/draft/2020-12/schema") {
        failures.push(`${name}.schema.json must declare Draft 2020-12 $schema`);
      } else {
        checksPassed++;
      }
    } catch (err) {
      failures.push(`Failed to parse ${p}: ${err.message}`);
    }
  }

  let spec;
  let testSuite;
  try {
    spec = readJson(specPath);
    checksPassed++;
  } catch (err) {
    failures.push(`Failed to parse state-machine.spec.json: ${err.message}`);
  }
  try {
    testSuite = readJson(testsPath);
    checksPassed++;
  } catch (err) {
    failures.push(`Failed to parse state-machine.tests.json: ${err.message}`);
  }

  if (failures.length > 0) {
    console.error("FAIL (JSON load errors):\n- " + failures.join("\n- "));
    process.exit(1);
  }

  // Optional external skin validation mode
  if (skinDirArg) {
    const resolved = path.resolve(skinDirArg);
    const skinErrors = validateExternalSkin(resolved, schemas);
    if (skinErrors.length > 0) {
      console.error(`FAIL skin validation (${resolved}):\n- ${skinErrors.join("\n- ")}`);
      process.exit(1);
    }
    console.log(`PASS skin validation: ${resolved}`);
    process.exit(0);
  }

  // 2. Cross-consistency across schemas & state-machine.spec.json
  assertEqualSet("manifest.schema animations.required", schemas.manifest.properties.animations.required, CANONICAL_STATES, failures);
  assertEqualSet("manifest.schema actionLabels.required", schemas.manifest.properties.actionLabels.required, CANONICAL_STATES, failures);
  assertEqualSet("atlas.schema frames.properties", Object.keys(schemas.atlas.properties.frames.properties), CANONICAL_STATES, failures);
  assertEqualSet("rig.schema animations.properties", Object.keys(schemas.rig.properties.animations.properties), CANONICAL_STATES, failures);
  assertEqualSet("state-machine.spec states", Object.keys(spec.states), CANONICAL_STATES, failures);

  assertEqualSet("manifest.schema direction8", schemas.manifest.$defs.direction8.enum, CANONICAL_DIRECTIONS, failures);
  assertEqualSet("atlas.schema directionFrameMap", Object.keys(schemas.atlas.$defs.directionFrameMap.properties), CANONICAL_DIRECTIONS, failures);
  assertEqualSet("rig.schema zOrderByView.required", schemas.rig.properties.zOrderByView.required, CANONICAL_VIEWS_5, failures);
  assertEqualSet("state-machine.spec ordered8", spec.directions.ordered8, CANONICAL_DIRECTIONS, failures);
  assertEqualSet("state-machine.spec canonical5", spec.directions.canonical5, CANONICAL_VIEWS_5, failures);

  assertEqualSet("manifest.schema expressionId", schemas.manifest.$defs.expressionId.enum, CANONICAL_EXPRESSIONS, failures);
  assertEqualSet("rig.schema expressions.required", schemas.rig.properties.expressions.required, CANONICAL_EXPRESSIONS, failures);
  assertEqualSet("manifest.schema effectId", schemas.manifest.$defs.effectId.enum, CANONICAL_EFFECTS, failures);

  // Verify every state in state-machine.spec uses valid expression/effect and consistent durations
  for (const [stId, st] of Object.entries(spec.states)) {
    if (!CANONICAL_EXPRESSIONS.includes(st.expression)) {
      failures.push(`spec.states.${stId}.expression "${st.expression}" is not in CANONICAL_EXPRESSIONS`);
    }
    if (!CANONICAL_EFFECTS.includes(st.effect)) {
      failures.push(`spec.states.${stId}.effect "${st.effect}" is not in CANONICAL_EFFECTS`);
    }
    if (stId in spec.constants.durationsMs && st.defaultDurationMs !== spec.constants.durationsMs[stId]) {
      failures.push(`spec.states.${stId}.defaultDurationMs (${st.defaultDurationMs}) != constants.durationsMs.${stId} (${spec.constants.durationsMs[stId]})`);
    }
  }
  checksPassed += 14;

  // 3. Positive fixture validation against all 3 schemas + semantic cross-checks
  const refManifest = buildReferenceManifest();
  const refAtlas = buildReferenceAtlas();
  const refRig = buildReferenceRig();

  const mErrs = validateAgainstSchema(refManifest, schemas.manifest, schemas.manifest, "refManifest");
  const aErrs = [
    ...validateAgainstSchema(refAtlas, schemas.atlas, schemas.atlas, "refAtlas"),
    ...validateAtlasSemantics(refAtlas),
  ];
  const rErrs = [
    ...validateAgainstSchema(refRig, schemas.rig, schemas.rig, "refRig"),
    ...validateRigSemantics(refRig),
  ];
  const xErrs = validateManifestCrossRefs(refManifest, refAtlas, refRig);

  if (mErrs.length) failures.push(...mErrs); else checksPassed++;
  if (aErrs.length) failures.push(...aErrs); else checksPassed++;
  if (rErrs.length) failures.push(...rErrs); else checksPassed++;
  if (xErrs.length) failures.push(...xErrs); else checksPassed++;

  // 4. Negative fixture checks (prove validator catches intentional errors!)
  const negativeCases = [
    {
      name: "manifest_missing_animation",
      run: () => {
        const bad = structuredClone(refManifest);
        delete bad.animations.spin_fall;
        return validateAgainstSchema(bad, schemas.manifest);
      },
    },
    {
      name: "manifest_path_traversal",
      run: () => {
        const bad = structuredClone(refManifest);
        bad.sounds.voice = "sounds/../../etc/passwd.wav";
        return validateAgainstSchema(bad, schemas.manifest);
      },
    },
    {
      name: "manifest_invalid_hex_color",
      run: () => {
        const bad = structuredClone(refManifest);
        bad.outlineTheme.innerHex = "not-a-color";
        return validateAgainstSchema(bad, schemas.manifest);
      },
    },
    {
      name: "atlas_baseline_drift_exceeded",
      run: () => {
        const bad = structuredClone(refAtlas);
        bad.frames.loading.S[1].anchorY = 232; // drifts 8px > 2px tolerance
        return validateAtlasSemantics(bad);
      },
    },
    {
      name: "rig_missing_canonical_bone",
      run: () => {
        const bad = structuredClone(refRig);
        bad.bones = bad.bones.filter((b) => b.id !== "tail_tip");
        return [...validateAgainstSchema(bad, schemas.rig), ...validateRigSemantics(bad)];
      },
    },
    {
      name: "rig_bad_bone_parent",
      run: () => {
        const bad = structuredClone(refRig);
        const ear = bad.bones.find((b) => b.id === "ear_l_tip");
        ear.parent = "head"; // must be ear_l_base
        return validateRigSemantics(bad);
      },
    },
    {
      name: "rig_viewOverride_unknown_bone",
      run: () => {
        const bad = structuredClone(refRig);
        bad.animations.idle.viewOverrides = {
          W: {
            keyframes: [
              { t: 0, bones: { nonexistent_bone: { x: 1 } } },
              { t: 1, bones: { spine: { x: 0 } } },
            ],
          },
        };
        return validateRigSemantics(bad);
      },
    },
  ];

  for (const nc of negativeCases) {
    const errs = nc.run();
    if (errs.length === 0) {
      failures.push(`Negative test "${nc.name}" unexpectedly PASSED (validator failed to catch intentional defect)`);
    } else {
      checksPassed++;
    }
  }

  // 5. Execute ALL Golden Test Vectors on the reference deterministic State Machine
  if (!Array.isArray(testSuite.vectors) || testSuite.vectors.length < 28) {
    failures.push(`Expected >= 28 Golden Test Vectors, found ${testSuite.vectors?.length ?? 0}`);
  }

  const seenVectorIds = new Set();
  const coveredStates = new Set();
  const coveredDirections = new Set();
  let totalAssertions = 0;

  for (const vec of testSuite.vectors) {
    if (seenVectorIds.has(vec.id)) {
      failures.push(`Duplicate test vector id: ${vec.id}`);
    }
    seenVectorIds.add(vec.id);

    const sm = new ReferenceStateMachine(spec);
    vec.steps.forEach((step, idx) => {
      const actual = sm.step(step.event);
      coveredStates.add(actual.state);
      coveredDirections.add(actual.direction);
      if (step.expect) {
        for (const [field, expectedVal] of Object.entries(step.expect)) {
          totalAssertions++;
          const actualVal = actual[field];
          const match =
            typeof expectedVal === "number" && typeof actualVal === "number"
              ? Math.abs(actualVal - expectedVal) < 1e-6
              : actualVal === expectedVal;
          if (!match) {
            failures.push(
              `Vector ${vec.id} step[${idx}] (${step.event.type}): field "${field}" expected ${JSON.stringify(expectedVal)}, got ${JSON.stringify(actualVal)}`
            );
          }
        }
      }
    });
    checksPassed++;
  }

  // Verify 100% state & direction coverage across Golden Test Vectors
  assertEqualSet("Golden Test Vectors state coverage", [...coveredStates], CANONICAL_STATES, failures);
  assertEqualSet("Golden Test Vectors direction coverage", [...coveredDirections], CANONICAL_DIRECTIONS, failures);
  checksPassed += 2;

  // Negative state-machine assertion check + force_state durationMs parity check (R9)
  {
    const sm = new ReferenceStateMachine(spec);
    const snap = sm.step({ type: "mouse_down", button: "left", dtMs: 16 });
    if (snap.state === "right_paw") {
      failures.push("Negative SM self-check failed: left click matched right_paw");
    } else {
      checksPassed++;
    }

    // R9: force_state(durationMs: null) uses defaultDurationMs; durationMs: -1 pins indefinitely
    sm.reset();
    sm.step({ type: "force_state", state: "left_paw", durationMs: null, dtMs: 16 });
    const afterDefault = sm.step({ type: "tick", dtMs: 350 });
    if (afterDefault.state !== "idle") {
      failures.push(`R9 check failed: force_state(left_paw, durationMs: null) should expire at 350ms, got ${afterDefault.state}`);
    } else {
      checksPassed++;
    }

    sm.reset();
    sm.step({ type: "force_state", state: "left_paw", durationMs: -1, dtMs: 16 });
    const afterPin = sm.step({ type: "tick", dtMs: 5000 });
    if (afterPin.state !== "left_paw") {
      failures.push(`R9 check failed: force_state(left_paw, durationMs: -1) should remain pinned, got ${afterPin.state}`);
    } else {
      checksPassed++;
    }
  }

  // Report
  if (failures.length > 0) {
    console.error(`\n[MyCursorPet core-spec] VALIDATION FAILED (${failures.length} error(s)):`);
    for (const f of failures) console.error(`  ✗ ${f}`);
    process.exit(1);
  }

  console.log(`[MyCursorPet core-spec] VALIDATION PASSED (100%)`);
  console.log(`  • Schemas validated:        ${Object.keys(schemas).length} (manifest, atlas, rig — Draft 2020-12)`);
  console.log(`  • Canonical states/anims:   ${CANONICAL_STATES.length} (100% covered in schemas, spec & tests)`);
  console.log(`  • Directions / 5-views:     ${CANONICAL_DIRECTIONS.length} directions / ${CANONICAL_VIEWS_5.length} canonical views`);
  console.log(`  • Canonical bones / exprs:  ${Object.keys(CANONICAL_BONE_PARENTS).length} bones / ${CANONICAL_EXPRESSIONS.length} expressions`);
  console.log(`  • Golden Test Vectors:      ${testSuite.vectors.length} vectors (${totalAssertions} assertions passed)`);
  console.log(`  • Negative defect traps:    ${negativeCases.length + 1} caught intentionally`);
  console.log(`  • Total checks passed:      ${checksPassed}`);
  process.exit(0);
}

main();
