// Dev-only ambient typings for optional peerDependencies (never emitted to dist/)
declare module "react" {
  export function useEffect(effect: () => void | (() => void), deps?: readonly unknown[]): void;
  export function useRef<T>(initialValue: T): { current: T };
  export function useState<T>(initialState: T | (() => T)): [T, (value: T | ((prev: T) => T)) => void];
}

declare module "vue" {
  export interface Ref<T = unknown> {
    value: T;
  }
  export function ref<T>(value: T): Ref<T>;
  export function onMounted(fn: () => void): void;
  export function onUnmounted(fn: () => void): void;
  export function watch<T>(source: () => T, cb: (value: T, oldValue: T) => void): void;
  export function defineComponent<T extends Record<string, unknown>>(options: T): T;
}
