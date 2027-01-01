using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

// The 32-bit picture behind a transparent window: GDI+ and raw pointers both draw on it, UpdateLayeredWindow shows it.
internal sealed class LayeredSurface : IDisposable
{
    IntPtr dib, previous;
    Bitmap picture;
    Graphics painter;

    public IntPtr Dc { get; private set; }
    public IntPtr Pixels { get; private set; } // premultiplied BGRA, Width in a row
    public int Width { get; private set; }
    public int Height { get; private set; }

    public Bitmap Picture
    {
        get
        {
            if (picture == null && Pixels != IntPtr.Zero)
                picture = new Bitmap(Width, Height, Width * 4, PixelFormat.Format32bppPArgb, Pixels);
            return picture;
        }
    }

    public Graphics Painter
    {
        get
        {
            if (painter == null && Pixels != IntPtr.Zero)
            {
                painter = Graphics.FromImage(Picture);
                painter.SmoothingMode = SmoothingMode.AntiAlias;
                painter.InterpolationMode = InterpolationMode.HighQualityBilinear;
                painter.PixelOffsetMode = PixelOffsetMode.HighQuality;
            }
            return painter;
        }
    }

    public bool Fits(int width, int height) { return Dc != IntPtr.Zero && Width == width && Height == height; }

    // Keeps the surface when it already has that size.
    public bool Ensure(int width, int height) { return Fits(width, height) || Allocate(width, height); }

    // Starts over with an empty surface. False when Windows has no memory for it.
    public bool Allocate(int width, int height)
    {
        Release();
        if (width <= 0 || height <= 0) return false;
        IntPtr dc = Native.CreateCompatibleDC(IntPtr.Zero);
        if (dc == IntPtr.Zero) return false;
        var header = new Native.Header { size = 40, width = width, height = -height, planes = 1, depth = 32 };
        IntPtr pixels;
        dib = Native.CreateDIBSection(dc, ref header, 0, out pixels, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero)
        {
            Native.DeleteDC(dc);
            return false;
        }
        previous = Native.SelectObject(dc, dib);
        Dc = dc; Pixels = pixels; Width = width; Height = height;
        return true;
    }

    public void Release()
    {
        if (painter != null) { painter.Dispose(); painter = null; }
        if (picture != null) { picture.Dispose(); picture = null; }
        if (Dc == IntPtr.Zero) return;
        Native.SelectObject(Dc, previous);
        Native.DeleteObject(dib);
        Native.DeleteDC(Dc);
        Dc = Pixels = dib = previous = IntPtr.Zero;
        Width = Height = 0;
    }

    public void Clear() { Clear(new Rectangle(0, 0, Width, Height)); }

    public unsafe void Clear(Rectangle area)
    {
        area.Intersect(new Rectangle(0, 0, Width, Height));
        if (area.Width <= 0 || area.Height <= 0) return;
        // Whole rows lie behind one another and go in one run.
        bool whole = area.Width == Width;
        int runs = whole ? 1 : area.Height, length = whole ? Width * area.Height : area.Width;
        for (int run = 0; run < runs; run++)
        {
            int* p = (int*)Pixels + (area.Top + run) * Width + area.Left;
            int n = length;
            for (; n >= 16; n -= 16, p += 16)
            {
                long* q = (long*)p;
                q[0] = 0; q[1] = 0; q[2] = 0; q[3] = 0;
                q[4] = 0; q[5] = 0; q[6] = 0; q[7] = 0;
            }
            while (n-- > 0) *p++ = 0;
        }
    }

    public bool Present(IntPtr window, Point origin, byte opacity)
    {
        var size = new Size(Width, Height);
        var source = Point.Empty;
        var blend = new Native.Blend { opacity = opacity, alpha = 1 };
        return Native.UpdateLayeredWindow(window, IntPtr.Zero, ref origin, ref size, Dc, ref source, 0, ref blend, 2);
    }

    public void Dispose() { Release(); }
}

// A click-through window without a frame that shows a LayeredSurface.
internal abstract class LayeredOverlay : NativeWindow, IDisposable
{
    protected readonly LayeredSurface surface = new LayeredSurface();
    protected bool visible;

    protected void EnsureWindow(string caption)
    {
        if (Handle != IntPtr.Zero) return;
        visible = false;
        CreateHandle(new CreateParams
        {
            Caption = caption,
            Style = unchecked((int)0x80000000),                     // WS_POPUP
            ExStyle = 0x80000 | 0x20 | 0x8 | 0x80 | 0x08000000      // LAYERED, TRANSPARENT, TOPMOST, TOOLWINDOW, NOACTIVATE
        });
        DesktopSense.HardenLayeredHwnd(Handle);
    }

