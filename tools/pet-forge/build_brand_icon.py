#!/usr/bin/env python3
"""
MyCursorPet Unified Brand Icon Builder & Validator.

Generates the canonical MyCursorPet brand app icon from a single pure-vector SVG master
(with optical micro-size tuning for <= 24px), rasterizes lossless RGBA masters via
Chromium's Skia engine over a loopback 127.0.0.1 bridge, cleans alpha (< 16 -> 0),
packages valid Windows multi-size .ico and Apple .icns containers, distributes icons
to all platforms (Windows, macOS, Web Studio, Chrome/Edge Extension), and produces a
4-background multi-size QC proof board.

Usage:
    python tools/pet-forge/build_brand_icon.py [--qc-out <path.png>]
"""

from __future__ import annotations

import argparse
import base64
import http.server
import io
import json
import math
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import threading
import urllib.parse
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

REPO_ROOT = Path(__file__).resolve().parents[2]


def find_chromium_executable() -> str:
    candidates = [
        os.environ.get("CHROME_PATH", ""),
        r"C:\Program Files\Google\Chrome\Application\chrome.exe",
        r"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
        os.path.expandvars(r"%LOCALAPPDATA%\Google\Chrome\Application\chrome.exe"),
        r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
        r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
        "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
        shutil.which("google-chrome") or "",
        shutil.which("chromium") or "",
        shutil.which("msedge") or "",
    ]
    for c in candidates:
        if c and Path(c).is_file():
            return c
    raise FileNotFoundError("Could not locate Chrome or Edge executable for Skia SVG rasterization.")


def squircle_path(cx: float, cy: float, r: float, n: float = 4.8, steps: int = 220) -> str:
    """Continuous Apple-style superellipse path (C2 smooth corners)."""
    pts: list[str] = []
    for i in range(steps):
        t = 2.0 * math.pi * i / steps
        ct, st = math.cos(t), math.sin(t)
        x = cx + math.copysign(abs(ct) ** (2.0 / n), ct) * r
        y = cy + math.copysign(abs(st) ** (2.0 / n), st) * r
        pts.append(f"{x:.2f},{y:.2f}")
    return "M " + " L ".join(pts) + " Z"


def rounded_polygon_path(points: list[tuple[float, float]], radii: list[float]) -> str:
    """C1-smooth rounded polygon with exact tangent continuity and zero tip kinks."""
    count = len(points)
    parts: list[str] = []
    for i in range(count):
        p_prev = points[(i - 1) % count]
        p_curr = points[i]
        p_next = points[(i + 1) % count]
        r = radii[i]
        v1x, v1y = p_prev[0] - p_curr[0], p_prev[1] - p_curr[1]
        v2x, v2y = p_next[0] - p_curr[0], p_next[1] - p_curr[1]
        l1, l2 = math.hypot(v1x, v1y), math.hypot(v2x, v2y)
        u1x, u1y = v1x / l1, v1y / l1
        u2x, u2y = v2x / l2, v2y / l2
        eff_r = min(r, l1 * 0.42, l2 * 0.42)
        ax, ay = p_curr[0] + u1x * eff_r, p_curr[1] + u1y * eff_r
        bx, by = p_curr[0] + u2x * eff_r, p_curr[1] + u2y * eff_r
        parts.append(("M " if i == 0 else "L ") + f"{ax:.2f} {ay:.2f}")
        parts.append(f"Q {p_curr[0]:.2f} {p_curr[1]:.2f} {bx:.2f} {by:.2f}")
    parts.append("Z")
    return " ".join(parts)


# Iconic Cursor-Pet mascot geometry (in 1024x1024 optical space, centered nicely)
CURSOR_PTS = [
    (204.0, 214.0),  # 0: crisp rounded tip
    (762.0, 486.0),  # 1: clean sleek right wing (sits cleanly below ears)
    (562.0, 550.0),  # 2: inner right notch
    (664.0, 764.0),  # 3: tail bottom-right
    (544.0, 818.0),  # 4: tail bottom-left
    (444.0, 606.0),  # 5: inner left notch
    (294.0, 756.0),  # 6: clean left wing
]
CURSOR_RADII = [34.0, 46.0, 20.0, 54.0, 54.0, 20.0, 46.0]
CURSOR_PATH = rounded_polygon_path(CURSOR_PTS, CURSOR_RADII)

# Universal cute pet ears perched cleanly along the upper cursor slope
EAR_L_OUTER = "M 416 344 C 402 226, 444 146, 502 158 C 554 168, 570 262, 538 390 Z"
# Tapered rounded pink inner hollow resting strictly above the cursor's diagonal edge (zero flat cutoff!)
EAR_L_INNER = "M 446 312 C 442 246, 464 202, 494 208 C 522 214, 530 262, 514 334 C 504 352, 452 332, 446 312 Z"

