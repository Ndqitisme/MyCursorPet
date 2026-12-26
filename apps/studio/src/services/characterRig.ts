/**
 * Poses and skeleton of the project's own characters.
 * Port of tools/pet-forge/muc_rig.py (poses, frame_specs, build), which stays the source for the shipped skins: change both together.
 *
 * Character space: x = its left, y = up, z = forward.
 */
import type { CanonicalView5 } from '@mycursorpet/web';
import type { CharacterDesign } from './characterDesign';

export type Vec = number[];
/** Row-major 3 x 3 */
export type Mat = [Vec, Vec, Vec];
export type EyeMode = 'open' | 'closed' | 'happy' | 'dizzy';
/** seq: one position for the whole clip; frame: every frame centred and on the ground; center: the middle of the body stays still. */
export type LockMode = 'seq' | 'frame' | 'center';

/** hr / br = head / body rotation (yaw, pitch, roll); tail = (elevation, bend, tip curl, azimuth, azimuth bend); curl = (FL, FR, HL, HR) */
type Joint = 'pelvis' | 'chest' | 'head' | 'hr' | 'br' | 'FL' | 'FR' | 'HL' | 'HR' | 'tail' | 'open' | 'mouth' | 'ear' | 'curl';
export type Pose = Record<Joint, Vec>;
type PosePart = Partial<Pose>;

export interface FrameSpec {
  pose: Pose;
  yaw: number;
  eyes: EyeMode;
  ball: Vec | null;
}
export interface Clip {
  frames: number;
  views: readonly CanonicalView5[];
  shadow: boolean;
  lock: LockMode;
  frame: (view: CanonicalView5, index: number, design?: CharacterDesign) => FrameSpec;
}

const { sin, cos, abs, max, min, exp, PI, hypot } = Math;
const TAU = 2 * PI;
export const VIEW_YAW: Record<CanonicalView5, number> = { S: 0, SW: 45, W: 90, NW: 135, N: 180 };
const VIEWS = Object.keys(VIEW_YAW) as CanonicalView5[];

const plus = (a: Vec, b: Vec): Vec => a.map((v, i) => v + b[i]!);
const minus = (a: Vec, b: Vec): Vec => a.map((v, i) => v - b[i]!);
const times = (a: Vec, k: number): Vec => a.map((v) => v * k);
const norm = (a: Vec): number => hypot(...a);
export const apply = (m: Mat, v: Vec): Vec => m.map((r) => r[0]! * v[0]! + r[1]! * v[1]! + r[2]! * v[2]!);
export const transpose = (m: Mat): Mat => [0, 1, 2].map((i) => m.map((r) => r[i]!)) as Mat;
export const mul = (a: Mat, b: Mat): Mat => transpose(transpose(b).map((c) => apply(a, c)) as Mat);

export function rot(yaw = 0, pitch = 0, roll = 0): Mat {
  const [cy, sy, cp, sp, cr, sr] = [cos(yaw), sin(yaw), cos(pitch), sin(pitch), cos(roll), sin(roll)];
  return mul(mul([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]], [[1, 0, 0], [0, cp, -sp], [0, sp, cp]]), [[cr, -sr, 0], [sr, cr, 0], [0, 0, 1]]);
}

const smooth = (x: number): number => {
  const t = min(max(x, 0), 1);
  return t * t * (3 - 2 * t);
};
/** Eased 0..1 progress of t through [a, b]. */
const seg = (t: number, a: number, b: number): number => smooth((t - a) / (b - a));
const hold = (t: number, a: number, b: number, c: number, d: number): number => seg(t, a, b) * (1 - seg(t, c, d));

const add = (p: Pose, part: PosePart): Pose => {
  const out = { ...p };
  for (const k of Object.keys(part) as Joint[]) out[k] = plus(p[k], part[k]!);
  return out;
};
const mix = (a: Pose, b: Pose, w: number): Pose =>
  Object.fromEntries((Object.keys(a) as Joint[]).map((k) => [k, plus(times(a[k], 1 - w), times(b[k], w))])) as Pose;

