import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { defineConfig, type Plugin } from 'vite';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(__dirname, '../..');
const skinsRoot = path.resolve(repoRoot, 'skins');
const webSdkDist = path.resolve(repoRoot, 'packages/web-sdk/dist');

const MIME_TYPES: Record<string, string> = {
  '.json': 'application/json; charset=utf-8',
  '.png': 'image/png',
  '.webp': 'image/webp',
  '.jpg': 'image/jpeg',
  '.jpeg': 'image/jpeg',
  '.svg': 'image/svg+xml',
  '.wav': 'audio/wav',
  '.ogg': 'audio/ogg',
  '.mp3': 'audio/mpeg',
  '.m4a': 'audio/mp4',
  '.js': 'application/javascript; charset=utf-8',
  '.txt': 'text/plain; charset=utf-8',
  '.petpack': 'application/zip',
  '.zip': 'application/zip',
};

function copyDirFiltered(srcDir: string, destDir: string, skipPrefix?: string): void {
  if (!fs.existsSync(srcDir)) return;
  fs.mkdirSync(destDir, { recursive: true });
  for (const entry of fs.readdirSync(srcDir, { withFileTypes: true })) {
    if (entry.name.startsWith('.') || entry.name === '__pycache__') continue;
    if (skipPrefix && entry.name.startsWith(skipPrefix)) continue;
    const srcPath = path.join(srcDir, entry.name);
    const destPath = path.join(destDir, entry.name);
    if (entry.isDirectory()) {
      copyDirFiltered(srcPath, destPath, skipPrefix);
    } else if (entry.isFile()) {
      fs.copyFileSync(srcPath, destPath);
    }
  }
}

/**
 * Copy ONLY runtime skin assets into dist/skins/<id>/:
 * manifest.json, atlas/ (excluding phase0_*), rig/, props/, sounds/, and preview/avatar.png.
 * Excludes raw/, processed/, *.petpack archives, and QC proof sheets (R5).
 */
function copyRuntimeSkinsClean(srcSkinsRoot: string, destSkinsRoot: string): void {
  if (!fs.existsSync(srcSkinsRoot)) return;
  fs.rmSync(destSkinsRoot, { recursive: true, force: true });
  fs.mkdirSync(destSkinsRoot, { recursive: true });

  for (const skinEntry of fs.readdirSync(srcSkinsRoot, { withFileTypes: true })) {
    if (!skinEntry.isDirectory() || skinEntry.name.startsWith('.')) continue;
    const skinSrc = path.join(srcSkinsRoot, skinEntry.name);
    const skinDest = path.join(destSkinsRoot, skinEntry.name);
    const manifestSrc = path.join(skinSrc, 'manifest.json');
    if (!fs.existsSync(manifestSrc)) continue;

    fs.mkdirSync(skinDest, { recursive: true });
    fs.copyFileSync(manifestSrc, path.join(skinDest, 'manifest.json'));

    const licenseSrc = path.join(skinSrc, 'LICENSE.txt');
    if (fs.existsSync(licenseSrc)) {
      fs.copyFileSync(licenseSrc, path.join(skinDest, 'LICENSE.txt'));
    }

    copyDirFiltered(path.join(skinSrc, 'atlas'), path.join(skinDest, 'atlas'), 'phase0_');
    copyDirFiltered(path.join(skinSrc, 'rig'), path.join(skinDest, 'rig'));
    copyDirFiltered(path.join(skinSrc, 'props'), path.join(skinDest, 'props'));
    copyDirFiltered(path.join(skinSrc, 'sounds'), path.join(skinDest, 'sounds'));

    const avatarSrc = path.join(skinSrc, 'preview', 'avatar.png');
    if (fs.existsSync(avatarSrc)) {
      const previewDest = path.join(skinDest, 'preview');
      fs.mkdirSync(previewDest, { recursive: true });
      fs.copyFileSync(avatarSrc, path.join(previewDest, 'avatar.png'));
    }
  }
}

