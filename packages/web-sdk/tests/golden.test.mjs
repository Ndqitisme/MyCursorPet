#!/usr/bin/env node
/**
 * @mycursorpet/web Comprehensive Test Suite
 *
 * Covers:
 * 1. 39/39 Golden Test Vectors (372 assertions) from packages/core-spec/state-machine.tests.json
 *    plus deliberate negative assertion trap.
 * 2. Locked Public API exports & IIFE bundle gzip size (< 30 KB).
 * 3. Direction 8-way solver & 5-view horizontal mirror map (SE/E/NE -> flipX: true).
 * 4. FollowerPhysics spring tracking, velocity, companion offset vs replace mode, viewport clamping.
 * 5. Rig25DRenderer 20-bone FK hierarchy, spring physics, all 17 states, and Show Bones canvas drawing.
 * 6. AtlasRenderer frame lookup, flipX mirroring, baselineY anchor alignment, speech bubble & effects.
 * 7. Pure-JS ZIP (.petpack) loader: STORE + DEFLATE, nested root folder, Zip-Slip rejection, corrupt ZIP rejection.
 * 8. Shadow DOM isolation guard, Replace Mode cursor restore on Ctrl+Alt+Shift+P & destroy,
 *    prefers-reduced-motion freeze, and IIFE duplicate-load guard (window.__MYCURSORPET_LOADED__).
 * 9. SoundEngine volume clamp, mute, and headless safety.
 */

import fs from "node:fs";
import path from "node:path";
import vm from "node:vm";
import zlib from "node:zlib";
import { fileURLToPath } from "node:url";

import * as SDK from "../dist/index.js";

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);
const pkgRoot = path.resolve(__dirname, "..");
const coreTestsPath = path.resolve(pkgRoot, "..", "core-spec", "state-machine.tests.json");
const iifePath = path.join(pkgRoot, "dist", "mycursorpet.iife.js");

let passed = 0;
const failures = [];

function check(name, cond, detail = "") {
  if (cond) {
    passed++;
  } else {
    failures.push(`${name}${detail ? `: ${detail}` : ""}`);
  }
}

function assertEq(name, actual, expected) {
  const ok =
    typeof actual === "number" && typeof expected === "number"
      ? Math.abs(actual - expected) < 1e-6
      : actual === expected;
  check(name, ok, `expected ${JSON.stringify(expected)}, got ${JSON.stringify(actual)}`);
}

// ---------------------------------------------------------------------------
// Helper: Build valid ZIP archive in memory (supports method 0 STORE & 8 DEFLATE)
// ---------------------------------------------------------------------------

function crc32(buf) {
  let c = 0xffffffff;
  for (let i = 0; i < buf.length; i++) {
    c ^= buf[i];
    for (let k = 0; k < 8; k++) {
      c = (c >>> 1) ^ (0xedb88320 & -(c & 1));
    }
  }
  return (c ^ 0xffffffff) >>> 0;
}

function buildTestZip(entries) {
  const localParts = [];
  const cdParts = [];
  let offset = 0;

  for (const { name, data, deflate = false } of entries) {
    const nameBuf = Buffer.from(name, "utf8");
    const rawBuf = Buffer.isBuffer(data) ? data : Buffer.from(data, "utf8");
    const method = deflate ? 8 : 0;
    const compBuf = deflate ? zlib.deflateRawSync(rawBuf) : rawBuf;
    const crc = crc32(rawBuf);

    const lfh = Buffer.alloc(30);
    lfh.writeUInt32LE(0x04034b50, 0);
    lfh.writeUInt16LE(20, 4);
    lfh.writeUInt16LE(0, 6);
    lfh.writeUInt16LE(method, 8);
    lfh.writeUInt16LE(0, 10);
    lfh.writeUInt16LE(0, 12);
    lfh.writeUInt32LE(crc, 14);
    lfh.writeUInt32LE(compBuf.length, 18);
    lfh.writeUInt32LE(rawBuf.length, 22);
    lfh.writeUInt16LE(nameBuf.length, 26);
    lfh.writeUInt16LE(0, 28);

    localParts.push(lfh, nameBuf, compBuf);

    const cd = Buffer.alloc(46);
    cd.writeUInt32LE(0x02014b50, 0);
    cd.writeUInt16LE(20, 4);
    cd.writeUInt16LE(20, 6);
    cd.writeUInt16LE(0, 8);
    cd.writeUInt16LE(method, 10);
    cd.writeUInt16LE(0, 12);
    cd.writeUInt16LE(0, 14);
    cd.writeUInt32LE(crc, 16);
    cd.writeUInt32LE(compBuf.length, 20);
    cd.writeUInt32LE(rawBuf.length, 24);
    cd.writeUInt16LE(nameBuf.length, 28);
    cd.writeUInt16LE(0, 30);
    cd.writeUInt16LE(0, 32);
    cd.writeUInt16LE(0, 34);
    cd.writeUInt16LE(0, 36);
    cd.writeUInt32LE(0, 38);
    cd.writeUInt32LE(offset, 42);

    cdParts.push(cd, nameBuf);
    offset += lfh.length + nameBuf.length + compBuf.length;
  }

  const cdBuf = Buffer.concat(cdParts);
  const eocd = Buffer.alloc(22);
  eocd.writeUInt32LE(0x06054b50, 0);
  eocd.writeUInt16LE(0, 4);
  eocd.writeUInt16LE(0, 6);
  eocd.writeUInt16LE(entries.length, 8);
  eocd.writeUInt16LE(entries.length, 10);
  eocd.writeUInt32LE(cdBuf.length, 12);
  eocd.writeUInt32LE(offset, 16);
  eocd.writeUInt16LE(0, 20);

  return Buffer.concat([...localParts, cdBuf, eocd]);
}

// ---------------------------------------------------------------------------
// Mock 2D Canvas Context to verify draw calls & Show Bones rendering
// ---------------------------------------------------------------------------

function createMockCanvasContext() {
  const calls = [];
  const noop = (name) => (...args) => calls.push({ name, args });
  return {
    calls,
    globalAlpha: 1,
    fillStyle: "",
    strokeStyle: "",
    lineWidth: 1,
    lineCap: "butt",
    lineJoin: "miter",
    font: "",
    textAlign: "start",
    textBaseline: "alphabetic",
    save: noop("save"),
    restore: noop("restore"),
    translate: noop("translate"),
    rotate: noop("rotate"),
    scale: noop("scale"),
    setTransform: noop("setTransform"),
    clearRect: noop("clearRect"),
    beginPath: noop("beginPath"),
    closePath: noop("closePath"),
    moveTo: noop("moveTo"),
    lineTo: noop("lineTo"),
    arc: noop("arc"),
    ellipse: noop("ellipse"),
    quadraticCurveTo: noop("quadraticCurveTo"),
    bezierCurveTo: noop("bezierCurveTo"),
    roundRect: noop("roundRect"),
    rect: noop("rect"),
    fill: noop("fill"),
    stroke: noop("stroke"),
    fillRect: noop("fillRect"),
    strokeRect: noop("strokeRect"),
    fillText: noop("fillText"),
    strokeText: noop("strokeText"),
    setLineDash: noop("setLineDash"),
    drawImage: noop("drawImage"),
    measureText: (txt) => ({ width: String(txt).length * 7 }),
  };
}

// ---------------------------------------------------------------------------
// 1. 39/39 Golden Test Vectors (372 assertions)
// ---------------------------------------------------------------------------

const goldenSuite = JSON.parse(fs.readFileSync(coreTestsPath, "utf8"));
let goldenAssertions = 0;
let goldenVectorsPassed = 0;
const coveredStates = new Set();
const coveredDirections = new Set();

for (const vec of goldenSuite.vectors) {
  const sm = new SDK.CursorStateMachine();
  let vecOk = true;
  vec.steps.forEach((step, idx) => {
    const snap = sm.step(step.event);
    coveredStates.add(snap.state);
    coveredDirections.add(snap.direction);
    if (step.expect) {
      for (const [field, expectedVal] of Object.entries(step.expect)) {
        goldenAssertions++;
        const actualVal = snap[field];
        const ok =
          typeof expectedVal === "number" && typeof actualVal === "number"
            ? Math.abs(actualVal - expectedVal) < 1e-6
            : actualVal === expectedVal;
        if (!ok) {
          vecOk = false;
          failures.push(
            `Golden ${vec.id} step[${idx}] (${step.event.type}).${field}: expected ${JSON.stringify(expectedVal)}, got ${JSON.stringify(actualVal)}`
          );
        }
      }
    }
  });
  if (vecOk) {
    goldenVectorsPassed++;
    passed++;
  }
}

assertEq("Golden vectors count", goldenSuite.vectors.length, 40);
assertEq("Golden vectors passed", goldenVectorsPassed, 40);
assertEq("Golden assertions count", goldenAssertions, 379);
assertEq("Golden state coverage", coveredStates.size, 17);
assertEq("Golden direction coverage", coveredDirections.size, 8);

// Phase 2A regression: CursorStateMachine.forgetShake() & cancelWake() preserving loadingActive
{
  const sm = new SDK.CursorStateMachine();
  sm.step({ type: "pointer_move", x: 0, y: 0, dtMs: 0 });
  sm.step({ type: "pointer_move", x: 80, y: 0, dtMs: 50 });
  sm.step({ type: "pointer_move", x: 0, y: 0, dtMs: 50 });
  sm.step({ type: "pointer_move", x: 80, y: 0, dtMs: 50 });
  sm.forgetShake();
  const afterForget = sm.step({ type: "pointer_move", x: 0, y: 0, dtMs: 50 });
  check("forgetShake() prevents accumulated shake reversals from triggering purr_turn", afterForget.state !== "purr_turn" && afterForget.state !== "spin_fall");

  sm.reset();
  sm.step({ type: "tick", dtMs: 14500 });
  assertEq("cancelWake setup reaches sleep", sm.getSnapshot().state, "sleep");
  sm.step({ type: "loading_start", durationMs: 2000, dtMs: 0 });
  sm.step({ type: "force_state", state: "wake_up", dtMs: 0 });
  // Re-arm loading_start while in wake_up (priority 85 > loading 60 -> background loadingActive=true)
  sm.step({ type: "loading_start", durationMs: 2000, dtMs: 0 });
  assertEq("loadingActive stays true during wake_up", sm.getSnapshot().loadingActive, true);
  const cancelled = sm.cancelWake();
  assertEq("cancelWake() preserves loadingActive", cancelled.loadingActive, true);
  assertEq("cancelWake() returns to loading when loadingActive is true", cancelled.state, "loading");
}

