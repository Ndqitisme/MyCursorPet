"""Self-tests & regression suite for Pet-Forge (verifying injected defects are caught and clean pipelines pass)."""

from __future__ import annotations

import base64
import hashlib
import json
import os
import shutil
import subprocess
import sys
import tempfile
import types
import wave
from pathlib import Path
from unittest import mock

import cv2
import numpy as np
from PIL import Image

_THIS_DIR = Path(__file__).resolve().parent
if str(_THIS_DIR) not in sys.path:
    sys.path.insert(0, str(_THIS_DIR))

from character_pack import write_avatar, write_pack
from gemini_nb3_driver import (
    MissingApiKeyError,
    NanoBanana3Driver,
    NanoBananaApiError,
    _extract_images_from_response,
    estimate_batch_calls,
    get_api_key,
)
from postprocess import (
    ALPHA_CUTOFF_DEFAULT,
    ProcessConfig,
    apply_sticker_outline_and_shadow,
    compose_rig_preview,
    extract_parts_from_sheet,
    load_rgba,
    pack_sprite_atlas,
    process_sprite,
    remove_background,
    save_rgba,
)
from qc_check import audit_skin_assets, inspect_paw_and_baseline, inspect_sprite, run_qc_suite
from skin_builder import (
    CANONICAL_ACTS,
    CANONICAL_STATES,
    CANONICAL_VIEWS_5,
    DEFAULT_COMPANION_OFFSET_PX,
    _pack_trimmed,
    bake_canonical_acts,
    pack_act_atlas,
    pack_acts_for_skin,
    pack_core_spec_atlas,
)
from sound_synth import SKIN_SOUND_BANKS, generate_skin_sounds


def _make_synthetic_bunny_on_chroma(bg_rgb: tuple[int, int, int] = (0, 255, 0)) -> np.ndarray:
    """Create a realistic synthetic anti-aliased white bunny on solid chroma background."""
    img = np.zeros((512, 512, 4), dtype=np.uint8)
    img[..., :3] = bg_rgb
    img[..., 3] = 255
    bgr = img[..., :3][:, :, ::-1].copy()

    white_bgr = (253, 251, 250)  # #FAFBFD in BGR
    charcoal_bgr = (60, 48, 42)  # #2A303C in BGR
    pink_bgr = (194, 179, 247)   # pastel pink inner ear
    navy_bgr = (94, 58, 11)      # glossy dark navy eyes

    # Ears
    cv2.ellipse(bgr, (215, 130), (28, 86), -12, 0, 360, white_bgr, -1, cv2.LINE_AA)
    cv2.ellipse(bgr, (215, 130), (14, 60), -12, 0, 360, pink_bgr, -1, cv2.LINE_AA)
    cv2.ellipse(bgr, (295, 132), (28, 84), 14, 0, 360, white_bgr, -1, cv2.LINE_AA)
    cv2.ellipse(bgr, (295, 132), (14, 58), 14, 0, 360, pink_bgr, -1, cv2.LINE_AA)
    # Body + feet
    cv2.ellipse(bgr, (256, 358), (82, 74), 0, 0, 360, white_bgr, -1, cv2.LINE_AA)
    cv2.ellipse(bgr, (216, 422), (34, 22), 0, 0, 360, white_bgr, -1, cv2.LINE_AA)
    cv2.ellipse(bgr, (296, 422), (34, 22), 0, 0, 360, white_bgr, -1, cv2.LINE_AA)
    # Head
    cv2.circle(bgr, (256, 246), 88, white_bgr, -1, cv2.LINE_AA)
    # Eyes + nose + dark outline accent
    cv2.circle(bgr, (226, 236), 22, navy_bgr, -1, cv2.LINE_AA)
    cv2.circle(bgr, (286, 236), 22, navy_bgr, -1, cv2.LINE_AA)
    cv2.circle(bgr, (220, 229), 7, (255, 255, 255), -1, cv2.LINE_AA)
    cv2.circle(bgr, (280, 229), 7, (255, 255, 255), -1, cv2.LINE_AA)
    cv2.ellipse(bgr, (256, 266), (10, 7), 0, 0, 360, pink_bgr, -1, cv2.LINE_AA)
    cv2.circle(bgr, (256, 246), 88, charcoal_bgr, 3, cv2.LINE_AA)

    img[..., :3] = bgr[:, :, ::-1]
    return img


def _make_synthetic_carrot_on_violet() -> np.ndarray:
    img = np.zeros((400, 400, 4), dtype=np.uint8)
    img[..., :3] = (106, 50, 255)  # #6A32FF royal violet
    img[..., 3] = 255
    bgr = img[..., :3][:, :, ::-1].copy()
    # Green leaves (#22C55E -> BGR (94, 197, 34))
    cv2.ellipse(bgr, (240, 128), (18, 44), 25, 0, 360, (94, 197, 34), -1, cv2.LINE_AA)
    cv2.ellipse(bgr, (268, 146), (16, 42), 55, 0, 360, (94, 197, 34), -1, cv2.LINE_AA)
    # Bright orange carrot body (#F97316 -> BGR (22, 115, 249))
    pts = np.array([[225, 145], [260, 180], [135, 305]], dtype=np.int32)
    cv2.fillPoly(bgr, [pts], (22, 115, 249), cv2.LINE_AA)
    cv2.circle(bgr, (238, 166), 34, (22, 115, 249), -1, cv2.LINE_AA)
    img[..., :3] = bgr[:, :, ::-1]
    return img


