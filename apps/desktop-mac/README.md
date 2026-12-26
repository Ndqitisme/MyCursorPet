# MyCursorPet cho macOS (Swift 5.9+ / AppKit gốc)

Ứng dụng lớp phủ thú cưng con trỏ chuột thuần **Swift + AppKit + CoreGraphics** (0 dependency ngoài, 0 Electron/WebView, 0 private API) dùng chung 100% gói skin `skins/<id>/` và hợp đồng máy trạng thái `packages/core-spec/` của **MyCursorPet**.

---

## Tính năng chính

- **Lớp phủ xuyên chuột chuẩn AppKit (`NSPanel`):**
  - `styleMask: [.borderless, .nonactivatingPanel]`, `level = .screenSaver`, `collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]`, `ignoresMouseEvents = true`, `isOpaque = false`, `backgroundColor = .clear`, `hasShadow = false`, `hidesOnDeactivate = false`, `canBecomeKey = false`, `canBecomeMain = false`.
  - Nổi trên mọi Space & ứng dụng Full-Screen, không cướp tiêu điểm bàn phím, không cần `macOSPrivateApi`.
- **Không đòi quyền Accessibility / Input Monitoring:**
  - Theo dõi vị trí chuột đa màn hình & nút bấm trái/phải/giữa ở 60Hz bằng `NSEvent.mouseLocation` + `NSEvent.pressedMouseButtons` (chuyển đổi chính xác hệ tọa độ Cocoa Y-up sang hệ tọa độ Y-down chuẩn spec trên cả màn hình phụ có tọa độ âm và tỉ lệ Retina `backingScaleFactor` khác nhau).
  - Sự kiện cuộn chuột (`roll`) đăng ký mềm qua `NSEvent.addGlobalMonitorForEvents(matching: .scrollWheel)` — không bật hộp thoại chặn quyền, tự hạ cấp êm nếu chưa cấp quyền.
- **Đọc chung 100% gói Skin & `.petpack`:**
  - Quét tự động theo thứ tự ưu tiên:
    1. `~/Library/Application Support/MyCursorPet/skins/`
    2. `MyCursorPet.app/Contents/Resources/skins/`
    3. Thư mục `skins/` của dự án (khi chạy `swift run`)
  - Vẽ khung hình trực tiếp từ `atlas/atlas.png` (hoặc `atlas.webp`) ở độ phân giải Retina, tự lật gương ngang `flipX` cho `SE/E/NE`, vẽ bóng tiếp đất theo `baselineY`, đạo cụ (`carrot`/`yarn`), bong bóng thoại tiếng Việt/Anh và hạt `Zzz`/tim/sao/tác động/mồ hôi/bụi bằng CoreGraphics.
  - Nạp gói `.petpack` ZIP an toàn (tách dòng `zipinfo -l` thuần ASCII `\n`, chặn ký tự điều khiển & `\u{2028}`/`\u{2029}`/`\u{0085}`, chặn Zip-Slip `../`, chặn symlink `l...`, chặn ZIP mã hóa `B`/`T` kèm `standardInput = nullDevice` + `-P ""`, giải nén streaming từng tệp qua `/usr/bin/unzip -p -P ""` đếm byte thật với trần `manifest.json <= 2 MB`, mỗi tệp `<= 32 MB`, tổng `<= 128 MB`, tối đa `512` tệp, tự `terminate()` ngay khi vượt trần, và quét `lstat` hậu giải nén xác nhận 0 symlink). Hỗ trợ nhấp đúp mở tệp `.petpack` trực tiếp từ Finder (`application(_:open:)`).
- **Chế độ Đồng hành (mặc định) & Thay con trỏ an toàn:**
  - Mặc định chạy **Companion Mode** (giữ nguyên mũi tên hệ thống sắc nét, thú cưng bám cạnh), đồng bộ phát hiện giữ kéo chuột trái (`>= 280ms` & `>= 40px` → `drag_toy`) với bản Windows.
  - **Đồ chơi ném được:** menu **Ném đồ chơi** thả đạo cụ của skin ra từ vị trí con trỏ. Kéo thả để ném, lướt chuột nhanh qua để hất, bấm chuột phải (hoặc `Ctrl` + bấm) để cất. Thú chạy theo vồ 3 lần, sau đó quay về con trỏ (Replace Mode và Reduce Motion: không đuổi theo). Đồ chơi nằm trong cửa sổ riêng, chỉ nhận chuột trong vòng tròn quanh nó (đường kính tối thiểu 32 pt); cú bấm vào đồ chơi không tới ứng dụng bên dưới và không làm thú tung chân. Tạm dừng thú cưng thì đồ chơi được cất.
  - **Diễn động tác:** menu liệt kê đúng các động tác phụ mà skin đang dùng có.
  - Hỗ trợ **Replace Mode** (dùng `NSCursor.hide()` công khai, tạm hiện mũi tên khi mở menu/hộp thoại và tự động khôi phục chắc chắn `NSCursor.unhide()` khi chuyển về Companion Mode, bấm phím tắt toàn cục **`Ctrl+Opt+Cmd+P`** qua Carbon `RegisterEventHotKey`, thoát app hoặc nhận tín hiệu `SIGINT`/`SIGTERM`).
  - Bảo vệ chống chạy đúp (`SingleInstanceLock` dùng POSIX `flock` tại `~/Library/Application Support/MyCursorPet/app.lock`).
  - *Lưu ý của macOS:* Với API công khai (không dùng private API `SetsCursorInBackground`), macOS chỉ cho phép ẩn mũi tên hệ thống khi ứng dụng đang giữ tiêu điểm; đó là lý do **Companion Mode** là chế độ mặc định và được khuyến nghị trên macOS.
