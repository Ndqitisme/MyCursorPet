/**
 * Skin Pack Loaders: loadSkinFromUrl, loadSkinFromZip (.petpack), and built-in fallback skins.
 */

import {
  CANONICAL_VIEWS,
  EXPRESSIONS,
  SKIN_STATES,
  STATE_DEFS,
  type AtlasData,
  type LoadedActs,
  type CanvasImageLike,
  type ExpressionId,
  type LoadedSkin,
  type RigData,
  type SkinManifest,
} from "../types.js";
import { createDefaultRig } from "../engine/rig-renderer.js";
import { isSafeRelativePath, sanitizeRelativePath, unzipBuffer } from "./unzip.js";

const MIME_BY_EXT: Record<string, string> = {
  png: "image/png",
  webp: "image/webp",
  jpg: "image/jpeg",
  jpeg: "image/jpeg",
  wav: "audio/wav",
  ogg: "audio/ogg",
  mp3: "audio/mpeg",
  m4a: "audio/mp4",
  json: "application/json",
};

function guessMime(path: string): string {
  const ext = path.split(".").pop()?.toLowerCase() ?? "";
  return MIME_BY_EXT[ext] ?? "application/octet-stream";
}

function joinUrl(base: string, rel: string): string {
  const safe = sanitizeRelativePath(rel);
  const cleanBase = base.endsWith("/") ? base : `${base}/`;
  return `${cleanBase}${safe}`;
}

function dirOf(relPath: string): string {
  const idx = relPath.lastIndexOf("/");
  return idx >= 0 ? relPath.slice(0, idx) : "";
}

function resolveRelativeFrom(baseRelDir: string, rel: string): string {
  const cleanRel = sanitizeRelativePath(rel);
  if (!baseRelDir) return cleanRel;
  return sanitizeRelativePath(`${baseRelDir}/${cleanRel}`);
}

async function loadImageFromUrl(url: string): Promise<CanvasImageLike | null> {
  if (typeof Image === "undefined") return null;
  return new Promise((resolve) => {
    const img = new Image();
    img.crossOrigin = "anonymous";
    img.onload = () => resolve(img);
    img.onerror = () => resolve(null);
    img.src = url;
  });
}

async function loadImageFromBytes(
  bytes: Uint8Array,
  mime: string,
  objectUrls: string[]
): Promise<CanvasImageLike | null> {
  if (typeof Blob === "undefined") return null;
  const copy = new Uint8Array(bytes.byteLength);
  copy.set(bytes);
  const blob = new Blob([copy], { type: mime });
  if (typeof createImageBitmap === "function") {
    try {
      return await createImageBitmap(blob);
    } catch {
      // Fallback to HTMLImageElement below
    }
  }
  if (typeof URL !== "undefined" && typeof Image !== "undefined") {
    const url = URL.createObjectURL(blob);
    objectUrls.push(url);
    return loadImageFromUrl(url);
  }
  return null;
}

/** A rig with a missing table would throw on every frame, so it is refused at load time. */
function parseRig(raw: unknown): RigData {
  const r = raw as Partial<RigData> | null;
  const ok =
    r !== null &&
    typeof r === "object" &&
    Array.isArray(r.bones) &&
    Array.isArray(r.springs) &&
    Array.isArray(r.parts) &&
    [r.animations, r.canvasSize, r.zOrderByView].every((v) => v !== null && typeof v === "object");
  if (!ok) throw new Error("Invalid rig.json: bones, springs, parts, animations, canvasSize and zOrderByView are required");
  return r as RigData;
}