// Negative trap: ensure deliberate mismatch fails check
{
  const sm = new SDK.CursorStateMachine();
  const snap = sm.step({ type: "mouse_down", button: "left", dtMs: 16 });
  check("Negative golden trap catches wrong state", snap.state !== "right_paw");
}

// R9 Parity: force_state(durationMs: null) uses defaultDurationMs; durationMs < 0 pins indefinitely
{
  const sm = new SDK.CursorStateMachine();
  sm.step({ type: "force_state", state: "left_paw", durationMs: null, dtMs: 16 });
  assertEq("R9 force_state(durationMs:null) stays active at 349ms", sm.step({ type: "tick", dtMs: 349 }).state, "left_paw");
  assertEq("R9 force_state(durationMs:null) expires at 350ms", sm.step({ type: "tick", dtMs: 1 }).state, "idle");

  sm.step({ type: "force_state", state: "left_paw", durationMs: -1, dtMs: 16 });
  assertEq("R9 force_state(durationMs:-1) pinned indefinitely after 5000ms", sm.step({ type: "tick", dtMs: 5000 }).state, "left_paw");
}

// ---------------------------------------------------------------------------
// 2. Locked Public API Contract & Bundle Size Gate (< 30 KB gzipped)
// ---------------------------------------------------------------------------

const requiredExports = [
  "createCursorPet",
  "CursorPetElement",
  "CursorStateMachine",
  "FollowerPhysics",
  "Rig25DRenderer",
  "AtlasRenderer",
  "SoundEngine",
  "loadSkinFromUrl",
  "loadSkinFromZip",
  "SKIN_STATES",
  "DIRECTIONS",
  "BONE_NAMES",
];
for (const key of requiredExports) {
  check(`Public export "${key}" exists`, key in SDK && SDK[key] !== undefined);
}
assertEq("SKIN_STATES length", SDK.SKIN_STATES.length, 17);
assertEq("DIRECTIONS length", SDK.DIRECTIONS.length, 8);
assertEq("BONE_NAMES length", SDK.BONE_NAMES.length, 20);

check("React adapter dist exists", fs.existsSync(path.join(pkgRoot, "dist", "adapters", "react.js")));
check("Vue adapter dist exists", fs.existsSync(path.join(pkgRoot, "dist", "adapters", "vue.js")));
check("IIFE bundle exists", fs.existsSync(iifePath));

const iifeRaw = fs.readFileSync(iifePath);
const iifeGzip = zlib.gzipSync(iifeRaw, { level: 9 });
check(
  "IIFE gzipped size < 30 KB",
  iifeGzip.byteLength < 30 * 1024,
  `actual ${iifeGzip.byteLength} B (${(iifeGzip.byteLength / 1024).toFixed(2)} KB)`
);

// ---------------------------------------------------------------------------
// 3. Direction Mirroring & 5-View Canonical Map
// ---------------------------------------------------------------------------

const mirrorCases = [
  { dx: 10, dy: 0, dir: "E", view: "W", flipX: true },
  { dx: 10, dy: 10, dir: "SE", view: "SW", flipX: true },
  { dx: 0, dy: 10, dir: "S", view: "S", flipX: false },
  { dx: -10, dy: 10, dir: "SW", view: "SW", flipX: false },
  { dx: -10, dy: 0, dir: "W", view: "W", flipX: false },
  { dx: -10, dy: -10, dir: "NW", view: "NW", flipX: false },
  { dx: 0, dy: -10, dir: "N", view: "N", flipX: false },
  { dx: 10, dy: -10, dir: "NE", view: "NW", flipX: true },
];
for (const c of mirrorCases) {
  const dir = SDK.CursorStateMachine.resolveDirection(c.dx, c.dy);
  assertEq(`resolveDirection(${c.dx},${c.dy})`, dir, c.dir);
  const cm = SDK.CursorStateMachine.getCanonicalView(dir);
  assertEq(`canonicalView(${c.dir})`, cm.view, c.view);
  assertEq(`flipX(${c.dir})`, cm.flipX, c.flipX);
}

// ---------------------------------------------------------------------------
// 4. FollowerPhysics Tests
// ---------------------------------------------------------------------------

{
  const phys = new SDK.FollowerPhysics({
    mode: "companion",
    companionOffsetPx: { x: 28, y: 24 },
  });
  phys.snapTo(100, 100);
  let st = phys.getState();
  assertEq("Companion initial X", st.x, 128);
  assertEq("Companion initial Y", st.y, 124);

  phys.setTarget(400, 100);
  for (let i = 0; i < 90; i++) {
    st = phys.step(16.6667, { width: 1280, height: 720 });
  }
  check("Companion converges near target X (428)", Math.abs(st.x - 428) < 2, `got ${st.x}`);
  assertEq("Follower facing E while moving right", st.direction, "E");
  assertEq("Follower flipX true when facing E", st.flipX, true);

  // Replace mode snaps closely to exact pointer tip
  phys.setMode("replace");
  phys.setTarget(250, 310);
  for (let i = 0; i < 30; i++) {
    st = phys.step(16.6667, { width: 1280, height: 720 });
  }
  check("Replace mode tracks pointer X (250)", Math.abs(st.x - 250) < 1, `got ${st.x}`);
  check("Replace mode tracks pointer Y (310)", Math.abs(st.y - 310) < 1, `got ${st.y}`);

  // Viewport clamping & huge dt numerical safety
  phys.setTarget(5000, -500);
  st = phys.step(5000, { width: 800, height: 600, marginPx: 20 });
  check("Clamped X inside viewport", st.x <= 780 && st.x >= 20 && Number.isFinite(st.x));
  check("Clamped Y inside viewport", st.y <= 580 && st.y >= 20 && Number.isFinite(st.y));

  // Phase 2A regression (#3): Companion spring stability at dtMs=50 and dtMs=40 (no Euler explosion)
  for (const dtMs of [50, 40]) {
    const p = new SDK.FollowerPhysics(); // default stiffness=420, damping=40, offset=(30, 4)
    p.snapTo(100, 100);
    p.setTarget(200, 100);
    let maxOvershoot = 0;
    for (let i = 0; i < 40; i++) {
      st = p.step(dtMs);
      maxOvershoot = Math.max(maxOvershoot, Math.abs(st.x - 230));
    }
    check(`FollowerPhysics converges cleanly at dtMs=${dtMs} (no explosion)`, Math.abs(st.x - 230) < 0.5 && Math.abs(st.vx) < 2, `x=${st.x.toFixed(2)}, vx=${st.vx.toFixed(2)}`);
    check(`FollowerPhysics stays bounded at dtMs=${dtMs}`, maxOvershoot <= 105, `maxOvershoot=${maxOvershoot.toFixed(2)}`);
  }

  // Phase 2A regression (#5): ActDirector Replace Mode guard & .pet expiry on skin swap
  {
    const dir = new SDK.ActDirector(() => 0.1);
    const durs = { pet: 1800, pounce: 620, startle: 580 };
    const baseIn = {
      dtMs: 16, state: "idle", stateElapsedMs: 0, companion: false, size: 64,
      pointerX: 28, pointerY: 24, petX: 28, petY: 24, petVx: 0, petVy: 0, targetX: 28, targetY: 24,
    };
    dir.play("startle");
    const r1 = dir.update(baseIn, durs);
    assertEq("ActDirector play('startle') ignored in Replace Mode (act=null)", r1.act, null);
    assertEq("ActDirector play('startle') never holds cursor in Replace Mode", r1.hold, false);

    dir.play("pounce");
    const r2 = dir.update({ ...baseIn, state: "run", targetX: 220 }, durs);
    assertEq("ActDirector play('pounce') ignored in Replace Mode (act=null)", r2.act, null);
    assertEq("ActDirector play('pounce') never detaches cursor in Replace Mode", r2.leap, null);

    // Skin swap: active .pet must terminate immediately when new skin has no 'pet' clip
    dir.play("pet");
    const p1 = dir.update({ ...baseIn, companion: true }, durs);
    assertEq("ActDirector play('pet') activates in Companion Mode", p1.act, "pet");
    const p2 = dir.update({ ...baseIn, companion: true }, {});
    assertEq("ActDirector clears active .pet immediately when new skin lacks pet clip", p2.act, null);
  }
}

// ---------------------------------------------------------------------------
// 5. Rig25DRenderer Tests (20 bones, springs, Show Bones)
// ---------------------------------------------------------------------------

