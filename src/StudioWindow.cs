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

// MyCursorPet 3D Studio — frameless control panel with a live 60fps 360-degree rotatable 3D stage
// supporting all 24 real-time 3D characters (3x8), 5 sizes (Tiny..XL), 14 signature prop cursors +
// Auto-Signature mode + classic toys, 16 live actions, Opacity & Volume bars, 8 smart switches,
// throwable yarn ball, 3D bones, keyboard shortcuts, live Light/Dark theme, and 6 languages.
sealed class StudioWindow : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    const float LogicalW = 796f, LogicalH = 626f;
    const float TitleH = 54f, LeftW = 286f;

    public sealed class State
    {
        public int Coat, Size, VolumeIndex, OpacityIndex, Lang, CursorToy;
        public bool Yarn, HideFromCapture, Paused, LaserTrail, ToyReaction, HidePet;
        public bool HideWhileTyping, HideOnFullscreen, ShrinkOnMenu, AllowSleep, ReactSystem, StartAtLogin, ShowBones, YarnBallOut;
        public string CustomCursorPath;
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
        "earScratch", "peekBug", "pet", "startle"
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

    readonly Timer stageTimer = new Timer();
    readonly Stopwatch watch = Stopwatch.StartNew();
    readonly Kitten previewKitten = new Kitten();
    readonly List<HitZone> zones = new List<HitZone>();
    readonly Bitmap[] miniThumbs = new Bitmap[Characters.Count];
    readonly Bitmap brandLogo;
    readonly Random rng = new Random();
    Cat previewCat;
    Bitmap customThumb;
    string customThumbPath = "";
    State current = new State { Dpi = 1f, Size = 2, OpacityIndex = 4, CursorToy = CursorToys.Signature, LaserTrail = true, ToyReaction = true, AllowSleep = true, ReactSystem = true };

    // Cached GDI fonts & StringFormats (zero per-frame allocations at 60 FPS!)
    string cachedFontFamily = "";
    Font titleFont, badgeFont, btnFont, secFont, nameFont, subFont, chipFont, tabFont, itemFont, noteFont;
    StringFormat fmtL, fmtC, fmtR, fmtWrap;

    float dpi = 1f;
    bool dark;
    int activeTab;       // 0 = Characters, 1 = Cursor, 2 = Actions, 3 = Settings
    int activeGroup = 1; // 0 = Cats (8), 1 = Chiikawa (8), 2 = Friends (8)
    string hoverTag = "";
    int hoverIndex = -1;
    double lastTick;
    string queuedPreviewDemo = "";
    int queuedPreviewPress;
    PointF stagePointer = new PointF(124, 158);
    bool stageReset = true;
    string currentActionLabel = "";

    // Interactive 360-degree stage rotation
    double stageYawOffset;
    bool stageDragging, stageDragged;
    float stageDragStartX;

    public StudioWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        Text = "MyCursorPet 3D";

        stageTimer.Interval = 16;
        stageTimer.Tick += OnStageTick;
        try
        {
            using (var st = typeof(StudioWindow).Assembly.GetManifestResourceStream("brand_icon.png"))
                if (st != null) brandLogo = new Bitmap(st);
        }
        catch (Exception) { }
    }

    void EnsureFonts(string ff)
    {
        if (String.Equals(cachedFontFamily, ff, StringComparison.Ordinal) && titleFont != null) return;
        DisposeFonts();
        cachedFontFamily = ff;
        titleFont = new Font(ff, 15f, FontStyle.Bold, GraphicsUnit.Pixel);
        badgeFont = new Font("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel);
        btnFont = new Font(ff, 12f, FontStyle.Bold, GraphicsUnit.Pixel);
        secFont = new Font(ff, 12f, FontStyle.Bold, GraphicsUnit.Pixel);
        nameFont = new Font(ff, 15f, FontStyle.Bold, GraphicsUnit.Pixel);
        subFont = new Font(ff, 11.4f, FontStyle.Regular, GraphicsUnit.Pixel);
        chipFont = new Font(ff, 11.3f, FontStyle.Bold, GraphicsUnit.Pixel);
        tabFont = new Font(ff, 13f, FontStyle.Bold, GraphicsUnit.Pixel);
        itemFont = new Font(ff, 11.8f, FontStyle.Bold, GraphicsUnit.Pixel);
        noteFont = new Font(ff, 10.8f, FontStyle.Regular, GraphicsUnit.Pixel);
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
        if (Visible) Invalidate();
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
            if (previewCat != null) { previewCat.Dispose(); previewCat = null; }
            if (customThumb != null) { customThumb.Dispose(); customThumb = null; }
            if (brandLogo != null) { brandLogo.Dispose(); }
            for (int i = 0; i < miniThumbs.Length; i++)
            {
                if (miniThumbs[i] != null) { miniThumbs[i].Dispose(); miniThumbs[i] = null; }
            }
        }
        base.Dispose(disposing);
    }

    Bitmap GetMiniThumb(int charId)
    {
        if (charId < 0 || charId >= Characters.Count) charId = 0;
        if (miniThumbs[charId] != null) return miniThumbs[charId];
        var bmp = new Bitmap(76, 76, PixelFormat.Format32bppPArgb);
        using (var c = new Cat(1))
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
            g.TranslateTransform(38f, 61f);
            g.ScaleTransform(0.58f, 0.58f);
            c.Draw(g, charId, p, 0.25, false);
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
        current = s;
        RefreshCustomThumb();
        if (Visible) Invalidate();
    }

    public void OpenNear(Point cursorScreen, Rectangle workArea, State s)
    {
        current = s;
        activeGroup = Characters.GroupOf(s.Coat);
        RefreshCustomThumb();
        dark = DetectDarkTheme();
        dpi = Math.Max(1f, s.Dpi);
        int w = (int)Math.Ceiling(LogicalW * dpi);
        int h = (int)Math.Ceiling(LogicalH * dpi);
        Size = new Size(w, h);
        if (previewCat == null) previewCat = new Cat(2);

        int x = workArea.Left + (workArea.Width - w) / 2;
        int y = workArea.Top + (workArea.Height - h) / 2;
        int cx = cursorScreen.X - w / 2, cy = cursorScreen.Y - h / 2;
        int pad = (int)Math.Round(16 * dpi);
        x = Math.Max(workArea.Left + pad, Math.Min(workArea.Right - w - pad, (x + cx * 2) / 3));
        y = Math.Max(workArea.Top + pad, Math.Min(workArea.Bottom - h - pad, (y + cy * 2) / 3));
        Location = new Point(x, y);

        hoverTag = ""; hoverIndex = -1;
        stageReset = true;
        stageYawOffset = 0;
        lastTick = watch.Elapsed.TotalSeconds;
        ApplyDwmFrame();
        if (!Visible) Show();
        Activate();
        stageTimer.Start();
        Invalidate();
    }

    public void HidePanel()
    {
        stageTimer.Stop();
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
            currentActionLabel = "";
            if (CoatPicked != null) CoatPicked(next);
            e.Handled = true;
            return;
        }
        if (e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D4)
        {
            activeTab = (int)(e.KeyCode - Keys.D1);
            Invalidate();
            e.Handled = true;
            return;
        }
        if (e.KeyCode == Keys.Space)
        {
            queuedPreviewPress = 1;
            currentActionLabel = Locale.Get(current.Lang).StudioActions[4];
            if (ActionPicked != null) ActionPicked("pawLeft");
            Invalidate();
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
        Invalidate();
    }

    void StepPreview(double now, double dt)
    {
        var f = new FrameInput
        {
            time = now,
            dt = dt,
            x = stagePointer.X,
            y = stagePointer.Y,
            width = 246,
            height = 246,
            unit = 1.16,
            dpi = dpi,
            press = queuedPreviewPress,
            toy = current.CursorToy,
            toyReaction = current.ToyReaction,
            allowSleep = true,
            demo = queuedPreviewDemo,
            reset = stageReset
        };
        queuedPreviewDemo = "";
        queuedPreviewPress = 0;
        stageReset = false;
        previewKitten.Step(f);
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

    static void DrawPawIcon(Graphics g, float x, float y, Color ink, float scale)
    {
        using (var br = new SolidBrush(ink))
        {
            g.FillEllipse(br, x - 4.8f * scale, y - 0.6f * scale, 9.6f * scale, 7.0f * scale);
            g.FillEllipse(br, x - 6.8f * scale, y - 5.6f * scale, 3.4f * scale, 4.0f * scale);
            g.FillEllipse(br, x - 1.8f * scale, y - 7.6f * scale, 3.6f * scale, 4.2f * scale);
            g.FillEllipse(br, x + 3.2f * scale, y - 5.6f * scale, 3.4f * scale, 4.0f * scale);
        }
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

    public void RenderTo(Graphics g, bool darkMode, bool recordZones)
    {
        if (recordZones) zones.Clear();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

        Locale loc = Locale.Get(current.Lang);
        string ff = loc.FontFamily ?? "Segoe UI";
        EnsureFonts(ff);

        Color bg = darkMode ? Color.FromArgb(26, 25, 32) : Color.FromArgb(248, 246, 241);
        Color titleBg = darkMode ? Color.FromArgb(34, 32, 42) : Color.FromArgb(255, 253, 250);
        Color stagePane = darkMode ? Color.FromArgb(30, 28, 37) : Color.FromArgb(242, 239, 233);
        Color card = darkMode ? Color.FromArgb(40, 38, 49) : Color.FromArgb(255, 254, 252);
        Color cardHover = darkMode ? Color.FromArgb(52, 49, 64) : Color.FromArgb(255, 247, 239);
        Color border = darkMode ? Color.FromArgb(66, 62, 78) : Color.FromArgb(224, 217, 208);
        Color accent = darkMode ? Color.FromArgb(242, 152, 74) : Color.FromArgb(234, 126, 54);
        Color accentSoft = darkMode ? Color.FromArgb(66, 48, 38) : Color.FromArgb(255, 240, 224);
        Color teal = darkMode ? Color.FromArgb(45, 212, 191) : Color.FromArgb(13, 148, 136);
        Color tealSoft = darkMode ? Color.FromArgb(24, 62, 62) : Color.FromArgb(232, 250, 248);
        Color gold = darkMode ? Color.FromArgb(245, 196, 81) : Color.FromArgb(217, 146, 24);
        Color ink = darkMode ? Color.FromArgb(242, 239, 236) : Color.FromArgb(44, 38, 35);
        Color muted = darkMode ? Color.FromArgb(164, 158, 174) : Color.FromArgb(120, 110, 102);
        Color danger = Color.FromArgb(222, 78, 78);

        using (var bgB = new SolidBrush(bg)) g.FillRectangle(bgB, 0, 0, LogicalW, LogicalH);

        using (var inkB = new SolidBrush(ink))
        using (var mutedB = new SolidBrush(muted))
        {
            // 1. Top Title Bar
            using (var tb = new SolidBrush(titleBg)) g.FillRectangle(tb, 0, 0, LogicalW, TitleH);
            using (var sep = new Pen(border, 1f)) g.DrawLine(sep, 0, TitleH, LogicalW, TitleH);

            if (brandLogo != null)
                g.DrawImage(brandLogo, 14f, (TitleH - 26f) * .5f, 26f, 26f);
            else
                DrawPawIcon(g, 26, TitleH * .5f + 1, accent, 1.1f);
            SizeF titleSz = g.MeasureString(loc.StudioTitle, titleFont);
            g.DrawString(loc.StudioTitle, titleFont, inkB, new RectangleF(46, 0, titleSz.Width + 10, TitleH), fmtL);

            float badgeX = 46 + titleSz.Width + 10;
            var badgeR = new RectangleF(badgeX, (TitleH - 22) * .5f, 52, 22);
            FillRound(g, badgeR, 7f, stagePane, border, 1f);
            g.DrawString("Alt+P", badgeFont, mutedB, badgeR, fmtC);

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
            using (var pb = new SolidBrush(current.Paused ? Color.White : ink))
                g.DrawString(pauseTxt, btnFont, pb, pauseR, fmtC);
            if (recordZones) AddZone(pauseR, "pause", 0);

            // Quick 1-click "Cursor Only (Hide Pet)" pill button right on title bar
            string hidePetTxt = current.HidePet ? loc.CursorOnlyShowBtn : loc.CursorOnlyBtn;
            float hpW = Math.Max(100f, g.MeasureString(hidePetTxt, btnFont).Width + 24f);
            var hpR = new RectangleF(pauseR.X - 8 - hpW, (TitleH - 30) * .5f, hpW, 30);
            bool hpHov = IsHover("hidePet", 0);
            FillRound(g, hpR, 15f, current.HidePet ? teal : hpHov ? cardHover : bg, current.HidePet || hpHov ? teal : border, 1.15f);
            using (var hpb = new SolidBrush(current.HidePet ? Color.White : ink))
                g.DrawString(hidePetTxt, btnFont, hpb, hpR, fmtC);
            if (recordZones) AddZone(hpR, "hidePet", 0);

            // 2. Left Live Interactive 360-degree 3D Stage Pane
            using (var sp = new SolidBrush(stagePane)) g.FillRectangle(sp, 0, TitleH + 1, LeftW, LogicalH - TitleH - 1);
            using (var sep = new Pen(border, 1f)) g.DrawLine(sep, LeftW, TitleH, LeftW, LogicalH);

            float lx = 20, lwPane = LeftW - 40;
            g.DrawString(loc.StageTitle, secFont, mutedB, new RectangleF(lx, TitleH + 12, lwPane * .46f, 20), fmtL);
            g.DrawString(loc.StageDragHint, noteFont, mutedB, new RectangleF(lx + lwPane * .36f, TitleH + 12, lwPane * .64f, 20), fmtR);

            var stageR = new RectangleF(lx, TitleH + 36, lwPane, 250);
            FillRound(g, stageR, 18f, card, stageDragging ? accent : border, stageDragging ? 1.5f : 1.15f);
            if (recordZones) AddZone(stageR, "stage", 0);

            if (previewCat == null) previewCat = new Cat(2);
            if (stageReset) StepPreview(1.0, .016);
            using (var clip = RoundedRect(stageR, 18f))
            {
                var st = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                g.TranslateTransform(stageR.X + stageR.Width * .5f, stageR.Y + stageR.Height * .76f);
                g.ScaleTransform(1.24f, 1.24f);
                Posture drawPose = previewKitten.pose;
                drawPose.yaw += stageYawOffset;
                previewCat.Draw(g, current.Coat, drawPose, watch.Elapsed.TotalSeconds, current.ShowBones);
                g.Restore(st);
            }

            g.DrawString(loc.Coats[current.Coat], nameFont, inkB, new RectangleF(lx, stageR.Bottom + 10, lwPane, 22), fmtC);
            string statusLine = !string.IsNullOrEmpty(currentActionLabel) ? currentActionLabel
                              : current.Paused ? loc.PausedNote
                              : current.HidePet ? loc.CursorOnlyNote
                              : loc.RunningNote;
            using (var stB = new SolidBrush(current.HidePet && !current.Paused ? teal : muted))
                g.DrawString(statusLine, subFont, stB, new RectangleF(lx, stageR.Bottom + 34, lwPane, 18), fmtC);

            // 2x2 Quick Chips: Wash | Knead | 3 Swats | 3D Bones (toggle)
            float chipY = stageR.Bottom + 60, chipGap = 8f, chipW = (lwPane - chipGap) / 2f, chipH = 33f;
            for (int i = 0; i < 4; i++)
            {
                int col = i % 2, row = i / 2;
                var cr = new RectangleF(lx + col * (chipW + chipGap), chipY + row * (chipH + chipGap), chipW, chipH);
                bool isBones = i == 3;
                bool active = isBones && current.ShowBones;
                bool hov = IsHover(isBones ? "showBones" : "quick", isBones ? 0 : i);
                Color cFill = active ? teal : hov ? (isBones ? tealSoft : accentSoft) : card;
                Color cBorder = active || (isBones && hov) ? teal : hov ? accent : border;
                Color cInk = active ? Color.White : hov ? (isBones ? teal : accent) : ink;
                FillRound(g, cr, 10f, cFill, cBorder, active ? 1.4f : 1.1f);
                using (var cb = new SolidBrush(cInk))
                    g.DrawString(loc.QuickChips[i], chipFont, cb, cr, fmtC);
                if (recordZones) AddZone(cr, isBones ? "showBones" : "quick", isBones ? 0 : i);
            }

            // Throwable Physics Yarn Ball button
            var yarnBtnR = new RectangleF(lx, LogicalH - 96, lwPane, 36);
            bool ybHov = IsHover("throwYarn", 0);
            bool ybActive = current.YarnBallOut;
            FillRound(g, yarnBtnR, 11f, ybActive ? accent : ybHov ? accentSoft : card, ybActive || ybHov ? accent : border, ybActive ? 1.5f : 1.1f);
            string ybText = ybActive ? loc.PutYarnBtn : loc.ThrowYarnBtn;
            Color ybInk = ybActive ? Color.White : ybHov ? accent : ink;
            SizeF ybSz = g.MeasureString(ybText, btnFont);
            float ybGroupW = 22f + ybSz.Width;
            float ybStartX = yarnBtnR.X + (yarnBtnR.Width - ybGroupW) * .5f;
            DrawYarnIcon(g, ybStartX + 7f, yarnBtnR.Y + yarnBtnR.Height * .5f, ybActive ? Color.White : gold);
            using (var ybb = new SolidBrush(ybInk))
                g.DrawString(ybText, btnFont, ybb, new RectangleF(ybStartX + 22f, yarnBtnR.Y, ybSz.Width + 8f, yarnBtnR.Height), fmtL);
            if (recordZones) AddZone(yarnBtnR, "throwYarn", 0);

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
            float rx = LeftW + 22, rw = LogicalW - LeftW - 44;
            var tabBarR = new RectangleF(rx, TitleH + 12, rw, 40);
            FillRound(g, tabBarR, 13f, stagePane, border, 1f);

            string[] tabLabels = { loc.TabLook, loc.TabCursor, loc.TabActions, loc.TabSettings };
            float tabW = (rw - 8) / 4f;
            for (int i = 0; i < 4; i++)
            {
                var tr = new RectangleF(tabBarR.X + 4 + i * tabW, tabBarR.Y + 4, tabW, 32);
                bool active = activeTab == i, hov = IsHover("tab", i);
                if (active) FillRound(g, tr, 10f, accent, accent, 0);
                else if (hov) FillRound(g, tr, 10f, cardHover, Color.Transparent, 0);
                using (var tb = new SolidBrush(active ? Color.White : hov ? ink : muted))
                    g.DrawString(tabLabels[i], tabFont, tb, tr, fmtC);
                if (recordZones) AddZone(tr, "tab", i);
            }

            float contentY = tabBarR.Bottom + 12;

            if (activeTab == 0)
            {
                // Group filter bar: Cats (8) | Chiikawa (8) | Friends (8)
                var grpBar = new RectangleF(rx, contentY, rw, 34);
                FillRound(g, grpBar, 11f, stagePane, border, 1f);
                float gw = (rw - 8) / 3f;
                for (int gIdx = 0; gIdx < 3; gIdx++)
                {
                    var gr = new RectangleF(grpBar.X + 4 + gIdx * gw, grpBar.Y + 4, gw, 26);
                    bool gAct = activeGroup == gIdx, gHov = IsHover("group", gIdx);
                    if (gAct) FillRound(g, gr, 8f, card, accent, 1.3f);
                    else if (gHov) FillRound(g, gr, 8f, cardHover, Color.Transparent, 0);
                    using (var gb = new SolidBrush(gAct ? accent : gHov ? ink : muted))
                        g.DrawString(loc.GroupNames[gIdx], chipFont, gb, gr, fmtC);
                    if (recordZones) AddZone(gr, "group", gIdx);
                }

                // 2x4 Grid for all 8 characters in active group
                int startId = Characters.GroupStart[activeGroup];
                int gCount = Characters.GroupCount[activeGroup];
                float cy = grpBar.Bottom + 12, cGap = 12f, rGap = 10f;
                float cw = (rw - cGap) / 2f, ch = 64f;
                for (int slot = 0; slot < gCount; slot++)
                {
                    int charId = startId + slot;
                    int col = slot % 2, row = slot / 2;
                    var cr = new RectangleF(rx + col * (cw + cGap), cy + row * (ch + rGap), cw, ch);
                    bool sel = current.Coat == charId, hov = IsHover("coat", charId);
                    FillRound(g, cr, 13f, sel ? accentSoft : hov ? cardHover : card, sel ? accent : hov ? accent : border, sel ? 1.8f : 1.05f);
                    Bitmap thumb = GetMiniThumb(charId);
                    g.DrawImage(thumb, cr.X + 8, cr.Y + (ch - 48f) * .5f, 48f, 48f);
                    using (var tb = new SolidBrush(sel ? (darkMode ? Color.White : Color.FromArgb(148, 66, 18)) : ink))
                        g.DrawString(loc.Coats[charId], itemFont, tb, new RectangleF(cr.X + 60, cr.Y, cr.Width - 66, ch), fmtL);
                    if (recordZones) AddZone(cr, "coat", charId);
                }

                // Bottom section: Size label + Random Dice pill + full-width 5-Size bar
                float sy = LogicalH - 104;
                using (var sep = new Pen(border, 1f)) g.DrawLine(sep, rx, sy - 10, rx + rw, sy - 10);
                g.DrawString(loc.SizeSection, secFont, mutedB, new RectangleF(rx, sy, rw - 130, 26), fmtL);

                var randR = new RectangleF(rx + rw - 118, sy - 1, 118, 28);
                bool rHov = IsHover("randomCoat", 0);
                FillRound(g, randR, 9f, rHov ? accentSoft : card, rHov ? accent : border, rHov ? 1.3f : 1.05f);
                float dx = randR.X + 16, dy = randR.Y + 14;
                Color dCol = rHov ? accent : muted;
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
                using (var tb = new SolidBrush(rHov ? accent : ink))
                    g.DrawString(loc.RandomCoat, chipFont, tb, new RectangleF(randR.X + 29, randR.Y, randR.Width - 33, 28), fmtL);
                if (recordZones) AddZone(randR, "randomCoat", 0);

                var sizeBarR = new RectangleF(rx, sy + 34, rw, 42);
                FillRound(g, sizeBarR, 12f, stagePane, border, 1f);
                int szCount = loc.Sizes.Length;
                float sw = (rw - 8) / (float)szCount;
                for (int i = 0; i < szCount; i++)
                {
                    var sr = new RectangleF(sizeBarR.X + 4 + i * sw, sizeBarR.Y + 4, sw, 34);
                    bool sel = current.Size == i, hov = IsHover("size", i);
                    if (sel) FillRound(g, sr, 9f, accent, accent, 0);
                    else if (hov) FillRound(g, sr, 9f, cardHover, Color.Transparent, 0);
                    using (var sb = new SolidBrush(sel ? Color.White : ink))
                        g.DrawString(loc.Sizes[i], chipFont, sb, sr, fmtC);
                    if (recordZones) AddZone(sr, "size", i);
                }
            }
            else if (activeTab == 1)
            {
                // Tab 1: Featured Auto-Signature Prop banner + 3x4 grid (12 cursors) + Import + Hide-Pet + 2 toggles
                g.DrawString(loc.CursorSection, secFont, mutedB, new RectangleF(rx, contentY, rw * 0.56f, 18), fmtL);
                g.DrawString(loc.CursorSafeNote, noteFont, mutedB, new RectangleF(rx + rw * 0.52f, contentY, rw * 0.48f, 18), fmtR);

                // Featured full-width Auto-Signature card (switches cursor automatically per pet!)
                var sigR = new RectangleF(rx, contentY + 24, rw, 56f);
                bool sigSel = current.CursorToy == CursorToys.Signature;
                bool sigHov = IsHover("cursor", CursorToys.Signature);
                FillRound(g, sigR, 13f, sigSel ? accentSoft : sigHov ? cardHover : card, sigSel || sigHov ? accent : border, sigSel ? 1.85f : 1.1f);
                CursorToys.DrawToyIcon(g, new RectangleF(sigR.X + 12, sigR.Y + 10, 36f, 36f), CursorToys.Signature, current.Coat, darkMode, null);

                float badgeW = Math.Max(54f, g.MeasureString(loc.SignatureAutoBadge, chipFont).Width + 16f);
                var autoPill = new RectangleF(sigR.Right - 12 - badgeW, sigR.Y + 15, badgeW, 26f);
                FillRound(g, autoPill, 13f, sigSel ? accent : stagePane, sigSel ? accent : border, 1f);
                using (var ab = new SolidBrush(sigSel ? Color.White : muted))
                    g.DrawString(loc.SignatureAutoBadge, chipFont, ab, autoPill, fmtC);

                float sigTextW = autoPill.X - (sigR.X + 56) - 8;
                using (var tb = new SolidBrush(sigSel ? (darkMode ? Color.White : Color.FromArgb(148, 66, 18)) : ink))
                    g.DrawString(loc.SignatureAutoTitle, itemFont, tb, new RectangleF(sigR.X + 56, sigR.Y + 7, sigTextW, 20), fmtL);
                string propSub = loc.Coats[current.Coat] + " → " + loc.PropNames[(int)Characters.Get(current.Coat).SignatureProp];
                using (var sb = new SolidBrush(sigSel ? (darkMode ? Color.FromArgb(245, 200, 150) : Color.FromArgb(164, 88, 36)) : muted))
                    g.DrawString(propSub, subFont, sb, new RectangleF(sigR.X + 56, sigR.Y + 29, sigTextW, 18), fmtL);
                if (recordZones) AddZone(sigR, "cursor", CursorToys.Signature);

                // 3 cols x 4 rows grid of all 12 direct cursors (Default, Fish, Sword, Book, Peach, Carrot, Laser, Yarn, Feather, Mouse, Dot, Custom)
                float gy = sigR.Bottom + 10, cGap = 8f, rGap = 8f;
                float cw = (rw - cGap * 2f) / 3f, ch = 50f;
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
                    using (var tb = new SolidBrush(sel ? (darkMode ? Color.White : Color.FromArgb(148, 66, 18)) : ink))
                        g.DrawString(label, chipFont, tb, new RectangleF(cr.X + 38, cr.Y, cr.Width - 43, ch), fmtL);
                    if (recordZones) AddZone(cr, "cursor", toyId);
                }

                // Import Custom Cursor button (full width)
                float impY = gy + 4 * ch + 3 * rGap + 10;
                var impR = new RectangleF(rx, impY, rw, 38f);
                bool iHov = IsHover("cursorImport", 0);
                FillRound(g, impR, 11f, iHov ? accentSoft : stagePane, iHov ? accent : border, iHov ? 1.4f : 1.05f);
                float ix = impR.X + 22, iy = impR.Y + 19f;
                Color iCol = iHov ? accent : muted;
                using (var ip = new Pen(iCol, 1.65f) { StartCap = LineCap.Round, LineJoin = LineJoin.Round })
                using (var ir = RoundedRect(new RectangleF(ix - 8f, iy - 6f, 16, 12), 3f))
                {
                    g.DrawPath(ip, ir);
                    g.DrawLine(ip, ix, iy + 2.8f, ix, iy - 2.8f);
                    g.DrawLine(ip, ix - 2.8f, iy - 0.5f, ix, iy - 3.1f);
                    g.DrawLine(ip, ix + 2.8f, iy - 0.5f, ix, iy - 3.1f);
                }
                using (var tb = new SolidBrush(iHov ? accent : ink))
                    g.DrawString(loc.CursorImport, chipFont, tb, new RectangleF(impR.X + 42, impR.Y, impR.Width - 50, 38f), fmtL);
                if (recordZones) AddZone(impR, "cursorImport", 0);

                // Dedicated prominent toggle: Hide Pet, Keep Active Cursor!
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

                // Bottom 2 side-by-side toggles (Laser Trail + Toy Reaction)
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
                // Tab 2: All 16 Live Action Preview Buttons (2 cols x 8 rows)
                float ay = contentY + 2, cGap = 11f, rGap = 8f;
                float aw = (rw - cGap) / 2f, ah = 51f;
                for (int i = 0; i < ActionKeys.Length; i++)
                {
                    int col = i % 2, row = i / 2;
                    var ar = new RectangleF(rx + col * (aw + cGap), ay + row * (ah + rGap), aw, ah);
                    bool hov = IsHover("action", i);
                    FillRound(g, ar, 12f, hov ? accentSoft : card, hov ? accent : border, hov ? 1.5f : 1.05f);
                    Color pCol = hov ? accent : muted;
                    using (var pb = new SolidBrush(pCol))
                        g.FillPolygon(pb, new[] { new PointF(ar.X + 16, ar.Y + ah * .5f - 4.5f), new PointF(ar.X + 16, ar.Y + ah * .5f + 4.5f), new PointF(ar.X + 24, ar.Y + ah * .5f) });
                    using (var tb = new SolidBrush(hov ? (darkMode ? Color.White : Color.FromArgb(148, 66, 18)) : ink))
                        g.DrawString(loc.StudioActions[i], itemFont, tb, new RectangleF(ar.X + 34, ar.Y, ar.Width - 42, ah), fmtL);
                    if (recordZones) AddZone(ar, "action", i);
                }
            }
            else
            {
                // Tab 3: Volume + Opacity + 8 Smart Switches (2x4) + 6 Languages (3x2) + Hotkey Hint
                var volCard = new RectangleF(rx, contentY, rw, 70);
                FillRound(g, volCard, 13f, card, border, 1.05f);
                g.DrawString(loc.VolumeSection, secFont, mutedB, new RectangleF(volCard.X + 14, volCard.Y + 7, 220, 18), fmtL);
                string volText = VolLevels[current.VolumeIndex] == 0 ? loc.Mute : VolLevels[current.VolumeIndex] + "%";
                g.DrawString(volText, chipFont, inkB, new RectangleF(volCard.Right - 84, volCard.Y + 7, 70, 18), fmtR);
                float vw = (rw - 28 - 28) / 5f;
                for (int i = 0; i < 5; i++)
                {
                    var vr = new RectangleF(volCard.X + 14 + i * (vw + 7), volCard.Y + 30, vw, 30);
                    bool sel = current.VolumeIndex == i, hov = IsHover("vol", i);
                    FillRound(g, vr, 9f, sel ? accent : hov ? cardHover : stagePane, sel ? accent : border, 1f);
                    string lbl = i == 0 ? loc.Mute : VolLevels[i] + "%";
                    using (var vb = new SolidBrush(sel ? Color.White : ink))
                        g.DrawString(lbl, chipFont, vb, vr, fmtC);
                    if (recordZones) AddZone(vr, "vol", i);
                }

                // Opacity 5-level bar (40%..100%)
                var opCard = new RectangleF(rx, volCard.Bottom + 8, rw, 70);
                FillRound(g, opCard, 13f, card, border, 1.05f);
                g.DrawString(loc.OpacitySection, secFont, mutedB, new RectangleF(opCard.X + 14, opCard.Y + 7, 220, 18), fmtL);
                int opIdx = Math.Max(0, Math.Min(OpacLevels.Length - 1, current.OpacityIndex));
                g.DrawString(OpacLevels[opIdx] + "%", chipFont, inkB, new RectangleF(opCard.Right - 84, opCard.Y + 7, 70, 18), fmtR);
                for (int i = 0; i < 5; i++)
                {
                    var or = new RectangleF(opCard.X + 14 + i * (vw + 7), opCard.Y + 30, vw, 30);
                    bool sel = opIdx == i, hov = IsHover("opac", i);
                    FillRound(g, or, 9f, sel ? teal : hov ? cardHover : stagePane, sel ? teal : border, 1f);
                    using (var ob = new SolidBrush(sel ? Color.White : ink))
                        g.DrawString(OpacLevels[i] + "%", chipFont, ob, or, fmtC);
                    if (recordZones) AddZone(or, "opac", i);
                }

                // 2 cols x 4 rows desktop-intelligence toggles (8 total)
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
                float sy0 = opCard.Bottom + 8, sColGap = 10f, sRowGap = 7f;
                float sw2 = (rw - sColGap) / 2f, sh2 = 38f;
                for (int i = 0; i < 8; i++)
                {
                    int col = i % 2, row = i / 2;
                    var sr = new RectangleF(rx + col * (sw2 + sColGap), sy0 + row * (sh2 + sRowGap), sw2, sh2);
                    bool hov = IsHover(sTags[i], 0);
                    FillRound(g, sr, 11f, hov ? cardHover : card, hov ? accent : border, 1.05f);
                    g.DrawString(sLabels[i], chipFont, inkB, new RectangleF(sr.X + 11, sr.Y, sr.Width - 54, sr.Height), fmtL);
                    var tog = new RectangleF(sr.Right - 44, sr.Y + 9, 34, 20);
                    FillRound(g, tog, 10f, sVals[i] ? accent : border, Color.Transparent, 0);
                    float kx = sVals[i] ? tog.Right - 17 : tog.X + 3;
                    using (var kb = new SolidBrush(Color.White))
                        g.FillEllipse(kb, kx, tog.Y + 3, 14, 14);
                    if (recordZones) AddZone(sr, sTags[i], 0);
                }

                float langY = sy0 + 4 * sh2 + 3 * sRowGap + 8;
                var langCard = new RectangleF(rx, langY, rw, 88);
                FillRound(g, langCard, 13f, card, border, 1.05f);
                g.DrawString(loc.LanguageSection, secFont, mutedB, new RectangleF(langCard.X + 14, langCard.Y + 7, 220, 18), fmtL);
                float lw = (rw - 28 - 16) / 3f;
                for (int i = 0; i < Locale.Count; i++)
                {
                    int col = i % 3, row = i / 3;
                    var lr = new RectangleF(langCard.X + 14 + col * (lw + 8), langCard.Y + 29 + row * 28, lw, 24);
                    bool sel = current.Lang == i, hov = IsHover("lang", i);
                    FillRound(g, lr, 8f, sel ? accent : hov ? cardHover : stagePane, sel ? accent : border, 1f);
                    using (var lb = new SolidBrush(sel ? Color.White : ink))
                        g.DrawString(Locale.NativeNames[i], chipFont, lb, lr, fmtC);
                    if (recordZones) AddZone(lr, "lang", i);
                }

                var tipR = new RectangleF(rx, langCard.Bottom + 8, rw, 48);
                FillRound(g, tipR, 11f, stagePane, border, 1f);
                g.DrawString(loc.HotkeyHint, noteFont, mutedB, new RectangleF(tipR.X + 12, tipR.Y + 3, tipR.Width - 24, tipR.Height - 6), fmtWrap);
            }
        }

        using (var outP = new Pen(border, 1f))
            g.DrawRectangle(outP, 0.5f, 0.5f, LogicalW - 1f, LogicalH - 1f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.ScaleTransform(dpi, dpi);
        RenderTo(e.Graphics, dark, true);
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
            Invalidate();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (stageDragging)
        {
            float dx = (e.X / dpi) - stageDragStartX;
            if (Math.Abs(dx) > 2f) stageDragged = true;
            stageYawOffset = Ease.Delta(stageYawOffset + dx * 0.022);
            stageDragStartX = e.X / dpi;
            Invalidate();
            return;
        }
        string tag; int idx;
        FindZone(e.Location, out tag, out idx);
        if (tag == "stage")
        {
            float lx = e.X / dpi, ly = e.Y / dpi;
            stagePointer = new PointF(Math.Max(30, Math.Min(216, (lx - 20) * 1.05f)), Math.Max(40, Math.Min(216, (ly - (TitleH + 36)) * 1.05f)));
        }
        if (tag != hoverTag || idx != hoverIndex)
        {
            hoverTag = tag; hoverIndex = idx;
            Cursor = tag == "stage" ? Cursors.SizeWE : tag != "" ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!stageDragging && hoverTag != "") { hoverTag = ""; hoverIndex = -1; Invalidate(); }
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
            stageDragStartX = e.X / dpi;
            Capture = true;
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
            if (!stageDragged)
            {
                queuedPreviewPress = 1;
                currentActionLabel = Locale.Get(current.Lang).StudioActions[4];
                if (ActionPicked != null) ActionPicked("pawLeft");
            }
            Invalidate();
            return;
        }

        string tag; int idx;
        if (!FindZone(e.Location, out tag, out idx)) return;

        Locale loc = Locale.Get(current.Lang);
        if (tag == "hide") { HidePanel(); return; }
        if (tag == "pause") { if (PauseToggled != null) PauseToggled(); return; }
        if (tag == "hidePet") { if (HidePetToggled != null) HidePetToggled(); return; }
        if (tag == "showBones") { if (ShowBonesToggled != null) ShowBonesToggled(); return; }
        if (tag == "throwYarn") { if (ThrowYarnRequested != null) ThrowYarnRequested(); return; }
        if (tag == "quit") { HidePanel(); if (QuitRequested != null) QuitRequested(); return; }
        if (tag == "tab") { activeTab = idx; Invalidate(); return; }
        if (tag == "group") { activeGroup = idx; Invalidate(); return; }
        if (tag == "coat") { stageYawOffset = 0; if (CoatPicked != null) CoatPicked(idx); currentActionLabel = ""; return; }
        if (tag == "randomCoat")
        {
            int next = (current.Coat + 1 + rng.Next(Characters.Count - 1)) % Characters.Count;
            activeGroup = Characters.GroupOf(next);
            stageYawOffset = 0;
            if (CoatPicked != null) CoatPicked(next);
            currentActionLabel = "";
            return;
        }
        if (tag == "size") { if (SizePicked != null) SizePicked(idx); return; }
        if (tag == "cursor")
        {
            if (idx == CursorToys.Custom && String.IsNullOrEmpty(current.CustomCursorPath))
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
        if (tag == "quick" || tag == "action")
        {
            string key = (tag == "quick" && idx == 2) ? "swats3" : ActionKeys[idx];
            currentActionLabel = tag == "quick" ? loc.QuickChips[idx] : loc.StudioActions[idx];
            if (key == "swats3") queuedPreviewPress = 3;
            else queuedPreviewDemo = key;
            if (ActionPicked != null) ActionPicked(key);
            Invalidate();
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
        stageReset = true;
        StepPreview(1.0, .016);
        float sc = Math.Max(1f, s.Dpi);
        var bmp = new Bitmap((int)Math.Ceiling(LogicalW * sc), (int)Math.Ceiling(LogicalH * sc), PixelFormat.Format32bppPArgb);
        bmp.SetResolution(96f * sc, 96f * sc);
        using (var g = Graphics.FromImage(bmp))
        {
            g.ScaleTransform(sc, sc);
            RenderTo(g, darkMode, false);
        }
        return bmp;
    }
}
