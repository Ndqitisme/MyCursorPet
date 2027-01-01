// The playground: everything here goes through window.MyCursorPet, as any page can. Its words come from the Windows app
// and from words/extra.json; web/words/Program.cs puts them together, one file for each language.
const colours = {
  'paw-orange': '#e8862e', 'paw-black': '#7a68b0', 'paw-white': '#e88aa6', 'paw-calico': '#d98f3f', 'paw-silver': '#7f95b5', 'paw-tabby': '#b08550', 'paw-siamese': '#5f9bca', 'santa-paws': '#cf3d46',
  'red-fox': '#df6428', 'red-panda': '#b84b30', 'coral-crab': '#ea5a4a', 'golden-dog': '#dba63e', capybara: '#8f9d42', penguin: '#4a8bc0',
  voltpaw: '#6e45d8', emberfox: '#e84c2c', frostbun: '#4fb2e6', bouldor: '#bb8638', duskclaw: '#6f52c8', novahound: '#dc5f97',
  tideguin: '#1d82da', bloompan: '#e2589d', galewolf: '#1bab84', solalion: '#dc9d14', pulsechip: '#d8388e', prismbara: '#9d52d8',
};
const petKeys = Object.keys(colours);

// In the order of ActionKeys in src/StudioWindow.cs, with the second at which each shows best in a still picture.
const actions = [
  ['wash', 1], ['knead', 1], ['pounce', .3], ['meow', .4], ['pawLeft', .2], ['pawRight', .2], ['pawBoth', .2], ['roll', .5], ['purr360', 1], ['spinFall', 1.2], ['sleep', 2], ['wake', 1.4], ['earScratch', 1], ['peekBug', 1],
  ['playToy', 2], ['startle', .2], ['backflip', .5], ['drift', .35], ['stalk', 1.2], ['chaseTail', 1.2], ['waveHello', 1], ['sneeze', .9], ['bigYawn', 1.4], ['bellyFlop', 1.4], ['victoryDance', 1.2], ['edgePeek', 1.2], ['bongoPaws', 1], ['heroHover', 1.2],
];

// What the numbers of the core are called in a tag.
const called = {
  cursor: ['none', 'laser', 'fish', 'yarn', 'feather', 'mouse', 'dot', 'custom', 'signature', 'sword', 'book', 'peach', 'carrot', 'paw'],
  power: ['auto', 'none', 'lightning', 'fire', 'ice', 'quake', 'shadow', 'stars', 'water', 'nature', 'wind', 'solar', 'sonic', 'crystal'],
  toy: ['none', 'any', 'yarn', 'mouse', 'feather', 'fish'], shading: ['soft', 'flat', 'velvet'], outline: ['auto', 'white', 'thin', 'none'],
};
const scales = ['0.46', '0.7', '1.06', '1.42', '1.78'];

const $ = id => document.getElementById(id);
const query = new URLSearchParams(location.search);
const framed = self !== top;
const suffix = new URL(document.currentScript.src).search; // the ?v= in index.html goes on to every file asked for from here
const finger = matchMedia('(hover: none), (pointer: coarse)').matches;
// A site that is always light, or always dark, can say so: ?theme=light
if (['light', 'dark'].includes(query.get('theme'))) document.documentElement.style.colorScheme = query.get('theme');
// What differs from the defaults of pet.js ends up in the tag.
const plain = {
  squad: '1', variant: '0', shading: 'soft', outline: 'auto', cursor: 'none', cursorPack: 'on', marker: 'auto', markerSize: '1', power: 'auto', toy: 'any', fur: 'auto', mark: 'auto', eye: 'auto', avoidText: 'on', findSpace: 'on', keyboard: 'on', music: 'on', sleep: 'on',
  clearance: 'off', glasses: 'off', bones: 'off', context: 'on', eyeRest: 'off', hydration: 'off', cursorOnly: 'off', theme: '0', opacity: '100', reactions: 511, volume: 0, language: 'vi',
};
const chosen = { ...plain, scale: '1.06', pet: petKeys.includes(query.get('pet')) ? query.get('pet') : 'solalion', language: query.get('lang') ?? 'vi' };

