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
PAD = 40                         # extra raster margin, so a pose that is too big is detected instead of cut
SPAN = 1.80                      # cat-space units across one frame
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


# ---------------------------------------------------------------- poses
# hr/br = head/body rotation (yaw, pitch, roll); tail = (elevation, bend, tip curl, azimuth, azimuth bend)
STAND = dict(pelvis=V(0, .43, -.27), chest=V(0, .44, .20), head=V(0, .81, .39), hr=V(0, 0, 0), br=V(0, 0, 0),
             FL=V(.14, .065, .24), FR=V(-.14, .065, .24), HL=V(.15, .065, -.31), HR=V(-.15, .065, -.31),
             tail=V(1.15, .05, .42, 0, 0), open=V(1), mouth=V(0), ear=V(0))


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
TUCK = P(pelvis=(0, .30, -.09), chest=(0, .36, .08), head=(0, .47, .17), hr=(0, .12, 0), FL=(.13, .20, .30), FR=(-.13, .20, .30),
         HL=(.17, .13, .16), HR=(-.17, .13, .16), tail=(-1.2, .02, 0, .9, .22), ear=[1])
REAR = P(br=(0, -.62, 0), head=(0, .74, .30), hr=(0, .48, 0), HL=(.17, .16, -.42), HR=(-.17, .16, -.42), tail=(.5, .05, .3, .2, .05))
BACK = P(br=(0, 0, 2.85), pelvis=(0, .34, -.25), chest=(0, .34, .16), head=(0, .31, .42), hr=(-.75, .25, 0), FL=(.16, -.02, .22),
         FR=(-.16, .02, .18), HL=(.17, -.02, -.28), HR=(-.17, .03, -.32), tail=(-.55, 0, -.5, 1.0, .06), ear=[1])


def mix(a, b, w):
    return {k: a[k] * (1 - w) + b[k] * w for k in a}


def add(p, **kw):
    return {**p, **{k: p[k] + np.asarray(v, np.float32) for k, v in kw.items()}}


def gait(t, run=False, base=STAND):
    """Walk: lateral-sequence four-beat step. Run: bounding gallop with a flight phase."""
    s = TAU * t
    offs = dict(FL=.0, FR=.10, HL=.52, HR=.62) if run else dict(HL=0, FL=.25, HR=.5, FR=.75)
    stride, lift, duty = (.27, .15, .42) if run else (.16, .10, .62)
    feet = {}
    for n, o in offs.items():
        q = (t + o) % 1
        if q < duty:
            dz, dy = stride * (1 - 2 * q / duty), 0.0
        else:
            w = (q - duty) / (1 - duty)
            dz, dy = -stride * math.cos(math.pi * w), lift * math.sin(math.pi * w)
        feet[n] = (0, dy, dz)
    p = add(base, **feet)
    if run:                       # leans back a little so the stretched body stays centred
        b = math.sin(s)
        return add(p, pelvis=(0, .03 + .045 * b, .02 * b), chest=(0, .03 - .045 * b, .05), head=(0, -.03 - .035 * b, .10),
                   hr=(0, .06 * b, 0), tail=(-.22 + .12 * b, 0, .10, .10 * b, 0), ear=[.45])
    return add(p, pelvis=(.012 * math.sin(s), .012 * math.cos(2 * s), 0), chest=(-.012 * math.sin(s), -.012 * math.cos(2 * s), 0),
               head=(.012 * math.sin(s), .012 * math.sin(2 * s), 0), hr=(.05 * math.sin(s), .03 * math.sin(2 * s), .03 * math.sin(s)),
               tail=(0, 0, .04 * math.sin(s), .16 * math.sin(s), .02 * math.sin(s)))


def breathe(p, t, k=1.0):
    s = math.sin(TAU * t)
    return add(p, chest=(0, .009 * k * s, 0), head=(0, .013 * k * s, 0), tail=(0, 0, .03 * s, .14 * math.sin(TAU * t + .8), .02 * s))