- **Hình con trỏ đồ chơi (laser, cá, cuộn len, lông vũ, chuột đồ chơi), chỉ trong chế độ Đồng hành:**
  - *Giới hạn của macOS:* API công khai không cho đổi mũi tên hệ thống khi một ứng dụng khác đang giữ tiêu điểm. Vì vậy **mũi tên vẫn hiển thị**; đồ chơi 32 pt được vẽ trong cửa sổ xuyên chuột đi theo con trỏ. Chấm laser nằm giữa đầu mũi tên, các hình còn lại nằm phía trên bên trái đầu mũi tên, đối diện với chỗ thú đứng.
  - Đồ chơi được vẽ ở 60 Hz nên có thể chậm hơn mũi tên một khung hình khi di chuột nhanh.
- **Hành vi (không mục nào mở hộp thoại xin quyền):**
  - *Ẩn khi ứng dụng chạy toàn màn hình* (**mặc định tắt**, vì lớp phủ được thiết kế để nổi trên ứng dụng Full-Screen): mỗi giây đọc khung và lớp cửa sổ một lần bằng `CGWindowListCopyWindowInfo`, không đọc tiêu đề cửa sổ.
  - *Làm mờ khi gõ phím:* chỉ đọc thời điểm gõ phím gần nhất (`CGEventSource.secondsSinceLastEventType`), không đọc nội dung phím.
  - *Phản ứng khi đổi âm lượng:* đọc âm lượng thiết bị phát mặc định bằng CoreAudio. Thiết bị không có nút âm lượng (nhiều màn hình HDMI) không có phản ứng.
  - *Ẩn khỏi ảnh chụp và chia sẻ màn hình:* `NSWindow.sharingType = .none`. Các công cụ dùng ScreenCaptureKit trên macOS mới (từ macOS 15) có thể bỏ qua thiết lập này: quay thử một đoạn trước khi chia sẻ.
  - *Mở khi đăng nhập:* `SMAppService.mainApp`, chỉ đăng ký khi bấm. Mục này chỉ bật được khi chạy từ `MyCursorPet.app`; đặt ứng dụng vào thư mục Applications trước khi bật. Dấu gạch ngang nghĩa là macOS đang chờ cho phép: bấm lại để mở Cài đặt Hệ thống.
  - Thú cũng mờ đi khi menu của MyCursorPet đang mở.
- **Thanh menu (`NSStatusItem`) song ngữ Việt / Anh (mặc định Tiếng Việt):**
  - Đổi skin tức thì, Bật/Tắt (`⌃⌥⌘P`), Chế độ (`Đồng hành`/`Thay con trỏ`), Cỡ (`48px`/`64px`/`96px`/`128px`), Độ đậm (`100%`/`80%`/`60%`/`40%`), Hình con trỏ, Diễn động tác, Ném/Cất đồ chơi, Hành vi, Âm thanh & Âm lượng, Thử giọng kêu, Ngôn ngữ (`VI`/`EN`), Nạp `.petpack...`, Mở thư mục Skin, Tải lại Skin, Thoát.
  - Lưu cài đặt nguyên tử tại `~/Library/Application Support/MyCursorPet/settings.json`. Tệp của phiên bản cũ thiếu mục mới vẫn giữ nguyên các giá trị đã lưu.
- **Tôn trọng Reduce Motion:** Tự động đọc `NSWorkspace.shared.accessibilityDisplayShouldReduceMotion` và cập nhật trực tiếp theo Cài đặt Hệ thống.

---

## Yêu cầu môi trường

- **macOS 13.0 (Ventura)** trở lên (Apple Silicon `arm64` hoặc Intel `x86_64`).
- **Xcode Command Line Tools** với Swift **5.9+** (`xcode-select --install`).

---

## Cách chạy & biên dịch trên macOS

