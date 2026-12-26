"""Build the project's original characters from the skeletal rig in muc_rig.py: python build_muc.py [id ...]."""
from __future__ import annotations

import math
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
from qc_check import inspect_paw_and_baseline
from sound_synth import generate_skin_sounds

FPS = dict(
    idle=8,
    walk=22,
    run=26,
    drag_toy=18,
    sit=8,
    loading=12,
    lie_down=6,
    sleep=6,
    wake_up=26,
    stretch=23,
    left_paw=30,
    right_paw=30,
    both_paws=28,
    roll=28,
    voice=23,
    purr_turn=26,
    spin_fall=24,
)

CHARACTERS = {
    "muc": dict(
        name=("Mực", "Muc"),
        tags=["cat", "black", "ink"],
        preset="cat",
        accent="#14B8A6",
        ink="#101116",
        call=("MEO!", "MEOW!"),
        say=("GỪ GỪ", "PURR"),
        toy_say=("LENG KENG!", "JINGLE!"),
        about=(
            "Mèo mực đen mắt ngọc, đi một chiếc tất trắng, mê bóng chuông.",
            "Ink-black cat with jade eyes and one white sock. Loves a bell ball.",
        ),
        prop_id="bell-ball",
        prop_stem="bell_ball",
        prop_label=("Bóng chuông", "Bell ball"),
        labels={
            "loading": ("Vờn bóng chuông", "Bat the bell"),
            "drag_toy": ("Đẩy bóng chuông", "Push the bell"),
            "purr_turn": ("Gừ và xoay", "Purr and turn"),
        },
    ),
    "com": dict(
        name=("Cốm", "Com"),
        tags=["rabbit", "brown", "scarf"],
        preset="bunny",
        accent="#5C7A46",
        ink="#5C341E",
        call=("CHÍT!", "SQUEAK!"),
        say=("NHAI NHAI", "MUNCH"),
        toy_say=("RỐP RỐP!", "CRUNCH!"),
        about=(
            "Thỏ nâu tai dài vểnh cong, quàng khăn xanh cốm, mê cà rốt tươi.",
            "Brown bunny with tall arched ears in a green scarf. Loves fresh carrots.",
        ),
        prop_id="carrot",
        prop_stem="carrot",
        prop_label=("Cà rốt tươi", "Fresh carrot"),
        labels={
            "loading": ("Gặm cà rốt", "Nibble carrot"),
            "drag_toy": ("Ôm cà rốt", "Carry carrot"),
            "purr_turn": ("Xoay mừng rỡ", "Happy binky"),
            "voice": ("Chít chít", "Squeak"),
        },
    ),
    "que": dict(
        name=("Quế", "Que"),
        tags=["fox", "red"],
        preset="custom",
        accent="#A83E30",
        ink="#521C18",
        call=("KÉC!", "YIP!"),
        say=("HÍ HÍ", "HEH HEH"),
        toy_say=("HẠT SỒI!", "ACORN!"),
        about=(
            "Cáo đỏ mắt hổ phách, đuôi xù chót trắng, thích vờn hạt sồi.",
            "Red fox with amber eyes and a bushy white-tipped tail. Loves woodland acorns.",
        ),
        prop_id="acorn",
        prop_stem="acorn",
        prop_label=("Hạt sồi rừng", "Woodland acorn"),
        labels={
            "loading": ("Vờn hạt sồi", "Toss the acorn"),
            "drag_toy": ("Tha hạt sồi", "Carry the acorn"),
            "purr_turn": ("Cười hí hí", "Fox giggle spin"),
            "voice": ("Kéc kéc", "Fox yip"),
        },
    ),
    "khoai": dict(
        name=("Khoai", "Khoai"),
        tags=["bear", "purple", "bow"],
        preset="custom",
        accent="#7A6296",
        ink="#3A2A4E",
        call=("GỪM!", "GRR!"),
        say=("MĂM MĂM", "YUM"),
        toy_say=("MẬT ONG!", "HONEY!"),
        about=(
            "Gấu tím khoai môn, thắt nơ vàng, mê hũ mật ong thơm.",
            "Taro-purple bear cub with a yellow bow. Loves sweet honey pots.",
        ),
        prop_id="honey-pot",
        prop_stem="honey_pot",
        prop_label=("Hũ mật ong", "Honey pot"),
        labels={
            "loading": ("Nếm mật ong", "Taste honey"),
            "drag_toy": ("Ôm hũ mật ong", "Carry honey pot"),
            "purr_turn": ("Gừm vui xoay", "Happy bear hum"),
            "voice": ("Gừm gừm", "Cub grunt"),
        },
    ),
    "dau": dict(
        name=("Đậu", "Dau"),
        tags=["dog", "patched", "collar"],
        preset="dog",
        accent="#3A7CA8",
        ink="#705238",
        call=("GÂU!", "WOOF!"),
        say=("HỪ HỪ", "PANT PANT"),
        toy_say=("BẮT BÓNG!", "FETCH!"),
        about=(
            "Cún kem đốm nâu, đeo vòng cổ xanh, mê rượt bóng tennis.",
            "Cream puppy with brown patches and a blue collar. Loves tennis balls.",
        ),
        prop_id="tennis-ball",
        prop_stem="tennis_ball",
        prop_label=("Bóng tennis", "Tennis ball"),
        labels={
            "loading": ("Đùa bóng tennis", "Play tennis ball"),
            "drag_toy": ("Tha bóng tennis", "Fetch tennis ball"),
            "purr_turn": ("Vẫy đuôi xoay", "Wag and spin"),
            "voice": ("Sủa gâu", "Woof"),
        },
    ),
}