// ---------------------------------------------------------------- poses
const STAND: Pose = {
  pelvis: [0, .43, -.27], chest: [0, .44, .20], head: [0, .81, .39], hr: [0, 0, 0], br: [0, 0, 0],
  FL: [.14, .065, .24], FR: [-.14, .065, .24], HL: [.15, .065, -.31], HR: [-.15, .065, -.31],
  tail: [1.15, .05, .42, 0, 0], open: [1], mouth: [0], ear: [0], curl: [0, 0, 0, 0],
};
const SIT: Pose = {
  ...STAND, pelvis: [0, .28, -.16], chest: [0, .50, .06], head: [0, .90, .17], FL: [.09, .065, .22], FR: [-.09, .065, .22],
  HL: [.20, .065, .06], HR: [-.20, .065, .06], tail: [-.9, .05, .5, .75, .17],
};
const LIE: Pose = {
  ...STAND, pelvis: [0, .22, -.26], chest: [0, .23, .14], head: [0, .47, .34], FL: [.13, .065, .42], FR: [-.13, .065, .42],
  HL: [.23, .065, -.12], HR: [-.23, .065, -.12], tail: [-.8, .04, .3, .7, .20], open: [.62],
};
const SLEEP: Pose = {
  ...LIE, head: [.02, .28, .32], hr: [.12, .12, .16], FL: [.13, .065, .30], FR: [-.13, .065, .30], open: [0], ear: [.35], tail: [-.8, .04, .1, .8, .27],
};
const STRETCH: Pose = {
  ...STAND, pelvis: [0, .47, -.26], chest: [0, .23, .22], head: [0, .40, .46], hr: [0, -.18, 0], FL: [.14, .065, .60], FR: [-.14, .065, .60],
  tail: [1.35, .04, .40, 0, 0], open: [0], ear: [.4],
};
const TUCK: Pose = {
  ...STAND, pelvis: [0, .30, -.10], chest: [0, .35, 0], head: [0, .36, .11], hr: [0, .36, 0], FL: [.12, .20, .15], FR: [-.12, .20, .15],
  HL: [.14, .16, -.02], HR: [-.14, .16, -.02], tail: [-1.25, .02, 0, .95, .24], ear: [0], curl: [.95, .95, .95, .95],
};
const BACK: Pose = {
  ...STAND, br: [0, 0, 2.85], pelvis: [0, .34, -.25], chest: [0, .34, .16], head: [0, .31, .42], hr: [-.75, .25, 0], FL: [.16, -.02, .22],
  FR: [-.16, .02, .18], HL: [.17, -.02, -.28], HR: [-.17, .03, -.32], tail: [-.55, 0, -.5, 1.0, .06], ear: [1],
};

/** Whether a Studio design represents a rabbit (paired-hop gait & folded roll ears). */
export function isRabbitDesign(design?: CharacterDesign): boolean {
  return Boolean(design && design.tail === 'puff' && (design.ears === 'tall' || design.ears === 'lop'));
}

/** Constant-speed stance + C1 velocity-matched cubic Hermite swing + front-loaded lift + wrist curl. */
function stepCurve(phase: number, stride: number, duty: number, lift: number, inward = 0): [number, number, number, number] {
  const q = ((phase % 1) + 1) % 1;
  const r = (1 - duty) / duty;
  let peak = 1;
  if (r > 0.5) {
    const disc = max(0, 1 - (4 * r) / (6 * (1 + r)));
    const wp = 0.5 * (1 - Math.sqrt(disc));
    const h00 = 2 * wp ** 3 - 3 * wp ** 2 + 1;
    const h01 = 3 * wp ** 2 - 2 * wp ** 3;
    peak = abs(-h00 + h01 - 2 * r * wp * (wp - 1) * (2 * wp - 1));
  }
  const amp = stride / peak;
  if (q < duty) return [0, 0, amp * (1 - (2 * q) / duty), 0];
  const w = (q - duty) / (1 - duty);
  const h00 = 2 * w ** 3 - 3 * w ** 2 + 1;
  const h01 = 3 * w ** 2 - 2 * w ** 3;
  const m = -2 * amp * r;
  const dz = h00 * -amp + h01 * amp + m * w * (w - 1) * (2 * w - 1);
  const dy = lift * (sin(PI * (w ** 0.85)) ** 1.25);
  const curl = sin(PI * (w ** 0.7)) ** 2;
  const dxIn = inward * sin(PI * w);
  return [dxIn, dy, dz, curl];
}

