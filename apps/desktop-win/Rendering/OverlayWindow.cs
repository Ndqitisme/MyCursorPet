using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using MyCursorPet.App;
using MyCursorPet.Core;
using MyCursorPet.Native;
using MyCursorPet.Skin;

namespace MyCursorPet.Rendering;

/// <summary>
/// Pure Win32 transparent click-through overlay window:
/// - `WS_POPUP` + `WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`
/// - NEVER toggles `WS_EX_TRANSPARENT` (zero DWM black-desktop bug)
/// - Single reusable 32-bit premultiplied ARGB DIBSection committed atomically via `UpdateLayeredWindow`
/// - Smooth 60Hz+ cadence synced via `DwmFlush` on its own dedicated Win32 loop thread
/// </summary>
public sealed class OverlayWindow : IDisposable
{
    private const string WindowClassNamePrefix = "MyCursorPet_LayeredOverlay_";

    private readonly RawInputMouseTracker _inputTracker;
    private readonly SoundEngine _soundEngine;
    private readonly StateMachine _stateMachine = new();
    private readonly FollowerPhysics _physics = new();
    private readonly PetRenderer _renderer = new();
    private readonly ConcurrentQueue<Action> _renderCommands = new();
    private readonly ConcurrentQueue<LoadedSkin> _pendingDispose = new();

    private readonly object _skinLock = new();
    private LoadedSkin _activeSkin;

    private Thread? _thread;
    private volatile bool _running;
    private volatile bool _paused;
    private volatile bool _replaceMode;
    private volatile int _displaySizeDip = 64;
    private volatile string _language = "vi";

    // Diagnostics / smoke-test instrumentation
    private long _framesRendered;
    private int _nonTransparentPixelsLastFrame;
    private long _observedExStyle;
    private int _lastCanvasW;
    private int _lastCanvasH;
    private string? _pendingFrameDumpPath;
    private readonly ManualResetEventSlim _windowReady = new(false);

    // Fixed ring buffer for real per-frame CPU+UpdateLayeredWindow render timing (zero GC churn)
    private readonly object _timingLock = new();
    private readonly double[] _renderTimeRing = new double[256];
    private int _renderTimeWriteIdx;
    private int _renderTimeCount;

    // Win32 native resources owned strictly by the overlay thread
    private string _className = "";
    private IntPtr _hwnd;
    private Win32Interop.WndProcDelegate? _wndProcDelegate; // Keep alive for GC!
    private IntPtr _memDc;
    private IntPtr _hBitmap;
    private IntPtr _oldBitmap;
    private IntPtr _dibBits;
    private IntPtr _gpDibBitmap;
    private IntPtr _gpGraphics;
    private int _dibW;
    private int _dibH;

    // Multi-DPI continuous logical pointer state
    private bool _hasCursorOrigin;
    private int _prevPhysX;
    private int _prevPhysY;
    private double _logicalX;
    private double _logicalY;

    // Sustained drag detection (left button held > 260ms and moved > 36 DIP)
    private bool _leftWasHeld;
    private double _leftHeldMs;
    private double _leftHeldDistDip;
    private bool _syntheticDragActive;

    public long FramesRendered => Interlocked.Read(ref _framesRendered);
    public int NonTransparentPixelsLastFrame => Volatile.Read(ref _nonTransparentPixelsLastFrame);
    public long ObservedExStyle => Volatile.Read(ref _observedExStyle);
    public int LastCanvasWidth => Volatile.Read(ref _lastCanvasW);
    public int LastCanvasHeight => Volatile.Read(ref _lastCanvasH);
    public IntPtr WindowHandle => _hwnd;

    public (double AvgMs, double P95Ms, int SampleCount) GetRenderTimingStats()
    {
        double[] copy;
        lock (_timingLock)
        {
            int count = _renderTimeCount;
            if (count == 0)
                return (0.0, 0.0, 0);
            copy = new double[count];
            for (int i = 0; i < count; i++)
                copy[i] = _renderTimeRing[i];
        }

        Array.Sort(copy);
        double sum = 0.0;
        for (int i = 0; i < copy.Length; i++)
            sum += copy[i];
        int p95Idx = Math.Clamp((int)Math.Ceiling(copy.Length * 0.95) - 1, 0, copy.Length - 1);
        return (sum / copy.Length, copy[p95Idx], copy.Length);
    }

