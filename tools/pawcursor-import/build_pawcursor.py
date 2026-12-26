"""Convert PawCursor's seven cats (MIT, (c) 2026 miniongk, https://github.com/miniongk/PawCursor) into skin packs.

    python tools/pawcursor-import/build_pawcursor.py [skin id ...] [--src <PawCursor checkout>]

Needs the C# compiler that ships with Windows (.NET Framework 4). PawCursor draws its cats and toy icons with code,
so the borderless 2x-supersampled frames and toy props are rendered by its own MIT sources and we apply unified
4-background dual sticker outlines (coat-harmonized dark inner contour + pure #FFFFFF outer border), ground alignment,
and skin packing. The MIT licence travels inside every pack.
"""
from __future__ import annotations

import argparse
import math
import os
import shutil
import subprocess
import sys
import tempfile
import time

from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from typing import Any

import cv2
import numpy as np
from PIL import Image

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "pet-forge"))
from character_pack import REPO_ROOT, write_pack
from postprocess import ALPHA_CUTOFF_DEFAULT, hex_to_rgb
from qc_check import _measure_perimeter_contrast, inspect_paw_and_baseline


CSC = Path(os.environ["WINDIR"]) / "Microsoft.NET" / "Framework64" / "v4.0.30319" / "csc.exe"
SOURCES = ("Posture", "Movement", "Gestures", "Cat", "Surface", "Fur", "Accents", "CursorToys")

FRAME = 192
SS = 2                 # 2x supersampled borderless render (384x384) -> crisp EDT dual outline -> INTER_AREA 192x192
DRAW_Y = 150           # 3D floor origin (0,0,0) in 192px canvas coordinates
BASELINE = 163         # Idle opaque front-paw ground contact line (hotspotAnchor.y = 163/192 = 0.8490)
UNIT = 1.22
INNER_PX = 1.8         # Coat-harmonized dark inner contour width (192px units)
OUTER_PX = 2.8         # Pure #FFFFFF outer die-cut sticker border width (192px units)
SHADOW_RGBA = (45, 32, 31, 38)  # rgba(45, 32, 31, 0.15)
NO_SHADOW_CLIPS = frozenset({"roll", "act_pounce"})

FPS: dict[str, float] = {
    "idle": 8,
    "walk": 22,
    "run": 26,
    "drag_toy": 18,
    "sit": 8,
    "loading": 9,
    "lie_down": 10,
    "sleep": 6,
    "wake_up": 26,
    "stretch": 22,
    "left_paw": 30,
    "right_paw": 30,
    "both_paws": 28,
    "roll": 28,
    "voice": 23,
    "purr_turn": 26,
    "spin_fall": 24,
}

# MIT PawCursor toy prop catalogue rendered from CursorToys.DrawToyIcon
PROPS_META: dict[str, dict[str, Any]] = {
    "feather": {
        "id": "feather",
        "file": "feather",
        "label": {"vi": "Lông vũ vờn mèo", "en": "Feather wand"},
        "displaySizePx": 28,
    },
    "dried_fish": {
        "id": "dried-fish",
        "file": "dried_fish",
        "label": {"vi": "Cá khô nướng", "en": "Dried fish"},
        "displaySizePx": 28,
    },
    "yarn": {
        "id": "yarn",
        "file": "yarn",
        "label": {"vi": "Cuộn len hồng", "en": "Pink yarn ball"},
        "displaySizePx": 26,
    },
    "toy_mouse": {
        "id": "toy-mouse",
        "file": "toy_mouse",
        "label": {"vi": "Chuột bông", "en": "Plush toy mouse"},
        "displaySizePx": 28,
    },
}