/** Walk: articulated 4-beat stride. Run: rotary gallop. Rabbit: paired-hop bunny gait. */
function gait(t: number, run = false, rabbit = false): Pose {
  const offs = rabbit
    ? (run ? { HL: 0, HR: .03, FL: .48, FR: .54 } : { HL: 0, HR: .03, FL: .52, FR: .58 })
    : (run ? { HL: 0, HR: .07, FR: .43, FL: .51 } : { HL: 0, FL: .25, HR: .50, FR: .75 });
  const duties = rabbit
    ? (run ? { HL: .30, HR: .30, FL: .28, FR: .28 } : { HL: .44, HR: .44, FL: .40, FR: .40 })
    : (run ? { HL: .27, HR: .27, FL: .27, FR: .27 } : { HL: .62, HR: .62, FL: .62, FR: .62 });
  const strides = rabbit
    ? (run ? { HL: .34, HR: .34, FL: .34, FR: .34 } : { HL: .25, HR: .25, FL: .23, FR: .23 })
    : (run ? { HL: .34, HR: .34, FL: .34, FR: .34 } : { HL: .22, HR: .22, FL: .22, FR: .22 });
  const lifts = rabbit
    ? (run ? { HL: .180, HR: .180, FL: .195, FR: .195 } : { HL: .135, HR: .135, FL: .150, FR: .150 })
    : (run ? { HL: .170, HR: .170, FL: .190, FR: .190 } : { HL: .120, HR: .120, FL: .135, FR: .135 });
  const inward = rabbit ? (run ? .012 : .014) : (run ? .015 : .022);

  const feet: PosePart = {};
  const curls: Vec = [0, 0, 0, 0];
  (['FL', 'FR', 'HL', 'HR'] as const).forEach((n, idx) => {
    const sSide = n[1] === 'L' ? 1 : -1;
    const [dxIn, dy, dz, c] = stepCurve(t + offs[n], strides[n], duties[n], lifts[n], inward);
    feet[n] = [-sSide * dxIn, dy, dz];
    curls[idx] = c;
  });
  const p = add(STAND, { ...feet, curl: curls });

  if (rabbit) {
    if (run) {
      const c = cos(TAU * (t - .34));
      const a = .5 + .5 * cos(2 * TAU * t - .74);
      return add(p, {
        pelvis: [0, .060 * a + .075 * cos(TAU * (t - .78)), -.075 * c],
        chest: [0, .060 * a + .070 * cos(TAU * (t - .26)), .080 * c + .03],
        head: [0, .052 * a + .065 * cos(TAU * (t - .30)) - .02, .080 * c + .06],
        br: [0, .11 * cos(TAU * (t - .52)), .03 * sin(TAU * t)],
        hr: [0, -.09 * cos(TAU * (t - .52)) + .04, -.02 * sin(TAU * t)],
        ear: [.85 + .24 * cos(TAU * (t - .36))],
      });
    }
    const c = cos(TAU * (t - .35));
    return add(p, {
      pelvis: [.008 * sin(TAU * t), .015 + .070 * cos(TAU * (t - .72)), -.045 * c],
      chest: [-.006 * sin(TAU * t), .012 + .065 * cos(TAU * (t - .28)), .045 * c],
      head: [.004 * sin(TAU * t), .012 + .068 * cos(TAU * (t - .33)), .045 * c],
      br: [0, .075 * cos(TAU * (t - .55)), .03 * sin(TAU * t)],
      hr: [0, .05 - .10 * cos(TAU * (t - .24)), -.02 * sin(TAU * t)],
      ear: [.36 + .28 * cos(TAU * (t - .38))],
    });
  }

  if (run) {
    const c = cos(TAU * (t - .36));
    const a = .5 + .5 * cos(2 * TAU * t - .74);
    return add(p, {
      pelvis: [0, .050 * a + .055 * cos(TAU * (t - .86)), -.068 * c],
      chest: [0, .050 * a + .050 * cos(TAU * (t - .30)), .075 * c + .03],
      head: [0, .042 * a + .040 * cos(TAU * (t - .34)) - .03, .075 * c + .07],
      br: [0, .095 * cos(TAU * (t - .58)), .045 * cos(TAU * (t - .35))],
      hr: [0, -.075 * cos(TAU * (t - .58)) + .05, -.030 * cos(TAU * (t - .40))],
      tail: [-.38 + .22 * cos(TAU * (t - .16)), 0, .14, .12 * cos(TAU * (t - .45)), .03 * cos(TAU * (t - .68))],
      ear: [.68 + .14 * cos(TAU * (t - .62))],
    });
  }

  return add(p, {
    pelvis: [.018 * cos(TAU * (t - .31)), .022 * cos(2 * TAU * t - .62), 0],
    chest: [.016 * cos(TAU * (t - .56)), .022 * cos(2 * TAU * t - 1.12), 0],
    head: [.010 * cos(TAU * (t - .56)), .020 * cos(2 * TAU * t - 1.28), 0],
    br: [.045 * cos(TAU * (t - .50)), 0, .085 * cos(TAU * (t - .38))],
    hr: [-.045 * cos(TAU * (t - .50)), .045 + .038 * cos(2 * TAU * t - .20), -.040 * cos(TAU * (t - .60))],
    tail: [.04 * cos(2 * TAU * t - .50), 0, .06 * cos(TAU * (t - .55)), .22 * cos(TAU * (t - .45)), .045 * cos(TAU * (t - .68))],
    ear: [.08 + .06 * cos(2 * TAU * t - .45)],
  });
}

function breathe(p: Pose, t: number, k = 1): Pose {
  const s = sin(TAU * t);
  const sHd = sin(TAU * t - .35);
  return add(p, {
    pelvis: [.005 * k * s, 0, 0],
    chest: [0, .011 * k * s, 0],
    head: [0, .015 * k * sHd, 0],
    tail: [0, 0, .035 * s, .16 * sin(TAU * t + .8), .025 * sin(TAU * t + .1)],
  });
}

