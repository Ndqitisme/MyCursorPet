/**
 * MyCursorPet Browser Extension (MV3) — Bilingual Popup Controller (VI / EN)
 * - Uses IndexedDB for full-size .petpack binary storage (up to 20 MB, R6)
 *   while keeping chrome.storage.local lightweight (metadata only).
 * - Strictly checks chrome.runtime.lastError on every storage.get (B4) and
 *   storage.set (B8), rolling back UI & showing actionable errors on failure.
 */

(function initPopup() {
  const STORAGE_KEY = "mycursorpet_settings_v1";
  const CUSTOM_SKINS_KEY = "mycursorpet_custom_skins_v1";
  const IDB_NAME = "MyCursorPetExtDB";
  const IDB_STORE = "petpacks";
  const MAX_PETPACK_BYTES = 20 * 1024 * 1024; // 20 MB supports full desktop + web .petpack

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

  /** Bundled skins, from skins/index.json (written by the web SDK build). */
  let builtinSkins = [];

  const I18N = {
    vi: {
      siteSub: "Thú cưng con trỏ 2.5D",
      globalToggle: "Bật toàn cục",
      globalDesc: "Hiển thị thú cưng trên mọi trang web",
      siteToggle: "Bật trên trang này",
      siteUnavailable: "Trang nội bộ trình duyệt",
      toyLabel: "Đồ chơi",
      toyThrow: "Ném đồ chơi",
      toyPutAway: "Cất đồ chơi",
      toyDesc: "Thú cưng đuổi theo và vờn đồ chơi",
      toyPetOff: "Bật thú cưng trên trang này để ném đồ chơi",
      toyForeignHost: "Trang này đã có sẵn thú cưng",
      toyReload: "Tải lại trang này để ném đồ chơi",
      skinLabel: "Nhân vật (Skin)",
      importBtn: "Nạp .petpack",
      customTag: "Gói .petpack",
      modeLabel: "Chế độ con trỏ",
      modeCompanion: "Đồng hành",
      modeReplace: "Thay con trỏ",
      sizeLabel: "Kích thước",
      soundLabel: "Âm thanh",
      mutedLabel: "Tắt tiếng",
      bonesLabel: "Hiện khung xương (Show bones)",
      hotkeyHint: "Phím tắt khẩn cấp:",
      importSuccess: "Đã nạp skin \"{0}\" thành công.",
      importTooLarge: "Tệp vượt giới hạn 20 MB. Hãy dùng bản -web.petpack hoặc nén atlas WebP.",
      importInvalid: "Không đọc được gói .petpack: {0}",
      skinListErr: "Không đọc được danh sách skin: {0}. Tải lại tiện ích để thử lại.",
      storageReadErr: "Không đọc được cài đặt đã lưu; đang dùng mặc định ({0}).",
      storageWriteErr: "Không lưu được cài đặt vào trình duyệt: {0}",
      removedSkin: "Đã xoá skin tuỳ chỉnh.",
    },
    en: {
      siteSub: "2.5D Cursor Companion",
      globalToggle: "Enable globally",
      globalDesc: "Show cursor pet across websites",
      siteToggle: "Enable on this site",
      siteUnavailable: "Browser internal page",
      toyLabel: "Toy",
      toyThrow: "Throw toy",
      toyPutAway: "Put toy away",
      toyDesc: "The pet chases the toy and bats it",
      toyPetOff: "Enable the pet on this site to throw the toy",
      toyForeignHost: "This page already embeds its own pet",
      toyReload: "Reload this page to throw the toy",
      skinLabel: "Character (Skin)",
      importBtn: "Import .petpack",
      customTag: "Custom .petpack",
      modeLabel: "Cursor mode",
      modeCompanion: "Companion",
      modeReplace: "Replace cursor",
      sizeLabel: "Display size",
      soundLabel: "Sound",
      mutedLabel: "Muted",
      bonesLabel: "Show bones",
      hotkeyHint: "Emergency toggle:",
      importSuccess: "Imported skin \"{0}\".",
      importTooLarge: "File exceeds the 20 MB limit. Use a -web.petpack or compress atlas to WebP.",
      importInvalid: "Invalid .petpack archive: {0}",
      skinListErr: "Cannot read the skin list: {0}. Reload the extension to retry.",
      storageReadErr: "Could not load saved settings; using defaults ({0}).",
      storageWriteErr: "Could not save changes to browser storage: {0}",
      removedSkin: "Removed custom skin.",
    },
  };

  let settings = { ...DEFAULT_SETTINGS };
  let customSkins = {};
  let activeHost = "";
  let activeTabId = null;
  let pageActive = false;
  let toyPresent = false;
  let toyNote = "toyDesc";

  const hasChromeStorage = Boolean(
    typeof chrome !== "undefined" && chrome.storage && chrome.storage.local
  );

  // DOM refs
  const btnLang = document.getElementById("btn-lang");
  const siteLabelEl = document.getElementById("site-label");
  const currentHostEl = document.getElementById("current-host");
  const toggleGlobal = document.getElementById("toggle-global");
  const toggleSite = document.getElementById("toggle-site");
  const btnToy = document.getElementById("btn-toy");
  const toyDescEl = document.getElementById("toy-desc");
  const skinListEl = document.getElementById("skin-list");
  const petpackInput = document.getElementById("petpack-input");
  const statusBanner = document.getElementById("status-banner");
  const modeBtns = Array.from(document.querySelectorAll("[data-mode]"));
  const sizeBtns = Array.from(document.querySelectorAll("[data-size]"));
  const btnMute = document.getElementById("btn-mute");
  const iconVolOn = document.getElementById("icon-vol-on");
  const iconVolOff = document.getElementById("icon-vol-off");
  const rangeVolume = document.getElementById("range-volume");
  const volReadout = document.getElementById("vol-readout");
  const toggleBones = document.getElementById("toggle-bones");

  function t(key, arg0) {
    const dict = I18N[settings.language] || I18N.vi;
    let str = dict[key] || I18N.vi[key] || key;
    if (arg0 !== undefined) str = str.replace("{0}", String(arg0));
    return str;
  }

  function showBanner(kind, message) {
    statusBanner.hidden = false;
    statusBanner.className = `banner ${kind}`;
    statusBanner.textContent = message;
  }

  function getLastErrorMessage() {
    if (typeof chrome !== "undefined" && chrome.runtime && chrome.runtime.lastError) {
      return chrome.runtime.lastError.message || "Storage error";
    }
    return null;
  }

  function storageSet(payload) {
    return new Promise((resolve, reject) => {
      if (hasChromeStorage) {
        try {
          chrome.storage.local.set(payload, () => {
            const errMsg = getLastErrorMessage();
            if (errMsg) reject(new Error(errMsg));
            else resolve();
          });
        } catch (err) {
          reject(err instanceof Error ? err : new Error(String(err)));
        }
      } else {
        try {
          for (const [k, v] of Object.entries(payload)) {
            localStorage.setItem(k, JSON.stringify(v));
          }
          resolve();
        } catch (err) {
          reject(err instanceof Error ? err : new Error(String(err)));
        }
      }
    });
  }

  function persistSettings() {
    return storageSet({ [STORAGE_KEY]: settings }).catch((err) => {
      showBanner("err", t("storageWriteErr", err.message));
      throw err;
    });
  }

  function persistCustomSkins() {
    return storageSet({ [CUSTOM_SKINS_KEY]: customSkins });
  }

  // Cached IndexedDB connection for full-size .petpack binary storage (up to 20 MB)
  let dbPromise = null;
  let cachedDb = null;

  function openPetpackDb() {
    if (dbPromise) return dbPromise;
    dbPromise = new Promise((resolve, reject) => {
      if (typeof indexedDB === "undefined") {
        dbPromise = null;
        reject(new Error("IndexedDB unavailable"));
        return;
      }
      const req = indexedDB.open(IDB_NAME, 1);
      req.onupgradeneeded = () => {
        const db = req.result;
        if (!db.objectStoreNames.contains(IDB_STORE)) {
          db.createObjectStore(IDB_STORE);
        }
      };
      req.onsuccess = () => {
        const db = req.result;
        cachedDb = db;
        db.onversionchange = () => {
          db.close();
          cachedDb = null;
          dbPromise = null;
        };
        db.onclose = () => {
          cachedDb = null;
          dbPromise = null;
        };
        resolve(db);
      };
      req.onerror = () => {
        dbPromise = null;
        reject(req.error || new Error("IndexedDB open failed"));
      };
    });
    return dbPromise;
  }

  function closePetpackDb() {
    if (cachedDb) {
      try {
        cachedDb.close();
      } catch {
        // ignore
      }
      cachedDb = null;
    }
    dbPromise = null;
  }

  window.addEventListener("pagehide", closePetpackDb);

  async function idbPutPetpack(skinId, arrayBuffer) {
    const db = await openPetpackDb();
    return new Promise((resolve, reject) => {
      const tx = db.transaction(IDB_STORE, "readwrite");
      tx.objectStore(IDB_STORE).put(new Uint8Array(arrayBuffer), skinId);
      tx.oncomplete = () => resolve();
      tx.onerror = () => reject(tx.error || new Error("IndexedDB write failed"));
      // A full disk quota is reported at commit time, through abort only.
      tx.onabort = () => reject(tx.error || new Error("IndexedDB quota exceeded"));
    });
  }

  async function idbGetPetpack(skinId) {
    const db = await openPetpackDb();
    return new Promise((resolve, reject) => {
      const req = db.transaction(IDB_STORE, "readonly").objectStore(IDB_STORE).get(skinId);
      req.onsuccess = () => resolve(req.result || null);
      req.onerror = () => reject(req.error || new Error("IndexedDB read failed"));
    });
  }

  async function idbDeletePetpack(skinId) {
    try {
      const db = await openPetpackDb();
      await new Promise((resolve, reject) => {
        const tx = db.transaction(IDB_STORE, "readwrite");
        tx.objectStore(IDB_STORE).delete(skinId);
        tx.oncomplete = () => resolve();
        tx.onerror = () => reject(tx.error);
      });
    } catch {
      // ignore if IndexedDB is unavailable in preview/mock context
    }
  }

  function renderI18n() {
    document.documentElement.lang = settings.language;
    btnLang.textContent = settings.language.toUpperCase();
    siteLabelEl.textContent = t("siteSub");
    for (const el of document.querySelectorAll("[data-i18n]")) {
      const k = el.getAttribute("data-i18n");
      if (k) el.textContent = t(k);
    }
    if (!activeHost) {
      currentHostEl.textContent = t("siteUnavailable");
    } else {
      currentHostEl.textContent = activeHost;
    }
    renderVolume();
  }

  function renderSkins() {
    skinListEl.innerHTML = "";
    // V2B4: Deduplicate by skin id — if a custom .petpack overrides a built-in id (e.g. "snowball"),
    // show exactly ONE card (active radiogroup invariant) with remove button reverting to built-in.
    const builtinIds = new Set(builtinSkins.map((s) => s.id));
    const allCards = [
      ...builtinSkins.map((s) => {
        const override = customSkins[s.id];
        if (override) {
          return {
            id: s.id,
            badge: s.id.slice(0, 2).toUpperCase(),
            accent: override.accent || s.accent,
            avatar: s.avatar,
            name: (override.name && (override.name[settings.language] || override.name.en)) || s.name[settings.language] || s.name.en,
            tag: t("customTag"),
            isCustom: true,
          };
        }
        return {
          id: s.id,
          badge: s.id.slice(0, 2).toUpperCase(),
          accent: s.accent,
          avatar: s.avatar,
          name: s.name[settings.language] || s.name.en,
          tag: s.tag[settings.language] || s.tag.en,
          isCustom: false,
        };
      }),
      ...Object.values(customSkins)
        .filter((c) => c && c.id && !builtinIds.has(c.id))
        .map((c) => ({
          id: c.id,
          badge: (c.id || "PK").slice(0, 2).toUpperCase(),
          accent: c.accent || "#F5B731",
          avatar: null,
          name: (c.name && (c.name[settings.language] || c.name.en)) || c.id,
          tag: t("customTag"),
          isCustom: true,
        })),
    ];

    for (const card of allCards) {
      const wrap = document.createElement("div");
      wrap.className = `skin-item${card.isCustom ? " has-remove" : ""}`;

      const btn = document.createElement("button");
      btn.type = "button";
      btn.className = `skin-card${settings.skin === card.id ? " active" : ""}`;
      btn.setAttribute("role", "radio");
      btn.setAttribute("aria-checked", String(settings.skin === card.id));

      const dot = document.createElement("span");
      dot.className = "skin-dot";
      dot.style.borderColor = card.accent;
      if (card.avatar) {
        const img = document.createElement("img");
        img.src = card.avatar;
        img.alt = card.name;
        img.width = 22;
        img.height = 22;
        img.style.borderRadius = "5px";
        img.style.objectFit = "contain";
        img.onerror = () => {
          dot.textContent = card.badge;
        };
        dot.appendChild(img);
      } else {
        dot.textContent = card.badge;
      }

      const info = document.createElement("span");
      info.className = "skin-info";
      const nm = document.createElement("span");
      nm.className = "skin-name";
      nm.textContent = card.name;
      const tg = document.createElement("span");
      tg.className = "skin-tag";
      tg.textContent = card.tag;
      info.append(nm, tg);

      btn.append(dot, info);
      btn.addEventListener("click", () => {
        settings.skin = card.id;
        void persistSettings().catch(() => {});
        renderSkins();
      });

      wrap.appendChild(btn);

      if (card.isCustom) {
        const rm = document.createElement("button");
        rm.type = "button";
        rm.className = "skin-remove";
        rm.textContent = "×";
        rm.setAttribute("aria-label", `Remove ${card.name}`);
        rm.addEventListener("click", async () => {
          const prevCustom = { ...customSkins };
          const prevSkin = settings.skin;
          delete customSkins[card.id];
          if (settings.skin === card.id) settings.skin = "snowball";
          try {
            await persistCustomSkins();
            await persistSettings();
            await idbDeletePetpack(card.id);
            renderSkins();
            showBanner("ok", t("removedSkin"));
          } catch (err) {
            customSkins = prevCustom;
            settings.skin = prevSkin;
            renderSkins();
            showBanner("err", t("storageWriteErr", err && err.message ? err.message : String(err)));
          }
        });
        wrap.appendChild(rm);
      }

      skinListEl.appendChild(wrap);
    }
  }

  function renderVolume() {
    const pct = Math.round(settings.volume * 100);
    rangeVolume.value = String(pct);
    const muted = settings.muted || pct === 0;
    volReadout.textContent = muted ? t("mutedLabel") : `${pct}%`;
    btnMute.classList.toggle("muted", muted);
    iconVolOn.hidden = muted;
    iconVolOff.hidden = !muted;
  }

  function renderToy() {
    const siteOff = Array.isArray(settings.disabledHosts) && settings.disabledHosts.includes(activeHost);
    const petOn = settings.enabled && !siteOff;
    btnToy.disabled = activeTabId === null || !petOn || !pageActive;
    btnToy.textContent = t(petOn && pageActive && toyPresent ? "toyPutAway" : "toyThrow");
    toyDescEl.textContent = t(activeTabId === null ? "siteUnavailable" : petOn ? toyNote : "toyPetOff");
  }

  /** type: MCP_PING to read the toy's state, MCP_TOGGLE_TOY to throw it or put it away. */
  function askToy(type) {
    if (activeTabId === null) return;
    chrome.tabs.sendMessage(activeTabId, { type }, (resp) => {
      // A page opened before the extension was installed has no content script to answer.
      if (getLastErrorMessage() || !resp) {
        pageActive = false;
        toyNote = "toyReload";
      } else if (type === "MCP_PING") {
        pageActive = Boolean(resp.active);
        toyNote = pageActive ? "toyDesc" : resp.skippedForeignHost ? "toyForeignHost" : "toyPetOff";
      } else {
        pageActive = Boolean(resp.ok || resp.toyPresent);
        toyNote = resp.ok ? "toyDesc" : "toyPetOff";
      }
      toyPresent = Boolean(resp && resp.toyPresent);
      renderToy();
    });
  }

  function refreshToyPing() {
    if (activeTabId !== null) setTimeout(() => askToy("MCP_PING"), 80);
  }

  function renderControls() {
    toggleGlobal.checked = Boolean(settings.enabled);
    if (!activeHost) {
      toggleSite.disabled = true;
      toggleSite.checked = false;
    } else {
      toggleSite.disabled = !settings.enabled;
      const disabled = Array.isArray(settings.disabledHosts) && settings.disabledHosts.includes(activeHost);
      toggleSite.checked = !disabled;
    }

    for (const b of modeBtns) {
      const active = b.getAttribute("data-mode") === settings.mode;
      b.classList.toggle("active", active);
      b.setAttribute("aria-checked", String(active));
    }
    for (const b of sizeBtns) {
      const active = Number(b.getAttribute("data-size")) === Number(settings.scale);
      b.classList.toggle("active", active);
      b.setAttribute("aria-checked", String(active));
    }

    toggleBones.checked = Boolean(settings.showBones);
    renderToy();
    renderI18n();
    renderSkins();
  }

  // Event bindings
  btnToy.addEventListener("click", () => askToy("MCP_TOGGLE_TOY"));

  btnLang.addEventListener("click", () => {
    settings.language = settings.language === "vi" ? "en" : "vi";
    void persistSettings().catch(() => {});
    renderControls();
  });

  toggleGlobal.addEventListener("change", () => {
    settings.enabled = toggleGlobal.checked;
    toyPresent = false;
    toyNote = "toyDesc";
    void persistSettings().then(refreshToyPing).catch(() => {});
    renderControls();
  });

  toggleSite.addEventListener("change", () => {
    if (!activeHost) return;
    const set = new Set(Array.isArray(settings.disabledHosts) ? settings.disabledHosts : []);
    if (toggleSite.checked) {
      set.delete(activeHost);
    } else {
      set.add(activeHost);
    }
    settings.disabledHosts = Array.from(set);
    toyPresent = false;
    toyNote = "toyDesc";
    void persistSettings().then(refreshToyPing).catch(() => {});
    renderToy();
  });

  for (const b of modeBtns) {
    b.addEventListener("click", () => {
      settings.mode = b.getAttribute("data-mode") === "replace" ? "replace" : "companion";
      void persistSettings().catch(() => {});
      renderControls();
    });
  }

  for (const b of sizeBtns) {
    b.addEventListener("click", () => {
      settings.scale = Number(b.getAttribute("data-size")) || 64;
      void persistSettings().catch(() => {});
      renderControls();
    });
  }

  btnMute.addEventListener("click", () => {
    settings.muted = !settings.muted;
    void persistSettings().catch(() => {});
    renderVolume();
  });

  rangeVolume.addEventListener("input", () => {
    settings.volume = Math.max(0, Math.min(1, Number(rangeVolume.value) / 100));
    if (settings.volume > 0 && settings.muted) settings.muted = false;
    void persistSettings().catch(() => {});
    renderVolume();
  });

  toggleBones.addEventListener("change", () => {
    settings.showBones = toggleBones.checked;
    void persistSettings().catch(() => {});
  });

  petpackInput.addEventListener("change", async () => {
    const file = petpackInput.files && petpackInput.files[0];
    petpackInput.value = "";
    if (!file) return;

    if (file.size > MAX_PETPACK_BYTES) {
      showBanner("err", t("importTooLarge"));
      return;
    }

    const prevCustom = { ...customSkins };
    const prevSkin = settings.skin;
    let storedId = null;
    let previousBytes = null;

    try {
      const api = window.MyCursorPet;
      if (!api || typeof api.loadSkinFromZip !== "function") {
        throw new Error("SDK ZIP loader unavailable");
      }
      const buf = await file.arrayBuffer();
      const loaded = await api.loadSkinFromZip(buf);
      const id = loaded.id;
      const nameObj = loaded.manifest.name || { vi: id, en: id };
      const accent = loaded.manifest.accentColorHex || "#F5B731";
      loaded.dispose?.();

      // Store full binary in IndexedDB (handles up to 20 MB packs cleanly)
      previousBytes = await idbGetPetpack(id);
      await idbPutPetpack(id, buf);
      storedId = id;

      // Persist lightweight metadata + active skin selection in chrome.storage.local (checks lastError!)
      customSkins[id] = {
        id,
        name: nameObj,
        accent,
        sizeBytes: buf.byteLength,
        updatedAt: Date.now(),
      };
      settings.skin = id;

      await persistCustomSkins();
      await storageSet({ [STORAGE_KEY]: settings });

      renderSkins();
      showBanner("ok", t("importSuccess", nameObj[settings.language] || nameObj.en || id));
    } catch (err) {
      // Roll back completely on any validation OR storage quota failure (B8)
      customSkins = prevCustom;
      settings.skin = prevSkin;
      if (storedId) {
        if (previousBytes) await idbPutPetpack(storedId, previousBytes).catch(() => {});
        else await idbDeletePetpack(storedId);
      }
      renderSkins();
      const msg = err && err.message ? err.message : String(err);
      const isStorageErr = /quota|storage|indexeddb/i.test(msg);
      showBanner("err", isStorageErr ? t("storageWriteErr", msg) : t("importInvalid", msg));
    }
  });

  // Load current tab hostname & persisted settings safely (B4)
  function bootstrap() {
    const finishLoad = () => {
      if (hasChromeStorage) {
        try {
          chrome.storage.local.get([STORAGE_KEY, CUSTOM_SKINS_KEY], (res) => {
            const errMsg = getLastErrorMessage();
            if (errMsg || !res || typeof res !== "object") {
              settings = { ...DEFAULT_SETTINGS };
              customSkins = {};
              renderControls();
              showBanner("err", t("storageReadErr", errMsg || "undefined response"));
              return;
            }
            settings = { ...DEFAULT_SETTINGS, ...(res[STORAGE_KEY] || {}) };
            customSkins =
              res[CUSTOM_SKINS_KEY] && typeof res[CUSTOM_SKINS_KEY] === "object"
                ? res[CUSTOM_SKINS_KEY]
                : {};
            renderControls();
          });
        } catch (err) {
          settings = { ...DEFAULT_SETTINGS };
          customSkins = {};
          renderControls();
          showBanner("err", t("storageReadErr", err && err.message ? err.message : String(err)));
        }
      } else {
        try {
          const raw = localStorage.getItem(STORAGE_KEY);
          if (raw) settings = { ...DEFAULT_SETTINGS, ...JSON.parse(raw) };
        } catch {
          // ignore
        }
        activeHost = "example.com";
        renderControls();
      }
    };

    if (typeof chrome !== "undefined" && chrome.tabs && chrome.tabs.query) {
      try {
        chrome.tabs.query({ active: true, currentWindow: true }, (tabs) => {
          const errMsg = getLastErrorMessage();
          if (!errMsg && Array.isArray(tabs)) {
            const url = tabs[0] && tabs[0].url;
            if (url && /^https?:\/\//i.test(url)) {
              try {
                activeHost = new URL(url).hostname;
                activeTabId = tabs[0].id;
                askToy("MCP_PING");
              } catch {
                activeHost = "";
              }
            }
          }
          finishLoad();
        });
      } catch {
        finishLoad();
      }
    } else {
      finishLoad();
    }
  }

  if (typeof chrome !== "undefined" && chrome.storage && chrome.storage.onChanged) {
    chrome.storage.onChanged.addListener((changes, area) => {
      if (area !== "local") return;
      let dirty = false;
      if (changes[STORAGE_KEY]) {
        settings = { ...DEFAULT_SETTINGS, ...(changes[STORAGE_KEY].newValue || {}) };
        dirty = true;
      }
      if (changes[CUSTOM_SKINS_KEY]) {
        customSkins = changes[CUSTOM_SKINS_KEY].newValue || {};
        dirty = true;
      }
      if (dirty) {
        renderControls();
        refreshToyPing();
      }
    });
  }

  fetch("skins/index.json")
    .then((res) => res.json())
    .then((list) => {
      builtinSkins = list;
    })
    .catch((err) => showBanner("err", t("skinListErr", err.message)))
    .finally(bootstrap);
})();
