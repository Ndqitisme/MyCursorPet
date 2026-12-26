import {
  DIRECTIONS,
  SKIN_STATES,
  type Direction8,
  type LanguageCode,
  type LoadedSkin,
  type SkinState,
} from '@mycursorpet/web';
import { getStrings } from '../i18n/strings';
import { PetStageRenderer, prepareHiDpiCanvas } from '../render/petStageRenderer';
import { makeIcon } from '../ui/icons';

const VERIFY_BGS = ['#FFFFFF', '#EDEDED', '#1E1E1E', '#000000'] as const;
type VerifyBg = (typeof VERIFY_BGS)[number];
const DISPLAY_SIZES = [48, 64, 128] as const;
type TrueDisplaySize = (typeof DISPLAY_SIZES)[number];

export interface SpriteSheetCallbacks {
  onToast: (message: string, tone?: 'ok' | 'warn' | 'err') => void;
  onInspectInMechanism?: (state: SkinState, direction: Direction8, frameIndex: number) => void;
}

interface OverviewHoverTarget {
  state: SkinState;
  direction: Direction8;
  canvas: HTMLCanvasElement;
  cssW: number;
  cssH: number;
  displaySize: number;
  frameCount: number;
  fps: number;
  sampleIndices: number[];
  sampleCells: HTMLDivElement[];
  scrubFrame: number | null;
}

interface DetailPlayerState {
  state: SkinState;
  direction: Direction8;
  canvas: HTMLCanvasElement;
  playBtn: HTMLButtonElement;
  counterEl: HTMLSpanElement;
  frameCells: HTMLDivElement[];
  frameCount: number;
  fps: number;
  playing: boolean;
  frameFloat: number;
}

export class SpriteSheetTab {
  readonly el: HTMLElement;
  private toolbarEl!: HTMLDivElement;
  private contentEl!: HTMLDivElement;

  private skin!: LoadedSkin;
  private lang: LanguageCode = 'vi';
  private active = false;
  private selectedAnim: SkinState | null = null;
  private verifyBg: VerifyBg = '#EDEDED';
  private showBaseline = false;
  private displaySize: TrueDisplaySize = 64;
  private direction: Direction8 = 'S';
  private highlightedFrame: number | null = null;

  private reducedMotion = false;
  private reducedMotionMq: MediaQueryList | null = null;
  private rafId: number | null = null;
  private lastTickTs = 0;
  private hoverTarget: OverviewHoverTarget | null = null;
  private hoverPhaseMs = 0;
  private detailPlayer: DetailPlayerState | null = null;

  constructor(
    private renderer: PetStageRenderer,
    private callbacks: SpriteSheetCallbacks
  ) {
    this.el = document.createElement('section');
    this.el.className = 'tab-panel';
    this.el.id = 'panel-spritesheet';
    this.el.setAttribute('role', 'tabpanel');
    this.el.setAttribute('aria-labelledby', 'tab-spritesheet');

    this.reducedMotionMq = window.matchMedia?.('(prefers-reduced-motion: reduce)') ?? null;
    this.reducedMotion = Boolean(this.reducedMotionMq?.matches);
    this.reducedMotionMq?.addEventListener?.('change', this.handleReducedMotionChange);

    const view = document.createElement('div');
    view.className = 'spritesheet-view';

    this.toolbarEl = document.createElement('div');
    this.toolbarEl.className = 'ss-toolbar';

    this.contentEl = document.createElement('div');

    view.append(this.toolbarEl, this.contentEl);
    this.el.append(view);
  }

  private handleReducedMotionChange = (ev: MediaQueryListEvent): void => {
    this.reducedMotion = ev.matches;
    if (this.reducedMotion && this.detailPlayer) {
      this.detailPlayer.playing = false;
      this.syncDetailPlayButton();
    }
    this.syncRafState();
  };

  setActive(active: boolean): void {
    this.active = active;
    if (!active) {
      this.hoverTarget = null;
    }
    this.syncRafState();
  }

  update(skin: LoadedSkin, lang: LanguageCode): void {
    this.skin = skin;
    this.lang = lang;
    this.render();
  }

  private getEffectiveDirection(state: SkinState): Direction8 {
    return this.skin?.manifest.animations[state]?.directional ? this.direction : 'S';
  }