/** Cursor-targeted paw swipe at yaw=45 (SW). side = +1 is left_paw (FL), side = -1 is right_paw (FR). */
function swipe(t: number, side: 1 | -1): Pose {
  const wUp = seg(t, 0, 0.20) * (1 - seg(t, 0.24, 0.36));
  const wHit = seg(t, 0.24, 0.38) * (1 - seg(t, 0.52, 0.86));
  const recU = seg(t, 0.52, 0.96);
  const recoilLift = 0.11 * sin(PI * recU);
  const wBase = max(0, 1 - wUp - wHit);
  const wSum = wBase + wUp + wHit;

  const isLeft = side > 0;
  const paw: 'FL' | 'FR' = isLeft ? 'FL' : 'FR';
  const pawUp: Vec = isLeft ? [0.30, 0.48, 0.24] : [-0.28, 0.48, 0.28];
  const pawHit: Vec = [0, 0.065, 0.58];
  const pawPos: Vec = [0, 1, 2].map(
    (i) => (STAND[paw][i]! * wBase + pawUp[i]! * wUp + pawHit[i]! * wHit) / wSum + (i === 1 ? recoilLift : 0)
  );
  const pawCurl = 0.85 * wUp + 0.45 * sin(PI * recU);
  const base: Pose = { ...STAND, [paw]: pawPos, curl: isLeft ? [pawCurl, 0, 0, 0] : [0, pawCurl, 0, 0] };

  if (isLeft) {
    return add(base, {
      br: [0.38 * wUp - 0.05 * wHit, -0.07 * wUp + 0.07 * wHit, -0.06 * wUp + 0.05 * wHit],
      chest: [0.015 * wUp, 0.04 * wUp - 0.055 * wHit, -0.02 * wUp + 0.11 * wHit],
      head: [0.01 * wUp, 0.03 * wUp - 0.055 * wHit, -0.02 * wUp + 0.11 * wHit],
      hr: [-0.24 * wUp + 0.06 * wHit, -0.08 * wUp + 0.18 * wHit, -0.08 * wUp + 0.04 * wHit],
      tail: [0.08 * wUp + 0.14 * wHit, 0, 0, -0.26 * wUp + 0.16 * wHit, 0],
      ear: [0.28 * wHit],
    });
  }
  return add(base, {
    br: [-0.14 * wUp + 0.10 * wHit, -0.06 * wUp + 0.08 * wHit, 0.09 * wUp - 0.05 * wHit],
    chest: [-0.015 * wUp, 0.035 * wUp - 0.055 * wHit, -0.02 * wUp + 0.11 * wHit],
    head: [-0.01 * wUp, 0.025 * wUp - 0.055 * wHit, -0.02 * wUp + 0.11 * wHit],
    hr: [0.14 * wUp - 0.06 * wHit, -0.08 * wUp + 0.18 * wHit, 0.10 * wUp - 0.04 * wHit],
    tail: [0.08 * wUp + 0.14 * wHit, 0, 0, 0.26 * wUp - 0.16 * wHit, 0],
    ear: [0.28 * wHit],
  });
}

/** Sits and bats the bell ball from paw to paw. */
function bat(t: number): Pose {
  const x = cos(TAU * t), l = max(x, 0) ** 2, r = max(-x, 0) ** 2;
  return add(breathe(SIT, t), {
    FL: [.12 * l, .10 * l, .10 * l], FR: [-.12 * r, .10 * r, .10 * r], hr: [.26 * x, .20, .05 * x], head: [.02 * x, -.03, .03],
  });
}

/** MMB leap-pounce at yaw=45 (SW): crouch coil -> high rear-up -> forward double-paw slam onto (±0.09, 0.065, +0.58) -> rebound. */
function both(t: number): Pose {
  const coil = hold(t, 0, 0.08, 0.10, 0.16);
  const wRear = seg(t, 0.11, 0.22) * (1 - seg(t, 0.28, 0.37));
  const wSlam = seg(t, 0.30, 0.40) * (1 - seg(t, 0.54, 0.80));
  const rebU = seg(t, 0.58, 0.96);
  const rebound = sin(PI * rebU);

  const wBase = max(0, 1 - wRear - wSlam);
  const wSum = wBase + wRear + wSlam;
  const flRear: Vec = [0.32, 0.55, 0.20], frRear: Vec = [-0.32, 0.55, 0.20];
  const flSlam: Vec = [0.09, 0.065, 0.58], frSlam: Vec = [-0.09, 0.065, 0.58];
  const blendPaw = (st: Vec, r: Vec, s: Vec): Vec =>
    [0, 1, 2].map((i) => (st[i]! * wBase + r[i]! * wRear + s[i]! * wSlam) / wSum + (i === 1 ? 0.09 * rebound : i === 2 ? -0.05 * coil : 0));
  const frontCurl = 0.75 * wRear + 0.45 * rebound;
  const base: Pose = {
    ...STAND,
    FL: blendPaw(STAND.FL, flRear, flSlam),
    FR: blendPaw(STAND.FR, frRear, frSlam),
    open: [1 + 0.12 * wRear],
    curl: [frontCurl, frontCurl, 0.25 * wRear, 0.25 * wRear],
  };

  return add(base, {
    br: [0.42 * wRear, -0.25 * wRear + 0.16 * wSlam, 0],
    pelvis: [0, -0.085 * coil + 0.02 * wRear - 0.04 * wSlam + 0.04 * rebound, -0.03 * coil + 0.06 * wSlam],
    chest: [0, -0.105 * coil + 0.13 * wRear - 0.135 * wSlam + 0.045 * rebound, -0.02 * coil - 0.04 * wRear + 0.13 * wSlam],
    head: [0, -0.125 * coil + 0.14 * wRear - 0.145 * wSlam + 0.04 * rebound, -0.01 * coil - 0.05 * wRear + 0.14 * wSlam],
    hr: [-0.22 * wRear, 0.10 * coil + 0.18 * wRear + 0.28 * wSlam, 0],
    HL: [0, 0.03 * wRear, -0.04 * wRear],
    HR: [0, 0.03 * wRear, -0.04 * wRear],
    tail: [-0.45 * coil - 0.18 * wRear + 0.42 * wSlam, 0, 0.12 * wSlam, 0, 0],
    ear: [0.35 * coil + 0.45 * wRear + 0.55 * wSlam],
  });
}

