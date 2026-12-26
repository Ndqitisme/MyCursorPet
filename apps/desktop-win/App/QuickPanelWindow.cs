using System.Runtime.InteropServices;
using Microsoft.Win32;
using MyCursorPet.Core;
using MyCursorPet.Native;
using MyCursorPet.Skin;

namespace MyCursorPet.App;

internal sealed record QuickPanelState(
    AppSettings Settings,
    IReadOnlyList<SkinDescriptor> Skins,
    IReadOnlyCollection<string> ActiveActs,
    string ActiveSkinName,
    bool HasToy,
    bool ToyIsOut,
    bool AutostartEnabled);

/// <summary>
/// Ultra-lightweight native Win32 + GDI+ Flat API frameless Quick Control Panel (`Alt+P` or tray menu).
/// Zero WinForms, zero WPF, zero WebView2 — created lazily on demand and releases its DIB buffer when hidden.
/// Supports Windows 11 native rounded corners (`DWMWA_WINDOW_CORNER_PREFERENCE`), Light/Dark theme auto-detection,
/// Per-Monitor DPI scaling, Escape to close, draggable title bar, and bilingual VI/EN UI.
/// </summary>
internal sealed unsafe class QuickPanelWindow : IDisposable
{
    private const float LogicalW = 468f;
    private const float LogicalH = 466f;
    private const float HeaderH = 54f;
    private const float TabBarH = 38f;
    private const float FooterH = 42f;
    private const uint WM_SETICON = 0x0080;
    private const int ICON_SMALL = 0;
    private const int ICON_BIG = 1;

    private readonly record struct HitZone(float X, float Y, float W, float H, uint CmdId, int TabIndex = -1, bool CloseBtn = false)
    {
        public bool Contains(float px, float py) => px >= X && px <= X + W && py >= Y && py <= Y + H;
    }

    private readonly string _className = "MyCursorPet_QuickPanel_" + Guid.NewGuid().ToString("N");
    private readonly Win32Interop.WndProcDelegate _wndProcDelegate;
    private readonly Action<uint> _onCommand;
    private readonly List<HitZone> _zones = new(64);

    private IntPtr _hwnd;
    private IntPtr _memDc;
    private IntPtr _hBitmap;
    private IntPtr _oldBitmap;
    private IntPtr _dibBits;
    private IntPtr _gpBitmap;
    private IntPtr _gpGraphics;
    private IntPtr _segoeFamily;
    private IntPtr _leftFormat;
    private IntPtr _centerFormat;
    private IntPtr _handCursor;
    private IntPtr _arrowCursor;
    private IntPtr _hIconBig;
    private IntPtr _hIconSmall;
    private PArgbImage? _brandMarkActive;
    private PArgbImage? _brandMarkPaused;

    private int _bufW;
    private int _bufH;
    private float _dpi = 1f;
    private bool _dark;
    private int _activeTab; // 0 = Skins, 1 = Cursor & Acts, 2 = Settings
    private int _skinScroll;
    private int _hoverZoneIdx = -1;
    private bool _trackingMouse;
    private bool _visible;
    private bool _disposed;
    private QuickPanelState? _state;

    public bool IsVisible => _visible && _hwnd != IntPtr.Zero && Win32Interop.IsWindowVisible(_hwnd);

    public QuickPanelWindow(Action<uint> onCommand)
    {
        _onCommand = onCommand;
        _wndProcDelegate = WndProc;
        _handCursor = Win32Interop.LoadCursorW(IntPtr.Zero, (IntPtr)Win32Interop.OCR_HAND);
        _arrowCursor = Win32Interop.LoadCursorW(IntPtr.Zero, (IntPtr)Win32Interop.OCR_NORMAL);
    }

    public void Toggle(QuickPanelState state)
    {
        if (IsVisible)
            Hide();
        else
            Show(state);
    }

    public void Show(QuickPanelState state)
    {
        if (_disposed) return;
        _state = state;
        _dark = DetectDarkTheme();

        Win32Interop.GetCursorPos(out var pt);
        _dpi = (float)Math.Clamp(Win32Interop.GetDpiScaleForPoint(pt), 1.0, 2.5);
        int w = (int)Math.Round(LogicalW * _dpi);
        int h = (int)Math.Round(LogicalH * _dpi);

        EnsureWindowCreated(w, h);
        if (_hwnd == IntPtr.Zero) return;

        var work = DesktopSense.WorkAreaAt(pt);
        int margin = (int)Math.Round(14 * _dpi);
        int x = Math.Clamp(pt.X - w / 2, (int)work.Left + margin, Math.Max((int)work.Left + margin, (int)work.Right - w - margin));
        int y = pt.Y - h - margin;
        if (y < work.Top + margin)
            y = Math.Clamp(pt.Y + margin, (int)work.Top + margin, Math.Max((int)work.Top + margin, (int)work.Bottom - h - margin));

        ApplyDwmFrame();
        Win32Interop.SetWindowPos(_hwnd, Win32Interop.HWND_TOPMOST, x, y, w, h, Win32Interop.SWP_NOOWNERZORDER);
        RenderToBuffer();
        Win32Interop.ShowWindow(_hwnd, Win32Interop.SW_SHOW);
        Win32Interop.SetForegroundWindow(_hwnd);
        Win32Interop.InvalidateRect(_hwnd, IntPtr.Zero, false);
        _visible = true;
    }

    public void UpdateState(QuickPanelState state)
    {
        _state = state;
        if (!IsVisible) return;
        _dark = DetectDarkTheme();
        RenderToBuffer();
        Win32Interop.InvalidateRect(_hwnd, IntPtr.Zero, false);
    }

