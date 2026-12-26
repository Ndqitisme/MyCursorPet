import type { CursorMode, LanguageCode } from '@mycursorpet/web';
import { getStrings } from '../i18n/strings';
import { makeIcon } from '../ui/icons';

type EmbedPlatform = 'script' | 'npm' | 'react' | 'extension';

export interface EmbedContext {
  skinId: string;
  mode: CursorMode;
  lang: LanguageCode;
  scale: number;
  isCustomSkin?: boolean;
}

export class EmbedModal {
  readonly el: HTMLDivElement;
  private cardEl!: HTMLDivElement;
  private titleEl!: HTMLHeadingElement;
  private subtitleEl!: HTMLParagraphElement;
  private closeBtn!: HTMLButtonElement;
  private customWarnEl!: HTMLDivElement;
  private customWarnTitleEl!: HTMLDivElement;
  private customWarnBodyEl!: HTMLDivElement;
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

    this.customWarnEl = document.createElement('div');
    this.customWarnEl.className = 'embed-custom-warn';
    this.customWarnEl.hidden = true;
    const warnIcon = makeIcon('alertTriangle', 16);
    warnIcon.style.flexShrink = '0';
    warnIcon.style.marginTop = '2px';
    const warnTextWrap = document.createElement('div');
    this.customWarnTitleEl = document.createElement('div');
    this.customWarnTitleEl.className = 'embed-custom-warn-title';
    this.customWarnBodyEl = document.createElement('div');
    this.customWarnBodyEl.className = 'embed-custom-warn-body';
    warnTextWrap.append(this.customWarnTitleEl, this.customWarnBodyEl);
    this.customWarnEl.append(warnIcon, warnTextWrap);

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