  private getAnimLabel(state: SkinState): string {
    const s = getStrings(this.lang);
    return (
      this.skin.manifest.actionLabels?.[state]?.[this.lang] ??
      this.skin.manifest.actionLabels?.[state]?.en ??
      s.defaultStateLabels[state]
    );
  }

  private isDarkBg(bg: VerifyBg): boolean {
    return bg === '#1E1E1E' || bg === '#000000';
  }

  private syncRafState(): void {
    const needsLoop =
      this.active &&
      !this.reducedMotion &&
      (Boolean(this.hoverTarget && this.hoverTarget.scrubFrame === null) ||
        Boolean(this.detailPlayer && this.detailPlayer.playing));

    if (needsLoop && this.rafId === null) {
      this.lastTickTs = performance.now();
      this.rafId = requestAnimationFrame(this.tick);
    } else if (!needsLoop && this.rafId !== null) {
      cancelAnimationFrame(this.rafId);
      this.rafId = null;
    }
  }

  private readonly tick = (now: number): void => {
    this.rafId = null;
    if (!this.active || !this.skin || this.reducedMotion) return;

    const dtMs = Math.min(64, Math.max(0, now - this.lastTickTs));
    this.lastTickTs = now;

    if (this.hoverTarget && this.hoverTarget.scrubFrame === null) {
      this.hoverPhaseMs += dtMs;
      const t = this.hoverTarget;
      const frameIndex =
        Math.floor((this.hoverPhaseMs / 1000) * t.fps) % Math.max(1, t.frameCount);
      this.drawPreviewCanvas(
        t.canvas,
        t.state,
        t.direction,
        frameIndex,
        t.frameCount,
        t.displaySize,
        t.cssW,
        t.cssH
      );
      this.highlightNearestSample(t, frameIndex);
    }

    if (this.detailPlayer && this.detailPlayer.playing) {
      const dp = this.detailPlayer;
      dp.frameFloat = (dp.frameFloat + (dtMs / 1000) * dp.fps) % Math.max(1, dp.frameCount);
      const frameIdx = Math.floor(dp.frameFloat);
      this.updateDetailPlayerFrame(frameIdx);
    }

    this.syncRafState();
  };

  private drawPreviewCanvas(
    canvas: HTMLCanvasElement,
    state: SkinState,
    direction: Direction8,
    frameIndex: number,
    frameCount: number,
    displaySize: number,
    cssW: number,
    cssH: number
  ): void {
    const ctx = prepareHiDpiCanvas(canvas, cssW, cssH);
    if (!ctx) return;
    this.renderer.renderPose(ctx, {
      skin: this.skin,
      state,
      direction,
      frameIndex,
      frameCount,
      displaySize,
      canvasWidth: cssW,
      canvasHeight: cssH,
      anchorY: Math.round(cssH * 0.86),
      showShadow: true,
      showBaseline: this.showBaseline,
      showEffects: true,
      showSpeechBubble: state === 'voice' && frameIndex >= Math.floor(frameCount * 0.2),
      language: this.lang,
    });
  }

  private highlightNearestSample(target: OverviewHoverTarget, frameIndex: number): void {
    let bestIdx = 0;
    let bestDist = Infinity;
    for (let i = 0; i < target.sampleIndices.length; i++) {
      const d = Math.abs(target.sampleIndices[i]! - frameIndex);
      if (d < bestDist) {
        bestDist = d;
        bestIdx = i;
      }
    }
    target.sampleCells.forEach((cell, idx) => {
      cell.classList.toggle('is-tracking', idx === bestIdx);
    });
  }

  private render(explicitFocusKey?: string | null): void {
    if (!this.skin) return;
    const activeEl = document.activeElement as HTMLElement | null;
    const hadFocusInside = Boolean(activeEl && this.el.contains(activeEl));
    const prevKey =
      explicitFocusKey !== undefined
        ? explicitFocusKey
        : hadFocusInside
          ? activeEl?.closest<HTMLElement>('[data-focus-key]')?.dataset.focusKey ?? null
          : null;

    this.hoverTarget = null;
    this.detailPlayer = null;

    this.renderToolbar();
    if (this.selectedAnim) {
      this.renderDetail(this.selectedAnim);
    } else {
      this.renderOverview();
    }

    this.syncRafState();

    // Preserve keyboard focus across DOM rebuilds (V2U2)
    if (prevKey) {
      const target = this.el.querySelector<HTMLElement>(`[data-focus-key="${CSS.escape(prevKey)}"]`);
      target?.focus();
    }
  }

