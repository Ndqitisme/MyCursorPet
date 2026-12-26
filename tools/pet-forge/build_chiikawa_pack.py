"""Build complete, PawCursor-standard Chiikawa skin packs from Nano Banana raw plates.

    python tools/pet-forge/build_chiikawa_pack.py chiikawa [hachiware usagi ...]

Follows the exact PawCursor reference structure (`references/origin_repo/PawCursor` + `tools/pawcursor-import/build_pawcursor.py`):
- 192x192 frame canvas, baselineY = 163 (hotspotAnchor.y = 0.8490), 2x supersampled dual sticker outline
  (INNER_PX = 1.8 coat-harmonized dark contour + OUTER_PX = 2.8 pure #FFFFFF die-cut border + soft shadow rgba(45,32,31,0.15))
- Exact PawCursor frame counts & FPS across all 17 core animations + all 7 autonomous acts:
  idle(12f x5 @8), walk(16f x5 @22), run(12f x5 @26), drag_toy(10f x5 @18), sit(12f @8),
  loading(12f @9), lie_down(16f @10), sleep(12f @6), wake_up(14f @26), stretch(18f @22),
  left_paw(12f @30), right_paw(12f @30), both_paws(16f @28), roll(24f @28, no shadow),
  voice(16f @23), purr_turn(32f @26), spin_fall(32f @24),
  plus acts: pet(22f), wash(28f), knead(28f), ear_scratch(30f), peek_bug(28f), pounce(14f x5, no shadow), startle(12f).
- Full 20-bone canonical skeleton (`rig/rig.json`) + 9 real Nano Banana modular parts (`rig/parts/*.png`) + 4 springs + 8 expressions
  + visual `preview/rig_bones.png` skeleton overlay!
- Enforces every hard QC gate: `inspect_paw_and_baseline(drift<=2px)`, `audit_skin_assets`, 4-BG contrast >= 230 on white/black,
  0 alpha<16 noise, 0 edge clipping, 0 chroma spill, and `node packages/core-spec/validate.mjs --skin`.
"""

from __future__ import annotations

import argparse
import json
import math
import subprocess
import sys
import time
from pathlib import Path
from typing import Any

import cv2
import numpy as np
from PIL import Image, ImageDraw

_THIS_DIR = Path(__file__).resolve().parent
if str(_THIS_DIR) not in sys.path:
    sys.path.insert(0, str(_THIS_DIR))

from character_pack import ACTS as PAW_ACTS, LABELS as DEFAULT_LABELS, REPO_ROOT, write_avatar, write_json
from postprocess import (
    ALPHA_CUTOFF_DEFAULT,
    _alpha_over,
    _tight_crop_rgba,
    clean_alpha_threshold,
    hex_to_rgb,
    load_rgba,
    remove_background,
    render_four_bg_proof,
    resize_rgba_premultiplied,
    save_rgba,
)
from qc_check import _measure_perimeter_contrast, audit_skin_assets, inspect_paw_and_baseline, inspect_sprite
from skin_builder import (
    CANONICAL_STATES,
    CANONICAL_VIEWS_5,
    DEFAULT_COMPANION_OFFSET_PX,
    MIRROR_MAP,
    create_petpack_zip,
    extract_n_parts,
    pack_act_atlas,
    pack_core_spec_atlas,
    render_all17_contact_sheet,
    slice_grid_sheet,
)
from sound_synth import generate_skin_sounds

# ---------------------------------------------------------------------------
# Exact PawCursor Geometry, Outline & Motion Timing Constants
# ---------------------------------------------------------------------------

FRAME = 192
SS = 2                    # 2x supersampling (384x384 -> crisp EDT dual outline -> INTER_AREA 192x192)
SS_SIDE = FRAME * SS      # 384
BASELINE = 163            # hotspotAnchor.y = 163/192 = 0.8490 (identical to PawCursor!)
INNER_PX = 1.8            # PawCursor coat-harmonized dark inner contour
OUTER_PX = 2.8            # PawCursor pure #FFFFFF die-cut outer border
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

_YY, _XX = np.mgrid[0:SS_SIDE, 0:SS_SIDE].astype(np.float32)

# ---------------------------------------------------------------------------
# 8 Chiikawa Characters Catalogue
# ---------------------------------------------------------------------------

