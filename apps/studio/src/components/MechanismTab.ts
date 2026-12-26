import {
  CANONICAL_DIRECTION_MAP,
  SKIN_STATES,
  type Direction8,
  type LanguageCode,
  type LoadedSkin,
  type SkinState,
} from '@mycursorpet/web';
import { getStrings } from '../i18n/strings';
import { PetStageRenderer, prepareHiDpiCanvas } from '../render/petStageRenderer';
import { PRESETS, PRESET_IDS, type CharacterDesign, type PresetId } from '../services/characterDesign';
import { CLIPS } from '../services/characterRig';
import { CharacterPainter } from '../services/characterSkin';
import { BASELINE, FRAME, type TrimmedFrame } from '../services/skinPack';
import { makeIcon, type IconKey } from '../ui/icons';
import type { StudioTheme } from './TopBar';

const SPEEDS = [0.25, 0.5, 1] as const;
type PlaybackSpeed = (typeof SPEEDS)[number];

const COMPASS_LAYOUT: ReadonlyArray<{ dir: Direction8 | null; icon?: IconKey; label: string }> = [
  { dir: 'NW', icon: 'arrowUpLeft', label: 'NW' },
  { dir: 'N', icon: 'arrowUp', label: 'N' },
  { dir: 'NE', icon: 'arrowUpRight', label: 'NE' },
  { dir: 'W', icon: 'arrowLeft', label: 'W' },
  { dir: null, label: 'Center' },
  { dir: 'E', icon: 'arrowRight', label: 'E' },
  { dir: 'SW', icon: 'arrowDownLeft', label: 'SW' },
  { dir: 'S', icon: 'arrowDown', label: 'S' },
  { dir: 'SE', icon: 'arrowDownRight', label: 'SE' },
];

const RING_8_ORDER: readonly Direction8[] = ['S', 'SW', 'W', 'NW', 'N', 'NE', 'E', 'SE'];
const DIR_TO_YAW: Record<Direction8, number> = {
  S: 0,
  SW: 45,
  W: 90,
  NW: 135,
  N: 180,
  NE: 225,
  E: 270,
  SE: 315,
};

function normalizeDeg(deg: number): number {
  return ((deg % 360) + 360) % 360;
}

function shortestAngleDiff(fromDeg: number, toDeg: number): number {
  let d = normalizeDeg(toDeg - fromDeg);
  if (d > 180) d -= 360;
  return d;
}

function yawToDirection8(deg: number): Direction8 {
  const idx = Math.round(normalizeDeg(deg) / 45) % 8;
  return RING_8_ORDER[idx] ?? 'S';
}

export class MechanismTab {
  readonly el: HTMLElement;
  private canvasFrameEl!: HTMLDivElement;
  private canvasEl!: HTMLCanvasElement;
  private telemetryEl!: HTMLDivElement;
  private pillsWrapEl!: HTMLDivElement;
  private compassGridEl!: HTMLDivElement;
  private prevBtn!: HTMLButtonElement;
  private playBtn!: HTMLButtonElement;
  private nextBtn!: HTMLButtonElement;
  private frameCounterEl!: HTMLSpanElement;
  private sliderEl!: HTMLInputElement;
  private speedRowEl!: HTMLDivElement;
  private showBonesBtn!: HTMLButtonElement;
  private bonesNoteEl!: HTMLSpanElement;

  private skin!: LoadedSkin;
  private lang: LanguageCode = 'vi';
  private theme: StudioTheme = 'light';
  private active = false;

  private state: SkinState = 'walk';
  private direction: Direction8 = 'SW';
  private playing = true;
  private speed: PlaybackSpeed = 1;
  private showBones = false;
  private frameFloat = 0;
  private rafId: number | null = null;
  private lastTs = 0;
  private reducedMotion = false;

  // Continuous 360° turntable angle + spring drag inertia
  private turntableYawDeg = 45;
  private targetYawDeg: number | null = null;
  private yawVelocityDegPerSec = 0;
  private dragActive = false;
  private dragLastX = 0;
  private dragLastTs = 0;

