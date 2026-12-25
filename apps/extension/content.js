/**
 * MyCursorPet Browser Extension (MV3) — Content Script
 * - Loads bundled real 2.5D WebP skins from chrome.runtime.getURL("skins/") (U6).
 * - Prevents duplicate pet overlay if host page already embedded @mycursorpet/web (B15).
 * - Fetches full-size imported .petpack archives from extension IndexedDB via background worker (R6).
 */

(function initMyCursorPetExtension() {
  if (typeof window === "undefined" || !window.MyCursorPet) return;
  if (window.__MYCURSORPET_EXT_BOUND__) return;
  window.__MYCURSORPET_EXT_BOUND__ = true;

  const STORAGE_KEY = "mycursorpet_settings_v1";
  const CUSTOM_SKINS_KEY = "mycursorpet_custom_skins_v1";

  const DEFAULT_SETTINGS = {
    enabled: true,
    disabledHosts: [],
    skin: "snowball",
    mode: "companion",
    scale: 64,
    volume: 0.7,
    muted: false,
    language: "vi",
    showBones: false,
  };

  let currentSettings = { ...DEFAULT_SETTINGS };
  let customSkins = {};
  let appliedSkinKey = "";
  let pet = null;
  let ownHostNode = null;

  function currentHost() {
    try {
      return window.location.hostname || "";
    } catch {
      return "";
    }
  }

  function getBundledSkinBaseUrl() {
    try {
      if (typeof chrome !== "undefined" && chrome.runtime && typeof chrome.runtime.getURL === "function") {
        return chrome.runtime.getURL("skins/");
      }
    } catch {
      // ignore
    }
    return "";
  }

  /**
   * B15 Guard: Detect if the host page (e.g., MyCursorPet Studio or a site using the 1-line
   * <script> embed / <cursor-pet>) has ALREADY mounted a pet overlay in the shared DOM.
   */
  function hasForeignHostPet() {
    if (typeof document === "undefined") return false;
    const hosts = document.querySelectorAll('[data-mycursorpet-host="true"], cursor-pet');
    for (let i = 0; i < hosts.length; i++) {
      if (hosts[i] !== ownHostNode) return true;
    }
    return false;
  }

  function isSiteAllowed(settings) {
    if (!settings.enabled) return false;
    const host = currentHost();
    if (!host) return true;
    const list = Array.isArray(settings.disabledHosts) ? settings.disabledHosts : [];
    return !list.includes(host);
  }

  function base64ToArrayBuffer(b64) {
    const bin = atob(b64);
    const bytes = new Uint8Array(bin.length);
    for (let i = 0; i < bin.length; i++) {
      bytes[i] = bin.charCodeAt(i);
    }
    return bytes.buffer;
  }

  function fetchCustomSkinBase64FromWorker(skinId) {
    return new Promise((resolve) => {
      if (typeof chrome === "undefined" || !chrome.runtime || typeof chrome.runtime.sendMessage !== "function") {
        resolve(null);
        return;
      }
      try {
        chrome.runtime.sendMessage({ type: "MCP_GET_CUSTOM_SKIN", id: skinId }, (resp) => {
          if (chrome.runtime.lastError || !resp || !resp.ok || typeof resp.base64 !== "string") {
            resolve(null);
            return;
          }
          resolve(resp.base64);
        });
      } catch {
        resolve(null);
      }
    });
  }

  async function applySkinToController(ctrl, skinId) {
    const custom = customSkins[skinId];
    const cacheTag = custom ? `${skinId}:${custom.updatedAt || 0}` : `builtin:${skinId}`;
    if (appliedSkinKey === cacheTag) return;
    appliedSkinKey = cacheTag;

    if (custom) {
      try {
        const b64 =
          typeof custom.base64 === "string"
            ? custom.base64
            : await fetchCustomSkinBase64FromWorker(skinId);
        if (appliedSkinKey !== cacheTag) return; // another skin was chosen while this one loaded
        if (b64) {
          const buf = base64ToArrayBuffer(b64);
          await ctrl.setSkin(buf);
          return;
        }
      } catch {
        // Fallback cleanly to bundled Snowball if stored custom pack is unavailable
      }
    }
    await ctrl.setSkin(skinId || "snowball");
  }

  async function reconcile() {
    const shouldRun = isSiteAllowed(currentSettings) && !hasForeignHostPet();
    if (!shouldRun) {
      if (pet) {
        pet.destroy();
        pet = null;
        ownHostNode = null;
        appliedSkinKey = "";
      }
      return;
    }

    if (!pet) {
      const beforeHosts = new Set(
        Array.from(document.querySelectorAll('[data-mycursorpet-host="true"]'))
      );
      pet = window.MyCursorPet.init({
        skin: customSkins[currentSettings.skin] ? "snowball" : currentSettings.skin,
        skinBaseUrl: getBundledSkinBaseUrl(),
        mode: currentSettings.mode,
        scale: currentSettings.scale,
        volume: currentSettings.volume,
        muted: currentSettings.muted,
        language: currentSettings.language,
        showBones: currentSettings.showBones,
        hotkey: true,
      });
      const afterHosts = document.querySelectorAll('[data-mycursorpet-host="true"]');
      for (let i = 0; i < afterHosts.length; i++) {
        if (!beforeHosts.has(afterHosts[i])) {
          ownHostNode = afterHosts[i];
          break;
        }
      }
      appliedSkinKey = "";
    } else {
      pet.setMode(currentSettings.mode);
      pet.setScale(currentSettings.scale);
      pet.setVolume(currentSettings.volume);
      pet.setMuted(currentSettings.muted);
      pet.setLanguage(currentSettings.language);
      pet.setShowBones(currentSettings.showBones);
      pet.setEnabled(true);
    }

    await applySkinToController(pet, currentSettings.skin);
  }

  function loadAndApply() {
    if (typeof chrome === "undefined" || !chrome.storage || !chrome.storage.local) return;
    chrome.storage.local.get([STORAGE_KEY, CUSTOM_SKINS_KEY], (res) => {
      if ((chrome.runtime && chrome.runtime.lastError) || !res || typeof res !== "object") return;
      currentSettings = { ...DEFAULT_SETTINGS, ...(res[STORAGE_KEY] || {}) };
      customSkins =
        res[CUSTOM_SKINS_KEY] && typeof res[CUSTOM_SKINS_KEY] === "object"
          ? res[CUSTOM_SKINS_KEY]
          : {};
      void reconcile();
    });
  }

  if (typeof chrome !== "undefined" && chrome.storage && chrome.storage.onChanged) {
    chrome.storage.onChanged.addListener((changes, area) => {
      if (area !== "local") return;
      let dirty = false;
      if (changes[STORAGE_KEY]) {
        currentSettings = { ...DEFAULT_SETTINGS, ...(changes[STORAGE_KEY].newValue || {}) };
        dirty = true;
      }
      if (changes[CUSTOM_SKINS_KEY]) {
        customSkins = changes[CUSTOM_SKINS_KEY].newValue || {};
        appliedSkinKey = "";
        dirty = true;
      }
      if (dirty) void reconcile();
    });
  }

  if (typeof chrome !== "undefined" && chrome.runtime && chrome.runtime.onMessage) {
    chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
      if (!msg || typeof msg !== "object") return;
      if (msg.type === "MCP_PING") {
        sendResponse({
          ok: true,
          host: currentHost(),
          active: Boolean(pet && pet.getSnapshot().enabled),
          skippedForeignHost: hasForeignHostPet(),
        });
      } else if (msg.type === "MCP_TRIGGER" && pet && typeof msg.state === "string") {
        pet.triggerState(msg.state);
        sendResponse({ ok: true });
      }
    });
  }

  loadAndApply();
})();