CHARACTERS: dict[str, dict[str, Any]] = {
    "chiikawa": {
        "name": ("Chiikawa", "Chiikawa"),
        "ink": "#3A2E2B",
        "accent": "#F472B6",
        "soundPreset": "custom",
        "tags": ["chiikawa", "kawaii", "chibi", "sticker"],
        "about": (
            "Bé Chiikawa trắng tròn hiền lành, má hồng ngại ngùng, hay mang theo gậy Sasumata hồng đáng yêu.",
            "Sweet plump white Chiikawa with rosy cheeks who carries a cute pastel-pink Sasumata.",
        ),
        "prop": {
            "id": "sasumata-pink",
            "file": "sasumata_pink",
            "label": {"vi": "Gậy Sasumata hồng", "en": "Pink Sasumata"},
            "displaySizePx": 30,
        },
        "labels": {
            "drag_toy": ("Cầm Sasumata hồng", "Carry pink Sasumata"),
            "voice": ("Kêu Ưa~", "Sweet squeak"),
            "loading": ("Cố gắng lên...", "Trying hard..."),
            "purr_turn": ("Xoay mừng rỡ", "Happy spin"),
        },
        "speechLines": {
            "vi": ["ƯA~!", "EHE~ ♡", "CỐ LÊN!", "WA~"],
            "en": ["WAH~!", "EHE~ ♡", "DO MY BEST!", "YAY~"],
        },
        "stateSpeechLines": {
            "voice": {"vi": ["ƯA~!", "WA~ ♡"], "en": ["WAH~!", "EHE~ ♡"]},
            "drag_toy": {"vi": ["SASUMATA!", "CỐ LÊN!"], "en": ["SASUMATA!", "GO GO!"]},
            "purr_turn": {"vi": ["VUI QUÁ~ ♡"], "en": ["SO HAPPY~ ♡"]},
            "sleep": {"vi": ["Zzz..."], "en": ["Zzz..."]},
        },
        "ear_y": 35.0,
        "ear_dx": 24.0,
    },
    "hachiware": {
        "name": ("Hachiware", "Hachiware"),
        "ink": "#364152",
        "accent": "#60A5FA",
        "soundPreset": "cat",
        "tags": ["chiikawa", "hachiware", "cat", "sticker"],
        "about": (
            "Mèo Hachiware mái xanh năng động lạc quan, lúc nào cũng nhiệt tình cổ vũ và cầm gậy Sasumata xanh.",
            "Cheerful blue-banged cat Hachiware who stays optimistic and carries a pastel-blue Sasumata.",
        ),
        "prop": {
            "id": "sasumata-blue",
            "file": "sasumata_blue",
            "label": {"vi": "Gậy Sasumata xanh", "en": "Blue Sasumata"},
            "displaySizePx": 30,
        },
        "labels": {
            "drag_toy": ("Cầm Sasumata xanh", "Carry blue Sasumata"),
            "voice": ("Gọi vui vẻ", "Cheerful call"),
            "loading": ("Nghĩ cách nè...", "Thinking..."),
            "purr_turn": ("Xoay rộn ràng", "Joyful spin"),
        },
        "speechLines": {
            "vi": ["Ồ~ ĐƯỢC NÈ!", "NHA~!", "CÙNG ĐI THÔI!"],
            "en": ["OH~ NICE!", "NYA~!", "LET'S GO!"],
        },
        "stateSpeechLines": {
            "voice": {"vi": ["Ồ~!", "NHA NHA~"], "en": ["OH~!", "NYA NYA~"]},
            "drag_toy": {"vi": ["SASUMATA XANH!", "CHIẾN THÔI!"], "en": ["BLUE SASUMATA!", "READY!"]},
            "purr_turn": {"vi": ["TUYỆT QUÁ~"], "en": ["AWESOME~"]},
            "sleep": {"vi": ["Zzz..."], "en": ["Zzz..."]},
        },
        "ear_y": 34.0,
        "ear_dx": 24.0,
    },
    "usagi": {
        "name": ("Usagi", "Usagi"),
        "ink": "#4A3A28",
        "accent": "#FBBF24",
        "soundPreset": "bunny",
        "tags": ["chiikawa", "usagi", "bunny", "sticker"],
        "about": (
            "Thỏ vàng Usagi tăng động siêu lém lỉnh, tai dài dựng đứng và mê xoay gậy chiến đấu vàng.",
            "Hyperactive mischievous cream bunny Usagi with tall ears and a signature golden fighting staff.",
        ),
        "prop": {
            "id": "usagi-staff",
            "file": "usagi_staff",
            "label": {"vi": "Gậy vàng Usagi", "en": "Usagi's staff"},
            "displaySizePx": 32,
        },
        "labels": {
            "drag_toy": ("Quay gậy vàng", "Twirl golden staff"),
            "voice": ("Hét YAHA!!", "Shout YAHA!!"),
            "loading": ("Sắp quậy...", "Plotting..."),
            "purr_turn": ("Xoay tăng động", "Turbo spin"),
        },
        "speechLines": {
            "vi": ["YAHA!!", "URA!!", "PURAHA~!", "HIHI!"],
            "en": ["YAHA!!", "URA!!", "PURAHA~!", "WHEE!"],
        },
        "stateSpeechLines": {
            "voice": {"vi": ["YAHA!!", "URA!!"], "en": ["YAHA!!", "URA!!"]},
            "drag_toy": {"vi": ["PURAHA!!", "XOAY GẬY!"], "en": ["PURAHA!!", "STAFF SPIN!"]},
            "purr_turn": {"vi": ["YAHA~!!"], "en": ["YAHA~!!"]},
            "sleep": {"vi": ["Zzz... ura..."], "en": ["Zzz... ura..."]},
        },
        "ear_y": 33.0,
        "ear_dx": 10.0,
        "ear_len": 22.0,
        "ear_splay": 0.5,
    },
    "momonga": {
        "name": ("Momonga", "Momonga"),
        "ink": "#3B4252",
        "accent": "#38BDF8",
        "soundPreset": "custom",
        "tags": ["chiikawa", "momonga", "squirrel", "sticker"],
        "about": (
            "Sóc bay Momonga lông trắng xù cùng chiếc đuôi xanh bông lớn, hay làm nũng đòi khen và thích quả đào hồng.",
            "Fluffy white flying squirrel Momonga with a huge blue tail who demands praise and loves pink peaches.",
        ),
        "prop": {
            "id": "pink-peach",
            "file": "pink_peach",
            "label": {"vi": "Quả đào hồng", "en": "Sweet peach"},
            "displaySizePx": 28,
        },
        "labels": {
            "drag_toy": ("Ôm quả đào", "Hug sweet peach"),
            "voice": ("Khen ta đi!", "Praise me!"),
            "loading": ("Làm nũng...", "Pouting..."),
            "purr_turn": ("Khoe đuôi bông", "Fluffy tail spin"),
        },
        "speechLines": {
            "vi": ["KHEN TA ĐI!", "NHÌN NÈ~", "NGON QUÁ!"],
            "en": ["PRAISE ME!", "LOOK AT ME~", "YUMMY!"],
        },
        "stateSpeechLines": {
            "voice": {"vi": ["KHEN TA ĐI!", "DỄ THƯƠNG CHƯA!"], "en": ["PRAISE ME!", "SO CUTE RIGHT?!"]},
            "drag_toy": {"vi": ["ĐÀO NGON!", "CỦA TA!"], "en": ["MY PEACH!", "MINE!"]},
            "purr_turn": {"vi": ["XÙ BÔNG CHƯA~"], "en": ["SO FLUFFY~"]},
            "sleep": {"vi": ["Zzz..."], "en": ["Zzz..."]},
        },
        "ear_y": 45.0,
        "ear_dx": 28.0,
        "ear_len": 16.0,
        "ear_splay": 2.0,
        "body_dx": -10.0,
        "tail_base_xy": (112.0, 134.0),
        "tail_tip_xy": (144.0, 92.0),
    },
    "rakko": {
        "name": ("Rakko", "Rakko"),
        "ink": "#3E3228",
        "accent": "#D97706",
        "soundPreset": "custom",
        "tags": ["chiikawa", "rakko", "otter", "sticker"],
        "about": (
            "Rái cá chiến binh Rakko oai phong với vết sẹo chữ X, áo choàng trắng và niềm đam mê ly kem dâu ngọt.",
            "Heroic sea otter warrior Rakko with a forehead scar, white cape, and secret love for strawberry parfaits.",
        ),
        "prop": {
            "id": "rakko-sword",
            "file": "rakko_sword",
            "label": {"vi": "Kiếm chiến binh", "en": "Warrior sword"},
            "displaySizePx": 32,
        },
        "labels": {
            "drag_toy": ("Vung kiếm nhỏ", "Carry sword"),
            "voice": ("Hiệu lệnh!", "Heroic call!"),
            "loading": ("Cảnh giác...", "On guard..."),
            "purr_turn": ("Xoay áo choàng", "Cape swirl"),
        },
        "speechLines": {
            "vi": ["ĐI THÔI!", "CỨ ĐỂ TA!", "NGỌT QUÁ~"],
            "en": ["ONWARD!", "LEAVE IT TO ME!", "SWEET~"],
        },
        "stateSpeechLines": {
            "voice": {"vi": ["ĐI THÔI!", "HÃY XEM ĐÂY!"], "en": ["ONWARD!", "WATCH THIS!"]},
            "drag_toy": {"vi": ["RÚT KIẾM!", "TIẾN LÊN!"], "en": ["SWORD READY!", "CHARGE!"]},
            "purr_turn": {"vi": ["OAI PHONG~"], "en": ["HEROIC~"]},
            "sleep": {"vi": ["Zzz..."], "en": ["Zzz..."]},
        },
        "ear_y": 64.0,
        "ear_dx": 40.0,
        "ear_len": 4.0,
        "ear_splay": 7.0,
    },
    "kurimanju": {
        "name": ("Kurimanju", "Kurimanju"),
        "ink": "#4A3426",
        "accent": "#92400E",
        "soundPreset": "custom",
        "tags": ["chiikawa", "kurimanju", "badger", "sticker"],
        "about": (
            "Tiền bối Kurimanju chỏm đầu hạt dẻ điềm đạm, thích thưởng thức đồ uống mát lạnh rồi thở phào khoan khoái.",
            "Chill chestnut-capped senior Kurimanju who enjoys crisp refreshments and satisfied sighs.",
        ),
        "prop": {
            "id": "soda-can",
            "file": "soda_can",
            "label": {"vi": "Lon nước mát", "en": "Chilled drink"},
            "displaySizePx": 26,
        },
        "labels": {
            "drag_toy": ("Cầm lon nước", "Carry cold drink"),
            "voice": ("Thở phào Haaa~", "Satisfied Haaa~"),
            "loading": ("Nhâm nhi...", "Sipping..."),
            "purr_turn": ("Xoay khoan khoái", "Chill spin"),
        },
        "speechLines": {
            "vi": ["HAAA~!", "ĐÃ QUÁ~", "MỘT NGỤM NÀO!"],
            "en": ["HAAA~!", "REFRESHING~", "CHEERS!"],
        },
        "stateSpeechLines": {
            "voice": {"vi": ["HAAA~!", "TUYỆT!"], "en": ["HAAA~!", "AAAH~"]},
            "drag_toy": {"vi": ["MÁT LẠNH!", "NÂNG LY!"], "en": ["ICE COLD!", "CHEERS!"]},
            "purr_turn": {"vi": ["KHOAN KHOÁI~"], "en": ["SO CHILL~"]},
            "sleep": {"vi": ["Zzz..."], "en": ["Zzz..."]},
        },
        "ear_y": 56.0,
        "ear_dx": 38.0,
        "ear_len": 2.0,
        "ear_splay": 7.0,
    },
    "shisa": {
        "name": ("Shisa", "Shisa"),
        "ink": "#4A3124",
        "accent": "#EA580C",
        "soundPreset": "dog",
        "tags": ["chiikawa", "shisa", "lion", "sticker"],
        "about": (
            "Bé sư tử Okinawa Shisa bờm xoăn nâu cam chăm chỉ lễ phép, mê nấu tô mì ramen nóng hổi.",
            "Hardworking polite Okinawan lion-dog Shisa with fluffy auburn mane who loves serving hot ramen.",
        ),
        "prop": {
            "id": "ramen-bowl",
            "file": "ramen_bowl",
            "label": {"vi": "Tô mì ramen", "en": "Hot ramen bowl"},
            "displaySizePx": 28,
        },
        "labels": {
            "drag_toy": ("Bưng tô ramen", "Serve ramen bowl"),
            "voice": ("Chào lễ phép!", "Polite cheer!"),
            "loading": ("Đang chuẩn bị...", "Prepping..."),
            "purr_turn": ("Xoay nhiệt tình", "Eager spin"),
        },
        "speechLines": {
            "vi": ["SƯ PHỤ ƠI!", "RAMEN ĐÂY!", "XIN CẢM ƠN!"],
            "en": ["MASTER!", "RAMEN READY!", "THANK YOU!"],
        },
        "stateSpeechLines": {
            "voice": {"vi": ["SƯ PHỤ ƠI!", "CỐ LÊN Ạ!"], "en": ["MASTER!", "YES SIR!"]},
            "drag_toy": {"vi": ["RAMEN NÓNG!", "MỜI DÙNG!"], "en": ["HOT RAMEN!", "ORDER UP!"]},
            "purr_turn": {"vi": ["VUI QUÁ Ạ~"], "en": ["SO GLAD~"]},
            "sleep": {"vi": ["Zzz..."], "en": ["Zzz..."]},
        },
        "ear_y": 46.0,
        "ear_dx": 29.0,
        "ear_len": 10.0,
        "ear_splay": 4.0,
    },
    "furuhonya": {
        "name": ("Furuhonya (Kani-chan)", "Furuhonya"),
        "ink": "#4A303A",
        "accent": "#EC4899",
        "soundPreset": "custom",
        "tags": ["chiikawa", "furuhonya", "kani", "sticker"],
        "about": (
            "Cô bé cua hồng Furuhonya (Kani-chan) đeo băng đô càng cua dịu dàng, luôn nâng niu quyển sách cũ yêu thích.",
            "Gentle pastel-pink Furuhonya (Kani-chan) with crab-claw headband who adores reading old books.",
        ),
        "prop": {
            "id": "old-book",
            "file": "old_book",
            "label": {"vi": "Quyển sách cũ", "en": "Story book"},
            "displaySizePx": 28,
        },
        "labels": {
            "drag_toy": ("Ôm quyển sách", "Carry storybook"),
            "voice": ("Kể chuyện nha~", "Soft cheer~"),
            "loading": ("Đang đọc sách...", "Reading..."),
            "purr_turn": ("Xoay dịu dàng", "Gentle spin"),
        },
        "speechLines": {
            "vi": ["ĐỌC SÁCH NHA~", "HAY QUÁ ♡", "SÁCH CŨ NÈ!"],
            "en": ["STORY TIME~", "SO GOOD ♡", "NEW BOOK!"],
        },
        "stateSpeechLines": {
            "voice": {"vi": ["HAY QUÁ~ ♡", "NÈ NÈ~"], "en": ["SO GOOD~ ♡", "LOOK~"]},
            "drag_toy": {"vi": ["SÁCH HAY!", "ĐỌC NÀO!"], "en": ["GREAT BOOK!", "LET'S READ!"]},
            "purr_turn": {"vi": ["ÊM DỊU QUÁ~"], "en": ["SO COZY~"]},
            "sleep": {"vi": ["Zzz..."], "en": ["Zzz..."]},
        },
        "ear_y": 36.0,
        "ear_dx": 28.0,
        "ear_len": 14.0,
        "ear_splay": 6.0,
    },
}


# ---------------------------------------------------------------------------
# PawCursor Easing & Supersampled Dual Sticker Postprocessing
# ---------------------------------------------------------------------------


def _limit(x: float) -> float:
    return 0.0 if x < 0.0 else (1.0 if x > 1.0 else x)


def _smooth(t: float) -> float:
    t = _limit(t)
    return t * t * (3.0 - 2.0 * t)


def _ramp(t: float, a: float, b: float) -> float:
    return _smooth((t - a) / (b - a)) if abs(b - a) > 1e-9 else (1.0 if t >= b else 0.0)


def _window(t: float, s: float, hi: float, end_hi: float, e: float) -> float:
    return _ramp(t, s, hi) * _ramp(t, e, end_hi)


def _pulse(t: float, mid: float, rad: float) -> float:
    return _smooth(1.0 - abs(t - mid) / max(rad, 1e-6))


def _spin_curve(t: float) -> float:
    """Exact PawCursor Bake.cs Nyquist-safe 360-deg spin curve."""
    d, e0, e1 = 0.64, 0.04, 0.16
    area = d - 0.5 * (e0 + e1)
    if t <= 0.0:
        return 0.0
    if t < e0:
        return (t * t / (2.0 * e0)) / area
    if t <= d - e1:
        return (0.5 * e0 + (t - e0)) / area
    if t < d:
        return (area - (d - t) * (d - t) / (2.0 * e1)) / area
    return 1.0


def _sanitize_chroma_spill(rgba: np.ndarray) -> np.ndarray:
    """Scrub any stray chroma-green or magenta fringe pixels along silhouette edges."""
    out = rgba.copy()
    alpha = out[..., 3]
    fg = (alpha >= ALPHA_CUTOFF_DEFAULT).astype(np.uint8)
    if not np.any(fg):
        return out
    rgb = out[..., :3].astype(np.int32)
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    dist_in = cv2.distanceTransform(fg, cv2.DIST_L2, 5)
    edge = (fg > 0) & (dist_in <= 7.0)
    bad_green = edge & ((g - np.maximum(r, b)) > 40) & (g > 110)
    bad_violet = edge & ((b - g) > 65) & ((r - g) > 25) & (b > 130)
    bad = bad_green | bad_violet
    if not np.any(bad):
        return out
    clean_mask = ((alpha >= 200) & (~bad)).astype(np.uint8)
    if np.any(clean_mask):
        clean_rgb = np.where(clean_mask[..., None] > 0, out[..., :3].astype(np.float32), 0.0)
        blur_rgb = cv2.GaussianBlur(clean_rgb, (9, 9), 0)
        blur_w = cv2.GaussianBlur(clean_mask.astype(np.float32), (9, 9), 0)[..., None]
        fill = np.where(blur_w > 1e-3, blur_rgb / np.maximum(blur_w, 1e-3), out[..., :3].astype(np.float32))
        out[bad, :3] = np.round(np.clip(fill[bad], 0, 255)).astype(np.uint8)
    else:
        out[bad, 1] = np.round((r[bad] + b[bad]) * 0.5).astype(np.uint8)
    return out


