import type { ActId, CanonicalView5, LanguageCode, SkinState } from '@mycursorpet/web';
import type { CharacterDesign, ColorSlot, Mark, PresetId } from '../services/characterDesign';

export interface StudioStrings {
  appTitle: string;
  tabs: {
    playground: string;
    spritesheet: string;
    mechanism: string;
    customize: string;
  };
  topbar: {
    soundOn: string;
    soundOff: string;
    modeCompanion: string;
    modeReplace: string;
    modeTooltip: string;
    themeToDark: string;
    themeToLight: string;
    langToggle: string;
    embedBtn: string;
    importPetpack: string;
    importPetpackShort: string;
    switchSkinPrefix: string;
    skinMenu: string;
    createFromImage: string;
  };
  playground: {
    actsLabel: string;
    acts: Record<ActId, string>;
    statusPrefix: string;
    replaceHint: string;
    volumeLabel: string;
    volumeHandleHint: string;
    loadingShortcutHint: string;
    toyThrow: string;
    toyPutAway: string;
    toyHint: string;
    fileMenuOpen: string;
    fileMenuRename: string;
    fileMenuDuplicate: string;
    fileMenuCompress: string;
    fileMenuInfo: string;
    fileMenuTrash: string;
    fileMenuDeleteCopy: string;
    fileMenuTags: string;
    infoTitleSuffix: string;
    infoKind: string;
    infoKindVal: string;
    infoKindZip: string;
    infoSkin: string;
    infoVersion: string;
    infoAnims: string;
    infoSize: string;
    infoProp: string;
    infoLicense: string;
    dockSwitchSkin: string;
    dockMove: string;
    dockLeftClick: string;
    dockRightClick: string;
    dockMiddleClick: string;
    dockScroll: string;
    dockTap: string;
    dockLongPress: string;
    dockTwoFingers: string;
    dockSwipe: string;
    dockVoice: string;
    dockShakeGently: string;
    dockShakeHard: string;
    dockRest: string;
    noteContentSnowball: string;
    noteContentDefault: string;
  };
  spritesheet: {
    overviewTitle: string;
    overviewMeta: (animCount: number, dirCount: number) => string;
    allAnimations: string;
    bgLabel: string;
    baselineLabel: string;
    sizeLabel: string;
    dirLabel: string;
    downloadPng: string;
    downloadJson: string;
    framesUnit: string;
    modeRig: string;
    modeSheet: string;
    clickToInspect: string;
    hoverScrubHint: string;
    livePreview: string;
    bgNames: Record<string, string>;
  };
  mechanism: {
    frameOf: (current: number, total: number) => string;
    prevFrame: string;
    nextFrame: string;
    play: string;
    pause: string;
    showBones: string;
    bonesSummary: string;
    bonesSheetNote: string;
    fixedDirNote: string;
    fixedDirValue: string;
    dragToRotate: string;
    telemetry: {
      state: string;
      direction: string;
      fps: string;
      expression: string;
      mode: string;
      frame: string;
    };
  };
  embed: {
    title: string;
    subtitle: string;
    tabScript: string;
    tabNpm: string;
    tabReact: string;
    tabExtension: string;
    copy: string;
    copied: string;
    noteScript: string;
    noteNpm: string;
    noteReact: string;
    noteExtension: string;
    customSkinWarningTitle: string;
    customSkinWarningBody: (skinId: string) => string;
    close: string;
  };
  imageSkin: {
    title: string;
    name: string;
    pickImage: string;
    emoji: string;
    emojiHint: string;
    removeBackground: string;
    previewEmpty: string;
    use: string;
    save: string;
    close: string;
    tooLarge: string;
    emptyImage: string;
    unreadable: string;
    failed: (reason: string) => string;
  };
  customize: {
    presetGroup: string;
    presets: Record<PresetId, string>;
    presetHint: string;
    random: string;
    reset: string;
    shapeGroup: string;
    ears: string;
    earKinds: Record<CharacterDesign['ears'], string>;
    tail: string;
    tailKinds: Record<CharacterDesign['tail'], string>;
    muzzle: string;
    muzzleKinds: Record<CharacterDesign['muzzle'], string>;
    pupil: string;
    pupilKinds: Record<CharacterDesign['pupil'], string>;
    socks: string;
    sockKinds: Record<CharacterDesign['socks'], string>;
    accessory: string;
    accessoryKinds: Record<CharacterDesign['accessory'], string>;
    marks: string;
    markKinds: Record<Mark, string>;
    colorGroup: string;
    colors: Record<ColorSlot, string>;
    movement: string;
    view: string;
    views: Record<CanonicalView5, string>;
    fixedView: string;
    preview: string;
    drawing: string;
    name: string;
    defaultName: (preset: string) => string;
    use: string;
    save: string;
    progress: (done: number, total: number) => string;
    packing: string;
    noWebgl: string;
    fallback2dNote: string;
    failed: (reason: string) => string;
  };
  dropzone: {
    title: string;
    subtitle: string;
  };
  toast: {
    skinLoaded: (name: string) => string;
    petpackImported: (name: string) => string;
    petpackError: (reason: string) => string;
    copiedCode: string;
    duplicatedFile: (name: string) => string;
    renamedFile: (name: string) => string;
    compressedFile: (name: string) => string;
    trashedFile: (name: string) => string;
    restoredFile: (name: string) => string;
    downloadedPng: (name: string) => string;
    downloadedJson: (name: string) => string;
    modeChanged: (modeLabel: string) => string;
    reducedMotionOn: string;
  };
  defaultStateLabels: Record<SkinState, string>;
}

