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
// - 30 real-time 3D characters across 4 groups (Cats, Chiikawa, Secret Life of Pets, Superheroes)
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

    const float LogicalW = 820f, LogicalH = 656f;
    const float TitleH = 54f, LeftW = 288f;
    const int WM_DPICHANGED = 0x02E0;

    public sealed class State
    {
        public int Coat, Size, VolumeIndex, OpacityIndex, Lang, CursorToy;
        public int PowerOverride, IdleToyMode, Theme, SquadCount;
        public bool Yarn, HideFromCapture, Paused, LaserTrail, ToyReaction, HidePet;
        public bool HideWhileTyping, HideOnFullscreen, ShrinkOnMenu, AllowSleep, ReactSystem, StartAtLogin, ShowBones, YarnBallOut;
        public bool CaptureWithPet, SpotlightOn, MagnifierOn, PresHudOn, MusicDance, EyeRest20, HydrationRem, ContextAware;
        public string CustomCursorPath, PomodoroBadge, StatsSummary;
        public float Dpi;
    }

    public event Action<int> CoatPicked;
    public event Action<int> CursorPicked;
    public event Action CustomCursorRequested;
    public event Action LaserTrailToggled;
    public event Action ToyReactionToggled;
    public event Action HidePetToggled;
    public event Action ThrowYarnRequested;
    public event Action ShowBonesToggled;
    public event Action<string> ActionPicked;
    public event Action<int> SizePicked;
    public event Action<int> PowerOverridePicked;
    public event Action<int> IdleToyPicked;
    public event Action<int> ThemePicked;
    public event Action<int> VolumePicked;
    public event Action<int> OpacityPicked;
    public event Action YarnToggled;
    public event Action CaptureHideToggled;
    public event Action HideTypingToggled;
    public event Action HideFullscreenToggled;
    public event Action ShrinkMenuToggled;
    public event Action AllowSleepToggled;
    public event Action ReactSystemToggled;
    public event Action StartLoginToggled;
    public event Action<int> LangPicked;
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

    struct HitZone
    {
        public RectangleF Rect;
        public string Tag;
        public int Index;
    }

    static readonly string[] ActionKeys =
    {
        "wash", "knead", "pounce", "meow",
        "pawLeft", "pawRight", "pawBoth", "roll",
        "purr360", "spinFall", "sleep", "wake",
        "earScratch", "peekBug", "playToy", "startle"
    };
    static readonly int[] VolLevels = { 0, 15, 35, 65, 100 };
    static readonly int[] OpacLevels = { 40, 60, 75, 90, 100 };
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
    readonly Random rng = new Random();
    Cat previewCat, miniThumbCat;
    GraphicsPath stageClipPath;
    Bitmap customThumb;
    Bitmap staticCache;
    bool staticDirty = true;
    string customThumbPath = "";
    State current = new State { Dpi = 1f, Size = 2, OpacityIndex = 4, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, LaserTrail = true, ToyReaction = true, AllowSleep = true, ReactSystem = true };

    string cachedFontFamily = "";
    Font titleFont, badgeFont, btnFont, secFont, nameFont, subFont, chipFont, tabFont, itemFont, noteFont, tinyFont;
    StringFormat fmtL, fmtC, fmtR, fmtWrap;

    float dpi = 1f;
    bool dark;
    int activeTab;       // 0 = Characters, 1 = Cursor, 2 = Actions & Toys, 3 = Settings, 4 = Tools
    int activeGroup = 1; // 0 = Cats, 1 = Chiikawa, 2 = Secret Life of Pets, 3 = Superheroes
    string hoverTag = "";
    int hoverIndex = -1;
    double lastTick;
    string queuedPreviewDemo = "";
    int queuedPreviewPress;
    PointF stagePointer = new PointF(124, 158);
    bool stageReset = true;
    int currentActionIdx = -1;
    bool currentActionIsQuick;

    // Interactive 360-degree stage rotation
    double stageYawOffset;
    bool stageDragging, stageDragged, ignoreNextStageUp;
    float stageDragOriginX, stageDragLastX;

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
                    e.Effect = DragDropEffects.Copy;
            }
        };
        DragDrop += delegate(object s, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] fs = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (fs != null && fs.Length > 0 && fs[0].EndsWith(".petpack", StringComparison.OrdinalIgnoreCase) && PetPackDropped != null)
                    PetPackDropped(fs[0]);
            }
        };

        stageTimer.Interval = 16;
        stageTimer.Tick += OnStageTick;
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
        else
        {
            scaleMul = 1.0f;
            yFrac = 0.96f;
        }
    }

    public static Bitmap RenderRoundPortrait(int charId, int px)
    {
        using (var c = new Cat(px >= 48 ? 2 : 1))
            return RenderRoundPortraitWithCat(c, charId, px);
    }

    static Bitmap RenderRoundPortraitWithCat(Cat c, int charId, int px)
    {
        if (charId < 0 || charId >= Characters.Count) charId = 0;
        var bmp = new Bitmap(px, px, PixelFormat.Format32bppPArgb);
        CharacterSpec spec = Characters.Get(charId);
        int tintRgb = spec.Costume != CostumeKind.None ? spec.Mark : spec.Fur;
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
            c.Draw(g, charId, pose, 0.25, false);
            g.Restore(sv);
            using (var rim = new Pen(Color.FromArgb(65, 40, 32, 28), Math.Max(1f, px * 0.04f)))
                g.DrawEllipse(rim, 1f, 1f, px - 2f, px - 2f);
        }
        return bmp;
    }

    Bitmap GetRoundBadge(int charId)
    {
        if (charId < 0 || charId >= Characters.Count) charId = 0;
        if (roundBadges[charId] == null)
        {
            if (previewCat == null) previewCat = new Cat(2);
            roundBadges[charId] = RenderRoundPortraitWithCat(previewCat, charId, 56);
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
        tabFont = new Font(ff, 13f, FontStyle.Bold, GraphicsUnit.Pixel);
        itemFont = new Font(ff, 11.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        noteFont = new Font(ff, 10.6f, FontStyle.Regular, GraphicsUnit.Pixel);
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
        if (fmtL != null) { fmtL.Dispose(); fmtL = null; }
        if (fmtC != null) { fmtC.Dispose(); fmtC = null; }
        if (fmtR != null) { fmtR.Dispose(); fmtR = null; }
        if (fmtWrap != null) { fmtWrap.Dispose(); fmtWrap = null; }
        cachedFontFamily = "";
    }

    static bool DetectDarkTheme()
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
        MarkStaticDirty();
    }

    protected override void WndProc(ref Message m)
    {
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
            DisposeFonts();
            if (staticCache != null) { staticCache.Dispose(); staticCache = null; }
            if (stageClipPath != null) { stageClipPath.Dispose(); stageClipPath = null; }
            if (previewCat != null) { previewCat.Dispose(); previewCat = null; }
            if (miniThumbCat != null) { miniThumbCat.Dispose(); miniThumbCat = null; }
            if (customThumb != null) { customThumb.Dispose(); customThumb = null; }
            for (int i = 0; i < miniThumbs.Length; i++)
            {
                if (miniThumbs[i] != null) { miniThumbs[i].Dispose(); miniThumbs[i] = null; }
                if (roundBadges[i] != null) { roundBadges[i].Dispose(); roundBadges[i] = null; }
            }
        }
        base.Dispose(disposing);
    }

    Bitmap GetMiniThumb(int charId)
    {
        if (charId < 0 || charId >= Characters.Count) charId = 0;
        if (miniThumbs[charId] != null) return miniThumbs[charId];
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
            miniThumbCat.Draw(g, charId, p, 0.25, false);
        }
        miniThumbs[charId] = bmp;
        return bmp;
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
        MarkStaticDirty();
    }

    public void OpenNear(Point cursorScreen, Rectangle workArea, State s)
    {
        current = s;
        activeGroup = Characters.GroupOf(s.Coat);
        RefreshCustomThumb();
        dark = DetectDarkTheme();
        float rawDpi = Math.Max(1f, s.Dpi);
        dpi = Math.Max(0.75f, Math.Min(rawDpi, Math.Min((workArea.Width - 20f) / LogicalW, (workArea.Height - 20f) / LogicalH)));
        int w = (int)Math.Ceiling(LogicalW * dpi);
        int h = (int)Math.Ceiling(LogicalH * dpi);
        Size = new Size(w, h);
        if (previewCat == null) previewCat = new Cat(2);

        int x = workArea.Left + (workArea.Width - w) / 2;
        int y = workArea.Top + (workArea.Height - h) / 2;
        int cx = cursorScreen.X - w / 2, cy = cursorScreen.Y - h / 2;
        int pad = (int)Math.Round(12 * dpi);
        x = Math.Max(workArea.Left + pad, Math.Min(workArea.Right - w - pad, (x + cx * 2) / 3));
        y = Math.Max(workArea.Top + pad, Math.Min(workArea.Bottom - h - pad, (y + cy * 2) / 3));
        Location = new Point(x, y);

        hoverTag = ""; hoverIndex = -1;
        Cursor = Cursors.Default;
        stageReset = true;
        stageYawOffset = 0;
        previewPower.Clear();
        lastTick = watch.Elapsed.TotalSeconds;
        ApplyDwmFrame();
        staticDirty = true;
        if (!Visible) Show();
        Activate();
        BringToFront();
        stageTimer.Start();
        Invalidate();
    }

    public void HidePanel()
    {
        stageTimer.Stop();
        hoverTag = ""; hoverIndex = -1;
        Cursor = Cursors.Default;
        if (Visible) Hide();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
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
        if (e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D5)
        {
            activeTab = (int)(e.KeyCode - Keys.D1);
            MarkStaticDirty();
            e.Handled = true;
            return;
        }
        if (e.KeyCode == Keys.Space)
        {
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
        StepPreview(now, dt);
        if (staticDirty) Invalidate();
        else Invalidate(GetStageClientRect());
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

        // Live GPU Power preview in Studio stage (with running drift so trails stream!)
        PowerKind effPow = Characters.EffectivePower(current.Coat, current.PowerOverride);
        CharacterSpec sp = Characters.Get(current.Coat);
        RectangleF sr = StageLogicalRect;
        float feetX = sr.Width * 0.5f;
        float feetY = sr.Height * 0.77f;
        float driftX = (previewKitten.state == "run" || previewKitten.state == "pounce") ? -175f : 0f;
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

    void DrawToggleTile(Graphics g, RectangleF r, string label, bool on, bool hov, Color bgFill, Color hovFill, Color border, Color accent, Color ink)
    {
        FillRound(g, r, 10f, hov ? hovFill : bgFill, on || hov ? accent : border, on ? 1.25f : 1f);
        using (var tb = new SolidBrush(ink))
            g.DrawString(label, tinyFont, tb, new RectangleF(r.X + 10, r.Y, r.Width - 48, r.Height), fmtL);
        var tr = new RectangleF(r.Right - 38, r.Y + (r.Height - 18) * 0.5f, 30, 18);
        FillRound(g, tr, 9f, on ? accent : border, Color.Transparent, 0);
        using (var kb = new SolidBrush(Color.White))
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

    void DrawStageContents(Graphics g, bool darkMode)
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
        previewCat.Draw(g, current.Coat, drawPose, watch.Elapsed.TotalSeconds, current.ShowBones, current.Lang, current.Theme);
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
            var badgeR = new RectangleF(badgeX, (TitleH - 22) * .5f, 52, 22);
            FillRound(g, badgeR, 7f, stagePane, border, 1f);
            g.DrawString("Alt+P", badgeFont, mutedB, badgeR, fmtC);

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
                if (recordZones) AddZone(dr, "theme", t);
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
            string statusLine = !string.IsNullOrEmpty(actionTxt) ? actionTxt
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

            string[] tabLabels = { loc.TabLook, loc.TabCursor, loc.TabActions, loc.TabSettings, loc.TabTools };
            float tabW = (rw - 8) / 5f;
            for (int i = 0; i < 5; i++)
            {
                var tr = new RectangleF(tabBarR.X + 4 + i * tabW, tabBarR.Y + 4, tabW, 32);
                bool active = activeTab == i, hov = IsHover("tab", i);
                if (active) FillRound(g, tr, 10f, accent, accent, 0);
                else if (hov) FillRound(g, tr, 10f, cardHover, Color.Transparent, 0);
                using (var tb = new SolidBrush(active ? accentInk : hov ? ink : muted))
                    g.DrawString(tabLabels[i], tabFont, tb, tr, fmtC);
                if (recordZones) AddZone(tr, "tab", i);
            }

            float contentY = tabBarR.Bottom + 12;

            if (activeTab == 0)
            {
                // 4-Group filter bar: Cats (8) | Chiikawa (8) | SLOP (8) | Superheroes (6)
                var grpBar = new RectangleF(rx, contentY, rw, 34);
                FillRound(g, grpBar, 11f, stagePane, border, 1f);
                float[] gWeights = { 0.21f, 0.22f, 0.34f, 0.23f };
                float gx = grpBar.X + 4;
                float gAvail = rw - 8;
                for (int gIdx = 0; gIdx < Characters.GroupTotal; gIdx++)
                {
                    float gw = gAvail * gWeights[gIdx];
                    var gr = new RectangleF(gx, grpBar.Y + 4, gw, 26);
                    gx += gw;
                    bool gAct = activeGroup == gIdx, gHov = IsHover("group", gIdx);
                    if (gAct) FillRound(g, gr, 8f, card, accent, 1.3f);
                    else if (gHov) FillRound(g, gr, 8f, cardHover, Color.Transparent, 0);
                    using (var gb = new SolidBrush(gAct ? accentText : gHov ? ink : muted))
                        g.DrawString(loc.GroupNames[gIdx], tinyFont, gb, gr, fmtC);
                    if (recordZones) AddZone(gr, "group", gIdx);
                }

                // 2x4 Grid for characters in active group (6 or 8)
                int startId = Characters.GroupStart[activeGroup];
                int gCount = Characters.GroupCount[activeGroup];
                float cy = grpBar.Bottom + 10, cGap = 10f, rGap = 8f;
                float cw = (rw - cGap) / 2f, ch = 58f;
                for (int slot = 0; slot < gCount; slot++)
                {
                    int charId = startId + slot;
                    int col = slot % 2, row = slot / 2;
                    var cr = new RectangleF(rx + col * (cw + cGap), cy + row * (ch + rGap), cw, ch);
                    bool sel = current.Coat == charId, hov = IsHover("coat", charId);
                    FillRound(g, cr, 12f, sel ? accentSoft : hov ? cardHover : card, sel ? accent : hov ? accent : border, sel ? 1.8f : 1.05f);
                    Bitmap thumb = GetMiniThumb(charId);
                    g.DrawImage(thumb, cr.X + 7, cr.Y + (ch - 44f) * .5f, 44f, 44f);
                    using (var tb = new SolidBrush(sel ? (darkMode ? Color.White : accentText) : ink))
                        g.DrawString(loc.Coats[charId], itemFont, tb, new RectangleF(cr.X + 55, cr.Y, cr.Width - 61, ch), fmtL);
                    if (recordZones) AddZone(cr, "coat", charId);
                }

                // GPU Superhero Power selector (assign any power to ANY pet!)
                float py = cy + 4 * ch + 3 * rGap + 12;
                using (var sep = new Pen(border, 1f)) g.DrawLine(sep, rx, py - 6, rx + rw, py - 6);
                PowerKind effP = Characters.EffectivePower(current.Coat, current.PowerOverride);
                g.DrawString(loc.PowerSection, secFont, mutedB, new RectangleF(rx, py, rw * 0.68f, 18), fmtL);
                g.DrawString(D3D11SparkRenderer.Shared.IsGpuHardware ? "GPU D3D11" : "D3D11", tinyFont, mutedB, new RectangleF(rx + rw * 0.68f, py, rw * 0.32f, 18), fmtR);

                var powBar = new RectangleF(rx, py + 22, rw, 34);
                FillRound(g, powBar, 10f, stagePane, border, 1f);
                float pwChip = (rw - 8f) / 8f;
                for (int i = 0; i < 8; i++)
                {
                    var pr = new RectangleF(powBar.X + 4 + i * pwChip, powBar.Y + 4, pwChip, 26);
                    bool sel = current.PowerOverride == i, hov = IsHover("power", i);
                    if (sel) FillRound(g, pr, 7f, accent, accent, 0);
                    else if (hov) FillRound(g, pr, 7f, cardHover, Color.Transparent, 0);
                    using (var pb = new SolidBrush(sel ? accentInk : (i == 0 && effP != PowerKind.None) ? accentText : ink))
                        g.DrawString(loc.PowerNames[i], tinyFont, pb, pr, fmtC);
                    if (recordZones) AddZone(pr, "power", i);
                }

                // Size section + Random Dice + 5-Size bar
                float sy = powBar.Bottom + 12;
                g.DrawString(loc.SizeSection, secFont, mutedB, new RectangleF(rx, sy, rw - 130, 24), fmtL);

                var randR = new RectangleF(rx + rw - 118, sy - 2, 118, 28);
                bool rHov = IsHover("randomCoat", 0);
                FillRound(g, randR, 9f, rHov ? accentSoft : card, rHov ? accent : border, rHov ? 1.3f : 1.05f);
                float dx = randR.X + 16, dy = randR.Y + 14;
                Color dCol = rHov ? accentText : muted;
                using (var dp = new Pen(dCol, 1.4f))
                using (var dr = RoundedRect(new RectangleF(dx - 6f, dy - 6f, 12, 12), 2.8f))
                    g.DrawPath(dp, dr);
                using (var db = new SolidBrush(dCol))
                {
                    g.FillEllipse(db, dx - 3.6f, dy - 3.6f, 2.2f, 2.2f);
                    g.FillEllipse(db, dx + 1.5f, dy - 3.6f, 2.2f, 2.2f);
                    g.FillEllipse(db, dx - 1.1f, dy - 1.1f, 2.2f, 2.2f);
                    g.FillEllipse(db, dx - 3.6f, dy + 1.5f, 2.2f, 2.2f);
                    g.FillEllipse(db, dx + 1.5f, dy + 1.5f, 2.2f, 2.2f);
                }
                using (var tb = new SolidBrush(rHov ? accentText : ink))
                    g.DrawString(loc.RandomCoat, chipFont, tb, new RectangleF(randR.X + 29, randR.Y, randR.Width - 33, 28), fmtL);
                if (recordZones) AddZone(randR, "randomCoat", 0);

                var sizeBarR = new RectangleF(rx, sy + 30, rw, 40);
                FillRound(g, sizeBarR, 12f, stagePane, border, 1f);
                int szCount = loc.Sizes.Length;
                float sw = (rw - 8) / (float)szCount;
                for (int i = 0; i < szCount; i++)
                {
                    var sr = new RectangleF(sizeBarR.X + 4 + i * sw, sizeBarR.Y + 4, sw, 32);
                    bool sel = current.Size == i, hov = IsHover("size", i);
                    if (sel) FillRound(g, sr, 9f, accent, accent, 0);
                    else if (hov) FillRound(g, sr, 9f, cardHover, Color.Transparent, 0);
                    using (var sb = new SolidBrush(sel ? accentInk : ink))
                        g.DrawString(loc.Sizes[i], chipFont, sb, sr, fmtC);
                    if (recordZones) AddZone(sr, "size", i);
                }
            }
            else if (activeTab == 1)
            {
                // Tab 1: Auto-Signature Banner + 3x4 Direct Cursors + Import + Cursor Only + 2 toggles
                g.DrawString(loc.CursorSection, secFont, mutedB, new RectangleF(rx, contentY, rw * 0.54f, 18), fmtL);
                g.DrawString(loc.CursorSafeNote, noteFont, mutedB, new RectangleF(rx + rw * 0.50f, contentY, rw * 0.50f, 18), fmtR);

                var sigR = new RectangleF(rx, contentY + 24, rw, 58f);
                bool sigSel = current.CursorToy == CursorToys.Signature;
                bool sigHov = IsHover("cursor", CursorToys.Signature);
                FillRound(g, sigR, 13f, sigSel ? accentSoft : sigHov ? cardHover : card, sigSel || sigHov ? accent : border, sigSel ? 1.85f : 1.1f);
                CursorToys.DrawToyIcon(g, new RectangleF(sigR.X + 12, sigR.Y + 11, 36f, 36f), CursorToys.Signature, current.Coat, darkMode, null);

                float badgeW = Math.Max(58f, g.MeasureString(loc.SignatureAutoBadge, chipFont).Width + 18f);
                var autoPill = new RectangleF(sigR.Right - 12 - badgeW, sigR.Y + 16, badgeW, 26f);
                FillRound(g, autoPill, 13f, sigSel ? accent : stagePane, sigSel ? accent : border, 1f);
                using (var ab = new SolidBrush(sigSel ? accentInk : muted))
                    g.DrawString(loc.SignatureAutoBadge, chipFont, ab, autoPill, fmtC);

                float sigTextW = autoPill.X - (sigR.X + 56) - 8;
                using (var tb = new SolidBrush(sigSel ? (darkMode ? Color.White : accentText) : ink))
                    g.DrawString(loc.SignatureAutoTitle, itemFont, tb, new RectangleF(sigR.X + 56, sigR.Y + 8, sigTextW, 20), fmtL);
                string propSub = loc.Coats[current.Coat] + " → " + loc.PropNames[(int)Characters.Get(current.Coat).SignatureProp];
                using (var sb = new SolidBrush(sigSel ? accentText : muted))
                    g.DrawString(propSub, subFont, sb, new RectangleF(sigR.X + 56, sigR.Y + 30, sigTextW, 18), fmtL);
                if (recordZones) AddZone(sigR, "cursor", CursorToys.Signature);

                float gy = sigR.Bottom + 10, cGap = 8f, rGap = 8f;
                float cw = (rw - cGap * 2f) / 3f, ch = 52f;
                for (int slot = 0; slot < CursorGridOrder.Length; slot++)
                {
                    int toyId = CursorGridOrder[slot];
                    int col = slot % 3, row = slot / 3;
                    var cr = new RectangleF(rx + col * (cw + cGap), gy + row * (ch + rGap), cw, ch);
                    bool sel = current.CursorToy == toyId, hov = IsHover("cursor", toyId);
                    FillRound(g, cr, 11f, sel ? accentSoft : hov ? cardHover : card, sel || hov ? accent : border, sel ? 1.75f : 1.05f);
                    CursorToys.DrawToyIcon(g, new RectangleF(cr.X + 8, cr.Y + (ch - 26f) * .5f, 26f, 26f), toyId, current.Coat, darkMode, customThumb);
                    string label = loc.Cursors[toyId];
                    if (toyId == CursorToys.Custom && !String.IsNullOrEmpty(current.CustomCursorPath))
                        label = System.IO.Path.GetFileNameWithoutExtension(current.CustomCursorPath);
                    using (var tb = new SolidBrush(sel ? (darkMode ? Color.White : accentText) : ink))
                        g.DrawString(label, chipFont, tb, new RectangleF(cr.X + 38, cr.Y, cr.Width - 43, ch), fmtL);
                    if (recordZones) AddZone(cr, "cursor", toyId);
                }

                float impY = gy + 4 * ch + 3 * rGap + 10;
                var impR = new RectangleF(rx, impY, rw, 38f);
                bool iHov = IsHover("cursorImport", 0);
                FillRound(g, impR, 11f, iHov ? accentSoft : stagePane, iHov ? accent : border, iHov ? 1.4f : 1.05f);
                float ix = impR.X + 22, iy = impR.Y + 19f;
                Color iCol = iHov ? accentText : muted;
                using (var ip = new Pen(iCol, 1.65f) { StartCap = LineCap.Round, LineJoin = LineJoin.Round })
                using (var ir = RoundedRect(new RectangleF(ix - 8f, iy - 6f, 16, 12), 3f))
                {
                    g.DrawPath(ip, ir);
                    g.DrawLine(ip, ix, iy + 2.8f, ix, iy - 2.8f);
                    g.DrawLine(ip, ix - 2.8f, iy - 0.5f, ix, iy - 3.1f);
                    g.DrawLine(ip, ix + 2.8f, iy - 0.5f, ix, iy - 3.1f);
                }
                using (var tb = new SolidBrush(iHov ? accentText : ink))
                    g.DrawString(loc.CursorImport, chipFont, tb, new RectangleF(impR.X + 42, impR.Y, impR.Width - 50, 38f), fmtL);
                if (recordZones) AddZone(impR, "cursorImport", 0);

                var hpCard = new RectangleF(rx, impR.Bottom + 10, rw, 48f);
                bool hpCardHov = IsHover("hidePet", 0);
                FillRound(g, hpCard, 12f, current.HidePet ? tealSoft : hpCardHov ? cardHover : card,
                    current.HidePet || hpCardHov ? teal : border, current.HidePet ? 1.6f : 1.05f);
                int hpIconToy = current.CursorToy == CursorToys.Default ? CursorToys.Fish : current.CursorToy;
                CursorToys.DrawToyIcon(g, new RectangleF(hpCard.X + 12, hpCard.Y + 10, 28f, 28f), hpIconToy, current.Coat, darkMode, customThumb);
                g.DrawString(loc.CursorOnlyToggle, itemFont, inkB, new RectangleF(hpCard.X + 48, hpCard.Y, hpCard.Width - 110, hpCard.Height), fmtL);
                var hpTog = new RectangleF(hpCard.Right - 56, hpCard.Y + 12, 42, 24);
                FillRound(g, hpTog, 12f, current.HidePet ? teal : border, Color.Transparent, 0);
                float hpKnob = current.HidePet ? hpTog.Right - 21 : hpTog.X + 3;
                using (var kb = new SolidBrush(Color.White)) g.FillEllipse(kb, hpKnob, hpTog.Y + 3, 18, 18);
                if (recordZones) AddZone(hpCard, "hidePet", 0);

                float sy = hpCard.Bottom + 10;
                float tw = (rw - 12f) / 2f;
                string[] tLabels = { loc.LaserTrailLabel, loc.ToyReactionLabel };
                string[] tTags = { "laserTrail", "toyReaction" };
                bool[] tVals = { current.LaserTrail, current.ToyReaction };
                for (int i = 0; i < 2; i++)
                {
                    var tr = new RectangleF(rx + i * (tw + 12f), sy, tw, 44f);
                    bool hov = IsHover(tTags[i], 0);
                    FillRound(g, tr, 12f, hov ? cardHover : card, hov ? accent : border, 1.05f);
                    g.DrawString(tLabels[i], chipFont, inkB, new RectangleF(tr.X + 14, tr.Y, tr.Width - 68, tr.Height), fmtL);
                    var tog = new RectangleF(tr.Right - 48, tr.Y + 11, 38, 22);
                    FillRound(g, tog, 11f, tVals[i] ? accent : border, Color.Transparent, 0);
                    float kx = tVals[i] ? tog.Right - 19 : tog.X + 3;
                    using (var kb = new SolidBrush(Color.White))
                        g.FillEllipse(kb, kx, tog.Y + 3, 16, 16);
                    if (recordZones) AddZone(tr, tTags[i], 0);
                }
            }
            else if (activeTab == 2)
            {
                // Tab 2: Autonomous Idle Toy Picker (6 icons) + 16 Live Actions (2x8)
                var toyCard = new RectangleF(rx, contentY, rw, 94f);
                FillRound(g, toyCard, 13f, card, border, 1.05f);
                g.DrawString(loc.IdleToySection, secFont, mutedB, new RectangleF(toyCard.X + 12, toyCard.Y + 6, rw - 24, 18), fmtL);
                float tw = (rw - 24 - 25) / 6f;
                for (int i = 0; i < IdleToys.Count; i++)
                {
                    var tr = new RectangleF(toyCard.X + 12 + i * (tw + 5f), toyCard.Y + 27, tw, 60f);
                    bool sel = current.IdleToyMode == i, hov = IsHover("idleToy", i);
                    FillRound(g, tr, 10f, sel ? accentSoft : hov ? cardHover : stagePane, sel || hov ? accent : border, sel ? 1.6f : 1f);
                    IdleToys.DrawIcon(g, new RectangleF(tr.X + (tr.Width - 32f) * .5f, tr.Y + 5f, 32f, 32f), i, accent, muted);
                    using (var tb = new SolidBrush(sel ? (darkMode ? Color.White : accentText) : ink))
                        g.DrawString(loc.IdleToyNames[i], tinyFont, tb, new RectangleF(tr.X + 2, tr.Y + 40, tr.Width - 4, 16), fmtC);
                    if (recordZones) AddZone(tr, "idleToy", i);
                }

                float ay = toyCard.Bottom + 10, cGap = 10f, rGap = 6f;
                float aw = (rw - cGap) / 2f, ah = 46f;
                for (int i = 0; i < ActionKeys.Length; i++)
                {
                    int col = i % 2, row = i / 2;
                    var ar = new RectangleF(rx + col * (aw + cGap), ay + row * (ah + rGap), aw, ah);
                    bool hov = IsHover("action", i);
                    FillRound(g, ar, 11f, hov ? accentSoft : card, hov ? accent : border, hov ? 1.5f : 1.05f);
                    Color pCol = hov ? accentText : muted;
                    using (var pb = new SolidBrush(pCol))
                        g.FillPolygon(pb, new[] { new PointF(ar.X + 15, ar.Y + ah * .5f - 4.2f), new PointF(ar.X + 15, ar.Y + ah * .5f + 4.2f), new PointF(ar.X + 23, ar.Y + ah * .5f) });
                    using (var tb = new SolidBrush(hov ? (darkMode ? Color.White : accentText) : ink))
                        g.DrawString(loc.StudioActions[i], itemFont, tb, new RectangleF(ar.X + 32, ar.Y, ar.Width - 38, ah), fmtL);
                    if (recordZones) AddZone(ar, "action", i);
                }
            }
            else if (activeTab == 3)
            {
                // Tab 3: Volume + Opacity + 3 Themes + 8 Smart Switches + 6 Languages + Hotkey Hint
                var volCard = new RectangleF(rx, contentY, rw, 64);
                FillRound(g, volCard, 12f, card, border, 1.05f);
                g.DrawString(loc.VolumeSection, secFont, mutedB, new RectangleF(volCard.X + 14, volCard.Y + 6, 220, 17), fmtL);
                string volText = VolLevels[current.VolumeIndex] == 0 ? loc.Mute : VolLevels[current.VolumeIndex] + "%";
                g.DrawString(volText, chipFont, inkB, new RectangleF(volCard.Right - 84, volCard.Y + 6, 70, 17), fmtR);
                float vw = (rw - 28 - 28) / 5f;
                for (int i = 0; i < 5; i++)
                {
                    var vr = new RectangleF(volCard.X + 14 + i * (vw + 7), volCard.Y + 27, vw, 28);
                    bool sel = current.VolumeIndex == i, hov = IsHover("vol", i);
                    FillRound(g, vr, 8f, sel ? accent : hov ? cardHover : stagePane, sel ? accent : border, 1f);
                    string lbl = i == 0 ? loc.Mute : VolLevels[i] + "%";
                    using (var vb = new SolidBrush(sel ? accentInk : ink))
                        g.DrawString(lbl, chipFont, vb, vr, fmtC);
                    if (recordZones) AddZone(vr, "vol", i);
                }

                var opCard = new RectangleF(rx, volCard.Bottom + 7, rw, 64);
                FillRound(g, opCard, 12f, card, border, 1.05f);
                g.DrawString(loc.OpacitySection, secFont, mutedB, new RectangleF(opCard.X + 14, opCard.Y + 6, 220, 17), fmtL);
                int opIdx = Math.Max(0, Math.Min(OpacLevels.Length - 1, current.OpacityIndex));
                g.DrawString(OpacLevels[opIdx] + "%", chipFont, inkB, new RectangleF(opCard.Right - 84, opCard.Y + 6, 70, 17), fmtR);
                for (int i = 0; i < 5; i++)
                {
                    var or = new RectangleF(opCard.X + 14 + i * (vw + 7), opCard.Y + 27, vw, 28);
                    bool sel = opIdx == i, hov = IsHover("opac", i);
                    FillRound(g, or, 8f, sel ? teal : hov ? cardHover : stagePane, sel ? teal : border, 1f);
                    using (var ob = new SolidBrush(sel ? Color.White : ink))
                        g.DrawString(OpacLevels[i] + "%", chipFont, ob, or, fmtC);
                    if (recordZones) AddZone(or, "opac", i);
                }

                // 3 Playable Studio Themes
                var thCard = new RectangleF(rx, opCard.Bottom + 7, rw, 58);
                FillRound(g, thCard, 12f, card, border, 1.05f);
                g.DrawString(loc.ThemeSection, secFont, mutedB, new RectangleF(thCard.X + 14, thCard.Y + 5, 240, 16), fmtL);
                float thw = (rw - 28 - 16) / 3f;
                for (int i = 0; i < 3; i++)
                {
                    var tr = new RectangleF(thCard.X + 14 + i * (thw + 8), thCard.Y + 25, thw, 25);
                    bool sel = current.Theme == i, hov = IsHover("theme", i);
                    FillRound(g, tr, 8f, sel ? accentSoft : hov ? cardHover : stagePane, sel || hov ? accent : border, sel ? 1.5f : 1f);
                    using (var sb = new SolidBrush(ThemeSwatches[i])) g.FillEllipse(sb, tr.X + 10, tr.Y + 7, 11, 11);
                    using (var tb = new SolidBrush(sel ? (darkMode ? Color.White : ink) : ink))
                        g.DrawString(loc.ThemeNames[i], tinyFont, tb, new RectangleF(tr.X + 26, tr.Y, tr.Width - 30, tr.Height), fmtL);
                    if (recordZones) AddZone(tr, "theme", i);
                }

                // 2x4 Smart Switches
                string[] sLabels =
                {
                    loc.YarnLabel, loc.CaptureHideLabel,
                    loc.HideTypingLabel, loc.HideFullscreenLabel,
                    loc.ShrinkMenuLabel, loc.AllowSleepLabel,
                    loc.ReactSystemLabel, loc.StartLoginLabel
                };
                string[] sTags =
                {
                    "yarn", "captureHide",
                    "hideTyping", "hideFullscreen",
                    "shrinkMenu", "allowSleep",
                    "reactSystem", "startLogin"
                };
                bool[] sVals =
                {
                    current.Yarn, current.HideFromCapture,
                    current.HideWhileTyping, current.HideOnFullscreen,
                    current.ShrinkOnMenu, current.AllowSleep,
                    current.ReactSystem, current.StartAtLogin
                };
                float sy0 = thCard.Bottom + 7, sColGap = 10f, sRowGap = 6f;
                float sw2 = (rw - sColGap) / 2f, sh2 = 34f;
                for (int i = 0; i < 8; i++)
                {
                    int col = i % 2, row = i / 2;
                    var sr = new RectangleF(rx + col * (sw2 + sColGap), sy0 + row * (sh2 + sRowGap), sw2, sh2);
                    bool hov = IsHover(sTags[i], 0);
                    FillRound(g, sr, 10f, hov ? cardHover : card, hov ? accent : border, 1.05f);
                    g.DrawString(sLabels[i], chipFont, inkB, new RectangleF(sr.X + 11, sr.Y, sr.Width - 52, sr.Height), fmtL);
                    var tog = new RectangleF(sr.Right - 42, sr.Y + 7, 34, 20);
                    FillRound(g, tog, 10f, sVals[i] ? accent : border, Color.Transparent, 0);
                    float kx = sVals[i] ? tog.Right - 17 : tog.X + 3;
                    using (var kb = new SolidBrush(Color.White))
                        g.FillEllipse(kb, kx, tog.Y + 3, 14, 14);
                    if (recordZones) AddZone(sr, sTags[i], 0);
                }

                float langY = sy0 + 4 * sh2 + 3 * sRowGap + 7;
                var langCard = new RectangleF(rx, langY, rw, 80);
                FillRound(g, langCard, 12f, card, border, 1.05f);
                g.DrawString(loc.LanguageSection, secFont, mutedB, new RectangleF(langCard.X + 14, langCard.Y + 6, 220, 16), fmtL);
                float lw = (rw - 28 - 16) / 3f;
                for (int i = 0; i < Locale.Count; i++)
                {
                    int col = i % 3, row = i / 3;
                    var lr = new RectangleF(langCard.X + 14 + col * (lw + 8), langCard.Y + 26 + row * 25, lw, 22);
                    bool sel = current.Lang == i, hov = IsHover("lang", i);
                    FillRound(g, lr, 7f, sel ? accent : hov ? cardHover : stagePane, sel ? accent : border, 1f);
                    using (var lb = new SolidBrush(sel ? accentInk : ink))
                        g.DrawString(Locale.NativeNames[i], tinyFont, lb, lr, fmtC);
                    if (recordZones) AddZone(lr, "lang", i);
                }

                var tipR = new RectangleF(rx, langCard.Bottom + 7, rw, 42);
                FillRound(g, tipR, 10f, stagePane, border, 1f);
                g.DrawString(loc.HotkeyHint, noteFont, mutedB, new RectangleF(tipR.X + 10, tipR.Y + 2, tipR.Width - 20, tipR.Height - 4), fmtWrap);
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
                string[] b1Lbls = { loc.ToolSnip, loc.ToolPin, loc.ToolHistory, loc.ToolGif };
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
                DrawToggleTile(g, capPetR, loc.ToolCaptureWithPet, current.CaptureWithPet, IsHover("toolCapPet", 0), stagePane, cardHover, border, accent, ink);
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
                string[] b2Lbls = { loc.ToolOcr, loc.ToolColor, loc.ToolRuler, loc.ToolClip };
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
                string[] b3Lbls = { loc.ToolLiveDraw, loc.ToolSpotlight, loc.ToolMagnifier, loc.ToolPresHud };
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

                // Card 3: Smart Companion, Multi-Pet Squad & .petpack
                cy = c2.Bottom + 9;
                var c3 = new RectangleF(rx, cy, rw, 206);
                FillRound(g, c3, 14f, card, border, 1f);
                g.DrawString(loc.ToolsCompSection, secFont, mutedB, new RectangleF(rx + 12, cy + 8, rw - 104, 18), fmtL);
                g.DrawString("Alt+Shift + N", tinyFont, mutedB, new RectangleF(rx + rw - 96, cy + 8, 84, 18), fmtR);

                float rw3 = (rw - 24 - 12) / 3f;
                var noteR = new RectangleF(rx + 12, cy + 32, rw3, 36);
                bool nHov = IsHover("toolNote", 0);
                FillRound(g, noteR, 10f, nHov ? accentSoft : stagePane, nHov ? accent : border, 1f);
                using (var tb = new SolidBrush(nHov ? accentText : ink)) g.DrawString(loc.ToolStickyNote, chipFont, tb, noteR, fmtC);
                if (recordZones) AddZone(noteR, "toolNote", 0);

                var pomoR = new RectangleF(rx + 12 + rw3 + 6, cy + 32, rw3, 36);
                bool pomoOn = !string.IsNullOrEmpty(current.PomodoroBadge);
                bool pmHov = IsHover("toolPomo", 0);
                FillRound(g, pomoR, 10f, pomoOn ? accent : pmHov ? accentSoft : stagePane, pomoOn || pmHov ? accent : border, pomoOn ? 1.4f : 1f);
                using (var tb = new SolidBrush(pomoOn ? accentInk : pmHov ? accentText : ink))
                    g.DrawString(pomoOn ? current.PomodoroBadge : loc.ToolPomodoro, chipFont, tb, pomoR, fmtC);
                if (recordZones) AddZone(pomoR, "toolPomo", 0);

                // Squad count selector (1 / 2 / 3 pets)
                var sqR = new RectangleF(rx + 12 + (rw3 + 6) * 2, cy + 32, rw3, 36);
                FillRound(g, sqR, 10f, stagePane, border, 1f);
                float sqLblW = sqR.Width * 0.44f;
                g.DrawString(loc.ToolSquadLabel, tinyFont, mutedB, new RectangleF(sqR.X + 6, sqR.Y, sqLblW, sqR.Height), fmtL);
                float segW = (sqR.Width - sqLblW - 10) / 3f;
                int curSq = Math.Max(1, Math.Min(3, current.SquadCount));
                for (int sq = 1; sq <= 3; sq++)
                {
                    var sr = new RectangleF(sqR.X + sqLblW + 4 + (sq - 1) * segW, sqR.Y + 4, segW - 2, sqR.Height - 8);
                    bool act = curSq == sq;
                    bool sqHov = IsHover("toolSquad", sq);
                    FillRound(g, sr, 6f, act ? accent : sqHov ? cardHover : Color.Transparent, Color.Transparent, 0);
                    using (var tb = new SolidBrush(act ? accentInk : ink)) g.DrawString(sq.ToString(), tinyFont, tb, sr, fmtC);
                    if (recordZones) AddZone(sr, "toolSquad", sq);
                }

                // 2x2 Companion Toggles
                string[] tgTags = { "toolMusic", "toolEye", "toolWater", "toolContext" };
                string[] tgLbls = { loc.ToolMusicDance, loc.ToolEyeRest, loc.ToolHydration, loc.ToolContextAware };
                bool[] tgVals = { current.MusicDance, current.EyeRest20, current.HydrationRem, current.ContextAware };
                for (int i = 0; i < 4; i++)
                {
                    int col = i % 2, row = i / 2;
                    var tr = new RectangleF(rx + 12 + col * (hw + 8), cy + 76 + row * 40, hw, 34);
                    DrawToggleTile(g, tr, tgLbls[i], tgVals[i], IsHover(tgTags[i], 0), stagePane, cardHover, border, accent, ink);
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
            ignoreNextStageUp = true;
            Invalidate(GetStageClientRect());
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (stageDragging)
        {
            float curX = e.X / dpi;
            if (Math.Abs(curX - stageDragOriginX) > 4f) stageDragged = true;
            float delta = curX - stageDragLastX;
            stageYawOffset = Ease.Delta(stageYawOffset + delta * 0.022);
            stageDragLastX = curX;
            Invalidate(GetStageClientRect());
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
            else if (tag != "" && !ShouldKeepSystemArrowCursor()) Cursor = Cursors.Hand;
            else Cursor = Cursors.Default;
            MarkStaticDirty();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!stageDragging && hoverTag != "") { hoverTag = ""; hoverIndex = -1; Cursor = Cursors.Default; MarkStaticDirty(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        string tag; int idx;
        FindZone(e.Location, out tag, out idx);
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
        if (!FindZone(e.Location, out tag, out idx)) return;

        if (tag == "hide") { HidePanel(); return; }
        if (tag == "pause") { if (PauseToggled != null) PauseToggled(); return; }
        if (tag == "hidePet") { Cursor = Cursors.Default; if (HidePetToggled != null) HidePetToggled(); return; }
        if (tag == "showBones") { if (ShowBonesToggled != null) ShowBonesToggled(); return; }
        if (tag == "throwYarn") { if (ThrowYarnRequested != null) ThrowYarnRequested(); return; }
        if (tag == "quit") { HidePanel(); if (QuitRequested != null) QuitRequested(); return; }
        if (tag == "tab") { activeTab = idx; MarkStaticDirty(); return; }
        if (tag == "group") { activeGroup = idx; MarkStaticDirty(); return; }
        if (tag == "theme") { if (ThemePicked != null) ThemePicked(idx); return; }
        if (tag == "power") { previewPower.Clear(); if (PowerOverridePicked != null) PowerOverridePicked(idx); return; }
        if (tag == "idleToy")
        {
            if (IdleToyPicked != null) IdleToyPicked(idx);
            if (idx != IdleToys.None)
            {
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
            if (idx == CursorToys.Custom && (String.IsNullOrEmpty(current.CustomCursorPath) || !System.IO.File.Exists(current.CustomCursorPath)))
            {
                if (CustomCursorRequested != null) CustomCursorRequested();
            }
            else if (CursorPicked != null) CursorPicked(idx);
            return;
        }
        if (tag == "cursorImport") { if (CustomCursorRequested != null) CustomCursorRequested(); return; }
        if (tag == "laserTrail") { if (LaserTrailToggled != null) LaserTrailToggled(); return; }
        if (tag == "toyReaction") { if (ToyReactionToggled != null) ToyReactionToggled(); return; }
        if (tag == "vol") { if (VolumePicked != null) VolumePicked(idx); return; }
        if (tag == "opac") { if (OpacityPicked != null) OpacityPicked(idx); return; }
        if (tag == "yarn") { if (YarnToggled != null) YarnToggled(); return; }
        if (tag == "captureHide") { if (CaptureHideToggled != null) CaptureHideToggled(); return; }
        if (tag == "hideTyping") { if (HideTypingToggled != null) HideTypingToggled(); return; }
        if (tag == "hideFullscreen") { if (HideFullscreenToggled != null) HideFullscreenToggled(); return; }
        if (tag == "shrinkMenu") { if (ShrinkMenuToggled != null) ShrinkMenuToggled(); return; }
        if (tag == "allowSleep") { if (AllowSleepToggled != null) AllowSleepToggled(); return; }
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

    public Bitmap Snapshot(State s, int tab, bool darkMode)
    {
        current = s;
        activeGroup = Characters.GroupOf(s.Coat);
        RefreshCustomThumb();
        activeTab = tab;
        hoverTag = ""; hoverIndex = -1;
        stageYawOffset = 0;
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
            DrawStageContents(g, darkMode);
        }
        return bmp;
    }
}
