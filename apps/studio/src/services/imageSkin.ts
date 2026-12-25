/**
 * Builds a complete .petpack from one still picture (photo, logo, emoji).
 * The picture is squashed, tilted and lifted for each of the 17 states; sounds, toy and labels come from the bundled "muc" pack.
 */
import type { ActClip, ActId, AtlasFrameRect, SkinManifest, SkinState } from '@mycursorpet/web';
import { makeZip } from './zipWriter';

const TEMPLATE_URL = '/skins/muc';
const FRAME = 192;
const BASELINE = 168;
const SPRITE = 112;
const OUTLINE = 3;
const WORK = 288;
const ATLAS_WIDTH = 1536;
const PAD = 4;

/** Offsets from the picture standing on the ground: lift in frame pixels, rot in degrees about its middle, scale x / y. */
interface Pose {
  lift?: number;
  rot?: number;
  sx?: number;
  sy?: number;
}
interface Motion {
  frames: number;
  secs: number;
  pose: (p: number) => Pose;
}

const wave = (p: number, turns = 1): number => Math.sin(2 * Math.PI * turns * p);
const bump = (p: number): number => Math.sin(Math.PI * p);
/** A flat picture turning about its upright axis; never thinner than a card. */
const turn = (p: number, turns: number): number => {
  const c = Math.cos(2 * Math.PI * turns * p);
  return Math.abs(c) < 0.12 ? 0.12 * (c < 0 ? -1 : 1) : c;
};

const STATE_MOTIONS: Record<SkinState, Motion> = {
  idle: { frames: 10, secs: 1.6, pose: (p) => ({ sy: 1 + 0.025 * wave(p), sx: 1 - 0.015 * wave(p) }) },
  walk: { frames: 10, secs: 0.6, pose: (p) => ({ rot: 7 * wave(p), lift: 6 * Math.abs(wave(p)) }) },
  run: { frames: 8, secs: 0.4, pose: (p) => ({ rot: 11 * wave(p), lift: 13 * Math.abs(wave(p)), sy: 1 + 0.06 * Math.abs(wave(p)) }) },
  sit: { frames: 10, secs: 1.8, pose: (p) => ({ sy: 0.93 + 0.02 * wave(p), sx: 1.04 - 0.01 * wave(p) }) },
  loading: { frames: 12, secs: 1.2, pose: (p) => ({ rot: 13 * wave(p) }) },
  lie_down: { frames: 10, secs: 2, pose: (p) => ({ sy: 0.74 + 0.02 * wave(p), sx: 1.13 }) },
  sleep: { frames: 10, secs: 2.4, pose: (p) => ({ sy: 0.66 + 0.035 * wave(p), sx: 1.17 - 0.015 * wave(p) }) },
  wake_up: { frames: 12, secs: 0.55, pose: (p) => ({ sy: 0.66 + 0.34 * p + 0.14 * bump(p), sx: 1.17 - 0.17 * p - 0.08 * bump(p) }) },
  stretch: { frames: 14, secs: 0.8, pose: (p) => ({ sx: 1 + 0.22 * bump(p), sy: 1 - 0.2 * bump(p) }) },
  left_paw: { frames: 10, secs: 0.35, pose: (p) => ({ rot: -18 * bump(p), lift: 4 * bump(p) }) },
  right_paw: { frames: 10, secs: 0.35, pose: (p) => ({ rot: 18 * bump(p), lift: 4 * bump(p) }) },
  both_paws: { frames: 12, secs: 0.55, pose: (p) => ({ lift: 20 * bump(p), sy: 1 + 0.12 * wave(p), sx: 1 - 0.08 * wave(p) }) },
  drag_toy: { frames: 10, secs: 0.6, pose: (p) => ({ rot: 5 * wave(p), lift: 3 * Math.abs(wave(p)), sy: 0.95 }) },
  // The runtime turns this one by the scroll distance
  roll: { frames: 1, secs: 1, pose: () => ({ sx: 0.86, sy: 0.86 }) },
  voice: { frames: 14, secs: 0.7, pose: (p) => ({ sy: 1 + 0.1 * Math.abs(wave(p, 1.5)), sx: 1 - 0.05 * Math.abs(wave(p, 1.5)) }) },
  purr_turn: { frames: 20, secs: 1.1, pose: (p) => ({ sx: turn(p, 1) }) },
  spin_fall: {
    frames: 24,
    secs: 1.4,
    pose: (p) => {
      if (p < 0.55) return { sx: turn(p / 0.55, 2) };
      const fall = Math.min(1, (p - 0.55) / 0.2);
      return { rot: 90 * fall * fall, sy: 1 - (fall === 1 ? 0.05 * bump((p - 0.75) / 0.25) : 0) };
    },
  },
};

