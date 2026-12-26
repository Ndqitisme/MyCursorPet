/** Draws the project's own characters on the GPU. Needs OffscreenCanvas and WebGL2; runs in characterWorker.ts. */
import type { CanonicalView5 } from '@mycursorpet/web';
import { NO_WEBGL2, isDark, toRgb, type CharacterDesign, type ColorSlot } from './characterDesign';
import { CLIPS, apply, buildCapsules, mul, rot, transpose, type Capsule, type FrameSpec, type LockMode, type Vec } from './characterRig';
import { BLUR_X, BORDER, COMPOSITE, DILATE, DISTANCE_X, ERODE, MAX_CAPSULES, RASTER, VERTEX } from './characterShaders';
import { BASELINE, FRAME, type TrimmedFrame } from './skinPack';

/** Extra raster margin, so a pose that leans out of the frame is still measured whole. */
const PAD = 40;
/** Character units across one frame */
const SPAN = 1.8;
const PITCH = (16 * Math.PI) / 180;
const EYE_MODES = ['open', 'closed', 'happy', 'dizzy'];

/** Inclusive pixel bounds of the bare character in the raster. */
interface Box {
  x0: number;
  y0: number;
  x1: number;
  y1: number;
}
interface Placed {
  box: Box;
  dx: number;
  dy: number;
}
interface Target {
  texture: WebGLTexture;
  buffer: WebGLFramebuffer;
  size: number;
}
interface Program {
  use(): void;
  loc(name: string): WebGLUniformLocation | null;
}

export class CharacterRenderer {
  private readonly gl: WebGL2RenderingContext;
  private readonly raster: Program;
  private readonly masks: Program[];
  private readonly composite: Program;
  private readonly targets = new Map<string, Target>();
  /** Positions of the clip drawn last; they depend on the shapes but not on the colours. */
  private placed = { key: '', frames: [] as Placed[] };

  constructor() {
    const gl = typeof OffscreenCanvas === 'undefined' ? null : new OffscreenCanvas(1, 1).getContext('webgl2');
    if (!gl) throw new Error(NO_WEBGL2);
    this.gl = gl;
    this.raster = this.compile(RASTER);
    this.masks = [DILATE, ERODE, DISTANCE_X, BORDER, BLUR_X].map((src) => this.compile(src));
    this.composite = this.compile(COMPOSITE);
    gl.bindVertexArray(gl.createVertexArray());
  }

  /** One frame of a clip; unit = working pixels per frame pixel, the result has unit / 2 times the frame size. */
  frame(design: CharacterDesign, clipId: string, view: CanonicalView5, index: number, unit: number, yawOverride?: number): TrimmedFrame {
    const { colors: _, ...shapes } = design;
    const key = JSON.stringify([shapes, clipId, view]);
    if (this.placed.key !== key) this.placed = { key, frames: this.place(design, clipId, view) };
    const raw = CLIPS[clipId]!.frame(view, index);
    const spec = yawOverride !== undefined ? { ...raw, yaw: yawOverride } : raw;
    this.drawRaster(design, spec, unit, 'preview');
    return this.finish(design, this.placed.frames[index]!, CLIPS[clipId]!.shadow, unit, 'preview');
  }

  /** All frames of a clip at the size of a pack. */
  clip(design: CharacterDesign, clipId: string, view: CanonicalView5): TrimmedFrame[] {
    return this.place(design, clipId, view).map((p, i) => this.finish(design, p, CLIPS[clipId]!.shadow, 2, `clip${i}`));
  }

  /** Draws the clip at pack size and finds where each frame has to go so that the feet stand on the baseline. */
  private place(design: CharacterDesign, clipId: string, view: CanonicalView5): Placed[] {
    const { frames, frame, lock } = CLIPS[clipId]!;
    const boxes = Array.from({ length: frames }, (_, i) => this.measure(this.drawRaster(design, frame(view, i), 2, `clip${i}`), `clip${i}`));
    return placeBoxes(boxes, lock);
  }