  // Continuous 60fps 3D renderer (WebGL2 worker with automatic Canvas2D fallback)
  private readonly painter3d = new CharacterPainter();
  private readonly customDesigns = new Map<string, CharacterDesign>();
  private drawing3d = false;
  private last3dKey = '';
  private cached3dCanvas: HTMLCanvasElement | null = null;
  private cached3dFrame: TrimmedFrame | null = null;
  private cached3dUnit = 2;
  private cached3dSkinId = '';

  constructor(private renderer: PetStageRenderer) {
    this.el = document.createElement('section');
    this.el.className = 'tab-panel';
    this.el.id = 'panel-mechanism';
    this.el.setAttribute('role', 'tabpanel');
    this.el.setAttribute('aria-labelledby', 'tab-mechanism');

    this.reducedMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false;
    if (this.reducedMotion) {
      this.playing = false;
    }

    this.buildDom();
  }

  registerCustomDesign(skinId: string, design: CharacterDesign): void {
    this.customDesigns.set(skinId, design);
  }

  private getProceduralDesign(): CharacterDesign | null {
    if (!this.skin) return null;
    const custom = this.customDesigns.get(this.skin.id);
    if (custom) return custom;
    if ((PRESET_IDS as readonly string[]).includes(this.skin.id)) {
      return PRESETS[this.skin.id as PresetId];
    }
    return null;
  }

  private canContinuous3D(): boolean {
    return Boolean(this.getProceduralDesign() && CLIPS[this.state]);
  }

  private canDragTurntable(): boolean {
    if (!this.skin) return false;
    if (this.canContinuous3D()) return true;
    return Boolean(this.skin.manifest.animations[this.state]?.directional) || this.state === 'purr_turn';
  }

  private buildDom(): void {
    const view = document.createElement('div');
    view.className = 'mechanism-view';

    // Top Stage Wrap (1:1 Turntable + Telemetry HUD)
    const stageWrap = document.createElement('div');
    stageWrap.className = 'mech-stage-wrap';

    this.canvasFrameEl = document.createElement('div');
    this.canvasFrameEl.className = 'mech-canvas-frame';
    this.canvasEl = document.createElement('canvas');
    this.canvasEl.className = 'mech-stage-canvas';
    this.canvasFrameEl.append(this.canvasEl);
    this.bindTurntableDrag();

    this.telemetryEl = document.createElement('div');
    this.telemetryEl.className = 'mech-telemetry';

    stageWrap.append(this.canvasFrameEl, this.telemetryEl);

    // Middle: 17 Animation Pills
    this.pillsWrapEl = document.createElement('div');
    this.pillsWrapEl.className = 'mech-pills-wrap';
    this.pillsWrapEl.setAttribute('role', 'group');

    // Bottom: 3-Column Control Deck
    const deck = document.createElement('div');
    deck.className = 'mech-controls-deck';

    // Col 1: 8-Direction Compass
    this.compassGridEl = document.createElement('div');
    this.compassGridEl.className = 'compass-grid';

    // Col 2: Transport + Frame Slider + Speed
    const playback = document.createElement('div');
    playback.className = 'mech-playback';

    const transportRow = document.createElement('div');
    transportRow.className = 'mech-transport-row';

    const transportBtns = document.createElement('div');
    transportBtns.className = 'mech-transport-btns';

    this.prevBtn = document.createElement('button');
    this.prevBtn.type = 'button';
    this.prevBtn.className = 'mech-circle-btn pressable';
    this.prevBtn.append(makeIcon('chevronLeft', 16));
    this.prevBtn.addEventListener('click', () => this.stepFrame(-1));

    this.playBtn = document.createElement('button');
    this.playBtn.type = 'button';
    this.playBtn.className = 'mech-circle-btn is-primary pressable';
    this.playBtn.addEventListener('click', () => {
      this.playing = !this.playing;
      this.syncControlStates();
      this.renderFrame();
    });

    this.nextBtn = document.createElement('button');
    this.nextBtn.type = 'button';
    this.nextBtn.className = 'mech-circle-btn pressable';
    this.nextBtn.append(makeIcon('chevronRight', 16));
    this.nextBtn.addEventListener('click', () => this.stepFrame(1));

    transportBtns.append(this.prevBtn, this.playBtn, this.nextBtn);

    this.frameCounterEl = document.createElement('span');
    this.frameCounterEl.className = 'mech-frame-counter tabular-nums';

    transportRow.append(transportBtns, this.frameCounterEl);

    this.sliderEl = document.createElement('input');
    this.sliderEl.type = 'range';
    this.sliderEl.className = 'mech-slider';
    this.sliderEl.min = '0';
    this.sliderEl.max = '15';
    this.sliderEl.step = '1';
    this.sliderEl.value = '0';
    this.sliderEl.addEventListener('input', () => {
      this.playing = false;
      this.frameFloat = Number(this.sliderEl.value);
      this.syncControlStates();
      this.renderFrame();
    });

    this.speedRowEl = document.createElement('div');
    this.speedRowEl.className = 'mech-speed-row';

    playback.append(transportRow, this.sliderEl, this.speedRowEl);

    // Col 3: Show Bones Toggle
    const rightCol = document.createElement('div');
    rightCol.className = 'mech-right-col';

    this.showBonesBtn = document.createElement('button');
    this.showBonesBtn.type = 'button';
    this.showBonesBtn.className = 'show-bones-btn pressable';
    this.showBonesBtn.addEventListener('click', () => {
      this.showBones = !this.showBones;
      this.syncControlStates();
      this.renderFrame();
    });

    this.bonesNoteEl = document.createElement('span');
    this.bonesNoteEl.className = 'bones-count-note';

    rightCol.append(this.showBonesBtn, this.bonesNoteEl);

    deck.append(this.compassGridEl, playback, rightCol);
    view.append(stageWrap, this.pillsWrapEl, deck);
    this.el.append(view);
  }

