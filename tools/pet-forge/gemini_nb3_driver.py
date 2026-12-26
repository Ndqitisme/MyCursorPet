"""Official Gemini Nano Banana 3 (gemini-nano-banana-3, v1beta) driver for Pet-Forge.

Supports:
- Native 32-bit RGBA transparency via v1beta Interactions API
  (`response_format={"type": "image", "background": "transparent", "mime_type": "image/png"}`)
  and `generateContent` (`imageConfig={"background": "TRANSPARENT"}`).
- Layer decomposition into 3-6 spatially registered full-canvas RGBA layers.
- Configurable `thinking_level` ("minimal" | "medium" | "high").
- Multi-turn character consistency via Interactions API (`previous_interaction_id`).
- Pre-flight call & layer-billing estimation BEFORE executing any API calls.
- Dual transport: uses `google-genai` SDK if installed, otherwise zero-dependency
  Python stdlib `urllib.request` REST fallback.

Security:
- NEVER hardcodes API keys. Always reads `GEMINI_API_KEY` from environment variables.
- Never writes or logs raw API key values.
"""

from __future__ import annotations

import base64
import json
import os
import urllib.error
import urllib.request
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any, Literal

MODEL_ID = "gemini-nano-banana-3"
API_VERSION = "v1beta"
BASE_URL = f"https://generativelanguage.googleapis.com/{API_VERSION}"
DEFAULT_TIMEOUT_MS = 180_000
LAYER_DECOMP_TIMEOUT_MS = 300_000

ThinkingLevel = Literal["minimal", "medium", "high"]
BackgroundMode = Literal["transparent", "opaque", "auto"]
ImageSize = Literal["1K", "2K", "4K", "8K"]


class MissingApiKeyError(RuntimeError):
    """Raised when GEMINI_API_KEY is not present in environment variables."""


class NanoBananaApiError(RuntimeError):
    """Raised when the Gemini Nano Banana 3 API returns an error or no image."""


@dataclass(frozen=True)
class CallEstimate:
    """Pre-flight estimate of API calls and billed image outputs."""

    single_image_calls: int
    layer_decomp_calls: int
    layers_per_decomp: int
    image_size: ImageSize
    total_api_requests: int
    total_billed_image_outputs: int
    notes: tuple[str, ...] = field(default_factory=tuple)

    def to_dict(self) -> dict[str, Any]:
        return {
            "model": MODEL_ID,
            "api_version": API_VERSION,
            "single_image_calls": self.single_image_calls,
            "layer_decomp_calls": self.layer_decomp_calls,
            "layers_per_decomp": self.layers_per_decomp,
            "image_size": self.image_size,
            "total_api_requests": self.total_api_requests,
            "total_billed_image_outputs": self.total_billed_image_outputs,
            "notes": list(self.notes),
        }


def estimate_batch_calls(
    single_image_calls: int = 0,
    layer_decomp_calls: int = 0,
    layers_per_decomp: int = 5,
    image_size: ImageSize = "2K",
) -> CallEstimate:
    """Estimate API calls and billed image outputs prior to invoking paid endpoints.

    Per Google Nano Banana 3 v1beta documentation, each decomposed layer (background
    plate + isolated RGBA foreground layers) is billed as an individual image output
    at the requested resolution tier.
    """
    if single_image_calls < 0 or layer_decomp_calls < 0:
        raise ValueError("Call counts must be non-negative.")
    if layer_decomp_calls > 0 and not (3 <= layers_per_decomp <= 6):
        raise ValueError("Nano Banana 3 layer decomposition supports 3 to 6 layers.")

    total_requests = single_image_calls + layer_decomp_calls
    total_outputs = single_image_calls + (layer_decomp_calls * layers_per_decomp)
    notes = (
        f"Model: {MODEL_ID} ({API_VERSION}), resolution: {image_size}.",
        "Each decomposed layer is billed as 1 image output at the chosen tier.",
        "Set GEMINI_API_KEY in environment before executing live generation.",
    )
    return CallEstimate(
        single_image_calls=single_image_calls,
        layer_decomp_calls=layer_decomp_calls,
        layers_per_decomp=layers_per_decomp,
        image_size=image_size,
        total_api_requests=total_requests,
        total_billed_image_outputs=total_outputs,
        notes=notes,
    )


def get_api_key(env_var: str = "GEMINI_API_KEY") -> str:
    """Read Gemini API key strictly from environment variable (never hardcoded)."""
    key = os.environ.get(env_var, "").strip()
    if not key:
        raise MissingApiKeyError(
            f"Environment variable '{env_var}' is not set. "
            f"Export {env_var} in your shell (never commit keys to the repository) "
            f"or generate raw frames via Antigravity's built-in image-generator subagent."
        )
    return key


