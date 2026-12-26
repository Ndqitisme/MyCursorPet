import type { CursorMode, LanguageCode, LoadedSkin } from '@mycursorpet/web';
import { getStrings } from '../i18n/strings';
import { PetStageRenderer, prepareHiDpiCanvas } from '../render/petStageRenderer';
import type { RegisteredSkinEntry } from '../services/skinRegistry';
import { makeIcon } from '../ui/icons';

export type StudioTabId = 'playground' | 'spritesheet' | 'mechanism' | 'customize';
export type StudioTheme = 'light' | 'dark';

export interface TopBarCallbacks {
  onTabChange: (tab: StudioTabId) => void;
  onToggleMute: () => void;
  onToggleMode: () => void;
  onToggleTheme: () => void;
  onToggleLang: () => void;
  onOpenEmbed: (triggerEl: HTMLButtonElement) => void;
  onSelectSkin: (skinId: string) => void;
  onImportFile: (file: File) => void;
  onCreateFromImage: () => void;
}

export interface TopBarState {
  tab: StudioTabId;
  theme: StudioTheme;
  lang: LanguageCode;
  mode: CursorMode;
  muted: boolean;
  activeSkin: LoadedSkin;
  skins: readonly RegisteredSkinEntry[];
}

const TAB_ORDER: readonly StudioTabId[] = ['playground', 'spritesheet', 'mechanism', 'customize'];

export class TopBar {
  readonly el: HTMLElement;
  private brandAvatarEl!: HTMLDivElement;
  private tabListEl!: HTMLDivElement;
  private tabIndicatorEl!: HTMLDivElement;
  private tabButtons = new Map<StudioTabId, HTMLButtonElement>();
  private soundBtn!: HTMLButtonElement;
  private modeBtn!: HTMLButtonElement;
  private themeBtn!: HTMLButtonElement;
  private langBtn!: HTMLButtonElement;
  private embedBtn!: HTMLButtonElement;
  private skinSwitcherEl!: HTMLDivElement;
  private skinMenuBtn!: HTMLButtonElement;
  private skinMenuEl!: HTMLDivElement;
  private fileInputEl!: HTMLInputElement;
  private resizeObserver: ResizeObserver;
  private currentState: TopBarState | null = null;

  constructor(
    private renderer: PetStageRenderer,
    private callbacks: TopBarCallbacks
  ) {
    this.el = document.createElement('header');
    this.el.className = 'topbar';
    this.buildDom();

    this.resizeObserver = new ResizeObserver(() => {
      if (this.currentState) {
        this.positionTabIndicator(this.currentState.tab);
      }
    });
    this.resizeObserver.observe(this.tabListEl);
  }

