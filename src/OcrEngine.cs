using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Phase 1 Core OCR Pipeline (C# 5 / .NET Framework 4.x, zero compile-time NuGet dependencies):
// - OcrImagePreprocessor: fast unsafe LockBits dark-mode luminance inversion, percentile contrast stretch,
//   smart bicubic upscaling, median-background padding, and exact inverse BoundingRect mapping.
// - OcrPostProcessor: CJK inter-character space removal, Latin-CJK spacing preservation, Unicode NFC + CRLF.
// - WinRtOcrBackend: Tier 1 zero-MB WinRT OCR with explicit language routing & word-level BoundingRects.
// - OcrCoordinator: Tier 2 -> Tier 1 routing + atomic requestId cancellation (GD5 race-condition proof).
// - QuickTranslateClient: strictly opt-in HTTPS text-only translation (OpenAI-compatible or public endpoint).

public sealed class OcrPreprocessedImage : IDisposable
{
    public Bitmap PreparedBitmap { get; private set; }
    public int SourceWidth { get; private set; }
    public int SourceHeight { get; private set; }
    public float Scale { get; private set; }
    public float ScaleX { get; private set; }
    public float ScaleY { get; private set; }
    public int PadX { get; private set; }
    public int PadY { get; private set; }
    public bool InvertedDarkMode { get; private set; }
    public byte MedianBgLumaBefore { get; private set; }
    public byte MedianBgLumaAfter { get; private set; }
    public Color BorderColor { get; private set; }
    public float ContrastBefore { get; private set; }
    public float ContrastAfter { get; private set; }

    bool disposed;

    public OcrPreprocessedImage(
        Bitmap preparedBitmap,
        int sourceWidth,
        int sourceHeight,
        float scale,
        float scaleX,
        float scaleY,
        int padX,
        int padY,
        bool invertedDarkMode,
        byte medianBgBefore,
        byte medianBgAfter,
        Color borderColor,
        float contrastBefore,
        float contrastAfter)
    {
        PreparedBitmap = preparedBitmap;
        SourceWidth = sourceWidth;
        SourceHeight = sourceHeight;
        Scale = scale > 0f ? scale : 1f;
        ScaleX = scaleX > 0f ? scaleX : Scale;
        ScaleY = scaleY > 0f ? scaleY : Scale;
        PadX = padX;
        PadY = padY;
        InvertedDarkMode = invertedDarkMode;
        MedianBgLumaBefore = medianBgBefore;
        MedianBgLumaAfter = medianBgAfter;
        BorderColor = borderColor;
        ContrastBefore = contrastBefore;
        ContrastAfter = contrastAfter;
    }

    public RectangleF MapToSourceRect(RectangleF preparedRect)
    {
        float sx = (preparedRect.X - PadX) / ScaleX;
        float sy = (preparedRect.Y - PadY) / ScaleY;
        float sw = preparedRect.Width / ScaleX;
        float sh = preparedRect.Height / ScaleY;

        float x1 = Clamp(sx, 0f, SourceWidth);
        float y1 = Clamp(sy, 0f, SourceHeight);
        float x2 = Clamp(sx + sw, x1, SourceWidth);
        float y2 = Clamp(sy + sh, y1, SourceHeight);
        return new RectangleF(x1, y1, x2 - x1, y2 - y1);
    }

    static float Clamp(float value, float min, float max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (PreparedBitmap != null)
        {
            PreparedBitmap.Dispose();
            PreparedBitmap = null;
        }
    }
}

public static class OcrImagePreprocessor
{
    public const int DefaultPaddingPx = 16;

    public static OcrPreprocessedImage Prepare(Bitmap source, int maxDimension = 2500)
    {
        if (source == null) throw new ArgumentNullException("source");
        if (source.Width <= 0 || source.Height <= 0)
            throw new ArgumentException("Source bitmap must have positive dimensions.", "source");

        int srcW = source.Width;
        int srcH = source.Height;
        int safeMaxDim = Math.Max(128, maxDimension - 32);

        bool invertedDark;
        byte bgBefore;
        byte bgAfter;
        Color borderColor;
        float contrastBefore;
        float contrastAfter;

        using (Bitmap normalized = CreateNormalized32bpp(
            source,
            out invertedDark,
            out bgBefore,
            out bgAfter,
            out borderColor,
            out contrastBefore,
            out contrastAfter))
        {
            int pad = DefaultPaddingPx;
            if (pad * 4 >= safeMaxDim) pad = Math.Max(4, safeMaxDim / 8);

            float scale = ComputeTargetScale(srcW, srcH, pad, safeMaxDim);
            int scaledW = Math.Max(1, (int)Math.Round(srcW * scale));
            int scaledH = Math.Max(1, (int)Math.Round(srcH * scale));

            // Strictly guarantee output stays under maxDimension - 32
            int maxContent = Math.Max(16, safeMaxDim - pad * 2);
            if (scaledW > maxContent || scaledH > maxContent)
            {
                float clampScale = Math.Min((float)maxContent / srcW, (float)maxContent / srcH);
                scaledW = Math.Max(1, (int)Math.Floor(srcW * clampScale));
                scaledH = Math.Max(1, (int)Math.Floor(srcH * clampScale));
                scale = clampScale;
            }

            float scaleX = (float)scaledW / srcW;
            float scaleY = (float)scaledH / srcH;

            int outW = scaledW + pad * 2;
            int outH = scaledH + pad * 2;
            Bitmap prepared = new Bitmap(outW, outH, PixelFormat.Format32bppArgb);
            try
            {
                using (Graphics g = Graphics.FromImage(prepared))
                {
                    g.Clear(borderColor);
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.Half;

                    // TileFlipXY avoids dark/transparent fringe interpolation along source edges
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(
                            normalized,
                            new Rectangle(pad, pad, scaledW, scaledH),
                            0, 0, srcW, srcH,
                            GraphicsUnit.Pixel,
                            ia);
                    }
                }

                return new OcrPreprocessedImage(
                    prepared,
                    srcW,
                    srcH,
                    scale,
                    scaleX,
                    scaleY,
                    pad,
                    pad,
                    invertedDark,
                    bgBefore,
                    bgAfter,
                    borderColor,
                    contrastBefore,
                    contrastAfter);
            }
            catch
            {
                prepared.Dispose();
                throw;
            }
        }
    }

    static float ComputeTargetScale(int srcW, int srcH, int pad, int safeMaxDim)
    {
        int maxContent = Math.Max(16, safeMaxDim - pad * 2);
        if (srcW > maxContent || srcH > maxContent)
            return Math.Min((float)maxContent / srcW, (float)maxContent / srcH);

        float desired = 1f;
        if (srcH < 104 || (srcH < 130 && srcW < 340))
            desired = 3f;
        else if (srcH < 180 || srcW < 420 || (srcH <= 320 && srcW <= 900))
            desired = 2f;

        if (desired > 1f)
        {
            float maxFit = Math.Min((float)maxContent / srcW, (float)maxContent / srcH);
            if (desired > maxFit) desired = Math.Max(1f, maxFit);
        }
        return desired;
    }

    static unsafe Bitmap CreateNormalized32bpp(
        Bitmap source,
        out bool invertedDarkMode,
        out byte medianBgBefore,
        out byte medianBgAfter,
        out Color borderColor,
        out float contrastBefore,
        out float contrastAfter)
    {
        int w = source.Width;
        int h = source.Height;
        Bitmap work = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(work))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(source, 0, 0);
        }

        int[] histAll = new int[256];
        int[] histBorder = new int[256];
        int[] borderR = new int[256];
        int[] borderG = new int[256];
        int[] borderB = new int[256];
        int totalPixels = w * h;
        int borderPixels = 0;

        Rectangle rect = new Rectangle(0, 0, w, h);
        BitmapData bd = work.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            byte* basePtr = (byte*)bd.Scan0;
            int stride = bd.Stride;
            int rim = Math.Min(3, Math.Max(1, Math.Min(w, h) / 16));

            for (int y = 0; y < h; y++)
            {
                byte* row = basePtr + y * stride;
                bool yRim = (y < rim || y >= h - rim);
                for (int x = 0; x < w; x++)
                {
                    int off = x << 2;
                    byte b = row[off];
                    byte g = row[off + 1];
                    byte r = row[off + 2];
                    int luma = (77 * r + 150 * g + 29 * b) >> 8;
                    histAll[luma]++;

                    if (yRim || x < rim || x >= w - rim)
                    {
                        histBorder[luma]++;
                        borderR[r]++;
                        borderG[g]++;
                        borderB[b]++;
                        borderPixels++;
                    }
                }
            }

            byte bgLuma = PercentileFromHist(histBorder, borderPixels, 0.50);
            byte p2 = PercentileFromHist(histAll, totalPixels, 0.02);
            byte p98 = PercentileFromHist(histAll, totalPixels, 0.98);
            byte p02 = PercentileFromHist(histAll, totalPixels, 0.002);
            byte p998 = PercentileFromHist(histAll, totalPixels, 0.998);

            // Detect sparse text (when text covers < 2% of total pixels in a roomy crop)
            byte effLow = p2;
            byte effHigh = p98;
            if (effHigh - effLow < 24)
            {
                if (bgLuma < 110 && p998 > effHigh) effHigh = p998;
                if (bgLuma >= 110 && p02 < effLow) effLow = p02;
            }

            int brightSpan = effHigh - bgLuma;
            int darkSpan = bgLuma - effLow;
            bool isDarkMode = (bgLuma < 110) && (brightSpan >= 16) && (brightSpan >= darkSpan + 6);

            medianBgBefore = bgLuma;
            invertedDarkMode = isDarkMode;
            contrastBefore = Math.Max(1f, (float)(effHigh - effLow));

            if (isDarkMode)
            {
                // Smooth luminance inversion + percentile contrast normalization [P2, P98] -> [12, 248]
                // Converts colored syntax-highlighted text on dark IDE themes into crisp dark ink on soft light bg.
                int invLow = 255 - effHigh;
                int invHigh = 255 - effLow;
                int invSpan = Math.Max(1, invHigh - invLow);

                byte[] lut = new byte[256];
                for (int i = 0; i < 256; i++)
                {
                    int invY = 255 - i;
                    float t = (float)(invY - invLow) / invSpan;
                    if (t < 0f) t = 0f;
                    else if (t > 1f) t = 1f;
                    // Gentle S-curve boost on midtones keeps anti-aliased strokes crisp without jaggedness
                    int mapped = (int)Math.Round(12f + t * 236f);
                    if (mapped < 12) mapped = 12;
                    if (mapped > 248) mapped = 248;
                    lut[i] = (byte)mapped;
                }

                int[] histAfter = new int[256];
                int[] borderAfter = new int[256];
                int borderAfterCount = 0;

                for (int y = 0; y < h; y++)
                {
                    byte* row = basePtr + y * stride;
                    bool yRim = (y < rim || y >= h - rim);
                    for (int x = 0; x < w; x++)
                    {
                        int off = x << 2;
                        int luma = (77 * row[off + 2] + 150 * row[off + 1] + 29 * row[off]) >> 8;
                        byte outY = lut[luma];
                        row[off] = outY;
                        row[off + 1] = outY;
                        row[off + 2] = outY;
                        row[off + 3] = 255;
                        histAfter[outY]++;
                        if (yRim || x < rim || x >= w - rim)
                        {
                            borderAfter[outY]++;
                            borderAfterCount++;
                        }
                    }
                }

                byte afterLow = PercentileFromHist(histAfter, totalPixels, (effHigh == p998) ? 0.002 : 0.02);
                byte afterHigh = PercentileFromHist(histAfter, totalPixels, 0.98);
                medianBgAfter = PercentileFromHist(borderAfter, borderAfterCount, 0.50);
                contrastAfter = Math.Max(1f, (float)(afterHigh - afterLow));
                borderColor = Color.FromArgb(255, medianBgAfter, medianBgAfter, medianBgAfter);
            }
            else
            {
                // Light mode (or low-contrast dark image with no bright foreground):
                // Stretch contrast gently only if the image is washed out, preserving clean background color.
                int span = effHigh - effLow;
                if (span >= 12 && span < 130)
                {
                    byte[] lut = new byte[256];
                    for (int i = 0; i < 256; i++)
                    {
                        float t = (float)(i - effLow) / span;
                        if (t < 0f) t = 0f;
                        else if (t > 1f) t = 1f;
                        int mapped = (int)Math.Round(12f + t * 236f);
                        if (mapped < 12) mapped = 12;
                        if (mapped > 248) mapped = 248;
                        lut[i] = (byte)mapped;
                    }

                    int[] borderAfterR = new int[256];
                    int[] borderAfterG = new int[256];
                    int[] borderAfterB = new int[256];
                    int[] histAfter = new int[256];
                    int bCount = 0;

                    for (int y = 0; y < h; y++)
                    {
                        byte* row = basePtr + y * stride;
                        bool yRim = (y < rim || y >= h - rim);
                        for (int x = 0; x < w; x++)
                        {
                            int off = x << 2;
                            byte nb = lut[row[off]];
                            byte ng = lut[row[off + 1]];
                            byte nr = lut[row[off + 2]];
                            row[off] = nb;
                            row[off + 1] = ng;
                            row[off + 2] = nr;
                            row[off + 3] = 255;
                            int luma = (77 * nr + 150 * ng + 29 * nb) >> 8;
                            histAfter[luma]++;
                            if (yRim || x < rim || x >= w - rim)
                            {
                                borderAfterR[nr]++;
                                borderAfterG[ng]++;
                                borderAfterB[nb]++;
                                bCount++;
                            }
                        }
                    }

                    byte mr = PercentileFromHist(borderAfterR, bCount, 0.50);
                    byte mg = PercentileFromHist(borderAfterG, bCount, 0.50);
                    byte mb = PercentileFromHist(borderAfterB, bCount, 0.50);
                    borderColor = Color.FromArgb(255, mr, mg, mb);
                    medianBgAfter = (byte)((77 * mr + 150 * mg + 29 * mb) >> 8);
                    byte aLow = PercentileFromHist(histAfter, totalPixels, (effLow == p02) ? 0.002 : 0.02);
                    byte aHigh = PercentileFromHist(histAfter, totalPixels, 0.98);
                    contrastAfter = Math.Max(1f, (float)(aHigh - aLow));
                }
                else
                {
                    byte mr = PercentileFromHist(borderR, borderPixels, 0.50);
                    byte mg = PercentileFromHist(borderG, borderPixels, 0.50);
                    byte mb = PercentileFromHist(borderB, borderPixels, 0.50);
                    borderColor = Color.FromArgb(255, mr, mg, mb);
                    medianBgAfter = bgLuma;
                    contrastAfter = contrastBefore;
                }
            }
        }
        finally
        {
            work.UnlockBits(bd);
        }

        return work;
    }

    static byte PercentileFromHist(int[] hist, int total, double pct)
    {
        if (total <= 0) return 0;
        int target = (int)Math.Floor(total * pct);
        if (target < 0) target = 0;
        if (target >= total) target = total - 1;
        int acc = 0;
        for (int i = 0; i < 256; i++)
        {
            acc += hist[i];
            if (acc > target) return (byte)i;
        }
        return 255;
    }

    public static void RunSelfTest()
    {
        // 1. Dark-mode #181820 screenshot with low-contrast IDE text (#5C6476, luma ~100 -> contrast ~76)
        using (Bitmap dark = new Bitmap(320, 88, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(dark))
            {
                g.Clear(Color.FromArgb(24, 24, 32)); // #181820
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                using (Font f = new Font("Segoe UI", 22f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush br = new SolidBrush(Color.FromArgb(92, 100, 118)))
                {
                    g.DrawString("const ocr = true;", f, br, 16f, 26f);
                }
            }

            using (OcrPreprocessedImage prep = Prepare(dark, 2500))
            {
                if (!prep.InvertedDarkMode)
                    throw new InvalidOperationException("OcrImagePreprocessor failed to detect dark-mode #181820 image.");
                if (prep.MedianBgLumaBefore >= 110)
                    throw new InvalidOperationException("Unexpected MedianBgLumaBefore: " + prep.MedianBgLumaBefore);

                float boost = prep.ContrastAfter / Math.Max(1f, prep.ContrastBefore);
                if (boost < 2.5f)
                    throw new InvalidOperationException("Dark-mode contrast boost below 2.5x: " + boost.ToString("F2", CultureInfo.InvariantCulture));

                // Verify zero hard Color.White (255,255,255) border AND border matches normalized bg
                Color corner = prep.PreparedBitmap.GetPixel(2, 2);
                if (corner.R == 255 && corner.G == 255 && corner.B == 255)
                    throw new InvalidOperationException("Dark-mode preprocessing emitted hard Color.White border.");
                Color innerBg = prep.PreparedBitmap.GetPixel(prep.PadX + 2, prep.PadY + 2);
                int diff = Math.Abs(corner.R - innerBg.R) + Math.Abs(corner.G - innerBg.G) + Math.Abs(corner.B - innerBg.B);
                if (diff > 6)
                    throw new InvalidOperationException("Border color mismatched normalized background: diff=" + diff);

                // Verify inverse BoundingRect round-trip <= 1.5px
                RectangleF srcBox = new RectangleF(37.5f, 21.25f, 142.0f, 29.5f);
                RectangleF prepBox = new RectangleF(
                    prep.PadX + srcBox.X * prep.ScaleX,
                    prep.PadY + srcBox.Y * prep.ScaleY,
                    srcBox.Width * prep.ScaleX,
                    srcBox.Height * prep.ScaleY);
                RectangleF mapped = prep.MapToSourceRect(prepBox);
                float maxErr = Math.Max(
                    Math.Max(Math.Abs(mapped.X - srcBox.X), Math.Abs(mapped.Y - srcBox.Y)),
                    Math.Max(Math.Abs(mapped.Width - srcBox.Width), Math.Abs(mapped.Height - srcBox.Height)));
                if (maxErr > 1.5f)
                    throw new InvalidOperationException("Inverse BoundingRect error exceeded 1.5px: " + maxErr);
            }
        }

        // 2. Solid dark #181820 with NO bright foreground: must NEVER get a white border!
        using (Bitmap blankDark = new Bitmap(120, 60, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(blankDark))
                g.Clear(Color.FromArgb(24, 24, 32));
            using (OcrPreprocessedImage prep = Prepare(blankDark, 2500))
            {
                Color corner = prep.PreparedBitmap.GetPixel(2, 2);
                if (corner.R > 48 || corner.G > 48 || corner.B > 56)
                    throw new InvalidOperationException("Solid dark image received bright border: " + corner);
            }
        }

        // 3. Large 3840x2160 clamp check: strictly <= maxDim - 32
        using (Bitmap large = new Bitmap(2800, 1600, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(large))
                g.Clear(Color.FromArgb(248, 246, 241));
            using (OcrPreprocessedImage prep = Prepare(large, 2500))
            {
                if (prep.PreparedBitmap.Width > 2500 - 32 || prep.PreparedBitmap.Height > 2500 - 32)
                    throw new InvalidOperationException("Large bitmap exceeded maxDim - 32 clamp.");
                RectangleF srcBox = new RectangleF(800f, 400f, 320f, 64f);
                RectangleF prepBox = new RectangleF(
                    prep.PadX + srcBox.X * prep.ScaleX,
                    prep.PadY + srcBox.Y * prep.ScaleY,
                    srcBox.Width * prep.ScaleX,
                    srcBox.Height * prep.ScaleY);
                RectangleF mapped = prep.MapToSourceRect(prepBox);
                float maxErr = Math.Max(
                    Math.Max(Math.Abs(mapped.X - srcBox.X), Math.Abs(mapped.Y - srcBox.Y)),
                    Math.Max(Math.Abs(mapped.Width - srcBox.Width), Math.Abs(mapped.Height - srcBox.Height)));
                if (maxErr > 1.5f)
                    throw new InvalidOperationException("Downscaled inverse BoundingRect error exceeded 1.5px: " + maxErr);
            }
        }
    }
}

