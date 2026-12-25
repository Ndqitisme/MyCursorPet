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
import { createFallbackSkin, loadSkinFromUrl, loadSkinFromZip } from "../loader/skin-loader.js";
import { CANONICAL_DIRECTION_MAP } from "../types.js";
import type {
  ActClip,
  ActId,
  CursorMode,
  CursorPetController,
  CursorPetOptions,
  LanguageCode,
  LoadedSkin,
  PetSnapshot,
  Point2D,
  PropRenderState,
  Direction8,
  SkinState,
  StateMachineEvent,
  StateSnapshot,
  TriggerStateOptions,
} from "../types.js";

const REPLACE_STYLE_ID = "mycursorpet-replace-cursor-style";
const REPLACE_HTML_CLASS = "mycursorpet-replace-active";
/** Pointer motion is reported once it spans SAMPLE_MIN_MS and SAMPLE_MIN_PX, or SAMPLE_MAX_MS at the latest. */
const SAMPLE_MIN_MS = 32;
const SAMPLE_MAX_MS = 100;
const SAMPLE_MIN_PX = 4;

/** After a short rest the idle pet turns, one view at a time, until its face is visible. */
function turnTowardViewer(direction: Direction8, idleMs: number): Direction8 {
  const steps = Math.floor((idleMs - 350) / 90) + 1;
  const ring: Direction8[] = ["S", "SW", "W", "NW", "N", "NE", "E", "SE"];
  const i = ring.indexOf(direction);
  const away = i > 4 ? 8 - i : i;
  if (steps <= 0 || away <= 1) return direction;
  const now = Math.max(1, away - steps);
  return ring[i > 4 ? 8 - now : now];
}

/** Pet speed at which each gait plays at its authored fps. */
const GAIT_REF_PX_PER_SEC: Partial<Record<SkinState, number>> = { walk: 220, drag_toy: 220, run: 900 };
const FIXED_STEP_MS = 1000 / 60;

const REPLACE_CURSOR_CSS = `
html.${REPLACE_HTML_CLASS},
html.${REPLACE_HTML_CLASS} body,
html.${REPLACE_HTML_CLASS} *,
html.${REPLACE_HTML_CLASS} *::before,
html.${REPLACE_HTML_CLASS} *::after,
html.${REPLACE_HTML_CLASS} a,
html.${REPLACE_HTML_CLASS} button,
html.${REPLACE_HTML_CLASS} input,
html.${REPLACE_HTML_CLASS} select,
html.${REPLACE_HTML_CLASS} textarea,
html.${REPLACE_HTML_CLASS} [role="button"] {
  cursor: none !important;
}
${[":fullscreen", ":modal", ":popover-open"]
  // The top layer covers the pet, so the real pointer has to come back there. One rule per
  // selector: a browser that does not know one of them drops only that rule.
  .map((s) => `html.${REPLACE_HTML_CLASS} body ${s}, html.${REPLACE_HTML_CLASS} body ${s} * { cursor: revert !important; }`)
  .join("\n")}
`;

const HOST_SHADOW_CSS = `
:host {
  all: initial !important;
  pointer-events: none !important;
  position: fixed !important;
  inset: 0 !important;
  top: 0 !important;
  left: 0 !important;
  width: 100vw !important;
  height: 100vh !important;
  z-index: 2147483647 !important;
  overflow: hidden !important;
  contain: layout style paint !important;
  background: transparent !important;
  border: 0 !important;
  margin: 0 !important;
  padding: 0 !important;
  display: block !important;
  user-select: none !important;
  -webkit-user-select: none !important;
}
:host([hidden]),
:host([data-disabled="true"]) {
  display: none !important;
}
canvas {
  all: initial !important;
  pointer-events: none !important;
  display: block !important;
  position: absolute !important;
  inset: 0 !important;
  width: 100% !important;
  height: 100% !important;
  background: transparent !important;
  border: 0 !important;
  margin: 0 !important;
  padding: 0 !important;
}
`;

function applyInlineHostGuard(el: HTMLElement): void {
  el.style.setProperty("pointer-events", "none", "important");
  el.style.setProperty("position", "fixed", "important");
  el.style.setProperty("inset", "0", "important");
  el.style.setProperty("width", "100vw", "important");
  el.style.setProperty("height", "100vh", "important");
  el.style.setProperty("z-index", "2147483647", "important");
  el.style.setProperty("overflow", "hidden", "important");
  el.style.setProperty("background", "transparent", "important");
  el.style.setProperty("border", "0", "important");
  el.style.setProperty("margin", "0", "important");
  el.style.setProperty("padding", "0", "important");
}

function isLoadedSkinObject(val: unknown): val is LoadedSkin {
  return Boolean(
    val &&
      typeof val === "object" &&
      "manifest" in val &&
      typeof (val as LoadedSkin).id === "string"
  );
}

function isTouchOnlyDevice(): boolean {
  if (typeof window === "undefined" || typeof window.matchMedia !== "function") return false;
  try {
    return window.matchMedia("(pointer: coarse) and (hover: none)").matches;
  } catch {
    return false;
  }
}

class CursorPetRuntime implements CursorPetController {
  private hostEl: HTMLElement | null = null;
  private ownsHost = false;
  private shadow: ShadowRoot | null = null;
  private canvas: HTMLCanvasElement | null = null;
  private ctx: CanvasRenderingContext2D | null = null;