  private getEffectiveDirection(): Direction8 {
    if (!this.skin) return this.direction;
    if (this.canContinuous3D()) return yawToDirection8(this.turntableYawDeg);
    const isDirectional = Boolean(this.skin.manifest.animations[this.state]?.directional);
    return isDirectional ? this.direction : 'S';
  }

  private bindTurntableDrag(): void {
    this.canvasFrameEl.addEventListener('pointerdown', (ev) => {
      if (!this.canDragTurntable()) return;
      this.dragActive = true;
      this.dragLastX = ev.clientX;
      this.dragLastTs = performance.now();
      this.targetYawDeg = null;
      this.yawVelocityDegPerSec = 0;
      try {
        this.canvasFrameEl.setPointerCapture(ev.pointerId);
      } catch {
        // ignore synthetic events
      }
    });

    this.canvasFrameEl.addEventListener('pointermove', (ev) => {
      if (!this.dragActive) return;
      const now = performance.now();
      const dx = ev.clientX - this.dragLastX;
      const dtSec = Math.max(0.004, (now - this.dragLastTs) / 1000);
      this.dragLastX = ev.clientX;
      this.dragLastTs = now;

      // Continuous 360° angular response (0.95° per px — silky smooth!)
      const deltaDeg = dx * 0.95;
      this.turntableYawDeg = normalizeDeg(this.turntableYawDeg + deltaDeg);
      if (!this.reducedMotion) {
        const instVel = deltaDeg / dtSec;
        this.yawVelocityDegPerSec = Math.max(
          -720,
          Math.min(720, this.yawVelocityDegPerSec * 0.45 + instVel * 0.55)
        );
      }

      // On 2D purr_turn scrub frames directly by turntable angle
      if (!this.canContinuous3D() && this.state === 'purr_turn' && this.skin) {
        const count = this.renderer.getFrameCount(this.skin, 'purr_turn', 'S');
        this.playing = false;
        this.frameFloat = (this.turntableYawDeg / 360) * count;
      }

      this.syncDirectionFromYaw();
      this.renderFrame();
    });

    const endDrag = () => {
      if (!this.dragActive) return;
      this.dragActive = false;
      if (this.reducedMotion) {
        this.yawVelocityDegPerSec = 0;
      }
    };
    this.canvasFrameEl.addEventListener('pointerup', endDrag);
    this.canvasFrameEl.addEventListener('pointercancel', endDrag);
  }

  private syncDirectionFromYaw(): void {
    const nextDir = yawToDirection8(this.turntableYawDeg);
    if (nextDir !== this.direction) {
      this.direction = nextDir;
      this.updateCompassActiveVisuals();
    }
  }

