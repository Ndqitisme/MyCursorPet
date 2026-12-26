using System.Runtime.InteropServices;
using MyCursorPet.Native;

namespace MyCursorPet.Rendering;

/// <summary>
/// Pure Win32 click-through layered window rendering a silky crimson laser trail and pulsing ruby halo
/// ONLY when Companion Mode + Laser Dot pointer + LaserTrail are active.
/// Ported from PawCursor `LaserOverlay` (MIT, © 2026 miniongk) to pure Win32 `LayeredSurface` + GDI+ Flat API
/// (zero WinForms/System.Drawing overhead; 0% CPU and 0 MB DIB when hidden; &lt; 0.5 MB when active).
/// Owned strictly by the overlay render thread.
/// </summary>
internal sealed class LaserTrailWindow : IDisposable
{
    private struct TrailPt
    {
        public float X;
        public float Y;
        public double TimeSec;
    }

    private const int MaxPts = 14;
    private const double TrailLifeSec = 0.20;
    private const int MaxBoxPx = 320;

    private readonly string _className = "MyCursorPet_LaserTrail_" + Guid.NewGuid().ToString("N");
    private readonly Win32Interop.WndProcDelegate _wndProcDelegate;
    private readonly LayeredSurface _surface = new();
    private readonly TrailPt[] _pts = new TrailPt[MaxPts];
    private int _ptCount;
    private bool _visible;
    private bool _captureHidden;
    private double _lastIdlePaintSec = -1.0;

    public IntPtr Handle { get; }

    public LaserTrailWindow(bool hiddenFromCapture)
    {
        _wndProcDelegate = WndProc;
        IntPtr hInstance = Win32Interop.GetModuleHandleW(null);
        var wc = new Win32Interop.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<Win32Interop.WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
            hInstance = hInstance,
            lpszClassName = _className
        };
        Win32Interop.RegisterClassExW(ref wc);
        Handle = Win32Interop.CreateWindowExW(
            Win32Interop.OverlayExStyle,
            _className,
            "MyCursorPetLaserTrail",
            Win32Interop.WS_POPUP,
            -32000, -32000, 1, 1,
            IntPtr.Zero,
            IntPtr.Zero,
            hInstance,
            IntPtr.Zero);

