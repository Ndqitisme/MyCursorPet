"""Convert PawCursor's seven cats (MIT, (c) 2026 miniongk, https://github.com/miniongk/PawCursor) into skin packs.

    python tools/pawcursor-import/build_pawcursor.py [skin id ...] [--src <PawCursor checkout>]

Needs the C# compiler that ships with Windows (.NET Framework 4). PawCursor draws its cats with code, so the
frames are rendered by its own sources and only the packing is ours. The licence travels inside every pack.
"""
from __future__ import annotations

import argparse
import os
import shutil
import subprocess
import sys
import tempfile
import time

from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import cv2
import numpy as np
from PIL import Image

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "pet-forge"))
from build_muc import FPS as MUC_FPS, bones
from character_pack import REPO_ROOT, write_pack


CSC = Path(os.environ["WINDIR"]) / "Microsoft.NET" / "Framework64" / "v4.0.30319" / "csc.exe"
SOURCES = ("Posture", "Movement", "Gestures", "Cat", "Surface", "Fur", "Accents")
FRAME, BASELINE, UNIT = 192, 150, 1.22
FPS = {**MUC_FPS, "lie_down": 12, "stretch": 27}
# (PawCursor coat number, name, outline, accent, description)
CATS = {
    "paw-black": (0, ("Mèo đen", "Black cat"), "#101014", "#6B4E8E", ("Mèo đen mềm như nhung, mắt vàng.", "Velvety black cat with golden eyes.")),
    "paw-orange": (1, ("Mèo cam", "Orange tabby"), "#7A3E14", "#F08A32", ("Mèo cam vằn nâu.", "Orange cat with brown stripes.")),
    "paw-white": (2, ("Mèo trắng", "White cat"), "#5B5B66", "#8C8C99", ("Mèo trắng có dấu tim xám trên trán.", "White cat with a grey heart on its forehead.")),
    "paw-calico": (3, ("Mèo tam thể", "Calico"), "#4A3A34", "#E08B45", ("Mèo tam thể trắng, cam và đen.", "White, orange and black calico.")),
    "paw-silver": (4, ("Mèo vằn bạc", "Silver tabby"), "#3E4148", "#8A93A3", ("Mèo lông ngắn vằn bạc.", "Short-haired silver tabby.")),
    "paw-tabby": (5, ("Mèo mướp", "Brown tabby"), "#4A3524", "#A9793F", ("Mèo mướp vằn nâu đen.", "Brown tabby with dark stripes.")),
    "paw-siamese": (6, ("Mèo Xiêm", "Siamese"), "#4B3430", "#4E8FC4", ("Mèo Xiêm mặt nâu, mắt xanh.", "Siamese cat with a dark mask and blue eyes.")),
}
# our cue -> PawCursor recording. They have no footstep, so that one stays ours.
SOUNDS = {"voice": "meow", "left_paw": "tap", "right_paw": "tap", "both_paws": "both", "purr_turn": "purr", "spin_fall": "fall", "roll": "roll",
          "sleep": "sleep", "wake_up": "chirp", "drag_toy": "rub", "loading": "pat"}


def compile_baker(src: Path, work: Path) -> Path:
    exe = work / "bake.exe"
    subprocess.run([str(CSC), "/nologo", "/unsafe", "/codepage:65001", "/optimize+", "/platform:x64", "/target:exe", f"/out:{exe}",
                    str(HERE / "Bake.cs"), *(str(src / "src" / f"{n}.cs") for n in SOURCES)], check=True)
    return exe


def read_frames(folder: Path) -> dict:
    frames: dict = {}
    for f in sorted(folder.glob("*.png")):
        clip, view = f.stem.split(".")
        strip = np.array(Image.open(f).convert("RGBA"))
        strip[strip[..., 3] < 16] = 0
        seq = [strip[:, x:x + FRAME].copy() for x in range(0, strip.shape[1], FRAME)]
        a = np.stack([s[..., 3] for s in seq])
        if a[:, 0].any() or a[:, -1].any() or a[:, :, 0].any() or a[:, :, -1].any():
            raise RuntimeError(f"{folder.name}: {f.name} leaves its cell")
        frames.setdefault(clip, {})[view] = seq
    return frames


