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

export class SpriteSheetTab {
  readonly el: HTMLElement;
  private toolbarEl!: HTMLDivElement;
  private contentEl!: HTMLDivElement;

  private skin!: LoadedSkin;
  private lang: LanguageCode = 'vi';
  private selectedAnim: SkinState | null = null;
  private verifyBg: VerifyBg = '#EDEDED';
  private showBaseline = false;
  private displaySize: TrueDisplaySize = 64;
  private direction: Direction8 = 'S';
  private highlightedFrame: number | null = null;

  constructor(
    private renderer: PetStageRenderer,
    private callbacks: SpriteSheetCallbacks
  ) {
    this.el = document.createElement('section');
    this.el.className = 'tab-panel';
    this.el.id = 'panel-spritesheet';
    this.el.setAttribute('role', 'tabpanel');
    this.el.setAttribute('aria-labelledby', 'tab-spritesheet');

    const view = document.createElement('div');
    view.className = 'spritesheet-view';

    this.toolbarEl = document.createElement('div');
    this.toolbarEl.className = 'ss-toolbar';

    this.contentEl = document.createElement('div');

    view.append(this.toolbarEl, this.contentEl);
    this.el.append(view);
  }

  update(skin: LoadedSkin, lang: LanguageCode): void {
    this.skin = skin;
    this.lang = lang;
    this.render();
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

    this.renderToolbar();
    if (this.selectedAnim) {
      this.renderDetail(this.selectedAnim);
    } else {
      this.renderOverview();
    }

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

      const frameCount = this.renderer.getFrameCount(this.skin, this.selectedAnim, this.direction);
      const mode = this.renderer.getEffectiveMode(this.skin, this.selectedAnim, this.direction);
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
    const cellW = Math.max(84, previewSize + 20);
    const cellH = Math.max(88, previewSize + 24);

    for (const state of SKIN_STATES) {
      const card = document.createElement('button');
      card.type = 'button';
      card.className = 'ss-anim-card';
      card.dataset.focusKey = `anim:${state}`;
      card.title = s.spritesheet.clickToInspect;

      const head = document.createElement('div');
      head.className = 'ss-anim-head';

      const nameEl = document.createElement('span');
      nameEl.className = 'ss-anim-name';
      nameEl.textContent = this.getAnimLabel(state);

      const frameCount = this.renderer.getFrameCount(this.skin, state, this.direction);
      const spec = this.skin.manifest.animations[state];
      const mode = this.renderer.getEffectiveMode(this.skin, state, this.direction);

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

      // 4 evenly-spaced sample frames
      const row = document.createElement('div');
      row.className = 'ss-sample-row';
      const sampleIndices = [0, 1, 2, 3].map((slot) =>
        frameCount <= 1 ? 0 : Math.round((slot / 3) * (frameCount - 1))
      );

      for (const frameIdx of sampleIndices) {
        const cell = this.makeFrameCell(state, frameIdx, frameCount, previewSize, cellW, cellH, false);
        row.append(cell);
      }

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

    // Direction strip for directional animations
    const animSpec = this.skin.manifest.animations[state];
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
      btn.className = `mini-seg-btn mono pressable${this.direction === d ? ' is-active' : ''}`;
      btn.dataset.focusKey = `dir:${d}`;
      btn.textContent = d;
      btn.disabled = !animSpec?.directional && d !== 'S';
      btn.addEventListener('click', () => {
        this.direction = d;
        this.render(`dir:${d}`);
      });
      dirSeg.append(btn);
    }
    dirStrip.append(dirSeg);
    detailBar.append(dirStrip);

    // 4x4 / N frame grid
    const grid = document.createElement('div');
    grid.className = `ss-detail-grid${this.displaySize === 128 ? ' size-128' : ''}`;

    const frameCount = this.renderer.getFrameCount(this.skin, state, this.direction);
    const canvasDim = Math.max(120, this.displaySize + 28);

    for (let i = 0; i < frameCount; i++) {
      const cell = this.makeFrameCell(
        state,
        i,
        frameCount,
        this.displaySize,
        canvasDim,
        canvasDim,
        true
      );
      if (this.highlightedFrame === i) {
        cell.classList.add('is-highlighted');
      }
      cell.style.cursor = 'pointer';
      cell.addEventListener('click', () => {
        this.highlightedFrame = i;
        grid.querySelectorAll('.ss-frame-cell').forEach((el, idx) => {
          el.classList.toggle('is-highlighted', idx === i);
        });
      });
      cell.addEventListener('dblclick', () => {
        this.callbacks.onInspectInMechanism?.(state, this.direction, i);
      });
      grid.append(cell);
    }

    wrap.append(detailBar, grid);
    this.contentEl.replaceChildren(wrap);
  }

  private makeFrameCell(
    state: SkinState,
    frameIndex: number,
    frameCount: number,
    displaySize: number,
    cssW: number,
    cssH: number,
    showIndexBadge: boolean
  ): HTMLDivElement {
    const cell = document.createElement('div');
    cell.className = `ss-frame-cell ${this.isDarkBg(this.verifyBg) ? 'is-bg-dark' : 'is-bg-light'}`;
    cell.style.backgroundColor = this.verifyBg;

    const halo = document.createElement('div');
    halo.className = 'ss-frame-halo';

    const canvas = document.createElement('canvas');
    canvas.className = 'ss-frame-canvas';
    canvas.style.width = `${cssW}px`;
    canvas.style.height = `${cssH}px`;

    const ctx = prepareHiDpiCanvas(canvas, cssW, cssH);
    if (ctx) {
      this.renderer.renderPose(ctx, {
        skin: this.skin,
        state,
        direction: this.direction,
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
      const effectiveDir: Direction8 = this.skin.manifest.animations[this.selectedAnim]?.directional
        ? this.direction
        : 'S';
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
    const payload = this.selectedAnim
      ? {
          skinId: this.skin.id,
          animation: this.selectedAnim,
          direction: this.direction,
          spec: this.skin.manifest.animations[this.selectedAnim],
          atlasFrames: this.skin.atlas?.frames?.[this.selectedAnim] ?? null,
          rigAnimation: this.skin.rig?.animations?.[this.selectedAnim] ?? null,
        }
      : {
          manifest: this.skin.manifest,
          atlas: this.skin.atlas,
        };

    const filename = this.selectedAnim
      ? `${this.skin.id}-${this.selectedAnim}.json`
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
}