function validateManifestBasic(raw: unknown): SkinManifest {
  if (!raw || typeof raw !== "object" || Array.isArray(raw)) {
    throw new Error("Invalid manifest.json: expected a JSON object");
  }
  const m = raw as Partial<SkinManifest>;
  const missing: string[] = [];

  if (!m.id || typeof m.id !== "string" || !/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(m.id)) {
    missing.push("id");
  }
  if (!m.name || typeof m.name.vi !== "string" || !m.name.vi.trim() || typeof m.name.en !== "string" || !m.name.en.trim()) {
    missing.push("name.{vi,en}");
  }
  if (!m.animations || typeof m.animations !== "object" || Object.keys(m.animations).length === 0) {
    missing.push("animations");
  }
  if (
    !m.hotspotAnchor ||
    typeof m.hotspotAnchor !== "object" ||
    typeof m.hotspotAnchor.x !== "number" ||
    typeof m.hotspotAnchor.y !== "number" ||
    !Number.isFinite(m.hotspotAnchor.x) ||
    !Number.isFinite(m.hotspotAnchor.y)
  ) {
    missing.push("hotspotAnchor.{x,y}");
  }
  if (
    !m.outlineTheme ||
    typeof m.outlineTheme !== "object" ||
    typeof m.outlineTheme.innerHex !== "string" ||
    typeof m.outlineTheme.outerHex !== "string" ||
    typeof m.outlineTheme.shadowRgba !== "string"
  ) {
    missing.push("outlineTheme.{innerHex,outerHex,shadowRgba}");
  }
  if (
    !m.prop ||
    typeof m.prop !== "object" ||
    typeof m.prop.id !== "string" ||
    !m.prop.id.trim() ||
    !m.prop.label ||
    typeof m.prop.label.vi !== "string" ||
    typeof m.prop.label.en !== "string"
  ) {
    missing.push("prop.{id,label}");
  }

  if (missing.length > 0) {
    throw new Error(
      `Invalid manifest.json: missing or invalid required field(s): ${missing.join(", ")}`
    );
  }

  if (m.atlasPath) m.atlasPath = m.atlasPath.replace(/^(\.\/)+/, "");
  if (m.acts?.atlasPath) m.acts.atlasPath = m.acts.atlasPath.replace(/^(\.\/)+/, "");
  if (m.rigPath) m.rigPath = m.rigPath.replace(/^(\.\/)+/, "");

  // Security check on manifest relative paths
  const pathFields: (string | undefined)[] = [
    m.atlasPath,
    m.acts?.atlasPath,
    m.rigPath,
    m.avatar,
    m.prop?.icon,
    m.prop?.sprite,
    ...Object.values(m.sounds ?? {}),
  ];
  for (const p of pathFields) {
    if (p && !isSafeRelativePath(p)) {
      throw new Error(`Invalid manifest.json: unsafe asset path "${p}"`);
    }
  }

  // Normalize optional fields safely
  const normalized: SkinManifest = {
    ...(m as SkinManifest),
    description: m.description ?? { vi: "", en: "" },
    defaultMode: m.defaultMode === "replace" ? "replace" : "companion",
    companionOffsetPx:
      m.companionOffsetPx &&
      typeof m.companionOffsetPx.x === "number" &&
      typeof m.companionOffsetPx.y === "number"
        ? m.companionOffsetPx
        : { x: 28, y: 24 },
    displaySizePx:
      typeof m.displaySizePx === "number" && Number.isFinite(m.displaySizePx)
        ? m.displaySizePx
        : 64,
    speechLines: m.speechLines ?? { vi: ["!"], en: ["!"] },
    sounds: m.sounds ?? {},
  };

  return normalized;
}

/**
 * Create a complete, 100% spec-compliant built-in fallback skin (Snowball or Mochi Cat)
 * so the SDK always works instantly even offline or before assets finish loading.
 */
