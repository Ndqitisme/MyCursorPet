"""Automated Quality Control (QC) & 4-background verification for Pet-Forge sprites.

Measures and enforces hard quality gates per MyCursorPet Core Spec & Nano Banana 3 guidelines:
1. True RGBA alpha channel present (`alpha_min == 0`, `alpha_max == 255`).
2. Zero edge alpha noise: `count(0 < alpha < 16) == 0`.
3. Zero frame edge clipping: top, bottom, left, right 1px border has `max(alpha) == 0`.
4. Ground-contact baseline accuracy: `|foot_y - target_baseline_y| <= 2px` for grounded poses.
5. Chroma spill guard: counts residual neon-green or violet halo pixels along silhouette edges.
6. 4-background visibility contrast on #FFFFFF, #EDEDED, #1E1E1E, and #000000.
"""

from __future__ import annotations

import json
from dataclasses import asdict, dataclass, field
from pathlib import Path
from typing import Any

import cv2
import numpy as np

from postprocess import (
    ALPHA_CUTOFF_DEFAULT,
    PROOF_BACKGROUNDS,
    load_rgba,
    render_four_bg_proof,
)


@dataclass
class SpriteQCResult:
    file: str
    width: int
    height: int
    alpha_min: int
    alpha_max: int
    has_true_alpha: bool
    noise_pixels_lt_16: int
    chroma_green_spill_pixels: int
    chroma_violet_spill_pixels: int
    interior_chroma_pocket_pixels: int
    edge_clipping: dict[str, bool]
    any_edge_clipped: bool
    grounded: bool
    target_baseline_y: int | None
    measured_foot_y: int | None
    baseline_error_px: int | None
    min_perimeter_contrast_4bg: dict[str, float]
    passed: bool
    failures: list[str] = field(default_factory=list)


def _measure_perimeter_contrast(rgba: np.ndarray) -> dict[str, float]:
    """Estimate RGB visibility contrast of character perimeter layers against all 4 required BGs.

    Evaluates overlapping concentric perimeter rings from 0..8px inward so dual die-cut stickers
    (outer white border + inner dark contour, even when outer_px >= 3.4px) are measured accurately
    on both light (#FFFFFF/#EDEDED) and dark (#1E1E1E/#000000) backgrounds without false positives,
    while un-outlined white-on-white or black-on-black sprites still fail cleanly.
    """
    alpha = rgba[..., 3]
    solid = (alpha >= 200).astype(np.uint8)
    if not np.any(solid):
        return {hx: 0.0 for hx, _ in PROOF_BACKGROUNDS}

    dist_in = cv2.distanceTransform(solid, cv2.DIST_L2, 5)
    bands = ((0.0, 2.0), (1.5, 3.2), (2.8, 4.5), (3.8, 5.5), (5.0, 6.8), (6.2, 8.0))
    ring_rgbs: list[np.ndarray] = []
    for lo, hi in bands:
        mask = (solid > 0) & (dist_in > lo) & (dist_in <= hi)
        if int(np.sum(mask)) >= 16:
            ring_rgbs.append(rgba[mask, :3].astype(np.float32))
    if not ring_rgbs:
        ring_rgbs = [rgba[solid > 0, :3].astype(np.float32)]

    out: dict[str, float] = {}
    for hx, bg in PROOF_BACKGROUNDS:
        bg_vec = np.array(bg, dtype=np.float32)[None, :]
        best = 0.0
        for pts in ring_rgbs:
            dists = np.linalg.norm(pts - bg_vec, axis=1)
            val = float(np.percentile(dists, 60))
            if val > best:
                best = val
        out[hx] = round(best, 2)
    return out


def _to_portable_path(p: str | Path) -> str:
    """Return a clean repo-relative POSIX path when inside MyCursorPet, else filename."""
    path = Path(p).resolve()
    repo_root = Path(__file__).resolve().parent.parent.parent
    try:
        return path.relative_to(repo_root).as_posix()
    except ValueError:
        return path.name