const ACT_MOTIONS: Partial<Record<ActId, Motion & { spec: Partial<ActClip> }>> = {
  pet: { frames: 12, secs: 1.8, spec: { effect: 'hearts', sound: 'purr_turn' }, pose: (p) => ({ rot: 7 * wave(p), sy: 0.92 }) },
  knead: { frames: 16, secs: 2.65, spec: {}, pose: (p) => ({ rot: 6 * wave(p, 4), sy: 0.95 + 0.04 * wave(p, 8) }) },
  pounce: { frames: 8, secs: 0.62, spec: {}, pose: (p) => ({ sy: p < 0.2 ? 0.78 : 1.1 - 0.25 * Math.max(0, p - 0.6), sx: p < 0.2 ? 1.12 : 0.94 }) },
  startle: { frames: 8, secs: 0.58, spec: { sound: 'wake_up' }, pose: (p) => ({ lift: 24 * bump(p), sy: 1 + 0.18 * bump(p), sx: 1 - 0.1 * bump(p) }) },
};

/** Clips that play through and stop, so their last frame must be the end pose. */
const ONCE = new Set<string>(['wake_up', 'stretch', 'left_paw', 'right_paw', 'both_paws', 'voice', 'purr_turn', 'spin_fall', 'pounce', 'startle']);

export interface ImageSkinSource {
  /** Exactly one of the two. */
  file?: File;
  emoji?: string;
  removeBackground: boolean;
}

function canvas(w: number, h: number): [HTMLCanvasElement, CanvasRenderingContext2D] {
  const c = document.createElement('canvas');
  c.width = w;
  c.height = h;
  return [c, c.getContext('2d', { willReadFrequently: true })!];
}

function opaqueBounds(ctx: CanvasRenderingContext2D): { x: number; y: number; w: number; h: number } | null {
  const { width, height } = ctx.canvas;
  const { data } = ctx.getImageData(0, 0, width, height);
  let x0 = width, y0 = height, x1 = -1, y1 = -1;
  for (let y = 0, i = 3; y < height; y++) {
    for (let x = 0; x < width; x++, i += 4) {
      if (data[i]! < 12) continue;
      if (x < x0) x0 = x;
      if (x > x1) x1 = x;
      if (y < y0) y0 = y;
      y1 = y;
    }
  }
  return x1 < 0 ? null : { x: x0, y: y0, w: x1 - x0 + 1, h: y1 - y0 + 1 };
}

/** Clears the plain colour that touches the picture's edge. Leaves pictures that are already cut out, or have no plain edge, as they are. */
function clearPlainBackground(ctx: CanvasRenderingContext2D): void {
  const { width: w, height: h } = ctx.canvas;
  const img = ctx.getImageData(0, 0, w, h);
  const d = img.data;
  const corners = [0, w - 1, (h - 1) * w, h * w - 1];
  if (corners.some((c) => d[c * 4 + 3]! < 250)) return;
  const ref = [0, 1, 2].map((k) => corners.reduce((sum, c) => sum + d[c * 4 + k]!, 0) / 4);
  const far = (p: number): number => Math.max(...ref.map((v, k) => Math.abs(d[p * 4 + k]! - v)));
  if (corners.some((c) => far(c) > 24)) return;

  const seen = new Uint8Array(w * h);
  const queue: number[] = [];
  const visit = (p: number): void => {
    if (seen[p] || far(p) > 30) return;
    seen[p] = 1;
    queue.push(p);
  };
  for (let x = 0; x < w; x++) { visit(x); visit((h - 1) * w + x); }
  for (let y = 0; y < h; y++) { visit(y * w); visit(y * w + w - 1); }
  while (queue.length) {
    const p = queue.pop()!;
    d[p * 4 + 3] = 0;
    const x = p % w;
    if (x > 0) visit(p - 1);
    if (x < w - 1) visit(p + 1);
    if (p >= w) visit(p - w);
    if (p < (h - 1) * w) visit(p + w);
  }
  ctx.putImageData(img, 0, 0);
}

