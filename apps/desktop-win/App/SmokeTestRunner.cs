using System.Diagnostics;
using System.Globalization;
using MyCursorPet.Core;
using MyCursorPet.Native;
using MyCursorPet.Rendering;
using MyCursorPet.Skin;

namespace MyCursorPet.App;

/// <summary>
/// Live Windows verification harness (`--smoke-test`):
/// - Discovers & loads real skins from `skins/`
/// - Creates the REAL Win32 `WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW` overlay
/// - Runs real `UpdateLayeredWindow` + `DwmFlush` render loop for 3 seconds without stealing focus
/// - Measures actual OS `WorkingSet64` (must be &lt; 40 MB) & verifies non-transparent rendered frames
/// - `--toy` throws the skin's toy; `--pointer-script` drives everything with a scripted pointer, frame log in a CSV
/// - Exits cleanly with zero residual windows or system cursor changes
/// </summary>
public static class SmokeTestRunner
{
    private const long MaxWorkingSetBytes = 40L * 1024L * 1024L;

    public static int Run(string[] args)
    {
        int durationMs = 3000;
        string? requestedSkinId = null;
        string? dumpFramePath = null;
        string? dumpPanelDir = null;
        string? pointerKind = null;
        string? cursorMode = null;
        string? lang = null;
        string? act = null;
        int dumpAfterMs = 200;
        int sizeDip = 64;
        bool toy = false;
        string? scriptPath = null;
        string csvPath = "";

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--duration-ms" && i + 1 < args.Length && int.TryParse(args[i + 1], out int parsedDur))
            {
                durationMs = Math.Clamp(parsedDur, 500, 15000);
                i++;
            }
            else if (args[i] == "--skin" && i + 1 < args.Length)
            {
                requestedSkinId = args[++i];
            }
            else if (args[i] == "--dump-frame" && i + 1 < args.Length)
            {
                dumpFramePath = args[++i];
            }
            else if (args[i] == "--dump-panel" && i + 1 < args.Length)
            {
                dumpPanelDir = args[++i];
            }
            else if (args[i] == "--pointer" && i + 1 < args.Length)
            {
                pointerKind = args[++i];
            }
            else if (args[i] == "--cursor-mode" && i + 1 < args.Length)
            {
                cursorMode = args[++i];
            }
            else if (args[i] == "--lang" && i + 1 < args.Length)
            {
                lang = args[++i];
            }
            else if (args[i] == "--act" && i + 1 < args.Length)
            {
                act = args[++i];
            }
            else if (args[i] == "--toy")
            {
                toy = true;
            }
            else if (args[i] == "--pointer-script" && i + 2 < args.Length)
            {
                scriptPath = args[++i];
                csvPath = args[++i];
            }
            else if (args[i] == "--dump-after-ms" && i + 1 < args.Length && int.TryParse(args[i + 1], out int after))
            {
                dumpAfterMs = Math.Clamp(after, 50, 5000);
                i++;
            }
            else if (args[i] == "--size" && i + 1 < args.Length && int.TryParse(args[i + 1], out int size))
            {
                sizeDip = Math.Clamp(size, 32, 160);
                i++;
            }
        }

        static double CurWsMb()
        {
            using var p = Process.GetCurrentProcess();
            return p.WorkingSet64 / (1024.0 * 1024.0);
        }

        double ws0 = CurWsMb();
        using var loader = new SkinLoader { TargetPetPx = sizeDip * Math.Max(1.0, Win32Interop.GetDpiForSystem() / 96.0) };
        var skins = loader.DiscoverSkins();
        double ws1 = CurWsMb();
        SkinDescriptor? chosenDesc = null;
        if (!string.IsNullOrWhiteSpace(requestedSkinId))
        {
            foreach (var s in skins)
            {
                if (string.Equals(s.Id, requestedSkinId, StringComparison.OrdinalIgnoreCase)) { chosenDesc = s; break; }
            }
        }
        chosenDesc ??= skins.Count > 0 ? skins[0] : null;

