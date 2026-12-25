# Hệ thống Thiết kế Dự án: MyCursorPet Studio

> Tài liệu chuẩn hóa hệ thống giao diện cho `apps/studio/` theo quy chuẩn thiết kế giao diện (`quy-chuan.md` và `kho-thanh-phan.md`). Mọi biến CSS trong `apps/studio/src/styles/tokens.css` ánh xạ 1–1 từ bảng giá trị bên dưới.

---

## 1. Hướng phong cách & Mẫu đối chiếu

- **Hướng đã chọn (1 hướng duy nhất):** **Ứng dụng Mac yên tĩnh, sáng sạch** (Quiet, Crisp macOS Utility App) — tập trung toàn bộ sự chú ý vào thú cưng 2.5D và các đạo cụ tương tác, loại bỏ hoàn toàn trang trí thừa.
- **Sản phẩm thật dùng để đối chiếu:**
  1. **Cat cursor Studio** ([sample1.mp4](../references/sample1.mp4)) — sân chơi tương tác kèm file Finder, bảng sprite sheet 2 cột phóng 4×4 và sân khấu xoay `Mechanism` + `Show bones`.
  2. **小羊小虎 Desktop Pet Demo** ([sample2.mp4](../references/sample2.mp4)) — chế độ Companion giữ con trỏ gốc, thanh dock 12 hành động gọn ở đáy và cụm chuyển skin bằng ảnh đại diện ở góc trên phải.
  3. **macOS Sequoia Finder & System Settings** — phân tầng nền xám mát nhẹ, menu ngữ cảnh kính mờ bo góc chuẩn, cửa sổ ghi chú 3 nút đèn giao thông, tương tác bàn phím mạch lạc.
- **5 điểm cụ thể học từ mẫu thật:**
  1. **Sân khấu chiếm > 78% diện tích màn hình:** Nền canvas phẳng sạch `#F2F2F4` (không thẻ bóng lồng nhau, không đường kẻ dọc thừa), mọi điều khiển thu gọn thành thanh đầu trang cao `56px` và thanh dock đáy gọn không che tầm di chuột.
  2. **Chỉ dùng 1 màu nhấn vàng mật ong (`#F5B731`) có chữ tối `#181A1F`:** Vòng oval sáng dưới ô hành động đang chạy, nút hoạt cảnh đang chọn, hướng la bàn, tốc độ `1x` và nút `Hiện xương` đều dùng cùng một sắc vàng ấm đồng nhất (tương phản `9,9:1` với chữ tối).
  3. **Thanh chuyển 3 tab dạng viên thuốc trượt (`Segmented Control`):** Nằm trong khay xám nhẹ `#E5E6EB`, viên thuốc trắng `#FFFFFF` nổi nhẹ trượt mượt theo tab đang chọn (`220ms`), dễ quét trong 1 ánh nhìn.
  4. **Cụm điều khiển `Mechanism` chia đúng 3 vùng cân bằng:** Trái là la bàn 8 hướng (`3×3` nút tròn `36×36px`), giữa là nút điều khiển khung (`<`, `||/▶`, `>`), thanh trượt `Khung X / N` (`tabular-nums`) và 3 nút tốc độ (`0.25x`, `0.5x`, `1x`), phải là nút `Hiện xương` + thẻ thông số gọn.
  5. **Độ tương phản nhân vật lông trắng (Snowball):** Kết hợp 4 nền kiểm chứng (`#FFFFFF`, `#EDEDED`, `#1E1E1E`, `#000000`) trong tab `Bảng khung hình` để nhìn rõ viền than `#2A303C` + viền nhãn dán `#FFFFFF` ở cỡ thật `48px / 64px / 128px`.