# Per-coat rich bilingual metadata, coat-harmonized inner contour, MIT prop, and sound overrides
CATS: dict[str, dict[str, Any]] = {
    "paw-black": {
        "coat": 0,
        "name": ("Mèo đen", "Black cat"),
        "ink": "#101014",
        "accent": "#6B4E8E",
        "prop": "feather",
        "about": (
            "Mèo đen lông nhung, mắt hổ phách tinh anh, thích rình vờn lông vũ.",
            "Velvety black cat with bright golden eyes who loves stalking feathers.",
        ),
        "labels": {
            "drag_toy": ("Vờn lông vũ", "Chase the feather"),
            "voice": ("Meo trầm", "Velvet meow"),
            "loading": ("Rình mồi", "Stalking..."),
            "purr_turn": ("Gừ xoay tròn", "Velvet purr spin"),
        },
        "speechLines": {
            "vi": ["MEO~", "GỪ GỪ...", "RÌNH NÈ!"],
            "en": ["MEOW~", "PURRR...", "GOTCHA!"],
        },
        "stateSpeechLines": {
            "voice": {"vi": ["MEO~", "MEO NÈ!"], "en": ["MEOW~", "MROW!"]},
            "drag_toy": {"vi": ["LÔNG VŨ!", "VỒ NÈ!"], "en": ["FEATHER!", "POUNCE!"]},
            "purr_turn": {"vi": ["GỪ GỪ~"], "en": ["PURRR~"]},
            "sleep": {"vi": ["Zzz..."], "en": ["Zzz..."]},
        },
        "soundOverrides": {},
    },
    "paw-orange": {
        "coat": 1,
        "name": ("Mèo cam", "Orange tabby"),
        "ink": "#7A3E14",
        "accent": "#F08A32",
        "prop": "dried_fish",
        "about": (
            "Mèo cam vằn đậm siêu háu ăn, hay ríu rít đòi cá khô giòn.",
            "Cheerful striped orange tabby who chirps eagerly for dried fish.",
        ),
        "labels": {
            "drag_toy": ("Săn cá khô", "Chase dried fish"),
            "voice": ("Ríu rít", "Happy chirp"),
            "loading": ("Đợi đồ ăn", "Waiting for snacks"),
            "purr_turn": ("Mừng có cá", "Snack-time spin"),
        },
        "speechLines": {
            "vi": ["BRRRP!", "CÁ KHÔ ĐÂU?", "MEO CHÍP!"],
            "en": ["BRRRP!", "SNACK TIME!", "CHIRP!"],
        },
        "stateSpeechLines": {
            "voice": {"vi": ["BRRRP!", "CHÍP MEO!"], "en": ["BRRRP!", "CHIRP!"]},
            "drag_toy": {"vi": ["CÁ KHÔ!", "MĂM MĂM!"], "en": ["FISHY!", "NOM NOM!"]},
            "purr_turn": {"vi": ["NGON QUÁ~"], "en": ["YUMMY PURR~"]},
            "sleep": {"vi": ["Zzz... cá..."], "en": ["Zzz... fish..."]},
        },
        "soundOverrides": {"voice": "chirp", "wake_up": "meow"},
    },
    "paw-white": {
        "coat": 2,
        "name": ("Mèo trắng", "White cat"),
        "ink": "#5B5B66",
        "accent": "#8C8C99",
        "prop": "yarn",
        "about": (
            "Mèo trắng muốt có dấu tim xám trên trán, mê vờn cuộn len hồng.",
            "Snowy white cat with a grey forehead heart who adores pink yarn.",
        ),
        "labels": {
            "drag_toy": ("Vờn cuộn len", "Play with yarn"),
            "voice": ("Meo dịu dàng", "Soft meow"),
            "loading": ("Gỡ rối len", "Untangling yarn"),
            "purr_turn": ("Xoay yêu thương", "Heartfelt purr"),
        },
        "speechLines": {
            "vi": ["MEO~ ♡", "GỪ ÊM ÁI", "CUỘN LEN!"],
            "en": ["MEW~ ♡", "SOFT PURR", "YARN TIME!"],
        },
        "stateSpeechLines": {
            "voice": {"vi": ["MEO~ ♡", "MEO NHỎ!"], "en": ["MEW~ ♡", "MEOW!"]},
            "drag_toy": {"vi": ["LEN HỒNG!", "LĂN NÀO!"], "en": ["YARN!", "ROLL IT!"]},
            "purr_turn": {"vi": ["YÊU QUÁ~"], "en": ["LOVE PURR~"]},
            "sleep": {"vi": ["Zzz ♡"], "en": ["Zzz ♡"]},
        },
        "soundOverrides": {},
    },
    "paw-calico": {
        "coat": 3,
        "name": ("Mèo tam thể", "Calico"),
        "ink": "#4A3A34",
        "accent": "#E08B45",
        "prop": "toy_mouse",
        "about": (
            "Mèo tam thể trắng cam đen lanh lợi, chuyên rượt bắt chuột bông.",
            "Spirited tricolor calico who loves batting plush toy mice.",
        ),
        "labels": {
            "drag_toy": ("Rượt chuột bông", "Chase toy mouse"),
            "voice": ("Meo lanh lảnh", "Bright meow"),
            "loading": ("Rình chuột", "Spotting mouse"),
            "purr_turn": ("Xoay may mắn", "Lucky spin"),
        },
        "speechLines": {
            "vi": ["MEO NHA!", "BẮT CHUỘT!", "GỪ RỘN RÀNG"],
            "en": ["MEOW!", "MOUSE HUNT!", "LUCKY PURR"],
        },
        "stateSpeechLines": {
            "voice": {"vi": ["MEO NHA!", "MÉO MEO!"], "en": ["MEOW!", "MEW MEW!"]},
            "drag_toy": {"vi": ["CHUỘT KÌA!", "ĐỨNG LẠI!"], "en": ["MOUSE!", "CATCH IT!"]},
            "purr_turn": {"vi": ["VUI QUÁ~"], "en": ["HAPPY SPIN~"]},
            "sleep": {"vi": ["Zzz"], "en": ["Zzz"]},
        },
        "soundOverrides": {},
    },
    "paw-silver": {
        "coat": 4,
        "name": ("Mèo vằn bạc", "Silver tabby"),
        "ink": "#3E4148",
        "accent": "#8A93A3",
        "prop": "toy_mouse",
        "about": (
            "Mèo lông ngắn Mỹ vằn bạc thanh lịch, tay săn chuột bông cừ khôi.",
            "Sleek silver American Shorthair tabby and nimble toy-mouse hunter.",
        ),
        "labels": {
            "drag_toy": ("Săn chuột bông", "Stalk toy mouse"),
            "voice": ("Meo thanh", "Crisp meow"),
            "loading": ("Quan sát", "Observing..."),
            "purr_turn": ("Xoay uyển chuyển", "Graceful purr"),
        },
        "speechLines": {
            "vi": ["MEO!", "TÓM GỌN!", "GỪ GỪ~"],
            "en": ["MEOW!", "TARGET LOCKED!", "PURR~"],
        },
        "stateSpeechLines": {
            "voice": {"vi": ["MEO!", "MEO THANH!"], "en": ["MEOW!", "PRRP!"]},
            "drag_toy": {"vi": ["CHUỘT BÔNG!", "VỒ CHUẨN!"], "en": ["TOY MOUSE!", "SNAGGED!"]},
            "purr_turn": {"vi": ["ÊM QUÁ~"], "en": ["SMOOTH PURR~"]},
            "sleep": {"vi": ["Zzz"], "en": ["Zzz"]},
        },
        "soundOverrides": {},
    },
    "paw-tabby": {
        "coat": 5,
        "name": ("Mèo mướp", "Brown tabby"),
        "ink": "#4A3524",
        "accent": "#A9793F",
        "prop": "dried_fish",
        "about": (
            "Mèo mướp vằn nâu đen nhanh nhẹn, vừa nghe mùi cá khô là chạy tới ngay.",
            "Nimble classic brown mackerel tabby who dashes over for dried fish.",
        ),
        "labels": {
            "drag_toy": ("Vồ cá khô", "Grab dried fish"),
            "voice": ("Meo vang", "Bold meow"),
            "loading": ("Canh cá khô", "Guarding fish"),
            "purr_turn": ("Gừ khoái chí", "Happy tabby purr"),
        },
        "speechLines": {
            "vi": ["MEO MƯỚP!", "THƠM CÁ KHÔ!", "GỪ RÒN!"],
            "en": ["MROW!", "SMELLS FISHY!", "COZY PURR!"],
        },
        "stateSpeechLines": {
            "voice": {"vi": ["MEO MƯỚP!", "MÉO!"], "en": ["MROW!", "MEOW!"]},
            "drag_toy": {"vi": ["CÁ KHÔ NÈ!", "GIỮ CHẶT!"], "en": ["DRIED FISH!", "MINE!"]},
            "purr_turn": {"vi": ["ĐÃ QUÁ~"], "en": ["COZY SPIN~"]},
            "sleep": {"vi": ["Zzz"], "en": ["Zzz"]},
        },
        "soundOverrides": {},
    },
    "paw-siamese": {
        "coat": 6,
        "name": ("Mèo Xiêm", "Siamese"),
        "ink": "#4B3430",
        "accent": "#4E8FC4",
        "prop": "feather",
        "about": (
            "Mèo Xiêm mặt nâu mắt xanh biếc, hay trò chuyện và mê nhảy vồ lông vũ.",
            "Chatty blue-eyed Siamese with a dark mask who leaps for feathers.",
        ),
        "labels": {
            "drag_toy": ("Nhảy bắt lông vũ", "Leap for feather"),
            "voice": ("Trò chuyện", "Chatty meow"),
            "loading": ("Chờ chủ", "Waiting politely"),
            "purr_turn": ("Xoay kiêu kỳ", "Regal purr spin"),
        },
        "speechLines": {
            "vi": ["MEO MEO!", "CHƠI ĐI NÀO!", "GỪ NHẸ~"],
            "en": ["MROW-MEOW!", "PLAY WITH ME!", "ROYAL PURR~"],
        },
        "stateSpeechLines": {
            "voice": {"vi": ["MEO MEO!", "NÓI CHUYỆN NÀO!"], "en": ["MROW!", "CHAT TIME!"]},
            "drag_toy": {"vi": ["LÔNG VŨ BAY!", "NHẢY CAO!"], "en": ["FEATHER!", "SO HIGH!"]},
            "purr_turn": {"vi": ["QUÝ PHÁI~"], "en": ["REGAL PURR~"]},
            "sleep": {"vi": ["Zzz..."], "en": ["Zzz..."]},
        },
        "soundOverrides": {},
    },
}