    public void ResetRenderTimingStats()
    {
        lock (_timingLock)
        {
            _renderTimeWriteIdx = 0;
            _renderTimeCount = 0;
        }
    }

    public OverlayWindow(LoadedSkin initialSkin, RawInputMouseTracker inputTracker, SoundEngine soundEngine, AppSettings settings)
    {
        _activeSkin = initialSkin;
        _inputTracker = inputTracker;
        _soundEngine = soundEngine;
        ApplySettings(settings);
    }

    public void ApplySettings(AppSettings settings)
    {
        _displaySizeDip = Math.Clamp(settings.DisplaySizePx, 32, 160);
        _replaceMode = string.Equals(settings.CursorMode, "replace", StringComparison.OrdinalIgnoreCase);
        _language = string.Equals(settings.Language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "vi";
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        _renderCommands.Enqueue(() =>
        {
            if (_hwnd != IntPtr.Zero)
                Win32Interop.ShowWindow(_hwnd, paused ? Win32Interop.SW_HIDE : Win32Interop.SW_SHOWNOACTIVATE);
        });
    }

    public void SwapSkin(LoadedSkin newSkin)
    {
        LoadedSkin old;
        lock (_skinLock)
        {
            old = _activeSkin;
            _activeSkin = newSkin;
        }
        // Defer disposal strictly to the render thread after the active frame finishes (zero Use-After-Free)
        _pendingDispose.Enqueue(old);
        _renderCommands.Enqueue(() => _renderer.ResetRig());
        if (!_running)
            DrainPendingDisposals();
    }

    private void DrainPendingDisposals()
    {
        while (_pendingDispose.TryDequeue(out var oldSkin))
        {
            try { oldSkin.Dispose(); } catch { }
        }
    }

    public void EnqueueStateEvent(StateMachineEvent ev)
    {
        _renderCommands.Enqueue(() =>
        {
            var snap = _stateMachine.Step(ev);
            if (!string.IsNullOrEmpty(snap.Sound))
                _soundEngine.Play(snap.Sound);
        });
    }

    public void RequestFrameDump(string outputPngPath)
    {
        Volatile.Write(ref _pendingFrameDumpPath, outputPngPath);
    }

    public void Start()
    {
        if (_running) return;
        _running = true;
        _thread = new Thread(RenderLoopMain)
        {
            Name = "MyCursorPet.OverlayRenderLoop",
            IsBackground = true
        };
        _thread.Start();
        _windowReady.Wait(TimeSpan.FromSeconds(3));
    }

    public void Stop()
    {
        _running = false;
        if (_thread is not null && _thread.IsAlive)
        {
            _thread.Join(TimeSpan.FromSeconds(2));
        }
        _thread = null;
    }

    private void RenderLoopMain()
    {
        try
        {
            if (!CreateOverlayWindow())
                return;

            _windowReady.Set();

            var clock = Stopwatch.StartNew();
            long prevTicks = clock.ElapsedTicks;
            double topmostTimerMs = 0.0;
            int dwmInstantCount = 0;

            while (_running)
            {
                long frameStartTicks = Stopwatch.GetTimestamp();
                PumpWindowMessages();

                while (_renderCommands.TryDequeue(out var cmd))
                {
                    try { cmd(); } catch { }
                }

                if (_paused)
                {
                    DrainPendingDisposals();
                    Thread.Sleep(50);
                    prevTicks = clock.ElapsedTicks;
                    continue;
                }

                long nowTicks = clock.ElapsedTicks;
                double dtMs = (nowTicks - prevTicks) * 1000.0 / Stopwatch.Frequency;
                prevTicks = nowTicks;
                dtMs = Math.Clamp(dtMs, 1.0, 100.0);

                long renderT0 = Stopwatch.GetTimestamp();
                StepAndRenderFrame(dtMs);
                double renderMs = (Stopwatch.GetTimestamp() - renderT0) * 1000.0 / Stopwatch.Frequency;
                lock (_timingLock)
                {
                    _renderTimeRing[_renderTimeWriteIdx] = renderMs;
                    _renderTimeWriteIdx = (_renderTimeWriteIdx + 1) % _renderTimeRing.Length;
                    if (_renderTimeCount < _renderTimeRing.Length)
                        _renderTimeCount++;
                }
                DrainPendingDisposals();

                topmostTimerMs += dtMs;
                if (topmostTimerMs >= 2500.0)
                {
                    topmostTimerMs = 0.0;
                    // Re-assert Z-order without touching WS_EX_TRANSPARENT or stealing focus
                    Win32Interop.SetWindowPos(
                        _hwnd,
                        Win32Interop.HWND_TOPMOST,
                        0, 0, 0, 0,
                        Win32Interop.SWP_NOMOVE | Win32Interop.SWP_NOSIZE | Win32Interop.SWP_NOACTIVATE | Win32Interop.SWP_NOOWNERZORDER);
                }

                WaitNextFrameVSync(frameStartTicks, ref dwmInstantCount);
            }
        }
        finally
        {
            DrainPendingDisposals();
            DestroyDibSurface();
            DestroyOverlayWindow();
            _windowReady.Set();
        }
    }

    private void StepAndRenderFrame(double dtMs)
    {
        // 1. Read exact cursor position across multi-monitor & negative virtual coordinates
        Win32Interop.GetCursorPos(out var cursorPt);
        double dpiScale = Win32Interop.GetDpiScaleForWindow(_hwnd);

        double dxDip = 0.0;
        double dyDip = 0.0;
        if (!_hasCursorOrigin)
        {
            _hasCursorOrigin = true;
            _prevPhysX = cursorPt.X;
            _prevPhysY = cursorPt.Y;
            _logicalX = cursorPt.X / dpiScale;
            _logicalY = cursorPt.Y / dpiScale;
        }
        else
        {
            dxDip = (cursorPt.X - _prevPhysX) / dpiScale;
            dyDip = (cursorPt.Y - _prevPhysY) / dpiScale;
            _prevPhysX = cursorPt.X;
            _prevPhysY = cursorPt.Y;
            _logicalX += dxDip;
            _logicalY += dyDip;
        }

        // 2. Poll UIPI-safe button state & drain RawInput events
        _inputTracker.PollAsyncButtons(out bool leftHeld);
        bool processedInputEvent = false;
        StateSnapshot snap = _stateMachine.Snapshot();

        while (_inputTracker.TryDequeueEvent(out var ev))
        {
            double stepDt = processedInputEvent ? 0.0 : dtMs;
            processedInputEvent = true;

            if (ev.Kind == "mouse_down" && ev.Button is not null)
            {
                snap = _stateMachine.Step(StateMachineEvent.MouseDown(ev.Button, stepDt));
                PlayCueIfPresent(snap.Sound);
            }
            else if (ev.Kind == "wheel")
            {
                snap = _stateMachine.Step(StateMachineEvent.Wheel(ev.WheelDeltaY, stepDt));
                PlayCueIfPresent(snap.Sound);
            }
        }

        // Sustained left-button drag -> drag_toy (never triggers on brief clicks)
        if (leftHeld)
        {
            if (!_leftWasHeld)
            {
                _leftWasHeld = true;
                _leftHeldMs = 0;
                _leftHeldDistDip = 0;
            }
            else
            {
                _leftHeldMs += dtMs;
                _leftHeldDistDip += Math.Sqrt(dxDip * dxDip + dyDip * dyDip);
                if (!_syntheticDragActive && _leftHeldMs >= 280.0 && _leftHeldDistDip >= 40.0)
                {
                    _syntheticDragActive = true;
                    snap = _stateMachine.Step(StateMachineEvent.DragStart(processedInputEvent ? 0.0 : dtMs, _activeSkin.Manifest.Prop?.Id));
                    processedInputEvent = true;
                    PlayCueIfPresent(snap.Sound);
                }
            }
        }
        else
        {
            _leftWasHeld = false;
            _leftHeldMs = 0;
            _leftHeldDistDip = 0;
            if (_syntheticDragActive)
            {
                _syntheticDragActive = false;
                snap = _stateMachine.Step(StateMachineEvent.DragEnd(processedInputEvent ? 0.0 : dtMs));
                processedInputEvent = true;
                PlayCueIfPresent(snap.Sound);
            }
        }

        // Pointer movement / tick into deterministic StateMachine
        double moveDt = processedInputEvent ? 0.0 : dtMs;
        bool pointerMoved = Math.Abs(dxDip) > 1e-4 || Math.Abs(dyDip) > 1e-4;
        if (pointerMoved)
        {
            snap = _stateMachine.Step(StateMachineEvent.PointerMove(_logicalX, _logicalY, moveDt));
        }
        else if (!processedInputEvent)
        {
            snap = _stateMachine.Step(StateMachineEvent.Tick(dtMs));
        }
        PlayCueIfPresent(snap.Sound);

        // 3. Snapshot skin & update FollowerPhysics
        LoadedSkin skin;
        lock (_skinLock)
            skin = _activeSkin;

        double compOffX = skin.Manifest.CompanionOffsetPx?.X ?? 28.0;
        double compOffY = skin.Manifest.CompanionOffsetPx?.Y ?? 24.0;
        _physics.Update(
            cursorPt.X,
            cursorPt.Y,
            compOffX,
            compOffY,
            dpiScale,
            _replaceMode,
            snap.ReducedMotion,
            dtMs);

        // 4. Resize reusable DIB if pet size or monitor DPI changed
        var (canvasW, canvasH, anchorX, anchorY) = PetRenderer.ComputeCanvasMetrics(_displaySizeDip, dpiScale);
        EnsureDibSurface(canvasW, canvasH);
        if (_gpGraphics == IntPtr.Zero || _memDc == IntPtr.Zero)
            return;

        // 5. Render premultiplied ARGB frame via pure GDI+ Flat API
        _renderer.RenderFrame(
            _gpGraphics,
            canvasW,
            canvasH,
            skin,
            snap,
            _displaySizeDip,
            dpiScale,
            _language,
            dtMs,
            _physics.VelocityX / dpiScale,
            _physics.VelocityY / dpiScale);
        GdiPlusFlat.GdipFlush(_gpGraphics, GdiPlusFlat.FlushIntentionSync);

        // Optional diagnostic frame dump (pure ZLib PNG writer, zero WIC/encoder DLL load)
        string? dumpPath = Interlocked.Exchange(ref _pendingFrameDumpPath, null);
        if (!string.IsNullOrEmpty(dumpPath) && _dibBits != IntPtr.Zero)
        {
            try
            {
                GdiPlusFlat.SavePremultipliedBgraToPng(_dibBits, canvasW, canvasH, dumpPath);
            }
            catch { }
        }

        // Count visible alpha pixels on first frames or periodically for smoke-test verification
        long frameNum = Interlocked.Increment(ref _framesRendered);
        if (frameNum <= 3 || (frameNum % 30) == 0)
        {
            Volatile.Write(ref _nonTransparentPixelsLastFrame, CountNonTransparentPixels(_dibBits, canvasW, canvasH));
            Volatile.Write(ref _lastCanvasW, canvasW);
            Volatile.Write(ref _lastCanvasH, canvasH);
            Volatile.Write(ref _observedExStyle, Win32Interop.GetWindowLongPtr(_hwnd, Win32Interop.GWL_EXSTYLE));
        }

        // 6. Commit atomically to DWM via UpdateLayeredWindow (handles negative multi-monitor coords natively)
        var vs = Win32Interop.GetVirtualScreenBounds();
        int winX = Math.Clamp((int)Math.Round(_physics.X - anchorX), vs.X - canvasW, vs.X + vs.Width);
        int winY = Math.Clamp((int)Math.Round(_physics.Y - anchorY), vs.Y - canvasH, vs.Y + vs.Height);

        var dstPt = new Win32Interop.POINT { X = winX, Y = winY };
        var size = new Win32Interop.SIZE { CX = canvasW, CY = canvasH };
        var srcPt = new Win32Interop.POINT { X = 0, Y = 0 };
        var blend = new Win32Interop.BLENDFUNCTION
        {
            BlendOp = Win32Interop.AC_SRC_OVER,
            BlendFlags = 0,
            SourceConstantAlpha = 255,
            AlphaFormat = Win32Interop.AC_SRC_ALPHA
        };

        IntPtr screenDc = Win32Interop.GetDC(IntPtr.Zero);
        try
        {
            Win32Interop.UpdateLayeredWindow(
                _hwnd,
                screenDc,
                ref dstPt,
                ref size,
                _memDc,
                ref srcPt,
                0,
                ref blend,
                Win32Interop.ULW_ALPHA);
        }
        finally
        {
            if (screenDc != IntPtr.Zero)
                Win32Interop.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private void PlayCueIfPresent(string? cue)
    {
        if (!string.IsNullOrEmpty(cue))
            _soundEngine.Play(cue);
    }

    private static unsafe int CountNonTransparentPixels(IntPtr dibBits, int w, int h)
    {
        if (dibBits == IntPtr.Zero || w <= 0 || h <= 0) return 0;
        byte* ptr = (byte*)dibBits;
        int total = w * h;
        int count = 0;
        for (int i = 0; i < total; i++)
        {
            if (ptr[i * 4 + 3] > 15)
                count++;
        }
        return count;
    }

    private static void WaitNextFrameVSync(long frameStartTicks, ref int dwmInstantCount)
    {
        bool dwmAvailable = Win32Interop.DwmIsCompositionEnabled(out bool enabled) == 0 && enabled;
        if (dwmAvailable)
        {
            int hr = Win32Interop.DwmFlush();
            double totalFrameMs = (Stopwatch.GetTimestamp() - frameStartTicks) * 1000.0 / Stopwatch.Frequency;
            if (hr == 0 && totalFrameMs >= 6.0)
            {
                // Real monitor VSync paced the full frame cleanly (~60Hz / native refresh rate)
                dwmInstantCount = 0;
                return;
            }
            if (hr == 0)
            {
                dwmInstantCount++;
                // Allow occasional short wait right near VBlank without dropping a full 15.6ms Sleep cycle
                if (dwmInstantCount < 3)
                    return;
            }
        }

        // Headless / RDP / non-DWM fallback: precise 60Hz (16.666ms) pacing avoiding 15.6ms timer oversleep
        const double targetFrameMs = 1000.0 / 60.0;
        while (true)
        {
            double spentMs = (Stopwatch.GetTimestamp() - frameStartTicks) * 1000.0 / Stopwatch.Frequency;
            double remaining = targetFrameMs - spentMs;
            if (remaining <= 0.2)
                break;
            if (remaining >= 16.0)
                Thread.Sleep(1);
            else
                Thread.SpinWait(64);
        }
    }

    private bool CreateOverlayWindow()
    {
        _className = WindowClassNamePrefix + Guid.NewGuid().ToString("N");
        _wndProcDelegate = OverlayWndProc;
        IntPtr hInstance = Win32Interop.GetModuleHandleW(null);

        var wc = new Win32Interop.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<Win32Interop.WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
            hInstance = hInstance,
            lpszClassName = _className
        };

        if (Win32Interop.RegisterClassExW(ref wc) == 0)
            return false;

        _hwnd = Win32Interop.CreateWindowExW(
            Win32Interop.OverlayExStyle,
            _className,
            "MyCursorPetOverlay",
            Win32Interop.WS_POPUP,
            -32000, -32000, 128, 128,
            IntPtr.Zero,
            IntPtr.Zero,
            hInstance,
            IntPtr.Zero);

        if (_hwnd == IntPtr.Zero)
            return false;

        Win32Interop.ShowWindow(_hwnd, _paused ? Win32Interop.SW_HIDE : Win32Interop.SW_SHOWNOACTIVATE);
        Volatile.Write(ref _observedExStyle, Win32Interop.GetWindowLongPtr(_hwnd, Win32Interop.GWL_EXSTYLE));
        return true;
    }

    private void DestroyOverlayWindow()
    {
        if (_hwnd != IntPtr.Zero)
        {
            Win32Interop.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }
        if (!string.IsNullOrEmpty(_className))
        {
            Win32Interop.UnregisterClassW(_className, Win32Interop.GetModuleHandleW(null));
            _className = "";
        }
    }

    private void EnsureDibSurface(int width, int height)
    {
        if (_dibW == width && _dibH == height && _gpGraphics != IntPtr.Zero && _memDc != IntPtr.Zero)
            return;

        DestroyDibSurface();
        GdiPlusFlat.EnsureInitialized();

        IntPtr screenDc = Win32Interop.GetDC(IntPtr.Zero);
        try
        {
            _memDc = Win32Interop.CreateCompatibleDC(screenDc);
            if (_memDc == IntPtr.Zero) return;

            var bmi = new Win32Interop.BITMAPINFO
            {
                bmiHeader = new Win32Interop.BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<Win32Interop.BITMAPINFOHEADER>(),
                    biWidth = width,
                    biHeight = -height, // Negative = top-down 32-bit DIB
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = Win32Interop.BI_RGB
                }
            };

            _hBitmap = Win32Interop.CreateDIBSection(_memDc, ref bmi, Win32Interop.DIB_RGB_COLORS, out _dibBits, IntPtr.Zero, 0);
            if (_hBitmap == IntPtr.Zero || _dibBits == IntPtr.Zero)
            {
                DestroyDibSurface();
                return;
            }

            _oldBitmap = Win32Interop.SelectObject(_memDc, _hBitmap);
            if (GdiPlusFlat.GdipCreateBitmapFromScan0(width, height, width * 4, GdiPlusFlat.PixelFormat32bppPARGB, _dibBits, out _gpDibBitmap) != 0 ||
                GdiPlusFlat.GdipGetImageGraphicsContext(_gpDibBitmap, out _gpGraphics) != 0)
            {
                DestroyDibSurface();
                return;
            }

            _dibW = width;
            _dibH = height;
        }
        finally
        {
            if (screenDc != IntPtr.Zero)
                Win32Interop.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private void DestroyDibSurface()
    {
        if (_gpGraphics != IntPtr.Zero)
        {
            GdiPlusFlat.GdipDeleteGraphics(_gpGraphics);
            _gpGraphics = IntPtr.Zero;
        }
        if (_gpDibBitmap != IntPtr.Zero)
        {
            GdiPlusFlat.GdipDisposeImage(_gpDibBitmap);
            _gpDibBitmap = IntPtr.Zero;
        }

        if (_memDc != IntPtr.Zero)
        {
            if (_oldBitmap != IntPtr.Zero)
            {
                Win32Interop.SelectObject(_memDc, _oldBitmap);
                _oldBitmap = IntPtr.Zero;
            }
            if (_hBitmap != IntPtr.Zero)
            {
                Win32Interop.DeleteObject(_hBitmap);
                _hBitmap = IntPtr.Zero;
            }
            Win32Interop.DeleteDC(_memDc);
            _memDc = IntPtr.Zero;
        }

        _dibBits = IntPtr.Zero;
        _dibW = 0;
        _dibH = 0;
    }

    private void PumpWindowMessages()
    {
        while (Win32Interop.PeekMessageW(out var msg, _hwnd, 0, 0, Win32Interop.PM_REMOVE))
        {
            Win32Interop.TranslateMessage(ref msg);
            Win32Interop.DispatchMessageW(ref msg);
        }
    }

    private static IntPtr OverlayWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        return Win32Interop.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        Stop();
        DrainPendingDisposals();
        _renderer.Dispose();
        lock (_skinLock)
        {
            _activeSkin.Dispose();
        }
        _windowReady.Dispose();
    }
}
