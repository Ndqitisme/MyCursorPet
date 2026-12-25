using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace MyCursorPet.Native;

/// <summary>
/// Pure native Windows GDI+ Flat API (`gdiplus.dll`) bindings with zero `System.Drawing.Common`
/// or `WindowsForms` framework overhead (~16 MB lower WorkingSet64!).
/// </summary>
internal static unsafe class GdiPlusFlat
{
    public const int PixelFormat32bppARGB = 0x0026200A;
    public const int PixelFormat32bppPARGB = 0x000E200B;

    public const int UnitPixel = 2;
    public const int MatrixOrderPrepend = 0;

    public const int CompositingModeSourceOver = 0;
    public const int CompositingModeSourceCopy = 1;
    public const int CompositingQualityHighQuality = 2;
    public const int InterpolationModeHighQualityBicubic = 7;
    public const int SmoothingModeAntiAlias = 4;
    public const int PixelOffsetModeHighQuality = 2;
    public const int TextRenderingHintAntiAlias = 4; // NEVER ClearType on premultiplied layered windows!

    public const int FontStyleRegular = 0;
    public const int FontStyleBold = 1;
    public const int StringAlignmentNear = 0;
    public const int StringAlignmentCenter = 1;
    public const int StringTrimmingEllipsisCharacter = 3;

    public const int LineJoinRound = 2;
    public const int LineCapRound = 2;
    public const int FillModeAlternate = 0;
    public const int FlushIntentionSync = 1;

    private static readonly object InitLock = new();
    private static IntPtr _token;
    private static bool _initialized;

    public static void EnsureInitialized()
    {
        if (_initialized) return;
        lock (InitLock)
        {
            if (_initialized) return;
            var input = new GdiplusStartupInput { GdiplusVersion = 1 };
            if (GdiplusStartup(out _token, ref input, IntPtr.Zero) == 0)
                _initialized = true;
        }
    }

    public static uint Argb(int a, int r, int g, int b) =>
        ((uint)(a & 0xFF) << 24) | ((uint)(r & 0xFF) << 16) | ((uint)(g & 0xFF) << 8) | (uint)(b & 0xFF);