  private sm = new CursorStateMachine();
  private physics: FollowerPhysics;
  /** Step clock for walk/run/drag_toy: runs faster or slower with the pet's real speed. */
  private gaitMs = 0;
  /** Pointer motion not yet reported to the state machine, and the time it covers. */
  private sampledX = 0;
  private sampledY = 0;
  private sampleMs = 0;
  private heldPointerX = 0;
  private heldPointerY = 0;
  /** Continuous roll: the state machine restarts its clock and jumps its angle on every wheel event. */
  private rollMs = 0;
  private rollVisualDeg = 0;
  private rollTargetDeg = 0;
  private rollLastDeg = 0;
  /** Left button held and moving: pushes the toy, as on the desktop apps. */
  private heldMs = -1;
  private heldDistPx = 0;
  private toyDragActive = false;
  /** Fades while the user types; -1 = pointer moved since the last key. */
  private typedAtMs = -1;
  private opacity = 1;
  /** False until the requested skin is in, so no stand-in animal flashes first. */
  private skinReady = true;
  private replaceSheet: CSSStyleSheet | null = null;
  private acts = new ActDirector();
  private act: ActOutput = { act: null, actMs: 0, started: false, speed: 0, hold: false, leap: null };
  private rigRenderer = new Rig25DRenderer();
  private atlasRenderer = new AtlasRenderer();
  private soundEngine: SoundEngine;

  private skin: LoadedSkin;
  private ownsCurrentSkin = true;
  private skinBaseUrl: string;
  private skinLoadToken = 0;

  private mode: CursorMode;
  private scale: number;
  private language: LanguageCode;
  private showBones: boolean;
  private enabled: boolean;
  private allowTouch: boolean;
  private ignoreReducedMotion: boolean;
  private hotkeyEnabled: boolean;
  private companionOffsetOverride?: Point2D;

  private reducedMotionActive = false;
  private touchHidden = false;
  private hiddenByVisibility = false;
  private destroyed = false;

  private pointerX = 160;
  private pointerY = 160;
  private hasSeenPointer = false;

  private rafId: number | null = null;
  private lastFrameMs = 0;
  private smClockMs = 0;
  private smClockReady = false;
  private physicsAccumulatorMs = 0;
  private elapsedClockMs = 0;
  private fps = 60;
  private fpsAccumMs = 0;
  private fpsFrames = 0;

  private speechText: string | null = null;
  private speechUntilMs = 0;
  private speechIndex = 0;
  private propState: PropRenderState | null = null;

  private lastNotifiedState: SkinState = "idle";
  private lastNotifiedDirection = "S";
  private listeners: Set<(snapshot: PetSnapshot) => void> = new Set();
  private cleanups: Array<() => void> = [];

  private onSkinLoaded?: (skin: LoadedSkin) => void;
  private onError?: (error: Error) => void;

  constructor(options: CursorPetOptions = {}, existingHost?: HTMLElement) {
    this.skinBaseUrl = options.skinBaseUrl ?? "";
    this.mode = options.mode ?? "companion";
    this.scale = this.clampScale(options.scale ?? 64);
    this.language = options.language ?? "vi";
    this.showBones = Boolean(options.showBones);
    this.enabled = options.enabled !== false;
    this.allowTouch = Boolean(options.allowTouch);
    this.ignoreReducedMotion = Boolean(options.ignoreReducedMotion);
    this.hotkeyEnabled = options.hotkey !== false;
    this.companionOffsetOverride = options.companionOffsetPx;
    this.onSkinLoaded = options.onSkinLoaded;
    this.onError = options.onError;

    if (options.onStateChange) {
      this.listeners.add(options.onStateChange);
    }

    const initialId = typeof options.skin === "string" && !options.skin.includes("/")
      ? options.skin
      : "snowball";
    this.skin = createFallbackSkin(initialId);

    this.physics = new FollowerPhysics({
      mode: this.mode,
      companionOffsetPx:
        this.companionOffsetOverride ?? this.skin.manifest.companionOffsetPx ?? { x: 28, y: 24 },
    });
    this.soundEngine = new SoundEngine({
      volume: options.volume ?? 0.75,
      muted: Boolean(options.muted),
      preset: this.skin.manifest.soundSynthPreset ?? "bunny",
    });

    this.rigRenderer.setSkin(this.skin);
    this.atlasRenderer.setSkin(this.skin);
    this.soundEngine.setSkin(this.skin);

    if (typeof window !== "undefined") {
      this.pointerX = Math.round(window.innerWidth * 0.5);
      this.pointerY = Math.round(window.innerHeight * 0.5);
      this.physics.snapTo(this.pointerX, this.pointerY);
      this.mount(options.container, existingHost);
      this.setupGuardsAndEvents();
      this.syncActiveLoop();
    }

    this.applyCompanionOffset();
    if (options.skin) {
      this.skinReady = false;
      this.syncReplaceCursorStyle();
      void this.setSkin(options.skin);
    }
  }

  /** The manifest offset is authored for a 64px pet and grows with it; an explicit option is used as given. */
  private applyCompanionOffset(): void {
    const o = this.skin.manifest.companionOffsetPx ?? { x: 28, y: 24 };
    const k = this.scale / 64;
    this.physics.setCompanionOffset(this.companionOffsetOverride ?? { x: o.x * k, y: o.y * k });
    this.physics.setTarget(this.pointerX, this.pointerY);
  }

  private markSkinReady(): void {
    this.skinReady = true;
    this.syncReplaceCursorStyle();
  }

  private endToyDrag(): void {
    this.heldMs = -1;
    if (!this.toyDragActive) return;
    this.toyDragActive = false;
    this.handleTransitionSideEffects(this.sm.step({ type: "drag_end", dtMs: 0 }));
  }

  private clampScale(px: number): number {
    if (!Number.isFinite(px)) return 64;
    return Math.max(24, Math.min(256, Math.round(px)));
  }

