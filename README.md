# MyCursorPet

**Thú cưng con trỏ chuột đa nền tảng** (Web SDK · Studio 3 tab · Chrome/Edge Extension · Windows gốc · macOS gốc) sử dụng chung một **Hợp đồng lõi (`packages/core-spec`)** và chuẩn gói skin **`.petpack`** — có sẵn **14 skin**, thêm nhân vật mới **0 sửa code**.

- **17 trạng thái hành vi tất định** (`idle`, `walk`, `run`, `sit`, `loading`, `lie_down`, `sleep`, `wake_up`, `stretch`, `left_paw`, `right_paw`, `both_paws`, `drag_toy`, `roll`, `voice`, `purr_turn`, `spin_fall`) × **8 hướng** (lật gương chuẩn từ 5 góc `S/SW/W/NW/N`).
- **7 động tác phụ** vẽ chồng lên 17 trạng thái khi skin có khai báo: vuốt ve, rửa mặt, nhồi chân, gãi tai, ngó con bọ, nhảy vồ, giật mình.
- **2 chế độ con trỏ chuyển 1 chạm:** **Companion Mode** mặc định (giữ nguyên mũi tên hệ thống sắc nét, không click trượt) và **Replace Mode** kèm phím tắt khẩn cấp & cơ chế tự khôi phục con trỏ.
- **Song ngữ Việt / Anh** (mặc định Tiếng Việt) & hỗ trợ Sáng / Tối, tôn trọng `prefers-reduced-motion`.

---

## Mục lục nhanh