def has_api_key(env_var: str = "GEMINI_API_KEY") -> bool:
    """Return True iff API key environment variable is non-empty."""
    return bool(os.environ.get(env_var, "").strip())


def _encode_image_b64(image_path: str | Path) -> tuple[str, str]:
    path = Path(image_path)
    if not path.is_file():
        raise FileNotFoundError(f"Reference image not found: {path}")
    suffix = path.suffix.lower()
    mime = {
        ".png": "image/png",
        ".jpg": "image/jpeg",
        ".jpeg": "image/jpeg",
        ".webp": "image/webp",
    }.get(suffix, "image/png")
    return mime, base64.b64encode(path.read_bytes()).decode("ascii")


def _decode_image_data(data: Any) -> bytes | None:
    """Return raw image bytes from either direct bytes/bytearray (SDK model_dump) or base64 str (REST JSON)."""
    if data is None:
        return None
    if isinstance(data, (bytes, bytearray, memoryview)):
        raw = bytes(data)
        return raw if raw else None
    if isinstance(data, str):
        stripped = data.strip()
        if not stripped:
            return None
        if stripped.startswith("data:") and "," in stripped:
            stripped = stripped.split(",", 1)[1]
        try:
            return base64.b64decode(stripped)
        except Exception as exc:
            raise NanoBananaApiError(f"Failed to base64-decode image payload: {exc}") from exc
    raise NanoBananaApiError(f"Unsupported image data payload type: {type(data).__name__}")


def _extract_images_from_response(payload: dict[str, Any]) -> tuple[list[bytes], str | None]:
    """Parse image bytes and optional interaction ID from v1beta API JSON or SDK model_dump()."""
    interaction_id = payload.get("id") or payload.get("name")
    images: list[bytes] = []

    # 1. Interactions API `outputs` shape
    for item in payload.get("outputs", []) or []:
        if not isinstance(item, dict):
            continue
        blob: bytes | None = None
        if item.get("type") == "image" and item.get("data") is not None:
            blob = _decode_image_data(item.get("data"))
        elif "inlineData" in item and isinstance(item["inlineData"], dict):
            blob = _decode_image_data(item["inlineData"].get("data"))
        elif "inline_data" in item and isinstance(item["inline_data"], dict):
            blob = _decode_image_data(item["inline_data"].get("data"))
        if blob:
            images.append(blob)

    # 2. generateContent `candidates[].content.parts[]` shape
    for cand in payload.get("candidates", []) or []:
        content = cand.get("content", {}) if isinstance(cand, dict) else {}
        for part in content.get("parts", []) or []:
            if not isinstance(part, dict):
                continue
            inline = part.get("inlineData") or part.get("inline_data")
            if isinstance(inline, dict) and inline.get("data") is not None:
                blob = _decode_image_data(inline.get("data"))
                if blob:
                    images.append(blob)

    return images, interaction_id


@dataclass
class GenerationResult:
    """Output of a single Nano Banana 3 generation or decomposition request."""

    output_paths: list[Path]
    interaction_id: str | None
    model: str = MODEL_ID
    api_version: str = API_VERSION
    transport: str = "rest"