/** Cute spherical forward somersault with world-up crown bounce and dynamic ear flop. */
function rollPose(t: number, rabbit = false): Pose {
  const theta = TAU * t;
  const a = (0.5 + 0.5 * cos(theta - 2.27)) ** 1.5;
  const bounce = 0.035 * a;
  const bVec: Vec = [0, bounce * cos(theta), -bounce * sin(theta)];
  const earV = rabbit ? 0.68 + 0.52 * a : 0.22 + 0.78 * a;
  return add(TUCK, {
    pelvis: bVec,
    chest: bVec,
    head: bVec,
    FL: bVec,
    FR: bVec,
    HL: bVec,
    HR: bVec,
    br: [0, theta, 0.015],
    hr: [0, 0, 0.06 * sin(theta)],
    ear: [earV],
  });
}

function voice(t: number): Pose {
  const k = hold(t, 0, .25, .8, 1);
  return add(STAND, { head: [0, .05 * k, .01], hr: [.10, -.26 * k, 0], mouth: [hold(t, .1, .3, .72, .95) * (.8 + .2 * cos(TAU * 3 * t))] });
}

function fall(t: number, rabbit = false): Pose {
  if (t < 0.62) {
    const u = t / 0.62;
    const decel = 1 - 0.45 * u;
    return add(gait((t * 4.5) % 1, false, rabbit), {
      br: [0, 0, 0.15 * decel * sin(TAU * 2.5 * t)],
      hr: [0.14 * decel * sin(TAU * 3 * t), 0, 0.18 * decel * sin(TAU * 2.5 * t)],
    });
  }
  const k = seg(t, 0.62, 0.84), w = sin(TAU * 3 * t) * (1 - seg(t, 0.86, 1));
  return add(mix(STAND, BACK, k), { FL: [0, 0.03 * w * k, 0], HR: [0, -0.03 * w * k, 0], hr: [0, 0, 0.08 * w] });
}

function pet(t: number): Pose {
  const a = sin(TAU * t);
  return add(breathe(STAND, t), {
    head: [.03 * a, .015 + .008 * sin(TAU * 4 * t), .02], hr: [.08 * a, -.16, .20 * a], chest: [.012 * a, .01, 0], tail: [.2, 0, 0, .1 * a, 0], ear: [.35],
  });
}

function wash(t: number): Pose {
  const k = hold(t, .04, .16, .84, .97), c = (max(t - .12, 0) / .76 * 2) % 1;
  const lick = hold(c, 0, .18, .30, .46), wipe = sin(PI * min(max((c - .38) / .56, 0), 1));
  return add(SIT, {
    FL: [.03 * k, (.44 + .16 * wipe) * k, (.14 - .04 * wipe) * k], head: [.02 * k, (-.05 - .02 * lick) * k, .03 * k],
    hr: [.10 * k, (.18 + .12 * lick - .06 * wipe) * k, -.22 * k], ear: [.5 * wipe * k],
  });
}

function knead(t: number): Pose {
  const k = hold(t, .05, .16, .84, .96), a = sin(TAU * 4 * t);
  const lift = (s: number): Vec => [0, .11 * max(s * a, 0) * k, .05 * max(s * a, 0) * k];
  return add(STAND, {
    chest: [.02 * a * k, -.07 * k, 0], head: [.02 * a * k, -.11 * k, .02], hr: [0, .10 * k, .08 * a * k], tail: [.2 * k, 0, 0, .3 * a * k, 0], FL: lift(1), FR: lift(-1),
  });
}

function scratch(t: number): Pose {
  const k = hold(t, .04, .16, .66, .78), kick = max(sin(TAU * 7.5 * (t - .18)), 0) * hold(t, .16, .24, .62, .70);
  const shake = hold(t, .79, .83, .91, .96) * sin(TAU * 18 * (t - .79));
  return add(SIT, {
    HL: [.08 * k, (.36 + .07 * kick) * k, .08 * k], head: [.07 * k, -.10 * k, .02], hr: [.25 * shake, .10 * k, -.42 * k - .04 * kick + .3 * shake],
    chest: [-.02 * k, -.02 * k, 0], ear: [.5 * k],
  });
}