/** The cut-out picture with a white sticker edge, at most SPRITE + edge on its longer side. Null when nothing is visible. */
export async function makeSticker(source: ImageSkinSource): Promise<HTMLCanvasElement | null> {
  let [src, ctx] = canvas(384, 384);
  if (source.file) {
    const bmp = await createImageBitmap(source.file);
    const k = Math.min(1, 512 / Math.max(bmp.width, bmp.height));
    [src, ctx] = canvas(Math.max(1, Math.round(bmp.width * k)), Math.max(1, Math.round(bmp.height * k)));
    ctx.imageSmoothingQuality = 'high';
    ctx.drawImage(bmp, 0, 0, src.width, src.height);
    bmp.close();
    if (source.removeBackground) clearPlainBackground(ctx);
  } else {
    ctx.font = '230px "Segoe UI Emoji", "Apple Color Emoji", "Noto Color Emoji", sans-serif';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(source.emoji ?? '', 192, 200, 370);
  }
  const box = opaqueBounds(ctx);
  if (!box) return null;

  // Halve until close: one big canvas reduction drops thin lines
  let sx = box.x, sy = box.y, sw = box.w, sh = box.h;
  while (Math.max(sw, sh) > SPRITE * 2) {
    const [half, hctx] = canvas(Math.ceil(sw / 2), Math.ceil(sh / 2));
    hctx.drawImage(src, sx, sy, sw, sh, 0, 0, half.width, half.height);
    [src, sx, sy, sw, sh] = [half, 0, 0, half.width, half.height];
  }
  const k = SPRITE / Math.max(sw, sh);
  const w = Math.max(1, Math.round(sw * k));
  const h = Math.max(1, Math.round(sh * k));
  const [flat, fctx] = canvas(w, h);
  fctx.imageSmoothingQuality = 'high';
  fctx.drawImage(src, sx, sy, sw, sh, 0, 0, w, h);

  const [mask, mctx] = canvas(w, h);
  mctx.drawImage(flat, 0, 0);
  mctx.globalCompositeOperation = 'source-in';
  mctx.fillStyle = '#FFFFFF';
  mctx.fillRect(0, 0, w, h);

  const edge = OUTLINE + 1;
  const [out, octx] = canvas(w + 2 * edge, h + 2 * edge);
  for (let i = 0; i < 24; i++) {
    const a = (i / 24) * 2 * Math.PI;
    octx.drawImage(mask, edge + OUTLINE * Math.cos(a), edge + OUTLINE * Math.sin(a));
  }
  octx.drawImage(flat, edge, edge);
  return out;
}

function drawPose(sticker: HTMLCanvasElement, pose: Pose, shadow: boolean): HTMLCanvasElement {
  const { lift = 0, rot = 0, sx = 1, sy = 1 } = pose;
  const [work, wctx] = canvas(WORK, WORK);
  wctx.imageSmoothingQuality = 'high';
  wctx.translate(WORK / 2, WORK / 2);
  wctx.rotate((rot * Math.PI) / 180);
  wctx.scale(sx, sy);
  wctx.drawImage(sticker, -sticker.width / 2, -sticker.height / 2);
  const box = opaqueBounds(wctx)!;

  const [frame, fctx] = canvas(FRAME, FRAME);
  if (shadow) {
    fctx.fillStyle = 'rgba(15, 23, 42, 0.12)';
    fctx.beginPath();
    fctx.ellipse(FRAME / 2, BASELINE - 1, Math.max(14, box.w * 0.4) * (1 - lift / 80), 6, 0, 0, 2 * Math.PI);
    fctx.fill();
  }
  // Whatever the pose, the lowest pixel stands on the ground line
  fctx.drawImage(work, FRAME / 2 - WORK / 2, Math.round(BASELINE - lift - (box.y + box.h)));
  return frame;
}

/** Browsers that cannot write WebP return PNG bytes, which every reader still recognises by content. */
async function encode(c: HTMLCanvasElement, type: 'image/png' | 'image/webp'): Promise<Uint8Array> {
  const blob = await new Promise<Blob | null>((resolve) => c.toBlob(resolve, type, 0.92));
  if (!blob) throw new Error(`${type} encoding failed`);
  return new Uint8Array(await blob.arrayBuffer());
}

/** Trims every frame and packs them row by row. */
async function packAtlas(skinId: string, name: string, motions: Record<string, Motion>, sticker: HTMLCanvasElement): Promise<{ json: unknown; png: Uint8Array; webp: Uint8Array }> {
  const placed: { frame: HTMLCanvasElement; rect: AtlasFrameRect }[] = [];
  const frames: Record<string, { S: AtlasFrameRect[] }> = {};
  let x = PAD, y = PAD, rowH = 0;
  for (const [id, m] of Object.entries(motions)) {
    const list: AtlasFrameRect[] = [];
    for (let i = 0; i < m.frames; i++) {
      const frame = drawPose(sticker, m.pose(i / (ONCE.has(id) ? m.frames - 1 : m.frames)), id !== 'roll' && id !== 'pounce');
      const b = opaqueBounds(frame.getContext('2d')!)!;
      if (x + b.w + PAD > ATLAS_WIDTH) {
        x = PAD;
        y += rowH + PAD;
        rowH = 0;
      }
      const rect: AtlasFrameRect = { index: i, x, y, w: b.w, h: b.h, anchorX: FRAME / 2, anchorY: BASELINE, offsetX: b.x, offsetY: b.y, sourceW: FRAME, sourceH: FRAME };
      list.push(rect);
      placed.push({ frame, rect });
      x += b.w + PAD;
      rowH = Math.max(rowH, b.h);
    }
    frames[id] = { S: list };
  }
  const [sheet, ctx] = canvas(ATLAS_WIDTH, y + rowH + PAD);
  for (const { frame, rect: r } of placed) ctx.drawImage(frame, r.offsetX!, r.offsetY!, r.w, r.h, r.x, r.y, r.w, r.h);
  return {
    png: await encode(sheet, 'image/png'),
    webp: await encode(sheet, 'image/webp'),
    json: {
      schemaVersion: '1.0.0', skinId, imageWebp: `${name}.webp`, imagePng: `${name}.png`, atlasWidth: sheet.width, atlasHeight: sheet.height,
      frameWidth: FRAME, frameHeight: FRAME, baselineY: BASELINE, baselineTolerancePx: 2, paddingPx: PAD, frames,
    },
  };
}

