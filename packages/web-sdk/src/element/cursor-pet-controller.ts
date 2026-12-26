/**
 * CursorPetController — Orchestrates Shadow DOM HiDPI Canvas, fixed-step RAF loop,
 * CursorStateMachine, FollowerPhysics, Rig25DRenderer, AtlasRenderer, SoundEngine,
 * Replace Mode cursor safety, visibility pause, reduced-motion & touch guards,
 * and Ctrl+Alt+Shift+P emergency toggle.
 */

import { SoundEngine } from "../audio/sound-engine.js";
import { ActDirector, type ActOutput } from "../engine/act-director.js";
import { AtlasRenderer } from "../engine/atlas-renderer.js";
import { FollowerPhysics } from "../engine/follower-physics.js";
import { Rig25DRenderer } from "../engine/rig-renderer.js";
import { CursorStateMachine } from "../engine/state-machine.js";
import { ThrowToy } from "../engine/throw-toy.js";
import { createFallbackSkin, loadSkinFromUrl, loadSkinFromZip } from "../loader/skin-loader.js";
import { CANONICAL_DIRECTION_MAP, DIRECTIONS } from "../types.js";
import type {
  ActClip,
  ActId,
  CursorMode,
  CursorPetController,
  CursorPetOptions,
  FollowerState,
  LanguageCode,
  LoadedSkin,
  PetSnapshot,
  Point2D,
  PropRenderState,
  SkinState,
  StateMachineEvent,
  StateSnapshot,
  TriggerStateOptions,
} from "../types.js";

const REPLACE_STYLE_ID = "mycursorpet-replace-cursor-style";
const REPLACE_HTML_CLASS = "mycursorpet-replace-active";
const FIXED_STEP_MS = 1000 / 60;
const DEFAULT_OFFSET: Point2D = { x: 30, y: 4 };

const clamp = (v: number, lo: number, hi: number): number => Math.max(lo, Math.min(hi, v));
const expA = (dtMs: number, tauMs: number): number => 1 - Math.exp(-dtMs / tauMs);
const isGait = (s: SkinState): boolean => s === "walk" || s === "run" || s === "drag_toy";
const isClick = (s: SkinState): boolean => s === "left_paw" || s === "right_paw" || s === "both_paws";
const toErr = (e: unknown): Error => (e instanceof Error ? e : new Error(String(e)));

const REPLACE_H = `html.${REPLACE_HTML_CLASS}`;
const REPLACE_CURSOR_CSS = `${"| body| *| *::before| *::after| a| button| input| select| textarea| [role=\"button\"]"
  .split("|")
  .map((s) => `${REPLACE_H}${s}`)
  .join(",")}{cursor:none!important}${":fullscreen|:modal|:popover-open"
  .split("|")
  .map((s) => `${REPLACE_H} body ${s},${REPLACE_H} body ${s} *{cursor:revert!important}`)
  .join("")}`;

const HOST_CSS =
  "pointer-events:none;position:fixed;inset:0;width:100vw;height:100vh;z-index:2147483647;overflow:hidden;background:transparent;border:0;margin:0;padding:0";
const HOST_SHADOW_CSS = `:host{all:initial!important;${HOST_CSS.replace(/:/g, ": ").replace(/;|$/g, " !important;")}contain:layout style paint!important;display:block!important;user-select:none!important;-webkit-user-select:none!important}:host([hidden]),:host([data-disabled="true"]){display:none!important}`;

const imp = (el: HTMLElement | null | undefined, k: string, v: string): void => {
  el?.style?.setProperty(k, v, "important");
};
const setCss = (el: HTMLElement | null | undefined, css: string): void => {
  for (const s of css.split(";")) {
    const [k, v] = s.split(":");
    imp(el, k, v);
  }
};

