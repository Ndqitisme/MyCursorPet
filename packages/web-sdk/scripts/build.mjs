#!/usr/bin/env node
/**
 * Build script for @mycursorpet/web:
 * 1. Builds ESM bundles: dist/index.js, dist/react.js, dist/vue.js
 * 2. Builds minified 1-line IIFE bundle: dist/mycursorpet.iife.js
 * 3. Emits TypeScript .d.ts declarations via tsc
 * 4. Measures exact raw & gzipped byte size of dist/mycursorpet.iife.js (enforces < 30 KB gzipped)
 * 5. Syncs dist/mycursorpet.iife.js into apps/extension/vendor/mycursorpet.iife.js if extension dir exists
 */

import fs from "node:fs";
import path from "node:path";
import zlib from "node:zlib";
import { execFileSync } from "node:child_process";
import { fileURLToPath } from "node:url";
import * as esbuild from "esbuild";

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);
const pkgRoot = path.resolve(__dirname, "..");
const distDir = path.join(pkgRoot, "dist");
const repoRoot = path.resolve(pkgRoot, "..", "..");
const extDir = path.join(repoRoot, "apps", "extension");
const extVendorDir = path.join(extDir, "vendor");
const extSkinsDir = path.join(extDir, "skins");
const sourceSkinsDir = path.join(repoRoot, "skins");

const MAX_IIFE_GZIP_BYTES = 30 * 1024; // 30 KB hard budget

function copyFileIfExists(src, dst) {
  if (!fs.existsSync(src)) return false;
  fs.mkdirSync(path.dirname(dst), { recursive: true });
  fs.copyFileSync(src, dst);
  return true;
}

function copyDirFiles(srcDir, dstDir, filterFn = () => true) {
  if (!fs.existsSync(srcDir)) return 0;
  let count = 0;
  for (const entry of fs.readdirSync(srcDir, { withFileTypes: true })) {
    const src = path.join(srcDir, entry.name);
    const dst = path.join(dstDir, entry.name);
    if (entry.isDirectory()) {
      count += copyDirFiles(src, dst, filterFn);
    } else if (entry.isFile() && filterFn(entry.name, src)) {
      copyFileIfExists(src, dst);
      count++;
    }
  }
  return count;
}

function syncExtensionRuntimeSkins() {
  if (!fs.existsSync(extDir) || !fs.existsSync(sourceSkinsDir)) return [];
  fs.mkdirSync(extSkinsDir, { recursive: true });
  const synced = [];
  const index = [];
  for (const skinId of fs.readdirSync(sourceSkinsDir)) {
    const srcSkin = path.join(sourceSkinsDir, skinId);
    const manifestSrc = path.join(srcSkin, "manifest.json");
    if (!fs.existsSync(manifestSrc)) continue;

    const manifest = JSON.parse(fs.readFileSync(manifestSrc, "utf8"));
    const dstSkin = path.join(extSkinsDir, skinId);
    fs.rmSync(dstSkin, { recursive: true, force: true });
    fs.mkdirSync(dstSkin, { recursive: true });

    // Runtime-only web assets (WebP atlas, rig + parts, props, sounds, avatar — excludes heavy atlas.png, raw/, processed/, qc*, *.petpack)
    copyFileIfExists(manifestSrc, path.join(dstSkin, "manifest.json"));
    copyFileIfExists(path.join(srcSkin, "LICENSE.txt"), path.join(dstSkin, "LICENSE.txt"));
    for (const name of ["atlas.json", "atlas.webp", "acts.json", "acts.webp"]) {
      copyFileIfExists(path.join(srcSkin, "atlas", name), path.join(dstSkin, "atlas", name));
    }
    copyFileIfExists(path.join(srcSkin, "rig", "rig.json"), path.join(dstSkin, "rig", "rig.json"));
    copyDirFiles(path.join(srcSkin, "rig", "parts"), path.join(dstSkin, "rig", "parts"));
    copyDirFiles(path.join(srcSkin, "props"), path.join(dstSkin, "props"));
    copyDirFiles(path.join(srcSkin, "sounds"), path.join(dstSkin, "sounds"));
    const avatarRel = typeof manifest.avatar === "string" && !manifest.avatar.includes("..") ? manifest.avatar : null;
    if (avatarRel) {
      copyFileIfExists(path.join(srcSkin, avatarRel), path.join(dstSkin, avatarRel));
    }
    synced.push(skinId);
    index.push({
      id: skinId,
      name: manifest.name,
      tag: manifest.description,
      accent: manifest.accentColorHex,
      avatar: avatarRel ? `skins/${skinId}/${avatarRel}` : null,
    });
  }
  // Prune stale skin directories removed from skins/
  const activeSet = new Set(synced);
  for (const entry of fs.readdirSync(extSkinsDir, { withFileTypes: true })) {
    if (entry.isDirectory() && !activeSet.has(entry.name)) {
      fs.rmSync(path.join(extSkinsDir, entry.name), { recursive: true, force: true });
    }
  }
  fs.writeFileSync(path.join(extSkinsDir, "index.json"), JSON.stringify(index, null, 2) + "\n");
  return synced;
}