EAR_R_OUTER = "M 552 400 C 606 286, 692 224, 744 258 C 792 290, 762 396, 672 476 Z"
EAR_R_INNER = "M 594 390 C 632 320, 684 284, 712 302 C 736 318, 716 376, 666 426 C 648 440, 586 410, 594 390 Z"


def build_brand_svg(
    *,
    variant: str = "master",
    squircle_radius: float = 486.0,
    opaque_full_bleed: bool = False,
) -> str:
    """
    Build canonical SVG source for MyCursorPet brand icon.

    variant:
      - 'master': Canonical full-detail studio icon (32px..1024px & favicon.svg)
      - 'micro':  Optical small-size master (16px, 20px, 24px) — bolder silhouette contrast,
                  slightly larger eyes, omits 1px sub-pixel sparkle speck so 16x16 stays razor-sharp.
      - 'macos':  macOS Dock HIG safe-area squircle (~85% optical size, clean crisp alpha).
    """
    micro = variant == "micro"
    uid = f"mcp_{variant}_{'op' if opaque_full_bleed else 'tr'}"

    if variant == "macos":
        sq_r = 436.0
        scale = 0.897
    else:
        sq_r = squircle_radius
        scale = 1.045 if micro else 1.0

    sq_main = squircle_path(512.0, 512.0, sq_r, n=4.8)
    sq_bevel = squircle_path(512.0, 512.0, sq_r - 10.0, n=4.8)

    stroke_w = 54 if micro else 32
    mascot_transform = "" if abs(scale - 1.0) < 1e-4 else f' transform="translate(512 512) scale({scale:.4f}) translate(-512 -512)"'

    if opaque_full_bleed:
        badge_bg = f'''
  <rect x="0" y="0" width="1024" height="1024" fill="url(#bg_{uid})"/>
  <rect x="0" y="0" width="1024" height="1024" fill="url(#topLight_{uid})"/>'''
    else:
        badge_bg = f'''
  <g clip-path="url(#sqClip_{uid})">
    <path d="{sq_main}" fill="url(#bg_{uid})"/>
    <path d="{sq_main}" fill="url(#topLight_{uid})"/>
    <path d="{sq_bevel}" fill="none" stroke="url(#bevel_{uid})" stroke-width="20"/>
    <path d="{sq_main}" fill="none" stroke="url(#edge_{uid})" stroke-width="10"/>
  </g>'''

    if micro:
        face_svg = '''
      <g transform="translate(446, 492) rotate(14)">
        <ellipse cx="-64" cy="-4" rx="35" ry="40" fill="#1B1E28"/>
        <ellipse cx="56" cy="-4" rx="35" ry="40" fill="#1B1E28"/>
        <ellipse cx="-4" cy="24" rx="19" ry="13" fill="#EF5680"/>
      </g>'''
        sparkle_svg = ""
    else:
        face_svg = '''
      <g transform="translate(446, 492) rotate(14)">
        <ellipse cx="-64" cy="-6" rx="28" ry="33" fill="#1D202A"/>
        <circle cx="-73" cy="-17" r="10.5" fill="#FFFFFF"/>
        <circle cx="-55" cy="5" r="4.5" fill="#FFFFFF" opacity="0.88"/>
        <ellipse cx="56" cy="-6" rx="28" ry="33" fill="#1D202A"/>
        <circle cx="47" cy="-17" r="10.5" fill="#FFFFFF"/>
        <circle cx="65" cy="5" r="4.5" fill="#FFFFFF" opacity="0.88"/>
        <ellipse cx="-108" cy="28" rx="28" ry="15" fill="#FF8BA7" opacity="0.68"/>
        <ellipse cx="100" cy="28" rx="28" ry="15" fill="#FF8BA7" opacity="0.68"/>
        <ellipse cx="-4" cy="14" rx="13.5" ry="9.5" fill="#F25D85"/>
        <path d="M -30 30 Q -17 46 -4 32 Q 9 46 22 30" fill="none" stroke="#1D202A" stroke-width="11.5" stroke-linecap="round" stroke-linejoin="round"/>
      </g>'''
        sparkle_svg = f'''
    <g filter="url(#sparkGlow_{uid})">
      <path d="M 812 152 C 818 198, 826 206, 872 212 C 826 218, 818 226, 812 272 C 806 226, 798 218, 752 212 C 798 206, 806 198, 812 152 Z" fill="#FFFDF6"/>
      <circle cx="716" cy="168" r="14" fill="#FFFDF6" opacity="0.92"/>
    </g>'''

    return f'''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1024 1024" width="1024" height="1024">
  <defs>
    <linearGradient id="bg_{uid}" x1="12%" y1="4%" x2="88%" y2="96%">
      <stop offset="0%" stop-color="#FFD048"/>
      <stop offset="38%" stop-color="#F5B025"/>
      <stop offset="78%" stop-color="#F57316"/>
      <stop offset="100%" stop-color="#DF510B"/>
    </linearGradient>
    <radialGradient id="topLight_{uid}" cx="24%" cy="16%" r="58%">
      <stop offset="0%" stop-color="#FFF5C2" stop-opacity="0.45"/>
      <stop offset="60%" stop-color="#FFCA4B" stop-opacity="0.06"/>
      <stop offset="100%" stop-color="#DF510B" stop-opacity="0"/>
    </radialGradient>
    <linearGradient id="bevel_{uid}" x1="0%" y1="0%" x2="0%" y2="100%">
      <stop offset="0%" stop-color="#FFFFFF" stop-opacity="0.62"/>
      <stop offset="22%" stop-color="#FFFFFF" stop-opacity="0.08"/>
      <stop offset="78%" stop-color="#8A2D04" stop-opacity="0.05"/>
      <stop offset="100%" stop-color="#8A2D04" stop-opacity="0.34"/>
    </linearGradient>
    <linearGradient id="edge_{uid}" x1="0%" y1="0%" x2="0%" y2="100%">
      <stop offset="0%" stop-color="#E59812" stop-opacity="0.88"/>
      <stop offset="50%" stop-color="#DC650E" stop-opacity="0.74"/>
      <stop offset="100%" stop-color="#A83806" stop-opacity="0.86"/>
    </linearGradient>
    <linearGradient id="ceramic_{uid}" x1="16%" y1="10%" x2="84%" y2="92%">
      <stop offset="0%" stop-color="#FFFFFF"/>
      <stop offset="58%" stop-color="#FFFDFB"/>
      <stop offset="86%" stop-color="#F5EFE7"/>
      <stop offset="100%" stop-color="#E7DDD0"/>
    </linearGradient>
    <linearGradient id="earCoat_{uid}" x1="20%" y1="0%" x2="80%" y2="100%">
      <stop offset="0%" stop-color="#FFFFFF"/>
      <stop offset="72%" stop-color="#FAF4EC"/>
      <stop offset="100%" stop-color="#EADFD2"/>
    </linearGradient>
    <linearGradient id="earPink_{uid}" x1="20%" y1="0%" x2="80%" y2="100%">
      <stop offset="0%" stop-color="#FFB4C7"/>
      <stop offset="100%" stop-color="#F16A90"/>
    </linearGradient>
    <filter id="drop_{uid}" x="-18%" y="-14%" width="140%" height="146%">
      <feDropShadow dx="0" dy="26" stdDeviation="20" flood-color="#7A2402" flood-opacity="0.40"/>
      <feDropShadow dx="0" dy="9" stdDeviation="6" flood-color="#7A2402" flood-opacity="0.22"/>
    </filter>
    <filter id="sparkGlow_{uid}" x="-35%" y="-35%" width="170%" height="170%">
      <feDropShadow dx="0" dy="5" stdDeviation="8" flood-color="#9A3604" flood-opacity="0.26"/>
    </filter>
    <clipPath id="sqClip_{uid}">
      <path d="{sq_main}"/>
    </clipPath>
    <clipPath id="curClip_{uid}">
      <path d="{CURSOR_PATH}"/>
    </clipPath>
  </defs>
{badge_bg}
  <g{mascot_transform}>
    <g filter="url(#drop_{uid})">
      <path d="{EAR_L_OUTER}" fill="#202430" stroke="#202430" stroke-width="{stroke_w}" stroke-linejoin="round"/>
      <path d="{EAR_R_OUTER}" fill="#202430" stroke="#202430" stroke-width="{stroke_w}" stroke-linejoin="round"/>
      <path d="{CURSOR_PATH}" fill="#202430" stroke="#202430" stroke-width="{stroke_w + 2}" stroke-linejoin="round" stroke-linecap="round"/>

      <path d="{EAR_L_OUTER}" fill="url(#earCoat_{uid})"/>
      <path d="{EAR_R_OUTER}" fill="url(#earCoat_{uid})"/>
      <path d="{EAR_L_INNER}" fill="url(#earPink_{uid})"/>
      <path d="{EAR_R_INNER}" fill="url(#earPink_{uid})"/>

      <path d="{CURSOR_PATH}" fill="url(#ceramic_{uid})"/>
      <g clip-path="url(#curClip_{uid})">
        <path d="{CURSOR_PATH}" fill="none" stroke="#FFFFFF" stroke-width="22" opacity="0.88"/>
        <path d="M 566 554 L 670 768 C 634 822, 570 832, 536 804" fill="none" stroke="#FFE0B5" stroke-width="16" opacity="0.52"/>
      </g>
{face_svg}
    </g>
{sparkle_svg}
  </g>
</svg>
'''


