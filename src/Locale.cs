using System;
using System.Globalization;

sealed class Locale
{
    public static readonly string[] NativeNames = { "Tiếng Việt", "English", "简体中文", "繁體中文", "日本語", "한국어" };

    public string FontFamily;
    public string TrayText;
    public string StudioTitle, StageTitle, StageDragHint, HotkeyHint;
    public string TabLook, TabCursor, TabActions, TabSettings;
    public string CoatSection, RandomCoat, SizeSection, VolumeSection, OpacitySection, LanguageSection;
    public string YarnLabel, CaptureHideLabel, HideTypingLabel, HideFullscreenLabel, ShrinkMenuLabel, AllowSleepLabel, ReactSystemLabel, StartLoginLabel;
    public string CursorSection, CursorSafeNote, CursorImport, LaserTrailLabel, ToyReactionLabel, CursorDialogTitle;
    public string SignatureAutoTitle, SignatureAutoBadge;
    public string CursorOnlyBtn, CursorOnlyShowBtn, CursorOnlyToggle, CursorOnlyNote;
    public string ThrowYarnBtn, PutYarnBtn, ShowBonesChip;
    public string MenuOpen, MenuCharacters, MenuFishCursor, MenuCursorOnly, MenuThrowYarn, MenuPutYarn, MenuPause, MenuQuit;
    public string Pause, Resume, Quit, Mute, Timeout, RunningNote, PausedNote;
    public string[] GroupNames, Coats, Cursors, PropNames, Sizes, StudioActions, QuickChips;

