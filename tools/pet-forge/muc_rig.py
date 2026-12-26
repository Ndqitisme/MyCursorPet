"""Skeletal 3D rig for the project's original characters, raymarched into sticker sprites.

A character is one STYLES entry (colours, ears, tail, pattern, accessory); the poses are shared.

Cat space: x = cat's left, y = up, z = forward. Every frame is posed from joints, so all
views show the same animal and the paws really step (no stretched still pictures).
"""
from __future__ import annotations

import math
import os
from concurrent.futures import ProcessPoolExecutor

os.environ.setdefault("OPENBLAS_NUM_THREADS", "1")   # one process per core already

import cv2
import numpy as np

FRAME, BASELINE, SS = 192, 168, 2
PAD = 48                         # extra raster margin, so a pose that is too big is detected instead of cut
SPAN = 2.02                      # cat-space units across one frame (fits tall ears/tails cleanly)
SPAN_BY_STATE = {"act_pounce": 2.12}   # full-stretch mid-air leap needs slightly wider horizontal fit
PITCH = math.radians(16)         # camera looks slightly down
VIEW_YAW = {"S": 0, "SW": 45, "W": 90, "NW": 135, "N": 180}
TAU = 2 * math.pi


def V(*a):
    return np.array(a, np.float32)


def rot(yaw=0.0, pitch=0.0, roll=0.0):
    cy, sy, cp, sp, cr, sr = math.cos(yaw), math.sin(yaw), math.cos(pitch), math.sin(pitch), math.cos(roll), math.sin(roll)
    y = np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])
    x = np.array([[1, 0, 0], [0, cp, -sp], [0, sp, cp]])
    z = np.array([[cr, -sr, 0], [sr, cr, 0], [0, 0, 1]])
    return (y @ x @ z).astype(np.float32)


def smooth(t):
    t = min(max(t, 0.0), 1.0)
    return t * t * (3 - 2 * t)


def seg(t, a, b):
    """Eased 0..1 progress of t through [a, b]."""
    return smooth((t - a) / (b - a))


def hold(t, a, b, c, d):
    """Smooth trapezoid envelope: rises over [a, b], falls over [c, d]."""
    return seg(t, a, b) * (1 - seg(t, c, d))


# ---------------------------------------------------------------- poses
# hr/br = head/body rotation (yaw, pitch, roll); tail = (elevation, bend, tip curl, azimuth, azimuth bend); curl = (FL, FR, HL, HR)
STAND = dict(pelvis=V(0, .43, -.27), chest=V(0, .44, .20), head=V(0, .81, .39), hr=V(0, 0, 0), br=V(0, 0, 0),
             FL=V(.14, .065, .24), FR=V(-.14, .065, .24), HL=V(.15, .065, -.31), HR=V(-.15, .065, -.31),
             tail=V(1.15, .05, .42, 0, 0), open=V(1), mouth=V(0), ear=V(0), curl=V(0, 0, 0, 0))


def P(base=STAND, **kw):
    return {**base, **{k: np.asarray(v, np.float32) for k, v in kw.items()}}


SIT = P(pelvis=(0, .28, -.16), chest=(0, .50, .06), head=(0, .90, .17), FL=(.09, .065, .22), FR=(-.09, .065, .22),
        HL=(.20, .065, .06), HR=(-.20, .065, .06), tail=(-.9, .05, .5, .75, .17))
LIE = P(pelvis=(0, .22, -.26), chest=(0, .23, .14), head=(0, .47, .34), FL=(.13, .065, .42), FR=(-.13, .065, .42),
        HL=(.23, .065, -.12), HR=(-.23, .065, -.12), tail=(-.8, .04, .3, .7, .20), open=[.62])
SLEEP = P(LIE, head=(.02, .28, .32), hr=(.12, .12, .16), FL=(.13, .065, .30), FR=(-.13, .065, .30), open=[0], ear=[.35],
          tail=(-.8, .04, .1, .8, .27))
STRETCH = P(pelvis=(0, .47, -.26), chest=(0, .23, .22), head=(0, .40, .46), hr=(0, -.18, 0), FL=(.14, .065, .60),
            FR=(-.14, .065, .60), tail=(1.35, .04, .40, 0, 0), open=[0], ear=[.4])
TUCK = P(pelvis=(0, .30, -.10), chest=(0, .35, .00), head=(0, .36, .11), hr=(0, .36, 0), FL=(.12, .20, .15), FR=(-.12, .20, .15),
         HL=(.14, .16, -.02), HR=(-.14, .16, -.02), tail=(-1.25, .02, 0, .95, .24), ear=[0], curl=(.95, .95, .95, .95))
REAR = P(br=(0, -.62, 0), head=(0, .74, .30), hr=(0, .48, 0), HL=(.17, .16, -.42), HR=(-.17, .16, -.42), tail=(.5, .05, .3, .2, .05))
BACK = P(br=(0, 0, 2.85), pelvis=(0, .34, -.25), chest=(0, .34, .16), head=(0, .31, .42), hr=(-.75, .25, 0), FL=(.16, -.02, .22),
         FR=(-.16, .02, .18), HL=(.17, -.02, -.28), HR=(-.17, .03, -.32), tail=(-.55, 0, -.5, 1.0, .06), ear=[1])


def mix(a, b, w):
    return {k: a[k] * (1 - w) + b[k] * w for k in a}


def add(p, **kw):
    return {**p, **{k: p[k] + np.asarray(v, np.float32) for k, v in kw.items()}}


def _step_curve(phase, stride, duty, lift, inward=0.0):
    """Constant-speed stance + C1 velocity-matched cubic Hermite swing + front-loaded lift + wrist curl."""
    q = phase % 1.0
    r = (1.0 - duty) / duty
    if r <= 0.5:
        peak = 1.0
    else:
        disc = max(0.0, 1.0 - 4.0 * r / (6.0 * (1.0 + r)))
        wp = 0.5 * (1.0 - math.sqrt(disc))
        h00 = 2.0 * wp ** 3 - 3.0 * wp ** 2 + 1.0
        h01 = 3.0 * wp ** 2 - 2.0 * wp ** 3
        peak = abs(-h00 + h01 - 2.0 * r * wp * (wp - 1.0) * (2.0 * wp - 1.0))
    amp = stride / peak
    if q < duty:
        return 0.0, 0.0, amp * (1.0 - 2.0 * q / duty), 0.0
    w = (q - duty) / (1.0 - duty)
    h00 = 2.0 * w ** 3 - 3.0 * w ** 2 + 1.0
    h01 = 3.0 * w ** 2 - 2.0 * w ** 3
    m = -2.0 * amp * r
    dz = h00 * (-amp) + h01 * amp + m * w * (w - 1.0) * (2.0 * w - 1.0)
    dy = lift * (math.sin(math.pi * (w ** 0.85)) ** 1.25)
    curl = math.sin(math.pi * (w ** 0.7)) ** 2
    dx_in = inward * math.sin(math.pi * w)
    return dx_in, dy, dz, curl


