import type { CanonicalView5, LanguageCode } from '@mycursorpet/web';
import { getStrings } from '../i18n/strings';
import {
  ACCESSORIES, COLOR_SLOTS, EARS, MARKS, MUZZLES, NO_WEBGL2, PRESETS, PRESET_IDS, PUPILS, SOCKS, TAILS, colorUsed, markAvailable, randomDesign,
  type CharacterDesign, type PresetId,
} from '../services/characterDesign';
import { CLIPS, VIEW_YAW } from '../services/characterRig';
import { CharacterPainter, buildCharacterPetpack } from '../services/characterSkin';
import { FRAME, downloadPetpack, type TrimmedFrame } from '../services/skinPack';
import { makeIcon } from '../ui/icons';

/** Movements offered in the preview, with the speed they have in the pack. */
const PREVIEW_FPS = { idle: 8, walk: 20, run: 22, sit: 8, sleep: 6, stretch: 23, act_wash: 11.4, act_pet: 12.2 };
type PreviewClip = keyof typeof PREVIEW_FPS;
const PREVIEW_CLIPS = Object.keys(PREVIEW_FPS) as PreviewClip[];
const VIEWS = Object.keys(VIEW_YAW) as CanonicalView5[];
/** Working pixels per frame pixel: twice the pack's detail, or the pack's own when the graphics are drawn by the processor. */
const SHARP = 4, FAST = 2;
const SLOW_FRAME_MS = 120;
/** One slow frame may only mean that the computer was busy. */
const SLOW_FRAMES = 3;

/** Tab 4: change the shape and colours of a built-in character and turn the result into a skin. */
export class CustomizeTab {
  readonly el = document.createElement('section');
  private lang: LanguageCode | null = null;
  private preset: PresetId = 'muc';
  private design: CharacterDesign = structuredClone(PRESETS.muc);
  private clip: PreviewClip = 'idle';
  private view: CanonicalView5 = 'S';
  private nameEdited = false;
  private busy = false;
  private supported = true;

  private readonly painter = new CharacterPainter();
  private readonly reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
  private raf = 0;
  private unit = SHARP;
  private slowFrames = 0;
  /** Frames of the current design, movement and view; version changes when they stop being valid. */
  private frames = new Map<number, TrimmedFrame>();
  private version = 0;
  private drawing = false;
  private failedVersion = -1;
  private shown: TrimmedFrame | null = null;
  private progressState: { done: number; total: number } | null = null;

  private readonly canvasEl = document.createElement('canvas');
  private readonly placeholderEl = document.createElement('img');
  private readonly fallbackNoteEl = document.createElement('span');
  private readonly messageEl = document.createElement('p');
  private readonly nameInput = document.createElement('input');
  private readonly progressEl = document.createElement('progress');
  private readonly progressText = document.createElement('span');
  private readonly errorEl = document.createElement('p');
  private readonly useBtn = document.createElement('button');
  private readonly saveBtn = document.createElement('button');
  /** Copy the current design into the controls. */
  private syncers: (() => void)[] = [];

  constructor(private readonly onCreate: (petpack: File, design: CharacterDesign) => Promise<void>) {
    this.el.className = 'tab-panel';
    this.el.id = 'panel-customize';
    this.el.setAttribute('role', 'tabpanel');
    this.el.setAttribute('aria-labelledby', 'tab-customize');
    this.canvasEl.className = 'cz-canvas';
    this.canvasEl.setAttribute('role', 'img');
    this.placeholderEl.className = 'cz-placeholder';
    this.placeholderEl.alt = '';
    this.fallbackNoteEl.className = 'cz-fallback-note';
    this.fallbackNoteEl.hidden = true;
    this.messageEl.className = 'cz-message';
    this.progressText.className = 'cz-progress-text tabular-nums';
    this.errorEl.className = 'cz-error';
    this.errorEl.setAttribute('role', 'alert');
    this.nameInput.maxLength = 32;
    this.nameInput.addEventListener('input', () => {
      this.nameEdited = true;
      this.syncButtons();
    });
    for (const btn of [this.useBtn, this.saveBtn]) btn.type = 'button';
    this.useBtn.className = 'pill-btn is-accent pressable';
    this.saveBtn.className = 'pill-btn pressable';
    this.useBtn.addEventListener('click', () => void this.build((pack) => this.onCreate(pack, structuredClone(this.design))));
    this.saveBtn.addEventListener('click', () => void this.build(downloadPetpack));
  }

