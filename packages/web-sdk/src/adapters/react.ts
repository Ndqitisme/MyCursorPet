/**
 * @mycursorpet/web/react — Optional React 18+ component & hook wrapper.
 * React is a peerDependency (never bundled into the SDK).
 */

import { useEffect, useRef, useState } from "react";
import {
  createCursorPet,
  type CursorPetController,
  type CursorPetOptions,
  type PetSnapshot,
} from "../index.js";

export interface UseCursorPetResult {
  controller: CursorPetController | null;
  snapshot: PetSnapshot | null;
}

export function useCursorPet(options: CursorPetOptions = {}): UseCursorPetResult {
  const controllerRef = useRef<CursorPetController | null>(null);
  const onStateChangeRef = useRef(options.onStateChange);
  onStateChangeRef.current = options.onStateChange;
  const appliedRef = useRef<Partial<CursorPetOptions>>({});
  const [snapshot, setSnapshot] = useState<PetSnapshot | null>(null);

  useEffect(() => {
    const ctrl = createCursorPet({
      ...options,
      onStateChange: (snap) => {
        setSnapshot(snap);
        onStateChangeRef.current?.(snap);
      },
    });
    controllerRef.current = ctrl;
    appliedRef.current = {
      skin: options.skin,
      skinBaseUrl: options.skinBaseUrl,
      mode: options.mode,
      scale: options.scale,
      volume: options.volume,
      muted: options.muted,
      language: options.language,
      showBones: options.showBones,
      enabled: options.enabled,
    };
    setSnapshot(ctrl.getSnapshot());
    return () => {
      ctrl.destroy();
      controllerRef.current = null;
    };
    // Mount lifecycle once; dynamic prop changes handled in dedicated effects below
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useEffect(() => {
    if (!controllerRef.current || appliedRef.current.skinBaseUrl === options.skinBaseUrl) return;
    appliedRef.current.skinBaseUrl = options.skinBaseUrl;
    controllerRef.current.setSkinBaseUrl(options.skinBaseUrl ?? "");
  }, [options.skinBaseUrl]);

  useEffect(() => {
    if (!controllerRef.current || appliedRef.current.skin === options.skin) return;
    appliedRef.current.skin = options.skin;
    if (options.skin) void controllerRef.current.setSkin(options.skin);
  }, [options.skin]);

  useEffect(() => {
    if (!controllerRef.current || appliedRef.current.mode === options.mode) return;
    appliedRef.current.mode = options.mode;
    if (options.mode) controllerRef.current.setMode(options.mode);
  }, [options.mode]);

  useEffect(() => {
    if (!controllerRef.current || appliedRef.current.scale === options.scale) return;
    appliedRef.current.scale = options.scale;
    if (options.scale !== undefined) controllerRef.current.setScale(options.scale);
  }, [options.scale]);

  useEffect(() => {
    if (!controllerRef.current || appliedRef.current.volume === options.volume) return;
    appliedRef.current.volume = options.volume;
    if (options.volume !== undefined) controllerRef.current.setVolume(options.volume);
  }, [options.volume]);

  useEffect(() => {
    if (!controllerRef.current || appliedRef.current.muted === options.muted) return;
    appliedRef.current.muted = options.muted;
    if (options.muted !== undefined) controllerRef.current.setMuted(options.muted);
  }, [options.muted]);

  useEffect(() => {
    if (!controllerRef.current || appliedRef.current.language === options.language) return;
    appliedRef.current.language = options.language;
    if (options.language) controllerRef.current.setLanguage(options.language);
  }, [options.language]);

  useEffect(() => {
    if (!controllerRef.current || appliedRef.current.showBones === options.showBones) return;
    appliedRef.current.showBones = options.showBones;
    if (options.showBones !== undefined) controllerRef.current.setShowBones(options.showBones);
  }, [options.showBones]);

  useEffect(() => {
    if (!controllerRef.current || appliedRef.current.enabled === options.enabled) return;
    appliedRef.current.enabled = options.enabled;
    if (options.enabled !== undefined) controllerRef.current.setEnabled(options.enabled);
  }, [options.enabled]);

  return {
    controller: controllerRef.current,
    snapshot,
  };
}

export interface CursorPetProps extends CursorPetOptions {}

export function CursorPet(props: CursorPetProps): null {
  useCursorPet(props);
  return null;
}

export default CursorPet;
