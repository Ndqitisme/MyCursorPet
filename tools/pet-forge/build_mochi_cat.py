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
    ProcessConfig,
    _alpha_over,
    _tight_crop_rgba,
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

    return warp_and_ground_sprite(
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


def _bake_mochi_17(
    parts: dict[str, np.ndarray],
    heroes: dict[str, np.ndarray],
) -> dict[str, dict[str, list[np.ndarray]]]:
    frames: dict[str, dict[str, list[np.ndarray]]] = {st: {} for st in CANONICAL_STATES}
    idle_hero = heroes["idle_sit"]
    sleep_hero = heroes["sleep_curled"]
    swipe_hero = heroes["paw_swipe"]
    roll_hero = heroes["roll_ball"]
    stretch_hero = heroes.get("stretch_cat", idle_hero)
    voice_hero = heroes.get("voice_meow", idle_hero)
    yarn = heroes["yarn_prop"]

    # 1. IDLE (4f x 5 genuine directional views!)
    idle_curve = [(1.00, 1.00, 0.0), (0.985, 1.028, 1.4), (1.02, 0.982, -1.2), (0.994, 1.012, 0.7)]
    for v in CANONICAL_VIEWS_5:
        frames["idle"][v] = [
            _render_mochi_directional(parts, heroes, v, sx=sx, sy=sy, rot=r)
            for (sx, sy, r) in idle_curve
        ]

    # 2. WALK (6f x 5 genuine directional views!)
    walk_curve = [
        (1.05, 0.94, 2.0, 2.0),
        (0.96, 1.05, -3.5, -2.0),
        (0.94, 1.06, -5.0, -4.0),
        (1.06, 0.93, 2.5, 2.0),
        (0.98, 1.03, -2.5, -1.0),
        (1.01, 0.99, 0.5, 0.0),
    ]
    for v in CANONICAL_VIEWS_5:
        frames["walk"][v] = [
            _render_mochi_directional(parts, heroes, v, sx=sx, sy=sy, rot=r, offset_x=ox)
            for (sx, sy, r, ox) in walk_curve
        ]

    # 3. RUN (6f x 5 genuine directional views — snappy zoomies!)
    run_curve = [
        (1.10, 0.89, 5.5, 4.0),
        (0.92, 1.09, -7.0, -4.0),
        (0.90, 1.11, -9.0, -7.0),
        (0.97, 1.04, -4.0, -2.0),
        (1.11, 0.88, 5.0, 3.0),
        (1.02, 0.98, 1.5, 0.0),
    ]
    for v in CANONICAL_VIEWS_5:
        frames["run"][v] = [
            _render_mochi_directional(parts, heroes, v, sx=sx, sy=sy, rot=r, offset_x=ox)
            for (sx, sy, r, ox) in run_curve
        ]

    # 4. DRAG_TOY (6f x 5 views): trotting/chasing mint yarn rolling ON THE GROUND ahead of paws!
    for v in CANONICAL_VIEWS_5:
        prop_xy_by_view = {
            "S": (176.0, 198.0),
            "SW": (62.0, 198.0),
            "W": (56.0, 198.0),
            "NW": (64.0, 192.0),
            "N": (128.0, 190.0),
        }
        bx, by = prop_xy_by_view[v]
        frames["drag_toy"][v] = [
            _render_mochi_directional(
                parts,
                heroes,
                v,
                sx=sx,
                sy=sy,
                rot=r,
                offset_x=ox,
                prop_rgba=yarn if v in ("S", "SW", "W") else None,
                prop_xy=(bx + ox * 1.4, by - abs(r) * 0.8),
                prop_px=56.0,
                prop_angle=-(i * 55.0),
            )
            for i, (sx, sy, r, ox) in enumerate(walk_curve)
        ]

    # 5. SIT (4f): cozy cat loaf sitting
    frames["sit"]["S"] = [
        warp_and_ground_sprite(idle_hero, scale_x=sx, scale_y=sy, rotate_deg=r, inner_hex=INNER_HEX, target_h_ratio=0.73)
        for (sx, sy, r) in [(1.04, 0.95, -1.0), (1.02, 0.97, 1.0), (1.05, 0.94, -0.8), (1.03, 0.96, 0.8)]
    ]

    # 6. LOADING (6f): GENUINE Nano Banana 3 overhead yarn-ball juggle (100% distinct from drag_toy!)
    juggle_hero = heroes.get("loading_juggle")
    if juggle_hero is not None:
        frames["loading"]["S"] = [
            warp_and_ground_sprite(juggle_hero, scale_x=1.06, scale_y=0.93, rotate_deg=-3.0, inner_hex=INNER_HEX, target_h_ratio=0.79),
            warp_and_ground_sprite(juggle_hero, scale_x=0.94, scale_y=1.07, rotate_deg=2.5, inner_hex=INNER_HEX, target_h_ratio=0.80),
            warp_and_ground_sprite(juggle_hero, scale_x=1.02, scale_y=0.98, rotate_deg=-1.0, inner_hex=INNER_HEX, target_h_ratio=0.79),
            warp_and_ground_sprite(juggle_hero, flip_x=True, scale_x=1.06, scale_y=0.93, rotate_deg=3.0, inner_hex=INNER_HEX, target_h_ratio=0.79),
            warp_and_ground_sprite(juggle_hero, flip_x=True, scale_x=0.94, scale_y=1.07, rotate_deg=-2.5, inner_hex=INNER_HEX, target_h_ratio=0.80),
            warp_and_ground_sprite(juggle_hero, flip_x=True, scale_x=1.02, scale_y=0.98, rotate_deg=1.0, inner_hex=INNER_HEX, target_h_ratio=0.79),
        ]
    else:
        juggle_arc = [
            ((100.0, 56.0), 0.0, 1.05, 0.95, -4.0),
            ((128.0, 38.0), -60.0, 0.95, 1.06, 0.0),
            ((158.0, 56.0), -120.0, 1.04, 0.96, 4.0),
            ((164.0, 86.0), -180.0, 1.06, 0.94, 5.0),
            ((128.0, 44.0), -240.0, 0.94, 1.07, -1.0),
            ((94.0, 84.0), -300.0, 1.06, 0.94, -5.0),
        ]
        frames["loading"]["S"] = [
            warp_and_ground_sprite(
                _overlay_prop(voice_hero, yarn, pos, target_px=58.0, angle_deg=pang, prop_in_front=True),
                scale_x=sx,
                scale_y=sy,
                rotate_deg=rot,
                inner_hex=INNER_HEX,
                target_h_ratio=0.80,
            )
            for (pos, pang, sx, sy, rot) in juggle_arc
        ]

    # 7-8. LIE_DOWN & SLEEP (4f each)
    frames["lie_down"]["S"] = [
        warp_and_ground_sprite(sleep_hero, scale_x=sx, scale_y=sy, rotate_deg=r, inner_hex=INNER_HEX, target_h_ratio=0.60, target_w_ratio=0.78)
        for (sx, sy, r) in [(0.96, 1.04, -2.0), (1.01, 0.99, 0.0), (1.03, 0.97, 1.0), (1.01, 0.99, 0.0)]
    ]
    frames["sleep"]["S"] = [
        warp_and_ground_sprite(sleep_hero, scale_x=sx, scale_y=sy, inner_hex=INNER_HEX, target_h_ratio=0.58, target_w_ratio=0.76)
        for (sx, sy) in [(1.00, 1.00), (1.03, 0.97), (1.05, 0.95), (1.02, 0.98)]
    ]

    # 9. WAKE_UP (6f): sleep -> surprised pop up -> land ready
    frames["wake_up"]["S"] = [
        warp_and_ground_sprite(sleep_hero, scale_x=1.06, scale_y=0.92, inner_hex=INNER_HEX, target_h_ratio=0.58),
        warp_and_ground_sprite(voice_hero, scale_x=0.91, scale_y=1.10, rotate_deg=-5.0, inner_hex=INNER_HEX, target_h_ratio=0.78),
        warp_and_ground_sprite(voice_hero, scale_x=0.95, scale_y=1.06, rotate_deg=3.0, inner_hex=INNER_HEX, target_h_ratio=0.78),
        warp_and_ground_sprite(idle_hero, scale_x=1.06, scale_y=0.93, rotate_deg=-2.0, inner_hex=INNER_HEX, target_h_ratio=0.76),
        warp_and_ground_sprite(idle_hero, scale_x=0.99, scale_y=1.02, inner_hex=INNER_HEX, target_h_ratio=0.76),
        warp_and_ground_sprite(idle_hero, scale_x=1.00, scale_y=1.00, inner_hex=INNER_HEX, target_h_ratio=0.76),
    ]

    # 10. STRETCH (6f): GENUINE Nano Banana 3 big arched cat bow stretch (U7b fix!)
    frames["stretch"]["S"] = [
        warp_and_ground_sprite(idle_hero, scale_x=1.05, scale_y=0.94, inner_hex=INNER_HEX, target_h_ratio=0.74),
        warp_and_ground_sprite(stretch_hero, scale_x=0.98, scale_y=1.03, inner_hex=INNER_HEX, target_h_ratio=0.70, target_w_ratio=0.80),
        warp_and_ground_sprite(stretch_hero, scale_x=1.06, scale_y=0.94, rotate_deg=-1.5, inner_hex=INNER_HEX, target_h_ratio=0.70, target_w_ratio=0.82),
        warp_and_ground_sprite(stretch_hero, scale_x=1.08, scale_y=0.92, rotate_deg=1.0, inner_hex=INNER_HEX, target_h_ratio=0.70, target_w_ratio=0.82),
        warp_and_ground_sprite(stretch_hero, scale_x=1.02, scale_y=0.98, inner_hex=INNER_HEX, target_h_ratio=0.70, target_w_ratio=0.80),
        warp_and_ground_sprite(idle_hero, scale_x=0.99, scale_y=1.02, inner_hex=INNER_HEX, target_h_ratio=0.76),
    ]

    # 11-13. LEFT_PAW, RIGHT_PAW, BOTH_PAWS (6f each)
    frames["left_paw"]["S"] = [
        warp_and_ground_sprite(idle_hero, scale_x=1.05, scale_y=0.94, rotate_deg=5.0, inner_hex=INNER_HEX, target_h_ratio=0.76),
        warp_and_ground_sprite(swipe_hero, scale_x=1.04, scale_y=0.96, offset_x=-6.0, rotate_deg=4.0, inner_hex=INNER_HEX, target_h_ratio=0.75),
        warp_and_ground_sprite(swipe_hero, scale_x=1.09, scale_y=0.92, offset_x=-10.0, rotate_deg=6.0, inner_hex=INNER_HEX, target_h_ratio=0.75),
        warp_and_ground_sprite(swipe_hero, scale_x=1.02, scale_y=0.98, offset_x=-4.0, rotate_deg=2.0, inner_hex=INNER_HEX, target_h_ratio=0.75),
        warp_and_ground_sprite(idle_hero, scale_x=1.01, scale_y=0.99, inner_hex=INNER_HEX, target_h_ratio=0.76),
        warp_and_ground_sprite(idle_hero, scale_x=1.00, scale_y=1.00, inner_hex=INNER_HEX, target_h_ratio=0.76),
    ]
    frames["right_paw"]["S"] = [
        warp_and_ground_sprite(idle_hero, scale_x=1.05, scale_y=0.94, rotate_deg=-5.0, inner_hex=INNER_HEX, target_h_ratio=0.76),
        warp_and_ground_sprite(swipe_hero, flip_x=True, scale_x=1.04, scale_y=0.96, offset_x=6.0, rotate_deg=-4.0, inner_hex=INNER_HEX, target_h_ratio=0.75),
        warp_and_ground_sprite(swipe_hero, flip_x=True, scale_x=1.09, scale_y=0.92, offset_x=10.0, rotate_deg=-6.0, inner_hex=INNER_HEX, target_h_ratio=0.75),
        warp_and_ground_sprite(swipe_hero, flip_x=True, scale_x=1.02, scale_y=0.98, offset_x=4.0, rotate_deg=-2.0, inner_hex=INNER_HEX, target_h_ratio=0.75),
        warp_and_ground_sprite(idle_hero, scale_x=1.01, scale_y=0.99, inner_hex=INNER_HEX, target_h_ratio=0.76),
        warp_and_ground_sprite(idle_hero, scale_x=1.00, scale_y=1.00, inner_hex=INNER_HEX, target_h_ratio=0.76),
    ]
    frames["both_paws"]["S"] = [
        warp_and_ground_sprite(idle_hero, scale_x=1.08, scale_y=0.91, inner_hex=INNER_HEX, target_h_ratio=0.75),
        warp_and_ground_sprite(swipe_hero, scale_x=0.94, scale_y=1.08, rotate_deg=-5.0, inner_hex=INNER_HEX, target_h_ratio=0.77),
        warp_and_ground_sprite(swipe_hero, flip_x=True, scale_x=1.08, scale_y=0.92, rotate_deg=5.0, inner_hex=INNER_HEX, target_h_ratio=0.77),
        warp_and_ground_sprite(voice_hero, scale_x=1.09, scale_y=0.92, rotate_deg=-2.0, inner_hex=INNER_HEX, target_h_ratio=0.77),
        warp_and_ground_sprite(idle_hero, scale_x=1.03, scale_y=0.97, inner_hex=INNER_HEX, target_h_ratio=0.76),
        warp_and_ground_sprite(idle_hero, scale_x=1.00, scale_y=1.00, inner_hex=INNER_HEX, target_h_ratio=0.76),
    ]

    # 14. ROLL (8f): curled playful calico cat ball rolling 360 deg!
    frames["roll"]["S"] = [
        warp_and_ground_sprite(
            roll_hero,
            scale_x=1.04 if i % 2 == 0 else 0.97,
            scale_y=0.96 if i % 2 == 0 else 1.03,
            rotate_deg=-(i * 45.0),
            inner_hex=INNER_HEX,
            target_h_ratio=0.64,
            target_w_ratio=0.66,
        )
        for i in range(8)
    ]

    # 15. VOICE (6f): GENUINE open-mouth happy MEOW (U7c fix!)
    frames["voice"]["S"] = [
        warp_and_ground_sprite(voice_hero, scale_x=1.07, scale_y=0.92, rotate_deg=-3.5, inner_hex=INNER_HEX, target_h_ratio=0.76),
        warp_and_ground_sprite(voice_hero, scale_x=0.94, scale_y=1.08, rotate_deg=-3.0, inner_hex=INNER_HEX, target_h_ratio=0.79),
        warp_and_ground_sprite(voice_hero, scale_x=1.04, scale_y=1.02, rotate_deg=3.5, inner_hex=INNER_HEX, target_h_ratio=0.79),
        warp_and_ground_sprite(voice_hero, scale_x=0.96, scale_y=1.05, rotate_deg=-2.5, inner_hex=INNER_HEX, target_h_ratio=0.78),
        warp_and_ground_sprite(voice_hero, scale_x=1.02, scale_y=0.98, rotate_deg=1.0, inner_hex=INNER_HEX, target_h_ratio=0.77),
        warp_and_ground_sprite(voice_hero, scale_x=1.00, scale_y=1.00, rotate_deg=0.0, inner_hex=INNER_HEX, target_h_ratio=0.77),
    ]

    # 16. PURR_TURN (8f): GENUINE 360-degree happy kitty turnaround (S -> SW -> W -> NW -> N -> NE -> E -> SE)!
    def _flip_h(arr: np.ndarray) -> np.ndarray:
        return np.ascontiguousarray(arr[:, ::-1, :])

    frames["purr_turn"]["S"] = [
        _render_mochi_directional(parts, heroes, "S", sx=1.03, sy=0.97, rot=-4.0),
        _render_mochi_directional(parts, heroes, "SW", sx=0.97, sy=1.04, rot=-3.0),
        _render_mochi_directional(parts, heroes, "W", sx=0.96, sy=1.05, rot=-2.0),
        _render_mochi_directional(parts, heroes, "NW", sx=0.98, sy=1.03, rot=0.0),
        _render_mochi_directional(parts, heroes, "N", sx=0.97, sy=1.04, rot=0.0),
        _flip_h(_render_mochi_directional(parts, heroes, "NW", sx=0.98, sy=1.03, rot=0.0)),
        _flip_h(_render_mochi_directional(parts, heroes, "W", sx=0.96, sy=1.05, rot=-2.0)),
        _flip_h(_render_mochi_directional(parts, heroes, "SW", sx=1.03, sy=0.97, rot=4.0)),
    ]

    # 17. SPIN_FALL (8f): GENUINE Nano Banana 3 spiral-eye dizzy spin -> paws-up tongue-out dizzy flop!
    sp_dizzy = heroes.get("spin_dizzy")
    sp_flat = heroes.get("spin_fall_flat")
    if sp_dizzy is not None and sp_flat is not None:
        frames["spin_fall"]["S"] = [
            warp_and_ground_sprite(sp_dizzy, scale_x=0.96, scale_y=1.05, rotate_deg=-10.0, inner_hex=INNER_HEX, target_h_ratio=0.76),
            warp_and_ground_sprite(sp_dizzy, flip_x=True, scale_x=0.94, scale_y=1.06, rotate_deg=12.0, inner_hex=INNER_HEX, target_h_ratio=0.76),
            warp_and_ground_sprite(sp_dizzy, scale_x=0.95, scale_y=1.05, rotate_deg=-14.0, inner_hex=INNER_HEX, target_h_ratio=0.76),
            warp_and_ground_sprite(sp_dizzy, flip_x=True, scale_x=1.02, scale_y=0.98, rotate_deg=16.0, inner_hex=INNER_HEX, target_h_ratio=0.74),
            warp_and_ground_sprite(sp_flat, scale_x=1.12, scale_y=0.86, rotate_deg=-3.0, inner_hex=INNER_HEX, target_h_ratio=0.62, target_w_ratio=0.82),
            warp_and_ground_sprite(sp_flat, scale_x=1.04, scale_y=0.96, rotate_deg=2.0, inner_hex=INNER_HEX, target_h_ratio=0.62, target_w_ratio=0.80),
            warp_and_ground_sprite(sp_flat, scale_x=1.02, scale_y=0.98, rotate_deg=-1.0, inner_hex=INNER_HEX, target_h_ratio=0.62, target_w_ratio=0.80),
            warp_and_ground_sprite(sp_flat, scale_x=1.00, scale_y=1.00, inner_hex=INNER_HEX, target_h_ratio=0.62, target_w_ratio=0.80),
        ]
    else:
        dizzy_flop = _add_dizzy_spiral_eyes(roll_hero)
        frames["spin_fall"]["S"] = [
            _render_mochi_directional(parts, heroes, "S", sx=0.95, sy=1.06, rot=-14.0),
            _render_mochi_directional(parts, heroes, "W", sx=0.93, sy=1.07, rot=14.0),
            _render_mochi_directional(parts, heroes, "N", sx=0.95, sy=1.05, rot=-12.0),
            _flip_h(_render_mochi_directional(parts, heroes, "W", sx=0.94, sy=1.06, rot=16.0)),
            warp_and_ground_sprite(dizzy_flop, scale_x=1.12, scale_y=0.86, rotate_deg=-10.0, inner_hex=INNER_HEX, target_h_ratio=0.66, target_w_ratio=0.80),
            warp_and_ground_sprite(dizzy_flop, scale_x=1.04, scale_y=0.96, rotate_deg=6.0, inner_hex=INNER_HEX, target_h_ratio=0.66, target_w_ratio=0.78),
            warp_and_ground_sprite(dizzy_flop, scale_x=1.02, scale_y=0.98, rotate_deg=-4.0, inner_hex=INNER_HEX, target_h_ratio=0.66, target_w_ratio=0.78),
            warp_and_ground_sprite(dizzy_flop, scale_x=1.00, scale_y=1.00, rotate_deg=0.0, inner_hex=INNER_HEX, target_h_ratio=0.66, target_w_ratio=0.78),
        ]

    return frames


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


def _build_mochi_manifest_json(frames_nested: dict[str, dict[str, list[np.ndarray]]]) -> dict[str, Any]:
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

    # Use genuine Nano Banana directional & action sheets in atlas for all walking/action states,
    # keeping idle & sit on 20-bone rig (which also has head_n/body_n for genuine N/NW back view!)
    sheet_states = {
        "walk",
        "run",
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
        "walk": ("neutral", "none", "step", 11),
        "run": ("cheeky", "dust", "step", 15),
        "sit": ("puppy_plead", "none", None, 6),
        "loading": ("cheeky", "none", "loading", 9),
        "lie_down": ("sleepy", "none", None, 4),
        "sleep": ("sleepy", "zzz", "sleep", 4),
        "wake_up": ("surprised", "none", "wake_up", 11),
        "stretch": ("happy_purr", "none", None, 8),
        "left_paw": ("cheeky", "impact_left", "left_paw", 16),
        "right_paw": ("cheeky", "impact_right", "right_paw", 16),
        "both_paws": ("chaotic_rage", "impact_both", "both_paws", 12),
        "drag_toy": ("cheeky", "none", "drag_toy", 11),
        "roll": ("happy_purr", "none", "roll", 16),
        "voice": ("happy_purr", "speech_bubble", "voice", 10),
        "purr_turn": ("happy_purr", "hearts", "purr_turn", 9),
        "spin_fall": ("dizzy", "stars", "spin_fall", 9),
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
        "animations": animations,
    }


def build_mochi_cat() -> dict[str, Any]:
    parts, heroes = _extract_mochi_assets()
    generate_skin_sounds("mochi-cat", SOUNDS_DIR)
    frames_nested = _bake_mochi_17(parts, heroes)
    atlas_meta = pack_core_spec_atlas("mochi-cat", frames_nested, ATLAS_DIR)

    rig_doc = _build_mochi_rig_json(has_back_parts=("head_n" in parts))
    (RIG_DIR / "rig.json").write_text(json.dumps(rig_doc, indent=2, ensure_ascii=False), encoding="utf-8")

    manifest_doc = _build_mochi_manifest_json(frames_nested)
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
        ("voice", frames_nested["voice"]["S"][1], True),
        ("loading", frames_nested["loading"]["S"][1], True),
        ("spin_fall", frames_nested["spin_fall"]["S"][5], True),
    ]
    proof_inputs: list[tuple[str, str | Path, bool]] = []
    qc_results = []
    for lbl, arr, grounded in rep_items:
        p = save_rgba(arr, qc_samples_dir / f"{lbl}.png")
        r = inspect_sprite(p, grounded=grounded, target_baseline_y=224)
        qc_results.append({"label": lbl, "passed": r.passed, "baseline_error_px": r.baseline_error_px, "noise_lt_16": r.noise_pixels_lt_16, "failures": r.failures})
        if lbl in ("idle_S", "walk_W", "walk_N", "stretch", "loading"):
            proof_inputs.append((lbl, p, grounded))

    proof_inputs.append(("yarn_prop", PROPS_DIR / "yarn.png", False))
    r_yarn = inspect_sprite(PROPS_DIR / "yarn.png", grounded=False, target_baseline_y=None)
    qc_results.append({"label": "yarn_prop", "passed": r_yarn.passed, "noise_lt_16": r_yarn.noise_pixels_lt_16, "failures": r_yarn.failures})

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
        proof_inputs,
        PREVIEW_DIR / "qc_4bg.png",
        title="Mochi Cat (Skin #2) — 4-Background Proof (Idle · Walk W · Walk N · Stretch · Loading · Yarn)",
        parts_strip=[(p.stem, p) for p in sorted(PARTS_DIR.glob("*.png"))],
        parts_strip_title="Mochi Cat Modular Rig Parts (front + genuine back N parts)",
    )

    asset_audit = audit_skin_assets(SKIN_DIR)
    if not asset_audit["passed"]:
        raise RuntimeError(f"Mochi Cat skin asset audit failed: {asset_audit['failures']}")

    petpack_path = create_petpack_zip(SKIN_DIR, PREVIEW_DIR / "mochi-cat.petpack", web_only=False)
    petpack_web_path = create_petpack_zip(SKIN_DIR, PREVIEW_DIR / "mochi-cat-web.petpack", web_only=True)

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
        "skin": "mochi-cat",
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
        "core_spec_validator_out": "PASS skin validation: skins/mochi-cat" if val_proc.returncode == 0 else (val_proc.stdout + val_proc.stderr).strip(),
    }
    (PREVIEW_DIR / "qc_report.json").write_text(json.dumps(summary, indent=2, ensure_ascii=False), encoding="utf-8")
    print(json.dumps(summary, indent=2, ensure_ascii=False))
    if val_proc.returncode != 0:
        raise SystemExit(val_proc.returncode)
    return summary


if __name__ == "__main__":
    build_mochi_cat()