  private buildDom(): void {
    // Left Brand Group
    const brand = document.createElement('div');
    brand.className = 'topbar-brand';

    this.brandAvatarEl = document.createElement('div');
    this.brandAvatarEl.className = 'brand-avatar';
    this.brandAvatarEl.style.background = 'transparent';
    this.brandAvatarEl.style.border = 'none';
    this.brandAvatarEl.style.boxShadow = 'none';
    this.brandAvatarEl.style.borderRadius = '8px';
    this.brandAvatarEl.title = 'MyCursorPet';
    this.mountBrandIcon();

    const title = document.createElement('span');
    title.className = 'brand-title';
    title.textContent = 'MyCursorPet';

    brand.append(this.brandAvatarEl, title);

    // Right Controls Container
    const right = document.createElement('div');
    right.className = 'topbar-right';

    // Segmented Tab Control
    this.tabListEl = document.createElement('div');
    this.tabListEl.className = 'tab-segmented';
    this.tabListEl.setAttribute('role', 'tablist');
    this.tabListEl.setAttribute('aria-label', 'Studio views');

    this.tabIndicatorEl = document.createElement('div');
    this.tabIndicatorEl.className = 'tab-indicator';
    this.tabListEl.append(this.tabIndicatorEl);

    for (const tabId of TAB_ORDER) {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'tab-btn';
      btn.id = `tab-${tabId}`;
      btn.setAttribute('role', 'tab');
      btn.setAttribute('aria-controls', `panel-${tabId}`);
      btn.dataset.tab = tabId;
      btn.addEventListener('click', () => this.callbacks.onTabChange(tabId));
      btn.addEventListener('keydown', (ev) => this.handleTabKeydown(ev, tabId));
      this.tabButtons.set(tabId, btn);
      this.tabListEl.append(btn);
    }

    // Action Utility Group
    const utilGroup = document.createElement('div');
    utilGroup.className = 'ctrl-group';

    this.soundBtn = document.createElement('button');
    this.soundBtn.type = 'button';
    this.soundBtn.className = 'icon-btn pressable';
    this.soundBtn.addEventListener('click', () => this.callbacks.onToggleMute());

    this.modeBtn = document.createElement('button');
    this.modeBtn.type = 'button';
    this.modeBtn.className = 'pill-btn is-ghost pressable';
    this.modeBtn.addEventListener('click', () => this.callbacks.onToggleMode());

    this.themeBtn = document.createElement('button');
    this.themeBtn.type = 'button';
    this.themeBtn.className = 'icon-btn pressable';
    this.themeBtn.addEventListener('click', () => this.callbacks.onToggleTheme());

    this.langBtn = document.createElement('button');
    this.langBtn.type = 'button';
    this.langBtn.className = 'lang-btn pressable';
    this.langBtn.addEventListener('click', () => this.callbacks.onToggleLang());

    this.embedBtn = document.createElement('button');
    this.embedBtn.type = 'button';
    this.embedBtn.className = 'pill-btn is-ghost pressable';
    this.embedBtn.addEventListener('click', () => this.callbacks.onOpenEmbed(this.embedBtn));

    utilGroup.append(this.soundBtn, this.modeBtn, this.themeBtn, this.langBtn, this.embedBtn);

    // Skin Switcher + Hidden File Input
    this.skinSwitcherEl = document.createElement('div');
    this.skinSwitcherEl.className = 'skin-switcher';

    this.skinMenuBtn = document.createElement('button');
    this.skinMenuBtn.type = 'button';
    this.skinMenuBtn.className = 'skin-menu-btn pressable';
    this.skinMenuBtn.setAttribute('aria-expanded', 'false');
    this.skinMenuBtn.setAttribute('aria-controls', 'skin-menu');
    this.skinMenuBtn.addEventListener('click', () => this.setSkinMenuOpen(this.skinMenuEl.hidden));
    this.skinMenuEl = document.createElement('div');
    this.skinMenuEl.id = 'skin-menu';
    this.skinMenuEl.className = 'skin-menu';
    this.skinMenuEl.hidden = true;
    document.addEventListener('pointerdown', this.handleOutsidePointer);
    this.skinSwitcherEl.addEventListener('keydown', (ev) => {
      if (ev.key !== 'Escape' || this.skinMenuEl.hidden) return;
      ev.stopPropagation();
      this.setSkinMenuOpen(false);
      this.skinMenuBtn.focus();
    });

    this.fileInputEl = document.createElement('input');
    this.fileInputEl.type = 'file';
    this.fileInputEl.accept = '.petpack,.zip,application/zip';
    this.fileInputEl.className = 'sr-only';
    this.fileInputEl.tabIndex = -1;
    this.fileInputEl.setAttribute('aria-hidden', 'true');
    this.fileInputEl.addEventListener('change', () => {
      const file = this.fileInputEl.files?.[0];
      if (file) {
        this.callbacks.onImportFile(file);
        this.fileInputEl.value = '';
      }
    });

    right.append(this.tabListEl, utilGroup, this.skinSwitcherEl, this.fileInputEl);
    this.el.append(brand, right);
  }

  private setSkinMenuOpen(open: boolean): void {
    this.skinMenuEl.hidden = !open;
    this.skinMenuBtn.setAttribute('aria-expanded', String(open));
    if (open) this.skinMenuEl.querySelector('.is-selected')?.scrollIntoView({ block: 'nearest' });
  }

  private readonly handleOutsidePointer = (ev: PointerEvent): void => {
    if (!this.skinSwitcherEl.contains(ev.target as Node)) this.setSkinMenuOpen(false);
  };

  private handleTabKeydown(ev: KeyboardEvent, current: StudioTabId): void {
    const idx = TAB_ORDER.indexOf(current);
    let nextIdx = -1;
    if (ev.key === 'ArrowRight') nextIdx = (idx + 1) % TAB_ORDER.length;
    else if (ev.key === 'ArrowLeft') nextIdx = (idx - 1 + TAB_ORDER.length) % TAB_ORDER.length;
    else if (ev.key === 'Home') nextIdx = 0;
    else if (ev.key === 'End') nextIdx = TAB_ORDER.length - 1;
    if (nextIdx >= 0) {
      ev.preventDefault();
      const target = TAB_ORDER[nextIdx]!;
      this.callbacks.onTabChange(target);
      this.tabButtons.get(target)?.focus();
    }
  }

  private mountBrandIcon(): void {
    const base =
      (import.meta as unknown as { env?: { BASE_URL?: string } }).env?.BASE_URL || '/';
    const img = document.createElement('img');
    img.src = `${base}favicon.svg`;
    img.alt = '';
    img.width = 32;
    img.height = 32;
    img.style.width = '32px';
    img.style.height = '32px';
    img.onerror = () => {
      if (!img.src.endsWith('icon-192.png')) {
        img.src = `${base}icon-192.png`;
      }
    };
    this.brandAvatarEl.replaceChildren(img);
  }

