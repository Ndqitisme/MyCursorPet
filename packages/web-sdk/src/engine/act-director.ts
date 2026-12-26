/**
 * ActDirector — decides when the optional extra movements play on top of the 17 states:
 * petting, idle rituals, a pounce after a long dash, and a startle. The state machine never
 * sees them. Same rules and numbers as "acts" in state-machine.spec.json, C# and Swift.
 */

import type { ActId, SkinState } from "../types.js";

export interface ActInput {
  dtMs: number;
  state: SkinState;
  stateElapsedMs: number;
  /** Beside-the-arrow mode. In replace mode the pet is the pointer, so nothing here applies. */
  companion: boolean;
  /** Display size in logical px; every distance below scales with it. */
  size: number;
  pointerX: number;
  pointerY: number;
  /** Middle of the pet, its velocity, and the point it is heading for. */
  petX: number;
  petY: number;
  petVx: number;
  petVy: number;
  targetX: number;
  targetY: number;
}

export interface ActOutput {
  act: ActId | null;
  actMs: number;
  /** True on the frame an act begins. */
  started: boolean;
  /** Smoothed pointer speed, px/s. */
  speed: number;
  /** The pet stays put: the pointer is only reaching over to it. */
  hold: boolean;
  /** Position during a pounce (middle of the pet), and its height above the ground. */
  leap: { x: number; y: number; lift: number; dx: number; dy: number } | null;
}

const RESTING: ReadonlySet<SkinState> = new Set(["idle", "sit", "lie_down", "sleep"]);
const MOVING: ReadonlySet<SkinState> = new Set(["idle", "walk", "run"]);
const RITUALS: readonly (readonly [ActId, number])[] = [["wash", 0.3], ["knead", 0.25], ["ear_scratch", 0.23], ["peek_bug", 0.22]];

const SPEED_TAU_MS = 40;
const REACH_SPEED = 350;
const REACH_SIZE = 1.0;
const PET_MIN_SPEED = 10;
const PET_ENTER_SIZE = 0.42;
const PET_EXIT_SIZE = 0.6;
const RITUAL_CHANCE = 0.65;
const POUNCE_MIN_SIZE = 1.2;
const POUNCE_ARM_SIZE = 2.8;
const POUNCE_MAX_SIZE = 5;
const POUNCE_CHANCE = 0.5;
const POUNCE_LIFT_SIZE = 0.28;
const STARTLE_SPEED = 3000;
const STARTLE_SIZE = 0.35;

const clamp01 = (v: number): number => Math.max(0, Math.min(1, v));

export class ActDirector {
  #act: ActId | null = null;
  #actMs = 0;
  #speed = 0;
  #lastX = NaN;
  #lastY = NaN;
  #charge = 0;
  #ritualAtMs = -1;
  #ritualWaitMs = 6000;
  #pounceWaitMs = 0;
  #startleWaitMs = 0;
  #pending: ActId | null = null;
  /** Petting asked for by code has no hand to keep it going, so it runs for this long. */
  #pinnedMs = 0;
  #armed = false;
  #fromX = 0;
  #fromY = 0;
  #toX = 0;
  #toY = 0;
  #slideX = 0;
  #slideY = 0;

  readonly #random: () => number;

  constructor(random: () => number = Math.random) {
    this.#random = random;
  }

  /** Play an act on request (Studio, page scripts). A pounce with nowhere to go is a hop on the spot. */
  play(id: ActId): void {
    this.#pending = id;
  }