def gait(t, run=False, base=STAND, rabbit=False):
    """Walk: articulated 4-beat stride. Run: rotary gallop. Rabbit: paired-hop bunny gait."""
    if rabbit:
        if run:
            offs = dict(HL=0.0, HR=.03, FL=.48, FR=.54)
            duties = dict(HL=.30, HR=.30, FL=.28, FR=.28)
            strides = dict(HL=.34, HR=.34, FL=.34, FR=.34)
            lifts = dict(HL=.180, HR=.180, FL=.195, FR=.195)
            inward = .012
        else:
            offs = dict(HL=0.0, HR=.03, FL=.52, FR=.58)
            duties = dict(HL=.44, HR=.44, FL=.40, FR=.40)
            strides = dict(HL=.25, HR=.25, FL=.23, FR=.23)
            lifts = dict(HL=.135, HR=.135, FL=.150, FR=.150)
            inward = .014
    elif run:
        offs = dict(HL=0.0, HR=.07, FR=.43, FL=.51)
        duties = dict(HL=.27, HR=.27, FL=.27, FR=.27)
        strides = dict(HL=.34, HR=.34, FL=.34, FR=.34)
        lifts = dict(HL=.170, HR=.170, FL=.190, FR=.190)
        inward = .015
    else:
        offs = dict(HL=0.0, FL=.25, HR=.50, FR=.75)
        duties = dict(HL=.62, HR=.62, FL=.62, FR=.62)
        strides = dict(HL=.22, HR=.22, FL=.22, FR=.22)
        lifts = dict(HL=.120, HR=.120, FL=.135, FR=.135)
        inward = .022

    feet, curls = {}, [0.0, 0.0, 0.0, 0.0]
    order = ("FL", "FR", "HL", "HR")
    for idx, n in enumerate(order):
        s_side = 1.0 if n[1] == "L" else -1.0
        dx_in, dy, dz, c = _step_curve(t + offs[n], strides[n], duties[n], lifts[n], inward)
        feet[n] = (-s_side * dx_in, dy, dz)
        curls[idx] = c
    p = add(base, curl=curls, **feet)

    if rabbit:
        if run:
            c = math.cos(TAU * (t - .34))
            a = .5 + .5 * math.cos(2 * TAU * t - .74)
            return add(
                p,
                pelvis=(0, .060 * a + .075 * math.cos(TAU * (t - .78)), -.075 * c),
                chest=(0, .060 * a + .070 * math.cos(TAU * (t - .26)), .080 * c + .03),
                head=(0, .052 * a + .065 * math.cos(TAU * (t - .30)) - .02, .080 * c + .06),
                br=(0, .11 * math.cos(TAU * (t - .52)), .03 * math.sin(TAU * t)),
                hr=(0, -.09 * math.cos(TAU * (t - .52)) + .04, -.02 * math.sin(TAU * t)),
                ear=[.85 + .24 * math.cos(TAU * (t - .36))],
            )
        c = math.cos(TAU * (t - .35))
        return add(
            p,
            pelvis=(.008 * math.sin(TAU * t), .015 + .070 * math.cos(TAU * (t - .72)), -.045 * c),
            chest=(-.006 * math.sin(TAU * t), .012 + .065 * math.cos(TAU * (t - .28)), .045 * c),
            head=(.004 * math.sin(TAU * t), .012 + .068 * math.cos(TAU * (t - .33)), .045 * c),
            br=(0, .075 * math.cos(TAU * (t - .55)), .03 * math.sin(TAU * t)),
            hr=(0, .05 - .10 * math.cos(TAU * (t - .24)), -.02 * math.sin(TAU * t)),
            ear=[.36 + .28 * math.cos(TAU * (t - .38))],
        )

    if run:
        c = math.cos(TAU * (t - .36))
        a = .5 + .5 * math.cos(2 * TAU * t - .74)
        return add(
            p,
            pelvis=(0, .050 * a + .055 * math.cos(TAU * (t - .86)), -.068 * c),
            chest=(0, .050 * a + .050 * math.cos(TAU * (t - .30)), .075 * c + .03),
            head=(0, .042 * a + .040 * math.cos(TAU * (t - .34)) - .03, .075 * c + .07),
            br=(0, .095 * math.cos(TAU * (t - .58)), .045 * math.cos(TAU * (t - .35))),
            hr=(0, -.075 * math.cos(TAU * (t - .58)) + .05, -.030 * math.cos(TAU * (t - .40))),
            tail=(-.38 + .22 * math.cos(TAU * (t - .16)), 0, .14, .12 * math.cos(TAU * (t - .45)), .03 * math.cos(TAU * (t - .68))),
            ear=[.68 + .14 * math.cos(TAU * (t - .62))],
        )

    return add(
        p,
        pelvis=(.018 * math.cos(TAU * (t - .31)), .022 * math.cos(2 * TAU * t - .62), 0),
        chest=(.016 * math.cos(TAU * (t - .56)), .022 * math.cos(2 * TAU * t - 1.12), 0),
        head=(.010 * math.cos(TAU * (t - .56)), .020 * math.cos(2 * TAU * t - 1.28), 0),
        br=(.045 * math.cos(TAU * (t - .50)), 0, .085 * math.cos(TAU * (t - .38))),
        hr=(-.045 * math.cos(TAU * (t - .50)), .045 + .038 * math.cos(2 * TAU * t - .20), -.040 * math.cos(TAU * (t - .60))),
        tail=(.04 * math.cos(2 * TAU * t - .50), 0, .06 * math.cos(TAU * (t - .55)), .22 * math.cos(TAU * (t - .45)), .045 * math.cos(TAU * (t - .68))),
        ear=[.08 + .06 * math.cos(2 * TAU * t - .45)],
    )


def breathe(p, t, k=1.0):
    s = math.sin(TAU * t)
    s_hd = math.sin(TAU * t - .35)
    return add(
        p,
        pelvis=(.005 * k * s, 0, 0),
        chest=(0, .011 * k * s, 0),
        head=(0, .015 * k * s_hd, 0),
        tail=(0, 0, .035 * s, .16 * math.sin(TAU * t + .8), .025 * math.sin(TAU * t + .1)),
    )