  private renderSkinFaceInto(container: HTMLElement, avatarUrl: string | undefined, skin: LoadedSkin | null, cssSize: number): void {
    const draw = (): void => container.replaceChildren(...(skin ? [this.makeSkinCanvas(skin, cssSize)] : []));
    if (!avatarUrl) return draw();
    const img = document.createElement('img');
    img.src = avatarUrl;
    img.alt = '';
    img.width = cssSize;
    img.height = cssSize;
    img.onerror = draw;
    container.replaceChildren(img);
  }

  private makeSkinCanvas(skin: LoadedSkin, cssSize: number): HTMLCanvasElement {
    const canvas = document.createElement('canvas');
    canvas.style.width = `${cssSize}px`;
    canvas.style.height = `${cssSize}px`;
    const ctx = prepareHiDpiCanvas(canvas, cssSize, cssSize);
    if (ctx) {
      this.renderer.renderPose(ctx, {
        skin,
        state: 'idle',
        direction: 'S',
        frameIndex: 0,
        frameCount: 16,
        displaySize: cssSize * 0.96,
        canvasWidth: cssSize,
        canvasHeight: cssSize,
        anchorY: cssSize * 0.94,
        showShadow: false,
      });
    }
    return canvas;
  }

  positionTabIndicator(tab: StudioTabId): void {
    const btn = this.tabButtons.get(tab);
    if (!btn) return;
    const x = btn.offsetLeft - 3;
    const w = btn.offsetWidth;
    if (w > 0) {
      this.tabIndicatorEl.style.width = `${w}px`;
      this.tabIndicatorEl.style.transform = `translateX(${x}px)`;
    }
  }