  private compile(fragment: string): Program {
    const { gl } = this;
    const program = gl.createProgram();
    for (const [type, source] of [[gl.VERTEX_SHADER, VERTEX], [gl.FRAGMENT_SHADER, fragment]] as const) {
      const shader = gl.createShader(type)!;
      gl.shaderSource(shader, source);
      gl.compileShader(shader);
      gl.attachShader(program, shader);
      if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(shader) ?? 'shader');
    }
    gl.linkProgram(program);
    if (!gl.getProgramParameter(program, gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(program) ?? 'program');
    const cache = new Map<string, WebGLUniformLocation | null>();
    return {
      use: () => gl.useProgram(program),
      loc: (name) => {
        if (!cache.has(name)) cache.set(name, gl.getUniformLocation(program, name));
        return cache.get(name)!;
      },
    };
  }

  private target(name: string, size: number): Target {
    const { gl } = this;
    let t = this.targets.get(name);
    if (t?.size === size) return t;
    if (t) {
      gl.deleteTexture(t.texture);
      gl.deleteFramebuffer(t.buffer);
    }
    t = { texture: gl.createTexture(), buffer: gl.createFramebuffer(), size };
    gl.bindTexture(gl.TEXTURE_2D, t.texture);
    gl.texStorage2D(gl.TEXTURE_2D, 1, gl.RGBA8, size, size);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.NEAREST);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.NEAREST);
    gl.bindFramebuffer(gl.FRAMEBUFFER, t.buffer);
    gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, t.texture, 0);
    this.targets.set(name, t);
    return t;
  }

  /** Raymarches the bare character into the named target; returns the rectangle that can hold it. */
  private drawRaster(design: CharacterDesign, spec: FrameSpec, unit: number, name: string): Box {
    const { gl, raster: { loc } } = this;
    const { pose, yaw, eyes, ball } = spec;
    const size = (FRAME + 2 * PAD) * unit, pixel = SPAN / (FRAME * unit), ground = (PAD + FRAME * 0.8) * unit;
    const tilt = rot(...(pose.br as [number, number, number]));
    const pivot = Math.abs(pose.br[2]!) > 0.01 ? [0, 0.34, 0] : [pose.pelvis[0]!, pose.pelvis[1]! - 0.12, pose.pelvis[2]!];
    const camera = mul(rot(0, PITCH), rot((-yaw * Math.PI) / 180));
    const axes = mul(camera, tilt), untilt = transpose(tilt);
    const sub = (a: Vec, b: Vec): Vec => a.map((v, i) => v - b[i]!);
    const add = (a: Vec, b: Vec): Vec => a.map((v, i) => v + b[i]!);
    const capsules = buildCapsules(pose, design, ball && add(apply(untilt, sub(ball, pivot)), pivot));
    const pivot2D = apply(camera, pivot);

    const lo = [0, 1, 2].map((i) => Math.min(...capsules.map((c) => Math.min(c.a[i]!, c.b[i]!) - Math.max(c.ra, c.rb))) - 0.03);
    const hi = [0, 1, 2].map((i) => Math.max(...capsules.map((c) => Math.max(c.a[i]!, c.b[i]!) + Math.max(c.ra, c.rb))) + 0.03);
    const bounds: Box = { x0: size, y0: size, x1: 0, y1: 0 };
    for (const c of capsules) {
      for (const [end, r] of [[c.a, c.ra], [c.b, c.rb]] as const) {
        const v = add(apply(axes, sub(end, pivot)), pivot2D), m = (r + 0.03) / pixel;
        const x = v[0]! / pixel + size / 2, y = ground - v[1]! / pixel;
        bounds.x0 = Math.max(0, Math.min(bounds.x0, Math.floor(x - m)));
        bounds.y0 = Math.max(0, Math.min(bounds.y0, Math.floor(y - m)));
        bounds.x1 = Math.min(size - 1, Math.max(bounds.x1, Math.ceil(x + m)));
        bounds.y1 = Math.min(size - 1, Math.max(bounds.y1, Math.ceil(y + m)));
      }
    }

    const target = this.target(name, size);
    gl.bindFramebuffer(gl.FRAMEBUFFER, target.buffer);
    gl.viewport(0, 0, size, size);
    gl.clearColor(0, 0, 0, 0);
    gl.clear(gl.COLOR_BUFFER_BIT);
    this.raster.use();
    this.setCapsules(capsules);
    gl.uniform3fv(loc('uX'), axes[0]);
    gl.uniform3fv(loc('uY'), axes[1]);
    gl.uniform3fv(loc('uZ'), axes[2]);
    gl.uniform3fv(loc('uOrigin'), sub(pivot, apply(untilt, pivot)));
    gl.uniform3fv(loc('uPivot'), pivot);
    gl.uniform2f(loc('uPivot2D'), pivot2D[0]!, pivot2D[1]!);
    gl.uniform3f(loc('uGrid'), size / 2, ground, pixel);
    gl.uniform3fv(loc('uLo'), lo);
    gl.uniform3fv(loc('uHi'), hi);
    gl.uniform3fv(loc('uHeadPos'), pose.head);
    gl.uniform3fv(loc('uChest'), pose.chest);
    gl.uniform3fv(loc('uPelvis'), pose.pelvis);
    gl.uniformMatrix3fv(loc('uHead'), true, rot(...(pose.hr as [number, number, number])).flat());
    const colors: [string, ColorSlot][] = [
      ['uFur', 'fur'], ['uFur2', 'fur2'], ['uPatch', 'patch'], ['uEyeTop', 'eyeTop'], ['uEyeBottom', 'eyeBottom'], ['uNose', 'nose'], ['uLine', 'line'], ['uAcc', 'acc'],
    ];
    for (const [uniform, slot] of colors) gl.uniform3fv(loc(uniform), toRgb(design.colors[slot]));
    const { marks } = design;
    gl.uniform1i(loc('uDark'), Number(isDark(design.colors.fur)));
    gl.uniform1i(loc('uSlit'), Number(design.pupil === 'slit'));
    gl.uniform1i(loc('uBelly'), Number(marks.belly));
    gl.uniform1i(loc('uPatches'), Number(marks.patches));
    gl.uniform1i(loc('uMoon'), Number(marks.moon && Math.abs(pose.br[2]!) < 1)); // lying on its back the chin covers it
    gl.uniform1i(loc('uEyes'), EYE_MODES.indexOf(eyes));
    gl.uniform1f(loc('uOpen'), pose.open[0]!);
    gl.uniform1f(loc('uMouth'), pose.mouth[0]!);
    gl.enable(gl.SCISSOR_TEST);
    gl.scissor(bounds.x0, bounds.y0, bounds.x1 - bounds.x0 + 1, bounds.y1 - bounds.y0 + 1);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    gl.disable(gl.SCISSOR_TEST);
    return bounds;
  }

  private setCapsules(capsules: Capsule[]): void {
    const { gl, raster: { loc } } = this;
    if (capsules.length > MAX_CAPSULES) throw new Error(`${capsules.length} shapes, at most ${MAX_CAPSULES}`);
    gl.uniform4fv(loc('uA'), capsules.flatMap((c) => [...c.a, c.ra]));
    gl.uniform4fv(loc('uB'), capsules.flatMap((c) => [...c.b, c.rb]));
    gl.uniform2fv(loc('uK'), capsules.flatMap((c) => [c.k, c.material]));
    gl.uniform1i(loc('uCount'), capsules.length);
  }

  /** Reads back the target and returns the exact bounds of the character. */
  private measure(area: Box, name: string): Box {
    const { gl } = this;
    gl.bindFramebuffer(gl.FRAMEBUFFER, this.targets.get(name)!.buffer);
    const w = area.x1 - area.x0 + 1, h = area.y1 - area.y0 + 1;
    const b = visibleBounds(this.read(area.x0, area.y0, w, h), w, h);
    return { x0: area.x0 + b.x0, y0: area.y0 + b.y0, x1: area.x0 + b.x1, y1: area.y0 + b.y1 };
  }

  private read(x: number, y: number, w: number, h: number): Uint8ClampedArray<ArrayBuffer> {
    const { gl } = this;
    const data = new Uint8ClampedArray(w * h * 4);
    gl.readPixels(x, y, w, h, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array(data.buffer));
    if (gl.isContextLost()) throw new Error('WebGL context lost');
    return data;
  }

  /** Shifts onto the baseline, adds the white sticker border and soft shadow, halves the size and trims. */
  private finish(design: CharacterDesign, { box, dx, dy }: Placed, shadow: boolean, unit: number, name: string): TrimmedFrame {
    const { gl } = this;
    const k = unit / 2, size = FRAME * unit, out = size / 2;
    const source = this.targets.get(name)!;
    const [a, b] = [this.target('maskA', size), this.target('maskB', size)];
    const draw = (program: Program, from: Target, to: Target, shifted: boolean): void => {
      gl.bindFramebuffer(gl.FRAMEBUFFER, to.buffer);
      gl.viewport(0, 0, to.size, to.size);
      gl.activeTexture(gl.TEXTURE0);
      gl.bindTexture(gl.TEXTURE_2D, from.texture);
      program.use();
      gl.uniform1i(program.loc('uUnit'), unit);
      gl.uniform2i(program.loc('uShift'), shifted ? dx * k : 0, shifted ? dy * k : 0);
      if (program === this.composite) {
        const half = Math.floor((box.x1 - box.x0) * 0.47 * k), centre = ((box.x0 + box.x1) / 2 + dx) * k;
        gl.activeTexture(gl.TEXTURE1);
        gl.bindTexture(gl.TEXTURE_2D, source.texture);
        gl.uniform1i(program.loc('uRaster'), 1);
        gl.uniform3fv(program.loc('uFur'), toRgb(design.colors.fur).map((v) => v / 255));
        gl.uniform4f(program.loc('uShadow'), Math.floor(centre + half * 0.1) + 0.5, (BASELINE - 9) * unit + 0.5, half, shadow ? 8 * unit : 0);
      }
      gl.drawArrays(gl.TRIANGLES, 0, 3);
    };
    let [from, to] = [source, a];
    this.masks.forEach((program, i) => {
      draw(program, from, to, i === 0);
      [from, to] = [to, to === a ? b : a];
    });
    draw(this.composite, from, this.target('out', out), true);

    const full = this.read(0, 0, out, out);
    const v = visibleBounds(full, out, out);
    const w = v.x1 - v.x0 + 1, h = v.y1 - v.y0 + 1;
    const image = new ImageData(w, h);
    for (let y = 0; y < h; y++) image.data.set(full.subarray(((v.y0 + y) * out + v.x0) * 4, ((v.y0 + y) * out + v.x1 + 1) * 4), y * w * 4);
    return { image, x: v.x0, y: v.y0 };
  }
}

