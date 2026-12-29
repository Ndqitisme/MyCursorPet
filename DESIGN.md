# Hệ thống thiết kế dự án: MyCursorPet 3D

## 1. Hướng phong cách & Hệ thống tham chiếu
- **Hướng đã chọn:** **Ứng dụng Mac ấm áp (Warm Tactile Mac App)** — một phong cách thống nhất xuyên suốt bảng điều khiển `StudioWindow` (Windows) và các trang web đồng hành (`web/wwwroot/index.html`, `web/wwwroot/donate.html`). Yên tĩnh, rõ ràng, phản hồi tức thì, không màu mè hay khuôn mẫu AI.
- **Hệ thống tham chiếu:** Apple HIG (macOS System Settings) kết hợp tính minh bạch thông tin thanh toán của Wise và Stripe.
- **Sản phẩm thật dùng để đối chiếu:**
  1. macOS System Settings (nhóm thẻ bo góc rõ ràng, dòng key–value đều nhịp, tương phản chữ chính/phụ sắc nét).
  2. Stripe / Linear billing & bank detail sheets (số tài khoản và mã SWIFT hiển thị `tabular-nums`, sao chép 1 chạm giữ đúng chuỗi gốc, không rải khung dư thừa).
  3. Wise bank transfer details (phân tách rạch ròi chuyển khoản nội địa và chuyển khoản quốc tế SWIFT bằng bộ chuyển phân đoạn trượt mượt).
- **5 điểm cụ thể học từ mẫu thật:**
  1. Mỗi dòng thông tin key–value cao tối thiểu `44px`, phân cách bằng đường kẻ ngang mảnh `1px`, tuyệt đối không kẻ lưới dọc gây rối mắt.
  2. Nhãn phụ đạt tỷ lệ tương phản an toàn trên cả Sáng/Tối (`#6B5F57` trên `#FFFDFB` và `#A8A2B4` trên `#262430`), chữ chính đậm rõ, số tài khoản/mã SWIFT dùng `tabular-nums` + monospace.
  3. Hai lớp bề mặt phân cấp bằng độ sáng nền và viền mảnh `1px` trước khi dùng bóng mềm rất nhẹ — trên nền tối, lớp càng nổi càng sáng hơn (`#18171D` → `#22202A` → `#2C2A36`).
  4. Mỗi màn hình có đúng **1 nút chính** mang màu nhấn thương hiệu; hành động phụ dùng nền trung tính có viền mảnh, không phóng to nút để tạo phân cấp.
  5. Mã QR luôn nằm trong khung nền trắng tinh `#FFFFFF` có vùng đệm yên tĩnh (*quiet zone*) chuẩn ISO dù giao diện đang bật Chế độ Tối, đảm bảo mọi camera ngân hàng quét được ngay.
- **Khoảnh khắc đáng nhớ duy nhất:** **Sao chép 1 chạm không giật khung** — bấm sao chép bất kỳ trường thông tin nào hoặc sao chép toàn bộ, biểu tượng chuyển thành dấu tích xác nhận màu xanh lá (`150ms`), hàng tương ứng ánh nhẹ trạng thái đã chép, đồng thời thông báo `aria-live` mà không làm nhảy bố cục (`CLS = 0`).

## 2. Chữ (tối đa 2 phông, 6 cỡ, 3 độ đậm — đủ dấu tiếng Việt)
- **Phông chữ:**
  - Giao diện & nội dung: `"Segoe UI", system-ui, -apple-system, BlinkMacSystemFont, sans-serif` (tự có trên Windows/macOS, đầy đủ dấu tiếng Việt tổ hợp `ệ`, `ộ`, `ữ`, `ẳ`, không phụ thuộc CDN ngoài khi chạy ngoại tuyến; trên Windows `StudioWindow` đổi theo `Locale.FontFamily` của 20 ngôn ngữ).
  - Mã số tài khoản & SWIFT: `ui-monospace, "Cascadia Mono", Consolas, monospace` bật `font-variant-numeric: tabular-nums`.