public static class OcrPostProcessor
{
    public static bool IsCjkIdeographOrKana(char c)
    {
        return (c >= '\u4E00' && c <= '\u9FFF')
            || (c >= '\u3400' && c <= '\u4DBF')
            || (c >= '\uF900' && c <= '\uFAFF')
            || (c >= '\u3040' && c <= '\u30FF')
            || (c >= '\u31F0' && c <= '\u31FF');
    }

    public static bool IsCjkFullwidthPunctuation(char c)
    {
        return (c >= '\u3000' && c <= '\u303F')
            || (c >= '\uFF01' && c <= '\uFF60')
            || (c >= '\uFE30' && c <= '\uFE4F');
    }

    public static bool IsCjkScript(char c)
    {
        return IsCjkIdeographOrKana(c) || IsCjkFullwidthPunctuation(c);
    }

    static bool IsClosingAsciiPunct(char c)
    {
        return c == ',' || c == '.' || c == '!' || c == '?' || c == ';' || c == ':' || c == ')' || c == ']' || c == '}';
    }

    static bool IsOpeningAsciiPunct(char c)
    {
        return c == '(' || c == '[' || c == '{';
    }

    public static bool NeedsSpaceBetween(string prevWord, string nextWord)
    {
        if (string.IsNullOrEmpty(prevWord) || string.IsNullOrEmpty(nextWord))
            return false;

        char left = prevWord[prevWord.Length - 1];
        char right = nextWord[0];

        if (char.IsWhiteSpace(left) || char.IsWhiteSpace(right))
            return false;

        // CJK + CJK (including fullwidth punctuation) -> join directly with ZERO space
        if (IsCjkScript(left) && IsCjkScript(right))
            return false;

        // Fullwidth CJK punctuation adjacent to Latin/number -> no extra ASCII space needed
        if (IsCjkFullwidthPunctuation(left) || IsCjkFullwidthPunctuation(right))
            return false;

        // Tight ASCII punctuation around CJK or closing punctuation after any word
        if (IsCjkIdeographOrKana(left) && IsClosingAsciiPunct(right))
            return false;
        if (IsOpeningAsciiPunct(left) && IsCjkIdeographOrKana(right))
            return false;

        // Latin/number <-> Latin/number OR Latin/number <-> CJK ideograph/kana -> preserve single space
        return true;
    }