{
  const skin = SDK.createFallbackSkin("snowball");
  const rigRenderer = new SDK.Rig25DRenderer(skin);

  rigRenderer.updateSprings(16, 900, -200);
  rigRenderer.updateSprings(16, 900, -200);

  const ctx = createMockCanvasContext();
  const pose = rigRenderer.render(ctx, {
    x: 200,
    y: 220,
    size: 128,
    state: "walk",
    direction: "SE",
    progress: 0.45,
    showBones: true,
    showBaseline: true,
  });

  assertEq("Rig pose computes all 20 canonical bones", pose.bones.length, 20);
  assertEq("Rig pose SE mirrors SW with flipX=true", pose.view, "SW");
  assertEq("Rig pose SE flipX=true", pose.flipX, true);
  check(
    "All 20 bone coordinates are finite",
    pose.bones.every((b) => Number.isFinite(b.x) && Number.isFinite(b.y) && Number.isFinite(b.endX) && Number.isFinite(b.endY))
  );

  // Verify Show Bones draws 20 joint circles (2 arcs per joint in drawBones)
  const boneOnlyCtx = createMockCanvasContext();
  rigRenderer.render(boneOnlyCtx, {
    x: 100,
    y: 100,
    size: 128,
    state: "idle",
    direction: "S",
    progress: 0.2,
    showBones: true,
    bonesOnly: true,
  });
  const arcCount = boneOnlyCtx.calls.filter((c) => c.name === "arc").length;
  assertEq("Show Bones draws 2 arcs per 20 joints = 40 arcs", arcCount, 40);

  // Render all 17 states x 2 directions without error
  let allRendered = true;
  for (const state of SDK.SKIN_STATES) {
    for (const dir of ["S", "E"]) {
      const c = createMockCanvasContext();
      rigRenderer.render(c, { x: 100, y: 100, size: 64, state, direction: dir, timeMs: 250 });
      if (c.calls.length === 0) allRendered = false;
    }
  }
  check("Rig25DRenderer renders all 17 canonical states cleanly", allRendered);

  // Verify real Snowball rig.json bind-pose joint coordinates (prevents -450 deg cumulative rotation bug!)
  const realSnowballRigPath = path.resolve(pkgRoot, "..", "..", "skins", "snowball", "rig", "rig.json");
  if (fs.existsSync(realSnowballRigPath)) {
    const realRig = JSON.parse(fs.readFileSync(realSnowballRigPath, "utf8"));
    const realSkin = SDK.createFallbackSkin("snowball");
    realSkin.rig = realRig;
    const realRenderer = new SDK.Rig25DRenderer(realSkin);
    const bindPose = realRenderer.computePose("idle", 0, "S");
    assertEq("Real Snowball bind pelvis.x", bindPose.boneMap.pelvis.x, 128);
    assertEq("Real Snowball bind pelvis.y", bindPose.boneMap.pelvis.y, 198);
    assertEq("Real Snowball bind head.x", bindPose.boneMap.head.x, 128);
    assertEq("Real Snowball bind head.y", bindPose.boneMap.head.y, 130);
    assertEq("Real Snowball bind head.animRotDeg", bindPose.boneMap.head.animRotDeg, 0);
    assertEq("Real Snowball bind ear_l_base.x", bindPose.boneMap.ear_l_base.x, 112);
    assertEq("Real Snowball bind ear_l_base.y", bindPose.boneMap.ear_l_base.y, 98);
    assertEq("Real Snowball bind arm_l_shoulder.x", bindPose.boneMap.arm_l_shoulder.x, 106);
    assertEq("Real Snowball bind arm_l_shoulder.y", bindPose.boneMap.arm_l_shoulder.y, 164);
  }
}

// ---------------------------------------------------------------------------
// 6. AtlasRenderer Tests (baselineY lock, flipX mirror, speech & effects)
// ---------------------------------------------------------------------------

{
  const skin = SDK.createFallbackSkin("snowball");
  skin.atlasImage = { width: 512, height: 512 };
  skin.atlas = {
    schemaVersion: "1.0.0",
    skinId: "snowball",
    imageWebp: "atlas.webp",
    imagePng: "atlas.png",
    atlasWidth: 512,
    atlasHeight: 512,
    frameWidth: 256,
    frameHeight: 256,
    baselineY: 224,
    frames: {
      walk: {
        SW: [
          { index: 0, x: 0, y: 0, w: 256, h: 256, anchorX: 128, anchorY: 224 },
          { index: 1, x: 256, y: 0, w: 256, h: 256, anchorX: 128, anchorY: 224 },
        ],
      },
    },
  };

  const ar = new SDK.AtlasRenderer(skin);
  const resolved = ar.resolveFrame("walk", "SE", 1);
  check("Atlas resolves SE via mirrored SW", resolved !== null);
  assertEq("Atlas SE flipX=true", resolved.flipX, true);
  assertEq("Atlas SE view=SW", resolved.view, "SW");
  assertEq("Atlas frame index 1", resolved.frame.index, 1);

  const ctx = createMockCanvasContext();
  const drew = ar.render(ctx, {
    x: 300,
    y: 400,
    size: 64,
    state: "walk",
    direction: "SE",
    frameIndex: 1,
  });
  check("AtlasRenderer.render returns true", drew === true);
  const scaleFlip = ctx.calls.find((c) => c.name === "scale" && c.args[0] === -1 && c.args[1] === 1);
  check("AtlasRenderer applies flipX scale(-1, 1) for SE", Boolean(scaleFlip));
  const drawCall = ctx.calls.find((c) => c.name === "drawImage");
  // anchorX=128 * (64/256) = 32 -> dx=-32; anchorY=224 * (64/256) = 56 -> dy=-56
  assertEq("Atlas drawImage anchored X (-32)", drawCall.args[5], -32);
  assertEq("Atlas drawImage anchored Y (-56)", drawCall.args[6], -56);

  ar.renderShadow(ctx, 300, 400, 64);
  ar.renderSpeechBubble(ctx, 300, 340, "XÙ BÔNG ĐÂY!");
  for (const eff of SDK.EFFECTS) {
    ar.renderEffects(ctx, eff, 300, 400, 64, 500, 180);
  }
  ar.renderProp(ctx, null, 200, 200, 36, 0.2, "carrot");
  check("AtlasRenderer effects, speech bubble & prop draw cleanly", ctx.calls.length > 25);

  // U4: Verify baselineY (setLineDash) is drawn AFTER roll rotation is restored (unrotated!)
  const checkUnrotatedBaseline = (label, calls) => {
    let rotDepth = [];
    let currentRot = 0;
    let baselineRot = null;
    for (const c of calls) {
      if (c.name === "save") rotDepth.push(currentRot);
      else if (c.name === "restore") currentRot = rotDepth.pop() ?? 0;
      else if (c.name === "rotate") currentRot += c.args[0] ?? 0;
      else if (c.name === "setLineDash") baselineRot = currentRot;
    }
    assertEq(`${label} draws baselineY at 0 rad (unrotated during roll)`, baselineRot, 0);
  };

  skin.atlas.frames.roll = {
    S: [{ index: 0, x: 0, y: 0, w: 256, h: 256, anchorX: 128, anchorY: 224 }],
  };
  const rollAtlasCtx = createMockCanvasContext();
  ar.render(rollAtlasCtx, {
    x: 200,
    y: 220,
    size: 128,
    state: "roll",
    direction: "S",
    frameIndex: 0,
    rollAngleDeg: 135,
    showBaseline: true,
  });
  checkUnrotatedBaseline("U4 AtlasRenderer", rollAtlasCtx.calls);

  const rollRigCtx = createMockCanvasContext();
  new SDK.Rig25DRenderer(skin).render(rollRigCtx, {
    x: 200,
    y: 220,
    size: 128,
    state: "roll",
    direction: "S",
    progress: 0.5,
    rollAngleDeg: 135,
    showBaseline: true,
    showBones: true,
  });
  checkUnrotatedBaseline("U4 Rig25DRenderer", rollRigCtx.calls);

  // Phase 2A regression (#4): AtlasRenderer uses acts.frameWidth (192 != atlas 256) and works on rig-only skins (atlas === null)
  {
    const actsObj = {
      image: { width: 384, height: 192 },
      frameWidth: 192,
      frameHeight: 192,
      frames: {
        pet: {
          S: [{ index: 0, x: 0, y: 0, w: 192, h: 192, anchorX: 96, anchorY: 168 }],
        },
      },
    };
    const actSkin = SDK.createFallbackSkin("snowball");
    actSkin.manifest.acts = {
      atlasPath: "atlas/acts.json",
      clips: { pet: { fps: 12, loop: true, frameCount: 1, directional: false } },
    };
    actSkin.atlas = skin.atlas; // main atlas frameWidth = 256
    actSkin.atlasImage = skin.atlasImage;
    actSkin.acts = actsObj;

    const arAct = new SDK.AtlasRenderer(actSkin);
    const actCtx = createMockCanvasContext();
    const okAct = arAct.render(actCtx, { x: 100, y: 100, size: 64, state: "idle", act: "pet", direction: "S", frameIndex: 0 });
    check("AtlasRenderer renders act using acts.frameWidth", okAct === true);
    const dc = actCtx.calls.find((c) => c.name === "drawImage");
    // 192 * (64 / 192) = 64 (NOT 48 from atlas.frameWidth=256!)
    assertEq("AtlasRenderer act drawW uses acts.frameWidth (64, not 48)", dc.args[7], 64);
    assertEq("AtlasRenderer act drawH uses acts.frameWidth (64, not 48)", dc.args[8], 64);

    // Rig-only skin (atlas === null, atlasImage === null) with acts
    const rigOnlySkin = SDK.createFallbackSkin("snowball");
    rigOnlySkin.manifest.acts = actSkin.manifest.acts;
    rigOnlySkin.atlas = null;
    rigOnlySkin.atlasImage = null;
    rigOnlySkin.acts = actsObj;
    const rigOnlyCtx = createMockCanvasContext();
    const okRigOnly = new SDK.AtlasRenderer(rigOnlySkin).render(rigOnlyCtx, { x: 100, y: 100, size: 64, state: "idle", act: "pet", direction: "S", frameIndex: 0 });
    check("AtlasRenderer renders acts on rig-only skin (atlas === null)", okRigOnly === true);

    // Phase 2A (#26) regression: non-directional animMap.S MUST NEVER flipX when facing E/SE/NE
    skin.atlas.frames.left_paw = {
      S: [{ index: 0, x: 0, y: 0, w: 256, h: 256, anchorX: 128, anchorY: 224 }],
    };
    for (const dir of ["E", "SE", "NE"]) {
      const lp = ar.resolveFrame("left_paw", dir, 0);
      check(`AtlasRenderer non-directional animMap.S (${dir}) keeps flipX=false`, lp !== null && lp.flipX === false, `flipX=${lp?.flipX}`);
    }

    // Phase 2A (#26) regression: 3D roll (>=12 frames) scrubs frame from rollAngleDeg with zero 2D ctx.rotate
    skin.atlas.frames.roll = {
      S: Array.from({ length: 16 }, (_, idx) => ({ index: idx, x: idx * 32, y: 0, w: 32, h: 32, anchorX: 16, anchorY: 28 })),
    };
    const roll3DCtx = createMockCanvasContext();
    ar.render(roll3DCtx, { x: 200, y: 220, size: 64, state: "roll", direction: "S", rollAngleDeg: 90 });
    const roll3DDraw = roll3DCtx.calls.find((c) => c.name === "drawImage");
    const roll3DRotates = roll3DCtx.calls.filter((c) => c.name === "rotate");
    assertEq("3D roll (>=12f) scrubs frame 4 at rollAngleDeg=90 (sx=4*32=128)", roll3DDraw?.args[1], 128);
    assertEq("3D roll (>=12f) skips 2D canvas rotate (zero double-rotation)", roll3DRotates.length, 0);

    // Phase 2A (#26) regression: impact_* waits for contact timing (>=110ms) and draws paired L/R bursts on impact_both
    const earlyImpactCtx = createMockCanvasContext();
    ar.renderEffects(earlyImpactCtx, "impact_both", 200, 200, 64, 100, 60);
    assertEq("impact_both silent during anticipation wind-up (<110ms)", earlyImpactCtx.calls.filter((c) => c.name === "stroke").length, 0);
    const contactImpactCtx = createMockCanvasContext();
    ar.renderEffects(contactImpactCtx, "impact_both", 200, 200, 64, 200, 180);
    // 1 ground contact ring + 2 paired bursts * 5 rays = 11 strokes
    assertEq("impact_both draws ground ring + paired L/R bursts at contact (11 strokes)", contactImpactCtx.calls.filter((c) => c.name === "stroke").length, 11);

    // Track D regression: phase stride scrubbing, zero-RAM 70-110ms crossfade, and exact-pointer atTarget impacts
    skin.atlas.frames.walk = {
      SW: Array.from({ length: 8 }, (_, idx) => ({ index: idx, x: idx * 32, y: 0, w: 32, h: 32, anchorX: 16, anchorY: 28 })),
    };
    skin.atlas.frames.run = {
      SW: Array.from({ length: 6 }, (_, idx) => ({ index: idx, x: idx * 32, y: 32, w: 32, h: 32, anchorX: 16, anchorY: 28 })),
    };
    skin.atlas.frames.idle = {
      SW: [{ index: 0, x: 0, y: 64, w: 32, h: 32, anchorX: 16, anchorY: 28 }],
    };
    const phaseWalkCtx = createMockCanvasContext();
    ar.render(phaseWalkCtx, { x: 100, y: 100, size: 64, state: "walk", direction: "SW", phase: 0.5 });
    assertEq("Track D walk phase=0.5 resolves frame 4 (sx=128)", phaseWalkCtx.calls.find((c) => c.name === "drawImage")?.args[1], 128);
    const phaseRunCtx = createMockCanvasContext();
    ar.render(phaseRunCtx, { x: 100, y: 100, size: 64, state: "run", direction: "SW", phase: 0.5 });
    assertEq("Track D run phase=0.5 resolves frame 3 (sx=96, sy=32)", phaseRunCtx.calls.find((c) => c.name === "drawImage")?.args[1], 96);

    const xfAr = new SDK.AtlasRenderer(skin);
    const xf1 = createMockCanvasContext();
    xfAr.render(xf1, { x: 100, y: 100, size: 64, state: "idle", direction: "SW", nowMs: 1000 });
    assertEq("Track D crossfade baseline single drawImage", xf1.calls.filter((c) => c.name === "drawImage").length, 1);
    const xf2 = createMockCanvasContext();
    xfAr.render(xf2, { x: 100, y: 100, size: 64, state: "walk", direction: "SW", phase: 0.25, nowMs: 1016 });
    assertEq("Track D crossfade blends prev+cur on clip switch (2 drawImage calls)", xf2.calls.filter((c) => c.name === "drawImage").length, 2);
    const xf3 = createMockCanvasContext();
    xfAr.render(xf3, { x: 100, y: 100, size: 64, state: "walk", direction: "SW", phase: 0.35, nowMs: 1120 });
    assertEq("Track D crossfade settles to 1 drawImage after duration", xf3.calls.filter((c) => c.name === "drawImage").length, 1);
    const xfRoll = createMockCanvasContext();
    xfAr.render(xfRoll, { x: 100, y: 100, size: 64, state: "roll", direction: "S", rollAngleDeg: 30, nowMs: 1200 });
    const xfRollMid = createMockCanvasContext();
    xfAr.render(xfRollMid, { x: 100, y: 100, size: 64, state: "roll", direction: "S", rollAngleDeg: 60, nowMs: 1260 });
    assertEq("Track D roll crossfade stays active at 60ms (<95ms)", xfRollMid.calls.filter((c) => c.name === "drawImage").length, 2);
    const xfOff = createMockCanvasContext();
    xfAr.render(xfOff, { x: 100, y: 100, size: 64, state: "idle", direction: "SW" });
    assertEq("Track D crossfade disabled when nowMs omitted (reducedMotion)", xfOff.calls.filter((c) => c.name === "drawImage").length, 1);

    const tgtLeftCtx = createMockCanvasContext();
    ar.renderEffects(tgtLeftCtx, "impact_left", 350, 240, 64, 200, 140, false, true);
    const tgtRing = tgtLeftCtx.calls.find((c) => c.name === "ellipse");
    assertEq("Track D atTarget impact_left ring centered at exact pointerX (350)", tgtRing?.args[0], 350);
    assertEq("Track D atTarget impact_left ring centered at exact pointerY (240)", tgtRing?.args[1], 240);
  }
}