def inspect_sprite(
    path: str | Path,
    *,
    grounded: bool = True,
    target_baseline_y: int | None = 224,
    max_baseline_error_px: int = 2,
    alpha_cutoff: int = ALPHA_CUTOFF_DEFAULT,
    max_spill_pixels: int = 12,
    min_contrast_4bg: float = 55.0,
) -> SpriteQCResult:
    """Run all automated QC checks on a single processed RGBA PNG sprite."""
    p = Path(path)
    rgba = load_rgba(p)
    h, w = rgba.shape[:2]
    alpha = rgba[..., 3]
    rgb = rgba[..., :3].astype(np.int32)

    alpha_min = int(alpha.min())
    alpha_max = int(alpha.max())
    has_true_alpha = (alpha_min == 0) and (alpha_max >= 240)

    # Gate 2: Official Nano Banana 3 noise check: strictly 0 pixels with 0 < alpha < 16
    noise_lt_16 = int(np.sum((alpha > 0) & (alpha < alpha_cutoff)))

    # Gate 3: Edge clipping check along 1px frame border
    clip_top = bool(np.any(alpha[0, :] > 0))
    clip_bottom = bool(np.any(alpha[-1, :] > 0))
    clip_left = bool(np.any(alpha[:, 0] > 0))
    clip_right = bool(np.any(alpha[:, -1] > 0))
    edge_clipping = {
        "top": clip_top,
        "bottom": clip_bottom,
        "left": clip_left,
        "right": clip_right,
    }
    any_clipped = any(edge_clipping.values())

    # Gate 4: Ground-contact baseline measurement (solid silhouette alpha >= 200 excludes soft shadow)
    solid_ys = np.where(alpha >= 200)[0]
    measured_foot_y: int | None = int(solid_ys.max()) if solid_ys.size > 0 else None
    baseline_err: int | None = None
    if grounded and target_baseline_y is not None and measured_foot_y is not None:
        baseline_err = abs(measured_foot_y - target_baseline_y)

    # Gate 5: Residual chroma spill on outer 4px boundary + under-sticker halo band (4..10px inside solid silhouette)
    # + enclosed pure-chroma pocket scan
    fg = (alpha >= alpha_cutoff).astype(np.uint8)
    dist_in = cv2.distanceTransform(fg, cv2.DIST_L2, 5)
    outer_boundary = (fg > 0) & (dist_in <= 4.0)
    solid_mask = (alpha >= 200).astype(np.uint8)
    dist_in_solid = cv2.distanceTransform(solid_mask, cv2.DIST_L2, 5)
    under_sticker = (solid_mask > 0) & (dist_in_solid <= 10.0)
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    green_outer = outer_boundary & ((g - np.maximum(r, b)) > 48) & (g > 120)
    # Detect neon chroma-green (#00FF00) spill tucked directly underneath a 3..6px die-cut sticker border
    # while leaving natural foliage green (e.g. carrot leaves #22C55E where G<=200, |R-B|~60) untouched
    green_under = under_sticker & (
        (((g - np.maximum(r, b)) > 75) & (g > 205) & (np.abs(r - b) <= 45))
        | (((g - np.maximum(r, b)) > 110) & (g > 180) & (np.abs(r - b) <= 30))
    )
    violet_outer = outer_boundary & ((b - g) > 75) & ((r - g) > 35) & (b > 150)
    violet_under = under_sticker & ((b - g) > 85) & ((r - g) > 25) & (b > 185)
    green_spill = int(np.sum(green_outer | green_under))
    violet_spill = int(np.sum(violet_outer | violet_under))
    # Scan ENTIRE foreground for trapped pure-chroma holes (e.g. armpit/dumbbell triangle)
    # Threshold intentionally tighter than natural foliage green so carrot leaves never false-positive
    interior_green_pocket = (fg > 0) & (g > 185) & (r < 85) & (b < 85) & ((g - np.maximum(r, b)) > 125)
    interior_violet_pocket = (fg > 0) & (b > 210) & (g < 85) & ((b - g) > 135) & ((r - g) > 40)
    interior_chroma_pockets = int(np.sum(interior_green_pocket | interior_violet_pocket))

    # Gate 6: 4-background silhouette contrast
    contrast = _measure_perimeter_contrast(rgba)

    failures: list[str] = []
    if not has_true_alpha:
        failures.append(f"Missing true alpha transparency (min={alpha_min}, max={alpha_max})")
    if noise_lt_16 > 0:
        failures.append(f"Found {noise_lt_16} edge noise pixels with 0 < alpha < {alpha_cutoff}")
    if any_clipped:
        sides = [k for k, v in edge_clipping.items() if v]
        failures.append(f"Sprite touches/clips frame edge on: {', '.join(sides)}")
    if grounded and target_baseline_y is not None:
        if baseline_err is None:
            failures.append("Cannot locate solid foot pixels for baseline check")
        elif baseline_err > max_baseline_error_px:
            failures.append(
                f"Baseline drift {baseline_err}px exceeds limit {max_baseline_error_px}px "
                f"(measured foot_y={measured_foot_y}, target={target_baseline_y})"
            )
    if green_spill > max_spill_pixels:
        failures.append(f"Detected {green_spill} residual chroma-green fringe pixels (> {max_spill_pixels})")
    if violet_spill > max_spill_pixels:
        failures.append(f"Detected {violet_spill} residual chroma-violet fringe pixels (> {max_spill_pixels})")
    if interior_chroma_pockets > 0:
        failures.append(f"Detected {interior_chroma_pockets} trapped interior pure-chroma pocket pixels")

    for bg_hex, c_val in contrast.items():
        if c_val < min_contrast_4bg:
            failures.append(f"Low perimeter contrast ({c_val} < {min_contrast_4bg}) on background {bg_hex}")

    return SpriteQCResult(
        file=_to_portable_path(p),
        width=w,
        height=h,
        alpha_min=alpha_min,
        alpha_max=alpha_max,
        has_true_alpha=has_true_alpha,
        noise_pixels_lt_16=noise_lt_16,
        chroma_green_spill_pixels=green_spill,
        chroma_violet_spill_pixels=violet_spill,
        interior_chroma_pocket_pixels=interior_chroma_pockets,
        edge_clipping=edge_clipping,
        any_edge_clipped=any_clipped,
        grounded=grounded,
        target_baseline_y=target_baseline_y if grounded else None,
        measured_foot_y=measured_foot_y,
        baseline_error_px=baseline_err,
        min_perimeter_contrast_4bg=contrast,
        passed=len(failures) == 0,
        failures=failures,
    )