def swipe(t, side):
    """One paw lifts, slaps forward and returns. side=-1 is the viewer's left."""
    up, hit = seg(t, 0, .3) * (1 - seg(t, .72, 1)), seg(t, .28, .45) * (1 - seg(t, .72, 1))
    paw = "FL" if side > 0 else "FR"
    p = add(STAND, **{paw: (.05 * side * up, .34 * up - .22 * hit, .10 * up + .20 * hit)})
    return add(p, chest=(-.03 * side * up, -.03 * hit, .03 * hit), head=(-.04 * side * up, -.04 * hit, .03 * hit),
               hr=(.12 * side * hit, .10 * hit, -.10 * side * up), tail=(0, 0, 0, .25 * side * up, 0))


def frame_specs():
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
    blink = lambda t: [1 - math.exp(-((t - .8) / .05) ** 2)]
    loop("idle", 12, lambda t: P(breathe(STAND, t), open=blink(t)), five)
    loop("walk", 12, gait, five)
    loop("run", 10, lambda t: gait(t, True), five)
    loop("drag_toy", 10, lambda t: add(gait(t), chest=(0, -.06, .02), head=(0, -.15, .07), hr=(0, .22, 0)), five,
         ball=lambda t: (.02 * math.sin(TAU * t), .105 + .012 * abs(math.sin(TAU * t)), .56))
    loop("sit", 12, lambda t: P(breathe(SIT, t), open=blink(t)), yaw=24)

    def bat(t):
        """Sits and bats the bell ball from paw to paw."""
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
    loop("left_paw", 10, lambda t: swipe(t, -1))
    loop("right_paw", 10, lambda t: swipe(t, 1))

    def both(t):
        r = seg(t, 0, .3) * (1 - seg(t, .75, 1))
        a = math.sin(TAU * 2 * t)
        return add(mix(STAND, REAR, r), FL=(.04 * r, (.10 + .13 * a) * r, .16 * r), FR=(-.04 * r, (.10 - .13 * a) * r, .16 * r))
    loop("both_paws", 14, both, yaw=8, lock="frame")
    loop("roll", 8, lambda t: add(TUCK, hr=(0, 0, .06 * math.sin(TAU * t))), yaw=62, eyes="happy", shadow=False, lock="center")
    loop("voice", 16, lambda t: add(STAND, head=(0, .05 * seg(t, 0, .25) * (1 - seg(t, .8, 1)), .01), hr=(.10, -.26 * seg(t, 0, .25) * (1 - seg(t, .8, 1)), 0),
                                    mouth=[seg(t, .1, .3) * (1 - seg(t, .72, .95)) * (.8 + .2 * math.cos(TAU * 3 * t))]), yaw=30,
         eyes=lambda t: "happy" if .12 < t < .88 else "open")
    loop("purr_turn", 24, lambda t: add(gait((t * 3) % 1), hr=(0, -.08, .10 * math.sin(TAU * 2 * t)), tail=(.15, 0, 0, 0, 0)),
         yaw=lambda t: 360 * smooth(t), eyes="happy")

    def fall(t):
        if t < .5:
            return add(gait((t * 6) % 1), br=(0, 0, .16 * math.sin(TAU * 3 * t)), hr=(.15 * math.sin(TAU * 4 * t), 0, .2 * math.sin(TAU * 3 * t)))
        k = seg(t, .5, .74)
        w = math.sin(TAU * 3 * t) * (1 - seg(t, .8, 1))
        return add(mix(STAND, BACK, k), FL=(0, .03 * w * k, 0), HR=(0, -.03 * w * k, 0), hr=(0, 0, .08 * w))
    front = ("FL", "FR")
    hold = lambda t, a, b, c, d: seg(t, a, b) * (1 - seg(t, c, d))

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
    loop("spin_fall", 26, fall, yaw=lambda t: 720 * smooth(min(t / .5, 1)) + 66 * seg(t, .48, .7), eyes="dizzy", lock="frame")
    return F


LOOPS = {"idle", "walk", "run", "drag_toy", "sit", "loading", "lie_down", "sleep", "roll", "act_pet"}


# ---------------------------------------------------------------- characters
_BASE = dict(fur=(16, 17, 22), fur2=(246, 246, 246), eye=((18, 146, 134), (128, 242, 208)), line=(104, 112, 128), nose=(236, 138, 138),
             ears="cat", tail="long", tail_r=1.0, muzzle=0.0, socks=(), tail_tip=False, belly=False, moon=False, notch=False,
             pattern=None, accessory=None, acc=(200, 60, 50), slit=True)