    public void Hide()
    {
        _visible = false;
        _hoverZoneIdx = -1;
        if (_hwnd != IntPtr.Zero)
            Win32Interop.ShowWindow(_hwnd, Win32Interop.SW_HIDE);
        ReleaseSurface();
    }

    private void EnsureWindowCreated(int w, int h)
    {
        if (_hwnd != IntPtr.Zero) return;
        IntPtr hInstance = Win32Interop.GetModuleHandleW(null);
        if (_hIconBig == IntPtr.Zero)
            _hIconBig = BrandIconLoader.CreateBrandHIcon(32, paused: false);
        if (_hIconSmall == IntPtr.Zero)
            _hIconSmall = BrandIconLoader.CreateBrandHIcon(16, paused: false);

        var wc = new Win32Interop.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<Win32Interop.WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
            hInstance = hInstance,
            hIcon = _hIconBig,
            hIconSm = _hIconSmall,
            hCursor = _arrowCursor,
            lpszClassName = _className
        };
        if (Win32Interop.RegisterClassExW(ref wc) == 0) return;

        _hwnd = Win32Interop.CreateWindowExW(
            Win32Interop.WS_EX_TOPMOST | Win32Interop.WS_EX_TOOLWINDOW,
            _className,
            "MyCursorPet Quick Panel",
            Win32Interop.WS_POPUP | Win32Interop.WS_CLIPCHILDREN,
            -32000, -32000, w, h,
            IntPtr.Zero, IntPtr.Zero, hInstance, IntPtr.Zero);

