import {
  loadSkinFromUrl,
  loadSkinFromZip,
  type LoadedSkin,
  type SkinManifest,
} from '@mycursorpet/web';
import { buildEnrichedFallbackSkin, makeProceduralPropCanvas } from './fallbackSkins';

export interface RegisteredSkinEntry {
  id: string;
  source: 'builtin' | 'imported';
  url?: string;
  manifest: SkinManifest;
  avatarUrl?: string;
  /** Pictures are loaded the first time the skin is chosen. */
  skin: LoadedSkin | null;
}

const DEFAULT_SKIN_IDS = ['snowball', 'mochi-cat', 'muc'];

export class SkinRegistry {
  private entries: RegisteredSkinEntry[] = [];
  private activeId = 'snowball';
  /** Monotonic request sequence guard (GD5) */
  private loadSeq = 0;

  async initialize(): Promise<LoadedSkin> {
    // Discover skin directories from /skins/index.json if served
    let discoveredIds = [...DEFAULT_SKIN_IDS];
    try {
      const res = await fetch('/skins/index.json', { cache: 'no-cache' });
      if (res.ok) {
        const data = (await res.json()) as { skins?: string[] };
        if (Array.isArray(data.skins)) {
          const merged = new Set<string>([...DEFAULT_SKIN_IDS, ...data.skins]);
          discoveredIds = Array.from(merged);
        }
      }
    } catch {
      // Static fallback list
    }

    const loaded = await Promise.all(
      discoveredIds.map(async (id): Promise<RegisteredSkinEntry> => {
        const url = `/skins/${id}`;
        try {
          const res = await fetch(`${url}/manifest.json`);
          if (!res.ok) throw new Error(`HTTP ${res.status}`);
          const manifest = (await res.json()) as SkinManifest;
          if (!manifest.id || !manifest.name) throw new Error('invalid manifest');
          return { id: manifest.id, source: 'builtin', url, manifest, avatarUrl: manifest.avatar && `${url}/${manifest.avatar}`, skin: null };
        } catch {
          const skin = await buildEnrichedFallbackSkin(id);
          return { id: skin.id, source: 'builtin', url, manifest: skin.manifest, skin };
        }
      })
    );

    // Deduplicate by skin.id while keeping snowball first
    const byId = new Map<string, RegisteredSkinEntry>();
    for (const item of loaded) {
      byId.set(item.id, item);
    }
    this.entries = Array.from(byId.values()).sort((a, b) => {
      if (a.id === 'snowball') return -1;
      if (b.id === 'snowball') return 1;
      if (a.id === 'mochi-cat') return -1;
      if (b.id === 'mochi-cat') return 1;
      return a.id.localeCompare(b.id);
    });

    this.activeId = this.entries[0]?.id ?? 'snowball';
    return (await this.selectSkin(this.activeId)) ?? this.getActiveSkin();
  }

  private async loadWithFallback(id: string, url: string): Promise<LoadedSkin> {
    try {
      const realSkin = await loadSkinFromUrl(url);
      // Ensure draggable prop always has a visual fallback if sprite file is missing
      if (!realSkin.propImage) {
        const propId = realSkin.manifest.prop?.id ?? 'carrot';
        const propKind = propId.includes('yarn') ? 'yarn' : 'carrot';
        realSkin.propImage = makeProceduralPropCanvas(propKind);
      }
      return realSkin;
    } catch {
      return buildEnrichedFallbackSkin(id);
    }
  }

  getAll(): readonly RegisteredSkinEntry[] {
    return this.entries;
  }

  getActiveId(): string {
    return this.activeId;
  }

  getActiveSkin(): LoadedSkin {
    const skin = this.entries.find((e) => e.id === this.activeId)?.skin;
    if (!skin) throw new Error(`Skin "${this.activeId}" is not loaded.`);
    return skin;
  }

  getNextSkinEntry(): RegisteredSkinEntry {
    if (this.entries.length <= 1) return this.entries[0]!;
    const idx = this.entries.findIndex((e) => e.id === this.activeId);
    return this.entries[(idx + 1) % this.entries.length]!;
  }

  async selectSkin(id: string): Promise<LoadedSkin | null> {
    const seq = ++this.loadSeq;
    const entry = this.entries.find((e) => e.id === id);
    if (!entry) return null;

    // First use, or a skin that only had its stand-in: fetch the real one
    if (!entry.skin || (entry.source === 'builtin' && entry.skin.isFallback)) {
      const fresh = await this.loadWithFallback(entry.id, entry.url!);
      entry.skin = fresh;
      if (seq !== this.loadSeq) return null; // Stale request ignored (GD5)
    }

    this.activeId = entry.id;
    return entry.skin;
  }

  async importPetpackFile(file: File): Promise<LoadedSkin> {
    const seq = ++this.loadSeq;
    const skin = await loadSkinFromZip(file);
    if (!skin?.manifest || !skin.manifest.prop || !skin.manifest.outlineTheme || !skin.manifest.hotspotAnchor) {
      skin?.dispose?.();
      throw new Error('manifest.json thiếu trường bắt buộc (prop / outlineTheme / hotspotAnchor).');
    }
    if (!skin.propImage) {
      const propId = skin.manifest.prop?.id ?? 'carrot';
      const propKind = propId.includes('yarn') ? 'yarn' : 'carrot';
      skin.propImage = makeProceduralPropCanvas(propKind);
    }

    const entry: RegisteredSkinEntry = { id: skin.id, source: 'imported', manifest: skin.manifest, avatarUrl: skin.avatarUrl, skin };
    // Replace existing imported skin with same ID (releasing old Object URLs cleanly)
    const existingIdx = this.entries.findIndex((e) => e.id === skin.id);
    if (existingIdx >= 0) {
      this.entries[existingIdx]!.skin?.dispose?.();
      this.entries[existingIdx] = entry;
    } else {
      this.entries.push(entry);
    }

    if (seq === this.loadSeq) {
      this.activeId = skin.id;
    }
    return skin;
  }

  dispose(): void {
    for (const e of this.entries) {
      e.skin?.dispose?.();
    }
  }
}