- **Thang cỡ chữ & độ đậm (400 / 600 / 700):**
  - Tiêu đề trang (H1): `28px–32px` / `line-height: 1.25` / `700` / `letter-spacing: -0.015em` (chừa khoảng cho dấu tiếng Việt).
  - Tiêu đề khối (H2): `16px–18px` / `line-height: 1.35` / `700`.
  - Nội dung chính & giá trị trường: `15px–16px` / `line-height: 1.5` / `600` (giá trị) hoặc `400` (mô tả).
  - Nhãn trường & chữ phụ: `13px–14px` / `line-height: 1.45` / `400–600`.
  - Chú thích nhỏ (StudioWin GDI+ / badge): `>= 12px` trên web (`10.2–12px` logic scaled DPI trong Studio).

## 3. Màu sắc (sáng & tối thiết kế riêng, đồng bộ Warm Amber của MyCursorPet)
- **Nền Sáng (Warm Ivory):**
  - Nền trang (`--bg`): `#F8F6F1`
  - Bề mặt nổi / thẻ (`--surface`): `#FFFDFB`
  - Bề mặt chìm / phân đoạn (`--surface-subtle`): `#F1ECE4`
  - Chữ chính (`--ink`): `#26201C`
  - Chữ phụ (`--muted`): `#685D55` (tương phản `>= 5.8:1` trên `#FFFDFB`)
  - Viền mảnh (`--border`): `#E2D9CE`
  - Màu nhấn duy nhất (`--accent`): `#B84D14` (tương phản `>= 5.1:1` với chữ trắng `#FFFFFF`), nền nhấn nhạt `--accent-soft`: `#FFF0E3`, chữ nhấn `--accent-ink`: `#FFFFFF`
- **Nền Tối (Warm Charcoal — không đảo màu tự động):**
  - Nền trang (`--bg`): `#18171D`
  - Bề mặt nổi / thẻ (`--surface`): `#22202A`
  - Bề mặt chìm / phân đoạn (`--surface-subtle`): `#2C2A36`
  - Chữ chính (`--ink`): `#F3EFEA`
  - Chữ phụ (`--muted`): `#B2AABF` (tương phản `>= 6.6:1` trên `#22202A`)
  - Viền mảnh (`--border`): `#3A3747`
  - Màu nhấn duy nhất (`--accent`): `#F2984A` (dịu hơn trên nền tối), chữ trên nút nhấn `--accent-ink`: `#1E150D` (tương phản `>= 7.9:1`), nền nhấn nhạt `--accent-soft`: `#3A2B20`
- **Màu trạng thái (luôn kèm chữ hoặc biểu tượng):**
  - Xác nhận đã sao chép (`--ok`): Sáng `#147A4B` (nền `#E7F7EF`) · Tối `#4ADE80` (nền `#173326`).
  - Cảnh báo / Lỗi (`--danger`): Sáng `#C53030` · Tối `#F87171`.
- **Đồng bộ 3 chủ đề Studio (Windows):** Warm Amber (`#EA7E36`), Red Yarn (`#C23A54`), Golden Cat (`#E5B437`) dùng chung `GetThemeColors` trong `src/StudioWindow.cs`.

## 4. Khoảng cách, Bo góc & Chiều sâu
- **Nhịp khoảng cách (bội số của 4):** trong một nhóm `8px / 12px` · đệm thẻ `20px / 24px` · giữa các nhóm `24px / 32px` · giữa các phần `48px`.
- **Ba mức bo góc:** nhỏ `8px` (nút nhỏ, ô sao chép) · vừa `12px` (thanh phân đoạn, thẻ con) · lớn `16px` (thẻ chính). Góc trong = `max(0, góc ngoài − khoảng đệm)`.
- **Chiều sâu:** phân lớp bằng độ sáng nền và viền `1px solid var(--border)`, bóng đổ mềm 2 lớp cùng hướng sáng từ trên xuống chỉ áp dụng cho thẻ nổi ở nền sáng (`0 1px 2px rgba(38,32,28,.05), 0 8px 24px rgba(38,32,28,.04)`). Không dùng kính mờ trên thẻ dữ liệu.

