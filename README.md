# MyCursorPet 3D

Ứng dụng thú cưng 3D đồng hành cùng con trỏ chuột và bộ tiện ích màn hình cho Windows — viết bằng C#, biên dịch trực tiếp bằng `.NET Framework 4.x` (`csc.exe`) có sẵn trên Windows thành **một tệp `.exe` duy nhất (~1.6 MB)**, không phụ thuộc thư viện hay DLL bên ngoài.

## Tính năng

### Thú cưng 3D & Con trỏ
- **30 nhân vật 3D thời gian thực** (4 nhóm) dựng bằng rasterizer ellipsoid 3D song song trên luồng VSync riêng (`DwmFlush`), hỗ trợ `PerMonitorV2` HiDPI.
- **Chuyển động & hành vi tự nhiên:** đuổi theo con trỏ liên tục, động học ngược 4 chân chống trượt, pha trộn dáng đi `Walk → Trot → Gallop`, hơn 22 hành vi tự nhiên (rửa mặt, nhào bột, nhảy vồ, gãi tai, lăn, xoay chóng mặt, ngủ/thức...) kèm 15 hiệu ứng âm thanh đa kênh (`winmm waveOut`).
- **Hiệu ứng GPU Direct3D 11 (HLSL):** 6 hiệu ứng nguyên tố (**Sét, Lửa, Băng, Địa chấn, Bóng tối, Tinh tú**) tự động dự phòng `Hardware D3D11 → WARP → GDI+`.
- **24 con trỏ vật phẩm theo nhân vật & đồ chơi tương tác:** tự đổi con trỏ theo nhân vật đang chọn hoặc ảnh `.cur`/`.ico`/`.png` tùy chỉnh, tự khôi phục con trỏ Windows gốc qua tiến trình giám sát `--guard`; bóng len vật lý ném được, 4 đồ chơi tự chơi khi rảnh, chế độ **Chỉ giữ con trỏ** và **Đội thú 1–3 nhân vật** chạy đồng thời.
- **Nhẹ & không làm phiền:** tự mờ khi gõ phím, tự thu nhỏ khi mở menu, tự ẩn khi có ứng dụng toàn màn hình, ẩn khỏi ảnh chụp/quay màn hình theo mặc định, nhận biết cửa sổ quyền Quản trị (UAC).

### Chụp màn hình, Chú thích & Chia sẻ
- **Chụp màn hình đa màn hình:** tự bắt cửa sổ theo thứ tự Z (`DWM`), kính lúp soi mã màu 4× (nhấn `C` sao chép `HEX`), tùy chọn chụp kèm thú cưng.
- **Chú thích Vector không phá hủy (13 công cụ):** chọn/di chuyển, hình chữ nhật, bo góc, hình tròn, mũi tên thẳng/cong, bút vẽ tự do, tô sáng, làm mờ Gaussian, Mosaic, che đen, đánh số bước, chèn chữ và Undo/Redo.
- **Ghim ảnh nổi (Pin to Screen):** cửa sổ không viền luôn nổi, lăn chuột phóng to/thu nhỏ, `Ctrl + Cuộn` chỉnh độ mờ, nhấp đúp thu gọn, xoay/lật, sửa chú thích lại, `Shift + Kéo` thả ra tệp PNG, thú cưng có thể đậu lên mép trên ảnh ghim.
- **Quay GIF, Chụp cuộn dọc, Lịch sử & Chia sẻ QR:** xuất ảnh động GIF89a (tùy chọn vòng click chuột), chụp cuộn dọc ghép ảnh tự động, cửa sổ xem lại lịch sử chụp, chia sẻ nhanh qua mã QR trong mạng LAN (không cần quyền Admin) và tùy chọn Webhook có xác nhận trước khi gửi.

### Tiện ích năng suất, Thuyết trình & Đồng hành
- **Công cụ màn hình nhanh:** quét chữ ngoại tuyến bằng Windows 10/11 OCR, giỏ giữ tệp kéo-thả tạm, hút màu (`HEX`/`RGB`/`HSL` + 10 màu gần nhất), thước đo pixel tự bắt cạnh, lịch sử Clipboard (lọc trình quản lý mật khẩu, dán văn bản thuần).
- **Chế độ thuyết trình:** bảng trắng vẽ trực tiếp lên màn hình, đèn rọi Spotlight, kính lúp phóng đại trực tiếp (hiển thị được trong OBS/Zoom), và HUD phím bấm/click chuột (tắt mặc định).
- **Đồng hành thông minh & Tùy biến:** nhún nhịp theo âm thanh hệ thống (CoreAudio WASAPI), Pomodoro tập trung, nhắc nghỉ mắt 20-20-20, nhắc uống nước, ghi chú dán kèm checklist (kích hoạt hiệu ứng pháo hoa khi hoàn thành mục), nhận biết ngữ cảnh (IDE/Terminal, pin yếu, CPU cao), thống kê hoạt động ngày và xuất/nhập gói cấu hình `.petpack` dạng ZIP.
- **Đa ngôn ngữ & Giao diện:** giao diện Sáng/Tối, 3 chủ đề màu và **6 ngôn ngữ** (Tiếng Việt, English, 简体中文, 繁體中文, 日本語, 한국어).

