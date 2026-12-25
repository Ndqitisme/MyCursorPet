import {
  createCursorPet,
  type ActId,
  type CursorMode,
  type CursorPetController,
  type LanguageCode,
  type LoadedSkin,
  type PetSnapshot,
  type SkinState,
} from '@mycursorpet/web';
import { getStrings } from '../i18n/strings';
import { PetStageRenderer, prepareHiDpiCanvas } from '../render/petStageRenderer';
import type { RegisteredSkinEntry } from '../services/skinRegistry';
import { makeIcon } from '../ui/icons';

interface DesktopFileItem {
  id: string;
  name: string;
  x: number;
  y: number;
  isCopy: boolean;
  tagColor: string | null;
  content: string;
  userEdited: boolean;
}

interface DockActionDef {
  id: string;
  previewState: SkinState;
  matchStates: readonly SkinState[];
  isSwitchSkin?: boolean;
  getLabel: (skin: LoadedSkin, lang: LanguageCode) => string;
}

const DOCK_ACTIONS: readonly DockActionDef[] = [
  {
    id: 'move',
    previewState: 'walk',
    matchStates: ['walk', 'run'],
    getLabel: (_skin, lang) => getStrings(lang).playground.dockMove,
  },
  {
    id: 'left_paw',
    previewState: 'left_paw',
    matchStates: ['left_paw'],
    getLabel: (_skin, lang) => getStrings(lang).playground.dockLeftClick,
  },
  {
    id: 'right_paw',
    previewState: 'right_paw',
    matchStates: ['right_paw'],
    getLabel: (_skin, lang) => getStrings(lang).playground.dockRightClick,
  },
  {
    id: 'both_paws',
    previewState: 'both_paws',
    matchStates: ['both_paws'],
    getLabel: (_skin, lang) => getStrings(lang).playground.dockMiddleClick,
  },
  {
    id: 'drag_toy',
    previewState: 'drag_toy',
    matchStates: ['drag_toy'],
    getLabel: (skin, lang) =>
      skin.manifest.actionLabels?.drag_toy?.[lang] ?? getStrings(lang).defaultStateLabels.drag_toy,
  },
  {
    id: 'loading',
    previewState: 'loading',
    matchStates: ['loading'],
    getLabel: (skin, lang) =>
      skin.manifest.actionLabels?.loading?.[lang] ?? getStrings(lang).defaultStateLabels.loading,
  },
  {
    id: 'roll',
    previewState: 'roll',
    matchStates: ['roll'],
    getLabel: (_skin, lang) => getStrings(lang).playground.dockScroll,
  },
  {
    id: 'voice',
    previewState: 'voice',
    matchStates: ['voice'],
    getLabel: (_skin, lang) => getStrings(lang).playground.dockVoice,
  },
  {
    id: 'purr_turn',
    previewState: 'purr_turn',
    matchStates: ['purr_turn'],
    getLabel: (_skin, lang) => getStrings(lang).playground.dockShakeGently,
  },
  {
    id: 'spin_fall',
    previewState: 'spin_fall',
    matchStates: ['spin_fall'],
    getLabel: (_skin, lang) => getStrings(lang).playground.dockShakeHard,
  },
  {
    id: 'rest',
    previewState: 'sleep',
    matchStates: ['sit', 'lie_down', 'sleep', 'wake_up', 'stretch'],
    getLabel: (_skin, lang) => getStrings(lang).playground.dockRest,
  },
  {
    id: 'switch_skin',
    previewState: 'idle',
    matchStates: [],
    isSwitchSkin: true,
    getLabel: (_skin, lang) => getStrings(lang).playground.dockSwitchSkin,
  },
];

const FINDER_TAG_COLORS = ['#EF4444', '#F97316', '#F5B731', '#22C55E', '#3B82F6', '#A855F7', '#94A3B8'];

export interface PlaygroundCallbacks {
  onSwitchNextSkin: () => void;
  onVolumeChange: (volume: number) => void;
  onToast: (message: string, tone?: 'ok' | 'warn' | 'err') => void;
}

export class PlaygroundTab {
  readonly el: HTMLElement;
  private stageEl!: HTMLDivElement;
  private statusBannerEl!: HTMLDivElement;
  private reducedMotionCanvasEl!: HTMLCanvasElement;
  private filesLayerEl!: HTMLDivElement;
  private propEl!: HTMLDivElement;
  private propVisualEl!: HTMLDivElement;
  private propHintEl!: HTMLSpanElement;
  private volumeRailEl!: HTMLDivElement;
  private volumeFillEl!: HTMLDivElement;
  private volumeIconEl!: HTMLDivElement;
  private volumeValEl!: HTMLSpanElement;
  private dockEl!: HTMLDivElement;
  private actRowEl!: HTMLDivElement;
  private dockButtons = new Map<string, HTMLButtonElement>();
  private contextMenuEl: HTMLDivElement | null = null;
  private contextMenuFileId: string | null = null;
  private contextMenuPos: { x: number; y: number } | null = null;
  private openNoteWinEl: HTMLDivElement | null = null;
  private openNoteFileId: string | null = null;
  private openInfoWinEl: HTMLDivElement | null = null;
  private openInfoFileId: string | null = null;

  private controller: CursorPetController | null = null;
  private skin!: LoadedSkin;
  private nextSkinEntry!: RegisteredSkinEntry;
  private lang: LanguageCode = 'vi';
  private mode: CursorMode = 'companion';
  private muted = false;
  private volume = 0.75;
  private active = true;
  private liveState: SkinState = 'idle';
  private reducedMotion = false;
  private restCycleIdx = 0;

  // Desktop files (snowball.txt + duplicates)
  private files: DesktopFileItem[] = [];
  private selectedFileId: string | null = null;
  private copyCounter = 0;

  // Physics state for draggable/throwable carrot or yarn ball
  private propX = 0;
  private propY = 0;
  private propVx = 0;
  private propVy = 0;
  private propAngle = 0;
  private propAngularVel = 0;
  private propDragging = false;
  private propLastPointerX = 0;
  private propLastPointerY = 0;
  private propLastTime = 0;
  private propInitialized = false;
  private propRafId: number | null = null;
  private propLastFrameTs = 0;
  private propChaseActive = false;

  // Volume drag state
  private volumeDragging = false;
  private lastVoicePingTs = 0;

  constructor(
    private renderer: PetStageRenderer,
    private callbacks: PlaygroundCallbacks
  ) {
    this.el = document.createElement('section');
    this.el.className = 'tab-panel';
    this.el.id = 'panel-playground';
    this.el.setAttribute('role', 'tabpanel');
    this.el.setAttribute('aria-labelledby', 'tab-playground');
    this.buildDom();
  }

