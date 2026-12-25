# Đặc tả Gói Skin `.petpack` & Hướng dẫn Tạo Skin Mới (0 Sửa Code)
# `.petpack` Skin Pack Specification & Zero-Code Skin Authoring Guide

> **Phiên bản hợp đồng / Schema Version:** `1.0.0`  
> **Nguồn chuẩn / Source of Truth:**
> - [manifest.schema.json](../packages/core-spec/schemas/manifest.schema.json)
> - [atlas.schema.json](../packages/core-spec/schemas/atlas.schema.json)
> - [rig.schema.json](../packages/core-spec/schemas/rig.schema.json)
> - [state-machine.spec.json](../packages/core-spec/state-machine.spec.json)
> - [state-machine.tests.json](../packages/core-spec/state-machine.tests.json)

---

## 1. Tổng quan kiến trúc đa Skin / Multi-Skin Architecture Overview

**Tiếng Việt:**  
Mọi nhân vật thú cưng trong **MyCursorPet** đều là một **gói dữ liệu độc lập** đặt tại `skins/<id>/` hoặc nén thành tệp ZIP đổi đuôi `.petpack`. Toàn bộ nhãn hành động, bong bóng thoại, đạo cụ kéo thả, âm thanh, khung hình sprite và bộ xương 2.5D đều khai báo trong tệp JSON chuẩn. Nhờ vậy, khi thêm nhân vật mới (mèo, thỏ, cừu, chó, linh vật thương hiệu...), bạn **không cần sửa một dòng mã nguồn nào** ở Web SDK, Studio, Extension, Windows hay macOS.

**English:**  
Every character in **MyCursorPet** is a **self-contained data package** stored under `skins/<id>/` or zipped with the `.petpack` extension. Action labels, speech bubbles, draggable props, sound effects, sprite sheets, and 2.5D bone rigs are strictly data-driven via JSON schemas. Adding or switching skins requires **zero code changes** across the Web SDK, Studio, Browser Extension, Windows app, and macOS app.

---

## 2. Cấu trúc thư mục chuẩn / Standard Package Layout

Một thư mục `skins/<id>/` (hoặc tệp `<id>.petpack`, bản chất là tệp ZIP không chứa đường dẫn thoát `..`) phải tuân theo bố cục sau:

```text
skins/<id>/                    # Ví dụ / e.g.: skins/snowball/
├── manifest.json              # [BẮT BUỘC / REQUIRED] Metadata, song ngữ vi/en, 17 hoạt cảnh, đạo cụ, âm thanh
├── atlas/
│   ├── atlas.json             # [BẮT BUỘC nếu có animation mode="sheet"] Tọa độ khung + baselineY
│   ├── acts.json, acts.webp, acts.png   # [TÙY CHỌN / OPTIONAL] Khung hình của động tác phụ
│   ├── atlas.webp             # Bảng sprite nén WebP (ưu tiên trên Web)
│   └── atlas.png              # Bảng sprite RGBA 32-bit (Windows/macOS gốc & dự phòng)
├── rig/
│   ├── rig.json               # [BẮT BUỘC nếu có animation mode="rig"] 20 xương, lò xo, 8 biểu cảm, z-order
│   └── parts/                 # Ảnh RGBA tách lớp từng bộ phận (head, ear_l, ear_r, body, paws, tail, expr_*)
├── props/
│   ├── <prop>_icon.png        # Biểu tượng đạo cụ cho thanh công cụ / icon
│   └── <prop>.png             # Ảnh đạo cụ kéo thả (ví dụ: carrot.png, yarn.png)
├── sounds/
│   ├── voice.wav              # Âm thanh hiệu ứng (.wav / .ogg / .mp3 / .m4a)
│   ├── left_paw.wav
│   ├── right_paw.wav
│   ├── both_paws.wav
│   ├── purr_turn.wav
│   ├── spin_fall.wav
│   ├── roll.wav
│   ├── sleep.wav
│   ├── wake_up.wav
│   ├── drag_toy.wav
│   ├── loading.wav
│   └── step.wav
└── preview/
    ├── avatar.png             # Ảnh đại diện vuông cho nút chuyển skin
    └── qc_4bg.png             # Ảnh kiểm định 4 nền (#FFFFFF, #EDEDED, #1E1E1E, #000000)
```

