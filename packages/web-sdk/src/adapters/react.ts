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
  const [snapshot, setSnapshot] = useState<PetSnapshot | null>(null);

  useEffect(() => {
    const ctrl = createCursorPet({
      ...options,
      onStateChange: (snap) => {
        setSnapshot(snap);
        options.onStateChange?.(snap);
      },
    });
    controllerRef.current = ctrl;
    setSnapshot(ctrl.getSnapshot());
    return () => {
      ctrl.destroy();
      controllerRef.current = null;
    };
    // Mount lifecycle once; dynamic prop changes handled in dedicated effects below
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useEffect(() => {
    if (options.skin && controllerRef.current) {
      void controllerRef.current.setSkin(options.skin);
    }
  }, [options.skin]);

  useEffect(() => {
    if (options.mode && controllerRef.current) {
      controllerRef.current.setMode(options.mode);
    }
  }, [options.mode]);

  useEffect(() => {
    if (options.scale !== undefined && controllerRef.current) {
      controllerRef.current.setScale(options.scale);
    }
  }, [options.scale]);

  useEffect(() => {
    if (options.volume !== undefined && controllerRef.current) {
      controllerRef.current.setVolume(options.volume);
    }
  }, [options.volume]);

  useEffect(() => {
    if (options.muted !== undefined && controllerRef.current) {
      controllerRef.current.setMuted(options.muted);
    }
  }, [options.muted]);

  useEffect(() => {
    if (options.language && controllerRef.current) {
      controllerRef.current.setLanguage(options.language);
    }
  }, [options.language]);

  useEffect(() => {
    if (options.showBones !== undefined && controllerRef.current) {
      controllerRef.current.setShowBones(options.showBones);
    }
  }, [options.showBones]);

  useEffect(() => {
    if (options.enabled !== undefined && controllerRef.current) {
      controllerRef.current.setEnabled(options.enabled);
    }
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