  private buildDom(): void {
    this.stageEl = document.createElement('div');
    this.stageEl.className = 'playground-stage';
    this.stageEl.addEventListener('pointerdown', (ev) => {
      if (ev.target === this.stageEl) {
        this.selectedFileId = null;
        this.closeContextMenu();
        this.renderFiles();
      }
    });

    // Subtle top-center live status pill
    this.statusBannerEl = document.createElement('div');
    this.statusBannerEl.className = 'pg-status-banner';

    // Calm static stage canvas shown ONLY when OS prefers-reduced-motion: reduce is active
    this.reducedMotionCanvasEl = document.createElement('canvas');
    this.reducedMotionCanvasEl.className = 'pg-pet-canvas';
    this.reducedMotionCanvasEl.hidden = true;

    // Desktop files layer (snowball.txt, copies)
    this.filesLayerEl = document.createElement('div');
    this.filesLayerEl.className = 'desktop-files-layer';

    // Draggable Physics Prop (Carrot / Yarn ball)
    this.propEl = document.createElement('div');
    this.propEl.className = 'prop-toy';
    this.propEl.setAttribute('role', 'button');
    this.propEl.tabIndex = 0;
    this.propVisualEl = document.createElement('div');
    this.propHintEl = document.createElement('span');
    this.propHintEl.className = 'prop-toy-hint';
    this.propEl.append(this.propVisualEl, this.propHintEl);
    this.bindPropInteraction();

    // Left Vertical Volume Slider (inspired directly by sample1.mp4 00:24)
    const volWrap = document.createElement('div');
    volWrap.className = 'volume-rail-wrap';

    this.volumeRailEl = document.createElement('div');
    this.volumeRailEl.className = 'volume-rail';
    this.volumeRailEl.setAttribute('role', 'slider');
    this.volumeRailEl.setAttribute('aria-orientation', 'vertical');
    this.volumeRailEl.setAttribute('aria-valuemin', '0');
    this.volumeRailEl.setAttribute('aria-valuemax', '100');
    this.volumeRailEl.tabIndex = 0;

    this.volumeFillEl = document.createElement('div');
    this.volumeFillEl.className = 'volume-rail-fill';

    this.volumeIconEl = document.createElement('div');
    this.volumeIconEl.className = 'volume-rail-icon';

    this.volumeRailEl.append(this.volumeFillEl, this.volumeIconEl);

    this.volumeValEl = document.createElement('span');
    this.volumeValEl.className = 'volume-value-pill tabular-nums';

    volWrap.append(this.volumeRailEl, this.volumeValEl);
    this.bindVolumeInteraction();

    // Bottom 12-Action Dock
    const dockWrap = document.createElement('div');
    dockWrap.className = 'action-dock-wrap';

    this.dockEl = document.createElement('div');
    this.dockEl.className = 'action-dock';
    this.dockEl.setAttribute('role', 'toolbar');
    this.actRowEl = document.createElement('div');
    this.actRowEl.className = 'act-row';
    this.actRowEl.setAttribute('role', 'toolbar');
    dockWrap.append(this.actRowEl, this.dockEl);

    this.stageEl.append(
      this.statusBannerEl,
      this.reducedMotionCanvasEl,
      this.filesLayerEl,
      this.propEl,
      volWrap,
      dockWrap
    );
    this.el.append(this.stageEl);

    const rmMq = window.matchMedia?.('(prefers-reduced-motion: reduce)');
    this.reducedMotion = Boolean(rmMq?.matches);
    rmMq?.addEventListener?.('change', this.handleReducedMotionChange);
    window.addEventListener('resize', this.handleWindowResize);
  }

  private handleReducedMotionChange = (ev: MediaQueryListEvent): void => {
    this.reducedMotion = ev.matches;
    this.renderReducedMotionPet();
  };

  private handleWindowResize = (): void => {
    const rect = this.stageEl.getBoundingClientRect();
    const w = rect.width || window.innerWidth;
    const h = rect.height || window.innerHeight - 58;
    let movedAny = false;
    const placed: Array<{ x: number; y: number }> = [];
    for (const file of this.files) {
      let clampedX = Math.max(8, Math.min(w - 122, file.x));
      let clampedY = Math.max(16, Math.min(h - 210, file.y));
      for (const prev of placed) {
        if (Math.abs(clampedX - prev.x) < 60 && Math.abs(clampedY - prev.y) < 70) {
          clampedY = Math.min(h - 210, prev.y + 88);
        }
      }
      placed.push({ x: clampedX, y: clampedY });
      if (clampedX !== file.x || clampedY !== file.y) {
        file.x = clampedX;
        file.y = clampedY;
        movedAny = true;
      }
    }
    if (movedAny) this.renderFiles();
    this.clampFloatingWindow(this.openNoteWinEl);
    this.clampFloatingWindow(this.openInfoWinEl);
    this.clampPropToStage();
    this.positionPropDom();
    this.renderReducedMotionPet();
  };

  private clampFloatingWindow(win: HTMLDivElement | null): void {
    if (!win) return;
    const rect = this.stageEl.getBoundingClientRect();
    const w = rect.width || window.innerWidth;
    const h = rect.height || window.innerHeight - 58;
    const winW = Math.min(win.offsetWidth || 340, Math.max(240, w - 16));
    const winH = win.offsetHeight || 260;
    const curX = parseFloat(win.style.left) || 16;
    const curY = parseFloat(win.style.top) || 48;
    const nextX = Math.max(8, Math.min(Math.max(8, w - winW - 8), curX));
    const nextY = Math.max(12, Math.min(Math.max(12, h - Math.min(winH, h - 24) - 12), curY));
    win.style.left = `${Math.round(nextX)}px`;
    win.style.top = `${Math.round(nextY)}px`;
  }

  initLivePet(
    skin: LoadedSkin,
    nextSkinEntry: RegisteredSkinEntry,
    opts: { lang: LanguageCode; mode: CursorMode; muted: boolean; volume: number }
  ): void {
    this.skin = skin;
    this.nextSkinEntry = nextSkinEntry;
    this.lang = opts.lang;
    this.mode = opts.mode;
    this.muted = opts.muted;
    this.volume = opts.volume;

    this.initDefaultDesktopFiles();

    // Mount real @mycursorpet/web controller inside Shadow DOM overlay!
    this.controller = createCursorPet({
      skin,
      mode: opts.mode,
      scale: skin.manifest.displaySizePx ?? 64,
      volume: opts.volume,
      muted: opts.muted,
      language: opts.lang,
      allowTouch: true,
      hotkey: true,
      onStateChange: (snap) => this.handlePetStateChange(snap),
    });

    this.renderAll();
    requestAnimationFrame(() => {
      this.placeInitialPropAndFiles();
      this.startPropPhysicsLoop();
    });
  }

