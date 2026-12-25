import type { CursorMode, LanguageCode } from '@mycursorpet/web';
import { getStrings } from '../i18n/strings';
import { makeIcon } from '../ui/icons';

type EmbedPlatform = 'script' | 'npm' | 'react' | 'extension';

export interface EmbedContext {
  skinId: string;
  mode: CursorMode;
  lang: LanguageCode;
  scale: number;
}

export class EmbedModal {
  readonly el: HTMLDivElement;
  private cardEl!: HTMLDivElement;
  private titleEl!: HTMLHeadingElement;
  private subtitleEl!: HTMLParagraphElement;
  private closeBtn!: HTMLButtonElement;
  private tabsEl!: HTMLDivElement;
  private filenameEl!: HTMLSpanElement;
  private copyBtn!: HTMLButtonElement;
  private codeEl!: HTMLPreElement;
  private noteTextEl!: HTMLSpanElement;

  private activePlatform: EmbedPlatform = 'script';
  private context: EmbedContext = {
    skinId: 'snowball',
    mode: 'companion',
    lang: 'vi',
    scale: 64,
  };
  private isOpen = false;
  private returnFocusEl: HTMLElement | null = null;
  private copyTimer: number | null = null;

  constructor(private onCopied: () => void) {
    this.el = document.createElement('div');
    this.el.className = 'modal-backdrop';
    this.el.setAttribute('role', 'dialog');
    this.el.setAttribute('aria-modal', 'true');
    this.el.setAttribute('aria-hidden', 'true');
    this.el.hidden = true;
    (this.el as HTMLElement & { inert: boolean }).inert = true;
    this.buildDom();
  }

  private buildDom(): void {
    this.el.addEventListener('click', (ev) => {
      if (ev.target === this.el) this.close();
    });

    // Strict keyboard focus trap while modal is open (V2U1)
    this.el.addEventListener('keydown', (ev) => {
      if (!this.isOpen || ev.key !== 'Tab') return;
      const focusables = this.getFocusableElements();
      if (focusables.length === 0) return;
      const first = focusables[0]!;
      const last = focusables[focusables.length - 1]!;
      const active = document.activeElement as HTMLElement | null;

      if (ev.shiftKey) {
        if (!active || active === first || !this.cardEl.contains(active)) {
          ev.preventDefault();
          last.focus();
        }
      } else {
        if (!active || active === last || !this.cardEl.contains(active)) {
          ev.preventDefault();
          first.focus();
        }
      }
    });

    this.cardEl = document.createElement('div');
    this.cardEl.className = 'modal-card';

    const header = document.createElement('div');
    header.className = 'modal-header';

    const titleWrap = document.createElement('div');
    this.titleEl = document.createElement('h2');
    this.titleEl.className = 'modal-title';
    this.titleEl.id = 'embed-modal-title';
    this.subtitleEl = document.createElement('p');
    this.subtitleEl.className = 'modal-subtitle';
    titleWrap.append(this.titleEl, this.subtitleEl);

    this.el.setAttribute('aria-labelledby', 'embed-modal-title');

    this.closeBtn = document.createElement('button');
    this.closeBtn.type = 'button';
    this.closeBtn.className = 'icon-btn pressable';
    this.closeBtn.append(makeIcon('close', 18));
    this.closeBtn.addEventListener('click', () => this.close());

    header.append(titleWrap, this.closeBtn);

    const body = document.createElement('div');
    body.className = 'modal-body';

    this.tabsEl = document.createElement('div');
    this.tabsEl.className = 'embed-tabs';
    this.tabsEl.setAttribute('role', 'tablist');

    const codeWrap = document.createElement('div');
    codeWrap.className = 'code-block-wrap';

    const codeBar = document.createElement('div');
    codeBar.className = 'code-block-bar';
    this.filenameEl = document.createElement('span');
    this.filenameEl.className = 'mono';
    this.copyBtn = document.createElement('button');
    this.copyBtn.type = 'button';
    this.copyBtn.className = 'code-copy-btn pressable';
    this.copyBtn.addEventListener('click', () => void this.copySnippet());
    codeBar.append(this.filenameEl, this.copyBtn);

    this.codeEl = document.createElement('pre');
    this.codeEl.className = 'code-pre';

    codeWrap.append(codeBar, this.codeEl);

    const note = document.createElement('div');
    note.className = 'embed-meta-note';
    const noteIcon = makeIcon('info', 16);
    noteIcon.style.flexShrink = '0';
    noteIcon.style.marginTop = '2px';
    this.noteTextEl = document.createElement('span');
    note.append(noteIcon, this.noteTextEl);

    body.append(this.tabsEl, codeWrap, note);
    this.cardEl.append(header, body);
    this.el.append(this.cardEl);
  }