  update(lang: LanguageCode): void {
    if (lang === this.lang) return;
    this.lang = lang;
    this.render();
  }

  setActive(active: boolean): void {
    cancelAnimationFrame(this.raf);
    if (active) this.raf = requestAnimationFrame(this.tick);
  }

  // ---------------------------------------------------------------- controls
  private render(): void {
    const s = getStrings(this.lang!), c = s.customize;
    this.syncers = [];

    const stage = document.createElement('div');
    stage.className = 'cz-stage';
    this.canvasEl.setAttribute('aria-label', c.preview);
    this.syncPlaceholder();
    this.fallbackNoteEl.textContent = c.fallback2dNote;
    this.fallbackNoteEl.hidden = !this.painter.usingFallback;
    stage.append(this.placeholderEl, this.canvasEl, this.messageEl, this.fallbackNoteEl);
    if (!this.supported) this.messageEl.textContent = c.noWebgl;
    else if (!this.shown) this.messageEl.textContent = c.drawing;
    const clipLabel = (id: PreviewClip): string =>
      id === 'act_wash' ? s.playground.acts.wash : id === 'act_pet' ? s.playground.acts.pet : s.defaultStateLabels[id];
    const viewing = document.createElement('div');
    viewing.className = 'cz-card';
    const canTurn = (): boolean => CLIPS[this.clip]!.views.length > 1;
    const views = this.choice(c.view, VIEWS, (v) => c.views[v], () => this.view, (v) => (this.view = v), canTurn);
    this.syncers.push(() => (views.querySelector('legend')!.textContent = canTurn() ? c.view : c.fixedView));
    viewing.append(this.choice(c.movement, PREVIEW_CLIPS, clipLabel, () => this.clip, (v) => (this.clip = v)), views);
    const left = document.createElement('div');
    left.className = 'cz-left';
    left.append(stage, viewing);

    const tools = document.createElement('div');
    tools.className = 'cz-tools';
    tools.append(
      this.toolButton('dices', c.random, () => this.setDesign(randomDesign())),
      this.toolButton('reset', c.reset, () => this.setDesign(structuredClone(PRESETS[this.preset])))
    );
    const presetHint = document.createElement('p');
    presetHint.className = 'cz-note';
    presetHint.textContent = c.presetHint;
    const presetCard = document.createElement('section');
    presetCard.className = 'cz-card cz-presets';
    const presetHead = document.createElement('div');
    presetHead.className = 'cz-card-head';
    const presetTitle = document.createElement('h2');
    presetTitle.className = 'cz-title';
    presetTitle.textContent = c.presetGroup;
    presetHead.append(presetTitle, tools);
    presetCard.append(
      presetHead,
      this.choice(c.presetGroup, PRESET_IDS, (id) => c.presets[id], () => this.preset, (id) => {
        this.preset = id;
        this.design = structuredClone(PRESETS[id]);
        this.syncName();
      }, undefined, (id) => `/skins/${id}/preview/avatar.png`),
      presetHint
    );

    const shapes = this.card(c.shapeGroup);
    shapes.classList.add('cz-shapes');
    const d = <K extends 'ears' | 'tail' | 'muzzle' | 'pupil' | 'socks' | 'accessory'>(key: K, title: string, options: readonly CharacterDesign[K][], labels: Record<CharacterDesign[K], string>) =>
      this.choice(title, options, (v) => labels[v], () => this.design[key], (v) => (this.design[key] = v));
    shapes.append(
      d('ears', c.ears, EARS, c.earKinds),
      d('tail', c.tail, TAILS, c.tailKinds),
      d('muzzle', c.muzzle, MUZZLES, c.muzzleKinds),
      d('pupil', c.pupil, PUPILS, c.pupilKinds),
      d('accessory', c.accessory, ACCESSORIES, c.accessoryKinds),
      d('socks', c.socks, SOCKS, c.sockKinds),
      this.markBoxes(c.marks, c.markKinds)
    );

    const colors = this.card(c.colorGroup);
    const grid = document.createElement('div');
    grid.className = 'cz-colors';
    for (const slot of COLOR_SLOTS) {
      const input = document.createElement('input');
      input.type = 'color';
      input.addEventListener('input', () => {
        this.design.colors[slot] = input.value;
        this.changed();
      });
      this.syncers.push(() => {
        input.value = this.design.colors[slot];
        input.disabled = !colorUsed(this.design, slot);
      });
      const label = document.createElement('label');
      label.className = 'cz-color';
      label.append(input, c.colors[slot]);
      grid.append(label);
    }
    colors.append(grid);

    const field = document.createElement('label');
    field.className = 'cz-name';
    const caption = document.createElement('span');
    caption.textContent = c.name;
    field.append(caption, this.nameInput);
    this.useBtn.textContent = c.use;
    this.saveBtn.textContent = c.save;
    this.progressEl.setAttribute('aria-label', c.packing);
    const actions = document.createElement('div');
    actions.className = 'cz-actions';
    actions.append(this.saveBtn, this.useBtn);
    const save = document.createElement('div');
    save.className = 'cz-card cz-save';
    save.append(field, actions, this.errorEl, this.progressText, this.progressEl);

    const right = document.createElement('div');
    right.className = 'cz-right';
    right.append(presetCard, shapes, colors, save);
    const page = document.createElement('div');
    page.className = 'customize-view';
    page.append(left, right);
    this.el.replaceChildren(page);
    this.syncName();
    this.showProgress(this.progressState);
    this.sync();
  }