function visibleBounds(data: Uint8ClampedArray, w: number, h: number): Box {
  const b: Box = { x0: w, y0: h, x1: -1, y1: -1 };
  for (let y = 0, i = 3; y < h; y++) {
    for (let x = 0; x < w; x++, i += 4) {
      if (!data[i]) continue;
      if (x < b.x0) b.x0 = x;
      if (x > b.x1) b.x1 = x;
      if (y < b.y0) b.y0 = y;
      b.y1 = y;
    }
  }
  if (b.x1 < 0) throw new Error('empty frame');
  return b;
}

/** Same rules as bake() in muc_rig.py, in pixels at pack size. */
function placeBoxes(boxes: Box[], lock: LockMode): Placed[] {
  const mid = (a: number, b: number): number => Math.floor((a + b) / 2);
  const goal = (BASELINE - 3) * 2, centre = (FRAME / 2 + PAD) * 2, first = boxes[0]!;
  const low = Math.max(...boxes.map((b) => b.y1));
  const middle = mid(Math.min(...boxes.map((b) => b.x0)), Math.max(...boxes.map((b) => b.x1)));
  return boxes.map((box) => ({
    box,
    dx: centre - (lock === 'frame' ? mid(box.x0, box.x1) : middle) - PAD * 2,
    dy: lock === 'center' ? goal - Math.floor((first.y1 - first.y0) / 2) - mid(box.y0, box.y1) : goal - (lock === 'frame' ? box.y1 : low),
  }));
}
