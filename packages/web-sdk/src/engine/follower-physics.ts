/**
 * FollowerPhysics — Smooth 60–120fps damped cursor follower with velocity & 8-way direction solver.
 */

import {
  CANONICAL_DIRECTION_MAP,
  type CanonicalView5,
  type CursorMode,
  type Direction8,
  type FollowerState,
  type Point2D,
} from "../types.js";
import { CursorStateMachine } from "./state-machine.js";

export interface FollowerPhysicsOptions {
  /** Spring stiffness (higher = tighter tracking). Default 420 */
  stiffness?: number;
  /** Spring damping (near critical damping = 2*sqrt(stiffness)). Default 40 */
  damping?: number;
  /** Offset in logical px from cursor tip when in companion mode */
  companionOffsetPx?: Point2D;
  /** Cursor mode */
  mode?: CursorMode;
  /** Minimum speed or delta before changing 8-way facing direction */
  directionDeadzonePx?: number;
  /** Max clamped velocity px/s to avoid teleport explosions */
  maxSpeedPxPerSec?: number;
}

export class FollowerPhysics {
  #x = 0;
  #y = 0;
  #targetX = 0;
  #targetY = 0;
  #vx = 0;
  #vy = 0;
  #speedPxPerSec = 0;
  #direction: Direction8 = "S";
  #canonicalView: CanonicalView5 = "S";
  #flipX = false;
  #initialized = false;

  #stiffness: number;
  #damping: number;
  #companionOffsetPx: Point2D;
  #mode: CursorMode;
  #directionDeadzonePx: number;
  #maxSpeedPxPerSec: number;

  constructor(opts: FollowerPhysicsOptions = {}) {
    this.#stiffness = opts.stiffness ?? 420;
    this.#damping = opts.damping ?? 40;
    this.#companionOffsetPx = opts.companionOffsetPx
      ? { x: opts.companionOffsetPx.x, y: opts.companionOffsetPx.y }
      : { x: 30, y: 4 };
    this.#mode = opts.mode ?? "companion";
    this.#directionDeadzonePx = opts.directionDeadzonePx ?? 2.0;
    this.#maxSpeedPxPerSec = opts.maxSpeedPxPerSec ?? 3600;
  }

  setMode(mode: CursorMode): void {
    this.#mode = mode;
  }

  setCompanionOffset(offset: Point2D): void {
    this.#companionOffsetPx = { x: offset.x, y: offset.y };
  }

  snapTo(pointerX: number, pointerY: number): void {
    const t = this.#computeTarget(pointerX, pointerY);
    this.#x = t.x;
    this.#y = t.y;
    this.#targetX = t.x;
    this.#targetY = t.y;
    this.#vx = 0;
    this.#vy = 0;
    this.#speedPxPerSec = 0;
    this.#initialized = true;
  }

  /** Put the pet somewhere at rest, keeping its target (used while a pounce drives it). */
  placeAt(x: number, y: number): void {
    this.#x = x;
    this.#y = y;
    this.#vx = this.#vy = this.#speedPxPerSec = 0;
  }

  setTarget(pointerX: number, pointerY: number): void {
    const t = this.#computeTarget(pointerX, pointerY);
    if (!this.#initialized) {
      this.snapTo(pointerX, pointerY);
      return;
    }
    this.#targetX = t.x;
    this.#targetY = t.y;
  }

  setDirection(dir: Direction8): void {
    const cm = CANONICAL_DIRECTION_MAP[dir];
    this.#direction = dir;
    this.#canonicalView = cm.view;
    this.#flipX = cm.flipX;
  }

  #computeTarget(pointerX: number, pointerY: number): Point2D {
    if (this.#mode === "replace") {
      return { x: pointerX, y: pointerY };
    }
    return {
      x: pointerX + this.#companionOffsetPx.x,
      y: pointerY + this.#companionOffsetPx.y,
    };
  }

  /**
   * Integrate physics by dtMs (clamped to <= 50ms per substep for numerical stability).
   * Optionally clamp rendered position within viewport bounds.
   */
  step(
    dtMs: number,
    viewport?: { width: number; height: number; marginPx?: number }
  ): FollowerState {
    if (!this.#initialized || !Number.isFinite(dtMs) || dtMs <= 0) {
      return this.getState();
    }

    const clampedMs = Math.min(dtMs, 50);
    const dt = clampedMs / 1000;

    if (this.#mode === "replace") {
      // Snappy low-latency tracking in Replace mode so click precision stays effortless
      const alpha = 1 - Math.exp(-36 * dt);
      const prevX = this.#x;
      const prevY = this.#y;
      this.#x += (this.#targetX - this.#x) * alpha;
      this.#y += (this.#targetY - this.#y) * alpha;
      this.#vx = (this.#x - prevX) / dt;
      this.#vy = (this.#y - prevY) / dt;
    } else {
      // Substep spring integration (<= 10ms per substep) so high dtMs (40..50ms) stays unconditionally stable
      const steps = Math.max(1, Math.ceil(clampedMs / 10));
      const subDt = dt / steps;
      let spd = 0;
      for (let i = 0; i < steps; i++) {
        const dx = this.#targetX - this.#x;
        const dy = this.#targetY - this.#y;
        const ax = dx * this.#stiffness - this.#vx * this.#damping;
        const ay = dy * this.#stiffness - this.#vy * this.#damping;
        this.#vx += ax * subDt;
        this.#vy += ay * subDt;

        spd = Math.hypot(this.#vx, this.#vy);
        if (spd > this.#maxSpeedPxPerSec) {
          const scale = this.#maxSpeedPxPerSec / spd;
          this.#vx *= scale;
          this.#vy *= scale;
          spd = this.#maxSpeedPxPerSec;
        }

        this.#x += this.#vx * subDt;
        this.#y += this.#vy * subDt;
      }

      // Snap micro residuals to rest so pet doesn't jitter at sub-pixel level
      if (Math.hypot(this.#targetX - this.#x, this.#targetY - this.#y) < 0.15 && spd < 2) {
        this.#x = this.#targetX;
        this.#y = this.#targetY;
        this.#vx = 0;
        this.#vy = 0;
      }
    }

    if (viewport && viewport.width > 0 && viewport.height > 0) {
      const m = viewport.marginPx ?? 16;
      this.#x = Math.max(m, Math.min(viewport.width - m, this.#x));
      this.#y = Math.max(m, Math.min(viewport.height - m, this.#y));
    }

    this.#speedPxPerSec = Math.hypot(this.#vx, this.#vy);

    const stepDx = this.#vx * dt;
    const stepDy = this.#vy * dt;
    if (
      Math.hypot(stepDx, stepDy) >= this.#directionDeadzonePx ||
      this.#speedPxPerSec >= 35
    ) {
      this.setDirection(CursorStateMachine.resolveDirection(this.#vx, this.#vy));
    }

    return this.getState();
  }

  getState(): FollowerState {
    return {
      x: this.#x,
      y: this.#y,
      targetX: this.#targetX,
      targetY: this.#targetY,
      vx: this.#vx,
      vy: this.#vy,
      speedPxPerSec: this.#speedPxPerSec,
      direction: this.#direction,
      canonicalView: this.#canonicalView,
      flipX: this.#flipX,
    };
  }
}
