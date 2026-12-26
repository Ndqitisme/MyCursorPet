"""Build complete, core-spec-validated Snowball skin pack (skins/snowball/).

Illumination-accurate V5 3D CGI Snowball pipeline:
- Master & 5-View Turnaround: master_idle.jpg (S) + turnaround_views.jpg (SW, W, NW, N)
- Modular 2.5D Rig Parts & 8 Expressions: parts_sheet.jpg, dir_side_parts.jpg, dir_back_parts.jpg, expressions_sheet.jpg
- Bespoke Full-Body 3D Hero Plates: hero_bonus.jpg (left_paw, loading_push, sit_puppy, purr_happy),
  hero_actions.jpg (both_paws, right_paw, voice_shout, drag_carrot), hero_loading_loop.jpg,
  hero_sleep_lie.jpg, hero_roll_spin.jpg, carrot_prop.jpg

Outputs a 100% `packages/core-spec/validate.mjs --skin skins/snowball` compliant skin pack
with all 17 animations, 5 canonical views (8-dir mirror), 20 canonical bones, 8 expressions,
12 WAV sounds, props, avatar, trimmed HiDPI atlas (PNG + quality-96 WebP), contact sheet,
4-bg QC proof, and .petpack archives.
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
    warp_and_ground_sprite,
)
from sound_synth import generate_skin_sounds

REPO_ROOT = _THIS_DIR.parent.parent
SKIN_DIR = REPO_ROOT / "skins" / "snowball"
RAW_DIR = SKIN_DIR / "raw"
RIG_DIR = SKIN_DIR / "rig"
PARTS_DIR = RIG_DIR / "parts"
PROPS_DIR = SKIN_DIR / "props"
ATLAS_DIR = SKIN_DIR / "atlas"
SOUNDS_DIR = SKIN_DIR / "sounds"
PREVIEW_DIR = SKIN_DIR / "preview"
HERO_DIR = SKIN_DIR / "processed" / "heroes"

# Soft cool slate inner contour keeps 3D silky white fur natural while exceeding 4-BG contrast gates
INNER_HEX = "#4A5568"
INNER_PX = 1.2
OUTER_HEX = "#FFFFFF"
OUTER_PX = 3.2


def _key_raw(path: Path, chroma: str = "auto") -> np.ndarray:
    arr = load_rgba(path)
    keyed, _ = remove_background(
        arr,
        mode=chroma,  # type: ignore[arg-type]
        protect_white=True,
        alpha_cutoff=ALPHA_CUTOFF_DEFAULT,
        keep_multi_components=True,
    )
    return keyed


def _warp(
    src_rgba: np.ndarray,
    *,
    scale_x: float = 1.0,
    scale_y: float = 1.0,
    rotate_deg: float = 0.0,
    offset_x: float = 0.0,
    flip_x: bool = False,
    target_h_ratio: float = 0.80,
    target_w_ratio: float = 0.80,
) -> np.ndarray:
    return warp_and_ground_sprite(
        src_rgba,
        scale_x=scale_x,
        scale_y=scale_y,
        rotate_deg=rotate_deg,
        offset_x=offset_x,
        flip_x=flip_x,
        target_h_ratio=target_h_ratio,
        target_w_ratio=target_w_ratio,
        inner_hex=INNER_HEX,
        inner_px=INNER_PX,
        outer_hex=OUTER_HEX,
        outer_px=OUTER_PX,
    )


def _overlay_prop_on_fullbody(
    body_rgba: np.ndarray,
    prop_rgba: np.ndarray,
    *,
    prop_rel_x: float = 0.24,
    prop_rel_y: float = 0.72,
    prop_scale_ratio: float = 0.44,
    prop_rot_deg: float = 28.0,
) -> np.ndarray:
    """Composite the 3D carrot cleanly in front of a full-body Snowball view before outlining."""
    b_crop, _ = _tight_crop_rgba(body_rgba, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
    p_crop, _ = _tight_crop_rgba(prop_rgba, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
    bh, bw = b_crop.shape[:2]
    pad = max(bh, bw) // 3
    ch, cw = bh + 2 * pad, bw + 2 * pad
    canvas = np.zeros((ch, cw, 4), dtype=np.float32)
    canvas[pad : pad + bh, pad : pad + bw] = b_crop.astype(np.float32)

    p_target = max(12, int(round(bh * prop_scale_ratio)))
    ph, pw = p_crop.shape[:2]
    ps = p_target / max(ph, pw, 1)
    p_scaled = resize_rgba_premultiplied(
        p_crop,
        (max(4, int(round(pw * ps))), max(4, int(round(ph * ps)))),
    )
    if abs(prop_rot_deg) > 0.2:
        p_scaled = np.array(
            Image.fromarray(p_scaled, mode="RGBA").rotate(
                prop_rot_deg, resample=Image.Resampling.BICUBIC, expand=True
            ),
            dtype=np.uint8,
        )
    rh, rw = p_scaled.shape[:2]
    cx = pad + int(round(bw * prop_rel_x))
    cy = pad + int(round(bh * prop_rel_y))
    x0, y0 = cx - rw // 2, cy - rh // 2
    sx0, sy0 = max(0, -x0), max(0, -y0)
    dx0, dy0 = max(0, x0), max(0, y0)
    cpw, cph = min(rw - sx0, cw - dx0), min(rh - sy0, ch - dy0)
    if cpw > 0 and cph > 0:
        layer = np.zeros_like(canvas)
        layer[dy0 : dy0 + cph, dx0 : dx0 + cpw] = p_scaled[
            sy0 : sy0 + cph, sx0 : sx0 + cpw
        ].astype(np.float32)
        canvas = _alpha_over(canvas, layer)
    out = np.round(np.clip(canvas, 0, 255)).astype(np.uint8)
    return clean_alpha_threshold(out, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)


def _extract_all_raw_assets() -> tuple[dict[str, np.ndarray], dict[str, np.ndarray]]:
    """Extract all V5 modular directional parts, 8 expressions, 5-view turnaround, and hero keyframes."""
    PARTS_DIR.mkdir(parents=True, exist_ok=True)
    HERO_DIR.mkdir(parents=True, exist_ok=True)
    PROPS_DIR.mkdir(parents=True, exist_ok=True)
    PREVIEW_DIR.mkdir(parents=True, exist_ok=True)

    # 1. Front/Front-3/4 parts (S & SW)
    front_paths = extract_n_parts(
        RAW_DIR / "parts_sheet.jpg",
        ["head", "ear_l", "ear_r", "body", "arm_l", "arm_r", "tail"],
        PARTS_DIR,
    )
    for alias in ("paw_l", "paw_r"):
        p = PARTS_DIR / f"{alias}.png"
        if p.exists():
            p.unlink()

    # 2. Side profile parts (W -> mirrored for E)
    extract_n_parts(
        RAW_DIR / "dir_side_parts.jpg",
        ["head_w", "ear_w", "body_w", "arm_w"],
        PARTS_DIR,
    )

    # 3. Back view parts (N & NW -> mirrored for NE)
    extract_n_parts(
        RAW_DIR / "dir_back_parts.jpg",
        ["head_n", "ear_n_r", "ear_n_l", "body_n"],
        PARTS_DIR,
    )

    # 4. All 8 canonical expression heads (+ neutral & neutral_blink)
    extract_n_parts(
        RAW_DIR / "expressions_sheet.jpg",
        [
            "expr_happy_purr",
            "expr_puppy_plead",
            "expr_cheeky",
            "expr_chaotic_rage",
            "expr_sleepy",
            "expr_surprised",
            "expr_dizzy",
            "expr_neutral_blink",
        ],
        PARTS_DIR,
    )
    save_rgba(load_rgba(front_paths["head"]), PARTS_DIR / "expr_neutral.png")

    parts: dict[str, np.ndarray] = {}
    for p in PARTS_DIR.glob("*.png"):
        parts[p.stem] = load_rgba(p)

    # 5. Hero keyframes (Master + 5-View Turnaround + Full V5 Hero Grids)
    heroes: dict[str, np.ndarray] = {
        "master_idle": _key_raw(RAW_DIR / "master_idle.jpg", "green"),
        "rage_left_paw": _key_raw(RAW_DIR / "rage_left_paw.jpg", "green"),
        "loading_dumbbell": _key_raw(RAW_DIR / "loading_dumbbell.jpg", "green"),
        "carrot_prop": _key_raw(RAW_DIR / "carrot_prop.jpg", "violet"),
    }

    if (RAW_DIR / "turnaround_views.jpg").is_file():
        tv = extract_n_parts(
            RAW_DIR / "turnaround_views.jpg",
            ["view_SW", "view_W", "view_NW", "view_N"],
            HERO_DIR,
            part_canvas=256,
        )
        for k, p in tv.items():
            heroes[k] = load_rgba(p)

    if (RAW_DIR / "hero_bonus.jpg").is_file():
        hb = extract_n_parts(
            RAW_DIR / "hero_bonus.jpg",
            ["left_paw", "loading_push", "sit_puppy", "purr_happy"],
            HERO_DIR,
            part_canvas=256,
        )
        for k, p in hb.items():
            heroes[k] = load_rgba(p)
        heroes["rage_left_paw"] = heroes["left_paw"]
        heroes["loading_dumbbell"] = heroes["loading_push"]

    sleep_paths = extract_n_parts(
        RAW_DIR / "hero_sleep_lie.jpg",
        ["lie_down", "sleep", "wake_up", "stretch"],
        HERO_DIR,
        part_canvas=256,
    )
    for k, p in sleep_paths.items():
        heroes[k] = load_rgba(p)

    if (RAW_DIR / "hero_roll_spin.jpg").is_file():
        rs = extract_n_parts(
            RAW_DIR / "hero_roll_spin.jpg",
            ["roll_0", "roll_90", "spin_dizzy", "spin_fall_flat"],
            HERO_DIR,
            part_canvas=256,
        )
        for k, p in rs.items():
            heroes[k] = load_rgba(p)

    if (RAW_DIR / "hero_actions.jpg").is_file():
        ha = extract_n_parts(
            RAW_DIR / "hero_actions.jpg",
            ["both_paws", "right_paw", "voice_shout", "drag_carrot"],
            HERO_DIR,
            part_canvas=256,
        )
        for k, p in ha.items():
            heroes[k] = load_rgba(p)

    if (RAW_DIR / "hero_loading_loop.jpg").is_file():
        hl = extract_n_parts(
            RAW_DIR / "hero_loading_loop.jpg",
            ["loading_0", "loading_1", "loading_2", "loading_3"],
            HERO_DIR,
            part_canvas=256,
        )
        for k, p in hl.items():
            heroes[k] = load_rgba(p)

    # 6. Props (carrot.png 256x256 + carrot_icon.png 64x64) + synced processed/ singles
    process_sprite(
        RAW_DIR / "carrot_prop.jpg",
        PROPS_DIR / "carrot.png",
        ProcessConfig(
            canvas_size=256,
            chroma_mode="violet",
            anchor_mode="center",
            add_shadow=False,
            inner_hex=INNER_HEX,
            inner_px=1.0,
            outer_hex=OUTER_HEX,
            outer_px=3.0,
        ),
    )
    carrot_256 = load_rgba(PROPS_DIR / "carrot.png")
    carrot_64 = resize_rgba_premultiplied(carrot_256, (64, 64))
    carrot_64 = clean_alpha_threshold(carrot_64, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)
    save_rgba(carrot_64, PROPS_DIR / "carrot_icon.png")

    processed_dir = SKIN_DIR / "processed"
    save_rgba(carrot_256, processed_dir / "carrot_prop.png")
    for single_name, key_name in (
        ("master_idle", "master_idle"),
        ("rage_left_paw", "rage_left_paw"),
        ("loading_dumbbell", "loading_dumbbell"),
    ):
        save_rgba(_warp(heroes[key_name], target_h_ratio=0.80), processed_dir / f"{single_name}.png")

    # 7. Avatar icon (128x128 crisp V5 Snowball face + arched ears)
    make_square_avatar(
        heroes["master_idle"],
        PREVIEW_DIR / "avatar.png",
        size=128,
        inner_hex=INNER_HEX,
        inner_px=1.0,
        outer_px=2.5,
    )

    return parts, heroes


def _render_view_pose(
    parts: dict[str, np.ndarray],
    view: str,
    *,
    expr_key: str = "expr_neutral",
    bob_y: float = 0.0,
    squash_x: float = 1.0,
    squash_y: float = 1.0,
    lean_deg: float = 0.0,
    ear_lag_deg: float = 0.0,
    paw_swing_deg: float = 0.0,
    paw_lift_y: float = 0.0,
    tail_wag_deg: float = 0.0,
    prop_rgba: np.ndarray | None = None,
) -> np.ndarray:
    """Compose a modular 2.5D rig preview frame for view in S, SW, W, NW, N."""
    if view == "S":
        pmap = {
            "tail": parts["tail"],
            "ear_l": parts["ear_l"],
            "ear_r": parts["ear_r"],
            "body": parts["body"],
            "arm_l": parts["arm_l"],
            "arm_r": parts["arm_r"],
            "head": parts.get(expr_key, parts["head"]),
        }
        z = ["tail", "ear_r", "ear_l", "body", "arm_r", "arm_l", "head"]
        tf = {
            "tail": (92, 198 + bob_y * 0.6, 0.28 * squash_x, 0.28 * squash_y, 8 + tail_wag_deg),
            "ear_r": (162, 62 + bob_y, 0.54 * squash_x, 0.54 * squash_y, -6 + ear_lag_deg),
            "ear_l": (92, 62 + bob_y, 0.54 * squash_x, 0.54 * squash_y, 6 + ear_lag_deg * 0.8),
            "body": (127, 188 + bob_y * 0.5, 0.52 * squash_x, 0.52 * squash_y, lean_deg * 0.4),
            "arm_r": (143, 186 + bob_y * 0.7 - paw_lift_y, 0.24, 0.24, -6 - paw_swing_deg),
            "arm_l": (111, 186 + bob_y * 0.7 - paw_lift_y, 0.24, 0.24, 6 + paw_swing_deg),
            "head": (127, 134 + bob_y, 0.72 * squash_x, 0.72 * squash_y, lean_deg * 0.6),
        }
        return compose_rig_frame(
            pmap, z, tf, inner_hex=INNER_HEX, inner_px=INNER_PX, outer_hex=OUTER_HEX, outer_px=OUTER_PX,
        )

    pmap = {
        "head_n": parts["head_n"],
        "ear_n_l": parts["ear_n_l"],
        "ear_n_r": parts["ear_n_r"],
        "body_n": parts["body_n"],
    }
    z = ["ear_n_l", "ear_n_r", "body_n", "head_n"]
    tf = {
        "head_n": (128, 134 + bob_y, 0.68 * squash_x, 0.68 * squash_y, lean_deg * 0.3),
        "body_n": (128, 186 + bob_y * 0.5, 0.58 * squash_x, 0.58 * squash_y, 0.0),
        "ear_n_l": (98, 62 + bob_y, 0.54 * squash_x, 0.54 * squash_y, 4 + ear_lag_deg),
        "ear_n_r": (156, 62 + bob_y, 0.54 * squash_x, 0.54 * squash_y, -4 - ear_lag_deg * 0.8),
    }
    return compose_rig_frame(
        pmap, z, tf, inner_hex=INNER_HEX, inner_px=INNER_PX, outer_hex=OUTER_HEX, outer_px=OUTER_PX,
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
    """Soft-feathered elliptical extraction preserving original crisp outer alpha."""
    h, w = src.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    d = np.sqrt(((xx - cx) / max(rx, 1.0)) ** 2 + ((yy - cy) / max(ry, 1.0)) ** 2)
    m = np.clip((1.0 - d) / max(feather, 1e-3), 0.0, 1.0)
    out = src.copy()
    out[..., 3] = np.round(out[..., 3].astype(np.float32) * m).astype(np.uint8)
    return clean_alpha_threshold(out, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)


def _feather_root_edge(rgba: np.ndarray, edge: str | None = None, frac: float = 0.22) -> np.ndarray:
    """Soften ONLY the interior attachment root edge of a limb/ear so white fur melts seamlessly."""
    if not edge:
        return rgba
    h, w = rgba.shape[:2]
    out = rgba.copy()
    a = out[..., 3].astype(np.float32)
    if edge == "top":
        n = max(2, int(round(h * frac)))
        ramp = np.linspace(0.05, 1.0, n, dtype=np.float32)[:, None]
        a[:n, :] *= ramp
    elif edge == "bottom":
        n = max(2, int(round(h * frac)))
        ramp = np.linspace(1.0, 0.05, n, dtype=np.float32)[:, None]
        a[h - n :, :] *= ramp
    elif edge == "right":
        n = max(2, int(round(w * frac)))
        ramp = np.linspace(1.0, 0.05, n, dtype=np.float32)[None, :]
        a[:, w - n :] *= ramp
    elif edge == "left":
        n = max(2, int(round(w * frac)))
        ramp = np.linspace(0.05, 1.0, n, dtype=np.float32)[None, :]
        a[:, :n] *= ramp
    out[..., 3] = np.round(np.clip(a, 0.0, 255.0)).astype(np.uint8)
    return out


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
    feather_edge: str | None = None,
    feather_frac: float = 0.20,
    shade_mult: float = 1.0,
    alpha_mult: float = 1.0,
) -> np.ndarray:
    """Sub-pixel accurate premultiplied affine composite around an exact anatomical joint pivot."""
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
    if feather_edge:
        eff_edge = feather_edge
        if flip_x and feather_edge == "left":
            eff_edge = "right"
        elif flip_x and feather_edge == "right":
            eff_edge = "left"
        scaled = _feather_root_edge(scaled, eff_edge, feather_frac)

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
    """Draw a soft ground contact shadow pinned strictly at baseline_y, shrinking cleanly when airborne."""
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


def _finish_snowball_frame(
    assembled_float: np.ndarray,
    *,
    canvas_size: int = 256,
    baseline_y: int = 224,
    hop_y: float = 0.0,
    grounded: bool = True,
    add_shadow: bool = True,
    shadow_scale: float = 1.0,
) -> np.ndarray:
    """Safely fit assembled Snowball RGBA inside margins, apply unified dual sticker outline + pinned shadow."""
    raw = np.round(np.clip(assembled_float, 0.0, 255.0)).astype(np.uint8)
    raw = clean_alpha_threshold(raw, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)
    ys, xs = np.where(raw[..., 3] >= ALPHA_CUTOFF_DEFAULT)
    if ys.size == 0:
        return np.zeros((canvas_size, canvas_size, 4), dtype=np.uint8)

    stroke_pad = math.ceil(INNER_PX + OUTER_PX) + 2
    safe = 8
    min_x, max_x = int(xs.min()), int(xs.max())
    min_y, max_y = int(ys.min()), int(ys.max())
    cur_w = max_x - min_x + 1
    cur_h = max_y - min_y + 1
    max_w = canvas_size - 2 * (safe + stroke_pad)
    max_h = baseline_y - stroke_pad - (safe + stroke_pad)

    # Shift upward for airborne hop while clamping cleanly inside safe top/side margins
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
        target_bot = int(round(baseline_y - round(INNER_PX + OUTER_PX) - eff_hop))
        y0 = max(safe + stroke_pad, target_bot - nh + 1)
        placed = np.zeros((canvas_size, canvas_size, 4), dtype=np.uint8)
        placed[y0 : y0 + nh, x0 : x0 + nw] = scaled
    else:
        shift_x = 0
        if min_x < safe + stroke_pad:
            shift_x = (safe + stroke_pad) - min_x
        elif max_x > canvas_size - safe - stroke_pad - 1:
            shift_x = (canvas_size - safe - stroke_pad - 1) - max_x

        stroke_exact = int(round(INNER_PX + OUTER_PX))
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
            inner_px=INNER_PX,
            outer_hex=OUTER_HEX,
            outer_px=OUTER_PX,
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
        return clean_alpha_threshold(styled, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)

    # Airborne / roll-bounce frame: unified sticker without body-attached shadow, composited over pinned floor shadow
    sticker = apply_sticker_outline_and_shadow(
        placed,
        inner_hex=INNER_HEX,
        inner_px=INNER_PX,
        outer_hex=OUTER_HEX,
        outer_px=OUTER_PX,
        add_shadow=False,
        shadow_rgba=DEFAULT_SHADOW_RGBA,
        baseline_y=baseline_y,
        alpha_cutoff=ALPHA_CUTOFF_DEFAULT,
    )
    if not add_shadow:
        return clean_alpha_threshold(sticker, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)

    s_xs = np.where(placed[..., 3] >= 128)[1]
    cx = float(s_xs.mean()) if s_xs.size > 0 else canvas_size / 2.0
    span_w = float(s_xs.max() - s_xs.min()) if s_xs.size > 0 else 80.0
    sh_layer = _draw_pinned_shadow(canvas_size, cx, baseline_y, span_w, hop_y=eff_hop, shadow_scale=shadow_scale)
    merged = _alpha_over(sh_layer, sticker.astype(np.float32))
    out = np.round(np.clip(merged, 0.0, 255.0)).astype(np.uint8)
    return clean_alpha_threshold(out, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)


def _build_snowball_rig_library(
    parts: dict[str, np.ndarray],
    heroes: dict[str, np.ndarray],
) -> dict[str, np.ndarray]:
    """Extract clean, fur-seamless articulated limbs, torsos, hind paw pads, and directional heads
    strictly from Snowball's approved V5 Illumination 3D plates."""
    lib: dict[str, np.ndarray] = {}

    # Clean torsos with frozen bottom feet smoothly rounded off
    body_s = parts["body"].copy()
    lib["torso_s"] = _mask_ellipse_rgba(body_s, 96.0, 96.0, 78.0, 56.0, feather=0.16)
    lib["foot_s_l"] = _mask_ellipse_rgba(body_s, 46.0, 154.0, 36.0, 22.0, feather=0.18)
    lib["foot_s_r"] = _mask_ellipse_rgba(body_s, 146.0, 154.0, 36.0, 22.0, feather=0.18)

    # Side torso (remove attached right-side tail & flat bottom foot strip)
    body_w = parts["body_w"].copy()
    lib["torso_w"] = _mask_ellipse_rgba(body_w, 78.0, 92.0, 58.0, 62.0, feather=0.16)
    lib["foot_w"] = _mask_ellipse_rgba(body_w, 74.0, 154.0, 54.0, 22.0, feather=0.18)

    # Back torso (remove flat bottom toes so hind legs/pads articulate freely)
    body_n = parts["body_n"].copy()
    lib["torso_n"] = _mask_ellipse_rgba(body_n, 96.0, 92.0, 74.0, 62.0, feather=0.16)

    # Cute 3D pink-pad hind paws extracted straight from roll_90.png!
    roll90 = heroes["roll_90"]
    lib["hind_pad_l"] = _mask_ellipse_rgba(roll90, 90.0, 194.0, 30.0, 38.0, feather=0.14)
    lib["hind_pad_r"] = _mask_ellipse_rgba(roll90, 166.0, 194.0, 30.0, 38.0, feather=0.14)

    # Genuine 3D SW, NW, cheeky-SW, and boss-rage-SW heads extracted with fur-feathered oval masks
    lib["head_sw"] = _mask_ellipse_rgba(heroes["view_SW"], 124.0, 134.0, 64.0, 44.0, feather=0.12)
    lib["head_nw"] = _mask_ellipse_rgba(heroes["view_NW"], 128.0, 136.0, 58.0, 44.0, feather=0.12)
    lib["head_sw_cheeky"] = _mask_ellipse_rgba(heroes["left_paw"], 126.0, 120.0, 58.0, 45.0, feather=0.12)
    lib["head_sw_rage"] = _mask_ellipse_rgba(heroes["both_paws"], 134.0, 118.0, 56.0, 45.0, feather=0.12)

    # Clean silky white fur texture patch sampled from upper crown of head_n (ZERO baked tail/foot seam!)
    lib["roll_fur_clean"] = _mask_ellipse_rgba(parts["head_n"], 96.0, 92.0, 68.0, 56.0, feather=0.14)
    # Curled happy roll face from roll_0.png
    lib["roll_face"] = _mask_ellipse_rgba(heroes["roll_0"], 128.0, 114.0, 64.0, 48.0, feather=0.22)
    lib["roll_fur_back"] = _mask_ellipse_rgba(roll90, 128.0, 124.0, 86.0, 82.0, feather=0.16)

    # Real arms & ears
    lib["arm_l"] = parts["arm_l"]
    lib["arm_r"] = parts["arm_r"]
    lib["arm_w"] = parts["arm_w"]
    lib["tail"] = parts["tail"]
    lib["head_s"] = parts["head"]
    lib["head_w"] = parts["head_w"]
    lib["head_n"] = parts["head_n"]
    lib["ear_l"] = parts["ear_l"]
    lib["ear_r"] = parts["ear_r"]
    lib["ear_w"] = parts["ear_w"]
    lib["ear_n_l"] = parts["ear_n_l"]
    lib["ear_n_r"] = parts["ear_n_r"]
    return lib


