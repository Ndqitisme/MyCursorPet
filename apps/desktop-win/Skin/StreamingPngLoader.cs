using System.Buffers.Binary;
using System.IO.Compression;
using MyCursorPet.Native;

namespace MyCursorPet.Skin;

/// <summary>
/// Streaming row-by-row PNG decoder &amp; box-filter downscaler directly into a zero-copy `PArgbImage`.
/// Eliminates massive 50+ MB temporary RAM spikes and avoids loading WIC (`WindowsCodecs.dll`).
/// </summary>
internal static class StreamingPngLoader
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private const int MaxSidePx = 8192;

    public static (PArgbImage Image, double Scale) LoadPremultiplied(string filePath, long maxPixels)
    {
        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

        if (TryLoadStreamingDownscaled(fs, maxPixels, out var streamedImg, out double streamedScale) && streamedImg is not null)
        {
            return (streamedImg, streamedScale);
        }

        // Fallback for interlaced/palette PNGs or non-PNG images via native GDI+ Flat API
        return LoadViaGdiPlusFallback(filePath, maxPixels);
    }

    private static bool TryLoadStreamingDownscaled(FileStream fs, long maxPixels, out PArgbImage? result, out double actualScale)
    {
        result = null;
        actualScale = 1.0;

        Span<byte> sig = stackalloc byte[8];
        if (fs.Read(sig) != 8 || !sig.SequenceEqual(PngSignature))
            return false;

        Span<byte> hdr = stackalloc byte[8];
        if (fs.Read(hdr) != 8) return false;
        int ihdrLen = BinaryPrimitives.ReadInt32BigEndian(hdr[..4]);
        if (ihdrLen != 13 || hdr[4] != 'I' || hdr[5] != 'H' || hdr[6] != 'D' || hdr[7] != 'R')
            return false;

        Span<byte> ihdr = stackalloc byte[13];
        if (fs.Read(ihdr) != 13) return false;
        fs.Seek(4, SeekOrigin.Current); // CRC

        int srcW = BinaryPrimitives.ReadInt32BigEndian(ihdr[0..4]);
        int srcH = BinaryPrimitives.ReadInt32BigEndian(ihdr[4..8]);
        byte bitDepth = ihdr[8];
        byte colorType = ihdr[9];
        byte compression = ihdr[10];
        byte filterMethod = ihdr[11];
        byte interlace = ihdr[12];

        // Stream ALL 8-bit non-interlaced RGB(2) or RGBA(6) PNGs directly without loading WIC
        if (srcW <= 0 || srcH <= 0 || bitDepth != 8 || (colorType != 6 && colorType != 2) ||
            compression != 0 || filterMethod != 0 || interlace != 0)
            return false;

        if (srcW > MaxSidePx || srcH > MaxSidePx)
            throw new InvalidDataException($"Image {srcW}x{srcH} exceeds the {MaxSidePx} px side limit.");

        long srcPixels = (long)srcW * srcH;
        double scale = srcPixels > maxPixels
            ? Math.Sqrt((double)maxPixels / srcPixels)
            : 1.0;

        int dstW = Math.Max(1, (int)Math.Round(srcW * scale));
        int dstH = Math.Max(1, (int)Math.Round(srcH * scale));
        actualScale = (double)dstW / srcW;

        int bpp = colorType == 6 ? 4 : 3;
        int rowBytes = srcW * bpp;

        byte[] prevRow = new byte[rowBytes];
        byte[] currRow = new byte[rowBytes];
        ulong[] accB = new ulong[dstW];
        ulong[] accG = new ulong[dstW];
        ulong[] accR = new ulong[dstW];
        ulong[] accA = new ulong[dstW];
        uint[] accCount = new uint[dstW];

        int[] xMap = new int[srcW];
        for (int sx = 0; sx < srcW; sx++)
            xMap[sx] = Math.Min(dstW - 1, (int)((long)sx * dstW / srcW));

        byte[] dstPixels = new byte[dstW * dstH * 4];
        int dstStride = dstW * 4;

        try
        {
            using var idatStream = new PngIdatStream(fs);
            using var zlib = new ZLibStream(idatStream, CompressionMode.Decompress, leaveOpen: true);

            int currentDy = 0;

            void FlushDestRow(int dy)
            {
                if (dy < 0 || dy >= dstH) return;
                int rowOff = dy * dstStride;
                for (int dx = 0; dx < dstW; dx++)
                {
                    uint cnt = accCount[dx];
                    int pxOff = rowOff + dx * 4;
                    if (cnt == 0)
                    {
                        dstPixels[pxOff] = 0;
                        dstPixels[pxOff + 1] = 0;
                        dstPixels[pxOff + 2] = 0;
                        dstPixels[pxOff + 3] = 0;
                    }
                    else
                    {
                        byte b = (byte)Math.Min(255UL, (accB[dx] + (cnt >> 1)) / cnt);
                        byte g = (byte)Math.Min(255UL, (accG[dx] + (cnt >> 1)) / cnt);
                        byte r = (byte)Math.Min(255UL, (accR[dx] + (cnt >> 1)) / cnt);
                        byte a = (byte)Math.Min(255UL, (accA[dx] + (cnt >> 1)) / cnt);
                        if (b > a) b = a;
                        if (g > a) g = a;
                        if (r > a) r = a;
                        dstPixels[pxOff] = b;
                        dstPixels[pxOff + 1] = g;
                        dstPixels[pxOff + 2] = r;
                        dstPixels[pxOff + 3] = a;
                    }

                    accB[dx] = 0;
                    accG[dx] = 0;
                    accR[dx] = 0;
                    accA[dx] = 0;
                    accCount[dx] = 0;
                }
            }

            Span<byte> filterByteBuf = stackalloc byte[1];

            for (int sy = 0; sy < srcH; sy++)
            {
                if (!ReadExact(zlib, filterByteBuf))
                    throw new EndOfStreamException("Truncated PNG scanline filter byte.");
                byte filterType = filterByteBuf[0];

                if (!ReadExact(zlib, currRow))
                    throw new EndOfStreamException("Truncated PNG scanline pixel data.");

                UnfilterScanline(filterType, currRow, prevRow, bpp);

                int dy = Math.Min(dstH - 1, (int)((long)sy * dstH / srcH));
                if (dy != currentDy)
                {
                    FlushDestRow(currentDy);
                    currentDy = dy;
                }

                if (bpp == 4)
                {
                    for (int sx = 0; sx < srcW; sx++)
                    {
                        int off = sx * 4;
                        byte r = currRow[off];
                        byte g = currRow[off + 1];
                        byte b = currRow[off + 2];
                        byte a = currRow[off + 3];
                        int dx = xMap[sx];

                        if (a == 255)
                        {
                            accB[dx] += b;
                            accG[dx] += g;
                            accR[dx] += r;
                            accA[dx] += 255;
                        }
                        else if (a > 0)
                        {
                            accB[dx] += (ulong)((b * a + 127) / 255);
                            accG[dx] += (ulong)((g * a + 127) / 255);
                            accR[dx] += (ulong)((r * a + 127) / 255);
                            accA[dx] += a;
                        }
                        accCount[dx]++;
                    }
                }
                else
                {
                    for (int sx = 0; sx < srcW; sx++)
                    {
                        int off = sx * 3;
                        int dx = xMap[sx];
                        accR[dx] += currRow[off];
                        accG[dx] += currRow[off + 1];
                        accB[dx] += currRow[off + 2];
                        accA[dx] += 255;
                        accCount[dx]++;
                    }
                }

                (prevRow, currRow) = (currRow, prevRow);
            }

            FlushDestRow(currentDy);

            result = new PArgbImage(dstW, dstH, dstPixels);
            return true;
        }
        catch (Exception ex) when (ex is EndOfStreamException or InvalidDataException)
        {
            // This format is fully supported here, so the file is damaged: GDI+ would return a half-empty picture.
            throw new InvalidDataException("Damaged PNG: " + ex.Message, ex);
        }
    }

    private static (PArgbImage Image, double Scale) LoadViaGdiPlusFallback(string filePath, long maxPixels)
    {
        GdiPlusFlat.EnsureInitialized();
        if (GdiPlusFlat.GdipCreateBitmapFromFile(filePath, out IntPtr rawBmp) != 0 || rawBmp == IntPtr.Zero)
            throw new InvalidDataException($"Failed to decode image: {filePath}");

        try
        {
            GdiPlusFlat.GdipGetImageWidth(rawBmp, out uint w);
            GdiPlusFlat.GdipGetImageHeight(rawBmp, out uint h);
            long pixels = (long)w * h;
            double scale = (pixels > maxPixels && pixels > 0) ? Math.Sqrt((double)maxPixels / pixels) : 1.0;
            int dstW = Math.Max(1, (int)Math.Round(w * scale));
            int dstH = Math.Max(1, (int)Math.Round(h * scale));

            var img = new PArgbImage(dstW, dstH, new byte[dstW * dstH * 4]);
            if (GdiPlusFlat.GdipGetImageGraphicsContext(img.NativeBitmap, out IntPtr gp) == 0 && gp != IntPtr.Zero)
            {
                try
                {
                    GdiPlusFlat.GdipSetCompositingMode(gp, GdiPlusFlat.CompositingModeSourceCopy);
                    GdiPlusFlat.GdipSetInterpolationMode(gp, GdiPlusFlat.InterpolationModeHighQualityBicubic);
                    GdiPlusFlat.GdipDrawImageRect(gp, rawBmp, 0, 0, dstW, dstH);
                    GdiPlusFlat.GdipFlush(gp, GdiPlusFlat.FlushIntentionSync);
                }
                finally
                {
                    GdiPlusFlat.GdipDeleteGraphics(gp);
                }
            }
            return (img, (double)dstW / Math.Max(1u, w));
        }
        finally
        {
            GdiPlusFlat.GdipDisposeImage(rawBmp);
        }
    }

    private static void UnfilterScanline(byte filterType, byte[] curr, byte[] prev, int bpp)
    {
        int len = curr.Length;
        switch (filterType)
        {
            case 0: break;
            case 1:
                for (int i = bpp; i < len; i++)
                    curr[i] = (byte)(curr[i] + curr[i - bpp]);
                break;
            case 2:
                for (int i = 0; i < len; i++)
                    curr[i] = (byte)(curr[i] + prev[i]);
                break;
            case 3:
                for (int i = 0; i < bpp; i++)
                    curr[i] = (byte)(curr[i] + (prev[i] >> 1));
                for (int i = bpp; i < len; i++)
                    curr[i] = (byte)(curr[i] + ((curr[i - bpp] + prev[i]) >> 1));
                break;
            case 4:
                for (int i = 0; i < bpp; i++)
                    curr[i] = (byte)(curr[i] + prev[i]);
                for (int i = bpp; i < len; i++)
                {
                    int a = curr[i - bpp];
                    int b = prev[i];
                    int c = prev[i - bpp];
                    int p = a + b - c;
                    int pa = Math.Abs(p - a);
                    int pb = Math.Abs(p - b);
                    int pc = Math.Abs(p - c);
                    int pr = (pa <= pb && pa <= pc) ? a : (pb <= pc ? b : c);
                    curr[i] = (byte)(curr[i] + pr);
                }
                break;
            default:
                throw new InvalidDataException($"Unsupported PNG filter type {filterType}");
        }
    }

    private static bool ReadExact(Stream stream, Span<byte> buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = stream.Read(buffer[total..]);
            if (n <= 0) return false;
            total += n;
        }
        return true;
    }

    private sealed class PngIdatStream : Stream
    {
        private readonly Stream _inner;
        private int _chunkRemaining;
        private bool _eof;

        public PngIdatStream(Stream inner) => _inner = inner;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            int totalRead = 0;
            while (totalRead < buffer.Length && !_eof)
            {
                if (_chunkRemaining == 0)
                {
                    if (!AdvanceToNextIdat())
                    {
                        _eof = true;
                        break;
                    }
                }

                int toRead = Math.Min(buffer.Length - totalRead, _chunkRemaining);
                int n = _inner.Read(buffer.Slice(totalRead, toRead));
                if (n <= 0)
                {
                    _eof = true;
                    break;
                }

                totalRead += n;
                _chunkRemaining -= n;

                if (_chunkRemaining == 0)
                    _inner.Seek(4, SeekOrigin.Current);
            }
            return totalRead;
        }

        private bool AdvanceToNextIdat()
        {
            Span<byte> hdr = stackalloc byte[8];
            while (true)
            {
                if (_inner.Read(hdr) != 8) return false;
                int len = BinaryPrimitives.ReadInt32BigEndian(hdr[..4]);
                if (len < 0) return false;

                if (hdr[4] == 'I' && hdr[5] == 'D' && hdr[6] == 'A' && hdr[7] == 'T')
                {
                    if (len == 0)
                    {
                        _inner.Seek(4, SeekOrigin.Current);
                        continue;
                    }
                    _chunkRemaining = len;
                    return true;
                }

                if (hdr[4] == 'I' && hdr[5] == 'E' && hdr[6] == 'N' && hdr[7] == 'D')
                    return false;

                _inner.Seek((long)len + 4, SeekOrigin.Current);
            }
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