  private initDefaultDesktopFiles(): void {
    const s = getStrings(this.lang);
    const baseName = `${this.skin.id}.txt`;
    const defaultNote =
      this.skin.id === 'snowball' ? s.playground.noteContentSnowball : s.playground.noteContentDefault;

    if (this.files.length === 0) {
      this.files = [
        {
          id: 'primary-file',
          name: baseName,
          x: 0,
          y: 24,
          isCopy: false,
          tagColor: null,
          content: defaultNote,
          userEdited: false,
        },
      ];
    } else {
      // Update primary file name & content (when user has not manually edited it — U12)
      const primary = this.files.find((f) => f.id === 'primary-file');
      if (primary) {
        primary.name = baseName;
        if (!primary.userEdited) {
          primary.content = defaultNote;
        }
      }
    }
  }

  private placeInitialPropAndFiles(): void {
    const rect = this.stageEl.getBoundingClientRect();
    const w = rect.width || window.innerWidth;
    const h = rect.height || window.innerHeight - 58;

    const primary = this.files.find((f) => f.id === 'primary-file');
    if (primary && primary.x === 0) {
      primary.x = Math.max(16, w - 134);
      primary.y = 24;
      this.renderFiles();
    }

    if (!this.propInitialized) {
      this.propInitialized = true;
      this.propX = Math.round(w * 0.68);
      this.propY = Math.round(Math.min(h - 210, h * 0.56));
      this.clampPropToStage();
      this.positionPropDom();
    }
  }

  updateConfig(params: {
    skin: LoadedSkin;
    nextSkinEntry: RegisteredSkinEntry;
    lang: LanguageCode;
    mode: CursorMode;
    muted: boolean;
    volume: number;
  }): void {
    const skinChanged = this.skin?.id !== params.skin.id || this.skin !== params.skin;
    const langChanged = this.lang !== params.lang;
    this.skin = params.skin;
    this.nextSkinEntry = params.nextSkinEntry;
    this.lang = params.lang;
    this.mode = params.mode;
    this.muted = params.muted;
    this.volume = params.volume;

    if (skinChanged || langChanged) {
      this.initDefaultDesktopFiles();
    }

    if (this.controller) {
      if (skinChanged) void this.controller.setSkin(params.skin);
      this.controller.setMode(params.mode);
      this.controller.setMuted(params.muted);
      this.controller.setVolume(params.volume);
      this.controller.setLanguage(params.lang);
      this.controller.setScale(params.skin.manifest.displaySizePx ?? 64);
    }

    this.renderAll();

    // Sync open Note window, Info window, and Context Menu on skin/lang switch (U12 + B16)
    if (skinChanged || langChanged) {
      this.syncOpenWindows();
    }
    if (langChanged && this.contextMenuEl && this.contextMenuFileId && this.contextMenuPos) {
      const targetFile = this.files.find((f) => f.id === this.contextMenuFileId);
      if (targetFile) {
        this.openContextMenu(targetFile, this.contextMenuPos.x, this.contextMenuPos.y);
      }
    }
  }

  private syncOpenWindows(): void {
    if (this.openNoteWinEl && this.openNoteFileId) {
      const file = this.files.find((f) => f.id === this.openNoteFileId);
      if (file) {
        const titleEl = this.openNoteWinEl.querySelector('.mac-window-title');
        if (titleEl) titleEl.textContent = file.name;
        const ta = this.openNoteWinEl.querySelector<HTMLTextAreaElement>('.mac-note-textarea');
        if (ta && !file.userEdited) {
          ta.value = file.content;
        }
      }
    }
    if (this.openInfoWinEl && this.openInfoFileId) {
      const file = this.files.find((f) => f.id === this.openInfoFileId);
      if (file) {
        const left = parseFloat(this.openInfoWinEl.style.left);
        const top = parseFloat(this.openInfoWinEl.style.top);
        this.openInfoWindow(file, Number.isFinite(left) ? left : undefined, Number.isFinite(top) ? top : undefined);
      }
    }
  }

  setActive(active: boolean): void {
    this.active = active;
    this.controller?.setEnabled(active);
    if (!active) {
      this.closeContextMenu();
    }
  }

  triggerState(state: SkinState, opts?: { durationMs?: number | null }): void {
    this.controller?.triggerState(state, {
      durationMs: opts?.durationMs,
      volume: this.muted ? 0 : this.volume,
    });
    this.liveState = state;
    this.syncStatusBanner();
    this.syncDockActiveState();
  }

  private focusFinderFile(fileId?: string | null): void {
    const selector = fileId
      ? `.finder-file[data-file-id="${CSS.escape(fileId)}"]`
      : '.finder-file';
    const target =
      this.filesLayerEl.querySelector<HTMLElement>(selector) ??
      this.filesLayerEl.querySelector<HTMLElement>('.finder-file');
    target?.focus();
  }

  closePopups(): boolean {
    if (this.contextMenuEl) {
      const returnId = this.contextMenuFileId;
      this.closeContextMenu();
      this.focusFinderFile(returnId);
      return true;
    }
    if (this.openInfoWinEl) {
      const returnId = this.openInfoFileId;
      this.openInfoWinEl.remove();
      this.openInfoWinEl = null;
      this.openInfoFileId = null;
      this.focusFinderFile(returnId);
      return true;
    }
    if (this.openNoteWinEl) {
      const returnId = this.openNoteFileId;
      this.openNoteWinEl.remove();
      this.openNoteWinEl = null;
      this.openNoteFileId = null;
      this.focusFinderFile(returnId);
      return true;
    }
    return false;
  }

  private handlePetStateChange(snap: PetSnapshot): void {
    this.liveState = snap.state;
    this.syncStatusBanner();
    this.syncDockActiveState();
    this.renderReducedMotionPet();
  }

  private renderAll(): void {
    if (!this.skin) return;
    this.syncStatusBanner();
    this.renderFiles();
    this.renderPropVisual();
    this.syncVolumeUi();
    this.renderDock();
    this.syncDockActiveState();
    this.renderReducedMotionPet();
  }

  /**
   * When prefers-reduced-motion: reduce is active, @mycursorpet/web pauses involuntary chasing.
   * Render a calm, non-moving pose in the center of Playground so the pet stays visible & inspectable.
   */
  private renderReducedMotionPet(): void {
    if (!this.skin) return;
    if (!this.reducedMotion || !this.active) {
      this.reducedMotionCanvasEl.hidden = true;
      return;
    }
    this.reducedMotionCanvasEl.hidden = false;
    const rect = this.stageEl.getBoundingClientRect();
    const w = Math.max(320, Math.round(rect.width || window.innerWidth));
    const h = Math.max(320, Math.round(rect.height || window.innerHeight - 58));
    const ctx = prepareHiDpiCanvas(this.reducedMotionCanvasEl, w, h);
    if (!ctx) return;
    const count = this.renderer.getFrameCount(this.skin, this.liveState, 'S');
    const sampleFrame = this.liveState === 'idle' ? 0 : Math.floor(count * 0.35);
    this.renderer.renderPose(ctx, {
      skin: this.skin,
      state: this.liveState,
      direction: 'S',
      frameIndex: sampleFrame,
      frameCount: count,
      displaySize: Math.min(112, Math.max(76, Math.round(w * 0.1))),
      canvasWidth: w,
      canvasHeight: h,
      anchorY: Math.round(h * 0.56),
      showShadow: true,
      showEffects: true,
      showSpeechBubble: this.liveState === 'voice',
      language: this.lang,
    });
  }