def _downsample_premul_roi(pre_rgba: np.ndarray, size: int) -> np.ndarray:
    small = cv2.resize(pre_rgba, (size, size), interpolation=cv2.INTER_AREA)
    a_s = np.clip(small[..., 3:4] / 255.0, 0.0, 1.0)
    rgb = np.where(a_s > 1e-4, np.clip(small[..., :3] / np.maximum(a_s, 1e-4), 0.0, 255.0), 0.0)
    out = np.zeros((size, size, 4), dtype=np.uint8)
    out[..., :3] = np.rint(rgb).astype(np.uint8)
    out[..., 3] = np.rint(np.clip(small[..., 3], 0.0, 255.0)).astype(np.uint8)
    out[out[..., 3] < ALPHA_CUTOFF_DEFAULT] = 0
    return out


def _postprocess_paw_ss(
    raw_ss: np.ndarray,
    inner_rgb: tuple[int, int, int],
    *,
    add_shadow: bool = True,
    grounded: bool = True,
    clip_name: str = "",
) -> np.ndarray:
    """Exact PawCursor 2x-supersampled EDT dual sticker outline (INNER_PX=1.8 + OUTER_PX=2.8) + ground shadow -> 192x192."""
    h, w = raw_ss.shape[:2]
    fg_mask = (raw_ss[..., 3] >= 96).astype(np.uint8)
    ys, xs = np.where(fg_mask > 0)
    if ys.size == 0:
        return np.zeros((FRAME, FRAME, 4), dtype=np.uint8)

    inner_r = INNER_PX * SS
    total_r = (INNER_PX + OUTER_PX) * SS
    y_top, y_bot = int(ys.min()), int(ys.max())
    x_left, x_right = int(xs.min()), int(xs.max())

    if add_shadow:
        foot_band_y0 = max(y_top, y_bot - max(12 * SS, int((y_bot - y_top) * 0.24)))
        foot_xs = xs[ys >= foot_band_y0]
        if foot_xs.size < 8:
            foot_xs = xs
        cx = float(np.mean(foot_xs))
        span_x = float(np.percentile(foot_xs, 95) - np.percentile(foot_xs, 5))
        rx = max(18.0 * SS, min(w * 0.36, span_x * 0.56 + total_r + 3.0 * SS))
        ry = max(6.0 * SS, min(13.0 * SS, rx * 0.24))
        base_ss = float(BASELINE * SS)
        if not grounded or float(y_bot) < base_ss - 4.0 * SS:
            air_lift = max(0.0, (base_ss - float(y_bot)) / SS)
            rx *= max(0.74, 1.0 - 0.014 * air_lift)
            ry *= max(0.74, 1.0 - 0.014 * air_lift)
            cy = base_ss - 2.0 * SS
        else:
            cy = min(float(y_bot) + inner_r - 3.0 * SS, base_ss + 4.0 * SS)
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

    pre_rgb = np.zeros((rh, rw, 3), dtype=np.float32)
    a_acc = np.zeros((rh, rw), dtype=np.float32)

    if add_shadow:
        ell = np.sqrt(((_XX[ry0:ry1, rx0:rx1] - cx) / rx) ** 2 + ((_YY[ry0:ry1, rx0:rx1] - cy) / ry) ** 2)
        sa = np.where(ell < 1.0, 0.5 * (1.0 + np.cos(math.pi * np.clip(ell, 0.0, 1.0))) * (SHADOW_RGBA[3] / 255.0), 0.0)
        pre_rgb[..., 0] = SHADOW_RGBA[0] * sa
        pre_rgb[..., 1] = SHADOW_RGBA[1] * sa
        pre_rgb[..., 2] = SHADOW_RGBA[2] * sa
        a_acc = sa

    # Pure #FFFFFF die-cut outer border
    oa = np.clip((total_r + 0.75 - dist_out) / 1.5, 0.0, 1.0)
    inv_oa = 1.0 - oa
    pre_rgb = pre_rgb * inv_oa[..., None] + (255.0 * oa)[..., None]
    a_acc = oa + a_acc * inv_oa

    # Coat-harmonized dark inner contour
    ia = np.clip((inner_r + 0.75 - dist_out) / 1.5, 0.0, 1.0)
    inv_ia = 1.0 - ia
    pre_rgb *= inv_ia[..., None]
    pre_rgb[..., 0] += inner_rgb[0] * ia
    pre_rgb[..., 1] += inner_rgb[1] * ia
    pre_rgb[..., 2] += inner_rgb[2] * ia
    a_acc = ia + a_acc * inv_ia

    # Crisp subject on top
    sub = raw_ss[ry0:ry1, rx0:rx1].astype(np.float32)
    fa = np.clip(sub[..., 3] / 255.0, 0.0, 1.0)
    inv_fa = 1.0 - fa
    pre_rgb = pre_rgb * inv_fa[..., None] + sub[..., :3] * fa[..., None]
    a_acc = fa + a_acc * inv_fa

    full_pre = np.zeros((h, w, 4), dtype=np.float32)
    full_pre[ry0:ry1, rx0:rx1, :3] = pre_rgb
    full_pre[ry0:ry1, rx0:rx1, 3] = np.clip(a_acc * 255.0, 0.0, 255.0)
    out = _downsample_premul_roi(full_pre, FRAME)

    # Exact baseline snap for grounded frames (ensures |foot_y - 163| <= 1px!)
    if grounded:
        solid_ys = np.where(out[..., 3] >= 200)[0]
        if solid_ys.size > 0:
            delta = BASELINE - int(solid_ys.max())
            if delta != 0 and abs(delta) <= 5:
                shifted = np.zeros_like(out)
                if delta > 0:
                    shifted[delta:, :] = out[:-delta, :]
                else:
                    shifted[:delta, :] = out[-delta:, :]
                out = shifted
    return _sanitize_chroma_spill(out)