  private updateCompassActiveVisuals(): void {
    const activeDir = this.getEffectiveDirection();
    this.compassGridEl.querySelectorAll<HTMLButtonElement>('.compass-btn').forEach((btn) => {
      const dir = btn.dataset.focusKey?.slice(4);
      const isActive = dir === activeDir;
      btn.classList.toggle('is-active', isActive);
      btn.setAttribute('aria-pressed', String(isActive));
    });
  }

  setActive(active: boolean): void {
    this.active = active;
    if (active) {
      this.lastTs = performance.now();
      this.startLoop();
      this.renderFrame();
    } else {
      this.stopLoop();
    }
  }

  inspectState(state: SkinState, direction?: Direction8, frameIndex?: number): void {
    this.state = state;
    if (direction) {
      this.direction = direction;
      this.turntableYawDeg = DIR_TO_YAW[direction];
      this.targetYawDeg = null;
      this.yawVelocityDegPerSec = 0;
    }
    if (frameIndex !== undefined) {
      this.frameFloat = frameIndex;
      this.playing = false;
    } else {
      this.frameFloat = 0;
    }
    this.last3dKey = '';
    this.renderUi();
    this.renderFrame();
  }

  setShowBones(enabled: boolean): void {
    this.showBones = enabled;
    this.syncControlStates();
    this.renderFrame();
  }

  update(skin: LoadedSkin, lang: LanguageCode, theme: StudioTheme): void {
    const skinChanged = this.skin?.id !== skin.id || this.skin !== skin;
    this.skin = skin;
    this.lang = lang;
    this.theme = theme;
    if (skinChanged) {
      this.last3dKey = '';
      this.cached3dFrame = null;
      this.cached3dSkinId = '';
    }
    this.renderUi();
    this.renderFrame();
  }

  private stepFrame(delta: number): void {
    if (!this.skin) return;
    this.playing = false;
    const count = this.getActiveFrameCount();
    const cur = Math.floor(this.frameFloat);
    this.frameFloat = ((cur + delta) % count + count) % count;
    this.syncControlStates();
    this.renderFrame();
  }

  private getActiveFrameCount(): number {
    if (this.canContinuous3D()) {
      return CLIPS[this.state]!.frames;
    }
    return this.renderer.getFrameCount(this.skin, this.state, this.getEffectiveDirection());
  }

  private getActiveFps(): number {
    const effectiveDir = this.getEffectiveDirection();
    if (this.canContinuous3D()) {
      const specFps = this.skin.manifest.animations[this.state]?.fps;
      if (this.state === 'purr_turn') return 26;
      if (this.state === 'spin_fall' || this.state === 'roll') return 24;
      return specFps ?? 20;
    }
    return this.renderer.getPlaybackFps(this.skin, this.state, effectiveDir);
  }

  private startLoop(): void {
    if (this.rafId !== null) return;
    const tick = (now: number) => {
      this.rafId = requestAnimationFrame(tick);
      if (!this.active || !this.skin) return;
      const dtMs = Math.min(64, Math.max(0, now - this.lastTs));
      const dtSec = dtMs / 1000;
      this.lastTs = now;

      let needsRender = false;

      // 1. Turntable spring inertia & compass button arc tweening
      if (!this.dragActive && !this.reducedMotion) {
        if (this.targetYawDeg !== null) {
          const diff = shortestAngleDiff(this.turntableYawDeg, this.targetYawDeg);
          if (Math.abs(diff) < 0.25) {
            this.turntableYawDeg = normalizeDeg(this.targetYawDeg);
            this.targetYawDeg = null;
          } else {
            this.turntableYawDeg = normalizeDeg(
              this.turntableYawDeg + diff * (1 - Math.exp(-dtSec * 14))
            );
          }
          this.syncDirectionFromYaw();
          needsRender = true;
        } else if (Math.abs(this.yawVelocityDegPerSec) > 1.5) {
          this.turntableYawDeg = normalizeDeg(
            this.turntableYawDeg + this.yawVelocityDegPerSec * dtSec
          );
          this.yawVelocityDegPerSec *= Math.exp(-dtSec * 7.5);
          if (Math.abs(this.yawVelocityDegPerSec) <= 1.5) {
            this.yawVelocityDegPerSec = 0;
          }
          if (!this.canContinuous3D() && this.state === 'purr_turn') {
            const count = this.renderer.getFrameCount(this.skin, 'purr_turn', 'S');
            this.frameFloat = (this.turntableYawDeg / 360) * count;
          }
          this.syncDirectionFromYaw();
          needsRender = true;
        }
      }

      // 2. Animation playback
      if (this.playing) {
        const fps = this.getActiveFps();
        const count = this.getActiveFrameCount();
        const springVx = this.state === 'run' ? 540 : this.state === 'walk' ? 220 : 0;
        const springVy = Math.sin(now / 180) * (this.state === 'walk' || this.state === 'run' ? 140 : 12);
        this.renderer.updateSprings(dtMs * this.speed, springVx, springVy);

        this.frameFloat = (this.frameFloat + dtSec * fps * this.speed) % Math.max(1, count);
        needsRender = true;
      }

      if (needsRender) {
        this.renderFrame();
      }
    };
    this.rafId = requestAnimationFrame(tick);
  }