  /** durations: length in ms of each act the skin really has. */
  update(i: ActInput, durations: Readonly<Partial<Record<ActId, number>>>): ActOutput {
    const was = this.#act;
    const resting = RESTING.has(i.state);
    const stepX = Number.isNaN(this.#lastX) ? 0 : i.pointerX - this.#lastX;
    const stepY = Number.isNaN(this.#lastY) ? 0 : i.pointerY - this.#lastY;
    const step = Math.hypot(stepX, stepY);
    this.#lastX = i.pointerX;
    this.#lastY = i.pointerY;
    if (i.dtMs > 0) this.#speed += ((step / i.dtMs) * 1000 - this.#speed) * (1 - Math.exp(-i.dtMs / SPEED_TAU_MS));

    this.#pinnedMs = Math.max(0, this.#pinnedMs - i.dtMs);
    const dist = Math.hypot(i.pointerX - i.petX, i.pointerY - i.petY) / i.size;
    this.#ritualWaitMs = Math.max(0, this.#ritualWaitMs - i.dtMs);
    this.#pounceWaitMs = Math.max(0, this.#pounceWaitMs - i.dtMs);
    this.#startleWaitMs = Math.max(0, this.#startleWaitMs - i.dtMs);

    // Petting builds up while the pointer strokes the pet and fades once it leaves.
    const canPet = i.companion && durations.pet !== undefined && resting && i.state !== "sleep";
    const petting = this.#act === "pet";
    const stroking = canPet && this.#speed >= PET_MIN_SPEED && this.#speed <= REACH_SPEED * (petting ? 1.4 : 1) && dist <= (petting ? PET_EXIT_SIZE : PET_ENTER_SIZE);
    if (stroking) this.#charge = Math.min(1.5, this.#charge + (i.dtMs / 1000) * 3.4);
    else this.#charge = Math.max(0, this.#charge - (i.dtMs / 1000) * (petting && dist <= PET_EXIT_SIZE ? 0.75 : 2.8));

    if (this.#act) {
      this.#actMs += i.dtMs;
      const over = this.#act === "pet"
        ? durations.pet === undefined || !resting || (this.#pinnedMs <= 0 && this.#charge <= 0.1)
        : this.#actMs >= (durations[this.#act] ?? 0);
      const allowed =
        i.companion &&
        (this.#act === "pounce" ? MOVING.has(i.state) : this.#act === "startle" ? resting || MOVING.has(i.state) : resting);
      if (over || !allowed) {
        if (this.#act === "pounce") this.#pounceWaitMs = 3500 + this.#random() * 2000;
        this.#act = null;
      }
    }

    if (i.companion && this.#pending && durations[this.#pending] !== undefined) {
      this.#act = this.#pending;
      this.#actMs = 0;
      if (this.#act === "pet") this.#pinnedMs = 2 * durations.pet!;
      this.#aim(i);
    } else if (!this.#act || (this.#act !== "pet" && this.#act !== "pounce" && this.#act !== "startle" && canPet && this.#charge >= 0.65)) {
      const next = canPet && this.#charge >= 0.65 ? "pet" : this.#choose(i, durations, resting, dist, stepX, stepY, step);
      if (next) {
        this.#act = next;
        this.#actMs = 0;
      }
    }
    this.#pending = null;
    if (i.state !== "sit") this.#ritualAtMs = -1;

    const hold = i.companion && (
      (durations.pet !== undefined && resting && (this.#act === "pet" || (dist < REACH_SIZE && this.#speed < REACH_SPEED))) ||
      this.#act === "startle"
    );
    return {
      act: this.#act,
      actMs: this.#actMs,
      started: this.#act !== null && (this.#act !== was || this.#actMs === 0),
      speed: this.#speed,
      hold,
      leap: i.companion && this.#act === "pounce" ? this.#leap(i, durations.pounce!) : null,
    };
  }

  #choose(
    i: ActInput, durations: Readonly<Partial<Record<ActId, number>>>, resting: boolean, dist: number, stepX: number, stepY: number, step: number
  ): ActId | null {
    if (!i.companion) return null;
    if (durations.startle !== undefined && resting && i.state !== "sleep" && this.#startleWaitMs <= 0 && this.#speed > STARTLE_SPEED) {
      // Nearest point of this frame's pointer path, so a very fast pass is not missed between two frames.
      const u = step > 0 ? clamp01(((i.petX - i.pointerX + stepX) * stepX + (i.petY - i.pointerY + stepY) * stepY) / (step * step)) : 1;
      const near = Math.hypot(i.pointerX - stepX * (1 - u) - i.petX, i.pointerY - stepY * (1 - u) - i.petY) / i.size;
      if (near < STARTLE_SIZE) {
        this.#startleWaitMs = 12000;
        return "startle";
      }
    }

    const gap = Math.hypot(i.targetX - i.petX, i.targetY - i.petY) / i.size;
    if (durations.pounce !== undefined && MOVING.has(i.state)) {
      if (gap > POUNCE_ARM_SIZE && !this.#armed && this.#pounceWaitMs <= 0) {
        this.#armed = this.#random() < POUNCE_CHANCE;
        // One draw per dash: a lost draw waits for the next one.
        if (!this.#armed) this.#pounceWaitMs = 1500;
      }
      if (this.#armed && gap < POUNCE_MIN_SIZE) this.#armed = false;
      // The pointer has stopped with the pet still far behind: jump the rest.
      if (this.#armed && this.#speed < REACH_SPEED * 2 && gap <= POUNCE_MAX_SIZE) {
        this.#armed = false;
        this.#aim(i);
        return "pounce";
      }
    } else {
      this.#armed = false;
    }

    if (i.state === "sit" && dist < 4) {
      if (this.#ritualAtMs < 0) this.#ritualAtMs = this.#ritualWaitMs > 0 ? Infinity : 600 + this.#random() * 1600;
      if (i.stateElapsedMs >= this.#ritualAtMs) {
        this.#ritualAtMs = Infinity;
        const own = RITUALS.filter(([id]) => durations[id] !== undefined);
        if (own.length > 0 && this.#random() < RITUAL_CHANCE) {
          this.#ritualWaitMs = 20000 + this.#random() * 10000;
          let r = this.#random() * own.reduce((sum, [, w]) => sum + w, 0);
          for (const [id, w] of own) if ((r -= w) < 0) return id;
          return own[own.length - 1][0];
        }
      }
    }
    return null;
  }

  /** Take off from here; part of the running speed carries into the crouch. */
  #aim(i: ActInput): void {
    const v = Math.hypot(i.petVx, i.petVy);
    const k = v > 0 ? Math.min(0.45, (1.5 * i.size) / v) : 0;
    this.#fromX = i.petX;
    this.#fromY = i.petY;
    this.#slideX = i.petVx * k;
    this.#slideY = i.petVy * k;
  }

  /** Crouch and slide to a stop, fly on a parabola, land. */
  #leap(i: ActInput, durationMs: number): ActOutput["leap"] {
    const u = clamp01(this.#actMs / durationMs);
    if (u < 0.26) {
      const k = (1 - u / 0.26) * (i.dtMs / 1000);
      this.#fromX += this.#slideX * k;
      this.#fromY += this.#slideY * k;
    }
    if (u < 0.52) {
      this.#toX = i.targetX;
      this.#toY = i.targetY;
      const far = Math.hypot(this.#toX - this.#fromX, this.#toY - this.#fromY);
      const max = POUNCE_MAX_SIZE * i.size;
      if (far > max) {
        this.#toX = this.#fromX + ((this.#toX - this.#fromX) * max) / far;
        this.#toY = this.#fromY + ((this.#toY - this.#fromY) * max) / far;
      }
    }
    const s = clamp01((u - 0.26) / 0.52);
    const flight = 1 - Math.pow(1 - s, 1.32);
    return {
      x: this.#fromX + (this.#toX - this.#fromX) * flight,
      y: this.#fromY + (this.#toY - this.#fromY) * flight,
      lift: POUNCE_LIFT_SIZE * i.size * Math.pow(4 * s * (1 - s), 0.92),
      dx: this.#toX - this.#fromX,
      dy: this.#toY - this.#fromY,
    };
  }
}