def _hex_rgb(hx: str) -> np.ndarray:
    h = hx.lstrip("#")
    return np.array([int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)], dtype=np.float32)


def _stickerize_prop(rgb: np.ndarray, shape_mask: np.ndarray, inner_hex: str, out_size: int) -> np.ndarray:
    """Wrap a 4x-supersampled prop shape in a crisp dual die-cut border (innerHex + #FFFFFF) and downsample cleanly."""
    ss = rgb.shape[0] // out_size
    al = shape_mask.astype(np.float32)
    dist = cv2.distanceTransform((al < 0.5).astype(np.uint8), cv2.DIST_L2, 5)
    inner_w = max(1.6, out_size * 0.022) * ss
    outer_w = max(3.8, out_size * 0.056) * ss
    inner = np.maximum(cv2.GaussianBlur(np.clip(inner_w - dist + 0.5, 0.0, 1.0), (0, 0), 0.35 * ss), al)
    border = np.maximum(cv2.GaussianBlur(np.clip(outer_w - dist + 0.5, 0.0, 1.0), (0, 0), 0.55 * ss), inner)
    ink = _hex_rgb(inner_hex)
    pre = rgb * al[..., None] + ink * (inner - al)[..., None] + 255.0 * (border - inner)[..., None]
    im = cv2.resize(np.dstack([pre, border * 255.0]), (out_size, out_size), interpolation=cv2.INTER_AREA)
    out = np.dstack([np.clip(im[..., :3] / np.maximum(im[..., 3:] / 255.0, 1e-4), 0.0, 255.0), im[..., 3]])
    out = np.rint(np.clip(out, 0.0, 255.0)).astype(np.uint8)
    out[out[..., 3] < 16] = 0
    return out


def _prop_grid(n: int, ss: int = 4) -> tuple[np.ndarray, np.ndarray]:
    y, x = (np.mgrid[0 : n * ss, 0 : n * ss].astype(np.float32) + 0.5) / (n * ss / 2.0) - 1.0
    return x, y


def bell_sprite(n: int = 128, inner_hex: str = "#101116") -> np.ndarray:
    x, y = _prop_grid(n)
    rad = 0.74
    r = np.hypot(x, y)
    mask = r <= rad
    z = np.sqrt(np.clip(1.0 - (r / rad) ** 2, 0.0, 1.0))
    lit = np.clip(-0.35 * x / rad - 0.58 * y / rad + 0.62 * z, 0.0, 1.0)[..., None]
    c = np.array([124, 38, 28], np.float32) + lit * np.array([120, 62, 46], np.float32)
    gold = (np.abs(y - 0.09 * z) < 0.095) | (np.hypot(x, y - 0.31) < 0.145)
    c[gold] = (np.array([196, 150, 72], np.float32) + lit * np.array([58, 66, 62], np.float32))[gold]
    spec = np.exp(-((x + 0.24) ** 2 + (y + 0.26) ** 2) / 0.022)[..., None]
    c = np.clip(c + spec * 55.0, 0.0, 255.0)
    return _stickerize_prop(c, mask, inner_hex, n)