  private stopLoop(): void {
    if (this.rafId !== null) {
      cancelAnimationFrame(this.rafId);
      this.rafId = null;
    }
  }

  private request3DFrame(
    design: CharacterDesign,
    clipId: string,
    frameIndex: number,
    yawDeg: number
  ): void {
    const roundedYaw = Math.round(normalizeDeg(yawDeg));
    const key = `${this.skin.id}:${clipId}:${frameIndex}:${roundedYaw}`;
    if (key === this.last3dKey || this.drawing3d) return;

    this.drawing3d = true;
    const unit = 2; // Fast 60fps interactive turntable detail (192x192 crisp!)
    const skinIdAtReq = this.skin.id;
    const stateAtReq = clipId;

    void this.painter3d
      .frame(design, clipId, 'S', frameIndex, unit, roundedYaw)
      .then((frame) => {
        if (!this.active || this.skin?.id !== skinIdAtReq || this.state !== stateAtReq) return;
        this.last3dKey = key;
        this.cached3dFrame = frame;
        this.cached3dUnit = unit;
        this.cached3dSkinId = skinIdAtReq;
        if (!this.cached3dCanvas) {
          this.cached3dCanvas = document.createElement('canvas');
        }
        const dim = (FRAME * unit) / 2;
        if (this.cached3dCanvas.width !== dim || this.cached3dCanvas.height !== dim) {
          this.cached3dCanvas.width = dim;
          this.cached3dCanvas.height = dim;
        }
        const cctx = this.cached3dCanvas.getContext('2d')!;
        cctx.clearRect(0, 0, dim, dim);
        cctx.putImageData(frame.image, frame.x, frame.y);
        this.renderFrame(true);
      })
      .catch(() => {
        // Fallback to standard 2D atlas renderer transparently
      })
      .finally(() => {
        this.drawing3d = false;
      });
  }

  private renderUi(explicitFocusKey?: string | null): void {
    if (!this.skin) return;
    const s = getStrings(this.lang);
    const activeEl = document.activeElement as HTMLElement | null;
    const prevKey =
      explicitFocusKey !== undefined
        ? explicitFocusKey
        : activeEl && this.el.contains(activeEl)
          ? activeEl.closest<HTMLElement>('[data-focus-key]')?.dataset.focusKey ?? null
          : null;

    this.canvasFrameEl.title = s.mechanism.dragToRotate;

    // 17 Animation Pills
    this.pillsWrapEl.replaceChildren();
    for (const st of SKIN_STATES) {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = `mech-anim-pill pressable${st === this.state ? ' is-active' : ''}`;
      btn.dataset.focusKey = `pill:${st}`;
      btn.setAttribute('aria-pressed', String(st === this.state));
      btn.textContent =
        this.skin.manifest.actionLabels?.[st]?.[this.lang] ??
        this.skin.manifest.actionLabels?.[st]?.en ??
        s.defaultStateLabels[st];
      btn.addEventListener('click', () => {
        this.state = st;
        this.frameFloat = 0;
        this.last3dKey = '';
        if (!this.reducedMotion) this.playing = true;
        this.renderUi(`pill:${st}`);
        this.renderFrame();
      });
      this.pillsWrapEl.append(btn);
    }

    this.syncCompass(false);
    this.syncSpeedButtons(false);
    this.syncControlStates();

    if (prevKey) {
      const target = this.el.querySelector<HTMLButtonElement>(`[data-focus-key="${CSS.escape(prevKey)}"]`);
      if (target && !target.disabled) {
        target.focus();
      } else if (prevKey.startsWith('dir:')) {
        this.compassGridEl.querySelector<HTMLButtonElement>('[data-focus-key="dir:S"]')?.focus();
      }
    }
  }

