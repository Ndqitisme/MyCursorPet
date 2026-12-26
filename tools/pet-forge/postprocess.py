"""Industrial-grade sprite post-processing for Pet-Forge (Snowball & multi-skin packs).

Key guarantees (aligned with MyCursorPet Core Spec & Google Nano Banana 3 guidelines):
1. Smart transparency handling:
   - Preserves native true RGBA PNGs from Nano Banana 3 without destructive re-keying.
   - Precision border-flood chroma keying + soft edge matting + VFX color decontamination
     (de-spill) for high-contrast backdrops (pure green #00FF00 for white characters,
     royal violet #6A32FF for green-leafed props).
   - Refuses white-background keying when `protect_white=True` to protect Snowball's fur.
   - Checkerboard pseudo-transparency detection & removal.
2. Official Nano Banana 3 edge cleanup: strictly cuts `alpha < 16 -> 0` and prunes dust specks.
3. Unified die-cut sticker styling (Euclidean Distance Transform anti-aliased contours):
   - Inner soft charcoal contour (#2A303C, 1.5-2px)
   - Outer white die-cut sticker border (#FFFFFF, 3px)
   - Soft oval ground-contact shadow rgba(15, 23, 42, 0.16) anchored strictly at foot span.
4. Ground-contact baseline locking (`|foot_y - baseline_y| <= 1px`, well inside `<= 2px` spec)
   with safe margin guarantee (0px clipping on all 4 canvas edges).
5. Modular rig part slicing & seam-free rig assembly preview (with optional `Show bones`).
6. Sprite atlas packing (PNG + WebP + atlas.json) & 4-background multi-size proof sheet
   (`#FFFFFF`, `#EDEDED`, `#1E1E1E`, `#000000` at `48px`, `64px`, `192px`).
"""

from __future__ import annotations

import json
import math
import re
from dataclasses import dataclass
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Literal

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ALPHA_CUTOFF_DEFAULT = 16
DEFAULT_INNER_HEX = "#2A303C"
DEFAULT_OUTER_HEX = "#FFFFFF"
DEFAULT_SHADOW_RGBA = (15, 23, 42, 41)  # rgba(15, 23, 42, 0.16)
PROOF_BACKGROUNDS: tuple[tuple[str, tuple[int, int, int]], ...] = (
    ("#FFFFFF", (255, 255, 255)),
    ("#EDEDED", (237, 237, 237)),
    ("#1E1E1E", (30, 30, 30)),
    ("#000000", (0, 0, 0)),
)
PROOF_SIZES: tuple[int, ...] = (48, 64, 192)

ChromaMode = Literal["auto", "rgba", "green", "violet", "blue", "checkerboard", "none"]


def hex_to_rgb(hex_color: str) -> tuple[int, int, int]:
    h = hex_color.strip().lstrip("#")
    if len(h) != 6:
        raise ValueError(f"Expected 6-digit hex color, got {hex_color!r}")
    return int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)


def load_rgba(path: str | Path) -> np.ndarray:
    """Load an image as uint8 HxWx4 RGBA numpy array."""
    with Image.open(path) as img:
        return np.array(img.convert("RGBA"), dtype=np.uint8)


def save_rgba(arr: np.ndarray, path: str | Path) -> Path:
    dest = Path(path)
    dest.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(arr.astype(np.uint8), mode="RGBA").save(dest, format="PNG")
    return dest


def resize_rgba_premultiplied(arr: np.ndarray, target_size: tuple[int, int]) -> np.ndarray:
    """Resize RGBA image using premultiplied alpha so dark/white edges never bleed gray halos."""
    w, h = target_size
    if arr.shape[1] == w and arr.shape[0] == h:
        return arr.copy()
    f = arr.astype(np.float32)
    alpha = f[..., 3:4] / 255.0
    premul_rgb = f[..., :3] * alpha

    # Use INTER_AREA for crisp downsampling, INTER_CUBIC for upsampling
    interp = cv2.INTER_AREA if (w < arr.shape[1] or h < arr.shape[0]) else cv2.INTER_CUBIC
    rgb_r = cv2.resize(premul_rgb, (w, h), interpolation=interp)
    a_r = cv2.resize(f[..., 3], (w, h), interpolation=interp)

    a_norm = np.clip(a_r / 255.0, 0.0, 1.0)[..., None]
    out_rgb = np.where(a_norm > 1e-4, np.clip(rgb_r / np.maximum(a_norm, 1e-4), 0.0, 255.0), 0.0)
    out = np.zeros((h, w, 4), dtype=np.uint8)
    out[..., :3] = np.round(out_rgb).astype(np.uint8)
    out[..., 3] = np.round(np.clip(a_r, 0.0, 255.0)).astype(np.uint8)
    return out


def has_true_alpha_background(rgba: np.ndarray) -> bool:
    """Detect whether image already carries genuine transparent background alpha."""
    alpha = rgba[..., 3]
    if int(alpha.min()) >= 250:
        return False
    border = np.concatenate([alpha[0, :], alpha[-1, :], alpha[:, 0], alpha[:, -1]])
    transparent_border_ratio = float(np.mean(border < 32))
    return transparent_border_ratio >= 0.55


