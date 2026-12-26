"""Build complete, core-spec-validated secondary skin pack: Mochi Cat (skins/mochi-cat/).

Uses Nano Banana 3 plates:
- parts_sheet.jpg (7 modular calico cat parts)
- hero_sheet.jpg (2x2: idle_sit, sleep_curled, paw_swipe, roll_ball)
- dir_actions_sheet.jpg (2x2: dir_n genuine back view, dir_w genuine side walk, stretch_cat, voice_meow)
- yarn_prop.jpg (mint-teal yarn ball on #6A32FF royal violet)

Fixes every QA Round 1 item (U7, R5, R6, R7):
- True 8-direction turnaround (S/SW/W/NW/N + SE/E/NE mirror) with genuine back (N/NW) and side (W/E) views!
- Distinct cat bow stretch, open-mouth MEOW voice, dizzy paws-up spin_fall (not sleeping!),
  overhead yarn-juggle loading (distinct from ground-chase drag_toy!), and 360-deg purr_turn!
- Clean repo-relative paths in qc_report.json + both full .petpack and lightweight web-only .petpack!
"""

from __future__ import annotations

import json
import math
import subprocess
import sys
from pathlib import Path
from typing import Any

import cv2
import numpy as np
from PIL import Image, ImageDraw

_THIS_DIR = Path(__file__).resolve().parent
if str(_THIS_DIR) not in sys.path:
    sys.path.insert(0, str(_THIS_DIR))

from postprocess import (
    ALPHA_CUTOFF_DEFAULT,
    DEFAULT_SHADOW_RGBA,
    ProcessConfig,
    _alpha_over,
    _tight_crop_rgba,
    apply_sticker_outline_and_shadow,
    clean_alpha_threshold,
    load_rgba,
    process_sprite,
    remove_background,
    render_four_bg_proof,
    resize_rgba_premultiplied,
    save_rgba,
)
from qc_check import audit_skin_assets, inspect_paw_and_baseline, inspect_sprite
from skin_builder import (
    CANONICAL_STATES,
    CANONICAL_VIEWS_5,
    DEFAULT_COMPANION_OFFSET_PX,
    MIRROR_MAP,
    bake_canonical_acts,
    compose_rig_frame,
    create_petpack_zip,
    extract_n_parts,
    make_square_avatar,
    pack_acts_for_skin,
    pack_core_spec_atlas,
    render_all17_contact_sheet,
    slice_grid_sheet,
    warp_and_ground_sprite,
)
from sound_synth import generate_skin_sounds

REPO_ROOT = _THIS_DIR.parent.parent
SKIN_DIR = REPO_ROOT / "skins" / "mochi-cat"
RAW_DIR = SKIN_DIR / "raw"
RIG_DIR = SKIN_DIR / "rig"
PARTS_DIR = RIG_DIR / "parts"
PROPS_DIR = SKIN_DIR / "props"
ATLAS_DIR = SKIN_DIR / "atlas"
SOUNDS_DIR = SKIN_DIR / "sounds"
PREVIEW_DIR = SKIN_DIR / "preview"
HERO_DIR = SKIN_DIR / "processed" / "heroes"

INNER_HEX = "#3B2F2F"
OUTER_HEX = "#FFFFFF"


def _sanitize_chroma_spill(rgba: np.ndarray) -> np.ndarray:
    """Neutralize any stray edge chroma-violet/magenta or green overshoot pixels cleanly."""
    out = rgba.copy()
    alpha = out[..., 3]
    fg = (alpha >= ALPHA_CUTOFF_DEFAULT).astype(np.uint8)
    if not np.any(fg):
        return out
    rgb = out[..., :3].astype(np.int32)
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    dist_in = cv2.distanceTransform(fg, cv2.DIST_L2, 5)
    edge = (fg > 0) & (dist_in <= 6.0)
    # Catch residual magenta/violet decontamination overshoot (e.g. G crushed near 0 while B/R stay high)
    bad_violet = edge & ((b - g) > 55) & ((r - g) > 20) & (b > 120)
    bad_green = edge & ((g - np.maximum(r, b)) > 48) & (g > 120)
    bad = bad_violet | bad_green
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
        mid = np.round((r[bad] + b[bad]) * 0.5).astype(np.uint8)
        out[bad, 1] = mid
    return out


def _harmonize_loading_yarn_to_mint(loading_rgba: np.ndarray, yarn_prop_rgba: np.ndarray) -> np.ndarray:
    """Harmonize the floating blue yarn ball in loading_juggle to match yarn_prop's mint-teal palette."""
    out = loading_rgba.copy()
    ya = yarn_prop_rgba[..., 3] >= 200
    if not np.any(ya):
        return out
    yhsv = cv2.cvtColor(yarn_prop_rgba[ya, :3].reshape(-1, 1, 3), cv2.COLOR_RGB2HSV).reshape(-1, 3)
    ysat = yhsv[:, 1] >= 40
    target_h = float(np.median(yhsv[ysat, 0])) if np.any(ysat) else 89.0

    hsv = cv2.cvtColor(out[..., :3], cv2.COLOR_RGB2HSV).astype(np.float32)
    # Calico cat has only warm cream/orange/brown/pink tones; blue/cyan pixels belong strictly to the yarn ball
    yarn_mask = (out[..., 3] >= ALPHA_CUTOFF_DEFAULT) & (hsv[..., 0] >= 88.0) & (hsv[..., 0] <= 135.0) & (hsv[..., 1] >= 25.0)
    if not np.any(yarn_mask):
        return out

    src_h = float(np.median(hsv[yarn_mask, 0]))
    delta_h = target_h - src_h
    hsv[..., 0] = np.where(yarn_mask, np.clip(hsv[..., 0] + delta_h, 0.0, 179.0), hsv[..., 0])
    hsv[..., 1] = np.where(yarn_mask, np.clip(hsv[..., 1] * 0.96, 0.0, 255.0), hsv[..., 1])
    hsv[..., 2] = np.where(yarn_mask, np.clip(hsv[..., 2] * 1.03, 0.0, 255.0), hsv[..., 2])
    out[..., :3] = cv2.cvtColor(np.round(hsv).astype(np.uint8), cv2.COLOR_HSV2RGB)
    return out


def _compose_both_paws_pose(
    parts: dict[str, np.ndarray],
    *,
    phase: str,
) -> np.ndarray:
    """Compose a genuine symmetrical double-paw wind-up, slam, or rebound pose from Mochi Cat parts."""
    if phase == "windup":
        z_order = ["tail", "ear_l", "ear_r", "arm_l", "arm_r", "body", "head"]
        tf = {
            "tail": (180, 178, 0.54, 0.54, -14.0),
            "ear_l": (99, 75, 0.39, 0.39, 6.0),
            "ear_r": (157, 75, 0.39, 0.39, -6.0),
            "arm_l": (80, 134, 0.45, 0.46, -122.0),
            "arm_r": (176, 134, 0.45, 0.46, 116.0),
            "body": (128, 178, 0.62, 0.68, 0.0),
            "head": (128, 108, 0.72, 0.72, 0.0),
        }
    elif phase == "slam":
        z_order = ["tail", "ear_l", "ear_r", "body", "arm_l", "arm_r", "head"]
        tf = {
            "tail": (182, 186, 0.54, 0.54, 12.0),
            "ear_l": (97, 86, 0.39, 0.39, 10.0),
            "ear_r": (159, 86, 0.39, 0.39, -10.0),
            "body": (128, 186, 0.70, 0.60, 0.0),
            "arm_l": (92, 176, 0.45, 0.49, -24.0),
            "arm_r": (164, 176, 0.45, 0.49, 24.0),
            "head": (128, 118, 0.75, 0.69, 0.0),
        }
    elif phase == "slam_hold":
        z_order = ["tail", "ear_l", "ear_r", "body", "arm_l", "arm_r", "head"]
        tf = {
            "tail": (184, 189, 0.54, 0.54, 15.0),
            "ear_l": (96, 88, 0.39, 0.39, 13.0),
            "ear_r": (160, 88, 0.39, 0.39, -13.0),
            "body": (128, 188, 0.73, 0.57, 0.0),
            "arm_l": (89, 177, 0.46, 0.50, -30.0),
            "arm_r": (167, 177, 0.46, 0.50, 30.0),
            "head": (128, 121, 0.77, 0.66, 0.0),
        }
    else:  # rebound
        z_order = ["tail", "ear_l", "ear_r", "body", "arm_l", "arm_r", "head"]
        tf = {
            "tail": (180, 182, 0.54, 0.54, -4.0),
            "ear_l": (98, 79, 0.39, 0.39, 4.0),
            "ear_r": (158, 79, 0.39, 0.39, -4.0),
            "body": (128, 182, 0.65, 0.64, 0.0),
            "arm_l": (97, 174, 0.43, 0.47, -10.0),
            "arm_r": (159, 174, 0.43, 0.47, 10.0),
            "head": (128, 112, 0.73, 0.71, 0.0),
        }
    return _sanitize_chroma_spill(
        compose_rig_frame(
            parts,
            z_order,
            tf,
            inner_hex=INNER_HEX,
            inner_px=0.9,
            outer_hex=OUTER_HEX,
            outer_px=3.4,
        )
    )