        if (_hwnd != IntPtr.Zero)
        {
            if (_hIconBig != IntPtr.Zero)
                Win32Interop.SendMessageW(_hwnd, WM_SETICON, (IntPtr)ICON_BIG, _hIconBig);
            if (_hIconSmall != IntPtr.Zero)
                Win32Interop.SendMessageW(_hwnd, WM_SETICON, (IntPtr)ICON_SMALL, _hIconSmall);
        }
    }

    private void ApplyDwmFrame()
    {
        if (_hwnd == IntPtr.Zero) return;
        try
        {
            int corner = 2; // DWMWCP_ROUND
            Win32Interop.DwmSetWindowAttribute(_hwnd, 33, ref corner, sizeof(int));
            int border = _dark ? 0x00443E4E : 0x00C9BFB4; // COLORREF BGR
            Win32Interop.DwmSetWindowAttribute(_hwnd, 34, ref border, sizeof(int));
        }
        catch { }
    }

    private static bool DetectDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int v)
                return v == 0;
        }
        catch { }
        return false;
    }

    private bool EnsureSurface(int w, int h)
    {
        if (w == _bufW && h == _bufH && _gpGraphics != IntPtr.Zero) return true;
        ReleaseSurface();
        GdiPlusFlat.EnsureInitialized();

        IntPtr screenDc = Win32Interop.GetDC(IntPtr.Zero);
        try
        {
            _memDc = Win32Interop.CreateCompatibleDC(screenDc);
            if (_memDc == IntPtr.Zero) return false;
            var bmi = new Win32Interop.BITMAPINFO
            {
                bmiHeader = new Win32Interop.BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<Win32Interop.BITMAPINFOHEADER>(),
                    biWidth = w,
                    biHeight = -h,
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = Win32Interop.BI_RGB
                }
            };
            _hBitmap = Win32Interop.CreateDIBSection(_memDc, ref bmi, Win32Interop.DIB_RGB_COLORS, out IntPtr bits, IntPtr.Zero, 0);
            _dibBits = bits;
            if (_hBitmap == IntPtr.Zero || bits == IntPtr.Zero) { ReleaseSurface(); return false; }

            _oldBitmap = Win32Interop.SelectObject(_memDc, _hBitmap);
            if (GdiPlusFlat.GdipCreateBitmapFromScan0(w, h, w * 4, GdiPlusFlat.PixelFormat32bppPARGB, bits, out _gpBitmap) != 0 ||
                GdiPlusFlat.GdipGetImageGraphicsContext(_gpBitmap, out _gpGraphics) != 0)
            {
                ReleaseSurface();
                return false;
            }
            _bufW = w;
            _bufH = h;
            return true;
        }
        finally
        {
            if (screenDc != IntPtr.Zero) Win32Interop.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private void EnsureTextResources()
    {
        if (_segoeFamily == IntPtr.Zero)
            GdiPlusFlat.GdipCreateFontFamilyFromName("Segoe UI", IntPtr.Zero, out _segoeFamily);
        if (_leftFormat == IntPtr.Zero && GdiPlusFlat.GdipCreateStringFormat(0, 0, out _leftFormat) == 0)
        {
            GdiPlusFlat.GdipSetStringFormatAlign(_leftFormat, GdiPlusFlat.StringAlignmentNear);
            GdiPlusFlat.GdipSetStringFormatLineAlign(_leftFormat, GdiPlusFlat.StringAlignmentCenter);
            GdiPlusFlat.GdipSetStringFormatTrimming(_leftFormat, GdiPlusFlat.StringTrimmingEllipsisCharacter);
        }
        if (_centerFormat == IntPtr.Zero && GdiPlusFlat.GdipCreateStringFormat(0, 0, out _centerFormat) == 0)
        {
            GdiPlusFlat.GdipSetStringFormatAlign(_centerFormat, GdiPlusFlat.StringAlignmentCenter);
            GdiPlusFlat.GdipSetStringFormatLineAlign(_centerFormat, GdiPlusFlat.StringAlignmentCenter);
            GdiPlusFlat.GdipSetStringFormatTrimming(_centerFormat, GdiPlusFlat.StringTrimmingEllipsisCharacter);
        }
    }

    private void RenderToBuffer()
    {
        if (_state is null) return;
        int w = (int)Math.Round(LogicalW * _dpi);
        int h = (int)Math.Round(LogicalH * _dpi);
        if (!EnsureSurface(w, h)) return;
        EnsureTextResources();

        _zones.Clear();
        IntPtr gp = _gpGraphics;
        GdiPlusFlat.GdipSetCompositingMode(gp, GdiPlusFlat.CompositingModeSourceOver);
        GdiPlusFlat.GdipSetSmoothingMode(gp, GdiPlusFlat.SmoothingModeAntiAlias);
        GdiPlusFlat.GdipSetPixelOffsetMode(gp, GdiPlusFlat.PixelOffsetModeHighQuality);
        GdiPlusFlat.GdipSetTextRenderingHint(gp, GdiPlusFlat.TextRenderingHintAntiAlias);

        GdiPlusFlat.GdipSaveGraphics(gp, out uint saved);
        try
        {
            GdiPlusFlat.GdipScaleWorldTransform(gp, _dpi, _dpi, GdiPlusFlat.MatrixOrderPrepend);
            PaintContent(gp, _state);
        }
        finally
        {
            GdiPlusFlat.GdipRestoreGraphics(gp, saved);
        }
        GdiPlusFlat.GdipFlush(gp, GdiPlusFlat.FlushIntentionSync);
    }

    private void PaintContent(IntPtr gp, QuickPanelState st)
    {
        var s = st.Settings;
        string lang = s.Language;

        // Warm editorial palette (no purple-blue gradients)
        uint cBg = _dark ? GdiPlusFlat.Argb(255, 28, 27, 34) : GdiPlusFlat.Argb(255, 250, 248, 245);
        uint cCard = _dark ? GdiPlusFlat.Argb(255, 39, 37, 46) : GdiPlusFlat.Argb(255, 255, 255, 255);
        uint cCardHover = _dark ? GdiPlusFlat.Argb(255, 50, 47, 59) : GdiPlusFlat.Argb(255, 245, 240, 234);
        uint cBorder = _dark ? GdiPlusFlat.Argb(255, 64, 60, 74) : GdiPlusFlat.Argb(255, 224, 217, 208);
        uint cText = _dark ? GdiPlusFlat.Argb(255, 244, 241, 236) : GdiPlusFlat.Argb(255, 34, 30, 28);
        uint cMuted = _dark ? GdiPlusFlat.Argb(255, 162, 156, 170) : GdiPlusFlat.Argb(255, 114, 106, 98);
        uint cAccent = _dark ? GdiPlusFlat.Argb(255, 245, 158, 11) : GdiPlusFlat.Argb(255, 232, 114, 42);
        uint cAccentSoft = _dark ? GdiPlusFlat.Argb(56, 245, 158, 11) : GdiPlusFlat.Argb(34, 232, 114, 42);
        uint cAccentText = GdiPlusFlat.Argb(255, 255, 255, 255);
        uint cGreen = _dark ? GdiPlusFlat.Argb(255, 52, 211, 153) : GdiPlusFlat.Argb(255, 22, 163, 74);

        GdiPlusFlat.GdipGraphicsClear(gp, cBg);

        // Outer subtle frame
        DrawRoundedRect(gp, 0.5f, 0.5f, LogicalW - 1f, LogicalH - 1f, 8f, 0, cBorder, 1f);

        // Header bar with unified MyCursorPet brand mark
        PArgbImage? brandMark = s.Enabled
            ? (_brandMarkActive ??= BrandIconLoader.LoadEmbeddedPng(64, paused: false))
            : (_brandMarkPaused ??= BrandIconLoader.LoadEmbeddedPng(64, paused: true));
        if (brandMark is not null)
        {
            GdiPlusFlat.GdipSetInterpolationMode(gp, GdiPlusFlat.InterpolationModeHighQualityBicubic);
            GdiPlusFlat.GdipDrawImageRect(gp, brandMark.NativeBitmap, 14f, 12f, 30f, 30f);
        }
        else
        {
            DrawRoundedRect(gp, 14f, 12f, 30f, 30f, 8f, cAccent, 0, 0);
        }

        DrawText(gp, $"MyCursorPet · {st.ActiveSkinName}", 52f, 10f, 286f, 22f, 14f, bold: true, cText, center: false);
        string statusText = !s.Enabled
            ? Localization.Get(lang, "panel_paused")
            : s.IsCursorOnlyMode
                ? Localization.Format(lang, "panel_cursor_only_status", Localization.Get(lang, "pointer_" + s.Pointer))
                : s.ReducedMotion
                    ? Localization.Get(lang, "header_reduced_motion")
                    : Localization.Get(lang, "panel_active");
        uint statusColor = !s.Enabled ? cMuted : (s.IsCursorOnlyMode || s.ReducedMotion) ? cAccent : cGreen;
        DrawText(gp, statusText, 52f, 31f, 286f, 16f, 11f, bold: false, statusColor, center: false);

        // Pause/Resume pill button in header
        DrawButton(gp, LogicalW - 122f, 13f, 76f, 28f,
            Localization.Get(lang, s.Enabled ? "panel_pause_btn" : "panel_resume_btn"),
            TrayMenuCommands.CmdTogglePet, !s.Enabled, cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 11.5f);

        // Close button (×)
        int closeIdx = AddZone(LogicalW - 38f, 13f, 26f, 28f, 0, closeBtn: true);
        DrawRoundedRect(gp, LogicalW - 38f, 13f, 26f, 28f, 6f, _hoverZoneIdx == closeIdx ? cCardHover : 0, 0, 0);
        DrawText(gp, "×", LogicalW - 38f, 12f, 26f, 28f, 16f, bold: true, cMuted, center: true);

        // Divider under header
        DrawHLine(gp, 14f, HeaderH, LogicalW - 14f, cBorder);

        // Tabs bar
        string[] tabLabels =
        [
            Localization.Get(lang, "panel_tab_skins"),
            Localization.Get(lang, "panel_tab_cursor"),
            Localization.Get(lang, "panel_tab_settings")
        ];
        float tabW = (LogicalW - 32f - 12f) / 3f;
        for (int t = 0; t < 3; t++)
        {
            float tx = 16f + t * (tabW + 6f);
            float ty = HeaderH + 6f;
            int idx = AddZone(tx, ty, tabW, 28f, 0, tabIndex: t);
            bool active = _activeTab == t;
            bool hover = _hoverZoneIdx == idx;
            DrawRoundedRect(gp, tx, ty, tabW, 28f, 7f,
                active ? cAccent : (hover ? cCardHover : cCard),
                active ? 0 : cBorder, 1f);
            DrawText(gp, tabLabels[t], tx, ty, tabW, 28f, 12f, bold: active, active ? cAccentText : cText, center: true);
        }

        float bodyTop = HeaderH + TabBarH + 8f;
        if (_activeTab == 0)
            PaintSkinsTab(gp, st, bodyTop, cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cMuted, cAccentText);
        else if (_activeTab == 1)
            PaintCursorTab(gp, st, bodyTop, cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cMuted, cAccentText);
        else
            PaintSettingsTab(gp, st, bodyTop, cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cMuted, cAccentText);

        // Footer bar
        float footY = LogicalH - FooterH;
        DrawHLine(gp, 14f, footY, LogicalW - 14f, cBorder);
        DrawText(gp, Localization.Get(lang, "panel_hint_esc"), 16f, footY + 8f, 200f, 26f, 11f, bold: false, cMuted, center: false);
        DrawButton(gp, LogicalW - 194f, footY + 7f, 112f, 28f,
            Localization.Get(lang, "panel_web_studio"),
            TrayMenuCommands.CmdOpenStudio, false, cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 11.5f);
        DrawButton(gp, LogicalW - 74f, footY + 7f, 58f, 28f,
            Localization.Get(lang, "panel_quit"),
            TrayMenuCommands.CmdExit, false, cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 11.5f);
    }

    private void PaintSkinsTab(IntPtr gp, QuickPanelState st, float y,
        uint cCard, uint cCardHover, uint cBorder, uint cAccent, uint cAccentSoft, uint cText, uint cMuted, uint cAccentText)
    {
        var s = st.Settings;
        string lang = s.Language;

        // Skin grid (3 columns x 4 rows = 12 visible at once, scrollable via wheel)
        const int cols = 3;
        const int visibleRows = 4;
        const int pageCap = cols * visibleRows;
        int totalSkins = st.Skins.Count;
        int maxScroll = Math.Max(0, ((totalSkins + cols - 1) / cols) - visibleRows);
        _skinScroll = Math.Clamp(_skinScroll, 0, maxScroll);

        string skinHdr = maxScroll > 0
            ? $"{Localization.Get(lang, "menu_skin")} ({totalSkins} · {(lang == "en" ? "scroll" : "cuộn")})"
            : $"{Localization.Get(lang, "menu_skin")} ({totalSkins})";
        DrawText(gp, skinHdr, 16f, y, 260f, 18f, 11.5f, bold: true, cMuted, center: false);
        y += 22f;

        float gap = 6f;
        float cellW = (LogicalW - 32f - gap * (cols - 1)) / cols;
        float cellH = 34f;
        int startIdx = _skinScroll * cols;
        for (int slot = 0; slot < pageCap && startIdx + slot < totalSkins; slot++)
        {
            int skinIdx = startIdx + slot;
            var desc = st.Skins[skinIdx];
            int row = slot / cols;
            int col = slot % cols;
            float cx = 16f + col * (cellW + gap);
            float cy = y + row * (cellH + gap);
            bool selected = string.Equals(desc.Id, s.SkinId, StringComparison.OrdinalIgnoreCase);
            DrawButton(gp, cx, cy, cellW, cellH, desc.Name.Resolve(lang, desc.Id),
                TrayMenuCommands.CmdSkinBase + (uint)skinIdx, selected, cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 11.5f);
        }

        y += visibleRows * (cellH + gap) + 10f;

        // Size row
        DrawText(gp, Localization.Get(lang, "menu_size"), 16f, y, 120f, 18f, 11.5f, bold: true, cMuted, center: false);
        y += 21f;
        (int Sz, uint Cmd)[] sizes =
        [
            (48, TrayMenuCommands.CmdSize48),
            (64, TrayMenuCommands.CmdSize64),
            (96, TrayMenuCommands.CmdSize96),
            (128, TrayMenuCommands.CmdSize128)
        ];
        float chipW = (LogicalW - 32f - 18f) / 4f;
        for (int i = 0; i < sizes.Length; i++)
        {
            DrawButton(gp, 16f + i * (chipW + 6f), y, chipW, 28f, $"{sizes[i].Sz}px",
                sizes[i].Cmd, s.DisplaySizePx == sizes[i].Sz, cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 11.5f);
        }
        y += 38f;

        // Opacity row
        DrawText(gp, Localization.Get(lang, "menu_opacity"), 16f, y, 140f, 18f, 11.5f, bold: true, cMuted, center: false);
        y += 21f;
        for (int i = 0; i < TrayMenuCommands.OpacityPercents.Length; i++)
        {
            int pct = TrayMenuCommands.OpacityPercents[i];
            DrawButton(gp, 16f + i * (chipW + 6f), y, chipW, 28f, $"{pct}%",
                TrayMenuCommands.CmdOpacityBase + (uint)i, Math.Abs(s.Opacity * 100.0 - pct) < 5.0,
                cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 11.5f);
        }
    }

    private void PaintCursorTab(IntPtr gp, QuickPanelState st, float y,
        uint cCard, uint cCardHover, uint cBorder, uint cAccent, uint cAccentSoft, uint cText, uint cMuted, uint cAccentText)
    {
        var s = st.Settings;
        string lang = s.Language;

        // Cursor Mode (3 clean equal-width buttons: Companion | Replace | Hide Pet + Fish)
        DrawText(gp, Localization.Get(lang, "menu_mode"), 16f, y, 220f, 18f, 11.5f, bold: true, cMuted, center: false);
        y += 21f;
        float halfW = (LogicalW - 38f) / 2f;
        float thirdW = (LogicalW - 32f - 12f) / 3f;
        DrawButton(gp, 16f, y, thirdW, 30f, Localization.Get(lang, "panel_mode_companion"),
            TrayMenuCommands.CmdModeCompanion, s.CursorMode == "companion", cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 11.5f);
        DrawButton(gp, 16f + thirdW + 6f, y, thirdW, 30f, Localization.Get(lang, "panel_mode_replace"),
            TrayMenuCommands.CmdModeReplace, s.CursorMode == "replace", cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 11.5f);
        DrawButton(gp, 16f + (thirdW + 6f) * 2f, y, thirdW, 30f, Localization.Get(lang, "panel_mode_cursor_only"),
            TrayMenuCommands.CmdModeCursorOnly, s.IsCursorOnlyMode, cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 11.5f);
        y += 38f;

        // Pointer pictures
        DrawText(gp, Localization.Get(lang, "menu_pointer"), 16f, y, 300f, 18f, 11.5f, bold: true, cMuted, center: false);
        y += 21f;
        float pW = (LogicalW - 32f - 18f) / 4f;
        for (int i = 0; i < CursorManager.Pointers.Length; i++)
        {
            int row = i / 4;
            int col = i % 4;
            string pid = CursorManager.Pointers[i];
            DrawButton(gp, 16f + col * (pW + 6f), y + row * 34f, pW, 28f,
                Localization.Get(lang, "pointer_" + pid),
                TrayMenuCommands.CmdPointerBase + (uint)i,
                s.CursorMode != "replace" && string.Equals(s.Pointer, pid, StringComparison.OrdinalIgnoreCase),
                cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 11f);
        }
        // 8th slot: Browse custom pointer file
        DrawButton(gp, 16f + 3 * (pW + 6f), y + 34f, pW, 28f,
            Localization.Get(lang, "panel_choose_file"),
            TrayMenuCommands.CmdImportCustomPointer, false,
            cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 11f);
        y += 74f;

        // Laser Trail & Toy Reaction toggles
        DrawToggleRow(gp, 16f, y, halfW, 28f, Localization.Get(lang, "menu_laser_trail"), s.LaserTrail, TrayMenuCommands.CmdLaserTrail, cCard, cCardHover, cBorder, cAccent, cText);
        DrawToggleRow(gp, 22f + halfW, y, halfW, 28f, Localization.Get(lang, "panel_toy_reaction_short"), s.ToyReaction, TrayMenuCommands.CmdToyReaction, cCard, cCardHover, cBorder, cAccent, cText);
        y += 36f;

        // Quick Actions (Toy + Voice + Acts)
        bool canThrowToy = (s.Enabled && !s.IsCursorOnlyMode && st.HasToy) || st.ToyIsOut;
        bool canPlayActs = s.Enabled && s.CursorMode == "companion" && !s.ReducedMotion;
        DrawText(gp, Localization.Get(lang, "menu_act"), 16f, y, 220f, 18f, 11.5f, bold: true, cMuted, center: false);
        y += 20f;
        DrawButton(gp, 16f, y, halfW, 28f, Localization.Get(lang, st.ToyIsOut ? "menu_toy_away" : "menu_toy_throw"),
            TrayMenuCommands.CmdToy, st.ToyIsOut, cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 11.5f, enabled: canThrowToy, cMuted: cMuted);
        DrawButton(gp, 22f + halfW, y, halfW, 28f, Localization.Get(lang, "menu_test_voice"),
            TrayMenuCommands.CmdTestVoice, false, cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 11.5f, enabled: s.Enabled, cMuted: cMuted);
        y += 34f;

        int actSlot = 0;
        for (int i = 0; i < PetActIds.All.Length; i++)
        {
            if (!st.ActiveActs.Contains(PetActIds.All[i])) continue;
            int row = actSlot / 4;
            int col = actSlot % 4;
            DrawButton(gp, 16f + col * (pW + 6f), y + row * 32f, pW, 27f,
                Localization.Get(lang, "act_" + PetActIds.All[i]),
                TrayMenuCommands.CmdActBase + (uint)i, false,
                cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 10.5f, enabled: canPlayActs, cMuted: cMuted);
            actSlot++;
        }
        if (actSlot == 0)
            DrawText(gp, Localization.Get(lang, "menu_act_none"), 16f, y + 4f, LogicalW - 32f, 22f, 11.5f, bold: false, cMuted, center: false);
    }

    private void PaintSettingsTab(IntPtr gp, QuickPanelState st, float y,
        uint cCard, uint cCardHover, uint cBorder, uint cAccent, uint cAccentSoft, uint cText, uint cMuted, uint cAccentText)
    {
        var s = st.Settings;
        string lang = s.Language;
        float fullW = LogicalW - 32f;
        float halfW = (fullW - 6f) / 2f;

        // Sound & Volume
        DrawToggleRow(gp, 16f, y, halfW, 28f, Localization.Get(lang, "menu_sound_on"), s.SoundEnabled, TrayMenuCommands.CmdSoundToggle, cCard, cCardHover, cBorder, cAccent, cText);
        // Language quick toggle
        float langW = (halfW - 6f) / 2f;
        DrawButton(gp, 22f + halfW, y, langW, 28f, "Tiếng Việt", TrayMenuCommands.CmdLangVi, lang == "vi", cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 11f);
        DrawButton(gp, 28f + halfW + langW, y, langW, 28f, "English", TrayMenuCommands.CmdLangEn, lang == "en", cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 11f);
        y += 35f;

        (int Pct, uint Cmd)[] vols =
        [
            (25, TrayMenuCommands.CmdVol25),
            (50, TrayMenuCommands.CmdVol50),
            (75, TrayMenuCommands.CmdVol75),
            (100, TrayMenuCommands.CmdVol100)
        ];
        float chipW = (fullW - 18f) / 4f;
        for (int i = 0; i < vols.Length; i++)
        {
            DrawButton(gp, 16f + i * (chipW + 6f), y, chipW, 26f, $"{Localization.Get(lang, "menu_volume")} {vols[i].Pct}%",
                vols[i].Cmd, s.SoundEnabled && Math.Abs(s.Volume * 100.0 - vols[i].Pct) < 6.0,
                cCard, cCardHover, cBorder, cAccent, cAccentSoft, cText, cAccentText, 10.5f);
        }
        y += 35f;

        // Behavior toggles (6 clean rows)
        (string LabelKey, bool On, uint Cmd)[] toggles =
        [
            ("menu_allow_sleep", s.AllowSleep, TrayMenuCommands.CmdAllowSleep),
            ("menu_hide_fullscreen", s.HideOnFullscreen, TrayMenuCommands.CmdHideFullscreen),
            ("menu_fade_typing", s.FadeWhileTyping, TrayMenuCommands.CmdFadeTyping),
            ("menu_react_system", s.ReactToSystem, TrayMenuCommands.CmdReactSystem),
            ("menu_hide_capture", s.HideFromCapture, TrayMenuCommands.CmdHideCapture),
            ("menu_reduced_motion", s.ReducedMotion, TrayMenuCommands.CmdReducedMotion),
            ("menu_autostart", st.AutostartEnabled, TrayMenuCommands.CmdAutostart)
        ];

        for (int i = 0; i < toggles.Length; i++)
        {
            DrawToggleRow(gp, 16f, y + i * 31f, fullW, 27f,
                Localization.Get(lang, toggles[i].LabelKey), toggles[i].On, toggles[i].Cmd,
                cCard, cCardHover, cBorder, cAccent, cText);
        }
    }

    private int AddZone(float x, float y, float w, float h, uint cmdId, int tabIndex = -1, bool closeBtn = false)
    {
        _zones.Add(new HitZone(x, y, w, h, cmdId, tabIndex, closeBtn));
        return _zones.Count - 1;
    }

    private void DrawButton(IntPtr gp, float x, float y, float w, float h, string label, uint cmdId, bool selected,
        uint cCard, uint cCardHover, uint cBorder, uint cAccent, uint cAccentSoft, uint cText, uint cAccentText, float fontPx,
        bool enabled = true, uint cMuted = 0)
    {
        if (!enabled)
        {
            uint disabledText = cMuted != 0 ? cMuted : cBorder;
            DrawRoundedRect(gp, x, y, w, h, 7f, 0, cBorder, 1f);
            DrawText(gp, label, x + 4f, y, w - 8f, h, fontPx, bold: false, disabledText, center: true);
            return;
        }
        int idx = AddZone(x, y, w, h, cmdId);
        bool hover = _hoverZoneIdx == idx;
        uint fill = selected ? cAccent : (hover ? cCardHover : cCard);
        uint border = selected ? cAccent : (hover ? cAccent : cBorder);
        DrawRoundedRect(gp, x, y, w, h, 7f, fill, border, 1f);
        DrawText(gp, label, x + 4f, y, w - 8f, h, fontPx, bold: selected, selected ? cAccentText : cText, center: true);
    }

    private void DrawToggleRow(IntPtr gp, float x, float y, float w, float h, string label, bool isOn, uint cmdId,
        uint cCard, uint cCardHover, uint cBorder, uint cAccent, uint cText)
    {
        int idx = AddZone(x, y, w, h, cmdId);
        bool hover = _hoverZoneIdx == idx;
        DrawRoundedRect(gp, x, y, w, h, 6f, hover ? cCardHover : cCard, cBorder, 1f);
        DrawText(gp, label, x + 10f, y, w - 52f, h, 11.5f, bold: false, cText, center: false);

        // Clean pill switch on right
        float sw = 30f, sh = 16f;
        float sx = x + w - sw - 10f;
        float sy = y + (h - sh) * 0.5f;
        DrawRoundedRect(gp, sx, sy, sw, sh, sh * 0.5f, isOn ? cAccent : cBorder, 0, 0);
        float knob = sh - 4f;
        float kx = isOn ? sx + sw - knob - 2f : sx + 2f;
        if (GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(255, 255, 255, 255), out IntPtr kb) == 0)
        {
            GdiPlusFlat.GdipFillEllipse(gp, kb, kx, sy + 2f, knob, knob);
            GdiPlusFlat.GdipDeleteBrush(kb);
        }
    }

    private void DrawText(IntPtr gp, string text, float x, float y, float w, float h, float emPx, bool bold, uint argb, bool center)
    {
        if (_segoeFamily == IntPtr.Zero || string.IsNullOrEmpty(text)) return;
        int style = bold ? GdiPlusFlat.FontStyleBold : GdiPlusFlat.FontStyleRegular;
        if (GdiPlusFlat.GdipCreateFont(_segoeFamily, emPx, style, GdiPlusFlat.UnitPixel, out IntPtr font) != 0)
            return;
        if (GdiPlusFlat.GdipCreateSolidFill(argb, out IntPtr brush) != 0)
        {
            GdiPlusFlat.GdipDeleteFont(font);
            return;
        }
        try
        {
            var rect = new GdiPlusFlat.RectF(x, y, w, h);
            GdiPlusFlat.GdipDrawString(gp, text, text.Length, font, ref rect, center ? _centerFormat : _leftFormat, brush);
        }
        finally
        {
            GdiPlusFlat.GdipDeleteBrush(brush);
            GdiPlusFlat.GdipDeleteFont(font);
        }
    }

    private static void DrawHLine(IntPtr gp, float x1, float y, float x2, uint argb)
    {
        if (GdiPlusFlat.GdipCreatePen1(argb, 1f, GdiPlusFlat.UnitPixel, out IntPtr pen) == 0)
        {
            GdiPlusFlat.GdipDrawLine(gp, pen, x1, y, x2, y);
            GdiPlusFlat.GdipDeletePen(pen);
        }
    }

    private static void DrawRoundedRect(IntPtr gp, float x, float y, float w, float h, float r, uint fillArgb, uint borderArgb, float borderW)
    {
        if (GdiPlusFlat.GdipCreatePath(GdiPlusFlat.FillModeAlternate, out IntPtr path) != 0) return;
        try
        {
            float d = Math.Max(2f, Math.Min(r * 2f, Math.Min(w, h)));
            GdiPlusFlat.GdipAddPathArc(path, x, y, d, d, 180, 90);
            GdiPlusFlat.GdipAddPathArc(path, x + w - d, y, d, d, 270, 90);
            GdiPlusFlat.GdipAddPathArc(path, x + w - d, y + h - d, d, d, 0, 90);
            GdiPlusFlat.GdipAddPathArc(path, x, y + h - d, d, d, 90, 90);
            GdiPlusFlat.GdipClosePathFigure(path);

            if ((fillArgb >> 24) != 0 && GdiPlusFlat.GdipCreateSolidFill(fillArgb, out IntPtr fill) == 0)
            {
                GdiPlusFlat.GdipFillPath(gp, fill, path);
                GdiPlusFlat.GdipDeleteBrush(fill);
            }
            if ((borderArgb >> 24) != 0 && borderW > 0f && GdiPlusFlat.GdipCreatePen1(borderArgb, borderW, GdiPlusFlat.UnitPixel, out IntPtr pen) == 0)
            {
                GdiPlusFlat.GdipDrawPath(gp, pen, path);
                GdiPlusFlat.GdipDeletePen(pen);
            }
        }
        finally
        {
            GdiPlusFlat.GdipDeletePath(path);
        }
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case Win32Interop.WM_ERASEBKGND:
                return (IntPtr)1;

            case Win32Interop.WM_PAINT:
            {
                IntPtr hdc = Win32Interop.BeginPaint(hWnd, out var ps);
                if (_memDc != IntPtr.Zero && _bufW > 0 && _bufH > 0)
                    Win32Interop.BitBlt(hdc, 0, 0, _bufW, _bufH, _memDc, 0, 0, Win32Interop.SRCCOPY);
                Win32Interop.EndPaint(hWnd, ref ps);
                return IntPtr.Zero;
            }

            case Win32Interop.WM_KEYDOWN:
                if (wParam.ToInt32() == Win32Interop.VK_ESCAPE)
                {
                    Hide();
                    return IntPtr.Zero;
                }
                break;

            case Win32Interop.WM_CLOSE:
                Hide();
                return IntPtr.Zero;

            case Win32Interop.WM_MOUSEMOVE:
            {
                if (!_trackingMouse)
                {
                    var tme = new Win32Interop.TRACKMOUSEEVENT
                    {
                        cbSize = (uint)Marshal.SizeOf<Win32Interop.TRACKMOUSEEVENT>(),
                        dwFlags = Win32Interop.TME_LEAVE,
                        hwndTrack = hWnd
                    };
                    _trackingMouse = Win32Interop.TrackMouseEvent(ref tme);
                }
                var (lx, ly) = UnpackLogical(lParam);
                int hit = FindZone(lx, ly);
                if (hit != _hoverZoneIdx)
                {
                    _hoverZoneIdx = hit;
                    RenderToBuffer();
                    Win32Interop.InvalidateRect(hWnd, IntPtr.Zero, false);
                }
                return IntPtr.Zero;
            }

            case Win32Interop.WM_MOUSELEAVE:
                _trackingMouse = false;
                if (_hoverZoneIdx != -1)
                {
                    _hoverZoneIdx = -1;
                    RenderToBuffer();
                    Win32Interop.InvalidateRect(hWnd, IntPtr.Zero, false);
                }
                return IntPtr.Zero;

            case Win32Interop.WM_SETCURSOR:
                if ((lParam.ToInt64() & 0xFFFF) == 1) // HTCLIENT
                {
                    Win32Interop.SetCursor(_hoverZoneIdx >= 0 ? _handCursor : _arrowCursor);
                    return (IntPtr)1;
                }
                break;

            case Win32Interop.WM_LBUTTONDOWN:
            {
                var (lx, ly) = UnpackLogical(lParam);
                int hit = FindZone(lx, ly);
                if (hit >= 0)
                {
                    var z = _zones[hit];
                    if (z.CloseBtn)
                        Hide();
                    else if (z.TabIndex >= 0)
                    {
                        _activeTab = z.TabIndex;
                        _hoverZoneIdx = -1;
                        RenderToBuffer();
                        Win32Interop.InvalidateRect(hWnd, IntPtr.Zero, false);
                    }
                    else if (z.CmdId != 0)
                    {
                        if (z.CmdId == TrayMenuCommands.CmdExit)
                            Hide();
                        _onCommand(z.CmdId);
                    }
                }
                else if (ly < HeaderH)
                {
                    // Draggable title bar
                    Win32Interop.ReleaseCapture();
                    Win32Interop.SendMessageW(hWnd, Win32Interop.WM_NCLBUTTONDOWN, (IntPtr)Win32Interop.HTCAPTION, IntPtr.Zero);
                }
                return IntPtr.Zero;
            }

            case Win32Interop.WM_MOUSEWHEEL:
                if (_activeTab == 0 && _state is not null)
                {
                    short delta = unchecked((short)((wParam.ToInt64() >> 16) & 0xFFFF));
                    int step = delta > 0 ? -1 : 1;
                    int next = Math.Max(0, _skinScroll + step);
                    if (next != _skinScroll)
                    {
                        _skinScroll = next;
                        RenderToBuffer();
                        Win32Interop.InvalidateRect(hWnd, IntPtr.Zero, false);
                    }
                }
                return IntPtr.Zero;
        }

        return Win32Interop.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private (float X, float Y) UnpackLogical(IntPtr lParam)
    {
        long lp = lParam.ToInt64();
        short px = unchecked((short)(lp & 0xFFFF));
        short py = unchecked((short)((lp >> 16) & 0xFFFF));
        return (px / _dpi, py / _dpi);
    }

    private int FindZone(float lx, float ly)
    {
        for (int i = _zones.Count - 1; i >= 0; i--)
        {
            if (_zones[i].Contains(lx, ly))
                return i;
        }
        return -1;
    }

    /// <summary>Renders an offscreen PNG snapshot of a tab (no GUI window created/shown) for visual verification.</summary>
    internal bool RenderOffscreenPng(QuickPanelState state, int tab, bool dark, float dpi, string outputPngPath)
    {
        _state = state;
        _activeTab = Math.Clamp(tab, 0, 2);
        _dark = dark;
        _dpi = Math.Clamp(dpi, 1f, 2.5f);
        _hoverZoneIdx = -1;
        RenderToBuffer();
        if (_dibBits == IntPtr.Zero || _bufW <= 0 || _bufH <= 0)
            return false;
        GdiPlusFlat.SavePremultipliedBgraToPng(_dibBits, _bufW, _bufH, outputPngPath);
        int zonesCount = _zones.Count;
        ReleaseSurface();
        return zonesCount > 0;
    }

    private void ReleaseSurface()
    {
        if (_gpGraphics != IntPtr.Zero) { GdiPlusFlat.GdipDeleteGraphics(_gpGraphics); _gpGraphics = IntPtr.Zero; }
        if (_gpBitmap != IntPtr.Zero) { GdiPlusFlat.GdipDisposeImage(_gpBitmap); _gpBitmap = IntPtr.Zero; }
        if (_memDc != IntPtr.Zero)
        {
            if (_oldBitmap != IntPtr.Zero) { Win32Interop.SelectObject(_memDc, _oldBitmap); _oldBitmap = IntPtr.Zero; }
            if (_hBitmap != IntPtr.Zero) { Win32Interop.DeleteObject(_hBitmap); _hBitmap = IntPtr.Zero; }
            Win32Interop.DeleteDC(_memDc);
            _memDc = IntPtr.Zero;
        }
        _dibBits = IntPtr.Zero;
        _bufW = _bufH = 0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Hide();
        _brandMarkActive?.Dispose();
        _brandMarkActive = null;
        _brandMarkPaused?.Dispose();
        _brandMarkPaused = null;
        if (_leftFormat != IntPtr.Zero) { GdiPlusFlat.GdipDeleteStringFormat(_leftFormat); _leftFormat = IntPtr.Zero; }
        if (_centerFormat != IntPtr.Zero) { GdiPlusFlat.GdipDeleteStringFormat(_centerFormat); _centerFormat = IntPtr.Zero; }
        if (_segoeFamily != IntPtr.Zero) { GdiPlusFlat.GdipDeleteFontFamily(_segoeFamily); _segoeFamily = IntPtr.Zero; }
        if (_hwnd != IntPtr.Zero)
        {
            Win32Interop.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }
        Win32Interop.UnregisterClassW(_className, Win32Interop.GetModuleHandleW(null));
        if (_hIconBig != IntPtr.Zero)
        {
            Win32Interop.DestroyIcon(_hIconBig);
            _hIconBig = IntPtr.Zero;
        }
        if (_hIconSmall != IntPtr.Zero)
        {
            Win32Interop.DestroyIcon(_hIconSmall);
            _hIconSmall = IntPtr.Zero;
        }
    }
}
