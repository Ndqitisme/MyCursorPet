# MyCursorPet — Ứng dụng Windows gốc (.NET 10)

Ứng dụng thú cưng con trỏ siêu nhẹ viết thuần **C# .NET 10 + Win32 P/Invoke** (không WebView2, không Electron), đọc trực tiếp gói skin `skins/<id>/` và `.petpack`, đồng bộ 100% với hợp đồng `packages/core-spec/`.

## Kiến trúc kỹ thuật chính

- **Lớp phủ xuyên chuột thuần Win32 (`Rendering/OverlayWindow.cs`):**
  - `WS_POPUP` + `WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`.
  - Không bao giờ bật/tắt `WS_EX_TRANSPARENT` (tránh triệt để lỗi DWM đen màn hình nền).
  - Kết xuất 32-bit premultiplied ARGB trên 1 `DIBSection` tái sử dụng và gửi bằng **`UpdateLayeredWindow`**, đồng bộ nhịp VSync bằng **`DwmFlush`**.
  - `app.manifest` khai báo **`PerMonitorV2`** DPI-aware, hỗ trợ màn hình 100%–200% và đa màn hình có tọa độ ảo âm.
- **Theo dõi chuột không cần Admin & không dùng `WH_MOUSE_LL` (`Native/RawInputMouseTracker.cs`):**
  - Kết hợp `GetCursorPos` + `GetAsyncKeyState` + `RegisterRawInputDevices(RIDEV_INPUTSINK)` trên cửa sổ ẩn để nhận di chuyển, click trái/phải/giữa và cuộn bánh xe (`RI_MOUSE_WHEEL`) ngay cả khi lướt qua ứng dụng chạy quyền Admin.
- **Lõi State Machine khớp 100% `packages/core-spec/` (`Core/StateMachine.cs`):**
  - Đủ 17 trạng thái, 8 hướng (lật gương từ 5 góc chuẩn `S/SW/W/NW/N`), hysteresis chạy/đi, phát hiện lắc nhẹ/mạnh, cuộn lăn tròn, chuỗi ngồi/nằm/ngủ/tỉnh/vươn vai và `reducedMotion`.
- **Bảo vệ khôi phục con trỏ 3 tầng cho Replace Mode (`Native/CursorManager.cs`):**
  1. Tự khôi phục qua `ProcessExit`, `ApplicationExit`, `UnhandledException`, `ThreadException`, `WM_ENDSESSION`.
  2. Phím tắt khẩn cấp toàn cục **`Ctrl+Alt+Shift+P`** (`RegisterHotKey`).
  3. Tệp khóa `%LOCALAPPDATA%\MyCursorPet\replace-active.lock` + tiến trình giám sát nhẹ `--watchdog <pid>` tự gọi `SystemParametersInfo(SPI_SETCURSORS)` ngay lập tức nếu tiến trình chính bị `taskkill /F`.
- **Động tác phụ (`Core/ActDirector.cs`):** vuốt ve, rửa mặt, nhồi chân, gãi tai, ngó con bọ, nhảy vồ, giật mình. Chỉ diễn khi skin có `acts` và đang ở Companion Mode; luật và số liệu ở mục `acts` của `state-machine.spec.json`.
- **Đồ chơi ném được (`Core/ThrowToy.cs`, `Rendering/ToyWindow.cs`):** bấm "Ném đồ chơi" trong menu khay để ném món đồ chơi của skin từ vị trí con trỏ; thú cưng đuổi theo, đập ba lần rồi quay về. Kéo chuột trái để cầm và ném, lướt nhanh qua để đẩy, bấm chuột phải hoặc "Cất đồ chơi" để cất.
  - Cửa sổ layered riêng, không có `WS_EX_TRANSPARENT` nên nhận được chuột, không bao giờ nhận tiêu điểm. Vùng bấm rộng ít nhất 32px, phần còn lại cho chuột đi xuyên.
  - Trong lúc đuổi theo, thú cưng dùng một con trỏ thế chỗ, nên máy trạng thái, động tác phụ và chuyển động bám theo giữ nguyên. Luật và số liệu ở mục `toy` của `state-machine.spec.json`.