    public static string NormalizeUnicode(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string nfc = text.Normalize(NormalizationForm.FormC);
        if (nfc.IndexOf('\n') < 0 && nfc.IndexOf('\r') < 0) return nfc;

        StringBuilder sb = new StringBuilder(nfc.Length + 8);
        for (int i = 0; i < nfc.Length; i++)
        {
            char c = nfc[i];
            if (c == '\r')
            {
                if (i + 1 < nfc.Length && nfc[i + 1] == '\n') i++;
                sb.Append("\r\n");
            }
            else if (c == '\n')
            {
                sb.Append("\r\n");
            }
            else
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }

    public static string JoinWords(IList<OcrWordBox> words)
    {
        if (words == null || words.Count == 0) return "";
        List<string> tokens = new List<string>(words.Count);
        for (int i = 0; i < words.Count; i++)
        {
            OcrWordBox w = words[i];
            if (w == null || string.IsNullOrWhiteSpace(w.Text)) continue;
            tokens.Add(w.Text.Trim());
        }
        return JoinWordTexts(tokens);
    }

    public static string JoinWordTexts(IList<string> tokens)
    {
        if (tokens == null || tokens.Count == 0) return "";
        StringBuilder sb = new StringBuilder();
        string prev = null;
        for (int i = 0; i < tokens.Count; i++)
        {
            string raw = tokens[i];
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string cur = raw.Trim().Normalize(NormalizationForm.FormC);
            if (cur.Length == 0) continue;

            if (prev != null && NeedsSpaceBetween(prev, cur))
                sb.Append(' ');
            sb.Append(cur);
            prev = cur;
        }
        return NormalizeUnicode(sb.ToString());
    }

    public static string CleanRawLine(string rawLine)
    {
        if (string.IsNullOrWhiteSpace(rawLine)) return "";
        string[] parts = rawLine.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        return JoinWordTexts(parts);
    }

    public static void NormalizeDocument(OcrDocumentResult doc)
    {
        if (doc == null) return;

        if (doc.Lines != null && doc.Lines.Count > 0)
        {
            StringBuilder full = new StringBuilder();
            StringBuilder fullTrans = new StringBuilder();
            bool hasAnyTrans = false;

            for (int i = 0; i < doc.Lines.Count; i++)
            {
                OcrLineBox line = doc.Lines[i];
                if (line == null) continue;

                if (line.Words != null && line.Words.Count > 0)
                {
                    for (int k = 0; k < line.Words.Count; k++)
                    {
                        if (line.Words[k] != null && line.Words[k].Text != null)
                            line.Words[k].Text = NormalizeUnicode(line.Words[k].Text.Trim());
                    }
                    line.Text = JoinWords(line.Words);
                }
                else
                {
                    line.Text = CleanRawLine(line.Text);
                }

                if (!string.IsNullOrEmpty(line.Text))
                {
                    if (full.Length > 0) full.Append("\r\n");
                    full.Append(line.Text);
                }

                if (!string.IsNullOrWhiteSpace(line.TranslatedText))
                {
                    line.TranslatedText = NormalizeUnicode(line.TranslatedText.Trim());
                    if (fullTrans.Length > 0) fullTrans.Append("\r\n");
                    fullTrans.Append(line.TranslatedText);
                    hasAnyTrans = true;
                }
            }

            doc.FullText = NormalizeUnicode(full.ToString());
            if (hasAnyTrans)
                doc.TranslatedFullText = NormalizeUnicode(fullTrans.ToString());
        }
        else if (!string.IsNullOrEmpty(doc.FullText))
        {
            string norm = NormalizeUnicode(doc.FullText);
            string[] lines = norm.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) sb.Append("\r\n");
                sb.Append(CleanRawLine(lines[i]));
            }
            doc.FullText = NormalizeUnicode(sb.ToString());
        }

        if (!string.IsNullOrEmpty(doc.TranslatedFullText))
            doc.TranslatedFullText = NormalizeUnicode(doc.TranslatedFullText);
        if (!string.IsNullOrEmpty(doc.WarningBanner))
            doc.WarningBanner = NormalizeUnicode(doc.WarningBanner);
    }

    public static string ExtractSelectedText(OcrDocumentResult doc, IList<OcrWordBox> selectedWords)
    {
        if (doc == null || doc.Lines == null || selectedWords == null || selectedWords.Count == 0)
            return "";

        HashSet<OcrWordBox> chosen = new HashSet<OcrWordBox>(selectedWords);
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < doc.Lines.Count; i++)
        {
            OcrLineBox line = doc.Lines[i];
            if (line == null || line.Words == null || line.Words.Count == 0) continue;
            List<OcrWordBox> lineSelected = new List<OcrWordBox>();
            for (int k = 0; k < line.Words.Count; k++)
            {
                if (chosen.Contains(line.Words[k]))
                    lineSelected.Add(line.Words[k]);
            }
            if (lineSelected.Count > 0)
            {
                if (sb.Length > 0) sb.Append("\r\n");
                sb.Append(JoinWords(lineSelected));
            }
        }
        return NormalizeUnicode(sb.ToString());
    }

    public static void RunSelfTest()
    {
        // CJK space removal + fullwidth punctuation
        string cjk = CleanRawLine("你 好 ， 世 界 ！");
        if (cjk != "你好，世界！")
            throw new InvalidOperationException("CJK cleanup failed: got '" + cjk + "'");

        string mixed = CleanRawLine("WeChat 4.2 测 试");
        if (mixed != "WeChat 4.2 测试")
            throw new InvalidOperationException("Mixed Latin-CJK cleanup failed: got '" + mixed + "'");

        string wechat = CleanRawLine("你 好 世 界 ！ 微 信 截 图 测 试");
        if (wechat != "你好世界！微信截图测试")
            throw new InvalidOperationException("WeChat CJK cleanup failed: got '" + wechat + "'");

        // Vietnamese NFD -> NFC normalization
        string nfd = "Nguy\u00EA\u0303n Th\u0069\u0323 Minh Nguy\u00EA\u0323t";
        string nfc = NormalizeUnicode(nfd);
        if (nfc != "Nguyễn Thị Minh Nguyệt")
            throw new InvalidOperationException("Vietnamese NFD->NFC failed: got '" + nfc + "'");

        // CRLF newline normalization
        string nl = NormalizeUnicode("Line 1\nLine 2\rLine 3\r\nLine 4");
        if (nl != "Line 1\r\nLine 2\r\nLine 3\r\nLine 4")
            throw new InvalidOperationException("CRLF normalization failed.");
    }
}

public sealed class WinRtOcrBackend : IOcrBackend
{
    int uiLangId;
    bool availabilityChecked;
    bool isAvailableCached;

    public WinRtOcrBackend(int uiLangId = 0)
    {
        this.uiLangId = uiLangId;
    }

    public int UiLangId
    {
        get { return uiLangId; }
        set { uiLangId = value; }
    }

    public OcrTierKind Tier { get { return OcrTierKind.Tier1WinRt; } }
    public OcrPackBackendKind BackendKind { get { return OcrPackBackendKind.None; } }
    public string DisplayName { get { return "Windows OCR (Tier 1)"; } }

    public bool IsAvailable
    {
        get
        {
            if (!availabilityChecked)
            {
                isAvailableCached = ProbeWinRtAvailable();
                availabilityChecked = true;
            }
            return isAvailableCached;
        }
    }

    public static List<string> GetAvailableLanguageTags()
    {
        List<string> tags = new List<string>();
        try
        {
            Type ocrEngineType = Type.GetType("Windows.Media.Ocr.OcrEngine, Windows.Media, ContentType=WindowsRuntime");
            if (ocrEngineType == null) return tags;
            PropertyInfo availProp = ocrEngineType.GetProperty("AvailableRecognizerLanguages");
            if (availProp == null) return tags;
            IEnumerable avail = availProp.GetValue(null, null) as IEnumerable;
            if (avail == null) return tags;
            foreach (object langObj in avail)
            {
                string tag = GetLanguageTag(langObj);
                if (!string.IsNullOrEmpty(tag)) tags.Add(tag);
            }
        }
        catch (Exception) { }
        return tags;
    }

