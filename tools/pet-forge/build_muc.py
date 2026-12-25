"""Build the project's original characters from the skeletal rig in muc_rig.py: python build_muc.py [id ...]."""
from __future__ import annotations

import sys
import time
from pathlib import Path

import cv2
import numpy as np

_THIS_DIR = Path(__file__).resolve().parent
if str(_THIS_DIR) not in sys.path:
    sys.path.insert(0, str(_THIS_DIR))

import muc_rig as rig
from character_pack import REPO_ROOT, write_pack
from sound_synth import generate_skin_sounds

FPS = dict(idle=8, walk=20, run=22, drag_toy=18, sit=8, loading=12, lie_down=6, sleep=6, wake_up=26, stretch=23, left_paw=29,
           right_paw=29, both_paws=26, roll=12, voice=23, purr_turn=22, spin_fall=19)
CHARACTERS = {
    "muc": dict(name=("Mực", "Muc"), tags=["cat", "black", "ink"], accent="#14B8A6", ink="#101116", call=("MEO!", "MEOW!"), say=("GỪ GỪ", "PURR"),
                about=("Mèo mực đen mắt ngọc, đi một chiếc tất trắng, mê bóng chuông.", "Ink-black cat with jade eyes and one white sock. Loves a bell ball.")),
    "com": dict(name=("Cốm", "Com"), tags=["rabbit", "brown", "scarf"], accent="#5C7A46", ink="#5C341E", call=("CHÍT!", "SQUEAK!"), say=("NHAI NHAI", "MUNCH"),
                about=("Thỏ nâu tai cụp, quàng khăn xanh cốm.", "Brown lop-eared rabbit in a green scarf.")),
    "que": dict(name=("Quế", "Que"), tags=["fox", "red"], accent="#A83E30", ink="#521C18", call=("KÉC!", "YIP!"), say=("HÍ HÍ", "HEH HEH"),
                about=("Cáo đỏ mắt hổ phách, đuôi to chót trắng.", "Red fox with amber eyes and a big white-tipped tail.")),
    "khoai": dict(name=("Khoai", "Khoai"), tags=["bear", "purple", "bow"], accent="#7A6296", ink="#3A2A4E", call=("GỪM!", "GRR!"), say=("MĂM MĂM", "YUM"),
                  about=("Gấu tím khoai môn, thắt nơ vàng.", "Taro-purple bear with a yellow bow.")),
    "dau": dict(name=("Đậu", "Dau"), tags=["dog", "patched", "collar"], accent="#3A7CA8", ink="#705238", call=("GÂU!", "WOOF!"), say=("HỪ HỪ", "PANT PANT"),
                about=("Cún kem đốm nâu, đeo vòng cổ xanh.", "Cream puppy with brown patches and a blue collar.")),
}
LABELS = {"loading": ("Vờn bóng chuông", "Bat the bell"), "drag_toy": ("Đẩy bóng chuông", "Push the bell")}


def ball_sprite(n=128):
    y, x = (np.mgrid[0:n * 4, 0:n * 4].astype(np.float32) + .5) / (n * 2) - 1
    r = np.hypot(x, y)
    z = np.sqrt(np.clip(1 - (r / .84) ** 2, 0, 1))
    lit = np.clip(-.35 * x / .84 - .6 * y / .84 + .6 * z, 0, 1)[..., None]
    c = np.array([120, 40, 26]) + lit * np.array([116, 60, 44])
    gold = (abs(y - .10 * z) < .11) | (np.hypot(x, y - .36) < .17)
    c[gold] = (np.array([190, 146, 70]) + lit * np.array([62, 66, 62]))[gold]
    c[r > .84] = 255
    im = cv2.resize(np.dstack([c, (r < .96) * 255.0]).astype(np.float32), (n, n), interpolation=cv2.INTER_AREA)
    im = np.rint(np.clip(im, 0, 255)).astype(np.uint8)
    im[im[..., 3] < 16] = 0
    return im