- **Khoảnh khắc đáng nhớ duy nhất của sản phẩm:** Thao tác tương tác trực tiếp với thú cưng trên sân chơi (ném củ cà rốt bật tường cho Snowball đuổi tha, kéo thanh âm lượng kích bong bóng thoại `"FLUFFY!"`, hoặc bấm `Hiện xương` tại `Cơ chế 1:1` thấy ngay bộ khung 20 khớp đa màu chuyển động sống động theo 8 hướng).
- **Chống khuôn mẫu AI (`GD2`):** Tuyệt đối không dùng dải màu tím–xanh, không bọc mọi khối bằng thẻ bóng đổ giống nhau, không dùng ký tự emoji làm nút điều khiển, không dùng chữ hoa giãn rộng vô nghĩa.

---

## 2. Chữ (2 phông chính + 1 phông mã, tối đa 6 cỡ, 3 độ đậm — đủ dấu tiếng Việt `GD1`)

Kiểm chứng trực tiếp chuỗi dấu chồng tiếng Việt: **`ệ, ộ, ữ, ẳ, ờ, ủ, ỹ, ẵ`** — chữ không nhảy sang phông dự phòng và không bị cắt dấu trên/dưới.

- **Phông chính (UI / Nhãn / Nội dung):** `Be Vietnam Pro`, dự phòng `-apple-system, BlinkMacSystemFont, "Segoe UI", sans-serif` (tự đóng gói cục bộ qua `@fontsource/be-vietnam-pro`, độ đậm `400`, `500`, `600`, `700`).
- **Phông điểm nhấn thân thiện (Bong bóng thoại / Tên nhân vật):** `Nunito`, dự phòng `"Be Vietnam Pro", sans-serif` (tự đóng gói qua `@fontsource/nunito`, độ đậm `700`, `800`).
- **Phông mã & số đo (Hộp thoại Nhúng, thông số FPS/Khung):** `JetBrains Mono`, dự phòng `ui-monospace, SFMono-Regular, Menlo, Consolas, monospace` (tự đóng gói qua `@fontsource/jetbrains-mono`, độ đậm `500`).
- **Thang cỡ chữ & chiều cao dòng (6 mức, số liệu luôn bật `font-variant-numeric: tabular-nums`):**
  - `display` (Tiêu đề màn chi tiết / hộp thoại): `20px` · `line-height: 1.35` · `font-weight: 700` · `letter-spacing: -0.015em`
  - `heading` (Tiêu đề thương hiệu / mục): `16px` · `line-height: 1.4` · `font-weight: 600`
  - `body` (Nội dung chính, cửa sổ ghi chú): `15px` · `line-height: 1.55` · `font-weight: 400`
  - `control` (Nút bấm, tab, menu ngữ cảnh): `13px` · `line-height: 1.35` · `font-weight: 500`
  - `caption` (Nhãn dock hành động, thông số phụ): `12px` · `line-height: 1.35` · `font-weight: 500` (không nhỏ hơn `12px`)
  - `input-mobile` (Ô nhập/chọn trên di động `<= 768px`, chặn zoom tự động iOS `GD3`): `16px` · `line-height: 1.4`

---

## 3. Màu sắc (Sáng & Tối thiết kế riêng, không đảo màu — `GD8`)

Mọi cặp chữ/nền đều kiểm đạt chuẩn **WCAG AA >= 4,5:1** cho chữ thường và **>= 3:1** cho viền/biểu tượng.

### 3.1. Bảng màu Chế độ Sáng (`data-theme="light"`, mặc định)

