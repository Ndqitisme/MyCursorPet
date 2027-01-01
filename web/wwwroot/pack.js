// .petpack files, the same as those of the Windows app (src/PetPack.cs): a zip with manifest.txt and, if the pack has
// pointers of its own, a picture for each. Loaded by pet.js when a pack or a picture for the pointer is opened.

const limits = { zip: 10 << 20, manifest: 64 << 10, lines: 200, cursor: 4 << 20, cursors: 8 << 20 };
const formats = ['mycursorpet-pack-v1', 'mycursorpet-pack-v2'];
const kinds = ['ani', 'gif', 'cur', 'ico', 'png'];
// The pointers a pack can hold, by their names in the file and in CSS.
const roles = { normal: 'default', appstarting: 'progress', wait: 'wait', hand: 'pointer', ibeam: 'text', sizeall: 'move' };
const scales = [.46, .7, 1.06, 1.42, 1.78];

// The numbers are those of PackErr in PetPack.cs, which has the words in every language.
class PackError extends Error { constructor(code) { super('.petpack ' + code); this.code = code; } }

/* The zip */
function entries(bytes) {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.length), found = new Map();
  let end = bytes.length - 22;
  while (end >= 0 && view.getUint32(end, true) !== 0x06054b50) end--;
  if (end < 0) throw new PackError(5);
  for (let i = view.getUint16(end + 10, true), at = view.getUint32(end + 16, true); i > 0; i--) {
    if (view.getUint32(at, true) !== 0x02014b50) throw new PackError(5);
    const length = view.getUint16(at + 28, true), start = view.getUint32(at + 42, true);
    const data = start + 30 + view.getUint16(start + 26, true) + view.getUint16(start + 28, true);
    found.set(new TextDecoder().decode(bytes.subarray(at + 46, at + 46 + length)), { method: view.getUint16(at + 10, true), data: bytes.subarray(data, data + view.getUint32(at + 20, true)) });
    at += 46 + length + view.getUint16(at + 30, true) + view.getUint16(at + 32, true);
  }
  return found;
}

// What an entry unpacks to is counted while it is read: a small file can claim to hold gigabytes.
async function unpack({ method, data }, most) {
  if (method !== 0 && method !== 8) throw new PackError(5);
  const reader = (method ? new Blob([data]).stream().pipeThrough(new DecompressionStream('deflate-raw')) : new Blob([data]).stream()).getReader(), parts = [];
  for (let size = 0; ;) {
    const { done, value } = await reader.read();
    if (done) return new Uint8Array(await new Blob(parts).arrayBuffer());
    size += value.length;
    if (size > most) { reader.cancel(); throw new PackError(5); }
    parts.push(value);
  }
}

function crc(bytes) {
  let c = -1;
  for (const b of bytes) { c ^= b; for (let k = 0; k < 8; k++) c = c >>> 1 ^ (c & 1 ? 0xedb88320 : 0); }
  return ~c >>> 0;
}

function zip(files) {
  const parts = [], index = [];
  let at = 0;
  for (const [name, data] of files) {
    const label = new TextEncoder().encode(name), sum = crc(data);
    const head = (signature, extra) => {
      const h = new DataView(new ArrayBuffer(extra ? 46 : 30)), o = extra ? 2 : 0;
      h.setUint32(0, signature, true);
      if (extra) { h.setUint16(4, 20, true); h.setUint32(42, at, true); }
      h.setUint16(4 + o, 20, true); h.setUint16(6 + o, 0x800, true); h.setUint16(12 + o, 0x21, true); // UTF-8 names; 1 January 1980
      h.setUint32(14 + o, sum, true); h.setUint32(18 + o, data.length, true); h.setUint32(22 + o, data.length, true); h.setUint16(26 + o, label.length, true);
      return h;
    };
    index.push(head(0x02014b50, true), label);
    parts.push(head(0x04034b50), label, data);
    at += 30 + label.length + data.length;
  }
  const end = new DataView(new ArrayBuffer(22)), size = index.reduce((n, p) => n + p.byteLength, 0);
  end.setUint32(0, 0x06054b50, true); end.setUint16(8, files.length, true); end.setUint16(10, files.length, true); end.setUint32(12, size, true); end.setUint32(16, at, true);
  return new Blob([...parts, ...index, end], { type: 'application/zip' });
}

/* The manifest. `pets` holds the keys of the pets by number, empty for one that is not on the web. */
const line = text => String(text ?? '').replace(/[\r\n]/g, '').trim().slice(0, 64);

