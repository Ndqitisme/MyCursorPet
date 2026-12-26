# `@mycursorpet/web`

Universal Web/App SDK for **MyCursorPet** — zero runtime dependencies, `< 30 KB` gzipped IIFE bundle, isolated Shadow DOM HiDPI Canvas, deterministic 17-state machine (100% parity with `packages/core-spec`), 20-bone 2.5D rig renderer (`Show bones`), sprite atlas renderer, Web Audio engine, and pure-JS `.petpack` ZIP loader.

## 1-Line HTML Embed (Any Website)

```html
<script
  src="./dist/mycursorpet.iife.js"
  data-skin="snowball"
  data-skin-base="/skins"
  data-mode="companion"
  data-size="64"
  data-sound="true"
  data-lang="vi"
></script>
```

Emergency shortcut: press **`Ctrl + Alt + Shift + P`** at any time to toggle the pet and immediately restore the native OS cursor if Replace Mode was enabled.

## JavaScript / TypeScript (ESM)

```ts
import { createCursorPet, loadSkinFromZip } from "@mycursorpet/web";

const pet = createCursorPet({
  skin: "snowball",
  skinBaseUrl: "/skins",
  mode: "companion",
  scale: 64,
  volume: 0.75,
  language: "vi",
});

pet.setShowBones(true);
pet.triggerState("loading", { durationMs: 2500 });
pet.toggleToy(); // throw the skin's own toy from the pointer; call again to put it away
// Load custom .petpack archive:
// const custom = await loadSkinFromZip(fileBlob);
// await pet.setSkin(custom);
```

### Throwable toy

`toggleToy()` returns whether the toy is now on screen; `getSnapshot().toyPresent` reports the same, also after the user puts it away. In Companion mode the pet runs after the toy, bats it three times and returns to the pointer; in Replace mode the toy is not chased. The user can drag and throw it; a right click puts it away. Presses on the toy do not reach the page. While the toy is out it takes the place of a prop set with `setPropState()`.

## Web Component (`<cursor-pet>`)

```html
<cursor-pet skin="snowball" skin-base="/skins" mode="companion" size="64" lang="vi"></cursor-pet>
```

## React & Vue Wrappers

```tsx
// React (@mycursorpet/web/react)
import { CursorPet, useCursorPet } from "@mycursorpet/web/react";
<CursorPet skin="snowball" mode="companion" scale={64} language="vi" />;
```

```ts
// Vue 3 (@mycursorpet/web/vue)
import { CursorPet, useCursorPet } from "@mycursorpet/web/vue";
```

## Build & Verify

```powershell
pnpm --filter @mycursorpet/web build
pnpm --filter @mycursorpet/web test
```
