"""Production Skin Pack Builder for MyCursorPet (Snowball & Mochi-Cat).

Transforms Nano Banana 3 raw plates (directional part sheets, 8-expression sheets,
hero 2x2 action sheets, props) into complete, core-spec-validated skin packs:
  skins/<id>/
    manifest.json
    atlas/atlas.json + atlas.webp + atlas.png   (all 17 states, <= 4096x4096)
    rig/rig.json + rig/parts/*.png              (20 canonical bones, 8 expressions, 5 views)
    props/<prop>.png + <prop>_icon.png
    sounds/*.wav                                (12 canonical cues)
    preview/avatar.png + qc_4bg.png + all17_contact_sheet.png + qc_report.json + <id>.petpack
"""

from __future__ import annotations

import json
import math
import zipfile
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont

from postprocess import (
    ALPHA_CUTOFF_DEFAULT,
    DEFAULT_INNER_HEX,
    DEFAULT_OUTER_HEX,
    DEFAULT_SHADOW_RGBA,
    ProcessConfig,
    _alpha_over,
    _load_font,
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
from qc_check import inspect_sprite

CANONICAL_STATES = [
    "idle",
    "walk",
    "run",
    "sit",
    "loading",
    "lie_down",
    "sleep",
    "wake_up",
    "stretch",
    "left_paw",
    "right_paw",
    "both_paws",
    "drag_toy",
    "roll",
    "voice",
    "purr_turn",
    "spin_fall",
]
CANONICAL_VIEWS_5 = ["S", "SW", "W", "NW", "N"]
MIRROR_MAP = {"SE": "SW", "E": "W", "NE": "NW"}
DEFAULT_COMPANION_OFFSET_PX: dict[str, int] = {"x": 30, "y": 4}
CANONICAL_ACTS = [
    "pet",
    "wash",
    "knead",
    "ear_scratch",
    "peek_bug",
    "pounce",
    "startle",
]
CANONICAL_ACT_SPECS: dict[str, dict[str, Any]] = {
    "pet": {"duration_s": 1.8, "loop": True, "sound": "purr_turn", "effect": "hearts", "directional": False},
    "wash": {"duration_s": 2.45, "loop": False, "sound": None, "effect": "none", "directional": False},
    "knead": {"duration_s": 2.65, "loop": False, "sound": None, "effect": "none", "directional": False},
    "ear_scratch": {"duration_s": 2.35, "loop": False, "sound": None, "effect": "none", "directional": False},
    "peek_bug": {"duration_s": 2.75, "loop": False, "sound": None, "effect": "none", "directional": False},
    "pounce": {"duration_s": 0.62, "loop": False, "sound": None, "effect": "none", "directional": True},
    "startle": {"duration_s": 0.58, "loop": False, "sound": "wake_up", "effect": "none", "directional": False},
}


# ---------------------------------------------------------------------------
# Smart Grid Sheet Slicer (never clips overhanging ears across grid midlines!)
# ---------------------------------------------------------------------------


def slice_grid_sheet(
    sheet_path: str | Path,
    rows: int,
    cols: int,
    names: list[str],
    output_dir: str | Path,
    *,
    chroma_mode: str = "auto",
    canvas_size: int = 256,
    pad_px: int = 16,
    alpha_cutoff: int = ALPHA_CUTOFF_DEFAULT,
) -> dict[str, Path]:
    """Slice a rows x cols sprite/expression sheet using connected-component clustering.

    Each connected component is assigned to its nearest (row, col) grid cell center so
    overhanging ears, fists, or dumbbells are NEVER severed at hard width/2 boundaries.
    """
    raw = load_rgba(sheet_path)
    keyed, _ = remove_background(
        raw,
        mode=chroma_mode,  # type: ignore[arg-type]
        protect_white=True,
        alpha_cutoff=alpha_cutoff,
        keep_multi_components=True,
    )
    h, w = keyed.shape[:2]
    fg = (keyed[..., 3] >= alpha_cutoff).astype(np.uint8)

    # Light dilation bridges tiny detached wisps/sparkles onto their parent sprite
    k = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (11, 11))
    merged = cv2.dilate(fg, k)
    num_labels, labels, stats, centroids = cv2.connectedComponentsWithStats(merged, connectivity=8)

    cell_w = w / float(cols)
    cell_h = h / float(rows)
    cell_masks: dict[tuple[int, int], np.ndarray] = {
        (r, c): np.zeros((h, w), dtype=bool) for r in range(rows) for c in range(cols)
    }

    min_area = max(80, int(h * w * 0.0004))
    for lbl in range(1, num_labels):
        area = int(stats[lbl, cv2.CC_STAT_AREA])
        if area < min_area:
            continue
        cx, cy = float(centroids[lbl][0]), float(centroids[lbl][1])
        c_idx = max(0, min(cols - 1, int(cx / cell_w)))
        r_idx = max(0, min(rows - 1, int(cy / cell_h)))
        cell_masks[(r_idx, c_idx)] |= labels == lbl

    out_dir = Path(output_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    saved: dict[str, Path] = {}

    idx = 0
    for r in range(rows):
        for c in range(cols):
            if idx >= len(names):
                break
            name = names[idx]
            idx += 1
            mask = cell_masks[(r, c)]
            if not np.any(mask):
                # Fallback to geometric cell crop if empty
                y0, y1 = int(r * cell_h), int((r + 1) * cell_h)
                x0, x1 = int(c * cell_w), int((c + 1) * cell_w)
                crop = keyed[y0:y1, x0:x1].copy()
            else:
                ys, xs = np.where(mask)
                y0, y1 = int(ys.min()), int(ys.max()) + 1
                x0, x1 = int(xs.min()), int(xs.max()) + 1
                crop = keyed[y0:y1, x0:x1].copy()
                crop[~mask[y0:y1, x0:x1]] = 0

            crop, _ = _tight_crop_rgba(crop, alpha_thresh=alpha_cutoff)
            ch, cw = crop.shape[:2]
            scale = min(
                (canvas_size - 2 * pad_px) / max(cw, 1),
                (canvas_size - 2 * pad_px) / max(ch, 1),
            )
            nw, nh = max(1, int(round(cw * scale))), max(1, int(round(ch * scale)))
            resized = resize_rgba_premultiplied(crop, (nw, nh))
            resized = clean_alpha_threshold(resized, alpha_cutoff=alpha_cutoff, keep_multi=True)
            canvas = np.zeros((canvas_size, canvas_size, 4), dtype=np.uint8)
            px = (canvas_size - nw) // 2
            py = (canvas_size - nh) // 2
            canvas[py : py + nh, px : px + nw] = resized
            saved[name] = save_rgba(canvas, out_dir / f"{name}.png")

    return saved


def extract_n_parts(
    sheet_path: str | Path,
    names: list[str],
    output_dir: str | Path,
    *,
    chroma_mode: str = "auto",
    part_canvas: int = 192,
    alpha_cutoff: int = ALPHA_CUTOFF_DEFAULT,
) -> dict[str, Path]:
    """Extract N separated parts in reading order (rows top->bottom, left->right)."""
    raw = load_rgba(sheet_path)
    keyed, _ = remove_background(
        raw,
        mode=chroma_mode,  # type: ignore[arg-type]
        protect_white=True,
        alpha_cutoff=alpha_cutoff,
        keep_multi_components=True,
    )
    fg = (keyed[..., 3] >= alpha_cutoff).astype(np.uint8)
    k = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (11, 11))
    merged = cv2.dilate(fg, k)
    num_labels, labels, stats, centroids = cv2.connectedComponentsWithStats(merged, connectivity=8)

    comps: list[dict[str, Any]] = []
    min_area = max(150, int(fg.shape[0] * fg.shape[1] * 0.0012))
    for lbl in range(1, num_labels):
        area = int(stats[lbl, cv2.CC_STAT_AREA])
        if area < min_area:
            continue
        x = int(stats[lbl, cv2.CC_STAT_LEFT])
        y = int(stats[lbl, cv2.CC_STAT_TOP])
        w = int(stats[lbl, cv2.CC_STAT_WIDTH])
        h = int(stats[lbl, cv2.CC_STAT_HEIGHT])
        comps.append(
            {
                "label": lbl,
                "area": area,
                "box": (x, y, w, h),
                "cx": float(centroids[lbl][0]),
                "cy": float(centroids[lbl][1]),
            }
        )

    # Sort into rows via largest vertical gap if multi-row, else pure left-to-right
    if len(comps) > 1:
        ys_sorted = sorted(c["cy"] for c in comps)
        gaps = [(ys_sorted[i + 1] - ys_sorted[i], i) for i in range(len(ys_sorted) - 1)]
        best_gap, gap_idx = max(gaps, key=lambda t: t[0])
        if best_gap > keyed.shape[0] * 0.14:
            split_y = (ys_sorted[gap_idx] + ys_sorted[gap_idx + 1]) / 2.0
            row0 = sorted([c for c in comps if c["cy"] <= split_y], key=lambda c: c["cx"])
            row1 = sorted([c for c in comps if c["cy"] > split_y], key=lambda c: c["cx"])
            ordered = row0 + row1
        else:
            ordered = sorted(comps, key=lambda c: c["cx"])
    else:
        ordered = comps

    out_dir = Path(output_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    saved: dict[str, Path] = {}
    for i, comp in enumerate(ordered[: len(names)]):
        name = names[i]
        x, y, w, h = comp["box"]
        cmask = labels[y : y + h, x : x + w] == comp["label"]
        crop = keyed[y : y + h, x : x + w].copy()
        crop[~cmask] = 0
        crop, _ = _tight_crop_rgba(crop, alpha_thresh=alpha_cutoff)
        ch, cw = crop.shape[:2]
        pad = 14
        scale = min((part_canvas - 2 * pad) / max(cw, 1), (part_canvas - 2 * pad) / max(ch, 1))
        nw, nh = max(1, int(round(cw * scale))), max(1, int(round(ch * scale)))
        resized = resize_rgba_premultiplied(crop, (nw, nh))
        resized = clean_alpha_threshold(resized, alpha_cutoff=alpha_cutoff, keep_multi=True)
        canvas = np.zeros((part_canvas, part_canvas, 4), dtype=np.uint8)
        px = (part_canvas - nw) // 2
        py = (part_canvas - nh) // 2
        canvas[py : py + nh, px : px + nw] = resized
        saved[name] = save_rgba(canvas, out_dir / f"{name}.png")

    return saved


# ---------------------------------------------------------------------------
# Transform & Frame Baking Helpers (Squash/Stretch, Baseline Lock, Sticker)
# ---------------------------------------------------------------------------


def warp_and_ground_sprite(
    src_rgba: np.ndarray,
    *,
    canvas_size: int = 256,
    baseline_y: int = 224,
    target_h_ratio: float = 0.76,
    target_w_ratio: float = 0.78,
    scale_x: float = 1.0,
    scale_y: float = 1.0,
    rotate_deg: float = 0.0,
    offset_x: float = 0.0,
    hop_y: float = 0.0,
    flip_x: bool = False,
    inner_hex: str = DEFAULT_INNER_HEX,
    inner_px: float = 0.9,
    outer_hex: str = DEFAULT_OUTER_HEX,
    outer_px: float = 3.4,
    add_shadow: bool = True,
    keep_exact_baseline: bool = True,
) -> np.ndarray:
    """Apply expressive squash/stretch/tilt/hop to a keyed RGBA sprite, then add
    unified sticker border + planted ground shadow with strict baselineY lock.
    """
    arr = src_rgba.copy()
    if flip_x:
        arr = np.ascontiguousarray(arr[:, ::-1, :])

    cropped, _ = _tight_crop_rgba(arr, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
    ch, cw = cropped.shape[:2]

    stroke_pad = math.ceil(inner_px + outer_px) + 2
    safe = 10
    avail_w = min(int(canvas_size * target_w_ratio), canvas_size - 2 * (safe + stroke_pad))
    avail_h = min(int(canvas_size * target_h_ratio), baseline_y - stroke_pad - (safe + stroke_pad))
    base_scale = min(avail_w / max(cw, 1), avail_h / max(ch, 1))

    nw = max(4, int(round(cw * base_scale * scale_x)))
    nh = max(4, int(round(ch * base_scale * scale_y)))
    # Clamp if stretch exceeds safe frame bounds
    max_box_w = canvas_size - 2 * (safe + stroke_pad)
    max_box_h = baseline_y - stroke_pad - safe - max(0, int(round(hop_y)))
    clamp_s = min(1.0, max_box_w / max(nw, 1), max_box_h / max(nh, 1))
    nw = max(4, int(round(nw * clamp_s)))
    nh = max(4, int(round(nh * clamp_s)))

    warped = resize_rgba_premultiplied(cropped, (nw, nh))
    if abs(rotate_deg) > 0.25:
        pil = Image.fromarray(warped, mode="RGBA").rotate(
            rotate_deg, resample=Image.Resampling.BICUBIC, expand=True
        )
        warped = np.array(pil, dtype=np.uint8)
        warped = clean_alpha_threshold(warped, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)
        warped, _ = _tight_crop_rgba(warped, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
        # Re-clamp after rotation expand
        rh, rw = warped.shape[:2]
        c2 = min(1.0, max_box_w / max(rw, 1), max_box_h / max(rh, 1))
        if c2 < 1.0:
            warped = resize_rgba_premultiplied(warped, (max(4, int(rw * c2)), max(4, int(rh * c2))))
            warped, _ = _tight_crop_rgba(warped, alpha_thresh=ALPHA_CUTOFF_DEFAULT)

    rh, rw = warped.shape[:2]
    placed = np.zeros((canvas_size, canvas_size, 4), dtype=np.uint8)
    stroke_exact = int(round(inner_px + outer_px))

    cx = canvas_size / 2.0 + offset_x
    x0 = int(round(cx - rw / 2.0))
    x0 = max(safe + stroke_pad, min(canvas_size - safe - stroke_pad - rw, x0))

    # Note: for airborne hop frames, we still keep ground shadow planted at baseline_y
    # while gently shifting the body upward (if keep_exact_baseline=False), OR keep
    # solid feet locked within baseline tolerance when keep_exact_baseline=True.
    eff_hop = 0 if keep_exact_baseline else int(round(hop_y))
    y0 = baseline_y - stroke_exact - rh + 1 - eff_hop
    y0 = max(safe + stroke_pad, y0)
    placed[y0 : y0 + rh, x0 : x0 + rw] = warped

    styled = apply_sticker_outline_and_shadow(
        placed,
        inner_hex=inner_hex,
        inner_px=inner_px,
        outer_hex=outer_hex,
        outer_px=outer_px,
        add_shadow=add_shadow,
        shadow_rgba=DEFAULT_SHADOW_RGBA,
        baseline_y=baseline_y,
        alpha_cutoff=ALPHA_CUTOFF_DEFAULT,
    )

    if keep_exact_baseline:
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

    return styled


def compose_rig_frame(
    parts_map: dict[str, np.ndarray],
    z_order: list[str],
    transforms: dict[str, tuple[float, float, float, float, float]],
    *,
    canvas_size: int = 256,
    baseline_y: int = 224,
    inner_hex: str = DEFAULT_INNER_HEX,
    inner_px: float = 0.9,
    outer_hex: str = DEFAULT_OUTER_HEX,
    outer_px: float = 3.4,
    flip_x: bool = False,
    prop_rgba: np.ndarray | None = None,
    prop_pose: tuple[float, float, float, float] | None = None,
) -> np.ndarray:
    """Composite modular parts in exact z_order with per-part (cx, cy, scale_x, scale_y, angle_deg),
    then wrap ONE unified sticker border + planted shadow with strict baselineY=224 lock.
    """
    acc = np.zeros((canvas_size, canvas_size, 4), dtype=np.float32)

    def _draw_layer(arr: np.ndarray, cx: float, cy: float, sx: float, sy: float, ang: float) -> None:
        nonlocal acc
        cropped, _ = _tight_crop_rgba(arr, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
        h, w = cropped.shape[:2]
        nw = max(2, int(round(w * sx)))
        nh = max(2, int(round(h * sy)))
        scaled = resize_rgba_premultiplied(cropped, (nw, nh))
        if abs(ang) > 0.2:
            pil = Image.fromarray(scaled, mode="RGBA").rotate(
                ang, resample=Image.Resampling.BICUBIC, expand=True
            )
            scaled = np.array(pil, dtype=np.uint8)
            nh, nw = scaled.shape[:2]
        x0 = int(round(cx - nw / 2.0))
        y0 = int(round(cy - nh / 2.0))
        sx0, sy0 = max(0, -x0), max(0, -y0)
        dx0, dy0 = max(0, x0), max(0, y0)
        cw = min(nw - sx0, canvas_size - dx0)
        ch = min(nh - sy0, canvas_size - dy0)
        if cw <= 0 or ch <= 0:
            return
        layer = np.zeros_like(acc)
        layer[dy0 : dy0 + ch, dx0 : dx0 + cw] = scaled[sy0 : sy0 + ch, sx0 : sx0 + cw].astype(np.float32)
        acc = _alpha_over(acc, layer)

    for part_id in z_order:
        if part_id not in parts_map or part_id not in transforms:
            continue
        cx, cy, sx, sy, ang = transforms[part_id]
        _draw_layer(parts_map[part_id], cx, cy, sx, sy, ang)

    if prop_rgba is not None and prop_pose is not None:
        px, py, ps, pang = prop_pose
        _draw_layer(prop_rgba, px, py, ps, ps, pang)

    assembled = np.round(np.clip(acc, 0, 255)).astype(np.uint8)
    assembled = clean_alpha_threshold(assembled, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)
    if flip_x:
        assembled = np.ascontiguousarray(assembled[:, ::-1, :])

    return warp_and_ground_sprite(
        assembled,
        canvas_size=canvas_size,
        baseline_y=baseline_y,
        target_h_ratio=0.77,
        target_w_ratio=0.78,
        inner_hex=inner_hex,
        inner_px=inner_px,
        outer_hex=outer_hex,
        outer_px=outer_px,
        add_shadow=True,
        keep_exact_baseline=True,
    )


# ---------------------------------------------------------------------------
# Core-Spec Compliant Atlas Packer (atlas.schema.json 1.0.0)
# ---------------------------------------------------------------------------


def pack_core_spec_atlas(
    skin_id: str,
    frames_nested: dict[str, dict[str, list[np.ndarray]]],
    output_dir: str | Path,
    *,
    frame_size: int = 256,
    baseline_y: int = 224,
    max_cols: int = 16,
    trim_pad: int | None = None,
) -> dict[str, Any]:
    """Pack frames[anim][dir] -> list[np.ndarray] into core-spec 1.0.0 atlas.png/webp/json.

    Guarantees atlasWidth <= 4096 and atlasHeight <= 4096 when total frames <= 256.
    """
    flat: list[tuple[str, str, int, np.ndarray]] = []
    for anim in CANONICAL_STATES:
        if anim not in frames_nested:
            continue
        for direction in CANONICAL_VIEWS_5:
            if direction not in frames_nested[anim]:
                continue
            for idx, frame_arr in enumerate(frames_nested[anim][direction]):
                flat.append((anim, direction, idx, frame_arr))

    if not flat:
        raise ValueError("No frames provided for atlas packing.")
    if trim_pad is not None:
        sheet, frames_json = _pack_trimmed(flat, frame_size, baseline_y, trim_pad)
        return _write_atlas(skin_id, sheet, frames_json, len(flat), output_dir, frame_size, baseline_y, trim_pad)

    total = len(flat)
    cols = min(max_cols, max(1, int(math.ceil(math.sqrt(total)))))
    rows = int(math.ceil(total / cols))
    atlas_w = cols * frame_size
    atlas_h = rows * frame_size

    sheet = np.zeros((atlas_h, atlas_w, 4), dtype=np.uint8)
    frames_json: dict[str, dict[str, list[dict[str, Any]]]] = {}

    for slot, (anim, direction, idx, arr) in enumerate(flat):
        if arr.shape[0] != frame_size or arr.shape[1] != frame_size:
            arr = resize_rgba_premultiplied(arr, (frame_size, frame_size))
        arr = clean_alpha_threshold(arr, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)
        r = slot // cols
        c = slot % cols
        x = c * frame_size
        y = r * frame_size
        sheet[y : y + frame_size, x : x + frame_size] = arr

        frames_json.setdefault(anim, {}).setdefault(direction, []).append(
            {
                "index": idx,
                "x": x,
                "y": y,
                "w": frame_size,
                "h": frame_size,
                "anchorX": frame_size // 2,
                "anchorY": baseline_y,
            }
        )

    return _write_atlas(skin_id, sheet, frames_json, total, output_dir, frame_size, baseline_y, 0)


def _pack_trimmed(
    flat: list[tuple[str, str, int, np.ndarray]],
    frame_size: int,
    baseline_y: int,
    pad: int,
) -> tuple[np.ndarray, dict[str, dict[str, list[dict[str, Any]]]]]:
    """Cut each frame to its visible box and place the boxes on shelves, tallest first.

    offsetX/offsetY say where the box sat in the full frame, so runtimes draw it exactly as if it were untrimmed.
    """
    if not flat:
        raise ValueError("No frames provided for trimmed atlas packing.")
    if pad < 0:
        raise ValueError(f"pad must be non-negative (got {pad}).")

    boxes: list[tuple[tuple[str, str, int], np.ndarray, int, int]] = []
    for anim, direction, idx, raw_arr in flat:
        arr = raw_arr
        if arr.shape[0] != frame_size or arr.shape[1] != frame_size:
            arr = resize_rgba_premultiplied(arr, (frame_size, frame_size))
        arr = clean_alpha_threshold(arr, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)
        ys, xs = np.nonzero(arr[..., 3])
        if ys.size == 0:
            crop = np.zeros((1, 1, 4), dtype=np.uint8)
            x0, y0 = 0, 0
        else:
            x0, y0, x1, y1 = int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1
            crop = arr[y0:y1, x0:x1]
        boxes.append(((anim, direction, idx), crop, x0, y0))

    max_atlas_dim = 16383  # WebP max dimension (also <= atlas.schema.json 16384)
    max_w = max(b[1].shape[1] for b in boxes)
    min_width = max(16, int(math.ceil((max_w + 2 * pad) / 64.0)) * 64)
    if min_width > max_atlas_dim:
        raise ValueError(
            f"Trimmed frame width {max_w} + 2*pad ({pad}) exceeds max atlas width {max_atlas_dim}."
        )

    area = sum((b[1].shape[0] + pad) * (b[1].shape[1] + pad) for b in boxes)
    target_width = max(64, int(math.ceil(math.sqrt(max(1.0, area * 1.06)) / 64.0)) * 64)
    width = max(min_width, min(4096, target_width))

    def _layout(
        canvas_w: int,
    ) -> tuple[dict[tuple[str, str, int], tuple[int, int, np.ndarray, int, int]], int]:
        placed_map: dict[tuple[str, str, int], tuple[int, int, np.ndarray, int, int]] = {}
        cx, cy, shelf = pad, pad, 0
        for key, img, x0, y0 in sorted(boxes, key=lambda b: (-b[1].shape[0], -b[1].shape[1], b[0])):
            h, w = img.shape[:2]
            if cx + w + pad > canvas_w and cx > pad:
                cx, cy, shelf = pad, cy + shelf + pad, 0
            placed_map[key] = (cx, cy, img, x0, y0)
            cx, shelf = cx + w + pad, max(shelf, h)
        return placed_map, cy + shelf + pad

    placed, height = _layout(width)
    while height > max_atlas_dim and width < max_atlas_dim:
        width = min(max_atlas_dim, max(width + 512, int(math.ceil(width * 1.5 / 64.0)) * 64))
        placed, height = _layout(width)
    if width > max_atlas_dim or height > max_atlas_dim:
        raise ValueError(
            f"Packed trimmed atlas dimensions {width}x{height} exceed max {max_atlas_dim}px."
        )

    width = max(16, width)
    height = max(16, height)
    sheet = np.zeros((height, width, 4), dtype=np.uint8)
    frames_json: dict[str, dict[str, list[dict[str, Any]]]] = {}
    for anim, direction, idx, _ in flat:
        px, py, img, x0, y0 = placed[(anim, direction, idx)]
        h, w = img.shape[:2]
        sheet[py : py + h, px : px + w] = img
        frames_json.setdefault(anim, {}).setdefault(direction, []).append(
            {
                "index": idx,
                "x": px,
                "y": py,
                "w": w,
                "h": h,
                "anchorX": frame_size // 2,
                "anchorY": baseline_y,
                "trimmed": True,
                "offsetX": x0,
                "offsetY": y0,
                "sourceW": frame_size,
                "sourceH": frame_size,
            }
        )
    return sheet, frames_json


def pack_act_atlas(
    skin_id: str,
    acts: dict[str, dict[str, list[np.ndarray]]],
    output_dir: str | Path,
    *,
    frame_size: int = 256,
    baseline_y: int = 224,
    pad: int = 6,
) -> dict[str, Any]:
    """Pack the optional extra movements into acts.png/webp/json, a second atlas that runtimes load on their own."""
    flat = [
        (act, d, i, f)
        for act, views in acts.items()
        for d, seq in views.items()
        for i, f in enumerate(seq)
    ]
    if not flat:
        raise ValueError("No act frames provided for act atlas packing.")
    sheet, frames_json = _pack_trimmed(flat, frame_size, baseline_y, pad)
    return _write_atlas(skin_id, sheet, frames_json, len(flat), output_dir, frame_size, baseline_y, pad, "acts")


def build_acts_manifest_block(
    acts_frames: dict[str, dict[str, list[np.ndarray]]],
    *,
    atlas_path: str = "atlas/acts.json",
    specs: dict[str, dict[str, Any]] | None = None,
) -> dict[str, Any]:
    """Build a manifest.schema.json-compliant `acts` block from baked act frame sequences."""
    if not acts_frames:
        raise ValueError("Cannot build manifest acts block from empty acts_frames.")
    merged_specs = {**CANONICAL_ACT_SPECS, **(specs or {})}
    clips: dict[str, dict[str, Any]] = {}
    for act_id, views in acts_frames.items():
        if act_id not in CANONICAL_ACTS:
            raise ValueError(f"Unknown act id {act_id!r}. Allowed: {CANONICAL_ACTS}")
        if "S" not in views or not views["S"]:
            raise ValueError(f"Act {act_id!r} must provide at least view 'S' frames.")
        n = len(views["S"])
        directional = len(views) > 1
        if directional:
            missing_views = [v for v in CANONICAL_VIEWS_5 if v not in views or len(views[v]) != n]
            if missing_views:
                raise ValueError(
                    f"Directional act {act_id!r} requires all 5 canonical views with {n} frames; mismatch in {missing_views}."
                )
        spec = merged_specs[act_id]
        dur_s = float(spec.get("duration_s", 1.5))
        fps = round(min(120.0, max(1.0, n / max(0.05, dur_s))), 2)
        clip: dict[str, Any] = {
            "fps": fps,
            "loop": bool(spec.get("loop", act_id == "pet")),
            "frameCount": n,
            "directional": directional,
            "effect": str(spec.get("effect", "none")),
        }
        sound = spec.get("sound")
        if sound:
            clip["sound"] = str(sound)
        clips[act_id] = clip
    return {"atlasPath": atlas_path, "clips": clips}


def bake_canonical_acts(
    idle_views: dict[str, np.ndarray],
    *,
    happy_pose: np.ndarray | None = None,
    sit_pose: np.ndarray | None = None,
    paw_left_pose: np.ndarray | None = None,
    paw_right_pose: np.ndarray | None = None,
    stretch_pose: np.ndarray | None = None,
    surprised_pose: np.ndarray | None = None,
    cheeky_pose: np.ndarray | None = None,
    canvas_size: int = 256,
    baseline_y: int = 224,
    inner_hex: str = DEFAULT_INNER_HEX,
    inner_px: float = 0.9,
    outer_hex: str = DEFAULT_OUTER_HEX,
    outer_px: float = 3.4,
    target_h_ratio: float = 0.78,
    target_w_ratio: float = 0.78,
) -> dict[str, dict[str, list[np.ndarray]]]:
    """Bake all 7 canonical autonomous acts from keyed RGBA hero/view sprites.

    Produces clean, baseline-safe, 0-clipping sticker frames for:
      pet (12f S), wash (14f S), knead (14f S), ear_scratch (14f S),
      peek_bug (14f S), pounce (10f x 5 canonical views), startle (10f S).
    """
    if "S" not in idle_views:
        raise ValueError("idle_views must contain at least canonical view 'S'.")
    base_s = idle_views["S"]
    pose_happy = happy_pose if happy_pose is not None else base_s
    pose_sit = sit_pose if sit_pose is not None else base_s
    pose_paw_l = paw_left_pose if paw_left_pose is not None else base_s
    pose_paw_r = paw_right_pose if paw_right_pose is not None else pose_paw_l
    pose_stretch = stretch_pose if stretch_pose is not None else base_s
    pose_surprised = surprised_pose if surprised_pose is not None else base_s
    pose_cheeky = cheeky_pose if cheeky_pose is not None else base_s

    def _frame(
        src: np.ndarray,
        *,
        sx: float = 1.0,
        sy: float = 1.0,
        rot: float = 0.0,
        ox: float = 0.0,
        hop: float = 0.0,
        flip: bool = False,
        grounded: bool = True,
    ) -> np.ndarray:
        return warp_and_ground_sprite(
            src,
            canvas_size=canvas_size,
            baseline_y=baseline_y,
            target_h_ratio=target_h_ratio,
            target_w_ratio=target_w_ratio,
            scale_x=sx,
            scale_y=sy,
            rotate_deg=rot,
            offset_x=ox,
            hop_y=hop,
            flip_x=flip,
            inner_hex=inner_hex,
            inner_px=inner_px,
            outer_hex=outer_hex,
            outer_px=outer_px,
            add_shadow=True,
            keep_exact_baseline=grounded,
        )

    acts: dict[str, dict[str, list[np.ndarray]]] = {}

    # 1. pet (12f loop): blissful purring squish & gentle nuzzle sway
    acts["pet"] = {
        "S": [
            _frame(
                pose_happy,
                sx=1.04 + 0.04 * math.sin(2 * math.pi * i / 12),
                sy=0.94 - 0.04 * math.sin(2 * math.pi * i / 12),
                rot=4.5 * math.sin(2 * math.pi * i / 12),
                ox=3.0 * math.sin(2 * math.pi * i / 12),
            )
            for i in range(12)
        ]
    }

    # 2. wash (14f): rhythmic grooming dip & cheek-wipe cycles
    wash_seq: list[np.ndarray] = []
    for i in range(14):
        u = i / 13.0
        dip = math.sin(u * math.pi)
        rub = math.sin(u * 4 * math.pi)
        src = pose_paw_l if (0.18 < u < 0.82 and rub >= 0) else pose_sit
        wash_seq.append(
            _frame(
                src,
                sx=1.0 + 0.05 * dip,
                sy=1.0 - 0.06 * dip + 0.02 * rub,
                rot=-6.0 * dip + 3.5 * rub,
                ox=-2.5 * dip + 2.0 * rub,
            )
        )
    acts["wash"] = {"S": wash_seq}

    # 3. knead (14f): alternating left/right cozy biscuit-making rhythm
    knead_seq: list[np.ndarray] = []
    for i in range(14):
        u = i / 13.0
        beat = math.sin(u * 4 * math.pi)
        press = abs(beat)
        src = pose_paw_l if beat >= 0 else pose_paw_r
        knead_seq.append(
            _frame(
                src,
                sx=1.0 + 0.05 * press,
                sy=1.0 - 0.05 * press,
                rot=5.0 * beat,
                ox=3.5 * beat,
            )
        )
    acts["knead"] = {"S": knead_seq}

    # 4. ear_scratch (14f): tilt head + rapid flutter scratch + settle
    scratch_seq: list[np.ndarray] = []
    for i in range(14):
        u = i / 13.0
        env = math.sin(u * math.pi)
        flutter = math.sin(u * 10 * math.pi) * env
        src = pose_sit if u < 0.15 or u > 0.85 else pose_cheeky
        scratch_seq.append(
            _frame(
                src,
                sx=1.0 + 0.04 * env,
                sy=1.0 - 0.05 * env + 0.02 * flutter,
                rot=10.5 * env + 3.5 * flutter,
                ox=3.0 * env + 1.5 * flutter,
            )
        )
    acts["ear_scratch"] = {"S": scratch_seq}

    # 5. peek_bug (14f): curious low crouch -> left/right bug tracking wiggle
    peek_seq: list[np.ndarray] = []
    for i in range(14):
        u = i / 13.0
        crouch = math.sin(u * math.pi)
        track = math.sin(u * 3 * math.pi)
        src = pose_cheeky if 0.2 <= u <= 0.8 else pose_sit
        peek_seq.append(
            _frame(
                src,
                sx=1.0 + 0.07 * crouch,
                sy=1.0 - 0.09 * crouch,
                rot=6.5 * track * crouch,
                ox=8.0 * track * crouch,
            )
        )
    acts["peek_bug"] = {"S": peek_seq}

    # 6. pounce (10f x 5 canonical views): crouch -> airborne leap -> cushioned landing
    pounce_views: dict[str, list[np.ndarray]] = {}
    pounce_profile = [
        # (sx, sy, rot, hop_px, grounded)
        (1.04, 0.94, 0.0, 0.0, True),
        (1.10, 0.86, -4.0, 0.0, True),
        (1.12, 0.84, -6.0, 0.0, True),
        (0.92, 1.10, 6.0, 12.0, False),
        (0.94, 1.08, 8.0, 22.0, False),
        (0.96, 1.05, 5.0, 24.0, False),
        (0.98, 1.03, 0.0, 16.0, False),
        (1.02, 0.97, -3.0, 6.0, False),
        (1.09, 0.89, -2.0, 0.0, True),
        (1.00, 1.00, 0.0, 0.0, True),
    ]
    for view in CANONICAL_VIEWS_5:
        v_src = idle_views.get(view, base_s)
        dir_sign = -1.0 if view in ("W", "SW", "NW") else 1.0
        pounce_views[view] = [
            _frame(v_src, sx=sx, sy=sy, rot=rot * dir_sign, hop=hop, grounded=gnd)
            for (sx, sy, rot, hop, gnd) in pounce_profile
        ]
    acts["pounce"] = pounce_views

    # 7. startle (10f): instant spook hop -> midair stretch -> bouncy settle
    startle_profile = [
        # (use_surprised, sx, sy, rot, hop_px, grounded)
        (False, 1.06, 0.92, 0.0, 0.0, True),
        (True, 0.88, 1.14, -5.0, 16.0, False),
        (True, 0.90, 1.12, 4.0, 24.0, False),
        (True, 0.94, 1.08, -3.0, 20.0, False),
        (True, 0.98, 1.04, 2.0, 12.0, False),
        (True, 1.04, 0.95, 0.0, 4.0, False),
        (False, 1.10, 0.88, 0.0, 0.0, True),
        (False, 0.97, 1.04, 0.0, 0.0, True),
        (False, 1.02, 0.98, 0.0, 0.0, True),
        (False, 1.00, 1.00, 0.0, 0.0, True),
    ]
    acts["startle"] = {
        "S": [
            _frame(
                pose_surprised if use_s else pose_stretch,
                sx=sx,
                sy=sy,
                rot=rot,
                hop=hop,
                grounded=gnd,
            )
            for (use_s, sx, sy, rot, hop, gnd) in startle_profile
        ]
    }
    return acts


def pack_acts_for_skin(
    skin_id: str,
    acts_frames: dict[str, dict[str, list[np.ndarray]]],
    output_dir: str | Path,
    *,
    frame_size: int = 256,
    baseline_y: int = 224,
    pad: int = 4,
    atlas_path: str = "atlas/acts.json",
    specs: dict[str, dict[str, Any]] | None = None,
) -> tuple[dict[str, Any], dict[str, Any]]:
    """Pack `acts.{png,webp,json}` and return `(atlas_meta, manifest_acts_block)` together."""
    manifest_acts = build_acts_manifest_block(acts_frames, atlas_path=atlas_path, specs=specs)
    atlas_meta = pack_act_atlas(
        skin_id,
        acts_frames,
        output_dir,
        frame_size=frame_size,
        baseline_y=baseline_y,
        pad=pad,
    )
    return atlas_meta, manifest_acts


def _write_atlas(skin_id, sheet, frames_json, total: int, output_dir, frame_size: int, baseline_y: int, padding: int, stem: str = "atlas") -> dict[str, Any]:
    out_dir = Path(output_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    png_path, webp_path, json_path = (out_dir / f"{stem}{ext}" for ext in (".png", ".webp", ".json"))

    pil = Image.fromarray(sheet, mode="RGBA")
    pil.save(png_path, format="PNG", compress_level=6)
    # High-quality RGBA WebP (quality=96 keeps razor-sharp fur & edges at 96px/128px on Web/Extension)
    pil.save(webp_path, format="WEBP", quality=96, method=5)

    atlas_doc = {
        "schemaVersion": "1.0.0",
        "skinId": skin_id,
        "imageWebp": webp_path.name,
        "imagePng": png_path.name,
        "atlasWidth": sheet.shape[1],
        "atlasHeight": sheet.shape[0],
        "frameWidth": frame_size,
        "frameHeight": frame_size,
        "baselineY": baseline_y,
        "baselineTolerancePx": 2,
        "paddingPx": padding,
        "pixelRatio": 4,
        "alphaCutoff": ALPHA_CUTOFF_DEFAULT,
        "generatedAt": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "frames": frames_json,
    }
    json_path.write_text(json.dumps(atlas_doc, indent=2, ensure_ascii=False), encoding="utf-8")
    return {
        "atlasWidth": sheet.shape[1],
        "atlasHeight": sheet.shape[0],
        "totalFrames": total,
        "pngBytes": png_path.stat().st_size,
        "webpBytes": webp_path.stat().st_size,
        "jsonPath": str(json_path),
    }


def make_square_avatar(
    head_or_idle_rgba: np.ndarray,
    dest_path: str | Path,
    size: int = 128,
    *,
    inner_hex: str = "#2A303C",
    inner_px: float = 1.0,
    outer_px: float = 2.5,
) -> Path:
    """Create a crisp circular-friendly 128x128 avatar icon for the skin switcher."""
    cropped, _ = _tight_crop_rgba(head_or_idle_rgba, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
    ch, cw = cropped.shape[:2]
    pad = 10
    sc = min((size - 2 * pad) / max(cw, 1), (size - 2 * pad) / max(ch, 1))
    nw, nh = max(4, int(round(cw * sc))), max(4, int(round(ch * sc)))
    resized = resize_rgba_premultiplied(cropped, (nw, nh))
    canvas = np.zeros((size, size, 4), dtype=np.uint8)
    x0 = (size - nw) // 2
    y0 = (size - nh) // 2
    canvas[y0 : y0 + nh, x0 : x0 + nw] = resized
    styled = apply_sticker_outline_and_shadow(
        canvas,
        inner_hex=inner_hex,
        inner_px=inner_px,
        outer_hex="#FFFFFF",
        outer_px=outer_px,
        add_shadow=False,
        alpha_cutoff=ALPHA_CUTOFF_DEFAULT,
    )
    return save_rgba(styled, dest_path)


def render_all17_contact_sheet(
    skin_name: str,
    frames_nested: dict[str, dict[str, list[np.ndarray]]],
    output_path: str | Path,
    *,
    inner_hex: str = DEFAULT_INNER_HEX,
    frame_size: int = 256,
    baseline_y: int = 224,
) -> Path:
    """Render a compact visual contact sheet of all 17 animations (4 preview frames per state)
    plus the 5 canonical directions of Walk so every animation can be inspected at a glance.
    """
    font_title = _load_font(20)
    font_sub = _load_font(12)

    thumb = 96
    cols_per_anim = 4
    anim_block_w = cols_per_anim * (thumb + 6) + 20
    grid_cols = 3
    grid_rows = int(math.ceil(len(CANONICAL_STATES) / grid_cols))
    header_h = 64
    dir_strip_h = 136
    block_h = thumb + 34

    total_w = grid_cols * anim_block_w + 32
    total_h = header_h + grid_rows * block_h + dir_strip_h + 24

    board = Image.new("RGB", (total_w, total_h), (242, 242, 244))
    draw = ImageDraw.Draw(board)
    draw.rectangle([0, 0, total_w, header_h], fill=(24, 28, 36))
    draw.text((20, 14), f"{skin_name} — Full 17-Animation Contact Sheet + 5-View Turnaround", fill=(255, 255, 255), font=font_title)
    draw.text((20, 42), f"All frames {frame_size}x{frame_size} RGBA · baselineY={baseline_y} · alpha<16=0 · inner {inner_hex} + outer #FFFFFF", fill=(203, 213, 225), font=font_sub)

    for idx, anim in enumerate(CANONICAL_STATES):
        r = idx // grid_cols
        c = idx % grid_cols
        bx = 16 + c * anim_block_w
        by = header_h + 12 + r * block_h
        draw.rounded_rectangle([bx, by, bx + anim_block_w - 10, by + block_h - 8], radius=10, fill=(255, 255, 255), outline=(226, 232, 240))
        seq = frames_nested.get(anim, {}).get("S", [])
        n = len(seq)
        draw.text((bx + 10, by + 6), f"{idx+1:02d}. {anim} ({n}f)", fill=(24, 26, 31), font=font_sub)
        if seq:
            picks = [int(round(i * (n - 1) / max(1, cols_per_anim - 1))) for i in range(cols_per_anim)]
            for k, p_idx in enumerate(picks):
                fr = resize_rgba_premultiplied(seq[p_idx], (thumb, thumb))
                pil_fr = Image.fromarray(fr, mode="RGBA")
                board.paste(pil_fr, (bx + 6 + k * (thumb + 6), by + 24), pil_fr)

    # Bottom strip: 5 canonical views (S, SW, W, NW, N) + 3 mirrored views (SE, E, NE) of Walk
    dy0 = header_h + 12 + grid_rows * block_h + 6
    draw.rounded_rectangle([16, dy0, total_w - 16, dy0 + dir_strip_h - 8], radius=10, fill=(30, 33, 40), outline=(71, 85, 105))
    draw.text((28, dy0 + 8), "8-Direction Turnaround Check (Walk frame 2: S · SW · W · NW · N + mirrored SE · E · NE)", fill=(248, 250, 252), font=font_sub)
    walk_dirs = frames_nested.get("walk", {})
    all8 = [
        ("S", "S", False),
        ("SW", "SW", False),
        ("W", "W", False),
        ("NW", "NW", False),
        ("N", "N", False),
        ("SE (flip SW)", "SW", True),
        ("E (flip W)", "W", True),
        ("NE (flip NW)", "NW", True),
    ]
    slot_w = (total_w - 64) // 8
    for i, (lbl, src_d, flip) in enumerate(all8):
        seq = walk_dirs.get(src_d) or walk_dirs.get("S") or []
        if not seq:
            continue
        fr = seq[min(2, len(seq) - 1)]
        if flip:
            fr = np.ascontiguousarray(fr[:, ::-1, :])
        pil_fr = Image.fromarray(resize_rgba_premultiplied(fr, (88, 88)), mode="RGBA")
        px = 28 + i * slot_w
        board.paste(pil_fr, (px + 4, dy0 + 28), pil_fr)
        draw.text((px + 8, dy0 + 114), lbl, fill=(203, 213, 225), font=font_sub)

    dest = Path(output_path)
    dest.parent.mkdir(parents=True, exist_ok=True)
    board.save(dest, format="PNG")
    return dest


def create_petpack_zip(
    skin_dir: str | Path,
    output_petpack: str | Path,
    *,
    web_only: bool = False,
) -> Path:
    """Create a clean .petpack ZIP archive excluding raw/, processed/, stale phase0 files, and archives.

    When web_only=True, omits redundant atlas.png (keeping lightweight atlas.webp) for fast
    Browser Extension / web imports under strict storage quotas.
    """
    sdir = Path(skin_dir)
    dest = Path(output_petpack)
    dest.parent.mkdir(parents=True, exist_ok=True)
    include_roots = {"manifest.json", "LICENSE.txt", "atlas", "rig", "props", "sounds", "preview"}

    with zipfile.ZipFile(dest, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as zf:
        for p in sorted(sdir.rglob("*")):
            if not p.is_file():
                continue
            rel = p.relative_to(sdir)
            top = rel.parts[0]
            if top not in include_roots:
                continue
            if p.suffix.lower() == ".petpack" or p.name.startswith("phase0_"):
                continue
            if top == "atlas" and p.stem not in ("atlas", "acts"):
                continue
            if web_only and top == "atlas" and p.suffix == ".png":
                continue
            if top == "preview" and p.name not in ("avatar.png",):
                continue
            arcname = rel.as_posix()
            zf.write(p, arcname=arcname)
    return dest
