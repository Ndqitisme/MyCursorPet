/**
 * <cursor-pet> Custom Element backed by Shadow DOM + CursorPetController.
 */

import type {
  CursorMode,
  CursorPetController,
  LanguageCode,
  LoadedSkin,
  PetSnapshot,
  SkinState,
  TriggerStateOptions,
} from "../types.js";
import { createCursorPet } from "./cursor-pet-controller.js";

const OBSERVED_ATTRS = [
  "skin",
  "skin-base",
  "mode",
  "size",
  "scale",
  "volume",
  "muted",
  "sound",
  "lang",
  "language",
  "show-bones",
  "enabled",
] as const;

const BaseHTMLElement: typeof HTMLElement =
  typeof HTMLElement !== "undefined"
    ? HTMLElement
    : (class {} as unknown as typeof HTMLElement);

export class CursorPetElement extends BaseHTMLElement {
  static get observedAttributes(): readonly string[] {
    return OBSERVED_ATTRS;
  }

  #controller: CursorPetController | null = null;

  connectedCallback(): void {
    if (this.#controller) return;
    const sizeAttr = this.getAttribute("size") ?? this.getAttribute("scale");
    const volumeAttr = this.getAttribute("volume");
    const soundAttr = this.getAttribute("sound");
    const mutedAttr = this.getAttribute("muted");
    const muted =
      mutedAttr !== null
        ? mutedAttr !== "false" && mutedAttr !== "0"
        : soundAttr !== null
          ? soundAttr === "false" || soundAttr === "0"
          : false;

    const langAttr = (this.getAttribute("lang") ?? this.getAttribute("language") ?? "vi") as LanguageCode;
    const modeAttr = (this.getAttribute("mode") === "replace" ? "replace" : "companion") as CursorMode;
    const enabledAttr = this.getAttribute("enabled");

    this.#controller = createCursorPet(
      {
        skin: this.getAttribute("skin") ?? "snowball",
        skinBaseUrl: this.getAttribute("skin-base") ?? "",
        mode: modeAttr,
        scale: sizeAttr ? Number(sizeAttr) : 64,
        volume: volumeAttr ? Number(volumeAttr) : 0.75,
        muted,
        language: langAttr === "en" ? "en" : "vi",
        showBones: this.hasAttribute("show-bones") && this.getAttribute("show-bones") !== "false",
        enabled: enabledAttr !== "false" && enabledAttr !== "0",
        onStateChange: (snapshot) => {
          if (typeof CustomEvent !== "undefined") {
            this.dispatchEvent(
              new CustomEvent("statechange", { detail: snapshot, bubbles: false, composed: true })
            );
          }
        },
      },
      this
    );
  }

  disconnectedCallback(): void {
    this.#controller?.destroy();
    this.#controller = null;
  }

  attributeChangedCallback(name: string, oldVal: string | null, newVal: string | null): void {
    if (!this.#controller || oldVal === newVal) return;
    switch (name) {
      case "skin":
        if (newVal) void this.#controller.setSkin(newVal);
        break;
      case "skin-base":
        this.#controller.setSkinBaseUrl(newVal ?? "");
        if (newVal) void this.#controller.setSkin(this.getAttribute("skin") ?? "snowball");
        break;
      case "mode":
        this.#controller.setMode(newVal === "replace" ? "replace" : "companion");
        break;
      case "size":
      case "scale":
        if (newVal) this.#controller.setScale(Number(newVal));
        break;
      case "volume":
        if (newVal !== null) this.#controller.setVolume(Number(newVal));
        break;
      case "muted":
        this.#controller.setMuted(newVal !== null && newVal !== "false" && newVal !== "0");
        break;
      case "sound":
        this.#controller.setMuted(newVal === "false" || newVal === "0");
        break;
      case "lang":
      case "language":
        this.#controller.setLanguage(newVal === "en" ? "en" : "vi");
        break;
      case "show-bones":
        this.#controller.setShowBones(newVal !== null && newVal !== "false" && newVal !== "0");
        break;
      case "enabled":
        this.#controller.setEnabled(newVal !== "false" && newVal !== "0");
        break;
    }
  }

  getController(): CursorPetController | null {
    return this.#controller;
  }

  setSkin(skinOrUrl: LoadedSkin | string | Blob | ArrayBuffer): Promise<void> {
    return this.#controller ? this.#controller.setSkin(skinOrUrl) : Promise.resolve();
  }

  triggerState(state: SkinState, opts?: TriggerStateOptions): void {
    this.#controller?.triggerState(state, opts);
  }

  getSnapshot(): PetSnapshot | null {
    return this.#controller ? this.#controller.getSnapshot() : null;
  }
}

export function registerCursorPetElement(tagName = "cursor-pet"): void {
  // null, not undefined, inside an extension content script
  if (!globalThis.customElements) return;
  if (!customElements.get(tagName)) {
    customElements.define(tagName, CursorPetElement);
  }
}