        if (Handle != IntPtr.Zero && hiddenFromCapture)
        {
            if (DesktopSense.SetHiddenFromCapture(Handle, true))
                _captureHidden = true;
        }
    }

    public void SetHiddenFromCapture(bool hidden)
    {
        if (Handle == IntPtr.Zero || _captureHidden == hidden) return;
        if (DesktopSense.SetHiddenFromCapture(Handle, hidden))
            _captureHidden = hidden;
    }

    public void Hide()
    {
        _ptCount = 0;
        _lastIdlePaintSec = -1.0;
        if (_visible && Handle != IntPtr.Zero)
        {
            Win32Interop.ShowWindow(Handle, Win32Interop.SW_HIDE);
            _visible = false;
        }
        // Reclaim DIB memory immediately when laser trail is not active
        if (_surface.Width > 0)
            _surface.Dispose();
    }

    public void Step(Win32Interop.POINT cursorPos, double timeSec, double dpiScale, double alpha)
    {
        if (Handle == IntPtr.Zero || alpha <= 0.01)
        {
            Hide();
            return;
        }

        float dpi = (float)Math.Clamp(dpiScale, 1.0, 3.0);
        bool moved = _ptCount == 0 ||
                     Math.Abs(_pts[_ptCount - 1].X - cursorPos.X) + Math.Abs(_pts[_ptCount - 1].Y - cursorPos.Y) >= 2f;

        if (moved)
        {
            if (_ptCount == MaxPts)
            {
                Array.Copy(_pts, 1, _pts, 0, MaxPts - 1);
                _ptCount = MaxPts - 1;
            }
            _pts[_ptCount++] = new TrailPt { X = cursorPos.X, Y = cursorPos.Y, TimeSec = timeSec };
        }
        else if (_ptCount > 0)
        {
            _pts[_ptCount - 1].TimeSec = timeSec;
        }

        // Expire aged tail segments while always preserving the live cursor head
        int keep = 0;
        for (int i = 0; i < _ptCount - 1; i++)
        {
            if (timeSec - _pts[i].TimeSec <= TrailLifeSec)
                _pts[keep++] = _pts[i];
        }
        if (_ptCount > 0)
            _pts[keep++] = _pts[_ptCount - 1];
        _ptCount = keep;

        // Throttle gentle breathing halo repaints while stationary
        if (_ptCount <= 1 && _lastIdlePaintSec > 0.0 && timeSec - _lastIdlePaintSec < 0.05)
            return;
        _lastIdlePaintSec = _ptCount <= 1 ? timeSec : -1.0;

        float pad = Math.Max(24f, 26f * dpi);
        float minX = cursorPos.X - pad, maxX = cursorPos.X + pad;
        float minY = cursorPos.Y - pad, maxY = cursorPos.Y + pad;
        for (int i = 0; i < _ptCount; i++)
        {
            if (_pts[i].X - pad < minX) minX = _pts[i].X - pad;
            if (_pts[i].X + pad > maxX) maxX = _pts[i].X + pad;
            if (_pts[i].Y - pad < minY) minY = _pts[i].Y - pad;
            if (_pts[i].Y + pad > maxY) maxY = _pts[i].Y + pad;
        }

        int ox = (int)Math.Floor(minX);
        int oy = (int)Math.Floor(minY);
        int w = Math.Min(MaxBoxPx, Math.Max(64, (int)Math.Ceiling(maxX - ox)));
        int h = Math.Min(MaxBoxPx, Math.Max(64, (int)Math.Ceiling(maxY - oy)));
        if ((w & 1) != 0) w++;
        if ((h & 1) != 0) h++;
        if (maxX - minX > MaxBoxPx) ox = cursorPos.X - w / 2;
        if (maxY - minY > MaxBoxPx) oy = cursorPos.Y - h / 2;

        if (!_surface.EnsureSize(w, h)) return;

        IntPtr gp = _surface.Graphics;
        GdiPlusFlat.GdipSetCompositingMode(gp, GdiPlusFlat.CompositingModeSourceCopy);
        GdiPlusFlat.GdipGraphicsClear(gp, 0);
        GdiPlusFlat.GdipSetCompositingMode(gp, GdiPlusFlat.CompositingModeSourceOver);
        GdiPlusFlat.GdipSetSmoothingMode(gp, GdiPlusFlat.SmoothingModeAntiAlias);
        GdiPlusFlat.GdipSetPixelOffsetMode(gp, GdiPlusFlat.PixelOffsetModeHighQuality);

        // Tapered crimson laser trail (outer glow + bright hot pink core)
        for (int i = 1; i < _ptCount; i++)
        {
            double age = (timeSec - _pts[i - 1].TimeSec) / TrailLifeSec;
            double fade = Math.Max(0.0, 1.0 - age);
            fade *= fade;
            if (fade <= 0.02) continue;

            float x0 = _pts[i - 1].X - ox, y0 = _pts[i - 1].Y - oy;
            float x1 = _pts[i].X - ox, y1 = _pts[i].Y - oy;
            float prog = (float)i / Math.Max(1, _ptCount - 1);

            float outerW = (3.2f + 7.2f * prog) * dpi;
            float coreW = (1.2f + 2.8f * prog) * dpi;
            int outerA = Math.Clamp((int)(92 * fade * prog), 1, 255);
            int coreA = Math.Clamp((int)(185 * fade * prog), 1, 255);

            DrawRoundLine(gp, GdiPlusFlat.Argb(outerA, 255, 36, 52), outerW, x0, y0, x1, y1);
            DrawRoundLine(gp, GdiPlusFlat.Argb(coreA, 255, 165, 175), coreW, x0, y0, x1, y1);
        }

        // Soft pulsing ruby halo under the live laser dot (5 concentric additive rings)
        float cx = cursorPos.X - ox, cy = cursorPos.Y - oy;
        float pulse = 1.0f + 0.14f * (float)Math.Sin(timeSec * 5.2);
        float haloR = 16f * dpi * pulse;
        for (int ring = 5; ring >= 1; ring--)
        {
            float frac = ring / 5f;
            float r = haloR * frac;
            int a = Math.Clamp((int)(22 * (1.25f - frac * 0.75f)), 4, 48);
            if (GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(a, 255, 32, 48), out IntPtr brush) == 0)
            {
                GdiPlusFlat.GdipFillEllipse(gp, brush, cx - r, cy - r, r * 2f, r * 2f);
                GdiPlusFlat.GdipDeleteBrush(brush);
            }
        }

        GdiPlusFlat.GdipFlush(gp, GdiPlusFlat.FlushIntentionSync);
        _surface.Commit(Handle, ox, oy, alpha);
        if (!_visible)
        {
            Win32Interop.ShowWindow(Handle, Win32Interop.SW_SHOWNOACTIVATE);
            _visible = true;
        }
    }

    private static void DrawRoundLine(IntPtr gp, uint argb, float width, float x0, float y0, float x1, float y1)
    {
        if (GdiPlusFlat.GdipCreatePen1(argb, width, GdiPlusFlat.UnitPixel, out IntPtr pen) != 0)
            return;
        try
        {
            GdiPlusFlat.GdipSetPenStartCap(pen, GdiPlusFlat.LineCapRound);
            GdiPlusFlat.GdipSetPenEndCap(pen, GdiPlusFlat.LineCapRound);
            GdiPlusFlat.GdipDrawLine(gp, pen, x0, y0, x1, y1);
        }
        finally
        {
            GdiPlusFlat.GdipDeletePen(pen);
        }
    }

    private static IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam) =>
        Win32Interop.DefWindowProcW(hWnd, msg, wParam, lParam);

    public void Dispose()
    {
        _surface.Dispose();
        if (Handle != IntPtr.Zero)
            Win32Interop.DestroyWindow(Handle);
        Win32Interop.UnregisterClassW(_className, Win32Interop.GetModuleHandleW(null));
    }
}
