# Bản đồ nguồn dùng chung và từ điển thuật ngữ

Đọc trước khi thêm hàm tiện ích, kiểu dữ liệu, cửa sổ hoặc chuỗi giao diện. Vai trò từng tệp: mục "Cấu trúc mã nguồn" trong [README.md](README.md).

- **Stack:** C# 5 trên .NET Framework 4 (Windows) · .NET 10 WebAssembly và JavaScript thuần (web) · .NET 10 NativeAOT và Swift (macOS)
- **Cập nhật:** 2027-01-01

## 1. Nguồn dùng chung

| Cần | Dùng |
|---|---|
| Cửa sổ trong suốt, bấm xuyên qua | `LayeredOverlay`; lớp đi cùng thú cưng: `PetLayerOverlay`; chỉ cần vùng điểm ảnh: `LayeredSurface` (`src/LayeredWindow.cs`) |
| Vẽ thú cưng ra cửa sổ | `PetCanvas` (`src/Renderer.cs`) |
| Ảnh chân dung nhân vật | `StudioWindow.DrawPortrait`, khung hình lấy từ `Characters.GetPortraitFraming` |
| Công cụ phủ ảnh tĩnh của toàn màn hình | `FrozenScreenForm` (`src/ProductivityTools.cs`) |
| Hàm Windows | `src/NativeMethods.cs`; thanh tiêu đề tối: `DesktopSense.SetDarkTitleBar` |
| Khung bo góc | `SnipIcons.CreateRoundedRectPath`; tô kèm viền: `StudioWindow.FillRound` |
| Biểu tượng | `SnipIcons` |
| Giới hạn DPI | `SnipIcons.ClampDpi` |
| Màu Studio và menu khay | `StudioColors` |
| Màu bộ công cụ chụp | `SnipThemePalette`; Windows đang sáng hay tối: `SnipThemePalette.DetectSystemDarkTheme` |
| Trả con trỏ Windows về mặc định | `CursorToys.ForceRestoreSystemCursors` |
| Nhân vật, nhóm, hoa văn, màu | `Characters`, `PetLookOptions` (`src/Characters.cs`) |
| Cờ phản ứng | `ReactionFlags` (`src/Kitten.cs`) |
| Tên động tác | `ActionKeys` (`src/StudioWindow.cs`) |
| Phím tắt | `Hotkeys` |
| Chuỗi giao diện | `Locale`; công cụ chụp, cuộn, OCR, ghim: `SnipUiStrings`; chỉ có trên web: `web/words/extra.json` |

## 2. Ràng buộc giữa ba bản

- `src/` biên dịch bằng `csc` của .NET Framework 4: không dùng cú pháp C# 6 trở lên. Không thêm gói ngoài.
- `mac/PetCore.csproj` và `web/MyCursorPet.Web.csproj` liệt kê từng tệp của `src/`. Tệp dùng chung mới phải thêm vào cả hai.
- `mac/Windows.cs`, `mac/Drawing.cs`, `web/WindowsShim.cs`, `web/Drawing.cs` thay cho Windows và GDI+. Mã dùng chung gọi thêm hàm Windows hoặc GDI+ nào thì bổ sung hàm đó vào các tệp này.
- Mã lệnh vẽ `Op` phải khớp với `mac/Canvas.swift` (bản macOS) và `web/wwwroot/worker.js` (bản web).
- `web/words/Program.cs` lấy nguyên văn `CursorRoleRenderer`, `PomodoroPhase`, `PomodoroManager`, `LocalizeCallWord`, `LocalizeExtendedCallWord`, `PackErr` từ `src/`. Đổi tên hoặc chữ ký thì sửa cả tệp này.
- Thêm chuỗi giao diện thì điền đủ 20 ngôn ngữ trong cùng lượt.

## 3. Thuật ngữ

| Tiếng Việt | Tiếng Anh | Trong mã |
|---|---|---|
| Nhân vật | Pet | `Characters`, `coat` |
| Hành động | Action | `ActionKeys`, `demo` |
| Phản ứng | Trigger | `ReactionFlags` |
| Đội thú đồng hành | Companion squad | `MultiPetSquad`, `SquadMemberOverlay` |
| Năng lực | Power | `PowerEngine`, `PowerOverlay` |
| Hoa văn | Pattern | `variant` |
| Con trỏ vật phẩm | Signature prop | `CursorToys` |
| Đồ chơi khi rảnh | Idle toy | `IdleToys` |
| Tránh che chữ | Keep off text | `SpaceGuard`, `avoidText` |
| Gói `.petpack` | `.petpack` | `PetPackManager` |
