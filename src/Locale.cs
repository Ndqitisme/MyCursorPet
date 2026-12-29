using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

sealed partial class Locale
{
    public static readonly string[] NativeNames =
    {
        "Tiếng Việt", "English", "简体中文", "繁體中文", "日本語", "한국어",
        "Español", "Français", "Deutsch", "Português", "Русский", "Bahasa Indonesia",
        "ไทย", "Italiano", "Türkçe", "Polski", "Nederlands", "Українська",
        "Bahasa Melayu", "हिन्दी"
    };

    public static readonly string[] EnglishNames =
    {
        "Vietnamese", "English", "Chinese (Simplified)", "Chinese (Traditional)", "Japanese", "Korean",
        "Spanish", "French", "German", "Portuguese", "Russian", "Indonesian",
        "Thai", "Italian", "Turkish", "Polish", "Dutch", "Ukrainian",
        "Malay", "Hindi"
    };

    public static readonly string[] Codes =
    {
        "vi", "en", "zh-CN", "zh-TW", "ja", "ko",
        "es", "fr", "de", "pt-BR", "ru", "id",
        "th", "it", "tr", "pl", "nl", "uk",
        "ms", "hi"
    };

    public static readonly string[] SearchAliases =
    {
        "tieng viet vietnam vn",
        "english eng us uk usa",
        "zhongwen china chinese simplified cn putonghua hanzi",
        "fanti taiwan hong kong macau chinese traditional tw hk mo",
        "nihongo japan japanese jp",
        "hangugeo hangul korea korean kr",
        "espanol spain spanish castilian es",
        "francais france french fr",
        "deutsch germany german de",
        "portugues portugal brazil portuguese br pt",
        "russkiy russia russian ru",
        "indonesia indonesian indo bahasa id",
        "thailand thai phasa thai th",
        "italiano italy italian it",
        "turkce turkey turkiye turkish tr",
        "polski poland polish pl",
        "nederlands netherlands holland dutch nl",
        "ukrainska ukraine ukrainian ua uk",
        "melayu malaysia malay my ms",
        "hindi devanagari india in hi"
    };

    public string FontFamily;
    public string TrayText;
    public string StudioTitle, StageTitle, StageDragHint, HotkeyHint;
    public string TabLook, TabCursor, TabActions, TabSettings, TabTools, TabSupport;
    public string DonatePageWise, DonatePageSwift, DonateCopyAll, DonateCopied, DonateClickHint;
    public string DonateQrTitle, DonateQrDesc, DonateCopyAcct, DonateSaveQr, DonateDirectNote;
    public string ToolsCapSection, ToolsProdSection, ToolsCompSection, ToolsHotkeyHint;
    public string ToolSnip, ToolPin, ToolHistory, ToolGif, ToolCaptureWithPet, ToolDropShelf;
    public string ToolOcr, ToolColor, ToolRuler, ToolClip, ToolLiveDraw, ToolSpotlight, ToolMagnifier, ToolPresHud;
    public string ToolStickyNote, ToolPomodoro, SquadSettingLabel, ToolMusicDance, ToolEyeRest, ToolHydration, ToolContextAware, ToolExportPack, ToolImportPack;
    public string TrayQuickSnip, TrayQuickPin, TrayQuickOcr, TrayQuickNote;
    public string CoatSection, RandomCoat, SizeSection, VolumeSection, SoundToggleLabel, OpacitySection, LanguageSection;
    public string PowerSection, IdleToySection, ThemeSection;
    public string ActionTabBasic, ActionTabAdvanced, ActionTabTriggers, BongoOnTypeLabel, BlockedByTyping, BlockedByHiddenPet;
    public string LookPatternLabel, LookFurLabel, LookMarkLabel, LookEyeLabel, LookResetBtn, ReactionsResetBtn, ShowcaseBtn;
    public string SafeClearanceLabel, MarkerStyleLabel, ToggleHotkeyLabel, HotkeyRecordPrompt, HotkeyConflictMsg, DropPackOverlay;
    public string SettingsPageGeneral, SettingsPageLanguages, SettingsPageHotkeys, HotkeyZoomLabel;
    public string LangSearchPlaceholder, LangSearchNoResult, LangSearchClear, LangPickerHint;
    public string YarnLabel, CaptureHideLabel, HideTypingLabel, HideFullscreenLabel, ShrinkMenuLabel, AllowSleepLabel, AvoidTextLabel, FindSpaceLabel, ReactSystemLabel, StartLoginLabel;
    public string CursorSection, CursorSafeNote, CursorImport, CursorImportShort, CursorAdvancedBtn, FullCursorPackLabel, LaserTrailLabel, ToyReactionLabel, CursorDialogTitle;
    public string CursorEditorTitle, CursorEditorPickBtn, CursorEditorAutoFill, CursorEditorClearRole, CursorEditorResetAll, CursorEditorHotspotAuto, CursorEditorHotspotHint, CursorEditorApply, CursorEditorCancel;
    public string CursorEditorAutoDesc, CursorEditorErrSize, CursorEditorErrDecode;
    public string[] CursorRoleNames;
    public string SignatureAutoTitle, SignatureAutoBadge;
    public string CursorOnlyBtn, CursorOnlyShowBtn, CursorOnlyToggle, CursorOnlyNote;
    public string ThrowYarnBtn, PutYarnBtn, ShowBonesChip;
    public string MenuOpen, MenuCharacters, MenuFishCursor, MenuCursorOnly, MenuThrowYarn, MenuPutYarn, MenuPause, MenuQuit;
    public string MenuStateOn, MenuStateOff, MenuCustomizeBtn;
    public string Pause, Resume, Quit, Mute, Timeout, RunningNote, PausedNote;
    public string[] GroupNames, GroupShortNames, Coats, Cursors, PropNames, Sizes, StudioActions, QuickChips;
    public string[] PowerNames, IdleToyNames, ThemeNames, ShadingNames, OutlineNames, CoatVariantNames, CoatVariantTags, ReactionNames;