  private mount(container?: HTMLElement, existingHost?: HTMLElement): void {
    if (typeof document === "undefined") return;

    if (existingHost) {
      this.hostEl = existingHost;
      this.ownsHost = false;
    } else {
      const host = document.createElement("mycursorpet-layer");
      host.setAttribute("data-mycursorpet-host", "true");
      host.setAttribute("aria-hidden", "true");
      const target = container ?? document.body ?? document.documentElement;
      target.appendChild(host);
      this.hostEl = host;
      this.ownsHost = true;
    }

    applyInlineHostGuard(this.hostEl);
    this.shadow = this.hostEl.shadowRoot ?? this.hostEl.attachShadow({ mode: "open" });

    // Clear any stale shadow nodes when reusing a custom element
    while (this.shadow.firstChild) {
      this.shadow.removeChild(this.shadow.firstChild);
    }

    const styleEl = document.createElement("style");
    styleEl.textContent = HOST_SHADOW_CSS;

    const canvas = document.createElement("canvas");
    canvas.setAttribute("aria-hidden", "true");
    // Set through CSSOM as well: a strict page CSP blocks the <style> element above.
    for (const [k, v] of [["position", "absolute"], ["inset", "0"], ["width", "100%"], ["height", "100%"], ["pointer-events", "none"]]) {
      canvas.style?.setProperty(k, v, "important");
    }

    this.shadow.appendChild(styleEl);
    this.shadow.appendChild(canvas);

    this.canvas = canvas;
    this.ctx = canvas.getContext("2d");
    this.resizeCanvas();
  }

  private resizeCanvas(): void {
    if (!this.canvas || !this.ctx || typeof window === "undefined") return;
    const dpr = Math.min(3, Math.max(1, window.devicePixelRatio || 1));
    const vw = Math.max(1, window.innerWidth);
    const vh = Math.max(1, window.innerHeight);
    this.canvas.width = Math.round(vw * dpr);
    this.canvas.height = Math.round(vh * dpr);
    this.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  }

  private setupGuardsAndEvents(): void {
    if (typeof window === "undefined" || typeof document === "undefined") return;

    // 1. Reduced motion guard
    if (!this.ignoreReducedMotion && typeof window.matchMedia === "function") {
      const rmMq = window.matchMedia("(prefers-reduced-motion: reduce)");
      this.reducedMotionActive = rmMq.matches;
      if (this.reducedMotionActive) {
        this.sm.step({ type: "set_reduced_motion", enabled: true, dtMs: 0 });
      }
      const onRmChange = (e: MediaQueryListEvent) => {
        this.reducedMotionActive = e.matches;
        this.sm.step({ type: "set_reduced_motion", enabled: e.matches, dtMs: 0 });
        this.syncReplaceCursorStyle();
        this.syncActiveLoop();
        this.emitSnapshot(true);
      };
      rmMq.addEventListener?.("change", onRmChange);
      this.cleanups.push(() => rmMq.removeEventListener?.("change", onRmChange));
    }

    // 2. Touch-only coarse pointer guard
    if (!this.allowTouch) {
      this.touchHidden = isTouchOnlyDevice();
      if (typeof window.matchMedia === "function") {
        const touchMq = window.matchMedia("(pointer: coarse) and (hover: none)");
        const onTouchChange = (e: MediaQueryListEvent) => {
          this.touchHidden = e.matches;
          this.syncReplaceCursorStyle();
          this.syncActiveLoop();
        };
        touchMq.addEventListener?.("change", onTouchChange);
        this.cleanups.push(() => touchMq.removeEventListener?.("change", onTouchChange));
      }
    }

    // 3. Document visibility pause
    this.hiddenByVisibility = Boolean(document.hidden);
    const onVisChange = () => {
      this.hiddenByVisibility = Boolean(document.hidden);
      this.syncActiveLoop();
    };
    document.addEventListener("visibilitychange", onVisChange);
    this.cleanups.push(() => document.removeEventListener("visibilitychange", onVisChange));

    // 4. Resize HiDPI sync
    const onResize = () => this.resizeCanvas();
    window.addEventListener("resize", onResize, { passive: true });
    this.cleanups.push(() => window.removeEventListener("resize", onResize));

    // 5. Pointer tracking (only records the position; advanceStateMachine() samples it)
    const onPointerMove = (e: PointerEvent | MouseEvent) => {
      if (!this.isRunning()) return;
      if ("pointerType" in e && e.pointerType === "touch" && !this.allowTouch) return;
      if (this.heldMs >= 0) this.heldDistPx += Math.hypot(e.clientX - this.pointerX, e.clientY - this.pointerY);
      this.typedAtMs = -1;
      this.pointerX = e.clientX;
      this.pointerY = e.clientY;
      if (!this.hasSeenPointer) {
        this.hasSeenPointer = true;
        this.sampledX = e.clientX;
        this.sampledY = e.clientY;
        this.physics.snapTo(e.clientX, e.clientY);
        this.handleTransitionSideEffects(this.sm.step({ type: "pointer_move", x: e.clientX, y: e.clientY, dtMs: 0 }));
      }
    };
    window.addEventListener("pointermove", onPointerMove, { passive: true });
    this.cleanups.push(() => window.removeEventListener("pointermove", onPointerMove));

    // 6. Mouse buttons -> left_paw / right_paw / both_paws (dtMs: 0 — never advances clock)
    const onPointerDown = (e: PointerEvent | MouseEvent) => {
      if (!this.isRunning()) return;
      if ("pointerType" in e && e.pointerType === "touch" && !this.allowTouch) return;
      this.soundEngine.unlock();
      const button = e.button === 2 ? "right" : e.button === 1 ? "middle" : "left";
      if (button === "left") {
        this.heldMs = 0;
        this.heldDistPx = 0;
      }
      const snap = this.sm.step({ type: "mouse_down", button, dtMs: 0 });
      this.handleTransitionSideEffects(snap);
    };
    const onRelease = () => this.endToyDrag();
    // Capture phase, so a page that stops propagation cannot hide the press or the release.
    const press = { passive: true, capture: true };
    window.addEventListener("pointerdown", onPointerDown, press);
    for (const type of ["pointerup", "pointercancel", "blur"]) window.addEventListener(type, onRelease, press);
    this.cleanups.push(() => {
      window.removeEventListener("pointerdown", onPointerDown, press);
      for (const type of ["pointerup", "pointercancel", "blur"]) window.removeEventListener(type, onRelease, press);
    });

    // 7. Wheel -> roll (dtMs: 0 — never double-counts clock; rollSpeed uses minDtMsForSpeed=16)
    const onWheel = (e: WheelEvent) => {
      if (!this.isRunning()) return;
      const snap = this.sm.step({
        type: "wheel",
        deltaY: e.deltaY,
        deltaX: e.deltaX,
        dtMs: 0,
      });
      this.handleTransitionSideEffects(snap);
    };
    window.addEventListener("wheel", onWheel, { passive: true });
    this.cleanups.push(() => window.removeEventListener("wheel", onWheel));

    // Typing fades the pet. Only the fact that a key went down is used, never which key.
    const onTyping = () => {
      this.typedAtMs = this.elapsedClockMs;
    };
    window.addEventListener("keydown", onTyping, { passive: true, capture: true });
    this.cleanups.push(() => window.removeEventListener("keydown", onTyping, { capture: true }));

    // 8. Global emergency hotkey Ctrl+Alt+Shift+P
    if (this.hotkeyEnabled) {
      const onKeyDown = (e: KeyboardEvent) => {
        if (
          e.ctrlKey &&
          e.altKey &&
          e.shiftKey &&
          (e.code === "KeyP" || e.key === "P" || e.key === "p")
        ) {
          e.preventDefault();
          this.toggle();
        }
      };
      window.addEventListener("keydown", onKeyDown, { capture: true });
      this.cleanups.push(() => window.removeEventListener("keydown", onKeyDown, { capture: true }));
    }

    // 9. Restore native cursor unconditionally on page exit
    // (not beforeunload: the user can cancel that one and stay on the page)
    const restoreCursor = () => this.removeReplaceCursorStyle();
    const rehideCursor = () => this.syncReplaceCursorStyle();
    window.addEventListener("pagehide", restoreCursor);
    window.addEventListener("pageshow", rehideCursor);
    this.cleanups.push(() => {
      window.removeEventListener("pagehide", restoreCursor);
      window.removeEventListener("pageshow", rehideCursor);
    });
  }