const VI_STRINGS: StudioStrings = {
  appTitle: 'MyCursorPet',
  tabs: {
    playground: 'Sân chơi',
    spritesheet: 'Bảng khung hình',
    mechanism: 'Cơ chế 1:1',
    customize: 'Tùy biến',
  },
  topbar: {
    soundOn: 'Tắt âm thanh',
    soundOff: 'Bật âm thanh',
    modeCompanion: 'Đồng hành',
    modeReplace: 'Thay con trỏ',
    modeTooltip: 'Đổi giữa chế độ Đồng hành (giữ mũi tên gốc) và Thay con trỏ',
    themeToDark: 'Chuyển sang giao diện Tối',
    themeToLight: 'Chuyển sang giao diện Sáng',
    langToggle: 'Đổi ngôn ngữ sang Tiếng Anh',
    embedBtn: 'Nhúng Web/App',
    importPetpack: 'Nạp .petpack',
    importPetpackShort: 'Nạp',
    switchSkinPrefix: 'Chọn skin',
    skinMenu: 'Bộ skin',
    createFromImage: 'Tạo skin từ ảnh hoặc emoji',
  },
  playground: {
    actsLabel: 'Động tác phụ',
    acts: { pet: 'Được vuốt ve', wash: 'Rửa mặt', knead: 'Nhồi chân', ear_scratch: 'Gãi tai', peek_bug: 'Ngó con bọ', pounce: 'Nhảy vồ', startle: 'Giật mình' },
    statusPrefix: 'Trạng thái:',
    replaceHint: 'Đang thay con trỏ — nhấn Ctrl+Alt+Shift+P để khôi phục nhanh',
    volumeLabel: 'Âm lượng',
    volumeHandleHint: 'Âm lượng (rê chuột hoặc phím âm lượng)',
    loadingShortcutHint: 'Phím tắt: L',
    toyThrow: 'Ném đồ chơi',
    toyPutAway: 'Cất đồ chơi',
    toyHint: 'kéo và thả để ném, bấm chuột phải để cất',
    fileMenuOpen: 'Mở',
    fileMenuRename: 'Đổi tên',
    fileMenuDuplicate: 'Nhân bản',
    fileMenuCompress: 'Nén thành .zip',
    fileMenuInfo: 'Thông tin',
    fileMenuTrash: 'Chuyển vào Thùng rác',
    fileMenuDeleteCopy: 'Xoá bản sao',
    fileMenuTags: 'Thẻ màu',
    infoTitleSuffix: 'Thông tin',
    infoKind: 'Loại tệp',
    infoKindVal: 'Ghi chú văn bản thuần (.txt)',
    infoKindZip: 'Tệp nén ZIP (.zip)',
    infoSkin: 'Nhân vật',
    infoVersion: 'Phiên bản',
    infoAnims: 'Hoạt cảnh',
    infoSize: 'Cỡ mặc định',
    infoProp: 'Đạo cụ',
    infoLicense: 'Giấy phép',
    dockSwitchSkin: 'Đổi Skin',
    dockMove: 'Di chuyển',
    dockLeftClick: 'Nhấp trái',
    dockRightClick: 'Nhấp phải',
    dockMiddleClick: 'Nhấp giữa',
    dockScroll: 'Cuộn lăn',
    dockTap: 'Chạm',
    dockLongPress: 'Nhấn giữ',
    dockTwoFingers: 'Hai ngón',
    dockSwipe: 'Vuốt cuộn',
    dockVoice: 'Âm thanh',
    dockShakeGently: 'Lắc nhẹ',
    dockShakeHard: 'Lắc mạnh',
    dockRest: 'Nghỉ ngơi',
    noteContentSnowball:
      'NHẬT KÝ ĐẠI CA SNOWBALL\n\nKế hoạch hôm nay:\n1. Giả vờ ngây thơ chớp mắt long lanh\n2. Chôm củ cà rốt cam & chạy 8 hướng\n3. Nâng tạ hồng 3 hiệp khi trang đang tải\n4. Hô to "FLUFFY!" khi kéo thanh âm lượng\n5. Cuộn thành cục tuyết ngủ khò Zzz',
    noteContentDefault:
      'GHI CHÚ THÚ CƯNG CON TRỎ\n\nDanh sách việc cần làm:\n1. Đuổi theo con trỏ trên sân chơi\n2. Chơi kéo thả đạo cụ nảy tường\n3. Cuộn bánh xe để lăn tròn\n4. Nghỉ ngơi và vươn vai tỉnh giấc',
  },
  spritesheet: {
    overviewTitle: 'Tổng quan 17 hoạt cảnh',
    overviewMeta: (a, d) => `${a} hoạt cảnh · ${d} hướng`,
    allAnimations: 'Tất cả hoạt cảnh',
    bgLabel: 'Nền kiểm chứng',
    baselineLabel: 'Đường chân đất (baselineY)',
    sizeLabel: 'Cỡ thật',
    dirLabel: 'Hướng',
    downloadPng: 'Tải PNG',
    downloadJson: 'Tải JSON',
    framesUnit: 'khung',
    modeRig: 'Khung xương',
    modeSheet: 'Bảng khung',
    clickToInspect: 'Bấm để phóng to lưới khung',
    hoverScrubHint: 'Rê chuột để xem động · bấm để mở toàn bộ khung',
    livePreview: 'Xem động',
    bgNames: {
      '#FFFFFF': 'Trắng tinh #FFFFFF',
      '#EDEDED': 'Xám sáng #EDEDED',
      '#1E1E1E': 'Than tối #1E1E1E',
      '#000000': 'Đen tuyền #000000',
    },
  },
  mechanism: {
    frameOf: (c, t) => `Khung ${c} / ${t}`,
    prevFrame: 'Khung trước',
    nextFrame: 'Khung kế tiếp',
    play: 'Phát',
    pause: 'Tạm dừng',
    showBones: 'Hiện xương',
    bonesSummary: '20 khớp · lò xo tai & đuôi',
    bonesSheetNote: '20 khớp tham chiếu (ảnh sheet)',
    fixedDirNote: 'Hoạt cảnh này cố định hướng S',
    fixedDirValue: 'S (cố định)',
    dragToRotate: 'Kéo ngang sân khấu hoặc bấm la bàn để xoay 8 hướng',
    telemetry: {
      state: 'Trạng thái',
      direction: 'Hướng',
      fps: 'Tốc độ',
      expression: 'Biểu cảm',
      mode: 'Kỹ thuật',
      frame: 'Khung',
    },
  },
  embed: {
    title: 'Nhúng MyCursorPet vào Web & Ứng dụng',
    subtitle: 'Chọn nền tảng để sao chép đoạn mã cấu hình khớp skin và chế độ hiện tại.',
    tabScript: '<script> 1 dòng',
    tabNpm: 'npm / TypeScript',
    tabReact: 'React',
    tabExtension: 'Tiện ích trình duyệt',
    copy: 'Sao chép',
    copied: 'Đã chép',
    noteScript:
      'Bọc Shadow DOM hoàn chỉnh, xuyên chuột 100% (pointer-events: none), tự tắt trên thiết bị cảm ứng và khi bật giảm chuyển động.',
    noteNpm:
      'Dùng cho Vite, Next.js, Electron, Tauri hoặc WebView. Gọi controller.setSkin() để đổi gói .petpack khi đang chạy.',
    noteReact:
      'Tự quản lý vòng đời mount/unmount trong React 18+, cập nhật tức thì khi đổi props skin, mode, scale hoặc language.',
    noteExtension:
      'Cài đặt thư mục apps/extension/ ở chế độ Developer Mode (Load unpacked) trên Chrome hoặc Edge để mang thú cưng lên mọi trang web.',
    customSkinWarningTitle: 'Skin cục bộ (chưa lưu trên máy chủ /skins)',
    customSkinWarningBody: (skinId) =>
      `Skin "${skinId}" là gói .petpack nạp cục bộ trong phiên trình duyệt này, nên đường dẫn /skins/${skinId} không tồn tại sẵn. Hãy tải tệp .petpack và nạp bằng setSkin(blob) hoặc giải nén vào máy chủ của bạn.`,
    close: 'Đóng hộp thoại',
  },
  imageSkin: {
    title: 'Tạo skin từ ảnh hoặc emoji',
    name: 'Tên skin',
    pickImage: 'Chọn ảnh',
    emoji: 'Hoặc nhập một emoji',
    emojiHint: 'Ví dụ: 🐸',
    removeBackground: 'Xóa nền một màu quanh ảnh',
    previewEmpty: 'Chọn ảnh hoặc nhập emoji để xem trước tại đây',
    use: 'Tạo và dùng',
    save: 'Tải .petpack',
    close: 'Đóng hộp thoại',
    tooLarge: 'Ảnh lớn hơn 20 MB. Chọn ảnh nhỏ hơn.',
    emptyImage: 'Ảnh không còn phần nào hiển thị. Bỏ chọn "Xóa nền" hoặc chọn ảnh khác.',
    unreadable: 'Không đọc được ảnh. Chọn tệp PNG, JPG, WebP hoặc SVG.',
    failed: (reason) => `Không tạo được skin: ${reason}`,
  },
  customize: {
    presetGroup: 'Mẫu gốc',
    presets: { muc: 'Mực', com: 'Cốm', que: 'Quế', khoai: 'Khoai', dau: 'Đậu' },
    presetHint: 'Chọn mẫu để nạp lại toàn bộ thiết kế và tiếng kêu của mẫu đó.',
    random: 'Ngẫu nhiên',
    reset: 'Đặt lại',
    shapeGroup: 'Hình dáng',
    ears: 'Tai',
    earKinds: { cat: 'Mèo', lop: 'Thỏ cụp', tall: 'Cáo', round: 'Gấu', drop: 'Chó cụp' },
    tail: 'Đuôi',
    tailKinds: { slim: 'Mảnh', long: 'Dài', bushy: 'Xù to', puff: 'Tròn ngắn' },
    muzzle: 'Mõm',
    muzzleKinds: { flat: 'Phẳng', short: 'Ngắn', medium: 'Vừa', long: 'Dài' },
    pupil: 'Con ngươi',
    pupilKinds: { slit: 'Khe dọc', round: 'Tròn' },
    socks: 'Tất chân',
    sockKinds: { none: 'Không', one: 'Một chân', front: 'Hai chân trước', all: 'Bốn chân' },
    accessory: 'Phụ kiện',
    accessoryKinds: { none: 'Không', scarf: 'Khăn quàng', collar: 'Vòng cổ', bow: 'Nơ' },
    marks: 'Hoa văn',
    markKinds: { belly: 'Bụng sáng', patches: 'Đốm lông', moon: 'Trăng ngực', tailTip: 'Chót đuôi sáng', notch: 'Khuyết tai' },
    colorGroup: 'Màu sắc',
    colors: { fur: 'Lông chính', fur2: 'Lông phụ', patch: 'Đốm lông', eyeTop: 'Mắt, phần trên', eyeBottom: 'Mắt, phần dưới', nose: 'Mũi', line: 'Nét miệng', acc: 'Phụ kiện' },
    movement: 'Động tác',
    view: 'Góc nhìn',
    views: { S: 'Trước', SW: 'Chéo trước', W: 'Ngang', NW: 'Chéo sau', N: 'Sau' },
    fixedView: 'Góc nhìn: cố định ở động tác này',
    preview: 'Xem trước nhân vật',
    drawing: 'Đang dựng hình xem trước',
    name: 'Tên nhân vật',
    defaultName: (preset) => `${preset} tùy biến`,
    use: 'Tạo và dùng',
    save: 'Tải .petpack',
    progress: (done, total) => `Đang vẽ khung ${done} / ${total}`,
    packing: 'Đang đóng gói',
    noWebgl: 'Trình duyệt không hỗ trợ WebGL2 nên không dựng được nhân vật. Bật tăng tốc đồ họa trong cài đặt trình duyệt, sau đó tải lại trang.',
    fallback2dNote: 'Xem trước 2D dự phòng (WebGL2 không khả dụng)',
    failed: (reason) => `Không dựng được nhân vật: ${reason}`,
  },
  dropzone: {
    title: 'Thả tệp .petpack hoặc ảnh để thêm skin',
    subtitle: 'Không cần sửa mã nguồn — tự đọc manifest.json, khung hình, khung xương và âm thanh.',
  },
  toast: {
    skinLoaded: (name) => `Đã chuyển sang skin ${name}.`,
    petpackImported: (name) => `Đã nạp gói skin ${name} thành công.`,
    petpackError: (reason) => `Không đọc được tệp .petpack: ${reason}`,
    copiedCode: 'Đã sao chép đoạn mã vào bộ nhớ tạm.',
    duplicatedFile: (name) => `Đã tạo bản sao ${name}.`,
    renamedFile: (name) => `Đã đổi tên thành ${name}.`,
    compressedFile: (name) => `Đã nén tệp ${name}.`,
    trashedFile: (name) => `Đã chuyển ${name} vào Thùng rác (Ctrl+Z để hoàn tác).`,
    restoredFile: (name) => `Đã khôi phục ${name}.`,
    downloadedPng: (name) => `Đã xuất ảnh ${name}.`,
    downloadedJson: (name) => `Đã xuất dữ liệu ${name}.`,
    modeChanged: (modeLabel) => `Đã chuyển chế độ con trỏ: ${modeLabel}.`,
    reducedMotionOn: 'Hệ thống đang bật Giảm chuyển động — giữ hiệu ứng tĩnh gọn.',
  },
  defaultStateLabels: {
    idle: 'Đứng yên',
    walk: 'Đi bộ',
    run: 'Chạy nhanh',
    sit: 'Ngồi ngoan',
    loading: 'Đang tải',
    lie_down: 'Nằm nghỉ',
    sleep: 'Ngủ khò',
    wake_up: 'Tỉnh giấc',
    stretch: 'Vươn vai',
    left_paw: 'Nhấp trái',
    right_paw: 'Nhấp phải',
    both_paws: 'Nhấp giữa',
    drag_toy: 'Kéo cà rốt',
    roll: 'Cuộn lăn',
    voice: 'Âm thanh',
    purr_turn: 'Lắc nhẹ',
    spin_fall: 'Lắc mạnh',
  },
};