  private getSnippet(platform: EmbedPlatform): { file: string; code: string } {
    const { skinId, mode, lang, scale } = this.context;
    const isVi = lang === 'vi';
    switch (platform) {
      case 'script':
        return {
          file: 'index.html',
          code: `<script\n  src="/sdk/mycursorpet.iife.js"\n  data-skin="${skinId}"\n  data-skin-base="/skins"\n  data-mode="${mode}"\n  data-size="${scale}"\n  data-sound="true"\n  data-lang="${lang}"\n></script>`,
        };
      case 'npm':
        return {
          file: 'main.ts',
          code: `import { createCursorPet } from '@mycursorpet/web';\n\nconst pet = createCursorPet({\n  skin: '${skinId}',\n  skinBaseUrl: '/skins',\n  mode: '${mode}',\n  scale: ${scale},\n  language: '${lang}',\n  volume: 0.75,\n});\n\n${
            isVi
              ? '// Đổi skin bất kỳ lúc nào (hoặc truyền File .petpack):\n// await pet.setSkin(\'/skins/mochi-cat\');'
              : '// Switch skins at runtime (or pass a .petpack File):\n// await pet.setSkin(\'/skins/mochi-cat\');'
          }`,
        };
      case 'react':
        return {
          file: 'App.tsx',
          code: `import { CursorPet } from '@mycursorpet/web/react';\n\nexport function App() {\n  return (\n    <CursorPet\n      skin="${skinId}"\n      skinBaseUrl="/skins"\n      mode="${mode}"\n      scale={${scale}}\n      language="${lang}"\n    />\n  );\n}`,
        };
      case 'extension':
        return {
          file: 'apps/extension/ (Manifest V3)',
          code: isVi
            ? `# 1. Mở chrome://extensions hoặc edge://extensions\n# 2. Bật "Developer mode" (Chế độ nhà phát triển)\n# 3. Chọn "Load unpacked" -> trỏ vào thư mục:\n<MyCursorPet>/apps/extension\n\n# 4. Nhấp biểu tượng MyCursorPet trên thanh tiện ích:\n#    Chọn skin "${skinId}", chế độ "${mode}", nạp tệp .petpack trực tiếp.`
            : `# 1. Open chrome://extensions or edge://extensions\n# 2. Enable "Developer mode"\n# 3. Click "Load unpacked" -> select the folder:\n<MyCursorPet>/apps/extension\n\n# 4. Click the MyCursorPet toolbar icon:\n#    Choose "${skinId}", mode "${mode}", or import any .petpack file.`,
        };
    }
  }

  private async copySnippet(): Promise<void> {
    const { code } = this.getSnippet(this.activePlatform);
    try {
      await navigator.clipboard.writeText(code);
    } catch {
      const ta = document.createElement('textarea');
      ta.value = code;
      ta.style.position = 'fixed';
      ta.style.opacity = '0';
      document.body.append(ta);
      ta.select();
      document.execCommand('copy');
      ta.remove();
    }
    this.setCopiedVisual(true);
    this.onCopied();
    if (this.copyTimer !== null) window.clearTimeout(this.copyTimer);
    this.copyTimer = window.setTimeout(() => this.setCopiedVisual(false), 1800);
  }