function bug(t: number): Pose {
  const k = hold(t, .03, .12, .78, .90), sweep = sin(TAU * 1.25 * (t - .05));
  const reach = (c: number): Vec => {
    const h = exp(-(((t - c) / .045) ** 2));
    return [0, .40 * h, .12 * h];
  };
  return add(SIT, {
    head: [.03 * sweep * k, .03 * k, -.02 * k], hr: [.34 * sweep * k, -.34 * k, .10 * sweep * k], tail: [0, 0, .2 * k, .2 * sweep * k, 0], FL: reach(.45), FR: reach(.59),
  });
}

function pounce(t: number): Pose {
  const coil = hold(t, 0, .13, .20, .32), air = hold(t, .24, .36, .70, .82), land = exp(-(((t - .84) / .07) ** 2));
  const wig = coil * sin(TAU * 13 * t), low = coil + .7 * land;
  const front = [0, .16 * air, .26 * air], hind = [0, .07 * air, -.24 * air];
  return add(STAND, {
    pelvis: [.02 * wig, -.03 * coil - .07 * land + .02 * air, -.03 * air], chest: [0, -.16 * low + .04 * air, .06 * air],
    head: [0, -.26 * low - .04 * air, .10 * air], hr: [0, .12 * coil, 0], tail: [-.7 * coil - .7 * air, 0, 0, .3 * wig, 0], ear: [.4 * coil],
    FL: front, FR: front, HL: hind, HR: hind,
  });
}

function startle(t: number): Pose {
  const pop = hold(t, 0, .12, .30, .52), hop = sin(PI * min(max((t - .05) / .34, 0), 1)), up = [0, .10 * hop, 0];
  return add(STAND, {
    pelvis: [0, .10 * pop + .10 * hop, .06 * pop], chest: [0, .05 * pop + .10 * hop, -.05 * pop], head: [0, .10 * hop, -.02 * pop],
    tail: [.4 * pop, 0, 0, 0, 0], ear: [.9 * pop], FL: up, FR: up, HL: up, HR: up,
  });
}

// ---------------------------------------------------------------- clips
interface ClipOptions {
  views?: readonly CanonicalView5[];
  /** Fixed camera angle; without it each view uses its own. */
  yaw?: number | ((t: number) => number);
  eyes?: EyeMode | ((t: number) => EyeMode);
  ball?: (t: number) => Vec;
  shadow?: boolean;
  lock?: LockMode;
  /** Repeating clips leave out the frame that equals the first one. */
  loop?: boolean;
}

function clip(frames: number, pose: (t: number, rabbit: boolean) => Pose, { views = ['S'], yaw, eyes = 'open', ball, shadow = true, lock = 'seq', loop = false }: ClipOptions): Clip {
  return {
    frames, views, shadow, lock,
    frame: (view, index, design) => {
      const t = index / (loop ? frames : frames - 1);
      return {
        pose: pose(t, isRabbitDesign(design)),
        yaw: typeof yaw === 'function' ? yaw(t) : (yaw ?? VIEW_YAW[view]),
        eyes: typeof eyes === 'function' ? eyes(t) : eyes,
        ball: ball ? ball(t) : null,
      };
    },
  };
}

const blink = (t: number): Vec => [1 - exp(-(((t - 1 / 3) / .068) ** 2))];
const earTwitch = (t: number): Vec => [.36 * exp(-(((t - 2 / 3) / .055) ** 2))];
const happy = (a: number, b: number) => (t: number): EyeMode => (a < t && t < b ? 'happy' : 'open');