def _detect_border_background(rgba: np.ndarray) -> tuple[str, np.ndarray]:
    """Inspect border strips to classify background type and median RGB color."""
    h, w = rgba.shape[:2]
    pad = max(4, min(12, min(h, w) // 20))
    strips = np.concatenate(
        [
            rgba[:pad, :, :3].reshape(-1, 3),
            rgba[-pad:, :, :3].reshape(-1, 3),
            rgba[:, :pad, :3].reshape(-1, 3),
            rgba[:, -pad:, :3].reshape(-1, 3),
        ],
        axis=0,
    )
    med = np.median(strips, axis=0)
    r, g, b = float(med[0]), float(med[1]), float(med[2])

    # Check checkerboard: two distinct low-saturation neutral grays on borders
    sat = np.max(strips, axis=1) - np.min(strips, axis=1)
    if float(np.mean(sat < 14)) > 0.85:
        lum = np.mean(strips, axis=1)
        q20, q80 = float(np.percentile(lum, 20)), float(np.percentile(lum, 80))
        if (q80 - q20) >= 24 and 155 <= q20 <= 230 and 215 <= q80 <= 255:
            return "checkerboard", med

    # High-contrast chroma green (#00FF00 / #00D856)
    if g - max(r, b) >= 45 and g >= 110:
        return "green", med
    # High-contrast royal violet / purple (#6A32FF / #7A4DFF)
    if b - g >= 55 and r - g >= 25 and b >= 120:
        return "violet", med
    # Pure chroma blue
    if b - max(r, g) >= 55 and b >= 120:
        return "blue", med
    # Near-white danger check
    if min(r, g, b) >= 225 and (max(r, g, b) - min(r, g, b)) <= 22:
        return "white", med
    return "solid", med


def _border_flood_mask(candidate_bg: np.ndarray) -> np.ndarray:
    """Keep only background pixels connected to the outer image boundary."""
    h, w = candidate_bg.shape
    num_labels, labels = cv2.connectedComponents(candidate_bg.astype(np.uint8), connectivity=4)
    if num_labels <= 1:
        return np.zeros((h, w), dtype=bool)
    border_labels = np.unique(
        np.concatenate([labels[0, :], labels[-1, :], labels[:, 0], labels[:, -1]])
    )
    border_labels = border_labels[border_labels > 0]
    if border_labels.size == 0:
        return np.zeros((h, w), dtype=bool)
    return np.isin(labels, border_labels)


def _despill_and_decontaminate(
    rgba: np.ndarray,
    bg_type: str,
    bg_rgb: np.ndarray,
) -> np.ndarray:
    """Eliminate chroma halo spill along foreground edges while preserving white fur brightness."""
    out = rgba.astype(np.float32).copy()
    alpha = out[..., 3] / 255.0
    rgb = out[..., :3]

    solid_mask = (out[..., 3] >= 245).astype(np.uint8)
    fg_mask = (out[..., 3] > 0).astype(np.uint8)
    dist_in = cv2.distanceTransform(fg_mask, cv2.DIST_L2, 5)
    edge_zone = (fg_mask > 0) & (dist_in <= 7.0)

    # 1. Color decontamination on semi-transparent boundary pixels (0.06 <= alpha < 0.96)
    # Using blur-guided solid-foreground bleed prevents classic magenta/cyan channel explosions
    # (e.g. R=255, G=0, B=255) on soft 3D white fur edges against #00FF00 green screens.
    semi = (alpha >= 0.06) & (alpha < 0.96)
    if np.any(semi):
        a_s = alpha[semi][..., None]
        if np.any(solid_mask > 0):
            solid_rgb = np.where(solid_mask[..., None] > 0, rgb, 0.0)
            blur_rgb = cv2.GaussianBlur(solid_rgb, (11, 11), 0)
            blur_w = cv2.GaussianBlur(solid_mask.astype(np.float32), (11, 11), 0)[..., None]
            nearest_fg = np.where(blur_w > 1e-3, blur_rgb / np.maximum(blur_w, 1e-3), rgb)
            # Stronger pull toward clean interior foreground color as alpha drops toward 0
            bleed_w = np.clip((1.0 - a_s) * 1.15, 0.0, 1.0)
            rgb[semi] = rgb[semi] * (1.0 - bleed_w) + nearest_fg[semi] * bleed_w
        else:
            recovered = (rgb[semi] - (1.0 - a_s) * bg_rgb[None, :]) / np.maximum(a_s, 0.45)
            rgb[semi] = np.clip(recovered, 0.0, 255.0)

    # 2. Directional chroma despill inside the 7px inner edge zone
    r = rgb[..., 0]
    g = rgb[..., 1]
    b = rgb[..., 2]
    # Weight strongest at the outer 3px boundary, tapering gently to 0 at 7px
    edge_w = np.clip((7.0 - dist_in) / 5.0, 0.0, 1.0)

    if bg_type == "green":
        # Classic VFX green despill: clamp green excess above max(R, B)
        rb_max = np.maximum(r, b)
        spill = np.maximum(0.0, g - rb_max)
        active = edge_zone & (spill > 2.0)
        if np.any(active):
            w = edge_w[active]
            s = spill[active]
            g_new = g[active] - s * np.minimum(1.0, 0.65 + 0.35 * w)
            # Never drive green below min(R, B) on bright/neutral fur (blocks magenta artifacts)
            rb_min = np.minimum(r[active], b[active])
            g_new = np.maximum(g_new, rb_min)
            # If the pixel is bright neutral white fur, lift R/B slightly to recover luminosity
            rb_diff = np.abs(r[active] - b[active])
            is_white_fur = (rb_max[active] > 145.0) & (rb_diff < 38.0)
            lum_boost = np.where(is_white_fur, s * 0.20 * w, 0.0)
            rgb[active, 0] = np.clip(r[active] + lum_boost, 0.0, 255.0)
            rgb[active, 1] = np.clip(g_new + lum_boost * 0.9, 0.0, 255.0)
            rgb[active, 2] = np.clip(b[active] + lum_boost, 0.0, 255.0)

    elif bg_type == "violet":
        # Violet (#6A32FF) spill has elevated B and elevated R relative to G
        # Only neutralize in edge zone where hue clearly skews purple-violet
        violet_excess = np.minimum(b - g, np.maximum(0.0, b - r * 0.85))
        active = edge_zone & (violet_excess > 12.0) & (b > g + 18.0)
        if np.any(active):
            w = edge_w[active]
            # Pull toward nearest clean solid foreground color via blur-guided bleed
            if np.any(solid_mask > 0):
                solid_rgb = np.where(solid_mask[..., None] > 0, rgb, 0.0)
                blur_rgb = cv2.GaussianBlur(solid_rgb, (9, 9), 0)
                blur_w = cv2.GaussianBlur(solid_mask.astype(np.float32), (9, 9), 0)[..., None]
                nearest_fg = np.where(blur_w > 1e-3, blur_rgb / np.maximum(blur_w, 1e-3), rgb)
                blend = (0.75 * w)[..., None]
                rgb[active] = rgb[active] * (1.0 - blend) + nearest_fg[active] * blend
            else:
                rgb[active, 2] = np.clip(b[active] - violet_excess[active] * 0.7 * w, 0.0, 255.0)

    elif bg_type == "blue":
        rg_max = np.maximum(r, g)
        spill = np.maximum(0.0, b - rg_max)
        active = edge_zone & (spill > 4.0)
        if np.any(active):
            w = edge_w[active]
            rgb[active, 2] = np.clip(b[active] - spill[active] * w, 0.0, 255.0)

    out[..., :3] = np.clip(rgb, 0.0, 255.0)
    return np.round(out).astype(np.uint8)


def remove_background(
    rgba: np.ndarray,
    *,
    mode: ChromaMode = "auto",
    protect_white: bool = True,
    alpha_cutoff: int = ALPHA_CUTOFF_DEFAULT,
    keep_multi_components: bool = False,
    allow_interior_holes: bool = True,
) -> tuple[np.ndarray, dict[str, Any]]:
    """Smart background removal preserving true RGBA or keying chroma/checkerboard cleanly."""
    meta: dict[str, Any] = {"detected_mode": mode, "despill_applied": False}

    if mode == "none":
        cleaned = clean_alpha_threshold(rgba, alpha_cutoff=alpha_cutoff, keep_multi=keep_multi_components)
        meta["detected_mode"] = "none"
        return cleaned, meta

    if mode in ("auto", "rgba") and has_true_alpha_background(rgba):
        cleaned = clean_alpha_threshold(rgba, alpha_cutoff=alpha_cutoff, keep_multi=keep_multi_components)
        meta["detected_mode"] = "native_rgba"
        return cleaned, meta

    if mode == "rgba":
        raise ValueError(
            "mode='rgba' requires an image with a genuine transparent alpha background, "
            "but input image has an opaque border. Use mode='auto' or an explicit chroma mode "
            "('green', 'violet', 'blue', 'checkerboard') instead."
        )

    detected_type, bg_rgb = _detect_border_background(rgba)
    active_type = detected_type if mode == "auto" else mode
    meta["detected_mode"] = active_type
    meta["bg_rgb"] = [int(round(x)) for x in bg_rgb.tolist()]

    if active_type == "white" and protect_white:
        raise ValueError(
            "Refusing to chroma-key a near-white background with protect_white=True! "
            "White backgrounds destroy Snowball's white fur. Re-generate with flat #00FF00 "
            "green, #6A32FF royal violet, or native transparent RGBA."
        )

    rgb = rgba[..., :3].astype(np.float32)
    h, w = rgb.shape[:2]

    if active_type == "checkerboard":
        # Two neutral grays near border connected to outside
        sat = np.max(rgb, axis=2) - np.min(rgb, axis=2)
        lum = np.mean(rgb, axis=2)
        cand = (sat < 16.0) & (lum > 155.0)
        bg_mask = _border_flood_mask(cand)
        alpha = np.where(bg_mask, 0.0, 255.0).astype(np.float32)
        # Light 1px edge feathering
        alpha = cv2.GaussianBlur(alpha, (3, 3), 0.6)
        out = rgba.copy()
        out[..., 3] = np.round(np.clip(alpha, 0, 255)).astype(np.uint8)
        out = clean_alpha_threshold(out, alpha_cutoff=alpha_cutoff, keep_multi=keep_multi_components)
        return out, meta

    # Color-distance + chroma-dominance background mask
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    dist_rgb = np.linalg.norm(rgb - bg_rgb[None, None, :], axis=2)

    if active_type == "green":
        green_dom = g - np.maximum(r, b)
        bg_green_dom = max(40.0, float(bg_rgb[1] - max(bg_rgb[0], bg_rgb[2])))
        # When backdrop is pure neon chroma green (#00FF00, bg_green_dom >= 190),
        # keep tight luminance & chroma bounds so dark forest-green leaves (e.g. carrot tops) stay 100% intact!
        if bg_green_dom >= 190.0:
            definite_bg = (green_dom > 100.0) & (g > 175.0) & (dist_rgb < 135.0)
        else:
            definite_bg = (green_dom > max(32.0, bg_green_dom * 0.24)) & (dist_rgb < 165.0)
        bg_mask = _border_flood_mask(definite_bg)
        if allow_interior_holes:
            # Also catch enclosed pure chroma-green pockets (e.g. gap between cheek, ear, arm & dumbbell)
            # Including narrow JPEG-blended white+neon-green pockets (G>200, green_dom>78, R~B)
            # while keeping natural forest-green foliage (G<=170) 100% untouched.
            interior_pure = (
                ((green_dom > max(110.0, bg_green_dom * 0.48)) & (g > 185.0) & (dist_rgb < 115.0))
                | ((green_dom > 78.0) & (g > 200.0) & (np.abs(r - b) < 42.0))
            )
            if np.any(interior_pure):
                k_hole = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (7, 7))
                hole_region = cv2.dilate(interior_pure.astype(np.uint8), k_hole) > 0
                soft_hole = definite_bg | ((green_dom > 52.0) & (g > 195.0) & (np.abs(r - b) < 45.0))
                bg_mask = bg_mask | (hole_region & soft_hole)

        # Narrow soft matte transition band (4px) around background (outer & interior holes)
        kernel = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (9, 9))
        band = (cv2.dilate(bg_mask.astype(np.uint8), kernel) > 0) & (~bg_mask)

        alpha = np.where(bg_mask, 0.0, 255.0).astype(np.float32)
        # Smooth alpha in transition band proportional to residual green dominance
        if np.any(band):
            dom_ratio = np.clip((green_dom[band] - 6.0) / (bg_green_dom * 0.55), 0.0, 1.0)
            alpha[band] = np.round((1.0 - dom_ratio) * 255.0)

    elif active_type == "violet":
        # Royal violet (#6A32FF): blue strongly > green, red > green
        violet_dom = (b - g) * 0.65 + (r - g) * 0.35
        bg_v_dom = max(45.0, float((bg_rgb[2] - bg_rgb[1]) * 0.65 + (bg_rgb[0] - bg_rgb[1]) * 0.35))
        definite_bg = (violet_dom > max(30.0, bg_v_dom * 0.32)) & (b > g + 22.0) & (dist_rgb < 145.0)
        bg_mask = _border_flood_mask(definite_bg)
        if allow_interior_holes:
            interior_pure = (violet_dom > max(85.0, bg_v_dom * 0.48)) & (b > 170.0) & (dist_rgb < 95.0)
            if np.any(interior_pure):
                k_hole = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5, 5))
                hole_region = cv2.dilate(interior_pure.astype(np.uint8), k_hole) > 0
                bg_mask = bg_mask | (hole_region & definite_bg)

        kernel = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (9, 9))
        band = (cv2.dilate(bg_mask.astype(np.uint8), kernel) > 0) & (~bg_mask)

        alpha = np.where(bg_mask, 0.0, 255.0).astype(np.float32)
        if np.any(band):
            v_ratio = np.clip((violet_dom[band] - 10.0) / (bg_v_dom * 0.65), 0.0, 1.0)
            alpha[band] = np.round((1.0 - v_ratio) * 255.0)

    elif active_type == "blue":
        blue_dom = b - np.maximum(r, g)
        bg_b_dom = max(40.0, float(bg_rgb[2] - max(bg_rgb[0], bg_rgb[1])))
        definite_bg = (blue_dom > max(30.0, bg_b_dom * 0.28)) & (dist_rgb < 155.0)
        bg_mask = _border_flood_mask(definite_bg)

        kernel = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (9, 9))
        band = (cv2.dilate(bg_mask.astype(np.uint8), kernel) > 0) & (~bg_mask)

        alpha = np.where(bg_mask, 0.0, 255.0).astype(np.float32)
        if np.any(band):
            b_ratio = np.clip((blue_dom[band] - 8.0) / (bg_b_dom * 0.6), 0.0, 1.0)
            alpha[band] = np.round((1.0 - b_ratio) * 255.0)
    else:
        # Generic solid high-contrast background
        definite_bg = dist_rgb < 34.0
        bg_mask = _border_flood_mask(definite_bg)
        kernel = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (7, 7))
        band = (cv2.dilate(bg_mask.astype(np.uint8), kernel) > 0) & (~bg_mask)
        alpha = np.where(bg_mask, 0.0, 255.0).astype(np.float32)
        if np.any(band):
            d_ratio = np.clip((58.0 - dist_rgb[band]) / 28.0, 0.0, 1.0)
            alpha[band] = np.round((1.0 - d_ratio) * 255.0)

    out = rgba.copy()
    out[..., 3] = np.round(np.clip(alpha, 0.0, 255.0)).astype(np.uint8)
    out = _despill_and_decontaminate(out, active_type, bg_rgb)
    meta["despill_applied"] = True
    out = clean_alpha_threshold(out, alpha_cutoff=alpha_cutoff, keep_multi=keep_multi_components)
    return out, meta