  private renderToolbar(): void {
    const s = getStrings(this.lang);
    this.toolbarEl.replaceChildren();

    const left = document.createElement('div');
    left.className = 'ss-toolbar-left';

    if (this.selectedAnim) {
      const prevSelected = this.selectedAnim;
      const effectiveDir = this.getEffectiveDirection(this.selectedAnim);
      const backBtn = document.createElement('button');
      backBtn.type = 'button';
      backBtn.className = 'pill-btn pressable';
      backBtn.dataset.focusKey = 'back';
      backBtn.append(makeIcon('arrowLeft', 15), document.createTextNode(s.spritesheet.allAnimations));
      backBtn.addEventListener('click', () => {
        this.selectedAnim = null;
        this.highlightedFrame = null;
        this.render(`anim:${prevSelected}`);
      });

      const title = document.createElement('h2');
      title.className = 'ss-heading';
      title.textContent = this.getAnimLabel(this.selectedAnim);

      const frameCount = this.renderer.getFrameCount(this.skin, this.selectedAnim, effectiveDir);
      const mode = this.renderer.getEffectiveMode(this.skin, this.selectedAnim, effectiveDir);
      const spec = this.skin.manifest.animations[this.selectedAnim];
      const meta = document.createElement('span');
      meta.className = 'ss-meta-pill mono';
      meta.textContent = `${frameCount} ${s.spritesheet.framesUnit} · ${spec?.fps ?? 24} FPS · ${mode === 'sheet' ? s.spritesheet.modeSheet : s.spritesheet.modeRig}`;

      left.append(backBtn, title, meta);
    } else {
      const title = document.createElement('h2');
      title.className = 'ss-heading';
      title.textContent = s.spritesheet.overviewTitle;

      const meta = document.createElement('span');
      meta.className = 'ss-meta-pill tabular-nums';
      meta.textContent = s.spritesheet.overviewMeta(SKIN_STATES.length, DIRECTIONS.length);

      left.append(title, meta);
    }

    // Right Controls Cluster
    const controls = document.createElement('div');
    controls.className = 'ss-toolbar-controls';

    // 4 Verification Backgrounds
    const bgCluster = document.createElement('div');
    bgCluster.className = 'ss-control-cluster';
    const bgLabel = document.createElement('span');
    bgLabel.className = 'ss-cluster-label';
    bgLabel.textContent = s.spritesheet.bgLabel;

    const swatchGroup = document.createElement('div');
    swatchGroup.className = 'bg-swatch-group';
    swatchGroup.setAttribute('role', 'radiogroup');
    swatchGroup.setAttribute('aria-label', s.spritesheet.bgLabel);
    for (const bg of VERIFY_BGS) {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = `bg-swatch-btn pressable${this.verifyBg === bg ? ' is-active' : ''}`;
      btn.dataset.focusKey = `bg:${bg}`;
      btn.style.backgroundColor = bg;
      btn.style.setProperty('--swatch-bg', bg);
      const name = s.spritesheet.bgNames[bg] ?? bg;
      btn.title = name;
      btn.setAttribute('aria-label', name);
      btn.setAttribute('aria-checked', String(this.verifyBg === bg));
      btn.setAttribute('role', 'radio');
      btn.addEventListener('click', () => {
        this.verifyBg = bg;
        this.render(`bg:${bg}`);
      });
      swatchGroup.append(btn);
    }
    bgCluster.append(bgLabel, swatchGroup);

    // BaselineY guide toggle
    const baseBtn = document.createElement('button');
    baseBtn.type = 'button';
    baseBtn.className = `pill-btn pressable${this.showBaseline ? ' is-accent' : ''}`;
    baseBtn.dataset.focusKey = 'baseline';
    baseBtn.setAttribute('aria-pressed', String(this.showBaseline));
    baseBtn.append(makeIcon('ruler', 15), document.createTextNode(s.spritesheet.baselineLabel));
    baseBtn.addEventListener('click', () => {
      this.showBaseline = !this.showBaseline;
      this.render('baseline');
    });

    // Display size selector (48 / 64 / 128px)
    const sizeCluster = document.createElement('div');
    sizeCluster.className = 'ss-control-cluster';
    const sizeLabel = document.createElement('span');
    sizeLabel.className = 'ss-cluster-label';
    sizeLabel.textContent = s.spritesheet.sizeLabel;
    const sizeSeg = document.createElement('div');
    sizeSeg.className = 'mini-seg';
    for (const sz of DISPLAY_SIZES) {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = `mini-seg-btn mono pressable${this.displaySize === sz ? ' is-active' : ''}`;
      btn.dataset.focusKey = `size:${sz}`;
      btn.textContent = `${sz}px`;
      btn.setAttribute('aria-pressed', String(this.displaySize === sz));
      btn.addEventListener('click', () => {
        this.displaySize = sz;
        this.render(`size:${sz}`);
      });
      sizeSeg.append(btn);
    }
    sizeCluster.append(sizeLabel, sizeSeg);

    // Download PNG & JSON
    const dlPngBtn = document.createElement('button');
    dlPngBtn.type = 'button';
    dlPngBtn.className = 'pill-btn pressable';
    dlPngBtn.dataset.focusKey = 'dl:png';
    dlPngBtn.append(makeIcon('download', 14), document.createTextNode(s.spritesheet.downloadPng));
    dlPngBtn.addEventListener('click', () => this.downloadPng());

    const dlJsonBtn = document.createElement('button');
    dlJsonBtn.type = 'button';
    dlJsonBtn.className = 'pill-btn pressable';
    dlJsonBtn.dataset.focusKey = 'dl:json';
    dlJsonBtn.append(makeIcon('fileText', 14), document.createTextNode(s.spritesheet.downloadJson));
    dlJsonBtn.addEventListener('click', () => this.downloadJson());

    controls.append(bgCluster, baseBtn, sizeCluster, dlPngBtn, dlJsonBtn);
    this.toolbarEl.append(left, controls);
  }

