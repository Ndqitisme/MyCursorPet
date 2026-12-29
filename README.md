# MyCursorPet 3D

Thú cưng 3D đồng hành cùng con trỏ chuột trên Windows, macOS và trang web, kèm bộ tiện ích màn hình đầy đủ trên Windows.

## Tải về

Bản mới nhất ở trang [Releases](https://github.com/Ndqitisme/MyCursorPet/releases/latest):

| Tệp | Dùng cho | Có gì |
|---|---|---|
| `MyCursorPet-…-windows-x64.zip` | Windows 10/11 64-bit | Đầy đủ: 42 nhân vật, bộ con trỏ Windows, năng lực GPU, Studio và 18 công cụ |
| `MyCursorPet-…-macos-universal.zip` | macOS 14 trở lên, Apple Silicon và Intel | Thú cưng: 42 nhân vật, đủ động tác, âm thanh, 5 kích cỡ, 6 ngôn ngữ |
| `MyCursorPet-…-web.zip` | Trang web | Thẻ nhúng thú cưng, 26 nhân vật |

- **Windows:** giải nén, sau đó mở `MyCursorPet.exe`. Nếu SmartScreen hiện cảnh báo, bấm **More info → Run anyway**.
- **macOS:** giải nén, kéo `MyCursorPet.app` vào **Applications**, sau đó mở ứng dụng. Ở lần mở đầu, macOS chặn vì ứng dụng chưa đăng ký với Apple: vào **System Settings → Privacy & Security**, bấm **Open Anyway**. Điều khiển thú cưng bằng biểu tượng trên thanh menu.
- **Web:** xem [Nhúng thú cưng vào trang web](#nhúng-thú-cưng-vào-trang-web).

Phần dưới mô tả bản Windows. Bản Windows viết bằng C# 5, biên dịch trực tiếp bằng `.NET Framework 4.x` (`csc.exe`) có sẵn trên Windows thành **một tệp `.exe` duy nhất (~2 MB)**, không phụ thuộc thư viện hay DLL bên ngoài và không ghi thêm khóa Registry hệ thống.

## Tính năng

### Thú cưng 3D, Look Studio & Hành vi tự nhiên
- **42 nhân vật 3D thời gian thực** (5 nhóm) dựng bằng rasterizer ellipsoid 3D song song xuất trực tiếp ra DIBSection trên luồng VSync riêng (`DwmFlush`), hỗ trợ `PerMonitorV2` HiDPI.
- **Look Studio (Tùy biến diện mạo thời gian thực):** 3 chế độ đổ bóng (**3D Mềm / Phẳng Flat / Nhung Velvet**), 4 kiểu đường viền (**Tự động / Viền trắng Sticker / Nét mảnh / Tắt**), bảng màu nhanh và bộ chọn màu tự do cho **màu lông** và **màu vòng mắt** trên cả 42 nhân vật.
- **28 động tác 3D thủ tục & Phản ứng tùy biến:** đuổi theo con trỏ mượt mà, động học ngược 4 chân chống trượt, pha trộn dáng đi `Walk → Trot → Gallop`, 16 hành vi kinh điển + 12 động tác 3D nâng cao (lộn ngược 360°, phanh trượt Drift khi đảo chiều nhanh, rình vồ mồi, đuổi bắt đuôi, đứng vẫy tay, hắt hơi, ngáp vươn rũ, lăn ngửa bụng, nhảy ăn mừng, thò đầu ngó, đập bàn Bongo, tuyệt chiêu nhóm), **8 công tắc bật/tắt từng phản ứng riêng lẻ** và chế độ **Trình diễn (Showcase)** xoay vòng tự động trên sân khấu 3D kèm 15 hiệu ứng âm thanh đa kênh (`winmm waveOut`).
- **Hiệu ứng GPU Direct3D 11 (HLSL):** 12 hiệu ứng nguyên tố (**Sét, Lửa, Băng, Địa chấn, Bóng tối, Tinh tú, Thủy, Hoa, Gió, Mặt trời, Sóng âm, Pha lê**) tự động dự phòng `Hardware D3D11 → WARP → GDI+`.
- **Gõ bàn phím theo bạn:** khi bạn gõ, thú cưng lấy bàn phím nhỏ ra, chân chạm đúng phím vừa gõ và ký tự nổi lên bên cạnh, kể cả chữ có dấu từ UniKey. Thú cưng ngồi yên một chỗ để gõ, chỉ đổi chỗ khi chữ bạn nhập chạy tới nơi nó đang ngồi. Di chuột thì bàn phím được cất đi. Phím chỉ nằm trong bộ nhớ lúc vẽ, không lưu và không gửi đi. Ở ô mật khẩu, thú cưng vẫn gõ nhưng không hiện ký tự và không sáng phím; dòng nhập mật khẩu trong cửa sổ lệnh (`sudo`, `ssh`) thì Windows không cho biết, nên tắt tính năng tại **Studio → Cài đặt → Chung** trước khi nhập ở đó.
- **Không che nội dung:** khi con trỏ nằm trên chữ, thú cưng đứng lệch khỏi dòng đang đọc và đứng yên trong lúc bôi đen; khi con trỏ dừng, thú cưng tìm chỗ trống gần đó để đứng. Khi chữ chạy tới chỗ đang đứng, thú cưng dời sang chỗ trống khác. Tính năng này đọc điểm ảnh quanh con trỏ và quanh thú cưng, cùng vị trí con trỏ nhập liệu; xử lý trên máy, không đọc nội dung chữ và không lưu. Bật/tắt tại **Studio → Cài đặt → Chung**.
- **Nhẹ & không làm phiền:** tự mờ khi gõ phím (nếu tắt bàn phím của thú cưng), tự thu nhỏ khi mở menu, tự ẩn khi có ứng dụng toàn màn hình, ẩn khỏi ảnh chụp/quay màn hình theo mặc định, nhận biết cửa sổ quyền Quản trị (UAC), cùng **Đội thú 1–3 nhân vật** đồng hành và tung hứng đồng thời.

### Bộ con trỏ Windows 14 vai trò & Đồ chơi tương tác
- **36 con trỏ vật phẩm đặc trưng theo nhân vật + 14 kiểu con trỏ 1 cú nhấp:** tự đổi vật phẩm theo nhân vật đang chọn hoặc chuyển nhanh sang con trỏ **Dấu chân (Paw Print)** và **Chấm tròn (Dot)** có thể tùy chỉnh màu sắc và 3 kích cỡ (`S / M / L`), cùng công tắc **Tránh che điểm bấm** giúp thú đứng lùi một khoảng an toàn quanh điểm nhấp và con trỏ văn bản.
- **Bộ con trỏ Windows đầy đủ 14 vai trò (`OCR_*`) & Trình chỉnh Hotspot:** hỗ trợ con trỏ động `.ani` thuần C#, tự chuyển đổi `GIF → ANI`, hộp thoại tùy chỉnh nâng cao phóng đại 6× để chỉnh chính xác điểm chạm (Hotspot) theo từng vai trò (`Normal`, `AppStarting`, `Wait`, `Hand`, `IBeam`, `SizeAll`...), chỉ báo hướng cuộn chuột nhẹ nhàng và tự động khôi phục con trỏ gốc của Windows khi thoát qua tiến trình giám sát `--guard`.
- **Tương tác & Chế độ chỉ giữ con trỏ:** bóng len vật lý kéo ném được trên màn hình, 4 đồ chơi tự chơi khi rảnh và chế độ **Chỉ giữ con trỏ** (ẩn thú cưng, giữ nguyên con trỏ đang chọn).

### Chụp màn hình, Chú thích & Chia sẻ
- **Chụp màn hình đa màn hình:** tự bắt cửa sổ theo thứ tự Z (`DWM`), kính lúp soi mã màu 4× (nhấn `C` sao chép `HEX`), tùy chọn chụp kèm thú cưng.
- **Chú thích Vector không phá hủy (13 công cụ):** chọn/di chuyển, hình chữ nhật, bo góc, hình tròn, mũi tên thẳng/cong, bút vẽ tự do, tô sáng, làm mờ Gaussian, Mosaic, che đen, đánh số bước, chèn chữ và Undo/Redo.
- **Ghim ảnh nổi (Pin to Screen):** cửa sổ không viền luôn nổi, lăn chuột phóng to/thu nhỏ, `Ctrl + Cuộn` chỉnh độ mờ, nhấp đúp thu gọn, xoay/lật, sửa chú thích lại, `Shift + Kéo` thả ra tệp PNG, thú cưng có thể đậu lên mép trên ảnh ghim.
- **Quay GIF, Chụp cuộn dọc, Lịch sử & Chia sẻ QR:** xuất ảnh động GIF89a (tùy chọn vòng click chuột), chụp cuộn dọc ghép ảnh tự động, cửa sổ xem lại lịch sử chụp, chia sẻ nhanh qua mã QR trong mạng LAN (không cần quyền Admin) và tùy chọn Webhook có xác nhận trước khi gửi.

### Tiện ích năng suất, Thuyết trình, Cài đặt & Đồng hành
- **18 công cụ màn hình & năng suất:** quét chữ ngoại tuyến bằng Windows 10/11 OCR, giỏ giữ tệp kéo-thả tạm, hút màu (`HEX`/`RGB`/`HSL` + 10 màu gần nhất), thước đo pixel tự bắt cạnh, lịch sử Clipboard (lọc trình quản lý mật khẩu, dán văn bản thuần), bảng trắng vẽ trực tiếp lên màn hình, đèn rọi Spotlight, kính lúp phóng đại trực tiếp (hiển thị được trong OBS/Zoom), và HUD phím bấm/click chuột (tắt mặc định).
- **Đồng hành thông minh & Tùy biến:** nhún nhịp theo âm thanh hệ thống (CoreAudio WASAPI), Pomodoro tập trung, nhắc nghỉ mắt 20-20-20, nhắc uống nước, ghi chú dán kèm checklist (pháo hoa chúc mừng khi hoàn thành mục), nhận biết ngữ cảnh (IDE/Terminal, pin yếu, CPU cao) và thống kê hoạt động ngày.
- **Cài đặt mượt mà & Gói `.petpack` v2:** thanh trượt âm lượng liên tục `0%–100%` nhớ mức âm lượng trước khi tắt tiếng, bộ ghi phím tắt bật/tắt toàn cục trực tiếp (tự kiểm tra xung đột), kéo-thả xuất/nhập gói `.petpack` v2 (ZIP lưu trọn diện mạo, phản ứng, màu điểm chạm và bộ con trỏ `.ani`, tương thích ngược v1), 3 chủ đề màu Sáng/Tối và **6 ngôn ngữ** (Tiếng Việt, English, 简体中文, 繁體中文, 日本語, 한국어).

## Danh sách 42 nhân vật 3D

| Nhóm | Nhân vật |
|---|---|
| **Mèo 3D (8)** | Mèo Đen, Mèo Cam, Mèo Trắng · Tim, Mèo Tam Thể, Mèo Vằn Bạc, Mèo Mướp, Mèo Xiêm, Mèo Noel (Santa Paws) |
| **Chiikawa (8)** | Chiikawa, Hachiware, Usagi, Momonga, Rakko, Kurimanju, Shisa, Furuhonya |
| **Đẳng Cấp Thú Cưng (8)** | Snowball (Thỏ), Max (Chó Sục), Duke (Chó Xù), Gidget (Phốc Sóc), Chloe (Mèo Mập), Mel (Chó Pug), Buddy (Lạp Xưởng), Norman (Chuột Lang) |
| **Siêu anh hùng (12)** | Voltpaw (Sét), Emberfox (Lửa), Frostbun (Băng), Bouldor (Địa chấn), Duskclaw (Bóng tối), Novahound (Tinh tú), Tideguin (Thủy), Bloompan (Hoa), Galewolf (Gió), Solalion (Mặt trời), Pulsechip (Sóng âm), Prismbara (Pha lê) |
| **Hoang dã (6)** | Cáo Đỏ (Red Fox), Gấu Trúc Đỏ (Red Panda), Cua Đỏ (Coral Crab), Chó Golden (Golden Retriever), Capybara đội quả Yuzu (Zen Capybara), Chim Cánh Cụt (Emperor Penguin) |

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
| `--test` | Chạy bộ tự kiểm đầy đủ (42 nhân vật 3D, Look Studio, 28 động tác, 8 phản ứng, 36 vật phẩm & 14 vai trò con trỏ, GPU D3D11, âm thanh, 6 ngôn ngữ, PetPack v2 và các công cụ màn hình) |
| `--dump-gallery <dir>` | Kết xuất ảnh PNG nhân vật, Look Studio, động tác 3D, bảng điều khiển Studio 5 tab, menu khay và trình chú thích |

## Nhúng thú cưng vào trang web

Bản web dùng chung mã nhân vật, động tác và dựng hình 3D với bản Windows và macOS (biên dịch sang WebAssembly), nên sửa nhân vật trong `src/` là áp dụng cho cả ba bản.

1. Lấy thư mục `pet` trong tệp `MyCursorPet-…-web.zip`, hoặc tự dựng thư mục `dist\web` (cần .NET SDK 10 và gói `wasm-tools`, cài một lần bằng quyền Quản trị: `dotnet workload install wasm-tools`):

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\web\build.ps1
   ```

2. Chép toàn bộ thư mục đó lên máy chủ, cùng tên miền với trang cần nhúng, ví dụ thành thư mục `/pet/`.
3. Thêm thẻ sau vào trước `</body>`:

   ```html
   <script src="/pet/pet.js" data-pet="solalion" data-scale="1" async></script>
   ```

Mở `/pet/` để xem thử từng nhân vật và sao chép thẻ nhúng. Trang phải được mở qua `http://` hoặc `https://`, không mở trực tiếp tệp từ ổ đĩa.

| Thuộc tính | Giá trị |
|---|---|
| `data-pet` | `solalion` (mặc định), `paw-orange`, `paw-black`, `paw-white`, `paw-calico`, `paw-silver`, `paw-tabby`, `paw-siamese`, `santa-paws`, `red-fox`, `red-panda`, `coral-crab`, `golden-dog`, `capybara`, `penguin`, `voltpaw`, `emberfox`, `frostbun`, `bouldor`, `duskclaw`, `novahound`, `tideguin`, `bloompan`, `galewolf`, `pulsechip`, `prismbara` |
| `data-scale` | Kích cỡ từ `0.4` đến `2`, mặc định `1` |
| `data-motion` | `always`: hiển thị cả trên thiết bị tắt hiệu ứng chuyển động. Mặc định thú cưng ẩn trên các thiết bị này |

- **Nhân vật:** nhóm Chiikawa và Đẳng Cấp Thú Cưng không có trong bản web vì là hình tượng của bên thứ ba. Danh sách loại trừ nằm ở `excludedGroups` trong `web/WebPet.cs`.
- **Chưa có trên web:** âm thanh, hiệu ứng năng lực của nhóm Anh hùng, bong bóng thoại và bảng Studio.
- **Máy chủ:** trả tệp `.wasm` với kiểu `application/wasm` và bật nén. Tệp `.br` và `.gz` đã tạo sẵn; tải khoảng 1,8 MB khi nén Brotli, khoảng 8 MB khi không nén. Đặt `Cache-Control: no-cache` cho `pet.js`, `worker.js` và `_framework/dotnet.js` để bản mới có hiệu lực ngay.
- **Trang có Content-Security-Policy:** cho phép `'wasm-unsafe-eval'` trong `script-src`.

## Bản macOS

Ứng dụng AppKit gốc trong `mac/`, dùng chung lõi 3D ở `src/` (biên dịch thành thư viện native). Không cần quyền Trợ năng hay Giám sát nhập liệu.

- **Có:** 42 nhân vật, đuổi theo con trỏ trên nhiều màn hình, phản ứng khi bấm, kéo, cuộn chuột, đồ chơi khi rảnh, âm thanh, tạm dừng.
- **Chưa có:** đổi con trỏ hệ thống, hiệu ứng năng lực của nhóm Anh hùng, bong bóng thoại, bảng Studio và bộ công cụ màn hình.
- **Tự dựng** (cần macOS, .NET SDK 10 và Xcode Command Line Tools): `bash mac/build.sh` tạo `dist/mac/MyCursorPet.app`.

## Phát hành phiên bản mới

Tạo tag có ghi chú rồi đẩy lên. GitHub Actions (`.github/workflows/release.yml`) dựng cả ba bản từ đúng commit đó và đăng lên Releases; nội dung ghi chú của tag là nội dung bản phát hành.

```powershell
git tag -a v1.2.0 -F ghi-chu.md --cleanup=verbatim
git push origin v1.2.0
```

## Thao tác & Phím tắt

- **Khay hệ thống:** nhấp 1 lần mở menu tai mèo nhanh; nhấp đúp mở bảng điều khiển Studio.
- **Trong bảng điều khiển Studio:** `← / →` đổi nhân vật, `1–6` chuyển tab, `Space` vỗ tay, `B` bật/tắt khung xương 3D, `Esc` ẩn bảng, nhấp đúp sân khấu 3D để đặt lại góc nhìn; kéo-thả tệp `.petpack` trực tiếp vào cửa sổ để áp dụng.

Mọi phím tắt toàn cục đều sửa được: mở **Studio → Cài đặt → Phím tắt**, bấm vào ô phím, sau đó nhấn tổ hợp mới (cần có `Ctrl` hoặc `Alt`). Nút mũi tên cạnh ô trả phím về mặc định. Ô màu đỏ là phím đang bị ứng dụng khác giữ.

| Phím tắt mặc định | Chức năng |
|---|---|
| `Ctrl + Alt + P` | Mở / ẩn bảng điều khiển Studio |
| `Alt + X` | Tạm dừng / tiếp tục và trả con trỏ hệ thống ngay |
| `Alt + S` | Chụp màn hình & vẽ chú thích |
| `Ctrl + Alt + T` | Ghim ảnh hoặc văn bản từ Clipboard lên màn hình |
| `Ctrl + Alt + O` | Quét chữ ngoại tuyến (Windows OCR) |
| `Alt + C` | Hút màu màn hình |
| `Alt + R` | Thước đo pixel tự bắt cạnh |
| (chưa gán) | Mở lịch sử Clipboard, gán phím trong **Cài đặt → Phím tắt** |
| `Ctrl + Alt + D` | Bảng vẽ trực tiếp lên màn hình |
| `Alt + L` | Bật / tắt đèn rọi Spotlight |
| `Ctrl + Alt + M` | Bật / tắt kính lúp phóng đại trực tiếp |
| `Alt + K` | Đổi mức phóng kính lúp / cỡ đèn rọi khi đang bật |
| `Alt + N` | Tạo ghi chú dán / checklist mới |

## Cấu trúc mã nguồn

```text
src/
  Desktop.cs           Điểm vào ứng dụng, luồng render VSync STA, phím tắt toàn cục, --guard và --test
  Characters.cs        Định nghĩa 42 nhân vật 3D (5 nhóm), PetLookOptions, 36 vật phẩm và giọng loài
  Cat.cs / Fur.cs      Khung xương 3D, động học ngược 4 chân, đổ bóng Soft/Flat/Velvet và tô màu bề mặt
  Surface.cs           Bộ rasterizer ellipsoid 3D song song xuất trực tiếp ra DIBSection và 4 kiểu viền
  Powers.cs            Hệ thống hạt năng lực GPU Direct3D 11 HLSL (Hardware / WARP / GDI+)
  Posture.cs           Hệ tọa độ camera 3D và dữ liệu trạng thái tư thế
  Pursuit.cs           Chuyển động đuổi theo mục tiêu với sub-stepping <= 6ms và khoảng an toàn điểm bấm
  Footwork.cs          Khóa chân theo thế giới chống trượt và điều chỉnh tỉ lệ theo DPI
  Movement.cs          Pha trộn dáng đi liên tục Walk -> Trot -> Gallop
  Gestures.cs          Bộ 28 cử chỉ và hoạt ảnh 3D thủ tục
  Kitten.cs            Máy trạng thái hành vi, 8 cờ phản ứng (ReactionFlags) và lúc gõ phím
  Keyboard.cs          Bàn phím của thú cưng: vị trí phím, chân chạm phím, ký tự nổi
  KeySense.cs          Đọc phím vừa gõ trên Windows, bỏ qua ô mật khẩu
  SpaceGuard.cs        Tránh che chữ và tìm chỗ trống để đứng
  Accents.cs           Bong bóng thoại, hiệu ứng cảm xúc, kính ngữ cảnh, nốt nhạc và khung xương
  Renderer.cs          Cầu nối dựng khung hình 3D vào DIBSection
  IdleToys.cs          4 đồ chơi tự chơi khi rảnh (bóng len, chuột cót, lông vũ, cá bông)
  YarnBall.cs          Quả bóng len vật lý kéo ném tương tác trên màn hình
  CursorToys.cs        Hệ thống 36 vật phẩm, PawPrint/Dot tùy chỉnh màu & cỡ, 14 vai trò OCR_* và vệt laser
  CursorSuite.cs       Bộ mã hóa .ani thuần C#, chuyển đổi GIF -> ANI, trình sửa Hotspot 6× và chỉ báo cuộn
  Effects.cs           Bộ trộn âm thanh đa kênh winmm waveOut (0–100%) từ tài nguyên WAV nhúng
  DesktopSense.cs      VSync (DwmFlush), CoreAudio WASAPI, phát hiện Admin/UAC, IDE, pin và CPU
  SnipTools.cs         Chụp đa màn hình, bắt cửa sổ DWM, trình vẽ vector 13 công cụ và chụp cuộn dọc
  PinAndShare.cs       Ghim ảnh nổi, lịch sử chụp, bộ mã hóa QR ISO/IEC 18004 và máy chủ chia sẻ LAN
  GifRecorder.cs       Bộ mã hóa GIF89a và cửa sổ quay vùng màn hình
  ProductivityTools.cs Windows OCR ngoại tuyến, giỏ thả tệp, hút màu, thước pixel và lịch sử Clipboard
  PresentationTools.cs Bảng vẽ trực tiếp, đèn rọi Spotlight, kính lúp sống và HUD phím/click
  CompanionTools.cs    Pomodoro, nhắc nghỉ mắt 20-20-20, nhắc uống nước và ghi chú dán checklist
  PetPack.cs           Xuất và nhập gói cấu hình .petpack v2 (ZIP, tương thích ngược v1)
  MultiPet.cs          Điều phối và dựng hình đội thú 1–3 nhân vật đồng thời
  Hotkeys.cs           Bảng 13 phím tắt toàn cục, kiểm tra trùng và lưu tùy chỉnh
  DailyStats.cs        Thống kê hoạt động hàng ngày
  Locale.cs            Bản địa hóa 6 ngôn ngữ (vi, en, zh-CN, zh-TW, ja, ko)
  DonateInfo.cs        Thông tin ủng hộ (Wise/Remitly, SWIFT) và trình tạo mã VietQR ngoại tuyến
  StudioWindow.cs      Bảng điều khiển Studio 6 tab (kèm tab Ủng hộ), Look Studio, bộ ghi phím tắt, 3 chủ đề Sáng/Tối
  TrayCatMenu.cs       Menu khay hệ thống bo góc tai mèo per-pixel alpha (5 nhóm nhân vật)
  app.manifest         Khai báo PerMonitorV2 DPI awareness
sounds/                15 tệp âm thanh WAV nhúng vào tệp thực thi khi biên dịch
mac/                   Ứng dụng macOS: App.swift (cửa sổ, thanh menu), MacPet.cs (cầu nối lõi), build.sh
web/
  WebPet.cs            Cầu nối lõi cho trình duyệt
  PetFrame.cs          Dựng từng khung hình từ mã lõi trong src/, dùng chung với bản macOS
  Drawing.cs           Thay System.Drawing bằng danh sách lệnh vẽ, dùng chung với bản macOS
  wwwroot/             pet.js (thẻ nhúng), worker.js (chạy nền), index.html (trang xem thử), donate.html (trang ủng hộ)
  build.ps1            Dựng dist\web
build.ps1              Kịch bản biên dịch một lệnh bằng csc.exe
```

## Ủng hộ dự án

MyCursorPet 3D được phát triển độc lập và phát hành miễn phí. Bạn có thể mở trực tiếp tab **Ủng hộ** trong bảng điều khiển **Studio** (kèm nút sao chép nhanh từng dòng và mã VietQR ngoại tuyến) hoặc mở trang [web/wwwroot/donate.html](web/wwwroot/donate.html).

### Donate via Wise / Remitly (Vietnam Bank Transfer)
- **Currency:** VND (Vietnamese Dong)
- **Account Holder Name:** NGUYEN DUC QUI
- **Bank Name:** VietinBank
- **Account Number:** `106875866606`
- **City / Country (if required):** Tay Ninh, Vietnam

### SWIFT (International Wire Transfer)
- **Beneficiary Name:** NGUYEN DUC QUI
- **Beneficiary Address:** Duc Hoa, Tay Ninh, Vietnam
- **Account Number:** `106875866606`
- **Bank Name:** Vietnam Joint Stock Commercial Bank for Industry and Trade (VietinBank)
- **Branch:** Duc Hoa Branch
- **SWIFT / BIC Code:** `ICBVVNVX`
- **Bank Address:** 108 Tran Hung Dao Street, Hoan Kiem District, Hanoi, Vietnam

## Bản quyền & Ghi công

- Xem chi tiết thành phần mã nguồn mở sử dụng lại trong [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
- Các nhân vật fan tribute (nhóm Chiikawa và Đẳng Cấp Thú Cưng) chỉ dành cho mục đích sử dụng cá nhân, không dùng cho mục đích thương mại.

---

## English

**MyCursorPet 3D** is a 3D pet that follows your cursor on Windows, macOS (14+, Apple Silicon and Intel) and web pages. Get it from [Releases](https://github.com/Ndqitisme/MyCursorPet/releases/latest). The Windows edition described below also includes a full cursor pack and a screen utility suite; it is written in C# 5 and compiled into a single ~2 MB `.exe` with zero external DLLs, zero SDK installs, and zero extra Registry writes (built directly with Windows' built-in `.NET Framework 4.x` `csc.exe`).

- **42 Real-Time 3D Pets & Look Studio:** 5 character groups (Cats, Chiikawa, Secret Life of Pets, 12 Superheroes, and 6 Wild animals: Red Fox, Red Panda, Coral Crab, Golden Retriever, Zen Capybara with Yuzu, Emperor Penguin), real-time shading modes (`Soft 3D` / `Flat` / `Velvet`), 4 outline styles (`Auto` / `Sticker` / `Thin` / `Off`), custom fur & eye colors, Direct3D 11 HLSL GPU elemental powers (`Hardware → WARP → GDI+`), 28 procedural 3D gestures, a little keyboard the pet types on along with you (right key, right character, put away when the mouse moves; characters stay hidden in password boxes, nothing is stored or sent), standing clear of the text under the pointer, 8 granular Reaction toggles, Showcase loop, 1–3 simultaneous multi-pet squad, and portable `.petpack` v2 presets.
- **Full 14-Role Windows Cursor Pack:** 36 character signature props, customizable `Paw Print` & `Dot` markers (color + `S / M / L` sizes), pure C# `.ani` encoder & `GIF → ANI` converter, 6× interactive Hotspot Editor, non-intrusive scroll indicator, `Safe Click Spot` clearance toggle, and automatic cursor-restore watchdog (`--guard`).
- **18 Desktop Capture, Productivity & Presentation Tools:** Multi-monitor DWM window-snap screenshot tool, 13-tool non-destructive vector annotator (Gaussian blur, mosaic, redaction, arrows, step numbers), pin-to-screen floating images, scrolling capture, GIF89a recorder, offline LAN QR sharing, Windows offline OCR, drag-and-drop file shelf, color picker, edge-snap pixel ruler, clipboard history, live screen draw, spotlight, live magnifier, presentation keystroke/click HUD, music beat dance, Pomodoro/eye-rest/hydration companion, and sticky checklist notes.
- **Build & Test (Windows 10/11 x64):**
  ```powershell
  powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test
  ```
- **Shortcuts:** `Ctrl+Alt+P` Studio · `Alt+X` pause/restore · `Alt+S/C/R/L/K/N` and `Ctrl+Alt+T/O/D/M` quick tools, all editable in Studio → Settings → Hotkeys · continuous `0–100%` volume slider · UI available in 6 languages (`vi`, `en`, `zh-CN`, `zh-TW`, `ja`, `ko`).
- **Support / Donate:** Open **Studio → Support** (1-click copy & offline VietQR) or [web/wwwroot/donate.html](web/wwwroot/donate.html) for Wise / Remitly (VND · VietinBank · `106875866606` · `NGUYEN DUC QUI`) and SWIFT (`ICBVVNVX`) details.
- **Notices:** See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). Fan-tribute characters are for personal, non-commercial use only.
