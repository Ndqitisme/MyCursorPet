"""Turn baked frames into a complete skin pack. Shared by the project's own characters and by imported ones."""
from __future__ import annotations

import json
import subprocess
from pathlib import Path
from typing import Any

import numpy as np
from PIL import Image

from postprocess import ALPHA_CUTOFF_DEFAULT, save_rgba
from qc_check import audit_skin_assets
from skin_builder import (
    CANONICAL_VIEWS_5,
    DEFAULT_COMPANION_OFFSET_PX,
    MIRROR_MAP,
    create_petpack_zip,
    pack_act_atlas,
    pack_core_spec_atlas,
    render_all17_contact_sheet,
)

REPO_ROOT = Path(__file__).resolve().parent.parent.parent
VALID_SOUND_SYNTH_PRESETS = ("bunny", "cat", "sheep", "dog", "custom")
LABELS = {
    "idle": ("Thư giãn", "Idle"), "walk": ("Dạo bước", "Walk"), "run": ("Phóng nhanh", "Run"), "sit": ("Ngồi", "Sit"),
    "loading": ("Chờ xử lý", "Loading"), "lie_down": ("Nằm", "Lie down"), "sleep": ("Ngủ", "Sleep"), "wake_up": ("Thức dậy", "Wake up"),
    "stretch": ("Vươn vai", "Stretch"), "left_paw": ("Vỗ chân trái", "Left paw"), "right_paw": ("Vỗ chân phải", "Right paw"),
    "both_paws": ("Vỗ hai chân", "Both paws"), "drag_toy": ("Đẩy đồ chơi", "Push the toy"), "roll": ("Cuộn tròn", "Roll"),
    "voice": ("Kêu", "Call"), "purr_turn": ("Gừ và xoay", "Purr and turn"), "spin_fall": ("Chóng mặt", "Dizzy fall")}
# seconds per playthrough, sound cue, effect drawn by the runtime
ACTS = {"pet": (1.8, "purr_turn", "hearts"), "wash": (2.45, None, "none"), "knead": (2.65, None, "none"), "ear_scratch": (2.35, None, "none"),
        "peek_bug": (2.75, None, "none"), "pounce": (.62, None, "none"), "startle": (.58, "wake_up", "none")}


def _infer_sound_synth_preset(skin_id: str, tags: list[str] | None = None) -> str:
    """Infer a schema-valid fallback soundSynthPreset from species tags or skin id."""
    tag_set = {str(t).strip().lower() for t in (tags or [])}
    sid = skin_id.strip().lower()
    if tag_set & {"bunny", "rabbit", "hare"} or sid in ("snowball", "com"):
        return "bunny"
    if tag_set & {"dog", "puppy", "hound"} or sid == "dau":
        return "dog"
    if tag_set & {"sheep", "lamb"}:
        return "sheep"
    if tag_set & {"cat", "kitten", "feline", "pawcursor"} or sid in ("mochi-cat", "muc") or sid.startswith("paw-"):
        return "cat"
    return "custom"


def write_json(path: Path, doc: Any) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(doc, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


def write_avatar(seated: np.ndarray, path: Path, size: int = 128) -> None:
    """The whole seated pet: standing poses hide the raised tail behind the head. Frames already have their outline."""
    img = Image.fromarray(seated).convert("RGBA")
    alpha = img.getchannel("A")
    bbox = alpha.point(lambda a: 255 if a > 40 else 0).getbbox()
    if bbox is None:
        bbox = alpha.point(lambda a: 255 if a >= ALPHA_CUTOFF_DEFAULT else 0).getbbox()
    if bbox is None:
        raise ValueError("Cannot generate avatar from an empty/transparent frame.")
    img = img.crop(bbox)
    k = (size - 4) / max(img.size)
    nw = max(1, round(img.width * k))
    nh = max(1, round(img.height * k))
    img = img.convert("RGBa").resize((nw, nh), Image.LANCZOS).convert("RGBA")
    out = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    out.paste(img, ((size - nw) // 2, (size - nh) // 2))
    arr = np.array(out, dtype=np.uint8)
    arr[arr[..., 3] < ALPHA_CUTOFF_DEFAULT] = 0
    path.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(arr, mode="RGBA").save(path, format="PNG", optimize=True)


def write_pack(skin: Path, frames: dict, *, frame: int, baseline: int, fps: dict[str, float], info: dict[str, Any], props: dict[str, np.ndarray],
               bones: list[dict], once: tuple[str, ...] = (), labels: dict | None = None,
               sound_synth_preset: str | None = None) -> dict[str, Any]:
    """frames: state or act_<id> -> view -> [RGBA]. info: manifest fields that differ per character. Sounds must already be in place."""
    if sound_synth_preset is not None and sound_synth_preset not in VALID_SOUND_SYNTH_PRESETS:
        raise ValueError(
            f"Invalid sound_synth_preset {sound_synth_preset!r}. Expected one of {VALID_SOUND_SYNTH_PRESETS}."
        )
    sid = info["id"]
    acts = {
        k[4:]: {d: seq for d, seq in views.items() if seq}
        for k, views in frames.items()
        if k.startswith("act_") and isinstance(views, dict) and any(views.values())
    }
    states = {k: v for k, v in frames.items() if not k.startswith("act_")}
    size = pack_core_spec_atlas(sid, states, skin / "atlas", frame_size=frame, baseline_y=baseline, trim_pad=6)
    act_size = pack_act_atlas(sid, acts, skin / "atlas", frame_size=frame, baseline_y=baseline) if acts else None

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
    m.pop("acts", None)
    for st, a in m["animations"].items():
        dirs = [v for v in CANONICAL_VIEWS_5 if v in states[st]]
        is_dir = len(dirs) > 1
        a.update(mode="sheet", fps=fps[st], frameCount=len(states[st]["S"]), directional=is_dir, directions=dirs)
        if is_dir:
            mm = {dst: src for dst, src in MIRROR_MAP.items() if src in dirs}
            if mm:
                a["mirrorMap"] = mm
            else:
                a.pop("mirrorMap", None)
        else:
            a.pop("mirrorMap", None)
        if st in once:
            a["loop"] = False
    m["animations"]["loading"]["effect"] = "sweat"      # what every runtime draws in this state

    resolved_preset = (
        sound_synth_preset
        if sound_synth_preset is not None
        else info.get("soundSynthPreset") or _infer_sound_synth_preset(sid, info.get("tags"))
    )
    if resolved_preset not in VALID_SOUND_SYNTH_PRESETS:
        raise ValueError(
            f"Invalid soundSynthPreset {resolved_preset!r}. Expected one of {VALID_SOUND_SYNTH_PRESETS}."
        )

    m.update(
        version="1.0.0",
        companionOffsetPx=dict(DEFAULT_COMPANION_OFFSET_PX),
        hotspotAnchor={"x": .5, "y": round(baseline / frame, 4)},
        actionLabels={k: {"vi": v, "en": e} for k, (v, e) in {**LABELS, **(labels or {})}.items()},
        **info,
    )
    m["soundSynthPreset"] = resolved_preset
    if acts:
        clips = {}
        for act, views in acts.items():
            secs, sound, effect = ACTS[act]
            n = len(views["S"])
            clips[act] = {"fps": round(n / secs, 2), "loop": act == "pet", "frameCount": n, "directional": len(views) > 1, "effect": effect, **({"sound": sound} if sound else {})}
        m["acts"] = {"atlasPath": "atlas/acts.json", "clips": clips}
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
