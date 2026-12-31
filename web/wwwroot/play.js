// The playground: everything here goes through window.MyCursorPet, as any page can.
const pets = {
  'Mèo': [
    ['paw-orange', 'Mèo Cam', '#e8862e'], ['paw-black', 'Mèo Đen', '#7a68b0'], ['paw-white', 'Mèo Trắng', '#e88aa6'], ['paw-calico', 'Tam Thể', '#d98f3f'],
    ['paw-silver', 'Vằn Bạc', '#7f95b5'], ['paw-tabby', 'Mèo Mướp', '#b08550'], ['paw-siamese', 'Mèo Xiêm', '#5f9bca'], ['santa-paws', 'Mèo Noel', '#cf3d46'],
  ],
  'Hoang dã': [
    ['red-fox', 'Cáo Đỏ', '#df6428'], ['red-panda', 'Gấu Trúc Đỏ', '#b84b30'], ['coral-crab', 'Cua Đỏ', '#ea5a4a'],
    ['golden-dog', 'Chó Golden', '#dba63e'], ['capybara', 'Capybara', '#8f9d42'], ['penguin', 'Cánh Cụt', '#4a8bc0'],
  ],
  'Anh hùng': [
    ['voltpaw', 'Voltpaw', '#6e45d8', 'Sét'], ['emberfox', 'Emberfox', '#e84c2c', 'Lửa'], ['frostbun', 'Frostbun', '#4fb2e6', 'Băng'], ['bouldor', 'Bouldor', '#bb8638', 'Địa chấn'],
    ['duskclaw', 'Duskclaw', '#6f52c8', 'Bóng tối'], ['novahound', 'Novahound', '#dc5f97', 'Tinh tú'], ['tideguin', 'Tideguin', '#1d82da', 'Thủy'], ['bloompan', 'Bloompan', '#e2589d', 'Hoa'],
    ['galewolf', 'Galewolf', '#1bab84', 'Gió'], ['solalion', 'Solalion', '#dc9d14', 'Mặt trời'], ['pulsechip', 'Pulsechip', '#d8388e', 'Sóng âm'], ['prismbara', 'Prismbara', '#9d52d8', 'Pha lê'],
  ],
};
const allPets = Object.values(pets).flat();

// Name, key in the core, and the second at which the action shows best in a still picture.
const actions = [
  ['Vỗ trái', 'pawLeft', .2], ['Vỗ phải', 'pawRight', .2], ['Vỗ hai tay', 'pawBoth', .2], ['Nhảy vồ', 'pounce', .3], ['Lộn ngược', 'backflip', .5], ['Phanh trượt', 'drift', .35], ['Rình mồi', 'stalk', 1.2],
  ['Đuổi đuôi', 'chaseTail', 1.2], ['Cuộn tròn', 'roll', .5], ['Xoay vui', 'purr360', 1], ['Chóng mặt', 'spinFall', 1.2], ['Vẫy tay', 'waveHello', 1], ['Ăn mừng', 'victoryDance', 1.2], ['Tuyệt chiêu', 'heroHover', 1.2],
  ['Kêu gọi', 'meow', .4], ['Rửa mặt', 'wash', 1], ['Nhào bột', 'knead', 1], ['Gãi tai', 'earScratch', 1], ['Bắt bướm', 'peekBug', 1], ['Chơi đồ chơi', 'playToy', 2], ['Gõ bongo', 'bongoPaws', 1],
  ['Thò đầu ngó', 'edgePeek', 1.2], ['Giật mình', 'startle', .2], ['Hắt hơi', 'sneeze', .9], ['Ngáp', 'bigYawn', 1.4], ['Lăn ngửa', 'bellyFlop', 1.4], ['Ngủ trưa', 'sleep', 2], ['Vươn vai', 'wake', 1.4],
];