def carrot_sprite(n: int = 128, inner_hex: str = "#5C341E") -> np.ndarray:
    x, y = _prop_grid(n)
    # Tilt carrot diagonally (-38 deg): u along body (-bottom tip .. +top leafy crown), v perpendicular
    ang = math.radians(-38.0)
    ca, sa = math.cos(ang), math.sin(ang)
    u = x * ca - y * sa
    v = x * sa + y * ca
    # Plump tapered carrot body u in [-0.74, 0.34]
    t = np.clip((u + 0.74) / 1.08, 0.0, 1.0)
    half_w = 0.055 + 0.275 * (t ** 0.72)
    body = (u >= -0.74) & (u <= 0.34) & (np.abs(v) <= half_w)
    # Round top shoulder & tapered bottom tip
    body |= np.hypot(u - 0.26, v / 1.06) <= 0.315
    body |= np.hypot(u + 0.67, v) <= 0.095
    # 3-leaf clover-style leafy crown at u > 0.34 (natural olive-emerald green, zero chroma spill)
    lu, lv = u - 0.48, v
    leaf_c = ((lu - 0.12) / 0.26) ** 2 + (lv / 0.135) ** 2 <= 1.0
    leaf_u = ((lu - 0.03) / 0.23) ** 2 + ((lv + 0.19) / 0.125) ** 2 <= 1.0
    leaf_d = ((lu - 0.03) / 0.23) ** 2 + ((lv - 0.19) / 0.125) ** 2 <= 1.0
    leaves = leaf_c | leaf_u | leaf_d
    mask = body | leaves

    c = np.zeros((*x.shape, 3), np.float32)
    # Rounded carrot shading
    nz = np.sqrt(np.clip(1.0 - (v / np.maximum(half_w, 0.08)) ** 2, 0.0, 1.0))
    lit = np.clip(-0.35 * (v / np.maximum(half_w, 0.08)) + 0.25 * t + 0.65 * nz, 0.0, 1.0)[..., None]
    orange = np.array([212, 92, 22], np.float32) + lit * np.array([42, 68, 26], np.float32)
    # Subtle horizontal carrot texture ridges
    grooves = (
        ((np.abs(u + 0.32) < 0.026) & (v > -0.06) & (v < 0.18))
        | ((np.abs(u + 0.02) < 0.026) & (v > -0.20) & (v < 0.07))
        | ((np.abs(u - 0.20) < 0.026) & (v > -0.03) & (v < 0.21))
    )
    orange[grooves] *= 0.78
    # Natural herb green (g - r <= 38 so zero chroma-green spill!)
    l_lit = np.clip(0.55 - 0.45 * y + 0.25 * x, 0.0, 1.0)[..., None]
    green = np.array([86, 124, 48], np.float32) + l_lit * np.array([46, 48, 28], np.float32)
    c[leaves] = green[leaves]
    c[body] = orange[body]
    return _stickerize_prop(np.clip(c, 0.0, 255.0), mask, inner_hex, n)


def tennis_ball_sprite(n: int = 128, inner_hex: str = "#705238") -> np.ndarray:
    x, y = _prop_grid(n)
    rad = 0.74
    r = np.hypot(x, y)
    mask = r <= rad
    z = np.sqrt(np.clip(1.0 - (r / rad) ** 2, 0.0, 1.0))
    lit = np.clip(-0.35 * x / rad - 0.56 * y / rad + 0.64 * z, 0.0, 1.0)[..., None]
    # Iconic bright chartreuse-yellow tennis ball (r≈g so g - max(r, b) <= 12 -> 0 chroma-green spill!)
    c = np.array([154, 166, 38], np.float32) + lit * np.array([88, 86, 46], np.float32)
    # Classic curved dual white tennis seams
    seam_l = np.abs(np.hypot(x + 0.66, y) - 0.46) < 0.055
    seam_r = np.abs(np.hypot(x - 0.66, y) - 0.46) < 0.055
    seam = mask & (seam_l | seam_r)
    c[seam] = (np.array([224, 228, 220], np.float32) + lit * np.array([30, 28, 32], np.float32))[seam]
    return _stickerize_prop(np.clip(c, 0.0, 255.0), mask, inner_hex, n)