    [StructLayout(LayoutKind.Sequential)]
    public struct GdiplusStartupInput
    {
        public uint GdiplusVersion;
        public IntPtr DebugEventCallback;
        public int SuppressBackgroundThread;
        public int SuppressExternalCodecs;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RectF
    {
        public float X;
        public float Y;
        public float Width;
        public float Height;

        public RectF(float x, float y, float w, float h)
        {
            X = x;
            Y = y;
            Width = w;
            Height = h;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PointF
    {
        public float X;
        public float Y;

        public PointF(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    [DllImport("gdiplus.dll")]
    public static extern int GdiplusStartup(out IntPtr token, ref GdiplusStartupInput input, IntPtr output);

    [DllImport("gdiplus.dll")]
    public static extern void GdiplusShutdown(IntPtr token);

    // Bitmap & Image
    [DllImport("gdiplus.dll")]
    public static extern int GdipCreateBitmapFromScan0(int width, int height, int stride, int format, IntPtr scan0, out IntPtr bitmap);

    [DllImport("gdiplus.dll", CharSet = CharSet.Unicode)]
    public static extern int GdipCreateBitmapFromFile(string filename, out IntPtr bitmap);

    [DllImport("gdiplus.dll")]
    public static extern int GdipGetImageWidth(IntPtr image, out uint width);

    [DllImport("gdiplus.dll")]
    public static extern int GdipGetImageHeight(IntPtr image, out uint height);

    [DllImport("gdiplus.dll")]
    public static extern int GdipDisposeImage(IntPtr image);

    // Graphics lifecycle & quality
    [DllImport("gdiplus.dll")]
    public static extern int GdipGetImageGraphicsContext(IntPtr image, out IntPtr graphics);

    [DllImport("gdiplus.dll")]
    public static extern int GdipDeleteGraphics(IntPtr graphics);

    [DllImport("gdiplus.dll")]
    public static extern int GdipFlush(IntPtr graphics, int intention);

    [DllImport("gdiplus.dll")]
    public static extern int GdipGraphicsClear(IntPtr graphics, uint color);

    [DllImport("gdiplus.dll")]
    public static extern int GdipSetCompositingMode(IntPtr graphics, int compositingMode);

    [DllImport("gdiplus.dll")]
    public static extern int GdipSetCompositingQuality(IntPtr graphics, int compositingQuality);

    [DllImport("gdiplus.dll")]
    public static extern int GdipSetInterpolationMode(IntPtr graphics, int interpolationMode);

    [DllImport("gdiplus.dll")]
    public static extern int GdipSetSmoothingMode(IntPtr graphics, int smoothingMode);

    [DllImport("gdiplus.dll")]
    public static extern int GdipSetPixelOffsetMode(IntPtr graphics, int pixelOffsetMode);

    [DllImport("gdiplus.dll")]
    public static extern int GdipSetTextRenderingHint(IntPtr graphics, int mode);

    // State & Transforms
    [DllImport("gdiplus.dll")]
    public static extern int GdipSaveGraphics(IntPtr graphics, out uint state);

    [DllImport("gdiplus.dll")]
    public static extern int GdipRestoreGraphics(IntPtr graphics, uint state);

    [DllImport("gdiplus.dll")]
    public static extern int GdipTranslateWorldTransform(IntPtr graphics, float dx, float dy, int order);

    [DllImport("gdiplus.dll")]
    public static extern int GdipRotateWorldTransform(IntPtr graphics, float angle, int order);

    [DllImport("gdiplus.dll")]
    public static extern int GdipScaleWorldTransform(IntPtr graphics, float sx, float sy, int order);

    // Image blitting
    [DllImport("gdiplus.dll")]
    public static extern int GdipDrawImageRect(IntPtr graphics, IntPtr image, float x, float y, float width, float height);

    [DllImport("gdiplus.dll")]
    public static extern int GdipDrawImageRectRect(
        IntPtr graphics,
        IntPtr image,
        float dstx, float dsty, float dstwidth, float dstheight,
        float srcx, float srcy, float srcwidth, float srcheight,
        int srcUnit,
        IntPtr imageAttributes,
        IntPtr callback,
        IntPtr callbackData);

    // Brushes & Pens
    [DllImport("gdiplus.dll")]
    public static extern int GdipCreateSolidFill(uint color, out IntPtr brush);

    [DllImport("gdiplus.dll")]
    public static extern int GdipDeleteBrush(IntPtr brush);

    [DllImport("gdiplus.dll")]
    public static extern int GdipCreatePen1(uint color, float width, int unit, out IntPtr pen);

    [DllImport("gdiplus.dll")]
    public static extern int GdipSetPenLineJoin(IntPtr pen, int lineJoin);

    [DllImport("gdiplus.dll")]
    public static extern int GdipSetPenStartCap(IntPtr pen, int startCap);

    [DllImport("gdiplus.dll")]
    public static extern int GdipSetPenEndCap(IntPtr pen, int endCap);

    [DllImport("gdiplus.dll")]
    public static extern int GdipDeletePen(IntPtr pen);

    // Shapes
    [DllImport("gdiplus.dll")]
    public static extern int GdipFillEllipse(IntPtr graphics, IntPtr brush, float x, float y, float width, float height);

    [DllImport("gdiplus.dll")]
    public static extern int GdipDrawEllipse(IntPtr graphics, IntPtr pen, float x, float y, float width, float height);

    [DllImport("gdiplus.dll")]
    public static extern int GdipDrawLine(IntPtr graphics, IntPtr pen, float x1, float y1, float x2, float y2);

    [DllImport("gdiplus.dll")]
    public static extern int GdipFillPolygon(IntPtr graphics, IntPtr brush, PointF* points, int count, int fillMode);

    [DllImport("gdiplus.dll")]
    public static extern int GdipDrawPolygon(IntPtr graphics, IntPtr pen, PointF* points, int count);

    // Paths
    [DllImport("gdiplus.dll")]
    public static extern int GdipCreatePath(int brushMode, out IntPtr path);

    [DllImport("gdiplus.dll")]
    public static extern int GdipDeletePath(IntPtr path);

    [DllImport("gdiplus.dll")]
    public static extern int GdipAddPathArc(IntPtr path, float x, float y, float width, float height, float startAngle, float sweepAngle);

    [DllImport("gdiplus.dll")]
    public static extern int GdipAddPathBezier(IntPtr path, float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4);

    [DllImport("gdiplus.dll")]
    public static extern int GdipClosePathFigure(IntPtr path);

    [DllImport("gdiplus.dll")]
    public static extern int GdipFillPath(IntPtr graphics, IntPtr brush, IntPtr path);

    [DllImport("gdiplus.dll")]
    public static extern int GdipDrawPath(IntPtr graphics, IntPtr pen, IntPtr path);

    // Text
    [DllImport("gdiplus.dll", CharSet = CharSet.Unicode)]
    public static extern int GdipCreateFontFamilyFromName(string name, IntPtr fontCollection, out IntPtr fontFamily);

    [DllImport("gdiplus.dll")]
    public static extern int GdipDeleteFontFamily(IntPtr fontFamily);

    [DllImport("gdiplus.dll")]
    public static extern int GdipCreateFont(IntPtr fontFamily, float emSize, int style, int unit, out IntPtr font);

    [DllImport("gdiplus.dll")]
    public static extern int GdipDeleteFont(IntPtr font);

    [DllImport("gdiplus.dll")]
    public static extern int GdipCreateStringFormat(int formatAttributes, ushort language, out IntPtr format);

    [DllImport("gdiplus.dll")]
    public static extern int GdipSetStringFormatAlign(IntPtr format, int align);

    [DllImport("gdiplus.dll")]
    public static extern int GdipSetStringFormatLineAlign(IntPtr format, int align);

    [DllImport("gdiplus.dll")]
    public static extern int GdipSetStringFormatTrimming(IntPtr format, int trimming);

    [DllImport("gdiplus.dll")]
    public static extern int GdipDeleteStringFormat(IntPtr format);

    [DllImport("gdiplus.dll", CharSet = CharSet.Unicode)]
    public static extern int GdipMeasureString(
        IntPtr graphics,
        string text,
        int length,
        IntPtr font,
        ref RectF layoutRect,
        IntPtr stringFormat,
        out RectF boundingBox,
        out int codepointsFitted,
        out int linesFilled);

    [DllImport("gdiplus.dll", CharSet = CharSet.Unicode)]
    public static extern int GdipDrawString(
        IntPtr graphics,
        string text,
        int length,
        IntPtr font,
        ref RectF layoutRect,
        IntPtr stringFormat,
        IntPtr brush);

    /// <summary>
    /// Saves a premultiplied BGRA DIB buffer directly to a 32-bit RGBA PNG file
    /// using pure .NET ZLibStream (zero WIC/GDI+ encoder DLL load).
    /// </summary>
    public static void SavePremultipliedBgraToPng(IntPtr dibBits, int width, int height, string outputPath)
    {
        if (dibBits == IntPtr.Zero || width <= 0 || height <= 0) return;

        string? dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        using var ms = new MemoryStream();
        using (var zlib = new ZLibStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        {
            byte[] row = new byte[1 + width * 4];
            byte* src = (byte*)dibBits;
            for (int y = 0; y < height; y++)
            {
                row[0] = 0; // Filter None
                int srcRowOff = y * width * 4;
                for (int x = 0; x < width; x++)
                {
                    byte b = src[srcRowOff + x * 4 + 0];
                    byte g = src[srcRowOff + x * 4 + 1];
                    byte r = src[srcRowOff + x * 4 + 2];
                    byte a = src[srcRowOff + x * 4 + 3];
                    if (a > 0 && a < 255)
                    {
                        r = (byte)Math.Min(255, (r * 255 + (a >> 1)) / a);
                        g = (byte)Math.Min(255, (g * 255 + (a >> 1)) / a);
                        b = (byte)Math.Min(255, (b * 255 + (a >> 1)) / a);
                    }
                    int o = 1 + x * 4;
                    row[o + 0] = r;
                    row[o + 1] = g;
                    row[o + 2] = b;
                    row[o + 3] = a;
                }
                zlib.Write(row, 0, row.Length);
            }
        }

        byte[] idat = ms.ToArray();
        using var fs = File.Create(outputPath);
        fs.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr[0..4], width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr[4..8], height);
        ihdr[8] = 8;  // bit depth
        ihdr[9] = 6;  // RGBA
        ihdr[10] = 0;
        ihdr[11] = 0;
        ihdr[12] = 0;
        WritePngChunk(fs, "IHDR"u8, ihdr);
        WritePngChunk(fs, "IDAT"u8, idat);
        WritePngChunk(fs, "IEND"u8, ReadOnlySpan<byte>.Empty);
    }

    private static void WritePngChunk(Stream s, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> lenBuf = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(lenBuf, data.Length);
        s.Write(lenBuf);
        s.Write(type);
        if (!data.IsEmpty) s.Write(data);

        uint crc = 0xFFFFFFFFu;
        crc = UpdateCrc(crc, type);
        crc = UpdateCrc(crc, data);
        crc ^= 0xFFFFFFFFu;

        Span<byte> crcBuf = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBuf, crc);
        s.Write(crcBuf);
    }

    private static uint UpdateCrc(uint crc, ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? (0xEDB88320u ^ (crc >> 1)) : (crc >> 1);
        }
        return crc;
    }
}

/// <summary>
/// Zero-copy premultiplied 32-bit BGRA image backed by a single pinned byte array and wrapped
/// directly as a native GDI+ GpBitmap (`GdipCreateBitmapFromScan0`).
/// </summary>
public sealed class PArgbImage : IDisposable
{
    private GCHandle _pin;
    private byte[]? _pixels;
    private IntPtr _gpBitmap;
    private bool _disposed;

    public int Width { get; }
    public int Height { get; }
    public IntPtr NativeBitmap => _gpBitmap;

    public PArgbImage(int width, int height, byte[] pixels)
    {
        GdiPlusFlat.EnsureInitialized();
        Width = width;
        Height = height;
        _pixels = pixels;
        _pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        int status = GdiPlusFlat.GdipCreateBitmapFromScan0(
            width,
            height,
            width * 4,
            GdiPlusFlat.PixelFormat32bppPARGB,
            _pin.AddrOfPinnedObject(),
            out _gpBitmap);
        if (status != 0 || _gpBitmap == IntPtr.Zero)
        {
            _pin.Free();
            _pixels = null;
            throw new InvalidOperationException($"GdipCreateBitmapFromScan0 failed with status {status}");
        }
    }

    public PArgbImage Clone()
    {
        if (_disposed || _pixels is null) throw new ObjectDisposedException(nameof(PArgbImage));
        byte[] copy = new byte[_pixels.Length];
        Buffer.BlockCopy(_pixels, 0, copy, 0, _pixels.Length);
        return new PArgbImage(Width, Height, copy);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_gpBitmap != IntPtr.Zero)
        {
            GdiPlusFlat.GdipDisposeImage(_gpBitmap);
            _gpBitmap = IntPtr.Zero;
        }
        if (_pin.IsAllocated)
            _pin.Free();
        _pixels = null;
    }
}