def _make_snowball_idle_blink_plate(
    src_plate: np.ndarray,
    view: str,
    parts: dict[str, np.ndarray],
) -> np.ndarray:
    """Create a seamless pixel-locked closed-eye blink plate for Snowball S / SW / W idle views."""
    out = src_plate.copy()
    if view == "S" and "expr_neutral_blink" in parts:
        # Align expr_neutral_blink's eye band directly onto master_idle's head bounding region
        ys, xs = np.where(out[..., 3] >= 200)
        if ys.size == 0:
            return out
        y0, y1 = int(ys.min()), int(ys.max())
        x0, x1 = int(xs.min()), int(xs.max())
        h_char = y1 - y0
        w_char = x1 - x0
        # In master_idle (1024x1024), head spans roughly y in [0.36..0.72] of char height, x in [0.16..0.84]
        blink_crop, _ = _tight_crop_rgba(parts["expr_neutral_blink"], alpha_thresh=ALPHA_CUTOFF_DEFAULT)
        # Keep strictly the upper eye band of expr_neutral_blink (y 0.30..0.66) feathered into master_idle
        head_w = int(round(w_char * 0.72))
        head_h = int(round(head_w * (blink_crop.shape[0] / max(blink_crop.shape[1], 1))))
        blink_s = resize_rgba_premultiplied(blink_crop, (head_w, head_h))
        # Feather mask focused strictly over the two eye domes so nose/cheeks/fur stay 100% original
        bh, bw = blink_s.shape[:2]
        yy, xx = np.mgrid[0:bh, 0:bw].astype(np.float32)
        eye_l = np.exp(-(((xx - bw * 0.34) / (bw * 0.145)) ** 2 + ((yy - bh * 0.50) / (bh * 0.16)) ** 2) * 1.4)
        eye_r = np.exp(-(((xx - bw * 0.66) / (bw * 0.145)) ** 2 + ((yy - bh * 0.50) / (bh * 0.16)) ** 2) * 1.4)
        m = np.clip((eye_l + eye_r) * 1.35, 0.0, 1.0)
        cx = int(round(0.5 * (x0 + x1)))
        cy = int(round(y0 + h_char * 0.525))
        dx0 = cx - bw // 2
        dy0 = cy - bh // 2
        sy0, sx0 = max(0, -dy0), max(0, -dx0)
        ty0, tx0 = max(0, dy0), max(0, dx0)
        cp_h = min(bh - sy0, out.shape[0] - ty0)
        cp_w = min(bw - sx0, out.shape[1] - tx0)
        if cp_h > 0 and cp_w > 0:
            w_m = m[sy0 : sy0 + cp_h, sx0 : sx0 + cp_w][..., None]
            dst_roi = out[ty0 : ty0 + cp_h, tx0 : tx0 + cp_w, :3].astype(np.float32)
            src_roi = blink_s[sy0 : sy0 + cp_h, sx0 : sx0 + cp_w, :3].astype(np.float32)
            out[ty0 : ty0 + cp_h, tx0 : tx0 + cp_w, :3] = np.round(dst_roi * (1.0 - w_m) + src_roi * w_m).astype(np.uint8)
        return out

    if view in ("SW", "W") and "expr_neutral_blink" in parts:
        # Sample Snowball's REAL 3D Illumination closed-eyelid patches from expr_neutral_blink.png
        # so SW and W blinks have identical silky 3D fur shading and warm curved lashes to S!
        blink_crop, _ = _tight_crop_rgba(parts["expr_neutral_blink"], alpha_thresh=ALPHA_CUTOFF_DEFAULT)
        bh, bw = blink_crop.shape[:2]
        # Extract individual left-eye and right-eye closed-lid patches from expr_neutral_blink
        l_patch = blink_crop[int(bh * 0.34) : int(bh * 0.68), int(bw * 0.16) : int(bw * 0.48)].copy()
        r_patch = blink_crop[int(bh * 0.34) : int(bh * 0.68), int(bw * 0.52) : int(bw * 0.84)].copy()

        def _stamp_lid(dst: np.ndarray, patch: np.ndarray, cx: int, cy: int, tw: int, th: int) -> None:
            p_s = resize_rgba_premultiplied(patch, (tw, th)).astype(np.float32)
            yy, xx = np.mgrid[0:th, 0:tw].astype(np.float32)
            d = np.sqrt(((xx - tw * 0.5) / (tw * 0.46)) ** 2 + ((yy - th * 0.5) / (th * 0.44)) ** 2)
            m = np.clip((1.0 - d) / 0.38, 0.0, 1.0)[..., None]
            x0, y0 = cx - tw // 2, cy - th // 2
            sx0, sy0 = max(0, -x0), max(0, -y0)
            dx0, dy0 = max(0, x0), max(0, y0)
            cw = min(tw - sx0, dst.shape[1] - dx0)
            ch = min(th - sy0, dst.shape[0] - dy0)
            if cw > 0 and ch > 0:
                wm = m[sy0 : sy0 + ch, sx0 : sx0 + cw]
                roi = dst[dy0 : dy0 + ch, dx0 : dx0 + cw, :3].astype(np.float32)
                src_p = p_s[sy0 : sy0 + ch, sx0 : sx0 + cw, :3]
                # Match local cheek luminance seamlessly
                dst[dy0 : dy0 + ch, dx0 : dx0 + cw, :3] = np.round(roi * (1.0 - wm) + src_p * wm).astype(np.uint8)

        if view == "SW":
            _stamp_lid(out, l_patch, 98, 128, 30, 32)
            _stamp_lid(out, r_patch, 136, 129, 34, 34)
        else:
            _stamp_lid(out, l_patch, 108, 129, 26, 30)
        return out
    return out


def _twitch_ear_tip_plate(src_plate: np.ndarray, angle_deg: float, side: str = "right") -> np.ndarray:
    """Subtly flex ONLY one upper ear tip above the head crown for natural idle ear twitch."""
    if abs(angle_deg) < 0.2:
        return src_plate
    out = src_plate.copy()
    ys, xs = np.where(out[..., 3] >= 128)
    if ys.size == 0:
        return out
    y0, y1 = int(ys.min()), int(ys.max())
    x0, x1 = int(xs.min()), int(xs.max())
    h_char = y1 - y0
    ear_cut_y = y0 + int(round(h_char * 0.34))
    cx_mid = int(round(0.5 * (x0 + x1)))

    ear_mask = np.zeros(out.shape[:2], dtype=np.uint8)
    if side == "right":
        ear_mask[max(0, y0 - 4) : ear_cut_y, cx_mid:] = 255
        piv = (float(cx_mid + (x1 - cx_mid) * 0.28), float(ear_cut_y))
    else:
        ear_mask[max(0, y0 - 4) : ear_cut_y, :cx_mid] = 255
        piv = (float(cx_mid - (cx_mid - x0) * 0.28), float(ear_cut_y))

    ear_only = out.copy()
    ear_only[ear_mask == 0] = 0
    base_only = out.copy()
    base_only[ear_mask > 0] = 0

    mat = cv2.getRotationMatrix2D(piv, angle_deg, 1.0)
    ef = ear_only.astype(np.float32)
    a = ef[..., 3:4] / 255.0
    pre = np.concatenate([ef[..., :3] * a, ef[..., 3:4]], axis=2)
    warped = cv2.warpAffine(pre, mat, (out.shape[1], out.shape[0]), flags=cv2.INTER_CUBIC, borderValue=(0, 0, 0, 0))
    wa = np.clip(warped[..., 3:4] / 255.0, 0.0, 1.0)
    wrgb = np.where(wa > 1e-4, np.clip(warped[..., :3] / np.maximum(wa, 1e-4), 0.0, 255.0), 0.0)
    ear_w = np.concatenate([wrgb, np.clip(warped[..., 3:4], 0.0, 255.0)], axis=2)
    merged = _alpha_over(base_only.astype(np.float32), ear_w)
    res = np.round(np.clip(merged, 0.0, 255.0)).astype(np.uint8)
    return clean_alpha_threshold(res, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)


