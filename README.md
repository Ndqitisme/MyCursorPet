# MyCursorPet 3D

Thú cưng 3D chạy theo con trỏ chuột trực tiếp trên màn hình Windows — một file `.exe` duy nhất (~1 MB), không cần cài .NET SDK, không cần chép thư mục skin hay DLL rời.

Hợp nhất tinh hoa của hai lõi:
- **Lõi dựng 3D & chuyển động chuẩn PawCursor:** hệ tọa độ camera 3D (`Axes.Camera`), đuổi theo mặt đất liên tục có sub-stepping `≤ 6ms` (`Pursuit`), động học ngược 4 chân chống trượt (`Footwork`), pha trộn dáng đi liên tục `Walk → Trot → Gallop` (`Movement`), hơn 22 hành vi tự nhiên (rửa mặt, nhào bột, nhảy vồ, gãi tai, bắt bướm, lăn, xoay 360°, ngủ/thức...), bộ dựng 3D ellipsoid thẳng vào DIBSection không qua GDI+, 8 con trỏ đồ chơi (gồm Chấm tròn nhỏ) + vệt tia laser.
- **Lõi hệ thống & tương tác chuẩn cat-cursor:** luồng render STA riêng đồng bộ VSync phần cứng (`timeBeginPeriod(1)` + `DwmFlush`), bắt trọn mọi cú click trái/phải/giữa & cuộn chuột qua Raw Input `WM_INPUT` (hỗ trợ đảo nút tay trái), nhận diện **cả xoay tròn lẫn lắc chuột để chóng mặt ngã**, tiến trình giám sát `--guard <pid>` đảm bảo luôn khôi phục con trỏ gốc kể cả khi tắt đột ngột, bộ trộn âm thanh đa kênh `winmm waveOut` + giọng từng loài + đọc âm lượng COM hệ thống, **quả bóng len vật lý ném được** (thú cưng 3D đuổi vỗ nảy bóng), **khung xương 3D trực tiếp**, **5 cỡ (Cực nhỏ → Cực lớn)**, **5 mức độ rõ (40%–100%)**, kéo xoay 360° trên sân khấu Studio, icon khay hệ thống theo đúng nhân vật đang chọn, tự mờ khi gõ phím, tự ẩn khi ứng dụng toàn màn hình, tự thu nhỏ khi mở menu, bật/tắt tự ngủ & phản ứng hệ thống, khởi động cùng Windows.
- **Tính năng riêng của MyCursorPet:** **hệ thống con trỏ vật phẩm theo từng nhân vật (14 vật phẩm)** gồm chế độ **Tự động theo thú cưng** (chuyển nhân vật tự đổi con trỏ sang Kiếm chiến binh của Rakko, Quyển sách cũ của Furuhonya, Quả đào hồng của Momonga, Gậy Sasumata của Chiikawa/Hachiware, Trượng phép Usagi, Cốc bọt Kurimanju, Tô mì Ramen Shisa, Củ cà rốt Snowball/Cốm, Xương gặm Đậu, Hũ mật Khoai, Lá phong Quế, Kẹo gậy Noel, Cá khô Mèo...) và chọn trực tiếp từng món; **chế độ Ẩn thú cưng nhưng giữ nguyên con trỏ đang chọn** (1 chạm ở thanh tiêu đề Studio, tab Con trỏ và khay hệ thống); giao diện Tiếng Việt mặc định + 5 ngôn ngữ khác.

## 24 nhân vật 3D thời gian thực (3 nhóm × 8)

| Nhóm | 8 nhân vật 3D |
|---|---|
| **Mèo 3D (8)** | Mèo Đen, Mèo Cam, Mèo Trắng · Tim, Mèo Tam Thể, Mèo Vằn Bạc, Mèo Mướp, Mèo Xiêm, **Mèo Noel (Santa Paws)** |
| **Chiikawa (8)** | **Chiikawa**, **Hachiware**, **Usagi**, **Momonga**, **Rakko**, **Kurimanju**, **Shisa**, **Furuhonya** |
| **Thú cưng (8)** | **Snowball** (Thỏ), **Mochi Cat**, **Mực** (Tất Trắng), **Cốm** (Thỏ Nâu), **Đậu** (Cún Đốm), **Khoai** (Gấu Tím), **Quế** (Cáo Đỏ), **Tuxedo Nơ Đỏ** |

## Biên dịch & kiểm định