def _make_synthetic_parts_sheet() -> np.ndarray:
    img = np.zeros((640, 960, 4), dtype=np.uint8)
    img[..., :3] = (0, 255, 0)
    img[..., 3] = 255
    bgr = img[..., :3][:, :, ::-1].copy()
    w = (253, 251, 250)
    p = (194, 179, 247)
    # Top row: head, ear_l, ear_r
    cv2.circle(bgr, (180, 160), 82, w, -1, cv2.LINE_AA)
    cv2.ellipse(bgr, (480, 160), (32, 95), -8, 0, 360, w, -1, cv2.LINE_AA)
    cv2.ellipse(bgr, (480, 160), (15, 68), -8, 0, 360, p, -1, cv2.LINE_AA)
    cv2.ellipse(bgr, (780, 160), (32, 95), 8, 0, 360, w, -1, cv2.LINE_AA)
    cv2.ellipse(bgr, (780, 160), (15, 68), 8, 0, 360, p, -1, cv2.LINE_AA)
    # Bottom row: body, paw_l, paw_r, tail
    cv2.ellipse(bgr, (150, 470), (76, 82), 0, 0, 360, w, -1, cv2.LINE_AA)
    cv2.ellipse(bgr, (400, 470), (36, 44), 10, 0, 360, w, -1, cv2.LINE_AA)
    cv2.ellipse(bgr, (610, 470), (36, 44), -10, 0, 360, w, -1, cv2.LINE_AA)
    cv2.circle(bgr, (820, 470), 42, w, -1, cv2.LINE_AA)
    img[..., :3] = bgr[:, :, ::-1]
    return img


def _assert_atlas_schema_compliant(atlas_doc: dict) -> None:
    """Verify key structural invariants of packages/core-spec/schemas/atlas.schema.json."""
    required = {
        "schemaVersion",
        "skinId",
        "imageWebp",
        "imagePng",
        "atlasWidth",
        "atlasHeight",
        "frameWidth",
        "frameHeight",
        "baselineY",
        "frames",
    }
    allowed_top = required | {
        "$schema",
        "baselineTolerancePx",
        "paddingPx",
        "pixelRatio",
        "alphaCutoff",
        "generatedAt",
    }
    assert required.issubset(atlas_doc.keys()), f"Missing required keys: {required - set(atlas_doc.keys())}"
    assert set(atlas_doc.keys()).issubset(allowed_top), f"Disallowed top keys: {set(atlas_doc.keys()) - allowed_top}"
    assert atlas_doc["schemaVersion"] == "1.0.0"
    assert 16 <= atlas_doc["atlasWidth"] <= 16384
    assert 16 <= atlas_doc["atlasHeight"] <= 16384
    assert isinstance(atlas_doc["frames"], dict) and len(atlas_doc["frames"]) >= 1
    for anim, dir_map in atlas_doc["frames"].items():
        assert anim in CANONICAL_STATES, f"Non-canonical animation key in atlas.frames: {anim}"
        assert isinstance(dir_map, dict) and len(dir_map) >= 1
        for direction, seq in dir_map.items():
            assert direction in {"S", "SW", "W", "NW", "N", "NE", "E", "SE"}
            assert isinstance(seq, list) and len(seq) >= 1
            for expected_idx, rect in enumerate(seq):
                assert rect["index"] == expected_idx
                assert rect["w"] >= 1 and rect["h"] >= 1
                assert rect["x"] + rect["w"] <= atlas_doc["atlasWidth"]
                assert rect["y"] + rect["h"] <= atlas_doc["atlasHeight"]