export async function readPack(blob, pets) {
  if (blob.size > limits.zip) throw new PackError(2);
  let files;
  try { files = entries(new Uint8Array(await blob.arrayBuffer())); } catch { throw new PackError(5); }
  if (!files.has('manifest.txt')) throw new PackError(3);
  const lines = new TextDecoder().decode(await unpack(files.get('manifest.txt'), limits.manifest)).split(/\r?\n/);
  if (lines.length > limits.lines) throw new PackError(5);
  const given = {};
  for (const l of lines) { const at = l.indexOf('='); if (at > 0) given[l.slice(0, at).trim()] = l.slice(at + 1).trim(); }
  if (!formats.includes(given.format)) throw new PackError(4);

  const number = (name, least, most, otherwise) => { const n = /^-?\d+$/.test(given[name] ?? '') ? +given[name] : NaN; return n >= least && n <= most ? n : otherwise; };
  const colour = name => { const n = number(name, -1, 0xffffff, -1); return n < 0 ? 'auto' : '#' + n.toString(16).padStart(6, '0'); };
  const pet = pets[number('coat', 0, pets.length - 1, pets.indexOf('solalion'))];
  let reactions = number('reactionMask', 0, 511, 511);
  // Before footsteps came along there were eight reactions.
  if (!('coatVariant' in given) && !('markRgb' in given) && reactions > 0 && reactions < 256) reactions |= 256;
  const options = {
    ...(pet && { pet }), scale: scales[number('size', 0, 4, 2)], power: number('power', 0, 13, 0), toy: number('idleToy', 0, 5, 1), theme: number('theme', 0, 2, 0),
    cursor: number('cursorToy', 0, 13, 8), cursorPack: given.fullCursorPack !== '0', glasses: given.glasses === '1', shading: number('shading', 0, 2, 0), outline: number('outline', 0, 3, 0),
    fur: colour('furRgb'), eye: colour('eyeRgb'), mark: colour('markRgb'), variant: number('coatVariant', 0, 2, 0), reactions,
    marker: colour('markerRgb'), markerSize: number('markerSize', 0, 2, 1), clearance: given.safeClearance === '1',
  };

  const cursors = {};
  let left = limits.cursors;
  for (const name in roles) {
    const file = kinds.map(kind => [kind, files.get((name === 'normal' ? 'cursor' : 'cursor_' + name) + '.' + kind)]).find(([, entry]) => entry);
    if (!file) continue;
    const data = await unpack(file[1], Math.min(limits.cursor, left)), hot = /^(\d+),(\d+)$/.exec(given['cursorHot.' + name] ?? '');
    left -= data.length;
    if (kindOf(data) !== file[0]) continue;
    cursors[roles[name]] = { data, kind: file[0], hot: hot && +hot[1] <= 1000 && +hot[2] <= 1000 ? [+hot[1], +hot[2]] : null };
  }
  if (options.cursor === 7 && !cursors.default) options.cursor = 8;
  return { name: line(given.name) || 'MyCursorPet Pack', author: line(given.author) || 'Community', options, cursors, kept: !pet };
}

export function writePack({ name, author }, o, cursors, pets) {
  const nearest = scales.reduce((best, s, i) => Math.abs(s - o.scale) < Math.abs(scales[best] - o.scale) ? i : best, 0);
  const manifest = {
    format: formats[1], name: line(name) || 'MyCursorPet Pack', author: line(author) || 'Community', coat: pets.indexOf(o.pet), size: nearest, power: o.power, idleToy: o.toy, theme: o.theme,
    cursorToy: o.cursor, glasses: +o.glasses, fullCursorPack: +o.cursorPack, shading: o.shading, outline: o.outline, furRgb: o.fur ?? -1, eyeRgb: o.eye ?? -1, coatVariant: o.variant,
    markRgb: o.mark ?? -1, reactionMask: o.reactions, markerRgb: o.marker ?? -1, markerSize: o.markerSize, safeClearance: +o.clearance,
  };
  const files = [];
  if (o.cursor === 7) for (const name in roles) {
    const cursor = cursors[roles[name]];
    if (!cursor) continue;
    if (cursor.hot) manifest['cursorHot.' + name] = cursor.hot.join();
    files.push([(name === 'normal' ? 'cursor' : 'cursor_' + name) + '.' + cursor.kind, cursor.data]);
  }
  return zip([['manifest.txt', new TextEncoder().encode(Object.entries(manifest).map(([k, v]) => `${k}=${v}\r\n`).join(''))], ...files]);
}

/* Pictures for the pointer */
export function kindOf(b) {
  const word = (at, length) => String.fromCharCode(...b.subarray(at, at + length));
  return b.length < 8 ? null : word(1, 3) === 'PNG' && b[0] === 0x89 ? 'png' : /^GIF8[79]a/.test(word(0, 6)) ? 'gif' : word(0, 4) === 'RIFF' && word(8, 4) === 'ACON' ? 'ani'
    : b[0] === 0 && b[1] === 0 && b[3] === 0 ? { 1: 'ico', 2: 'cur' }[b[2]] ?? null : null;
}

