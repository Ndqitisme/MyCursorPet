/**
 * Deterministic 17-State Machine for MyCursorPet
 * 100% parity with packages/core-spec/state-machine.spec.json (39/39 Golden Test Vectors).
 */

import {
  ANGLE_SECTORS_CLOCKWISE_FROM_EAST,
  CANONICAL_DIRECTION_MAP,
  STATE_DEFS,
  STATE_MACHINE_CONSTANTS,
  type CanonicalView5,
  type Direction8,
  type EffectId,
  type ExpressionId,
  type MouseButtonName,
  type SkinState,
  type StateMachineEvent,
  type StateSnapshot,
} from "../types.js";

interface ShakeSample {
  timeMs: number;
  dx: number;
  dy: number;
  dist: number;
}

const MOUSE_BUTTON_MAP: Readonly<Record<MouseButtonName, SkinState>> = {
  left: "left_paw",
  right: "right_paw",
  middle: "both_paws",
};

function isPassiveState(s: SkinState): boolean {
  return s === "idle" || s === "sit" || s === "lie_down" || s === "sleep";
}

export class CursorStateMachine {
  #state: SkinState = "idle";
  #direction: Direction8 = "S";
  #canonicalView: CanonicalView5 = "S";
  #flipX = false;
  #expression: ExpressionId = "neutral";
  #effect: EffectId = "none";
  #sound: string | null = null;

  #nowMs = 0;
  #stateElapsedMs = 0;
  #stateDurationMs: number | null = null;
  #stillMs = 0;
  #noMoveMs = 0;

  #hasPointer = false;
  #pointerX = 0;
  #pointerY = 0;
  /** Trails the pointer on a short leash, so hand jitter does not flip the facing direction. */
  #anchorX = 0;
  #anchorY = 0;

  #shakeSamples: ShakeSample[] = [];
  #purrCooldownUntilMs = 0;

  #rollAngleDeg = 0;
  #rollDirection: -1 | 0 | 1 = 0;
  #rollSpeedDegPerSec = 0;

  #dragging = false;
  #activePropId: string | null = null;
  #loadingActive = false;
  #loadingRemainingMs: number | null = null;
  #reducedMotion = false;

  static resolveDirection(dx: number, dy: number): Direction8 {
    const angleDeg = (Math.atan2(dy, dx) * 180) / Math.PI;
    const norm = ((angleDeg % 360) + 360) % 360;
    const sector = Math.floor(((norm + 22.5) % 360) / 45);
    return ANGLE_SECTORS_CLOCKWISE_FROM_EAST[sector];
  }

  static getCanonicalView(dir: Direction8): { view: CanonicalView5; flipX: boolean } {
    const m = CANONICAL_DIRECTION_MAP[dir];
    return { view: m.view, flipX: m.flipX };
  }

  reset(): StateSnapshot {
    this.#state = "idle";
    this.#direction = "S";
    this.#canonicalView = "S";
    this.#flipX = false;
    this.#expression = "neutral";
    this.#effect = "none";
    this.#sound = null;
    this.#nowMs = 0;
    this.#stateElapsedMs = 0;
    this.#stateDurationMs = null;
    this.#stillMs = 0;
    this.#noMoveMs = 0;
    this.#hasPointer = false;
    this.#pointerX = 0;
    this.#pointerY = 0;
    this.#anchorX = 0;
    this.#anchorY = 0;
    this.#shakeSamples = [];
    this.#purrCooldownUntilMs = 0;
    this.#rollAngleDeg = 0;
    this.#rollDirection = 0;
    this.#rollSpeedDegPerSec = 0;
    this.#dragging = false;
    this.#activePropId = null;
    this.#loadingActive = false;
    this.#loadingRemainingMs = null;
    this.#reducedMotion = false;
    return this.getSnapshot();
  }

  getSnapshot(): StateSnapshot {
    return {
      state: this.#state,
      direction: this.#direction,
      canonicalView: this.#canonicalView,
      flipX: this.#flipX,
      expression: this.#expression,
      effect: this.#effect,
      sound: this.#sound,
      rollAngleDeg: this.#rollAngleDeg,
      rollDirection: this.#rollDirection,
      rollSpeedDegPerSec: this.#rollSpeedDegPerSec,
      stateElapsedMs: this.#stateElapsedMs,
      stillMs: this.#stillMs,
      loadingActive: this.#loadingActive,
      dragging: this.#dragging,
      reducedMotion: this.#reducedMotion,
    };
  }