def rasterize_svgs_via_chrome(svg_map: dict[str, tuple[str, int]]) -> dict[str, Image.Image]:
    """Rasterize SVG strings to lossless RGBA PIL images using Chromium Skia over 127.0.0.1."""
    chrome = find_chromium_executable()
    results: dict[str, Image.Image] = {}
    errors: list[str] = []
    done_event = threading.Event()

    items = [
        {
            "name": name,
            "size": size,
            "dataUrl": "data:image/svg+xml;base64," + base64.b64encode(svg.encode("utf-8")).decode("ascii"),
        }
        for name, (svg, size) in svg_map.items()
    ]

    html_doc = f"""<!doctype html>
<html><head><meta charset="utf-8"></head><body style="margin:0;background:transparent;">
<script>
const ITEMS = {json.dumps(items)};
async function run() {{
  for (const item of ITEMS) {{
    const img = new Image();
    img.width = item.size;
    img.height = item.size;
    await new Promise((res, rej) => {{ img.onload = res; img.onerror = rej; img.src = item.dataUrl; }});
    const canvas = document.createElement('canvas');
    canvas.width = item.size;
    canvas.height = item.size;
    const ctx = canvas.getContext('2d');
    ctx.clearRect(0, 0, item.size, item.size);
    ctx.drawImage(img, 0, 0, item.size, item.size);
    const blob = await new Promise(r => canvas.toBlob(r, 'image/png'));
    await fetch('/upload?name=' + encodeURIComponent(item.name), {{ method: 'POST', body: blob }});
  }}
  await fetch('/done', {{ method: 'POST' }});
}}
run().catch(e => fetch('/err', {{ method: 'POST', body: String(e) }}));
</script></body></html>"""

    class Handler(http.server.BaseHTTPRequestHandler):
        def log_message(self, fmt, *args):
            pass

        def do_GET(self):
            body = html_doc.encode("utf-8")
            self.send_response(200)
            self.send_header("Content-Type", "text/html; charset=utf-8")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)

        def do_POST(self):
            length = int(self.headers.get("Content-Length", "0"))
            data = self.rfile.read(length)
            parsed = urllib.parse.urlparse(self.path)
            if parsed.path == "/upload":
                name = urllib.parse.parse_qs(parsed.query)["name"][0]
                results[name] = Image.open(io.BytesIO(data)).convert("RGBA")
            elif parsed.path == "/err":
                errors.append(data.decode("utf-8", "replace"))
                done_event.set()
            elif parsed.path == "/done":
                done_event.set()
            self.send_response(200)
            self.end_headers()

    server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler)
    port = server.server_address[1]
    threading.Thread(target=server.serve_forever, daemon=True).start()

    try:
        with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as ud:
            proc = subprocess.Popen(
                [
                    chrome,
                    "--headless=new",
                    "--disable-gpu",
                    "--no-sandbox",
                    "--no-first-run",
                    "--disable-crash-reporter",
                    "--disable-breakpad",
                    f"--user-data-dir={ud}",
                    "--virtual-time-budget=20000",
                    f"http://127.0.0.1:{port}/render.html",
                ],
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
            )
            ok = done_event.wait(timeout=25)
            try:
                if os.name == "nt":
                    subprocess.run(
                        ["taskkill", "/T", "/F", "/PID", str(proc.pid)],
                        stdout=subprocess.DEVNULL,
                        stderr=subprocess.DEVNULL,
                        check=False,
                    )
                else:
                    proc.terminate()
                proc.wait(timeout=5)
            except Exception:
                proc.kill()
            if not ok or errors:
                raise RuntimeError(f"Chrome Skia rasterization failed: ok={ok}, errors={errors}")
    finally:
        server.shutdown()
        server.server_close()

    if set(results.keys()) != set(svg_map.keys()):
        raise RuntimeError(f"Missing rasterized outputs: expected {sorted(svg_map)}, got {sorted(results)}")
    return results


