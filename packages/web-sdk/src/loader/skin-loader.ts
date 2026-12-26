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

/** Folder of a path in the pack, with its slash; empty at the root. */
function dirOf(relPath: string): string {
  return relPath.slice(0, relPath.lastIndexOf("/") + 1);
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
  objectUrls: string[],
  bitmaps: ImageBitmap[]
): Promise<CanvasImageLike | null> {
  if (typeof Blob === "undefined") return null;
  const blob = new Blob([new Uint8Array(bytes)], { type: mime });
  if (typeof createImageBitmap === "function") {
    try {
      const bmp = await createImageBitmap(blob);
      bitmaps.push(bmp);
      return bmp;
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

const isObj = (v: unknown): v is Record<string, unknown> => Boolean(v && typeof v === "object" && !Array.isArray(v));
const isNum = (v: unknown): v is number => typeof v === "number" && Number.isFinite(v);
const isStr = (v: unknown): v is string => typeof v === "string";

function validateManifestBasic(raw: unknown): SkinManifest {
  if (!isObj(raw)) throw new Error("Invalid manifest.json: expected a JSON object");
  const m = raw as Partial<SkinManifest>;
  const missing: string[] = [];

  if (!isStr(m.id) || !/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(m.id)) missing.push("id");
  if (!isObj(m.name) || !isStr(m.name.vi) || !m.name.vi.trim() || !isStr(m.name.en) || !m.name.en.trim()) missing.push("name.{vi,en}");
  if (!isObj(m.animations) || Object.keys(m.animations).length === 0) missing.push("animations");
  if (!isObj(m.hotspotAnchor) || !isNum(m.hotspotAnchor.x) || !isNum(m.hotspotAnchor.y)) missing.push("hotspotAnchor.{x,y}");
  if (!isObj(m.outlineTheme) || !isStr(m.outlineTheme.innerHex) || !isStr(m.outlineTheme.outerHex) || !isStr(m.outlineTheme.shadowRgba)) missing.push("outlineTheme.{innerHex,outerHex,shadowRgba}");
  if (!isObj(m.prop) || !isStr(m.prop.id) || !m.prop.id.trim() || !isObj(m.prop.label) || !isStr(m.prop.label.vi) || !isStr(m.prop.label.en)) missing.push("prop.{id,label}");

  if (missing.length > 0) {
    throw new Error(`Invalid manifest.json: missing or invalid required field(s): ${missing.join(", ")}`);
  }

  if (m.atlasPath) m.atlasPath = m.atlasPath.replace(/^(\.\/)+/, "");
  if (m.acts?.atlasPath) m.acts.atlasPath = m.acts.atlasPath.replace(/^(\.\/)+/, "");
  if (m.rigPath) m.rigPath = m.rigPath.replace(/^(\.\/)+/, "");

  // Security check on manifest relative paths
  for (const p of [m.atlasPath, m.acts?.atlasPath, m.rigPath, m.avatar, m.prop?.icon, m.prop?.sprite, ...Object.values(m.sounds ?? {})]) {
    if (p && !isSafeRelativePath(p)) throw new Error(`Invalid manifest.json: unsafe asset path "${p}"`);
  }

  return {
    ...(m as SkinManifest),
    description: m.description ?? { vi: "", en: "" },
    defaultMode: m.defaultMode === "replace" ? "replace" : "companion",
    companionOffsetPx: isObj(m.companionOffsetPx) && isNum(m.companionOffsetPx.x) && isNum(m.companionOffsetPx.y) ? m.companionOffsetPx : { x: 30, y: 4 },
    displaySizePx: isNum(m.displaySizePx) ? m.displaySizePx : 64,
    speechLines: m.speechLines ?? { vi: ["!"], en: ["!"] },
    sounds: m.sounds ?? {},
  };
}

const FALLBACK_LABELS: readonly [string, string][] = [
  ["Đứng thở", "Idle"], ["Bước đi", "Walk"], ["Chạy nhanh", "Run"], ["Ngồi ngoan", "Sit"],
  ["Đang tải", "Loading"], ["Nằm dài", "Lie down"], ["Ngủ khò", "Sleep"], ["Tỉnh giấc", "Wake up"],
  ["Vươn vai", "Stretch"], ["Vả trái", "Left paw"], ["Vả phải", "Right paw"],
  ["Song chưởng", "Both paws"], ["Vờn đồ chơi", "Play toy"], ["Lăn tròn", "Roll"],
  ["Kêu", "Voice"], ["Xoay nũng nịu", "Purr & turn"], ["Quay choáng", "Spin & fall"],
];

/**
 * Create a complete, 100% spec-compliant built-in fallback skin (Snowball or Mochi Cat)
 * so the SDK always works instantly even offline or before assets finish loading.
 */
export function createFallbackSkin(skinId = "snowball"): LoadedSkin {
  const isCat = skinId.includes("cat") || skinId === "muc";
  const id = isCat ? "mochi-cat" : skinId || "snowball";

  const actionLabels = {} as SkinManifest["actionLabels"];
  const animations = {} as SkinManifest["animations"];
  SKIN_STATES.forEach((st, idx) => {
    const [vi, en] = FALLBACK_LABELS[idx];
    actionLabels[st] = { vi, en };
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
  });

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
    companionOffsetPx: { x: 30, y: 4 },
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

/** Reads one file of a pack by its path from the pack root; null when the pack does not have it. */
interface PackReader {
  json(rel: string): Promise<unknown>;
  image(rel: string): Promise<CanvasImageLike | null>;
}

/** The first picture found, trying each [folder, path] in turn. */
async function firstImage(pack: PackReader, ...places: [string, string | null | undefined][]): Promise<CanvasImageLike | null> {
  for (const [dir, rel] of places) {
    const image = rel && isSafeRelativePath(rel) ? await pack.image(dir + sanitizeRelativePath(rel)) : null;
    if (image) return image;
  }
  return null;
}

async function readAtlas(pack: PackReader, atlasRel: string, raw: unknown): Promise<[AtlasData | null, CanvasImageLike | null]> {
  const atlas = parseAtlasJson(raw);
  const dir = dirOf(atlasRel);
  return [atlas, atlas && (await firstImage(pack, [dir, atlas.imageWebp], [dir, atlas.imagePng]))];
}

/** Extra movements are optional: anything missing or malformed just leaves the skin without them. */
async function readActs(pack: PackReader, manifest: SkinManifest): Promise<LoadedActs | undefined> {
  const rel = manifest.acts?.atlasPath;
  if (!rel) return undefined;
  try {
    const [atlas, image] = await readAtlas(pack, rel, await pack.json(rel));
    return image && atlas
      ? {
          frames: atlas.frames as LoadedActs["frames"],
          image,
          frameWidth: atlas.frameWidth,
          frameHeight: atlas.frameHeight,
        }
      : undefined;
  } catch {
    return undefined;
  }
}

/** Atlas, rig and pictures: either atlas or rig may be absent if the skin only uses one mode. */
async function readPack(pack: PackReader, manifest: SkinManifest) {
  const atlasRel = manifest.atlasPath ?? "atlas/atlas.json";
  const rigRel = manifest.rigPath ?? "rig/rig.json";
  const [atlasRaw, rigRaw] = await Promise.all([pack.json(atlasRel), pack.json(rigRel)]);
  const rig = rigRaw === null ? createDefaultRig(manifest.id) : parseRig(rigRaw);
  const [atlas, atlasImage] = await readAtlas(pack, atlasRel, atlasRaw);

  const rigDir = dirOf(rigRel);
  const partImages: Record<string, CanvasImageLike> = {};
  const expressionImages: Partial<Record<ExpressionId, CanvasImageLike>> = {};
  // Relative to the rig folder first, then to the pack root
  const loadInto = async <K extends string>(into: Partial<Record<K, CanvasImageLike>>, key: K, rel: string | null | undefined) => {
    const image = await firstImage(pack, [rigDir, rel], ["", rigDir && rel]);
    if (image) into[key] = image;
  };
  const parts = new Set(rig.parts.flatMap((p) => [p.image, ...Object.values(p.imagesByView ?? {})]));
  const [propImage] = await Promise.all([
    firstImage(pack, ["", manifest.prop?.sprite]),
    ...[...parts].map((rel) => rel && loadInto(partImages, rel, rel)),
    ...EXPRESSIONS.map((id) => loadInto(expressionImages, id, rig.expressions?.[id]?.overlayImage)),
  ]);
  return { id: manifest.id, isFallback: false, manifest, atlas, atlasImage, rig, partImages, expressionImages, propImage };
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

  const pack: PackReader = {
    json: (rel) =>
      fetch(joinUrl(rootBase, rel))
        .then((r) => (r.ok ? r.json() : null))
        .catch(() => null),
    image: (rel) => loadImageFromUrl(joinUrl(rootBase, rel)),
  };
  const content = await readPack(pack, manifest);

  // Resolve sound URLs
  const soundUrls: Record<string, string> = {};
  for (const [cue, rel] of Object.entries(manifest.sounds ?? {})) {
    if (rel && isSafeRelativePath(rel)) {
      soundUrls[cue] = joinUrl(rootBase, rel);
    }
  }

  const skin: LoadedSkin = {
    ...content,
    baseUrl: rootBase,
    propIconUrl: manifest.prop?.icon ? joinUrl(rootBase, manifest.prop.icon) : undefined,
    avatarUrl: manifest.avatar ? joinUrl(rootBase, manifest.avatar) : undefined,
    soundUrls,
  };
  // The pet appears without waiting for its extra movements.
  void readActs(pack, manifest).then((acts) => {
    if (acts) skin.acts = acts;
  }, () => {});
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
  const bitmaps: ImageBitmap[] = [];
  const pack: PackReader = {
    json: async (rel) => {
      if (!files[rel]) return null;
      return JSON.parse(decoder.decode(files[rel]));
    },
    image: async (rel) => (files[rel] ? loadImageFromBytes(files[rel], guessMime(rel), objectUrls, bitmaps) : null),
  };
  const content = await readPack(pack, manifest);
  const acts = await readActs(pack, manifest);

  const makeObjectUrl = (rel: string | undefined): string | undefined => {
    if (!rel || !files[rel] || typeof Blob === "undefined" || typeof URL === "undefined") {
      return undefined;
    }
    const url = URL.createObjectURL(new Blob([new Uint8Array(files[rel])], { type: guessMime(rel) }));
    objectUrls.push(url);
    return url;
  };

  const soundUrls: Record<string, string> = {};
  const soundBuffers: Record<string, ArrayBuffer> = {};
  for (const [cue, rel] of Object.entries(manifest.sounds ?? {})) {
    if (rel && files[rel]) {
      soundBuffers[cue] = new Uint8Array(files[rel]).buffer;
      const url = makeObjectUrl(rel);
      if (url) soundUrls[cue] = url;
    }
  }

  return {
    ...content,
    acts,
    propIconUrl: makeObjectUrl(manifest.prop?.icon),
    avatarUrl: makeObjectUrl(manifest.avatar),
    soundUrls,
    soundBuffers,
    dispose: () => {
      for (const bmp of bitmaps) {
        try {
          bmp.close();
        } catch {
          // ignore
        }
      }
      bitmaps.length = 0;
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