def _render_snowball_hop_frame(
    lib: dict[str, np.ndarray],
    view: str,
    phase_q: float,
    *,
    is_run: bool = False,
    expr_override: np.ndarray | None = None,
    prop_rgba: np.ndarray | None = None,
) -> tuple[np.ndarray, bool]:
    """Render 1 articulated paired bunny-hop (`walk`) or Superman bunny-bound (`run`) frame.

    Returns (rgba_256x256, is_grounded).
    All 4 legs/feet, torso, head, dual ears, and fluffy cotton tail articulate smoothly
    around anatomical pivots with zero static statue wobbling!
    """
    tau = 2.0 * math.pi
    q = phase_q % 1.0

    # Paired bunny-hop biomechanical envelopes (coil -> push-off -> airborne stretch -> landing -> tuck)
    # Airborne flight window: q in [0.22, 0.72]
    if 0.22 < q < 0.72:
        u_air = (q - 0.22) / 0.50
        air = math.sin(math.pi * u_air) ** 0.92
    else:
        air = 0.0

    # Crouch coil peak at q=0.05 & landing cushion at q=0.82
    coil = math.exp(-((min(abs(q - 0.05), 1.0 - abs(q - 0.05))) / 0.14) ** 2)
    land = math.exp(-((min(abs(q - 0.82), 1.0 - abs(q - 0.82))) / 0.13) ** 2)
    crouch = max(coil, 0.85 * land)

    # Launch pitch (-deg tilts nose UP-LEFT in PIL/CV? Wait: +deg in cv2.getRotationMatrix2D is CCW = tilts top LEFT!)
    # For left-facing bunny (SW/W/NW): nose is on LEFT, tail is on RIGHT.
    # Tilting nose UP = rotating CLOCKWISE = NEGATIVE angle_deg in OpenCV!
    # Tilting nose DOWN (diving into landing) = rotating CCW = POSITIVE angle_deg in OpenCV!
    pitch_wave = -math.sin(tau * (q - 0.14))  # negative at pushoff (nose up), positive on descent (nose down)
    body_pitch = pitch_wave * (16.0 if is_run else 11.5)
    hop_px = air * (26.0 if is_run else 18.5)
    grounded = hop_px < 2.2

    # Squash & stretch (body elongates horizontally during airborne bound, compresses on coil/landing)
    stretch_h = air * (0.16 if is_run else 0.10) - crouch * (0.12 if is_run else 0.08)
    sx_b = 1.0 + (stretch_h if view in ("W", "SW", "NW") else -stretch_h * 0.45)
    sy_b = 1.0 - (stretch_h * 0.55 if view in ("W", "SW", "NW") else -stretch_h * 0.60)
    if crouch > 0.35:
        sx_b *= 1.0 + 0.09 * crouch
        sy_b *= 1.0 - 0.11 * crouch

    # Independent limb swing angles calibrated to arm_w's native orientation (angle=0 points down-left 225 deg!):
    # - Front paws: negative angle swings UP & HORIZONTALLY FORWARD-LEFT (-25..-55 deg during hop/Superman leap)
    # - Hind legs: POSITIVE angle (+85..+122 deg) kicks STRAIGHT BACKWARD-RIGHT behind the cotton tail during leap,
    #   swinging down/forward (-10..+20 deg) when tucked underneath on landing & crouch coil!
    front_reach = math.sin(tau * (q - 0.18))
    front_swing_deg = -(12.0 + front_reach * (28.0 if is_run else 22.0) + (18.0 if is_run else 10.0) * air)
    hind_kick = math.sin(tau * (q - 0.14))  # +1 during pushoff/apex, -1 during landing tuck/coil
    hind_swing_deg = 42.0 + hind_kick * (56.0 if is_run else 44.0) + (24.0 if is_run else 16.0) * air
    # Ear lag trails smoothly behind hop apex (clockwise = negative angle tilts ear tips RIGHT/BACK!)
    ear_lag = -(14.0 + 34.0 * air + (16.0 if is_run else 0.0)) + 16.0 * land
    tail_bob = -8.0 * air + 5.0 * crouch

    canvas = np.zeros((256, 256, 4), dtype=np.float32)
    base_pelvis_y = 186.0 + 7.5 * crouch - 3.5 * air

    if view == "W":
        # Pure left side profile (facing LEFT, nose left, tail right)
        pelvis_x = 132.0 + 5.0 * crouch - 5.0 * air
        pelvis_y = base_pelvis_y
        rad = math.radians(body_pitch)
        # Forward-left chest & head offset from pelvis
        chest_x = pelvis_x - 16.0 * math.cos(rad) + 8.0 * math.sin(rad)
        chest_y = pelvis_y - 16.0 * math.sin(rad) - 18.0 * math.cos(rad)
        head_x = chest_x - 8.0 - 4.0 * air
        head_y = chest_y - 34.0 + 4.0 * crouch
        hip_x, hip_y = pelvis_x + 12.0, pelvis_y + 2.0
        sh_x, sh_y = chest_x - 8.0, chest_y + 12.0
        tail_x, tail_y = pelvis_x + 31.0, pelvis_y + 4.0 + tail_bob

        # Z-order back-to-front: far ear -> far hind leg -> far front paw -> tail -> torso -> near hind leg -> near front paw -> head -> near ear
        canvas = _draw_part_pivot(
            canvas, lib["ear_w"], pivot_norm=(0.24, 0.90), world_xy=(head_x + 4.0, head_y - 26.0),
            target_w=54, target_h=82, angle_deg=ear_lag - 7.0, feather_edge="bottom", shade_mult=0.92,
        )
        # Far hind leg (slightly phase-offset & darker for 3D depth)
        far_hind_deg = hind_swing_deg - 10.0
        canvas = _draw_part_pivot(
            canvas, lib["arm_w"], pivot_norm=(0.68, 0.22), world_xy=(hip_x - 4.0, hip_y),
            target_w=42, target_h=48, angle_deg=far_hind_deg, feather_edge="top", shade_mult=0.88,
        )
        # Far front paw reaching forward-left
        canvas = _draw_part_pivot(
            canvas, lib["arm_w"], pivot_norm=(0.74, 0.22), world_xy=(sh_x - 6.0, sh_y - 2.0),
            target_w=34, target_h=38, angle_deg=front_swing_deg - 12.0, feather_edge="top", shade_mult=0.90,
        )
        # Fluffy cotton tail bouncing on rump
        canvas = _draw_part_pivot(
            canvas, lib["tail"], pivot_norm=(0.25, 0.55), world_xy=(tail_x, tail_y),
            target_w=36, target_h=36, angle_deg=body_pitch * 0.6 + tail_bob * 2.0,
        )
        # Side bunny torso
        canvas = _draw_part_pivot(
            canvas, lib["torso_w"], pivot_norm=(0.50, 0.65), world_xy=(pelvis_x, pelvis_y),
            target_w=72 * sx_b, target_h=72 * sy_b, angle_deg=body_pitch,
        )
        # Near hind leg + grounded foot or airborne kicking pink-pad hind foot behind cotton tail!
        if air > 0.25:
            canvas = _draw_part_pivot(
                canvas, lib["arm_w"], pivot_norm=(0.74, 0.22), world_xy=(hip_x + 4.0, hip_y + 2.0),
                target_w=46, target_h=52, angle_deg=hind_swing_deg, feather_edge="top",
            )
            pad_x = hip_x + 28.0 + 18.0 * air
            pad_y = hip_y + 18.0 - 8.0 * air
            canvas = _draw_part_pivot(
                canvas, lib["hind_pad_r"], pivot_norm=(0.45, 0.25), world_xy=(pad_x, pad_y),
                target_w=24, target_h=30, angle_deg=min(115.0, hind_swing_deg - 10.0),
            )
        else:
            canvas = _draw_part_pivot(
                canvas, lib["foot_w"], pivot_norm=(0.60, 0.40), world_xy=(pelvis_x - 4.0 + 8.0 * hind_kick, pelvis_y + 24.0),
                target_w=54, target_h=24, angle_deg=hind_kick * 14.0, feather_edge="top",
            )
            canvas = _draw_part_pivot(
                canvas, lib["arm_w"], pivot_norm=(0.72, 0.22), world_xy=(hip_x + 2.0, hip_y + 2.0),
                target_w=40, target_h=44, angle_deg=max(-12.0, hind_swing_deg * 0.45), feather_edge="top",
            )
        # Near front paw
        canvas = _draw_part_pivot(
            canvas, lib["arm_w"], pivot_norm=(0.76, 0.22), world_xy=(sh_x + 2.0, sh_y + 2.0),
            target_w=36, target_h=40, angle_deg=front_swing_deg, feather_edge="top",
        )
        # Side head
        canvas = _draw_part_pivot(
            canvas, lib["head_w"], pivot_norm=(0.54, 0.72), world_xy=(head_x, head_y),
            target_w=92, target_h=86, angle_deg=body_pitch * 0.45,
        )
        # Near ear (slightly behind head crown, sweeping smoothly with lag)
        canvas = _draw_part_pivot(
            canvas, lib["ear_w"], pivot_norm=(0.24, 0.90), world_xy=(head_x + 10.0, head_y - 28.0),
            target_w=56, target_h=86, angle_deg=ear_lag, feather_edge="bottom",
        )
        if prop_rgba is not None:
            canvas = _draw_part_pivot(
                canvas, prop_rgba, pivot_norm=(0.5, 0.5), world_xy=(sh_x - 24.0, sh_y + 10.0),
                target_w=48, target_h=48, angle_deg=-26.0 + body_pitch * 0.5,
            )

    elif view == "SW":
        # Front-3/4 left view (facing forward-left toward cursor!)
        pelvis_x = 132.0 + 4.0 * crouch - 4.0 * air
        pelvis_y = base_pelvis_y
        head_x = pelvis_x - 8.0 - 4.0 * air
        head_y = pelvis_y - 50.0 + 6.0 * crouch
        hip_x, hip_y = pelvis_x + 12.0, pelvis_y + 4.0
        tail_x, tail_y = pelvis_x + 30.0, pelvis_y + 6.0 + tail_bob

        # Far ear (viewer-left ear)
        canvas = _draw_part_pivot(
            canvas, lib["ear_l"], pivot_norm=(0.72, 0.92), world_xy=(head_x - 10.0, head_y - 26.0),
            target_w=52, target_h=84, angle_deg=ear_lag * 0.75 + 6.0, feather_edge="bottom", shade_mult=0.94,
        )
        # Near ear (viewer-right ear)
        canvas = _draw_part_pivot(
            canvas, lib["ear_r"], pivot_norm=(0.28, 0.92), world_xy=(head_x + 14.0, head_y - 26.0),
            target_w=54, target_h=86, angle_deg=ear_lag * 0.95 - 6.0, feather_edge="bottom",
        )
        # Far front paw (reaching forward-left ahead of chest)
        canvas = _draw_part_pivot(
            canvas, lib["arm_w"], pivot_norm=(0.76, 0.22), world_xy=(pelvis_x - 22.0, pelvis_y - 12.0),
            target_w=34, target_h=38, angle_deg=front_swing_deg - 8.0, feather_edge="top", shade_mult=0.90,
        )
        # Cotton tail
        canvas = _draw_part_pivot(
            canvas, lib["tail"], pivot_norm=(0.25, 0.55), world_xy=(tail_x, tail_y),
            target_w=34, target_h=34, angle_deg=body_pitch * 0.5,
        )
        # Far hind foot
        if air > 0.25:
            canvas = _draw_part_pivot(
                canvas, lib["hind_pad_l"], pivot_norm=(0.50, 0.22), world_xy=(hip_x + 8.0 + 12.0 * air, hip_y + 14.0),
                target_w=26, target_h=32, angle_deg=hind_swing_deg - 15.0, shade_mult=0.90,
            )
        else:
            canvas = _draw_part_pivot(
                canvas, lib["foot_w"], pivot_norm=(0.55, 0.40), world_xy=(pelvis_x - 16.0 + 6.0 * hind_kick, pelvis_y + 24.0),
                target_w=44, target_h=22, angle_deg=hind_kick * 10.0, feather_edge="top", shade_mult=0.92,
            )
        # Torso
        canvas = _draw_part_pivot(
            canvas, lib["torso_w"], pivot_norm=(0.50, 0.65), world_xy=(pelvis_x, pelvis_y),
            target_w=76 * sx_b, target_h=72 * sy_b, angle_deg=body_pitch * 0.85,
        )
        # Near hind leg / foot
        if air > 0.25:
            canvas = _draw_part_pivot(
                canvas, lib["arm_w"], pivot_norm=(0.72, 0.22), world_xy=(hip_x + 2.0, hip_y + 2.0),
                target_w=42, target_h=48, angle_deg=hind_swing_deg, feather_edge="top",
            )
            canvas = _draw_part_pivot(
                canvas, lib["hind_pad_r"], pivot_norm=(0.50, 0.22), world_xy=(hip_x + 18.0 + 14.0 * air, hip_y + 18.0),
                target_w=26, target_h=32, angle_deg=hind_swing_deg - 20.0,
            )
        else:
            canvas = _draw_part_pivot(
                canvas, lib["foot_w"], pivot_norm=(0.55, 0.40), world_xy=(pelvis_x + 4.0 + 8.0 * hind_kick, pelvis_y + 26.0),
                target_w=48, target_h=23, angle_deg=hind_kick * 12.0, feather_edge="top",
            )
        # Near front arm
        canvas = _draw_part_pivot(
            canvas, lib["arm_w"], pivot_norm=(0.74, 0.22), world_xy=(pelvis_x - 6.0, pelvis_y - 10.0),
            target_w=36, target_h=40, angle_deg=front_swing_deg + 8.0, feather_edge="top",
        )
        # SW head (cheeky on run, innocent on walk)
        h_img = expr_override if expr_override is not None else (lib["head_sw_cheeky"] if is_run else lib["head_sw"])
        canvas = _draw_part_pivot(
            canvas, h_img, pivot_norm=(0.52, 0.72), world_xy=(head_x, head_y),
            target_w=104, target_h=84, angle_deg=body_pitch * 0.40,
        )
        if prop_rgba is not None:
            canvas = _draw_part_pivot(
                canvas, prop_rgba, pivot_norm=(0.5, 0.5), world_xy=(pelvis_x - 28.0, pelvis_y - 4.0),
                target_w=48, target_h=48, angle_deg=-22.0 + body_pitch * 0.5,
            )

    elif view == "S":
        # Front view hopping toward camera (both paws lift up, both hind feet kick out wide showing pink pads!)
        pelvis_x = 128.0
        pelvis_y = base_pelvis_y
        head_y = pelvis_y - 48.0 + 5.0 * crouch
        sway_deg = 3.5 * math.sin(tau * q)

        canvas = _draw_part_pivot(
            canvas, lib["tail"], pivot_norm=(0.50, 0.50), world_xy=(pelvis_x - 32.0, pelvis_y + 8.0 + tail_bob),
            target_w=32, target_h=32,
        )
        canvas = _draw_part_pivot(
            canvas, lib["ear_l"], pivot_norm=(0.75, 0.92), world_xy=(pelvis_x - 16.0, head_y - 26.0),
            target_w=54, target_h=86, angle_deg=-ear_lag * 0.55 + sway_deg, feather_edge="bottom",
        )
        canvas = _draw_part_pivot(
            canvas, lib["ear_r"], pivot_norm=(0.25, 0.92), world_xy=(pelvis_x + 16.0, head_y - 26.0),
            target_w=54, target_h=86, angle_deg=ear_lag * 0.55 + sway_deg, feather_edge="bottom",
        )
        # Torso
        canvas = _draw_part_pivot(
            canvas, lib["torso_s"], pivot_norm=(0.50, 0.65), world_xy=(pelvis_x, pelvis_y),
            target_w=86 * sx_b, target_h=72 * sy_b, angle_deg=sway_deg * 0.5,
        )
        # Hind feet: grounded flat feet on coil/land, splayed cute pink-pad hind feet kicking out during hop apex!
        if air > 0.25:
            kick_out = 10.0 + 16.0 * air
            canvas = _draw_part_pivot(
                canvas, lib["hind_pad_l"], pivot_norm=(0.50, 0.22), world_xy=(pelvis_x - 24.0 - kick_out * 0.4, pelvis_y + 14.0 + 6.0 * air),
                target_w=28, target_h=34, angle_deg=26.0 * air,
            )
            canvas = _draw_part_pivot(
                canvas, lib["hind_pad_r"], pivot_norm=(0.50, 0.22), world_xy=(pelvis_x + 24.0 + kick_out * 0.4, pelvis_y + 14.0 + 6.0 * air),
                target_w=28, target_h=34, angle_deg=-26.0 * air,
            )
        else:
            canvas = _draw_part_pivot(
                canvas, lib["foot_s_l"], pivot_norm=(0.60, 0.40), world_xy=(pelvis_x - 24.0, pelvis_y + 24.0),
                target_w=34, target_h=20, angle_deg=6.0 * crouch, feather_edge="top",
            )
            canvas = _draw_part_pivot(
                canvas, lib["foot_s_r"], pivot_norm=(0.40, 0.40), world_xy=(pelvis_x + 24.0, pelvis_y + 24.0),
                target_w=34, target_h=20, angle_deg=-6.0 * crouch, feather_edge="top",
            )
        # Front arms lifting enthusiastically during hop!
        arm_lift = 18.0 + 48.0 * air + (12.0 if is_run else 0.0) * air
        canvas = _draw_part_pivot(
            canvas, lib["arm_l"], pivot_norm=(0.48, 0.18), world_xy=(pelvis_x - 18.0, pelvis_y - 12.0 - 4.0 * air),
            target_w=28, target_h=38, angle_deg=-arm_lift, feather_edge="top",
        )
        canvas = _draw_part_pivot(
            canvas, lib["arm_r"], pivot_norm=(0.52, 0.18), world_xy=(pelvis_x + 18.0, pelvis_y - 12.0 - 4.0 * air),
            target_w=28, target_h=38, angle_deg=arm_lift, feather_edge="top",
        )
        h_s = expr_override if expr_override is not None else lib["head_s"]
        canvas = _draw_part_pivot(
            canvas, h_s, pivot_norm=(0.50, 0.72), world_xy=(pelvis_x, head_y),
            target_w=110, target_h=88, angle_deg=sway_deg,
        )

    elif view == "NW":
        # Back-3/4 left view (NO eyes visible; kicking hind pink pads + fluffy cotton tail!)
        pelvis_x = 130.0 + 4.0 * crouch - 4.0 * air
        pelvis_y = base_pelvis_y
        head_x = pelvis_x - 6.0 - 3.0 * air
        head_y = pelvis_y - 48.0 + 5.0 * crouch

        # Far front paw peeking on left
        canvas = _draw_part_pivot(
            canvas, lib["arm_w"], pivot_norm=(0.74, 0.22), world_xy=(pelvis_x - 20.0, pelvis_y - 8.0),
            target_w=30, target_h=34, angle_deg=front_swing_deg, feather_edge="top", shade_mult=0.90,
        )
        # Back-3/4 head + ears (behind torso shoulders slightly for clean 3/4 back depth)
        canvas = _draw_part_pivot(
            canvas, lib["head_nw"], pivot_norm=(0.50, 0.72), world_xy=(head_x, head_y),
            target_w=96, target_h=84, angle_deg=body_pitch * 0.35,
        )
        canvas = _draw_part_pivot(
            canvas, lib["ear_n_l"], pivot_norm=(0.70, 0.92), world_xy=(head_x - 10.0, head_y - 24.0),
            target_w=52, target_h=86, angle_deg=ear_lag * 0.75 + 6.0, feather_edge="bottom",
        )
        canvas = _draw_part_pivot(
            canvas, lib["ear_n_r"], pivot_norm=(0.30, 0.92), world_xy=(head_x + 14.0, head_y - 24.0),
            target_w=52, target_h=86, angle_deg=ear_lag * 0.95 - 4.0, feather_edge="bottom",
        )
        # Back-3/4 torso
        canvas = _draw_part_pivot(
            canvas, lib["torso_n"], pivot_norm=(0.50, 0.65), world_xy=(pelvis_x, pelvis_y),
            target_w=78 * sx_b, target_h=72 * sy_b, angle_deg=body_pitch * 0.65,
        )
        # Kicking hind feet with adorable pink paw pads clearly visible from behind!
        if air > 0.22:
            canvas = _draw_part_pivot(
                canvas, lib["hind_pad_l"], pivot_norm=(0.50, 0.20), world_xy=(pelvis_x - 10.0 + 10.0 * air, pelvis_y + 14.0 + 6.0 * air),
                target_w=28, target_h=34, angle_deg=hind_swing_deg * 0.65,
            )
            canvas = _draw_part_pivot(
                canvas, lib["hind_pad_r"], pivot_norm=(0.50, 0.20), world_xy=(pelvis_x + 18.0 + 14.0 * air, pelvis_y + 12.0 + 4.0 * air),
                target_w=28, target_h=34, angle_deg=hind_swing_deg * 0.85,
            )
        else:
            canvas = _draw_part_pivot(
                canvas, lib["foot_w"], pivot_norm=(0.55, 0.40), world_xy=(pelvis_x - 8.0 + 6.0 * hind_kick, pelvis_y + 24.0),
                target_w=46, target_h=22, angle_deg=hind_kick * 10.0, feather_edge="top",
            )
        # Fluffy cotton tail on top-right of rump
        canvas = _draw_part_pivot(
            canvas, lib["tail"], pivot_norm=(0.40, 0.50), world_xy=(pelvis_x + 22.0, pelvis_y + 8.0 + tail_bob),
            target_w=38, target_h=38,
        )

    else:  # N (pure back view)
        pelvis_x = 128.0
        pelvis_y = base_pelvis_y
        head_y = pelvis_y - 48.0 + 5.0 * crouch
        sway_deg = 3.0 * math.sin(tau * q)

        canvas = _draw_part_pivot(
            canvas, lib["head_n"], pivot_norm=(0.50, 0.72), world_xy=(pelvis_x, head_y),
            target_w=104, target_h=86, angle_deg=sway_deg,
        )
        canvas = _draw_part_pivot(
            canvas, lib["ear_n_l"], pivot_norm=(0.75, 0.92), world_xy=(pelvis_x - 14.0, head_y - 24.0),
            target_w=54, target_h=86, angle_deg=-ear_lag * 0.55 + sway_deg, feather_edge="bottom",
        )
        canvas = _draw_part_pivot(
            canvas, lib["ear_n_r"], pivot_norm=(0.25, 0.92), world_xy=(pelvis_x + 14.0, head_y - 24.0),
            target_w=54, target_h=86, angle_deg=ear_lag * 0.55 + sway_deg, feather_edge="bottom",
        )
        canvas = _draw_part_pivot(
            canvas, lib["torso_n"], pivot_norm=(0.50, 0.65), world_xy=(pelvis_x, pelvis_y),
            target_w=84 * sx_b, target_h=72 * sy_b, angle_deg=sway_deg * 0.5,
        )
        # Kicking twin hind pink paw pads beneath bouncing cotton tail!
        if air > 0.22:
            kick_w = 18.0 + 12.0 * air
            canvas = _draw_part_pivot(
                canvas, lib["hind_pad_l"], pivot_norm=(0.50, 0.20), world_xy=(pelvis_x - kick_w, pelvis_y + 14.0 + 6.0 * air),
                target_w=28, target_h=36, angle_deg=24.0 * air,
            )
            canvas = _draw_part_pivot(
                canvas, lib["hind_pad_r"], pivot_norm=(0.50, 0.20), world_xy=(pelvis_x + kick_w, pelvis_y + 14.0 + 6.0 * air),
                target_w=28, target_h=36, angle_deg=-24.0 * air,
            )
        else:
            canvas = _draw_part_pivot(
                canvas, lib["foot_s_l"], pivot_norm=(0.60, 0.40), world_xy=(pelvis_x - 24.0, pelvis_y + 24.0),
                target_w=34, target_h=20, feather_edge="top",
            )
            canvas = _draw_part_pivot(
                canvas, lib["foot_s_r"], pivot_norm=(0.40, 0.40), world_xy=(pelvis_x + 24.0, pelvis_y + 24.0),
                target_w=34, target_h=20, feather_edge="top",
            )
        canvas = _draw_part_pivot(
            canvas, lib["tail"], pivot_norm=(0.50, 0.50), world_xy=(pelvis_x, pelvis_y + 10.0 + tail_bob),
            target_w=40, target_h=40,
        )

    frame = _finish_snowball_frame(
        canvas,
        baseline_y=224,
        hop_y=hop_px,
        grounded=grounded,
        add_shadow=True,
    )
    return frame, grounded