STYLES = {
    "muc": dict(_BASE, socks=("FL",), moon=True, notch=True),
    "com": dict(_BASE, fur=(196, 128, 74), fur2=(250, 232, 204), eye=((58, 34, 22), (120, 74, 44)), line=(92, 52, 30), nose=(110, 62, 44), ears="lop",
                tail="puff", belly=True, socks=("FL", "FR"), accessory="scarf", acc=(92, 122, 70), slit=False),
    "que": dict(_BASE, fur=(168, 62, 48), fur2=(252, 236, 214), eye=((150, 96, 20), (250, 206, 96)), line=(82, 28, 24), nose=(46, 26, 28), ears="tall",
                tail="long", tail_r=1.7, muzzle=.6, tail_tip=True, belly=True),
    "khoai": dict(_BASE, fur=(122, 98, 150), fur2=(226, 210, 238), eye=((40, 28, 56), (96, 76, 128)), line=(58, 42, 78), nose=(56, 38, 70), ears="round",
                  tail="puff", muzzle=.35, belly=True, accessory="bow", acc=(244, 176, 62), slit=False),
    "dau": dict(_BASE, fur=(226, 206, 172), fur2=(255, 248, 234), eye=((60, 40, 26), (128, 86, 52)), line=(112, 82, 56), nose=(58, 42, 38), ears="drop",
                tail="long", tail_r=.9, muzzle=.8, pattern="patch", patch=(112, 78, 54), accessory="collar", acc=(58, 124, 168), slit=False),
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
        elif kind == "round":
            cap(H(.20 * s, .20, -.02), H(.21 * s, .22 - .03 * e, -.03), .10, .10, .02)
        else:                                      # hanging ears: long for "lop", short for "drop"
            long_ = kind == "lop"
            out_, low = H(s * .27, .13, -.02 - .06 * e), H(s * (.31 + .05 * e), -.20 if long_ else -.03, .02 - .10 * e)
            cap(H(.14 * s, .20, -.02), out_, .065, .080, .03)
            cap(out_, low, .080, .088 if long_ else .070, .02)
    for n in ("FL", "FR", "HL", "HR"):
        f, front, s = p[n], n[0] == "F", 1 if n[1] == "L" else -1
        root = (ch if front else pe) + V(.115 * s, -.06, .02 if front else -.02)
        k = _knee(root, f, -1 if front else 1)
        cap(root, k, .125 if front else .155, .088, .05)
        cap(k, f, .086, .076, .03, SHIN if n in st["socks"] else INK)
        cap(f, f + V(0, 0, .05), .076, .070, .02, SOCK if n in st["socks"] else INK)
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
        q = pe + V(0, .05, -.24)
        cap(q, q + V(0, .02, -.02), .105, .10, .02, SOCK)
        return out
    el, bend, curl, az, azb = (float(x) for x in p["tail"])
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
    (p, yaw, eyes, ball, shadow, _), name = job
    st = STYLES[name]
    prims = build(p, st)
    Rb = rot(*p["br"])
    piv = V(0, .34, 0) if abs(p["br"][2]) > .01 else p["pelvis"] - V(0, .12, 0)
    N, s = (FRAME + 2 * PAD) * SS, SPAN / (FRAME * SS)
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
    sock = mat == SOCK
    col[sock] = soft(st["fur2"])[sock]
    col[mat == ACC] = soft(st["acc"])[mat == ACC]
    b = mat == BALL
    if b.any():
        w = q[b] - prims[0][0]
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


def _finish(crop, mask, box, dx, dy, shadow, fur=(16, 17, 22)):
    """Shift onto the baseline, add the white sticker border and soft shadow, then downsample."""
    N = FRAME * SS
    big, (y0, y1, x0, x1) = (FRAME + 2 * PAD) * SS, box
    rgb, al = np.zeros((big, big, 3), np.float32), np.zeros((big, big), np.float32)
    rgb[y0:y1 + 1, x0:x1 + 1], al[y0:y1 + 1, x0:x1 + 1] = crop, mask
    T = np.float32([[1, 0, dx - PAD * SS], [0, 1, dy]])
    edge = int(4 * SS)
    ys, xs = np.flatnonzero(al.max(1) > .5) + dy, np.flatnonzero(al.max(0) > .5) + dx - PAD * SS
    clipped = ys[0] < edge or ys[-1] > N - edge or xs[0] < edge or xs[-1] > N - edge
    full = cv2.morphologyEx(al, cv2.MORPH_CLOSE, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (3 * SS + 1, 3 * SS + 1)))
    rgb[(full > .5) & (al < .5)] = V(*fur) * .8      # hairline slits between limbs would fill with white border
    rgb, al = cv2.warpAffine(rgb, T, (N, N)), cv2.warpAffine(full, T, (N, N))
    dist = cv2.distanceTransform((al < .5).astype(np.uint8), cv2.DIST_L2, 5)
    border = np.maximum(cv2.GaussianBlur(np.clip(3.0 * SS - dist + .5, 0, 1), (0, 0), .8), al)
    sh = np.zeros((N, N), np.float32)
    if shadow:
        xs = np.flatnonzero(al.max(0) > .5)
        cx, w = (xs[0] + xs[-1]) / 2, (xs[-1] - xs[0]) * .47
        cv2.ellipse(sh, (int(cx + w * .10), int((BASELINE - 9) * SS)), (int(w), int(8 * SS)), 0, 0, 360, 1, -1)
        sh = cv2.GaussianBlur(sh, (0, 0), 3.2 * SS) * .16
    a = border + sh * (1 - border)
    pre = 255 * (border - al)[..., None] + rgb * al[..., None] + V(15, 23, 42) * (sh * (1 - border))[..., None]
    im = cv2.resize(np.dstack([pre, a * 255]), (FRAME, FRAME), interpolation=cv2.INTER_AREA)
    out = np.dstack([np.clip(im[..., :3] / np.maximum(im[..., 3:] / 255, 1e-4), 0, 255), im[..., 3]])
    out = np.rint(out).astype(np.uint8)
    out[out[..., 3] < 16] = 0
    return out, bool(clipped)