  private renderOverview(): void {
    const s = getStrings(this.lang);
    const grid = document.createElement('div');
    grid.className = 'ss-overview-grid';

    const previewSize = Math.min(this.displaySize, 84);
    const cellW = Math.max(82, previewSize + 18);
    const cellH = Math.max(86, previewSize + 22);
    const bgClass = this.isDarkBg(this.verifyBg) ? 'is-bg-dark' : 'is-bg-light';

    for (const state of SKIN_STATES) {
      const effectiveDir = this.getEffectiveDirection(state);
      const card = document.createElement('button');
      card.type = 'button';
      card.className = 'ss-anim-card';
      card.dataset.focusKey = `anim:${state}`;
      card.title = s.spritesheet.hoverScrubHint;

      const head = document.createElement('div');
      head.className = 'ss-anim-head';

      const nameEl = document.createElement('span');
      nameEl.className = 'ss-anim-name';
      nameEl.textContent = this.getAnimLabel(state);

      const frameCount = this.renderer.getFrameCount(this.skin, state, effectiveDir);
      const spec = this.skin.manifest.animations[state];
      const fps = this.renderer.getPlaybackFps(this.skin, state, effectiveDir);
      const mode = this.renderer.getEffectiveMode(this.skin, state, effectiveDir);

      const tags = document.createElement('span');
      tags.className = 'ss-anim-tags';

      const stateCode = document.createElement('span');
      stateCode.className = 'ss-tag mono';
      stateCode.textContent = state;

      const metaTag = document.createElement('span');
      metaTag.className = 'ss-tag mono';
      metaTag.textContent = `${frameCount}f · ${spec?.fps ?? 24}fps · ${mode}`;

      tags.append(stateCode, metaTag);
      head.append(nameEl, tags);

      // Seamless single-surface strip (flattens card-inside-card chrome) with live preview + 4 sample frames
      const row = document.createElement('div');
      row.className = `ss-sample-row ${bgClass}`;
      row.style.backgroundColor = this.verifyBg;

      // Live compact preview slot (animates on hover or scrubs horizontally across the strip)
      const liveCell = document.createElement('div');
      liveCell.className = `ss-frame-cell ss-live-cell ${bgClass}`;
      const liveHalo = document.createElement('div');
      liveHalo.className = 'ss-frame-halo';
      const liveCanvas = document.createElement('canvas');
      liveCanvas.className = 'ss-frame-canvas';
      liveCanvas.style.width = `${cellW}px`;
      liveCanvas.style.height = `${cellH}px`;
      this.drawPreviewCanvas(
        liveCanvas,
        state,
        effectiveDir,
        0,
        frameCount,
        previewSize,
        cellW,
        cellH
      );
      const liveBadge = document.createElement('span');
      liveBadge.className = 'ss-live-badge';
      liveBadge.textContent = s.spritesheet.livePreview;
      liveCell.append(liveBadge, liveHalo, liveCanvas);
      row.append(liveCell);

      const sampleIndices = [0, 1, 2, 3].map((slot) =>
        frameCount <= 1 ? 0 : Math.round((slot / 3) * (frameCount - 1))
      );
      const sampleCells: HTMLDivElement[] = [];

      for (const frameIdx of sampleIndices) {
        const cell = this.makeFrameCell(
          state,
          effectiveDir,
          frameIdx,
          frameCount,
          previewSize,
          cellW,
          cellH,
          false,
          true
        );
        sampleCells.push(cell);
        row.append(cell);
      }

      const hoverObj: OverviewHoverTarget = {
        state,
        direction: effectiveDir,
        canvas: liveCanvas,
        cssW: cellW,
        cssH: cellH,
        displaySize: previewSize,
        frameCount,
        fps,
        sampleIndices,
        sampleCells,
        scrubFrame: null,
      };

      card.addEventListener('pointerenter', () => {
        this.hoverTarget = hoverObj;
        this.hoverPhaseMs = 0;
        hoverObj.scrubFrame = null;
        card.classList.add('is-previewing');
        this.syncRafState();
      });

      card.addEventListener('pointerleave', () => {
        if (this.hoverTarget === hoverObj) {
          this.hoverTarget = null;
        }
        hoverObj.scrubFrame = null;
        card.classList.remove('is-previewing');
        sampleCells.forEach((c) => c.classList.remove('is-tracking'));
        this.drawPreviewCanvas(
          liveCanvas,
          state,
          effectiveDir,
          0,
          frameCount,
          previewSize,
          cellW,
          cellH
        );
        this.syncRafState();
      });

      row.addEventListener('pointermove', (ev) => {
        if (ev.pointerType !== 'mouse' || frameCount <= 1) return;
        const rect = row.getBoundingClientRect();
        // Scrub when pointer moves over the 4 sample cells on the right
        const rel = (ev.clientX - rect.left) / Math.max(1, rect.width);
        if (rel > 0.22) {
          const norm = Math.max(0, Math.min(0.9999, (rel - 0.22) / 0.78));
          const scrubIdx = Math.floor(norm * frameCount);
          hoverObj.scrubFrame = scrubIdx;
          this.hoverTarget = hoverObj;
          this.drawPreviewCanvas(
            liveCanvas,
            state,
            effectiveDir,
            scrubIdx,
            frameCount,
            previewSize,
            cellW,
            cellH
          );
          this.highlightNearestSample(hoverObj, scrubIdx);
          this.syncRafState();
        } else if (hoverObj.scrubFrame !== null) {
          hoverObj.scrubFrame = null;
          this.hoverTarget = hoverObj;
          this.syncRafState();
        }
      });

      card.addEventListener('click', () => {
        this.selectedAnim = state;
        this.highlightedFrame = 0;
        this.render('back');
      });

      card.append(head, row);
      grid.append(card);
    }

    this.contentEl.replaceChildren(grid);
  }