  getActivePropId(): string | null {
    return this.#activePropId;
  }

  getStateDurationMs(): number | null {
    return this.#stateDurationMs;
  }

  #setDirection(dir: Direction8): void {
    const cm = CANONICAL_DIRECTION_MAP[dir];
    this.#direction = dir;
    this.#canonicalView = cm.view;
    this.#flipX = cm.flipX;
  }

  #currentPriority(): number {
    return STATE_DEFS[this.#state].priority;
  }

  #enterState(
    nextState: SkinState,
    opts?: { durationMsOverride?: number | null; emitSound?: boolean; soundOverride?: string | null }
  ): void {
    const def = STATE_DEFS[nextState];
    const emitSound = opts?.emitSound ?? true;
    this.#state = nextState;
    this.#stateElapsedMs = 0;
    this.#stateDurationMs =
      opts && opts.durationMsOverride !== undefined ? opts.durationMsOverride : def.defaultDurationMs;
    this.#expression = def.expression;
    this.#effect = def.effect;
    this.#sound =
      opts && opts.soundOverride !== undefined
        ? opts.soundOverride
        : emitSound
          ? def.entrySound
          : null;

    if (nextState === "spin_fall") {
      this.#shakeSamples = [];
    }
    if (nextState === "purr_turn") {
      const dur = this.#stateDurationMs ?? STATE_MACHINE_CONSTANTS.durationsMs.purr_turn;
      this.#purrCooldownUntilMs = this.#nowMs + dur + STATE_MACHINE_CONSTANTS.shake.purrCooldownMs;
    }
    if (nextState === "idle") {
      this.#noMoveMs = 0;
      this.#rollDirection = 0;
      this.#rollSpeedDegPerSec = 0;
    }
    if (!isPassiveState(nextState)) {
      this.#stillMs = 0;
    }
  }

  /** Faces along (dx, dy), but on a step shorter than the leash keeps the current view until the angle is clearly past the sector edge. */
  #turnTo(dx: number, dy: number, dist: number): void {
    const center = ANGLE_SECTORS_CLOCKWISE_FROM_EAST.indexOf(this.#direction) * 45;
    const off = Math.abs(((((Math.atan2(dy, dx) * 180) / Math.PI - center + 540) % 360) + 360) % 360 - 180);
    const mv = STATE_MACHINE_CONSTANTS.movement;
    if (dist >= mv.directionLeashPx || off > 22.5 + mv.directionHysteresisDeg) {
      this.#setDirection(CursorStateMachine.resolveDirection(dx, dy));
    }
  }

  #returnToRestingState(): void {
    const def = STATE_DEFS[this.#state];
    if (def.nextState && this.#stateDurationMs !== null && this.#stateElapsedMs >= this.#stateDurationMs) {
      this.#enterState(def.nextState, { emitSound: true });
      return;
    }
    if (this.#dragging) {
      this.#enterState("drag_toy", { emitSound: false });
    } else if (this.#loadingActive) {
      this.#enterState("loading", { emitSound: false });
    } else {
      this.#stillMs = 0;
      this.#enterState("idle", { emitSound: false });
    }
  }

  #evaluateShake(windowMs: number): { reversals: number; totalDistancePx: number } {
    const cfg = STATE_MACHINE_CONSTANTS.shake;
    const cutoff = this.#nowMs - cfg.hardWindowMs;
    const from = this.#nowMs - windowMs;
    if (this.#shakeSamples.length > 0 && this.#shakeSamples[0].timeMs < cutoff) {
      this.#shakeSamples = this.#shakeSamples.filter((s) => s.timeMs >= cutoff);
    }

    let totalDistancePx = 0;
    let accX = 0;
    let lastDirX = 0;
    let reversalsX = 0;
    let accY = 0;
    let lastDirY = 0;
    let reversalsY = 0;

    for (let i = 0; i < this.#shakeSamples.length; i++) {
      const s = this.#shakeSamples[i];
      if (s.timeMs < from) continue;
      totalDistancePx += s.dist;

      accX += s.dx;
      if (Math.abs(accX) >= cfg.minSegmentPx) {
        const dir = accX > 0 ? 1 : -1;
        if (lastDirX !== 0 && dir !== lastDirX) reversalsX++;
        lastDirX = dir;
        accX = 0;
      }

      accY += s.dy;
      if (Math.abs(accY) >= cfg.minSegmentPx) {
        const dir = accY > 0 ? 1 : -1;
        if (lastDirY !== 0 && dir !== lastDirY) reversalsY++;
        lastDirY = dir;
        accY = 0;
      }
    }

    return {
      reversals: Math.max(reversalsX, reversalsY),
      totalDistancePx,
    };
  }

  /** The pointer moved without the pet reacting to it: later motion is measured from here. */
  syncPointer(x: number, y: number): void {
    this.#pointerX = this.#anchorX = x;
    this.#pointerY = this.#anchorY = y;
  }

  /** Clears buffered shake samples (e.g. while chasing a thrown toy). */
  forgetShake(): void {
    this.#shakeSamples = [];
  }

  /** Ends wake_up/stretch early without clearing an active loading or drag_toy flag. */
  cancelWake(): StateSnapshot {
    if (this.#state === "wake_up" || this.#state === "stretch") {
      this.#enterState(this.#dragging ? "drag_toy" : this.#loadingActive ? "loading" : "idle", { emitSound: false });
    }
    return this.getSnapshot();
  }

  step(event: StateMachineEvent): StateSnapshot {
    const dtMs = event.dtMs ?? 0;
    this.#sound = null;

    // 1. Reset
    if (event.type === "reset") {
      return this.reset();
    }

    // 2. Advance clock & timed loading countdown
    this.#nowMs += dtMs;
    let transitionedByExpiry = false;
    if (this.#loadingActive && this.#loadingRemainingMs !== null) {
      this.#loadingRemainingMs -= dtMs;
      if (this.#loadingRemainingMs <= 0) {
        this.#loadingActive = false;
        this.#loadingRemainingMs = null;
        if (this.#state === "loading") {
          this.#returnToRestingState();
          transitionedByExpiry = true;
        }
      }
    }

    // 3. Control events
    if (event.type === "set_reduced_motion") {
      this.#reducedMotion = Boolean(event.enabled);
      if (this.#reducedMotion) {
        this.#shakeSamples = [];
        this.#dragging = false;
        this.#activePropId = null;
        this.#loadingActive = false;
        this.#loadingRemainingMs = null;
        this.#stillMs = 0;
        this.#enterState("idle", { emitSound: false });
      }
      return this.getSnapshot();
    }

    if (event.type === "force_state") {
      if (event.direction) this.#setDirection(event.direction);
      const rawDur = event.durationMs;
      // A timed drag ends by itself; only an open-ended one waits for drag_end.
      this.#dragging = event.state === "drag_toy" && !(rawDur != null && rawDur > 0);
      let durationOverride: number | null | undefined;
      if (rawDur === undefined || rawDur === null) {
        durationOverride = undefined; // defaultDurationMs (parity with C#/Swift)
      } else if (rawDur < 0) {
        durationOverride = null; // pinned indefinitely until interrupted/reset
      } else {
        durationOverride = rawDur;
      }
      if (event.state === "loading") {
        this.#loadingActive = true;
        this.#loadingRemainingMs = rawDur != null && rawDur > 0 ? rawDur : null;
      } else {
        this.#loadingActive = false;
        this.#loadingRemainingMs = null;
      }
      const st = STATE_MACHINE_CONSTANTS.stillness;
      this.#stillMs =
        event.state === "sit"
          ? st.sitAfterMs
          : event.state === "lie_down"
            ? st.lieDownAfterMs
            : event.state === "sleep"
              ? st.sleepAfterMs
              : 0;
      this.#enterState(event.state, {
        durationMsOverride: durationOverride,
        emitSound: true,
      });
      return this.getSnapshot();
    }

    // 4. Reduced motion guard
    if (this.#reducedMotion) {
      return this.getSnapshot();
    }

    // 5. Timed state expiry
    this.#stateElapsedMs += dtMs;
    if (this.#stateDurationMs !== null && this.#stateElapsedMs >= this.#stateDurationMs) {
      this.#returnToRestingState();
      transitionedByExpiry = true;
    }

    // 6. Dispatch input event
    let isStationary = false;
    const mv = STATE_MACHINE_CONSTANTS.movement;
    const sh = STATE_MACHINE_CONSTANTS.shake;
    const rl = STATE_MACHINE_CONSTANTS.roll;

    switch (event.type) {
      case "tick": {
        isStationary = true;
        break;
      }
      case "loading_start": {
        this.#loadingActive = true;
        this.#loadingRemainingMs =
          event.durationMs != null && event.durationMs > 0 ? event.durationMs : null;
        if (this.#currentPriority() <= STATE_DEFS.loading.priority) {
          this.#enterState("loading", {
            durationMsOverride: null,
            emitSound: this.#state !== "loading",
          });
        }
        break;
      }
      case "loading_end": {
        this.#loadingActive = false;
        this.#loadingRemainingMs = null;
        if (this.#state === "loading") {
          this.#returnToRestingState();
        }
        break;
      }
      case "drag_start": {
        this.#dragging = true;
        this.#activePropId = event.propId ?? "default";
        this.#stillMs = 0;
        if (this.#currentPriority() < STATE_DEFS.drag_toy.priority) {
          this.#enterState("drag_toy", { emitSound: true });
        }
        break;
      }
      case "drag_end": {
        this.#dragging = false;
        this.#activePropId = null;
        if (this.#state === "drag_toy") {
          this.#returnToRestingState();
        }
        break;
      }
      case "mouse_down": {
        const target = MOUSE_BUTTON_MAP[event.button];
        if (!target) throw new Error(`Unknown mouse button: ${String(event.button)}`);
        if (this.#currentPriority() <= STATE_DEFS[target].priority) {
          this.#enterState(target, { emitSound: true });
        }
        break;
      }
      case "voice_trigger": {
        if (this.#currentPriority() <= STATE_DEFS.voice.priority) {
          const muted = event.volume !== undefined && event.volume <= 0;
          this.#enterState("voice", {
            emitSound: !muted,
            soundOverride: muted ? null : "voice",
          });
        }
        break;
      }
      case "wheel": {
        const deltaY = event.deltaY ?? 0;
        if (deltaY !== 0 && this.#currentPriority() <= STATE_DEFS.roll.priority) {
          const dAngle = deltaY * rl.degPerWheelUnit;
          this.#rollAngleDeg = (((this.#rollAngleDeg + dAngle) % 360) + 360) % 360;
          this.#rollDirection = deltaY > 0 ? 1 : -1;
          const effDt = Math.max(dtMs, rl.minDtMsForSpeed);
          const rawSpeed = (dAngle / effDt) * 1000;
          this.#rollSpeedDegPerSec = Math.max(
            -rl.maxSpeedDegPerSec,
            Math.min(rl.maxSpeedDegPerSec, rawSpeed)
          );
          this.#stillMs = 0;
          if (this.#state === "roll") {
            this.#stateElapsedMs = 0;
            this.#stateDurationMs = rl.holdMs;
          } else {
            this.#enterState("roll", { durationMsOverride: rl.holdMs, emitSound: true });
          }
        }
        break;
      }
      case "pointer_move": {
        let dx = 0;
        let dy = 0;
        let dist = 0;
        let speedPxPerSec = 0;
        if (!this.#hasPointer) {
          this.#hasPointer = true;
          this.#pointerX = event.x;
          this.#pointerY = event.y;
          this.#anchorX = event.x;
          this.#anchorY = event.y;
        } else {
          dx = event.x - this.#pointerX;
          dy = event.y - this.#pointerY;
          dist = Math.hypot(dx, dy);
          this.#pointerX = event.x;
          this.#pointerY = event.y;
          speedPxPerSec = dtMs > 0 ? (dist / dtMs) * 1000 : 0;
        }

        const leashX = event.x - this.#anchorX;
        const leashY = event.y - this.#anchorY;
        const leash = Math.hypot(leashX, leashY);
        const taut = leash > mv.directionLeashPx;
        if ((dist >= mv.directionMinDeltaPx || taut) && leash >= mv.directionMinDeltaPx) {
          this.#turnTo(leashX, leashY, dist);
        }
        if (taut) {
          this.#anchorX = event.x - (leashX / leash) * mv.directionLeashPx;
          this.#anchorY = event.y - (leashY / leash) * mv.directionLeashPx;
        }

        if (dist > 0 && this.#state !== "spin_fall") {
          this.#shakeSamples.push({ timeMs: this.#nowMs, dx, dy, dist });
          const hard = this.#evaluateShake(sh.hardWindowMs);
          if (hard.reversals >= sh.hardMinReversals && hard.totalDistancePx >= sh.hardMinDistancePx) {
            this.#enterState("spin_fall", { emitSound: true });
            return this.getSnapshot();
          }
          const { reversals, totalDistancePx } = this.#evaluateShake(sh.windowMs);
          if (
            reversals >= sh.gentleMinReversals &&
            totalDistancePx >= sh.gentleMinDistancePx &&
            this.#nowMs >= this.#purrCooldownUntilMs &&
            this.#currentPriority() < STATE_DEFS.purr_turn.priority
          ) {
            this.#enterState("purr_turn", { emitSound: true });
            return this.getSnapshot();
          }
        }

        if (dist < mv.movementActiveThresholdPx) {
          isStationary = true;
        } else {
          if (this.#state === "sleep") {
            if (dist >= mv.wakeMovementThresholdPx) {
              this.#noMoveMs = 0;
              this.#enterState("wake_up", { emitSound: true });
            }
          } else if (this.#currentPriority() <= STATE_DEFS.run.priority) {
            this.#stillMs = 0;
            let target: SkinState = this.#state;
            if (speedPxPerSec >= mv.runSpeedPxPerSec) {
              this.#noMoveMs = 0;
              target = "run";
            } else if (this.#state === "run" && speedPxPerSec >= mv.runToWalkSpeedPxPerSec) {
              this.#noMoveMs = 0;
              target = "run";
            } else if (speedPxPerSec >= mv.walkSpeedPxPerSec) {
              this.#noMoveMs = 0;
              target = "walk";
            } else if (this.#state === "sit" || this.#state === "lie_down") {
              if (dist >= mv.wakeMovementThresholdPx) {
                this.#noMoveMs = 0;
                target = "idle";
              }
            } else if (this.#state === "walk" || this.#state === "run") {
              isStationary = true;
            }
            if (!isStationary && target !== this.#state) {
              this.#enterState(target, { emitSound: true });
            }
          }
        }
        break;
      }
      default: {
        const neverEv: never = event;
        throw new Error(`Unknown event type: ${String((neverEv as { type?: string }).type)}`);
      }
    }

    // 7. Stationary progression (locomotion stop grace & stillness chain)
    if (isStationary && !transitionedByExpiry) {
      if (this.#state === "walk" || this.#state === "run") {
        this.#noMoveMs += dtMs;
        if (this.#stateDurationMs === null && this.#noMoveMs >= mv.locomotionStopGraceMs) {
          this.#returnToRestingState();
        }
      } else if (isPassiveState(this.#state)) {
        this.#stillMs += dtMs;
        const st = STATE_MACHINE_CONSTANTS.stillness;
        if (this.#stillMs >= st.sleepAfterMs && this.#state !== "sleep") {
          this.#enterState("sleep", { emitSound: true });
        } else if (
          this.#stillMs >= st.lieDownAfterMs &&
          this.#stillMs < st.sleepAfterMs &&
          this.#state !== "lie_down"
        ) {
          this.#enterState("lie_down", { emitSound: true });
        } else if (
          this.#stillMs >= st.sitAfterMs &&
          this.#stillMs < st.lieDownAfterMs &&
          this.#state !== "sit"
        ) {
          this.#enterState("sit", { emitSound: true });
        }
      }
    }

    return this.getSnapshot();
  }
}
