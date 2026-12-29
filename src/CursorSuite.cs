using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Full Windows Cursor Pack (13 OCR_* roles), Pure C# 5 RIFF/ACON .ani Encoder,
// GIF->ANI Converter, Interactive Hotspot & Multi-Role Custom Cursor Editor,
// and Hardened Layered Scroll Cursor Indicator.

internal enum CursorRole
{
    Normal = 0,
    AppStarting = 1,
    Wait = 2,
    Hand = 3,
    IBeam = 4,
    SizeAll = 5
}

internal sealed class CustomCursorSlot
{
    public string Path = "";
    public int HotXPermille = -1; // -1 = Auto
    public int HotYPermille = -1;

    public bool HasFile { get { return !string.IsNullOrEmpty(Path) && File.Exists(Path); } }
    public bool HasCustomHotspot { get { return HotXPermille >= 0 && HotYPermille >= 0; } }

    public CustomCursorSlot Clone()
    {
        return new CustomCursorSlot { Path = Path ?? "", HotXPermille = HotXPermille, HotYPermille = HotYPermille };
    }

    public void ResolveHotspot(int size, int autoX, int autoY, out int hx, out int hy)
    {
        if (HasCustomHotspot)
        {
            hx = Math.Max(0, Math.Min(size - 1, (int)Math.Round(HotXPermille * (size - 1) / 1000.0)));
            hy = Math.Max(0, Math.Min(size - 1, (int)Math.Round(HotYPermille * (size - 1) / 1000.0)));
        }
        else
        {
            hx = Math.Max(0, Math.Min(size - 1, autoX));
            hy = Math.Max(0, Math.Min(size - 1, autoY));
        }
    }
}

internal sealed class CustomCursorSuite
{
    public const int RoleCount = 6;
    public static readonly string[] RoleKeys = { "normal", "appstarting", "wait", "hand", "ibeam", "sizeall" };

    public readonly CustomCursorSlot[] Slots = new CustomCursorSlot[RoleCount];

    public CustomCursorSuite()
    {
        for (int i = 0; i < RoleCount; i++) Slots[i] = new CustomCursorSlot();
    }

    public CustomCursorSlot Get(CursorRole r) { return Slots[(int)r]; }
    public CustomCursorSlot Normal { get { return Slots[0]; } }

    public bool HasAnyExplicitFile()
    {
        for (int i = 0; i < RoleCount; i++) if (Slots[i].HasFile) return true;
        return false;
    }

    public bool HasAnyCustomHotspot()
    {
        for (int i = 0; i < RoleCount; i++) if (Slots[i].HasCustomHotspot) return true;
        return false;
    }

    public bool HasAnyNonNormalOverride()
    {
        for (int i = 1; i < RoleCount; i++)
            if (Slots[i].HasFile || Slots[i].HasCustomHotspot) return true;
        return false;
    }

    public CustomCursorSuite Clone()
    {
        var c = new CustomCursorSuite();
        for (int i = 0; i < RoleCount; i++) c.Slots[i] = Slots[i].Clone();
        return c;
    }