  private isRunning(): boolean {
    return (
      !this.destroyed &&
      this.enabled &&
      !this.reducedMotionActive &&
      !this.touchHidden &&
      !this.hiddenByVisibility
    );
  }

  private syncReplaceCursorStyle(): void {
    if (typeof document === "undefined") return;
    const shouldHideCursor =
      this.mode === "replace" &&
      this.enabled &&
      this.skinReady &&
      !this.destroyed &&
      !this.reducedMotionActive &&
      !this.touchHidden;

    if (shouldHideCursor) {
      document.documentElement?.classList?.add(REPLACE_HTML_CLASS);
      if (!document.getElementById(REPLACE_STYLE_ID)) {
        const s = document.createElement("style");
        s.id = REPLACE_STYLE_ID;
        s.textContent = REPLACE_CURSOR_CSS;
        (document.head ?? document.documentElement).appendChild(s);
        if (s.sheet === null && typeof CSSStyleSheet === "function" && document.adoptedStyleSheets) {
          // A strict page CSP blocked the element; a constructed sheet is not subject to it.
          this.replaceSheet = new CSSStyleSheet();
          this.replaceSheet.replaceSync(REPLACE_CURSOR_CSS);
          document.adoptedStyleSheets = [...document.adoptedStyleSheets, this.replaceSheet];
        }
      }
    } else {
      this.removeReplaceCursorStyle();
    }
  }

  private removeReplaceCursorStyle(): void {
    if (typeof document === "undefined") return;
    document.documentElement?.classList?.remove(REPLACE_HTML_CLASS);
    const existing = document.getElementById(REPLACE_STYLE_ID);
    if (existing && existing.parentNode) {
      existing.parentNode.removeChild(existing);
    }
    if (this.replaceSheet) {
      document.adoptedStyleSheets = document.adoptedStyleSheets.filter((s) => s !== this.replaceSheet);
      this.replaceSheet = null;
    }
  }

  private syncActiveLoop(): void {
    this.syncReplaceCursorStyle();
    if (this.hostEl) {
      const visible = !this.destroyed && this.enabled && !this.reducedMotionActive && !this.touchHidden;
      if (visible) {
        this.hostEl.removeAttribute?.("hidden");
        this.hostEl.removeAttribute?.("data-disabled");
        this.hostEl.style.setProperty("display", "block", "important");
      } else {
        this.hostEl.setAttribute("hidden", "");
        this.hostEl.setAttribute("data-disabled", "true");
        this.hostEl.style.setProperty("display", "none", "important");
      }
    }

    if (this.isRunning()) {
      if (this.rafId === null && typeof requestAnimationFrame === "function") {
        const now = performance.now();
        this.lastFrameMs = now;
        this.smClockMs = now;
        this.smClockReady = true;
        this.physicsAccumulatorMs = 0;
        const loop = (frameNow: number) => {
          if (!this.isRunning()) {
            this.rafId = null;
            return;
          }
          // Requested first: an error in one frame must not stop the loop for good.
          this.rafId = requestAnimationFrame(loop);
          this.onAnimationFrame(frameNow);
        };
        this.rafId = requestAnimationFrame(loop);
      }
    } else {
      if (this.rafId !== null && typeof cancelAnimationFrame === "function") {
        cancelAnimationFrame(this.rafId);
        this.rafId = null;
      }
      this.smClockReady = false;
      this.clearCanvas();
    }
  }

  private clearCanvas(): void {
    if (!this.ctx || !this.canvas || typeof window === "undefined") return;
    this.ctx.clearRect(0, 0, window.innerWidth, window.innerHeight);
  }

