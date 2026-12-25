# Pet-Forge (`tools/pet-forge/`)

Dây chuyền tạo, hậu kỳ, kiểm định (QC), đóng gói atlas và tổng hợp âm thanh cho gói skin **MyCursorPet** (`.petpack` / `skins/<id>/`).

## Thành phần

| Module | Vai trò |
|---|---|
| `gemini_nb3_driver.py` | Driver chính thức cho **Gemini Nano Banana 3** (`gemini-nano-banana-3`, `v1beta`): RGBA trong suốt gốc (`response_format.background="transparent"`), phân tách 3–6 lớp đồng tọa độ (`decompose_layers`), `thinking_level`, nhất quán đa lượt (`Interactions API`), ước lượng chi phí/số lượt gọi trước khi chạy, đọc khóa từ `GEMINI_API_KEY` (tuyệt đối không lưu cứng khóa). Hỗ trợ cả `google-genai` SDK lẫn REST `urllib` không cần cài thêm gói. |
| `postprocess.py` | Tách nền thông minh (giữ RGBA thật; chroma key `#00FF00` / `#6A32FF` kèm xóa lỗ chroma khép kín & bảo vệ lông trắng; de-spill khử ám viền JPEG; cắt nhiễu `alpha < 16 -> 0`), khóa đường chân đất `baselineY` (sai lệch `<= 1px`), phủ viền sticker đồng nhất (viền trong than `#2A303C` + viền ngoài die-cut trắng `#FFFFFF` + bóng tiếp đất mềm `rgba(15,23,42,0.16)`), cắt bộ phận rig, ghép thử khung xương (`Show bones`), đóng gói atlas (PNG + lossless WebP + JSON) và xuất bảng chứng minh 4 nền (`48px`, `64px`, `192px`). |
| `qc_check.py` | Kiểm định tự động: true alpha, 0 pixel nhiễu `0 < alpha < 16`, 0 chroma spill rìa & 0 túi chroma bị kẹt bên trong, 0 cắt mép khung, sai lệch `baselineY <= 2px`, độ tương phản 4 nền (`#FFFFFF`, `#EDEDED`, `#1E1E1E`, `#000000`). |
| `sound_synth.py` | Tổng hợp đủ 12 hiệu ứng âm thanh WAV 44.1 kHz 16-bit mono mượt, không nổ đầu/đuôi (raised-cosine fade) cho `snowball` và `mochi-cat`. |
| `skin_builder.py` / `build_snowball.py` / `build_mochi_cat.py` | Đóng gói hoàn chỉnh gói skin chuẩn `core-spec` (`manifest.json`, `atlas.json/.webp/.png`, `rig.json` 20 xương + 8 biểu cảm, `props/`, `sounds/`, `preview/avatar.png`, `all17_contact_sheet.png`, `qc_4bg.png`, `.petpack`) và gọi `packages/core-spec/validate.mjs --skin`. |
| `cli.py` | Giao diện dòng lệnh ngắn gọn: `estimate`, `generate`, `process`, `parts`, `pack`, `qc`, `sounds`, `build`. |
| `test_pet_forge.py` | Bộ tự kiểm chứng toàn tuyến, bao gồm 5 phép thử tiêm lỗi cố ý chứng minh `qc_check.py` bắt thật. |

## Lệnh dùng nhanh

```powershell
# 1. Tự kiểm chứng dây chuyền
python tools/pet-forge/test_pet_forge.py

# 2. Ước lượng số lượt gọi Nano Banana 3 trước khi chạy API thật
python tools/pet-forge/cli.py estimate --single 10 --decomp 1 --layers 5

# 3. Hậu kỳ sprite (tách nền + de-spill + khóa chân đất + viền sticker + bóng)
python tools/pet-forge/cli.py process --input skins/snowball/raw/master_idle.jpg --output skins/snowball/processed/master_idle.png

# 4. Cắt 7 bộ phận rig và dựng ảnh kiểm chứng ghép khớp + Show bones
python tools/pet-forge/cli.py parts --sheet skins/snowball/raw/parts_sheet.jpg --out-dir skins/snowball/rig/parts --inner-px 0.0 --assemble-out skins/snowball/preview/rig_assembled.png --show-bones

# 5. Đóng gói Atlas (PNG + lossless WebP + atlas.json)
python tools/pet-forge/cli.py pack --input-dir skins/snowball/processed --out-dir skins/snowball/atlas

# 6. Kiểm định QC và xuất ảnh bằng chứng 4 nền (48 / 64 / 192px)
python tools/pet-forge/cli.py qc skins/snowball/processed --props carrot_prop --parts-dir skins/snowball/rig/parts --report skins/snowball/preview/qc.json --proof skins/snowball/preview/proof.png

# 7. Tổng hợp bộ âm thanh WAV sạch
python tools/pet-forge/cli.py sounds --skin snowball --out-dir skins/snowball/sounds
```