function skinIdFromName(name: string): string {
  const slug = name.normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/đ/gi, 'd').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '').slice(0, 32).replace(/-+$/, '');
  // Different names can share a slug ("猫", "犬"), and a pack with a known id replaces the old one
  let hash = 0;
  for (const ch of name) hash = (hash * 31 + ch.codePointAt(0)!) % 0x10000;
  return `image-${slug || 'pet'}-${hash.toString(16).padStart(4, '0')}`;
}

async function fetchTemplate(rel: string): Promise<Response> {
  const res = await fetch(`${TEMPLATE_URL}/${rel}`);
  if (!res.ok) throw new Error(`${TEMPLATE_URL}/${rel}: HTTP ${res.status}`);
  return res;
}

export async function buildImagePetpack(name: string, sticker: HTMLCanvasElement): Promise<File> {
  const id = skinIdFromName(name);
  const base = (await (await fetchTemplate('manifest.json')).json()) as SkinManifest;
  const rig = (await (await fetchTemplate('rig/rig.json')).json()) as Record<string, unknown>;

  const acts = Object.entries(ACT_MOTIONS) as [ActId, Motion & { spec: Partial<ActClip> }][];
  const [states, extra] = await Promise.all([
    packAtlas(id, 'atlas', STATE_MOTIONS, sticker),
    packAtlas(id, 'acts', Object.fromEntries(acts), sticker),
  ]);

  const animations = Object.fromEntries(
    (Object.keys(STATE_MOTIONS) as SkinState[]).map((st) => {
      const { directions: _d, mirrorMap: _m, ...anim } = base.animations[st];
      const { frames, secs } = STATE_MOTIONS[st];
      return [st, { ...anim, mode: 'sheet', fps: Math.round((frames / secs) * 100) / 100, frameCount: frames, directional: false }];
    })
  );
  const hello = { vi: ['Xin chào!'], en: ['Hello!'] };
  const manifest = {
    ...base,
    id,
    author: 'MyCursorPet Studio',
    license: 'Personal-Use-Only',
    tags: ['image'],
    name: { vi: name, en: name },
    description: { vi: 'Skin tạo từ một ảnh trong Studio.', en: 'Skin made from one picture in Studio.' },
    accentColorHex: '#F5B731',
    speechLines: hello,
    stateSpeechLines: { ...base.stateSpeechLines, voice: hello },
    animations,
    acts: {
      atlasPath: 'atlas/acts.json',
      clips: Object.fromEntries(acts.map(([act, m]) => [act, { fps: Math.round((m.frames / m.secs) * 100) / 100, loop: act === 'pet', frameCount: m.frames, directional: false, effect: 'none', ...m.spec }])),
    },
  };

  const [avatar, actx] = canvas(128, 128);
  actx.drawImage(sticker, 64 - sticker.width / 2, 64 - sticker.height / 2);
  const json = (doc: unknown): Uint8Array => new TextEncoder().encode(JSON.stringify(doc, null, 2) + '\n');
  const copied = [...new Set([...Object.values(base.sounds), base.prop.icon, base.prop.sprite].filter((p): p is string => Boolean(p)))];

  const files: Record<string, Uint8Array> = {
    'manifest.json': json(manifest),
    'atlas/atlas.json': json(states.json),
    'atlas/atlas.png': states.png,
    'atlas/atlas.webp': states.webp,
    'atlas/acts.json': json(extra.json),
    'atlas/acts.png': extra.png,
    'atlas/acts.webp': extra.webp,
    'rig/rig.json': json({ ...rig, skinId: id }),
    'rig/parts/body.png': await encode(drawPose(sticker, {}, true), 'image/png'),
    'preview/avatar.png': await encode(avatar, 'image/png'),
  };
  await Promise.all(copied.map(async (rel) => { files[rel] = new Uint8Array(await (await fetchTemplate(rel)).arrayBuffer()); }));
  return new File([makeZip(files)], `${id}.petpack`, { type: 'application/zip' });
}