def honey_pot_sprite(n: int = 128, inner_hex: str = "#3A2A4E") -> np.ndarray:
    x, y = _prop_grid(n)
    # Plump round terracotta pot belly centered at (0, 0.14)
    belly = ((x / 0.64) ** 2 + ((y - 0.16) / 0.54) ** 2) <= 1.0
    # Flat bottom trim so pot sits firmly
    belly &= y <= 0.64
    # Neck + flared lip at top
    neck = (np.abs(x) <= 0.44) & (y >= -0.44) & (y <= -0.18)
    rim = ((x / 0.54) ** 2 + ((y + 0.42) / 0.16) ** 2) <= 1.0
    mask = belly | neck | rim

    nx = np.clip(x / 0.66, -1.0, 1.0)
    nz = np.sqrt(np.clip(1.0 - nx * nx, 0.0, 1.0))
    lit = np.clip(-0.36 * nx - 0.34 * y + 0.66 * nz, 0.0, 1.0)[..., None]
    # Warm terracotta clay pot
    clay = np.array([148, 76, 38], np.float32) + lit * np.array([82, 54, 34], np.float32)
    # Warm cream label band across pot front
    band = belly & (y > 0.02) & (y < 0.34) & (np.abs(x) < 0.42)
    clay[band] = (np.array([236, 214, 174], np.float32) + lit * np.array([18, 24, 26], np.float32))[band]
    # Golden dripping honey glaze over top rim and spilling down the front
    drip_line = -0.18 + 0.15 * np.cos(x * 7.2) + 0.12 * np.exp(-((x - 0.16) / 0.12) ** 2) + 0.09 * np.exp(-((x + 0.24) / 0.11) ** 2)
    honey = mask & (y <= drip_line)
    gold = np.array([214, 146, 24], np.float32) + lit * np.array([40, 68, 36], np.float32)
    spec = np.exp(-((x + 0.18) ** 2 + (y + 0.38) ** 2) / 0.022)[..., None]
    gold = np.clip(gold + spec * 60.0, 0.0, 255.0)
    c = clay
    c[honey] = gold[honey]
    return _stickerize_prop(np.clip(c, 0.0, 255.0), mask, inner_hex, n)


def acorn_sprite(n: int = 128, inner_hex: str = "#521C18") -> np.ndarray:
    x, y = _prop_grid(n)
    # Tilt acorn jauntily by +22 deg
    ang = math.radians(22.0)
    ca, sa = math.cos(ang), math.sin(ang)
    u = x * ca - y * sa
    v = x * sa + y * ca  # +v is down toward pointy nut tip, -v is up toward oak cap & stem
    # Glossy chestnut nut body
    nut = ((u / 0.47) ** 2 + ((v - 0.15) / 0.50) ** 2) <= 1.0
    tip = np.hypot(u, v - 0.59) <= 0.11
    nut |= tip
    # Textured dark oak cap dome on top
    cap_dome = (((u / 0.57) ** 2 + ((v + 0.15) / 0.36) ** 2) <= 1.0) & (v <= -0.04)
    # Curved cute stem on top of cap
    stem = (np.abs(u - 0.06 * ((v + 0.52) * 3.0)) <= 0.075) & (v >= -0.70) & (v <= -0.44)
    mask = nut | cap_dome | stem

    nx = np.clip(u / 0.55, -1.0, 1.0)
    nz = np.sqrt(np.clip(1.0 - nx * nx, 0.0, 1.0))
    lit = np.clip(-0.36 * nx - 0.42 * v + 0.62 * nz, 0.0, 1.0)[..., None]
    nut_col = np.array([148, 78, 28], np.float32) + lit * np.array([96, 68, 34], np.float32)
    spec = np.exp(-((u + 0.16) ** 2 + (v - 0.08) ** 2) / 0.025)[..., None]
    nut_col = np.clip(nut_col + spec * 68.0, 0.0, 255.0)

    cap_col = np.array([76, 44, 24], np.float32) + lit * np.array([46, 32, 20], np.float32)
    hatch = (np.sin((u + v) * 28.0) > 0.72) | (np.sin((u - v) * 28.0) > 0.72)
    cap_col[hatch] *= 0.78

    c = nut_col
    c[cap_dome | stem] = cap_col[cap_dome | stem]
    return _stickerize_prop(np.clip(c, 0.0, 255.0), mask, inner_hex, n)