export function createFallbackSkin(skinId = "snowball"): LoadedSkin {
  const isCat = skinId.includes("cat") || skinId === "muc";
  const id = isCat ? "mochi-cat" : skinId || "snowball";

  const actionLabels: SkinManifest["actionLabels"] = isCat
    ? {
        idle: { vi: "Đứng nghỉ", en: "Idle" },
        walk: { vi: "Bước đi", en: "Walk" },
        run: { vi: "Chạy nhanh", en: "Run" },
        sit: { vi: "Ngồi ngoan", en: "Sit" },
        loading: { vi: "Chờ tải", en: "Loading" },
        lie_down: { vi: "Nằm dài", en: "Lie down" },
        sleep: { vi: "Ngủ khò", en: "Sleep" },
        wake_up: { vi: "Tỉnh giấc", en: "Wake up" },
        stretch: { vi: "Vươn vai", en: "Stretch" },
        left_paw: { vi: "Vả tay trái", en: "Left paw" },
        right_paw: { vi: "Vả tay phải", en: "Right paw" },
        both_paws: { vi: "Song chưởng mèo", en: "Both paws" },
        drag_toy: { vi: "Vờn cuộn len", en: "Play yarn" },
        roll: { vi: "Lăn tròn", en: "Roll" },
        voice: { vi: "Kêu Meo", en: "Meow" },
        purr_turn: { vi: "Gừ nũng nịu", en: "Purr & turn" },
        spin_fall: { vi: "Quay choáng", en: "Spin & fall" },
      }
    : {
        idle: { vi: "Đứng thở", en: "Idle" },
        walk: { vi: "Nhảy lò cò", en: "Bunny hop" },
        run: { vi: "Phi nước đại", en: "Zoomies" },
        sit: { vi: "Mắt cún con", en: "Sit cute" },
        loading: { vi: "Nâng tạ hồng", en: "Lift dumbbell" },
        lie_down: { vi: "Nằm duỗi chân", en: "Lie down" },
        sleep: { vi: "Ngủ cục bông", en: "Sleep" },
        wake_up: { vi: "Giật mình dậy", en: "Wake up" },
        stretch: { vi: "Vươn vai dài", en: "Stretch" },
        left_paw: { vi: "Đấm trái", en: "Left jab" },
        right_paw: { vi: "Vả phải", en: "Right slap" },
        both_paws: { vi: "Song chưởng đại ca", en: "Boss slam" },
        drag_toy: { vi: "Tha cà rốt", en: "Carry carrot" },
        roll: { vi: "Lăn cầu tuyết", en: "Snowball roll" },
        voice: { vi: "Gầm đại ca", en: "Fluffy shout" },
        purr_turn: { vi: "Xoay nũng nịu", en: "Happy spin" },
        spin_fall: { vi: "Choáng ngã ngửa", en: "Dizzy fall" },
      };

  const animations = {} as SkinManifest["animations"];
  for (const st of SKIN_STATES) {
    const def = STATE_DEFS[st];
    const directional = st === "idle" || st === "walk" || st === "run" || st === "drag_toy";
    animations[st] = {
      mode: "rig",
      fps: 60,
      loop: def.loop,
      frameCount: 24,
      directional,
      directions: directional ? [...CANONICAL_VIEWS] : ["S"],
      ...(directional ? { mirrorMap: { SE: "SW", E: "W", NE: "NW" } } : {}),
      expression: def.expression,
      effect: def.effect,
      ...(def.entrySound ? { sound: def.entrySound } : {}),
    };
  }

  const manifest: SkinManifest = {
    schemaVersion: "1.0.0",
    id,
    version: "1.0.0",
    author: "MyCursorPet",
    license: isCat ? "MIT" : "Personal-Use-Only",
    name: isCat
      ? { vi: "Mochi Cat (Mèo Tam Thể)", en: "Mochi Cat" }
      : { vi: "Snowball (Thỏ Đại Ca)", en: "Snowball" },
    description: isCat
      ? {
          vi: "Mèo tam thể kem-caramel tinh nghịch thích vờn cuộn len.",
          en: "Playful cream-caramel calico cat who loves chasing yarn.",
        }
      : {
          vi: "Thỏ trắng xù hai mặt: mắt long lanh ngây thơ và đại ca gầm rú.",
          en: "Fluffy white bunny with innocent eyes and chaotic boss energy.",
        },
    accentColorHex: isCat ? "#F5B731" : "#F97316",
    defaultMode: "companion",
    companionOffsetPx: { x: 28, y: 24 },
    hotspotAnchor: { x: 0.5, y: 0.88 },
    displaySizePx: 64,
    outlineTheme: {
      innerHex: "#2A303C",
      outerHex: "#FFFFFF",
      innerWidthPx: 1.5,
      outerWidthPx: 3,
      shadowRgba: "rgba(15, 23, 42, 0.16)",
    },
    prop: isCat
      ? {
          id: "yarn",
          label: { vi: "Cuộn len", en: "Yarn ball" },
          icon: "props/yarn_icon.png",
          sprite: "props/yarn.png",
          displaySizePx: 36,
          anchor: { x: 0.5, y: 0.5 },
        }
      : {
          id: "carrot",
          label: { vi: "Củ cà rốt", en: "Carrot" },
          icon: "props/carrot_icon.png",
          sprite: "props/carrot.png",
          displaySizePx: 36,
          anchor: { x: 0.5, y: 0.5 },
        },
    actionLabels,
    speechLines: isCat
      ? { vi: ["MEO!", "GỪ GỪ~", "CUỘN LEN!"], en: ["MEOW!", "PURR~", "YARN!"] }
      : {
          vi: ["XÙ BÔNG ĐÂY!", "GRRR!", "CÀ RỐT ĐÂU!"],
          en: ["FLUFFY!", "GRRR!", "CARROT!"],
        },
    soundSynthPreset: isCat ? "cat" : "bunny",
    volumeScale: 0.85,
    sounds: {
      voice: "sounds/voice.wav",
    },
    animations,
  };

  return {
    id,
    isFallback: true,
    manifest,
    atlas: null,
    atlasImage: null,
    rig: createDefaultRig(id),
    partImages: {},
    expressionImages: {},
    propImage: null,
    soundUrls: {},
  };
}

