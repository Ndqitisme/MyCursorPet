using System.Runtime.InteropServices;
using MyCursorPet.Core;
using MyCursorPet.Native;

namespace MyCursorPet.Rendering;

/// <summary>
/// The thrown toy's own layered window. Unlike the pet's it takes clicks, but only on the toy: pixels with alpha 0
/// let them through. Never activated. Created and pumped by the overlay thread, which reads what happened once per frame.
/// </summary>
internal sealed class ToyWindow : IDisposable
{
    private const double GrabRadiusDip = 16.0;

    private readonly string _className = "MyCursorPet_Toy_" + Guid.NewGuid().ToString("N");
    private readonly Win32Interop.WndProcDelegate _wndProcDelegate; // Keep alive for GC!
    private readonly LayeredSurface _surface = new();
    private (PArgbImage? Image, double X, double Y, double Spin, double Radius, double Unit, double Alpha) _drawn;
    private uint _pressed;   // the WM_?BUTTONDOWN that started the press; 0 = none
    private bool _grabbed;

    public IntPtr Handle { get; }
    public LayeredSurface Surface => _surface;

    /// <summary>A button went down on the toy and is still down.</summary>
    public bool Pressed => _pressed != 0;

    /// <summary>The toy has been right-clicked.</summary>
    public bool PutAwayAsked { get; private set; }