export function createCursorPet(
  options: CursorPetOptions = {},
  existingHost?: HTMLElement
): CursorPetController {
  let hostEl: HTMLElement | null = null;
  let ownsHost = false;
  let shadow: ShadowRoot | null = null;
  let canvas: HTMLCanvasElement | null = null;
  let ctx: CanvasRenderingContext2D | null = null;

  const sm = new CursorStateMachine();
  const toy = new ThrowToy();
  const acts = new ActDirector();
  const rigRenderer = new Rig25DRenderer();
  const atlasRenderer = new AtlasRenderer();

  let toyEl: HTMLElement | null = null;
  let replaceSheet: CSSStyleSheet | null = null;
  let act = { act: null } as ActOutput;
  let propState: PropRenderState | null = null;
  let companionOffset: Point2D = { x: 0, y: 0 };

  let skinBaseUrl = options.skinBaseUrl ?? "";
  let mode: CursorMode = options.mode ?? "companion";
  let scale = Number.isFinite(options.scale ?? 64) ? clamp(Math.round(options.scale ?? 64), 24, 256) : 64;
  let language: LanguageCode = options.language ?? "vi";
  let showBones = Boolean(options.showBones);
  let enabled = options.enabled !== false;
  const allowTouch = Boolean(options.allowTouch);
  const offsetOverride = options.companionOffsetPx;

  let reducedMotion = false;
  let touchHidden = false;
  let hiddenByVis = false;
  let destroyed = false;
  let skinReady = true;
  let ownsSkin = true;
  let skinLoadToken = 0;

  let pointerX = 160;
  let pointerY = 160;
  let aimX = 160;
  let aimY = 160;
  let hasSeenPointer = false;
  let sampledX = 0;
  let sampledY = 0;
  let sampleMs = 0;
  let heldPointerX = 0;
  let heldPointerY = 0;

  // Compact motion state arrays keep closure variable pressure low (1-letter minification)
  // r = [state(0=off,1=rolling,2=done), ms, deg, vel, dir, rate, activeMs, turns, wheelPx]
  const roll = [0, 0, 0, 0, 1, 0, 0, 0, 0];
  // m = [gaitPhase, flipSqueeze, leanDeg, vxLag, sqPos, sqVel, lastClickElapsed, typedAtMs, opacity]
  const mot = [0, 1, 0, 0, 0, 0, 0, -1, 1];
  // c = [lastFrameMs, smClockMs, physAccumMs, elapsedMs, fps, fpsAccumMs, fpsFrames, heldMs, heldDistPx]
  const clk = [0, 0, 0, 0, 60, 0, 0, -1, 0];

  let rafId: number | null = null;
  let smClockReady = false;
  let toyDragActive = false;
  let leftDown = false;
  let chasing = false;
  let lastFlipX = false;
  let lastMotionState: SkinState = "idle";
  let wasLeap = false;
  let clickKickDone = false;

  let speechText: string | null = null;
  let speechUntilMs = 0;
  let speechIndex = 0;
  let lastNotifiedState: SkinState = "idle";
  let lastNotifiedDir = "S";
  const listeners = new Set<(snapshot: PetSnapshot) => void>();
  let cleanups: Array<() => void> = [];
  if (options.onStateChange) listeners.add(options.onStateChange);

  let skin: LoadedSkin = createFallbackSkin(
    typeof options.skin === "string" && !options.skin.includes("/") ? options.skin : "snowball"
  );

  const physics = new FollowerPhysics({
    mode,
    companionOffsetPx: offsetOverride ?? skin.manifest.companionOffsetPx ?? DEFAULT_OFFSET,
  });
  const soundEngine = new SoundEngine({
    volume: options.volume ?? 0.75,
    muted: Boolean(options.muted),
    preset: skin.manifest.soundSynthPreset ?? "bunny",
  });

  rigRenderer.setSkin(skin);
  atlasRenderer.setSkin(skin);
  soundEngine.setSkin(skin);

  const isVisible = (): boolean => !destroyed && enabled && !reducedMotion && !touchHidden;
  const isRunning = (): boolean => isVisible() && !hiddenByVis;

  function applyOffset(): void {
    const o = skin.manifest.companionOffsetPx ?? DEFAULT_OFFSET;
    const k = scale / 64;
    companionOffset = offsetOverride ?? { x: o.x * k, y: o.y * k };
    physics.setCompanionOffset(companionOffset);
    physics.setTarget(pointerX, pointerY);
  }

  function emit(force = true): void {
    if (!force && !listeners.size) return;
    const snap = getSnapshot();
    for (const cb of listeners) {
      try {
        cb(snap);
      } catch {}
    }
  }

  function handleSideEffects(snap: StateSnapshot, customSpeech?: string, vol?: number): StateSnapshot {
    if (snap.sound) soundEngine.play(snap.sound, vol);
    if (snap.effect === "speech_bubble" || customSpeech) {
      const m = skin.manifest;
      const lines = m.stateSpeechLines?.[snap.state]?.[language] ?? m.speechLines?.[language] ?? m.speechLines?.en ?? ["!"];
      speechText = customSpeech ?? lines[speechIndex % lines.length];
      if (!customSpeech) speechIndex++;
      speechUntilMs = clk[3] + Math.max(700, sm.getStateDurationMs() ?? 900);
    }
    if (snap.state !== lastNotifiedState || snap.direction !== lastNotifiedDir) {
      lastNotifiedState = snap.state;
      lastNotifiedDir = snap.direction;
      emit(false);
    }
    return snap;
  }

  const stepSm = (ev: StateMachineEvent, speech?: string, vol?: number): StateSnapshot =>
    handleSideEffects(sm.step(ev), speech, vol);

  function removeReplaceCss(): void {
    if (typeof document === "undefined") return;
    document.documentElement?.classList?.remove(REPLACE_HTML_CLASS);
    const el = document.getElementById(REPLACE_STYLE_ID);
    el?.parentNode?.removeChild(el);
    if (replaceSheet) {
      document.adoptedStyleSheets = document.adoptedStyleSheets.filter((s) => s !== replaceSheet);
      replaceSheet = null;
    }
  }

  function syncReplaceCss(): void {
    if (typeof document === "undefined") return;
    if (mode === "replace" && skinReady && isVisible()) {
      document.documentElement?.classList?.add(REPLACE_HTML_CLASS);
      if (!document.getElementById(REPLACE_STYLE_ID)) {
        const s = document.createElement("style");
        s.id = REPLACE_STYLE_ID;
        s.textContent = REPLACE_CURSOR_CSS;
        (document.head ?? document.documentElement).appendChild(s);
        if (s.sheet === null && typeof CSSStyleSheet === "function" && document.adoptedStyleSheets) {
          replaceSheet = new CSSStyleSheet();
          replaceSheet.replaceSync(REPLACE_CURSOR_CSS);
          document.adoptedStyleSheets = [...document.adoptedStyleSheets, replaceSheet];
        }
      }
    } else {
      removeReplaceCss();
    }
  }

  function stopRaf(): void {
    if (rafId !== null) {
      cancelAnimationFrame(rafId);
      rafId = null;
    }
  }

  function syncActiveLoop(): void {
    syncReplaceCss();
    if (hostEl) {
      const vis = isVisible();
      if (vis) {
        hostEl.removeAttribute?.("hidden");
        hostEl.removeAttribute?.("data-disabled");
      } else {
        hostEl.setAttribute("hidden", "");
        hostEl.setAttribute("data-disabled", "true");
      }
      imp(hostEl, "display", vis ? "block" : "none");
    }
    if (isRunning()) {
      if (rafId === null && typeof requestAnimationFrame === "function") {
        clk[0] = clk[1] = performance.now();
        smClockReady = true;
        clk[2] = 0;
        const loop = (t: number) => {
          if (!isRunning()) {
            rafId = null;
            return;
          }
          rafId = requestAnimationFrame(loop);
          onFrame(t);
        };
        rafId = requestAnimationFrame(loop);
      }
    } else {
      stopRaf();
      smClockReady = false;
      ctx?.clearRect(0, 0, window.innerWidth, window.innerHeight);
    }
  }

  function noteWheel(deltaY: number): void {
    roll[6] = 160;
    if (deltaY) {
      roll[8] += Math.abs(deltaY);
      roll[4] = deltaY < 0 ? -1 : 1;
    }
    if (roll[0] !== 1) {
      roll[0] = 1;
      roll[1] = roll[2] = roll[3] = roll[5] = roll[7] = 0;
      if (!deltaY) roll[4] = 1;
    }
  }

  function putToyAway(): void {
    toy.putAway();
    propState = null;
    toyEl?.style.setProperty("display", "none");
    emit();
  }

  function renderFrame(curSnap: StateSnapshot, phys: FollowerState, visState: SkinState, vw: number, vh: number): void {
    if (!ctx) return;
    ctx.clearRect(0, 0, vw, vh);
    if (!skinReady) return;

    const m = skin.manifest;
    let dir = curSnap.direction;
    let flipX = curSnap.flipX;
    let eff = curSnap.effect;
    let clipElapsed = curSnap.stateElapsedMs;
    let rollAngle = curSnap.rollAngleDeg;

    if (visState === "idle") {
      const toSW = mode === "companion" && companionOffset.x > 0;
      const i = DIRECTIONS.indexOf(dir);
      if (toSW && !i) {
        dir = "SW";
      } else {
        const steps = Math.floor((clipElapsed - 350) / 90) + 1;
        if (steps > 0) {
          const d = toSW ? ((1 - i + 12) % 8) - 4 : i > 4 ? 8 - i : -i;
          const lim = toSW ? 0 : 1;
          if (Math.abs(d) > lim) dir = DIRECTIONS[(i + Math.min(Math.abs(d) - lim, steps) * Math.sign(d) + 8) % 8];
        }
      }
      flipX = CANONICAL_DIRECTION_MAP[dir].flipX;
    } else if (visState === "roll") {
      rollAngle = roll[2];
      clipElapsed = roll[1];
      eff = "none";
    }

    const { act: actId, actMs, leap } = act;
    const clip = actId ? m.acts?.clips[actId] : undefined;
    if (clip) {
      eff = clip.effect ?? "none";
      clipElapsed = actMs;
      if (leap && Math.hypot(leap.dx, leap.dy) > 4) dir = CursorStateMachine.resolveDirection(leap.dx, leap.dy);
      flipX = CANONICAL_DIRECTION_MAP[dir].flipX;
    }
    const animSpec = clip ?? m.animations[visState];
    const clicking = !clip && isClick(visState);

    const shadowRgba = m.outlineTheme?.shadowRgba;
    if (propState && propState.visible !== false) {
      const { x, y, size = m.prop?.displaySizePx ?? 36, angleRad } = propState;
      atlasRenderer.renderShadow(ctx, x, y + size * 0.45, size, shadowRgba);
      atlasRenderer.renderProp(ctx, skin.propImage, x, y, size, angleRad, m.prop?.id);
    }

    const k = scale / 64;
    let gx = phys.x;
    let gy = phys.y;
    if (mode === "replace") {
      gx += (lastFlipX ? -14 : 14) * k;
      gy += 8 * k;
    } else {
      gy += scale * ((m.hotspotAnchor?.y ?? 0.88) - 0.5);
    }

    const rawDx = aimX - gx;
    const rawDy = aimY - gy;
    let clickLift = 0;
    let clickSq = 0;
    if (clicking && !reducedMotion) {
      const both = visState === "both_paws";
      const dist = Math.hypot(rawDx, rawDy);
      const maxR = (both ? 0.95 : 0.45) * scale;
      const sc = dist > maxR ? maxR / dist : 1;
      const t = clamp(clipElapsed / (both ? 550 : 350), 0, 1);
      let e = 1;
      if (both) {
        if (t < 0.14) {
          const c = Math.sin((t / 0.14) * Math.PI * 0.5);
          e = -0.14 * c;
          clickSq = 0.12 * c;
        } else if (t < 0.4) {
          const u = (t - 0.14) / 0.26;
          const r = (1 - u) ** 2;
          e = 1 - 1.14 * r;
          clickLift = 0.24 * scale * Math.sin(Math.PI * u);
          clickSq = 0.12 * r;
        } else if (t > 0.56) {
          const v = (t - 0.56) / 0.44;
          e = (1 - v) ** 2;
          clickLift = 0.09 * scale * Math.sin(Math.PI * v);
        }
      } else {
        e = t < 0.18 ? -0.12 * (t / 0.18) : t < 0.38 ? -0.12 + 1.12 * ((t - 0.18) / 0.2) : t > 0.48 ? (1 - (t - 0.48) / 0.52) ** 2 : 1;
      }
      gx += rawDx * sc * e;
      gy += rawDy * sc * e;
    }

    if (clicking) {
      flipX = rawDx > 4;
    } else if (animSpec?.directional === false) {
      dir = "S";
      flipX = false;
    } else if (!reducedMotion && flipX !== lastFlipX) {
      lastFlipX = flipX;
      mot[1] = 0.78;
    }

    const tuckU = visState === "roll" && !reducedMotion && roll[1] < 110 ? Math.sin((roll[1] / 110) * Math.PI) : 0;
    const totalLift = (leap?.lift ?? 0) + clickLift;
    const preferSheet = Boolean((clip || m.animations[visState]?.mode === "sheet") && (clip ? skin.acts?.image : skin.atlasImage) && atlasRenderer.resolveFrame(visState, dir, 0, actId));

    if (!preferSheet || totalLift > 0.5) {
      atlasRenderer.renderShadow(
        ctx,
        gx,
        gy,
        scale,
        shadowRgba,
        visState === "sleep" || visState === "lie_down" ? 1.18 : Math.max(0.68, 1 - (totalLift / Math.max(1, scale)) * 0.8)
      );
    }

    const phase = !clip && isGait(visState) ? mot[0] : undefined;
    const baseDraw = { x: gx, y: gy - totalLift, size: scale, state: visState, direction: dir, timeMs: clipElapsed, flipX };
    let drewSheet = false;
    if (preferSheet) {
      drewSheet = atlasRenderer.render(ctx, {
        ...baseDraw,
        act: actId,
        phase,
        rollAngleDeg: rollAngle,
        scaleX: reducedMotion ? 1 : mot[1] * (1 - mot[4]) * (1 + clickSq) * (1 + 0.12 * tuckU),
        scaleY: reducedMotion ? 1 : (1 + mot[4]) * (1 - clickSq) * (1 - 0.14 * tuckU),
        tiltDeg: reducedMotion ? 0 : mot[2],
        nowMs: reducedMotion ? undefined : clk[3],
      });
    }

    if (!drewSheet || showBones) {
      rigRenderer.render(ctx, {
        ...baseDraw,
        progress: phase,
        expression: curSnap.expression,
        showBones,
        bonesOnly: drewSheet,
        rollAngleDeg: drewSheet ? undefined : rollAngle,
      });
    }

    atlasRenderer.renderEffects(
      ctx,
      eff,
      clicking ? aimX : gx,
      clicking ? aimY : gy,
      scale,
      clk[3],
      clicking ? clipElapsed - (visState === "both_paws" ? 110 : 23) : clipElapsed,
      flipX,
      clicking
    );

    if (speechText && clk[3] < speechUntilMs) {
      atlasRenderer.renderSpeechBubble(ctx, gx, gy - scale * 0.88, speechText, {
        opacity: Math.min(1, (speechUntilMs - clk[3]) / 180),
        accentHex: m.accentColorHex,
      });
    } else if (speechText) {
      speechText = null;
    }
  }

  function onFrame(now: number): void {
    const dt = clamp(now - clk[0], 0, 100);
    clk[0] = now;
    clk[3] += dt;
    const vw = window.innerWidth;
    const vh = window.innerHeight;

    if (ownsHost && hostEl?.isConnected === false) document.body?.appendChild(hostEl);

    clk[5] += dt;
    clk[6]++;
    if (clk[5] >= 500) clk[4] = Math.round((clk[6] * 1000) / clk[5]), (clk[5] = clk[6] = 0);

    const m = skin.manifest;
    const p0 = physics.getState();
    const radius = Math.max(12, ((m.prop?.displaySizePx ?? 36) / 128) * scale);
    const toyOut = toy.update({
      dtMs: dt,
      unit: 1,
      size: scale,
      radius,
      pointerX,
      pointerY,
      down: leftDown,
      petX: p0.x,
      petY: p0.y,
      offsetX: companionOffset.x,
      offsetY: companionOffset.y,
      canChase: mode === "companion",
      bounds: { left: 0, top: 0, right: vw, bottom: vh },
    });
    const wasChasing = chasing;
    chasing = toyOut.look !== null;
    if (chasing || wasChasing) sm.forgetShake();
    if (toyOut.paw) stepSm({ type: "mouse_down", button: toyOut.paw, dtMs: 0 });
    if (toy.present) {
      propState = { x: toyOut.x, y: toyOut.y, size: radius * 2, angleRad: toyOut.spin };
      const r = Math.max(16, radius);
      Object.assign(toyEl!.style, {
        display: skinReady ? "block" : "none",
        width: `${r * 2}px`,
        height: `${r * 2}px`,
        transform: `translate(${toyOut.x - r}px,${toyOut.y - r}px)`,
        cursor: mode === "replace" ? "none" : toyOut.held ? "grabbing" : "grab",
      });
    }
    const at = toyOut.look ?? { x: pointerX, y: pointerY };
    aimX = at.x;
    aimY = at.y;

    const wasHeld = act.hold;
    const actDurs: Partial<Record<ActId, number>> = {};
    for (const [id, c] of Object.entries(m.acts?.clips ?? {}) as [ActId, ActClip][]) {
      if (skin.acts?.frames[id]?.S?.length && c.fps > 0) actDurs[id] = (c.frameCount / c.fps) * 1000;
    }
    const s0 = sm.getSnapshot();
    const nextAct = acts.update(
      {
        dtMs: dt,
        state: s0.state,
        stateElapsedMs: s0.stateElapsedMs,
        companion: mode === "companion",
        size: scale,
        pointerX: at.x,
        pointerY: at.y,
        petX: p0.x,
        petY: p0.y,
        petVx: p0.vx,
        petVy: p0.vy,
        targetX: p0.targetX,
        targetY: p0.targetY,
      },
      actDurs
    );
    if (nextAct.started) {
      const cue = m.acts?.clips[nextAct.act!]?.sound;
      if (cue) soundEngine.play(cue);
    }
    if (nextAct.act !== act.act) emit(false);
    act = nextAct;
    if (act.hold) {
      sampledX = at.x;
      sampledY = at.y;
      sm.syncPointer(at.x, at.y);
    }

    if (!smClockReady) {
      clk[1] = now;
      smClockReady = true;
    } else {
      let smRemain = clamp(now - clk[1], 0, 100);
      clk[1] = now;
      sampleMs += smRemain;
      const moved = Math.hypot(at.x - sampledX, at.y - sampledY);
      if (hasSeenPointer && moved > 0) {
        smRemain = 0;
        if (sampleMs >= 100 || (sampleMs >= 32 && moved >= 4)) {
          if (chasing) sm.forgetShake();
          stepSm({ type: "pointer_move", x: at.x, y: at.y, dtMs: sampleMs });
          if (chasing) sm.forgetShake();
          sampledX = at.x;
          sampledY = at.y;
          sampleMs = 0;
        }
      } else {
        smRemain = sampleMs;
        sampleMs = 0;
      }
      for (let k = 0; smRemain > 0.001 && k < 13; k++) {
        const stepMs = Math.min(smRemain, FIXED_STEP_MS);
        stepSm({ type: "tick", dtMs: stepMs });
        smRemain -= stepMs;
      }
    }

    if (clk[7] >= 0 && !toyDragActive) {
      clk[7] += dt;
      if (clk[7] >= 280 && clk[8] >= 40 && !toy.present) {
        toyDragActive = true;
        stepSm({ type: "drag_start", propId: m.prop?.id, dtMs: 0 });
      }
    }

    const nextOp = mot[8] + ((mode !== "replace" && mot[7] >= 0 && clk[3] - mot[7] < 1500 ? 0.2 : 1) - mot[8]) * expA(dt, 90);
    if (Math.abs(nextOp - mot[8]) > 0.002) imp(canvas, "opacity", (mot[8] = nextOp) > 0.99 ? "1" : nextOp.toFixed(3));

    clk[2] += dt;
    let snapNow = sm.getSnapshot();
    if (!act.hold && (mode === "replace" || snapNow.state !== "spin_fall" || Math.hypot(at.x - heldPointerX, at.y - heldPointerY) > scale * 4)) {
      heldPointerX = at.x;
      heldPointerY = at.y;
      physics.setTarget(at.x, at.y);
      if (wasHeld) {
        const p = physics.getState();
        const dx = p.targetX - p.x;
        const dy = p.targetY - p.y;
        const gap = Math.hypot(dx, dy) / scale;
        if (gap >= 0.25 && act.speed <= 60 && (snapNow.state === "idle" || snapNow.state === "sit" || snapNow.state === "lie_down")) {
          snapNow = stepSm({
            type: "force_state",
            state: gap > 3 ? "run" : "walk",
            direction: CursorStateMachine.resolveDirection(dx, dy),
            durationMs: 260,
            dtMs: 0,
          });
        }
      }
    }
    if (act.leap) {
      physics.placeAt(act.leap.x, act.leap.y);
      clk[2] = 0;
    }
    for (let k = 0; clk[2] >= FIXED_STEP_MS && k < 4; k++) {
      const phys = physics.step(FIXED_STEP_MS, { width: vw, height: vh, marginPx: Math.max(16, scale * 0.35) });
      rigRenderer.updateSprings(FIXED_STEP_MS, phys.vx, phys.vy);
      clk[2] -= FIXED_STEP_MS;
    }
    clk[2] = Math.min(clk[2], FIXED_STEP_MS);

    const st = snapNow.state;
    const dtSec = dt / 1000;
    const physNow = physics.getState();

    // Distance-coupled continuous stride phase across walk <-> run
    if (isGait(st)) {
      const run = st === "run";
      const spd = physNow.speedPxPerSec;
      const raw = spd / Math.max(1, (run ? 2.55 : 1.4) * scale);
      const cyc = sm.getStateDurationMs() !== null && spd < 5 ? 1.4 : run ? clamp(raw, 1.5, 4.6) : clamp(raw, 0, 3.5);
      mot[0] = (mot[0] + cyc * dtSec) % 1;
    } else {
      const rest = Math.round(mot[0] * 2) * 0.5;
      mot[0] = (((mot[0] + (rest - mot[0]) * expA(dt, 70)) % 1) + 1) % 1;
    }

    // Elastic scroll-roll with upright finish-out past SM's 450ms hold
    if (st !== "roll" && roll[0] === 2) roll[0] = 0;
    else if (st === "roll" && !roll[0]) noteWheel(snapNow.rollDirection * 120);

    if (reducedMotion || act.act || (st !== "roll" && (st !== "idle" || physNow.speedPxPerSec > 180))) {
      roll[0] = roll[3] = roll[5] = roll[6] = roll[8] = 0;
    } else if (roll[0] === 1) {
      roll[1] += dt;
      roll[5] += ((dtSec ? roll[8] / dtSec : 0) - roll[5]) * expA(dt, 140);
      roll[8] = 0;
      const forced = st === "roll" && !snapNow.rollDirection;
      roll[6] = forced ? 0 : Math.max(0, roll[6] - dt);
      const active = forced || roll[6] > 0;
      const rt = clamp((roll[5] - 250) / 4250, 0, 1);
      const tv = forced
        ? 540 * roll[4]
        : active
          ? roll[4] * (414 + 666 * rt * rt * (3 - 2 * rt))
          : (Math.sign(roll[3]) || roll[4]) * Math.max(Math.abs(roll[3]), 1188);
      roll[3] += (tv - roll[3]) * expA(dt, 70);
      const prevP = roll[2] / 360;
      const stepDeg = roll[3] * dtSec;
      roll[2] += stepDeg;
      roll[7] += Math.abs(stepDeg) / 360;
      const up = roll[3] >= 0 ? 0.9 : 0.1;
      if (!active && roll[7] >= 0.6 && Math.floor(prevP - up) !== Math.floor(roll[2] / 360 - up)) {
        roll[0] = st === "roll" ? 2 : 0;
        roll[3] = roll[5] = 0;
        mot[5] -= 3.2;
      }
    }

    if ((st === "wake_up" || st === "stretch") && Math.hypot(physNow.targetX - physNow.x, physNow.targetY - physNow.y) > scale) {
      snapNow = handleSideEffects(sm.cancelWake());
    }

    const visState: SkinState = roll[0] === 1 ? "roll" : snapNow.state === "roll" && roll[0] === 2 ? "idle" : snapNow.state;
    const elapsed = snapNow.stateElapsedMs;
    if (reducedMotion) {
      mot[1] = 1;
      mot[2] = mot[3] = mot[4] = mot[5] = 0;
    } else {
      if (visState !== lastMotionState) {
        if ((lastMotionState === "walk" || lastMotionState === "run") && visState === "idle") mot[5] -= 2.2;
        else if (visState === "wake_up") mot[5] += 3.8;
        clickKickDone = false;
        lastMotionState = visState;
      }
      if (isClick(visState) && elapsed < mot[6]) clickKickDone = false;
      mot[6] = elapsed;
      if (wasLeap && !act.leap) mot[5] -= 3.2;
      wasLeap = Boolean(act.leap);
      if (isClick(visState) && elapsed >= (visState === "both_paws" ? 220 : 133) && !clickKickDone) {
        mot[5] -= visState === "both_paws" ? 4.2 : 2.4;
        clickKickDone = true;
      }
      mot[1] += (1 - mot[1]) * expA(dt, 35);
      const vx = physNow.vx;
      mot[3] += (vx - mot[3]) * expA(dt, 55);
      const targetLean =
        visState === "roll"
          ? 0
          : clamp((visState === "walk" || visState === "run" ? clamp(vx / 450, -1, 1) * 5 : 0) + clamp((vx - mot[3]) * 0.012, -5, 5), -7, 7);
      mot[2] += (targetLean - mot[2]) * expA(dt, 65);
      const sqDt = Math.min(dt, 16.67) / 1000;
      mot[5] += (-676 * mot[4] - 52 * mot[5]) * sqDt;
      mot[4] = clamp(mot[4] + mot[5] * sqDt, -0.18, 0.18);
    }

    renderFrame(snapNow, physNow, visState, vw, vh);
  }

  async function setSkin(skinOrUrl: LoadedSkin | string | Blob | ArrayBuffer): Promise<void> {
    const token = ++skinLoadToken;
    let nextOwns = true;
    try {
      let loaded: LoadedSkin;
      if (typeof skinOrUrl === "object" && skinOrUrl && "manifest" in skinOrUrl) {
        loaded = skinOrUrl as LoadedSkin;
        nextOwns = false;
      } else if ((typeof Blob !== "undefined" && skinOrUrl instanceof Blob) || skinOrUrl instanceof ArrayBuffer) {
        loaded = await loadSkinFromZip(skinOrUrl);
      } else if (typeof skinOrUrl === "string") {
        const trimmed = skinOrUrl.trim();
        const url = /^(https?:|(chrome|moz|safari-web)-extension:|file:)\/\/|^\.{0,2}\/|manifest\.json$/.test(trimmed)
          ? trimmed
          : skinBaseUrl
            ? `${skinBaseUrl.replace(/\/+$/, "")}/${trimmed}`
            : "";
        if (!url) {
          loaded = createFallbackSkin(trimmed);
        } else {
          try {
            loaded = await loadSkinFromUrl(url);
          } catch (err) {
            options.onError?.(toErr(err));
            loaded = createFallbackSkin(trimmed.replace(/\/manifest\.json$/, "").split("/").pop() || "snowball");
          }
        }
      } else {
        throw new Error("skin");
      }

      if (token !== skinLoadToken || destroyed) {
        if (nextOwns) loaded.dispose?.();
        return;
      }

      if (ownsSkin && skin !== loaded) skin.dispose?.();
      skin = loaded;
      ownsSkin = nextOwns;
      applyOffset();
      speechText = null;
      speechUntilMs = 0;

      rigRenderer.setSkin(loaded);
      atlasRenderer.setSkin(loaded);
      soundEngine.setSkin(loaded);
      options.onSkinLoaded?.(loaded);
      emit();
    } catch (err) {
      const error = toErr(err);
      options.onError?.(error);
      throw error;
    } finally {
      if (token === skinLoadToken && !destroyed) {
        skinReady = true;
        syncReplaceCss();
      }
    }
  }

  function setEnabled(next: boolean): void {
    enabled = Boolean(next);
    syncActiveLoop();
    emit();
  }

  function toggle(): boolean {
    setEnabled(!enabled);
    return enabled;
  }

  function getSnapshot(): PetSnapshot {
    const s = sm.getSnapshot();
    const p = physics.getState();
    return {
      ...s,
      rollAngleDeg: roll[0] === 1 ? ((roll[2] % 360) + 360) % 360 : s.rollAngleDeg,
      x: p.x,
      y: p.y,
      pointerX,
      pointerY,
      vx: p.vx,
      vy: p.vy,
      speedPxPerSec: p.speedPxPerSec,
      mode,
      scale,
      volume: soundEngine.getVolume(),
      muted: soundEngine.isMuted(),
      language,
      showBones,
      enabled,
      skinId: skin.id,
      speechText,
      fps: clk[4],
      act: act.act,
      toyPresent: toy.present,
    };
  }

  function initDom(): void {
    pointerX = aimX = Math.round(window.innerWidth * 0.5);
    pointerY = aimY = Math.round(window.innerHeight * 0.5);
    physics.snapTo(pointerX, pointerY);

    if (existingHost) {
      hostEl = existingHost;
    } else {
      hostEl = document.createElement("mycursorpet-layer");
      hostEl.setAttribute("data-mycursorpet-host", "true");
      hostEl.setAttribute("aria-hidden", "true");
      (options.container ?? document.body ?? document.documentElement).appendChild(hostEl);
      ownsHost = true;
    }
    setCss(hostEl, HOST_CSS);
    shadow = hostEl.shadowRoot ?? hostEl.attachShadow({ mode: "open" });
    while (shadow.firstChild) shadow.removeChild(shadow.firstChild);

    const styleEl = document.createElement("style");
    styleEl.textContent = HOST_SHADOW_CSS;
    canvas = document.createElement("canvas");
    canvas.setAttribute("aria-hidden", "true");
    setCss(canvas, "position:absolute;inset:0;width:100%;height:100%;pointer-events:none");
    toyEl = document.createElement("div");
    toyEl.style.cssText = "position:absolute;left:0;top:0;border-radius:50%;pointer-events:auto;touch-action:none;display:none";
    shadow.appendChild(styleEl);
    shadow.appendChild(canvas);
    shadow.appendChild(toyEl);
    ctx = canvas.getContext("2d");

    const resize = () => {
      if (!canvas || !ctx) return;
      const dpr = clamp(window.devicePixelRatio || 1, 1, 3);
      canvas.width = Math.round(Math.max(1, window.innerWidth) * dpr);
      canvas.height = Math.round(Math.max(1, window.innerHeight) * dpr);
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    };
    const listen = (t: EventTarget, types: string, fn: (e: any) => void, opts: AddEventListenerOptions = { passive: true }) => {
      for (const type of types.split(" ")) {
        t.addEventListener(type, fn, opts);
        cleanups.push(() => t.removeEventListener(type, fn, opts));
      }
    };
    resize();

    if (typeof window.matchMedia === "function") {
      const watch = (q: string, fn: (m: boolean, chg: boolean) => void) => {
        const mq = window.matchMedia(q);
        fn(mq.matches, false);
        listen(mq, "change", (e: MediaQueryListEvent) => fn(e.matches, true));
      };
      if (!options.ignoreReducedMotion) {
        watch("(prefers-reduced-motion: reduce)", (m, chg) => {
          reducedMotion = m;
          if (m || chg) sm.step({ type: "set_reduced_motion", enabled: m, dtMs: 0 });
          if (chg) {
            syncActiveLoop();
            emit();
          }
        });
      }
      if (!allowTouch) {
        watch("(pointer: coarse) and (hover: none)", (m, chg) => {
          touchHidden = m;
          if (chg) syncActiveLoop();
        });
      }
    }
    hiddenByVis = Boolean(document.hidden);
    listen(document, "visibilitychange", () => {
      hiddenByVis = Boolean(document.hidden);
      syncActiveLoop();
    });
    listen(window, "resize", resize);

    const skipPtr = (e: PointerEvent | MouseEvent) => !isRunning() || ("pointerType" in e && e.pointerType === "touch" && !allowTouch);
    listen(window, "pointermove", (e: PointerEvent | MouseEvent) => {
      if (skipPtr(e)) return;
      if (clk[7] >= 0) clk[8] += Math.hypot(e.clientX - pointerX, e.clientY - pointerY);
      mot[7] = -1;
      pointerX = e.clientX;
      pointerY = e.clientY;
      if (!hasSeenPointer) {
        hasSeenPointer = true;
        sampledX = e.clientX;
        sampledY = e.clientY;
        physics.snapTo(e.clientX, e.clientY);
        stepSm({ type: "pointer_move", x: e.clientX, y: e.clientY, dtMs: 0 });
      }
    });

    const capPass = { passive: true, capture: true };
    listen(
      window,
      "pointerdown",
      (e: PointerEvent | MouseEvent) => {
        if (skipPtr(e)) return;
        soundEngine.unlock();
        const button = e.button === 2 ? "right" : e.button === 1 ? "middle" : "left";
        if (button === "left") leftDown = true;
        if (e.target === hostEl) {
          if (button === "left") {
            toy.grab();
            try {
              toyEl?.setPointerCapture((e as PointerEvent).pointerId);
            } catch {}
          }
          return;
        }
        if (chasing) return;
        if (button === "left") clk[7] = clk[8] = 0;
        stepSm({ type: "mouse_down", button, dtMs: 0 });
      },
      capPass
    );
    listen(
      window,
      "pointerup pointercancel blur",
      () => {
        leftDown = false;
        clk[7] = -1;
        if (toyDragActive) {
          toyDragActive = false;
          stepSm({ type: "drag_end", dtMs: 0 });
        }
      },
      capPass
    );
    listen(
      window,
      "pointerdown pointerup mousedown mouseup click auxclick dblclick contextmenu",
      (e: Event) => {
        if (e.target !== hostEl) return;
        e.stopPropagation();
        if (e.type !== "pointerdown") e.preventDefault();
        if (e.type === "contextmenu") putToyAway();
      },
      { capture: true }
    );
    listen(window, "wheel", (e: WheelEvent) => {
      if (!isRunning() || chasing) return;
      const snap = stepSm({ type: "wheel", deltaY: e.deltaY, deltaX: e.deltaX, dtMs: 0 });
      if (snap.state === "roll" && e.deltaY) noteWheel(e.deltaY);
    });
    listen(
      window,
      "keydown",
      (e: KeyboardEvent) => {
        mot[7] = clk[3];
        if (options.hotkey !== false && e.ctrlKey && e.altKey && e.shiftKey && (e.code === "KeyP" || e.key?.toLowerCase() === "p")) {
          e.preventDefault();
          toggle();
        }
      },
      { capture: true }
    );
    listen(window, "pagehide", removeReplaceCss);
    listen(window, "pageshow", syncReplaceCss);
    syncActiveLoop();
  }

  if (typeof window !== "undefined") initDom();
  applyOffset();
  if (options.skin) {
    skinReady = false;
    syncReplaceCss();
    void setSkin(options.skin);
  }

  return {
    setSkin,
    setSkinBaseUrl: (url) => {
      skinBaseUrl = url ?? "";
    },
    playAct: (id) => acts.play(id),
    setMode(next) {
      mode = next === "replace" ? "replace" : "companion";
      physics.setMode(mode);
      syncReplaceCss();
      emit();
    },
    setScale(px) {
      scale = Number.isFinite(px) ? clamp(Math.round(px), 24, 256) : 64;
      applyOffset();
      emit();
    },
    setVolume(v) {
      soundEngine.setVolume(v);
      emit();
    },
    setMuted(m) {
      soundEngine.setMuted(m);
      emit();
    },
    setLanguage(l) {
      language = l === "en" ? "en" : "vi";
      emit();
    },
    setShowBones(s) {
      showBones = Boolean(s);
      emit();
    },
    setEnabled,
    toggle,
    setPropState: (prop) => {
      propState = prop ? { ...prop } : null;
    },
    toggleToy() {
      if (toy.present || !isRunning()) putToyAway();
      else {
        toy.toss(pointerX, pointerY);
        hasSeenPointer = true;
        emit();
      }
      return toy.present;
    },
    triggerState(state, opts: TriggerStateOptions = {}) {
      if (destroyed) return;
      soundEngine.unlock();
      const { direction, durationMs, volume, speechText: sp, propId, respectPriority } = opts;
      let ev: StateMachineEvent = { type: "force_state", state, direction, durationMs, dtMs: 0 };
      if (respectPriority) {
        ev =
          state === "voice"
            ? { type: "voice_trigger", volume: volume ?? (soundEngine.isMuted() ? 0 : soundEngine.getVolume()), dtMs: 0 }
            : state === "loading"
              ? { type: "loading_start", durationMs, dtMs: 0 }
              : state === "drag_toy"
                ? { type: "drag_start", propId, dtMs: 0 }
                : isClick(state)
                  ? { type: "mouse_down", button: state === "left_paw" ? "left" : state === "right_paw" ? "right" : "middle", dtMs: 0 }
                  : state === "roll"
                    ? { type: "wheel", deltaY: 60, dtMs: 16 }
                    : ev;
      }
      const snap = stepSm(ev, sp, volume);
      if (snap.state === "roll") noteWheel(ev.type === "wheel" ? ev.deltaY : 0);
      emit();
    },
    dispatchEvent(event) {
      const snap = stepSm(event);
      if (event.type === "wheel" && snap.state === "roll" && event.deltaY) noteWheel(event.deltaY);
      return getSnapshot();
    },
    getSkin: () => skin,
    getSnapshot,
    onStateChange(cb) {
      listeners.add(cb);
      return () => {
        listeners.delete(cb);
      };
    },
    destroy() {
      if (destroyed) return;
      destroyed = true;
      stopRaf();
      removeReplaceCss();
      for (const fn of cleanups) {
        try {
          fn();
        } catch {}
      }
      cleanups = [];
      soundEngine.destroy();
      if (ownsSkin) skin.dispose?.();
      listeners.clear();
      if (ownsHost && hostEl?.parentNode) hostEl.parentNode.removeChild(hostEl);
      else if (shadow) while (shadow.firstChild) shadow.removeChild(shadow.firstChild);
      hostEl = shadow = canvas = ctx = toyEl = null;
    },
  };
}