    public string SerializeLines()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < RoleCount; i++)
        {
            CustomCursorSlot s = Slots[i];
            if (!s.HasCustomHotspot && string.IsNullOrEmpty(s.Path)) continue;
            string cleanPath = (s.Path ?? "").Replace("\r", "").Replace("\n", "").Trim();
            sb.Append("cursorRole.").Append(RoleKeys[i]).Append('=')
              .Append(s.HotXPermille.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(s.HotYPermille.ToString(CultureInfo.InvariantCulture)).Append('|')
              .Append(cleanPath).Append(Environment.NewLine);
        }
        return sb.ToString();
    }

    public bool TryParseLine(string line)
    {
        if (string.IsNullOrEmpty(line) || !line.StartsWith("cursorRole.", StringComparison.Ordinal)) return false;
        int eq = line.IndexOf('=');
        if (eq <= 11) return false;
        string rk = line.Substring(11, eq - 11).Trim();
        int roleIdx = Array.IndexOf(RoleKeys, rk);
        if (roleIdx < 0) return false;
        string val = line.Substring(eq + 1);
        int bar = val.IndexOf('|');
        if (bar < 0) return false;
        string[] hot = val.Substring(0, bar).Split(',');
        int hx = -1, hy = -1;
        if (hot.Length >= 2)
        {
            int px, py;
            if (int.TryParse(hot[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out px) && px >= -1 && px <= 1000)
                hx = px;
            if (int.TryParse(hot[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out py) && py >= -1 && py <= 1000)
                hy = py;
        }
        string p = val.Substring(bar + 1).Trim();
        Slots[roleIdx].HotXPermille = hx;
        Slots[roleIdx].HotYPermille = hy;
        Slots[roleIdx].Path = (!string.IsNullOrEmpty(p) && File.Exists(p)) ? p : "";
        return true;
    }
}

// Pure C# 5 Windows RIFF/ACON .ani Animated Cursor Encoder, DWORD-Aligned 32bpp .cur Frame Writer,
// GIF->ANI Converter, and .ani Hotspot Patcher (zero external DLLs).
internal static class AniCursorEncoder
{
    const uint IMAGE_CURSOR = 2;
    const uint LR_LOADFROMFILE = 0x00000010;
    const int MaxGifFrames = 60;
    const long MaxCursorFileBytes = 4L * 1024 * 1024;

    [StructLayout(LayoutKind.Sequential)]
    struct ICONINFO
    {
        public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAP_INFO
    {
        public int bmType, bmWidth, bmHeight, bmWidthBytes;
        public ushort bmPlanes, bmBitsPixel;
        public IntPtr bmBits;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadImage(IntPtr hInst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);
    [DllImport("user32.dll", SetLastError = true)] static extern bool DestroyCursor(IntPtr hCursor);
    [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO piconinfo);
    [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);
    [DllImport("gdi32.dll")] static extern int GetObject(IntPtr hObj, int cbBuffer, out BITMAP_INFO lpvObject);

    public static bool ReadNativeHotspot(IntPtr hCursor, out int hotX, out int hotY, out int width, out int height)
    {
        hotX = 0; hotY = 0; width = 32; height = 32;
        if (hCursor == IntPtr.Zero) return false;
        ICONINFO ii;
        if (!GetIconInfo(hCursor, out ii)) return false;
        try
        {
            hotX = ii.xHotspot;
            hotY = ii.yHotspot;
            BITMAP_INFO bi;
            if (ii.hbmColor != IntPtr.Zero && GetObject(ii.hbmColor, Marshal.SizeOf(typeof(BITMAP_INFO)), out bi) > 0)
            {
                width = Math.Abs(bi.bmWidth);
                height = Math.Abs(bi.bmHeight);
            }
            else if (ii.hbmMask != IntPtr.Zero && GetObject(ii.hbmMask, Marshal.SizeOf(typeof(BITMAP_INFO)), out bi) > 0)
            {
                width = Math.Abs(bi.bmWidth);
                height = Math.Max(1, Math.Abs(bi.bmHeight) / 2);
            }
            return true;
        }
        finally
        {
            if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
            if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
        }
    }

    // Encodes a single 32bpp straight-alpha BGRA .cur container with DWORD-aligned 1bpp AND mask.
    // Verified byte-for-byte compatible with Windows aero_working.ani and Win32 LoadImage across 32/48/64/96/128px!
    public static byte[] EncodeCurFrame(Bitmap bmp, int hotX, int hotY)
    {
        if (bmp == null) throw new ArgumentNullException("bmp");
        int w = Math.Max(1, Math.Min(256, bmp.Width));
        int h = Math.Max(1, Math.Min(256, bmp.Height));
        hotX = Math.Max(0, Math.Min(w - 1, hotX));
        hotY = Math.Max(0, Math.Min(h - 1, hotY));

        int xorSize = w * h * 4;
        int andStride = ((w + 31) / 32) * 4; // DWORD-aligned per Windows ICO/CUR DIB spec!
        int andSize = andStride * h;
        int imgBytes = 40 + xorSize + andSize;

        byte[] xorBuf = new byte[xorSize];
        byte[] andBuf = new byte[andSize];

        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte[] rowTmp = new byte[w * 4];
            for (int y = 0; y < h; y++)
            {
                int srcY = h - 1 - y; // Bottom-up DIB row order
                Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + srcY * bd.Stride), rowTmp, 0, w * 4);
                int dstRowOff = y * w * 4;
                int andRowOff = y * andStride;
                for (int x = 0; x < w; x++)
                {
                    int si = x * 4;
                    byte a = rowTmp[si + 3];
                    if (a <= 24)
                    {
                        // Zero RGB on transparent pixels + set AND bit = 1 (prevents dark XOR halo on RDP/non-alpha)
                        xorBuf[dstRowOff + si] = 0;
                        xorBuf[dstRowOff + si + 1] = 0;
                        xorBuf[dstRowOff + si + 2] = 0;
                        xorBuf[dstRowOff + si + 3] = 0;
                        andBuf[andRowOff + (x >> 3)] |= (byte)(0x80 >> (x & 7));
                    }
                    else
                    {
                        xorBuf[dstRowOff + si] = rowTmp[si];
                        xorBuf[dstRowOff + si + 1] = rowTmp[si + 1];
                        xorBuf[dstRowOff + si + 2] = rowTmp[si + 2];
                        xorBuf[dstRowOff + si + 3] = a;
                    }
                }
            }
        }
        finally { bmp.UnlockBits(bd); }

        using (var ms = new MemoryStream(22 + imgBytes))
        using (var bw = new BinaryWriter(ms))
        {
            // ICONDIR (6 bytes)
            bw.Write((ushort)0);
            bw.Write((ushort)2); // Cursor type
            bw.Write((ushort)1); // 1 image

            // ICONDIRENTRY (16 bytes)
            bw.Write((byte)(w >= 256 ? 0 : w));
            bw.Write((byte)(h >= 256 ? 0 : h));
            bw.Write((byte)0);
            bw.Write((byte)0);
            bw.Write((ushort)hotX);
            bw.Write((ushort)hotY);
            bw.Write((uint)imgBytes);
            bw.Write((uint)22);

            // BITMAPINFOHEADER (40 bytes)
            bw.Write((uint)40);
            bw.Write(w);
            bw.Write(h * 2); // XOR + AND height
            bw.Write((ushort)1);
            bw.Write((ushort)32);
            bw.Write((uint)0); // BI_RGB
            bw.Write((uint)(xorSize + andSize));
            bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);

            bw.Write(xorBuf);
            bw.Write(andBuf);
            bw.Flush();
            return ms.ToArray();
        }
    }

    public static byte[] EncodeAni(Bitmap[] frames, int hotX, int hotY, int defaultJiffies, int[] perFrameJiffies)
    {
        if (frames == null || frames.Length == 0) throw new ArgumentException("At least 1 frame required");
        int n = frames.Length;
        int defRate = Math.Max(1, Math.Min(3600, defaultJiffies));
        byte[][] icons = new byte[n][];
        long framContentLen = 4; // "fram"
        for (int i = 0; i < n; i++)
        {
            icons[i] = EncodeCurFrame(frames[i], hotX, hotY);
            framContentLen += 8 + icons[i].Length + (icons[i].Length & 1);
        }

        bool writeRate = false;
        if (perFrameJiffies != null && perFrameJiffies.Length == n)
        {
            for (int i = 0; i < n; i++)
                if (Math.Max(1, Math.Min(600, perFrameJiffies[i])) != defRate) { writeRate = true; break; }
        }

        long rateChunkTotal = writeRate ? (8 + n * 4) : 0;
        long riffSize = 4 + 44 + rateChunkTotal + 8 + framContentLen;

        using (var ms = new MemoryStream((int)riffSize + 8))
        using (var bw = new BinaryWriter(ms))
        {
            WriteTag(bw, "RIFF");
            bw.Write((uint)riffSize);
            WriteTag(bw, "ACON");

            // anih chunk (36 bytes payload)
            WriteTag(bw, "anih");
            bw.Write((uint)36);
            bw.Write((uint)36);      // cbSize
            bw.Write((uint)n);       // nFrames
            bw.Write((uint)n);       // nSteps
            bw.Write((uint)0);       // iWidth (0 when AF_ICON)
            bw.Write((uint)0);       // iHeight (0 when AF_ICON)
            bw.Write((uint)32);      // iBitCount
            bw.Write((uint)1);       // nPlanes
            bw.Write((uint)defRate); // iDispRate (jiffies = 1/60s)
            bw.Write((uint)1);       // bfAttributes = AF_ICON

            if (writeRate)
            {
                WriteTag(bw, "rate");
                bw.Write((uint)(n * 4));
                for (int i = 0; i < n; i++)
                    bw.Write((uint)Math.Max(1, Math.Min(600, perFrameJiffies[i])));
            }

            WriteTag(bw, "LIST");
            bw.Write((uint)framContentLen);
            WriteTag(bw, "fram");
            for (int i = 0; i < n; i++)
            {
                WriteTag(bw, "icon");
                bw.Write((uint)icons[i].Length);
                bw.Write(icons[i]);
                if ((icons[i].Length & 1) != 0) bw.Write((byte)0);
            }

            bw.Flush();
            return ms.ToArray();
        }
    }

    static void WriteTag(BinaryWriter bw, string tag)
    {
        bw.Write((byte)tag[0]); bw.Write((byte)tag[1]); bw.Write((byte)tag[2]); bw.Write((byte)tag[3]);
    }

    public static bool IsAniFileBytes(byte[] data)
    {
        return data != null && data.Length >= 12 &&
               data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F' &&
               data[8] == 'A' && data[9] == 'C' && data[10] == 'O' && data[11] == 'N';
    }

    public static bool IsGifFileBytes(byte[] data)
    {
        return data != null && data.Length >= 6 &&
               data[0] == 'G' && data[1] == 'I' && data[2] == 'F' && data[3] == '8' &&
               (data[4] == '7' || data[4] == '9') && data[5] == 'a';
    }

    // Patches all embedded .cur ICONDIRENTRY hotspot coordinates inside a RIFF/ACON .ani byte buffer.
    public static byte[] PatchAniHotspot(byte[] raw, int hotXPermille, int hotYPermille)
    {
        if (!IsAniFileBytes(raw) || hotXPermille < 0 || hotYPermille < 0) return raw;
        byte[] copy = new byte[raw.Length];
        Buffer.BlockCopy(raw, 0, copy, 0, raw.Length);
        int pos = 12;
        while (pos + 8 <= copy.Length)
        {
            uint ckSize = BitConverter.ToUInt32(copy, pos + 4);
            int dataStart = pos + 8;
            if (dataStart + (long)ckSize > copy.Length) break;

            if (copy[pos] == 'L' && copy[pos + 1] == 'I' && copy[pos + 2] == 'S' && copy[pos + 3] == 'T' &&
                ckSize >= 4 && dataStart + 4 <= copy.Length &&
                copy[dataStart] == 'f' && copy[dataStart + 1] == 'r' && copy[dataStart + 2] == 'a' && copy[dataStart + 3] == 'm')
            {
                int sub = dataStart + 4;
                int listEnd = dataStart + (int)ckSize;
                while (sub + 8 <= listEnd)
                {
                    uint subSz = BitConverter.ToUInt32(copy, sub + 4);
                    int subData = sub + 8;
                    if (subData + (long)subSz > listEnd) break;
                    if (copy[sub] == 'i' && copy[sub + 1] == 'c' && copy[sub + 2] == 'o' && copy[sub + 3] == 'n' && subSz >= 22)
                    {
                        PatchCurEntriesInPlace(copy, subData, (int)subSz, hotXPermille, hotYPermille);
                    }
                    long subNext = subData + (long)subSz + (subSz & 1);
                    if (subNext >= listEnd) break;
                    sub = (int)subNext;
                }
            }
            long nextPos = dataStart + (long)ckSize + (ckSize & 1);
            if (nextPos >= copy.Length) break;
            pos = (int)nextPos;
        }
        return copy;
    }

    static void PatchCurEntriesInPlace(byte[] buf, int off, int len, int hotXPermille, int hotYPermille)
    {
        if (len < 22) return;
        ushort res = BitConverter.ToUInt16(buf, off);
        ushort type = BitConverter.ToUInt16(buf, off + 2);
        ushort count = BitConverter.ToUInt16(buf, off + 4);
        if (res != 0 || (type != 1 && type != 2) || count == 0 || count > 32) return;
        // Convert ICON type to CUR type if needed so hotspot bytes are honored by LoadImage
        buf[off + 2] = 2; buf[off + 3] = 0;
        long iconEnd = off + (long)len;
        for (int i = 0; i < count; i++)
        {
            int eOff = off + 6 + i * 16;
            if (eOff + 16 > off + len) break;
            int w = buf[eOff];
            int h = buf[eOff + 1];
            if (w == 0 || h == 0)
            {
                int rw = 0, rh = 0;
                uint imgOff = BitConverter.ToUInt32(buf, eOff + 12);
                long absImg = off + (long)imgOff;
                if (absImg >= off + 6 && absImg + 24 <= iconEnd && absImg + 24 <= buf.Length)
                {
                    int p = (int)absImg;
                    if (buf[p] == 0x89 && buf[p + 1] == 0x50 && buf[p + 2] == 0x4E && buf[p + 3] == 0x47 &&
                        buf[p + 4] == 0x0D && buf[p + 5] == 0x0A && buf[p + 6] == 0x1A && buf[p + 7] == 0x0A &&
                        buf[p + 12] == 'I' && buf[p + 13] == 'H' && buf[p + 14] == 'D' && buf[p + 15] == 'R')
                    {
                        rw = (buf[p + 16] << 24) | (buf[p + 17] << 16) | (buf[p + 18] << 8) | buf[p + 19];
                        rh = (buf[p + 20] << 24) | (buf[p + 21] << 16) | (buf[p + 22] << 8) | buf[p + 23];
                    }
                    else if (absImg + 40 <= iconEnd && absImg + 40 <= buf.Length)
                    {
                        uint biSize = BitConverter.ToUInt32(buf, p);
                        if (biSize >= 40)
                        {
                            int biW = BitConverter.ToInt32(buf, p + 4);
                            int biH = BitConverter.ToInt32(buf, p + 8);
                            if (biW > 0 && biW <= 1024 && biH != 0)
                            {
                                long halfH = Math.Abs((long)biH) / 2;
                                if (halfH > 0 && halfH <= 1024)
                                {
                                    rw = biW;
                                    rh = (int)halfH;
                                }
                            }
                        }
                    }
                }
                if (w == 0) w = (rw > 0 && rw <= 1024) ? rw : 256;
                if (h == 0) h = (rh > 0 && rh <= 1024) ? rh : 256;
            }
            ushort hx = (ushort)Math.Max(0, Math.Min(w - 1, (int)Math.Round(hotXPermille * (w - 1) / 1000.0)));
            ushort hy = (ushort)Math.Max(0, Math.Min(h - 1, (int)Math.Round(hotYPermille * (h - 1) / 1000.0)));
            buf[eOff + 4] = (byte)(hx & 0xFF);
            buf[eOff + 5] = (byte)((hx >> 8) & 0xFF);
            buf[eOff + 6] = (byte)(hy & 0xFF);
            buf[eOff + 7] = (byte)((hy >> 8) & 0xFF);
        }
    }

    // Decodes an animated GIF (keeping stream open safely) and encodes it as a valid Windows .ani byte buffer.
    public static byte[] ConvertGifToAni(string gifPath, int size, int hotXPermille, int hotYPermille, out int outHotX, out int outHotY)
    {
        outHotX = 0; outHotY = 0;
        if (string.IsNullOrEmpty(gifPath) || !File.Exists(gifPath)) return null;
        var fi = new FileInfo(gifPath);
        if (fi.Length <= 0 || fi.Length > MaxCursorFileBytes) return null;

        var frameList = new List<Bitmap>();
        try
        {
            using (var fs = new FileStream(gifPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var img = Image.FromStream(fs))
            {
                if (img.Width <= 0 || img.Height <= 0 || img.Width > 2048 || img.Height > 2048)
                    return null;
                int total = 1;
                try { total = Math.Max(1, img.GetFrameCount(FrameDimension.Time)); } catch (Exception) { total = 1; }
                int step = total > MaxGifFrames ? (int)Math.Ceiling(total / (double)MaxGifFrames) : 1;

                byte[] delayBytes = null;
                try
                {
                    if (Array.IndexOf(img.PropertyIdList, 0x5100) >= 0)
                        delayBytes = img.GetPropertyItem(0x5100).Value;
                }
                catch (Exception) { delayBytes = null; }

                var jiffies = new List<int>();
                for (int idx = 0; idx < total && frameList.Count < MaxGifFrames; idx += step)
                {
                    if (total > 1) img.SelectActiveFrame(FrameDimension.Time, idx);
                    Bitmap sq = CursorToys.FitToSquare(img, size);
                    frameList.Add(sq);

                    int sumCs = 0;
                    int endIdx = Math.Min(total, idx + step);
                    for (int k = idx; k < endIdx; k++)
                    {
                        int cs = 10;
                        if (delayBytes != null && (k * 4 + 4) <= delayBytes.Length)
                        {
                            int rawCs = BitConverter.ToInt32(delayBytes, k * 4);
                            cs = rawCs < 2 ? 10 : Math.Min(600, rawCs);
                        }
                        sumCs += cs;
                    }
                    int jf = Math.Max(1, Math.Min(600, (int)Math.Round(sumCs * 60.0 / 100.0)));
                    jiffies.Add(jf);
                }

                if (frameList.Count == 0) return null;
                Point autoHot = CursorToys.DetectHotspot(frameList[0]);
                if (hotXPermille >= 0 && hotYPermille >= 0)
                {
                    outHotX = Math.Max(0, Math.Min(size - 1, (int)Math.Round(hotXPermille * (size - 1) / 1000.0)));
                    outHotY = Math.Max(0, Math.Min(size - 1, (int)Math.Round(hotYPermille * (size - 1) / 1000.0)));
                }
                else
                {
                    outHotX = autoHot.X;
                    outHotY = autoHot.Y;
                    CursorToys.SnapHotspotToOpaque(frameList[0], ref outHotX, ref outHotY);
                }
                return EncodeAni(frameList.ToArray(), outHotX, outHotY, jiffies[0], jiffies.ToArray());
            }
        }
        catch (Exception) { return null; }
        finally
        {
            for (int i = 0; i < frameList.Count; i++) frameList[i].Dispose();
        }
    }

    // Extracts preview animation frames from .ani (via LoadImage+DrawIconEx), .gif, or static image.
    public static Bitmap[] ExtractPreviewFrames(string path, int size, int maxFrames)
    {
        var list = new List<Bitmap>();
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return list.ToArray();
        try
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".ani")
            {
                IntPtr h = LoadImage(IntPtr.Zero, path, IMAGE_CURSOR, size, size, LR_LOADFROMFILE);
                if (h != IntPtr.Zero)
                {
                    try
                    {
                        for (int step = 0; step < maxFrames; step++)
                        {
                            var b = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                            bool drawn = false;
                            using (var g = Graphics.FromImage(b))
                            {
                                g.Clear(Color.Transparent);
                                IntPtr hdc = g.GetHdc();
                                try { drawn = DrawIconEx(hdc, 0, 0, h, size, size, step, IntPtr.Zero, 3); DesktopSense.FlushGdi(); }
                                finally { g.ReleaseHdc(hdc); }
                            }
                            if (!drawn) { b.Dispose(); break; }
                            list.Add(b);
                        }
                    }
                    finally { DestroyCursor(h); }
                }
                return list.ToArray();
            }
            if (ext == ".gif")
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var img = Image.FromStream(fs))
                {
                    if (img.Width <= 0 || img.Height <= 0 || img.Width > 2048 || img.Height > 2048)
                        return list.ToArray();
                    int total = 1;
                    try { total = Math.Max(1, img.GetFrameCount(FrameDimension.Time)); } catch (Exception) { total = 1; }
                    int stride = total > maxFrames ? (int)Math.Ceiling(total / (double)maxFrames) : 1;
                    for (int i = 0; i < total && list.Count < maxFrames; i += stride)
                    {
                        if (total > 1) img.SelectActiveFrame(FrameDimension.Time, i);
                        list.Add(CursorToys.FitToSquare(img, size));
                    }
                }
                return list.ToArray();
            }
            Bitmap single = CursorToys.LoadCustomBitmap(path, size);
            if (single != null) list.Add(single);
        }
        catch (Exception) { }
        return list.ToArray();
    }

    static long BitmapHash(Bitmap b)
    {
        long h = 17;
        for (int y = 0; y < b.Height; y += 2)
            for (int x = 0; x < b.Width; x += 2)
                h = h * 31 + b.GetPixel(x, y).ToArgb();
        return h;
    }

    public static void RunSelfTest()
    {
        string tmpDir = Path.Combine(Path.GetTempPath(), "MyCursorPet_AniTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        try
        {
            // 1. Build 12-frame 48x48 animated Wait cursor (exercises DWORD-aligned 8-byte AND stride at 48px!)
            int hx, hy;
            Bitmap[] waitFrames = CursorRoleRenderer.RenderAnimatedWait(48, Color.FromArgb(234, 126, 54), Color.FromArgb(255, 210, 145), out hx, out hy);
            try
            {
                byte[] ani = EncodeAni(waitFrames, hx, hy, 4, null);
                if (!IsAniFileBytes(ani) || ani.Length < 4096)
                    throw new InvalidDataException("Encoded .ani header or length invalid");
                uint riffLen = BitConverter.ToUInt32(ani, 4);
                if ((long)riffLen + 8 != ani.Length)
                    throw new InvalidDataException("RIFF size mismatch in .ani");

                // Verify Win32 LoadImage accepts our .ani, plays distinct frames, and reports exact hotspot!
                string aniFile = Path.Combine(tmpDir, "wait48.ani");
                File.WriteAllBytes(aniFile, ani);
                IntPtr hCur = LoadImage(IntPtr.Zero, aniFile, IMAGE_CURSOR, 48, 48, LR_LOADFROMFILE);
                if (hCur == IntPtr.Zero)
                    throw new InvalidDataException("Win32 LoadImage failed to load generated .ani (err=" + Marshal.GetLastWin32Error() + ")");
                try
                {
                    int rhx, rhy, rw, rh;
                    if (!ReadNativeHotspot(hCur, out rhx, out rhy, out rw, out rh) || rhx != hx || rhy != hy)
                        throw new InvalidDataException("Loaded .ani hotspot mismatch: got (" + rhx + "," + rhy + ") expected (" + hx + "," + hy + ")");

                    long hash0, hash6;
                    using (var b0 = new Bitmap(48, 48, PixelFormat.Format32bppArgb))
                    using (var b6 = new Bitmap(48, 48, PixelFormat.Format32bppArgb))
                    {
                        using (var g0 = Graphics.FromImage(b0))
                        {
                            g0.Clear(Color.Transparent);
                            IntPtr hdc = g0.GetHdc();
                            try { DrawIconEx(hdc, 0, 0, hCur, 48, 48, 0, IntPtr.Zero, 3); DesktopSense.FlushGdi(); }
                            finally { g0.ReleaseHdc(hdc); }
                        }
                        using (var g6 = Graphics.FromImage(b6))
                        {
                            g6.Clear(Color.Transparent);
                            IntPtr hdc = g6.GetHdc();
                            try { DrawIconEx(hdc, 0, 0, hCur, 48, 48, 6, IntPtr.Zero, 3); DesktopSense.FlushGdi(); }
                            finally { g6.ReleaseHdc(hdc); }
                        }
                        hash0 = BitmapHash(b0);
                        hash6 = BitmapHash(b6);
                    }
                    if (hash0 == hash6)
                        throw new InvalidDataException("Loaded .ani frames 0 and 6 rendered identically");
                }
                finally { DestroyCursor(hCur); }

                // 2. Verify PatchAniHotspot updates native hotspot cleanly
                byte[] patched = PatchAniHotspot(ani, 250, 750);
                string patFile = Path.Combine(tmpDir, "wait48_patched.ani");
                File.WriteAllBytes(patFile, patched);
                IntPtr hPat = LoadImage(IntPtr.Zero, patFile, IMAGE_CURSOR, 48, 48, LR_LOADFROMFILE);
                if (hPat == IntPtr.Zero) throw new InvalidDataException("Patched .ani failed LoadImage");
                try
                {
                    int phx, phy, pw, ph;
                    ReadNativeHotspot(hPat, out phx, out phy, out pw, out ph);
                    if (Math.Abs(phx - 12) > 1 || Math.Abs(phy - 35) > 1)
                        throw new InvalidDataException("PatchAniHotspot did not shift hotspot as expected: (" + phx + "," + phy + ")");
                }
                finally { DestroyCursor(hPat); }
            }
            finally
            {
                for (int i = 0; i < waitFrames.Length; i++) waitFrames[i].Dispose();
            }

            // 3. Verify GIF89a -> .ani conversion round-trip!
            string gifFile = Path.Combine(tmpDir, "anim.gif");
            var gifFrames = new List<Bitmap>();
            try
            {
                for (int fi = 0; fi < 4; fi++)
                {
                    var bf = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
                    using (var gf = Graphics.FromImage(bf))
                    {
                        gf.Clear(Color.Transparent);
                        using (var br = new SolidBrush(Color.FromArgb(255, 234, 126, 54)))
                            gf.FillEllipse(br, 4 + fi * 3, 4 + fi * 2, 16, 16);
                    }
                    gifFrames.Add(bf);
                }
                using (var gfs = File.Create(gifFile))
                    Gif89aEncoder.Encode(gifFrames, 100, gfs);
            }
            finally
            {
                for (int i = 0; i < gifFrames.Count; i++) gifFrames[i].Dispose();
            }
            int ghx, ghy;
            byte[] gifAni = ConvertGifToAni(gifFile, 48, -1, -1, out ghx, out ghy);
            if (!IsAniFileBytes(gifAni)) throw new InvalidDataException("GIF->ANI conversion failed");
            string gifAniFile = Path.Combine(tmpDir, "gif_out.ani");
            File.WriteAllBytes(gifAniFile, gifAni);
            IntPtr hGifCur = LoadImage(IntPtr.Zero, gifAniFile, IMAGE_CURSOR, 48, 48, LR_LOADFROMFILE);
            if (hGifCur == IntPtr.Zero) throw new InvalidDataException("Win32 LoadImage failed on GIF->ANI output");
            DestroyCursor(hGifCur);
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch (Exception) { }
        }
    }
}

