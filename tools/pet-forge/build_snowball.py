"""Build complete, core-spec-validated Snowball skin pack (skins/snowball/).

Combines:
- Phase 0 plates: master_idle.jpg, rage_left_paw.jpg, loading_dumbbell.jpg, carrot_prop.jpg, parts_sheet.jpg
- Batch A plates: dir_side_parts.jpg, dir_back_parts.jpg, expressions_sheet.jpg, hero_sleep_lie.jpg
- Batch B plates (auto-consumed when present): hero_roll_spin.jpg, hero_actions.jpg, hero_loading_loop.jpg

Outputs a 100% `packages/core-spec/validate.mjs --skin skins/snowball` compliant skin pack
with all 17 animations, 5 canonical views (8-dir mirror), 20 canonical bones, 8 expressions,
12 WAV sounds, props, avatar, contact sheet, 4-bg QC proof, and .petpack archive.
"""

from __future__ import annotations

import json
import math
import subprocess
import sys
from pathlib import Path
from typing import Any

import numpy as np
from PIL import Image

_THIS_DIR = Path(__file__).resolve().parent
if str(_THIS_DIR) not in sys.path:
    sys.path.insert(0, str(_THIS_DIR))

from postprocess import (
    ALPHA_CUTOFF_DEFAULT,
    ProcessConfig,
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
from qc_check import audit_skin_assets, inspect_sprite
from skin_builder import (
    CANONICAL_STATES,
    CANONICAL_VIEWS_5,
    MIRROR_MAP,
    compose_rig_frame,
    create_petpack_zip,
    extract_n_parts,
    make_square_avatar,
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

INNER_HEX = "#2A303C"
OUTER_HEX = "#FFFFFF"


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


def _extract_all_raw_assets() -> tuple[dict[str, np.ndarray], dict[str, np.ndarray]]:
    """Extract all modular directional parts, 8 expressions, and hero keyframes."""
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
    # Keep paw_l / paw_r aliases synced cleanly with arm_l / arm_r (removing stale Phase 0 names later if needed)
    for alias, src_key in (("paw_l", "arm_l"), ("paw_r", "arm_r")):
        p = PARTS_DIR / f"{alias}.png"
        if p.exists():
            p.unlink()

    # 2. Side profile parts (W -> mirrored for E)
    side_paths = extract_n_parts(
        RAW_DIR / "dir_side_parts.jpg",
        ["head_w", "ear_w", "body_w", "arm_w"],
        PARTS_DIR,
    )

    # 3. Back view parts (N & NW -> mirrored for NE)
    back_paths = extract_n_parts(
        RAW_DIR / "dir_back_parts.jpg",
        ["head_n", "ear_n_r", "ear_n_l", "body_n"],
        PARTS_DIR,
    )

    # 4. All 8 canonical expression heads (+ neutral & neutral_blink)
    # Verified visually from expressions_sheet.jpg:
    # Row 0: happy_purr, puppy_plead, cheeky, chaotic_rage
    # Row 1: sleepy, surprised, dizzy, neutral_blink
    expr_paths = extract_n_parts(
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
    # expr_neutral is the clean front smiling head from parts_sheet
    save_rgba(load_rgba(front_paths["head"]), PARTS_DIR / "expr_neutral.png")

    parts: dict[str, np.ndarray] = {}
    for p in PARTS_DIR.glob("*.png"):
        parts[p.stem] = load_rgba(p)

    # 5. Hero keyframes (Phase 0 + Batch A + Batch B if present)
    heroes: dict[str, np.ndarray] = {
        "master_idle": _key_raw(RAW_DIR / "master_idle.jpg", "green"),
        "rage_left_paw": _key_raw(RAW_DIR / "rage_left_paw.jpg", "green"),
        "loading_dumbbell": _key_raw(RAW_DIR / "loading_dumbbell.jpg", "green"),
        "carrot_prop": _key_raw(RAW_DIR / "carrot_prop.jpg", "violet"),
    }

    sleep_paths = extract_n_parts(
        RAW_DIR / "hero_sleep_lie.jpg",
        ["lie_down", "sleep", "wake_up", "stretch"],
        HERO_DIR,
        part_canvas=256,
    )
    for k, p in sleep_paths.items():
        heroes[k] = load_rgba(p)

    # Batch B optional plates (when present in raw/)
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

    # 6. Props (carrot.png 256x256 + carrot_icon.png 64x64)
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
            outer_px=3.2,
        ),
    )
    carrot_256 = load_rgba(PROPS_DIR / "carrot.png")
    carrot_64 = resize_rgba_premultiplied(carrot_256, (64, 64))
    carrot_64 = clean_alpha_threshold(carrot_64, alpha_cutoff=ALPHA_CUTOFF_DEFAULT, keep_multi=True)
    save_rgba(carrot_64, PROPS_DIR / "carrot_icon.png")

    # 7. Avatar icon (128x128 square face+ears of Snowball)
    make_square_avatar(heroes["master_idle"], PREVIEW_DIR / "avatar.png", size=128)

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
    """Compose a directional Snowball frame for view in S, SW, W, NW, N."""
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
            "tail": (166, 192 + bob_y * 0.6, 0.32 * squash_x, 0.32 * squash_y, -8 + tail_wag_deg),
            "ear_r": (148, 64 + bob_y, 0.54 * squash_x, 0.54 * squash_y, -6 + ear_lag_deg),
            "ear_l": (104, 60 + bob_y, 0.54 * squash_x, 0.54 * squash_y, 6 + ear_lag_deg * 0.8),
            "body": (126, 182 + bob_y * 0.5, 0.62 * squash_x, 0.62 * squash_y, lean_deg * 0.4),
            "arm_r": (150, 178 + bob_y * 0.7 - paw_lift_y, 0.31, 0.31, -8 - paw_swing_deg),
            "arm_l": (102, 178 + bob_y * 0.7 - paw_lift_y, 0.31, 0.31, 8 + paw_swing_deg),
            "head": (126, 126 + bob_y, 0.68 * squash_x, 0.68 * squash_y, lean_deg * 0.6),
        }
        prop_pose = None
        if prop_rgba is not None:
            crop_p, _ = _tight_crop_rgba(prop_rgba, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
            p_scale = 76.0 / max(crop_p.shape[0], crop_p.shape[1], 1)
            prop_pose = (128, 174 + bob_y * 0.8, p_scale, 22.0)
        return compose_rig_frame(pmap, z, tf, prop_rgba=prop_rgba, prop_pose=prop_pose)

    if view == "SW":
        pmap = {
            "tail": parts["tail"],
            "ear_l": parts["ear_l"],
            "ear_r": parts["ear_r"],
            "body": parts["body"],
            "arm_l": parts["arm_l"],
            "arm_r": parts["arm_r"],
            "head": parts.get(expr_key, parts["head"]),
        }
        z = ["arm_r", "ear_r", "tail", "body", "arm_l", "ear_l", "head"]
        tf = {
            "tail": (172, 192 + bob_y * 0.6, 0.34 * squash_x, 0.34 * squash_y, -12 + tail_wag_deg),
            "ear_r": (144, 62 + bob_y, 0.52 * squash_x, 0.52 * squash_y, -14 + ear_lag_deg),
            "ear_l": (108, 58 + bob_y, 0.54 * squash_x, 0.54 * squash_y, 2 + ear_lag_deg * 0.85),
            "body": (132, 182 + bob_y * 0.5, 0.60 * squash_x, 0.62 * squash_y, 4 + lean_deg * 0.5),
            "arm_r": (108, 178 + bob_y * 0.7 - paw_lift_y, 0.30, 0.30, 14 - paw_swing_deg),
            "arm_l": (138, 180 + bob_y * 0.7 - paw_lift_y, 0.31, 0.31, -6 + paw_swing_deg),
            "head": (118, 125 + bob_y, 0.67 * squash_x, 0.68 * squash_y, 4 + lean_deg * 0.6),
        }
        prop_pose = None
        if prop_rgba is not None:
            crop_p, _ = _tight_crop_rgba(prop_rgba, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
            p_scale = 74.0 / max(crop_p.shape[0], crop_p.shape[1], 1)
            prop_pose = (92, 176 + bob_y * 0.8, p_scale, 28.0)
        return compose_rig_frame(pmap, z, tf, prop_rgba=prop_rgba, prop_pose=prop_pose)

    if view == "W":
        # Pure side profile facing LEFT: ears tucked behind head, stubby paw cleanly at chest front
        pmap = {
            "ear_far": parts["ear_w"],
            "ear_near": parts["ear_w"],
            "body_w": parts["body_w"],
            "head_w": parts["head_w"],
            "arm_w": parts["arm_w"],
        }
        z = ["ear_far", "ear_near", "body_w", "arm_w", "head_w"]
        tf = {
            "ear_far": (144, 62 + bob_y, 0.48 * squash_x, 0.48 * squash_y, -12 + ear_lag_deg),
            "ear_near": (154, 66 + bob_y, 0.50 * squash_x, 0.50 * squash_y, -24 + ear_lag_deg * 1.1),
            "body_w": (136, 178 + bob_y * 0.5, 0.68 * squash_x, 0.68 * squash_y, lean_deg * 0.5),
            "arm_w": (104, 182 + bob_y * 0.7 - paw_lift_y, 0.36, 0.36, 12 + paw_swing_deg),
            "head_w": (116, 124 + bob_y, 0.66 * squash_x, 0.66 * squash_y, lean_deg * 0.5),
        }
        prop_pose = None
        if prop_rgba is not None:
            crop_p, _ = _tight_crop_rgba(prop_rgba, alpha_thresh=ALPHA_CUTOFF_DEFAULT)
            p_scale = 72.0 / max(crop_p.shape[0], crop_p.shape[1], 1)
            prop_pose = (84, 174 + bob_y * 0.8, p_scale, 34.0)
        return compose_rig_frame(pmap, z, tf, prop_rgba=prop_rgba, prop_pose=prop_pose)

    if view == "NW":
        pmap = {
            "head_n": parts["head_n"],
            "body_w": parts["body_w"],
            "ear_n_l": parts["ear_n_l"],
            "ear_n_r": parts["ear_n_r"],
            "tail": parts["tail"],
        }
        z = ["ear_n_l", "ear_n_r", "body_w", "head_n", "tail"]
        tf = {
            "head_n": (118, 124 + bob_y, 0.66 * squash_x, 0.66 * squash_y, 4 + lean_deg * 0.5),
            "ear_n_l": (96, 62 + bob_y, 0.50 * squash_x, 0.50 * squash_y, 6 + ear_lag_deg),
            "ear_n_r": (142, 58 + bob_y, 0.52 * squash_x, 0.52 * squash_y, -8 + ear_lag_deg * 0.9),
            "body_w": (132, 178 + bob_y * 0.5, 0.66 * squash_x, 0.66 * squash_y, lean_deg * 0.4),
            "tail": (172, 190 + bob_y * 0.6, 0.36 * squash_x, 0.36 * squash_y, tail_wag_deg),
        }
        return compose_rig_frame(pmap, z, tf)

    # view == "N" (pure back view: ears tucked smoothly behind crown)
    pmap = {
        "head_n": parts["head_n"],
        "ear_n_l": parts["ear_n_l"],
        "ear_n_r": parts["ear_n_r"],
        "body_n": parts["body_n"],
    }
    z = ["ear_n_l", "ear_n_r", "body_n", "head_n"]
    tf = {
        "head_n": (128, 124 + bob_y, 0.66 * squash_x, 0.66 * squash_y, lean_deg * 0.3),
        "body_n": (128, 178 + bob_y * 0.5, 0.68 * squash_x, 0.68 * squash_y, 0.0),
        "ear_n_l": (98, 62 + bob_y, 0.52 * squash_x, 0.52 * squash_y, 4 + ear_lag_deg),
        "ear_n_r": (148, 58 + bob_y, 0.54 * squash_x, 0.54 * squash_y, -4 - ear_lag_deg * 0.8),
    }
    return compose_rig_frame(pmap, z, tf)


def _bake_all_17_animations(
    parts: dict[str, np.ndarray],
    heroes: dict[str, np.ndarray],
) -> dict[str, dict[str, list[np.ndarray]]]:
    """Bake crisp, baseline-locked 256x256 frames for ALL 17 canonical animations."""
    frames: dict[str, dict[str, list[np.ndarray]]] = {st: {} for st in CANONICAL_STATES}
    carrot = heroes["carrot_prop"]

    # 1. IDLE (4 frames x 5 views): smooth consistent standing breathing (zero body-pose jump!)
    for v in CANONICAL_VIEWS_5:
        seq: list[np.ndarray] = []
        idle_curve = [
            (0.0, 1.00, 1.00, 0.0, "expr_neutral"),
            (-2.0, 0.985, 1.028, 2.5, "expr_neutral"),
            (0.5, 1.018, 0.982, -2.0, "expr_neutral_blink"),
            (-1.0, 0.992, 1.014, 1.5, "expr_neutral"),
        ]
        for bob, sx, sy, ear, ex in idle_curve:
            if v == "S":
                # Keep master_idle consistent standing posture across all 4 idle frames
                seq.append(
                    warp_and_ground_sprite(
                        heroes["master_idle"],
                        scale_x=sx,
                        scale_y=sy,
                        rotate_deg=ear * 0.35,
                        target_h_ratio=0.78,
                    )
                )
            else:
                seq.append(
                    _render_view_pose(
                        parts,
                        v,
                        expr_key=ex,
                        bob_y=bob,
                        squash_x=sx,
                        squash_y=sy,
                        ear_lag_deg=ear,
                        tail_wag_deg=ear * 1.4,
                    )
                )
        frames["idle"][v] = seq

    # 2. WALK (8 frames x 5 views): lively bunny-hop cycle with anticipation & ear follow-through
    walk_curve = [
        (4.0, 1.06, 0.93, 2.0, -6.0, -14.0, 0.0, -8.0),   # crouch anticipation
        (-3.0, 0.96, 1.05, -4.0, -12.0, 10.0, 5.0, 6.0),  # push-off
        (-8.0, 0.94, 1.07, -6.0, -18.0, 18.0, 8.0, 14.0), # mid-hop peak
        (-5.0, 0.97, 1.03, -2.0, -10.0, 12.0, 4.0, 8.0),  # descending
        (5.0, 1.08, 0.91, 3.0, 10.0, -10.0, 0.0, -10.0),  # cushion landing squash
        (1.0, 1.02, 0.98, 1.0, 4.0, -4.0, 1.0, -4.0),     # rebound
        (-3.0, 0.98, 1.03, -3.0, -8.0, 12.0, 4.0, 6.0),   # mini-hop
        (1.0, 1.01, 0.99, 0.0, 2.0, -4.0, 0.0, -2.0),     # settle
    ]
    for v in CANONICAL_VIEWS_5:
        frames["walk"][v] = [
            _render_view_pose(
                parts,
                v,
                expr_key="expr_neutral",
                bob_y=bob,
                squash_x=sx,
                squash_y=sy,
                lean_deg=lean,
                ear_lag_deg=ear,
                paw_swing_deg=paw,
                paw_lift_y=plift,
                tail_wag_deg=twag,
            )
            for (bob, sx, sy, lean, ear, paw, plift, twag) in walk_curve
        ]

    # 3. RUN (6 frames x 5 views): energetic high-speed bunny sprint, ears swept back
    run_curve = [
        (5.0, 1.10, 0.89, 8.0, -18.0, -20.0, 2.0, -14.0),
        (-6.0, 0.92, 1.09, -10.0, -28.0, 24.0, 10.0, 16.0),
        (-10.0, 0.91, 1.10, -12.0, -34.0, 28.0, 12.0, 22.0),
        (-4.0, 0.96, 1.04, -6.0, -22.0, 16.0, 6.0, 12.0),
        (6.0, 1.11, 0.88, 7.0, 8.0, -18.0, 0.0, -16.0),
        (0.0, 1.02, 0.98, 2.0, -8.0, 4.0, 3.0, 0.0),
    ]
    for v in CANONICAL_VIEWS_5:
        frames["run"][v] = [
            _render_view_pose(
                parts,
                v,
                expr_key="expr_cheeky",
                bob_y=bob,
                squash_x=sx,
                squash_y=sy,
                lean_deg=lean,
                ear_lag_deg=ear,
                paw_swing_deg=paw,
                paw_lift_y=plift,
                tail_wag_deg=twag,
            )
            for (bob, sx, sy, lean, ear, paw, plift, twag) in run_curve
        ]

    # 4. DRAG_TOY (6 frames x 5 views): hugging/chasing orange carrot!
    for v in CANONICAL_VIEWS_5:
        if v == "S" and "drag_carrot" in heroes:
            dc = heroes["drag_carrot"]
            frames["drag_toy"][v] = [
                warp_and_ground_sprite(dc, scale_x=sx, scale_y=sy, rotate_deg=rot, target_h_ratio=0.76)
                for (sx, sy, rot) in [
                    (1.03, 0.97, -3.0),
                    (0.97, 1.04, 2.0),
                    (0.95, 1.06, 5.0),
                    (1.04, 0.95, -2.0),
                    (0.98, 1.03, 3.0),
                    (1.00, 1.00, 0.0),
                ]
            ]
        else:
            frames["drag_toy"][v] = [
                _render_view_pose(
                    parts,
                    v,
                    expr_key="expr_cheeky",
                    bob_y=bob,
                    squash_x=sx,
                    squash_y=sy,
                    lean_deg=lean,
                    ear_lag_deg=ear,
                    paw_swing_deg=paw,
                    paw_lift_y=plift,
                    tail_wag_deg=twag,
                    prop_rgba=carrot if v in ("S", "SW", "W") else None,
                )
                for (bob, sx, sy, lean, ear, paw, plift, twag) in run_curve
            ]

    # 5. SIT (4 frames, S): cute puppy-plead sitting squat
    frames["sit"]["S"] = [
        _render_view_pose(
            parts,
            "S",
            expr_key="expr_puppy_plead",
            bob_y=bob,
            squash_x=sx,
            squash_y=sy,
            ear_lag_deg=ear,
            tail_wag_deg=twag,
        )
        for (bob, sx, sy, ear, twag) in [
            (4.0, 1.05, 0.94, 6.0, 0.0),
            (3.0, 1.03, 0.96, 9.0, 4.0),
            (4.5, 1.06, 0.93, 5.0, -4.0),
            (3.5, 1.04, 0.95, 7.0, 2.0),
        ]
    ]

    # 6. LOADING (6 distinct frames, S): Mini pink dumbbell workout loop (0 near-duplicate frames!)
    if all(f"loading_{i}" in heroes for i in range(4)):
        l0, l1, l2, l3 = heroes["loading_0"], heroes["loading_1"], heroes["loading_2"], heroes["loading_3"]
        loading_seq = [
            (l0, 1.06, 0.93, -2.0),                     # 0: low crouch grip
            (l1, 1.00, 1.00, 0.0),                      # 1: mid chest curl
            (heroes["loading_dumbbell"], 0.96, 1.04, 2.0),  # 2: fierce push-up drive
            (l2, 0.94, 1.07, 1.5),                      # 3: high triumphant overhead press
            (l3, 0.99, 1.02, -2.5),                     # 4: chubby puffed-cheeks overhead hold
            (l1, 1.04, 0.96, 1.5),                      # 5: controlled lower back to chest
        ]
    else:
        ld = heroes["loading_dumbbell"]
        loading_seq = [
            (ld, 1.07, 0.92, -3.0),
            (ld, 1.01, 0.99, 0.0),
            (ld, 0.94, 1.07, 2.5),
            (ld, 0.97, 1.04, -2.0),
            (ld, 1.03, 0.97, 1.5),
            (ld, 1.05, 0.95, -1.0),
        ]
    frames["loading"]["S"] = [
        warp_and_ground_sprite(img, scale_x=sx, scale_y=sy, rotate_deg=rot, target_h_ratio=0.78)
        for (img, sx, sy, rot) in loading_seq
    ]

    # 7. LIE_DOWN (4 frames, S): real Nano Banana belly-flop sploot
    ld_hero = heroes["lie_down"]
    frames["lie_down"]["S"] = [
        warp_and_ground_sprite(ld_hero, scale_x=sx, scale_y=sy, rotate_deg=rot, target_h_ratio=0.64, target_w_ratio=0.80)
        for (sx, sy, rot) in [
            (0.96, 1.04, -2.0),
            (1.02, 0.98, 0.0),
            (1.04, 0.96, 1.0),
            (1.01, 0.99, 0.0),
        ]
    ]

    # 8. SLEEP (4 frames, S): real Nano Banana cozy loaf breathing gently
    sl_hero = heroes["sleep"]
    frames["sleep"]["S"] = [
        warp_and_ground_sprite(sl_hero, scale_x=sx, scale_y=sy, target_h_ratio=0.62, target_w_ratio=0.78)
        for (sx, sy) in [(1.00, 1.00), (1.03, 0.97), (1.05, 0.95), (1.02, 0.98)]
    ]

    # 9. WAKE_UP (6 frames, S): sleepy -> startled jump -> land surprised
    wu_hero = heroes["wake_up"]
    frames["wake_up"]["S"] = [
        warp_and_ground_sprite(sl_hero, scale_x=1.06, scale_y=0.92, target_h_ratio=0.62),
        warp_and_ground_sprite(wu_hero, scale_x=0.92, scale_y=1.10, rotate_deg=-4.0, target_h_ratio=0.78),
        warp_and_ground_sprite(wu_hero, scale_x=0.95, scale_y=1.06, rotate_deg=3.0, target_h_ratio=0.78),
        warp_and_ground_sprite(wu_hero, scale_x=1.05, scale_y=0.94, rotate_deg=-2.0, target_h_ratio=0.76),
        _render_view_pose(parts, "S", expr_key="expr_surprised", bob_y=-2.0, squash_x=0.98, squash_y=1.03, ear_lag_deg=-10.0),
        _render_view_pose(parts, "S", expr_key="expr_neutral", bob_y=0.0, squash_x=1.01, squash_y=0.99, ear_lag_deg=2.0),
    ]

    # 10. STRETCH (6 frames, S): anticipate -> big happy bow stretch -> rebound
    st_hero = heroes["stretch"]
    frames["stretch"]["S"] = [
        warp_and_ground_sprite(heroes["master_idle"], scale_x=1.05, scale_y=0.94, target_h_ratio=0.76),
        warp_and_ground_sprite(st_hero, scale_x=0.98, scale_y=1.02, target_h_ratio=0.72, target_w_ratio=0.80),
        warp_and_ground_sprite(st_hero, scale_x=1.05, scale_y=0.95, target_h_ratio=0.72, target_w_ratio=0.82),
        warp_and_ground_sprite(st_hero, scale_x=1.07, scale_y=0.93, rotate_deg=1.5, target_h_ratio=0.72, target_w_ratio=0.82),
        warp_and_ground_sprite(st_hero, scale_x=1.02, scale_y=0.98, target_h_ratio=0.72, target_w_ratio=0.80),
        warp_and_ground_sprite(heroes["master_idle"], scale_x=0.99, scale_y=1.02, target_h_ratio=0.78),
    ]

    # 11. LEFT_PAW (6 frames, S): anticipation -> real Nano Banana karate punch -> impact -> recover
    lp_hero = heroes["rage_left_paw"]
    frames["left_paw"]["S"] = [
        _render_view_pose(parts, "S", expr_key="expr_cheeky", bob_y=3.0, squash_x=1.06, squash_y=0.93, lean_deg=6.0, ear_lag_deg=8.0),
        warp_and_ground_sprite(lp_hero, scale_x=1.04, scale_y=0.96, offset_x=-6.0, rotate_deg=3.0, target_h_ratio=0.72),
        warp_and_ground_sprite(lp_hero, scale_x=1.08, scale_y=0.94, offset_x=-10.0, rotate_deg=5.0, target_h_ratio=0.72),
        warp_and_ground_sprite(lp_hero, scale_x=1.02, scale_y=0.98, offset_x=-5.0, rotate_deg=2.0, target_h_ratio=0.72),
        warp_and_ground_sprite(lp_hero, scale_x=0.99, scale_y=1.01, offset_x=-2.0, target_h_ratio=0.72),
        warp_and_ground_sprite(heroes["master_idle"], scale_x=1.00, scale_y=1.00, target_h_ratio=0.78),
    ]

    # 12. RIGHT_PAW (6 frames, S): real right_paw hero (or clean mirrored karate fallback)
    rp_hero = heroes.get("right_paw")
    use_flip = rp_hero is None
    rp_src = rp_hero if rp_hero is not None else lp_hero
    frames["right_paw"]["S"] = [
        _render_view_pose(parts, "S", expr_key="expr_cheeky", bob_y=3.0, squash_x=1.06, squash_y=0.93, lean_deg=-6.0, ear_lag_deg=-8.0),
        warp_and_ground_sprite(rp_src, flip_x=use_flip, scale_x=1.04, scale_y=0.96, offset_x=6.0, rotate_deg=-3.0, target_h_ratio=0.73),
        warp_and_ground_sprite(rp_src, flip_x=use_flip, scale_x=1.08, scale_y=0.94, offset_x=10.0, rotate_deg=-5.0, target_h_ratio=0.73),
        warp_and_ground_sprite(rp_src, flip_x=use_flip, scale_x=1.02, scale_y=0.98, offset_x=5.0, rotate_deg=-2.0, target_h_ratio=0.73),
        warp_and_ground_sprite(rp_src, flip_x=use_flip, scale_x=0.99, scale_y=1.01, offset_x=2.0, target_h_ratio=0.73),
        warp_and_ground_sprite(heroes["master_idle"], scale_x=1.00, scale_y=1.00, target_h_ratio=0.78),
    ]

    # 13. BOTH_PAWS (6 frames, S): boss bunny double karate slam!
    bp_hero = heroes.get("both_paws", lp_hero)
    frames["both_paws"]["S"] = [
        _render_view_pose(parts, "S", expr_key="expr_chaotic_rage", bob_y=6.0, squash_x=1.10, squash_y=0.88, ear_lag_deg=-12.0),
        warp_and_ground_sprite(bp_hero, scale_x=0.93, scale_y=1.09, rotate_deg=-4.0, target_h_ratio=0.78),
        warp_and_ground_sprite(bp_hero, scale_x=1.08, scale_y=0.92, rotate_deg=2.0, target_h_ratio=0.76),
        warp_and_ground_sprite(bp_hero, scale_x=1.11, scale_y=0.90, rotate_deg=-1.0, target_h_ratio=0.76),
        warp_and_ground_sprite(bp_hero, scale_x=1.03, scale_y=0.97, target_h_ratio=0.76),
        warp_and_ground_sprite(heroes["master_idle"], scale_x=1.00, scale_y=1.00, target_h_ratio=0.78),
    ]

    # 14. ROLL (8 frames, S): true 360-degree rolling Snowball sphere!
    roll_base = heroes.get("roll_0", heroes["sleep"])
    roll_alt = heroes.get("roll_90", roll_base)
    frames["roll"]["S"] = [
        warp_and_ground_sprite(
            roll_base if i % 2 == 0 else roll_alt,
            scale_x=1.04 if i % 2 == 0 else 0.97,
            scale_y=0.96 if i % 2 == 0 else 1.03,
            rotate_deg=-(i * 45.0),
            target_h_ratio=0.62,
            target_w_ratio=0.64,
        )
        for i in range(8)
    ]

    # 15. VOICE (6 frames, S): cohesive expressive shout — NO abrupt emotion flip!
    vo_hero = heroes.get("voice_shout", lp_hero)
    frames["voice"]["S"] = [
        warp_and_ground_sprite(vo_hero, scale_x=1.08, scale_y=0.90, rotate_deg=-4.0, target_h_ratio=0.77),
        warp_and_ground_sprite(vo_hero, scale_x=0.93, scale_y=1.09, rotate_deg=-3.5, target_h_ratio=0.79),
        warp_and_ground_sprite(vo_hero, scale_x=1.05, scale_y=1.02, rotate_deg=3.5, target_h_ratio=0.79),
        warp_and_ground_sprite(vo_hero, scale_x=0.95, scale_y=1.07, rotate_deg=-2.5, target_h_ratio=0.79),
        warp_and_ground_sprite(vo_hero, scale_x=1.03, scale_y=0.97, rotate_deg=1.5, target_h_ratio=0.78),
        warp_and_ground_sprite(vo_hero, scale_x=1.00, scale_y=1.00, rotate_deg=0.0, target_h_ratio=0.78),
    ]

    # 16. PURR_TURN (8 frames, S): genuine 360-degree happy turnaround (S -> SW -> W -> NW -> N -> NE -> E -> SE)!
    # Matches sample1.mp4 Purr-and-turn grace while flashing happy_purr smiling cheeks!
    def _flip_h(arr: np.ndarray) -> np.ndarray:
        return np.ascontiguousarray(arr[:, ::-1, :])

    frames["purr_turn"]["S"] = [
        _render_view_pose(parts, "S", expr_key="expr_happy_purr", bob_y=1.5, squash_x=1.04, squash_y=0.96, lean_deg=-5.0, ear_lag_deg=8.0, paw_swing_deg=14.0, tail_wag_deg=14.0),
        _render_view_pose(parts, "SW", expr_key="expr_happy_purr", bob_y=-2.5, squash_x=0.97, squash_y=1.04, lean_deg=-4.0, ear_lag_deg=-10.0, paw_swing_deg=12.0, paw_lift_y=4.0, tail_wag_deg=-12.0),
        _render_view_pose(parts, "W", expr_key="expr_happy_purr", bob_y=-4.0, squash_x=0.96, squash_y=1.05, lean_deg=-3.0, ear_lag_deg=-14.0, paw_swing_deg=16.0, paw_lift_y=5.0, tail_wag_deg=16.0),
        _render_view_pose(parts, "NW", expr_key="expr_happy_purr", bob_y=-2.0, squash_x=0.98, squash_y=1.03, lean_deg=0.0, ear_lag_deg=-10.0, tail_wag_deg=-14.0),
        _render_view_pose(parts, "N", expr_key="expr_happy_purr", bob_y=-3.0, squash_x=0.97, squash_y=1.04, lean_deg=0.0, ear_lag_deg=8.0, tail_wag_deg=18.0),
        _flip_h(_render_view_pose(parts, "NW", expr_key="expr_happy_purr", bob_y=-2.0, squash_x=0.98, squash_y=1.03, lean_deg=0.0, ear_lag_deg=-10.0, tail_wag_deg=-14.0)),
        _flip_h(_render_view_pose(parts, "W", expr_key="expr_happy_purr", bob_y=-3.5, squash_x=0.96, squash_y=1.05, lean_deg=-3.0, ear_lag_deg=-14.0, paw_swing_deg=16.0, paw_lift_y=5.0, tail_wag_deg=16.0)),
        _flip_h(_render_view_pose(parts, "SW", expr_key="expr_happy_purr", bob_y=1.0, squash_x=1.03, squash_y=0.97, lean_deg=4.0, ear_lag_deg=8.0, paw_swing_deg=-10.0, tail_wag_deg=-10.0)),
    ]

    # 17. SPIN_FALL (8 frames, S): dizzy spinning whirlwind -> flat dizzy splat!
    sp_dizzy = heroes.get("spin_dizzy")
    sp_flat = heroes.get("spin_fall_flat")
    if sp_dizzy is not None and sp_flat is not None:
        frames["spin_fall"]["S"] = [
            warp_and_ground_sprite(sp_dizzy, scale_x=0.96, scale_y=1.05, rotate_deg=-10.0, target_h_ratio=0.76),
            warp_and_ground_sprite(sp_dizzy, flip_x=True, scale_x=0.94, scale_y=1.06, rotate_deg=12.0, target_h_ratio=0.76),
            warp_and_ground_sprite(sp_dizzy, scale_x=0.95, scale_y=1.05, rotate_deg=-14.0, target_h_ratio=0.76),
            warp_and_ground_sprite(sp_dizzy, flip_x=True, scale_x=1.02, scale_y=0.98, rotate_deg=16.0, target_h_ratio=0.74),
            warp_and_ground_sprite(sp_flat, scale_x=1.12, scale_y=0.86, rotate_deg=-3.0, target_h_ratio=0.62, target_w_ratio=0.82),
            warp_and_ground_sprite(sp_flat, scale_x=1.04, scale_y=0.96, rotate_deg=2.0, target_h_ratio=0.62, target_w_ratio=0.80),
            warp_and_ground_sprite(sp_flat, scale_x=1.02, scale_y=0.98, rotate_deg=-1.0, target_h_ratio=0.62, target_w_ratio=0.80),
            warp_and_ground_sprite(sp_flat, scale_x=1.00, scale_y=1.00, target_h_ratio=0.62, target_w_ratio=0.80),
        ]
    else:
        frames["spin_fall"]["S"] = [
            _render_view_pose(parts, "S", expr_key="expr_dizzy", bob_y=-3, squash_x=0.95, squash_y=1.05, lean_deg=-14, ear_lag_deg=-20),
            _render_view_pose(parts, "W", expr_key="expr_dizzy", bob_y=-4, squash_x=0.94, squash_y=1.06, lean_deg=10, ear_lag_deg=20),
            _render_view_pose(parts, "N", expr_key="expr_dizzy", bob_y=-3, squash_x=0.96, squash_y=1.04, lean_deg=-10, ear_lag_deg=-18),
            _render_view_pose(parts, "SW", expr_key="expr_dizzy", bob_y=2, squash_x=1.04, squash_y=0.95, lean_deg=14, ear_lag_deg=18),
            warp_and_ground_sprite(heroes["lie_down"], scale_x=1.10, scale_y=0.88, rotate_deg=-4.0, target_h_ratio=0.64),
            warp_and_ground_sprite(heroes["lie_down"], scale_x=1.03, scale_y=0.97, rotate_deg=2.0, target_h_ratio=0.64),
            warp_and_ground_sprite(heroes["lie_down"], scale_x=1.01, scale_y=0.99, target_h_ratio=0.64),
            warp_and_ground_sprite(heroes["lie_down"], scale_x=1.00, scale_y=1.00, target_h_ratio=0.64),
        ]

    return frames


def _build_rig_json() -> dict[str, Any]:
    """Build 100% rig.schema.json-compliant 20-bone Snowball 2.5D rig."""
    bones = [
        {"id": "root", "parent": None, "x": 128, "y": 224, "length": 0, "rotationDeg": 0, "scaleX": 1, "scaleY": 1, "colorHex": "#F5B731"},
        {"id": "pelvis", "parent": "root", "x": 0, "y": -26, "length": 18, "rotationDeg": -90, "scaleX": 1, "scaleY": 1, "colorHex": "#F5B731"},
        {"id": "spine", "parent": "pelvis", "x": 0, "y": -20, "length": 22, "rotationDeg": -90, "scaleX": 1, "scaleY": 1, "colorHex": "#F5B731"},
        {"id": "chest", "parent": "spine", "x": 0, "y": -18, "length": 16, "rotationDeg": -90, "scaleX": 1, "scaleY": 1, "colorHex": "#F5B731"},
        {"id": "neck", "parent": "chest", "x": 0, "y": -12, "length": 12, "rotationDeg": -90, "scaleX": 1, "scaleY": 1, "colorHex": "#F5B731"},
        {"id": "head", "parent": "neck", "x": 0, "y": -18, "length": 36, "rotationDeg": -90, "scaleX": 1, "scaleY": 1, "colorHex": "#F5B731"},
        {"id": "ear_l_base", "parent": "head", "x": -16, "y": -32, "length": 34, "rotationDeg": -104, "scaleX": 1, "scaleY": 1, "colorHex": "#38BDF8"},
        {"id": "ear_l_tip", "parent": "ear_l_base", "x": -8, "y": -32, "length": 28, "rotationDeg": -98, "scaleX": 1, "scaleY": 1, "colorHex": "#38BDF8"},
        {"id": "ear_r_base", "parent": "head", "x": 16, "y": -32, "length": 34, "rotationDeg": -74, "scaleX": 1, "scaleY": 1, "colorHex": "#F472B6"},
        {"id": "ear_r_tip", "parent": "ear_r_base", "x": 10, "y": -30, "length": 26, "rotationDeg": -42, "scaleX": 1, "scaleY": 1, "colorHex": "#F472B6"},
        {"id": "arm_l_shoulder", "parent": "chest", "x": -22, "y": 4, "length": 16, "rotationDeg": 125, "scaleX": 1, "scaleY": 1, "colorHex": "#4ADE80"},
        {"id": "arm_l_paw", "parent": "arm_l_shoulder", "x": -6, "y": 14, "length": 14, "rotationDeg": 100, "scaleX": 1, "scaleY": 1, "colorHex": "#4ADE80"},
        {"id": "arm_r_shoulder", "parent": "chest", "x": 22, "y": 4, "length": 16, "rotationDeg": 55, "scaleX": 1, "scaleY": 1, "colorHex": "#4ADE80"},
        {"id": "arm_r_paw", "parent": "arm_r_shoulder", "x": 6, "y": 14, "length": 14, "rotationDeg": 80, "scaleX": 1, "scaleY": 1, "colorHex": "#4ADE80"},
        {"id": "leg_l_hip", "parent": "pelvis", "x": -18, "y": 8, "length": 14, "rotationDeg": 115, "scaleX": 1, "scaleY": 1, "colorHex": "#FB923C"},
        {"id": "leg_l_foot", "parent": "leg_l_hip", "x": -6, "y": 14, "length": 12, "rotationDeg": 180, "scaleX": 1, "scaleY": 1, "colorHex": "#FB923C"},
        {"id": "leg_r_hip", "parent": "pelvis", "x": 18, "y": 8, "length": 14, "rotationDeg": 65, "scaleX": 1, "scaleY": 1, "colorHex": "#FB923C"},
        {"id": "leg_r_foot", "parent": "leg_r_hip", "x": 6, "y": 14, "length": 12, "rotationDeg": 0, "scaleX": 1, "scaleY": 1, "colorHex": "#FB923C"},
        {"id": "tail_base", "parent": "pelvis", "x": 28, "y": 2, "length": 14, "rotationDeg": -20, "scaleX": 1, "scaleY": 1, "colorHex": "#A78BFA"},
        {"id": "tail_tip", "parent": "tail_base", "x": 12, "y": -6, "length": 12, "rotationDeg": -12, "scaleX": 1, "scaleY": 1, "colorHex": "#A78BFA"},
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
            "width": 56,
            "height": 56,
            "pivotX": 0.35,
            "pivotY": 0.55,
            "offsetX": 4,
            "offsetY": 0,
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
            "width": 118,
            "height": 112,
            "pivotX": 0.5,
            "pivotY": 0.72,
            "offsetX": 0,
            "offsetY": 12,
        },
        {
            "id": "arm_l",
            "boneId": "arm_l_shoulder",
            "image": "parts/arm_l.png",
            "imagesByView": {"S": "parts/arm_l.png", "SW": "parts/arm_l.png", "W": "parts/arm_w.png"},
            "width": 44,
            "height": 58,
            "pivotX": 0.5,
            "pivotY": 0.18,
            "offsetX": -2,
            "offsetY": 4,
        },
        {
            "id": "arm_r",
            "boneId": "arm_r_shoulder",
            "image": "parts/arm_r.png",
            "imagesByView": {"S": "parts/arm_r.png", "SW": "parts/arm_r.png", "W": "parts/arm_w.png"},
            "width": 44,
            "height": 58,
            "pivotX": 0.5,
            "pivotY": 0.18,
            "offsetX": 2,
            "offsetY": 4,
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
            "width": 58,
            "height": 96,
            "pivotX": 0.58,
            "pivotY": 0.90,
            "offsetX": 0,
            "offsetY": 0,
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
            "height": 94,
            "pivotX": 0.35,
            "pivotY": 0.90,
            "offsetX": 0,
            "offsetY": 0,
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
            "width": 124,
            "height": 114,
            "pivotX": 0.5,
            "pivotY": 0.68,
            "offsetX": 0,
            "offsetY": 0,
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


def _build_manifest_json(frames_nested: dict[str, dict[str, list[np.ndarray]]]) -> dict[str, Any]:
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

    # Mode split (U9 fix): showcase ALL bespoke Nano Banana 3 Hero poses directly via atlas ("sheet")
    # so every Dock tile & Playground action is unmistakably distinct (holding carrot, karate punches,
    # belly sploot, stretch, hands-on-hips shout, 360-deg purr twirl, dumbbell workout, snowball roll),
    # while smooth 60 FPS directional/breathing locomotion (idle, walk, run, sit) runs on 20-bone "rig"!
    sheet_states = {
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
    }
    directional_states = {"idle", "walk", "run", "drag_toy"}
    loop_states = {"idle", "walk", "run", "sit", "loading", "lie_down", "sleep", "drag_toy", "roll"}

    state_meta = {
        "idle": ("neutral", "none", None, 8),
        "walk": ("neutral", "none", "step", 14),
        "run": ("cheeky", "dust", "step", 18),
        "sit": ("puppy_plead", "none", None, 6),
        "loading": ("chaotic_rage", "sweat", "loading", 9),
        "lie_down": ("sleepy", "none", None, 4),
        "sleep": ("sleepy", "zzz", "sleep", 4),
        "wake_up": ("surprised", "none", "wake_up", 11),
        "stretch": ("happy_purr", "none", None, 8),
        "left_paw": ("cheeky", "impact_left", "left_paw", 16),
        "right_paw": ("cheeky", "impact_right", "right_paw", 16),
        "both_paws": ("chaotic_rage", "impact_both", "both_paws", 12),
        "drag_toy": ("cheeky", "none", "drag_toy", 12),
        "roll": ("happy_purr", "none", "roll", 16),
        "voice": ("chaotic_rage", "speech_bubble", "voice", 10),
        "purr_turn": ("happy_purr", "hearts", "purr_turn", 9),
        "spin_fall": ("dizzy", "stars", "spin_fall", 9),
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
        "version": "1.0.0",
        "author": "MyCursorPet",
        "license": "Personal-Use-Only",
        "tags": ["bunny", "snowball", "white", "chibi", "sticker"],
        "name": {"vi": "Snowball (Thỏ Đại Ca)", "en": "Snowball"},
        "description": {
            "vi": "Thỏ trắng xù hai mặt: mắt ngây thơ long lanh và cơn điên đại ca nâng tạ hồng!",
            "en": "Fluffy white bunny with innocent sparkling eyes and chaotic boss-bunny karate energy!",
        },
        "accentColorHex": "#F97316",
        "avatar": "preview/avatar.png",
        "defaultMode": "companion",
        "companionOffsetPx": {"x": 28, "y": 24},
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
        "animations": animations,
    }


def build_snowball() -> dict[str, Any]:
    parts, heroes = _extract_all_raw_assets()
    generate_skin_sounds("snowball", SOUNDS_DIR)
    frames_nested = _bake_all_17_animations(parts, heroes)
    atlas_meta = pack_core_spec_atlas("snowball", frames_nested, ATLAS_DIR)

    rig_doc = _build_rig_json()
    (RIG_DIR / "rig.json").write_text(json.dumps(rig_doc, indent=2, ensure_ascii=False), encoding="utf-8")

    manifest_doc = _build_manifest_json(frames_nested)
    (SKIN_DIR / "manifest.json").write_text(json.dumps(manifest_doc, indent=2, ensure_ascii=False), encoding="utf-8")

    # Contact sheet of ALL 17 states + 8-direction turnaround
    contact_path = render_all17_contact_sheet("Snowball", frames_nested, PREVIEW_DIR / "all17_contact_sheet.png")

    # Save key representative poses for 4-background QC proof
    qc_samples_dir = PREVIEW_DIR / "qc_samples"
    qc_samples_dir.mkdir(parents=True, exist_ok=True)
    rep_items = [
        ("idle_S", frames_nested["idle"]["S"][0], True),
        ("walk_W", frames_nested["walk"]["W"][2], True),
        ("walk_N", frames_nested["walk"]["N"][2], True),
        ("loading", frames_nested["loading"]["S"][3], True),
        ("both_paws", frames_nested["both_paws"]["S"][2], True),
        ("sleep", frames_nested["sleep"]["S"][0], True),
        ("roll", frames_nested["roll"]["S"][1], True),
        ("spin_fall", frames_nested["spin_fall"]["S"][5], True),
    ]
    qc_results = []
    proof_inputs: list[tuple[str, str | Path, bool]] = []
    for lbl, arr, grounded in rep_items:
        p = save_rgba(arr, qc_samples_dir / f"{lbl}.png")
        r = inspect_sprite(p, grounded=grounded, target_baseline_y=224)
        qc_results.append({"label": lbl, "passed": r.passed, "baseline_error_px": r.baseline_error_px, "noise_lt_16": r.noise_pixels_lt_16, "spill": r.chroma_green_spill_pixels + r.interior_chroma_pocket_pixels, "failures": r.failures})
        proof_inputs.append((lbl, p, grounded))

    # Add carrot prop too
    r_prop = inspect_sprite(PROPS_DIR / "carrot.png", grounded=False, target_baseline_y=None)
    qc_results.append({"label": "carrot_prop", "passed": r_prop.passed, "noise_lt_16": r_prop.noise_pixels_lt_16, "failures": r_prop.failures})

    # Verify ALL baked frames across entire atlas have 0 alpha<16 noise & 0 edge clipping & <=2px baseline drift!
    total_checked = 0
    total_noise = 0
    max_drift = 0
    clipped_count = 0
    for anim, dir_map in frames_nested.items():
        for d, seq in dir_map.items():
            for fr in seq:
                total_checked += 1
                a = fr[..., 3]
                total_noise += int(np.sum((a > 0) & (a < ALPHA_CUTOFF_DEFAULT)))
                if np.any(a[0, :] > 0) or np.any(a[-1, :] > 0) or np.any(a[:, 0] > 0) or np.any(a[:, -1] > 0):
                    clipped_count += 1
                solid_ys = np.where(a >= 200)[0]
                if solid_ys.size > 0:
                    max_drift = max(max_drift, abs(int(solid_ys.max()) - 224))

    proof_path = render_four_bg_proof(
        proof_inputs[:5],
        PREVIEW_DIR / "qc_4bg.png",
        title="Snowball Phase 1 — 4-Background Proof (Idle · Walk W · Walk N · Loading · Boss Slam)",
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
        parts_strip_title="8 Pixel-Locked Snowball Expressions (neutral · happy_purr · puppy_plead · cheeky · rage · sleepy · surprised · dizzy)",
    )

    # Clean any stale Phase 0 preview/atlas files before zipping (R5)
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
    if not asset_audit["passed"]:
        raise RuntimeError(f"Snowball skin asset audit failed: {asset_audit['failures']}")

    petpack_path = create_petpack_zip(SKIN_DIR, PREVIEW_DIR / "snowball.petpack", web_only=False)
    petpack_web_path = create_petpack_zip(SKIN_DIR, PREVIEW_DIR / "snowball-web.petpack", web_only=True)

    # Run core-spec official validator!
    val_proc = subprocess.run(
        ["node", str(REPO_ROOT / "packages" / "core-spec" / "validate.mjs"), "--skin", str(SKIN_DIR)],
        capture_output=True,
        text=True,
    )

    def _rel(p: Path) -> str:
        return p.resolve().relative_to(REPO_ROOT.resolve()).as_posix()

    atlas_meta_portable = dict(atlas_meta)
    atlas_meta_portable["jsonPath"] = _rel(ATLAS_DIR / "atlas.json")

    summary = {
        "skin": "snowball",
        "batch_b_present": {
            "hero_roll_spin": (RAW_DIR / "hero_roll_spin.jpg").is_file(),
            "hero_actions": (RAW_DIR / "hero_actions.jpg").is_file(),
            "hero_loading_loop": (RAW_DIR / "hero_loading_loop.jpg").is_file(),
        },
        "atlas": atlas_meta_portable,
        "all_frames_qc": {
            "total_frames_verified": total_checked,
            "total_alpha_noise_lt_16": total_noise,
            "clipped_frames": clipped_count,
            "max_baseline_drift_px": max_drift,
        },
        "skin_assets_audit": asset_audit,
        "sample_qc": qc_results,
        "contact_sheet": _rel(contact_path),
        "qc_4bg": _rel(proof_path),
        "petpack": _rel(petpack_path),
        "petpack_web": _rel(petpack_web_path),
        "petpack_bytes": petpack_path.stat().st_size,
        "petpack_web_bytes": petpack_web_path.stat().st_size,
        "core_spec_validator_exit": val_proc.returncode,
        "core_spec_validator_out": "PASS skin validation: skins/snowball" if val_proc.returncode == 0 else (val_proc.stdout + val_proc.stderr).strip(),
    }
    (PREVIEW_DIR / "qc_report.json").write_text(json.dumps(summary, indent=2, ensure_ascii=False), encoding="utf-8")
    print(json.dumps(summary, indent=2, ensure_ascii=False))
    if val_proc.returncode != 0:
        raise SystemExit(val_proc.returncode)
    return summary


if __name__ == "__main__":
    build_snowball()
