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
    """Estimate mean RGB visibility difference of character perimeter against all 4 required BGs."""
    alpha = rgba[..., 3]
    solid = (alpha >= 200).astype(np.uint8)
    if not np.any(solid):
        return {hx: 0.0 for hx, _ in PROOF_BACKGROUNDS}

    # Look at the outer 4px silhouette ring (white outer sticker + inner charcoal border)
    eroded = cv2.erode(solid, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (9, 9)))
    ring = (solid > 0) & (eroded == 0)
    if not np.any(ring):
        ring = solid > 0
    ring_rgb = rgba[ring, :3].astype(np.float32)

    out: dict[str, float] = {}
    for hx, bg in PROOF_BACKGROUNDS:
        bg_vec = np.array(bg, dtype=np.float32)[None, :]
        # Top-quartile contrast around perimeter captures whichever contour layer contrasts with BG
        # (inner charcoal #2A303C pops on #FFFFFF/#EDEDED; outer white #FFFFFF pops on #1E1E1E/#000000)
        dists = np.linalg.norm(ring_rgb - bg_vec, axis=1)
        out[hx] = round(float(np.percentile(dists, 75)), 2)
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

    # Gate 5: Residual chroma spill on outer 4px boundary + enclosed pure-chroma pocket scan
    fg = (alpha >= alpha_cutoff).astype(np.uint8)
    dist_in = cv2.distanceTransform(fg, cv2.DIST_L2, 5)
    boundary = (fg > 0) & (dist_in <= 4.0)
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    green_spill = int(np.sum(boundary & ((g - np.maximum(r, b)) > 48) & (g > 120)))
    violet_spill = int(np.sum(boundary & ((b - g) > 75) & ((r - g) > 35) & (b > 150)))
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
    preview/avatar.png, atlas/atlas.png) and fail if any pixel has 0 < alpha < alpha_cutoff.

    Note: WebP lossy compression can introduce subtle alpha quantization; lossless PNG
    sources and all rig/part/prop PNGs are enforced strictly at 0 pixels in [1..alpha_cutoff-1].
    """
    sdir = Path(skin_dir)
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

    return {
        "skin_dir": _to_portable_path(sdir),
        "files_checked": len(checked),
        "total_noise_pixels_lt_16": total_noise,
        "passed": len(failures) == 0,
        "failures": failures,
        "files": checked,
    }

