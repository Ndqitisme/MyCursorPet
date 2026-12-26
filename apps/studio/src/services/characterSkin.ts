/** Draws a designed character through the worker and turns it into a complete .petpack. */
import type { CanonicalView5, SkinManifest } from '@mycursorpet/web';
import { CharacterCanvas2DFallback } from './characterCanvas2dFallback';
import { isDark, type CharacterDesign, type PresetId } from './characterDesign';
import { CLIPS } from './characterRig';
import { FRAME, canvas, encode, fetchTemplateManifest, finishPetpack, packAtlas, skinIdFromName, type FrameSet, type TrimmedFrame } from './skinPack';

const ATLAS_WIDTH = 3072;
const ACTS_WIDTH = 2304;
const AVATAR = 128;

export interface DrawRequest {
  id: number;
  design: CharacterDesign;
  clip: string;
  view: CanonicalView5;
  /** null draws every frame at pack size */
  index: number | null;
  /** Working pixels per frame pixel, for a single frame */
  unit: number;
  /** Optional continuous turntable yaw override in degrees (0..360) */
  yaw?: number;
}
export type DrawReply = { id: number; frames: TrimmedFrame[] } | { id: number; error: string };

export class CharacterPainter {
  private worker: Worker | null = null;
  private fallback2d: CharacterCanvas2DFallback | null = null;
  private nextId = 0;
  private readonly waiting = new Map<number, { resolve: (frames: TrimmedFrame[]) => void; reject: (err: Error) => void }>();

  get usingFallback(): boolean {
    return this.fallback2d !== null;
  }

  async frame(design: CharacterDesign, clip: string, view: CanonicalView5, index: number, unit: number, yaw?: number): Promise<TrimmedFrame> {
    return (await this.request({ design, clip, view, index, unit, yaw }))[0]!;
  }

  clip(design: CharacterDesign, clip: string, view: CanonicalView5): Promise<TrimmedFrame[]> {
    return this.request({ design, clip, view, index: null, unit: 2 });
  }

  private runFallback(job: Omit<DrawRequest, 'id'>): TrimmedFrame[] {
    this.fallback2d ??= new CharacterCanvas2DFallback();
    if (job.index === null) {
      return this.fallback2d.clip(job.design, job.clip, job.view);
    }
    return [this.fallback2d.frame(job.design, job.clip, job.view, job.index, job.unit, job.yaw)];
  }

  private async request(job: Omit<DrawRequest, 'id'>): Promise<TrimmedFrame[]> {
    if (this.fallback2d) {
      return this.runFallback(job);
    }
    try {
      this.worker ??= this.start();
      const id = this.nextId++;
      const workPromise = new Promise<TrimmedFrame[]>((resolve, reject) =>
        this.waiting.set(id, { resolve, reject })
      );
      this.worker.postMessage({ ...job, id } satisfies DrawRequest);
      if (job.index !== null) {
        let timerId: number | null = null;
        try {
          return await Promise.race([
            workPromise,
            new Promise<never>((_, reject) => {
              timerId = window.setTimeout(() => reject(new Error('webgl2-timeout')), 850);
            }),
          ]);
        } finally {
          if (timerId !== null) window.clearTimeout(timerId);
        }
      }
      return await workPromise;
    } catch {
      // Gracefully fall back to CPU Canvas2D capsule projection if WebGL2 / OffscreenCanvas / Worker fails or stalls
      this.worker?.terminate();
      this.worker = null;
      this.waiting.clear();
      return this.runFallback(job);
    }
  }

  private start(): Worker {
    const worker = new Worker(new URL('./characterWorker.ts', import.meta.url), { type: 'module' });
    worker.onmessage = ({ data }: MessageEvent<DrawReply>) => {
      if ('error' in data) return this.fail(data.error);
      this.waiting.get(data.id)?.resolve(data.frames);
      this.waiting.delete(data.id);
    };
    worker.onerror = (ev) => this.fail(ev.message || 'worker');
    return worker;
  }

  /** A lost graphics context does not come back by itself, so the next request starts a new worker. */
  private fail(message: string): void {
    this.worker?.terminate();
    this.worker = null;
    for (const { reject } of this.waiting.values()) reject(new Error(message));
    this.waiting.clear();
  }
}

/** The whole seated pet: standing poses hide the raised tail behind the head. */
function drawAvatar({ image }: TrimmedFrame): HTMLCanvasElement {
  const [src, sctx] = canvas(image.width, image.height);
  sctx.putImageData(image, 0, 0);
  const [out, ctx] = canvas(AVATAR, AVATAR);
  const k = (AVATAR - 4) / Math.max(image.width, image.height), w = image.width * k, h = image.height * k;
  ctx.imageSmoothingQuality = 'high';
  ctx.drawImage(src, (AVATAR - w) / 2, (AVATAR - h) / 2, w, h);
  return out;
}

export async function buildCharacterPetpack(
  painter: CharacterPainter,
  name: string,
  preset: PresetId,
  design: CharacterDesign,
  onProgress: (done: number, total: number) => void
): Promise<File> {
  const id = skinIdFromName('custom', name);
  const base = await fetchTemplateManifest(preset);
  const jobs = Object.entries(CLIPS).flatMap(([clip, { frames, views }]) => views.map((view) => ({ clip, view, frames })));
  const total = jobs.reduce((sum, j) => sum + j.frames, 0);
  const states: FrameSet = {}, acts: FrameSet = {};
  let done = 0;
  onProgress(done, total);
  for (const { clip, view, frames } of jobs) {
    const [set, key] = clip.startsWith('act_') ? [acts, clip.slice(4)] : [states, clip];
    (set[key] ??= {})[view] = await painter.clip(design, clip, view);
    done += frames;
    onProgress(done, total);
  }

  const { colors, accessory } = design;
  const dark = isDark(colors.fur);
  const animations = Object.fromEntries(
    Object.entries(base.animations).map(([st, spec]) => {
      const clipDef = CLIPS[st];
      return [st, clipDef ? { ...spec, frameCount: clipDef.frames } : spec];
    })
  ) as SkinManifest['animations'];
  const manifest: SkinManifest = {
    ...base,
    id,
    author: 'MyCursorPet Studio',
    license: 'MIT',
    tags: ['custom', design.ears, design.tail],
    name: { vi: name, en: name },
    description: { vi: `Nhân vật thiết kế trong Studio từ mẫu ${base.name.vi}.`, en: `Character designed in Studio from the ${base.name.en} template.` },
    accentColorHex: accessory !== 'none' ? colors.acc : dark ? colors.eyeTop : colors.fur,
    outlineTheme: { ...base.outlineTheme, innerHex: dark ? colors.fur : colors.line },
    animations,
  };
  const still = states.idle!.S![0]!;
  const [body, bctx] = canvas(FRAME, FRAME);
  bctx.putImageData(still.image, still.x, still.y);
  return finishPetpack(preset, manifest, {
    ...(await packAtlas(id, 'atlas', states, ATLAS_WIDTH)),
    ...(await packAtlas(id, 'acts', acts, ACTS_WIDTH)),
    'rig/parts/body.png': await encode(body, 'image/png'),
    'preview/avatar.png': await encode(drawAvatar(states.sit!.S!.at(-1)!), 'image/png'),
  });
}
