using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

// Pure C# procedural Windows cursor engine (SetSystemCursor + CreateIconIndirect):
// - Zero Registry modification + multi-guard automatic restoration
// - Clean initialized 1bpp AND-mask + 32bpp BGRA bitmap (zero undefined mask memory)
// - Replaces BOTH OCR_NORMAL (32512) & OCR_APPSTARTING (32650) + immediate SetCursor refresh
// - DPI & Windows Accessibility CursorSize aware
// - 24 Signature Props (Cats + Chiikawa + Secret Life of Pets + 6 Superheroes) + classic toys + verified opaque hotspots
internal static class CursorToys
{
    public const int Default   = 0;
    public const int Laser     = 1;
    public const int Fish      = 2;
    public const int Yarn      = 3;
    public const int Feather   = 4;
    public const int Mouse     = 5;
    public const int Dot       = 6;
    public const int Custom    = 7;
    public const int Signature = 8;  // Auto-follows active character's signature prop!
    public const int Sword     = 9;  // Rakko's warrior sword
    public const int Book      = 10; // Furuhonya's open storybook
    public const int Peach     = 11; // Momonga's sweet pink peach
    public const int Carrot    = 12; // Snowball's fresh key carrot
    public const int Count     = 13;

    const uint OCR_NORMAL = 32512;
    const uint OCR_APPSTARTING = 32650;
    const uint SPI_SETCURSORS = 0x0057;
    const uint IMAGE_CURSOR = 2;
    const uint LR_LOADFROMFILE = 0x00000010;
    const int SM_CXCURSOR = 13;

