#!/usr/bin/env python3
"""
Builds a compact, content-addressed `skins.mcpk` archive for the Windows single-file
executable from the repository's master `skins/` directory WITHOUT modifying any source skin.

Compression strategy (all decoded with pure .NET 10 stdlib + BrotliStream, zero external DLLs):
- Atlases & props: pre-sized via exact premultiplied INTER_AREA to Windows' runtime pixel budget
  (MaxTotalAtlasPixels = 1_520_000), quantized to 256-color RGBA palette (codec=2 PalettedImageBrotli)
  with premultiplied BGRA palette ready for 1-instruction/pixel runtime blitting.
- WAV audio: SHA-256 deduplicated across skins + lossless 16-bit delta-PCM byteplane split + Brotli
  (codec=3 DeltaPcmWavBrotli), bit-for-bit identical to source WAVs.
- JSON contracts: minified UTF-8 + Brotli (codec=1).
"""

from __future__ import annotations

import argparse
import glob
import hashlib
import io
import json
import math
import os
import struct
import sys
from pathlib import Path

import brotli
import cv2
import numpy as np
from PIL import Image

MAGIC = b"MCPK"
VERSION = 1

CODEC_RAW = 0
CODEC_BROTLI = 1
CODEC_PALETTED_IMAGE_BROTLI = 2
CODEC_DELTA_PCM_WAV_BROTLI = 3

# Must stay in sync with apps/desktop-win/Skin/SkinLoader.cs
ATLAS_DETAIL = 1.45
MIN_ATLAS_PIXELS = 450_000
MAX_TOTAL_ATLAS_PIXELS = 1_520_000
TARGET_MAX_PET_PX = 256.0
PROP_MAX_PIXELS = 128 * 128


def write_7bit_str(buf: bytearray, text: str) -> None:
    raw = text.encode("utf-8")
    n = len(raw)
    while True:
        b = n & 0x7F
        n >>= 7
        if n:
            buf.append(b | 0x80)
        else:
            buf.append(b)
            break
    buf.extend(raw)


def premul_area_resize(im_rgba: Image.Image, dw: int, dh: int) -> Image.Image:
    sw, sh = im_rgba.size
    if sw == dw and sh == dh:
        arr = np.asarray(im_rgba, dtype=np.uint8).copy()
        arr[arr[..., 3] == 0, :3] = 0
        return Image.fromarray(arr, "RGBA")

    arr = np.asarray(im_rgba, dtype=np.float32)
    alpha = arr[..., 3:4] / 255.0
    pm = np.empty_like(arr)
    pm[..., :3] = arr[..., :3] * alpha
    pm[..., 3:4] = arr[..., 3:4]

    pm_res = cv2.resize(pm, (dw, dh), interpolation=cv2.INTER_AREA)
    out = np.zeros((dh, dw, 4), dtype=np.uint8)
    aa = np.clip(np.round(pm_res[..., 3]), 0, 255).astype(np.uint8)
    out[..., 3] = aa
    mask = aa > 0
    denom = np.maximum(pm_res[..., 3][mask], 1e-6)
    for c in range(3):
        ch = np.zeros((dh, dw), dtype=np.float32)
        ch[mask] = pm_res[..., c][mask] * (255.0 / denom)
        out[..., c] = np.clip(np.round(ch), 0, 255).astype(np.uint8)
    return Image.fromarray(out, "RGBA")