class NanoBanana3Driver:
    """Client wrapper for Gemini Nano Banana 3 (v1beta).

    Uses `google-genai` when installed (`http_options={"api_version": "v1beta"}`),
    with an automatic stdlib REST fallback so zero extra pip installs are required.
    """

    def __init__(
        self,
        env_var: str = "GEMINI_API_KEY",
        timeout_ms: int = DEFAULT_TIMEOUT_MS,
        model: str = MODEL_ID,
    ) -> None:
        self.env_var = env_var
        self.timeout_ms = timeout_ms
        self.model = model
        self._sdk_available = self._check_sdk()

    @staticmethod
    def _check_sdk() -> bool:
        try:
            import google.genai  # type: ignore  # noqa: F401
            return True
        except Exception:
            return False

    def build_interaction_payload(
        self,
        prompt: str,
        *,
        background: BackgroundMode = "transparent",
        mime_type: str = "image/png",
        image_size: ImageSize = "2K",
        thinking_level: ThinkingLevel = "high",
        reference_images: list[str | Path] | None = None,
        previous_interaction_id: str | None = None,
    ) -> dict[str, Any]:
        """Build an official v1beta Interactions API payload for gemini-nano-banana-3."""
        if reference_images:
            input_block: Any = []
            for img_path in reference_images:
                mime, b64 = _encode_image_b64(img_path)
                input_block.append({"type": "image", "mime_type": mime, "data": b64})
            input_block.append({"type": "text", "text": prompt})
        else:
            input_block = prompt

        payload: dict[str, Any] = {
            "model": self.model,
            "input": input_block,
            "response_format": {
                "type": "image",
                "background": background,
                "mime_type": mime_type,
                "image_size": image_size,
            },
            "generation_config": {
                "thinking_level": thinking_level,
            },
        }
        if previous_interaction_id:
            payload["previous_interaction_id"] = previous_interaction_id
        return payload

    def build_generate_content_payload(
        self,
        prompt: str,
        *,
        background: BackgroundMode = "transparent",
        image_size: ImageSize = "2K",
        thinking_level: ThinkingLevel = "high",
        reference_images: list[str | Path] | None = None,
    ) -> dict[str, Any]:
        """Build an official v1beta generateContent payload for gemini-nano-banana-3."""
        parts: list[dict[str, Any]] = []
        if reference_images:
            for img_path in reference_images:
                mime, b64 = _encode_image_b64(img_path)
                parts.append({"inlineData": {"mimeType": mime, "data": b64}})
        parts.append({"text": prompt})

        return {
            "contents": [{"role": "user", "parts": parts}],
            "generationConfig": {
                "responseModalities": ["IMAGE"],
                "thinkingConfig": {"thinkingLevel": thinking_level.upper()},
                "imageConfig": {
                    "background": background.upper(),
                    "imageSize": image_size,
                },
            },
        }

    def _post_json(self, url: str, payload: dict[str, Any], timeout_ms: int) -> dict[str, Any]:
        api_key = get_api_key(self.env_var)
        req = urllib.request.Request(
            url=url,
            data=json.dumps(payload).encode("utf-8"),
            headers={
                "Content-Type": "application/json",
                "x-goog-api-key": api_key,
            },
            method="POST",
        )
        try:
            with urllib.request.urlopen(req, timeout=timeout_ms / 1000.0) as resp:
                return json.loads(resp.read().decode("utf-8"))
        except urllib.error.HTTPError as exc:
            body = exc.read().decode("utf-8", errors="replace")[:500]
            raise NanoBananaApiError(
                f"Nano Banana 3 HTTP {exc.code} at {url}: {body}"
            ) from exc
        except urllib.error.URLError as exc:
            raise NanoBananaApiError(f"Network error calling Nano Banana 3: {exc.reason}") from exc
        except (TimeoutError, json.JSONDecodeError) as exc:
            raise NanoBananaApiError(f"Nano Banana 3 response error: {exc}") from exc

    def _run_via_sdk(
        self,
        payload: dict[str, Any],
        timeout_ms: int,
    ) -> tuple[list[bytes], str | None]:
        api_key = get_api_key(self.env_var)
        try:
            from google import genai  # type: ignore

            client = genai.Client(
                api_key=api_key,
                http_options={"api_version": API_VERSION, "timeout": timeout_ms},
            )
            interactions = getattr(client, "interactions", None)
            if interactions is None or not hasattr(interactions, "create"):
                raise NanoBananaApiError(
                    "Installed google-genai SDK does not expose client.interactions.create()."
                )
            kwargs: dict[str, Any] = {
                "model": payload["model"],
                "input": payload["input"],
                "response_format": payload["response_format"],
                "generation_config": payload["generation_config"],
            }
            if "previous_interaction_id" in payload:
                kwargs["previous_interaction_id"] = payload["previous_interaction_id"]

            resp = interactions.create(**kwargs)
            if hasattr(resp, "model_dump"):
                raw = resp.model_dump()
            elif hasattr(resp, "to_dict"):
                raw = resp.to_dict()
            elif isinstance(resp, dict):
                raw = resp
            else:
                raw = json.loads(json.dumps(resp, default=str))
            return _extract_images_from_response(raw)
        except (MissingApiKeyError, NanoBananaApiError):
            raise
        except Exception as exc:
            raise NanoBananaApiError(
                f"Nano Banana 3 google-genai SDK error ({type(exc).__name__}): {exc}"
            ) from exc

    def generate_transparent_sprite(
        self,
        prompt: str,
        output_path: str | Path,
        *,
        image_size: ImageSize = "2K",
        thinking_level: ThinkingLevel = "high",
        background: BackgroundMode = "transparent",
        reference_images: list[str | Path] | None = None,
        previous_interaction_id: str | None = None,
        use_generate_content: bool = False,
    ) -> GenerationResult:
        """Generate a single transparent RGBA PNG sprite via Nano Banana 3 v1beta."""
        out_path = Path(output_path)
        out_path.parent.mkdir(parents=True, exist_ok=True)

        if use_generate_content:
            payload = self.build_generate_content_payload(
                prompt,
                background=background,
                image_size=image_size,
                thinking_level=thinking_level,
                reference_images=reference_images,
            )
            url = f"{BASE_URL}/models/{self.model}:generateContent"
            raw = self._post_json(url, payload, self.timeout_ms)
            images, interaction_id = _extract_images_from_response(raw)
            transport = "rest-generateContent"
        else:
            payload = self.build_interaction_payload(
                prompt,
                background=background,
                mime_type="image/png",
                image_size=image_size,
                thinking_level=thinking_level,
                reference_images=reference_images,
                previous_interaction_id=previous_interaction_id,
            )
            if self._sdk_available:
                images, interaction_id = self._run_via_sdk(payload, self.timeout_ms)
                transport = "google-genai-sdk"
            else:
                url = f"{BASE_URL}/interactions"
                raw = self._post_json(url, payload, self.timeout_ms)
                images, interaction_id = _extract_images_from_response(raw)
                transport = "rest-interactions"

        if not images:
            raise NanoBananaApiError("Nano Banana 3 returned 0 image outputs.")

        out_path.write_bytes(images[0])
        return GenerationResult(
            output_paths=[out_path],
            interaction_id=interaction_id,
            transport=transport,
        )

    def decompose_layers(
        self,
        source_image: str | Path,
        output_dir: str | Path,
        *,
        layer_count: int = 5,
        layer_names: list[str] | None = None,
        prompt: str | None = None,
        image_size: ImageSize = "2K",
        thinking_level: ThinkingLevel = "high",
    ) -> GenerationResult:
        """Decompose a flat character sprite into 3-6 spatially aligned RGBA layers.

        Per official Nano Banana 3 documentation:
        - Uses `v1beta` with `thinking_level="high"` and extended `300_000` ms timeout.
        - Uses `background="auto"` so Layer 0 serves as the background plate and
          Layers 1..N are isolated full-canvas RGBA layers with inpainted hidden regions.
        """
        if not (3 <= layer_count <= 6):
            raise ValueError(f"layer_count must be between 3 and 6 (got {layer_count}).")

        out_dir = Path(output_dir)
        out_dir.mkdir(parents=True, exist_ok=True)

        default_prompt = (
            f"Decompose this character sprite into {layer_count} separate full-canvas "
            f"spatially registered RGBA PNG layers with hidden-area inpainting: "
            f"Layer 0 background plate, then isolated rig parts "
            f"(body+tail, head without ears, left ear, right ear, paws) cleanly aligned."
        )
        payload = self.build_interaction_payload(
            prompt or default_prompt,
            background="auto",
            mime_type="image/png",
            image_size=image_size,
            thinking_level=thinking_level,
            reference_images=[source_image],
        )

        if self._sdk_available:
            images, interaction_id = self._run_via_sdk(payload, LAYER_DECOMP_TIMEOUT_MS)
            transport = "google-genai-sdk"
        else:
            url = f"{BASE_URL}/interactions"
            raw = self._post_json(url, payload, LAYER_DECOMP_TIMEOUT_MS)
            images, interaction_id = _extract_images_from_response(raw)
            transport = "rest-interactions"

        if not images:
            raise NanoBananaApiError("Layer decomposition returned 0 layers.")

        paths: list[Path] = []
        for idx, blob in enumerate(images):
            name = (
                layer_names[idx]
                if layer_names and idx < len(layer_names)
                else f"layer_{idx:02d}"
            )
            dest = out_dir / f"{name}.png"
            dest.write_bytes(blob)
            paths.append(dest)

        return GenerationResult(
            output_paths=paths,
            interaction_id=interaction_id,
            transport=transport,
        )