    body.append(this.customWarnEl, this.tabsEl, codeWrap, note);
    this.cardEl.append(header, body);
    this.el.append(this.cardEl);
  }

  private isCustomSkin(): boolean {
    if (this.context.isCustomSkin !== undefined) return this.context.isCustomSkin;
    return this.context.skinId.startsWith('image-') || this.context.skinId.startsWith('custom-');
  }

  private getSnippet(platform: EmbedPlatform): { file: string; code: string } {
    const { skinId, mode, lang, scale } = this.context;
    const isVi = lang === 'vi';
    const isCustom = this.isCustomSkin();
    switch (platform) {
      case 'script':
        if (isCustom) {
          return {
            file: 'index.html',
            code: isVi
              ? `<!-- Tải "${skinId}.petpack" từ Studio và đặt vào máy chủ của bạn -->\n<script src="/sdk/mycursorpet.iife.js" data-auto="false"></script>\n<script>\n  fetch('/petpacks/${skinId}.petpack')\n    .then((r) => r.blob())\n    .then((blob) => {\n      const pet = MyCursorPet.init({\n        mode: '${mode}',\n        scale: ${scale},\n        language: '${lang}',\n      });\n      return pet.setSkin(blob);\n    });\n</script>`
              : `<!-- Download "${skinId}.petpack" from Studio and host it on your server -->\n<script src="/sdk/mycursorpet.iife.js" data-auto="false"></script>\n<script>\n  fetch('/petpacks/${skinId}.petpack')\n    .then((r) => r.blob())\n    .then((blob) => {\n      const pet = MyCursorPet.init({\n        mode: '${mode}',\n        scale: ${scale},\n        language: '${lang}',\n      });\n      return pet.setSkin(blob);\n    });\n</script>`,
          };
        }
        return {
          file: 'index.html',
          code: `<script\n  src="/sdk/mycursorpet.iife.js"\n  data-skin="${skinId}"\n  data-skin-base="/skins"\n  data-mode="${mode}"\n  data-size="${scale}"\n  data-sound="true"\n  data-lang="${lang}"\n></script>`,
        };
      case 'npm':
        if (isCustom) {
          return {
            file: 'main.ts',
            code: isVi
              ? `import { createCursorPet } from '@mycursorpet/web';\n\n// Đặt tệp "${skinId}.petpack" đã tải về vào thư mục public/petpacks/\nconst pet = createCursorPet({\n  mode: '${mode}',\n  scale: ${scale},\n  language: '${lang}',\n  volume: 0.75,\n});\n\nconst packBlob = await fetch('/petpacks/${skinId}.petpack').then((r) => r.blob());\nawait pet.setSkin(packBlob);`
              : `import { createCursorPet } from '@mycursorpet/web';\n\n// Place your downloaded "${skinId}.petpack" inside public/petpacks/\nconst pet = createCursorPet({\n  mode: '${mode}',\n  scale: ${scale},\n  language: '${lang}',\n  volume: 0.75,\n});\n\nconst packBlob = await fetch('/petpacks/${skinId}.petpack').then((r) => r.blob());\nawait pet.setSkin(packBlob);`,
          };
        }
        return {
          file: 'main.ts',
          code: `import { createCursorPet } from '@mycursorpet/web';\n\nconst pet = createCursorPet({\n  skin: '${skinId}',\n  skinBaseUrl: '/skins',\n  mode: '${mode}',\n  scale: ${scale},\n  language: '${lang}',\n  volume: 0.75,\n});\n\n${
            isVi
              ? '// Đổi skin bất kỳ lúc nào (hoặc truyền File .petpack):\n// await pet.setSkin(\'/skins/mochi-cat\');'
              : '// Switch skins at runtime (or pass a .petpack File):\n// await pet.setSkin(\'/skins/mochi-cat\');'
          }`,
        };
      case 'react':
        if (isCustom) {
          return {
            file: 'App.tsx',
            code: isVi
              ? `import { useEffect, useState } from 'react';\nimport { CursorPet } from '@mycursorpet/web/react';\n\nexport function App() {\n  const [pack, setPack] = useState<Blob | null>(null);\n  useEffect(() => {\n    fetch('/petpacks/${skinId}.petpack').then((r) => r.blob()).then(setPack);\n  }, []);\n\n  return pack ? (\n    <CursorPet skin={pack} mode="${mode}" scale={${scale}} language="${lang}" />\n  ) : null;\n}`
              : `import { useEffect, useState } from 'react';\nimport { CursorPet } from '@mycursorpet/web/react';\n\nexport function App() {\n  const [pack, setPack] = useState<Blob | null>(null);\n  useEffect(() => {\n    fetch('/petpacks/${skinId}.petpack').then((r) => r.blob()).then(setPack);\n  }, []);\n\n  return pack ? (\n    <CursorPet skin={pack} mode="${mode}" scale={${scale}} language="${lang}" />\n  ) : null;\n}`,
          };
        }
        return {
          file: 'App.tsx',
          code: `import { CursorPet } from '@mycursorpet/web/react';\n\nexport function App() {\n  return (\n    <CursorPet\n      skin="${skinId}"\n      skinBaseUrl="/skins"\n      mode="${mode}"\n      scale={${scale}}\n      language="${lang}"\n    />\n  );\n}`,
        };
      case 'extension':
        return {
          file: 'apps/extension/ (Manifest V3)',
          code: isVi
            ? `# 1. Mở chrome://extensions hoặc edge://extensions\n# 2. Bật "Developer mode" (Chế độ nhà phát triển)\n# 3. Chọn "Load unpacked" -> trỏ vào thư mục:\n<MyCursorPet>/apps/extension\n\n# 4. Nhấp biểu tượng MyCursorPet trên thanh tiện ích:\n${
                isCustom
                  ? `#    Bấm "Nạp .petpack" để chọn tệp "${skinId}.petpack" bạn đã tải về, chế độ "${mode}".`
                  : `#    Chọn skin "${skinId}", chế độ "${mode}", hoặc nạp tệp .petpack trực tiếp.`
              }`
            : `# 1. Open chrome://extensions or edge://extensions\n# 2. Enable "Developer mode"\n# 3. Click "Load unpacked" -> select the folder:\n<MyCursorPet>/apps/extension\n\n# 4. Click the MyCursorPet toolbar icon:\n${
                isCustom
                  ? `#    Click "Import .petpack" and pick your downloaded "${skinId}.petpack" file (mode: "${mode}").`
                  : `#    Choose "${skinId}", mode "${mode}", or import any .petpack file.`
              }`,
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

    const isCustom = this.isCustomSkin();
    this.customWarnEl.hidden = !isCustom;
    if (isCustom) {
      this.customWarnTitleEl.textContent = s.embed.customSkinWarningTitle;
      this.customWarnBodyEl.textContent = s.embed.customSkinWarningBody(this.context.skinId);
    }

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
