/**
 * ThrowToy — the skin's own toy loose on the screen: drag it, throw it, knock it with a fast pointer.
 * After a throw the pet runs after it and bats it about, then comes back to the pointer.
 * The pet's side of it is only a stand-in pointer (`look`): state machine, follower and acts work unchanged.
 * Same rules and numbers as "toy" in state-machine.spec.json, C# and Swift.
 */

export interface ToyInput {
  dtMs: number;
  /** Screen px per logical px: speeds below are logical. */
  unit: number;
  /** Pet display size and toy radius, screen px. */
  size: number;
  radius: number;
  pointerX: number;
  pointerY: number;
  /** Left button is down. */
  down: boolean;
  /** Middle of the pet, and where that middle rests relative to the pointer. */
  petX: number;
  petY: number;
  offsetX: number;
  offsetY: number;
  /** The pet may leave the pointer: beside-the-arrow mode, motion allowed. */
  canChase: boolean;
  /** Screen the toy is on. */
  bounds: { left: number; top: number; right: number; bottom: number };
}

export interface ToyOutput {
  x: number;
  y: number;
  /** Radians. */
  spin: number;
  held: boolean;
  /** Where the pet should think the pointer is; null = the real pointer. */
  look: { x: number; y: number } | null;
  /** Set on the frame the pet bats the toy. */
  paw: "left" | "right" | null;
}

const FRICTION = 1.5;
const BOUNCE = 0.7;
const STOP_SPEED = 3;
const MAX_THROW = 1600;
const KNOCK_SPEED = 420;
const CHASE_SPEED = 120;
/** Below the startle speed, or the pet would jump at its own toy. */
const LOOK_SPEED = 2500;
const BATS = 3;
const BAT_PAUSE_MS = 450;
const CHASE_MAX_MS = 9000;

export class ThrowToy {
  present = false;
  #x = 0;
  #y = 0;
  #vx = 0;
  #vy = 0;
  #spin = 0;
  #held = false;
  #lastX = NaN;
  #lastY = NaN;
  #look: { x: number; y: number } | null = null;
  #chasing = false;
  #chaseMs = 0;
  #bats = 0;
  #batWaitMs = 0;

  readonly #random: () => number;

  constructor(random: () => number = Math.random) {
    this.#random = random;
  }

  /** Throw a new one from here, sideways. */
  toss(x: number, y: number, unit = 1): void {
    this.present = true;
    this.#held = false;
    this.#x = x;
    this.#y = y;
    const speed = 380 + this.#random() * 240;
    this.#vx = (this.#random() < 0.5 ? -speed : speed) * unit;
    this.#vy = (this.#random() * 600 - 300) * unit;
    this.#chase();
  }

  /** The user has pressed on the toy; it is let go when `down` ends. */
  grab(): void {
    this.#held = this.present;
    this.#chasing = false;
    this.#vx = this.#vy = 0;
  }

  putAway(): void {
    this.present = this.#held = this.#chasing = false;
  }