def _render_snowball_roll_3d(lib: dict[str, np.ndarray], frame_idx: int, total_frames: int = 16) -> np.ndarray:
    """Render 1 of 16 genuine 3D-style side-3/4 (yaw ~62 deg) forward-somersault Snowball frames.

    Features (curled smiling face, sleek folded ears, fluffy cotton tail, kicking pink-pad hind paws,
    and snugly tucked front paws) orbit around a pristine 3D shaded plush white snowball meridian
    with exact front/back depth sorting, smooth horizon fade, and crown roll-bounce!
    """
    theta = (2.0 * math.pi * frame_idx) / float(total_frames)
    bounce_a = (0.5 + 0.5 * math.cos(theta - 2.27)) ** 1.5
    hop_y = 7.0 * bounce_a
    ear_flop = 10.0 + 26.0 * bounce_a

    cx, cy = 128.0, 156.0
    radius = 58.0

    # Side-3/4 yaw ~58 deg projection basis: forward-left u, up v, lateral right w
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

    # Build a pristine 3D plush silky-white fur sphere sampled from head_n crown (ZERO baked tail seam!)
    fur_crop, _ = _tight_crop_rgba(lib["roll_fur_clean"], alpha_thresh=ALPHA_CUTOFF_DEFAULT)
    diam = int(round(radius * 2.14))
    fur_sq = resize_rgba_premultiplied(fur_crop, (diam, diam)).astype(np.float32)
    yy, xx = np.mgrid[0:diam, 0:diam].astype(np.float32)
    nx = (xx - diam / 2.0) / (diam * 0.47)
    ny = (yy - diam / 2.0) / (diam * 0.47)
    rr = np.hypot(nx, ny)
    nz = np.sqrt(np.clip(1.0 - rr * rr, 0.0, 1.0))
    # Illumination 3D plush studio key light (warm-white top-left, soft cool ice-blue lower rim)
    lit = np.clip(-0.36 * nx - 0.52 * ny + 0.78 * nz, 0.0, 1.0)
    base_col = np.zeros((diam, diam, 3), dtype=np.float32)
    base_col[..., 0] = 216.0 + 38.0 * lit
    base_col[..., 1] = 220.0 + 34.0 * lit
    base_col[..., 2] = 230.0 + 25.0 * lit
    # Blend subtle silky high-frequency fur texture from Snowball's own crown fur
    fur_blur = cv2.GaussianBlur(fur_sq[..., :3], (15, 15), 0)
    fur_detail = np.clip(fur_sq[..., :3] - fur_blur, -14.0, 14.0)
    sph_rgb = np.clip(base_col + fur_detail * 0.75, 0.0, 255.0)
    sph_a = np.clip((1.0 - rr) * 16.0, 0.0, 1.0)
    sph_rgba = np.zeros((diam, diam, 4), dtype=np.uint8)
    sph_rgba[..., :3] = np.round(sph_rgb).astype(np.uint8)
    sph_rgba[..., 3] = np.round(sph_a * 255.0).astype(np.uint8)

    back_items: list[tuple[float, Any]] = []
    front_items: list[tuple[float, Any]] = []

    def _add_item(dep: float, fn: Any) -> None:
        (back_items if dep < -0.05 else front_items).append((dep, fn))

    deg_tan = math.degrees(theta)

    # 1. Dual sleekly folded rabbit ears hugging closely along sphere curve (r_mult=0.82)
    for lat, shade_m, extra in ((-0.28, 0.90, -6.0), (0.28, 1.00, 6.0)):
        ex, ey, ed = _sphere_pt(theta - 1.05, lat=lat, r_mult=0.82)
        e_ang = deg_tan - 46.0 - ear_flop * 0.35 + extra
        _add_item(
            ed,
            lambda c, x=ex, y=ey, a=e_ang, sm=shade_m: _draw_part_pivot(
                c, lib["ear_w"], pivot_norm=(0.24, 0.90), world_xy=(x, y),
                target_w=38, target_h=60, angle_deg=a, feather_edge="bottom", shade_mult=sm,
            ),
        )

    # 2. Fluffy cotton tail on rump (alpha = theta + 170 deg -> rolls cleanly over top at 90..180 deg!)
    tx, ty, td = _sphere_pt(theta + 2.95, lat=0.04, r_mult=0.88)
    _add_item(
        td + 0.16,
        lambda c, x=tx, y=ty: _draw_part_pivot(
            c, lib["tail"], pivot_norm=(0.50, 0.50), world_xy=(x, y),
            target_w=40, target_h=40, angle_deg=deg_tan,
        ),
    )

    # 3. TWO cute tucked pink-pad hind feet nestled compactly on belly/upside-down hemisphere (r_mult=0.78!)
    for (lat, key, kick_ph) in ((-0.26, "hind_pad_l", 0.0), (0.26, "hind_pad_r", 1.2)):
        hx, hy, hd = _sphere_pt(theta + 2.22, lat=lat, r_mult=0.78)
        kick_w = 10.0 * math.sin(theta * 2.0 + kick_ph)
        _add_item(
            hd + 0.12,
            lambda c, x=hx, y=hy, k=key, kw=kick_w: _draw_part_pivot(
                c, lib[k], pivot_norm=(0.50, 0.45), world_xy=(x, y),
                target_w=26, target_h=30, angle_deg=deg_tan + 150.0 + kw,
            ),
        )

    # 4. Front paws tucked SNUGLY inward against belly (r_mult=0.66, curved tangent — NEVER dangling like stilts!)
    for lat, sm in ((-0.28, 0.90), (0.26, 1.00)):
        px, py, pd = _sphere_pt(theta + 0.85, lat=lat, r_mult=0.66)
        _add_item(
            pd + 0.06,
            lambda c, x=px, y=py, m=sm: _draw_part_pivot(
                c, lib["arm_w"], pivot_norm=(0.55, 0.50), world_xy=(x, y),
                target_w=24, target_h=24, angle_deg=deg_tan + 72.0, feather_edge="top", shade_mult=m,
            ),
        )

    # 5. Cute curled Snowball smiling face on front meridian with smooth horizon fade (ZERO pinched slivers!)
    fx, fy, fd = _sphere_pt(theta - 0.16, lat=-0.04, r_mult=0.66)
    vis = max(0.0, (fd + 0.06) / 0.68)
    if vis > 0.24:
        # Smoothstep alpha over [0.24..0.56] so face glides smoothly over the horizon instead of pinching!
        u_a = min(1.0, max(0.0, (vis - 0.24) / 0.32))
        a_face = u_a * u_a * (3.0 - 2.0 * u_a)
        fs = 0.62 + 0.38 * min(1.0, vis)
        _add_item(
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
        canvas, sph_rgba, pivot_norm=(0.50, 0.50), world_xy=(cx, cy),
        target_w=diam * sph_sx, target_h=diam * sph_sy, angle_deg=0.0,
    )

    for _, fn in sorted(front_items, key=lambda t: t[0]):
        canvas = fn(canvas)

    return _finish_snowball_frame(
        canvas,
        baseline_y=224,
        hop_y=hop_y,
        grounded=False,
        add_shadow=True,
        shadow_scale=0.88,
    )