def swipe(t, side):
    """Cursor-targeted paw swipe at yaw=45 (SW). side=+1 is left_paw (FL), side=-1 is right_paw (FR).

    Both paws land dead-on the exact same centerline forward cursor target (0, 0.065, +0.58):
    - left_paw (FL): opens torso +0.38 rad on windup, lifts near-side left paw high, snaps onto cursor.
    - right_paw (FR): stays aimed at cursor (zero away-turn), lifts far-side right paw high, reaches forward-inward onto cursor.
    """
    w_up = seg(t, 0.00, 0.20) * (1.0 - seg(t, 0.24, 0.36))
    w_hit = seg(t, 0.24, 0.38) * (1.0 - seg(t, 0.52, 0.86))
    rec_u = seg(t, 0.52, 0.96)
    recoil_lift = 0.11 * math.sin(math.pi * rec_u)
    w_base = max(0.0, 1.0 - w_up - w_hit)
    w_sum = w_base + w_up + w_hit

    is_left = side > 0
    paw = "FL" if is_left else "FR"
    paw_up = V(0.30, 0.48, 0.24) if is_left else V(-0.28, 0.48, 0.28)
    paw_hit = V(0.00, 0.065, 0.58)
    paw_pos = (STAND[paw] * w_base + paw_up * w_up + paw_hit * w_hit) / w_sum + V(0.0, recoil_lift, 0.0)
    paw_curl = 0.85 * w_up + 0.45 * math.sin(math.pi * rec_u)
    curls = [paw_curl, 0.0, 0.0, 0.0] if is_left else [0.0, paw_curl, 0.0, 0.0]

    p = P(STAND, **{paw: paw_pos}, curl=curls)
    if is_left:
        return add(
            p,
            br=(0.38 * w_up - 0.05 * w_hit, -0.07 * w_up + 0.07 * w_hit, -0.06 * w_up + 0.05 * w_hit),
            chest=(0.015 * w_up, 0.04 * w_up - 0.055 * w_hit, -0.02 * w_up + 0.11 * w_hit),
            head=(0.01 * w_up, 0.03 * w_up - 0.055 * w_hit, -0.02 * w_up + 0.11 * w_hit),
            hr=(-0.24 * w_up + 0.06 * w_hit, -0.08 * w_up + 0.18 * w_hit, -0.08 * w_up + 0.04 * w_hit),
            tail=(0.08 * w_up + 0.14 * w_hit, 0, 0, -0.26 * w_up + 0.16 * w_hit, 0),
            ear=[0.28 * w_hit],
        )
    return add(
        p,
        br=(-0.14 * w_up + 0.10 * w_hit, -0.06 * w_up + 0.08 * w_hit, 0.09 * w_up - 0.05 * w_hit),
        chest=(-0.015 * w_up, 0.035 * w_up - 0.055 * w_hit, -0.02 * w_up + 0.11 * w_hit),
        head=(-0.01 * w_up, 0.025 * w_up - 0.055 * w_hit, -0.02 * w_up + 0.11 * w_hit),
        hr=(0.14 * w_up - 0.06 * w_hit, -0.08 * w_up + 0.18 * w_hit, 0.10 * w_up - 0.04 * w_hit),
        tail=(0.08 * w_up + 0.14 * w_hit, 0, 0, 0.26 * w_up - 0.16 * w_hit, 0),
        ear=[0.28 * w_hit],
    )


def both_pounce(t):
    """MMB leap-pounce at yaw=45 (SW): crouch coil -> high rear-up -> forward double-paw slam onto (±0.09, 0.065, +0.58) -> rebound."""
    coil = hold(t, 0.00, 0.08, 0.10, 0.16)
    w_rear = seg(t, 0.11, 0.22) * (1.0 - seg(t, 0.28, 0.37))
    w_slam = seg(t, 0.30, 0.40) * (1.0 - seg(t, 0.54, 0.80))
    reb_u = seg(t, 0.58, 0.96)
    rebound = math.sin(math.pi * reb_u)

    w_base = max(0.0, 1.0 - w_rear - w_slam)
    w_sum = w_base + w_rear + w_slam
    fl_pos = (STAND["FL"] * w_base + V(0.32, 0.55, 0.20) * w_rear + V(0.09, 0.065, 0.58) * w_slam) / w_sum + V(0.0, 0.09 * rebound, -0.05 * coil)
    fr_pos = (STAND["FR"] * w_base + V(-0.32, 0.55, 0.20) * w_rear + V(-0.09, 0.065, 0.58) * w_slam) / w_sum + V(0.0, 0.09 * rebound, -0.05 * coil)
    front_curl = 0.75 * w_rear + 0.45 * rebound

    p = P(STAND, FL=fl_pos, FR=fr_pos, open=[1.0 + 0.12 * w_rear], curl=(front_curl, front_curl, 0.25 * w_rear, 0.25 * w_rear))
    return add(
        p,
        br=(0.42 * w_rear, -0.25 * w_rear + 0.16 * w_slam, 0),
        pelvis=(0, -0.085 * coil + 0.02 * w_rear - 0.04 * w_slam + 0.04 * rebound, -0.03 * coil + 0.06 * w_slam),
        chest=(0, -0.105 * coil + 0.13 * w_rear - 0.135 * w_slam + 0.045 * rebound, -0.02 * coil - 0.04 * w_rear + 0.13 * w_slam),
        head=(0, -0.125 * coil + 0.14 * w_rear - 0.145 * w_slam + 0.04 * rebound, -0.01 * coil - 0.05 * w_rear + 0.14 * w_slam),
        hr=(-0.22 * w_rear, 0.10 * coil + 0.18 * w_rear + 0.28 * w_slam, 0),
        HL=(0, 0.03 * w_rear, -0.04 * w_rear),
        HR=(0, 0.03 * w_rear, -0.04 * w_rear),
        tail=(-0.45 * coil - 0.18 * w_rear + 0.42 * w_slam, 0, 0.12 * w_slam, 0, 0),
        ear=[0.35 * coil + 0.45 * w_rear + 0.55 * w_slam],
    )


def roll_pose(t, rabbit=False):
    """Cute spherical forward somersault with world-up crown bounce and dynamic ear flop."""
    theta = TAU * t
    a = (0.5 + 0.5 * math.cos(theta - 2.27)) ** 1.5
    bounce = 0.035 * a
    # World-up (0, +bounce, 0) transformed into cat-local space under Rb = rot(0, theta, 0)
    b_vec = (0.0, bounce * math.cos(theta), -bounce * math.sin(theta))
    ear_v = (0.68 + 0.52 * a) if rabbit else (0.22 + 0.78 * a)
    return add(
        TUCK,
        pelvis=b_vec,
        chest=b_vec,
        head=b_vec,
        FL=b_vec,
        FR=b_vec,
        HL=b_vec,
        HR=b_vec,
        br=(0.0, theta, 0.015),
        hr=(0.0, 0.0, 0.06 * math.sin(theta)),
        ear=[ear_v],
    )