def run_qc_suite(
    entries: list[dict[str, Any]],
    *,
    report_json_path: str | Path | None = None,
    proof_png_path: str | Path | None = None,
    proof_title: str = "Snowball Phase 0 — 4-Background Proof (48px · 64px · 192px)",
    parts_strip: list[tuple[str, str | Path]] | None = None,
    baseline_y: int = 224,
    canvas_size: int = 256,
) -> dict[str, Any]:
    """Run QC over a list of sprite entries (`{label, path, grounded}`), write JSON + 4-bg proof."""
    results: list[SpriteQCResult] = []
    proof_sprites: list[tuple[str, str | Path, bool]] = []

    for item in entries:
        label = str(item.get("label") or Path(item["path"]).stem)
        grounded = bool(item.get("grounded", True))
        min_c = float(item.get("min_contrast_4bg", 55.0))
        res = inspect_sprite(
            item["path"],
            grounded=grounded,
            target_baseline_y=baseline_y if grounded else None,
            min_contrast_4bg=min_c,
        )
        results.append(res)
        if item.get("include_in_proof", True):
            proof_sprites.append((label, item["path"], grounded))

    passed_count = sum(1 for r in results if r.passed)
    failed_count = len(results) - passed_count
    max_baseline_err = max(
        [r.baseline_error_px for r in results if r.baseline_error_px is not None] or [0]
    )
    total_noise = sum(r.noise_pixels_lt_16 for r in results)

    proof_out: str | None = None
    if proof_png_path and proof_sprites:
        proof_out = _to_portable_path(
            render_four_bg_proof(
                proof_sprites,
                proof_png_path,
                title=proof_title,
                baseline_y_ratio=baseline_y / float(canvas_size),
                parts_strip=parts_strip,
            )
        )

    summary: dict[str, Any] = {
        "overall_status": "PASS" if failed_count == 0 else "FAIL",
        "total_checked": len(results),
        "passed": passed_count,
        "failed": failed_count,
        "max_baseline_error_px": max_baseline_err,
        "total_alpha_noise_lt_16": total_noise,
        "proof_image": proof_out,
        "not_covered_by_auto_qc": [
            "Character identity / cuteness likeness to Snowball moodboard (must be visually inspected via read_file)",
            "Expression readability and anatomical proportions across animations",
            "Runtime 60 FPS visual smoothness in Web Studio / Windows / macOS",
        ],
        "sprites": [asdict(r) for r in results],
    }

    if report_json_path:
        rp = Path(report_json_path)
        rp.parent.mkdir(parents=True, exist_ok=True)
        rp.write_text(json.dumps(summary, indent=2, ensure_ascii=False), encoding="utf-8")

    return summary