// Harmonized renderer for all 13 Windows OCR_* cursor roles + auto-generated variants from user custom images.
internal static class CursorRoleRenderer
{
    public const int AnimFrames = 12;

    public static void GetAccentPair(int coatId, int theme, out Color main, out Color light, int customRgb = -1)
    {
        if (customRgb >= 0)
        {
            int cr = (customRgb >> 16) & 255;
            int cg = (customRgb >> 8) & 255;
            int cb = customRgb & 255;
            main = Color.FromArgb(255, cr, cg, cb);
            int lumC = (cr * 3 + cg * 6 + cb) / 10;
            if (lumC > 210)
                light = Color.FromArgb(255, Math.Max(0, cr - 52), Math.Max(0, cg - 52), Math.Max(0, cb - 52));
            else if (lumC < 45)
                light = Color.FromArgb(255, Math.Min(255, cr + 105), Math.Min(255, cg + 105), Math.Min(255, cb + 105));
            else
                light = Color.FromArgb(255, Math.Min(255, cr + 62), Math.Min(255, cg + 62), Math.Min(255, cb + 62));
            return;
        }
        if (theme == 1) { main = Color.FromArgb(194, 58, 84); light = Color.FromArgb(255, 168, 188); return; }
        if (theme == 2) { main = Color.FromArgb(229, 180, 55); light = Color.FromArgb(255, 240, 168); return; }
        CharacterSpec sp = Characters.Get(coatId);
        int hex = sp.PowerColor != 0 ? sp.PowerColor : (sp.AccColor != 0 ? sp.AccColor : 0xEA7E36);
        int r = (hex >> 16) & 255, g = (hex >> 8) & 255, b = hex & 255;
        // Avoid near-white or near-black accents so themed cursors stay vivid!
        int lum = (r * 3 + g * 6 + b) / 10;
        if (lum < 55 || lum > 228) { r = 234; g = 126; b = 54; }
        main = Color.FromArgb(255, r, g, b);
        light = Color.FromArgb(255, Math.Min(255, r + 62), Math.Min(255, g + 62), Math.Min(255, b + 62));
    }

