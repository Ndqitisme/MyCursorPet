/**
 * 1-Line IIFE Embed Entrypoint (`dist/mycursorpet.iife.js`)
 *
 * Usage:
 *   <script src="mycursorpet.iife.js"
 *           data-skin="snowball"
 *           data-skin-base="/skins"
 *           data-mode="companion"
 *           data-size="64"
 *           data-sound="true"
 *           data-lang="vi"></script>
 *
 * Attaches `window.MyCursorPet` and guards against double-loading via `window.__MYCURSORPET_LOADED__`.
 */

import * as SDK from "./index.js";
import type { CursorMode, CursorPetController, CursorPetOptions, LanguageCode } from "./types.js";

declare global {
  interface Window {
    __MYCURSORPET_LOADED__?: boolean;
    MyCursorPet?: typeof SDK & {
      instance: CursorPetController | null;
      init: (opts?: CursorPetOptions) => CursorPetController;
      destroy: () => void;
    };
  }
}

function parseScriptOptions(script: HTMLScriptElement | null): CursorPetOptions & { autoInit: boolean } {
  if (!script) return { autoInit: false };
  const ds = script.dataset;
  const skinUrl = ds.skinUrl;
  const skin = skinUrl || ds.skin || "snowball";
  const skinBaseUrl = ds.skinBase ?? "";
  const mode: CursorMode = ds.mode === "replace" ? "replace" : "companion";
  const sizeNum = ds.size ? Number(ds.size) : ds.scale ? Number(ds.scale) : 64;
  const volumeNum = ds.volume !== undefined ? Number(ds.volume) : 0.75;
  const muted =
    ds.muted !== undefined
      ? ds.muted !== "false" && ds.muted !== "0"
      : ds.sound !== undefined
        ? ds.sound === "false" || ds.sound === "0"
        : false;
  const language: LanguageCode = ds.lang === "en" || ds.language === "en" ? "en" : "vi";
  const showBones = ds.showBones === "true" || ds.showBones === "1";
  const autoInit = ds.auto !== "false" && ds.auto !== "0";

  return {
    skin,
    skinBaseUrl,
    mode,
    scale: Number.isFinite(sizeNum) ? sizeNum : 64,
    volume: Number.isFinite(volumeNum) ? volumeNum : 0.75,
    muted,
    language,
    showBones,
    autoInit,
  };
}

(function bootstrapMyCursorPet() {
  if (typeof window === "undefined") return;

  // Duplicate load guard
  if (window.__MYCURSORPET_LOADED__ && window.MyCursorPet) {
    return;
  }
  window.__MYCURSORPET_LOADED__ = true;

  let activeInstance: CursorPetController | null = null;

  const init = (opts: CursorPetOptions = {}): CursorPetController => {
    if (activeInstance) {
      activeInstance.destroy();
      activeInstance = null;
    }
    activeInstance = SDK.createCursorPet(opts);
    if (window.MyCursorPet) {
      window.MyCursorPet.instance = activeInstance;
    }
    return activeInstance;
  };

  const destroy = (): void => {
    if (activeInstance) {
      activeInstance.destroy();
      activeInstance = null;
    }
    if (window.MyCursorPet) {
      window.MyCursorPet.instance = null;
    }
  };

  window.MyCursorPet = {
    ...SDK,
    instance: null,
    init,
    destroy,
  };

  const currentScript =
    typeof document !== "undefined"
      ? (document.currentScript as HTMLScriptElement | null)
      : null;

  // Only auto-boot when loaded via a <script> tag with autoInit !== false
  if (currentScript) {
    const parsed = parseScriptOptions(currentScript);
    if (parsed.autoInit) {
      const mountNow = () => {
        if (!activeInstance) {
          init(parsed);
        }
      };
      if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", mountNow, { once: true });
      } else {
        mountNow();
      }
    }
  }
})();