/**
 * Normalize Phase 0 flat atlas (if encountered) or validate canonical AtlasData.
 */
function parseAtlasJson(raw: unknown): AtlasData | null {
  if (!raw || typeof raw !== "object") return null;
  const a = raw as Partial<AtlasData>;
  if (!a.frames || typeof a.frames !== "object" || !a.frameWidth || !a.frameHeight) return null;
  return a as AtlasData;
}

/** Extra movements are optional: anything missing or malformed just leaves the skin without them. */
async function buildActs(
  raw: unknown,
  load: (rel: string) => Promise<CanvasImageLike | null>
): Promise<LoadedActs | undefined> {
  const atlas = parseAtlasJson(raw);
  if (!atlas) return undefined;
  for (const rel of [atlas.imageWebp, atlas.imagePng]) {
    const image = rel && isSafeRelativePath(rel) ? await load(rel) : null;
    if (image) return { frames: atlas.frames as LoadedActs["frames"], image };
  }
  return undefined;
}

/**
 * Load a skin pack from a directory URL (e.g. "/skins/snowball") or manifest URL ("/skins/snowball/manifest.json").
 */
export async function loadSkinFromUrl(baseUrl: string): Promise<LoadedSkin> {
  if (!baseUrl || typeof baseUrl !== "string") {
    throw new Error("loadSkinFromUrl requires a non-empty URL string");
  }
  const normalized = baseUrl.trim();
  const isManifestUrl = normalized.endsWith("manifest.json");
  const manifestUrl = isManifestUrl
    ? normalized
    : `${normalized.replace(/\/+$/, "")}/manifest.json`;
  const rootBase = isManifestUrl
    ? normalized.slice(0, normalized.length - "manifest.json".length)
    : `${normalized.replace(/\/+$/, "")}/`;

  const res = await fetch(manifestUrl);
  if (!res.ok) {
    throw new Error(`Failed to fetch skin manifest (${res.status}): ${manifestUrl}`);
  }
  const manifest = validateManifestBasic(await res.json());

  const atlasRel = manifest.atlasPath ?? "atlas/atlas.json";
  const rigRel = manifest.rigPath ?? "rig/rig.json";

  // Load atlas.json and rig.json in parallel (either may be absent if skin only uses one mode)
  const [atlasRaw, rigRaw] = await Promise.all([
    fetch(joinUrl(rootBase, atlasRel))
      .then((r) => (r.ok ? r.json() : null))
      .catch(() => null),
    fetch(joinUrl(rootBase, rigRel))
      .then((r) => (r.ok ? r.json() : null))
      .catch(() => null),
  ]);

  const atlas = parseAtlasJson(atlasRaw);
  const rig = rigRaw === null ? createDefaultRig(manifest.id) : parseRig(rigRaw);

  // Load atlas image (WebP preferred, PNG fallback)
  let atlasImage: CanvasImageLike | null = null;
  if (atlas) {
    const atlasDir = dirOf(atlasRel);
    if (atlas.imageWebp && isSafeRelativePath(atlas.imageWebp)) {
      atlasImage = await loadImageFromUrl(joinUrl(rootBase, resolveRelativeFrom(atlasDir, atlas.imageWebp)));
    }
    if (!atlasImage && atlas.imagePng && isSafeRelativePath(atlas.imagePng)) {
      atlasImage = await loadImageFromUrl(joinUrl(rootBase, resolveRelativeFrom(atlasDir, atlas.imagePng)));
    }
  }

  // Load rig part images & expression overlays in parallel
  const partImages: Record<string, CanvasImageLike> = {};
  const expressionImages: Partial<Record<ExpressionId, CanvasImageLike>> = {};
  const rigDir = dirOf(rigRel);

  const imageJobs: Promise<void>[] = [];
  if (rig && Array.isArray(rig.parts)) {
    const uniqueSrcs = new Set<string>();
    for (const part of rig.parts) {
      if (part.image && isSafeRelativePath(part.image)) uniqueSrcs.add(part.image);
      if (part.imagesByView) {
        for (const v of Object.values(part.imagesByView)) {
          if (v && isSafeRelativePath(v)) uniqueSrcs.add(v);
        }
      }
    }
    for (const src of uniqueSrcs) {
      imageJobs.push(
        (async () => {
          // Try relative to rig directory first, then relative to skin root
          let img = await loadImageFromUrl(joinUrl(rootBase, resolveRelativeFrom(rigDir, src)));
          if (!img && rigDir) {
            img = await loadImageFromUrl(joinUrl(rootBase, src));
          }
          if (img) partImages[src] = img;
        })()
      );
    }
  }

  if (rig?.expressions) {
    for (const exprId of EXPRESSIONS) {
      const overlay = rig.expressions[exprId]?.overlayImage;
      if (overlay && isSafeRelativePath(overlay)) {
        imageJobs.push(
          (async () => {
            let img = await loadImageFromUrl(joinUrl(rootBase, resolveRelativeFrom(rigDir, overlay)));
            if (!img && rigDir) {
              img = await loadImageFromUrl(joinUrl(rootBase, overlay));
            }
            if (img) expressionImages[exprId] = img;
          })()
        );
      }
    }
  }

  // Load draggable prop sprite
  let propImage: CanvasImageLike | null = null;
  if (manifest.prop?.sprite && isSafeRelativePath(manifest.prop.sprite)) {
    imageJobs.push(
      loadImageFromUrl(joinUrl(rootBase, manifest.prop.sprite)).then((img) => {
        propImage = img;
      })
    );
  }

  await Promise.all(imageJobs);

  const actsRel = manifest.acts?.atlasPath;
  const actsReady = actsRel
    ? fetch(joinUrl(rootBase, actsRel))
        .then((r) => (r.ok ? r.json() : null))
        .then((raw) => buildActs(raw, (rel) => loadImageFromUrl(joinUrl(rootBase, resolveRelativeFrom(dirOf(actsRel), rel)))))
        .catch(() => undefined)
    : undefined;

  // Resolve sound URLs
  const soundUrls: Record<string, string> = {};
  for (const [cue, rel] of Object.entries(manifest.sounds ?? {})) {
    if (rel && isSafeRelativePath(rel)) {
      soundUrls[cue] = joinUrl(rootBase, rel);
    }
  }

  const skin: LoadedSkin = {
    id: manifest.id,
    baseUrl: rootBase,
    isFallback: false,
    manifest,
    atlas,
    atlasImage,
    rig,
    partImages,
    expressionImages,
    propImage,
    propIconUrl: manifest.prop?.icon ? joinUrl(rootBase, manifest.prop.icon) : undefined,
    avatarUrl: manifest.avatar ? joinUrl(rootBase, manifest.avatar) : undefined,
    soundUrls,
  };
  // The pet appears without waiting for its extra movements.
  void actsReady?.then((acts) => {
    if (acts) skin.acts = acts;
  });
  return skin;
}

