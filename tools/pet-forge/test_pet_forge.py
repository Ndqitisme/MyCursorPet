"""Self-tests for Pet-Forge (verifying injected defects are caught and clean pipelines pass)."""

from __future__ import annotations

import json
import os
import shutil
import sys
import tempfile
import wave
from pathlib import Path

import cv2
import numpy as np
from PIL import Image

_THIS_DIR = Path(__file__).resolve().parent
if str(_THIS_DIR) not in sys.path:
    sys.path.insert(0, str(_THIS_DIR))

from gemini_nb3_driver import (
    MissingApiKeyError,
    NanoBanana3Driver,
    estimate_batch_calls,
    get_api_key,
)
from postprocess import (
    ProcessConfig,
    compose_rig_preview,
    extract_parts_from_sheet,
    load_rgba,
    pack_sprite_atlas,
    process_sprite,
    remove_background,
    save_rgba,
)
from qc_check import audit_skin_assets, inspect_sprite, run_qc_suite
from sound_synth import generate_skin_sounds


def _make_synthetic_bunny_on_chroma(bg_rgb: tuple[int, int, int] = (0, 255, 0)) -> np.ndarray:
    """Create a realistic synthetic anti-aliased white bunny on solid chroma background."""
    img = np.zeros((512, 512, 4), dtype=np.uint8)
    img[..., :3] = bg_rgb
    img[..., 3] = 255
    bgr = img[..., :3][:, :, ::-1].copy()

    # Draw fluffy white bunny silhouette with soft anti-aliased edge on chroma background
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


