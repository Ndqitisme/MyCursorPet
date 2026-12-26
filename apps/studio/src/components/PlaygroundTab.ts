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
import { makeIcon, type IconKey } from '../ui/icons';

interface DesktopFileItem {
  id: string;
  name: string;
  kind: 'txt' | 'zip';
  x: number;
  y: number;
  isCopy: boolean;
  tagColor: string | null;
  content: string;
  userEdited: boolean;
}

interface TrashedFileEntry {
  file: DesktopFileItem;
  respawnTimer: number | null;
}

interface DockActionDef {
  id: string;
  previewState: SkinState;
  matchStates: readonly SkinState[];
  isSwitchSkin?: boolean;
  getLabel: (skin: LoadedSkin, lang: LanguageCode, isTouch: boolean) => string;
}

interface DockThumbRuntime {
  action: DockActionDef;
  btn: HTMLButtonElement;
  canvas: HTMLCanvasElement;
  targetSkin: LoadedSkin;
  previewDir: 'S' | 'W';
  frameCount: number;
  fps: number;
  staticFrame: number;
  lastFrame: number;
  isPortraitOnly: boolean;
  portraitImg: HTMLImageElement | null;
}

interface StageRipple {
  x: number;
  y: number;
  startMs: number;
  color: string;
  maxRadius?: number;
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
    getLabel: (_skin, lang, isTouch) =>
      isTouch ? getStrings(lang).playground.dockTap : getStrings(lang).playground.dockLeftClick,
  },
  {
    id: 'right_paw',
    previewState: 'right_paw',
    matchStates: ['right_paw'],
    getLabel: (_skin, lang, isTouch) =>
      isTouch
        ? getStrings(lang).playground.dockLongPress
        : getStrings(lang).playground.dockRightClick,
  },
  {
    id: 'both_paws',
    previewState: 'both_paws',
    matchStates: ['both_paws'],
    getLabel: (_skin, lang, isTouch) =>
      isTouch
        ? getStrings(lang).playground.dockTwoFingers
        : getStrings(lang).playground.dockMiddleClick,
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
    getLabel: (_skin, lang, isTouch) =>
      isTouch ? getStrings(lang).playground.dockSwipe : getStrings(lang).playground.dockScroll,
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
const INTRO_DURATION_MS = 1200;
const RIPPLE_DURATION_MS = 420;
const SOLO_SPOTLIGHT_MS = 2800;

export interface PlaygroundCallbacks {
  onSwitchNextSkin: () => void;
  onVolumeChange: (volume: number) => void;
  onToggleMute: () => void;
  onToast: (message: string, tone?: 'ok' | 'warn' | 'err') => void;
}

export class PlaygroundTab {
  readonly el: HTMLElement;
  private stageEl!: HTMLDivElement;
  private statusBannerEl!: HTMLDivElement;
  private fxCanvasEl!: HTMLCanvasElement;
  private reducedMotionCanvasEl!: HTMLCanvasElement;
  private filesLayerEl!: HTMLDivElement;
  private volumeOsdEl!: HTMLDivElement;
  private volumeHandleEl!: HTMLButtonElement;
  private volumeRailEl!: HTMLDivElement;
  private volumeFillEl!: HTMLDivElement;
  private volumeIconEl!: HTMLDivElement;
  private volumeValEl!: HTMLSpanElement;
  private dockEl!: HTMLDivElement;
  private actRowEl!: HTMLDivElement;
  private toyBtnEl!: HTMLButtonElement;
  private dockButtons = new Map<string, HTMLButtonElement>();
  private dockRuntimes: DockThumbRuntime[] = [];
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
  private baseScale = 64;
  private menuHoverShrink = false;
  private active = true;
  private liveState: SkinState = 'idle';
  private reducedMotion = false;
  private reducedMotionMq: MediaQueryList | null = null;
  private isCoarsePointer = false;
  private coarsePointerMq: MediaQueryList | null = null;
  private restCycleIdx = 0;

  // Desktop files (snowball.txt + duplicates + .zip archives + undo stack)
  private files: DesktopFileItem[] = [];
  private selectedFileId: string | null = null;
  private renamingFileId: string | null = null;
  private copyCounter = 0;
  private trashUndoStack: TrashedFileEntry[] = [];

  /** The toy is thrown once by itself when the stage is first seen. */
  private toyShown = false;

  // Intro scale-in + stage ripples + live dock loop
  private introDone = false;
  private introActive = false;
  private introStartMs = 0;
  private ripples: StageRipple[] = [];
  private stageRafId: number | null = null;
  private lastDockTickMs = 0;
  private hoveredDockId: string | null = null;
  private soloCycleStartMs = performance.now();
  private soloIndex = 0;

  // Status banner auto-fade
  private statusHideTimer: number | null = null;
  private statusHoverTop = false;

  // Volume OSD auto-hide + drag state
  private volumeDragging = false;
  private volumeHovered = false;
  private volumeOsdTimer: number | null = null;
  private lastVoicePingTs = 0;

  // Act click queue until background readActs() resolves
  private queuedAct: { skinId: string; actId: ActId; queuedAt: number } | null = null;
  private queuedActTimer: number | null = null;

  constructor(
    private renderer: PetStageRenderer,
    private callbacks: PlaygroundCallbacks
  ) {
    this.el = document.createElement('section');
    this.el.className = 'tab-panel';
    this.el.id = 'panel-playground';
    this.el.setAttribute('role', 'tabpanel');
    this.el.setAttribute('aria-labelledby', 'tab-playground');

    this.reducedMotionMq = window.matchMedia?.('(prefers-reduced-motion: reduce)') ?? null;
    this.reducedMotion = Boolean(this.reducedMotionMq?.matches);
    if (this.reducedMotion) this.introDone = true;

    this.coarsePointerMq = window.matchMedia?.('(pointer: coarse)') ?? null;
    this.isCoarsePointer = Boolean(this.coarsePointerMq?.matches);

    this.buildDom();

    this.reducedMotionMq?.addEventListener?.('change', this.handleReducedMotionChange);
    this.coarsePointerMq?.addEventListener?.('change', this.handleCoarsePointerChange);
    window.addEventListener('resize', this.handleWindowResize);
    window.addEventListener('keydown', this.handleGlobalKeydown);
    document.addEventListener('visibilitychange', this.handleVisibilityChange);
  }

  private buildDom(): void {
    this.stageEl = document.createElement('div');
    this.stageEl.className = 'playground-stage';
    this.stageEl.addEventListener('pointerdown', (ev) => {
      if (this.introActive) this.finishIntro();

      // Expanding ground click ripple ring synced to paw impact / MMB slam touchdown (disabled under reduced-motion)
      if (
        !this.reducedMotion &&
        !(ev.target as HTMLElement).closest('.mac-window, .mac-context-menu, .volume-osd, .action-dock-wrap')
      ) {
        this.spawnClickRipples(ev.clientX, ev.clientY, ev.button === 1 ? 'both_paws' : ev.button === 2 ? 'right_paw' : 'left_paw', true);
      }

      if (ev.target === this.stageEl) {
        this.selectedFileId = null;
        this.closeContextMenu();
        this.renderFiles();
      }
    });

    this.stageEl.addEventListener('pointermove', (ev) => {
      const rect = this.stageEl.getBoundingClientRect();
      const nearTop = ev.clientY - rect.top < 54 && Math.abs(ev.clientX - (rect.left + rect.width * 0.5)) < 200;
      if (nearTop !== this.statusHoverTop) {
        this.statusHoverTop = nearTop;
        this.syncStatusVisibility();
      }
    });

    this.stageEl.addEventListener('pointerleave', () => {
      if (this.statusHoverTop) {
        this.statusHoverTop = false;
        this.syncStatusVisibility();
      }
    });

    // Subtle top-center live status pill (fades out while calm idle in companion mode)
    this.statusBannerEl = document.createElement('div');
    this.statusBannerEl.className = 'pg-status-banner';

    // Stage FX canvas (1.2s hero scale-in intro + subtle ground click ripples)
    this.fxCanvasEl = document.createElement('canvas');
    this.fxCanvasEl.className = 'pg-fx-canvas';
    this.fxCanvasEl.setAttribute('aria-hidden', 'true');

    // Calm static stage canvas shown ONLY when OS prefers-reduced-motion: reduce is active
    this.reducedMotionCanvasEl = document.createElement('canvas');
    this.reducedMotionCanvasEl.className = 'pg-pet-canvas';
    this.reducedMotionCanvasEl.hidden = true;

    // Desktop files layer (snowball.txt, copies, .zip archives)
    this.filesLayerEl = document.createElement('div');
    this.filesLayerEl.className = 'desktop-files-layer';

    // Auto-hiding left-edge Volume OSD (slides in on edge hover, drag, or hardware Volume keys)
    this.volumeOsdEl = document.createElement('div');
    this.volumeOsdEl.className = 'volume-osd';

    this.volumeHandleEl = document.createElement('button');
    this.volumeHandleEl.type = 'button';
    this.volumeHandleEl.className = 'volume-osd-handle';
    const handleBar = document.createElement('span');
    handleBar.className = 'volume-osd-handle-bar';
    this.volumeHandleEl.append(handleBar);
    this.volumeHandleEl.addEventListener('click', (ev) => {
      ev.stopPropagation();
      this.wakeVolumeOsd(2600);
      this.volumeRailEl.focus();
    });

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
    this.volumeOsdEl.append(this.volumeHandleEl, volWrap);
    this.bindVolumeInteraction();

    // Bottom 12-Action Borderless Dock
    const dockWrap = document.createElement('div');
    dockWrap.className = 'action-dock-wrap';

    this.dockEl = document.createElement('div');
    this.dockEl.className = 'action-dock';
    this.dockEl.setAttribute('role', 'toolbar');

    this.actRowEl = document.createElement('div');
    this.actRowEl.className = 'act-row';
    this.actRowEl.setAttribute('role', 'toolbar');

    this.toyBtnEl = document.createElement('button');
    this.toyBtnEl.type = 'button';
    this.toyBtnEl.className = 'pill-btn is-ghost pressable toy-btn';
    this.toyBtnEl.addEventListener('click', () => this.controller?.toggleToy());

    const playRow = document.createElement('div');
    playRow.className = 'play-row';
    playRow.append(this.toyBtnEl, this.actRowEl);
    dockWrap.append(playRow, this.dockEl);

    this.stageEl.append(
      this.statusBannerEl,
      this.fxCanvasEl,
      this.reducedMotionCanvasEl,
      this.filesLayerEl,
      this.volumeOsdEl,
      dockWrap
    );
    this.el.append(this.stageEl);
  }

  private handleReducedMotionChange = (ev: MediaQueryListEvent): void => {
    this.reducedMotion = ev.matches;
    if (this.reducedMotion) {
      if (this.introActive) this.finishIntro();
      this.ripples = [];
      this.clearFxCanvas();
      this.clearQueuedAct();
    }
    this.syncToyButton();
    this.syncActButtons();
    this.renderReducedMotionPet();
    this.ensureStageLoop();
  };

  private handleCoarsePointerChange = (ev: MediaQueryListEvent): void => {
    this.isCoarsePointer = ev.matches;
    this.renderDock();
    this.syncDockActiveState();
  };

  private handleVisibilityChange = (): void => {
    this.ensureStageLoop();
  };

  private handleGlobalKeydown = (ev: KeyboardEvent): void => {
    if (!this.active) return;

    // Hardware volume keys wake Volume OSD and trigger pet voice
    if (ev.key === 'AudioVolumeUp' || ev.key === 'VolumeUp') {
      ev.preventDefault();
      this.adjustVolumeBy(0.08);
      return;
    }
    if (ev.key === 'AudioVolumeDown' || ev.key === 'VolumeDown') {
      ev.preventDefault();
      this.adjustVolumeBy(-0.08);
      return;
    }
    if (ev.key === 'AudioVolumeMute' || ev.key === 'VolumeMute') {
      ev.preventDefault();
      this.callbacks.onToggleMute();
      this.wakeVolumeOsd(1600);
      return;
    }

    if (this.introActive) this.finishIntro();

    const target = ev.target instanceof Element ? ev.target : null;
    const isTyping =
      Boolean(target?.closest('input, textarea, select, [contenteditable="true"]')) ||
      Boolean(document.querySelector('.modal-backdrop.is-open, dialog[open]'));
    if (isTyping) return;

    // Ctrl/Cmd+Z: Undo Move to Trash on Finder desktop files
    if ((ev.ctrlKey || ev.metaKey) && !ev.shiftKey && !ev.altKey && ev.key.toLowerCase() === 'z') {
      if (this.trashUndoStack.length > 0) {
        ev.preventDefault();
        this.undoLastTrash();
      }
      return;
    }

    // L shortcut: trigger Loading animation
    if (!ev.ctrlKey && !ev.metaKey && !ev.altKey && !ev.repeat && ev.key.toLowerCase() === 'l') {
      ev.preventDefault();
      this.triggerState('loading', { durationMs: 2600 });
      return;
    }

    // F2: inline rename selected desktop file
    if (ev.key === 'F2' && this.selectedFileId) {
      const targetFile = this.files.find((f) => f.id === this.selectedFileId);
      if (targetFile) {
        ev.preventDefault();
        this.startInlineRename(targetFile);
      }
    }
  };

  private adjustVolumeBy(delta: number): void {
    const next = Math.max(0, Math.min(1, Math.round((this.volume + delta) * 100) / 100));
    this.volume = next;
    this.callbacks.onVolumeChange(next);
    this.syncVolumeUi();
    this.wakeVolumeOsd(1600);
    if (next > 0.01) {
      const now = performance.now();
      if (now - this.lastVoicePingTs > 280) {
        this.lastVoicePingTs = now;
        this.controller?.triggerState('voice', { volume: next });
      }
    }
  }

  private handleWindowResize = (): void => {
    const rect = this.stageEl.getBoundingClientRect();
    const w = rect.width || window.innerWidth;
    const h = rect.height || window.innerHeight - 58;
    let movedAny = false;
    const placed: Array<{ x: number; y: number }> = [];
    for (const file of this.files) {
      const clampedX = Math.max(8, Math.min(w - 122, file.x));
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
    this.baseScale = skin.manifest.displaySizePx ?? 64;

    this.initDefaultDesktopFiles();

    // Mount real @mycursorpet/web controller inside Shadow DOM overlay
    this.controller = createCursorPet({
      skin,
      mode: opts.mode,
      scale: this.baseScale,
      volume: opts.volume,
      muted: opts.muted,
      language: opts.lang,
      allowTouch: true,
      hotkey: true,
      onStateChange: (snap) => this.handlePetStateChange(snap),
    });

    this.renderAll();
    requestAnimationFrame(() => this.placeInitialFiles());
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
          kind: 'txt',
          x: 0,
          y: 24,
          isCopy: false,
          tagColor: null,
          content: defaultNote,
          userEdited: false,
        },
      ];
    } else {
      const primary = this.files.find((f) => f.id === 'primary-file');
      if (primary) {
        if (!primary.userEdited) {
          primary.name = baseName;
          primary.content = defaultNote;
        }
      }
    }
  }

  private placeInitialFiles(): void {
    const w = this.stageEl.getBoundingClientRect().width || window.innerWidth;
    const primary = this.files.find((f) => f.id === 'primary-file');
    if (primary && primary.x === 0) {
      primary.x = Math.max(16, w - 134);
      primary.y = 24;
      this.renderFiles();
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
    const modeChanged = this.mode !== params.mode;
    this.skin = params.skin;
    this.nextSkinEntry = params.nextSkinEntry;
    this.lang = params.lang;
    this.mode = params.mode;
    this.muted = params.muted;
    this.volume = params.volume;
    this.baseScale = params.skin.manifest.displaySizePx ?? 64;

    if (skinChanged) {
      this.clearQueuedAct();
    }

    if (skinChanged || langChanged) {
      this.initDefaultDesktopFiles();
    }

    if (this.controller) {
      if (skinChanged) void this.controller.setSkin(params.skin);
      this.controller.setMode(params.mode);
      this.controller.setMuted(params.muted);
      this.controller.setVolume(params.volume);
      this.controller.setLanguage(params.lang);
      this.applyEffectiveScale();
    }

    this.renderAll();

    if (modeChanged) {
      this.syncStatusVisibility();
    }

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

  private applyEffectiveScale(): void {
    if (!this.controller) return;
    const scale =
      this.menuHoverShrink && this.mode !== 'replace'
        ? Math.max(28, Math.round(this.baseScale * 0.62))
        : this.baseScale;
    this.controller.setScale(scale);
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
    if (active) {
      if (!this.introDone && !this.reducedMotion && this.skin) {
        this.startIntro();
      } else {
        this.controller?.setEnabled(true);
        if (!this.toyShown) this.toyShown = this.controller?.toggleToy() ?? false;
      }
    } else {
      if (this.introActive) this.finishIntro(false);
      this.controller?.setEnabled(false);
      this.closeContextMenu();
      this.clearQueuedAct();
    }
    this.ensureStageLoop();
  }

  private startIntro(): void {
    this.introActive = true;
    this.introStartMs = performance.now();
    this.controller?.setEnabled(false);
    this.ensureStageLoop();
  }

  private finishIntro(enableController = true): void {
    if (!this.introActive) return;
    this.introActive = false;
    this.introDone = true;
    this.clearFxCanvas();
    if (enableController && this.active) {
      this.controller?.setEnabled(true);
      if (!this.toyShown) this.toyShown = this.controller?.toggleToy() ?? false;
    }
  }

  private clearFxCanvas(): void {
    const ctx = this.fxCanvasEl.getContext('2d');
    if (ctx) ctx.clearRect(0, 0, this.fxCanvasEl.width, this.fxCanvasEl.height);
  }

  triggerState(state: SkinState, opts?: { durationMs?: number | null }): void {
    this.clearQueuedAct();
    this.controller?.triggerState(state, {
      durationMs: opts?.durationMs,
      volume: this.muted ? 0 : this.volume,
    });
    this.liveState = state;
    this.syncStatusBanner();
    this.flashStatusBanner();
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
    if (this.renamingFileId) {
      const returnId = this.renamingFileId;
      this.renamingFileId = null;
      this.renderFiles();
      this.focusFinderFile(returnId);
      return true;
    }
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
    const prevState = this.liveState;
    this.liveState = snap.state;
    this.syncStatusBanner();
    if (snap.state !== prevState && snap.state !== 'idle') {
      this.flashStatusBanner();
    } else if (snap.state === 'idle') {
      this.scheduleStatusFade();
    }
    this.syncDockActiveState();
    this.syncToyButton();
    this.renderReducedMotionPet();
    this.ensureStageLoop();
  }

  private renderAll(): void {
    if (!this.skin) return;
    this.syncStatusBanner();
    this.syncStatusVisibility();
    this.renderFiles();
    this.syncToyButton();
    this.syncVolumeUi();
    this.renderDock();
    this.syncDockActiveState();
    this.renderReducedMotionPet();
    this.ensureStageLoop();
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

  private flashStatusBanner(): void {
    this.statusBannerEl.classList.add('is-visible');
    this.scheduleStatusFade();
  }

  private scheduleStatusFade(): void {
    if (this.statusHideTimer !== null) {
      window.clearTimeout(this.statusHideTimer);
      this.statusHideTimer = null;
    }
    if (this.mode === 'replace' || this.statusHoverTop) {
      this.statusBannerEl.classList.add('is-visible');
      return;
    }
    this.statusHideTimer = window.setTimeout(() => {
      this.statusHideTimer = null;
      this.syncStatusVisibility();
    }, 1500);
  }

  private syncStatusVisibility(): void {
    const shouldShow =
      this.mode === 'replace' ||
      this.statusHoverTop ||
      (this.liveState !== 'idle' && this.statusHideTimer !== null);
    this.statusBannerEl.classList.toggle('is-visible', shouldShow);
  }

  // ---------------------------------------------------------------------------
  // Stage Loop: 1.2s Hero Intro + Ground Click Ripples + Live Dock Thumbnails
  // ---------------------------------------------------------------------------

  private ensureStageLoop(): void {
    const shouldRun =
      this.active &&
      !document.hidden &&
      !this.reducedMotion &&
      Boolean(this.skin);

    if (shouldRun && this.stageRafId === null) {
      this.stageRafId = requestAnimationFrame(this.stageTick);
    } else if (!shouldRun && this.stageRafId !== null) {
      cancelAnimationFrame(this.stageRafId);
      this.stageRafId = null;
    }
  }

  private readonly stageTick = (now: number): void => {
    this.stageRafId = null;
    if (!this.active || document.hidden || this.reducedMotion || !this.skin) return;

    // 1. Stage FX canvas: 1.2s hero scale-in intro + subtle expanding click ripples
    const needsFx = this.introActive || this.ripples.length > 0;
    if (needsFx) {
      this.renderFxFrame(now);
    } else if (this.fxCanvasEl.width > 0) {
      this.clearFxCanvas();
    }

    // 2. Live Dock thumbnails (throttled to ~24 FPS for ultra-low CPU)
    if (now - this.lastDockTickMs >= 41) {
      this.lastDockTickMs = now;
      this.updateLiveDockThumbs(now);
    }

    this.stageRafId = requestAnimationFrame(this.stageTick);
  };

  private renderFxFrame(now: number): void {
    const rect = this.stageEl.getBoundingClientRect();
    const w = Math.max(240, Math.round(rect.width || window.innerWidth));
    const h = Math.max(240, Math.round(rect.height || window.innerHeight - 58));
    const ctx = prepareHiDpiCanvas(this.fxCanvasEl, w, h);
    if (!ctx) return;

    // Expanding ground click ripples (supports contact-delayed paw & MMB slam touchdown rings)
    if (this.ripples.length > 0) {
      const alive: StageRipple[] = [];
      for (const r of this.ripples) {
        const t = (now - r.startMs) / RIPPLE_DURATION_MS;
        if (t < 0) {
          alive.push(r);
          continue;
        }
        if (t >= 1) continue;
        alive.push(r);
        const eased = 1 - Math.pow(1 - t, 3);
        const radius = 6 + eased * (r.maxRadius ?? 38);
        const alpha = (1 - t) * 0.68;
        ctx.save();
        ctx.globalAlpha = alpha;
        ctx.strokeStyle = r.color;
        ctx.lineWidth = Math.max(1, 2.3 * (1 - t * 0.55));
        ctx.beginPath();
        ctx.ellipse(r.x, r.y, radius, radius * 0.44, 0, 0, Math.PI * 2);
        ctx.stroke();
        ctx.restore();
      }
      this.ripples = alive;
    }

    // Smooth 1.2s Hero Scale-In Intro
    if (this.introActive) {
      const elapsed = now - this.introStartMs;
      const t = Math.min(1, elapsed / INTRO_DURATION_MS);
      const eased = 1 - Math.pow(1 - t, 3);
      const scaleMult = 2.35 - 1.35 * eased;
      const displaySize = Math.round(this.baseScale * scaleMult);
      const cx = w * 0.5;
      const anchorY = Math.round(h * 0.52);

      // Subtle warm honey-gold welcome glow under the hero pet
      ctx.save();
      ctx.globalAlpha = (1 - t) * 0.34;
      ctx.fillStyle = '#F5B731';
      ctx.beginPath();
      ctx.ellipse(cx, anchorY + 2, displaySize * 0.44, displaySize * 0.14, 0, 0, Math.PI * 2);
      ctx.fill();
      ctx.restore();

      const introState: SkinState = t < 0.72 ? 'loading' : 'idle';
      const count = this.renderer.getFrameCount(this.skin, introState, 'S');
      const fps = this.renderer.getPlaybackFps(this.skin, introState, 'S');
      const frameIdx = Math.floor((elapsed / 1000) * fps) % Math.max(1, count);

      this.renderer.renderPose(ctx, {
        skin: this.skin,
        state: introState,
        direction: 'S',
        frameIndex: frameIdx,
        frameCount: count,
        displaySize,
        canvasWidth: w,
        canvasHeight: h,
        anchorY,
        showShadow: true,
        showEffects: true,
        language: this.lang,
      });

      if (t >= 1) {
        this.finishIntro(true);
      }
    }
  }

  private updateLiveDockThumbs(now: number): void {
    const animItems = this.dockRuntimes.filter((r) => !r.action.isSwitchSkin);
    if (animItems.length === 0) return;

    // Gentle idle solo preview spotlight cycles every 2.8s when user is not hovering and pet is idle
    const useSolo = !this.hoveredDockId && this.liveState === 'idle';
    if (useSolo) {
      const elapsedSolo = now - this.soloCycleStartMs;
      if (elapsedSolo >= SOLO_SPOTLIGHT_MS) {
        this.soloCycleStartMs = now;
        this.soloIndex = (this.soloIndex + 1) % animItems.length;
      }
    }
    const soloId = useSolo ? animItems[this.soloIndex % animItems.length]?.action.id ?? null : null;

    for (const rt of this.dockRuntimes) {
      const isHovered = this.hoveredDockId === rt.action.id;
      const isActive = rt.action.matchStates.includes(this.liveState);
      const isSolo = soloId === rt.action.id;
      const shouldAnimate = isHovered || isActive || isSolo;

      rt.btn.classList.toggle('is-spotlight', isSolo && !isActive && !isHovered);

      if (rt.action.id === 'loading') {
        const loadDeg = isActive || isHovered ? Math.round(((now / 1200) % 1) * 360) : 0;
        rt.btn.style.setProperty('--load-deg', `${loadDeg}deg`);
      }

      if (rt.isPortraitOnly) continue;

      const targetFrame = shouldAnimate
        ? Math.floor((now / 1000) * rt.fps) % Math.max(1, rt.frameCount)
        : rt.staticFrame;

      if (targetFrame !== rt.lastFrame) {
        rt.lastFrame = targetFrame;
        this.drawDockThumb(rt, targetFrame, now);
      }
    }
  }

  private drawDockThumb(rt: DockThumbRuntime, frameIndex: number, timeMs?: number): void {
    const ctx = prepareHiDpiCanvas(rt.canvas, 52, 52);
    if (!ctx) return;

    if (rt.isPortraitOnly) {
      if (rt.portraitImg && rt.portraitImg.complete && rt.portraitImg.naturalWidth > 0) {
        ctx.drawImage(rt.portraitImg, 5, 4, 42, 42);
      }
      return;
    }

    const { action, targetSkin, previewDir, frameCount } = rt;
    this.renderer.renderPose(ctx, {
      skin: targetSkin,
      state: action.previewState,
      direction: previewDir,
      frameIndex,
      frameCount,
      displaySize: 44,
      canvasWidth: 52,
      canvasHeight: 52,
      anchorY: 46,
      timeMs,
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

  // ---------------------------------------------------------------------------
  // macOS Desktop Files (Rename, Compress .zip, Trash + Ctrl/Cmd+Z Undo, Menu Shrink)
  // ---------------------------------------------------------------------------

  private renderFiles(): void {
    const activeEl = document.activeElement as HTMLElement | null;
    const focusedFileId = activeEl?.closest<HTMLElement>('.finder-file')?.dataset.fileId ?? null;
    this.filesLayerEl.replaceChildren();

    for (const file of this.files) {
      const item = document.createElement('div');
      item.className = `finder-file${this.selectedFileId === file.id ? ' is-selected' : ''}${file.kind === 'zip' ? ' is-zip' : ''}`;
      item.dataset.fileId = file.id;
      item.style.left = `${file.x}px`;
      item.style.top = `${file.y}px`;
      item.setAttribute('role', 'button');
      item.tabIndex = 0;
      item.setAttribute('aria-label', file.name);

      const docIcon = document.createElement('div');
      docIcon.className = `finder-doc-icon${file.kind === 'zip' ? ' is-zip' : ''}`;

      if (file.kind === 'zip') {
        const zipper = document.createElement('div');
        zipper.className = 'finder-zip-track';
        zipper.setAttribute('aria-hidden', 'true');
        const pull = document.createElement('span');
        pull.className = 'finder-zip-pull';
        zipper.append(pull);
        const ext = document.createElement('span');
        ext.className = 'finder-doc-ext is-zip';
        ext.textContent = 'ZIP';
        docIcon.append(zipper, ext);
      } else {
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
      }

      if (this.renamingFileId === file.id) {
        const input = document.createElement('input');
        input.type = 'text';
        input.className = 'finder-rename-input';
        input.value = file.name;
        input.maxLength = 48;
        input.setAttribute('aria-label', getStrings(this.lang).playground.fileMenuRename);
        let settled = false;
        const commit = () => {
          if (settled) return;
          settled = true;
          const nextName = input.value.trim();
          this.renamingFileId = null;
          if (nextName && nextName !== file.name) {
            file.name = nextName;
            file.userEdited = true;
            this.syncOpenWindows();
            this.callbacks.onToast(getStrings(this.lang).toast.renamedFile(nextName), 'ok');
          }
          this.renderFiles();
          this.focusFinderFile(file.id);
        };
        const cancel = () => {
          if (settled) return;
          settled = true;
          this.renamingFileId = null;
          this.renderFiles();
          this.focusFinderFile(file.id);
        };
        input.addEventListener('pointerdown', (ev) => ev.stopPropagation());
        input.addEventListener('keydown', (ev) => {
          ev.stopPropagation();
          if (ev.key === 'Enter') {
            ev.preventDefault();
            commit();
          } else if (ev.key === 'Escape') {
            ev.preventDefault();
            cancel();
          }
        });
        input.addEventListener('blur', commit);
        item.append(docIcon, input);
        this.filesLayerEl.append(item);
        requestAnimationFrame(() => {
          input.focus();
          const dotIdx = file.name.lastIndexOf('.');
          input.setSelectionRange(0, dotIdx > 0 ? dotIdx : file.name.length);
        });
        continue;
      }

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
        try {
          item.setPointerCapture(ev.pointerId);
        } catch {
          // ignore synthetic pointer events
        }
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
        if (file.kind === 'zip') this.openInfoWindow(file);
        else this.openNoteWindow(file);
      });

      item.addEventListener('keydown', (ev) => {
        if (ev.key === 'Enter' || ev.key === ' ') {
          ev.preventDefault();
          if (file.kind === 'zip') this.openInfoWindow(file);
          else this.openNoteWindow(file);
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

    if (focusedFileId && !this.renamingFileId) {
      this.focusFinderFile(focusedFileId);
    }
  }

  private startInlineRename(file: DesktopFileItem): void {
    this.selectedFileId = file.id;
    this.renamingFileId = file.id;
    this.renderFiles();
  }

  private compressFile(source: DesktopFileItem): void {
    const s = getStrings(this.lang);
    const stem = source.name.replace(/\.(txt|zip)$/i, '');
    let candidate = `${stem}.zip`;
    let n = 2;
    while (this.files.some((f) => f.name.toLowerCase() === candidate.toLowerCase())) {
      candidate = `${stem} ${n}.zip`;
      n += 1;
    }

    const rect = this.stageEl.getBoundingClientRect();
    const newX = Math.max(76, Math.min((rect.width || 900) - 120, source.x - 108));
    const newY = Math.max(24, Math.min((rect.height || 500) - 220, source.y + 44));

    const archive: DesktopFileItem = {
      id: `zip-${Date.now()}-${Math.random().toString(16).slice(2, 6)}`,
      name: candidate,
      kind: 'zip',
      x: newX,
      y: newY,
      isCopy: true,
      tagColor: source.tagColor,
      content: source.content,
      userEdited: true,
    };
    this.files.push(archive);
    this.selectedFileId = archive.id;
    this.renderFiles();
    this.controller?.triggerState('both_paws', { volume: this.muted ? 0 : this.volume });
    this.callbacks.onToast(s.toast.compressedFile(candidate), 'ok');
  }

  private moveFileToTrash(file: DesktopFileItem): void {
    const s = getStrings(this.lang);
    this.files = this.files.filter((f) => f.id !== file.id);
    if (this.selectedFileId === file.id) this.selectedFileId = null;

    if (this.openNoteFileId === file.id && this.openNoteWinEl) {
      this.openNoteWinEl.remove();
      this.openNoteWinEl = null;
      this.openNoteFileId = null;
    }
    if (this.openInfoFileId === file.id && this.openInfoWinEl) {
      this.openInfoWinEl.remove();
      this.openInfoWinEl = null;
      this.openInfoFileId = null;
    }

    const entry: TrashedFileEntry = { file: { ...file }, respawnTimer: null };
    this.trashUndoStack.push(entry);

    // Auto-respawn primary file (or if desktop becomes empty) after 4s unless undone first
    if (!file.isCopy || this.files.length === 0) {
      entry.respawnTimer = window.setTimeout(() => {
        entry.respawnTimer = null;
        const idx = this.trashUndoStack.indexOf(entry);
        if (idx >= 0) {
          this.trashUndoStack.splice(idx, 1);
          this.restoreFileEntry(entry.file);
        }
      }, 4000);
    }

    this.renderFiles();
    this.callbacks.onToast(s.toast.trashedFile(file.name), 'ok');
  }

  private undoLastTrash(): void {
    const entry = this.trashUndoStack.pop();
    if (!entry) return;
    if (entry.respawnTimer !== null) {
      window.clearTimeout(entry.respawnTimer);
      entry.respawnTimer = null;
    }
    this.restoreFileEntry(entry.file);
  }

  private restoreFileEntry(file: DesktopFileItem): void {
    if (!this.files.some((f) => f.id === file.id)) {
      this.files.push(file);
    }
    this.selectedFileId = file.id;
    this.renderFiles();
    this.controller?.triggerState('purr_turn', { volume: this.muted ? 0 : this.volume });
    this.callbacks.onToast(getStrings(this.lang).toast.restoredFile(file.name), 'ok');
  }

  private openContextMenu(file: DesktopFileItem, clientX: number, clientY: number): void {
    this.closeContextMenu();
    const s = getStrings(this.lang);

    const menu = document.createElement('div');
    menu.className = 'mac-context-menu';
    menu.setAttribute('role', 'menu');

    // Pet shrinks softly (62%) while pointer is over an open context menu
    menu.addEventListener('pointerenter', () => {
      this.menuHoverShrink = true;
      this.applyEffectiveScale();
    });
    menu.addEventListener('pointerleave', () => {
      this.menuHoverShrink = false;
      this.applyEffectiveScale();
    });

    const makeItem = (
      label: string,
      iconKey: IconKey,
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
      makeItem(
        s.playground.fileMenuOpen,
        file.kind === 'zip' ? 'fileArchive' : 'fileText',
        '⌘O',
        () => (file.kind === 'zip' ? this.openInfoWindow(file) : this.openNoteWindow(file))
      ),
      makeItem(s.playground.fileMenuRename, 'pencil', '↩', () => this.startInlineRename(file)),
      makeItem(s.playground.fileMenuDuplicate, 'copyPlus', '⌘D', () => this.duplicateFile(file)),
      makeItem(s.playground.fileMenuCompress, 'fileArchive', '', () => this.compressFile(file)),
      makeItem(s.playground.fileMenuInfo, 'info', '⌘I', () => this.openInfoWindow(file))
    );

    const sepDelete = document.createElement('div');
    sepDelete.className = 'mac-menu-sep';
    menu.append(
      sepDelete,
      makeItem(
        s.playground.fileMenuTrash,
        'trash',
        '⌘⌫',
        () => this.moveFileToTrash(file),
        true
      )
    );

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
    const mw = menu.offsetWidth || 236;
    const mh = menu.offsetHeight || 240;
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
    if (this.menuHoverShrink) {
      this.menuHoverShrink = false;
      this.applyEffectiveScale();
    }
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
    const ext = source.kind === 'zip' ? '.zip' : '.txt';
    const stem = source.name.replace(/\.(txt|zip)$/i, '').replace(/ copy(?: \d+)?$/i, '');
    const copyName =
      this.copyCounter === 1 ? `${stem} copy${ext}` : `${stem} copy ${this.copyCounter}${ext}`;
    const rect = this.stageEl.getBoundingClientRect();
    const newX = Math.max(76, Math.min((rect.width || 900) - 120, source.x - 110 - (this.copyCounter % 3) * 26));
    const newY = Math.max(24, Math.min((rect.height || 500) - 220, source.y + (this.copyCounter % 3) * 18));

    const copy: DesktopFileItem = {
      id: `copy-${Date.now()}-${this.copyCounter}`,
      name: copyName,
      kind: source.kind,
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
      try {
        bar.setPointerCapture(ev.pointerId);
      } catch {
        // ignore
      }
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
      [s.playground.infoKind, file.kind === 'zip' ? s.playground.infoKindZip : s.playground.infoKindVal],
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

  private syncToyButton(): void {
    if (!this.skin) return;
    const { toyThrow, toyPutAway, toyHint } = getStrings(this.lang).playground;
    const { label } = this.skin.manifest.prop;
    this.toyBtnEl.textContent = this.controller?.getSnapshot().toyPresent ? toyPutAway : toyThrow;
    this.toyBtnEl.title = `${label[this.lang] ?? label.en}: ${toyHint}`;
    this.toyBtnEl.disabled = this.reducedMotion;
  }

  // ---------------------------------------------------------------------------
  // Auto-Hide Left Volume OSD (slides in on hover / drag / hardware Volume keys)
  // ---------------------------------------------------------------------------

  private wakeVolumeOsd(durationMs = 1600): void {
    this.volumeOsdEl.classList.add('is-open');
    if (this.volumeOsdTimer !== null) {
      window.clearTimeout(this.volumeOsdTimer);
      this.volumeOsdTimer = null;
    }
    this.volumeOsdTimer = window.setTimeout(() => {
      this.volumeOsdTimer = null;
      if (!this.volumeHovered && !this.volumeDragging && !this.volumeOsdEl.contains(document.activeElement)) {
        this.volumeOsdEl.classList.remove('is-open');
      }
    }, durationMs);
  }

  private bindVolumeInteraction(): void {
    this.volumeOsdEl.addEventListener('pointerenter', () => {
      this.volumeHovered = true;
      this.volumeOsdEl.classList.add('is-open');
      if (this.volumeOsdTimer !== null) {
        window.clearTimeout(this.volumeOsdTimer);
        this.volumeOsdTimer = null;
      }
    });

    this.volumeOsdEl.addEventListener('pointerleave', () => {
      this.volumeHovered = false;
      if (!this.volumeDragging) {
        this.wakeVolumeOsd(800);
      }
    });

    this.volumeOsdEl.addEventListener('focusin', () => {
      this.volumeOsdEl.classList.add('is-open');
    });

    this.volumeOsdEl.addEventListener('focusout', (ev) => {
      const next = ev.relatedTarget as Node | null;
      if (!next || !this.volumeOsdEl.contains(next)) {
        this.wakeVolumeOsd(600);
      }
    });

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
      this.volumeOsdEl.classList.add('is-open');
      try {
        this.volumeRailEl.setPointerCapture(ev.pointerId);
      } catch {
        // ignore
      }
      applyFromClientY(ev.clientY, true);
    });

    this.volumeRailEl.addEventListener('pointermove', (ev) => {
      if (!this.volumeDragging) return;
      applyFromClientY(ev.clientY, true);
    });

    const endVol = () => {
      if (!this.volumeDragging) return;
      this.volumeDragging = false;
      if (!this.volumeHovered) this.wakeVolumeOsd(1400);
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
      this.wakeVolumeOsd(1600);
      if (next > 0.01) {
        this.controller?.triggerState('voice', { volume: next });
      }
    });
  }

  private syncVolumeUi(): void {
    const s = getStrings(this.lang);
    const pct = this.muted ? 0 : Math.round(this.volume * 100);
    this.volumeHandleEl.title = s.playground.volumeHandleHint;
    this.volumeHandleEl.setAttribute('aria-label', s.playground.volumeHandleHint);
    this.volumeRailEl.classList.toggle('is-muted', this.muted || pct === 0);
    this.volumeRailEl.setAttribute('aria-label', s.playground.volumeLabel);
    this.volumeRailEl.setAttribute('aria-valuenow', String(pct));
    this.volumeFillEl.style.height = `${pct}%`;
    this.volumeIconEl.replaceChildren(makeIcon(this.muted || pct === 0 ? 'volumeOff' : 'volumeOn', 16));
    this.volumeValEl.textContent = `${pct}%`;
  }

  // ---------------------------------------------------------------------------
  // Acts Row (guarded against reduced-motion and background readActs() race)
  // ---------------------------------------------------------------------------

  private clearQueuedAct(): void {
    this.queuedAct = null;
    if (this.queuedActTimer !== null) {
      window.clearTimeout(this.queuedActTimer);
      this.queuedActTimer = null;
    }
  }

  private triggerActWithGuard(id: ActId): void {
    if (this.reducedMotion || !this.active || !this.skin) return;
    if (this.skin.acts?.frames?.[id]?.S?.length) {
      this.clearQueuedAct();
      this.controller?.triggerState('idle');
      this.controller?.playAct(id);
      return;
    }
    // Queue until background readActs() resolves on loadSkinFromUrl
    this.clearQueuedAct();
    this.queuedAct = { skinId: this.skin.id, actId: id, queuedAt: performance.now() };
    const poll = () => {
      this.queuedActTimer = null;
      const q = this.queuedAct;
      if (!q || !this.active || this.reducedMotion || !this.skin || this.skin.id !== q.skinId) {
        this.queuedAct = null;
        return;
      }
      if (this.skin.acts?.frames?.[q.actId]?.S?.length) {
        this.queuedAct = null;
        this.controller?.triggerState('idle');
        this.controller?.playAct(q.actId);
        return;
      }
      if (performance.now() - q.queuedAt < 5000) {
        this.queuedActTimer = window.setTimeout(poll, 60);
      } else {
        this.queuedAct = null;
      }
    };
    this.queuedActTimer = window.setTimeout(poll, 60);
  }

  private syncActButtons(): void {
    this.actRowEl.querySelectorAll<HTMLButtonElement>('button[data-act]').forEach((btn) => {
      btn.disabled = this.reducedMotion;
    });
  }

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
        btn.className = 'pill-btn is-ghost pressable act-pill-btn';
        btn.dataset.act = id;
        btn.disabled = this.reducedMotion;
        btn.textContent = acts[id];
        btn.addEventListener('click', () => this.triggerActWithGuard(id));
        return btn;
      })
    );
  }

  // ---------------------------------------------------------------------------
  // Bottom 12-Action Living Borderless Dock
  // ---------------------------------------------------------------------------

  private renderDock(): void {
    this.renderActRow();
    const s = getStrings(this.lang);
    const activeEl = document.activeElement as HTMLElement | null;
    const focusedAction = activeEl?.closest<HTMLElement>('.dock-item')?.dataset.action ?? null;
    this.dockEl.replaceChildren();
    this.dockButtons.clear();
    this.dockRuntimes = [];

    for (const action of DOCK_ACTIONS) {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = `dock-item${action.id === 'loading' ? ' is-loading-item' : ''}`;
      btn.dataset.action = action.id;
      if (action.id === 'loading') {
        btn.title = s.playground.loadingShortcutHint;
      }

      const thumbWrap = document.createElement('div');
      thumbWrap.className = 'dock-thumb-wrap';

      const halo = document.createElement('div');
      halo.className = 'dock-halo';

      const canvas = document.createElement('canvas');
      canvas.className = 'dock-thumb-canvas';
      canvas.style.width = '52px';
      canvas.style.height = '52px';

      const hasLoadedNextSkin = Boolean(action.isSwitchSkin && this.nextSkinEntry?.skin);
      const portraitUrl = action.isSwitchSkin && !hasLoadedNextSkin ? this.nextSkinEntry?.avatarUrl : undefined;
      const isPortraitOnly = Boolean(portraitUrl);
      const targetSkin = (hasLoadedNextSkin ? this.nextSkinEntry.skin : null) ?? this.skin;
      const previewDir: 'S' | 'W' = action.previewState === 'walk' ? 'W' : 'S';
      const frameCount = this.renderer.getFrameCount(targetSkin, action.previewState, previewDir);
      const fps = this.renderer.getPlaybackFps(targetSkin, action.previewState, previewDir);
      const staticFrame =
        action.previewState === 'left_paw' ||
        action.previewState === 'right_paw' ||
        action.previewState === 'both_paws'
          ? Math.floor(frameCount * 0.42)
          : action.previewState === 'purr_turn' || action.previewState === 'spin_fall'
            ? Math.floor(frameCount * 0.45)
            : Math.floor(frameCount * 0.28);

      let portraitImg: HTMLImageElement | null = null;
      if (portraitUrl) {
        portraitImg = new Image();
        portraitImg.onload = () => {
          const ctx = prepareHiDpiCanvas(canvas, 52, 52);
          ctx?.drawImage(portraitImg!, 5, 4, 42, 42);
        };
        portraitImg.src = portraitUrl;
      }

      const rt: DockThumbRuntime = {
        action,
        btn,
        canvas,
        targetSkin,
        previewDir,
        frameCount,
        fps,
        staticFrame,
        lastFrame: staticFrame,
        isPortraitOnly,
        portraitImg,
      };
      this.drawDockThumb(rt, staticFrame);
      this.dockRuntimes.push(rt);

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
      labelEl.textContent = action.getLabel(this.skin, this.lang, this.isCoarsePointer);

      btn.append(thumbWrap, labelEl);
      btn.addEventListener('pointerenter', () => {
        this.hoveredDockId = action.id;
        this.ensureStageLoop();
      });
      btn.addEventListener('pointerleave', () => {
        if (this.hoveredDockId === action.id) {
          this.hoveredDockId = null;
        }
      });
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
      this.triggerState(target, { durationMs: 2600 });
      return;
    }

    if (action.id === 'loading') {
      this.triggerState('loading', { durationMs: 2600 });
      return;
    }

    if (action.id === 'drag_toy') {
      // Chase/bat the live toy when thrown (or toss it fresh in companion mode)
      if (!this.reducedMotion && this.mode === 'companion' && this.controller) {
        if (this.controller.getSnapshot().toyPresent) {
          this.controller.toggleToy();
        }
        this.controller.toggleToy();
        this.toyShown = true;
        this.syncToyButton();
        this.flashStatusBanner();
      } else {
        this.triggerState('drag_toy', { durationMs: 1400 });
      }
      return;
    }

    if (action.id === 'move') {
      this.controller?.triggerState('walk', { direction: 'SW', durationMs: 1500, volume: vol });
      this.flashStatusBanner();
      return;
    }

    if (action.id === 'roll') {
      this.triggerState('roll', { durationMs: 900 });
      const snap = this.controller?.getSnapshot();
      if (snap && !this.reducedMotion) {
        this.spawnStageRipple(snap.x, snap.y, 'rgba(56, 189, 248, 0.54)', 0, 40);
      }
      return;
    }

    if (action.id === 'left_paw' || action.id === 'right_paw' || action.id === 'both_paws') {
      this.controller?.triggerState(action.previewState, { volume: vol });
      const snap = this.controller?.getSnapshot();
      if (snap && !this.reducedMotion) {
        this.spawnClickRipples(snap.pointerX, snap.pointerY, action.id, false);
      }
      this.flashStatusBanner();
      return;
    }

    if (action.id === 'voice') {
      this.wakeVolumeOsd(1600);
    }

    this.controller?.triggerState(action.previewState, { volume: vol });
    this.flashStatusBanner();
  }

  private spawnStageRipple(
    clientX: number,
    clientY: number,
    color: string,
    delayMs = 0,
    maxRadius = 38
  ): void {
    if (this.reducedMotion) return;
    const rect = this.stageEl.getBoundingClientRect();
    this.ripples.push({
      x: clientX - rect.left,
      y: clientY - rect.top,
      startMs: performance.now() + delayMs,
      color,
      maxRadius,
    });
    this.ensureStageLoop();
  }

  private spawnClickRipples(
    clientX: number,
    clientY: number,
    kind: 'left_paw' | 'right_paw' | 'both_paws',
    withImmediateTap: boolean
  ): void {
    if (this.reducedMotion) return;
    if (kind === 'both_paws') {
      if (withImmediateTap) this.spawnStageRipple(clientX, clientY, 'rgba(249, 115, 22, 0.32)', 0, 26);
      // Double concentric ground ripple timed to MMB parabolic slam touchdown at t=0.40 (220ms)
      this.spawnStageRipple(clientX, clientY, 'rgba(249, 115, 22, 0.72)', 220, 52);
      this.spawnStageRipple(clientX, clientY, 'rgba(245, 183, 49, 0.58)', 275, 38);
    } else {
      const color = kind === 'right_paw' ? 'rgba(249, 115, 22, 0.62)' : 'rgba(245, 183, 49, 0.62)';
      if (withImmediateTap) this.spawnStageRipple(clientX, clientY, color, 0, 28);
      // Paw contact ripple at t=0.38..0.40 (135ms)
      this.spawnStageRipple(clientX, clientY, color, 135, 40);
    }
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
    window.removeEventListener('keydown', this.handleGlobalKeydown);
    document.removeEventListener('visibilitychange', this.handleVisibilityChange);
    this.reducedMotionMq?.removeEventListener?.('change', this.handleReducedMotionChange);
    this.coarsePointerMq?.removeEventListener?.('change', this.handleCoarsePointerChange);
    if (this.stageRafId !== null) {
      cancelAnimationFrame(this.stageRafId);
      this.stageRafId = null;
    }
    if (this.statusHideTimer !== null) window.clearTimeout(this.statusHideTimer);
    if (this.volumeOsdTimer !== null) window.clearTimeout(this.volumeOsdTimer);
    for (const entry of this.trashUndoStack) {
      if (entry.respawnTimer !== null) window.clearTimeout(entry.respawnTimer);
    }
    this.trashUndoStack = [];
    this.clearQueuedAct();
    this.closeContextMenu();
    this.controller?.destroy();
    this.controller = null;
  }
}