def bones():
    """Canonical 20 bones, placed by projecting the standing pose to the front view."""
    p, cam, k = rig.STAND, rig.rot(0, rig.PITCH), rig.FRAME / rig.SPAN
    foot = (cam @ p["FL"])[1] - .09

    def at(v):
        q = cam @ np.asarray(v, np.float32)
        return np.array([rig.FRAME / 2 + q[0] * k, rig.BASELINE - (q[1] - foot) * k])
    pe, ch, hd = p["pelvis"], p["chest"], p["head"]
    pts = {"root": (None, np.array([rig.FRAME / 2, rig.BASELINE])), "pelvis": ("root", at(pe)), "spine": ("pelvis", at((pe + ch) / 2)),
           "chest": ("spine", at(ch)), "neck": ("chest", at((ch + hd) / 2)), "head": ("neck", at(hd))}
    # bone "l" is the viewer's left
    for n, s in (("l", -1), ("r", 1)):
        side = "R" if s < 0 else "L"
        pts[f"ear_{n}_base"] = ("head", at(hd + rig.V(.17 * s, .16, 0)))
        pts[f"ear_{n}_tip"] = (f"ear_{n}_base", at(hd + rig.V(.235 * s, .37, -.04)))
        pts[f"arm_{n}_shoulder"] = ("chest", at(ch + rig.V(.115 * s, -.06, .02)))
        pts[f"arm_{n}_paw"] = (f"arm_{n}_shoulder", at(p["F" + side]))
        pts[f"leg_{n}_hip"] = ("pelvis", at(pe + rig.V(.115 * s, -.06, -.02)))
        pts[f"leg_{n}_foot"] = (f"leg_{n}_hip", at(p["H" + side]))
    pts["tail_base"] = ("pelvis", at(pe + rig.V(0, .09, -.17)))
    pts["tail_tip"] = ("tail_base", at(pe + rig.V(0, .65, -.40)))
    child = {par: n for n, (par, _) in pts.items() if par}
    color = lambda n: next((c for k_, c in dict(ear="#5EEAD4", arm="#F472B6", leg="#38BDF8", tail="#A78BFA").items() if n.startswith(k_)), "#FBBF24")
    order = ["root", "pelvis", "spine", "chest", "neck", "head", "ear_l_base", "ear_l_tip", "ear_r_base", "ear_r_tip", "arm_l_shoulder", "arm_l_paw",
             "arm_r_shoulder", "arm_r_paw", "leg_l_hip", "leg_l_foot", "leg_r_hip", "leg_r_foot", "tail_base", "tail_tip"]
    out = []
    for n in order:
        par, xy = pts[n]
        d = xy - pts[par][1] if par else xy
        v = pts[child[n]][1] - xy if n in child and par else np.array([0, -8.0]) if par else np.zeros(2)
        out.append({"id": n, "parent": par, "x": round(float(d[0]), 2), "y": round(float(d[1]), 2), "length": round(float(np.hypot(*v)), 2),
                    "rotationDeg": round(float(np.degrees(np.arctan2(v[1], v[0]))), 1) if par else 0, "scaleX": 1, "scaleY": 1, "colorHex": color(n)})
    return out


def build_character(sid: str) -> None:
    t0, c, skin = time.time(), CHARACTERS[sid], REPO_ROOT / "skins" / sid
    frames = rig.bake(name=sid)
    generate_skin_sounds(sid, skin / "sounds")
    call, say = c["call"], c["say"]
    out = write_pack(
        skin, frames, frame=rig.FRAME, baseline=rig.BASELINE, fps=FPS, bones=bones(), labels=LABELS,
        props={"bell_ball.png": ball_sprite(128), "bell_ball_icon.png": ball_sprite(48)},
        info=dict(id=sid, tags=[*c["tags"], "original"], name=dict(zip(("vi", "en"), c["name"])), description=dict(zip(("vi", "en"), c["about"])), accentColorHex=c["accent"],
                  outlineTheme={"innerHex": c["ink"], "outerHex": "#FFFFFF", "innerWidthPx": 1.5, "outerWidthPx": 3, "shadowRgba": "rgba(15, 23, 42, 0.05)"},
                  prop={"id": "bell-ball", "label": {"vi": "Bóng chuông", "en": "Bell ball"}, "icon": "props/bell_ball_icon.png", "sprite": "props/bell_ball.png", "displaySizePx": 26, "anchor": {"x": .5, "y": .5}},
                  speechLines={"vi": [call[0], say[0], "LENG KENG!"], "en": [call[1], say[1], "JINGLE!"]},
                  stateSpeechLines={"voice": {"vi": [call[0]], "en": [call[1]]}, "drag_toy": {"vi": ["LENG KENG!"], "en": ["JINGLE!"]}, "sleep": {"vi": ["Zzz"], "en": ["Zzz"]}}))
    print(out, f"{time.time() - t0:.0f}s", flush=True)


if __name__ == "__main__":
    for sid in sys.argv[1:] or CHARACTERS:
        build_character(sid)