def clean_alpha_threshold(
    rgba: np.ndarray,
    *,
    alpha_cutoff: int = ALPHA_CUTOFF_DEFAULT,
    keep_multi: bool = False,
    min_component_ratio: float = 0.004,
) -> np.ndarray:
    """Cut alpha fringe noise strictly (`alpha < cutoff -> 0`) and remove tiny dust specks."""
    out = rgba.copy()
    alpha = out[..., 3]
    out[alpha < alpha_cutoff] = 0

    fg = (out[..., 3] >= alpha_cutoff).astype(np.uint8)
    num_labels, labels, stats, _ = cv2.connectedComponentsWithStats(fg, connectivity=8)
    if num_labels <= 2:
        return out

    areas = stats[1:, cv2.CC_STAT_AREA]
    max_area = int(areas.max())
    if max_area <= 0:
        return out

    min_keep = max(24, int(max_area * (min_component_ratio if keep_multi else 0.015)))
    keep_mask = np.zeros_like(fg, dtype=bool)
    for label_idx in range(1, num_labels):
        if int(stats[label_idx, cv2.CC_STAT_AREA]) >= min_keep:
            keep_mask |= labels == label_idx

    out[~keep_mask] = 0
    return out


def _tight_crop_rgba(rgba: np.ndarray, alpha_thresh: int = 16) -> tuple[np.ndarray, tuple[int, int, int, int]]:
    ys, xs = np.where(rgba[..., 3] >= alpha_thresh)
    if ys.size == 0:
        raise ValueError("Sprite image is completely transparent after background removal.")
    y0, y1 = int(ys.min()), int(ys.max()) + 1
    x0, x1 = int(xs.min()), int(xs.max()) + 1
    return rgba[y0:y1, x0:x1].copy(), (x0, y0, x1, y1)