def yarn(size: int) -> np.ndarray:
    """The ball of yarn seen in drag_toy, as a loose prop."""
    y, x = (np.mgrid[0:512, 0:512].astype(np.float32) + .5) / 256 - 1
    r = np.hypot(x, y)
    z = np.sqrt(np.clip(1 - (r / .84) ** 2, 0, 1))
    g = np.minimum.reduce([abs(np.sin((x * .86 + y * .5) * 13.5)), abs(np.sin((y * .82 - z * .57) * 12 + .7)), abs(np.sin((z * .78 + x * .62) * 11.5 + 1.4))])
    k = np.clip((g - .1) / .28, 0, 1)[..., None]
    c = np.array([190, 45, 89]) * (1 - k) + np.array([255, 105, 180]) * k + np.clip(-.5 * x - .7 * y, 0, 1)[..., None] * 60
    c[r > .84] = 255
    im = cv2.resize(np.dstack([np.clip(c, 0, 255), (r < .96) * 255.0]).astype(np.float32), (size, size), interpolation=cv2.INTER_AREA)
    im = np.rint(np.clip(im, 0, 255)).astype(np.uint8)
    im[im[..., 3] < 16] = 0
    return im


def skeleton() -> list[dict]:
    """The debug skeleton of the project's own cat, fitted to this one's size."""
    out = [{**b, **{k: round(b[k] * .92, 2) for k in ("x", "y", "length")}} for b in bones()]
    out[0].update(x=FRAME / 2, y=BASELINE)
    return out


def build(sid: str, exe: Path, src: Path, work: Path) -> None:
    t0, (coat, name, ink, accent, about) = time.time(), CATS[sid]
    subprocess.run([str(exe), str(work / sid), str(FRAME), str(BASELINE), str(UNIT), str(coat)], check=True)
    frames, skin = read_frames(work / sid), REPO_ROOT / "skins" / sid
    (skin / "sounds").mkdir(parents=True, exist_ok=True)
    for cue, wav in SOUNDS.items():
        shutil.copyfile(src / "sounds" / f"{wav}.wav", skin / "sounds" / f"{cue}.wav")
    shutil.copyfile(REPO_ROOT / "skins" / "muc" / "sounds" / "step.wav", skin / "sounds" / "step.wav")
    shutil.copyfile(src / "LICENSE", skin / "LICENSE.txt")
    out = write_pack(
        skin, frames, frame=FRAME, baseline=BASELINE, fps=FPS, bones=skeleton(), once=("lie_down",),
        labels={"drag_toy": ("Vờn cuộn len", "Play with yarn"), "voice": ("Meo", "Meow")}, props={"yarn.png": yarn(128), "yarn_icon.png": yarn(48)},
        info=dict(id=sid, author="miniongk (PawCursor)", license="MIT", tags=["cat", "pawcursor"], name=dict(zip(("vi", "en"), name)), description=dict(zip(("vi", "en"), about)),
                  accentColorHex=accent, outlineTheme={"innerHex": ink, "outerHex": "#FFFFFF", "innerWidthPx": 1.5, "outerWidthPx": 3, "shadowRgba": "rgba(45, 32, 31, 0.05)"},
                  prop={"id": "yarn", "label": {"vi": "Cuộn len", "en": "Ball of yarn"}, "icon": "props/yarn_icon.png", "sprite": "props/yarn.png", "displaySizePx": 24, "anchor": {"x": .5, "y": .5}},
                  speechLines={"vi": ["MEO!", "GỪ GỪ"], "en": ["MEOW!", "PURR"]},
                  stateSpeechLines={"voice": {"vi": ["MEO!"], "en": ["MEOW!"]}, "drag_toy": {"vi": ["LEN!"], "en": ["YARN!"]}, "sleep": {"vi": ["Zzz"], "en": ["Zzz"]}}))
    print(out, f"{time.time() - t0:.0f}s", flush=True)


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("skins", nargs="*", choices=[*CATS, []])
    ap.add_argument("--src", type=Path, default=REPO_ROOT / "references" / "origin_repo" / "PawCursor")
    a = ap.parse_args()
    if "MIT License" not in (a.src / "LICENSE").read_text(encoding="utf-8"):
        raise SystemExit(f"{a.src} does not carry the MIT licence")
    with tempfile.TemporaryDirectory() as tmp:
        work = Path(tmp)
        exe = compile_baker(a.src, work)
        with ThreadPoolExecutor(3) as ex:
            list(ex.map(lambda s: build(s, exe, a.src, work), a.skins or CATS))


if __name__ == "__main__":
    main()