# Cue -> MIT PawCursor WAV stem (uses all 11 MIT recordings cleanly; step.wav stays ours).
SOUNDS: dict[str, str] = {
    "voice": "meow",
    "left_paw": "pat",
    "right_paw": "tap",
    "both_paws": "both",
    "purr_turn": "purr",
    "spin_fall": "fall",
    "roll": "roll",
    "sleep": "sleep",
    "wake_up": "chirp",
    "drag_toy": "rub",
    "loading": "drop",
}


def compile_baker(src: Path, work: Path) -> Path:
    exe = work / "bake.exe"
    subprocess.run(
        [
            str(CSC),
            "/nologo",
            "/unsafe",
            "/codepage:65001",
            "/optimize+",
            "/platform:x64",
            "/target:exe",
            "/r:System.Windows.Forms.dll",
            f"/out:{exe}",
            str(HERE / "Bake.cs"),
            *(str(src / "src" / f"{n}.cs") for n in SOURCES),
        ],
        check=True,
    )
    return exe


_SS_SIDE = FRAME * SS
_YY, _XX = np.mgrid[0:_SS_SIDE, 0:_SS_SIDE].astype(np.float32)


def _alpha_over(bottom: np.ndarray, top: np.ndarray) -> np.ndarray:
    a_t = np.clip(top[..., 3:4] / 255.0, 0.0, 1.0)
    a_b = np.clip(bottom[..., 3:4] / 255.0, 0.0, 1.0)
    a_out = a_t + a_b * (1.0 - a_t)
    rgb_out = (top[..., :3] * a_t + bottom[..., :3] * a_b * (1.0 - a_t)) / np.maximum(a_out, 1e-5)
    res = np.zeros_like(bottom, dtype=np.float32)
    res[..., :3] = np.clip(rgb_out, 0.0, 255.0)
    res[..., 3:4] = np.clip(a_out * 255.0, 0.0, 255.0)
    return res