export async function readCursor(blob) {
  if (blob.size > limits.cursor) throw new RangeError('tệp con trỏ lớn hơn 4 MB.');
  const data = new Uint8Array(await blob.arrayBuffer()), kind = kindOf(data);
  if (!kind) throw new TypeError('không phải tệp .png, .gif, .cur, .ico hay .ani.');
  return { data, kind, hot: null };
}

// A picture of a .cur or .ico file, and the hotspot written in it as a share of its size.
async function still(bytes) {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.length);
  const image = await createImageBitmap(new Blob([bytes], { type: 'image/x-icon' }));
  return { image, hot: bytes[2] === 2 ? [view.getUint16(10, true) / (bytes[6] || 256), view.getUint16(12, true) / (bytes[7] || 256)] : null };
}

function animated(bytes) {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.length), icons = [];
  let rate = 6, rates, order;
  const walk = (at, end) => {
    while (at + 8 <= end) {
      const name = String.fromCharCode(...bytes.subarray(at, at + 4)), size = view.getUint32(at + 4, true), from = at + 8, list = () => Array.from({ length: size >> 2 }, (_, i) => view.getUint32(from + i * 4, true));
      if (name === 'LIST') walk(from + 4, Math.min(end, from + size));
      else if (name === 'anih') rate = view.getUint32(from + 28, true) || rate;
      else if (name === 'rate') rates = list();
      else if (name === 'seq ') order = list();
      else if (name === 'icon') icons.push(bytes.subarray(from, from + size));
      at = from + size + (size & 1);
    }
  };
  walk(12, bytes.length);
  return (order ?? icons.map((_, i) => i)).slice(0, 120).map((icon, i) => ({ icon: icons[icon], wait: (rates?.[i] || rate) * 1000 / 60 }));
}

// Returns the pictures as cursors for CSS, and how long each one stays, in milliseconds.
export async function dress({ data, kind, hot }, side) {
  const canvas = new OffscreenCanvas(side, side), g = canvas.getContext('2d', { willReadFrequently: true });
  let spot = hot?.map(v => v / 1000);
  const frames = [];
  const add = async (image, wait) => {
    const k = side / Math.max(image.width, image.height);
    g.clearRect(0, 0, side, side);
    g.drawImage(image, 0, 0, image.width * k, image.height * k);
    spot ??= corner(g.getImageData(0, 0, side, side).data, side);
    const picture = { url: await url(await canvas.convertToBlob()), x: spot[0] * side, y: spot[1] * side };
    frames.push({ ...picture, css: css(picture.url, picture.x, picture.y), wait });
  };
  if (kind === 'ani') {
    const known = new Map();
    for (const { icon, wait } of animated(data)) {
      if (!known.has(icon)) known.set(icon, await still(icon));
      spot ??= known.get(icon).hot;
      await add(known.get(icon).image, wait);
    }
  } else if (kind === 'cur' || kind === 'ico') {
    const { image, hot } = await still(data);
    spot ??= hot;
    await add(image, 0);
  } else if (kind === 'gif' && self.ImageDecoder) {
    const decoder = new ImageDecoder({ data, type: 'image/gif' });
    await decoder.tracks.ready;
    for (let i = 0; i < Math.min(60, decoder.tracks.selectedTrack.frameCount); i++) {
      const { image } = await decoder.decode({ frameIndex: i });
      await add(await createImageBitmap(image), (image.duration ?? 100000) / 1000);
      image.close();
    }
  } else await add(await createImageBitmap(new Blob([data])), 0);
  if (!frames.length) throw new TypeError('tệp con trỏ không có hình nào.');
  return frames;
}

const url = blob => new Promise(done => { const reader = new FileReader(); reader.onload = () => done(reader.result); reader.readAsDataURL(blob); });

// The pictures have two pixels to one of the page.
export function css(address, x, y) {
  const set = `image-set(url("${address}") 2x) ${Math.round(x / 2)} ${Math.round(y / 2)}, auto`;
  return CSS.supports('cursor', set) ? set : '-webkit-' + set;
}

// As in Windows, the tip is the solid pixel nearest to the top left corner.
function corner(pixels, side) {
  let best = Infinity, spot = [.5, .5];
  for (let y = 0; y < side; y++) for (let x = 0; x < side && x + y < best; x++) if (pixels[(y * side + x) * 4 + 3] > 140) { best = x + y; spot = [x / side, y / side]; }
  return spot;
}