Chỉ cần Windows 10/11 (64-bit) với trình biên dịch `.NET Framework 4.x` (`csc.exe`) có sẵn trong Windows:

```powershell
# Biên dịch ra dist\MyCursorPet.exe (~1 MB) và chạy bộ kiểm định tự động
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

Chạy `dist\MyCursorPet.exe` trực tiếp ở bất kỳ thư mục nào (mọi âm thanh, mô hình 3D và giao diện đều đã nhúng sẵn trong 1 file `.exe`).

## Phím tắt & thao tác nhanh

- `Alt + P` (hoặc bấm chuột trái icon khay hệ thống): mở/ẩn bảng điều khiển Studio 3D.
- `Ctrl + Alt + Shift + C`: tạm dừng / tiếp tục nhanh toàn bộ (trả con trỏ hệ thống ngay lập tức).
- **Phím tắt trong Studio:** `← / →` đổi nhanh nhân vật 3D, `1–4` chuyển tab, `Space` vỗ tay, `B` bật/tắt khung xương 3D, `Esc` ẩn bảng, **nhấp đúp sân khấu 3D** để đặt lại góc nhìn.
- **Ẩn thú cưng, chỉ giữ con trỏ:** bấm nút `Chỉ giữ con trỏ` trên thanh tiêu đề Studio, công tắc trong tab `Con trỏ`, hoặc chuột phải icon khay hệ thống (giữ nguyên con trỏ vật phẩm/đồ chơi đang chọn).
- **Bóng len vật lý:** bấm `Ném bóng len` trong Studio hoặc menu khay hệ thống → kéo thả để ném, thú cưng 3D sẽ đuổi vờn theo; chuột phải lên bóng để cất.
- **Khung xương 3D:** bấm nút `Xương 3D` ngay dưới sân khấu trực tiếp trong Studio.

## Cấu trúc mã nguồn

```text
src/
  Characters.cs   24 cấu hình nhân vật 3D (3 nhóm x 8) & giọng loài
  Cat.cs          IK 4 chân, 10 kiểu tai, 6 kiểu đuôi, 8 phụ kiện 3D, khung xương 3D
  Fur.cs          Tô màu bề mặt 3D, hoa văn mèo/thú cưng & khuôn mặt Chiikawa 3D
  Surface.cs      Bộ rasterizer 3D ellipsoid song song & xuất thẳng DIBSection
  Posture.cs      Hệ tọa độ camera 3D & trạng thái tư thế
  Pursuit.cs      Đuổi theo mặt đất 3D sub-stepping <= 6ms
  Footwork.cs     Khóa chân theo thế giới chống trượt (foot-locking)
  Movement.cs     Pha trộn dáng đi liên tục Walk -> Trot -> Gallop
  Gestures.cs     22+ cử chỉ, vẫy chân, rửa mặt, nhào bột, nhảy vồ, gãi tai...
  Kitten.cs       Máy trạng thái hành vi đầy đủ
  Accents.cs      Hiệu ứng nhịp tim, sao, bóng chữ, vỗ chân, ngủ
  CursorToys.cs   14 con trỏ vật phẩm đặc trưng + đồ chơi + ảnh tùy chọn + vệt tia laser thread-safe
  DesktopSense.cs DwmFlush VSync, COM volume, phát hiện gõ phím/toàn màn hình/menu/startup
  YarnBall.cs     Quả bóng len vật lý tương tác ném được
  Effects.cs      Bộ trộn âm thanh đa kênh winmm waveOut (15 WAV nhúng sẵn)
  Renderer.cs     Cầu nối render 3D theo khung hình + thu nhỏ khi mở menu
  Locale.cs       6 ngôn ngữ (Tiếng Việt, English, 简体中文, 繁體中文, 日本語, 한국어)
  StudioWindow.cs Bảng điều khiển 3D frameless, hỗ trợ 100%-200% DPI, Sáng/Tối
  Desktop.cs      Cửa sổ nền, luồng VSync riêng, tiến trình --guard, khay hệ thống & --test
sounds/           15 file WAV nhúng thẳng vào .exe khi biên dịch
build.ps1         Kịch bản biên dịch 1 lệnh bằng csc.exe
```

## Bản quyền

Xem [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). Các nhân vật fan tribute (nhóm Chiikawa, Snowball) chỉ dành cho sử dụng cá nhân, không dùng thương mại.