def _span(al, axis):
    k = np.flatnonzero(al.max(axis) > .5)
    return int(k[0]), int(k[-1])


def _finish_job(a):
    return _finish(*a)


def bake(states=None, name="muc"):
    """Render every frame in parallel. Returns state -> view -> [RGBA]; raises if a frame leaves its cell."""
    seqs = [(st, v, seq) for st, views in frame_specs().items() if states is None or st in states for v, seq in views.items()]
    frames, bad = {}, []
    with ProcessPoolExecutor() as ex:
        raws = iter(ex.map(_raster, [(f, name) for *_, seq in seqs for f in seq], chunksize=2))
        jobs = []
        for _, _, seq in seqs:
            raw, mode = [next(raws) for _ in seq], seq[0][5]
            ends = [b[:2] for _, _, b, _ in raw]
            goal, low = (BASELINE - 3) * SS, max(b for _, b in ends)
            if mode == "center":              # the runtime spins this sprite around its own middle: keep that middle still
                dy = [goal - (ends[0][1] - ends[0][0]) // 2 - (a + b) // 2 for a, b in ends]
            else:
                dy = [goal - (b if mode == "frame" else low) for _, b in ends]
            xs, centre = [b[2:] for _, _, b, _ in raw], (FRAME // 2 + PAD) * SS
            mid = (min(a for a, _ in xs) + max(b for _, b in xs)) // 2
            dx = [centre - ((a + b) // 2 if mode == "frame" else mid) for a, b in xs]
            jobs += [(c, a, bx, h, k, sh, STYLES[name]["fur"]) for (c, a, bx, sh), h, k in zip(raw, dx, dy)]
        done = iter(ex.map(_finish_job, jobs, chunksize=4))
        for st, v, seq in seqs:
            res = [next(done) for _ in seq]
            frames.setdefault(st, {})[v] = [f for f, _ in res]
            bad += [f"{st}/{v}#{i}" for i, (_, c) in enumerate(res) if c]
    if bad:
        print("CLIPPED", len(bad), bad[:12])
    return frames