    // Windows took the window away.
    protected virtual void OnWindowLost()
    {
        visible = false;
        surface.Release();
    }

    // The display or its composition changed.
    protected virtual void OnDisplayReset() { }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0082) OnWindowLost(); // WM_NCDESTROY
        if (DesktopSense.HandleLayeredWndProc(ref m, Handle, true, OnDisplayReset)) return;
        base.WndProc(ref m);
    }

    protected void HideWindow()
    {
        if (!visible || Handle == IntPtr.Zero) return;
        Native.ShowWindow(Handle, 0);
        visible = false;
    }

    // A picture that Windows refuses takes the window off the screen, so that no stale one stays behind.
    protected bool Present(Point origin, byte opacity = 255)
    {
        if (!surface.Present(Handle, origin, opacity)) { HideWindow(); return false; }
        if (!visible) { Native.ShowWindow(Handle, 8); visible = true; } // SW_SHOWNA
        return true;
    }

    public virtual void Dispose()
    {
        HideWindow();
        surface.Release();
        if (Handle != IntPtr.Zero) DestroyHandle();
    }
}

// An overlay that goes with the pet: it can be kept out of screen captures and has a place in the stack of overlays.
internal abstract class PetLayerOverlay : LayeredOverlay
{
    Point lastOrigin;
    byte lastOpacity;
    bool captureApplied, captureHidden, justShown;
    int smallFrames;

    public bool Active { get { return visible; } }

    public void CoverIn(SpaceGuard guard) { if (visible) guard.Cover(Handle, surface.Dc, lastOrigin); }

    public bool ConsumeJustShown()
    {
        bool shown = justShown;
        justShown = false;
        return shown;
    }

    public virtual void HideOverlay() { HideWindow(); }

    protected override void OnWindowLost()
    {
        base.OnWindowLost();
        captureApplied = false;
    }

    protected bool CaptureIs(bool hidden) { return captureApplied && captureHidden == hidden; }

    public void SetCaptureHide(bool hide)
    {
        captureHidden = hide;
        captureApplied = visible && Handle != IntPtr.Zero;
        if (captureApplied && Native.SetWindowDisplayAffinity(Handle, hide ? 0x11u : 0x00u) &&
            surface.Dc != IntPtr.Zero && !surface.Present(Handle, lastOrigin, lastOpacity))
            HideWindow();
    }

    // front is the window to come up right behind, if any.
    protected void Present(Point origin, byte opacity, bool hideFromCapture, IntPtr front)
    {
        bool first = !visible;
        if (!Present(origin, opacity)) return;
        lastOrigin = origin;
        lastOpacity = opacity;
        if (first)
        {
            justShown = true;
            RaiseBehind(front);
        }
        if (!CaptureIs(hideFromCapture)) SetCaptureHide(hideFromCapture);
    }

    // 0x041B: no size, move, redraw, activation or WM_WINDOWPOSCHANGING, so raising never steals focus or flickers.
    public void Raise()
    {
        if (visible && Handle != IntPtr.Zero)
            Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x041B);
    }

    public void RaiseBehind(IntPtr window)
    {
        if (!visible || Handle == IntPtr.Zero || window == IntPtr.Zero) return;
        if (!DesktopSense.IsWindowTopMost(Handle)) Raise();
        Native.SetWindowPos(Handle, window, 0, 0, 0, 0, 0x041B);
    }

    // Sizes go in steps of 64 px and shrink only after 120 smaller frames, so that motion does not reallocate the surface.
    protected Size SteadySize(float width, float height, int limit)
    {
        int w = Math.Min(limit, (Math.Max(64, (int)Math.Ceiling(width)) + 63) / 64 * 64);
        int h = Math.Min(limit, (Math.Max(64, (int)Math.Ceiling(height)) + 63) / 64 * 64);
        if (w <= surface.Width && h <= surface.Height)
        {
            bool muchSmaller = w < surface.Width - 64 || h < surface.Height - 64;
            if (!muchSmaller || ++smallFrames < 120)
            {
                if (!muchSmaller) smallFrames = 0;
                return new Size(surface.Width, surface.Height);
            }
        }
        smallFrames = 0;
        return new Size(w, h);
    }
}