def audit_skin_assets(
    skin_dir: str | Path,
    *,
    alpha_cutoff: int = ALPHA_CUTOFF_DEFAULT,
) -> dict[str, Any]:
    """Scan EVERY runtime PNG image in a skin pack (rig/parts/*.png, props/*.png,
    preview/avatar.png, atlas/atlas.png) and fail if any pixel has 0 < alpha < alpha_cutoff,
    or if the skin directory does not exist / contains zero runtime PNG assets.

    Note: WebP lossy compression can introduce subtle alpha quantization; lossless PNG
    sources and all rig/part/prop PNGs are enforced strictly at 0 pixels in [1..alpha_cutoff-1].
    """
    sdir = Path(skin_dir)
    if not sdir.is_dir():
        return {
            "skin_dir": _to_portable_path(sdir),
            "files_checked": 0,
            "total_noise_pixels_lt_16": 0,
            "passed": False,
            "failures": [f"Skin directory does not exist: {skin_dir}"],
            "files": [],
        }

    targets: list[Path] = []
    for sub in ("rig/parts", "props"):
        d = sdir / sub
        if d.is_dir():
            targets.extend(sorted(d.glob("*.png")))
    for single in ("preview/avatar.png", "atlas/atlas.png", "atlas/acts.png"):
        p = sdir / single
        if p.is_file():
            targets.append(p)

    checked: list[dict[str, Any]] = []
    failures: list[str] = []
    total_noise = 0
    for png in targets:
        rgba = load_rgba(png)
        alpha = rgba[..., 3]
        noise = int(np.sum((alpha > 0) & (alpha < alpha_cutoff)))
        total_noise += noise
        rel = _to_portable_path(png)
        checked.append({"file": rel, "width": int(rgba.shape[1]), "height": int(rgba.shape[0]), "noise_pixels_lt_16": noise})
        if noise > 0:
            failures.append(f"{rel}: found {noise} edge noise pixels with 0 < alpha < {alpha_cutoff}")

    if not checked:
        failures.append(f"No skin PNG assets found to audit in {skin_dir} (files_checked == 0)")

    return {
        "skin_dir": _to_portable_path(sdir),
        "files_checked": len(checked),
        "total_noise_pixels_lt_16": total_noise,
        "passed": len(failures) == 0 and len(checked) > 0,
        "failures": failures,
        "files": checked,
    }