    static readonly Locale[] All =
    {
        // 0: Vietnamese (vi) — default
        new Locale
        {
            FontFamily = "Segoe UI",
            TrayText = "MyCursorPet 3D · Nhấp mở menu, nhấp đúp mở bảng cấu hình",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "Sân khấu 3D",
            StageDragHint = "Kéo xoay · Đúp đặt lại",
            HotkeyHint = "←/→ đổi nhân vật · 1–6 chuyển tab · Space vỗ tay · B khung xương",
            TabLook = "Nhân vật",
            TabCursor = "Con trỏ",
            TabActions = "Hành động",
            TabSettings = "Cài đặt",
            TabTools = "Công cụ",
            TabSupport = "Ủng hộ",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (Quốc tế)",
            DonateCopyAll = "Chép tất cả",
            DonateCopied = "Đã chép",
            DonateClickHint = "Nhấp vào bất kỳ dòng nào để sao chép chính xác vào Clipboard.",
            DonateQrTitle = "Quét mã VietQR",
            DonateQrDesc = "Quét bằng app ngân hàng VN để chuyển nhanh 24/7.",
            DonateCopyAcct = "Chép STK",
            DonateSaveQr = "Lưu mã QR…",
            DonateDirectNote = "Chuyển khoản trực tiếp tới NGUYEN DUC QUI (VietinBank) · Không phí trung gian.",
            ToolsCapSection = "Chụp màn hình, Vẽ Vector, Ghim & Chia sẻ",
            ToolsProdSection = "Năng suất 1 giây & Thuyết trình",
            ToolsCompSection = "Đồng hành thông minh & .petpack",
            ToolsHotkeyHint = "Alt + phím",
            ToolSnip = "Chụp",
            ToolPin = "Ghim",
            ToolHistory = "Lịch sử ảnh",
            ToolGif = "Quay GIF",
            ToolCaptureWithPet = "Chụp kèm thú cưng",
            ToolDropShelf = "Giỏ giữ file (Ôm giỏ)",
            ToolOcr = "OCR",
            ToolColor = "Màu",
            ToolRuler = "Thước",
            ToolClip = "Clip",
            ToolLiveDraw = "Vẽ sống",
            ToolSpotlight = "Đèn rọi",
            ToolMagnifier = "Kính lúp",
            ToolPresHud = "Phím/Click HUD",
            ToolStickyNote = "Ghi chú",
            ToolPomodoro = "Pomodoro",
            SquadSettingLabel = "Đội thú đồng hành",
            ToolMusicDance = "Nhún theo nhạc",
            ToolEyeRest = "Nghỉ mắt 20p",
            ToolHydration = "Nhắc uống nước",
            ToolContextAware = "Ngữ cảnh (IDE/Pin)",
            ToolExportPack = "Xuất .petpack…",
            ToolImportPack = "Nhập .petpack…",
            TrayQuickSnip = "Chụp",
            TrayQuickPin = "Ghim",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "Ghi chú",
            CoatSection = "Chọn nhân vật 3D (42 bé)",
            RandomCoat = "Ngẫu nhiên",
            SizeSection = "Kích thước thú cưng",
            PowerSection = "Năng lực GPU (Siêu anh hùng)",
            IdleToySection = "Đồ chơi tự chơi khi rảnh",
            ThemeSection = "Chủ đề bảng điều khiển",
            ActionTabBasic = "Cơ bản (16)",
            ActionTabAdvanced = "Nâng cao 3D (12)",
            ActionTabTriggers = "Phản ứng (9)",
            BongoOnTypeLabel = "Gõ bàn phím theo bạn",
            BlockedByTyping = "Tắt vì đang bật gõ bàn phím", BlockedByHiddenPet = "Đang ẩn thú cưng",
            LookPatternLabel = "Hoa văn",
            LookFurLabel = "Màu lông",
            LookMarkLabel = "Màu vân",
            LookEyeLabel = "Mắt",
            LookResetBtn = "Gốc",
            ReactionsResetBtn = "Bật tất cả",
            ShowcaseBtn = "Trình diễn",
            SafeClearanceLabel = "Tránh che điểm bấm",
            MarkerStyleLabel = "Điểm chạm:",
            SettingsPageGeneral = "Chung",
            SettingsPageLanguages = "Ngôn ngữ",
            SettingsPageHotkeys = "Phím tắt",
            HotkeyZoomLabel = "Mức phóng kính lúp / cỡ đèn rọi",
            LangSearchPlaceholder = "Tìm ngôn ngữ (VD: Việt, 日本語, fr…)",
            LangSearchNoResult = "Không tìm thấy ngôn ngữ phù hợp",
            LangSearchClear = "Xóa bộ lọc",
            LangPickerHint = "Tìm & chọn trong 20 ngôn ngữ…",
            ToggleHotkeyLabel = "Tạm dừng / tiếp tục",
            HotkeyRecordPrompt = "Nhấn phím… (Esc hủy)",
            HotkeyConflictMsg = "Phím tắt đang được dùng. Chọn tổ hợp khác có Ctrl hoặc Alt.",
            DropPackOverlay = "Thả file .petpack để áp dụng",
            CursorSection = "Con trỏ vật phẩm & đồ chơi",
            CursorSafeNote = "Đổi ngay · Tự khôi phục khi thoát",
            CursorImport = "Chọn ảnh con trỏ tùy chỉnh (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "Chọn file (.ani/.gif/.png)…",
            CursorAdvancedBtn = "Tùy chỉnh nâng cao (Hotspot / .ani / .gif)…",
            FullCursorPackLabel = "Bộ con trỏ đầy đủ (Loading / Link / Cuộn)",
            SignatureAutoTitle = "Vật phẩm theo thú cưng (tự đổi)",
            SignatureAutoBadge = "Tự động",
            LaserTrailLabel = "Vệt tia laser",
            ToyReactionLabel = "Phản ứng đồ chơi",
            CursorDialogTitle = "Chọn tệp con trỏ tùy chỉnh (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "Tùy chỉnh Bộ Con Trỏ & Điểm Chạm (Hotspot)",
            CursorEditorPickBtn = "Chọn file (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "Tự sinh các vai trò khác từ ảnh chính",
            CursorEditorClearRole = "Xóa mục này",
            CursorEditorResetAll = "Đặt lại hết",
            CursorEditorHotspotAuto = "Tự động",
            CursorEditorHotspotHint = "Nhấp hoặc kéo trên khung phóng đại 6× để đặt điểm chạm (Hotspot) chính xác từng pixel.",
            CursorEditorApply = "Áp dụng",
            CursorEditorCancel = "Hủy",
            CursorEditorAutoDesc = "Tự động tạo đồng bộ (chưa gắn file riêng)",
            CursorEditorErrSize = "Tệp con trỏ vượt quá giới hạn 4 MB.",
            CursorEditorErrDecode = "Không đọc được tệp con trỏ hoặc ảnh này.",
            CursorRoleNames = new[] { "Chính", "Tải nền", "Đang bận", "Bấm link", "Văn bản", "Cuộn/Kéo" },
            CursorOnlyBtn = "Chỉ giữ con trỏ",
            CursorOnlyShowBtn = "Hiện thú cưng",
            CursorOnlyToggle = "Ẩn thú cưng, chỉ giữ con trỏ đang chọn",
            CursorOnlyNote = "Đang ẩn thú cưng · giữ con trỏ",
            ThrowYarnBtn = "Ném bóng len",
            PutYarnBtn = "Cất bóng len",
            ShowBonesChip = "Xương 3D",
            MenuOpen = "Mở bảng cấu hình",
            MenuCharacters = "Chọn nhân vật 3D",
            MenuFishCursor = "Con trỏ hình con cá",
            MenuCursorOnly = "Ẩn thú cưng (chỉ giữ con trỏ)",
            MenuThrowYarn = "Ném quả bóng len ra màn hình",
            MenuPutYarn = "Cất quả bóng len",
            MenuPause = "Tạm dừng tất cả",
            MenuQuit = "Thoát MyCursorPet 3D",
            MenuStateOn = "Đang bật",
            MenuStateOff = "Đang tắt",
            MenuCustomizeBtn = "Bảng cấu hình",
            VolumeSection = "Âm lượng hiệu ứng",
            SoundToggleLabel = "Âm thanh hiệu ứng",
            OpacitySection = "Độ rõ thú cưng",
            YarnLabel = "Cuộn len khi kéo",
            CaptureHideLabel = "Ẩn khi quay/chụp",
            HideTypingLabel = "Ẩn mờ khi gõ phím",
            HideFullscreenLabel = "Ẩn khi toàn màn hình",
            ShrinkMenuLabel = "Thu nhỏ khi mở menu",
            AllowSleepLabel = "Tự ngủ khi rảnh",
            AvoidTextLabel = "Tránh che chữ",
            FindSpaceLabel = "Đứng vào chỗ trống",
            ReactSystemLabel = "Phản ứng hệ thống",
            StartLoginLabel = "Chạy cùng Windows",
            LanguageSection = "Ngôn ngữ giao diện",
            Pause = "Tạm dừng",
            Resume = "Tiếp tục",
            Quit = "Thoát ứng dụng",
            Mute = "Tắt",
            Timeout = "Khởi động quá thời gian",
            RunningNote = "Đang đồng hành 3D · GPU D3D11",
            PausedNote = "Đã tạm dừng",
            GroupNames = new[] { "Mèo (8)", "Chiikawa (8)", "Đẳng Cấp Thú Cưng (8)", "Anh hùng (12)", "Hoang dã (6)" },
            GroupShortNames = new[] { "Mèo", "Chiikawa", "Thú Cưng", "Anh hùng", "Hoang dã" },
            Coats = new[]
            {
                "Mèo Đen", "Mèo Cam", "Mèo Trắng · Tim", "Mèo Tam Thể", "Mèo Vằn Bạc", "Mèo Mướp", "Mèo Xiêm", "Mèo Noel",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw (Sét)", "Emberfox (Lửa)", "Frostbun (Băng)", "Bouldor (Địa chấn)", "Duskclaw (Bóng tối)", "Novahound (Tinh tú)",
                "Cáo Đỏ", "Gấu Trúc Đỏ", "Cua Đỏ", "Chó Golden", "Capybara (Yuzu)", "Chim Cánh Cụt",
                "Tideguin (Thủy)", "Bloompan (Hoa)", "Galewolf (Gió)", "Solalion (Mặt trời)", "Pulsechip (Sóng âm)", "Prismbara (Pha lê)"
            },
            Cursors = new[]
            {
                "Mặc định", "Tia laser", "Con cá khô", "Cuộn len", "Lông vũ", "Chuột bông", "Chấm tròn", "Ảnh tùy chọn",
                "Theo thú cưng", "Kiếm chiến binh", "Quyển sách cũ", "Quả đào hồng", "Củ cà rốt", "Dấu chân"
            },
            PropNames = new[]
            {
                "Con cá khô", "Kẹo gậy Noel", "Gậy Sasumata hồng", "Gậy Sasumata xanh", "Trượng phép Usagi",
                "Quả đào hồng", "Kiếm chiến binh", "Cốc đồ uống bọt", "Tô mì Ramen", "Quyển sách cũ",
                "Củ cà rốt chìa khóa", "Bóng tennis Max", "Xương gặm lớn", "Gối tim hồng", "Đùi gà quay",
                "Hạt dẻ sóc", "Que đánh trứng", "Hạt hướng dương",
                "Tia sét Voltpaw", "Cầu lửa Emberfox", "Tinh thể băng", "Búa địa chấn", "Mặt nạ bóng đêm", "Đũa sao băng",
                "Quả rừng đỏ", "Chồi tre non", "Vỏ sò ngọc", "Đĩa bay xanh", "Quýt Yuzu vàng", "Cá tuyết bạc",
                "Đinh ba thủy triều", "Quạt hoa anh đào", "Phi tiêu cuồng phong", "Khiên mặt trời", "Micro sóng âm", "Tinh thể lăng kính"
            },
            PowerNames = new[] { "Mặc định", "Tắt", "Sét", "Lửa", "Băng", "Địa chấn", "Bóng tối", "Tinh tú", "Thủy", "Hoa", "Gió", "Mặt trời", "Sóng âm", "Pha lê" },
            IdleToyNames = new[] { "Tắt", "Ngẫu nhiên", "Bóng len", "Chuột cót", "Lông vũ", "Cá bông" },
            ThemeNames = new[] { "Hổ phách", "Len đỏ", "Vàng mèo" },
            ShadingNames = new[] { "3D Mềm", "Phẳng", "Nhung" },
            OutlineNames = new[] { "Tự động", "Viền trắng", "Nét mảnh", "Tắt" },
            CoatVariantNames = new[] { "Nguyên bản", "Biến thể 1", "Biến thể 2" },
            CoatVariantTags = new[] { "Vằn Lynx", "Tuyết Star", "Trắng tuyền", "Vá Van", "Tất trắng", "Sao trán", "Sắc Tuyết", "Hoàng hôn", "Ánh trăng", "Hoàng kim" },
            ReactionNames = new[] { "Vỗ khi nhấp", "Cuộn khi lăn", "Chóng mặt lắc", "Kéo cuộn len", "Phím âm lượng", "Xoay khi bận", "Vồ & Drift", "Trò lúc rảnh", "Âm bước chân êm" },
            Sizes = new[] { "Cực nhỏ", "Nhỏ", "Vừa", "Lớn", "Cực lớn" },
            StudioActions = new[]
            {
                "Rửa mặt", "Nhào bột", "Nhảy vồ", "Kêu gọi",
                "Vỗ tay trái", "Vỗ tay phải", "Vỗ hai tay", "Cuộn tròn lăn",
                "Xoay vui 360°", "Chóng mặt ngã", "Ngủ trưa", "Vươn vai dậy",
                "Gãi tai", "Bắt bướm", "Chơi đồ chơi", "Giật mình",
                "Lộn ngược 360°", "Phanh trượt Drift", "Rình vồ mồi", "Đuổi bắt đuôi",
                "Đứng vẫy tay", "Hắt hơi mạnh", "Ngáp vươn rũ", "Lăn ngửa bụng",
                "Nhảy ăn mừng", "Thò đầu ngó", "Đập bàn Bongo", "Tuyệt chiêu nhóm"
            },
            QuickChips = new[] { "Rửa mặt", "Đồ chơi", "3 cú vỗ", "Xương 3D" }
        },
        // 1: English (en)
        new Locale
        {
            FontFamily = "Segoe UI",
            TrayText = "MyCursorPet 3D · Click menu, double-click Studio",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "Live 3D Stage",
            StageDragHint = "Drag · Dbl-click reset",
            HotkeyHint = "←/→ switch pet · 1–6 tabs · Space swat · B bones",
            TabLook = "Pets",
            TabCursor = "Cursor",
            TabActions = "Actions",
            TabSettings = "Settings",
            TabTools = "Tools",
            TabSupport = "Support",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (International)",
            DonateCopyAll = "Copy all",
            DonateCopied = "Copied",
            DonateClickHint = "Click any row to copy the exact value to the Clipboard.",
            DonateQrTitle = "VietQR (Vietnam)",
            DonateQrDesc = "Scan with any Vietnam banking app for instant 24/7 transfer.",
            DonateCopyAcct = "Copy Acct",
            DonateSaveQr = "Save QR…",
            DonateDirectNote = "Direct bank transfer to NGUYEN DUC QUI (VietinBank) · No platform cut.",
            ToolsCapSection = "Screen Capture, Vector Draw, Pin & Share",
            ToolsProdSection = "1-Second Productivity & Presentation",
            ToolsCompSection = "Smart Companion & .petpack",
            ToolsHotkeyHint = "Alt + key",
            ToolSnip = "Snip",
            ToolPin = "Pin",
            ToolHistory = "History",
            ToolGif = "GIF Rec",
            ToolCaptureWithPet = "Include pet in snips",
            ToolDropShelf = "Pet Drop Shelf",
            ToolOcr = "OCR",
            ToolColor = "Color",
            ToolRuler = "Ruler",
            ToolClip = "Clip",
            ToolLiveDraw = "Live Draw",
            ToolSpotlight = "Spotlight",
            ToolMagnifier = "Magnifier",
            ToolPresHud = "Key/Click HUD",
            ToolStickyNote = "Note",
            ToolPomodoro = "Pomodoro",
            SquadSettingLabel = "Companion squad",
            ToolMusicDance = "Music dance",
            ToolEyeRest = "20m eye rest",
            ToolHydration = "Water alert",
            ToolContextAware = "IDE/Battery AI",
            ToolExportPack = "Export .petpack…",
            ToolImportPack = "Import .petpack…",
            TrayQuickSnip = "Snip",
            TrayQuickPin = "Pin",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "Note",
            CoatSection = "Choose 3D Character (42)",
            RandomCoat = "Random",
            SizeSection = "Pet Size",
            PowerSection = "GPU Superhero Powers",
            IdleToySection = "When Away, Plays With",
            ThemeSection = "Studio Design Theme",
            ActionTabBasic = "Classic (16)",
            ActionTabAdvanced = "Advanced 3D (12)",
            ActionTabTriggers = "Triggers (9)",
            BongoOnTypeLabel = "Pet types along with you",
            BlockedByTyping = "Off while the pet types along", BlockedByHiddenPet = "Pet is hidden",
            LookPatternLabel = "Pattern",
            LookFurLabel = "Fur",
            LookMarkLabel = "Mark",
            LookEyeLabel = "Eyes",
            LookResetBtn = "Reset",
            ReactionsResetBtn = "Enable All",
            ShowcaseBtn = "Showcase",
            SafeClearanceLabel = "Clear click spot",
            MarkerStyleLabel = "Marker:",
            SettingsPageGeneral = "General",
            SettingsPageLanguages = "Language",
            SettingsPageHotkeys = "Hotkeys",
            HotkeyZoomLabel = "Magnifier zoom / spotlight size",
            LangSearchPlaceholder = "Search language (e.g. Việt, 日本語, fr…)",
            LangSearchNoResult = "No matching languages found",
            LangSearchClear = "Clear filter",
            LangPickerHint = "Search & choose from 20 languages…",
            ToggleHotkeyLabel = "Pause / resume",
            HotkeyRecordPrompt = "Press keys… (Esc)",
            HotkeyConflictMsg = "This hotkey is in use. Choose another one with Ctrl or Alt.",
            DropPackOverlay = "Drop .petpack to import",
            CursorSection = "Signature Props & Toys",
            CursorSafeNote = "Instant swap · Auto-restores",
            CursorImport = "Import Custom Cursor (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "Import (.ani/.gif/.png)…",
            CursorAdvancedBtn = "Advanced (Hotspot / .ani / .gif)…",
            FullCursorPackLabel = "Full Windows Cursor Pack (Loading / Link / Scroll)",
            SignatureAutoTitle = "Follow Pet's Signature Prop",
            SignatureAutoBadge = "Auto",
            LaserTrailLabel = "Laser Trail",
            ToyReactionLabel = "Toy Reaction",
            CursorDialogTitle = "Choose Custom Cursor (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "Custom Cursor Suite & Hotspot Editor",
            CursorEditorPickBtn = "Pick (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "Auto-generate other roles from Main",
            CursorEditorClearRole = "Clear Role",
            CursorEditorResetAll = "Reset All",
            CursorEditorHotspotAuto = "Auto",
            CursorEditorHotspotHint = "Click or drag on the 6× zoomed grid to set the exact pixel click hotspot.",
            CursorEditorApply = "Apply",
            CursorEditorCancel = "Cancel",
            CursorEditorAutoDesc = "Auto-generated (no custom file assigned)",
            CursorEditorErrSize = "Cursor file exceeds the 4 MB limit.",
            CursorEditorErrDecode = "Could not decode the selected cursor/image file.",
            CursorRoleNames = new[] { "Normal", "Working", "Busy", "Link", "Text", "Scroll" },
            CursorOnlyBtn = "Cursor Only",
            CursorOnlyShowBtn = "Show Pet",
            CursorOnlyToggle = "Hide pet, keep active toy cursor",
            CursorOnlyNote = "Pet hidden · toy cursor active",
            ThrowYarnBtn = "Throw Yarn Ball",
            PutYarnBtn = "Put Yarn Away",
            ShowBonesChip = "3D Bones",
            MenuOpen = "Open Studio",
            MenuCharacters = "3D Characters",
            MenuFishCursor = "Fish Cursor",
            MenuCursorOnly = "Hide Pet (Keep Cursor)",
            MenuThrowYarn = "Throw Yarn Ball",
            MenuPutYarn = "Put Yarn Ball Away",
            MenuPause = "Pause All",
            MenuQuit = "Quit MyCursorPet 3D",
            MenuStateOn = "On",
            MenuStateOff = "Off",
            MenuCustomizeBtn = "Open Studio",
            VolumeSection = "Sound Volume",
            SoundToggleLabel = "Sound Effects",
            OpacitySection = "Pet Opacity",
            YarnLabel = "Yarn when dragging",
            CaptureHideLabel = "Hide in capture",
            HideTypingLabel = "Fade while typing",
            HideFullscreenLabel = "Hide in fullscreen",
            ShrinkMenuLabel = "Shrink near menus",
            AllowSleepLabel = "Nap when idle",
            AvoidTextLabel = "Keep off text",
            FindSpaceLabel = "Stand in clear space",
            ReactSystemLabel = "System reactions",
            StartLoginLabel = "Start with Windows",
            LanguageSection = "Interface Language",
            Pause = "Pause",
            Resume = "Resume",
            Quit = "Quit App",
            Mute = "Mute",
            Timeout = "Startup timed out",
            RunningNote = "Live 3D VSync · D3D11 GPU",
            PausedNote = "Paused",
            GroupNames = new[] { "Cats (8)", "Chiikawa (8)", "Secret Life of Pets (8)", "Heroes (12)", "Wild (6)" },
            GroupShortNames = new[] { "Cats", "Chiikawa", "Pets", "Heroes", "Wild" },
            Coats = new[]
            {
                "Black Cat", "Orange Tabby", "White · Heart", "Calico", "Silver Tabby", "Mackerel Tabby", "Siamese", "Santa Paws",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw", "Emberfox", "Frostbun", "Bouldor", "Duskclaw", "Novahound",
                "Red Fox", "Red Panda", "Coral Crab", "Golden Retriever", "Zen Capybara", "Emperor Penguin",
                "Tideguin", "Bloompan", "Galewolf", "Solalion", "Pulsechip", "Prismbara"
            },
            Cursors = new[]
            {
                "System Default", "Laser Dot", "Dried Fish", "Yarn Ball", "Feather Toy", "Toy Mouse", "Mini Dot", "Custom Image",
                "Pet Signature", "Warrior Sword", "Story Book", "Pink Peach", "Fresh Carrot", "Paw Print"
            },
            PropNames = new[]
            {
                "Dried Fish", "Candy Cane", "Pink Sasumata", "Blue Sasumata", "Usagi Staff",
                "Pink Peach", "Warrior Sword", "Frothy Drink", "Ramen Bowl", "Story Book",
                "Key Carrot", "Tennis Ball", "Big Bone", "Pink Heart Pillow", "Roast Chicken",
                "Squirrel Acorn", "Mixer Whisk", "Sunflower Seed",
                "Lightning Bolt", "Fire Orb", "Ice Crystal", "Quake Hammer", "Shadow Mask", "Star Wand",
                "Forest Berry", "Bamboo Shoot", "Pearl Shell", "Flying Disc", "Golden Yuzu", "Silver Sardine",
                "Hydro Trident", "Blossom Fan", "Cyclone Shuriken", "Solar Crest", "Sonic Mic", "Prism Crystal"
            },
            PowerNames = new[] { "Auto", "Off", "Bolt", "Fire", "Ice", "Quake", "Shadow", "Stars", "Water", "Nature", "Wind", "Solar", "Sonic", "Crystal" },
            IdleToyNames = new[] { "None", "Surprise", "Yarn", "Mouse", "Feather", "Fish" },
            ThemeNames = new[] { "Warm Amber", "Red Yarn", "Golden Cat" },
            ShadingNames = new[] { "Soft 3D", "Flat", "Velvet" },
            OutlineNames = new[] { "Auto", "Sticker", "Thin", "Off" },
            CoatVariantNames = new[] { "Original", "Variant 1", "Variant 2" },
            CoatVariantTags = new[] { "Lynx Point", "Star Point", "Pure Snow", "Turkish Van", "White Socks", "Star Blaze", "Winter Snow", "Sunset", "Moonlight", "Golden" },
            ReactionNames = new[] { "Click Swat", "Scroll Roll", "Shake Dizzy", "Drag Yarn", "Volume Keys", "Busy Spin", "Pounce & Drift", "Idle Quirks", "Soft Footsteps" },
            Sizes = new[] { "Tiny", "Small", "Medium", "Large", "XL" },
            StudioActions = new[]
            {
                "Wash Face", "Knead", "Pounce Leap", "Voice Call",
                "Left Swat", "Right Swat", "Both Swat", "Roll Over",
                "Happy Spin", "Dizzy Fall", "Take a Nap", "Stretch Wake",
                "Ear Scratch", "Chase Bug", "Play Toy", "Startle Hop",
                "Backflip", "Power Drift", "Stealth Stalk", "Chase Tail",
                "Wave Hello", "Big Sneeze", "Big Yawn", "Belly Flop",
                "Victory Dance", "Edge Peek", "Bongo Paws", "Signature Move"
            },
            QuickChips = new[] { "Wash", "Play Toy", "3 Swats", "Bones" }
        },
        // 2: Simplified Chinese (zh-CN)
        new Locale
        {
            FontFamily = "Microsoft YaHei UI",
            TrayText = "MyCursorPet 3D · 单击菜单，双击打开设置面板",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "实时 3D 舞台",
            StageDragHint = "拖动旋转 · 双击回正",
            HotkeyHint = "←/→ 切换角色 · 1–6 切换标签 · Space 拍爪 · B 骨骼",
            TabLook = "角色",
            TabCursor = "指针",
            TabActions = "动作",
            TabSettings = "设置",
            TabTools = "工具",
            TabSupport = "赞助",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT（国际电汇）",
            DonateCopyAll = "复制全部",
            DonateCopied = "已复制",
            DonateClickHint = "点击任意一行即可准确复制到剪贴板。",
            DonateQrTitle = "越南 VietQR 扫码",
            DonateQrDesc = "使用任意越南银行应用扫码即可 24/7 即时转账。",
            DonateCopyAcct = "复制账号",
            DonateSaveQr = "保存二维码…",
            DonateDirectNote = "直接转账至 NGUYEN DUC QUI (VietinBank) · 无平台抽成。",
            ToolsCapSection = "截屏标注、贴图置顶与分享",
            ToolsProdSection = "效率小工具与演示模式",
            ToolsCompSection = "智能陪伴与 .petpack",
            ToolsHotkeyHint = "Alt + 键",
            ToolSnip = "截屏",
            ToolPin = "贴图",
            ToolHistory = "截图历史",
            ToolGif = "录 GIF",
            ToolCaptureWithPet = "截屏包含宠物",
            ToolDropShelf = "宠物暂存篮",
            ToolOcr = "OCR",
            ToolColor = "取色",
            ToolRuler = "标尺",
            ToolClip = "剪贴板",
            ToolLiveDraw = "屏幕画笔",
            ToolSpotlight = "聚光灯",
            ToolMagnifier = "放大镜",
            ToolPresHud = "按键/点击显示",
            ToolStickyNote = "便签",
            ToolPomodoro = "番茄钟",
            SquadSettingLabel = "陪伴小队",
            ToolMusicDance = "随音乐律动",
            ToolEyeRest = "20分护眼",
            ToolHydration = "喝水提醒",
            ToolContextAware = "IDE/电量感知",
            ToolExportPack = "导出 .petpack…",
            ToolImportPack = "导入 .petpack…",
            TrayQuickSnip = "截屏",
            TrayQuickPin = "贴图",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "便签",
            CoatSection = "选择 3D 角色 (42)",
            RandomCoat = "随机",
            SizeSection = "宠物体型",
            PowerSection = "GPU 超能力特效",
            IdleToySection = "空闲自动玩具",
            ThemeSection = "面板主题配色",
            ActionTabBasic = "基础动作 (16)",
            ActionTabAdvanced = "进阶 3D (12)",
            ActionTabTriggers = "触发开关 (9)",
            BongoOnTypeLabel = "宠物随您敲键盘",
            BlockedByTyping = "开启宠物敲键盘时不可用", BlockedByHiddenPet = "宠物已隐藏",
            LookPatternLabel = "花纹",
            LookFurLabel = "毛色",
            LookMarkLabel = "纹色",
            LookEyeLabel = "眼色",
            LookResetBtn = "还原",
            ReactionsResetBtn = "全部开启",
            ShowcaseBtn = "循环演示",
            SafeClearanceLabel = "避让点击处",
            MarkerStyleLabel = "标记样式:",
            SettingsPageGeneral = "常规",
            SettingsPageLanguages = "语言",
            SettingsPageHotkeys = "快捷键",
            HotkeyZoomLabel = "放大镜倍率 / 聚光灯大小",
            LangSearchPlaceholder = "搜索语言（如 中文、Việt、en、fr…）",
            LangSearchNoResult = "未找到匹配的语言",
            LangSearchClear = "清除筛选",
            LangPickerHint = "在 20 种语言中搜索并切换…",
            ToggleHotkeyLabel = "暂停 / 继续",
            HotkeyRecordPrompt = "请按组合键…",
            HotkeyConflictMsg = "快捷键已被占用。请选择其他含 Ctrl 或 Alt 的组合键。",
            DropPackOverlay = "松开导入 .petpack",
            CursorSection = "专属道具与逗宠指针",
            CursorSafeNote = "即时切换 · 退出自动恢复",
            CursorImport = "导入自定义指针 (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "导入 (.ani/.gif/.png)…",
            CursorAdvancedBtn = "高级自定义 (热点 / .ani / .gif)…",
            FullCursorPackLabel = "完整系统指针包（加载 / 链接 / 滚动）",
            SignatureAutoTitle = "跟随角色专属道具（自动切换）",
            SignatureAutoBadge = "自动",
            LaserTrailLabel = "激光尾迹",
            ToyReactionLabel = "玩具联动",
            CursorDialogTitle = "选择自定义指针 (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "自定义指针套件与热点编辑器",
            CursorEditorPickBtn = "选择文件 (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "从主指针自动生成其余状态",
            CursorEditorClearRole = "清除此项",
            CursorEditorResetAll = "全部重置",
            CursorEditorHotspotAuto = "自动",
            CursorEditorHotspotHint = "在左侧 6× 放大网格上点击或拖动即可设置精确像素热点。",
            CursorEditorApply = "应用",
            CursorEditorCancel = "取消",
            CursorEditorAutoDesc = "自动同步生成（未指定单独文件）",
            CursorEditorErrSize = "指针文件超出 4 MB 大小限制。",
            CursorEditorErrDecode = "无法解析所选指针或图片文件。",
            CursorRoleNames = new[] { "常规", "后台加载", "忙碌", "链接", "文本", "滚动" },
            CursorOnlyBtn = "仅留指针",
            CursorOnlyShowBtn = "显示宠物",
            CursorOnlyToggle = "隐藏宠物，仅保留当前指针",
            CursorOnlyNote = "已隐藏宠物 · 保留指针",
            ThrowYarnBtn = "抛出毛线球",
            PutYarnBtn = "收起毛线球",
            ShowBonesChip = "3D骨骼",
            MenuOpen = "打开面板",
            MenuCharacters = "选择 3D 角色",
            MenuFishCursor = "小鱼干指针",
            MenuCursorOnly = "隐藏宠物（仅保留指针）",
            MenuThrowYarn = "抛出毛线球",
            MenuPutYarn = "收起毛线球",
            MenuPause = "暂停全部",
            MenuQuit = "退出 MyCursorPet 3D",
            MenuStateOn = "已开启",
            MenuStateOff = "已关闭",
            MenuCustomizeBtn = "打开面板",
            VolumeSection = "音效音量",
            SoundToggleLabel = "特效声音",
            OpacitySection = "宠物不透明度",
            YarnLabel = "拖动显示毛线球",
            CaptureHideLabel = "录屏截屏隐藏",
            HideTypingLabel = "打字时淡出",
            HideFullscreenLabel = "全屏游戏隐藏",
            ShrinkMenuLabel = "菜单打开缩小",
            AllowSleepLabel = "空闲自动打盹",
            AvoidTextLabel = "避开文字",
            FindSpaceLabel = "停在空白处",
            ReactSystemLabel = "系统状态联动",
            StartLoginLabel = "开机自动启动",
            LanguageSection = "界面语言",
            Pause = "暂停",
            Resume = "继续",
            Quit = "退出应用",
            Mute = "静音",
            Timeout = "启动超时",
            RunningNote = "3D 垂直同步 · D3D11 GPU",
            PausedNote = "已暂停",
            GroupNames = new[] { "猫咪 (8)", "吉伊卡哇 (8)", "爱宠大机密 (8)", "超级英雄 (12)", "野生动物 (6)" },
            GroupShortNames = new[] { "猫咪", "吉伊", "爱宠", "英雄", "野生" },
            Coats = new[]
            {
                "黑猫", "橘猫", "白猫 · 爱心", "三花猫", "银虎斑", "狸花猫", "暹罗猫", "圣诞黑猫",
                "吉伊卡哇", "小八", "乌萨奇", "飞鼠莫莫", "海獭师傅", "栗子馒头", "风狮狮萨", "古本屋",
                "小白兔", "麦克", "杜老大", "啾啾", "冰冰", "小莫", "巴迪", "诺曼",
                "闪电爪", "烈焰狐", "冰霜兔", "震地熊", "暗影猫", "星辰犬",
                "红狐狸", "小熊猫", "珊瑚蟹", "金毛犬", "卡皮巴拉", "帝企鹅",
                "浪潮企鹅", "花影熊猫", "疾风银狼", "烈阳狮王", "音浪飞鼠", "晶辉水豚"
            },
            Cursors = new[]
            {
                "系统默认", "激光红点", "小鱼干", "毛线球", "逗猫羽毛", "小老鼠", "极简圆点", "自定义图",
                "角色专属", "讨伐宝剑", "古本旧书", "粉嫩桃子", "胡萝卜", "小爪印"
            },
            PropNames = new[]
            {
                "小鱼干", "圣诞拐杖糖", "粉色讨伐棒", "蓝色讨伐棒", "乌萨奇讨伐棍",
                "粉嫩桃子", "讨伐宝剑", "泡沫饮品杯", "郎拉面碗", "古本旧书",
                "钥匙胡萝卜", "网球", "大骨头", "粉色爱心枕", "香烤鸡腿",
                "松鼠橡果", "打蛋器", "瓜子",
                "闪电之矢", "烈焰火球", "冰晶雪花", "震地战锤", "暗影面具", "星辰魔杖",
                "森林浆果", "嫩竹笋", "珍珠贝壳", "飞盘", "金柚子", "银雪鱼",
                "浪潮三叉戟", "樱花羽扇", "疾风手里剑", "烈阳圣盾", "音浪麦克风", "棱镜晶石"
            },
            PowerNames = new[] { "默认", "关闭", "闪电", "火焰", "寒冰", "地震", "暗影", "星辰", "水流", "自然", "疾风", "烈阳", "音浪", "水晶" },
            IdleToyNames = new[] { "关闭", "随机", "毛线球", "发条鼠", "逗猫羽", "鱼玩偶" },
            ThemeNames = new[] { "暖琥珀", "红毛线", "金猫爪" },
            ShadingNames = new[] { "柔和光影", "扁平", "绒感" },
            OutlineNames = new[] { "自动", "白边", "细线", "无" },
            CoatVariantNames = new[] { "原版", "样式 1", "样式 2" },
            CoatVariantTags = new[] { "山猫纹", "星辰点", "纯雪白", "梵猫斑", "白袜", "额星", "冬雪", "日落", "月光", "鎏金" },
            ReactionNames = new[] { "点击拍打", "滚轮翻滚", "摇晃晕倒", "拖拽毛线", "音量键呼唤", "忙碌旋转", "飞扑与漂移", "闲置小动作", "轻柔脚步声" },
            Sizes = new[] { "极小", "小号", "中号", "大号", "特大" },
            StudioActions = new[]
            {
                "洗脸", "踩奶", "飞扑跳跃", "叫一声",
                "左爪拍击", "右爪拍击", "双爪拍击", "团身翻滚",
                "开心转圈", "转晕跌倒", "睡觉打盹", "伸懒腰醒来",
                "后脚挠耳", "追拍蝴蝶", "玩耍玩具", "受惊跳起",
                "后空翻", "漂移急刹", "潜行摇臀扑", "追尾巴转圈",
                "站立挥手", "打大喷嚏", "大哈欠抖毛", "翻肚皮撒娇",
                "胜利欢呼舞", "探头张望", "邦戈猫敲桌", "专属招牌技"
            },
            QuickChips = new[] { "洗脸", "玩玩具", "三连拍", "骨骼" }
        },
        // 3: Traditional Chinese (zh-TW)
        new Locale
        {
            FontFamily = "Microsoft YaHei UI",
            TrayText = "MyCursorPet 3D · 單擊選單，雙擊開啟設定面板",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "即時 3D 舞台",
            StageDragHint = "拖曳旋轉 · 雙擊回正",
            HotkeyHint = "←/→ 切換角色 · 1–6 切換分頁 · Space 拍爪 · B 骨骼",
            TabLook = "角色",
            TabCursor = "指標",
            TabActions = "動作",
            TabSettings = "設定",
            TabTools = "工具",
            TabSupport = "贊助",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT（國際電匯）",
            DonateCopyAll = "複製全部",
            DonateCopied = "已複製",
            DonateClickHint = "點擊任意一行即可準確複製到剪貼簿。",
            DonateQrTitle = "越南 VietQR 掃碼",
            DonateQrDesc = "使用任意越南銀行應用掃碼即可 24/7 即時轉帳。",
            DonateCopyAcct = "複製帳號",
            DonateSaveQr = "儲存 QR 碼…",
            DonateDirectNote = "直接轉帳至 NGUYEN DUC QUI (VietinBank) · 無平台抽成。",
            ToolsCapSection = "截圖標註、釘選貼圖與分享",
            ToolsProdSection = "效率工具與簡報模式",
            ToolsCompSection = "智慧陪伴與 .petpack",
            ToolsHotkeyHint = "Alt + 鍵",
            ToolSnip = "截圖",
            ToolPin = "釘選",
            ToolHistory = "截圖紀錄",
            ToolGif = "錄 GIF",
            ToolCaptureWithPet = "截圖包含寵物",
            ToolDropShelf = "寵物暫存籃",
            ToolOcr = "OCR",
            ToolColor = "取色",
            ToolRuler = "尺規",
            ToolClip = "剪貼簿",
            ToolLiveDraw = "螢幕畫筆",
            ToolSpotlight = "聚光燈",
            ToolMagnifier = "放大鏡",
            ToolPresHud = "按鍵/點擊顯示",
            ToolStickyNote = "便籤",
            ToolPomodoro = "番茄鐘",
            SquadSettingLabel = "陪伴小隊",
            ToolMusicDance = "隨音樂律動",
            ToolEyeRest = "20分護眼",
            ToolHydration = "喝水提醒",
            ToolContextAware = "IDE/電量感知",
            ToolExportPack = "匯出 .petpack…",
            ToolImportPack = "匯入 .petpack…",
            TrayQuickSnip = "截圖",
            TrayQuickPin = "釘選",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "便籤",
            CoatSection = "選擇 3D 角色 (42)",
            RandomCoat = "隨機",
            SizeSection = "寵物體型",
            PowerSection = "GPU 超能力特效",
            IdleToySection = "閒置自動玩具",
            ThemeSection = "面板主題配色",
            ActionTabBasic = "基礎動作 (16)",
            ActionTabAdvanced = "進階 3D (12)",
            ActionTabTriggers = "觸發開關 (9)",
            BongoOnTypeLabel = "寵物隨您敲鍵盤",
            BlockedByTyping = "開啟寵物敲鍵盤時無法使用", BlockedByHiddenPet = "寵物已隱藏",
            LookPatternLabel = "花紋",
            LookFurLabel = "毛色",
            LookMarkLabel = "紋色",
            LookEyeLabel = "眼色",
            LookResetBtn = "還原",
            ReactionsResetBtn = "全部開啟",
            ShowcaseBtn = "循環演示",
            SafeClearanceLabel = "避讓點擊處",
            MarkerStyleLabel = "標記樣式:",
            SettingsPageGeneral = "一般",
            SettingsPageLanguages = "語言",
            SettingsPageHotkeys = "快捷鍵",
            HotkeyZoomLabel = "放大鏡倍率 / 聚光燈大小",
            LangSearchPlaceholder = "搜尋語言 (Việt, 日本語, fr…)",
            LangSearchNoResult = "找不到符合的語言",
            LangSearchClear = "清除篩選",
            LangPickerHint = "在 20 種語言中搜尋與切換…",
            ToggleHotkeyLabel = "暫停 / 繼續",
            HotkeyRecordPrompt = "請按組合鍵…",
            HotkeyConflictMsg = "快捷鍵已被佔用。請選擇其他含 Ctrl 或 Alt 的組合鍵。",
            DropPackOverlay = "放開匯入 .petpack",
            CursorSection = "專屬道具與逗寵指標",
            CursorSafeNote = "即時切換 · 退出自動還原",
            CursorImport = "匯入自訂指標 (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "匯入 (.ani/.gif/.png)…",
            CursorAdvancedBtn = "進階自訂 (熱點 / .ani / .gif)…",
            FullCursorPackLabel = "完整系統指標包（載入 / 連結 / 捲動）",
            SignatureAutoTitle = "跟隨角色專屬道具（自動切換）",
            SignatureAutoBadge = "自動",
            LaserTrailLabel = "雷射尾跡",
            ToyReactionLabel = "玩具聯動",
            CursorDialogTitle = "選擇自訂指標 (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "自訂指標套件與熱點編輯器",
            CursorEditorPickBtn = "選擇檔案 (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "從主指標自動產生其餘狀態",
            CursorEditorClearRole = "清除此項",
            CursorEditorResetAll = "全部重設",
            CursorEditorHotspotAuto = "自動",
            CursorEditorHotspotHint = "在左側 6× 放大格線上點擊或拖曳即可設定精確像素熱點。",
            CursorEditorApply = "套用",
            CursorEditorCancel = "取消",
            CursorEditorAutoDesc = "自動同步產生（未指定個別檔案）",
            CursorEditorErrSize = "指標檔案超過 4 MB 大小限制。",
            CursorEditorErrDecode = "無法解析所選指標或圖片檔案。",
            CursorRoleNames = new[] { "一般", "背景載入", "忙碌", "連結", "文字", "捲動" },
            CursorOnlyBtn = "僅留指標",
            CursorOnlyShowBtn = "顯示寵物",
            CursorOnlyToggle = "隱藏寵物，僅保留目前指標",
            CursorOnlyNote = "已隱藏寵物 · 保留指標",
            ThrowYarnBtn = "拋出毛線球",
            PutYarnBtn = "收起毛線球",
            ShowBonesChip = "3D骨骼",
            MenuOpen = "開啟面板",
            MenuCharacters = "選擇 3D 角色",
            MenuFishCursor = "小魚乾指標",
            MenuCursorOnly = "隱藏寵物（僅保留指標）",
            MenuThrowYarn = "拋出毛線球",
            MenuPutYarn = "收起毛線球",
            MenuPause = "暫停全部",
            MenuQuit = "退出 MyCursorPet 3D",
            MenuStateOn = "已開啟",
            MenuStateOff = "已關閉",
            MenuCustomizeBtn = "開啟面板",
            VolumeSection = "音效音量",
            SoundToggleLabel = "特效聲音",
            OpacitySection = "寵物不透明度",
            YarnLabel = "拖動顯示毛線球",
            CaptureHideLabel = "錄影截圖隱藏",
            HideTypingLabel = "打字時淡出",
            HideFullscreenLabel = "全螢幕自動隱藏",
            ShrinkMenuLabel = "開啟選單縮小",
            AllowSleepLabel = "閒置自動打盹",
            AvoidTextLabel = "避開文字",
            FindSpaceLabel = "停在空白處",
            ReactSystemLabel = "系統狀態聯動",
            StartLoginLabel = "開機自動啟動",
            LanguageSection = "介面語言",
            Pause = "暫停",
            Resume = "繼續",
            Quit = "退出應用",
            Mute = "靜音",
            Timeout = "啟動逾時",
            RunningNote = "3D 垂直同步 · D3D11 GPU",
            PausedNote = "已暫停",
            GroupNames = new[] { "貓咪 (8)", "吉伊卡哇 (8)", "寵物當家 (8)", "超級英雄 (12)", "野生動物 (6)" },
            GroupShortNames = new[] { "貓咪", "吉伊", "寵物", "英雄", "野生" },
            Coats = new[]
            {
                "黑貓", "橘貓", "白貓 · 愛心", "三花貓", "銀虎斑", "狸花貓", "暹羅貓", "聖誕黑貓",
                "吉伊卡哇", "小八", "烏薩奇", "飛鼠莫莫", "海獺師傅", "栗子饅頭", "風獅獅薩", "古本屋",
                "雪球兔", "麥斯", "公爵", "小潔", "克蘿伊", "小莫", "巴弟", "諾曼",
                "閃電爪", "烈焰狐", "冰霜兔", "震地熊", "暗影貓", "星辰犬",
                "紅狐狸", "小熊貓", "珊瑚蟹", "黃金獵犬", "水豚君", "國王企鵝",
                "浪潮企鵝", "花影熊貓", "疾風銀狼", "烈陽獅王", "音浪飛鼠", "晶輝水豚"
            },
            Cursors = new[]
            {
                "系統預設", "雷射紅點", "小魚乾", "毛線球", "逗貓羽毛", "小老鼠", "極簡圓點", "自訂圖片",
                "角色專屬", "討伐寶劍", "古本舊書", "粉嫩桃子", "胡蘿蔔", "小爪印"
            },
            PropNames = new[]
            {
                "小魚乾", "聖誕枴杖糖", "粉色討伐棒", "藍色討伐棒", "烏薩奇討伐棍",
                "粉嫩桃子", "討伐寶劍", "泡沫飲品杯", "郎拉麵碗", "古本舊書",
                "鑰匙胡蘿蔔", "網球", "大骨頭", "粉色愛心枕", "香烤雞腿",
                "松鼠橡果", "打蛋器", "葵花籽",
                "閃電之矢", "烈焰火球", "冰晶雪花", "震地戰錘", "暗影面具", "星辰魔杖",
                "森林漿果", "嫩竹筍", "珍珠貝殼", "飛盤", "黃金柚子", "銀雪魚",
                "浪潮三叉戟", "櫻花羽扇", "疾風手裡劍", "烈陽聖盾", "音浪麥克風", "稜鏡晶石"
            },
            PowerNames = new[] { "預設", "關閉", "閃電", "火焰", "寒冰", "地震", "暗影", "星辰", "水流", "自然", "疾風", "烈陽", "音浪", "水晶" },
            IdleToyNames = new[] { "關閉", "隨機", "毛線球", "發條鼠", "逗貓羽", "魚玩偶" },
            ThemeNames = new[] { "暖琥珀", "紅毛線", "金貓爪" },
            ShadingNames = new[] { "柔和光影", "扁平", "絨感" },
            OutlineNames = new[] { "自動", "白邊", "細線", "無" },
            CoatVariantNames = new[] { "原版", "樣式 1", "樣式 2" },
            CoatVariantTags = new[] { "山貓紋", "星辰點", "純雪白", "梵貓斑", "白襪", "額星", "冬雪", "日落", "月光", "鎏金" },
            ReactionNames = new[] { "點擊拍打", "滾輪翻滾", "搖晃暈倒", "拖曳毛線", "音量鍵呼喚", "忙碌旋轉", "飛撲與甩尾", "閒置小動作", "輕柔腳步聲" },
            Sizes = new[] { "極小", "小號", "中號", "大號", "特大" },
            StudioActions = new[]
            {
                "洗臉", "踩奶", "飛撲跳躍", "叫一聲",
                "左爪拍擊", "右爪拍擊", "雙爪拍擊", "團身翻滾",
                "開心轉圈", "轉暈跌倒", "睡覺打盹", "伸懶腰醒來",
                "後腳搔耳", "追拍蝴蝶", "玩耍玩具", "受驚跳起",
                "後空翻", "甩尾急煞", "潛行搖臀撲", "追尾巴轉圈",
                "站立揮手", "打大噴嚏", "大哈欠抖毛", "翻肚皮撒嬌",
                "勝利歡呼舞", "探頭張望", "邦戈貓敲桌", "專屬招牌技"
            },
            QuickChips = new[] { "洗臉", "玩玩具", "三連拍", "骨骼" }
        },
        // 4: Japanese (ja)
        new Locale
        {
            FontFamily = "Meiryo UI",
            TrayText = "MyCursorPet 3D · クリックでメニュー、Wクリックで設定",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "ライブ 3D",
            StageDragHint = "ドラッグ回転 · Wクリック戻す",
            HotkeyHint = "←/→ キャラ切替 · 1–6 タブ · Space パンチ · B 骨格",
            TabLook = "キャラ",
            TabCursor = "カーソル",
            TabActions = "アクション",
            TabSettings = "設定",
            TabTools = "ツール",
            TabSupport = "支援",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT（国際送金）",
            DonateCopyAll = "すべてコピー",
            DonateCopied = "コピー済",
            DonateClickHint = "各行をクリックすると正確な値をクリップボードへコピーします。",
            DonateQrTitle = "VietQR（ベトナム国内）",
            DonateQrDesc = "ベトナムの銀行アプリで読み取り即時送金できます。",
            DonateCopyAcct = "口座番号コピー",
            DonateSaveQr = "QR を保存…",
            DonateDirectNote = "NGUYEN DUC QUI (VietinBank) への直接送金・仲介手数料なし。",
            ToolsCapSection = "スクショ編集・ピン留め・共有",
            ToolsProdSection = "作業効率化＆プレゼン機能",
            ToolsCompSection = "スマート相棒＆.petpack",
            ToolsHotkeyHint = "Alt + キー",
            ToolSnip = "撮影",
            ToolPin = "ピン",
            ToolHistory = "撮影履歴",
            ToolGif = "GIF録画",
            ToolCaptureWithPet = "ペットも一緒に撮影",
            ToolDropShelf = "一時ファイル棚",
            ToolOcr = "OCR",
            ToolColor = "スポイト",
            ToolRuler = "定規",
            ToolClip = "クリップ",
            ToolLiveDraw = "画面描画",
            ToolSpotlight = "ライト",
            ToolMagnifier = "ルーペ",
            ToolPresHud = "キー/クリック",
            ToolStickyNote = "付箋",
            ToolPomodoro = "ポモドーロ",
            SquadSettingLabel = "ペット隊（匹数）",
            ToolMusicDance = "音楽リズム",
            ToolEyeRest = "20分目休憩",
            ToolHydration = "水分リマインド",
            ToolContextAware = "IDE/電池反応",
            ToolExportPack = ".petpack書出…",
            ToolImportPack = ".petpack読込…",
            TrayQuickSnip = "撮影",
            TrayQuickPin = "ピン",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "付箋",
            CoatSection = "3D キャラを選ぶ (42)",
            RandomCoat = "ランダム",
            SizeSection = "サイズ",
            PowerSection = "GPU スーパーパワー",
            IdleToySection = "放置中のおもちゃ",
            ThemeSection = "パネルテーマ",
            ActionTabBasic = "基本 (16)",
            ActionTabAdvanced = "上級 3D (12)",
            ActionTabTriggers = "反応設定 (9)",
            BongoOnTypeLabel = "入力に合わせてキーを打つ",
            BlockedByTyping = "キーを打つ設定がオンのため無効", BlockedByHiddenPet = "ペット非表示中",
            LookPatternLabel = "模様",
            LookFurLabel = "毛色",
            LookMarkLabel = "柄色",
            LookEyeLabel = "瞳",
            LookResetBtn = "戻す",
            ReactionsResetBtn = "すべてON",
            ShowcaseBtn = "自動デモ",
            SafeClearanceLabel = "クリック避け",
            MarkerStyleLabel = "マーカー:",
            SettingsPageGeneral = "一般",
            SettingsPageLanguages = "言語",
            SettingsPageHotkeys = "ショートカット",
            HotkeyZoomLabel = "ルーペ倍率 / ライトの大きさ",
            LangSearchPlaceholder = "言語を検索 (日本語, Việt, fr…)",
            LangSearchNoResult = "一致する言語がありません",
            LangSearchClear = "絞り込みを解除",
            LangPickerHint = "20言語から検索して切り替え…",
            ToggleHotkeyLabel = "一時停止 / 再開",
            HotkeyRecordPrompt = "キー入力… (Esc)",
            HotkeyConflictMsg = "使用中のショートカットです。Ctrl か Alt を含む別のキーを選択してください。",
            DropPackOverlay = ".petpack をドロップして適用",
            CursorSection = "専用アイテム・カーソル",
            CursorSafeNote = "即時切替 · 終了時自動復元",
            CursorImport = "カスタムカーソルを選択 (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "読込 (.ani/.gif/.png)…",
            CursorAdvancedBtn = "詳細設定 (ホットスポット / .ani / .gif)…",
            FullCursorPackLabel = "フルカーソルパック（読込・リンク・スクロール）",
            SignatureAutoTitle = "キャラの持ち物に連動（自動切替）",
            SignatureAutoBadge = "自動",
            LaserTrailLabel = "レーザー軌跡",
            ToyReactionLabel = "おもちゃ連動",
            CursorDialogTitle = "カスタムカーソルを選択 (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "カスタムカーソル＆ホットスポット設定",
            CursorEditorPickBtn = "ファイル選択 (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "メインから他状態を自動生成",
            CursorEditorClearRole = "クリア",
            CursorEditorResetAll = "全て戻す",
            CursorEditorHotspotAuto = "自動",
            CursorEditorHotspotHint = "左の6倍プレビューをクリック／ドラッグして基準点（ホットスポット）を設定できます。",
            CursorEditorApply = "適用",
            CursorEditorCancel = "キャンセル",
            CursorEditorAutoDesc = "自動生成（個別ファイル未指定）",
            CursorEditorErrSize = "カーソルファイルが 4 MB の上限を超えています。",
            CursorEditorErrDecode = "選択したカーソルまたは画像ファイルを読み込めませんでした。",
            CursorRoleNames = new[] { "通常", "バック読込", "待機中", "リンク", "文字", "スクロール" },
            CursorOnlyBtn = "カーソルのみ",
            CursorOnlyShowBtn = "ペット表示",
            CursorOnlyToggle = "ペット非表示・選択カーソルを維持",
            CursorOnlyNote = "ペット非表示・カーソル有効",
            ThrowYarnBtn = "毛糸玉を投げる",
            PutYarnBtn = "毛糸玉を片付け",
            ShowBonesChip = "骨格3D",
            MenuOpen = "スタジオを開く",
            MenuCharacters = "3D キャラクター",
            MenuFishCursor = "煮干しカーソル",
            MenuCursorOnly = "ペット非表示（カーソル維持）",
            MenuThrowYarn = "毛糸玉を投げる",
            MenuPutYarn = "毛糸玉を片付ける",
            MenuPause = "すべて一時停止",
            MenuQuit = "MyCursorPet 3D を終了",
            MenuStateOn = "オン",
            MenuStateOff = "オフ",
            MenuCustomizeBtn = "設定パネル",
            VolumeSection = "効果音の音量",
            SoundToggleLabel = "効果音",
            OpacitySection = "ペットの不透明度",
            YarnLabel = "ドラッグ毛糸玉",
            CaptureHideLabel = "録画・スクショ非表示",
            HideTypingLabel = "入力中は薄く表示",
            HideFullscreenLabel = "全画面アプリで非表示",
            ShrinkMenuLabel = "メニュー表示で縮小",
            AllowSleepLabel = "待機時にうたた寝",
            AvoidTextLabel = "文字を隠さない",
            FindSpaceLabel = "空いた場所で待機",
            ReactSystemLabel = "システム反応",
            StartLoginLabel = "Windows起動時に実行",
            LanguageSection = "表示言語",
            Pause = "一時停止",
            Resume = "再開",
            Quit = "アプリ終了",
            Mute = "ミュート",
            Timeout = "起動タイムアウト",
            RunningNote = "3D VSync · D3D11 GPU",
            PausedNote = "一時停止中",
            GroupNames = new[] { "ねこ (8)", "ちいかわ (8)", "ペット (8)", "ヒーロー (12)", "野生 (6)" },
            GroupShortNames = new[] { "ねこ", "ちいかわ", "ペット", "ヒーロー", "野生" },
            Coats = new[]
            {
                "黒猫", "茶トラ", "白猫・ハート", "三毛猫", "シルバータビー", "キジトラ", "シャム猫", "サンタ黒猫",
                "ちいかわ", "ハチワレ", "うさぎ", "モモンガ", "ラッコ", "くりまんじゅう", "シーサー", "古本屋",
                "スノーボール", "マックス", "デューク", "ギジェット", "クロエ", "メル", "バディ", "ノーマン",
                "ボルトポー", "エンバーフォックス", "フロストバン", "ボルダー", "ダスククロウ", "ノヴァハウンド",
                "アカギツネ", "レッサーパンダ", "サンゴガニ", "ゴールデン", "カピバラ", "ペンギン",
                "タイドグイン", "ブルームパン", "ゲイルウルフ", "ソラリオン", "パルスチップ", "プリズムバラ"
            },
            Cursors = new[]
            {
                "システム標準", "レーザー赤点", "煮干し", "毛糸玉", "猫じゃらし", "ネズミ玩具", "ミニドット", "カスタム画像",
                "キャラ連動", "討伐の剣", "古本ブック", "ピンクの桃", "にんじん", "にくきゅう"
            },
            PropNames = new[]
            {
                "煮干し", "キャンディケイン", "ピンクさすまた", "青いさすまた", "うさぎの討伐棒",
                "ピンクの桃", "ラッコの剣", "泡ドリンク", "郎ラーメン", "古本ブック",
                "鍵にんじん", "テニスボール", "大きな骨", "ピンクハート枕", "ローストチキン",
                "どんぐり", "泡立て器", "ひまわりの種",
                "稲妻ボルト", "炎オーブ", "氷結晶", "地震ハンマー", "影マスク", "星ワンド",
                "森のベリー", "たけのこ", "真珠の貝殻", "フリスビー", "ゆず", "氷の小魚",
                "波のトライデント", "桜の扇", "疾風手裏剣", "太陽の盾", "ソニックマイク", "プリズム結晶"
            },
            PowerNames = new[] { "自動", "なし", "雷撃", "炎", "氷", "地震", "影", "星", "水流", "自然", "疾風", "太陽", "音波", "結晶" },
            IdleToyNames = new[] { "なし", "おまかせ", "毛糸玉", "ネズミ", "羽", "魚ぬいぐるみ" },
            ThemeNames = new[] { "アンバー", "赤い毛糸", "ゴールド" },
            ShadingNames = new[] { "立体陰影", "フラット", "ベルベット" },
            OutlineNames = new[] { "自動", "白フチ", "細線", "なし" },
            CoatVariantNames = new[] { "オリジナル", "柄 1", "柄 2" },
            CoatVariantTags = new[] { "リンクス", "スター", "純白", "バン柄", "白ソックス", "額スター", "冬雪", "夕暮れ", "月光", "ゴールド" },
            ReactionNames = new[] { "クリック反応", "スクロール", "揺らし回転", "ドラッグ毛糸", "音量キー", "待機スピン", "飛びつき", "待機あそび", "やさしい足音" },
            Sizes = new[] { "極小", "小", "中", "大", "特大" },
            StudioActions = new[]
            {
                "顔洗い", "ふみふみ", "飛びつき", "鳴き声",
                "左パンチ", "右パンチ", "両手パンチ", "ごろりん",
                "ハッピー回転", "めまい転び", "おやすみ", "のび〜起床",
                "耳かき", "ちょうちょ追い", "おもちゃ遊び", "びっくり跳び",
                "バク宙", "ドリフト停止", "しのび足アタック", "しっぽ追い",
                "立ってバイバイ", "くしゃみ", "大あくびブルブル", "へそ天ゴロゴロ",
                "勝利ダンス", "ひょっこり覗き", "ボンゴ連打", "決めポーズ"
            },
            QuickChips = new[] { "顔洗い", "おもちゃ", "3連打", "骨格" }
        },
        // 5: Korean (ko)
        new Locale
        {
            FontFamily = "Malgun Gothic",
            TrayText = "MyCursorPet 3D · 클릭 메뉴, 더블클릭 설정창",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "실시간 3D 무대",
            StageDragHint = "드래그 · 더블클릭 초기화",
            HotkeyHint = "←/→ 캐릭터 · 1–6 탭 · Space 펀치 · B 뼈대",
            TabLook = "캐릭터",
            TabCursor = "커서",
            TabActions = "동작",
            TabSettings = "설정",
            TabTools = "도구",
            TabSupport = "후원",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (해외송금)",
            DonateCopyAll = "전체 복사",
            DonateCopied = "복사됨",
            DonateClickHint = "각 항목을 클릭하면 정확한 값이 클립보드에 복사됩니다.",
            DonateQrTitle = "VietQR (베트남 계좌)",
            DonateQrDesc = "베트남 은행 앱으로 스캔해 즉시 송금할 수 있습니다.",
            DonateCopyAcct = "계좌 복사",
            DonateSaveQr = "QR 저장…",
            DonateDirectNote = "NGUYEN DUC QUI (VietinBank) 직접 송금 · 중개 수수료 없음.",
            ToolsCapSection = "화면 캡처 · 벡터 주석 · 핀 · 공유",
            ToolsProdSection = "생산성 도구 & 프레젠테이션",
            ToolsCompSection = "스마트 동반자 & .petpack",
            ToolsHotkeyHint = "Alt + 키",
            ToolSnip = "캡처",
            ToolPin = "핀",
            ToolHistory = "캡처 기록",
            ToolGif = "GIF 녹화",
            ToolCaptureWithPet = "캡처에 펫 포함",
            ToolDropShelf = "임시 파일 바구니",
            ToolOcr = "OCR",
            ToolColor = "색상",
            ToolRuler = "눈금자",
            ToolClip = "클립",
            ToolLiveDraw = "화면 그리기",
            ToolSpotlight = "스포트라이트",
            ToolMagnifier = "돋보기",
            ToolPresHud = "키/클릭 HUD",
            ToolStickyNote = "메모",
            ToolPomodoro = "뽀모도로",
            SquadSettingLabel = "동행 펫 수",
            ToolMusicDance = "음악 리듬",
            ToolEyeRest = "20분 눈휴식",
            ToolHydration = "물 알림",
            ToolContextAware = "IDE/배터리 감지",
            ToolExportPack = ".petpack 내보내기",
            ToolImportPack = ".petpack 불러오기",
            TrayQuickSnip = "캡처",
            TrayQuickPin = "핀",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "메모",
            CoatSection = "3D 캐릭터 선택 (42)",
            RandomCoat = "랜덤",
            SizeSection = "펫 크기",
            PowerSection = "GPU 슈퍼히어로 파워",
            IdleToySection = "자리 비울 때 장난감",
            ThemeSection = "스튜디오 테마",
            ActionTabBasic = "기본 (16)",
            ActionTabAdvanced = "고급 3D (12)",
            ActionTabTriggers = "반응 설정 (9)",
            BongoOnTypeLabel = "입력에 맞춰 키보드 치기",
            BlockedByTyping = "키보드 치기를 켜면 사용 불가", BlockedByHiddenPet = "펫 숨김 중",
            LookPatternLabel = "무늬",
            LookFurLabel = "털색",
            LookMarkLabel = "무늬색",
            LookEyeLabel = "눈색",
            LookResetBtn = "초기화",
            ReactionsResetBtn = "모두 켜기",
            ShowcaseBtn = "쇼케이스",
            SafeClearanceLabel = "클릭 지점 회피",
            MarkerStyleLabel = "마커:",
            SettingsPageGeneral = "일반",
            SettingsPageLanguages = "언어",
            SettingsPageHotkeys = "단축키",
            HotkeyZoomLabel = "돋보기 배율 / 스포트라이트 크기",
            LangSearchPlaceholder = "언어 검색 (한국어, Việt, fr…)",
            LangSearchNoResult = "일치하는 언어가 없습니다",
            LangSearchClear = "필터 지우기",
            LangPickerHint = "20개 언어에서 검색 및 선택…",
            ToggleHotkeyLabel = "일시정지 / 재개",
            HotkeyRecordPrompt = "키 입력… (Esc)",
            HotkeyConflictMsg = "사용 중인 단축키입니다. Ctrl 또는 Alt가 포함된 다른 키를 선택하세요.",
            DropPackOverlay = ".petpack 파일을 놓아 가져오기",
            CursorSection = "전용 소품 & 장난감 커서",
            CursorSafeNote = "즉시 전환 · 종료 시 자동 복원",
            CursorImport = "사용자 커서 불러오기 (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "불러오기 (.ani/.gif/.png)…",
            CursorAdvancedBtn = "고급 편집 (핫스팟 / .ani / .gif)…",
            FullCursorPackLabel = "전체 Windows 커서 팩 (로딩 / 링크 / 스크롤)",
            SignatureAutoTitle = "캐릭터 전용 소품 (자동 전환)",
            SignatureAutoBadge = "자동",
            LaserTrailLabel = "레이저 잔상",
            ToyReactionLabel = "장난감 반응",
            CursorDialogTitle = "사용자 지정 커서 선택 (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "사용자 지정 커서 팩 & 핫스팟 편집기",
            CursorEditorPickBtn = "파일 선택 (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "기본 커서에서 나머지 자동 생성",
            CursorEditorClearRole = "이 항목 비우기",
            CursorEditorResetAll = "전체 초기화",
            CursorEditorHotspotAuto = "자동",
            CursorEditorHotspotHint = "왼쪽 6배 확대 화면을 클릭/드래그해 정확한 픽셀 클릭 지점을 설정하세요.",
            CursorEditorApply = "적용",
            CursorEditorCancel = "취소",
            CursorEditorAutoDesc = "자동 생성됨 (별도 파일 미지정)",
            CursorEditorErrSize = "커서 파일이 4 MB 제한을 초과했습니다.",
            CursorEditorErrDecode = "선택한 커서 또는 이미지 파일을 읽을 수 없습니다.",
            CursorRoleNames = new[] { "기본", "배경 작업", "사용 중", "링크", "텍스트", "스크롤" },
            CursorOnlyBtn = "커서만 유지",
            CursorOnlyShowBtn = "펫 표시",
            CursorOnlyToggle = "펫 숨기고 선택한 커서 유지",
            CursorOnlyNote = "펫 숨김 · 커서 활성",
            ThrowYarnBtn = "털실 공 던지기",
            PutYarnBtn = "털실 공 치우기",
            ShowBonesChip = "3D 뼈대",
            MenuOpen = "스튜디오 열기",
            MenuCharacters = "3D 캐릭터 선택",
            MenuFishCursor = "물고기 커서",
            MenuCursorOnly = "펫 숨김 (커서 유지)",
            MenuThrowYarn = "털실 공 던지기",
            MenuPutYarn = "털실 공 치우기",
            MenuPause = "전체 일시정지",
            MenuQuit = "MyCursorPet 3D 종료",
            MenuStateOn = "켜짐",
            MenuStateOff = "꺼짐",
            MenuCustomizeBtn = "설정 열기",
            VolumeSection = "효과음 음량",
            SoundToggleLabel = "효과음",
            OpacitySection = "펫 투명도",
            YarnLabel = "드래그 실타래",
            CaptureHideLabel = "캡처/녹화 숨김",
            HideTypingLabel = "타이핑 시 흐리게",
            HideFullscreenLabel = "전체화면 자동 숨김",
            ShrinkMenuLabel = "메뉴 근처 축소",
            AllowSleepLabel = "대기 시 낮잠 자기",
            AvoidTextLabel = "글자 가리지 않기",
            FindSpaceLabel = "빈 곳에 서기",
            ReactSystemLabel = "시스템 상태 반응",
            StartLoginLabel = "Windows 시작 시 실행",
            LanguageSection = "인터페이스 언어",
            Pause = "일시정지",
            Resume = "다시 시작",
            Quit = "앱 종료",
            Mute = "음소거",
            Timeout = "시작 시간 초과",
            RunningNote = "3D VSync · D3D11 GPU",
            PausedNote = "일시정지됨",
            GroupNames = new[] { "고양이 (8)", "치이카와 (8)", "마이펫 (8)", "히어로 (12)", "야생 (6)" },
            GroupShortNames = new[] { "고양이", "치이카와", "마이펫", "히어로", "야생" },
            Coats = new[]
            {
                "검은 고양이", "치즈 태비", "하얀 하트냥", "삼색 고양이", "실버 태비", "고등어 태비", "샴 고양이", "산타 고양이",
                "치이카와", "하치와레", "우사기", "모몽가", "랏코", "쿠리만주", "시사", "후루혼야",
                "스노우볼", "맥스", "듀크", "기젯", "클로이", "멜", "버디", "노먼",
                "볼트포", "엠버폭스", "프로스트번", "볼더", "더스크클로", "노바하운드",
                "붉은 여우", "레서판다", "산호 게", "골든 리트리버", "카피바라", "황제펭귄",
                "타이드귄", "블룸팬", "게일울프", "솔라리온", "펄스칩", "프리즘바라"
            },
            Cursors = new[]
            {
                "시스템 기본", "레이저 포인트", "말린 생선", "털실 공", "깃털 낚시대", "장난감 쥐", "미니 도트", "사용자 그림",
                "캐릭터 전용", "전사의 검", "헌책방 책", "분홍 복숭아", "당근", "발바닥"
            },
            PropNames = new[]
            {
                "말린 생선", "지팡이 사탕", "분홍 사스마타", "파랑 사스마타", "우사기 봉",
                "분홍 복숭아", "전사의 검", "거품 음료잔", "라멘 그릇", "헌책방 책",
                "열쇠 당근", "테니스 공", "큰 뼈다귀", "분홍 하트 베개", "로스트 치킨",
                "다람쥐 도토리", "거품기", "해바라기씨",
                "번개 볼트", "화염 오브", "얼음 결정", "지진 망치", "그림자 가면", "별 지팡이",
                "숲속 베리", "대나무 순", "진주 조개", "프리스비", "황금 유자", "은빛 생선",
                "파도 삼지창", "벚꽃 부채", "질풍 표창", "태양 방패", "소닉 마이크", "프리즘 수정"
            },
            PowerNames = new[] { "자동", "끄기", "번개", "화염", "얼음", "지진", "그림자", "별빛", "물결", "자연", "질풍", "태양", "음파", "수정" },
            IdleToyNames = new[] { "끄기", "랜덤", "털실 공", "태엽 쥐", "깃털", "물고기" },
            ThemeNames = new[] { "앰버", "레드 얀", "골든 캣" },
            ShadingNames = new[] { "입체 음영", "플랫", "벨벳" },
            OutlineNames = new[] { "자동", "스티커", "얇은선", "없음" },
            CoatVariantNames = new[] { "기본", "변형 1", "변형 2" },
            CoatVariantTags = new[] { "링스", "스타", "순백", "반 패턴", "흰 양말", "이마 별", "겨울 눈", "노을", "달빛", "골드" },
            ReactionNames = new[] { "클릭 펀치", "스크롤 굴림", "흔들기 어지럼", "드래그 실타래", "볼륨 키", "대기 회전", "덮치기/드리프트", "대기 행동", "부드러운 발소리" },
            Sizes = new[] { "아주 작게", "작게", "보통", "크게", "아주 크게" },
            StudioActions = new[]
            {
                "세수하기", "꾹꾹이", "점프 덮치기", "소리내기",
                "왼발 펀치", "오른발 펀치", "양발 펀치", "구르기",
                "신난 회전", "어질 꽈당", "낮잠 자기", "기지개 기상",
                "귀 긁기", "나비 쫓기", "장난감 놀이", "깜짝 점프",
                "백플립", "드리프트", "살금살금 덮치기", "꼬리 잡기",
                "서서 손흔들기", "재채기", "큰 하품 털기", "배 뒤집기",
                "승리 댄스", "빼꼼 엿보기", "봉고 펀치", "시그니처 포즈"
            },
            QuickChips = new[] { "세수", "장난감", "3연타", "뼈대" }
        }
    };