function measureFile(filePath) {
  const buf = fs.readFileSync(filePath);
  const gz = zlib.gzipSync(buf, { level: 9 });
  return { raw: buf.byteLength, gzip: gz.byteLength };
}

function formatKb(bytes) {
  return `${(bytes / 1024).toFixed(2)} KB (${bytes} B)`;
}

async function main() {
  const sizeOnly = process.argv.includes("--size-only");

  if (!sizeOnly) {
    fs.rmSync(distDir, { recursive: true, force: true });
    fs.mkdirSync(distDir, { recursive: true });

    // 1. Main ESM bundle
    await esbuild.build({
      entryPoints: [path.join(pkgRoot, "src", "index.ts")],
      outfile: path.join(distDir, "index.js"),
      bundle: true,
      format: "esm",
      platform: "browser",
      target: ["es2022"],
      sourcemap: false,
      minify: false,
    });

    // 2. React adapter ESM (react & main SDK external)
    await esbuild.build({
      entryPoints: [path.join(pkgRoot, "src", "adapters", "react.ts")],
      outfile: path.join(distDir, "adapters", "react.js"),
      bundle: true,
      format: "esm",
      platform: "browser",
      target: ["es2022"],
      external: ["react", "../index.js"],
    });

    // 3. Vue adapter ESM (vue & main SDK external)
    await esbuild.build({
      entryPoints: [path.join(pkgRoot, "src", "adapters", "vue.ts")],
      outfile: path.join(distDir, "adapters", "vue.js"),
      bundle: true,
      format: "esm",
      platform: "browser",
      target: ["es2022"],
      external: ["vue", "../index.js"],
    });

    // 4. Minified 1-line IIFE bundle
    await esbuild.build({
      entryPoints: [path.join(pkgRoot, "src", "embed.ts")],
      outfile: path.join(distDir, "mycursorpet.iife.js"),
      bundle: true,
      format: "iife",
      platform: "browser",
      target: ["es2022"],
      minify: true,
      legalComments: "none",
      treeShaking: true,
    });

    // 5. TypeScript declarations (skip optional peer deps react/vue by creating tiny ambient shims? No: emit from tsc with skipLibCheck!)
    // Emit .d.ts using local tsc binary
    const tscJs = path.join(pkgRoot, "node_modules", "typescript", "bin", "tsc");
    if (fs.existsSync(tscJs)) {
      execFileSync(process.execPath, [tscJs, "-p", path.join(pkgRoot, "tsconfig.json")], {
        cwd: pkgRoot,
        stdio: "inherit",
      });
    } else {
      throw new Error(`TypeScript compiler not found at ${tscJs}`);
    }

    // 6. Sync IIFE bundle + lightweight WebP runtime skins into Chrome/Edge Extension when present
    if (fs.existsSync(extDir)) {
      fs.mkdirSync(extVendorDir, { recursive: true });
      fs.copyFileSync(
        path.join(distDir, "mycursorpet.iife.js"),
        path.join(extVendorDir, "mycursorpet.iife.js")
      );
      const syncedSkins = syncExtensionRuntimeSkins();
      if (syncedSkins.length > 0) {
        console.log(`[@mycursorpet/web] Synced runtime WebP skins to apps/extension/skins/: ${syncedSkins.join(", ")}`);
      }
    }
  }

  const iifePath = path.join(distDir, "mycursorpet.iife.js");
  const esmPath = path.join(distDir, "index.js");

  const iifeSize = measureFile(iifePath);
  const esmSize = measureFile(esmPath);

  console.log("[@mycursorpet/web] Build artifacts & real sizes:");
  console.log(`  • dist/index.js:           raw ${formatKb(esmSize.raw)} | gzip ${formatKb(esmSize.gzip)}`);
  console.log(`  • dist/mycursorpet.iife.js: raw ${formatKb(iifeSize.raw)} | gzip ${formatKb(iifeSize.gzip)}`);
  console.log(`  • IIFE gzip budget:        ${iifeSize.gzip < MAX_IIFE_GZIP_BYTES ? "PASS" : "FAIL"} (< ${formatKb(MAX_IIFE_GZIP_BYTES)})`);

  if (iifeSize.gzip >= MAX_IIFE_GZIP_BYTES) {
    console.error(`ERROR: IIFE gzip size (${iifeSize.gzip} B) exceeds 30 KB limit (${MAX_IIFE_GZIP_BYTES} B)!`);
    process.exit(1);
  }
}

main().catch((err) => {
  console.error(err);
  process.exit(1);
});
