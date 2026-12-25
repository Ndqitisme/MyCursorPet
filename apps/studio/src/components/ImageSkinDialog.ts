import type { LanguageCode } from '@mycursorpet/web';
import { getStrings } from '../i18n/strings';
import { buildImagePetpack, makeSticker } from '../services/imageSkin';
import { makeIcon } from '../ui/icons';

const MAX_IMAGE_BYTES = 20 * 1024 * 1024;

/** Asks for one picture or emoji and turns it into a skin. */
export class ImageSkinDialog {
  readonly el = document.createElement('dialog');
  private lang: LanguageCode = 'vi';
  private file: File | null = null;
  private sticker: HTMLCanvasElement | null = null;
  private previewSeq = 0;
  private busy = false;

  private readonly nameInput = document.createElement('input');
  private readonly emojiInput = document.createElement('input');
  private readonly fileInput = document.createElement('input');
  private readonly cutInput = document.createElement('input');
  private readonly previewEl = document.createElement('div');
  private readonly errorEl = document.createElement('p');
  private readonly useBtn = document.createElement('button');
  private readonly saveBtn = document.createElement('button');

  constructor(private readonly onCreate: (petpack: File) => Promise<void>) {
    this.el.className = 'image-skin-dialog';
    this.el.addEventListener('click', (ev) => {
      if (ev.target === this.el) this.el.close();
    });
    this.nameInput.maxLength = 32;
    this.emojiInput.maxLength = 16;
    this.fileInput.type = 'file';
    this.fileInput.accept = 'image/*';
    this.fileInput.hidden = true;
    this.cutInput.type = 'checkbox';
    this.cutInput.checked = true;
    this.previewEl.className = 'image-skin-preview';
    this.errorEl.className = 'image-skin-error';
    this.errorEl.setAttribute('role', 'alert');
    for (const btn of [this.useBtn, this.saveBtn]) btn.type = 'button';
    this.useBtn.className = 'pill-btn is-accent pressable';
    this.saveBtn.className = 'pill-btn pressable';

    this.nameInput.addEventListener('input', () => this.syncButtons());
    this.cutInput.addEventListener('change', () => void this.refreshPreview());
    this.emojiInput.addEventListener('input', () => {
      this.file = null;
      void this.refreshPreview();
    });
    this.fileInput.addEventListener('change', () => {
      const file = this.fileInput.files?.[0];
      this.fileInput.value = '';
      if (file) this.setFile(file);
    });
    this.useBtn.addEventListener('click', () =>
      void this.build(async (pack) => {
        await this.onCreate(pack);
        this.el.close();
      })
    );
    this.saveBtn.addEventListener('click', () =>
      void this.build((pack) => {
        const a = document.createElement('a');
        a.href = URL.createObjectURL(pack);
        a.download = pack.name;
        a.click();
        window.setTimeout(() => URL.revokeObjectURL(a.href), 10_000);
      })
    );
  }

  open(lang: LanguageCode, file?: File): void {
    this.lang = lang;
    this.render();
    if (!this.el.open) this.el.showModal();
    if (file) this.setFile(file);
    else void this.refreshPreview();
  }

  private setFile(file: File): void {
    this.file = file;
    this.emojiInput.value = '';
    if (!this.nameInput.value.trim()) this.nameInput.value = file.name.replace(/\.[^.]+$/, '').slice(0, 32);
    void this.refreshPreview();
  }

  private render(): void {
    const s = getStrings(this.lang).imageSkin;
    const title = document.createElement('h2');
    title.className = 'modal-title';
    title.id = 'image-skin-title';
    title.textContent = s.title;
    this.el.setAttribute('aria-labelledby', title.id);
    const closeBtn = document.createElement('button');
    closeBtn.type = 'button';
    closeBtn.className = 'icon-btn pressable';
    closeBtn.setAttribute('aria-label', s.close);
    closeBtn.append(makeIcon('close', 18));
    closeBtn.addEventListener('click', () => this.el.close());
    const header = document.createElement('div');
    header.className = 'modal-header';
    header.append(title, closeBtn);

    const field = (text: string, ...controls: HTMLElement[]): HTMLLabelElement => {
      const label = document.createElement('label');
      label.className = 'image-skin-field';
      const caption = document.createElement('span');
      caption.textContent = text;
      label.append(caption, ...controls);
      return label;
    };
    const pickBtn = document.createElement('button');
    pickBtn.type = 'button';
    pickBtn.className = 'pill-btn pressable';
    pickBtn.append(makeIcon('upload', 14), s.pickImage);
    pickBtn.addEventListener('click', () => this.fileInput.click());
    this.emojiInput.placeholder = s.emojiHint;
    const cut = document.createElement('label');
    cut.className = 'image-skin-check';
    cut.append(this.cutInput, s.removeBackground);

    const form = document.createElement('div');
    form.className = 'image-skin-form';
    form.append(field(s.name, this.nameInput), pickBtn, this.fileInput, field(s.emoji, this.emojiInput), cut);

    this.useBtn.textContent = s.use;
    this.saveBtn.textContent = s.save;
    const actions = document.createElement('div');
    actions.className = 'image-skin-actions';
    actions.append(this.saveBtn, this.useBtn);

    const cols = document.createElement('div');
    cols.className = 'image-skin-cols';
    cols.append(this.previewEl, form);
    const body = document.createElement('div');
    body.className = 'modal-body';
    body.append(cols, this.errorEl, actions);
    this.el.replaceChildren(header, body);
  }

  private async refreshPreview(): Promise<void> {
    const seq = ++this.previewSeq;
    const s = getStrings(this.lang).imageSkin;
    const emoji = this.emojiInput.value.trim();
    let sticker: HTMLCanvasElement | null = null;
    let error = '';
    this.sticker = null;
    this.syncButtons();
    if (this.file && this.file.size > MAX_IMAGE_BYTES) {
      error = s.tooLarge;
    } else if (this.file || emoji) {
      try {
        sticker = await makeSticker({ file: this.file ?? undefined, emoji, removeBackground: this.cutInput.checked });
        if (!sticker) error = s.emptyImage;
      } catch {
        error = s.unreadable;
      }
    }
    if (seq !== this.previewSeq) return;
    this.sticker = sticker;
    this.errorEl.textContent = error;
    this.previewEl.replaceChildren(sticker ?? s.previewEmpty);
    this.syncButtons();
  }

  private syncButtons(): void {
    const ready = Boolean(this.sticker && this.nameInput.value.trim()) && !this.busy;
    this.useBtn.disabled = !ready;
    this.saveBtn.disabled = !ready;
  }

  private async build(use: (petpack: File) => void | Promise<void>): Promise<void> {
    if (!this.sticker || this.busy) return;
    this.busy = true;
    this.syncButtons();
    this.errorEl.textContent = '';
    try {
      await use(await buildImagePetpack(this.nameInput.value.trim(), this.sticker));
    } catch (err) {
      this.errorEl.textContent = getStrings(this.lang).imageSkin.failed(err instanceof Error ? err.message : String(err));
    } finally {
      this.busy = false;
      this.syncButtons();
    }
  }
}