  private syncCompass(restoreFocus = true): void {
    const s = getStrings(this.lang);
    const isDirectional =
      this.canContinuous3D() || Boolean(this.skin?.manifest.animations[this.state]?.directional);
    const activeDir = this.getEffectiveDirection();
    const activeEl = document.activeElement as HTMLElement | null;
    const prevKey =
      restoreFocus && activeEl && this.compassGridEl.contains(activeEl)
        ? activeEl.closest<HTMLElement>('[data-focus-key]')?.dataset.focusKey ?? null
        : null;

    this.compassGridEl.replaceChildren();
    for (const cell of COMPASS_LAYOUT) {
      if (!cell.dir) {
        const center = document.createElement('div');
        center.className = 'compass-center';
        const dot = document.createElement('span');
        dot.className = 'compass-center-dot';
        center.append(dot);
        this.compassGridEl.append(center);
        continue;
      }
      const isDisabled = !isDirectional && cell.dir !== 'S';
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = `compass-btn pressable${activeDir === cell.dir ? ' is-active' : ''}`;
      btn.dataset.focusKey = `dir:${cell.dir}`;
      btn.disabled = isDisabled;
      btn.setAttribute('aria-label', cell.label);
      btn.setAttribute('aria-pressed', String(activeDir === cell.dir));
      btn.title = isDisabled ? s.mechanism.fixedDirNote : cell.label;
      if (cell.icon) btn.append(makeIcon(cell.icon, 15));
      btn.addEventListener('click', () => {
        if (isDisabled) return;
        const targetYaw = DIR_TO_YAW[cell.dir!];
        this.yawVelocityDegPerSec = 0;
        if (this.reducedMotion) {
          this.turntableYawDeg = targetYaw;
          this.targetYawDeg = null;
          this.direction = cell.dir!;
          this.updateCompassActiveVisuals();
        } else {
          this.targetYawDeg = targetYaw;
        }
        this.compassGridEl.querySelector<HTMLButtonElement>(`[data-focus-key="dir:${cell.dir}"]`)?.focus();
        this.renderFrame();
      });
      this.compassGridEl.append(btn);
    }

    if (prevKey) {
      const target = this.compassGridEl.querySelector<HTMLButtonElement>(`[data-focus-key="${CSS.escape(prevKey)}"]`);
      if (target && !target.disabled) target.focus();
      else this.compassGridEl.querySelector<HTMLButtonElement>('[data-focus-key="dir:S"]')?.focus();
    }
  }

  private syncSpeedButtons(restoreFocus = true): void {
    const activeEl = document.activeElement as HTMLElement | null;
    const prevKey =
      restoreFocus && activeEl && this.speedRowEl.contains(activeEl)
        ? activeEl.closest<HTMLElement>('[data-focus-key]')?.dataset.focusKey ?? null
        : null;

    this.speedRowEl.replaceChildren();
    for (const sp of SPEEDS) {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = `mech-speed-btn mono pressable${this.speed === sp ? ' is-active' : ''}`;
      btn.dataset.focusKey = `speed:${sp}`;
      btn.textContent = `${sp}x`;
      btn.setAttribute('aria-pressed', String(this.speed === sp));
      btn.addEventListener('click', () => {
        this.speed = sp;
        this.syncSpeedButtons(false);
        this.speedRowEl.querySelector<HTMLButtonElement>(`[data-focus-key="speed:${sp}"]`)?.focus();
      });
      this.speedRowEl.append(btn);
    }

    if (prevKey) {
      this.speedRowEl.querySelector<HTMLButtonElement>(`[data-focus-key="${CSS.escape(prevKey)}"]`)?.focus();
    }
  }