def frame_specs(rabbit=False):
    """state -> view -> list of (pose, camera yaw deg, eye mode, ball position or None, shadow, lock mode)."""
    F = {}

    def loop(state, n, fn, views=("S",), yaw=None, eyes="open", lock="seq", shadow=True, ball=None):
        F[state] = {}
        for v in views:
            seq = []
            for i in range(n):
                t = i / n if state in LOOPS else i / (n - 1)
                y = VIEW_YAW[v] if yaw is None else (yaw(t) if callable(yaw) else yaw)
                seq.append((fn(t), y, eyes(t) if callable(eyes) else eyes, ball(t) if ball else None, shadow, lock))
            F[state][v] = seq

    five = tuple(VIEW_YAW)
    blink = lambda t: [1.0 - math.exp(-((t - 1.0 / 3.0) / 0.068) ** 2)]
    ear_twitch = lambda t: [0.36 * math.exp(-((t - 2.0 / 3.0) / 0.055) ** 2)]
    loop("idle", 12, lambda t: add(P(breathe(STAND, t), open=blink(t)), ear=ear_twitch(t), hr=(0.03 * math.sin(TAU * t), 0.015 * math.sin(TAU * t - .4), 0)), five)
    loop("walk", 16, lambda t: gait(t, False, rabbit=rabbit), five)
    loop("run", 12, lambda t: gait(t, True, rabbit=rabbit), five)
    loop("drag_toy", 10, lambda t: add(gait(t, False, rabbit=rabbit), chest=(0, -.06, .02), head=(0, -.15, .07), hr=(0, .22, 0)), five,
         ball=lambda t: (.02 * math.sin(TAU * t), .105 + .012 * abs(math.sin(TAU * t)), .56))
    loop("sit", 12, lambda t: add(P(breathe(SIT, t), open=blink(t)), ear=ear_twitch(t)), yaw=24)

    def bat(t):
        """Sits and bats the species toy from paw to paw."""
        x = math.cos(TAU * t)
        l, r_ = max(x, 0) ** 2, max(-x, 0) ** 2
        return add(breathe(SIT, t), FL=(.12 * l, .10 * l, .10 * l), FR=(-.12 * r_, .10 * r_, .10 * r_),
                   hr=(.26 * x, .20, .05 * x), head=(.02 * x, -.03, .03))
    loop("loading", 16, bat, yaw=0, ball=lambda t: (.27 * math.cos(TAU * t), .115, .46))
    loop("lie_down", 12, lambda t: breathe(LIE, t), yaw=52)
    loop("sleep", 12, lambda t: breathe(SLEEP, t, 1.3), yaw=52, eyes="closed")
    loop("wake_up", 14, lambda t: P(add(mix(SLEEP, STAND, seg(t, .15, .8)), head=(0, .05 * math.sin(math.pi * seg(t, .5, 1)), 0)),
                                    open=[seg(t, .1, .45)]), yaw=lambda t: 52 - 52 * seg(t, .3, 1), lock="frame",
         eyes=lambda t: "closed" if t < .12 else "open")
    loop("stretch", 18, lambda t: mix(STAND, STRETCH, seg(t, 0, .35) * (1 - seg(t, .7, 1))), yaw=lambda t: 62 * seg(t, 0, .25) * (1 - seg(t, .78, 1)),
         eyes=lambda t: "happy" if .22 < t < .82 else "open", lock="frame")
    loop("left_paw", 12, lambda t: swipe(t, 1), yaw=45, lock="anchor")
    loop("right_paw", 12, lambda t: swipe(t, -1), yaw=45, lock="anchor")
    loop("both_paws", 16, both_pounce, yaw=45, lock="anchor")
    loop("roll", 24, lambda t: roll_pose(t, rabbit=rabbit), yaw=62, eyes="happy", shadow=False, lock="seq")
    loop("voice", 16, lambda t: add(STAND, head=(0, .05 * seg(t, 0, .25) * (1 - seg(t, .8, 1)), .01), hr=(.10, -.26 * seg(t, 0, .25) * (1 - seg(t, .8, 1)), 0),
                                    mouth=[seg(t, .1, .3) * (1 - seg(t, .72, .95)) * (.8 + .2 * math.cos(TAU * 3 * t))]), yaw=30,
         eyes=lambda t: "happy" if .12 < t < .88 else "open")
    loop("purr_turn", 32, lambda t: add(gait((t * 3) % 1, False, rabbit=rabbit), hr=(0, -.08, .10 * math.sin(TAU * 2 * t)), tail=(.15, 0, 0, 0, 0)),
         yaw=lambda t: 360 * smooth(t), eyes="happy")

    def fall(t):
        if t < 0.62:
            u = t / 0.62
            decel = 1.0 - 0.45 * u
            return add(gait((t * 4.5) % 1, False, rabbit=rabbit), br=(0, 0, .15 * decel * math.sin(TAU * 2.5 * t)),
                       hr=(.14 * decel * math.sin(TAU * 3 * t), 0, .18 * decel * math.sin(TAU * 2.5 * t)))
        k = seg(t, 0.62, 0.84)
        w = math.sin(TAU * 3 * t) * (1 - seg(t, 0.86, 1))
        return add(mix(STAND, BACK, k), FL=(0, .03 * w * k, 0), HR=(0, -.03 * w * k, 0), hr=(0, 0, .08 * w))
    front = ("FL", "FR")

    def pet(t):
        a = math.sin(TAU * t)
        return add(breathe(STAND, t), head=(.03 * a, .015 + .008 * math.sin(TAU * 4 * t), .02), hr=(.08 * a, -.16, .20 * a), chest=(.012 * a, .01, 0), tail=(.2, 0, 0, .1 * a, 0), ear=[.35])

    def wash(t):
        k, c = hold(t, .04, .16, .84, .97), (max(t - .12, 0) / .76 * 2) % 1
        lick, wipe = hold(c, 0, .18, .30, .46), math.sin(math.pi * min(max((c - .38) / .56, 0), 1))
        return add(SIT, FL=(.03 * k, (.44 + .16 * wipe) * k, (.14 - .04 * wipe) * k), head=(.02 * k, (-.05 - .02 * lick) * k, .03 * k),
                   hr=(.10 * k, (.18 + .12 * lick - .06 * wipe) * k, -.22 * k), ear=[.5 * wipe * k])

    def knead(t):
        k, a = hold(t, .05, .16, .84, .96), math.sin(TAU * 4 * t)
        lift = {n: (0, .11 * max(s * a, 0) * k, .05 * max(s * a, 0) * k) for n, s in zip(front, (1, -1))}
        return add(STAND, chest=(.02 * a * k, -.07 * k, 0), head=(.02 * a * k, -.11 * k, .02), hr=(0, .10 * k, .08 * a * k), tail=(.2 * k, 0, 0, .3 * a * k, 0), **lift)

    def scratch(t):
        k, kick = hold(t, .04, .16, .66, .78), max(math.sin(TAU * 7.5 * (t - .18)), 0) * hold(t, .16, .24, .62, .70)
        shake = hold(t, .79, .83, .91, .96) * math.sin(TAU * 18 * (t - .79))
        return add(SIT, HL=(.08 * k, (.36 + .07 * kick) * k, .08 * k), head=(.07 * k, -.10 * k, .02), hr=(.25 * shake, .10 * k, -.42 * k - .04 * kick + .3 * shake),
                   chest=(-.02 * k, -.02 * k, 0), ear=[.5 * k])

    def bug(t):
        k, sweep = hold(t, .03, .12, .78, .90), math.sin(TAU * 1.25 * (t - .05))
        hits = [math.exp(-((t - c) / .045) ** 2) for c in (.45, .59)]
        reach = {n: (0, .40 * h, .12 * h) for n, h in zip(front, hits)}
        return add(SIT, head=(.03 * sweep * k, .03 * k, -.02 * k), hr=(.34 * sweep * k, -.34 * k, .10 * sweep * k), tail=(0, 0, .2 * k, .2 * sweep * k, 0), **reach)

    def pounce(t):
        coil, air, land = hold(t, 0, .13, .20, .32), hold(t, .24, .36, .70, .82), math.exp(-((t - .84) / .07) ** 2)
        wig = coil * math.sin(TAU * 13 * t)
        low, reach = coil + .7 * land, {n: (0, .16 * air, .26 * air) for n in front}
        return add(STAND, pelvis=(.02 * wig, -.03 * coil - .07 * land + .02 * air, -.03 * air), chest=(0, -.16 * low + .04 * air, .06 * air),
                   head=(0, -.26 * low - .04 * air, .10 * air), hr=(0, .12 * coil, 0), HL=(0, .07 * air, -.24 * air), HR=(0, .07 * air, -.24 * air),
                   tail=(-.7 * coil - .7 * air, 0, 0, .3 * wig, 0), ear=[.4 * coil], **reach)

    def startle(t):
        pop, hop = hold(t, 0, .12, .30, .52), math.sin(math.pi * min(max((t - .05) / .34, 0), 1))
        up = {n: (0, .10 * hop, 0) for n in ("FL", "FR", "HL", "HR")}
        return add(STAND, pelvis=(0, .10 * pop + .10 * hop, .06 * pop), chest=(0, .05 * pop + .10 * hop, -.05 * pop), head=(0, .10 * hop, -.02 * pop), tail=(.4 * pop, 0, 0, 0, 0), ear=[.9 * pop], **up)

    happy = lambda a, b: lambda t: "happy" if a < t < b else "open"
    loop("act_pet", 22, pet, yaw=20, eyes="happy")
    loop("act_wash", 28, wash, yaw=24, eyes=happy(.14, .86))
    loop("act_knead", 28, knead, yaw=24, eyes=happy(.12, .88))
    loop("act_ear_scratch", 30, scratch, yaw=24, eyes=happy(.14, .74))
    loop("act_peek_bug", 28, bug, yaw=18)
    loop("act_pounce", 14, pounce, five, shadow=False)     # airborne: the runtime draws the shadow on the ground
    loop("act_startle", 12, startle, yaw=12)
    # Smooth decelerating 360° spin capped <= 21.3°/frame (zero Nyquist aliasing) + gentle flop settle
    loop("spin_fall", 32, fall,
         yaw=lambda t: 360 * (1 - (1 - min(t / 0.71, 1.0)) ** 1.3) + 52 * seg(t, 0.66, 0.88),
         eyes="dizzy", lock="frame")
    return F


