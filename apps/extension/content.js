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
  let reconcileToken = 0;
  let foreignCheckTimer = null;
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

  function skinCacheTag(skinId) {
    const custom = customSkins[skinId];
    return custom ? `${skinId}:${custom.updatedAt || 0}` : `builtin:${skinId}`;
  }

  async function resolveSkinSource(skinId) {
    const custom = customSkins[skinId];
    if (custom) {
      try {
        const b64 =
          typeof custom.base64 === "string"
            ? custom.base64
            : await fetchCustomSkinBase64FromWorker(skinId);
        if (b64) return base64ToArrayBuffer(b64);
      } catch {
        // Fallback cleanly to bundled Snowball if stored custom pack is unavailable
      }
      return "snowball";
    }
    return skinId || "snowball";
  }

  async function applySkinToController(ctrl, skinId) {
    const cacheTag = skinCacheTag(skinId);
    if (appliedSkinKey === cacheTag) return;
    appliedSkinKey = cacheTag;

    const source = await resolveSkinSource(skinId);
    if (appliedSkinKey !== cacheTag || pet !== ctrl) return;
    await ctrl.setSkin(source);
  }

  async function reconcile() {
    const token = ++reconcileToken;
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
      // Resolve custom .petpack BEFORE init() so Snowball never fetches or flashes,
      // and stamp appliedSkinKey immediately to avoid a duplicate setSkin() call.
      const skinId = currentSettings.skin;
      const cacheTag = skinCacheTag(skinId);
      const initialSkin = await resolveSkinSource(skinId);
      if (token !== reconcileToken || pet || !isSiteAllowed(currentSettings) || hasForeignHostPet()) {
        return;
      }

      const beforeHosts = new Set(
        Array.from(document.querySelectorAll('[data-mycursorpet-host="true"]'))
      );
      pet = window.MyCursorPet.init({
        skin: initialSkin,
        skinBaseUrl: getBundledSkinBaseUrl(),
        mode: currentSettings.mode,
        scale: currentSettings.scale,
        volume: currentSettings.volume,
        muted: currentSettings.muted,
        language: currentSettings.language,
        showBones: currentSettings.showBones,
        // Handled below so Ctrl+Alt+Shift+P persists to chrome.storage.local & can re-enable after destroy()
        hotkey: false,
      });
      const afterHosts = document.querySelectorAll('[data-mycursorpet-host="true"]');
      for (let i = 0; i < afterHosts.length; i++) {
        if (!beforeHosts.has(afterHosts[i])) {
          ownHostNode = afterHosts[i];
          break;
        }
      }
      appliedSkinKey = cacheTag;
      return;
    }

    pet.setMode(currentSettings.mode);
    pet.setScale(currentSettings.scale);
    pet.setVolume(currentSettings.volume);
    pet.setMuted(currentSettings.muted);
    pet.setLanguage(currentSettings.language);
    pet.setShowBones(currentSettings.showBones);
    pet.setEnabled(true);

    await applySkinToController(pet, currentSettings.skin);
  }

  function persistEnabledState(nextEnabled) {
    currentSettings = { ...currentSettings, enabled: Boolean(nextEnabled) };
    if (typeof chrome !== "undefined" && chrome.storage && chrome.storage.local) {
      try {
        chrome.storage.local.set({ [STORAGE_KEY]: currentSettings }, () => {
          // Read lastError to avoid unchecked runtime error warnings
          void (chrome.runtime && chrome.runtime.lastError);
        });
      } catch {
        // ignore
      }
    }
    void reconcile();
  }

  // Emergency toggle Ctrl+Alt+Shift+P synced with chrome.storage.local across tabs & popup
  window.addEventListener(
    "keydown",
    (e) => {
      if (
        e.ctrlKey &&
        e.altKey &&
        e.shiftKey &&
        (e.code === "KeyP" || e.key === "P" || e.key === "p")
      ) {
        if (hasForeignHostPet()) return;
        e.preventDefault();
        persistEnabledState(!currentSettings.enabled);
      }
    },
    { capture: true }
  );

  // Observe late-mounted (or removed) foreign host pets in SPAs like Studio
  function scheduleForeignHostCheck() {
    if (foreignCheckTimer !== null) return;
    foreignCheckTimer = setTimeout(() => {
      foreignCheckTimer = null;
      const foreign = hasForeignHostPet();
      const allowed = isSiteAllowed(currentSettings);
      if ((foreign && pet) || (!foreign && !pet && allowed)) {
        void reconcile();
      }
    }, 120);
  }

  if (typeof MutationObserver !== "undefined" && typeof document !== "undefined" && document.documentElement) {
    const observer = new MutationObserver((mutations) => {
      for (let i = 0; i < mutations.length; i++) {
        const m = mutations[i];
        if (m.addedNodes.length > 0 || m.removedNodes.length > 0) {
          scheduleForeignHostCheck();
          return;
        }
      }
    });
    observer.observe(document.documentElement, { childList: true, subtree: true });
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
        const active = Boolean(pet && pet.getSnapshot().enabled);
        sendResponse({
          ok: active,
          host: currentHost(),
          active,
          skippedForeignHost: hasForeignHostPet(),
          toyPresent: Boolean(pet && pet.getSnapshot().toyPresent),
        });
      } else if (msg.type === "MCP_TOGGLE_TOY") {
        const wasPresent = Boolean(pet && pet.getSnapshot().toyPresent);
        const toyPresent = Boolean(pet && pet.toggleToy());
        // Neither thrown nor put away: the pet is not shown on this page.
        sendResponse({ ok: wasPresent || toyPresent, toyPresent });
      } else if (msg.type === "MCP_TRIGGER" && pet && typeof msg.state === "string") {
        pet.triggerState(msg.state);
        sendResponse({ ok: true });
      }
    });
  }

  loadAndApply();
})();