  private syncPlaceholder(): void {
    const src = `/skins/${this.preset}/preview/avatar.png`;
    if (this.placeholderEl.getAttribute('src') !== src) {
      this.placeholderEl.src = src;
    }
    this.placeholderEl.hidden = Boolean(this.shown);
  }

  private card(title: string): HTMLElement {
    const card = document.createElement('section');
    card.className = 'cz-card';
    const h = document.createElement('h2');
    h.className = 'cz-title';
    h.textContent = title;
    card.append(h);
    return card;
  }

  private toolButton(icon: 'dices' | 'reset', text: string, onClick: () => void): HTMLButtonElement {
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'pill-btn pressable';
    btn.append(makeIcon(icon, 15), text);
    btn.addEventListener('click', onClick);
    return btn;
  }

  /** One row of options; native radio buttons give the arrow keys and the screen reader text. */
  private choice<T extends string>(
    title: string, options: readonly T[], label: (v: T) => string, get: () => T, set: (v: T) => void,
    enabled: () => boolean = () => true, picture?: (v: T) => string
  ): HTMLFieldSetElement {
    const { box, chips } = this.fieldset(title);
    const group = `cz-${this.syncers.length}`;
    for (const value of options) {
      const input = this.chip(chips, 'radio', label(value), picture?.(value));
      input.name = group;
      input.addEventListener('change', () => {
        set(value);
        this.changed();
      });
      this.syncers.push(() => (input.checked = get() === value));
    }
    this.syncers.push(() => (box.disabled = !enabled()));
    return box;
  }

  private markBoxes(title: string, labels: Record<(typeof MARKS)[number], string>): HTMLFieldSetElement {
    const { box, chips } = this.fieldset(title);
    for (const mark of MARKS) {
      const input = this.chip(chips, 'checkbox', labels[mark]);
      input.addEventListener('change', () => {
        this.design.marks[mark] = input.checked;
        this.changed();
      });
      this.syncers.push(() => {
        input.disabled = !markAvailable(this.design, mark);
        input.checked = this.design.marks[mark] && !input.disabled;
      });
    }
    return box;
  }

  private fieldset(title: string): { box: HTMLFieldSetElement; chips: HTMLDivElement } {
    const box = document.createElement('fieldset');
    box.className = 'cz-field';
    const legend = document.createElement('legend');
    legend.textContent = title;
    const chips = document.createElement('div');
    chips.className = 'cz-chips';
    box.append(legend, chips);
    return { box, chips };
  }

  private chip(chips: HTMLElement, type: 'radio' | 'checkbox', text: string, picture?: string): HTMLInputElement {
    const input = document.createElement('input');
    input.type = type;
    input.className = 'sr-only';
    const label = document.createElement('label');
    label.className = 'cz-chip';
    label.append(input);
    if (picture) {
      const img = document.createElement('img');
      img.src = picture;
      img.alt = '';
      label.classList.add('has-picture');
      label.append(img);
    }
    label.append(text);
    chips.append(label);
    return input;
  }