  private renderDetail(state: SkinState): void {
    const s = getStrings(this.lang);
    const wrap = document.createElement('div');
    wrap.style.display = 'flex';
    wrap.style.flexDirection = 'column';
    wrap.style.gap = '16px';

    const animSpec = this.skin.manifest.animations[state];
    const effectiveDir = this.getEffectiveDirection(state);
    const frameCount = this.renderer.getFrameCount(this.skin, state, effectiveDir);
    const fps = this.renderer.getPlaybackFps(this.skin, state, effectiveDir);

    const detailBar = document.createElement('div');
    detailBar.className = 'ss-detail-bar';

    const dirStrip = document.createElement('div');
    dirStrip.className = 'ss-dir-strip';
    const dirLabel = document.createElement('span');
    dirLabel.className = 'ss-cluster-label';
    dirLabel.textContent = `${s.spritesheet.dirLabel}:`;
    dirStrip.append(dirLabel);

    const dirSeg = document.createElement('div');
    dirSeg.className = 'mini-seg';
    for (const d of DIRECTIONS) {
      const btn = document.createElement('button');
      btn.type = 'button';
      const isActive = effectiveDir === d;
      btn.className = `mini-seg-btn mono pressable${isActive ? ' is-active' : ''}`;
      btn.dataset.focusKey = `dir:${d}`;
      btn.textContent = d;
      btn.disabled = !animSpec?.directional && d !== 'S';
      btn.setAttribute('aria-pressed', String(isActive));
      btn.addEventListener('click', () => {
        this.direction = d;
        this.render(`dir:${d}`);
      });
      dirSeg.append(btn);
    }
    dirStrip.append(dirSeg);

    // Compact live strip preview docked right beside the direction strip
    const livePill = document.createElement('div');
    livePill.className = 'ss-detail-live';

    const liveStage = document.createElement('div');
    liveStage.className = `ss-detail-live-stage ${this.isDarkBg(this.verifyBg) ? 'is-bg-dark' : 'is-bg-light'}`;
    liveStage.style.backgroundColor = this.verifyBg;

    const liveCanvas = document.createElement('canvas');
    liveCanvas.className = 'ss-frame-canvas';
    liveCanvas.style.width = '64px';
    liveCanvas.style.height = '64px';
    liveStage.append(liveCanvas);

    const playBtn = document.createElement('button');
    playBtn.type = 'button';
    playBtn.className = 'icon-btn ss-live-play-btn pressable';
    playBtn.dataset.focusKey = 'detail-play';

    const counterEl = document.createElement('span');
    counterEl.className = 'ss-meta-pill mono tabular-nums';

    livePill.append(liveStage, playBtn, counterEl);
    detailBar.append(dirStrip, livePill);

    // 4x4 / N frame grid
    const grid = document.createElement('div');
    grid.className = `ss-detail-grid${this.displaySize === 128 ? ' size-128' : ''}`;

    const canvasDim = Math.max(120, this.displaySize + 28);
    const frameCells: HTMLDivElement[] = [];

    for (let i = 0; i < frameCount; i++) {
      const cell = this.makeFrameCell(
        state,
        effectiveDir,
        i,
        frameCount,
        this.displaySize,
        canvasDim,
        canvasDim,
        true,
        false
      );
      if (this.highlightedFrame === i) {
        cell.classList.add('is-highlighted');
      }
      cell.style.cursor = 'pointer';
      cell.addEventListener('click', () => {
        this.highlightedFrame = i;
        if (this.detailPlayer) {
          this.detailPlayer.playing = false;
          this.detailPlayer.frameFloat = i;
          this.syncDetailPlayButton();
          this.updateDetailPlayerFrame(i);
          this.syncRafState();
        }
      });
      cell.addEventListener('dblclick', () => {
        this.callbacks.onInspectInMechanism?.(state, effectiveDir, i);
      });
      frameCells.push(cell);
      grid.append(cell);
    }

    const startFrame = Math.min(frameCount - 1, Math.max(0, this.highlightedFrame ?? 0));
    this.detailPlayer = {
      state,
      direction: effectiveDir,
      canvas: liveCanvas,
      playBtn,
      counterEl,
      frameCells,
      frameCount,
      fps,
      playing: !this.reducedMotion && frameCount > 1,
      frameFloat: startFrame,
    };

    playBtn.addEventListener('click', () => {
      if (!this.detailPlayer) return;
      this.detailPlayer.playing = !this.detailPlayer.playing;
      this.syncDetailPlayButton();
      this.syncRafState();
    });

    this.syncDetailPlayButton();
    this.updateDetailPlayerFrame(startFrame);

    wrap.append(detailBar, grid);
    this.contentEl.replaceChildren(wrap);
  }

