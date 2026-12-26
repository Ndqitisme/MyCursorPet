"""Pet-Forge CLI — concise command-line tool for generating, post-processing, packing,
QC-checking, and synthesizing sounds for MyCursorPet skins.

Usage examples:
  python tools/pet-forge/cli.py estimate --single 16 --decomp 2 --layers 5
  python tools/pet-forge/cli.py generate --skin snowball --pose master_idle --out skins/snowball/raw/master_idle.png
  python tools/pet-forge/cli.py process --input raw/master_idle.png --output processed/master_idle.png
  python tools/pet-forge/cli.py parts --sheet raw/parts_sheet.png --out-dir skins/snowball/rig/parts
  python tools/pet-forge/cli.py pack --input-dir skins/snowball/processed --out-dir skins/snowball/atlas
  python tools/pet-forge/cli.py qc --input-dir skins/snowball/processed --report qc.json --proof proof.png
  python tools/pet-forge/cli.py sounds --skin snowball --out-dir skins/snowball/sounds
"""

from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

from PIL import UnidentifiedImageError

# Allow running directly as `python tools/pet-forge/cli.py`
_THIS_DIR = Path(__file__).resolve().parent
if str(_THIS_DIR) not in sys.path:
    sys.path.insert(0, str(_THIS_DIR))

from gemini_nb3_driver import (
    SNOWBALL_PHASE0_PROMPTS,
    MissingApiKeyError,
    NanoBanana3Driver,
    NanoBananaApiError,
    estimate_batch_calls,
    has_api_key,
)
from postprocess import (
    ProcessConfig,
    compose_rig_preview,
    extract_parts_from_sheet,
    pack_sprite_atlas,
    process_sprite,
)
from qc_check import audit_skin_assets, run_qc_suite
from sound_synth import SKIN_SOUND_BANKS, generate_skin_sounds

BUILTIN_BUILD_SKINS = ("snowball", "mochi-cat", "muc", "com", "que", "khoai", "dau")


def _cmd_estimate(args: argparse.Namespace) -> int:
    est = estimate_batch_calls(
        single_image_calls=args.single,
        layer_decomp_calls=args.decomp,
        layers_per_decomp=args.layers,
        image_size=args.size,
    )
    print(json.dumps(est.to_dict(), indent=2, ensure_ascii=False))
    return 0


def _cmd_generate(args: argparse.Namespace) -> int:
    prompt = args.prompt.strip() if args.prompt else ""
    if args.decompose:
        if not args.source:
            print("[ERROR] --decompose requires --source <image_path>.", file=sys.stderr)
            return 2
    else:
        if not prompt and args.pose:
            preset = SNOWBALL_PHASE0_PROMPTS.get(args.pose)
            if not preset:
                print(
                    f"[ERROR] Unknown pose preset {args.pose!r}. Available: {sorted(SNOWBALL_PHASE0_PROMPTS.keys())}",
                    file=sys.stderr,
                )
                return 2
            prompt = preset["prompt"]
        if not prompt:
            print(
                "[ERROR] Provide either --prompt or --pose (or use --decompose --source <image_path>).",
                file=sys.stderr,
            )
            return 2

    if not args.yes:
        est = estimate_batch_calls(
            single_image_calls=0 if args.decompose else 1,
            layer_decomp_calls=1 if args.decompose else 0,
            layers_per_decomp=args.layers,
            image_size=args.size,
        )
        print("Pre-flight estimate (pass --yes to execute live API call):")
        print(json.dumps(est.to_dict(), indent=2, ensure_ascii=False))
        print(f"GEMINI_API_KEY configured: {has_api_key()}")
        return 0

    driver = NanoBanana3Driver()
    try:
        if args.decompose:
            res = driver.decompose_layers(
                source_image=args.source,
                output_dir=args.out,
                layer_count=args.layers,
                prompt=prompt or None,
                image_size=args.size,
                thinking_level=args.thinking,
            )
        else:
            res = driver.generate_transparent_sprite(
                prompt=prompt,
                output_path=args.out,
                image_size=args.size,
                thinking_level=args.thinking,
                background=args.background,
                reference_images=args.ref or None,
            )
    except (MissingApiKeyError, NanoBananaApiError) as exc:
        print(f"[ERROR] {exc}", file=sys.stderr)
        return 2

    print(
        json.dumps(
            {
                "outputs": [str(p) for p in res.output_paths],
                "interaction_id": res.interaction_id,
                "transport": res.transport,
            },
            indent=2,
            ensure_ascii=False,
        )
    )
    return 0


