# MyCursorPet 3D

Thú cưng 3D chạy theo con trỏ chuột trực tiếp trên màn hình Windows — một file `.exe` duy nhất (~1.35 MB), không cần cài .NET SDK, không cần chép thư mục skin hay DLL rời.

Hợp nhất đầy đủ tinh hoa của **PawCursor**, **cat-cursor (Mac v1.3.1–v1.4)** và nâng cấp GPU/3D riêng cho Windows:
- **Lõi dựng 3D & chuyển động chuẩn PawCursor:** hệ tọa độ camera 3D (`Axes.Camera`), đuổi theo mặt đất liên tục có sub-stepping `≤ 6ms` (`Pursuit`), động học ngược 4 chân chống trượt (`Footwork`), pha trộn dáng đi liên tục `Walk → Trot → Gallop` (`Movement`), hơn 22 hành vi tự nhiên (rửa mặt, nhào bột, nhảy vồ, gãi tai, bắt bướm, lăn, xoay 360°, ngủ/thức...), bộ dựng 3D ellipsoid song song xuất thẳng vào DIBSection, áo choàng 3D bay theo gió, mặt nạ & biểu tượng siêu anh hùng 3D.
- **Tăng tốc GPU Direct3D 11 Hardware (HLSL `vs_4_0`/`ps_4_0`):** bộ dựng hạt năng lực 6 nguyên tố (**Sét, Lửa, Băng, Địa chấn, Bóng tối, Tinh tú**) chạy trực tiếp trên GPU qua Direct3D 11 COM vtable thuần C# 5 (không cần DLL ngoài), tự động dự phòng 3 tầng `Hardware D3D11 → WARP → GDI+`, overlay bám vùng bao tối ưu băng thông, cho phép gán bất kỳ năng lực nào cho mọi thú cưng kèm xem trước trực tiếp trong Studio.
- **Lõi hệ thống & tương tác Windows chuẩn chỉnh:** luồng render STA riêng đồng bộ VSync phần cứng (`timeBeginPeriod(1)` + `DwmFlush`), hỗ trợ đầy đủ `PerMonitorV2` HiDPI (100%–300%), bắt trọn mọi cú click trái/phải/giữa & cuộn chuột qua Raw Input `WM_INPUT`, nhận diện **cả xoay tròn lẫn lắc chuột để chóng mặt ngã**, tiến trình giám sát `--guard <pid>` đảm bảo luôn khôi phục con trỏ gốc kể cả khi tắt đột ngột, nhận biết cửa sổ quyền Quản trị (Admin/UAC), phục hồi tự động sau 30 giây ngừng gõ phím, bộ trộn âm thanh đa kênh `winmm waveOut` + giọng từng loài + đọc âm lượng COM hệ thống.
- **Menu khay tai mèo (`TrayCatMenu`) & thao tác trực quan:** popup bo góc per-pixel alpha có đôi tai mèo, hỗ trợ Sáng/Tối & pha màu lông tự động cân tương phản, chân dung 3D sống động, đổi nhóm/nhân vật, bật/tắt nhanh, ném bóng len, chỉ giữ con trỏ, 5 cỡ, âm thanh, mở Studio và **Thoát ứng dụng**.
- **Đồ chơi tự chơi khi rảnh & Chủ đề Studio:** **4 đồ chơi tự chơi** (`Bóng len`, `Chuột cót`, `Lông vũ`, `Cá bông` + Ngẫu nhiên / Tắt), **quả bóng len vật lý ném được**, **3 chủ đề Studio** (`Hổ phách`, `Len đỏ`, `Vàng mèo`) + Sáng/Tối, **24 con trỏ vật phẩm đặc trưng theo từng nhân vật** (có viền trắng tăng tương phản trên nền tối, tự động đổi ngay lập tức khi bấm `Tự động` hoặc đổi thú cưng), **chế độ Ẩn thú cưng nhưng giữ nguyên con trỏ**, bong bóng thoại 3D hỗ trợ CJK đậm ở đủ **6 ngôn ngữ** (Tiếng Việt mặc định, English, 简体中文, 繁體中文, 日本語, 한국어).

## 30 nhân vật 3D thời gian thực (4 nhóm)

| Nhóm | Nhân vật 3D |
|---|---|
| **Mèo 3D (8)** | Mèo Đen, Mèo Cam, Mèo Trắng · Tim, Mèo Tam Thể, Mèo Vằn Bạc, Mèo Mướp, Mèo Xiêm, **Mèo Noel (Santa Paws)** |
| **Chiikawa (8)** | **Chiikawa**, **Hachiware**, **Usagi**, **Momonga**, **Rakko**, **Kurimanju**, **Shisa**, **Furuhonya** |
| **Đẳng Cấp Thú Cưng (8)** | **Snowball** (Thỏ), **Max** (Chó Sục), **Duke** (Chó Xù), **Gidget** (Phốc Sóc), **Chloe** (Mèo Mập), **Mel** (Chó Pug), **Buddy** (Lạp Xưởng), **Norman** (Chuột Lang) |
| **Siêu anh hùng (6)** | **Voltpaw** (Sét), **Emberfox** (Lửa), **Frostbun** (Băng), **Bouldor** (Địa chấn), **Duskclaw** (Bóng tối), **Novahound** (Tinh tú) |

## Biên dịch & kiểm định

Chỉ cần Windows 10/11 (64-bit) với trình biên dịch `.NET Framework 4.x` (`csc.exe`) có sẵn trong Windows:

```powershell
# Biên dịch ra dist\MyCursorPet.exe (~1.35 MB) và chạy bộ kiểm định tự động
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

Chạy `dist\MyCursorPet.exe` trực tiếp ở bất kỳ thư mục nào (mọi âm thanh, shader HLSL, mô hình 3D và giao diện đều đã nhúng sẵn trong 1 file `.exe`).

## Phím tắt & thao tác khay hệ thống

- **Click 1 lần (chuột trái hoặc phải) icon khay hệ thống:** mở menu tai mèo nhanh (chuyển nhân vật, bật/tắt, cỡ, âm thanh, ném bóng len, mở Studio và **Thoát ứng dụng**).
- **Click đúp 2 lần (chuột trái) icon khay hệ thống** (hoặc `Alt + P`): mở / đưa lên trước bảng cấu hình Studio 3D (không tắt ứng dụng).
- `Ctrl + Alt + Shift + C`: tạm dừng / tiếp tục nhanh toàn bộ (trả con trỏ hệ thống ngay lập tức).
- **Phím tắt trong Studio:** `← / →` đổi nhanh nhân vật 3D, `1–4` chuyển tab, `Space` vỗ tay, `B` bật/tắt khung xương 3D, `Esc` ẩn bảng, **nhấp đúp sân khấu 3D** để đặt lại góc nhìn.
- **Đổi con trỏ tức thì:** chọn `Tự động` hoặc bất kỳ vật phẩm/đồ chơi nào trong tab `Con trỏ` sẽ cập nhật con trỏ Windows ngay tại vị trí chuột hiện tại.
- **Ẩn thú cưng, chỉ giữ con trỏ:** bấm nút `Chỉ giữ con trỏ` trên thanh tiêu đề Studio, tab `Con trỏ`, hoặc trong menu khay hệ thống.
- **Bóng len vật lý:** bấm `Ném bóng len` trong Studio hoặc menu khay hệ thống → kéo thả để ném, thú cưng 3D sẽ đuổi vờn theo; chuột phải lên bóng để cất.

## Cấu trúc mã nguồn

```text
src/
  Characters.cs   30 cấu hình nhân vật 3D (4 nhóm), mặt nạ/năng lực, vật phẩm & giọng loài
  Cat.cs          IK 4 chân, 15+ kiểu tai/đuôi, áo choàng 3D, phụ kiện, khung xương 3D
  Fur.cs          Tô màu bề mặt 3D, khuôn mặt Chiikawa, Đẳng Cấp Thú Cưng & Siêu anh hùng
  Surface.cs      Bộ rasterizer 3D ellipsoid song song & xuất thẳng DIBSection
  Powers.cs       Bộ dựng hạt năng lực GPU Direct3D 11 HLSL (Hardware/WARP/GDI+) & overlay
  IdleToys.cs     4 đồ chơi tự chơi khi rảnh (Bóng len, Chuột cót, Lông vũ, Cá bông)
  TrayCatMenu.cs  Menu khay tai mèo per-pixel alpha (Sáng/Tối, 3 chủ đề, 6 ngôn ngữ)
  Posture.cs      Hệ tọa độ camera 3D & trạng thái tư thế
  Pursuit.cs      Đuổi theo mặt đất 3D sub-stepping <= 6ms
  Footwork.cs     Khóa chân theo thế giới chống trượt (foot-locking) & tỉ lệ động
  Movement.cs     Pha trộn dáng đi liên tục Walk -> Trot -> Gallop
  Gestures.cs     22+ cử chỉ, vẫy chân, rửa mặt, nhào bột, nhảy vồ, gãi tai...
  Kitten.cs       Máy trạng thái hành vi đầy đủ (tự chơi đồ chơi, phục hồi 30s gõ phím)
  Accents.cs      Hiệu ứng nhịp tim, sao, bong bóng thoại CJK đậm, vỗ chân, ngủ
  CursorToys.cs   24 con trỏ vật phẩm đặc trưng + đồ chơi + ảnh tùy chọn + viền nổi + tia laser
  DesktopSense.cs DwmFlush VSync, COM volume, phát hiện Admin/UAC, gõ phím, toàn màn hình, menu
  YarnBall.cs     Quả bóng len vật lý tương tác ném được
  Effects.cs      Bộ trộn âm thanh đa kênh winmm waveOut (15 WAV nhúng sẵn, 0% busy-spin)
  Renderer.cs     Cầu nối render 3D theo khung hình + thu nhỏ khi mở menu
  Locale.cs       6 ngôn ngữ (Tiếng Việt, English, 简体中文, 繁體中文, 日本語, 한국어)
  StudioWindow.cs Bảng điều khiển 3D frameless, 3 chủ đề, Sáng/Tối, PerMonitorV2 HiDPI
  Desktop.cs      Cửa sổ nền, luồng VSync riêng, --guard, bộ định tuyến click khay & --test
  app.manifest    Khai báo PerMonitorV2 DPI awareness & quyền thực thi chuẩn
sounds/           15 file WAV nhúng thẳng vào .exe khi biên dịch
build.ps1         Kịch bản biên dịch 1 lệnh bằng csc.exe
```

## Bản quyền

Xem [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). Các nhân vật fan tribute (nhóm Chiikawa, Đẳng Cấp Thú Cưng) chỉ dành cho sử dụng cá nhân, không dùng thương mại.