    static bool ProbeWinRtAvailable()
    {
        try
        {
            Type ocrEngineType = Type.GetType("Windows.Media.Ocr.OcrEngine, Windows.Media, ContentType=WindowsRuntime");
            Type streamType = Type.GetType("Windows.Storage.Streams.IRandomAccessStream, Windows.Storage, ContentType=WindowsRuntime");
            Type decoderType = Type.GetType("Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics, ContentType=WindowsRuntime");
            Type softBmpType = Type.GetType("Windows.Graphics.Imaging.SoftwareBitmap, Windows.Graphics, ContentType=WindowsRuntime");
            Type ocrResType = Type.GetType("Windows.Media.Ocr.OcrResult, Windows.Media, ContentType=WindowsRuntime");
            if (ocrEngineType == null || streamType == null || decoderType == null || softBmpType == null || ocrResType == null)
                return false;
            return GetAvailableLanguageTags().Count > 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public OcrDocumentResult Recognize(Bitmap sourceImage, OcrLangMode mode, int requestId)
    {
        Stopwatch sw = Stopwatch.StartNew();
        OcrDocumentResult result = new OcrDocumentResult
        {
            RequestId = requestId,
            TierUsed = OcrTierKind.Tier1WinRt,
            BackendKind = OcrPackBackendKind.None,
            BackendDisplayName = DisplayName,
            LanguageMode = mode
        };

        if (sourceImage == null || sourceImage.Width <= 0 || sourceImage.Height <= 0)
        {
            result.ErrorMessage = "Empty source image.";
            result.ElapsedMs = sw.ElapsedMilliseconds;
            return result;
        }

        result.SourceWidth = sourceImage.Width;
        result.SourceHeight = sourceImage.Height;

        try
        {
            Type ocrEngineType = Type.GetType("Windows.Media.Ocr.OcrEngine, Windows.Media, ContentType=WindowsRuntime");
            Type streamType = Type.GetType("Windows.Storage.Streams.IRandomAccessStream, Windows.Storage, ContentType=WindowsRuntime");
            Type decoderType = Type.GetType("Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics, ContentType=WindowsRuntime");
            Type softBmpType = Type.GetType("Windows.Graphics.Imaging.SoftwareBitmap, Windows.Graphics, ContentType=WindowsRuntime");
            Type ocrResType = Type.GetType("Windows.Media.Ocr.OcrResult, Windows.Media, ContentType=WindowsRuntime");

            if (ocrEngineType == null || streamType == null || decoderType == null || softBmpType == null || ocrResType == null)
            {
                result.ErrorMessage = "Windows 10/11 OCR WinRT runtime is unavailable on this OS.";
                result.ElapsedMs = sw.ElapsedMilliseconds;
                return result;
            }

            string selectedTag;
            bool suggestTier2;
            string warning;
            object engine = CreateEngineForMode(ocrEngineType, mode, uiLangId, out selectedTag, out suggestTier2, out warning);
            if (engine == null)
            {
                result.ErrorMessage = "No Windows OCR language pack installed. Install a language pack or place the optional Tier 2 OCR folder.";
                result.SuggestTier2Pack = true;
                result.ElapsedMs = sw.ElapsedMilliseconds;
                return result;
            }

            result.DetectedLanguageTag = selectedTag ?? "";
            result.SuggestTier2Pack = suggestTier2;
            result.WarningBanner = warning ?? "";

            int maxDim = 2500;
            try
            {
                PropertyInfo pMax = ocrEngineType.GetProperty("MaxImageDimension");
                if (pMax != null)
                {
                    uint v = Convert.ToUInt32(pMax.GetValue(null, null), CultureInfo.InvariantCulture);
                    if (v >= 512 && v < 16384) maxDim = (int)v;
                }
            }
            catch (Exception) { }

            using (OcrPreprocessedImage prep = OcrImagePreprocessor.Prepare(sourceImage, maxDim))
            using (MemoryStream ms = new MemoryStream())
            {
                prep.PreparedBitmap.Save(ms, ImageFormat.Png);
                ms.Position = 0;

                object ras = StreamToWinRtRas(ms);
                if (ras == null)
                {
                    result.ErrorMessage = "WinRT stream adapter unavailable.";
                    result.ElapsedMs = sw.ElapsedMilliseconds;
                    return result;
                }

                try
                {
                    object dec = AwaitWinRt(
                        decoderType.GetMethod("CreateAsync", new Type[] { streamType }).Invoke(null, new object[] { ras }),
                        decoderType);
                    try
                    {
                        object sbmp = AwaitWinRt(
                            decoderType.GetMethod("GetSoftwareBitmapAsync", Type.EmptyTypes).Invoke(dec, null),
                            softBmpType);
                        try
                        {
                            object res = AwaitWinRt(
                                ocrEngineType.GetMethod("RecognizeAsync").Invoke(engine, new object[] { sbmp }),
                                ocrResType);
                            ExtractLinesAndWordBoxes(res, prep, result);
                        }
                        finally
                        {
                            DisposeIfPossible(sbmp);
                        }
                    }
                    finally
                    {
                        DisposeIfPossible(dec);
                    }
                }
                finally
                {
                    DisposeIfPossible(ras);
                }
            }

            OcrPostProcessor.NormalizeDocument(result);
        }
        catch (Exception ex)
        {
            result.ErrorMessage = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
        }

        result.ElapsedMs = sw.ElapsedMilliseconds;
        return result;
    }

    static object CreateEngineForMode(
        Type ocrEngineType,
        OcrLangMode mode,
        int uiLangId,
        out string selectedTag,
        out bool suggestTier2,
        out string warningBanner)
    {
        selectedTag = "";
        suggestTier2 = false;
        warningBanner = "";

        List<object> availLangs = new List<object>();
        List<string> availTags = new List<string>();
        PropertyInfo availProp = ocrEngineType.GetProperty("AvailableRecognizerLanguages");
        if (availProp != null)
        {
            IEnumerable avail = availProp.GetValue(null, null) as IEnumerable;
            if (avail != null)
            {
                foreach (object langObj in avail)
                {
                    availLangs.Add(langObj);
                    availTags.Add(GetLanguageTag(langObj));
                }
            }
        }

        MethodInfo tryCreateFromLang = ocrEngineType.GetMethod("TryCreateFromLanguage");
        MethodInfo tryCreateProfile = ocrEngineType.GetMethod("TryCreateFromUserProfileLanguages");
        SnipUiStrings ui = SnipUiStrings.ForLang(uiLangId);

        if (mode == OcrLangMode.Vietnamese)
        {
            // Check if a native vi* WinRT pack ever exists; on Windows 10/11 it does not.
            object viLang = FindLanguageByPrefix(availLangs, availTags, new string[] { "vi-VN", "vi" }, out selectedTag);
            if (viLang != null)
            {
                object viEng = tryCreateFromLang.Invoke(null, new object[] { viLang });
                if (viEng != null) return viEng;
            }

            // CRITICAL: NEVER feed Vietnamese into zh-Hans-CN! Route cleanly to en-US and suggest Tier 2.
            suggestTier2 = true;
            warningBanner = ui.OcrTier2PromptVi;
            object enLang = FindLanguageByPrefix(availLangs, availTags, new string[] { "en-US", "en-GB", "en" }, out selectedTag);
            if (enLang != null)
            {
                object enEng = tryCreateFromLang.Invoke(null, new object[] { enLang });
                if (enEng != null) return enEng;
            }

            // Fallback only to non-CJK Latin language if en* not found
            for (int i = 0; i < availLangs.Count; i++)
            {
                if (!IsCjkTag(availTags[i]))
                {
                    object eng = tryCreateFromLang.Invoke(null, new object[] { availLangs[i] });
                    if (eng != null)
                    {
                        selectedTag = availTags[i];
                        return eng;
                    }
                }
            }
        }
        else if (mode == OcrLangMode.Chinese)
        {
            string[] prefs = (uiLangId == 3)
                ? new string[] { "zh-Hant", "zh-TW", "zh-HK", "zh-Hans", "zh-CN", "zh" }
                : new string[] { "zh-Hans", "zh-CN", "zh-Hant", "zh-TW", "zh" };
            object zhLang = FindLanguageByPrefix(availLangs, availTags, prefs, out selectedTag);
            if (zhLang != null)
            {
                object zhEng = tryCreateFromLang.Invoke(null, new object[] { zhLang });
                if (zhEng != null) return zhEng;
            }
            suggestTier2 = true;
            warningBanner = string.Format(ui.OcrPackMissingFormat, OcrPackStatus.CreateDefaultPaths().PreferredDropFolderPath);
        }
        else if (mode == OcrLangMode.English)
        {
            object enLang = FindLanguageByPrefix(availLangs, availTags, new string[] { "en-US", "en-GB", "en" }, out selectedTag);
            if (enLang != null)
            {
                object enEng = tryCreateFromLang.Invoke(null, new object[] { enLang });
                if (enEng != null) return enEng;
            }
        }
        else // OcrLangMode.Auto
        {
            string[] prefs;
            if (uiLangId == 0) prefs = new string[] { "zh-Hans", "zh-CN", "en-US", "en" }; // WinRT lacks vi-VN; zh-Hans reads CJK + basic English
            else if (uiLangId == 1) prefs = new string[] { "en-US", "en-GB", "en", "zh-Hans" };
            else if (uiLangId == 2) prefs = new string[] { "zh-Hans", "zh-CN", "zh", "en-US", "en" };
            else if (uiLangId == 3) prefs = new string[] { "zh-Hant", "zh-TW", "zh-Hans", "zh", "en-US", "en" };
            else if (uiLangId == 4) prefs = new string[] { "ja-JP", "ja", "zh-Hans", "en-US", "en" };
            else if (uiLangId == 5) prefs = new string[] { "ko-KR", "ko", "en-US", "en" };
            else if (uiLangId >= 6 && uiLangId < Locale.Codes.Length)
            {
                string code = Locale.Codes[uiLangId];
                int dash = code.IndexOf('-');
                string two = dash > 0 ? code.Substring(0, dash) : code;
                prefs = (dash > 0)
                    ? new string[] { code, two, "en-US", "en" }
                    : new string[] { code, "en-US", "en" };
            }
            else
            {
                prefs = new string[] { "en-US", "en", "zh-Hans" };
            }

            object autoLang = FindLanguageByPrefix(availLangs, availTags, prefs, out selectedTag);
            if (autoLang != null)
            {
                object autoEng = tryCreateFromLang.Invoke(null, new object[] { autoLang });
                if (autoEng != null) return autoEng;
            }
        }

        // Final fallback: profile language or first available
        object profEng = tryCreateProfile.Invoke(null, null);
        if (profEng != null)
        {
            selectedTag = ReadEngineLanguageTag(profEng);
            return profEng;
        }
        for (int i = 0; i < availLangs.Count; i++)
        {
            object eng = tryCreateFromLang.Invoke(null, new object[] { availLangs[i] });
            if (eng != null)
            {
                selectedTag = availTags[i];
                return eng;
            }
        }
        return null;
    }

    static bool IsCjkTag(string tag)
    {
        if (string.IsNullOrEmpty(tag)) return false;
        return tag.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            || tag.StartsWith("ja", StringComparison.OrdinalIgnoreCase)
            || tag.StartsWith("ko", StringComparison.OrdinalIgnoreCase);
    }

    static object FindLanguageByPrefix(List<object> langs, List<string> tags, string[] prefixes, out string matchedTag)
    {
        matchedTag = "";
        for (int p = 0; p < prefixes.Length; p++)
        {
            string pref = prefixes[p];
            for (int i = 0; i < tags.Count; i++)
            {
                string t = tags[i];
                if (string.Equals(t, pref, StringComparison.OrdinalIgnoreCase)
                    || t.StartsWith(pref + "-", StringComparison.OrdinalIgnoreCase))
                {
                    matchedTag = t;
                    return langs[i];
                }
            }
        }
        return null;
    }

    static string GetLanguageTag(object langObj)
    {
        if (langObj == null) return "";
        try
        {
            PropertyInfo p = langObj.GetType().GetProperty("LanguageTag");
            if (p != null) return (p.GetValue(langObj, null) as string) ?? "";
        }
        catch (Exception) { }
        return "";
    }

    static string ReadEngineLanguageTag(object engine)
    {
        if (engine == null) return "";
        try
        {
            PropertyInfo p = engine.GetType().GetProperty("RecognizerLanguage");
            if (p != null) return GetLanguageTag(p.GetValue(engine, null));
        }
        catch (Exception) { }
        return "";
    }

    static void ExtractLinesAndWordBoxes(object ocrRes, OcrPreprocessedImage prep, OcrDocumentResult target)
    {
        if (ocrRes == null) return;
        PropertyInfo linesProp = ocrRes.GetType().GetProperty("Lines");
        IEnumerable linesEnum = (linesProp != null) ? (linesProp.GetValue(ocrRes, null) as IEnumerable) : null;
        if (linesEnum == null)
        {
            PropertyInfo txtProp = ocrRes.GetType().GetProperty("Text");
            target.FullText = (txtProp != null) ? ((txtProp.GetValue(ocrRes, null) as string) ?? "") : "";
            return;
        }

        foreach (object lineObj in linesEnum)
        {
            if (lineObj == null) continue;
            Type lineType = lineObj.GetType();
            OcrLineBox lineBox = new OcrLineBox { Confidence = 0.85f };

            PropertyInfo wordsProp = lineType.GetProperty("Words");
            IEnumerable wordsEnum = (wordsProp != null) ? (wordsProp.GetValue(lineObj, null) as IEnumerable) : null;

            bool hasUnion = false;
            RectangleF unionRect = RectangleF.Empty;

            if (wordsEnum != null)
            {
                foreach (object wordObj in wordsEnum)
                {
                    if (wordObj == null) continue;
                    Type wType = wordObj.GetType();
                    string wText = (wType.GetProperty("Text").GetValue(wordObj, null) as string) ?? "";
                    if (string.IsNullOrWhiteSpace(wText)) continue;

                    RectangleF prepRect = ReadWinRtRect(wType.GetProperty("BoundingRect").GetValue(wordObj, null));
                    RectangleF srcRect = prep.MapToSourceRect(prepRect);

                    lineBox.Words.Add(new OcrWordBox
                    {
                        Text = wText.Trim(),
                        ImageRect = srcRect,
                        Confidence = 0.85f
                    });

                    if (!hasUnion)
                    {
                        unionRect = srcRect;
                        hasUnion = true;
                    }
                    else
                    {
                        unionRect = RectangleF.Union(unionRect, srcRect);
                    }
                }
            }

            if (lineBox.Words.Count > 0)
            {
                lineBox.ImageRect = unionRect;
                lineBox.Text = OcrPostProcessor.JoinWords(lineBox.Words);
                target.Lines.Add(lineBox);
            }
            else
            {
                string rawLine = (lineType.GetProperty("Text").GetValue(lineObj, null) as string) ?? "";
                if (!string.IsNullOrWhiteSpace(rawLine))
                {
                    lineBox.Text = OcrPostProcessor.CleanRawLine(rawLine);
                    target.Lines.Add(lineBox);
                }
            }
        }
    }

    static RectangleF ReadWinRtRect(object rectObj)
    {
        if (rectObj == null) return RectangleF.Empty;
        Type t = rectObj.GetType();
        float x = ReadRectMember(t, rectObj, "X");
        float y = ReadRectMember(t, rectObj, "Y");
        float w = ReadRectMember(t, rectObj, "Width");
        float h = ReadRectMember(t, rectObj, "Height");
        return new RectangleF(x, y, Math.Max(0f, w), Math.Max(0f, h));
    }

    static float ReadRectMember(Type t, object obj, string name)
    {
        PropertyInfo p = t.GetProperty(name);
        if (p != null) return Convert.ToSingle(p.GetValue(obj, null), CultureInfo.InvariantCulture);
        FieldInfo f = t.GetField(name);
        if (f != null) return Convert.ToSingle(f.GetValue(obj), CultureInfo.InvariantCulture);
        return 0f;
    }

    static object AwaitWinRt(object asyncOp, Type resultType)
    {
        Type ext = Type.GetType("System.WindowsRuntimeSystemExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
        if (ext == null) throw new NotSupportedException("WindowsRuntime bridge unavailable.");
        MethodInfo[] ms = ext.GetMethods(BindingFlags.Public | BindingFlags.Static);
        for (int i = 0; i < ms.Length; i++)
        {
            MethodInfo m = ms[i];
            if (m.Name == "AsTask" && m.IsGenericMethod && m.GetGenericArguments().Length == 1 && m.GetParameters().Length == 1)
            {
                Type pt = m.GetParameters()[0].ParameterType;
                if (pt.Name == "IAsyncOperation`1")
                {
                    MethodInfo closed = m.MakeGenericMethod(resultType);
                    Task task = (Task)closed.Invoke(null, new object[] { asyncOp });
                    if (!task.Wait(10000))
                    {
                        TryCancelAsyncInfo(asyncOp);
                        throw new TimeoutException("Windows OCR timed out.");
                    }
                    return task.GetType().GetProperty("Result").GetValue(task, null);
                }
            }
        }
        throw new NotSupportedException("WinRT AsTask<TResult> bridge method not found.");
    }

    static void TryCancelAsyncInfo(object asyncOp)
    {
        try
        {
            if (asyncOp == null) return;
            MethodInfo cancel = asyncOp.GetType().GetMethod("Cancel");
            if (cancel != null) cancel.Invoke(asyncOp, null);
            MethodInfo close = asyncOp.GetType().GetMethod("Close");
            if (close != null) close.Invoke(asyncOp, null);
        }
        catch (Exception) { }
    }

    static object StreamToWinRtRas(MemoryStream ms)
    {
        Type ext = Type.GetType("System.IO.WindowsRuntimeStreamExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
        if (ext == null) return null;
        MethodInfo m = ext.GetMethod("AsRandomAccessStream", new Type[] { typeof(Stream) });
        if (m == null) return null;
        return m.Invoke(null, new object[] { ms });
    }

    static void DisposeIfPossible(object obj)
    {
        IDisposable d = obj as IDisposable;
        if (d != null)
        {
            try { d.Dispose(); }
            catch (Exception) { }
        }
    }
}

public sealed class OcrCoordinator
{
    readonly IOcrBackend tier1;
    readonly IOcrPackLocator locator;
    readonly object sync = new object();
    IOcrBackend tier2;
    int latestRequestId;
    int uiLangId;

    public OcrCoordinator(IOcrBackend tier1, IOcrBackend tier2 = null, IOcrPackLocator locator = null, int uiLangId = 0)
    {
        this.tier1 = tier1 ?? new WinRtOcrBackend(uiLangId);
        this.tier2 = tier2;
        this.locator = locator;
        this.uiLangId = uiLangId;
    }

    public int LatestRequestId { get { return Thread.VolatileRead(ref latestRequestId); } }
    public IOcrBackend Tier1Backend { get { return tier1; } }
    public IOcrPackLocator PackLocator { get { return locator; } }

    public IOcrBackend Tier2Backend
    {
        get { lock (sync) { return tier2; } }
    }

    public int UiLangId
    {
        get { return uiLangId; }
        set
        {
            uiLangId = value;
            WinRtOcrBackend w = tier1 as WinRtOcrBackend;
            if (w != null) w.UiLangId = value;
        }
    }

    public void SetTier2Backend(IOcrBackend backend)
    {
        lock (sync) { tier2 = backend; }
    }

    public int NextRequestId()
    {
        return Interlocked.Increment(ref latestRequestId);
    }

    public bool IsCurrentRequest(int requestId)
    {
        return Thread.VolatileRead(ref latestRequestId) == requestId;
    }

    public void CancelPending()
    {
        Interlocked.Increment(ref latestRequestId);
    }

    public OcrPackStatus GetPackStatus()
    {
        if (locator != null)
        {
            try { return locator.GetStatus(); }
            catch (Exception) { }
        }
        return OcrPackStatus.CreateDefaultPaths();
    }

    public OcrPackStatus RescanPack()
    {
        if (locator != null)
        {
            try { return locator.Rescan(); }
            catch (Exception) { }
        }
        return OcrPackStatus.CreateDefaultPaths();
    }

    public string OpenOcrFolder()
    {
        if (locator != null)
        {
            try { return locator.OpenOcrFolder(); }
            catch (Exception) { }
        }
        return OpenDefaultOcrFolder();
    }

    public static string OpenDefaultOcrFolder()
    {
        string portable = OcrPackStatus.GetPortableFolderPath();
        string local = OcrPackStatus.GetLocalAppDataFolderPath();
        string target = TryCreateWritableFolder(portable) ? portable : local;
        try { Directory.CreateDirectory(target); }
        catch (Exception) { }
        try { Process.Start("explorer.exe", "\"" + target + "\""); }
        catch (Exception) { }
        return target;
    }

    static bool TryCreateWritableFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            string probe = Path.Combine(path, ".write_probe_" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public OcrDocumentResult Recognize(Bitmap sourceImage, OcrLangMode mode)
    {
        int reqId = NextRequestId();
        return Recognize(sourceImage, mode, reqId);
    }

    public OcrDocumentResult Recognize(Bitmap sourceImage, OcrLangMode mode, int requestId)
    {
        IOcrBackend activeTier2;
        lock (sync) { activeTier2 = tier2; }

        OcrDocumentResult res = null;
        if (activeTier2 != null && activeTier2.IsAvailable)
        {
            try
            {
                res = activeTier2.Recognize(sourceImage, mode, requestId);
            }
            catch (Exception ex)
            {
                res = new OcrDocumentResult
                {
                    RequestId = requestId,
                    TierUsed = OcrTierKind.Tier2NeuralOffline,
                    BackendDisplayName = activeTier2.DisplayName,
                    LanguageMode = mode,
                    ErrorMessage = ex.Message
                };
            }

            // Graceful fallback to Tier 1 if Tier 2 errors with no extracted text
            if (res != null && !res.HasText && !string.IsNullOrEmpty(res.ErrorMessage) && tier1 != null && tier1.IsAvailable)
            {
                string tier2Err = res.ErrorMessage;
                OcrDocumentResult fb = tier1.Recognize(sourceImage, mode, requestId);
                if (fb != null)
                {
                    fb.SuggestTier2Pack = true;
                    // Always surface Tier 2 load/worker failure even in Vietnamese mode so users see the real cause.
                    fb.WarningBanner = tier2Err;
                    res = fb;
                }
            }
            else if (res != null && !res.HasText && tier1 != null && tier1.IsAvailable)
            {
                OcrDocumentResult fb = tier1.Recognize(sourceImage, mode, requestId);
                if (fb != null && fb.HasText) res = fb;
            }
        }

        if (res == null)
        {
            if (tier1 != null)
            {
                res = tier1.Recognize(sourceImage, mode, requestId);
            }
            else
            {
                res = new OcrDocumentResult
                {
                    RequestId = requestId,
                    TierUsed = OcrTierKind.Tier1WinRt,
                    LanguageMode = mode,
                    ErrorMessage = "No OCR backend configured."
                };
            }
        }

        if (res.TierUsed == OcrTierKind.Tier1WinRt && locator != null)
        {
            OcrPackStatus status = GetPackStatus();
            SnipUiStrings ui = SnipUiStrings.ForLang(uiLangId);
            if (!string.IsNullOrEmpty(status.IntegrityError))
            {
                res.SuggestTier2Pack = true;
                res.WarningBanner = string.Format(ui.OcrPackCorruptFormat, status.IntegrityError);
            }
            else if (!status.IsInstalled && mode == OcrLangMode.Vietnamese)
            {
                res.SuggestTier2Pack = true;
                if (string.IsNullOrEmpty(res.WarningBanner))
                    res.WarningBanner = ui.OcrTier2PromptVi;
            }
        }

        OcrPostProcessor.NormalizeDocument(res);
        res.RequestId = requestId;
        return res;
    }

    // Takes ownership of bitmapClone and ALWAYS disposes it safely.
    public int RecognizeAsync(Bitmap bitmapClone, OcrLangMode mode, Action<OcrDocumentResult> onCompleted, Control marshalTarget = null)
    {
        int reqId = Interlocked.Increment(ref latestRequestId);
        if (bitmapClone == null)
        {
            if (onCompleted != null)
            {
                OcrDocumentResult emptyRes = new OcrDocumentResult
                {
                    RequestId = reqId,
                    LanguageMode = mode,
                    ErrorMessage = "Empty source image."
                };
                DeliverIfCurrent(reqId, emptyRes, onCompleted, marshalTarget);
            }
            return reqId;
        }

        ThreadPool.QueueUserWorkItem(delegate
        {
            OcrDocumentResult res = null;
            try
            {
                if (Thread.VolatileRead(ref latestRequestId) != reqId) return;
                res = Recognize(bitmapClone, mode, reqId);
            }
            catch (Exception ex)
            {
                res = new OcrDocumentResult
                {
                    RequestId = reqId,
                    LanguageMode = mode,
                    ErrorMessage = ex.Message
                };
            }
            finally
            {
                try { bitmapClone.Dispose(); }
                catch (Exception) { }
            }

            if (res == null || onCompleted == null) return;
            if (Thread.VolatileRead(ref latestRequestId) != reqId) return;

            DeliverIfCurrent(reqId, res, onCompleted, marshalTarget);
        });

        return reqId;
    }

    void DeliverIfCurrent(int reqId, OcrDocumentResult res, Action<OcrDocumentResult> onCompleted, Control marshalTarget)
    {
        if (Thread.VolatileRead(ref latestRequestId) != reqId) return;
        if (marshalTarget != null)
        {
            try
            {
                if (marshalTarget.IsDisposed || !marshalTarget.IsHandleCreated) return;
                marshalTarget.BeginInvoke(new Action(delegate
                {
                    if (marshalTarget.IsDisposed) return;
                    if (Thread.VolatileRead(ref latestRequestId) != reqId) return;
                    onCompleted(res);
                }));
            }
            catch (Exception) { }
        }
        else
        {
            if (Thread.VolatileRead(ref latestRequestId) != reqId) return;
            onCompleted(res);
        }
    }

    public static void RunSelfTest()
    {
        OcrCoreSelfTest.Run();
    }
}

public static class QuickTranslateClient
{
    static readonly int[] defaultTranslateSeqSlot = new int[1];

    public static bool CanSendNetworkRequest(OcrTranslationConfig config)
    {
        return config != null && config.UserConsented;
    }

    public static bool EnsureUserConsent(IWin32Window owner, OcrTranslationConfig config, int uiLangId, SnipThemePalette palette = null, float dpi = 1f)
    {
        if (config == null) return false;
        if (config.UserConsented) return true;

        SnipThemePalette pal = palette ?? SnipThemePalette.Create(SnipThemePalette.DetectSystemDarkTheme(), 0);
        using (TranslateConsentDialog dlg = new TranslateConsentDialog(config, uiLangId, pal, dpi))
        {
            DialogResult dr = (owner != null) ? dlg.ShowDialog(owner) : dlg.ShowDialog();
            if (dr == DialogResult.OK)
            {
                config.UserConsented = true;
                config.CustomEndpointUrl = dlg.CustomEndpointUrl;
                config.ApiKey = dlg.ApiKey;
                config.TargetLangCode = dlg.TargetLangCode;
                return true;
            }
        }
        return false;
    }

    public static OcrDocumentResult TranslateDocument(OcrDocumentResult sourceDoc, OcrTranslationConfig config, int uiLangId, out string errorMsg)
    {
        errorMsg = null;
        if (sourceDoc == null || !sourceDoc.HasText)
        {
            errorMsg = SnipUiStrings.ForLang(uiLangId).OcrNoTextFound;
            return sourceDoc;
        }
        if (!CanSendNetworkRequest(config))
        {
            errorMsg = "Translation requires explicit user opt-in consent.";
            return null;
        }

        string targetLang = string.IsNullOrWhiteSpace(config.TargetLangCode)
            ? OcrTranslationConfig.DefaultTargetForUiLang(uiLangId)
            : config.TargetLangCode.Trim();

        List<string> sourceLines = new List<string>();
        if (sourceDoc.Lines != null && sourceDoc.Lines.Count > 0)
        {
            for (int i = 0; i < sourceDoc.Lines.Count; i++)
                sourceLines.Add(sourceDoc.Lines[i].Text ?? "");
        }
        else
        {
            string norm = OcrPostProcessor.NormalizeUnicode(sourceDoc.FullText);
            string[] split = norm.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            for (int i = 0; i < split.Length; i++) sourceLines.Add(split[i]);
        }

        string joined = string.Join("\n", sourceLines.ToArray());
        int timeoutMs = (config.TimeoutMs >= 3000 && config.TimeoutMs <= 30000) ? config.TimeoutMs : 12000;

        string translatedJoined;
        try
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            if (!string.IsNullOrWhiteSpace(config.CustomEndpointUrl))
                translatedJoined = CallCustomEndpoint(config.CustomEndpointUrl.Trim(), config.ApiKey, joined, targetLang, timeoutMs);
            else
                translatedJoined = CallPublicTranslateEndpoint(joined, targetLang, timeoutMs);
        }
        catch (Exception ex)
        {
            errorMsg = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
            return null;
        }

        string cleanTrans = OcrPostProcessor.NormalizeUnicode(translatedJoined ?? "").Trim();
        string[] transLines = cleanTrans.Split(new string[] { "\r\n" }, StringSplitOptions.None);

        OcrDocumentResult updated = CloneDocumentWithTranslation(sourceDoc, transLines, cleanTrans);
        return updated;
    }

    public static int TranslateDocumentAsync(
        OcrDocumentResult sourceDoc,
        OcrTranslationConfig config,
        int uiLangId,
        Action<OcrDocumentResult, string> onCompleted,
        Control marshalTarget = null,
        int[] seqSlot = null)
    {
        int[] slot = (seqSlot != null && seqSlot.Length > 0) ? seqSlot : defaultTranslateSeqSlot;
        int seq = Interlocked.Increment(ref slot[0]);
        if (!CanSendNetworkRequest(config))
        {
            if (onCompleted != null)
                DeliverTranslation(slot, seq, null, "Translation requires explicit user opt-in consent.", onCompleted, marshalTarget);
            return seq;
        }

        OcrTranslationConfig cfgCopy = config.Clone();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string err;
            OcrDocumentResult res = TranslateDocument(sourceDoc, cfgCopy, uiLangId, out err);
            if (onCompleted != null)
                DeliverTranslation(slot, seq, res, err, onCompleted, marshalTarget);
        });
        return seq;
    }

    static void DeliverTranslation(int[] slot, int seq, OcrDocumentResult res, string err, Action<OcrDocumentResult, string> onCompleted, Control marshalTarget)
    {
        if (Thread.VolatileRead(ref slot[0]) != seq) return;
        if (marshalTarget != null)
        {
            try
            {
                if (marshalTarget.IsDisposed || !marshalTarget.IsHandleCreated) return;
                marshalTarget.BeginInvoke(new Action(delegate
                {
                    if (marshalTarget.IsDisposed) return;
                    if (Thread.VolatileRead(ref slot[0]) != seq) return;
                    onCompleted(res, err);
                }));
            }
            catch (Exception) { }
        }
        else
        {
            if (Thread.VolatileRead(ref slot[0]) != seq) return;
            onCompleted(res, err);
        }
    }

    static OcrDocumentResult CloneDocumentWithTranslation(OcrDocumentResult src, string[] transLines, string fullTrans)
    {
        OcrDocumentResult copy = new OcrDocumentResult
        {
            RequestId = src.RequestId,
            TierUsed = src.TierUsed,
            BackendKind = src.BackendKind,
            BackendDisplayName = src.BackendDisplayName,
            LanguageMode = src.LanguageMode,
            DetectedLanguageTag = src.DetectedLanguageTag,
            FullText = src.FullText,
            TranslatedFullText = fullTrans,
            WarningBanner = src.WarningBanner,
            SuggestTier2Pack = src.SuggestTier2Pack,
            ErrorMessage = src.ErrorMessage,
            ElapsedMs = src.ElapsedMs,
            SourceWidth = src.SourceWidth,
            SourceHeight = src.SourceHeight
        };

        if (src.Lines != null)
        {
            for (int i = 0; i < src.Lines.Count; i++)
            {
                OcrLineBox sl = src.Lines[i];
                OcrLineBox nl = new OcrLineBox
                {
                    Text = sl.Text,
                    ImageRect = sl.ImageRect,
                    Confidence = sl.Confidence,
                    TranslatedText = (i < transLines.Length) ? transLines[i] : ""
                };
                if (sl.Words != null)
                {
                    for (int w = 0; w < sl.Words.Count; w++)
                    {
                        OcrWordBox sw = sl.Words[w];
                        nl.Words.Add(new OcrWordBox { Text = sw.Text, ImageRect = sw.ImageRect, Confidence = sw.Confidence });
                    }
                }
                copy.Lines.Add(nl);
            }
        }
        return copy;
    }

    static string CallPublicTranslateEndpoint(string text, string targetLang, int timeoutMs)
    {
        string url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl="
            + Uri.EscapeDataString(targetLang)
            + "&dt=t";

        using (HttpClient hc = new HttpClient { Timeout = TimeSpan.FromMilliseconds(timeoutMs) })
        {
            hc.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "MyCursorPet-OCR/2.0");
            // In the body, not the address: a long page would exceed the length servers accept for a URL.
            var form = new StringContent("q=" + Uri.EscapeDataString(text).Replace("%20", "+"), Encoding.UTF8, "application/x-www-form-urlencoded");
            HttpResponseMessage resp = hc.PostAsync(url, form).Result;
            resp.EnsureSuccessStatusCode();
            string body = resp.Content.ReadAsStringAsync().Result;
            return ParseGoogleTranslateResponse(body);
        }
    }

    static string CallCustomEndpoint(string endpointUrl, string apiKey, string text, string targetLang, int timeoutMs)
    {
        Uri uri;
        if (!Uri.TryCreate(endpointUrl, UriKind.Absolute, out uri))
            throw new InvalidOperationException("Invalid translation endpoint URL.");
        bool isLocal = string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase);
        if (!string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase) && !isLocal)
            throw new InvalidOperationException("Custom translation endpoint must use HTTPS (or localhost).");

