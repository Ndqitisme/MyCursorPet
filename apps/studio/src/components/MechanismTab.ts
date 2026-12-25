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

  // Drag-to-rotate turntable state
  private dragStartX: number | null = null;
  private dragStartDirIdx = 0;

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
    const isDirectional = Boolean(this.skin.manifest.animations[this.state]?.directional);
    return isDirectional ? this.direction : 'S';
  }

  private bindTurntableDrag(): void {
    this.canvasFrameEl.addEventListener('pointerdown', (ev) => {
      if (!this.skin?.manifest.animations[this.state]?.directional) return;
      this.dragStartX = ev.clientX;
      this.dragStartDirIdx = RING_8_ORDER.indexOf(this.direction);
      this.canvasFrameEl.setPointerCapture(ev.pointerId);
    });
    this.canvasFrameEl.addEventListener('pointermove', (ev) => {
      if (this.dragStartX === null) return;
      const dx = ev.clientX - this.dragStartX;
      const step = Math.round(dx / 38);
      const nextIdx = ((this.dragStartDirIdx + step) % 8 + 8) % 8;
      const nextDir = RING_8_ORDER[nextIdx]!;
      if (nextDir !== this.direction) {
        this.direction = nextDir;
        this.syncCompass();
        this.renderFrame();
      }
    });
    const endDrag = () => {
      this.dragStartX = null;
    };
    this.canvasFrameEl.addEventListener('pointerup', endDrag);
    this.canvasFrameEl.addEventListener('pointercancel', endDrag);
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
    if (direction) this.direction = direction;
    if (frameIndex !== undefined) {
      this.frameFloat = frameIndex;
      this.playing = false;
    } else {
      this.frameFloat = 0;
    }
    this.renderUi();
    this.renderFrame();
  }

  setShowBones(enabled: boolean): void {
    this.showBones = enabled;
    this.syncControlStates();
    this.renderFrame();
  }

  update(skin: LoadedSkin, lang: LanguageCode, theme: StudioTheme): void {
    this.skin = skin;
    this.lang = lang;
    this.theme = theme;
    this.renderUi();
    this.renderFrame();
  }

  private stepFrame(delta: number): void {
    if (!this.skin) return;
    this.playing = false;
    const count = this.renderer.getFrameCount(this.skin, this.state, this.direction);
    const cur = Math.floor(this.frameFloat);
    this.frameFloat = ((cur + delta) % count + count) % count;
    this.syncControlStates();
    this.renderFrame();
  }

  private startLoop(): void {
    if (this.rafId !== null) return;
    const tick = (now: number) => {
      this.rafId = requestAnimationFrame(tick);
      if (!this.active || !this.skin) return;
      const dtMs = Math.min(64, Math.max(0, now - this.lastTs));
      this.lastTs = now;

      if (this.playing) {
        const spec = this.skin.manifest.animations[this.state];
        const fps = spec?.fps ?? 24;
        const count = this.renderer.getFrameCount(this.skin, this.state, this.direction);
        // Simulate subtle velocity on walk/run so ear & tail springs flex visibly!
        const springVx = this.state === 'run' ? 540 : this.state === 'walk' ? 220 : 0;
        const springVy = Math.sin(now / 180) * (this.state === 'walk' || this.state === 'run' ? 140 : 12);
        this.renderer.updateSprings(dtMs * this.speed, springVx, springVy);

        this.frameFloat = (this.frameFloat + (dtMs / 1000) * fps * this.speed) % Math.max(1, count);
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
    const isDirectional = Boolean(this.skin?.manifest.animations[this.state]?.directional);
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
        this.direction = cell.dir!;
        this.syncCompass(false);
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

  private renderFrame(): void {
    if (!this.skin) return;
    const s = getStrings(this.lang);
    const rect = this.canvasFrameEl.getBoundingClientRect();
    const cssW = Math.max(280, Math.round(rect.width || 440));
    const cssH = Math.max(210, Math.round(rect.height || 330));
    const ctx = prepareHiDpiCanvas(this.canvasEl, cssW, cssH);
    if (!ctx) return;

    const effectiveDir = this.getEffectiveDirection();
    const isDirectional = Boolean(this.skin.manifest.animations[this.state]?.directional);
    const frameCount = this.renderer.getFrameCount(this.skin, this.state, effectiveDir);
    const frameIndex = ((Math.floor(this.frameFloat) % frameCount) + frameCount) % frameCount;
    const spec = this.skin.manifest.animations[this.state];
    const fps = spec?.fps ?? 24;

    // 1. Oval Turntable Disc with orbital direction indicator
    const cx = cssW * 0.5;
    const groundY = cssH * 0.78;
    const discRx = Math.min(138, cssW * 0.34);
    const discRy = Math.min(44, cssH * 0.14);
    this.renderer.renderTurntableBase(ctx, cx, groundY, discRx, discRy, effectiveDir, this.theme);

    // 2. Crisp 1:1 Character + optional 20-joint Show bones overlay
    const displaySize = Math.min(204, Math.round(cssH * 0.62));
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
    });

    // Show transparent note when Show bones is toggled on a pre-baked sheet animation (U10)
    this.bonesNoteEl.textContent =
      this.showBones && result.usedMode === 'sheet'
        ? s.mechanism.bonesSheetNote
        : s.mechanism.bonesSummary;

    // Update slider & counter
    this.sliderEl.max = String(Math.max(0, frameCount - 1));
    this.sliderEl.value = String(frameIndex);
    this.frameCounterEl.textContent = s.mechanism.frameOf(frameIndex + 1, frameCount);

    // Update Telemetry HUD (truthful fixed direction when directional: false — U10)
    const cm = CANONICAL_DIRECTION_MAP[effectiveDir] ?? CANONICAL_DIRECTION_MAP.S;
    const dirDisplay = isDirectional
      ? `${effectiveDir}${cm.flipX ? ' (flipX)' : ''}`
      : s.mechanism.fixedDirValue;
    const exprLabel =
      this.skin.rig?.expressions?.[result.expression]?.label?.[this.lang] ?? result.expression;
    const rows: [string, string][] = [
      [s.mechanism.telemetry.state, this.state],
      [s.mechanism.telemetry.direction, dirDisplay],
      [s.mechanism.telemetry.fps, `${Math.round(fps * this.speed)} / ${fps}`],
      [s.mechanism.telemetry.expression, exprLabel],
      [s.mechanism.telemetry.mode, result.usedMode],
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
