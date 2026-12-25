using System.Diagnostics;
using System.Reflection;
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
    private static readonly uint[] ReplacedCursorIds =
    [
        Win32Interop.OCR_NORMAL,
        Win32Interop.OCR_IBEAM,
        Win32Interop.OCR_HAND,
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

    /// <summary>Pointer pictures from PawCursor (MIT), stored as pointers/{id}_{size}_{hotX}_{hotY}.png.</summary>
    public static readonly string[] Pointers = ["default", "laser", "fish", "yarn", "feather", "mouse"];

    public bool EnableReplaceMode() => Apply(replace: true, "default");

    /// <summary>
    /// Show the pointer the settings ask for: the small dot in replace mode, a toy beside the pet,
    /// or the user's own. Session lock and watchdog guard every change of a system cursor.
    /// </summary>
    public bool Apply(bool replace, string pointer)
    {
        string wanted = replace ? "dot" : pointer;
        lock (_sync)
        {
            if (_disposed) return false;
            RestoreSystemCursors(force: false);
            if (wanted == "default") return true;

            try
            {
                // Fresh session ID per activation prevents stale/duplicate watchdogs on rapid toggles
                _sessionId = Guid.NewGuid().ToString("N");

                // Layer (c): Write session lock & start watchdog BEFORE replacing cursors
                WriteLockFile(Environment.ProcessId, _sessionId);
                SpawnWatchdog(Environment.ProcessId, _sessionId);

                IntPtr baseCursor = replace ? CreatePrecisionDotCursor() : CreateToyCursor(wanted);
                if (baseCursor == IntPtr.Zero)
                {
                    RemoveOwnLockFile();
                    return false;
                }

                try
                {
                    // A toy replaces only the arrow: text and link pointers still have to say what they are.
                    foreach (uint id in replace ? ReplacedCursorIds : [Win32Interop.OCR_NORMAL])
                    {
                        IntPtr copy = Win32Interop.CopyIcon(baseCursor);
                        // SetSystemCursor destroys the handle passed to it
                        if (copy != IntPtr.Zero && !Win32Interop.SetSystemCursor(copy, id))
                            Win32Interop.DestroyIcon(copy);
                    }
                }
                finally
                {
                    Win32Interop.DestroyIcon(baseCursor);
                }

                _applied = wanted;
                return true;
            }
            catch
            {
                ForceSystemCursorRestore();
                RemoveOwnLockFile();
                _applied = "default";
                return false;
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
                string? entryDll = Assembly.GetEntryAssembly()?.Location;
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
        int system = Win32Interop.GetSystemMetrics(13);   // SM_CXCURSOR
        int size = system <= 32 ? 32 : system <= 48 ? 48 : 64;
        string[] files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "pointers"), $"{id}_{size}_*.png");
        if (files.Length == 0) return IntPtr.Zero;
        string[] parts = Path.GetFileNameWithoutExtension(files[0]).Split('_');
        var (image, _) = StreamingPngLoader.LoadPremultiplied(files[0], 128L * 128L);
        using (image)
            return CreateCursor(size, int.Parse(parts[2]), int.Parse(parts[3]), gp => GdiPlusFlat.GdipDrawImageRect(gp, image.NativeBitmap, 0, 0, size, size));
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