    public static int Count { get { return All.Length + ExtendedLocales.Length; } }

    public static Locale Get(int id)
    {
        if (id >= 0 && id < All.Length) return All[id];
        int ext = id - All.Length;
        if (ext >= 0 && ext < ExtendedLocales.Length) return ExtendedLocales[ext];
        return All[0];
    }

    public string GetCoatVariantLabel(int coatId, int variant)
    {
        if (variant <= 0) return (CoatVariantNames != null && CoatVariantNames.Length > 0) ? CoatVariantNames[0] : "Original";
        if (CoatVariantTags != null && CoatVariantTags.Length >= 10)
        {
            int v = variant == 1 ? 0 : 1;
            if (coatId == Characters.PawSiamese) return CoatVariantTags[v];
            if (coatId == Characters.PawWhite) return CoatVariantTags[2 + v];
            int grp = Characters.GroupOf(coatId);
            if (grp == 0) return CoatVariantTags[4 + v];
            if (grp == 4) return CoatVariantTags[6 + v];
            return CoatVariantTags[8 + v];
        }
        if (CoatVariantNames != null && variant < CoatVariantNames.Length)
            return CoatVariantNames[variant];
        return variant == 1 ? "Variant 1" : "Variant 2";
    }

    public static string FontFamilyOf(int id)
    {
        string ff = Get(id).FontFamily;
        return String.IsNullOrEmpty(ff) ? "Segoe UI" : ff;
    }