function serveAndBundleSkinsPlugin(): Plugin {
  return {
    name: 'mycursorpet-skins-bridge',
    configureServer(server) {
      server.middlewares.use((req, res, next) => {
        const rawUrl = req.url?.split('?')[0] ?? '';
        let rootDir: string | null = null;
        let relPath = '';

        if (rawUrl.startsWith('/skins/')) {
          rootDir = skinsRoot;
          relPath = decodeURIComponent(rawUrl.slice('/skins/'.length));
        } else if (rawUrl.startsWith('/sdk/')) {
          rootDir = webSdkDist;
          relPath = decodeURIComponent(rawUrl.slice('/sdk/'.length));
        } else {
          return next();
        }

        // Prevent path traversal
        const resolved = path.resolve(rootDir, relPath);
        if (!resolved.startsWith(rootDir + path.sep) && resolved !== rootDir) {
          res.statusCode = 403;
          res.end('Forbidden');
          return;
        }

        if (fs.existsSync(resolved) && fs.statSync(resolved).isFile()) {
          const ext = path.extname(resolved).toLowerCase();
          res.setHeader('Content-Type', MIME_TYPES[ext] ?? 'application/octet-stream');
          res.setHeader('Cache-Control', 'no-cache');
          fs.createReadStream(resolved).pipe(res);
          return;
        }

        // Directory index JSON helper for /skins/index.json
        if (rawUrl === '/skins/index.json') {
          const ids = fs.existsSync(skinsRoot)
            ? fs
                .readdirSync(skinsRoot, { withFileTypes: true })
                .filter((d) => d.isDirectory() && !d.name.startsWith('.'))
                .map((d) => d.name)
            : [];
          res.setHeader('Content-Type', 'application/json; charset=utf-8');
          res.end(JSON.stringify({ skins: ids }));
          return;
        }

        res.statusCode = 404;
        res.end('Not found');
      });
    },
    configurePreviewServer(server) {
      server.middlewares.use((req, res, next) => {
        const rawUrl = req.url?.split('?')[0] ?? '';
        if (rawUrl === '/skins/index.json') {
          const distSkins = path.resolve(__dirname, 'dist/skins');
          const ids = fs.existsSync(distSkins)
            ? fs
                .readdirSync(distSkins, { withFileTypes: true })
                .filter((d) => d.isDirectory() && !d.name.startsWith('.'))
                .map((d) => d.name)
            : [];
          res.setHeader('Content-Type', 'application/json; charset=utf-8');
          res.end(JSON.stringify({ skins: ids }));
          return;
        }
        next();
      });
    },
    closeBundle() {
      const distDir = path.resolve(__dirname, 'dist');
      const distSkinsDir = path.join(distDir, 'skins');
      copyRuntimeSkinsClean(skinsRoot, distSkinsDir);

      // Emit skins/index.json in dist for static hosting discovery
      if (fs.existsSync(distSkinsDir)) {
        const ids = fs
          .readdirSync(distSkinsDir, { withFileTypes: true })
          .filter((d) => d.isDirectory() && !d.name.startsWith('.'))
          .map((d) => d.name);
        fs.writeFileSync(
          path.join(distSkinsDir, 'index.json'),
          JSON.stringify({ skins: ids }, null, 2),
          'utf-8'
        );
      }

      // Copy standalone IIFE bundle into dist/sdk/ if already built
      const iifeSrc = path.join(webSdkDist, 'mycursorpet.iife.js');
      if (fs.existsSync(iifeSrc)) {
        const distSdkDir = path.join(distDir, 'sdk');
        fs.mkdirSync(distSdkDir, { recursive: true });
        fs.copyFileSync(iifeSrc, path.join(distSdkDir, 'mycursorpet.iife.js'));
      }
    },
  };
}

export default defineConfig({
  plugins: [serveAndBundleSkinsPlugin()],
  resolve: {
    preserveSymlinks: false,
  },
  server: {
    fs: {
      allow: [repoRoot],
    },
  },
  build: {
    target: 'es2022',
    sourcemap: false,
  },
});