  private onAnimationFrame(now: number): void {
    const frameDt = Math.max(0, Math.min(100, now - this.lastFrameMs));
    this.lastFrameMs = now;
    this.elapsedClockMs += frameDt;

    // A page that replaces <body> (Turbo and similar) drops the host: put it back.
    if (this.ownsHost && this.hostEl && this.hostEl.isConnected === false && document.body) {
      document.body.appendChild(this.hostEl);
    }

    // Smooth FPS counter
    this.fpsAccumMs += frameDt;
    this.fpsFrames++;
    if (this.fpsAccumMs >= 500) {
      this.fps = Math.round((this.fpsFrames * 1000) / this.fpsAccumMs);
      this.fpsAccumMs = 0;
      this.fpsFrames = 0;
    }

    const wasHeld = this.act.hold;
    this.act = this.updateActs(frameDt);
    if (this.act.hold) {
      // The pointer is reaching over to the pet: it stays, and the machine sees no motion.
      this.sampledX = this.pointerX;
      this.sampledY = this.pointerY;
      this.sm.syncPointer(this.pointerX, this.pointerY);
    }

    // Advance state machine ONLY by remaining time not yet consumed by pointermove (single 1x clock!)
    if (!this.smClockReady) {
      this.smClockMs = now;
      this.smClockReady = true;
    } else {
      let smRemain = Math.max(0, Math.min(100, now - this.smClockMs));
      this.smClockMs = now;
      let tickSteps = 0;
      this.sampleMs += smRemain;
      const moved = Math.hypot(this.pointerX - this.sampledX, this.pointerY - this.sampledY);
      if (this.hasSeenPointer && moved > 0) {
        // One event per frame gives false speed spikes on fast displays and hides slow motion,
        // so motion is reported over a span long enough to measure.
        smRemain = 0;
        if (this.sampleMs >= SAMPLE_MAX_MS || (this.sampleMs >= SAMPLE_MIN_MS && moved >= SAMPLE_MIN_PX)) {
          const snap = this.sm.step({ type: "pointer_move", x: this.pointerX, y: this.pointerY, dtMs: this.sampleMs });
          this.sampledX = this.pointerX;
          this.sampledY = this.pointerY;
          this.sampleMs = 0;
          this.handleTransitionSideEffects(snap);
        }
      } else {
        smRemain = this.sampleMs;
        this.sampleMs = 0;
      }
      while (smRemain > 0.001 && tickSteps < 13) {
        const stepMs = Math.min(smRemain, FIXED_STEP_MS);
        const snap = this.sm.step({ type: "tick", dtMs: stepMs });
        this.handleTransitionSideEffects(snap);
        smRemain -= stepMs;
        tickSteps++;
      }
    }

    if (this.heldMs >= 0 && !this.toyDragActive) {
      this.heldMs += frameDt;
      if (this.heldMs >= 280 && this.heldDistPx >= 40) {
        this.toyDragActive = true;
        this.handleTransitionSideEffects(
          this.sm.step({ type: "drag_start", propId: this.skin.manifest.prop?.id, dtMs: 0 })
        );
      }
    }

    const typing = this.mode !== "replace" && this.typedAtMs >= 0 && this.elapsedClockMs - this.typedAtMs < 1500;
    const opacity = this.opacity + ((typing ? 0.2 : 1) - this.opacity) * (1 - Math.exp(-frameDt / 90));
    if (Math.abs(opacity - this.opacity) > 0.002) {
      this.opacity = opacity;
      this.canvas?.style?.setProperty("opacity", opacity > 0.99 ? "1" : opacity.toFixed(3), "important");
    }

    // Integrate visual follower physics & secondary ear/tail springs at fixed 60Hz substeps
    this.physicsAccumulatorMs += frameDt;
    let substeps = 0;
    const vw = typeof window !== "undefined" ? window.innerWidth : 1280;
    const vh = typeof window !== "undefined" ? window.innerHeight : 720;

    const smState = this.sm.getSnapshot().state;
    const gapX = this.pointerX - this.heldPointerX;
    const gapY = this.pointerY - this.heldPointerY;
    // A dizzy pet stays where it fell unless the pointer has gone far away.
    if (!this.act.hold && (this.mode === "replace" || smState !== "spin_fall" || Math.hypot(gapX, gapY) > this.scale * 4)) {
      this.heldPointerX = this.pointerX;
      this.heldPointerY = this.pointerY;
      this.physics.setTarget(this.pointerX, this.pointerY);
      if (wasHeld) this.stepAfterHold();
    }

    if (this.act.leap) {
      this.physics.placeAt(this.act.leap.x, this.act.leap.y);
      this.physicsAccumulatorMs = 0;
    }

    while (this.physicsAccumulatorMs >= FIXED_STEP_MS && substeps < 4) {
      const phys = this.physics.step(FIXED_STEP_MS, {
        width: vw,
        height: vh,
        marginPx: Math.max(16, this.scale * 0.35),
      });
      this.rigRenderer.updateSprings(FIXED_STEP_MS, phys.vx, phys.vy);
      this.physicsAccumulatorMs -= FIXED_STEP_MS;
      substeps++;
    }
    // Time lost to a slow stretch is dropped, not replayed at high speed afterwards.
    this.physicsAccumulatorMs = Math.min(this.physicsAccumulatorMs, FIXED_STEP_MS);

    const gaitRef = GAIT_REF_PX_PER_SEC[this.sm.getSnapshot().state];
    if (gaitRef) {
      const rate = this.physics.getState().speedPxPerSec / gaitRef;
      this.gaitMs += frameDt * Math.max(0.6, Math.min(1.7, rate));
    } else {
      this.gaitMs = 0;
    }

    const snapNow = this.sm.getSnapshot();
    if (snapNow.state === "roll") {
      this.rollMs += frameDt;
      // The machine's angle wraps at 360: unwrap it along the wheel's own direction.
      const turned = (((snapNow.rollAngleDeg - this.rollLastDeg) % 360) + 360) % 360;
      this.rollTargetDeg += snapNow.rollDirection < 0 && turned > 0 ? turned - 360 : turned;
      this.rollLastDeg = snapNow.rollAngleDeg;
      this.rollVisualDeg += (this.rollTargetDeg - this.rollVisualDeg) * (1 - Math.exp(-frameDt / 70));
    } else {
      this.rollMs = 0;
      this.rollVisualDeg = this.rollTargetDeg = this.rollLastDeg = snapNow.rollAngleDeg;
    }

    // Waking up and stretching give way as soon as the pointer leaves the pet behind.
    if (snapNow.state === "wake_up" || snapNow.state === "stretch") {
      const p = this.physics.getState();
      if (Math.hypot(p.targetX - p.x, p.targetY - p.y) > this.scale) {
        this.handleTransitionSideEffects(this.sm.step({ type: "force_state", state: "idle", dtMs: 0 }));
      }
    }

    this.renderFrame();
  }

