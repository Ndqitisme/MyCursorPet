import type { CursorMode, Direction8, LanguageCode, SkinState } from '@mycursorpet/web';
import { CustomizeTab } from './components/CustomizeTab';
import { EmbedModal } from './components/EmbedModal';
import { ImageSkinDialog } from './components/ImageSkinDialog';
import { MechanismTab } from './components/MechanismTab';
import { PlaygroundTab } from './components/PlaygroundTab';
import { SpriteSheetTab } from './components/SpriteSheetTab';
import { TopBar, type StudioTabId, type StudioTheme } from './components/TopBar';
import { getStrings } from './i18n/strings';
import { PetStageRenderer } from './render/petStageRenderer';
import { SkinRegistry } from './services/skinRegistry';
import { makeIcon } from './ui/icons';

export class StudioApp {
  private renderer = new PetStageRenderer();
  private registry = new SkinRegistry();

  private activeTab: StudioTabId = 'playground';
  private theme: StudioTheme = 'light';
  private lang: LanguageCode = 'vi';
  private mode: CursorMode = 'companion';
  private muted = false;
  private volume = 0.75;
  private squareMode = false;

  private topBar!: TopBar;
  private playgroundTab!: PlaygroundTab;
  private spriteSheetTab!: SpriteSheetTab;
  private mechanismTab!: MechanismTab;
  private customizeTab!: CustomizeTab;
  private embedModal!: EmbedModal;
  private imageSkinDialog!: ImageSkinDialog;
  private dropzoneEl!: HTMLDivElement;
  private dropzoneTitleEl!: HTMLHeadingElement;
  private dropzoneSubEl!: HTMLParagraphElement;
  private toastStackEl!: HTMLDivElement;
  private dragDepth = 0;

  async mount(root: HTMLElement): Promise<void> {
    this.readInitialUrlState();
    this.applyDocumentAttributes();

    const shell = document.createElement('div');
    shell.className = 'studio-shell';

    this.topBar = new TopBar(this.renderer, {
      onTabChange: (tab) => this.setTab(tab),
      onToggleMute: () => this.toggleMute(),
      onToggleMode: () => this.toggleMode(),
      onToggleTheme: () => this.toggleTheme(),
      onToggleLang: () => this.toggleLang(),
      onOpenEmbed: (triggerEl) => this.openEmbedModal(triggerEl),
      onSelectSkin: (skinId) => void this.selectSkin(skinId),
      onImportFile: (file) => this.importFile(file),
      onCreateFromImage: () => this.imageSkinDialog.open(this.lang),
    });

    const main = document.createElement('main');
    main.className = 'studio-main';

    this.playgroundTab = new PlaygroundTab(this.renderer, {
      onSwitchNextSkin: () => {
        const next = this.registry.getNextSkinEntry();
        if (next) void this.selectSkin(next.id);
      },
      onVolumeChange: (vol) => {
        this.volume = vol;
        if (vol > 0 && this.muted) this.muted = false;
        this.syncAllViews();
      },
      onToggleMute: () => this.toggleMute(),
      onToast: (msg, tone) => this.showToast(msg, tone),
    });

    this.spriteSheetTab = new SpriteSheetTab(this.renderer, {
      onToast: (msg, tone) => this.showToast(msg, tone),
      onInspectInMechanism: (state: SkinState, direction: Direction8, frameIndex: number) => {
        this.mechanismTab.inspectState(state, direction, frameIndex);
        this.setTab('mechanism');
      },
    });

    this.mechanismTab = new MechanismTab(this.renderer);

    this.customizeTab = new CustomizeTab(async (petpack, design) => {
      if (await this.importPetpack(petpack)) {
        this.mechanismTab.registerCustomDesign(this.registry.getActiveId(), design);
        this.setTab('playground');
      }
    });

    main.append(this.playgroundTab.el, this.spriteSheetTab.el, this.mechanismTab.el, this.customizeTab.el);

    this.embedModal = new EmbedModal(() => {
      this.showToast(getStrings(this.lang).toast.copiedCode, 'ok');
    });

    this.imageSkinDialog = new ImageSkinDialog((petpack) => this.importPetpack(petpack));

    this.buildDropzone();

    this.toastStackEl = document.createElement('div');
    this.toastStackEl.className = 'toast-stack';
    this.toastStackEl.setAttribute('aria-live', 'polite');

    shell.append(this.topBar.el, main, this.embedModal.el, this.imageSkinDialog.el, this.dropzoneEl, this.toastStackEl);
    root.replaceChildren(shell);
    shell.inert = true; // nothing works until the first skin is in

    // Load skins from /skins/ (falling back cleanly to enriched built-ins if needed)
    const activeSkin = await this.registry.initialize();
    this.mode = activeSkin.manifest.defaultMode ?? 'companion';

    // Initialize live pet on Playground
    this.playgroundTab.initLivePet(activeSkin, this.registry.getNextSkinEntry(), {
      lang: this.lang,
      mode: this.mode,
      muted: this.muted,
      volume: this.volume,
    });
    this.bindGlobalEvents();
    shell.inert = false;

    // Apply URL deep-link params if present (e.g. ?tab=mechanism&bones=1)
    const params = new URLSearchParams(window.location.search);
    if (params.get('bones') === '1' || params.get('bones') === 'true') {
      this.mechanismTab.setShowBones(true);
    }

    this.applyTabVisibility();
    this.syncAllViews();
  }