## 5. Chuyển động
- **Đường cong dùng chung:**
  - Chuyển trạng thái / vệt trượt tab: `220ms cubic-bezier(0.22, 1, 0.36, 1)` (vào chậm dần).
  - Rê chuột / phản hồi màu: `150ms ease-out`.
  - Nhấn nút: `transform: scale(0.97)` phản hồi tức thì `< 100ms`.
- **Chế độ giảm chuyển động (`@media (prefers-reduced-motion: reduce)`):** bỏ toàn bộ chuyển động trượt/phóng, giữ đổi màu mờ ngắn `<= 100ms`.

## 6. Nguyên tắc thành phần chính & Nguyên liệu từ `kho-thanh-phan.md`
- **Bản web thuần không khung (Vanilla HTML/CSS/JS):** giữ đúng kiến trúc nhẹ tự đủ của `web/wwwroot/` (không kéo thêm bundler/framework cho 1 trang tĩnh), dùng biểu tượng SVG inline trích từ bộ **Lucide** (MIT), tự lưu trữ 100% không phụ thuộc trang ngoài lúc chạy.
- **Bản Windows (`StudioWindow.cs`):** vẽ trực tiếp bằng `GraphicsPath` GDI+ đồng bộ hệ biến `GetThemeColors` sẵn có, dùng bộ mã hóa `QrCodeEncoder` (ISO/IEC 18004) sẵn có trong `src/PinAndShare.cs` cho mã VietQR ngoại tuyến. Khung logic chuẩn `820×656` (vùng an toàn đáy `>= 14px`):
  - **Tab 0 (Look Studio):** 3 chế độ đổ bóng, 4 kiểu viền, hàng **Hoa văn** gồm 3 thẻ chân dung 3D mini (`CoatVariant 0..2`) xoay đồng bộ theo góc sân khấu `stageYaw` (bộ đệm bước góc 10° đảm bảo 60fps), cùng 3 hàng màu **Màu lông**, **Màu vân** và **Mắt**.
  - **Tab 2 → Phản ứng (9):** lưới 2 cột + hàng 9 toàn chiều rộng cho công tắc **Âm bước chân êm**, phía trên cặp nút **Bật tất cả** & **Trình diễn**.
  - **Tab 3 → Cài đặt → Chung:** đặt bộ chọn phân đoạn **Đội thú đồng hành (`1 / 2 / 3`, mặc định `1`)** ngay trong trang Chung; Tab 4 (Công cụ) dàn đều 2 nút **Ghi chú** & **Pomodoro** không trùng lặp.
- **Không dùng ký tự emoji thay biểu tượng** ở bất kỳ nút, nhãn hay thẻ nào.

| Hạng mục | Đã chọn | Nguồn & Phiên bản | Giấy phép & Nghĩa vụ ghi nguồn | Vì sao chọn |
|---|---|---|---|---|
| Bộ biểu tượng chính | Lucide (SVG inline) | lucide.dev (MIT) | MIT, không bắt buộc ghi nguồn giao diện | Nét mảnh `1.75px` đồng nhất, sắc nét trên cả Sáng/Tối, không phụ thuộc CDN |
| Mã hóa QR ngoại tuyến | `QrCodeEncoder` nội bộ + SVG xuất cùng ma trận | `src/PinAndShare.cs` (ISO/IEC 18004) | Nội bộ dự án | Một nguồn sự thật duy nhất giữa Studio Windows và trang web, không gọi API ngoài |
| Phông chữ | System UI Stack (`Segoe UI` / Apple system) + Monospace | Có sẵn trong HĐH | Hệ điều hành | Đủ dấu tiếng Việt, tải tức thì `0 KB`, nhất quán với ứng dụng Windows/macOS |
| Chuyển động | CSS transitions thuần | Trình duyệt gốc | Chuẩn web | Gọn nhẹ, đạt 60fps trên mọi thiết bị, tôn trọng `prefers-reduced-motion` |