def _downsample_premul_roi(pre_rgba: np.ndarray, size: int) -> np.ndarray:
    """Downsample premultiplied float32 RGBA (RGB already multiplied by A in [0..1], A in [0..255]) with alpha<16 cut."""
    small = cv2.resize(pre_rgba, (size, size), interpolation=cv2.INTER_AREA)
    a_s = np.clip(small[..., 3:4] / 255.0, 0.0, 1.0)
    rgb = np.where(a_s > 1e-4, np.clip(small[..., :3] / np.maximum(a_s, 1e-4), 0.0, 255.0), 0.0)
    out = np.zeros((size, size, 4), dtype=np.uint8)
    out[..., :3] = np.rint(rgb).astype(np.uint8)
    out[..., 3] = np.rint(np.clip(small[..., 3], 0.0, 255.0)).astype(np.uint8)
    out[out[..., 3] < ALPHA_CUTOFF_DEFAULT] = 0
    return out


def _downsample_premul(rgba_hi: np.ndarray, size: int) -> np.ndarray:
    """Premultiplied INTER_AREA downsample with strict alpha < 16 cleanup."""
    f = rgba_hi.astype(np.float32)
    a = np.clip(f[..., 3:4] / 255.0, 0.0, 1.0)
    return _downsample_premul_roi(np.dstack([f[..., :3] * a, f[..., 3]]), size)