  private setDesign(design: CharacterDesign): void {
    this.design = design;
    this.changed();
  }

  private changed(): void {
    this.version++;
    this.frames.clear();
    this.errorEl.textContent = '';
    this.syncPlaceholder();
    this.sync();
  }

  private sync(): void {
    for (const sync of this.syncers) sync();
    this.syncButtons();
  }

  private syncName(): void {
    const c = getStrings(this.lang!).customize;
    if (!this.nameEdited) this.nameInput.value = c.defaultName(c.presets[this.preset]);
  }

  private syncButtons(): void {
    const ready = this.supported && !this.busy && Boolean(this.nameInput.value.trim());
    this.useBtn.disabled = !ready;
    this.saveBtn.disabled = !ready;
  }

  // ---------------------------------------------------------------- preview
  private readonly tick = (now: number): void => {
    this.raf = requestAnimationFrame(this.tick);
    const index = this.reducedMotion.matches ? 0 : Math.floor((now / 1000) * PREVIEW_FPS[this.clip]) % CLIPS[this.clip]!.frames;
    const ready = this.frames.get(index);
    if (ready) this.show(ready, this.unit);
    else if (!this.drawing && this.supported && this.failedVersion !== this.version) void this.drawFrame(index);
  };

  /** One request at a time: while a colour is dragged only the newest state is drawn. */
  private async drawFrame(index: number): Promise<void> {
    const { version, clip, unit } = this;
    const warm = this.frames.size > 0 && !this.busy, start = performance.now();
    this.drawing = true;
    try {
      const frame = await this.painter.frame(this.design, clip, CLIPS[clip]!.views.length > 1 ? this.view : 'S', index, unit);
      if (version !== this.version) return;
      this.show(frame, unit);
      if (warm) this.slowFrames = performance.now() - start > SLOW_FRAME_MS ? this.slowFrames + 1 : 0;
      if (unit === SHARP && this.slowFrames === SLOW_FRAMES) {
        this.unit = FAST;
        this.frames.clear();
      } else {
        this.frames.set(index, frame);
      }
      this.messageEl.textContent = '';
      if (this.lang) {
        this.fallbackNoteEl.textContent = getStrings(this.lang).customize.fallback2dNote;
        this.fallbackNoteEl.hidden = !this.painter.usingFallback;
      }
    } catch (err) {
      if (version !== this.version) return;
      this.failedVersion = version;
      this.fail(err);
    } finally {
      this.drawing = false;
    }
  }

  private show(frame: TrimmedFrame, unit: number): void {
    if (frame === this.shown) return;
    this.shown = frame;
    this.placeholderEl.hidden = true;
    this.canvasEl.width = this.canvasEl.height = (FRAME * unit) / 2; // also clears it
    this.canvasEl.getContext('2d')!.putImageData(frame.image, frame.x, frame.y);
  }

  private fail(err: unknown): void {
    const c = getStrings(this.lang!).customize;
    const reason = err instanceof Error ? err.message : String(err);
    if (reason === NO_WEBGL2) {
      this.supported = false;
      this.messageEl.textContent = c.noWebgl;
      this.syncButtons();
    } else {
      this.errorEl.textContent = c.failed(reason);
    }
  }

  // ---------------------------------------------------------------- pack
  private showProgress(state: { done: number; total: number } | null): void {
    this.progressState = state;
    const c = getStrings(this.lang!).customize;
    this.progressEl.hidden = this.progressText.hidden = !state;
    if (!state) return;
    this.progressEl.max = state.total;
    this.progressEl.value = state.done;
    this.progressText.textContent = state.done < state.total ? c.progress(state.done, state.total) : c.packing;
  }

  private async build(use: (petpack: File) => void | Promise<void>): Promise<void> {
    if (this.busy) return;
    this.busy = true;
    this.syncButtons();
    this.errorEl.textContent = '';
    try {
      const pack = await buildCharacterPetpack(this.painter, this.nameInput.value.trim(), this.preset, structuredClone(this.design), (done, total) => this.showProgress({ done, total }));
      await use(pack);
    } catch (err) {
      this.fail(err);
    } finally {
      this.busy = false;
      this.showProgress(null);
      this.syncButtons();
    }
  }
}