  /** Length of each extra movement the current skin really has. */
  private actDurations(): Partial<Record<ActId, number>> {
    const out: Partial<Record<ActId, number>> = {};
    for (const [id, clip] of Object.entries(this.skin.manifest.acts?.clips ?? {}) as [ActId, ActClip][]) {
      if (this.skin.acts?.frames[id]?.S?.length && clip.fps > 0) out[id] = (clip.frameCount / clip.fps) * 1000;
    }
    return out;
  }

  private updateActs(dtMs: number): ActOutput {
    const p = this.physics.getState();
    const s = this.sm.getSnapshot();
    const out = this.acts.update(
      {
        dtMs, state: s.state, stateElapsedMs: s.stateElapsedMs, companion: this.mode === "companion", size: this.scale,
        pointerX: this.pointerX, pointerY: this.pointerY, petX: p.x, petY: p.y, petVx: p.vx, petVy: p.vy, targetX: p.targetX, targetY: p.targetY,
      },
      this.actDurations()
    );
    if (out.started) {
      const cue = this.skin.manifest.acts?.clips[out.act!]?.sound;
      if (cue) this.soundEngine.play(cue);
    }
    if (out.act !== this.act.act) this.emitSnapshot(false);
    return out;
  }

  /** Let go after a hold with the pointer barely moving: the pet walks over instead of sliding. */
  private stepAfterHold(): void {
    const p = this.physics.getState();
    const dx = p.targetX - p.x;
    const dy = p.targetY - p.y;
    const gap = Math.hypot(dx, dy) / this.scale;
    const { state } = this.sm.getSnapshot();
    if (gap < 0.25 || this.act.speed > 60 || (state !== "idle" && state !== "sit" && state !== "lie_down")) return;
    this.handleTransitionSideEffects(
      this.sm.step({
        type: "force_state", state: gap > 3 ? "run" : "walk", direction: CursorStateMachine.resolveDirection(dx, dy), durationMs: 260, dtMs: 0,
      })
    );
  }

  private handleTransitionSideEffects(snap: StateSnapshot, customSpeech?: string): void {
    if (snap.sound) {
      this.soundEngine.play(snap.sound);
    }

    if (snap.effect === "speech_bubble" || customSpeech) {
      const lines =
        this.skin.manifest.stateSpeechLines?.[snap.state]?.[this.language] ??
        this.skin.manifest.speechLines?.[this.language] ??
        this.skin.manifest.speechLines?.en ?? ["!"];
      const chosen = customSpeech ?? lines[this.speechIndex % lines.length];
      if (!customSpeech) this.speechIndex++;
      this.speechText = chosen;
      this.speechUntilMs = this.elapsedClockMs + Math.max(700, this.sm.getStateDurationMs() ?? 900);
    }

    if (snap.state !== this.lastNotifiedState || snap.direction !== this.lastNotifiedDirection) {
      this.lastNotifiedState = snap.state;
      this.lastNotifiedDirection = snap.direction;
      this.emitSnapshot(false);
    }
  }

  private emitSnapshot(force: boolean): void {
    if (!force && this.listeners.size === 0) return;
    const snap = this.getSnapshot();
    for (const cb of this.listeners) {
      try {
        cb(snap);
      } catch {
        // Isolate consumer callback errors
      }
    }
  }