/**
 * Load a `.petpack` ZIP archive (Blob, ArrayBuffer, or Uint8Array) with zero external dependencies.
 */
export async function loadSkinFromZip(
  fileOrBuffer: Blob | ArrayBuffer | Uint8Array
): Promise<LoadedSkin> {
  const rawEntries = await unzipBuffer(fileOrBuffer);
  const names = Object.keys(rawEntries);
  if (names.length === 0) {
    throw new Error("Invalid .petpack archive: archive is empty");
  }

  // Locate manifest.json either at root or inside a single top-level directory
  let prefix = "";
  if (!rawEntries["manifest.json"]) {
    const manifestEntry = names.find(
      (n) => n.endsWith("/manifest.json") && n.split("/").length === 2
    );
    if (!manifestEntry) {
      throw new Error("Invalid .petpack archive: missing manifest.json");
    }
    prefix = manifestEntry.slice(0, manifestEntry.length - "manifest.json".length);
  }

  const files: Record<string, Uint8Array> = {};
  for (const [k, v] of Object.entries(rawEntries)) {
    if (prefix && !k.startsWith(prefix)) continue;
    const rel = prefix ? k.slice(prefix.length) : k;
    if (rel) files[rel] = v;
  }

  const decoder = new TextDecoder("utf-8");
  const manifestBytes = files["manifest.json"];
  if (!manifestBytes) {
    throw new Error("Invalid .petpack archive: missing manifest.json");
  }
  const manifest = validateManifestBasic(JSON.parse(decoder.decode(manifestBytes)));

  const objectUrls: string[] = [];
  const atlasRel = manifest.atlasPath ?? "atlas/atlas.json";
  const rigRel = manifest.rigPath ?? "rig/rig.json";

  let atlas: AtlasData | null = null;
  let atlasImage: CanvasImageLike | null = null;
  if (files[atlasRel]) {
    atlas = parseAtlasJson(JSON.parse(decoder.decode(files[atlasRel])));
    if (atlas) {
      const atlasDir = dirOf(atlasRel);
      const webpKey = atlas.imageWebp ? resolveRelativeFrom(atlasDir, atlas.imageWebp) : "";
      const pngKey = atlas.imagePng ? resolveRelativeFrom(atlasDir, atlas.imagePng) : "";
      if (webpKey && files[webpKey]) {
        atlasImage = await loadImageFromBytes(files[webpKey], "image/webp", objectUrls);
      }
      if (!atlasImage && pngKey && files[pngKey]) {
        atlasImage = await loadImageFromBytes(files[pngKey], "image/png", objectUrls);
      }
    }
  }

  const actsRel = manifest.acts?.atlasPath;
  const acts =
    actsRel && files[actsRel]
      ? await buildActs(JSON.parse(decoder.decode(files[actsRel])), async (rel) => {
          const data = files[resolveRelativeFrom(dirOf(actsRel), rel)];
          return data ? loadImageFromBytes(data, guessMime(rel), objectUrls) : null;
        })
      : undefined;

  const rig: RigData = files[rigRel]
    ? parseRig(JSON.parse(decoder.decode(files[rigRel])))
    : createDefaultRig(manifest.id);

  const rigDir = dirOf(rigRel);
  const partImages: Record<string, CanvasImageLike> = {};
  const expressionImages: Partial<Record<ExpressionId, CanvasImageLike>> = {};

  const lookupFile = (baseDir: string, rel: string): Uint8Array | undefined => {
    if (!isSafeRelativePath(rel)) return undefined;
    const fromDir = baseDir ? resolveRelativeFrom(baseDir, rel) : rel;
    return files[fromDir] ?? files[rel];
  };

  if (Array.isArray(rig.parts)) {
    const seen = new Set<string>();
    for (const part of rig.parts) {
      const candidates = [part.image, ...Object.values(part.imagesByView ?? {})].filter(
        (x): x is string => Boolean(x)
      );
      for (const src of candidates) {
        if (seen.has(src)) continue;
        seen.add(src);
        const data = lookupFile(rigDir, src);
        if (data) {
          const img = await loadImageFromBytes(data, guessMime(src), objectUrls);
          if (img) partImages[src] = img;
        }
      }
    }
  }

  if (rig.expressions) {
    for (const exprId of EXPRESSIONS) {
      const overlay = rig.expressions[exprId]?.overlayImage;
      if (overlay) {
        const data = lookupFile(rigDir, overlay);
        if (data) {
          const img = await loadImageFromBytes(data, guessMime(overlay), objectUrls);
          if (img) expressionImages[exprId] = img;
        }
      }
    }
  }

  let propImage: CanvasImageLike | null = null;
  if (manifest.prop?.sprite) {
    const data = files[manifest.prop.sprite];
    if (data) {
      propImage = await loadImageFromBytes(data, guessMime(manifest.prop.sprite), objectUrls);
    }
  }

  const makeObjectUrl = (rel: string | undefined): string | undefined => {
    if (!rel || !files[rel] || typeof Blob === "undefined" || typeof URL === "undefined") {
      return undefined;
    }
    const copy = new Uint8Array(files[rel].byteLength);
    copy.set(files[rel]);
    const url = URL.createObjectURL(new Blob([copy], { type: guessMime(rel) }));
    objectUrls.push(url);
    return url;
  };

  const soundUrls: Record<string, string> = {};
  const soundBuffers: Record<string, ArrayBuffer> = {};
  for (const [cue, rel] of Object.entries(manifest.sounds ?? {})) {
    if (rel && files[rel]) {
      const bytes = files[rel];
      const copy = new Uint8Array(bytes.byteLength);
      copy.set(bytes);
      soundBuffers[cue] = copy.buffer;
      const url = makeObjectUrl(rel);
      if (url) soundUrls[cue] = url;
    }
  }

  return {
    id: manifest.id,
    isFallback: false,
    manifest,
    atlas,
    atlasImage,
    acts,
    rig,
    partImages,
    expressionImages,
    propImage,
    propIconUrl: makeObjectUrl(manifest.prop?.icon),
    avatarUrl: makeObjectUrl(manifest.avatar),
    soundUrls,
    soundBuffers,
    dispose: () => {
      if (typeof URL !== "undefined") {
        for (const u of objectUrls) {
          try {
            URL.revokeObjectURL(u);
          } catch {
            // ignore
          }
        }
      }
      objectUrls.length = 0;
    },
  };
}