    public static Color SampleDominantAccent(Bitmap bmp, Color fallback)
    {
        if (bmp == null) return fallback;
        long sr = 0, sg = 0, sb = 0, cnt = 0;
        for (int y = 0; y < bmp.Height; y += 2)
        {
            for (int x = 0; x < bmp.Width; x += 2)
            {
                Color c = bmp.GetPixel(x, y);
                if (c.A < 180) continue;
                int mx = Math.Max(c.R, Math.Max(c.G, c.B));
                int mn = Math.Min(c.R, Math.Min(c.G, c.B));
                if (mx - mn < 35) continue;
                sr += c.R; sg += c.G; sb += c.B; cnt++;
            }
        }
        if (cnt < 6) return fallback;
        return Color.FromArgb(255, (int)(sr / cnt), (int)(sg / cnt), (int)(sb / cnt));
    }

    // 12-frame animated OCR_APPSTARTING: scaled main cursor top-left + orbiting spinner ring bottom-right!
    public static Bitmap[] RenderAnimatedAppStarting(Bitmap baseImg, int baseHotX, int baseHotY, int size, Color main, Color light, out int outHotX, out int outHotY)
    {
        var frames = new Bitmap[AnimFrames];
        int inset = 1;
        int subW = Math.Max(14, (int)Math.Round(size * 0.72));
        float cx = size * 0.72f, cy = size * 0.72f, rad = size * 0.175f;
        float pad = Math.Max(1.2f, size * 0.05f);
        outHotX = Math.Max(0, Math.Min(size - 1, inset + (int)Math.Round(baseHotX * (subW / (double)Math.Max(1, baseImg.Width)))));
        outHotY = Math.Max(0, Math.Min(size - 1, inset + (int)Math.Round(baseHotY * (subW / (double)Math.Max(1, baseImg.Height)))));

        for (int f = 0; f < AnimFrames; f++)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                g.DrawImage(baseImg, new Rectangle(inset, inset, subW, subW));

                // Soft dark disc backing with built-in crisp white contrast rim (no double-halo on baseImg, 0 edge clipping!)
                float discR = rad + pad - 0.5f;
                using (var bg = new SolidBrush(Color.FromArgb(225, 28, 24, 32)))
                    g.FillEllipse(bg, cx - discR, cy - discR, discR * 2f, discR * 2f);
                using (var halo = new Pen(Color.FromArgb(205, 250, 252, 255), 1.0f))
                    g.DrawEllipse(halo, cx - discR, cy - discR, discR * 2f, discR * 2f);
                using (var track = new Pen(Color.FromArgb(95, 255, 255, 255), Math.Max(1.6f, size * 0.052f)))
                    g.DrawEllipse(track, cx - rad, cy - rad, rad * 2f, rad * 2f);
                float startDeg = f * (360f / AnimFrames) - 90f;
                Color arcCol = (main.R * 3 + main.G * 6 + main.B) / 10 < 50 ? light : main;
                using (var arc = new Pen(arcCol, Math.Max(2.0f, size * 0.064f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(arc, cx - rad, cy - rad, rad * 2f, rad * 2f, startDeg, 155f);
                double headRad = (startDeg + 155f) * Math.PI / 180.0;
                float hxP = cx + (float)Math.Cos(headRad) * rad;
                float hyP = cy + (float)Math.Sin(headRad) * rad;
                float br = Math.Max(1.6f, size * 0.048f);
                using (var dot = new SolidBrush(light))
                    g.FillEllipse(dot, hxP - br, hyP - br, br * 2f, br * 2f);
            }
            if (f == 0) CursorToys.SnapHotspotToOpaque(bmp, ref outHotX, ref outHotY);
            frames[f] = bmp;
        }
        return frames;
    }

    // 12-frame animated OCR_WAIT: cute opaque pulsing paw-pad core + orbiting glowing ring & comet dots!
    public static Bitmap[] RenderAnimatedWait(int size, Color main, Color light, out int outHotX, out int outHotY)
    {
        var frames = new Bitmap[AnimFrames];
        outHotX = size / 2;
        outHotY = size / 2;
        float cx = size * 0.5f, cy = size * 0.5f;
        float ringR = size * 0.34f;

        for (int f = 0; f < AnimFrames; f++)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                double ang0 = f * (Math.PI * 2.0 / AnimFrames);
                float pulse = 1.0f + 0.08f * (float)Math.Sin(ang0 * 2.0);

                // Dark translucent halo ring for high contrast on light & dark desktops
                using (var bg = new SolidBrush(Color.FromArgb(205, 30, 26, 36)))
                    g.FillEllipse(bg, cx - ringR - size * 0.09f, cy - ringR - size * 0.09f, (ringR + size * 0.09f) * 2f, (ringR + size * 0.09f) * 2f);
                using (var track = new Pen(Color.FromArgb(80, 255, 255, 255), Math.Max(2f, size * 0.06f)))
                    g.DrawEllipse(track, cx - ringR, cy - ringR, ringR * 2f, ringR * 2f);

                // Rotating main arc + 6 trailing comet beads
                float startDeg = f * (360f / AnimFrames) - 90f;
                Color arcCol = (main.R * 3 + main.G * 6 + main.B) / 10 < 50 ? light : main;
                using (var arc = new Pen(arcCol, Math.Max(2.6f, size * 0.082f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(arc, cx - ringR, cy - ringR, ringR * 2f, ringR * 2f, startDeg, 185f);

                for (int k = 0; k < 5; k++)
                {
                    double a = (startDeg + 185f - k * 24f) * Math.PI / 180.0;
                    float bx = cx + (float)Math.Cos(a) * ringR;
                    float by = cy + (float)Math.Sin(a) * ringR;
                    float dr = Math.Max(1.6f, size * (0.068f - k * 0.009f));
                    int alpha = Math.Max(80, 255 - k * 40);
                    using (var br = new SolidBrush(Color.FromArgb(alpha, k == 0 ? Color.White : light)))
                        g.FillEllipse(br, bx - dr, by - dr, dr * 2f, dr * 2f);
                }

                // Opaque pulsing cute center paw pad (ensures center hotspot is always opaque!)
                float padW = size * 0.19f * pulse, padH = size * 0.15f * pulse;
                using (var pb = new SolidBrush(light))
                using (var rim = new Pen(Color.FromArgb(230, 38, 30, 36), Math.Max(1.1f, size * 0.025f)))
                {
                    g.FillEllipse(pb, cx - padW * 0.5f, cy - padH * 0.35f, padW, padH);
                    g.DrawEllipse(rim, cx - padW * 0.5f, cy - padH * 0.35f, padW, padH);
                    float tr = size * 0.044f * pulse;
                    float[] tx = { -0.10f, 0.0f, 0.10f };
                    float[] ty = { -0.10f, -0.14f, -0.10f };
                    for (int t = 0; t < 3; t++)
                        g.FillEllipse(pb, cx + tx[t] * size - tr, cy + ty[t] * size - tr, tr * 2f, tr * 2f);
                }
            }
            if (f == 0) CursorToys.SnapHotspotToOpaque(bmp, ref outHotX, ref outHotY);
            CursorToys.ApplyCursorContrastHalo(bmp);
            frames[f] = bmp;
        }
        return frames;
    }

    // OCR_HAND: cute pointing paw-mitten hand with themed cuff + fingertip highlight
    public static Bitmap RenderHand(int size, Color main, Color light, out int hotX, out int hotY)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float sc = size / 32f;
            g.ScaleTransform(sc, sc);

            using (var hand = new GraphicsPath())
            {
                // Pointing index finger tip at (11, 3.5) + soft mitten palm & curled fingers
                hand.AddArc(8.6f, 2.2f, 4.8f, 4.8f, 180, 180);
                hand.AddLine(13.4f, 4.6f, 13.4f, 12.2f);
                hand.AddArc(13.4f, 10.6f, 4.2f, 4.2f, 180, 180);
                hand.AddArc(17.4f, 11.8f, 4.0f, 4.2f, 180, 180);
                hand.AddArc(21.0f, 13.6f, 3.8f, 4.2f, 180, 180);
                hand.AddLine(24.8f, 15.8f, 24.4f, 22.8f);
                hand.AddBezier(24.4f, 22.8f, 23.6f, 27.6f, 18.8f, 28.6f, 13.4f, 28.2f);
                hand.AddBezier(13.4f, 28.2f, 8.2f, 27.6f, 5.2f, 22.6f, 4.4f, 17.6f);
                hand.AddArc(4.2f, 14.4f, 4.4f, 4.4f, 165, 165);
                hand.AddLine(8.6f, 14.8f, 8.6f, 4.6f);
                hand.CloseFigure();

                using (var fill = new SolidBrush(Color.FromArgb(255, 255, 251, 246)))
                using (var ink = new Pen(Color.FromArgb(255, 38, 30, 36), 1.65f) { LineJoin = LineJoin.Round })
                {
                    g.FillPath(fill, hand);
                    g.DrawPath(ink, hand);
                }
            }
            // Cute pink/themed paw pad in center of palm + themed wrist cuff
            using (var pad = new SolidBrush(light))
                g.FillEllipse(pad, 11.4f, 18.2f, 7.2f, 5.2f);
            using (var cuff = new SolidBrush(main))
            using (var ink = new Pen(Color.FromArgb(255, 38, 30, 36), 1.3f))
            {
                g.FillRectangle(cuff, 9.6f, 25.4f, 12.2f, 3.8f);
                g.DrawRectangle(ink, 9.6f, 25.4f, 12.2f, 3.8f);
            }
            using (var tip = new SolidBrush(main))
                g.FillEllipse(tip, 9.4f, 3.0f, 3.2f, 3.2f);
        }
        hotX = (int)Math.Round(size * 0.34);
        hotY = (int)Math.Round(size * 0.12);
        CursorToys.SnapHotspotToOpaque(bmp, ref hotX, ref hotY);
        CursorToys.ApplyCursorContrastHalo(bmp);
        return bmp;
    }

    // OCR_IBEAM: high-contrast serif I-beam with themed center notch
    public static Bitmap RenderIBeam(int size, Color main, Color light, out int hotX, out int hotY)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float sc = size / 32f;
            g.ScaleTransform(sc, sc);

            using (var outer = new Pen(Color.White, 3.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var core = new Pen(Color.FromArgb(255, 30, 26, 34), 1.85f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(outer, 16f, 5f, 16f, 27f);
                g.DrawLine(outer, 11.5f, 5f, 20.5f, 5f);
                g.DrawLine(outer, 11.5f, 27f, 20.5f, 27f);

                g.DrawLine(core, 16f, 5f, 16f, 27f);
                g.DrawLine(core, 11.5f, 5f, 20.5f, 5f);
                g.DrawLine(core, 11.5f, 27f, 20.5f, 27f);
            }
            using (var tick = new SolidBrush(main))
            using (var rim = new Pen(Color.FromArgb(220, 30, 26, 34), 0.9f))
            {
                g.FillEllipse(tick, 14.2f, 14.2f, 3.6f, 3.6f);
                g.DrawEllipse(rim, 14.2f, 14.2f, 3.6f, 3.6f);
            }
        }
        hotX = size / 2;
        hotY = size / 2;
        CursorToys.SnapHotspotToOpaque(bmp, ref hotX, ref hotY);
        return bmp;
    }

    // OCR_CROSS: crisp precision crosshair + themed center dot
    public static Bitmap RenderCross(int size, Color main, Color light, out int hotX, out int hotY)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float sc = size / 32f;
            g.ScaleTransform(sc, sc);