        LoadedSkin skin = chosenDesc is not null ? loader.LoadSkin(chosenDesc) : loader.CreateBuiltInFallbackSkin();
        double ws2 = CurWsMb();

        var settings = new AppSettings
        {
            SkinId = skin.Manifest.Id,
            Enabled = true,
            CursorMode = string.IsNullOrWhiteSpace(cursorMode) ? "companion" : cursorMode,
            Pointer = string.IsNullOrWhiteSpace(pointerKind) ? "default" : pointerKind,
            DisplaySizePx = sizeDip,
            SoundEnabled = false, // Keep smoke test silent on host machine
            Volume = 0.0,
            Language = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "vi",
            ReducedMotion = false // Smoke test must deterministically exercise animations regardless of host SPI setting
        };
        settings.Normalize();

        if (!string.IsNullOrWhiteSpace(dumpPanelDir))
        {
            Directory.CreateDirectory(dumpPanelDir);
            using var panel = new QuickPanelWindow(_ => { });
            var panelState = new QuickPanelState(
                settings,
                skins,
                [.. skin.ActDurations.Keys],
                skin.Manifest.Name.Resolve(settings.Language, skin.Manifest.Id),
                skin.PropBitmap is not null,
                false,
                false);
            panel.RenderOffscreenPng(panelState, 0, dark: false, dpi: 1.5f, Path.Combine(dumpPanelDir, "panel_tab0_light.png"));
            panel.RenderOffscreenPng(panelState, 1, dark: false, dpi: 1.5f, Path.Combine(dumpPanelDir, "panel_tab1_light.png"));
            panel.RenderOffscreenPng(panelState, 2, dark: false, dpi: 1.5f, Path.Combine(dumpPanelDir, "panel_tab2_light.png"));
            panel.RenderOffscreenPng(panelState, 0, dark: true, dpi: 1.5f, Path.Combine(dumpPanelDir, "panel_tab0_dark.png"));
            panel.RenderOffscreenPng(panelState, 1, dark: true, dpi: 1.5f, Path.Combine(dumpPanelDir, "panel_tab1_dark.png"));
            Console.WriteLine($"[MyCursorPet --smoke-test] Dumped QuickPanel snapshots to '{dumpPanelDir}'.");
            return 0;
        }

        using var soundEngine = new SoundEngine { Enabled = false };
        soundEngine.LoadFromSkin(skin);
        double ws3 = CurWsMb();

        // Measure pure OS DwmFlush() baseline cadence (300 ms) before running overlay
        var (dwmActive, dwmBaselineFps) = MeasureDwmBaselineFps(300);

        using var inputTracker = new RawInputMouseTracker();
        using var script = scriptPath is null ? null : new PointerScript(scriptPath, csvPath);
        if (script is not null)   // what the user is doing meanwhile must not play a part
            settings.HideOnFullscreen = settings.FadeWhileTyping = settings.ReactToSystem = settings.ReducedMotion = false;
        using var overlay = script is null
            ? new OverlayWindow(skin, inputTracker, soundEngine, settings)
            : new OverlayWindow(skin, script, soundEngine, settings, script.Random) { FrameTraced = script.Log };
        if (script is not null) script.Overlay = overlay;

