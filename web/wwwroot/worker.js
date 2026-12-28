import { dotnet } from './_framework/dotnet.js';

// Opcodes must match `Op` in Drawing.cs.
const rgba = (rgb, a) => `rgba(${rgb >> 16},${(rgb >> 8) & 255},${rgb & 255},${a})`;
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
    g.stroke(); return 5;
  },
  g => g.clip(),
  (g, d, i) => {
    g.font = `bold ${d[i + 1]}px Arial, sans-serif`; g.fillStyle = rgba(d[i + 4], d[i + 5]);
    g.fillText(String.fromCharCode(d[i]), d[i + 2], d[i + 3]); return 6;
  },
];

let canvas, g, image, out;

// The core writes premultiplied BGRA; ImageData wants straight RGBA.
function convert(src) {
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

async function start() {
  const runtime = await dotnet.create();
  const exports = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
  const pet = new URL(self.location).searchParams.get('pet');
  const valid = exports.WebPet.Select(pet);
  if (valid) throw new Error(`data-pet="${pet}" không hợp lệ. Dùng một trong các giá trị: ${valid}`);

  self.onmessage = ({ data: q }) => {
    const at = exports.WebPet.Frame(q.time, q.dt, q.x, q.y, q.width, q.height, q.scale, q.dpr, q.press, q.scroll, q.grab);
    // WebAssembly memory can move when it grows, so views are taken after every call.
    const { buffer } = runtime.localHeapViewU8();
    const [left, top, side, pixels, commands, count, rest] = new Float64Array(buffer, at, 7);
    if (canvas?.width !== side) {
      canvas = new OffscreenCanvas(side, side);
      g = canvas.getContext('2d');
      image = g.createImageData(side, side);
      out = new Uint32Array(image.data.buffer);
    }
    convert(new Uint32Array(buffer, pixels, side * side));
    g.putImageData(image, 0, 0);
    const d = new Float64Array(buffer, commands, count);
    for (let i = 0; i < count;) { const op = d[i++]; i += replay[op](g, d, i) ?? 0; }
    const bitmap = canvas.transferToImageBitmap();
    self.postMessage({ bitmap, left, top, side, rest }, [bitmap]);
  };
  self.postMessage({ ready: true });
}

start().catch(e => self.postMessage({ error: e.message }));