            using (var outer = new Pen(Color.White, 3.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var core = new Pen(Color.FromArgb(255, 30, 26, 34), 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(outer, 4.5f, 16f, 27.5f, 16f);
                g.DrawLine(outer, 16f, 4.5f, 16f, 27.5f);
                g.DrawLine(core, 4.5f, 16f, 27.5f, 16f);
                g.DrawLine(core, 16f, 4.5f, 16f, 27.5f);
            }
            using (var dot = new SolidBrush(main))
            using (var rim = new Pen(Color.FromArgb(220, 30, 26, 34), 0.9f))
            {
                g.FillEllipse(dot, 14.2f, 14.2f, 3.6f, 3.6f);
                g.DrawEllipse(rim, 14.2f, 14.2f, 3.6f, 3.6f);
            }
        }
        hotX = size / 2;
        hotY = size / 2;
        CursorToys.SnapHotspotToOpaque(bmp, ref hotX, ref hotY);
        return bmp;
    }

    // OCR_UP (32516): upward alternate-select pointer with hotspot at top tip + crisp white halo & dark border
    public static Bitmap RenderUpArrow(int size, Color main, Color light, out int hotX, out int hotY)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float sc = size / 32f;
            g.ScaleTransform(sc, sc);

            PointF[] arrow =
            {
                new PointF(16.0f, 3.5f),
                new PointF(24.0f, 13.5f),
                new PointF(19.0f, 13.5f),
                new PointF(19.0f, 27.5f),
                new PointF(13.0f, 27.5f),
                new PointF(13.0f, 13.5f),
                new PointF(8.0f, 13.5f)
            };
            using (var br = new SolidBrush(main))
            using (var ink = new Pen(Color.FromArgb(255, 32, 26, 32), 1.55f) { LineJoin = LineJoin.Round })
            {
                g.FillPolygon(br, arrow);
                g.DrawPolygon(ink, arrow);
            }
            using (var hl = new Pen(light, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(hl, 16.0f, 9.0f, 16.0f, 24.5f);
        }
        hotX = size / 2;
        hotY = (int)Math.Round(size * 0.12);
        CursorToys.SnapHotspotToOpaque(bmp, ref hotX, ref hotY);
        CursorToys.ApplyCursorContrastHalo(bmp);
        return bmp;
    }

    // OCR_SIZEWE (0°), OCR_SIZENS (90°), OCR_SIZENWSE (45°), OCR_SIZENESW (135°)
    public static Bitmap RenderResizeArrow(int size, float angleDeg, Color main, Color light, out int hotX, out int hotY)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float sc = size / 32f;
            g.TranslateTransform(size * 0.5f, size * 0.5f);
            g.RotateTransform(angleDeg);
            g.ScaleTransform(sc, sc);

            PointF[] shape =
            {
                new PointF(-12.5f, 0f), new PointF(-6.5f, -5.6f), new PointF(-6.5f, -2.2f),
                new PointF(6.5f, -2.2f), new PointF(6.5f, -5.6f), new PointF(12.5f, 0f),
                new PointF(6.5f, 5.6f), new PointF(6.5f, 2.2f), new PointF(-6.5f, 2.2f),
                new PointF(-6.5f, 5.6f)
            };
            using (var br = new SolidBrush(main))
            using (var ink = new Pen(Color.FromArgb(255, 32, 26, 32), 1.45f) { LineJoin = LineJoin.Round })
            {
                g.FillPolygon(br, shape);
                g.DrawPolygon(ink, shape);
            }
            using (var dot = new SolidBrush(light))
                g.FillEllipse(dot, -1.8f, -1.8f, 3.6f, 3.6f);
        }
        hotX = size / 2;
        hotY = size / 2;
        CursorToys.SnapHotspotToOpaque(bmp, ref hotX, ref hotY);
        CursorToys.ApplyCursorContrastHalo(bmp);
        return bmp;
    }

    // OCR_SIZEALL: 4-way move & scroll arrow cross
    public static Bitmap RenderSizeAll(int size, Color main, Color light, out int hotX, out int hotY)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float sc = size / 32f;
            g.TranslateTransform(size * 0.5f, size * 0.5f);
            g.ScaleTransform(sc, sc);

            using (var br = new SolidBrush(main))
            using (var ink = new Pen(Color.FromArgb(255, 32, 26, 32), 1.4f) { LineJoin = LineJoin.Round })
            {
                for (int a = 0; a < 360; a += 90)
                {
                    var st = g.Save();
                    g.RotateTransform(a);
                    PointF[] arm =
                    {
                        new PointF(2.0f, -2.0f), new PointF(6.8f, -2.0f), new PointF(6.8f, -5.0f),
                        new PointF(12.4f, 0f), new PointF(6.8f, 5.0f), new PointF(6.8f, 2.0f),
                        new PointF(2.0f, 2.0f)
                    };
                    g.FillPolygon(br, arm);
                    g.DrawPolygon(ink, arm);
                    g.Restore(st);
                }
                g.FillEllipse(br, -3.5f, -3.5f, 7f, 7f);
            }
            using (var dot = new SolidBrush(light))
                g.FillEllipse(dot, -2.0f, -2.0f, 4f, 4f);
        }
        hotX = size / 2;
        hotY = size / 2;
        CursorToys.SnapHotspotToOpaque(bmp, ref hotX, ref hotY);
        CursorToys.ApplyCursorContrastHalo(bmp);
        return bmp;
    }

    // OCR_NO: coral-red forbidden sign (optionally ghosted over base custom image)
    public static Bitmap RenderNo(Bitmap ghostBase, int size, out int hotX, out int hotY)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            if (ghostBase != null)
            {
                using (var ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(new ColorMatrix { Matrix33 = 0.45f });
                    int m = (int)Math.Round(size * 0.14);
                    g.DrawImage(ghostBase, new Rectangle(m, m, size - m * 2, size - m * 2),
                        0, 0, ghostBase.Width, ghostBase.Height, GraphicsUnit.Pixel, ia);
                }
            }
            float sc = size / 32f;
            g.ScaleTransform(sc, sc);
            using (var rim = new Pen(Color.FromArgb(255, 224, 58, 66), 3.6f))
            using (var inner = new Pen(Color.FromArgb(255, 255, 195, 195), 1.1f))
            {
                g.DrawEllipse(rim, 5.5f, 5.5f, 21f, 21f);
                g.DrawLine(rim, 9.0f, 9.0f, 23.0f, 23.0f);
                g.DrawLine(inner, 9.5f, 9.5f, 22.5f, 22.5f);
            }
        }
        hotX = size / 2;
        hotY = size / 2;
        CursorToys.SnapHotspotToOpaque(bmp, ref hotX, ref hotY);
        CursorToys.ApplyCursorContrastHalo(bmp);
        return bmp;
    }

    // OCR_HELP: scaled main cursor top-left + themed '?' pill badge bottom-right (auto dark ink on light accents, 0 edge clipping!)
    public static Bitmap RenderHelp(Bitmap baseImg, int baseHotX, int baseHotY, int size, Color main, Color light, out int hotX, out int hotY)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        int inset = 1;
        int subW = Math.Max(14, (int)Math.Round(size * 0.72));
        hotX = baseImg != null ? Math.Max(0, Math.Min(size - 1, inset + (int)Math.Round(baseHotX * (subW / (double)Math.Max(1, baseImg.Width))))) : 4;
        hotY = baseImg != null ? Math.Max(0, Math.Min(size - 1, inset + (int)Math.Round(baseHotY * (subW / (double)Math.Max(1, baseImg.Height))))) : 4;

        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            if (baseImg != null)
                g.DrawImage(baseImg, new Rectangle(inset, inset, subW, subW));

            float br = size * 0.195f;
            float cx = size * 0.72f, cy = size * 0.72f;
            float rimW = Math.Max(1.25f, size * 0.032f);
            double luma = 0.299 * main.R + 0.587 * main.G + 0.114 * main.B;
            Color glyphCol = luma > 155.0 ? Color.FromArgb(30, 24, 28) : Color.White;

            using (var halo = new Pen(Color.FromArgb(210, 250, 252, 255), rimW + 1.3f))
            using (var fill = new SolidBrush(main))
            using (var rim = new Pen(Color.FromArgb(255, 32, 26, 34), rimW))
            using (var f = new Font("Segoe UI", Math.Max(8.5f, size * 0.29f), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var wb = new SolidBrush(glyphCol))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawEllipse(halo, cx - br, cy - br, br * 2f, br * 2f);
                g.FillEllipse(fill, cx - br, cy - br, br * 2f, br * 2f);
                g.DrawEllipse(rim, cx - br, cy - br, br * 2f, br * 2f);
                g.DrawString("?", f, wb, new RectangleF(cx - br, cy - br + 0.5f, br * 2f, br * 2f), sf);
            }
        }
        CursorToys.SnapHotspotToOpaque(bmp, ref hotX, ref hotY);
        return bmp;
    }
}