    static readonly Locale[] All =
    {
        // 0: Vietnamese (vi) — default
        new Locale
        {
            FontFamily = "Segoe UI",
            TrayText = "MyCursorPet 3D · Alt+P mở bảng, chuột phải chọn nhanh",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "Sân khấu 3D",
            StageDragHint = "Kéo xoay · Đúp đặt lại",
            HotkeyHint = "Alt+P bảng · Ctrl+Alt+Shift+C bật/tắt · Phím ←/→ đổi bé, 1–4 đổi tab, Space vỗ, B xem xương · Lắc chuột chóng mặt.",
            TabLook = "Nhân vật",
            TabCursor = "Con trỏ",
            TabActions = "Hành động",
            TabSettings = "Cài đặt",
            CoatSection = "Chọn nhân vật 3D (24 bé)",
            RandomCoat = "Ngẫu nhiên",
            SizeSection = "Kích thước thú cưng",
            CursorSection = "Con trỏ vật phẩm & đồ chơi",
            CursorSafeNote = "Tự khôi phục khi thoát",
            CursorImport = "Chọn ảnh con trỏ tùy chỉnh (.cur / .ico / .png)…",
            SignatureAutoTitle = "Vật phẩm theo thú cưng (tự đổi)",
            SignatureAutoBadge = "Tự động",
            LaserTrailLabel = "Vệt tia laser",
            ToyReactionLabel = "Phản ứng đồ chơi",
            CursorDialogTitle = "Chọn ảnh con trỏ tùy chỉnh (.cur / .ico / .png)",
            CursorOnlyBtn = "Chỉ giữ con trỏ",
            CursorOnlyShowBtn = "Hiện thú cưng",
            CursorOnlyToggle = "Ẩn thú cưng, chỉ giữ con trỏ đang chọn",
            CursorOnlyNote = "Đang ẩn pet · giữ con trỏ đồ chơi",
            ThrowYarnBtn = "Ném bóng len",
            PutYarnBtn = "Cất bóng len",
            ShowBonesChip = "Xương 3D",
            MenuOpen = "Mở bảng điều khiển (Alt+P)",
            MenuCharacters = "Chọn nhân vật 3D",
            MenuFishCursor = "Con trỏ hình con cá",
            MenuCursorOnly = "Ẩn thú cưng (chỉ giữ con trỏ)",
            MenuThrowYarn = "Ném quả bóng len ra màn hình",
            MenuPutYarn = "Cất quả bóng len",
            MenuPause = "Tạm dừng tất cả",
            MenuQuit = "Thoát MyCursorPet 3D",
            VolumeSection = "Âm lượng hiệu ứng",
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
            RunningNote = "Đang đồng hành 3D VSync",
            PausedNote = "Đã tạm dừng",
            GroupNames = new[] { "Mèo 3D (8)", "Chiikawa (8)", "Thú cưng (8)" },
            Coats = new[]
            {
                "Mèo Đen", "Mèo Cam", "Mèo Trắng · Tim", "Mèo Tam Thể", "Mèo Vằn Bạc", "Mèo Mướp", "Mèo Xiêm", "Mèo Noel",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball (Thỏ)", "Mochi Cat", "Mực (Tất Trắng)", "Cốm (Thỏ Nâu)", "Đậu (Cún Đốm)", "Khoai (Gấu Tím)", "Quế (Cáo Đỏ)", "Tuxedo Nơ Đỏ"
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
                "Củ cà rốt", "Xương gặm cún", "Hũ mật ong", "Lá phong đỏ"
            },
            Sizes = new[] { "Cực nhỏ", "Nhỏ", "Vừa", "Lớn", "Cực lớn" },
            StudioActions = new[]
            {
                "Rửa mặt", "Nhào bột", "Nhảy vồ", "Kêu gọi",
                "Vỗ tay trái", "Vỗ tay phải", "Vỗ hai tay", "Cuộn tròn lăn",
                "Xoay vui 360°", "Chóng mặt ngã", "Ngủ trưa", "Vươn vai dậy",
                "Gãi tai", "Bắt bướm", "Vuốt ve", "Giật mình"
            },
            QuickChips = new[] { "Rửa mặt", "Nhào bột", "3 cú vỗ", "Xương 3D" }
        },
        // 1: English (en)
        new Locale
        {
            FontFamily = "Segoe UI",
            TrayText = "MyCursorPet 3D · Alt+P studio, right-click quick menu",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "Live 3D Stage",
            StageDragHint = "Drag · Dbl-click reset",
            HotkeyHint = "Alt+P studio · Ctrl+Alt+Shift+C toggle · ←/→ switch pet, 1–4 tabs, Space swat, B bones · Swirl mouse for dizzy.",
            TabLook = "Pets",
            TabCursor = "Cursor",
            TabActions = "Actions",
            TabSettings = "Settings",
            CoatSection = "Choose 3D Character (24)",
            RandomCoat = "Random",
            SizeSection = "Pet Size",
            CursorSection = "Signature Props & Toys",
            CursorSafeNote = "Auto-restores on exit",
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
            VolumeSection = "Sound Volume",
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
            RunningNote = "Live 3D VSync active",
            PausedNote = "Paused",
            GroupNames = new[] { "Cats (8)", "Chiikawa (8)", "Friends (8)" },
            Coats = new[]
            {
                "Black Cat", "Orange Tabby", "White · Heart", "Calico", "Silver Tabby", "Mackerel Tabby", "Siamese", "Santa Paws",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Mochi Cat", "Muc (Cat)", "Com (Bunny)", "Dau (Puppy)", "Khoai (Bear)", "Que (Fox)", "Tuxedo Bow"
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
                "Fresh Carrot", "Dog Bone", "Honey Pot", "Maple Leaf"
            },
            Sizes = new[] { "Tiny", "Small", "Medium", "Large", "XL" },
            StudioActions = new[]
            {
                "Wash Face", "Knead", "Pounce Leap", "Voice Call",
                "Left Swat", "Right Swat", "Both Swat", "Roll Over",
                "Happy Spin", "Dizzy Fall", "Take a Nap", "Stretch Wake",
                "Ear Scratch", "Chase Bug", "Head Scritch", "Startle Hop"
            },
            QuickChips = new[] { "Wash", "Knead", "3 Swats", "Bones" }
        },
        // 2: Simplified Chinese (zh-CN)
        new Locale
        {
            FontFamily = "Microsoft YaHei UI",
            TrayText = "MyCursorPet 3D · Alt+P 打开面板，右键快捷菜单",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "实时 3D 舞台",
            StageDragHint = "拖动旋转 · 双击回正",
            HotkeyHint = "Alt+P 面板 · Ctrl+Alt+Shift+C 开关 · ←/→ 切换角色、1–4 切页、Space 拍爪、B 骨骼 · 晃动鼠标眩晕。",
            TabLook = "角色",
            TabCursor = "指针",
            TabActions = "动作",
            TabSettings = "设置",
            CoatSection = "选择 3D 角色 (24)",
            RandomCoat = "随机",
            SizeSection = "宠物体型",
            CursorSection = "专属道具与逗宠指针",
            CursorSafeNote = "退出自动恢复默认",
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
            VolumeSection = "音效音量",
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
            RunningNote = "3D 垂直同步运行中",
            PausedNote = "已暂停",
            GroupNames = new[] { "猫咪 (8)", "吉伊卡哇 (8)", "伙伴 (8)" },
            Coats = new[]
            {
                "黑猫", "橘猫", "白猫 · 爱心", "三花猫", "银虎斑", "狸花猫", "暹罗猫", "圣诞黑猫",
                "吉伊卡哇", "小八", "乌萨奇", "飞鼠莫莫", "海獭师傅", "栗子馒头", "风狮狮萨", "古本屋",
                "小白兔", "麻薯猫", "小墨猫", "可姆兔", "豆豆狗", "芋头熊", "桂花狐", "燕尾服猫"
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
                "胡萝卜", "小狗骨头", "蜂蜜罐", "红枫叶"
            },
            Sizes = new[] { "极小", "小号", "中号", "大号", "特大" },
            StudioActions = new[]
            {
                "洗脸", "踩奶", "飞扑跳跃", "叫一声",
                "左爪拍击", "右爪拍击", "双爪拍击", "团身翻滚",
                "开心转圈", "转晕跌倒", "睡觉打盹", "伸懒腰醒来",
                "后脚挠耳", "追拍蝴蝶", "摸头撒娇", "受惊跳起"
            },
            QuickChips = new[] { "洗脸", "踩奶", "三连拍", "骨骼" }
        },
        // 3: Traditional Chinese (zh-TW)
        new Locale
        {
            FontFamily = "Microsoft YaHei UI",
            TrayText = "MyCursorPet 3D · Alt+P 開啟面板，右鍵捷徑選單",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "即時 3D 舞台",
            StageDragHint = "拖曳旋轉 · 雙擊回正",
            HotkeyHint = "Alt+P 面板 · Ctrl+Alt+Shift+C 開關 · ←/→ 切換角色、1–4 切頁、Space 拍爪、B 骨骼 · 晃動滑鼠頭暈。",
            TabLook = "角色",
            TabCursor = "指標",
            TabActions = "動作",
            TabSettings = "設定",
            CoatSection = "選擇 3D 角色 (24)",
            RandomCoat = "隨機",
            SizeSection = "寵物體型",
            CursorSection = "專屬道具與逗寵指標",
            CursorSafeNote = "退出自動還原預設",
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
            VolumeSection = "音效音量",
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
            RunningNote = "3D 垂直同步運行中",
            PausedNote = "已暫停",
            GroupNames = new[] { "貓咪 (8)", "吉伊卡哇 (8)", "夥伴 (8)" },
            Coats = new[]
            {
                "黑貓", "橘貓", "白貓 · 愛心", "三花貓", "銀虎斑", "狸花貓", "暹羅貓", "聖誕黑貓",
                "吉伊卡哇", "小八", "烏薩奇", "飛鼠莫莫", "海獺師傅", "栗子饅頭", "風獅獅薩", "古本屋",
                "小白兔", "麻薯貓", "小墨貓", "可姆兔", "豆豆狗", "芋頭熊", "桂花狐", "燕尾服貓"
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
                "胡蘿蔔", "小狗骨頭", "蜂蜜罐", "紅楓葉"
            },
            Sizes = new[] { "極小", "小號", "中號", "大號", "特大" },
            StudioActions = new[]
            {
                "洗臉", "踩奶", "飛撲跳躍", "叫一聲",
                "左爪拍擊", "右爪拍擊", "雙爪拍擊", "團身翻滾",
                "開心轉圈", "轉暈跌倒", "睡覺打盹", "伸懶腰醒來",
                "後腳搔耳", "追拍蝴蝶", "摸頭撒嬌", "受驚跳起"
            },
            QuickChips = new[] { "洗臉", "踩奶", "三連拍", "骨骼" }
        },
        // 4: Japanese (ja)
        new Locale
        {
            FontFamily = "Meiryo UI",
            TrayText = "MyCursorPet 3D · Alt+P 設定、右クリックメニュー",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "ライブ 3D",
            StageDragHint = "ドラッグ回転 · Wクリック戻す",
            HotkeyHint = "Alt+P パネル · Ctrl+Alt+Shift+C 切替 · ←/→キャラ、1–4タブ、Spaceパンチ、B骨格 · マウス回しでめまい。",
            TabLook = "キャラ",
            TabCursor = "ポインタ",
            TabActions = "アクション",
            TabSettings = "設定",
            CoatSection = "3D キャラを選ぶ (24)",
            RandomCoat = "ランダム",
            SizeSection = "サイズ",
            CursorSection = "専用アイテム・ポインタ",
            CursorSafeNote = "終了時に自動復元",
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
            VolumeSection = "効果音の音量",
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
            RunningNote = "3D VSync 稼働中",
            PausedNote = "一時停止中",
            GroupNames = new[] { "ねこ (8)", "ちいかわ (8)", "なかま (8)" },
            Coats = new[]
            {
                "黒猫", "茶トラ", "白猫・ハート", "三毛猫", "シルバータビー", "キジトラ", "シャム猫", "サンタ黒猫",
                "ちいかわ", "ハチワレ", "うさぎ", "モモンガ", "ラッコ", "くりまんじゅう", "シーサー", "古本屋",
                "スノーボール", "もち猫", "ムック黒猫", "コムうさぎ", "ダウ子犬", "コアイ熊", "クエ狐", "タキシード猫"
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
                "にんじん", "犬の骨", "はちみつ壺", "もみじの葉"
            },
            Sizes = new[] { "極小", "小", "中", "大", "特大" },
            StudioActions = new[]
            {
                "顔洗い", "ふみふみ", "飛びつき", "鳴き声",
                "左パンチ", "右パンチ", "両手パンチ", "ごろりん",
                "ハッピー回転", "めまい転び", "おやすみ", "のび〜起床",
                "耳かき", "ちょうちょ追い", "なでなで", "びっくり跳び"
            },
            QuickChips = new[] { "顔洗い", "ふみ", "3連打", "骨格" }
        },
        // 5: Korean (ko)
        new Locale
        {
            FontFamily = "Malgun Gothic",
            TrayText = "MyCursorPet 3D · Alt+P 패널, 우클릭 빠른 메뉴",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "실시간 3D 무대",
            StageDragHint = "드래그 · 더블클릭 초기화",
            HotkeyHint = "Alt+P 패널 · Ctrl+Alt+Shift+C 토글 · ←/→ 캐릭터, 1–4 탭, Space 펀치, B 뼈대 · 마우스 돌리면 어지럼.",
            TabLook = "캐릭터",
            TabCursor = "커서",
            TabActions = "동작",
            TabSettings = "설정",
            CoatSection = "3D 캐릭터 선택 (24)",
            RandomCoat = "랜덤",
            SizeSection = "펫 크기",
            CursorSection = "전용 소품 & 장난감 커서",
            CursorSafeNote = "종료 시 자동 복원",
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
            VolumeSection = "효과음 음량",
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
            RunningNote = "3D VSync 활성 중",
            PausedNote = "일시정지됨",
            GroupNames = new[] { "고양이 (8)", "치이카와 (8)", "친구들 (8)" },
            Coats = new[]
            {
                "검은 고양이", "치즈 태비", "하얀 하트냥", "삼색 고양이", "실버 태비", "고등어 태비", "샴 고양이", "산타 고양이",
                "치이카와", "하치와레", "우사기", "모몽가", "랏코", "쿠리만주", "시사", "후루혼야",
                "스노우볼", "모찌냥", "먹이냥", "꼼 토끼", "다우 강아지", "코아이 곰", "꾸에 여우", "턱시도 냥"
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
                "당근", "강아지 뼈", "꿀단지", "단풍잎"
            },
            Sizes = new[] { "아주 작게", "작게", "보통", "크게", "아주 크게" },
            StudioActions = new[]
            {
                "세수하기", "꾹꾹이", "점프 덮치기", "소리내기",
                "왼발 펀치", "오른발 펀치", "양발 펀치", "구르기",
                "신난 회전", "어질 꽈당", "낮잠 자기", "기지개 기상",
                "귀 긁기", "나비 쫓기", "쓰다듬기", "깜짝 점프"
            },
            QuickChips = new[] { "세수", "꾹꾹이", "3연타", "뼈대" }
        }
    };