const EN_STRINGS: StudioStrings = {
  appTitle: 'MyCursorPet',
  tabs: {
    playground: 'Playground',
    spritesheet: 'Sprite sheet',
    mechanism: 'Mechanism',
    customize: 'Customize',
  },
  topbar: {
    soundOn: 'Mute sound',
    soundOff: 'Unmute sound',
    modeCompanion: 'Companion',
    modeReplace: 'Replace cursor',
    modeTooltip: 'Switch between Companion (keeps native pointer) and Replace cursor mode',
    themeToDark: 'Switch to Dark theme',
    themeToLight: 'Switch to Light theme',
    langToggle: 'Switch language to Vietnamese',
    embedBtn: 'Embed Web/App',
    importPetpack: 'Import .petpack',
    importPetpackShort: 'Import',
    switchSkinPrefix: 'Select skin',
    skinMenu: 'Skins',
    createFromImage: 'Create from image or emoji',
  },
  playground: {
    actsLabel: 'Extra movements',
    acts: { pet: 'Being petted', wash: 'Wash face', knead: 'Knead', ear_scratch: 'Scratch ear', peek_bug: 'Watch a bug', pounce: 'Pounce', startle: 'Startle' },
    statusPrefix: 'State:',
    replaceHint: 'Replace cursor active — press Ctrl+Alt+Shift+P to restore immediately',
    volumeLabel: 'Volume',
    volumeHandleHint: 'Volume (hover or press hardware volume keys)',
    loadingShortcutHint: 'Shortcut: L',
    toyThrow: 'Throw toy',
    toyPutAway: 'Put toy away',
    toyHint: 'drag and release to throw, right-click to put away',
    fileMenuOpen: 'Open',
    fileMenuRename: 'Rename',
    fileMenuDuplicate: 'Duplicate',
    fileMenuCompress: 'Compress to .zip',
    fileMenuInfo: 'Get Info',
    fileMenuTrash: 'Move to Trash',
    fileMenuDeleteCopy: 'Move Copy to Trash',
    fileMenuTags: 'Tags',
    infoTitleSuffix: 'Info',
    infoKind: 'Kind',
    infoKindVal: 'Plain Text Document (.txt)',
    infoKindZip: 'ZIP Archive (.zip)',
    infoSkin: 'Character',
    infoVersion: 'Version',
    infoAnims: 'Animations',
    infoSize: 'Default size',
    infoProp: 'Signature prop',
    infoLicense: 'License',
    dockSwitchSkin: 'Switch skin',
    dockMove: 'Move',
    dockLeftClick: 'Left click',
    dockRightClick: 'Right click',
    dockMiddleClick: 'Middle click',
    dockScroll: 'Scroll',
    dockTap: 'Tap',
    dockLongPress: 'Long press',
    dockTwoFingers: 'Two fingers',
    dockSwipe: 'Swipe',
    dockVoice: 'Voice',
    dockShakeGently: 'Shake gently',
    dockShakeHard: 'Shake hard',
    dockRest: 'Rest',
    noteContentSnowball:
      'SNOWBALL TOP-SECRET LOG\n\nToday’s agenda:\n1. Act innocent with sparkly puppy eyes\n2. Snatch the orange carrot in 8 directions\n3. Pump the mini pink dumbbell during Load\n4. Shout "FLUFFY!" when volume changes\n5. Curl into a fuzzy white snowball & Zzz',
    noteContentDefault:
      'CURSOR PET NOTE\n\nTo-do list:\n1. Chase the pointer across the stage\n2. Toss and fetch the signature toy prop\n3. Scroll the wheel to roll smoothly\n4. Rest, sleep, and wake up with a stretch',
  },
  spritesheet: {
    overviewTitle: 'All 17 animations',
    overviewMeta: (a, d) => `${a} animations · ${d} directions`,
    allAnimations: 'All animations',
    bgLabel: 'Verify BG',
    baselineLabel: 'Ground baseline (baselineY)',
    sizeLabel: 'True size',
    dirLabel: 'Direction',
    downloadPng: 'Download PNG',
    downloadJson: 'Download JSON',
    framesUnit: 'frames',
    modeRig: '2.5D Rig',
    modeSheet: 'Sprite Sheet',
    clickToInspect: 'Click to inspect frame grid',
    hoverScrubHint: 'Hover to scrub live · click to inspect all frames',
    livePreview: 'Live preview',
    bgNames: {
      '#FFFFFF': 'Pure White #FFFFFF',
      '#EDEDED': 'Light Gray #EDEDED',
      '#1E1E1E': 'Charcoal #1E1E1E',
      '#000000': 'Pure Black #000000',
    },
  },
  mechanism: {
    frameOf: (c, t) => `Frame ${c} of ${t}`,
    prevFrame: 'Previous frame',
    nextFrame: 'Next frame',
    play: 'Play',
    pause: 'Pause',
    showBones: 'Show bones',
    bonesSummary: '20 joints · ear & tail springs',
    bonesSheetNote: '20 reference joints (sheet sprite)',
    fixedDirNote: 'Fixed S direction for this animation',
    fixedDirValue: 'S (fixed)',
    dragToRotate: 'Drag stage horizontally or click compass to rotate 8 views',
    telemetry: {
      state: 'State',
      direction: 'Direction',
      fps: 'FPS',
      expression: 'Expression',
      mode: 'Render',
      frame: 'Frame',
    },
  },
  embed: {
    title: 'Embed MyCursorPet in Any Web or App',
    subtitle: 'Copy ready-to-run snippets prefilled with your active skin and cursor mode.',
    tabScript: '1-Line <script>',
    tabNpm: 'npm / TypeScript',
    tabReact: 'React',
    tabExtension: 'Browser Extension',
    copy: 'Copy',
    copied: 'Copied',
    noteScript:
      'Isolated in Shadow DOM with strict pointer-events: none. Automatically pauses in background tabs, touch devices, and prefers-reduced-motion.',
    noteNpm:
      'Works with Vite, Next.js, Electron, Tauri, or WebView2. Switch .petpack skins dynamically via controller.setSkin().',
    noteReact:
      'Manages mount/unmount lifecycle cleanly in React 18+ and reacts to skin, mode, scale, and language prop updates.',
    noteExtension:
      'Load apps/extension/ via Chrome or Edge Extensions → Developer Mode → Load unpacked to bring your pet to every website.',
    customSkinWarningTitle: 'Local browser session skin',
    customSkinWarningBody: (skinId) =>
      `"${skinId}" is a local .petpack loaded only in this browser session — /skins/${skinId} is not hosted yet. Download the .petpack file and pass it to setSkin(blob), or unzip it to your own /skins/${skinId}/ directory.`,
    close: 'Close dialog',
  },
  imageSkin: {
    title: 'Create a skin from an image or emoji',
    name: 'Skin name',
    pickImage: 'Choose image',
    emoji: 'Or enter one emoji',
    emojiHint: 'Example: 🐸',
    removeBackground: 'Remove the plain background',
    previewEmpty: 'Choose an image or enter an emoji to preview it here',
    use: 'Create and use',
    save: 'Download .petpack',
    close: 'Close dialog',
    tooLarge: 'The image is larger than 20 MB. Choose a smaller one.',
    emptyImage: 'Nothing of the image is left. Clear "Remove the plain background" or choose another image.',
    unreadable: 'Cannot read the image. Choose a PNG, JPG, WebP or SVG file.',
    failed: (reason) => `Cannot create the skin: ${reason}`,
  },
  customize: {
    presetGroup: 'Template',
    presets: { muc: 'Muc', com: 'Com', que: 'Que', khoai: 'Khoai', dau: 'Dau' },
    presetHint: 'Select a template to load its full design and its voice.',
    random: 'Random',
    reset: 'Reset',
    shapeGroup: 'Shape',
    ears: 'Ears',
    earKinds: { cat: 'Cat', lop: 'Lop rabbit', tall: 'Fox', round: 'Bear', drop: 'Drop dog' },
    tail: 'Tail',
    tailKinds: { slim: 'Slim', long: 'Long', bushy: 'Bushy', puff: 'Short puff' },
    muzzle: 'Muzzle',
    muzzleKinds: { flat: 'Flat', short: 'Short', medium: 'Medium', long: 'Long' },
    pupil: 'Pupils',
    pupilKinds: { slit: 'Slit', round: 'Round' },
    socks: 'Socks',
    sockKinds: { none: 'None', one: 'One paw', front: 'Front paws', all: 'All paws' },
    accessory: 'Accessory',
    accessoryKinds: { none: 'None', scarf: 'Scarf', collar: 'Collar', bow: 'Bow' },
    marks: 'Markings',
    markKinds: { belly: 'Light belly', patches: 'Patches', moon: 'Chest moon', tailTip: 'Light tail tip', notch: 'Ear notch' },
    colorGroup: 'Colors',
    colors: { fur: 'Main fur', fur2: 'Second fur', patch: 'Patches', eyeTop: 'Eyes, upper part', eyeBottom: 'Eyes, lower part', nose: 'Nose', line: 'Mouth line', acc: 'Accessory' },
    movement: 'Movement',
    view: 'View',
    views: { S: 'Front', SW: 'Front side', W: 'Side', NW: 'Back side', N: 'Back' },
    fixedView: 'View: fixed for this movement',
    preview: 'Character preview',
    drawing: 'Drawing the preview',
    name: 'Character name',
    defaultName: (preset) => `Custom ${preset}`,
    use: 'Create and use',
    save: 'Download .petpack',
    progress: (done, total) => `Drawing frame ${done} / ${total}`,
    packing: 'Packing',
    noWebgl: 'This browser does not support WebGL2, so characters cannot be drawn. Turn on graphics acceleration in the browser settings, then reload the page.',
    fallback2dNote: '2D fallback preview (WebGL2 unavailable)',
    failed: (reason) => `The character could not be drawn: ${reason}`,
  },
  dropzone: {
    title: 'Drop a .petpack or an image to add a skin',
    subtitle: 'Zero code edits — parses manifest.json, sprites, 2.5D rig, and audio automatically.',
  },
  toast: {
    skinLoaded: (name) => `Switched to ${name}.`,
    petpackImported: (name) => `Imported ${name} skin pack.`,
    petpackError: (reason) => `Failed to load .petpack: ${reason}`,
    copiedCode: 'Snippet copied to clipboard.',
    duplicatedFile: (name) => `Created duplicate ${name}.`,
    renamedFile: (name) => `Renamed to ${name}.`,
    compressedFile: (name) => `Compressed ${name}.`,
    trashedFile: (name) => `Moved ${name} to Trash (Ctrl+Z to undo).`,
    restoredFile: (name) => `Restored ${name}.`,
    downloadedPng: (name) => `Exported ${name}.`,
    downloadedJson: (name) => `Exported ${name}.`,
    modeChanged: (modeLabel) => `Cursor mode set to ${modeLabel}.`,
    reducedMotionOn: 'System prefers-reduced-motion is active — motion minimized.',
  },
  defaultStateLabels: {
    idle: 'Idle',
    walk: 'Walk',
    run: 'Run',
    sit: 'Sit',
    loading: 'Loading',
    lie_down: 'Lie down',
    sleep: 'Sleep',
    wake_up: 'Wake up',
    stretch: 'Stretch',
    left_paw: 'Left paw',
    right_paw: 'Right paw',
    both_paws: 'Both paws',
    drag_toy: 'Drag toy',
    roll: 'Roll',
    voice: 'Voice',
    purr_turn: 'Purr and turn',
    spin_fall: 'Spin and fall',
  },
};

export function getStrings(lang: LanguageCode): StudioStrings {
  return lang === 'en' ? EN_STRINGS : VI_STRINGS;
}
