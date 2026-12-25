# MyCursorPet Browser Extension (Chrome / Edge MV3)

Mang **Snowball**, **Mochi Cat** (đóng gói sẵn trọn bộ 2.5D WebP + Rig + âm thanh) hoặc bất kỳ gói **`.petpack`** nào lên mọi trang web (Google, GitHub, YouTube, Figma...) mà không cản một cú nhấp chuột nào.

## Cài đặt 1 bước (Load Unpacked — Chrome & Edge)

### Tiếng Việt
1. Xây dựng gói SDK trước (tự đồng bộ tệp `vendor/mycursorpet.iife.js` và gói skin WebP `skins/snowball/` + `skins/mochi-cat/`):
   ```powershell
   pnpm --filter @mycursorpet/web build
   ```
2. Mở **`chrome://extensions`** (Google Chrome) hoặc **`edge://extensions`** (Microsoft Edge).
3. Bật công tắc **Developer mode (Chế độ nhà phát triển)** ở góc trên phải.
4. Bấm **Load unpacked (Tải tiện ích đã giải nén)** và chọn đúng thư mục:
   ```text
   apps/extension
   ```
5. Ghim biểu tượng **MyCursorPet** lên thanh công cụ trình duyệt để đổi Skin (`Snowball`, `Mochi Cat`), chế độ **Đồng hành / Thay con trỏ**, cỡ `48/64/96px`, âm lượng, bật/tắt theo từng trang web, bật **Show bones**, hoặc nạp tệp **`.petpack`** tùy chỉnh (hỗ trợ tới `20 MB` qua IndexedDB).

> **Lưu ý thông minh:** Tiện ích tự phát hiện nếu trang web (như MyCursorPet Studio) đã nhúng sẵn SDK và tự tránh chồng 2 thú cưng.  
> **Phím tắt khẩn cấp:** Nhấn **`Ctrl + Alt + Shift + P`** bất kỳ lúc nào để ẩn/hiện thú cưng và khôi phục ngay con trỏ hệ thống nếu đang bật chế độ Thay con trỏ.

### English
1. Build `@mycursorpet/web` (automatically syncs `vendor/mycursorpet.iife.js` and lightweight WebP skins into `apps/extension/skins/`):
   ```powershell
   pnpm --filter @mycursorpet/web build
   ```
2. Navigate to **`chrome://extensions`** (Chrome) or **`edge://extensions`** (Edge).
3. Toggle **Developer mode** ON.
4. Click **Load unpacked** and select `apps/extension`.
5. Click the **MyCursorPet** toolbar icon to switch bundled 2.5D skins, toggle Companion/Replace mode, adjust size/volume, disable per-site, toggle Show Bones, or import custom `.petpack` ZIPs (up to `20 MB` via IndexedDB).