def postprocess_frame(
    raw_ss: np.ndarray,
    inner_rgb: tuple[int, int, int],
    *,
    add_shadow: bool = True,
    clip_name: str = "",
) -> np.ndarray:
    """Apply 2x-supersampled unified dual sticker outline (inner dark contour + pure #FFFFFF outer)
    + soft ground contact shadow, then downsample to FRAME x FRAME with 0 alpha<16 noise."""
    h, w = raw_ss.shape[:2]
    fg_mask = (raw_ss[..., 3] >= 96).astype(np.uint8)
    ys, xs = np.where(fg_mask > 0)
    if ys.size == 0:
        return np.zeros((FRAME, FRAME, 4), dtype=np.uint8)

    inner_r = INNER_PX * SS
    total_r = (INNER_PX + OUTER_PX) * SS
    y_top, y_bot = int(ys.min()), int(ys.max())
    x_left, x_right = int(xs.min()), int(xs.max())

    # Compute shadow geometry (if enabled) and tight ROI enclosing shadow + outline
    if add_shadow:
        foot_band_y0 = max(y_top, y_bot - max(12 * SS, int((y_bot - y_top) * 0.24)))
        foot_xs = xs[ys >= foot_band_y0]
        if foot_xs.size < 8:
            foot_xs = xs
        cx = float(np.mean(foot_xs))
        span_x = float(np.percentile(foot_xs, 95) - np.percentile(foot_xs, 5))
        rx = max(18.0 * SS, min(w * 0.36, span_x * 0.56 + total_r + 4.0 * SS))
        ry = max(6.0 * SS, min(13.0 * SS, rx * 0.24))
        base_ss = float(BASELINE * SS)
        if clip_name == "act_startle":
            cy = base_ss - 4.0 * SS
        elif clip_name == "both_paws" and float(y_bot) < base_ss - 4.0 * SS:
            # Keep ground contact shadow pinned to floor while airborne during MMB leap-pounce
            air_lift = max(0.0, (base_ss - float(y_bot)) / SS)
            rx *= max(0.76, 1.0 - 0.014 * air_lift)
            ry *= max(0.76, 1.0 - 0.014 * air_lift)
            cy = base_ss - 2.0 * SS
        else:
            cy = min(float(y_bot) + inner_r - 3.5 * SS, base_ss + 6.0 * SS)
        cy = min(cy, float(h) - ry - 3.0 * SS)

        pad_r = int(math.ceil(total_r)) + 3
        rx0 = max(0, min(x_left - pad_r, int(math.floor(cx - rx)) - 2))
        rx1 = min(w, max(x_right + pad_r + 1, int(math.ceil(cx + rx)) + 2))
        ry0 = max(0, min(y_top - pad_r, int(math.floor(cy - ry)) - 2))
        ry1 = min(h, max(y_bot + pad_r + 1, int(math.ceil(cy + ry)) + 2))
    else:
        pad_r = int(math.ceil(total_r)) + 3
        rx0 = max(0, x_left - pad_r)
        rx1 = min(w, x_right + pad_r + 1)
        ry0 = max(0, y_top - pad_r)
        ry1 = min(h, y_bot + pad_r + 1)

    roi_fg = fg_mask[ry0:ry1, rx0:rx1]
    dist_out = cv2.distanceTransform(1 - roi_fg, cv2.DIST_L2, cv2.DIST_MASK_PRECISE)
    rh, rw = roi_fg.shape

    # Accumulate in premultiplied float32 (pre_rgb in [0..255], a in [0..1]) for zero-overhead compositing
    pre_rgb = np.zeros((rh, rw, 3), dtype=np.float32)
    a_acc = np.zeros((rh, rw), dtype=np.float32)

    # 1. Soft oval ground contact shadow
    if add_shadow:
        ell = np.sqrt(((_XX[ry0:ry1, rx0:rx1] - cx) / rx) ** 2 + ((_YY[ry0:ry1, rx0:rx1] - cy) / ry) ** 2)
        sa = np.where(ell < 1.0, 0.5 * (1.0 + np.cos(math.pi * np.clip(ell, 0.0, 1.0))) * (SHADOW_RGBA[3] / 255.0), 0.0)
        pre_rgb[..., 0] = SHADOW_RGBA[0] * sa
        pre_rgb[..., 1] = SHADOW_RGBA[1] * sa
        pre_rgb[..., 2] = SHADOW_RGBA[2] * sa
        a_acc = sa

    # 2. Pure #FFFFFF outer die-cut sticker border
    oa = np.clip((total_r + 0.75 - dist_out) / 1.5, 0.0, 1.0)
    inv_oa = 1.0 - oa
    pre_rgb = pre_rgb * inv_oa[..., None] + (255.0 * oa)[..., None]
    a_acc = oa + a_acc * inv_oa

    # 3. Coat-harmonized dark inner contour
    ia = np.clip((inner_r + 0.75 - dist_out) / 1.5, 0.0, 1.0)
    inv_ia = 1.0 - ia
    pre_rgb *= inv_ia[..., None]
    pre_rgb[..., 0] += inner_rgb[0] * ia
    pre_rgb[..., 1] += inner_rgb[1] * ia
    pre_rgb[..., 2] += inner_rgb[2] * ia
    a_acc = ia + a_acc * inv_ia

    # 4. Crisp borderless PawCursor subject on top
    sub = raw_ss[ry0:ry1, rx0:rx1].astype(np.float32)
    fa = np.clip(sub[..., 3] / 255.0, 0.0, 1.0)
    inv_fa = 1.0 - fa
    pre_rgb = pre_rgb * inv_fa[..., None] + sub[..., :3] * fa[..., None]
    a_acc = fa + a_acc * inv_fa

    # Write ROI into full premultiplied canvas and downsample 384x384 -> 192x192
    full_pre = np.zeros((h, w, 4), dtype=np.float32)
    full_pre[ry0:ry1, rx0:rx1, :3] = pre_rgb
    full_pre[ry0:ry1, rx0:rx1, 3] = np.clip(a_acc * 255.0, 0.0, 255.0)
    return _downsample_premul_roi(full_pre, FRAME)