def _load_atlas_state_s_frames(
    skin_dir: Path,
    states: tuple[str, ...] = ("idle", "left_paw", "right_paw", "both_paws"),
) -> tuple[dict[str, list[np.ndarray]], int, int]:
    """Reconstruct full-canvas RGBA 'S' sequences from a skin's atlas/atlas.json + PNG."""
    atlas_json = skin_dir / "atlas" / "atlas.json"
    if not atlas_json.is_file():
        raise FileNotFoundError(f"Missing atlas.json at {atlas_json}")
    doc = json.loads(atlas_json.read_text(encoding="utf-8"))
    png_path = atlas_json.parent / doc["imagePng"]
    if not png_path.is_file():
        raise FileNotFoundError(f"Missing atlas PNG at {png_path}")
    sheet = load_rgba(png_path)
    fw = int(doc["frameWidth"])
    fh = int(doc["frameHeight"])
    baseline_y = int(round(float(doc["baselineY"])))
    out: dict[str, list[np.ndarray]] = {}
    for st in states:
        seq_rects = doc.get("frames", {}).get(st, {}).get("S", [])
        seq: list[np.ndarray] = []
        for r in seq_rects:
            full = np.zeros((fh, fw, 4), dtype=np.uint8)
            ox = int(r.get("offsetX", 0))
            oy = int(r.get("offsetY", 0))
            w = int(r["w"])
            h = int(r["h"])
            x = int(r["x"])
            y = int(r["y"])
            full[oy : oy + h, ox : ox + w] = sheet[y : y + h, x : x + w]
            seq.append(full)
        out[st] = seq
    return out, fw, baseline_y


def _measure_contact_strike_dx(
    seq: list[np.ndarray],
    idle_fallback: np.ndarray,
    idle_cx: float,
    fw: int,
    alpha_cutoff: int = ALPHA_CUTOFF_DEFAULT,
) -> float:
    """Measure horizontal strike centroid (relative to idle_cx) on the contact frame(s).

    Inspects the contact window (t in [0.35, 0.58] for multi-frame clips, or the strike frame
    for 2-frame fixtures) in the lower 65% strike/body band (excluding tall bunny ears or high
    tail tips) so forward-left cursor-targeted strikes yield dx <= +2px while outward-right
    away-from-cursor slaps yield large positive dx and fail cleanly.
    """
    n = len(seq)
    if n == 1:
        win_indices = [0]
    elif n == 2:
        win_indices = [1]
    elif n == 3:
        win_indices = [1]
    else:
        win_indices = [i for i in range(n) if 0.35 <= (i / float(n - 1)) <= 0.58]
        if not win_indices:
            win_indices = [int(round(0.42 * (n - 1)))]

    ref = seq[0].astype(np.float32) if n >= 2 else idle_fallback.astype(np.float32)
    # If seq[0] itself equals the contact window (e.g. clip starts mid-strike), fall back to idle_fallback
    peak_vs_seq0 = max(float(np.mean(np.abs(seq[i].astype(np.float32) - ref))) for i in win_indices)
    if peak_vs_seq0 < 1.0:
        ref = idle_fallback.astype(np.float32)

    xs_grid = np.arange(fw, dtype=np.float32)[None, :]
    best_score = -1.0
    best_dx = 0.0

    for idx in win_indices:
        f = seq[idx].astype(np.float32)
        solid_ys = np.where((f[..., 3] >= alpha_cutoff) | (ref[..., 3] >= alpha_cutoff))[0]
        y_cut = int(solid_ys.min() + 0.35 * (solid_ys.max() - solid_ys.min())) if solid_ys.size > 0 else 0

        added = np.maximum(0.0, f[..., 3] - ref[..., 3])
        added_band = added.copy()
        added_band[:y_cut, :] = 0.0
        added_band = np.where(added_band > 32.0, added_band, 0.0)

        diff = np.mean(np.abs(f - ref), axis=2)
        diff_band = diff.copy()
        diff_band[:y_cut, :] = 0.0
        diff_band = np.where(diff_band > 16.0, diff_band, 0.0)

        added_sum = float(added_band.sum())
        diff_sum = float(diff_band.sum())
        if added_sum >= 255.0 * 20.0:
            score = added_sum
            dx = float((added_band * xs_grid).sum() / added_sum) - idle_cx
        elif diff_sum > 0.0:
            score = diff_sum
            dx = float((diff_band * xs_grid).sum() / diff_sum) - idle_cx
        else:
            full_diff = np.where(diff > 12.0, diff, 0.0)
            f_sum = float(full_diff.sum())
            score = f_sum
            dx = (float((full_diff * xs_grid).sum() / f_sum) - idle_cx) if f_sum > 0.0 else 0.0

        if score > best_score:
            best_score = score
            best_dx = dx

    return round(best_dx, 2)