  private setCopiedVisual(copied: boolean): void {
    const s = getStrings(this.context.lang);
    this.copyBtn.classList.toggle('is-copied', copied);
    const label = document.createElement('span');
    label.textContent = copied ? s.embed.copied : s.embed.copy;
    this.copyBtn.replaceChildren(makeIcon(copied ? 'check' : 'copy', 14), label);
  }

  open(ctx: EmbedContext, triggerEl?: HTMLElement | null): void {
    this.context = { ...ctx };
    this.returnFocusEl = triggerEl ?? (document.activeElement as HTMLElement | null);
    this.isOpen = true;
    this.el.hidden = false;
    (this.el as HTMLElement & { inert: boolean }).inert = false;
    this.el.classList.add('is-open');
    this.el.setAttribute('aria-hidden', 'false');
    this.render();
    this.closeBtn.focus();
  }

  close(): void {
    if (!this.isOpen) return;
    this.isOpen = false;
    this.el.classList.remove('is-open');
    this.el.setAttribute('aria-hidden', 'true');
    this.el.hidden = true;
    (this.el as HTMLElement & { inert: boolean }).inert = true;
    this.returnFocusEl?.focus();
    this.returnFocusEl = null;
  }

  get opened(): boolean {
    return this.isOpen;
  }

  updateContext(ctx: EmbedContext): void {
    this.context = { ...ctx };
    this.render();
  }

  private getFocusableElements(): HTMLElement[] {
    const selector =
      'button:not([disabled]), [href], input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';
    return Array.from(this.cardEl.querySelectorAll<HTMLElement>(selector)).filter((el) => {
      if (el.hidden || el.getAttribute('aria-hidden') === 'true') return false;
      const r = el.getBoundingClientRect();
      return r.width > 0 && r.height > 0;
    });
  }

  private render(): void {
    const s = getStrings(this.context.lang);
    const activeEl = document.activeElement as HTMLElement | null;
    const focusedPlatform = activeEl?.closest<HTMLElement>('[data-embed-platform]')?.dataset.embedPlatform ?? null;

    this.titleEl.textContent = s.embed.title;
    this.subtitleEl.textContent = s.embed.subtitle;
    this.closeBtn.setAttribute('aria-label', s.embed.close);

    const platforms: { id: EmbedPlatform; label: string; note: string }[] = [
      { id: 'script', label: s.embed.tabScript, note: s.embed.noteScript },
      { id: 'npm', label: s.embed.tabNpm, note: s.embed.noteNpm },
      { id: 'react', label: s.embed.tabReact, note: s.embed.noteReact },
      { id: 'extension', label: s.embed.tabExtension, note: s.embed.noteExtension },
    ];

    this.tabsEl.replaceChildren();
    let restoreBtn: HTMLButtonElement | null = null;
    for (const p of platforms) {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = `embed-tab-btn pressable${p.id === this.activePlatform ? ' is-active' : ''}`;
      btn.dataset.embedPlatform = p.id;
      btn.setAttribute('role', 'tab');
      btn.setAttribute('aria-selected', String(p.id === this.activePlatform));
      btn.textContent = p.label;
      btn.addEventListener('click', () => {
        this.activePlatform = p.id;
        this.render();
        // Keep keyboard focus on the newly activated tab button (V2U2)
        this.tabsEl
          .querySelector<HTMLButtonElement>(`[data-embed-platform="${p.id}"]`)
          ?.focus();
      });
      if (focusedPlatform === p.id) restoreBtn = btn;
      this.tabsEl.append(btn);
    }

    if (this.isOpen && restoreBtn) {
      restoreBtn.focus();
    }

    const activeMeta = platforms.find((p) => p.id === this.activePlatform)!;
    const { file, code } = this.getSnippet(this.activePlatform);
    this.filenameEl.textContent = file;
    this.codeEl.textContent = code;
    this.noteTextEl.textContent = activeMeta.note;
    this.setCopiedVisual(false);
  }
}