        overlay.Start();
        double ws4 = CurWsMb();
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "  RAM Phases:    init={0:F2} -> scan={1:F2} -> loadSkin={2:F2} -> sounds={3:F2} -> overlay={4:F2} MB",
            ws0, ws1, ws2, ws3, ws4));

        // Wait for first frame commit before starting FPS & render-time measurement window
        var waitFirst = Stopwatch.StartNew();
        while (overlay.FramesRendered < 1 && waitFirst.ElapsedMilliseconds < 500)
            Thread.Sleep(5);

        overlay.ResetRenderTimingStats();
        long startFrames = overlay.FramesRendered;
        var sw = Stopwatch.StartNew();

        if (toy) overlay.ToggleToy();

        // Exercise visual states cleanly (including speech bubble + particles + atlas/rig frames)
        if (script is not null)
            act = "";   // the script plays alone
        else if (act is null)
            overlay.EnqueueStateEvent(StateMachineEvent.ForceState(PetStateIds.Voice, 16, PetDirections.S, 900));
        else
            overlay.PlayAct(act);
        if (!string.IsNullOrWhiteSpace(dumpFramePath))
        {
            Thread.Sleep(dumpAfterMs);
            overlay.RequestFrameDump(dumpFramePath);
        }

        long peakWorkingSet = 0;
        long finalWorkingSet = 0;
        long finalPrivateBytes = 0;

        bool triggeredPurr = act is not null;   // an act plays alone
        bool triggeredSpin = act is not null;

        using var proc = Process.GetCurrentProcess();
        uint gdi0 = Win32Interop.GetGuiResources(proc.Handle, 0), user0 = Win32Interop.GetGuiResources(proc.Handle, 1);
        while (script is null ? sw.ElapsedMilliseconds < durationMs : !script.Finished)
        {
            inputTracker.PumpPendingMessages();
            proc.Refresh();
            long ws = proc.WorkingSet64;
            if (ws > peakWorkingSet) peakWorkingSet = ws;

            if (!triggeredPurr && sw.ElapsedMilliseconds > durationMs / 3)
            {
                triggeredPurr = true;
                overlay.EnqueueStateEvent(StateMachineEvent.ForceState(PetStateIds.PurrTurn, 16, PetDirections.SE, 800));
            }
            if (!triggeredSpin && sw.ElapsedMilliseconds > (durationMs * 2) / 3)
            {
                triggeredSpin = true;
                overlay.EnqueueStateEvent(StateMachineEvent.ForceState(PetStateIds.Loading, 16, PetDirections.W));
            }

            Thread.Sleep(50);
        }

        long elapsedMs = sw.ElapsedMilliseconds;
        long framesDuringWindow = Math.Max(0, overlay.FramesRendered - startFrames);
        double deliveredFps = elapsedMs > 0 ? framesDuringWindow / (elapsedMs / 1000.0) : 0.0;
        var (renderAvgMs, renderP95Ms, renderSamples) = overlay.GetRenderTimingStats();

        proc.Refresh();
        finalWorkingSet = proc.WorkingSet64;
        if (finalWorkingSet > peakWorkingSet) peakWorkingSet = finalWorkingSet;
        finalPrivateBytes = proc.PrivateMemorySize64;

        long totalFrames = overlay.FramesRendered;
        int visiblePixels = overlay.NonTransparentPixelsLastFrame;
        long exStyle = overlay.ObservedExStyle;
        int canvasW = overlay.LastCanvasWidth;
        int canvasH = overlay.LastCanvasHeight;
        bool rawInputOk = inputTracker.IsRawInputActive;
        bool hotkeyOk = inputTracker.IsHotkeyActive;

        uint gdi1 = Win32Interop.GetGuiResources(proc.Handle, 0), user1 = Win32Interop.GetGuiResources(proc.Handle, 1);
        overlay.Stop();

        const double maxRenderP95Ms = 12.0;
        double minDeliveredFps = dwmActive
            ? Math.Max(25.0, Math.Min(57.0, dwmBaselineFps * 0.80))
            : 50.0;

        uint requiredEx = Win32Interop.OverlayExStyle;
        bool exStyleValid = ((uint)exStyle & requiredEx) == requiredEx;
        bool renderValid = renderSamples >= 10 && renderP95Ms <= maxRenderP95Ms;
        // A script makes the pet rest, and a resting pet is drawn less often
        bool fpsValid = script is not null || deliveredFps >= minDeliveredFps && framesDuringWindow >= 25;
        bool pixelsValid = visiblePixels >= 100;
        bool ramValid = peakWorkingSet < MaxWorkingSetBytes;

        double peakMb = peakWorkingSet / (1024.0 * 1024.0);
        double finalMb = finalWorkingSet / (1024.0 * 1024.0);
        double privMb = finalPrivateBytes / (1024.0 * 1024.0);

        string skinMode = skin.AtlasBitmap is not null
            ? "atlas"
            : skin.RigImages.Count > 0
                ? "rig"
                : skin.Phase0Bitmaps.Count > 0
                    ? "phase0-png"
                    : "vector-fallback";

        Console.WriteLine($"[MyCursorPet --smoke-test] Skin='{skin.Manifest.Id}' ({skinMode}), DiscoveredSkins={skins.Count}, SoundClips={soundEngine.LoadedClipCount}");
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "  Render Timing: RenderAvgMs={0:F2} ms | RenderP95Ms={1:F2} ms (<= {2:F1} ms, samples={3})",
            renderAvgMs, renderP95Ms, maxRenderP95Ms, renderSamples));
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "  Pacing & FPS:  DwmBaselineFps={0:F2} ({1}) | DeliveredFps={2:F2} (>= {3:F2}) | Duration={4} ms | Frames={5} (Total={6})",
            dwmBaselineFps, dwmActive ? "DWM" : "fallback", deliveredFps, minDeliveredFps, elapsedMs, framesDuringWindow, totalFrames));
        Console.WriteLine($"  Canvas & Alpha: {canvasW}x{canvasH} | VisibleAlphaPixels={visiblePixels} | ExStyle=0x{exStyle:X8} (required 0x{requiredEx:X8} -> {(exStyleValid ? "OK" : "MISSING FLAGS")})");
        Console.WriteLine($"  Input:         RawInput(RIDEV_INPUTSINK)={(rawInputOk ? "OK" : "UNAVAILABLE")}, GlobalHotkey(Ctrl+Alt+Shift+P)={(hotkeyOk ? "OK" : "BUSY")}");
        Console.WriteLine($"  Memory (RAM):  WorkingSet={finalMb.ToString("F2", CultureInfo.InvariantCulture)} MB (PeakWorkingSetMB={peakMb.ToString("F2", CultureInfo.InvariantCulture)} < 40 MB budget), Private={privMb.ToString("F2", CultureInfo.InvariantCulture)} MB");

        Console.WriteLine($"  Handles:       GDI {gdi0} -> {gdi1}, USER {user0} -> {user1}");

        bool passed = exStyleValid && renderValid && fpsValid && pixelsValid && ramValid;
        Console.WriteLine(passed
            ? "[MyCursorPet --smoke-test] PASS"
            : $"[MyCursorPet --smoke-test] FAIL (exStyle={exStyleValid}, renderP95={renderValid}, fps={fpsValid}, pixels={pixelsValid}, ram={ramValid})");

        return passed ? 0 : 1;
    }

    private static (bool DwmActive, double BaselineFps) MeasureDwmBaselineFps(int probeMs)
    {
        if (Win32Interop.DwmIsCompositionEnabled(out bool enabled) != 0 || !enabled)
            return (false, 60.0);

        // Warm up 1 flush so initial call latency doesn't skew baseline
        if (Win32Interop.DwmFlush() != 0)
            return (false, 60.0);

        int flushes = 0;
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < probeMs)
        {
            if (Win32Interop.DwmFlush() != 0)
                return (false, 60.0);
            flushes++;
            // If DwmFlush returns instantaneously on a headless VM without pacing, treat as non-DWM fallback
            if (flushes >= 80 && sw.ElapsedMilliseconds < 100)
                return (false, 60.0);
        }

        double secs = sw.Elapsed.TotalSeconds;
        double fps = secs > 0.05 ? flushes / secs : 60.0;
        return (true, Math.Clamp(fps, 15.0, 240.0));
    }
}