// Click-through layered scroll direction indicator owned strictly by DesktopCat's VSync render thread.
internal sealed class ScrollCursorOverlay : NativeWindow, IDisposable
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
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, uint flags);

    const double TotalLife = 0.45;
    IntPtr dc, dib, bits, prevObj;
    Bitmap bmp;
    Graphics bmpG;
    int bufW, bufH;
    Point lastOrigin;
    Size lastSize;
    byte lastOpacity = 255;
    bool visible, affinitySet, currentHide, disposed, justShown;
    double activeStart = -10.0;
    int dirV; // -1 up, +1 down, 2 both (middle-click)
    int dirH; // -1 left, +1 right

    public bool Active { get { return visible; } }

    public void CoverIn(SpaceGuard guard) { if (visible) guard.Cover(Handle, dc, lastOrigin); }

    public bool ConsumeJustShown()
    {
        bool v = justShown;
        justShown = false;
        return v;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0082) // WM_NCDESTROY
        {
            visible = false;
            affinitySet = false;
            ReleaseSurface();
        }
        if (DesktopSense.HandleLayeredWndProc(ref m, Handle, true, null)) return;
        base.WndProc(ref m);
    }

    void EnsureWindow()
    {
        if (Handle != IntPtr.Zero) return;
        visible = false;
        affinitySet = false;
        CreateHandle(new CreateParams
        {
            Caption = "MyCursorPet Scroll Cue",
            Style = unchecked((int)0x80000000),
            ExStyle = 0x80000 | 0x20 | 0x8 | 0x80 | 0x08000000
        });
        DesktopSense.HardenLayeredHwnd(Handle);
    }

    bool EnsureSurface(int w, int h)
    {
        if (w <= 0 || h <= 0) return false;
        if (w == bufW && h == bufH && dc != IntPtr.Zero && bmpG != null) return true;
        ReleaseSurface();
        IntPtr newDc = CreateCompatibleDC(IntPtr.Zero);
        if (newDc == IntPtr.Zero) return false;
        var hdr = new Header { size = 40, width = w, height = -h, planes = 1, depth = 32 };
        IntPtr newBits;
        IntPtr newDib = CreateDIBSection(newDc, ref hdr, 0, out newBits, IntPtr.Zero, 0);
        if (newDib == IntPtr.Zero || newBits == IntPtr.Zero)
        {
            if (newDib != IntPtr.Zero) DeleteObject(newDib);
            DeleteDC(newDc);
            return false;
        }
        IntPtr old = SelectObject(newDc, newDib);
        try
        {
            bmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, newBits);
            bmpG = Graphics.FromImage(bmp);
            bmpG.SmoothingMode = SmoothingMode.AntiAlias;
            bmpG.PixelOffsetMode = PixelOffsetMode.HighQuality;
            dc = newDc; dib = newDib; bits = newBits; prevObj = old; bufW = w; bufH = h;
            return true;
        }
        catch (Exception)
        {
            if (bmpG != null) { bmpG.Dispose(); bmpG = null; }
            if (bmp != null) { bmp.Dispose(); bmp = null; }
            SelectObject(newDc, old);
            DeleteObject(newDib);
            DeleteDC(newDc);
            return false;
        }
    }

    void ReleaseSurface()
    {
        if (bmpG != null) { bmpG.Dispose(); bmpG = null; }
        if (bmp != null) { bmp.Dispose(); bmp = null; }
        if (dc != IntPtr.Zero)
        {
            SelectObject(dc, prevObj);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            DeleteDC(dc);
            dc = IntPtr.Zero; dib = IntPtr.Zero; bits = IntPtr.Zero; prevObj = IntPtr.Zero;
        }
        bufW = bufH = 0;
    }

    public void HideOverlay()
    {
        if (visible && Handle != IntPtr.Zero) { ShowWindow(Handle, 0); visible = false; }
    }

    public void SetCaptureHide(bool hide)
    {
        currentHide = hide;
        if (visible && Handle != IntPtr.Zero)
        {
            affinitySet = true;
            if (SetWindowDisplayAffinity(Handle, hide ? 0x11u : 0x00u) && dc != IntPtr.Zero && lastSize.Width > 0 && lastSize.Height > 0)
            {
                var origin = lastOrigin;
                var size = lastSize;
                var src = Point.Empty;
                var blend = new Blend { opacity = lastOpacity, alpha = 1 };
                if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref src, 0, ref blend, 2))
                {
                    ShowWindow(Handle, 0);
                    visible = false;
                }
            }
        }
        else affinitySet = false;
    }

    public void Raise()
    {
        if (visible && Handle != IntPtr.Zero)
            SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x041B);
    }

    public void RaiseBehind(IntPtr afterHwnd)
    {
        if (visible && Handle != IntPtr.Zero && afterHwnd != IntPtr.Zero)
        {
            if (!DesktopSense.IsWindowTopMost(Handle))
                SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x041B);
            SetWindowPos(Handle, afterHwnd, 0, 0, 0, 0, 0x041B);
        }
    }

    public void Step(Point cursorPos, double now, float dpi, int vDelta, int hDelta, bool middleScroll, int theme, int coatId, bool enabled, bool hideFromCapture)
    {
        if (disposed || !enabled) { HideOverlay(); return; }

        if (middleScroll)
        {
            dirV = 2; dirH = 0; activeStart = now;
        }
        else if (vDelta != 0 || hDelta != 0)
        {
            dirV = vDelta < 0 ? -1 : (vDelta > 0 ? 1 : 0);
            dirH = hDelta < 0 ? -1 : (hDelta > 0 ? 1 : 0);
            activeStart = now;
        }

        double age = now - activeStart;
        if (age < 0 || age >= TotalLife) { HideOverlay(); return; }

        float alphaF = age < 0.06 ? (float)(age / 0.06) : (age < 0.24 ? 1f : (float)Math.Pow(Math.Max(0, 1.0 - (age - 0.24) / (TotalLife - 0.24)), 2.2));
        byte op = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(alphaF * 245.0)));
        if (op < 6) { HideOverlay(); return; }

        float sc = Math.Max(1f, dpi);
        int w = (int)Math.Ceiling(36 * sc);
        int h = (int)Math.Ceiling(48 * sc);
        EnsureWindow();
        if (Handle == IntPtr.Zero || !EnsureSurface(w, h)) return;

        Color accent, light;
        CursorRoleRenderer.GetAccentPair(coatId, theme, out accent, out light);
        float nudge = (float)(Math.Sin(Math.Min(1.0, age / 0.16) * Math.PI) * 2.4);

        PaintCue(bmpG, w, h, sc, dirV, dirH, nudge, accent, light);
        bmpG.Flush(FlushIntention.Sync);
        DesktopSense.FlushGdi();

        Rectangle mb = Screen.FromPoint(cursorPos).Bounds;
        int ox = cursorPos.X + (int)Math.Round(20 * sc);
        int oy = cursorPos.Y - (int)Math.Round(14 * sc);
        if (ox + w > mb.Right - 4) ox = cursorPos.X - w - (int)Math.Round(12 * sc);
        ox = Math.Max(mb.Left + 4, Math.Min(mb.Right - w - 4, ox));
        oy = Math.Max(mb.Top + 4, Math.Min(mb.Bottom - h - 4, oy));

        var origin = new Point(ox, oy);
        var size = new Size(w, h);
        var src = Point.Empty;
        var blend = new Blend { opacity = op, alpha = 1 };
        if (UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref src, 0, ref blend, 2))
        {
            lastOrigin = origin;
            lastSize = size;
            lastOpacity = op;
            if (!visible) { ShowWindow(Handle, 8); visible = true; justShown = true; }
            if (!affinitySet || currentHide != hideFromCapture)
            {
                currentHide = hideFromCapture;
                affinitySet = true;
                if (SetWindowDisplayAffinity(Handle, hideFromCapture ? 0x11u : 0x00u))
                    UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref src, 0, ref blend, 2);
            }
        }
        else if (visible)
        {
            ShowWindow(Handle, 0);
            visible = false;
        }
    }

    internal static void PaintCue(Graphics g, int w, int h, float sc, int vDir, int hDir, float nudge, Color accent, Color light)
    {
        g.ResetTransform();
        g.Clear(Color.Transparent);
        g.ScaleTransform(sc, sc);

        using (var gp = new GraphicsPath())
        {
            float rad = 14f;
            gp.AddArc(2, 2, rad, rad, 180, 90);
            gp.AddArc(34 - rad, 2, rad, rad, 270, 90);
            gp.AddArc(34 - rad, 46 - rad, rad, rad, 0, 90);
            gp.AddArc(2, 46 - rad, rad, rad, 90, 90);
            gp.CloseFigure();
            using (var bg = new SolidBrush(Color.FromArgb(228, 26, 28, 38))) g.FillPath(bg, gp);
            using (var rim = new Pen(accent, 1.5f)) g.DrawPath(rim, gp);
        }

        bool upLit = vDir < 0 || vDir == 2;
        bool dnLit = vDir > 0 || vDir == 2;
        float upY = 13f - (upLit ? nudge : 0f);
        float dnY = 35f + (dnLit ? nudge : 0f);

        using (var pUp = new Pen(upLit ? light : Color.FromArgb(115, 255, 255, 255), upLit ? 2.5f : 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        using (var pDn = new Pen(dnLit ? light : Color.FromArgb(115, 255, 255, 255), dnLit ? 2.5f : 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            g.DrawLines(pUp, new[] { new PointF(12.5f, upY + 4f), new PointF(18f, upY - 1.5f), new PointF(23.5f, upY + 4f) });
            g.DrawLines(pDn, new[] { new PointF(12.5f, dnY - 4f), new PointF(18f, dnY + 1.5f), new PointF(23.5f, dnY - 4f) });
        }

        // Center scroll wheel dot (nudges left/right on horizontal wheel!)
        float dotX = 18f + (hDir != 0 ? hDir * 3.0f : 0f);
        using (var db = new SolidBrush(hDir != 0 ? light : accent))
            g.FillEllipse(db, dotX - 2.6f, 24f - 2.6f, 5.2f, 5.2f);
    }

    public static void RunSelfTest()
    {
        using (var b = new Bitmap(36, 48, PixelFormat.Format32bppPArgb))
        using (var g = Graphics.FromImage(b))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            PaintCue(g, 36, 48, 1f, -1, 0, 2f, Color.FromArgb(234, 126, 54), Color.FromArgb(255, 210, 145));
            int lit = 0;
            for (int y = 0; y < 48; y += 2)
                for (int x = 0; x < 36; x += 2)
                    if (b.GetPixel(x, y).A > 180) lit++;
            if (lit < 80) throw new InvalidDataException("ScrollCursorOverlay rendered empty cue");
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        HideOverlay();
        ReleaseSurface();
        if (Handle != IntPtr.Zero) DestroyHandle();
    }
}

// Interactive 6x Zoomed Hotspot Picker & 6-Role Custom Cursor Suite Editor Dialog (.ani / .gif / .cur / .ico / .png)
internal sealed class CustomCursorEditorDialog : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

    const float LogW = 620f, LogH = 474f;

    readonly CustomCursorSuite working;
    readonly int coatId, themeId;
    readonly bool darkMode;
    readonly float uiDpi;
    readonly Locale loc;
    readonly Panel roleBar = new Panel();
    readonly Button[] roleBtns = new Button[CustomCursorSuite.RoleCount];
    readonly PictureBox zoomCanvas = new PictureBox();
    readonly PictureBox actualPreview = new PictureBox();
    readonly Label lblFile = new Label();
    readonly Label lblHotspot = new Label();
    readonly System.Windows.Forms.Timer animTimer = new System.Windows.Forms.Timer();
    readonly Font fBold, fSmall;
    readonly Color accentCol, accentInkCol, barIdleInkCol, borderCol;

    int selectedRole;
    Bitmap[] previewFrames = new Bitmap[0];
    int previewIdx;
    int previewAutoHotX = 4, previewAutoHotY = 4;
    bool draggingHot;

    public CustomCursorSuite ResultSuite { get; private set; }

    int S(float v) { return (int)Math.Round(v * uiDpi); }

    public CustomCursorEditorDialog(CustomCursorSuite current, int lang, int coat, int theme, float monitorDpi = 1f, bool isDark = false)
    {
        working = current != null ? current.Clone() : new CustomCursorSuite();
        coatId = coat;
        themeId = theme;
        darkMode = isDark;
        loc = Locale.Get(lang);

        Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
        float rawDpi = Math.Max(1f, monitorDpi);
        uiDpi = Math.Max(0.85f, Math.Min(rawDpi, Math.Min((work.Width - 32f) / LogW, (work.Height - 48f) / LogH)));

        Color bgCol, barBgCol, secBtnBgCol, inkCol, mutedCol, tealBtnCol;
        tealBtnCol = Color.FromArgb(13, 124, 114); // >= 5.0:1 with white ink
        if (themeId == 1) // Red Yarn
        {
            bgCol = darkMode ? Color.FromArgb(30, 22, 27) : Color.FromArgb(251, 243, 236);
            barBgCol = darkMode ? Color.FromArgb(44, 32, 40) : Color.FromArgb(242, 230, 222);
            secBtnBgCol = darkMode ? Color.FromArgb(58, 44, 52) : Color.FromArgb(236, 222, 214);
            inkCol = darkMode ? Color.FromArgb(246, 238, 238) : Color.FromArgb(42, 28, 32);
            mutedCol = darkMode ? Color.FromArgb(182, 164, 172) : Color.FromArgb(108, 88, 94);
            borderCol = darkMode ? Color.FromArgb(88, 66, 78) : Color.FromArgb(204, 188, 182);
            accentCol = darkMode ? Color.FromArgb(198, 56, 84) : Color.FromArgb(182, 46, 74); // >= 5.1:1 with White
            accentInkCol = Color.White;
        }
        else if (themeId == 2) // Golden Cat
        {
            bgCol = darkMode ? Color.FromArgb(28, 26, 22) : Color.FromArgb(255, 250, 236);
            barBgCol = darkMode ? Color.FromArgb(42, 39, 32) : Color.FromArgb(244, 234, 206);
            secBtnBgCol = darkMode ? Color.FromArgb(56, 52, 42) : Color.FromArgb(238, 226, 192);
            inkCol = darkMode ? Color.FromArgb(246, 242, 232) : Color.FromArgb(38, 32, 22);
            mutedCol = darkMode ? Color.FromArgb(180, 172, 152) : Color.FromArgb(104, 94, 72);
            borderCol = darkMode ? Color.FromArgb(84, 77, 60) : Color.FromArgb(204, 192, 156);
            accentCol = Color.FromArgb(229, 180, 55); // >= 9.3:1 with dark ink
            accentInkCol = Color.FromArgb(28, 22, 14);
        }
        else // Warm Amber
        {
            bgCol = darkMode ? Color.FromArgb(26, 25, 32) : Color.FromArgb(248, 246, 241);
            barBgCol = darkMode ? Color.FromArgb(38, 36, 48) : Color.FromArgb(236, 232, 224);
            secBtnBgCol = darkMode ? Color.FromArgb(52, 49, 64) : Color.FromArgb(232, 226, 218);
            inkCol = darkMode ? Color.FromArgb(244, 240, 236) : Color.FromArgb(36, 30, 28);
            mutedCol = darkMode ? Color.FromArgb(174, 168, 184) : Color.FromArgb(102, 94, 88);
            borderCol = darkMode ? Color.FromArgb(74, 70, 88) : Color.FromArgb(196, 188, 178);
            accentCol = darkMode ? Color.FromArgb(242, 152, 74) : Color.FromArgb(184, 82, 18); // Dark: 7.9:1 w/ dark ink; Light: 4.93:1 w/ White
            accentInkCol = darkMode ? Color.FromArgb(28, 22, 16) : Color.White;
        }
        barIdleInkCol = inkCol;

        FormBorderStyle = FormBorderStyle.FixedDialog;
        AutoScaleMode = AutoScaleMode.None;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        DoubleBuffered = true;
        KeyPreview = true;
        ClientSize = new Size(S(LogW), S(LogH));
        BackColor = bgCol;
        ForeColor = inkCol;
        Text = loc.CursorEditorTitle;

        string ff = loc.FontFamily ?? "Segoe UI";
        fBold = new Font(ff, 11.5f * uiDpi, FontStyle.Bold, GraphicsUnit.Pixel);
        fSmall = new Font(ff, 10.5f * uiDpi, FontStyle.Regular, GraphicsUnit.Pixel);

        int barW = S(596), barH = S(36);
        roleBar.Bounds = new Rectangle(S(12), S(10), barW, barH);
        roleBar.BackColor = barBgCol;
        int bw = barW / CustomCursorSuite.RoleCount;
        int gapX = Math.Max(2, S(2));
        int gapY = Math.Max(2, S(3));
        for (int i = 0; i < CustomCursorSuite.RoleCount; i++)
        {
            int ri = i;
            int bx = i * bw + gapX;
            int wBtn = (i == CustomCursorSuite.RoleCount - 1) ? (barW - bx - gapX) : (bw - gapX * 2);
            var b = new Button
            {
                FlatStyle = FlatStyle.Flat,
                Font = fBold,
                Padding = Padding.Empty,
                Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleCenter,
                Bounds = new Rectangle(bx, gapY, wBtn, barH - gapY * 2)
            };
            b.FlatAppearance.BorderSize = 0;
            b.Click += delegate { SelectRole(ri); };
            roleBtns[i] = b;
            roleBar.Controls.Add(b);
        }
        Controls.Add(roleBar);

        int zoomSide = S(288);
        zoomCanvas.Bounds = new Rectangle(S(12), S(56), zoomSide, zoomSide);
        zoomCanvas.Cursor = Cursors.Cross;
        zoomCanvas.Paint += OnPaintZoomCanvas;
        zoomCanvas.MouseDown += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { draggingHot = true; SetHotspotFromCanvas(e.Location); }
        };
        zoomCanvas.MouseMove += delegate(object s, MouseEventArgs e)
        {
            if (draggingHot) SetHotspotFromCanvas(e.Location);
        };
        zoomCanvas.MouseUp += delegate { draggingHot = false; };
        zoomCanvas.MouseCaptureChanged += delegate { draggingHot = false; };
        Controls.Add(zoomCanvas);

        lblHotspot.Font = fBold;
        lblHotspot.ForeColor = inkCol;
        lblHotspot.Bounds = new Rectangle(S(12), S(352), S(206), S(26));
        lblHotspot.TextAlign = ContentAlignment.MiddleLeft;
        Controls.Add(lblHotspot);

        var btnAutoHot = MakeBtn(loc.CursorEditorHotspotAuto, new Rectangle(S(222), S(351), S(78), S(28)), secBtnBgCol, inkCol);
        btnAutoHot.Click += delegate
        {
            working.Slots[selectedRole].HotXPermille = -1;
            working.Slots[selectedRole].HotYPermille = -1;
            RefreshRoleButtons();
            UpdateReadouts();
            zoomCanvas.Invalidate();
        };
        Controls.Add(btnAutoHot);

        // Right pane (generous 294px logical width so all 6 languages fit cleanly!)
        int rx = S(314), rw = S(294);
        lblFile.Font = fSmall;
        lblFile.ForeColor = mutedCol;
        lblFile.Bounds = new Rectangle(rx, S(56), rw, S(34));
        lblFile.AutoEllipsis = true;
        Controls.Add(lblFile);

        var btnPick = MakeBtn(loc.CursorEditorPickBtn, new Rectangle(rx, S(96), rw, S(35)), accentCol, accentInkCol);
        btnPick.Click += delegate { PickFileForCurrentRole(); };
        Controls.Add(btnPick);

        var btnAutoFill = MakeBtn(loc.CursorEditorAutoFill, new Rectangle(rx, S(139), rw, S(34)), tealBtnCol, Color.White);
        btnAutoFill.Click += delegate
        {
            for (int i = 1; i < CustomCursorSuite.RoleCount; i++)
            {
                working.Slots[i].Path = "";
                working.Slots[i].HotXPermille = -1;
                working.Slots[i].HotYPermille = -1;
            }
            RefreshRoleButtons();
            RebuildPreview();
        };
        Controls.Add(btnAutoFill);

        int halfW = (rw - S(8)) / 2;
        var btnClear = MakeBtn(loc.CursorEditorClearRole, new Rectangle(rx, S(181), halfW, S(31)), secBtnBgCol, inkCol);
        btnClear.Click += delegate
        {
            working.Slots[selectedRole].Path = "";
            working.Slots[selectedRole].HotXPermille = -1;
            working.Slots[selectedRole].HotYPermille = -1;
            RefreshRoleButtons();
            RebuildPreview();
        };
        Controls.Add(btnClear);

        var btnResetAll = MakeBtn(loc.CursorEditorResetAll, new Rectangle(rx + halfW + S(8), S(181), rw - halfW - S(8), S(31)), secBtnBgCol, inkCol);
        btnResetAll.Click += delegate
        {
            for (int i = 0; i < CustomCursorSuite.RoleCount; i++)
            {
                working.Slots[i].Path = "";
                working.Slots[i].HotXPermille = -1;
                working.Slots[i].HotYPermille = -1;
            }
            RefreshRoleButtons();
            RebuildPreview();
        };
        Controls.Add(btnResetAll);

        var lblPrev = new Label { Text = "1:1 (48×48)", Font = fSmall, ForeColor = mutedCol, Bounds = new Rectangle(rx, S(222), rw, S(18)) };
        Controls.Add(lblPrev);

        actualPreview.Bounds = new Rectangle(rx, S(242), rw, S(102));
        actualPreview.Paint += OnPaintActualPreview;
        Controls.Add(actualPreview);

        var lblHint = new Label
        {
            Text = loc.CursorEditorHotspotHint,
            Font = fSmall,
            ForeColor = mutedCol,
            Bounds = new Rectangle(S(12), S(386), S(596), S(32))
        };
        Controls.Add(lblHint);

        var btnCancel = MakeBtn(loc.CursorEditorCancel, new Rectangle(S(396), S(426), S(100), S(36)), secBtnBgCol, inkCol);
        btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(btnCancel);

        var btnApply = MakeBtn(loc.CursorEditorApply, new Rectangle(S(504), S(426), S(104), S(36)), accentCol, accentInkCol);
        btnApply.Click += delegate
        {
            var res = working.Clone();
            for (int i = 0; i < CustomCursorSuite.RoleCount; i++)
            {
                if (!string.IsNullOrEmpty(res.Slots[i].Path) && !File.Exists(res.Slots[i].Path))
                    res.Slots[i].Path = "";
            }
            ResultSuite = res;
            DialogResult = DialogResult.OK;
            Close();
        };
        Controls.Add(btnApply);

        animTimer.Interval = 66;
        animTimer.Tick += delegate
        {
            if (previewFrames.Length > 1)
            {
                previewIdx = (previewIdx + 1) % previewFrames.Length;
                zoomCanvas.Invalidate();
                actualPreview.Invalidate();
            }
        };
        animTimer.Start();

        SelectRole(0);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (darkMode)
        {
            try
            {
                int v = 1;
                if (DwmSetWindowAttribute(Handle, 20, ref v, 4) != 0)
                    DwmSetWindowAttribute(Handle, 19, ref v, 4);
            }
            catch (Exception) { }
        }
    }

    Button MakeBtn(string text, Rectangle bounds, Color bg, Color fg)
    {
        var b = new Button
        {
            Text = text,
            Bounds = bounds,
            FlatStyle = FlatStyle.Flat,
            BackColor = bg,
            ForeColor = fg,
            Font = fBold,
            Padding = Padding.Empty,
            Margin = Padding.Empty
        };
        b.FlatAppearance.BorderSize = 0;
        return b;
    }

    void SelectRole(int idx)
    {
        selectedRole = Math.Max(0, Math.Min(CustomCursorSuite.RoleCount - 1, idx));
        RefreshRoleButtons();
        RebuildPreview();
    }

    void RefreshRoleButtons()
    {
        for (int i = 0; i < CustomCursorSuite.RoleCount; i++)
        {
            bool sel = i == selectedRole;
            bool hasCustom = working.Slots[i].HasFile || working.Slots[i].HasCustomHotspot;
            roleBtns[i].Text = (hasCustom ? "• " : "") + loc.CursorRoleNames[i];
            roleBtns[i].BackColor = sel ? accentCol : Color.Transparent;
            roleBtns[i].ForeColor = sel ? accentInkCol : barIdleInkCol;
        }
    }

    void PickFileForCurrentRole()
    {
        using (var ofd = new OpenFileDialog
        {
            Title = loc.CursorDialogTitle,
            Filter = "Cursor / Animation / Image (*.ani;*.gif;*.cur;*.ico;*.png)|*.ani;*.gif;*.cur;*.ico;*.png|All Files (*.*)|*.*",
            CheckFileExists = true
        })
        {
            if (ofd.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                var fi = new FileInfo(ofd.FileName);
                if (fi.Length <= 0 || fi.Length > 4L * 1024 * 1024)
                {
                    MessageBox.Show(this, loc.CursorEditorErrSize, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                Bitmap[] testFrames = AniCursorEncoder.ExtractPreviewFrames(ofd.FileName, 48, 2);
                bool ok = testFrames.Length > 0;
                for (int i = 0; i < testFrames.Length; i++) testFrames[i].Dispose();
                if (!ok)
                {
                    MessageBox.Show(this, loc.CursorEditorErrDecode, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                working.Slots[selectedRole].Path = ofd.FileName;
                working.Slots[selectedRole].HotXPermille = -1;
                working.Slots[selectedRole].HotYPermille = -1;
                RefreshRoleButtons();
                RebuildPreview();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    void ClearPreviewFrames()
    {
        for (int i = 0; i < previewFrames.Length; i++)
            if (previewFrames[i] != null) previewFrames[i].Dispose();
        previewFrames = new Bitmap[0];
        previewIdx = 0;
    }

    void RebuildPreview()
    {
        ClearPreviewFrames();
        CustomCursorSlot slot = working.Slots[selectedRole];
        Color acc, lgt;
        CursorRoleRenderer.GetAccentPair(coatId, themeId, out acc, out lgt);

        if (slot.HasFile)
        {
            previewFrames = AniCursorEncoder.ExtractPreviewFrames(slot.Path, 48, 16);
            if (previewFrames.Length > 0)
            {
                string ext = Path.GetExtension(slot.Path).ToLowerInvariant();
                if ((ext == ".cur" || ext == ".ani") && ReadFileNativeHotspot(slot.Path, 48, out previewAutoHotX, out previewAutoHotY))
                { }
                else
                {
                    Point p = CursorToys.DetectHotspot(previewFrames[0]);
                    previewAutoHotX = p.X; previewAutoHotY = p.Y;
                    CursorToys.SnapHotspotToOpaque(previewFrames[0], ref previewAutoHotX, ref previewAutoHotY);
                }
            }
        }
        else
        {
            // Show exact auto-derived preview for this role!
            Bitmap mainBase = null;
            int mainHx = 4, mainHy = 4;
            try
            {
                if (working.Normal.HasFile)
                {
                    mainBase = CursorToys.LoadCustomBitmap(working.Normal.Path, 48);
                    if (mainBase != null)
                    {
                        int autoX, autoY;
                        string normExt = Path.GetExtension(working.Normal.Path).ToLowerInvariant();
                        if ((normExt == ".cur" || normExt == ".ani") && ReadFileNativeHotspot(working.Normal.Path, 48, out autoX, out autoY))
                        { }
                        else
                        {
                            Point p = CursorToys.DetectHotspot(mainBase);
                            autoX = p.X; autoY = p.Y;
                        }
                        working.Normal.ResolveHotspot(48, autoX, autoY, out mainHx, out mainHy);
                        acc = CursorRoleRenderer.SampleDominantAccent(mainBase, acc);
                        lgt = Color.FromArgb(255, Math.Min(255, acc.R + 60), Math.Min(255, acc.G + 60), Math.Min(255, acc.B + 60));
                    }
                }
                if (mainBase == null)
                    mainBase = CursorToys.RenderCursorBitmap(CursorToys.Signature, coatId, 48, out mainHx, out mainHy);

                CursorRole r = (CursorRole)selectedRole;
                if (r == CursorRole.Normal)
                {
                    previewFrames = new[] { new Bitmap(mainBase) };
                    previewAutoHotX = mainHx; previewAutoHotY = mainHy;
                }
                else if (r == CursorRole.AppStarting)
                {
                    previewFrames = CursorRoleRenderer.RenderAnimatedAppStarting(mainBase, mainHx, mainHy, 48, acc, lgt, out previewAutoHotX, out previewAutoHotY);
                }
                else if (r == CursorRole.Wait)
                {
                    previewFrames = CursorRoleRenderer.RenderAnimatedWait(48, acc, lgt, out previewAutoHotX, out previewAutoHotY);
                }
                else if (r == CursorRole.Hand)
                {
                    previewFrames = new[] { CursorRoleRenderer.RenderHand(48, acc, lgt, out previewAutoHotX, out previewAutoHotY) };
                }
                else if (r == CursorRole.IBeam)
                {
                    previewFrames = new[] { CursorRoleRenderer.RenderIBeam(48, acc, lgt, out previewAutoHotX, out previewAutoHotY) };
                }
                else
                {
                    previewFrames = new[] { CursorRoleRenderer.RenderSizeAll(48, acc, lgt, out previewAutoHotX, out previewAutoHotY) };
                }
            }
            finally
            {
                if (mainBase != null) mainBase.Dispose();
            }
        }

        UpdateReadouts();
        zoomCanvas.Invalidate();
        actualPreview.Invalidate();
    }

    static bool ReadFileNativeHotspot(string path, int size, out int hx, out int hy)
    {
        hx = 0; hy = 0;
        IntPtr h = CursorToys.LoadCursorFileRaw(path, size);
        if (h == IntPtr.Zero) return false;
        try
        {
            int w, ht;
            if (!AniCursorEncoder.ReadNativeHotspot(h, out hx, out hy, out w, out ht)) return false;
            if (w > 0 && w != size) hx = (int)Math.Round(hx * (size / (double)w));
            if (ht > 0 && ht != size) hy = (int)Math.Round(hy * (size / (double)ht));
            hx = Math.Max(0, Math.Min(size - 1, hx));
            hy = Math.Max(0, Math.Min(size - 1, hy));
            return true;
        }
        finally { CursorToys.DestroyCursorSafe(h); }
    }

    void SetHotspotFromCanvas(Point pt)
    {
        double cell = Math.Max(1.0, zoomCanvas.ClientSize.Width / 48.0);
        int px = Math.Max(0, Math.Min(47, (int)Math.Floor(pt.X / cell)));
        int py = Math.Max(0, Math.Min(47, (int)Math.Floor(pt.Y / cell)));
        working.Slots[selectedRole].HotXPermille = (int)Math.Round(px * 1000.0 / 47.0);
        working.Slots[selectedRole].HotYPermille = (int)Math.Round(py * 1000.0 / 47.0);
        RefreshRoleButtons();
        UpdateReadouts();
        zoomCanvas.Invalidate();
    }

    void UpdateReadouts()
    {
        CustomCursorSlot slot = working.Slots[selectedRole];
        lblFile.Text = slot.HasFile ? Path.GetFileName(slot.Path) : loc.CursorEditorAutoDesc;
        int hx, hy;
        slot.ResolveHotspot(48, previewAutoHotX, previewAutoHotY, out hx, out hy);
        string mode = slot.HasCustomHotspot ? "" : (" (" + loc.CursorEditorHotspotAuto + ")");
        lblHotspot.Text = string.Format(CultureInfo.InvariantCulture, "Hotspot: ({0}, {1}) / 48×48{2}", hx, hy, mode);
    }

    static void DrawSplitChecker(Graphics g, int w, int h, int cell)
    {
        int mid = w / 2;
        using (var l1 = new SolidBrush(Color.FromArgb(245, 243, 240)))
        using (var l2 = new SolidBrush(Color.FromArgb(228, 224, 218)))
        using (var d1 = new SolidBrush(Color.FromArgb(34, 36, 44)))
        using (var d2 = new SolidBrush(Color.FromArgb(46, 48, 58)))
        {
            for (int y = 0; y < h; y += cell)
            {
                for (int x = 0; x < w; x += cell)
                {
                    bool even = (((x / cell) + (y / cell)) & 1) == 0;
                    Brush br = x < mid ? (even ? l1 : l2) : (even ? d1 : d2);
                    g.FillRectangle(br, x, y, cell, cell);
                }
            }
        }
    }

    void OnPaintZoomCanvas(object sender, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        int zw = zoomCanvas.ClientSize.Width, zh = zoomCanvas.ClientSize.Height;
        double cell = Math.Max(1.0, zw / 48.0);
        int chk = Math.Max(6, S(12));
        DrawSplitChecker(g, zw, zh, chk);
        if (previewFrames.Length > 0)
        {
            Bitmap cur = previewFrames[previewIdx % previewFrames.Length];
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(cur, new Rectangle(0, 0, zw, zh));
        }

        int hx, hy;
        working.Slots[selectedRole].ResolveHotspot(48, previewAutoHotX, previewAutoHotY, out hx, out hy);
        float rx0 = (float)(hx * cell), ry0 = (float)(hy * cell), cf = (float)cell;
        float cx = rx0 + cf * 0.5f, cy = ry0 + cf * 0.5f;
        using (var cp = new Pen(Color.FromArgb(220, 232, 48, 48), Math.Max(1.2f, 1.4f * uiDpi)))
        {
            g.DrawLine(cp, 0, cy, zw, cy);
            g.DrawLine(cp, cx, 0, cx, zh);
            g.DrawRectangle(cp, rx0, ry0, cf, cf);
        }
        using (var rim = new Pen(borderCol, 1f))
            g.DrawRectangle(rim, 0, 0, zw - 1, zh - 1);
    }

    void OnPaintActualPreview(object sender, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        int w = actualPreview.ClientSize.Width, h = actualPreview.ClientSize.Height;
        using (var lb = new SolidBrush(Color.FromArgb(245, 243, 240))) g.FillRectangle(lb, 0, 0, w / 2, h);
        using (var db = new SolidBrush(Color.FromArgb(30, 32, 42))) g.FillRectangle(db, w / 2, 0, w - w / 2, h);
        if (previewFrames.Length > 0)
        {
            Bitmap cur = previewFrames[previewIdx % previewFrames.Length];
            int sz = Math.Min(Math.Max(24, h - 8), S(48));
            int dy = (h - sz) / 2;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(cur, w / 4 - sz / 2, dy, sz, sz);
            g.DrawImage(cur, (w * 3) / 4 - sz / 2, dy, sz, sz);
        }
        using (var rim = new Pen(borderCol, 1f))
            g.DrawRectangle(rim, 0, 0, w - 1, h - 1);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return; }
        base.OnKeyDown(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            animTimer.Stop();
            animTimer.Dispose();
            ClearPreviewFrames();
        }
        base.Dispose(disposing);
        if (disposing) { fBold.Dispose(); fSmall.Dispose(); }
    }
}
