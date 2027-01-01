// Loaded with the ?v= this file was asked for: every other file of the core has its own fingerprint in its name.
const { dotnet } = await import('./_framework/dotnet.js' + self.location.search);

// A phone that changes networks can leave a request without an answer for minutes. It is asked again after a while.
async function insist(address, integrity) {
  for (let left = 3; ; left--) {
    const given = new AbortController(), timer = setTimeout(() => given.abort(), 10000);
    try {
      const answer = await fetch(address, { signal: given.signal, integrity, cache: left === 3 ? 'default' : 'reload', credentials: 'same-origin' });
      if (answer.ok || !left) return answer;
    } catch (e) { if (!left) throw new Error(`không tải được ${address.replace(/.*\//, '')}.`); } finally { clearTimeout(timer); }
  }
}

// Opcodes must match `Op` in Drawing.cs.
const rgba = (rgb, a) => `rgba(${rgb >> 16},${(rgb >> 8) & 255},${rgb & 255},${a})`;
const family = '"Segoe UI", system-ui, Arial, sans-serif';
const gradient = (g, fill, d, i) => { fill.addColorStop(0, rgba(d[i], d[i + 1])); fill.addColorStop(1, rgba(d[i + 2], d[i + 3])); g.fillStyle = fill; g.fill(); };
const replay = [
  g => g.save(),
  g => g.restore(),
  (g, d, i) => { g.transform(d[i], d[i + 1], d[i + 2], d[i + 3], d[i + 4], d[i + 5]); return 6; },
  g => g.setTransform(1, 0, 0, 1, 0, 0),
  g => g.beginPath(),
  (g, d, i) => { g.moveTo(d[i], d[i + 1]); return 2; },
  (g, d, i) => { g.lineTo(d[i], d[i + 1]); return 2; },
  (g, d, i) => { g.bezierCurveTo(d[i], d[i + 1], d[i + 2], d[i + 3], d[i + 4], d[i + 5]); return 6; },
  (g, d, i) => { g.ellipse(d[i], d[i + 1], d[i + 2], d[i + 3], 0, d[i + 4], d[i + 5]); return 6; },
  g => g.closePath(),
  (g, d, i) => { g.fillStyle = rgba(d[i], d[i + 1]); g.fill(); return 2; },
  (g, d, i) => {
    g.strokeStyle = rgba(d[i], d[i + 1]); g.lineWidth = d[i + 2];
    g.lineCap = d[i + 3] ? 'round' : 'butt'; g.lineJoin = d[i + 4] ? 'round' : 'miter';
    g.stroke(); g.setLineDash([]); return 5;
  },
  g => g.clip(),
  (g, d, i) => {
    g.font = `bold ${d[i + 1]}px ${family}`; g.textAlign = 'left'; g.textBaseline = 'alphabetic'; g.fillStyle = rgba(d[i + 4], d[i + 5]);
    g.fillText(String.fromCharCode(d[i]), d[i + 2], d[i + 3]); return 6;
  },
  (g, d, i) => {
    const [size, x, y, width, rgb, a, length] = d.subarray(i, i + 7);
    const lines = [''], text = String.fromCharCode(...d.subarray(i + 7, i + 7 + length));
    g.font = `bold ${size}px ${family}`; g.textAlign = 'center'; g.textBaseline = 'middle'; g.fillStyle = rgba(rgb, a);
    for (const word of width ? text.split(' ') : [text]) {
      const longer = (lines.at(-1) + ' ' + word).trim();
      if (lines.at(-1) && g.measureText(longer).width > width) lines.push(word); else lines[lines.length - 1] = longer;
    }
    lines.forEach((line, k) => g.fillText(line, x, y + (k - (lines.length - 1) / 2) * size * 1.25));
    return 7 + length;
  },
  (g, d, i) => { gradient(g, g.createLinearGradient(d[i], d[i + 1], d[i + 2], d[i + 3]), d, i + 4); return 8; },
  (g, d, i) => { gradient(g, g.createRadialGradient(d[i], d[i + 1], 0, d[i], d[i + 1], d[i + 2]), d, i + 3); return 7; },
  (g, d, i) => { g.setLineDash([d[i], d[i + 1]]); return 2; },
];
function draw(g, d, from, to) { for (let i = from; i < to;) { const op = d[i++]; i += replay[op](g, d, i) ?? 0; } }

// The core writes premultiplied BGRA; ImageData wants straight RGBA.
function convert(src, out) {
  for (let i = 0; i < src.length; i++) {
    const c = src[i], a = c >>> 24;
    if (a === 0) { out[i] = 0; continue; }
    let r = (c >> 16) & 255, gr = (c >> 8) & 255, b = c & 255;
    if (a !== 255) {
      const k = 255 / a;
      r = Math.min(255, r * k + .5) | 0; gr = Math.min(255, gr * k + .5) | 0; b = Math.min(255, b * k + .5) | 0;
    }
    out[i] = (a << 24) | (b << 16) | (gr << 8) | r;
  }
}

// A drawing surface: pixels of the core with commands under and over them.
class Surface {
  constructor(width, height) {
    this.width = width; this.height = height;
    this.canvas = new OffscreenCanvas(width, height);
    this.g = this.canvas.getContext('2d');
  }
  render(buffer, pixels, commands, count, under) {
    const { g, width, height } = this;
    g.setTransform(1, 0, 0, 1, 0, 0);
    const d = new Float64Array(buffer, commands, count);
    if (pixels) {
      this.image ??= g.createImageData(width, height);
      convert(new Uint32Array(buffer, pixels, width * height), new Uint32Array(this.image.data.buffer));
      if (under) {
        draw(g, d, 0, under);
        this.pixels ??= new OffscreenCanvas(width, height);
        this.pixels.getContext('2d').putImageData(this.image, 0, 0);
        g.setTransform(1, 0, 0, 1, 0, 0);
        g.drawImage(this.pixels, 0, 0);
      } else g.putImageData(this.image, 0, 0);
    }
    g.save();
    draw(g, d, under, count);
    g.restore();
  }
}

