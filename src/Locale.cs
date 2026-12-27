using System;
using System.Globalization;

sealed class Locale
{
    public static readonly string[] NativeNames = { "Tiếng Việt", "English", "简体中文", "繁體中文", "日本語", "한국어" };

    public string FontFamily;
    public string TrayText;
    public string StudioTitle, StageTitle, StageDragHint, HotkeyHint;
    public string TabLook, TabCursor, TabActions, TabSettings, TabTools;
    public string ToolsCapSection, ToolsProdSection, ToolsCompSection, ToolsHotkeyHint;
    public string ToolSnip, ToolPin, ToolHistory, ToolGif, ToolCaptureWithPet, ToolDropShelf;
    public string ToolOcr, ToolColor, ToolRuler, ToolClip, ToolLiveDraw, ToolSpotlight, ToolMagnifier, ToolPresHud;
    public string ToolStickyNote, ToolPomodoro, ToolSquadLabel, ToolMusicDance, ToolEyeRest, ToolHydration, ToolContextAware, ToolExportPack, ToolImportPack;
    public string TrayQuickSnip, TrayQuickPin, TrayQuickOcr, TrayQuickNote;
    public string CoatSection, RandomCoat, SizeSection, VolumeSection, SoundToggleLabel, OpacitySection, LanguageSection;
    public string PowerSection, IdleToySection, ThemeSection;
    public string YarnLabel, CaptureHideLabel, HideTypingLabel, HideFullscreenLabel, ShrinkMenuLabel, AllowSleepLabel, ReactSystemLabel, StartLoginLabel;
    public string CursorSection, CursorSafeNote, CursorImport, LaserTrailLabel, ToyReactionLabel, CursorDialogTitle;
    public string SignatureAutoTitle, SignatureAutoBadge;
    public string CursorOnlyBtn, CursorOnlyShowBtn, CursorOnlyToggle, CursorOnlyNote;
    public string ThrowYarnBtn, PutYarnBtn, ShowBonesChip;
    public string MenuOpen, MenuCharacters, MenuFishCursor, MenuCursorOnly, MenuThrowYarn, MenuPutYarn, MenuPause, MenuQuit;
    public string MenuStateOn, MenuStateOff, MenuCustomizeBtn;
    public string Pause, Resume, Quit, Mute, Timeout, RunningNote, PausedNote;
    public string[] GroupNames, GroupShortNames, Coats, Cursors, PropNames, Sizes, StudioActions, QuickChips;
    public string[] PowerNames, IdleToyNames, ThemeNames;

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
            HotkeyHint = "Alt+P bảng · Ctrl+Alt+Shift+C bật/tắt · Alt+Shift+phím công cụ · ←/→ đổi bé, 1–5 tab, Space vỗ, B xương.",
            TabLook = "Nhân vật",
            TabCursor = "Con trỏ",
            TabActions = "Hành động",
            TabSettings = "Cài đặt",
            TabTools = "Công cụ",
            ToolsCapSection = "Chụp màn hình, Vẽ Vector, Ghim & Chia sẻ",
            ToolsProdSection = "Năng suất 1 giây & Thuyết trình",
            ToolsCompSection = "Đồng hành thông minh, Đội thú & .petpack",
            ToolsHotkeyHint = "Alt+Shift + phím",
            ToolSnip = "Chụp (S)",
            ToolPin = "Ghim (T)",
            ToolHistory = "Lịch sử ảnh",
            ToolGif = "Quay GIF",
            ToolCaptureWithPet = "Chụp kèm thú cưng",
            ToolDropShelf = "Giỏ giữ file (Ôm giỏ)",
            ToolOcr = "OCR (O)",
            ToolColor = "Màu (C)",
            ToolRuler = "Thước (R)",
            ToolClip = "Clip (V)",
            ToolLiveDraw = "Vẽ sống (D)",
            ToolSpotlight = "Đèn rọi (L)",
            ToolMagnifier = "Kính lúp (M)",
            ToolPresHud = "Phím/Click HUD",
            ToolStickyNote = "Ghi chú (N)",
            ToolPomodoro = "Pomodoro",
            ToolSquadLabel = "Đội thú",
            ToolMusicDance = "Nhún theo nhạc",
            ToolEyeRest = "Nghỉ mắt 20p",
            ToolHydration = "Nhắc uống nước",
            ToolContextAware = "Ngữ cảnh (IDE/Pin)",
            ToolExportPack = "Xuất .petpack…",
            ToolImportPack = "Nhập .petpack…",
            TrayQuickSnip = "Chụp (S)",
            TrayQuickPin = "Ghim (T)",
            TrayQuickOcr = "OCR (O)",
            TrayQuickNote = "Ghi chú (N)",
            CoatSection = "Chọn nhân vật 3D (30 bé)",
            RandomCoat = "Ngẫu nhiên",
            SizeSection = "Kích thước thú cưng",
            PowerSection = "Năng lực GPU (Siêu anh hùng)",
            IdleToySection = "Đồ chơi tự chơi khi rảnh",
            ThemeSection = "Chủ đề bảng điều khiển",
            CursorSection = "Con trỏ vật phẩm & đồ chơi",
            CursorSafeNote = "Đổi ngay · Tự khôi phục khi thoát",
            CursorImport = "Chọn ảnh con trỏ tùy chỉnh (.cur / .ico / .png)…",
            SignatureAutoTitle = "Vật phẩm theo thú cưng (tự đổi)",
            SignatureAutoBadge = "Tự động",
            LaserTrailLabel = "Vệt tia laser",
            ToyReactionLabel = "Phản ứng đồ chơi",
            CursorDialogTitle = "Chọn ảnh con trỏ tùy chỉnh (.cur / .ico / .png)",
            CursorOnlyBtn = "Chỉ giữ con trỏ",
            CursorOnlyShowBtn = "Hiện thú cưng",
            CursorOnlyToggle = "Ẩn thú cưng, chỉ giữ con trỏ đang chọn",
            CursorOnlyNote = "Đang ẩn thú cưng · giữ con trỏ",
            ThrowYarnBtn = "Ném bóng len",
            PutYarnBtn = "Cất bóng len",
            ShowBonesChip = "Xương 3D",
            MenuOpen = "Mở bảng cấu hình (Alt+P)",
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
            GroupNames = new[] { "Mèo 3D (8)", "Chiikawa (8)", "Đẳng Cấp Thú Cưng (8)", "Siêu anh hùng (6)" },
            GroupShortNames = new[] { "Mèo", "Chiikawa", "ĐC Thú Cưng", "Anh hùng" },
            Coats = new[]
            {
                "Mèo Đen", "Mèo Cam", "Mèo Trắng · Tim", "Mèo Tam Thể", "Mèo Vằn Bạc", "Mèo Mướp", "Mèo Xiêm", "Mèo Noel",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball (Thỏ)", "Max (Chó Sục)", "Duke (Chó Xù)", "Gidget (Phốc Sóc)", "Chloe (Mèo Mập)", "Mel (Chó Pug)", "Buddy (Lạp Xưởng)", "Norman (Chuột Lang)",
                "Voltpaw (Sét)", "Emberfox (Lửa)", "Frostbun (Băng)", "Bouldor (Địa chấn)", "Duskclaw (Bóng tối)", "Novahound (Tinh tú)"
            },
            Cursors = new[]
            {
                "Mặc định", "Tia laser", "Con cá khô", "Cuộn len", "Lông vũ", "Chuột bông", "Chấm tròn", "Ảnh tùy chọn",
                "Theo thú cưng", "Kiếm chiến binh", "Quyển sách cũ", "Quả đào hồng", "Củ cà rốt"
            },
            PropNames = new[]
            {
                "Con cá khô", "Kẹo gậy Noel", "Gậy Sasumata hồng", "Gậy Sasumata xanh", "Trượng phép Usagi",
                "Quả đào hồng", "Kiếm chiến binh", "Cốc đồ uống bọt", "Tô mì Ramen", "Quyển sách cũ",
                "Củ cà rốt chìa khóa", "Bóng tennis Max", "Xương gặm lớn", "Gối tim hồng", "Đùi gà quay",
                "Hạt dẻ sóc", "Que đánh trứng", "Hạt hướng dương",
                "Tia sét Voltpaw", "Cầu lửa Emberfox", "Tinh thể băng", "Búa địa chấn", "Mặt nạ bóng đêm", "Đũa sao băng"
            },
            PowerNames = new[] { "Mặc định", "Tắt", "Sét", "Lửa", "Băng", "Địa chấn", "Bóng tối", "Tinh tú" },
            IdleToyNames = new[] { "Tắt", "Ngẫu nhiên", "Bóng len", "Chuột cót", "Lông vũ", "Cá bông" },
            ThemeNames = new[] { "Hổ phách", "Len đỏ", "Vàng mèo" },
            Sizes = new[] { "Cực nhỏ", "Nhỏ", "Vừa", "Lớn", "Cực lớn" },
            StudioActions = new[]
            {
                "Rửa mặt", "Nhào bột", "Nhảy vồ", "Kêu gọi",
                "Vỗ tay trái", "Vỗ tay phải", "Vỗ hai tay", "Cuộn tròn lăn",
                "Xoay vui 360°", "Chóng mặt ngã", "Ngủ trưa", "Vươn vai dậy",
                "Gãi tai", "Bắt bướm", "Chơi đồ chơi", "Giật mình"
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
            HotkeyHint = "Alt+P studio · Ctrl+Alt+Shift+C toggle · Alt+Shift+key tools · ←/→ switch pet, 1–5 tabs, Space swat, B bones.",
            TabLook = "Pets",
            TabCursor = "Cursor",
            TabActions = "Actions",
            TabSettings = "Settings",
            TabTools = "Tools",
            ToolsCapSection = "Screen Capture, Vector Draw, Pin & Share",
            ToolsProdSection = "1-Second Productivity & Presentation",
            ToolsCompSection = "Smart Companion, Multi-Pet Squad & .petpack",
            ToolsHotkeyHint = "Alt+Shift + key",
            ToolSnip = "Snip (S)",
            ToolPin = "Pin (T)",
            ToolHistory = "History",
            ToolGif = "GIF Rec",
            ToolCaptureWithPet = "Include pet in snips",
            ToolDropShelf = "Pet Drop Shelf",
            ToolOcr = "OCR (O)",
            ToolColor = "Color (C)",
            ToolRuler = "Ruler (R)",
            ToolClip = "Clip (V)",
            ToolLiveDraw = "Live Draw (D)",
            ToolSpotlight = "Spotlight (L)",
            ToolMagnifier = "Magnifier (M)",
            ToolPresHud = "Key/Click HUD",
            ToolStickyNote = "Note (N)",
            ToolPomodoro = "Pomodoro",
            ToolSquadLabel = "Squad",
            ToolMusicDance = "Music dance",
            ToolEyeRest = "20m eye rest",
            ToolHydration = "Water alert",
            ToolContextAware = "IDE/Battery AI",
            ToolExportPack = "Export .petpack…",
            ToolImportPack = "Import .petpack…",
            TrayQuickSnip = "Snip (S)",
            TrayQuickPin = "Pin (T)",
            TrayQuickOcr = "OCR (O)",
            TrayQuickNote = "Note (N)",
            CoatSection = "Choose 3D Character (30)",
            RandomCoat = "Random",
            SizeSection = "Pet Size",
            PowerSection = "GPU Superhero Powers",
            IdleToySection = "When Away, Plays With",
            ThemeSection = "Studio Design Theme",
            CursorSection = "Signature Props & Toys",
            CursorSafeNote = "Instant swap · Auto-restores",
            CursorImport = "Import Custom Cursor (.cur / .ico / .png)…",
            SignatureAutoTitle = "Follow Pet's Signature Prop",
            SignatureAutoBadge = "Auto",
            LaserTrailLabel = "Laser Trail",
            ToyReactionLabel = "Toy Reaction",
            CursorDialogTitle = "Choose Custom Cursor (.cur / .ico / .png)",
            CursorOnlyBtn = "Cursor Only",
            CursorOnlyShowBtn = "Show Pet",
            CursorOnlyToggle = "Hide pet, keep active toy cursor",
            CursorOnlyNote = "Pet hidden · toy cursor active",
            ThrowYarnBtn = "Throw Yarn Ball",
            PutYarnBtn = "Put Yarn Away",
            ShowBonesChip = "3D Bones",
            MenuOpen = "Open Studio (Alt+P)",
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
            GroupNames = new[] { "Cats (8)", "Chiikawa (8)", "Secret Life of Pets (8)", "Superheroes (6)" },
            GroupShortNames = new[] { "Cats", "Chiikawa", "SLOP", "Heroes" },
            Coats = new[]
            {
                "Black Cat", "Orange Tabby", "White · Heart", "Calico", "Silver Tabby", "Mackerel Tabby", "Siamese", "Santa Paws",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw", "Emberfox", "Frostbun", "Bouldor", "Duskclaw", "Novahound"
            },
            Cursors = new[]
            {
                "System Default", "Laser Dot", "Dried Fish", "Yarn Ball", "Feather Toy", "Toy Mouse", "Mini Dot", "Custom Image",
                "Pet Signature", "Warrior Sword", "Story Book", "Pink Peach", "Fresh Carrot"
            },
            PropNames = new[]
            {
                "Dried Fish", "Candy Cane", "Pink Sasumata", "Blue Sasumata", "Usagi Staff",
                "Pink Peach", "Warrior Sword", "Frothy Drink", "Ramen Bowl", "Story Book",
                "Key Carrot", "Tennis Ball", "Big Bone", "Pink Heart Pillow", "Roast Chicken",
                "Squirrel Acorn", "Mixer Whisk", "Sunflower Seed",
                "Lightning Bolt", "Fire Orb", "Ice Crystal", "Quake Hammer", "Shadow Mask", "Star Wand"
            },
            PowerNames = new[] { "Auto", "Off", "Bolt", "Fire", "Ice", "Quake", "Shadow", "Stars" },
            IdleToyNames = new[] { "None", "Surprise", "Yarn", "Mouse", "Feather", "Fish" },
            ThemeNames = new[] { "Warm Amber", "Red Yarn", "Golden Cat" },
            Sizes = new[] { "Tiny", "Small", "Medium", "Large", "XL" },
            StudioActions = new[]
            {
                "Wash Face", "Knead", "Pounce Leap", "Voice Call",
                "Left Swat", "Right Swat", "Both Swat", "Roll Over",
                "Happy Spin", "Dizzy Fall", "Take a Nap", "Stretch Wake",
                "Ear Scratch", "Chase Bug", "Play Toy", "Startle Hop"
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
            HotkeyHint = "Alt+P 面板 · Ctrl+Alt+Shift+C 开关 · Alt+Shift+键 工具 · ←/→ 切角色、1–5 切页、Space 拍爪、B 骨骼。",
            TabLook = "角色",
            TabCursor = "指针",
            TabActions = "动作",
            TabSettings = "设置",
            TabTools = "工具",
            ToolsCapSection = "截屏标注、贴图置顶与分享",
            ToolsProdSection = "效率小工具与演示模式",
            ToolsCompSection = "智能陪伴、多宠小队与 .petpack",
            ToolsHotkeyHint = "Alt+Shift + 键",
            ToolSnip = "截屏 (S)",
            ToolPin = "贴图 (T)",
            ToolHistory = "截图历史",
            ToolGif = "录 GIF",
            ToolCaptureWithPet = "截屏包含宠物",
            ToolDropShelf = "宠物暂存篮",
            ToolOcr = "OCR (O)",
            ToolColor = "取色 (C)",
            ToolRuler = "标尺 (R)",
            ToolClip = "剪贴板 (V)",
            ToolLiveDraw = "屏幕画笔 (D)",
            ToolSpotlight = "聚光灯 (L)",
            ToolMagnifier = "放大镜 (M)",
            ToolPresHud = "按键/点击显示",
            ToolStickyNote = "便签 (N)",
            ToolPomodoro = "番茄钟",
            ToolSquadLabel = "宠物数",
            ToolMusicDance = "随音乐律动",
            ToolEyeRest = "20分护眼",
            ToolHydration = "喝水提醒",
            ToolContextAware = "IDE/电量感知",
            ToolExportPack = "导出 .petpack…",
            ToolImportPack = "导入 .petpack…",
            TrayQuickSnip = "截屏 (S)",
            TrayQuickPin = "贴图 (T)",
            TrayQuickOcr = "OCR (O)",
            TrayQuickNote = "便签 (N)",
            CoatSection = "选择 3D 角色 (30)",
            RandomCoat = "随机",
            SizeSection = "宠物体型",
            PowerSection = "GPU 超能力特效",
            IdleToySection = "空闲自动玩具",
            ThemeSection = "面板主题配色",
            CursorSection = "专属道具与逗宠指针",
            CursorSafeNote = "即时切换 · 退出自动恢复",
            CursorImport = "导入自定义指针 (.cur / .ico / .png)…",
            SignatureAutoTitle = "跟随角色专属道具（自动切换）",
            SignatureAutoBadge = "自动",
            LaserTrailLabel = "激光尾迹",
            ToyReactionLabel = "玩具联动",
            CursorDialogTitle = "选择自定义鼠标指针 (.cur / .ico / .png)",
            CursorOnlyBtn = "仅留指针",
            CursorOnlyShowBtn = "显示宠物",
            CursorOnlyToggle = "隐藏宠物，仅保留当前指针",
            CursorOnlyNote = "已隐藏宠物 · 保留指针",
            ThrowYarnBtn = "抛出毛线球",
            PutYarnBtn = "收起毛线球",
            ShowBonesChip = "3D骨骼",
            MenuOpen = "打开面板 (Alt+P)",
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
            GroupNames = new[] { "猫咪 (8)", "吉伊卡哇 (8)", "爱宠大机密 (8)", "超级英雄 (6)" },
            GroupShortNames = new[] { "猫咪", "吉伊", "爱宠", "英雄" },
            Coats = new[]
            {
                "黑猫", "橘猫", "白猫 · 爱心", "三花猫", "银虎斑", "狸花猫", "暹罗猫", "圣诞黑猫",
                "吉伊卡哇", "小八", "乌萨奇", "飞鼠莫莫", "海獭师傅", "栗子馒头", "风狮狮萨", "古本屋",
                "小白兔", "麦克", "杜老大", "啾啾", "冰冰", "小莫", "巴迪", "诺曼",
                "闪电爪", "烈焰狐", "冰霜兔", "震地熊", "暗影猫", "星辰犬"
            },
            Cursors = new[]
            {
                "系统默认", "激光红点", "小鱼干", "毛线球", "逗猫羽毛", "小老鼠", "极简圆点", "自定义图",
                "角色专属", "讨伐宝剑", "古本旧书", "粉嫩桃子", "胡萝卜"
            },
            PropNames = new[]
            {
                "小鱼干", "圣诞拐杖糖", "粉色讨伐棒", "蓝色讨伐棒", "乌萨奇讨伐棍",
                "粉嫩桃子", "讨伐宝剑", "泡沫饮品杯", "郎拉面碗", "古本旧书",
                "钥匙胡萝卜", "网球", "大骨头", "粉色爱心枕", "香烤鸡腿",
                "松鼠橡果", "打蛋器", "瓜子",
                "闪电之矢", "烈焰火球", "冰晶雪花", "震地战锤", "暗影面具", "星辰魔杖"
            },
            PowerNames = new[] { "默认", "关闭", "闪电", "火焰", "寒冰", "地震", "暗影", "星辰" },
            IdleToyNames = new[] { "关闭", "随机", "毛线球", "发条鼠", "逗猫羽", "鱼玩偶" },
            ThemeNames = new[] { "暖琥珀", "红毛线", "金猫爪" },
            Sizes = new[] { "极小", "小号", "中号", "大号", "特大" },
            StudioActions = new[]
            {
                "洗脸", "踩奶", "飞扑跳跃", "叫一声",
                "左爪拍击", "右爪拍击", "双爪拍击", "团身翻滚",
                "开心转圈", "转晕跌倒", "睡觉打盹", "伸懒腰醒来",
                "后脚挠耳", "追拍蝴蝶", "玩耍玩具", "受惊跳起"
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
            HotkeyHint = "Alt+P 面板 · Ctrl+Alt+Shift+C 開關 · Alt+Shift+鍵 工具 · ←/→ 切角色、1–5 切頁、Space 拍爪、B 骨骼。",
            TabLook = "角色",
            TabCursor = "指標",
            TabActions = "動作",
            TabSettings = "設定",
            TabTools = "工具",
            ToolsCapSection = "截圖標註、釘選貼圖與分享",
            ToolsProdSection = "效率工具與簡報模式",
            ToolsCompSection = "智慧陪伴、多寵小隊與 .petpack",
            ToolsHotkeyHint = "Alt+Shift + 鍵",
            ToolSnip = "截圖 (S)",
            ToolPin = "釘選 (T)",
            ToolHistory = "截圖紀錄",
            ToolGif = "錄 GIF",
            ToolCaptureWithPet = "截圖包含寵物",
            ToolDropShelf = "寵物暫存籃",
            ToolOcr = "OCR (O)",
            ToolColor = "取色 (C)",
            ToolRuler = "尺規 (R)",
            ToolClip = "剪貼簿 (V)",
            ToolLiveDraw = "螢幕畫筆 (D)",
            ToolSpotlight = "聚光燈 (L)",
            ToolMagnifier = "放大鏡 (M)",
            ToolPresHud = "按鍵/點擊顯示",
            ToolStickyNote = "便籤 (N)",
            ToolPomodoro = "番茄鐘",
            ToolSquadLabel = "寵物數",
            ToolMusicDance = "隨音樂律動",
            ToolEyeRest = "20分護眼",
            ToolHydration = "喝水提醒",
            ToolContextAware = "IDE/電量感知",
            ToolExportPack = "匯出 .petpack…",
            ToolImportPack = "匯入 .petpack…",
            TrayQuickSnip = "截圖 (S)",
            TrayQuickPin = "釘選 (T)",
            TrayQuickOcr = "OCR (O)",
            TrayQuickNote = "便籤 (N)",
            CoatSection = "選擇 3D 角色 (30)",
            RandomCoat = "隨機",
            SizeSection = "寵物體型",
            PowerSection = "GPU 超能力特效",
            IdleToySection = "閒置自動玩具",
            ThemeSection = "面板主題配色",
            CursorSection = "專屬道具與逗寵指標",
            CursorSafeNote = "即時切換 · 退出自動還原",
            CursorImport = "匯入自訂指標 (.cur / .ico / .png)…",
            SignatureAutoTitle = "跟隨角色專屬道具（自動切換）",
            SignatureAutoBadge = "自動",
            LaserTrailLabel = "雷射尾跡",
            ToyReactionLabel = "玩具聯動",
            CursorDialogTitle = "選擇自訂滑鼠指標 (.cur / .ico / .png)",
            CursorOnlyBtn = "僅留指標",
            CursorOnlyShowBtn = "顯示寵物",
            CursorOnlyToggle = "隱藏寵物，僅保留目前指標",
            CursorOnlyNote = "已隱藏寵物 · 保留指標",
            ThrowYarnBtn = "拋出毛線球",
            PutYarnBtn = "收起毛線球",
            ShowBonesChip = "3D骨骼",
            MenuOpen = "開啟面板 (Alt+P)",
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
            GroupNames = new[] { "貓咪 (8)", "吉伊卡哇 (8)", "寵物當家 (8)", "超級英雄 (6)" },
            GroupShortNames = new[] { "貓咪", "吉伊", "寵物", "英雄" },
            Coats = new[]
            {
                "黑貓", "橘貓", "白貓 · 愛心", "三花貓", "銀虎斑", "狸花貓", "暹羅貓", "聖誕黑貓",
                "吉伊卡哇", "小八", "烏薩奇", "飛鼠莫莫", "海獺師傅", "栗子饅頭", "風獅獅薩", "古本屋",
                "雪球兔", "麥斯", "公爵", "小潔", "克蘿伊", "小莫", "巴弟", "諾曼",
                "閃電爪", "烈焰狐", "冰霜兔", "震地熊", "暗影貓", "星辰犬"
            },
            Cursors = new[]
            {
                "系統預設", "雷射紅點", "小魚乾", "毛線球", "逗貓羽毛", "小老鼠", "極簡圓點", "自訂圖片",
                "角色專屬", "討伐寶劍", "古本舊書", "粉嫩桃子", "胡蘿蔔"
            },
            PropNames = new[]
            {
                "小魚乾", "聖誕枴杖糖", "粉色討伐棒", "藍色討伐棒", "烏薩奇討伐棍",
                "粉嫩桃子", "討伐寶劍", "泡沫飲品杯", "郎拉麵碗", "古本舊書",
                "鑰匙胡蘿蔔", "網球", "大骨頭", "粉色愛心枕", "香烤雞腿",
                "松鼠橡果", "打蛋器", "葵花籽",
                "閃電之矢", "烈焰火球", "冰晶雪花", "震地戰錘", "暗影面具", "星辰魔杖"
            },
            PowerNames = new[] { "預設", "關閉", "閃電", "火焰", "寒冰", "地震", "暗影", "星辰" },
            IdleToyNames = new[] { "關閉", "隨機", "毛線球", "發條鼠", "逗貓羽", "魚玩偶" },
            ThemeNames = new[] { "暖琥珀", "紅毛線", "金貓爪" },
            Sizes = new[] { "極小", "小號", "中號", "大號", "特大" },
            StudioActions = new[]
            {
                "洗臉", "踩奶", "飛撲跳躍", "叫一聲",
                "左爪拍擊", "右爪拍擊", "雙爪拍擊", "團身翻滾",
                "開心轉圈", "轉暈跌倒", "睡覺打盹", "伸懶腰醒來",
                "後腳搔耳", "追拍蝴蝶", "玩耍玩具", "受驚跳起"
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
            HotkeyHint = "Alt+P 設定 · Ctrl+Alt+Shift+C 切替 · Alt+Shift+キー 機能 · ←/→キャラ、1–5タブ、Spaceパンチ、B骨格。",
            TabLook = "キャラ",
            TabCursor = "ポインタ",
            TabActions = "アクション",
            TabSettings = "設定",
            TabTools = "ツール",
            ToolsCapSection = "スクショ編集・ピン留め・共有",
            ToolsProdSection = "作業効率化＆プレゼン機能",
            ToolsCompSection = "スマート相棒・複数ペット・.petpack",
            ToolsHotkeyHint = "Alt+Shift + キー",
            ToolSnip = "撮影 (S)",
            ToolPin = "ピン (T)",
            ToolHistory = "撮影履歴",
            ToolGif = "GIF録画",
            ToolCaptureWithPet = "ペットも一緒に撮影",
            ToolDropShelf = "一時ファイル棚",
            ToolOcr = "OCR (O)",
            ToolColor = "スポイト (C)",
            ToolRuler = "定規 (R)",
            ToolClip = "クリップ (V)",
            ToolLiveDraw = "画面描画 (D)",
            ToolSpotlight = "ライト (L)",
            ToolMagnifier = "ルーペ (M)",
            ToolPresHud = "キー/クリック",
            ToolStickyNote = "付箋 (N)",
            ToolPomodoro = "ポモドーロ",
            ToolSquadLabel = "匹数",
            ToolMusicDance = "音楽リズム",
            ToolEyeRest = "20分目休憩",
            ToolHydration = "水分リマインド",
            ToolContextAware = "IDE/電池反応",
            ToolExportPack = ".petpack書出…",
            ToolImportPack = ".petpack読込…",
            TrayQuickSnip = "撮影 (S)",
            TrayQuickPin = "ピン (T)",
            TrayQuickOcr = "OCR (O)",
            TrayQuickNote = "付箋 (N)",
            CoatSection = "3D キャラを選ぶ (30)",
            RandomCoat = "ランダム",
            SizeSection = "サイズ",
            PowerSection = "GPU スーパーパワー",
            IdleToySection = "放置中のおもちゃ",
            ThemeSection = "パネルテーマ",
            CursorSection = "専用アイテム・ポインタ",
            CursorSafeNote = "即時切替 · 終了時自動復元",
            CursorImport = "カスタム画像を選択 (.cur / .ico / .png)…",
            SignatureAutoTitle = "キャラの持ち物に連動（自動切替）",
            SignatureAutoBadge = "自動",
            LaserTrailLabel = "レーザー軌跡",
            ToyReactionLabel = "おもちゃ連動",
            CursorDialogTitle = "カスタムポインタを選択 (.cur / .ico / .png)",
            CursorOnlyBtn = "ポインタのみ",
            CursorOnlyShowBtn = "ペット表示",
            CursorOnlyToggle = "ペット非表示・選択ポインタを維持",
            CursorOnlyNote = "ペット非表示・ポインタ有効",
            ThrowYarnBtn = "毛糸玉を投げる",
            PutYarnBtn = "毛糸玉を片付け",
            ShowBonesChip = "骨格3D",
            MenuOpen = "スタジオを開く (Alt+P)",
            MenuCharacters = "3D キャラクター",
            MenuFishCursor = "煮干しポインタ",
            MenuCursorOnly = "ペット非表示（ポインタ維持）",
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
            GroupNames = new[] { "ねこ (8)", "ちいかわ (8)", "ペット (8)", "ヒーロー (6)" },
            GroupShortNames = new[] { "ねこ", "ちいかわ", "ペット", "ヒーロー" },
            Coats = new[]
            {
                "黒猫", "茶トラ", "白猫・ハート", "三毛猫", "シルバータビー", "キジトラ", "シャム猫", "サンタ黒猫",
                "ちいかわ", "ハチワレ", "うさぎ", "モモンガ", "ラッコ", "くりまんじゅう", "シーサー", "古本屋",
                "スノーボール", "マックス", "デューク", "ギジェット", "クロエ", "メル", "バディ", "ノーマン",
                "ボルトポー", "エンバーフォックス", "フロストバン", "ボルダー", "ダスククロウ", "ノヴァハウンド"
            },
            Cursors = new[]
            {
                "システム標準", "レーザー赤点", "煮干し", "毛糸玉", "猫じゃらし", "ネズミ玩具", "ミニドット", "カスタム画像",
                "キャラ連動", "討伐の剣", "古本ブック", "ピンクの桃", "にんじん"
            },
            PropNames = new[]
            {
                "煮干し", "キャンディケイン", "ピンクさすまた", "青いさすまた", "うさぎの討伐棒",
                "ピンクの桃", "ラッコの剣", "泡ドリンク", "郎ラーメン", "古本ブック",
                "鍵にんじん", "テニスボール", "大きな骨", "ピンクハート枕", "ローストチキン",
                "どんぐり", "泡立て器", "ひまわりの種",
                "稲妻ボルト", "炎オーブ", "氷結晶", "地震ハンマー", "影マスク", "星ワンド"
            },
            PowerNames = new[] { "自動", "なし", "雷撃", "炎", "氷", "地震", "影", "星" },
            IdleToyNames = new[] { "なし", "おまかせ", "毛糸玉", "ネズミ", "羽", "魚ぬいぐるみ" },
            ThemeNames = new[] { "アンバー", "赤い毛糸", "ゴールド" },
            Sizes = new[] { "極小", "小", "中", "大", "特大" },
            StudioActions = new[]
            {
                "顔洗い", "ふみふみ", "飛びつき", "鳴き声",
                "左パンチ", "右パンチ", "両手パンチ", "ごろりん",
                "ハッピー回転", "めまい転び", "おやすみ", "のび〜起床",
                "耳かき", "ちょうちょ追い", "おもちゃ遊び", "びっくり跳び"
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
            HotkeyHint = "Alt+P 패널 · Ctrl+Alt+Shift+C 토글 · Alt+Shift+키 도구 · ←/→ 캐릭터, 1–5 탭, Space 펀치, B 뼈대.",
            TabLook = "캐릭터",
            TabCursor = "커서",
            TabActions = "동작",
            TabSettings = "설정",
            TabTools = "도구",
            ToolsCapSection = "화면 캡처 · 벡터 주석 · 핀 · 공유",
            ToolsProdSection = "생산성 도구 & 프레젠테이션",
            ToolsCompSection = "스마트 동반자 · 멀티펫 · .petpack",
            ToolsHotkeyHint = "Alt+Shift + 키",
            ToolSnip = "캡처 (S)",
            ToolPin = "핀 (T)",
            ToolHistory = "캡처 기록",
            ToolGif = "GIF 녹화",
            ToolCaptureWithPet = "캡처에 펫 포함",
            ToolDropShelf = "임시 파일 바구니",
            ToolOcr = "OCR (O)",
            ToolColor = "색상 (C)",
            ToolRuler = "눈금자 (R)",
            ToolClip = "클립 (V)",
            ToolLiveDraw = "화면 그리기 (D)",
            ToolSpotlight = "스포트라이트 (L)",
            ToolMagnifier = "돋보기 (M)",
            ToolPresHud = "키/클릭 HUD",
            ToolStickyNote = "메모 (N)",
            ToolPomodoro = "뽀모도로",
            ToolSquadLabel = "펫 수",
            ToolMusicDance = "음악 리듬",
            ToolEyeRest = "20분 눈휴식",
            ToolHydration = "물 알림",
            ToolContextAware = "IDE/배터리 감지",
            ToolExportPack = ".petpack 내보내기",
            ToolImportPack = ".petpack 불러오기",
            TrayQuickSnip = "캡처 (S)",
            TrayQuickPin = "핀 (T)",
            TrayQuickOcr = "OCR (O)",
            TrayQuickNote = "메모 (N)",
            CoatSection = "3D 캐릭터 선택 (30)",
            RandomCoat = "랜덤",
            SizeSection = "펫 크기",
            PowerSection = "GPU 슈퍼히어로 파워",
            IdleToySection = "자리 비울 때 장난감",
            ThemeSection = "스튜디오 테마",
            CursorSection = "전용 소품 & 장난감 커서",
            CursorSafeNote = "즉시 전환 · 종료 시 자동 복원",
            CursorImport = "사용자 커서 불러오기 (.cur / .ico / .png)…",
            SignatureAutoTitle = "캐릭터 전용 소품 (자동 전환)",
            SignatureAutoBadge = "자동",
            LaserTrailLabel = "레이저 잔상",
            ToyReactionLabel = "장난감 반응",
            CursorDialogTitle = "사용자 지정 커서 선택 (.cur / .ico / .png)",
            CursorOnlyBtn = "커서만 유지",
            CursorOnlyShowBtn = "펫 표시",
            CursorOnlyToggle = "펫 숨기고 선택한 커서 유지",
            CursorOnlyNote = "펫 숨김 · 커서 활성",
            ThrowYarnBtn = "털실 공 던지기",
            PutYarnBtn = "털실 공 치우기",
            ShowBonesChip = "3D 뼈대",
            MenuOpen = "스튜디오 열기 (Alt+P)",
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
            GroupNames = new[] { "고양이 (8)", "치이카와 (8)", "마이펫 (8)", "히어로 (6)" },
            GroupShortNames = new[] { "고양이", "치이카와", "마이펫", "히어로" },
            Coats = new[]
            {
                "검은 고양이", "치즈 태비", "하얀 하트냥", "삼색 고양이", "실버 태비", "고등어 태비", "샴 고양이", "산타 고양이",
                "치이카와", "하치와레", "우사기", "모몽가", "랏코", "쿠리만주", "시사", "후루혼야",
                "스노우볼", "맥스", "듀크", "기젯", "클로이", "멜", "버디", "노먼",
                "볼트포", "엠버폭스", "프로스트번", "볼더", "더스크클로", "노바하운드"
            },
            Cursors = new[]
            {
                "시스템 기본", "레이저 포인트", "말린 생선", "털실 공", "깃털 낚시대", "장난감 쥐", "미니 도트", "사용자 그림",
                "캐릭터 전용", "전사의 검", "헌책방 책", "분홍 복숭아", "당근"
            },
            PropNames = new[]
            {
                "말린 생선", "지팡이 사탕", "분홍 사스마타", "파랑 사스마타", "우사기 봉",
                "분홍 복숭아", "전사의 검", "거품 음료잔", "라멘 그릇", "헌책방 책",
                "열쇠 당근", "테니스 공", "큰 뼈다귀", "분홍 하트 베개", "로스트 치킨",
                "다람쥐 도토리", "거품기", "해바라기씨",
                "번개 볼트", "화염 오브", "얼음 결정", "지진 망치", "그림자 가면", "별 지팡이"
            },
            PowerNames = new[] { "자동", "끄기", "번개", "화염", "얼음", "지진", "그림자", "별빛" },
            IdleToyNames = new[] { "끄기", "랜덤", "털실 공", "태엽 쥐", "깃털", "물고기" },
            ThemeNames = new[] { "앰버", "레드 얀", "골든 캣" },
            Sizes = new[] { "아주 작게", "작게", "보통", "크게", "아주 크게" },
            StudioActions = new[]
            {
                "세수하기", "꾹꾹이", "점프 덮치기", "소리내기",
                "왼발 펀치", "오른발 펀치", "양발 펀치", "구르기",
                "신난 회전", "어질 꽈당", "낮잠 자기", "기지개 기상",
                "귀 긁기", "나비 쫓기", "장난감 놀이", "깜짝 점프"
            },
            QuickChips = new[] { "세수", "장난감", "3연타", "뼈대" }
        }
    };

    public static int Count { get { return All.Length; } }

    public static Locale Get(int id)
    {
        return All[id >= 0 && id < All.Length ? id : 0];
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
            }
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
        return 0;
    }

    public static void VerifyAll(int coatCount, int actionCount, int sizeCount)
    {
        int propCount = Enum.GetValues(typeof(PropKind)).Length;
        for (int i = 0; i < All.Length; i++)
        {
            Locale loc = All[i];
            if (String.IsNullOrEmpty(loc.TrayText) || loc.TrayText.Length > 63)
                throw new InvalidOperationException("Invalid tray text for locale " + i + " (len=" + (loc.TrayText == null ? 0 : loc.TrayText.Length) + ")");
            if (loc.GroupNames == null || loc.GroupNames.Length != Characters.GroupTotal)
                throw new InvalidOperationException("Group label mismatch for locale " + i);
            if (loc.GroupShortNames == null || loc.GroupShortNames.Length != Characters.GroupTotal)
                throw new InvalidOperationException("GroupShortNames mismatch for locale " + i);
            if (loc.Coats == null || loc.Coats.Length != coatCount)
                throw new InvalidOperationException("Coat label mismatch for locale " + i);
            if (loc.Cursors == null || loc.Cursors.Length != CursorToys.Count)
                throw new InvalidOperationException("Cursor label mismatch for locale " + i);
            if (loc.PropNames == null || loc.PropNames.Length != propCount)
                throw new InvalidOperationException("PropNames mismatch for locale " + i);
            if (loc.PowerNames == null || loc.PowerNames.Length != 8)
                throw new InvalidOperationException("PowerNames mismatch for locale " + i);
            if (loc.IdleToyNames == null || loc.IdleToyNames.Length != IdleToys.Count)
                throw new InvalidOperationException("IdleToyNames mismatch for locale " + i);
            if (loc.ThemeNames == null || loc.ThemeNames.Length != 3)
                throw new InvalidOperationException("ThemeNames mismatch for locale " + i);
            if (loc.StudioActions == null || loc.StudioActions.Length != actionCount)
                throw new InvalidOperationException("Studio action mismatch for locale " + i);
            if (loc.QuickChips == null || loc.QuickChips.Length != 4)
                throw new InvalidOperationException("QuickChips mismatch for locale " + i);
            if (loc.Sizes == null || loc.Sizes.Length != sizeCount)
                throw new InvalidOperationException("Size label mismatch for locale " + i);
            if (String.IsNullOrEmpty(loc.SoundToggleLabel))
                throw new InvalidOperationException("Missing SoundToggleLabel for locale " + i);
            if (String.IsNullOrEmpty(loc.HotkeyHint) || loc.HotkeyHint.Contains("1–4"))
                throw new InvalidOperationException("Outdated HotkeyHint (1-4) for locale " + i);
            string[] stageFields =
            {
                loc.TabTools, loc.ToolsCapSection, loc.ToolsProdSection, loc.ToolsCompSection, loc.ToolsHotkeyHint,
                loc.ToolSnip, loc.ToolPin, loc.ToolHistory, loc.ToolGif, loc.ToolCaptureWithPet, loc.ToolDropShelf,
                loc.ToolOcr, loc.ToolColor, loc.ToolRuler, loc.ToolClip, loc.ToolLiveDraw, loc.ToolSpotlight, loc.ToolMagnifier, loc.ToolPresHud,
                loc.ToolStickyNote, loc.ToolPomodoro, loc.ToolSquadLabel, loc.ToolMusicDance, loc.ToolEyeRest, loc.ToolHydration, loc.ToolContextAware,
                loc.ToolExportPack, loc.ToolImportPack,
                loc.TrayQuickSnip, loc.TrayQuickPin, loc.TrayQuickOcr, loc.TrayQuickNote
            };
            for (int sf = 0; sf < stageFields.Length; sf++)
                if (String.IsNullOrEmpty(stageFields[sf]))
                    throw new InvalidOperationException("Missing Stage 1-3 Tools localization field #" + sf + " for locale " + i);
        }
    }
}