// ---------------------------------------------------------------------------
// 7. Pure-JS ZIP (.petpack) Loader Tests (STORE + DEFLATE + Zip-Slip guard)
// ---------------------------------------------------------------------------

await (async () => {
  const refSkin = SDK.createFallbackSkin("snowball");
  const fakeWav = Buffer.from("RIFF\x24\x00\x00\x00WAVEfmt ", "binary");

  // Case A: Root-level .petpack with BOTH Stored (0) and Deflated (8) files
  const zipA = buildTestZip([
    { name: "manifest.json", data: JSON.stringify(refSkin.manifest), deflate: true },
    { name: "rig/rig.json", data: JSON.stringify(refSkin.rig), deflate: true },
    { name: "sounds/voice.wav", data: fakeWav, deflate: false },
  ]);

  const loadedA = await SDK.loadSkinFromZip(zipA);
  assertEq("ZIP root .petpack id", loadedA.id, "snowball");
  assertEq("ZIP root .petpack rig bones", loadedA.rig.bones.length, 20);
  check("ZIP root .petpack sound buffer preserved", loadedA.soundBuffers.voice.byteLength === fakeWav.length);
  loadedA.dispose?.();

  // Case B: Subdirectory-wrapped .petpack (mochi-cat/manifest.json)
  const catSkin = SDK.createFallbackSkin("mochi-cat");
  const zipB = buildTestZip([
    { name: "mochi-cat/manifest.json", data: JSON.stringify(catSkin.manifest), deflate: true },
    { name: "mochi-cat/rig/rig.json", data: JSON.stringify(catSkin.rig), deflate: false },
  ]);
  const loadedB = await SDK.loadSkinFromZip(zipB);
  assertEq("ZIP wrapped folder .petpack id", loadedB.id, "mochi-cat");
  loadedB.dispose?.();

  // Case C: Zip-Slip attack MUST throw!
  const evilZip = buildTestZip([
    { name: "../evil.txt", data: "pwned", deflate: false },
    { name: "manifest.json", data: JSON.stringify(refSkin.manifest), deflate: false },
  ]);
  let caughtZipSlip = false;
  try {
    await SDK.loadSkinFromZip(evilZip);
  } catch (err) {
    caughtZipSlip = /Unsafe relative path/i.test(String(err.message));
  }
  check("ZIP loader blocks Zip-Slip path traversal (../evil.txt)", caughtZipSlip);

  // Case D: Corrupted archive MUST throw cleanly
  let caughtCorrupt = false;
  try {
    await SDK.loadSkinFromZip(new Uint8Array([1, 2, 3, 4, 5]));
  } catch {
    caughtCorrupt = true;
  }
  check("ZIP loader rejects corrupted archive cleanly", caughtCorrupt);

  // Case E (B3): minimal_crash.petpack missing hotspotAnchor / outlineTheme / prop / animations MUST throw cleanly
  const minimalCrashZip = buildTestZip([
    {
      name: "manifest.json",
      data: JSON.stringify({
        id: "minimal-crash",
        name: { vi: "X", en: "X" },
        animations: {},
      }),
      deflate: false,
    },
  ]);
  let caughtMinimalCrash = false;
  let minimalErrMsg = "";
  try {
    await SDK.loadSkinFromZip(minimalCrashZip);
  } catch (err) {
    caughtMinimalCrash = true;
    minimalErrMsg = String(err.message);
  }
  check(
    "B3 ZIP loader rejects minimal manifest missing hotspotAnchor/outlineTheme/prop/animations",
    caughtMinimalCrash && minimalErrMsg.includes("hotspotAnchor") && minimalErrMsg.includes("outlineTheme"),
    minimalErrMsg
  );

  // Case F (V2B2): High-ratio DEFLATE ZIP-bomb (>32 MB single file) MUST be aborted & rejected cleanly!
  const bombData = Buffer.alloc(36 * 1024 * 1024, 0); // 36 MB zeros compresses to ~36 KB
  const bombZip = buildTestZip([
    { name: "manifest.json", data: JSON.stringify(refSkin.manifest), deflate: true },
    { name: "bomb.bin", data: bombData, deflate: true },
  ]);
  let caughtDataBomb = false;
  let dataBombMsg = "";
  try {
    await SDK.loadSkinFromZip(bombZip);
  } catch (err) {
    caughtDataBomb = true;
    dataBombMsg = String(err.message);
  }
  check("V2B2 ZIP loader blocks 36 MB DEFLATE bomb (>32 MB entry cap)", caughtDataBomb && /limit exceeded|ZIP-bomb/i.test(dataBombMsg), dataBombMsg);

  // Case G (V2B2): Oversized manifest.json (>2 MB) MUST be aborted & rejected cleanly!
  const bigManifestPad = " ".repeat(2.4 * 1024 * 1024);
  const manifestBombZip = buildTestZip([
    { name: "manifest.json", data: `{${bigManifestPad}"id":"x"}`, deflate: true },
  ]);
  let caughtManifestBomb = false;
  try {
    await SDK.loadSkinFromZip(manifestBombZip);
  } catch (err) {
    caughtManifestBomb = /limit exceeded|ZIP-bomb/i.test(String(err.message));
  }
  check("V2B2 ZIP loader blocks >2 MB DEFLATE manifest.json bomb", caughtManifestBomb);

  // Case H (V2B2): Archive with > 512 entries MUST be rejected immediately!
  const manyEntries = Array.from({ length: 513 }, (_, idx) => ({
    name: `f${idx}.txt`,
    data: "x",
    deflate: false,
  }));
  const over512Zip = buildTestZip(manyEntries);
  let caughtOver512 = false;
  try {
    await SDK.loadSkinFromZip(over512Zip);
  } catch (err) {
    caughtOver512 = /too many entries|maximum/i.test(String(err.message));
  }
  check("V2B2 ZIP loader blocks archives with > 512 entries", caughtOver512);

  // Case I (V3B1): Spoofed-header 150 MB DEFLATE manifest bomb (CD lies uncompressedSize=64!)
  // MUST be aborted via 2 KB streaming pull chunks in < 100 ms without allocating 150 MB!
  const spoofRaw = Buffer.concat([Buffer.from('{"id":"'), Buffer.alloc(150 * 1024 * 1024, 0x20), Buffer.from('"}')]);
  const spoofZip = buildTestZip([{ name: "manifest.json", data: spoofRaw, deflate: true }]);
  // Overwrite declared uncompressedSize in both LFH (offset 22) and CD to 64 bytes to simulate spoofed header!
  spoofZip.writeUInt32LE(64, 22);
  const cdOff = spoofZip.readUInt32LE(spoofZip.length - 6);
  spoofZip.writeUInt32LE(64, cdOff + 24);
  const t0 = performance.now();
  let caughtSpoofBomb = false;
  try {
    await SDK.loadSkinFromZip(spoofZip);
  } catch (err) {
    caughtSpoofBomb = /limit exceeded|ZIP-bomb/i.test(String(err.message));
  }
  const spoofMs = performance.now() - t0;
  check(
    "V3B1 blocks spoofed-header 150 MB DEFLATE bomb via 2 KB pull chunks cleanly",
    caughtSpoofBomb && spoofMs < 500,
    `caught=${caughtSpoofBomb}, ms=${spoofMs.toFixed(1)}`
  );

  // Phase 2A regression (#30): malformed optional acts.json does not break ZIP load, and dispose() closes ImageBitmaps
  {
    const actManifest = structuredClone(refSkin.manifest);
    actManifest.acts = {
      atlasPath: "atlas/acts.json",
      clips: { pet: { fps: 12, loop: true, frameCount: 1, directional: false } },
    };
    const badActsZip = buildTestZip([
      { name: "manifest.json", data: JSON.stringify(actManifest), deflate: true },
      { name: "rig/rig.json", data: JSON.stringify(refSkin.rig), deflate: false },
      { name: "atlas/acts.json", data: "{not-valid-json", deflate: false },
    ]);
    const loadedBadActs = await SDK.loadSkinFromZip(badActsZip);
    assertEq("ZIP loader survives malformed optional acts.json", loadedBadActs.id, "snowball");
    assertEq("ZIP loader leaves acts undefined when acts.json is malformed", loadedBadActs.acts, undefined);
    loadedBadActs.dispose?.();

    // Verify dispose() invokes close() on ImageBitmaps created during loadSkinFromZip
    const origCreateBitmap = globalThis.createImageBitmap;
    let closedBitmaps = 0;
    globalThis.createImageBitmap = async () => ({
      width: 16,
      height: 16,
      close() {
        closedBitmaps++;
      },
    });
    try {
      const tinyPng = Buffer.from("89504e470d0a1a0a", "hex");
      const bmpZip = buildTestZip([
        { name: "manifest.json", data: JSON.stringify(refSkin.manifest), deflate: false },
        { name: "rig/rig.json", data: JSON.stringify(refSkin.rig), deflate: false },
        { name: "props/carrot.png", data: tinyPng, deflate: false },
      ]);
      const loadedBmp = await SDK.loadSkinFromZip(bmpZip);
      check("ZIP loader decoded prop ImageBitmap", Boolean(loadedBmp.propImage));
      loadedBmp.dispose?.();
      check("ZIP dispose() calls ImageBitmap.close()", closedBitmaps >= 1, `closed=${closedBitmaps}`);
    } finally {
      if (origCreateBitmap === undefined) delete globalThis.createImageBitmap;
      else globalThis.createImageBitmap = origCreateBitmap;
    }
  }
})();