def run_all_tests() -> None:
    tmp = Path(tempfile.mkdtemp(prefix="pet_forge_test_"))
    try:
        # 1. Driver security, estimate, and payload tests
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

        # 2. White background protection test
        white_bg = np.full((64, 64, 4), 255, dtype=np.uint8)
        try:
            remove_background(white_bg, mode="auto", protect_white=True)
            raise AssertionError("Expected ValueError protecting white fur against white background keying")
        except ValueError:
            pass

        # 3. End-to-end chroma green white bunny + violet carrot + parts + rig + atlas + QC
        raw_bunny = save_rgba(_make_synthetic_bunny_on_chroma((0, 255, 0)), tmp / "raw_bunny.png")
        raw_carrot = save_rgba(_make_synthetic_carrot_on_violet(), tmp / "raw_carrot.png")
        raw_parts = save_rgba(_make_synthetic_parts_sheet(), tmp / "raw_parts.png")

        proc_bunny = tmp / "processed" / "master_idle.png"
        proc_carrot = tmp / "processed" / "carrot_prop.png"
        meta_b = process_sprite(raw_bunny, proc_bunny, ProcessConfig())
        assert meta_b["baseline_error_px"] <= 1, f"Baseline drift too high: {meta_b}"

        meta_c = process_sprite(raw_carrot, proc_carrot, ProcessConfig(anchor_mode="center", add_shadow=False))
        # Verify green carrot leaves survived royal-violet chroma keying!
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

        # Atlas packing (PNG + WebP + JSON)
        atlas_meta = pack_sprite_atlas(
            [("master_idle", proc_bunny), ("carrot_prop", proc_carrot)],
            tmp / "atlas",
        )
        assert Path(atlas_meta["png"]).is_file()
        assert Path(atlas_meta["webp"]).is_file()
        atlas_doc = json.loads(Path(atlas_meta["json"]).read_text(encoding="utf-8"))
        assert atlas_doc["baselineY"] == 224 and len(atlas_doc["frames"]) == 2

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

        # 4. Injected defect tests: prove QC ACTUALLY CATCHES bugs!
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

        # 4e) Trapped interior chroma-green pocket injection (e.g. armpit/prop hole)
        bad_pocket = load_rgba(proc_bunny)
        bad_pocket[130:136, 125:131, :] = (5, 250, 10, 255)
        bad_pocket_p = save_rgba(bad_pocket, tmp / "bad_pocket.png")
        r_pocket = inspect_sprite(bad_pocket_p, grounded=True, target_baseline_y=224)
        assert not r_pocket.passed and r_pocket.interior_chroma_pocket_pixels >= 25

        # 4f) Skin-wide rig/parts & props alpha<16 audit (V2R1 permanent regression guard!)
        fake_skin = tmp / "fake_skin"
        (fake_skin / "rig" / "parts").mkdir(parents=True)
        (fake_skin / "props").mkdir(parents=True)
        save_rgba(load_rgba(proc_bunny), fake_skin / "rig" / "parts" / "head.png")
        save_rgba(load_rgba(proc_carrot), fake_skin / "props" / "carrot.png")
        ok_audit = audit_skin_assets(fake_skin)
        assert ok_audit["passed"] and ok_audit["files_checked"] == 2 and ok_audit["total_noise_pixels_lt_16"] == 0
        # Inject 1 stray alpha=7 pixel into rig/parts/head_n.png and prove audit catches it!
        bad_part = load_rgba(proc_bunny)
        bad_part[5, 5, 3] = 7
        save_rgba(bad_part, fake_skin / "rig" / "parts" / "head_n.png")
        fail_audit = audit_skin_assets(fake_skin)
        assert (not fail_audit["passed"]) and fail_audit["total_noise_pixels_lt_16"] == 1

        # 5. Sound synthesis test (valid WAV + zero start/end clicks)
        snd_manifest = generate_skin_sounds("snowball", tmp / "sounds")
        assert len(snd_manifest) >= 12
        for item in snd_manifest:
            assert abs(int(item["first_sample"])) <= 32, f"Start click detected: {item}"
            assert abs(int(item["last_sample"])) <= 32, f"End click detected: {item}"
            with wave.open(str(item["path"]), "rb") as wf:
                assert wf.getnchannels() == 1 and wf.getsampwidth() == 2 and wf.getframerate() == 44100

        # 6. CLI graceful error handling (B17): clean [ERROR] + non-zero exit, ZERO raw Python Traceback
        import subprocess
        cli_py = str(_THIS_DIR / "cli.py")
        # 6a) generate --decompose missing --source
        p_dec = subprocess.run([sys.executable, cli_py, "generate", "--decompose", "--out", str(tmp / "dec"), "--yes"], capture_output=True, text=True)
        assert p_dec.returncode == 2 and "[ERROR]" in p_dec.stderr and "Traceback" not in p_dec.stderr
        # 6b) 0-byte corrupt image
        zero_img = tmp / "zero.png"
        zero_img.write_bytes(b"")
        p_zero = subprocess.run([sys.executable, cli_py, "process", "--input", str(zero_img), "--output", str(tmp / "zero_out.png")], capture_output=True, text=True)
        assert p_zero.returncode == 2 and "[ERROR]" in p_zero.stderr and "Traceback" not in p_zero.stderr
        # 6c) all-white image (protected by protect_white)
        white_img = save_rgba(np.full((64, 64, 4), 255, dtype=np.uint8), tmp / "all_white.png")
        p_wht = subprocess.run([sys.executable, cli_py, "process", "--input", str(white_img), "--output", str(tmp / "wht_out.png")], capture_output=True, text=True)
        assert p_wht.returncode == 2 and "[ERROR]" in p_wht.stderr and "Traceback" not in p_wht.stderr
        # 6d) all-transparent image
        empty_img = save_rgba(np.zeros((64, 64, 4), dtype=np.uint8), tmp / "all_empty.png")
        p_emp = subprocess.run([sys.executable, cli_py, "process", "--input", str(empty_img), "--output", str(tmp / "emp_out.png")], capture_output=True, text=True)
        assert p_emp.returncode == 2 and "[ERROR]" in p_emp.stderr and "Traceback" not in p_emp.stderr

        print("ALL PET-FORGE SELF-TESTS PASSED (clean pipeline + 5 injected-defect catches + 12 WAV cues + 4 CLI error guards).")
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


if __name__ == "__main__":
    run_all_tests()