  private renderFrame(): void {
    if (!this.ctx || typeof window === "undefined") return;
    const ctx = this.ctx;
    const vw = window.innerWidth;
    const vh = window.innerHeight;
    ctx.clearRect(0, 0, vw, vh);
    if (!this.skinReady) return;

    const smSnap = this.sm.getSnapshot();
    const phys = this.physics.getState();
    if (smSnap.state === "idle") {
      smSnap.direction = turnTowardViewer(smSnap.direction, smSnap.stateElapsedMs);
      smSnap.flipX = CANONICAL_DIRECTION_MAP[smSnap.direction].flipX;
    } else if (smSnap.state === "roll") {
      smSnap.rollAngleDeg = this.rollVisualDeg;
      smSnap.stateElapsedMs = this.rollMs;
    }

    const manifest = this.skin.manifest;
    const { act, actMs, leap } = this.act;
    const clip = act ? manifest.acts?.clips[act] : undefined;
    if (clip) {
      smSnap.effect = clip.effect ?? "none";
      smSnap.stateElapsedMs = actMs;
      if (leap && Math.hypot(leap.dx, leap.dy) > 4) smSnap.direction = CursorStateMachine.resolveDirection(leap.dx, leap.dy);
      smSnap.flipX = CANONICAL_DIRECTION_MAP[smSnap.direction].flipX;
    }
    const animSpec = clip ?? manifest?.animations?.[smSnap.state];
    if (animSpec && animSpec.directional === false) {
      smSnap.direction = "S";
      smSnap.flipX = false;
    }

    // Render external/dragged prop if set
    if (this.propState && this.propState.visible !== false) {
      this.atlasRenderer.renderProp(
        ctx,
        this.skin.propImage,
        this.propState.x,
        this.propState.y,
        this.propState.size ?? manifest?.prop?.displaySizePx ?? 36,
        this.propState.angleRad ?? 0,
        manifest?.prop?.id ?? "carrot"
      );
    }

    const anchorY = manifest?.hotspotAnchor?.y ?? 0.88;
    const groundX = phys.x;
    // In replace mode the hotspot is the ground anchor itself; beside the arrow, the follow point is the pet's middle.
    const groundY = phys.y + (this.mode === "replace" ? 0 : this.scale * (anchorY - 0.5));

    const preferSheet =
      (clip !== undefined || manifest?.animations?.[smSnap.state]?.mode === "sheet") &&
      this.skin.atlasImage &&
      this.atlasRenderer.resolveFrame(smSnap.state, smSnap.direction, 0, act) !== null;

    // 1. Soft ground shadow (atlas sprites already carry their own, except in the air)
    if (!preferSheet || leap) {
      this.atlasRenderer.renderShadow(
        ctx,
        groundX,
        groundY,
        this.scale,
        manifest?.outlineTheme?.shadowRgba ?? "rgba(15, 23, 42, 0.16)",
        smSnap.state === "sleep" || smSnap.state === "lie_down" ? 1.18 : 1
      );
    }

    // 2. Hybrid Sprite Sheet / 2.5D Rig Render
    let drewSheet = false;

    if (preferSheet) {
      drewSheet = this.atlasRenderer.render(ctx, {
        x: groundX,
        y: groundY - (leap?.lift ?? 0),
        size: this.scale,
        state: smSnap.state,
        act,
        direction: smSnap.direction,
        timeMs: !clip && GAIT_REF_PX_PER_SEC[smSnap.state] ? this.gaitMs : smSnap.stateElapsedMs,
        rollAngleDeg: smSnap.rollAngleDeg,
        flipX: smSnap.flipX,
      });
    }

    if (!drewSheet) {
      this.rigRenderer.render(ctx, {
        x: groundX,
        y: groundY,
        size: this.scale,
        state: smSnap.state,
        direction: smSnap.direction,
        timeMs: smSnap.stateElapsedMs,
        expression: smSnap.expression,
        showBones: this.showBones,
        rollAngleDeg: smSnap.rollAngleDeg,
        flipX: smSnap.flipX,
      });
    } else if (this.showBones) {
      // Overlay 20-bone colored skeleton even when active state is a hero sprite sheet!
      this.rigRenderer.render(ctx, {
        x: groundX,
        y: groundY,
        size: this.scale,
        state: smSnap.state,
        direction: smSnap.direction,
        timeMs: smSnap.stateElapsedMs,
        expression: smSnap.expression,
        showBones: true,
        bonesOnly: true,
        flipX: smSnap.flipX,
      });
    }

    // 3. Vector particles (Zzz, hearts, stars, sweat, dust, paw impact bursts)
    this.atlasRenderer.renderEffects(
      ctx,
      smSnap.effect,
      groundX,
      groundY,
      this.scale,
      this.elapsedClockMs,
      smSnap.stateElapsedMs,
      smSnap.flipX
    );

    // 4. Comic speech bubble
    if (this.speechText && this.elapsedClockMs < this.speechUntilMs) {
      const remain = this.speechUntilMs - this.elapsedClockMs;
      const opacity = remain < 180 ? Math.max(0, remain / 180) : 1;
      this.atlasRenderer.renderSpeechBubble(
        ctx,
        groundX,
        groundY - this.scale * 0.88,
        this.speechText,
        { opacity, accentHex: this.skin.manifest.accentColorHex }
      );
    } else if (this.speechText && this.elapsedClockMs >= this.speechUntilMs) {
      this.speechText = null;
    }
  }

  // -------------------------------------------------------------------------
  // Public CursorPetController API
  // -------------------------------------------------------------------------

  async setSkin(skinOrUrl: LoadedSkin | string | Blob | ArrayBuffer): Promise<void> {
    const token = ++this.skinLoadToken;
    let nextOwnsSkin = true;
    try {
      let loaded: LoadedSkin;
      if (isLoadedSkinObject(skinOrUrl)) {
        // Caller-supplied LoadedSkin is owned by the caller (e.g., Studio SkinRegistry cache)
        loaded = skinOrUrl;
        nextOwnsSkin = false;
      } else if (
        (typeof Blob !== "undefined" && skinOrUrl instanceof Blob) ||
        skinOrUrl instanceof ArrayBuffer
      ) {
        loaded = await loadSkinFromZip(skinOrUrl);
        nextOwnsSkin = true;
      } else if (typeof skinOrUrl === "string") {
        const trimmed = skinOrUrl.trim();
        const looksLikeUrl =
          trimmed.startsWith("http://") ||
          trimmed.startsWith("https://") ||
          trimmed.startsWith("chrome-extension://") ||
          trimmed.startsWith("/") ||
          trimmed.startsWith("./") ||
          trimmed.startsWith("../") ||
          trimmed.endsWith("manifest.json");
        const url = looksLikeUrl
          ? trimmed
          : this.skinBaseUrl
            ? `${this.skinBaseUrl.replace(/\/+$/, "")}/${trimmed}`
            : "";

        if (!url) {
          loaded = createFallbackSkin(trimmed);
        } else {
          try {
            loaded = await loadSkinFromUrl(url);
          } catch (err) {
            // Graceful fallback to built-in rig when remote skin URL is unreachable
            if (this.onError) {
              this.onError(err instanceof Error ? err : new Error(String(err)));
            }
            const idGuess = trimmed.replace(/\/manifest\.json$/, "").split("/").pop() || "snowball";
            loaded = createFallbackSkin(idGuess);
          }
        }
        nextOwnsSkin = true;
      } else {
        throw new Error("Unsupported skin argument passed to setSkin()");
      }

      // Guard against out-of-order async race (GD5)
      if (token !== this.skinLoadToken || this.destroyed) {
        if (nextOwnsSkin) loaded.dispose?.();
        return;
      }

      const prevSkin = this.skin;
      const prevOwned = this.ownsCurrentSkin;
      this.skin = loaded;
      this.ownsCurrentSkin = nextOwnsSkin;
      this.applyCompanionOffset();
      this.markSkinReady();
      this.speechText = null;
      this.speechUntilMs = 0;
      if (prevOwned && prevSkin && prevSkin !== loaded) {
        prevSkin.dispose?.();
      }

      this.rigRenderer.setSkin(loaded);
      this.atlasRenderer.setSkin(loaded);
      this.soundEngine.setSkin(loaded);

      this.onSkinLoaded?.(loaded);
      this.emitSnapshot(true);
    } catch (err) {
      if (token === this.skinLoadToken && !this.destroyed) this.markSkinReady();
      const error = err instanceof Error ? err : new Error(String(err));
      this.onError?.(error);
      throw error;
    }
  }