  private syncStatusBanner(): void {
    if (!this.skin) return;
    const s = getStrings(this.lang);
    this.statusBannerEl.replaceChildren();

    const dot = document.createElement('span');
    dot.className = 'pg-status-dot';

    const text = document.createElement('span');
    const stateLabel =
      this.skin.manifest.actionLabels?.[this.liveState]?.[this.lang] ??
      s.defaultStateLabels[this.liveState];
    if (this.mode === 'replace') {
      text.textContent = s.playground.replaceHint;
    } else {
      const prefix = document.createTextNode(`${s.playground.statusPrefix} `);
      const strong = document.createElement('span');
      strong.className = 'pg-status-state';
      strong.textContent = stateLabel;
      text.append(prefix, strong);
    }
    this.statusBannerEl.append(dot, text);
  }

  // ---------------------------------------------------------------------------
  // macOS Desktop Files (snowball.txt + Context Menu + Draggable Note/Info Win)
  // ---------------------------------------------------------------------------

  private renderFiles(): void {
    const activeEl = document.activeElement as HTMLElement | null;
    const focusedFileId = activeEl?.closest<HTMLElement>('.finder-file')?.dataset.fileId ?? null;
    this.filesLayerEl.replaceChildren();
    for (const file of this.files) {
      const item = document.createElement('div');
      item.className = `finder-file${this.selectedFileId === file.id ? ' is-selected' : ''}`;
      item.dataset.fileId = file.id;
      item.style.left = `${file.x}px`;
      item.style.top = `${file.y}px`;
      item.setAttribute('role', 'button');
      item.tabIndex = 0;
      item.setAttribute('aria-label', file.name);

      const docIcon = document.createElement('div');
      docIcon.className = 'finder-doc-icon';
      const lines = document.createElement('div');
      lines.className = 'finder-doc-lines';
      lines.append(
        document.createElement('span'),
        document.createElement('span'),
        document.createElement('span')
      );
      const ext = document.createElement('span');
      ext.className = 'finder-doc-ext';
      ext.textContent = 'TXT';
      docIcon.append(lines, ext);

      const nameEl = document.createElement('span');
      nameEl.className = 'finder-file-name';
      if (file.tagColor) {
        const tagDot = document.createElement('span');
        tagDot.style.display = 'inline-block';
        tagDot.style.width = '7px';
        tagDot.style.height = '7px';
        tagDot.style.borderRadius = '50%';
        tagDot.style.background = file.tagColor;
        tagDot.style.marginRight = '4px';
        tagDot.style.verticalAlign = 'middle';
        nameEl.append(tagDot);
      }
      nameEl.append(document.createTextNode(file.name));

      item.append(docIcon, nameEl);

      // Click / Drag / Double-click / Right-click
      let dragging = false;
      let moved = false;
      let startX = 0;
      let startY = 0;
      let origX = file.x;
      let origY = file.y;

      item.addEventListener('pointerdown', (ev) => {
        if (ev.button !== 0) return;
        ev.stopPropagation();
        this.selectedFileId = file.id;
        this.closeContextMenu();
        this.filesLayerEl.querySelectorAll('.finder-file').forEach((n) => n.classList.remove('is-selected'));
        item.classList.add('is-selected');

        dragging = true;
        moved = false;
        startX = ev.clientX;
        startY = ev.clientY;
        origX = file.x;
        origY = file.y;
        item.setPointerCapture(ev.pointerId);
      });

      item.addEventListener('pointermove', (ev) => {
        if (!dragging) return;
        const dx = ev.clientX - startX;
        const dy = ev.clientY - startY;
        if (!moved && Math.hypot(dx, dy) > 5) {
          moved = true;
          item.classList.add('is-dragging');
          this.controller?.dispatchEvent({ type: 'drag_start', propId: file.id, dtMs: 16 });
        }
        if (moved) {
          const bounds = this.stageEl.getBoundingClientRect();
          file.x = Math.max(8, Math.min(bounds.width - 104, origX + dx));
          file.y = Math.max(8, Math.min(bounds.height - 210, origY + dy));
          item.style.left = `${file.x}px`;
          item.style.top = `${file.y}px`;
        }
      });

      const endFileDrag = () => {
        if (!dragging) return;
        dragging = false;
        item.classList.remove('is-dragging');
        if (moved) {
          this.controller?.dispatchEvent({ type: 'drag_end', dtMs: 16 });
        }
      };
      item.addEventListener('pointerup', endFileDrag);
      item.addEventListener('pointercancel', endFileDrag);

      item.addEventListener('dblclick', (ev) => {
        ev.stopPropagation();
        this.openNoteWindow(file);
      });

      item.addEventListener('keydown', (ev) => {
        if (ev.key === 'Enter' || ev.key === ' ') {
          ev.preventDefault();
          this.openNoteWindow(file);
        } else if (ev.key === 'ContextMenu' || (ev.shiftKey && ev.key === 'F10')) {
          ev.preventDefault();
          const r = item.getBoundingClientRect();
          this.openContextMenu(file, r.left + r.width * 0.5, r.top + r.height * 0.5);
        }
      });

      item.addEventListener('contextmenu', (ev) => {
        ev.preventDefault();
        ev.stopPropagation();
        this.selectedFileId = file.id;
        this.renderFiles();
        this.openContextMenu(file, ev.clientX, ev.clientY);
      });

      this.filesLayerEl.append(item);
    }
    if (focusedFileId) {
      this.focusFinderFile(focusedFileId);
    }
  }