    public ToyWindow(bool hiddenFromCapture)
    {
        _wndProcDelegate = WndProc;
        IntPtr hInstance = Win32Interop.GetModuleHandleW(null);
        var wc = new Win32Interop.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<Win32Interop.WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
            hInstance = hInstance,
            hCursor = Win32Interop.LoadCursorW(IntPtr.Zero, (IntPtr)Win32Interop.OCR_HAND),
            lpszClassName = _className
        };
        Win32Interop.RegisterClassExW(ref wc);
        Handle = Win32Interop.CreateWindowExW(
            Win32Interop.OverlayExStyle & ~Win32Interop.WS_EX_TRANSPARENT,
            _className,
            "MyCursorPetToy",
            Win32Interop.WS_POPUP,
            -32000, -32000, 1, 1,
            IntPtr.Zero,
            IntPtr.Zero,
            hInstance,
            IntPtr.Zero);
        if (hiddenFromCapture)
            DesktopSense.SetHiddenFromCapture(Handle, true);
    }

    /// <summary>True once per left press.</summary>
    public bool TakeGrab()
    {
        bool grabbed = _grabbed;
        _grabbed = false;
        return grabbed;
    }

    public bool Contains(Win32Interop.POINT pt) =>
        _drawn.Alpha > 0.0 &&
        Math.Pow(pt.X - _drawn.X, 2) + Math.Pow(pt.Y - _drawn.Y, 2) <= Math.Pow(GrabRadius(_drawn.Radius, _drawn.Unit), 2);

    private static double GrabRadius(double radius, double unit) => Math.Max(radius, GrabRadiusDip * unit);

    /// <summary>Draw the toy if anything about it has changed; false = it is at rest and nothing was done.</summary>
    public bool Draw(PArgbImage image, double x, double y, double spin, double radius, double unit, double alpha)
    {
        var next = (image, x, y, spin, radius, unit, alpha);
        if (next == _drawn) return false;
        if (alpha <= 0.0)
        {
            Hide();
            _drawn = next;
            return true;
        }

        double grab = GrabRadius(radius, unit);
        int half = (int)Math.Ceiling(Math.Max(grab, radius * Math.Sqrt(2.0))) + 1;
        if (!_surface.EnsureSize(half * 2, half * 2)) return false;

        IntPtr gp = _surface.Graphics;
        GdiPlusFlat.GdipGraphicsClear(gp, 0);
        GdiPlusFlat.GdipSetInterpolationMode(gp, GdiPlusFlat.InterpolationModeHighQualityBicubic);
        GdiPlusFlat.GdipSetSmoothingMode(gp, GdiPlusFlat.SmoothingModeAntiAlias);
        GdiPlusFlat.GdipSetPixelOffsetMode(gp, GdiPlusFlat.PixelOffsetModeHighQuality);
        // 1 of 255 once the window's own alpha is applied: nothing to see, but it takes the click.
        int hitAlpha = Math.Clamp((int)Math.Ceiling(1.0 / Math.Max(alpha, 1.0 / 255.0)), 1, 255);
        if (GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(hitAlpha, 0, 0, 0), out IntPtr brush) == 0)
        {
            GdiPlusFlat.GdipFillEllipse(gp, brush, (float)(half - grab), (float)(half - grab), (float)(grab * 2.0), (float)(grab * 2.0));
            GdiPlusFlat.GdipDeleteBrush(brush);
        }
        GdiPlusFlat.GdipSaveGraphics(gp, out uint saved);
        GdiPlusFlat.GdipTranslateWorldTransform(gp, half, half, GdiPlusFlat.MatrixOrderPrepend);
        GdiPlusFlat.GdipRotateWorldTransform(gp, (float)(spin * 180.0 / Math.PI % 360.0), GdiPlusFlat.MatrixOrderPrepend);
        float r = (float)radius;
        GdiPlusFlat.GdipDrawImageRect(gp, image.NativeBitmap, -r, -r, r * 2f, r * 2f);
        GdiPlusFlat.GdipRestoreGraphics(gp, saved);
        GdiPlusFlat.GdipFlush(gp, GdiPlusFlat.FlushIntentionSync);

        _surface.Commit(Handle, x - half, y - half, alpha);
        if (_drawn.Alpha <= 0.0)
            Win32Interop.ShowWindow(Handle, Win32Interop.SW_SHOWNOACTIVATE);
        _drawn = next;
        return true;
    }

    /// <summary>Out of sight until the next Draw.</summary>
    public void Hide()
    {
        if (Pressed) Win32Interop.ReleaseCapture();
        if (Handle != IntPtr.Zero)
            Win32Interop.ShowWindow(Handle, Win32Interop.SW_HIDE);
        _drawn = default;
    }

    public bool SetHiddenFromCapture(bool hidden)
    {
        bool ok = DesktopSense.SetHiddenFromCapture(Handle, hidden);
        if (_drawn.Alpha > 0.0)
            _drawn.Image = null;   // the call has wiped the picture
        return ok;
    }

    /// <summary>Only notes what happened: the window must not be destroyed from inside its own procedure.</summary>
    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case Win32Interop.WM_MOUSEACTIVATE:
                return Win32Interop.MA_NOACTIVATE;
            case Win32Interop.WM_LBUTTONDOWN:
            case Win32Interop.WM_RBUTTONDOWN:
                // The release has to come here even when the toy is no longer under the pointer.
                Win32Interop.SetCapture(hWnd);
                _pressed = msg;
                _grabbed |= msg == Win32Interop.WM_LBUTTONDOWN;
                return IntPtr.Zero;
            case Win32Interop.WM_LBUTTONUP:
            case Win32Interop.WM_RBUTTONUP:
                PutAwayAsked |= msg == Win32Interop.WM_RBUTTONUP && _pressed == Win32Interop.WM_RBUTTONDOWN;
                Win32Interop.ReleaseCapture();
                _pressed = 0;
                return IntPtr.Zero;
            case Win32Interop.WM_CAPTURECHANGED:
                _pressed = 0;
                return IntPtr.Zero;
            default:
                return Win32Interop.DefWindowProcW(hWnd, msg, wParam, lParam);
        }
    }

    public void Dispose()
    {
        _surface.Dispose();
        if (Handle != IntPtr.Zero)
            Win32Interop.DestroyWindow(Handle);
        Win32Interop.UnregisterClassW(_className, Win32Interop.GetModuleHandleW(null));
    }
}