## Danh sách 30 nhân vật 3D

| Nhóm | Nhân vật |
|---|---|
| **Mèo 3D (8)** | Mèo Đen, Mèo Cam, Mèo Trắng · Tim, Mèo Tam Thể, Mèo Vằn Bạc, Mèo Mướp, Mèo Xiêm, Mèo Noel (Santa Paws) |
| **Chiikawa (8)** | Chiikawa, Hachiware, Usagi, Momonga, Rakko, Kurimanju, Shisa, Furuhonya |
| **Đẳng Cấp Thú Cưng (8)** | Snowball (Thỏ), Max (Chó Sục), Duke (Chó Xù), Gidget (Phốc Sóc), Chloe (Mèo Mập), Mel (Chó Pug), Buddy (Lạp Xưởng), Norman (Chuột Lang) |
| **Siêu anh hùng (6)** | Voltpaw (Sét), Emberfox (Lửa), Frostbun (Băng), Bouldor (Địa chấn), Duskclaw (Bóng tối), Novahound (Tinh tú) |

## Yêu cầu & Biên dịch

Yêu cầu duy nhất: **Windows 10/11 (64-bit)** (sử dụng trình biên dịch `csc.exe` thuộc `.NET Framework 4.x` có sẵn trong hệ điều hành, không cần cài thêm SDK hay gói NuGet).

```powershell
# Biên dịch ra dist\MyCursorPet.exe
powershell -ExecutionPolicy Bypass -File .\build.ps1

# Biên dịch và chạy bộ kiểm định tự động
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test

# Xuất bộ ảnh xem trước nhân vật & giao diện ra thư mục chỉ định
powershell -ExecutionPolicy Bypass -File .\build.ps1 -GalleryDir .\preview
```

### Tham số dòng lệnh của `MyCursorPet.exe`

| Tham số | Chức năng |
|---|---|
| `--background` | Khởi chạy ẩn dưới khay hệ thống (dùng khi khởi động cùng Windows) |
| `--test` | Chạy bộ tự kiểm đầy đủ (hoạt ảnh, GPU D3D11, âm thanh, 6 ngôn ngữ, các công cụ màn hình) |
| `--dump-gallery <dir>` | Kết xuất ảnh PNG của 30 nhân vật, bảng điều khiển, menu khay và trình chú thích |

## Thao tác & Phím tắt

- **Khay hệ thống:** nhấp 1 lần mở menu tai mèo nhanh; nhấp đúp mở bảng điều khiển Studio.
- **Trong bảng điều khiển Studio:** `← / →` đổi nhân vật, `1–5` chuyển tab, `Space` vỗ tay, `B` bật/tắt khung xương 3D, `Esc` ẩn bảng, nhấp đúp sân khấu 3D để đặt lại góc nhìn.

| Phím tắt toàn cục | Chức năng |
|---|---|
| `Alt + P` | Mở / ẩn bảng điều khiển Studio |
| `Ctrl + Alt + Shift + C` | Tạm dừng / tiếp tục và trả con trỏ hệ thống ngay |
| `Alt + Shift + S` | Chụp màn hình & vẽ chú thích |
| `Alt + Shift + T` | Ghim ảnh hoặc văn bản từ Clipboard lên màn hình |
| `Alt + Shift + O` | Quét chữ ngoại tuyến (Windows OCR) |
| `Alt + Shift + C` | Hút màu màn hình |
| `Alt + Shift + R` | Thước đo pixel tự bắt cạnh |
| `Alt + Shift + V` | Mở lịch sử Clipboard |
| `Alt + Shift + D` | Bảng vẽ trực tiếp lên màn hình |
| `Alt + Shift + L` | Bật / tắt đèn rọi Spotlight |
| `Alt + Shift + M` | Bật / tắt kính lúp phóng đại trực tiếp |
| `Alt + Shift + Z` | Đổi mức phóng kính lúp / cỡ đèn rọi khi đang bật |
| `Alt + Shift + N` | Tạo ghi chú dán / checklist mới |

## Cấu trúc mã nguồn

