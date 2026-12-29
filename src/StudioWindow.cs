using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

// MyCursorPet 3D Studio — frameless control panel with a live 60fps 360-degree rotatable 3D stage:
// - 42 real-time 3D characters across 5 groups (Cats, Chiikawa, Secret Life of Pets, Superheroes, Wild)
// - Live Direct3D 11 GPU Superhero Power preview on the 3D stage (with running drift trails!)
// - 4 Autonomous Idle Toys picker + 3 Playable Design Themes (Warm Amber, Red Yarn, Golden Cat)
// - Static UI layer cache + partial stage-only 60fps Invalidate (~85% less UI CPU usage)
// - Immediate visible cursor swap inside Studio (no Cursors.Hand hiding custom OCR_NORMAL cursors!)
// - WM_DPICHANGED + workArea auto-clamp + live round character-face badge + live language sync
sealed class StudioWindow : Form
{
    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect { public int Left, Top, Right, Bottom; }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageW(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

    const float LogicalW = 820f, LogicalH = 656f;
    const float TitleH = 54f, LeftW = 288f;
    const int BlockedAlpha = 95;
    const int WM_DPICHANGED = 0x02E0;
    const int WM_EXITSIZEMOVE = 0x0232;
    const int EM_SETCUEBANNER = 0x1501;

    public sealed class State
    {
        public int Coat = Characters.Solalion, Size, Volume, OpacityIndex, Lang, CursorToy;
        public int PowerOverride, IdleToyMode, Theme, SquadCount = 1;
        public int ShadingMode, OutlineStyle, CustomFurRgb = -1, CustomEyeRgb = -1, CoatVariant = 0, CustomMarkRgb = -1, ReactionMask = ReactionFlags.All;
        public int MarkerRgb = -1, MarkerSizeStep = 1;
        public bool Yarn, HideFromCapture, Paused, LaserTrail, ToyReaction, SafeClickClearance, HidePet, FullCursorPack, HasCustomSuite;
        public bool HideWhileTyping, BongoOnType, HideOnFullscreen, ShrinkOnMenu, AllowSleep, AvoidText, FindSpace, ReactSystem, StartAtLogin, ShowBones, YarnBallOut;
        public bool CaptureWithPet, SpotlightOn, MagnifierOn, PresHudOn, MusicDance, EyeRest20, HydrationRem, ContextAware;
        public string CustomCursorPath, PomodoroBadge, StatsSummary;
        public float Dpi;
    }

    public event Action<int> CoatPicked;
    public event Action<int> CursorPicked;
    public event Action CustomCursorRequested;
    public event Action AdvancedCursorRequested;
    public event Action FullCursorPackToggled;
    public event Action LaserTrailToggled;
    public event Action ToyReactionToggled;
    public event Action SafeClearanceToggled;
    public event Action HidePetToggled;
    public event Action ThrowYarnRequested;
    public event Action ShowBonesToggled;
    public event Action<string> ActionPicked;
    public event Action<int> SizePicked;
    public event Action<int> PowerOverridePicked;
    public event Action<int> IdleToyPicked;
    public event Action<int> ThemePicked;
    public event Action<int> ShadingChanged;
    public event Action<int> OutlineChanged;
    public event Action<int> CoatVariantChanged;
    public event Action<int> CustomFurChanged;
    public event Action<int> CustomMarkChanged;
    public event Action<int> CustomEyeChanged;
    public event Action<int> ReactionToggled;
    public event Action ReactionsResetRequested;
    public event Action<int> VolumeLiveChanged;
    public event Action<int> VolumeChanged;
    public event Action VolumeMuteToggled;
    public event Action<int, int, int> HotkeyChanged;
    public event Action<int> MarkerRgbChanged;
    public event Action<int> MarkerSizeChanged;
    public event Action<int> OpacityPicked;
    public event Action YarnToggled;
    public event Action CaptureHideToggled;
    public event Action HideTypingToggled;
    public event Action BongoOnTypeToggled;
    public event Action HideFullscreenToggled;
    public event Action ShrinkMenuToggled;
    public event Action AllowSleepToggled;
    public event Action AvoidTextToggled;
    public event Action FindSpaceToggled;
    public event Action ReactSystemToggled;
    public event Action StartLoginToggled;
    public event Action<int> LangPicked;
    public event Action<int, int> PositionCommitted;
    public event Action PauseToggled;
    public event Action QuitRequested;
    // Stage 1-3 Tools Tab Events
    public event Action SnipRequested;
    public event Action PinClipboardRequested;
    public event Action CaptureHistoryRequested;
    public event Action GifRecordRequested;
    public event Action CaptureWithPetToggled;
    public event Action DropShelfRequested;
    public event Action OcrRequested;
    public event Action ColorPickerRequested;
    public event Action PixelRulerRequested;
    public event Action ClipboardHistoryRequested;
    public event Action LiveDrawRequested;
    public event Action SpotlightToggled;
    public event Action MagnifierToggled;
    public event Action PresHudToggled;
    public event Action StickyNoteRequested;
    public event Action PomodoroToggled;
    public event Action<int> SquadCountPicked;
    public event Action MusicDanceToggled;
    public event Action EyeRestToggled;
    public event Action HydrationToggled;
    public event Action ContextAwareToggled;
    public event Action ExportPackRequested;
    public event Action ImportPackRequested;
    public event Action<string> PetPackDropped;

    internal Func<IntPtr> GetPetOverlayAnchor;
    internal Func<IntPtr[]> GetPetOverlayHandles;
    internal Action RequestPetOverlayRaise;
    bool suppressZClamp;

    internal void SetTopMost(bool value)
    {
        if (IsDisposed) return;
        if (!value)
        {
            suppressZClamp = true;
            try { TopMost = false; }
            finally { suppressZClamp = false; }
            return;
        }
        TopMost = true;
        if (RequestPetOverlayRaise != null) RequestPetOverlayRaise();
    }

    struct HitZone
    {
        public RectangleF Rect;
        public string Tag;
        public int Index;
    }

    public const int ActionCount = 28;
    static readonly string[] ActionKeys =
    {
        "wash", "knead", "pounce", "meow",
        "pawLeft", "pawRight", "pawBoth", "roll",
        "purr360", "spinFall", "sleep", "wake",
        "earScratch", "peekBug", "playToy", "startle",
        "backflip", "drift", "stalk", "chaseTail",
        "waveHello", "sneeze", "bigYawn", "bellyFlop",
        "victoryDance", "edgePeek", "bongoPaws", "heroHover"
    };
    static readonly int[] OpacLevels = { 40, 60, 75, 90, 100 };
    static readonly int[] FurSwatches = { 0xF48C45, 0x1D1A29, 0xFFFDF8, 0xF49AC2, 0x68B8F0, 0xA78BFA };
    static readonly int[] MarkSwatches = { 0x5B4A42, 0xE67E35, 0x8F7AA8, 0x2F9E8F, 0xC94C6A, 0xF5D26A };
    static readonly int[] EyeSwatches = { 0xFFCC33, 0x2AB8FF, 0x4ADE80, 0xF472B6 };
    static readonly int[] MarkerSwatches = { 0xE84B3C, 0xEA7E36, 0xE5B437, 0x22C55E, 0x3B82F6, 0x1D1A29 };
    static readonly string[] MarkerSizeLabels = { "S", "M", "L" };
    static readonly string[] ShowcaseActions = { "walk", "pawBoth", "roll", "backflip", "waveHello", "victoryDance", "heroHover", "sleep" };
    static readonly int[] ShowcaseActionIndices = { -1, 6, 7, 16, 20, 24, 27, 10 };
    static readonly int[] CursorGridOrder =
    {
        CursorToys.Default, CursorToys.Fish, CursorToys.Sword,
        CursorToys.Book, CursorToys.Peach, CursorToys.Carrot,
        CursorToys.Laser, CursorToys.Yarn, CursorToys.Feather,
        CursorToys.Mouse, CursorToys.Dot, CursorToys.Custom
    };
    static readonly Color[] ThemeSwatches =
    {
        Color.FromArgb(234, 126, 54), // Warm Amber
        Color.FromArgb(194, 58, 84),  // Red Yarn (#C23A54)
        Color.FromArgb(229, 180, 55)  // Golden Cat (#E5B437)
    };

    readonly Timer stageTimer = new Timer();
    readonly Stopwatch watch = Stopwatch.StartNew();
    readonly Kitten previewKitten = new Kitten();
    readonly PowerEngine previewPower = new PowerEngine();
    readonly List<HitZone> zones = new List<HitZone>();
    readonly Bitmap[] miniThumbs = new Bitmap[Characters.Count];
    readonly Bitmap[] roundBadges = new Bitmap[Characters.Count];
    readonly Bitmap[] variantThumbs = new Bitmap[Characters.CoatVariantCount];
    readonly RectangleF[] variantThumbRects = new RectangleF[Characters.CoatVariantCount];
    Bitmap selectedMiniThumb;
    int selectedMiniCoat = -1;
    PetLookOptions selectedMiniLook;
    RectangleF variantStripRect;
    int variantCacheCoat = -1;
    int variantCacheYawBucket = int.MinValue;
    PetLookOptions variantCacheLook;
    readonly Random rng = new Random();
    Cat previewCat, miniThumbCat;
    GraphicsPath stageClipPath;
    Bitmap customThumb;
    Bitmap staticCache;
    Bitmap vietQrBmp;
    bool staticDirty = true;
    string customThumbPath = "";
    PetLookOptions roundBadgeLook;
    State current = new State
    {
        Coat = Characters.Solalion, Dpi = 1f, Size = 2, Volume = 35, OpacityIndex = 4, CursorToy = CursorToys.Signature,
        IdleToyMode = IdleToys.Any, SquadCount = 1, LaserTrail = true, ToyReaction = true, AllowSleep = true, AvoidText = true, FindSpace = true, BongoOnType = true, ReactSystem = true,
        CustomFurRgb = -1, CustomEyeRgb = -1, CoatVariant = 0, CustomMarkRgb = -1, ReactionMask = ReactionFlags.All,
        MarkerRgb = -1, MarkerSizeStep = 1
    };

    string cachedFontFamily = "";
    Font titleFont, badgeFont, btnFont, secFont, nameFont, subFont, chipFont, tabFont, itemFont, noteFont, tinyFont, monoFont;
    readonly Dictionary<string, Font> langScriptFonts = new Dictionary<string, Font>(StringComparer.Ordinal);
    readonly TextBox langSearchBox = new TextBox();
    Font langSearchBoxFont;
    string cachedSearchFontFam = "";
    float cachedSearchFontDpi;
    string langSearchText = "";
    int langHighlightIdx;
    bool langKbNavActive;
    bool suppressPosSave;
    bool posDirtySinceCommit;
    int lastCommittedX = int.MinValue, lastCommittedY = int.MinValue;
    StringFormat fmtL, fmtC, fmtR, fmtWrap;

    float dpi = 1f;
    bool dark;
    int activeTab;        // 0 = Characters, 1 = Cursor, 2 = Actions & Toys, 3 = Settings, 4 = Tools, 5 = Support
    int activeGroup = Characters.GroupOf(Characters.Solalion);  // 0 = Cats, 1 = Chiikawa, 2 = SLOP, 3 = Heroes, 4 = Wild
    int activeActionPage; // 0 = Classic (16), 1 = Advanced 3D (12), 2 = Triggers (9)
    int activeDonatePage; // 0 = Wise/Remitly + VietQR, 1 = SWIFT
    string copiedDonateKey = "";
    double copiedDonateUntil;
    internal int ActiveGroup { get { return activeGroup; } }
    string hoverTag = "";
    int hoverIndex = -1;
    double lastTick;
    string queuedPreviewDemo = "";
    int queuedPreviewPress;
    PointF stagePointer = new PointF(124, 158);
    bool stageReset = true;
    int currentActionIdx = -1;
    bool currentActionIsQuick;

    // Interactive 360-degree stage rotation, volume slider drag, hotkey recorder, showcase loop & drop feedback
    double stageYawOffset;
    bool stageDragging, stageDragged, ignoreNextStageUp;
    float stageDragOriginX, stageDragLastX;
    bool volDragging;
    RectangleF volSliderRect;
    int recordingHotkey; // Hotkeys id, 0 = not recording
    int activeSettingsPage; // 0 = General, 1 = Hotkeys
    string hotkeyWarning = "";
    bool showcaseActive;
    int showcaseIdx;
    double showcaseNextAt;
    bool dragDropHover;

    static RectangleF StageLogicalRect
    {
        get { return new RectangleF(20f, TitleH + 36f, LeftW - 40f, 260f); }
    }

    public StudioWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        AllowDrop = true;
        Text = "MyCursorPet 3D";

        DragEnter += delegate(object s, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] fs = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (fs != null && fs.Length > 0 && fs[0].EndsWith(".petpack", StringComparison.OrdinalIgnoreCase))
                {
                    e.Effect = DragDropEffects.Copy;
                    if (!dragDropHover) { dragDropHover = true; Invalidate(); }
                }
            }
        };
        DragLeave += delegate
        {
            if (dragDropHover) { dragDropHover = false; Invalidate(); }
        };
        DragDrop += delegate(object s, DragEventArgs e)
        {
            if (dragDropHover) { dragDropHover = false; Invalidate(); }
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] fs = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (fs != null && fs.Length > 0 && fs[0].EndsWith(".petpack", StringComparison.OrdinalIgnoreCase) && PetPackDropped != null)
                    PetPackDropped(fs[0]);
            }
        };

        stageTimer.Interval = 16;
        stageTimer.Tick += OnStageTick;

        langSearchBox.BorderStyle = BorderStyle.None;
        langSearchBox.Visible = false;
        langSearchBox.TabStop = true;
        langSearchBox.MaxLength = 48;
        langSearchBox.TextChanged += delegate
        {
            string next = langSearchBox.Text ?? "";
            if (!String.Equals(langSearchText, next, StringComparison.Ordinal))
            {
                langSearchText = next;
                langHighlightIdx = String.IsNullOrEmpty(next) ? current.Lang : 0;
                langKbNavActive = false;
                MarkStaticDirty();
            }
        };
        langSearchBox.GotFocus += delegate { MarkStaticDirty(); };
        langSearchBox.LostFocus += delegate { MarkStaticDirty(); };
        langSearchBox.KeyDown += OnLangSearchKeyDown;
        Controls.Add(langSearchBox);
    }

    void OnLangSearchKeyDown(object sender, KeyEventArgs e)
    {
        List<int> matches = Locale.SearchLanguages(langSearchText);
        if (e.KeyCode == Keys.Down)
        {
            if (matches.Count > 0)
            {
                if (!langKbNavActive && String.IsNullOrEmpty(langSearchText))
                {
                    int curPos = matches.IndexOf(current.Lang);
                    langHighlightIdx = (curPos >= 0 ? curPos + 1 : 0) % matches.Count;
                }
                else
                {
                    langHighlightIdx = (langHighlightIdx + 1) % matches.Count;
                }
                langKbNavActive = true;
                MarkStaticDirty();
            }
            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }
        if (e.KeyCode == Keys.Up)
        {
            if (matches.Count > 0)
            {
                if (!langKbNavActive && String.IsNullOrEmpty(langSearchText))
                {
                    int curPos = matches.IndexOf(current.Lang);
                    langHighlightIdx = (curPos >= 0 ? curPos + matches.Count - 1 : matches.Count - 1) % matches.Count;
                }
                else
                {
                    langHighlightIdx = (langHighlightIdx + matches.Count - 1) % matches.Count;
                }
                langKbNavActive = true;
                MarkStaticDirty();
            }
            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }
        if (e.KeyCode == Keys.Enter)
        {
            bool hasQ = !String.IsNullOrEmpty(langSearchText);
            if (matches.Count > 0 && (hasQ || langKbNavActive))
            {
                int pick = matches[Math.Max(0, Math.Min(matches.Count - 1, langHighlightIdx))];
                if (LangPicked != null) LangPicked(pick);
            }
            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            if (!String.IsNullOrEmpty(langSearchBox.Text))
            {
                langSearchBox.Text = "";
                langSearchText = "";
                langHighlightIdx = current.Lang;
                langKbNavActive = false;
                MarkStaticDirty();
            }
            else
            {
                HidePanel();
            }
        }
    }

    Font GetLangScriptFont(int langId)
    {
        string fam = Locale.Get(langId).FontFamily;
        if (String.IsNullOrEmpty(fam)) fam = "Segoe UI";
        Font f;
        if (!langScriptFonts.TryGetValue(fam, out f) || f == null)
        {
            f = new Font(fam, 11.4f, FontStyle.Bold, GraphicsUnit.Pixel);
            langScriptFonts[fam] = f;
        }
        return f;
    }

    void SyncLangSearchBox(bool focusNow)
    {
        if (IsDisposed || langSearchBox.IsDisposed) return;
        bool shouldShow = Visible && activeTab == 3 && activeSettingsPage == 1;
        if (!shouldShow)
        {
            if (langSearchBox.Visible)
            {
                bool wasFocused = langSearchBox.Focused;
                langSearchBox.Visible = false;
                if (wasFocused && CanFocus) Focus();
            }
            return;
        }

        Color bg, titleBg, stagePane, card, cardHover, border, accent, accentSoft, accentInk, accentText, teal, tealSoft, tealInk, ink, muted;
        GetThemeColors(dark, current.Theme, out bg, out titleBg, out stagePane, out card, out cardHover, out border, out accent, out accentSoft, out accentInk, out accentText, out teal, out tealSoft, out tealInk, out ink, out muted);
        Locale loc = Locale.Get(current.Lang);
        string fam = String.IsNullOrEmpty(loc.FontFamily) ? "Segoe UI" : loc.FontFamily;
        float sc = Math.Max(0.75f, dpi);

        if (langSearchBoxFont == null || !String.Equals(cachedSearchFontFam, fam, StringComparison.Ordinal) || Math.Abs(cachedSearchFontDpi - sc) > 0.001f)
        {
            Font oldFont = langSearchBoxFont;
            Font nextFont = new Font(fam, 12.2f * sc, FontStyle.Regular, GraphicsUnit.Pixel);
            langSearchBox.Font = nextFont;
            langSearchBoxFont = nextFont;
            cachedSearchFontFam = fam;
            cachedSearchFontDpi = sc;
            if (oldFont != null) oldFont.Dispose();
        }

        langSearchBox.BackColor = card;
        langSearchBox.ForeColor = ink;

        float rx = LeftW + 20f;
        float rw = LogicalW - LeftW - 40f;
        float searchY = TitleH + 12f + 40f + 8f + 34f + 8f; // tabBar + gap + setPageBar + gap
        int bx = (int)Math.Round((rx + 36f) * sc);
        int by = (int)Math.Round((searchY + 11f) * sc);
        int bw = Math.Max(80, (int)Math.Round((rw - 126f) * sc));
        int bh = Math.Max(16, (int)Math.Round(19f * sc));
        var targetBounds = new Rectangle(bx, by, bw, bh);
        if (langSearchBox.Bounds != targetBounds)
            langSearchBox.Bounds = targetBounds;

        if (!langSearchBox.Visible)
            langSearchBox.Visible = true;
        if (langSearchBox.IsHandleCreated)
        {
            try { SendMessageW(langSearchBox.Handle, EM_SETCUEBANNER, (IntPtr)1, loc.LangSearchPlaceholder); }
            catch (Exception) { }
        }
        if (focusNow)
        {
            langSearchBox.Focus();
            langSearchBox.SelectionStart = langSearchBox.Text.Length;
        }
    }

    static void DrawSearchIcon(Graphics g, float cx, float cy, Color col)
    {
        using (var p = new Pen(col, 1.65f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawEllipse(p, cx - 5.5f, cy - 5.5f, 9.2f, 9.2f);
            g.DrawLine(p, cx + 2.4f, cy + 2.4f, cx + 6.0f, cy + 6.0f);
        }
    }

    public void CommitPendingPosition()
    {
        CommitPositionIfMoved();
    }

    void CommitPositionIfMoved()
    {
        if (!posDirtySinceCommit || IsDisposed) return;
        posDirtySinceCommit = false;
        lastCommittedX = Location.X;
        lastCommittedY = Location.Y;
        if (PositionCommitted != null) PositionCommitted(lastCommittedX, lastCommittedY);
    }

    void MarkStaticDirty()
    {
        staticDirty = true;
        if (Visible) Invalidate();
    }

    Rectangle GetStageClientRect()
    {
        RectangleF sr = StageLogicalRect;
        int x = Math.Max(0, (int)Math.Floor((sr.X - 3f) * dpi));
        int y = Math.Max(0, (int)Math.Floor((sr.Y - 3f) * dpi));
        int w = (int)Math.Ceiling((sr.Width + 6f) * dpi);
        int h = (int)Math.Ceiling((sr.Height + 6f) * dpi);
        return new Rectangle(x, y, w, h);
    }

    Rectangle GetVariantStripClientRect()
    {
        if (variantStripRect.Width <= 0f || variantStripRect.Height <= 0f) return Rectangle.Empty;
        int x = Math.Max(0, (int)Math.Floor((variantStripRect.X - 2f) * dpi));
        int y = Math.Max(0, (int)Math.Floor((variantStripRect.Y - 2f) * dpi));
        int w = (int)Math.Ceiling((variantStripRect.Width + 4f) * dpi);
        int h = (int)Math.Ceiling((variantStripRect.Height + 4f) * dpi);
        return new Rectangle(x, y, w, h);
    }

    double EffectiveStageYaw()
    {
        return previewKitten.pose.yaw + stageYawOffset;
    }

    int CurrentYawBucket()
    {
        const int steps = 36; // 10-degree buckets -> crisp visual sync & smooth 60fps dragging
        double twoPi = Math.PI * 2.0;
        double norm = EffectiveStageYaw() % twoPi;
        if (norm < 0) norm += twoPi;
        return ((int)Math.Round(norm * steps / twoPi)) % steps;
    }

    internal int DebugCurrentYawBucket() { return CurrentYawBucket(); }
    internal double DebugEffectiveStageYaw() { return EffectiveStageYaw(); }

    void ClearVariantThumbs()
    {
        for (int i = 0; i < variantThumbs.Length; i++)
        {
            if (variantThumbs[i] != null) { variantThumbs[i].Dispose(); variantThumbs[i] = null; }
        }
    }

    Bitmap GetVariantThumb(int variant)
    {
        if (variant < 0 || variant >= Characters.CoatVariantCount) variant = 0;
        int charId = current.Coat;
        if (charId < 0 || charId >= Characters.Count) charId = 0;
        int bucket = CurrentYawBucket();
        PetLookOptions baseLook = PetLookOptions.Create(
            current.ShadingMode, current.OutlineStyle,
            current.CustomFurRgb, current.CustomEyeRgb,
            0, current.CustomMarkRgb);
        if (variantCacheCoat != charId || variantCacheYawBucket != bucket || !variantCacheLook.SameAs(baseLook))
        {
            ClearVariantThumbs();
            variantCacheCoat = charId;
            variantCacheYawBucket = bucket;
            variantCacheLook = baseLook;
        }
        if (variantThumbs[variant] != null) return variantThumbs[variant];
        if (miniThumbCat == null) miniThumbCat = new Cat(1);
        var bmp = new Bitmap(56, 56, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Color.Transparent);
            Posture p = Moves.Idle(0.12);
            p.yaw = bucket * (Math.PI * 2.0 / 36.0);
            p.smile = 0.7;
            p.blush = 0.45;
            p.spark = 0.35;
            float scMul, yFrac;
            GetPortraitFraming(charId, out scMul, out yFrac);
            g.TranslateTransform(28f, 45f + (scMul < 1f ? 3f : 0f));
            float sc = 0.43f * (scMul > 1f ? 1.10f : scMul < 0.85f ? 0.90f : 1f);
            g.ScaleTransform(sc, sc);
            PetLookOptions varLook = PetLookOptions.Create(
                current.ShadingMode, current.OutlineStyle,
                current.CustomFurRgb, current.CustomEyeRgb,
                variant, current.CustomMarkRgb);
            miniThumbCat.Draw(g, charId, p, 0.25, false, current.Lang, current.Theme, varLook);
        }
        variantThumbs[variant] = bmp;
        return bmp;
    }

    void DrawVariantStripContents(Graphics g)
    {
        if (activeTab != 0 || variantStripRect.Width <= 0f) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        for (int v = 0; v < Characters.CoatVariantCount; v++)
        {
            RectangleF tr = variantThumbRects[v];
            if (tr.Width <= 0f || tr.Height <= 0f) continue;
            Bitmap thumb = GetVariantThumb(v);
            g.DrawImage(thumb, tr);
        }
    }

    bool ShouldKeepSystemArrowCursor()
    {
        return !current.Paused && current.CursorToy != CursorToys.Default;
    }

    public void RefreshCursorAfterApply()
    {
        if (IsDisposed) return;
        if (ShouldKeepSystemArrowCursor() && Cursor == Cursors.Hand)
            Cursor = Cursors.Default;
        CursorToys.ForceImmediateVisualRefresh();
    }

    public static void GetPortraitFraming(int charId, out float scaleMul, out float yFrac)
    {
        CharacterSpec spec = Characters.Get(charId);
        if (spec.Ears == EarKind.SnowballEars || spec.Ears == EarKind.UsagiBunny || spec.Ears == EarKind.BunnyTall)
        {
            scaleMul = 0.78f;
            yFrac = 0.99f;
        }
        else if (charId == Characters.Galewolf)
        {
            scaleMul = 0.80f;
            yFrac = 0.98f;
        }
        else if (charId == Characters.Prismbara)
        {
            scaleMul = 0.94f;
            yFrac = 0.97f;
        }
        else if (charId == Characters.Solalion)
        {
            scaleMul = 0.86f;
            yFrac = 0.97f;
        }
        else if (charId == Characters.Pulsechip)
        {
            scaleMul = 0.88f;
            yFrac = 0.97f;
        }
        else if (charId == Characters.Tideguin || charId == Characters.Bloompan)
        {
            scaleMul = 0.93f;
            yFrac = 0.97f;
        }
        else if (spec.Accessory == AccKind.SantaHat || spec.Ears == EarKind.FoxTall)
        {
            scaleMul = 0.86f;
            yFrac = 0.98f;
        }
        else if (spec.Body == BodyArchetype.GuineaPig || spec.Body == BodyArchetype.DachshundLong)
        {
            scaleMul = 1.18f;
            yFrac = 0.90f;
        }
        else if (spec.Body == BodyArchetype.Capybara)
        {
            scaleMul = 0.88f;
            yFrac = 0.98f;
        }
        else if (spec.Body == BodyArchetype.Crab)
        {
            scaleMul = 1.06f;
            yFrac = 0.88f;
        }
        else
        {
            scaleMul = 1.0f;
            yFrac = 0.96f;
        }
    }

    static bool SameLook(PetLookOptions a, PetLookOptions b)
    {
        return a.SameAs(b);
    }

    PetLookOptions CurrentLook()
    {
        return PetLookOptions.Create(current.ShadingMode, current.OutlineStyle, current.CustomFurRgb, current.CustomEyeRgb, current.CoatVariant, current.CustomMarkRgb);
    }

    public static Bitmap RenderRoundPortrait(int charId, int px, PetLookOptions look = default(PetLookOptions))
    {
        using (var c = new Cat(px >= 48 ? 2 : 1))
            return RenderRoundPortraitWithCat(c, charId, px, look);
    }

    static Bitmap RenderRoundPortraitWithCat(Cat c, int charId, int px, PetLookOptions look = default(PetLookOptions))
    {
        if (charId < 0 || charId >= Characters.Count) charId = 0;
        var bmp = new Bitmap(px, px, PixelFormat.Format32bppPArgb);
        CharacterSpec spec = Characters.Get(charId);
        int tintRgb = Characters.EffectiveBadgeTintRgb(charId, look);
        Color bgCol = Color.FromArgb(255, (tintRgb >> 16) & 255, (tintRgb >> 8) & 255, tintRgb & 255);
        double luma = (0.299 * bgCol.R + 0.587 * bgCol.G + 0.114 * bgCol.B) / 255.0;
        Color circleBg = luma > 0.88 ? Color.FromArgb(255, 244, 232, 214) : bgCol;

        using (var g = Graphics.FromImage(bmp))
        using (var clip = new GraphicsPath())
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Color.Transparent);
            clip.AddEllipse(1f, 1f, px - 2f, px - 2f);
            using (var bgB = new SolidBrush(circleBg)) g.FillPath(bgB, clip);
            var sv = g.Save();
            g.SetClip(clip, CombineMode.Intersect);
            Posture pose = Moves.Idle(0.12);
            pose.yaw = -0.18;
            pose.smile = 0.72;
            pose.blush = 0.45;
            pose.spark = 0.4;
            float scMul, yFrac;
            GetPortraitFraming(charId, out scMul, out yFrac);
            // Keep tall ears, Santa hat & headbands cleanly inside the circular badge rim without top-clipping.
            float badgeMul = spec.Ears == EarKind.SnowballEars ? 0.82f : 0.86f;
            float badgeY = Math.Min(0.96f, yFrac);
            g.TranslateTransform(px * 0.5f, px * badgeY);
            float sc = (px / 76f) * scMul * badgeMul;
            g.ScaleTransform(sc, sc);
            c.Draw(g, charId, pose, 0.25, false, 0, 0, look);
            g.Restore(sv);
            using (var rim = new Pen(Color.FromArgb(65, 40, 32, 28), Math.Max(1f, px * 0.04f)))
                g.DrawEllipse(rim, 1f, 1f, px - 2f, px - 2f);
        }
        return bmp;
    }

    Bitmap GetRoundBadge(int charId)
    {
        if (charId < 0 || charId >= Characters.Count) charId = 0;
        PetLookOptions look = CurrentLook();
        if (!SameLook(roundBadgeLook, look))
        {
            roundBadgeLook = look;
            for (int i = 0; i < roundBadges.Length; i++)
            {
                if (roundBadges[i] != null) { roundBadges[i].Dispose(); roundBadges[i] = null; }
            }
        }
        if (roundBadges[charId] == null)
        {
            if (previewCat == null) previewCat = new Cat(2);
            roundBadges[charId] = RenderRoundPortraitWithCat(previewCat, charId, 56, look);
        }
        return roundBadges[charId];
    }

    void EnsureFonts(string ff)
    {
        if (String.Equals(cachedFontFamily, ff, StringComparison.Ordinal) && titleFont != null) return;
        DisposeFonts();
        cachedFontFamily = ff;
        titleFont = new Font(ff, 15f, FontStyle.Bold, GraphicsUnit.Pixel);
        badgeFont = new Font("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel);
        btnFont = new Font(ff, 12f, FontStyle.Bold, GraphicsUnit.Pixel);
        secFont = new Font(ff, 11.8f, FontStyle.Bold, GraphicsUnit.Pixel);
        nameFont = new Font(ff, 15f, FontStyle.Bold, GraphicsUnit.Pixel);
        subFont = new Font(ff, 11.3f, FontStyle.Regular, GraphicsUnit.Pixel);
        chipFont = new Font(ff, 11.1f, FontStyle.Bold, GraphicsUnit.Pixel);
        tinyFont = new Font(ff, 10.2f, FontStyle.Bold, GraphicsUnit.Pixel);
        tabFont = new Font(ff, 12.1f, FontStyle.Bold, GraphicsUnit.Pixel);
        itemFont = new Font(ff, 11.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        noteFont = new Font(ff, 10.6f, FontStyle.Regular, GraphicsUnit.Pixel);
        monoFont = new Font("Consolas", 11.8f, FontStyle.Bold, GraphicsUnit.Pixel);
        fmtL = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        fmtC = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        fmtR = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        fmtWrap = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
    }

    void DisposeFonts()
    {
        if (titleFont != null) { titleFont.Dispose(); titleFont = null; }
        if (badgeFont != null) { badgeFont.Dispose(); badgeFont = null; }
        if (btnFont != null) { btnFont.Dispose(); btnFont = null; }
        if (secFont != null) { secFont.Dispose(); secFont = null; }
        if (nameFont != null) { nameFont.Dispose(); nameFont = null; }
        if (subFont != null) { subFont.Dispose(); subFont = null; }
        if (chipFont != null) { chipFont.Dispose(); chipFont = null; }
        if (tinyFont != null) { tinyFont.Dispose(); tinyFont = null; }
        if (tabFont != null) { tabFont.Dispose(); tabFont = null; }
        if (itemFont != null) { itemFont.Dispose(); itemFont = null; }
        if (noteFont != null) { noteFont.Dispose(); noteFont = null; }
        if (monoFont != null) { monoFont.Dispose(); monoFont = null; }
        if (fmtL != null) { fmtL.Dispose(); fmtL = null; }
        if (fmtC != null) { fmtC.Dispose(); fmtC = null; }
        if (fmtR != null) { fmtR.Dispose(); fmtR = null; }
        if (fmtWrap != null) { fmtWrap.Dispose(); fmtWrap = null; }
        foreach (var kv in langScriptFonts)
            if (kv.Value != null) kv.Value.Dispose();
        langScriptFonts.Clear();
        cachedFontFamily = "";
    }

    internal static bool DetectDarkTheme()
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            {
                if (key != null)
                {
                    object val = key.GetValue("AppsUseLightTheme");
                    if (val is int) return ((int)val) == 0;
                }
            }
        }
        catch (Exception) { }
        return false;
    }

    void ApplyDwmFrame()
    {
        if (!IsHandleCreated) return;
        try
        {
            int corner = 2; // DWMWCP_ROUND
            DwmSetWindowAttribute(Handle, 33, ref corner, sizeof(int));
            int border = dark ? 0x00464050 : 0x00C8BEB4;
            DwmSetWindowAttribute(Handle, 34, ref border, sizeof(int));
        }
        catch (Exception) { }
    }

    public void RefreshTheme()
    {
        if (IsDisposed) return;
        bool nowDark = DetectDarkTheme();
        if (nowDark == dark) return;
        dark = nowDark;
        ApplyDwmFrame();
        SyncLangSearchBox(false);
        MarkStaticDirty();
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        if (Visible && !suppressPosSave && (Location.X != lastCommittedX || Location.Y != lastCommittedY))
            posDirtySinceCommit = true;
    }

    protected override void WndProc(ref Message m)
    {
        if (!suppressZClamp)
            DesktopSense.KeepBehindTopMostOverlay(ref m, Handle, GetPetOverlayAnchor, GetPetOverlayHandles, RequestPetOverlayRaise);
        if (m.Msg == WM_EXITSIZEMOVE)
        {
            base.WndProc(ref m);
            CommitPositionIfMoved();
            return;
        }
        if (m.Msg == WM_DPICHANGED)
        {
            int newDpiX = m.WParam.ToInt32() & 0xFFFF;
            if (newDpiX >= 96)
            {
                NativeRect nr = (NativeRect)Marshal.PtrToStructure(m.LParam, typeof(NativeRect));
                Rectangle work = Screen.FromPoint(new Point((nr.Left + nr.Right) / 2, (nr.Top + nr.Bottom) / 2)).WorkingArea;
                float want = Math.Min(newDpiX / 96f, Math.Min((work.Width - 20f) / LogicalW, (work.Height - 20f) / LogicalH));
                dpi = Math.Max(0.75f, want);
                int w = (int)Math.Ceiling(LogicalW * dpi);
                int h = (int)Math.Ceiling(LogicalH * dpi);
                int x = Math.Max(work.Left + 8, Math.Min(work.Right - w - 8, nr.Left));
                int y = Math.Max(work.Top + 8, Math.Min(work.Bottom - h - 8, nr.Top));
                Bounds = new Rectangle(x, y, w, h);
                SyncLangSearchBox(false);
                MarkStaticDirty();
                return;
            }
        }
        base.WndProc(ref m);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && stageDragging)
        {
            stageDragging = false;
            Invalidate(GetStageClientRect());
        }
        if (!Capture && volDragging)
        {
            volDragging = false;
            if (VolumeChanged != null) VolumeChanged(current.Volume);
            MarkStaticDirty();
        }
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (RequestPetOverlayRaise != null)
        {
            IntPtr anchor = GetPetOverlayAnchor != null ? GetPetOverlayAnchor() : IntPtr.Zero;
            if (anchor != IntPtr.Zero && !DesktopSense.IsAboveInZOrder(anchor, Handle))
                RequestPetOverlayRaise();
        }
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (recordingHotkey != 0)
        {
            recordingHotkey = 0;
            hotkeyWarning = "";
            MarkStaticDirty();
        }
    }

    public int RecordingHotkey
    {
        get { return Visible ? recordingHotkey : 0; }
    }

    public void FinishHotkeyRecordingNoChange()
    {
        if (IsDisposed) return;
        recordingHotkey = 0;
        hotkeyWarning = "";
        MarkStaticDirty();
    }

    public void ShowHotkeyConflictWarning()
    {
        if (IsDisposed) return;
        recordingHotkey = 0;
        hotkeyWarning = Locale.Get(current.Lang).HotkeyConflictMsg;
        MarkStaticDirty();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDwmFrame();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            stageTimer.Stop();
            stageTimer.Dispose();
            if (langSearchBoxFont != null)
            {
                if (!langSearchBox.IsDisposed) langSearchBox.Font = Control.DefaultFont;
                langSearchBoxFont.Dispose();
                langSearchBoxFont = null;
            }
            DisposeFonts();
            if (staticCache != null) { staticCache.Dispose(); staticCache = null; }
            if (vietQrBmp != null) { vietQrBmp.Dispose(); vietQrBmp = null; }
            if (stageClipPath != null) { stageClipPath.Dispose(); stageClipPath = null; }
            if (previewCat != null) { previewCat.Dispose(); previewCat = null; }
            if (miniThumbCat != null) { miniThumbCat.Dispose(); miniThumbCat = null; }
            if (customThumb != null) { customThumb.Dispose(); customThumb = null; }
            if (selectedMiniThumb != null) { selectedMiniThumb.Dispose(); selectedMiniThumb = null; }
            for (int i = 0; i < miniThumbs.Length; i++)
            {
                if (miniThumbs[i] != null) { miniThumbs[i].Dispose(); miniThumbs[i] = null; }
                if (roundBadges[i] != null) { roundBadges[i].Dispose(); roundBadges[i] = null; }
            }
            ClearVariantThumbs();
        }
        base.Dispose(disposing);
    }

    Bitmap RenderMiniThumbBitmap(int charId, PetLookOptions look)
    {
        if (miniThumbCat == null) miniThumbCat = new Cat(1);
        var bmp = new Bitmap(72, 72, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Color.Transparent);
            Posture p = Moves.Idle(0.12);
            p.yaw = -0.24;
            p.smile = 0.7;
            p.blush = 0.45;
            p.spark = 0.35;
            float scMul, yFrac;
            GetPortraitFraming(charId, out scMul, out yFrac);
            g.TranslateTransform(36f, 58f + (scMul < 1f ? 4f : 0f));
            float sc = 0.55f * (scMul > 1f ? 1.12f : scMul < 0.85f ? 0.90f : 1f);
            g.ScaleTransform(sc, sc);
            miniThumbCat.Draw(g, charId, p, 0.25, false, current.Lang, current.Theme, look);
        }
        return bmp;
    }

    Bitmap GetMiniThumb(int charId)
    {
        if (charId < 0 || charId >= Characters.Count) charId = 0;
        if (charId == current.Coat)
        {
            PetLookOptions curLook = CurrentLook();
            if (!curLook.IsDefault)
            {
                if (selectedMiniThumb != null && selectedMiniCoat == charId && SameLook(selectedMiniLook, curLook))
                    return selectedMiniThumb;
                if (selectedMiniThumb != null) { selectedMiniThumb.Dispose(); selectedMiniThumb = null; }
                selectedMiniThumb = RenderMiniThumbBitmap(charId, curLook);
                selectedMiniCoat = charId;
                selectedMiniLook = curLook;
                return selectedMiniThumb;
            }
            if (selectedMiniThumb != null)
            {
                selectedMiniThumb.Dispose();
                selectedMiniThumb = null;
                selectedMiniCoat = -1;
            }
        }
        if (miniThumbs[charId] != null) return miniThumbs[charId];
        miniThumbs[charId] = RenderMiniThumbBitmap(charId, PetLookOptions.Default);
        return miniThumbs[charId];
    }

    void RefreshCustomThumb()
    {
        string p = current.CustomCursorPath ?? "";
        if (String.Equals(p, customThumbPath, StringComparison.OrdinalIgnoreCase)) return;
        customThumbPath = p;
        if (customThumb != null) { customThumb.Dispose(); customThumb = null; }
        if (!String.IsNullOrEmpty(p))
            customThumb = CursorToys.LoadCustomBitmap(p, 48);
    }

    public void SyncState(State s)
    {
        bool coatChanged = current.Coat != s.Coat;
        current = s;
        if (coatChanged)
        {
            activeGroup = Characters.GroupOf(s.Coat);
            previewPower.Clear();
        }
        RefreshCustomThumb();
        if (ShouldKeepSystemArrowCursor() && Cursor == Cursors.Hand)
            Cursor = Cursors.Default;
        SyncLangSearchBox(false);
        MarkStaticDirty();
    }

    public static Point ComputeOpenLocation(Rectangle activeWorkArea, int winW, int winH, float titleBarPx,
        bool hasSavedPos, int savedX, int savedY, Rectangle[] allWorkAreas, out Rectangle chosenWorkArea)
    {
        if (hasSavedPos && allWorkAreas != null && allWorkAreas.Length > 0)
        {
            int titleH = Math.Max(24, (int)Math.Ceiling(titleBarPx));
            var titleRect = new Rectangle(savedX, savedY, winW, titleH);
            long bestArea = 0;
            Rectangle bestWork = activeWorkArea;
            int bestW = 0, bestH = 0;
            for (int i = 0; i < allWorkAreas.Length; i++)
            {
                Rectangle inter = Rectangle.Intersect(titleRect, allWorkAreas[i]);
                long area = (long)inter.Width * inter.Height;
                if (area > bestArea)
                {
                    bestArea = area;
                    bestW = inter.Width;
                    bestH = inter.Height;
                    bestWork = allWorkAreas[i];
                }
            }
            if (bestW >= 80 && bestH >= 24)
            {
                chosenWorkArea = bestWork;
                return new Point(savedX, savedY);
            }
        }

        chosenWorkArea = activeWorkArea;
        int cx = activeWorkArea.Left + (activeWorkArea.Width - winW) / 2;
        int cy = activeWorkArea.Top + (activeWorkArea.Height - winH) / 2;
        if (cx < activeWorkArea.Left) cx = activeWorkArea.Left;
        if (cy < activeWorkArea.Top) cy = activeWorkArea.Top;
        return new Point(cx, cy);
    }

    public static float ClampDpiForWorkArea(float rawDpi, Rectangle workArea)
    {
        float safeRaw = Math.Max(1f, rawDpi);
        return Math.Max(0.75f, Math.Min(safeRaw, Math.Min((workArea.Width - 20f) / LogicalW, (workArea.Height - 20f) / LogicalH)));
    }

    public static void ResolveOpenPlacement(Rectangle activeWorkArea, float activeMonitorDpi,
        bool hasSavedPos, int savedX, int savedY, Rectangle[] allWorkAreas, Func<Point, float> dpiAtPoint,
        out Point openLocation, out float resolvedDpi, out Size resolvedSize, out Rectangle chosenWorkArea)
    {
        float estDpi = ClampDpiForWorkArea(activeMonitorDpi, activeWorkArea);
        int estW = (int)Math.Ceiling(LogicalW * estDpi);
        int estH = (int)Math.Ceiling(LogicalH * estDpi);

        // First probe which monitor owns the saved title bar (or falls back to activeWorkArea)
        ComputeOpenLocation(activeWorkArea, estW, estH, TitleH * estDpi, hasSavedPos, savedX, savedY, allWorkAreas, out chosenWorkArea);

        // Query true monitor DPI on chosenWorkArea and clamp strictly to chosenWorkArea
        Point targetCenter = new Point(chosenWorkArea.Left + chosenWorkArea.Width / 2, chosenWorkArea.Top + chosenWorkArea.Height / 2);
        float targetRawDpi = (dpiAtPoint != null) ? Math.Max(1f, dpiAtPoint(targetCenter)) : Math.Max(1f, activeMonitorDpi);
        resolvedDpi = ClampDpiForWorkArea(targetRawDpi, chosenWorkArea);
        int finalW = (int)Math.Ceiling(LogicalW * resolvedDpi);
        int finalH = (int)Math.Ceiling(LogicalH * resolvedDpi);
        resolvedSize = new Size(finalW, finalH);

        Rectangle finalWork;
        openLocation = ComputeOpenLocation(chosenWorkArea, finalW, finalH, TitleH * resolvedDpi, hasSavedPos, savedX, savedY, allWorkAreas, out finalWork);
        chosenWorkArea = finalWork;
    }

    public void OpenNear(Point cursorScreen, Rectangle workArea, State s)
    {
        OpenPositioned(cursorScreen, workArea, s, false, 0, 0, new[] { workArea }, null);
    }

    public void OpenPositioned(Point cursorScreen, Rectangle workArea, State s, bool hasSavedPos, int savedX, int savedY, Rectangle[] allWorkAreas)
    {
        OpenPositioned(cursorScreen, workArea, s, hasSavedPos, savedX, savedY, allWorkAreas, null);
    }

    public void OpenPositioned(Point cursorScreen, Rectangle workArea, State s, bool hasSavedPos, int savedX, int savedY, Rectangle[] allWorkAreas, Func<Point, float> dpiAtPoint)
    {
        current = s;
        activeGroup = Characters.GroupOf(s.Coat);
        RefreshCustomThumb();
        dark = DetectDarkTheme();
        if (previewCat == null) previewCat = new Cat(2);

        Point openPt;
        Size targetSize;
        Rectangle chosenWork;
        ResolveOpenPlacement(workArea, s.Dpi, hasSavedPos, savedX, savedY, allWorkAreas, dpiAtPoint,
            out openPt, out dpi, out targetSize, out chosenWork);

        suppressPosSave = true;
        try
        {
            Size = targetSize;
            Location = openPt;
        }
        finally
        {
            suppressPosSave = false;
        }
        posDirtySinceCommit = false;
        lastCommittedX = Location.X;
        lastCommittedY = Location.Y;

        hoverTag = ""; hoverIndex = -1;
        Cursor = Cursors.Default;
        stageReset = true;
        stageYawOffset = 0;
        previewPower.Clear();
        lastTick = watch.Elapsed.TotalSeconds;
        ApplyDwmFrame();
        staticDirty = true;
        if (!Visible) Show();
        SyncLangSearchBox(false);
        Activate();
        BringToFront();
        if (RequestPetOverlayRaise != null) RequestPetOverlayRaise();
        stageTimer.Start();
        Invalidate();
    }

    public void HidePanel()
    {
        CommitPositionIfMoved();
        stageTimer.Stop();
        showcaseActive = false;
        recordingHotkey = 0;
        hotkeyWarning = "";
        volDragging = false;
        dragDropHover = false;
        hoverTag = ""; hoverIndex = -1;
        Cursor = Cursors.Default;
        if (langSearchBox.Visible) langSearchBox.Visible = false;
        if (Visible) Hide();
    }

    public static void RunWindowPositionSelfTest()
    {
        var primary = new Rectangle(0, 0, 1920, 1040);
        var secondary = new Rectangle(1920, 0, 1920, 1040);
        Rectangle chosen;

        // 1. First open -> strictly centered in primary WorkingArea
        Point pFirst = ComputeOpenLocation(primary, 820, 656, 54f, false, 0, 0, new[] { primary, secondary }, out chosen);
        if (pFirst.X != 550 || pFirst.Y != 192 || chosen != primary)
            throw new InvalidOperationException("Studio first-open center mismatch: got " + pFirst);

        // 2. Saved dragged position on primary -> exact restore
        Point pSaved = ComputeOpenLocation(primary, 820, 656, 54f, true, 140, 88, new[] { primary, secondary }, out chosen);
        if (pSaved.X != 140 || pSaved.Y != 88)
            throw new InvalidOperationException("Studio saved position mismatch: got " + pSaved);

        // 3. Saved dragged position on secondary monitor -> exact restore
        Point pSec = ComputeOpenLocation(primary, 820, 656, 54f, true, 2120, 110, new[] { primary, secondary }, out chosen);
        if (pSec.X != 2120 || pSec.Y != 110 || chosen != secondary)
            throw new InvalidOperationException("Studio secondary monitor restore mismatch: got " + pSec);

        // 4. Disconnected secondary monitor -> safe fallback to centered primary
        Point pFallback = ComputeOpenLocation(primary, 820, 656, 54f, true, 2120, 110, new[] { primary }, out chosen);
        if (pFallback.X != 550 || pFallback.Y != 192 || chosen != primary)
            throw new InvalidOperationException("Studio off-screen fallback mismatch: got " + pFallback);

        // 5. Heterogeneous DPI multi-monitor (1366x720 laptop @ 125% + 3840x2120 4K @ 150%)
        var laptop = new Rectangle(0, 0, 1366, 720);
        var mon4k = new Rectangle(1366, 0, 3840, 2120);
        Func<Point, float> hetDpi = delegate(Point pt) { return mon4k.Contains(pt) ? 1.5f : 1.25f; };
        Point locA; float dpiA; Size szA; Rectangle workA;
        ResolveOpenPlacement(laptop, 1.25f, true, 1600, 140, new[] { laptop, mon4k }, hetDpi, out locA, out dpiA, out szA, out workA);
        if (Math.Abs(dpiA - 1.5f) > 0.01f || workA != mon4k || locA.X != 1600 || locA.Y != 140)
            throw new InvalidOperationException("Heterogeneous DPI laptop->4K restore failed: dpi=" + dpiA + " loc=" + locA);

        Point locB; float dpiB; Size szB; Rectangle workB;
        ResolveOpenPlacement(mon4k, 1.5f, true, -200, 20, new[] { laptop, mon4k }, hetDpi, out locB, out dpiB, out szB, out workB);
        if (szB.Height > laptop.Height || workB != laptop || locB.X != -200 || locB.Y != 20)
            throw new InvalidOperationException("Heterogeneous DPI 4K->laptop clamp failed: sz=" + szB + " work=" + workB);
    }

    // Created once for the app's lifetime: Alt+F4 hides it, "End task" quits the app.
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing || e.CloseReason == CloseReason.TaskManagerClosing)
        {
            e.Cancel = true;
            HidePanel();
            Action quit = DesktopSense.OverlayCloseRequested;
            if (e.CloseReason == CloseReason.TaskManagerClosing && quit != null) quit();
            return;
        }
        base.OnFormClosing(e);
    }

    static bool IsModifierKey(Keys k)
    {
        return k == Keys.ControlKey || k == Keys.LControlKey || k == Keys.RControlKey ||
               k == Keys.Menu || k == Keys.LMenu || k == Keys.RMenu ||
               k == Keys.ShiftKey || k == Keys.LShiftKey || k == Keys.RShiftKey ||
               k == Keys.LWin || k == Keys.RWin;
    }

    void TriggerShowcaseStep(int step)
    {
        string act = ShowcaseActions[step % ShowcaseActions.Length];
        queuedPreviewDemo = act;
        currentActionIdx = ShowcaseActionIndices[step % ShowcaseActionIndices.Length];
        currentActionIsQuick = false;
        MarkStaticDirty();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (langSearchBox.Visible && langSearchBox.Focused)
        {
            base.OnKeyDown(e);
            return;
        }
        if (recordingHotkey != 0)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.Escape)
            {
                recordingHotkey = 0;
                hotkeyWarning = "";
                MarkStaticDirty();
                return;
            }
            if (IsModifierKey(e.KeyCode)) return;
            int mods = (e.Alt ? 1 : 0) | (e.Control ? 2 : 0) | (e.Shift ? 4 : 0);
            int vk = (int)e.KeyCode;
            if (!Hotkeys.CanAssign(recordingHotkey, mods, vk))
            {
                hotkeyWarning = Locale.Get(current.Lang).HotkeyConflictMsg;
                MarkStaticDirty();
                return;
            }
            int id = recordingHotkey;
            recordingHotkey = 0;
            hotkeyWarning = "";
            if (HotkeyChanged != null) HotkeyChanged(id, mods, vk);
            MarkStaticDirty();
            return;
        }
        if (e.KeyCode == Keys.Escape)
        {
            HidePanel();
            e.Handled = true;
            return;
        }
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)
        {
            int delta = e.KeyCode == Keys.Right ? 1 : Characters.Count - 1;
            int next = (current.Coat + delta) % Characters.Count;
            activeGroup = Characters.GroupOf(next);
            stageYawOffset = 0;
            currentActionIdx = -1;
            if (CoatPicked != null) CoatPicked(next);
            e.Handled = true;
            return;
        }
        if (e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D6)
        {
            activeTab = (int)(e.KeyCode - Keys.D1);
            hotkeyWarning = "";
            SyncLangSearchBox(false);
            MarkStaticDirty();
            e.Handled = true;
            return;
        }
        if (e.KeyCode == Keys.Space)
        {
            showcaseActive = false;
            queuedPreviewPress = 1;
            currentActionIdx = 4;
            currentActionIsQuick = false;
            if (ActionPicked != null) ActionPicked("pawLeft");
            MarkStaticDirty();
            e.Handled = true;
            return;
        }
        if (e.KeyCode == Keys.B)
        {
            if (ShowBonesToggled != null) ShowBonesToggled();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    void OnStageTick(object sender, EventArgs e)
    {
        if (!Visible) { stageTimer.Stop(); return; }
        double now = watch.Elapsed.TotalSeconds;
        double dt = Math.Max(.008, Math.Min(.05, now - lastTick));
        lastTick = now;
        if (showcaseActive && now >= showcaseNextAt)
        {
            showcaseIdx = (showcaseIdx + 1) % ShowcaseActions.Length;
            showcaseNextAt = now + 2.4;
            TriggerShowcaseStep(showcaseIdx);
        }
        if (copiedDonateKey != "" && now >= copiedDonateUntil)
        {
            copiedDonateKey = "";
            MarkStaticDirty();
        }
        int prevBucket = CurrentYawBucket();
        StepPreview(now, dt);
        if (staticDirty) Invalidate();
        else
        {
            Invalidate(GetStageClientRect());
            if (activeTab == 0 && CurrentYawBucket() != prevBucket)
                Invalidate(GetVariantStripClientRect());
        }
    }

    void StepPreview(double now, double dt)
    {
        var f = new FrameInput
        {
            time = now,
            dt = dt,
            x = stagePointer.X,
            y = stagePointer.Y,
            width = 248,
            height = 260,
            unit = 1.18,
            dpi = dpi,
            press = queuedPreviewPress,
            toy = current.CursorToy,
            idleToyMode = current.IdleToyMode,
            coat = current.Coat,
            toyReaction = current.ToyReaction,
            allowSleep = true,
            demo = queuedPreviewDemo,
            reset = stageReset
        };
        queuedPreviewDemo = "";
        queuedPreviewPress = 0;
        stageReset = false;
        previewKitten.Step(f);

        // Live GPU Power preview in Studio stage (with running/hero drift so trails stream!)
        PowerKind effPow = Characters.EffectivePower(current.Coat, current.PowerOverride);
        CharacterSpec sp = Characters.Get(current.Coat);
        RectangleF sr = StageLogicalRect;
        float feetX = sr.Width * 0.5f;
        float feetY = sr.Height * 0.77f;
        string stName = previewKitten.state;
        float driftX = (stName == "run" || stName == "pounce" || stName == "drift" || stName == "heroHover" || stName == "victoryDance") ? -175f
                     : (stName == "walk") ? -95f : 0f;
        previewPower.Step(dt, effPow, sp, feetX, feetY, 1.18f, previewKitten.state, previewKitten.hit, previewKitten.voice, feetX + 18f, feetY - 22f, driftX, 0f, false);
    }

    static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    static void FillRound(Graphics g, RectangleF r, float radius, Color fill, Color border, float penW)
    {
        using (var path = RoundedRect(r, radius))
        {
            if (fill.A > 0) using (var br = new SolidBrush(fill)) g.FillPath(br, path);
            if (border.A > 0 && penW > 0) using (var pn = new Pen(border, penW)) g.DrawPath(pn, path);
        }
    }

    // Why a switch has no effect at the moment, or null when it works. Such a switch shows as off and cannot be pressed;
    // its own setting is kept and comes back with it.
    static string BlockedReason(State s, string tag)
    {
        switch (tag)
        {
            case "hideTyping":
                if (s.HidePet) goto case "bongoType";
                return s.BongoOnType ? Locale.Get(s.Lang).BlockedByTyping : null;
            case "bongoType": case "shrinkMenu": case "allowSleep": case "avoidText": case "findSpace": case "reactSystem": case "yarn":
            case "toyReaction": case "safeClearance": case "toolMusic": case "toolContext":
                return s.HidePet ? Locale.Get(s.Lang).BlockedByHiddenPet : null;
        }
        return null;
    }

    void DrawToggleTile(Graphics g, RectangleF r, string label, bool on, string tag, Color bgFill, Color hovFill, Color border, Color accent, Color ink)
    {
        string blocked = BlockedReason(current, tag);
        bool hov = IsHover(tag, 0);
        if (blocked != null)
        {
            if (hov) label = blocked;
            on = hov = false;
            ink = Color.FromArgb(BlockedAlpha, ink);
        }
        FillRound(g, r, 10f, hov ? hovFill : bgFill, on || hov ? accent : border, on ? 1.25f : 1f);
        using (var tb = new SolidBrush(ink))
            g.DrawString(label, tinyFont, tb, new RectangleF(r.X + 10, r.Y, r.Width - 48, r.Height), fmtL);
        var tr = new RectangleF(r.Right - 38, r.Y + (r.Height - 18) * 0.5f, 30, 18);
        FillRound(g, tr, 9f, on ? accent : border, Color.Transparent, 0);
        using (var kb = new SolidBrush(blocked != null ? Color.FromArgb(BlockedAlpha, Color.White) : Color.White))
            g.FillEllipse(kb, on ? tr.Right - 15 : tr.X + 3, tr.Y + 3, 12, 12);
    }

    static void DrawYarnIcon(Graphics g, float x, float y, Color col)
    {
        using (var yp = new Pen(col, 1.75f) { StartCap = LineCap.Round })
        {
            g.DrawEllipse(yp, x - 6.5f, y - 6.5f, 13f, 13f);
            g.DrawArc(yp, x - 5f, y - 3.5f, 10f, 6.5f, 15, 150);
            g.DrawBezier(yp, x + 4.5f, y + 4.5f, x + 8f, y + 7f, x + 9f, y + 2f, x + 11.5f, y + 4.5f);
        }
    }

    static readonly Color[] WheelSegs =
    {
        Color.FromArgb(244, 67, 54), Color.FromArgb(255, 152, 0), Color.FromArgb(255, 214, 0),
        Color.FromArgb(76, 175, 80), Color.FromArgb(33, 150, 243), Color.FromArgb(156, 39, 176)
    };

    static void DrawColorWheelButton(Graphics g, RectangleF r, int customRgb, bool customActive, bool hov, Color bgFill, Color hovFill, Color border, Color accent)
    {
        FillRound(g, r, 7f, hov ? hovFill : bgFill, customActive || hov ? accent : border, customActive ? 1.6f : 1f);
        float cx = r.X + r.Width * 0.5f, cy = r.Y + r.Height * 0.5f;
        float rad = Math.Min(r.Width, r.Height) * 0.34f;
        var wr = new RectangleF(cx - rad, cy - rad, rad * 2f, rad * 2f);
        for (int i = 0; i < 6; i++)
            using (var br = new SolidBrush(WheelSegs[i]))
                g.FillPie(br, wr.X, wr.Y, wr.Width, wr.Height, i * 60f - 90f, 62f);
        Color centerCol = customActive && customRgb >= 0
            ? Color.FromArgb(255, (customRgb >> 16) & 255, (customRgb >> 8) & 255, customRgb & 255)
            : Color.White;
        using (var cb = new SolidBrush(centerCol))
            g.FillEllipse(cb, cx - rad * 0.42f, cy - rad * 0.42f, rad * 0.84f, rad * 0.84f);
        using (var cp = new Pen(Color.FromArgb(90, 24, 20, 24), 0.9f))
            g.DrawEllipse(cp, wr);
    }

    static void DrawSpeakerIcon(Graphics g, RectangleF r, bool muted, Color col)
    {
        float cx = r.X + r.Width * 0.5f, cy = r.Y + r.Height * 0.5f;
        PointF[] cone =
        {
            new PointF(cx - 7.5f, cy - 2.6f), new PointF(cx - 3.6f, cy - 2.6f),
            new PointF(cx + 0.6f, cy - 6.2f), new PointF(cx + 0.6f, cy + 6.2f),
            new PointF(cx - 3.6f, cy + 2.6f), new PointF(cx - 7.5f, cy + 2.6f)
        };
        using (var br = new SolidBrush(col)) g.FillPolygon(br, cone);
        using (var pn = new Pen(col, 1.55f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            if (muted)
            {
                g.DrawLine(pn, cx + 3.2f, cy - 3.2f, cx + 8.0f, cy + 3.2f);
                g.DrawLine(pn, cx + 8.0f, cy - 3.2f, cx + 3.2f, cy + 3.2f);
            }
            else
            {
                g.DrawArc(pn, cx - 1.5f, cy - 4.0f, 6.8f, 8.0f, -45, 90);
                g.DrawArc(pn, cx - 2.0f, cy - 6.6f, 10.6f, 13.2f, -45, 90);
            }
        }
    }

    static void DrawResetArrowIcon(Graphics g, RectangleF r, Color col)
    {
        float cx = r.X + r.Width * 0.5f, cy = r.Y + r.Height * 0.5f;
        using (var pn = new Pen(col, 1.65f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(pn, cx - 5.5f, cy - 5.5f, 11f, 11f, -35f, 265f);
        PointF[] head =
        {
            new PointF(cx - 5.2f, cy - 5.6f),
            new PointF(cx - 7.4f, cy - 0.8f),
            new PointF(cx - 2.2f, cy - 2.2f)
        };
        using (var br = new SolidBrush(col)) g.FillPolygon(br, head);
    }

    Bitmap GetVietQrBitmap()
    {
        if (vietQrBmp == null)
        {
            bool[,] mod = QrCodeEncoder.EncodeText(DonateInfo.VietQrPayload);
            vietQrBmp = QrCodeEncoder.RenderBitmap(mod, 4, 4);
        }
        return vietQrBmp;
    }

    static void DrawCopyIcon(Graphics g, float cx, float cy, Color col)
    {
        using (var pn = new Pen(col, 1.35f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        using (var front = RoundedRect(new RectangleF(cx - 2.2f, cy - 2.0f, 7.2f, 7.6f), 1.6f))
        {
            g.DrawPath(pn, front);
            g.DrawLine(pn, cx - 2.2f, cy + 2.8f, cx - 4.4f, cy + 2.8f);
            g.DrawLine(pn, cx - 4.4f, cy + 2.8f, cx - 4.4f, cy - 4.8f);
            g.DrawLine(pn, cx - 4.4f, cy - 4.8f, cx + 2.4f, cy - 4.8f);
            g.DrawLine(pn, cx + 2.4f, cy - 4.8f, cx + 2.4f, cy - 2.0f);
        }
    }

    static void DrawCheckIcon(Graphics g, float cx, float cy, Color col)
    {
        using (var pn = new Pen(col, 1.75f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            g.DrawLines(pn, new[] { new PointF(cx - 4.8f, cy + 0.3f), new PointF(cx - 1.4f, cy + 3.6f), new PointF(cx + 5.0f, cy - 3.4f) });
    }

    static void DrawDownloadIcon(Graphics g, float cx, float cy, Color col)
    {
        using (var pn = new Pen(col, 1.45f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            g.DrawLine(pn, cx, cy - 4.8f, cx, cy + 1.8f);
            g.DrawLines(pn, new[] { new PointF(cx - 3.0f, cy - 1.0f), new PointF(cx, cy + 2.0f), new PointF(cx + 3.0f, cy - 1.0f) });
            g.DrawLines(pn, new[] { new PointF(cx - 5.2f, cy + 2.2f), new PointF(cx - 5.2f, cy + 4.8f), new PointF(cx + 5.2f, cy + 4.8f), new PointF(cx + 5.2f, cy + 2.2f) });
        }
    }

    void CopyDonateValue(string text, string key)
    {
        if (string.IsNullOrEmpty(text)) return;
        // Another program can hold the clipboard; an old account number must not pass for the copied one.
        try { Clipboard.SetText(text); } catch (ExternalException) { return; }
        copiedDonateKey = key;
        copiedDonateUntil = watch.Elapsed.TotalSeconds + 1.7;
        MarkStaticDirty();
    }

    void SaveVietQrPng()
    {
        bool wasTop = TopMost;
        try
        {
            SetTopMost(false);
            using (var sfd = new SaveFileDialog())
            {
                sfd.Filter = "PNG Image|*.png";
                sfd.FileName = "MyCursorPet-VietQR-VietinBank-" + DonateInfo.AccountNumber + ".png";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        bool[,] mod = QrCodeEncoder.EncodeText(DonateInfo.VietQrPayload);
                        using (var hiRes = QrCodeEncoder.RenderBitmap(mod, 12, 4))
                            hiRes.Save(sfd.FileName, ImageFormat.Png);
                        copiedDonateKey = "saveQr";
                        copiedDonateUntil = watch.Elapsed.TotalSeconds + 1.9;
                        MarkStaticDirty();
                    }
                    catch (Exception)
                    {
                        CaptureStore.ShowSaveError(this, current.Lang);
                    }
                }
            }
        }
        finally
        {
            if (!IsDisposed) SetTopMost(wasTop);
        }
    }

    int PickColorDialog(int currentRgb)
    {
        bool wasTop = TopMost;
        try
        {
            SetTopMost(false);
            using (var dlg = new ColorDialog())
            {
                dlg.FullOpen = true;
                if (currentRgb >= 0)
                    dlg.Color = Color.FromArgb(255, (currentRgb >> 16) & 255, (currentRgb >> 8) & 255, currentRgb & 255);
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    return (dlg.Color.R << 16) | (dlg.Color.G << 8) | dlg.Color.B;
            }
        }
        finally
        {
            if (!IsDisposed) SetTopMost(wasTop);
        }
        return -2;
    }

    int EffectiveMarkerRgb()
    {
        if (current.MarkerRgb >= 0) return current.MarkerRgb;
        if (current.Theme == 1) return 0xC23A54;
        if (current.Theme == 2) return 0xE5B437;
        return -1;
    }

    void UpdateVolumeFromClientX(int clientX, bool commit)
    {
        if (volSliderRect.Width <= 4f) return;
        float lx = clientX / dpi;
        float pad = 7f;
        float frac = (lx - (volSliderRect.X + pad)) / Math.Max(1f, volSliderRect.Width - pad * 2f);
        int vol = Math.Max(0, Math.Min(100, (int)Math.Round(frac * 100f)));
        bool changed = vol != current.Volume;
        current.Volume = vol;
        if (commit)
        {
            if (VolumeChanged != null) VolumeChanged(vol);
            MarkStaticDirty();
        }
        else if (changed)
        {
            if (VolumeLiveChanged != null) VolumeLiveChanged(vol);
            MarkStaticDirty();
        }
    }

    void AddZone(RectangleF r, string tag, int index)
    {
        zones.Add(new HitZone { Rect = r, Tag = tag, Index = index });
    }

    bool IsHover(string tag, int index)
    {
        return hoverTag == tag && hoverIndex == index;
    }

    void GetThemeColors(bool darkMode, int theme,
        out Color bg, out Color titleBg, out Color stagePane, out Color card, out Color cardHover,
        out Color border, out Color accent, out Color accentSoft, out Color accentInk, out Color accentText,
        out Color teal, out Color tealSoft, out Color tealInk, out Color ink, out Color muted)
    {
        teal = darkMode ? Color.FromArgb(15, 118, 110) : Color.FromArgb(13, 148, 136);
        tealSoft = darkMode ? Color.FromArgb(24, 62, 62) : Color.FromArgb(232, 250, 248);
        tealInk = Color.White;

        if (theme == 1) // Red Yarn (#C23A54)
        {
            bg = darkMode ? Color.FromArgb(30, 22, 27) : Color.FromArgb(251, 243, 236);
            titleBg = darkMode ? Color.FromArgb(38, 28, 34) : Color.FromArgb(255, 250, 246);
            stagePane = darkMode ? Color.FromArgb(34, 25, 31) : Color.FromArgb(244, 234, 224);
            card = darkMode ? Color.FromArgb(46, 35, 42) : Color.FromArgb(255, 253, 251);
            cardHover = darkMode ? Color.FromArgb(62, 46, 56) : Color.FromArgb(255, 242, 245);
            border = darkMode ? Color.FromArgb(78, 58, 68) : Color.FromArgb(228, 212, 206);
            accent = darkMode ? Color.FromArgb(222, 86, 112) : Color.FromArgb(194, 58, 84);
            accentSoft = darkMode ? Color.FromArgb(76, 34, 46) : Color.FromArgb(254, 232, 237);
            accentInk = Color.White;
            accentText = darkMode ? Color.FromArgb(255, 184, 198) : Color.FromArgb(150, 32, 56);
            ink = darkMode ? Color.FromArgb(246, 238, 238) : Color.FromArgb(42, 28, 32);
            muted = darkMode ? Color.FromArgb(174, 154, 162) : Color.FromArgb(124, 102, 108);
        }
        else if (theme == 2) // Golden Cat (#E5B437)
        {
            bg = darkMode ? Color.FromArgb(28, 26, 22) : Color.FromArgb(255, 250, 236);
            titleBg = darkMode ? Color.FromArgb(36, 34, 28) : Color.FromArgb(255, 253, 245);
            stagePane = darkMode ? Color.FromArgb(32, 30, 25) : Color.FromArgb(247, 238, 212);
            card = darkMode ? Color.FromArgb(44, 41, 34) : Color.FromArgb(255, 254, 249);
            cardHover = darkMode ? Color.FromArgb(58, 53, 42) : Color.FromArgb(255, 247, 220);
            border = darkMode ? Color.FromArgb(74, 68, 54) : Color.FromArgb(226, 214, 178);
            accent = Color.FromArgb(229, 180, 55);
            accentSoft = darkMode ? Color.FromArgb(68, 56, 28) : Color.FromArgb(254, 243, 205);
            accentInk = Color.FromArgb(30, 24, 14);
            accentText = darkMode ? Color.FromArgb(252, 218, 108) : Color.FromArgb(126, 84, 6);
            ink = darkMode ? Color.FromArgb(246, 242, 232) : Color.FromArgb(38, 32, 22);
            muted = darkMode ? Color.FromArgb(172, 164, 144) : Color.FromArgb(118, 108, 86);
        }
        else // Warm Amber (default)
        {
            bg = darkMode ? Color.FromArgb(26, 25, 32) : Color.FromArgb(248, 246, 241);
            titleBg = darkMode ? Color.FromArgb(34, 32, 42) : Color.FromArgb(255, 253, 250);
            stagePane = darkMode ? Color.FromArgb(30, 28, 37) : Color.FromArgb(242, 239, 233);
            card = darkMode ? Color.FromArgb(40, 38, 49) : Color.FromArgb(255, 254, 252);
            cardHover = darkMode ? Color.FromArgb(52, 49, 64) : Color.FromArgb(255, 247, 239);
            border = darkMode ? Color.FromArgb(66, 62, 78) : Color.FromArgb(224, 217, 208);
            accent = darkMode ? Color.FromArgb(242, 152, 74) : Color.FromArgb(234, 126, 54);
            accentSoft = darkMode ? Color.FromArgb(66, 48, 38) : Color.FromArgb(255, 240, 224);
            accentInk = darkMode ? Color.FromArgb(28, 22, 16) : Color.White;
            accentText = darkMode ? Color.FromArgb(252, 184, 118) : Color.FromArgb(148, 66, 18);
            ink = darkMode ? Color.FromArgb(242, 239, 236) : Color.FromArgb(44, 38, 35);
            muted = darkMode ? Color.FromArgb(164, 158, 174) : Color.FromArgb(120, 110, 102);
        }
    }

    void DrawStageContents(Graphics g, bool darkMode, bool isSnapshot = false)
    {
        Color bg, titleBg, stagePane, card, cardHover, border, accent, accentSoft, accentInk, accentText, teal, tealSoft, tealInk, ink, muted;
        GetThemeColors(darkMode, current.Theme, out bg, out titleBg, out stagePane, out card, out cardHover, out border, out accent, out accentSoft, out accentInk, out accentText, out teal, out tealSoft, out tealInk, out ink, out muted);

        RectangleF stageR = StageLogicalRect;
        if (stageClipPath == null) stageClipPath = RoundedRect(stageR, 18f);
        using (var bgBr = new SolidBrush(card)) g.FillPath(bgBr, stageClipPath);
        using (var rimPen = new Pen(stageDragging ? accent : border, stageDragging ? 1.5f : 1.15f)) g.DrawPath(rimPen, stageClipPath);

        if (previewCat == null) previewCat = new Cat(2);
        if (stageReset) StepPreview(1.0, .016);

        var st = g.Save();
        g.SetClip(stageClipPath, CombineMode.Intersect);

        // Live Direct3D 11 GPU Superhero Power effects behind the 3D character!
        if (!previewPower.Empty)
        {
            List<SparkGpu> sparks = previewPower.CollectSparks(Characters.Get(current.Coat), 1.18f);
            if (sparks.Count > 0)
            {
                int sw = (int)Math.Ceiling(stageR.Width);
                int sh = (int)Math.Ceiling(stageR.Height);
                D3D11SparkRenderer.Shared.CompositeOntoGraphics(sparks, 0f, 0f, sw, sh, g, stageR.X, stageR.Y);
            }
        }

        g.TranslateTransform(stageR.X + stageR.Width * .5f, stageR.Y + stageR.Height * .77f);
        g.ScaleTransform(1.24f, 1.24f);
        Posture drawPose = previewKitten.pose;
        drawPose.yaw += stageYawOffset;
        double stageTime = isSnapshot ? 0.5 : watch.Elapsed.TotalSeconds;
        previewCat.Draw(g, current.Coat, drawPose, stageTime, current.ShowBones, current.Lang, current.Theme, CurrentLook());
        g.Restore(st);
    }

    void RenderStaticTo(Graphics g, bool darkMode, bool recordZones)
    {
        if (recordZones) zones.Clear();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

        Locale loc = Locale.Get(current.Lang);
        EnsureFonts(loc.FontFamily ?? "Segoe UI");

        Color bg, titleBg, stagePane, card, cardHover, border, accent, accentSoft, accentInk, accentText, teal, tealSoft, tealInk, ink, muted;
        GetThemeColors(darkMode, current.Theme, out bg, out titleBg, out stagePane, out card, out cardHover, out border, out accent, out accentSoft, out accentInk, out accentText, out teal, out tealSoft, out tealInk, out ink, out muted);
        Color danger = Color.FromArgb(222, 78, 78);

        using (var bgB = new SolidBrush(bg)) g.FillRectangle(bgB, 0, 0, LogicalW, LogicalH);

        using (var inkB = new SolidBrush(ink))
        using (var mutedB = new SolidBrush(muted))
        {
            // 1. Top Title Bar with Live Round Character-Head Badge + 3-Theme Dots
            using (var tb = new SolidBrush(titleBg)) g.FillRectangle(tb, 0, 0, LogicalW, TitleH);
            using (var sep = new Pen(border, 1f)) g.DrawLine(sep, 0, TitleH, LogicalW, TitleH);

            Bitmap headBadge = GetRoundBadge(current.Coat);
            g.DrawImage(headBadge, 14f, (TitleH - 30f) * .5f, 30f, 30f);

            SizeF titleSz = g.MeasureString(loc.StudioTitle, titleFont);
            g.DrawString(loc.StudioTitle, titleFont, inkB, new RectangleF(50, 0, titleSz.Width + 8, TitleH), fmtL);

            float badgeX = 50 + titleSz.Width + 8;
            string studioKey = Hotkeys.Text(Hotkeys.Studio).Replace(" ", "");
            var badgeR = new RectangleF(badgeX, (TitleH - 22) * .5f, Math.Max(52, g.MeasureString(studioKey, badgeFont).Width + 12), 22);
            FillRound(g, badgeR, 7f, stagePane, border, 1f);
            g.DrawString(studioKey, badgeFont, mutedB, badgeR, fmtC);

            // 3 compact Theme Switcher dots right in the title bar
            float dotStartX = badgeR.Right + 14f;
            for (int t = 0; t < 3; t++)
            {
                var dr = new RectangleF(dotStartX + t * 24f, (TitleH - 18f) * .5f, 18f, 18f);
                bool tSel = current.Theme == t, tHov = IsHover("theme", t);
                using (var db = new SolidBrush(ThemeSwatches[t]))
                    g.FillEllipse(db, dr.X + 2f, dr.Y + 2f, 14f, 14f);
                if (tSel || tHov)
                    using (var dp = new Pen(tSel ? ink : muted, tSel ? 1.8f : 1.1f))
                        g.DrawEllipse(dp, dr.X, dr.Y, 18f, 18f);
                if (recordZones) AddZone(new RectangleF(dr.X - 3f, dr.Y - 3f, 24f, 24f), "theme", t);
            }

            // Hide (X) button
            var closeR = new RectangleF(LogicalW - 44, (TitleH - 30) * .5f, 30, 30);
            bool cHov = IsHover("hide", 0);
            FillRound(g, closeR, 9f, cHov ? cardHover : Color.Transparent, cHov ? border : Color.Transparent, 1f);
            using (var cp = new Pen(cHov ? ink : muted, 1.7f) { StartCap = LineCap.Round })
            {
                g.DrawLine(cp, closeR.X + 9.5f, closeR.Y + 9.5f, closeR.Right - 9.5f, closeR.Bottom - 9.5f);
                g.DrawLine(cp, closeR.Right - 9.5f, closeR.Y + 9.5f, closeR.X + 9.5f, closeR.Bottom - 9.5f);
            }
            if (recordZones) AddZone(closeR, "hide", 0);

            // Pause/Resume pill button
            string pauseTxt = current.Paused ? loc.Resume : loc.Pause;
            float pauseW = Math.Max(84f, g.MeasureString(pauseTxt, btnFont).Width + 24f);
            var pauseR = new RectangleF(closeR.X - 10 - pauseW, (TitleH - 30) * .5f, pauseW, 30);
            bool pHov = IsHover("pause", 0);
            FillRound(g, pauseR, 15f, current.Paused ? accent : pHov ? cardHover : bg, current.Paused || pHov ? accent : border, 1.15f);
            using (var pb = new SolidBrush(current.Paused ? accentInk : ink))
                g.DrawString(pauseTxt, btnFont, pb, pauseR, fmtC);
            if (recordZones) AddZone(pauseR, "pause", 0);

            // Cursor Only pill button
            string hidePetTxt = current.HidePet ? loc.CursorOnlyShowBtn : loc.CursorOnlyBtn;
            float hpW = Math.Max(100f, g.MeasureString(hidePetTxt, btnFont).Width + 24f);
            var hpR = new RectangleF(pauseR.X - 8 - hpW, (TitleH - 30) * .5f, hpW, 30);
            bool hpHov = IsHover("hidePet", 0);
            FillRound(g, hpR, 15f, current.HidePet ? teal : hpHov ? cardHover : bg, current.HidePet || hpHov ? teal : border, 1.15f);
            using (var hpb = new SolidBrush(current.HidePet ? tealInk : ink))
                g.DrawString(hidePetTxt, btnFont, hpb, hpR, fmtC);
            if (recordZones) AddZone(hpR, "hidePet", 0);

            // 2. Left Live 3D Stage Chrome
            using (var sp = new SolidBrush(stagePane)) g.FillRectangle(sp, 0, TitleH + 1, LeftW, LogicalH - TitleH - 1);
            using (var sep = new Pen(border, 1f)) g.DrawLine(sep, LeftW, TitleH, LeftW, LogicalH);

            float lx = 20, lwPane = LeftW - 40;
            g.DrawString(loc.StageTitle, secFont, mutedB, new RectangleF(lx, TitleH + 12, lwPane * .46f, 20), fmtL);
            g.DrawString(loc.StageDragHint, noteFont, mutedB, new RectangleF(lx + lwPane * .36f, TitleH + 12, lwPane * .64f, 20), fmtR);

            RectangleF stageR = StageLogicalRect;
            if (recordZones) AddZone(stageR, "stage", 0);

            g.DrawString(loc.Coats[current.Coat], nameFont, inkB, new RectangleF(lx, stageR.Bottom + 10, lwPane, 22), fmtC);
            string actionTxt = "";
            if (currentActionIdx >= 0)
            {
                if (currentActionIsQuick && currentActionIdx < loc.QuickChips.Length) actionTxt = loc.QuickChips[currentActionIdx];
                else if (!currentActionIsQuick && currentActionIdx < loc.StudioActions.Length) actionTxt = loc.StudioActions[currentActionIdx];
            }
            string statusLine = showcaseActive ? ("▶ " + loc.ShowcaseBtn + (string.IsNullOrEmpty(actionTxt) ? "" : (" · " + actionTxt)))
                              : !string.IsNullOrEmpty(actionTxt) ? actionTxt
                              : current.Paused ? loc.PausedNote
                              : current.HidePet ? loc.CursorOnlyNote
                              : loc.RunningNote;
            using (var stB = new SolidBrush(current.HidePet && !current.Paused ? (darkMode ? Color.FromArgb(94, 234, 212) : teal) : muted))
                g.DrawString(statusLine, subFont, stB, new RectangleF(lx, stageR.Bottom + 34, lwPane, 18), fmtC);

            // 2x2 Quick Chips: Wash | Play Toy | 3 Swats | 3D Bones
            float chipY = stageR.Bottom + 60, chipGap = 8f, chipW = (lwPane - chipGap) / 2f, chipH = 34f;
            for (int i = 0; i < 4; i++)
            {
                int col = i % 2, row = i / 2;
                var cr = new RectangleF(lx + col * (chipW + chipGap), chipY + row * (chipH + chipGap), chipW, chipH);
                bool isBones = i == 3;
                bool active = isBones && current.ShowBones;
                bool hov = IsHover(isBones ? "showBones" : "quick", isBones ? 0 : i);
                Color cFill = active ? teal : hov ? (isBones ? tealSoft : accentSoft) : card;
                Color cBorder = active || (isBones && hov) ? teal : hov ? accent : border;
                Color cInk = active ? tealInk : hov ? (isBones ? (darkMode ? Color.FromArgb(94, 234, 212) : teal) : accentText) : ink;
                FillRound(g, cr, 10f, cFill, cBorder, active ? 1.4f : 1.1f);
                using (var cb = new SolidBrush(cInk))
                    g.DrawString(loc.QuickChips[i], chipFont, cb, cr, fmtC);
                if (recordZones) AddZone(cr, isBones ? "showBones" : "quick", isBones ? 0 : i);
            }

            // Throwable Physics Yarn Ball button (disabled visually & interactively when Paused or HidePet)
            var yarnBtnR = new RectangleF(lx, LogicalH - 96, lwPane, 36);
            bool ybEnabled = !current.Paused && !current.HidePet;
            bool ybHov = ybEnabled && IsHover("throwYarn", 0);
            bool ybActive = ybEnabled && current.YarnBallOut;
            FillRound(g, yarnBtnR, 11f, !ybEnabled ? stagePane : ybActive ? accent : ybHov ? accentSoft : card, ybActive || ybHov ? accent : border, ybActive ? 1.5f : 1.1f);
            string ybText = ybActive ? loc.PutYarnBtn : loc.ThrowYarnBtn;
            Color ybInk = !ybEnabled ? muted : ybActive ? accentInk : ybHov ? accentText : ink;
            SizeF ybSz = g.MeasureString(ybText, btnFont);
            float ybGroupW = 22f + ybSz.Width;
            float ybStartX = yarnBtnR.X + (yarnBtnR.Width - ybGroupW) * .5f;
            DrawYarnIcon(g, ybStartX + 7f, yarnBtnR.Y + yarnBtnR.Height * .5f, !ybEnabled ? muted : ybActive ? accentInk : accent);
            using (var ybb = new SolidBrush(ybInk))
                g.DrawString(ybText, btnFont, ybb, new RectangleF(ybStartX + 22f, yarnBtnR.Y, ybSz.Width + 8f, yarnBtnR.Height), fmtL);
            if (recordZones && ybEnabled) AddZone(yarnBtnR, "throwYarn", 0);

            // Quit button
            var quitR = new RectangleF(lx, LogicalH - 50, lwPane, 34);
            bool qHov = IsHover("quit", 0);
            FillRound(g, quitR, 11f, qHov ? danger : card, qHov ? danger : border, 1.1f);
            Color qInk = qHov ? Color.White : muted;
            SizeF qTextSz = g.MeasureString(loc.Quit, chipFont);
            float qGroupW = 18 + qTextSz.Width;
            float qStartX = quitR.X + (quitR.Width - qGroupW) * .5f;
            using (var qp = new Pen(qInk, 1.6f) { StartCap = LineCap.Round })
            {
                float qx = qStartX + 6, qy = quitR.Y + quitR.Height * .5f;
                g.DrawArc(qp, qx - 5, qy - 5, 10, 10, -55, 290);
                g.DrawLine(qp, qx, qy - 6.4f, qx, qy - 1);
            }
            using (var qb = new SolidBrush(qInk))
                g.DrawString(loc.Quit, chipFont, qb, new RectangleF(qStartX + 18, quitR.Y, qTextSz.Width + 6, quitR.Height), fmtL);
            if (recordZones) AddZone(quitR, "quit", 0);

            // 3. Right Tabbed Control Area
            float rx = LeftW + 20, rw = LogicalW - LeftW - 40;
            var tabBarR = new RectangleF(rx, TitleH + 12, rw, 40);
            FillRound(g, tabBarR, 13f, stagePane, border, 1f);

            string[] tabLabels = { loc.TabLook, loc.TabCursor, loc.TabActions, loc.TabSettings, loc.TabTools, loc.TabSupport };
            float[] tabTextW = new float[tabLabels.Length];
            float tabSumW = 0f;
            for (int i = 0; i < tabLabels.Length; i++)
            {
                tabTextW[i] = g.MeasureString(tabLabels[i], tabFont).Width;
                tabSumW += tabTextW[i];
            }
            float txTab = tabBarR.X + 4f;
            float tabAvail = rw - 8f;
            float tabExtra = tabAvail - tabSumW;
            for (int i = 0; i < tabLabels.Length; i++)
            {
                float twi = tabExtra >= 0f
                    ? (tabTextW[i] + tabExtra / tabLabels.Length)
                    : (tabAvail * (tabTextW[i] / Math.Max(1f, tabSumW)));
                if (i == tabLabels.Length - 1) twi = (tabBarR.X + 4f + tabAvail) - txTab;
                var tr = new RectangleF(txTab, tabBarR.Y + 4, twi, 32);
                txTab += twi;
                bool active = activeTab == i, hov = IsHover("tab", i);
                if (active) FillRound(g, tr, 10f, accent, accent, 0);
                else if (hov) FillRound(g, tr, 10f, cardHover, Color.Transparent, 0);
                using (var tb = new SolidBrush(active ? accentInk : hov ? ink : muted))
                    g.DrawString(tabLabels[i], tabFont, tb, tr, fmtC);
                if (recordZones) AddZone(tr, "tab", i);
            }

            float contentY = tabBarR.Bottom + 12;
            if (activeTab == 3)
            {
                var setPageBar = new RectangleF(rx, contentY - 4, rw, 34);
                FillRound(g, setPageBar, 11f, stagePane, border, 1f);
                string[] setPages = { loc.SettingsPageGeneral, loc.SettingsPageLanguages + " (" + Locale.Count + ")", loc.SettingsPageHotkeys };
                float spW = (rw - 8f) / 3f;
                for (int i = 0; i < 3; i++)
                {
                    var pr = new RectangleF(setPageBar.X + 4 + i * spW, setPageBar.Y + 4, spW, 26);
                    bool act = activeSettingsPage == i, hov = IsHover("setPage", i);
                    if (act) FillRound(g, pr, 8f, card, accent, 1.3f);
                    else if (hov) FillRound(g, pr, 8f, cardHover, Color.Transparent, 0);
                    using (var pb = new SolidBrush(act ? accentText : hov ? ink : muted))
                        g.DrawString(setPages[i], chipFont, pb, pr, fmtC);
                    if (recordZones) AddZone(pr, "setPage", i);
                }
                contentY = setPageBar.Bottom + 8;
            }

            if (activeTab == 0)
            {
                // Tab 0 (y = 114..640, bottom margin 16px):
                // 1. 5-Group filter bar (114..146, h=32) with dynamic text-measured proportional pill widths
                var grpBar = new RectangleF(rx, contentY - 4f, rw, 32f);
                FillRound(g, grpBar, 11f, stagePane, border, 1f);
                int gTotal = Characters.GroupTotal;
                float[] gTextW = new float[gTotal];
                float gSumW = 0f;
                for (int gIdx = 0; gIdx < gTotal; gIdx++)
                {
                    gTextW[gIdx] = g.MeasureString(loc.GroupNames[gIdx], chipFont).Width;
                    gSumW += gTextW[gIdx];
                }
                float gx = grpBar.X + 4f;
                float gAvail = rw - 8f;
                float gExtra = gAvail - gSumW;
                for (int gIdx = 0; gIdx < gTotal; gIdx++)
                {
                    float gw = gExtra >= 0f
                        ? (gTextW[gIdx] + gExtra / gTotal)
                        : (gAvail * (gTextW[gIdx] / Math.Max(1f, gSumW)));
                    if (gIdx == gTotal - 1) gw = (grpBar.X + 4f + gAvail) - gx;
                    var gr = new RectangleF(gx, grpBar.Y + 4f, gw, 24f);
                    gx += gw;
                    bool gAct = activeGroup == gIdx, gHov = IsHover("group", gIdx);
                    if (gAct) FillRound(g, gr, 8f, card, accent, 1.3f);
                    else if (gHov) FillRound(g, gr, 8f, cardHover, Color.Transparent, 0);
                    using (var gb = new SolidBrush(gAct ? accentText : gHov ? ink : muted))
                        g.DrawString(loc.GroupNames[gIdx], chipFont, gb, gr, fmtC);
                    if (recordZones) AddZone(gr, "group", gIdx);
                }

                // 2. Character grid (152..351, ch=46, rGap=5): 2x4 for <=8 chars, 3x4 compact for 12 Heroes!
                int[] members = Characters.GroupMembers[activeGroup];
                int gCount = members.Length;
                bool grid3Col = gCount > 8;
                int gCols = grid3Col ? 3 : 2;
                float cy = grpBar.Bottom + 6f, cGap = grid3Col ? 6f : 10f, rGap = 5f;
                float cw = (rw - cGap * (gCols - 1)) / gCols, ch = 46f;
                float thumbSz = grid3Col ? 34f : 38f;
                for (int slot = 0; slot < gCount; slot++)
                {
                    int charId = members[slot];
                    int col = slot % gCols, row = slot / gCols;
                    var cr = new RectangleF(rx + col * (cw + cGap), cy + row * (ch + rGap), cw, ch);
                    bool sel = current.Coat == charId, hov = IsHover("coat", charId);
                    FillRound(g, cr, 10f, sel ? accentSoft : hov ? cardHover : card, sel ? accent : hov ? accent : border, sel ? 1.8f : 1.05f);
                    Bitmap thumb = GetMiniThumb(charId);
                    float txPad = grid3Col ? 5f : 7f;
                    g.DrawImage(thumb, cr.X + txPad, cr.Y + (ch - thumbSz) * .5f, thumbSz, thumbSz);
                    float textX = cr.X + txPad + thumbSz + (grid3Col ? 3f : 6f);
                    float textW = cr.Right - textX - 4f;
                    string label = loc.Coats[charId];
                    Color mainInk = sel ? (darkMode ? Color.White : accentText) : ink;
                    if (grid3Col)
                    {
                        int paren = label.IndexOf(" (", StringComparison.Ordinal);
                        if (paren > 0 && label.EndsWith(")", StringComparison.Ordinal))
                        {
                            string mainName = label.Substring(0, paren);
                            string elemTag = label.Substring(paren + 2, label.Length - paren - 3);
                            using (var tb = new SolidBrush(mainInk))
                                g.DrawString(mainName, chipFont, tb, new RectangleF(textX, cr.Y + 4f, textW, 19f), fmtL);
                            using (var sb = new SolidBrush(sel ? (darkMode ? Color.FromArgb(236, 228, 220) : accentText) : muted))
                                g.DrawString(elemTag, noteFont, sb, new RectangleF(textX, cr.Y + 23f, textW, 18f), fmtL);
                        }
                        else
                        {
                            Font useF = g.MeasureString(label, chipFont).Width <= textW ? chipFont : tinyFont;
                            using (var tb = new SolidBrush(mainInk))
                                g.DrawString(label, useF, tb, new RectangleF(textX, cr.Y, textW, ch), fmtL);
                        }
                    }
                    else
                    {
                        using (var tb = new SolidBrush(mainInk))
                            g.DrawString(label, itemFont, tb, new RectangleF(textX, cr.Y, textW, ch), fmtL);
                    }
                    if (recordZones) AddZone(cr, "coat", charId);
                }

                // 3. GPU Superhero Power selector: 2-row x 7-pill bar for all 14 options (357..420)
                float py = cy + 4 * ch + 3 * rGap + 6f;
                using (var sep = new Pen(border, 1f)) g.DrawLine(sep, rx, py - 3f, rx + rw, py - 3f);
                PowerKind effP = Characters.EffectivePower(current.Coat, current.PowerOverride);
                g.DrawString(loc.PowerSection, secFont, mutedB, new RectangleF(rx, py, rw * 0.68f, 16f), fmtL);
                g.DrawString(D3D11SparkRenderer.Shared.IsGpuHardware ? "GPU D3D11" : "D3D11", tinyFont, mutedB, new RectangleF(rx + rw * 0.68f, py, rw * 0.32f, 16f), fmtR);

                var powBar = new RectangleF(rx, py + 17f, rw, 46f);
                FillRound(g, powBar, 10f, stagePane, border, 1f);
                int pCols = 7;
                float pwChip = (rw - 8f) / pCols;
                float phChip = 19f, pRowGap = 2f;
                for (int i = 0; i < Characters.PowerOverrideCount; i++)
                {
                    int pCol = i % pCols, pRow = i / pCols;
                    var pr = new RectangleF(powBar.X + 4f + pCol * pwChip, powBar.Y + 3f + pRow * (phChip + pRowGap), pwChip, phChip);
                    bool sel = current.PowerOverride == i, hov = IsHover("power", i);
                    if (sel) FillRound(g, pr, 6f, accent, accent, 0);
                    else if (hov) FillRound(g, pr, 6f, cardHover, Color.Transparent, 0);
                    using (var pb = new SolidBrush(sel ? accentInk : (i == 0 && effP != PowerKind.None) ? accentText : ink))
                        g.DrawString(loc.PowerNames[i], tinyFont, pb, pr, fmtC);
                    var pHit = new RectangleF(pr.X, pRow == 0 ? (powBar.Y - 1f) : (powBar.Y + 23f), pr.Width, 24f);
                    if (recordZones) AddZone(pHit, "power", i);
                }

                // 4. Size section + Random Dice + 5-Size bar (425..476)
                float sy = powBar.Bottom + 5f;
                g.DrawString(loc.SizeSection, secFont, mutedB, new RectangleF(rx, sy, rw - 130f, 20f), fmtL);

                var randR = new RectangleF(rx + rw - 118f, sy - 1f, 118f, 21f);
                bool rHov = IsHover("randomCoat", 0);
                FillRound(g, randR, 7.5f, rHov ? accentSoft : card, rHov ? accent : border, rHov ? 1.3f : 1.05f);
                float dx = randR.X + 15f, dy = randR.Y + 10.5f;
                Color dCol = rHov ? accentText : muted;
                using (var dp = new Pen(dCol, 1.35f))
                using (var dr = RoundedRect(new RectangleF(dx - 5.2f, dy - 5.2f, 10.4f, 10.4f), 2.4f))
                    g.DrawPath(dp, dr);
                using (var db = new SolidBrush(dCol))
                {
                    g.FillEllipse(db, dx - 3.1f, dy - 3.1f, 1.9f, 1.9f);
                    g.FillEllipse(db, dx + 1.3f, dy - 3.1f, 1.9f, 1.9f);
                    g.FillEllipse(db, dx - 0.9f, dy - 0.9f, 1.9f, 1.9f);
                    g.FillEllipse(db, dx - 3.1f, dy + 1.3f, 1.9f, 1.9f);
                    g.FillEllipse(db, dx + 1.3f, dy + 1.3f, 1.9f, 1.9f);
                }
                using (var tb = new SolidBrush(rHov ? accentText : ink))
                    g.DrawString(loc.RandomCoat, chipFont, tb, new RectangleF(randR.X + 27f, randR.Y, randR.Width - 31f, 21f), fmtL);
                if (recordZones) AddZone(new RectangleF(randR.X, sy - 2f, randR.Width, 24f), "randomCoat", 0);

                var sizeBarR = new RectangleF(rx, sy + 22f, rw, 29f);
                FillRound(g, sizeBarR, 10f, stagePane, border, 1f);
                int szCount = loc.Sizes.Length;
                float sw = (rw - 8f) / (float)szCount;
                for (int i = 0; i < szCount; i++)
                {
                    var sr = new RectangleF(sizeBarR.X + 4f + i * sw, sizeBarR.Y + 3.5f, sw, 22f);
                    bool sel = current.Size == i, hov = IsHover("size", i);
                    if (sel) FillRound(g, sr, 7f, accent, accent, 0);
                    else if (hov) FillRound(g, sr, 7f, cardHover, Color.Transparent, 0);
                    using (var sb = new SolidBrush(sel ? accentInk : ink))
                        g.DrawString(loc.Sizes[i], chipFont, sb, sr, fmtC);
                    if (recordZones) AddZone(new RectangleF(sr.X, sizeBarR.Y, sr.Width, sizeBarR.Height), "size", i);
                }

                // 5. Look Studio Card (482..640, h=158, bottom margin 16px):
                //    Shading 3-pill + Outline 4-pill + 3 Rotating Coat Pattern Preview Cards + Fur / Mark / Eye rows
                var lookCard = new RectangleF(rx, sizeBarR.Bottom + 6f, rw, 158f);
                FillRound(g, lookCard, 12f, card, border, 1.05f);

                // Row 1 (y+5..30, h=25): Shading 3-pill (212px) + Outline 4-pill
                var shBar = new RectangleF(lookCard.X + 10f, lookCard.Y + 5f, 212f, 25f);
                FillRound(g, shBar, 8.5f, stagePane, border, 1f);
                float shW = (shBar.Width - 6f) / 3f;
                for (int i = 0; i < 3; i++)
                {
                    var sr = new RectangleF(shBar.X + 3f + i * shW, shBar.Y + 3f, shW, 19f);
                    bool sel = current.ShadingMode == i, hov = IsHover("shading", i);
                    if (sel) FillRound(g, sr, 6f, accent, accent, 0);
                    else if (hov) FillRound(g, sr, 6f, cardHover, Color.Transparent, 0);
                    using (var sb = new SolidBrush(sel ? accentInk : ink))
                        g.DrawString(loc.ShadingNames[i], tinyFont, sb, sr, fmtC);
                    if (recordZones) AddZone(new RectangleF(sr.X, shBar.Y, sr.Width, shBar.Height), "shading", i);
                }

                var olBar = new RectangleF(shBar.Right + 8f, lookCard.Y + 5f, rw - 240f, 25f);
                FillRound(g, olBar, 8.5f, stagePane, border, 1f);
                float olW = (olBar.Width - 6f) / 4f;
                for (int i = 0; i < 4; i++)
                {
                    var or = new RectangleF(olBar.X + 3f + i * olW, olBar.Y + 3f, olW, 19f);
                    bool sel = current.OutlineStyle == i, hov = IsHover("outline", i);
                    if (sel) FillRound(g, or, 6f, teal, teal, 0);
                    else if (hov) FillRound(g, or, 6f, cardHover, Color.Transparent, 0);
                    using (var ob = new SolidBrush(sel ? tealInk : ink))
                        g.DrawString(loc.OutlineNames[i], tinyFont, ob, or, fmtC);
                    if (recordZones) AddZone(new RectangleF(or.X, olBar.Y, or.Width, olBar.Height), "outline", i);
                }

                // Row 2 (y+34..78, h=44): Coat Pattern Variant selector (3 yaw-synced 3D portrait cards)
                float rowVarY = lookCard.Y + 34f;
                g.DrawString(loc.LookPatternLabel, tinyFont, mutedB, new RectangleF(lookCard.X + 12f, rowVarY, 64f, 44f), fmtL);
                float vcStartX = lookCard.X + 80f;
                float vcGap = 7f;
                float vcW = (rw - 90f - vcGap * 2f) / 3f;
                float vcH = 44f;
                variantStripRect = new RectangleF(vcStartX - 2f, rowVarY - 2f, rw - 86f, vcH + 4f);
                int curVar = current.CoatVariant >= 0 && current.CoatVariant < Characters.CoatVariantCount ? current.CoatVariant : 0;
                for (int v = 0; v < Characters.CoatVariantCount; v++)
                {
                    var vr = new RectangleF(vcStartX + v * (vcW + vcGap), rowVarY, vcW, vcH);
                    bool sel = curVar == v, hov = IsHover("coatVariant", v);
                    FillRound(g, vr, 9f, sel ? accentSoft : hov ? cardHover : stagePane, sel || hov ? accent : border, sel ? 1.6f : 1f);
                    var thumbR = new RectangleF(vr.X + 4f, vr.Y + 4f, 36f, 36f);
                    variantThumbRects[v] = thumbR;
                    FillRound(g, thumbR, 7f, card, sel ? accent : border, sel ? 0.95f : 0.75f);
                    string vLabel = loc.GetCoatVariantLabel(current.Coat, v);
                    using (var vb = new SolidBrush(sel ? (darkMode ? Color.White : accentText) : ink))
                        g.DrawString(vLabel, tinyFont, vb, new RectangleF(vr.X + 43f, vr.Y, vr.Width - 46f, vcH), fmtL);
                    if (recordZones) AddZone(vr, "coatVariant", v);
                }

                // Row 3 (y+83..104, h=21): Fur label + Reset + 6 swatches + custom picker
                float rowFurY = lookCard.Y + 83f;
                g.DrawString(loc.LookFurLabel, tinyFont, mutedB, new RectangleF(lookCard.X + 12f, rowFurY, 64f, 21f), fmtL);
                var furResR = new RectangleF(lookCard.X + 80f, rowFurY, 52f, 20f);
                bool furDef = current.CustomFurRgb < 0;
                bool frHov = IsHover("furReset", 0);
                FillRound(g, furResR, 6.5f, furDef ? accentSoft : frHov ? cardHover : stagePane, furDef || frHov ? accent : border, furDef ? 1.3f : 1f);
                using (var fb = new SolidBrush(furDef ? accentText : ink))
                    g.DrawString(loc.LookResetBtn, tinyFont, fb, furResR, fmtC);
                if (recordZones) AddZone(new RectangleF(furResR.X, rowFurY - 2f, furResR.Width, 24f), "furReset", 0);

                float fswX = furResR.Right + 10f;
                bool furMatchedPreset = false;
                for (int i = 0; i < FurSwatches.Length; i++)
                {
                    var swR = new RectangleF(fswX + i * 26f, rowFurY, 20f, 20f);
                    bool sel = !furDef && current.CustomFurRgb == FurSwatches[i];
                    if (sel) furMatchedPreset = true;
                    bool hov = IsHover("furSwatch", i);
                    int rgb = FurSwatches[i];
                    Color sc = Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
                    int swLuma = ((rgb >> 16) & 255) * 3 + ((rgb >> 8) & 255) * 6 + (rgb & 255);
                    Color swBorder = sel ? accent : hov ? ink : (darkMode && swLuma < 750) ? Color.FromArgb(132, 126, 148) : (!darkMode && swLuma > 2250) ? Color.FromArgb(182, 174, 164) : border;
                    using (var sb = new SolidBrush(sc)) g.FillEllipse(sb, swR.X + 2.5f, swR.Y + 2.5f, 15f, 15f);
                    using (var sp = new Pen(swBorder, sel ? 1.9f : 1.1f))
                        g.DrawEllipse(sp, swR.X + 1f, swR.Y + 1f, 18f, 18f);
                    if (recordZones) AddZone(new RectangleF(swR.X - 2f, rowFurY - 2f, 24f, 24f), "furSwatch", i);
                }
                var furPickR = new RectangleF(fswX + FurSwatches.Length * 26f + 6f, rowFurY, 34f, 20f);
                DrawColorWheelButton(g, furPickR, current.CustomFurRgb, !furDef && !furMatchedPreset, IsHover("furPicker", 0), stagePane, cardHover, border, accent);
                if (recordZones) AddZone(new RectangleF(furPickR.X, rowFurY - 2f, furPickR.Width, 24f), "furPicker", 0);

                // Row 4 (y+107..128, h=21): Mark label + Reset + 6 swatches + custom picker
                float rowMarkY = lookCard.Y + 107f;
                g.DrawString(loc.LookMarkLabel, tinyFont, mutedB, new RectangleF(lookCard.X + 12f, rowMarkY, 64f, 21f), fmtL);
                var markResR = new RectangleF(lookCard.X + 80f, rowMarkY, 52f, 20f);
                bool markDef = current.CustomMarkRgb < 0;
                bool mrHov = IsHover("markReset", 0);
                FillRound(g, markResR, 6.5f, markDef ? accentSoft : mrHov ? cardHover : stagePane, markDef || mrHov ? accent : border, markDef ? 1.3f : 1f);
                using (var mb = new SolidBrush(markDef ? accentText : ink))
                    g.DrawString(loc.LookResetBtn, tinyFont, mb, markResR, fmtC);
                if (recordZones) AddZone(new RectangleF(markResR.X, rowMarkY - 2f, markResR.Width, 24f), "markReset", 0);

                float mswX = markResR.Right + 10f;
                bool markMatchedPreset = false;
                for (int i = 0; i < MarkSwatches.Length; i++)
                {
                    var swR = new RectangleF(mswX + i * 26f, rowMarkY, 20f, 20f);
                    bool sel = !markDef && current.CustomMarkRgb == MarkSwatches[i];
                    if (sel) markMatchedPreset = true;
                    bool hov = IsHover("markSwatch", i);
                    int rgb = MarkSwatches[i];
                    Color sc = Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
                    int swLuma = ((rgb >> 16) & 255) * 3 + ((rgb >> 8) & 255) * 6 + (rgb & 255);
                    Color swBorder = sel ? accent : hov ? ink : (darkMode && swLuma < 750) ? Color.FromArgb(132, 126, 148) : border;
                    using (var sb = new SolidBrush(sc)) g.FillEllipse(sb, swR.X + 2.5f, swR.Y + 2.5f, 15f, 15f);
                    using (var sp = new Pen(swBorder, sel ? 1.9f : 1.1f))
                        g.DrawEllipse(sp, swR.X + 1f, swR.Y + 1f, 18f, 18f);
                    if (recordZones) AddZone(new RectangleF(swR.X - 2f, rowMarkY - 2f, 24f, 24f), "markSwatch", i);
                }
                var markPickR = new RectangleF(mswX + MarkSwatches.Length * 26f + 6f, rowMarkY, 34f, 20f);
                DrawColorWheelButton(g, markPickR, current.CustomMarkRgb, !markDef && !markMatchedPreset, IsHover("markPicker", 0), stagePane, cardHover, border, accent);
                if (recordZones) AddZone(new RectangleF(markPickR.X, rowMarkY - 2f, markPickR.Width, 24f), "markPicker", 0);

                // Row 5 (y+131..152, h=21): Eyes label + Reset + 4 swatches + custom picker
                float rowEyeY = lookCard.Y + 131f;
                g.DrawString(loc.LookEyeLabel, tinyFont, mutedB, new RectangleF(lookCard.X + 12f, rowEyeY, 64f, 21f), fmtL);
                var eyeResR = new RectangleF(lookCard.X + 80f, rowEyeY, 52f, 20f);
                bool eyeDef = current.CustomEyeRgb < 0;
                bool erHov = IsHover("eyeReset", 0);
                FillRound(g, eyeResR, 6.5f, eyeDef ? accentSoft : erHov ? cardHover : stagePane, eyeDef || erHov ? accent : border, eyeDef ? 1.3f : 1f);
                using (var eb = new SolidBrush(eyeDef ? accentText : ink))
                    g.DrawString(loc.LookResetBtn, tinyFont, eb, eyeResR, fmtC);
                if (recordZones) AddZone(new RectangleF(eyeResR.X, rowEyeY - 2f, eyeResR.Width, 24f), "eyeReset", 0);

                float eswX = eyeResR.Right + 10f;
                bool eyeMatchedPreset = false;
                for (int i = 0; i < EyeSwatches.Length; i++)
                {
                    var swR = new RectangleF(eswX + i * 26f, rowEyeY, 20f, 20f);
                    bool sel = !eyeDef && current.CustomEyeRgb == EyeSwatches[i];
                    if (sel) eyeMatchedPreset = true;
                    bool hov = IsHover("eyeSwatch", i);
                    int rgb = EyeSwatches[i];
                    Color sc = Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
                    using (var sb = new SolidBrush(sc)) g.FillEllipse(sb, swR.X + 2.5f, swR.Y + 2.5f, 15f, 15f);
                    using (var sp = new Pen(sel ? accent : hov ? ink : border, sel ? 1.9f : 1.1f))
                        g.DrawEllipse(sp, swR.X + 1f, swR.Y + 1f, 18f, 18f);
                    if (recordZones) AddZone(new RectangleF(swR.X - 2f, rowEyeY - 2f, 24f, 24f), "eyeSwatch", i);
                }
                var eyePickR = new RectangleF(eswX + EyeSwatches.Length * 26f + 6f, rowEyeY, 34f, 20f);
                DrawColorWheelButton(g, eyePickR, current.CustomEyeRgb, !eyeDef && !eyeMatchedPreset, IsHover("eyePicker", 0), stagePane, cardHover, border, accent);
                if (recordZones) AddZone(new RectangleF(eyePickR.X, rowEyeY - 2f, eyePickR.Width, 24f), "eyePicker", 0);
            }
            else if (activeTab == 1)
            {
                // Tab 1 (y = 118..628, bottom margin 28px):
                // 1. Header (118..136)
                g.DrawString(loc.CursorSection, secFont, mutedB, new RectangleF(rx, contentY, rw * 0.54f, 18), fmtL);
                g.DrawString(loc.CursorSafeNote, noteFont, mutedB, new RectangleF(rx + rw * 0.50f, contentY, rw * 0.50f, 18), fmtR);

                // 2. Split Featured Row (140..192, h=52): Signature Auto (342px) + Paw Print (142px)
                int effMarkerRgb = EffectiveMarkerRgb();
                var sigR = new RectangleF(rx, contentY + 22, 342f, 52f);
                bool sigSel = current.CursorToy == CursorToys.Signature;
                bool sigHov = IsHover("cursor", CursorToys.Signature);
                FillRound(g, sigR, 12f, sigSel ? accentSoft : sigHov ? cardHover : card, sigSel || sigHov ? accent : border, sigSel ? 1.85f : 1.1f);
                CursorToys.DrawToyIcon(g, new RectangleF(sigR.X + 10, sigR.Y + 9, 34f, 34f), CursorToys.Signature, current.Coat, darkMode, null);

                float badgeW = Math.Max(50f, g.MeasureString(loc.SignatureAutoBadge, tinyFont).Width + 14f);
                var autoPill = new RectangleF(sigR.Right - 10 - badgeW, sigR.Y + 14, badgeW, 24f);
                FillRound(g, autoPill, 12f, sigSel ? accent : stagePane, sigSel ? accent : border, 1f);
                using (var ab = new SolidBrush(sigSel ? accentInk : muted))
                    g.DrawString(loc.SignatureAutoBadge, tinyFont, ab, autoPill, fmtC);

                float sigTextW = autoPill.X - (sigR.X + 50) - 6;
                using (var tb = new SolidBrush(sigSel ? (darkMode ? Color.White : accentText) : ink))
                    g.DrawString(loc.SignatureAutoTitle, chipFont, tb, new RectangleF(sigR.X + 50, sigR.Y + 6, sigTextW, 19), fmtL);
                string propSub = loc.Coats[current.Coat] + " → " + loc.PropNames[(int)Characters.Get(current.Coat).SignatureProp];
                using (var sb = new SolidBrush(sigSel ? accentText : muted))
                    g.DrawString(propSub, noteFont, sb, new RectangleF(sigR.X + 50, sigR.Y + 27, sigTextW, 18), fmtL);
                if (recordZones) AddZone(sigR, "cursor", CursorToys.Signature);

                var pawR = new RectangleF(sigR.Right + 8f, contentY + 22, rw - 350f, 52f);
                bool pawSel = current.CursorToy == CursorToys.PawPrint;
                bool pawHov = IsHover("cursor", CursorToys.PawPrint);
                FillRound(g, pawR, 12f, pawSel ? accentSoft : pawHov ? cardHover : card, pawSel || pawHov ? accent : border, pawSel ? 1.85f : 1.1f);
                CursorToys.DrawToyIcon(g, new RectangleF(pawR.X + 9, pawR.Y + 11, 30f, 30f), CursorToys.PawPrint, current.Coat, darkMode, null, false, effMarkerRgb, current.MarkerSizeStep);
                using (var pb = new SolidBrush(pawSel ? (darkMode ? Color.White : accentText) : ink))
                    g.DrawString(loc.Cursors[CursorToys.PawPrint], chipFont, pb, new RectangleF(pawR.X + 43, pawR.Y + 6, pawR.Width - 48, 20), fmtL);
                Color pawDotCol = effMarkerRgb >= 0
                    ? Color.FromArgb(255, (effMarkerRgb >> 16) & 255, (effMarkerRgb >> 8) & 255, effMarkerRgb & 255)
                    : accent;
                using (var pdb = new SolidBrush(pawDotCol))
                    g.FillEllipse(pdb, pawR.X + 44, pawR.Y + 31, 10, 10);
                using (var psl = new SolidBrush(muted))
                    g.DrawString(MarkerSizeLabels[Math.Max(0, Math.Min(2, current.MarkerSizeStep))], tinyFont, psl, new RectangleF(pawR.X + 58, pawR.Y + 28, pawR.Width - 64, 16), fmtL);
                if (recordZones) AddZone(pawR, "cursor", CursorToys.PawPrint);

                // 3. 3x4 Cursor Grid (200..402, ch=46, rGap=6)
                float gy = sigR.Bottom + 8, cGap = 8f, rGap = 6f;
                float cw = (rw - cGap * 2f) / 3f, ch = 46f;
                for (int slot = 0; slot < CursorGridOrder.Length; slot++)
                {
                    int toyId = CursorGridOrder[slot];
                    int col = slot % 3, row = slot / 3;
                    var cr = new RectangleF(rx + col * (cw + cGap), gy + row * (ch + rGap), cw, ch);
                    bool sel = current.CursorToy == toyId, hov = IsHover("cursor", toyId);
                    FillRound(g, cr, 11f, sel ? accentSoft : hov ? cardHover : card, sel || hov ? accent : border, sel ? 1.75f : 1.05f);
                    int tileMarkerRgb = toyId == CursorToys.Dot ? current.MarkerRgb : -1;
                    int tileMarkerSz = toyId == CursorToys.Dot ? current.MarkerSizeStep : 1;
                    CursorToys.DrawToyIcon(g, new RectangleF(cr.X + 8, cr.Y + (ch - 26f) * .5f, 26f, 26f), toyId, current.Coat, darkMode, customThumb, false, tileMarkerRgb, tileMarkerSz);
                    string label = loc.Cursors[toyId];
                    if (toyId == CursorToys.Custom && !String.IsNullOrEmpty(current.CustomCursorPath))
                        label = System.IO.Path.GetFileNameWithoutExtension(current.CustomCursorPath);
                    using (var tb = new SolidBrush(sel ? (darkMode ? Color.White : accentText) : ink))
                        g.DrawString(label, chipFont, tb, new RectangleF(cr.X + 38, cr.Y, cr.Width - 43, ch), fmtL);
                    if (recordZones) AddZone(cr, "cursor", toyId);
                }

                // 4. Split Import / Advanced Row (410..446, h=36)
                float impY = gy + 4 * ch + 3 * rGap + 8;
                var impR = new RectangleF(rx, impY, 210f, 36f);
                bool iHov = IsHover("cursorImport", 0);
                FillRound(g, impR, 10f, iHov ? accentSoft : stagePane, iHov ? accent : border, iHov ? 1.4f : 1.05f);
                float ix = impR.X + 18, iy = impR.Y + 18f;
                Color iCol = iHov ? accentText : muted;
                using (var ip = new Pen(iCol, 1.5f) { StartCap = LineCap.Round, LineJoin = LineJoin.Round })
                using (var ir = RoundedRect(new RectangleF(ix - 6.5f, iy - 5f, 13, 10), 2.5f))
                {
                    g.DrawPath(ip, ir);
                    g.DrawLine(ip, ix, iy + 2.2f, ix, iy - 2.2f);
                    g.DrawLine(ip, ix - 2.2f, iy - 0.3f, ix, iy - 2.5f);
                    g.DrawLine(ip, ix + 2.2f, iy - 0.3f, ix, iy - 2.5f);
                }
                using (var tb = new SolidBrush(iHov ? accentText : ink))
                    g.DrawString(loc.CursorImportShort, chipFont, tb, new RectangleF(impR.X + 32, impR.Y, impR.Width - 36, 36f), fmtL);
                if (recordZones) AddZone(impR, "cursorImport", 0);

                var advR = new RectangleF(impR.Right + 8f, impY, rw - 218f, 36f);
                bool aHov = IsHover("cursorAdvanced", 0);
                FillRound(g, advR, 10f, aHov ? tealSoft : stagePane, aHov ? teal : border, aHov ? 1.4f : 1.05f);
                using (var tb = new SolidBrush(aHov ? (darkMode ? Color.FromArgb(94, 234, 212) : teal) : ink))
                    g.DrawString(loc.CursorAdvancedBtn, chipFont, tb, new RectangleF(advR.X + 8, advR.Y, advR.Width - 16, 36f), fmtC);
                if (recordZones) AddZone(advR, "cursorAdvanced", 0);

                // 5. Marker Color & S/M/L Bar (454..486, h=32)
                var markerBar = new RectangleF(rx, impR.Bottom + 8f, rw, 32f);
                FillRound(g, markerBar, 10f, card, border, 1.05f);
                g.DrawString(loc.MarkerStyleLabel, tinyFont, mutedB, new RectangleF(markerBar.X + 10, markerBar.Y, 72, 32), fmtL);

                var mkResR = new RectangleF(markerBar.X + 84, markerBar.Y + 5, 44, 22);
                bool mkDef = current.MarkerRgb < 0;
                bool mrHov = IsHover("markerReset", 0);
                FillRound(g, mkResR, 6.5f, mkDef ? accentSoft : mrHov ? cardHover : stagePane, mkDef || mrHov ? accent : border, mkDef ? 1.3f : 1f);
                using (var mb = new SolidBrush(mkDef ? accentText : ink))
                    g.DrawString(loc.LookResetBtn, tinyFont, mb, mkResR, fmtC);
                if (recordZones) AddZone(new RectangleF(mkResR.X, markerBar.Y + 4f, mkResR.Width, 24f), "markerReset", 0);

                float mswX = mkResR.Right + 8;
                bool mkMatchedPreset = false;
                for (int i = 0; i < MarkerSwatches.Length; i++)
                {
                    var swR = new RectangleF(mswX + i * 24f, markerBar.Y + 6, 20, 20);
                    bool sel = !mkDef && current.MarkerRgb == MarkerSwatches[i];
                    if (sel) mkMatchedPreset = true;
                    bool hov = IsHover("markerSwatch", i);
                    int rgb = MarkerSwatches[i];
                    Color sc = Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
                    int swLuma = ((rgb >> 16) & 255) * 3 + ((rgb >> 8) & 255) * 6 + (rgb & 255);
                    Color swBorder = sel ? accent : hov ? ink : (darkMode && swLuma < 750) ? Color.FromArgb(132, 126, 148) : border;
                    using (var sb = new SolidBrush(sc)) g.FillEllipse(sb, swR.X + 2.5f, swR.Y + 2.5f, 15, 15);
                    using (var sp = new Pen(swBorder, sel ? 1.9f : 1.1f))
                        g.DrawEllipse(sp, swR.X + 1, swR.Y + 1, 18, 18);
                    if (recordZones) AddZone(new RectangleF(swR.X - 2f, markerBar.Y + 4f, 24f, 24f), "markerSwatch", i);
                }
                var mkPickR = new RectangleF(mswX + MarkerSwatches.Length * 24f + 4, markerBar.Y + 5, 28, 22);
                DrawColorWheelButton(g, mkPickR, current.MarkerRgb, !mkDef && !mkMatchedPreset, IsHover("markerPicker", 0), stagePane, cardHover, border, accent);
                if (recordZones) AddZone(new RectangleF(mkPickR.X, markerBar.Y + 4f, mkPickR.Width, 24f), "markerPicker", 0);

                var mkSzBar = new RectangleF(markerBar.Right - 102, markerBar.Y + 5, 92, 22);
                FillRound(g, mkSzBar, 7f, stagePane, border, 1f);
                float msw = (mkSzBar.Width - 4f) / 3f;
                int curMkSz = Math.Max(0, Math.Min(2, current.MarkerSizeStep));
                for (int i = 0; i < 3; i++)
                {
                    var sr = new RectangleF(mkSzBar.X + 2 + i * msw, mkSzBar.Y + 2, msw, 18);
                    bool sel = curMkSz == i, hov = IsHover("markerSize", i);
                    if (sel) FillRound(g, sr, 5f, accent, accent, 0);
                    else if (hov) FillRound(g, sr, 5f, cardHover, Color.Transparent, 0);
                    using (var sb = new SolidBrush(sel ? accentInk : ink))
                        g.DrawString(MarkerSizeLabels[i], tinyFont, sb, sr, fmtC);
                    if (recordZones) AddZone(new RectangleF(sr.X, markerBar.Y + 4f, sr.Width, 24f), "markerSize", i);
                }

                // 6. Full Windows Cursor Pack Toggle Card (494..532, h=38)
                var fpCard = new RectangleF(rx, markerBar.Bottom + 8, rw, 38f);
                bool fpHov = IsHover("fullCursorPack", 0);
                FillRound(g, fpCard, 11f, current.FullCursorPack ? accentSoft : fpHov ? cardHover : card,
                    current.FullCursorPack || fpHov ? accent : border, current.FullCursorPack ? 1.55f : 1.05f);
                using (var ringBg = new Pen(border, 2f))
                using (var ringArc = new Pen(current.FullCursorPack ? accent : muted, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawEllipse(ringBg, fpCard.X + 16, fpCard.Y + 10, 18, 18);
                    g.DrawArc(ringArc, fpCard.X + 16, fpCard.Y + 10, 18, 18, -60, 210);
                }
                g.DrawString(loc.FullCursorPackLabel, chipFont, inkB, new RectangleF(fpCard.X + 46, fpCard.Y, fpCard.Width - 104, fpCard.Height), fmtL);
                var fpTog = new RectangleF(fpCard.Right - 50, fpCard.Y + 8, 38, 22);
                FillRound(g, fpTog, 11f, current.FullCursorPack ? accent : border, Color.Transparent, 0);
                float fpKnob = current.FullCursorPack ? fpTog.Right - 19 : fpTog.X + 3;
                using (var kb = new SolidBrush(Color.White)) g.FillEllipse(kb, fpKnob, fpTog.Y + 3, 16, 16);
                if (recordZones) AddZone(fpCard, "fullCursorPack", 0);

                // 7. Cursor-Only Toggle Card (540..578, h=38)
                var hpCard = new RectangleF(rx, fpCard.Bottom + 8, rw, 38f);
                bool hpCardHov = IsHover("hidePetCard", 0);
                FillRound(g, hpCard, 11f, current.HidePet ? tealSoft : hpCardHov ? cardHover : card,
                    current.HidePet || hpCardHov ? teal : border, current.HidePet ? 1.6f : 1.05f);
                int hpIconToy = current.CursorToy == CursorToys.Default ? CursorToys.Fish : current.CursorToy;
                CursorToys.DrawToyIcon(g, new RectangleF(hpCard.X + 12, hpCard.Y + 6, 26f, 26f), hpIconToy, current.Coat, darkMode, customThumb, false, hpIconToy == CursorToys.PawPrint ? effMarkerRgb : current.MarkerRgb, current.MarkerSizeStep);
                g.DrawString(loc.CursorOnlyToggle, chipFont, inkB, new RectangleF(hpCard.X + 46, hpCard.Y, hpCard.Width - 104, hpCard.Height), fmtL);
                var hpTog = new RectangleF(hpCard.Right - 50, hpCard.Y + 8, 38, 22);
                FillRound(g, hpTog, 11f, current.HidePet ? teal : border, Color.Transparent, 0);
                float hpKnob = current.HidePet ? hpTog.Right - 19 : hpTog.X + 3;
                using (var kb = new SolidBrush(Color.White)) g.FillEllipse(kb, hpKnob, hpTog.Y + 3, 16, 16);
                if (recordZones) AddZone(hpCard, "hidePetCard", 0);

                // 8. 3 Bottom Toggles (586..628, h=42): Laser Trail | Toy Reaction | Safe Click Spot
                float sy = hpCard.Bottom + 8;
                float tw = (rw - 18f) / 3f;
                string[] tLabels = { loc.LaserTrailLabel, loc.ToyReactionLabel, loc.SafeClearanceLabel };
                string[] tTags = { "laserTrail", "toyReaction", "safeClearance" };
                bool[] tVals = { current.LaserTrail, current.ToyReaction, current.SafeClickClearance };
                for (int i = 0; i < 3; i++)
                {
                    var tr = new RectangleF(rx + i * (tw + 9f), sy, tw, 42f);
                    DrawToggleTile(g, tr, tLabels[i], tVals[i], tTags[i], card, cardHover, border, i == 2 ? teal : accent, ink);
                    if (recordZones) AddZone(tr, tTags[i], 0);
                }
            }
            else if (activeTab == 2)
            {
                // Tab 2: Idle Toy Card (90px) + 3-Page Category Pill (34px) + Classic (16) / Advanced 3D (12) / Triggers (9)
                var toyCard = new RectangleF(rx, contentY, rw, 90f);
                FillRound(g, toyCard, 13f, card, border, 1.05f);
                g.DrawString(loc.IdleToySection, secFont, mutedB, new RectangleF(toyCard.X + 12, toyCard.Y + 5, rw - 24, 16), fmtL);
                float tw = (rw - 24 - 25) / 6f;
                for (int i = 0; i < IdleToys.Count; i++)
                {
                    var tr = new RectangleF(toyCard.X + 12 + i * (tw + 5f), toyCard.Y + 24, tw, 58f);
                    bool sel = current.IdleToyMode == i, hov = IsHover("idleToy", i);
                    FillRound(g, tr, 10f, sel ? accentSoft : hov ? cardHover : stagePane, sel || hov ? accent : border, sel ? 1.6f : 1f);
                    IdleToys.DrawIcon(g, new RectangleF(tr.X + (tr.Width - 32f) * .5f, tr.Y + 4f, 32f, 32f), i, accent, muted);
                    using (var tb = new SolidBrush(sel ? (darkMode ? Color.White : accentText) : ink))
                        g.DrawString(loc.IdleToyNames[i], tinyFont, tb, new RectangleF(tr.X + 2, tr.Y + 38, tr.Width - 4, 16), fmtC);
                    if (recordZones) AddZone(tr, "idleToy", i);
                }

                // 3-Page Category Pill Bar: Classic (16) | Advanced 3D (12) | Triggers (9)
                var actPageBar = new RectangleF(rx, toyCard.Bottom + 8f, rw, 34f);
                FillRound(g, actPageBar, 11f, stagePane, border, 1f);
                string[] pageLabels = { loc.ActionTabBasic, loc.ActionTabAdvanced, loc.ActionTabTriggers };
                float pgW = (rw - 8f) / 3f;
                for (int pIdx = 0; pIdx < 3; pIdx++)
                {
                    var pr = new RectangleF(actPageBar.X + 4f + pIdx * pgW, actPageBar.Y + 4f, pgW, 26f);
                    bool pgAct = activeActionPage == pIdx, pgHov = IsHover("actPage", pIdx);
                    if (pgAct) FillRound(g, pr, 8f, card, accent, 1.3f);
                    else if (pgHov) FillRound(g, pr, 8f, cardHover, Color.Transparent, 0);
                    using (var pb = new SolidBrush(pgAct ? accentText : pgHov ? ink : muted))
                        g.DrawString(pageLabels[pIdx], chipFont, pb, pr, fmtC);
                    if (recordZones) AddZone(pr, "actPage", pIdx);
                }

                if (activeActionPage == 2)
                {
                    // Page 2: 9 Granular Reaction Triggers (2x4 + full-width 9th audio row) + Enable All / Showcase bar
                    float ay = actPageBar.Bottom + 8f, cGap = 10f, rGap = 7f;
                    float aw = (rw - cGap) / 2f, ah = 56f;
                    for (int rIdx = 0; rIdx < 9; rIdx++)
                    {
                        int bit = 1 << rIdx;
                        bool on = (current.ReactionMask & bit) != 0;
                        int col = rIdx % 2, row = rIdx / 2;
                        float rowW = rIdx == 8 ? rw : aw;
                        var rr = new RectangleF(rx + col * (aw + cGap), ay + row * (ah + rGap), rowW, ah);
                        bool hov = IsHover("reaction", rIdx);
                        FillRound(g, rr, 11f, on ? (hov ? cardHover : accentSoft) : (hov ? cardHover : card),
                            on || hov ? accent : border, on ? 1.45f : 1.05f);
                        using (var tb = new SolidBrush(on ? (darkMode ? Color.White : ink) : muted))
                            g.DrawString(loc.ReactionNames[rIdx], itemFont, tb, new RectangleF(rr.X + 14f, rr.Y, rr.Width - 64f, rr.Height), fmtL);
                        var tog = new RectangleF(rr.Right - 48f, rr.Y + (ah - 22f) * 0.5f, 38f, 22f);
                        FillRound(g, tog, 11f, on ? accent : border, Color.Transparent, 0);
                        using (var kb = new SolidBrush(Color.White))
                            g.FillEllipse(kb, on ? tog.Right - 19f : tog.X + 3f, tog.Y + 3f, 16f, 16f);
                        if (recordZones) AddZone(rr, "reaction", rIdx);
                    }

                    float btnY = ay + 5 * ah + 4 * rGap + 12f;
                    var enAllR = new RectangleF(rx, btnY, aw, 42f);
                    bool allOn = (current.ReactionMask & ReactionFlags.All) == ReactionFlags.All;
                    bool eaHov = IsHover("reactionsReset", 0);
                    FillRound(g, enAllR, 11f, eaHov ? tealSoft : card, eaHov ? teal : border, eaHov ? 1.4f : 1.05f);
                    using (var eb = new SolidBrush(allOn ? muted : (eaHov ? (darkMode ? Color.FromArgb(94, 234, 212) : teal) : ink)))
                        g.DrawString(loc.ReactionsResetBtn, btnFont, eb, enAllR, fmtC);
                    if (recordZones) AddZone(enAllR, "reactionsReset", 0);

                    var showR = new RectangleF(rx + aw + cGap, btnY, aw, 42f);
                    bool shHov = IsHover("showcase", 0);
                    FillRound(g, showR, 11f, showcaseActive ? accent : shHov ? accentSoft : card,
                        showcaseActive || shHov ? accent : border, showcaseActive ? 1.6f : 1.15f);
                    string showTxt = (showcaseActive ? "■ " : "▶ ") + loc.ShowcaseBtn;
                    using (var sb = new SolidBrush(showcaseActive ? accentInk : shHov ? accentText : ink))
                        g.DrawString(showTxt, btnFont, sb, showR, fmtC);
                    if (recordZones) AddZone(showR, "showcase", 0);
                }
                else
                {
                    // Page 0 = Classic 2x8, Page 1 = Advanced 3D 2x6
                    bool advPage = activeActionPage == 1;
                    int startIdx = advPage ? 16 : 0;
                    int count = advPage ? 12 : 16;
                    float ay = actPageBar.Bottom + 8f, cGap = 10f, rGap = advPage ? 7f : 5f;
                    float aw = (rw - cGap) / 2f, ah = advPage ? 55.5f : 42.5f;
                    for (int localIdx = 0; localIdx < count; localIdx++)
                    {
                        int globalIdx = startIdx + localIdx;
                        int col = localIdx % 2, row = localIdx / 2;
                        var ar = new RectangleF(rx + col * (aw + cGap), ay + row * (ah + rGap), aw, ah);
                        bool actSel = !currentActionIsQuick && currentActionIdx == globalIdx;
                        bool hov = IsHover("action", globalIdx);
                        FillRound(g, ar, 11f, actSel || hov ? accentSoft : card, actSel || hov ? accent : border, actSel ? 1.7f : hov ? 1.5f : 1.05f);
                        Color pCol = actSel || hov ? accentText : muted;
                        using (var pb = new SolidBrush(pCol))
                            g.FillPolygon(pb, new[] { new PointF(ar.X + 15, ar.Y + ah * .5f - 4.2f), new PointF(ar.X + 15, ar.Y + ah * .5f + 4.2f), new PointF(ar.X + 23, ar.Y + ah * .5f) });
                        using (var tb = new SolidBrush(actSel || hov ? (darkMode ? Color.White : accentText) : ink))
                            g.DrawString(loc.StudioActions[globalIdx], itemFont, tb, new RectangleF(ar.X + 32, ar.Y, ar.Width - 38, ah), fmtL);
                        if (recordZones) AddZone(ar, "action", globalIdx);
                    }
                }
            }
            else if (activeTab == 3 && activeSettingsPage == 1)
            {
                // Settings Page 1: 20-Language Picker with Real-Time Search Bar
                List<int> matches = Locale.SearchLanguages(langSearchText);
                if (langHighlightIdx >= matches.Count) langHighlightIdx = Math.Max(0, matches.Count - 1);

                var searchBarR = new RectangleF(rx, contentY, rw, 38f);
                bool sbFocused = langSearchBox.Visible && langSearchBox.Focused;
                bool sbHov = IsHover("langSearchFocus", 0);
                FillRound(g, searchBarR, 11f, card, sbFocused || sbHov ? accent : border, sbFocused ? 1.6f : 1.1f);
                DrawSearchIcon(g, searchBarR.X + 18f, searchBarR.Y + searchBarR.Height * 0.5f, sbFocused ? accentText : muted);
                if (recordZones) AddZone(new RectangleF(searchBarR.X, searchBarR.Y, searchBarR.Width - 88f, searchBarR.Height), "langSearchFocus", 0);

                // In static Snapshot (when native TextBox isn't shown), paint query or placeholder cleanly
                if (!langSearchBox.Visible)
                {
                    bool hasQ = !String.IsNullOrEmpty(langSearchText);
                    using (var qb = new SolidBrush(hasQ ? ink : muted))
                        g.DrawString(hasQ ? langSearchText : loc.LangSearchPlaceholder, chipFont, qb,
                            new RectangleF(searchBarR.X + 36f, searchBarR.Y, searchBarR.Width - 126f, searchBarR.Height), fmtL);
                }

                bool hasQuery = !String.IsNullOrEmpty(langSearchText);
                float countRight = hasQuery ? (searchBarR.Right - 34f) : (searchBarR.Right - 10f);
                string cntTxt = matches.Count + "/" + Locale.Count;
                float cntW = Math.Max(42f, g.MeasureString(cntTxt, tinyFont).Width + 14f);
                var cntR = new RectangleF(countRight - cntW, searchBarR.Y + 8f, cntW, 22f);
                FillRound(g, cntR, 7f, matches.Count == 0 ? Color.FromArgb(darkMode ? 65 : 28, danger) : stagePane, border, 1f);
                using (var cb = new SolidBrush(matches.Count == 0 ? danger : muted))
                    g.DrawString(cntTxt, tinyFont, cb, cntR, fmtC);

                if (hasQuery)
                {
                    var clrR = new RectangleF(searchBarR.Right - 28f, searchBarR.Y + 8f, 22f, 22f);
                    bool clrHov = IsHover("langSearchClear", 0);
                    FillRound(g, clrR, 7f, clrHov ? accentSoft : stagePane, clrHov ? accent : border, 1f);
                    using (var xp = new Pen(clrHov ? accentText : muted, 1.55f) { StartCap = LineCap.Round })
                    {
                        float xcx = clrR.X + clrR.Width * 0.5f, xcy = clrR.Y + clrR.Height * 0.5f;
                        g.DrawLine(xp, xcx - 3.6f, xcy - 3.6f, xcx + 3.6f, xcy + 3.6f);
                        g.DrawLine(xp, xcx + 3.6f, xcy - 3.6f, xcx - 3.6f, xcy + 3.6f);
                    }
                    if (recordZones) AddZone(new RectangleF(clrR.X - 1f, clrR.Y - 1f, 24f, 24f), "langSearchClear", 0);
                }

                var gridCard = new RectangleF(rx, searchBarR.Bottom + 8f, rw, LogicalH - (searchBarR.Bottom + 8f) - 14f);
                FillRound(g, gridCard, 12f, card, border, 1.05f);

                if (matches.Count == 0)
                {
                    float emptyCy = gridCard.Y + gridCard.Height * 0.44f;
                    DrawSearchIcon(g, gridCard.X + gridCard.Width * 0.5f, emptyCy - 24f, muted);
                    g.DrawString(loc.LangSearchNoResult, itemFont, mutedB, new RectangleF(gridCard.X + 20f, emptyCy - 6f, gridCard.Width - 40f, 24f), fmtC);
                    var resetBtnR = new RectangleF(gridCard.X + (gridCard.Width - 148f) * 0.5f, emptyCy + 26f, 148f, 32f);
                    bool rbHov = IsHover("langSearchClear", 1);
                    FillRound(g, resetBtnR, 9f, rbHov ? accent : accentSoft, accent, 1.2f);
                    using (var rbb = new SolidBrush(rbHov ? accentInk : accentText))
                        g.DrawString(loc.LangSearchClear, chipFont, rbb, resetBtnR, fmtC);
                    if (recordZones) AddZone(resetBtnR, "langSearchClear", 1);
                }
                else
                {
                    const float padX = 10f, padY = 9f, cGap = 8f, rGap = 4f;
                    float cw = (gridCard.Width - padX * 2f - cGap) / 2f;
                    float ch = 38f;
                    for (int mIdx = 0; mIdx < matches.Count; mIdx++)
                    {
                        int langId = matches[mIdx];
                        int col = mIdx % 2, row = mIdx / 2;
                        float ly = gridCard.Y + padY + row * (ch + rGap);
                        if (ly + ch > gridCard.Bottom - 4f) break;
                        var lr = new RectangleF(gridCard.X + padX + col * (cw + cGap), ly, cw, ch);
                        bool sel = current.Lang == langId;
                        bool hov = IsHover("lang", langId);
                        bool kbFocus = (hasQuery || langKbNavActive) && mIdx == langHighlightIdx;
                        FillRound(g, lr, 9f,
                            sel ? accentSoft : hov ? cardHover : stagePane,
                            sel ? accent : (hov || kbFocus) ? accent : border,
                            sel ? 1.65f : (hov || kbFocus) ? 1.25f : 1f);

                        string codeTxt = Locale.Codes[langId].ToUpperInvariant();
                        float codeW = Math.Max(32f, g.MeasureString(codeTxt, tinyFont).Width + 10f);
                        float rightEdge = lr.Right - 8f;
                        if (sel)
                        {
                            DrawCheckIcon(g, rightEdge - 6f, lr.Y + lr.Height * 0.5f, accentText);
                            rightEdge -= 16f;
                        }
                        var codeR = new RectangleF(rightEdge - codeW, lr.Y + (ch - 18f) * 0.5f, codeW, 18f);
                        FillRound(g, codeR, 5f, sel ? accent : card, sel ? accent : border, 0.9f);
                        using (var cb = new SolidBrush(sel ? accentInk : muted))
                            g.DrawString(codeTxt, tinyFont, cb, codeR, fmtC);

                        float textX = lr.X + 10f;
                        float textW = Math.Max(40f, codeR.X - textX - 6f);
                        Font scriptFont = GetLangScriptFont(langId);
                        using (var nb = new SolidBrush(sel ? (darkMode ? Color.White : accentText) : ink))
                            g.DrawString(Locale.NativeNames[langId], scriptFont, nb, new RectangleF(textX, lr.Y + 3f, textW, 19f), fmtL);
                        using (var eb = new SolidBrush(sel ? (darkMode ? Color.FromArgb(228, 218, 210) : accentText) : muted))
                            g.DrawString(Locale.EnglishNames[langId], noteFont, eb, new RectangleF(textX, lr.Y + 20f, textW, 15f), fmtL);
                        if (recordZones) AddZone(lr, "lang", langId);
                    }
                }
            }
            else if (activeTab == 3 && activeSettingsPage == 2)
            {
                string[] hkNames =
                {
                    "Studio", loc.ToggleHotkeyLabel, loc.ToolSnip, loc.ToolPin, loc.ToolOcr, loc.ToolColor, loc.ToolRuler,
                    loc.ToolClip, loc.ToolLiveDraw, loc.ToolSpotlight, loc.ToolMagnifier, loc.ToolStickyNote, loc.HotkeyZoomLabel
                };
                const float rowH = 33.5f;
                var hkCard = new RectangleF(rx, contentY, rw, rowH * Hotkeys.Last + 8);
                FillRound(g, hkCard, 12f, card, border, 1.05f);
                for (int id = 1; id <= Hotkeys.Last; id++)
                {
                    float y = hkCard.Y + 4 + (id - 1) * rowH;
                    bool rec = recordingHotkey == id, hov = IsHover("hotkeyRecord", id);
                    var pill = new RectangleF(hkCard.Right - 218, y + 3, 168, rowH - 6);
                    g.DrawString(hkNames[id - 1], chipFont, inkB, new RectangleF(hkCard.X + 14, y, pill.X - hkCard.X - 22, rowH), fmtL);
                    FillRound(g, pill, 8f, rec ? accentSoft : hov ? cardHover : stagePane,
                        rec || hov ? accent : Hotkeys.Taken[id] ? danger : border, rec ? 1.6f : 1f);
                    using (var hb = new SolidBrush(rec ? accentText : Hotkeys.Taken[id] ? danger : ink))
                        g.DrawString(rec ? loc.HotkeyRecordPrompt : Hotkeys.Text(id), chipFont, hb, pill, fmtC);
                    if (recordZones) AddZone(pill, "hotkeyRecord", id);
                    if (Hotkeys.IsDefault(id)) continue;
                    var reset = new RectangleF(hkCard.Right - 42, y + 3, 30, rowH - 6);
                    bool rHov = IsHover("hotkeyReset", id);
                    FillRound(g, reset, 8f, rHov ? cardHover : stagePane, rHov ? accent : border, 1f);
                    DrawResetArrowIcon(g, reset, rHov ? accentText : muted);
                    if (recordZones) AddZone(reset, "hotkeyReset", id);
                }
                string warning = hotkeyWarning != "" ? hotkeyWarning : Array.IndexOf(Hotkeys.Taken, true) > 0 ? loc.HotkeyConflictMsg : "";
                using (var wb = new SolidBrush(warning != "" ? danger : muted))
                    g.DrawString(warning != "" ? warning : loc.HotkeyHint, noteFont, wb, new RectangleF(rx + 12, hkCard.Bottom + 5, rw - 24, 20), fmtL);
            }
            else if (activeTab == 3)
            {
                // Tab 3 -> General (y = 154..641, bottom margin 15px):
                float genY = contentY - 2f;
                // 1. Continuous Smooth Volume Slider Card (154..210, h=56)
                var volCard = new RectangleF(rx, genY, rw, 56f);
                FillRound(g, volCard, 12f, card, border, 1.05f);
                g.DrawString(loc.VolumeSection, secFont, mutedB, new RectangleF(volCard.X + 14f, volCard.Y + 5f, 260f, 17f), fmtL);
                int curVol = Math.Max(0, Math.Min(100, current.Volume));
                string volText = curVol <= 0 ? loc.Mute : curVol + "%";
                g.DrawString(volText, chipFont, inkB, new RectangleF(volCard.Right - 84f, volCard.Y + 5f, 70f, 17f), fmtR);

                var muteR = new RectangleF(volCard.X + 14f, volCard.Y + 24f, 48f, 26f);
                bool mHov = IsHover("volMute", 0);
                FillRound(g, muteR, 8f, curVol <= 0 ? accentSoft : mHov ? cardHover : stagePane, curVol <= 0 || mHov ? accent : border, 1f);
                DrawSpeakerIcon(g, muteR, curVol <= 0, curVol <= 0 ? accentText : ink);
                if (recordZones) AddZone(muteR, "volMute", 0);

                var sliderR = new RectangleF(volCard.X + 70f, volCard.Y + 24f, rw - 86f, 26f);
                volSliderRect = sliderR;
                float padS = 7f;
                float trackX = sliderR.X + padS, trackW = sliderR.Width - padS * 2f;
                float trackY = sliderR.Y + (sliderR.Height - 6f) * 0.5f;
                FillRound(g, new RectangleF(trackX, trackY, trackW, 6f), 3f, border, Color.Transparent, 0);
                float fillW = trackW * (curVol / 100f);
                if (fillW > 2f)
                    FillRound(g, new RectangleF(trackX, trackY, fillW, 6f), 3f, accent, Color.Transparent, 0);
                float knobCx = trackX + fillW, knobCy = sliderR.Y + sliderR.Height * 0.5f;
                bool slHov = volDragging || IsHover("volSlider", 0);
                using (var shb = new SolidBrush(Color.FromArgb(45, 0, 0, 0)))
                    g.FillEllipse(shb, knobCx - 7.5f, knobCy - 6.5f, 15f, 15f);
                using (var kb = new SolidBrush(Color.White))
                    g.FillEllipse(kb, knobCx - 7f, knobCy - 7f, 14f, 14f);
                using (var kp = new Pen(accent, slHov ? 2.4f : 1.9f))
                    g.DrawEllipse(kp, knobCx - 7f, knobCy - 7f, 14f, 14f);
                if (recordZones) AddZone(sliderR, "volSlider", 0);

                // 2. Opacity Card (216..270, h=54)
                float vw = (rw - 28f - 28f) / 5f;
                var opCard = new RectangleF(rx, volCard.Bottom + 6f, rw, 54f);
                FillRound(g, opCard, 12f, card, border, 1.05f);
                g.DrawString(loc.OpacitySection, secFont, mutedB, new RectangleF(opCard.X + 14f, opCard.Y + 4f, 220f, 17f), fmtL);
                int opIdx = Math.Max(0, Math.Min(OpacLevels.Length - 1, current.OpacityIndex));
                g.DrawString(OpacLevels[opIdx] + "%", chipFont, inkB, new RectangleF(opCard.Right - 84f, opCard.Y + 4f, 70f, 17f), fmtR);
                for (int i = 0; i < 5; i++)
                {
                    var or = new RectangleF(opCard.X + 14f + i * (vw + 7f), opCard.Y + 23f, vw, 25f);
                    bool sel = opIdx == i, hov = IsHover("opac", i);
                    FillRound(g, or, 7.5f, sel ? teal : hov ? cardHover : stagePane, sel ? teal : border, 1f);
                    using (var ob = new SolidBrush(sel ? Color.White : ink))
                        g.DrawString(OpacLevels[i] + "%", chipFont, ob, or, fmtC);
                    if (recordZones) AddZone(or, "opac", i);
                }

                // 3. 3 Playable Studio Themes (276..328, h=52)
                var thCard = new RectangleF(rx, opCard.Bottom + 6f, rw, 52f);
                FillRound(g, thCard, 12f, card, border, 1.05f);
                g.DrawString(loc.ThemeSection, secFont, mutedB, new RectangleF(thCard.X + 14f, thCard.Y + 4f, 240f, 16f), fmtL);
                float thw = (rw - 28f - 16f) / 3f;
                for (int i = 0; i < 3; i++)
                {
                    var tr = new RectangleF(thCard.X + 14f + i * (thw + 8f), thCard.Y + 22f, thw, 24f);
                    bool sel = current.Theme == i, hov = IsHover("theme", i);
                    FillRound(g, tr, 7.5f, sel ? accentSoft : hov ? cardHover : stagePane, sel || hov ? accent : border, sel ? 1.5f : 1f);
                    using (var sb = new SolidBrush(ThemeSwatches[i])) g.FillEllipse(sb, tr.X + 10f, tr.Y + 6.5f, 11f, 11f);
                    using (var tb = new SolidBrush(sel ? (darkMode ? Color.White : ink) : ink))
                        g.DrawString(loc.ThemeNames[i], tinyFont, tb, new RectangleF(tr.X + 26f, tr.Y, tr.Width - 30f, tr.Height), fmtL);
                    if (recordZones) AddZone(tr, "theme", i);
                }

                // 4. Companion Squad selector (1 / 2 / 3 pets, default = 1) right inside Settings -> General (334..372, h=38)
                var sqCard = new RectangleF(rx, thCard.Bottom + 6f, rw, 38f);
                FillRound(g, sqCard, 11f, card, border, 1.05f);
                g.DrawString(loc.SquadSettingLabel, chipFont, inkB, new RectangleF(sqCard.X + 14f, sqCard.Y, rw - 214f, sqCard.Height), fmtL);
                var sqBar = new RectangleF(sqCard.Right - 196f, sqCard.Y + 5f, 184f, 28f);
                FillRound(g, sqBar, 8f, stagePane, border, 1f);
                float sqSegW = (sqBar.Width - 6f) / 3f;
                int curSq = Math.Max(1, Math.Min(3, current.SquadCount));
                for (int sq = 1; sq <= 3; sq++)
                {
                    var sr = new RectangleF(sqBar.X + 3f + (sq - 1) * sqSegW, sqBar.Y + 3f, sqSegW, 22f);
                    bool act = curSq == sq, sqHov = IsHover("toolSquad", sq);
                    if (act) FillRound(g, sr, 6f, accent, accent, 0);
                    else if (sqHov) FillRound(g, sr, 6f, cardHover, Color.Transparent, 0);
                    using (var tb = new SolidBrush(act ? accentInk : ink))
                        g.DrawString(sq.ToString(), chipFont, tb, sr, fmtC);
                    if (recordZones) AddZone(new RectangleF(sr.X, sqBar.Y, sr.Width, sqBar.Height), "toolSquad", sq);
                }

                // 5. Smart Switches, two to a row; the last one takes a row of its own (378..563)
                string[] sLabels =
                {
                    loc.YarnLabel, loc.CaptureHideLabel,
                    loc.BongoOnTypeLabel, loc.HideTypingLabel,
                    loc.HideFullscreenLabel, loc.ShrinkMenuLabel,
                    loc.AvoidTextLabel, loc.FindSpaceLabel,
                    loc.ReactSystemLabel, loc.AllowSleepLabel,
                    loc.StartLoginLabel
                };
                string[] sTags =
                {
                    "yarn", "captureHide",
                    "bongoType", "hideTyping",
                    "hideFullscreen", "shrinkMenu",
                    "avoidText", "findSpace",
                    "reactSystem", "allowSleep",
                    "startLogin"
                };
                bool[] sVals =
                {
                    current.Yarn, current.HideFromCapture,
                    current.BongoOnType, current.HideWhileTyping,
                    current.HideOnFullscreen, current.ShrinkOnMenu,
                    current.AvoidText, current.FindSpace,
                    current.ReactSystem, current.AllowSleep,
                    current.StartAtLogin
                };
                float sy0 = sqCard.Bottom + 6f, sColGap = 10f, sRowGap = 4f;
                float sw2 = (rw - sColGap) / 2f, sh2 = 27.5f;
                int sRows = (sTags.Length + 1) / 2;
                for (int i = 0; i < sTags.Length; i++)
                {
                    int col = i % 2, row = i / 2;
                    var sr = new RectangleF(rx + col * (sw2 + sColGap), sy0 + row * (sh2 + sRowGap), i == sTags.Length - 1 ? rw : sw2, sh2);
                    string blocked = BlockedReason(current, sTags[i]);
                    bool on = sVals[i] && blocked == null, over = IsHover(sTags[i], 0), hov = over && blocked == null;
                    FillRound(g, sr, 9f, hov ? cardHover : card, hov ? accent : border, 1.05f);
                    using (var tb = new SolidBrush(blocked != null ? Color.FromArgb(BlockedAlpha, ink) : ink))
                        g.DrawString(over && blocked != null ? blocked : sLabels[i], chipFont, tb, new RectangleF(sr.X + 11f, sr.Y, sr.Width - 50f, sr.Height), fmtL);
                    var tog = new RectangleF(sr.Right - 40f, sr.Y + (sh2 - 18f) * 0.5f, 32f, 18f);
                    FillRound(g, tog, 9f, on ? accent : border, Color.Transparent, 0);
                    float kx = on ? tog.Right - 15f : tog.X + 3f;
                    using (var kb = new SolidBrush(blocked != null ? Color.FromArgb(BlockedAlpha, Color.White) : Color.White))
                        g.FillEllipse(kb, kx, tog.Y + 3f, 12f, 12f);
                    if (recordZones) AddZone(sr, sTags[i], 0);
                }

                // 6. Language Card (569..641, h=72, bottom margin 15px)
                float langY = sy0 + sRows * sh2 + (sRows - 1) * sRowGap + 6f;
                var langCard = new RectangleF(rx, langY, rw, 72f);
                FillRound(g, langCard, 12f, card, border, 1.05f);
                g.DrawString(loc.LanguageSection, secFont, mutedB, new RectangleF(langCard.X + 14f, langCard.Y + 6f, 220f, 18f), fmtL);

                string curLangBadge = Locale.NativeNames[current.Lang] + " · " + Locale.Codes[current.Lang].ToUpperInvariant();
                Font curLangFont = GetLangScriptFont(current.Lang);
                float curLangW = Math.Min(rw - 240f, Math.Max(84f, g.MeasureString(curLangBadge, curLangFont).Width + 18f));
                var curPillR = new RectangleF(langCard.Right - 14f - curLangW, langCard.Y + 5f, curLangW, 19f);
                FillRound(g, curPillR, 7f, accentSoft, accent, 1f);
                using (var cpb = new SolidBrush(accentText))
                    g.DrawString(curLangBadge, curLangFont, cpb, curPillR, fmtC);

                var quickSearchR = new RectangleF(langCard.X + 14f, langCard.Y + 30f, rw - 28f, 34f);
                bool qsHov = IsHover("openLangSearch", 0);
                FillRound(g, quickSearchR, 9f, qsHov ? cardHover : stagePane, qsHov ? accent : border, qsHov ? 1.35f : 1.05f);
                DrawSearchIcon(g, quickSearchR.X + 17f, quickSearchR.Y + quickSearchR.Height * 0.5f, qsHov ? accentText : muted);
                using (var qsb = new SolidBrush(qsHov ? ink : muted))
                    g.DrawString(loc.LangPickerHint, chipFont, qsb, new RectangleF(quickSearchR.X + 34f, quickSearchR.Y, quickSearchR.Width - 70f, quickSearchR.Height), fmtL);
                using (var ab = new SolidBrush(qsHov ? accentText : muted))
                    g.DrawString("→", chipFont, ab, new RectangleF(quickSearchR.Right - 30f, quickSearchR.Y, 22f, quickSearchR.Height), fmtC);
                if (recordZones) AddZone(quickSearchR, "openLangSearch", 0);
            }
            else if (activeTab == 4)
            {
                // Tab 4: Complete Productivity, Snip, Presentation & Smart Companion Suite
                float cy = tabBarR.Bottom + 10;

                // Card 1: Screen Capture, Pin, History, GIF & Drop Shelf
                var c1 = new RectangleF(rx, cy, rw, 132);
                FillRound(g, c1, 14f, card, border, 1f);
                g.DrawString(loc.ToolsCapSection, secFont, mutedB, new RectangleF(rx + 12, cy + 8, rw - 132, 18), fmtL);
                g.DrawString(loc.ToolsHotkeyHint, tinyFont, mutedB, new RectangleF(rx + rw - 124, cy + 8, 112, 18), fmtR);
                string[] b1Tags = { "toolSnip", "toolPin", "toolHistory", "toolGif" };
                string[] b1Lbls = { Hotkeys.Caption(loc.ToolSnip, Hotkeys.Snip), Hotkeys.Caption(loc.ToolPin, Hotkeys.Pin), loc.ToolHistory, loc.ToolGif };
                float bw4 = (rw - 24 - 18) / 4f;
                for (int i = 0; i < 4; i++)
                {
                    var br = new RectangleF(rx + 12 + i * (bw4 + 6), cy + 32, bw4, 38);
                    bool hov = IsHover(b1Tags[i], 0);
                    bool primary = i == 0;
                    FillRound(g, br, 10f, primary ? (hov ? Color.FromArgb(230, accent) : accent) : hov ? accentSoft : stagePane, primary || hov ? accent : border, primary ? 1.4f : 1f);
                    using (var tb = new SolidBrush(primary ? accentInk : hov ? accentText : ink))
                        g.DrawString(b1Lbls[i], chipFont, tb, br, fmtC);
                    if (recordZones) AddZone(br, b1Tags[i], 0);
                }
                float hw = (rw - 24 - 8) / 2f;
                var capPetR = new RectangleF(rx + 12, cy + 78, hw, 42);
                DrawToggleTile(g, capPetR, loc.ToolCaptureWithPet, current.CaptureWithPet, "toolCapPet", stagePane, cardHover, border, accent, ink);
                if (recordZones) AddZone(capPetR, "toolCapPet", 0);
                var shelfR = new RectangleF(rx + 12 + hw + 8, cy + 78, hw, 42);
                bool sHov = IsHover("toolShelf", 0);
                FillRound(g, shelfR, 11f, sHov ? tealSoft : stagePane, sHov ? teal : border, 1.1f);
                using (var sb = new SolidBrush(sHov ? (darkMode ? Color.FromArgb(94, 234, 212) : teal) : ink))
                    g.DrawString(loc.ToolDropShelf, chipFont, sb, shelfR, fmtC);
                if (recordZones) AddZone(shelfR, "toolShelf", 0);

                // Card 2: 1-Second Productivity & Presentation
                cy = c1.Bottom + 9;
                var c2 = new RectangleF(rx, cy, rw, 128);
                FillRound(g, c2, 14f, card, border, 1f);
                g.DrawString(loc.ToolsProdSection, secFont, mutedB, new RectangleF(rx + 12, cy + 8, rw - 132, 18), fmtL);
                g.DrawString(loc.ToolsHotkeyHint, tinyFont, mutedB, new RectangleF(rx + rw - 124, cy + 8, 112, 18), fmtR);
                string[] b2Tags = { "toolOcr", "toolColor", "toolRuler", "toolClip" };
                string[] b2Lbls = { Hotkeys.Caption(loc.ToolOcr, Hotkeys.Ocr), Hotkeys.Caption(loc.ToolColor, Hotkeys.Color), Hotkeys.Caption(loc.ToolRuler, Hotkeys.Ruler), Hotkeys.Caption(loc.ToolClip, Hotkeys.Clipboard) };
                for (int i = 0; i < 4; i++)
                {
                    var br = new RectangleF(rx + 12 + i * (bw4 + 6), cy + 32, bw4, 38);
                    bool hov = IsHover(b2Tags[i], 0);
                    FillRound(g, br, 10f, hov ? accentSoft : stagePane, hov ? accent : border, 1f);
                    using (var tb = new SolidBrush(hov ? accentText : ink))
                        g.DrawString(b2Lbls[i], chipFont, tb, br, fmtC);
                    if (recordZones) AddZone(br, b2Tags[i], 0);
                }
                string[] b3Tags = { "toolLiveDraw", "toolSpotlight", "toolMagnifier", "toolPresHud" };
                string[] b3Lbls = { Hotkeys.Caption(loc.ToolLiveDraw, Hotkeys.LiveDraw), Hotkeys.Caption(loc.ToolSpotlight, Hotkeys.Spotlight), Hotkeys.Caption(loc.ToolMagnifier, Hotkeys.Magnifier), loc.ToolPresHud };
                bool[] b3On = { false, current.SpotlightOn, current.MagnifierOn, current.PresHudOn };
                for (int i = 0; i < 4; i++)
                {
                    var br = new RectangleF(rx + 12 + i * (bw4 + 6), cy + 78, bw4, 38);
                    bool hov = IsHover(b3Tags[i], 0);
                    FillRound(g, br, 10f, b3On[i] ? teal : hov ? tealSoft : stagePane, b3On[i] || hov ? teal : border, b3On[i] ? 1.4f : 1f);
                    using (var tb = new SolidBrush(b3On[i] ? tealInk : hov ? (darkMode ? Color.FromArgb(94, 234, 212) : teal) : ink))
                        g.DrawString(b3Lbls[i], chipFont, tb, br, fmtC);
                    if (recordZones) AddZone(br, b3Tags[i], 0);
                }

                // Card 3: Smart Companion & .petpack (Note + Pomodoro evenly split; Squad moved cleanly to Settings -> General)
                cy = c2.Bottom + 9;
                var c3 = new RectangleF(rx, cy, rw, 206);
                FillRound(g, c3, 14f, card, border, 1f);
                g.DrawString(loc.ToolsCompSection, secFont, mutedB, new RectangleF(rx + 12, cy + 8, rw - 104, 18), fmtL);
                g.DrawString(loc.ToolsHotkeyHint, tinyFont, mutedB, new RectangleF(rx + rw - 96, cy + 8, 84, 18), fmtR);

                var noteR = new RectangleF(rx + 12, cy + 32, hw, 36);
                bool nHov = IsHover("toolNote", 0);
                FillRound(g, noteR, 10f, nHov ? accentSoft : stagePane, nHov ? accent : border, 1f);
                using (var tb = new SolidBrush(nHov ? accentText : ink)) g.DrawString(Hotkeys.Caption(loc.ToolStickyNote, Hotkeys.Note), chipFont, tb, noteR, fmtC);
                if (recordZones) AddZone(noteR, "toolNote", 0);

                var pomoR = new RectangleF(rx + 12 + hw + 8, cy + 32, hw, 36);
                bool pomoOn = !string.IsNullOrEmpty(current.PomodoroBadge);
                bool pmHov = IsHover("toolPomo", 0);
                FillRound(g, pomoR, 10f, pomoOn ? accent : pmHov ? accentSoft : stagePane, pomoOn || pmHov ? accent : border, pomoOn ? 1.4f : 1f);
                using (var tb = new SolidBrush(pomoOn ? accentInk : pmHov ? accentText : ink))
                    g.DrawString(pomoOn ? current.PomodoroBadge : loc.ToolPomodoro, chipFont, tb, pomoR, fmtC);
                if (recordZones) AddZone(pomoR, "toolPomo", 0);

                // 2x2 Companion Toggles
                string[] tgTags = { "toolMusic", "toolEye", "toolWater", "toolContext" };
                string[] tgLbls = { loc.ToolMusicDance, loc.ToolEyeRest, loc.ToolHydration, loc.ToolContextAware };
                bool[] tgVals = { current.MusicDance, current.EyeRest20, current.HydrationRem, current.ContextAware };
                for (int i = 0; i < 4; i++)
                {
                    int col = i % 2, row = i / 2;
                    var tr = new RectangleF(rx + 12 + col * (hw + 8), cy + 76 + row * 40, hw, 34);
                    DrawToggleTile(g, tr, tgLbls[i], tgVals[i], tgTags[i], stagePane, cardHover, border, accent, ink);
                    if (recordZones) AddZone(tr, tgTags[i], 0);
                }

                // Export / Import .petpack
                var expR = new RectangleF(rx + 12, cy + 160, hw, 36);
                bool eHov = IsHover("toolExpPack", 0);
                FillRound(g, expR, 10f, eHov ? accentSoft : stagePane, eHov ? accent : border, 1f);
                using (var tb = new SolidBrush(eHov ? accentText : ink)) g.DrawString(loc.ToolExportPack, chipFont, tb, expR, fmtC);
                if (recordZones) AddZone(expR, "toolExpPack", 0);

                var impR = new RectangleF(rx + 12 + hw + 8, cy + 160, hw, 36);
                bool iHov = IsHover("toolImpPack", 0);
                FillRound(g, impR, 10f, iHov ? tealSoft : stagePane, iHov ? teal : border, 1f);
                using (var tb = new SolidBrush(iHov ? (darkMode ? Color.FromArgb(94, 234, 212) : teal) : ink)) g.DrawString(loc.ToolImportPack, chipFont, tb, impR, fmtC);
                if (recordZones) AddZone(impR, "toolImpPack", 0);

                // Daily Stats Footer
                var statR = new RectangleF(rx, c3.Bottom + 8, rw, 34);
                FillRound(g, statR, 10f, stagePane, border, 1f);
                string statsTxt = !string.IsNullOrEmpty(current.StatsSummary) ? current.StatsSummary : DailyStats.FormatSummary(current.Lang);
                g.DrawString(statsTxt, noteFont, mutedB, new RectangleF(statR.X + 10, statR.Y, statR.Width - 20, statR.Height), fmtC);
            }
            else if (activeTab == 5)
            {
                // Tab 5: Support / Donate (Warm Tactile Mac App — Wise/Remitly + Offline VietQR & SWIFT)
                Color okCol = darkMode ? Color.FromArgb(74, 222, 128) : Color.FromArgb(20, 122, 75);
                Color okSoft = darkMode ? Color.FromArgb(23, 51, 38) : Color.FromArgb(231, 247, 239);

                var donPageBar = new RectangleF(rx, contentY - 4, rw, 34);
                FillRound(g, donPageBar, 11f, stagePane, border, 1f);
                string[] donPages = { loc.DonatePageWise, loc.DonatePageSwift };
                float dpW = (rw - 8f) / 2f;
                for (int i = 0; i < 2; i++)
                {
                    var pr = new RectangleF(donPageBar.X + 4 + i * dpW, donPageBar.Y + 4, dpW, 26);
                    bool act = activeDonatePage == i, hov = IsHover("donatePage", i);
                    if (act) FillRound(g, pr, 8f, card, accent, 1.3f);
                    else if (hov) FillRound(g, pr, 8f, cardHover, Color.Transparent, 0);
                    using (var pb = new SolidBrush(act ? accentText : hov ? ink : muted))
                        g.DrawString(donPages[i], chipFont, pb, pr, fmtC);
                    if (recordZones) AddZone(pr, "donatePage", i);
                }

                float bodyY = donPageBar.Bottom + 8f;
                if (activeDonatePage == 0)
                {
                    // Card 1: Wise / Remitly (Vietnam Bank Transfer)
                    var wiseCard = new RectangleF(rx, bodyY, rw, 250f);
                    FillRound(g, wiseCard, 12f, card, border, 1.05f);

                    const string wiseTitle = "Donate via Wise / Remitly";
                    float wiseTitleW = g.MeasureString(wiseTitle, secFont).Width;
                    g.DrawString(wiseTitle, secFont, inkB, new RectangleF(wiseCard.X + 14, wiseCard.Y + 9, wiseTitleW + 6, 24), fmtL);
                    var vndPill = new RectangleF(wiseCard.X + 14 + wiseTitleW + 8, wiseCard.Y + 12, 38, 18);
                    FillRound(g, vndPill, 9f, accentSoft, Color.Transparent, 0);
                    using (var vb = new SolidBrush(accentText))
                        g.DrawString("VND", tinyFont, vb, vndPill, fmtC);

                    bool allCopied = copiedDonateKey == "wiseAll";
                    bool allHov = IsHover("donateCopyAll", 0);
                    string allTxt = allCopied ? loc.DonateCopied : loc.DonateCopyAll;
                    float allTxtW = g.MeasureString(allTxt, tinyFont).Width;
                    float allBtnW = Math.Max(104f, Math.Min(132f, allTxtW + 34f));
                    var copyAllR = new RectangleF(wiseCard.Right - 12f - allBtnW, wiseCard.Y + 8, allBtnW, 26);
                    FillRound(g, copyAllR, 8f, allCopied ? okCol : allHov ? Color.FromArgb(228, accent) : accent, Color.Transparent, 0);
                    Color allFg = allCopied ? Color.White : accentInk;
                    float allGroupW = 14f + allTxtW;
                    float allStartX = copyAllR.X + Math.Max(7f, (copyAllR.Width - allGroupW) * 0.5f);
                    if (allCopied) DrawCheckIcon(g, allStartX + 4.5f, copyAllR.Y + 13f, allFg);
                    else DrawCopyIcon(g, allStartX + 4.5f, copyAllR.Y + 13f, allFg);
                    using (var ab = new SolidBrush(allFg))
                        g.DrawString(allTxt, tinyFont, ab, new RectangleF(allStartX + 14f, copyAllR.Y, copyAllR.Right - (allStartX + 14f) - 4f, copyAllR.Height), fmtL);
                    if (recordZones) AddZone(copyAllR, "donateCopyAll", 0);

                    float ry = wiseCard.Y + 42f;
                    const float rowH = 40f;
                    for (int i = 0; i < DonateInfo.WiseRows.Length; i++)
                    {
                        DonateInfo.FieldRow row = DonateInfo.WiseRows[i];
                        var rr = new RectangleF(wiseCard.X + 8, ry, rw - 16, rowH);
                        bool isDone = copiedDonateKey == ("wise_" + i);
                        bool rHov = IsHover("donateWiseRow", i);
                        using (var divP = new Pen(border, 1f))
                            g.DrawLine(divP, wiseCard.X + 12, ry, wiseCard.Right - 12, ry);
                        if (isDone || rHov)
                            FillRound(g, new RectangleF(rr.X, rr.Y + 2, rr.Width, rr.Height - 4), 7f, isDone ? okSoft : cardHover, Color.Transparent, 0);

                        g.DrawString(row.Label, noteFont, mutedB, new RectangleF(rr.X + 6, rr.Y, 158, rr.Height), fmtL);
                        Font valFont = row.Monospace ? monoFont : chipFont;
                        Color valCol = isDone ? okCol : row.Accent ? accentText : ink;
                        using (var vb = new SolidBrush(valCol))
                            g.DrawString(row.Value, valFont, vb, new RectangleF(rr.X + 168, rr.Y, rr.Width - 216, rr.Height), fmtL);

                        var btnR = new RectangleF(rr.Right - 36, rr.Y + 8, 28, 24);
                        FillRound(g, btnR, 6f, isDone ? okSoft : rHov ? card : stagePane, isDone ? okCol : rHov ? accent : border, 1f);
                        if (isDone) DrawCheckIcon(g, btnR.X + btnR.Width * 0.5f, btnR.Y + btnR.Height * 0.5f, okCol);
                        else DrawCopyIcon(g, btnR.X + btnR.Width * 0.5f, btnR.Y + btnR.Height * 0.5f, rHov ? accentText : muted);
                        if (recordZones) AddZone(rr, "donateWiseRow", i);
                        ry += rowH;
                    }

                    // Card 2: Offline VietQR (NAPAS 247 · VietinBank)
                    var qrCard = new RectangleF(rx, wiseCard.Bottom + 10f, rw, 214f);
                    FillRound(g, qrCard, 12f, card, border, 1.05f);

                    var qrFrame = new RectangleF(qrCard.X + 16, qrCard.Y + 22, 168, 168);
                    FillRound(g, qrFrame, 10f, Color.White, border, 1.1f);
                    Bitmap qr = GetVietQrBitmap();
                    var prevInterp = g.InterpolationMode;
                    var prevPix = g.PixelOffsetMode;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(qr, qrFrame.X + 8f, qrFrame.Y + 8f, 152f, 152f);
                    g.InterpolationMode = prevInterp;
                    g.PixelOffsetMode = prevPix;

                    float qx = qrFrame.Right + 16f, qw = qrCard.Right - qx - 16f;
                    g.DrawString(loc.DonateQrTitle, itemFont, inkB, new RectangleF(qx, qrCard.Y + 18, qw - 76, 20), fmtL);
                    var napasPill = new RectangleF(qrCard.Right - 88, qrCard.Y + 19, 72, 18);
                    FillRound(g, napasPill, 6f, stagePane, border, 1f);
                    g.DrawString("NAPAS 247", tinyFont, mutedB, napasPill, fmtC);

                    g.DrawString(loc.DonateQrDesc, noteFont, mutedB, new RectangleF(qx, qrCard.Y + 42, qw, 32), fmtWrap);

                    var qrMeta = new RectangleF(qx, qrCard.Y + 80, qw, 68);
                    FillRound(g, qrMeta, 9f, stagePane, border, 1f);
                    g.DrawString("VietinBank · BIN " + DonateInfo.BankBin, noteFont, mutedB, new RectangleF(qrMeta.X + 10, qrMeta.Y + 6, qrMeta.Width - 20, 17), fmtL);
                    g.DrawString(DonateInfo.AccountHolder, chipFont, inkB, new RectangleF(qrMeta.X + 10, qrMeta.Y + 24, qrMeta.Width - 20, 18), fmtL);
                    using (var ab = new SolidBrush(accentText))
                        g.DrawString(DonateInfo.AccountNumber, monoFont, ab, new RectangleF(qrMeta.X + 10, qrMeta.Y + 43, qrMeta.Width - 20, 19), fmtL);

                    float qbW = (qw - 8f) * 0.5f;
                    var cpAcctR = new RectangleF(qx, qrMeta.Bottom + 10, qbW, 32);
                    bool acctDone = copiedDonateKey == "qrAcct";
                    bool acctHov = IsHover("donateCopyAcct", 0);
                    FillRound(g, cpAcctR, 8f, acctDone ? okSoft : acctHov ? accentSoft : stagePane, acctDone ? okCol : acctHov ? accent : border, 1.05f);
                    Color acctFg = acctDone ? okCol : acctHov ? accentText : ink;
                    string acctTxt = acctDone ? loc.DonateCopied : loc.DonateCopyAcct;
                    float acctTxtW = Math.Min(cpAcctR.Width - 26f, g.MeasureString(acctTxt, tinyFont).Width);
                    float acctStartX = cpAcctR.X + Math.Max(7f, (cpAcctR.Width - (15f + acctTxtW)) * 0.5f);
                    if (acctDone) DrawCheckIcon(g, acctStartX + 4.5f, cpAcctR.Y + 16f, acctFg);
                    else DrawCopyIcon(g, acctStartX + 4.5f, cpAcctR.Y + 16f, acctFg);
                    using (var tb = new SolidBrush(acctFg))
                        g.DrawString(acctTxt, tinyFont, tb, new RectangleF(acctStartX + 15f, cpAcctR.Y, cpAcctR.Right - (acctStartX + 15f) - 4f, cpAcctR.Height), fmtL);
                    if (recordZones) AddZone(cpAcctR, "donateCopyAcct", 0);

                    var svQrR = new RectangleF(cpAcctR.Right + 8f, qrMeta.Bottom + 10, qbW, 32);
                    bool svDone = copiedDonateKey == "saveQr";
                    bool svHov = IsHover("donateSaveQr", 0);
                    FillRound(g, svQrR, 8f, svDone ? okSoft : svHov ? tealSoft : stagePane, svDone ? okCol : svHov ? teal : border, 1.05f);
                    Color svFg = svDone ? okCol : svHov ? (darkMode ? Color.FromArgb(94, 234, 212) : teal) : ink;
                    string svTxt = svDone ? "PNG ✓" : loc.DonateSaveQr;
                    float svTxtW = Math.Min(svQrR.Width - 26f, g.MeasureString(svTxt, tinyFont).Width);
                    float svStartX = svQrR.X + Math.Max(7f, (svQrR.Width - (15f + svTxtW)) * 0.5f);
                    if (svDone) DrawCheckIcon(g, svStartX + 4.5f, svQrR.Y + 16f, svFg);
                    else DrawDownloadIcon(g, svStartX + 4.5f, svQrR.Y + 16f, svFg);
                    using (var tb = new SolidBrush(svFg))
                        g.DrawString(svTxt, tinyFont, tb, new RectangleF(svStartX + 15f, svQrR.Y, svQrR.Right - (svStartX + 15f) - 4f, svQrR.Height), fmtL);
                    if (recordZones) AddZone(svQrR, "donateSaveQr", 0);
                }
                else
                {
                    // SWIFT International Wire Card (all 7 fields with clean multi-line wrapping)
                    var swiftCard = new RectangleF(rx, bodyY, rw, 404f);
                    FillRound(g, swiftCard, 12f, card, border, 1.05f);

                    const string swiftTitle = "SWIFT International Wire";
                    float swiftTitleW = g.MeasureString(swiftTitle, secFont).Width;
                    g.DrawString(swiftTitle, secFont, inkB, new RectangleF(swiftCard.X + 14, swiftCard.Y + 9, swiftTitleW + 6, 24), fmtL);
                    var bicPill = new RectangleF(swiftCard.X + 14 + swiftTitleW + 8, swiftCard.Y + 12, 72, 18);
                    FillRound(g, bicPill, 9f, accentSoft, Color.Transparent, 0);
                    using (var bb = new SolidBrush(accentText))
                        g.DrawString(DonateInfo.SwiftCode, tinyFont, bb, bicPill, fmtC);

                    bool allCopied = copiedDonateKey == "swiftAll";
                    bool allHov = IsHover("donateCopyAll", 1);
                    string allTxt = allCopied ? loc.DonateCopied : loc.DonateCopyAll;
                    float allTxtW = g.MeasureString(allTxt, tinyFont).Width;
                    float allBtnW = Math.Max(104f, Math.Min(132f, allTxtW + 34f));
                    var copyAllR = new RectangleF(swiftCard.Right - 12f - allBtnW, swiftCard.Y + 8, allBtnW, 26);
                    FillRound(g, copyAllR, 8f, allCopied ? okCol : allHov ? Color.FromArgb(228, accent) : accent, Color.Transparent, 0);
                    Color allFg = allCopied ? Color.White : accentInk;
                    float allGroupW = 14f + allTxtW;
                    float allStartX = copyAllR.X + Math.Max(7f, (copyAllR.Width - allGroupW) * 0.5f);
                    if (allCopied) DrawCheckIcon(g, allStartX + 4.5f, copyAllR.Y + 13f, allFg);
                    else DrawCopyIcon(g, allStartX + 4.5f, copyAllR.Y + 13f, allFg);
                    using (var ab = new SolidBrush(allFg))
                        g.DrawString(allTxt, tinyFont, ab, new RectangleF(allStartX + 14f, copyAllR.Y, copyAllR.Right - (allStartX + 14f) - 4f, copyAllR.Height), fmtL);
                    if (recordZones) AddZone(copyAllR, "donateCopyAll", 1);

                    float ry = swiftCard.Y + 42f;
                    for (int i = 0; i < DonateInfo.SwiftRows.Length; i++)
                    {
                        DonateInfo.FieldRow row = DonateInfo.SwiftRows[i];
                        float rowH = row.MultiLine ? 56f : 42f;
                        var rr = new RectangleF(swiftCard.X + 8, ry, rw - 16, rowH);
                        bool isDone = copiedDonateKey == ("swift_" + i);
                        bool rHov = IsHover("donateSwiftRow", i);
                        using (var divP = new Pen(border, 1f))
                            g.DrawLine(divP, swiftCard.X + 12, ry, swiftCard.Right - 12, ry);
                        if (isDone || rHov)
                            FillRound(g, new RectangleF(rr.X, rr.Y + 2, rr.Width, rr.Height - 4), 7f, isDone ? okSoft : cardHover, Color.Transparent, 0);

                        g.DrawString(row.Label, noteFont, mutedB, new RectangleF(rr.X + 6, rr.Y, 134, rr.Height), fmtL);
                        Font valFont = row.Monospace ? monoFont : chipFont;
                        Color valCol = isDone ? okCol : row.Accent ? accentText : ink;
                        using (var vb = new SolidBrush(valCol))
                            g.DrawString(row.Value, valFont, vb, new RectangleF(rr.X + 144, rr.Y + 2, rr.Width - 190, rr.Height - 4), row.MultiLine ? fmtWrap : fmtL);

                        var btnR = new RectangleF(rr.Right - 36, rr.Y + (rowH - 24f) * 0.5f, 28, 24);
                        FillRound(g, btnR, 6f, isDone ? okSoft : rHov ? card : stagePane, isDone ? okCol : rHov ? accent : border, 1f);
                        if (isDone) DrawCheckIcon(g, btnR.X + btnR.Width * 0.5f, btnR.Y + btnR.Height * 0.5f, okCol);
                        else DrawCopyIcon(g, btnR.X + btnR.Width * 0.5f, btnR.Y + btnR.Height * 0.5f, rHov ? accentText : muted);
                        if (recordZones) AddZone(rr, "donateSwiftRow", i);
                        ry += rowH;
                    }

                    using (var divP = new Pen(border, 1f))
                        g.DrawLine(divP, swiftCard.X + 12, ry, swiftCard.Right - 12, ry);
                    bool anySwiftCopied = copiedDonateKey.StartsWith("swift", StringComparison.Ordinal);
                    using (var hb = new SolidBrush(anySwiftCopied ? okCol : muted))
                        g.DrawString(anySwiftCopied ? loc.DonateCopied : loc.DonateClickHint, noteFont, hb, new RectangleF(swiftCard.X + 14, ry + 6, rw - 28, swiftCard.Bottom - ry - 12), fmtL);

                    var footR = new RectangleF(rx, swiftCard.Bottom + 10f, rw, 36f);
                    FillRound(g, footR, 10f, stagePane, border, 1f);
                    g.DrawString(loc.DonateDirectNote, noteFont, mutedB, new RectangleF(footR.X + 10, footR.Y, footR.Width - 20, footR.Height), fmtC);
                }
            }
        }

        using (var outP = new Pen(border, 1f))
            g.DrawRectangle(outP, 0.5f, 0.5f, LogicalW - 1f, LogicalH - 1f);
    }

    void EnsureStaticCache()
    {
        if (!staticDirty && staticCache != null && staticCache.Width == Width && staticCache.Height == Height)
            return;
        if (staticCache != null) { staticCache.Dispose(); staticCache = null; }
        if (Width <= 0 || Height <= 0) return;
        staticCache = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(staticCache))
        {
            g.ScaleTransform(dpi, dpi);
            RenderStaticTo(g, dark, true);
        }
        staticDirty = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        EnsureStaticCache();
        if (staticCache != null)
            e.Graphics.DrawImage(staticCache, new Rectangle(0, 0, Width, Height), new Rectangle(0, 0, staticCache.Width, staticCache.Height), GraphicsUnit.Pixel);
        e.Graphics.ScaleTransform(dpi, dpi);
        DrawStageContents(e.Graphics, dark);
        DrawVariantStripContents(e.Graphics);
        if (dragDropHover)
        {
            Color bg, titleBg, stagePane, card, cardHover, border, accent, accentSoft, accentInk, accentText, teal, tealSoft, tealInk, ink, muted;
            GetThemeColors(dark, current.Theme, out bg, out titleBg, out stagePane, out card, out cardHover, out border, out accent, out accentSoft, out accentInk, out accentText, out teal, out tealSoft, out tealInk, out ink, out muted);
            using (var veil = new SolidBrush(Color.FromArgb(dark ? 115 : 95, bg)))
                e.Graphics.FillRectangle(veil, 0, 0, LogicalW, LogicalH);
            using (var dashPen = new Pen(accent, 3f) { DashStyle = DashStyle.Dash })
            using (var path = RoundedRect(new RectangleF(10f, 10f, LogicalW - 20f, LogicalH - 20f), 16f))
                e.Graphics.DrawPath(dashPen, path);
            Locale loc = Locale.Get(current.Lang);
            EnsureFonts(loc.FontFamily ?? "Segoe UI");
            string msg = loc.DropPackOverlay;
            float pw = Math.Max(260f, e.Graphics.MeasureString(msg, nameFont).Width + 48f);
            var pill = new RectangleF((LogicalW - pw) * 0.5f, (LogicalH - 52f) * 0.5f, pw, 52f);
            FillRound(e.Graphics, pill, 16f, accent, Color.White, 2f);
            using (var tb = new SolidBrush(accentInk))
                e.Graphics.DrawString(msg, nameFont, tb, pill, fmtC);
        }
    }

    bool FindZone(Point clientPt, out string tag, out int idx)
    {
        float lx = clientPt.X / dpi, ly = clientPt.Y / dpi;
        for (int i = zones.Count - 1; i >= 0; i--)
        {
            if (zones[i].Rect.Contains(lx, ly))
            {
                tag = zones[i].Tag;
                idx = zones[i].Index;
                return true;
            }
        }
        tag = ""; idx = -1;
        return false;
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left) return;
        string tag; int idx;
        if (FindZone(e.Location, out tag, out idx) && tag == "stage")
        {
            stageYawOffset = 0;
            queuedPreviewDemo = "pet";
            currentActionIdx = -1;
            currentActionIsQuick = false;
            ignoreNextStageUp = true;
            MarkStaticDirty();
            Invalidate(GetStageClientRect());
            if (activeTab == 0) Invalidate(GetVariantStripClientRect());
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (volDragging)
        {
            UpdateVolumeFromClientX(e.X, false);
            return;
        }
        if (stageDragging)
        {
            int prevBucket = CurrentYawBucket();
            float curX = e.X / dpi;
            if (Math.Abs(curX - stageDragOriginX) > 4f) stageDragged = true;
            float delta = curX - stageDragLastX;
            stageYawOffset = Ease.Delta(stageYawOffset + delta * 0.022);
            stageDragLastX = curX;
            Invalidate(GetStageClientRect());
            if (activeTab == 0 && CurrentYawBucket() != prevBucket)
                Invalidate(GetVariantStripClientRect());
            return;
        }
        string tag; int idx;
        FindZone(e.Location, out tag, out idx);
        if (tag == "stage")
        {
            float lx = e.X / dpi, ly = e.Y / dpi;
            stagePointer = new PointF(Math.Max(30, Math.Min(218, (lx - 20) * 1.05f)), Math.Max(40, Math.Min(220, (ly - (TitleH + 36)) * 1.05f)));
        }
        if (tag != hoverTag || idx != hoverIndex)
        {
            hoverTag = tag; hoverIndex = idx;
            // CRITICAL: when a custom toy/signature cursor is active, NEVER switch to Cursors.Hand on buttons!
            // That way the user sees their newly selected custom cursor IMMEDIATELY right under the pointer!
            if (tag == "stage") Cursor = Cursors.SizeWE;
            else if (tag != "" && BlockedReason(current, tag) == null && !ShouldKeepSystemArrowCursor()) Cursor = Cursors.Hand;
            else Cursor = Cursors.Default;
            MarkStaticDirty();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!stageDragging && !volDragging && hoverTag != "") { hoverTag = ""; hoverIndex = -1; Cursor = Cursors.Default; MarkStaticDirty(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        string tag; int idx;
        FindZone(e.Location, out tag, out idx);
        if (recordingHotkey != 0 && tag != "hotkeyRecord")
        {
            recordingHotkey = 0;
            hotkeyWarning = "";
            MarkStaticDirty();
        }
        if (tag == "volSlider")
        {
            volDragging = true;
            Capture = true;
            UpdateVolumeFromClientX(e.X, false);
            return;
        }
        if (tag == "stage")
        {
            stageDragging = true;
            stageDragged = false;
            stageDragOriginX = stageDragLastX = e.X / dpi;
            Capture = true;
            Invalidate(GetStageClientRect());
            return;
        }
        if (tag == "" && e.Y / dpi <= TitleH)
        {
            ReleaseCapture();
            SendMessage(Handle, 0xA1, 0x2, 0);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        if (volDragging)
        {
            volDragging = false;
            Capture = false;
            UpdateVolumeFromClientX(e.X, true);
            return;
        }
        if (stageDragging)
        {
            stageDragging = false;
            Capture = false;
            if (ignoreNextStageUp)
            {
                ignoreNextStageUp = false;
            }
            else if (!stageDragged)
            {
                showcaseActive = false;
                queuedPreviewPress = 1;
                currentActionIdx = 4;
                currentActionIsQuick = false;
                if (ActionPicked != null) ActionPicked("pawLeft");
                MarkStaticDirty();
            }
            Invalidate(GetStageClientRect());
            return;
        }

        string tag; int idx;
        if (!FindZone(e.Location, out tag, out idx) || BlockedReason(current, tag) != null) return;

        if (tag == "hide") { HidePanel(); return; }
        if (tag == "pause") { if (PauseToggled != null) PauseToggled(); return; }
        if (tag == "hidePet" || tag == "hidePetCard") { Cursor = Cursors.Default; if (HidePetToggled != null) HidePetToggled(); return; }
        if (tag == "showBones") { if (ShowBonesToggled != null) ShowBonesToggled(); return; }
        if (tag == "throwYarn") { if (ThrowYarnRequested != null) ThrowYarnRequested(); return; }
        if (tag == "quit") { HidePanel(); if (QuitRequested != null) QuitRequested(); return; }
        if (tag == "tab") { activeTab = idx; recordingHotkey = 0; hotkeyWarning = ""; SyncLangSearchBox(false); MarkStaticDirty(); return; }
        if (tag == "group") { activeGroup = idx; MarkStaticDirty(); return; }
        if (tag == "theme") { if (ThemePicked != null) ThemePicked(idx); return; }
        if (tag == "power") { previewPower.Clear(); if (PowerOverridePicked != null) PowerOverridePicked(idx); return; }
        if (tag == "shading") { if (ShadingChanged != null) ShadingChanged(idx); return; }
        if (tag == "outline") { if (OutlineChanged != null) OutlineChanged(idx); return; }
        if (tag == "coatVariant") { if (CoatVariantChanged != null) CoatVariantChanged(idx); return; }
        if (tag == "furReset") { if (CustomFurChanged != null) CustomFurChanged(-1); return; }
        if (tag == "furSwatch") { if (CustomFurChanged != null) CustomFurChanged(FurSwatches[idx]); return; }
        if (tag == "furPicker") { int picked = PickColorDialog(current.CustomFurRgb); if (picked >= 0 && CustomFurChanged != null) CustomFurChanged(picked); return; }
        if (tag == "markReset") { if (CustomMarkChanged != null) CustomMarkChanged(-1); return; }
        if (tag == "markSwatch") { if (CustomMarkChanged != null) CustomMarkChanged(MarkSwatches[idx]); return; }
        if (tag == "markPicker") { int picked = PickColorDialog(current.CustomMarkRgb); if (picked >= 0 && CustomMarkChanged != null) CustomMarkChanged(picked); return; }
        if (tag == "eyeReset") { if (CustomEyeChanged != null) CustomEyeChanged(-1); return; }
        if (tag == "eyeSwatch") { if (CustomEyeChanged != null) CustomEyeChanged(EyeSwatches[idx]); return; }
        if (tag == "eyePicker") { int picked = PickColorDialog(current.CustomEyeRgb); if (picked >= 0 && CustomEyeChanged != null) CustomEyeChanged(picked); return; }
        if (tag == "idleToy")
        {
            if (IdleToyPicked != null) IdleToyPicked(idx);
            if (idx != IdleToys.None)
            {
                showcaseActive = false;
                queuedPreviewDemo = "playToy";
                currentActionIdx = 14;
                currentActionIsQuick = false;
                MarkStaticDirty();
            }
            return;
        }
        if (tag == "coat") { stageYawOffset = 0; currentActionIdx = -1; if (CoatPicked != null) CoatPicked(idx); return; }
        if (tag == "randomCoat")
        {
            int next = (current.Coat + 1 + rng.Next(Characters.Count - 1)) % Characters.Count;
            activeGroup = Characters.GroupOf(next);
            stageYawOffset = 0;
            currentActionIdx = -1;
            if (CoatPicked != null) CoatPicked(next);
            return;
        }
        if (tag == "size") { if (SizePicked != null) SizePicked(idx); return; }
        if (tag == "cursor")
        {
            Cursor = Cursors.Default;
            bool hasCustom = current.HasCustomSuite || (!String.IsNullOrEmpty(current.CustomCursorPath) && System.IO.File.Exists(current.CustomCursorPath));
            if (idx == CursorToys.Custom && !hasCustom)
            {
                if (CustomCursorRequested != null) CustomCursorRequested();
            }
            else if (CursorPicked != null) CursorPicked(idx);
            return;
        }
        if (tag == "cursorImport") { if (CustomCursorRequested != null) CustomCursorRequested(); return; }
        if (tag == "cursorAdvanced") { if (AdvancedCursorRequested != null) AdvancedCursorRequested(); return; }
        if (tag == "markerReset") { if (MarkerRgbChanged != null) MarkerRgbChanged(-1); return; }
        if (tag == "markerSwatch") { if (MarkerRgbChanged != null) MarkerRgbChanged(MarkerSwatches[idx]); return; }
        if (tag == "markerPicker") { int picked = PickColorDialog(current.MarkerRgb); if (picked >= 0 && MarkerRgbChanged != null) MarkerRgbChanged(picked); return; }
        if (tag == "markerSize") { if (MarkerSizeChanged != null) MarkerSizeChanged(idx); return; }
        if (tag == "fullCursorPack") { Cursor = Cursors.Default; if (FullCursorPackToggled != null) FullCursorPackToggled(); return; }
        if (tag == "laserTrail") { if (LaserTrailToggled != null) LaserTrailToggled(); return; }
        if (tag == "toyReaction") { if (ToyReactionToggled != null) ToyReactionToggled(); return; }
        if (tag == "safeClearance") { if (SafeClearanceToggled != null) SafeClearanceToggled(); return; }
        if (tag == "volMute") { if (VolumeMuteToggled != null) VolumeMuteToggled(); return; }
        if (tag == "hotkeyRecord") { recordingHotkey = recordingHotkey == idx ? 0 : idx; hotkeyWarning = ""; MarkStaticDirty(); return; }
        if (tag == "hotkeyReset") { recordingHotkey = 0; hotkeyWarning = ""; if (HotkeyChanged != null) HotkeyChanged(idx, Hotkeys.DefaultMods(idx), Hotkeys.DefaultKey(idx)); MarkStaticDirty(); return; }
        if (tag == "opac") { if (OpacityPicked != null) OpacityPicked(idx); return; }
        if (tag == "yarn") { if (YarnToggled != null) YarnToggled(); return; }
        if (tag == "captureHide") { if (CaptureHideToggled != null) CaptureHideToggled(); return; }
        if (tag == "hideTyping") { if (HideTypingToggled != null) HideTypingToggled(); return; }
        if (tag == "bongoType") { if (BongoOnTypeToggled != null) BongoOnTypeToggled(); return; }
        if (tag == "setPage")
        {
            activeSettingsPage = idx;
            recordingHotkey = 0;
            hotkeyWarning = "";
            if (idx == 1) { langHighlightIdx = String.IsNullOrEmpty(langSearchText) ? current.Lang : 0; langKbNavActive = false; }
            SyncLangSearchBox(idx == 1);
            MarkStaticDirty();
            return;
        }
        if (tag == "openLangSearch")
        {
            activeTab = 3;
            activeSettingsPage = 1;
            recordingHotkey = 0;
            hotkeyWarning = "";
            langHighlightIdx = String.IsNullOrEmpty(langSearchText) ? current.Lang : 0;
            langKbNavActive = false;
            SyncLangSearchBox(true);
            MarkStaticDirty();
            return;
        }
        if (tag == "langSearchFocus") { SyncLangSearchBox(true); MarkStaticDirty(); return; }
        if (tag == "langSearchClear")
        {
            langSearchBox.Text = "";
            langSearchText = "";
            langHighlightIdx = current.Lang;
            langKbNavActive = false;
            SyncLangSearchBox(true);
            MarkStaticDirty();
            return;
        }
        if (tag == "donatePage") { activeDonatePage = idx == 1 ? 1 : 0; MarkStaticDirty(); return; }
        if (tag == "donateWiseRow" && idx >= 0 && idx < DonateInfo.WiseRows.Length) { CopyDonateValue(DonateInfo.WiseRows[idx].Value, "wise_" + idx); return; }
        if (tag == "donateSwiftRow" && idx >= 0 && idx < DonateInfo.SwiftRows.Length) { CopyDonateValue(DonateInfo.SwiftRows[idx].Value, "swift_" + idx); return; }
        if (tag == "donateCopyAll") { CopyDonateValue(idx == 1 ? DonateInfo.FormatSwiftBlock() : DonateInfo.FormatWiseBlock(), idx == 1 ? "swiftAll" : "wiseAll"); return; }
        if (tag == "donateCopyAcct") { CopyDonateValue(DonateInfo.AccountNumber, "qrAcct"); return; }
        if (tag == "donateSaveQr") { SaveVietQrPng(); return; }
        if (tag == "actPage") { activeActionPage = (idx >= 0 && idx <= 2) ? idx : 0; MarkStaticDirty(); return; }
        if (tag == "reaction") { if (ReactionToggled != null) ReactionToggled(1 << idx); return; }
        if (tag == "reactionsReset") { if (ReactionsResetRequested != null) ReactionsResetRequested(); return; }
        if (tag == "showcase")
        {
            showcaseActive = !showcaseActive;
            if (showcaseActive)
            {
                showcaseIdx = 0;
                showcaseNextAt = watch.Elapsed.TotalSeconds + 2.4;
                TriggerShowcaseStep(0);
            }
            else
            {
                MarkStaticDirty();
            }
            return;
        }
        if (tag == "hideFullscreen") { if (HideFullscreenToggled != null) HideFullscreenToggled(); return; }
        if (tag == "shrinkMenu") { if (ShrinkMenuToggled != null) ShrinkMenuToggled(); return; }
        if (tag == "allowSleep") { if (AllowSleepToggled != null) AllowSleepToggled(); return; }
        if (tag == "avoidText") { if (AvoidTextToggled != null) AvoidTextToggled(); return; }
        if (tag == "findSpace") { if (FindSpaceToggled != null) FindSpaceToggled(); return; }
        if (tag == "reactSystem") { if (ReactSystemToggled != null) ReactSystemToggled(); return; }
        if (tag == "startLogin") { if (StartLoginToggled != null) StartLoginToggled(); return; }
        if (tag == "lang") { if (LangPicked != null) LangPicked(idx); return; }
        if (tag == "toolSnip") { if (SnipRequested != null) SnipRequested(); return; }
        if (tag == "toolPin") { if (PinClipboardRequested != null) PinClipboardRequested(); return; }
        if (tag == "toolHistory") { if (CaptureHistoryRequested != null) CaptureHistoryRequested(); return; }
        if (tag == "toolGif") { if (GifRecordRequested != null) GifRecordRequested(); return; }
        if (tag == "toolCapPet") { if (CaptureWithPetToggled != null) CaptureWithPetToggled(); return; }
        if (tag == "toolShelf") { if (DropShelfRequested != null) DropShelfRequested(); return; }
        if (tag == "toolOcr") { if (OcrRequested != null) OcrRequested(); return; }
        if (tag == "toolColor") { if (ColorPickerRequested != null) ColorPickerRequested(); return; }
        if (tag == "toolRuler") { if (PixelRulerRequested != null) PixelRulerRequested(); return; }
        if (tag == "toolClip") { if (ClipboardHistoryRequested != null) ClipboardHistoryRequested(); return; }
        if (tag == "toolLiveDraw") { if (LiveDrawRequested != null) LiveDrawRequested(); return; }
        if (tag == "toolSpotlight") { if (SpotlightToggled != null) SpotlightToggled(); return; }
        if (tag == "toolMagnifier") { if (MagnifierToggled != null) MagnifierToggled(); return; }
        if (tag == "toolPresHud") { if (PresHudToggled != null) PresHudToggled(); return; }
        if (tag == "toolNote") { if (StickyNoteRequested != null) StickyNoteRequested(); return; }
        if (tag == "toolPomo") { if (PomodoroToggled != null) PomodoroToggled(); return; }
        if (tag == "toolSquad") { if (SquadCountPicked != null) SquadCountPicked(idx); return; }
        if (tag == "toolMusic") { if (MusicDanceToggled != null) MusicDanceToggled(); return; }
        if (tag == "toolEye") { if (EyeRestToggled != null) EyeRestToggled(); return; }
        if (tag == "toolWater") { if (HydrationToggled != null) HydrationToggled(); return; }
        if (tag == "toolContext") { if (ContextAwareToggled != null) ContextAwareToggled(); return; }
        if (tag == "toolExpPack") { if (ExportPackRequested != null) ExportPackRequested(); return; }
        if (tag == "toolImpPack") { if (ImportPackRequested != null) ImportPackRequested(); return; }
        if (tag == "quick" || tag == "action")
        {
            showcaseActive = false;
            string key;
            if (tag == "quick")
            {
                key = idx == 0 ? "wash" : idx == 1 ? "playToy" : "swats3";
                currentActionIdx = idx;
                currentActionIsQuick = true;
            }
            else
            {
                key = ActionKeys[idx];
                currentActionIdx = idx;
                currentActionIsQuick = false;
            }
            if (key == "swats3") queuedPreviewPress = 3;
            else queuedPreviewDemo = key;
            if (ActionPicked != null) ActionPicked(key);
            MarkStaticDirty();
        }
    }

    public Bitmap Snapshot(State s, int tab, bool darkMode, int actionPage = 0, string previewLangSearch = "", double previewYaw = 0.0)
    {
        current = s;
        activeGroup = Characters.GroupOf(s.Coat);
        RefreshCustomThumb();
        activeTab = tab;
        activeActionPage = (actionPage >= 0 && actionPage <= 2) ? actionPage : 0;
        activeSettingsPage = (actionPage >= 0 && actionPage <= 2) ? actionPage : 0;
        activeDonatePage = actionPage == 1 ? 1 : 0;
        langSearchText = previewLangSearch ?? "";
        langHighlightIdx = 0;
        copiedDonateKey = "";
        hoverTag = ""; hoverIndex = -1;
        recordingHotkey = 0;
        hotkeyWarning = "";
        showcaseActive = false;
        dragDropHover = false;
        stageYawOffset = previewYaw;
        if (previewCat == null) previewCat = new Cat(2);
        previewPower.Clear();
        stageReset = true;
        StepPreview(1.0, .016);
        PowerKind effP = Characters.EffectivePower(s.Coat, s.PowerOverride);
        if (effP != PowerKind.None)
        {
            for (int f = 0; f < 14; f++)
            {
                previewPower.Step(0.032, effP, Characters.Get(s.Coat), 124f, 200f, 1.18f, "run", f == 6 ? 1 : 0, false, 142f, 178f, -180f, 0f, false);
            }
        }
        float sc = Math.Max(1f, s.Dpi);
        var bmp = new Bitmap((int)Math.Ceiling(LogicalW * sc), (int)Math.Ceiling(LogicalH * sc), PixelFormat.Format32bppPArgb);
        bmp.SetResolution(96f * sc, 96f * sc);
        using (var g = Graphics.FromImage(bmp))
        {
            g.ScaleTransform(sc, sc);
            RenderStaticTo(g, darkMode, false);
            DrawStageContents(g, darkMode, true);
            DrawVariantStripContents(g);
        }
        return bmp;
    }

    internal void VerifyHitZonesSelfTest()
    {
        var savedState = current;
        int savedTab = activeTab, savedActPage = activeActionPage, savedSetPage = activeSettingsPage, savedDonPage = activeDonatePage, savedGrp = activeGroup;
        string savedSearch = langSearchText;
        try
        {
            var probe = new State
            {
                Coat = Characters.PawSiamese, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0,
                CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 0, SquadCount = 1,
                CoatVariant = 1, CustomFurRgb = -1, CustomEyeRgb = -1, CustomMarkRgb = 0xCC4488,
                ReactionMask = ReactionFlags.All, Dpi = 1.0f
            };
            // Cover ALL 6 tabs and ALL sub-pages/groups (including language search active & empty-match views)
            int[,] views =
            {
                { 0, 0, 0 }, { 0, 0, 1 }, { 0, 0, 2 }, { 0, 0, 3 }, { 0, 0, 4 },
                { 1, 0, 0 },
                { 2, 0, 0 }, { 2, 1, 0 }, { 2, 2, 0 },
                { 3, 0, 0 }, { 3, 1, 0 }, { 3, 1, 1 }, { 3, 1, 2 }, { 3, 2, 0 },
                { 4, 0, 0 },
                { 5, 0, 0 }, { 5, 1, 0 }
            };
            using (var bmp = new Bitmap((int)LogicalW, (int)LogicalH, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                for (int vi = 0; vi < views.GetLength(0); vi++)
                {
                    current = probe;
                    activeTab = views[vi, 0];
                    int sub = views[vi, 1];
                    int extra = views[vi, 2];
                    activeGroup = activeTab == 0 ? extra : Characters.GroupOf(probe.Coat);
                    activeActionPage = activeTab == 2 ? sub : 0;
                    activeSettingsPage = activeTab == 3 ? sub : 0;
                    activeDonatePage = activeTab == 5 ? sub : 0;
                    langSearchText = (activeTab == 3 && sub == 1) ? (extra == 1 ? "vi" : extra == 2 ? "zzzz_none" : "") : "";
                    RenderStaticTo(g, false, true);
                    for (int i = 0; i < zones.Count; i++)
                    {
                        RectangleF ri = zones[i].Rect;
                        if (ri.Left < -0.5f || ri.Top < -0.5f || ri.Right > LogicalW + 0.5f || ri.Bottom > LogicalH + 0.5f)
                            throw new InvalidOperationException("Studio hit zone out of bounds on tab " + activeTab + "/" + sub + ": " + zones[i].Tag + " " + ri);
                        if (ri.Width < 23.9f || ri.Height < 23.9f)
                            throw new InvalidOperationException("Studio hit zone below 24x24px on tab " + activeTab + "/" + sub + ": " + zones[i].Tag + "[" + zones[i].Index + "] " + ri);
                        for (int j = i + 1; j < zones.Count; j++)
                        {
                            RectangleF rj = zones[j].Rect;
                            float ow = Math.Min(ri.Right, rj.Right) - Math.Max(ri.Left, rj.Left);
                            float oh = Math.Min(ri.Bottom, rj.Bottom) - Math.Max(ri.Top, rj.Top);
                            if (ow > 0.1f && oh > 0.1f)
                                throw new InvalidOperationException("Studio hit zone overlap on tab " + activeTab + "/" + sub + ": " + zones[i].Tag + "[" + zones[i].Index + "] vs " + zones[j].Tag + "[" + zones[j].Index + "]");
                        }
                    }
                }
            }
        }
        finally
        {
            current = savedState;
            activeTab = savedTab;
            activeActionPage = savedActPage;
            activeSettingsPage = savedSetPage;
            activeDonatePage = savedDonPage;
            activeGroup = savedGrp;
            langSearchText = savedSearch;
            zones.Clear();
        }
    }
}