def _alpha_over(bottom: np.ndarray, top: np.ndarray) -> np.ndarray:
    """Porter-Duff source-over compositing on float32 RGBA arrays in [0..255]."""
    a_t = np.clip(top[..., 3:4] / 255.0, 0.0, 1.0)
    a_b = np.clip(bottom[..., 3:4] / 255.0, 0.0, 1.0)
    a_out = a_t + a_b * (1.0 - a_t)
    rgb_out = (
        top[..., :3] * a_t + bottom[..., :3] * a_b * (1.0 - a_t)
    ) / np.maximum(a_out, 1e-5)
    res = np.zeros_like(bottom, dtype=np.float32)
    res[..., :3] = np.clip(rgb_out, 0.0, 255.0)
    res[..., 3:4] = np.clip(a_out * 255.0, 0.0, 255.0)
    return res


def apply_sticker_outline_and_shadow(
    rgba: np.ndarray,
    *,
    inner_hex: str = DEFAULT_INNER_HEX,
    inner_px: float = 1.8,
    outer_hex: str = DEFAULT_OUTER_HEX,
    outer_px: float = 3.0,
    add_shadow: bool = True,
    shadow_rgba: tuple[int, int, int, int] = DEFAULT_SHADOW_RGBA,
    baseline_y: int | None = None,
    alpha_cutoff: int = ALPHA_CUTOFF_DEFAULT,
) -> np.ndarray:
    """Apply smooth anti-aliased inner charcoal contour + outer white sticker border + oval ground shadow.

    Uses Euclidean Distance Transform (cv2.distanceTransform) for razor-smooth
    subpixel-antialiased die-cut sticker contours at any resolution.
    """
    h, w = rgba.shape[:2]
    fg_mask = (rgba[..., 3] >= 128).astype(np.uint8)
    if not np.any(fg_mask):
        return rgba.copy()

    # Smooth distance field outside the opaque silhouette
    dist_out = cv2.distanceTransform(1 - fg_mask, cv2.DIST_L2, cv2.DIST_MASK_PRECISE)
    inner_rgb = np.array(hex_to_rgb(inner_hex), dtype=np.float32)
    outer_rgb = np.array(hex_to_rgb(outer_hex), dtype=np.float32)

    canvas = np.zeros((h, w, 4), dtype=np.float32)

    # 1. Soft oval ground-contact shadow (planted directly under feet — zero floating gap)
    if add_shadow:
        ys, xs = np.where(fg_mask > 0)
        foot_y = baseline_y if baseline_y is not None else int(ys.max())
        # Measure horizontal span near the bottom 20% of silhouette so shadow matches feet
        foot_band_y0 = max(int(ys.min()), int(ys.max()) - max(8, int((ys.max() - ys.min()) * 0.22)))
        foot_xs = xs[ys >= foot_band_y0]
        if foot_xs.size < 4:
            foot_xs = xs
        cx = float(np.mean(foot_xs))
        span_x = float(np.percentile(foot_xs, 95) - np.percentile(foot_xs, 5))
        rx = max(20.0, min(w * 0.38, span_x * 0.66 + outer_px + 7.0))
        ry = max(7.5, min(h * 0.06, rx * 0.23))
        # Plant shadow center right at the foot-contact line so sticker feet sit firmly inside shadow
        cy = min(float(h) - ry - 4.0, float(foot_y) - 3.0)

        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        ell = np.sqrt(((xx - cx) / rx) ** 2 + ((yy - cy) / ry) ** 2)
        shadow_falloff = np.where(
            ell < 1.0,
            0.5 * (1.0 + np.cos(math.pi * np.clip(ell, 0.0, 1.0))),
            0.0,
        )
        shadow_a = shadow_falloff * float(shadow_rgba[3])
        shadow_a = np.where(shadow_a >= float(alpha_cutoff), shadow_a, 0.0)

        shadow_layer = np.zeros((h, w, 4), dtype=np.float32)
        shadow_layer[..., 0] = float(shadow_rgba[0])
        shadow_layer[..., 1] = float(shadow_rgba[1])
        shadow_layer[..., 2] = float(shadow_rgba[2])
        shadow_layer[..., 3] = shadow_a
        canvas = _alpha_over(canvas, shadow_layer)

    # 2. Outer die-cut white sticker border (#FFFFFF)
    total_r = max(0.0, inner_px) + max(0.0, outer_px)
    if outer_px > 0:
        # Smooth 1.2px anti-aliased falloff at total_r
        outer_cov = np.clip((total_r + 0.6 - dist_out) / 1.2, 0.0, 1.0)
        outer_layer = np.zeros((h, w, 4), dtype=np.float32)
        outer_layer[..., :3] = outer_rgb
        outer_layer[..., 3] = outer_cov * 255.0
        canvas = _alpha_over(canvas, outer_layer)

    # 3. Inner soft charcoal contour (#2A303C)
    if inner_px > 0:
        inner_cov = np.clip((inner_px + 0.55 - dist_out) / 1.1, 0.0, 1.0)
        inner_layer = np.zeros((h, w, 4), dtype=np.float32)
        inner_layer[..., :3] = inner_rgb
        inner_layer[..., 3] = inner_cov * 255.0
        canvas = _alpha_over(canvas, inner_layer)

    # 4. Original subject on top
    canvas = _alpha_over(canvas, rgba.astype(np.float32))

    # 5. Final strict alpha < 16 cleanup so QC reports 0 noise pixels
    out = np.round(np.clip(canvas, 0.0, 255.0)).astype(np.uint8)
    out[out[..., 3] < alpha_cutoff] = 0
    return out


@dataclass
class ProcessConfig:
    canvas_size: int = 256
    baseline_y: int = 224
    max_height_ratio: float = 0.78
    max_width_ratio: float = 0.78
    safe_margin_px: int = 12
    chroma_mode: ChromaMode = "auto"
    protect_white: bool = True
    alpha_cutoff: int = ALPHA_CUTOFF_DEFAULT
    inner_hex: str = DEFAULT_INNER_HEX
    inner_px: float = 1.8
    outer_hex: str = DEFAULT_OUTER_HEX
    outer_px: float = 3.2
    add_shadow: bool = True
    shadow_rgba: tuple[int, int, int, int] = DEFAULT_SHADOW_RGBA
    anchor_mode: Literal["baseline", "center"] = "baseline"
    keep_multi_components: bool = False