1. [Yêu cầu cài đặt](#1-yêu-cầu-cài-đặt)
2. [Chạy Studio 3 tab ngay trong 3 bước](#2-chạy-studio-3-tab-ngay-trong-3-bước)
3. [Nhúng vào bất kỳ Website hoặc Ứng dụng WebView nào](#3-nhúng-vào-bất-kỳ-website-hoặc-ứng-dụng-webview-nào)
4. [Cài Chrome / Edge Extension (MV3)](#4-cài-chrome--edge-extension-mv3)
5. [Chạy Ứng dụng Windows gốc (.NET 10)](#5-chạy-ứng-dụng-windows-gốc-net-10)
6. [Biên dịch & Chạy Ứng dụng macOS gốc (Swift / AppKit)](#6-biên-dịch--chạy-ứng-dụng-macos-gốc-swift--appkit)
7. [Tạo Skin `.petpack` mới 0 sửa code với `pet-forge`](#7-tạo-skin-petpack-mới-0-sửa-code-với-pet-forge)
8. [Phím tắt khẩn cấp & An toàn con trỏ](#8-phím-tắt-khẩn-cấp--an-toàn-con-trỏ)
9. [Cấu trúc Monorepo & Lệnh kiểm định](#9-cấu-trúc-monorepo--lệnh-kiểm-định)
10. [Bản quyền & Minh bạch phạm vi kiểm chứng](#10-bản-quyền--minh-bạch-phạm-vi-kiểm-chứng)
11. [English Quick Start](#11-english-quick-start)

---

## 1. Yêu cầu cài đặt

| Thành phần | Yêu cầu tối thiểu |
|---|---|
| Web SDK, Studio, Extension, Core Spec | **Node.js 20+** (đã kiểm trên Node 26) và **pnpm** (`pnpm@12`) |
| Ứng dụng Windows gốc (`apps/desktop-win`) | **Windows 10/11** + **.NET 10 SDK** (không cần quyền Admin khi chạy) |
| Ứng dụng macOS gốc (`apps/desktop-mac`) | **macOS 13 (Ventura)+** + **Swift 5.9+** (`xcode-select --install`) |
| Công cụ tạo skin (`tools/pet-forge`) | **Python 3.11+** + `Pillow`, `numpy`, `opencv-python` |

---

## 2. Chạy Studio 3 tab ngay trong 3 bước

Studio cung cấp đủ 3 tab tương tác: **Sân chơi (`Playground`)** (tệp `snowball.txt` có menu chuột phải, kéo thả cà rốt/cuộn len, thanh âm lượng, dock 12 hành động, hàng nút động tác phụ, bảng chọn skin, **tạo skin từ một ảnh hoặc emoji**, nạp `.petpack` kéo thả), **Bảng khung hình (`Sprite sheet`)** (tổng quan 17 hoạt cảnh, phóng lưới, kiểm 4 nền & đường chân đất `baselineY`), và **Cơ chế 1:1 (`Mechanism`)** (la bàn 8 hướng, tua từng khung, tốc độ `0.25x/0.5x/1x`, nút **`Hiện xương / Show bones`** 20 khớp thật).

```bash
# Bước 1: Cài thư viện cho toàn bộ workspace
pnpm install

# Bước 2: Chạy chế độ phát triển (mở http://localhost:5173)
pnpm dev
# hoặc chỉ chạy Studio:
pnpm run dev:studio

# Bước 3: Xây dựng bản phát hành sạch (SDK + Studio) và xem trước bản build
pnpm build
pnpm --filter @mycursorpet/studio preview
```

---

## 3. Nhúng vào bất kỳ Website hoặc Ứng dụng WebView nào

Gói **`@mycursorpet/web`** (`packages/web-sdk`) chạy bằng Shadow DOM + `<canvas>` HiDPI độc lập CSS, gói IIFE **< 30 KB gzipped**, xuyên chuột 100% (`pointer-events: none`), tự dừng khi ẩn tab hoặc bật `prefers-reduced-motion`, tương thích mọi website lẫn Electron / Tauri / WebView2 / WKWebView.

### Cách 1 — 1 dòng HTML `<script>`

```html
<script
  src="/sdk/mycursorpet.iife.js"
  data-skin="snowball"
  data-skin-base="/skins"
  data-mode="companion"
  data-size="64"
  data-sound="true"
  data-lang="vi"
></script>
```

### Cách 2 — Web Component `<cursor-pet>`

```html
<cursor-pet skin="snowball" skin-base="/skins" mode="companion" size="64" lang="vi"></cursor-pet>
```

### Cách 3 — JavaScript / TypeScript (`npm`) & React / Vue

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

// Bật khung xương 20 khớp hoặc nạp tệp .petpack tùy chỉnh:
pet.setShowBones(true);
// const customSkin = await loadSkinFromZip(fileBlob);
// await pet.setSkin(customSkin);
```

- **React:** `import { CursorPet, useCursorPet } from "@mycursorpet/web/react";`
- **Vue 3:** `import { CursorPet, useCursorPet } from "@mycursorpet/web/vue";`

Chi tiết API đầy đủ xem tại [packages/web-sdk/README.md](packages/web-sdk/README.md).

---

## 4. Cài Chrome / Edge Extension (MV3)

Mang 14 skin có sẵn hoặc bất kỳ tệp **`.petpack`** nào lên mọi trang web (Google, GitHub, YouTube, Figma...):

1. Xây dựng SDK để đồng bộ tệp bundle & tài sản skin vào Extension:
   ```bash
   pnpm run build:sdk
   ```
2. Mở **`chrome://extensions`** (Chrome) hoặc **`edge://extensions`** (Edge).
3. Bật **Developer mode (Chế độ nhà phát triển)** ở góc trên phải.
4. Chọn **Load unpacked (Tải tiện ích đã giải nén)** và trỏ đúng thư mục `apps/extension`.
5. Nhấn biểu tượng **MyCursorPet** trên thanh công cụ để đổi Skin, bật/tắt theo từng trang, chọn cỡ `48/64/96px`, bật **Show bones** hoặc nhập `.petpack`.

Chi tiết xem thêm tại [apps/extension/README.md](apps/extension/README.md).

---

## 5. Chạy Ứng dụng Windows gốc (.NET 10)

Ứng dụng thuần **C# .NET 10 + Win32 `UpdateLayeredWindow` + `RawInput(RIDEV_INPUTSINK)`** (không WebView2/Electron, RAM `< 40 MB`, không cần Admin, hỗ trợ đa màn hình tọa độ âm & HiDPI `PerMonitorV2`, xuyên chuột 100%).

```powershell
# 1. Biên dịch bản Release
dotnet build apps/desktop-win/MyCursorPet.csproj -c Release

# 2. Chạy ứng dụng khay hệ thống (System Tray — mặc định Companion Mode, Tiếng Việt)
apps/desktop-win/bin/Release/net10.0-windows/MyCursorPet.exe

# Đóng gói một file dist/MyCursorPet.exe chạy trên máy không cài .NET (Windows 10/11 x64)
dotnet publish apps/desktop-win/MyCursorPet.csproj -p:PublishProfile=win-x64

# 3. Kiểm tra 39/39 Golden Test Vectors trên lõi C# (không mở cửa sổ)
pnpm run test:win

# 4. Chạy smoke-test lớp phủ thật & đo RAM / FPS
pnpm run smoke:win

# 5. Khôi phục con trỏ hệ thống thủ công (khi cần)
apps/desktop-win/bin/Release/net10.0-windows/MyCursorPet.exe --restore-cursor
```

- Menu khay hệ thống có thêm: con trỏ đồ chơi (laser, cá, len, lông vũ, chuột), độ mờ, cỡ 128px, diễn động tác phụ, mờ đi khi gõ phím, ẩn khi có ứng dụng toàn màn hình, ẩn khỏi ảnh chụp và video quay màn hình, khởi động cùng Windows.
- Nạp thêm skin không sửa code: chép thư mục skin (hoặc mở `.petpack` từ menu khay hệ thống) vào `%APPDATA%\MyCursorPet\skins\`.
- Chi tiết kỹ thuật xem tại [apps/desktop-win/README.md](apps/desktop-win/README.md).

---

## 6. Biên dịch & Chạy Ứng dụng macOS gốc (Swift / AppKit)

Ứng dụng thuần **Swift 5.9+ / AppKit `NSPanel(.nonactivatingPanel)`** nổi trên mọi Space & ứng dụng Full-Screen, theo dõi chuột & click không đòi quyền Accessibility (cuộn chuột hạ cấp êm nếu chưa cấp quyền), đọc chung 100% thư mục `skins/` và `.petpack`.

```bash
cd apps/desktop-mac

# 1. Xác thực 39/39 Golden Test Vectors trên lõi Swift (không cần GUI)
swift run MyCursorPet --logictest ../../packages/core-spec/state-machine.tests.json

# 2. Kiểm tra nạp gói skin cục bộ
swift run MyCursorPet --validate-skins

# 3. Chạy ứng dụng thanh menu (Menu Bar)
swift run MyCursorPet

# 4. Đóng gói MyCursorPet.app & MyCursorPet-macOS.zip (Universal arm64 + x86_64; thêm --native để build nhanh trên máy hiện tại)
chmod +x build.sh
./build.sh
```

- CI tự động trên runner `macos-15` nằm tại [.github/workflows/ci-macos.yml](.github/workflows/ci-macos.yml).
- Chi tiết xem tại [apps/desktop-mac/README.md](apps/desktop-mac/README.md).

---

## 7. Tạo Skin `.petpack` mới 0 sửa code với `pet-forge`

Dây chuyền **`tools/pet-forge`** kết hợp **Nano Banana 3 (`gemini-nano-banana-3`, API `v1beta` RGBA gốc & tách lớp)** và hậu kỳ tự động (tách nền bảo vệ lông sáng, khử ám viền de-spill, cắt `alpha < 16 -> 0`, khóa `baselineY`, viền nhãn dán 2 lớp `#2A303C` + `#FFFFFF`, đóng `atlas.webp`/`atlas.png`, tổng hợp âm thanh WAV và kiểm định 4 nền).

```powershell
# 1. Ước lượng lượt gọi Nano Banana 3 (mặc định dry-run, chỉ gọi thật khi truyền --yes và đặt $env:GEMINI_API_KEY cục bộ)
python tools/pet-forge/cli.py estimate --single 16 --decomp 2 --layers 5

# 2. Hậu kỳ ảnh nguồn (từ Nano Banana 3 hoặc bộ ảnh nền đơn sắc #00FF00 / #6A32FF)
python tools/pet-forge/cli.py process --input skins/my-pet/raw --output skins/my-pet/processed --canvas 256 --baseline-y 224

# 3. Cắt bộ phận rig, đóng atlas & tạo âm thanh
python tools/pet-forge/cli.py parts --sheet skins/my-pet/raw/parts_sheet.png --out-dir skins/my-pet/rig/parts
python tools/pet-forge/cli.py pack --input-dir skins/my-pet/processed --out-dir skins/my-pet/atlas --frame-size 256 --baseline-y 224
python tools/pet-forge/cli.py sounds --skin snowball --out-dir skins/my-pet/sounds

# 4. Kiểm định ảnh 4 nền (#FFFFFF, #EDEDED, #1E1E1E, #000000 ở 48/64/192px)
python tools/pet-forge/cli.py qc skins/my-pet/processed --report skins/my-pet/preview/qc_report.json --proof skins/my-pet/preview/qc_4bg.png

# 5. Xác thực hợp đồng JSON (thoát mã 0 là sẵn sàng nạp trên Web / Win / Mac)
node packages/core-spec/validate.mjs --skin skins/my-pet
```

**Các cách khác, không cần vẽ từng khung:**

- **Từ một ảnh hoặc emoji:** mở Studio, chọn **Bộ skin → Tạo skin từ ảnh hoặc emoji**, hoặc thả ảnh vào cửa sổ. Bấm **Tải .petpack** để dùng gói trên Windows, macOS và tiện ích.
- **Nhân vật dựng bằng thông số** (màu, tai, đuôi, hoa văn, phụ kiện): thêm một mục vào `CHARACTERS` trong `tools/pet-forge/build_muc.py`, sau đó chạy `python tools/pet-forge/build_muc.py <id>`.
- **Mèo của PawCursor (MIT):** `python tools/pawcursor-import/build_pawcursor.py` chuyển 7 con mèo gốc thành gói skin.

Xem hướng dẫn song ngữ đầy đủ chuẩn đóng gói `.petpack` tại [docs/SKIN-SPEC.md](docs/SKIN-SPEC.md).

---

## 8. Phím tắt khẩn cấp & An toàn con trỏ

| Nền tảng | Phím tắt khẩn cấp (Bật/Tắt & Trả con trỏ gốc ngay) |
|---|---|
| Web SDK · Studio · Chrome/Edge Extension · Windows App | **`Ctrl + Alt + Shift + P`** |
| macOS App | **`Ctrl + Opt + Cmd + P`** (`⌃⌥⌘P`) |

- **Mặc định an toàn:** Mọi nền tảng khởi động ở **Companion Mode** (mũi tên OS luôn hiển thị chuẩn xác).
- **Bảo vệ Replace Mode:** Trên Windows có 3 lớp bảo vệ (bắt sự kiện thoát + phím tắt toàn cục + tiến trình `--watchdog` tự gọi `SPI_SETCURSORS` ngay cả khi bị tắt nóng `taskkill /F`). Trên macOS tự động gọi `NSCursor.unhide()` khi tắt, mở menu, thoát app hoặc nhận `SIGINT`/`SIGTERM`.

---

## 9. Cấu trúc Monorepo & Lệnh kiểm định

```text
MyCursorPet/
├── packages/
│   ├── core-spec/         # 3 JSON Schemas, state-machine.spec.json, 39 Golden Test Vectors, validate.mjs
│   └── web-sdk/           # @mycursorpet/web (Shadow DOM Canvas, IIFE < 30 KB gzip, ESM, React/Vue, .petpack ZIP)
├── apps/
│   ├── studio/            # Web Studio 3 tab (Playground · Sprite sheet · Mechanism + Show bones)
│   ├── extension/         # Chrome / Edge Manifest V3 Extension
│   ├── desktop-win/       # Ứng dụng Windows gốc (.NET 10 Win32 UpdateLayeredWindow + RawInput)
│   └── desktop-mac/       # Ứng dụng macOS gốc (Swift + AppKit NSPanel + Menu Bar)
├── skins/
│   ├── snowball/          # Snowball (17 hoạt cảnh × 8 hướng, cà rốt, tạ hồng, 12 WAV)
│   ├── mochi-cat/         # Mochi Cat (MIT)
│   ├── muc, com, dau, khoai, que/   # 5 nhân vật gốc của dự án (MIT): mèo mực, thỏ, chó, gấu, cáo
│   └── paw-*/             # 7 con mèo chuyển từ PawCursor (MIT, © 2026 miniongk)
├── tools/pawcursor-import/ # Chuyển mèo của PawCursor thành gói skin
├── tools/pet-forge/       # CLI Python: Nano Banana 3 driver, hậu kỳ RGBA/baseline/viền, QC 4 nền, tạo WAV
├── docs/                  # SKIN-SPEC.md (chuẩn .petpack) & DESIGN.md (hệ thiết kế Studio)
└── .github/workflows/     # ci-web-win.yml & ci-macos.yml
```

Chạy nhanh toàn bộ bài kiểm tự động từ thư mục gốc:

```bash
pnpm run test:spec                       # Xác thực 3 JSON Schemas + 39 Golden Test Vectors (372 assertions)
pnpm test                                # Chạy toàn bộ test JS/TS trong workspace (core-spec + web-sdk)
pnpm run test:win                        # Chạy 39/39 Golden Test Vectors trên lõi C# Windows
pnpm run smoke:win                       # Kiểm tra cửa sổ lớp phủ thật, RAM & FPS trên Windows
python tools/pet-forge/test_pet_forge.py # Kiểm tra toàn tuyến hậu kỳ, QC & tổng hợp âm thanh
```

---

## 10. Bản quyền & Minh bạch phạm vi kiểm chứng

### Bản quyền (Licensing & IP Notice)
- **Mã nguồn dự án & các skin gốc `mochi-cat`, `muc`, `com`, `dau`, `khoai`, `que`:** Phát hành theo giấy phép **MIT** — tự do sử dụng, tùy biến và phân phối.
- **Skin `paw-*` và hình con trỏ đồ chơi trên Windows:** lấy từ [PawCursor](https://github.com/miniongk/PawCursor), giấy phép **MIT**, © 2026 miniongk. Giữ nguyên [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) và `LICENSE.txt` trong từng gói khi phân phối lại.
- **Gói skin `snowball`:** Nhân vật *Snowball* thuộc bản quyền của Illumination / Universal (*The Secret Life of Pets*). Gói `skins/snowball/` chỉ dành cho **nhu cầu sử dụng cá nhân (`Personal-Use-Only`)**. Nếu phát hành công khai hoặc thương mại, hãy đặt `muc` hoặc skin gốc khác làm mặc định và tách gói `snowball` ra khỏi bản phát hành công khai.
- **Bảo mật khóa API:** Không bao giờ ghi `GEMINI_API_KEY` vào mã nguồn hay tệp trong kho; luôn truyền qua biến môi trường cục bộ.

### Giới hạn môi trường kiểm chứng (minh bạch)
- **Đã biên dịch, chạy thật & kiểm định trực tiếp trên Windows:** `core-spec`, `web-sdk` (IIFE/ESM), `studio` (Chromium headless đa khung nhìn & Sáng/Tối), `extension` (nạp thật vào Chrome, đổi skin, trang có CSP chặt), `pet-forge` + toàn bộ ảnh 14 skin, và `apps/desktop-win` (build Release, `--logictest`, `--smoke-test`, `--watchdog`).
- **Chưa kiểm mắt GUI trên phần cứng macOS thật:** Vì môi trường phát triển chạy Windows, `apps/desktop-mac` đã được rà soát tĩnh chặt chẽ theo chuẩn AppKit và đính kèm workflow [`.github/workflows/ci-macos.yml`](.github/workflows/ci-macos.yml) (`macos-15`); việc biên dịch Swift thực tế và kiểm trải nghiệm Spaces / Full-Screen / Retina cần chạy trên máy Mac thật hoặc GitHub Actions `macos-15`.

---

## 11. English Quick Start

**MyCursorPet** is a cross-platform cursor pet ecosystem (Web SDK, 3-tab Studio, Chrome/Edge MV3 Extension, native .NET 10 Windows app, and native Swift/AppKit macOS app) powered by a single deterministic 17-state contract (`packages/core-spec`) and zero-code `.petpack` skins.

```bash
# Install & launch the 3-tab Studio (http://localhost:5173)
pnpm install
pnpm dev

# Build Web SDK (< 30 KB gzipped IIFE) + Studio, and run all automated checks
pnpm build
pnpm test
pnpm run test:win
pnpm run smoke:win
```

- **1-line Web embed:** `<script src="/sdk/mycursorpet.iife.js" data-skin="snowball" data-skin-base="/skins" data-mode="companion" data-size="64" data-lang="en"></script>`
- **Chrome/Edge Extension:** Run `pnpm run build:sdk`, then Load unpacked `apps/extension` in `chrome://extensions`.
- **Windows:** `dotnet build apps/desktop-win/MyCursorPet.csproj -c Release` and launch `MyCursorPet.exe` (no Admin required, `< 40 MB` RAM).
- **macOS (13+):** `cd apps/desktop-mac && chmod +x build.sh && ./build.sh` *(note: macOS GUI verification requires real macOS hardware or the `macos-15` CI runner)*.
- **Create custom skins (zero code):** in Studio choose *Skins → Create from image or emoji*, or see [docs/SKIN-SPEC.md](docs/SKIN-SPEC.md) and `tools/pet-forge/cli.py`.
- **Emergency cursor toggle & restore:** `Ctrl+Alt+Shift+P` (Web/Extension/Windows) · `Ctrl+Opt+Cmd+P` (macOS).
- **License note:** Core toolchain, `mochi-cat`, `muc`, `com`, `dau`, `khoai` and `que` are **MIT**; the `paw-*` cats and the Windows toy pointers come from PawCursor (**MIT**, © 2026 miniongk, see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)); `snowball` is strictly **Personal-Use-Only** (fan tribute; swap the default skin to `muc` or another original character for public redistribution).