def _render_snowball_click_sw(
    lib: dict[str, np.ndarray],
    mode: str,
    frame_idx: int,
    total_frames: int,
) -> tuple[np.ndarray, bool]:
    """Render cursor-targeted SW LMB (`left_paw` 10f), RMB (`right_paw` 10f), and MMB (`both_paws` 12f).

    Calibrated strictly to `arm_w`'s native orientation (angle=0 points 45 deg down-left toward cursor,
    angle=-75 deg raises high up-left clear of cheek, angle=+20 deg tucks calmly at ribs!):
    - ALL 3 start & end on the EXACT SAME calm resting SW standing pose!
    - left_paw: torso opens slightly -> NEAR-SIDE LEFT arm winds high back-right (clear of face!) -> karate punch forward-left!
    - right_paw: shoulders stay aimed SW -> FAR-SIDE RIGHT arm raises high up-left -> cross-body chop onto SAME cursor spot!
    - both_paws: crouch coil -> explosive high airborne rear-up BOTH arms flung wide/high overhead -> dive -> double-paw slam!
    """
    t = frame_idx / float(max(1, total_frames - 1))
    canvas = np.zeros((256, 256, 4), dtype=np.float32)

    px_base, py_base = 136.0, 186.0
    hop_y = 0.0
    grounded = True

    if mode == "left_paw":
        # 10f: f00 calm SW -> f01-02 open-torso high back-right windup (arm_w flipped clear of cheek!) -> f03-05 forward-left karate punch -> f06-09 recoil
        near_flip = False
        if t < 0.24:
            u = t / 0.24
            ease = math.sin(0.5 * math.pi * u)
            body_dx = 5.0 * ease
            body_pitch = -7.0 * ease
            sx, sy = 1.0 - 0.04 * ease, 1.0 + 0.05 * ease
            # Near-side LEFT arm swings UP & BACK-RIGHT clear of Snowball's cheeky grin!
            if u > 0.30:
                near_flip = True
                near_arm_xy = (px_base + 14.0 + body_dx, py_base - 14.0 - 8.0 * ease)
                near_arm_ang = 55.0 + 36.0 * ease  # flipped arm_w (+90 deg = raised high up-right!)
                near_arm_sc = (40.0, 44.0)
            else:
                near_arm_xy = (px_base - 4.0 + body_dx, py_base - 8.0)
                near_arm_ang = 24.0
                near_arm_sc = (32.0, 36.0)
            far_arm_xy = (px_base - 18.0 + body_dx, py_base - 8.0)
            far_arm_ang = 22.0
            ear_ang = -10.0 + 14.0 * ease
            head_img = lib["head_sw_cheeky"] if u > 0.25 else lib["head_sw"]
        elif t < 0.42:
            u = (t - 0.24) / 0.18
            ease = u * u
            body_dx = 5.0 - 23.0 * ease  # lunges forward-left (-18px)
            body_pitch = -7.0 + 18.0 * ease
            sx, sy = 0.96 + 0.14 * ease, 1.05 - 0.12 * ease
            near_arm_xy = (px_base + 6.0 + body_dx - 24.0 * ease, py_base - 18.0 + 12.0 * ease)
            near_arm_ang = -68.0 + 52.0 * ease  # sweeps down to crisp horizontal/diagonal forward-left (-16 deg)!
            near_arm_sc = (44.0 + 12.0 * ease, 42.0 + 6.0 * ease)
            far_arm_xy = (px_base - 14.0 + body_dx, py_base - 6.0)
            far_arm_ang = 26.0
            ear_ang = 4.0 - 28.0 * ease
            head_img = lib["head_sw_cheeky"]
        elif t < 0.58:
            u = (t - 0.42) / 0.16
            pulse = math.sin(math.pi * u)
            body_dx = -18.0 - 3.0 * pulse
            body_pitch = 11.0 + 2.5 * pulse
            sx, sy = 1.10 + 0.04 * pulse, 0.93 - 0.03 * pulse
            near_arm_xy = (px_base - 36.0 - 5.0 * pulse, py_base - 6.0 + 2.0 * pulse)
            near_arm_ang = -18.0 - 4.0 * pulse  # bold forward-left karate strike aimed straight at cursor!
            near_arm_sc = (58.0, 48.0)
            far_arm_xy = (px_base - 24.0, py_base - 6.0)
            far_arm_ang = 28.0
            ear_ang = -24.0 - 5.0 * pulse
            head_img = lib["head_sw_cheeky"]
        else:
            u = (t - 0.58) / 0.42
            ease = 1.0 - (1.0 - u) ** 2
            body_dx = -18.0 * (1.0 - ease)
            body_pitch = 11.0 * (1.0 - ease)
            sx, sy = 1.10 - 0.10 * ease, 0.93 + 0.07 * ease
            near_arm_xy = (px_base - 36.0 + 32.0 * ease, py_base - 6.0 - 2.0 * ease)
            near_arm_ang = -18.0 + 42.0 * ease
            near_arm_sc = (58.0 - 26.0 * ease, 48.0 - 12.0 * ease)
            far_arm_xy = (px_base - 24.0 + 6.0 * ease, py_base - 6.0 - 2.0 * ease)
            far_arm_ang = 28.0 - 6.0 * ease
            ear_ang = -24.0 + 14.0 * ease
            head_img = lib["head_sw_cheeky"] if u < 0.65 else lib["head_sw"]

        px = px_base + body_dx
        py = py_base + (1.0 - sy) * 28.0
        hx, hy = px - 10.0 - 3.0 * (body_pitch / 12.0), py - 48.0

        canvas = _draw_part_pivot(
            canvas, lib["ear_l"], pivot_norm=(0.72, 0.92), world_xy=(hx - 10.0, hy - 26.0),
            target_w=52, target_h=84, angle_deg=ear_ang * 0.8 + 8.0, feather_edge="bottom", shade_mult=0.94,
        )
        canvas = _draw_part_pivot(
            canvas, lib["ear_r"], pivot_norm=(0.28, 0.92), world_xy=(hx + 14.0, hy - 26.0),
            target_w=54, target_h=86, angle_deg=ear_ang - 6.0, feather_edge="bottom",
        )
        canvas = _draw_part_pivot(
            canvas, lib["arm_w"], pivot_norm=(0.76, 0.22), world_xy=far_arm_xy,
            target_w=32, target_h=36, angle_deg=far_arm_ang, feather_edge="top", shade_mult=0.88,
        )
        canvas = _draw_part_pivot(
            canvas, lib["tail"], pivot_norm=(0.25, 0.55), world_xy=(px + 30.0, py + 6.0),
            target_w=34, target_h=34,
        )
        canvas = _draw_part_pivot(
            canvas, lib["foot_w"], pivot_norm=(0.55, 0.40), world_xy=(px - 14.0, py + 24.0),
            target_w=46, target_h=22, feather_edge="top", shade_mult=0.92,
        )
        canvas = _draw_part_pivot(
            canvas, lib["torso_w"], pivot_norm=(0.50, 0.65), world_xy=(px, py),
            target_w=76 * sx, target_h=72 * sy, angle_deg=body_pitch,
        )
        canvas = _draw_part_pivot(
            canvas, lib["foot_w"], pivot_norm=(0.55, 0.40), world_xy=(px + 6.0, py + 26.0),
            target_w=48, target_h=23, feather_edge="top",
        )
        canvas = _draw_part_pivot(
            canvas, head_img, pivot_norm=(0.52, 0.72), world_xy=(hx, hy),
            target_w=104, target_h=84, angle_deg=body_pitch * 0.45,
        )
        canvas = _draw_part_pivot(
            canvas, lib["arm_w"], pivot_norm=(0.76, 0.22), world_xy=near_arm_xy,
            target_w=near_arm_sc[0], target_h=near_arm_sc[1], angle_deg=near_arm_ang,
            flip_x=near_flip, feather_edge="top",
        )

    elif mode == "right_paw":
        # 10f: f00 calm SW -> f01-02 FAR-SIDE RIGHT arm raises HIGH up-left in front (clear of face!) ->
        # f03-05 forward-inward chop onto EXACT SAME cursor spot while near-side left arm braces back on hip!
        if t < 0.24:
            u = t / 0.24
            ease = math.sin(0.5 * math.pi * u)
            body_dx = -4.0 * ease
            body_pitch = 4.0 * ease
            sx, sy = 1.0 - 0.02 * ease, 1.0 + 0.04 * ease
            # Starts calmly tucked at f00 (angle=+22 deg), lifts smoothly HIGH UP-LEFT (-76 deg)!
            far_arm_xy = (px_base - 18.0 + body_dx - 6.0 * ease, py_base - 8.0 - 18.0 * ease)
            far_arm_ang = 22.0 - 98.0 * ease  # +22 -> -76 deg (high up-left windup clear of cheek!)
            far_arm_sc = (32.0 + 12.0 * ease, 36.0 + 10.0 * ease)
            # Near-side left paw pulls back onto hip for unmistakable silhouette distinction from left_paw
            near_arm_xy = (px_base - 4.0 + body_dx + 16.0 * ease, py_base - 8.0 + 4.0 * ease)
            near_arm_ang = 24.0 + 40.0 * ease
            ear_ang = -10.0 + 18.0 * ease
            head_img = lib["head_sw_rage"] if u > 0.25 else lib["head_sw"]
        elif t < 0.42:
            u = (t - 0.24) / 0.18
            ease = u * u
            body_dx = -4.0 - 14.0 * ease
            body_pitch = 4.0 + 10.0 * ease
            sx, sy = 0.98 + 0.12 * ease, 1.04 - 0.11 * ease
            far_arm_xy = (px_base - 28.0 - 12.0 * ease, py_base - 26.0 + 22.0 * ease)
            far_arm_ang = -76.0 + 62.0 * ease  # whips down to crisp forward-left strike (-14 deg)!
            far_arm_sc = (44.0 + 14.0 * ease, 46.0 + 4.0 * ease)
            near_arm_xy = (px_base + 8.0 - 6.0 * ease, py_base - 4.0 + 4.0 * ease)
            near_arm_ang = 64.0
            ear_ang = 8.0 - 30.0 * ease
            head_img = lib["head_sw_rage"]
        elif t < 0.58:
            u = (t - 0.42) / 0.16
            pulse = math.sin(math.pi * u)
            body_dx = -18.0 - 3.0 * pulse
            body_pitch = 14.0 + 2.5 * pulse
            sx, sy = 1.10 + 0.04 * pulse, 0.93 - 0.03 * pulse
            far_arm_xy = (px_base - 40.0 - 5.0 * pulse, py_base - 4.0 + 2.0 * pulse)
            far_arm_ang = -14.0 - 4.0 * pulse  # bold forward-left chop on EXACT SAME cursor spot!
            far_arm_sc = (58.0, 50.0)
            near_arm_xy = (px_base + 2.0, py_base)
            near_arm_ang = 64.0
            ear_ang = -22.0 - 5.0 * pulse
            head_img = lib["head_sw_rage"]
        else:
            u = (t - 0.58) / 0.42
            ease = 1.0 - (1.0 - u) ** 2
            body_dx = -18.0 * (1.0 - ease)
            body_pitch = 14.0 * (1.0 - ease)
            sx, sy = 1.10 - 0.10 * ease, 0.93 + 0.07 * ease
            far_arm_xy = (px_base - 40.0 + 22.0 * ease, py_base - 4.0 - 4.0 * ease)
            far_arm_ang = -14.0 + 36.0 * ease
            far_arm_sc = (58.0 - 26.0 * ease, 50.0 - 14.0 * ease)
            near_arm_xy = (px_base + 2.0 - 6.0 * ease, py_base - 8.0 * ease)
            near_arm_ang = 64.0 - 40.0 * ease
            ear_ang = -22.0 + 12.0 * ease
            head_img = lib["head_sw_rage"] if u < 0.65 else lib["head_sw"]

        px = px_base + body_dx
        py = py_base + (1.0 - sy) * 28.0
        hx, hy = px - 10.0 - 4.0 * (body_pitch / 14.0), py - 48.0

        canvas = _draw_part_pivot(
            canvas, lib["ear_l"], pivot_norm=(0.72, 0.92), world_xy=(hx - 10.0, hy - 26.0),
            target_w=52, target_h=84, angle_deg=ear_ang * 0.9 + 4.0, feather_edge="bottom", shade_mult=0.94,
        )
        canvas = _draw_part_pivot(
            canvas, lib["arm_w"], pivot_norm=(0.76, 0.22), world_xy=far_arm_xy,
            target_w=far_arm_sc[0], target_h=far_arm_sc[1], angle_deg=far_arm_ang, feather_edge="top", shade_mult=0.97,
        )
        canvas = _draw_part_pivot(
            canvas, lib["tail"], pivot_norm=(0.25, 0.55), world_xy=(px + 30.0, py + 4.0),
            target_w=34, target_h=34,
        )
        canvas = _draw_part_pivot(
            canvas, lib["foot_w"], pivot_norm=(0.55, 0.40), world_xy=(px - 14.0, py + 24.0),
            target_w=46, target_h=22, feather_edge="top", shade_mult=0.92,
        )
        canvas = _draw_part_pivot(
            canvas, lib["torso_w"], pivot_norm=(0.50, 0.65), world_xy=(px, py),
            target_w=76 * sx, target_h=72 * sy, angle_deg=body_pitch,
        )
        canvas = _draw_part_pivot(
            canvas, lib["foot_w"], pivot_norm=(0.55, 0.40), world_xy=(px + 6.0, py + 26.0),
            target_w=48, target_h=23, feather_edge="top",
        )
        canvas = _draw_part_pivot(
            canvas, head_img, pivot_norm=(0.52, 0.72), world_xy=(hx, hy),
            target_w=104, target_h=84, angle_deg=body_pitch * 0.50,
        )
        canvas = _draw_part_pivot(
            canvas, lib["ear_r"], pivot_norm=(0.28, 0.92), world_xy=(hx + 14.0, hy - 26.0),
            target_w=54, target_h=86, angle_deg=ear_ang - 10.0, feather_edge="bottom",
        )
        canvas = _draw_part_pivot(
            canvas, lib["arm_w"], pivot_norm=(0.76, 0.22), world_xy=near_arm_xy,
            target_w=32, target_h=36, angle_deg=near_arm_ang, feather_edge="top",
        )

    else:  # both_paws (12f SW: crouch coil -> high airborne rear-up BOTH arms wide/high -> dive -> double-paw slam -> spring hop!)
        near_flip = False
        if t < 0.16:
            u = t / 0.16
            ease = math.sin(0.5 * math.pi * u)
            body_dx = 5.0 * ease
            body_pitch = 8.0 * ease
            sx, sy = 1.0 + 0.16 * ease, 1.0 - 0.16 * ease
            hop_y = 0.0
            grounded = True
            arm_l_xy = (px_base - 18.0 + body_dx, py_base - 6.0 + 8.0 * ease)
            arm_r_xy = (px_base - 4.0 + body_dx, py_base - 6.0 + 8.0 * ease)
            arm_l_ang, arm_r_ang = 22.0, 24.0
            arm_sc = (34.0, 38.0)
            ear_ang = -10.0 + 18.0 * ease
            air_kick = 0.0
            head_img = lib["head_sw_rage"] if u > 0.35 else lib["head_sw"]
        elif t < 0.36:
            # Explosive high airborne rear-up: BOTH arms flung WIDE & HIGH clear of face!
            u = (t - 0.16) / 0.20
            ease = math.sin(0.5 * math.pi * u)
            body_dx = 5.0 - 8.0 * ease
            body_pitch = 8.0 - 20.0 * ease
            sx, sy = 1.16 - 0.22 * ease, 0.84 + 0.24 * ease
            hop_y = 26.0 * ease
            grounded = False
            near_flip = True  # near arm flings UP-RIGHT while far arm flings UP-LEFT!
            arm_l_xy = (px_base - 22.0 + body_dx, py_base - 18.0 - 12.0 * ease)
            arm_r_xy = (px_base + 16.0 + body_dx, py_base - 16.0 - 12.0 * ease)
            arm_l_ang = -54.0 - 30.0 * ease  # high UP-LEFT!
            arm_r_ang = 54.0 + 30.0 * ease   # flipped high UP-RIGHT!
            arm_sc = (44.0, 46.0)
            ear_ang = 8.0 - 26.0 * ease
            air_kick = ease
            head_img = lib["head_sw_rage"]
        elif t < 0.48:
            # Mid-air diagonal forward-left pounce dive!
            u = (t - 0.36) / 0.12
            ease = u * u
            body_dx = -3.0 - 18.0 * ease
            body_pitch = -12.0 + 28.0 * ease
            sx, sy = 0.94 + 0.24 * ease, 1.08 - 0.24 * ease
            hop_y = 26.0 * (1.0 - ease)
            grounded = hop_y < 2.0
            arm_l_xy = (px_base - 24.0 - 18.0 * ease, py_base - 24.0 + 18.0 * ease)
            arm_r_xy = (px_base - 10.0 - 22.0 * ease, py_base - 22.0 + 20.0 * ease)
            arm_l_ang = -62.0 + 44.0 * ease
            arm_r_ang = -52.0 + 38.0 * ease
            arm_sc = (50.0 + 6.0 * ease, 48.0)
            ear_ang = -18.0 - 20.0 * ease
            air_kick = 1.0 - ease
            head_img = lib["head_sw_rage"]
        elif t < 0.64:
            # HEAVY DOUBLE-PAW POUNCE-SLAM ON LOWER-LEFT CURSOR!
            u = (t - 0.48) / 0.16
            pulse = math.sin(math.pi * u)
            body_dx = -21.0 - 3.0 * pulse
            body_pitch = 16.0 + 3.0 * pulse
            sx, sy = 1.18 + 0.04 * pulse, 0.84 - 0.03 * pulse
            hop_y = 0.0
            grounded = True
            arm_l_xy = (px_base - 44.0 - 4.0 * pulse, py_base - 6.0 + 2.0 * pulse)
            arm_r_xy = (px_base - 32.0 - 4.0 * pulse, py_base - 2.0 + 2.0 * pulse)
            arm_l_ang, arm_r_ang = -18.0, -10.0  # crisp horizontal/diagonal forward-left slam right above ground!
            arm_sc = (56.0, 48.0)
            ear_ang = -38.0 - 5.0 * pulse
            air_kick = 0.0
            head_img = lib["head_sw_rage"]
        else:
            # Mini spring hop rebound back to calm SW!
            u = (t - 0.64) / 0.36
            ease = 1.0 - (1.0 - u) ** 2
            rebound_air = math.sin(math.pi * min(1.0, u / 0.72)) if u < 0.72 else 0.0
            body_dx = -21.0 * (1.0 - ease)
            body_pitch = 16.0 * (1.0 - ease)
            sx, sy = 1.18 - 0.18 * ease, 0.84 + 0.16 * ease
            hop_y = 10.0 * rebound_air
            grounded = hop_y < 2.0
            arm_l_xy = (px_base - 44.0 + 26.0 * ease, py_base - 6.0 - 2.0 * ease)
            arm_r_xy = (px_base - 32.0 + 28.0 * ease, py_base - 2.0 - 6.0 * ease)
            arm_l_ang = -18.0 + 40.0 * ease
            arm_r_ang = -10.0 + 34.0 * ease
            arm_sc = (56.0 - 24.0 * ease, 48.0 - 12.0 * ease)
            ear_ang = -38.0 + 28.0 * ease
            air_kick = 0.35 * rebound_air
            head_img = lib["head_sw_rage"] if u < 0.55 else lib["head_sw"]

        px = px_base + body_dx
        py = py_base + (1.0 - sy) * 28.0
        hx, hy = px - 10.0 - 5.0 * (body_pitch / 18.0), py - 46.0 - 6.0 * air_kick

        canvas = _draw_part_pivot(
            canvas, lib["ear_l"], pivot_norm=(0.72, 0.92), world_xy=(hx - 12.0, hy - 26.0),
            target_w=52, target_h=84, angle_deg=ear_ang * 0.85 + 14.0 * air_kick, feather_edge="bottom", shade_mult=0.94,
        )
        canvas = _draw_part_pivot(
            canvas, lib["ear_r"], pivot_norm=(0.28, 0.92), world_xy=(hx + 14.0, hy - 26.0),
            target_w=54, target_h=86, angle_deg=ear_ang - 14.0 * air_kick, feather_edge="bottom",
        )
        canvas = _draw_part_pivot(
            canvas, lib["arm_w"], pivot_norm=(0.76, 0.22), world_xy=arm_l_xy,
            target_w=arm_sc[0], target_h=arm_sc[1], angle_deg=arm_l_ang, feather_edge="top", shade_mult=0.92,
        )
        canvas = _draw_part_pivot(
            canvas, lib["tail"], pivot_norm=(0.25, 0.55), world_xy=(px + 30.0, py + 4.0 - 12.0 * max(0.0, body_pitch / 18.0)),
            target_w=36, target_h=36,
        )
        if air_kick > 0.25:
            canvas = _draw_part_pivot(
                canvas, lib["hind_pad_l"], pivot_norm=(0.50, 0.20), world_xy=(px - 10.0, py + 24.0),
                target_w=26, target_h=32, angle_deg=20.0 * air_kick, shade_mult=0.92,
            )
            canvas = _draw_part_pivot(
                canvas, lib["hind_pad_r"], pivot_norm=(0.50, 0.20), world_xy=(px + 14.0, py + 24.0),
                target_w=26, target_h=32, angle_deg=32.0 * air_kick,
            )
        else:
            canvas = _draw_part_pivot(
                canvas, lib["foot_w"], pivot_norm=(0.55, 0.40), world_xy=(px - 12.0, py + 24.0),
                target_w=46, target_h=22, feather_edge="top", shade_mult=0.92,
            )
            canvas = _draw_part_pivot(
                canvas, lib["foot_w"], pivot_norm=(0.55, 0.40), world_xy=(px + 8.0, py + 26.0),
                target_w=48, target_h=23, feather_edge="top",
            )
        canvas = _draw_part_pivot(
            canvas, lib["torso_w"], pivot_norm=(0.50, 0.65), world_xy=(px, py),
            target_w=76 * sx, target_h=72 * sy, angle_deg=body_pitch,
        )
        canvas = _draw_part_pivot(
            canvas, head_img, pivot_norm=(0.52, 0.72), world_xy=(hx, hy),
            target_w=104, target_h=86, angle_deg=body_pitch * 0.45,
        )
        canvas = _draw_part_pivot(
            canvas, lib["arm_w"], pivot_norm=(0.76, 0.22), world_xy=arm_r_xy,
            target_w=arm_sc[0], target_h=arm_sc[1], angle_deg=arm_r_ang, flip_x=near_flip, feather_edge="top",
        )

    frame = _finish_snowball_frame(
        canvas,
        baseline_y=224,
        hop_y=hop_y,
        grounded=grounded,
        add_shadow=True,
    )
    return frame, grounded