        using (HttpClient hc = new HttpClient { Timeout = TimeSpan.FromMilliseconds(timeoutMs) })
        {
            if (!string.IsNullOrWhiteSpace(apiKey))
                hc.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "Bearer " + apiKey.Trim());

            bool isOpenAi = endpointUrl.IndexOf("chat/completions", StringComparison.OrdinalIgnoreCase) >= 0;
            string payload;
            if (isOpenAi)
            {
                string sys = "Translate every line to " + targetLang + ". Return ONLY the translated lines in exact line order, no commentary.";
                payload = "{\"model\":\"gpt-4o-mini\",\"temperature\":0.1,\"messages\":[{\"role\":\"system\",\"content\":"
                    + JsonEscapeString(sys) + "},{\"role\":\"user\",\"content\":" + JsonEscapeString(text) + "}]}";
            }
            else
            {
                payload = "{\"q\":" + JsonEscapeString(text) + ",\"source\":\"auto\",\"target\":" + JsonEscapeString(targetLang) + "}";
            }

            using (StringContent content = new StringContent(payload, Encoding.UTF8, "application/json"))
            {
                HttpResponseMessage resp = hc.PostAsync(uri, content).Result;
                resp.EnsureSuccessStatusCode();
                string body = resp.Content.ReadAsStringAsync().Result;
                string extracted;
                if (isOpenAi && TryExtractOpenAiContent(body, out extracted))
                    return extracted;
                if (TryExtractJsonStringField(body, "translatedText", out extracted)
                    || TryExtractJsonStringField(body, "translation", out extracted)
                    || TryExtractJsonStringField(body, "text", out extracted))
                    return extracted;
                throw new InvalidDataException("Unrecognized translation JSON response.");
            }
        }
    }

    public static string JsonEscapeString(string s)
    {
        if (s == null) return "\"\"";
        StringBuilder sb = new StringBuilder(s.Length + 8);
        sb.Append('"');
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20)
                        sb.AppendFormat(CultureInfo.InvariantCulture, "\\u{0:x4}", (int)c);
                    else
                        sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }

    public static string ParseGoogleTranslateResponse(string json)
    {
        if (string.IsNullOrEmpty(json)) return "";
        // Format: [[["translated segment","source segment",...], ...], ...]
        int idx = 0;
        SkipWs(json, ref idx);
        if (idx >= json.Length || json[idx] != '[') return "";
        idx++;
        SkipWs(json, ref idx);
        if (idx >= json.Length || json[idx] != '[') return "";
        idx++;

        StringBuilder sb = new StringBuilder();
        while (idx < json.Length)
        {
            SkipWs(json, ref idx);
            if (idx >= json.Length || json[idx] == ']') break;
            if (json[idx] == ',') { idx++; continue; }
            if (json[idx] != '[') break;
            idx++;
            SkipWs(json, ref idx);
            string seg;
            if (idx < json.Length && json[idx] == '"' && TryReadJsonString(json, ref idx, out seg))
                sb.Append(seg);
            // Skip remainder of inner tuple [...]
            int depth = 1;
            while (idx < json.Length && depth > 0)
            {
                if (json[idx] == '"') { string dummy; TryReadJsonString(json, ref idx, out dummy); continue; }
                if (json[idx] == '[') depth++;
                else if (json[idx] == ']') depth--;
                idx++;
            }
        }
        return sb.ToString();
    }

    public static bool TryExtractOpenAiContent(string json, out string content)
    {
        content = null;
        if (string.IsNullOrEmpty(json)) return false;
        int choicesIdx = json.IndexOf("\"choices\"", StringComparison.Ordinal);
        string slice = choicesIdx >= 0 ? json.Substring(choicesIdx) : json;
        return TryExtractJsonStringField(slice, "content", out content);
    }

    public static bool TryExtractJsonStringField(string json, string fieldName, out string value)
    {
        value = null;
        if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(fieldName)) return false;
        string needle = "\"" + fieldName + "\"";
        int pos = 0;
        while (pos < json.Length)
        {
            int hit = json.IndexOf(needle, pos, StringComparison.Ordinal);
            if (hit < 0) return false;
            int idx = hit + needle.Length;
            SkipWs(json, ref idx);
            if (idx < json.Length && json[idx] == ':')
            {
                idx++;
                SkipWs(json, ref idx);
                if (idx < json.Length && json[idx] == '"')
                    return TryReadJsonString(json, ref idx, out value);
            }
            pos = hit + needle.Length;
        }
        return false;
    }

    static void SkipWs(string s, ref int idx)
    {
        while (idx < s.Length && char.IsWhiteSpace(s[idx])) idx++;
    }

    static bool TryReadJsonString(string s, ref int idx, out string result)
    {
        result = null;
        if (idx >= s.Length || s[idx] != '"') return false;
        idx++;
        StringBuilder sb = new StringBuilder();
        while (idx < s.Length)
        {
            char c = s[idx++];
            if (c == '"')
            {
                result = sb.ToString();
                return true;
            }
            if (c == '\\' && idx < s.Length)
            {
                char esc = s[idx++];
                switch (esc)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (idx + 4 <= s.Length)
                        {
                            int code;
                            if (int.TryParse(s.Substring(idx, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                            {
                                sb.Append((char)code);
                                idx += 4;
                            }
                        }
                        break;
                    default: sb.Append(esc); break;
                }
            }
            else
            {
                sb.Append(c);
            }
        }
        return false;
    }

    sealed class TranslateConsentDialog : Form
    {
        readonly TextBox txtEndpoint;
        readonly TextBox txtApiKey;
        readonly ComboBox cmbTarget;
        readonly Font fTitle, fBody, fSmall, fBtn;

        public string CustomEndpointUrl { get { return (txtEndpoint.Text ?? "").Trim(); } }
        public string ApiKey { get { return (txtApiKey.Text ?? "").Trim(); } }
        public string TargetLangCode
        {
            get
            {
                int idx = cmbTarget.SelectedIndex;
                return (idx >= 0 && idx < Locale.Codes.Length) ? Locale.Codes[idx] : "en";
            }
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

        readonly bool isDarkTheme;
        readonly SnipThemePalette dlgPalette;

        public TranslateConsentDialog(OcrTranslationConfig config, int uiLangId, SnipThemePalette pal, float dpi)
        {
            float d = Math.Max(1f, Math.Min(2.5f, dpi));
            SnipUiStrings ui = SnipUiStrings.ForLang(uiLangId);
            isDarkTheme = pal != null && pal.IsDark;
            dlgPalette = pal;

            Text = ui.TranslateConfirmTitle;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = pal.PanelBg;
            ForeColor = pal.TextPrimary;
            ClientSize = new Size(S(468, d), S(296, d));

            fTitle = new Font(ui.FontFamily, 14f * d, FontStyle.Bold, GraphicsUnit.Pixel);
            fBody = new Font(ui.FontFamily, 12.5f * d, FontStyle.Regular, GraphicsUnit.Pixel);
            fSmall = new Font(ui.FontFamily, 11.5f * d, FontStyle.Regular, GraphicsUnit.Pixel);
            fBtn = new Font(ui.FontFamily, 12.5f * d, FontStyle.Bold, GraphicsUnit.Pixel);

            int pad = S(18, d);
            int innerW = ClientSize.Width - pad * 2;

            Label lblTitle = new Label
            {
                Text = ui.TranslateConfirmTitle,
                UseMnemonic = false,
                Font = fTitle,
                ForeColor = pal.TextPrimary,
                BackColor = Color.Transparent,
                Bounds = new Rectangle(pad, S(16, d), innerW, S(24, d))
            };

            Label lblBody = new Label
            {
                Text = ui.TranslateConfirmBody,
                UseMnemonic = false,
                Font = fBody,
                ForeColor = pal.TextMuted,
                BackColor = Color.Transparent,
                Bounds = new Rectangle(pad, S(46, d), innerW, S(56, d))
            };

            Label lblTarget = new Label
            {
                Text = ui.TranslateResultLabel + ":",
                UseMnemonic = false,
                Font = fSmall,
                ForeColor = pal.TextPrimary,
                BackColor = Color.Transparent,
                Bounds = new Rectangle(pad, S(112, d), S(124, d), S(22, d))
            };

            cmbTarget = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = S(20, d),
                Font = fSmall,
                BackColor = pal.PanelSubtleBg,
                ForeColor = pal.TextPrimary,
                Bounds = new Rectangle(pad + S(128, d), S(108, d), innerW - S(128, d), S(26, d))
            };
            cmbTarget.DrawItem += delegate(object s, DrawItemEventArgs e)
            {
                if (e.Index < 0) return;
                bool sel = (e.State & DrawItemState.Selected) != 0;
                Color bg = sel ? dlgPalette.ActiveBg : dlgPalette.PanelSubtleBg;
                Color fg = sel ? dlgPalette.ActiveIcon : dlgPalette.TextPrimary;
                using (SolidBrush br = new SolidBrush(bg))
                    e.Graphics.FillRectangle(br, e.Bounds);
                string itemText = cmbTarget.Items[e.Index] != null ? cmbTarget.Items[e.Index].ToString() : "";
                TextRenderer.DrawText(e.Graphics, itemText, fSmall, e.Bounds, fg, bg,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            };
            for (int i = 0; i < Locale.Count; i++)
                cmbTarget.Items.Add(Locale.NativeNames[i] + " (" + Locale.Codes[i] + ")");
            string curTarget = string.IsNullOrWhiteSpace(config.TargetLangCode)
                ? OcrTranslationConfig.DefaultTargetForUiLang(uiLangId)
                : config.TargetLangCode;
            int selIdx = 0;
            for (int i = 0; i < Locale.Codes.Length; i++)
                if (string.Equals(Locale.Codes[i], curTarget, StringComparison.OrdinalIgnoreCase)) selIdx = i;
            cmbTarget.SelectedIndex = selIdx;

            Label lblEp = new Label
            {
                Text = ui.TranslateEndpointLabel,
                UseMnemonic = false,
                Font = fSmall,
                ForeColor = pal.TextMuted,
                BackColor = Color.Transparent,
                Bounds = new Rectangle(pad, S(144, d), innerW, S(20, d))
            };

            txtEndpoint = new TextBox
            {
                Font = fSmall,
                BackColor = pal.PanelSubtleBg,
                ForeColor = pal.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                Text = config.CustomEndpointUrl ?? "",
                Bounds = new Rectangle(pad, S(166, d), innerW, S(24, d))
            };

            Label lblKey = new Label
            {
                Text = ui.TranslateApiKeyLabel,
                UseMnemonic = false,
                Font = fSmall,
                ForeColor = pal.TextMuted,
                BackColor = Color.Transparent,
                Bounds = new Rectangle(pad, S(196, d), innerW, S(20, d))
            };

            txtApiKey = new TextBox
            {
                Font = fSmall,
                BackColor = pal.PanelSubtleBg,
                ForeColor = pal.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                UseSystemPasswordChar = true,
                Text = config.ApiKey ?? "",
                Bounds = new Rectangle(pad, S(218, d), innerW, S(24, d))
            };

            int btnY = S(252, d);
            int btnH = S(32, d);
            int allowW = S(176, d);
            int cancelW = S(96, d);

            Button btnAllow = new Button
            {
                Text = ui.TranslateAllowBtn,
                UseMnemonic = false,
                Font = fBtn,
                FlatStyle = FlatStyle.Flat,
                BackColor = pal.IsDark ? pal.Accent : pal.ActiveIcon,
                ForeColor = pal.IsDark ? Color.FromArgb(30, 21, 13) : Color.White,
                DialogResult = DialogResult.OK,
                Bounds = new Rectangle(ClientSize.Width - pad - allowW, btnY, allowW, btnH)
            };
            btnAllow.FlatAppearance.BorderSize = 0;

            Button btnCancel = new Button
            {
                Text = ui.TranslateCancelBtn,
                UseMnemonic = false,
                Font = fSmall,
                FlatStyle = FlatStyle.Flat,
                BackColor = pal.PanelSubtleBg,
                ForeColor = pal.TextPrimary,
                DialogResult = DialogResult.Cancel,
                Bounds = new Rectangle(btnAllow.Left - S(10, d) - cancelW, btnY, cancelW, btnH)
            };
            btnCancel.FlatAppearance.BorderColor = pal.PanelBorder;
            btnCancel.FlatAppearance.BorderSize = 1;

            AcceptButton = btnAllow;
            CancelButton = btnCancel;
            Controls.AddRange(new Control[] { lblTitle, lblBody, lblTarget, cmbTarget, lblEp, txtEndpoint, lblKey, txtApiKey, btnCancel, btnAllow });
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = isDarkTheme ? 1 : 0;
                if (DwmSetWindowAttribute(Handle, 20, ref dark, 4) != 0)
                    DwmSetWindowAttribute(Handle, 19, ref dark, 4);
            }
            catch (Exception) { }
        }

        static int S(float v, float dpi) { return (int)Math.Round(v * dpi); }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                fTitle.Dispose();
                fBody.Dispose();
                fSmall.Dispose();
                fBtn.Dispose();
            }
        }
    }
}