| Biến CSS | Giá trị | Vai trò & Tương phản |
|---|---|---|
| `--bg-canvas` | `#F2F2F4` | Nền sân chơi & nền ứng dụng chính |
| `--bg-surface` | `#FFFFFF` | Bề mặt nổi: nút viên thuốc, cửa sổ ghi chú, thẻ khung, hộp thoại |
| `--bg-subtle` | `#E6E7EC` | Khay segmented control, nền nút rê chuột nhẹ, track thanh trượt |
| `--bg-glass` | `rgba(255, 255, 255, 0.84)` | Kính mờ thanh điều hướng, menu ngữ cảnh macOS (fallback `#FFFFFF`) |
| `--text-primary` | `#181A1F` | Chữ chính (tương phản `15,4:1` trên `#F2F2F4`, `17,4:1` trên `#FFFFFF`) |
| `--text-secondary` | `#555B68` | Chữ phụ, chú thích (tương phản `6,0:1` trên `#F2F2F4`, `6,8:1` trên `#FFFFFF`) |
| `--border-subtle` | `rgba(24, 26, 31, 0.09)` | Viền mảnh tách khối, không lạm dụng bóng |
| `--border-strong` | `rgba(24, 26, 31, 0.18)` | Viền khi rê chuột hoặc ô điều khiển |
| `--accent` | `#F5B731` | **Màu nhấn chính (Vàng mật ong):** vòng trạng thái đang chạy, nút/tab active |
| `--accent-hover` | `#E5A41F` | Rê chuột trên nút màu nhấn |
| `--accent-ink` | `#181A1F` | Chữ/biểu tượng nằm trên nền `--accent` (tương phản `9,9:1`) |
| `--accent-text` | `#8F5E00` | Chữ mang sắc vàng khi đặt trực tiếp trên nền sáng (tương phản `5,3:1`) |
| `--accent-soft` | `rgba(245, 183, 49, 0.24)` | Vầng sáng mềm quanh ô dock đang chạy |
| `--secondary` | `#F97316` | **Màu phụ Cà rốt:** điểm nhấn nhãn Snowball / đạo cụ (chữ trắng chỉ dùng ở badge đậm `#C2410C`, tương phản `5,2:1`) |
| `--focus-ring` | `#2563EB` | Vòng tiêu điểm bàn phím `focus-visible` rõ nét |

### 3.2. Bảng màu Chế độ Tối (`data-theme="dark"`, thiết kế riêng theo độ cao lớp)

Nguyên tắc: **Lớp càng nổi càng sáng hơn**, giảm phụ thuộc vào bóng đổ, màu nhấn dịu nhẹ hơn để không chói mắt.

| Biến CSS | Giá trị | Vai trò & Tương phản |
|---|---|---|
| `--bg-canvas` | `#14161B` | Nền sâu nhất của sân chơi |
| `--bg-surface` | `#1E2128` | Lớp nổi bậc 1: nút viên thuốc, thanh dock, khung sprite |
| `--bg-elevated` | `#262A34` | Lớp nổi bậc 2: cửa sổ ghi chú, hộp thoại Nhúng, menu chuột phải |
| `--bg-subtle` | `#2B303B` | Khay segmented control, trạng thái rê chuột, track thanh trượt |
| `--bg-glass` | `rgba(30, 33, 40, 0.86)` | Kính mờ cho thanh đầu trang & menu ngữ cảnh (fallback `#1E2128`) |
| `--text-primary` | `#F2F4F8` | Chữ chính (tương phản `15,8:1` trên `#14161B`, `13,8:1` trên `#1E2128`) |
| `--text-secondary` | `#A2AAB9` | Chữ phụ (tương phản `7,6:1` trên `#14161B`, `6,6:1` trên `#1E2128`) |
| `--border-subtle` | `rgba(255, 255, 255, 0.09)` | Viền sáng rất mảnh tạo sắc nét mép khối |
| `--border-strong` | `rgba(255, 255, 255, 0.18)` | Viền nút tương tác / ô nhập |
| `--accent` | `#EAB32E` | Vàng mật ong dịu cho nền tối |
| `--accent-hover` | `#F5C44B` | Rê chuột trên nút màu nhấn |
| `--accent-ink` | `#14161B` | Chữ/biểu tượng trên nền `--accent` (tương phản `9,6:1`) |
| `--accent-text` | `#F6C851` | Chữ màu nhấn trên nền tối `#1E2128` (tương phản `10,3:1`) |
| `--accent-soft` | `rgba(234, 179, 46, 0.22)` | Vầng sáng mềm quanh ô hành động |
| `--secondary` | `#FB923C` | Sắc cà rốt sáng dịu cho nền tối (tương phản `7,9:1` trên `#1E2128`) |
| `--focus-ring` | `#60A5FA` | Vòng tiêu điểm bàn phím `focus-visible` |