// In the order of ReactionFlags in src/Kitten.cs.
const reactions = [
  ['Vỗ khi nhấp', 'Nhấp trái, nhấp phải, hoặc cả hai nút cùng lúc.'],
  ['Cuộn khi lăn', 'Lăn bánh xe chuột trên trang.'],
  ['Chóng mặt khi lắc', 'Lắc chuột qua lại thật nhanh.'],
  ['Kéo cuộn len', 'Nhấn giữ rồi kéo, hoặc giữ yên nửa giây rồi thả.'],
  ['Kêu theo âm lượng', 'Đổi âm lượng của video hay nhạc trên trang.'],
  ['Xoay khi bận', 'Đưa chuột vào nơi con trỏ chuyển sang dạng chờ.'],
  ['Vồ và phanh trượt', 'Chạy chuột nhanh rồi dừng, hoặc đổi chiều đột ngột.'],
  ['Trò lúc rảnh', 'Để yên chuột khoảng 12 giây.'],
  ['Âm bước chân', 'Bật âm thanh rồi cho bé chạy theo chuột.'],
];

const look = [
  ['scale', 'Kích cỡ', [['0.46', 'Cực nhỏ'], ['0.7', 'Nhỏ'], ['1.06', 'Vừa'], ['1.42', 'Lớn'], ['1.78', 'Cực lớn']]],
  ['squad', 'Số bé cùng ra', [['1', '1'], ['2', '2'], ['3', '3']]],
  ['variant', 'Hoa văn', [['0', 'Nguyên bản'], ['1', 'Biến thể 1'], ['2', 'Biến thể 2']]],
  ['shading', 'Đổ bóng', [['soft', '3D mềm'], ['flat', 'Phẳng'], ['velvet', 'Nhung']]],
  ['outline', 'Viền', [['auto', 'Tự động'], ['white', 'Trắng'], ['thin', 'Mảnh'], ['none', 'Tắt']]],
  ['theme', 'Màu len', [['0', 'Vàng'], ['1', 'Đỏ'], ['2', 'Hổ phách']]],
  ['opacity', 'Độ rõ', [['40', '40%'], ['60', '60%'], ['75', '75%'], ['90', '90%'], ['100', '100%']]],
];
const lists = [
  ['cursor', 'Con trỏ', [['none', 'Của trang'], ['signature', 'Theo nhân vật'], ['paw', 'Dấu chân'], ['dot', 'Chấm tròn'], ['laser', 'Tia laser'], ['fish', 'Cá khô'], ['yarn', 'Cuộn len'], ['feather', 'Lông vũ'], ['mouse', 'Chuột bông'], ['sword', 'Kiếm'], ['book', 'Quyển sách'], ['peach', 'Quả đào'], ['carrot', 'Cà rốt']]],
  ['power', 'Năng lực', [['auto', 'Theo nhân vật'], ['none', 'Tắt'], ['lightning', 'Sét'], ['fire', 'Lửa'], ['ice', 'Băng'], ['quake', 'Địa chấn'], ['shadow', 'Bóng tối'], ['stars', 'Tinh tú'], ['water', 'Thủy'], ['nature', 'Hoa'], ['wind', 'Gió'], ['solar', 'Mặt trời'], ['sonic', 'Sóng âm'], ['crystal', 'Pha lê']]],
  ['toy', 'Đồ chơi lúc rảnh', [['any', 'Ngẫu nhiên'], ['none', 'Tắt'], ['yarn', 'Bóng len'], ['mouse', 'Chuột cót'], ['feather', 'Lông vũ'], ['fish', 'Cá bông']]],
];

const $ = id => document.getElementById(id);
const query = new URLSearchParams(location.search);
const framed = self !== top;
// A site that is always light, or always dark, can say so: ?theme=light
if (['light', 'dark'].includes(query.get('theme'))) document.documentElement.style.colorScheme = query.get('theme');
// What differs from the defaults of pet.js ends up in the tag.
const plain = { squad: '1', variant: '0', shading: 'soft', outline: 'auto', cursor: 'none', power: 'auto', toy: 'any', fur: 'auto', mark: 'auto', eye: 'auto', avoidText: 'on', findSpace: 'on', keyboard: 'on', music: 'on', sleep: 'on', clearance: 'off', glasses: 'off', bones: 'off', theme: '0', opacity: '100', reactions: 511, volume: 0 };
const chosen = { ...plain, scale: '1.06', pet: allPets.some(p => p[0] === query.get('pet')) ? query.get('pet') : 'solalion' };