/** Every state and act (act_<id>) with the frame counts and views of the shipped skins. */
export const CLIPS: Record<string, Clip> = {
  idle: clip(12, (t) => add({ ...breathe(STAND, t), open: blink(t) }, { ear: earTwitch(t), hr: [.03 * sin(TAU * t), .015 * sin(TAU * t - .4), 0] }), { views: VIEWS, loop: true }),
  walk: clip(16, (t, rabbit) => gait(t, false, rabbit), { views: VIEWS, loop: true }),
  run: clip(12, (t, rabbit) => gait(t, true, rabbit), { views: VIEWS, loop: true }),
  sit: clip(12, (t) => add({ ...breathe(SIT, t), open: blink(t) }, { ear: earTwitch(t) }), { yaw: 24, loop: true }),
  loading: clip(16, bat, { yaw: 0, ball: (t) => [.27 * cos(TAU * t), .115, .46], loop: true }),
  lie_down: clip(12, (t) => breathe(LIE, t), { yaw: 52, loop: true }),
  sleep: clip(12, (t) => breathe(SLEEP, t, 1.3), { yaw: 52, eyes: 'closed', loop: true }),
  wake_up: clip(14, (t) => ({ ...add(mix(SLEEP, STAND, seg(t, .15, .8)), { head: [0, .05 * sin(PI * seg(t, .5, 1)), 0] }), open: [seg(t, .1, .45)] }), {
    yaw: (t) => 52 - 52 * seg(t, .3, 1), lock: 'frame', eyes: (t) => (t < .12 ? 'closed' : 'open'),
  }),
  stretch: clip(18, (t) => mix(STAND, STRETCH, hold(t, 0, .35, .7, 1)), { yaw: (t) => 62 * hold(t, 0, .25, .78, 1), eyes: happy(.22, .82), lock: 'frame' }),
  left_paw: clip(12, (t) => swipe(t, 1), { yaw: 45 }),
  right_paw: clip(12, (t) => swipe(t, -1), { yaw: 45 }),
  both_paws: clip(16, both, { yaw: 45 }),
  drag_toy: clip(10, (t, rabbit) => add(gait(t, false, rabbit), { chest: [0, -.06, .02], head: [0, -.15, .07], hr: [0, .22, 0] }), {
    views: VIEWS, ball: (t) => [.02 * sin(TAU * t), .105 + .012 * abs(sin(TAU * t)), .56], loop: true,
  }),
  roll: clip(24, (t, rabbit) => rollPose(t, rabbit), { yaw: 62, eyes: 'happy', shadow: false, lock: 'seq', loop: true }),
  voice: clip(16, voice, { yaw: 30, eyes: happy(.12, .88) }),
  purr_turn: clip(32, (t, rabbit) => add(gait((t * 3) % 1, false, rabbit), { hr: [0, -.08, .10 * sin(TAU * 2 * t)], tail: [.15, 0, 0, 0, 0] }), { yaw: (t) => 360 * smooth(t), eyes: 'happy' }),
  spin_fall: clip(32, (t, rabbit) => fall(t, rabbit), {
    // Smooth decelerating 360° spin capped <= 21.3°/frame (zero Nyquist aliasing) + gentle flop settle
    yaw: (t) => {
      const u = min(t / 0.71, 1);
      return 360 * (1 - Math.pow(1 - u, 1.3)) + 52 * seg(t, 0.66, 0.88);
    },
    eyes: 'dizzy',
    lock: 'frame',
  }),
  act_pet: clip(22, pet, { yaw: 20, eyes: 'happy', loop: true }),
  act_wash: clip(28, wash, { yaw: 24, eyes: happy(.14, .86) }),
  act_knead: clip(28, knead, { yaw: 24, eyes: happy(.12, .88) }),
  act_ear_scratch: clip(30, scratch, { yaw: 24, eyes: happy(.14, .74) }),
  act_peek_bug: clip(28, bug, { yaw: 18 }),
  act_pounce: clip(14, pounce, { views: VIEWS, shadow: false }), // airborne: the runtime draws the shadow on the ground
  act_startle: clip(12, startle, { yaw: 12 }),
};

// ---------------------------------------------------------------- skeleton
/** What a shape is painted with; the numbers are used in characterShaders.ts. */
export const MATERIAL = { fur: 0, sock: 1, shin: 2, ball: 3, notch: 4, accessory: 5 } as const;
type Material = (typeof MATERIAL)[keyof typeof MATERIAL];

/** Rounded cone from a (radius ra) to b (radius rb), blended into the shapes before it over the distance k. */
export interface Capsule {
  a: Vec;
  b: Vec;
  ra: number;
  rb: number;
  k: number;
  material: Material;
}

const TAIL_SIZE = { slim: .9, long: 1, bushy: 1.7 };
const MUZZLE_LENGTH = { flat: 0, short: .35, medium: .6, long: .8 };
const ACCESSORY_THICKNESS = { scarf: .052, collar: .026, bow: .022 };
const FEET = ['FL', 'FR', 'HL', 'HR'] as const;
const SOCK_COUNT = { none: 0, one: 1, front: 2, all: 4 };

function knee(hip: Vec, foot: Vec, bend: number, l = .19): Vec {
  const d = minus(foot, hip), n = norm(d) + 1e-6;
  const a = min(n, 2 * l * .999) / 2, h = Math.sqrt(max(l * l - a * a, 0));
  const u = times(d, 1 / n), raw = [0, -u[2]!, u[1]!];
  const k = times(raw, 1 / (norm(raw) + 1e-6));
  return plus(plus(hip, times(u, a)), times(k, k[2]! * bend > 0 ? h : -h));
}