def read_frames(folder: Path, inner_hex: str) -> dict:
    inner_rgb = hex_to_rgb(inner_hex)
    cell = FRAME * SS
    frames: dict = {}
    for f in sorted(folder.glob("*.png")):
        clip, view = f.stem.split(".")
        strip = np.array(Image.open(f).convert("RGBA"))
        add_shadow = clip not in NO_SHADOW_CLIPS
        seq = [
            postprocess_frame(strip[:, x:x + cell], inner_rgb, add_shadow=add_shadow, clip_name=clip)
            for x in range(0, strip.shape[1], cell)
        ]
        a = np.stack([s[..., 3] for s in seq])
        if a[:, 0].any() or a[:, -1].any() or a[:, :, 0].any() or a[:, :, -1].any():
            raise RuntimeError(f"{folder.name}: {f.name} clips its 192x192 cell after dual outline")
        frames.setdefault(clip, {})[view] = seq
    return frames


def bake_props(exe: Path, work: Path) -> dict[str, tuple[np.ndarray, np.ndarray]]:
    """Render all 4 MIT PawCursor toy icons via CursorToys.DrawToyIcon and add crisp #FFFFFF sticker borders."""
    pdir = work / "props_raw"
    subprocess.run([str(exe), "--props", str(pdir), "512"], check=True)
    baked: dict[str, tuple[np.ndarray, np.ndarray]] = {}
    for key in PROPS_META:
        raw = np.array(Image.open(pdir / f"{key}.png").convert("RGBA"))
        fg = (raw[..., 3] >= 96).astype(np.uint8)
        dist = cv2.distanceTransform(1 - fg, cv2.DIST_L2, cv2.DIST_MASK_PRECISE)
        # CursorToys already paints a crisp dark ink outline; add pure #FFFFFF die-cut outer border for dark BGs.
        outer_r = 15.0  # ~3.75px at 128x128
        outer_cov = np.clip((outer_r + 1.0 - dist) / 2.0, 0.0, 1.0)
        canvas = np.zeros((512, 512, 4), dtype=np.float32)
        canvas[..., :3] = 255.0
        canvas[..., 3] = outer_cov * 255.0
        canvas = _alpha_over(canvas, raw.astype(np.float32))
        sprite = _downsample_premul(canvas, 128)
        icon = _downsample_premul(canvas, 48)
        for tag, arr in (("sprite", sprite), ("icon", icon)):
            a = arr[..., 3]
            if a[0].any() or a[-1].any() or a[:, 0].any() or a[:, -1].any():
                raise RuntimeError(f"Prop {key} ({tag}) clips its edge")
        baked[key] = (sprite, icon)
    return baked