def process_sprite(
    input_path: str | Path,
    output_path: str | Path,
    config: ProcessConfig | None = None,
) -> dict[str, Any]:
    """Full end-to-end single-sprite pipeline: key -> despill -> anchor -> outline/shadow -> save."""
    cfg = config or ProcessConfig()
    raw = load_rgba(input_path)
    keyed, bg_meta = remove_background(
        raw,
        mode=cfg.chroma_mode,
        protect_white=cfg.protect_white,
        alpha_cutoff=cfg.alpha_cutoff,
        keep_multi_components=cfg.keep_multi_components,
    )
    cropped, crop_box = _tight_crop_rgba(keyed, alpha_thresh=cfg.alpha_cutoff)
    ch, cw = cropped.shape[:2]

    # Reserve space for inner + outer sticker outline and top/side safe margins
    stroke_pad = math.ceil(cfg.inner_px + cfg.outer_px) + 2
    avail_w = min(
        int(cfg.canvas_size * cfg.max_width_ratio),
        cfg.canvas_size - 2 * (cfg.safe_margin_px + stroke_pad),
    )
    if cfg.anchor_mode == "baseline":
        # Bottom of sticker sits at baseline_y, so raw silhouette bottom sits at baseline_y - stroke_pad_exact
        stroke_exact = int(round(cfg.inner_px + cfg.outer_px))
        avail_h = min(
            int(cfg.canvas_size * cfg.max_height_ratio),
            cfg.baseline_y - stroke_exact - (cfg.safe_margin_px + stroke_pad),
        )
    else:
        avail_h = min(
            int(cfg.canvas_size * cfg.max_height_ratio),
            cfg.canvas_size - 2 * (cfg.safe_margin_px + stroke_pad),
        )

    scale = min(avail_w / max(cw, 1), avail_h / max(ch, 1))
    new_w = max(1, int(round(cw * scale)))
    new_h = max(1, int(round(ch * scale)))
    resized = resize_rgba_premultiplied(cropped, (new_w, new_h))
    resized = clean_alpha_threshold(resized, alpha_cutoff=cfg.alpha_cutoff, keep_multi=True)

    # Re-tight-crop after resize so exact foot pixel lands squarely on baseline_y
    resized, _ = _tight_crop_rgba(resized, alpha_thresh=cfg.alpha_cutoff)
    rh, rw = resized.shape[:2]

    placed = np.zeros((cfg.canvas_size, cfg.canvas_size, 4), dtype=np.uint8)
    stroke_exact = int(round(cfg.inner_px + cfg.outer_px))

    # Center horizontally using horizontal mass center so asymmetric paws/ears feel balanced
    ys_r, xs_r = np.where(resized[..., 3] >= 128)
    if cfg.anchor_mode == "baseline" and ys_r.size > 0:
        # Align foot span midpoint to canvas horizontal center
        foot_band = ys_r >= (int(ys_r.max()) - max(6, int(rh * 0.25)))
        foot_cx = float(np.mean(xs_r[foot_band])) if np.any(foot_band) else rw / 2.0
        x0 = int(round(cfg.canvas_size / 2.0 - foot_cx))
        min_x = cfg.safe_margin_px + stroke_pad
        max_x = cfg.canvas_size - cfg.safe_margin_px - stroke_pad - rw
        x0 = max(min_x, min(max_x, x0))
        # Place bottom opaque pixel so after outer border is drawn, opaque bottom == baseline_y
        y0 = cfg.baseline_y - stroke_exact - rh + 1
        y0 = max(cfg.safe_margin_px + stroke_pad, y0)
    else:
        x0 = (cfg.canvas_size - rw) // 2
        y0 = (cfg.canvas_size - rh) // 2

    placed[y0 : y0 + rh, x0 : x0 + rw] = resized

    styled = apply_sticker_outline_and_shadow(
        placed,
        inner_hex=cfg.inner_hex,
        inner_px=cfg.inner_px,
        outer_hex=cfg.outer_hex,
        outer_px=cfg.outer_px,
        add_shadow=cfg.add_shadow,
        shadow_rgba=cfg.shadow_rgba,
        baseline_y=cfg.baseline_y if cfg.anchor_mode == "baseline" else None,
        alpha_cutoff=cfg.alpha_cutoff,
    )

    # Fine 1px vertical micro-snap if EDT anti-alias shifted opaque bottom by 1px
    if cfg.anchor_mode == "baseline":
        solid_ys = np.where(styled[..., 3] >= 200)[0]
        if solid_ys.size > 0:
            actual_bottom = int(solid_ys.max())
            delta = cfg.baseline_y - actual_bottom
            if delta != 0 and abs(delta) <= 4:
                shifted = np.zeros_like(styled)
                if delta > 0:
                    shifted[delta:, :] = styled[:-delta, :]
                else:
                    shifted[:delta, :] = styled[-delta:, :]
                styled = shifted

    saved = save_rgba(styled, output_path)
    solid_ys = np.where(styled[..., 3] >= 200)[0]
    foot_y_final = int(solid_ys.max()) if solid_ys.size > 0 else -1
    return {
        "input": str(input_path),
        "output": str(saved),
        "canvas_size": cfg.canvas_size,
        "crop_box": list(crop_box),
        "scale": round(scale, 4),
        "anchor_mode": cfg.anchor_mode,
        "target_baseline_y": cfg.baseline_y if cfg.anchor_mode == "baseline" else None,
        "measured_foot_y": foot_y_final,
        "baseline_error_px": abs(foot_y_final - cfg.baseline_y) if cfg.anchor_mode == "baseline" and foot_y_final >= 0 else 0,
        "background": bg_meta,
    }