  private syncDetailPlayButton(): void {
    const dp = this.detailPlayer;
    if (!dp) return;
    const s = getStrings(this.lang);
    dp.playBtn.replaceChildren(makeIcon(dp.playing ? 'pause' : 'play', 15));
    const label = dp.playing ? s.mechanism.pause : s.mechanism.play;
    dp.playBtn.setAttribute('aria-label', label);
    dp.playBtn.title = label;
  }

  private updateDetailPlayerFrame(frameIdx: number): void {
    const dp = this.detailPlayer;
    if (!dp) return;
    const clamped = ((frameIdx % dp.frameCount) + dp.frameCount) % dp.frameCount;
    this.drawPreviewCanvas(
      dp.canvas,
      dp.state,
      dp.direction,
      clamped,
      dp.frameCount,
      50,
      64,
      64
    );
    dp.counterEl.textContent = `#${clamped + 1} / ${dp.frameCount}`;
    dp.frameCells.forEach((cell, idx) => {
      cell.classList.toggle('is-highlighted', idx === clamped);
    });
  }

  private makeFrameCell(
    state: SkinState,
    effectiveDir: Direction8,
    frameIndex: number,
    frameCount: number,
    displaySize: number,
    cssW: number,
    cssH: number,
    showIndexBadge: boolean,
    isStripCell: boolean
  ): HTMLDivElement {
    const cell = document.createElement('div');
    cell.className = `ss-frame-cell ${this.isDarkBg(this.verifyBg) ? 'is-bg-dark' : 'is-bg-light'}${isStripCell ? ' is-strip-cell' : ''}`;
    if (!isStripCell) {
      cell.style.backgroundColor = this.verifyBg;
    }

    const halo = document.createElement('div');
    halo.className = 'ss-frame-halo';

    const canvas = document.createElement('canvas');
    canvas.className = 'ss-frame-canvas';
    canvas.style.width = `${cssW}px`;
    canvas.style.height = `${cssH}px`;

    this.drawPreviewCanvas(
      canvas,
      state,
      effectiveDir,
      frameIndex,
      frameCount,
      displaySize,
      cssW,
      cssH
    );

    if (showIndexBadge) {
      const idxEl = document.createElement('span');
      idxEl.className = 'ss-frame-index';
      idxEl.textContent = `#${frameIndex + 1}`;
      cell.append(idxEl);
    }

    cell.append(halo, canvas);
    return cell;
  }