    [StructLayout(LayoutKind.Sequential)]
    struct ICONINFO
    {
        public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [DllImport("user32.dll")] static extern int GetSystemMetrics(int nIndex);
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr CreateIconIndirect(ref ICONINFO piconinfo);
    [DllImport("user32.dll", SetLastError = true)] static extern bool DestroyCursor(IntPtr hCursor);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetSystemCursor(IntPtr hcur, uint id);
    [DllImport("user32.dll")] static extern IntPtr LoadCursor(IntPtr hInst, IntPtr lpCursorName);
    [DllImport("user32.dll")] static extern IntPtr GetCursor();
    [DllImport("user32.dll")] static extern IntPtr SetCursor(IntPtr hCursor);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadImage(IntPtr hInst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);
    [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);
    [DllImport("gdi32.dll")] static extern IntPtr CreateBitmap(int nWidth, int nHeight, uint cPlanes, uint cBitsPerPel, byte[] lpvBits);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point pt, int mode);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);

    static readonly object Sync = new object();
    static bool applied;
    static bool hooksRegistered;
    static int currentId = Default;
    static int currentCoatId;
    static string currentCustomPath = "";

    public static bool IsActive { get { return applied; } }

    public static int GetCursorSize()
    {
        int baseSz = Math.Max(32, GetSystemMetrics(SM_CXCURSOR));
        try
        {
            uint dx, dy;
            IntPtr mon = MonitorFromPoint(Cursor.Position, 2);
            float dpiScale = (GetDpiForMonitor(mon, 0, out dx, out dy) == 0 && dx > 0) ? dx / 96f : 1f;
            int scaled = (int)Math.Round(32.0 * dpiScale);
            if (scaled > baseSz) baseSz = scaled;

            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Accessibility"))
            {
                if (key != null)
                {
                    object val = key.GetValue("CursorSize");
                    if (val is int)
                    {
                        int lv = (int)val;
                        if (lv >= 2 && lv <= 15)
                            baseSz = Math.Max(baseSz, (int)Math.Round(32.0 * dpiScale * (1.0 + (lv - 1) * 0.25)));
                    }
                }
            }
        }
        catch (Exception) { }
        if (baseSz < 32) baseSz = 32;
        if (baseSz > 128) baseSz = 128;
        return baseSz;
    }

    static void EnsureSafetyHooks()
    {
        if (hooksRegistered) return;
        hooksRegistered = true;
        AppDomain.CurrentDomain.ProcessExit += delegate { Restore(); };
        AppDomain.CurrentDomain.UnhandledException += delegate { Restore(); };
        try { SystemEvents.SessionEnding += delegate { Restore(); }; }
        catch (Exception) { }
    }

    public static void ForceImmediateVisualRefresh()
    {
        try
        {
            // Do not stomp on the 3D-stage horizontal drag cursor while user rotates the stage with arrow keys!
            if (GetCursor() == Cursors.SizeWE.Handle) return;
            IntPtr arrow = LoadCursor(IntPtr.Zero, (IntPtr)OCR_NORMAL);
            if (arrow != IntPtr.Zero)
            {
                // Briefly clear then re-apply OCR_NORMAL so Windows/DWM immediately redraws the updated cursor sprite!
                SetCursor(IntPtr.Zero);
                SetCursor(arrow);
            }
        }
        catch (Exception) { }
    }

    public static void ForceRestoreSystemCursors()
    {
        lock (Sync)
        {
            applied = false;
            currentId = Default;
            try { SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0); }
            catch (Exception) { }
            ForceImmediateVisualRefresh();
        }
    }

    public static void Restore()
    {
        lock (Sync)
        {
            if (!applied) return;
            applied = false;
            currentId = Default;
            try { SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0); }
            catch (Exception) { }
            ForceImmediateVisualRefresh();
        }
    }

    public static void ReapplyIfActive()
    {
        lock (Sync)
        {
            if (!applied || currentId == Default) return;
            ApplyLocked(currentId, currentCoatId, currentCustomPath);
        }
    }

    public static bool Apply(int toyId, int coatId, string customPath, bool testMode)
    {
        if (testMode) return true;
        lock (Sync)
        {
            return ApplyLocked(toyId, coatId, customPath);
        }
    }

    static bool ApplyLocked(int toyId, int coatId, string customPath)
    {
        EnsureSafetyHooks();
        if (toyId <= Default || toyId >= Count)
        {
            if (applied)
            {
                applied = false;
                currentId = Default;
                SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0);
                ForceImmediateVisualRefresh();
            }
            return true;
        }

        int size = GetCursorSize();
        IntPtr hNormal = BuildCursorHandle(toyId, coatId, customPath, size);
        if (hNormal == IntPtr.Zero) return false;

        if (!SetSystemCursor(hNormal, OCR_NORMAL))
        {
            DestroyCursor(hNormal);
            return false;
        }

        IntPtr hStarting = BuildCursorHandle(toyId, coatId, customPath, size);
        if (hStarting != IntPtr.Zero && !SetSystemCursor(hStarting, OCR_APPSTARTING))
            DestroyCursor(hStarting);

        applied = true;
        currentId = toyId;
        currentCoatId = coatId;
        currentCustomPath = customPath ?? "";
        ForceImmediateVisualRefresh();
        return true;
    }

    static IntPtr BuildCursorHandle(int toyId, int coatId, string customPath, int size)
    {
        if (toyId == Custom)
        {
            if (string.IsNullOrEmpty(customPath) || !File.Exists(customPath)) return IntPtr.Zero;
            string ext = Path.GetExtension(customPath).ToLowerInvariant();
            if (ext == ".cur")
            {
                IntPtr loaded = LoadImage(IntPtr.Zero, customPath, IMAGE_CURSOR, size, size, LR_LOADFROMFILE);
                if (loaded != IntPtr.Zero) return loaded;
            }
            using (var bmp = LoadCustomBitmap(customPath, size))
            {
                if (bmp == null) return IntPtr.Zero;
                Point hot = DetectHotspot(bmp);
                return CreateCursorFromBitmap(bmp, hot.X, hot.Y);
            }
        }
        int hx, hy;
        using (var bmp = RenderCursorBitmap(toyId, coatId, size, out hx, out hy))
            return CreateCursorFromBitmap(bmp, hx, hy);
    }

    // Visual fingerprint of current OCR_NORMAL cursor for live verification tests!
    public static long SystemArrowFingerprint()
    {
        using (var bmp = new Bitmap(48, 48, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                IntPtr hdc = g.GetHdc();
                try
                {
                    IntPtr hc = LoadCursor(IntPtr.Zero, (IntPtr)OCR_NORMAL);
                    DrawIconEx(hdc, 0, 0, hc, 48, 48, 0, IntPtr.Zero, 3);
                    GdiFlush();
                }
                finally { g.ReleaseHdc(hdc); }
            }
            long hash = 17;
            for (int y = 0; y < 48; y += 2)
                for (int x = 0; x < 48; x += 2)
                    hash = hash * 31 + bmp.GetPixel(x, y).ToArgb();
            return hash;
        }
    }

    public static Bitmap LoadCustomBitmap(string path, int size)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        try
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".cur")
            {
                IntPtr hCur = LoadImage(IntPtr.Zero, path, IMAGE_CURSOR, size, size, LR_LOADFROMFILE);
                if (hCur != IntPtr.Zero)
                {
                    try
                    {
                        var dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                        using (var g = Graphics.FromImage(dst))
                        {
                            g.Clear(Color.Transparent);
                            IntPtr hdc = g.GetHdc();
                            try
                            {
                                DrawIconEx(hdc, 0, 0, hCur, size, size, 0, IntPtr.Zero, 3);
                                GdiFlush();
                            }
                            finally { g.ReleaseHdc(hdc); }
                        }
                        return dst;
                    }
                    finally { DestroyCursor(hCur); }
                }
            }
            if (ext == ".ico")
            {
                using (var ico = new Icon(path, new Size(size, size)))
                using (var src = ico.ToBitmap())
                    return FitToSquare(src, size);
            }
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var raw = Image.FromStream(fs))
                return FitToSquare(raw, size);
        }
        catch (Exception) { return null; }
    }

    static Bitmap FitToSquare(Image src, int size)
    {
        var dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dst))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float pad = size * 0.04f;
            float avail = size - pad * 2;
            float scale = Math.Min(avail / Math.Max(1, src.Width), avail / Math.Max(1, src.Height));
            float dw = src.Width * scale, dh = src.Height * scale;
            g.DrawImage(src, (size - dw) * 0.5f, (size - dh) * 0.5f, dw, dh);
        }
        return dst;
    }

    static Point DetectHotspot(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        int bestDist = int.MaxValue, bx = 2, by = 2;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (bmp.GetPixel(x, y).A > 140)
                {
                    int d = x + y;
                    if (d < bestDist) { bestDist = d; bx = x; by = y; }
                }
        if (bestDist == int.MaxValue) return new Point(w / 2, h / 2);
        return new Point(Math.Min(w - 1, Math.Max(0, bx)), Math.Min(h - 1, Math.Max(0, by)));
    }

    // Properly initialized 32bpp BGRA color bitmap + 1bpp AND-mask (1=transparent, 0=opaque) — fixes BUG-04!
    static IntPtr CreateCursorFromBitmap(Bitmap bmp, int hotX, int hotY)
    {
        int w = bmp.Width, h = bmp.Height;
        byte[] bgra = new byte[w * h * 4];
        int maskRow = ((w + 15) / 16) * 2;
        byte[] mask = new byte[maskRow * h];
        for (int i = 0; i < mask.Length; i++) mask[i] = 0xFF;

        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < h; y++)
            {
                IntPtr rowPtr = new IntPtr(bd.Scan0.ToInt64() + y * bd.Stride);
                Marshal.Copy(rowPtr, bgra, y * w * 4, w * 4);
                int mOff = y * maskRow;
                int pOff = y * w * 4;
                for (int x = 0; x < w; x++)
                {
                    int pi = pOff + x * 4;
                    if (bgra[pi + 3] > 24)
                    {
                        mask[mOff + (x >> 3)] &= (byte)~(0x80 >> (x & 7));
                    }
                    else
                    {
                        // Zero color bytes where AND-mask=1 so RDP / software cursors never draw inverted XOR halos!
                        bgra[pi] = 0; bgra[pi + 1] = 0; bgra[pi + 2] = 0; bgra[pi + 3] = 0;
                    }
                }
            }
        }
        finally { bmp.UnlockBits(bd); }

        IntPtr hColor = IntPtr.Zero, hMask = IntPtr.Zero;
        try
        {
            hColor = CreateBitmap(w, h, 1, 32, bgra);
            hMask = CreateBitmap(w, h, 1, 1, mask);
            var info = new ICONINFO
            {
                fIcon = false,
                xHotspot = Math.Max(0, Math.Min(w - 1, hotX)),
                yHotspot = Math.Max(0, Math.Min(h - 1, hotY)),
                hbmMask = hMask,
                hbmColor = hColor
            };
            return CreateIconIndirect(ref info);
        }
        finally
        {
            if (hColor != IntPtr.Zero) DeleteObject(hColor);
            if (hMask != IntPtr.Zero) DeleteObject(hMask);
        }
    }

    public static PropKind ResolveProp(int toyId, int coatId)
    {
        if (toyId == Sword) return PropKind.Sword;
        if (toyId == Book) return PropKind.Book;
        if (toyId == Peach) return PropKind.Peach;
        if (toyId == Carrot) return PropKind.Carrot;
        if (toyId == Signature) return Characters.Get(coatId).SignatureProp;
        return PropKind.Fish;
    }

    // Guarantees the click hotspot ALWAYS lands on a visible opaque pixel (never transparent empty space — fixes BUG-08!).
    static void SnapHotspotToOpaque(Bitmap bmp, ref int hx, ref int hy)
    {
        int w = bmp.Width, h = bmp.Height;
        hx = Math.Max(0, Math.Min(w - 1, hx));
        hy = Math.Max(0, Math.Min(h - 1, hy));
        if (bmp.GetPixel(hx, hy).A >= 180) return;

        int bestD2 = int.MaxValue, bx = hx, by = hy;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (bmp.GetPixel(x, y).A >= 180)
                {
                    int dx = x - hx, dy = y - hy;
                    int d2 = dx * dx + dy * dy;
                    if (d2 < bestD2) { bestD2 = d2; bx = x; by = y; }
                }
            }
        }
        hx = bx; hy = by;
    }

    // Adds a crisp 1px soft white outer halo around opaque edges so dark cursors pop cleanly on Dark Mode / VS Code!
    static void ApplyCursorContrastHalo(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        byte[] src = new byte[w * h * 4];
        byte[] dst = new byte[w * h * 4];
        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < h; y++)
                Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + y * bd.Stride), src, y * w * 4, w * 4);
            Buffer.BlockCopy(src, 0, dst, 0, src.Length);

            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int idx = (row + x) * 4;
                    if (src[idx + 3] > 24) continue;
                    int maxN = 0;
                    if (x > 0) { int a1 = src[(row + x - 1) * 4 + 3]; if (a1 > maxN) maxN = a1; }
                    if (x + 1 < w) { int a2 = src[(row + x + 1) * 4 + 3]; if (a2 > maxN) maxN = a2; }
                    if (y > 0) { int a3 = src[(row - w + x) * 4 + 3]; if (a3 > maxN) maxN = a3; }
                    if (y + 1 < h) { int a4 = src[(row + w + x) * 4 + 3]; if (a4 > maxN) maxN = a4; }
                    if (maxN >= 110)
                    {
                        byte ha = (byte)Math.Min(215, (maxN * 215) / 255);
                        dst[idx] = 250; dst[idx + 1] = 252; dst[idx + 2] = 255; dst[idx + 3] = ha;
                    }
                    else
                    {
                        if (y > 0 && x > 0) { int d1 = src[(row - w + x - 1) * 4 + 3]; if (d1 > maxN) maxN = d1; }
                        if (y > 0 && x + 1 < w) { int d2 = src[(row - w + x + 1) * 4 + 3]; if (d2 > maxN) maxN = d2; }
                        if (y + 1 < h && x > 0) { int d3 = src[(row + w + x - 1) * 4 + 3]; if (d3 > maxN) maxN = d3; }
                        if (y + 1 < h && x + 1 < w) { int d4 = src[(row + w + x + 1) * 4 + 3]; if (d4 > maxN) maxN = d4; }
                        if (maxN >= 160)
                        {
                            byte ha = (byte)Math.Min(135, (maxN * 135) / 255);
                            dst[idx] = 250; dst[idx + 1] = 252; dst[idx + 2] = 255; dst[idx + 3] = ha;
                        }
                    }
                }
            }
            for (int y = 0; y < h; y++)
                Marshal.Copy(dst, y * w * 4, new IntPtr(bd.Scan0.ToInt64() + y * bd.Stride), w * 4);
        }
        finally { bmp.UnlockBits(bd); }
    }

    public static Bitmap RenderCursorBitmap(int toyId, int coatId, int size, out int hotX, out int hotY)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            DrawToyIcon(g, new RectangleF(0, 0, size, size), toyId, coatId, false, null, true);
        }
        switch (toyId)
        {
            case Laser:
            case Dot:
                hotX = size / 2; hotY = size / 2;
                break;
            case Yarn:
                hotX = (int)Math.Round(size * 0.28); hotY = (int)Math.Round(size * 0.28);
                break;
            case Book:
                hotX = (int)Math.Round(size * 0.22); hotY = (int)Math.Round(size * 0.26);
                break;
            case Peach:
                hotX = (int)Math.Round(size * 0.40); hotY = (int)Math.Round(size * 0.24);
                break;
            case Sword:
            case Carrot:
                hotX = (int)Math.Round(size * 0.16); hotY = (int)Math.Round(size * 0.16);
                break;
            case Signature:
            {
                PropKind pk = Characters.Get(coatId).SignatureProp;
                if (pk == PropKind.FlameOrb)
                {
                    hotX = (int)Math.Round(size * 0.47); hotY = (int)Math.Round(size * 0.14);
                }
                else if (pk == PropKind.StarWand)
                {
                    hotX = (int)Math.Round(size * 0.14); hotY = (int)Math.Round(size * 0.28);
                }
                else if (pk == PropKind.Sword || pk == PropKind.UsagiStaff || pk == PropKind.Carrot ||
                    pk == PropKind.Bone || pk == PropKind.Acorn || pk == PropKind.MixerWhisk ||
                    pk == PropKind.SunflowerSeed || pk == PropKind.LightningBolt ||
                    pk == PropKind.IceCrystal || pk == PropKind.RoastChicken)
                {
                    hotX = (int)Math.Round(size * 0.18); hotY = (int)Math.Round(size * 0.18);
                }
                else if (pk == PropKind.SasumataPink || pk == PropKind.SasumataBlue)
                {
                    hotX = (int)Math.Round(size * 0.22); hotY = (int)Math.Round(size * 0.14);
                }
                else if (pk == PropKind.CandyCane)
                {
                    hotX = (int)Math.Round(size * 0.36); hotY = (int)Math.Round(size * 0.24);
                }
                else if (pk == PropKind.Peach)
                {
                    hotX = (int)Math.Round(size * 0.40); hotY = (int)Math.Round(size * 0.24);
                }
                else if (pk == PropKind.TennisBall || pk == PropKind.ShadowMask)
                {
                    hotX = (int)Math.Round(size * 0.30); hotY = (int)Math.Round(size * 0.30);
                }
                else
                {
                    hotX = (int)Math.Round(size * 0.24); hotY = (int)Math.Round(size * 0.24);
                }
                break;
            }
            case Fish:
            case Feather:
            case Mouse:
                hotX = (int)Math.Round(size * 0.18); hotY = (int)Math.Round(size * 0.18);
                break;
            default:
                hotX = (int)Math.Round(size * 0.18); hotY = (int)Math.Round(size * 0.14);
                break;
        }
        // Snap hotspot onto the TRUE opaque prop silhouette BEFORE adding the outer white contrast halo!
        SnapHotspotToOpaque(bmp, ref hotX, ref hotY);
        if (toyId != Default && toyId != Laser && toyId != Dot)
            ApplyCursorContrastHalo(bmp);
        return bmp;
    }

    public static void DrawToyIcon(Graphics g, RectangleF r, int toyId, int coatId, bool darkBg, Bitmap customThumb, bool forCursor = false)
    {
        float s = Math.Min(r.Width, r.Height);
        float ox = r.X + (r.Width - s) * 0.5f;
        float oy = r.Y + (r.Height - s) * 0.5f;
        var st = g.Save();
        g.TranslateTransform(ox, oy);
        g.ScaleTransform(s / 32f, s / 32f);

        switch (toyId)
        {
            case Default:   DrawArrowIcon(g); break;
            case Laser:     DrawLaserIcon(g, forCursor); break;
            case Fish:      DrawFishIcon(g); break;
            case Yarn:      DrawYarnIcon(g); break;
            case Feather:   DrawFeatherIcon(g); break;
            case Mouse:     DrawMouseIcon(g); break;
            case Dot:       DrawDotIcon(g, forCursor); break;
            case Sword:     DrawPropIcon(g, PropKind.Sword); break;
            case Book:      DrawPropIcon(g, PropKind.Book); break;
            case Peach:     DrawPropIcon(g, PropKind.Peach); break;
            case Carrot:    DrawPropIcon(g, PropKind.Carrot); break;
            case Signature: DrawPropIcon(g, Characters.Get(coatId).SignatureProp); break;
            case Custom:
                if (customThumb != null) g.DrawImage(customThumb, 2f, 2f, 28f, 28f);
                else DrawCustomPlaceholderIcon(g, darkBg);
                break;
        }
        g.Restore(st);
    }

    public static void DrawPropIcon(Graphics g, PropKind prop)
    {
        switch (prop)
        {
            case PropKind.Sword:         DrawSwordIcon(g); break;
            case PropKind.Book:          DrawBookIcon(g); break;
            case PropKind.Peach:         DrawPeachIcon(g); break;
            case PropKind.SasumataPink:  DrawSasumataIcon(g, Color.FromArgb(248, 146, 184), Color.FromArgb(212, 86, 134)); break;
            case PropKind.SasumataBlue:  DrawSasumataIcon(g, Color.FromArgb(128, 184, 240), Color.FromArgb(72, 126, 192)); break;
            case PropKind.UsagiStaff:    DrawUsagiStaffIcon(g); break;
            case PropKind.DrinkCan:      DrawDrinkCanIcon(g); break;
            case PropKind.RamenBowl:     DrawRamenBowlIcon(g); break;
            case PropKind.Carrot:        DrawCarrotIcon(g); break;
            case PropKind.TennisBall:    DrawTennisBallIcon(g); break;
            case PropKind.Bone:          DrawBoneIcon(g); break;
            case PropKind.PinkPillow:    DrawPinkPillowIcon(g); break;
            case PropKind.RoastChicken:  DrawRoastChickenIcon(g); break;
            case PropKind.Acorn:         DrawAcornIcon(g); break;
            case PropKind.MixerWhisk:    DrawMixerWhiskIcon(g); break;
            case PropKind.SunflowerSeed: DrawSunflowerSeedIcon(g); break;
            case PropKind.CandyCane:     DrawCandyCaneIcon(g); break;
            case PropKind.LightningBolt: DrawLightningBoltIcon(g); break;
            case PropKind.FlameOrb:      DrawFlameOrbIcon(g); break;
            case PropKind.IceCrystal:    DrawIceCrystalIcon(g); break;
            case PropKind.EarthHammer:   DrawEarthHammerIcon(g); break;
            case PropKind.ShadowMask:    DrawShadowMaskIcon(g); break;
            case PropKind.StarWand:      DrawStarWandIcon(g); break;
            default:                     DrawFishIcon(g); break;
        }
    }

    // --- Signature Character Prop Vector Renderers (32x32 logical canvas, crisp HiDPI!) ---

    static void DrawSwordIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(45f);
        using (var ink = new Pen(Color.FromArgb(46, 38, 34), 1.65f) { LineJoin = LineJoin.Round })
        {
            PointF[] blade = {
                new PointF(-15.0f, 0f), new PointF(-10.2f, -3.5f),
                new PointF(5.0f, -3.3f), new PointF(5.0f, 3.3f), new PointF(-10.2f, 3.5f)
            };
            using (var br = new LinearGradientBrush(new RectangleF(-15, -4, 21, 8), Color.FromArgb(245, 250, 255), Color.FromArgb(156, 174, 196), 90f))
                g.FillPolygon(br, blade);
            using (var ridge = new Pen(Color.FromArgb(160, 255, 255, 255), 1.0f))
                g.DrawLine(ridge, -11.5f, 0f, 4.2f, 0f);
            g.DrawPolygon(ink, blade);
            using (var gold = new SolidBrush(Color.FromArgb(242, 186, 54)))
            {
                g.FillRectangle(gold, 4.2f, -7.2f, 3.0f, 14.4f); g.DrawRectangle(ink, 4.2f, -7.2f, 3.0f, 14.4f);
            }
            using (var grip = new SolidBrush(Color.FromArgb(124, 72, 42)))
            {
                g.FillRectangle(grip, 7.2f, -2.2f, 6.2f, 4.4f); g.DrawRectangle(ink, 7.2f, -2.2f, 6.2f, 4.4f);
            }
            using (var pom = new SolidBrush(Color.FromArgb(242, 186, 54)))
            {
                g.FillEllipse(pom, 12.2f, -2.8f, 4.2f, 5.6f); g.DrawEllipse(ink, 12.2f, -2.8f, 4.2f, 5.6f);
            }
        }
        g.Restore(st);
    }

    static void DrawBookIcon(Graphics g)
    {
        using (var ink = new Pen(Color.FromArgb(62, 42, 48), 1.65f) { LineJoin = LineJoin.Round })
        {
            using (var cov = new SolidBrush(Color.FromArgb(116, 166, 134)))
            {
                g.FillRectangle(cov, 3.2f, 7.8f, 25.6f, 18.2f); g.DrawRectangle(ink, 3.2f, 7.8f, 25.6f, 18.2f);
            }
            PointF[] leftP = { new PointF(4.8f, 7.0f), new PointF(15.6f, 8.6f), new PointF(15.6f, 24.4f), new PointF(4.8f, 22.8f) };
            PointF[] rightP = { new PointF(27.2f, 7.0f), new PointF(16.4f, 8.6f), new PointF(16.4f, 24.4f), new PointF(27.2f, 22.8f) };
            using (var pg = new SolidBrush(Color.FromArgb(255, 251, 238)))
            {
                g.FillPolygon(pg, leftP); g.DrawPolygon(ink, leftP);
                g.FillPolygon(pg, rightP); g.DrawPolygon(ink, rightP);
            }
            using (var txt = new Pen(Color.FromArgb(148, 128, 118), 1.15f) { StartCap = LineCap.Round })
            {
                for (int i = 0; i < 4; i++)
                {
                    float y = 11.4f + i * 2.9f;
                    g.DrawLine(txt, 7.2f, y - 0.5f, 13.4f, y + 0.3f);
                    g.DrawLine(txt, 18.6f, y + 0.3f, 24.8f, y - 0.5f);
                }
            }
            PointF[] rib = { new PointF(14.8f, 23.6f), new PointF(17.4f, 23.6f), new PointF(17.4f, 29.4f), new PointF(16.1f, 27.6f), new PointF(14.8f, 29.4f) };
            using (var rb = new SolidBrush(Color.FromArgb(236, 92, 118)))
            {
                g.FillPolygon(rb, rib); g.DrawPolygon(ink, rib);
            }
        }
    }

    static void DrawPeachIcon(Graphics g)
    {
        using (var ink = new Pen(Color.FromArgb(84, 46, 56), 1.65f) { LineJoin = LineJoin.Round })
        {
            using (var lf = new SolidBrush(Color.FromArgb(116, 198, 118)))
            {
                var st1 = g.Save(); g.TranslateTransform(13.0f, 7.8f); g.RotateTransform(-32f);
                g.FillEllipse(lf, -5.5f, -2.8f, 10.5f, 5.4f); g.DrawEllipse(ink, -5.5f, -2.8f, 10.5f, 5.4f); g.Restore(st1);
                var st2 = g.Save(); g.TranslateTransform(20.0f, 8.2f); g.RotateTransform(28f);
                g.FillEllipse(lf, -4.5f, -2.6f, 9.5f, 5.0f); g.DrawEllipse(ink, -4.5f, -2.6f, 9.5f, 5.0f); g.Restore(st2);
            }
            using (var pth = new GraphicsPath())
            {
                pth.AddBezier(16f, 8.5f, 26.5f, 8.0f, 28.5f, 21.5f, 16f, 28.2f);
                pth.AddBezier(16f, 28.2f, 3.5f, 21.5f, 5.5f, 8.0f, 16f, 8.5f);
                pth.CloseFigure();
                using (var br = new LinearGradientBrush(new RectangleF(4, 8, 24, 21), Color.FromArgb(255, 228, 232), Color.FromArgb(250, 126, 158), 115f))
                    g.FillPath(br, pth);
                g.DrawPath(ink, pth);
            }
            using (var cr = new Pen(Color.FromArgb(140, 214, 78, 112), 1.45f) { StartCap = LineCap.Round })
                g.DrawArc(cr, 11.5f, 10.5f, 8.5f, 15.0f, -65, 130);
            using (var hi = new SolidBrush(Color.FromArgb(175, 255, 252, 252)))
                g.FillEllipse(hi, 8.6f, 12.0f, 5.0f, 3.4f);
        }
    }

    static void DrawSasumataIcon(Graphics g, Color fillCol, Color darkCol)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(45f);
        using (var ink = new Pen(Color.FromArgb(62, 46, 52), 1.65f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            using (var shaft = new Pen(fillCol, 3.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var edge = new Pen(Color.FromArgb(62, 46, 52), 5.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(edge, -4.5f, 0f, 14.0f, 0f); g.DrawLine(shaft, -4.5f, 0f, 14.0f, 0f);
            }
            using (var forkEdge = new Pen(Color.FromArgb(62, 46, 52), 5.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var forkFill = new Pen(fillCol, 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawArc(forkEdge, -14.8f, -7.2f, 12.2f, 14.4f, -85, 170);
                g.DrawArc(forkFill, -14.8f, -7.2f, 12.2f, 14.4f, -85, 170);
            }
            using (var band = new SolidBrush(darkCol))
            {
                g.FillRectangle(band, -4.5f, -2.5f, 2.8f, 5.0f); g.DrawRectangle(ink, -4.5f, -2.5f, 2.8f, 5.0f);
            }
        }
        g.Restore(st);
    }

    static void DrawUsagiStaffIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(45f);
        using (var edge = new Pen(Color.FromArgb(64, 46, 32), 6.0f) { StartCap = LineCap.Round })
        using (var shaft = new Pen(Color.FromArgb(250, 212, 86), 3.6f) { StartCap = LineCap.Round })
        {
            g.DrawLine(edge, -12.0f, 0f, 12.0f, 0f); g.DrawLine(shaft, -12.0f, 0f, 12.0f, 0f);
        }
        using (var ink = new Pen(Color.FromArgb(64, 46, 32), 1.6f))
        using (var orb = new SolidBrush(Color.FromArgb(252, 134, 172)))
        {
            g.FillEllipse(orb, -15.2f, -3.6f, 7.2f, 7.2f); g.DrawEllipse(ink, -15.2f, -3.6f, 7.2f, 7.2f);
            g.FillEllipse(orb, 8.0f, -3.6f, 7.2f, 7.2f); g.DrawEllipse(ink, 8.0f, -3.6f, 7.2f, 7.2f);
        }
        g.Restore(st);
    }

    static void DrawDrinkCanIcon(Graphics g)
    {
        using (var ink = new Pen(Color.FromArgb(66, 44, 32), 1.65f) { LineJoin = LineJoin.Round })
        {
            using (var hPen = new Pen(Color.FromArgb(66, 44, 32), 4.0f))
            using (var hIn = new Pen(Color.FromArgb(255, 248, 224), 1.8f))
            {
                g.DrawArc(hPen, 19.5f, 12.0f, 7.2f, 10.5f, -90, 180);
                g.DrawArc(hIn, 19.5f, 12.0f, 7.2f, 10.5f, -90, 180);
            }
            using (var br = new LinearGradientBrush(new RectangleF(7, 9, 15, 19), Color.FromArgb(255, 214, 78), Color.FromArgb(228, 148, 32), 90f))
            {
                g.FillRectangle(br, 7.2f, 10.5f, 14.6f, 17.0f); g.DrawRectangle(ink, 7.2f, 10.5f, 14.6f, 17.0f);
            }
            using (var foam = new SolidBrush(Color.FromArgb(255, 253, 248)))
            {
                g.FillEllipse(foam, 6.2f, 6.2f, 7.5f, 6.8f); g.FillEllipse(foam, 11.2f, 4.8f, 8.2f, 7.6f); g.FillEllipse(foam, 15.8f, 6.4f, 7.0f, 6.6f);
                g.DrawArc(ink, 6.2f, 6.2f, 7.5f, 6.8f, 130, 160); g.DrawArc(ink, 11.2f, 4.8f, 8.2f, 7.6f, 195, 150); g.DrawArc(ink, 15.8f, 6.4f, 7.0f, 6.6f, 250, 160);
            }
        }
    }

    static void DrawRamenBowlIcon(Graphics g)
    {
        using (var ink = new Pen(Color.FromArgb(64, 38, 30), 1.65f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round })
        {
            using (var chop = new Pen(Color.FromArgb(148, 92, 48), 2.1f) { StartCap = LineCap.Round })
            {
                g.DrawLine(chop, 4.5f, 10.0f, 28.0f, 6.2f); g.DrawLine(chop, 4.5f, 13.0f, 28.0f, 9.6f);
            }
            using (var broth = new SolidBrush(Color.FromArgb(248, 206, 112)))
            {
                g.FillEllipse(broth, 5.2f, 10.2f, 21.6f, 9.5f); g.DrawEllipse(ink, 5.2f, 10.2f, 21.6f, 9.5f);
            }
            using (var naruto = new SolidBrush(Color.White))
            using (var swirl = new Pen(Color.FromArgb(244, 114, 154), 1.3f))
            {
                g.FillEllipse(naruto, 16.8f, 10.8f, 6.2f, 5.0f); g.DrawEllipse(ink, 16.8f, 10.8f, 6.2f, 5.0f);
                g.DrawArc(swirl, 18.4f, 11.8f, 3.0f, 2.8f, 0, 290);
            }
            using (var grn = new SolidBrush(Color.FromArgb(92, 186, 98))) g.FillEllipse(grn, 9.5f, 12.0f, 4.6f, 3.2f);
            using (var bowl = new GraphicsPath())
            {
                bowl.AddArc(4.2f, 10.2f, 23.6f, 17.6f, 0, 180); bowl.CloseFigure();
                using (var br = new LinearGradientBrush(new RectangleF(4, 14, 24, 14), Color.FromArgb(234, 76, 62), Color.FromArgb(176, 38, 32), 90f))
                    g.FillPath(br, bowl);
                g.DrawPath(ink, bowl);
            }
            using (var stripe = new Pen(Color.FromArgb(248, 206, 92), 1.6f)) g.DrawLine(stripe, 6.6f, 18.6f, 25.4f, 18.6f);
        }
    }

    static void DrawCarrotIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(45f);
        using (var ink = new Pen(Color.FromArgb(72, 42, 22), 1.65f) { LineJoin = LineJoin.Round })
        {
            using (var leaf = new SolidBrush(Color.FromArgb(88, 192, 92)))
            {
                PointF[] l1 = { new PointF(7.5f, 0f), new PointF(14.5f, -5.2f), new PointF(13.0f, -0.8f) };
                PointF[] l2 = { new PointF(7.5f, 0f), new PointF(15.2f, 0f), new PointF(13.2f, 2.6f) };
                PointF[] l3 = { new PointF(7.5f, 0f), new PointF(14.0f, 5.2f), new PointF(11.5f, 1.5f) };
                g.FillPolygon(leaf, l1); g.DrawPolygon(ink, l1);
                g.FillPolygon(leaf, l2); g.DrawPolygon(ink, l2);
                g.FillPolygon(leaf, l3); g.DrawPolygon(ink, l3);
            }
            using (var body = new GraphicsPath())
            {
                body.AddBezier(-14.6f, 0f, -8.5f, -5.0f, 3.0f, -6.5f, 8.2f, -4.0f);
                body.AddBezier(8.2f, -4.0f, 10.2f, -1.8f, 10.2f, 1.8f, 8.2f, 4.0f);
                body.AddBezier(8.2f, 4.0f, 3.0f, 6.5f, -8.5f, 5.0f, -14.6f, 0f);
                body.CloseFigure();
                using (var br = new LinearGradientBrush(new RectangleF(-15, -6, 26, 12), Color.FromArgb(255, 166, 62), Color.FromArgb(232, 96, 28), 90f))
                    g.FillPath(br, body);
                using (var line = new Pen(Color.FromArgb(150, 178, 66, 16), 1.25f) { StartCap = LineCap.Round })
                {
                    g.DrawLine(line, -4.5f, -2.5f, -4.5f, 1.0f);
                    g.DrawLine(line, 0.5f, -0.5f, 0.5f, 3.5f);
                    g.DrawLine(line, 4.5f, -3.5f, 4.5f, 0.5f);
                }
                g.DrawPath(ink, body);
            }
        }
        g.Restore(st);
    }

    static void DrawTennisBallIcon(Graphics g)
    {
        RectangleF ball = new RectangleF(4.2f, 4.2f, 23.6f, 23.6f);
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(ball);
            using (var br = new LinearGradientBrush(ball, Color.FromArgb(212, 245, 66), Color.FromArgb(130, 194, 24), 135f))
                g.FillPath(br, gp);
            var sv = g.Save();
            g.SetClip(gp);
            using (var seam = new Pen(Color.FromArgb(245, 255, 255, 250), 2.1f) { StartCap = LineCap.Round })
            {
                g.DrawArc(seam, -6.5f, 6.5f, 17f, 19f, -70, 140);
                g.DrawArc(seam, 21.5f, 6.5f, 17f, 19f, 110, 140);
            }
            using (var hi = new SolidBrush(Color.FromArgb(115, 255, 255, 255)))
                g.FillEllipse(hi, 9.0f, 7.2f, 6.5f, 4.2f);
            g.Restore(sv);
            using (var ink = new Pen(Color.FromArgb(52, 74, 22), 1.75f))
                g.DrawPath(ink, gp);
        }
    }

    static void DrawBoneIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(45f);
        using (var ink = new Pen(Color.FromArgb(78, 64, 54), 1.65f))
        using (var fill = new SolidBrush(Color.FromArgb(255, 250, 238)))
        {
            g.FillEllipse(fill, -12.5f, -6.2f, 6.6f, 6.6f); g.FillEllipse(fill, -12.5f, -0.4f, 6.6f, 6.6f);
            g.FillEllipse(fill, 5.9f, -6.2f, 6.6f, 6.6f); g.FillEllipse(fill, 5.9f, -0.4f, 6.6f, 6.6f);
            g.FillRectangle(fill, -8.2f, -3.2f, 16.4f, 6.4f);
            g.DrawEllipse(ink, -12.5f, -6.2f, 6.6f, 6.6f); g.DrawEllipse(ink, -12.5f, -0.4f, 6.6f, 6.6f);
            g.DrawEllipse(ink, 5.9f, -6.2f, 6.6f, 6.6f); g.DrawEllipse(ink, 5.9f, -0.4f, 6.6f, 6.6f);
            g.FillRectangle(fill, -8.6f, -2.5f, 17.2f, 5.0f);
            g.DrawLine(ink, -7.2f, -3.2f, 7.2f, -3.2f);
            g.DrawLine(ink, -7.2f, 3.2f, 7.2f, 3.2f);
        }
        g.Restore(st);
    }

    static void DrawPinkPillowIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(-35f);
        using (var gp = new GraphicsPath())
        {
            gp.AddBezier(0, 10.5f, -13.5f, 2.0f, -13.0f, -9.8f, 0, -3.2f);
            gp.AddBezier(0, -3.2f, 13.0f, -9.8f, 13.5f, 2.0f, 0, 10.5f);
            gp.CloseFigure();
            using (var lace = new Pen(Color.FromArgb(255, 245, 248), 3.4f) { LineJoin = LineJoin.Round }) g.DrawPath(lace, gp);
            using (var br = new LinearGradientBrush(new RectangleF(-12, -10, 24, 22), Color.FromArgb(255, 168, 206), Color.FromArgb(232, 74, 138), 110f))
                g.FillPath(br, gp);
            using (var hi = new SolidBrush(Color.FromArgb(145, 255, 245, 250))) g.FillEllipse(hi, -7.5f, -5.2f, 5.2f, 3.2f);
            using (var ink = new Pen(Color.FromArgb(118, 36, 72), 1.6f) { LineJoin = LineJoin.Round }) g.DrawPath(ink, gp);
        }
        g.Restore(st);
    }

    static void DrawRoastChickenIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(45f);
        using (var ink = new Pen(Color.FromArgb(84, 42, 18), 1.65f) { LineJoin = LineJoin.Round })
        {
            using (var bone = new SolidBrush(Color.FromArgb(255, 250, 240)))
            {
                g.FillRectangle(bone, 3.5f, -2.1f, 9.5f, 4.2f);
                g.FillEllipse(bone, 10.6f, -4.4f, 4.4f, 4.4f);
                g.FillEllipse(bone, 10.6f, 0.0f, 4.4f, 4.4f);
                g.DrawRectangle(ink, 3.5f, -2.1f, 9.5f, 4.2f);
                g.DrawEllipse(ink, 10.6f, -4.4f, 4.4f, 4.4f);
                g.DrawEllipse(ink, 10.6f, 0.0f, 4.4f, 4.4f);
            }
            using (var meat = new GraphicsPath())
            {
                meat.AddBezier(-13.8f, 0f, -12.8f, -8.4f, 1.5f, -8.0f, 6.2f, -2.2f);
                meat.AddBezier(6.2f, -2.2f, 7.2f, 0f, 7.2f, 0f, 6.2f, 2.2f);
                meat.AddBezier(6.2f, 2.2f, 1.5f, 8.0f, -12.8f, 8.4f, -13.8f, 0f);
                meat.CloseFigure();
                using (var br = new LinearGradientBrush(new RectangleF(-14, -8, 22, 16), Color.FromArgb(248, 168, 56), Color.FromArgb(178, 82, 22), 90f))
                    g.FillPath(br, meat);
                using (var hi = new SolidBrush(Color.FromArgb(130, 255, 232, 175))) g.FillEllipse(hi, -9.8f, -4.4f, 7.5f, 3.2f);
                g.DrawPath(ink, meat);
            }
        }
        g.Restore(st);
    }

    static void DrawAcornIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(45f);
        using (var ink = new Pen(Color.FromArgb(62, 34, 16), 1.65f) { LineJoin = LineJoin.Round })
        {
            using (var nut = new GraphicsPath())
            {
                nut.AddBezier(-13.5f, 0f, -7.5f, -7.2f, 1.8f, -7.8f, 4.5f, -5.8f);
                nut.AddLine(4.5f, -5.8f, 4.5f, 5.8f);
                nut.AddBezier(4.5f, 5.8f, 1.8f, 7.8f, -7.5f, 7.2f, -13.5f, 0f);
                nut.CloseFigure();
                using (var br = new LinearGradientBrush(new RectangleF(-14, -8, 20, 16), Color.FromArgb(214, 134, 62), Color.FromArgb(148, 74, 28), 90f))
                    g.FillPath(br, nut);
                using (var hi = new SolidBrush(Color.FromArgb(130, 255, 226, 180))) g.FillEllipse(hi, -7.5f, -4.2f, 6.2f, 2.6f);
                g.DrawPath(ink, nut);
            }
            using (var cap = new SolidBrush(Color.FromArgb(108, 62, 30)))
            {
                g.FillEllipse(cap, 2.2f, -8.2f, 8.6f, 16.4f);
                g.DrawEllipse(ink, 2.2f, -8.2f, 8.6f, 16.4f);
            }
            using (var stem = new Pen(Color.FromArgb(72, 40, 18), 2.4f) { StartCap = LineCap.Round })
                g.DrawLine(stem, 10.2f, 0f, 14.2f, -1.2f);
        }
        g.Restore(st);
    }

    static void DrawMixerWhiskIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(45f);
        using (var ink = new Pen(Color.FromArgb(46, 54, 68), 2.6f) { StartCap = LineCap.Round })
        using (var wire = new Pen(Color.FromArgb(236, 242, 250), 1.35f) { StartCap = LineCap.Round })
        {
            // Wire whisk loops pointing left (-14.5, 0)
            g.DrawEllipse(ink, -14.2f, -6.2f, 18.0f, 12.4f);
            g.DrawEllipse(wire, -14.2f, -6.2f, 18.0f, 12.4f);
            g.DrawEllipse(ink, -13.6f, -3.2f, 17.4f, 6.4f);
            g.DrawEllipse(wire, -13.6f, -3.2f, 17.4f, 6.4f);
            g.DrawLine(ink, -14.0f, 0f, 4.0f, 0f);
            g.DrawLine(wire, -14.0f, 0f, 4.0f, 0f);
        }
        using (var ink2 = new Pen(Color.FromArgb(42, 48, 60), 1.55f))
        using (var hnd = new LinearGradientBrush(new RectangleF(3, -3, 12, 6), Color.FromArgb(88, 172, 232), Color.FromArgb(36, 112, 186), 90f))
        {
            g.FillRectangle(hnd, 3.6f, -2.8f, 10.6f, 5.6f);
            g.DrawRectangle(ink2, 3.6f, -2.8f, 10.6f, 5.6f);
        }
        g.Restore(st);
    }

    static void DrawSunflowerSeedIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(45f);
        using (var ink = new Pen(Color.FromArgb(38, 34, 32), 1.7f) { LineJoin = LineJoin.Round })
        using (var seed = new GraphicsPath())
        {
            seed.AddBezier(-14.2f, 0f, -6.0f, -7.8f, 8.2f, -8.4f, 12.4f, 0f);
            seed.AddBezier(12.4f, 0f, 8.2f, 8.4f, -6.0f, 7.8f, -14.2f, 0f);
            seed.CloseFigure();
            using (var bg = new SolidBrush(Color.FromArgb(44, 42, 48))) g.FillPath(bg, seed);
            var sv = g.Save();
            g.SetClip(seed);
            using (var stp = new Pen(Color.FromArgb(246, 240, 224), 2.1f) { StartCap = LineCap.Round })
            {
                g.DrawLine(stp, -12.0f, 0f, 12.0f, 0f);
                g.DrawArc(stp, -14.0f, -8.0f, 26.0f, 7.0f, 180, 180);
                g.DrawArc(stp, -14.0f, 1.0f, 26.0f, 7.0f, 0, 180);
            }
            g.Restore(sv);
            g.DrawPath(ink, seed);
        }
        g.Restore(st);
    }

    static void DrawCandyCaneIcon(Graphics g)
    {
        using (var edge = new Pen(Color.FromArgb(72, 30, 30), 7.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var wht = new Pen(Color.FromArgb(255, 252, 250), 4.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var red = new Pen(Color.FromArgb(228, 52, 46), 4.6f) { DashStyle = DashStyle.Dash })
        using (var gp = new GraphicsPath())
        {
            gp.AddArc(9.5f, 5.2f, 11.5f, 11.5f, 180, 180);
            gp.AddLine(21.0f, 11.0f, 21.0f, 26.8f);
            g.DrawPath(edge, gp); g.DrawPath(wht, gp); g.DrawPath(red, gp);
        }
    }

    // --- 6 Superhero Signature Props ---

    static void DrawLightningBoltIcon(Graphics g)
    {
        PointF[] pts = {
            new PointF(6.0f, 3.5f), new PointF(21.5f, 3.5f), new PointF(14.8f, 13.8f),
            new PointF(24.5f, 13.8f), new PointF(11.0f, 28.8f), new PointF(14.2f, 17.6f), new PointF(7.2f, 17.6f)
        };
        using (var br = new LinearGradientBrush(new RectangleF(5, 3, 20, 26), Color.FromArgb(255, 240, 110), Color.FromArgb(39, 196, 245), 120f))
        using (var ink = new Pen(Color.FromArgb(38, 28, 72), 1.7f) { LineJoin = LineJoin.Round })
        {
            g.FillPolygon(br, pts); g.DrawPolygon(ink, pts);
        }
    }

    static void DrawFlameOrbIcon(Graphics g)
    {
        using (var outer = new GraphicsPath())
        using (var inner = new GraphicsPath())
        {
            outer.AddBezier(15.0f, 3.2f, 26.0f, 11.5f, 27.5f, 26.5f, 16.0f, 28.2f);
            outer.AddBezier(16.0f, 28.2f, 4.5f, 26.5f, 5.5f, 12.0f, 15.0f, 3.2f);
            outer.CloseFigure();
            inner.AddBezier(15.5f, 11.5f, 21.0f, 16.5f, 21.5f, 24.5f, 16.0f, 25.5f);
            inner.AddBezier(16.0f, 25.5f, 10.5f, 24.5f, 10.5f, 16.5f, 15.5f, 11.5f);
            inner.CloseFigure();
            using (var br = new LinearGradientBrush(new RectangleF(5, 3, 22, 26), Color.FromArgb(255, 196, 46), Color.FromArgb(232, 53, 43), 90f))
            using (var core = new SolidBrush(Color.FromArgb(255, 248, 192)))
            using (var ink = new Pen(Color.FromArgb(92, 24, 18), 1.65f) { LineJoin = LineJoin.Round })
            {
                g.FillPath(br, outer); g.FillPath(core, inner); g.DrawPath(ink, outer);
            }
        }
    }

    static void DrawIceCrystalIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        using (var edge = new Pen(Color.FromArgb(32, 82, 134), 4.0f) { StartCap = LineCap.Round })
        using (var fill = new Pen(Color.FromArgb(140, 224, 252), 2.1f) { StartCap = LineCap.Round })
        {
            for (int i = 0; i < 6; i++)
            {
                double a = i * Math.PI / 3.0 - Math.PI / 6.0;
                float x = (float)Math.Cos(a) * 11.8f, y = (float)Math.Sin(a) * 11.8f;
                g.DrawLine(edge, 0, 0, x, y); g.DrawLine(fill, 0, 0, x, y);
            }
        }
        using (var core = new SolidBrush(Color.White)) g.FillEllipse(core, -3.2f, -3.2f, 6.4f, 6.4f);
        g.Restore(st);
    }

    static void DrawEarthHammerIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(45f);
        using (var ink = new Pen(Color.FromArgb(52, 40, 32), 1.7f) { LineJoin = LineJoin.Round })
        {
            using (var handle = new SolidBrush(Color.FromArgb(156, 98, 52)))
            {
                g.FillRectangle(handle, -1.0f, -2.2f, 15.0f, 4.4f); g.DrawRectangle(ink, -1.0f, -2.2f, 15.0f, 4.4f);
            }
            using (var head = new LinearGradientBrush(new RectangleF(-13, -8, 14, 16), Color.FromArgb(172, 158, 142), Color.FromArgb(108, 96, 84), 90f))
            {
                g.FillRectangle(head, -12.5f, -7.5f, 12.2f, 15.0f); g.DrawRectangle(ink, -12.5f, -7.5f, 12.2f, 15.0f);
            }
        }
        g.Restore(st);
    }

    static void DrawShadowMaskIcon(Graphics g)
    {
        using (var gp = new GraphicsPath())
        {
            gp.AddBezier(4.0f, 12.0f, 10.0f, 8.0f, 22.0f, 8.0f, 28.0f, 12.0f);
            gp.AddBezier(28.0f, 12.0f, 29.0f, 21.0f, 20.0f, 24.5f, 16.0f, 19.2f);
            gp.AddBezier(16.0f, 19.2f, 12.0f, 24.5f, 3.0f, 21.0f, 4.0f, 12.0f);
            gp.CloseFigure();
            using (var br = new LinearGradientBrush(new RectangleF(3, 8, 26, 17), Color.FromArgb(122, 79, 224), Color.FromArgb(42, 28, 86), 90f))
            using (var ink = new Pen(Color.FromArgb(245, 242, 255), 1.5f) { LineJoin = LineJoin.Round })
            using (var eye = new SolidBrush(Color.FromArgb(124, 240, 180)))
            {
                g.FillPath(br, gp); g.DrawPath(ink, gp);
                g.FillEllipse(eye, 8.2f, 13.5f, 5.2f, 3.6f);
                g.FillEllipse(eye, 18.6f, 13.5f, 5.2f, 3.6f);
            }
        }
    }

    static void DrawStarWandIcon(Graphics g)
    {
        using (var stick = new Pen(Color.FromArgb(240, 86, 154), 3.4f) { StartCap = LineCap.Round })
        using (var edge = new Pen(Color.FromArgb(84, 30, 62), 5.2f) { StartCap = LineCap.Round })
        {
            g.DrawLine(edge, 13.5f, 13.5f, 27.0f, 27.0f);
            g.DrawLine(stick, 13.5f, 13.5f, 27.0f, 27.0f);
        }
        var pts = new PointF[10];
        for (int i = 0; i < 10; i++)
        {
            double ang = -Math.PI * 0.5 + i * Math.PI / 5.0;
            float r = (i & 1) == 0 ? 8.8f : 4.0f;
            pts[i] = new PointF(11.5f + (float)Math.Cos(ang) * r, 11.5f + (float)Math.Sin(ang) * r);
        }
        using (var star = new SolidBrush(Color.FromArgb(255, 206, 56)))
        using (var ink = new Pen(Color.FromArgb(98, 58, 16), 1.55f) { LineJoin = LineJoin.Round })
        {
            g.FillPolygon(star, pts); g.DrawPolygon(ink, pts);
        }
    }

    static void DrawDotIcon(Graphics g, bool forCursor)
    {
        float r = forCursor ? 4.4f : 5.6f;
        using (var sh = new SolidBrush(Color.FromArgb(48, 0, 0, 0)))
            g.FillEllipse(sh, 16f - r - 1.6f, 16f - r - 1.0f, (r + 1.6f) * 2f, (r + 1.6f) * 2f);
        using (var halo = new SolidBrush(Color.White))
            g.FillEllipse(halo, 16f - r - 1.8f, 16f - r - 1.8f, (r + 1.8f) * 2f, (r + 1.8f) * 2f);
        using (var core = new SolidBrush(Color.FromArgb(245, 28, 30, 38)))
            g.FillEllipse(core, 16f - r, 16f - r, r * 2f, r * 2f);
        using (var hi = new SolidBrush(Color.FromArgb(190, 255, 255, 255)))
            g.FillEllipse(hi, 16f - r * 0.45f, 16f - r * 0.55f, r * 0.5f, r * 0.5f);
    }

    static void DrawArrowIcon(Graphics g)
    {
        PointF[] arrow = {
            new PointF(5.5f, 3.5f), new PointF(5.5f, 25.5f), new PointF(10.8f, 20.6f),
            new PointF(14.8f, 28.4f), new PointF(18.0f, 26.8f), new PointF(14.0f, 19.0f), new PointF(21.4f, 18.6f)
        };
        using (var sh = new SolidBrush(Color.FromArgb(42, 20, 18, 16)))
        {
            var sp = new PointF[arrow.Length];
            for (int i = 0; i < arrow.Length; i++) sp[i] = new PointF(arrow[i].X + 1.1f, arrow[i].Y + 1.4f);
            g.FillPolygon(sh, sp);
        }
        using (var fill = new SolidBrush(Color.White))
        using (var pen = new Pen(Color.FromArgb(34, 30, 34), 1.85f) { LineJoin = LineJoin.Round })
        {
            g.FillPolygon(fill, arrow); g.DrawPolygon(pen, arrow);
        }
    }

    static void DrawLaserIcon(Graphics g, bool forCursor)
    {
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(1f, 1f, 30f, 30f);
            using (var pgb = new PathGradientBrush(gp))
            {
                pgb.CenterColor = Color.FromArgb(forCursor ? 210 : 185, 255, 36, 48);
                pgb.SurroundColors = new[] { Color.FromArgb(0, 255, 24, 38) };
                pgb.FocusScales = new PointF(0.28f, 0.28f);
                g.FillPath(pgb, gp);
            }
        }
        using (var mid = new SolidBrush(Color.FromArgb(242, 255, 42, 52))) g.FillEllipse(mid, 10.2f, 10.2f, 11.6f, 11.6f);
        using (var ring = new Pen(Color.FromArgb(145, 255, 196, 202), 1.0f)) g.DrawEllipse(ring, 10.8f, 10.8f, 10.4f, 10.4f);
        using (var core = new SolidBrush(Color.FromArgb(255, 255, 246, 246))) g.FillEllipse(core, 13.0f, 13.0f, 6.0f, 6.0f);
    }

    static void DrawFishIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(45f);
        PointF[] tail = { new PointF(6.5f, 0f), new PointF(14.5f, -5.8f), new PointF(12.2f, 0f), new PointF(14.5f, 5.8f) };
        using (var tFill = new SolidBrush(Color.FromArgb(228, 154, 68)))
        using (var outline = new Pen(Color.FromArgb(72, 38, 16), 1.75f) { LineJoin = LineJoin.Round })
        {
            g.FillPolygon(tFill, tail); g.DrawPolygon(outline, tail);
            using (var fin = new GraphicsPath())
            {
                fin.AddBezier(-2f, -4.5f, 1.5f, -8.8f, 5.2f, -7.8f, 5.5f, -3.8f); fin.CloseFigure();
                g.FillPath(tFill, fin); g.DrawPath(outline, fin);
            }
            using (var body = new GraphicsPath())
            {
                body.AddBezier(-14.5f, 0f, -9.5f, -7.2f, 3.0f, -6.5f, 8.8f, 0f);
                body.AddBezier(8.8f, 0f, 3.0f, 6.5f, -9.5f, 7.2f, -14.5f, 0f);
                body.CloseFigure();
                using (var br = new LinearGradientBrush(new RectangleF(-15, -7, 25, 14), Color.FromArgb(255, 224, 140), Color.FromArgb(204, 118, 42), 90f))
                    g.FillPath(br, body);
                using (var hi = new SolidBrush(Color.FromArgb(145, 255, 245, 212))) g.FillEllipse(hi, -9.5f, -3.5f, 12.0f, 3.6f);
                using (var stripe = new Pen(Color.FromArgb(135, 134, 66, 22), 1.25f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawArc(stripe, -4.2f, -3.8f, 3.4f, 7.6f, 250, 140);
                    g.DrawArc(stripe, -0.2f, -3.4f, 3.2f, 6.8f, 250, 140);
                    g.DrawArc(stripe, 3.4f, -2.6f, 2.6f, 5.2f, 250, 140);
                }
                g.DrawPath(outline, body);
            }
            using (var gill = new Pen(Color.FromArgb(145, 86, 44, 18), 1.3f) { StartCap = LineCap.Round }) g.DrawArc(gill, -7.8f, -3.4f, 3.8f, 6.8f, 290, 140);
            using (var eye = new SolidBrush(Color.FromArgb(36, 24, 18))) g.FillEllipse(eye, -10.8f, -2.5f, 3.1f, 3.1f);
            using (var glint = new SolidBrush(Color.White)) g.FillEllipse(glint, -10.3f, -2.1f, 1.2f, 1.2f);
        }
        g.Restore(st);
    }

    static void DrawYarnIcon(Graphics g)
    {
        using (var tailPen = new Pen(Color.FromArgb(218, 72, 122), 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawBezier(tailPen, 21.5f, 22.5f, 26.8f, 24.0f, 23.2f, 28.8f, 29.2f, 28.4f);
        RectangleF ball = new RectangleF(4.2f, 4.2f, 21.2f, 21.2f);
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(ball);
            using (var br = new LinearGradientBrush(ball, Color.FromArgb(255, 158, 192), Color.FromArgb(222, 72, 124), 135f))
                g.FillPath(br, gp);
            var clipSave = g.Save();
            g.SetClip(gp);
            using (var arcHi = new Pen(Color.FromArgb(185, 255, 218, 232), 1.55f) { StartCap = LineCap.Round })
            using (var arcLo = new Pen(Color.FromArgb(145, 162, 34, 82), 1.45f) { StartCap = LineCap.Round })
            {
                g.DrawArc(arcLo, 2f, 8f, 19f, 14f, 195, 150); g.DrawArc(arcHi, 2f, 6.4f, 19f, 14f, 195, 150);
                g.DrawArc(arcLo, 6f, 13f, 20f, 14f, 195, 145); g.DrawArc(arcHi, 6f, 11.4f, 20f, 14f, 195, 145);
                g.DrawArc(arcLo, 10f, 1f, 14f, 22f, 105, 145); g.DrawArc(arcHi, 11.6f, 1f, 14f, 22f, 105, 145);
                g.DrawArc(arcLo, 4f, 1f, 14f, 22f, 110, 140);
            }
            using (var hi = new SolidBrush(Color.FromArgb(120, 255, 250, 252))) g.FillEllipse(hi, 7.6f, 6.8f, 6.2f, 4.2f);
            g.Restore(clipSave);
            using (var edge = new Pen(Color.FromArgb(92, 26, 54), 1.75f)) g.DrawPath(edge, gp);
        }
    }

    static void DrawFeatherIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(45f);
        using (var outline = new Pen(Color.FromArgb(44, 58, 66), 1.7f) { LineJoin = LineJoin.Round })
        using (var plume = new GraphicsPath())
        {
            plume.AddBezier(-14.5f, 0f, -9.5f, -6.2f, -3.0f, -7.2f, 2.0f, -5.8f);
            plume.AddLine(2.0f, -5.8f, 0.5f, -3.2f); plume.AddLine(0.5f, -3.2f, 4.2f, -5.4f);
            plume.AddBezier(4.2f, -5.4f, 8.8f, -4.6f, 11.2f, -2.2f, 11.5f, 0f);
            plume.AddBezier(11.5f, 0f, 10.5f, 3.8f, 5.5f, 6.2f, -0.5f, 6.2f);
            plume.AddLine(-0.5f, 6.2f, 0.6f, 3.5f); plume.AddLine(0.6f, 3.5f, -3.2f, 6.0f);
            plume.AddBezier(-3.2f, 6.0f, -8.8f, 5.6f, -12.5f, 2.8f, -14.5f, 0f);
            plume.CloseFigure();
            using (var br = new LinearGradientBrush(new RectangleF(-15, -7, 28, 14), Color.FromArgb(88, 224, 198), Color.FromArgb(255, 134, 102), 18f))
                g.FillPath(br, plume);
            g.DrawPath(outline, plume);
        }
        using (var quill = new Pen(Color.FromArgb(245, 255, 252, 246), 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(quill, -11.5f, 0f, 14.5f, 0f);
        using (var tipDot = new SolidBrush(Color.FromArgb(255, 246, 226))) g.FillEllipse(tipDot, -14.8f, -1.6f, 3.2f, 3.2f);
        g.Restore(st);
    }

    static void DrawMouseIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(15.5f, 15.5f);
        g.RotateTransform(45f);
        using (var tailPen = new Pen(Color.FromArgb(240, 140, 166), 1.85f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawBezier(tailPen, 8.2f, 0.5f, 12.6f, -1.2f, 11.4f, 5.4f, 14.0f, 3.6f);
        using (var outline = new Pen(Color.FromArgb(52, 56, 68), 1.7f) { LineJoin = LineJoin.Round })
        {
            using (var body = new GraphicsPath())
            {
                body.AddBezier(-13.2f, 0f, -8.5f, -5.8f, 2.5f, -8.2f, 8.2f, -4.6f);
                body.AddBezier(8.2f, -4.6f, 11.4f, -2.5f, 11.4f, 2.5f, 8.2f, 4.6f);
                body.AddBezier(8.2f, 4.6f, 2.5f, 8.2f, -8.5f, 5.8f, -13.2f, 0f);
                body.CloseFigure();
                using (var br = new LinearGradientBrush(new RectangleF(-14, -8, 26, 16), Color.FromArgb(228, 232, 240), Color.FromArgb(148, 156, 172), 90f))
                    g.FillPath(br, body);
                using (var hi = new SolidBrush(Color.FromArgb(125, 255, 255, 255))) g.FillEllipse(hi, -4.5f, -4.5f, 9.8f, 4.2f);
                g.DrawPath(outline, body);
            }
            using (var earOuter = new SolidBrush(Color.FromArgb(182, 188, 202)))
            using (var earPink = new SolidBrush(Color.FromArgb(250, 166, 188)))
            {
                g.FillEllipse(earOuter, -5.6f, -9.2f, 6.2f, 6.2f); g.FillEllipse(earPink, -4.3f, -7.9f, 3.6f, 3.6f); g.DrawEllipse(outline, -5.6f, -9.2f, 6.2f, 6.2f);
                g.FillEllipse(earOuter, -5.6f, 3.0f, 6.2f, 6.2f); g.FillEllipse(earPink, -4.3f, 4.3f, 3.6f, 3.6f); g.DrawEllipse(outline, -5.6f, 3.0f, 6.2f, 6.2f);
            }
            using (var eye = new SolidBrush(Color.FromArgb(30, 30, 38)))
            {
                g.FillEllipse(eye, -9.2f, -2.8f, 2.2f, 2.2f); g.FillEllipse(eye, -9.2f, 0.8f, 2.2f, 2.2f);
            }
            using (var nose = new SolidBrush(Color.FromArgb(246, 118, 146))) g.FillEllipse(nose, -14.4f, -1.6f, 3.2f, 3.2f);
        }
        g.Restore(st);
    }

    static void DrawCustomPlaceholderIcon(Graphics g, bool darkBg)
    {
        Color stroke = darkBg ? Color.FromArgb(180, 186, 204) : Color.FromArgb(124, 116, 108);
        using (var pen = new Pen(stroke, 1.8f) { DashStyle = DashStyle.Dash })
        using (var path = new GraphicsPath())
        {
            float r = 6f, x = 4f, y = 4f, w = 24f, h = 24f;
            path.AddArc(x, y, r * 2, r * 2, 180, 90); path.AddArc(x + w - r * 2, y, r * 2, r * 2, 270, 90);
            path.AddArc(x + w - r * 2, y + h - r * 2, r * 2, r * 2, 0, 90); path.AddArc(x, y + h - r * 2, r * 2, r * 2, 90, 90);
            path.CloseFigure();
            g.DrawPath(pen, path);
        }
        using (var plus = new Pen(Color.FromArgb(232, 114, 42), 2.3f) { StartCap = LineCap.Round })
        {
            g.DrawLine(plus, 16f, 10.5f, 16f, 21.5f); g.DrawLine(plus, 10.5f, 16f, 21.5f, 16f);
        }
    }
}

// Thread-safe pure-NativeWindow click-through layered laser trail (owned strictly by VSync render thread!)
internal sealed class LaserOverlay : NativeWindow, IDisposable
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
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr window, IntPtr target, ref Point topLeft, ref Size size, IntPtr dc, ref Point source, uint key, ref Blend blend, uint mode);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    struct TrailPt { public float X, Y; public double Time; }

    const int MaxPts = 14;
    const double TrailLife = 0.20;
    const int MaxBox = 380;

    readonly TrailPt[] pts = new TrailPt[MaxPts];
    readonly Pen outerPen = new Pen(Color.Red, 4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
    readonly Pen innerPen = new Pen(Color.Pink, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
    int ptCount, bufW, bufH, smallFrames;
    IntPtr dc, dib, dibPixels, prevObj;
    Bitmap bmp;
    Graphics bmpG;
    bool visible, affinityApplied, currentHide;
    double lastIdlePaint = -1;

    void EnsureWindow()
    {
        if (Handle != IntPtr.Zero) return;
        CreateHandle(new CreateParams
        {
            Caption = "MyCursorPet Laser",
            Style = unchecked((int)0x80000000),
            ExStyle = 0x80000 | 0x20 | 0x8 | 0x80 | 0x08000000
        });
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84) { m.Result = new IntPtr(-1); return; }
        base.WndProc(ref m);
    }

    void EnsureSurface(int w, int h)
    {
        if (w == bufW && h == bufH && dc != IntPtr.Zero) return;
        ReleaseSurface();
        dc = CreateCompatibleDC(IntPtr.Zero);
        if (dc == IntPtr.Zero) return;
        var hdr = new Header { size = 40, width = w, height = -h, planes = 1, depth = 32 };
        dib = CreateDIBSection(dc, ref hdr, 0, out dibPixels, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero)
        {
            DeleteDC(dc);
            dc = IntPtr.Zero;
            dibPixels = IntPtr.Zero;
            return;
        }
        prevObj = SelectObject(dc, dib);
        bmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, dibPixels);
        bmpG = Graphics.FromImage(bmp);
        bmpG.SmoothingMode = SmoothingMode.AntiAlias;
        bmpG.PixelOffsetMode = PixelOffsetMode.HighQuality;
        bufW = w; bufH = h;
    }

    unsafe void ClearSurface()
    {
        if (dibPixels == IntPtr.Zero || bufW <= 0 || bufH <= 0) return;
        int total = bufW * bufH;
        long* p = (long*)dibPixels;
        int quads = total >> 1;
        while (quads-- > 0) *p++ = 0;
        if ((total & 1) != 0) *(int*)p = 0;
    }

    void ReleaseSurface()
    {
        if (bmpG != null) { bmpG.Dispose(); bmpG = null; }
        if (bmp != null) { bmp.Dispose(); bmp = null; }
        if (dc != IntPtr.Zero)
        {
            SelectObject(dc, prevObj);
            DeleteObject(dib);
            DeleteDC(dc);
            dc = IntPtr.Zero; dib = IntPtr.Zero; dibPixels = IntPtr.Zero;
        }
        bufW = bufH = 0;
    }

    public void HideOverlay()
    {
        ptCount = 0;
        if (visible && Handle != IntPtr.Zero) { ShowWindow(Handle, 0); visible = false; }
    }

    public void SetCaptureHide(bool hide)
    {
        currentHide = hide;
        if (Handle != IntPtr.Zero)
        {
            SetWindowDisplayAffinity(Handle, hide ? 0x11u : 0x00u);
            affinityApplied = true;
        }
    }

    public void Step(Point cursorPos, double time, float dpi, bool enabled, bool hideFromCapture)
    {
        if (!enabled) { HideOverlay(); return; }
        EnsureWindow();
        if (!affinityApplied || currentHide != hideFromCapture) SetCaptureHide(hideFromCapture);

        bool moved = ptCount == 0 ||
            Math.Abs(pts[ptCount - 1].X - cursorPos.X) + Math.Abs(pts[ptCount - 1].Y - cursorPos.Y) >= 2f;
        if (moved)
        {
            if (ptCount == MaxPts) { Array.Copy(pts, 1, pts, 0, MaxPts - 1); ptCount = MaxPts - 1; }
            pts[ptCount++] = new TrailPt { X = cursorPos.X, Y = cursorPos.Y, Time = time };
        }
        else if (ptCount > 0)
        {
            pts[ptCount - 1].Time = time;
        }

        int keep = 0;
        for (int i = 0; i < ptCount - 1; i++)
            if (time - pts[i].Time <= TrailLife) pts[keep++] = pts[i];
        if (ptCount > 0) pts[keep++] = pts[ptCount - 1];
        ptCount = keep;

        if (ptCount <= 1 && lastIdlePaint > 0 && time - lastIdlePaint < 0.05) return;
        lastIdlePaint = ptCount <= 1 ? time : -1;

        float pad = Math.Max(26f, 28f * dpi);
        float minX = cursorPos.X - pad, maxX = cursorPos.X + pad;
        float minY = cursorPos.Y - pad, maxY = cursorPos.Y + pad;
        for (int i = 0; i < ptCount; i++)
        {
            if (pts[i].X - pad < minX) minX = pts[i].X - pad;
            if (pts[i].X + pad > maxX) maxX = pts[i].X + pad;
            if (pts[i].Y - pad < minY) minY = pts[i].Y - pad;
            if (pts[i].Y + pad > maxY) maxY = pts[i].Y + pad;
        }

        // Quantize to 64px buckets with shrink hysteresis so 60-144Hz pointer motion NEVER thrashes DIBs!
        int rawW = Math.Min(MaxBox, Math.Max(64, (int)Math.Ceiling(maxX - minX)));
        int rawH = Math.Min(MaxBox, Math.Max(64, (int)Math.Ceiling(maxY - minY)));
        int wantW = Math.Min(MaxBox, ((rawW + 63) / 64) * 64);
        int wantH = Math.Min(MaxBox, ((rawH + 63) / 64) * 64);
        int w = wantW, h = wantH;
        if (bufW > 0 && bufH > 0 && wantW <= bufW && wantH <= bufH)
        {
            if (wantW < bufW - 64 || wantH < bufH - 64)
            {
                if (++smallFrames < 120) { w = bufW; h = bufH; }
                else smallFrames = 0;
            }
            else
            {
                smallFrames = 0;
                w = bufW; h = bufH;
            }
        }
        else smallFrames = 0;

        int ox = (int)Math.Floor((minX + maxX) * 0.5f - w * 0.5f);
        int oy = (int)Math.Floor((minY + maxY) * 0.5f - h * 0.5f);
        if (maxX - minX > MaxBox) ox = cursorPos.X - w / 2;
        if (maxY - minY > MaxBox) oy = cursorPos.Y - h / 2;

        EnsureSurface(w, h);
        if (bmpG == null || dc == IntPtr.Zero) return;
        ClearSurface();

        for (int i = 1; i < ptCount; i++)
        {
            double age = (time - pts[i - 1].Time) / TrailLife;
            double fade = Math.Max(0, 1.0 - age); fade *= fade;
            if (fade <= 0.02) continue;
            float x0 = pts[i - 1].X - ox, y0 = pts[i - 1].Y - oy;
            float x1 = pts[i].X - ox, y1 = pts[i].Y - oy;
            float prog = (float)i / Math.Max(1, ptCount - 1);
            outerPen.Color = Color.FromArgb((int)(92 * fade * prog), 255, 36, 52);
            outerPen.Width = (3.2f + 7.2f * prog) * dpi;
            bmpG.DrawLine(outerPen, x0, y0, x1, y1);
            innerPen.Color = Color.FromArgb((int)(185 * fade * prog), 255, 165, 175);
            innerPen.Width = (1.2f + 2.8f * prog) * dpi;
            bmpG.DrawLine(innerPen, x0, y0, x1, y1);
        }

        float cx = cursorPos.X - ox, cy = cursorPos.Y - oy;
        float haloR = 16f * dpi * (1.0f + 0.14f * (float)Math.Sin(time * 5.2));
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(cx - haloR, cy - haloR, haloR * 2, haloR * 2);
            using (var pgb = new PathGradientBrush(gp))
            {
                pgb.CenterColor = Color.FromArgb(105, 255, 32, 48);
                pgb.SurroundColors = new[] { Color.FromArgb(0, 255, 20, 38) };
                bmpG.FillPath(pgb, gp);
            }
        }

        var origin = new Point(ox, oy);
        var size = new Size(w, h);
        var src = Point.Empty;
        var blend = new Blend { opacity = 255, alpha = 1 };
        UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref src, 0, ref blend, 2);
        if (!visible) { ShowWindow(Handle, 8); visible = true; }
    }

    public void Dispose()
    {
        ReleaseSurface();
        outerPen.Dispose();
        innerPen.Dispose();
        if (Handle != IntPtr.Zero) DestroyHandle();
        visible = false;
    }
}
