/** Shared by everything in Studio that writes a .petpack: frame trimming, atlas packing, skin ids and files taken from a bundled pack. */
import type { AtlasFrameRect, CanonicalView5, SkinManifest } from '@mycursorpet/web';
import { makeZip } from './zipWriter';

export const FRAME = 192;
export const BASELINE = 168;
const PAD = 4;

/** The visible part of one frame; x / y say where it sits in the full FRAME x FRAME picture. */
export interface TrimmedFrame {
  image: ImageData;
  x: number;
  y: number;
}
/** state or act -> view -> frames */
export type FrameSet = Record<string, Partial<Record<CanonicalView5, TrimmedFrame[]>>>;

export function canvas(w: number, h: number): [HTMLCanvasElement, CanvasRenderingContext2D] {
  const c = document.createElement('canvas');
  c.width = w;
  c.height = h;
  return [c, c.getContext('2d', { willReadFrequently: true })!];
}

export function opaqueBounds(ctx: CanvasRenderingContext2D): { x: number; y: number; w: number; h: number } | null {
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

/** Browsers that cannot write WebP return PNG bytes, which every reader still recognises by content. */
export async function encode(c: HTMLCanvasElement, type: 'image/png' | 'image/webp'): Promise<Uint8Array> {
  const blob = await new Promise<Blob | null>((resolve) => c.toBlob(resolve, type, 0.92));
  if (!blob) throw new Error(`${type} encoding failed`);
  return new Uint8Array(await blob.arrayBuffer());
}

/** Places trimmed frames row by row and returns the three files of one atlas, ready to go in the pack. */
export async function packAtlas(skinId: string, name: string, sets: FrameSet, width: number): Promise<Record<string, Uint8Array>> {
  const placed: { image: ImageData; rect: AtlasFrameRect }[] = [];
  const frames: Record<string, Record<string, AtlasFrameRect[]>> = {};
  let x = PAD, y = PAD, rowH = 0;
  for (const [id, views] of Object.entries(sets)) {
    frames[id] = {};
    for (const [view, list] of Object.entries(views)) {
      frames[id][view] = list.map(({ image, x: offsetX, y: offsetY }, index) => {
        const { width: w, height: h } = image;
        if (x + w + PAD > width) {
          x = PAD;
          y += rowH + PAD;
          rowH = 0;
        }
        const rect: AtlasFrameRect = { index, x, y, w, h, anchorX: FRAME / 2, anchorY: BASELINE, offsetX, offsetY, sourceW: FRAME, sourceH: FRAME };
        placed.push({ image, rect });
        x += w + PAD;
        rowH = Math.max(rowH, h);
        return rect;
      });
    }
  }
  const [sheet, ctx] = canvas(width, y + rowH + PAD);
  for (const { image, rect } of placed) ctx.putImageData(image, rect.x, rect.y);
  const [png, webp] = await Promise.all([encode(sheet, 'image/png'), encode(sheet, 'image/webp')]);
  return {
    [`atlas/${name}.json`]: jsonFile({
      schemaVersion: '1.0.0', skinId, imageWebp: `${name}.webp`, imagePng: `${name}.png`, atlasWidth: sheet.width, atlasHeight: sheet.height,
      frameWidth: FRAME, frameHeight: FRAME, baselineY: BASELINE, baselineTolerancePx: 2, paddingPx: PAD, frames,
    }),
    [`atlas/${name}.png`]: png,
    [`atlas/${name}.webp`]: webp,
  };
}

export function skinIdFromName(prefix: string, name: string): string {
  const slug = name.normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/đ/gi, 'd').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '').slice(0, 32).replace(/-+$/, '');
  // Different names can share a slug ("猫", "犬"), and a pack with a known id replaces the old one
  let hash = 0;
  for (const ch of name) hash = (hash * 31 + ch.codePointAt(0)!) % 0x10000;
  return `${prefix}-${slug || 'pet'}-${hash.toString(16).padStart(4, '0')}`;
}

export function jsonFile(doc: unknown): Uint8Array {
  return new TextEncoder().encode(JSON.stringify(doc, null, 2) + '\n');
}

async function fetchFrom(templateId: string, rel: string): Promise<Response> {
  const url = `/skins/${templateId}/${rel}`;
  const res = await fetch(url);
  if (!res.ok) throw new Error(`${url}: HTTP ${res.status}`);
  return res;
}

/** Bundled pack whose sounds, toy, labels and rig a new pack starts from. */
export async function fetchTemplateManifest(templateId: string): Promise<SkinManifest> {
  return (await fetchFrom(templateId, 'manifest.json')).json() as Promise<SkinManifest>;
}

/** Adds the template's sounds, toy pictures and rig to the given files and zips everything. */
export async function finishPetpack(templateId: string, manifest: SkinManifest, files: Record<string, Uint8Array>): Promise<File> {
  const rig = (await (await fetchFrom(templateId, 'rig/rig.json')).json()) as Record<string, unknown>;
  const copied = [...new Set([...Object.values(manifest.sounds), manifest.prop.icon, manifest.prop.sprite].filter((p): p is string => Boolean(p)))];
  const all: Record<string, Uint8Array> = {
    'manifest.json': jsonFile(manifest),
    ...files,
    'rig/rig.json': jsonFile({ ...rig, skinId: manifest.id }),
  };
  await Promise.all(copied.map(async (rel) => { all[rel] = new Uint8Array(await (await fetchFrom(templateId, rel)).arrayBuffer()); }));
  return new File([makeZip(all)], `${manifest.id}.petpack`, { type: 'application/zip' });
}

/** Clicks a temporary link so the browser saves the pack. */
export function downloadPetpack(pack: File): void {
  const a = document.createElement('a');
  a.href = URL.createObjectURL(pack);
  a.download = pack.name;
  a.click();
  window.setTimeout(() => URL.revokeObjectURL(a.href), 10_000);
}