```bash
cd apps/desktop-mac

# 1. Chạy bộ kiểm định 39 Golden Test Vectors (372 assertions, không cần GUI)
swift run MyCursorPet --logictest ../../packages/core-spec/state-machine.tests.json

# 2. Kiểm tra nạp gói skin cục bộ không cần GUI
swift run MyCursorPet --validate-skins

# 3. Chạy ứng dụng thanh menu trực tiếp trong quá trình phát triển
swift run MyCursorPet

# 4. Đóng gói Universal Binary (arm64 + x86_64) thành build/MyCursorPet.app & build/MyCursorPet-macOS.zip
chmod +x build.sh
./build.sh
```

> **Ghi chú biên dịch nhanh trên máy cá nhân:** Dùng `./build.sh --native` để chỉ biên dịch cho kiến trúc hiện tại của máy Mac (nhanh hơn gấp đôi so với `--universal`).

---

## Cấu trúc mã nguồn

```text
apps/desktop-mac/
├── Package.swift                        # 4 target phân tầng: Core -> Skin -> Overlay -> App (0 dep ngoài)
├── Info.plist                           # LSUIElement=true, Retina, đăng ký loại tệp .petpack
├── build.sh                             # Biên dịch Universal arm64+x86_64, chép skins/ & Resources/pointers/, ký ad-hoc & đóng .zip
├── Resources/
│   └── pointers/                        # Hình đồ chơi cạnh con trỏ, 64 px, chép từ apps/desktop-win/assets/pointers
└── Sources/
    ├── Core/
    │   ├── StateMachine.swift           # Khớp 100% packages/core-spec/state-machine.spec.json (17 trạng thái)
    │   ├── ActDirector.swift            # Quyết định động tác phụ (vuốt ve, rửa mặt, nhảy vồ, giật mình...)
    │   ├── ThrowToy.swift               # Đồ chơi ném được: lăn, nảy, hất, thú đuổi theo và vồ
    │   ├── FollowerPhysics.swift        # Bám chuột mượt không phụ thuộc FPS
    │   └── LogicTestRunner.swift        # Chế độ CLI --logictest kiểm 39/39 vector (372 assertions), 13 kịch bản động tác phụ và 9 kịch bản đồ chơi
    ├── Skin/
    │   ├── SkinLoader.swift             # Nạp manifest/atlas/prop/sounds + nạp .petpack ZIP an toàn
    │   └── SoundEngine.swift            # AVAudioPlayer + dự phòng NSSound
    ├── Overlay/
    │   ├── OverlayPanel.swift           # NSPanel không kích hoạt + chuyển đổi tọa độ đa màn hình Cocoa <-> Y-down
    │   ├── SpritePanel.swift            # Cửa sổ nhỏ vẽ một hình: đồ chơi đang ném, đồ chơi cạnh con trỏ
    │   └── PetRendererView.swift        # Vẽ Retina CoreGraphics, flipX, bóng đất, bong bóng thoại & hạt hiệu ứng
    └── App/
        ├── SettingsStore.swift          # Lưu/nạp ~/Library/Application Support/MyCursorPet/settings.json
        ├── SingleInstanceLock.swift     # Chống chạy đúp bằng POSIX flock (tự nhả khi thoát/crash)
        ├── DesktopSense.swift           # Toàn màn hình, đang gõ phím, đổi âm lượng (không cần quyền)
        ├── LoginItem.swift              # Mở khi đăng nhập qua SMAppService
        ├── HotkeyManager.swift          # Phím tắt toàn cục Ctrl+Opt+Cmd+P qua Carbon RegisterEventHotKey
        ├── MenuBarController.swift      # Thanh menu NSStatusItem song ngữ VI/EN + biểu tượng template vector
        ├── PetAppController.swift       # Vòng lặp 60Hz, đọc chuột 0 quyền Accessibility, kéo thả, bảo vệ con trỏ
        └── main.swift                   # Điều phối CLI, SingleInstanceLock, application(_:open:) & khởi chạy AppKit
```

---

## CI tự động & Phạm vi kiểm chứng

- Quy trình CI [`.github/workflows/ci-macos.yml`](../../.github/workflows/ci-macos.yml) chạy trên **`macos-15`**: biên dịch Swift Release, chạy `--logictest` (39/39 vector, 372 assertions, 13 kịch bản động tác phụ, 9 kịch bản đồ chơi, nạp tệp cài đặt phiên bản cũ), chạy `--validate-skins`, đóng gói Universal `MyCursorPet.app` + `MyCursorPet-macOS.zip` và tải lên artifact.
- *Minh bạch môi trường:* Bộ mã này được viết trên máy Windows (không có trình biên dịch `swiftc` cục bộ và không có phần cứng Mac để mở giao diện kiểm trực tiếp). Toàn bộ logic máy trạng thái, kiểu dữ liệu Swift/AppKit và cấu hình CI đã được rà soát tĩnh chặt chẽ; bước biên dịch Swift và kiểm mắt GUI thực tế trên Spaces/Full-Screen/Retina cần thực hiện trên runner GitHub Actions `macos-15` hoặc máy Mac thật.