let pet; // window.MyCursorPet once it can be seen
let words;
const load = name => fetch(`words/${name}.json${suffix}`).then(r => { if (!r.ok) throw new Error(`words/${name}.json`); return r.json(); });
const say = (text, ...values) => text.replace(/\{(\d)\}/g, (_, i) => values[i]);
const short = name => name.replace(/ [(·].*/, '');

function change(options) {
  Object.assign(chosen, options);
  pet?.set(options);
  writeTags();
}

/* Tabs */
const tabs = ['pets', 'actions', 'reactions', 'text', 'look', 'tools', 'embed'].filter(id => !(framed && id === 'embed')); // inside another page the visitor has nothing to embed
let tab = tabs.includes(query.get('tab')) ? query.get('tab') : 'pets';
$('support').hidden = framed;
$('tabs').innerHTML = tabs.map(id => `<button type="button" role="tab" id="tab-${id}" aria-controls="panel-${id}"></button>`).join('');
function open(id, focus) {
  tab = id;
  for (const other of tabs) {
    const button = $('tab-' + other), current = other === id;
    button.setAttribute('aria-selected', current);
    button.tabIndex = current ? 0 : -1;
    $('panel-' + other).hidden = !current;
    if (current && focus) button.focus();
  }
  $('desk').hidden = id !== 'text';
  $('hello').hidden = id === 'text';
  $('tab-' + id).scrollIntoView({ block: 'nearest', inline: 'nearest' });
  remember();
  watch();
  paint();
}
$('tabs').onclick = e => { const id = e.target.closest('[role=tab]')?.id; if (id) open(id.slice(4)); };
$('tabs').onkeydown = e => {
  const step = { ArrowRight: 1, ArrowLeft: -1 }[e.key];
  if (step) { e.preventDefault(); e.stopPropagation(); open(tabs.at((tabs.indexOf(tab) + step) % tabs.length), true); }
};
function remember() { history.replaceState(null, '', '?' + new URLSearchParams({ ...Object.fromEntries(query), pet: chosen.pet, tab, ...(chosen.language !== 'vi' || query.has('lang')) && { lang: chosen.language } })); }

/* The panels, written again for each language */
const tile = (inner, text) => `${inner}<canvas width="144" height="144" aria-hidden="true"></canvas><span>${text}</span>`;
const toggle = (attributes, name, text, on = true, more = '') => `<label class="switch"><b>${name}</b>${words.detailed && text ? `<small>${text}</small>` : ''}${more}<input type="checkbox" role="switch"${on ? ' checked' : ''} ${attributes}></label>`;
const option = (name, title, text) => toggle(`data-option="${name}"`, title, text, chosen[name] === 'on');
const segments = (name, title, values, texts, current) => `<fieldset><legend>${title}</legend><div class="segments">${values.map((value, i) =>
  `<label><input type="radio" name="${name}" value="${value}"${value === current ? ' checked' : ''}>${texts[i]}</label>`).join('')}</div></fieldset>`;
// One action that shows each reaction, in the order of ReactionNames: what a phone or a page cannot bring about is seen here.
const shows = ['pawBoth', 'roll', 'spinFall', 'stretch', 'meow', 'loading', 'drift', 'playToy'];
const trial = i => shows[i] ? `<button type="button" class="try" data-try="${shows[i]}" aria-label="${words.try}: ${words.ReactionNames[i]}" title="${words.try}"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M7 4.5v15L20 12z"/></svg></button>` : '';
const count = n => [...Array(n).keys()].map(String);
let sample = '0', seeing = false;

function build() {
  const w = words;
  document.documentElement.lang = chosen.language;
  document.title = w.title;
  $('language').setAttribute('aria-label', w.LanguageSection);
  for (const at of document.querySelectorAll('[data-text]')) at.textContent = w[at.dataset.text];
  const names = { pets: w.TabLook, actions: w.TabActions, reactions: w.ActionTabTriggers.replace(/\s*[(（].*/, ''), text: w.AvoidTextLabel, look: w.look, tools: w.TabTools, embed: w.embed };
  for (const id of tabs) $('tab-' + id).textContent = names[id];

  $('panel-pets').innerHTML = `<div class="shelf" role="radiogroup" aria-label="${w.TabLook}">${petKeys.map(key =>
    `<label class="tile">${tile(`<input type="radio" name="pet" value="${key}">`, short(w.pets[key]))}</label>`).join('')}</div>`;
  $('panel-actions').innerHTML = `<div class="shelf">${actions.map(([key], i) => `<button type="button" class="tile" data-act="${key}">${tile('', w.StudioActions[i])}</button>`).join('')}</div>`;
  $('panel-reactions').innerHTML = `<div class="switches">${w.ReactionNames.map((name, i) => toggle(`data-bit="${i}"`, name, (finger ? w.reactionsTouch : w.reactions)[i], chosen.reactions >> i & 1, trial(i))).join('')}
    ${option('music', w.ToolMusicDance, w.music)}</div>
    <div class="tools"><button type="button" class="plain" id="all">${w.ReactionsResetBtn}</button><button type="button" class="plain" id="tune" aria-pressed="${!!tune && !tune.paused}">${w.tune}</button></div>`;
  $('panel-text').innerHTML = `<div class="switches">
    ${option('avoidText', w.AvoidTextLabel, finger ? w.avoidTouch : w.avoid)}
    ${option('findSpace', w.FindSpaceLabel, finger ? w.spaceTouch : w.space)}
    ${option('keyboard', w.BongoOnTypeLabel, w.keys)}
    <div class="fields">${segments('sample', w.sample, count(3), w.samples, sample)}</div>
    ${toggle('id="see"', w.seen, w.sees, seeing)}</div>`;

  const lists = [['cursor', w.CursorSection, w.Cursors], ['power', w.PowerSection, w.PowerNames], ['toy', w.IdleToySection, w.IdleToyNames]];
  const colour = (name, text, otherwise) => `<label><input type="color" name="${name}" value="${chosen[name] === 'auto' ? otherwise : chosen[name]}">${text}</label>`;
  const box = (name, text) => `<label><input type="checkbox" data-option="${name}"${chosen[name] === 'on' ? ' checked' : ''}>${text}</label>`;
  $('panel-look').innerHTML = `<div class="fields">
    ${segments('scale', w.SizeSection, scales, w.Sizes, chosen.scale)}
    ${segments('squad', w.SquadSettingLabel, ['1', '2', '3'], [1, 2, 3], chosen.squad)}
    ${segments('variant', w.LookPatternLabel, count(3), w.CoatVariantNames, chosen.variant)}
    ${segments('shading', w.shading, called.shading, w.ShadingNames, chosen.shading)}
    ${segments('outline', w.outline, called.outline, w.OutlineNames, chosen.outline)}
    ${segments('theme', w.yarn, count(3), w.yarns, chosen.theme)}
    ${segments('opacity', w.OpacitySection, ['40', '60', '75', '90', '100'], ['40%', '60%', '75%', '90%', '100%'], chosen.opacity)}
    <fieldset><legend>${w.colours}</legend><div class="colours">${colour('fur', w.LookFurLabel, '#f48c45')}${colour('mark', w.LookMarkLabel, '#5b4a42')}${colour('eye', w.LookEyeLabel, '#2ab8ff')}
      <button type="button" class="plain" id="original">${w.LookResetBtn}</button></div></fieldset>
    ${lists.map(([name, title, texts]) => `<label class="pick">${title}<select name="${name}">${called[name].map((value, i) => `<option value="${value}"${value === chosen[name] ? ' selected' : ''}>${texts[i]}</option>`).join('')}</select></label>`).join('')}
    <fieldset><legend>${w.MarkerStyleLabel.replace(/\s*[:：]$/, '')} (${w.Cursors[6]}, ${w.Cursors[13]})</legend><div class="colours">${colour('marker', '', colours[chosen.pet])}
      <div class="segments">${count(3).map(i => `<label><input type="radio" name="markerSize" value="${i}"${i === chosen.markerSize ? ' checked' : ''}>${w.Sizes[+i + 1]}</label>`).join('')}</div></div></fieldset>
    <fieldset><legend>${w.habits}</legend><div class="colours">${box('sleep', w.AllowSleepLabel)}${box('clearance', w.SafeClearanceLabel)}${box('glasses', w.glasses)}${box('bones', w.QuickChips[3])}</div></fieldset>
    <fieldset><legend>${w.CursorSection}</legend><div class="colours">${box('cursorPack', w.FullCursorPackLabel.replace(/ ?Windows ?/, ' ').trim())}<button type="button" class="plain" id="picture">${w.CursorImportShort}</button></div></fieldset>
  </div>`;

  $('panel-tools').innerHTML = `<div class="switches">
    ${toggle('id="pomodoro"', `${w.ToolPomodoro} <span id="left"></span>`, w.pomodoro, !!left)}
    ${option('eyeRest', w.ToolEyeRest, w.eyes)}
    ${option('hydration', w.ToolHydration, w.water)}
    ${option('context', w.ToolContextAware, w.context)}
    ${option('cursorOnly', w.CursorOnlyToggle, '')}
    ${toggle('id="pause"', `${w.ToggleHotkeyLabel} <kbd>Alt + X</kbd>`, '', pet?.paused)}</div>
    <div class="tools"><button type="button" class="plain" id="export">${w.ToolExportPack}</button><button type="button" class="plain" id="import">${w.ToolImportPack}</button><span id="packed" role="status">${words.detailed ? w.pack : ''}</span></div>`;

  document.querySelector('.sheet').innerHTML = `<h2>${w.article[0]}</h2>` + w.article.slice(1).map(text => `<p>${text}</p>`).join('');
  document.querySelector('table').innerHTML = w.table.map((row, i) => `<tr>${row.map(cell => i ? `<td>${cell}</td>` : `<th>${cell}</th>`).join('')}</tr>`).join('');
  document.querySelector('textarea').placeholder = words.detailed ? w.placeholder : '';
  $('keys').textContent = finger ? w.gestures : w.HotkeyHint.replace(/1\D6/, '1–' + tabs.length);
  $('drop').textContent = w.DropPackOverlay;
  if (!framed) $('panel-embed').innerHTML = `<div class="codes">${[w.tag, w.frame].map(([title, text]) =>
    `<section><h2>${title}</h2><p>${text.replace('</body>', '&lt;/body&gt;')}</p><pre></pre><button type="button" class="plain">${w.DonateCopyAll}</button> <span role="status"></span></section>`).join('')}</div>`;
  turnYarn();
  dress();
  writeTags();
  stale = true;
  open(tab);
}

$('language').onchange = async e => {
  words = await load(e.target.value);
  change({ language: e.target.value });
  build();
};

/* Pets */
$('panel-pets').onchange = e => choose(e.target.value);
function choose(key) {
  change({ pet: key });
  dress();
  remember();
  stale = true;
  paint();
}
function dress() {
  document.documentElement.style.setProperty('--tint', colours[chosen.pet]);
  $('name').textContent = short(words.pets[chosen.pet]);
  document.querySelector(`[name=pet][value=${chosen.pet}]`).checked = true;
  if (pet) welcome();
}
function welcome() {
  const power = /\((.*)\)/.exec(words.pets[chosen.pet])?.[1], hero = petKeys.indexOf(chosen.pet) >= petKeys.indexOf('voltpaw');
  $('hint').textContent = (finger ? words.touch : words.mouse) + (hero ? words.detailed && power ? say(words.power, power) : '' : finger ? '' : ' ' + words.idle); // a phone needs the room for the gestures
}
$('random').onclick = () => choose(petKeys.filter(key => key !== chosen.pet)[Math.floor(Math.random() * (petKeys.length - 1))]);

/* Actions */
// The press on the button is one the pet answers too: it comes over first, and an action asked for on the way is lost.
let played = 0;
async function play(key) {
  perform(false);
  const mine = ++played;
  for (let i = 0; i < 20; i++) {
    await new Promise(done => setTimeout(done, i ? 100 : 150));
    if (!/^(walk|run|drift|paw)/.test(pet?.state)) break;
  }
  if (mine === played) pet?.act(key);
}
$('panel-actions').onclick = e => { const key = e.target.closest('[data-act]')?.dataset.act; if (key) play(key); };

// The same round as the Showcase of the Windows app.
const round = ['walk', 'pawBoth', 'roll', 'backflip', 'waveHello', 'victoryDance', 'heroHover', 'sleep'];
let turn;
function perform(on) {
  clearInterval(turn);
  $('show').setAttribute('aria-pressed', on);
  if (!on) return;
  let at = 0;
  const next = () => pet?.act(round[at++ % round.length]);
  next();
  turn = setInterval(next, 2400);
}
$('show').onclick = () => perform($('show').getAttribute('aria-pressed') !== 'true');

// A right click on the ball puts it away too, so the button asks how things are. So does the switch of the focus timer.
$('yarn').onclick = () => { if (pet?.yarn) pet.putYarnAway(); else pet?.throwYarn(); };
const turnYarn = () => { $('yarn').textContent = pet?.yarn ? words.PutYarnBtn : words.ThrowYarnBtn; };
let left = '';
setInterval(async () => {
  if (!pet) return;
  turnYarn();
  if (tab !== 'tools') return;
  left = await pet.pomodoro(false);
  $('left').textContent = left;
  $('pomodoro').checked = !!left;
  $('pause').checked = pet.paused;
}, 300);

/* Reactions */
$('panel-reactions').onchange = e => change(e.target.dataset.option ? { music: e.target.checked ? 'on' : 'off' } : { reactions: [...document.querySelectorAll('[data-bit]')].reduce((mask, box) => mask | box.checked << box.dataset.bit, 0) });
$('panel-reactions').onclick = e => {
  const show = e.target.closest('[data-try]')?.dataset.try;
  if (show) { e.preventDefault(); play(show); return; }
  if (e.target.id === 'all') {
    for (const box of document.querySelectorAll('[data-bit]')) box.checked = true;
    change({ reactions: 511 });
  } else if (e.target.id === 'tune') {
    tune ??= compose();
    if (tune.paused) tune.play(); else tune.pause();
    e.target.setAttribute('aria-pressed', !tune.paused);
  }
};

// Eight beats, made here so that there is no file to load: a soft drum and a line of plucked notes.
let tune;
function compose() {
  const rate = 22050, beat = rate / 2, notes = [0, 7, 12, 7, 3, 10, 15, 10, 5, 12, 17, 12, 7, 10, 14, 10], data = new Int16Array(beat * 8);
  for (let i = 0; i < data.length; i++) {
    const drum = i % beat / rate, note = i % (beat / 2) / rate, pitch = 220 * 2 ** (notes[Math.floor(i / (beat / 2))] / 12);
    const v = Math.sin(2 * Math.PI * (55 * drum + 3 * (1 - Math.exp(-drum * 30)))) * Math.exp(-drum * 11) * .6 + Math.sin(2 * Math.PI * pitch * note) * Math.exp(-note * 9) * Math.min(1, note * 400) * .28;
    data[i] = v * 32000;
  }
  const head = new DataView(new ArrayBuffer(44)), word = (at, text) => [...text].forEach((c, i) => head.setUint8(at + i, c.charCodeAt()));
  word(0, 'RIFF'); head.setUint32(4, 36 + data.byteLength, true); word(8, 'WAVEfmt '); head.setUint32(16, 16, true); head.setUint16(20, 1, true); head.setUint16(22, 1, true);
  head.setUint32(24, rate, true); head.setUint32(28, rate * 2, true); head.setUint16(32, 2, true); head.setUint16(34, 16, true); word(36, 'data'); head.setUint32(40, data.byteLength, true);
  const player = new Audio(URL.createObjectURL(new Blob([head, data], { type: 'audio/wav' })));
  player.loop = true; player.volume = .6;
  document.body.append(player); // the pet hears what is on the page
  return player;
}

/* Keeping off the text */
$('panel-text').onchange = e => {
  if (e.target.dataset.option) change({ [e.target.dataset.option]: e.target.checked ? 'on' : 'off' });
  else if (e.target.name === 'sample') { sample = e.target.value; for (const sheet of document.querySelectorAll('[data-sample]')) sheet.hidden = sheet.dataset.sample !== sample; }
  else seeing = e.target.checked;
  watch();
};
const seen = document.createElement('div');
seen.id = 'seen';
seen.dataset.petIgnore = '';
let watching;
function watch() {
  clearInterval(watching);
  if (tab !== 'text' || !seeing) return seen.remove();
  document.body.append(seen);
  const draw = () => seen.replaceChildren(...(pet?.sees() ?? []).map(r => {
    const box = document.createElement('i');
    box.style.cssText = `left:${r.left}px;top:${r.top}px;width:${r.width}px;height:${r.height}px`;
    return box;
  }));
  draw();
  watching = setInterval(draw, 250);
}

/* Looks */
$('panel-look').oninput = e => {
  const { name, value, dataset } = e.target;
  if (dataset.option) return change({ [dataset.option]: e.target.checked ? 'on' : 'off' });
  if (!name) return;
  if (name === 'cursor' && value === 'custom') { e.target.value = chosen.cursor; return pick('picture'); }
  change({ [name]: value });
  if (['variant', 'shading', 'outline', 'fur', 'mark', 'eye'].includes(name)) stale = true;
};
$('panel-look').onclick = e => {
  if (e.target.id === 'original') { change({ fur: 'auto', mark: 'auto', eye: 'auto' }); stale = true; }
  if (e.target.id === 'picture') pick('picture');
};

/* Tools */
$('panel-tools').onchange = e => {
  const { id, checked, dataset } = e.target;
  if (dataset.option) change({ [dataset.option]: checked ? 'on' : 'off' });
  else if (id === 'pomodoro') pet?.pomodoro();
  else if (id === 'pause') { if (checked) pet?.pause(); else pet?.resume(); }
};
$('panel-tools').onclick = async e => {
  if (e.target.id === 'import') pick('pack');
  if (e.target.id !== 'export' || !pet) return;
  const link = document.createElement('a');
  link.href = URL.createObjectURL(await pet.exportPack({ name: $('name').textContent }));
  link.download = `MyCursorPet-${chosen.pet}.petpack`;
  link.click();
  setTimeout(() => URL.revokeObjectURL(link.href), 10000);
};
function pick(what) {
  $('file').accept = what === 'picture' ? '.ani,.gif,.cur,.ico,.png' : finger ? '' : '.petpack'; // a phone does not know .petpack and would offer nothing
  $('file').value = '';
  $('file').click();
}
$('file').onchange = () => { if ($('file').files[0]) take($('file').files[0]); };
async function take(file) {
  if (!pet) return;
  const picture = /\.(ani|gif|cur|ico|png)$/i.test(file.name);
  let said = '';
  try {
    if (picture) await pet.useCursor(file);
    else {
      const pack = await pet.importPack(file);
      said = `${pack.name} · ${pack.author}`;
      if (words.detailed) said = say(words.packed, pack.name, pack.author) + (pack.kept ? words.kept : '');
    }
  } catch (e) { said = !picture ? e.message : e instanceof RangeError ? words.CursorEditorErrSize : words.CursorEditorErrDecode; }
  adopt(pet.options);
  build();
  if (said) $('packed').textContent = said;
  if (said && tab !== 'tools') open('tools');
}
// Takes over what a pack has set.
function adopt(options) {
  for (const name in chosen) {
    if (!(name in options) || name === 'language') continue;
    const value = options[name];
    chosen[name] = called[name]?.[value] ?? (typeof value === 'boolean' ? value ? 'on' : 'off' : value === null ? 'auto' : ['fur', 'mark', 'eye', 'marker'].includes(name) ? '#' + value.toString(16).padStart(6, '0') : name === 'reactions' || name === 'volume' ? value : String(value));
  }
}
addEventListener('dragover', e => { if (e.dataTransfer.types.includes('Files')) { e.preventDefault(); $('drop').hidden = false; } });
addEventListener('dragleave', e => { if (!e.relatedTarget) $('drop').hidden = true; });
addEventListener('drop', e => { $('drop').hidden = true; if (e.dataTransfer.files[0]) { e.preventDefault(); take(e.dataTransfer.files[0]); } });

// The keys of the Studio in the Windows app.
addEventListener('keydown', e => {
  if (e.altKey || e.ctrlKey || e.metaKey || !words || e.target.closest('textarea,select,input:not([type=radio],[type=checkbox])')) return;
  const n = +e.key, step = { ArrowRight: 1, ArrowLeft: -1 }[e.key];
  if (n >= 1 && n <= tabs.length) return open(tabs[n - 1]);
  if (e.key === 'b' || e.key === 'B') { change({ bones: chosen.bones === 'on' ? 'off' : 'on' }); $('panel-look').querySelector('[data-option=bones]').checked = chosen.bones === 'on'; return; }
  if (e.target.closest('input,button,a,[tabindex]')) return; // these keys are theirs
  if (step) choose(petKeys.at((petKeys.indexOf(chosen.pet) + step) % petKeys.length));
  else if (e.key === ' ') { perform(false); pet?.act('pawLeft'); }
  else return;
  e.preventDefault();
});

$('sound').onclick = () => {
  const on = $('sound').getAttribute('aria-pressed') !== 'true';
  $('sound').setAttribute('aria-pressed', on);
  change({ volume: on ? 70 : 0 });
};

/* Tags */
$('panel-embed').onclick = async e => {
  if (e.target.localName !== 'button') return;
  const code = e.target.parentNode.querySelector('pre'), said = e.target.nextElementSibling;
  try { await navigator.clipboard.writeText(code.textContent); said.textContent = words.DonateCopied; } catch {
    getSelection().selectAllChildren(code);
    said.textContent = words.select;
  }
};
function writeTags() {
  const [tag, frame] = document.querySelectorAll('#panel-embed pre'), folder = new URL('.', location).pathname;
  if (!tag) return;
  const dashed = name => name.replace(/[A-Z]/g, c => '-' + c.toLowerCase());
  const now = { ...chosen, cursor: chosen.cursor === 'custom' ? 'signature' : chosen.cursor }; // a picture travels in a pack: data-pack
  const extra = Object.keys(plain).filter(name => String(now[name]) !== String(plain[name])).map(name => ` data-${dashed(name)}="${now[name]}"`).join('');
  tag.textContent = `<script src="${folder}pet.js" data-pet="${chosen.pet}" data-scale="${chosen.scale}"${extra} async><\/script>`;
  frame.textContent = `<iframe src="${folder}?pet=${chosen.pet}${chosen.language === 'vi' ? '' : '&lang=' + chosen.language}" title="${words.title}" style="width:100%;height:760px;border:0" allow="autoplay; clipboard-write; compute-pressure" loading="lazy"></iframe>`;
}

/* Portraits are drawn by the pet's own renderer, one at a time so that the live one keeps moving. */
let drawing = 0, stale = true;
async function paint() {
  if (!pet) return;
  const mine = ++drawing, shelf = tab === 'pets' ? 'pets' : tab === 'actions' ? 'actions' : null;
  if (!shelf) return;
  if (shelf === 'actions' && stale) { stale = false; for (const c of document.querySelectorAll('[data-act] canvas')) c.dataset.done = ''; }
  const jobs = shelf === 'pets'
    ? [...document.querySelectorAll('[name=pet]')].map(input => [input.nextElementSibling, { pet: input.value }])
    : actions.map(([action, seconds]) => [document.querySelector(`[data-act=${action}] canvas`), { action, seconds }]);
  for (const [canvas, request] of jobs) {
    if (canvas.dataset.done) continue;
    const picture = await pet.portrait({ ...request, side: 144, zoom: shelf === 'pets' ? 1.15 : 1 });
    if (mine !== drawing) return;
    const g = canvas.getContext('2d');
    g.clearRect(0, 0, 144, 144);
    g.drawImage(picture, 0, 0);
    canvas.dataset.done = 1;
    await new Promise(requestAnimationFrame);
  }
}

/* In a frame that is taller than the screen a finger could meet little but the stage, and the page around it could hardly
   be scrolled. As long as the panel below is not in view, a swipe up or down belongs to that page. */
if (framed) new IntersectionObserver(seen => $('stage').classList.toggle('pass', seen.at(-1).intersectionRatio < .25), { threshold: .25 }).observe($('dock'));

/* Start */
(async () => {
  const names = await load('languages');
  if (!(chosen.language in names)) chosen.language = 'vi';
  words = await load(chosen.language);
  $('language').innerHTML = Object.entries(names).map(([code, name]) => `<option value="${code}" lang="${code}"${code === chosen.language ? ' selected' : ''}>${name}</option>`).join('');
  $('language').hidden = false;
  build();
  const embed = document.createElement('script');
  embed.src = 'pet.js' + suffix;
  // This page exists to show the pet, so it runs even where the device turns animations off.
  Object.assign(embed.dataset, { pet: chosen.pet, scale: chosen.scale, language: chosen.language, hotkeys: 'on', motion: 'always' });
  embed.onload = () => window.MyCursorPet?.ready.then(api => { pet = api; $('wait').remove(); $('version').textContent = api.version; welcome(); paint(); }, e => { $('wait').remove(); $('hint').textContent = say(words.failed, e.message); });
  embed.onerror = () => { $('wait').remove(); $('hint').textContent = say(words.failed, 'pet.js'); };
  document.head.append(embed);
})().catch(e => { $('wait').remove(); $('hint').textContent = `Không tải được ${e.message}. Kiểm tra thư mục pet đã được chép đủ lên máy chủ.`; });