  private readInitialUrlState(): void {
    const params = new URLSearchParams(window.location.search);
    const tabParam = params.get('tab');
    if (tabParam === 'playground' || tabParam === 'spritesheet' || tabParam === 'mechanism' || tabParam === 'customize') {
      this.activeTab = tabParam;
    }
    const themeParam = params.get('theme');
    if (themeParam === 'light' || themeParam === 'dark') {
      this.theme = themeParam;
    }
    const langParam = params.get('lang');
    if (langParam === 'vi' || langParam === 'en') {
      this.lang = langParam;
    }
    const squareParam = params.get('square');
    this.squareMode = squareParam === '1' || squareParam === 'true';
  }

  private applyDocumentAttributes(): void {
    document.documentElement.setAttribute('data-theme', this.theme);
    document.documentElement.lang = this.lang;
    if (this.squareMode) {
      document.documentElement.setAttribute('data-square', '1');
    } else {
      document.documentElement.removeAttribute('data-square');
    }
  }

  private buildDropzone(): void {
    this.dropzoneEl = document.createElement('div');
    this.dropzoneEl.className = 'dropzone-overlay';
    this.dropzoneEl.setAttribute('aria-hidden', 'true');

    const card = document.createElement('div');
    card.className = 'dropzone-card';

    const iconWrap = document.createElement('div');
    iconWrap.className = 'dropzone-icon';
    iconWrap.append(makeIcon('upload', 26));

    this.dropzoneTitleEl = document.createElement('h3');
    this.dropzoneTitleEl.className = 'modal-title';

    this.dropzoneSubEl = document.createElement('p');
    this.dropzoneSubEl.className = 'modal-subtitle';

    card.append(iconWrap, this.dropzoneTitleEl, this.dropzoneSubEl);
    this.dropzoneEl.append(card);
  }

  private bindGlobalEvents(): void {
    window.addEventListener('keydown', (ev) => {
      if (ev.key === 'Escape') {
        if (this.embedModal.opened) {
          ev.preventDefault();
          this.embedModal.close();
          return;
        }
        if (this.playgroundTab.closePopups()) {
          ev.preventDefault();
        }
      }
    });

    // Global drag-and-drop for .petpack / .zip files
    window.addEventListener('dragenter', (ev) => {
      if (!ev.dataTransfer?.types.includes('Files')) return;
      ev.preventDefault();
      this.dragDepth += 1;
      this.dropzoneEl.classList.add('is-visible');
      this.dropzoneEl.setAttribute('aria-hidden', 'false');
    });

    window.addEventListener('dragover', (ev) => {
      if (!ev.dataTransfer?.types.includes('Files')) return;
      ev.preventDefault();
      ev.dataTransfer.dropEffect = 'copy';
    });

    window.addEventListener('dragleave', (ev) => {
      if (!ev.dataTransfer?.types.includes('Files')) return;
      this.dragDepth = Math.max(0, this.dragDepth - 1);
      if (this.dragDepth === 0) {
        this.dropzoneEl.classList.remove('is-visible');
        this.dropzoneEl.setAttribute('aria-hidden', 'true');
      }
    });

    window.addEventListener('drop', (ev) => {
      this.dragDepth = 0;
      this.dropzoneEl.classList.remove('is-visible');
      this.dropzoneEl.setAttribute('aria-hidden', 'true');
      const file = ev.dataTransfer?.files?.[0];
      if (!file) return;
      ev.preventDefault();
      this.importFile(file);
    });
  }

  private setTab(tab: StudioTabId): void {
    if (this.activeTab === tab) return;
    this.activeTab = tab;
    this.applyTabVisibility();
    this.syncAllViews();

    // Update URL query gently without reload (clean deep-link state)
    const url = new URL(window.location.href);
    url.searchParams.set('tab', tab);
    window.history.replaceState(null, '', url.toString());
  }

  private applyTabVisibility(): void {
    this.playgroundTab.el.hidden = this.activeTab !== 'playground';
    this.spriteSheetTab.el.hidden = this.activeTab !== 'spritesheet';
    this.mechanismTab.el.hidden = this.activeTab !== 'mechanism';
    this.customizeTab.el.hidden = this.activeTab !== 'customize';

    this.playgroundTab.setActive(this.activeTab === 'playground');
    this.spriteSheetTab.setActive(this.activeTab === 'spritesheet');
    this.mechanismTab.setActive(this.activeTab === 'mechanism');
    this.customizeTab.setActive(this.activeTab === 'customize');
  }