  private downloadPng(): void {
    const s = getStrings(this.lang);
    let dataUrl = '';
    let filename = '';

    if (this.selectedAnim) {
      const effectiveDir = this.getEffectiveDirection(this.selectedAnim);
      dataUrl = this.renderer.exportAnimationGridDataUrl(
        this.skin,
        this.selectedAnim,
        effectiveDir,
        Math.max(128, this.displaySize * 2),
        this.showBaseline
      );
      filename = `${this.skin.id}-${this.selectedAnim}-${effectiveDir}.png`;
    } else {
      // Overview screen exports the full 17-animation contact sheet PNG (U11)
      dataUrl = this.renderer.exportOverviewContactSheetDataUrl(
        this.skin,
        this.direction,
        this.lang,
        this.verifyBg,
        this.showBaseline
      );
      filename = `${this.skin.id}-spritesheet-overview.png`;
    }

    if (!dataUrl) return;
    const a = document.createElement('a');
    a.href = dataUrl;
    a.download = filename;
    a.click();
    this.callbacks.onToast(s.toast.downloadedPng(filename), 'ok');
  }

  private downloadJson(): void {
    const s = getStrings(this.lang);
    const effectiveDir = this.selectedAnim ? this.getEffectiveDirection(this.selectedAnim) : null;
    const payload = this.selectedAnim
      ? {
          skinId: this.skin.id,
          animation: this.selectedAnim,
          direction: effectiveDir,
          spec: this.skin.manifest.animations[this.selectedAnim],
          atlasFrames: this.skin.atlas?.frames?.[this.selectedAnim] ?? null,
          rigAnimation: this.skin.rig?.animations?.[this.selectedAnim] ?? null,
        }
      : {
          manifest: this.skin.manifest,
          atlas: this.skin.atlas,
        };

    const filename = this.selectedAnim
      ? `${this.skin.id}-${this.selectedAnim}-${effectiveDir}.json`
      : `${this.skin.id}-spritesheet.json`;
    const blob = new Blob([JSON.stringify(payload, null, 2)], { type: 'application/json' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = filename;
    a.click();
    window.setTimeout(() => URL.revokeObjectURL(url), 1000);
    this.callbacks.onToast(s.toast.downloadedJson(filename), 'ok');
  }

  destroy(): void {
    if (this.rafId !== null) {
      cancelAnimationFrame(this.rafId);
      this.rafId = null;
    }
    this.reducedMotionMq?.removeEventListener?.('change', this.handleReducedMotionChange);
  }
}