export function buildCapsules(p: Pose, design: CharacterDesign, ball: Vec | null): Capsule[] {
  const M = MATERIAL;
  const out: Capsule[] = [];
  const cap = (a: Vec, b: Vec, ra: number, rb: number, k = .05, material: Material = M.fur): void => void out.push({ a, b, ra, rb, k, material });
  const { pelvis: pe, chest: ch, head: hd } = p;
  const R = rot(...(p.hr as [number, number, number]));
  const H = (...v: Vec): Vec => plus(hd, apply(R, v));

  if (ball) cap(ball, plus(ball, [0, .001, 0]), .105, .105, .001, M.ball);
  cap(pe, ch, .235, .205, .06);
  cap(ch, plus(ch, times(minus(hd, ch), .7)), .17, .17, .08);
  cap(H(-.09, 0, 0), H(.09, 0, 0), .25, .25);
  cap(H(-.13, -.075, .05), H(.13, -.075, .05), .19, .19);
  const e = p.ear[0]!, muzzle = MUZZLE_LENGTH[design.muzzle];
  if (muzzle) cap(H(0, -.085, .17), H(0, -.095, .21 + .10 * muzzle), .115, .085 - .02 * muzzle, .05, M.sock);

  let nick: Vec | null = null;
  for (const s of [-1, 1]) {
    if (design.ears === 'cat' || design.ears === 'tall') {
      const up = design.ears === 'tall' ? 1.22 : 1;
      const mid = H(s * (.20 + .03 * e), .27 * up - .05 * e, -.03 - .05 * e), tip = H(s * (.235 + .09 * e), .385 * up - .13 * e, -.04 - .12 * e);
      cap(H(.155 * s, .13, -.01), mid, .135, .075, .03);
      cap(mid, tip, .075, .020, .02);
      if (s > 0) nick = plus(plus(mid, times(minus(tip, mid), .10)), apply(R, [.085, .01, 0]));
    } else if (design.ears === 'round') {
      cap(H(.20 * s, .20, -.02), H(.21 * s, .22 - .03 * e, -.03), .10, .10, .02);
    } else {
      const long = design.ears === 'lop';
      const side = H(s * .27, .13, -.02 - .06 * e), low = H(s * (.31 + .05 * e), long ? -.20 : -.03, .02 - .10 * e);
      cap(H(.14 * s, .20, -.02), side, .065, .080, .03);
      cap(side, low, .080, long ? .088 : .070, .02);
    }
  }

  FEET.forEach((n, i) => {
    const f = p[n], front = n[0] === 'F', s = n[1] === 'L' ? 1 : -1, sock = i < SOCK_COUNT[design.socks];
    const root = plus(front ? ch : pe, [.115 * s, -.06, front ? .02 : -.02]);
    const k = knee(root, f, front ? -1 : 1);
    cap(root, k, front ? .125 : .155, .088, .05);
    cap(k, f, .086, .076, .03, sock ? M.shin : M.fur);
    const c = p.curl?.[i] ?? 0;
    const th = c * 1.15;
    cap(f, plus(f, [0, -0.052 * sin(th), 0.052 * cos(th) - 0.014 * c]), .076, .070, .02, sock ? M.sock : M.fur);
  });

  if (design.accessory !== 'none') {
    const neck = minus(hd, ch), up = times(neck, 1 / norm(neck));
    const c = plus(plus(ch, times(up, .17)), [0, 0, .01]), fw = [0, -up[2]!, up[1]!];
    const thick = ACCESSORY_THICKNESS[design.accessory];
    const ring = Array.from({ length: 13 }, (_, i) => plus(c, times([cos(TAU * i / 12), fw[1]! * sin(TAU * i / 12), fw[2]! * sin(TAU * i / 12)], .205)));
    for (let i = 0; i < 12; i++) cap(ring[i]!, ring[i + 1]!, thick, thick, .012, M.accessory);
    const front = plus(c, times(fw, fw[2]! < 0 ? -.205 : .205));
    const at = (...v: Vec): Vec => plus(front, v);
    if (design.accessory === 'scarf') cap(at(.05, 0, .03), at(.09, -.17, .05), .045, .055, .012, M.accessory);
    else if (design.accessory === 'collar') cap(at(0, -.05, .03), at(0, -.055, .03), .042, .042, .005, M.sock);
    else for (const s of [-1, 1]) cap(at(.02 * s, -.01, .04), at(.11 * s, 0, .04), .022, .056, .01, M.accessory);
  }

  if (design.tail === 'puff') {
    const q = plus(pe, [0, .05, -.24]);
    cap(q, plus(q, [0, .02, -.02]), .105, .10, .02, M.sock);
  } else {
    let [el, , , az] = p.tail as [number, number, number, number];
    const [, bend, curl, , azb] = p.tail as [number, number, number, number, number];
    const n = 16, fat = TAIL_SIZE[design.tail], lift = abs(p.br[2]!) < .5;
    const r = (t: number): number => .062 + (.030 * fat + .05 * (fat - 1)) * sin(PI * min(1, .15 + t * .85));
    let q = plus(pe, [0, .09, -.17]);
    for (let i = 0; i < n; i++) {
      const t = i / (n - 1);
      el += bend * .6 + curl * max(t - .55, 0) / .45;
      az += azb * (.5 + t);
      const nq = plus(q, times([sin(az) * cos(el), sin(el), -cos(az) * cos(el)], .046));
      if (lift) nq[1] = max(nq[1]!, .085);
      cap(q, nq, r(t), r(min(t + 1 / n, 1)), .02, design.marks.tailTip && t > .68 ? M.sock : M.fur);
      q = nq;
    }
  }
  if (design.marks.notch && nick) cap(nick, nick, .042, .042, .01, M.notch);
  return out;
}
