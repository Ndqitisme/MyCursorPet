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
- **Đọc trạng thái máy, không cần Admin (`Native/DesktopSense.cs`):** ứng dụng toàn màn hình, menu đang mở, con trỏ bận, phím âm lượng, đang gõ phím (chỉ đọc thời điểm nhập gần nhất, không đọc nội dung phím), Giảm chuyển động.
- **Ẩn khỏi ảnh chụp và video quay màn hình:** `SetWindowDisplayAffinity` bị Windows 10 từ chối trên cửa sổ layered, nên cờ layered được tắt trong lúc đặt giá trị.
- **RAM:** bảng khung hình được giải mã theo cỡ thú cưng đang hiển thị, WorkingSet đo được 33–40 MB tùy skin ở cỡ 64px.

## Lệnh biên dịch & kiểm chứng

```powershell
# Biên dịch
dotnet build apps/desktop-win/MyCursorPet.csproj -c Release

# Chạy ứng dụng khay hệ thống (mặc định Companion Mode, Tiếng Việt)
apps/desktop-win/bin/Release/net10.0-windows/MyCursorPet.exe

# Xác thực 39/39 Golden Test Vectors (372 assertions, không mở GUI)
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

Thêm `--skin <id> --act <pet|wash|knead|ear_scratch|peek_bug|pounce|startle> --dump-frame <tệp.png> --dump-after-ms 300` vào `--smoke-test` để xuất một khung hình của động tác phụ.

## Cấu hình & Thư mục dữ liệu người dùng

- Cấu hình lưu bền vững tại: `%APPDATA%\MyCursorPet\settings.json`
- Gói `.petpack` đã nạp lưu tại: `%APPDATA%\MyCursorPet\skins\<id>\`
- Lỗi vẽ (nếu có) ghi tại `%LOCALAPPDATA%\MyCursorPet\render-error.log`
- Khởi động cùng Windows: giá trị `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, chỉ ghi hoặc xóa khi bấm mục này trong menu
- Khóa phiên Replace Mode tại: `%LOCALAPPDATA%\MyCursorPet\replace-active.lock`