const embed = document.createElement('script');
embed.src = 'pet.js';
// This page exists to show the pet, so it runs even where the device turns animations off.
Object.assign(embed.dataset, { pet: chosen.pet, scale: chosen.scale, motion: 'always' });
let pet; // window.MyCursorPet once it can be seen
embed.onload = () => window.MyCursorPet?.ready.then(api => { pet = api; $('version').textContent = api.version; welcome(); paint(); }, e => { $('hint').textContent = 'Không mở được thú cưng: ' + e.message; });
embed.onerror = () => { $('hint').textContent = 'Không tải được pet.js. Kiểm tra thư mục pet đã được chép đủ lên máy chủ.'; };
document.head.append(embed);

function change(options) {
  Object.assign(chosen, options);
  pet?.set(options);
  writeTags();
}

/* Tabs */
const tabs = [['pets', 'Nhân vật'], ['actions', 'Động tác'], ['reactions', 'Phản ứng'], ['text', 'Né chữ'], ['look', 'Diện mạo'], ['embed', 'Nhúng']]
  .filter(([id]) => !(framed && id === 'embed')); // inside another page the visitor has nothing to embed
$('support').hidden = framed;
$('tabs').innerHTML = tabs.map(([id, text]) => `<button type="button" role="tab" id="tab-${id}" aria-controls="panel-${id}">${text}</button>`).join('');
let tab = '';
function open(id, focus) {
  tab = id;
  for (const [other] of tabs) {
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
  const step = { ArrowRight: 1, ArrowLeft: -1 }[e.key], at = tabs.findIndex(([id]) => id === tab);
  if (step) { e.preventDefault(); open(tabs.at((at + step) % tabs.length)[0], true); }
};
function remember() { history.replaceState(null, '', '?' + new URLSearchParams({ ...Object.fromEntries(query), pet: chosen.pet, tab })); }

/* Pets */
const tile = (inner, text) => `${inner}<canvas width="144" height="144" aria-hidden="true"></canvas><span>${text}</span>`;
$('panel-pets').innerHTML = `<div class="shelf" role="radiogroup" aria-label="Nhân vật">${Object.entries(pets).map(([group, members]) => members.map(([key, name]) =>
  `<label class="tile" title="${group}">${tile(`<input type="radio" name="pet" value="${key}">`, name)}</label>`).join('')).join('')}</div>`;
$('panel-pets').onchange = e => { choose(e.target.value); };
function choose(key) {
  change({ pet: key });
  dress();
  remember();
  stale = true;
  paint();
}
function dress() {
  const [key, name, tint] = allPets.find(p => p[0] === chosen.pet);
  document.documentElement.style.setProperty('--tint', tint);
  $('name').textContent = name;
  document.querySelector(`[name=pet][value=${key}]`).checked = true;
  if (pet) welcome();
}
function welcome() {
  const power = allPets.find(p => p[0] === chosen.pet)[3];
  const touch = matchMedia('(hover: none)').matches;
  $('hint').textContent = (touch ? 'Chạm vào đâu, bé chạy tới đó.' : 'Di chuột, nhấp, kéo, cuộn hoặc lắc thật nhanh để xem bé phản ứng.')
    + (power ? ` Năng lực: ${power}, hiện ra khi bé chạy nhanh.` : ' Để yên một lúc, bé sẽ tự chơi rồi ngủ.');
}

/* Actions */
$('panel-actions').innerHTML = `<div class="shelf">${actions.map(([name, key]) => `<button type="button" class="tile" data-act="${key}">${tile('', name)}</button>`).join('')}</div>`;
$('panel-actions').onclick = e => { const key = e.target.closest('[data-act]')?.dataset.act; if (key) { perform(false); pet?.act(key); } };

// The same round as the Showcase of the Windows app.
const round = ['walk', 'pawBoth', 'roll', 'backflip', 'waveHello', 'victoryDance', 'heroHover', 'sleep'];
let turn;
function perform(on) {
  clearInterval(turn);
  $('show').setAttribute('aria-pressed', on);
  $('show').textContent = on ? 'Dừng trình diễn' : 'Trình diễn';
  if (!on) return;
  let at = 0;
  const next = () => pet?.act(round[at++ % round.length]);
  next();
  turn = setInterval(next, 2400);
}
$('show').onclick = () => perform($('show').getAttribute('aria-pressed') !== 'true');

// A right click on the ball puts it away too, so the button asks how things are.
$('yarn').onclick = () => { if (pet?.yarn) pet.putYarnAway(); else pet?.throwYarn(); };
setInterval(() => { $('yarn').textContent = pet?.yarn ? 'Cất bóng len' : 'Ném bóng len'; }, 300);

/* Reactions */
const toggle = (attributes, name, text) => `<label class="switch"><b>${name}</b><small>${text}</small><input type="checkbox" role="switch" checked ${attributes}></label>`;
$('panel-reactions').innerHTML = `<div class="switches">${reactions.map(([name, text], i) => toggle(`data-bit="${i}"`, name, text)).join('')}
  ${toggle('data-option="music"', 'Nhún theo nhạc', 'Mở nhạc hoặc video trên trang, hay bấm Nhạc thử.')}</div>
  <div class="tools"><button type="button" class="plain" id="tune" aria-pressed="false">Nhạc thử</button></div>`;
$('panel-reactions').onchange = e => change(e.target.dataset.option ? { music: e.target.checked ? 'on' : 'off' } : { reactions: [...document.querySelectorAll('[data-bit]')].reduce((mask, box) => mask | box.checked << box.dataset.bit, 0) });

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
$('tune').onclick = () => {
  tune ??= compose();
  if (tune.paused) tune.play(); else tune.pause();
  $('tune').setAttribute('aria-pressed', !tune.paused);
  $('tune').textContent = tune.paused ? 'Nhạc thử' : 'Tắt nhạc';
};

/* Keeping off the text */
const segments = (name, title, values, current) => `<fieldset><legend>${title}</legend><div class="segments">${values.map(([value, text]) =>
  `<label><input type="radio" name="${name}" value="${value}"${value === current ? ' checked' : ''}>${text}</label>`).join('')}</div></fieldset>`;
$('panel-text').innerHTML = `<div class="switches">
  ${toggle('data-option="avoidText"', 'Tránh che chữ', 'Đặt chuột lên một dòng: bé lùi khỏi dòng đó. Bôi đen: bé đứng yên.')}
  ${toggle('data-option="findSpace"', 'Đứng vào chỗ trống', 'Dừng chuột giữa đoạn văn: bé tìm khoảng trống gần nhất để đứng.')}
  ${toggle('data-option="keyboard"', 'Gõ bàn phím theo bạn', 'Gõ vào ô bên cạnh. Ô mật khẩu thì bé không hiện chữ.')}
  <div class="fields">${segments('sample', 'Trang mẫu', [['article', 'Bài viết'], ['code', 'Mã nguồn'], ['table', 'Bảng tính']], 'article')}</div>
  ${toggle('id="see"', 'Hiện vùng bé nhìn thấy', 'Khung xanh là những chỗ bé coi là chữ hoặc hình và tránh đứng lên.').replace(' checked', '')}
</div>`;
$('panel-text').onchange = e => {
  if (e.target.dataset.option) change({ [e.target.dataset.option]: e.target.checked ? 'on' : 'off' });
  else if (e.target.name === 'sample') for (const sheet of document.querySelectorAll('[data-sample]')) sheet.hidden = sheet.dataset.sample !== e.target.value;
  watch();
};
const seen = document.createElement('div');
seen.id = 'seen';
seen.dataset.petIgnore = '';
let watching;
function watch() {
  clearInterval(watching);
  const on = tab === 'text' && $('see').checked;
  if (!on) return seen.remove();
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
const colours = [['fur', 'Lông', '#f48c45'], ['mark', 'Vân', '#5b4a42'], ['eye', 'Mắt', '#2ab8ff']];
$('panel-look').innerHTML = `<div class="fields">${look.map(([name, title, values]) => segments(name, title, values, chosen[name])).join('')}
  <fieldset><legend>Màu riêng</legend><div class="colours">${colours.map(([name, text, value]) => `<label><input type="color" name="${name}" value="${value}">${text}</label>`).join('')}
    <button type="button" class="plain" id="original">Về màu gốc</button></div></fieldset>
  ${lists.map(([name, title, values]) => `<label class="pick">${title}<select name="${name}">${values.map(([value, text]) => `<option value="${value}">${text}</option>`).join('')}</select></label>`).join('')}
  <fieldset><legend>Thói quen</legend><div class="colours">${[['sleep', 'Tự ngủ khi rảnh', true], ['clearance', 'Tránh che điểm bấm'], ['glasses', 'Đeo kính'], ['bones', 'Hiện khung xương']].map(([name, text, on]) => `<label><input type="checkbox" data-option="${name}"${on ? ' checked' : ''}>${text}</label>`).join('')}</div></fieldset>
</div>`;
$('panel-look').oninput = e => {
  if (e.target.dataset.option) return change({ [e.target.dataset.option]: e.target.checked ? 'on' : 'off' });
  if (!e.target.name) return;
  change({ [e.target.name]: e.target.value });
  if (['variant', 'shading', 'outline', 'fur', 'mark', 'eye'].includes(e.target.name)) stale = true;
};
$('original').onclick = () => { change({ fur: 'auto', mark: 'auto', eye: 'auto' }); stale = true; };

$('sound').onclick = () => {
  const on = $('sound').getAttribute('aria-pressed') !== 'true';
  $('sound').setAttribute('aria-pressed', on);
  change({ volume: on ? 70 : 0 });
};

/* Tags */
if (!framed) {
  $('panel-embed').innerHTML = `<div class="codes">
    <section><h2>Thú cưng chạy trên cả trang</h2><p>Dán vào trước &lt;/body&gt;. Thẻ này theo đúng những gì bạn đã chọn ở các mục khác.</p><pre></pre><button type="button" class="plain">Sao chép</button> <span role="status"></span></section>
    <section><h2>Cả bảng chơi thử này</h2><p>Dán vào chỗ muốn hiện khung. Mục Nhúng tự ẩn khi trang nằm trong khung.</p><pre></pre><button type="button" class="plain">Sao chép</button> <span role="status"></span></section>
  </div>`;
  $('panel-embed').onclick = async e => {
    if (e.target.localName !== 'button') return;
    const code = e.target.parentNode.querySelector('pre'), said = e.target.nextElementSibling;
    try { await navigator.clipboard.writeText(code.textContent); said.textContent = 'Đã sao chép.'; } catch {
      getSelection().selectAllChildren(code);
      said.textContent = 'Nhấn Ctrl+C để sao chép đoạn đang được chọn.';
    }
  };
}
function writeTags() {
  if (framed) return;
  const [tag, frame] = document.querySelectorAll('#panel-embed pre'), folder = new URL('.', location).pathname;
  const dashed = name => name.replace(/[A-Z]/g, c => '-' + c.toLowerCase());
  const extra = Object.keys(plain).filter(name => String(chosen[name]) !== String(plain[name])).map(name => ` data-${dashed(name)}="${chosen[name]}"`).join('');
  tag.textContent = `<script src="${folder}pet.js" data-pet="${chosen.pet}" data-scale="${chosen.scale}"${extra} async><\/script>`;
  frame.textContent = `<iframe src="${folder}?pet=${chosen.pet}" title="Chơi thử MyCursorPet" style="width:100%;height:760px;border:0" allow="autoplay; clipboard-write" loading="lazy"></iframe>`;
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
    : actions.map(([, action, seconds]) => [document.querySelector(`[data-act=${action}] canvas`), { action, seconds }]);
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

dress();
writeTags();
open(tabs.some(([id]) => id === query.get('tab')) ? query.get('tab') : 'pets');