def skeleton() -> list[dict]:
    """Canonical 20-bone debug skeleton anchored at (FRAME/2, BASELINE) with anatomically aligned leaf angles."""
    pts: dict[str, tuple[str | None, tuple[float, float]]] = {
        "root": (None, (FRAME / 2.0, float(BASELINE))),
        "pelvis": ("root", (96.0, 130.0)),
        "spine": ("pelvis", (96.0, 122.0)),
        "chest": ("spine", (96.0, 114.0)),
        "neck": ("chest", (96.0, 102.0)),
        "head": ("neck", (96.0, 88.0)),
        "ear_l_base": ("head", (82.0, 72.0)),
        "ear_l_tip": ("ear_l_base", (77.0, 54.0)),
        "ear_r_base": ("head", (110.0, 72.0)),
        "ear_r_tip": ("ear_r_base", (115.0, 54.0)),
        "arm_l_shoulder": ("chest", (86.0, 120.0)),
        "arm_l_paw": ("arm_l_shoulder", (84.0, float(BASELINE))),
        "arm_r_shoulder": ("chest", (106.0, 120.0)),
        "arm_r_paw": ("arm_r_shoulder", (108.0, float(BASELINE))),
        "leg_l_hip": ("pelvis", (85.0, 135.0)),
        "leg_l_foot": ("leg_l_hip", (84.0, float(BASELINE - 4))),
        "leg_r_hip": ("pelvis", (107.0, 135.0)),
        "leg_r_foot": ("leg_r_hip", (108.0, float(BASELINE - 4))),
        "tail_base": ("pelvis", (96.0, 124.0)),
        "tail_tip": ("tail_base", (96.0, 62.0)),
    }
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
    colors = {"ear": "#5EEAD4", "arm": "#F472B6", "leg": "#38BDF8", "tail": "#A78BFA"}
    order = [
        "root", "pelvis", "spine", "chest", "neck", "head",
        "ear_l_base", "ear_l_tip", "ear_r_base", "ear_r_tip",
        "arm_l_shoulder", "arm_l_paw", "arm_r_shoulder", "arm_r_paw",
        "leg_l_hip", "leg_l_foot", "leg_r_hip", "leg_r_foot",
        "tail_base", "tail_tip",
    ]
    out: list[dict] = []
    for bid in order:
        par, xy = pts[bid]
        px, py = pts[par][1] if par else (0.0, 0.0)
        dx, dy = xy[0] - px, xy[1] - py
        if par is None:
            vx, vy = 0.0, 0.0
        elif bid in primary_child:
            cx, cy = pts[primary_child[bid]][1]
            vx, vy = cx - xy[0], cy - xy[1]
        else:
            # Leaf bone extends naturally along its parent -> leaf limb vector
            norm = math.hypot(dx, dy) or 1.0
            vx, vy = (dx / norm) * 8.0, (dy / norm) * 8.0
        color = next((c for k, c in colors.items() if bid.startswith(k)), "#FBBF24")
        out.append({
            "id": bid,
            "parent": par,
            "x": round(dx, 2),
            "y": round(dy, 2),
            "length": round(math.hypot(vx, vy), 2),
            "rotationDeg": round(math.degrees(math.atan2(vy, vx)), 1) if par else 0,
            "scaleX": 1,
            "scaleY": 1,
            "colorHex": color,
        })
    return out


