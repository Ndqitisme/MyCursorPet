using System.Diagnostics;
using System.Runtime.InteropServices;
using MyCursorPet.Skin;

namespace MyCursorPet.Native;

/// <summary>
/// Manages Companion Mode vs Replace Mode with 3-layer absolute cursor restoration safety:
/// (a) ProcessExit / UnhandledException / WM_ENDSESSION hooks,
/// (b) Global Emergency Hotkey Ctrl+Alt+Shift+P,
/// (c) Persistent session lock file in %LOCALAPPDATA%\MyCursorPet\replace-active.lock + lightweight `--watchdog &lt;pid&gt;` child process.
/// </summary>
public sealed class CursorManager : IDisposable
{
    // Preserve semantic OCR_IBEAM (text editing) and OCR_HAND (links) in Replace Mode
    private static readonly uint[] ReplacedCursorIds =
    [
        Win32Interop.OCR_NORMAL,
        Win32Interop.OCR_APPSTARTING
    ];

    private readonly object _sync = new();
    private string _sessionId = "";
    private string _applied = "default";   // "default" | "dot" | a toy id
    private Process? _watchdogProcess;
    private bool _disposed;

    public bool IsReplaceModeActive
    {
        get
        {
            lock (_sync)
                return _applied == "dot";
        }
    }

    public bool IsCustomCursorActive
    {
        get
        {
            lock (_sync)
                return _applied != "default";
        }
    }