LOOPS = {"idle", "walk", "run", "drag_toy", "sit", "loading", "lie_down", "sleep", "roll", "act_pet"}


# ---------------------------------------------------------------- characters
_BASE = dict(fur=(16, 17, 22), fur2=(246, 246, 246), eye=((18, 146, 134), (128, 242, 208)), line=(104, 112, 128), ink=(16, 17, 22),
             nose=(236, 138, 138), ears="cat", tail="long", tail_r=1.0, tail_bias=None, muzzle=0.0, socks=(), tail_tip=False, belly=False,
             moon=False, notch=False, pattern=None, accessory=None, acc=(200, 60, 50), slit=True, toy="bell")
STYLES = {
    "muc": dict(_BASE, socks=("FL",), moon=True, notch=True, ink=(16, 17, 22), toy="bell"),
    "com": dict(_BASE, fur=(196, 128, 74), fur2=(250, 232, 204), eye=((58, 34, 22), (120, 74, 44)), line=(92, 52, 30), ink=(92, 52, 30),
                nose=(234, 146, 152), ears="bunny", tail="puff", tail_r=1.28, belly=True, socks=("FL", "FR"),
                accessory="scarf", acc=(92, 122, 70), slit=False, toy="carrot"),
    "que": dict(_BASE, fur=(168, 62, 48), fur2=(252, 236, 214), eye=((150, 96, 20), (250, 206, 96)), line=(82, 28, 24), ink=(82, 28, 24),
                nose=(46, 26, 28), ears="tall", tail="long", tail_r=1.68, tail_bias=(-0.70, 0.45, 0.56, 0.055),
                muzzle=.6, tail_tip=True, belly=True, toy="acorn"),
    "khoai": dict(_BASE, fur=(122, 98, 150), fur2=(226, 210, 238), eye=((40, 28, 56), (96, 76, 128)), line=(58, 42, 78), ink=(58, 42, 78),
                  nose=(56, 38, 70), ears="round", tail="puff", tail_r=1.0, muzzle=.35, belly=True,
                  accessory="bow", acc=(244, 176, 62), slit=False, toy="honey"),
    "dau": dict(_BASE, fur=(226, 206, 172), fur2=(255, 248, 234), eye=((60, 40, 26), (128, 86, 52)), line=(112, 82, 56), ink=(112, 82, 56),
                nose=(58, 42, 38), ears="drop", tail="long", tail_r=.9, tail_bias=(-0.38, 0.60, 0.46, 0.048),
                muzzle=.8, pattern="patch", patch=(112, 78, 54), accessory="collar", acc=(58, 124, 168), slit=False, toy="tennis"),
}


# ---------------------------------------------------------------- geometry
INK, SOCK, SHIN, BALL, NOTCH, ACC = 0, 1, 2, 3, 4, 5


def _knee(hip, foot, bend, l=.19):
    d = foot - hip
    n = float(np.linalg.norm(d)) + 1e-6
    a = min(n, 2 * l * .999) / 2
    h = math.sqrt(max(l * l - a * a, 0))
    u = d / n
    k = V(0, -u[2], u[1])
    k = k / (np.linalg.norm(k) + 1e-6)
    return hip + u * a + (k if k[2] * bend > 0 else -k) * h