- **Đọc trạng thái máy, không cần Admin (`Native/DesktopSense.cs`):** ứng dụng toàn màn hình, menu đang mở, con trỏ bận, phím âm lượng, đang gõ phím (chỉ đọc thời điểm nhập gần nhất, không đọc nội dung phím), Giảm chuyển động.
- **Ẩn khỏi ảnh chụp và video quay màn hình:** `SetWindowDisplayAffinity` bị Windows 10 từ chối trên cửa sổ layered, nên cờ layered được tắt trong lúc đặt giá trị.
- **RAM:** bảng khung hình được giải mã theo cỡ thú cưng đang hiển thị, WorkingSet đo được 34–38 MB tùy skin ở cỡ 64px, kể cả khi đồ chơi đang ở ngoài. .NET không biên dịch lại các hàm chạy nhiều (`CallCountingDelayMs` trong `.csproj`), bớt được khoảng 3 MB.

## Lệnh biên dịch & kiểm chứng

```powershell
# Biên dịch
dotnet build apps/desktop-win/MyCursorPet.csproj -c Release

# Đóng gói một file dist/MyCursorPet.exe chạy trên máy không cài .NET (Windows 10/11 x64)
dotnet publish apps/desktop-win/MyCursorPet.csproj -p:PublishProfile=win-x64

# Chạy ứng dụng khay hệ thống (mặc định Companion Mode, Tiếng Việt)
apps/desktop-win/bin/Release/net10.0-windows/MyCursorPet.exe

# Xác thực 39/39 Golden Test Vectors (372 assertions), 13 kịch bản động tác phụ, 9 kịch bản đồ chơi (không mở GUI)
apps/desktop-win/bin/Release/net10.0-windows/MyCursorPet.exe --logictest packages/core-spec/state-machine.tests.json

# Smoke test 3 giây cửa sổ layered thật & đo RAM WorkingSet64 (< 40 MB)
apps/desktop-win/bin/Release/net10.0-windows/MyCursorPet.exe --smoke-test

# Kiểm tra máy chủ Studio cục bộ (127.0.0.1)
apps/desktop-win/bin/Release/net10.0-windows/MyCursorPet.exe --test-studio-server

# Khôi phục con trỏ hệ thống thủ công (nếu cần)
apps/desktop-win/bin/Release/net10.0-windows/MyCursorPet.exe --restore-cursor

# Xem hướng dẫn các cờ dòng lệnh
apps/desktop-win/bin/Release/net10.0-windows/MyCursorPet.exe --help
```

Thêm `--skin <id> --act <pet|wash|knead|ear_scratch|peek_bug|pounce|startle> --dump-frame <tệp.png> --dump-after-ms 300` vào `--smoke-test` để xuất một khung hình của động tác phụ. Thêm `--toy` để ném đồ chơi; khi đó `--dump-frame` xuất thêm hình đồ chơi vào `<tệp>.toy.png`.

Thêm `--pointer-script <kịch bản.txt> <nhật ký.csv>` để chạy cửa sổ thật bằng con trỏ theo kịch bản và ghi mỗi khung hình một dòng (thời gian, trạng thái, động tác phụ, vị trí thú cưng, độ mờ, đồ chơi). Chuột thật không bị đọc hay di chuyển. Đặt màn hình của kịch bản ở bên phải màn hình thật thì cả hai cửa sổ nằm ngoài vùng nhìn thấy. Danh sách lệnh ở đầu tệp `App/PointerScript.cs`; ví dụ vuốt ve, chạy sang màn hình 150% rồi ném đồ chơi:

```text
seed 7
screen 10000 0 11920 1040 1
screen 11920 0 14480 1400 1.5
wait 1200
pet 700 0 0
pet 350 14 -4
pet 350 -14 4
move 260 12500 800
wait 2500
toy_menu
wait 9000
```

## Cấu hình & Thư mục dữ liệu người dùng

- Cấu hình lưu bền vững tại: `%APPDATA%\MyCursorPet\settings.json`
- Gói `.petpack` đã nạp lưu tại: `%APPDATA%\MyCursorPet\skins\<id>\`
- Lỗi vẽ (nếu có) ghi tại `%LOCALAPPDATA%\MyCursorPet\render-error.log`
- Khởi động cùng Windows: giá trị `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, chỉ ghi hoặc xóa khi bấm mục này trong menu
- Khóa phiên Replace Mode tại: `%LOCALAPPDATA%\MyCursorPet\replace-active.lock`
