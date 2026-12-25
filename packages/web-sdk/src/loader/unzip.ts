/**
 * Minimal zero-dependency ZIP (.petpack) reader with strict Zip-Slip & ZIP-bomb protection.
 * Uses native DecompressionStream("deflate-raw") (Chrome/Edge/Firefox/Safari/Node 20+)
 * for DEFLATE (method 8) and direct slicing for STORE (method 0).
 *
 * Hard security caps (V2B2 — counts ACTUAL extracted bytes, never trusts ZIP header sizes):
 * - Max entries: 512
 * - Max manifest.json size: 2 MB
 * - Max single file size: 32 MB
 * - Max total extracted archive size: 128 MB
 * - Rejects encrypted entries & Zip-Slip paths (.., leading /, \, drive letters, control chars).
 */

const SIG_EOCD = 0x06054b50;
const SIG_CD = 0x02014b50;
const SIG_LFH = 0x04034b50;

export const MAX_ZIP_ENTRIES = 512;
export const MAX_MANIFEST_BYTES = 2 * 1024 * 1024; // 2 MB
export const MAX_ENTRY_BYTES = 32 * 1024 * 1024; // 32 MB
export const MAX_TOTAL_BYTES = 128 * 1024 * 1024; // 128 MB

const SAFE_PATH_RE = /^(?!\/|[A-Za-z]:)(?!.*(?:^|\/)\.\.(?:\/|$))[A-Za-z0-9._/-]+$/;