public static class OcrCoreSelfTest
{
    sealed class MockDelayedBackend : IOcrBackend
    {
        public OcrTierKind Tier { get { return OcrTierKind.Tier1WinRt; } }
        public OcrPackBackendKind BackendKind { get { return OcrPackBackendKind.None; } }
        public string DisplayName { get { return "MockDelayed"; } }
        public bool IsAvailable { get { return true; } }

        public OcrDocumentResult Recognize(Bitmap sourceImage, OcrLangMode mode, int requestId)
        {
            if (requestId == 1) Thread.Sleep(240);
            else Thread.Sleep(15);

            return new OcrDocumentResult
            {
                RequestId = requestId,
                TierUsed = OcrTierKind.Tier1WinRt,
                BackendDisplayName = DisplayName,
                LanguageMode = mode,
                FullText = "REQ_" + requestId
            };
        }
    }

    public static void Run()
    {
        // 1. CJK space cleanup + Vietnamese NFD->NFC + CRLF
        OcrPostProcessor.RunSelfTest();

        // 2. Dark-mode #181820 contrast boost >= 2.5x, zero white border, inverse BoundingRect <= 1.5px
        OcrImagePreprocessor.RunSelfTest();

        // 3. GD5 race-condition test: slow request #1 (240ms) vs fast request #2 (15ms) -> ONLY #2 delivered
        OcrCoordinator coord = new OcrCoordinator(new MockDelayedBackend(), null, null, 0);
        List<int> receivedIds = new List<int>();
        List<string> receivedTexts = new List<string>();
        ManualResetEvent done2 = new ManualResetEvent(false);

        Bitmap b1 = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        Bitmap b2 = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        try
        {
            coord.RecognizeAsync(b1, OcrLangMode.Auto, delegate(OcrDocumentResult r)
            {
                lock (receivedIds)
                {
                    receivedIds.Add(r.RequestId);
                    receivedTexts.Add(r.FullText);
                }
            }, null);

            Thread.Sleep(25); // Ensure request #1 is already mid-flight inside Recognize()

            coord.RecognizeAsync(b2, OcrLangMode.Auto, delegate(OcrDocumentResult r)
            {
                lock (receivedIds)
                {
                    receivedIds.Add(r.RequestId);
                    receivedTexts.Add(r.FullText);
                }
                done2.Set();
            }, null);

            if (!done2.WaitOne(3000))
                throw new TimeoutException("GD5 self-test timed out waiting for fast request #2.");
            Thread.Sleep(320); // Wait past slow request #1 completion to confirm it was strictly dropped

            lock (receivedIds)
            {
                if (receivedIds.Count != 1 || receivedIds[0] != 2 || receivedTexts[0] != "REQ_2")
                    throw new InvalidOperationException("GD5 stale result leak! Count=" + receivedIds.Count);
            }
        }
        finally
        {
            done2.Dispose();
        }

        // 4. QuickTranslateClient strict opt-in privacy guard & JSON parsing
        OcrTranslationConfig noConsent = new OcrTranslationConfig { UserConsented = false };
        if (QuickTranslateClient.CanSendNetworkRequest(noConsent))
            throw new InvalidOperationException("QuickTranslateClient allowed network call without consent.");
        string tErr;
        OcrDocumentResult dummyDoc = new OcrDocumentResult { FullText = "Hello world" };
        OcrDocumentResult blocked = QuickTranslateClient.TranslateDocument(dummyDoc, noConsent, 0, out tErr);
        if (blocked != null || string.IsNullOrEmpty(tErr))
            throw new InvalidOperationException("QuickTranslateClient failed to block unconsented translation.");

        string parsedG = QuickTranslateClient.ParseGoogleTranslateResponse("[[[\"Xin chào thế giới\",\"Hello world\",null,null,1]],null,\"en\"]");
        if (parsedG != "Xin chào thế giới")
            throw new InvalidOperationException("Google Translate JSON parser failed: " + parsedG);

        string parsedAi;
        if (!QuickTranslateClient.TryExtractOpenAiContent("{\"choices\":[{\"message\":{\"content\":\"Dòng 1\\nDòng 2\"}}]}", out parsedAi)
            || parsedAi != "Dòng 1\nDòng 2")
            throw new InvalidOperationException("OpenAI JSON parser failed.");

        // 5. Real Tier 1 WinRtOcrBackend smoke test + Vietnamese language routing safety
        WinRtOcrBackend winRt = new WinRtOcrBackend(0);
        if (winRt.IsAvailable)
        {
            using (Bitmap enBmp = new Bitmap(360, 96, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(enBmp))
                {
                    g.Clear(Color.FromArgb(24, 24, 32)); // Test real WinRT on dark-mode image!
                    using (Font f = new Font("Segoe UI", 28f, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(228, 232, 240)))
                        g.DrawString("MYCURSORPET 2026", f, br, 18f, 24f);
                }

                OcrDocumentResult enRes = winRt.Recognize(enBmp, OcrLangMode.English, 10);
                if (!string.IsNullOrEmpty(enRes.ErrorMessage))
                    throw new InvalidOperationException("WinRtOcrBackend English error: " + enRes.ErrorMessage);
                if (enRes.FullText.IndexOf("2026", StringComparison.OrdinalIgnoreCase) < 0)
                    throw new InvalidOperationException("WinRtOcrBackend dark-mode read missed '2026': '" + enRes.FullText + "'");
                if (enRes.Lines.Count == 0 || enRes.Lines[0].Words.Count == 0 || enRes.Lines[0].Words[0].ImageRect.Width <= 0f)
                    throw new InvalidOperationException("WinRtOcrBackend missing mapped word BoundingRects.");

                // Vietnamese mode on Tier 1 must NEVER route to zh-Hans-CN and must set SuggestTier2Pack = true
                OcrDocumentResult viRes = winRt.Recognize(enBmp, OcrLangMode.Vietnamese, 11);
                if (!viRes.DetectedLanguageTag.StartsWith("vi", StringComparison.OrdinalIgnoreCase))
                {
                    if (viRes.DetectedLanguageTag.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("WinRtOcrBackend routed Vietnamese into Chinese engine: " + viRes.DetectedLanguageTag);
                    if (!viRes.SuggestTier2Pack || string.IsNullOrEmpty(viRes.WarningBanner))
                        throw new InvalidOperationException("WinRtOcrBackend Vietnamese fallback missing SuggestTier2Pack / WarningBanner.");
                }
            }
        }

        // 6. Live OcrInteractiveForm Font / Theme / Empty-State / Ctrl+1..4 regression suite
        OcrInteractiveForm.RunUiLifecycleSelfTest();
    }
}
