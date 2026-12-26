# MyCursorPet

Một chú thú cưng nhỏ chạy theo con trỏ chuột của bạn. Nó đi, chạy, ngồi, ngủ, vuốt ve, nhảy vồ, đuổi theo đồ chơi, và nhìn bạn khi bạn dừng tay.

Dùng được trên **Windows** (ứng dụng gốc, một file `.exe`), **macOS**, **trình duyệt Chrome / Edge** (tiện ích), và **mọi website** (thư viện JavaScript). Có sẵn 14 skin, và bạn có thể làm skin của riêng mình mà không cần sửa mã.

## Tính năng

- **17 trạng thái, 8 hướng:** đứng yên, đi, chạy, ngồi, nằm, ngủ, thức dậy, vươn vai, vẫy chân, kéo đồ chơi, lăn, kêu, quay người, ngã quay, v.v.
- **7 động tác phụ** khi rảnh: vuốt ve, rửa mặt, nhồi chân, gãi tai, ngó con bọ, nhảy vồ, giật mình.
- **Đồ chơi ném được** (Windows): ném đồ chơi, thú cưng đuổi theo rồi quay về.
- **Hai chế độ con trỏ:**
  - *Companion* (mặc định): giữ nguyên mũi tên hệ thống, thú cưng chạy cạnh bên.
  - *Replace*: thay hẳn con trỏ bằng thú cưng.
- **Nhẹ và không cản trở:** chuột đi xuyên qua thú cưng, không cần quyền Admin, bản Windows dùng khoảng 35–40 MB RAM. Thú cưng tự mờ khi bạn gõ phím, tự ẩn khi có ứng dụng toàn màn hình, và không hiện trong ảnh chụp hay video quay màn hình.
- **Tiếng Việt và tiếng Anh**, giao diện Sáng / Tối.

## Dùng nhanh

### Windows

Yêu cầu: Windows 10/11 (64-bit). Bản đóng gói một file không cần cài .NET.