// ---------------------------------------------------------------------------
// 8. Shadow DOM Guard (B9), Replace Specificity (B10), Duplicate Guard,
//    Ctrl+Alt+Shift+P, Reduced Motion, Single 1x Clock (R3), & Skin Ownership (B1)
// ---------------------------------------------------------------------------

await (async () => {
  const listeners = new Map();
  const stylesById = new Map();
  let shadowModeUsed = null;
  let shadowCssText = "";
  let hostInlineStyle = new Map();
  let reducedMotionMatches = false;
  let reducedMotionCb = null;
  let mockNowMs = 100;
  let pendingRafCb = null;
  const htmlClasses = new Set();

  const makeEl = (tag) => {
    const el = {
      tagName: tag.toUpperCase(),
      id: "",
      textContent: "",
      children: [],
      parentNode: null,
      shadowRoot: null,
      attributes: new Map(),
      classList: {
        add: (c) => htmlClasses.add(c),
        remove: (c) => htmlClasses.delete(c),
        contains: (c) => htmlClasses.has(c),
      },
      style: {
        setProperty: (k, v, prio) => hostInlineStyle.set(k, `${v}${prio ? ` !${prio}` : ""}`),
      },
      setAttribute: (k, v) => el.attributes.set(k, v),
      removeAttribute: (k) => el.attributes.delete(k),
      getAttribute: (k) => el.attributes.get(k) ?? null,
      hasAttribute: (k) => el.attributes.has(k),
      appendChild(child) {
        child.parentNode = this;
        this.children.push(child);
        if (child.id) stylesById.set(child.id, child);
        if (child.tagName === "STYLE" && this === hostShadow) shadowCssText = child.textContent;
        return child;
      },
      removeChild(child) {
        const i = this.children.indexOf(child);
        if (i >= 0) this.children.splice(i, 1);
        if (child.id) stylesById.delete(child.id);
        child.parentNode = null;
      },
      get firstChild() {
        return this.children[0] ?? null;
      },
      getContext: () => createMockCanvasContext(),
      attachShadow({ mode }) {
        shadowModeUsed = mode;
        el.shadowRoot = hostShadow;
        return hostShadow;
      },
    };
    return el;
  };

  const hostShadow = makeEl("#shadow-root");
  const mockBody = makeEl("body");
  const mockHead = makeEl("head");

  const addL = (target, ev, fn) => {
    const key = `${target}:${ev}`;
    if (!listeners.has(key)) listeners.set(key, []);
    listeners.get(key).push(fn);
  };
  const remL = (target, ev, fn) => {
    const key = `${target}:${ev}`;
    const arr = listeners.get(key) ?? [];
    const idx = arr.indexOf(fn);
    if (idx >= 0) arr.splice(idx, 1);
  };

  const mockWindow = {
    innerWidth: 1280,
    innerHeight: 720,
    devicePixelRatio: 2,
    addEventListener: (ev, fn) => addL("win", ev, fn),
    removeEventListener: (ev, fn) => remL("win", ev, fn),
    matchMedia: (q) => ({
      get matches() {
        return q.includes("prefers-reduced-motion") ? reducedMotionMatches : false;
      },
      addEventListener: (_ev, cb) => {
        if (q.includes("prefers-reduced-motion")) reducedMotionCb = cb;
      },
      removeEventListener: () => {},
    }),
    requestAnimationFrame: (cb) => {
      pendingRafCb = cb;
      return 1;
    },
    cancelAnimationFrame: () => {
      pendingRafCb = null;
    },
    performance: { now: () => mockNowMs },
  };

  const mockDocument = {
    hidden: false,
    readyState: "complete",
    body: mockBody,
    head: mockHead,
    documentElement: mockBody,
    currentScript: {
      dataset: {
        skin: "snowball",
        mode: "replace",
        size: "64",
        sound: "false",
        lang: "vi",
      },
    },
    createElement: (tag) => makeEl(tag),
    getElementById: (id) => stylesById.get(id) ?? null,
    addEventListener: (ev, fn) => addL("doc", ev, fn),
    removeEventListener: (ev, fn) => remL("doc", ev, fn),
  };

  const sandbox = {
    window: mockWindow,
    document: mockDocument,
    performance: mockWindow.performance,
    requestAnimationFrame: mockWindow.requestAnimationFrame,
    cancelAnimationFrame: mockWindow.cancelAnimationFrame,
    HTMLElement: class {},
    CustomEvent: class {
      constructor(type, init) {
        this.type = type;
        this.detail = init?.detail;
      }
    },
    customElements: {
      _map: new Map(),
      get(n) { return this._map.get(n); },
      define(n, c) { this._map.set(n, c); },
    },
    console,
    Math,
    Number,
    Date,
    Set,
    Map,
    Array,
    Object,
    String,
    Boolean,
    Promise,
    Error,
    Uint8Array,
    DataView,
    ArrayBuffer,
    TextDecoder,
    URL,
    Blob,
    RegExp,
  };
  sandbox.globalThis = sandbox;
  mockWindow.window = mockWindow;
  mockWindow.document = mockDocument;

  const code = fs.readFileSync(iifePath, "utf8");
  vm.runInNewContext(code, sandbox);

  check("IIFE sets window.__MYCURSORPET_LOADED__ = true", mockWindow.__MYCURSORPET_LOADED__ === true);
  check("IIFE exposes window.MyCursorPet", Boolean(mockWindow.MyCursorPet && mockWindow.MyCursorPet.instance));
  assertEq("Shadow DOM mode is open", shadowModeUsed, "open");
  check("Shadow CSS enforces pointer-events: none !important", shadowCssText.includes("pointer-events: none !important"));
  check("Shadow CSS enforces z-index: 2147483647 !important", shadowCssText.includes("z-index: 2147483647 !important"));
  check("B9 Shadow CSS includes :host([hidden]) & :host([data-disabled=\"true\"])", shadowCssText.includes(":host([hidden])") && shadowCssText.includes(':host([data-disabled="true"])'));
  check("Inline host enforces pointer-events: none !important", hostInlineStyle.get("pointer-events") === "none !important");
  check("B10 Replace Mode injects cursor hide style & html class", stylesById.has("mycursorpet-replace-cursor-style") && htmlClasses.has("mycursorpet-replace-active"));
  check("B10 Replace Mode CSS includes high-specificity html.mycursorpet-replace-active button", stylesById.get("mycursorpet-replace-cursor-style").textContent.includes("html.mycursorpet-replace-active button"));

  // Run IIFE a second time — must NOT duplicate host or reset instance!
  const firstInstance = mockWindow.MyCursorPet.instance;
  vm.runInNewContext(code, sandbox);
  check("Duplicate IIFE script load blocked by __MYCURSORPET_LOADED__", mockWindow.MyCursorPet.instance === firstInstance);
  assertEq("Only 1 overlay host mounted in body", mockBody.children.length, 1);

  // R3 Test: Interleaved 60Hz pointermove + wheel + RAF for 900ms must advance stateElapsedMs at 1x real time (NOT 2x!)
  {
    firstInstance.triggerState("purr_turn", { durationMs: 1100 });
    const moveFns = listeners.get("win:pointermove") ?? [];
    const wheelFns = listeners.get("win:wheel") ?? [];
    for (let frame = 1; frame <= 54; frame++) {
      mockNowMs += 1000 / 60; // 54 frames = 900ms real time
      for (const fn of moveFns) fn({ clientX: 200 + (frame % 2) * 4, clientY: 200, pointerType: "mouse" });
      if (frame % 10 === 0) {
        for (const fn of wheelFns) fn({ deltaY: 0, deltaX: 0 });
      }
      if (pendingRafCb) {
        const cb = pendingRafCb;
        pendingRafCb = null;
        cb(mockNowMs);
      }
    }
    const snapAfter900 = firstInstance.getSnapshot();
    assertEq("R3 purr_turn (1100ms) still active after 900ms of 60Hz pointermove+RAF", snapAfter900.state, "purr_turn");
    check(
      "R3 stateElapsedMs matches 1x real time (~900ms, not ~1800ms)",
      Math.abs(snapAfter900.stateElapsedMs - 900) < 25,
      `actual stateElapsedMs=${snapAfter900.stateElapsedMs.toFixed(1)}`
    );
  }

  // Phase 2A regression (#6): triggerState('roll') visibly spins rollAngleDeg across RAF frames
  {
    firstInstance.triggerState("roll", { durationMs: 1200 });
    const startAngle = firstInstance.getSnapshot().rollAngleDeg;
    for (let frame = 1; frame <= 12; frame++) {
      mockNowMs += 1000 / 60; // ~200ms
      if (pendingRafCb) {
        const cb = pendingRafCb;
        pendingRafCb = null;
        cb(mockNowMs);
      }
    }
    const afterRoll = firstInstance.getSnapshot();
    assertEq("triggerState('roll') remains in roll during durationMs", afterRoll.state, "roll");
    check(
      "triggerState('roll') advances visual rollAngleDeg smoothly (not stuck at 0)",
      afterRoll.rollAngleDeg > startAngle + 50,
      `start=${startAngle}, after=${afterRoll.rollAngleDeg.toFixed(1)}`
    );
  }

  // B1 Test: External caller-owned LoadedSkin MUST NOT have dispose() called on skin swap or destroy
  {
    let externalDisposed = 0;
    const extSkin = mockWindow.MyCursorPet.createFallbackSkin("mochi-cat");
    extSkin.dispose = () => {
      externalDisposed++;
    };
    await firstInstance.setSkin(extSkin);
    await firstInstance.setSkin("snowball");
    await firstInstance.setSkin(extSkin);
    assertEq("B1 setSkin() never disposes caller-owned LoadedSkin", externalDisposed, 0);
  }

  // Trigger emergency hotkey Ctrl+Alt+Shift+P -> must disable pet, set hidden/data-disabled (B9), AND remove cursor hide style + class (B10)!
  const hostNode = mockBody.children[0];
  const keyListeners = listeners.get("win:keydown") ?? [];
  let prevented = false;
  for (const fn of keyListeners) {
    fn({
      ctrlKey: true,
      altKey: true,
      shiftKey: true,
      code: "KeyP",
      key: "P",
      preventDefault: () => { prevented = true; },
    });
  }
  check("Ctrl+Alt+Shift+P calls preventDefault", prevented === true);
  assertEq("Ctrl+Alt+Shift+P toggles enabled=false", firstInstance.getSnapshot().enabled, false);
  check("B9 Disabled host sets hidden & data-disabled='true'", hostNode.hasAttribute("hidden") && hostNode.getAttribute("data-disabled") === "true");
  check("B10 Ctrl+Alt+Shift+P removes Replace Mode style AND html class", !stylesById.has("mycursorpet-replace-cursor-style") && !htmlClasses.has("mycursorpet-replace-active"));

  // Toggle back ON, then activate prefers-reduced-motion: reduce -> must pause & restore cursor
  firstInstance.toggle();
  check("Re-enabling clears hidden/data-disabled and restores Replace Mode style", !hostNode.hasAttribute("hidden") && stylesById.has("mycursorpet-replace-cursor-style"));
  reducedMotionMatches = true;
  reducedMotionCb?.({ matches: true });
  assertEq("prefers-reduced-motion forces reducedMotion=true", firstInstance.getSnapshot().reducedMotion, true);
  check("prefers-reduced-motion removes Replace Mode style & sets host hidden", !stylesById.has("mycursorpet-replace-cursor-style") && hostNode.hasAttribute("hidden"));

  // Destroy cleans up host without disposing caller-owned skin
  let extDestroyDisposed = 0;
  const extSkin2 = mockWindow.MyCursorPet.createFallbackSkin("snowball");
  extSkin2.dispose = () => { extDestroyDisposed++; };
  await firstInstance.setSkin(extSkin2);
  firstInstance.destroy();
  assertEq("destroy() removes overlay host from DOM", mockBody.children.length, 0);
  assertEq("B1 destroy() never disposes caller-owned LoadedSkin", extDestroyDisposed, 0);

  // Phase 2A regression (#9): CursorPetElement handles skin-base attributeChangedCallback dynamically
  {
    reducedMotionMatches = false;
    const CustomEl = mockWindow.MyCursorPet.CursorPetElement;
    const el = new CustomEl();
    const attrs = new Map([["skin", "snowball"]]);
    el.getAttribute = (k) => attrs.get(k) ?? null;
    el.hasAttribute = (k) => attrs.has(k);
    el.setAttribute = (k, v) => attrs.set(k, v);
    el.removeAttribute = (k) => attrs.delete(k);
    el.style = { setProperty: () => {} };
    el.shadowRoot = null;
    el.attachShadow = () => makeEl("#shadow-root");
    el.dispatchEvent = () => true;

    let fetchedUrl = null;
    sandbox.fetch = async (url) => {
      fetchedUrl = String(url);
      return { ok: false, status: 404 };
    };
    el.connectedCallback();
    assertEq("CursorPetElement initially uses fallback without skin-base", fetchedUrl, null);
    attrs.set("skin-base", "/custom-skins");
    el.attributeChangedCallback("skin-base", null, "/custom-skins");
    await Promise.resolve();
    check(
      "CursorPetElement attributeChangedCallback('skin-base') updates base URL & triggers skin fetch",
      fetchedUrl === "/custom-skins/snowball/manifest.json",
      `fetchedUrl=${fetchedUrl}`
    );
    el.disconnectedCallback();
  }

  // Track D end-to-end runtime regressions: upright roll finish-out, stride phase continuity,
  // Companion SW default, LMB/RMB pointer targeting + mirroring, MMB parabolic leap apex/touchdown, and brake lean
  {
    reducedMotionMatches = false;
    let liveCtx = null;
    const origCreate = mockDocument.createElement;
    mockDocument.createElement = (tag) => {
      const node = origCreate(tag);
      if (tag === "canvas") {
        node.getContext = () => {
          liveCtx = createMockCanvasContext();
          return liveCtx;
        };
      }
      return node;
    };

    const motionSkin = mockWindow.MyCursorPet.createFallbackSkin("snowball");
    motionSkin.atlasImage = { width: 512, height: 512 };
    const mkFrames = (count, rowY) =>
      Array.from({ length: count }, (_, idx) => ({ index: idx, x: idx * 32, y: rowY, w: 32, h: 32, anchorX: 16, anchorY: 28 }));
    for (const st of ["idle", "walk", "run", "roll", "left_paw", "right_paw", "both_paws"]) {
      motionSkin.manifest.animations[st].mode = "sheet";
    }
    motionSkin.atlas = {
      schemaVersion: "1.0.0",
      skinId: "snowball",
      imageWebp: "atlas.webp",
      imagePng: "atlas.png",
      atlasWidth: 512,
      atlasHeight: 512,
      frameWidth: 32,
      frameHeight: 32,
      baselineY: 28,
      frames: {
        idle: { S: mkFrames(4, 0), SW: mkFrames(4, 32), W: mkFrames(4, 32), NW: mkFrames(4, 32), N: mkFrames(4, 32) },
        walk: { S: mkFrames(8, 64), SW: mkFrames(8, 64), W: mkFrames(8, 64), NW: mkFrames(8, 64), N: mkFrames(8, 64) },
        run: { S: mkFrames(6, 96), SW: mkFrames(6, 96), W: mkFrames(6, 96), NW: mkFrames(6, 96), N: mkFrames(6, 96) },
        roll: { S: mkFrames(16, 128) },
        left_paw: { S: mkFrames(6, 160) },
        right_paw: { S: mkFrames(6, 192) },
        both_paws: { S: mkFrames(8, 224) },
      },
    };

    const pet = mockWindow.MyCursorPet.createCursorPet({ skin: motionSkin, mode: "companion", scale: 64, muted: true });
    await Promise.resolve();
    const stepFrame = (dtMs = 1000 / 60) => {
      liveCtx.calls.length = 0;
      mockNowMs += dtMs;
      if (pendingRafCb) {
        const cb = pendingRafCb;
        pendingRafCb = null;
        cb(mockNowMs);
      }
      return liveCtx.calls.slice();
    };
    const emitMove = (x, y) => {
      for (const fn of listeners.get("win:pointermove") ?? []) fn({ clientX: x, clientY: y, pointerType: "mouse" });
    };

    // 1. Companion default resting idle draws SW (sy=32), NOT dead-front S (sy=0)
    emitMove(400, 300);
    const idleCalls = stepFrame(16);
    const idleDraw = idleCalls.find((c) => c.name === "drawImage");
    assertEq("Track D Companion default resting idle renders SW view (sy=32)", idleDraw?.args[2], 32);

    // 2. Elastic scroll-roll upright finish-out PAST StateMachine exit (never freezes upside-down)
    pet.triggerState("roll", { durationMs: 220 });
    let sawEntryTuck = false;
    let sawPastSmExitRoll = false;
    let landedAfterPastExit = false;
    let sawExitCrossfade = false;
    let lastRollDeg = 0;
    for (let f = 1; f <= 48; f++) {
      const calls = stepFrame(16.6667);
      const snap = pet.getSnapshot();
      const draws = calls.filter((c) => c.name === "drawImage");
      const hasRollDraw = draws.some((d) => d.args[2] === 128);
      const hasIdleDraw = draws.some((d) => d.args[2] === 32 || d.args[2] === 0);
      if (f <= 5) {
        const sc = calls.find((c) => c.name === "scale");
        if (sc && Math.abs(sc.args[0]) > 1.02 && sc.args[1] < 0.98) sawEntryTuck = true;
      }
      if (snap.state === "idle" && hasRollDraw && !hasIdleDraw) {
        sawPastSmExitRoll = true;
        lastRollDeg = snap.rollAngleDeg;
      }
      if (sawPastSmExitRoll && hasIdleDraw) {
        landedAfterPastExit = true;
        if (draws.length === 2) sawExitCrossfade = true;
        break;
      }
    }
    check("Track D roll applies entry tuck squash within 110ms", sawEntryTuck);
    check("Track D roll continues spinning visually past StateMachine idle exit", sawPastSmExitRoll, `lastRollDeg=${lastRollDeg.toFixed(1)}`);
    check("Track D roll finishes upright crossing ~324° and returns to idle", landedAfterPastExit && lastRollDeg > 270, `lastRollDeg=${lastRollDeg.toFixed(1)}`);
    check("Track D roll upright exit triggers 95ms crossfade (2 draws)", sawExitCrossfade);

    // 2b. Real wheel events (forward +120 and reverse -120) finish upright after 160ms quiet without re-triggering during SM's 450ms hold
    for (const [dirLabel, dy] of [["forward", 120], ["reverse", -120]]) {
      pet.dispatchEvent({ type: "wheel", deltaY: dy, dtMs: 0 });
      let wheelLanded = false;
      let retriggered = false;
      for (let f = 1; f <= 45; f++) {
        const calls = stepFrame(16.6667);
        const draws = calls.filter((c) => c.name === "drawImage");
        const onlyRoll = draws.some((d) => d.args[2] === 128) && !draws.some((d) => d.args[2] === 32 || d.args[2] === 0);
        const onlyIdle = draws.length === 1 && (draws[0].args[2] === 32 || draws[0].args[2] === 0);
        if (onlyIdle && f > 12) wheelLanded = true;
        else if (wheelLanded && onlyRoll) retriggered = true;
      }
      check(`Track D ${dirLabel} wheel roll finishes upright cleanly without re-triggering`, wheelLanded && !retriggered, `landed=${wheelLanded}, retriggered=${retriggered}`);
    }

    // 3. Continuous stride phase preserved across walk <-> run (no reset to frame 0!)
    let curX = 400;
    let lastWalkPhase = 0;
    for (let f = 0; f < 16; f++) {
      curX -= 4; // ~240 px/s -> walk
      emitMove(curX, 300);
      const calls = stepFrame(16.6667);
      const d = calls.filter((c) => c.name === "drawImage").pop();
      if (d && d.args[2] === 64) lastWalkPhase = (d.args[1] / 32) / 8;
    }
    let firstRunPhase = null;
    for (let f = 0; f < 16; f++) {
      curX -= 18; // ~1080 px/s -> run
      emitMove(curX, 300);
      const calls = stepFrame(16.6667);
      const d = calls.filter((c) => c.name === "drawImage").pop();
      if (d && d.args[2] === 96 && firstRunPhase === null) {
        firstRunPhase = (d.args[1] / 32) / 6;
        break;
      }
    }
    check("Track D walk advances continuous stride phase > 0", lastWalkPhase > 0.1, `walkPhase=${lastWalkPhase.toFixed(3)}`);
    const phaseJump = firstRunPhase === null ? 1 : Math.min(Math.abs(firstRunPhase - lastWalkPhase), 1 - Math.abs(firstRunPhase - lastWalkPhase));
    check(
      "Track D stride phase preserved continuously across walk -> run (no snap to 0)",
      firstRunPhase !== null && phaseJump < 0.35,
      `walkPhase=${lastWalkPhase.toFixed(3)}, runPhase=${firstRunPhase}`
    );

    // Brake from run -> idle to verify inertial braking lean tilt occurs
    let sawBrakeLean = false;
    for (let f = 0; f < 12; f++) {
      const calls = stepFrame(16.6667);
      if (calls.some((c) => c.name === "rotate" && Math.abs(c.args[0]) > 0.005)) sawBrakeLean = true;
    }
    check("Track D inertial braking lean applies non-zero tilt when stopping from run", sawBrakeLean);

    // Settle back at (400, 300) for exact pointer click tests
    emitMove(400, 300);
    for (let f = 0; f < 45; f++) stepFrame(16.6667);
    const restSnap = pet.getSnapshot();
    const baseGX = restSnap.x;

    // 4. Exact pointer-targeted LMB & RMB lunge toward (400, 300) + exact pointer impact + dx>4 mirror
    for (const [label, st, rowY] of [["LMB", "left_paw", 160], ["RMB", "right_paw", 192]]) {
      pet.triggerState(st);
      let contactCalls = [];
      for (let f = 0; f < 9; f++) contactCalls = stepFrame(16.6667); // ~150ms (t=0.43)
      const tr = contactCalls.find((c) => c.name === "translate");
      const ring = contactCalls.find((c) => c.name === "ellipse");
      const sc = contactCalls.find((c) => c.name === "scale");
      const draw = contactCalls.filter((c) => c.name === "drawImage").pop();
      check(`Track D ${label} lunges left toward pointer (x < baseGX)`, tr && tr.args[0] < baseGX - 6, `tx=${tr?.args[0]?.toFixed(1)}, base=${baseGX.toFixed(1)}`);
      check(`Track D ${label} faces left toward pointer (flipX=false)`, !sc || sc.args[0] > 0, `sx=${sc?.args[0]}`);
      assertEq(`Track D ${label} impact ring centered at exact pointerX (400)`, ring?.args[0], 400);
      assertEq(`Track D ${label} impact ring centered at exact pointerY (300)`, ring?.args[1], 300);
      assertEq(`Track D ${label} renders click clip row`, draw?.args[2], rowY);
      for (let f = 0; f < 16; f++) stepFrame(16.6667);
    }

    // Mirror check when pointer is RIGHT of pet (dx > 4): jump pointer right to 540 and click immediately
    emitMove(540, 300);
    pet.triggerState("right_paw");
    const rightSideCalls = stepFrame(16.6667);
    const rightScale = rightSideCalls.find((c) => c.name === "scale");
    check("Track D mirrors click (flipX=true, scaleX<0) when pointer is right of pet (dx > 4)", Boolean(rightScale && rightScale.args[0] < 0), `sx=${rightScale?.args[0]}`);
    for (let f = 0; f < 35; f++) stepFrame(16.6667);

    // 5. MMB (both_paws, 550ms) parabolic leap-pounce: coil -> airborne apex -> slam touchdown at exact pointer -> mini hop return
    emitMove(400, 300);
    for (let f = 0; f < 45; f++) stepFrame(16.6667);
    const mmbBaseX = pet.getSnapshot().x;
    pet.triggerState("both_paws");
    let coilOk = false;
    let apexLift = 0;
    let apexHasShadow = false;
    let tdX = NaN;
    let tdY = NaN;
    let tdRingX = NaN;
    let tdRingY = NaN;
    let returnHopLift = 0;
    for (let f = 1; f <= 33; f++) {
      const calls = stepFrame(16.6667);
      const tMs = f * 16.6667;
      const tr = calls.find((c) => c.name === "translate");
      const ellipses = calls.filter((c) => c.name === "ellipse");
      const sc = calls.find((c) => c.name === "scale");
      // Coil (~66ms, t~0.12)
      if (tMs >= 55 && tMs <= 78 && tr && sc && tr.args[0] > mmbBaseX + 1 && Math.abs(sc.args[0]) > 1.05 && sc.args[1] < 0.95) {
        coilOk = true;
      }
      // Airborne leap apex (~148ms, t~0.27): grounded shadow ellipse[0].y vs lifted sprite translate.y
      if (tMs >= 130 && tMs <= 168 && tr && ellipses.length > 0) {
        const sh = ellipses[0];
        const lift = (sh.args[1] + 1) - tr.args[1]; // renderShadow draws at groundY - 1
        if (lift > apexLift) {
          apexLift = lift;
          apexHasShadow = true;
        }
      }
      // Touchdown slam (~233ms, t~0.42)
      if (tMs >= 225 && tMs <= 250 && tr && ellipses.length > 0) {
        tdX = tr.args[0];
        tdY = tr.args[1];
        const impRing = ellipses[ellipses.length - 1];
        tdRingX = impRing.args[0];
        tdRingY = impRing.args[1];
      }
      // Mini hop return (~430ms, t~0.78)
      if (tMs >= 410 && tMs <= 450 && tr && ellipses.length > 0) {
        const sh = ellipses[0];
        const lift = (sh.args[1] + 1) - tr.args[1];
        if (lift > returnHopLift) returnHopLift = lift;
      }
    }
    check("Track D MMB coil pulls back with crouch squash (scaleX>1.05, scaleY<0.95)", coilOk);
    check("Track D MMB parabolic leap apex lifts ~0.24*size (~15px) with grounded shadow", apexHasShadow && apexLift >= 12 && apexLift <= 18, `apexLift=${apexLift.toFixed(2)}`);
    check("Track D MMB touchdown slams onto exact pointer (400, 300)", Math.abs(tdX - 400) < 2 && Math.abs(tdY - 300) < 2, `td=(${tdX.toFixed(1)},${tdY.toFixed(1)})`);
    assertEq("Track D MMB impact ground ripple at exact pointerX (400)", tdRingX, 400);
    assertEq("Track D MMB impact ground ripple at exact pointerY (300)", tdRingY, 300);
    check("Track D MMB mini hop return lifts ~0.09*size (~5.8px)", returnHopLift >= 3.5 && returnHopLift <= 8, `returnHopLift=${returnHopLift.toFixed(2)}`);

    pet.destroy();
    mockDocument.createElement = origCreate;
  }
})();