def build(p, st):
    out = []

    def cap(a, b, ra, rb, k=.05, m=INK):
        out.append((np.asarray(a, np.float32), np.asarray(b, np.float32), ra, rb, k, m))

    pe, ch, hd, R = p["pelvis"], p["chest"], p["head"], rot(*p["hr"])
    H = lambda *a: hd + R @ V(*a)
    cap(pe, ch, .235, .205, .06)
    cap(ch, ch + (hd - ch) * .7, .17, .17, .08)
    cap(H(-.09, 0, 0), H(.09, 0, 0), .25, .25)
    cap(H(-.13, -.075, .05), H(.13, -.075, .05), .19, .19)
    e = float(p["ear"][0])
    if st["muzzle"]:
        m_ = st["muzzle"]
        cap(H(0, -.085, .17), H(0, -.095, .21 + .10 * m_), .115, .085 - .02 * m_, .05, SOCK)
    for s in (-1, 1):
        kind = st["ears"]
        if kind in ("cat", "tall"):
            up = 1.22 if kind == "tall" else 1.0
            mid, tip = H(s * (.20 + .03 * e), .27 * up - .05 * e, -.03 - .05 * e), H(s * (.235 + .09 * e), .385 * up - .13 * e, -.04 - .12 * e)
            cap(H(.155 * s, .13, -.01), mid, .135, .075, .03)
            cap(mid, tip, .075, .020, .02)
            if s > 0:
                nick = mid + (tip - mid) * .10 + R @ V(.085, .01, 0)
        elif kind == "bunny":
            # Tall, smoothly arched rabbit ears rising from the crown with soft rounded tips
            b0 = H(s * .105, .18, -.02)
            b1 = H(s * (.130 + .04 * e), .36 - .06 * e, -.025 - .06 * e)
            b2 = H(s * (.156 + .08 * e), .50 - .13 * e, -.015 - .11 * e)
            b3 = H(s * (.182 + .11 * e), .58 - .18 * e, .018 - .14 * e)
            cap(b0, b1, .068, .072, .025)
            cap(b1, b2, .072, .063, .022)
            cap(b2, b3, .063, .042, .020)
        elif kind == "round":
            cap(H(.20 * s, .20, -.02), H(.21 * s, .22 - .03 * e, -.03), .10, .10, .02)
        else:                                      # hanging ears: long for "lop", short for "drop"
            long_ = kind == "lop"
            out_, low = H(s * .27, .13, -.02 - .06 * e), H(s * (.31 + .05 * e), -.20 if long_ else -.03, .02 - .10 * e)
            cap(H(.14 * s, .20, -.02), out_, .065, .080, .03)
            cap(out_, low, .080, .088 if long_ else .070, .02)
    curl_arr = p.get("curl")
    for idx, n in enumerate(("FL", "FR", "HL", "HR")):
        f, front, s = p[n], n[0] == "F", 1 if n[1] == "L" else -1
        root = (ch if front else pe) + V(.115 * s, -.06, .02 if front else -.02)
        k = _knee(root, f, -1 if front else 1)
        cap(root, k, .125 if front else .155, .088, .05)
        cap(k, f, .086, .076, .03, SHIN if n in st["socks"] else INK)
        c = float(curl_arr[idx]) if curl_arr is not None else 0.0
        th = c * 1.15
        toe = V(0.0, -0.052 * math.sin(th), 0.052 * math.cos(th) - 0.014 * c)
        cap(f, f + toe, .076, .070, .02, SOCK if n in st["socks"] else INK)
    if st["accessory"]:
        up = (hd - ch) / np.linalg.norm(hd - ch)
        c, fw = ch + up * .17 + V(0, 0, .01), np.cross(V(1, 0, 0), up)
        thick = dict(scarf=.052, collar=.026, bow=.022)[st["accessory"]]
        ring = [c + (V(1, 0, 0) * math.cos(g) + fw * math.sin(g)) * .205 for g in np.linspace(0, TAU, 13)]
        for a_, b_ in zip(ring, ring[1:]):
            cap(a_, b_, thick, thick, .012, ACC)
        front = c - fw * .205 if (c - fw * .205)[2] > c[2] else c + fw * .205
        if st["accessory"] == "scarf":
            cap(front + V(.05, 0, .03), front + V(.09, -.17, .05), .045, .055, .012, ACC)
        elif st["accessory"] == "collar":
            cap(front + V(0, -.05, .03), front + V(0, -.055, .03), .042, .042, .005, SOCK)
        else:
            for s in (-1, 1):
                cap(front + V(.02 * s, -.01, .04), front + V(.11 * s, .0, .04), .022, .056, .01, ACC)
    if st["tail"] == "puff":
        pr = .105 * st.get("tail_r", 1.0)
        q = pe + V(0, .065, -.25)
        cap(q, q + V(0, .02, -.02), pr, pr * .95, .02, SOCK)
        return out
    el, bend, curl, az, azb = (float(x) for x in p["tail"])
    tb = st.get("tail_bias")
    if tb and el > .2 and abs(az) < .45:
        w_up = smooth((el - .2) / .5)
        el += tb[0] * w_up
        curl *= 1.0 + (tb[1] - 1.0) * w_up
        az += tb[2] * w_up
        azb += tb[3] * w_up
    q, n = pe + V(0, .09, -.17), 16
    fat = st["tail_r"]
    r = lambda t: .062 + (.030 * fat + .05 * (fat - 1)) * math.sin(math.pi * min(1, .15 + t * .85))
    lift = abs(p["br"][2]) < .5
    for i in range(n):
        t = i / (n - 1)
        el += bend * .6 + curl * max(t - .55, 0) / .45
        az += azb * (.5 + t)
        nq = q + .046 * V(math.sin(az) * math.cos(el), math.sin(el), -math.cos(az) * math.cos(el))
        if lift:
            nq[1] = max(nq[1], .085)
        cap(q, nq, r(t), r(min(t + 1 / n, 1)), .02, SOCK if st["tail_tip"] and t > .68 else INK)
        q = nq
    if st["notch"]:
        out.append((nick, nick, .042, .042, .01, NOTCH))   # bite out of the left ear
    return out


def _sdf(q, prims, mats=False):
    d = np.full(len(q), 9.0, np.float32)
    best, m = d.copy(), np.zeros(len(q), np.int8)
    for a, b, ra, rb, k, mat in prims:
        if mat == NOTCH:
            v = q - a
            d = np.maximum(d, ra - np.sqrt(np.einsum("ij,ij->i", v, v)))
            continue
        ba, pa = b - a, q - a
        h = np.clip(pa @ ba / (float(ba @ ba) + 1e-9), 0, 1)
        v = pa - h[:, None] * ba
        e = np.sqrt(np.einsum("ij,ij->i", v, v)) - (ra + (rb - ra) * h)
        if mats:
            c = e < best
            best[c] = e[c]
            m[c] = np.where(h[c] > .5, SOCK, INK) if mat == SHIN else mat
        w = np.clip(.5 + .5 * (d - e) / k, 0, 1)
        d = d + (e - d) * w - k * w * (1 - w)
    return (d, m) if mats else d


def _face(col, f, eyes, openness, mouth, st):
    """Paint eyes, nose and mouth in head space (f = points relative to the head)."""
    front, x, y = f[:, 2] > .08, f[:, 0], f[:, 1]
    mark = V(*(st["eye"][1] if sum(st["fur"]) < 200 else st["line"]))   # closed eyes must read on the fur
    for s in (-1, 1):
        ex, ey = x - s * .128, y + .005
        if eyes == "open" and openness > .3:
            c, d = math.cos(.16 * s), math.sin(.16 * s)
            u, v = ex * c + ey * d, -ex * d + ey * c
            op = openness
            eye = front & ((u / .080) ** 2 + (v / (.090 * op)) ** 2 < 1)
            g = np.clip((v + .09) / .18, 0, 1)[:, None]
            col[eye] = (V(*st["eye"][0]) * g + V(*st["eye"][1]) * (1 - g))[eye]
            col[eye & ((u / (.034 if st["slit"] else .056)) ** 2 + (v / ((.074 if st["slit"] else .066) * op)) ** 2 < 1)] = V(7, 9, 12)
            col[eye & (np.hypot(u + .026, v - .036 * op) < .020 * op)] = 255
        elif eyes == "dizzy":
            r, a = np.hypot(ex, ey), np.arctan2(ey, ex * s)
            col[front & (r < .082) & (((r / .026 - a / TAU) % 1) < .42)] = mark
        else:
            up = 1 if eyes == "happy" else -1
            r = np.hypot(ex, ey + .035 * up)
            col[front & (abs(r - .066) < .013) & ((ey + .035 * up) * up > .012)] = mark
    if mouth > .05:
        m = front & ((x / .050) ** 2 + ((y + .150) / (.052 * mouth)) ** 2 < 1)
        col[m] = V(128, 24, 40)
        col[m & (np.hypot(x, y + .150 + .035 * mouth) < .030)] = V(240, 128, 134)
    else:
        for s in (-1, 1):
            r = np.hypot(x - s * .026, y + .118)
            col[front & (abs(r - .026) < .0055) & (y < -.118)] = V(*st["line"])
    col[front & ((x / .025) ** 2 + ((y + .095) / .017) ** 2 < 1)] = V(*st["nose"])