class MultiTurnCharacterSession:
    """Maintains multi-turn identity lock via Nano Banana 3 Interactions API."""

    def __init__(self, driver: NanoBanana3Driver, reference_images: list[str | Path] | None = None) -> None:
        self.driver = driver
        self.reference_images = [Path(p) for p in (reference_images or [])]
        self.last_interaction_id: str | None = None
        self.history: list[dict[str, Any]] = []

    def generate_next(
        self,
        prompt: str,
        output_path: str | Path,
        *,
        image_size: ImageSize = "2K",
        thinking_level: ThinkingLevel = "high",
        background: BackgroundMode = "transparent",
    ) -> GenerationResult:
        refs = self.reference_images if self.last_interaction_id is None else None
        result = self.driver.generate_transparent_sprite(
            prompt=prompt,
            output_path=output_path,
            image_size=image_size,
            thinking_level=thinking_level,
            background=background,
            reference_images=refs,
            previous_interaction_id=self.last_interaction_id,
        )
        if result.interaction_id:
            self.last_interaction_id = result.interaction_id
        self.history.append(
            {
                "output": str(output_path),
                "interaction_id": result.interaction_id,
                "transport": result.transport,
            }
        )
        return result


# Curated Phase 0 prompt bank (used for both Nano Banana 3 API and Antigravity image-generator)
SNOWBALL_PHASE0_PROMPTS: dict[str, dict[str, str]] = {
    "master_idle": {
        "chroma": "#00FF00",
        "prompt": (
            "2.5D chibi vinyl-sticker desktop pet sprite of Snowball, an adorable chubby "
            "fluffy white bunny inspired by The Secret Life of Pets. Front-3/4 cute innocent "
            "idle standing pose, warm cream-white sculpted fur (#FAFBFD) with soft pale ice-blue "
            "volume shadows (#DCE4F2), huge glossy dark navy-blue eyes with crisp white catchlights, "
            "tiny pastel pink triangular nose, playful smile with two small white buck teeth, "
            "long white rabbit ears with soft pink inner ears (one ear playfully tilted slightly), "
            "stubby cute paws, clean dark charcoal contour lines (#2A303C). Designed to stay crisp "
            "at 48px-64px. Isolated on 100% flat pure chroma green (#00FF00) background, zero cast "
            "shadow, zero gradient, zero text, at least 15% empty green margin on all sides."
        ),
    },
    "rage_left_paw": {
        "chroma": "#00FF00",
        "prompt": (
            "Same exact Snowball chibi 2.5D vinyl-sticker white bunny character, matching proportions, "
            "warm-white fur (#FAFBFD), dark navy-blue eyes, pink inner ears, and dark charcoal outlines "
            "(#2A303C). Action pose: Chaotic Boss Bunny Rage & Left Paw Karate Punch — comically fierce "
            "furrowed eyebrows, wide intense determined eyes, shouting mouth showing two white buck teeth, "
            "left paw thrust forward in an energetic karate chop/punch, ears swept dynamically. "
            "Isolated on 100% flat pure chroma green (#00FF00) background, zero cast shadow, zero text, "
            "at least 15% empty green margin on all sides."
        ),
    },
    "loading_dumbbell": {
        "chroma": "#00FF00",
        "prompt": (
            "Same exact Snowball chibi 2.5D vinyl-sticker white bunny character. Action pose: Loading "
            "workout — bracing stubby bunny feet firmly and lifting a chunky matte bubblegum-pink mini "
            "hexagonal dumbbell (#F46BA6) with both paws, chubby puffed-out determined cheeks, squished "
            "intense cute eyes, ears flopped excitedly. Clean dark charcoal contour lines (#2A303C). "
            "Isolated on 100% flat pure chroma green (#00FF00) background, zero cast shadow, zero text, "
            "at least 15% empty green margin on all sides."
        ),
    },
    "carrot_prop": {
        "chroma": "#6A32FF",
        "prompt": (
            "Cute 2.5D chibi vinyl-sticker desktop pet prop: a plump stylized bright orange carrot "
            "(#F97316) with crisp bright green leafy top (#22C55E), subtle toy-like specular highlight "
            "and clean dark charcoal outline (#2A303C), tilted slightly at a charming 25-degree angle. "
            "Isolated on 100% flat deep royal violet (#6A32FF) background (NOT green), zero cast shadow, "
            "zero text, generous 18% empty violet margin on all sides."
        ),
    },
    "parts_sheet": {
        "chroma": "#00FF00",
        "prompt": (
            "Clean 2D/2.5D modular animation rig sprite parts sheet for the exact same Snowball chibi "
            "white bunny (warm-white fur #FAFBFD, ice-blue shading #DCE4F2, dark navy-blue shiny eyes, "
            "pink nose, two buck teeth, pastel pink inner ears, dark charcoal outline #2A303C). "
            "Arrange EXACTLY 7 completely separated, non-overlapping pieces with wide empty green space "
            "between every piece and NO text labels or grid lines: "
            "Top row (left to right): 1) cute round bunny head facing front-3/4 WITHOUT ears, "
            "2) isolated long left rabbit ear, 3) isolated long right rabbit ear. "
            "Bottom row (left to right): 4) chubby round white bunny torso body with hind feet WITHOUT "
            "head, arms, or tail, 5) isolated stubby left paw, 6) isolated stubby right paw, "
            "7) isolated fluffy white round cotton puff tail. "
            "100% flat pure chroma green (#00FF00) background, zero shadows, generous margin around all edges."
        ),
    },
}