> **Lưu ý bảo mật & Đa nền tảng / Security & Cross-Platform Rule:** Mọi đường dẫn trong `manifest.json`, `atlas.json` và `rig.json` bắt buộc dùng dấu gạch chéo xuôi `/` (`A-Za-z0-9._/-`, không dùng `\`), là đường dẫn tương đối dương tính, **cấm** `/` ở đầu, ổ đĩa (`C:`), hoặc `..` để chống lỗi path traversal / zip-slip khi nạp `.petpack` trên cả Web, Windows và macOS.

---

## 3. Đặc tả 3 tệp hợp đồng JSON / The 3 JSON Contracts

### 3.1. `manifest.json` (`manifest.schema.json`)

| Trường / Field | Kiểu / Type | Bắt buộc | Ý nghĩa (VI / EN) |
|---|---|---|---|
| `schemaVersion` | `"1.0.0"` | Có | Phiên bản hợp đồng lõi / Core contract version. |
| `id` | `string` (kebab-case) | Có | Mã định danh duy nhất trùng tên thư mục `skins/<id>/` (vd: `"snowball"`). |
| `version` | `string` (semver) | Có | Phiên bản gói skin (vd: `"1.0.0"`). |
| `name`, `description` | `{ vi, en }` | Có | Tên và mô tả ngắn song ngữ Việt/Anh / Bilingual name & summary. |
| `defaultMode` | `"companion" \| "replace"` | Có | Mặc định `"companion"` (giữ mũi tên OS) hoặc `"replace"` (thay mũi tên). |
| `companionOffsetPx` | `{ x, y }` | Không | Khoảng cách lệch theo pixel logic cạnh mũi tên (mặc định `{ x: 28, y: 24 }`). |
| `hotspotAnchor` | `{ x, y }` (`0..1`) | Có | Điểm neo chuẩn hóa `[0..1]` trong khung vẽ (vd: `{ x: 0.5, y: 0.88 }` tại chân đất). |
| `displaySizePx` | `integer` (`24..256`) | Có | Cỡ hiển thị mặc định theo pixel logic / Default logical size (mặc định `64`). |
| `outlineTheme` | `{ innerHex, outerHex, shadowRgba, innerWidthPx?, outerWidthPx? }` | Có | Cấu hình viền nhãn dán 2 lớp + bóng tiếp đất. **Nhân vật lông sáng bắt buộc có `innerHex` tối** (vd: `#2A303C`) + `outerHex` `#FFFFFF`. |
| `prop` | `{ id, label: {vi,en}, icon, sprite, displaySizePx?, anchor? }` | Có | Đạo cụ kéo thả đặc trưng (cà rốt của Snowball, cuộn len của mèo...). |
| `actionLabels` | `Record<State17, {vi,en}>` | Có | Nhãn hiển thị cá tính hóa theo loài cho đủ **17 trạng thái**. |
| `speechLines` | `{ vi: string[], en: string[] }` | Có | Danh sách câu thoại bong bóng truyện tranh khi kích hoạt `voice` (có thể thêm `stateSpeechLines` riêng từng trạng thái). |
| `sounds` | `Record<string, audioPath>` | Có | Bản đồ khóa âm thanh (`voice`, `left_paw`, `right_paw`, `both_paws`, `purr_turn`, `spin_fall`, `roll`, `sleep`, `wake_up`, `drag_toy`, `loading`, `step`) tới tệp âm thanh. |
| `animations` | `Record<State17, AnimationSpec>` | Có | Cấu hình đủ **17 hoạt cảnh**: `mode` (`"rig" \| "sheet"`), `fps`, `loop`, `frameCount`, `directional`, `directions`, `mirrorMap`, `expression`, `effect`, `sound`. |

**Quy ước 8 hướng & lật gương từ 5 góc chuẩn / 8-Direction & 5-View Mirroring Convention:**  
Để giảm 37,5% tài sản mà vẫn giữ đủ 8 hướng (`S`, `SW`, `W`, `NW`, `N`, `NE`, `E`, `SE`), gói skin chỉ cần dựng 5 góc nhìn chuẩn (`S`, `SW`, `W`, `NW`, `N`) và khai báo `mirrorMap`:

```json
"directions": ["S", "SW", "W", "NW", "N"],
"mirrorMap": { "SE": "SW", "E": "W", "NE": "NW" }
```

Mọi runtime sẽ tự động lật ngang (`flipX = true`) quanh `anchorX` khi nhân vật hướng về `SE`, `E`, hoặc `NE`.

---

### 3.2. `atlas/atlas.json` (`atlas.schema.json`)

- **Định dạng ảnh kép / Dual Image Formats:** Cung cấp đồng thời `imageWebp` (nhẹ cho Web/Extension) và `imagePng` (RGBA 32-bit đọc gốc không cần giải mã ngoài trên Windows C# và macOS Swift).
- **Khóa đường chân đất / Ground-Contact Baseline Lock:** Khai báo `baselineY` theo pixel khung nguồn (ví dụ `224` trong khung `256×256`). Mọi khung hình trong `frames[animation][direction][index]` phải có `|anchorY - baselineY| <= baselineTolerancePx` (mặc định `<= 2px`) để nhân vật không nhảy chân khi chạy 60 FPS.
- **Chuẩn biên Alpha Nano Banana 3 / Alpha Noise Floor:** Ghi nhận `alphaCutoff: 16` — mọi pixel biên có `alpha < 16` phải được đưa về `0` trước khi tính khung bao và đóng atlas.

Cấu trúc tra cứu `frames`:

```json
{
  "schemaVersion": "1.0.0",
  "skinId": "snowball",
  "imageWebp": "atlas.webp",
  "imagePng": "atlas.png",
  "atlasWidth": 2048,
  "atlasHeight": 2048,
  "frameWidth": 256,
  "frameHeight": 256,
  "baselineY": 224,
  "frames": {
    "loading": {
      "S": [
        { "index": 0, "x": 0, "y": 0, "w": 256, "h": 256, "anchorX": 128, "anchorY": 224 }
      ]
    }
  }
}
```

**Khung đã cắt viền / Trimmed frames:** để giảm dung lượng, mỗi khung có thể chỉ giữ phần có hình. Khi đó `x, y, w, h` là vùng đã cắt; `offsetX, offsetY` là vị trí vùng đó trong khung gốc `sourceW × sourceH`; `anchorX, anchorY` vẫn tính theo khung gốc. Runtime vẽ tại `anchor - offset`.
*Frames may keep only their visible part: `offsetX/offsetY` place it inside the `sourceW × sourceH` frame, and anchors stay in full-frame pixels.*

### 3.2.1. Động tác phụ / Extra movements (`manifest.acts`)

Không bắt buộc. Runtime không hỗ trợ hoặc skin không khai báo thì bỏ qua, 17 trạng thái không đổi.

```json
"acts": {
  "atlasPath": "atlas/acts.json",
  "clips": {
    "pet":    { "fps": 6.67, "loop": true,  "frameCount": 12, "directional": false, "effect": "hearts", "sound": "purr_turn" },
    "pounce": { "fps": 12.9, "loop": false, "frameCount": 8,  "directional": true }
  }
}
```

| Id | Khi nào diễn / When it plays |
|---|---|
| `pet` | Di chuột qua lại chậm trên thú cưng đang nghỉ / Pointer strokes the resting pet |
| `wash`, `knead`, `ear_scratch`, `peek_bug` | Ngẫu nhiên sau khi ngồi xuống / At random after sitting down |
| `pounce` | Chuột dừng khi thú cưng còn ở xa / Pointer stops with the pet still far behind |
| `startle` | Chuột lướt rất nhanh sát thú cưng / Pointer flashes past the pet |

`acts.json` dùng đúng cấu trúc của `atlas.json`, khóa của `frames` là id động tác. `pounce` không vẽ bóng đất trong khung vì runtime tự nâng thú cưng và vẽ bóng. Luật đầy đủ: mục `acts` trong `state-machine.spec.json`; kịch bản kiểm: `acts.tests.json`.

---

### 3.3. `rig/rig.json` (`rig.schema.json`)

Phục vụ nội suy 60–120 FPS (mô hình lai *Banana-Rig*) và hiển thị khung xương thật khi bật **`Show bones`** ở tab `Mechanism` của Studio.

1. **Hệ 20 xương chuẩn / Canonical 20-Bone Hierarchy (sắp theo thứ tự cha trước con):**

| Nhóm / Group | Xương / Bone ID | Xương cha / Parent | Ghi chú / Purpose |
|---|---|---|---|
| Trục thân / Spine | `root` → `pelvis` → `spine` → `chest` → `neck` → `head` | `null` → `root` → `pelvis` → `spine` → `chest` → `neck` | Trục trọng tâm, thở phập phồng, nén-giãn |
| Tai trái / Left Ear | `ear_l_base` → `ear_l_tip` | `head` → `ear_l_base` | Gắn lò xo trễ pha khi nhảy/chạy |
| Tai phải / Right Ear | `ear_r_base` → `ear_r_tip` | `head` → `ear_r_base` | Gắn lò xo trễ pha khi nhảy/chạy |
| Tay trái / Left Arm | `arm_l_shoulder` → `arm_l_paw` | `chest` → `arm_l_shoulder` | Đấm trái (`left_paw`), nâng tạ, kéo đồ |
| Tay phải / Right Arm | `arm_r_shoulder` → `arm_r_paw` | `chest` → `arm_r_shoulder` | Vung tay phải (`right_paw`), song chưởng |
| Chân trái / Left Leg | `leg_l_hip` → `leg_l_foot` | `pelvis` → `leg_l_hip` | Nhảy lò cò (`walk`/`run`), bám đường chân đất |
| Chân phải / Right Leg | `leg_r_hip` → `leg_r_foot` | `pelvis` → `leg_r_hip` | Nhảy lò cò (`walk`/`run`), bám đường chân đất |
| Đuôi / Tail | `tail_base` → `tail_tip` | `pelvis` → `tail_base` | Gắn lò xo rung đuôi theo vận tốc |

2. **Lò xo chuyển động phụ (`springs`):** Khai báo `stiffness`, `damping`, `mass`, `gravityScale`, `velocityInfluence`, và góc chặn `[minAngleDeg, maxAngleDeg]` cho tai và đuôi để tạo độ mềm tự nhiên (follow-through) mà không gập xuyên thân.
3. **8 Biểu cảm (`expressions`):** Bắt buộc đủ 8 khóa: `neutral`, `happy_purr`, `puppy_plead`, `cheeky`, `chaotic_rage`, `sleepy`, `surprised`, `dizzy` (mỗi khóa hỗ trợ ảnh phủ khóa pixel `overlayImage` + tham số dự phòng `eyeScaleY`, `browAngleDeg`, `mouthShape`, `blinkEnabled`).
4. **Thứ tự vẽ theo góc nhìn (`zOrderByView`):** Mảng ID bộ phận từ **sau ra trước** cho đủ 5 góc chuẩn `S`, `SW`, `W`, `NW`, `N` (tùy chọn ghi đè `SE`, `E`, `NE`).
5. **Khung khóa cộng dồn (`animations`):** Mốc `t` tăng dần từ `0` đến `1`, các trường `x`, `y`, `rotationDeg`, `scaleX`, `scaleY` là độ lệch cộng dồn (additive delta) so với tư thế gốc (`bind pose`).

---

## 4. Bảng 17 trạng thái & ngưỡng hành vi chuẩn / 17-State Behavior Contract

Mọi nền tảng chia sẻ đúng một máy trạng thái tất định trong [state-machine.spec.json](../packages/core-spec/state-machine.spec.json):

| # | Mã trạng thái | Ưu tiên | Điều kiện kích hoạt / Trigger | Thời lượng / Duration | Biểu cảm | Hiệu ứng |
|---|---|---|---|---|---|---|
| 1 | `idle` | 10 | Đứng yên `< 3000ms` hoặc sau khi kết thúc hành động | Vòng lặp | `neutral` | `none` |
| 2 | `sit` | 10 | Đứng yên `3000ms – 7999ms` | Vòng lặp | `puppy_plead` | `none` |
| 3 | `lie_down` | 10 | Đứng yên `8000ms – 13999ms` | Vòng lặp | `sleepy` | `none` |
| 4 | `sleep` | 10 | Đứng yên `>= 14000ms` | Vòng lặp | `sleepy` | `zzz` |
| 5 | `walk` | 20 | Tốc độ con trỏ `40 – 649 px/s` (dừng sau `120ms` trễ) | Vòng lặp | `neutral` | `none` |
| 6 | `run` | 30 | Tốc độ con trỏ `>= 650 px/s` (hạ về `walk` khi `< 480 px/s`) | Vòng lặp | `cheeky` | `dust` |
| 7 | `stretch` | 45 | Tự động nối tiếp ngay sau `wake_up` | `800ms` → `idle` | `neutral` | `none` |
| 8 | `loading` | 60 | Sự kiện `loading_start` (vô hạn hoặc có `durationMs`) | Đến `loading_end` | `chaotic_rage` | `sweat` |
| 9 | `roll` | 65 | Cuộn bánh xe chuột (`wheel deltaY`, tích phân `1.5°/đơn vị`) | Giữ `450ms` sau lần cuộn cuối | `happy_purr` | `none` |
| 10 | `voice` | 70 | Kéo âm lượng / bấm Voice (`voice_trigger`) | `700ms` | `chaotic_rage` | `speech_bubble` |
| 11 | `purr_turn` | 75 | Lắc chuột nhẹ (`>= 3` lần đảo chiều, `>= 120px` trong `600ms`, hồi chiêu `800ms`) | `1100ms` | `happy_purr` | `hearts` |
| 12 | `left_paw` | 80 | Click chuột trái (`mouse_down left`) | `350ms` | `cheeky` | `impact_left` |
| 13 | `right_paw` | 80 | Click chuột phải (`mouse_down right`) | `350ms` | `cheeky` | `impact_right` |
| 14 | `both_paws` | 80 | Click chuột giữa (`mouse_down middle`) | `550ms` | `chaotic_rage` | `impact_both` |
| 15 | `wake_up` | 85 | Chuột nhích `>= 4px` khi đang `sleep` | `550ms` → `stretch` | `surprised` | `none` |
| 16 | `drag_toy` | 90 | Kéo thả đạo cụ / tệp (`drag_start` → `drag_end`) | Đến `drag_end` | `cheeky` | `none` |
| 17 | `spin_fall` | 100 | Lắc chuột mạnh (`>= 5` lần đảo chiều, `>= 420px` trong `600ms`) | `1400ms` | `dizzy` | `stars` |

---

## 5. Tạo Skin mới không sửa code với `pet-forge` / Authoring a New Skin with `pet-forge`

> **Cách nhanh nhất / Fastest path:** trong Studio chọn **Bộ skin → Tạo skin từ ảnh hoặc emoji**. Studio dựng đủ 17 trạng thái và 4 động tác phụ từ một ảnh, xuất ra `.petpack` đã qua `validate.mjs`.

### Bước 1: Ước lượng & tạo ảnh nguồn (2 cách linh hoạt) / Step 1: Estimate & Generate Source Assets (2 Paths)

- **Cách A — API trực tiếp `gemini-nano-banana-3` (`v1beta`):** Đặt biến môi trường cục bộ `GEMINI_API_KEY` (tuyệt đối không lưu vào kho mã hay tệp cấu hình theo dõi bởi Git). Mặc định `generate` chạy ước lượng chi phí trước (dry-run); chỉ thực thi gọi API thật khi truyền thêm `--yes`:
  ```powershell
  # Ước lượng số lượt gọi trước khi chạy
  python tools/pet-forge/cli.py estimate --single 16 --decomp 2 --layers 5

  # Gọi API tạo ảnh RGBA trong suốt gốc (background: "transparent")
  $env:GEMINI_API_KEY = "<your-local-key>"
  python tools/pet-forge/cli.py generate `
    --prompt "chibi corgi puppy, 2.5D vinyl sticker, clean centered pose" `
    --out skins/my-pet/raw/idle.png --size 2K --background transparent --yes

  # Tách lớp bộ phận 3–6 lớp đồng vị trí cho khung xương 2.5D
  python tools/pet-forge/cli.py generate --decompose `
    --source skins/my-pet/raw/idle.png --layers 5 `
    --out skins/my-pet/rig/parts --yes
  ```
- **Cách B — Ảnh tạo sẵn / Antigravity `image-generator`:** Sinh ảnh nhân vật trên nền đơn sắc tương phản cao (ví dụ `#00FF00` cho nhân vật trắng, `#6A32FF` cho đạo cụ có màu xanh lá như cà rốt — **không** dùng nền trắng cho nhân vật sáng màu) rồi lưu vào `skins/my-pet/raw/`.

### Bước 2: Hậu kỳ chuẩn hóa, tách bộ phận, đóng gói Atlas & tạo âm thanh / Step 2: Post-Process, Slice Parts, Pack & Synthesize Audio

```powershell
# 1. Tách nền khử ám viền (de-spill), cắt alpha < 16, khóa baselineY, phủ viền than + sticker trắng
python tools/pet-forge/cli.py process `
  --input skins/my-pet/raw --output skins/my-pet/processed `
  --canvas 256 --baseline-y 224 --alpha-cutoff 16 `
  --inner-hex "#2A303C" --outer-hex "#FFFFFF"

# 2. (Tùy chọn) Cắt bảng bộ phận rời vào rig/parts/ và xuất ảnh kiểm khớp Show bones
python tools/pet-forge/cli.py parts `
  --sheet skins/my-pet/raw/parts_sheet.png --out-dir skins/my-pet/rig/parts `
  --assemble-out skins/my-pet/preview/rig_bones.png --show-bones

# 3. Đóng gói atlas.webp + atlas.png + atlas.json
python tools/pet-forge/cli.py pack `
  --input-dir skins/my-pet/processed --out-dir skins/my-pet/atlas `
  --name atlas --frame-size 256 --baseline-y 224

# 4. Tạo bộ âm thanh WAV sạch (hoặc đặt tệp .wav riêng của bạn vào skins/my-pet/sounds/)
python tools/pet-forge/cli.py sounds --skin snowball --out-dir skins/my-pet/sounds

# 5. Chạy kiểm định tự động 4 nền (#FFFFFF, #EDEDED, #1E1E1E, #000000 ở 48/64/192px)
python tools/pet-forge/cli.py qc skins/my-pet/processed `
  --parts-dir skins/my-pet/rig/parts `
  --bones-preview skins/my-pet/preview/rig_bones.png `
  --report skins/my-pet/preview/qc_report.json `
  --proof skins/my-pet/preview/qc_4bg.png
```

### Bước 3: Xác thực hợp đồng JSON bằng `core-spec` / Step 3: Validate Against Core Schemas

```powershell
node packages/core-spec/validate.mjs --skin skins/my-pet
```

Lệnh này kiểm tra đồng thời `manifest.json`, `atlas.json`, `rig.json`, thứ tự 20 xương, sai lệch `baselineY <= 2px`, liên kết âm thanh/hoạt cảnh và chặn path traversal. Khi trả mã thoát `0`, skin đã sẵn sàng chạy trên cả 3 hệ điều hành.

### Bước 4: Đóng tệp `.petpack` & Nạp dùng ngay / Step 4: Zip as `.petpack` & Load Everywhere

Nén nội dung **bên trong** thư mục `skins/my-pet/` (sao cho `manifest.json` nằm ở gốc file nén) thành `my-pet.petpack`:

```powershell
python -c "import shutil; shutil.make_archive('my-pet', 'zip', 'skins/my-pet')"
Move-Item my-pet.zip my-pet.petpack -Force
```

Không dùng `Compress-Archive` của Windows PowerShell 5.1: lệnh này ghi đường dẫn bằng dấu `\`, bộ nạp sẽ từ chối gói.

Cách nạp không sửa code:
- **Web 1 dòng `<script>`:** `<script src=".../mycursorpet.iife.js" data-skin-url="/skins/my-pet/manifest.json"></script>`
- **Studio (`apps/studio`):** Kéo thả trực tiếp tệp `my-pet.petpack` vào cửa sổ Studio hoặc chọn trong thanh chuyển skin.
- **Browser Extension (`apps/extension`):** Mở popup Extension → **Nhập `.petpack` / Import `.petpack`**.
- **Windows (`apps/desktop-win`) & macOS (`apps/desktop-mac`):** Chép thư mục `my-pet/` (hoặc tệp `.petpack`) vào thư mục `skins/` bên cạnh ứng dụng → mở menu khay hệ thống / thanh menu → chọn **My Pet**.

---

## 6. Thẻ duyệt chất lượng trước khi phát hành Skin / Pre-Release Skin QC Checklist

- [ ] `node packages/core-spec/validate.mjs --skin skins/<id>` thoát mã `0` (0 lỗi schema & 0 lỗi liên kết chéo).
- [ ] Ảnh `qc_4bg.png` sắc nét trên cả 4 nền `#FFFFFF`, `#EDEDED`, `#1E1E1E`, `#000000` ở 3 cỡ `48px`, `64px`, `192px`.
- [ ] 0 rác biên `alpha < 16` và 0 ám màu nền (de-spill sạch).
- [ ] Độ lệch đường chân đất `baselineY` giữa mọi khung liền kề `<= 2px`.
- [ ] Đủ 17 mã hoạt cảnh và đủ nhãn `vi`/`en` trong `actionLabels`, `name`, `description`, `speechLines`, `prop.label`.
- [ ] Kiểm trên tab `Mechanism` của Studio: xoay đủ 8 hướng, kéo thanh khung mượt, bật **`Show bones`** khớp đúng 20 xương.