  private openContextMenu(file: DesktopFileItem, clientX: number, clientY: number): void {
    this.closeContextMenu();
    const s = getStrings(this.lang);

    const menu = document.createElement('div');
    menu.className = 'mac-context-menu';
    menu.setAttribute('role', 'menu');

    const makeItem = (
      label: string,
      iconKey: 'fileText' | 'copyPlus' | 'info' | 'trash',
      shortcut: string,
      onClick: () => void,
      danger = false
    ) => {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = `mac-menu-item${danger ? ' is-danger' : ''}`;
      btn.setAttribute('role', 'menuitem');

      const left = document.createElement('span');
      left.className = 'mac-menu-item-left';
      left.append(makeIcon(iconKey, 14), document.createTextNode(label));

      const sc = document.createElement('span');
      sc.className = 'mac-menu-shortcut';
      sc.textContent = shortcut;

      btn.append(left, sc);
      btn.addEventListener('click', (ev) => {
        ev.stopPropagation();
        this.closeContextMenu();
        onClick();
      });
      return btn;
    };

    menu.append(
      makeItem(s.playground.fileMenuOpen, 'fileText', '⌘O', () => this.openNoteWindow(file)),
      makeItem(s.playground.fileMenuDuplicate, 'copyPlus', '⌘D', () => this.duplicateFile(file)),
      makeItem(s.playground.fileMenuInfo, 'info', '⌘I', () => this.openInfoWindow(file))
    );

    if (file.isCopy) {
      const sepDelete = document.createElement('div');
      sepDelete.className = 'mac-menu-sep';
      menu.append(
        sepDelete,
        makeItem(
          s.playground.fileMenuDeleteCopy,
          'trash',
          '⌫',
          () => {
            this.files = this.files.filter((f) => f.id !== file.id);
            this.renderFiles();
          },
          true
        )
      );
    }

    const sepTags = document.createElement('div');
    sepTags.className = 'mac-menu-sep';
    const tagsRow = document.createElement('div');
    tagsRow.className = 'mac-menu-tags';
    tagsRow.title = s.playground.fileMenuTags;

    for (const color of FINDER_TAG_COLORS) {
      const dot = document.createElement('button');
      dot.type = 'button';
      dot.className = 'mac-tag-dot';
      dot.style.backgroundColor = color;
      dot.style.setProperty('--tag-color', color);
      dot.setAttribute('aria-label', `${s.playground.fileMenuTags} ${color}`);
      dot.addEventListener('click', (ev) => {
        ev.stopPropagation();
        file.tagColor = file.tagColor === color ? null : color;
        this.closeContextMenu();
        this.renderFiles();
      });
      tagsRow.append(dot);
    }

    menu.append(sepTags, tagsRow);
    document.body.append(menu);

    // Clamp menu cleanly inside viewport
    const mw = menu.offsetWidth || 224;
    const mh = menu.offsetHeight || 168;
    const left = Math.max(8, Math.min(window.innerWidth - mw - 8, clientX));
    const top = Math.max(8, Math.min(window.innerHeight - mh - 8, clientY));
    menu.style.left = `${left}px`;
    menu.style.top = `${top}px`;

    this.contextMenuEl = menu;
    this.contextMenuFileId = file.id;
    this.contextMenuPos = { x: left, y: top };
    const firstItem = menu.querySelector('button');
    firstItem?.focus();
  }

  private closeContextMenu(): void {
    if (this.contextMenuEl) {
      this.contextMenuEl.remove();
      this.contextMenuEl = null;
      this.contextMenuFileId = null;
      this.contextMenuPos = null;
    }
  }

  private duplicateFile(source: DesktopFileItem): void {
    const s = getStrings(this.lang);
    this.copyCounter += 1;
    const stem = source.name.replace(/\.txt$/i, '').replace(/ copy(?: \d+)?$/i, '');
    const copyName =
      this.copyCounter === 1 ? `${stem} copy.txt` : `${stem} copy ${this.copyCounter}.txt`;
    const rect = this.stageEl.getBoundingClientRect();
    const newX = Math.max(76, Math.min((rect.width || 900) - 120, source.x - 110 - (this.copyCounter % 3) * 26));
    const newY = Math.max(24, Math.min((rect.height || 500) - 220, source.y + (this.copyCounter % 3) * 18));

    const copy: DesktopFileItem = {
      id: `copy-${Date.now()}-${this.copyCounter}`,
      name: copyName,
      x: newX,
      y: newY,
      isCopy: true,
      tagColor: source.tagColor,
      content: source.content,
      userEdited: source.userEdited,
    };
    this.files.push(copy);
    this.selectedFileId = copy.id;
    this.renderFiles();
    this.controller?.triggerState('purr_turn', { volume: this.muted ? 0 : this.volume });
    this.callbacks.onToast(s.toast.duplicatedFile(copyName), 'ok');
  }

  private makeDraggableMacWindow(
    title: string,
    initX: number,
    initY: number,
    onClose: () => void
  ): { win: HTMLDivElement; bodyHost: HTMLDivElement } {
    const win = document.createElement('div');
    win.className = 'mac-window';
    win.style.left = `${initX}px`;
    win.style.top = `${initY}px`;

    const bar = document.createElement('div');
    bar.className = 'mac-window-titlebar';

    const lights = document.createElement('div');
    lights.className = 'mac-traffic-lights';

    const closeDot = document.createElement('button');
    closeDot.type = 'button';
    closeDot.className = 'mac-dot mac-dot-close';
    closeDot.setAttribute('aria-label', 'Close');
    closeDot.addEventListener('click', (ev) => {
      ev.stopPropagation();
      onClose();
    });

    const minDot = document.createElement('span');
    minDot.className = 'mac-dot mac-dot-min';
    const maxDot = document.createElement('span');
    maxDot.className = 'mac-dot mac-dot-max';
    lights.append(closeDot, minDot, maxDot);

    const titleEl = document.createElement('span');
    titleEl.className = 'mac-window-title';
    titleEl.textContent = title;

    const spacer = document.createElement('span');
    spacer.className = 'mac-window-spacer';

    bar.append(lights, titleEl, spacer);

    // Drag window by titlebar
    let dragging = false;
    let startX = 0;
    let startY = 0;
    let baseX = initX;
    let baseY = initY;

    bar.addEventListener('pointerdown', (ev) => {
      if ((ev.target as HTMLElement).closest('button')) return;
      dragging = true;
      startX = ev.clientX;
      startY = ev.clientY;
      baseX = parseFloat(win.style.left) || initX;
      baseY = parseFloat(win.style.top) || initY;
      bar.setPointerCapture(ev.pointerId);
    });
    bar.addEventListener('pointermove', (ev) => {
      if (!dragging) return;
      const stageRect = this.stageEl.getBoundingClientRect();
      const nx = Math.max(8, Math.min(stageRect.width - win.offsetWidth - 8, baseX + (ev.clientX - startX)));
      const ny = Math.max(8, Math.min(stageRect.height - 100, baseY + (ev.clientY - startY)));
      win.style.left = `${nx}px`;
      win.style.top = `${ny}px`;
    });
    const endWinDrag = () => {
      dragging = false;
    };
    bar.addEventListener('pointerup', endWinDrag);
    bar.addEventListener('pointercancel', endWinDrag);

    const bodyHost = document.createElement('div');
    win.append(bar, bodyHost);
    return { win, bodyHost };
  }