// The order is that of `Configure` in WebPet.cs.
const packOptions = o => [
  o.scale, o.squad, o.power, o.cursor, o.toy, o.reactions, o.avoidText, o.findSpace, o.keyboard, o.sleep, o.clearance, o.glasses, o.bones,
  o.theme, o.volume > 0, o.shading, o.outline, o.fur ?? -1, o.eye ?? -1, o.variant, o.mark ?? -1,
  o.language, o.marker ?? -1, o.markerSize, o.eyeRest, o.hydration,
].map(Number);

const layers = ['laser', 'squad2', 'squad1', 'pet', 'yarn'];
const drawnOnly = new Set(['laser', 'yarn']); // no pixels, only commands

async function start() {
  const runtime = await dotnet.withResourceLoader((type, name, address, integrity) => type === 'assembly' || type === 'dotnetwasm' ? insist(address, integrity) : undefined).create();
  const ruler = new OffscreenCanvas(1, 1).getContext('2d');
  runtime.setModuleImports('host', { measure: (text, size) => { ruler.font = `bold ${size}px ${family}`; return ruler.measureText(text).width; } });
  const { WebPet } = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
  WebPet.Start();
  // WebAssembly memory can move when it grows, so views are taken after every call.
  const memory = () => runtime.localHeapViewU8().buffer;
  const surfaces = {};
  let petKey, step = 0;

  const messages = {
    options({ options }) {
      if (options.pet !== petKey) {
        const valid = WebPet.Select(options.pet);
        if (valid) throw new Error(`data-pet="${options.pet}" không hợp lệ. Dùng một trong các giá trị: ${valid}`);
        petKey = options.pet;
      }
      WebPet.Configure(packOptions(options));
    },
    act({ name }) { WebPet.Act(name); },
    say({ text, seconds }) { WebPet.Say(text, seconds); },
    key({ scan, text }) { WebPet.Type(scan, text ?? ''); },
    yarn({ what }) { WebPet.Yarn(what); },
    page({ boxes }) { WebPet.Page(boxes); },
    frame({ input }) {
      const at = WebPet.Frame(input), buffer = memory();
      const r = new Float64Array(buffer, at, 8 + layers.length * 12), out = { rest: r[0], look: !!r[1], layers: {} }, transfer = [];
      for (let k = 0; k < layers.length; k++) {
        const [shown, changed, left, top, w, h, pixels, commands, count, under] = r.subarray(8 + k * 12, 20 + k * 12), name = layers[k];
        if (!shown) { out.layers[name] = null; continue; }
        const layer = out.layers[name] = { left, top, width: w, height: h };
        if (!changed) continue;
        let s = surfaces[name];
        if (s?.width !== w || s.height !== h) s = surfaces[name] = new Surface(w, h);
        s.render(buffer, drawnOnly.has(name) ? 0 : pixels, commands, count, under);
        layer.bitmap = s.canvas.transferToImageBitmap();
        transfer.push(layer.bitmap);
      }
      if (r[3]) transfer.push((out.sparks = new Float32Array(buffer, r[4], r[3] * 12).slice()).buffer);
      if (r[2] || step++ === 0) [out.state, out.sounds] = WebPet.Report().split('|');
      self.postMessage({ frame: out }, transfer);
    },
    portrait({ id, pet, action, seconds, side, zoom }) {
      const at = WebPet.Portrait(pet ?? '', action ?? '', seconds ?? 0, side, zoom), buffer = memory();
      const [pixels, commands, count, under] = new Float64Array(buffer, at, 4), s = new Surface(side, side);
      s.render(buffer, pixels, commands, count, under);
      const bitmap = s.canvas.transferToImageBitmap();
      self.postMessage({ answer: id, value: bitmap }, [bitmap]);
    },
    async pointer({ id, kind, role, step, side }) {
      const at = WebPet.Pointer(kind, role, step, side), buffer = memory();
      const [commands, count, x, y] = new Float64Array(buffer, at, 4), s = new Surface(side, side), edge = new OffscreenCanvas(side, side), g = edge.getContext('2d');
      s.render(buffer, 0, commands, count, 0);
      // A thin white rim, so that a dark pointer shows on a dark page.
      g.filter = 'brightness(0) invert(1)';
      for (const [dx, dy] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) g.drawImage(s.canvas, dx, dy);
      g.filter = 'none';
      g.drawImage(s.canvas, 0, 0);
      const url = new FileReaderSync().readAsDataURL(await edge.convertToBlob());
      self.postMessage({ answer: id, value: { url, x, y } });
    },
    pets({ id }) { self.postMessage({ answer: id, value: WebPet.Pets() }); },
    packError({ id, code }) { self.postMessage({ answer: id, value: WebPet.PackError(code) }); },
    focus({ id, toggle }) { self.postMessage({ answer: id, value: WebPet.Focus(toggle) }); },
    footstep({ id, name }) {
      const bytes = WebPet.Footstep(name);
      self.postMessage({ answer: id, value: bytes.buffer }, [bytes.buffer]);
    },
  };
  self.onmessage = async ({ data }) => {
    try { await messages[data.type](data); } catch (e) { self.postMessage({ error: e.message }); }
  };
  self.postMessage({ ready: true });
}

start().catch(e => self.postMessage({ error: e.message }));