  update(i: ToyInput): ToyOutput {
    const dt = i.dtMs / 1000;
    const stepX = Number.isNaN(this.#lastX) ? 0 : i.pointerX - this.#lastX;
    const stepY = Number.isNaN(this.#lastY) ? 0 : i.pointerY - this.#lastY;
    this.#lastX = i.pointerX;
    this.#lastY = i.pointerY;

    let paw: ToyOutput["paw"] = null;
    if (this.present && dt > 0) {
      if (this.#held) this.#carry(i, stepX / dt, stepY / dt);
      else this.#roll(i, dt, stepX / dt, stepY / dt);
      paw = this.#bat(i);
    }
    if (this.#chasing || this.#look) this.#moveLook(i, dt);
    return { x: this.#x, y: this.#y, spin: this.#spin, held: this.#held, look: this.#look, paw };
  }

  #chase(): void {
    this.#chasing = true;
    this.#chaseMs = 0;
    this.#bats = BATS;
    this.#batWaitMs = 0;
  }

  #carry(i: ToyInput, pvx: number, pvy: number): void {
    if (i.down) {
      const k = 1 - Math.exp(-i.dtMs / 39);
      this.#vx += (pvx - this.#vx) * k;
      this.#vy += (pvy - this.#vy) * k;
      this.#spin += (i.pointerX - this.#x) / i.radius;
      this.#x = i.pointerX;
      this.#y = i.pointerY;
      return;
    }
    this.#held = false;
    const speed = Math.hypot(this.#vx, this.#vy);
    const k = Math.min(1, (MAX_THROW * i.unit) / Math.max(speed, 1));
    this.#vx *= k;
    this.#vy *= k;
    if (speed > CHASE_SPEED * i.unit) this.#chase();
  }

  #roll(i: ToyInput, dt: number, pvx: number, pvy: number): void {
    const ox = this.#x - i.pointerX;
    const oy = this.#y - i.pointerY;
    const gap = Math.hypot(ox, oy);
    const speed = Math.hypot(pvx, pvy);
    if (!i.down && gap < i.radius + 4 * i.unit && speed > KNOCK_SPEED * i.unit) {
      const push = Math.min(700 * i.unit, speed * 0.45);
      const n = Math.max(gap, 1);
      this.#vx = push * ((ox / n) * 0.4 + pvx / speed);
      this.#vy = push * ((oy / n) * 0.4 + pvy / speed);
    }

    this.#x += this.#vx * dt;
    this.#y += this.#vy * dt;
    this.#spin += (this.#vx * dt) / i.radius;
    const f = Math.exp(-FRICTION * dt);
    this.#vx *= f;
    this.#vy *= f;
    if (Math.hypot(this.#vx, this.#vy) < STOP_SPEED * i.unit) this.#vx = this.#vy = 0;

    const { left, top, right, bottom } = i.bounds;
    const x = Math.max(left + i.radius, Math.min(right - i.radius, this.#x));
    const y = Math.max(top + i.radius, Math.min(bottom - i.radius, this.#y));
    if (x !== this.#x) this.#vx = Math.abs(this.#vx) * BOUNCE * Math.sign(x - this.#x);
    if (y !== this.#y) this.#vy = Math.abs(this.#vy) * BOUNCE * Math.sign(y - this.#y);
    this.#x = x;
    this.#y = y;
  }

  #bat(i: ToyInput): ToyOutput["paw"] {
    if (!this.#chasing) return null;
    this.#chaseMs += i.dtMs;
    this.#batWaitMs = Math.max(0, this.#batWaitMs - i.dtMs);
    const slow = Math.hypot(this.#vx, this.#vy) < 140 * i.unit;
    if (!i.canChase || this.#chaseMs > CHASE_MAX_MS || (this.#bats === 0 && slow && this.#batWaitMs <= 0)) {
      this.#chasing = false;
      return null;
    }
    const ox = this.#x - i.petX;
    const oy = this.#y - i.petY;
    const gap = Math.hypot(ox, oy);
    if (this.#bats === 0 || this.#batWaitMs > 0 || !slow || gap > i.size * 0.8 + i.radius) return null;
    this.#bats--;
    this.#batWaitMs = BAT_PAUSE_MS;
    const angle = Math.atan2(oy, ox) + (this.#random() - 0.5) * 1.2;
    const push = (260 + this.#random() * 200) * i.unit;
    this.#vx = Math.cos(angle) * push;
    this.#vy = Math.sin(angle) * push;
    return ox < 0 ? "left" : "right";
  }

  /** The stand-in pointer walks to the toy, or home to the real pointer. */
  #moveLook(i: ToyInput, dt: number): void {
    const at = (this.#look ??= { x: i.pointerX, y: i.pointerY });
    let toX = i.pointerX;
    let toY = i.pointerY;
    if (this.#chasing) {
      // The pet stops beside the toy, on the side it comes from.
      const side = i.petX < this.#x ? -1 : 1;
      toX = this.#x + side * (i.size * 0.35 + i.radius) - i.offsetX;
      toY = this.#y - i.offsetY;
    }
    const gap = Math.hypot(toX - at.x, toY - at.y);
    const step = LOOK_SPEED * i.unit * dt;
    if (gap > step) this.#look = { x: at.x + ((toX - at.x) * step) / gap, y: at.y + ((toY - at.y) * step) / gap };
    else this.#look = this.#chasing ? { x: toX, y: toY } : null;
  }
}