def clean_alpha_fringe(img: Image.Image, threshold: int = 16) -> Image.Image:
    """Zero out any sub-threshold alpha (< 16) fringe pixels for razor-clean edges."""
    arr = np.array(img.convert("RGBA"), dtype=np.uint8)
    mask = arr[:, :, 3] < threshold
    arr[mask] = [0, 0, 0, 0]
    return Image.fromarray(arr, "RGBA")


def make_downscaled(master_2048: Image.Image, size: int) -> Image.Image:
    """High-quality area/Lanczos downscale from 2048px supersampled master + fringe cleanup."""
    if master_2048.size == (size, size):
        return clean_alpha_fringe(master_2048)
    resized = master_2048.resize((size, size), Image.Resampling.LANCZOS)
    return clean_alpha_fringe(resized)


def make_dimmed_paused(img: Image.Image) -> Image.Image:
    """Preview helper matching our Windows/macOS dimmed paused tray appearance."""
    arr = np.array(img.convert("RGBA"), dtype=np.float32)
    lum = 0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2]
    for c in range(3):
        arr[:, :, c] = arr[:, :, c] * 0.42 + lum * 0.58
    arr[:, :, 3] = arr[:, :, 3] * 0.52
    return Image.fromarray(np.clip(np.round(arr), 0, 255).astype(np.uint8), "RGBA")