def _raster(job):
    """Raymarch one frame. Returns colour, coverage and contact shadow at supersampled size."""
    (p, yaw, eyes, ball, shadow, lock), name, span = job
    st = STYLES[name]
    prims = build(p, st)
    Rb = rot(*p["br"])
    piv = V(0, .34, .04) if lock == "center" else (V(0, .34, 0) if abs(p["br"][2]) > .01 else p["pelvis"] - V(0, .12, 0))
    N, s = (FRAME + 2 * PAD) * SS, span / (FRAME * SS)
    cam = rot(0, PITCH) @ rot(math.radians(-yaw))
    M = cam @ Rb
    if ball is not None:
        c = Rb.T @ (V(*ball) - piv) + piv
        prims.insert(0, (c, c + V(0, .001, 0), .105, .105, .001, BALL))
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    o = np.stack([((xx - N / 2 + .5) * s).ravel(), (((PAD + FRAME * .80) * SS - yy - .5) * s).ravel(), np.full(N * N, 1.7, np.float32)], 1)
    o = (o @ cam - piv) @ Rb + piv
    d = -M[2]
    lo = np.min([np.minimum(a, b) - max(ra, rb) for a, b, ra, rb, *_ in prims], 0) - .03
    hi = np.max([np.maximum(a, b) + max(ra, rb) for a, b, ra, rb, *_ in prims], 0) + .03
    with np.errstate(divide="ignore", invalid="ignore"):
        t1, t2 = (lo - o) / d, (hi - o) / d
    near, far = np.nanmax(np.minimum(t1, t2), 1), np.nanmin(np.maximum(t1, t2), 1)
    act = np.flatnonzero(near < far)
    gap = np.full(len(act), 9.0, np.float32)     # 2D distance to the projected bones drops rays that cannot hit
    sx, sy = ((o[act] - piv) @ M.T)[:, :2].T
    for a, b, ra, rb, *_ in prims:
        a2, b2 = (M @ (a - piv))[:2], (M @ (b - piv))[:2]
        e = b2 - a2
        h = np.clip(((sx - a2[0]) * e[0] + (sy - a2[1]) * e[1]) / (float(e @ e) + 1e-9), 0, 1)
        gap = np.minimum(gap, np.hypot(sx - a2[0] - h * e[0], sy - a2[1] - h * e[1]) - max(ra, rb))
    act = act[gap < .03]
    t, hit = np.maximum(near, 0).astype(np.float32), np.zeros(N * N, bool)
    for _i in range(48):
        e = _sdf(o[act] + t[act, None] * d, prims)
        t[act] += e * .95
        h = e < .003
        hit[act[h]] = True
        act = act[~h & (t[act] < far[act])]
        if not len(act):
            break
    I = np.flatnonzero(hit)
    q = o[I] + t[I, None] * d
    _, mat = _sdf(q, prims, True)
    n = np.stack([_sdf(q + .004 * ax, prims) - _sdf(q - .004 * ax, prims) for ax in np.eye(3, dtype=np.float32)], 1)
    n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-9
    nc = n @ M.T
    rim, top = np.clip(1 - nc[:, 2], 0, 1) ** 3, np.clip(nc @ V(-.43, .77, .47), 0, 1)
    lit = np.clip(nc @ V(-.3, .8, .52), 0, 1)[:, None]
    soft = lambda c: V(*c) * (.76 + .26 * lit) - rim[:, None] * V(*c) * .36      # light fur: shaded, with a darker edge
    col = V(*st["fur"]) + rim[:, None] * V(36, 50, 70) + (top ** 3)[:, None] * V(24, 27, 35) if sum(st["fur"]) < 200 else soft(st["fur"])
    f = (q - p["head"]) @ rot(*p["hr"])
    ink = mat == INK
    if st["belly"]:
        ink2 = ink & (((q[:, 1] - p["chest"][1] < -.02) & (abs(q[:, 0]) < .13) & (n[:, 1] < .25) & (np.linalg.norm(f, axis=1) > .30))
                      | ((f[:, 1] < -.03) & (f[:, 2] > .10) & (np.hypot(f[:, 0] / .19, (f[:, 1] + .13) / .11) < 1)))
        mat = np.where(ink2, SOCK, mat)
    if st["pattern"] == "patch":
        spot = ink & ((np.linalg.norm(f - V(-.15, .06, .17), axis=1) < .15) | (np.linalg.norm(q - p["pelvis"] - V(.10, .16, -.02), axis=1) < .17)
                      | ((f[:, 0] > .20) & (np.linalg.norm(f, axis=1) < .45) & (np.linalg.norm(f, axis=1) > .27)))
        col[spot] = soft(st["patch"])[spot]
    if st["ears"] == "bunny":
        fn = n @ rot(*p["hr"])
        ec = .105 + np.clip(f[:, 1] - .18, 0.0, .44) * .175
        ear_in = (
            ink
            & (fn[:, 2] > .38)
            & (((np.abs(f[:, 0]) - ec) / .030) ** 2 + ((f[:, 1] - .405) / .135) ** 2 < 1.0)
        )
        col[ear_in] = soft((246, 204, 188))[ear_in]
    sock = mat == SOCK
    col[sock] = soft(st["fur2"])[sock]
    col[mat == ACC] = soft(st["acc"])[mat == ACC]
    b = mat == BALL
    if b.any():
        w = q[b] - prims[0][0]
        toy = st.get("toy", "bell")
        if toy == "carrot":
            c = V(196, 94, 24) + lit[b] * V(56, 62, 22)
            c[w[:, 1] > .052] = (V(86, 124, 48) + lit[b] * V(44, 46, 24))[w[:, 1] > .052]
            c[(abs(w[:, 1] - .005) < .010) | (abs(w[:, 1] + .040) < .009)] *= .82
        elif toy == "tennis":
            c = V(164, 174, 42) + lit[b] * V(66, 68, 34)
            seam = abs(np.abs(w[:, 0]) - (.044 + 2.6 * (w[:, 1] ** 2))) < .011
            c[seam] = V(246, 248, 242)
        elif toy == "honey":
            c = V(136, 72, 34) + lit[b] * V(74, 48, 26)
            drip = w[:, 1] > .018 + .022 * np.sin(w[:, 0] * 48.0)
            c[drip] = (V(222, 158, 32) + lit[b] * V(30, 52, 28))[drip]
        elif toy == "acorn":
            c = V(132, 72, 28) + lit[b] * V(86, 56, 28)
            cap_m = w[:, 1] > .022
            c[cap_m] = (V(66, 38, 22) + lit[b] * V(38, 26, 18))[cap_m]
        else:
            c = V(120, 40, 26) + lit[b] * V(104, 52, 38)
            c[abs(w[:, 1]) < .014] = V(250, 214, 130)
            c[np.hypot(w[:, 0], w[:, 1] + .03) < .026] = V(250, 214, 130)
        col[b] = c
    u = q - p["chest"]
    moon = st["moon"] & ink & (u[:, 2] > .08) & (np.hypot(u[:, 0], u[:, 1] + .02) < .070) & (np.hypot(u[:, 0] - .030, u[:, 1] - .022) > .062) & (n[:, 2] > .45)
    moon &= abs(p["br"][2]) < 1          # lying on its back the chin covers it
    moon &= ~((np.linalg.norm(f, axis=1) < .33) & (f[:, 1] > -.22))
    col[moon] = V(240, 241, 238)
    head = ((mat == INK) | (mat == SOCK)) & (np.linalg.norm(f, axis=1) < .46) & (n @ rot(*p["hr"])[:, 2] > .05)
    hc = col[head]
    _face(hc, f[head], eyes, float(p["open"][0]), float(p["mouth"][0]), st)
    col[head] = hc
    rgb, al = np.zeros((N * N, 3), np.float32), np.zeros(N * N, np.float32)
    rgb[I], al[I] = np.clip(col, 0, 255), 1
    rgb, al = rgb.reshape(N, N, 3), al.reshape(N, N)
    (y0, y1), (x0, x1) = _span(al, 1), _span(al, 0)          # only the cat travels between processes
    return rgb[y0:y1 + 1, x0:x1 + 1].astype(np.uint8), al[y0:y1 + 1, x0:x1 + 1] > .5, (y0, y1, x0, x1), shadow