def _bake_all_17_animations(
    parts: dict[str, np.ndarray],
    heroes: dict[str, np.ndarray],
) -> tuple[dict[str, dict[str, list[np.ndarray]]], set[tuple[str, str, int]]]:
    """Bake crisp, articulated, baseline-locked 256x256 V5 3D Snowball frames for ALL 17 states (270 frames)."""
    frames: dict[str, dict[str, list[np.ndarray]]] = {st: {} for st in CANONICAL_STATES}
    airborne_keys: set[tuple[str, str, int]] = set()
    carrot = heroes["carrot_prop"]
    lib = _build_snowball_rig_library(parts, heroes)

    view_plates: dict[str, np.ndarray] = {
        "S": heroes["master_idle"],
        "SW": heroes.get("view_SW", heroes["master_idle"]),
        "W": heroes.get("view_W", heroes["master_idle"]),
        "NW": heroes.get("view_NW", heroes["master_idle"]),
        "N": heroes.get("view_N", heroes["master_idle"]),
    }

    # 1. IDLE (8 frames x 5 views @ 8fps = 40f): breathing + genuine eye blink (f05..f06) + independent ear twitch (f02..f03)!
    idle_curve = [
        (1.000, 1.000, 0.0, 0.0, False),
        (0.992, 1.014, 0.6, 0.0, False),
        (0.985, 1.024, 1.0, 7.5, False),   # crisp right-ear twitch!
        (0.990, 1.018, 0.6, -3.5, False),  # ear spring settle
        (1.002, 0.998, 0.0, 0.0, False),
        (1.012, 0.988, -0.6, 0.0, True),   # genuine eye blink!
        (1.014, 0.986, -0.7, 0.0, True),   # hold blink (250ms total @ 8fps)
        (1.005, 0.995, -0.3, 0.0, False),
    ]
    for v in CANONICAL_VIEWS_5:
        base = view_plates[v]
        blink_base = _make_snowball_idle_blink_plate(base, v, parts)
        seq: list[np.ndarray] = []
        for (sx, sy, rot, ear_tw, is_blink) in idle_curve:
            plate = blink_base if is_blink else base
            if abs(ear_tw) > 0.2:
                plate = _twitch_ear_tip_plate(plate, ear_tw, side="right")
            seq.append(_warp(plate, scale_x=sx, scale_y=sy, rotate_deg=rot, target_h_ratio=0.80))
        frames["idle"][v] = seq

    # 2. WALK (12 frames x 5 views @ 18fps = 60f): GENUINE paired bunny-hop cycle with real moving legs & feet!
    for v in CANONICAL_VIEWS_5:
        seq = []
        for i in range(12):
            fr, is_g = _render_snowball_hop_frame(lib, v, i / 12.0, is_run=False)
            seq.append(fr)
            if not is_g:
                airborne_keys.add(("walk", v, i))
        frames["walk"][v] = seq

    # 3. RUN (10 frames x 5 views @ 24fps = 50f): GENUINE high-energy Superman bunny bound with airborne flight!
    for v in CANONICAL_VIEWS_5:
        seq = []
        expr_r = parts.get("expr_cheeky") if v == "S" else None
        for i in range(10):
            fr, is_g = _render_snowball_hop_frame(lib, v, i / 10.0, is_run=True, expr_override=expr_r)
            seq.append(fr)
            if not is_g:
                airborne_keys.add(("run", v, i))
        frames["run"][v] = seq

    # 4. DRAG_TOY (4 frames x 5 views @ 12fps = 20f): chasing & hugging 3D orange carrot with real hop stride!
    for v in CANONICAL_VIEWS_5:
        if v == "S" and "drag_carrot" in heroes:
            dc = heroes["drag_carrot"]
            frames["drag_toy"][v] = [
                _warp(dc, scale_x=sx, scale_y=sy, rotate_deg=rot, target_h_ratio=0.80)
                for (sx, sy, rot) in [
                    (1.06, 0.94, -3.5),
                    (0.95, 1.06, 4.5),
                    (1.04, 0.96, -2.0),
                    (0.98, 1.03, 2.5),
                ]
            ]
        else:
            seq = []
            use_prop = carrot if v in ("SW", "W") else None
            for i in range(4):
                fr, is_g = _render_snowball_hop_frame(lib, v, (i * 0.25 + 0.08) % 1.0, is_run=False, prop_rgba=use_prop)
                seq.append(fr)
                if not is_g:
                    airborne_keys.add(("drag_toy", v, i))
            frames["drag_toy"][v] = seq

    # 5. SIT (3 frames @ 4fps, S): full-body seamless V5 puppy-plead sitting pose!
    sit_hero = heroes.get("sit_puppy", heroes["master_idle"])
    frames["sit"]["S"] = [
        _warp(sit_hero, scale_x=sx, scale_y=sy, rotate_deg=rot, target_h_ratio=0.78)
        for (sx, sy, rot) in [(1.00, 1.00, 0.0), (0.98, 1.024, 1.6), (1.02, 0.982, -1.4)]
    ]

    # 6. LOADING (6 distinct frames @ 9fps, S): all 5 unique V5 glossy pink dumbbell poses!
    l0 = heroes["loading_0"]
    l1 = heroes["loading_1"]
    lp = heroes.get("loading_push", heroes["loading_dumbbell"])
    l2 = heroes["loading_2"]
    l3 = heroes["loading_3"]
    loading_seq = [
        (l0, 1.05, 0.94, -1.8),
        (l1, 1.00, 1.00, 0.0),
        (lp, 0.97, 1.03, 1.8),
        (l2, 0.95, 1.06, 1.2),
        (l3, 0.99, 1.02, -2.0),
        (l1, 1.03, 0.97, 1.2),
    ]
    frames["loading"]["S"] = [
        _warp(img, scale_x=sx, scale_y=sy, rotate_deg=rot, target_h_ratio=0.80)
        for (img, sx, sy, rot) in loading_seq
    ]

    # 7. LIE_DOWN (3 frames @ 4fps, S): seamless V5 belly-flop sploot
    ld_hero = heroes["lie_down"]
    frames["lie_down"]["S"] = [
        _warp(ld_hero, scale_x=sx, scale_y=sy, rotate_deg=rot, target_h_ratio=0.64, target_w_ratio=0.82)
        for (sx, sy, rot) in [(0.98, 1.02, -1.0), (1.03, 0.97, 0.8), (1.01, 0.99, 0.0)]
    ]

    # 8. SLEEP (3 frames @ 4fps, S): cozy V5 white bunny loaf breathing softly
    sl_hero = heroes["sleep"]
    frames["sleep"]["S"] = [
        _warp(sl_hero, scale_x=sx, scale_y=sy, target_h_ratio=0.62, target_w_ratio=0.80)
        for (sx, sy) in [(1.00, 1.00), (1.04, 0.96), (1.02, 0.98)]
    ]

    # 9. WAKE_UP (5 frames @ 10fps, S): sleepy -> startled mid-hop jump -> recover
    wu_hero = heroes["wake_up"]
    frames["wake_up"]["S"] = [
        _warp(sl_hero, scale_x=1.06, scale_y=0.92, target_h_ratio=0.62, target_w_ratio=0.80),
        _warp(wu_hero, scale_x=0.92, scale_y=1.10, rotate_deg=-4.0, target_h_ratio=0.80),
        _warp(wu_hero, scale_x=0.96, scale_y=1.05, rotate_deg=3.0, target_h_ratio=0.80),
        _warp(heroes["master_idle"], scale_x=1.05, scale_y=0.94, rotate_deg=-1.5, target_h_ratio=0.80),
        _warp(heroes["master_idle"], scale_x=1.00, scale_y=1.00, target_h_ratio=0.80),
    ]

    # 10. STRETCH (5 frames @ 7fps, S): anticipate -> big joyful bunny bow stretch -> rebound
    st_hero = heroes["stretch"]
    frames["stretch"]["S"] = [
        _warp(heroes["master_idle"], scale_x=1.05, scale_y=0.94, target_h_ratio=0.78),
        _warp(st_hero, scale_x=0.99, scale_y=1.01, target_h_ratio=0.74, target_w_ratio=0.82),
        _warp(st_hero, scale_x=1.07, scale_y=0.93, rotate_deg=1.5, target_h_ratio=0.74, target_w_ratio=0.84),
        _warp(st_hero, scale_x=1.02, scale_y=0.98, target_h_ratio=0.74, target_w_ratio=0.82),
        _warp(heroes["master_idle"], scale_x=1.00, scale_y=1.00, target_h_ratio=0.80),
    ]

    # 11. LEFT_PAW (10 frames @ 28fps, SW cursor-targeted!)
    frames["left_paw"]["S"] = []
    for i in range(10):
        fr, is_g = _render_snowball_click_sw(lib, "left_paw", i, 10)
        frames["left_paw"]["S"].append(fr)
        if not is_g:
            airborne_keys.add(("left_paw", "S", i))

    # 12. RIGHT_PAW (10 frames @ 28fps, SW cursor-targeted — cross-body right arm to SAME cursor spot!)
    frames["right_paw"]["S"] = []
    for i in range(10):
        fr, is_g = _render_snowball_click_sw(lib, "right_paw", i, 10)
        frames["right_paw"]["S"].append(fr)
        if not is_g:
            airborne_keys.add(("right_paw", "S", i))

    # 13. BOTH_PAWS (12 frames @ 24fps, SW crouch coil -> high rear-up -> airborne dive -> double-paw slam!)
    frames["both_paws"]["S"] = []
    for i in range(12):
        fr, is_g = _render_snowball_click_sw(lib, "both_paws", i, 12)
        frames["both_paws"]["S"].append(fr)
        if not is_g:
            airborne_keys.add(("both_paws", "S", i))

    # 14. ROLL (16 frames @ 24fps, S): True 3D-style side-3/4 (yaw ~62 deg) forward-somersault Snowball sphere!
    # >= 12 frames automatically engages Track D elastic scroll-roll & guaranteed upright finish-out!
    frames["roll"]["S"] = [_render_snowball_roll_3d(lib, i, 16) for i in range(16)]
    for i in range(16):
        airborne_keys.add(("roll", "S", i))

    # 15. VOICE (5 frames @ 9fps, S): iconic hands-on-hips big joyful chaotic buck-tooth laugh/roar!
    vo_hero = heroes["voice_shout"]
    frames["voice"]["S"] = [
        _warp(vo_hero, scale_x=1.08, scale_y=0.90, rotate_deg=-3.5, target_h_ratio=0.80),
        _warp(vo_hero, scale_x=0.93, scale_y=1.09, rotate_deg=-2.5, target_h_ratio=0.80),
        _warp(vo_hero, scale_x=1.05, scale_y=1.02, rotate_deg=3.0, target_h_ratio=0.80),
        _warp(vo_hero, scale_x=0.96, scale_y=1.05, rotate_deg=-1.8, target_h_ratio=0.80),
        _warp(vo_hero, scale_x=1.00, scale_y=1.00, rotate_deg=0.0, target_h_ratio=0.80),
    ]

    # 16. PURR_TURN (10 frames @ 12fps, S): smooth 360-degree happy V5 turnaround
    purr_s = heroes.get("purr_happy", heroes["master_idle"])
    purr_steps: list[tuple[np.ndarray, bool, float, float, float, float]] = [
        (purr_s, False, 1.04, 0.96, -2.0, 0.0),
        (view_plates["SW"], False, 0.96, 1.04, 3.0, -2.0),
        (view_plates["W"], False, 0.94, 1.06, 4.0, -2.0),
        (view_plates["NW"], False, 0.96, 1.04, 2.0, 0.0),
        (view_plates["N"], False, 0.97, 1.03, 0.0, 0.0),
        (view_plates["NW"], True, 0.96, 1.04, -2.5, 1.0),
        (view_plates["W"], True, 0.94, 1.06, -4.0, 2.0),
        (view_plates["SW"], True, 0.96, 1.04, -3.0, 2.0),
        (purr_s, False, 1.06, 0.94, 2.0, 0.0),
        (purr_s, False, 1.00, 1.00, 0.0, 0.0),
    ]
    frames["purr_turn"]["S"] = [
        _warp(src, flip_x=fl, scale_x=sx, scale_y=sy, rotate_deg=rot, offset_x=ox, target_h_ratio=0.80)
        for (src, fl, sx, sy, rot, ox) in purr_steps
    ]

    # 17. SPIN_FALL (12 frames @ 14fps, S): full 360-degree dizzy whirlwind spin -> stagger -> belly-up flop!
    sp_dizzy = heroes["spin_dizzy"]
    sp_flat = heroes["spin_fall_flat"]
    frames["spin_fall"]["S"] = [
        _warp(sp_dizzy, scale_x=1.04, scale_y=0.96, rotate_deg=-8.0, target_h_ratio=0.78),
        _warp(view_plates["SW"], scale_x=0.94, scale_y=1.06, rotate_deg=8.0, offset_x=-2.0, target_h_ratio=0.80),
        _warp(view_plates["W"], scale_x=0.92, scale_y=1.08, rotate_deg=11.0, offset_x=-3.0, target_h_ratio=0.80),
        _warp(view_plates["NW"], scale_x=0.94, scale_y=1.06, rotate_deg=8.0, offset_x=-1.0, target_h_ratio=0.80),
        _warp(view_plates["N"], scale_x=0.96, scale_y=1.04, rotate_deg=0.0, target_h_ratio=0.80),
        _warp(view_plates["NW"], flip_x=True, scale_x=0.94, scale_y=1.06, rotate_deg=-8.0, offset_x=1.0, target_h_ratio=0.80),
        _warp(view_plates["W"], flip_x=True, scale_x=0.92, scale_y=1.08, rotate_deg=-11.0, offset_x=3.0, target_h_ratio=0.80),
        _warp(sp_dizzy, scale_x=0.96, scale_y=1.05, rotate_deg=-14.0, target_h_ratio=0.78),
        _warp(sp_dizzy, flip_x=True, scale_x=1.05, scale_y=0.94, rotate_deg=16.0, target_h_ratio=0.76),
        _warp(sp_flat, scale_x=1.14, scale_y=0.84, rotate_deg=-4.0, target_h_ratio=0.64, target_w_ratio=0.84),
        _warp(sp_flat, scale_x=0.98, scale_y=1.02, rotate_deg=2.5, target_h_ratio=0.64, target_w_ratio=0.82),
        _warp(sp_flat, scale_x=1.00, scale_y=1.00, rotate_deg=0.0, target_h_ratio=0.64, target_w_ratio=0.82),
    ]

    return frames, airborne_keys


def _bake_snowball_acts(heroes: dict[str, np.ndarray]) -> dict[str, dict[str, list[np.ndarray]]]:
    """Author all 7 canonical autonomous acts from Snowball's approved V5 3D plates."""
    view_plates = {
        "S": heroes["master_idle"],
        "SW": heroes.get("view_SW", heroes["master_idle"]),
        "W": heroes.get("view_W", heroes["master_idle"]),
        "NW": heroes.get("view_NW", heroes["master_idle"]),
        "N": heroes.get("view_N", heroes["master_idle"]),
    }
    return bake_canonical_acts(
        view_plates,
        happy_pose=heroes.get("purr_happy", heroes["master_idle"]),
        sit_pose=heroes.get("sit_puppy", heroes["master_idle"]),
        paw_left_pose=heroes["rage_left_paw"],
        paw_right_pose=heroes.get("right_paw", heroes["rage_left_paw"]),
        stretch_pose=heroes["stretch"],
        surprised_pose=heroes["wake_up"],
        cheeky_pose=heroes["master_idle"],
        canvas_size=256,
        baseline_y=224,
        inner_hex=INNER_HEX,
        inner_px=INNER_PX,
        outer_hex=OUTER_HEX,
        outer_px=OUTER_PX,
        target_h_ratio=0.78,
        target_w_ratio=0.78,
    )


