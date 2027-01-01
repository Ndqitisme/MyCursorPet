// <script src="/pet/pet.js" data-pet="solalion" data-scale="1" async></script>
// The README lists every data attribute and what window.MyCursorPet can do.
(() => {
  const version = '1.3.6';
  const script = document.currentScript;
  // What the files next to this one are asked for with, so that a browser never mixes them with older ones it has kept.
  // Raise the number whenever one of them changes; index.html does the same for its own.
  const build = new URL(script.src).searchParams.get('v') ?? version + '.1';
  if (window.MyCursorPet) { console.error('MyCursorPet: thẻ nhúng xuất hiện hai lần trên trang, chỉ thẻ đầu tiên có hiệu lực.'); return; }

  // Same defaults as the Windows app, except that sound and the pointer of the page are left alone until asked for.
  const options = {
    pet: 'solalion', scale: 1, squad: 1, volume: 0, cursor: 0, power: 0, toy: 1, reactions: 511,
    avoidText: true, findSpace: true, keyboard: true, music: true, sleep: true, clearance: false, glasses: false, bones: false, opacity: 100,
    theme: 0, shading: 0, outline: 0, variant: 0, fur: null, mark: null, eye: null,
    language: 0, cursorPack: true, marker: null, markerSize: 1, context: true, eyeRest: false, hydration: false, cursorOnly: false, hotkeys: false,
  };
  const names = {
    cursor: { none: 0, laser: 1, fish: 2, yarn: 3, feather: 4, mouse: 5, dot: 6, custom: 7, signature: 8, sword: 9, book: 10, peach: 11, carrot: 12, paw: 13 },
    power: { auto: 0, none: 1, lightning: 2, fire: 3, ice: 4, quake: 5, shadow: 6, stars: 7, water: 8, nature: 9, wind: 10, solar: 11, sonic: 12, crystal: 13 },
    toy: { none: 0, any: 1, yarn: 2, mouse: 3, feather: 4, fish: 5 },
    shading: { soft: 0, flat: 1, velvet: 2 },
    outline: { auto: 0, white: 1, thin: 2, none: 3 },
    // The languages of the Windows app, by its numbers: what the pet says in its bubbles.
    language: Object.fromEntries('vi en zh-CN zh-TW ja ko es fr de pt-BR ru id th it tr pl nl uk ms hi'.split(' ').map((code, i) => [code, i])),
  };
  {
    const page = document.documentElement.lang.toLowerCase(), codes = Object.keys(names.language);
    const code = /^zh-(hant|tw|hk|mo)/.test(page) ? 'zh-TW' : codes.find(c => c.toLowerCase() === page) ?? codes.find(c => page && c.split('-')[0] === page.split('-')[0]);
    options.language = names.language[code ?? 'vi'];
  }
  const ranges = { scale: [.4, 2], squad: [1, 3], volume: [0, 100], reactions: [0, 511], variant: [0, 2], theme: [0, 2], opacity: [10, 100], markerSize: [0, 2] };

  // Turns what a page wrote into what the core takes, or throws with the values that would do.
  function read(name, value) {
    const given = `"${value}" không hợp lệ cho ${name}. `;
    if (!(name in options)) throw new Error(`không có tùy chọn ${name}. Các tùy chọn: ${Object.keys(options).join(', ')}.`);
    if (names[name]) {
      const known = names[name], id = known[value] ?? (Object.values(known).includes(value) ? value : undefined);
      if (id === undefined) throw new Error(given + `Dùng: ${Object.keys(known).join(', ')}.`);
      return id;
    }
    if (ranges[name]) {
      const [least, most] = ranges[name], n = Number(value);
      if (!(value !== '' && n >= least && n <= most)) throw new Error(given + `Nhập số từ ${least} đến ${most}.`);
      return n;
    }
    if (typeof options[name] === 'boolean') {
      if (value === true || value === 'on') return true;
      if (value === false || value === 'off') return false;
      throw new Error(given + 'Dùng: on, off.');
    }
    if (name === 'pet') return String(value);
    if (value === null || value === 'auto') return null; // the colours
    const colour = /^#?([0-9a-f]{6})$/i.exec(value);
    if (!colour) throw new Error(given + 'Nhập màu dạng #RRGGBB hoặc auto.');
    return parseInt(colour[1], 16);
  }

  const { motion, pack, ...given } = script.dataset;
  if (motion !== 'always' && matchMedia('(prefers-reduced-motion: reduce)').matches) {
    console.info('MyCursorPet: thiết bị tắt hiệu ứng chuyển động, thú cưng không hiển thị. Thêm data-motion="always" để luôn hiển thị.');
    return;
  }
  try { for (const name in given) options[name] = read(name, given[name]); } catch (e) { console.error('MyCursorPet: ' + e.message); return; }

  // One canvas for each layer, from the back to the front. Only the ball can be touched.
  const root = document.createElement('div');
  root.setAttribute('aria-hidden', 'true');
  root.style.cssText = 'all:initial;position:fixed;left:0;top:0;width:0;height:0;z-index:2147483647;pointer-events:none;transition:opacity .25s';
  const layers = {};
  for (const name of ['laser', 'squad2', 'squad1', 'power', 'pet', 'yarn']) {
    const canvas = document.createElement('canvas');
    canvas.style.cssText = 'position:fixed;left:0;top:0;margin:0;display:none;pointer-events:none';
    layers[name] = { canvas, view: canvas.getContext('bitmaprenderer') };
    root.append(canvas);
  }

  // Until the first pointer event the pet waits in the bottom right corner.
  const pointer = { x: document.documentElement.clientWidth - 96 * options.scale, y: innerHeight - 40 * options.scale, stale: true, kind: 0, touch: false, held: false };
  let edges = 0, buttons = 0, wheel = 0, scrolled = false, volumeKey = 0, keyHeld = null, typedAt = -Infinity;
  let rest = 0, busy = false, last = 0, started = false, state = '', frame = 0;
  const minGap = [12, 30, 60]; // ms between frames: moving, calm, asleep
  // Beyond two device pixels to one of the page the eye gains nothing and every frame costs twice as much.
  const density = () => Math.min(2, devicePixelRatio);

  const listen = (type, f) => addEventListener(type, e => { f(e); rest = 0; }, { passive: true, capture: true });
  // A finger is followed through its touch events, which go on while the browser scrolls the page under it.
  const fingers = 'ontouchstart' in window;
  const mouse = f => e => { if (fingers && e.pointerType === 'touch') return; pointer.touch = false; f(e); };
  const move = e => { typedAt = -Infinity; pointer.x = e.clientX; pointer.y = e.clientY; pointer.stale = true; };
  listen('pointermove', mouse(move));
  listen('pointerdown', mouse(e => {
    move(e);
    edges |= [1, 4, 2][e.button] ?? 0;
    buttons = e.buttons;
    wake();
  }));
  listen('pointerup', mouse(e => { buttons = e.buttons; }));
  // For a finger this means that the browser has taken it to scroll or to select text.
  listen('pointercancel', () => { buttons = 0; panning = true; rub(false); });

  // One finger is the pointer with its left button down. Two or three put down and lifted together are the right button
  // and the middle one, and two that move are the wheel. Nothing is held back from the page.
  // A finger cannot move without pressing, so where it goes says which one is meant: rubbing the pet and shaking are
  // moves without a button, and a drag that gets the yarn starts once the browser has had its chance to scroll instead.
  let count = 0, most = 0, panning = false, moved = false, dragging = false, shaken = false, onBall = false, reach = 0;
  let from = null, grip = null, downAt = 0, turns = null;
  const slop = 10; // a finger never keeps quite still
  function shaking(at) {
    const now = performance.now();
    for (const axis of ['x', 'y']) {
      const t = turns[axis] ??= { way: 0, end: at[axis], count: 0, when: 0 }, d = at[axis] - t.end;
      if (d * t.way >= 0) { t.way ||= Math.sign(d); t.end = at[axis]; }
      else if (Math.abs(d) > 30) { t.count = now - t.when < 350 ? t.count + 1 : 1; t.when = now; t.way = -t.way; t.end = at[axis]; }
      if (t.count >= 2) return true;
    }
    return false;
  }
  // While it is being rubbed the pet stays under the finger instead of stepping off the text there, and while the finger
  // is shaken it does not take that for a chase and drift off (64 is ReactionFlags.PounceDrift).
  let rubbing = false;
  function rub(on) {
    if (on === rubbing) return;
    rubbing = on;
    worker.postMessage({ type: 'options', options: on ? { ...options, avoidText: false, findSpace: false, reactions: options.reactions & ~64 } : options });
  }
  const middle = touches => [...touches].reduce((sum, t) => ({ x: sum.x + t.clientX / touches.length, y: sum.y + t.clientY / touches.length }), { x: 0, y: 0 });
  const touched = f => e => { f(e.touches, e.changedTouches); count = e.touches.length; };
  listen('touchstart', touched((touches, fresh) => {
    grip = middle(touches);
    if (touches.length > fresh.length) { most = Math.max(most, touches.length); if (moved) buttons = 0; from = grip; return; }
    most = touches.length; // fingers put down together can arrive as one
    panning = moved = dragging = shaken = false;
    turns = {};
    reach = onPet(grip) ? 60 : 26;
    from = grip;
    downAt = performance.now();
    pointer.touch = true;
    move(touches[0]);
    edges |= 1;
    buttons = 1;
  }));
  listen('touchmove', touched(touches => {
    const now = middle(touches);
    if (!moved && Math.hypot(now.x - from.x, now.y - from.y) < slop) return;
    moved = true;
    if (panning || most > 1) { buttons = 0; wheel += (now.y - grip.y) * 1.2; }
    else {
      shaken ||= shaking(now);
      dragging ||= onBall || Math.hypot(now.x - from.x, now.y - from.y) > reach;
      buttons = +(dragging && (onBall || !shaken));
    }
    rub(most === 1 && !panning && !onBall && (shaken || reach > 26 && !dragging));
    if (most === 1) move(touches[0]);
    grip = now;
  }));
  listen('touchend', touched(touches => {
    if (touches.length) { grip = middle(touches); return; }
    if (most > 1 && !moved && !panning && performance.now() - downAt < 500) edges |= most === 2 ? 2 : 4;
    pointer.stale = true;
    pointer.held = !moved && performance.now() - downAt >= 450;
    buttons = 0;
    onBall = false;
    rub(false);
    wake(); // lifting a finger counts as touching the page, putting it down does not
  }));
  listen('touchcancel', touched(() => { buttons = 0; onBall = false; rub(false); }));
  // Turning the phone, or a smaller window, must not leave the pet outside.
  addEventListener('resize', () => {
    pointer.x = Math.min(pointer.x, innerWidth - 1); pointer.y = Math.min(pointer.y, innerHeight - 1);
    pointer.stale = true; described = 0; rest = 0;
  });
  // The keyboard of a phone covers the page without making it smaller.
  const floor = () => { const seen = window.visualViewport; return seen && seen.scale < 1.05 ? Math.min(innerHeight, seen.offsetTop + seen.height) : innerHeight; };
  listen('dragend', () => { buttons = 0; });
  addEventListener('blur', () => { buttons = 0; keyHeld = null; });
  // One wheel notch is 100 px or 3 lines here and 120 in the core, with the opposite sign.
  listen('wheel', e => { wheel -= e.deltaY * (e.deltaMode ? 40 : 1.2); });
  listen('scroll', () => { scrolled = true; pointer.stale = true; described = 0; });

  // The kind of pointer the browser is showing: 0 arrow, 1 text, 2 resize or cross, 3 hidden, 4 busy.
  let under = null, asks = 'auto', askedAt = 0; // the element under the pointer, and the cursor the page wants there
  const codeBox = 'pre,code,kbd,samp,.CodeMirror,.cm-editor,.monaco-editor,.ace_editor';
  function pointerKind() {
    if (!pointer.stale) return pointer.kind;
    pointer.stale = false;
    const at = document.elementFromPoint(pointer.x, pointer.y), now = performance.now();
    if (at !== under || now - askedAt > 400) {
      undress();
      under = at;
      askedAt = now;
      asks = at ? getComputedStyle(at).cursor : 'default';
    }
    pointer.code = !!at?.closest(codeBox);
    let shape = asks;
    if (shape === 'auto') shape = overText(at) ? 'text' : 'default';
    pointer.shape = shape;
    // Under a finger that is down there is no text to select, and one that has kept still asks for the yarn.
    const plain = pointer.touch && (buttons || pointer.held) && !at?.matches(editable);
    pointer.kind = plain ? 0 : shape === 'text' || shape === 'vertical-text' ? 1
      : /resize|crosshair|^cell$/.test(shape) ? 2 : shape === 'none' ? 3 : shape === 'wait' || shape === 'progress' ? 4 : 0;
    showCursor();
    return pointer.kind;
  }

  const editable = 'input:not([type=button],[type=submit],[type=reset],[type=checkbox],[type=radio],[type=range],[type=color],[type=file],[type=image]),textarea';
  function overText(at) {
    if (at.matches(editable)) return true;
    if (getComputedStyle(at).userSelect === 'none') return false;
    const found = document.caretPositionFromPoint?.(pointer.x, pointer.y) ?? document.caretRangeFromPoint?.(pointer.x, pointer.y);
    const node = found?.offsetNode ?? found?.startContainer;
    if (node?.nodeType !== Node.TEXT_NODE || !at.contains(node)) return at.isContentEditable;
    return lines(node).some(r => pointer.x >= r.left && pointer.x <= r.right && pointer.y >= r.top && pointer.y <= r.bottom);
  }

  const range = document.createRange();
  const lines = node => { range.selectNodeContents(node); return [...range.getClientRects()]; };

  // What there is to read in the viewport. A page cannot see its own pixels, so the text and the pictures are asked
  // where they are. Only the places go to the pet, never the words, and nothing leaves the browser.
  const pictures = 'img,video,canvas,svg,iframe,object,embed,input[type=checkbox],input[type=radio],input[type=range],input[type=color],progress,meter';
  function describe() {
    const boxes = [], width = innerWidth, height = innerHeight;
    const add = (r, clip, kind) => {
      const left = Math.max(r.left, clip.left), top = Math.max(r.top, clip.top), right = Math.min(r.right, clip.right), bottom = Math.min(r.bottom, clip.bottom);
      if (right > left && bottom > top) boxes.push(left, top, right - left, bottom - top, kind);
    };
    const visit = (parent, clip) => {
      for (const node of parent.childNodes) {
        if (node.nodeType === Node.TEXT_NODE) {
          if (node.data.trim()) for (const r of lines(node)) add(r, clip, 0);
          continue;
        }
        if (node.nodeType !== Node.ELEMENT_NODE || node === root || node.localName === 'script' || node.localName === 'style' || 'petIgnore' in node.dataset) continue;
        if (node.checkVisibility && !node.checkVisibility({ opacityProperty: true, visibilityProperty: true })) continue;
        const r = node.getBoundingClientRect(), style = getComputedStyle(node);
        const outside = r.bottom < 0 || r.top > height || r.right < 0 || r.left > width;
        if (outside && r.width && r.height && style.overflow !== 'visible') continue;
        if (node.matches(pictures)) { add(r, clip, 1); continue; }
        if (node.matches('input,textarea')) { for (const line of fieldLines(node, r, style).text) add(line, clip, 0); continue; }
        if (node.localName === 'select') { add(r, clip, 0); continue; }
        const inner = style.overflow === 'visible' ? clip
          : { left: Math.max(clip.left, r.left), top: Math.max(clip.top, r.top), right: Math.min(clip.right, r.right), bottom: Math.min(clip.bottom, r.bottom) };
        if (node.shadowRoot) visit(node.shadowRoot, inner);
        visit(node, inner);
      }
    };
    if (document.body) visit(document.body, { left: 0, top: 0, right: width, bottom: height });
    return boxes;
  }

  // A field does not say where its text is, so the same text is laid out in a hidden box of the same shape.
  let mirror;
  function fieldLines(field, r, style) {
    const password = field.type === 'password', value = field.value || field.placeholder || '';
    if (!mirror) {
      mirror = document.createElement('div');
      root.append(mirror);
    }
    mirror.style.cssText = `position:fixed;visibility:hidden;box-sizing:border-box;margin:0;border-style:solid;border-color:transparent;left:${r.left}px;top:${r.top}px;width:${r.width}px;height:${r.height}px;overflow:hidden`;
    for (const name of ['font', 'letterSpacing', 'wordSpacing', 'textAlign', 'textIndent', 'textTransform', 'lineHeight', 'padding', 'borderWidth', 'tabSize', 'direction']) mirror.style[name] = style[name];
    const area = field.localName === 'textarea';
    mirror.style.whiteSpace = area ? 'pre-wrap' : 'pre';
    mirror.style.overflowWrap = 'break-word';
    // A single line stands in the middle of its field.
    if (!area) mirror.style.lineHeight = r.height - parseFloat(style.borderTopWidth) - parseFloat(style.borderBottomWidth) - parseFloat(style.paddingTop) - parseFloat(style.paddingBottom) + 'px';
    const text = document.createTextNode(password ? '•'.repeat(value.length) : value);
    mirror.replaceChildren(text, document.createElement('br'));
    const shift = q => new DOMRect(q.left - field.scrollLeft, q.top - field.scrollTop, q.width, q.height);
    let caret = null;
    if (document.activeElement === field) {
      let at = null;
      try { at = field.selectionEnd; } catch { /* some kinds of field have no selection */ }
      if (at === null || !field.value) at = field.value.length;
      range.setStart(text, Math.min(at, text.length)); range.collapse(true);
      caret = range.getClientRects()[0] ?? new DOMRect(r.left + parseFloat(style.paddingLeft), r.top, 0, 0);
      caret = shift(caret);
      if (!area || !caret.height) { const size = parseFloat(style.fontSize) * 1.2; caret = new DOMRect(caret.left, area ? caret.top : r.top + (r.height - size) / 2, 1, size); }
    }
    const size = parseFloat(style.fontSize) * 1.2;
    return { caret, text: value ? lines(text).map(shift).map(q => area ? q : new DOMRect(q.left, q.top + (q.height - size) / 2, q.width, size)) : [] };
  }

  function textCursor() {
    const at = document.activeElement;
    if (!at || !document.hasFocus()) return [0, 0, 0, 0];
    let r;
    if (at.matches(editable)) r = fieldLines(at, at.getBoundingClientRect(), getComputedStyle(at)).caret;
    else if (at.isContentEditable && getSelection().rangeCount) {
      const caret = getSelection().getRangeAt(0).cloneRange();
      caret.collapse(false);
      r = caret.getClientRects()[0];
      if (!r) { const line = at.getBoundingClientRect(); r = new DOMRect(line.left, line.top, 1, parseFloat(getComputedStyle(at).fontSize) * 1.2); }
    }
    return r ? [r.left, r.top, Math.max(1, r.width), r.height] : [0, 0, 0, 0];
  }

  // A long page takes longer to go through, so it is asked less often: never more than a fortieth of the time.
  let boxes = [], described = 0;
  function look() {
    const now = performance.now();
    if (now > described) {
      boxes = describe();
      described = performance.now() + (performance.now() - now) * 40;
    }
    worker.postMessage({ type: 'page', boxes: textCursor().concat(boxes) });
  }

  // The pet's keyboard: the scan code of each key. In a box for a password, a card or a one-time code the key is
  // passed on without saying which one it was, as on Windows. Keys are never stored and never leave the browser.
  const scans = { Escape: 1, Minus: 12, Equal: 13, Backspace: 14, Tab: 15, BracketLeft: 26, BracketRight: 27, Enter: 28, NumpadEnter: 28, Semicolon: 39, Quote: 40, Backquote: 41, Backslash: 43, Comma: 51, Period: 52, Slash: 53, Space: 57, CapsLock: 58 };
  [['1234567890', 2, 'Digit'], ['QWERTYUIOP', 16, 'Key'], ['ASDFGHJKL', 30, 'Key'], ['ZXCVBNM', 44, 'Key']].forEach(([row, first, prefix]) => [...row].forEach((c, i) => { scans[prefix + c] = first + i; }));
  [82, 79, 80, 81, 75, 76, 77, 71, 72, 73].forEach((scan, i) => { scans['Numpad' + i] = scan; });
  const caps = { ' ': 'Space', Backspace: 'Bksp', Delete: 'Del', Escape: 'Esc', CapsLock: 'Caps', ArrowLeft: '←', ArrowUp: '↑', ArrowRight: '→', ArrowDown: '↓', PageUp: 'PgUp', PageDown: 'PgDn', Enter: 'Enter', Tab: 'Tab', Home: 'Home', End: 'End' };
  const secret = at => at?.matches?.('input[type=password],[autocomplete^=cc-],[autocomplete*=password],[autocomplete=one-time-code]');
  let composing = null; // the key an input method has swallowed, until it says what became of it
  const type = (scan, text) => worker.postMessage({ type: 'key', scan, text });
  // The keyboard of a phone does not say which key it was, only what came of it.
  const signs = { ' ': 'Space', '-': 'Minus', '=': 'Equal', '[': 'BracketLeft', ']': 'BracketRight', ';': 'Semicolon', "'": 'Quote', '`': 'Backquote', '\\': 'Backslash', ',': 'Comma', '.': 'Period', '/': 'Slash' };
  const scanOf = text => {
    const plain = text.normalize('NFD')[0].toUpperCase().replace('Đ', 'D');
    return scans[signs[plain] ?? (/\d/.test(plain) ? 'Digit' : 'Key') + plain] ?? 0;
  };
  let named = -Infinity; // when a keydown last said which key it was
  listen('keydown', e => {
    if (e.key.startsWith('AudioVolume')) { volumeKey = { Up: 1, Down: -1, Mute: -2 }[e.key.slice(11)] ?? 0; return; }
    if (e.key !== 'Unidentified' && e.key !== 'Process') named = performance.now();
    if (e.repeat || e.altKey || e.metaKey || /^(Shift|Control|Alt|Meta|AltGraph|Unidentified|Media.*)$/.test(e.key)) return;
    typedAt = performance.now();
    if (!options.keyboard) return;
    const at = e.composedPath()[0];
    keyHeld = e.code;
    if (secret(at)) return type(0);
    if (e.isComposing || e.key === 'Process' || e.key === 'Dead') { composing = scans[e.code] ?? 0; return; }
    type(scans[e.code] ?? ([...e.key].length === 1 ? scanOf(e.key) : 0), e.ctrlKey ? null : [...e.key].length === 1 && e.key !== ' ' ? e.key : caps[e.key] ?? (/^F\d+$/.test(e.key) ? e.key : null));
  });
  listen('keyup', e => { if (e.code === keyHeld) keyHeld = null; });
  listen('input', e => {
    if (composing !== null) { type(composing, e.data ? [...e.data].at(-1) : null); composing = null; return; }
    if (performance.now() - named < 100 || !/^(insert(Text|CompositionText|LineBreak|Paragraph)|deleteContentBackward)$/.test(e.inputType)) return;
    typedAt = performance.now();
    if (!options.keyboard) return;
    if (secret(e.composedPath()[0])) return type(0);
    const text = e.data ? [...e.data].at(-1) : null;
    if (e.inputType.startsWith('delete')) type(scans.Backspace, caps.Backspace);
    else if (text) type(scanOf(text), caps[text] ?? text);
    else type(scans.Enter, caps.Enter);
  });

  // The volume of a film or a song on the page stands in for the volume of the computer.
  const loudness = new WeakMap();
  listen('volumechange', e => {
    const now = e.target.muted ? 0 : e.target.volume, before = loudness.get(e.target) ?? 1;
    loudness.set(e.target, now);
    if (now !== before) volumeKey = now === 0 ? -2 : now > before ? 1 : -1;
  });

  // Sounds. A browser lets a page be heard only after it has been touched.
  let audio, clips = {}, playing = {};
  const sustained = ['purr', 'sleep', 'roll'];
  function context() { audio ??= new AudioContext(); if (audio.state !== 'running') audio.resume().catch(() => {}); return audio; }
  function wake() { if (options.volume > 0) context(); }
  function load(name) {
    return clips[name] ??= name.startsWith('step-')
      ? ask('footstep', { name }).then(bytes => {
        const samples = new Int16Array(bytes), clip = audio.createBuffer(1, samples.length, 24000), out = clip.getChannelData(0);
        for (let i = 0; i < samples.length; i++) out[i] = samples[i] / 32768;
        return clip;
      })
      : fetch(new URL(`sounds/${name}.wav`, script.src)).then(r => { if (!r.ok) throw new Error(`không tải được sounds/${name}.wav`); return r.arrayBuffer(); }).then(b => audio.decodeAudioData(b));
  }
  function hear(cues) {
    if (options.cursorOnly) return;
    if (cues[0] === '-') for (const name in playing) { playing[name].stop(); delete playing[name]; }
    if (!options.volume || audio?.state !== 'running') return;
    for (const name of cues.split(' ')) {
      if (!name || name === '-') continue;
      const asked = frame;
      load(name).then(clip => {
        if (frame - asked > 30) return; // it arrived too late to belong to what the pet is doing
        const source = audio.createBufferSource(), gain = audio.createGain();
        source.buffer = clip;
        gain.gain.value = options.volume / 100 * (name.startsWith('step-') ? .26 : 1);
        source.connect(gain).connect(audio.destination);
        source.start();
        if (sustained.includes(name)) { playing[name]?.stop(); playing[name] = source; }
      }, e => { clips[name] = null; console.error('MyCursorPet: ' + e.message); });
    }
  }

  // The pet nods along with a song or a film of the page. It listens to a copy, so what is heard stays as it is.
  // Firefox and Safari give no such copy, and neither does a file of another site that does not allow it.
  const tunes = new Map(), wave = new Float32Array(1024);
  let beat = 0;
  listen('playing', e => {
    const player = e.target;
    if (!options.music || tunes.has(player) || !player.captureStream) return;
    try {
      const meter = context().createAnalyser();
      meter.fftSize = wave.length;
      audio.createMediaStreamSource(player.captureStream()).connect(meter);
      tunes.set(player, meter);
    } catch { /* no copy of this one */ }
  });
  function peak(dt) {
    let now = 0;
    if (options.music) for (const [player, meter] of tunes) {
      if (!player.isConnected && player.paused) { tunes.delete(player); continue; }
      if (player.paused || player.muted) continue;
      meter.getFloatTimeDomainData(wave);
      for (const v of wave) now = Math.max(now, Math.abs(v) * player.volume);
    }
    beat += (now - beat) * (1 - Math.exp(-12 * dt));
    return beat < .015 ? 0 : beat;
  }

  // The pointers that go with the pet: one for each thing the pointer of the page can say. The element under it wears
  // the right one for as long as the pointer is there.
  const roles = {
    default: 'default', pointer: 'pointer', text: 'text', progress: 'progress', wait: 'wait', move: 'move', 'all-scroll': 'move', crosshair: 'crosshair', help: 'help', 'not-allowed': 'not-allowed', 'no-drop': 'not-allowed',
    'ew-resize': 'ew-resize', 'e-resize': 'ew-resize', 'w-resize': 'ew-resize', 'col-resize': 'ew-resize', 'ns-resize': 'ns-resize', 'n-resize': 'ns-resize', 's-resize': 'ns-resize', 'row-resize': 'ns-resize',
    'nwse-resize': 'nwse-resize', 'nw-resize': 'nwse-resize', 'se-resize': 'nwse-resize', 'nesw-resize': 'nesw-resize', 'ne-resize': 'nesw-resize', 'sw-resize': 'nesw-resize',
  };
  const custom = {}; // pictures of the page or of a .petpack, by role
  let drawer = {}, dressed = null, before = null, worn = '';
  function undress() {
    if (!dressed) return;
    dressed.style.removeProperty('cursor');
    if (before[0]) dressed.style.setProperty('cursor', ...before);
    else if (!dressed.style.length && !before[2]) dressed.removeAttribute('style');
    dressed = null; worn = '';
  }
  // A finger has no pointer to dress, so the thing the pet runs after is laid where the page was last touched. The dot
  // of the laser is drawn by the core.
  const charm = document.createElement('div');
  charm.style.cssText = 'position:fixed;left:0;top:0;width:32px;height:32px;display:none;pointer-events:none;background:0 0/32px no-repeat';
  root.append(charm);
  function layCharm(kind) {
    const frames = kind > 1 && !paused ? drawer.default ??= fetchCursor('default', kind) : null;
    if (frames instanceof Promise) return;
    charm.style.display = frames ? 'block' : 'none';
    if (!frames) return;
    const [{ url, x, y }] = frames;
    if (charm.picture !== url) { charm.picture = url; charm.style.backgroundImage = `url("${url}")`; }
    charm.style.transform = `translate(${pointer.x - x / 2}px,${pointer.y - y / 2}px)`;
  }
  function showCursor() {
    const kind = options.cursor, role = kind && !paused ? roles[pointer.shape] : null;
    layCharm(pointer.touch ? kind : 0);
    if (pointer.touch || !under?.style || under === layers.yarn.canvas || !role || role !== 'default' && !options.cursorPack && !(kind === 7 && custom[role])) return undress();
    const frames = drawer[role] ??= fetchCursor(role, kind);
    if (frames instanceof Promise) { if (role !== 'default') undress(); return; }
    let left = performance.now() % frames.reduce((sum, f) => sum + f.wait, 0) || 0, i = 0;
    while (left >= frames[i].wait && i < frames.length - 1) left -= frames[i++].wait;
    if (under === dressed && worn === frames[i].css) return;
    if (under !== dressed) {
      undress();
      before = [under.style.getPropertyValue('cursor'), under.style.getPropertyPriority('cursor'), under.hasAttribute('style')];
      dressed = under;
    }
    worn = frames[i].css;
    under.style.setProperty('cursor', worn, 'important');
  }
  async function fetchCursor(role, kind) {
    const mine = drawer, { css, dress } = await packs();
    let frames;
    if (kind === 7 && custom[role]) frames = await dress(custom[role], 64).catch(() => null);
    if (!frames) {
      frames = [];
      const steps = role === 'progress' || role === 'wait' ? 12 : 1; // these two turn, at the pace they have in Windows
      for (let step = 0; step < steps; step++) {
        const at = await ask('pointer', { kind: kind === 7 ? 8 : kind, role, step, side: 64 });
        frames.push({ ...at, css: css(at.url, at.x, at.y), wait: 4000 / 60 });
      }
    }
    mine[role] = frames;
    if (mine === drawer) showCursor();
    return frames;
  }
  const dressCursor = () => { drawer = {}; showCursor(); };
  let packTools;
  const packs = () => packTools ??= import(new URL('pack.js?v=' + build, script.src));

  // How the computer is doing, where the browser says so: Chrome and Edge, over https. Nothing of it leaves the page.
  let battery = null, strained = 0;
  if (options.context) navigator.getBattery?.().then(b => { battery = b; }, () => {});
  if (options.context && self.PressureObserver) new PressureObserver(records => { strained = records.at(-1).state === 'critical' ? strained + 1 : 0; }).observe('cpu', { sampleInterval: 2000 }).catch(() => {});
  const tired = () => battery && !battery.charging && battery.level <= .2 || strained >= 3;
  const coding = () => pointer.code || document.hasFocus() && !!document.activeElement?.closest(codeBox);

  let paused = false;
  function pause(on) {
    if (on === paused) return;
    paused = on;
    if (on) { hear('-'); undress(); } else { rest = 0; pointer.stale = true; requestAnimationFrame(tick); }
    root.style.display = on ? 'none' : '';
    dispatchEvent(new CustomEvent('mycursorpet', { detail: { state: on ? 'paused' : state } }));
  }
  // The shortcut of the Windows app.
  const shortcut = e => {
    if (!options.hotkeys || e.code !== 'KeyX' || !e.altKey || e.ctrlKey || e.metaKey || e.shiftKey || e.repeat) return;
    e.preventDefault();
    pause(!paused);
  };
  addEventListener('keydown', shortcut);

  function tick(now) {
    if (!started || paused) return;
    requestAnimationFrame(tick);
    if (dressed && (pointer.shape === 'wait' || pointer.shape === 'progress')) showCursor();
    if (busy || now - last < minGap[rest]) return;
    const dpr = density();
    busy = true;
    // Without its keyboard the pet fades while something is being typed, until the pointer moves again.
    const typing = !options.keyboard && now - typedAt < 30000;
    root.style.opacity = options.cursorOnly ? 0 : options.opacity / 100 * (typing ? .18 : 1);
    const music = peak((now - last) / 1000);
    if (music) rest = 0;
    worker.postMessage({
      type: 'frame',
      input: [now / 1000, (now - last) / 1000, pointer.x, pointer.y, innerWidth, floor(), dpr, edges, buttons, wheel, pointerKind(), +scrolled, volumeKey, +!!keyHeld, music, +(options.context && coding()), +!!(options.context && tired())],
    });
    last = now; edges = wheel = volumeKey = 0; scrolled = false;
  }

  // Whether a point is on the pet itself, which fills only the middle of its square.
  function onPet({ x, y }) {
    const r = layers.pet.canvas.getBoundingClientRect(), u = (x - r.left) / r.width, v = (y - r.top) / r.height;
    return Math.abs(u - .5) < .2 && v > .35 && v < .85;
  }

  function place(name, layer) {
    const { canvas, view } = layers[name], style = canvas.style, dpr = density();
    style.display = layer ? 'block' : 'none';
    if (!layer) return;
    style.width = layer.width / dpr + 'px'; style.height = layer.height / dpr + 'px';
    style.transform = `translate(${layer.left / dpr}px,${layer.top / dpr}px)`;
    if (layer.bitmap) view.transferFromImageBitmap(layer.bitmap);
  }

  // The lights of the heroes are drawn on the side, so that a slow graphics card holds up nothing but them.
  let painter, idle = true, waiting = null, lit = false;
  function light(sparks) {
    lit = !!sparks;
    waiting = sparks;
    if (!lit) place('power', null);
    else if (idle) paintLights();
  }
  function paintLights() {
    if (!painter) {
      painter = new Worker(new URL('power.js?v=' + build, script.src), { type: 'module' });
      painter.onerror = e => { idle = false; console.error('MyCursorPet: ' + (e.message || 'không tải được power.js.')); };
      painter.onmessage = ({ data }) => {
        if (data.ready) { idle = true; if (waiting) paintLights(); }
        else if (lit) place('power', data.picture);
      };
    }
    const dpr = density();
    painter.postMessage({ sparks: waiting, width: innerWidth * dpr, height: innerHeight * dpr }, [waiting.buffer]);
    idle = false;
    waiting = null;
  }

  function show(out) {
    for (const name in out.layers) place(name, out.layers[name]);
    light(out.sparks);
    // The ball can be picked up; the rest of its square lets clicks through.
    layers.yarn.canvas.style.pointerEvents = out.layers.yarn ? 'auto' : 'none';
    rest = out.rest;
    if (out.look) look();
    if (out.sounds) hear(out.sounds);
    if (out.state && out.state !== state) { state = out.state; dispatchEvent(new CustomEvent('mycursorpet', { detail: { state } })); }
    frame++;
  }
  const ball = layers.yarn.canvas;
  ball.style.clipPath = 'circle(48%)';
  ball.style.touchAction = 'none';
  ball.style.cursor = 'grab';
  ball.addEventListener('pointerdown', e => {
    if (e.button === 0) { e.preventDefault(); onBall = true; worker.postMessage({ type: 'yarn', what: 'hold' }); }
  });
  // A right click puts the ball away. A finger that holds it long enough asks for a menu too and still means to hold it,
  // so for a finger that is done by two quick taps.
  let lastTap = 0;
  ball.addEventListener('contextmenu', e => { e.preventDefault(); if (!count) worker.postMessage({ type: 'yarn', what: 'away' }); });
  ball.addEventListener('pointerup', e => {
    if (e.pointerType !== 'touch') return;
    if (moved) { lastTap = 0; return; }
    // A click still follows: the ball stays until then, or the click would go to what is under it.
    if (e.timeStamp - lastTap < 500) setTimeout(() => worker.postMessage({ type: 'yarn', what: 'away' }), 100);
    lastTap = e.timeStamp;
  });

  function stop() {
    started = false;
    root.remove();
    worker.terminate();
    painter?.terminate();
    undress();
    removeEventListener('keydown', shortcut);
    audio?.close();
    delete window.MyCursorPet;
  }

  let asked = 0;
  const answers = {};
  const ask = (kind, request) => new Promise(done => { answers[++asked] = done; worker.postMessage({ type: kind, id: asked, ...request }); });

  const worker = new Worker(new URL('worker.js?v=' + build, script.src), { type: 'module' });
  let ready;
  const api = window.MyCursorPet = {
    version,
    // Settles once the pet can be seen.
    ready: new Promise((done, failed) => { ready = { done, failed }; }),
    get options() { return { ...options }; },
    get state() { return state; },
    // Whether the ball of yarn is out.
    get yarn() { return layers.yarn.canvas.style.display === 'block'; },
    set(changes) {
      const next = {};
      for (const name in changes) next[name] = read(name, changes[name]);
      Object.assign(options, next);
      worker.postMessage({ type: 'options', options });
      if (['cursor', 'cursorPack', 'pet', 'theme', 'marker', 'markerSize'].some(name => name in next)) dressCursor();
      if (options.volume > 0) wake(); else hear('-');
      rest = 0;
    },
    act(name) { worker.postMessage({ type: 'act', name }); rest = 0; },
    throwYarn() { worker.postMessage({ type: 'yarn', what: 'throw' }); rest = 0; },
    putYarnAway() { worker.postMessage({ type: 'yarn', what: 'away' }); rest = 0; },
    // What to say, in a bubble; it stays for a few seconds or until the next one. No text takes it away.
    say(text, seconds = 4) { worker.postMessage({ type: 'say', text: String(text ?? ''), seconds }); rest = 0; },
    pause: () => pause(true),
    resume: () => pause(false),
    get paused() { return paused; },
    // Starts or ends the focus timer: 25 minutes of work, 5 of rest. pomodoro(false) only asks. Settles with what is
    // left, such as "Focus 24:59", or "" while it is off.
    pomodoro: (toggle = true) => ask('focus', { toggle: !!toggle }),
    // A picture for the pointer (.png, .gif, .cur, .ico, .ani), or for one of the others: pointer, text, wait, progress, move.
    async useCursor(blob, role = 'default') {
      const { readCursor, dress } = await packs(), picture = await readCursor(blob);
      await dress(picture, 64); // fails here if it cannot be shown
      custom[role] = picture;
      api.set({ cursor: 'custom' });
    },
    // .petpack files, shared with the Windows app.
    async importPack(blob) {
      const { readPack } = await packs();
      let pack;
      try { pack = await readPack(blob, await ask('pets')); } catch (e) { throw e.code ? new Error(await ask('packError', { code: e.code })) : e; }
      for (const role in custom) delete custom[role];
      Object.assign(custom, pack.cursors);
      api.set(pack.options);
      return { name: pack.name, author: pack.author, kept: pack.kept }; // kept: its pet is not on the web
    },
    async exportPack(about = {}) {
      const { writePack } = await packs();
      return writePack(about, options, custom, await ask('pets'));
    },
    // A still picture, as an ImageBitmap: { pet, action, seconds, side, zoom }.
    portrait: request => ask('portrait', { side: 160, zoom: 1, ...request }),
    // Where the pet sees text and pictures: { left, top, width, height, picture } in the viewport.
    sees() {
      const found = describe(), list = [];
      for (let i = 0; i < found.length; i += 5) list.push({ left: found[i], top: found[i + 1], width: found[i + 2], height: found[i + 3], picture: !!found[i + 4] });
      return list;
    },
    stop,
  };
  api.ready.catch(() => {}); // the reason has been written to the console

  function fail(message) {
    console.error('MyCursorPet: ' + message);
    if (started) return;
    stop();
    ready.failed(new Error(message));
  }

  worker.onerror = e => fail(e.message || 'không tải được worker.js. Kiểm tra thư mục pet đã được chép đủ lên máy chủ.');
  worker.onmessage = ({ data }) => {
    if (data.error) return fail(data.error);
    if (data.answer) { answers[data.answer](data.value); delete answers[data.answer]; return; }
    if (data.ready) {
      worker.postMessage({ type: 'options', options });
      busy = true;
      const dpr = density();
      worker.postMessage({ type: 'frame', input: [performance.now() / 1000, .016, pointer.x, pointer.y, innerWidth, innerHeight, dpr, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0] });
      return;
    }
    busy = false;
    if (!started) {
      started = true;
      document.documentElement.append(root);
      last = performance.now();
      requestAnimationFrame(tick);
      if (!pack) return ready.done(api), show(data.frame);
      // A pack comes first, then what the tag itself says.
      fetch(new URL(pack, location.href)).then(r => { if (!r.ok) throw new Error(`không tải được ${pack}.`); return r.blob(); }).then(api.importPack).then(() => api.set(given))
        .catch(e => console.error('MyCursorPet: ' + e.message)).then(() => ready.done(api));
    }
    show(data.frame);
  };
})();