// ---------------------------------------------------------------------------
// 9. SoundEngine Safety Tests
// ---------------------------------------------------------------------------

{
  const se = new SDK.SoundEngine({ volume: 2.5, muted: false });
  assertEq("SoundEngine clamps volume > 1 to 1", se.getVolume(), 1);
  se.setVolume(-0.4);
  assertEq("SoundEngine clamps volume < 0 to 0", se.getVolume(), 0);
  se.setVolume(0.6);
  se.setMuted(true);
  assertEq("SoundEngine muted play returns false", se.play("voice"), false);
  se.setMuted(false);
  // Headless Node has no AudioContext -> returns false gracefully without throwing
  assertEq("SoundEngine play without AudioContext is safe", se.play("voice"), false);
  se.destroy();

  // Phase 2A regression (#31 + pitch variety): playbackRate within ±5% [0.95..1.05] & muted async guard
  const origWindow = globalThis.window;
  const playedRates = [];
  const playedGains = [];
  let resolveFetch;
  const fakeCtx = {
    state: "running",
    currentTime: 0,
    destination: {},
    resume: () => Promise.resolve(),
    close: () => Promise.resolve(),
    decodeAudioData: async () => ({ duration: 0.2 }),
    createBufferSource: () => {
      const src = { buffer: null, playbackRate: { value: 1 }, connect() {}, start() { playedRates.push(src.playbackRate.value); } };
      return src;
    },
    createGain: () => {
      const g = { gain: { value: 1, setValueAtTime() {}, linearRampToValueAtTime() {}, exponentialRampToValueAtTime() {} }, connect() {} };
      playedGains.push(g);
      return g;
    },
    createOscillator: () => ({ type: "sine", frequency: { setValueAtTime() {}, exponentialRampToValueAtTime() {} }, connect() {}, start() {}, stop() {} }),
  };
  globalThis.window = {
    AudioContext: function () { return fakeCtx; },
    addEventListener() {},
    removeEventListener() {},
  };
  const origFetch = globalThis.fetch;
  globalThis.fetch = () => new Promise((r) => { resolveFetch = () => r({ ok: true, arrayBuffer: async () => new ArrayBuffer(8) }); });
  try {
    const se2 = new SDK.SoundEngine({ volume: 0.8, muted: false });
    const skinA = SDK.createFallbackSkin("snowball");
    skinA.soundUrls = { voice: "https://example.test/a.wav" };
    se2.setSkin(skinA);
    // Start async load on skinA, then mute before resolve -> must NOT play when fetch resolves
    se2.play("voice");
    se2.setMuted(true);
    resolveFetch();
    await new Promise((r) => setTimeout(r, 10));
    assertEq("SoundEngine async play honors mute toggled during fetch", playedRates.length, 0);

    // Unmute and play cached buffer -> playbackRate must be within [0.95, 1.05]
    se2.setMuted(false);
    await new Promise((r) => setTimeout(r, 70)); // clear 60ms throttle
    se2.play("voice", 0.5);
    assertEq("SoundEngine plays cached buffer when unmuted", playedRates.length, 1);
    check("SoundEngine applies ±5% pitch jitter [0.95..1.05]", playedRates[0] >= 0.95 && playedRates[0] <= 1.05, `rate=${playedRates[0]}`);
    se2.destroy();
  } finally {
    globalThis.fetch = origFetch;
    if (origWindow === undefined) delete globalThis.window;
    else globalThis.window = origWindow;
  }
}