PROP_RENDERERS = {
    "bell_ball": bell_sprite,
    "carrot": carrot_sprite,
    "tennis_ball": tennis_ball_sprite,
    "honey_pot": honey_pot_sprite,
    "acorn": acorn_sprite,
}


def bones(sid: str = "muc") -> list[dict]:
    """Canonical 20 bones projected to the front view with explicit spine hierarchy and limb-aligned leaf tips."""
    p, st, cam, k = rig.STAND, rig.STYLES[sid], rig.rot(0, rig.PITCH), rig.FRAME / rig.SPAN
    foot = (cam @ p["FL"])[1] - 0.09

    def at(v):
        q = cam @ np.asarray(v, np.float32)
        return np.array([rig.FRAME / 2 + q[0] * k, rig.BASELINE - (q[1] - foot) * k])

    pe, ch, hd = p["pelvis"], p["chest"], p["head"]
    pts = {
        "root": (None, np.array([rig.FRAME / 2, rig.BASELINE], dtype=np.float64)),
        "pelvis": ("root", at(pe)),
        "spine": ("pelvis", at((pe + ch) / 2)),
        "chest": ("spine", at(ch)),
        "neck": ("chest", at((ch + hd) / 2)),
        "head": ("neck", at(hd)),
    }
    ear_kind = st["ears"]
    # bone "l" is the viewer's left (s = -1)
    for n, s in (("l", -1), ("r", 1)):
        side = "R" if s < 0 else "L"
        if ear_kind == "bunny":
            eb, et = rig.V(0.11 * s, 0.20, -0.02), rig.V(0.21 * s, 0.56, 0.02)
        elif ear_kind == "tall":
            eb, et = rig.V(0.16 * s, 0.15, -0.01), rig.V(0.24 * s, 0.46, -0.04)
        elif ear_kind == "round":
            eb, et = rig.V(0.17 * s, 0.17, -0.01), rig.V(0.23 * s, 0.25, -0.03)
        elif ear_kind == "drop":
            eb, et = rig.V(0.22 * s, 0.16, -0.02), rig.V(0.30 * s, -0.03, 0.02)
        else:
            eb, et = rig.V(0.17 * s, 0.16, 0.0), rig.V(0.235 * s, 0.37, -0.04)
        pts[f"ear_{n}_base"] = ("head", at(hd + eb))
        pts[f"ear_{n}_tip"] = (f"ear_{n}_base", at(hd + et))
        pts[f"arm_{n}_shoulder"] = ("chest", at(ch + rig.V(0.115 * s, -0.06, 0.02)))
        pts[f"arm_{n}_paw"] = (f"arm_{n}_shoulder", at(p["F" + side]))
        pts[f"leg_{n}_hip"] = ("pelvis", at(pe + rig.V(0.115 * s, -0.06, -0.02)))
        pts[f"leg_{n}_foot"] = (f"leg_{n}_hip", at(p["H" + side]))

    pts["tail_base"] = ("pelvis", at(pe + rig.V(0, 0.09, -0.17)))
    if st["tail"] == "puff":
        pts["tail_tip"] = ("tail_base", at(pe + rig.V(0, 0.15, -0.32)))
    elif st.get("tail_bias"):
        # Reflect gentle side-swept fox/dog tail tip in front view
        pts["tail_tip"] = ("tail_base", at(pe + rig.V(0.32, 0.46, -0.45)))
    else:
        pts["tail_tip"] = ("tail_base", at(pe + rig.V(0, 0.65, -0.40)))

    # Explicit primary child along spine/limbs so multi-child parents (pelvis, chest, head) never get overwritten
    primary_child = {
        "pelvis": "spine",
        "spine": "chest",
        "chest": "neck",
        "neck": "head",
        "ear_l_base": "ear_l_tip",
        "ear_r_base": "ear_r_tip",
        "arm_l_shoulder": "arm_l_paw",
        "arm_r_shoulder": "arm_r_paw",
        "leg_l_hip": "leg_l_foot",
        "leg_r_hip": "leg_r_foot",
        "tail_base": "tail_tip",
    }
    color = lambda n: next(
        (c for k_, c in dict(ear="#5EEAD4", arm="#F472B6", leg="#38BDF8", tail="#A78BFA").items() if n.startswith(k_)),
        "#FBBF24",
    )
    order = [
        "root", "pelvis", "spine", "chest", "neck", "head",
        "ear_l_base", "ear_l_tip", "ear_r_base", "ear_r_tip",
        "arm_l_shoulder", "arm_l_paw", "arm_r_shoulder", "arm_r_paw",
        "leg_l_hip", "leg_l_foot", "leg_r_hip", "leg_r_foot",
        "tail_base", "tail_tip",
    ]
    out = []
    for n in order:
        par, xy = pts[n]
        d = xy - pts[par][1] if par else xy
        if not par:
            v = np.zeros(2)
        elif n in primary_child:
            v = pts[primary_child[n]][1] - xy
        elif n == "head":
            ear_mid = 0.5 * (pts["ear_l_base"][1] + pts["ear_r_base"][1])
            v = ear_mid - xy
        else:
            # Leaf bone extends cleanly along its parent-to-leaf limb vector (8px tip)
            seg_len = float(np.hypot(*d))
            v = (d / seg_len) * 8.0 if seg_len > 1e-4 else np.array([0.0, -8.0])
        out.append({
            "id": n,
            "parent": par,
            "x": round(float(d[0]), 2),
            "y": round(float(d[1]), 2),
            "length": round(float(np.hypot(*v)), 2),
            "rotationDeg": round(float(np.degrees(np.arctan2(v[1], v[0]))), 1) if par else 0,
            "scaleX": 1,
            "scaleY": 1,
            "colorHex": color(n),
        })
    return out