  private openNoteWindow(file: DesktopFileItem): void {
    this.openNoteWinEl?.remove();
    const stageRect = this.stageEl.getBoundingClientRect();
    const w = stageRect.width || window.innerWidth;
    const h = stageRect.height || window.innerHeight - 58;
    const estW = Math.min(360, Math.max(240, w - 16));
    const initX = Math.max(8, Math.round((w - estW) * 0.5));
    const initY = Math.max(48, Math.round((h - 320) * 0.34));

    const { win, bodyHost } = this.makeDraggableMacWindow(file.name, initX, initY, () => {
      const returnId = this.openNoteFileId;
      win.remove();
      this.openNoteWinEl = null;
      this.openNoteFileId = null;
      this.focusFinderFile(returnId);
    });

    const textarea = document.createElement('textarea');
    textarea.className = 'mac-note-textarea';
    textarea.value = file.content;
    textarea.setAttribute('aria-label', file.name);
    textarea.addEventListener('input', () => {
      file.content = textarea.value;
      file.userEdited = true;
    });
    bodyHost.append(textarea);

    this.stageEl.append(win);
    this.openNoteWinEl = win;
    this.openNoteFileId = file.id;
    this.clampFloatingWindow(win);
    textarea.focus();
  }

  private openInfoWindow(file: DesktopFileItem, keepX?: number, keepY?: number): void {
    this.openInfoWinEl?.remove();
    const s = getStrings(this.lang);
    const stageRect = this.stageEl.getBoundingClientRect();
    const w = stageRect.width || window.innerWidth;
    const h = stageRect.height || window.innerHeight - 58;
    const estW = Math.min(360, Math.max(240, w - 16));
    const initX = keepX ?? Math.max(8, Math.round((w - estW) * 0.56));
    const initY = keepY ?? Math.max(54, Math.round((h - 340) * 0.28));

    const { win, bodyHost } = this.makeDraggableMacWindow(
      `${file.name} — ${s.playground.infoTitleSuffix}`,
      initX,
      initY,
      () => {
        const returnId = this.openInfoFileId;
        win.remove();
        this.openInfoWinEl = null;
        this.openInfoFileId = null;
        this.focusFinderFile(returnId);
      }
    );

    const infoBody = document.createElement('div');
    infoBody.className = 'mac-info-body';

    const hero = document.createElement('div');
    hero.className = 'mac-info-hero';
    const miniCanvas = document.createElement('canvas');
    miniCanvas.style.width = '52px';
    miniCanvas.style.height = '52px';
    const ctx = prepareHiDpiCanvas(miniCanvas, 52, 52);
    if (ctx) {
      this.renderer.renderPose(ctx, {
        skin: this.skin,
        state: 'sit',
        direction: 'S',
        frameIndex: 0,
        frameCount: 16,
        displaySize: 46,
        canvasWidth: 52,
        canvasHeight: 52,
        anchorY: 46,
        showShadow: true,
      });
    }
    const heroText = document.createElement('div');
    const titleStrong = document.createElement('div');
    titleStrong.style.fontWeight = '700';
    titleStrong.textContent = file.name;
    const descSmall = document.createElement('div');
    descSmall.style.fontSize = '12px';
    descSmall.style.color = 'var(--text-secondary)';
    descSmall.textContent = this.skin.manifest.description[this.lang] ?? this.skin.manifest.description.en;
    heroText.append(titleStrong, descSmall);
    hero.append(miniCanvas, heroText);

    const grid = document.createElement('div');
    grid.className = 'mac-info-grid';
    const pairs: [string, string][] = [
      [s.playground.infoKind, s.playground.infoKindVal],
      [s.playground.infoSkin, this.skin.manifest.name[this.lang] ?? this.skin.manifest.name.en],
      [s.playground.infoVersion, `v${this.skin.manifest.version}`],
      [s.playground.infoAnims, '17 × 8'],
      [s.playground.infoSize, `${this.skin.manifest.displaySizePx}px`],
      [s.playground.infoProp, this.skin.manifest.prop.label[this.lang] ?? this.skin.manifest.prop.id],
      [s.playground.infoLicense, this.skin.manifest.license ?? 'MIT'],
    ];

    for (const [k, v] of pairs) {
      const kEl = document.createElement('span');
      kEl.className = 'mac-info-key';
      kEl.textContent = k;
      const vEl = document.createElement('span');
      vEl.className = 'mac-info-val';
      vEl.textContent = v;
      grid.append(kEl, vEl);
    }

    infoBody.append(hero, grid);
    bodyHost.append(infoBody);

    this.stageEl.append(win);
    this.openInfoWinEl = win;
    this.openInfoFileId = file.id;
    this.clampFloatingWindow(win);
  }

  // ---------------------------------------------------------------------------
  // Physics Draggable & Throwable Prop (Carrot / Yarn Ball)
  // ---------------------------------------------------------------------------

  private renderPropVisual(): void {
    const s = getStrings(this.lang);
    const propLabel = this.skin.manifest.prop.label[this.lang] ?? this.skin.manifest.prop.label.en;
    this.propEl.setAttribute('aria-label', `${propLabel} — ${s.playground.propDragHint}`);
    this.propHintEl.textContent = `${propLabel} · ${s.playground.propDragHint}`;

    this.propVisualEl.replaceChildren();
    const canvas = document.createElement('canvas');
    canvas.style.width = '58px';
    canvas.style.height = '58px';
    const ctx = prepareHiDpiCanvas(canvas, 58, 58);
    if (ctx && this.skin.propImage) {
      ctx.drawImage(this.skin.propImage, 3, 3, 52, 52);
    }
    this.propVisualEl.append(canvas);
  }

  private bindPropInteraction(): void {
    this.propEl.addEventListener('pointerdown', (ev) => {
      if (ev.button !== 0) return;
      ev.stopPropagation();
      this.propDragging = true;
      this.propChaseActive = false;
      this.propVx = 0;
      this.propVy = 0;
      this.propLastPointerX = ev.clientX;
      this.propLastPointerY = ev.clientY;
      this.propLastTime = performance.now();
      this.propEl.classList.add('is-dragging');
      this.propEl.setPointerCapture(ev.pointerId);
      this.controller?.dispatchEvent({
        type: 'drag_start',
        propId: this.skin?.manifest.prop.id ?? 'carrot',
        dtMs: 16,
      });
    });

    this.propEl.addEventListener('pointermove', (ev) => {
      if (!this.propDragging) return;
      const now = performance.now();
      const dt = Math.max(8, now - this.propLastTime) / 1000;
      const dx = ev.clientX - this.propLastPointerX;
      const dy = ev.clientY - this.propLastPointerY;

      this.propX += dx;
      this.propY += dy;
      this.clampPropToStage();

      // Exponential smoothing on throw velocity
      const instVx = dx / dt;
      const instVy = dy / dt;
      this.propVx = this.propVx * 0.55 + instVx * 0.45;
      this.propVy = this.propVy * 0.55 + instVy * 0.45;
      this.propAngularVel = Math.max(-14, Math.min(14, dx * 0.25));

      this.propLastPointerX = ev.clientX;
      this.propLastPointerY = ev.clientY;
      this.propLastTime = now;
      this.positionPropDom();
    });

    const releaseProp = () => {
      if (!this.propDragging) return;
      this.propDragging = false;
      this.propEl.classList.remove('is-dragging');
      const speed = Math.hypot(this.propVx, this.propVy);
      if (speed > 140) {
        // Pet chases the tossed prop!
        this.propChaseActive = true;
        this.controller?.triggerState('drag_toy', {
          durationMs: 950,
          volume: this.muted ? 0 : this.volume,
        });
      } else {
        this.controller?.dispatchEvent({ type: 'drag_end', dtMs: 16 });
      }
    };
    this.propEl.addEventListener('pointerup', releaseProp);
    this.propEl.addEventListener('pointercancel', releaseProp);

    // Keyboard toss support
    this.propEl.addEventListener('keydown', (ev) => {
      if (ev.key === 'Enter' || ev.key === ' ') {
        ev.preventDefault();
        this.propVx = (Math.random() > 0.5 ? 1 : -1) * 480;
        this.propVy = -340;
        this.propAngularVel = 9;
        this.propChaseActive = true;
        this.controller?.triggerState('drag_toy', {
          durationMs: 900,
          volume: this.muted ? 0 : this.volume,
        });
      }
    });
  }