def _overlay_prop(
    base_rgba: np.ndarray,
    prop_rgba: np.ndarray,
    center_xy: tuple[float, float],
    target_px: float,
    angle_deg: float = 0.0,
    prop_in_front: bool = True,
) -> np.ndarray:
    """Composite a scaled/rotated prop cleanly onto a keyed character frame BEFORE sticker outline."""
    cropped_b, _ = _tight_crop_rgba(base_rgba, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
    ch, cw = cropped_b.shape[:2]
    canvas = np.zeros((256, 256, 4), dtype=np.float32)

    # Fit base character nicely to center
    sc = min(172.0 / max(cw, 1), 172.0 / max(ch, 1))
    nw, nh = max(4, int(round(cw * sc))), max(4, int(round(ch * sc)))
    base_r = resize_rgba_premultiplied(cropped_b, (nw, nh))
    bx0 = (256 - nw) // 2
    by0 = 216 - nh
    bx0 = max(8, min(248 - nw, bx0))
    by0 = max(28, min(220 - nh, by0))
    base_layer = np.zeros((256, 256, 4), dtype=np.float32)
    base_layer[by0 : by0 + nh, bx0 : bx0 + nw] = base_r.astype(np.float32)

    # Prepare prop
    cp, _ = _tight_crop_rgba(prop_rgba, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
    psc = target_px / max(cp.shape[0], cp.shape[1], 1)
    pw, ph = max(4, int(round(cp.shape[1] * psc))), max(4, int(round(cp.shape[0] * psc)))
    pr = resize_rgba_premultiplied(cp, (pw, ph))
    if abs(angle_deg) > 0.2:
        pr = np.array(Image.fromarray(pr, mode="RGBA").rotate(angle_deg, resample=Image.Resampling.BICUBIC, expand=True), dtype=np.uint8)
        ph, pw = pr.shape[:2]

    px0 = int(round(center_xy[0] - pw / 2.0))
    py0 = int(round(center_xy[1] - ph / 2.0))
    sx0, sy0 = max(0, -px0), max(0, -py0)
    dx0, dy0 = max(0, px0), max(0, py0)
    copy_w = min(pw - sx0, 256 - dx0)
    copy_h = min(ph - sy0, 256 - dy0)
    prop_layer = np.zeros((256, 256, 4), dtype=np.float32)
    if copy_w > 0 and copy_h > 0:
        prop_layer[dy0 : dy0 + copy_h, dx0 : dx0 + copy_w] = pr[sy0 : sy0 + copy_h, sx0 : sx0 + copy_w].astype(np.float32)

    if prop_in_front:
        canvas = _alpha_over(base_layer, prop_layer)
    else:
        canvas = _alpha_over(prop_layer, base_layer)

    out = np.round(np.clip(canvas, 0, 255)).astype(np.uint8)
    return clean_alpha_threshold(out, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)


def _add_dizzy_spiral_eyes(cat_rgba: np.ndarray) -> np.ndarray:
    """Enhance upside-down roll_ball cat into an unmistakably dizzy spiral-eye spin_fall pose!"""
    pil = Image.fromarray(cat_rgba.copy(), mode="RGBA")
    draw = ImageDraw.Draw(pil, "RGBA")
    # Locate bright face region on the right half of roll_ball (head is tilted right-up)
    # Draw two crisp comic dizzy swirl icons near the closed eyes so it reads as dizzy even at 48-64px
    ys, xs = np.where(cat_rgba[..., 3] > 200)
    if ys.size == 0:
        return cat_rgba
    x0, x1 = int(xs.min()), int(xs.max())
    y0, y1 = int(ys.min()), int(ys.max())
    w, h = x1 - x0, y1 - y0
    # Two swirl rings over head eye positions on roll_ball (roughly right-upper quadrant)
    for (fx, fy) in ((0.64, 0.44), (0.80, 0.52)):
        cx = int(x0 + w * fx)
        cy = int(y0 + h * fy)
        r_outer = max(6, int(w * 0.055))
        draw.ellipse([cx - r_outer, cy - r_outer, cx + r_outer, cy + r_outer], fill=(255, 252, 245, 245), outline=(59, 47, 47, 255), width=2)
        r_mid = max(3, int(r_outer * 0.55))
        draw.arc([cx - r_mid, cy - r_mid, cx + r_mid, cy + r_mid], start=20, end=310, fill=(59, 47, 47, 255), width=2)
        draw.ellipse([cx - 1, cy - 1, cx + 1, cy + 1], fill=(59, 47, 47, 255))
    return np.array(pil, dtype=np.uint8)


def _split_back_head_body(dir_n_rgba: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Derive clean back-of-head & back-body sprites from Nano Banana dir_n for Rig25D back view."""
    cropped, _ = _tight_crop_rgba(dir_n_rgba, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
    h, w = cropped.shape[:2]
    split_y = int(h * 0.54)
    head_crop = cropped[: min(h, split_y + 6), :].copy()
    body_crop = cropped[max(0, split_y - 10) :, :].copy()

    def _fit(arr: np.ndarray, size: int = 192) -> np.ndarray:
        c, _ = _tight_crop_rgba(arr, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
        ch, cw = c.shape[:2]
        sc = min((size - 28) / max(cw, 1), (size - 28) / max(ch, 1))
        nw, nh = max(4, int(round(cw * sc))), max(4, int(round(ch * sc)))
        r = resize_rgba_premultiplied(c, (nw, nh))
        out = np.zeros((size, size, 4), dtype=np.uint8)
        out[(size - nh) // 2 : (size - nh) // 2 + nh, (size - nw) // 2 : (size - nw) // 2 + nw] = r
        return clean_alpha_threshold(out, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)

    return _fit(head_crop), _fit(body_crop)


def _extract_mochi_assets() -> tuple[dict[str, np.ndarray], dict[str, np.ndarray]]:
    PARTS_DIR.mkdir(parents=True, exist_ok=True)
    HERO_DIR.mkdir(parents=True, exist_ok=True)
    PROPS_DIR.mkdir(parents=True, exist_ok=True)
    PREVIEW_DIR.mkdir(parents=True, exist_ok=True)

    # 7 modular parts from mochi_cat_parts_sheet.jpg
    part_paths = extract_n_parts(
        RAW_DIR / "parts_sheet.jpg",
        ["head", "ear_l", "ear_r", "body", "arm_l", "arm_r", "tail"],
        PARTS_DIR,
    )
    parts: dict[str, np.ndarray] = {k: load_rgba(p) for k, p in part_paths.items()}

    # Hero 2x2 sheet (idle_sit, sleep_curled, paw_swipe, roll_ball)
    heroes: dict[str, np.ndarray] = {}
    if (RAW_DIR / "hero_sheet.jpg").is_file():
        h_paths = extract_n_parts(
            RAW_DIR / "hero_sheet.jpg",
            ["idle_sit", "sleep_curled", "paw_swipe", "roll_ball"],
            HERO_DIR,
            part_canvas=256,
        )
        for k, p in h_paths.items():
            heroes[k] = load_rgba(p)

    # NEW v3 directional + actions 2x2 sheet (dir_n, dir_w, stretch_cat, voice_meow)
    if (RAW_DIR / "dir_actions_sheet.jpg").is_file():
        d_paths = extract_n_parts(
            RAW_DIR / "dir_actions_sheet.jpg",
            ["dir_n", "dir_w", "stretch_cat", "voice_meow"],
            HERO_DIR,
            part_canvas=256,
        )
        for k, p in d_paths.items():
            heroes[k] = load_rgba(p)

        # Also extract clean back-of-head & back-body parts for rig.json N/NW views!
        head_n, body_n = _split_back_head_body(heroes["dir_n"])
        save_rgba(head_n, PARTS_DIR / "head_n.png")
        save_rgba(body_n, PARTS_DIR / "body_n.png")
        parts["head_n"] = head_n
        parts["body_n"] = body_n

    # NEW v4 spin_dizzy / spin_fall_flat / loading_juggle / dir_nw 2x2 sheet
    # IMPORTANT: use slice_grid_sheet(2, 2) so the floating blue yarn ball in cell (1,0)
    # stays bundled with loading_juggle instead of splitting into a 5th component!
    if (RAW_DIR / "spin_juggle_nw_sheet.jpg").is_file():
        s_paths = slice_grid_sheet(
            RAW_DIR / "spin_juggle_nw_sheet.jpg",
            rows=2,
            cols=2,
            names=["spin_dizzy", "spin_fall_flat", "loading_juggle", "dir_nw"],
            output_dir=HERO_DIR,
            canvas_size=256,
        )
        for k, p in s_paths.items():
            heroes[k] = load_rgba(p)

    # NEW v5 articulated locomotion sheets (genuine 4-beat standing quadruped walk & rotary feline gallop!)
    if (RAW_DIR / "mochi_walk_SW_4f.jpg").is_file():
        wsw_paths = slice_grid_sheet(
            RAW_DIR / "mochi_walk_SW_4f.jpg",
            rows=2,
            cols=2,
            names=["walk_sw_0", "walk_sw_1", "walk_sw_2", "walk_sw_3"],
            output_dir=HERO_DIR,
            canvas_size=256,
        )
        for k, p in wsw_paths.items():
            heroes[k] = load_rgba(p)

    if (RAW_DIR / "mochi_walk_S_NW_N_4f.jpg").is_file():
        wsn_paths = slice_grid_sheet(
            RAW_DIR / "mochi_walk_S_NW_N_4f.jpg",
            rows=2,
            cols=2,
            names=["walk_s_l", "walk_s_r", "walk_nw_b", "walk_n_r"],
            output_dir=HERO_DIR,
            canvas_size=256,
        )
        for k, p in wsn_paths.items():
            heroes[k] = load_rgba(p)

    if (RAW_DIR / "mochi_run_W_SW_4f.jpg").is_file():
        rws_paths = slice_grid_sheet(
            RAW_DIR / "mochi_run_W_SW_4f.jpg",
            rows=2,
            cols=2,
            names=["run_w_coil", "run_w_leap", "run_sw_coil", "run_sw_leap"],
            output_dir=HERO_DIR,
            canvas_size=256,
        )
        for k, p in rws_paths.items():
            heroes[k] = load_rgba(p)

    # Mint yarn ball prop (on royal violet #6A32FF!)
    if (RAW_DIR / "yarn_prop.jpg").is_file():
        process_sprite(
            RAW_DIR / "yarn_prop.jpg",
            PROPS_DIR / "yarn.png",
            ProcessConfig(
                canvas_size=256,
                chroma_mode="violet",
                anchor_mode="center",
                add_shadow=False,
                inner_hex=INNER_HEX,
                inner_px=1.0,
                outer_hex=OUTER_HEX,
                outer_px=3.2,
            ),
        )
        yarn_raw, _ = remove_background(
            load_rgba(RAW_DIR / "yarn_prop.jpg"),
            mode="violet",
            protect_white=True,
            alpha_cutoff=ALPHA_CUTOFF_DEFAULT,
        )
        heroes["yarn_prop"] = yarn_raw
    else:
        save_rgba(parts["tail"], PROPS_DIR / "yarn.png")
        heroes["yarn_prop"] = parts["tail"]

    yarn_256 = load_rgba(PROPS_DIR / "yarn.png")
    yarn_64 = clean_alpha_threshold(
        resize_rgba_premultiplied(yarn_256, (64, 64)),
        alpha_cutoff=ALPHA_CUTOFF_DEFAULT,
        keep_multi=True,
    )
    save_rgba(yarn_64, PROPS_DIR / "yarn_icon.png")

    # Harmonize loading_juggle yarn ball from blue -> mint-teal matching yarn_prop, and scrub any edge spill
    if "loading_juggle" in heroes and "yarn_prop" in heroes:
        heroes["loading_juggle"] = _harmonize_loading_yarn_to_mint(heroes["loading_juggle"], heroes["yarn_prop"])
        save_rgba(heroes["loading_juggle"], HERO_DIR / "loading_juggle.png")

    for k in list(parts.keys()):
        parts[k] = _sanitize_chroma_spill(parts[k])
        save_rgba(parts[k], PARTS_DIR / f"{k}.png")
    for k in list(heroes.keys()):
        heroes[k] = _sanitize_chroma_spill(heroes[k])
        if k != "yarn_prop":
            save_rgba(heroes[k], HERO_DIR / f"{k}.png")

    if "idle_sit" in heroes:
        make_square_avatar(heroes["idle_sit"], PREVIEW_DIR / "avatar.png", size=128)
    else:
        make_square_avatar(parts["head"], PREVIEW_DIR / "avatar.png", size=128)

    return parts, heroes


def _render_mochi_directional(
    parts: dict[str, np.ndarray],
    heroes: dict[str, np.ndarray],
    view: str,
    *,
    sx: float = 1.0,
    sy: float = 1.0,
    rot: float = 0.0,
    offset_x: float = 0.0,
    prop_rgba: np.ndarray | None = None,
    prop_xy: tuple[float, float] | None = None,
    prop_px: float = 60.0,
    prop_angle: float = 0.0,
) -> np.ndarray:
    """Render genuine directional Mochi Cat using real Nano Banana 3 turnaround art:
    - S:  idle_sit (front smiling calico kitty)
    - SW: paw_swipe (front-left 3/4 trotting kitty facing left!)
    - W:  dir_w (pure side walking profile facing left!)
    - NW: dir_n tilted/angled slightly left (back-left 3/4, ZERO eyes staring at camera!)
    - N:  dir_n (pure back view showing spotted back & upright tail, ZERO face!)
    """
    if view == "S":
        src = heroes["idle_sit"]
        h_ratio = 0.76
    elif view == "SW":
        src = heroes["paw_swipe"]
        h_ratio = 0.74
    elif view == "W":
        src = heroes.get("dir_w", heroes["paw_swipe"])
        h_ratio = 0.73
    elif view == "NW":
        # Genuine back-left 3/4 walking away view (Nano Banana 3 dir_nw!)
        src = heroes.get("dir_nw", heroes.get("dir_n", heroes["idle_sit"]))
        h_ratio = 0.74
    else:  # N
        src = heroes.get("dir_n", heroes["idle_sit"])
        h_ratio = 0.76

    if prop_rgba is not None and prop_xy is not None:
        src = _overlay_prop(src, prop_rgba, prop_xy, target_px=prop_px, angle_deg=prop_angle, prop_in_front=(view in ("S", "SW", "W")))

    return _sanitize_chroma_spill(
        warp_and_ground_sprite(
            src,
            scale_x=sx,
            scale_y=sy,
            rotate_deg=rot,
            offset_x=offset_x,
            inner_hex=INNER_HEX,
            inner_px=0.9,
            outer_hex=OUTER_HEX,
            outer_px=3.4,
            target_h_ratio=h_ratio,
            target_w_ratio=0.80,
        )
    )


def _mask_ellipse_rgba(
    src: np.ndarray,
    cx: float,
    cy: float,
    rx: float,
    ry: float,
    *,
    feather: float = 0.14,
) -> np.ndarray:
    h, w = src.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    d = np.sqrt(((xx - cx) / max(rx, 1.0)) ** 2 + ((yy - cy) / max(ry, 1.0)) ** 2)
    m = np.clip((1.0 - d) / max(feather, 1e-3), 0.0, 1.0)
    out = src.copy()
    out[..., 3] = np.round(out[..., 3].astype(np.float32) * m).astype(np.uint8)
    return clean_alpha_threshold(out, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)


def _draw_part_pivot(
    canvas: np.ndarray,
    src_rgba: np.ndarray,
    *,
    pivot_norm: tuple[float, float],
    world_xy: tuple[float, float],
    target_w: float,
    target_h: float,
    angle_deg: float = 0.0,
    flip_x: bool = False,
    shade_mult: float = 1.0,
    alpha_mult: float = 1.0,
) -> np.ndarray:
    """Sub-pixel accurate premultiplied affine composite around an exact joint pivot."""
    if alpha_mult <= 1e-3:
        return canvas
    arr = src_rgba
    if flip_x:
        arr = np.ascontiguousarray(arr[:, ::-1, :])
    cropped, _ = _tight_crop_rgba(arr, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
    if cropped.shape[0] < 2 or cropped.shape[1] < 2:
        return canvas

    nw = max(3, int(round(target_w)))
    nh = max(3, int(round(target_h)))
    scaled = resize_rgba_premultiplied(cropped, (nw, nh))
    if abs(shade_mult - 1.0) > 1e-3 or alpha_mult < 0.999:
        sf = scaled.astype(np.float32)
        if abs(shade_mult - 1.0) > 1e-3:
            sf[..., :3] = np.clip(sf[..., :3] * shade_mult, 0.0, 255.0)
        if alpha_mult < 0.999:
            sf[..., 3] = np.clip(sf[..., 3] * alpha_mult, 0.0, 255.0)
        scaled = np.round(sf).astype(np.uint8)

    px_n, py_n = pivot_norm
    if flip_x:
        px_n = 1.0 - px_n
    px = px_n * nw
    py = py_n * nh

    ch, cw = canvas.shape[:2]
    mat = cv2.getRotationMatrix2D((px, py), angle_deg, 1.0)
    mat[0, 2] += world_xy[0] - px
    mat[1, 2] += world_xy[1] - py

    sf = scaled.astype(np.float32)
    a = sf[..., 3:4] / 255.0
    pre = np.concatenate([sf[..., :3] * a, sf[..., 3:4]], axis=2)
    warped = cv2.warpAffine(
        pre,
        mat,
        (cw, ch),
        flags=cv2.INTER_CUBIC,
        borderMode=cv2.BORDER_CONSTANT,
        borderValue=(0.0, 0.0, 0.0, 0.0),
    )
    wa = np.clip(warped[..., 3:4] / 255.0, 0.0, 1.0)
    wrgb = np.where(wa > 1e-4, np.clip(warped[..., :3] / np.maximum(wa, 1e-4), 0.0, 255.0), 0.0)
    layer = np.concatenate([wrgb, np.clip(warped[..., 3:4], 0.0, 255.0)], axis=2)
    return _alpha_over(canvas, layer)


def _draw_pinned_shadow(
    canvas_size: int,
    cx: float,
    baseline_y: int,
    span_w: float,
    *,
    hop_y: float = 0.0,
    shadow_scale: float = 1.0,
) -> np.ndarray:
    out = np.zeros((canvas_size, canvas_size, 4), dtype=np.float32)
    air_shrink = max(0.62, 1.0 - 0.009 * max(0.0, hop_y)) * shadow_scale
    air_alpha = max(0.50, 1.0 - 0.013 * max(0.0, hop_y))
    rx = max(20.0, min(canvas_size * 0.34, span_w * 0.48 * air_shrink))
    ry = max(6.0, min(14.0, rx * 0.24))
    cy = min(float(baseline_y) - 1.5, canvas_size - ry - 6.0)
    yy, xx = np.mgrid[0:canvas_size, 0:canvas_size].astype(np.float32)
    ell = np.sqrt(((xx - cx) / rx) ** 2 + ((yy - cy) / ry) ** 2)
    a = np.where(
        ell < 1.0,
        0.5 * (1.0 + np.cos(math.pi * np.clip(ell, 0.0, 1.0))) * (DEFAULT_SHADOW_RGBA[3] * air_alpha),
        0.0,
    )
    out[..., 0] = DEFAULT_SHADOW_RGBA[0]
    out[..., 1] = DEFAULT_SHADOW_RGBA[1]
    out[..., 2] = DEFAULT_SHADOW_RGBA[2]
    out[..., 3] = a
    return out


def _finish_mochi_frame(
    assembled_float: np.ndarray,
    *,
    canvas_size: int = 256,
    baseline_y: int = 224,
    hop_y: float = 0.0,
    grounded: bool = True,
    add_shadow: bool = True,
    shadow_scale: float = 1.0,
) -> np.ndarray:
    """Safely fit assembled Mochi Cat RGBA inside margins, wrap in unified dual sticker + pinned shadow."""
    inner_px = 0.9
    outer_px = 3.4
    raw = np.round(np.clip(assembled_float, 0.0, 255.0)).astype(np.uint8)
    raw = clean_alpha_threshold(raw, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)
    ys, xs = np.where(raw[..., 3] >= ALPHA_CUTOFF_DEFAULT)
    if ys.size == 0:
        return np.zeros((canvas_size, canvas_size, 4), dtype=np.uint8)

    stroke_pad = math.ceil(inner_px + outer_px) + 2
    safe = 8
    min_x, max_x = int(xs.min()), int(xs.max())
    min_y, max_y = int(ys.min()), int(ys.max())
    cur_w = max_x - min_x + 1
    cur_h = max_y - min_y + 1
    max_w = canvas_size - 2 * (safe + stroke_pad)
    max_h = baseline_y - stroke_pad - (safe + stroke_pad)

    eff_hop = 0.0 if grounded else max(0.0, hop_y)
    if cur_w > max_w or cur_h > max_h:
        sc = min(max_w / max(cur_w, 1), max_h / max(cur_h, 1))
        crop = raw[min_y : max_y + 1, min_x : max_x + 1]
        nw = max(4, int(round(cur_w * sc)))
        nh = max(4, int(round(cur_h * sc)))
        scaled = resize_rgba_premultiplied(crop, (nw, nh))
        cx = 0.5 * (min_x + max_x)
        x0 = int(round(cx - nw / 2.0))
        x0 = max(safe + stroke_pad, min(canvas_size - safe - stroke_pad - nw, x0))
        target_bot = int(round(baseline_y - round(inner_px + outer_px) - eff_hop))
        y0 = max(safe + stroke_pad, target_bot - nh + 1)
        placed = np.zeros((canvas_size, canvas_size, 4), dtype=np.uint8)
        placed[y0 : y0 + nh, x0 : x0 + nw] = scaled
    else:
        shift_x = 0
        if min_x < safe + stroke_pad:
            shift_x = (safe + stroke_pad) - min_x
        elif max_x > canvas_size - safe - stroke_pad - 1:
            shift_x = (canvas_size - safe - stroke_pad - 1) - max_x
        stroke_exact = int(round(inner_px + outer_px))
        if grounded:
            target_bot = baseline_y - stroke_exact
            shift_y = target_bot - max_y
        else:
            shift_y = -int(round(eff_hop))
            if max_y + shift_y > baseline_y - stroke_exact:
                shift_y = (baseline_y - stroke_exact) - max_y
        if min_y + shift_y < safe + stroke_pad:
            shift_y = (safe + stroke_pad) - min_y

        placed = np.zeros((canvas_size, canvas_size, 4), dtype=np.uint8)
        src_y0 = max(0, -shift_y)
        src_y1 = min(canvas_size, canvas_size - shift_y)
        src_x0 = max(0, -shift_x)
        src_x1 = min(canvas_size, canvas_size - shift_x)
        placed[src_y0 + shift_y : src_y1 + shift_y, src_x0 + shift_x : src_x1 + shift_x] = raw[
            src_y0:src_y1, src_x0:src_x1
        ]

    if grounded:
        styled = apply_sticker_outline_and_shadow(
            placed,
            inner_hex=INNER_HEX,
            inner_px=inner_px,
            outer_hex=OUTER_HEX,
            outer_px=outer_px,
            add_shadow=add_shadow,
            shadow_rgba=DEFAULT_SHADOW_RGBA,
            baseline_y=baseline_y,
            alpha_cutoff=ALPHA_CUTOFF_DEFAULT,
        )
        solid_ys = np.where(styled[..., 3] >= 200)[0]
        if solid_ys.size > 0:
            delta = baseline_y - int(solid_ys.max())
            if delta != 0 and abs(delta) <= 5:
                shifted = np.zeros_like(styled)
                if delta > 0:
                    shifted[delta:, :] = styled[:-delta, :]
                else:
                    shifted[:delta, :] = styled[-delta:, :]
                styled = shifted
        return _sanitize_chroma_spill(clean_alpha_threshold(styled, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True))

    sticker = apply_sticker_outline_and_shadow(
        placed,
        inner_hex=INNER_HEX,
        inner_px=inner_px,
        outer_hex=OUTER_HEX,
        outer_px=outer_px,
        add_shadow=False,
        shadow_rgba=DEFAULT_SHADOW_RGBA,
        baseline_y=baseline_y,
        alpha_cutoff=ALPHA_CUTOFF_DEFAULT,
    )
    if not add_shadow:
        return _sanitize_chroma_spill(clean_alpha_threshold(sticker, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True))

    s_xs = np.where(placed[..., 3] >= 128)[1]
    cx = float(s_xs.mean()) if s_xs.size > 0 else canvas_size / 2.0
    span_w = float(s_xs.max() - s_xs.min()) if s_xs.size > 0 else 80.0
    sh_layer = _draw_pinned_shadow(canvas_size, cx, baseline_y, span_w, hop_y=eff_hop, shadow_scale=shadow_scale)
    merged = _alpha_over(sh_layer, sticker.astype(np.float32))
    out = np.round(np.clip(merged, 0.0, 255.0)).astype(np.uint8)
    return _sanitize_chroma_spill(clean_alpha_threshold(out, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True))


def _warp_mochi_airborne(
    src_rgba: np.ndarray,
    *,
    scale_x: float = 1.0,
    scale_y: float = 1.0,
    rotate_deg: float = 0.0,
    offset_x: float = 0.0,
    hop_y: float = 0.0,
    flip_x: bool = False,
    target_h_ratio: float = 0.74,
    target_w_ratio: float = 0.80,
) -> tuple[np.ndarray, bool]:
    """Warp a full-body Mochi Cat plate with optional airborne hop elevation + pinned ground shadow."""
    grounded = hop_y < 2.2
    if grounded:
        fr = _sanitize_chroma_spill(
            warp_and_ground_sprite(
                src_rgba,
                scale_x=scale_x,
                scale_y=scale_y,
                rotate_deg=rotate_deg,
                offset_x=offset_x,
                flip_x=flip_x,
                inner_hex=INNER_HEX,
                inner_px=0.9,
                outer_hex=OUTER_HEX,
                outer_px=3.4,
                target_h_ratio=target_h_ratio,
                target_w_ratio=target_w_ratio,
                add_shadow=True,
                keep_exact_baseline=True,
            )
        )
        return fr, True

    arr = src_rgba.copy()
    if flip_x:
        arr = np.ascontiguousarray(arr[:, ::-1, :])
    cropped, _ = _tight_crop_rgba(arr, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
    ch, cw = cropped.shape[:2]
    sc = min((256 * target_w_ratio) / max(cw, 1), (256 * target_h_ratio) / max(ch, 1))
    nw = max(4, int(round(cw * sc * scale_x)))
    nh = max(4, int(round(ch * sc * scale_y)))
    canvas = np.zeros((256, 256, 4), dtype=np.float32)
    canvas = _draw_part_pivot(
        canvas, cropped, pivot_norm=(0.50, 0.88), world_xy=(128.0 + offset_x, 214.0),
        target_w=nw, target_h=nh, angle_deg=rotate_deg,
    )
    fr = _finish_mochi_frame(canvas, baseline_y=224, hop_y=hop_y, grounded=False, add_shadow=True)
    return fr, False


def _make_mochi_idle_blink_plate(src_plate: np.ndarray, view: str) -> np.ndarray:
    """Create a seamless closed-eye happy blink plate matching Mochi Cat's #3B2F2F curved lashes
    with generous eye-iris cover so zero dark eye-rim crescents remain visible."""
    out = src_plate.copy()
    pil = Image.fromarray(out, mode="RGBA")
    draw = ImageDraw.Draw(pil, "RGBA")
    if view == "S":
        # Pixel-measured eye bboxes on 256x256 idle_sit: L=(51..80, 76..103) cx=66 cy=90; R=(111..146, 76..109) cx=128 cy=92
        eyes = [(66, 90, 19, 17, (254, 248, 236)), (128, 92, 21, 19, (253, 243, 226))]
    elif view == "SW":
        eyes = [(77, 102, 20, 20, (254, 248, 236)), (120, 104, 21, 21, (252, 242, 226))]
    elif view == "W":
        eyes = [(44, 105, 16, 17, (254, 248, 236))]
    else:
        return out
    for (ex, ey, rx, ry, fill_rgb) in eyes:
        draw.ellipse([ex - rx, ey - ry, ex + rx, ey + ry], fill=(*fill_rgb, 255))
        draw.arc(
            [ex - rx + 5, ey - 2, ex + rx - 5, ey + ry - 5],
            start=195,
            end=345,
            fill=(59, 47, 47, 255),
            width=3,
        )
    return np.array(pil, dtype=np.uint8)


def _twitch_mochi_ear(src_plate: np.ndarray, angle_deg: float) -> np.ndarray:
    """Seam-free C-infinity Gaussian-weighted localized ear-tip bend (zero cutout seam, zero tail clipping!)."""
    if abs(angle_deg) < 0.2:
        return src_plate
    ys, xs = np.where(src_plate[..., 3] >= 128)
    if ys.size == 0:
        return src_plate
    y0, y1 = int(ys.min()), int(ys.max())
    x0, x1 = int(xs.min()), int(xs.max())
    h_char = max(1, y1 - y0)
    w_char = max(1, x1 - x0)
    # Center Gaussian strictly on right ear tip above forehead (never reaches far-right tail!)
    tip_x = x0 + w_char * 0.63
    tip_y = y0 + h_char * 0.08
    sigma_x = max(12.0, w_char * 0.11)
    sigma_y = max(12.0, h_char * 0.11)

    h, w = src_plate.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    g = np.exp(-(((xx - tip_x) / sigma_x) ** 2 + ((yy - tip_y) / sigma_y) ** 2))
    # Smooth ear-tip flick outward & slightly down
    dx = -float(angle_deg) * 0.65 * g
    dy = -abs(float(angle_deg)) * 0.35 * g
    map_x = (xx + dx).astype(np.float32)
    map_y = (yy + dy).astype(np.float32)

    sf = src_plate.astype(np.float32)
    a = sf[..., 3:4] / 255.0
    pre = np.concatenate([sf[..., :3] * a, sf[..., 3:4]], axis=2)
    warped = cv2.remap(pre, map_x, map_y, interpolation=cv2.INTER_CUBIC, borderMode=cv2.BORDER_CONSTANT, borderValue=(0, 0, 0, 0))
    wa = np.clip(warped[..., 3:4] / 255.0, 0.0, 1.0)
    wrgb = np.where(wa > 1e-4, np.clip(warped[..., :3] / np.maximum(wa, 1e-4), 0.0, 255.0), 0.0)
    out = np.round(np.clip(np.concatenate([wrgb, np.clip(warped[..., 3:4], 0.0, 255.0)], axis=2), 0.0, 255.0)).astype(np.uint8)
    return clean_alpha_threshold(out, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)


def _make_mochi_walk_n_left(walk_n_r: np.ndarray) -> np.ndarray:
    """Create alternating left-hind-paw-lifted back walk frame while preserving calico head/back spot asymmetry."""
    out = walk_n_r.copy()
    flipped = np.ascontiguousarray(walk_n_r[:, ::-1, :])
    ys = np.where(walk_n_r[..., 3] >= 128)[0]
    if ys.size == 0:
        return out
    y_split = int(ys.min() + 0.66 * (ys.max() - ys.min()))
    # Smoothly blend only the lower hind-leg zone (below calico spots) to alternate left vs right paw lift!
    blend_band = 10
    for y in range(max(0, y_split - blend_band), out.shape[0]):
        w = min(1.0, max(0.0, (y - (y_split - blend_band)) / float(blend_band)))
        if w >= 0.999:
            out[y] = flipped[y]
        elif w > 0.0:
            out[y] = np.round(out[y].astype(np.float32) * (1.0 - w) + flipped[y].astype(np.float32) * w).astype(np.uint8)
    return clean_alpha_threshold(out, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)


def _build_mochi_rig_library(
    parts: dict[str, np.ndarray],
    heroes: dict[str, np.ndarray],
) -> dict[str, np.ndarray]:
    """Build clean articulated limbs, pure-W quadruped parts, rearing body, and 3D roll textures for Mochi Cat."""
    lib: dict[str, np.ndarray] = dict(parts)

    # Decompose pure side-profile standing quadruped dir_w (256x256) keeping BOTH pointed ears 100% intact!
    dw = heroes["dir_w"]
    w_head = dw.copy()
    # Keep full head + ears (x <= 128, y <= 148) cleanly separated from torso/legs
    w_head[148:, :] = 0
    w_head[:, 128:] = 0
    # Soft feather only the bottom neck cut (y in [136..148]) so head meets chest seamlessly
    for y in range(136, 148):
        m = 1.0 - (y - 136) / 12.0
        w_head[y, :, 3] = np.round(w_head[y, :, 3].astype(np.float32) * m).astype(np.uint8)
    lib["w_head"] = clean_alpha_threshold(w_head, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)
    lib["w_torso"] = _mask_ellipse_rgba(dw, 140.0, 145.0, 68.0, 32.0, feather=0.14)
    lib["w_leg_cream"] = parts["arm_l"]  # clean cream feline leg with crisp #3B2F2F contour
    lib["w_leg_calico"] = parts["arm_r"]  # orange-patched calico feline leg with crisp #3B2F2F contour

    # Standing SW body without front arms + rear-up body (loading_juggle with floating yarn masked out!)
    sw0 = heroes.get("walk_sw_0", heroes["paw_swipe"])
    lib["sw_base"] = sw0
    lib["sw_head"] = _mask_ellipse_rgba(sw0, 106.0, 96.0, 72.0, 66.0, feather=0.10)

    if "loading_juggle" in heroes:
        rear_clean = heroes["loading_juggle"].copy()
        # Keep ONLY the largest connected component (the cat body), cleanly stripping the detached yarn ball with 0 paw clipping!
        fg_r = (rear_clean[..., 3] >= ALPHA_CUTOFF_DEFAULT).astype(np.uint8)
        n_c, lbl_c, st_c, _ = cv2.connectedComponentsWithStats(fg_r, connectivity=8)
        if n_c > 2:
            best_lbl = 1 + int(np.argmax(st_c[1:, cv2.CC_STAT_AREA]))
            rear_clean[lbl_c != best_lbl] = 0
        # Flip horizontally so Mochi rears up facing SW (viewer-left toward cursor!)
        lib["sw_rear"] = np.ascontiguousarray(rear_clean[:, ::-1, :])
    else:
        lib["sw_rear"] = sw0

    # Happy squinting calico face & calico-spotted back from sleep_curled for 16-frame 3D tumbling roll!
    sc = heroes["sleep_curled"]
    lib["roll_face"] = _mask_ellipse_rgba(sc, 90.0, 118.0, 64.0, 52.0, feather=0.14)
    lib["roll_back"] = _mask_ellipse_rgba(sc, 168.0, 128.0, 74.0, 62.0, feather=0.14)
    # Cute pink-pad paw extracted from roll_ball
    rb = heroes["roll_ball"]
    lib["roll_paw_pad"] = _mask_ellipse_rgba(rb, 100.0, 166.0, 34.0, 36.0, feather=0.14)
    return lib


def _step_curve(phase: float, stride: float, duty: float, lift: float) -> tuple[float, float, float]:
    """Blueprint asymmetric stance/swing quadruped foot curve (dx_forward, dy_lift, curl_angle_deg)."""
    u = phase % 1.0
    half = 0.5 * stride * duty
    if u < duty:
        # Constant-speed grounded stance (zero skating)
        z = half - stride * u
        return z, 0.0, 0.0
    s = (u - duty) / max(1e-4, 1.0 - duty)
    l_s = 1.0 - duty
    m = -stride * l_s
    # Velocity-matched cubic Hermite swing
    h00 = 2 * s**3 - 3 * s**2 + 1
    h10 = s**3 - 2 * s**2 + s
    h01 = -2 * s**3 + 3 * s**2
    h11 = s**3 - s**2
    z = h00 * (-half) + h10 * m + h01 * half + h11 * m
    y = lift * (math.sin(math.pi * (s ** 0.85)) ** 1.25)
    curl = 28.0 * (math.sin(math.pi * (s ** 0.70)) ** 2)
    return z, y, curl


def _render_mochi_walk_w_frame(lib: dict[str, np.ndarray], phase_q: float) -> np.ndarray:
    """Render 1 genuine articulated 4-beat feline walking frame in pure W left side profile."""
    tau = 2.0 * math.pi
    q = phase_q % 1.0

    # Blueprint 4-beat feline walk: BL=0.00, FL=0.25, BR=0.50, FR=0.75, duty=0.62
    bl_z, bl_y, bl_c = _step_curve(q + 0.00, stride=38.0, duty=0.62, lift=20.0)
    fl_z, fl_y, fl_c = _step_curve(q + 0.25, stride=38.0, duty=0.62, lift=22.0)
    br_z, br_y, br_c = _step_curve(q + 0.50, stride=38.0, duty=0.62, lift=20.0)
    fr_z, fr_y, fr_c = _step_curve(q + 0.75, stride=38.0, duty=0.62, lift=22.0)

    # Phase-lagged 2x vertical bob + head stabilization + upright striped tail S-wave
    pelvis_bob = 4.0 * math.cos(2.0 * tau * q - 0.62)
    chest_bob = 3.8 * math.cos(2.0 * tau * q - 1.12)
    head_bob = 3.2 * math.cos(2.0 * tau * q - 1.28)
    body_pitch = 2.8 * math.sin(2.0 * tau * q - 0.8)
    tail_sway = 14.0 * math.cos(tau * (q - 0.45))

    canvas = np.zeros((256, 256, 4), dtype=np.float32)

    # Anchor sockets in pure-W left-facing profile
    hip_x, hip_y = 166.0, 166.0 + pelvis_bob
    sh_x, sh_y = 104.0, 162.0 + chest_bob
    body_x, body_y = 138.0, 152.0 + 0.5 * (pelvis_bob + chest_bob)
    head_x, head_y = 84.0, 114.0 + head_bob
    tail_x, tail_y = 186.0, 148.0 + pelvis_bob

    # Convert foot offset (z positive = forward-left = -x) into leg swing angle around hip/shoulder pivot
    def _leg_ang(z: float, curl: float) -> float:
        # Positive z -> foot reaches LEFT -> clockwise = NEGATIVE angle for top-pivoted vertical leg!
        return -(z * 0.95) - curl * 0.65

    # Z-order back-to-front: far legs (BR, FR shaded slightly) -> upright striped tail -> calico torso -> near legs (BL, FL) -> side head
    canvas = _draw_part_pivot(
        canvas, lib["w_leg_cream"], pivot_norm=(0.48, 0.16), world_xy=(hip_x - 8.0 - br_z * 0.25, hip_y - br_y * 0.55),
        target_w=30, target_h=46, angle_deg=_leg_ang(br_z, br_c), shade_mult=0.90,
    )
    canvas = _draw_part_pivot(
        canvas, lib["w_leg_calico"], pivot_norm=(0.52, 0.16), world_xy=(sh_x - 8.0 - fr_z * 0.25, sh_y - fr_y * 0.55),
        target_w=30, target_h=46, angle_deg=_leg_ang(fr_z, fr_c), shade_mult=0.90,
    )
    canvas = _draw_part_pivot(
        canvas, lib["tail"], pivot_norm=(0.18, 0.85), world_xy=(tail_x, tail_y),
        target_w=46, target_h=72, angle_deg=-8.0 + tail_sway,
    )
    canvas = _draw_part_pivot(
        canvas, lib["w_torso"], pivot_norm=(0.50, 0.55), world_xy=(body_x, body_y),
        target_w=118, target_h=62, angle_deg=body_pitch,
    )
    canvas = _draw_part_pivot(
        canvas, lib["w_leg_calico"], pivot_norm=(0.50, 0.16), world_xy=(hip_x + 4.0 - bl_z * 0.25, hip_y + 2.0 - bl_y * 0.55),
        target_w=32, target_h=48, angle_deg=_leg_ang(bl_z, bl_c),
    )
    canvas = _draw_part_pivot(
        canvas, lib["w_leg_cream"], pivot_norm=(0.50, 0.16), world_xy=(sh_x + 4.0 - fl_z * 0.25, sh_y + 2.0 - fl_y * 0.55),
        target_w=32, target_h=48, angle_deg=_leg_ang(fl_z, fl_c),
    )
    canvas = _draw_part_pivot(
        canvas, lib["w_head"], pivot_norm=(0.56, 0.78), world_xy=(head_x, head_y + 6.0),
        target_w=108, target_h=112, angle_deg=-body_pitch * 0.4,
    )

    return _finish_mochi_frame(canvas, baseline_y=224, hop_y=0.0, grounded=True, add_shadow=True)


def _render_mochi_roll_3d(lib: dict[str, np.ndarray], frame_idx: int, total_frames: int = 16) -> np.ndarray:
    """Render 1 of 16 genuine 3D-style side-3/4 (yaw ~62 deg) forward-somersault Mochi calico ball frames."""
    theta = (2.0 * math.pi * frame_idx) / float(total_frames)
    bounce_a = (0.5 + 0.5 * math.cos(theta - 2.27)) ** 1.5
    hop_y = 6.5 * bounce_a
    ear_flop = 10.0 + 30.0 * bounce_a

    cx, cy = 128.0, 156.0
    radius = 56.0
    u_scr = (-0.78, 0.10)
    u_dep = 0.61
    v_scr = (0.0, -1.0)
    w_scr = (0.61, 0.06)
    w_dep = 0.78

    def _sphere_pt(alpha: float, lat: float = 0.0, r_mult: float = 1.0) -> tuple[float, float, float]:
        ca = math.cos(alpha)
        sa = math.sin(alpha)
        sx = cx + radius * r_mult * (ca * u_scr[0] - sa * v_scr[0] + lat * w_scr[0])
        sy = cy + radius * r_mult * (ca * u_scr[1] - sa * v_scr[1] + lat * w_scr[1])
        dep = ca * u_dep + lat * w_dep
        return sx, sy, dep

    # Build 3D calico mochi sphere base with crisp #3B2F2F outer ink ring & calico back patches!
    diam = int(round(radius * 2.10))
    yy, xx = np.mgrid[0:diam, 0:diam].astype(np.float32)
    nx = (xx - diam / 2.0) / (diam * 0.47)
    ny = (yy - diam / 2.0) / (diam * 0.47)
    rr = np.hypot(nx, ny)
    nz = np.sqrt(np.clip(1.0 - rr * rr, 0.0, 1.0))

    # Warm cream base + rotating calico caramel & chocolate back patches traveling with theta!
    sph = np.zeros((diam, diam, 4), dtype=np.uint8)
    cream = np.array([254.0, 246.0, 232.0], dtype=np.float32)
    orange = np.array([239.0, 158.0, 72.0], dtype=np.float32)
    brown = np.array([124.0, 74.0, 44.0], dtype=np.float32)
    ink = np.array([59.0, 47.0, 47.0], dtype=np.float32)

    # Rotate spherical normal around pitch axis by -theta to map calico spots onto the rolling 3D ball!
    ct, st = math.cos(theta), math.sin(theta)
    # Approximate pitch rotation in side-3/4 view (meridian along nx/ny)
    rx_p = nx * ct - ny * st
    ry_p = nx * st + ny * ct
    spot_o = ((rx_p - 0.24) ** 2 + (ry_p + 0.18) ** 2 < 0.24) | ((rx_p + 0.35) ** 2 + (ry_p - 0.25) ** 2 < 0.14)
    spot_b = ((rx_p - 0.36) ** 2 + (ry_p + 0.06) ** 2 < 0.09) | ((rx_p + 0.12) ** 2 + (ry_p - 0.38) ** 2 < 0.07)

    col = np.broadcast_to(cream, (diam, diam, 3)).copy()
    col[spot_o] = orange
    col[spot_b] = brown
    shade = np.clip(0.86 + 0.16 * (-0.35 * nx - 0.48 * ny + 0.80 * nz), 0.76, 1.03)[..., None]
    col = np.clip(col * shade, 0.0, 255.0)
    # Crisp 2.5px #3B2F2F rim contour matching Mochi Cat's exact chibi line weight (NOT overly thick!)
    rim = (rr >= 0.955) & (rr <= 1.005)
    col[rim] = ink
    sph[..., :3] = np.round(col).astype(np.uint8)
    sph[..., 3] = np.round(np.clip((1.005 - rr) * 32.0, 0.0, 1.0) * 255.0).astype(np.uint8)

    back_items: list[tuple[float, Any]] = []
    front_items: list[tuple[float, Any]] = []

    def _add(dep: float, fn: Any) -> None:
        (back_items if dep < -0.05 else front_items).append((dep, fn))

    deg_tan = math.degrees(theta)

    # 1. Calico cat ears (left orange, right white!) cleanly spaced apart BEHIND face on crown meridian
    for lat, ekey, sm, extra in ((-0.44, "ear_l", 0.92, -14.0), (0.44, "ear_r", 1.00, 14.0)):
        ex, ey, ed = _sphere_pt(theta - 0.88, lat=lat, r_mult=0.88)
        _add(
            ed - 0.08,
            lambda c, x=ex, y=ey, k=ekey, m=sm, exa=extra: _draw_part_pivot(
                c, lib[k], pivot_norm=(0.50, 0.86), world_xy=(x, y),
                target_w=30, target_h=30, angle_deg=deg_tan - 18.0 - ear_flop * 0.35 + exa, shade_mult=m,
            ),
        )

    # 2. Curled striped calico tail sweeping neatly over back/rump (alpha = theta + 172 deg)
    tx, ty, td = _sphere_pt(theta + 3.00, lat=0.06, r_mult=0.86)
    _add(
        td + 0.10,
        lambda c, x=tx, y=ty: _draw_part_pivot(
            c, lib["tail"], pivot_norm=(0.20, 0.85), world_xy=(x, y),
            target_w=34, target_h=50, angle_deg=deg_tan + 68.0,
        ),
    )

    # 3. Kicking pink-bean paws nestled cleanly on upside-down hemisphere (alpha = theta + 125 deg)
    for lat, k_ph in ((-0.28, 0.0), (0.28, 1.3)):
        px, py, pd = _sphere_pt(theta + 2.18, lat=lat, r_mult=0.82)
        kw = 10.0 * math.sin(theta * 2.0 + k_ph)
        _add(
            pd + 0.14,
            lambda c, x=px, y=py, w=kw: _draw_part_pivot(
                c, lib["roll_paw_pad"], pivot_norm=(0.50, 0.45), world_xy=(x, y),
                target_w=26, target_h=28, angle_deg=deg_tan + 145.0 + w,
            ),
        )

    # 4. Curled front paws tucked snugly against belly (r_mult=0.72)
    for lat, akey, sm in ((-0.30, "arm_l", 0.92), (0.28, "arm_r", 1.00)):
        ax, ay, ad = _sphere_pt(theta + 0.90, lat=lat, r_mult=0.72)
        _add(
            ad + 0.06,
            lambda c, x=ax, y=ay, k=akey, m=sm: _draw_part_pivot(
                c, lib[k], pivot_norm=(0.50, 0.45), world_xy=(x, y),
                target_w=20, target_h=24, angle_deg=deg_tan + 55.0, shade_mult=m,
            ),
        )

    # 5. Happy squinting calico face on front meridian with smooth horizon fade (ZERO pinched slivers!)
    fx, fy, fd = _sphere_pt(theta - 0.16, lat=-0.04, r_mult=0.66)
    vis = max(0.0, (fd + 0.06) / 0.68)
    if vis > 0.24:
        u_a = min(1.0, max(0.0, (vis - 0.24) / 0.32))
        a_face = u_a * u_a * (3.0 - 2.0 * u_a)
        fs = 0.64 + 0.36 * min(1.0, vis)
        _add(
            fd + 0.30,
            lambda c, x=fx, y=fy, s=fs, am=a_face: _draw_part_pivot(
                c, lib["roll_face"], pivot_norm=(0.50, 0.50), world_xy=(x, y),
                target_w=78 * (0.82 + 0.18 * s), target_h=62 * s, angle_deg=deg_tan, alpha_mult=am,
            ),
        )

    canvas = np.zeros((256, 256, 4), dtype=np.float32)
    for _, fn in sorted(back_items, key=lambda t: t[0]):
        canvas = fn(canvas)
    sph_sx = 1.0 + 0.04 * (1.0 - bounce_a)
    sph_sy = 1.0 - 0.04 * (1.0 - bounce_a)
    canvas = _draw_part_pivot(
        canvas, sph, pivot_norm=(0.50, 0.50), world_xy=(cx, cy),
        target_w=diam * sph_sx, target_h=diam * sph_sy,
    )
    for _, fn in sorted(front_items, key=lambda t: t[0]):
        canvas = fn(canvas)

    return _finish_mochi_frame(canvas, baseline_y=224, hop_y=hop_y, grounded=False, add_shadow=True, shadow_scale=0.88)


def _render_mochi_click_sw(
    lib: dict[str, np.ndarray],
    heroes: dict[str, np.ndarray],
    mode: str,
    frame_idx: int,
    total_frames: int,
) -> tuple[np.ndarray, bool]:
    """Render 100% seamless 4-legged cursor-targeted SW LMB (`left_paw` 10f), RMB (`right_paw` 10f),
    and MMB (`both_paws` 12f) — ZERO extra floating paws, ZERO face occlusion!

    - left_paw: calm SW (`walk_sw_0`) -> high lifted-paw windup (`walk_sw_1` showing pink toe beans!) ->
      forward-left lunge & open-mouth paw swipe (`paw_swipe`) onto lower-left cursor -> recoil!
    - right_paw: calm SW (`walk_sw_0`) -> focused crouch-windup with OPPOSITE right paw curled high (`walk_sw_3`) ->
      forward-inward cross-body reach (`run_sw_coil` -> forward-left low lunge) onto EXACT SAME lower-left cursor -> recoil!
    - both_paws: calm SW -> hunting crouch (`run_sw_coil`) -> clean airborne high rear-up (`sw_rear`, BOTH paws high!) ->
      airborne diagonal pounce dive (`run_sw_leap`) -> clean double-paw pounce-slam (`stretch_cat`) onto lower-left cursor -> mini hop return!
    """
    t = frame_idx / float(max(1, total_frames - 1))
    sw0 = heroes.get("walk_sw_0", heroes["paw_swipe"])
    sw1 = heroes.get("walk_sw_1", heroes["paw_swipe"])
    sw3 = heroes.get("walk_sw_3", sw0)
    swipe = heroes["paw_swipe"]
    run_coil = heroes.get("run_sw_coil", sw0)
    run_leap = heroes.get("run_sw_leap", swipe)
    stretch = heroes.get("stretch_cat", run_leap)

    canvas = np.zeros((256, 256, 4), dtype=np.float32)
    hop_y = 0.0
    grounded = True

    if mode == "left_paw":
        # 10f SW LMB: calm SW -> high pink-pad windup (walk_sw_1) -> bold forward-left swat (paw_swipe) -> recoil!
        if t < 0.24:
            u = t / 0.24
            ease = math.sin(0.5 * math.pi * u)
            body_dx = 4.0 * ease
            rot = -7.0 * ease  # torso opens slightly back/up on windup
            sx, sy = 1.0 - 0.04 * ease, 1.0 + 0.06 * ease
            base_img = sw1 if u > 0.30 else sw0
            canvas = _draw_part_pivot(
                canvas, base_img, pivot_norm=(0.52, 0.88), world_xy=(136.0 + body_dx, 214.0),
                target_w=172 * sx, target_h=172 * sy, angle_deg=rot,
            )
        elif t < 0.42:
            u = (t - 0.24) / 0.18
            ease = u * u
            body_dx = 4.0 - 24.0 * ease  # fast forward-left lunge onto cursor!
            rot = -7.0 + 17.0 * ease
            sx, sy = 0.96 + 0.14 * ease, 1.06 - 0.12 * ease
            canvas = _draw_part_pivot(
                canvas, swipe, pivot_norm=(0.52, 0.88), world_xy=(136.0 + body_dx, 214.0),
                target_w=178 * sx, target_h=170 * sy, angle_deg=rot,
            )
        elif t < 0.58:
            u = (t - 0.42) / 0.16
            pulse = math.sin(math.pi * u)
            body_dx = -20.0 - 4.0 * pulse
            rot = 10.0 + 3.0 * pulse
            sx, sy = 1.10 + 0.05 * pulse, 0.94 - 0.04 * pulse
            canvas = _draw_part_pivot(
                canvas, swipe, pivot_norm=(0.52, 0.88), world_xy=(136.0 + body_dx, 214.0),
                target_w=178 * sx, target_h=170 * sy, angle_deg=rot,
            )
        else:
            u = (t - 0.58) / 0.42
            ease = 1.0 - (1.0 - u) ** 2
            body_dx = -20.0 * (1.0 - ease)
            rot = 10.0 * (1.0 - ease)
            sx, sy = 1.10 - 0.10 * ease, 0.94 + 0.06 * ease
            base_img = swipe if u < 0.42 else (sw1 if u < 0.72 else sw0)
            canvas = _draw_part_pivot(
                canvas, base_img, pivot_norm=(0.52, 0.88), world_xy=(136.0 + body_dx, 214.0),
                target_w=174 * sx, target_h=172 * sy, angle_deg=rot,
            )

    elif mode == "right_paw":
        # 10f SW RMB: 100% clean 4-legged cat! Distinct opposite-paw windup (`walk_sw_3`, curled inner paw!)
        # -> crisp forward-inward cross-body strike (`sw3` leaning sharply forward-left + `run_sw_coil` spring!)
        # onto the EXACT SAME lower-left cursor zone (ZERO floating 5th paw, ZERO away-turn!)
        if t < 0.24:
            u = t / 0.24
            ease = math.sin(0.5 * math.pi * u)
            body_dx = -3.0 * ease  # stays aimed directly into cursor (ZERO away-turn!)
            rot = 3.5 * ease
            sx, sy = 1.02 - 0.05 * ease, 0.98 + 0.06 * ease
            base_img = sw3 if u > 0.28 else sw0
            canvas = _draw_part_pivot(
                canvas, base_img, pivot_norm=(0.52, 0.88), world_xy=(136.0 + body_dx, 214.0),
                target_w=170 * sx, target_h=172 * sy, angle_deg=rot,
            )
        elif t < 0.42:
            u = (t - 0.24) / 0.18
            ease = u * u
            body_dx = -3.0 - 22.0 * ease  # lunges decisively forward-left (-25px)!
            rot = 3.5 + 11.5 * ease
            sx, sy = 0.97 + 0.16 * ease, 1.04 - 0.14 * ease
            base_img = sw3 if u < 0.55 else heroes.get("walk_sw_2", sw3)
            canvas = _draw_part_pivot(
                canvas, base_img, pivot_norm=(0.52, 0.88), world_xy=(136.0 + body_dx, 214.0),
                target_w=174 * sx, target_h=168 * sy, angle_deg=rot,
            )
        elif t < 0.58:
            u = (t - 0.42) / 0.16
            pulse = math.sin(math.pi * u)
            body_dx = -25.0 - 4.0 * pulse
            rot = 15.0 + 3.0 * pulse
            sx, sy = 1.13 + 0.04 * pulse, 0.90 - 0.03 * pulse
            canvas = _draw_part_pivot(
                canvas, heroes.get("walk_sw_2", sw3), pivot_norm=(0.52, 0.88), world_xy=(136.0 + body_dx, 214.0),
                target_w=176 * sx, target_h=166 * sy, angle_deg=rot,
            )
        else:
            u = (t - 0.58) / 0.42
            ease = 1.0 - (1.0 - u) ** 2
            body_dx = -25.0 * (1.0 - ease)
            rot = 15.0 * (1.0 - ease)
            sx, sy = 1.13 - 0.13 * ease, 0.90 + 0.10 * ease
            base_img = sw3 if u < 0.55 else sw0
            canvas = _draw_part_pivot(
                canvas, base_img, pivot_norm=(0.52, 0.88), world_xy=(136.0 + body_dx, 214.0),
                target_w=172 * sx, target_h=172 * sy, angle_deg=rot,
            )

    else:  # both_paws (12f SW: hunting crouch -> clean airborne high rear-up -> airborne dive -> clean double-paw slam -> mini hop!)
        if t < 0.18:
            u = t / 0.18
            ease = math.sin(0.5 * math.pi * u)
            canvas = _draw_part_pivot(
                canvas, run_coil if u > 0.30 else sw0, pivot_norm=(0.52, 0.88), world_xy=(136.0 + 4.0 * ease, 216.0),
                target_w=176 * (1.0 + 0.10 * ease), target_h=168 * (1.0 - 0.14 * ease), angle_deg=4.0 * ease,
            )
        elif t < 0.36:
            # Clean high playful feline rear-up (`sw_rear` ALREADY raises BOTH paws cleanly — zero extra floating arms!)
            u = (t - 0.18) / 0.18
            ease = math.sin(0.5 * math.pi * u)
            hop_y = 22.0 * ease
            grounded = False
            canvas = _draw_part_pivot(
                canvas, lib["sw_rear"], pivot_norm=(0.50, 0.88), world_xy=(130.0 - 4.0 * ease, 214.0),
                target_w=178 * (1.0 - 0.05 * ease), target_h=186 * (1.0 + 0.07 * ease), angle_deg=-8.0 * ease,
            )
        elif t < 0.48:
            # Mid-air forward-left diagonal pounce dive!
            u = (t - 0.36) / 0.12
            ease = u * u
            hop_y = 22.0 * (1.0 - ease)
            grounded = hop_y < 2.0
            canvas = _draw_part_pivot(
                canvas, run_leap, pivot_norm=(0.50, 0.80), world_xy=(122.0 - 16.0 * ease, 206.0),
                target_w=192, target_h=152, angle_deg=14.0 * ease,
            )
        elif t < 0.64:
            # Clean HEAVY DOUBLE-PAW POUNCE-SLAM (`stretch_cat` ALREADY slams BOTH paws flat forward-left!)
            u = (t - 0.48) / 0.16
            pulse = math.sin(math.pi * u)
            body_dx = -24.0 - 4.0 * pulse
            canvas = _draw_part_pivot(
                canvas, stretch, pivot_norm=(0.52, 0.88), world_xy=(136.0 + body_dx, 216.0),
                target_w=200 * (1.05 + 0.04 * pulse), target_h=152 * (0.93 - 0.04 * pulse), angle_deg=6.0 + 2.0 * pulse,
            )
        else:
            # Mini spring hop rebound back to calm standing SW!
            u = (t - 0.64) / 0.36
            ease = 1.0 - (1.0 - u) ** 2
            rebound_air = math.sin(math.pi * min(1.0, u / 0.72)) if u < 0.72 else 0.0
            hop_y = 9.0 * rebound_air
            grounded = hop_y < 2.0
            body_dx = -20.0 * (1.0 - ease)
            base_img = run_coil if u < 0.35 else sw0
            canvas = _draw_part_pivot(
                canvas, base_img, pivot_norm=(0.52, 0.88), world_xy=(136.0 + body_dx, 214.0),
                target_w=172 * (1.06 - 0.06 * ease), target_h=172 * (0.94 + 0.06 * ease), angle_deg=8.0 * (1.0 - ease),
            )

    fr = _finish_mochi_frame(canvas, baseline_y=224, hop_y=hop_y, grounded=grounded, add_shadow=True)
    return fr, grounded


def _bake_mochi_17(
    parts: dict[str, np.ndarray],
    heroes: dict[str, np.ndarray],
) -> tuple[dict[str, dict[str, list[np.ndarray]]], set[tuple[str, str, int]]]:
    """Bake crisp, articulated 256x256 Mochi Cat frames for ALL 17 states (270 main frames <= 270)."""
    frames: dict[str, dict[str, list[np.ndarray]]] = {st: {} for st in CANONICAL_STATES}
    airborne_keys: set[tuple[str, str, int]] = set()
    lib = _build_mochi_rig_library(parts, heroes)

    idle_hero = heroes["idle_sit"]
    sleep_hero = heroes["sleep_curled"]
    swipe_hero = heroes["paw_swipe"]
    roll_hero = heroes["roll_ball"]
    stretch_hero = heroes.get("stretch_cat", idle_hero)
    voice_hero = heroes.get("voice_meow", idle_hero)
    yarn = heroes["yarn_prop"]

    # Standing quadruped locomotion plates (ZERO sitting poses in walk/run!)
    sw0 = heroes.get("walk_sw_0", swipe_hero)
    sw1 = heroes.get("walk_sw_1", swipe_hero)
    sw2 = heroes.get("walk_sw_2", swipe_hero)
    sw3 = heroes.get("walk_sw_3", swipe_hero)
    s_l = heroes.get("walk_s_l", idle_hero)
    s_r = heroes.get("walk_s_r", idle_hero)
    nw_a = heroes.get("dir_nw", heroes.get("dir_n", idle_hero))
    nw_b = heroes.get("walk_nw_b", nw_a)
    n_r = heroes.get("walk_n_r", heroes.get("dir_n", idle_hero))
    n_l = _make_mochi_walk_n_left(n_r)
    run_w_coil = heroes.get("run_w_coil", heroes.get("dir_w", swipe_hero))
    run_w_leap = heroes.get("run_w_leap", heroes.get("dir_w", swipe_hero))
    run_sw_coil = heroes.get("run_sw_coil", sw0)
    run_sw_leap = heroes.get("run_sw_leap", sw1)

    # 1. IDLE (8f x 5v @ 8fps = 40f): breathing + genuine eye blink (f05..f06) + independent ear twitch (f02..f03)!
    idle_bases = {
        "S": idle_hero,
        "SW": sw0,  # standing cute calico facing SW toward cursor!
        "W": heroes.get("dir_w", sw0),
        "NW": nw_a,
        "N": heroes.get("dir_n", idle_hero),
    }
    idle_curve = [
        (1.000, 1.000, 0.0, 0.0, False),
        (0.992, 1.014, 0.7, 0.0, False),
        (0.986, 1.022, 1.1, 7.5, False),   # subtle right ear twitch!
        (0.992, 1.016, 0.6, -3.5, False),
        (1.002, 0.998, 0.0, 0.0, False),
        (1.014, 0.986, -0.7, 0.0, True),   # genuine happy closed-eye blink!
        (1.016, 0.984, -0.8, 0.0, True),
        (1.006, 0.994, -0.3, 0.0, False),
    ]
    for v in CANONICAL_VIEWS_5:
        base = idle_bases[v]
        blink_b = _make_mochi_idle_blink_plate(base, v)
        h_ratio = 0.76 if v in ("S", "N") else 0.74
        seq: list[np.ndarray] = []
        for (sx, sy, rot, ear_tw, is_blink) in idle_curve:
            plate = blink_b if is_blink else base
            if abs(ear_tw) > 0.2:
                plate = _twitch_mochi_ear(plate, ear_tw)
            seq.append(
                _sanitize_chroma_spill(
                    warp_and_ground_sprite(
                        plate,
                        scale_x=sx,
                        scale_y=sy,
                        rotate_deg=rot,
                        inner_hex=INNER_HEX,
                        inner_px=0.9,
                        outer_hex=OUTER_HEX,
                        outer_px=3.4,
                        target_h_ratio=h_ratio,
                        target_w_ratio=0.80,
                    )
                )
            )
        frames["idle"][v] = seq

    # 2. WALK (12f x 5v @ 18fps = 60f): GENUINE 4-beat standing quadruped feline stride in EVERY view (ZERO sitting!)
    # 2a) W: full 4-leg articulated Hermite step-curve feline walk
    frames["walk"]["W"] = [_render_mochi_walk_w_frame(lib, i / 12.0) for i in range(12)]

    # 2b) SW: all 4 genuine Nano Banana 3 standing 4-beat SW plates with smooth 3-subframe bob/lean cadence
    sw_cycle = [
        (sw0, 1.02, 0.98, 1.0, 1.0),
        (sw0, 0.99, 1.01, -1.5, -1.0),
        (sw1, 0.97, 1.03, -2.5, -2.5),
        (sw1, 0.96, 1.04, -3.2, -3.5),
        (sw1, 0.99, 1.01, -1.2, -1.5),
        (sw2, 1.02, 0.98, 1.2, 1.0),
        (sw2, 1.03, 0.97, 1.8, 1.5),
        (sw2, 0.99, 1.01, -1.0, -0.5),
        (sw3, 0.97, 1.03, -2.5, -2.5),
        (sw3, 0.96, 1.04, -3.0, -3.0),
        (sw3, 0.99, 1.01, -1.0, -1.0),
        (sw0, 1.01, 0.99, 0.5, 0.5),
    ]
    frames["walk"]["SW"] = [
        _warp_mochi_airborne(img, scale_x=sx, scale_y=sy, rotate_deg=r, offset_x=ox, hop_y=0.0, target_h_ratio=0.75)[0]
        for (img, sx, sy, r, ox) in sw_cycle
    ]

    # 2c) S: genuine standing quadruped front stride alternating left/right lifted paws!
    s_cycle = [
        (s_l, 1.02, 0.98, 1.5, -1.5),
        (s_l, 0.98, 1.02, 3.0, -2.5),
        (s_l, 0.97, 1.03, 3.5, -3.0),
        (s_l, 0.99, 1.01, 2.0, -1.5),
        (s_l, 1.03, 0.97, 0.5, 0.0),
        (s_r, 1.03, 0.97, -0.5, 0.0),
        (s_r, 1.02, 0.98, -1.5, 1.5),
        (s_r, 0.98, 1.02, -3.0, 2.5),
        (s_r, 0.97, 1.03, -3.5, 3.0),
        (s_r, 0.99, 1.01, -2.0, 1.5),
        (s_r, 1.03, 0.97, -0.5, 0.0),
        (s_l, 1.03, 0.97, 0.5, 0.0),
    ]
    frames["walk"]["S"] = [
        _warp_mochi_airborne(img, scale_x=sx, scale_y=sy, rotate_deg=r, offset_x=ox, hop_y=0.0, target_h_ratio=0.75)[0]
        for (img, sx, sy, r, ox) in s_cycle
    ]

    # 2d) NW: alternating genuine standing quadruped NW stride plates (dir_nw <-> walk_nw_b)
    nw_cycle = [
        (nw_a, 1.02, 0.98, 1.2, 1.0),
        (nw_a, 0.98, 1.02, -1.8, -1.5),
        (nw_a, 0.96, 1.04, -3.0, -3.0),
        (nw_a, 0.99, 1.01, -1.2, -1.0),
        (nw_a, 1.03, 0.97, 1.5, 1.0),
        (nw_b, 1.02, 0.98, 1.0, 1.0),
        (nw_b, 0.98, 1.02, -1.8, -1.5),
        (nw_b, 0.96, 1.04, -3.0, -3.0),
        (nw_b, 0.99, 1.01, -1.2, -1.0),
        (nw_b, 1.03, 0.97, 1.5, 1.0),
        (nw_b, 1.01, 0.99, 0.6, 0.5),
        (nw_a, 1.01, 0.99, 0.5, 0.5),
    ]
    frames["walk"]["NW"] = [
        _warp_mochi_airborne(img, scale_x=sx, scale_y=sy, rotate_deg=r, offset_x=ox, hop_y=0.0, target_h_ratio=0.74)[0]
        for (img, sx, sy, r, ox) in nw_cycle
    ]

    # 2e) N: genuine standing quadruped pure-back walking alternating right-hind-paw vs left-hind-paw lift!
    n_cycle = [
        (n_r, 1.02, 0.98, 1.5, -1.5),
        (n_r, 0.98, 1.02, 3.0, -2.5),
        (n_r, 0.97, 1.03, 3.5, -3.0),
        (n_r, 0.99, 1.01, 2.0, -1.5),
        (n_r, 1.03, 0.97, 0.5, 0.0),
        (n_l, 1.03, 0.97, -0.5, 0.0),
        (n_l, 1.02, 0.98, -1.5, 1.5),
        (n_l, 0.98, 1.02, -3.0, 2.5),
        (n_l, 0.97, 1.03, -3.5, 3.0),
        (n_l, 0.99, 1.01, -2.0, 1.5),
        (n_l, 1.03, 0.97, -0.5, 0.0),
        (n_r, 1.03, 0.97, 0.5, 0.0),
    ]
    frames["walk"]["N"] = [
        _warp_mochi_airborne(img, scale_x=sx, scale_y=sy, rotate_deg=r, offset_x=ox, hop_y=0.0, target_h_ratio=0.75)[0]
        for (img, sx, sy, r, ox) in n_cycle
    ]

    # 3. RUN (10f x 5v @ 24fps = 50f): volume-consistent rotary feline gallop (coiled crouch -> push-off -> airborne stretch leap -> landing!)
    run_w_seq = [
        (run_w_coil, 1.06, 0.93, 2.0, 4.0, 0.0, 0.72),
        (run_w_coil, 1.00, 1.00, -4.0, 1.0, 2.0, 0.72),
        (heroes.get("dir_w", run_w_coil), 0.98, 1.02, -8.0, -3.0, 8.0, 0.62),
        (run_w_leap, 1.04, 0.96, -6.0, -7.0, 17.0, 0.73),
        (run_w_leap, 1.08, 0.93, -2.0, -9.0, 22.0, 0.73),
        (run_w_leap, 1.06, 0.95, 5.0, -7.0, 18.0, 0.73),
        (run_w_leap, 1.00, 1.00, 11.0, -4.0, 10.0, 0.73),
        (heroes.get("dir_w", run_w_coil), 1.03, 0.96, 6.0, 0.0, 0.0, 0.62),
        (run_w_coil, 1.08, 0.91, 4.0, 3.0, 0.0, 0.72),
        (run_w_coil, 1.04, 0.95, 2.5, 3.5, 0.0, 0.72),
    ]
    frames["run"]["W"] = []
    for i, (img, sx, sy, r, ox, hop, hr) in enumerate(run_w_seq):
        fr, is_g = _warp_mochi_airborne(img, scale_x=sx, scale_y=sy, rotate_deg=r, offset_x=ox, hop_y=hop, target_h_ratio=hr, target_w_ratio=0.84)
        frames["run"]["W"].append(fr)
        if not is_g:
            airborne_keys.add(("run", "W", i))

    run_sw_seq = [
        (run_sw_coil, 1.06, 0.93, 2.0, 4.0, 0.0, 0.72),
        (run_sw_coil, 1.00, 1.00, -3.5, 1.0, 2.0, 0.72),
        (sw1, 0.98, 1.02, -7.0, -3.0, 9.0, 0.64),
        (run_sw_leap, 1.04, 0.96, -5.0, -7.0, 17.0, 0.73),
        (run_sw_leap, 1.08, 0.93, -1.5, -9.0, 22.0, 0.73),
        (run_sw_leap, 1.06, 0.95, 4.5, -7.0, 18.0, 0.73),
        (run_sw_leap, 1.00, 1.00, 10.0, -4.0, 10.0, 0.73),
        (sw3, 1.03, 0.96, 5.0, 0.0, 0.0, 0.64),
        (run_sw_coil, 1.08, 0.91, 3.5, 3.0, 0.0, 0.72),
        (run_sw_coil, 1.04, 0.95, 2.0, 3.5, 0.0, 0.72),
    ]
    frames["run"]["SW"] = []
    for i, (img, sx, sy, r, ox, hop, hr) in enumerate(run_sw_seq):
        fr, is_g = _warp_mochi_airborne(img, scale_x=sx, scale_y=sy, rotate_deg=r, offset_x=ox, hop_y=hop, target_h_ratio=hr, target_w_ratio=0.84)
        frames["run"]["SW"].append(fr)
        if not is_g:
            airborne_keys.add(("run", "SW", i))

    # S, NW, N rotary bounding run using genuine standing quadruped pairs with airborne flight arc!
    for v, pair in (("S", (s_l, s_r)), ("NW", (nw_a, nw_b)), ("N", (n_r, n_l))):
        p0, p1 = pair
        seq_spec = [
            (p0, 1.08, 0.90, 2.5, 0.0, 0.0),
            (p0, 0.98, 1.03, -2.5, -2.0, 5.0),
            (p0, 0.94, 1.07, -4.5, -3.0, 14.0),
            (p1, 0.93, 1.08, 1.5, 0.0, 19.0),
            (p1, 0.95, 1.06, 4.5, 3.0, 15.0),
            (p1, 1.02, 0.98, 2.0, 1.5, 5.0),
            (p1, 1.09, 0.89, -1.5, 0.0, 0.0),
            (p0, 1.04, 0.95, -2.0, -1.0, 0.0),
            (p0, 0.99, 1.02, 1.5, 0.0, 3.0),
            (p0, 1.05, 0.94, 2.0, 0.0, 0.0),
        ]
        frames["run"][v] = []
        for i, (img, sx, sy, r, ox, hop) in enumerate(seq_spec):
            fr, is_g = _warp_mochi_airborne(img, scale_x=sx, scale_y=sy, rotate_deg=r, offset_x=ox, hop_y=hop, target_h_ratio=0.74)
            frames["run"][v].append(fr)
            if not is_g:
                airborne_keys.add(("run", v, i))

    # 4. DRAG_TOY (4f x 5v @ 12fps = 20f): standing quadruped trotting & rolling mint yarn ball on the ground!
    drag_plates = {
        "S": [s_l, s_r, s_l, s_r],
        "SW": [sw0, sw1, sw2, sw3],
        "W": [heroes.get("dir_w", sw0), run_w_coil, heroes.get("dir_w", sw0), run_w_leap],
        "NW": [nw_a, nw_b, nw_a, nw_b],
        "N": [n_r, n_l, n_r, n_l],
    }
    prop_xy_by_view = {
        "S": (176.0, 198.0),
        "SW": (56.0, 198.0),
        "W": (52.0, 198.0),
        "NW": (64.0, 192.0),
        "N": (128.0, 190.0),
    }
    drag_curve = [(1.04, 0.96, 1.5, 1.5), (0.96, 1.04, -3.0, -2.5), (1.03, 0.97, 1.8, 1.5), (0.97, 1.03, -2.5, -1.5)]
    for v in CANONICAL_VIEWS_5:
        bx, by = prop_xy_by_view[v]
        seq = []
        for i, (sx, sy, r, ox) in enumerate(drag_curve):
            src = drag_plates[v][i]
            if v in ("S", "SW", "W"):
                src = _overlay_prop(src, yarn, (bx + ox * 1.4, by - abs(r) * 0.8), target_px=54.0, angle_deg=-(i * 90.0), prop_in_front=True)
            seq.append(
                _sanitize_chroma_spill(
                    warp_and_ground_sprite(
                        src, scale_x=sx, scale_y=sy, rotate_deg=r, offset_x=ox,
                        inner_hex=INNER_HEX, inner_px=0.9, outer_hex=OUTER_HEX, outer_px=3.4,
                        target_h_ratio=0.74, target_w_ratio=0.80,
                    )
                )
            )
        frames["drag_toy"][v] = seq

    # 5. SIT (3f @ 4fps): cozy cat loaf sitting
    frames["sit"]["S"] = [
        _sanitize_chroma_spill(warp_and_ground_sprite(idle_hero, scale_x=sx, scale_y=sy, rotate_deg=r, inner_hex=INNER_HEX, target_h_ratio=0.73))
        for (sx, sy, r) in [(1.04, 0.95, -1.0), (1.02, 0.97, 1.0), (1.05, 0.94, -0.5)]
    ]

    # 6. LOADING (6f @ 9fps): GENUINE Nano Banana 3 overhead mint yarn-ball juggle!
    juggle_hero = heroes.get("loading_juggle")
    if juggle_hero is not None:
        frames["loading"]["S"] = [
            _sanitize_chroma_spill(warp_and_ground_sprite(juggle_hero, scale_x=1.06, scale_y=0.93, rotate_deg=-3.0, inner_hex=INNER_HEX, target_h_ratio=0.79)),
            _sanitize_chroma_spill(warp_and_ground_sprite(juggle_hero, scale_x=0.94, scale_y=1.07, rotate_deg=2.5, inner_hex=INNER_HEX, target_h_ratio=0.80)),
            _sanitize_chroma_spill(warp_and_ground_sprite(juggle_hero, scale_x=1.02, scale_y=0.98, rotate_deg=-1.0, inner_hex=INNER_HEX, target_h_ratio=0.79)),
            _sanitize_chroma_spill(warp_and_ground_sprite(juggle_hero, flip_x=True, scale_x=1.06, scale_y=0.93, rotate_deg=3.0, inner_hex=INNER_HEX, target_h_ratio=0.79)),
            _sanitize_chroma_spill(warp_and_ground_sprite(juggle_hero, flip_x=True, scale_x=0.94, scale_y=1.07, rotate_deg=-2.5, inner_hex=INNER_HEX, target_h_ratio=0.80)),
            _sanitize_chroma_spill(warp_and_ground_sprite(juggle_hero, flip_x=True, scale_x=1.02, scale_y=0.98, rotate_deg=1.0, inner_hex=INNER_HEX, target_h_ratio=0.79)),
        ]
    else:
        frames["loading"]["S"] = [
            _sanitize_chroma_spill(warp_and_ground_sprite(voice_hero, scale_x=1.0, scale_y=1.0, inner_hex=INNER_HEX, target_h_ratio=0.78))
            for _ in range(6)
        ]

    # 7-8. LIE_DOWN & SLEEP (3f @ 4fps each)
    frames["lie_down"]["S"] = [
        _sanitize_chroma_spill(warp_and_ground_sprite(sleep_hero, scale_x=sx, scale_y=sy, rotate_deg=r, inner_hex=INNER_HEX, target_h_ratio=0.60, target_w_ratio=0.78))
        for (sx, sy, r) in [(0.97, 1.03, -1.5), (1.03, 0.97, 0.8), (1.01, 0.99, 0.0)]
    ]
    frames["sleep"]["S"] = [
        _sanitize_chroma_spill(warp_and_ground_sprite(sleep_hero, scale_x=sx, scale_y=sy, inner_hex=INNER_HEX, target_h_ratio=0.58, target_w_ratio=0.76))
        for (sx, sy) in [(1.00, 1.00), (1.04, 0.96), (1.02, 0.98)]
    ]

    # 9. WAKE_UP (5f @ 10fps): sleep -> surprised pop up -> land ready
    frames["wake_up"]["S"] = [
        _sanitize_chroma_spill(warp_and_ground_sprite(sleep_hero, scale_x=1.06, scale_y=0.92, inner_hex=INNER_HEX, target_h_ratio=0.58)),
        _sanitize_chroma_spill(warp_and_ground_sprite(voice_hero, scale_x=0.91, scale_y=1.10, rotate_deg=-5.0, inner_hex=INNER_HEX, target_h_ratio=0.78)),
        _sanitize_chroma_spill(warp_and_ground_sprite(voice_hero, scale_x=0.96, scale_y=1.05, rotate_deg=3.0, inner_hex=INNER_HEX, target_h_ratio=0.78)),
        _sanitize_chroma_spill(warp_and_ground_sprite(idle_hero, scale_x=1.05, scale_y=0.94, rotate_deg=-1.5, inner_hex=INNER_HEX, target_h_ratio=0.76)),
        _sanitize_chroma_spill(warp_and_ground_sprite(idle_hero, scale_x=1.00, scale_y=1.00, inner_hex=INNER_HEX, target_h_ratio=0.76)),
    ]

    # 10. STRETCH (5f @ 7fps): GENUINE Nano Banana 3 big arched cat bow stretch
    frames["stretch"]["S"] = [
        _sanitize_chroma_spill(warp_and_ground_sprite(idle_hero, scale_x=1.05, scale_y=0.94, inner_hex=INNER_HEX, target_h_ratio=0.74)),
        _sanitize_chroma_spill(warp_and_ground_sprite(stretch_hero, scale_x=0.99, scale_y=1.02, inner_hex=INNER_HEX, target_h_ratio=0.70, target_w_ratio=0.80)),
        _sanitize_chroma_spill(warp_and_ground_sprite(stretch_hero, scale_x=1.08, scale_y=0.92, rotate_deg=1.0, inner_hex=INNER_HEX, target_h_ratio=0.70, target_w_ratio=0.82)),
        _sanitize_chroma_spill(warp_and_ground_sprite(stretch_hero, scale_x=1.02, scale_y=0.98, inner_hex=INNER_HEX, target_h_ratio=0.70, target_w_ratio=0.80)),
        _sanitize_chroma_spill(warp_and_ground_sprite(idle_hero, scale_x=1.00, scale_y=1.00, inner_hex=INNER_HEX, target_h_ratio=0.76)),
    ]

    # 11-13. LEFT_PAW (10f @ 28fps), RIGHT_PAW (10f @ 28fps), BOTH_PAWS (12f @ 24fps) — SW cursor-targeted!
    frames["left_paw"]["S"] = []
    for i in range(10):
        fr, is_g = _render_mochi_click_sw(lib, heroes, "left_paw", i, 10)
        frames["left_paw"]["S"].append(fr)
        if not is_g:
            airborne_keys.add(("left_paw", "S", i))

    frames["right_paw"]["S"] = []
    for i in range(10):
        fr, is_g = _render_mochi_click_sw(lib, heroes, "right_paw", i, 10)
        frames["right_paw"]["S"].append(fr)
        if not is_g:
            airborne_keys.add(("right_paw", "S", i))

    frames["both_paws"]["S"] = []
    for i in range(12):
        fr, is_g = _render_mochi_click_sw(lib, heroes, "both_paws", i, 12)
        frames["both_paws"]["S"].append(fr)
        if not is_g:
            airborne_keys.add(("both_paws", "S", i))

    # 14. ROLL (16f @ 24fps, S): True 3D-style side-3/4 (yaw ~62 deg) forward-somersault Mochi calico ball!
    # >= 12 frames automatically engages Track D elastic scroll-roll & guaranteed upright finish-out!
    frames["roll"]["S"] = [_render_mochi_roll_3d(lib, i, 16) for i in range(16)]
    for i in range(16):
        airborne_keys.add(("roll", "S", i))

    # 15. VOICE (5f @ 9fps): GENUINE open-mouth happy MEOW
    frames["voice"]["S"] = [
        _sanitize_chroma_spill(warp_and_ground_sprite(voice_hero, scale_x=1.07, scale_y=0.92, rotate_deg=-3.5, inner_hex=INNER_HEX, target_h_ratio=0.76)),
        _sanitize_chroma_spill(warp_and_ground_sprite(voice_hero, scale_x=0.94, scale_y=1.08, rotate_deg=-2.5, inner_hex=INNER_HEX, target_h_ratio=0.79)),
        _sanitize_chroma_spill(warp_and_ground_sprite(voice_hero, scale_x=1.04, scale_y=1.02, rotate_deg=3.5, inner_hex=INNER_HEX, target_h_ratio=0.79)),
        _sanitize_chroma_spill(warp_and_ground_sprite(voice_hero, scale_x=0.97, scale_y=1.04, rotate_deg=-1.8, inner_hex=INNER_HEX, target_h_ratio=0.78)),
        _sanitize_chroma_spill(warp_and_ground_sprite(voice_hero, scale_x=1.00, scale_y=1.00, rotate_deg=0.0, inner_hex=INNER_HEX, target_h_ratio=0.77)),
    ]

    # 16. PURR_TURN (10f @ 12fps): smooth 360-degree happy kitty turnaround
    def _flip_h(arr: np.ndarray) -> np.ndarray:
        return np.ascontiguousarray(arr[:, ::-1, :])

    purr_steps: list[tuple[str, bool, float, float, float, float]] = [
        ("S", False, 1.03, 0.97, -3.0, 0.0),
        ("SW", False, 0.96, 1.04, -3.0, -2.0),
        ("W", False, 0.94, 1.06, -4.0, -2.0),
        ("NW", False, 0.96, 1.04, -2.0, 0.0),
        ("N", False, 0.97, 1.03, 0.0, 0.0),
        ("NW", True, 0.96, 1.04, -2.0, -1.0),
        ("W", True, 0.94, 1.06, -4.0, -2.0),
        ("SW", True, 0.96, 1.04, -3.0, -2.0),
        ("S", False, 1.05, 0.95, 2.0, 0.0),
        ("S", False, 1.00, 1.00, 0.0, 0.0),
    ]
    frames["purr_turn"]["S"] = [
        _flip_h(_render_mochi_directional(parts, heroes, view, sx=sx, sy=sy, rot=rot, offset_x=ox))
        if fl
        else _render_mochi_directional(parts, heroes, view, sx=sx, sy=sy, rot=rot, offset_x=ox)
        for (view, fl, sx, sy, rot, ox) in purr_steps
    ]

    # 17. SPIN_FALL (12f @ 14fps): full 360-degree dizzy whirlwind spin -> stagger -> paws-up tongue-out dizzy flop!
    sp_dizzy = heroes.get("spin_dizzy")
    sp_flat = heroes.get("spin_fall_flat")
    if sp_dizzy is not None and sp_flat is not None:
        frames["spin_fall"]["S"] = [
            _sanitize_chroma_spill(warp_and_ground_sprite(sp_dizzy, scale_x=1.04, scale_y=0.96, rotate_deg=-8.0, inner_hex=INNER_HEX, target_h_ratio=0.76)),
            _render_mochi_directional(parts, heroes, "SW", sx=0.94, sy=1.06, rot=-7.0, offset_x=-2.0),
            _render_mochi_directional(parts, heroes, "W", sx=0.92, sy=1.08, rot=-10.0, offset_x=-3.0),
            _render_mochi_directional(parts, heroes, "NW", sx=0.94, sy=1.06, rot=-7.0, offset_x=-1.0),
            _render_mochi_directional(parts, heroes, "N", sx=0.96, sy=1.04, rot=0.0, offset_x=0.0),
            _flip_h(_render_mochi_directional(parts, heroes, "NW", sx=0.94, sy=1.06, rot=-7.0, offset_x=-1.0)),
            _flip_h(_render_mochi_directional(parts, heroes, "W", sx=0.92, sy=1.08, rot=-10.0, offset_x=-3.0)),
            _sanitize_chroma_spill(warp_and_ground_sprite(sp_dizzy, scale_x=0.96, scale_y=1.05, rotate_deg=-14.0, inner_hex=INNER_HEX, target_h_ratio=0.76)),
            _sanitize_chroma_spill(warp_and_ground_sprite(sp_dizzy, flip_x=True, scale_x=1.05, scale_y=0.94, rotate_deg=16.0, inner_hex=INNER_HEX, target_h_ratio=0.74)),
            _sanitize_chroma_spill(warp_and_ground_sprite(sp_flat, scale_x=1.14, scale_y=0.84, rotate_deg=-4.0, inner_hex=INNER_HEX, target_h_ratio=0.62, target_w_ratio=0.82)),
            _sanitize_chroma_spill(warp_and_ground_sprite(sp_flat, scale_x=0.98, scale_y=1.02, rotate_deg=2.5, inner_hex=INNER_HEX, target_h_ratio=0.62, target_w_ratio=0.80)),
            _sanitize_chroma_spill(warp_and_ground_sprite(sp_flat, scale_x=1.00, scale_y=1.00, rotate_deg=0.0, inner_hex=INNER_HEX, target_h_ratio=0.62, target_w_ratio=0.80)),
        ]
    else:
        dizzy_flop = _add_dizzy_spiral_eyes(roll_hero)
        frames["spin_fall"]["S"] = [
            _sanitize_chroma_spill(warp_and_ground_sprite(dizzy_flop, scale_x=1.0, scale_y=1.0, inner_hex=INNER_HEX, target_h_ratio=0.66, target_w_ratio=0.78))
            for _ in range(12)
        ]

    return frames, airborne_keys


def _bake_mochi_acts(heroes: dict[str, np.ndarray]) -> dict[str, dict[str, list[np.ndarray]]]:
    """Author all 7 canonical autonomous acts from Mochi Cat's Nano Banana 3 turnaround & hero art."""
    idle_views = {
        "S": heroes["idle_sit"],
        "SW": heroes["paw_swipe"],
        "W": heroes.get("dir_w", heroes["paw_swipe"]),
        "NW": heroes.get("dir_nw", heroes.get("dir_n", heroes["idle_sit"])),
        "N": heroes.get("dir_n", heroes["idle_sit"]),
    }
    paw_r = np.ascontiguousarray(heroes["paw_swipe"][:, ::-1, :])
    acts = bake_canonical_acts(
        idle_views,
        happy_pose=heroes.get("voice_meow", heroes["idle_sit"]),
        sit_pose=heroes["idle_sit"],
        paw_left_pose=heroes["paw_swipe"],
        paw_right_pose=paw_r,
        stretch_pose=heroes.get("stretch_cat", heroes["idle_sit"]),
        surprised_pose=heroes.get("voice_meow", heroes["idle_sit"]),
        cheeky_pose=heroes["paw_swipe"],
        canvas_size=256,
        baseline_y=224,
        inner_hex=INNER_HEX,
        inner_px=0.9,
        outer_hex=OUTER_HEX,
        outer_px=3.4,
        target_h_ratio=0.76,
        target_w_ratio=0.80,
    )
    for act_id, dmap in acts.items():
        for d, seq in dmap.items():
            dmap[d] = [_sanitize_chroma_spill(fr) for fr in seq]
    return acts


def _build_mochi_rig_json(has_back_parts: bool) -> dict[str, Any]:
    bones = [
        {"id": "root", "parent": None, "x": 128, "y": 224, "length": 0, "rotationDeg": 0, "scaleX": 1, "scaleY": 1, "colorHex": "#F59E0B"},
        {"id": "pelvis", "parent": "root", "x": 0, "y": -24, "length": 18, "rotationDeg": -90, "scaleX": 1, "scaleY": 1, "colorHex": "#F59E0B"},
        {"id": "spine", "parent": "pelvis", "x": 0, "y": -20, "length": 20, "rotationDeg": -90, "scaleX": 1, "scaleY": 1, "colorHex": "#F59E0B"},
        {"id": "chest", "parent": "spine", "x": 0, "y": -18, "length": 16, "rotationDeg": -90, "scaleX": 1, "scaleY": 1, "colorHex": "#F59E0B"},
        {"id": "neck", "parent": "chest", "x": 0, "y": -12, "length": 10, "rotationDeg": -90, "scaleX": 1, "scaleY": 1, "colorHex": "#F59E0B"},
        {"id": "head", "parent": "neck", "x": 0, "y": -18, "length": 34, "rotationDeg": -90, "scaleX": 1, "scaleY": 1, "colorHex": "#F59E0B"},
        {"id": "ear_l_base", "parent": "head", "x": -24, "y": -26, "length": 20, "rotationDeg": -120, "scaleX": 1, "scaleY": 1, "colorHex": "#FB923C"},
        {"id": "ear_l_tip", "parent": "ear_l_base", "x": -10, "y": -18, "length": 14, "rotationDeg": -125, "scaleX": 1, "scaleY": 1, "colorHex": "#FB923C"},
        {"id": "ear_r_base", "parent": "head", "x": 24, "y": -26, "length": 20, "rotationDeg": -60, "scaleX": 1, "scaleY": 1, "colorHex": "#F472B6"},
        {"id": "ear_r_tip", "parent": "ear_r_base", "x": 10, "y": -18, "length": 14, "rotationDeg": -55, "scaleX": 1, "scaleY": 1, "colorHex": "#F472B6"},
        {"id": "arm_l_shoulder", "parent": "chest", "x": -22, "y": 4, "length": 16, "rotationDeg": 125, "scaleX": 1, "scaleY": 1, "colorHex": "#34D399"},
        {"id": "arm_l_paw", "parent": "arm_l_shoulder", "x": -6, "y": 14, "length": 14, "rotationDeg": 100, "scaleX": 1, "scaleY": 1, "colorHex": "#34D399"},
        {"id": "arm_r_shoulder", "parent": "chest", "x": 22, "y": 4, "length": 16, "rotationDeg": 55, "scaleX": 1, "scaleY": 1, "colorHex": "#34D399"},
        {"id": "arm_r_paw", "parent": "arm_r_shoulder", "x": 6, "y": 14, "length": 14, "rotationDeg": 80, "scaleX": 1, "scaleY": 1, "colorHex": "#34D399"},
        {"id": "leg_l_hip", "parent": "pelvis", "x": -18, "y": 8, "length": 14, "rotationDeg": 115, "scaleX": 1, "scaleY": 1, "colorHex": "#38BDF8"},
        {"id": "leg_l_foot", "parent": "leg_l_hip", "x": -6, "y": 14, "length": 12, "rotationDeg": 180, "scaleX": 1, "scaleY": 1, "colorHex": "#38BDF8"},
        {"id": "leg_r_hip", "parent": "pelvis", "x": 18, "y": 8, "length": 14, "rotationDeg": 65, "scaleX": 1, "scaleY": 1, "colorHex": "#38BDF8"},
        {"id": "leg_r_foot", "parent": "leg_r_hip", "x": 6, "y": 14, "length": 12, "rotationDeg": 0, "scaleX": 1, "scaleY": 1, "colorHex": "#38BDF8"},
        {"id": "tail_base", "parent": "pelvis", "x": 26, "y": 0, "length": 22, "rotationDeg": -35, "scaleX": 1, "scaleY": 1, "colorHex": "#A78BFA"},
        {"id": "tail_tip", "parent": "tail_base", "x": 18, "y": -22, "length": 22, "rotationDeg": -65, "scaleX": 1, "scaleY": 1, "colorHex": "#A78BFA"},
    ]

    springs = [
        {"boneId": "ear_l_base", "stiffness": 240, "damping": 18, "mass": 0.8, "gravityScale": 0.15, "velocityInfluence": 0.18, "minAngleDeg": -22, "maxAngleDeg": 22},
        {"boneId": "ear_r_base", "stiffness": 240, "damping": 18, "mass": 0.8, "gravityScale": 0.15, "velocityInfluence": 0.18, "minAngleDeg": -22, "maxAngleDeg": 22},
        {"boneId": "tail_base", "stiffness": 150, "damping": 11, "mass": 0.9, "gravityScale": 0.25, "velocityInfluence": 0.36, "minAngleDeg": -45, "maxAngleDeg": 45},
        {"boneId": "tail_tip", "stiffness": 120, "damping": 9, "mass": 0.6, "gravityScale": 0.30, "velocityInfluence": 0.45, "minAngleDeg": -60, "maxAngleDeg": 60},
    ]

    expressions = {
        "neutral": {"label": {"vi": "Êm dịu", "en": "Cozy"}, "overlayImage": None, "eyeScaleY": 1.0, "browAngleDeg": 0, "mouthShape": "smile", "blinkEnabled": True, "blushAlpha": 0.25},
        "happy_purr": {"label": {"vi": "Gừ gừ vui", "en": "Happy Purr"}, "overlayImage": None, "eyeScaleY": 0.22, "browAngleDeg": -4, "mouthShape": "open_happy", "blinkEnabled": False, "blushAlpha": 0.55},
        "puppy_plead": {"label": {"vi": "Nũng nịu", "en": "Pleading"}, "overlayImage": None, "eyeScaleY": 1.25, "browAngleDeg": -10, "mouthShape": "plead", "blinkEnabled": True, "blushAlpha": 0.3},
        "cheeky": {"label": {"vi": "Tinh ranh", "en": "Playful"}, "overlayImage": None, "eyeScaleY": 0.92, "browAngleDeg": 8, "mouthShape": "smirk_teeth", "blinkEnabled": True, "blushAlpha": 0.2},
        "chaotic_rage": {"label": {"vi": "Xù lông", "en": "Spicy Cat"}, "overlayImage": None, "eyeScaleY": 0.85, "browAngleDeg": 22, "mouthShape": "shout", "blinkEnabled": False, "blushAlpha": 0.0},
        "sleepy": {"label": {"vi": "Lim dim", "en": "Sleepy"}, "overlayImage": None, "eyeScaleY": 0.1, "browAngleDeg": -4, "mouthShape": "sleep", "blinkEnabled": False, "blushAlpha": 0.3},
        "surprised": {"label": {"vi": "Giật nảy", "en": "Startled"}, "overlayImage": None, "eyeScaleY": 1.35, "browAngleDeg": -14, "mouthShape": "o_surprise", "blinkEnabled": False, "blushAlpha": 0.0},
        "dizzy": {"label": {"vi": "Quay mòng", "en": "Dizzy"}, "overlayImage": None, "eyeScaleY": 1.0, "browAngleDeg": 8, "mouthShape": "wobbly", "blinkEnabled": False, "blushAlpha": 0.25},
    }

    head_part: dict[str, Any] = {
        "id": "head",
        "boneId": "head",
        "image": "parts/head.png",
        "width": 122,
        "height": 110,
        "pivotX": 0.5,
        "pivotY": 0.65,
        "offsetX": 0,
        "offsetY": 0,
    }
    body_part: dict[str, Any] = {
        "id": "body",
        "boneId": "spine",
        "image": "parts/body.png",
        "width": 116,
        "height": 110,
        "pivotX": 0.5,
        "pivotY": 0.72,
        "offsetX": 0,
        "offsetY": 12,
    }
    if has_back_parts:
        head_part["imagesByView"] = {"S": "parts/head.png", "SW": "parts/head.png", "NW": "parts/head_n.png", "N": "parts/head_n.png"}
        body_part["imagesByView"] = {"S": "parts/body.png", "SW": "parts/body.png", "NW": "parts/body_n.png", "N": "parts/body_n.png"}

    parts = [
        {"id": "tail", "boneId": "tail_base", "image": "parts/tail.png", "width": 72, "height": 76, "pivotX": 0.18, "pivotY": 0.82, "offsetX": 4, "offsetY": -4},
        body_part,
        {"id": "arm_l", "boneId": "arm_l_shoulder", "image": "parts/arm_l.png", "width": 42, "height": 56, "pivotX": 0.5, "pivotY": 0.18, "offsetX": -2, "offsetY": 4},
        {"id": "arm_r", "boneId": "arm_r_shoulder", "image": "parts/arm_r.png", "width": 42, "height": 56, "pivotX": 0.5, "pivotY": 0.18, "offsetX": 2, "offsetY": 4},
        {"id": "ear_l", "boneId": "ear_l_base", "image": "parts/ear_l.png", "width": 56, "height": 56, "pivotX": 0.6, "pivotY": 0.85, "offsetX": 0, "offsetY": 0},
        {"id": "ear_r", "boneId": "ear_r_base", "image": "parts/ear_r.png", "width": 56, "height": 56, "pivotX": 0.4, "pivotY": 0.85, "offsetX": 0, "offsetY": 0},
        head_part,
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
        loop = st in {"idle", "walk", "run", "sit", "loading", "lie_down", "sleep", "drag_toy", "roll"}
        animations[st] = {
            "fps": 60,
            "loop": loop,
            "durationMs": 520 if st in ("walk", "run", "drag_toy") else 900,
            "expression": "happy_purr" if st in ("purr_turn", "roll", "stretch") else "sleepy" if st in ("sleep", "lie_down") else "dizzy" if st == "spin_fall" else "neutral",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"spine": {"y": 0, "scaleX": 1.0, "scaleY": 1.0}, "tail_base": {"rotationDeg": -10}}},
                {"t": 0.5, "bones": {"spine": {"y": -5 if st in ("walk", "run") else -2, "scaleX": 0.97, "scaleY": 1.04}, "tail_base": {"rotationDeg": 16}}},
                {"t": 1.0, "bones": {"spine": {"y": 0, "scaleX": 1.0, "scaleY": 1.0}, "tail_base": {"rotationDeg": -10}}},
            ],
        }

    return {
        "schemaVersion": "1.0.0",
        "skinId": "mochi-cat",
        "canvasSize": {"width": 256, "height": 256, "baselineY": 224},
        "bones": bones,
        "springs": springs,
        "expressions": expressions,
        "parts": parts,
        "zOrderByView": z_order,
        "animations": animations,
    }


def _build_mochi_manifest_json(
    frames_nested: dict[str, dict[str, list[np.ndarray]]],
    manifest_acts: dict[str, Any] | None = None,
) -> dict[str, Any]:
    action_labels = {
        "idle": {"vi": "Thư giãn", "en": "Lounge"},
        "walk": {"vi": "Rón rén", "en": "Trot"},
        "run": {"vi": "Phóng nhanh", "en": "Zoomies"},
        "sit": {"vi": "Ngồi bánh mì", "en": "Cat loaf"},
        "loading": {"vi": "Tung cuộn len", "en": "Juggle yarn"},
        "lie_down": {"vi": "Nằm ườn", "en": "Lie down"},
        "sleep": {"vi": "Cuộn tròn ngủ", "en": "Cat nap"},
        "wake_up": {"vi": "Vươn mình dậy", "en": "Wake up"},
        "stretch": {"vi": "Duỗi lưng mèo", "en": "Big stretch"},
        "left_paw": {"vi": "Vả tay trái", "en": "Left paw"},
        "right_paw": {"vi": "Vả tay phải", "en": "Right paw"},
        "both_paws": {"vi": "Cào hai tay", "en": "Double swipe"},
        "drag_toy": {"vi": "Đuổi cuộn len", "en": "Chase yarn"},
        "roll": {"vi": "Cuộn lăn tròn", "en": "Mochi roll"},
        "voice": {"vi": "Meo meo", "en": "Meow"},
        "purr_turn": {"vi": "Gừ gừ xoay", "en": "Purr & turn"},
        "spin_fall": {"vi": "Lăn kềnh choáng", "en": "Dizzy flop"},
    }

    # All 17 states use the trimmed sticker atlas ("sheet") for parity with all 13 other skins
    # (no mode-switch jump between rig parts and sheet art), while rig.json + parts stay synced.
    sheet_states = set(CANONICAL_STATES)
    directional_states = {"idle", "walk", "run", "drag_toy"}
    loop_states = {"idle", "walk", "run", "sit", "loading", "lie_down", "sleep", "drag_toy", "roll"}
    state_meta = {
        "idle": ("neutral", "none", None, 8),
        "walk": ("neutral", "none", "step", 18),
        "run": ("cheeky", "dust", "step", 24),
        "sit": ("puppy_plead", "none", None, 4),
        "loading": ("cheeky", "none", "loading", 9),
        "lie_down": ("sleepy", "none", None, 4),
        "sleep": ("sleepy", "zzz", "sleep", 4),
        "wake_up": ("surprised", "none", "wake_up", 10),
        "stretch": ("happy_purr", "none", None, 7),
        "left_paw": ("cheeky", "impact_left", "left_paw", 28),
        "right_paw": ("cheeky", "impact_right", "right_paw", 28),
        "both_paws": ("chaotic_rage", "impact_both", "both_paws", 24),
        "drag_toy": ("cheeky", "none", "drag_toy", 12),
        "roll": ("happy_purr", "none", "roll", 24),
        "voice": ("happy_purr", "speech_bubble", "voice", 9),
        "purr_turn": ("happy_purr", "hearts", "purr_turn", 12),
        "spin_fall": ("dizzy", "stars", "spin_fall", 14),
    }

    animations: dict[str, Any] = {}
    for st in CANONICAL_STATES:
        expr, eff, snd, sheet_fps = state_meta[st]
        is_sheet = st in sheet_states
        is_dir = st in directional_states
        anim_obj: dict[str, Any] = {
            "mode": "sheet" if is_sheet else "rig",
            "fps": sheet_fps if is_sheet else 60,
            "loop": st in loop_states,
            "frameCount": len(frames_nested[st]["S"]),
            "directional": is_dir,
            "directions": list(CANONICAL_VIEWS_5) if is_dir else ["S"],
            "expression": expr,
            "effect": eff,
        }
        if is_dir:
            anim_obj["mirrorMap"] = dict(MIRROR_MAP)
        if snd:
            anim_obj["sound"] = snd
        animations[st] = anim_obj

    return {
        "schemaVersion": "1.0.0",
        "id": "mochi-cat",
        "version": "1.0.0",
        "author": "MyCursorPet",
        "license": "MIT",
        "tags": ["cat", "calico", "mochi", "chibi", "sticker"],
        "name": {"vi": "Mochi Cat (Mèo Tam Thể)", "en": "Mochi Cat"},
        "description": {
            "vi": "Mèo tam thể kem-caramel tròn ủm mê vờn cuộn len bạc hà — skin gốc chứng minh nạp đa skin 0 sửa code!",
            "en": "Plump cream-and-caramel calico kitten obsessed with a mint yarn ball — original zero-code multi-skin pack!",
        },
        "accentColorHex": "#F59E0B",
        "avatar": "preview/avatar.png",
        "defaultMode": "companion",
        "companionOffsetPx": dict(DEFAULT_COMPANION_OFFSET_PX),
        "hotspotAnchor": {"x": 0.5, "y": 0.88},
        "displaySizePx": 64,
        "outlineTheme": {
            "innerHex": INNER_HEX,
            "outerHex": OUTER_HEX,
            "innerWidthPx": 1.5,
            "outerWidthPx": 3,
            "shadowRgba": "rgba(15, 23, 42, 0.16)",
        },
        "atlasPath": "atlas/atlas.json",
        "rigPath": "rig/rig.json",
        "prop": {
            "id": "yarn-ball",
            "label": {"vi": "Cuộn len bạc hà", "en": "Mint Yarn Ball"},
            "icon": "props/yarn_icon.png",
            "sprite": "props/yarn.png",
            "displaySizePx": 38,
            "anchor": {"x": 0.5, "y": 0.5},
        },
        "actionLabels": action_labels,
        "speechLines": {
            "vi": ["MEO~", "GỪ GỪ~", "CUỘN LEN KÌA!", "NGOAN NÈ!"],
            "en": ["MEOW~", "PURR~", "YARN BALL!", "NAP TIME!"],
        },
        "stateSpeechLines": {
            "voice": {"vi": ["MEO MEO~", "GỪ GỪ~"], "en": ["MEOW~", "PURR~"]},
            "drag_toy": {"vi": ["BẮT CUỘN LEN!", "MEO!"], "en": ["GOT THE YARN!", "MEOW!"]},
            "sleep": {"vi": ["Khò khò...", "Zzz~"], "en": ["Purr...", "Zzz~"]},
        },
        "soundSynthPreset": "cat",
        "volumeScale": 0.85,
        "sounds": {
            "voice": "sounds/voice.wav",
            "left_paw": "sounds/left_paw.wav",
            "right_paw": "sounds/right_paw.wav",
            "both_paws": "sounds/both_paws.wav",
            "purr_turn": "sounds/purr_turn.wav",
            "spin_fall": "sounds/spin_fall.wav",
            "roll": "sounds/roll.wav",
            "sleep": "sounds/sleep.wav",
            "wake_up": "sounds/wake_up.wav",
            "drag_toy": "sounds/drag_toy.wav",
            "loading": "sounds/loading.wav",
            "step": "sounds/step.wav",
        },
        **({"acts": manifest_acts} if manifest_acts else {}),
        "animations": animations,
    }


def _count_chroma_spill(rgba: np.ndarray) -> tuple[int, int]:
    """Count residual chroma-green and chroma-violet edge/under-sticker spill pixels."""
    alpha = rgba[..., 3]
    rgb = rgba[..., :3].astype(np.int32)
    fg = (alpha >= ALPHA_CUTOFF_DEFAULT).astype(np.uint8)
    dist_in = cv2.distanceTransform(fg, cv2.DIST_L2, 5)
    outer = (fg > 0) & (dist_in <= 4.0)
    solid = (alpha >= 200).astype(np.uint8)
    dist_s = cv2.distanceTransform(solid, cv2.DIST_L2, 5)
    under = (solid > 0) & (dist_s <= 10.0)
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    g_outer = outer & ((g - np.maximum(r, b)) > 48) & (g > 120)
    g_under = under & (
        (((g - np.maximum(r, b)) > 75) & (g > 205) & (np.abs(r - b) <= 45))
        | (((g - np.maximum(r, b)) > 110) & (g > 180) & (np.abs(r - b) <= 30))
    )
    v_outer = outer & ((b - g) > 75) & ((r - g) > 35) & (b > 150)
    v_under = under & ((b - g) > 85) & ((r - g) > 25) & (b > 185)
    return int(np.sum(g_outer | g_under)), int(np.sum(v_outer | v_under))


def build_mochi_cat() -> dict[str, Any]:
    parts, heroes = _extract_mochi_assets()
    generate_skin_sounds("mochi-cat", SOUNDS_DIR)
    frames_nested, airborne_keys = _bake_mochi_17(parts, heroes)
    acts_frames = _bake_mochi_acts(heroes)

    # Trimmed atlas (4px pad) shrinks untrimmed 3584x3584 (49M) -> ~2500x2480 so Windows keeps crisp 96px rendering!
    atlas_meta = pack_core_spec_atlas("mochi-cat", frames_nested, ATLAS_DIR, trim_pad=4)
    acts_atlas_meta, manifest_acts = pack_acts_for_skin("mochi-cat", acts_frames, ATLAS_DIR, pad=4)

    rig_doc = _build_mochi_rig_json(has_back_parts=("head_n" in parts))
    (RIG_DIR / "rig.json").write_text(json.dumps(rig_doc, indent=2, ensure_ascii=False), encoding="utf-8")

    manifest_doc = _build_mochi_manifest_json(frames_nested, manifest_acts=manifest_acts)
    (SKIN_DIR / "manifest.json").write_text(json.dumps(manifest_doc, indent=2, ensure_ascii=False), encoding="utf-8")

    contact_path = render_all17_contact_sheet(
        "Mochi Cat", frames_nested, PREVIEW_DIR / "all17_contact_sheet.png", inner_hex=INNER_HEX
    )

    qc_samples_dir = PREVIEW_DIR / "qc_samples"
    qc_samples_dir.mkdir(parents=True, exist_ok=True)
    rep_items = [
        ("idle_S", frames_nested["idle"]["S"][0], True),
        ("walk_W", frames_nested["walk"]["W"][1], True),
        ("walk_N", frames_nested["walk"]["N"][1], True),
        ("stretch", frames_nested["stretch"]["S"][2], True),
        ("both_paws", frames_nested["both_paws"]["S"][6], True),
        ("voice", frames_nested["voice"]["S"][1], True),
        ("loading", frames_nested["loading"]["S"][1], True),
        ("roll", frames_nested["roll"]["S"][4], False),
        ("spin_fall", frames_nested["spin_fall"]["S"][9], True),
    ]
    proof_inputs: list[tuple[str, str | Path, bool]] = []
    qc_results = []
    for lbl, arr, grounded in rep_items:
        p = save_rgba(arr, qc_samples_dir / f"{lbl}.png")
        r = inspect_sprite(p, grounded=grounded, target_baseline_y=224)
        qc_results.append(
            {
                "label": lbl,
                "passed": r.passed,
                "baseline_error_px": r.baseline_error_px,
                "noise_lt_16": r.noise_pixels_lt_16,
                "spill": r.chroma_green_spill_pixels + r.chroma_violet_spill_pixels + r.interior_chroma_pocket_pixels,
                "failures": r.failures,
            }
        )
        if lbl in ("idle_S", "walk_W", "walk_N", "both_paws", "loading"):
            proof_inputs.append((lbl, p, grounded))

    proof_inputs.append(("yarn_prop", PROPS_DIR / "yarn.png", False))
    r_yarn = inspect_sprite(PROPS_DIR / "yarn.png", grounded=False, target_baseline_y=None)
    qc_results.append(
        {
            "label": "yarn_prop",
            "passed": r_yarn.passed,
            "noise_lt_16": r_yarn.noise_pixels_lt_16,
            "spill": r_yarn.chroma_green_spill_pixels + r_yarn.chroma_violet_spill_pixels + r_yarn.interior_chroma_pocket_pixels,
            "failures": r_yarn.failures,
        }
    )

    total_checked = 0
    total_noise = 0
    max_drift = 0
    clipped_count = 0
    total_green_spill = 0
    total_violet_spill = 0
    for anim, dir_map in frames_nested.items():
        for d, seq in dir_map.items():
            for idx, fr in enumerate(seq):
                total_checked += 1
                a = fr[..., 3]
                total_noise += int(np.sum((a > 0) & (a < ALPHA_CUTOFF_DEFAULT)))
                if np.any(a[0, :] > 0) or np.any(a[-1, :] > 0) or np.any(a[:, 0] > 0) or np.any(a[:, -1] > 0):
                    clipped_count += 1
                if (anim, d, idx) not in airborne_keys:
                    solid_ys = np.where(a >= 200)[0]
                    if solid_ys.size > 0:
                        max_drift = max(max_drift, abs(int(solid_ys.max()) - 224))
                gs, vs = _count_chroma_spill(fr)
                total_green_spill += gs
                total_violet_spill += vs

    acts_checked = 0
    acts_noise = 0
    acts_clipped = 0
    acts_grounded_max_drift = 0
    acts_green_spill = 0
    acts_violet_spill = 0
    airborne_indices = {"pounce": {3, 4, 5, 6, 7}, "startle": {1, 2, 3, 4, 5}}
    for act_id, dir_map in acts_frames.items():
        air_set = airborne_indices.get(act_id, set())
        for d, seq in dir_map.items():
            for idx, fr in enumerate(seq):
                acts_checked += 1
                a = fr[..., 3]
                acts_noise += int(np.sum((a > 0) & (a < ALPHA_CUTOFF_DEFAULT)))
                if np.any(a[0, :] > 0) or np.any(a[-1, :] > 0) or np.any(a[:, 0] > 0) or np.any(a[:, -1] > 0):
                    acts_clipped += 1
                if idx not in air_set:
                    solid_ys = np.where(a >= 200)[0]
                    if solid_ys.size > 0:
                        acts_grounded_max_drift = max(acts_grounded_max_drift, abs(int(solid_ys.max()) - 224))
                gs, vs = _count_chroma_spill(fr)
                acts_green_spill += gs
                acts_violet_spill += vs

    proof_path = render_four_bg_proof(
        proof_inputs,
        PREVIEW_DIR / "qc_4bg.png",
        title="Mochi Cat (Skin #2) — 4-Background Proof (Idle · Walk W · Walk N · Both Paws · Loading · Yarn)",
        parts_strip=[(p.stem, p) for p in sorted(PARTS_DIR.glob("*.png"))],
        parts_strip_title="Mochi Cat Modular Rig Parts (front + genuine back N parts)",
    )

    asset_audit = audit_skin_assets(SKIN_DIR)
    paw_baseline_qc = inspect_paw_and_baseline(SKIN_DIR)

    petpack_path = create_petpack_zip(SKIN_DIR, PREVIEW_DIR / "mochi-cat.petpack", web_only=False)
    petpack_web_path = create_petpack_zip(SKIN_DIR, PREVIEW_DIR / "mochi-cat-web.petpack", web_only=True)

    val_proc = subprocess.run(
        ["node", str(REPO_ROOT / "packages" / "core-spec" / "validate.mjs"), "--skin", str(SKIN_DIR)],
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
    )

    def _rel(p: Path) -> str:
        return p.resolve().relative_to(REPO_ROOT.resolve()).as_posix()

    atlas_meta_portable = dict(atlas_meta)
    atlas_meta_portable["jsonPath"] = _rel(ATLAS_DIR / "atlas.json")
    acts_meta_portable = dict(acts_atlas_meta)
    acts_meta_portable["jsonPath"] = _rel(ATLAS_DIR / "acts.json")

    all_frames_passed = (
        total_noise == 0
        and clipped_count == 0
        and max_drift <= 2
        and total_green_spill == 0
        and total_violet_spill == 0
        and acts_noise == 0
        and acts_clipped == 0
        and acts_grounded_max_drift <= 2
        and acts_green_spill == 0
        and acts_violet_spill == 0
    )
    sample_qc_passed = all(bool(item["passed"]) for item in qc_results)

    summary = {
        "skin": "mochi-cat",
        "atlas": atlas_meta_portable,
        "acts_atlas": acts_meta_portable,
        "all_frames_qc": {
            "passed": all_frames_passed,
            "total_frames_verified": total_checked,
            "total_alpha_noise_lt_16": total_noise,
            "clipped_frames": clipped_count,
            "max_baseline_drift_px": max_drift,
            "chroma_green_spill_pixels": total_green_spill,
            "chroma_violet_spill_pixels": total_violet_spill,
            "acts_frames_verified": acts_checked,
            "acts_alpha_noise_lt_16": acts_noise,
            "acts_clipped_frames": acts_clipped,
            "acts_grounded_max_baseline_drift_px": acts_grounded_max_drift,
            "acts_chroma_green_spill_pixels": acts_green_spill,
            "acts_chroma_violet_spill_pixels": acts_violet_spill,
        },
        "skin_assets_audit": asset_audit,
        "paw_and_baseline_qc": paw_baseline_qc,
        "sample_qc": qc_results,
        "contact_sheet": _rel(contact_path),
        "qc_4bg": _rel(proof_path),
        "petpack": _rel(petpack_path),
        "petpack_web": _rel(petpack_web_path),
        "petpack_bytes": petpack_path.stat().st_size,
        "petpack_web_bytes": petpack_web_path.stat().st_size,
        "core_spec_validator_exit": val_proc.returncode,
        "core_spec_validator_out": "PASS skin validation: skins/mochi-cat" if val_proc.returncode == 0 else (val_proc.stdout + val_proc.stderr).strip(),
    }
    (PREVIEW_DIR / "qc_report.json").write_text(json.dumps(summary, indent=2, ensure_ascii=False), encoding="utf-8")
    print(json.dumps(summary, indent=2, ensure_ascii=False))

    qc_failures: list[str] = []
    if not all_frames_passed:
        qc_failures.append(f"all_frames_qc failed: {summary['all_frames_qc']}")
    if not sample_qc_passed:
        bad = [item for item in qc_results if not item["passed"]]
        qc_failures.append(f"sample_qc failed: {bad}")
    if not asset_audit["passed"]:
        qc_failures.append(f"skin_assets_audit failed: {asset_audit['failures']}")
    if not paw_baseline_qc["passed"]:
        qc_failures.append(f"paw_and_baseline_qc failed: {paw_baseline_qc['failures']}")
    if val_proc.returncode != 0:
        qc_failures.append(f"core_spec validator failed (exit {val_proc.returncode}): {summary['core_spec_validator_out']}")
    if qc_failures:
        raise RuntimeError("Mochi Cat QC enforcement failed:\n- " + "\n- ".join(qc_failures))
    return summary


if __name__ == "__main__":
    build_mochi_cat()