    public static string LockFilePath
    {
        get
        {
            string localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA")
                ?? Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE") ?? AppContext.BaseDirectory, "AppData", "Local");
            string dir = Path.Combine(localAppData, "MyCursorPet");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "replace-active.lock");
        }
    }

    /// <summary>
    /// On startup, detects if a previous session crashed while Replace Mode was active
    /// and immediately restores system cursors.
    /// </summary>
    public static bool RestoreIfStaleLockOnStartup()
    {
        try
        {
            string lockPath = LockFilePath;
            if (!File.Exists(lockPath))
                return false;

            var payload = TryReadLock(lockPath);
            if (payload is not null && IsProcessAlive(payload.Pid))
                return false; // Active live session owns this lock

            ForceSystemCursorRestore();
            TryDeleteFile(lockPath);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Pointer pictures from PawCursor (MIT, © 2026 miniongk), plus optional user-imported custom cursor.</summary>
    public static readonly string[] Pointers = ["default", "laser", "fish", "yarn", "feather", "mouse", "custom"];

    public bool EnableReplaceMode() => Apply(replace: true, "default");

    /// <summary>
    /// Show the pointer the settings ask for: the small dot in replace mode, a toy or custom cursor beside the pet,
    /// or the user's own. Session lock and watchdog guard every change of a system cursor.
    /// </summary>
    public bool Apply(bool replace, string pointer, string? customPointerPath = null)
    {
        string wantedKey = replace
            ? "dot"
            : string.Equals(pointer, "custom", StringComparison.OrdinalIgnoreCase)
                ? $"custom:{customPointerPath ?? ""}"
                : pointer;

        lock (_sync)
        {
            if (_disposed) return false;
            if (string.Equals(wantedKey, _applied, StringComparison.Ordinal)) return true;

            RestoreSystemCursors(force: false);
            if (wantedKey == "default") return true;

            IntPtr baseCursor = IntPtr.Zero;
            try
            {
                baseCursor = replace
                    ? CreatePrecisionDotCursor()
                    : string.Equals(pointer, "custom", StringComparison.OrdinalIgnoreCase)
                        ? CreateCustomCursor(customPointerPath)
                        : CreateToyCursor(pointer);
                if (baseCursor == IntPtr.Zero)
                    return false;

                // Fresh session ID per activation prevents stale/duplicate watchdogs on rapid toggles
                _sessionId = Guid.NewGuid().ToString("N");

                // Layer (c): Write session lock & start watchdog BEFORE replacing OS cursors
                WriteLockFile(Environment.ProcessId, _sessionId);
                SpawnWatchdog(Environment.ProcessId, _sessionId);

                bool anyApplied = false;
                // A toy or custom cursor replaces only the arrow: text and link pointers still say what they are.
                foreach (uint id in replace ? ReplacedCursorIds : [Win32Interop.OCR_NORMAL])
                {
                    IntPtr copy = Win32Interop.CopyIcon(baseCursor);
                    // SetSystemCursor destroys the handle passed to it on success
                    if (copy != IntPtr.Zero)
                    {
                        if (Win32Interop.SetSystemCursor(copy, id))
                            anyApplied = true;
                        else
                            Win32Interop.DestroyIcon(copy);
                    }
                }

                if (!anyApplied)
                {
                    RemoveOwnLockFile();
                    _sessionId = "";
                    return false;
                }

                _applied = wantedKey;
                return true;
            }
            catch
            {
                ForceSystemCursorRestore();
                RemoveOwnLockFile();
                _sessionId = "";
                _applied = "default";
                return false;
            }
            finally
            {
                if (baseCursor != IntPtr.Zero)
                    Win32Interop.DestroyIcon(baseCursor);
            }
        }
    }

    public void RestoreSystemCursors(bool force = false)
    {
        lock (_sync)
        {
            if (_applied == "default" && !force)
                return;

            ForceSystemCursorRestore();
            _applied = "default";
            RemoveOwnLockFile();
            _sessionId = "";
            _watchdogProcess?.Dispose();
            _watchdogProcess = null;
        }
    }

    public static bool ForceSystemCursorRestore()
    {
        return Win32Interop.SystemParametersInfoW(Win32Interop.SPI_SETCURSORS, 0, IntPtr.Zero, 0);
    }

    /// <summary>
    /// Entry point for `--restore-cursor` CLI flag.
    /// </summary>
    public static int RunCliRestore()
    {
        bool ok = ForceSystemCursorRestore();
        TryDeleteFile(LockFilePath);
        Console.WriteLine($"[MyCursorPet --restore-cursor] SPI_SETCURSORS={(ok ? "OK" : "FAILED")}, lock cleared.");
        return ok ? 0 : 1;
    }

    /// <summary>
    /// Entry point for lightweight `--watchdog &lt;parentPid&gt; [sessionId]` process.
    /// Sleeps quietly until parent exits or lock file is cleanly removed.
    /// If parent terminates abnormally (e.g. taskkill /F) while lock persists, immediately restores system cursors!
    /// </summary>
    public static int RunWatchdog(int parentPid, string? expectedSessionId)
    {
        string lockPath = LockFilePath;

        while (true)
        {
            if (!File.Exists(lockPath))
            {
                // Parent cleanly switched back to Companion Mode or exited gracefully
                return 0;
            }

            var lockData = TryReadLock(lockPath);
            if (lockData is not null)
            {
                if (lockData.Pid != parentPid)
                    return 0; // Another instance superseded this lock
                if (!string.IsNullOrEmpty(expectedSessionId) &&
                    !string.Equals(lockData.SessionId, expectedSessionId, StringComparison.Ordinal))
                    return 0;
            }

            if (!IsProcessAlive(parentPid))
            {
                // Parent terminated while Replace Mode was still active! Restore immediately.
                bool restored = ForceSystemCursorRestore();
                TryDeleteFile(lockPath);
                Console.WriteLine($"[MyCursorPet --watchdog] Parent PID {parentPid} exited unexpectedly; restored OS cursors (SPI_SETCURSORS={restored}) and removed lock.");
                return restored ? 0 : 1;
            }

            Thread.Sleep(200);
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
        }
        RestoreSystemCursors(force: false);
    }

    private void WriteLockFile(int pid, string sessionId)
    {
        string lockPath = LockFilePath;
        var payload = new CursorLockPayload(pid, sessionId, DateTime.UtcNow.ToString("O"));
        string json = SkinJsonParser.WriteLock(payload);
        string tmp = lockPath + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, lockPath, overwrite: true);
    }

    private void RemoveOwnLockFile()
    {
        try
        {
            string lockPath = LockFilePath;
            if (!File.Exists(lockPath)) return;
            var payload = TryReadLock(lockPath);
            if (payload is null || (payload.Pid == Environment.ProcessId && payload.SessionId == _sessionId))
            {
                TryDeleteFile(lockPath);
            }
        }
        catch
        {
            // Ignore IO race during shutdown
        }
    }

    private void SpawnWatchdog(int parentPid, string sessionId)
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                return;

            string arguments;
            string hostName = Path.GetFileNameWithoutExtension(exePath);
            if (string.Equals(hostName, "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                string[] cmdArgs = Environment.GetCommandLineArgs();
                string? entryDll = cmdArgs.Length > 0 ? cmdArgs[0] : null;
                if (string.IsNullOrWhiteSpace(entryDll) || !File.Exists(entryDll))
                    return;
                arguments = $"\"{entryDll}\" --watchdog {parentPid} {sessionId}";
            }
            else
            {
                arguments = $"--watchdog {parentPid} {sessionId}";
            }

            _watchdogProcess?.Dispose();
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = arguments,
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            _watchdogProcess = Process.Start(psi);
        }
        catch
        {
            // Watchdog spawn failure does not block layers (a) and (b)
        }
    }

    /// <summary>
    /// Creates a crisp, subtle 32x32 ARGB precision dot cursor (hotspot 3,3) for Replace Mode
    /// using pure Win32 DIBSection + GDI+ Flat API (zero System.Drawing dependency).
    /// </summary>
    private static IntPtr CreatePrecisionDotCursor() => CreateCursor(32, 3, 3, gp =>
    {
        if (GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(220, 255, 255, 255), out IntPtr outerBrush) == 0)
        {
            GdiPlusFlat.GdipFillEllipse(gp, outerBrush, 0.5f, 0.5f, 6f, 6f);
            GdiPlusFlat.GdipDeleteBrush(outerBrush);
        }
        if (GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(235, 34, 40, 52), out IntPtr innerBrush) == 0)
        {
            GdiPlusFlat.GdipFillEllipse(gp, innerBrush, 1.8f, 1.8f, 3.4f, 3.4f);
            GdiPlusFlat.GdipDeleteBrush(innerBrush);
        }
    });

    private static IntPtr CreateToyCursor(string id)
    {
        int system = Win32Interop.GetSystemMetrics(Win32Interop.SM_CXCURSOR);
        int size = system <= 32 ? 32 : system <= 48 ? 48 : 64;
        var (image, hotX, hotY) = TryLoadToyPointerImage(id, size);
        if (image is null) return IntPtr.Zero;
        using (image)
            return CreateCursor(size, hotX, hotY, gp => GdiPlusFlat.GdipDrawImageRect(gp, image.NativeBitmap, 0, 0, size, size));
    }

    /// <summary>Side-effect-free test helper: verifies a real Win32 HCURSOR can be created and destroyed for a toy pointer.</summary>
    internal static bool CanCreateToyCursorHandle(string id)
    {
        IntPtr h = CreateToyCursor(id);
        if (h == IntPtr.Zero) return false;
        Win32Interop.DestroyIcon(h);
        return true;
    }

    /// <summary>
    /// Loads a built-in toy pointer PNG (`fish`, `laser`, `yarn`, `feather`, `mouse`) directly from
    /// embedded assembly resources (zero loose `pointers/` folder required), falling back to disk if overridden.
    /// </summary>
    internal static (PArgbImage? Image, int HotX, int HotY) TryLoadToyPointerImage(string id, int size)
    {
        // 1. Optional disk override next to executable
        string pointersDir = Path.Combine(AppContext.BaseDirectory, "pointers");
        if (Directory.Exists(pointersDir))
        {
            string[] files = Directory.GetFiles(pointersDir, $"{id}_{size}_*.png");
            if (files.Length > 0 && TryParsePointerHotspot(Path.GetFileNameWithoutExtension(files[0]), out int hx, out int hy))
            {
                try
                {
                    var (img, _) = StreamingPngLoader.LoadPremultiplied(files[0], 128L * 128L);
                    return (img, hx, hy);
                }
                catch { }
            }
        }

        // 2. Embedded assembly resource (always available in single-file & dev builds)
        var asm = typeof(CursorManager).Assembly;
        string prefix = $"MyCursorPet.Pointers.{id}_{size}_";
        foreach (string resName in asm.GetManifestResourceNames())
        {
            if (!resName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                !resName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                continue;

            string stem = resName["MyCursorPet.Pointers.".Length..^4];
            if (!TryParsePointerHotspot(stem, out int hx, out int hy))
                continue;

            using var stream = asm.GetManifestResourceStream(resName);
            if (stream is null) continue;
            try
            {
                var (img, _) = StreamingPngLoader.LoadPremultiplied(stream, 128L * 128L);
                return (img, hx, hy);
            }
            catch { }
        }

        return (null, 0, 0);
    }

    private static bool TryParsePointerHotspot(string fileStem, out int hotX, out int hotY)
    {
        hotX = 0;
        hotY = 0;
        string[] parts = fileStem.Split('_');
        return parts.Length >= 4 && int.TryParse(parts[2], out hotX) && int.TryParse(parts[3], out hotY);
    }

    /// <summary>
    /// Creates a system cursor from a user-selected `.cur`, `.ico`, or `.png` file.
    /// Ported from PawCursor (MIT, © 2026 miniongk) using pure Win32 LoadImageW + GDI+ Flat API.
    /// </summary>
    private static IntPtr CreateCustomCursor(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return IntPtr.Zero;

        int size = Math.Clamp(Win32Interop.GetSystemMetrics(Win32Interop.SM_CXCURSOR), 32, 96);
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".cur")
        {
            IntPtr nativeCur = Win32Interop.LoadImageW(IntPtr.Zero, path, Win32Interop.IMAGE_CURSOR, size, size, Win32Interop.LR_LOADFROMFILE);
            if (nativeCur != IntPtr.Zero)
                return nativeCur;
        }

        var (fitted, hotX, hotY) = LoadCustomCursorBitmap(path, size);
        if (fitted is null)
            return IntPtr.Zero;

        using (fitted)
            return CreateCursor(size, hotX, hotY, gp => GdiPlusFlat.GdipDrawImageRect(gp, fitted.NativeBitmap, 0, 0, size, size));
    }

    /// <summary>
    /// Loads a `.cur`, `.ico`, or `.png` into a square premultiplied `PArgbImage` (with 4% pad)
    /// and auto-detects its top-leftmost visible hotspot (MIT port from PawCursor `CursorToys`).
    /// </summary>
    internal static (PArgbImage? Image, int HotX, int HotY) LoadCustomCursorBitmap(string path, int size)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || size <= 0)
            return (null, 0, 0);

        PArgbImage? src = null;
        try
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".png")
            {
                (src, _) = StreamingPngLoader.LoadPremultiplied(path, 256L * 256L);
            }
            else if (ext is ".ico" or ".cur")
            {
                src = LoadIconOrCurToImage(path, size);
            }
            else
            {
                (src, _) = StreamingPngLoader.LoadPremultiplied(path, 256L * 256L);
            }

            if (src is null || src.Width <= 0 || src.Height <= 0)
                return (null, 0, 0);

            byte[] dstPixels = new byte[size * size * 4];
            var fitted = new PArgbImage(size, size, dstPixels);
            if (GdiPlusFlat.GdipGetImageGraphicsContext(fitted.NativeBitmap, out IntPtr gp) == 0 && gp != IntPtr.Zero)
            {
                try
                {
                    GdiPlusFlat.GdipSetCompositingMode(gp, GdiPlusFlat.CompositingModeSourceCopy);
                    GdiPlusFlat.GdipGraphicsClear(gp, 0);
                    GdiPlusFlat.GdipSetCompositingMode(gp, GdiPlusFlat.CompositingModeSourceOver);
                    GdiPlusFlat.GdipSetSmoothingMode(gp, GdiPlusFlat.SmoothingModeAntiAlias);
                    GdiPlusFlat.GdipSetInterpolationMode(gp, GdiPlusFlat.InterpolationModeHighQualityBicubic);
                    GdiPlusFlat.GdipSetPixelOffsetMode(gp, GdiPlusFlat.PixelOffsetModeHighQuality);

                    float pad = size * 0.04f;
                    float avail = size - pad * 2f;
                    float scale = Math.Min(avail / Math.Max(1, src.Width), avail / Math.Max(1, src.Height));
                    float dw = src.Width * scale;
                    float dh = src.Height * scale;
                    GdiPlusFlat.GdipDrawImageRect(gp, src.NativeBitmap, (size - dw) * 0.5f, (size - dh) * 0.5f, dw, dh);
                    GdiPlusFlat.GdipFlush(gp, GdiPlusFlat.FlushIntentionSync);
                }
                finally
                {
                    GdiPlusFlat.GdipDeleteGraphics(gp);
                }
            }

            var (hx, hy) = DetectHotspot(dstPixels, size, size);
            return (fitted, hx, hy);
        }
        catch
        {
            return (null, 0, 0);
        }
        finally
        {
            src?.Dispose();
        }
    }

    private static PArgbImage? LoadIconOrCurToImage(string path, int size)
    {
        GdiPlusFlat.EnsureInitialized();
        // GDI+ decodes standard .ico cleanly; fall back to LoadImageW -> GDI DIB draw if needed
        if (GdiPlusFlat.GdipCreateBitmapFromFile(path, out IntPtr rawBmp) == 0 && rawBmp != IntPtr.Zero)
        {
            try
            {
                GdiPlusFlat.GdipGetImageWidth(rawBmp, out uint w);
                GdiPlusFlat.GdipGetImageHeight(rawBmp, out uint h);
                int dstW = Math.Clamp((int)w, 1, 256);
                int dstH = Math.Clamp((int)h, 1, 256);
                var img = new PArgbImage(dstW, dstH, new byte[dstW * dstH * 4]);
                if (GdiPlusFlat.GdipGetImageGraphicsContext(img.NativeBitmap, out IntPtr gp) == 0 && gp != IntPtr.Zero)
                {
                    try
                    {
                        GdiPlusFlat.GdipSetCompositingMode(gp, GdiPlusFlat.CompositingModeSourceCopy);
                        GdiPlusFlat.GdipDrawImageRect(gp, rawBmp, 0, 0, dstW, dstH);
                        GdiPlusFlat.GdipFlush(gp, GdiPlusFlat.FlushIntentionSync);
                    }
                    finally { GdiPlusFlat.GdipDeleteGraphics(gp); }
                }
                return img;
            }
            finally { GdiPlusFlat.GdipDisposeImage(rawBmp); }
        }
        return null;
    }

    /// <summary>Finds the top-leftmost visible pixel (alpha &gt; 140, minimizing x+y) as cursor hotspot (MIT port from PawCursor).</summary>
    internal static (int HotX, int HotY) DetectHotspot(byte[] bgraPixels, int width, int height)
    {
        int bestDist = int.MaxValue;
        int bx = 2, by = 2;
        for (int y = 0; y < height; y++)
        {
            int rowOff = y * width * 4;
            for (int x = 0; x < width; x++)
            {
                if (bgraPixels[rowOff + x * 4 + 3] > 140)
                {
                    int d = x + y;
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bx = x;
                        by = y;
                    }
                }
            }
        }
        if (bestDist == int.MaxValue)
            return (width / 2, height / 2);
        return (Math.Clamp(bx, 0, Math.Max(0, width - 1)), Math.Clamp(by, 0, Math.Max(0, height - 1)));
    }

    private static IntPtr CreateCursor(int size, int hotX, int hotY, Action<IntPtr> draw)
    {
        GdiPlusFlat.EnsureInitialized();

        IntPtr screenDc = Win32Interop.GetDC(IntPtr.Zero);
        IntPtr hColor = IntPtr.Zero;
        IntPtr hMask = IntPtr.Zero;
        IntPtr gpBmp = IntPtr.Zero;
        IntPtr gp = IntPtr.Zero;

        try
        {
            var bmi = new Win32Interop.BITMAPINFO
            {
                bmiHeader = new Win32Interop.BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<Win32Interop.BITMAPINFOHEADER>(),
                    biWidth = size,
                    biHeight = -size,
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = Win32Interop.BI_RGB
                }
            };

            hColor = Win32Interop.CreateDIBSection(screenDc, ref bmi, Win32Interop.DIB_RGB_COLORS, out IntPtr bits, IntPtr.Zero, 0);
            if (hColor == IntPtr.Zero || bits == IntPtr.Zero)
                return IntPtr.Zero;

            if (GdiPlusFlat.GdipCreateBitmapFromScan0(size, size, size * 4, GdiPlusFlat.PixelFormat32bppPARGB, bits, out gpBmp) == 0 &&
                GdiPlusFlat.GdipGetImageGraphicsContext(gpBmp, out gp) == 0)
            {
                GdiPlusFlat.GdipGraphicsClear(gp, 0);
                GdiPlusFlat.GdipSetSmoothingMode(gp, GdiPlusFlat.SmoothingModeAntiAlias);

                draw(gp);
                GdiPlusFlat.GdipFlush(gp, GdiPlusFlat.FlushIntentionSync);
            }

            hMask = Win32Interop.CreateBitmap(size, size, 1, 1, IntPtr.Zero);
            var info = new Win32Interop.ICONINFO
            {
                fIcon = false,
                xHotspot = hotX,
                yHotspot = hotY,
                hbmMask = hMask,
                hbmColor = hColor
            };
            return Win32Interop.CreateIconIndirect(ref info);
        }
        finally
        {
            if (gp != IntPtr.Zero) GdiPlusFlat.GdipDeleteGraphics(gp);
            if (gpBmp != IntPtr.Zero) GdiPlusFlat.GdipDisposeImage(gpBmp);
            if (hColor != IntPtr.Zero) Win32Interop.DeleteObject(hColor);
            if (hMask != IntPtr.Zero) Win32Interop.DeleteObject(hMask);
            if (screenDc != IntPtr.Zero) Win32Interop.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private static CursorLockPayload? TryReadLock(string path)
    {
        try
        {
            return SkinJsonParser.ParseLock(File.ReadAllText(path));
        }
        catch
        {
            return null;
        }
    }

    private static bool IsProcessAlive(int pid)
    {
        if (pid <= 0) return false;
        try
        {
            using var proc = Process.GetProcessById(pid);
            using var self = Process.GetCurrentProcess();
            return !proc.HasExited && proc.ProcessName == self.ProcessName;   // a recycled PID is not our session
        }
        catch
        {
            return false;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            // The watchdog opens this file every 200 ms, so a delete can collide with a read.
            for (int attempt = 0; attempt < 5 && File.Exists(path); attempt++)
            {
                try { File.Delete(path); }
                catch (IOException) { Thread.Sleep(20); }
            }
        }
        catch
        {
            // Ignore transient lock
        }
    }
}