    static string NormalizeSearchKey(string input)
    {
        if (string.IsNullOrEmpty(input)) return "";
        string formD = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        for (int i = 0; i < formD.Length; i++)
        {
            char c = formD[i];
            if (c == '\u0111' || c == '\u0110') { sb.Append('d'); continue; }
            UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat != UnicodeCategory.NonSpacingMark)
                sb.Append(Char.ToLowerInvariant(c));
        }
        return sb.ToString().Normalize(NormalizationForm.FormC).Trim();
    }

    public static List<int> SearchLanguages(string query)
    {
        int total = Count;
        string q = NormalizeSearchKey(query);
        var result = new List<int>(total);
        if (q.Length == 0)
        {
            for (int i = 0; i < total; i++) result.Add(i);
            return result;
        }
        var scores = new List<int>(total);
        for (int i = 0; i < total; i++)
        {
            string code = NormalizeSearchKey(Codes[i]);
            string native = NormalizeSearchKey(NativeNames[i]);
            string eng = NormalizeSearchKey(EnglishNames[i]);
            string alias = NormalizeSearchKey(SearchAliases[i]);
            int score = 99;
            if (code == q || native == q || eng == q) score = 0;
            else if (code.StartsWith(q, StringComparison.Ordinal) || native.StartsWith(q, StringComparison.Ordinal) || eng.StartsWith(q, StringComparison.Ordinal)) score = 1;
            else if (native.IndexOf(q, StringComparison.Ordinal) >= 0 || eng.IndexOf(q, StringComparison.Ordinal) >= 0) score = 2;
            else if (code.IndexOf(q, StringComparison.Ordinal) >= 0 || alias.IndexOf(q, StringComparison.Ordinal) >= 0) score = 3;
            if (score < 99)
            {
                result.Add(i);
                scores.Add(score);
            }
        }
        // Stable insertion sort by rank score (keeps original ordering within same rank)
        for (int i = 1; i < result.Count; i++)
        {
            int id = result[i];
            int sc = scores[i];
            int j = i - 1;
            while (j >= 0 && scores[j] > sc)
            {
                result[j + 1] = result[j];
                scores[j + 1] = scores[j];
                j--;
            }
            result[j + 1] = id;
            scores[j + 1] = sc;
        }
        return result;
    }

    public static string LocalizeCallWord(int langId, string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "MEOW!";
        if (langId == 2) // Simplified Chinese
        {
            switch (raw)
            {
                case "MEOW!": return "喵！";
                case "WOOF!":
                case "BARK!": return "汪！";
                case "HO HO!": return "呵呵！";
                case "WAH~!": return "哇~！";
                case "NYA~!": return "喵~！";
                case "YAHA!!": return "呀哈！！";
                case "LOOK!": return "看我！";
                case "ONWARD!": return "前进！";
                case "HAAA~!": return "哈啊~！";
                case "RAMEN!": return "拉面！";
                case "READ~": return "看书~";
                case "BOSS!": return "老大！";
                case "MAX~!": return "麦克~！";
                case "MEH.": return "切。";
                case "SQUIRREL!": return "松鼠！";
                case "AAAH~": return "啊~";
                case "LOST?!": return "迷路了?!";
                case "ZAP!": return "滋啦！";
                case "FWOOSH!": return "呼哇！";
                case "BRRR!": return "好冷！";
                case "BOOM!": return "轰隆！";
                case "POOF!": return "噗！";
                case "TA-DA!": return "铛铛！";
                case "YIP!": return "嗷呜!";
                case "YUFF!": return "嘤~!";
                case "SNIP!": return "咔嚓!";
                case "ZEN~": return "佛系~";
                case "NOOT!": return "噗噗!";
                case "SPLASH!": return "哗啦！";
                case "BLOOM!": return "绽放！";
                case "WHOOSH!": return "呼啸！";
                case "ROAR!": return "咆哮！";
                case "BEAT!": return "节拍！";
                case "PRISM!": return "折射！";
            }
        }
        else if (langId == 3) // Traditional Chinese (strictly Traditional!)
        {
            switch (raw)
            {
                case "MEOW!": return "喵！";
                case "WOOF!":
                case "BARK!": return "汪！";
                case "HO HO!": return "呵呵！";
                case "WAH~!": return "哇~！";
                case "NYA~!": return "喵~！";
                case "YAHA!!": return "呀哈！！";
                case "LOOK!": return "看我！";
                case "ONWARD!": return "前進！";
                case "HAAA~!": return "哈啊~！";
                case "RAMEN!": return "拉麵！";
                case "READ~": return "看書~";
                case "BOSS!": return "老大！";
                case "MAX~!": return "麥斯~！";
                case "MEH.": return "切。";
                case "SQUIRREL!": return "松鼠！";
                case "AAAH~": return "啊~";
                case "LOST?!": return "迷路了?!";
                case "ZAP!": return "滋啦！";
                case "FWOOSH!": return "呼哇！";
                case "BRRR!": return "好冷！";
                case "BOOM!": return "轟隆！";
                case "POOF!": return "噗！";
                case "TA-DA!": return "噹噹！";
                case "YIP!": return "嗷嗚!";
                case "YUFF!": return "嚶~!";
                case "SNIP!": return "咔嚓!";
                case "ZEN~": return "佛系~";
                case "NOOT!": return "噗噗!";
                case "SPLASH!": return "嘩啦！";
                case "BLOOM!": return "綻放！";
                case "WHOOSH!": return "呼嘯！";
                case "ROAR!": return "咆哮！";
                case "BEAT!": return "節拍！";
                case "PRISM!": return "折射！";
            }
        }
        else if (langId == 4) // Japanese
        {
            switch (raw)
            {
                case "MEOW!": return "ニャー！";
                case "WOOF!":
                case "BARK!": return "ワン！";
                case "HO HO!": return "ホッホー！";
                case "WAH~!": return "ワァ〜！";
                case "NYA~!": return "ニャ〜！";
                case "YAHA!!": return "ヤハ！！";
                case "LOOK!": return "みてみて！";
                case "ONWARD!": return "前進！";
                case "HAAA~!": return "ハーッ！";
                case "RAMEN!": return "ラーメン！";
                case "READ~": return "読書〜";
                case "BOSS!": return "ボスだ！";
                case "MAX~!": return "マックス！";
                case "MEH.": return "フン。";
                case "SQUIRREL!": return "リスだ！";
                case "AAAH~": return "あぁ〜";
                case "LOST?!": return "迷子?!";
                case "ZAP!": return "ビリッ！";
                case "FWOOSH!": return "ゴォー！";
                case "BRRR!": return "ブルッ！";
                case "BOOM!": return "ドーン！";
                case "POOF!": return "ドロン！";
                case "TA-DA!": return "ジャーン！";
                case "YIP!": return "コン!";
                case "YUFF!": return "キュッ!";
                case "SNIP!": return "チョキ!";
                case "ZEN~": return "まったり〜";
                case "NOOT!": return "クワッ!";
                case "SPLASH!": return "ザブーン！";
                case "BLOOM!": return "ひらり！";
                case "WHOOSH!": return "ビューッ！";
                case "ROAR!": return "ガオー！";
                case "BEAT!": return "ビート！";
                case "PRISM!": return "キラッ！";
            }
        }
        else if (langId == 5) // Korean
        {
            switch (raw)
            {
                case "MEOW!": return "야옹!";
                case "WOOF!":
                case "BARK!": return "멍멍!";
                case "HO HO!": return "호호!";
                case "WAH~!": return "와~!";
                case "NYA~!": return "냐~!";
                case "YAHA!!": return "야하!!";
                case "LOOK!": return "나 좀 봐!";
                case "ONWARD!": return "전진!";
                case "HAAA~!": return "크으~!";
                case "RAMEN!": return "라멘!";
                case "READ~": return "독서~";
                case "BOSS!": return "보스!";
                case "MAX~!": return "맥스~!";
                case "MEH.": return "흥.";
                case "SQUIRREL!": return "다람쥐!";
                case "AAAH~": return "아~";
                case "LOST?!": return "길 잃음?!";
                case "ZAP!": return "찌릿!";
                case "FWOOSH!": return "화르륵!";
                case "BRRR!": return "오들!";
                case "BOOM!": return "콰광!";
                case "POOF!": return "펑!";
                case "TA-DA!": return "짜잔!";
                case "YIP!": return "콩!";
                case "YUFF!": return "뀨~!";
                case "SNIP!": return "싹둑!";
                case "ZEN~": return "평온~";
                case "NOOT!": return "뿟!";
                case "SPLASH!": return "첨벙!";
                case "BLOOM!": return "활짝!";
                case "WHOOSH!": return "휘잉!";
                case "ROAR!": return "어흥!";
                case "BEAT!": return "비트!";
                case "PRISM!": return "반짝!";
            }
        }
        else if (langId == 0) // Vietnamese
        {
            switch (raw)
            {
                case "MEOW!": return "MEO!";
                case "WOOF!":
                case "BARK!": return "GÂU!";
                case "HO HO!": return "HÔ HÔ!";
                case "WAH~!": return "OA~!";
                case "NYA~!": return "MEO~!";
                case "YAHA!!": return "YAHA!!";
                case "LOOK!": return "NHÌN NÈ!";
                case "ONWARD!": return "TIẾN LÊN!";
                case "HAAA~!": return "KHÀÀ~!";
                case "RAMEN!": return "RAMEN!";
                case "READ~": return "ĐỌC NÀO~";
                case "BOSS!": return "ĐẠI CA!";
                case "MAX~!": return "MAX~!";
                case "MEH.": return "KỆ ĐI.";
                case "SQUIRREL!": return "SÓC KÌA!";
                case "AAAH~": return "ÁÀ~";
                case "LOST?!": return "LẠC RỒI?!";
                case "ZAP!": return "XOẸT!";
                case "FWOOSH!": return "VÙÙ!";
                case "BRRR!": return "LẠNH QUÁ!";
                case "BOOM!": return "BÙM!";
                case "POOF!": return "VỤT!";
                case "TA-DA!": return "TÈN TEN!";
                case "YIP!": return "ÁU!";
                case "YUFF!": return "KHÈ~!";
                case "SNIP!": return "CẠP!";
                case "ZEN~": return "CHILL~";
                case "NOOT!": return "NÚT!";
                case "SPLASH!": return "TŨM!";
                case "BLOOM!": return "NỞ RỘ!";
                case "WHOOSH!": return "VÙ VÙ!";
                case "ROAR!": return "GẦM!";
                case "BEAT!": return "LÊN NHẠC!";
                case "PRISM!": return "LẤP LÁNH!";
            }
        }
        else if (langId >= All.Length)
        {
            return LocalizeExtendedCallWord(langId, raw);
        }
        return raw;
    }

    public static int Detect()
    {
        CultureInfo ui = CultureInfo.CurrentUICulture;
        string name = ui.Name;
        string two = ui.TwoLetterISOLanguageName;
        if (String.Equals(two, "vi", StringComparison.OrdinalIgnoreCase)) return 0;
        if (String.Equals(two, "en", StringComparison.OrdinalIgnoreCase)) return 1;
        if (String.Equals(two, "zh", StringComparison.OrdinalIgnoreCase))
        {
            if (name.IndexOf("Hant", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("TW", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("HK", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("MO", StringComparison.OrdinalIgnoreCase) >= 0)
                return 3;
            return 2;
        }
        if (String.Equals(two, "ja", StringComparison.OrdinalIgnoreCase)) return 4;
        if (String.Equals(two, "ko", StringComparison.OrdinalIgnoreCase)) return 5;
        if (String.Equals(two, "es", StringComparison.OrdinalIgnoreCase)) return 6;
        if (String.Equals(two, "fr", StringComparison.OrdinalIgnoreCase)) return 7;
        if (String.Equals(two, "de", StringComparison.OrdinalIgnoreCase)) return 8;
        if (String.Equals(two, "pt", StringComparison.OrdinalIgnoreCase)) return 9;
        if (String.Equals(two, "ru", StringComparison.OrdinalIgnoreCase)) return 10;
        if (String.Equals(two, "id", StringComparison.OrdinalIgnoreCase)) return 11;
        if (String.Equals(two, "th", StringComparison.OrdinalIgnoreCase)) return 12;
        if (String.Equals(two, "it", StringComparison.OrdinalIgnoreCase)) return 13;
        if (String.Equals(two, "tr", StringComparison.OrdinalIgnoreCase)) return 14;
        if (String.Equals(two, "pl", StringComparison.OrdinalIgnoreCase)) return 15;
        if (String.Equals(two, "nl", StringComparison.OrdinalIgnoreCase)) return 16;
        if (String.Equals(two, "uk", StringComparison.OrdinalIgnoreCase)) return 17;
        if (String.Equals(two, "ms", StringComparison.OrdinalIgnoreCase)) return 18;
        if (String.Equals(two, "hi", StringComparison.OrdinalIgnoreCase)) return 19;
        return 0;
    }

    public static void VerifyAll(int coatCount, int actionCount, int sizeCount)
    {
        if (Count != 20 || NativeNames.Length != Count || EnglishNames.Length != Count || Codes.Length != Count || SearchAliases.Length != Count)
            throw new InvalidOperationException("Locale metadata count mismatch (expected 20, got " + Count + ")");
        if (SearchLanguages("viet").IndexOf(0) < 0 || SearchLanguages("日本語").IndexOf(4) < 0 || SearchLanguages("de").IndexOf(8) < 0 || SearchLanguages("germany").IndexOf(8) < 0 || SearchLanguages("china").IndexOf(2) < 0 || SearchLanguages("taiwan").IndexOf(3) < 0 || SearchLanguages("hindi").IndexOf(19) < 0)
            throw new InvalidOperationException("Locale.SearchLanguages self-test failed");
        int propCount = Characters.PropCount;
        for (int i = 0; i < Count; i++)
        {
            Locale loc = Get(i);
            if (String.IsNullOrEmpty(loc.TrayText) || loc.TrayText.Length > 63)
                throw new InvalidOperationException("Invalid tray text for locale " + i + " (len=" + (loc.TrayText == null ? 0 : loc.TrayText.Length) + ")");
            if (loc.GroupNames == null || loc.GroupNames.Length != 5 || loc.GroupNames.Length != Characters.GroupTotal)
                throw new InvalidOperationException("Group label mismatch for locale " + i);
            if (loc.GroupShortNames == null || loc.GroupShortNames.Length != 5 || loc.GroupShortNames.Length != Characters.GroupTotal)
                throw new InvalidOperationException("GroupShortNames mismatch for locale " + i);
            if (loc.Coats == null || loc.Coats.Length != coatCount || loc.Coats.Length != 42)
                throw new InvalidOperationException("Coat label mismatch for locale " + i);
            if (loc.Cursors == null || loc.Cursors.Length != CursorToys.Count || loc.Cursors.Length != 14)
                throw new InvalidOperationException("Cursor label mismatch for locale " + i);
            if (loc.PropNames == null || loc.PropNames.Length != propCount || loc.PropNames.Length != 36)
                throw new InvalidOperationException("PropNames mismatch for locale " + i);
            if (loc.PowerNames == null || loc.PowerNames.Length != Characters.PowerOverrideCount || loc.PowerNames.Length != 14)
                throw new InvalidOperationException("PowerNames mismatch for locale " + i);
            if (loc.IdleToyNames == null || loc.IdleToyNames.Length != IdleToys.Count)
                throw new InvalidOperationException("IdleToyNames mismatch for locale " + i);
            if (loc.ThemeNames == null || loc.ThemeNames.Length != 3)
                throw new InvalidOperationException("ThemeNames mismatch for locale " + i);
            if (loc.ShadingNames == null || loc.ShadingNames.Length != 3)
                throw new InvalidOperationException("ShadingNames mismatch for locale " + i);
            if (loc.OutlineNames == null || loc.OutlineNames.Length != 4)
                throw new InvalidOperationException("OutlineNames mismatch for locale " + i);
            if (loc.CoatVariantNames == null || loc.CoatVariantNames.Length != Characters.CoatVariantCount)
                throw new InvalidOperationException("CoatVariantNames mismatch for locale " + i);
            if (loc.CoatVariantTags == null || loc.CoatVariantTags.Length != 10)
                throw new InvalidOperationException("CoatVariantTags mismatch for locale " + i);
            if (loc.ReactionNames == null || loc.ReactionNames.Length != 9)
                throw new InvalidOperationException("ReactionNames mismatch for locale " + i);
            if (String.IsNullOrEmpty(loc.ActionTabTriggers) || loc.ActionTabTriggers.IndexOf('9') < 0 || loc.ActionTabTriggers.IndexOf('8') >= 0)
                throw new InvalidOperationException("ActionTabTriggers must indicate (9) for locale " + i + ": " + loc.ActionTabTriggers);
            if (loc.StudioActions == null || loc.StudioActions.Length != actionCount)
                throw new InvalidOperationException("Studio action mismatch for locale " + i);
            if (loc.QuickChips == null || loc.QuickChips.Length != 4)
                throw new InvalidOperationException("QuickChips mismatch for locale " + i);
            if (loc.Sizes == null || loc.Sizes.Length != sizeCount)
                throw new InvalidOperationException("Size label mismatch for locale " + i);
            if (String.IsNullOrEmpty(loc.SoundToggleLabel))
                throw new InvalidOperationException("Missing SoundToggleLabel for locale " + i);
            if (String.IsNullOrEmpty(loc.HotkeyHint) || loc.HotkeyHint.Contains("1–4") || loc.HotkeyHint.Contains("1–5"))
                throw new InvalidOperationException("Outdated HotkeyHint (expected 1-6) for locale " + i);
            string[][] nonEmptyArrays =
            {
                loc.GroupNames, loc.GroupShortNames, loc.Coats, loc.Cursors, loc.PropNames, loc.PowerNames,
                loc.ShadingNames, loc.OutlineNames, loc.CoatVariantNames, loc.CoatVariantTags, loc.ReactionNames
            };
            for (int ai = 0; ai < nonEmptyArrays.Length; ai++)
                for (int aj = 0; aj < nonEmptyArrays[ai].Length; aj++)
                    if (String.IsNullOrEmpty(nonEmptyArrays[ai][aj]))
                        throw new InvalidOperationException("Empty string in locale array #" + ai + "[" + aj + "] for locale " + i);
            string[] stageFields =
            {
                loc.TabTools, loc.ToolsCapSection, loc.ToolsProdSection, loc.ToolsCompSection, loc.ToolsHotkeyHint,
                loc.ToolSnip, loc.ToolPin, loc.ToolHistory, loc.ToolGif, loc.ToolCaptureWithPet, loc.ToolDropShelf,
                loc.ToolOcr, loc.ToolColor, loc.ToolRuler, loc.ToolClip, loc.ToolLiveDraw, loc.ToolSpotlight, loc.ToolMagnifier, loc.ToolPresHud,
                loc.ToolStickyNote, loc.ToolPomodoro, loc.SquadSettingLabel, loc.ToolMusicDance, loc.ToolEyeRest, loc.ToolHydration, loc.ToolContextAware,
                loc.ToolExportPack, loc.ToolImportPack,
                loc.TrayQuickSnip, loc.TrayQuickPin, loc.TrayQuickOcr, loc.TrayQuickNote,
                loc.CursorImportShort, loc.CursorAdvancedBtn, loc.FullCursorPackLabel,
                loc.CursorEditorTitle, loc.CursorEditorPickBtn, loc.CursorEditorAutoFill,
                loc.CursorEditorClearRole, loc.CursorEditorResetAll, loc.CursorEditorHotspotAuto,
                loc.CursorEditorHotspotHint, loc.CursorEditorApply, loc.CursorEditorCancel,
                loc.CursorEditorAutoDesc, loc.CursorEditorErrSize, loc.CursorEditorErrDecode,
                loc.ActionTabBasic, loc.ActionTabAdvanced, loc.ActionTabTriggers, loc.BongoOnTypeLabel, loc.BlockedByTyping, loc.BlockedByHiddenPet,
                loc.LookPatternLabel, loc.LookFurLabel, loc.LookMarkLabel, loc.LookEyeLabel, loc.LookResetBtn, loc.ReactionsResetBtn, loc.ShowcaseBtn,
                loc.SafeClearanceLabel, loc.MarkerStyleLabel, loc.ToggleHotkeyLabel, loc.HotkeyRecordPrompt,
                loc.HotkeyConflictMsg, loc.DropPackOverlay, loc.SettingsPageGeneral, loc.SettingsPageLanguages, loc.SettingsPageHotkeys, loc.HotkeyZoomLabel,
                loc.LangSearchPlaceholder, loc.LangSearchNoResult, loc.LangSearchClear, loc.LangPickerHint,
                loc.TabSupport, loc.DonatePageWise, loc.DonatePageSwift, loc.DonateCopyAll, loc.DonateCopied,
                loc.DonateClickHint, loc.DonateQrTitle, loc.DonateQrDesc, loc.DonateCopyAcct, loc.DonateSaveQr, loc.DonateDirectNote
            };
            for (int sf = 0; sf < stageFields.Length; sf++)
                if (String.IsNullOrEmpty(stageFields[sf]))
                    throw new InvalidOperationException("Missing localization field #" + sf + " for locale " + i);
            if (loc.CursorRoleNames == null || loc.CursorRoleNames.Length != CustomCursorSuite.RoleCount)
                throw new InvalidOperationException("CursorRoleNames mismatch for locale " + i);
            string[] wildBubbles = { "YIP!", "YUFF!", "SNIP!", "ZEN~", "NOOT!", "SPLASH!", "BLOOM!", "WHOOSH!", "ROAR!", "BEAT!", "PRISM!" };
            for (int wb = 0; wb < wildBubbles.Length; wb++)
                if (String.IsNullOrEmpty(LocalizeCallWord(i, wildBubbles[wb])))
                    throw new InvalidOperationException("Missing call bubble '" + wildBubbles[wb] + "' for locale " + i);
        }
        // Strict Traditional Chinese check on zh-TW (locale 3): zero Simplified-only chars
        Locale tw = All[3];
        string simplifiedForbidden = "红猫盘壳银绒动边细线无还触发开关击滚轮摇键转飞与闲启环让处标记样冲汇浆笋贝鹅呜嘤请组鱼风阳狮辉樱剑圣麦棱镜哗绽啸节";
        string[] twCheck =
        {
            tw.CoatSection, tw.GroupNames[3], tw.GroupNames[4], tw.GroupShortNames[3], tw.GroupShortNames[4],
            tw.Coats[30], tw.Coats[31], tw.Coats[32], tw.Coats[33], tw.Coats[34], tw.Coats[35],
            tw.Coats[36], tw.Coats[37], tw.Coats[38], tw.Coats[39], tw.Coats[40], tw.Coats[41],
            tw.PropNames[24], tw.PropNames[25], tw.PropNames[26], tw.PropNames[27], tw.PropNames[28], tw.PropNames[29],
            tw.PropNames[30], tw.PropNames[31], tw.PropNames[32], tw.PropNames[33], tw.PropNames[34], tw.PropNames[35],
            tw.PowerNames[0], tw.PowerNames[1], tw.PowerNames[2], tw.PowerNames[3], tw.PowerNames[4], tw.PowerNames[5], tw.PowerNames[6],
            tw.PowerNames[7], tw.PowerNames[8], tw.PowerNames[9], tw.PowerNames[10], tw.PowerNames[11], tw.PowerNames[12], tw.PowerNames[13],
            tw.Cursors[13], tw.ActionTabTriggers, tw.LookPatternLabel, tw.LookFurLabel, tw.LookMarkLabel, tw.LookEyeLabel, tw.LookResetBtn,
            tw.SquadSettingLabel, tw.ToolsCompSection,
            tw.ReactionsResetBtn, tw.ShowcaseBtn, tw.SafeClearanceLabel, tw.MarkerStyleLabel,
            tw.ToggleHotkeyLabel, tw.HotkeyRecordPrompt, tw.HotkeyConflictMsg, tw.DropPackOverlay, tw.SettingsPageGeneral, tw.SettingsPageLanguages, tw.SettingsPageHotkeys, tw.HotkeyZoomLabel,
            tw.LangSearchPlaceholder, tw.LangSearchNoResult, tw.LangSearchClear, tw.LangPickerHint,
            tw.TabSupport, tw.DonatePageWise, tw.DonatePageSwift, tw.DonateCopyAll, tw.DonateCopied,
            tw.DonateClickHint, tw.DonateQrTitle, tw.DonateQrDesc, tw.DonateCopyAcct, tw.DonateSaveQr, tw.DonateDirectNote,
            tw.ShadingNames[0], tw.ShadingNames[1], tw.ShadingNames[2],
            tw.OutlineNames[0], tw.OutlineNames[1], tw.OutlineNames[2], tw.OutlineNames[3],
            tw.CoatVariantNames[0], tw.CoatVariantNames[1], tw.CoatVariantNames[2],
            tw.CoatVariantTags[0], tw.CoatVariantTags[1], tw.CoatVariantTags[2], tw.CoatVariantTags[3], tw.CoatVariantTags[4],
            tw.CoatVariantTags[5], tw.CoatVariantTags[6], tw.CoatVariantTags[7], tw.CoatVariantTags[8], tw.CoatVariantTags[9],
            tw.ReactionNames[0], tw.ReactionNames[1], tw.ReactionNames[2], tw.ReactionNames[3],
            tw.ReactionNames[4], tw.ReactionNames[5], tw.ReactionNames[6], tw.ReactionNames[7], tw.ReactionNames[8],
            LocalizeCallWord(3, "YIP!"), LocalizeCallWord(3, "YUFF!"), LocalizeCallWord(3, "SNIP!"),
            LocalizeCallWord(3, "ZEN~"), LocalizeCallWord(3, "NOOT!"),
            LocalizeCallWord(3, "SPLASH!"), LocalizeCallWord(3, "BLOOM!"), LocalizeCallWord(3, "WHOOSH!"),
            LocalizeCallWord(3, "ROAR!"), LocalizeCallWord(3, "BEAT!"), LocalizeCallWord(3, "PRISM!")
        };
        for (int ti = 0; ti < twCheck.Length; ti++)
            for (int ci = 0; ci < twCheck[ti].Length; ci++)
                if (simplifiedForbidden.IndexOf(twCheck[ti][ci]) >= 0)
                    throw new InvalidOperationException("Simplified char '" + twCheck[ti][ci] + "' leaked into zh-TW string: " + twCheck[ti]);
    }
}
