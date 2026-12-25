/**
 * @mycursorpet/web/vue — Optional Vue 3 composable & component wrapper.
 * Vue is a peerDependency (never bundled into the SDK).
 */

import { defineComponent, onMounted, onUnmounted, ref, watch, type Ref } from "vue";
import {
  createCursorPet,
  type CursorMode,
  type CursorPetController,
  type CursorPetOptions,
  type LanguageCode,
  type LoadedSkin,
  type PetSnapshot,
} from "../index.js";

export interface UseCursorPetVueResult {
  controller: Ref<CursorPetController | null>;
  snapshot: Ref<PetSnapshot | null>;
}

export function useCursorPet(options: CursorPetOptions = {}): UseCursorPetVueResult {
  const controller = ref<CursorPetController | null>(null);
  const snapshot = ref<PetSnapshot | null>(null);

  onMounted(() => {
    const ctrl = createCursorPet({
      ...options,
      onStateChange: (snap) => {
        snapshot.value = snap;
        options.onStateChange?.(snap);
      },
    });
    controller.value = ctrl;
    snapshot.value = ctrl.getSnapshot();
  });

  onUnmounted(() => {
    controller.value?.destroy();
    controller.value = null;
  });

  return { controller, snapshot };
}

interface CursorPetVueProps {
  skin: LoadedSkin | string;
  skinBaseUrl: string;
  mode: CursorMode;
  scale: number;
  volume: number;
  muted: boolean;
  language: LanguageCode;
  showBones: boolean;
  enabled: boolean;
}

interface VueSetupCtx {
  emit: (event: string, ...args: unknown[]) => void;
  expose: (exposed?: Record<string, unknown>) => void;
}

export const CursorPet = defineComponent({
  name: "CursorPet",
  props: {
    skin: {
      type: [String, Object] as unknown as () => LoadedSkin | string,
      default: "snowball",
    },
    skinBaseUrl: { type: String, default: "" },
    mode: { type: String as () => CursorMode, default: "companion" },
    scale: { type: Number, default: 64 },
    volume: { type: Number, default: 0.75 },
    muted: { type: Boolean, default: false },
    language: { type: String as () => LanguageCode, default: "vi" },
    showBones: { type: Boolean, default: false },
    enabled: { type: Boolean, default: true },
  },
  emits: ["statechange"],
  setup(props: CursorPetVueProps, { emit, expose }: VueSetupCtx) {
    const { controller, snapshot } = useCursorPet({
      skin: props.skin,
      skinBaseUrl: props.skinBaseUrl,
      mode: props.mode,
      scale: props.scale,
      volume: props.volume,
      muted: props.muted,
      language: props.language,
      showBones: props.showBones,
      enabled: props.enabled,
      onStateChange: (snap) => emit("statechange", snap),
    });

    watch(() => props.skin, (val) => val && void controller.value?.setSkin(val));
    watch(() => props.mode, (val) => controller.value?.setMode(val));
    watch(() => props.scale, (val) => controller.value?.setScale(val));
    watch(() => props.volume, (val) => controller.value?.setVolume(val));
    watch(() => props.muted, (val) => controller.value?.setMuted(val));
    watch(() => props.language, (val) => controller.value?.setLanguage(val));
    watch(() => props.showBones, (val) => controller.value?.setShowBones(val));
    watch(() => props.enabled, (val) => controller.value?.setEnabled(val));

    expose({ controller, snapshot });
    return () => null;
  },
});

export default CursorPet;