```text
src/
  Desktop.cs           Điểm vào ứng dụng, luồng render VSync STA, phím tắt toàn cục, --guard và --test
  Characters.cs        Định nghĩa 30 nhân vật 3D, năng lực mặc định, vật phẩm đặc trưng và giọng loài
  Cat.cs / Fur.cs      Khung xương 3D, động học ngược 4 chân, áo choàng và tô màu bề mặt từng loài
  Surface.cs           Bộ rasterizer ellipsoid 3D song song xuất trực tiếp ra DIBSection
  Powers.cs            Hệ thống hạt năng lực GPU Direct3D 11 HLSL (Hardware / WARP / GDI+)
  Posture.cs           Hệ tọa độ camera 3D và dữ liệu trạng thái tư thế
  Pursuit.cs           Chuyển động đuổi theo mục tiêu với sub-stepping <= 6ms
  Footwork.cs          Khóa chân theo thế giới chống trượt và điều chỉnh tỉ lệ theo DPI
  Movement.cs          Pha trộn dáng đi liên tục Walk -> Trot -> Gallop
  Gestures.cs          Bộ cử chỉ và hoạt ảnh tương tác
  Kitten.cs            Máy trạng thái hành vi chính của thú cưng
  Accents.cs           Bong bóng thoại, hiệu ứng cảm xúc, kính ngữ cảnh, nốt nhạc và khung xương
  Renderer.cs          Cầu nối dựng khung hình 3D vào DIBSection
  IdleToys.cs          4 đồ chơi tự chơi khi rảnh (bóng len, chuột cót, lông vũ, cá bông)
  YarnBall.cs          Quả bóng len vật lý kéo ném tương tác trên màn hình
  CursorToys.cs        Hệ thống 24 con trỏ vật phẩm, ảnh tùy chỉnh và vệt tia laser
  Effects.cs           Bộ trộn âm thanh đa kênh winmm waveOut từ tài nguyên WAV nhúng
  DesktopSense.cs      VSync (DwmFlush), CoreAudio WASAPI, phát hiện Admin/UAC, IDE, pin và CPU
  SnipTools.cs         Chụp đa màn hình, bắt cửa sổ DWM, trình vẽ vector 13 công cụ và chụp cuộn dọc
  PinAndShare.cs       Ghim ảnh nổi, lịch sử chụp, bộ mã hóa QR ISO/IEC 18004 và máy chủ chia sẻ LAN
  GifRecorder.cs       Bộ mã hóa GIF89a và cửa sổ quay vùng màn hình
  ProductivityTools.cs Windows OCR ngoại tuyến, giỏ thả tệp, hút màu, thước pixel và lịch sử Clipboard
  PresentationTools.cs Bảng vẽ trực tiếp, đèn rọi Spotlight, kính lúp sống và HUD phím/click
  CompanionTools.cs    Pomodoro, nhắc nghỉ mắt 20-20-20, nhắc uống nước và ghi chú dán checklist
  PetPack.cs           Xuất và nhập gói cấu hình .petpack (ZIP)
  MultiPet.cs          Điều phối và dựng hình đội thú 1–3 nhân vật đồng thời
  DailyStats.cs        Thống kê hoạt động hàng ngày
  Locale.cs            Bản địa hóa 6 ngôn ngữ (vi, en, zh-CN, zh-TW, ja, ko)
  StudioWindow.cs      Bảng điều khiển Studio 5 tab, 3 chủ đề Sáng/Tối, hỗ trợ HiDPI
  TrayCatMenu.cs       Menu khay hệ thống bo góc tai mèo per-pixel alpha
  app.manifest         Khai báo PerMonitorV2 DPI awareness
sounds/                15 tệp âm thanh WAV nhúng vào tệp thực thi khi biên dịch
build.ps1              Kịch bản biên dịch một lệnh bằng csc.exe
```

## Bản quyền & Ghi công

- Xem chi tiết thành phần mã nguồn mở sử dụng lại trong [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
- Các nhân vật fan tribute (nhóm Chiikawa và Đẳng Cấp Thú Cưng) chỉ dành cho mục đích sử dụng cá nhân, không dùng cho mục đích thương mại.

---

## English

**MyCursorPet 3D** is a lightweight native Windows 3D cursor companion and screen utility suite written in C# and compiled into a single ~1.6 MB `.exe` with zero external DLLs or SDK installs (uses the built-in Windows `.NET Framework 4.x` `csc.exe`).

- **3D Companion & Cursors:** 30 real-time 3D characters, Direct3D 11 HLSL GPU elemental effects (`Hardware → WARP → GDI+`), 24 character signature cursors with automatic cursor-restore watchdog (`--guard`), throwable physics yarn ball, autonomous idle toys, 1–3 simultaneous multi-pet squad, and portable `.petpack` presets.
- **Screen Capture, Productivity & Presentation:** Multi-monitor DWM window-snap screenshot tool, 13-tool non-destructive vector annotator (Gaussian blur, mosaic, redaction, arrows, step numbers), pin-to-screen floating images, scrolling capture, GIF89a recorder, offline LAN QR sharing, Windows offline OCR, drag-and-drop file shelf, color picker, edge-snap pixel ruler, clipboard history, live screen draw, spotlight, live magnifier, presentation keystroke/click HUD, music beat dance, Pomodoro/eye-rest/hydration companion, and sticky checklist notes.
- **Build & Test (Windows 10/11 x64):**
  ```powershell
  powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test
  ```
- **Shortcuts:** `Alt+P` Studio · `Ctrl+Alt+Shift+C` pause/restore cursor · `Alt+Shift+S/T/O/C/R/V/D/L/M/Z/N` quick tools · UI available in 6 languages (`vi`, `en`, `zh-CN`, `zh-TW`, `ja`, `ko`).
- **Notices:** See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). Fan-tribute characters are for personal, non-commercial use only.