Muốn tự đóng gói, cài [.NET 10 SDK](https://dotnet.microsoft.com/download) rồi chạy:

```powershell
dotnet publish apps/desktop-win/MyCursorPet.csproj -p:PublishProfile=win-x64
```

Kết quả là `dist/MyCursorPet.exe`. Bấm đúp để chạy, thú cưng nằm ở khay hệ thống (góc dưới bên phải). Chuột phải vào biểu tượng để đổi skin, cỡ, độ mờ, con trỏ đồ chơi, ném đồ chơi, khởi động cùng Windows.

Thêm skin riêng: chép thư mục skin hoặc tệp `.petpack` vào `%APPDATA%\MyCursorPet\skins\`, hoặc mở từ menu khay.

Nếu con trỏ bị kẹt sau khi tắt đột ngột, chạy `MyCursorPet.exe --restore-cursor`.

### Chrome / Edge

1. Cần Node.js 20+ và pnpm. Chạy `pnpm install` rồi `pnpm run build:sdk`.
2. Mở `chrome://extensions` (hoặc `edge://extensions`), bật **Developer mode**.
3. Chọn **Load unpacked** và trỏ tới thư mục `apps/extension`.
4. Bấm biểu tượng MyCursorPet trên thanh công cụ để đổi skin, đổi cỡ, bật/tắt theo từng trang hoặc nhập `.petpack`.

### Nhúng vào website

```html
<script
  src="/sdk/mycursorpet.iife.js"
  data-skin="muc"
  data-skin-base="/skins"
  data-mode="companion"
  data-size="64"
  data-lang="vi"
></script>
```

Cũng dùng được dưới dạng thẻ `<cursor-pet>`, gói npm `@mycursorpet/web`, hoặc component React / Vue. Thư viện dưới 30 KB (gzip), không chặn chuột và tự dừng khi tab bị ẩn. Xem [packages/web-sdk/README.md](packages/web-sdk/README.md).

### macOS

Yêu cầu: macOS 13+ và Swift 5.9+.

```bash
cd apps/desktop-mac
swift run MyCursorPet        # chạy ở thanh menu
./build.sh                   # đóng gói MyCursorPet.app
```

> Bản macOS được kiểm bằng CI (`macos-15`) nhưng chưa được thử kỹ trên nhiều máy Mac thật. Nếu gặp lỗi, mời mở issue.

### Studio (thử và làm skin trên web)

```bash
pnpm install
pnpm dev        # mở http://localhost:5173
```

Studio có 3 tab: **Sân chơi** (thử thú cưng, đổi skin, tạo skin từ một ảnh hoặc emoji), **Bảng khung hình** (xem toàn bộ hoạt cảnh) và **Cơ chế** (xem từng khung, hiện khung xương).

## Phím tắt khẩn cấp

Bật/tắt thú cưng và trả lại con trỏ gốc ngay lập tức:

| Nền tảng | Phím tắt |
|---|---|
| Web, Studio, Extension, Windows | `Ctrl + Alt + Shift + P` |
| macOS | `⌃ ⌥ ⌘ P` |

## Skin có sẵn

| Skin | Ghi chú |
|---|---|
| `muc`, `com`, `dau`, `khoai`, `que` | Nhân vật gốc của dự án: mèo mực, thỏ, chó, gấu, cáo |
| `mochi-cat` | Mèo Mochi |
| `paw-*` (7 con mèo) | Lấy từ [PawCursor](https://github.com/miniongk/PawCursor) |
| `snowball` | Fan tribute, chỉ dùng cá nhân (xem phần Bản quyền) |

## Tạo skin riêng

- **Nhanh nhất:** trong Studio chọn *Bộ skin → Tạo skin từ ảnh hoặc emoji*, rồi bấm **Tải .petpack**. Tệp này dùng được trên Windows, macOS và tiện ích.
- **Nhân vật dựng bằng thông số** (màu, tai, đuôi, hoa văn): thêm một mục vào `CHARACTERS` trong `tools/pet-forge/build_muc.py`, rồi chạy `python tools/pet-forge/build_muc.py <id>`.
- **Làm đầy đủ từ ảnh nguồn:** dùng `tools/pet-forge` (Python 3.11+, `Pillow`, `numpy`, `opencv-python`) để tách nền, đóng atlas, tạo âm thanh và kiểm tra trên 4 màu nền.

Chuẩn gói skin `.petpack` được mô tả trong [docs/SKIN-SPEC.md](docs/SKIN-SPEC.md).

## Dành cho người phát triển

```text
packages/core-spec    Hợp đồng chung: JSON Schema, máy trạng thái, bộ test mẫu
packages/web-sdk      @mycursorpet/web (Shadow DOM + canvas, ESM / IIFE, React, Vue)
apps/studio           Studio 3 tab
apps/extension        Tiện ích Chrome / Edge (Manifest V3)
apps/desktop-win      Ứng dụng Windows (.NET 10, Win32 thuần)
apps/desktop-mac      Ứng dụng macOS (Swift / AppKit)
skins/                Các gói skin
tools/pet-forge       Công cụ Python tạo skin
tools/pawcursor-import  Chuyển mèo PawCursor thành gói skin
docs/                 Chuẩn skin và hệ thiết kế Studio
```

Cả bốn ứng dụng dùng chung một máy trạng thái trong `packages/core-spec`, nên thú cưng hành xử giống nhau trên mọi nền tảng.

Chạy kiểm tra:

```bash
pnpm run test:spec    # kiểm tra schema và bộ test của máy trạng thái
pnpm test             # test JS/TS (core-spec, web-sdk)
pnpm run test:win     # chạy cùng bộ test trên lõi C# (Windows)
pnpm run smoke:win    # mở cửa sổ phủ thật, đo RAM và FPS (Windows)
python tools/pet-forge/test_pet_forge.py
```

Chi tiết từng ứng dụng: [Windows](apps/desktop-win/README.md) · [macOS](apps/desktop-mac/README.md) · [Extension](apps/extension/README.md).

Dùng `pet-forge` với Gemini cần biến môi trường `GEMINI_API_KEY` đặt ở máy bạn. Đừng ghi khóa này vào mã hay commit lên kho.

## Bản quyền

- **Mã nguồn** và các skin gốc (`muc`, `com`, `dau`, `khoai`, `que`, `mochi-cat`): giấy phép **MIT**.
- **Skin `paw-*` và con trỏ đồ chơi trên Windows:** từ [PawCursor](https://github.com/miniongk/PawCursor), giấy phép **MIT**, © 2026 miniongk. Khi phân phối lại, giữ nguyên [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) và `LICENSE.txt` trong từng gói.
- **Skin `snowball`:** nhân vật Snowball thuộc bản quyền Illumination / Universal (*The Secret Life of Pets*). Gói này chỉ dành cho nhu cầu cá nhân, không dùng thương mại. Nếu bạn phát hành lại, hãy đổi skin mặc định sang `muc` hoặc skin gốc khác và bỏ `skins/snowball/`.

---

## English

**MyCursorPet** is a small pet that follows your mouse cursor. It walks, runs, sits, sleeps, chases toys and reacts to what you do. It runs as a native **Windows** app (single `.exe`), a native **macOS** app, a **Chrome / Edge** extension, and a **JavaScript library** for any website. 14 skins are included, and you can create your own without writing code.

- **Windows:** `dotnet publish apps/desktop-win/MyCursorPet.csproj -p:PublishProfile=win-x64` produces a self-contained `dist/MyCursorPet.exe` (Windows 10/11 x64, no .NET install needed, no Admin rights). The pet lives in the system tray.
- **Chrome / Edge:** run `pnpm install && pnpm run build:sdk`, then *Load unpacked* on `apps/extension`.
- **Website:** `<script src="/sdk/mycursorpet.iife.js" data-skin="muc" data-skin-base="/skins" data-lang="en"></script>`
- **macOS (13+):** `cd apps/desktop-mac && ./build.sh` (CI-tested on `macos-15`, not yet widely tested on real Macs).
- **Studio:** `pnpm dev` opens a web playground where you can try skins and create one from an image or emoji.
- **Emergency toggle** (restores the normal cursor): `Ctrl+Alt+Shift+P` on Web / Extension / Windows, `Ctrl+Opt+Cmd+P` on macOS.
- **Licenses:** code and original skins are MIT. The `paw-*` cats and toy pointers come from [PawCursor](https://github.com/miniongk/PawCursor) (MIT, © 2026 miniongk, see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)). `snowball` is a fan tribute for personal use only. Remove it and use `muc` as the default if you redistribute.
