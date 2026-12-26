# MyCursorPet Browser Extension (Chrome / Edge MV3)

Mang 14 skin đóng gói sẵn hoặc bất kỳ gói **`.petpack`** nào lên mọi trang web (Google, GitHub, YouTube, Figma...) mà không cản một cú nhấp chuột nào.

## Cài đặt 1 bước (Load Unpacked — Chrome & Edge)

### Tiếng Việt
1. Xây dựng gói SDK trước (tự đồng bộ tệp `vendor/mycursorpet.iife.js` cùng các gói skin WebP và danh sách `skins/index.json`):
   ```powershell
   pnpm --filter @mycursorpet/web build
   ```
2. Mở **`chrome://extensions`** (Google Chrome) hoặc **`edge://extensions`** (Microsoft Edge).
3. Bật công tắc **Developer mode (Chế độ nhà phát triển)** ở góc trên phải.
4. Bấm **Load unpacked (Tải tiện ích đã giải nén)** và chọn đúng thư mục:
   ```text
   apps/extension
   ```
5. Ghim biểu tượng **MyCursorPet** lên thanh công cụ trình duyệt để đổi skin, chế độ **Đồng hành / Thay con trỏ**, cỡ `48/64/96px`, âm lượng, bật/tắt theo từng trang web, bật **Show bones**, hoặc nạp tệp **`.petpack`** tùy chỉnh (hỗ trợ tới `20 MB` qua IndexedDB).

   Nút **Ném đồ chơi** ném món đồ chơi của skin vào trang đang mở: thú cưng đuổi theo, vờn vài cái rồi quay lại con trỏ. Kéo và thả đồ chơi để ném tiếp; bấm lại nút hoặc bấm chuột phải vào đồ chơi để cất. Ở chế độ Thay con trỏ, thú cưng không đuổi theo.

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

   **Throw toy** throws the skin's own toy onto the open page: the pet runs after it, bats it a few times and returns to the pointer. Drag and release the toy to throw it again; press the button again or right-click the toy to put it away. In Replace mode the pet does not chase it.