def build(
    sid: str,
    exe: Path,
    src: Path,
    work: Path,
    props_bank: dict[str, tuple[np.ndarray, np.ndarray]],
    step_wav_bytes: bytes,
) -> None:
    t0 = time.time()
    cfg = CATS[sid]
    coat = cfg["coat"]
    ink = cfg["ink"]
    prop_key = cfg["prop"]
    prop_meta = PROPS_META[prop_key]
    prop_sprite, prop_icon = props_bank[prop_key]

    subprocess.run(
        [str(exe), str(work / sid), str(FRAME * SS), str(DRAW_Y * SS), f"{UNIT * SS:.4f}", str(coat)],
        check=True,
    )
    frames = read_frames(work / sid, ink)
    skin = REPO_ROOT / "skins" / sid

    # Clean stale prop PNGs before writing the coat's assigned MIT prop
    props_dir = skin / "props"
    if props_dir.is_dir():
        for old_png in props_dir.glob("*.png"):
            old_png.unlink()

    (skin / "sounds").mkdir(parents=True, exist_ok=True)
    sound_map = {**SOUNDS, **cfg["soundOverrides"]}
    for cue, wav in sound_map.items():
        shutil.copyfile(src / "sounds" / f"{wav}.wav", skin / "sounds" / f"{cue}.wav")
    (skin / "sounds" / "step.wav").write_bytes(step_wav_bytes)
    shutil.copyfile(src / "LICENSE", skin / "LICENSE.txt")

    pfile = prop_meta["file"]
    out = write_pack(
        skin,
        frames,
        frame=FRAME,
        baseline=BASELINE,
        fps=FPS,
        bones=skeleton(),
        once=("lie_down",),
        labels=cfg["labels"],
        props={f"{pfile}.png": prop_sprite, f"{pfile}_icon.png": prop_icon},
        info=dict(
            id=sid,
            author="miniongk (PawCursor)",
            license="MIT",
            tags=["cat", "pawcursor"],
            name=dict(zip(("vi", "en"), cfg["name"])),
            description=dict(zip(("vi", "en"), cfg["about"])),
            accentColorHex=cfg["accent"],
            outlineTheme={
                "innerHex": ink,
                "outerHex": "#FFFFFF",
                "innerWidthPx": INNER_PX,
                "outerWidthPx": OUTER_PX,
                "shadowRgba": "rgba(45, 32, 31, 0.15)",
            },
            prop={
                "id": prop_meta["id"],
                "label": prop_meta["label"],
                "icon": f"props/{pfile}_icon.png",
                "sprite": f"props/{pfile}.png",
                "displaySizePx": prop_meta["displaySizePx"],
                "anchor": {"x": 0.5, "y": 0.5},
            },
            speechLines=cfg["speechLines"],
            stateSpeechLines=cfg["stateSpeechLines"],
        ),
    )

    # Hard quality gates: baseline alignment (<= 2px), paw choreography, and 4-BG contrast (>= 55, >= 230 on white/black)
    paw_qc = inspect_paw_and_baseline(skin_dir=skin, max_baseline_drift_px=2)
    if not paw_qc["passed"]:
        raise RuntimeError(f"{sid}: inspect_paw_and_baseline failed: {paw_qc}")
    contrast = _measure_perimeter_contrast(frames["idle"]["S"][0])
    low_bgs = {k: v for k, v in contrast.items() if v < 55.0}
    if low_bgs:
        raise RuntimeError(f"{sid}: 4-BG contrast below 55: {contrast}")
    if contrast.get("#FFFFFF", 0.0) < 230.0 or contrast.get("#000000", 0.0) < 230.0:
        raise RuntimeError(f"{sid}: white/black contrast below 230: {contrast}")

    print(
        out,
        f"drift={paw_qc.get('baseline_drift_px', 0):+d}px(foot={paw_qc.get('idle_foot_y')}/{BASELINE})",
        f"L={paw_qc.get('left_paw_dx')} R={paw_qc.get('right_paw_dx')} B_dx={paw_qc.get('both_paws_dx')} LR={paw_qc.get('left_vs_right_diff')} B={paw_qc.get('both_paws_distinct_diff')}",
        f"4bg={contrast}",
        f"{time.time() - t0:.1f}s",
        flush=True,
    )


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("skins", nargs="*", choices=[*CATS, []])
    ap.add_argument("--src", type=Path, default=REPO_ROOT / "references" / "origin_repo" / "PawCursor")
    a = ap.parse_args()
    if "MIT License" not in (a.src / "LICENSE").read_text(encoding="utf-8"):
        raise SystemExit(f"{a.src} does not carry the MIT licence")
    step_src = REPO_ROOT / "skins" / "muc" / "sounds" / "step.wav"
    if not step_src.is_file():
        step_src = REPO_ROOT / "skins" / "paw-black" / "sounds" / "step.wav"
    step_wav_bytes = step_src.read_bytes()

    with tempfile.TemporaryDirectory() as tmp:
        work = Path(tmp)
        exe = compile_baker(a.src, work)
        props_bank = bake_props(exe, work)
        targets = a.skins or list(CATS)
        with ThreadPoolExecutor(min(3, len(targets))) as ex:
            list(ex.map(lambda s: build(s, exe, a.src, work, props_bank, step_wav_bytes), targets))


if __name__ == "__main__":
    main()