export function sanitizeRelativePath(raw: string): string {
  const trimmed = raw.trim().replace(/^\.\//, "");
  if (!trimmed || trimmed.includes("\\") || trimmed.includes("\0") || !SAFE_PATH_RE.test(trimmed)) {
    throw new Error(`Unsafe relative path rejected: "${raw}"`);
  }
  return trimmed;
}

export function isSafeRelativePath(raw: string): boolean {
  try {
    sanitizeRelativePath(raw);
    return true;
  } catch {
    return false;
  }
}

const INFLATE_CHUNK_BYTES = 2048; // 2 KB compressed pull slices prevent Blink DecompressionStream heap spikes (V3B1)

async function inflateRawBounded(
  data: Uint8Array,
  maxBytes: number,
  entryName: string
): Promise<Uint8Array> {
  if (typeof DecompressionStream === "undefined" || typeof ReadableStream === "undefined") {
    throw new Error("DecompressionStream('deflate-raw') is unavailable in this environment");
  }

  let offset = 0;
  const source = new ReadableStream<Uint8Array>(
    {
      pull(controller) {
        if (offset >= data.byteLength) {
          controller.close();
          return;
        }
        const end = Math.min(data.byteLength, offset + INFLATE_CHUNK_BYTES);
        controller.enqueue(data.subarray(offset, end));
        offset = end;
      },
    },
    { highWaterMark: 1 }
  );

  const decompressed = source.pipeThrough(
    new DecompressionStream("deflate-raw") as unknown as ReadableWritablePair<
      Uint8Array,
      Uint8Array
    >
  );
  const reader = decompressed.getReader();
  const chunks: Uint8Array[] = [];
  let total = 0;

  try {
    while (true) {
      const { value, done } = await reader.read();
      if (done) break;
      if (value && value.byteLength > 0) {
        total += value.byteLength;
        if (total > maxBytes) {
          await reader.cancel().catch(() => {});
          throw new Error(
            `ZIP-bomb / size limit exceeded for "${entryName}" (> ${maxBytes} bytes extracted)`
          );
        }
        chunks.push(value);
      }
    }
  } catch (err) {
    await reader.cancel().catch(() => {});
    throw err;
  } finally {
    reader.releaseLock();
  }

  const out = new Uint8Array(total);
  let pos = 0;
  for (const c of chunks) {
    out.set(c, pos);
    pos += c.byteLength;
  }
  return out;
}

export async function unzipBuffer(
  input: Blob | ArrayBuffer | Uint8Array
): Promise<Record<string, Uint8Array>> {
  let bytes: Uint8Array;
  if (input instanceof Uint8Array) {
    bytes = input;
  } else if (input instanceof ArrayBuffer) {
    bytes = new Uint8Array(input);
  } else if (typeof Blob !== "undefined" && input instanceof Blob) {
    bytes = new Uint8Array(await input.arrayBuffer());
  } else {
    throw new Error("Unsupported ZIP input type");
  }

  if (bytes.byteLength < 22) {
    throw new Error("Invalid .petpack archive: file too small");
  }

  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);

  // Locate End of Central Directory (EOCD) scanning backwards up to 65KB comment limit
  let eocdOffset = -1;
  const minOffset = Math.max(0, bytes.byteLength - 65557);
  for (let i = bytes.byteLength - 22; i >= minOffset; i--) {
    if (view.getUint32(i, true) === SIG_EOCD) {
      eocdOffset = i;
      break;
    }
  }
  if (eocdOffset < 0) {
    throw new Error("Invalid .petpack archive: End of Central Directory not found");
  }

  const entryCount = view.getUint16(eocdOffset + 10, true);
  const cdSize = view.getUint32(eocdOffset + 12, true);
  const cdOffset = view.getUint32(eocdOffset + 16, true);

  if (entryCount > MAX_ZIP_ENTRIES) {
    throw new Error(
      `Invalid .petpack archive: too many entries (${entryCount} > ${MAX_ZIP_ENTRIES})`
    );
  }
  if (cdOffset + cdSize > bytes.byteLength) {
    throw new Error("Invalid .petpack archive: Central Directory out of bounds");
  }

  const decoder = new TextDecoder("utf-8");
  const files: Record<string, Uint8Array> = {};
  let ptr = cdOffset;
  let fileCount = 0;
  let totalExtractedBytes = 0;

  for (let i = 0; i < entryCount; i++) {
    if (ptr + 46 > bytes.byteLength || view.getUint32(ptr, true) !== SIG_CD) {
      throw new Error(`Invalid .petpack archive: corrupt Central Directory entry #${i}`);
    }

    const gpFlags = view.getUint16(ptr + 8, true);
    const method = view.getUint16(ptr + 10, true);
    const compressedSize = view.getUint32(ptr + 20, true);
    const declaredUncompressedSize = view.getUint32(ptr + 24, true);
    const nameLen = view.getUint16(ptr + 28, true);
    const extraLen = view.getUint16(ptr + 30, true);
    const commentLen = view.getUint16(ptr + 32, true);
    const lfhOffset = view.getUint32(ptr + 42, true);

    const rawName = decoder.decode(bytes.subarray(ptr + 46, ptr + 46 + nameLen));
    ptr += 46 + nameLen + extraLen + commentLen;

    // Skip directories & macOS metadata forks
    if (rawName.endsWith("/") || rawName.startsWith("__MACOSX/")) {
      continue;
    }

    if ((gpFlags & 0x0001) !== 0) {
      throw new Error(`Invalid .petpack archive: encrypted entry "${rawName}" is not supported`);
    }

    fileCount++;
    if (fileCount > MAX_ZIP_ENTRIES) {
      throw new Error(`Invalid .petpack archive: exceeds maximum ${MAX_ZIP_ENTRIES} files`);
    }

    const cleanName = sanitizeRelativePath(rawName);

    if (lfhOffset + 30 > bytes.byteLength || view.getUint32(lfhOffset, true) !== SIG_LFH) {
      throw new Error(`Invalid .petpack archive: bad Local File Header for "${cleanName}"`);
    }

    const lfhNameLen = view.getUint16(lfhOffset + 26, true);
    const lfhExtraLen = view.getUint16(lfhOffset + 28, true);
    const dataStart = lfhOffset + 30 + lfhNameLen + lfhExtraLen;
    const dataEnd = dataStart + compressedSize;

    if (dataEnd > bytes.byteLength) {
      throw new Error(`Invalid .petpack archive: entry "${cleanName}" truncated`);
    }

    const isManifest = cleanName === "manifest.json" || cleanName.endsWith("/manifest.json");
    const entryCap = isManifest ? MAX_MANIFEST_BYTES : MAX_ENTRY_BYTES;
    const remainingTotal = MAX_TOTAL_BYTES - totalExtractedBytes;
    const allowedBytes = Math.min(entryCap, remainingTotal);

    // Fast pre-check on Central Directory declared size (non-spoofed bombs reject in 0 ms / 0 B);
    // streaming inflateRawBounded below still enforces actual extracted bytes against spoofed headers.
    if (declaredUncompressedSize !== 0xffffffff && declaredUncompressedSize > allowedBytes) {
      throw new Error(
        `ZIP-bomb / size limit exceeded for "${cleanName}" (declared ${declaredUncompressedSize} > ${allowedBytes} bytes)`
      );
    }

    const payload = bytes.subarray(dataStart, dataEnd);
    let extracted: Uint8Array;
    if (method === 0) {
      if (payload.byteLength > allowedBytes) {
        throw new Error(
          `ZIP-bomb / size limit exceeded for "${cleanName}" (> ${allowedBytes} bytes)`
        );
      }
      extracted = payload.slice();
    } else if (method === 8) {
      extracted = await inflateRawBounded(payload, allowedBytes, cleanName);
    } else {
      throw new Error(`Unsupported ZIP compression method ${method} for "${cleanName}"`);
    }

    totalExtractedBytes += extracted.byteLength;
    if (totalExtractedBytes > MAX_TOTAL_BYTES) {
      throw new Error(
        `Invalid .petpack archive: total extracted size exceeds ${MAX_TOTAL_BYTES} bytes`
      );
    }
    files[cleanName] = extracted;
  }

  return files;
}