def encode_paletted_image(im_rgba: Image.Image, max_pixels: int, brotli_quality: int) -> tuple[bytes, int, int]:
    sw, sh = im_rgba.size
    if sw * sh > max_pixels and max_pixels > 0:
        sc = math.sqrt(max_pixels / (sw * sh))
        dw = max(1, round(sw * sc))
        dh = max(1, round(sh * sc))
    else:
        dw, dh = sw, sh

    im_res = premul_area_resize(im_rgba, dw, dh)
    im_q = im_res.quantize(colors=256, method=Image.Quantize.FASTOCTREE, dither=Image.Dither.NONE)

    pal_rgba = im_q.getpalette("RGBA") or []
    pal_count = min(256, len(pal_rgba) // 4)
    if pal_count == 0:
        pal_count = 1
        pal_rgba = [0, 0, 0, 0]

    # Store palette already premultiplied in BGRA order so C# decodes 1 uint32 per pixel!
    pal_premul_bgra = bytearray(pal_count * 4)
    for i in range(pal_count):
        r = pal_rgba[i * 4 + 0]
        g = pal_rgba[i * 4 + 1]
        b = pal_rgba[i * 4 + 2]
        a = pal_rgba[i * 4 + 3]
        if a == 255:
            pal_premul_bgra[i * 4 + 0] = b
            pal_premul_bgra[i * 4 + 1] = g
            pal_premul_bgra[i * 4 + 2] = r
            pal_premul_bgra[i * 4 + 3] = 255
        elif a > 0:
            pal_premul_bgra[i * 4 + 0] = (b * a + 127) // 255
            pal_premul_bgra[i * 4 + 1] = (g * a + 127) // 255
            pal_premul_bgra[i * 4 + 2] = (r * a + 127) // 255
            pal_premul_bgra[i * 4 + 3] = a

    indices = im_q.tobytes()
    assert len(indices) == dw * dh, f"Unexpected index length {len(indices)} vs {dw*dh}"
    raw_payload = struct.pack("<HHH", dw, dh, pal_count) + bytes(pal_premul_bgra) + indices
    comp = brotli.compress(raw_payload, quality=brotli_quality)
    return comp, len(raw_payload), CODEC_PALETTED_IMAGE_BROTLI


def encode_wav_lossless(wav_bytes: bytes, brotli_quality: int) -> tuple[bytes, int, int]:
    # Parse RIFF WAV to check if 16-bit PCM; if so, use lossless delta + byteplane split + Brotli
    if len(wav_bytes) >= 44 and wav_bytes[:4] == b"RIFF" and wav_bytes[8:12] == b"WAVE":
        offset = 12
        bits_per_sample = 0
        audio_format = 0
        data_offset = -1
        data_size = 0
        while offset + 8 <= len(wav_bytes):
            chunk_id = wav_bytes[offset : offset + 4]
            chunk_size = struct.unpack_from("<I", wav_bytes, offset + 4)[0]
            offset += 8
            if offset + chunk_size > len(wav_bytes):
                break
            if chunk_id == b"fmt " and chunk_size >= 16:
                audio_format, _ch, _sr, _br, _ba, bits_per_sample = struct.unpack_from("<HHIIHH", wav_bytes, offset)
            elif chunk_id == b"data":
                data_offset = offset
                data_size = chunk_size
                break
            offset += chunk_size + (chunk_size & 1)

        if audio_format == 1 and bits_per_sample == 16 and data_offset > 0 and data_size >= 4 and (data_size % 2 == 0):
            header = wav_bytes[:data_offset]
            tail = wav_bytes[data_offset + data_size :]
            pcm = np.frombuffer(wav_bytes[data_offset : data_offset + data_size], dtype="<i2")
            sample_count = len(pcm)
            deltas = np.empty_like(pcm)
            deltas[0] = pcm[0]
            deltas[1:] = (pcm[1:].astype(np.int32) - pcm[:-1].astype(np.int32)).astype(np.int16)
            u = deltas.view(np.uint8)
            lo = u[0::2].tobytes()
            hi = u[1::2].tobytes()
            raw_payload = struct.pack("<III", len(header), sample_count, len(tail)) + header + hi + lo + tail
            comp = brotli.compress(raw_payload, quality=brotli_quality)
            return comp, len(raw_payload), CODEC_DELTA_PCM_WAV_BROTLI

    comp = brotli.compress(wav_bytes, quality=brotli_quality)
    if len(comp) < len(wav_bytes):
        return comp, len(wav_bytes), CODEC_BROTLI
    return wav_bytes, len(wav_bytes), CODEC_RAW


def compute_desired_atlas_pixels(atlas_obj: dict | None) -> int:
    if not atlas_obj:
        return 0
    aw = int(atlas_obj.get("atlasWidth", 0))
    ah = int(atlas_obj.get("atlasHeight", 0))
    if aw <= 0 or ah <= 0:
        return 0
    fw = int(atlas_obj.get("frameWidth", 256))
    fh = int(atlas_obj.get("frameHeight", 256))
    native = aw * ah
    shrink = TARGET_MAX_PET_PX / max(1, max(fw, fh))
    wanted = int(native * shrink * shrink * ATLAS_DETAIL)
    return min(native, max(MIN_ATLAS_PIXELS, wanted))


def is_stale(skins_dir: Path, output_path: Path, script_path: Path) -> bool:
    if not output_path.exists():
        return True
    out_mtime = output_path.stat().st_mtime
    if script_path.stat().st_mtime > out_mtime:
        return True
    for root, dirs, files in os.walk(skins_dir):
        dirs[:] = [d for d in dirs if d not in ("raw", "processed", "preview") and not d.startswith(".")]
        for f in files:
            if f.endswith((".webp", ".petpack")):
                continue
            p = Path(root) / f
            if p.stat().st_mtime > out_mtime:
                return True
    return False


def build_pack(skins_dir: Path, output_path: Path, brotli_quality: int = 9, if_stale: bool = False) -> None:
    script_path = Path(__file__).resolve()
    if if_stale and not is_stale(skins_dir, output_path, script_path):
        print(f"[build_win_skinpack] Up-to-date: {output_path} ({output_path.stat().st_size / 1048576:.2f} MiB)")
        return

    manifest_paths = sorted(glob.glob(str(skins_dir / "*" / "manifest.json")))
    if not manifest_paths:
        raise RuntimeError(f"No skin manifests found in {skins_dir}")

    # Deduplicated blob pool: key = (codec, sha256(comp_bytes)) -> blob_index
    blobs: list[tuple[bytes, int, int]] = []  # (comp_bytes, raw_len, codec)
    blob_dedup: dict[tuple[int, str], int] = {}

    def add_blob(comp_bytes: bytes, raw_len: int, codec: int) -> int:
        key = (codec, hashlib.sha256(comp_bytes).hexdigest())
        existing = blob_dedup.get(key)
        if existing is not None:
            return existing
        idx = len(blobs)
        blobs.append((comp_bytes, raw_len, codec))
        blob_dedup[key] = idx
        return idx

    def add_json_blob(obj: dict) -> int:
        raw = json.dumps(obj, separators=(",", ":"), ensure_ascii=False).encode("utf-8")
        comp = brotli.compress(raw, quality=brotli_quality)
        if len(comp) < len(raw):
            return add_blob(comp, len(raw), CODEC_BROTLI)
        return add_blob(raw, len(raw), CODEC_RAW)

    skins_records: list[dict] = []

    for mpath_str in manifest_paths:
        mpath = Path(mpath_str)
        sdir = mpath.parent
        manifest = json.loads(mpath.read_text(encoding="utf-8"))
        sid = str(manifest.get("id") or sdir.name)
        name_obj = manifest.get("name") or {}
        desc_obj = manifest.get("description") or {}

        entries: list[tuple[str, int]] = []
        entries.append(("manifest.json", add_json_blob(manifest)))

        # Atlas & acts atlas
        atlas_rel = (manifest.get("atlasPath") or "atlas/atlas.json").replace("\\", "/")
        atlas_path = sdir / atlas_rel
        atlas_obj = json.loads(atlas_path.read_text(encoding="utf-8")) if atlas_path.exists() else None

        acts_rel = ((manifest.get("acts") or {}).get("atlasPath") or "").replace("\\", "/")
        acts_path = (sdir / acts_rel) if acts_rel else None
        acts_obj = json.loads(acts_path.read_text(encoding="utf-8")) if (acts_path and acts_path.exists()) else None

        main_wanted = compute_desired_atlas_pixels(atlas_obj)
        acts_wanted = compute_desired_atlas_pixels(acts_obj)
        total_wanted = main_wanted + acts_wanted
        main_budget, acts_budget = main_wanted, acts_wanted
        if total_wanted > MAX_TOTAL_ATLAS_PIXELS:
            ratio = MAX_TOTAL_ATLAS_PIXELS / total_wanted
            main_budget = max(MIN_ATLAS_PIXELS // 2, int(main_wanted * ratio))
            acts_budget = max(MIN_ATLAS_PIXELS // 2, MAX_TOTAL_ATLAS_PIXELS - main_budget) if acts_wanted > 0 else 0

        for rel_json, obj, budget in [(atlas_rel, atlas_obj, main_budget), (acts_rel, acts_obj, acts_budget)]:
            if not obj or not rel_json:
                continue
            entries.append((rel_json, add_json_blob(obj)))
            img_name = obj.get("imagePng")
            if img_name and budget > 0:
                json_dir_rel = str(Path(rel_json).parent).replace("\\", "/")
                img_rel = f"{json_dir_rel}/{img_name}" if json_dir_rel and json_dir_rel != "." else img_name
                img_path = sdir / img_rel
                if img_path.exists():
                    with Image.open(img_path) as im:
                        comp, raw_len, codec = encode_paletted_image(im.convert("RGBA"), budget, brotli_quality)
                    entries.append((img_rel, add_blob(comp, raw_len, codec)))

        # Prop sprite
        prop_rel = ((manifest.get("prop") or {}).get("sprite") or "").replace("\\", "/")
        if prop_rel:
            prop_path = sdir / prop_rel
            if prop_path.exists():
                with Image.open(prop_path) as im:
                    comp, raw_len, codec = encode_paletted_image(im.convert("RGBA"), PROP_MAX_PIXELS, brotli_quality)
                entries.append((prop_rel, add_blob(comp, raw_len, codec)))

        # Sounds (deduplicated across skins!)
        for _cue, srel in sorted((manifest.get("sounds") or {}).items()):
            srel_norm = str(srel).replace("\\", "/")
            spath = sdir / srel_norm
            if spath.exists():
                comp, raw_len, codec = encode_wav_lossless(spath.read_bytes(), brotli_quality)
                entries.append((srel_norm, add_blob(comp, raw_len, codec)))

        skins_records.append({
            "id": sid,
            "nameVi": str(name_obj.get("vi") or name_obj.get("en") or sid),
            "nameEn": str(name_obj.get("en") or name_obj.get("vi") or sid),
            "descVi": str(desc_obj.get("vi") or desc_obj.get("en") or ""),
            "descEn": str(desc_obj.get("en") or desc_obj.get("vi") or ""),
            "entries": entries,
        })

    # Lay out file: [18-byte header][blob data][compressed directory]
    header_size = 4 + 2 + 4 + 4 + 4
    offsets: list[int] = []
    cur = header_size
    for comp_bytes, _raw_len, _codec in blobs:
        offsets.append(cur)
        cur += len(comp_bytes)
    dir_offset = cur

    dir_buf = bytearray()
    dir_buf.extend(struct.pack("<I", len(blobs)))
    for i, (comp_bytes, raw_len, codec) in enumerate(blobs):
        dir_buf.extend(struct.pack("<IIIB", offsets[i], len(comp_bytes), raw_len, codec))

    dir_buf.extend(struct.pack("<H", len(skins_records)))
    for rec in skins_records:
        write_7bit_str(dir_buf, rec["id"])
        write_7bit_str(dir_buf, rec["nameVi"])
        write_7bit_str(dir_buf, rec["nameEn"])
        write_7bit_str(dir_buf, rec["descVi"])
        write_7bit_str(dir_buf, rec["descEn"])
        dir_buf.extend(struct.pack("<H", len(rec["entries"])))
        for rel_path, blob_idx in rec["entries"]:
            write_7bit_str(dir_buf, rel_path)
            dir_buf.extend(struct.pack("<I", blob_idx))

    dir_raw = bytes(dir_buf)
    dir_comp = brotli.compress(dir_raw, quality=brotli_quality)

    output_path.parent.mkdir(parents=True, exist_ok=True)
    tmp_path = output_path.with_suffix(output_path.suffix + ".tmp")
    with open(tmp_path, "wb") as f:
        f.write(struct.pack("<4sHIII", MAGIC, VERSION, dir_offset, len(dir_comp), len(dir_raw)))
        for comp_bytes, _raw_len, _codec in blobs:
            f.write(comp_bytes)
        f.write(dir_comp)
    os.replace(tmp_path, output_path)

    total_bytes = output_path.stat().st_size
    print(
        f"[build_win_skinpack] Packed {len(skins_records)} skins ({len(blobs)} unique blobs) -> "
        f"{output_path} ({total_bytes / 1048576:.2f} MiB)"
    )


def main() -> int:
    parser = argparse.ArgumentParser(description="Build compact skins.mcpk for MyCursorPet Windows")
    parser.add_argument("--skins", required=True, help="Source skins directory")
    parser.add_argument("--output", required=True, help="Output .mcpk path")
    parser.add_argument("--quality", type=int, default=9, help="Brotli quality (1..11, default 9)")
    parser.add_argument("--if-stale", action="store_true", help="Skip rebuild if output is newer than all inputs")
    args = parser.parse_args()

    build_pack(Path(args.skins), Path(args.output), brotli_quality=args.quality, if_stale=args.if_stale)
    return 0


if __name__ == "__main__":
    sys.exit(main())
