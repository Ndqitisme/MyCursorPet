using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

// Custom Cat-Eared Popover Menu converted from cat-cursor Mac-only CatMenu / MenuPanel (Sources/Play.swift):
// - Real per-pixel alpha UpdateLayeredWindow so the curved cat ears & soft drop shadow have zero jagged edges!
// - Header tinted by active pet's fur color (auto-contrasting text via luma) + live 3D portrait + ON/OFF toggle
// - Quick group switcher + character strip, Throw Yarn, Cursor Only, 5-level Size, Sound, Open Studio, Quit App
// - Screen-aware multi-monitor placement above/beside tray icon; dismisses cleanly on outside click or Esc
sealed class TrayCatMenu : Form
{
    [StructLayout(LayoutKind.Sequential)]
    struct Header { public int size, width, height; public short planes, depth; public int format, length, x, y, used, important; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Blend { public byte op, flags, opacity, alpha; }

    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Header info, uint usage, out IntPtr pixels, IntPtr file, int offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref Point at, ref Size size, IntPtr src, ref Point from, uint key, ref Blend b, uint flags);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);

    const float LogicalW = 332f;
    const float EarUp = 22f;
    const float EdgePad = 14f;
    const float LogicalH = 514f;

    public sealed class MenuState
    {
        public int Coat = Characters.Solalion, Size, Volume, Lang, Theme;
        public bool Paused, HidePet, YarnBallOut;
        public float Dpi;
        public PetLookOptions Look;
    }

    public event Action TogglePauseRequested;
    public event Action<int> CoatPicked;
    public event Action ThrowYarnRequested;
    public event Action ToggleHidePetRequested;
    public event Action<int> SizePicked;
    public event Action ToggleSoundRequested;
    public event Action SnipRequested;
    public event Action PinClipboardRequested;
    public event Action OcrRequested;
    public event Action StickyNoteRequested;
    public event Action OpenStudioRequested;
    public event Action QuitRequested;

    internal Func<IntPtr> GetPetOverlayAnchor;
    internal Func<IntPtr[]> GetPetOverlayHandles;
    internal Action RequestPetOverlayRaise;

    struct HitZone
    {
        public RectangleF Rect;
        public string Tag;
        public int Index;
    }

    readonly List<HitZone> zones = new List<HitZone>();
    readonly Bitmap[] miniCache = new Bitmap[Characters.Count];
    Bitmap heroBmp;
    int heroBmpCoat = -1;
    PetLookOptions heroBmpLook;
    Bitmap selectedMiniBmp;
    int selectedMiniCoat = -1;
    PetLookOptions selectedMiniLook;
    Cat miniCat, heroCat;
    MenuState state = new MenuState { Coat = Characters.Solalion, Dpi = 1f, Size = 2, Volume = 35 };
    int activeGroup = Characters.GroupOf(Characters.Solalion);
    internal int ActiveGroup { get { return activeGroup; } }
    float dpi = 1f;
    bool dark;
    string hoverTag = "";
    int hoverIdx = -1;
    Point lastAnchorScreen;
    DateTime lastHiddenAt = DateTime.MinValue;
    bool awaitingFocus;

    IntPtr dc, dib, bits, prevObj;
    Bitmap surfaceBmp;
    int surfW, surfH;

    string cachedFontFamily = "";
    Font titleFont, secFont, btnFont, chipFont, smallFont;
    StringFormat fmtL, fmtC;

    public bool RecentlyClosed
    {
        get { return (DateTime.UtcNow - lastHiddenAt).TotalMilliseconds < 240; }
    }

    public TrayCatMenu()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        Text = "MyCursorPet Menu";
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80000 | 0x80 | 0x8; // WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST (the TopMost property would take focus on Show)
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DesktopSense.HardenLayeredHwnd(Handle);
    }

    protected override void WndProc(ref Message m)
    {
        DesktopSense.KeepBehindTopMostOverlay(ref m, Handle, GetPetOverlayAnchor, GetPetOverlayHandles, RequestPetOverlayRaise);
        if (DesktopSense.HandleLayeredWndProc(ref m, Handle, clickThrough: false, noActivate: false, onReset: Redraw)) return;
        base.WndProc(ref m);
    }

    void EnsureFonts(string ff)
    {
        if (string.Equals(cachedFontFamily, ff, StringComparison.Ordinal) && titleFont != null) return;
        DisposeFonts();
        cachedFontFamily = ff;
        titleFont = new Font(ff, 15.6f, FontStyle.Bold, GraphicsUnit.Pixel);
        secFont = new Font(ff, 11.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        btnFont = new Font(ff, 12.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        chipFont = new Font(ff, 11f, FontStyle.Bold, GraphicsUnit.Pixel);
        smallFont = new Font(ff, 10.2f, FontStyle.Bold, GraphicsUnit.Pixel);
        fmtL = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        fmtC = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
    }

    void DisposeFonts()
    {
        if (titleFont != null) { titleFont.Dispose(); titleFont = null; }
        if (secFont != null) { secFont.Dispose(); secFont = null; }
        if (btnFont != null) { btnFont.Dispose(); btnFont = null; }
        if (chipFont != null) { chipFont.Dispose(); chipFont = null; }
        if (smallFont != null) { smallFont.Dispose(); smallFont = null; }
        if (fmtL != null) { fmtL.Dispose(); fmtL = null; }
        if (fmtC != null) { fmtC.Dispose(); fmtC = null; }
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

    void EnsureSurface(int w, int h)
    {
        if (w == surfW && h == surfH && dc != IntPtr.Zero) return;
        ReleaseSurface();
        dc = CreateCompatibleDC(IntPtr.Zero);
        if (dc == IntPtr.Zero) return;
        var hdr = new Header { size = 40, width = w, height = -h, planes = 1, depth = 32 };
        dib = CreateDIBSection(dc, ref hdr, 0, out bits, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero)
        {
            DeleteDC(dc);
            dc = IntPtr.Zero;
            bits = IntPtr.Zero;
            return;
        }
        prevObj = SelectObject(dc, dib);
        surfaceBmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
        surfW = w; surfH = h;
    }

    void ReleaseSurface()
    {
        if (surfaceBmp != null) { surfaceBmp.Dispose(); surfaceBmp = null; }
        if (dc != IntPtr.Zero)
        {
            SelectObject(dc, prevObj);
            DeleteObject(dib);
            DeleteDC(dc);
            dc = IntPtr.Zero; dib = IntPtr.Zero; bits = IntPtr.Zero;
        }
        surfW = surfH = 0;
    }

    static bool SameLook(PetLookOptions a, PetLookOptions b)
    {
        return a.SameAs(b);
    }

    Bitmap GetThumb(int charId, bool large)
    {
        if (charId < 0 || charId >= Characters.Count) charId = 0;
        if (large)
        {
            if (heroBmp != null && heroBmpCoat == charId && SameLook(heroBmpLook, state.Look))
                return heroBmp;
            if (heroBmp != null) { heroBmp.Dispose(); heroBmp = null; }
            int px = 104;
            var bmp = new Bitmap(px, px, PixelFormat.Format32bppPArgb);
            if (heroCat == null) heroCat = new Cat(2);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.Transparent);
                Posture p = Moves.Idle(0.12);
                p.yaw = -0.24;
                p.smile = 0.72;
                p.blush = 0.45;
                p.spark = 0.4;
                float scMul, yFrac;
                StudioWindow.GetPortraitFraming(charId, out scMul, out yFrac);
                g.TranslateTransform(px * 0.5f, px * Math.Min(0.88f, yFrac - 0.08f));
                float sc = 0.74f * scMul;
                g.ScaleTransform(sc, sc);
                heroCat.Draw(g, charId, p, 0.25, false, state.Lang, state.Theme, state.Look);
            }
            heroBmp = bmp;
            heroBmpCoat = charId;
            heroBmpLook = state.Look;
            return heroBmp;
        }
        if (charId == state.Coat && !state.Look.IsDefault)
        {
            if (selectedMiniBmp != null && selectedMiniCoat == charId && SameLook(selectedMiniLook, state.Look))
                return selectedMiniBmp;
            if (selectedMiniBmp != null) { selectedMiniBmp.Dispose(); selectedMiniBmp = null; }
            int spx = 52;
            var sbmp = new Bitmap(spx, spx, PixelFormat.Format32bppPArgb);
            if (miniCat == null) miniCat = new Cat(1);
            using (var g = Graphics.FromImage(sbmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.Transparent);
                Posture p = Moves.Idle(0.12);
                p.yaw = -0.24;
                p.smile = 0.72;
                p.blush = 0.45;
                p.spark = 0.4;
                float scMul, yFrac;
                StudioWindow.GetPortraitFraming(charId, out scMul, out yFrac);
                g.TranslateTransform(spx * 0.5f, spx * 0.80f);
                float sc = 0.40f * scMul;
                g.ScaleTransform(sc, sc);
                miniCat.Draw(g, charId, p, 0.25, false, state.Lang, state.Theme, state.Look);
            }
            selectedMiniBmp = sbmp;
            selectedMiniCoat = charId;
            selectedMiniLook = state.Look;
            return selectedMiniBmp;
        }
        if (miniCache[charId] != null) return miniCache[charId];
        int mpx = 52;
        var mbmp = new Bitmap(mpx, mpx, PixelFormat.Format32bppPArgb);
        if (miniCat == null) miniCat = new Cat(1);
        using (var g = Graphics.FromImage(mbmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Color.Transparent);
            Posture p = Moves.Idle(0.12);
            p.yaw = -0.24;
            p.smile = 0.72;
            p.blush = 0.45;
            p.spark = 0.4;
            float scMul, yFrac;
            StudioWindow.GetPortraitFraming(charId, out scMul, out yFrac);
            g.TranslateTransform(mpx * 0.5f, mpx * 0.80f);
            float sc = 0.40f * scMul;
            g.ScaleTransform(sc, sc);
            miniCat.Draw(g, charId, p, 0.25, false);
        }
        miniCache[charId] = mbmp;
        return mbmp;
    }

    float CurrentLogicalH()
    {
        int cnt = Characters.GroupMembers[activeGroup].Length;
        int rows = Math.Max(2, (cnt + 3) / 4);
        return LogicalH + (rows - 2) * 52f;
    }

    void UpdateBoundsForActiveGroup(bool fromOpen)
    {
        float curH = CurrentLogicalH();
        Rectangle work = Screen.FromPoint(lastAnchorScreen).WorkingArea;
        float rawDpi = Math.Max(1f, state.Dpi);
        dpi = Math.Max(0.75f, Math.Min(rawDpi, Math.Min((work.Width - 16f) / (LogicalW + EdgePad * 2f), (work.Height - 16f) / (curH + EdgePad * 2f))));
        int w = (int)Math.Ceiling((LogicalW + EdgePad * 2f) * dpi);
        int h = (int)Math.Ceiling((curH + EdgePad * 2f) * dpi);
        int x, y;
        if (fromOpen)
        {
            x = lastAnchorScreen.X - w / 2;
            y = lastAnchorScreen.Y - h + (int)Math.Round(EdgePad * dpi) - 6;
            if (y < work.Top - 6) y = lastAnchorScreen.Y + 6;
        }
        else
        {
            x = Left + (Width - w) / 2;
            bool nearBottom = (Top + Height / 2) > (work.Top + work.Height / 2);
            y = nearBottom ? (Bottom - h) : Top;
        }
        x = Math.Max(work.Left - 4, Math.Min(work.Right - w + 4, x));
        y = Math.Max(work.Top - 4, Math.Min(work.Bottom - h + 4, y));
        Bounds = new Rectangle(x, y, w, h);
    }

    // Shows the menu without focus, so that the second press of a double-click still reaches the tray icon: taking focus
    // would close the flyout of hidden icons. TakeFocus follows once a double-click is ruled out.
    public void OpenAt(Point anchorScreen, MenuState s)
    {
        if (!Arrange(anchorScreen, s)) return;
        awaitingFocus = true;
        if (!Visible) Show();
        const uint noSize = 1, noMove = 2, noActivate = 0x10;
        SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, noSize | noMove | noActivate); // above the taskbar and its flyout
        if (RequestPetOverlayRaise != null) RequestPetOverlayRaise();
    }

    public void TakeFocus()
    {
        if (!Visible || !awaitingFocus) return;
        awaitingFocus = false;
        SetForegroundWindow(Handle);
        Activate();
        if (RequestPetOverlayRaise != null) RequestPetOverlayRaise();
    }

    // Loads the fonts and portraits ahead of the first click.
    public void Prepare(MenuState s)
    {
        if (surfaceBmp == null) Arrange(Point.Empty, s);
    }

    bool Arrange(Point anchorScreen, MenuState s)
    {
        state = s;
        activeGroup = Characters.GroupOf(s.Coat);
        lastAnchorScreen = anchorScreen;
        dark = DetectDarkTheme();
        UpdateBoundsForActiveGroup(true);

        hoverTag = "";
        hoverIdx = -1;
        // CRITICAL (R1-03): ensure HWND exists BEFORE UpdateLayeredWindow so first open is never 0% alpha!
        if (!IsHandleCreated) CreateHandle();
        return RedrawCore();
    }

    public void RefreshTheme()
    {
        if (IsDisposed) return;
        bool nowDark = DetectDarkTheme();
        if (nowDark == dark) return;
        dark = nowDark;
        if (Visible) Redraw();
    }

    public void SyncState(MenuState s)
    {
        state = s;
        if (Visible) Redraw();
    }

    public void CloseMenu()
    {
        if (Visible)
        {
            awaitingFocus = false;
            Hide();
            lastHiddenAt = DateTime.UtcNow;
        }
    }

    // Created once for the app's lifetime: Alt+F4 hides it, "End task" quits the app.
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing || e.CloseReason == CloseReason.TaskManagerClosing)
        {
            e.Cancel = true;
            CloseMenu();
            Action quit = DesktopSense.OverlayCloseRequested;
            if (e.CloseReason == CloseReason.TaskManagerClosing && quit != null) quit();
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        CloseMenu();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            CloseMenu();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    static GraphicsPath CatEarCardPath(RectangleF r)
    {
        float y = r.Top + EarUp;
        float rad = 22f;
        var p = new GraphicsPath();
        // Top-left corner + Left cat ear!
        p.AddArc(r.Left, y, rad * 2f, rad * 2f, 180, 35);
        p.AddBezier(r.Left + 4f, y + 10f, r.Left + 10f, r.Top + 4f, r.Left + 24f, r.Top - 2f, r.Left + 34f, r.Top + 5f);
        p.AddLine(r.Left + 34f, r.Top + 5f, r.Left + 74f, y);
        // Flat top bridge between ears
        p.AddLine(r.Left + 74f, y, r.Right - 74f, y);
        // Right cat ear + Top-right corner!
        p.AddLine(r.Right - 74f, y, r.Right - 34f, r.Top + 5f);
        p.AddBezier(r.Right - 34f, r.Top + 5f, r.Right - 24f, r.Top - 2f, r.Right - 10f, r.Top + 4f, r.Right - 4f, y + 10f);
        p.AddArc(r.Right - rad * 2f, y, rad * 2f, rad * 2f, 325, 35);
        // Right side + Bottom corners + Left side
        p.AddArc(r.Right - rad * 2f, r.Bottom - rad * 2f, rad * 2f, rad * 2f, 0, 90);
        p.AddArc(r.Left, r.Bottom - rad * 2f, rad * 2f, rad * 2f, 90, 90);
        p.CloseFigure();
        return p;
    }

    static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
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
        using (var path = RoundRect(r, radius))
        {
            if (fill.A > 0) using (var br = new SolidBrush(fill)) g.FillPath(br, path);
            if (border.A > 0 && penW > 0) using (var pn = new Pen(border, penW)) g.DrawPath(pn, path);
        }
    }

    void AddZone(RectangleF r, string tag, int index)
    {
        zones.Add(new HitZone { Rect = r, Tag = tag, Index = index });
    }

    bool IsHover(string tag, int index)
    {
        return hoverTag == tag && hoverIdx == index;
    }

    public Bitmap Snapshot(MenuState s, bool darkMode = false)
    {
        state = s;
        activeGroup = Characters.GroupOf(s.Coat);
        dark = darkMode;
        dpi = Math.Max(1f, s.Dpi);
        float curH = CurrentLogicalH();
        int w = (int)Math.Ceiling((LogicalW + EdgePad * 2f) * dpi);
        int h = (int)Math.Ceiling((curH + EdgePad * 2f) * dpi);
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
            DrawMenuTo(g, false);
        return bmp;
    }

    public void Redraw()
    {
        RedrawCore();
    }

    bool RedrawCore()
    {
        if (IsDisposed || !IsHandleCreated) return false;
        int w = Width, h = Height;
        if (w <= 0 || h <= 0) return false;
        EnsureSurface(w, h);
        if (surfaceBmp == null) return false;

        using (var g = Graphics.FromImage(surfaceBmp))
        {
            DrawMenuTo(g, true);
            g.Flush(FlushIntention.Sync);
        }

        DesktopSense.FlushGdi();
        var at = Location;
        var sz = new Size(w, h);
        var src = Point.Empty;
        var blend = new Blend { opacity = 255, alpha = 1 };
        if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref at, ref sz, dc, ref src, 0, ref blend, 2))
        {
            if (Visible) CloseMenu();
            return false;
        }
        return true;
    }

    void DrawMenuTo(Graphics g, bool recordZones)
    {
        if (recordZones) zones.Clear();
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.ScaleTransform(dpi, dpi);

            Locale loc = Locale.Get(state.Lang);
            EnsureFonts(loc.FontFamily ?? "Segoe UI");
            CharacterSpec spec = Characters.Get(state.Coat);

            int furRgb = Characters.EffectiveBadgeTintRgb(state.Coat, state.Look);
            Color headerBg = Color.FromArgb(255, (furRgb >> 16) & 255, (furRgb >> 8) & 255, furRgb & 255);
            double luma = (0.299 * headerBg.R + 0.587 * headerBg.G + 0.114 * headerBg.B) / 255.0;
            // For pure-white characters (Chiikawa, Snowball, Gidget, White Cat), tint header warmly so ears & header pop!
            if (luma > 0.88)
            {
                int tintHex = spec.AccColor != 0 ? spec.AccColor : 0xE8D4BE;
                int tr = (tintHex >> 16) & 255, tg = (tintHex >> 8) & 255, tb = tintHex & 255;
                headerBg = Color.FromArgb(255, (238 * 3 + tr) / 4, (228 * 3 + tg) / 4, (218 * 3 + tb) / 4);
                luma = (0.299 * headerBg.R + 0.587 * headerBg.G + 0.114 * headerBg.B) / 255.0;
            }
            Color headerInk = luma < 0.55 ? Color.White : Color.FromArgb(38, 32, 28);

            Color accent = state.Theme == 1 ? (dark ? Color.FromArgb(222, 86, 112) : Color.FromArgb(194, 58, 84))
                         : state.Theme == 2 ? Color.FromArgb(229, 180, 55)
                         : (dark ? Color.FromArgb(242, 152, 74) : Color.FromArgb(234, 126, 54));
            Color accentText = state.Theme == 1 ? (dark ? Color.FromArgb(255, 168, 186) : Color.FromArgb(155, 36, 59))
                             : state.Theme == 2 ? (dark ? Color.FromArgb(252, 212, 92) : Color.FromArgb(128, 88, 6))
                             : (dark ? Color.FromArgb(250, 178, 108) : Color.FromArgb(152, 68, 18));
            Color accentInk = (state.Theme == 2 || (dark && state.Theme == 0)) ? Color.FromArgb(28, 22, 16) : Color.White;
            Color cardBg = dark
                ? (state.Theme == 1 ? Color.FromArgb(34, 25, 31) : state.Theme == 2 ? Color.FromArgb(32, 30, 25) : Color.FromArgb(30, 29, 38))
                : (state.Theme == 1 ? Color.FromArgb(251, 241, 230) : state.Theme == 2 ? Color.FromArgb(255, 250, 236) : Color.FromArgb(250, 247, 242));
            Color tileBg = dark
                ? (state.Theme == 1 ? Color.FromArgb(52, 39, 47) : state.Theme == 2 ? Color.FromArgb(48, 45, 36) : Color.FromArgb(46, 44, 58))
                : (state.Theme == 2 ? Color.FromArgb(247, 235, 200) : Color.White);
            Color softFill = dark ? Color.FromArgb(32, 255, 255, 255) : Color.FromArgb(16, 0, 0, 0);
            Color ink = dark ? Color.FromArgb(244, 240, 236) : Color.FromArgb(38, 32, 28);
            Color muted = dark ? Color.FromArgb(172, 166, 180) : Color.FromArgb(118, 108, 100);
            Color border = dark ? Color.FromArgb(72, 68, 84) : Color.FromArgb(218, 210, 200);
            Color teal = dark ? Color.FromArgb(15, 118, 110) : Color.FromArgb(13, 148, 136);
            Color danger = Color.FromArgb(216, 68, 68);

            var cardRect = new RectangleF(EdgePad, EdgePad, LogicalW, CurrentLogicalH());

            // Soft layered drop shadow behind cat-eared silhouette
            for (int sh = 4; sh >= 1; sh--)
            {
                var sr = new RectangleF(cardRect.X - sh * 0.9f, cardRect.Y + sh * 1.4f, cardRect.Width + sh * 1.8f, cardRect.Height + sh * 1.6f);
                using (var sp = CatEarCardPath(sr))
                using (var sb = new SolidBrush(Color.FromArgb(14 + (5 - sh) * 5, 18, 14, 16)))
                    g.FillPath(sb, sp);
            }

            using (var mainPath = CatEarCardPath(cardRect))
            {
                // Fill full card silhouette with cardBg first so curved bottom corners NEVER bleed headerBg!
                using (var cbAll = new SolidBrush(cardBg)) g.FillPath(cbAll, mainPath);

                var clipSave = g.Save();
                g.SetClip(mainPath, CombineMode.Intersect);

                float headTop = cardRect.Top + EarUp + 4f;
                float bodyTop = headTop + 94f;
                using (var hb = new SolidBrush(headerBg))
                    g.FillRectangle(hb, cardRect.Left, cardRect.Top, cardRect.Width, bodyTop - cardRect.Top);

                // Inner ear pink/tint highlights
                Color innerEar = luma < 0.55 ? Color.FromArgb(55, 255, 255, 255) : Color.FromArgb(50, 230, 120, 140);
                using (var ieb = new SolidBrush(innerEar))
                {
                    g.FillPolygon(ieb, new[] { new PointF(cardRect.Left + 18, cardRect.Top + 26), new PointF(cardRect.Left + 29, cardRect.Top + 9), new PointF(cardRect.Left + 54, cardRect.Top + 26) });
                    g.FillPolygon(ieb, new[] { new PointF(cardRect.Right - 18, cardRect.Top + 26), new PointF(cardRect.Right - 29, cardRect.Top + 9), new PointF(cardRect.Right - 54, cardRect.Top + 26) });
                }

                // Header contents (Name + ON/OFF toggle + Live Portrait positioned cleanly below top bridge)
                using (var hInkB = new SolidBrush(headerInk))
                    g.DrawString(loc.Coats[state.Coat], titleFont, hInkB, new RectangleF(cardRect.Left + 16, headTop + 10, 202, 28), fmtL);

                var onPill = new RectangleF(cardRect.Left + 16, headTop + 44, 148, 34);
                bool onHov = IsHover("pause", 0);
                Color pillFill = dark ? (onHov ? Color.FromArgb(58, 54, 68) : Color.FromArgb(44, 42, 54)) : (onHov ? Color.FromArgb(255, 248, 240) : Color.White);
                FillRound(g, onPill, 17f, pillFill, dark ? border : Color.FromArgb(45, 0, 0, 0), 1f);
                string onTxt = state.Paused ? loc.MenuStateOff : loc.MenuStateOn;
                using (var tb = new SolidBrush(ink))
                    g.DrawString(onTxt, btnFont, tb, new RectangleF(onPill.X + 13, onPill.Y, 82, onPill.Height), fmtL);
                var swTrack = new RectangleF(onPill.Right - 46, onPill.Y + 7, 38, 20);
                FillRound(g, swTrack, 10f, !state.Paused ? accent : Color.FromArgb(204, 196, 188), Color.Transparent, 0);
                float knobX = !state.Paused ? swTrack.Right - 17 : swTrack.X + 3;
                using (var kb = new SolidBrush(Color.White)) g.FillEllipse(kb, knobX, swTrack.Y + 3, 14, 14);
                if (recordZones) AddZone(onPill, "pause", 0);

                Bitmap portrait = GetThumb(state.Coat, true);
                g.DrawImage(portrait, cardRect.Right - 98, headTop + 4, 88, 88);

                using (var sep = new Pen(dark ? Color.FromArgb(46, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0), 1f))
                    g.DrawLine(sep, cardRect.Left, bodyTop, cardRect.Right, bodyTop);

                float px = cardRect.Left + 14f, pw = cardRect.Width - 28f;
                float cy = bodyTop + 10f;

                // 1. 5-Group compact pills (Cats | Chiikawa | SLOP | Heroes | Wild)
                float[] gW = { 0.14f, 0.22f, 0.24f, 0.20f, 0.20f };
                float gx = px;
                float gAvail = pw - 4f * (Characters.GroupTotal - 1);
                for (int gIdx = 0; gIdx < Characters.GroupTotal; gIdx++)
                {
                    float gw = gAvail * gW[gIdx];
                    var gr = new RectangleF(gx, cy, gw, 24f);
                    gx += gw + 4f;
                    bool gAct = activeGroup == gIdx, gHov = IsHover("group", gIdx);
                    FillRound(g, gr, 8f, gAct ? accent : gHov ? tileBg : softFill, Color.Transparent, 0);
                    string shortG = loc.GroupShortNames[gIdx];
                    using (var gb = new SolidBrush(gAct ? accentInk : ink))
                        g.DrawString(shortG, smallFont, gb, gr, fmtC);
                    if (recordZones) AddZone(gr, "group", gIdx);
                }

                // 2. Character quick strip (4-col x 2-row for <=8, dynamically expands to 4-col x 3-row for 12 Heroes!)
                cy += 30f;
                int[] members = Characters.GroupMembers[activeGroup];
                int cnt = members.Length;
                int cols = 4;
                int rows = Math.Max(2, (cnt + cols - 1) / cols);
                float tw = (pw - 18f) / cols, th = 46f;
                for (int k = 0; k < cnt; k++)
                {
                    int cid = members[k];
                    int col = k % cols, row = k / cols;
                    var cr = new RectangleF(px + col * (tw + 6f), cy + row * (th + 6f), tw, th);
                    bool sel = state.Coat == cid, hov = IsHover("coat", cid);
                    FillRound(g, cr, 11f, sel ? Color.FromArgb(52, accent.R, accent.G, accent.B) : hov ? tileBg : softFill, sel ? accent : Color.Transparent, sel ? 1.6f : 0f);
                    Bitmap mini = GetThumb(cid, false);
                    g.DrawImage(mini, cr.X + (cr.Width - 40f) * 0.5f, cr.Y + 3f, 40f, 40f);
                    if (recordZones) AddZone(cr, "coat", cid);
                }

                // 3. Throw Yarn Ball + Cursor Only row
                cy += rows * th + (rows - 1) * 6f + 10f;
                float halfW = (pw - 8f) * 0.5f;
                bool yarnEnabled = !state.Paused && !state.HidePet;
                var yarnR = new RectangleF(px, cy, halfW, 38f);
                bool yHov = yarnEnabled && IsHover("yarn", 0);
                Color yBg = !yarnEnabled ? softFill : state.YarnBallOut ? teal : yHov ? Color.FromArgb(228, accent) : accent;
                Color yFg = !yarnEnabled ? muted : state.YarnBallOut ? Color.White : accentInk;
                FillRound(g, yarnR, 12f, yBg, yarnEnabled ? Color.Transparent : border, yarnEnabled ? 0f : 1f);
                using (var yb = new SolidBrush(yFg))
                    g.DrawString(state.YarnBallOut ? loc.PutYarnBtn : loc.ThrowYarnBtn, chipFont, yb, yarnR, fmtC);
                if (recordZones && yarnEnabled) AddZone(yarnR, "yarn", 0);

                var hideR = new RectangleF(px + halfW + 8f, cy, halfW, 38f);
                bool hHov = IsHover("hidePet", 0);
                FillRound(g, hideR, 12f, state.HidePet ? teal : hHov ? tileBg : softFill, state.HidePet ? teal : border, 1f);
                using (var hpb = new SolidBrush(state.HidePet ? Color.White : ink))
                    g.DrawString(state.HidePet ? loc.CursorOnlyShowBtn : loc.CursorOnlyBtn, chipFont, hpb, hideR, fmtC);
                if (recordZones) AddZone(hideR, "hidePet", 0);

                // 4. Size 5-level bar
                cy += 46f;
                using (var mb = new SolidBrush(muted))
                    g.DrawString(loc.SizeSection, secFont, mb, new RectangleF(px, cy, pw, 16f), fmtL);
                cy += 19f;
                var szBar = new RectangleF(px, cy, pw, 32f);
                FillRound(g, szBar, 10f, tileBg, border, 1f);
                float sw = (pw - 6f) / 5f;
                for (int i = 0; i < 5; i++)
                {
                    var sr = new RectangleF(szBar.X + 3f + i * sw, szBar.Y + 3f, sw, 26f);
                    bool sel = state.Size == i, hov = IsHover("size", i);
                    if (sel) FillRound(g, sr, 7f, accent, Color.Transparent, 0);
                    else if (hov) FillRound(g, sr, 7f, softFill, Color.Transparent, 0);
                    using (var sb = new SolidBrush(sel ? accentInk : ink))
                        g.DrawString(loc.Sizes[i], smallFont, sb, sr, fmtC);
                    if (recordZones) AddZone(sr, "size", i);
                }

                // 5. Sound quick toggle
                cy += 40f;
                var sndR = new RectangleF(px, cy, pw, 34f);
                bool sndOn = state.Volume > 0;
                bool sndHov = IsHover("sound", 0);
                FillRound(g, sndR, 11f, sndHov ? tileBg : softFill, border, 1f);
                using (var tb = new SolidBrush(ink))
                    g.DrawString(loc.SoundToggleLabel ?? loc.VolumeSection, chipFont, tb, new RectangleF(sndR.X + 12f, sndR.Y, sndR.Width - 68f, sndR.Height), fmtL);
                var sTr = new RectangleF(sndR.Right - 46f, sndR.Y + 7f, 36f, 20f);
                FillRound(g, sTr, 10f, sndOn ? accent : border, Color.Transparent, 0);
                using (var kb = new SolidBrush(Color.White))
                    g.FillEllipse(kb, sndOn ? sTr.Right - 17f : sTr.X + 3f, sTr.Y + 3f, 14f, 14f);
                if (recordZones) AddZone(sndR, "sound", 0);

                // 6. Quick Tools Strip: Snip | Pin | OCR | Note
                cy += 42f;
                float qGap = 5f, qW = (pw - qGap * 3f) / 4f;
                string[] qTags = { "snip", "pinClip", "ocr", "note" };
                string[] qLbls = { Hotkeys.Caption(loc.TrayQuickSnip, Hotkeys.Snip), Hotkeys.Caption(loc.TrayQuickPin, Hotkeys.Pin), Hotkeys.Caption(loc.TrayQuickOcr, Hotkeys.Ocr), Hotkeys.Caption(loc.TrayQuickNote, Hotkeys.Note) };
                for (int qi = 0; qi < 4; qi++)
                {
                    var qr = new RectangleF(px + qi * (qW + qGap), cy, qW, 32f);
                    bool qh = IsHover(qTags[qi], 0);
                    FillRound(g, qr, 9f, qh ? accent : softFill, qh ? accent : border, 1f);
                    using (var qb2 = new SolidBrush(qh ? accentInk : ink))
                        g.DrawString(qLbls[qi], smallFont, qb2, qr, fmtC);
                    if (recordZones) AddZone(qr, qTags[qi], 0);
                }

                // 7. Footer: Open Studio | Quit App
                cy += 40f;
                var openR = new RectangleF(px, cy, halfW, 36f);
                bool oHov = IsHover("openStudio", 0);
                FillRound(g, openR, 11f, oHov ? tileBg : softFill, oHov ? accent : border, 1.1f);
                using (var ob = new SolidBrush(oHov ? accentText : ink))
                    g.DrawString(loc.MenuCustomizeBtn, chipFont, ob, openR, fmtC);
                if (recordZones) AddZone(openR, "openStudio", 0);

                var quitR = new RectangleF(px + halfW + 8f, cy, halfW, 36f);
                bool qHov = IsHover("quit", 0);
                FillRound(g, quitR, 11f, qHov ? danger : softFill, qHov ? danger : border, 1.1f);
                using (var qb = new SolidBrush(qHov ? Color.White : ink))
                    g.DrawString(loc.Quit, chipFont, qb, quitR, fmtC);
                if (recordZones) AddZone(quitR, "quit", 0);

                g.Restore(clipSave);

                using (var rim = new Pen(dark ? Color.FromArgb(52, 255, 255, 255) : Color.FromArgb(42, 0, 0, 0), 1.1f))
                    g.DrawPath(rim, mainPath);
            }
        }
    }

    bool Hit(Point pt, out string tag, out int idx)
    {
        float lx = pt.X / dpi, ly = pt.Y / dpi;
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

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        string tag; int idx;
        Hit(e.Location, out tag, out idx);
        if (tag != hoverTag || idx != hoverIdx)
        {
            hoverTag = tag; hoverIdx = idx;
            Redraw();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hoverTag != "") { hoverTag = ""; hoverIdx = -1; Redraw(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        // The shadow can cover the icon and catch the second press of a double-click.
        Point at = PointToScreen(e.Location);
        Size near = SystemInformation.DoubleClickSize;
        if (!awaitingFocus || e.Button != MouseButtons.Left || Math.Abs(at.X - lastAnchorScreen.X) > near.Width || Math.Abs(at.Y - lastAnchorScreen.Y) > near.Height) return;
        CloseMenu();
        if (OpenStudioRequested != null) OpenStudioRequested();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        string tag; int idx;
        if (!Hit(e.Location, out tag, out idx)) return;
        if (tag == "pause") { if (TogglePauseRequested != null) TogglePauseRequested(); return; }
        if (tag == "group") { activeGroup = idx; UpdateBoundsForActiveGroup(false); Redraw(); return; }
        if (tag == "coat") { if (CoatPicked != null) CoatPicked(idx); return; }
        if (tag == "yarn") { CloseMenu(); if (ThrowYarnRequested != null) ThrowYarnRequested(); return; }
        if (tag == "hidePet") { if (ToggleHidePetRequested != null) ToggleHidePetRequested(); return; }
        if (tag == "size") { if (SizePicked != null) SizePicked(idx); return; }
        if (tag == "sound") { if (ToggleSoundRequested != null) ToggleSoundRequested(); return; }
        if (tag == "snip") { CloseMenu(); if (SnipRequested != null) SnipRequested(); return; }
        if (tag == "pinClip") { CloseMenu(); if (PinClipboardRequested != null) PinClipboardRequested(); return; }
        if (tag == "ocr") { CloseMenu(); if (OcrRequested != null) OcrRequested(); return; }
        if (tag == "note") { CloseMenu(); if (StickyNoteRequested != null) StickyNoteRequested(); return; }
        if (tag == "openStudio") { CloseMenu(); if (OpenStudioRequested != null) OpenStudioRequested(); return; }
        if (tag == "quit") { CloseMenu(); if (QuitRequested != null) QuitRequested(); return; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ReleaseSurface();
            DisposeFonts();
            if (miniCat != null) { miniCat.Dispose(); miniCat = null; }
            if (heroCat != null) { heroCat.Dispose(); heroCat = null; }
            if (heroBmp != null) { heroBmp.Dispose(); heroBmp = null; }
            if (selectedMiniBmp != null) { selectedMiniBmp.Dispose(); selectedMiniBmp = null; }
            for (int i = 0; i < miniCache.Length; i++)
            {
                if (miniCache[i] != null) { miniCache[i].Dispose(); miniCache[i] = null; }
            }
        }
        base.Dispose(disposing);
    }
}