def _place_sprite_ss(
    src_rgba: np.ndarray,
    inner_rgb: tuple[int, int, int],
    *,
    target_h_ratio: float = 0.66,
    target_w_ratio: float = 0.68,
    sx: float = 1.0,
    sy: float = 1.0,
    rot_deg: float = 0.0,
    ox_px: float = 0.0,
    hop_px: float = 0.0,
    flip_x: bool = False,
    grounded: bool = True,
    add_shadow: bool = True,
    center_y_mode: bool = False,
    clip_name: str = "",
) -> np.ndarray:
    """Place & deform a keyed RGBA sprite on the 384x384 supersampled canvas, then run PawCursor dual sticker."""
    arr = src_rgba
    if flip_x:
        arr = np.ascontiguousarray(arr[:, ::-1, :])
    cropped, _ = _tight_crop_rgba(arr, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
    ch, cw = cropped.shape[:2]

    stroke_pad = int(math.ceil((INNER_PX + OUTER_PX) * SS)) + 6
    safe = 14
    base_ss = BASELINE * SS
    stroke_exact = int(round((INNER_PX + OUTER_PX) * SS))

    avail_w = min(int(SS_SIDE * target_w_ratio), SS_SIDE - 2 * (safe + stroke_pad))
    avail_h = min(int(SS_SIDE * target_h_ratio), base_ss - stroke_exact - (safe + stroke_pad))
    base_scale = min(avail_w / max(cw, 1), avail_h / max(ch, 1))

    nw = max(8, int(round(cw * base_scale * sx)))
    nh = max(8, int(round(ch * base_scale * sy)))
    max_w = SS_SIDE - 2 * (safe + stroke_pad)
    max_h = (SS_SIDE - 2 * (safe + stroke_pad)) if center_y_mode else (base_ss - stroke_exact - safe - max(0, int(round(hop_px * SS))))
    clamp = min(1.0, max_w / max(nw, 1), max_h / max(nh, 1))
    nw = max(8, int(round(nw * clamp)))
    nh = max(8, int(round(nh * clamp)))

    warped = resize_rgba_premultiplied(cropped, (nw, nh))
    if abs(rot_deg) > 0.2:
        pil = Image.fromarray(warped, mode="RGBA").rotate(rot_deg, resample=Image.Resampling.BICUBIC, expand=True)
        warped = np.array(pil, dtype=np.uint8)
        warped = clean_alpha_threshold(warped, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)
        warped, _ = _tight_crop_rgba(warped, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
        rh, rw = warped.shape[:2]
        c2 = min(1.0, max_w / max(rw, 1), max_h / max(rh, 1))
        if c2 < 1.0:
            warped = resize_rgba_premultiplied(warped, (max(8, int(rw * c2)), max(8, int(rh * c2))))
            warped, _ = _tight_crop_rgba(warped, alpha_thresh=ALPHA_CUTOFF_DEFAULT)

    rh, rw = warped.shape[:2]
    canvas = np.zeros((SS_SIDE, SS_SIDE, 4), dtype=np.uint8)
    cx = SS_SIDE / 2.0 + ox_px * SS
    x0 = int(round(cx - rw / 2.0))
    x0 = max(safe + stroke_pad, min(SS_SIDE - safe - stroke_pad - rw, x0))

    if center_y_mode:
        cy = (base_ss - 48 * SS) - hop_px * SS
        y0 = int(round(cy - rh / 2.0))
        y0 = max(safe + stroke_pad, min(SS_SIDE - safe - stroke_pad - rh, y0))
    else:
        eff_hop = 0 if grounded else int(round(hop_px * SS))
        y0 = base_ss - stroke_exact - rh + 1 - eff_hop
        y0 = max(safe + stroke_pad, min(SS_SIDE - safe - stroke_pad - rh, y0))

    canvas[y0 : y0 + rh, x0 : x0 + rw] = warped
    return _postprocess_paw_ss(canvas, inner_rgb, add_shadow=add_shadow, grounded=grounded, clip_name=clip_name)


def _overlay_prop_ss(
    body_rgba: np.ndarray,
    prop_rgba: np.ndarray,
    *,
    rel_x: float = 0.16,
    rel_y: float = 0.62,
    scale_ratio: float = 0.48,
    rot_deg: float = 20.0,
    prop_in_front: bool = True,
) -> np.ndarray:
    """Composite the character's iconic prop cleanly before supersampled sticker outlining."""
    b_crop, _ = _tight_crop_rgba(body_rgba, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
    p_crop, _ = _tight_crop_rgba(prop_rgba, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
    bh, bw = b_crop.shape[:2]
    pad = max(bh, bw) // 2
    ch, cw = bh + 2 * pad, bw + 2 * pad
    base_layer = np.zeros((ch, cw, 4), dtype=np.float32)
    base_layer[pad : pad + bh, pad : pad + bw] = b_crop.astype(np.float32)

    p_target = max(16, int(round(bh * scale_ratio)))
    ph, pw = p_crop.shape[:2]
    ps = p_target / max(ph, pw, 1)
    p_scaled = resize_rgba_premultiplied(p_crop, (max(4, int(round(pw * ps))), max(4, int(round(ph * ps)))))
    if abs(rot_deg) > 0.2:
        p_scaled = np.array(
            Image.fromarray(p_scaled, mode="RGBA").rotate(rot_deg, resample=Image.Resampling.BICUBIC, expand=True),
            dtype=np.uint8,
        )
    rh, rw = p_scaled.shape[:2]
    cx = pad + int(round(bw * rel_x))
    cy = pad + int(round(bh * rel_y))
    x0, y0 = cx - rw // 2, cy - rh // 2
    sx0, sy0 = max(0, -x0), max(0, -y0)
    dx0, dy0 = max(0, x0), max(0, y0)
    cpw, cph = min(rw - sx0, cw - dx0), min(rh - sy0, ch - dy0)
    prop_layer = np.zeros((ch, cw, 4), dtype=np.float32)
    if cpw > 0 and cph > 0:
        prop_layer[dy0 : dy0 + cph, dx0 : dx0 + cpw] = p_scaled[sy0 : sy0 + cph, sx0 : sx0 + cpw].astype(np.float32)

    merged = _alpha_over(base_layer, prop_layer) if prop_in_front else _alpha_over(prop_layer, base_layer)
    out = np.round(np.clip(merged, 0, 255)).astype(np.uint8)
    return clean_alpha_threshold(out, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)


def _compose_modular_ss(
    parts: dict[str, np.ndarray],
    z_order: list[str],
    transforms: dict[str, tuple[float, float, float, float, float]],
) -> np.ndarray:
    """Assemble modular Nano Banana parts cleanly onto a 384x384 canvas (prior to sticker outline)."""
    acc = np.zeros((SS_SIDE, SS_SIDE, 4), dtype=np.float32)
    for pid in z_order:
        if pid not in parts or pid not in transforms:
            continue
        cx, cy, sx, sy, ang = transforms[pid]
        cropped, _ = _tight_crop_rgba(parts[pid], alpha_thresh=ALPHA_CUTOFF_DEFAULT)
        h, w = cropped.shape[:2]
        nw = max(4, int(round(w * sx)))
        nh = max(4, int(round(h * sy)))
        scaled = resize_rgba_premultiplied(cropped, (nw, nh))
        if abs(ang) > 0.2:
            scaled = np.array(
                Image.fromarray(scaled, mode="RGBA").rotate(ang, resample=Image.Resampling.BICUBIC, expand=True),
                dtype=np.uint8,
            )
            nh, nw = scaled.shape[:2]
        x0 = int(round(cx - nw / 2.0))
        y0 = int(round(cy - nh / 2.0))
        sx0, sy0 = max(0, -x0), max(0, -y0)
        dx0, dy0 = max(0, x0), max(0, y0)
        cw = min(nw - sx0, SS_SIDE - dx0)
        ch = min(nh - sy0, SS_SIDE - dy0)
        if cw <= 0 or ch <= 0:
            continue
        layer = np.zeros_like(acc)
        layer[dy0 : dy0 + ch, dx0 : dx0 + cw] = scaled[sy0 : sy0 + ch, sx0 : sx0 + cw].astype(np.float32)
        acc = _alpha_over(acc, layer)
    out = np.round(np.clip(acc, 0, 255)).astype(np.uint8)
    return clean_alpha_threshold(out, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)


# ---------------------------------------------------------------------------
# Extraction of 4 Nano Banana Raw Plates -> 9 Modular Parts + Heroes + Prop
# ---------------------------------------------------------------------------


def _split_back_head_body(dir_n_rgba: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    cropped, _ = _tight_crop_rgba(dir_n_rgba, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
    h, w = cropped.shape[:2]
    split_y = int(h * 0.56)
    head_crop = cropped[: min(h, split_y + 8), :].copy()
    body_crop = cropped[max(0, split_y - 10) :, :].copy()

    def _fit(arr: np.ndarray, size: int = 192) -> np.ndarray:
        c, _ = _tight_crop_rgba(arr, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
        ch, cw = c.shape[:2]
        sc = min((size - 24) / max(cw, 1), (size - 24) / max(ch, 1))
        nw, nh = max(4, int(round(cw * sc))), max(4, int(round(ch * sc)))
        r = resize_rgba_premultiplied(c, (nw, nh))
        out = np.zeros((size, size, 4), dtype=np.uint8)
        out[(size - nh) // 2 : (size - nh) // 2 + nh, (size - nw) // 2 : (size - nw) // 2 + nw] = r
        return clean_alpha_threshold(out, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)

    return _fit(head_crop), _fit(body_crop)


def _find_raw_file(raw_dir: Path, stem: str) -> Path:
    for ext in (".jpg", ".png", ".jpeg", ".webp"):
        p = raw_dir / f"{stem}{ext}"
        if p.is_file():
            return p
    raise FileNotFoundError(f"Missing Nano Banana raw plate '{stem}.*' in {raw_dir}")


def _extract_character_assets(skin_dir: Path) -> tuple[dict[str, np.ndarray], dict[str, np.ndarray]]:
    raw_dir = skin_dir / "raw"
    parts_dir = skin_dir / "rig" / "parts"
    hero_dir = skin_dir / "processed" / "heroes"
    parts_dir.mkdir(parents=True, exist_ok=True)
    hero_dir.mkdir(parents=True, exist_ok=True)

    # 1. 7 modular parts from parts_sheet
    part_paths = extract_n_parts(
        _find_raw_file(raw_dir, "parts_sheet"),
        ["head", "ear_l", "ear_r", "body", "arm_l", "arm_r", "tail"],
        parts_dir,
        chroma_mode="green",
        part_canvas=192,
    )
    parts: dict[str, np.ndarray] = {k: _sanitize_chroma_spill(load_rgba(p)) for k, p in part_paths.items()}

    # 2. Turnaround 2x2: idle_s, walk_sw, dir_w, dir_n
    t_paths = slice_grid_sheet(
        _find_raw_file(raw_dir, "turnaround_sheet"),
        rows=2,
        cols=2,
        names=["idle_s", "walk_sw", "dir_w", "dir_n"],
        output_dir=hero_dir,
        chroma_mode="green",
        canvas_size=256,
    )
    heroes: dict[str, np.ndarray] = {k: _sanitize_chroma_spill(load_rgba(p)) for k, p in t_paths.items()}

    # Derive back rig parts (head_n, body_n) from dir_n
    head_n, body_n = _split_back_head_body(heroes["dir_n"])
    parts["head_n"] = _sanitize_chroma_spill(head_n)
    parts["body_n"] = _sanitize_chroma_spill(body_n)

    # 3. Actions 2x2: sleep_curled, paw_swipe, stretch_pose, voice_cheer
    a_paths = slice_grid_sheet(
        _find_raw_file(raw_dir, "actions_sheet"),
        rows=2,
        cols=2,
        names=["sleep_curled", "paw_swipe", "stretch_pose", "voice_cheer"],
        output_dir=hero_dir,
        chroma_mode="green",
        canvas_size=256,
    )
    for k, p in a_paths.items():
        heroes[k] = _sanitize_chroma_spill(load_rgba(p))

    # 4. Bonus & Prop 2x2: spin_dizzy, roll_ball, dir_nw, prop_item
    b_paths = slice_grid_sheet(
        _find_raw_file(raw_dir, "bonus_prop_sheet"),
        rows=2,
        cols=2,
        names=["spin_dizzy", "roll_ball", "dir_nw", "prop_item"],
        output_dir=hero_dir,
        chroma_mode="green",
        canvas_size=256,
    )
    for k, p in b_paths.items():
        heroes[k] = _sanitize_chroma_spill(load_rgba(p))

    for k, arr in parts.items():
        save_rgba(arr, parts_dir / f"{k}.png")
    for k, arr in heroes.items():
        save_rgba(arr, hero_dir / f"{k}.png")

    return parts, heroes


# ---------------------------------------------------------------------------
# PawCursor-Standard 17 Core States + 7 Autonomous Acts Baking
# ---------------------------------------------------------------------------


def _make_prop_sprites(prop_rgba: np.ndarray, inner_rgb: tuple[int, int, int]) -> tuple[np.ndarray, np.ndarray]:
    """Build crisp 128x128 prop sprite & 48x48 icon with PawCursor dual sticker outline."""
    cropped, _ = _tight_crop_rgba(prop_rgba, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
    ch, cw = cropped.shape[:2]
    size_hi = 384
    pad = 44
    sc = min((size_hi - 2 * pad) / max(cw, 1), (size_hi - 2 * pad) / max(ch, 1))
    nw, nh = max(8, int(round(cw * sc))), max(8, int(round(ch * sc)))
    resized = resize_rgba_premultiplied(cropped, (nw, nh))
    raw_ss = np.zeros((size_hi, size_hi, 4), dtype=np.uint8)
    raw_ss[(size_hi - nh) // 2 : (size_hi - nh) // 2 + nh, (size_hi - nw) // 2 : (size_hi - nw) // 2 + nw] = resized

    fg = (raw_ss[..., 3] >= 96).astype(np.uint8)
    dist = cv2.distanceTransform(1 - fg, cv2.DIST_L2, cv2.DIST_MASK_PRECISE)
    outer_r = 12.0
    oa = np.clip((outer_r + 0.75 - dist) / 1.5, 0.0, 1.0)
    pre_rgb = np.zeros((size_hi, size_hi, 3), dtype=np.float32)
    pre_rgb[...] = (255.0 * oa)[..., None]
    a_acc = oa.copy()

    sub = raw_ss.astype(np.float32)
    fa = np.clip(sub[..., 3] / 255.0, 0.0, 1.0)
    inv_fa = 1.0 - fa
    pre_rgb = pre_rgb * inv_fa[..., None] + sub[..., :3] * fa[..., None]
    a_acc = fa + a_acc * inv_fa

    full_pre = np.dstack([pre_rgb, np.clip(a_acc * 255.0, 0.0, 255.0)])
    sprite = _sanitize_chroma_spill(_downsample_premul_roi(full_pre, 128))
    icon = _sanitize_chroma_spill(_downsample_premul_roi(full_pre, 48))
    return sprite, icon


def _compose_rig_pose(
    parts: dict[str, np.ndarray],
    *,
    head_dy: float = 0.0,
    head_rot: float = 0.0,
    body_sx: float = 1.0,
    body_sy: float = 1.0,
    ear_l_rot: float = 0.0,
    ear_r_rot: float = 0.0,
    arm_l_xy: tuple[float, float] = (-62.0, 18.0),
    arm_l_rot: float = 0.0,
    arm_r_xy: tuple[float, float] = (62.0, 18.0),
    arm_r_rot: float = 0.0,
    arm_l_front: bool = False,
    arm_r_front: bool = False,
    tail_rot: float = 0.0,
) -> np.ndarray:
    """Compose a lively modular Chiikawa character from its 7 Nano Banana rig parts."""
    cx, cy = 192.0, 210.0
    z = ["tail", "ear_l", "ear_r"]
    if not arm_l_front:
        z.append("arm_l")
    if not arm_r_front:
        z.append("arm_r")
    z.extend(["body", "head"])
    if arm_l_front:
        z.append("arm_l")
    if arm_r_front:
        z.append("arm_r")

    tf = {
        "tail": (cx + 58.0, cy + 54.0, 0.56, 0.56, tail_rot),
        "ear_l": (cx - 46.0, cy - 96.0 + head_dy, 0.42, 0.42, ear_l_rot),
        "ear_r": (cx + 46.0, cy - 96.0 + head_dy, 0.42, 0.42, ear_r_rot),
        "body": (cx, cy + 44.0, 0.92 * body_sx, 0.88 * body_sy, 0.0),
        "head": (cx, cy - 36.0 + head_dy, 1.08 * body_sx, 1.02 * body_sy, head_rot),
        "arm_l": (cx + arm_l_xy[0], cy + arm_l_xy[1], 0.50, 0.50, arm_l_rot),
        "arm_r": (cx + arm_r_xy[0], cy + arm_r_xy[1], 0.50, 0.50, arm_r_rot),
    }
    return _compose_modular_ss(parts, z, tf)


def _bake_pawcursor_frames(
    parts: dict[str, np.ndarray],
    heroes: dict[str, np.ndarray],
    inner_hex: str,
) -> dict[str, dict[str, list[np.ndarray]]]:
    """Bake all 17 core states + all 7 autonomous acts matching PawCursor's exact frame counts & choreography."""
    inner_rgb = hex_to_rgb(inner_hex)

    idle_s = heroes["idle_s"]
    walk_sw = heroes["walk_sw"]
    dir_w = heroes["dir_w"]
    dir_nw = heroes["dir_nw"]
    dir_n = heroes["dir_n"]
    sleep_c = heroes["sleep_curled"]
    paw_sw = heroes["paw_swipe"]
    stretch_h = heroes["stretch_pose"]
    voice_h = heroes["voice_cheer"]
    dizzy_h = heroes["spin_dizzy"]
    roll_h = heroes["roll_ball"]
    prop_h = heroes["prop_item"]

    views_map = {"S": idle_s, "SW": walk_sw, "W": dir_w, "NW": dir_nw, "N": dir_n}
    frames: dict[str, dict[str, list[np.ndarray]]] = {}

    def _render(src: np.ndarray, **kw: Any) -> np.ndarray:
        return _place_sprite_ss(src, inner_rgb, **kw)

    # 1. idle (12f x 5 views @ 8fps) — gentle PawCursor breathing + subtle glance sway
    frames["idle"] = {}
    for v in CANONICAL_VIEWS_5:
        src = views_map[v]
        seq = []
        for i in range(12):
            t = i / 12.0
            breath = 0.5 - 0.5 * math.cos(2 * math.pi * t * 2)
            sway = math.sin(2 * math.pi * t)
            blink_sq = _pulse(t, 0.29, 0.06)
            seq.append(
                _render(
                    src,
                    sx=1.0 + 0.018 * breath + 0.016 * blink_sq,
                    sy=1.0 - 0.014 * breath - 0.022 * blink_sq,
                    rot_deg=1.6 * sway,
                    ox_px=0.9 * sway,
                    clip_name="idle",
                )
            )
        frames["idle"][v] = seq

    # 2. walk (16f x 5 views @ 22fps) — bouncy 2-step toddler waddle with foot lift
    frames["walk"] = {}
    for v in CANONICAL_VIEWS_5:
        src = walk_sw if v == "SW" else views_map[v]
        dir_sign = -1.0 if v in ("SW", "W", "NW") else 1.0
        seq = []
        for i in range(16):
            t = i / 16.0
            step = math.sin(2 * math.pi * t)
            hop = abs(math.sin(2 * math.pi * t))
            sq = math.cos(4 * math.pi * t)
            seq.append(
                _render(
                    src,
                    sx=1.0 - 0.032 * sq,
                    sy=1.0 + 0.038 * sq,
                    rot_deg=5.2 * step * dir_sign,
                    ox_px=2.2 * step * dir_sign,
                    hop_px=4.8 * hop,
                    grounded=(hop < 0.25),
                    clip_name="walk",
                )
            )
        frames["walk"][v] = seq

    # 3. run (12f x 5 views @ 26fps) — energetic dash with forward lean & airborne hop
    frames["run"] = {}
    for v in CANONICAL_VIEWS_5:
        src = walk_sw if v == "SW" else views_map[v]
        lean_sign = -1.0 if v in ("SW", "W", "NW") else 1.0
        seq = []
        for i in range(12):
            t = i / 12.0
            arc = math.sin(math.pi * ((t * 2.0) % 1.0))
            stride = math.sin(2 * math.pi * t)
            seq.append(
                _render(
                    src,
                    sx=0.95 + 0.09 * (1.0 - arc),
                    sy=1.06 - 0.08 * (1.0 - arc),
                    rot_deg=(7.5 + 3.5 * stride) * lean_sign,
                    ox_px=3.0 * stride * lean_sign,
                    hop_px=9.0 * arc,
                    grounded=(arc < 0.22),
                    clip_name="run",
                )
            )
        frames["run"][v] = seq

    # 4. drag_toy (10f x 5 views @ 18fps) — playfully carrying/batting unique prop in all 5 views!
    frames["drag_toy"] = {}
    for v in CANONICAL_VIEWS_5:
        base_src = walk_sw if v == "SW" else views_map[v]
        in_front = v in ("S", "SW", "W")
        rel_x = 0.14 if v in ("SW", "W") else (0.82 if v == "S" else 0.22)
        seq = []
        for i in range(10):
            t = i / 10.0
            bat = math.sin(2 * math.pi * t)
            bob = abs(bat)
            comp = _overlay_prop_ss(
                base_src,
                prop_h,
                rel_x=rel_x + 0.04 * bat,
                rel_y=0.66 - 0.05 * bob,
                scale_ratio=0.46,
                rot_deg=18.0 + 14.0 * bat,
                prop_in_front=in_front,
            )
            seq.append(
                _render(
                    comp,
                    sx=1.02 + 0.03 * bob,
                    sy=0.98 - 0.03 * bob,
                    rot_deg=3.8 * bat,
                    ox_px=2.0 * bat,
                    target_w_ratio=0.74,
                    clip_name="drag_toy",
                )
            )
        frames["drag_toy"][v] = seq

    # 5. sit (12f S @ 8fps) — plump cozy loaf sit with gentle breathing
    frames["sit"] = {
        "S": [
            _render(
                idle_s,
                sx=1.06 + 0.02 * math.sin(2 * math.pi * i / 12.0),
                sy=0.92 - 0.02 * math.sin(2 * math.pi * i / 12.0),
                rot_deg=1.5 * math.sin(2 * math.pi * i / 12.0),
                target_h_ratio=0.63,
                clip_name="sit",
            )
            for i in range(12)
        ]
    }

    # 6. loading (12f S @ 9fps) — cheerfully tossing iconic prop cleanly ABOVE head (never covering face!)
    frames["loading"] = {"S": []}
    for i in range(12):
        t = i / 12.0
        arc = math.sin(2 * math.pi * t)
        toss = 0.5 - 0.5 * math.cos(2 * math.pi * t)
        comp = _overlay_prop_ss(
            voice_h if toss > 0.45 else idle_s,
            prop_h,
            rel_x=0.50 + 0.20 * arc,
            rel_y=-0.22 - 0.14 * toss,
            scale_ratio=0.38,
            rot_deg=360.0 * t,
            prop_in_front=True,
        )
        frames["loading"]["S"].append(
            _render(
                comp,
                sx=1.0 + 0.04 * (1.0 - toss),
                sy=1.0 - 0.04 * (1.0 - toss),
                rot_deg=3.5 * arc,
                target_h_ratio=0.74,
                clip_name="loading",
            )
        )

    # 7. lie_down (16f S @ 10fps, once) — smooth settle from idle_s -> sit -> sleep_curled
    frames["lie_down"] = {"S": []}
    for i in range(16):
        t = i / 15.0
        if t < 0.48:
            u = t / 0.48
            frames["lie_down"]["S"].append(
                _render(
                    idle_s,
                    sx=1.0 + 0.12 * u,
                    sy=1.0 - 0.14 * u,
                    rot_deg=-6.0 * u,
                    target_h_ratio=0.65 - 0.05 * u,
                    clip_name="lie_down",
                )
            )
        else:
            u = (t - 0.48) / 0.52
            frames["lie_down"]["S"].append(
                _render(
                    sleep_c,
                    sx=1.06 - 0.06 * u,
                    sy=0.92 + 0.08 * u,
                    rot_deg=-3.0 * (1.0 - u),
                    target_h_ratio=0.52,
                    target_w_ratio=0.72,
                    clip_name="lie_down",
                )
            )

    # 8. sleep (12f S @ 6fps) — peaceful rhythmic sleep breathing
    frames["sleep"] = {
        "S": [
            _render(
                sleep_c,
                sx=1.0 + 0.038 * (0.5 - 0.5 * math.cos(2 * math.pi * i / 12.0)),
                sy=1.0 + 0.045 * (0.5 - 0.5 * math.cos(2 * math.pi * i / 12.0)),
                target_h_ratio=0.52,
                target_w_ratio=0.72,
                clip_name="sleep",
            )
            for i in range(12)
        ]
    }

    # 9. wake_up (14f S @ 26fps, once) — cozy peek -> pop up -> settle
    frames["wake_up"] = {"S": []}
    for i in range(14):
        t = i / 13.0
        if t < 0.35:
            u = t / 0.35
            frames["wake_up"]["S"].append(
                _render(sleep_c, sx=1.0 - 0.05 * u, sy=1.0 + 0.08 * u, rot_deg=4.0 * u, target_h_ratio=0.52, target_w_ratio=0.72, clip_name="wake_up")
            )
        elif t < 0.72:
            u = (t - 0.35) / 0.37
            hop = math.sin(math.pi * u)
            frames["wake_up"]["S"].append(
                _render(voice_h, sx=0.94 + 0.08 * (1 - hop), sy=1.08 * hop + 0.96 * (1 - hop), hop_px=8.0 * hop, grounded=(hop < 0.25), clip_name="wake_up")
            )
        else:
            u = (t - 0.72) / 0.28
            frames["wake_up"]["S"].append(
                _render(idle_s, sx=1.05 - 0.05 * u, sy=0.95 + 0.05 * u, clip_name="wake_up")
            )

    # 10. stretch (18f S @ 22fps, once) — big joyful Chiikawa stretch!
    frames["stretch"] = {"S": []}
    for i in range(18):
        t = i / 17.0
        env = _window(t, 0.05, 0.30, 0.72, 0.95)
        src = stretch_h if env > 0.15 else idle_s
        frames["stretch"]["S"].append(
            _render(
                src,
                sx=1.0 - 0.07 * env + 0.05 * _pulse(t, 0.90, 0.10),
                sy=1.0 + 0.10 * env - 0.05 * _pulse(t, 0.90, 0.10),
                rot_deg=3.0 * math.sin(2 * math.pi * t) * env,
                target_h_ratio=0.69 if env > 0.15 else 0.66,
                clip_name="stretch",
            )
        )

    # 11. left_paw (12f S @ 30fps) — PawCursor cursor-targeted SW forward-left lunge (paw_swipe!)
    frames["left_paw"] = {"S": []}
    for i in range(12):
        t = i / 11.0
        wind = _window(t, 0.0, 0.16, 0.22, 0.34)
        hit = _window(t, 0.24, 0.38, 0.56, 0.80)
        squash = _pulse(t, 0.44, 0.10)
        src = paw_sw if hit > 0.10 else walk_sw
        frames["left_paw"]["S"].append(
            _render(
                src,
                sx=1.0 + 0.07 * squash - 0.04 * wind,
                sy=1.0 - 0.07 * squash + 0.05 * wind,
                rot_deg=6.0 * wind - 8.5 * hit,
                ox_px=3.0 * wind - 12.0 * hit,
                clip_name="left_paw",
            )
        )

    # 12. right_paw (12f S @ 30fps) — seamless Nano Banana eager forward-left cheer-slap (distinct from left_paw, dx < 0!)
    frames["right_paw"] = {"S": []}
    for i in range(12):
        t = i / 11.0
        wind = _window(t, 0.0, 0.18, 0.24, 0.36)
        hit = _window(t, 0.24, 0.40, 0.58, 0.84)
        squash = _pulse(t, 0.46, 0.10)
        src = voice_h if hit > 0.12 else idle_s
        frames["right_paw"]["S"].append(
            _render(
                src,
                sx=1.0 + 0.08 * squash - 0.05 * wind,
                sy=1.0 - 0.08 * squash + 0.06 * wind,
                rot_deg=-7.0 * wind + 11.0 * hit,
                ox_px=3.0 * wind - 12.5 * hit,
                hop_px=4.5 * wind,
                grounded=(wind < 0.45),
                clip_name="right_paw",
            )
        )

    # 13. both_paws (16f S @ 28fps) — seamless Nano Banana MMB crouch coil -> airborne double-arm rear-up -> forward-left pounce slam -> rebound!
    frames["both_paws"] = {"S": []}
    for i in range(16):
        t = i / 15.0
        crouch = _window(t, 0.0, 0.06, 0.12, 0.20)
        u_air = _limit((t - 0.14) / 0.26)
        air_arc = math.sin(math.pi * u_air) if 0.14 <= t <= 0.42 else 0.0
        slam_hold = _window(t, 0.36, 0.42, 0.56, 0.72)
        slam_pop = _pulse(t, 0.43, 0.08)
        u_reb = _limit((t - 0.56) / 0.30)
        rebound = math.sin(math.pi * u_reb) if 0.56 <= t <= 0.86 else 0.0
        hop = 16.0 * air_arc + 5.0 * rebound

        if air_arc > 0.18 or slam_hold > 0.15:
            src_bp = stretch_h
        else:
            src_bp = idle_s

        frames["both_paws"]["S"].append(
            _render(
                src_bp,
                sx=1.0 + 0.12 * crouch - 0.08 * air_arc + 0.16 * slam_hold + 0.06 * slam_pop,
                sy=1.0 - 0.13 * crouch + 0.10 * air_arc - 0.16 * slam_hold - 0.06 * slam_pop,
                rot_deg=-8.0 * air_arc - 15.0 * slam_hold,
                ox_px=-9.0 * air_arc - 14.5 * slam_hold,
                hop_px=hop,
                grounded=(hop < 2.0),
                target_h_ratio=0.68,
                clip_name="both_paws",
            )
        )

    # 14. roll (24f S @ 28fps) — seamless 360-deg tucked ball roll with crown bounce (NO shadow!)
    frames["roll"] = {"S": []}
    for i in range(24):
        t = i / 24.0
        bounce = (0.5 + 0.5 * math.cos(2 * math.pi * t - 2.27)) ** 1.5
        frames["roll"]["S"].append(
            _render(
                roll_h,
                sx=1.0 + 0.04 * (1.0 - bounce),
                sy=1.0 - 0.04 * (1.0 - bounce),
                rot_deg=-360.0 * t,
                hop_px=4.0 * bounce,
                grounded=False,
                add_shadow=False,
                center_y_mode=True,
                target_h_ratio=0.58,
                target_w_ratio=0.58,
                clip_name="roll",
            )
        )

    # 15. voice (16f S @ 23fps) — joyful cheering vocal call
    frames["voice"] = {"S": []}
    for i in range(16):
        t = i / 15.0
        call = _window(t, 0.05, 0.18, 0.76, 0.96)
        wobble = math.sin(2 * math.pi * t * 3.0) * call
        src = voice_h if call > 0.15 else idle_s
        frames["voice"]["S"].append(
            _render(
                src,
                sx=1.0 - 0.04 * call + 0.03 * wobble,
                sy=1.0 + 0.06 * call - 0.03 * wobble,
                rot_deg=3.5 * wobble,
                hop_px=5.5 * _pulse(t, 0.35, 0.25),
                grounded=(_pulse(t, 0.35, 0.25) < 0.35),
                clip_name="voice",
            )
        )

    # 16. purr_turn (32f S @ 26fps) — silky 360-deg joyful spin cycling all 8 turnaround directions!
    turn_cycle = [
        (idle_s, False),
        (walk_sw, False),
        (dir_w, False),
        (dir_nw, False),
        (dir_n, False),
        (dir_nw, True),
        (dir_w, True),
        (walk_sw, True),
    ]
    frames["purr_turn"] = {"S": []}
    for i in range(32):
        t = i / 31.0
        wind = _pulse(t, 0.08, 0.08)
        up = _window(t, 0.09, 0.18, 0.80, 0.95)
        rot_u = _ramp(t, 0.08, 0.90)
        idx8 = int(round(rot_u * 8.0)) % 8
        src, fl = turn_cycle[idx8]
        if t > 0.88:
            src, fl = voice_h, False
        hop = 6.5 * up * abs(math.sin(t * 4 * math.pi))
        frames["purr_turn"]["S"].append(
            _render(
                src,
                flip_x=fl,
                sx=1.0 + 0.06 * wind - 0.03 * up,
                sy=1.0 - 0.06 * wind + 0.04 * up,
                rot_deg=4.5 * math.sin(t * 6 * math.pi) * up,
                hop_px=hop,
                grounded=(hop < 2.2),
                clip_name="purr_turn",
            )
        )

    # 17. spin_fall (32f S @ 24fps) — Nyquist-safe 360-deg dizzy spin -> wobble -> side/back flop -> dizzy settle!
    frames["spin_fall"] = {"S": []}
    for i in range(32):
        t = i / 31.0
        if t < 0.56:
            sp = _spin_curve(t / 0.56)
            idx8 = int(round(sp * 8.0)) % 8
            src, fl = turn_cycle[idx8]
            if idx8 in (0, 1, 7):
                src = dizzy_h
            frames["spin_fall"]["S"].append(
                _render(
                    src,
                    flip_x=fl,
                    sx=0.97 + 0.05 * math.sin(t * 10 * math.pi),
                    sy=1.03 - 0.05 * math.sin(t * 10 * math.pi),
                    rot_deg=11.0 * math.sin(t * 9 * math.pi),
                    ox_px=4.5 * math.sin(sp * 2 * math.pi),
                    clip_name="spin_fall",
                )
            )
        elif t < 0.78:
            u = (t - 0.56) / 0.22
            frames["spin_fall"]["S"].append(
                _render(
                    dizzy_h,
                    sx=1.0 + 0.08 * u,
                    sy=1.0 - 0.08 * u,
                    rot_deg=-16.0 * math.sin(u * math.pi) - 62.0 * u,
                    ox_px=-4.0 * u,
                    clip_name="spin_fall",
                )
            )
        else:
            u = (t - 0.78) / 0.22
            bounce = math.sin(u * math.pi) * (1.0 - u)
            frames["spin_fall"]["S"].append(
                _render(
                    dizzy_h,
                    sx=1.08 - 0.04 * u + 0.05 * bounce,
                    sy=0.90 + 0.04 * u - 0.05 * bounce,
                    rot_deg=-76.0 + 6.0 * bounce,
                    target_h_ratio=0.58,
                    target_w_ratio=0.72,
                    clip_name="spin_fall",
                )
            )

    # -----------------------------------------------------------------------
    # 7 PawCursor Autonomous Acts (exact PawCursor frame counts!)
    # -----------------------------------------------------------------------

    # act_pet (22f loop): blissful cheek-lean squish
    frames["act_pet"] = {
        "S": [
            _render(
                stretch_h if math.sin(2 * math.pi * i / 22.0) > -0.2 else idle_s,
                sx=1.05 + 0.04 * math.sin(2 * math.pi * i / 22.0),
                sy=0.93 - 0.04 * math.sin(2 * math.pi * i / 22.0),
                rot_deg=5.0 * math.sin(2 * math.pi * i / 22.0),
                ox_px=2.8 * math.sin(2 * math.pi * i / 22.0),
                clip_name="act_pet",
            )
            for i in range(22)
        ]
    }

    # act_wash (28f): cute rhythmic face-washing wipes
    frames["act_wash"] = {"S": []}
    for i in range(28):
        u = i / 27.0
        dip = math.sin(u * math.pi)
        rub = math.sin(u * 6 * math.pi)
        src = paw_sw if (0.14 < u < 0.86 and rub >= 0) else idle_s
        frames["act_wash"]["S"].append(
            _render(src, sx=1.0 + 0.04 * dip, sy=1.0 - 0.05 * dip + 0.02 * rub, rot_deg=-5.5 * dip + 3.5 * rub, ox_px=-2.0 * dip + 1.8 * rub, clip_name="act_wash")
        )

    # act_knead (28f): alternating cozy kneading taps
    frames["act_knead"] = {"S": []}
    for i in range(28):
        u = i / 27.0
        beat = math.sin(u * 6 * math.pi)
        press = abs(beat)
        frames["act_knead"]["S"].append(
            _render(paw_sw, flip_x=(beat < 0), sx=1.0 + 0.05 * press, sy=1.0 - 0.05 * press, rot_deg=4.5 * beat, ox_px=2.8 * beat, clip_name="act_knead")
        )

    # act_ear_scratch (30f): cute head tilt + rapid ear scratch flutter
    frames["act_ear_scratch"] = {"S": []}
    for i in range(30):
        u = i / 29.0
        env = math.sin(u * math.pi)
        flutter = math.sin(u * 14 * math.pi) * env
        src = stretch_h if 0.15 <= u <= 0.85 else idle_s
        frames["act_ear_scratch"]["S"].append(
            _render(src, sx=1.0 + 0.04 * env, sy=1.0 - 0.05 * env + 0.02 * flutter, rot_deg=11.0 * env + 3.2 * flutter, ox_px=2.5 * env, clip_name="act_ear_scratch")
        )

    # act_peek_bug (28f): curious low crouch + tracking wiggle
    frames["act_peek_bug"] = {"S": []}
    for i in range(28):
        u = i / 27.0
        crouch = math.sin(u * math.pi)
        track = math.sin(u * 4 * math.pi)
        src = walk_sw if 0.18 <= u <= 0.82 else idle_s
        frames["act_peek_bug"]["S"].append(
            _render(src, flip_x=(track > 0.35), sx=1.0 + 0.06 * crouch, sy=1.0 - 0.08 * crouch, rot_deg=6.0 * track * crouch, ox_px=6.5 * track * crouch, clip_name="act_peek_bug")
        )

    # act_pounce (14f x 5 views, NO shadow — runtime adds leap lift, matching PawCursor Bake.cs!)
    frames["act_pounce"] = {}
    for v in CANONICAL_VIEWS_5:
        src = views_map[v]
        dir_sign = -1.0 if v in ("W", "SW", "NW") else 1.0
        seq = []
        for i in range(14):
            u = i / 13.0
            crouch = _window(u, 0.0, 0.15, 0.25, 0.38)
            leap = _window(u, 0.28, 0.48, 0.72, 0.90)
            land = _pulse(u, 0.90, 0.10)
            seq.append(
                _render(
                    src,
                    sx=1.0 + 0.10 * crouch - 0.08 * leap + 0.08 * land,
                    sy=1.0 - 0.11 * crouch + 0.10 * leap - 0.08 * land,
                    rot_deg=(-5.0 * crouch + 9.0 * leap) * dir_sign,
                    ox_px=(5.0 * leap) * dir_sign,
                    grounded=True,
                    add_shadow=False,
                    clip_name="act_pounce",
                )
            )
        frames["act_pounce"][v] = seq

    # act_startle (12f): instant spook hop -> midair stretch -> bouncy settle
    frames["act_startle"] = {"S": []}
    startle_hops = [0.0, 12.0, 20.0, 22.0, 19.0, 13.0, 6.0, 1.0, 0.0, 0.0, 0.0, 0.0]
    for i in range(12):
        hop = startle_hops[i]
        in_air = hop >= 2.0
        src = voice_h if 1 <= i <= 6 else idle_s
        frames["act_startle"]["S"].append(
            _render(
                src,
                sx=0.90 if in_air else (1.09 if i in (0, 8) else 1.0),
                sy=1.12 if in_air else (0.90 if i in (0, 8) else 1.0),
                rot_deg=(-4.0 if i % 2 == 1 else 4.0) if in_air else 0.0,
                hop_px=hop,
                grounded=not in_air,
                clip_name="act_startle",
            )
        )

    return frames


# ---------------------------------------------------------------------------
# Full 20-Bone Canonical Rig + Visual Skeleton Preview (`rig_bones.png`)
# ---------------------------------------------------------------------------


def build_chiikawa_skeleton(cfg: dict[str, Any]) -> list[dict[str, Any]]:
    """Canonical 20-bone Chiikawa skeleton anchored at (96, 163) in 192x192 (PawCursor standard)."""
    ear_y = float(cfg.get("ear_y", 55.0))
    ear_dx = float(cfg.get("ear_dx", 22.0))
    ear_len = float(cfg.get("ear_len", 11.0))
    ear_splay = float(cfg.get("ear_splay", 2.0))
    bx = float(cfg.get("body_dx", 0.0))
    cx = FRAME / 2.0 + bx
    tb_x, tb_y = cfg.get("tail_base_xy", (cx + 20.0, 138.0))
    tt_x, tt_y = cfg.get("tail_tip_xy", (cx + 34.0, 126.0))
    pts: dict[str, tuple[str | None, tuple[float, float]]] = {
        "root": (None, (FRAME / 2.0, float(BASELINE))),
        "pelvis": ("root", (cx, 140.0)),
        "spine": ("pelvis", (cx, 128.0)),
        "chest": ("spine", (cx, 114.0)),
        "neck": ("chest", (cx, 102.0)),
        "head": ("neck", (cx, 84.0)),
        "ear_l_base": ("head", (cx - ear_dx, ear_y + ear_len)),
        "ear_l_tip": ("ear_l_base", (cx - ear_dx - ear_splay, ear_y)),
        "ear_r_base": ("head", (cx + ear_dx, ear_y + ear_len)),
        "ear_r_tip": ("ear_r_base", (cx + ear_dx + ear_splay, ear_y)),
        "arm_l_shoulder": ("chest", (cx - 34.0, 118.0)),
        "arm_l_paw": ("arm_l_shoulder", (cx - 40.0, 134.0)),
        "arm_r_shoulder": ("chest", (cx + 34.0, 118.0)),
        "arm_r_paw": ("arm_r_shoulder", (cx + 40.0, 134.0)),
        "leg_l_hip": ("pelvis", (cx - 16.0, 146.0)),
        "leg_l_foot": ("leg_l_hip", (cx - 18.0, float(BASELINE))),
        "leg_r_hip": ("pelvis", (cx + 16.0, 146.0)),
        "leg_r_foot": ("leg_r_hip", (cx + 18.0, float(BASELINE))),
        "tail_base": ("pelvis", (float(tb_x), float(tb_y))),
        "tail_tip": ("tail_base", (float(tt_x), float(tt_y))),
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
    out: list[dict[str, Any]] = []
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
            norm = math.hypot(dx, dy) or 1.0
            vx, vy = (dx / norm) * 7.0, (dy / norm) * 7.0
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


def build_full_rig_json(sid: str, bones: list[dict[str, Any]]) -> dict[str, Any]:
    springs = [
        {"boneId": "ear_l_base", "stiffness": 220, "damping": 16, "mass": 0.7, "gravityScale": 0.15, "velocityInfluence": 0.22, "minAngleDeg": -24, "maxAngleDeg": 24},
        {"boneId": "ear_r_base", "stiffness": 220, "damping": 16, "mass": 0.7, "gravityScale": 0.15, "velocityInfluence": 0.22, "minAngleDeg": -24, "maxAngleDeg": 24},
        {"boneId": "tail_base", "stiffness": 150, "damping": 11, "mass": 0.85, "gravityScale": 0.22, "velocityInfluence": 0.35, "minAngleDeg": -40, "maxAngleDeg": 40},
        {"boneId": "tail_tip", "stiffness": 120, "damping": 9, "mass": 0.6, "gravityScale": 0.28, "velocityInfluence": 0.42, "minAngleDeg": -50, "maxAngleDeg": 50},
    ]
    expressions = {
        "neutral": {"label": {"vi": "Êm dịu", "en": "Cozy"}, "overlayImage": None, "eyeScaleY": 1.0, "browAngleDeg": 0, "mouthShape": "smile", "blinkEnabled": True, "blushAlpha": 0.35},
        "happy_purr": {"label": {"vi": "Vui vẻ", "en": "Happy"}, "overlayImage": None, "eyeScaleY": 0.22, "browAngleDeg": -4, "mouthShape": "open_happy", "blinkEnabled": False, "blushAlpha": 0.65},
        "puppy_plead": {"label": {"vi": "Long lanh", "en": "Pleading"}, "overlayImage": None, "eyeScaleY": 1.25, "browAngleDeg": -10, "mouthShape": "plead", "blinkEnabled": True, "blushAlpha": 0.40},
        "cheeky": {"label": {"vi": "Lém lỉnh", "en": "Playful"}, "overlayImage": None, "eyeScaleY": 0.92, "browAngleDeg": 8, "mouthShape": "smirk_teeth", "blinkEnabled": True, "blushAlpha": 0.30},
        "chaotic_rage": {"label": {"vi": "Hăng hái", "en": "Fired Up"}, "overlayImage": None, "eyeScaleY": 0.88, "browAngleDeg": 20, "mouthShape": "shout", "blinkEnabled": False, "blushAlpha": 0.20},
        "sleepy": {"label": {"vi": "Lim dim", "en": "Sleepy"}, "overlayImage": None, "eyeScaleY": 0.1, "browAngleDeg": -4, "mouthShape": "sleep", "blinkEnabled": False, "blushAlpha": 0.35},
        "surprised": {"label": {"vi": "Giật mình", "en": "Startled"}, "overlayImage": None, "eyeScaleY": 1.35, "browAngleDeg": -14, "mouthShape": "o_surprise", "blinkEnabled": False, "blushAlpha": 0.15},
        "dizzy": {"label": {"vi": "Chóng mặt", "en": "Dizzy"}, "overlayImage": None, "eyeScaleY": 1.0, "browAngleDeg": 8, "mouthShape": "wobbly", "blinkEnabled": False, "blushAlpha": 0.35},
    }
    rig_parts = [
        {"id": "tail", "boneId": "tail_base", "image": "parts/tail.png", "width": 26, "height": 26, "pivotX": 0.25, "pivotY": 0.75, "offsetX": 2, "offsetY": 0},
        {
            "id": "body",
            "boneId": "spine",
            "image": "parts/body.png",
            "imagesByView": {"S": "parts/body.png", "SW": "parts/body.png", "NW": "parts/body_n.png", "N": "parts/body_n.png"},
            "width": 78,
            "height": 68,
            "pivotX": 0.5,
            "pivotY": 0.72,
            "offsetX": 0,
            "offsetY": 10,
        },
        {"id": "arm_l", "boneId": "arm_l_shoulder", "image": "parts/arm_l.png", "width": 18, "height": 26, "pivotX": 0.5, "pivotY": 0.2, "offsetX": -2, "offsetY": 2},
        {"id": "arm_r", "boneId": "arm_r_shoulder", "image": "parts/arm_r.png", "width": 18, "height": 26, "pivotX": 0.5, "pivotY": 0.2, "offsetX": 2, "offsetY": 2},
        {"id": "ear_l", "boneId": "ear_l_base", "image": "parts/ear_l.png", "width": 20, "height": 22, "pivotX": 0.55, "pivotY": 0.85, "offsetX": 0, "offsetY": 0},
        {"id": "ear_r", "boneId": "ear_r_base", "image": "parts/ear_r.png", "width": 20, "height": 22, "pivotX": 0.45, "pivotY": 0.85, "offsetX": 0, "offsetY": 0},
        {
            "id": "head",
            "boneId": "head",
            "image": "parts/head.png",
            "imagesByView": {"S": "parts/head.png", "SW": "parts/head.png", "NW": "parts/head_n.png", "N": "parts/head_n.png"},
            "width": 98,
            "height": 84,
            "pivotX": 0.5,
            "pivotY": 0.62,
            "offsetX": 0,
            "offsetY": 0,
        },
    ]
    z_order = {
        "S": ["tail", "ear_r", "ear_l", "body", "arm_r", "arm_l", "head"],
        "SW": ["arm_r", "ear_r", "tail", "body", "arm_l", "ear_l", "head"],
        "W": ["ear_r", "tail", "body", "arm_l", "ear_l", "head"],
        "NW": ["body", "head"],
        "N": ["body", "head"],
    }
    animations: dict[str, Any] = {}
    for st in CANONICAL_STATES:
        loop = st in {"idle", "walk", "run", "sit", "loading", "sleep", "drag_toy", "roll"}
        animations[st] = {
            "fps": 60,
            "loop": loop,
            "durationMs": 500 if st in ("walk", "run", "drag_toy") else 860,
            "expression": "happy_purr" if st in ("purr_turn", "roll", "stretch", "voice") else "sleepy" if st in ("sleep", "lie_down") else "dizzy" if st == "spin_fall" else "neutral",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"spine": {"y": 0, "scaleX": 1.0, "scaleY": 1.0}, "tail_base": {"rotationDeg": -8}}},
                {"t": 0.5, "bones": {"spine": {"y": -4 if st in ("walk", "run") else -2, "scaleX": 0.97, "scaleY": 1.04}, "tail_base": {"rotationDeg": 14}}},
                {"t": 1.0, "bones": {"spine": {"y": 0, "scaleX": 1.0, "scaleY": 1.0}, "tail_base": {"rotationDeg": -8}}},
            ],
        }
    return {
        "schemaVersion": "1.0.0",
        "skinId": sid,
        "canvasSize": {"width": FRAME, "height": FRAME, "baselineY": BASELINE},
        "bones": bones,
        "springs": springs,
        "expressions": expressions,
        "parts": rig_parts,
        "zOrderByView": z_order,
        "animations": animations,
    }


def render_rig_bones_preview(idle_frame: np.ndarray, bones: list[dict[str, Any]], out_path: Path) -> Path:
    """Render a crisp 384x384 skeleton preview showing all 20 bones overlaid on the character."""
    scale = 2
    side = FRAME * scale
    bg = Image.new("RGBA", (side, side), (26, 29, 36, 255))
    char_im = Image.fromarray(resize_rgba_premultiplied(idle_frame, (side, side)), mode="RGBA")
    bg.alpha_composite(char_im)
    draw = ImageDraw.Draw(bg)

    # Resolve absolute joint coordinates
    pos: dict[str, tuple[float, float]] = {}
    for b in bones:
        bid = b["id"]
        par = b["parent"]
        px, py = pos[par] if par else (0.0, 0.0)
        pos[bid] = (px + float(b["x"]), py + float(b["y"]))

    # Draw baseline reference
    by = int(round(BASELINE * scale))
    draw.line([(12, by), (side - 12, by)], fill=(148, 163, 184, 140), width=2)

    # Draw bone links & joint circles
    for b in bones:
        bid = b["id"]
        par = b["parent"]
        if par:
            x0, y0 = pos[par][0] * scale, pos[par][1] * scale
            x1, y1 = pos[bid][0] * scale, pos[bid][1] * scale
            rgb = hex_to_rgb(b["colorHex"])
            draw.line([(x0, y0), (x1, y1)], fill=(*rgb, 235), width=4)
    for b in bones:
        x, y = pos[b["id"]][0] * scale, pos[b["id"]][1] * scale
        rgb = hex_to_rgb(b["colorHex"])
        r = 5 if b["id"] == "root" else 4
        draw.ellipse([x - r, y - r, x + r, y + r], fill=(*rgb, 255), outline=(15, 23, 42, 255), width=2)

    out_path.parent.mkdir(parents=True, exist_ok=True)
    bg.convert("RGB").save(out_path, format="PNG")
    return out_path


# ---------------------------------------------------------------------------
# Main Character Builder
# ---------------------------------------------------------------------------


def build_character(sid: str) -> dict[str, Any]:
    t0 = time.time()
    cfg = CHARACTERS[sid]
    skin_dir = REPO_ROOT / "skins" / sid
    atlas_dir = skin_dir / "atlas"
    rig_dir = skin_dir / "rig"
    parts_dir = rig_dir / "parts"
    props_dir = skin_dir / "props"
    sounds_dir = skin_dir / "sounds"
    preview_dir = skin_dir / "preview"
    for d in (atlas_dir, parts_dir, props_dir, sounds_dir, preview_dir):
        d.mkdir(parents=True, exist_ok=True)

    # 1. Extract 4 Nano Banana plates -> 9 modular rig parts + heroes + prop
    parts, heroes = _extract_character_assets(skin_dir)
    inner_hex = cfg["ink"]
    inner_rgb = hex_to_rgb(inner_hex)

    # 2. Generate 12 clean-room WAV cues
    generate_skin_sounds(sid, sounds_dir)

    # 3. Bake all 17 core states + 7 PawCursor autonomous acts
    all_frames = _bake_pawcursor_frames(parts, heroes, inner_hex)
    acts = {k[4:]: v for k, v in all_frames.items() if k.startswith("act_")}
    states = {k: v for k, v in all_frames.items() if not k.startswith("act_")}

    # 4. Pack trimmed atlas.json/.png/.webp + acts.json/.png/.webp (PawCursor trim_pad=6)
    atlas_meta = pack_core_spec_atlas(sid, states, atlas_dir, frame_size=FRAME, baseline_y=BASELINE, trim_pad=6)
    acts_meta = pack_act_atlas(sid, acts, atlas_dir, frame_size=FRAME, baseline_y=BASELINE, pad=6)

    # 5. Props (128px sprite + 48px icon)
    prop_meta = cfg["prop"]
    pfile = prop_meta["file"]
    prop_sprite, prop_icon = _make_prop_sprites(heroes["prop_item"], inner_rgb)
    save_rgba(prop_sprite, props_dir / f"{pfile}.png")
    save_rgba(prop_icon, props_dir / f"{pfile}_icon.png")

    # 6. Full 20-bone + 9-part rig/rig.json + visual skeleton preview
    bones = build_chiikawa_skeleton(cfg)
    rig_doc = build_full_rig_json(sid, bones)
    write_json(rig_dir / "rig.json", rig_doc)
    rig_bones_path = render_rig_bones_preview(states["idle"]["S"][0], bones, preview_dir / "rig_bones.png")

    # 7. Avatar + Manifest (exact PawCursor structure!)
    write_avatar(states["idle"]["S"][0], preview_dir / "avatar.png", size=128)
    m = json.loads((REPO_ROOT / "skins" / "paw-black" / "manifest.json").read_text(encoding="utf-8"))
    for st, a in m["animations"].items():
        dirs = [v for v in CANONICAL_VIEWS_5 if v in states[st]]
        is_dir = len(dirs) > 1
        a.update(mode="sheet", fps=FPS[st], frameCount=len(states[st]["S"]), directional=is_dir, directions=dirs)
        if is_dir:
            a["mirrorMap"] = {dst: src for dst, src in MIRROR_MAP.items() if src in dirs}
        else:
            a.pop("mirrorMap", None)
        if st == "lie_down":
            a["loop"] = False
    m["animations"]["loading"]["effect"] = "sweat"

    clips = {}
    for act_id, views in acts.items():
        secs, sound, effect = PAW_ACTS[act_id]
        n = len(views["S"])
        clips[act_id] = {
            "fps": round(n / secs, 2),
            "loop": act_id == "pet",
            "frameCount": n,
            "directional": len(views) > 1,
            "effect": effect,
            **({"sound": sound} if sound else {}),
        }

    m.update(
        id=sid,
        version="1.0.0",
        author="MyCursorPet (Nano Banana · Fan Tribute)",
        license="MIT",
        tags=cfg["tags"],
        name={"vi": cfg["name"][0], "en": cfg["name"][1]},
        description={"vi": cfg["about"][0], "en": cfg["about"][1]},
        accentColorHex=cfg["accent"],
        companionOffsetPx=dict(DEFAULT_COMPANION_OFFSET_PX),
        hotspotAnchor={"x": 0.5, "y": round(BASELINE / FRAME, 4)},
        outlineTheme={
            "innerHex": inner_hex,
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
        actionLabels={k: {"vi": v, "en": e} for k, (v, e) in {**DEFAULT_LABELS, **cfg["labels"]}.items()},
        speechLines=cfg["speechLines"],
        stateSpeechLines=cfg["stateSpeechLines"],
        soundSynthPreset=cfg["soundPreset"],
        acts={"atlasPath": "atlas/acts.json", "clips": clips},
    )
    write_json(skin_dir / "manifest.json", m)

    # 8. Contact sheet + 4-BG Proof + QC Gates + .petpack + core-spec validate
    contact_path = render_all17_contact_sheet(
        cfg["name"][1], states, preview_dir / "all17_contact_sheet.png", inner_hex=inner_hex, frame_size=FRAME, baseline_y=BASELINE
    )
    qc_samples_dir = preview_dir / "qc_samples"
    qc_samples_dir.mkdir(parents=True, exist_ok=True)
    proof_items = [
        ("idle_S", states["idle"]["S"][0], True),
        ("walk_W", states["walk"]["W"][2], True),
        ("walk_N", states["walk"]["N"][2], True),
        ("left_paw", states["left_paw"]["S"][5], True),
        ("both_paws", states["both_paws"]["S"][7], True),
        ("loading", states["loading"]["S"][5], True),
    ]
    proof_inputs: list[tuple[str, str | Path, bool]] = []
    for lbl, arr, gnd in proof_items:
        p = save_rgba(arr, qc_samples_dir / f"{lbl}.png")
        proof_inputs.append((lbl, p, gnd))
    proof_inputs.append((pfile, props_dir / f"{pfile}.png", False))
    proof_path = render_four_bg_proof(
        proof_inputs,
        preview_dir / "qc_4bg.png",
        title=f"{cfg['name'][1]} — 4-Background Proof (PawCursor Standard 192x192 · baselineY=163)",
        parts_strip=[(p.stem, p) for p in sorted(parts_dir.glob("*.png"))],
        parts_strip_title=f"{cfg['name'][1]} Modular Rig Parts (9 Nano Banana parts -> 20 bones)",
    )

    # Hard QC Enforcement (matching PawCursor's exact gates!)
    asset_audit = audit_skin_assets(skin_dir)
    if not asset_audit["passed"]:
        raise RuntimeError(f"{sid}: audit_skin_assets failed: {asset_audit['failures']}")

    paw_qc = inspect_paw_and_baseline(skin_dir=skin_dir, max_baseline_drift_px=2)
    if not paw_qc["passed"]:
        raise RuntimeError(f"{sid}: inspect_paw_and_baseline failed: {paw_qc}")

    contrast = _measure_perimeter_contrast(states["idle"]["S"][0])
    if any(v < 55.0 for v in contrast.values()) or contrast.get("#FFFFFF", 0.0) < 230.0 or contrast.get("#000000", 0.0) < 230.0:
        raise RuntimeError(f"{sid}: 4-BG contrast gate failed: {contrast}")

    for name, web in ((f"{sid}.petpack", False), (f"{sid}-web.petpack", True)):
        create_petpack_zip(skin_dir, preview_dir / name, web_only=web)

    val = subprocess.run(
        ["node", str(REPO_ROOT / "packages" / "core-spec" / "validate.mjs"), "--skin", str(skin_dir)],
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
    )
    if val.returncode != 0:
        raise RuntimeError(f"{sid}: validate.mjs failed:\n{(val.stdout + val.stderr).strip()[-2500:]}")

    summary = {
        "id": sid,
        "atlas": atlas_meta,
        "acts": acts_meta,
        "paw_qc": paw_qc,
        "contrast_4bg": contrast,
        "rig_bones": str(rig_bones_path.relative_to(REPO_ROOT).as_posix()),
        "contact_sheet": str(contact_path.relative_to(REPO_ROOT).as_posix()),
        "qc_4bg": str(proof_path.relative_to(REPO_ROOT).as_posix()),
        "elapsed_s": round(time.time() - t0, 1),
    }
    write_json(preview_dir / "qc_report.json", summary)
    print(
        f"[OK] {sid:10s} | atlas={atlas_meta['atlasWidth']}x{atlas_meta['atlasHeight']} ({atlas_meta['totalFrames']}f) "
        f"| acts={acts_meta['totalFrames']}f | drift={paw_qc['baseline_drift_px']:+d}px "
        f"| L={paw_qc['left_paw_dx']} R={paw_qc['right_paw_dx']} B={paw_qc['both_paws_dx']} "
        f"LR={paw_qc['left_vs_right_diff']} BD={paw_qc['both_paws_distinct_diff']} "
        f"| 4bg_W={contrast['#FFFFFF']} 4bg_B={contrast['#000000']} | {summary['elapsed_s']}s",
        flush=True,
    )
    return summary


def refresh_rig_only(sid: str) -> None:
    cfg = CHARACTERS[sid]
    skin_dir = REPO_ROOT / "skins" / sid
    rig_dir = skin_dir / "rig"
    preview_dir = skin_dir / "preview"
    idle_path = preview_dir / "qc_samples" / "idle_S.png"
    idle_frame = load_rgba(idle_path)
    bones = build_chiikawa_skeleton(cfg)
    write_json(rig_dir / "rig.json", build_full_rig_json(sid, bones))
    render_rig_bones_preview(idle_frame, bones, preview_dir / "rig_bones.png")
    for name, web in ((f"{sid}.petpack", False), (f"{sid}-web.petpack", True)):
        create_petpack_zip(skin_dir, preview_dir / name, web_only=web)
    val = subprocess.run(
        ["node", str(REPO_ROOT / "packages" / "core-spec" / "validate.mjs"), "--skin", str(skin_dir)],
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
    )
    if val.returncode != 0:
        raise RuntimeError(f"{sid}: validate.mjs failed:\n{(val.stdout + val.stderr).strip()[-2500:]}")
    print(f"[RIG OK] {sid}", flush=True)


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--rig-only", action="store_true", help="Refresh rig.json, rig_bones.png, .petpack and validate only.")
    ap.add_argument("skins", nargs="*", choices=[*CHARACTERS, []])
    args = ap.parse_args()
    targets = args.skins or list(CHARACTERS)
    for sid in targets:
        if args.rig_only:
            refresh_rig_only(sid)
        else:
            build_character(sid)
    return 0


if __name__ == "__main__":
    sys.exit(main())