def _cmd_process(args: argparse.Namespace) -> int:
    cfg = ProcessConfig(
        canvas_size=args.canvas,
        baseline_y=args.baseline_y,
        max_height_ratio=args.max_height_ratio,
        max_width_ratio=args.max_width_ratio,
        chroma_mode=args.chroma,
        protect_white=not args.allow_white_bg,
        alpha_cutoff=args.alpha_cutoff,
        inner_hex=args.inner_hex,
        inner_px=args.inner_px,
        outer_hex=args.outer_hex,
        outer_px=args.outer_px,
        add_shadow=not args.no_shadow,
        anchor_mode="center" if args.center else "baseline",
    )
    in_path = Path(args.input)
    out_path = Path(args.output)
    if in_path.is_dir():
        out_path.mkdir(parents=True, exist_ok=True)
        reports = []
        for png in sorted(in_path.glob("*.png")):
            reports.append(process_sprite(png, out_path / png.name, cfg))
        print(json.dumps({"processed": len(reports), "items": reports}, indent=2, ensure_ascii=False))
    else:
        res = process_sprite(in_path, out_path, cfg)
        print(json.dumps(res, indent=2, ensure_ascii=False))
    return 0


def _cmd_parts(args: argparse.Namespace) -> int:
    names = [s.strip() for s in args.names.split(",") if s.strip()] if args.names else None
    res = extract_parts_from_sheet(
        args.sheet,
        args.out_dir,
        expected_names=names,
        chroma_mode=args.chroma,
        inner_px=args.inner_px,
    )
    if args.assemble_out:
        res["assembled"] = compose_rig_preview(
            args.out_dir,
            args.assemble_out,
            show_bones=args.show_bones,
        )
    print(json.dumps(res, indent=2, ensure_ascii=False))
    return 0


def _cmd_pack(args: argparse.Namespace) -> int:
    in_dir = Path(args.input_dir)
    pngs = sorted(in_dir.glob("*.png"))
    if not pngs:
        print(f"[ERROR] No PNG files found in {in_dir}", file=sys.stderr)
        return 1
    frames = [(p.stem, p) for p in pngs]
    skin_id = args.skin_id or (in_dir.parent.name if in_dir.name in ("processed", "frames", "raw") else in_dir.name)
    res = pack_sprite_atlas(
        frames,
        args.out_dir,
        atlas_name=args.name,
        frame_width=args.frame_size,
        frame_height=args.frame_size,
        baseline_y=args.baseline_y,
        skin_id=skin_id or "custom-skin",
    )
    print(json.dumps(res, indent=2, ensure_ascii=False))
    return 0


def _cmd_qc(args: argparse.Namespace) -> int:
    if args.skin_dir:
        audit = audit_skin_assets(args.skin_dir)
        if args.report:
            rp = Path(args.report)
            rp.parent.mkdir(parents=True, exist_ok=True)
            rp.write_text(json.dumps(audit, indent=2, ensure_ascii=False), encoding="utf-8")
        print(json.dumps(audit, indent=2, ensure_ascii=False))
        return 0 if audit["passed"] else 1

    entries = []
    prop_stems = {s.strip() for s in (args.props or "").split(",") if s.strip()}
    for target in args.inputs:
        p = Path(target)
        if p.is_dir():
            for png in sorted(p.glob("*.png")):
                entries.append(
                    {
                        "label": png.stem,
                        "path": png,
                        "grounded": png.stem not in prop_stems,
                    }
                )
        else:
            entries.append(
                {
                    "label": p.stem,
                    "path": p,
                    "grounded": p.stem not in prop_stems,
                }
            )
    if not entries:
        print("[ERROR] No PNG inputs provided for QC.", file=sys.stderr)
        return 1

    parts_strip = None
    if args.parts_dir and Path(args.parts_dir).is_dir():
        parts_strip = [(p.stem, p) for p in sorted(Path(args.parts_dir).glob("*.png"))]
        if args.bones_preview and Path(args.bones_preview).is_file():
            parts_strip.append(("show_bones", Path(args.bones_preview)))

    summary = run_qc_suite(
        entries,
        report_json_path=args.report,
        proof_png_path=args.proof,
        proof_title=args.title,
        parts_strip=parts_strip,
        baseline_y=args.baseline_y,
        canvas_size=args.canvas,
    )
    print(json.dumps(summary, indent=2, ensure_ascii=False))
    return 0 if summary["overall_status"] == "PASS" else 1


