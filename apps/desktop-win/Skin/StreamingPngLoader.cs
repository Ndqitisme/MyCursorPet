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
        var (img, sx, _) = LoadPremultipliedXY(filePath, maxPixels);
        return (img, sx);
    }

    public static (PArgbImage Image, double Scale) LoadPremultiplied(Stream stream, long maxPixels)
    {
        var (img, sx, _) = LoadPremultipliedXY(stream, maxPixels);
        return (img, sx);
    }

    public static (PArgbImage Image, double ScaleX, double ScaleY) LoadPremultipliedXY(Stream stream, long maxPixels)
    {
        if (TryLoadStreamingDownscaled(stream, maxPixels, out var streamedImg, out double scaleX, out double scaleY) && streamedImg is not null)
            return (streamedImg, scaleX, scaleY);

        throw new InvalidDataException("Unsupported or damaged PNG stream.");
    }

    public static (PArgbImage Image, double ScaleX, double ScaleY) LoadPremultipliedXY(string filePath, long maxPixels)
    {
        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

        if (TryLoadStreamingDownscaled(fs, maxPixels, out var streamedImg, out double scaleX, out double scaleY) && streamedImg is not null)
        {
            return (streamedImg, scaleX, scaleY);
        }

        // Fallback for interlaced/palette PNGs or non-PNG images via native GDI+ Flat API
        return LoadViaGdiPlusFallback(filePath, maxPixels);
    }

    private static bool TryLoadStreamingDownscaled(Stream fs, long maxPixels, out PArgbImage? result, out double actualScaleX, out double actualScaleY)
    {
        result = null;
        actualScaleX = 1.0;
        actualScaleY = 1.0;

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
        actualScaleX = (double)dstW / srcW;
        actualScaleY = (double)dstH / srcH;

        int bpp = colorType == 6 ? 4 : 3;
        int rowBytes = srcW * bpp;

        byte[] prevRow = new byte[rowBytes];
        byte[] currRow = new byte[rowBytes];
        byte[] dstPixels = new byte[dstW * dstH * 4];
        int dstStride = dstW * 4;

        try
        {
            using var idatStream = new PngIdatStream(fs);
            using var zlib = new ZLibStream(idatStream, CompressionMode.Decompress, leaveOpen: true);

            Span<byte> filterByteBuf = stackalloc byte[1];

            // Fast-path 1:1 exact premultiplied copy (zero blur when atlas fits at native resolution)
            if (dstW == srcW && dstH == srcH)
            {
                for (int sy = 0; sy < srcH; sy++)
                {
                    if (!ReadExact(zlib, filterByteBuf))
                        throw new EndOfStreamException("Truncated PNG scanline filter byte.");
                    if (!ReadExact(zlib, currRow))
                        throw new EndOfStreamException("Truncated PNG scanline pixel data.");
                    UnfilterScanline(filterByteBuf[0], currRow, prevRow, bpp);

                    int rowOff = sy * dstStride;
                    if (bpp == 4)
                    {
                        for (int sx = 0; sx < srcW; sx++)
                        {
                            int off = sx * 4;
                            byte r = currRow[off];
                            byte g = currRow[off + 1];
                            byte b = currRow[off + 2];
                            byte a = currRow[off + 3];
                            int pxOff = rowOff + off;
                            if (a == 255)
                            {
                                dstPixels[pxOff] = b;
                                dstPixels[pxOff + 1] = g;
                                dstPixels[pxOff + 2] = r;
                                dstPixels[pxOff + 3] = 255;
                            }
                            else if (a > 0)
                            {
                                dstPixels[pxOff] = (byte)((b * a + 127) / 255);
                                dstPixels[pxOff + 1] = (byte)((g * a + 127) / 255);
                                dstPixels[pxOff + 2] = (byte)((r * a + 127) / 255);
                                dstPixels[pxOff + 3] = a;
                            }
                        }
                    }
                    else
                    {
                        for (int sx = 0; sx < srcW; sx++)
                        {
                            int off = sx * 3;
                            int pxOff = rowOff + sx * 4;
                            dstPixels[pxOff] = currRow[off + 2];
                            dstPixels[pxOff + 1] = currRow[off + 1];
                            dstPixels[pxOff + 2] = currRow[off];
                            dstPixels[pxOff + 3] = 255;
                        }
                    }
                    (prevRow, currRow) = (currRow, prevRow);
                }

                result = new PArgbImage(dstW, dstH, dstPixels);
                return true;
            }

            // Exact fractional area-weighted box resampling (equivalent to cv2.INTER_AREA):
            // eliminates phase jitter and uneven 2/3-pixel banding at non-integer ratios like 256 -> 96.
            double scaleX = (double)dstW / srcW;
            double scaleY = (double)dstH / srcH;

            int[] xIdx0 = new int[srcW];
            float[] xW0 = new float[srcW];
            float[] xW1 = new float[srcW];
            for (int sx = 0; sx < srcW; sx++)
            {
                double u0 = sx * scaleX;
                double u1 = (sx + 1) * scaleX;
                int d0 = Math.Min(dstW - 1, (int)u0);
                int d1 = Math.Min(dstW - 1, (int)u1);
                xIdx0[sx] = d0;
                if (d0 == d1)
                {
                    xW0[sx] = (float)(u1 - u0);
                    xW1[sx] = 0f;
                }
                else
                {
                    xW0[sx] = (float)(d0 + 1 - u0);
                    xW1[sx] = (float)(u1 - (d0 + 1));
                }
            }

            // Two rolling destination rows (current + next) handle fractional row boundaries cleanly.
            float[] curB = new float[dstW], curG = new float[dstW], curR = new float[dstW], curA = new float[dstW], curW = new float[dstW];
            float[] nxtB = new float[dstW], nxtG = new float[dstW], nxtR = new float[dstW], nxtA = new float[dstW], nxtW = new float[dstW];
            int currentDy = 0;

            void FlushDestRow(int dy, float[] aB, float[] aG, float[] aR, float[] aA, float[] aW)
            {
                if (dy < 0 || dy >= dstH) return;
                int rowOff = dy * dstStride;
                for (int dx = 0; dx < dstW; dx++)
                {
                    float w = aW[dx];
                    int pxOff = rowOff + dx * 4;
                    if (w <= 1e-6f)
                    {
                        dstPixels[pxOff] = 0;
                        dstPixels[pxOff + 1] = 0;
                        dstPixels[pxOff + 2] = 0;
                        dstPixels[pxOff + 3] = 0;
                    }
                    else
                    {
                        float inv = 1f / w;
                        byte a = (byte)Math.Clamp((int)MathF.Round(aA[dx] * inv), 0, 255);
                        byte b = (byte)Math.Clamp((int)MathF.Round(aB[dx] * inv), 0, a);
                        byte g = (byte)Math.Clamp((int)MathF.Round(aG[dx] * inv), 0, a);
                        byte r = (byte)Math.Clamp((int)MathF.Round(aR[dx] * inv), 0, a);
                        dstPixels[pxOff] = b;
                        dstPixels[pxOff + 1] = g;
                        dstPixels[pxOff + 2] = r;
                        dstPixels[pxOff + 3] = a;
                    }
                    aB[dx] = 0f;
                    aG[dx] = 0f;
                    aR[dx] = 0f;
                    aA[dx] = 0f;
                    aW[dx] = 0f;
                }
            }

            void AccumulateRow(float yWeight, float[] aB, float[] aG, float[] aR, float[] aA, float[] aW)
            {
                if (yWeight <= 0f) return;
                if (bpp == 4)
                {
                    for (int sx = 0; sx < srcW; sx++)
                    {
                        int off = sx * 4;
                        byte a = currRow[off + 3];
                        int d0 = xIdx0[sx];
                        float w0 = xW0[sx] * yWeight;
                        float w1 = xW1[sx] * yWeight;

                        aW[d0] += w0;
                        if (w1 > 0f) aW[d0 + 1] += w1;

                        if (a == 0) continue;

                        float pb, pg, pr, pa;
                        if (a == 255)
                        {
                            pr = currRow[off];
                            pg = currRow[off + 1];
                            pb = currRow[off + 2];
                            pa = 255f;
                        }
                        else
                        {
                            float af = a / 255f;
                            pr = currRow[off] * af;
                            pg = currRow[off + 1] * af;
                            pb = currRow[off + 2] * af;
                            pa = a;
                        }

                        aB[d0] += pb * w0;
                        aG[d0] += pg * w0;
                        aR[d0] += pr * w0;
                        aA[d0] += pa * w0;
                        if (w1 > 0f)
                        {
                            int d1 = d0 + 1;
                            aB[d1] += pb * w1;
                            aG[d1] += pg * w1;
                            aR[d1] += pr * w1;
                            aA[d1] += pa * w1;
                        }
                    }
                }
                else
                {
                    for (int sx = 0; sx < srcW; sx++)
                    {
                        int off = sx * 3;
                        float pr = currRow[off];
                        float pg = currRow[off + 1];
                        float pb = currRow[off + 2];
                        int d0 = xIdx0[sx];
                        float w0 = xW0[sx] * yWeight;
                        float w1 = xW1[sx] * yWeight;

                        aB[d0] += pb * w0;
                        aG[d0] += pg * w0;
                        aR[d0] += pr * w0;
                        aA[d0] += 255f * w0;
                        aW[d0] += w0;
                        if (w1 > 0f)
                        {
                            int d1 = d0 + 1;
                            aB[d1] += pb * w1;
                            aG[d1] += pg * w1;
                            aR[d1] += pr * w1;
                            aA[d1] += 255f * w1;
                            aW[d1] += w1;
                        }
                    }
                }
            }

            for (int sy = 0; sy < srcH; sy++)
            {
                if (!ReadExact(zlib, filterByteBuf))
                    throw new EndOfStreamException("Truncated PNG scanline filter byte.");
                if (!ReadExact(zlib, currRow))
                    throw new EndOfStreamException("Truncated PNG scanline pixel data.");

                UnfilterScanline(filterByteBuf[0], currRow, prevRow, bpp);

                double v0 = sy * scaleY;
                double v1 = (sy + 1) * scaleY;
                int dy0 = Math.Min(dstH - 1, (int)v0);
                int dy1 = Math.Min(dstH - 1, (int)v1);

                while (currentDy < dy0)
                {
                    FlushDestRow(currentDy, curB, curG, curR, curA, curW);
                    (curB, nxtB) = (nxtB, curB);
                    (curG, nxtG) = (nxtG, curG);
                    (curR, nxtR) = (nxtR, curR);
                    (curA, nxtA) = (nxtA, curA);
                    (curW, nxtW) = (nxtW, curW);
                    currentDy++;
                }

                if (dy0 == dy1)
                {
                    AccumulateRow((float)(v1 - v0), curB, curG, curR, curA, curW);
                }
                else
                {
                    AccumulateRow((float)(dy0 + 1 - v0), curB, curG, curR, curA, curW);
                    AccumulateRow((float)(v1 - (dy0 + 1)), nxtB, nxtG, nxtR, nxtA, nxtW);
                }

                (prevRow, currRow) = (currRow, prevRow);
            }

            FlushDestRow(currentDy, curB, curG, curR, curA, curW);
            if (currentDy + 1 < dstH)
                FlushDestRow(currentDy + 1, nxtB, nxtG, nxtR, nxtA, nxtW);

            result = new PArgbImage(dstW, dstH, dstPixels);
            return true;
        }
        catch (Exception ex) when (ex is EndOfStreamException or InvalidDataException)
        {
            // This format is fully supported here, so the file is damaged: GDI+ would return a half-empty picture.
            throw new InvalidDataException("Damaged PNG: " + ex.Message, ex);
        }
    }

    private static (PArgbImage Image, double ScaleX, double ScaleY) LoadViaGdiPlusFallback(string filePath, long maxPixels)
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
            return (img, (double)dstW / Math.Max(1u, w), (double)dstH / Math.Max(1u, h));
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