  private clampPropToStage(): void {
    const rect = this.stageEl.getBoundingClientRect();
    const w = rect.width || window.innerWidth;
    const h = rect.height || window.innerHeight - 58;
    const minX = 64;
    const maxX = Math.max(minX, w - 76);
    const minY = 56;
    const maxY = Math.max(minY, h - 188);

    if (this.propX < minX) {
      this.propX = minX;
      this.propVx = Math.abs(this.propVx) * 0.72;
    } else if (this.propX > maxX) {
      this.propX = maxX;
      this.propVx = -Math.abs(this.propVx) * 0.72;
    }
    if (this.propY < minY) {
      this.propY = minY;
      this.propVy = Math.abs(this.propVy) * 0.72;
    } else if (this.propY > maxY) {
      this.propY = maxY;
      this.propVy = -Math.abs(this.propVy) * 0.72;
    }
  }

  private positionPropDom(): void {
    this.propEl.style.transform = `translate3d(${Math.round(this.propX)}px, ${Math.round(this.propY)}px, 0) rotate(${this.propAngle.toFixed(2)}rad)`;
  }

  private startPropPhysicsLoop(): void {
    if (this.propRafId !== null) return;
    this.propLastFrameTs = performance.now();
    const step = (now: number) => {
      this.propRafId = requestAnimationFrame(step);
      const dt = Math.min(0.05, Math.max(0.001, (now - this.propLastFrameTs) / 1000));
      this.propLastFrameTs = now;

      if (!this.active || this.propDragging) return;
      const speed = Math.hypot(this.propVx, this.propVy);
      if (speed > 6 || Math.abs(this.propAngularVel) > 0.05) {
        this.propX += this.propVx * dt;
        this.propY += this.propVy * dt;
        this.propAngle += this.propAngularVel * dt;

        // Smooth friction & wall bounce
        const friction = Math.pow(0.08, dt);
        this.propVx *= friction;
        this.propVy *= friction;
        this.propAngularVel *= Math.pow(0.12, dt);

        this.clampPropToStage();
        this.positionPropDom();

        // When tossed prop settles, release drag_toy cleanly
        if (this.propChaseActive && Math.hypot(this.propVx, this.propVy) < 28) {
          this.propChaseActive = false;
          this.controller?.dispatchEvent({ type: 'drag_end', dtMs: 16 });
        }
      }
    };
    this.propRafId = requestAnimationFrame(step);
  }

  // ---------------------------------------------------------------------------
  // Left Vertical Volume Slider (triggers voice + comic speech bubble!)
  // ---------------------------------------------------------------------------

  private bindVolumeInteraction(): void {
    const applyFromClientY = (clientY: number, emitVoice: boolean) => {
      const rect = this.volumeRailEl.getBoundingClientRect();
      const ratio = 1 - (clientY - rect.top) / Math.max(1, rect.height);
      const clamped = Math.max(0, Math.min(1, ratio));
      this.volume = clamped;
      this.callbacks.onVolumeChange(clamped);
      this.syncVolumeUi();

      const now = performance.now();
      if (emitVoice && clamped > 0.01 && now - this.lastVoicePingTs > 420) {
        this.lastVoicePingTs = now;
        this.controller?.triggerState('voice', { volume: clamped });
      }
    };

    this.volumeRailEl.addEventListener('pointerdown', (ev) => {
      ev.stopPropagation();
      this.volumeDragging = true;
      this.volumeRailEl.setPointerCapture(ev.pointerId);
      applyFromClientY(ev.clientY, true);
    });

    this.volumeRailEl.addEventListener('pointermove', (ev) => {
      if (!this.volumeDragging) return;
      applyFromClientY(ev.clientY, true);
    });

    const endVol = () => {
      this.volumeDragging = false;
    };
    this.volumeRailEl.addEventListener('pointerup', endVol);
    this.volumeRailEl.addEventListener('pointercancel', endVol);

    this.volumeRailEl.addEventListener('keydown', (ev) => {
      let next = this.volume;
      if (ev.key === 'ArrowUp' || ev.key === 'ArrowRight') next = Math.min(1, this.volume + 0.1);
      else if (ev.key === 'ArrowDown' || ev.key === 'ArrowLeft') next = Math.max(0, this.volume - 0.1);
      else return;
      ev.preventDefault();
      this.volume = next;
      this.callbacks.onVolumeChange(next);
      this.syncVolumeUi();
      if (next > 0.01) {
        this.controller?.triggerState('voice', { volume: next });
      }
    });
  }

  private syncVolumeUi(): void {
    const s = getStrings(this.lang);
    const pct = this.muted ? 0 : Math.round(this.volume * 100);
    this.volumeRailEl.classList.toggle('is-muted', this.muted || pct === 0);
    this.volumeRailEl.setAttribute('aria-label', s.playground.volumeLabel);
    this.volumeRailEl.setAttribute('aria-valuenow', String(pct));
    this.volumeFillEl.style.height = `${pct}%`;
    this.volumeIconEl.replaceChildren(makeIcon(this.muted || pct === 0 ? 'volumeOff' : 'volumeOn', 16));
    this.volumeValEl.textContent = `${pct}%`;
  }

  // ---------------------------------------------------------------------------
  // Bottom 12-Action Dock (with live Honey Gold Oval Halo)
  // ---------------------------------------------------------------------------