  private toggleMute(): void {
    this.muted = !this.muted;
    this.syncAllViews();
  }

  private toggleMode(): void {
    this.mode = this.mode === 'companion' ? 'replace' : 'companion';
    const s = getStrings(this.lang);
    const label = this.mode === 'replace' ? s.topbar.modeReplace : s.topbar.modeCompanion;
    this.showToast(s.toast.modeChanged(label), this.mode === 'replace' ? 'warn' : 'ok');
    this.syncAllViews();
  }

  private toggleTheme(): void {
    this.theme = this.theme === 'light' ? 'dark' : 'light';
    this.applyDocumentAttributes();
    this.syncAllViews();
  }

  private toggleLang(): void {
    this.lang = this.lang === 'vi' ? 'en' : 'vi';
    this.applyDocumentAttributes();
    this.syncAllViews();
  }

  private isActiveSkinCustom(): boolean {
    const activeId = this.registry.getActiveId();
    const entry = this.registry.getAll().find((e) => e.id === activeId);
    return (
      entry?.source === 'imported' ||
      activeId.startsWith('image-') ||
      activeId.startsWith('custom-')
    );
  }

  private openEmbedModal(triggerEl: HTMLButtonElement): void {
    const activeSkin = this.registry.getActiveSkin();
    this.embedModal.open(
      {
        skinId: activeSkin.id,
        mode: this.mode,
        lang: this.lang,
        scale: activeSkin.manifest.displaySizePx ?? 64,
        isCustomSkin: this.isActiveSkinCustom(),
      },
      triggerEl
    );
  }

  private async selectSkin(skinId: string): Promise<void> {
    const loaded = await this.registry.selectSkin(skinId);
    if (!loaded) return;
    const s = getStrings(this.lang);
    const name = loaded.manifest.name[this.lang] ?? loaded.manifest.name.en;
    this.syncAllViews();
    this.showToast(s.toast.skinLoaded(name), 'ok');
  }

  private importFile(file: File): void {
    if (file.type.startsWith('image/')) this.imageSkinDialog.open(this.lang, file);
    else void this.importPetpack(file);
  }

  private async importPetpack(file: File): Promise<boolean> {
    const s = getStrings(this.lang);
    try {
      const loaded = await this.registry.importPetpackFile(file);
      const name = loaded.manifest.name[this.lang] ?? loaded.manifest.name.en;
      this.syncAllViews();
      this.showToast(s.toast.petpackImported(name), 'ok');
      return true;
    } catch (err) {
      const reason = err instanceof Error ? err.message : String(err);
      this.showToast(s.toast.petpackError(reason), 'err');
      return false;
    }
  }

  private syncAllViews(): void {
    const activeSkin = this.registry.getActiveSkin();
    const s = getStrings(this.lang);

    this.dropzoneTitleEl.textContent = s.dropzone.title;
    this.dropzoneSubEl.textContent = s.dropzone.subtitle;

    this.topBar.update({
      tab: this.activeTab,
      theme: this.theme,
      lang: this.lang,
      mode: this.mode,
      muted: this.muted,
      activeSkin,
      skins: this.registry.getAll(),
    });

    this.playgroundTab.updateConfig({
      skin: activeSkin,
      nextSkinEntry: this.registry.getNextSkinEntry(),
      lang: this.lang,
      mode: this.mode,
      muted: this.muted,
      volume: this.volume,
    });

    this.spriteSheetTab.update(activeSkin, this.lang);
    this.mechanismTab.update(activeSkin, this.lang, this.theme);
    this.customizeTab.update(this.lang);

    this.embedModal.updateContext({
      skinId: activeSkin.id,
      mode: this.mode,
      lang: this.lang,
      scale: activeSkin.manifest.displaySizePx ?? 64,
      isCustomSkin: this.isActiveSkinCustom(),
    });
  }

  private showToast(message: string, tone: 'ok' | 'warn' | 'err' = 'ok'): void {
    const item = document.createElement('div');
    item.className = `toast-item is-${tone}`;

    const iconKey =
      tone === 'err' ? 'alertCircle' : tone === 'warn' ? 'alertTriangle' : 'checkCircle';
    const dot = document.createElement('span');
    dot.className = 'toast-dot';
    dot.style.display = 'inline-flex';
    dot.append(makeIcon(iconKey, 16));

    const txt = document.createElement('span');
    txt.textContent = message;

    item.append(dot, txt);
    this.toastStackEl.append(item);

    // Keep stack tidy (max 2 simultaneous toasts, auto-dismiss 2.5s — U3)
    while (this.toastStackEl.children.length > 2) {
      this.toastStackEl.firstElementChild?.remove();
    }

    window.setTimeout(() => {
      item.style.opacity = '0';
      item.style.transform = 'translateY(6px)';
      item.style.transition = 'opacity 160ms ease, transform 160ms ease';
      window.setTimeout(() => item.remove(), 180);
    }, 2500);
  }
}