  playAct(id: ActId): void {
    this.acts.play(id);
  }

  setMode(mode: CursorMode): void {
    this.mode = mode === "replace" ? "replace" : "companion";
    this.physics.setMode(this.mode);
    this.syncReplaceCursorStyle();
    this.emitSnapshot(true);
  }

  setScale(px: number): void {
    this.scale = this.clampScale(px);
    this.applyCompanionOffset();
    this.emitSnapshot(true);
  }

  setVolume(volume: number): void {
    this.soundEngine.setVolume(volume);
    this.emitSnapshot(true);
  }

  setMuted(muted: boolean): void {
    this.soundEngine.setMuted(muted);
    this.emitSnapshot(true);
  }

  setLanguage(lang: LanguageCode): void {
    this.language = lang === "en" ? "en" : "vi";
    this.emitSnapshot(true);
  }

  setShowBones(show: boolean): void {
    this.showBones = Boolean(show);
    this.emitSnapshot(true);
  }

  setEnabled(enabled: boolean): void {
    this.enabled = Boolean(enabled);
    this.syncActiveLoop();
    this.emitSnapshot(true);
  }

  toggle(): boolean {
    this.setEnabled(!this.enabled);
    return this.enabled;
  }

  setPropState(prop: PropRenderState | null): void {
    this.propState = prop ? { ...prop } : null;
  }

  triggerState(state: SkinState, opts: TriggerStateOptions = {}): void {
    if (this.destroyed) return;
    this.soundEngine.unlock();
    let snap: StateSnapshot;
    if (opts.respectPriority) {
      if (state === "voice") {
        snap = this.sm.step({
          type: "voice_trigger",
          volume: opts.volume ?? (this.soundEngine.isMuted() ? 0 : this.soundEngine.getVolume()),
          dtMs: 0,
        });
      } else if (state === "loading") {
        snap = this.sm.step({ type: "loading_start", durationMs: opts.durationMs, dtMs: 0 });
      } else if (state === "drag_toy") {
        snap = this.sm.step({ type: "drag_start", propId: opts.propId, dtMs: 0 });
      } else if (state === "left_paw" || state === "right_paw" || state === "both_paws") {
        const button = state === "left_paw" ? "left" : state === "right_paw" ? "right" : "middle";
        snap = this.sm.step({ type: "mouse_down", button, dtMs: 0 });
      } else if (state === "roll") {
        snap = this.sm.step({ type: "wheel", deltaY: 60, dtMs: 16 });
      } else {
        snap = this.sm.step({
          type: "force_state",
          state,
          direction: opts.direction,
          durationMs: opts.durationMs,
          dtMs: 0,
        });
      }
    } else {
      snap = this.sm.step({
        type: "force_state",
        state,
        direction: opts.direction,
        durationMs: opts.durationMs,
        dtMs: 0,
      });
    }
    this.handleTransitionSideEffects(snap, opts.speechText);
    this.emitSnapshot(true);
  }

  dispatchEvent(event: StateMachineEvent): PetSnapshot {
    const snap = this.sm.step(event);
    this.handleTransitionSideEffects(snap);
    return this.getSnapshot();
  }

  getSkin(): LoadedSkin {
    return this.skin;
  }

  getSnapshot(): PetSnapshot {
    const smSnap = this.sm.getSnapshot();
    const phys = this.physics.getState();
    return {
      ...smSnap,
      x: phys.x,
      y: phys.y,
      pointerX: this.pointerX,
      pointerY: this.pointerY,
      vx: phys.vx,
      vy: phys.vy,
      speedPxPerSec: phys.speedPxPerSec,
      mode: this.mode,
      scale: this.scale,
      volume: this.soundEngine.getVolume(),
      muted: this.soundEngine.isMuted(),
      language: this.language,
      showBones: this.showBones,
      enabled: this.enabled,
      skinId: this.skin.id,
      speechText: this.speechText,
      fps: this.fps,
      act: this.act.act,
    };
  }

  onStateChange(cb: (snapshot: PetSnapshot) => void): () => void {
    this.listeners.add(cb);
    return () => {
      this.listeners.delete(cb);
    };
  }

  destroy(): void {
    if (this.destroyed) return;
    this.destroyed = true;

    if (this.rafId !== null && typeof cancelAnimationFrame === "function") {
      cancelAnimationFrame(this.rafId);
      this.rafId = null;
    }

    this.removeReplaceCursorStyle();

    for (const fn of this.cleanups) {
      try {
        fn();
      } catch {
        // ignore
      }
    }
    this.cleanups = [];

    this.soundEngine.destroy();
    if (this.ownsCurrentSkin) {
      this.skin.dispose?.();
    }
    this.listeners.clear();

    if (this.ownsHost && this.hostEl && this.hostEl.parentNode) {
      this.hostEl.parentNode.removeChild(this.hostEl);
    } else if (this.shadow) {
      while (this.shadow.firstChild) {
        this.shadow.removeChild(this.shadow.firstChild);
      }
    }

    this.hostEl = null;
    this.shadow = null;
    this.canvas = null;
    this.ctx = null;
  }
}

export function createCursorPet(
  options: CursorPetOptions = {},
  existingHost?: HTMLElement
): CursorPetController {
  return new CursorPetRuntime(options, existingHost);
}