def _cmd_sounds(args: argparse.Namespace) -> int:
    manifest = generate_skin_sounds(args.skin, args.out_dir)
    print(json.dumps({"skin": args.skin, "sounds": manifest}, indent=2, ensure_ascii=False))
    return 0


def _cmd_build(args: argparse.Namespace) -> int:
    if args.skin in ("snowball", "all"):
        from build_snowball import build_snowball
        build_snowball()
    if args.skin in ("mochi-cat", "all"):
        from build_mochi_cat import build_mochi_cat
        build_mochi_cat()
    if args.skin == "all":
        from build_muc import CHARACTERS, build_character
        for sid in CHARACTERS:
            build_character(sid)
    elif args.skin not in ("snowball", "mochi-cat"):
        from build_muc import CHARACTERS, build_character
        if args.skin not in CHARACTERS:
            raise ValueError(f"Unknown build skin {args.skin!r}. Available: {sorted(CHARACTERS.keys())}")
        build_character(args.skin)
    return 0


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        prog="pet-forge",
        description="MyCursorPet asset forge (Nano Banana 3 + post-processing + QC + atlas + sounds)",
    )
    sub = parser.add_subparsers(dest="command", required=True)

    p_est = sub.add_parser("estimate", help="Estimate Nano Banana 3 API calls & billed outputs")
    p_est.add_argument("--single", type=int, default=4)
    p_est.add_argument("--decomp", type=int, default=1)
    p_est.add_argument("--layers", type=int, default=5)
    p_est.add_argument("--size", default="2K", choices=["1K", "2K", "4K", "8K"])
    p_est.set_defaults(func=_cmd_estimate)

    p_gen = sub.add_parser("generate", help="Generate sprite or decompose layers via Nano Banana 3 v1beta")
    p_gen.add_argument("--pose", choices=sorted(SNOWBALL_PHASE0_PROMPTS.keys()))
    p_gen.add_argument("--prompt", default="")
    p_gen.add_argument("--ref", action="append", help="Reference image path (repeatable)")
    p_gen.add_argument("--out", required=True, help="Output PNG path or layer directory")
    p_gen.add_argument("--decompose", action="store_true", help="Run 3-6 layer decomposition instead")
    p_gen.add_argument("--source", help="Source PNG for --decompose")
    p_gen.add_argument("--layers", type=int, default=5)
    p_gen.add_argument("--size", default="2K", choices=["1K", "2K", "4K", "8K"])
    p_gen.add_argument("--thinking", default="high", choices=["minimal", "medium", "high"])
    p_gen.add_argument("--background", default="transparent", choices=["transparent", "opaque", "auto"])
    p_gen.add_argument("--yes", action="store_true", help="Confirm live API execution (default is dry-run estimate)")
    p_gen.set_defaults(func=_cmd_generate)

    p_proc = sub.add_parser("process", help="Key, de-spill, anchor baseline, outline & shadow sprites")
    p_proc.add_argument("--input", required=True, help="Input PNG file or directory")
    p_proc.add_argument("--output", required=True, help="Output PNG file or directory")
    p_proc.add_argument("--canvas", type=int, default=256)
    p_proc.add_argument("--baseline-y", type=int, default=224)
    p_proc.add_argument("--max-height-ratio", type=float, default=0.78)
    p_proc.add_argument("--max-width-ratio", type=float, default=0.78)
    p_proc.add_argument("--chroma", default="auto", choices=["auto", "rgba", "green", "violet", "blue", "checkerboard", "none"])
    p_proc.add_argument("--allow-white-bg", action="store_true")
    p_proc.add_argument("--alpha-cutoff", type=int, default=16)
    p_proc.add_argument("--inner-hex", default="#2A303C")
    p_proc.add_argument("--inner-px", type=float, default=1.8)
    p_proc.add_argument("--outer-hex", default="#FFFFFF")
    p_proc.add_argument("--outer-px", type=float, default=3.2)
    p_proc.add_argument("--no-shadow", action="store_true")
    p_proc.add_argument("--center", action="store_true", help="Center prop instead of grounding to baseline")
    p_proc.set_defaults(func=_cmd_process)

    p_parts = sub.add_parser("parts", help="Slice modular rig parts from sheet & optionally assemble preview")
    p_parts.add_argument("--sheet", required=True)
    p_parts.add_argument("--out-dir", required=True)
    p_parts.add_argument("--names", default="head,ear_l,ear_r,body,paw_l,paw_r,tail")
    p_parts.add_argument("--chroma", default="auto", choices=["auto", "rgba", "green", "violet", "blue", "checkerboard", "none"])
    p_parts.add_argument("--inner-px", type=float, default=1.4)
    p_parts.add_argument("--assemble-out", help="Optional path to save seam-free assembled rig preview")
    p_parts.add_argument("--show-bones", action="store_true")
    p_parts.set_defaults(func=_cmd_parts)

    p_pack = sub.add_parser("pack", help="Pack processed PNG frames into PNG + WebP + atlas.json")
    p_pack.add_argument("--input-dir", required=True)
    p_pack.add_argument("--out-dir", required=True)
    p_pack.add_argument("--name", default="atlas")
    p_pack.add_argument("--skin-id", default="", help="Skin ID for atlas.json (defaults to folder name)")
    p_pack.add_argument("--frame-size", type=int, default=256)
    p_pack.add_argument("--baseline-y", type=int, default=224)
    p_pack.set_defaults(func=_cmd_pack)

    p_qc = sub.add_parser("qc", help="Run automated QC & generate 4-background proof sheet")
    p_qc.add_argument("inputs", nargs="*", help="PNG files or directories to inspect")
    p_qc.add_argument("--skin-dir", help="Audit all runtime PNGs (rig/parts, props, avatar, atlas) in a skin pack")
    p_qc.add_argument("--props", default="carrot_prop", help="Comma-separated stems not requiring ground baseline")
    p_qc.add_argument("--parts-dir", help="Optional modular parts dir to show in bottom strip of proof")
    p_qc.add_argument("--bones-preview", help="Optional Show-Bones rig preview PNG to append to parts strip")
    p_qc.add_argument("--report", help="Output qc_report.json path")
    p_qc.add_argument("--proof", help="Output 4-background proof PNG path")
    p_qc.add_argument("--title", default="Snowball Phase 0 — 4-Background Proof (48px · 64px · 192px)")
    p_qc.add_argument("--baseline-y", type=int, default=224)
    p_qc.add_argument("--canvas", type=int, default=256)
    p_qc.set_defaults(func=_cmd_qc)

    p_snd = sub.add_parser("sounds", help="Synthesize clean WAV sound effects for a skin")
    p_snd.add_argument("--skin", default="snowball", choices=sorted(SKIN_SOUND_BANKS.keys()))
    p_snd.add_argument("--out-dir", required=True)
    p_snd.set_defaults(func=_cmd_sounds)

    p_bld = sub.add_parser("build", help="Build & core-spec-validate full skin pack(s)")
    p_bld.add_argument("--skin", default="all", choices=[*BUILTIN_BUILD_SKINS, "all"])
    p_bld.set_defaults(func=_cmd_build)

    return parser


def main(argv: list[str] | None = None) -> int:
    parser = build_parser()
    args = parser.parse_args(argv)
    try:
        return int(args.func(args))
    except (
        FileNotFoundError,
        UnidentifiedImageError,
        ValueError,
        OSError,
        MissingApiKeyError,
        NanoBananaApiError,
    ) as exc:
        print(f"[ERROR] {exc}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