  update(state: TopBarState): void {
    this.currentState = state;
    const s = getStrings(state.lang);

    // Active skin display name (shown in skin switcher; top-left brand emblem stays unified MyCursorPet icon)
    const activeSkinName =
      state.activeSkin.manifest.name[state.lang] ?? state.activeSkin.manifest.name.en;
    this.brandAvatarEl.title = `MyCursorPet · ${activeSkinName}`;

    // Tabs
    const tabLabels: Record<StudioTabId, string> = {
      playground: s.tabs.playground,
      spritesheet: s.tabs.spritesheet,
      mechanism: s.tabs.mechanism,
      customize: s.tabs.customize,
    };
    for (const tabId of TAB_ORDER) {
      const btn = this.tabButtons.get(tabId)!;
      const selected = state.tab === tabId;
      btn.textContent = tabLabels[tabId];
      btn.setAttribute('aria-selected', String(selected));
      btn.tabIndex = selected ? 0 : -1;
    }
    requestAnimationFrame(() => this.positionTabIndicator(state.tab));

    // Sound toggle
    this.soundBtn.replaceChildren(makeIcon(state.muted ? 'volumeOff' : 'volumeOn', 16));
    const soundLabel = state.muted ? s.topbar.soundOff : s.topbar.soundOn;
    this.soundBtn.setAttribute('aria-label', soundLabel);
    this.soundBtn.title = soundLabel;
    this.soundBtn.setAttribute('aria-pressed', String(!state.muted));

    // Mode toggle (Companion / Replace)
    const isReplace = state.mode === 'replace';
    this.modeBtn.classList.toggle('is-mode-replace', isReplace);
    const modeLabel = document.createElement('span');
    modeLabel.className = 'pill-label-hide-md';
    modeLabel.textContent = isReplace ? s.topbar.modeReplace : s.topbar.modeCompanion;
    this.modeBtn.replaceChildren(
      makeIcon(isReplace ? 'sparkles' : 'pointer', 15),
      modeLabel
    );
    this.modeBtn.title = s.topbar.modeTooltip;
    this.modeBtn.setAttribute('aria-label', `${s.topbar.modeTooltip}: ${modeLabel.textContent}`);

    // Theme toggle
    this.themeBtn.replaceChildren(makeIcon(state.theme === 'dark' ? 'sun' : 'moon', 16));
    const themeLabel = state.theme === 'dark' ? s.topbar.themeToLight : s.topbar.themeToDark;
    this.themeBtn.setAttribute('aria-label', themeLabel);
    this.themeBtn.title = themeLabel;

    // Language toggle
    this.langBtn.textContent = state.lang.toUpperCase();
    this.langBtn.setAttribute('aria-label', s.topbar.langToggle);
    this.langBtn.title = s.topbar.langToggle;

    // Embed button
    const embedLabel = document.createElement('span');
    embedLabel.className = 'pill-label-hide-md';
    embedLabel.textContent = s.topbar.embedBtn;
    this.embedBtn.replaceChildren(makeIcon('code', 15), embedLabel);
    this.embedBtn.title = s.topbar.embedBtn;
    this.embedBtn.setAttribute('aria-label', s.topbar.embedBtn);

    // Skin Switcher Avatars + Import .petpack (preserve keyboard focus across rebuild — V2U2)
    const activeEl = document.activeElement as HTMLElement | null;
    const focusedSkinId = activeEl?.closest<HTMLElement>('[data-skin-btn]')?.dataset.skinBtn ?? null;
    const focusedImport = Boolean(activeEl?.closest('.skin-import-btn'));

    const menuFocused = activeEl === this.skinMenuBtn;
    const face = document.createElement('span');
    face.className = 'skin-menu-face';
    this.renderSkinFaceInto(face, state.activeSkin.avatarUrl, state.activeSkin, 24);
    const skinLabel = document.createElement('span');
    skinLabel.className = 'skin-menu-label';
    skinLabel.textContent = activeSkinName;
    const caret = makeIcon('chevronDown', 13, 'skin-menu-caret');
    this.skinMenuBtn.replaceChildren(face, skinLabel, caret);
    this.skinMenuBtn.title = `${s.topbar.skinMenu}: ${activeSkinName}`;
    this.skinMenuBtn.setAttribute('aria-label', `${s.topbar.switchSkinPrefix}: ${activeSkinName}`);

    this.skinMenuEl.replaceChildren();
    let restoreTarget: HTMLButtonElement | null = menuFocused ? this.skinMenuBtn : null;
    for (const entry of state.skins) {
      const selected = entry.id === state.activeSkin.id;
      const avatarBtn = document.createElement('button');
      avatarBtn.type = 'button';
      avatarBtn.className = `skin-avatar-btn pressable${selected ? ' is-selected' : ''}`;
      avatarBtn.dataset.skinBtn = entry.id;
      const skinName = entry.manifest.name[state.lang] ?? entry.manifest.name.en;
      avatarBtn.setAttribute('aria-label', `${s.topbar.switchSkinPrefix} ${skinName}`);
      avatarBtn.setAttribute('aria-pressed', String(selected));
      const pic = document.createElement('span');
      pic.className = 'skin-avatar-pic';
      this.renderSkinFaceInto(pic, entry.avatarUrl, entry.skin, 44);
      const nameEl = document.createElement('span');
      nameEl.className = 'skin-avatar-name';
      nameEl.textContent = skinName;
      nameEl.title = skinName;
      avatarBtn.append(pic, nameEl);
      avatarBtn.addEventListener('click', () => {
        this.setSkinMenuOpen(false);
        this.callbacks.onSelectSkin(entry.id);
      });
      if (!this.skinMenuEl.hidden && focusedSkinId === entry.id) restoreTarget = avatarBtn;
      this.skinMenuEl.append(avatarBtn);
    }
    const menuActions = document.createElement('div');
    menuActions.className = 'skin-menu-actions';

    const createBtn = document.createElement('button');
    createBtn.type = 'button';
    createBtn.className = 'pill-btn pressable skin-create-btn';
    createBtn.append(makeIcon('sparkles', 14), s.topbar.createFromImage);
    createBtn.addEventListener('click', () => {
      this.setSkinMenuOpen(false);
      this.callbacks.onCreateFromImage();
    });

    const menuImportBtn = document.createElement('button');
    menuImportBtn.type = 'button';
    menuImportBtn.className = 'pill-btn pressable skin-menu-import-btn';
    menuImportBtn.append(makeIcon('plus', 14), s.topbar.importPetpack);
    menuImportBtn.addEventListener('click', () => {
      this.setSkinMenuOpen(false);
      this.fileInputEl.click();
    });

    menuActions.append(createBtn, menuImportBtn);
    this.skinMenuEl.append(menuActions);
    this.skinSwitcherEl.replaceChildren(this.skinMenuBtn, this.skinMenuEl);

    const importBtn = document.createElement('button');
    importBtn.type = 'button';
    importBtn.className = 'skin-import-btn pressable';
    importBtn.title = s.topbar.importPetpack;
    importBtn.setAttribute('aria-label', s.topbar.importPetpack);
    const importSpan = document.createElement('span');
    importSpan.className = 'skin-import-label';
    importSpan.textContent = s.topbar.importPetpackShort;
    importBtn.append(makeIcon('plus', 14), importSpan);
    importBtn.addEventListener('click', () => this.fileInputEl.click());
    if (focusedImport) restoreTarget = importBtn;
    this.skinSwitcherEl.append(importBtn);

    if (restoreTarget) {
      restoreTarget.focus();
    }
  }

  destroy(): void {
    this.resizeObserver.disconnect();
    document.removeEventListener('pointerdown', this.handleOutsidePointer);
  }
}