### 3.3. Màu trạng thái (luôn đi kèm biểu tượng Lucide & nhãn chữ)
- **Thành công:** Sáng `#15803D` / Tối `#4ADE80` (sao chép mã thành công, nạp `.petpack` hợp lệ).
- **Cảnh báo:** Sáng `#B45309` / Tối `#FBBF24` (chế độ Thay con trỏ kèm phím tắt khẩn cấp `Ctrl+Alt+Shift+P`, hoặc skin thiếu ảnh dự phòng).
- **Lỗi:** Sáng `#B91C1C` / Tối `#F87171` (tệp `.petpack` sai cấu trúc hoặc không đọc được).
- **Chọn Finder macOS:** `#0A66FF` chữ `#FFFFFF` (nhãn tệp `snowball.txt` khi chọn, mục đang rê trong menu ngữ cảnh).

---

## 4. Khoảng cách, Bo góc & Chiều sâu

- **Nhịp khoảng cách (bội số của `4px`):**
  - Rất khít: `4px` (`--space-1`)
  - Trong một nhóm: `8px` (`--space-2`) · `12px` (`--space-3`)
  - Đệm khối tiêu chuẩn: `16px` (`--space-4`) · `20px` (`--space-5`)
  - Giữa các nhóm độc lập: `24px` (`--space-6`) · `32px` (`--space-8`)
  - Khoảng thở giữa các phần lớn: `48px` (`--space-12`)
- **Ba mức bo góc + Quy tắc đồng tâm `góc trong = max(0, góc ngoài − khoảng đệm)`:**
  - Nhỏ (`--radius-sm`): `8px` — nút nhỏ, mục menu ngữ cảnh, ô mã nguồn.
  - Vừa (`--radius-md`): `12px` — thẻ khung sprite, cửa sổ ghi chú, menu ngữ cảnh (đệm `4px` → mục bên trong `8px`).
  - Lớn (`--radius-lg`): `16px` — hộp thoại Nhúng, cửa sổ Info, thẻ tổng quan (đệm `4px` → vùng con `12px`).
  - Viên thuốc (`--radius-pill`): `999px` — thanh 3 tab, 17 nút hoạt cảnh, nút tốc độ, la bàn 8 hướng, thanh âm lượng.
- **Chiều sâu & Kính mờ:**
  - Thứ tự ưu tiên: tách bằng sắc độ nền → viền mảnh `1px` → bóng nhiều lớp nhạt từ trên xuống (`--shadow-sm`, `--shadow-md`, `--shadow-window`).
  - **Chỉ** dùng `backdrop-filter: blur(18px) saturate(160%)` cho thanh đầu trang cố định, menu ngữ cảnh chuột phải và hộp thoại nổi. Không dùng kính mờ cho thẻ hay lưới khung hình.

---

## 5. Chuyển động

- **3 đường cong dùng chung toàn sản phẩm:**
  - Vào (`--ease-out`): `cubic-bezier(0.22, 1, 0.36, 1)` — chậm dần tự nhiên về cuối (`160–240ms`).
  - Ra (`--ease-in`): `cubic-bezier(0.4, 0, 1, 1)` — thoát nhanh hơn vào (`110–150ms`).
  - Vi tương tác lò xo (`--ease-spring`): `cubic-bezier(0.34, 1.32, 0.64, 1)` — dùng cho bật nảy vệt tab trượt, menu bung từ điểm nhấp, vầng dock hành động (`220–280ms`).
- **Chỉ chuyển động `transform` và `opacity`:** Không tạo chuyển động cho `width`/`height`/`margin` để giữ `60 FPS` và `CLS < 0.02`.
- **Phản hồi nhấn nút:** `transform: scale(0.97)` trong `< 100ms`.
- **Tuân thủ `prefers-reduced-motion: reduce`:** Mọi chuyển động trượt/phóng/nảy tắt hẳn, chỉ giữ mờ hiện ngắn `<= 120ms`; đồng thời đồng bộ cờ `reducedMotion` xuống động cơ thú cưng để không làm người dùng nhạy cảm bị choáng.

