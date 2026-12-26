/**
 * MyCursorPet Browser Extension (MV3) — Background Service Worker
 * Relays custom .petpack ZIP binaries stored in extension-origin IndexedDB
 * (supports full 10–20 MB .petpack archives without hitting chrome.storage.local quota).
 */

const IDB_NAME = "MyCursorPetExtDB";
const IDB_STORE = "petpacks";

let dbPromise = null;

function openPetpackDb() {
  if (dbPromise) return dbPromise;
  dbPromise = new Promise((resolve, reject) => {
    const req = indexedDB.open(IDB_NAME, 1);
    req.onupgradeneeded = () => {
      const db = req.result;
      if (!db.objectStoreNames.contains(IDB_STORE)) {
        db.createObjectStore(IDB_STORE);
      }
    };
    req.onsuccess = () => {
      const db = req.result;
      db.onversionchange = () => {
        db.close();
        dbPromise = null;
      };
      db.onclose = () => {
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

async function getPetpackBase64(skinId) {
  const db = await openPetpackDb();
  return new Promise((resolve, reject) => {
    const tx = db.transaction(IDB_STORE, "readonly");
    const store = tx.objectStore(IDB_STORE);
    const req = store.get(skinId);
    req.onsuccess = () => {
      const val = req.result;
      if (!val) {
        resolve(null);
        return;
      }
      if (typeof val === "string") {
        resolve(val);
        return;
      }
      const bytes = val instanceof Uint8Array ? val : new Uint8Array(val);
      let bin = "";
      const chunk = 0x8000;
      for (let i = 0; i < bytes.length; i += chunk) {
        bin += String.fromCharCode(...bytes.subarray(i, i + chunk));
      }
      resolve(btoa(bin));
    };
    req.onerror = () => reject(req.error || new Error("IndexedDB read failed"));
  });
}

chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
  if (!msg || typeof msg !== "object") return;
  if (msg.type === "MCP_GET_CUSTOM_SKIN" && typeof msg.id === "string") {
    getPetpackBase64(msg.id)
      .then((base64) => sendResponse({ ok: Boolean(base64), base64 }))
      .catch((err) => sendResponse({ ok: false, error: String(err && err.message ? err.message : err) }));
    return true; // keep async message channel open
  }
});