def _finish(crop, mask, box, dx, dy, shadow, fur=(16, 17, 22), inner_rgb=(16, 17, 22)):
    """Shift onto the baseline, add dual contour (dark inner + white outer sticker border) and soft shadow, then downsample."""
    N = FRAME * SS
    big, (y0, y1, x0, x1) = (FRAME + 2 * PAD) * SS, box
    rgb, al = np.zeros((big, big, 3), np.float32), np.zeros((big, big), np.float32)
    rgb[y0:y1 + 1, x0:x1 + 1], al[y0:y1 + 1, x0:x1 + 1] = crop, mask
    T = np.float32([[1, 0, dx - PAD * SS], [0, 1, dy]])
    edge = int(5 * SS)
    ys, xs = np.flatnonzero(al.max(1) > .5) + dy, np.flatnonzero(al.max(0) > .5) + dx - PAD * SS
    clipped = ys[0] < edge or ys[-1] > N - edge or xs[0] < edge or xs[-1] > N - edge
    full = cv2.morphologyEx(al, cv2.MORPH_CLOSE, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (3 * SS + 1, 3 * SS + 1)))
    rgb[(full > .5) & (al < .5)] = V(*fur) * .8      # hairline slits between limbs would fill with border
    rgb, al = cv2.warpAffine(rgb, T, (N, N)), cv2.warpAffine(full, T, (N, N))
    dist = cv2.distanceTransform((al < .5).astype(np.uint8), cv2.DIST_L2, 5)
    inner = np.maximum(cv2.GaussianBlur(np.clip(1.25 * SS - dist + .5, 0, 1), (0, 0), .55), al)
    border = np.maximum(cv2.GaussianBlur(np.clip(3.55 * SS - dist + .5, 0, 1), (0, 0), .8), inner)
    sh = np.zeros((N, N), np.float32)
    if shadow:
        xs = np.flatnonzero(al.max(0) > .5)
        cx, w = (xs[0] + xs[-1]) / 2, (xs[-1] - xs[0]) * .47
        cv2.ellipse(sh, (int(cx + w * .10), int((BASELINE - 9) * SS)), (int(w), int(8 * SS)), 0, 0, 360, 1, -1)
        sh = cv2.GaussianBlur(sh, (0, 0), 3.2 * SS) * .16
    a = border + sh * (1 - border)
    pre = (
        rgb * al[..., None]
        + V(*inner_rgb) * (inner - al)[..., None]
        + 255.0 * (border - inner)[..., None]
        + V(15, 23, 42) * (sh * (1 - border))[..., None]
    )
    im = cv2.resize(np.dstack([pre, a * 255]), (FRAME, FRAME), interpolation=cv2.INTER_AREA)
    out = np.dstack([np.clip(im[..., :3] / np.maximum(im[..., 3:] / 255, 1e-4), 0, 255), im[..., 3]])
    out = np.rint(out).astype(np.uint8)
    out[out[..., 3] < 16] = 0
    if (out[0, :, 3] > 0).any() or (out[-1, :, 3] > 0).any() or (out[:, 0, 3] > 0).any() or (out[:, -1, 3] > 0).any():
        clipped = True
    return out, bool(clipped)


def _span(al, axis):
    k = np.flatnonzero(al.max(axis) > .5)
    return int(k[0]), int(k[-1])


def _finish_job(a):
    return _finish(*a)


def bake(states=None, name="muc"):
    """Render every frame in parallel. Returns state -> view -> [RGBA]; raises RuntimeError if any frame clips."""
    st_cfg = STYLES[name]
    is_rabbit = st_cfg["ears"] == "bunny"
    seqs = [(st, v, seq) for st, views in frame_specs(rabbit=is_rabbit).items() if states is None or st in states for v, seq in views.items()]
    frames, bad = {}, []
    with ProcessPoolExecutor() as ex:
        raws = iter(ex.map(_raster, [(f, name, SPAN_BY_STATE.get(st, SPAN)) for st, _, seq in seqs for f in seq], chunksize=2))
        jobs = []
        for _, _, seq in seqs:
            raw, mode = [next(raws) for _ in seq], seq[0][5]
            ends = [b[:2] for _, _, b, _ in raw]
            goal, low = int((BASELINE - 3.5) * SS), max(b for _, b in ends)
            if mode == "center":              # the runtime spins this sprite around its own middle: keep that middle still
                dy = [goal - (ends[0][1] - ends[0][0]) // 2 - (a + b) // 2 for a, b in ends]
            elif mode == "anchor":            # lock neutral frame-0 feet & torso so asymmetric paw strikes never teleport the body
                dy = [goal - ends[0][1] for _ in ends]
            else:
                dy = [goal - (b if mode == "frame" else low) for _, b in ends]
            xs, centre = [b[2:] for _, _, b, _ in raw], (FRAME // 2 + PAD) * SS
            if mode == "anchor":
                mid0 = (xs[0][0] + xs[0][1]) // 2
                dx = [centre - mid0 for _ in xs]
            else:
                mid = (min(a for a, _ in xs) + max(b for _, b in xs)) // 2
                dx = [centre - ((a + b) // 2 if mode == "frame" else mid) for a, b in xs]
            jobs += [(c, a, bx, h, k, sh, st_cfg["fur"], st_cfg["ink"]) for (c, a, bx, sh), h, k in zip(raw, dx, dy)]
        done = iter(ex.map(_finish_job, jobs, chunksize=4))
        for st, v, seq in seqs:
            res = [next(done) for _ in seq]
            frames.setdefault(st, {})[v] = [f for f, _ in res]
            bad += [f"{st}/{v}#{i}" for i, (_, c) in enumerate(res) if c]
    if bad:
        raise RuntimeError(f"CLIPPED {len(bad)} frames for {name}: {bad[:12]}")
    return frames