// ---------------------------------------------------------------------------
// 10. Browser Extension MV3 Manifest & Asset Integrity Verification
// ---------------------------------------------------------------------------

{
  const extDir = path.resolve(pkgRoot, "..", "..", "apps", "extension");
  const manifestFile = path.join(extDir, "manifest.json");
  check("Extension manifest.json exists", fs.existsSync(manifestFile));
  if (fs.existsSync(manifestFile)) {
    const extManifest = JSON.parse(fs.readFileSync(manifestFile, "utf8"));
    assertEq("Extension manifest_version is 3 (MV3)", extManifest.manifest_version, 3);
    check("Extension has name & version", Boolean(extManifest.name && extManifest.version));
    check("Extension does not use deprecated MV2 browser_action", !("browser_action" in extManifest));
    check("Extension uses least-privilege permissions (storage, activeTab)", Array.isArray(extManifest.permissions) && extManifest.permissions.includes("storage"));
    check("Extension action.default_popup exists", fs.existsSync(path.join(extDir, extManifest.action?.default_popup ?? "")));

    for (const [sz, rel] of Object.entries(extManifest.icons ?? {})) {
      const iconPath = path.join(extDir, rel);
      check(`Extension icon ${sz}px exists`, fs.existsSync(iconPath));
      if (fs.existsSync(iconPath)) {
        const png = fs.readFileSync(iconPath);
        const isPngSig = png[0] === 0x89 && png[1] === 0x50 && png[2] === 0x4e && png[3] === 0x47;
        const w = png.readUInt32BE(16);
        const h = png.readUInt32BE(20);
        check(`Extension icon ${sz}px valid PNG ${sz}x${sz}`, isPngSig && w === Number(sz) && h === Number(sz), `${w}x${h}`);
      }
    }

    const csJs = extManifest.content_scripts?.[0]?.js ?? [];
    check("Extension content_scripts includes vendor IIFE and content.js", csJs.includes("vendor/mycursorpet.iife.js") && csJs.includes("content.js"));
    for (const rel of csJs) {
      check(`Extension content script "${rel}" exists`, fs.existsSync(path.join(extDir, rel)));
    }

    const vendorIife = path.join(extDir, "vendor", "mycursorpet.iife.js");
    if (fs.existsSync(vendorIife)) {
      check("Extension vendor IIFE matches dist/mycursorpet.iife.js byte-for-byte", Buffer.compare(fs.readFileSync(vendorIife), iifeRaw) === 0);
    }

    const popupHtml = fs.readFileSync(path.join(extDir, "popup.html"), "utf8");
    check("Extension popup loads vendor IIFE with data-auto=\"false\"", popupHtml.includes('data-auto="false"'));
    check("Extension README.md exists", fs.existsSync(path.join(extDir, "README.md")));

    // U6 + R6 + B15 Extension runtime skin & MV3 background checks
    check("U6 Extension manifest declares web_accessible_resources for skins/*", Boolean(extManifest.web_accessible_resources?.[0]?.resources?.includes("skins/*")));
    check("R6 Extension manifest declares background service_worker", extManifest.background?.service_worker === "background.js" && fs.existsSync(path.join(extDir, "background.js")));
    for (const sid of ["snowball", "mochi-cat"]) {
      const sDir = path.join(extDir, "skins", sid);
      check(`U6 Extension bundles runtime manifest for ${sid}`, fs.existsSync(path.join(sDir, "manifest.json")));
      check(`U6 Extension bundles lightweight WebP atlas for ${sid}`, fs.existsSync(path.join(sDir, "atlas", "atlas.webp")));
      check(`U6 Extension excludes heavy atlas.png for ${sid}`, !fs.existsSync(path.join(sDir, "atlas", "atlas.png")));
    }

    const contentSrc = fs.readFileSync(path.join(extDir, "content.js"), "utf8");
    check("U6 content.js passes chrome.runtime.getURL('skins/') as skinBaseUrl", contentSrc.includes('chrome.runtime.getURL("skins/")') && contentSrc.includes("skinBaseUrl:"));
    check("B15 content.js guards against foreign [data-mycursorpet-host='true'] overlay", contentSrc.includes('[data-mycursorpet-host="true"]'));

    const popupSrc = fs.readFileSync(path.join(extDir, "popup.js"), "utf8");
    check("B4/B8 popup.js checks chrome.runtime.lastError on storage get & set", popupSrc.includes("chrome.runtime.lastError") && popupSrc.includes("storageSet"));
    check("R6 popup.js supports full .petpack up to 20 MB via IndexedDB", popupSrc.includes("MyCursorPetExtDB") && popupSrc.includes("20 * 1024 * 1024"));
  }
}

// ---------------------------------------------------------------------------
// Summary Report
// ---------------------------------------------------------------------------

if (failures.length > 0) {
  console.error(`\n[@mycursorpet/web] TEST FAILED (${failures.length} failure(s)):`);
  for (const f of failures) console.error(`  ✗ ${f}`);
  process.exit(1);
}

console.log(`[@mycursorpet/web] ALL TESTS PASSED (100%)`);
console.log(`  • Golden Test Vectors:  ${goldenVectorsPassed}/${goldenSuite.vectors.length} vectors (${goldenAssertions} assertions passed)`);
console.log(`  • State/Dir Coverage:   ${coveredStates.size}/17 states · ${coveredDirections.size}/8 directions`);
console.log(`  • IIFE Bundle Size:     raw ${(iifeRaw.byteLength / 1024).toFixed(2)} KB | gzip ${(iifeGzip.byteLength / 1024).toFixed(2)} KB (${iifeGzip.byteLength} B < 30 KB)`);
console.log(`  • Unit & Guard Checks:  ${passed} total checks passed (physics, mirror, rig20, atlas, zip/Zip-Slip, Shadow DOM, hotkey, reduced-motion, sound)`);
process.exit(0);