def run_all_tests() -> None:
    tmp = Path(tempfile.mkdtemp(prefix="pet_forge_test_"))
    try:
        # 1. Driver security, estimate, payload, bytes preservation, and SDK error wrapping
        est = estimate_batch_calls(single_image_calls=12, layer_decomp_calls=2, layers_per_decomp=5, image_size="2K")
        assert est.total_api_requests == 14
        assert est.total_billed_image_outputs == 22

        old_key = os.environ.pop("GEMINI_API_KEY", None)
        try:
            try:
                get_api_key()
                raise AssertionError("Expected MissingApiKeyError when GEMINI_API_KEY unset")
            except MissingApiKeyError:
                pass
        finally:
            if old_key is not None:
                os.environ["GEMINI_API_KEY"] = old_key

        drv = NanoBanana3Driver()
        payload = drv.build_interaction_payload("test bunny", background="transparent", thinking_level="high")
        assert payload["model"] == "gemini-nano-banana-3"
        assert payload["response_format"]["background"] == "transparent"
        assert payload["response_format"]["mime_type"] == "image/png"
        assert payload["generation_config"]["thinking_level"] == "high"

        # 1b) generateContent payload forwards image_size into imageConfig.imageSize
        gc_payload = drv.build_generate_content_payload("test bunny", background="transparent", image_size="4K")
        assert gc_payload["generationConfig"]["imageConfig"]["background"] == "TRANSPARENT"
        assert gc_payload["generationConfig"]["imageConfig"]["imageSize"] == "4K"

        # 1c) _extract_images_from_response preserves raw bytes & bytearray from SDK model_dump()
        sample_png_path = save_rgba(np.full((8, 8, 4), (10, 20, 30, 255), dtype=np.uint8), tmp / "sample_sdk.png")
        sample_png_bytes = sample_png_path.read_bytes()
        assert sample_png_bytes.startswith(b"\x89PNG\r\n\x1a\n")

        sdk_outputs_payload = {
            "id": "int-bytes-1",
            "outputs": [
                {"type": "image", "data": sample_png_bytes},
                {"inline_data": {"data": bytearray(sample_png_bytes)}},
            ],
        }
        imgs_sdk, iid_sdk = _extract_images_from_response(sdk_outputs_payload)
        assert iid_sdk == "int-bytes-1" and len(imgs_sdk) == 2
        assert imgs_sdk[0] == sample_png_bytes, "Raw bytes PNG was corrupted by _extract_images_from_response!"
        assert imgs_sdk[1] == sample_png_bytes, "Bytearray PNG was corrupted by _extract_images_from_response!"

        sdk_cand_payload = {
            "name": "cand-bytes-2",
            "candidates": [
                {
                    "content": {
                        "parts": [
                            {"inlineData": {"data": sample_png_bytes}},
                            {"inline_data": {"data": base64.b64encode(sample_png_bytes).decode("ascii")}},
                        ]
                    }
                }
            ],
        }
        imgs_cand, iid_cand = _extract_images_from_response(sdk_cand_payload)
        assert iid_cand == "cand-bytes-2" and len(imgs_cand) == 2
        assert imgs_cand[0] == sample_png_bytes and imgs_cand[1] == sample_png_bytes

        # 1d) _run_via_sdk wraps SDK runtime/attribute errors cleanly into NanoBananaApiError
        fake_google = types.ModuleType("google")
        fake_genai = types.ModuleType("google.genai")

        class _BrokenClient:
            def __init__(self, **_kw):
                pass

        fake_genai.Client = _BrokenClient  # missing .interactions
        fake_google.genai = fake_genai
        with mock.patch.dict(os.environ, {"GEMINI_API_KEY": "fake-test-key"}):
            with mock.patch.dict(sys.modules, {"google": fake_google, "google.genai": fake_genai}):
                try:
                    drv._run_via_sdk(payload, 5000)
                    raise AssertionError("Expected NanoBananaApiError when SDK lacks client.interactions")
                except NanoBananaApiError:
                    pass

        # 2. White background protection & mode="rgba" opaque rejection
        white_bg = np.full((64, 64, 4), 255, dtype=np.uint8)
        try:
            remove_background(white_bg, mode="auto", protect_white=True)
            raise AssertionError("Expected ValueError protecting white fur against white background keying")
        except ValueError:
            pass

        # 2b) mode="rgba" MUST reject opaque non-transparent input (never wipe white sprites!)
        for opaque_arr in (
            white_bg,
            np.full((64, 64, 4), (80, 120, 200, 255), dtype=np.uint8),
        ):
            try:
                remove_background(opaque_arr, mode="rgba", protect_white=True)
                raise AssertionError("Expected ValueError for remove_background(mode='rgba') on opaque input")
            except ValueError:
                pass

        # 2c) mode="rgba" still preserves genuine transparent RGBA input
        true_rgba = np.zeros((64, 64, 4), dtype=np.uint8)
        true_rgba[16:48, 16:48] = (250, 250, 252, 255)
        kept_rgba, kept_meta = remove_background(true_rgba, mode="rgba", protect_white=True)
        assert kept_meta["detected_mode"] == "native_rgba" and int(np.sum(kept_rgba[..., 3] > 200)) == 32 * 32

        # 3. End-to-end chroma green white bunny + violet carrot + parts + rig + atlas + QC
        raw_bunny = save_rgba(_make_synthetic_bunny_on_chroma((0, 255, 0)), tmp / "raw_bunny.png")
        raw_carrot = save_rgba(_make_synthetic_carrot_on_violet(), tmp / "raw_carrot.png")
        raw_parts = save_rgba(_make_synthetic_parts_sheet(), tmp / "raw_parts.png")

        proc_bunny = tmp / "processed" / "master_idle.png"
        proc_carrot = tmp / "processed" / "carrot_prop.png"
        meta_b = process_sprite(raw_bunny, proc_bunny, ProcessConfig())
        assert meta_b["baseline_error_px"] <= 1, f"Baseline drift too high: {meta_b}"

        process_sprite(raw_carrot, proc_carrot, ProcessConfig(anchor_mode="center", add_shadow=False))
        carrot_arr = load_rgba(proc_carrot)
        green_leaf_px = int(
            np.sum(
                (carrot_arr[..., 3] > 200)
                & (carrot_arr[..., 1].astype(int) - np.maximum(carrot_arr[..., 0], carrot_arr[..., 2]).astype(int) > 40)
            )
        )
        assert green_leaf_px > 120, f"Carrot green leaves were damaged: only {green_leaf_px} green px"

        # Modular parts extraction + rig assembly
        parts_dir = tmp / "parts"
        parts_meta = extract_parts_from_sheet(raw_parts, parts_dir)
        assert parts_meta["detected_count"] == 7, f"Expected 7 parts, got {parts_meta['detected_count']}"
        rig_preview = tmp / "processed" / "rig_assembled.png"
        compose_rig_preview(parts_dir, rig_preview, show_bones=True)

        # 3b) Atlas packing (PNG + WebP + core-spec 1.0.0 atlas.json)
        atlas_meta = pack_sprite_atlas(
            [("idle_S_00", proc_bunny), ("walk_SW_00", proc_bunny), ("walk_SW_01", proc_carrot)],
            tmp / "atlas",
            skin_id="test-bunny",
        )
        assert Path(atlas_meta["png"]).is_file()
        assert Path(atlas_meta["webp"]).is_file()
        atlas_doc = json.loads(Path(atlas_meta["json"]).read_text(encoding="utf-8"))
        _assert_atlas_schema_compliant(atlas_doc)
        assert atlas_doc["skinId"] == "test-bunny"
        assert atlas_doc["baselineY"] == 224
        assert len(atlas_doc["frames"]["idle"]["S"]) == 1
        assert len(atlas_doc["frames"]["walk"]["SW"]) == 2

        # 3c) pack_sprite_atlas does NOT cap grid_cols at 4 / overflow 16383px on large frame counts
        tiny_png = save_rgba(true_rgba, tmp / "tiny_64.png")
        many_meta = pack_sprite_atlas(
            [(f"idle_S_{i:03d}", tiny_png) for i in range(280)],
            tmp / "atlas_many",
            frame_width=64,
            frame_height=64,
            baseline_y=56,
            skin_id="many-test",
        )
        assert many_meta["sheet_size"][0] > 4 * 64, f"grid_cols still stuck at <=4: {many_meta['sheet_size']}"
        assert many_meta["sheet_size"][1] <= 16383
        _assert_atlas_schema_compliant(json.loads(Path(many_meta["json"]).read_text(encoding="utf-8")))

        # QC PASS check on clean outputs
        qc_summary = run_qc_suite(
            [
                {"label": "Master Idle", "path": proc_bunny, "grounded": True},
                {"label": "Carrot Prop", "path": proc_carrot, "grounded": False},
                {"label": "Rig Assembled", "path": rig_preview, "grounded": True},
            ],
            report_json_path=tmp / "qc_report.json",
            proof_png_path=tmp / "proof.png",
            parts_strip=[(p.stem, p) for p in sorted(parts_dir.glob("*.png"))],
        )
        assert qc_summary["overall_status"] == "PASS", f"Expected QC PASS, got: {json.dumps(qc_summary, indent=2)}"
        assert Path(tmp / "proof.png").is_file()

        # 4. Injected defect tests + QC regressions
        # 4a) Alpha < 16 edge noise injection
        bad_alpha = load_rgba(proc_bunny)
        bad_alpha[10:15, 10:15, 3] = 9
        bad_alpha_p = save_rgba(bad_alpha, tmp / "bad_alpha.png")
        r_alpha = inspect_sprite(bad_alpha_p, grounded=True, target_baseline_y=224)
        assert not r_alpha.passed and r_alpha.noise_pixels_lt_16 == 25

        # 4b) Edge clipping injection
        bad_clip = load_rgba(proc_bunny)
        bad_clip[0, 128, :] = (255, 255, 255, 255)
        bad_clip_p = save_rgba(bad_clip, tmp / "bad_clip.png")
        r_clip = inspect_sprite(bad_clip_p, grounded=True, target_baseline_y=224)
        assert not r_clip.passed and r_clip.edge_clipping["top"] is True

        # 4c) Baseline drift > 2px injection
        bad_base = np.zeros_like(load_rgba(proc_bunny))
        src_b = load_rgba(proc_bunny)
        bad_base[:-8, :] = src_b[8:, :]
        bad_base_p = save_rgba(bad_base, tmp / "bad_base.png")
        r_base = inspect_sprite(bad_base_p, grounded=True, target_baseline_y=224)
        assert not r_base.passed and (r_base.baseline_error_px or 0) >= 6

        # 4d) Neon green chroma spill injection (outer edge)
        bad_spill = load_rgba(proc_bunny)
        ys, xs = np.where(bad_spill[..., 3] > 200)
        for y, x in zip(ys[:40], xs[:40]):
            bad_spill[y, x, :3] = (0, 255, 0)
        bad_spill_p = save_rgba(bad_spill, tmp / "bad_spill.png")
        r_spill = inspect_sprite(bad_spill_p, grounded=True, target_baseline_y=224)
        assert not r_spill.passed and r_spill.chroma_green_spill_pixels > 12

        # 4d2) Chroma green halo tucked UNDERNEATH 5px sticker border MUST be caught!
        halo_canvas = np.zeros((256, 256, 4), dtype=np.uint8)
        cv2.circle(halo_canvas, (128, 130), 66, (110, 235, 110, 255), -1, cv2.LINE_AA)
        cv2.circle(halo_canvas, (128, 130), 62, (250, 251, 253, 255), -1, cv2.LINE_AA)
        halo_sticker = apply_sticker_outline_and_shadow(
            halo_canvas, inner_px=1.8, outer_px=3.2, add_shadow=False
        )
        halo_p = save_rgba(halo_sticker, tmp / "under_sticker_green_halo.png")
        r_halo = inspect_sprite(halo_p, grounded=False, target_baseline_y=None)
        assert not r_halo.passed and r_halo.chroma_green_spill_pixels > 50, (
            f"QC failed to detect under-sticker green halo: {r_halo}"
        )

        # 4d3) Chroma violet halo tucked UNDERNEATH 5px sticker border MUST be caught!
        vhalo_canvas = np.zeros((256, 256, 4), dtype=np.uint8)
        cv2.circle(vhalo_canvas, (128, 130), 66, (150, 95, 250, 255), -1, cv2.LINE_AA)
        cv2.circle(vhalo_canvas, (128, 130), 62, (250, 251, 253, 255), -1, cv2.LINE_AA)
        vhalo_sticker = apply_sticker_outline_and_shadow(
            vhalo_canvas, inner_px=1.8, outer_px=3.2, add_shadow=False
        )
        vhalo_p = save_rgba(vhalo_sticker, tmp / "under_sticker_violet_halo.png")
        r_vhalo = inspect_sprite(vhalo_p, grounded=False, target_baseline_y=None)
        assert not r_vhalo.passed and r_vhalo.chroma_violet_spill_pixels > 50, (
            f"QC failed to detect under-sticker violet halo: {r_vhalo}"
        )

        # 4d4) Clean white sprite with outer_px >= 3.4 (inner_px=0.9) MUST PASS 4-BG contrast (no false positive!)
        clean_white = np.zeros((256, 256, 4), dtype=np.uint8)
        cv2.circle(clean_white, (128, 128), 64, (250, 251, 253, 255), -1, cv2.LINE_AA)
        for opx in (3.4, 4.2):
            cw_sticker = apply_sticker_outline_and_shadow(
                clean_white, inner_px=0.9, outer_px=opx, add_shadow=False
            )
            cw_p = save_rgba(cw_sticker, tmp / f"clean_white_outer_{opx}.png")
            r_cw = inspect_sprite(cw_p, grounded=False, target_baseline_y=None)
            assert r_cw.passed, f"False positive on clean white sprite outer_px={opx}: {r_cw}"

        # 4d5) White sprite WITHOUT inner contour (inner_px=0) MUST STILL FAIL on #FFFFFF!
        no_inner = apply_sticker_outline_and_shadow(
            clean_white, inner_px=0.0, outer_px=3.4, add_shadow=False
        )
        no_inner_p = save_rgba(no_inner, tmp / "bad_white_no_inner.png")
        r_no_inner = inspect_sprite(no_inner_p, grounded=False, target_baseline_y=None)
        assert not r_no_inner.passed and r_no_inner.min_perimeter_contrast_4bg["#FFFFFF"] < 55.0

        # 4e) Trapped interior chroma-green pocket injection
        bad_pocket = load_rgba(proc_bunny)
        bad_pocket[130:136, 125:131, :] = (5, 250, 10, 255)
        bad_pocket_p = save_rgba(bad_pocket, tmp / "bad_pocket.png")
        r_pocket = inspect_sprite(bad_pocket_p, grounded=True, target_baseline_y=224)
        assert not r_pocket.passed and r_pocket.interior_chroma_pocket_pixels >= 25

        # 4f) Skin-wide asset audit + nonexistent & empty directory failure guards
        nonexistent_audit = audit_skin_assets(tmp / "does_not_exist_dir")
        assert (not nonexistent_audit["passed"]) and nonexistent_audit["files_checked"] == 0 and nonexistent_audit["failures"]
        empty_dir = tmp / "empty_skin_dir"
        empty_dir.mkdir()
        empty_audit = audit_skin_assets(empty_dir)
        assert (not empty_audit["passed"]) and empty_audit["files_checked"] == 0 and empty_audit["failures"]

        fake_skin = tmp / "fake_skin"
        (fake_skin / "rig" / "parts").mkdir(parents=True)
        (fake_skin / "props").mkdir(parents=True)
        save_rgba(load_rgba(proc_bunny), fake_skin / "rig" / "parts" / "head.png")
        save_rgba(load_rgba(proc_carrot), fake_skin / "props" / "carrot.png")
        ok_audit = audit_skin_assets(fake_skin)
        assert ok_audit["passed"] and ok_audit["files_checked"] == 2 and ok_audit["total_noise_pixels_lt_16"] == 0
        bad_part = load_rgba(proc_bunny)
        bad_part[5, 5, 3] = 7
        save_rgba(bad_part, fake_skin / "rig" / "parts" / "head_n.png")
        fail_audit = audit_skin_assets(fake_skin)
        assert (not fail_audit["passed"]) and fail_audit["total_noise_pixels_lt_16"] == 1

        # 5. character_pack.write_avatar 0-noise regression + write_pack empty acts / mirrorMap / sound_synth_preset
        avatar_out = tmp / "avatar_clean.png"
        write_avatar(load_rgba(proc_bunny), avatar_out, size=128)
        av_arr = load_rgba(avatar_out)
        assert av_arr.shape == (128, 128, 4)
        av_noise = int(np.sum((av_arr[..., 3] > 0) & (av_arr[..., 3] < ALPHA_CUTOFF_DEFAULT)))
        assert av_noise == 0, f"write_avatar produced {av_noise} edge noise pixels (<16)!"

        # 5b) write_pack with empty acts, non-directional idle (must strip stale mirrorMap), & explicit preset
        pack_dir = tmp / "mini_skin"
        generate_skin_sounds("dau", pack_dir / "sounds")
        frame_ok = load_rgba(proc_bunny)
        mini_frames = {st: {"S": [frame_ok, frame_ok]} for st in CANONICAL_STATES}
        mini_frames["walk"] = {v: [frame_ok, frame_ok] for v in CANONICAL_VIEWS_5}
        mini_fps = {st: 12.0 for st in CANONICAL_STATES}
        base_rig = json.loads((_THIS_DIR.parent.parent / "skins" / "mochi-cat" / "rig" / "rig.json").read_text(encoding="utf-8"))
        wp_res = write_pack(
            pack_dir,
            mini_frames,
            frame=256,
            baseline=224,
            fps=mini_fps,
            bones=base_rig["bones"],
            props={"bone.png": load_rgba(proc_carrot), "bone_icon.png": load_rgba(proc_carrot)},
            sound_synth_preset="dog",
            info={
                "id": "mini-pup",
                "tags": ["dog", "test"],
                "name": {"vi": "Cún Nhỏ", "en": "Mini Pup"},
                "description": {"vi": "Cún thử nghiệm.", "en": "Test puppy."},
                "accentColorHex": "#3A7CA8",
                "outlineTheme": {
                    "innerHex": "#2A303C",
                    "outerHex": "#FFFFFF",
                    "innerWidthPx": 1.5,
                    "outerWidthPx": 3,
                    "shadowRgba": "rgba(15, 23, 42, 0.16)",
                },
                "prop": {
                    "id": "bone",
                    "label": {"vi": "Xương", "en": "Bone"},
                    "icon": "props/bone_icon.png",
                    "sprite": "props/bone.png",
                    "displaySizePx": 32,
                    "anchor": {"x": 0.5, "y": 0.5},
                },
                "speechLines": {"vi": ["GÂU!"], "en": ["WOOF!"]},
            },
        )
        assert wp_res["acts"] is None
        mini_manifest = json.loads((pack_dir / "manifest.json").read_text(encoding="utf-8"))
        assert "acts" not in mini_manifest, "Empty acts block should be omitted from manifest.json"
        assert "mirrorMap" not in mini_manifest["animations"]["idle"], "Stale mirrorMap was not stripped from non-directional idle!"
        assert "mirrorMap" in mini_manifest["animations"]["walk"], "Directional walk should keep mirrorMap!"
        assert mini_manifest["soundSynthPreset"] == "dog"
        assert mini_manifest["companionOffsetPx"] == {"x": 30, "y": 4}
        assert DEFAULT_COMPANION_OFFSET_PX == {"x": 30, "y": 4}
        mini_atlas = json.loads((pack_dir / "atlas" / "atlas.json").read_text(encoding="utf-8"))
        assert mini_atlas["frames"]["idle"]["S"][0].get("trimmed") is True

        # 5c) inspect_paw_and_baseline enforces cursor-targeted SW clicks (BOTH LMB & RMB strike cursor side,
        # distinct arms, distinct MMB pounce-slam silhouette, and <=4px idle baseline drift)
        def _make_paw_frame(
            paw_blobs: list[tuple[int, int, int, tuple[int, int, int]]] | None = None,
            *,
            body_dx: int = 0,
            foot_y: int = 224,
        ) -> np.ndarray:
            arr = np.zeros((256, 256, 4), dtype=np.uint8)
            cv2.ellipse(arr, (128 + body_dx, foot_y - 44), (36, 44), 0, 0, 360, (240, 240, 245, 255), -1)
            for bx, by, rad, col in (paw_blobs or []):
                cv2.circle(arr, (bx, by), rad, (*col, 255), -1)
            return arr

        good_idle = _make_paw_frame()
        # LMB: left arm windup + forward-left strike onto cursor (x=72)
        good_lp_wind = _make_paw_frame([(108, 138, 18, (255, 190, 130))])
        good_lp_hit = _make_paw_frame([(72, 200, 20, (255, 180, 120))], body_dx=-6)
        # RMB: distinct right-arm cross-body windup + forward-inward strike onto SAME cursor side (x=78)
        good_rp_wind = _make_paw_frame([(90, 128, 18, (220, 170, 255)), (148, 165, 16, (235, 235, 240))])
        good_rp_hit = _make_paw_frame([(78, 196, 20, (220, 170, 255)), (104, 176, 16, (255, 210, 170))], body_dx=-4)
        # MMB: high rear-up + forward-left double-paw pounce-slam onto cursor
        good_bp_rear = _make_paw_frame([(92, 118, 22, (255, 160, 120)), (142, 118, 22, (255, 160, 120))], body_dx=-2)
        good_bp_slam = _make_paw_frame([(62, 204, 22, (255, 140, 100)), (88, 204, 22, (255, 140, 100))], body_dx=-10)
        # Buggy legacy RMB slapping away into empty right air (x=186 > idle_cx + 2px)
        bad_rp_away = _make_paw_frame([(186, 200, 20, (255, 180, 120))], body_dx=8)

        paw_ok = inspect_paw_and_baseline(
            frames_nested={
                "idle": {"S": [good_idle]},
                "left_paw": {"S": [good_idle, good_lp_wind, good_lp_hit, good_lp_hit, good_idle]},
                "right_paw": {"S": [good_idle, good_rp_wind, good_rp_hit, good_rp_hit, good_idle]},
                "both_paws": {"S": [good_idle, good_bp_rear, good_bp_slam, good_bp_slam, good_idle]},
            },
            baseline_y=224,
        )
        assert (
            paw_ok["passed"]
            and paw_ok["left_paw_dx"] <= 2.0
            and paw_ok["right_paw_dx"] <= 2.0
            and paw_ok["both_paws_dx"] <= 2.0
            and paw_ok["left_vs_right_diff"] >= 3.0
            and paw_ok["both_paws_distinct_diff"] >= 3.0
        ), paw_ok

        # Legacy outward-right RMB slap away from cursor MUST FAIL!
        paw_away_rmb = inspect_paw_and_baseline(
            frames_nested={
                "idle": {"S": [good_idle]},
                "left_paw": {"S": [good_idle, good_lp_wind, good_lp_hit, good_idle]},
                "right_paw": {"S": [good_idle, bad_rp_away, bad_rp_away, good_idle]},
                "both_paws": {"S": [good_idle, good_bp_rear, good_bp_slam, good_idle]},
            },
            baseline_y=224,
        )
        assert (not paw_away_rmb["passed"]) and paw_away_rmb["right_paw_dx"] > 2.0, paw_away_rmb

        # Cloned identical LMB & RMB MUST FAIL distinctness check!
        paw_cloned_lr = inspect_paw_and_baseline(
            frames_nested={
                "idle": {"S": [good_idle]},
                "left_paw": {"S": [good_idle, good_lp_wind, good_lp_hit, good_idle]},
                "right_paw": {"S": [good_idle, good_lp_wind, good_lp_hit, good_idle]},
                "both_paws": {"S": [good_idle, good_bp_rear, good_bp_slam, good_idle]},
            },
            baseline_y=224,
        )
        assert (not paw_cloned_lr["passed"]) and paw_cloned_lr["left_vs_right_diff"] == 0.0, paw_cloned_lr

        # both_paws alternating single-paw frames MUST FAIL distinctness check
        paw_dup_bp = inspect_paw_and_baseline(
            frames_nested={
                "idle": {"S": [good_idle]},
                "left_paw": {"S": [good_idle, good_lp_hit]},
                "right_paw": {"S": [good_idle, good_rp_hit]},
                "both_paws": {"S": [good_lp_hit, good_rp_hit]},
            },
            baseline_y=224,
        )
        assert (not paw_dup_bp["passed"]) and paw_dup_bp["both_paws_distinct_diff"] == 0.0

        # Idle baseline drift (+12px, like unfixed paw-*) MUST FAIL baseline check
        sunk_idle = _make_paw_frame(foot_y=236)
        paw_sunk = inspect_paw_and_baseline(
            frames_nested={
                "idle": {"S": [sunk_idle]},
                "left_paw": {"S": [sunk_idle, good_lp_hit]},
                "right_paw": {"S": [sunk_idle, good_rp_hit]},
                "both_paws": {"S": [sunk_idle, good_bp_slam]},
            },
            baseline_y=224,
        )
        assert (not paw_sunk["passed"]) and abs(paw_sunk["baseline_drift_px"]) >= 10

        # Skin-dir mode end-to-end check on a packed trimmed atlas in tmp
        paw_skin_dir = tmp / "paw_qc_skin"
        pack_core_spec_atlas(
            "paw-qc-skin",
            {
                "idle": {"S": [good_idle]},
                "left_paw": {"S": [good_idle, good_lp_wind, good_lp_hit, good_lp_hit, good_idle]},
                "right_paw": {"S": [good_idle, good_rp_wind, good_rp_hit, good_rp_hit, good_idle]},
                "both_paws": {"S": [good_idle, good_bp_rear, good_bp_slam, good_bp_slam, good_idle]},
            },
            paw_skin_dir / "atlas",
            trim_pad=4,
        )
        paw_dir_qc = inspect_paw_and_baseline(paw_skin_dir)
        assert paw_dir_qc["passed"], f"Expected packed skin-dir paw+baseline QC PASS, got: {paw_dir_qc}"

        # Live regression check on BOTH Track A flagship skins (snowball & mochi-cat)
        for flagship_id in ("snowball", "mochi-cat"):
            f_qc = inspect_paw_and_baseline(_THIS_DIR.parent.parent / "skins" / flagship_id)
            assert f_qc["passed"], f"Expected skins/{flagship_id} cursor-targeted paw+baseline QC PASS, got: {f_qc}"

        # 6. skin_builder._pack_trimmed edge cases + pack_act_atlas empty guard + bake_canonical_acts
        # 6a) Wide/short single frame (30x245 visible on 256x256 with pad=6) must NOT broadcast ValueError
        wide_frame = np.zeros((256, 256, 4), dtype=np.uint8)
        wide_frame[100:130, 5:250] = (200, 120, 80, 255)
        # 6b) All-transparent frame must NOT crash on xs.min()
        empty_frame = np.zeros((256, 256, 4), dtype=np.uint8)
        # 6c) Mismatched 192x192 frame must resize cleanly to frame_size=256
        mismatch_frame = np.zeros((192, 192, 4), dtype=np.uint8)
        mismatch_frame[40:140, 40:140] = (90, 180, 240, 255)
        sheet_t, fj_t = _pack_trimmed(
            [
                ("idle", "S", 0, wide_frame),
                ("idle", "S", 1, empty_frame),
                ("idle", "S", 2, mismatch_frame),
            ],
            frame_size=256,
            baseline_y=224,
            pad=6,
        )
        assert sheet_t.shape[1] >= 245 + 12
        for rect in fj_t["idle"]["S"]:
            assert rect["trimmed"] is True
            assert rect["sourceW"] == 256 and rect["sourceH"] == 256
            assert rect["w"] >= 1 and rect["h"] >= 1

        # 6d) pack_core_spec_atlas with trim_pad writes "trimmed": True in atlas.json
        trimmed_dir = tmp / "trimmed_atlas"
        pack_core_spec_atlas("trim-check", {"idle": {"S": [wide_frame, empty_frame]}}, trimmed_dir, trim_pad=6)
        trimmed_doc = json.loads((trimmed_dir / "atlas.json").read_text(encoding="utf-8"))
        _assert_atlas_schema_compliant(trimmed_doc)
        assert all(f.get("trimmed") is True for f in trimmed_doc["frames"]["idle"]["S"])

        # 6e) pack_act_atlas rejects empty acts cleanly
        try:
            pack_act_atlas("empty-acts", {}, tmp / "empty_acts_atlas", frame_size=256, baseline_y=224)
            raise AssertionError("Expected ValueError on empty acts in pack_act_atlas")
        except ValueError:
            pass

        # 6f) Reusable bake_canonical_acts + pack_acts_for_skin produce all 7 clean acts
        keyed_bunny, _ = remove_background(load_rgba(raw_bunny), mode="green", protect_white=True)
        acts_baked = bake_canonical_acts({v: keyed_bunny for v in CANONICAL_VIEWS_5})
        assert set(acts_baked.keys()) == set(CANONICAL_ACTS)
        assert set(acts_baked["pounce"].keys()) == set(CANONICAL_VIEWS_5)
        for act_id, views in acts_baked.items():
            for v, seq in views.items():
                for fr in seq:
                    a = fr[..., 3]
                    assert int(np.sum((a > 0) & (a < ALPHA_CUTOFF_DEFAULT))) == 0, f"Noise in act {act_id}/{v}"
                    assert not (a[0, :].any() or a[-1, :].any() or a[:, 0].any() or a[:, -1].any()), (
                        f"Clipping in act {act_id}/{v}"
                    )
        acts_meta, acts_manifest = pack_acts_for_skin("acts-check", acts_baked, tmp / "acts_pack", pad=4)
        assert set(acts_manifest["clips"].keys()) == set(CANONICAL_ACTS)
        assert acts_manifest["clips"]["pounce"]["directional"] is True
        assert acts_manifest["clips"]["pet"]["loop"] is True
        acts_json_doc = json.loads(Path(acts_meta["jsonPath"]).read_text(encoding="utf-8"))
        assert acts_json_doc["frames"]["pet"]["S"][0]["trimmed"] is True

        # 7. Clean-room sound synthesis test across ALL 7 species banks
        expected_banks = {"snowball", "mochi-cat", "muc", "com", "que", "khoai", "dau"}
        assert expected_banks.issubset(set(SKIN_SOUND_BANKS.keys()))
        bank_hashes: dict[str, str] = {}
        voice_hashes: dict[str, str] = {}
        purr_hashes: dict[str, str] = {}
        sleep_hashes: dict[str, str] = {}
        for sid in sorted(expected_banks):
            snd_dir = tmp / "sounds" / sid
            snd_manifest = generate_skin_sounds(sid, snd_dir)
            assert len(snd_manifest) == 12, f"{sid}: expected 12 cues, got {len(snd_manifest)}"
            h_bank = hashlib.sha256()
            for item in sorted(snd_manifest, key=lambda x: str(x["cue"])):
                cue = str(item["cue"])
                assert abs(int(item["first_sample"])) <= 16, f"Start click in {sid}/{cue}: {item}"
                assert abs(int(item["last_sample"])) <= 16, f"End click in {sid}/{cue}: {item}"
                wav_path = Path(str(item["path"]))
                wav_bytes = wav_path.read_bytes()
                cue_hash = hashlib.sha256(wav_bytes).hexdigest()
                h_bank.update(cue.encode("utf-8") + wav_bytes)
                if cue == "voice":
                    voice_hashes[sid] = cue_hash
                elif cue == "purr_turn":
                    purr_hashes[sid] = cue_hash
                elif cue == "sleep":
                    sleep_hashes[sid] = cue_hash
                with wave.open(str(wav_path), "rb") as wf:
                    assert wf.getnchannels() == 1 and wf.getsampwidth() == 2 and wf.getframerate() == 44100
                    pcm = np.frombuffer(wf.readframes(wf.getnframes()), dtype="<i2")
                    assert pcm.size > 0
                    peak_abs = int(np.max(np.abs(pcm.astype(np.int32))))
                    assert peak_abs < 32767, f"Clipping in {sid}/{cue}: peak={peak_abs}"
                    rms = float(np.sqrt(np.mean(pcm.astype(np.float64) ** 2)))
                    assert rms > 400.0, f"Near-silent cue {sid}/{cue}: rms={rms:.1f}"
            bank_hashes[sid] = h_bank.hexdigest()

        assert len(set(bank_hashes.values())) == len(expected_banks), f"Duplicate sound bank hashes: {bank_hashes}"
        assert len(set(voice_hashes.values())) == len(expected_banks), f"Duplicate voice.wav hashes: {voice_hashes}"
        assert len(set(purr_hashes.values())) == len(expected_banks), f"Duplicate purr_turn.wav hashes: {purr_hashes}"
        assert bank_hashes["com"] != bank_hashes["snowball"]
        assert bank_hashes["muc"] != bank_hashes["mochi-cat"]
        assert sleep_hashes["dau"] != sleep_hashes["muc"] and sleep_hashes["dau"] != sleep_hashes["mochi-cat"]

        # 8. CLI graceful error handling & subcommand regressions
        cli_py = str(_THIS_DIR / "cli.py")
        # 8a) generate --decompose missing --source
        p_dec = subprocess.run([sys.executable, "-B", cli_py, "generate", "--decompose", "--out", str(tmp / "dec"), "--yes"], capture_output=True, text=True)
        assert p_dec.returncode == 2 and "[ERROR]" in p_dec.stderr and "Traceback" not in p_dec.stderr
        # 8b) generate dry-run missing --prompt and --pose MUST fail before estimate
        p_noprompt = subprocess.run([sys.executable, "-B", cli_py, "generate", "--out", str(tmp / "x.png")], capture_output=True, text=True)
        assert p_noprompt.returncode == 2 and "[ERROR]" in p_noprompt.stderr and "Traceback" not in p_noprompt.stderr
        # 8c) 0-byte corrupt image
        zero_img = tmp / "zero.png"
        zero_img.write_bytes(b"")
        p_zero = subprocess.run([sys.executable, "-B", cli_py, "process", "--input", str(zero_img), "--output", str(tmp / "zero_out.png")], capture_output=True, text=True)
        assert p_zero.returncode == 2 and "[ERROR]" in p_zero.stderr and "Traceback" not in p_zero.stderr
        # 8d) all-white image (protected by protect_white)
        white_img = save_rgba(np.full((64, 64, 4), 255, dtype=np.uint8), tmp / "all_white.png")
        p_wht = subprocess.run([sys.executable, "-B", cli_py, "process", "--input", str(white_img), "--output", str(tmp / "wht_out.png")], capture_output=True, text=True)
        assert p_wht.returncode == 2 and "[ERROR]" in p_wht.stderr and "Traceback" not in p_wht.stderr
        # 8e) all-transparent image
        empty_img = save_rgba(np.zeros((64, 64, 4), dtype=np.uint8), tmp / "all_empty.png")
        p_emp = subprocess.run([sys.executable, "-B", cli_py, "process", "--input", str(empty_img), "--output", str(tmp / "emp_out.png")], capture_output=True, text=True)
        assert p_emp.returncode == 2 and "[ERROR]" in p_emp.stderr and "Traceback" not in p_emp.stderr
        # 8f) qc --skin-dir nonexistent MUST exit 1 with passed: false
        p_qc_miss = subprocess.run([sys.executable, "-B", cli_py, "qc", "--skin-dir", str(tmp / "nonexistent_skin")], capture_output=True, text=True)
        assert p_qc_miss.returncode == 1
        qc_miss_doc = json.loads(p_qc_miss.stdout)
        assert qc_miss_doc["passed"] is False and qc_miss_doc["files_checked"] == 0
        # 8g) sounds --skin dau works via dynamic SKIN_SOUND_BANKS choices
        p_snd = subprocess.run([sys.executable, "-B", cli_py, "sounds", "--skin", "dau", "--out-dir", str(tmp / "cli_dau")], capture_output=True, text=True)
        assert p_snd.returncode == 0, f"cli sounds --skin dau failed: {p_snd.stderr}"
        assert len(list((tmp / "cli_dau").glob("*.wav"))) == 12
        # 8h) cli pack emits atlas.schema.json-compliant atlas.json
        cli_pack_in = tmp / "cli_pack_in"
        cli_pack_in.mkdir()
        shutil.copyfile(proc_bunny, cli_pack_in / "idle_S_00.png")
        shutil.copyfile(proc_bunny, cli_pack_in / "walk_W_00.png")
        p_pack = subprocess.run(
            [sys.executable, "-B", cli_py, "pack", "--input-dir", str(cli_pack_in), "--out-dir", str(tmp / "cli_pack_out"), "--skin-id", "cli-test"],
            capture_output=True,
            text=True,
        )
        assert p_pack.returncode == 0, f"cli pack failed: {p_pack.stderr}"
        _assert_atlas_schema_compliant(json.loads((tmp / "cli_pack_out" / "atlas.json").read_text(encoding="utf-8")))

        print(
            "ALL PET-FORGE SELF-TESTS PASSED "
            "(clean pipeline + 9 injected-defect catches + trimmed/acts/avatar/schema guards "
            "+ 7x12=84 distinct clean-room WAVs + 8 CLI guards)."
        )
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


if __name__ == "__main__":
    run_all_tests()