def encode_png_bytes(img: Image.Image) -> bytes:
    buf = io.BytesIO()
    img.save(buf, format="PNG", optimize=True)
    return buf.getvalue()


def encode_ico_dib_entry(img: Image.Image) -> bytes:
    """Encode a 32-bit BGRA DIB + 1bpp AND mask entry for maximum Windows & browser ICO compatibility."""
    rgba = img.convert("RGBA")
    w, h = rgba.size
    arr = np.array(rgba, dtype=np.uint8)

    # BITMAPINFOHEADER (40 bytes): biHeight is doubled (XOR + AND)
    header = struct.pack(
        "<IIIHHIIIIII",
        40,      # biSize
        w,       # biWidth
        h * 2,   # biHeight (XOR + AND)
        1,       # biPlanes
        32,      # biBitCount
        0,       # biCompression (BI_RGB)
        0,       # biSizeImage
        0, 0, 0, 0,
    )

    # Bottom-up BGRA XOR bitmap
    flipped = arr[::-1, :, :]
    bgra = flipped[:, :, [2, 1, 0, 3]].tobytes()

    # Bottom-up 1bpp AND mask, each scanline padded to 32-bit boundary
    mask_row_bytes = ((w + 31) // 32) * 4
    and_mask = bytearray(mask_row_bytes * h)
    for y in range(h):
        row_alpha = flipped[y, :, 3]
        row_off = y * mask_row_bytes
        for x in range(w):
            if row_alpha[x] == 0:
                and_mask[row_off + (x >> 3)] |= 0x80 >> (x & 7)

    return header + bgra + bytes(and_mask)


def write_multi_ico(images_by_size: dict[int, Image.Image], sizes: list[int], out_path: Path) -> None:
    """Write a spec-compliant Windows ICO containing DIB entries (<=128px) and PNG entry (256px)."""
    entries: list[tuple[int, bytes]] = []
    for sz in sizes:
        img = images_by_size[sz]
        assert img.size == (sz, sz), f"ICO size mismatch: {img.size} != {(sz, sz)}"
        payload = encode_png_bytes(img) if sz >= 256 else encode_ico_dib_entry(img)
        entries.append((sz, payload))

    count = len(entries)
    ico_header = struct.pack("<HHH", 0, 1, count)
    dir_size = 6 + 16 * count
    offset = dir_size
    dir_entries = bytearray()
    blobs = bytearray()

    for sz, payload in entries:
        b_w = 0 if sz >= 256 else sz
        b_h = 0 if sz >= 256 else sz
        dir_entries.extend(
            struct.pack("<BBBBHHII", b_w, b_h, 0, 0, 1, 32, len(payload), offset)
        )
        blobs.extend(payload)
        offset += len(payload)

    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_bytes(ico_header + bytes(dir_entries) + bytes(blobs))


def verify_ico(path: Path, expected_sizes: list[int]) -> None:
    data = path.read_bytes()
    reserved, typ, count = struct.unpack_from("<HHH", data, 0)
    assert reserved == 0 and typ == 1, f"{path}: invalid ICO header ({reserved}, {typ})"
    assert count == len(expected_sizes), f"{path}: expected {len(expected_sizes)} entries, found {count}"

    found_sizes: list[int] = []
    for i in range(count):
        bw, bh, _, _, planes, bpp, size, offset = struct.unpack_from("<BBBBHHII", data, 6 + i * 16)
        w = 256 if bw == 0 else bw
        h = 256 if bh == 0 else bh
        assert w == h, f"{path}: non-square entry {w}x{h}"
        assert offset + size <= len(data), f"{path}: truncated entry at index {i}"
        chunk = data[offset : offset + size]
        if chunk.startswith(b"\x89PNG\r\n\x1a\n"):
            im = Image.open(io.BytesIO(chunk))
            assert im.size == (w, h), f"{path}: PNG entry size mismatch {im.size} != {(w, h)}"
        else:
            bi_size, bi_w, bi_h, _, bi_bpp = struct.unpack_from("<IIIHH", chunk, 0)
            assert bi_size == 40 and bi_w == w and bi_h == h * 2 and bi_bpp == 32, (
                f"{path}: DIB header mismatch ({bi_size}, {bi_w}, {bi_h}, {bi_bpp})"
            )
        found_sizes.append(w)

    assert sorted(found_sizes) == sorted(expected_sizes), (
        f"{path}: sizes mismatch {found_sizes} != {expected_sizes}"
    )

    # Cross-check with Pillow's ICO decoder
    with Image.open(path) as pil_ico:
        pil_sizes = sorted(s[0] for s in pil_ico.info.get("sizes", set()))
        assert pil_sizes == sorted(expected_sizes), (
            f"{path}: Pillow ICO sizes {pil_sizes} != {expected_sizes}"
        )


def write_apple_icns(chunks_map: list[tuple[bytes, Image.Image]], out_path: Path) -> None:
    """Write a spec-compliant Apple ICNS container with PNG chunks (icp4..ic10)."""
    body = bytearray()
    for ostype, img in chunks_map:
        assert len(ostype) == 4
        png = encode_png_bytes(img)
        body.extend(ostype)
        body.extend(struct.pack(">I", 8 + len(png)))
        body.extend(png)

    total_len = 8 + len(body)
    header = b"icns" + struct.pack(">I", total_len)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_bytes(header + bytes(body))


def verify_icns(path: Path, expected_chunks: dict[bytes, int]) -> None:
    data = path.read_bytes()
    assert data[:4] == b"icns", f"{path}: bad ICNS magic {data[:4]!r}"
    total_len = struct.unpack_from(">I", data, 4)[0]
    assert total_len == len(data), f"{path}: ICNS length {total_len} != actual {len(data)}"

    pos = 8
    found: dict[bytes, int] = {}
    while pos < len(data):
        ostype = data[pos : pos + 4]
        chunk_len = struct.unpack_from(">I", data, pos + 4)[0]
        assert chunk_len >= 8 and pos + chunk_len <= len(data), f"{path}: corrupt chunk {ostype!r}"
        payload = data[pos + 8 : pos + chunk_len]
        assert payload.startswith(b"\x89PNG\r\n\x1a\n"), f"{path}: chunk {ostype!r} is not PNG"
        im = Image.open(io.BytesIO(payload)).convert("RGBA")
        assert im.size[0] == im.size[1], f"{path}: chunk {ostype!r} not square: {im.size}"
        arr = np.array(im)
        fringe = int(np.sum((arr[:, :, 3] > 0) & (arr[:, :, 3] < 16)))
        assert fringe == 0, f"{path}: chunk {ostype!r} has {fringe} fringe pixels (alpha < 16)"
        found[ostype] = im.size[0]
        pos += chunk_len

    assert found == expected_chunks, f"{path}: ICNS chunks mismatch {found} != {expected_chunks}"


def verify_png(path: Path, expected_size: int, *, expect_opaque: bool = False) -> None:
    im = Image.open(path).convert("RGBA")
    assert im.size == (expected_size, expected_size), f"{path}: size {im.size} != {(expected_size, expected_size)}"
    arr = np.array(im)
    if expect_opaque:
        min_alpha = int(arr[:, :, 3].min())
        assert min_alpha == 255, f"{path}: expected opaque image, min alpha={min_alpha}"
    else:
        fringe = int(np.sum((arr[:, :, 3] > 0) & (arr[:, :, 3] < 16)))
        assert fringe == 0, f"{path}: found {fringe} fringe pixels (0 < alpha < 16)"


def build_qc_4bg_board(images_by_size: dict[int, Image.Image], out_path: Path) -> None:
    """Generate a comprehensive 4-BG multi-size QC proof board (16px..512px + zoomed micro & paused preview)."""
    bgs = [
        ("#FFFFFF  (Pure White)", (255, 255, 255)),
        ("#EDEDED  (Light macOS / Win11)", (237, 237, 237)),
        ("#1E1E1E  (Dark Taskbar / Tab)", (30, 30, 30)),
        ("#000000  (Pure Black OLED)", (0, 0, 0)),
    ]
    row_sizes = [16, 20, 24, 32, 48, 64, 128, 256]

    pad = 28
    header_h = 56
    strip_h = 296
    hero_band_h = 580
    board_w = 1720
    board_h = pad + header_h + 4 * strip_h + hero_band_h + pad

    board = Image.new("RGBA", (board_w, board_h), (242, 243, 246, 255))
    draw = ImageDraw.Draw(board)

    draw.text(
        (pad, pad + 6),
        "MyCursorPet Unified Brand App Icon - 4-Background Multi-Size QC Proof (16px to 512px | Zero Alpha < 16 Fringe)",
        fill=(24, 26, 31, 255),
    )
    draw.text(
        (pad, pad + 28),
        "Sizes: 16 (Favicon / Win100% Tray), 20 (macOS MenuBar), 24 (Win150%), 32 (HiDPI Tray), 48, 64, 128, 256, 512 + Active/Paused Tray Check",
        fill=(85, 91, 104, 255),
    )

    y = pad + header_h
    for bg_label, rgb in bgs:
        draw.rectangle([pad, y, board_w - pad, y + strip_h - 10], fill=rgb + (255,))
        label_col = (28, 30, 36, 255) if sum(rgb) > 380 else (235, 238, 245, 255)
        draw.text((pad + 14, y + 10), bg_label, fill=label_col)

        x = pad + 24
        for sz in row_sizes:
            im = images_by_size[sz]
            iy = y + 36 + (strip_h - 52 - sz) // 2
            board.alpha_composite(im, (x, iy))
            draw.text((x, y + 30), f"{sz}px", fill=label_col)
            x += max(sz + 28, 58)

        # Far right column: 16px@4x, 20px@3x, and Active vs Paused 32px tray preview
        zx = x + 16
        r16_4x = images_by_size[16].resize((64, 64), Image.Resampling.NEAREST)
        board.alpha_composite(r16_4x, (zx, y + 66))
        draw.text((zx, y + 44), "16px @4x", fill=label_col)

        r20_3x = images_by_size[20].resize((60, 60), Image.Resampling.NEAREST)
        board.alpha_composite(r20_3x, (zx + 90, y + 68))
        draw.text((zx + 90, y + 44), "20px @3x", fill=label_col)

        # Active vs Paused tray previews (32px + 16px)
        act32 = images_by_size[32]
        psd32 = make_dimmed_paused(act32)
        act16 = images_by_size[16]
        psd16 = make_dimmed_paused(act16)
        draw.text((zx, y + 154), "Tray Active vs Paused (32 & 16)", fill=label_col)
        board.alpha_composite(act32, (zx, y + 180))
        board.alpha_composite(psd32, (zx + 48, y + 180))
        board.alpha_composite(act16, (zx + 106, y + 188))
        board.alpha_composite(psd16, (zx + 134, y + 188))

        y += strip_h

    # Bottom Hero Band: 512px on Light (#FFFFFF) and Dark (#1E1E1E) side-by-side
    half_w = (board_w - pad * 3) // 2
    # Light 512px hero
    draw.rectangle([pad, y, pad + half_w, y + hero_band_h], fill=(255, 255, 255, 255))
    draw.text((pad + 16, y + 14), "512px Master on #FFFFFF (Light Dock / Store / Launch)", fill=(24, 26, 31, 255))
    board.alpha_composite(images_by_size[512], (pad + (half_w - 512) // 2, y + 46))

    # Dark 512px hero
    rx = pad * 2 + half_w
    draw.rectangle([rx, y, rx + half_w, y + hero_band_h], fill=(30, 30, 30, 255))
    draw.text((rx + 16, y + 14), "512px Master on #1E1E1E (Dark Dock / Splash / Studio)", fill=(238, 240, 246, 255))
    board.alpha_composite(images_by_size[512], (rx + (half_w - 512) // 2, y + 46))

    out_path.parent.mkdir(parents=True, exist_ok=True)
    board.convert("RGB").save(out_path, "PNG")


def main() -> int:
    parser = argparse.ArgumentParser(description="Build unified MyCursorPet brand icons across all platforms.")
    parser.add_argument("--qc-out", type=Path, default=None, help="Optional path to save 4-BG multi-size QC proof PNG.")
    args = parser.parse_args()

    print("[brand-icon] Building canonical SVGs...")
    svg_master = build_brand_svg(variant="master")
    svg_micro = build_brand_svg(variant="micro")
    svg_macos = build_brand_svg(variant="macos")
    svg_ios_opaque = build_brand_svg(variant="master", opaque_full_bleed=True)

    print("[brand-icon] Rasterizing 2048px supersampled masters via Chromium Skia...")
    raw = rasterize_svgs_via_chrome(
        {
            "master": (svg_master, 2048),
            "micro": (svg_micro, 2048),
            "macos": (svg_macos, 2048),
            "ios": (svg_ios_opaque, 2048),
        }
    )

    # Build optical-tuned full-bleed RGBA images for all standard sizes
    standard_sizes = [16, 20, 24, 32, 48, 64, 128, 192, 256, 512, 1024]
    images: dict[int, Image.Image] = {}
    for sz in standard_sizes:
        src = raw["micro"] if sz <= 24 else raw["master"]
        images[sz] = make_downscaled(src, sz)

    # Apple touch icon (180x180 opaque edge-to-edge so iOS never shows black corners)
    apple_touch_180 = raw["ios"].resize((180, 180), Image.Resampling.LANCZOS).convert("RGB")

    # macOS AppIcon.icns renders: HIG-padded squircle for Dock sizes (128..1024), crisp optical for 16..64
    macos_icns_chunks: list[tuple[bytes, Image.Image]] = [
        (b"icp4", images[16]),
        (b"icp5", images[32]),
        (b"icp6", images[64]),
        (b"ic07", make_downscaled(raw["macos"], 128)),
        (b"ic08", make_downscaled(raw["macos"], 256)),
        (b"ic09", make_downscaled(raw["macos"], 512)),
        (b"ic10", make_downscaled(raw["macos"], 1024)),
    ]

    # 1. Canonical assets/icon/
    canon_dir = REPO_ROOT / "assets" / "icon"
    canon_dir.mkdir(parents=True, exist_ok=True)
    (canon_dir / "mycursorpet-icon.svg").write_text(svg_master, encoding="utf-8", newline="\n")
    for sz in [16, 20, 24, 32, 48, 64, 128, 256, 512, 1024]:
        p = canon_dir / f"icon-{sz}.png"
        images[sz].save(p, "PNG", optimize=True)
        verify_png(p, sz)

    win_ico_sizes = [16, 24, 32, 48, 64, 128, 256]
    canon_ico = canon_dir / "app.ico"
    write_multi_ico(images, win_ico_sizes, canon_ico)
    verify_ico(canon_ico, win_ico_sizes)

    canon_icns = canon_dir / "AppIcon.icns"
    write_apple_icns(macos_icns_chunks, canon_icns)
    verify_icns(
        canon_icns,
        {b"icp4": 16, b"icp5": 32, b"icp6": 64, b"ic07": 128, b"ic08": 256, b"ic09": 512, b"ic10": 1024},
    )

    # 2. Windows (apps/desktop-win/Resources/)
    win_res = REPO_ROOT / "apps" / "desktop-win" / "Resources"
    win_res.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(canon_ico, win_res / "app.ico")
    verify_ico(win_res / "app.ico", win_ico_sizes)
    for sz in [16, 32, 64]:
        p = win_res / f"brand-icon-{sz}.png"
        images[sz].save(p, "PNG", optimize=True)
        verify_png(p, sz)

    # 3. macOS (apps/desktop-mac/Resources/)
    mac_res = REPO_ROOT / "apps" / "desktop-mac" / "Resources"
    mac_res.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(canon_icns, mac_res / "AppIcon.icns")
    verify_icns(
        mac_res / "AppIcon.icns",
        {b"icp4": 16, b"icp5": 32, b"icp6": 64, b"ic07": 128, b"ic08": 256, b"ic09": 512, b"ic10": 1024},
    )
    images[64].save(mac_res / "brand-icon.png", "PNG", optimize=True)
    verify_png(mac_res / "brand-icon.png", 64)
    images[20].save(mac_res / "brand-icon-20.png", "PNG", optimize=True)
    verify_png(mac_res / "brand-icon-20.png", 20)

    # 4. Web Studio (apps/studio/public/)
    studio_pub = REPO_ROOT / "apps" / "studio" / "public"
    studio_pub.mkdir(parents=True, exist_ok=True)
    (studio_pub / "favicon.svg").write_text(svg_master, encoding="utf-8", newline="\n")
    write_multi_ico(images, [16, 32, 48], studio_pub / "favicon.ico")
    verify_ico(studio_pub / "favicon.ico", [16, 32, 48])
    images[192].save(studio_pub / "icon-192.png", "PNG", optimize=True)
    verify_png(studio_pub / "icon-192.png", 192)
    apple_touch_180.save(studio_pub / "apple-touch-icon.png", "PNG", optimize=True)
    verify_png(studio_pub / "apple-touch-icon.png", 180, expect_opaque=True)

    # 5. Chrome/Edge Extension (apps/extension/icons/)
    ext_icons = REPO_ROOT / "apps" / "extension" / "icons"
    ext_icons.mkdir(parents=True, exist_ok=True)
    for sz in [16, 32, 48, 128]:
        p = ext_icons / f"icon{sz}.png"
        images[sz].save(p, "PNG", optimize=True)
        verify_png(p, sz)

    if args.qc_out is not None:
        build_qc_4bg_board(images, args.qc_out)
        print(f"[brand-icon] Saved 4-BG multi-size QC proof: {args.qc_out}")

    print("[brand-icon] PASS: All canonical & platform icon assets generated and validated (0 fringe pixels, ICO/ICNS verified).")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