def _build_rig_json() -> dict[str, Any]:
    """Build 100% rig.schema.json-compliant 20-bone Snowball 2.5D rig preserving canonical bind coordinates."""
    bones = [
        {"id": "root", "parent": None, "x": 128, "y": 224, "length": 0, "rotationDeg": 0, "scaleX": 1, "scaleY": 1, "colorHex": "#F5B731"},
        {"id": "pelvis", "parent": "root", "x": 0, "y": -26, "length": 18, "rotationDeg": -90, "scaleX": 1, "scaleY": 1, "colorHex": "#F5B731"},
        {"id": "spine", "parent": "pelvis", "x": 0, "y": -20, "length": 22, "rotationDeg": -90, "scaleX": 1, "scaleY": 1, "colorHex": "#F5B731"},
        {"id": "chest", "parent": "spine", "x": 0, "y": -18, "length": 16, "rotationDeg": -90, "scaleX": 1, "scaleY": 1, "colorHex": "#F5B731"},
        {"id": "neck", "parent": "chest", "x": 0, "y": -12, "length": 12, "rotationDeg": -90, "scaleX": 1, "scaleY": 1, "colorHex": "#F5B731"},
        {"id": "head", "parent": "neck", "x": 0, "y": -18, "length": 36, "rotationDeg": -90, "scaleX": 1, "scaleY": 1, "colorHex": "#F5B731"},
        {"id": "ear_l_base", "parent": "head", "x": -16, "y": -32, "length": 36, "rotationDeg": -106, "scaleX": 1, "scaleY": 1, "colorHex": "#38BDF8"},
        {"id": "ear_l_tip", "parent": "ear_l_base", "x": -10, "y": -34, "length": 32, "rotationDeg": -126, "scaleX": 1, "scaleY": 1, "colorHex": "#38BDF8"},
        {"id": "ear_r_base", "parent": "head", "x": 16, "y": -32, "length": 36, "rotationDeg": -74, "scaleX": 1, "scaleY": 1, "colorHex": "#F472B6"},
        {"id": "ear_r_tip", "parent": "ear_r_base", "x": 10, "y": -34, "length": 32, "rotationDeg": -54, "scaleX": 1, "scaleY": 1, "colorHex": "#F472B6"},
        {"id": "arm_l_shoulder", "parent": "chest", "x": -22, "y": 4, "length": 14, "rotationDeg": 120, "scaleX": 1, "scaleY": 1, "colorHex": "#4ADE80"},
        {"id": "arm_l_paw", "parent": "arm_l_shoulder", "x": -4, "y": 12, "length": 10, "rotationDeg": 98, "scaleX": 1, "scaleY": 1, "colorHex": "#4ADE80"},
        {"id": "arm_r_shoulder", "parent": "chest", "x": 22, "y": 4, "length": 14, "rotationDeg": 60, "scaleX": 1, "scaleY": 1, "colorHex": "#4ADE80"},
        {"id": "arm_r_paw", "parent": "arm_r_shoulder", "x": 4, "y": 12, "length": 10, "rotationDeg": 82, "scaleX": 1, "scaleY": 1, "colorHex": "#4ADE80"},
        {"id": "leg_l_hip", "parent": "pelvis", "x": -16, "y": 8, "length": 12, "rotationDeg": 120, "scaleX": 1, "scaleY": 1, "colorHex": "#FB923C"},
        {"id": "leg_l_foot", "parent": "leg_l_hip", "x": -6, "y": 12, "length": 10, "rotationDeg": 180, "scaleX": 1, "scaleY": 1, "colorHex": "#FB923C"},
        {"id": "leg_r_hip", "parent": "pelvis", "x": 16, "y": 8, "length": 12, "rotationDeg": 60, "scaleX": 1, "scaleY": 1, "colorHex": "#FB923C"},
        {"id": "leg_r_foot", "parent": "leg_r_hip", "x": 6, "y": 12, "length": 10, "rotationDeg": 0, "scaleX": 1, "scaleY": 1, "colorHex": "#FB923C"},
        {"id": "tail_base", "parent": "pelvis", "x": -26, "y": 4, "length": 14, "rotationDeg": -160, "scaleX": 1, "scaleY": 1, "colorHex": "#A78BFA"},
        {"id": "tail_tip", "parent": "tail_base", "x": -10, "y": -6, "length": 12, "rotationDeg": -168, "scaleX": 1, "scaleY": 1, "colorHex": "#A78BFA"},
    ]

    springs = [
        {"boneId": "ear_l_base", "stiffness": 185, "damping": 14, "mass": 1.0, "gravityScale": 0.35, "velocityInfluence": 0.30, "minAngleDeg": -42, "maxAngleDeg": 42},
        {"boneId": "ear_l_tip", "stiffness": 140, "damping": 12, "mass": 0.8, "gravityScale": 0.45, "velocityInfluence": 0.38, "minAngleDeg": -52, "maxAngleDeg": 52},
        {"boneId": "ear_r_base", "stiffness": 175, "damping": 13, "mass": 1.0, "gravityScale": 0.40, "velocityInfluence": 0.32, "minAngleDeg": -45, "maxAngleDeg": 45},
        {"boneId": "ear_r_tip", "stiffness": 130, "damping": 11, "mass": 0.85, "gravityScale": 0.50, "velocityInfluence": 0.42, "minAngleDeg": -58, "maxAngleDeg": 58},
        {"boneId": "tail_base", "stiffness": 220, "damping": 16, "mass": 0.7, "gravityScale": 0.20, "velocityInfluence": 0.24, "minAngleDeg": -32, "maxAngleDeg": 32},
        {"boneId": "tail_tip", "stiffness": 190, "damping": 14, "mass": 0.5, "gravityScale": 0.25, "velocityInfluence": 0.32, "minAngleDeg": -40, "maxAngleDeg": 40},
    ]

    expressions = {
        "neutral": {"label": {"vi": "Ngây thơ", "en": "Innocent"}, "overlayImage": "parts/expr_neutral.png", "eyeScaleY": 1.0, "browAngleDeg": 0, "mouthShape": "smile", "blinkEnabled": True, "blushAlpha": 0.12},
        "happy_purr": {"label": {"vi": "Vui nũng nịu", "en": "Happy Purr"}, "overlayImage": "parts/expr_happy_purr.png", "eyeScaleY": 0.25, "browAngleDeg": -4, "mouthShape": "open_happy", "blinkEnabled": False, "blushAlpha": 0.48},
        "puppy_plead": {"label": {"vi": "Mắt long lanh", "en": "Puppy Plead"}, "overlayImage": "parts/expr_puppy_plead.png", "eyeScaleY": 1.25, "browAngleDeg": -12, "mouthShape": "plead", "blinkEnabled": True, "blushAlpha": 0.22},
        "cheeky": {"label": {"vi": "Tinh nghịch", "en": "Cheeky"}, "overlayImage": "parts/expr_cheeky.png", "eyeScaleY": 0.9, "browAngleDeg": 8, "mouthShape": "smirk_teeth", "blinkEnabled": True, "blushAlpha": 0.14},
        "chaotic_rage": {"label": {"vi": "Đại ca gầm", "en": "Boss Rage"}, "overlayImage": "parts/expr_chaotic_rage.png", "eyeScaleY": 0.88, "browAngleDeg": 28, "mouthShape": "shout", "blinkEnabled": False, "blushAlpha": 0.0},
        "sleepy": {"label": {"vi": "Ngủ khò", "en": "Sleepy"}, "overlayImage": "parts/expr_sleepy.png", "eyeScaleY": 0.12, "browAngleDeg": -5, "mouthShape": "sleep", "blinkEnabled": False, "blushAlpha": 0.24},
        "surprised": {"label": {"vi": "Giật mình", "en": "Surprised"}, "overlayImage": "parts/expr_surprised.png", "eyeScaleY": 1.35, "browAngleDeg": -16, "mouthShape": "o_surprise", "blinkEnabled": False, "blushAlpha": 0.0},
        "dizzy": {"label": {"vi": "Choáng váng", "en": "Dizzy"}, "overlayImage": "parts/expr_dizzy.png", "eyeScaleY": 1.0, "browAngleDeg": 10, "mouthShape": "wobbly", "blinkEnabled": False, "blushAlpha": 0.28},
    }

    parts = [
        {
            "id": "tail",
            "boneId": "tail_base",
            "image": "parts/tail.png",
            "imagesByView": {"S": "parts/tail.png", "SW": "parts/tail.png", "NW": "parts/tail.png"},
            "width": 50,
            "height": 50,
            "pivotX": 0.60,
            "pivotY": 0.55,
            "offsetX": -2,
            "offsetY": 2,
        },
        {
            "id": "body",
            "boneId": "spine",
            "image": "parts/body.png",
            "imagesByView": {
                "S": "parts/body.png",
                "SW": "parts/body.png",
                "W": "parts/body_w.png",
                "NW": "parts/body_w.png",
                "N": "parts/body_n.png",
            },
            "width": 102,
            "height": 96,
            "pivotX": 0.5,
            "pivotY": 0.72,
            "offsetX": 0,
            "offsetY": 20,
        },
        {
            "id": "arm_l",
            "boneId": "arm_l_shoulder",
            "image": "parts/arm_l.png",
            "imagesByView": {"S": "parts/arm_l.png", "SW": "parts/arm_l.png", "W": "parts/arm_w.png"},
            "width": 36,
            "height": 46,
            "pivotX": 0.5,
            "pivotY": 0.18,
            "offsetX": 4,
            "offsetY": 12,
        },
        {
            "id": "arm_r",
            "boneId": "arm_r_shoulder",
            "image": "parts/arm_r.png",
            "imagesByView": {"S": "parts/arm_r.png", "SW": "parts/arm_r.png", "W": "parts/arm_w.png"},
            "width": 36,
            "height": 46,
            "pivotX": 0.5,
            "pivotY": 0.18,
            "offsetX": -4,
            "offsetY": 12,
        },
        {
            "id": "ear_l",
            "boneId": "ear_l_base",
            "image": "parts/ear_l.png",
            "imagesByView": {
                "S": "parts/ear_l.png",
                "SW": "parts/ear_l.png",
                "W": "parts/ear_w.png",
                "NW": "parts/ear_n_l.png",
                "N": "parts/ear_n_l.png",
            },
            "width": 72,
            "height": 108,
            "pivotX": 0.72,
            "pivotY": 0.92,
            "offsetX": 4,
            "offsetY": 10,
        },
        {
            "id": "ear_r",
            "boneId": "ear_r_base",
            "image": "parts/ear_r.png",
            "imagesByView": {
                "S": "parts/ear_r.png",
                "SW": "parts/ear_r.png",
                "W": "parts/ear_w.png",
                "NW": "parts/ear_n_r.png",
                "N": "parts/ear_n_r.png",
            },
            "width": 72,
            "height": 108,
            "pivotX": 0.28,
            "pivotY": 0.92,
            "offsetX": -4,
            "offsetY": 10,
        },
        {
            "id": "head",
            "boneId": "head",
            "image": "parts/head.png",
            "imagesByView": {
                "S": "parts/head.png",
                "SW": "parts/head.png",
                "W": "parts/head_w.png",
                "NW": "parts/head_n.png",
                "N": "parts/head_n.png",
            },
            "width": 126,
            "height": 108,
            "pivotX": 0.5,
            "pivotY": 0.66,
            "offsetX": 0,
            "offsetY": 12,
        },
    ]

    z_order = {
        "S": ["tail", "ear_r", "ear_l", "body", "arm_r", "arm_l", "head"],
        "SW": ["arm_r", "ear_r", "tail", "body", "head", "ear_l", "arm_l"],
        "W": ["ear_r", "body", "arm_l", "head", "ear_l"],
        "NW": ["head", "ear_l", "body", "ear_r", "tail"],
        "N": ["head", "body", "ear_l", "ear_r"],
    }

    animations = {
        "idle": {
            "fps": 60,
            "loop": True,
            "durationMs": 1400,
            "expression": "neutral",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"spine": {"y": 0, "scaleX": 1.0, "scaleY": 1.0}, "head": {"rotationDeg": 0}, "ear_l_base": {"rotationDeg": 0}, "ear_r_base": {"rotationDeg": 0}}},
                {"t": 0.5, "bones": {"spine": {"y": -3, "scaleX": 0.985, "scaleY": 1.03}, "head": {"y": -2, "rotationDeg": 2}, "ear_l_base": {"rotationDeg": -4}, "ear_r_base": {"rotationDeg": 5}}},
                {"t": 1.0, "bones": {"spine": {"y": 0, "scaleX": 1.0, "scaleY": 1.0}, "head": {"rotationDeg": 0}, "ear_l_base": {"rotationDeg": 0}, "ear_r_base": {"rotationDeg": 0}}},
            ],
        },
        "walk": {
            "fps": 60,
            "loop": True,
            "durationMs": 520,
            "expression": "neutral",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"pelvis": {"y": 4, "scaleX": 1.07, "scaleY": 0.92}, "ear_l_base": {"rotationDeg": 6}, "ear_r_base": {"rotationDeg": 8}, "arm_l_shoulder": {"rotationDeg": -16}, "arm_r_shoulder": {"rotationDeg": 16}}},
                {"t": 0.35, "bones": {"pelvis": {"y": -10, "scaleX": 0.94, "scaleY": 1.07}, "head": {"rotationDeg": -4}, "ear_l_base": {"rotationDeg": -18}, "ear_r_base": {"rotationDeg": -16}, "arm_l_shoulder": {"rotationDeg": 22}, "arm_r_shoulder": {"rotationDeg": -18}, "leg_l_hip": {"rotationDeg": 24}, "leg_r_hip": {"rotationDeg": -22}}},
                {"t": 0.72, "bones": {"pelvis": {"y": 5, "scaleX": 1.08, "scaleY": 0.91}, "head": {"rotationDeg": 3}, "ear_l_base": {"rotationDeg": 12}, "ear_r_base": {"rotationDeg": 14}, "arm_l_shoulder": {"rotationDeg": -12}, "arm_r_shoulder": {"rotationDeg": 12}}},
                {"t": 1.0, "bones": {"pelvis": {"y": 4, "scaleX": 1.07, "scaleY": 0.92}, "ear_l_base": {"rotationDeg": 6}, "ear_r_base": {"rotationDeg": 8}, "arm_l_shoulder": {"rotationDeg": -16}, "arm_r_shoulder": {"rotationDeg": 16}}},
            ],
        },
        "run": {
            "fps": 60,
            "loop": True,
            "durationMs": 360,
            "expression": "cheeky",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"pelvis": {"y": 6, "rotationDeg": 8, "scaleX": 1.11, "scaleY": 0.88}, "ear_l_base": {"rotationDeg": -22}, "ear_r_base": {"rotationDeg": -24}, "arm_l_shoulder": {"rotationDeg": -28}, "arm_r_shoulder": {"rotationDeg": 26}}},
                {"t": 0.45, "bones": {"pelvis": {"y": -14, "rotationDeg": -10, "scaleX": 0.91, "scaleY": 1.10}, "ear_l_base": {"rotationDeg": -38}, "ear_r_base": {"rotationDeg": -40}, "arm_l_shoulder": {"rotationDeg": 34}, "arm_r_shoulder": {"rotationDeg": -32}, "leg_l_hip": {"rotationDeg": 36}, "leg_r_hip": {"rotationDeg": -34}}},
                {"t": 1.0, "bones": {"pelvis": {"y": 6, "rotationDeg": 8, "scaleX": 1.11, "scaleY": 0.88}, "ear_l_base": {"rotationDeg": -22}, "ear_r_base": {"rotationDeg": -24}, "arm_l_shoulder": {"rotationDeg": -28}, "arm_r_shoulder": {"rotationDeg": 26}}},
            ],
        },
        "sit": {
            "fps": 60,
            "loop": True,
            "durationMs": 1600,
            "expression": "puppy_plead",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"pelvis": {"y": 7, "scaleX": 1.06, "scaleY": 0.93}, "head": {"rotationDeg": -4}, "ear_l_base": {"rotationDeg": 8}, "ear_r_base": {"rotationDeg": 12}}},
                {"t": 0.5, "bones": {"pelvis": {"y": 5, "scaleX": 1.04, "scaleY": 0.96}, "head": {"rotationDeg": 3}, "ear_l_base": {"rotationDeg": 14}, "ear_r_base": {"rotationDeg": 16}}},
                {"t": 1.0, "bones": {"pelvis": {"y": 7, "scaleX": 1.06, "scaleY": 0.93}, "head": {"rotationDeg": -4}, "ear_l_base": {"rotationDeg": 8}, "ear_r_base": {"rotationDeg": 12}}},
            ],
        },
        "loading": {
            "fps": 60,
            "loop": True,
            "durationMs": 800,
            "expression": "chaotic_rage",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"pelvis": {"y": 5, "scaleX": 1.06, "scaleY": 0.93}, "arm_l_shoulder": {"rotationDeg": -20}, "arm_r_shoulder": {"rotationDeg": 20}}},
                {"t": 0.5, "bones": {"pelvis": {"y": -4, "scaleX": 0.96, "scaleY": 1.05}, "arm_l_shoulder": {"rotationDeg": -115}, "arm_r_shoulder": {"rotationDeg": 115}, "ear_l_base": {"rotationDeg": -16}, "ear_r_base": {"rotationDeg": 16}}},
                {"t": 1.0, "bones": {"pelvis": {"y": 5, "scaleX": 1.06, "scaleY": 0.93}, "arm_l_shoulder": {"rotationDeg": -20}, "arm_r_shoulder": {"rotationDeg": 20}}},
            ],
        },
        "lie_down": {
            "fps": 60,
            "loop": True,
            "durationMs": 2000,
            "expression": "sleepy",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"pelvis": {"y": 18, "scaleX": 1.12, "scaleY": 0.84}, "head": {"y": 8, "rotationDeg": 4}, "ear_l_base": {"rotationDeg": 28}, "ear_r_base": {"rotationDeg": 32}}},
                {"t": 0.5, "bones": {"pelvis": {"y": 19, "scaleX": 1.15, "scaleY": 0.81}, "head": {"y": 9, "rotationDeg": 6}, "ear_l_base": {"rotationDeg": 32}, "ear_r_base": {"rotationDeg": 36}}},
                {"t": 1.0, "bones": {"pelvis": {"y": 18, "scaleX": 1.12, "scaleY": 0.84}, "head": {"y": 8, "rotationDeg": 4}, "ear_l_base": {"rotationDeg": 28}, "ear_r_base": {"rotationDeg": 32}}},
            ],
        },
        "sleep": {
            "fps": 60,
            "loop": True,
            "durationMs": 2400,
            "expression": "sleepy",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"pelvis": {"y": 20, "scaleX": 1.14, "scaleY": 0.82}, "head": {"y": 10, "rotationDeg": 8}, "ear_l_base": {"rotationDeg": 38}, "ear_r_base": {"rotationDeg": 42}}},
                {"t": 0.5, "bones": {"pelvis": {"y": 18, "scaleX": 1.18, "scaleY": 0.86}, "head": {"y": 9, "rotationDeg": 6}, "ear_l_base": {"rotationDeg": 34}, "ear_r_base": {"rotationDeg": 38}}},
                {"t": 1.0, "bones": {"pelvis": {"y": 20, "scaleX": 1.14, "scaleY": 0.82}, "head": {"y": 10, "rotationDeg": 8}, "ear_l_base": {"rotationDeg": 38}, "ear_r_base": {"rotationDeg": 42}}},
            ],
        },
        "wake_up": {
            "fps": 60,
            "loop": False,
            "durationMs": 550,
            "expression": "surprised",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"pelvis": {"y": 16, "scaleX": 1.12, "scaleY": 0.85}}},
                {"t": 0.35, "bones": {"pelvis": {"y": -14, "scaleX": 0.90, "scaleY": 1.12}, "ear_l_base": {"rotationDeg": -26}, "ear_r_base": {"rotationDeg": 24}, "arm_l_shoulder": {"rotationDeg": -45}, "arm_r_shoulder": {"rotationDeg": 45}}},
                {"t": 0.75, "bones": {"pelvis": {"y": 4, "scaleX": 1.06, "scaleY": 0.94}}},
                {"t": 1.0, "bones": {"pelvis": {"y": 0, "scaleX": 1.0, "scaleY": 1.0}}},
            ],
        },
        "stretch": {
            "fps": 60,
            "loop": False,
            "durationMs": 800,
            "expression": "happy_purr",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"spine": {"y": 0, "scaleX": 1.0, "scaleY": 1.0}}},
                {"t": 0.4, "bones": {"spine": {"y": 6, "scaleX": 1.14, "scaleY": 0.86}, "head": {"y": 6, "rotationDeg": -10}, "arm_l_shoulder": {"rotationDeg": -52}, "arm_r_shoulder": {"rotationDeg": 52}, "ear_l_base": {"rotationDeg": -18}, "ear_r_base": {"rotationDeg": 18}}},
                {"t": 0.75, "bones": {"spine": {"y": 4, "scaleX": 1.12, "scaleY": 0.88}, "head": {"y": 5, "rotationDeg": -8}}},
                {"t": 1.0, "bones": {"spine": {"y": 0, "scaleX": 1.0, "scaleY": 1.0}, "head": {"y": 0, "rotationDeg": 0}}},
            ],
        },
        "left_paw": {
            "fps": 60,
            "loop": False,
            "durationMs": 350,
            "expression": "cheeky",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"spine": {"rotationDeg": 6}, "arm_l_shoulder": {"rotationDeg": 24}}},
                {"t": 0.35, "bones": {"spine": {"x": -8, "rotationDeg": -10, "scaleX": 1.06, "scaleY": 0.95}, "arm_l_shoulder": {"rotationDeg": -82}, "arm_l_paw": {"rotationDeg": -25}, "ear_l_base": {"rotationDeg": -16}}},
                {"t": 1.0, "bones": {"spine": {"x": 0, "rotationDeg": 0, "scaleX": 1.0, "scaleY": 1.0}, "arm_l_shoulder": {"rotationDeg": 0}, "arm_l_paw": {"rotationDeg": 0}}},
            ],
        },
        "right_paw": {
            "fps": 60,
            "loop": False,
            "durationMs": 350,
            "expression": "cheeky",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"spine": {"rotationDeg": -6}, "arm_r_shoulder": {"rotationDeg": -24}}},
                {"t": 0.35, "bones": {"spine": {"x": 8, "rotationDeg": 10, "scaleX": 1.06, "scaleY": 0.95}, "arm_r_shoulder": {"rotationDeg": 82}, "arm_r_paw": {"rotationDeg": 25}, "ear_r_base": {"rotationDeg": 16}}},
                {"t": 1.0, "bones": {"spine": {"x": 0, "rotationDeg": 0, "scaleX": 1.0, "scaleY": 1.0}, "arm_r_shoulder": {"rotationDeg": 0}, "arm_r_paw": {"rotationDeg": 0}}},
            ],
        },
        "both_paws": {
            "fps": 60,
            "loop": False,
            "durationMs": 550,
            "expression": "chaotic_rage",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"pelvis": {"y": 6, "scaleX": 1.08, "scaleY": 0.90}}},
                {"t": 0.35, "bones": {"pelvis": {"y": -14, "scaleX": 0.92, "scaleY": 1.10}, "arm_l_shoulder": {"rotationDeg": -105}, "arm_r_shoulder": {"rotationDeg": 105}}},
                {"t": 0.65, "bones": {"pelvis": {"y": 6, "scaleX": 1.12, "scaleY": 0.88}, "arm_l_shoulder": {"rotationDeg": -40}, "arm_r_shoulder": {"rotationDeg": 40}}},
                {"t": 1.0, "bones": {"pelvis": {"y": 0, "scaleX": 1.0, "scaleY": 1.0}, "arm_l_shoulder": {"rotationDeg": 0}, "arm_r_shoulder": {"rotationDeg": 0}}},
            ],
        },
        "drag_toy": {
            "fps": 60,
            "loop": True,
            "durationMs": 420,
            "expression": "cheeky",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"pelvis": {"y": 3, "scaleX": 1.05, "scaleY": 0.95}, "arm_l_shoulder": {"rotationDeg": -35}, "arm_r_shoulder": {"rotationDeg": 35}}},
                {"t": 0.5, "bones": {"pelvis": {"y": -8, "scaleX": 0.95, "scaleY": 1.06}, "arm_l_shoulder": {"rotationDeg": -45}, "arm_r_shoulder": {"rotationDeg": 45}, "ear_l_base": {"rotationDeg": -16}, "ear_r_base": {"rotationDeg": -14}}},
                {"t": 1.0, "bones": {"pelvis": {"y": 3, "scaleX": 1.05, "scaleY": 0.95}, "arm_l_shoulder": {"rotationDeg": -35}, "arm_r_shoulder": {"rotationDeg": 35}}},
            ],
        },
        "roll": {
            "fps": 60,
            "loop": True,
            "durationMs": 450,
            "expression": "happy_purr",
            "interpolation": "linear",
            "keyframes": [
                {"t": 0.0, "bones": {"pelvis": {"y": 6, "rotationDeg": 0, "scaleX": 1.02, "scaleY": 0.92}}},
                {"t": 0.5, "bones": {"pelvis": {"y": 6, "rotationDeg": 180, "scaleX": 0.96, "scaleY": 0.98}}},
                {"t": 1.0, "bones": {"pelvis": {"y": 6, "rotationDeg": 360, "scaleX": 1.02, "scaleY": 0.92}}},
            ],
        },
        "voice": {
            "fps": 60,
            "loop": False,
            "durationMs": 700,
            "expression": "chaotic_rage",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"spine": {"y": 4, "scaleX": 1.07, "scaleY": 0.92}}},
                {"t": 0.28, "bones": {"spine": {"y": -6, "scaleX": 0.95, "scaleY": 1.08}, "head": {"rotationDeg": -8}, "ear_l_base": {"rotationDeg": -22}, "ear_r_base": {"rotationDeg": 22}}},
                {"t": 0.65, "bones": {"spine": {"y": -3, "scaleX": 1.02, "scaleY": 1.03}, "head": {"rotationDeg": 5}}},
                {"t": 1.0, "bones": {"spine": {"y": 0, "scaleX": 1.0, "scaleY": 1.0}, "head": {"rotationDeg": 0}}},
            ],
        },
        "purr_turn": {
            "fps": 60,
            "loop": False,
            "durationMs": 1100,
            "expression": "happy_purr",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"spine": {"rotationDeg": 0}, "ear_l_base": {"rotationDeg": 0}, "ear_r_base": {"rotationDeg": 0}}},
                {"t": 0.25, "bones": {"spine": {"y": -5, "rotationDeg": -12, "scaleX": 0.96, "scaleY": 1.05}, "ear_l_base": {"rotationDeg": 16}, "ear_r_base": {"rotationDeg": -12}, "tail_base": {"rotationDeg": 24}}},
                {"t": 0.5, "bones": {"spine": {"y": 3, "rotationDeg": 12, "scaleX": 1.05, "scaleY": 0.95}, "ear_l_base": {"rotationDeg": -16}, "ear_r_base": {"rotationDeg": 14}, "tail_base": {"rotationDeg": -24}}},
                {"t": 0.75, "bones": {"spine": {"y": -4, "rotationDeg": -9, "scaleX": 0.97, "scaleY": 1.04}, "ear_l_base": {"rotationDeg": 12}, "ear_r_base": {"rotationDeg": -10}, "tail_base": {"rotationDeg": 18}}},
                {"t": 1.0, "bones": {"spine": {"y": 0, "rotationDeg": 0, "scaleX": 1.0, "scaleY": 1.0}, "ear_l_base": {"rotationDeg": 0}, "ear_r_base": {"rotationDeg": 0}}},
            ],
        },
        "spin_fall": {
            "fps": 60,
            "loop": False,
            "durationMs": 1400,
            "expression": "dizzy",
            "interpolation": "easeInOut",
            "keyframes": [
                {"t": 0.0, "bones": {"pelvis": {"rotationDeg": 0}}},
                {"t": 0.45, "bones": {"pelvis": {"y": -8, "rotationDeg": 360}}},
                {"t": 0.65, "bones": {"pelvis": {"y": 16, "rotationDeg": 450, "scaleX": 1.15, "scaleY": 0.82}}},
                {"t": 1.0, "bones": {"pelvis": {"y": 14, "rotationDeg": 450, "scaleX": 1.08, "scaleY": 0.88}}},
            ],
        },
    }

    return {
        "schemaVersion": "1.0.0",
        "skinId": "snowball",
        "canvasSize": {"width": 256, "height": 256, "baselineY": 224},
        "bones": bones,
        "springs": springs,
        "expressions": expressions,
        "parts": parts,
        "zOrderByView": z_order,
        "animations": animations,
    }


