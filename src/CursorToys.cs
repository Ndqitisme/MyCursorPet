using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

// Pure C# procedural Windows cursor engine (SetSystemCursor + CreateIconIndirect):
// - Zero Registry modification + multi-guard automatic restoration
// - Clean initialized 1bpp AND-mask + 32bpp BGRA bitmap (zero undefined mask memory)
// - Replaces BOTH OCR_NORMAL (32512) & OCR_APPSTARTING (32650) + immediate SetCursor refresh
// - DPI & Windows Accessibility CursorSize aware
// - 36 Signature Props (Cats + Chiikawa + Secret Life of Pets + 12 Superheroes + 6 Wild) + PawPrint & classic toys + verified opaque hotspots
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
    public const int PawPrint  = 13; // Customizable paw-print precision marker
    public const int Count     = 14;

    const uint OCR_NORMAL      = 32512;
    const uint OCR_IBEAM       = 32513;
    const uint OCR_WAIT        = 32514;
    const uint OCR_CROSS       = 32515;
    const uint OCR_UP          = 32516;
    const uint OCR_SIZENWSE    = 32642;
    const uint OCR_SIZENESW    = 32643;
    const uint OCR_SIZEWE      = 32644;
    const uint OCR_SIZENS      = 32645;
    const uint OCR_SIZEALL     = 32646;
    const uint OCR_NO          = 32648;
    const uint OCR_HAND        = 32649;
    const uint OCR_APPSTARTING = 32650;
    const uint OCR_HELP        = 32651;
    const uint SPI_SETCURSORS  = 0x0057;
    const uint IMAGE_CURSOR    = 2;
    const uint LR_LOADFROMFILE = 0x00000010;
    const int SM_CXCURSOR      = 13;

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
    static readonly string TempCursorDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MyCursorPet", "TempCursors");
    static readonly List<string> activeTempAnis = new List<string>();
    static bool applied;
    static bool hooksRegistered;
    static bool orphansPruned;
    static bool lastAppliedFullPack;
    static int tempGen;
    static int currentId = Default;
    static int currentCoatId = Characters.Solalion;
    static string currentCustomPath = "";
    static bool currentFullPack = true;
    static int currentThemeId;
    static int currentMarkerRgb = -1;
    static int currentMarkerSizeStep = 1;
    static CustomCursorSuite currentSuite;

    public static bool IsActive { get { return applied; } }

    internal static IntPtr LoadCursorFileRaw(string path, int size)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return IntPtr.Zero;
        return LoadImage(IntPtr.Zero, path, IMAGE_CURSOR, size, size, LR_LOADFROMFILE);
    }

    internal static void DestroyCursorSafe(IntPtr h)
    {
        if (h != IntPtr.Zero) DestroyCursor(h);
    }

    static void DeleteFilesBestEffort(IList<string> files)
    {
        if (files == null) return;
        for (int i = 0; i < files.Count; i++)
            try { if (File.Exists(files[i])) File.Delete(files[i]); } catch (Exception) { }
    }

    static void PruneOrphanTempAnisOnce()
    {
        if (orphansPruned) return;
        orphansPruned = true;
        try
        {
            if (!Directory.Exists(TempCursorDir)) return;
            int myPid = Process.GetCurrentProcess().Id;
            string[] patterns = { "role_*.ani", "role_*.tmp" };
            for (int pi = 0; pi < patterns.Length; pi++)
            {
                string[] files = Directory.GetFiles(TempCursorDir, patterns[pi]);
                for (int i = 0; i < files.Length; i++)
                {
                    string name = Path.GetFileNameWithoutExtension(files[i]);
                    string[] parts = name.Split('_');
                    int fPid;
                    if (parts.Length >= 4 && int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out fPid))
                    {
                        if (fPid == myPid) continue;
                        bool alive = false;
                        try { using (var p = Process.GetProcessById(fPid)) alive = !p.HasExited; } catch (Exception) { alive = false; }
                        if (!alive) try { File.Delete(files[i]); } catch (Exception) { }
                    }
                }
            }
        }
        catch (Exception) { }
    }

    static string WriteTempAni(uint ocrId, byte[] aniBytes, List<string> batchTracker)
    {
        if (aniBytes == null || aniBytes.Length < 12) return null;
        string tmp = null;
        try
        {
            Directory.CreateDirectory(TempCursorDir);
            int pid = Process.GetCurrentProcess().Id;
            int g = ++tempGen;
            string path = Path.Combine(TempCursorDir, string.Format(CultureInfo.InvariantCulture, "role_{0}_{1}_{2}.ani", ocrId, pid, g));
            tmp = path + ".tmp";
            File.WriteAllBytes(tmp, aniBytes);
            File.Move(tmp, path);
            tmp = null;
            batchTracker.Add(path);
            return path;
        }
        catch (Exception)
        {
            if (!string.IsNullOrEmpty(tmp))
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
            return null;
        }
    }

    static IntPtr LoadAniBytesAsHandle(uint ocrId, byte[] aniBytes, int size, List<string> batchTracker)
    {
        string path = WriteTempAni(ocrId, aniBytes, batchTracker);
        if (string.IsNullOrEmpty(path)) return IntPtr.Zero;
        return LoadImage(IntPtr.Zero, path, IMAGE_CURSOR, size, size, LR_LOADFROMFILE);
    }

    public static void CleanAllStaleTempAnis()
    {
        try
        {
            if (!Directory.Exists(TempCursorDir)) return;
            string[] patterns = { "*.ani", "*.tmp" };
            for (int pi = 0; pi < patterns.Length; pi++)
            {
                string[] files = Directory.GetFiles(TempCursorDir, patterns[pi]);
                for (int i = 0; i < files.Length; i++)
                    try { File.Delete(files[i]); } catch (Exception) { }
            }
        }
        catch (Exception) { }
    }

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
        // SessionEnded, not SessionEnding: the user can still cancel the shutdown at that point.
        try { SystemEvents.SessionEnded += delegate { Restore(); }; }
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
            lastAppliedFullPack = false;
            currentId = Default;
            try { SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0); }
            catch (Exception) { }
            DeleteFilesBestEffort(activeTempAnis);
            activeTempAnis.Clear();
            ForceImmediateVisualRefresh();
        }
    }

    public static void Restore()
    {
        lock (Sync)
        {
            if (!applied) return;
            applied = false;
            lastAppliedFullPack = false;
            currentId = Default;
            try { SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0); }
            catch (Exception) { }
            DeleteFilesBestEffort(activeTempAnis);
            activeTempAnis.Clear();
            ForceImmediateVisualRefresh();
        }
    }

    public static void ReapplyIfActive()
    {
        lock (Sync)
        {
            if (!applied || currentId == Default) return;
            ApplyLocked(currentId, currentCoatId, currentCustomPath, currentFullPack, currentThemeId, currentSuite, currentMarkerRgb, currentMarkerSizeStep);
        }
    }

    public static bool Apply(int toyId, int coatId, string customPath, bool testMode, int markerRgb = -1, int markerSizeStep = 1)
    {
        return Apply(toyId, coatId, customPath, true, 0, null, testMode, markerRgb, markerSizeStep);
    }

    public static bool Apply(int toyId, int coatId, string customPath, bool fullPack, int themeId, CustomCursorSuite suite, bool testMode, int markerRgb = -1, int markerSizeStep = 1)
    {
        if (testMode) return true;
        lock (Sync)
        {
            return ApplyLocked(toyId, coatId, customPath, fullPack, themeId, suite, markerRgb, markerSizeStep);
        }
    }

    static bool InstallSlotHandle(uint ocrId, IntPtr hCur)
    {
        if (hCur == IntPtr.Zero) return false;
        if (!SetSystemCursor(hCur, ocrId))
        {
            DestroyCursor(hCur);
            return false;
        }
        return true;
    }

    static IntPtr BuildHandleForCustomSlot(uint ocrId, CustomCursorSlot slot, int size, List<string> batchTracker)
    {
        if (slot == null || !slot.HasFile) return IntPtr.Zero;
        string path = slot.Path;
        string ext = Path.GetExtension(path).ToLowerInvariant();
        try
        {
            var fi = new FileInfo(path);
            if (fi.Length <= 0 || fi.Length > 4L * 1024 * 1024) return IntPtr.Zero;

            if (ext == ".ani")
            {
                if (!slot.HasCustomHotspot)
                    return LoadImage(IntPtr.Zero, path, IMAGE_CURSOR, size, size, LR_LOADFROMFILE);
                byte[] raw = File.ReadAllBytes(path);
                if (!AniCursorEncoder.IsAniFileBytes(raw)) return IntPtr.Zero;
                byte[] patched = AniCursorEncoder.PatchAniHotspot(raw, slot.HotXPermille, slot.HotYPermille);
                return LoadAniBytesAsHandle(ocrId, patched, size, batchTracker);
            }
            if (ext == ".gif")
            {
                int ghx, ghy;
                byte[] aniBytes = AniCursorEncoder.ConvertGifToAni(path, size, slot.HotXPermille, slot.HotYPermille, out ghx, out ghy);
                if (aniBytes != null) return LoadAniBytesAsHandle(ocrId, aniBytes, size, batchTracker);
            }
            if (ext == ".cur" && !slot.HasCustomHotspot)
            {
                IntPtr loaded = LoadImage(IntPtr.Zero, path, IMAGE_CURSOR, size, size, LR_LOADFROMFILE);
                if (loaded != IntPtr.Zero) return loaded;
            }
            using (var bmp = LoadCustomBitmap(path, size))
            {
                if (bmp == null) return IntPtr.Zero;
                int autoX, autoY;
                if (ext == ".cur" || ext == ".ani")
                {
                    IntPtr probe = LoadImage(IntPtr.Zero, path, IMAGE_CURSOR, size, size, LR_LOADFROMFILE);
                    int nhx, nhy, nw, nh;
                    bool gotNative = false;
                    if (probe != IntPtr.Zero)
                    {
                        try
                        {
                            if (AniCursorEncoder.ReadNativeHotspot(probe, out nhx, out nhy, out nw, out nh))
                            {
                                autoX = nw > 0 && nw != size ? (int)Math.Round(nhx * (size / (double)nw)) : nhx;
                                autoY = nh > 0 && nh != size ? (int)Math.Round(nhy * (size / (double)nh)) : nhy;
                                gotNative = true;
                            }
                            else { autoX = 0; autoY = 0; }
                        }
                        finally { DestroyCursor(probe); }
                    }
                    else { autoX = 0; autoY = 0; }
                    if (!gotNative)
                    {
                        Point autoHot = DetectHotspot(bmp);
                        autoX = autoHot.X; autoY = autoHot.Y;
                    }
                }
                else
                {
                    Point autoHot = DetectHotspot(bmp);
                    autoX = autoHot.X; autoY = autoHot.Y;
                }
                int hx, hy;
                slot.ResolveHotspot(size, autoX, autoY, out hx, out hy);
                if (!slot.HasCustomHotspot) SnapHotspotToOpaque(bmp, ref hx, ref hy);
                return CreateCursorFromBitmap(bmp, hx, hy);
            }
        }
        catch (Exception) { return IntPtr.Zero; }
    }

    static bool ApplyLocked(int toyId, int coatId, string customPath, bool fullPack, int themeId, CustomCursorSuite suite, int markerRgb = -1, int markerSizeStep = 1)
    {
        EnsureSafetyHooks();
        PruneOrphanTempAnisOnce();

        bool hasCustomSuite = suite != null && (suite.HasAnyExplicitFile() || suite.HasAnyCustomHotspot());
        if (toyId <= Default || toyId >= Count)
        {
            if (applied)
            {
                applied = false;
                lastAppliedFullPack = false;
                currentId = Default;
                SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0);
                DeleteFilesBestEffort(activeTempAnis);
                activeTempAnis.Clear();
                ForceImmediateVisualRefresh();
            }
            return true;
        }

        // If switching from full pack down to basic 2-role mode, reset system cursors first so no other 12 roles stay stale!
        if (lastAppliedFullPack && !fullPack)
            SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0);

        int size = GetCursorSize();
        var nextTemps = new List<string>();
        CustomCursorSlot normalSlot = null;
        if (toyId == Custom)
        {
            if (suite != null && (suite.Normal.HasFile || suite.Normal.HasCustomHotspot))
                normalSlot = suite.Normal;
            else if (!string.IsNullOrEmpty(customPath))
                normalSlot = new CustomCursorSlot { Path = customPath };
        }

        // 1. Build & install primary OCR_NORMAL cursor + retain base bitmap for derived roles
        Bitmap baseImg = null;
        int baseHotX = 4, baseHotY = 4;
        IntPtr hNormal = IntPtr.Zero;
        try
        {
            if (toyId == Custom)
            {
                if (normalSlot == null || !normalSlot.HasFile)
                {
                    // Fallback: if Normal has no file but suite has another role file or custom hotspot, use Signature as main visual!
                    if (!hasCustomSuite) return false;
                    baseImg = RenderCursorBitmap(Signature, coatId, size, out baseHotX, out baseHotY);
                    if (normalSlot != null && normalSlot.HasCustomHotspot)
                        normalSlot.ResolveHotspot(size, baseHotX, baseHotY, out baseHotX, out baseHotY);
                    hNormal = CreateCursorFromBitmap(baseImg, baseHotX, baseHotY);
                }
                else
                {
                    hNormal = BuildHandleForCustomSlot(OCR_NORMAL, normalSlot, size, nextTemps);
                    baseImg = LoadCustomBitmap(normalSlot.Path, size);
                    if (baseImg != null)
                    {
                        int autoX, autoY;
                        string normExt = Path.GetExtension(normalSlot.Path).ToLowerInvariant();
                        int nhx, nhy, nw, nh;
                        if ((normExt == ".cur" || normExt == ".ani") && hNormal != IntPtr.Zero &&
                            AniCursorEncoder.ReadNativeHotspot(hNormal, out nhx, out nhy, out nw, out nh))
                        {
                            autoX = nw > 0 && nw != size ? (int)Math.Round(nhx * (size / (double)nw)) : nhx;
                            autoY = nh > 0 && nh != size ? (int)Math.Round(nhy * (size / (double)nh)) : nhy;
                        }
                        else
                        {
                            Point p = DetectHotspot(baseImg);
                            autoX = p.X; autoY = p.Y;
                        }
                        normalSlot.ResolveHotspot(size, autoX, autoY, out baseHotX, out baseHotY);
                    }
                }
            }
            else
            {
                int drawMarkerRgb = markerRgb;
                if (toyId == PawPrint && drawMarkerRgb < 0)
                {
                    if (themeId == 1) drawMarkerRgb = 0xC23A54;
                    else if (themeId == 2) drawMarkerRgb = 0xE5B437;
                }
                baseImg = RenderCursorBitmap(toyId, coatId, size, out baseHotX, out baseHotY, drawMarkerRgb, markerSizeStep);
                hNormal = CreateCursorFromBitmap(baseImg, baseHotX, baseHotY);
            }

            IntPtr hNormalToInstall = hNormal;
            hNormal = IntPtr.Zero;
            applied = true; // from here on a failure half-way must still be restorable
            if (!InstallSlotHandle(OCR_NORMAL, hNormalToInstall))
            {
                DeleteFilesBestEffort(nextTemps);
                return false;
            }

            int roleTintRgb = (fullPack && (toyId == PawPrint || toyId == Dot) && markerRgb >= 0) ? markerRgb : -1;
            Color mainCol, lightCol;
            CursorRoleRenderer.GetAccentPair(coatId, themeId, out mainCol, out lightCol, roleTintRgb);
            if (toyId == Custom && baseImg != null)
            {
                mainCol = CursorRoleRenderer.SampleDominantAccent(baseImg, mainCol);
                lightCol = Color.FromArgb(255, Math.Min(255, mainCol.R + 62), Math.Min(255, mainCol.G + 62), Math.Min(255, mainCol.B + 62));
            }

            bool applyAllRoles = fullPack || (toyId == Custom && suite != null && suite.HasAnyNonNormalOverride());

            // 2. OCR_APPSTARTING: animated 12-frame .ani (or user's explicit AppStarting override!)
            IntPtr hAppStart = IntPtr.Zero;
            if (toyId == Custom && suite != null && suite.Get(CursorRole.AppStarting).HasFile)
                hAppStart = BuildHandleForCustomSlot(OCR_APPSTARTING, suite.Get(CursorRole.AppStarting), size, nextTemps);
            else if (applyAllRoles && baseImg != null)
            {
                int ahx, ahy;
                Bitmap[] aFrames = CursorRoleRenderer.RenderAnimatedAppStarting(baseImg, baseHotX, baseHotY, size, mainCol, lightCol, out ahx, out ahy);
                try
                {
                    if (toyId == Custom && suite != null && suite.Get(CursorRole.AppStarting).HasCustomHotspot)
                        suite.Get(CursorRole.AppStarting).ResolveHotspot(size, ahx, ahy, out ahx, out ahy);
                    byte[] ani = AniCursorEncoder.EncodeAni(aFrames, ahx, ahy, 4, null);
                    hAppStart = LoadAniBytesAsHandle(OCR_APPSTARTING, ani, size, nextTemps);
                }
                finally { for (int i = 0; i < aFrames.Length; i++) aFrames[i].Dispose(); }
            }
            if (hAppStart == IntPtr.Zero && baseImg != null)
                hAppStart = CreateCursorFromBitmap(baseImg, baseHotX, baseHotY);
            InstallSlotHandle(OCR_APPSTARTING, hAppStart);

            // 3. Remaining 11 Windows system roles when Full Cursor Pack (or explicit Custom Suite overrides) is active!
            if (applyAllRoles)
            {
                // OCR_WAIT (animated 12-frame .ani!)
                IntPtr hWait = IntPtr.Zero;
                if (toyId == Custom && suite != null && suite.Get(CursorRole.Wait).HasFile)
                    hWait = BuildHandleForCustomSlot(OCR_WAIT, suite.Get(CursorRole.Wait), size, nextTemps);
                else
                {
                    int whx, why;
                    Bitmap[] wFrames = CursorRoleRenderer.RenderAnimatedWait(size, mainCol, lightCol, out whx, out why);
                    try
                    {
                        if (toyId == Custom && suite != null && suite.Get(CursorRole.Wait).HasCustomHotspot)
                            suite.Get(CursorRole.Wait).ResolveHotspot(size, whx, why, out whx, out why);
                        byte[] ani = AniCursorEncoder.EncodeAni(wFrames, whx, why, 4, null);
                        hWait = LoadAniBytesAsHandle(OCR_WAIT, ani, size, nextTemps);
                    }
                    finally { for (int i = 0; i < wFrames.Length; i++) wFrames[i].Dispose(); }
                }
                InstallSlotHandle(OCR_WAIT, hWait);

                // OCR_HAND
                IntPtr hHand = (toyId == Custom && suite != null && suite.Get(CursorRole.Hand).HasFile)
                    ? BuildHandleForCustomSlot(OCR_HAND, suite.Get(CursorRole.Hand), size, nextTemps)
                    : IntPtr.Zero;
                if (hHand == IntPtr.Zero)
                {
                    int hx, hy;
                    using (var b = CursorRoleRenderer.RenderHand(size, mainCol, lightCol, out hx, out hy))
                    {
                        if (toyId == Custom && suite != null && suite.Get(CursorRole.Hand).HasCustomHotspot)
                            suite.Get(CursorRole.Hand).ResolveHotspot(size, hx, hy, out hx, out hy);
                        hHand = CreateCursorFromBitmap(b, hx, hy);
                    }
                }
                InstallSlotHandle(OCR_HAND, hHand);

                // OCR_IBEAM
                IntPtr hIBeam = (toyId == Custom && suite != null && suite.Get(CursorRole.IBeam).HasFile)
                    ? BuildHandleForCustomSlot(OCR_IBEAM, suite.Get(CursorRole.IBeam), size, nextTemps)
                    : IntPtr.Zero;
                if (hIBeam == IntPtr.Zero)
                {
                    int hx, hy;
                    using (var b = CursorRoleRenderer.RenderIBeam(size, mainCol, lightCol, out hx, out hy))
                    {
                        if (toyId == Custom && suite != null && suite.Get(CursorRole.IBeam).HasCustomHotspot)
                            suite.Get(CursorRole.IBeam).ResolveHotspot(size, hx, hy, out hx, out hy);
                        hIBeam = CreateCursorFromBitmap(b, hx, hy);
                    }
                }
                InstallSlotHandle(OCR_IBEAM, hIBeam);

                // OCR_SIZEALL (Move / 4-way Scroll)
                IntPtr hSizeAll = (toyId == Custom && suite != null && suite.Get(CursorRole.SizeAll).HasFile)
                    ? BuildHandleForCustomSlot(OCR_SIZEALL, suite.Get(CursorRole.SizeAll), size, nextTemps)
                    : IntPtr.Zero;
                if (hSizeAll == IntPtr.Zero)
                {
                    int hx, hy;
                    using (var b = CursorRoleRenderer.RenderSizeAll(size, mainCol, lightCol, out hx, out hy))
                    {
                        if (toyId == Custom && suite != null && suite.Get(CursorRole.SizeAll).HasCustomHotspot)
                            suite.Get(CursorRole.SizeAll).ResolveHotspot(size, hx, hy, out hx, out hy);
                        hSizeAll = CreateCursorFromBitmap(b, hx, hy);
                    }
                }
                InstallSlotHandle(OCR_SIZEALL, hSizeAll);

                if (fullPack)
                {
                    int hx, hy;
                    using (var b = CursorRoleRenderer.RenderCross(size, mainCol, lightCol, out hx, out hy))
                        InstallSlotHandle(OCR_CROSS, CreateCursorFromBitmap(b, hx, hy));
                    using (var b = CursorRoleRenderer.RenderUpArrow(size, mainCol, lightCol, out hx, out hy))
                        InstallSlotHandle(OCR_UP, CreateCursorFromBitmap(b, hx, hy));
                    using (var b = CursorRoleRenderer.RenderResizeArrow(size, 0f, mainCol, lightCol, out hx, out hy))
                        InstallSlotHandle(OCR_SIZEWE, CreateCursorFromBitmap(b, hx, hy));
                    using (var b = CursorRoleRenderer.RenderResizeArrow(size, 90f, mainCol, lightCol, out hx, out hy))
                        InstallSlotHandle(OCR_SIZENS, CreateCursorFromBitmap(b, hx, hy));
                    using (var b = CursorRoleRenderer.RenderResizeArrow(size, 45f, mainCol, lightCol, out hx, out hy))
                        InstallSlotHandle(OCR_SIZENWSE, CreateCursorFromBitmap(b, hx, hy));
                    using (var b = CursorRoleRenderer.RenderResizeArrow(size, 135f, mainCol, lightCol, out hx, out hy))
                        InstallSlotHandle(OCR_SIZENESW, CreateCursorFromBitmap(b, hx, hy));
                    using (var b = CursorRoleRenderer.RenderNo(toyId == Custom ? baseImg : null, size, out hx, out hy))
                        InstallSlotHandle(OCR_NO, CreateCursorFromBitmap(b, hx, hy));
                    using (var b = CursorRoleRenderer.RenderHelp(baseImg, baseHotX, baseHotY, size, mainCol, lightCol, out hx, out hy))
                        InstallSlotHandle(OCR_HELP, CreateCursorFromBitmap(b, hx, hy));
                }
            }

            // Delete old generation temp .ani files AFTER the new generation is active
            DeleteFilesBestEffort(activeTempAnis);
            activeTempAnis.Clear();
            activeTempAnis.AddRange(nextTemps);

            applied = true;
            lastAppliedFullPack = applyAllRoles;
            currentId = toyId;
            currentCoatId = coatId;
            currentCustomPath = customPath ?? "";
            currentFullPack = fullPack;
            currentThemeId = themeId;
            currentMarkerRgb = markerRgb;
            currentMarkerSizeStep = markerSizeStep;
            currentSuite = suite != null ? suite.Clone() : null;
            ForceImmediateVisualRefresh();
            return true;
        }
        finally
        {
            if (hNormal != IntPtr.Zero) DestroyCursor(hNormal);
            if (baseImg != null) baseImg.Dispose();
        }
    }

    static void AssertZeroEdgeOpaque(Bitmap b, string roleName)
    {
        int w = b.Width, h = b.Height;
        for (int x = 0; x < w; x++)
        {
            if (b.GetPixel(x, 0).A > 24 || b.GetPixel(x, h - 1).A > 24)
                throw new InvalidDataException(roleName + " (" + w + "x" + h + ") clipped top/bottom edge at x=" + x);
        }
        for (int y = 0; y < h; y++)
        {
            if (b.GetPixel(0, y).A > 24 || b.GetPixel(w - 1, y).A > 24)
                throw new InvalidDataException(roleName + " (" + w + "x" + h + ") clipped left/right edge at y=" + y);
        }
    }

    public static void VerifyAll13RolesSelfTest()
    {
        // Verifies all 14 Windows OCR_* roles (incl. OCR_UP=32516) across 32x32 & 48x48 + zero edge clipping + bright-theme Help contrast!
        int[] testSizes = { 32, 48 };
        for (int si = 0; si < testSizes.Length; si++)
        {
            int sz = testSizes[si];
            Color main, light;
            CursorRoleRenderer.GetAccentPair(Characters.Snowball, 0, out main, out light);
            int bx, by;
            using (var baseBmp = RenderCursorBitmap(Signature, Characters.Snowball, sz, out bx, out by))
            {
                int hx, hy;
                Bitmap[] af = CursorRoleRenderer.RenderAnimatedAppStarting(baseBmp, bx, by, sz, main, light, out hx, out hy);
                try
                {
                    if (af.Length != 12 || af[0].GetPixel(hx, hy).A < 180)
                        throw new InvalidDataException("OCR_APPSTARTING animation/hotspot invalid at " + sz);
                    for (int f = 0; f < af.Length; f++) AssertZeroEdgeOpaque(af[f], "OCR_APPSTARTING");
                }
                finally { for (int i = 0; i < af.Length; i++) af[i].Dispose(); }

                Bitmap[] wf = CursorRoleRenderer.RenderAnimatedWait(sz, main, light, out hx, out hy);
                try
                {
                    if (wf.Length != 12 || wf[0].GetPixel(hx, hy).A < 180)
                        throw new InvalidDataException("OCR_WAIT animation/hotspot invalid at " + sz);
                }
                finally { for (int i = 0; i < wf.Length; i++) wf[i].Dispose(); }

                int upHx, upHy;
                Bitmap upBmp = CursorRoleRenderer.RenderUpArrow(sz, main, light, out upHx, out upHy);
                int helpHx, helpHy;
                Bitmap helpBmp = CursorRoleRenderer.RenderHelp(baseBmp, bx, by, sz, main, light, out helpHx, out helpHy);
                Bitmap[] statics =
                {
                    CursorRoleRenderer.RenderHand(sz, main, light, out hx, out hy),
                    CursorRoleRenderer.RenderIBeam(sz, main, light, out hx, out hy),
                    CursorRoleRenderer.RenderCross(sz, main, light, out hx, out hy),
                    upBmp,
                    CursorRoleRenderer.RenderResizeArrow(sz, 0f, main, light, out hx, out hy),
                    CursorRoleRenderer.RenderResizeArrow(sz, 90f, main, light, out hx, out hy),
                    CursorRoleRenderer.RenderResizeArrow(sz, 45f, main, light, out hx, out hy),
                    CursorRoleRenderer.RenderResizeArrow(sz, 135f, main, light, out hx, out hy),
                    CursorRoleRenderer.RenderSizeAll(sz, main, light, out hx, out hy),
                    CursorRoleRenderer.RenderNo(baseBmp, sz, out hx, out hy),
                    helpBmp
                };
                try
                {
                    if (upBmp.GetPixel(upHx, upHy).A < 180 || upHy > sz / 3)
                        throw new InvalidDataException("OCR_UP hotspot not at top tip: (" + upHx + "," + upHy + ")");
                    AssertZeroEdgeOpaque(upBmp, "OCR_UP");
                    AssertZeroEdgeOpaque(helpBmp, "OCR_HELP");
                    for (int i = 0; i < statics.Length; i++)
                    {
                        int lit = 0;
                        for (int y = 0; y < sz; y += 2)
                            for (int x = 0; x < sz; x += 2)
                                if (statics[i].GetPixel(x, y).A > 180) lit++;
                        if (lit < 12) throw new InvalidDataException("Cursor role #" + i + " rendered empty at " + sz);
                    }
                }
                finally { for (int i = 0; i < statics.Length; i++) statics[i].Dispose(); }

                // Verify Golden Cat (theme=2, luma>155) OCR_HELP uses dark ink for '?' glyph!
                Color gMain, gLight;
                CursorRoleRenderer.GetAccentPair(Characters.Snowball, 2, out gMain, out gLight);
                using (var gHelp = CursorRoleRenderer.RenderHelp(baseBmp, bx, by, sz, gMain, gLight, out helpHx, out helpHy))
                {
                    AssertZeroEdgeOpaque(gHelp, "OCR_HELP_GOLD");
                    int darkGlyphPx = 0;
                    int x0 = (int)(sz * 0.62), x1 = (int)(sz * 0.82);
                    int y0 = (int)(sz * 0.62), y1 = (int)(sz * 0.82);
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            Color px = gHelp.GetPixel(x, y);
                            if (px.A > 200 && px.R < 110 && px.G < 100 && px.B < 100) darkGlyphPx++;
                        }
                    if (darkGlyphPx < 3)
                        throw new InvalidDataException("OCR_HELP Golden Cat '?' glyph missing dark contrast ink at " + sz);
                }
            }

            // Verify PawPrint & Dot custom markerRgb + S/M/L size scaling (monotonic S < M < L, opaque hotspot A >= 220, 0 edge clip!)
            int[] markerToys = { PawPrint, Dot };
            int[] markerColors = { 0xE84B3C, 0x2563EB };
            for (int ti = 0; ti < markerToys.Length; ti++)
            {
                int prevOpaque = -1;
                for (int step = 0; step <= 2; step++)
                {
                    int mhx, mhy;
                    using (var mb = RenderCursorBitmap(markerToys[ti], Characters.PawBlack, sz, out mhx, out mhy, markerColors[ti], step))
                    {
                        AssertZeroEdgeOpaque(mb, "MarkerToy_" + markerToys[ti] + "_step" + step);
                        Color hp = mb.GetPixel(mhx, mhy);
                        if (hp.A < 220)
                            throw new InvalidDataException("Marker toy " + markerToys[ti] + " step " + step + " hotspot A=" + hp.A + " < 220 at " + sz);
                        int opaqueCount = 0;
                        for (int y = 0; y < sz; y++)
                            for (int x = 0; x < sz; x++)
                                if (mb.GetPixel(x, y).A >= 180) opaqueCount++;
                        if (prevOpaque >= 0 && opaqueCount <= prevOpaque)
                            throw new InvalidDataException("Marker toy " + markerToys[ti] + " non-monotonic opaque pixels at " + sz + " step " + step + ": " + opaqueCount + " <= " + prevOpaque);
                        prevOpaque = opaqueCount;
                    }
                }
            }

            // Verify dark PawPrint custom markerRgb auto-contrast white outline & zero edge clipping
            int dhx, dhy;
            using (var darkPaw = RenderCursorBitmap(PawPrint, Characters.PawBlack, sz, out dhx, out dhy, 0x1D1A29, 2))
            {
                AssertZeroEdgeOpaque(darkPaw, "PawPrint_Dark_L");
                if (darkPaw.GetPixel(dhx, dhy).A < 220)
                    throw new InvalidDataException("Dark PawPrint hotspot A < 220 at " + sz);
            }

            // Verify all 6 Wild + 6 New Superhero PropKind cursor icons (opaque hotspot A >= 220, 0 edge clip, non-empty)
            PropKind[] checkedProps =
            {
                PropKind.Berry, PropKind.Bamboo, PropKind.Seashell,
                PropKind.Frisbee, PropKind.Yuzu, PropKind.IceFish,
                PropKind.HydroTrident, PropKind.BlossomFan, PropKind.WindShuriken,
                PropKind.SolarShield, PropKind.SonicMic, PropKind.PrismGem
            };
            for (int wi = 0; wi < checkedProps.Length; wi++)
            {
                int whx, why;
                using (var wb = RenderPropCursorBitmap(checkedProps[wi], sz, out whx, out why))
                {
                    AssertZeroEdgeOpaque(wb, "Prop_" + checkedProps[wi]);
                    Color whp = wb.GetPixel(whx, why);
                    if (whp.A < 220)
                        throw new InvalidDataException("Prop " + checkedProps[wi] + " hotspot A=" + whp.A + " < 220 at " + sz);
                    int lit = 0;
                    for (int y = 0; y < sz; y++)
                        for (int x = 0; x < sz; x++)
                            if (wb.GetPixel(x, y).A >= 180) lit++;
                    if (lit < 60)
                        throw new InvalidDataException("Prop " + checkedProps[wi] + " rendered too sparse (" + lit + ") at " + sz);
                }
            }
        }

        // Verify custom markerRgb harmonizes CursorRoleRenderer accent pair
        Color cm, cl;
        CursorRoleRenderer.GetAccentPair(Characters.PawBlack, 0, out cm, out cl, 0xE84B3C);
        if (cm.R != 0xE8 || cm.G != 0x4B || cm.B != 0x3C)
            throw new InvalidDataException("CursorRoleRenderer custom markerRgb tint mismatch");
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
            if (ext == ".cur" || ext == ".ani")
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

    internal static Bitmap FitToSquare(Image src, int size)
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

    internal static Point DetectHotspot(Bitmap bmp)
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
    internal static void SnapHotspotToOpaque(Bitmap bmp, ref int hx, ref int hy)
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
    internal static void ApplyCursorContrastHalo(Bitmap bmp)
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

    internal static float MarkerScaleForStep(int markerSizeStep)
    {
        if (markerSizeStep <= 0) return 0.76f;
        if (markerSizeStep >= 2) return 1.28f;
        return 1.0f;
    }

    static void ResolvePropHotspot(PropKind pk, int size, out int hotX, out int hotY)
    {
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
        else if (pk == PropKind.Bamboo || pk == PropKind.IceFish)
        {
            hotX = (int)Math.Round(size * 0.22); hotY = (int)Math.Round(size * 0.22);
        }
        else if (pk == PropKind.Berry)
        {
            hotX = (int)Math.Round(size * 0.34); hotY = (int)Math.Round(size * 0.34);
        }
        else if (pk == PropKind.Seashell)
        {
            hotX = (int)Math.Round(size * 0.48); hotY = (int)Math.Round(size * 0.24);
        }
        else if (pk == PropKind.Frisbee)
        {
            hotX = (int)Math.Round(size * 0.28); hotY = (int)Math.Round(size * 0.40);
        }
        else if (pk == PropKind.Yuzu)
        {
            hotX = (int)Math.Round(size * 0.44); hotY = (int)Math.Round(size * 0.36);
        }
        else if (pk == PropKind.HydroTrident)
        {
            hotX = (int)Math.Round(size * 0.22); hotY = (int)Math.Round(size * 0.22);
        }
        else if (pk == PropKind.BlossomFan)
        {
            hotX = (int)Math.Round(size * 0.26); hotY = (int)Math.Round(size * 0.26);
        }
        else if (pk == PropKind.WindShuriken)
        {
            hotX = (int)Math.Round(size * 0.24); hotY = (int)Math.Round(size * 0.24);
        }
        else if (pk == PropKind.SolarShield)
        {
            hotX = (int)Math.Round(size * 0.50); hotY = (int)Math.Round(size * 0.19);
        }
        else if (pk == PropKind.SonicMic)
        {
            hotX = (int)Math.Round(size * 0.27); hotY = (int)Math.Round(size * 0.27);
        }
        else if (pk == PropKind.PrismGem)
        {
            hotX = (int)Math.Round(size * 0.50); hotY = (int)Math.Round(size * 0.19);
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
    }

    internal static Bitmap RenderPropCursorBitmap(PropKind pk, int size, out int hotX, out int hotY)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            g.ScaleTransform(size / 32f, size / 32f);
            DrawPropIcon(g, pk);
        }
        ResolvePropHotspot(pk, size, out hotX, out hotY);
        SnapHotspotToOpaque(bmp, ref hotX, ref hotY);
        ApplyCursorContrastHalo(bmp);
        return bmp;
    }

    public static Bitmap RenderPreviewIcon(int toyId, int coatId, int size, bool darkBg = false, Bitmap customThumb = null, int markerRgb = -1, int markerSizeStep = 1)
    {
        int sz = Math.Max(8, size);
        var bmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            DrawToyIcon(g, new RectangleF(0, 0, sz, sz), toyId, coatId, darkBg, customThumb, false, markerRgb, markerSizeStep);
        }
        return bmp;
    }

    public static Bitmap RenderCursorBitmap(int toyId, int coatId, int size, out int hotX, out int hotY, int markerRgb = -1, int markerSizeStep = 1)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            DrawToyIcon(g, new RectangleF(0, 0, size, size), toyId, coatId, false, null, true, markerRgb, markerSizeStep);
        }
        switch (toyId)
        {
            case Laser:
            case Dot:
                hotX = size / 2; hotY = size / 2;
                break;
            case PawPrint:
                hotX = size / 2; hotY = (int)Math.Round(size * 0.54);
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
                ResolvePropHotspot(Characters.Get(coatId).SignatureProp, size, out hotX, out hotY);
                break;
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
        bool darkPawAlreadyWhiteOutlined = toyId == PawPrint && markerRgb >= 0 &&
            (0.299 * ((markerRgb >> 16) & 255) + 0.587 * ((markerRgb >> 8) & 255) + 0.114 * (markerRgb & 255)) < 110.0;
        if (toyId != Default && toyId != Laser && toyId != Dot && !darkPawAlreadyWhiteOutlined)
            ApplyCursorContrastHalo(bmp);
        return bmp;
    }

    public static void DrawToyIcon(Graphics g, RectangleF r, int toyId, int coatId, bool darkBg, Bitmap customThumb, bool forCursor = false, int markerRgb = -1, int markerSizeStep = 1)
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
            case Dot:       DrawDotIcon(g, forCursor, markerRgb, markerSizeStep); break;
            case PawPrint:
            {
                Color fill = markerRgb >= 0
                    ? Color.FromArgb(255, (markerRgb >> 16) & 255, (markerRgb >> 8) & 255, markerRgb & 255)
                    : Color.FromArgb(255, 234, 126, 54);
                double luma = 0.299 * fill.R + 0.587 * fill.G + 0.114 * fill.B;
                Color outline = luma < 110.0 ? Color.FromArgb(255, 252, 252, 255) : Color.FromArgb(255, 34, 28, 36);
                DrawPawPrintIcon(g, fill, outline, MarkerScaleForStep(markerSizeStep));
                break;
            }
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
            case PropKind.Berry:         DrawBerryIcon(g); break;
            case PropKind.Bamboo:        DrawBambooIcon(g); break;
            case PropKind.Seashell:      DrawSeashellIcon(g); break;
            case PropKind.Frisbee:       DrawFrisbeeIcon(g); break;
            case PropKind.Yuzu:          DrawYuzuIcon(g); break;
            case PropKind.IceFish:       DrawIceFishIcon(g); break;
            case PropKind.HydroTrident:  DrawHydroTridentIcon(g); break;
            case PropKind.BlossomFan:    DrawBlossomFanIcon(g); break;
            case PropKind.WindShuriken:  DrawWindShurikenIcon(g); break;
            case PropKind.SolarShield:   DrawSolarShieldIcon(g); break;
            case PropKind.SonicMic:      DrawSonicMicIcon(g); break;
            case PropKind.PrismGem:      DrawPrismGemIcon(g); break;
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

    // --- 6 New Superhero Signature Props (Tideguin, Bloompan, Galewolf, Solalion, Pulsechip, Prismbara) ---

    static void DrawHydroTridentIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(45f);
        using (var ink = new Pen(Color.FromArgb(14, 42, 78), 1.55f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            // Golden shaft + end finial
            using (var shaftEdge = new Pen(Color.FromArgb(14, 42, 78), 4.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var shaftFill = new Pen(Color.FromArgb(245, 192, 54), 2.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(shaftEdge, -2.0f, 0f, 12.2f, 0f);
                g.DrawLine(shaftFill, -2.0f, 0f, 12.2f, 0f);
            }
            // Curved twin outer aqua prongs (sleekly tucked behind the dominant center spearhead)
            using (var outerBr = new LinearGradientBrush(new RectangleF(-11, -8, 12, 16), Color.FromArgb(132, 245, 255), Color.FromArgb(18, 138, 236), 90f))
            {
                PointF[] topProng = {
                    new PointF(-3.0f, -1.6f), new PointF(-4.2f, -6.0f), new PointF(-9.6f, -5.2f),
                    new PointF(-7.4f, -3.2f), new PointF(-5.8f, -3.6f), new PointF(-5.0f, -1.4f)
                };
                PointF[] botProng = {
                    new PointF(-3.0f, 1.6f), new PointF(-4.2f, 6.0f), new PointF(-9.6f, 5.2f),
                    new PointF(-7.4f, 3.2f), new PointF(-5.8f, 3.6f), new PointF(-5.0f, 1.4f)
                };
                g.FillPolygon(outerBr, topProng); g.DrawPolygon(ink, topProng);
                g.FillPolygon(outerBr, botProng); g.DrawPolygon(ink, botProng);
            }
            // Dominant center spearhead prong pointing cleanly to upper-left (-13.2, 0)
            PointF[] centerProng = {
                new PointF(-13.2f, 0f), new PointF(-8.0f, -2.9f), new PointF(-3.2f, -1.8f),
                new PointF(-3.2f, 1.8f), new PointF(-8.0f, 2.9f)
            };
            using (var midBr = new LinearGradientBrush(new RectangleF(-13, -3, 11, 6), Color.FromArgb(196, 252, 255), Color.FromArgb(24, 152, 245), 90f))
            {
                g.FillPolygon(midBr, centerProng);
                using (var ridge = new Pen(Color.FromArgb(215, 255, 255, 255), 1.05f) { StartCap = LineCap.Round })
                    g.DrawLine(ridge, -10.8f, -0.3f, -4.4f, -0.3f);
                g.DrawPolygon(ink, centerProng);
            }
            // Golden ornate crossguard collar + pommel gem
            using (var gold = new SolidBrush(Color.FromArgb(252, 198, 56)))
            {
                g.FillRectangle(gold, -3.4f, -5.0f, 2.8f, 10.0f);
                g.DrawRectangle(ink, -3.4f, -5.0f, 2.8f, 10.0f);
            }
            using (var gem = new SolidBrush(Color.FromArgb(0, 236, 255)))
            {
                g.FillEllipse(gem, -3.0f, -1.4f, 2.4f, 2.8f);
                g.FillEllipse(gem, 10.2f, -1.9f, 3.8f, 3.8f);
                g.DrawEllipse(ink, 10.2f, -1.9f, 3.8f, 3.8f);
            }
        }
        g.Restore(st);
    }

    static void DrawBlossomFanIcon(Graphics g)
    {
        using (var ink = new Pen(Color.FromArgb(74, 24, 48), 1.55f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round })
        {
            // Pivot at lower-right (21.5, 24.5), fan sweeping generously toward upper-left!
            float px = 21.8f, py = 24.6f;
            float outerR = 19.6f, innerR = 7.4f;
            float startDeg = 188f, sweepDeg = 82f;
            using (var fanPath = new GraphicsPath())
            {
                fanPath.AddArc(px - outerR, py - outerR, outerR * 2f, outerR * 2f, startDeg, sweepDeg);
                fanPath.AddArc(px - innerR, py - innerR, innerR * 2f, innerR * 2f, startDeg + sweepDeg, -sweepDeg);
                fanPath.CloseFigure();
                using (var br = new LinearGradientBrush(new RectangleF(3, 4, 22, 22), Color.FromArgb(255, 224, 238), Color.FromArgb(248, 86, 152), 125f))
                    g.FillPath(br, fanPath);

                var sv = g.Save();
                g.SetClip(fanPath);
                // Spring-green leaf accent stripe along outer arc
                using (var leafBand = new Pen(Color.FromArgb(210, 68, 206, 114), 3.0f))
                    g.DrawArc(leafBand, px - (outerR - 2.0f), py - (outerR - 2.0f), (outerR - 2.0f) * 2f, (outerR - 2.0f) * 2f, startDeg, sweepDeg);
                // Pleat ribs radiating from pivot
                using (var rib = new Pen(Color.FromArgb(145, 168, 42, 92), 1.0f))
                {
                    for (int i = 1; i <= 5; i++)
                    {
                        double ang = (startDeg + sweepDeg * (i / 6.0)) * Math.PI / 180.0;
                        g.DrawLine(rib, px + (float)Math.Cos(ang) * innerR, py + (float)Math.Sin(ang) * innerR,
                            px + (float)Math.Cos(ang) * outerR, py + (float)Math.Sin(ang) * outerR);
                    }
                }
                // Crisp 5-petal white sakura flower emblem in center of fan
                float fx = 12.2f, fy = 14.2f;
                using (var petBr = new SolidBrush(Color.FromArgb(255, 252, 254)))
                using (var cenBr = new SolidBrush(Color.FromArgb(255, 208, 66)))
                {
                    for (int p = 0; p < 5; p++)
                    {
                        double a = p * (Math.PI * 2.0 / 5.0) - Math.PI * 0.5;
                        g.FillEllipse(petBr, fx + (float)Math.Cos(a) * 2.3f - 1.7f, fy + (float)Math.Sin(a) * 2.3f - 1.7f, 3.4f, 3.4f);
                    }
                    g.FillEllipse(cenBr, fx - 1.3f, fy - 1.3f, 2.6f, 2.6f);
                }
                g.Restore(sv);
                g.DrawPath(ink, fanPath);
            }
            // Wooden bamboo guard sticks & pivot rivet
            using (var stickEdge = new Pen(Color.FromArgb(74, 24, 48), 3.8f) { StartCap = LineCap.Round })
            using (var stickFill = new Pen(Color.FromArgb(204, 146, 86), 1.9f) { StartCap = LineCap.Round })
            {
                double a1 = startDeg * Math.PI / 180.0;
                double a2 = (startDeg + sweepDeg) * Math.PI / 180.0;
                g.DrawLine(stickEdge, px, py, px + (float)Math.Cos(a1) * innerR, py + (float)Math.Sin(a1) * innerR);
                g.DrawLine(stickEdge, px, py, px + (float)Math.Cos(a2) * innerR, py + (float)Math.Sin(a2) * innerR);
                g.DrawLine(stickFill, px, py, px + (float)Math.Cos(a1) * innerR, py + (float)Math.Sin(a1) * innerR);
                g.DrawLine(stickFill, px, py, px + (float)Math.Cos(a2) * innerR, py + (float)Math.Sin(a2) * innerR);
            }
            using (var pin = new SolidBrush(Color.FromArgb(255, 214, 96)))
            {
                g.FillEllipse(pin, px - 2.6f, py - 2.6f, 5.2f, 5.2f);
                g.DrawEllipse(ink, px - 2.6f, py - 2.6f, 5.2f, 5.2f);
            }
        }
    }

    static void DrawWindShurikenIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(-45f); // Blade #0 points directly upper-left (~7, 7) for crisp cursor pointing!
        using (var ink = new Pen(Color.FromArgb(14, 56, 66), 1.55f) { LineJoin = LineJoin.Round })
        {
            for (int i = 0; i < 4; i++)
            {
                var bs = g.Save();
                g.RotateTransform(i * 90f);
                using (var blade = new GraphicsPath())
                {
                    blade.AddBezier(0f, -2.4f, 4.0f, -6.4f, 9.0f, -4.4f, 11.6f, 0f);
                    blade.AddBezier(11.6f, 0f, 7.6f, 2.2f, 4.0f, 2.6f, 0f, 2.2f);
                    blade.CloseFigure();
                    bool mintLead = (i & 1) == 0;
                    Color c1 = mintLead ? Color.FromArgb(204, 255, 242) : Color.FromArgb(246, 250, 255);
                    Color c2 = mintLead ? Color.FromArgb(22, 220, 155) : Color.FromArgb(136, 198, 210);
                    using (var br = new LinearGradientBrush(new RectangleF(0, -6, 12, 9), c1, c2, 45f))
                        g.FillPath(br, blade);
                    using (var hi = new Pen(Color.FromArgb(225, 255, 255, 255), 1.05f) { StartCap = LineCap.Round })
                        g.DrawLine(hi, 3.0f, -2.2f, 9.2f, -0.6f);
                    g.DrawPath(ink, blade);
                }
                g.Restore(bs);
            }
            // Center cyclone ring hub
            using (var hub = new SolidBrush(Color.FromArgb(22, 88, 102)))
            using (var core = new SolidBrush(Color.FromArgb(224, 255, 248)))
            {
                g.FillEllipse(hub, -4.4f, -4.4f, 8.8f, 8.8f);
                g.DrawEllipse(ink, -4.4f, -4.4f, 8.8f, 8.8f);
                g.FillEllipse(core, -2.1f, -2.1f, 4.2f, 4.2f);
                g.DrawEllipse(ink, -2.1f, -2.1f, 4.2f, 4.2f);
            }
        }
        g.Restore(st);
    }

    static void DrawSolarShieldIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        using (var ink = new Pen(Color.FromArgb(88, 30, 16), 1.35f) { LineJoin = LineJoin.Round })
        {
            // 8-ray golden sunburst outer silhouette (top spike at (0, -11.4) -> y=4.6!)
            var rays = new PointF[16];
            for (int i = 0; i < 16; i++)
            {
                double ang = -Math.PI * 0.5 + i * Math.PI / 8.0;
                float rad = (i & 1) == 0 ? 11.5f : 7.6f;
                rays[i] = new PointF((float)Math.Cos(ang) * rad, (float)Math.Sin(ang) * rad);
            }
            using (var goldBr = new LinearGradientBrush(new RectangleF(-12, -12, 24, 24), Color.FromArgb(255, 250, 168), Color.FromArgb(255, 172, 0), 120f))
                g.FillPolygon(goldBr, rays);
            g.DrawPolygon(ink, rays);

            // Regal crimson inner shield ring
            using (var crimBr = new LinearGradientBrush(new RectangleF(-7.4f, -7.4f, 14.8f, 14.8f), Color.FromArgb(238, 66, 78), Color.FromArgb(164, 22, 42), 135f))
                g.FillEllipse(crimBr, -7.2f, -7.2f, 14.4f, 14.4f);
            g.DrawEllipse(ink, -7.2f, -7.2f, 14.4f, 14.4f);

            // Radiant golden-white sun core emblem
            using (var coreBr = new LinearGradientBrush(new RectangleF(-4.2f, -4.2f, 8.4f, 8.4f), Color.FromArgb(255, 254, 232), Color.FromArgb(255, 192, 28), 135f))
                g.FillEllipse(coreBr, -4.0f, -4.0f, 8.0f, 8.0f);
            g.DrawEllipse(ink, -4.0f, -4.0f, 8.0f, 8.0f);
            using (var hi = new SolidBrush(Color.FromArgb(215, 255, 255, 255)))
                g.FillEllipse(hi, -2.5f, -2.8f, 2.8f, 2.0f);
        }
        g.Restore(st);
    }

    static void DrawSonicMicIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(45f);
        using (var ink = new Pen(Color.FromArgb(26, 18, 58), 1.55f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round })
        {
            // Glowing neon-cyan soundwave rings behind upper-left mic dome
            using (var waveRim = new Pen(Color.FromArgb(26, 18, 58), 3.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var waveFill = new Pen(Color.FromArgb(0, 240, 255), 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawArc(waveRim, -12.6f, -8.4f, 11.6f, 16.8f, 128f, 104f);
                g.DrawArc(waveFill, -12.6f, -8.4f, 11.6f, 16.8f, 128f, 104f);
            }
            // Ergonomic tapered dark-indigo handle with neon-magenta LED ring
            PointF[] handle = {
                new PointF(-1.5f, -3.4f), new PointF(11.6f, -2.2f),
                new PointF(12.2f, 0f), new PointF(11.6f, 2.2f), new PointF(-1.5f, 3.4f)
            };
            using (var hBr = new LinearGradientBrush(new RectangleF(-2, -4, 15, 8), Color.FromArgb(72, 62, 138), Color.FromArgb(28, 22, 64), 90f))
                g.FillPolygon(hBr, handle);
            using (var led = new SolidBrush(Color.FromArgb(255, 46, 147)))
                g.FillRectangle(led, 3.0f, -2.4f, 2.6f, 4.8f);
            using (var ledC = new SolidBrush(Color.FromArgb(0, 240, 255)))
                g.FillRectangle(ledC, 7.6f, -1.8f, 1.8f, 3.6f);
            g.DrawPolygon(ink, handle);

            // Plump glowing futuristic mic dome at upper-left (-5.8, 0)
            RectangleF dome = new RectangleF(-10.8f, -5.0f, 10.0f, 10.0f);
            using (var dBr = new LinearGradientBrush(dome, Color.FromArgb(255, 114, 194), Color.FromArgb(228, 32, 128), 115f))
                g.FillEllipse(dBr, dome);
            // Glowing neon-cyan collar band & grille mesh bars
            using (var band = new Pen(Color.FromArgb(0, 244, 255), 2.1f) { StartCap = LineCap.Round })
                g.DrawLine(band, -4.6f, -4.4f, -4.6f, 4.4f);
            using (var mesh = new Pen(Color.FromArgb(165, 255, 232, 248), 1.0f) { StartCap = LineCap.Round })
            {
                g.DrawLine(mesh, -7.8f, -3.4f, -7.8f, 3.4f);
                g.DrawLine(mesh, -9.4f, -1.6f, -6.2f, -1.6f);
                g.DrawLine(mesh, -9.4f, 1.6f, -6.2f, 1.6f);
            }
            using (var hi = new SolidBrush(Color.FromArgb(205, 255, 255, 255)))
                g.FillEllipse(hi, -9.6f, -3.6f, 3.2f, 2.2f);
            g.DrawEllipse(ink, dome);
        }
        g.Restore(st);
    }

    static void DrawPrismGemIcon(Graphics g)
    {
        using (var ink = new Pen(Color.FromArgb(44, 20, 82), 1.55f) { LineJoin = LineJoin.Round })
        {
            // Faceted iridescent orchid-cyan crystal diamond (top apex at (16, 4.6), bottom at (16, 27.4))
            PointF top = new PointF(16.0f, 4.6f);
            PointF right = new PointF(24.2f, 16.0f);
            PointF bot = new PointF(16.0f, 27.4f);
            PointF left = new PointF(7.8f, 16.0f);
            PointF cTop = new PointF(16.0f, 11.4f);
            PointF cRight = new PointF(19.6f, 16.0f);
            PointF cBot = new PointF(16.0f, 20.6f);
            PointF cLeft = new PointF(12.4f, 16.0f);

            // Outer 4 beveled facets
            using (var fTL = new SolidBrush(Color.FromArgb(184, 252, 255))) g.FillPolygon(fTL, new[] { top, cTop, cLeft, left });
            using (var fTR = new SolidBrush(Color.FromArgb(236, 178, 255))) g.FillPolygon(fTR, new[] { top, right, cRight, cTop });
            using (var fBL = new SolidBrush(Color.FromArgb(92, 224, 255)))  g.FillPolygon(fBL, new[] { left, cLeft, cBot, bot });
            using (var fBR = new SolidBrush(Color.FromArgb(148, 56, 224)))  g.FillPolygon(fBR, new[] { right, bot, cBot, cRight });

            // Luminous inner diamond table facet
            using (var tableBr = new LinearGradientBrush(new RectangleF(12, 11, 8, 10), Color.FromArgb(255, 252, 255), Color.FromArgb(196, 108, 255), 125f))
                g.FillPolygon(tableBr, new[] { cTop, cRight, cBot, cLeft });

            // Crisp specular facet ridge lines
            using (var ridge = new Pen(Color.FromArgb(195, 255, 255, 255), 1.0f))
            {
                g.DrawLine(ridge, top, cTop); g.DrawLine(ridge, left, cLeft);
                g.DrawLine(ridge, right, cRight); g.DrawLine(ridge, bot, cBot);
                g.DrawPolygon(ridge, new[] { cTop, cRight, cBot, cLeft });
            }
            g.DrawPolygon(ink, new[] { top, right, bot, left });

            // Crisp 4-point prismatic sparkle tucked safely inside margin at (24.4, 8.6)
            float sx = 24.4f, sy = 8.6f;
            PointF[] spk = {
                new PointF(sx, sy - 3.2f), new PointF(sx + 0.9f, sy - 0.9f),
                new PointF(sx + 3.2f, sy), new PointF(sx + 0.9f, sy + 0.9f),
                new PointF(sx, sy + 3.2f), new PointF(sx - 0.9f, sy + 0.9f),
                new PointF(sx - 3.2f, sy), new PointF(sx - 0.9f, sy - 0.9f)
            };
            using (var sInk = new Pen(Color.FromArgb(44, 20, 82), 1.1f) { LineJoin = LineJoin.Round })
            using (var sFill = new SolidBrush(Color.FromArgb(255, 252, 196)))
            {
                g.DrawPolygon(sInk, spk);
                g.FillPolygon(sFill, spk);
            }
        }
    }

    // --- 6 Wild Species Signature Props (Red Fox, Red Panda, Coral Crab, Golden Retriever, Capybara, Emperor Penguin) ---

    static void DrawBerryIcon(Graphics g)
    {
        using (var ink = new Pen(Color.FromArgb(74, 20, 34), 1.55f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round })
        {
            using (var stem = new Pen(Color.FromArgb(104, 62, 34), 2.0f) { StartCap = LineCap.Round })
                g.DrawBezier(stem, 15.6f, 8.2f, 16.0f, 5.6f, 17.8f, 4.6f, 19.6f, 4.4f);
            using (var leafBr = new LinearGradientBrush(new RectangleF(6, 4, 20, 9), Color.FromArgb(124, 214, 108), Color.FromArgb(46, 138, 62), 90f))
            {
                var s1 = g.Save(); g.TranslateTransform(12.2f, 7.6f); g.RotateTransform(-24f);
                g.FillEllipse(leafBr, -5.2f, -2.6f, 10.4f, 5.2f); g.DrawEllipse(ink, -5.2f, -2.6f, 10.4f, 5.2f); g.Restore(s1);
                var s2 = g.Save(); g.TranslateTransform(20.0f, 8.8f); g.RotateTransform(26f);
                g.FillEllipse(leafBr, -4.8f, -2.5f, 9.6f, 5.0f); g.DrawEllipse(ink, -4.8f, -2.5f, 9.6f, 5.0f); g.Restore(s2);
            }
            float[] bx = { 20.4f, 14.8f, 11.4f };
            float[] by = { 15.6f, 21.0f, 12.6f };
            float[] br = { 5.2f, 5.5f, 5.4f };
            for (int i = 0; i < 3; i++)
            {
                RectangleF rc = new RectangleF(bx[i] - br[i], by[i] - br[i], br[i] * 2f, br[i] * 2f);
                using (var fill = new LinearGradientBrush(rc, Color.FromArgb(255, 98, 122), Color.FromArgb(178, 22, 52), 135f))
                    g.FillEllipse(fill, rc);
                using (var seed = new SolidBrush(Color.FromArgb(150, 255, 226, 176)))
                {
                    g.FillEllipse(seed, bx[i] - 1.4f, by[i] + 1.2f, 1.3f, 1.3f);
                    g.FillEllipse(seed, bx[i] + 1.6f, by[i] - 0.6f, 1.3f, 1.3f);
                }
                using (var hi = new SolidBrush(Color.FromArgb(195, 255, 244, 248)))
                    g.FillEllipse(hi, bx[i] - br[i] * 0.52f, by[i] - br[i] * 0.56f, br[i] * 0.55f, br[i] * 0.36f);
                g.DrawEllipse(ink, rc);
            }
        }
    }

    static void DrawBambooIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(45f);
        using (var ink = new Pen(Color.FromArgb(34, 64, 34), 1.55f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round })
        {
            // Small crisp fluttering bamboo leaf sprouting off right side
            using (var leaf = new GraphicsPath())
            {
                leaf.AddBezier(-1.5f, -3.5f, 2.0f, -10.0f, 8.2f, -10.8f, 10.6f, -6.5f);
                leaf.AddBezier(10.6f, -6.5f, 6.2f, -4.6f, 2.2f, -3.6f, -1.5f, -3.5f);
                leaf.CloseFigure();
                using (var lb = new LinearGradientBrush(new RectangleF(-2, -11, 13, 8), Color.FromArgb(156, 232, 104), Color.FromArgb(62, 162, 66), 60f))
                    g.FillPath(lb, leaf);
                g.DrawPath(ink, leaf);
            }
            // Main tender bamboo shoot body pointing upper-left (-12.8, 0)
            using (var shoot = new GraphicsPath())
            {
                shoot.AddBezier(-12.8f, 0f, -6.8f, -4.4f, 2.2f, -5.8f, 10.2f, -5.0f);
                shoot.AddBezier(10.2f, -5.0f, 12.0f, -2.4f, 12.0f, 2.4f, 10.2f, 5.0f);
                shoot.AddBezier(10.2f, 5.0f, 2.2f, 5.8f, -6.8f, 4.4f, -12.8f, 0f);
                shoot.CloseFigure();
                using (var sb = new LinearGradientBrush(new RectangleF(-13, -6, 26, 12), Color.FromArgb(182, 240, 114), Color.FromArgb(54, 152, 66), 90f))
                    g.FillPath(sb, shoot);
                var clipSave = g.Save();
                g.SetClip(shoot);
                // Warm overlapping bamboo shoot husk sheaths at lower base
                PointF[] husk1 = { new PointF(-1.5f, 5.6f), new PointF(4.8f, -4.2f), new PointF(12.2f, -5.4f), new PointF(12.2f, 5.6f) };
                PointF[] husk2 = { new PointF(3.6f, -5.6f), new PointF(7.8f, 4.6f), new PointF(12.2f, 5.6f), new PointF(12.2f, -5.6f) };
                using (var hb1 = new SolidBrush(Color.FromArgb(236, 206, 136)))
                using (var hb2 = new SolidBrush(Color.FromArgb(196, 148, 76)))
                {
                    g.FillPolygon(hb1, husk1);
                    g.FillPolygon(hb2, husk2);
                }
                using (var node = new Pen(Color.FromArgb(170, 38, 86, 40), 1.35f))
                {
                    g.DrawLine(node, -4.2f, -4.4f, -4.2f, 4.4f);
                    g.DrawLine(node, 1.8f, -5.4f, 1.8f, 5.4f);
                    g.DrawLine(node, 7.2f, -5.2f, 7.2f, 5.2f);
                }
                using (var hi = new SolidBrush(Color.FromArgb(135, 246, 255, 224)))
                    g.FillEllipse(hi, -9.2f, -2.5f, 8.8f, 2.2f);
                g.Restore(clipSave);
                g.DrawPath(ink, shoot);
            }
        }
        g.Restore(st);
    }

    static void DrawSeashellIcon(Graphics g)
    {
        using (var ink = new Pen(Color.FromArgb(88, 38, 52), 1.55f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round })
        {
            // Hinge base wings
            using (var baseBr = new SolidBrush(Color.FromArgb(228, 128, 126)))
            {
                PointF[] hinge = {
                    new PointF(10.6f, 23.0f), new PointF(21.4f, 23.0f),
                    new PointF(20.0f, 27.2f), new PointF(12.0f, 27.2f)
                };
                g.FillPolygon(baseBr, hinge);
                g.DrawPolygon(ink, hinge);
            }
            // Scalloped fan shell silhouette
            using (var fan = new GraphicsPath())
            {
                fan.AddBezier(11.6f, 24.4f, 6.2f, 20.6f, 4.4f, 15.2f, 5.8f, 11.4f);
                fan.AddBezier(5.8f, 11.4f, 7.2f, 8.0f, 10.6f, 5.2f, 16.0f, 4.6f);
                fan.AddBezier(16.0f, 4.6f, 21.4f, 5.2f, 24.8f, 8.0f, 26.2f, 11.4f);
                fan.AddBezier(26.2f, 11.4f, 27.6f, 15.2f, 25.8f, 20.6f, 20.4f, 24.4f);
                fan.CloseFigure();
                using (var br = new LinearGradientBrush(new RectangleF(4, 4, 24, 22), Color.FromArgb(255, 236, 226), Color.FromArgb(234, 122, 128), 105f))
                    g.FillPath(br, fan);
                using (var rib = new Pen(Color.FromArgb(145, 168, 72, 84), 1.25f) { StartCap = LineCap.Round })
                {
                    g.DrawLine(rib, 16.0f, 23.2f, 8.2f, 11.2f);
                    g.DrawLine(rib, 16.0f, 23.2f, 12.2f, 6.6f);
                    g.DrawLine(rib, 16.0f, 23.2f, 16.0f, 5.6f);
                    g.DrawLine(rib, 16.0f, 23.2f, 19.8f, 6.6f);
                    g.DrawLine(rib, 16.0f, 23.2f, 23.8f, 11.2f);
                }
                g.DrawPath(ink, fan);
            }
            // Luminous iridescent pearl at center of shell
            RectangleF pearlRc = new RectangleF(12.2f, 14.0f, 7.6f, 7.6f);
            using (var pb = new LinearGradientBrush(pearlRc, Color.FromArgb(255, 255, 255), Color.FromArgb(210, 234, 246), 135f))
                g.FillEllipse(pb, pearlRc);
            using (var glint = new SolidBrush(Color.White))
                g.FillEllipse(glint, 13.8f, 15.4f, 2.4f, 1.8f);
            g.DrawEllipse(ink, pearlRc);
        }
    }

    static void DrawFrisbeeIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(24f);
        using (var ink = new Pen(Color.FromArgb(22, 60, 74), 1.6f) { LineJoin = LineJoin.Round })
        {
            // 3D lower rim lip for depth
            using (var lip = new SolidBrush(Color.FromArgb(18, 122, 134)))
            {
                g.FillEllipse(lip, -11.8f, -5.6f, 23.6f, 14.4f);
                g.DrawEllipse(ink, -11.8f, -5.6f, 23.6f, 14.4f);
            }
            // Main top aerodynamic disc
            RectangleF topRc = new RectangleF(-11.8f, -7.2f, 23.6f, 14.0f);
            using (var discBr = new LinearGradientBrush(topRc, Color.FromArgb(98, 238, 224), Color.FromArgb(20, 164, 174), 110f))
                g.FillEllipse(discBr, topRc);
            using (var ring = new Pen(Color.FromArgb(195, 236, 255, 252), 1.45f))
                g.DrawEllipse(ring, -8.8f, -4.9f, 17.6f, 9.4f);
            using (var badge = new SolidBrush(Color.FromArgb(255, 214, 86)))
            using (var bRim = new Pen(Color.FromArgb(156, 102, 22), 1.05f))
            {
                g.FillEllipse(badge, -4.4f, -2.5f, 8.8f, 4.8f);
                g.DrawEllipse(bRim, -4.4f, -2.5f, 8.8f, 4.8f);
            }
            using (var hi = new SolidBrush(Color.FromArgb(130, 255, 255, 255)))
                g.FillEllipse(hi, -8.2f, -5.2f, 6.2f, 2.2f);
            g.DrawEllipse(ink, topRc);
        }
        g.Restore(st);
    }

    static void DrawYuzuIcon(Graphics g)
    {
        using (var ink = new Pen(Color.FromArgb(92, 56, 18), 1.55f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round })
        {
            using (var stem = new Pen(Color.FromArgb(108, 66, 28), 2.1f) { StartCap = LineCap.Round })
                g.DrawLine(stem, 15.8f, 9.8f, 15.0f, 6.0f);
            using (var leafBr = new LinearGradientBrush(new RectangleF(9, 4, 16, 7), Color.FromArgb(128, 214, 96), Color.FromArgb(52, 146, 58), 90f))
            {
                var s1 = g.Save(); g.TranslateTransform(20.2f, 7.6f); g.RotateTransform(-18f);
                g.FillEllipse(leafBr, -4.8f, -2.4f, 9.6f, 4.8f); g.DrawEllipse(ink, -4.8f, -2.4f, 9.6f, 4.8f); g.Restore(s1);
                var s2 = g.Save(); g.TranslateTransform(12.2f, 8.0f); g.RotateTransform(24f);
                g.FillEllipse(leafBr, -3.4f, -1.9f, 6.8f, 3.8f); g.DrawEllipse(ink, -3.4f, -1.9f, 6.8f, 3.8f); g.Restore(s2);
            }
            RectangleF bodyRc = new RectangleF(5.6f, 9.2f, 20.8f, 18.2f);
            using (var gp = new GraphicsPath())
            {
                gp.AddBezier(16.0f, 9.2f, 23.6f, 9.2f, 26.4f, 14.0f, 26.4f, 18.6f);
                gp.AddBezier(26.4f, 18.6f, 26.4f, 24.4f, 21.8f, 27.4f, 16.0f, 27.4f);
                gp.AddBezier(16.0f, 27.4f, 10.2f, 27.4f, 5.6f, 24.4f, 5.6f, 18.6f);
                gp.AddBezier(5.6f, 18.6f, 5.6f, 14.0f, 8.4f, 9.2f, 16.0f, 9.2f);
                gp.CloseFigure();
                using (var br = new LinearGradientBrush(bodyRc, Color.FromArgb(255, 234, 96), Color.FromArgb(234, 152, 24), 125f))
                    g.FillPath(br, gp);
                using (var hi = new SolidBrush(Color.FromArgb(175, 255, 254, 224)))
                    g.FillEllipse(hi, 8.8f, 12.2f, 5.8f, 3.6f);
                using (var zest = new SolidBrush(Color.FromArgb(120, 184, 106, 14)))
                {
                    g.FillEllipse(zest, 19.5f, 15.2f, 1.4f, 1.4f);
                    g.FillEllipse(zest, 21.4f, 19.0f, 1.4f, 1.4f);
                    g.FillEllipse(zest, 17.6f, 22.6f, 1.4f, 1.4f);
                    g.FillEllipse(zest, 11.4f, 21.4f, 1.4f, 1.4f);
                }
                g.DrawPath(ink, gp);
            }
        }
    }

    static void DrawIceFishIcon(Graphics g)
    {
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.RotateTransform(45f);
        PointF[] tail = { new PointF(5.8f, 0f), new PointF(13.0f, -5.2f), new PointF(10.6f, 0f), new PointF(13.0f, 5.2f) };
        using (var finBr = new SolidBrush(Color.FromArgb(126, 200, 242)))
        using (var ink = new Pen(Color.FromArgb(30, 52, 84), 1.6f) { LineJoin = LineJoin.Round })
        {
            g.FillPolygon(finBr, tail); g.DrawPolygon(ink, tail);
            using (var fin = new GraphicsPath())
            {
                fin.AddBezier(-2.5f, -3.8f, 1.0f, -7.8f, 4.6f, -6.8f, 4.8f, -3.2f);
                fin.CloseFigure();
                g.FillPath(finBr, fin); g.DrawPath(ink, fin);
            }
            using (var body = new GraphicsPath())
            {
                body.AddBezier(-13.2f, 0f, -8.4f, -5.8f, 2.2f, -5.4f, 7.6f, 0f);
                body.AddBezier(7.6f, 0f, 2.2f, 5.4f, -8.4f, 5.8f, -13.2f, 0f);
                body.CloseFigure();
                using (var br = new LinearGradientBrush(new RectangleF(-14, -6, 23, 12), Color.FromArgb(74, 134, 198), Color.FromArgb(242, 250, 255), 90f))
                    g.FillPath(br, body);
                using (var sheen = new Pen(Color.FromArgb(185, 122, 228, 255), 1.55f) { StartCap = LineCap.Round })
                    g.DrawLine(sheen, -6.8f, -0.4f, 4.4f, -0.4f);
                using (var scale = new Pen(Color.FromArgb(125, 48, 92, 148), 1.15f) { StartCap = LineCap.Round })
                {
                    g.DrawArc(scale, -3.4f, -3.0f, 3.0f, 6.0f, 250, 140);
                    g.DrawArc(scale, 0.4f, -2.6f, 2.8f, 5.2f, 250, 140);
                }
                g.DrawPath(ink, body);
            }
            using (var gill = new Pen(Color.FromArgb(155, 38, 72, 118), 1.25f) { StartCap = LineCap.Round })
                g.DrawArc(gill, -7.2f, -2.8f, 3.4f, 5.6f, 290, 140);
            using (var eye = new SolidBrush(Color.FromArgb(24, 34, 52))) g.FillEllipse(eye, -9.8f, -2.1f, 2.8f, 2.8f);
            using (var glint = new SolidBrush(Color.White)) g.FillEllipse(glint, -9.4f, -1.7f, 1.1f, 1.1f);
        }
        g.Restore(st);
    }

    // Crisp customizable Paw Print marker (chubby heart-shaped main pad + 4 balanced rounded toe beans, 0 edge clip at S/M/L!)
    internal static void DrawPawPrintIcon(Graphics g, Color fill, Color outline, float sizeScale)
    {
        float sc = Math.Max(0.55f, Math.Min(1.35f, sizeScale));
        var st = g.Save();
        g.TranslateTransform(16f, 16f);
        g.ScaleTransform(sc, sc);

        float strokeW = 1.55f / (float)Math.Sqrt(sc);
        Color fillHi = Color.FromArgb(255,
            Math.Min(255, fill.R + 42),
            Math.Min(255, fill.G + 42),
            Math.Min(255, fill.B + 42));
        Color fillLo = Color.FromArgb(255,
            Math.Max(0, fill.R - 26),
            Math.Max(0, fill.G - 26),
            Math.Max(0, fill.B - 26));
        double luma = 0.299 * fill.R + 0.587 * fill.G + 0.114 * fill.B;
        Color glintCol = Color.FromArgb(luma > 210.0 ? 115 : 175, 255, 255, 255);

        using (var ink = new Pen(outline, strokeW) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var glintBr = new SolidBrush(glintCol))
        {
            // 4 balanced rounded toe beans arranged in a plump feline arch
            float[] tx = { -6.25f, -2.45f, 2.45f, 6.25f };
            float[] ty = { -1.55f, -5.25f, -5.25f, -1.55f };
            float[] tw = { 3.65f, 3.85f, 3.85f, 3.65f };
            float[] th = { 4.55f, 4.85f, 4.85f, 4.55f };
            float[] ta = { -26f, -9f, 9f, 26f };

            for (int i = 0; i < 4; i++)
            {
                var ts = g.Save();
                g.TranslateTransform(tx[i], ty[i]);
                g.RotateTransform(ta[i]);
                RectangleF rc = new RectangleF(-tw[i] * 0.5f, -th[i] * 0.5f, tw[i], th[i]);
                using (var tb = new LinearGradientBrush(rc, fillHi, fillLo, 120f))
                    g.FillEllipse(tb, rc);
                g.FillEllipse(glintBr, -tw[i] * 0.24f, -th[i] * 0.32f, tw[i] * 0.36f, th[i] * 0.24f);
                g.DrawEllipse(ink, rc);
                g.Restore(ts);
            }

            // Chubby inverted-heart main metacarpal pad (solid opaque center at (0, 1.3))
            using (var pad = new GraphicsPath())
            {
                pad.AddBezier(0f, -1.35f, 3.6f, -1.35f, 5.55f, 1.15f, 5.25f, 4.25f);
                pad.AddBezier(5.25f, 4.25f, 4.95f, 7.05f, 2.25f, 7.65f, 0f, 6.15f);
                pad.AddBezier(0f, 6.15f, -2.25f, 7.65f, -4.95f, 7.05f, -5.25f, 4.25f);
                pad.AddBezier(-5.25f, 4.25f, -5.55f, 1.15f, -3.6f, -1.35f, 0f, -1.35f);
                pad.CloseFigure();

                using (var pb = new LinearGradientBrush(new RectangleF(-5.6f, -1.5f, 11.2f, 9.2f), fillHi, fillLo, 115f))
                    g.FillPath(pb, pad);
                g.FillEllipse(glintBr, -2.8f, 0.0f, 3.4f, 1.9f);
                g.DrawPath(ink, pad);
            }
        }
        g.Restore(st);
    }

    static void DrawDotIcon(Graphics g, bool forCursor, int markerRgb = -1, int markerSizeStep = 1)
    {
        float scale = MarkerScaleForStep(markerSizeStep);
        float r = (forCursor ? 4.4f : 5.6f) * scale;
        if (markerRgb < 0)
        {
            using (var sh = new SolidBrush(Color.FromArgb(48, 0, 0, 0)))
                g.FillEllipse(sh, 16f - r - 1.6f, 16f - r - 1.0f, (r + 1.6f) * 2f, (r + 1.6f) * 2f);
            using (var halo = new SolidBrush(Color.White))
                g.FillEllipse(halo, 16f - r - 1.8f, 16f - r - 1.8f, (r + 1.8f) * 2f, (r + 1.8f) * 2f);
            using (var core = new SolidBrush(Color.FromArgb(245, 28, 30, 38)))
                g.FillEllipse(core, 16f - r, 16f - r, r * 2f, r * 2f);
            using (var hi = new SolidBrush(Color.FromArgb(190, 255, 255, 255)))
                g.FillEllipse(hi, 16f - r * 0.45f, 16f - r * 0.55f, r * 0.5f, r * 0.5f);
            return;
        }
        Color fill = Color.FromArgb(255, (markerRgb >> 16) & 255, (markerRgb >> 8) & 255, markerRgb & 255);
        double luma = 0.299 * fill.R + 0.587 * fill.G + 0.114 * fill.B;
        Color ringCol = luma < 110.0 ? Color.White : Color.FromArgb(255, 32, 28, 36);
        using (var sh = new SolidBrush(Color.FromArgb(48, 0, 0, 0)))
            g.FillEllipse(sh, 16f - r - 2.0f, 16f - r - 1.2f, (r + 2.0f) * 2f, (r + 2.0f) * 2f);
        if (luma >= 110.0)
        {
            // Subtle white outer halo around the dark contrast ring so bright dots stay crisp on dark editors!
            using (var outerW = new SolidBrush(Color.FromArgb(215, 250, 252, 255)))
                g.FillEllipse(outerW, 16f - r - 2.4f, 16f - r - 2.4f, (r + 2.4f) * 2f, (r + 2.4f) * 2f);
        }
        using (var halo = new SolidBrush(ringCol))
            g.FillEllipse(halo, 16f - r - 1.55f, 16f - r - 1.55f, (r + 1.55f) * 2f, (r + 1.55f) * 2f);
        using (var core = new SolidBrush(fill))
            g.FillEllipse(core, 16f - r, 16f - r, r * 2f, r * 2f);
        using (var hi = new SolidBrush(Color.FromArgb(luma > 210.0 ? 115 : 185, 255, 255, 255)))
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
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, uint flags);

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
    Point lastOrigin;
    Size lastSize;
    bool visible, affinityApplied, currentHide, justShown;
    double lastIdlePaint = -1;

    public bool Active { get { return visible; } }

    public void CoverIn(SpaceGuard guard) { if (visible) guard.Cover(Handle, dc, lastOrigin); }

    public bool ConsumeJustShown()
    {
        bool v = justShown;
        justShown = false;
        return v;
    }

    void EnsureWindow()
    {
        if (Handle != IntPtr.Zero) return;
        visible = false;
        affinityApplied = false;
        CreateHandle(new CreateParams
        {
            Caption = "MyCursorPet Laser",
            Style = unchecked((int)0x80000000),
            ExStyle = 0x80000 | 0x20 | 0x8 | 0x80 | 0x08000000
        });
        DesktopSense.HardenLayeredHwnd(Handle);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0082) // WM_NCDESTROY
        {
            visible = false;
            affinityApplied = false;
            ReleaseSurface();
        }
        if (DesktopSense.HandleLayeredWndProc(ref m, Handle, true, null)) return;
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
        if (visible && Handle != IntPtr.Zero)
        {
            affinityApplied = true;
            if (SetWindowDisplayAffinity(Handle, hide ? 0x11u : 0x00u) && dc != IntPtr.Zero && lastSize.Width > 0 && lastSize.Height > 0)
            {
                var origin = lastOrigin;
                var size = lastSize;
                var src = Point.Empty;
                var blend = new Blend { opacity = 255, alpha = 1 };
                if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref src, 0, ref blend, 2))
                {
                    ShowWindow(Handle, 0);
                    visible = false;
                }
            }
        }
        else affinityApplied = false;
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

    public void Step(Point cursorPos, double time, float dpi, bool enabled, bool hideFromCapture)
    {
        if (!enabled) { HideOverlay(); return; }
        EnsureWindow();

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

        if (ptCount <= 1 && lastIdlePaint > 0 && time - lastIdlePaint < 0.05 && affinityApplied && currentHide == hideFromCapture) return;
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
        DesktopSense.FlushGdi();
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

        bmpG.Flush(FlushIntention.Sync);
        DesktopSense.FlushGdi();
        var origin = new Point(ox, oy);
        var size = new Size(w, h);
        var src = Point.Empty;
        var blend = new Blend { opacity = 255, alpha = 1 };
        if (UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref src, 0, ref blend, 2))
        {
            lastOrigin = origin;
            lastSize = size;
            if (!visible) { ShowWindow(Handle, 8); visible = true; justShown = true; }
            if (!affinityApplied || currentHide != hideFromCapture)
            {
                currentHide = hideFromCapture;
                affinityApplied = true;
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

    public void Dispose()
    {
        ReleaseSurface();
        outerPen.Dispose();
        innerPen.Dispose();
        if (Handle != IntPtr.Zero) DestroyHandle();
        visible = false;
    }
}
