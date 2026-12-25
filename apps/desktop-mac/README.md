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
  - Hỗ trợ **Replace Mode** (dùng `NSCursor.hide()` công khai, tạm hiện mũi tên khi mở menu/hộp thoại và tự động khôi phục chắc chắn `NSCursor.unhide()` khi chuyển về Companion Mode, bấm phím tắt toàn cục **`Ctrl+Opt+Cmd+P`** qua Carbon `RegisterEventHotKey`, thoát app hoặc nhận tín hiệu `SIGINT`/`SIGTERM`).
  - Bảo vệ chống chạy đúp (`SingleInstanceLock` dùng POSIX `flock` tại `~/Library/Application Support/MyCursorPet/app.lock`).
  - *Lưu ý của macOS:* Với API công khai (không dùng private API `SetsCursorInBackground`), macOS chỉ cho phép ẩn mũi tên hệ thống khi ứng dụng đang giữ tiêu điểm; đó là lý do **Companion Mode** là chế độ mặc định và được khuyến nghị trên macOS.
- **Thanh menu (`NSStatusItem`) song ngữ Việt / Anh (mặc định Tiếng Việt):**
  - Đổi skin tức thì, Bật/Tắt (`⌃⌥⌘P`), Chế độ (`Đồng hành`/`Thay con trỏ`), Cỡ (`48px`/`64px`/`96px`), Âm thanh & Âm lượng, Thử giọng kêu, Ngôn ngữ (`VI`/`EN`), Nạp `.petpack...`, Mở thư mục Skin, Tải lại Skin, Thoát.
  - Lưu cài đặt nguyên tử tại `~/Library/Application Support/MyCursorPet/settings.json`.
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
├── build.sh                             # Biên dịch Universal arm64+x86_64, chép skins/, ký ad-hoc & đóng .zip
└── Sources/
    ├── Core/
    │   ├── StateMachine.swift           # Khớp 100% packages/core-spec/state-machine.spec.json (17 trạng thái)
    │   ├── ActDirector.swift            # Quyết định động tác phụ (vuốt ve, rửa mặt, nhảy vồ, giật mình...)
    │   ├── FollowerPhysics.swift        # Bám chuột mượt không phụ thuộc FPS
    │   └── LogicTestRunner.swift        # Chế độ CLI --logictest kiểm 39/39 vector (372 assertions) và 13 kịch bản động tác phụ
    ├── Skin/
    │   ├── SkinLoader.swift             # Nạp manifest/atlas/prop/sounds + nạp .petpack ZIP an toàn
    │   └── SoundEngine.swift            # AVAudioPlayer + dự phòng NSSound
    ├── Overlay/
    │   ├── OverlayPanel.swift           # NSPanel không kích hoạt + chuyển đổi tọa độ đa màn hình Cocoa <-> Y-down
    │   └── PetRendererView.swift        # Vẽ Retina CoreGraphics, flipX, bóng đất, bong bóng thoại & hạt hiệu ứng
    └── App/
        ├── SettingsStore.swift          # Lưu/nạp ~/Library/Application Support/MyCursorPet/settings.json
        ├── SingleInstanceLock.swift     # Chống chạy đúp bằng POSIX flock (tự nhả khi thoát/crash)
        ├── HotkeyManager.swift          # Phím tắt toàn cục Ctrl+Opt+Cmd+P qua Carbon RegisterEventHotKey
        ├── MenuBarController.swift      # Thanh menu NSStatusItem song ngữ VI/EN + biểu tượng template vector
        ├── PetAppController.swift       # Vòng lặp 60Hz, đọc chuột 0 quyền Accessibility, kéo thả, bảo vệ con trỏ
        └── main.swift                   # Điều phối CLI, SingleInstanceLock, application(_:open:) & khởi chạy AppKit
```

---

## CI tự động & Phạm vi kiểm chứng

- Quy trình CI [`.github/workflows/ci-macos.yml`](../../.github/workflows/ci-macos.yml) chạy trên **`macos-15`**: biên dịch Swift Release, chạy `--logictest` (39/39 vector, 372 assertions, 13 kịch bản động tác phụ), chạy `--validate-skins`, đóng gói Universal `MyCursorPet.app` + `MyCursorPet-macOS.zip` và tải lên artifact.
- *Minh bạch môi trường:* Bộ mã này được viết trên máy Windows (không có trình biên dịch `swiftc` cục bộ và không có phần cứng Mac để mở giao diện kiểm trực tiếp). Toàn bộ logic máy trạng thái, kiểu dữ liệu Swift/AppKit và cấu hình CI đã được rà soát tĩnh chặt chẽ; bước biên dịch Swift và kiểm mắt GUI thực tế trên Spaces/Full-Screen/Retina cần thực hiện trên runner GitHub Actions `macos-15` hoặc máy Mac thật.
