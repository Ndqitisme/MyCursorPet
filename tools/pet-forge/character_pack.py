"""Turn baked frames into a complete skin pack. Shared by the project's own characters and by imported ones."""
from __future__ import annotations

import json
import subprocess
from pathlib import Path
from typing import Any

import numpy as np
from PIL import Image

from postprocess import save_rgba
from qc_check import audit_skin_assets
from skin_builder import CANONICAL_VIEWS_5, MIRROR_MAP, create_petpack_zip, pack_act_atlas, pack_core_spec_atlas, render_all17_contact_sheet

REPO_ROOT = Path(__file__).resolve().parent.parent.parent
LABELS = {
    "idle": ("Thư giãn", "Idle"), "walk": ("Dạo bước", "Walk"), "run": ("Phóng nhanh", "Run"), "sit": ("Ngồi", "Sit"),
    "loading": ("Chờ xử lý", "Loading"), "lie_down": ("Nằm", "Lie down"), "sleep": ("Ngủ", "Sleep"), "wake_up": ("Thức dậy", "Wake up"),
    "stretch": ("Vươn vai", "Stretch"), "left_paw": ("Vỗ chân trái", "Left paw"), "right_paw": ("Vỗ chân phải", "Right paw"),
    "both_paws": ("Vỗ hai chân", "Both paws"), "drag_toy": ("Đẩy đồ chơi", "Push the toy"), "roll": ("Cuộn tròn", "Roll"),
    "voice": ("Kêu", "Call"), "purr_turn": ("Gừ và xoay", "Purr and turn"), "spin_fall": ("Chóng mặt", "Dizzy fall")}
# seconds per playthrough, sound cue, effect drawn by the runtime
ACTS = {"pet": (1.8, "purr_turn", "hearts"), "wash": (2.45, None, "none"), "knead": (2.65, None, "none"), "ear_scratch": (2.35, None, "none"),
        "peek_bug": (2.75, None, "none"), "pounce": (.62, None, "none"), "startle": (.58, "wake_up", "none")}


def write_json(path: Path, doc: Any) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(doc, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


def write_avatar(seated: np.ndarray, path: Path, size: int = 128) -> None:
    """The whole seated pet: standing poses hide the raised tail behind the head. Frames already have their outline."""
    img = Image.fromarray(seated)
    img = img.crop(img.getchannel("A").point(lambda a: 255 * (a > 40)).getbbox())
    k = (size - 4) / max(img.size)
    img = img.convert("RGBa").resize((round(img.width * k), round(img.height * k)), Image.LANCZOS).convert("RGBA")
    out = Image.new("RGBA", (size, size))
    out.paste(img, ((size - img.width) // 2, (size - img.height) // 2))
    out.save(path, optimize=True)


def write_pack(skin: Path, frames: dict, *, frame: int, baseline: int, fps: dict[str, float], info: dict[str, Any], props: dict[str, np.ndarray],
               bones: list[dict], once: tuple[str, ...] = (), labels: dict | None = None) -> dict[str, Any]:
    """frames: state or act_<id> -> view -> [RGBA]. info: manifest fields that differ per character. Sounds must already be in place."""
    sid = info["id"]
    acts = {k[4:]: v for k, v in frames.items() if k.startswith("act_")}
    states = {k: v for k, v in frames.items() if not k.startswith("act_")}
    size = pack_core_spec_atlas(sid, states, skin / "atlas", frame_size=frame, baseline_y=baseline, trim_pad=6)
    act_size = pack_act_atlas(sid, acts, skin / "atlas", frame_size=frame, baseline_y=baseline)

    # The still sprite is only a fallback for runtimes that cannot load the atlas.
    still = states["idle"]["S"][0]
    (skin / "rig" / "parts").mkdir(parents=True, exist_ok=True)
    save_rgba(still, skin / "rig" / "parts" / "body.png")
    base = json.loads((REPO_ROOT / "skins" / "mochi-cat" / "rig" / "rig.json").read_text(encoding="utf-8"))
    write_json(skin / "rig" / "rig.json", {
        **base, "skinId": sid, "canvasSize": {"width": frame, "height": frame, "baselineY": baseline}, "bones": bones,
        "parts": [{"id": "body", "boneId": "root", "image": "parts/body.png", "width": frame, "height": frame, "pivotX": .5, "pivotY": round(baseline / frame, 4), "offsetX": 0, "offsetY": 0}],
        "zOrderByView": {v: ["body"] for v in CANONICAL_VIEWS_5}})
    (skin / "props").mkdir(parents=True, exist_ok=True)
    for name, img in props.items():
        save_rgba(img, skin / "props" / name)
    (skin / "preview").mkdir(parents=True, exist_ok=True)
    write_avatar(states["sit"]["S"][-1], skin / "preview" / "avatar.png")

    m = json.loads((REPO_ROOT / "skins" / "mochi-cat" / "manifest.json").read_text(encoding="utf-8"))
    for st, a in m["animations"].items():
        a.update(mode="sheet", fps=fps[st], frameCount=len(states[st]["S"]), directional=len(states[st]) > 1, directions=[v for v in CANONICAL_VIEWS_5 if v in states[st]])
        if a["directional"]:
            a["mirrorMap"] = MIRROR_MAP
        if st in once:
            a["loop"] = False
    m["animations"]["loading"]["effect"] = "sweat"      # what every runtime draws in this state
    clips = {}
    for act, views in acts.items():
        secs, sound, effect = ACTS[act]
        n = len(views["S"])
        clips[act] = {"fps": round(n / secs, 2), "loop": act == "pet", "frameCount": n, "directional": len(views) > 1, "effect": effect, **({"sound": sound} if sound else {})}
    m.update(version="1.0.0", hotspotAnchor={"x": .5, "y": round(baseline / frame, 4)}, actionLabels={k: {"vi": v, "en": e} for k, (v, e) in {**LABELS, **(labels or {})}.items()},
             acts={"atlasPath": "atlas/acts.json", "clips": clips}, **info)
    write_json(skin / "manifest.json", m)

    render_all17_contact_sheet(info["name"]["en"], states, skin / "preview" / "all17_contact_sheet.png", inner_hex=m["outlineTheme"]["innerHex"], frame_size=frame, baseline_y=baseline)
    audit = audit_skin_assets(skin)
    if not audit["passed"]:
        raise RuntimeError(audit["failures"])
    for name, web in ((f"{sid}.petpack", False), (f"{sid}-web.petpack", True)):
        create_petpack_zip(skin, skin / "preview" / name, web_only=web)
    val = subprocess.run(["node", str(REPO_ROOT / "packages" / "core-spec" / "validate.mjs"), "--skin", str(skin)], capture_output=True, text=True, encoding="utf-8")
    if val.returncode:
        raise RuntimeError((val.stdout + val.stderr).strip()[-2500:])
    return {"id": sid, "atlas": size, "acts": act_size}
