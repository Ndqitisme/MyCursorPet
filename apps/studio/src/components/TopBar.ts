import type { CursorMode, LanguageCode, LoadedSkin } from '@mycursorpet/web';
import { getStrings } from '../i18n/strings';
import { PetStageRenderer, prepareHiDpiCanvas } from '../render/petStageRenderer';
import type { RegisteredSkinEntry } from '../services/skinRegistry';
import { makeIcon } from '../ui/icons';

export type StudioTabId = 'playground' | 'spritesheet' | 'mechanism';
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

const TAB_ORDER: readonly StudioTabId[] = ['playground', 'spritesheet', 'mechanism'];

export class TopBar {
  readonly el: HTMLElement;
  private brandAvatarEl!: HTMLDivElement;
  private brandSkinBadgeText!: HTMLSpanElement;
  private tabListEl!: HTMLDivElement;
  private tabIndicatorEl!: HTMLDivElement;
  private tabButtons = new Map<StudioTabId, HTMLButtonElement>();
  private soundBtn!: HTMLButtonElement;
  private modeBtn!: HTMLButtonElement;
  private themeBtn!: HTMLButtonElement;
  private langBtn!: HTMLButtonElement;
  private embedBtn!: HTMLButtonElement;
  private skinSwitcherEl!: HTMLDivElement;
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

    const title = document.createElement('span');
    title.className = 'brand-title';
    title.textContent = 'MyCursorPet';

    const badge = document.createElement('span');
    badge.className = 'brand-skin-badge';
    const dot = document.createElement('span');
    dot.className = 'brand-skin-dot';
    this.brandSkinBadgeText = document.createElement('span');
    this.brandSkinBadgeText.className = 'brand-skin-name';
    badge.append(dot, this.brandSkinBadgeText);

    brand.append(this.brandAvatarEl, title, badge);

    // Right Controls Container
    const right = document.createElement('div');
    right.className = 'topbar-right';

    // 3-Tab Segmented Control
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

    const divider1 = document.createElement('span');
    divider1.className = 'topbar-divider';
    divider1.setAttribute('aria-hidden', 'true');

    // Action Utility Group
    const utilGroup = document.createElement('div');
    utilGroup.className = 'ctrl-group';

    this.soundBtn = document.createElement('button');
    this.soundBtn.type = 'button';
    this.soundBtn.className = 'icon-btn pressable';
    this.soundBtn.addEventListener('click', () => this.callbacks.onToggleMute());

    this.modeBtn = document.createElement('button');
    this.modeBtn.type = 'button';
    this.modeBtn.className = 'pill-btn pressable';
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
    this.embedBtn.className = 'pill-btn pressable';
    this.embedBtn.addEventListener('click', () => this.callbacks.onOpenEmbed(this.embedBtn));

    utilGroup.append(this.soundBtn, this.modeBtn, this.themeBtn, this.langBtn, this.embedBtn);

    const divider2 = document.createElement('span');
    divider2.className = 'topbar-divider';
    divider2.setAttribute('aria-hidden', 'true');

    // Skin Switcher + Hidden File Input
    this.skinSwitcherEl = document.createElement('div');
    this.skinSwitcherEl.className = 'skin-switcher';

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

    right.append(this.tabListEl, divider1, utilGroup, divider2, this.skinSwitcherEl, this.fileInputEl);
    this.el.append(brand, right);
  }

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

  private renderSkinFaceInto(container: HTMLElement, skin: LoadedSkin, cssSize: number): void {
    container.replaceChildren();
    if (skin.avatarUrl) {
      const img = document.createElement('img');
      img.src = skin.avatarUrl;
      img.alt = '';
      img.width = cssSize;
      img.height = cssSize;
      img.onerror = () => {
        container.replaceChildren(this.makeSkinCanvas(skin, cssSize));
      };
      container.append(img);
      return;
    }
    container.append(this.makeSkinCanvas(skin, cssSize));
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

    // Brand avatar & skin badge (truncated cleanly for very long names — V2B3)
    this.renderSkinFaceInto(this.brandAvatarEl, state.activeSkin, 28);
    const activeSkinName =
      state.activeSkin.manifest.name[state.lang] ?? state.activeSkin.manifest.name.en;
    this.brandSkinBadgeText.textContent = activeSkinName;
    this.brandSkinBadgeText.title = activeSkinName;

    // Tabs
    const tabLabels: Record<StudioTabId, string> = {
      playground: s.tabs.playground,
      spritesheet: s.tabs.spritesheet,
      mechanism: s.tabs.mechanism,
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

    this.skinSwitcherEl.replaceChildren();
    let restoreTarget: HTMLButtonElement | null = null;
    for (const entry of state.skins) {
      const avatarBtn = document.createElement('button');
      avatarBtn.type = 'button';
      avatarBtn.className = `skin-avatar-btn pressable${entry.id === state.activeSkin.id ? ' is-selected' : ''}`;
      avatarBtn.dataset.skinBtn = entry.id;
      const skinName = entry.skin.manifest.name[state.lang] ?? entry.skin.manifest.name.en;
      avatarBtn.title = skinName;
      avatarBtn.setAttribute('aria-label', `${s.topbar.switchSkinPrefix} ${skinName}`);
      avatarBtn.setAttribute('aria-pressed', String(entry.id === state.activeSkin.id));
      this.renderSkinFaceInto(avatarBtn, entry.skin, 24);
      avatarBtn.addEventListener('click', () => this.callbacks.onSelectSkin(entry.id));
      if (focusedSkinId === entry.id) restoreTarget = avatarBtn;
      this.skinSwitcherEl.append(avatarBtn);
    }

    const importBtn = document.createElement('button');
    importBtn.type = 'button';
    importBtn.className = 'skin-import-btn pressable';
    importBtn.title = s.topbar.importPetpack;
    importBtn.setAttribute('aria-label', s.topbar.importPetpack);
    const importSpan = document.createElement('span');
    importSpan.className = 'skin-import-label';
    importSpan.textContent = s.topbar.importPetpack;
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
  }
}