    public static int Count { get { return All.Length; } }

    public static Locale Get(int id)
    {
        return All[id >= 0 && id < All.Length ? id : 0];
    }

    public static int Detect()
    {
        CultureInfo ui = CultureInfo.CurrentUICulture;
        string name = ui.Name;
        string two = ui.TwoLetterISOLanguageName;
        if (String.Equals(two, "vi", StringComparison.OrdinalIgnoreCase)) return 0;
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
            if (loc.GroupNames == null || loc.GroupNames.Length != 3)
                throw new InvalidOperationException("Group label mismatch for locale " + i);
            if (loc.Coats == null || loc.Coats.Length != coatCount)
                throw new InvalidOperationException("Coat label mismatch for locale " + i);
            if (loc.Cursors == null || loc.Cursors.Length != CursorToys.Count)
                throw new InvalidOperationException("Cursor label mismatch for locale " + i);
            if (loc.PropNames == null || loc.PropNames.Length != propCount)
                throw new InvalidOperationException("PropNames mismatch for locale " + i);
            if (loc.StudioActions == null || loc.StudioActions.Length != actionCount)
                throw new InvalidOperationException("Studio action mismatch for locale " + i);
            if (loc.QuickChips == null || loc.QuickChips.Length != 4)
                throw new InvalidOperationException("QuickChips mismatch for locale " + i);
            if (loc.Sizes == null || loc.Sizes.Length != sizeCount)
                throw new InvalidOperationException("Size label mismatch for locale " + i);
        }
    }
}