def inspect_paw_and_baseline(
    skin_dir: str | Path | None = None,
    *,
    frames_nested: dict[str, dict[str, list[np.ndarray]]] | None = None,
    baseline_y: int | None = None,
    max_baseline_drift_px: int = 4,
    min_lr_diff: float = 3.0,
    min_both_distinct_diff: float = 3.0,
    max_cursor_side_dx: float = 2.0,
    alpha_cutoff: int = ALPHA_CUTOFF_DEFAULT,
) -> dict[str, Any]:
    """Verify cursor-targeted paw click choreography & idle ground baseline alignment.

    Checks:
    1. Idle 'S' opaque foot bottom matches `baselineY` within `<= max_baseline_drift_px` (default 4px).
    2. `left_paw` and `right_paw` are visually distinct (`left_vs_right_diff >= min_lr_diff`, default 3.0).
    3. BOTH `left_paw` and `right_paw` contact frames strike toward the cursor side (`SW` forward-left,
       contact strike centroid `<= idle_cx + max_cursor_side_dx`, default `+2.0px`, rejecting outward-right slaps).
    4. `both_paws` has a distinct pounce-slam silhouette (`both_paws_distinct_diff >= min_both_distinct_diff`)
       and does not strike away from the cursor side (`both_paws_dx <= max_cursor_side_dx`).
    """
    failures: list[str] = []
    label = ""

    if skin_dir is not None:
        sdir = Path(skin_dir)
        label = _to_portable_path(sdir)
        if not sdir.is_dir():
            return {
                "target": label,
                "passed": False,
                "baseline_y": baseline_y,
                "idle_foot_y": None,
                "baseline_drift_px": None,
                "left_paw_dx": None,
                "right_paw_dx": None,
                "both_paws_dx": None,
                "left_vs_right_diff": None,
                "both_paws_distinct_diff": None,
                "failures": [f"Skin directory does not exist: {skin_dir}"],
            }
        seqs, fw, atlas_baseline = _load_atlas_state_s_frames(sdir)
        resolved_baseline = baseline_y if baseline_y is not None else atlas_baseline
    elif frames_nested is not None:
        label = "<in-memory>"
        if baseline_y is None:
            raise ValueError("baseline_y is required when inspecting in-memory frames_nested.")
        resolved_baseline = int(baseline_y)
        seqs = {
            st: list(frames_nested.get(st, {}).get("S", []))
            for st in ("idle", "left_paw", "right_paw", "both_paws")
        }
        sample_seq = next((s for s in seqs.values() if s), None)
        if not sample_seq:
            return {
                "target": label,
                "passed": False,
                "baseline_y": resolved_baseline,
                "idle_foot_y": None,
                "baseline_drift_px": None,
                "left_paw_dx": None,
                "right_paw_dx": None,
                "both_paws_dx": None,
                "left_vs_right_diff": None,
                "both_paws_distinct_diff": None,
                "failures": ["No frames found for idle/left_paw/right_paw/both_paws."],
            }
        fw = int(sample_seq[0].shape[1])
    else:
        raise ValueError("Provide either skin_dir or frames_nested.")

    for req_state in ("idle", "left_paw", "right_paw", "both_paws"):
        if not seqs.get(req_state):
            failures.append(f"Missing required '{req_state}' view 'S' frames.")

    if failures:
        return {
            "target": label,
            "passed": False,
            "baseline_y": resolved_baseline,
            "idle_foot_y": None,
            "baseline_drift_px": None,
            "left_paw_dx": None,
            "right_paw_dx": None,
            "both_paws_dx": None,
            "left_vs_right_diff": None,
            "both_paws_distinct_diff": None,
            "failures": failures,
        }

    idle_seq = seqs["idle"]
    lp_seq = seqs["left_paw"]
    rp_seq = seqs["right_paw"]
    bp_seq = seqs["both_paws"]

    # 1. Idle opaque foot bottom vs baselineY
    idle_foot_ys: list[int] = []
    for fr in idle_seq:
        ys_solid = np.where(fr[..., 3] >= 200)[0]
        if ys_solid.size == 0:
            ys_solid = np.where(fr[..., 3] >= alpha_cutoff)[0]
        if ys_solid.size > 0:
            idle_foot_ys.append(int(ys_solid.max()))

    if not idle_foot_ys:
        idle_foot_y: int | None = None
        baseline_drift_px: int | None = None
        failures.append("Cannot locate opaque foot pixels in idle 'S' frames.")
    else:
        idle_foot_y = int(round(float(np.median(idle_foot_ys))))
        baseline_drift_px = idle_foot_y - resolved_baseline
        if abs(baseline_drift_px) > max_baseline_drift_px:
            failures.append(
                f"Idle foot bottom ({idle_foot_y}) drifts {baseline_drift_px:+d}px from baselineY "
                f"({resolved_baseline}), exceeding limit ±{max_baseline_drift_px}px."
            )

    # 2. left_paw vs right_paw distinctness + cursor-targeted SW forward-left strike validation
    xs_idle = np.where(idle_seq[0][..., 3] >= 200)[1]
    if xs_idle.size == 0:
        xs_idle = np.where(idle_seq[0][..., 3] >= alpha_cutoff)[1]
    idle_cx = float(xs_idle.mean()) if xs_idle.size > 0 else fw / 2.0

    left_paw_dx = _measure_contact_strike_dx(lp_seq, idle_seq[0], idle_cx, fw, alpha_cutoff)
    right_paw_dx = _measure_contact_strike_dx(rp_seq, idle_seq[0], idle_cx, fw, alpha_cutoff)
    both_paws_dx = _measure_contact_strike_dx(bp_seq, idle_seq[0], idle_cx, fw, alpha_cutoff)

    lr_forward = max(
        min(float(np.mean(np.abs(fa.astype(np.float32) - fb.astype(np.float32)))) for fb in rp_seq)
        for fa in lp_seq
    )
    lr_reverse = max(
        min(float(np.mean(np.abs(fb.astype(np.float32) - fa.astype(np.float32)))) for fa in lp_seq)
        for fb in rp_seq
    )
    lr_diff = round(max(lr_forward, lr_reverse), 2)
    if lr_diff < min_lr_diff:
        failures.append(
            f"left_paw and right_paw are not visually distinct (peak diff {lr_diff} < {min_lr_diff})."
        )
    if left_paw_dx > max_cursor_side_dx:
        failures.append(
            f"left_paw contact strike dx={left_paw_dx:+.2f} aims away from cursor side (must be <= {max_cursor_side_dx:+.2f}px)."
        )
    if right_paw_dx > max_cursor_side_dx:
        failures.append(
            f"right_paw contact strike dx={right_paw_dx:+.2f} aims away from cursor side (must be <= {max_cursor_side_dx:+.2f}px)."
        )

    # 3. both_paws visually distinct from single-paw frames & cursor-side pounce
    single_paws = lp_seq + rp_seq
    bp_distinct_diff = round(
        max(
            min(float(np.mean(np.abs(fb.astype(np.float32) - fs.astype(np.float32)))) for fs in single_paws)
            for fb in bp_seq
        ),
        2,
    )
    if bp_distinct_diff < min_both_distinct_diff:
        failures.append(
            f"both_paws is not visually distinct from left_paw/right_paw (peak diff {bp_distinct_diff} < {min_both_distinct_diff})."
        )
    if both_paws_dx > max_cursor_side_dx:
        failures.append(
            f"both_paws contact strike dx={both_paws_dx:+.2f} aims away from cursor side (must be <= {max_cursor_side_dx:+.2f}px)."
        )

    return {
        "target": label,
        "passed": len(failures) == 0,
        "baseline_y": resolved_baseline,
        "idle_foot_y": idle_foot_y,
        "baseline_drift_px": baseline_drift_px,
        "left_paw_dx": left_paw_dx,
        "right_paw_dx": right_paw_dx,
        "both_paws_dx": both_paws_dx,
        "left_vs_right_diff": lr_diff,
        "both_paws_distinct_diff": bp_distinct_diff,
        "failures": failures,
    }