---

## 6. Nguyên liệu lấy từ `kho-thanh-phan.md`

| Hạng mục | Đã chọn | Nguồn & Phiên bản | Giấy phép & Nghĩa vụ ghi nguồn | Vì sao chọn |
|---|---|---|---|---|
| Nền móng hành vi | HTML5 Semantic + ARIA Dialog/Menu/Tablist thuần (TypeScript) | Chuẩn W3C WAI-ARIA | Mở / Không cần ghi nguồn | Dự án dùng Vite + Vanilla TypeScript không kéo React, đảm bảo gói nhẹ, nạp tức thì, kiểm soát 100% tiêu điểm bàn phím `Esc`/`Tab`/mũi tên |
| Bộ biểu tượng chính | **Lucide** (`lucide` / SVG nét `1.75px`) | `lucide.dev` (`^0.511.0`) | **ISC License** (tự do thương mại, không bắt buộc ghi nguồn giao diện) | Đúng chuẩn `kho-thanh-phan.md` §4: nét mảnh trung tính đồng nhất kiểu Mac, loại bỏ 100% ký tự emoji khỏi nút |
| Phông chữ tự lưu trữ | **Be Vietnam Pro**, **Nunito**, **JetBrains Mono** | `@fontsource/*` (Google Fonts OFL) | **SIL Open Font License 1.1** (tự do dùng & tự lưu trữ) | Đủ 100% dấu tiếng Việt (kiểm `ệ, ộ, ữ, ẳ`), đóng gói sẵn trong `dist/` không phụ thuộc mạng ngoài lúc chạy |
| Công cụ chuyển động | CSS Transitions/Keyframes + `requestAnimationFrame` vật lý | Trình duyệt chuẩn + `@mycursorpet/web` | Mở | Hiệu ứng mờ/trượt/nhấn nút trình duyệt làm mượt 60 FPS không cần thư viện ngoài; vật lý ném đạo cụ và khung xương 20 khớp chạy thẳng trên Canvas 60 FPS |

---

## 7. Danh sách chốt chặn kiểm định trước khi giao (`quy-chuan.md` §5 + `GD1`–`GD9`)

- [ ] **Đủ dấu tiếng Việt (`GD1`):** Kiểm mắt các chữ `Cơ chế 1:1`, `Bảng khung hình`, `Sân chơi`, `Đồng hành`, `Nhân bản`, `Đang tải (Tạ hồng)`, `Lắc nhẹ`, `Nghỉ ngơi`, `Đổi Skin`, `Hiện xương` không nhảy phông, không cắt dấu.
- [ ] **Chuyển Sáng ↔ Tối sống (`GD8`):** Đổi Sáng → Tối → Sáng ngay khi đang mở Cửa sổ ghi chú, Menu chuột phải, Hộp thoại Nhúng, Tab Bảng khung hình và Tab Cơ chế 1:1 — không thành phần nào còn kẹt màu cũ.
- [ ] **Đa độ phân giải:** `390px`, `768px`, `1440px` không cuộn ngang, không chữ bị cắt hay đè nhau, vùng chạm `>= 44×44px` trên di động.
- [ ] **Bàn phím:** `Esc` đóng hộp thoại/menu/cửa sổ ghi chú, `Tab` hiện rõ vòng `focus-visible`, phím mũi tên điều khiển tab & khung hình.
- [ ] **Bảng lỗi trình duyệt:** `0` lỗi console, `0` lỗi tải tài nguyên 404 sau khi đi trọn cả 3 tab và mọi nút.
- [ ] **Chống tranh đua nạp skin (`GD5`):** Đánh số thứ tự `loadRequestId` mỗi lần đổi skin hoặc kéo thả `.petpack`, chỉ kết quả cuối cùng được áp dụng.