def _build_manifest_json(
    frames_nested: dict[str, dict[str, list[np.ndarray]]],
    manifest_acts: dict[str, Any] | None = None,
) -> dict[str, Any]:
    """Build 100% manifest.schema.json-compliant bilingual VI/EN manifest for Snowball."""
    action_labels = {
        "idle": {"vi": "Đứng thở", "en": "Idle"},
        "walk": {"vi": "Nhảy lò cò", "en": "Bunny hop"},
        "run": {"vi": "Phi nước đại", "en": "Dash"},
        "sit": {"vi": "Ngồi mắt cún", "en": "Sit cute"},
        "loading": {"vi": "Nâng tạ hồng", "en": "Lift dumbbell"},
        "lie_down": {"vi": "Nằm dài", "en": "Sploot"},
        "sleep": {"vi": "Ngủ khò", "en": "Sleep"},
        "wake_up": {"vi": "Giật mình dậy", "en": "Wake up"},
        "stretch": {"vi": "Vươn vai", "en": "Stretch"},
        "left_paw": {"vi": "Đấm trái", "en": "Left karate"},
        "right_paw": {"vi": "Vả phải", "en": "Right slap"},
        "both_paws": {"vi": "Song chưởng", "en": "Boss slam"},
        "drag_toy": {"vi": "Tha cà rốt", "en": "Chase carrot"},
        "roll": {"vi": "Lăn cầu tuyết", "en": "Snowball roll"},
        "voice": {"vi": "Gầm đại ca", "en": "Boss roar"},
        "purr_turn": {"vi": "Xoay nũng nịu", "en": "Happy twirl"},
        "spin_fall": {"vi": "Choáng ngã ngửa", "en": "Dizzy flop"},
    }

    # ALL 17 states use the seamless trimmed 3D sticker atlas ("sheet") for identical movie-accurate
    # fluffy fur + unified 4-background sticker outline across Web, Extension, Windows, and macOS
    # while keeping rig.json + 20 bones + modular parts synced for Show Bones & Mechanism tab.
    sheet_states = set(CANONICAL_STATES)
    directional_states = {"idle", "walk", "run", "drag_toy"}
    loop_states = {"idle", "walk", "run", "sit", "loading", "lie_down", "sleep", "drag_toy", "roll"}

    state_meta = {
        "idle": ("neutral", "none", None, 8),
        "walk": ("neutral", "none", "step", 18),
        "run": ("cheeky", "dust", "step", 24),
        "sit": ("puppy_plead", "none", None, 4),
        "loading": ("chaotic_rage", "sweat", "loading", 9),
        "lie_down": ("sleepy", "none", None, 4),
        "sleep": ("sleepy", "zzz", "sleep", 4),
        "wake_up": ("surprised", "none", "wake_up", 10),
        "stretch": ("happy_purr", "none", None, 7),
        "left_paw": ("cheeky", "impact_left", "left_paw", 28),
        "right_paw": ("cheeky", "impact_right", "right_paw", 28),
        "both_paws": ("chaotic_rage", "impact_both", "both_paws", 24),
        "drag_toy": ("cheeky", "none", "drag_toy", 12),
        "roll": ("happy_purr", "none", "roll", 24),
        "voice": ("chaotic_rage", "speech_bubble", "voice", 9),
        "purr_turn": ("happy_purr", "hearts", "purr_turn", 12),
        "spin_fall": ("dizzy", "stars", "spin_fall", 14),
    }

    animations: dict[str, Any] = {}
    for st in CANONICAL_STATES:
        expr, eff, snd, sheet_fps = state_meta[st]
        is_sheet = st in sheet_states
        is_dir = st in directional_states
        fc = len(frames_nested[st]["S"])
        anim_obj: dict[str, Any] = {
            "mode": "sheet" if is_sheet else "rig",
            "fps": sheet_fps if is_sheet else 60,
            "loop": st in loop_states,
            "frameCount": fc,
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
        "id": "snowball",
        "version": "2.0.0",
        "author": "MyCursorPet",
        "license": "Personal-Use-Only",
        "tags": ["bunny", "snowball", "white", "3d", "sticker"],
        "name": {"vi": "Snowball (Thỏ Đại Ca)", "en": "Snowball"},
        "description": {
            "vi": "Thỏ trắng xù hai mặt: mắt ngây thơ long lanh và cơn điên đại ca nâng tạ hồng!",
            "en": "Fluffy white bunny with innocent sparkling eyes and chaotic boss-bunny karate energy!",
        },
        "accentColorHex": "#F97316",
        "avatar": "preview/avatar.png",
        "defaultMode": "companion",
        "companionOffsetPx": dict(DEFAULT_COMPANION_OFFSET_PX),
        "hotspotAnchor": {"x": 0.5, "y": 0.88},
        "displaySizePx": 64,
        "outlineTheme": {
            "innerHex": INNER_HEX,
            "outerHex": OUTER_HEX,
            "innerWidthPx": INNER_PX,
            "outerWidthPx": OUTER_PX,
            "shadowRgba": "rgba(15, 23, 42, 0.16)",
        },
        "atlasPath": "atlas/atlas.json",
        "rigPath": "rig/rig.json",
        "prop": {
            "id": "carrot",
            "label": {"vi": "Củ cà rốt", "en": "Carrot"},
            "icon": "props/carrot_icon.png",
            "sprite": "props/carrot.png",
            "displaySizePx": 40,
            "anchor": {"x": 0.5, "y": 0.5},
        },
        "actionLabels": action_labels,
        "speechLines": {
            "vi": ["XÙ BÔNG ĐÂY!", "GRRR!", "CÀ RỐT ĐÂU!", "ĐẠI CA THỎ TỚI!"],
            "en": ["FLUFFY!", "GRRR!", "CARROT!", "BOSS BUNNY!"],
        },
        "stateSpeechLines": {
            "voice": {
                "vi": ["XÙ BÔNG ĐÂY!", "GRRR!", "CÀ RỐT ĐÂU!"],
                "en": ["FLUFFY!", "GRRR!", "CARROT!"],
            },
            "both_paws": {
                "vi": ["SONG CHƯỞNG!", "HI-YA!"],
                "en": ["DOUBLE KARATE!", "HI-YA!"],
            },
            "loading": {
                "vi": ["TẬP TẠ NÀO!", "1... 2... 3!"],
                "en": ["PUMPING IRON!", "LIGHT WEIGHT!"],
            },
            "spin_fall": {
                "vi": ["XOAY QUÁ TRỜI...", "CHÓNG MẶT QUÁ!"],
                "en": ["SO DIZZY...", "WHOA!"],
            },
        },
        "soundSynthPreset": "bunny",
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


def build_snowball() -> dict[str, Any]:
    parts, heroes = _extract_all_raw_assets()
    generate_skin_sounds("snowball", SOUNDS_DIR)
    frames_nested, airborne_keys = _bake_all_17_animations(parts, heroes)
    acts_frames = _bake_snowball_acts(heroes)

    # Tightly trimmed atlas (4px pad) cuts empty transparent area >50% so Windows keeps full native
    # 256px resolution at 96px/128px under the 40 MB RAM budget & zero bicubic bleed across frames!
    atlas_meta = pack_core_spec_atlas("snowball", frames_nested, ATLAS_DIR, trim_pad=4)
    acts_atlas_meta, manifest_acts = pack_acts_for_skin("snowball", acts_frames, ATLAS_DIR, pad=4)

    rig_doc = _build_rig_json()
    (RIG_DIR / "rig.json").write_text(json.dumps(rig_doc, indent=2, ensure_ascii=False), encoding="utf-8")

    manifest_doc = _build_manifest_json(frames_nested, manifest_acts=manifest_acts)
    (SKIN_DIR / "manifest.json").write_text(json.dumps(manifest_doc, indent=2, ensure_ascii=False), encoding="utf-8")

    # Contact sheet of ALL 17 states + 8-direction turnaround
    contact_path = render_all17_contact_sheet(
        "Snowball (V5 Illumination 3D)",
        frames_nested,
        PREVIEW_DIR / "all17_contact_sheet.png",
        inner_hex=INNER_HEX,
    )

    # Refresh rig_assembled.png & rig_bones.png previews with V5 parts
    rig_img = _render_view_pose(parts, "S", expr_key="expr_neutral")
    save_rgba(rig_img, PREVIEW_DIR / "rig_assembled.png")
    pil_b = Image.fromarray(rig_img, mode="RGBA")
    draw_b = ImageDraw.Draw(pil_b, "RGBA")
    jts = {
        "pelvis": (128, 198),
        "spine": (128, 178),
        "head": (128, 130),
        "ear_l_base": (112, 98),
        "ear_l_tip": (84, 34),
        "ear_r_base": (144, 98),
        "ear_r_tip": (172, 34),
        "arm_l": (106, 164),
        "arm_r": (150, 164),
        "tail": (92, 198),
    }
    for a, b, col in [
        ("pelvis", "spine", (245, 183, 49, 240)),
        ("spine", "head", (245, 183, 49, 240)),
        ("head", "ear_l_base", (56, 189, 248, 240)),
        ("ear_l_base", "ear_l_tip", (56, 189, 248, 240)),
        ("head", "ear_r_base", (244, 114, 182, 240)),
        ("ear_r_base", "ear_r_tip", (244, 114, 182, 240)),
        ("spine", "arm_l", (74, 222, 128, 240)),
        ("spine", "arm_r", (74, 222, 128, 240)),
        ("pelvis", "tail", (167, 139, 250, 240)),
    ]:
        draw_b.line([jts[a], jts[b]], fill=col, width=3)
    for x, y in jts.values():
        draw_b.ellipse([x - 4, y - 4, x + 4, y + 4], fill=(255, 255, 255, 255), outline=(42, 48, 60, 255), width=2)
    pil_b.save(PREVIEW_DIR / "rig_bones.png", format="PNG")

    # Save key representative poses for 4-background QC proof
    qc_samples_dir = PREVIEW_DIR / "qc_samples"
    qc_samples_dir.mkdir(parents=True, exist_ok=True)
    rep_items = [
        ("idle_S", frames_nested["idle"]["S"][0], True),
        ("walk_W", frames_nested["walk"]["W"][0], True),
        ("walk_N", frames_nested["walk"]["N"][0], True),
        ("loading", frames_nested["loading"]["S"][3], True),
        ("both_paws", frames_nested["both_paws"]["S"][6], True),
        ("sleep", frames_nested["sleep"]["S"][0], True),
        ("roll", frames_nested["roll"]["S"][4], False),
        ("spin_fall", frames_nested["spin_fall"]["S"][9], True),
    ]
    qc_results = []
    proof_inputs: list[tuple[str, str | Path, bool]] = []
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
        proof_inputs.append((lbl, p, grounded))

    r_prop = inspect_sprite(PROPS_DIR / "carrot.png", grounded=False, target_baseline_y=None)
    qc_results.append(
        {"label": "carrot_prop", "passed": r_prop.passed, "noise_lt_16": r_prop.noise_pixels_lt_16, "failures": r_prop.failures}
    )

    # Verify ALL baked frames across BOTH main atlas and acts atlas have 0 alpha<16 noise,
    # 0 edge clipping, and <=2px baseline drift on all grounded frames.
    total_checked = 0
    total_noise = 0
    max_drift = 0
    clipped_count = 0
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

    acts_checked = 0
    acts_noise = 0
    acts_clipped = 0
    acts_grounded_max_drift = 0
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

    proof_path = render_four_bg_proof(
        proof_inputs[:5],
        PREVIEW_DIR / "qc_4bg.png",
        title="Snowball V5 (Illumination 3D) — 4-Background Proof (Idle · Walk W · Walk N · Loading · Boss Slam)",
        inner_hex=INNER_HEX,
        parts_strip=[
            ("neutral", PARTS_DIR / "expr_neutral.png"),
            ("happy_purr", PARTS_DIR / "expr_happy_purr.png"),
            ("puppy_plead", PARTS_DIR / "expr_puppy_plead.png"),
            ("cheeky", PARTS_DIR / "expr_cheeky.png"),
            ("rage", PARTS_DIR / "expr_chaotic_rage.png"),
            ("sleepy", PARTS_DIR / "expr_sleepy.png"),
            ("surprised", PARTS_DIR / "expr_surprised.png"),
            ("dizzy", PARTS_DIR / "expr_dizzy.png"),
        ],
        parts_strip_title="8 Pixel-Locked V5 Snowball 3D Expressions (neutral · happy_purr · puppy_plead · cheeky · rage · sleepy · surprised · dizzy)",
    )

    for stale in (
        ATLAS_DIR / "phase0_atlas.json",
        ATLAS_DIR / "phase0_atlas.png",
        ATLAS_DIR / "phase0_atlas.webp",
        PREVIEW_DIR / "phase0_parts_qc.json",
        PREVIEW_DIR / "phase0_proof.png",
        PREVIEW_DIR / "phase0_qc_report.json",
    ):
        if stale.exists():
            stale.unlink()

    asset_audit = audit_skin_assets(SKIN_DIR)
    paw_baseline_qc = inspect_paw_and_baseline(SKIN_DIR)

    petpack_path = create_petpack_zip(SKIN_DIR, PREVIEW_DIR / "snowball.petpack", web_only=False)
    petpack_web_path = create_petpack_zip(SKIN_DIR, PREVIEW_DIR / "snowball-web.petpack", web_only=True)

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
        and acts_noise == 0
        and acts_clipped == 0
        and acts_grounded_max_drift <= 2
    )
    sample_qc_passed = all(bool(item["passed"]) for item in qc_results)

    summary = {
        "skin": "snowball",
        "version": "2.0.0",
        "atlas": atlas_meta_portable,
        "acts_atlas": acts_meta_portable,
        "all_frames_qc": {
            "passed": all_frames_passed,
            "total_frames_verified": total_checked,
            "total_alpha_noise_lt_16": total_noise,
            "clipped_frames": clipped_count,
            "max_baseline_drift_px": max_drift,
            "acts_frames_verified": acts_checked,
            "acts_alpha_noise_lt_16": acts_noise,
            "acts_clipped_frames": acts_clipped,
            "acts_grounded_max_baseline_drift_px": acts_grounded_max_drift,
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
        "core_spec_validator_out": "PASS skin validation: skins/snowball"
        if val_proc.returncode == 0
        else (val_proc.stdout + val_proc.stderr).strip(),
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
        raise RuntimeError("Snowball QC enforcement failed:\n- " + "\n- ".join(qc_failures))
    return summary


if __name__ == "__main__":
    build_snowball()