  private syncControlStates(): void {
    const s = getStrings(this.lang);
    this.prevBtn.setAttribute('aria-label', s.mechanism.prevFrame);
    this.prevBtn.title = s.mechanism.prevFrame;
    this.nextBtn.setAttribute('aria-label', s.mechanism.nextFrame);
    this.nextBtn.title = s.mechanism.nextFrame;

    this.playBtn.replaceChildren(makeIcon(this.playing ? 'pause' : 'play', 16));
    const playLabel = this.playing ? s.mechanism.pause : s.mechanism.play;
    this.playBtn.setAttribute('aria-label', playLabel);
    this.playBtn.title = playLabel;

    this.showBonesBtn.classList.toggle('is-active', this.showBones);
    this.showBonesBtn.setAttribute('aria-pressed', String(this.showBones));
    this.showBonesBtn.replaceChildren(
      makeIcon('bone', 16),
      document.createTextNode(s.mechanism.showBones)
    );
    this.bonesNoteEl.textContent = s.mechanism.bonesSummary;
  }

  private renderFrame(from3dCallback = false): void {
    if (!this.skin) return;
    const s = getStrings(this.lang);
    const rect = this.canvasFrameEl.getBoundingClientRect();
    const cssW = Math.max(280, Math.round(rect.width || 440));
    const cssH = Math.max(210, Math.round(rect.height || 330));
    const ctx = prepareHiDpiCanvas(this.canvasEl, cssW, cssH);
    if (!ctx) return;

    const design3d = this.getProceduralDesign();
    const use3D = Boolean(design3d && CLIPS[this.state]);
    const effectiveDir = this.getEffectiveDirection();
    const isDirectional = use3D || Boolean(this.skin.manifest.animations[this.state]?.directional);
    const frameCount = this.getActiveFrameCount();
    const frameIndex = ((Math.floor(this.frameFloat) % frameCount) + frameCount) % frameCount;
    const fps = this.getActiveFps();

    // 1. Oval Turntable Disc with continuous orbital compass dot
    const cx = cssW * 0.5;
    const groundY = cssH * 0.78;
    const discRx = Math.min(138, cssW * 0.34);
    const discRy = Math.min(44, cssH * 0.14);
    const continuousYaw = isDirectional || this.state === 'purr_turn' ? this.turntableYawDeg : 0;
    this.renderer.renderTurntableBase(ctx, cx, groundY, discRx, discRy, effectiveDir, this.theme, continuousYaw);

    // 2. Crisp 1:1 Character (continuous 60fps 3D WebGL2/Canvas2D for procedural skins, smooth scrub+tilt for 2D atlas skins)
    const displaySize = Math.min(204, Math.round(cssH * 0.62));
    let usedModeLabel: string = 'sheet';
    let expressionId = this.skin.manifest.animations[this.state]?.expression ?? 'neutral';

    if (use3D && design3d) {
      // Combine clip's intrinsic spin (e.g. purr_turn/spin_fall) with user turntable yaw offset!
      const clipSpec = CLIPS[this.state]!.frame('S', frameIndex);
      const effectiveYaw =
        this.state === 'purr_turn' || this.state === 'spin_fall'
          ? normalizeDeg(clipSpec.yaw + this.turntableYawDeg)
          : this.turntableYawDeg;

      if (!from3dCallback) {
        this.request3DFrame(design3d, this.state, frameIndex, effectiveYaw);
      }

      if (this.cached3dCanvas && this.cached3dFrame && this.cached3dSkinId === this.skin.id) {
        const srcDim = (FRAME * this.cached3dUnit) / 2;
        const baselineFrac = BASELINE / FRAME;
        const drawSize = displaySize * 1.06;
        const drawX = cx - drawSize * 0.5;
        const drawY = groundY + 4 - drawSize * baselineFrac;
        ctx.drawImage(this.cached3dCanvas, 0, 0, srcDim, srcDim, drawX, drawY, drawSize, drawSize);
        usedModeLabel = this.painter3d.usingFallback ? '3d-2d' : '3d-gl';

        if (this.showBones) {
          this.renderer.renderPose(ctx, {
            skin: this.skin,
            state: this.state,
            direction: effectiveDir,
            frameIndex,
            frameCount,
            displaySize,
            canvasWidth: cssW,
            canvasHeight: cssH,
            anchorY: groundY + 4,
            showShadow: false,
            showBones: true,
            bonesOnly: true,
          });
        }
      } else {
        const fallbackRes = this.renderer.renderPose(ctx, {
          skin: this.skin,
          state: this.state,
          direction: effectiveDir,
          frameIndex,
          frameCount,
          displaySize,
          canvasWidth: cssW,
          canvasHeight: cssH,
          anchorY: groundY + 4,
          showShadow: true,
          showBones: this.showBones,
          showEffects: true,
          showSpeechBubble: this.state === 'voice',
          language: this.lang,
        });
        usedModeLabel = fallbackRes.usedMode;
        expressionId = fallbackRes.expression;
      }
    } else {
      // Smooth 2D atlas turntable: horizontal foreshortening squeeze across 45° boundaries + inertial banking tilt
      let turnScaleX = 1;
      let turnTiltDeg = 0;
      if (isDirectional && (this.dragActive || this.targetYawDeg !== null || Math.abs(this.yawVelocityDegPerSec) > 4)) {
        const sectorCenter = DIR_TO_YAW[effectiveDir];
        const sectorErr = Math.abs(shortestAngleDiff(this.turntableYawDeg, sectorCenter));
        const edgeRatio = Math.min(1, sectorErr / 22.5);
        turnScaleX = 1 - 0.14 * Math.sin(edgeRatio * Math.PI * 0.5);
        turnTiltDeg = Math.max(-3.6, Math.min(3.6, (this.yawVelocityDegPerSec / 260) * 3.6));
      }

      const result = this.renderer.renderPose(ctx, {
        skin: this.skin,
        state: this.state,
        direction: effectiveDir,
        frameIndex,
        frameCount,
        displaySize,
        canvasWidth: cssW,
        canvasHeight: cssH,
        anchorY: groundY + 4,
        showShadow: true,
        showBones: this.showBones,
        showEffects: true,
        showSpeechBubble: this.state === 'voice',
        language: this.lang,
        turnScaleX,
        turnTiltDeg,
      });
      usedModeLabel = result.usedMode;
      expressionId = result.expression;
    }

    // Show transparent note when Show bones is toggled on a sheet/3D preview
    this.bonesNoteEl.textContent =
      this.showBones && usedModeLabel !== 'rig'
        ? s.mechanism.bonesSheetNote
        : s.mechanism.bonesSummary;

    // Update slider & counter
    this.sliderEl.max = String(Math.max(0, frameCount - 1));
    this.sliderEl.value = String(frameIndex);
    this.frameCounterEl.textContent = s.mechanism.frameOf(frameIndex + 1, frameCount);

    // Update Telemetry HUD with continuous turntable angle
    const cm = CANONICAL_DIRECTION_MAP[effectiveDir] ?? CANONICAL_DIRECTION_MAP.S;
    const roundedYaw = Math.round(normalizeDeg(this.turntableYawDeg));
    const dirDisplay = isDirectional
      ? use3D
        ? `${effectiveDir} · ${roundedYaw}°`
        : `${effectiveDir} · ${roundedYaw}°${cm.flipX ? ' (flipX)' : ''}`
      : s.mechanism.fixedDirValue;
    const exprLabel =
      this.skin.rig?.expressions?.[expressionId]?.label?.[this.lang] ?? expressionId;
    const rows: [string, string][] = [
      [s.mechanism.telemetry.state, this.state],
      [s.mechanism.telemetry.direction, dirDisplay],
      [s.mechanism.telemetry.fps, `${Math.round(fps * this.speed)} / ${fps}`],
      [s.mechanism.telemetry.expression, exprLabel],
      [s.mechanism.telemetry.mode, usedModeLabel],
      [s.mechanism.telemetry.frame, `${frameIndex + 1}/${frameCount}`],
    ];
    this.telemetryEl.replaceChildren();
    for (const [k, v] of rows) {
      const kEl = document.createElement('span');
      kEl.className = 'mech-tel-key';
      kEl.textContent = k;
      const vEl = document.createElement('span');
      vEl.className = 'mech-tel-val';
      vEl.textContent = v;
      this.telemetryEl.append(kEl, vEl);
    }
  }

  destroy(): void {
    this.stopLoop();
  }
}