  /** Extra movements the skin declares; they are played on top of the 17 states. */
  private renderActRow(): void {
    const { actsLabel, acts } = getStrings(this.lang).playground;
    const ids = Object.keys(this.skin.manifest.acts?.clips ?? {}) as ActId[];
    this.actRowEl.hidden = ids.length === 0;
    this.actRowEl.setAttribute('aria-label', actsLabel);
    const title = document.createElement('span');
    title.className = 'act-row-label';
    title.textContent = actsLabel;
    this.actRowEl.replaceChildren(
      title,
      ...ids.map((id) => {
        const btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'pill-btn pressable';
        btn.dataset.act = id;
        btn.textContent = acts[id];
        btn.addEventListener('click', () => {
          this.controller?.triggerState('idle');
          this.controller?.playAct(id);
        });
        return btn;
      })
    );
  }

  private renderDock(): void {
    this.renderActRow();
    const activeEl = document.activeElement as HTMLElement | null;
    const focusedAction = activeEl?.closest<HTMLElement>('.dock-item')?.dataset.action ?? null;
    this.dockEl.replaceChildren();
    this.dockButtons.clear();

    for (const action of DOCK_ACTIONS) {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'dock-item';
      btn.dataset.action = action.id;

      const thumbWrap = document.createElement('div');
      thumbWrap.className = 'dock-thumb-wrap';

      const halo = document.createElement('div');
      halo.className = 'dock-halo';

      const canvas = document.createElement('canvas');
      canvas.className = 'dock-thumb-canvas';
      canvas.style.width = '52px';
      canvas.style.height = '52px';

      const targetSkin = (action.isSwitchSkin && this.nextSkinEntry.skin) || this.skin;
      const ctx = prepareHiDpiCanvas(canvas, 52, 52);
      if (action.isSwitchSkin && !this.nextSkinEntry.skin) {
        // The next skin's pictures are not loaded: its portrait stands in
        const face = new Image();
        face.onload = () => ctx?.drawImage(face, 5, 4, 42, 42);
        face.src = this.nextSkinEntry.avatarUrl ?? '';
      } else if (ctx) {
        const previewDir = action.previewState === 'walk' ? 'W' : 'S';
        const count = this.renderer.getFrameCount(targetSkin, action.previewState, previewDir);
        const poseFrame =
          action.previewState === 'left_paw' ||
          action.previewState === 'right_paw' ||
          action.previewState === 'both_paws'
            ? Math.floor(count * 0.42)
            : action.previewState === 'purr_turn' || action.previewState === 'spin_fall'
              ? Math.floor(count * 0.45)
              : Math.floor(count * 0.28);
        this.renderer.renderPose(ctx, {
          skin: targetSkin,
          state: action.previewState,
          direction: previewDir,
          frameIndex: poseFrame,
          frameCount: count,
          displaySize: 44,
          canvasWidth: 52,
          canvasHeight: 52,
          anchorY: 46,
          showShadow: false,
          showEffects:
            action.previewState === 'sleep' ||
            action.previewState === 'spin_fall' ||
            action.previewState === 'purr_turn' ||
            action.previewState === 'left_paw' ||
            action.previewState === 'right_paw' ||
            action.previewState === 'both_paws',
          showSpeechBubble: false,
          language: this.lang,
        });

        // Overlay mini prop in Dock for rig-only drag_toy skins (sheet skins already draw the prop) (U9)
        if (
          action.previewState === 'drag_toy' &&
          targetSkin.propImage &&
          this.renderer.getEffectiveMode(targetSkin, 'drag_toy', previewDir) === 'rig'
        ) {
          ctx.save();
          ctx.translate(38, 36);
          ctx.rotate(-0.22);
          ctx.drawImage(targetSkin.propImage, -11, -11, 22, 22);
          ctx.restore();
        }
      }

      thumbWrap.append(halo, canvas);
      if (action.previewState === 'voice') {
        const lines =
          targetSkin.manifest.speechLines?.[this.lang] ??
          targetSkin.manifest.speechLines?.en ?? ['FLUFFY!'];
        const shortest = lines.reduce(
          (best, cur) => (cur.length < best.length ? cur : best),
          lines[0] ?? 'FLUFFY!'
        );
        const pill = document.createElement('span');
        pill.className = 'dock-voice-pill';
        pill.textContent = shortest;
        thumbWrap.append(pill);
      }

      const labelEl = document.createElement('span');
      labelEl.className = 'dock-label';
      labelEl.textContent = action.getLabel(this.skin, this.lang);

      btn.append(thumbWrap, labelEl);
      btn.addEventListener('click', (ev) => {
        ev.stopPropagation();
        this.handleDockClick(action);
      });

      this.dockButtons.set(action.id, btn);
      this.dockEl.append(btn);
    }
    if (focusedAction) {
      this.dockButtons.get(focusedAction)?.focus();
    }
  }

  private handleDockClick(action: DockActionDef): void {
    if (action.isSwitchSkin) {
      this.callbacks.onSwitchNextSkin();
      return;
    }
    const vol = this.muted ? 0 : this.volume;

    if (action.id === 'rest') {
      const restStates: readonly SkinState[] = ['sit', 'lie_down', 'sleep'];
      const target = restStates[this.restCycleIdx % restStates.length]!;
      this.restCycleIdx += 1;
      this.controller?.triggerState(target, { durationMs: 2600, volume: vol });
      return;
    }

    if (action.id === 'loading') {
      this.controller?.triggerState('loading', { durationMs: 2400, volume: vol });
      return;
    }

    if (action.id === 'drag_toy') {
      // Gently nudge the carrot/yarn prop too for joyful visual feedback!
      this.propVx = (Math.random() > 0.5 ? 1 : -1) * 260;
      this.propVy = -180;
      this.propAngularVel = 6;
      this.controller?.triggerState('drag_toy', { durationMs: 1400, volume: vol });
      return;
    }

    if (action.id === 'move') {
      this.controller?.triggerState('walk', { direction: 'SW', durationMs: 1500, volume: vol });
      return;
    }

    if (action.id === 'roll') {
      this.controller?.triggerState('roll', { durationMs: 1200, volume: vol });
      return;
    }

    this.controller?.triggerState(action.previewState, { volume: vol });
  }

  private syncDockActiveState(): void {
    for (const action of DOCK_ACTIONS) {
      const btn = this.dockButtons.get(action.id);
      if (!btn) continue;
      const isMatch = action.matchStates.includes(this.liveState);
      btn.classList.toggle('is-active', isMatch);
      btn.setAttribute('aria-pressed', String(isMatch));
    }
  }

  destroy(): void {
    window.removeEventListener('resize', this.handleWindowResize);
    window.matchMedia?.('(prefers-reduced-motion: reduce)').removeEventListener?.(
      'change',
      this.handleReducedMotionChange
    );
    if (this.propRafId !== null) {
      cancelAnimationFrame(this.propRafId);
      this.propRafId = null;
    }
    this.closeContextMenu();
    this.controller?.destroy();
    this.controller = null;
  }
}