def extract_parts_from_sheet(
    sheet_path: str | Path,
    output_dir: str | Path,
    *,
    expected_names: list[str] | None = None,
    chroma_mode: ChromaMode = "auto",
    inner_hex: str = DEFAULT_INNER_HEX,
    inner_px: float = 1.4,
    alpha_cutoff: int = ALPHA_CUTOFF_DEFAULT,
    part_canvas: int = 192,
) -> dict[str, Any]:
    """Slice separated modular rig parts from a chroma-keyed parts sheet into clean RGBA PNGs.

    Parts intentionally receive ONLY the clean inner charcoal contour (NO outer white sticker
    border yet), because in a 2.5D rig the unified die-cut white outline is stroked around the
    assembled character silhouette so joints remain 100% seamless!
    """
    names = expected_names or ["head", "ear_l", "ear_r", "body", "paw_l", "paw_r", "tail"]
    raw = load_rgba(sheet_path)
    keyed, bg_meta = remove_background(
        raw,
        mode=chroma_mode,
        protect_white=True,
        alpha_cutoff=alpha_cutoff,
        keep_multi_components=True,
    )

    # Dilate slightly to merge closely spaced sub-strokes belonging to the same part
    fg = (keyed[..., 3] >= alpha_cutoff).astype(np.uint8)
    merge_k = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (9, 9))
    merged = cv2.dilate(fg, merge_k)
    num_labels, labels, stats, centroids = cv2.connectedComponentsWithStats(merged, connectivity=8)

    components: list[dict[str, Any]] = []
    min_area = max(120, int(fg.shape[0] * fg.shape[1] * 0.0015))
    for idx in range(1, num_labels):
        area = int(stats[idx, cv2.CC_STAT_AREA])
        if area < min_area:
            continue
        x = int(stats[idx, cv2.CC_STAT_LEFT])
        y = int(stats[idx, cv2.CC_STAT_TOP])
        w = int(stats[idx, cv2.CC_STAT_WIDTH])
        h = int(stats[idx, cv2.CC_STAT_HEIGHT])
        cx, cy = float(centroids[idx][0]), float(centroids[idx][1])
        components.append({"label": idx, "area": area, "box": (x, y, w, h), "cx": cx, "cy": cy})

    if not components:
        raise ValueError(f"No separated parts detected in {sheet_path}")

    # Sort into reading order: top row (cy < median_y) left-to-right, then bottom row left-to-right
    ys_all = sorted(c["cy"] for c in components)
    split_y = ys_all[min(2, len(ys_all) - 1)] + 1.0 if len(ys_all) >= 5 else float(np.median(ys_all))
    # Find largest vertical gap in sorted cy to split top row vs bottom row robustly
    if len(ys_all) >= 4:
        gaps = [(ys_all[i + 1] - ys_all[i], i) for i in range(len(ys_all) - 1)]
        best_gap, gap_idx = max(gaps, key=lambda t: t[0])
        if best_gap > keyed.shape[0] * 0.08:
            split_y = (ys_all[gap_idx] + ys_all[gap_idx + 1]) / 2.0

    top_row = sorted([c for c in components if c["cy"] <= split_y], key=lambda c: c["cx"])
    bot_row = sorted([c for c in components if c["cy"] > split_y], key=lambda c: c["cx"])
    ordered = top_row + bot_row

    out_dir = Path(output_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    saved_parts: dict[str, dict[str, Any]] = {}

    for i, comp in enumerate(ordered):
        part_name = names[i] if i < len(names) else f"part_{i:02d}"
        x, y, w, h = comp["box"]
        comp_mask = (labels[y : y + h, x : x + w] == comp["label"])
        crop = keyed[y : y + h, x : x + w].copy()
        crop[~comp_mask] = 0
        crop, _ = _tight_crop_rgba(crop, alpha_thresh=alpha_cutoff)

        # Fit cleanly inside part_canvas with inner contour only (no white sticker border)
        ch, cw = crop.shape[:2]
        pad = 16
        scale = min((part_canvas - 2 * pad) / max(cw, 1), (part_canvas - 2 * pad) / max(ch, 1))
        nw, nh = max(1, int(round(cw * scale))), max(1, int(round(ch * scale)))
        resized = resize_rgba_premultiplied(crop, (nw, nh))
        resized = clean_alpha_threshold(resized, alpha_cutoff=alpha_cutoff, keep_multi=True)

        canvas = np.zeros((part_canvas, part_canvas, 4), dtype=np.uint8)
        px = (part_canvas - nw) // 2
        py = (part_canvas - nh) // 2
        canvas[py : py + nh, px : px + nw] = resized

        if inner_px > 0:
            canvas = apply_sticker_outline_and_shadow(
                canvas,
                inner_hex=inner_hex,
                inner_px=inner_px,
                outer_px=0.0,
                add_shadow=False,
                alpha_cutoff=alpha_cutoff,
            )

        dest = save_rgba(canvas, out_dir / f"{part_name}.png")
        saved_parts[part_name] = {
            "path": str(dest),
            "source_box": [x, y, w, h],
            "area": comp["area"],
            "width": part_canvas,
            "height": part_canvas,
        }

    return {
        "sheet": str(sheet_path),
        "detected_count": len(ordered),
        "expected_count": len(names),
        "background": bg_meta,
        "parts": saved_parts,
    }


def _place_part(
    canvas: np.ndarray,
    part_rgba: np.ndarray,
    center_xy: tuple[float, float],
    scale: float = 1.0,
    angle_deg: float = 0.0,
) -> np.ndarray:
    """Composite a cropped RGBA part onto float32 canvas at center_xy with scale & rotation."""
    cropped, _ = _tight_crop_rgba(part_rgba, alpha_thresh=16)
    h, w = cropped.shape[:2]
    nw = max(2, int(round(w * scale)))
    nh = max(2, int(round(h * scale)))
    scaled = resize_rgba_premultiplied(cropped, (nw, nh))

    if abs(angle_deg) > 0.1:
        pil = Image.fromarray(scaled, mode="RGBA").rotate(
            angle_deg, resample=Image.Resampling.BICUBIC, expand=True
        )
        scaled = np.array(pil, dtype=np.uint8)
        nh, nw = scaled.shape[:2]

    ch, cw = canvas.shape[:2]
    x0 = int(round(center_xy[0] - nw / 2.0))
    y0 = int(round(center_xy[1] - nh / 2.0))

    sx0, sy0 = max(0, -x0), max(0, -y0)
    dx0, dy0 = max(0, x0), max(0, y0)
    copy_w = min(nw - sx0, cw - dx0)
    copy_h = min(nh - sy0, ch - dy0)
    if copy_w <= 0 or copy_h <= 0:
        return canvas

    layer = np.zeros_like(canvas)
    layer[dy0 : dy0 + copy_h, dx0 : dx0 + copy_w] = scaled[sy0 : sy0 + copy_h, sx0 : sx0 + copy_w].astype(np.float32)
    return _alpha_over(canvas, layer)


def compose_rig_preview(
    parts_dir: str | Path,
    output_path: str | Path,
    *,
    canvas_size: int = 256,
    baseline_y: int = 224,
    show_bones: bool = False,
    inner_hex: str = DEFAULT_INNER_HEX,
    outer_hex: str = DEFAULT_OUTER_HEX,
) -> dict[str, Any]:
    """Assemble modular parts (tail -> body -> ear_r -> ear_l -> head -> paw_l -> paw_r)
    and apply ONE unified outer sticker outline + ground shadow to verify seam-free rigging.
    """
    pdir = Path(parts_dir)
    part_names = ["tail", "body", "ear_r", "ear_l", "head", "paw_l", "paw_r"]
    loaded: dict[str, np.ndarray] = {}
    for name in part_names:
        p = pdir / f"{name}.png"
        if p.is_file():
            loaded[name] = load_rgba(p)

    if not loaded:
        raise FileNotFoundError(f"No modular part PNGs found in {pdir}")

    # Normalized anchor placement on a 256x256 character frame (scales proportionally)
    # Z-order puts tail & ears behind body/head, and arms tucked smoothly underneath fluffy cheeks!
    s = canvas_size / 256.0
    placements: list[tuple[str, tuple[float, float], float, float]] = [
        ("tail", (166 * s, 192 * s), 0.32 * s, -8.0),
        ("ear_r", (148 * s, 64 * s), 0.54 * s, -6.0),
        ("ear_l", (104 * s, 60 * s), 0.54 * s, 6.0),
        ("body", (126 * s, 182 * s), 0.62 * s, 0.0),
        ("paw_r", (150 * s, 178 * s), 0.31 * s, -8.0),
        ("paw_l", (102 * s, 178 * s), 0.31 * s, 8.0),
        ("head", (126 * s, 126 * s), 0.68 * s, 1.0),
    ]

    acc = np.zeros((canvas_size, canvas_size, 4), dtype=np.float32)
    for name, pos, sc, ang in placements:
        if name in loaded:
            acc = _place_part(acc, loaded[name], pos, scale=sc, angle_deg=ang)

    assembled = np.round(np.clip(acc, 0, 255)).astype(np.uint8)
    assembled = clean_alpha_threshold(assembled, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)

    # Align assembled character feet strictly to baseline_y
    cropped, _ = _tight_crop_rgba(assembled, alpha_thresh=16)
    ch, cw = cropped.shape[:2]
    stroke_exact = 5
    avail_h = baseline_y - stroke_exact - 16
    fit_scale = min(1.0, (canvas_size - 32) / max(cw, 1), avail_h / max(ch, 1))
    if fit_scale < 1.0:
        cropped = resize_rgba_premultiplied(cropped, (max(1, int(cw * fit_scale)), max(1, int(ch * fit_scale))))
        cropped, _ = _tight_crop_rgba(cropped, alpha_thresh=16)
        ch, cw = cropped.shape[:2]

    placed = np.zeros((canvas_size, canvas_size, 4), dtype=np.uint8)
    x0 = (canvas_size - cw) // 2
    y0 = max(14, baseline_y - stroke_exact - ch + 1)
    placed[y0 : y0 + ch, x0 : x0 + cw] = cropped

    styled = apply_sticker_outline_and_shadow(
        placed,
        inner_hex=inner_hex,
        inner_px=0.9,
        outer_hex=outer_hex,
        outer_px=3.4,
        add_shadow=True,
        baseline_y=baseline_y,
    )

    # Snap opaque bottom strictly to baseline_y
    solid_ys = np.where(styled[..., 3] >= 200)[0]
    if solid_ys.size > 0:
        delta = baseline_y - int(solid_ys.max())
        if delta != 0 and abs(delta) <= 4:
            shifted = np.zeros_like(styled)
            if delta > 0:
                shifted[delta:, :] = styled[:-delta, :]
            else:
                shifted[:delta, :] = styled[-delta:, :]
            styled = shifted

    if show_bones:
        pil = Image.fromarray(styled, mode="RGBA")
        draw = ImageDraw.Draw(pil, "RGBA")
        # Compute vertical offset between raw assembly bottom and final placed bottom
        joints = {
            "pelvis": (int(126 * s), int(202 * s)),
            "spine": (int(126 * s), int(172 * s)),
            "head": (int(126 * s), int(130 * s)),
            "ear_l_base": (int(112 * s), int(96 * s)),
            "ear_l_tip": (int(96 * s), int(40 * s)),
            "ear_r_base": (int(140 * s), int(96 * s)),
            "ear_r_tip": (int(156 * s), int(42 * s)),
            "paw_l": (int(102 * s), int(182 * s)),
            "paw_r": (int(150 * s), int(182 * s)),
            "tail": (int(164 * s), int(198 * s)),
        }
        bones = [
            ("pelvis", "spine", (245, 183, 49, 240)),
            ("spine", "head", (245, 183, 49, 240)),
            ("head", "ear_l_base", (56, 189, 248, 240)),
            ("ear_l_base", "ear_l_tip", (56, 189, 248, 240)),
            ("head", "ear_r_base", (244, 114, 182, 240)),
            ("ear_r_base", "ear_r_tip", (244, 114, 182, 240)),
            ("spine", "paw_l", (74, 222, 128, 240)),
            ("spine", "paw_r", (74, 222, 128, 240)),
            ("pelvis", "tail", (167, 139, 250, 240)),
        ]
        for a, b, col in bones:
            draw.line([joints[a], joints[b]], fill=col, width=max(2, int(2.5 * s)))
        for _, pt in joints.items():
            r = max(3, int(4 * s))
            draw.ellipse([pt[0] - r, pt[1] - r, pt[0] + r, pt[1] + r], fill=(255, 255, 255, 255), outline=(42, 48, 60, 255), width=2)
        styled = np.array(pil, dtype=np.uint8)

    dest = save_rgba(styled, output_path)
    return {"output": str(dest), "parts_used": list(loaded.keys()), "show_bones": show_bones}


_ATLAS_CANONICAL_STATES: tuple[str, ...] = (
    "both_paws",
    "drag_toy",
    "left_paw",
    "lie_down",
    "purr_turn",
    "right_paw",
    "spin_fall",
    "loading",
    "stretch",
    "wake_up",
    "sleep",
    "voice",
    "idle",
    "roll",
    "walk",
    "run",
    "sit",
)
_ATLAS_CANONICAL_DIRECTIONS: set[str] = {"S", "SW", "W", "NW", "N", "NE", "E", "SE"}


def _sanitize_skin_id(skin_id: str) -> str:
    cleaned = re.sub(r"[^a-z0-9]+", "-", skin_id.strip().lower()).strip("-")
    if len(cleaned) < 2:
        return "custom-skin"
    return cleaned[:48].rstrip("-") or "custom-skin"


def _parse_atlas_frame_key(key: str, default_state: str = "idle") -> tuple[str, str]:
    """Map a filename stem (e.g. 'walk_SW_00', 'left_paw_01', 'master_idle') to (state, direction)."""
    low = key.strip().lower().replace("-", "_").replace(".", "_")
    tokens = [t for t in low.split("_") if t]
    state = default_state if default_state in _ATLAS_CANONICAL_STATES else "idle"
    rest_tokens: list[str] = []

    matched = False
    for st in _ATLAS_CANONICAL_STATES:
        if low == st or low.startswith(st + "_"):
            state = st
            rest = low[len(st) :].lstrip("_")
            rest_tokens = [t for t in rest.split("_") if t]
            matched = True
            break
    if not matched:
        for st in _ATLAS_CANONICAL_STATES:
            if st in tokens or f"_{st}_" in f"_{low}_":
                state = st
                rest_tokens = [t for t in tokens if t not in st.split("_")]
                break

    direction = "S"
    for tok in rest_tokens:
        up = tok.upper()
        if up in _ATLAS_CANONICAL_DIRECTIONS:
            direction = up
            break
    return state, direction


def pack_sprite_atlas(
    frames: list[tuple[str, str | Path]],
    output_dir: str | Path,
    *,
    atlas_name: str = "atlas",
    frame_width: int = 256,
    frame_height: int = 256,
    baseline_y: int = 224,
    cols: int | None = None,
    skin_id: str = "custom-skin",
    default_state: str = "idle",
) -> dict[str, Any]:
    """Pack processed RGBA frames into PNG + lossless RGBA WebP + core-spec 1.0.0 atlas.json."""
    if not frames:
        raise ValueError("Cannot pack an empty frame list.")
    if frame_width < 16 or frame_height < 16:
        raise ValueError(f"Frame dimensions must be >= 16x16 (got {frame_width}x{frame_height}).")
    out_dir = Path(output_dir)
    out_dir.mkdir(parents=True, exist_ok=True)

    n = len(frames)
    max_atlas_dim = 16383  # WebP max dimension (<= atlas.schema.json 16384)
    max_cols_by_dim = max(1, max_atlas_dim // frame_width)
    max_rows_by_dim = max(1, max_atlas_dim // frame_height)
    if n > max_cols_by_dim * max_rows_by_dim:
        raise ValueError(
            f"Cannot pack {n} frames of {frame_width}x{frame_height} within {max_atlas_dim}x{max_atlas_dim}px."
        )

    if cols is not None:
        if cols < 1:
            raise ValueError(f"cols must be >= 1 (got {cols}).")
        grid_cols = cols
    else:
        pref_max_cols = min(max_cols_by_dim, max(1, 4096 // frame_width))
        min_cols_for_height = int(math.ceil(n / max_rows_by_dim))
        auto_cols = max(1, int(math.ceil(math.sqrt(n))))
        if min_cols_for_height <= pref_max_cols:
            grid_cols = max(min_cols_for_height, min(pref_max_cols, auto_cols))
        else:
            grid_cols = min(max_cols_by_dim, max(min_cols_for_height, auto_cols))

    grid_rows = int(math.ceil(n / grid_cols))
    atlas_w = grid_cols * frame_width
    atlas_h = grid_rows * frame_height
    if atlas_w > max_atlas_dim or atlas_h > max_atlas_dim:
        raise ValueError(
            f"Atlas dimensions {atlas_w}x{atlas_h} exceed maximum {max_atlas_dim}px."
        )

    sheet = np.zeros((atlas_h, atlas_w, 4), dtype=np.uint8)
    frames_nested: dict[str, dict[str, list[dict[str, Any]]]] = {}

    for idx, (key, path) in enumerate(frames):
        arr = load_rgba(path)
        if arr.shape[1] != frame_width or arr.shape[0] != frame_height:
            arr = resize_rgba_premultiplied(arr, (frame_width, frame_height))
        arr = clean_alpha_threshold(arr, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)
        row = idx // grid_cols
        col = idx % grid_cols
        x = col * frame_width
        y = row * frame_height
        sheet[y : y + frame_height, x : x + frame_width] = arr

        anim_state, direction = _parse_atlas_frame_key(key, default_state=default_state)
        seq = frames_nested.setdefault(anim_state, {}).setdefault(direction, [])
        seq.append(
            {
                "index": len(seq),
                "x": x,
                "y": y,
                "w": frame_width,
                "h": frame_height,
                "anchorX": frame_width // 2,
                "anchorY": baseline_y,
            }
        )

    png_path = out_dir / f"{atlas_name}.png"
    webp_path = out_dir / f"{atlas_name}.webp"
    json_path = out_dir / f"{atlas_name}.json"

    pil_sheet = Image.fromarray(sheet, mode="RGBA")
    pil_sheet.save(png_path, format="PNG", optimize=True)
    pil_sheet.save(webp_path, format="WEBP", lossless=True, quality=100, method=6)

    atlas_doc = {
        "schemaVersion": "1.0.0",
        "skinId": _sanitize_skin_id(skin_id),
        "imageWebp": webp_path.name,
        "imagePng": png_path.name,
        "atlasWidth": int(sheet.shape[1]),
        "atlasHeight": int(sheet.shape[0]),
        "frameWidth": int(frame_width),
        "frameHeight": int(frame_height),
        "baselineY": baseline_y,
        "baselineTolerancePx": 2,
        "paddingPx": 0,
        "pixelRatio": 4,
        "alphaCutoff": ALPHA_CUTOFF_DEFAULT,
        "generatedAt": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "frames": frames_nested,
    }
    json_path.write_text(json.dumps(atlas_doc, indent=2, ensure_ascii=False), encoding="utf-8")
    return {
        "png": str(png_path),
        "webp": str(webp_path),
        "json": str(json_path),
        "frame_count": n,
        "sheet_size": [int(sheet.shape[1]), int(sheet.shape[0])],
    }


def _load_font(size: int) -> ImageFont.FreeTypeFont | ImageFont.ImageFont:
    for candidate in (
        "C:/Windows/Fonts/segoeui.ttf",
        "C:/Windows/Fonts/arial.ttf",
        "C:/Windows/Fonts/consola.ttf",
    ):
        if Path(candidate).is_file():
            try:
                return ImageFont.truetype(candidate, size=size)
            except Exception:
                pass
    return ImageFont.load_default()


def render_four_bg_proof(
    sprites: list[tuple[str, str | Path]] | list[tuple[str, str | Path, bool]],
    output_path: str | Path,
    *,
    title: str = "Snowball Phase 0 — 4-Background Proof (48px · 64px · 192px)",
    baseline_y_ratio: float = 224.0 / 256.0,
    parts_strip: list[tuple[str, str | Path]] | None = None,
    parts_strip_title: str = "Modular Rig Parts (7 pieces) & Show-Bones Skeletal Alignment Check",
    show_baseline_ticks: bool = True,
    inner_hex: str = DEFAULT_INNER_HEX,
) -> Path:
    """Render a high-clarity 4-background proof sheet (#FFFFFF, #EDEDED, #1E1E1E, #000000)
    showing every sprite at exact 48px, 64px, and 192px sizes plus optional modular parts strip.
    """
    if not sprites:
        raise ValueError("Need at least 1 sprite to render proof sheet.")

    font_title = _load_font(20)
    font_sub = _load_font(13)
    font_small = _load_font(11)

    loaded: list[tuple[str, np.ndarray, bool]] = []
    for entry in sprites:
        if len(entry) == 3:
            label, p, grounded = entry  # type: ignore[misc]
        else:
            label, p = entry  # type: ignore[misc]
            grounded = True
        loaded.append((label, load_rgba(p), bool(grounded)))
    n_sprites = len(loaded)

    # Layout metrics with generous padding so ear tips and 64px/48px captions never touch borders
    cell_w = 192 + 12 + 64 + 12 + 48 + 20  # 348px per sprite cell on each bg
    col_pad = 16
    row_h = 224
    header_h = 76
    col_header_h = 36
    label_col_w = 160
    parts_h = 160 if parts_strip else 0

    total_w = label_col_w + len(PROOF_BACKGROUNDS) * (cell_w + col_pad) + 20
    panel_y0 = header_h + 10
    panel_y1 = panel_y0 + col_header_h + n_sprites * row_h + 8
    total_h = panel_y1 + parts_h + 24

    board = Image.new("RGB", (total_w, total_h), (244, 245, 247))
    draw = ImageDraw.Draw(board)

    # Header bar
    draw.rectangle([0, 0, total_w, header_h], fill=(24, 28, 36))
    draw.text((20, 14), title, fill=(255, 255, 255), font=font_title)
    draw.text(
        (20, 44),
        f"Sticker theme: inner {inner_hex} + outer #FFFFFF + ground shadow rgba(15,23,42,0.16) | alpha < 16 = 0 | red tick = baselineY (grounded)",
        fill=(203, 213, 225),
        font=font_sub,
    )

    # Column backgrounds
    for bg_idx, (hex_label, rgb) in enumerate(PROOF_BACKGROUNDS):
        col_x = label_col_w + bg_idx * (cell_w + col_pad)
        draw.rectangle([col_x, panel_y0, col_x + cell_w, panel_y1], fill=rgb, outline=(148, 163, 184), width=1)
        is_dark = (rgb[0] + rgb[1] + rgb[2]) < 380
        hdr_txt = (241, 245, 249) if is_dark else (30, 41, 59)
        draw.text((col_x + 12, panel_y0 + 10), f"BG {hex_label}   [192px | 64px | 48px]", fill=hdr_txt, font=font_sub)

    # Draw each sprite across all 4 backgrounds at 192px, 64px, 48px
    for row_idx, (label, rgba, grounded) in enumerate(loaded):
        ry0 = panel_y0 + col_header_h + row_idx * row_h
        # Left row caption
        draw.text((16, ry0 + 76), label, fill=(30, 41, 59), font=font_sub)
        mode_tag = "grounded · baselineY=224" if grounded else "centered prop"
        draw.text((16, ry0 + 96), f"{rgba.shape[1]}x{rgba.shape[0]} RGBA", fill=(100, 116, 139), font=font_small)
        draw.text((16, ry0 + 112), mode_tag, fill=(100, 116, 139), font=font_small)

        s192 = Image.fromarray(resize_rgba_premultiplied(rgba, (192, 192)), mode="RGBA")
        s64 = Image.fromarray(resize_rgba_premultiplied(rgba, (64, 64)), mode="RGBA")
        s48 = Image.fromarray(resize_rgba_premultiplied(rgba, (48, 48)), mode="RGBA")

        for bg_idx, (_, rgb) in enumerate(PROOF_BACKGROUNDS):
            col_x = label_col_w + bg_idx * (cell_w + col_pad)
            is_dark = (rgb[0] + rgb[1] + rgb[2]) < 380
            sub_col = (148, 163, 184) if is_dark else (100, 116, 139)

            # 192px
            x192, y192 = col_x + 8, ry0 + 8
            board.paste(s192, (x192, y192), s192)
            if show_baseline_ticks and grounded:
                by = y192 + int(round(192 * baseline_y_ratio))
                draw.line([(x192, by), (x192 + 12, by)], fill=(239, 68, 68), width=1)
                draw.line([(x192 + 180, by), (x192 + 192, by)], fill=(239, 68, 68), width=1)

            # 64px aligned near baseline
            x64 = x192 + 202
            y64 = y192 + 114
            board.paste(s64, (x64, y64), s64)
            draw.text((x64 + 16, y64 + 66), "64px", fill=sub_col, font=font_small)

            # 48px
            x48 = x64 + 74
            y48 = y192 + 130
            board.paste(s48, (x48, y48), s48)
            draw.text((x48 + 10, y48 + 50), "48px", fill=sub_col, font=font_small)

            # Subtle divider between sprite rows
            if row_idx < n_sprites - 1:
                div_col = (51, 65, 85) if is_dark else (226, 232, 240)
                draw.line([(col_x + 8, ry0 + row_h - 6), (col_x + cell_w - 8, ry0 + row_h - 6)], fill=div_col, width=1)

    # Optional bottom strip: Modular Parts + Show Bones check
    if parts_strip:
        py0 = panel_y1 + 12
        draw.rectangle([16, py0, total_w - 20, py0 + parts_h - 8], fill=(30, 41, 59), outline=(71, 85, 105), width=1)
        draw.text((28, py0 + 8), parts_strip_title, fill=(248, 250, 252), font=font_sub)
        px = 28
        slot_w = min(136, (total_w - 72) // max(1, len(parts_strip)))
        for p_label, p_path in parts_strip:
            p_rgba = load_rgba(p_path)
            thumb = Image.fromarray(resize_rgba_premultiplied(p_rgba, (96, 96)), mode="RGBA")
            draw.rounded_rectangle([px, py0 + 30, px + 100, py0 + 130], radius=8, fill=(51, 65, 85))
            board.paste(thumb, (px + 2, py0 + 32), thumb)
            draw.text((px + 4, py0 + 134), p_label, fill=(203, 213, 225), font=font_small)
            px += slot_w

    dest = Path(output_path)
    dest.parent.mkdir(parents=True, exist_ok=True)
    board.save(dest, format="PNG")
    return dest