def build_character(sid: str) -> None:
    t0, c, skin = time.time(), CHARACTERS[sid], REPO_ROOT / "skins" / sid
    frames = rig.bake(name=sid)
    for attempt in range(3):
        try:
            generate_skin_sounds(sid, skin / "sounds")
            break
        except OSError:
            if attempt == 2:
                raise
            time.sleep(0.4)

    # Remove stale prop PNGs from earlier builds before writing species-authentic props
    props_dir = skin / "props"
    if props_dir.is_dir():
        for old_png in props_dir.glob("*.png"):
            old_png.unlink()

    stem = c["prop_stem"]
    prop_fn = PROP_RENDERERS[stem]
    call, say, toy_say = c["call"], c["say"], c["toy_say"]
    out = write_pack(
        skin,
        frames,
        frame=rig.FRAME,
        baseline=rig.BASELINE,
        fps=FPS,
        bones=bones(sid),
        labels=c["labels"],
        sound_synth_preset=c["preset"],
        props={
            f"{stem}.png": prop_fn(128, c["ink"]),
            f"{stem}_icon.png": prop_fn(48, c["ink"]),
        },
        info=dict(
            id=sid,
            tags=[*c["tags"], "original"],
            name=dict(zip(("vi", "en"), c["name"])),
            description=dict(zip(("vi", "en"), c["about"])),
            accentColorHex=c["accent"],
            outlineTheme={
                "innerHex": c["ink"],
                "outerHex": "#FFFFFF",
                "innerWidthPx": 1.5,
                "outerWidthPx": 3,
                "shadowRgba": "rgba(15, 23, 42, 0.05)",
            },
            prop={
                "id": c["prop_id"],
                "label": dict(zip(("vi", "en"), c["prop_label"])),
                "icon": f"props/{stem}_icon.png",
                "sprite": f"props/{stem}.png",
                "displaySizePx": 26,
                "anchor": {"x": 0.5, "y": 0.5},
            },
            speechLines={"vi": [call[0], say[0], toy_say[0]], "en": [call[1], say[1], toy_say[1]]},
            stateSpeechLines={
                "voice": {"vi": [call[0]], "en": [call[1]]},
                "drag_toy": {"vi": [toy_say[0]], "en": [toy_say[1]]},
                "sleep": {"vi": ["Zzz"], "en": ["Zzz"]},
            },
        ),
    )
    paw_qc = inspect_paw_and_baseline(skin_dir=skin)
    if not paw_qc["passed"]:
        raise RuntimeError(f"Paw/baseline QC failed for {sid}: {paw_qc['failures']}")
    print(out, paw_qc, f"{time.time() - t0:.0f}s", flush=True)


if __name__ == "__main__":
    for sid in sys.argv[1:] or CHARACTERS:
        build_character(sid)
