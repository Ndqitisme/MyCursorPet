# MyCursorPet 3D

Thú cưng 3D đồng hành cùng con trỏ chuột trên Windows, macOS và trang web, kèm bộ tiện ích màn hình trên Windows và macOS.

## Tải về

Bản mới nhất ở trang [Releases](https://github.com/Ndqitisme/MyCursorPet/releases/latest):

| Tệp | Dùng cho | Có gì |
|---|---|---|
| `MyCursorPet-…-windows-x64.zip` | Windows 10/11 64-bit | Đầy đủ: 42 nhân vật, bộ con trỏ Windows, năng lực GPU, Studio (20 ngôn ngữ) và 18 công cụ |
| [`MyCursorPet-OCR-Pack-win-x64.zip`](https://github.com/Ndqitisme/MyCursorPet/releases/download/v1.2.0/MyCursorPet-OCR-Pack-win-x64.zip) | Gói mở rộng OCR (Tùy chọn, Windows x64) | Thư mục `ocr\` đặt sẵn ONNX Runtime + DBNet + EasyOCR `latin_g2` (134/134 chữ Việt) + `PP-OCRv4` Trung/Anh (SHA-256 `manifest.json`) |
| `MyCursorPet-…-macos-universal.zip` | macOS 14 trở lên, Apple Silicon và Intel | 42 nhân vật, năng lực GPU, đội thú, Studio (20 ngôn ngữ) và 18 công cụ như bản Windows |
| `MyCursorPet-…-web.zip` | Trang web | Thẻ nhúng thú cưng và trang chơi thử (20 ngôn ngữ): 26 nhân vật, 28 động tác, né chữ, năng lực, âm thanh, bộ con trỏ, gói `.petpack` |

- **Windows:** giải nén, sau đó mở `MyCursorPet.exe`. Tệp chưa có chữ ký số nên SmartScreen có thể hiện cảnh báo: [kiểm tra tệp tải về](#an-toàn--quyền-riêng-tư) trước, sau đó bấm **More info → Run anyway**.
- **macOS:** giải nén, kéo `MyCursorPet.app` vào **Applications**, sau đó mở ứng dụng. Ở lần mở đầu, macOS chặn vì ứng dụng chưa đăng ký với Apple: vào **System Settings → Privacy & Security**, bấm **Open Anyway**. Điều khiển thú cưng bằng biểu tượng trên thanh menu.
- **Web:** xem [Nhúng thú cưng vào trang web](#nhúng-thú-cưng-vào-trang-web).

Phần dưới mô tả bản Windows. Bản Windows viết bằng C# 5, biên dịch trực tiếp bằng `.NET Framework 4.x` (`csc.exe`) có sẵn trên Windows thành **một tệp `.exe` duy nhất (~2 MB)**, không phụ thuộc thư viện hay DLL bên ngoài và chỉ ghi Registry khi bạn bật khởi động cùng Windows.

## Tính năng

### Thú cưng 3D, Look Studio & Hành vi tự nhiên
- **42 nhân vật 3D thời gian thực** (5 nhóm) dựng bằng rasterizer ellipsoid 3D song song xuất trực tiếp ra DIBSection trên luồng VSync riêng (`DwmFlush`), hỗ trợ `PerMonitorV2` HiDPI.
- **Look Studio (Tùy biến diện mạo thời gian thực):** 3 chế độ đổ bóng (**3D Mềm / Phẳng Flat / Nhung Velvet**), 4 kiểu đường viền (**Tự động / Viền trắng Sticker / Nét mảnh / Tắt**), **3 biến thể hoa văn lông thủ tục** cho toàn bộ 42 nhân vật (kèm 3 thẻ chân dung mini xoay đồng bộ cùng góc nhìn sân khấu 3D), cùng bảng màu nhanh và bánh xe chọn màu tự do cho **màu lông**, **màu vân** và **màu vòng mắt**.
- **28 động tác 3D thủ tục, Đập trúng điểm bấm & 9 phản ứng tùy biến:** đuổi theo con trỏ mượt mà, bước tới đập chân trúng đúng điểm nhấp chuột thật rồi lùi êm về chỗ trống, nối mượt nhịp click đúp/liên hoàn, lọc thông minh tránh đập nhầm khi kéo chọn chữ hoặc kéo viền cửa sổ, cử chỉ giữ yên 0,5 giây rồi nhả để vờn bóng len 1,2 giây, động học ngược 4 chân chống trượt, pha trộn dáng đi `Walk → Trot → Gallop`, 16 hành vi kinh điển + 12 động tác 3D nâng cao (lộn ngược 360°, phanh trượt Drift khi đảo chiều nhanh, rình vồ mồi, đuổi bắt đuôi, đứng vẫy tay, hắt hơi, ngáp vươn rũ, lăn ngửa bụng, nhảy ăn mừng, thò đầu ngó, đập bàn Bongo, tuyệt chiêu nhóm), **9 công tắc bật/tắt từng phản ứng riêng lẻ** (gồm **Âm bước chân êm** tổng hợp PCM16 0 KB trong RAM theo 5 nhóm trọng lượng loài) và chế độ **Trình diễn (Showcase)** xoay vòng tự động trên sân khấu 3D kèm 15 hiệu ứng âm thanh WAV đa kênh (`winmm waveOut`).
- **Hiệu ứng GPU Direct3D 11 (HLSL):** 12 hiệu ứng nguyên tố (**Sét, Lửa, Băng, Địa chấn, Bóng tối, Tinh tú, Thủy, Hoa, Gió, Mặt trời, Sóng âm, Pha lê**) tự động dự phòng `Hardware D3D11 → WARP → GDI+`.
- **Gõ bàn phím theo bạn:** khi bạn gõ, thú cưng lấy bàn phím nhỏ ra, chân chạm đúng phím vừa gõ và ký tự nổi lên bên cạnh, kể cả chữ có dấu từ UniKey. Thú cưng ngồi yên một chỗ để gõ, chỉ đổi chỗ khi chữ bạn nhập chạy tới nơi nó đang ngồi. Di chuột thì bàn phím được cất đi. Phím chỉ nằm trong bộ nhớ lúc vẽ, không lưu và không gửi đi. Ở ô mật khẩu, thú cưng vẫn gõ nhưng không hiện ký tự và không sáng phím; dòng nhập mật khẩu trong cửa sổ lệnh (`sudo`, `ssh`) thì Windows không cho biết, nên tắt tính năng tại **Studio → Cài đặt → Chung** trước khi nhập ở đó.
- **Không che nội dung:** khi con trỏ nằm trên chữ, thú cưng đứng lệch khỏi dòng đang đọc và đứng yên trong lúc bôi đen hoặc kéo viền cửa sổ; khi con trỏ dừng, thú cưng tìm chỗ trống gần đó để đứng. Khi chữ chạy tới chỗ đang đứng, thú cưng dời sang chỗ trống khác. Tính năng này đọc điểm ảnh quanh con trỏ và quanh thú cưng, cùng vị trí con trỏ nhập liệu; xử lý trên máy, không đọc nội dung chữ và không lưu. Bật/tắt tại **Studio → Cài đặt → Chung**.
- **Nhẹ & không làm phiền:** tự mờ khi gõ phím (nếu tắt bàn phím của thú cưng), tự thu nhỏ khi mở menu, tự ẩn khi có ứng dụng toàn màn hình, ẩn khỏi ảnh chụp/quay màn hình theo mặc định, nhận biết cửa sổ quyền Quản trị (UAC), cùng **Đội thú đồng hành 1–3 nhân vật** (mặc định **1 con**, cấu hình ngay trong **Studio → Cài đặt → Chung**, khi ngồi nghỉ trao đổi ánh mắt/gật đầu vi mô và chuỗi "truyền tin double-take" êm ái không rời chân).

### Bộ con trỏ Windows 14 vai trò & Đồ chơi tương tác
- **36 con trỏ vật phẩm đặc trưng theo nhân vật + 14 kiểu con trỏ 1 cú nhấp:** tự đổi vật phẩm theo nhân vật đang chọn hoặc chuyển nhanh sang con trỏ **Dấu chân (Paw Print)** và **Chấm tròn (Dot)** có thể tùy chỉnh màu sắc và 3 kích cỡ (`S / M / L`), cùng công tắc **Tránh che điểm bấm** giúp thú đứng lùi một khoảng an toàn quanh điểm nhấp và con trỏ văn bản.
- **Bộ con trỏ Windows đầy đủ 14 vai trò (`OCR_*`) & Trình chỉnh Hotspot:** hỗ trợ con trỏ động `.ani` thuần C#, tự chuyển đổi `GIF → ANI`, hộp thoại tùy chỉnh nâng cao phóng đại 6× để chỉnh chính xác điểm chạm (Hotspot) theo từng vai trò (`Normal`, `AppStarting`, `Wait`, `Hand`, `IBeam`, `SizeAll`...), chỉ báo hướng cuộn chuột nhẹ nhàng và tự động khôi phục con trỏ gốc của Windows khi thoát, kể cả khi ứng dụng bị tắt đột ngột, qua tiến trình giám sát `--guard`.
- **Tương tác & Chế độ chỉ giữ con trỏ:** bóng len vật lý kéo ném được trên màn hình, 4 đồ chơi tự chơi khi rảnh và chế độ **Chỉ giữ con trỏ** (ẩn thú cưng, giữ nguyên con trỏ đang chọn).

### Chụp màn hình, Chú thích Vector & OCR Đa ngôn ngữ (V2)
- **Chụp màn hình đa màn hình & Thanh công cụ tối giản 1 hàng:** tự bắt cửa sổ theo thứ tự Z (`DWM`, bỏ qua cửa sổ ẩn UWP), kính lúp soi mã màu 6× co giãn theo DPI (`C` sao chép `HEX`), huy hiệu thú cưng bật/tắt chụp kèm thú cưng ngay trên thanh công cụ 1 hàng kiểu WeChat/Zalo (29 biểu tượng vector GDI+ đồng nhất, Light/Dark Mode, 20 ngôn ngữ) kèm Sub-toolbar ngữ cảnh chỉ mở khi chọn công cụ vẽ.
- **Chú thích Vector không phá hủy (15 chế độ, không nút "Chọn" thừa):** khoanh xong chỉnh được ngay 8 tay nắm hoặc nhấp đúp sao chép; bấm trúng nét cũ để kéo, chỉnh đầu/cuối hoặc điểm uốn cong Bezier; gồm Hình khối (`Vuông`, `Bo góc`, `Elip/Tròn`, `Đường thẳng`), Mũi tên (`Thẳng`, `Cong`), Bút (`Nét mịn`, `Dạ quang`), Bảo mật (`Cọ quét Mosaic`, `Khung Mosaic`, `Làm mờ Gaussian`, `Che đen` dùng lớp đệm mượt 60fps trên màn 4K), Đánh số bước `1·2·3` và Chữ inline tự co giãn hỗ trợ IME Việt/Trung (`Chữ viền` / `Thẻ nền`), giữ `Shift` khóa tỷ lệ `1:1`/góc `45°`, phím mũi tên dịch `1px`/`10px`, Undo/Redo đồng bộ theo vùng chọn.
- **Chụp cuộn dọc có Live Preview & Cuộn thủ công:** khung chọn cố định kèm tấm xem trước ảnh dài trực tiếp theo thời gian thực (tới `80` khung / `24.000 px`), bỏ qua sticky header/footer, tự chuyển sang chế độ **Cuộn thủ công** nếu ứng dụng bên dưới chặn cuộn giả lập và trả lại đúng vị trí con trỏ.
- **OCR ngoại tuyến 2 tầng & Dịch nhanh (Opt-in):**
  - **Tầng 1 (Có sẵn, 0 MB tải thêm):** Windows 10/11 WinRT OCR đã tối ưu tiền xử lý ảnh nền tối (IDE/Terminal), khử khoảng trắng thừa giữa ký tự CJK, chuẩn hóa Unicode NFC và giao diện **OCR Overlay chọn trực tiếp từng từ/dòng trên ảnh** kèm bảng văn bản đa phông (`RichTextBox`, không tự ghi đè Clipboard).
  - **Tầng 2 (Tùy chọn — Thư mục mở rộng thủ công `ocr\`):** hỗ trợ **ONNX Runtime (`DBNet` + `EasyOCR latin_g2` 134/134 chữ Tiếng Việt có dấu chồng + `PP-OCRv4` Tiếng Trung/Anh)** hoặc **Tesseract 5 Native** qua tiến trình phụ `--ocr-worker` tách biệt, giúp tệp `MyCursorPet.exe` vẫn giữ nguyên **~2 MB** cho người dùng không cần OCR chuyên sâu. Xem hướng dẫn đặt tệp ở mục [Gói OCR Ngoại Tuyến Tầng 2 (`ocr\`)](#gói-ocr-ngoại-tuyến-tầng-2-ocr).
  - **Dịch nhanh (`L`):** tắt gửi mạng theo mặc định (100% offline), chỉ gửi phần văn bản sau khi người dùng xác nhận ở hộp thoại opt-in và phủ bản dịch trực tiếp lên dòng gốc (giữ `Space` để soi lại ảnh gốc).
- **Ghim ảnh nổi (Pin to Screen), Quay GIF, Lịch sử & Chia sẻ QR:** ảnh ghim không viền luôn nổi có bóng mềm, đủ 20 ngôn ngữ, tích hợp **Trích xuất chữ (OCR)** và **Dịch** ngay trên ảnh ghim lẫn Lịch sử ảnh chụp; quay GIF89a và chia sẻ QR nội mạng LAN không cần quyền Admin.

### Tiện ích năng suất, Thuyết trình, Cài đặt & Đồng hành
- **18 công cụ màn hình & năng suất:** giỏ giữ tệp kéo-thả tạm, hút màu (`HEX`/`RGB`/`HSL` + 10 màu gần nhất), thước đo pixel tự bắt cạnh, lịch sử Clipboard (lọc trình quản lý mật khẩu, dán văn bản thuần), bảng trắng vẽ trực tiếp lên màn hình, đèn rọi Spotlight, kính lúp phóng đại trực tiếp (hiển thị được trong OBS/Zoom), và HUD phím bấm/click chuột (tắt mặc định).
- **Đồng hành thông minh & Tùy biến:** nhún nhịp theo âm thanh hệ thống (CoreAudio WASAPI), Pomodoro tập trung, nhắc nghỉ mắt 20-20-20, nhắc uống nước, ghi chú dán kèm checklist (pháo hoa chúc mừng khi hoàn thành mục), nhận biết ngữ cảnh (IDE/Terminal, pin yếu, CPU cao) và thống kê hoạt động ngày.
- **Cài đặt mượt mà & Gói `.petpack` v2:** Bảng cấu hình Studio lần đầu mở đúng **trung tâm màn hình** và tự **lưu/khôi phục tọa độ** sau mỗi lần di chuyển (có kẹp an toàn khi rút màn hình rời); thanh trượt âm lượng liên tục `0%–100%` nhớ mức âm lượng trước khi tắt tiếng, bộ ghi phím tắt bật/tắt toàn cục trực tiếp (tự kiểm tra xung đột), kéo-thả xuất/nhập gói `.petpack` v2 (ZIP lưu trọn diện mạo, phản ứng, màu điểm chạm và bộ con trỏ `.ani`, tương thích ngược v1), 3 chủ đề màu Sáng/Tối và **20 ngôn ngữ kèm thanh tìm kiếm tức thì** (`Tiếng Việt`, `English`, `简体中文`, `繁體中文`, `日本語`, `한국어`, `Español`, `Français`, `Deutsch`, `Português`, `Русский`, `Bahasa Indonesia`, `ไทย`, `Italiano`, `Türkçe`, `Polski`, `Nederlands`, `Українська`, `Bahasa Melayu`, `हिन्दी`).

## An toàn & quyền riêng tư

Bản Windows có vài chức năng mà phần mềm độc hại cũng hay dùng, lại chưa có chữ ký số, nên một số trình diệt virus có thể báo nhầm. Dưới đây là lý do của từng chức năng và nơi xem mã.

| Chức năng | Dùng để làm gì | Khi nào chạy | Mã nguồn |
|---|---|---|---|
| Đọc phím vừa gõ | Thú cưng gõ bàn phím theo bạn. Phím chỉ nằm trong bộ nhớ lúc vẽ, không lưu, không gửi đi | Mặc định bật, tắt tại **Studio → Cài đặt → Chung** | `KeySense.cs` |
| Theo dõi Clipboard | Lịch sử Clipboard, giữ trong bộ nhớ, bỏ qua mục từ trình quản lý mật khẩu | Từ lần đầu bạn mở lịch sử hoặc gán phím tắt cho nó | `ProductivityTools.cs` |
| Tiến trình thứ hai `--guard` | Trả con trỏ gốc cho Windows nếu ứng dụng bị tắt đột ngột. Nếu bạn tắt cả cây tiến trình, con trỏ trở lại ở lần mở ứng dụng hoặc đăng nhập sau | Khi đang thay con trỏ Windows, tự thoát theo ứng dụng | `Desktop.cs` |
| Đọc điểm ảnh, chụp màn hình | Tránh che chữ và các công cụ chụp, quay, hút màu | Tránh che chữ mặc định bật; công cụ khi bạn mở | `SpaceGuard.cs`, `SnipOverlay.cs` |
| Ẩn khỏi ảnh chụp màn hình | Thú cưng không lọt vào ảnh chụp và cuộc gọi | Mặc định bật, tắt được trong Studio | `Desktop.cs` |
| Khởi động cùng Windows | Ghi một mục trong khóa `Run` của riêng tài khoản bạn | Khi bạn bật | `DesktopSense.cs` |
| Mở cổng mạng LAN | Chia sẻ ảnh qua mã QR, địa chỉ có mã ngẫu nhiên | Khi cửa sổ QR đang mở | `PinAndShare.cs` |
| Gửi dữ liệu ra Internet | Dịch chữ, hoặc tải ảnh lên địa chỉ bạn tự nhập | Sau khi bạn đồng ý (dịch: hỏi ở lần đầu, tải ảnh: hỏi mỗi lần) | `OcrEngine.cs`, `PinAndShare.cs` |

**Kiểm tra tệp tải về:** chỉ tải từ trang [Releases](https://github.com/Ndqitisme/MyCursorPet/releases). Lấy mã SHA-256 của tệp ZIP rồi so với dòng tương ứng trong `SHA256SUMS.txt` ở cùng bản phát hành:

```powershell
Get-FileHash .\MyCursorPet-*-windows-x64.zip
```

Từ bản 1.3.7, **Properties → Details** của `MyCursorPet.exe` ghi tên, hãng `Ndqitisme` và số phiên bản. Bản phát hành do GitHub Actions dựng từ mã nguồn công khai, và bạn có thể [tự biên dịch](#yêu-cầu--biên-dịch).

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
| `--test` | Chạy bộ tự kiểm đầy đủ (42 nhân vật 3D, Look Studio 3 biến thể hoa văn, 28 động tác, 9 phản ứng, 36 vật phẩm & 14 vai trò con trỏ, GPU D3D11, âm thanh + bước chân PCM16, 20 ngôn ngữ, PetPack v2, Chụp/Chú thích/Cuộn V2 và OCR 2 tầng) |
| `--dump-gallery <dir>` | Kết xuất ảnh PNG nhân vật, Look Studio, động tác 3D, bảng điều khiển Studio 6 tab, menu khay, thanh chụp V2, chụp cuộn Live Preview và OCR Overlay |
| `--ocr-worker` | Chế độ tiến trình phụ nội bộ cho OCR Tầng 2 (tự khởi chạy theo nhu cầu khi đã đặt thư mục `ocr\`, tự thoát sau 300 giây nhàn rỗi) |

## Gói OCR Ngoại Tuyến Tầng 2 (`ocr\`)

Để giữ tệp `MyCursorPet.exe` gọn nhẹ **~2 MB** cho mọi người dùng, bộ nhận diện **Tiếng Việt có dấu chồng (`ệ, ộ, ữ, ẳ, đ`) và Tiếng Trung độ chính xác cao ngoại tuyến (Tầng 2)** được thiết kế dạng **thư mục mở rộng đặt tay (Manual Drop-In)** — ứng dụng không tự động tải tệp lớn chạy ngầm.

### Thứ tự tìm thư mục (ưu tiên từ trên xuống)
1. **Bản di động (ưu tiên 1):** `<Thư mục chứa MyCursorPet.exe>\ocr\`
2. **Thư mục người dùng (ưu tiên 2):** `%LocalAppData%\MyCursorPet\ocr\`

### Hai bố cục tệp được hỗ trợ

**Bố cục A (Khuyến nghị) — ONNX Runtime Dual Pipeline** *(có sẵn gói nén [`MyCursorPet-OCR-Pack-win-x64.zip`](https://github.com/Ndqitisme/MyCursorPet/releases/download/v1.2.0/MyCursorPet-OCR-Pack-win-x64.zip) ở bản 1.2.0, dùng được cho các bản sau — tải về giải nén ra thư mục `ocr\` đặt cạnh `MyCursorPet.exe` là dùng ngay)*:
- `onnxruntime.dll` *(Microsoft ONNX Runtime x64, ORT API `>= 10`)*
- `ch_PP-OCRv4_det_infer.onnx` *(hoặc tên ngắn `det.onnx` — DBNet phát hiện dòng chữ)*
- Kèm ít nhất 1 cặp mô hình nhận diện:
  - **Tiếng Việt / Latin (134/134 chữ Việt có dấu):** `latin_g2.onnx` *(hoặc `itext-EasyOCR-latin_g2.onnx` / `rec_latin.onnx`)* + `latin_g2_dict.txt` *(hoặc `latin_dict.txt`)*
  - **Tiếng Trung / Tiếng Anh:** `ch_PP-OCRv4_rec_infer.onnx` *(hoặc `rec_ch.onnx`)* + `ppocr_keys_v1.txt`

**Bố cục B (Dự phòng) — Tesseract 5 Native:**
- `tesseract50.dll` *(hoặc `libtesseract-5.dll`, cùng tệp `leptonica*.dll` đi kèm trong cùng thư mục)*
- `tessdata\vie.traineddata` *(bắt buộc)* + tùy chọn `tessdata\chi_sim.traineddata`, `tessdata\chi_tra.traineddata`, `tessdata\eng.traineddata`

*(Tùy chọn kiểm tra toàn vẹn: đặt kèm `manifest.json` hoặc `sha256sums.txt` trong thư mục `ocr\`; khi có tệp kiểm tra, tệp DLL thực thi (`onnxruntime.dll` hoặc `tesseract50.dll`) bắt buộc phải nằm trong danh sách. Ứng dụng tự xác minh kích thước & SHA-256 trước khi nạp DLL và tự lùi êm về Windows OCR Tầng 1 nếu thiếu/hỏng tệp.)*

```json
{
  "files": [
    { "path": "onnxruntime.dll", "size": 15800000, "sha256": "<64-ký-tự-hex-sha256>" },
    { "path": "ch_PP-OCRv4_det_infer.onnx", "size": 4740000, "sha256": "<64-ký-tự-hex-sha256>" }
  ]
}
```

### Cách kích hoạt không cần khởi động lại
1. Trong bảng **Trích xuất chữ (OCR)**, bấm **Mở thư mục OCR** (ứng dụng tự tạo sẵn thư mục phù hợp và mở File Explorer).
2. Chép các tệp theo **Bố cục A** hoặc **Bố cục B** vào thư mục đó.
3. Bấm **Quét lại gói** — Tầng 2 kích hoạt ngay lập tức, không cần tắt mở lại MyCursorPet.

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

Mở `/pet/` để chơi thử: đổi nhân vật, diện mạo, 28 động tác, từng phản ứng, khả năng né chữ và các công cụ, sau đó sao chép thẻ nhúng ở mục **Nhúng**. Trang phải được mở qua `http://` hoặc `https://`, không mở trực tiếp tệp từ ổ đĩa.

Để đặt cả bảng chơi thử vào một trang giới thiệu, dán khung sau vào chỗ muốn hiện:

```html
<iframe src="/pet/?pet=solalion" title="Chơi thử MyCursorPet" style="width:100%;height:760px;border:0" allow="autoplay; clipboard-write; compute-pressure" loading="lazy"></iframe>
```

Khung nhận thêm `tab` (`pets`, `actions`, `reactions`, `text`, `look`, `tools`) để mở sẵn một mục, `lang` (`vi`, `en`, `zh-CN`, `zh-TW`, `ja`, `ko`, `es`, `fr`, `de`, `pt-BR`, `ru`, `id`, `th`, `it`, `tr`, `pl`, `nl`, `uk`, `ms`, `hi`), và `theme` (`light`, `dark`) khi trang chứa nó chỉ có một chế độ sáng tối; ví dụ `/pet/?pet=red-fox&tab=text&theme=light`. Trong khung, thú cưng chỉ chạy trong phạm vi của khung; muốn thú cưng chạy trên cả trang thì dùng thẻ `<script>` ở trên.

| Thuộc tính | Giá trị |
|---|---|
| `data-pet` | `solalion` (mặc định), `paw-orange`, `paw-black`, `paw-white`, `paw-calico`, `paw-silver`, `paw-tabby`, `paw-siamese`, `santa-paws`, `red-fox`, `red-panda`, `coral-crab`, `golden-dog`, `capybara`, `penguin`, `voltpaw`, `emberfox`, `frostbun`, `bouldor`, `duskclaw`, `novahound`, `tideguin`, `bloompan`, `galewolf`, `pulsechip`, `prismbara` |
| `data-scale` | Kích cỡ từ `0.4` đến `2`, mặc định `1` |
| `data-squad` | Số thú cưng cùng ra: `1` (mặc định), `2`, `3` |
| `data-volume` | Âm lượng từ `0` (mặc định, tắt tiếng) đến `100`. Trình duyệt chỉ cho phát tiếng sau khi người xem đã nhấp hoặc chạm vào trang |
| `data-language` | Ngôn ngữ của bong bóng thoại và lời nhắc, cùng các mã như `lang` ở trên. Mặc định theo thuộc tính `lang` của trang |
| `data-pack` | Địa chỉ một tệp `.petpack` xuất từ bản Windows hoặc trang chơi thử. Thuộc tính khác trên thẻ được ưu tiên hơn |
| `data-cursor` | Con trỏ của trang: `none` (mặc định, giữ nguyên), `signature` (vật phẩm của nhân vật), `paw`, `dot`, `laser`, `fish`, `yarn`, `feather`, `mouse`, `sword`, `book`, `peach`, `carrot` |
| `data-cursor-pack` | `on` (mặc định) hoặc `off`: đổi cả con trỏ liên kết, chữ, chờ, di chuyển, kéo cỡ, cấm, trợ giúp theo `data-cursor` |
| `data-marker`, `data-marker-size` | Màu (`auto` hoặc `#RRGGBB`) và cỡ (`0`, `1`, `2`) của con trỏ `paw`, `dot` |
| `data-power` | Năng lực: `auto` (mặc định), `none`, `lightning`, `fire`, `ice`, `quake`, `shadow`, `stars`, `water`, `nature`, `wind`, `solar`, `sonic`, `crystal` |
| `data-toy` | Đồ chơi lúc rảnh: `any` (mặc định), `none`, `yarn`, `mouse`, `feather`, `fish` |
| `data-shading`, `data-outline`, `data-variant` | Đổ bóng `soft`, `flat`, `velvet`; viền `auto`, `white`, `thin`, `none`; hoa văn `0`, `1`, `2` |
| `data-fur`, `data-mark`, `data-eye` | Màu lông, vân, mắt: `auto` hoặc `#RRGGBB` |
| `data-theme`, `data-opacity` | Màu len `0` vàng, `1` đỏ, `2` hổ phách; độ rõ từ `10` đến `100` |
| `data-avoid-text`, `data-find-space` | `on` (mặc định) hoặc `off`: tránh che chữ, đứng vào chỗ trống |
| `data-keyboard`, `data-music`, `data-sleep` | `on` (mặc định) hoặc `off`: gõ bàn phím theo người xem, nhún theo nhạc của trang, tự ngủ |
| `data-clearance`, `data-glasses`, `data-bones` | `off` (mặc định) hoặc `on`: tránh che điểm bấm, đeo kính, hiện khung xương |
| `data-context` | `on` (mặc định) hoặc `off`: đeo kính khi người xem đọc hoặc gõ mã nguồn, đổ mồ hôi khi pin từ 20% trở xuống hoặc máy quá tải |
| `data-eye-rest`, `data-hydration` | `off` (mặc định) hoặc `on`: nhắc nghỉ mắt mỗi 20 phút, nhắc uống nước mỗi 45 phút |
| `data-cursor-only`, `data-hotkeys` | `off` (mặc định) hoặc `on`: ẩn thú cưng nhưng giữ con trỏ; `Alt + X` để tạm dừng |
| `data-reactions` | Tổng các phản ứng được bật, mặc định `511`; giá trị từng phản ứng ở `ReactionFlags` trong `src/Kitten.cs` |
| `data-motion` | `always`: hiển thị cả trên thiết bị tắt hiệu ứng chuyển động. Mặc định thú cưng ẩn trên các thiết bị này |

Trang có thể điều khiển thú cưng qua `window.MyCursorPet`, với cùng tên tùy chọn viết liền kiểu `avoidText`:

```js
const pet = await MyCursorPet.ready;
pet.set({ pet: 'red-fox', volume: 60 });
pet.act('backflip');              // tên 28 động tác: ActionKeys trong src/StudioWindow.cs
pet.say('Tải ứng dụng ở đây nè!', 5);
pet.throwYarn();                  // pet.putYarnAway() để cất
pet.pause();                      // pet.resume() để tiếp tục
await pet.pomodoro();             // bật hoặc tắt hẹn giờ tập trung 25 phút, nghỉ 5 phút
await pet.useCursor(file);        // ảnh con trỏ riêng: .png, .gif, .cur, .ico, .ani
await pet.importPack(file);       // tệp .petpack; pet.exportPack() trả về một Blob
addEventListener('mycursorpet', e => console.log(e.detail.state));
pet.stop();                       // gỡ thú cưng khỏi trang
```

Trên điện thoại và máy tính bảng, ngón tay thay cho chuột:

| Chuột, bàn phím | Ngón tay |
|---|---|
| Di chuột, nhấp trái, nhấp đúp | Rê, chạm, chạm hai lần |
| Nhấp phải; nút giữa | Chạm hai ngón; chạm ba ngón cùng lúc |
| Nhấn giữ rồi thả, kéo ra cuộn len, lắc, vuốt ve | Giữ nửa giây rồi nhấc, kéo, lắc, xoa chậm trên mình bé |
| Lăn bánh xe | Vuốt hai ngón, hoặc cuộn trang |
| Ném cuộn len; nhấp phải để cất | Kéo rồi buông tay; chạm nhanh hai lần vào cuộn len |
| Gõ phím | Bàn phím ảo |
| Con trỏ của trang | Vật được chọn nằm ở chỗ vừa chạm |
| Kéo thả tệp `.petpack`, phím tắt của trang chơi thử | Các nút trong mục **Công cụ** và các thẻ |

Thẻ `<script>` không giữ thao tác nào của trang: ngón tay vẫn cuộn và phóng to trang như thường, nên kéo ra cuộn len chỉ có ở những vùng mà trang đặt `touch-action: none`, như sân của trang chơi thử. Khi trang chơi thử nằm trong khung cao hơn màn hình và bảng bên dưới sân chưa hiện ra, vuốt lên xuống trên sân sẽ cuộn trang bên ngoài.

- **Nhân vật:** 16 nhân vật nhóm Chiikawa và Đẳng Cấp Thú Cưng không có trong bản web vì là hình tượng của bên thứ ba mà dự án không có giấy phép. Gói `.petpack` dùng các nhân vật này vẫn mở được, thú cưng đang chọn được giữ lại. Danh sách loại trừ nằm ở `excludedGroups` trong `web/WebPet.cs`.
- **Pin và mức tải:** đọc được trên Chrome và Edge, qua `https`; nơi khác phần này tự bỏ qua.
- **Ngôn ngữ:** lời lấy từ `src/Locale.cs` lúc dựng; phần chỉ có trên web nằm ở `web/words/extra.json`.
- **Né chữ:** trang web không được đọc điểm ảnh của chính mình, nên thú cưng hỏi trình duyệt vị trí các dòng chữ và hình ảnh rồi dùng cùng cách chọn chỗ đứng với bản Windows. Khung `<iframe>` được coi như một hình; ảnh nền đặt bằng CSS thì không nhìn thấy được. Thêm `data-pet-ignore` vào phần tử mà thú cưng được phép đứng lên.
- **Riêng tư:** phím và vị trí chữ chỉ dùng để vẽ trong trình duyệt, không lưu và không gửi đi. Ở ô mật khẩu, ô thẻ và ô mã một lần, thú cưng gõ nhưng không hiện ký tự.
- **Nhún theo nhạc:** chạy trên Chrome và Edge với nhạc và video của chính trang đó.
- **Chỉ có trên Windows:** bộ công cụ màn hình (chụp, OCR, ghim, bảng vẽ, thước, kính lúp), phím tắt toàn cục và con trỏ ngoài trang web: trình duyệt không cho trang web làm những việc này.
- **Máy chủ:** trả tệp `.wasm` với kiểu `application/wasm` và bật nén. Tệp `.br` và `.gz` đã tạo sẵn; tải khoảng 2 MB khi nén Brotli, khoảng 9 MB khi không nén; âm thanh chỉ tải khi được bật. Đặt `Cache-Control: no-cache` cho `pet.js`, `worker.js`, `power.js`, `pack.js`, `play.js`, `play.css`, `words/` và `_framework/dotnet.js` để bản mới có hiệu lực ngay. Nơi không đặt được, trình duyệt vẫn lấy bản mới nhờ số `?v=`: sửa tệp nào trong `web/wwwroot` thì đổi số này ở `index.html` và `version` trong `pet.js`, và thêm `?v=` vào địa chỉ `pet.js` trong thẻ nhúng.
- **Trang có Content-Security-Policy:** cho phép `'wasm-unsafe-eval'` trong `script-src`.

## Bản macOS

Ứng dụng AppKit và SwiftUI gốc trong `mac/`, dùng chung lõi 3D, hành vi, năng lực, đội thú và 20 ngôn ngữ ở `src/` (biên dịch thành thư viện native), nên thú cưng cư xử như trên Windows.

- **Thú cưng:** 42 nhân vật, Look Studio (đổ bóng, viền, hoa văn, màu lông, màu mắt), 12 năng lực vẽ bằng Metal, đội thú 1–3 con, 28 động tác, 9 công tắc phản ứng, tiếng bước chân, bóng len kéo ném, đồ chơi khi rảnh, bàn phím gõ theo bạn, bong bóng thoại, tránh che chữ và tìm chỗ trống để đứng, nhảy theo nhạc.
- **Studio:** 6 tab, 3 chủ đề sáng/tối, sân khấu 3D, tìm 20 ngôn ngữ, sửa 13 phím tắt, xuất/nhập `.petpack` dùng chung với Windows, tab Ủng hộ kèm VietQR.
- **Công cụ:** chụp màn hình bắt cửa sổ với 15 kiểu chú thích và kính lúp 6×, chụp cuộn, quay GIF, ghim ảnh và chữ, lịch sử chụp, chia sẻ QR qua LAN và webhook, nhận dạng chữ (Apple Vision, chạy trên máy), dịch khi bạn đồng ý, hút màu, thước pixel, lịch sử Clipboard, giỏ thả tệp, vẽ lên màn hình, đèn rọi, kính lúp, hiện phím bấm, ghi chú checklist, Pomodoro, nhắc nghỉ mắt và uống nước.
- **Phím tắt:** thay `Alt` hay `Ctrl + Alt` của Windows bằng `⌃⌥` (Control + Option), giữ nguyên chữ cái: `⌃⌥P` Studio, `⌃⌥S` chụp, `⌃⌥X` tạm dừng… Đổi trong **Studio → Cài đặt → Phím tắt**.
- **Quyền:** thú cưng chạy không cần quyền nào. macOS chỉ hỏi khi bạn dùng tới:

  | Quyền | Cần cho |
  |---|---|
  | Ghi màn hình | Chụp, GIF, nhận dạng chữ, hút màu, thước, kính lúp, tìm chỗ trống, nhảy theo nhạc |
  | Giám sát đầu vào | Hiện đúng phím bạn gõ trên bàn phím của thú cưng và ở công cụ hiện phím bấm |
  | Trợ năng | Tự cuộn khi chụp cuộn, tự dán từ lịch sử Clipboard, né dòng đang gõ |

- **macOS không cho làm, nên không có:**
  - Thay con trỏ của cả hệ thống, bộ con trỏ 14 vai trò, tệp `.ani`/`.cur` và trình sửa điểm bấm: không có giao diện công khai nào để đổi con trỏ của ứng dụng khác. Món đồ của thú cưng đi kèm ngay cạnh con trỏ thay cho việc này.
  - Gói OCR Tầng 2: là thư viện DLL của Windows. Apple Vision đọc được tiếng Việt, Trung, Nhật, Hàn mà không cần cài thêm.
  - Xoay tròn khi con trỏ báo bận và nhận biết cửa sổ quản trị (UAC): macOS không cho ứng dụng biết con trỏ đang bận, và không có loại cửa sổ kia.
- **Tự dựng & kiểm định Universal 2 kiến trúc (`arm64` + `x86_64`):** (cần macOS, .NET SDK 10 và Xcode Command Line Tools): `bash mac/build.sh` tạo `dist/mac/MyCursorPet.app`, kiểm bắt buộc `lipo -verify_arch arm64 x86_64`, `codesign --verify --deep --strict`, chạy tự kiểm cả native lẫn lát Intel qua Rosetta và kiểm chứng lại chữ ký sau khi nén/giải nén `ditto`.

## Phát hành phiên bản mới

Tạo tag có ghi chú rồi đẩy lên. GitHub Actions (`.github/workflows/release.yml`) dựng cả ba bản từ đúng commit đó và đăng lên Releases; nội dung ghi chú của tag là nội dung bản phát hành, còn số của tag là số phiên bản ghi trong tệp `.exe`. Khi tự biên dịch, số này lấy từ `src/app.manifest`.

```powershell
git tag -a v1.4.0 -F ghi-chu.md --cleanup=verbatim
git push origin v1.4.0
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
| `Ctrl + Alt + O` | Quét chữ ngoại tuyến 2 tầng (Windows OCR Tầng 1 + tùy chọn Neural OCR Tầng 2) |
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
  AssemblyInfo.cs      Tên, hãng và mô tả ghi trong tệp .exe (số phiên bản do build.ps1 thêm vào)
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
  Kitten.cs            Máy trạng thái hành vi, bước tới đập trúng điểm click, 9 cờ phản ứng (ReactionFlags) và lúc gõ phím
  Keyboard.cs          Bàn phím của thú cưng: vị trí phím, chân chạm phím, ký tự nổi
  KeySense.cs          Đọc phím vừa gõ trên Windows, bỏ qua ô mật khẩu
  SpaceGuard.cs        Tránh che chữ và tìm chỗ trống để đứng
  NativeMethods.cs     Hàm Windows dùng chung cho các cửa sổ vẽ trong suốt, DPI và trạng thái phím
  Accents.cs           Bong bóng thoại, hiệu ứng cảm xúc, kính ngữ cảnh, nốt nhạc và khung xương
  LayeredWindow.cs     Cửa sổ trong suốt dùng chung cho mọi lớp phủ: thú cưng, đội thú, năng lực, bóng len, laser, menu khay, trình chiếu
  Renderer.cs          Cầu nối dựng khung hình 3D vào DIBSection
  IdleToys.cs          4 đồ chơi tự chơi khi rảnh (bóng len, chuột cót, lông vũ, cá bông)
  YarnBall.cs          Quả bóng len vật lý kéo ném tương tác trên màn hình
  CursorToys.cs        Hệ thống 36 vật phẩm, PawPrint/Dot tùy chỉnh màu & cỡ, 14 vai trò OCR_* và vệt laser
  CursorSuite.cs       Bộ mã hóa .ani thuần C#, chuyển đổi GIF -> ANI, trình sửa Hotspot 6× và chỉ báo cuộn
  Effects.cs           Bộ trộn âm thanh đa kênh winmm waveOut (0–100%) từ 15 WAV nhúng + âm bước chân PCM16 0 KB trong RAM
  DesktopSense.cs      VSync (DwmFlush), CoreAudio WASAPI, phát hiện Admin/UAC, IDE, pin và CPU
  SnipContracts.cs     Hợp đồng dữ liệu dùng chung cho Chụp V2, Chú thích, Chụp cuộn, OCR 2 tầng và chuỗi 20 ngôn ngữ
  SnipStringsExtended.cs Bản địa hóa 14 ngôn ngữ mở rộng cho bộ công cụ Chụp/Cuộn/OCR/Ghim/Lịch sử
  SnipIcons.cs         Bộ 29 biểu tượng vector GDI+ thuần (lưới 24×24, nét tròn 1.75px, không dùng emoji)
  SnipToolbar.cs       Thanh công cụ chụp 1 hàng tối giản + Sub-toolbar ngữ cảnh + Tooltip phím tắt Light/Dark HiDPI
  SnipAnnotations.cs   Bộ dựng chú thích vector V2 (15 chế độ, Cọ Mosaic lớp đệm 4K, đường cong Bezier, Undo kèm vùng chọn)
  SnipOverlay.cs       Lớp phủ chụp đa màn hình, bắt cửa sổ DWM Z-order, kính lúp 6× và mô hình không nút Chọn thừa
  ScrollCapture.cs     Động cơ chụp cuộn dọc V2 (Live Stitch Preview, bỏ qua sticky header/footer, dự phòng cuộn thủ công)
  OcrEngine.cs         Điều phối OCR 2 tầng (chống đua luồng), tiền xử lý nền tối, khử khoảng trắng CJK, NFC & Dịch opt-in
  OcrOverlayUI.cs      Lớp phủ chọn chữ trực tiếp trên ảnh chụp + bảng kết quả đa phông RichTextBox + hướng dẫn thư mục OCR
  OcrNeuralWorker.cs   Bộ định vị thư mục ocr\ thủ công + tiến trình phụ --ocr-worker (ONNX Runtime C-API & Tesseract 5 Native)
  PinAndShare.cs       Ghim ảnh nổi (kèm OCR/Dịch, 20 ngôn ngữ), lịch sử chụp, mã hóa QR ISO/IEC 18004 và máy chủ chia sẻ LAN
  GifRecorder.cs       Bộ mã hóa GIF89a và cửa sổ quay vùng màn hình
  ProductivityTools.cs Giỏ thả tệp, hút màu, thước pixel tự bắt cạnh và lịch sử Clipboard
  PresentationTools.cs Bảng vẽ trực tiếp, đèn rọi Spotlight, kính lúp sống và HUD phím/click
  CompanionTools.cs    Pomodoro, nhắc nghỉ mắt 20-20-20, nhắc uống nước và ghi chú dán checklist
  PetPack.cs           Xuất và nhập gói cấu hình .petpack v2 (ZIP, tương thích ngược v1)
  MultiPet.cs          Điều phối và dựng hình đội thú 1–3 nhân vật đồng thời
  Hotkeys.cs           Bảng 13 phím tắt toàn cục, kiểm tra trùng và lưu tùy chỉnh
  DailyStats.cs        Thống kê hoạt động hàng ngày
  Locale.cs / LocaleExtended.cs Bản địa hóa 20 ngôn ngữ + bộ tìm kiếm ngôn ngữ không dấu (`vi`, `en`, `zh-CN`, `zh-TW`, `ja`, `ko`, `es`, `fr`, `de`, `pt-BR`, `ru`, `id`, `th`, `it`, `tr`, `pl`, `nl`, `uk`, `ms`, `hi`)
  DonateInfo.cs        Thông tin ủng hộ (Wise/Remitly, SWIFT) và trình tạo mã VietQR ngoại tuyến
  StudioWindow.cs      Bảng điều khiển Studio 6 tab (mở trung tâm & nhớ tọa độ, tìm 20 ngôn ngữ, tab Ủng hộ), Look Studio, 3 chủ đề Sáng/Tối
  TrayCatMenu.cs       Menu khay hệ thống bo góc tai mèo per-pixel alpha (5 nhóm nhân vật)
  app.manifest         Khai báo PerMonitorV2 DPI awareness
sounds/                15 tệp âm thanh WAV nhúng vào tệp thực thi khi biên dịch
mac/                   Ứng dụng macOS, dựng bằng build.sh
  MacPet.cs / PetCore.h  Cầu nối giữa lõi C# và Swift
  MacStage.cs          Vòng dựng hình của Desktop.cs cho macOS: thú cưng, đội thú, năng lực, bóng len
  Drawing.cs / Windows.cs Thay System.Drawing và cửa sổ Windows để mã trong src/ chạy nguyên vẹn
  main.swift / App.swift Điểm vào, tự kiểm tra (--test), thanh menu
  Pet.swift / Canvas.swift / Sparks.swift Cửa sổ trong suốt, vẽ lại lệnh của lõi, năng lực bằng Metal
  Senses.swift / Pointer.swift Con trỏ, phím, âm lượng, pin, toàn màn hình, nhạc đang phát
  Studio.swift / StudioTabs.swift Bảng điều khiển Studio 6 tab
  Hotkeys.swift / Core.swift 13 phím tắt, cài đặt và quyền
  Snip.swift / Marks.swift / Shot.swift Chụp màn hình, chú thích, hút màu, thước
  Record.swift / Words.swift / Pins.swift GIF và chụp cuộn, nhận dạng chữ và dịch, ghim, lịch sử và chia sẻ
  Tools.swift / Present.swift / Notes.swift Clipboard, giỏ tệp, sửa ảnh, trình chiếu, ghi chú
web/
  WebPet.cs            Cầu nối lõi cho trình duyệt
  Drawing.cs / WindowsShim.cs Thay System.Drawing và cửa sổ Windows để mã trong src/ chạy nguyên vẹn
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

**MyCursorPet 3D** is a 3D pet that follows your cursor on Windows, macOS (14+, Apple Silicon and Intel) and web pages. Get it from [Releases](https://github.com/Ndqitisme/MyCursorPet/releases/latest). The macOS edition has the same pets, powers, squad, Studio and screen tools (shortcuts use `⌃⌥` instead of `Alt`; text recognition uses Apple Vision); macOS does not let an app replace the system pointer, so the cursor pack exists on Windows only. The Windows edition described below is written in C# 5 and compiled into a single ~2 MB `.exe` with zero external DLLs, zero SDK installs, and no Registry writes except the optional start-with-Windows entry (built directly with Windows' built-in `.NET Framework 4.x` `csc.exe`).

- **42 Real-Time 3D Pets & Look Studio:** 5 character groups (Cats, Chiikawa, Secret Life of Pets, 12 Superheroes, and 6 Wild animals: Red Fox, Red Panda, Coral Crab, Golden Retriever, Zen Capybara with Yuzu, Emperor Penguin), real-time shading modes (`Soft 3D` / `Flat` / `Velvet`), 4 outline styles (`Auto` / `Sticker` / `Thin` / `Off`), **3 procedural coat pattern variants** across all 42 characters (with 3 yaw-synced rotatable mini-portraits), custom fur, mark & eye colors, Direct3D 11 HLSL GPU elemental powers (`Hardware → WARP → GDI+`), 28 procedural 3D gestures, accurate click-point paw lunge & gentle step-back, smooth double-click chaining, drag/resize click-on-release guard & 0.5s stationary hold-to-yarn gesture, a little keyboard the pet types on along with you (right key, right character, put away when the mouse moves; characters stay hidden in password boxes, nothing is stored or sent), standing clear of text & window-edge drags, **9 granular Reaction toggles** (including 0-KB RAM-synthesized PCM16 **Soft Footsteps** across 5 species weight groups), Showcase loop, **Companion Squad (1–3 pets, default 1, configured in Studio → Settings → General)** with calm stationary micro-glance & double-take relay, and portable `.petpack` v2 presets.
- **Full 14-Role Windows Cursor Pack:** 36 character signature props, customizable `Paw Print` & `Dot` markers (color + `S / M / L` sizes), pure C# `.ani` encoder & `GIF → ANI` converter, 6× interactive Hotspot Editor, non-intrusive scroll indicator, `Safe Click Spot` clearance toggle, and automatic cursor-restore watchdog (`--guard`).
- **18 Desktop Capture, Productivity & Presentation Tools:** Multi-monitor DWM window-snap screenshot tool with a minimalist WeChat/Zalo-style single-row vector toolbar (Light/Dark, Per-Monitor DPI, 20 languages, 0-Select-button flow), 15-mode non-destructive vector annotator (4K-cached Brush Mosaic, Gaussian blur, redaction, curved Bezier arrows, step numbers, IME-ready inline text), live-preview scrolling capture with automatic manual-scroll fallback, pin-to-screen floating images with built-in OCR/Translate, GIF89a recorder, offline LAN QR sharing, two-tier offline OCR (built-in Tier 1 Windows OCR with dark-mode & CJK cleanup + interactive text selection overlay, plus optional manual drop-in Tier 2 Neural OCR), opt-in inline translation, drag-and-drop file shelf, color picker, edge-snap pixel ruler, clipboard history, live screen draw, spotlight, live magnifier, presentation keystroke/click HUD, music beat dance, Pomodoro/eye-rest/hydration companion, and sticky checklist notes.
- **Optional Tier 2 Offline Neural OCR (`ocr\` folder — manual drop-in, zero auto-download):** To keep `MyCursorPet.exe` ~2 MB lightweight for everyone, advanced offline Vietnamese (full stacked diacritics) and Chinese OCR is an optional companion folder ([`MyCursorPet-OCR-Pack-win-x64.zip`](https://github.com/Ndqitisme/MyCursorPet/releases/download/v1.2.0/MyCursorPet-OCR-Pack-win-x64.zip), attached to release 1.2.0) checked in priority order: **(1)** `<AppDir>\ocr\` next to `MyCursorPet.exe` (portable) → **(2)** `%LocalAppData%\MyCursorPet\ocr\`. Supports **Layout A (Recommended — ONNX Dual Pipeline):** `onnxruntime.dll` (x64, ORT API `>= 10`), `ch_PP-OCRv4_det_infer.onnx` (or `det.onnx`), plus `latin_g2.onnx` (or `itext-EasyOCR-latin_g2.onnx` / `rec_latin.onnx`) + `latin_g2_dict.txt` (or `latin_dict.txt`) and/or `ch_PP-OCRv4_rec_infer.onnx` (or `rec_ch.onnx`) + `ppocr_keys_v1.txt`; or **Layout B (Fallback — Tesseract 5 Native):** `tesseract50.dll` (or `libtesseract-5.dll` + companion `leptonica*.dll`) and `tessdata\vie.traineddata` (plus optional `chi_sim`/`chi_tra`/`eng`), with optional `manifest.json` (`{ "files": [ { "path": "onnxruntime.dll", "size": ..., "sha256": "..." } ] }`) or `sha256sums.txt` SHA-256 verification (must cover the active runtime DLL whenever present). Click **Open OCR Folder** inside the OCR panel, place the files, and click **Rescan Pack** for instant hot-reload without restarting.
- **Build & Test (Windows 10/11 x64):**
  ```powershell
  powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test
  ```
- **Shortcuts & Studio:** `Ctrl+Alt+P` Studio (opens centered on first run and remembers dragged coordinates across sessions) · `Alt+X` pause/restore · `Alt+S/C/R/L/K/N` and `Ctrl+Alt+T/O/D/M` quick tools, all editable in Studio → Settings → Hotkeys · continuous `0–100%` volume slider · UI available in **20 languages with instant search bar** (`vi`, `en`, `zh-CN`, `zh-TW`, `ja`, `ko`, `es`, `fr`, `de`, `pt-BR`, `ru`, `id`, `th`, `it`, `tr`, `pl`, `nl`, `uk`, `ms`, `hi`).
- **Support / Donate:** Open **Studio → Support** (1-click copy & offline VietQR) or [web/wwwroot/donate.html](web/wwwroot/donate.html) for Wise / Remitly (VND · VietinBank · `106875866606` · `NGUYEN DUC QUI`) and SWIFT (`ICBVVNVX`) details.
- **Antivirus warnings & privacy:** the `.exe` is not code-signed yet and has features that malware also uses, so some scanners may flag it by mistake. Key presses (for the pet's keyboard, on by default, switch in Studio → Settings → General) stay in memory while they are drawn and are never stored or sent. Clipboard history is kept in memory and records only after you first open it or give it a hotkey. `--guard` is a second process that gives Windows its cursors back if the app is killed. The LAN port is open only while the QR window is. Text (translation, asked the first time) or images (upload to an address you enter, asked each time) leave the computer only after you agree. To check a download, compare `Get-FileHash` of the ZIP with `SHA256SUMS.txt` in the same [release](https://github.com/Ndqitisme/MyCursorPet/releases).
- **Notices:** See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). Fan-tribute characters are for personal, non-commercial use only.
