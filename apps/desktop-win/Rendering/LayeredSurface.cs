using System.Runtime.InteropServices;
using MyCursorPet.Native;

namespace MyCursorPet.Rendering;

/// <summary>
/// Single reusable 32-bit premultiplied ARGB DIBSection with a GDI+ graphics on it, committed atomically to a
/// layered window via `UpdateLayeredWindow`. Owned by one thread.
/// </summary>
internal sealed class LayeredSurface : IDisposable
{
    private IntPtr _memDc;
    private IntPtr _hBitmap;
    private IntPtr _oldBitmap;
    private IntPtr _gpDibBitmap;

    public IntPtr Bits { get; private set; }
    public IntPtr Graphics { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }

    /// <summary>False when Windows refuses the bitmap; there is nothing to draw on then.</summary>
    public bool EnsureSize(int width, int height)
    {
        if (Width == width && Height == height && Graphics != IntPtr.Zero)
            return true;

        Dispose();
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
                    biWidth = width,
                    biHeight = -height, // Negative = top-down 32-bit DIB
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = Win32Interop.BI_RGB
                }
            };

            _hBitmap = Win32Interop.CreateDIBSection(_memDc, ref bmi, Win32Interop.DIB_RGB_COLORS, out IntPtr bits, IntPtr.Zero, 0);
            Bits = bits;
            if (_hBitmap == IntPtr.Zero || bits == IntPtr.Zero)
            {
                Dispose();
                return false;
            }

            _oldBitmap = Win32Interop.SelectObject(_memDc, _hBitmap);
            IntPtr graphics = IntPtr.Zero;
            if (GdiPlusFlat.GdipCreateBitmapFromScan0(width, height, width * 4, GdiPlusFlat.PixelFormat32bppPARGB, bits, out _gpDibBitmap) != 0 ||
                GdiPlusFlat.GdipGetImageGraphicsContext(_gpDibBitmap, out graphics) != 0)
            {
                Dispose();
                return false;
            }

            Graphics = graphics;
            Width = width;
            Height = height;
            return true;
        }
        finally
        {
            if (screenDc != IntPtr.Zero)
                Win32Interop.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    /// <summary>Show the bitmap with its top left corner here (negative multi-monitor coordinates included).</summary>
    public void Commit(IntPtr hwnd, double x, double y, double alpha)
    {
        var vs = Win32Interop.GetVirtualScreenBounds();
        var dstPt = new Win32Interop.POINT
        {
            X = Math.Clamp((int)Math.Round(x), vs.X - Width, vs.X + vs.Width),
            Y = Math.Clamp((int)Math.Round(y), vs.Y - Height, vs.Y + vs.Height)
        };
        var size = new Win32Interop.SIZE { CX = Width, CY = Height };
        var srcPt = new Win32Interop.POINT { X = 0, Y = 0 };
        var blend = new Win32Interop.BLENDFUNCTION
        {
            BlendOp = Win32Interop.AC_SRC_OVER,
            BlendFlags = 0,
            SourceConstantAlpha = (byte)Math.Clamp((int)Math.Round(255.0 * alpha), 0, 255),
            AlphaFormat = Win32Interop.AC_SRC_ALPHA
        };

        IntPtr screenDc = Win32Interop.GetDC(IntPtr.Zero);
        try
        {
            Win32Interop.UpdateLayeredWindow(
                hwnd,
                screenDc,
                ref dstPt,
                ref size,
                _memDc,
                ref srcPt,
                0,
                ref blend,
                Win32Interop.ULW_ALPHA);
        }
        finally
        {
            if (screenDc != IntPtr.Zero)
                Win32Interop.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    public void Dispose()
    {
        if (Graphics != IntPtr.Zero)
        {
            GdiPlusFlat.GdipDeleteGraphics(Graphics);
            Graphics = IntPtr.Zero;
        }
        if (_gpDibBitmap != IntPtr.Zero)
        {
            GdiPlusFlat.GdipDisposeImage(_gpDibBitmap);
            _gpDibBitmap = IntPtr.Zero;
        }

        if (_memDc != IntPtr.Zero)
        {
            if (_oldBitmap != IntPtr.Zero)
            {
                Win32Interop.SelectObject(_memDc, _oldBitmap);
                _oldBitmap = IntPtr.Zero;
            }
            if (_hBitmap != IntPtr.Zero)
            {
                Win32Interop.DeleteObject(_hBitmap);
                _hBitmap = IntPtr.Zero;
            }
            Win32Interop.DeleteDC(_memDc);
            _memDc = IntPtr.Zero;
        }

        Bits = IntPtr.Zero;
        Width = 0;
        Height = 0;
    }
}
