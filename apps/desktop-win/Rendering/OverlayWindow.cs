using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using MyCursorPet.App;
using MyCursorPet.Core;
using MyCursorPet.Native;
using MyCursorPet.Skin;

namespace MyCursorPet.Rendering;

/// <param name="Followed">The pointer the pet goes by: the real one, or the toy's stand-in.</param>
/// <param name="PetX">Middle of the pet, screen px like every position here.</param>
internal readonly record struct FrameTrace(
    double DtMs, Win32Interop.POINT Pointer, Win32Interop.POINT Followed, StateSnapshot Snap, ActOutput Act,
    double PetX, double PetY, double DpiScale, double Alpha, bool ToyOut, ToyOutput Toy);

/// <summary>
/// Pure Win32 transparent click-through overlay window:
/// - `WS_POPUP` + `WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`
/// - NEVER toggles `WS_EX_TRANSPARENT` (zero DWM black-desktop bug)
/// - Single reusable 32-bit premultiplied ARGB DIBSection committed atomically via `UpdateLayeredWindow` (`LayeredSurface`)
/// - Smooth 60Hz+ cadence synced via `DwmFlush` on its own dedicated Win32 loop thread
/// </summary>
public sealed class OverlayWindow : IDisposable
{
    private const string WindowClassNamePrefix = "MyCursorPet_LayeredOverlay_";

    private readonly IPointerInput _input;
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
    private volatile AppSettings _settings;

    // Extra movements, and what the desktop is doing (overlay thread only)
    private readonly ActDirector _acts;
    private readonly DesktopSense _sense = new();
    private ActOutput _act;
    private bool _busyShown;
    private bool _captureHidden;
    private double _alpha = 1.0;
    private double _menuScale = 1.0;
    private double _replaceSideSign = 1.0;
    private double _laserClockSec;

    // Click target latching (exact pointer-targeted LMB/RMB lunge & MMB leap-pounce)
    private string? _lastClickState;
    private double _lastClickElapsedMs;
    private double _clickTargetPhysX;
    private double _clickTargetPhysY;
    private bool _clickFlipX;
    private string _lastAudioState = PetStateIds.Idle;
    private string? _lastAudioAct;
    private LaserTrailWindow? _laserTrail;
    private int _failedFrames;

    // The thrown toy (overlay thread only); its window exists only while it is out
    private readonly ThrowToy _toy;
    private ToyWindow? _toyWindow;
    private ToyOutput _toyNow;
    private double _toyRadius;
    private double _toyUnit = 1.0;
    private bool _toyDrawn;
    private Win32Interop.POINT _realPt;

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
    private readonly LayeredSurface _surface = new();

    // Multi-DPI continuous logical pointer state
    private bool _hasCursorOrigin;
    private int _prevPhysX;
    private int _prevPhysY;
    private double _logicalX;
    private double _logicalY;

    // Pointer motion not yet reported to the state machine, and the time it covers. One event per
    // frame would hide slow motion and make every threshold depend on refresh rate and DPI.
    private const double SampleMinMs = 32.0;
    private const double SampleMaxMs = 100.0;
    private const double SampleMinDip = 4.0;
    private double _sampledX;
    private double _sampledY;
    private double _sampleMs;

    // Pointer position the pet follows, and the DPI scale there; frozen while it holds still or lies dizzy.
    private Win32Interop.POINT _followPt;
    private double _followScale = 1.0;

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
    internal IntPtr ToyWindowHandle => _toyWindow?.Handle ?? IntPtr.Zero;

    /// <summary>What each frame came to, for the smoke test (called on the overlay thread).</summary>
    internal Action<FrameTrace>? FrameTraced { get; set; }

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

    /// <param name="random">Fixed draws for a repeatable smoke test.</param>
    internal OverlayWindow(LoadedSkin initialSkin, IPointerInput input, SoundEngine soundEngine, AppSettings settings, Func<double>? random = null)
    {
        _activeSkin = initialSkin;
        _input = input;
        _acts = new ActDirector(random);
        _toy = new ThrowToy(random);
        _soundEngine = soundEngine;
        ApplySettings(settings);
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_settings))]
    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        _displaySizeDip = Math.Clamp(settings.DisplaySizePx, 32, 160);
        _replaceMode = string.Equals(settings.CursorMode, "replace", StringComparison.OrdinalIgnoreCase);
        _language = string.Equals(settings.Language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "vi";
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        if (paused)
            _soundEngine.StopAll();
        _renderCommands.Enqueue(() =>
        {
            if (_hwnd != IntPtr.Zero)
                Win32Interop.ShowWindow(_hwnd, paused ? Win32Interop.SW_HIDE : Win32Interop.SW_SHOWNOACTIVATE);
            if (paused)
            {
                _toyWindow?.Hide();   // the next frame shows it again
                _laserTrail?.Hide();
            }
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

    /// <summary>Play one extra movement now, if the current skin has it.</summary>
    public void PlayAct(string id) => _renderCommands.Enqueue(() => _acts.Play(id));

    public bool HasToy
    {
        get { lock (_skinLock) return _activeSkin.PropBitmap is not null; }
    }

    public bool ToyIsOut => _toy.Present;

    /// <summary>Throw the skin's toy from the pointer, or put it away.</summary>
    public void ToggleToy() => _renderCommands.Enqueue(() =>
    {
        if (_toy.Present)
            _toy.PutAway();
        else if (!_paused && HasToy && _input.TryGetPosition(out var pt))
            _toy.Toss(pt.X, pt.Y, _input.DpiScaleAt(pt));
    });

    /// <summary>Put any active thrown toy away immediately and release its window.</summary>
    public void PutToyAway() => _renderCommands.Enqueue(() =>
    {
        _toy.PutAway();
        if (_toyWindow is not null)
        {
            _toyWindow.Dispose();
            _toyWindow = null;
        }
        _toyDrawn = false;
    });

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
                    while (_input.TryDequeueEvent(out _)) { }
                    _hasCursorOrigin = false;
                    Thread.Sleep(50);
                    prevTicks = clock.ElapsedTicks;
                    continue;
                }

                long nowTicks = clock.ElapsedTicks;
                double dtMs = (nowTicks - prevTicks) * 1000.0 / Stopwatch.Frequency;
                prevTicks = nowTicks;
                dtMs = Math.Clamp(dtMs, 1.0, 100.0);

                long renderT0 = Stopwatch.GetTimestamp();
                try
                {
                    StepAndRenderFrame(dtMs);
                    _failedFrames = 0;
                }
                catch (Exception ex) when (_failedFrames < 120)
                {
                    // One bad frame must not take the app down; a permanent failure still does.
                    if (_failedFrames++ == 0) WriteErrorLog(ex);
                }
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
                    // Re-assert Z-order without touching WS_EX_TRANSPARENT or stealing focus; the toy stays in front of the pet
                    if (_toyWindow is not null)
                        PlaceBehind(_toyWindow.Handle, Win32Interop.HWND_TOPMOST);
                    PlaceBehind(_hwnd, _toyWindow?.Handle ?? Win32Interop.HWND_TOPMOST);
                    if (_laserTrail is not null)
                        PlaceBehind(_laserTrail.Handle, _hwnd);
                }

                if (IsResting())
                    Thread.Sleep(30);   // nothing moves faster than the 24 fps clips
                else
                    WaitNextFrameVSync(frameStartTicks, ref dwmInstantCount);
            }
        }
        finally
        {
            DrainPendingDisposals();
            _surface.Dispose();
            _toyWindow?.Dispose();
            _laserTrail?.Dispose();
            DestroyOverlayWindow();
            _windowReady.Set();
        }
    }

    private static void PlaceBehind(IntPtr hwnd, IntPtr after) =>
        Win32Interop.SetWindowPos(
            hwnd,
            after,
            0, 0, 0, 0,
            Win32Interop.SWP_NOMOVE | Win32Interop.SWP_NOSIZE | Win32Interop.SWP_NOACTIVATE | Win32Interop.SWP_NOOWNERZORDER);

    private bool _pointerStill;

    /// <summary>Hidden, or settled down with the pointer still: a third of the frames is enough.</summary>
    private bool IsResting() =>
        _alpha <= 0.0 || (_pointerStill && !_toyDrawn && !_renderer.IsVisualMotionActive &&
                          _alpha == TargetAlpha() && _menuScale == TargetMenuScale() &&
                          !ShouldShowLaserTrail() &&
                          _stateMachine.Snapshot().State is PetStateIds.Sit or PetStateIds.LieDown or PetStateIds.Sleep);

    private double TargetAlpha()
    {
        if (_settings.HideOnFullscreen && _sense.Fullscreen) return 0.0;
        if (_replaceMode) return _settings.Opacity;   // the pet is the pointer: it has to stay visible
        return _settings.FadeWhileTyping && _sense.Typing ? Math.Min(_settings.Opacity, 0.2) : _settings.Opacity;
    }

    private double TargetMenuScale() => !_replaceMode && _sense.MenuOpen ? 0.62 : 1.0;

    private bool ShouldShowLaserTrail() =>
        !_replaceMode && !_paused && !_settings.ReducedMotion && _settings.LaserTrail &&
        string.Equals(_settings.Pointer, "laser", StringComparison.OrdinalIgnoreCase) && _alpha > 0.01;

    private static void WriteErrorLog(Exception ex)
    {
        try
        {
            string dir = Path.GetDirectoryName(CursorManager.LockFilePath)!;
            File.WriteAllText(Path.Combine(dir, "render-error.log"), $"{DateTime.UtcNow:O}\r\n{ex}\r\n");
        }
        catch { }
    }

    /// <summary>Hourglass and volume keys, as the settings allow.</summary>
    private void ReactToSystem()
    {
        bool busy = _settings.ReactToSystem && _sense.Busy;
        if (busy != _busyShown)
        {
            _busyShown = busy;
            PlayCueIfPresent(_stateMachine.Step(busy ? StateMachineEvent.LoadingStart(0) : StateMachineEvent.LoadingEnd(0)).Sound);
        }
        if (_settings.ReactToSystem && _sense.VolumeChanged && !_busyShown)
            PlayCueIfPresent(_stateMachine.Step(StateMachineEvent.VoiceTrigger(0, _settings.SoundEnabled ? _settings.Volume : 0.0)).Sound);

        if (_stateMachine.Snapshot().ReducedMotion != _settings.ReducedMotion)
            _stateMachine.Step(StateMachineEvent.SetReducedMotion(_settings.ReducedMotion));

        if (_captureHidden != _settings.HideFromCapture)
        {
            if (DesktopSense.SetHiddenFromCapture(_hwnd, _settings.HideFromCapture))
            {
                _captureHidden = _settings.HideFromCapture;
                _toyWindow?.SetHiddenFromCapture(_captureHidden);
                _laserTrail?.SetHiddenFromCapture(_captureHidden);
            }
            else
            {
                _settings.HideFromCapture = _captureHidden;   // the menu must not claim what Windows refused
                _settings.Save();
            }
        }
    }

    private void StepAndRenderFrame(double dtMs)
    {
        LoadedSkin skin;
        lock (_skinLock)
            skin = _activeSkin;

        // 1. Read exact cursor position across multi-monitor & negative virtual coordinates
        // (fails on the UAC / lock-screen desktop: keep the last known position)
        if (!_input.TryGetPosition(out var realPt))
        {
            if (!_hasCursorOrigin) return;
            realPt = _realPt;
        }
        bool pointerMoved = realPt.X != _realPt.X || realPt.Y != _realPt.Y;
        _realPt = realPt;

        // The offset addresses the pet's middle and grows with its size, so it stays clear of the arrow.
        // feetDip uses the skin's authored hotspotAnchor.y instead of a hardcoded constant.
        double sizeRatio = _displaySizeDip / 64.0;
        double feetDip = ComputeFeetDip(_displaySizeDip, skin.Manifest.HotspotAnchor?.Y);
        double compOffX = (skin.Manifest.CompanionOffsetPx?.X ?? 30.0) * sizeRatio;
        double compOffY = (skin.Manifest.CompanionOffsetPx?.Y ?? 4.0) * sizeRatio + feetDip;

        // UIPI-safe button state. What happens on the toy is between the user and the toy.
        bool anyButton = _input.PollAsyncButtons(out bool leftHeld);
        bool onToy = _toyWindow is not null && (_toyWindow.Pressed || _toyNow.Held || _toyWindow.Contains(realPt));
        StepToy(dtMs, skin, realPt, leftHeld, compOffX, compOffY, feetDip);
        leftHeld &= !onToy && !_toy.Present;   // drag_toy would put a second toy in the pet's paws

        // While the pet is after the toy, everything below takes this for the pointer.
        var cursorPt = _toyNow.Look is { } look
            ? new Win32Interop.POINT { X = (int)Math.Round(look.X), Y = (int)Math.Round(look.Y) }
            : realPt;
        // DPI follows the pointer, not the pet window: the window's own DPI would feed back into its position.
        double dpiScale = _input.DpiScaleAt(cursorPt);

        double dxDip = 0.0;
        double dyDip = 0.0;
        if (!_hasCursorOrigin)
        {
            _hasCursorOrigin = true;
            _prevPhysX = cursorPt.X;
            _prevPhysY = cursorPt.Y;
            _logicalX = cursorPt.X / dpiScale;
            _logicalY = cursorPt.Y / dpiScale;
            _sampledX = _logicalX;
            _sampledY = _logicalY;
            _sampleMs = 0.0;
            _followPt = cursorPt;
            _followScale = dpiScale;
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

        _pointerStill = dxDip == 0.0 && dyDip == 0.0;

        // 2. Drain RawInput events
        bool processedInputEvent = false;
        bool mouseActive = pointerMoved || anyButton;
        double wheelDeltaY = 0.0;
        double wheelAbsDelta = 0.0;
        StateSnapshot snap = _stateMachine.Snapshot();

        while (_input.TryDequeueEvent(out var ev))
        {
            mouseActive = true;
            // Away at the toy, the pet does not answer to the pointer it has left.
            if (_toyNow.Look is not null || (onToy && ev.Kind == "mouse_down")) continue;
            double stepDt = processedInputEvent ? 0.0 : dtMs;
            processedInputEvent = true;

            if (ev.Kind == "mouse_down" && ev.Button is not null)
            {
                snap = _stateMachine.Step(StateMachineEvent.MouseDown(ev.Button, stepDt));
                PlayCueIfPresent(snap.Sound);
            }
            else if (ev.Kind == "wheel")
            {
                wheelDeltaY += ev.WheelDeltaY;
                wheelAbsDelta += Math.Abs(ev.WheelDeltaY);
                snap = _stateMachine.Step(StateMachineEvent.Wheel(ev.WheelDeltaY, stepDt));
                PlayCueIfPresent(snap.Sound);
            }
        }

        if (_toyNow.Look is not null)
            _stateMachine.ForgetShake();   // the stand-in pointer turns back and forth with the toy
        if (_toyNow.Paw is not null)
            PlayCueIfPresent(_stateMachine.Step(StateMachineEvent.MouseDown(_toyNow.Paw, 0)).Sound);

        _sense.Poll(dtMs, realPt, mouseActive);
        ReactToSystem();
        snap = _stateMachine.Snapshot();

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
                    snap = _stateMachine.Step(StateMachineEvent.DragStart(processedInputEvent ? 0.0 : dtMs, skin.Manifest.Prop?.Id));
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

        // Extra movements: petting, idle rituals, pounce, startle
        bool wasHeld = _act.Hold;
        if (snap.ReducedMotion)
        {
            _act = default;
        }
        else
        {
            // Measured from the pointer's continuous position: pixel / scale jumps when the pointer enters a monitor with another DPI.
            double ActX(double physX) => _logicalX + (physX - cursorPt.X) / dpiScale;
            double ActY(double physY) => _logicalY + (physY - cursorPt.Y) / dpiScale;
            string? activeToyKind = !_replaceMode && _settings.ToyReaction ? _settings.Pointer : null;
            _act = _acts.Update(
                new ActInput(
                    dtMs, snap.State, snap.StateElapsedMs, !_replaceMode, _displaySizeDip,
                    _logicalX, _logicalY,
                    ActX(_physics.X), ActY(_physics.Y) - feetDip,
                    _physics.VelocityX / dpiScale, _physics.VelocityY / dpiScale,
                    ActX(_followPt.X) + compOffX, ActY(_followPt.Y) + compOffY - feetDip,
                    activeToyKind),
                skin.ActDurations);
            if (_act.Started && skin.Manifest.Acts.TryGetValue(_act.Act!, out var actSpec))
                PlayCueIfPresent(actSpec.Sound);
            if (_act.Hold)
            {
                // The pointer is reaching over to the pet: it stays, and the machine sees no motion.
                _sampledX = _logicalX;
                _sampledY = _logicalY;
                _stateMachine.SyncPointer(_logicalX, _logicalY);
            }
        }

        // Pointer movement / tick into deterministic StateMachine
        double moveDt = processedInputEvent ? 0.0 : dtMs;
        double pendX = _logicalX - _sampledX;
        double pendY = _logicalY - _sampledY;
        double pending = Math.Sqrt(pendX * pendX + pendY * pendY);
        _sampleMs += moveDt;
        if (pending > 1e-4)
        {
            if (_sampleMs >= SampleMaxMs || (_sampleMs >= SampleMinMs && pending >= SampleMinDip))
            {
                snap = _stateMachine.Step(StateMachineEvent.PointerMove(_logicalX, _logicalY, _sampleMs));
                PlayCueIfPresent(snap.Sound);
                _sampledX = _logicalX;
                _sampledY = _logicalY;
                _sampleMs = 0.0;
            }
        }
        else if (_sampleMs > 0.0)
        {
            if (!_settings.AllowSleep)
                _stateMachine.ClampStillnessBeforeSleep();
            snap = _stateMachine.Step(StateMachineEvent.Tick(_sampleMs));
            PlayCueIfPresent(snap.Sound);
            _sampleMs = 0.0;
        }
        if (!_settings.AllowSleep && snap.State == PetStateIds.Sleep)
        {
            _stateMachine.ClampStillnessBeforeSleep();
            snap = _stateMachine.Snapshot();
        }

        // Stop long/looping cues cleanly on state or act exit so audio never bleeds across transitions
        StopExitedLongSounds(snap.State, _act.Act, skin);

        // 3. Update FollowerPhysics
        // A dizzy pet stays where it fell unless the pointer has gone far away.
        double followGap = Math.Sqrt(Math.Pow(cursorPt.X - _followPt.X, 2) + Math.Pow(cursorPt.Y - _followPt.Y, 2)) / dpiScale;
        if (!_act.Hold && (_replaceMode || snap.State != PetStateIds.SpinFall || followGap > _displaySizeDip * 4.0))
        {
            _followPt = cursorPt;
            _followScale = dpiScale;
            if (wasHeld)
                snap = StepAfterHold(snap, cursorPt.X / dpiScale + compOffX - _physics.X / dpiScale, cursorPt.Y / dpiScale + compOffY - _physics.Y / dpiScale);
        }

        if (_act.Leap is { } leap)
            _physics.PlaceAt(cursorPt.X + (leap.X - _logicalX) * dpiScale, cursorPt.Y + (leap.Y + feetDip - _logicalY) * dpiScale);
        else
            _physics.Update(
                _followPt.X,
                _followPt.Y,
                compOffX,
                compOffY,
                _followScale,
                _replaceMode,
                snap.ReducedMotion,
                dtMs);

        // Waking up and stretching give way as soon as the pointer leaves the pet behind.
        if (snap.State is PetStateIds.WakeUp or PetStateIds.Stretch)
        {
            double lagX = _followPt.X + (_replaceMode ? 0.0 : compOffX * dpiScale) - _physics.X;
            double lagY = _followPt.Y + (_replaceMode ? 0.0 : compOffY * dpiScale) - _physics.Y;
            if (Math.Sqrt(lagX * lagX + lagY * lagY) > _displaySizeDip * dpiScale)
                snap = _stateMachine.Step(StateMachineEvent.ForceState(PetStateIds.Idle));
        }

        double targetAlpha = TargetAlpha();
        bool wasInvisible = _alpha <= 0.0;
        _alpha += (targetAlpha - _alpha) * (1.0 - Math.Exp(-dtMs / 90.0));
        if (Math.Abs(targetAlpha - _alpha) < 0.01) _alpha = targetAlpha;

        double targetMenuScale = TargetMenuScale();
        if (snap.ReducedMotion)
            _menuScale = targetMenuScale;
        else
        {
            _menuScale += (targetMenuScale - _menuScale) * (1.0 - Math.Exp(-dtMs / 75.0));
            if (Math.Abs(targetMenuScale - _menuScale) < 0.005) _menuScale = targetMenuScale;
        }

        // Lazy Crimson Laser Trail overlay (0 CPU & 0 MB when inactive)
        _laserClockSec += dtMs / 1000.0;
        if (ShouldShowLaserTrail())
        {
            _laserTrail ??= new LaserTrailWindow(_captureHidden);
            _laserTrail.Step(realPt, _laserClockSec, _input.DpiScaleAt(realPt), _alpha);
        }
        else if (_laserTrail is not null)
        {
            _laserTrail.Hide();
        }

        DrawToy(skin);
        FrameTraced?.Invoke(new FrameTrace(dtMs, realPt, cursorPt, snap, _act, _physics.X, _physics.Y - feetDip * dpiScale, dpiScale, _alpha, _toy.Present, _toyNow));
        if (_alpha <= 0.0 && wasInvisible)
            return;   // already committed as fully transparent

        // 4. Resize reusable DIB if pet size or monitor DPI changed
        var (canvasW, canvasH, anchorX, anchorY) = PetRenderer.ComputeCanvasMetrics(_displaySizeDip, _followScale);
        if (!_surface.EnsureSize(canvasW, canvasH))
            return;

        // Compute render-time alignment: Replace Mode behind-dot stance + exact pointer-targeted LMB/RMB lunge & MMB leap-pounce
        double baseStanceDipX = 0.0;
        double baseStanceDipY = 0.0;
        if (_replaceMode)
        {
            double targetSide = snap.Direction is PetDirections.SE or PetDirections.E or PetDirections.NE ? -1.0 : 1.0;
            if (snap.ReducedMotion)
                _replaceSideSign = targetSide;
            else
                _replaceSideSign += (targetSide - _replaceSideSign) * (1.0 - Math.Exp(-dtMs / 65.0));

            baseStanceDipX = 14.0 * sizeRatio * _replaceSideSign;
            baseStanceDipY = 8.0 * sizeRatio;
        }

        double petBaseGroundX = _physics.X + baseStanceDipX * _followScale;
        double petBaseGroundY = _physics.Y + baseStanceDipY * _followScale;
        bool isClickState = snap.State is PetStateIds.LeftPaw or PetStateIds.RightPaw or PetStateIds.BothPaws;
        bool clickStarted = isClickState && (_lastClickState != snap.State || snap.StateElapsedMs < _lastClickElapsedMs - 1e-6);

        if (clickStarted)
        {
            _clickTargetPhysX = cursorPt.X;
            _clickTargetPhysY = cursorPt.Y;
            double startDxDip = (_clickTargetPhysX - petBaseGroundX) / _followScale;
            _clickFlipX = ResolveClickFlipX(startDxDip);
        }
        else if (isClickState)
        {
            double drift = Math.Sqrt(Math.Pow(cursorPt.X - _clickTargetPhysX, 2) + Math.Pow(cursorPt.Y - _clickTargetPhysY, 2));
            if (drift > 24.0 * _followScale)
            {
                _clickTargetPhysX = cursorPt.X;
                _clickTargetPhysY = cursorPt.Y;
            }
        }
        else
        {
            _clickTargetPhysX = cursorPt.X;
            _clickTargetPhysY = cursorPt.Y;
            _clickFlipX = false;
        }
        _lastClickState = isClickState ? snap.State : null;
        _lastClickElapsedMs = isClickState ? snap.StateElapsedMs : 0.0;

        double ptrDxDip = (_clickTargetPhysX - petBaseGroundX) / _followScale;
        double ptrDyDip = (_clickTargetPhysY - petBaseGroundY) / _followScale;
        ClickMotionResult clickMotion = !snap.ReducedMotion && isClickState
            ? ComputeClickMotion(snap.State, snap.StateElapsedMs, ptrDxDip, ptrDyDip, _displaySizeDip)
            : ClickMotionResult.None;

        double commitOffDipX = baseStanceDipX + clickMotion.OffsetDipX;
        double commitOffDipY = baseStanceDipY + clickMotion.OffsetDipY;
        double winX = _physics.X + commitOffDipX * _followScale - anchorX;
        double winY = _physics.Y + commitOffDipY * _followScale - anchorY;
        float pointerCanvasX = (float)(_clickTargetPhysX - winX);
        float pointerCanvasY = (float)(_clickTargetPhysY - winY);

        var motionCtx = new MotionFrameContext(
            CompanionMode: !_replaceMode,
            PointerDxDip: ptrDxDip,
            PointerDyDip: ptrDyDip,
            HasPointerCanvas: true,
            PointerCanvasX: pointerCanvasX,
            PointerCanvasY: pointerCanvasY,
            ClickFlipX: _clickFlipX,
            WheelDeltaY: wheelDeltaY,
            WheelAbsDelta: wheelAbsDelta,
            ClickMotion: clickMotion);

        // 5. Render premultiplied ARGB frame via pure GDI+ Flat API
        _renderer.RenderFrame(
            _surface.Graphics,
            canvasW,
            canvasH,
            skin,
            snap,
            _displaySizeDip,
            _followScale,
            _language,
            dtMs,
            _physics.VelocityX / dpiScale,
            _physics.VelocityY / dpiScale,
            _act,
            (float)_menuScale,
            motionCtx);
        GdiPlusFlat.GdipFlush(_surface.Graphics, GdiPlusFlat.FlushIntentionSync);

        // Optional diagnostic frame dump (pure ZLib PNG writer, zero WIC/encoder DLL load)
        string? dumpPath = Interlocked.Exchange(ref _pendingFrameDumpPath, null);
        if (!string.IsNullOrEmpty(dumpPath))
        {
            try
            {
                GdiPlusFlat.SavePremultipliedBgraToPng(_surface.Bits, canvasW, canvasH, dumpPath);
                if (_toyWindow?.Surface is { Width: > 0 } toy)
                    GdiPlusFlat.SavePremultipliedBgraToPng(toy.Bits, toy.Width, toy.Height, Path.ChangeExtension(dumpPath, ".toy.png"));
            }
            catch { }
        }

        // Count visible alpha pixels on first frames or periodically for smoke-test verification
        long frameNum = Interlocked.Increment(ref _framesRendered);
        if (frameNum <= 3 || (frameNum % 30) == 0)
        {
            Volatile.Write(ref _nonTransparentPixelsLastFrame, CountNonTransparentPixels(_surface.Bits, canvasW, canvasH));
            Volatile.Write(ref _lastCanvasW, canvasW);
            Volatile.Write(ref _lastCanvasH, canvasH);
            Volatile.Write(ref _observedExStyle, Win32Interop.GetWindowLongPtr(_hwnd, Win32Interop.GWL_EXSTYLE));
        }

        // 6. Commit atomically to DWM via UpdateLayeredWindow (handles negative multi-monitor coords natively)
        _surface.Commit(_hwnd, winX, winY, _alpha);
    }

    internal static double ComputeFeetDip(double displaySizeDip, double? hotspotAnchorY) =>
        displaySizeDip * Math.Clamp((hotspotAnchorY ?? 0.875) - 0.5, 0.15, 0.45);

    /// <summary>Mirror click poses dynamically ONLY when cursor is to the right of the pet (dx &gt; 4 DIP).</summary>
    internal static bool ResolveClickFlipX(double pointerDxDip) => pointerDxDip > 4.0;

    /// <summary>
    /// Asymmetric paw click-lunge envelope over 0..350ms:
    /// recoil wind-up (-0.12 at t=0.18) -&gt; snap forward to contact peak (1.0 at t=0.38..0.48) -&gt; quadratic ease back (0 at t=1.0).
    /// </summary>
    internal static double ComputeClickLunge(double elapsedMs)
    {
        if (elapsedMs <= 0.0 || elapsedMs >= 350.0) return 0.0;
        double t = elapsedMs / 350.0;
        if (t < 0.18)
        {
            double u = t / 0.18;
            return -0.12 * Math.Sin(u * Math.PI * 0.5);
        }
        if (t < 0.38)
        {
            double u = (t - 0.18) / 0.20;
            double s = u * u * (3.0 - 2.0 * u);
            return -0.12 + 1.12 * s;
        }
        if (t <= 0.48)
            return 1.0;
        double back = (t - 0.48) / 0.52;
        return (1.0 - back) * (1.0 - back);
    }

    /// <summary>
    /// Computes exact pointer-targeted click motion in DIP:
    /// - LMB/RMB (350ms): normalized vector lunge toward (pointerX, pointerY) capped &lt;= 0.45 * size.
    /// - MMB (both_paws, 550ms): coil crouch (0..14%) -&gt; parabolic airborne leap (14..40%, easeOutQuad onto target &lt;= 0.95 * size,
    ///   lift = 0.24 * size * sin(pi*u), apex at t=0.27) -&gt; slam hold on target (40..56%) -&gt; mini spring hop return (56..100%, lift = 0.09 * size * sin(pi*v)).
    /// </summary>
    internal static ClickMotionResult ComputeClickMotion(
        string stateId,
        double elapsedMs,
        double dxDip,
        double dyDip,
        double displaySizeDip)
    {
        double size = Math.Max(16.0, displaySizeDip);
        double dist = Math.Sqrt(dxDip * dxDip + dyDip * dyDip);

        if (stateId is PetStateIds.LeftPaw or PetStateIds.RightPaw)
        {
            double lunge = ComputeClickLunge(elapsedMs);
            if (lunge == 0.0 || dist <= 1e-6) return ClickMotionResult.None;
            double maxLen = 0.45 * size;
            double scale = dist > maxLen ? maxLen / dist : 1.0;
            return new ClickMotionResult(
                OffsetDipX: dxDip * scale * lunge,
                OffsetDipY: dyDip * scale * lunge,
                LiftDip: 0.0,
                ScaleX: 1.0,
                ScaleY: 1.0,
                IsAirborne: false);
        }

        if (stateId == PetStateIds.BothPaws)
        {
            if (elapsedMs <= 0.0 || elapsedMs >= 550.0) return ClickMotionResult.None;
            double t = elapsedMs / 550.0;
            double maxLen = 0.95 * size;
            double scale = dist > maxLen && dist > 1e-6 ? maxLen / dist : 1.0;
            double targetX = dxDip * scale;
            double targetY = dyDip * scale;

            if (t < 0.14)
            {
                // Coil crouch anticipation (0..14%)
                double u = t / 0.14;
                double s = Math.Sin(u * Math.PI * 0.5);
                double k = -0.14 * s;
                return new ClickMotionResult(
                    OffsetDipX: targetX * k,
                    OffsetDipY: targetY * k,
                    LiftDip: 0.0,
                    ScaleX: 1.0 + 0.12 * s,
                    ScaleY: 1.0 - 0.12 * s,
                    IsAirborne: false);
            }

            if (t < 0.40)
            {
                // Parabolic airborne leap (14..40%, apex at t=0.27 -> u=0.5)
                double u = (t - 0.14) / 0.26;
                double easeOutQuad = 1.0 - (1.0 - u) * (1.0 - u);
                double k = -0.14 + 1.14 * easeOutQuad;
                double lift = 0.24 * size * Math.Sin(Math.PI * u);
                double coilDecay = (1.0 - u) * (1.0 - u);
                double airStretch = 0.06 * Math.Sin(Math.PI * u);
                return new ClickMotionResult(
                    OffsetDipX: targetX * k,
                    OffsetDipY: targetY * k,
                    LiftDip: lift,
                    ScaleX: 1.0 + 0.12 * coilDecay - airStretch * 0.8,
                    ScaleY: 1.0 - 0.12 * coilDecay + airStretch,
                    IsAirborne: lift > 0.25);
            }

            if (t <= 0.56)
            {
                // Double-paw slam touchdown hold on exact target (40..56%)
                return new ClickMotionResult(
                    OffsetDipX: targetX,
                    OffsetDipY: targetY,
                    LiftDip: 0.0,
                    ScaleX: 1.0,
                    ScaleY: 1.0,
                    IsAirborne: false);
            }

            // Mini spring hop return (56..100%)
            double v = (t - 0.56) / 0.44;
            double easeBack = 1.0 - (v * v * (3.0 - 2.0 * v));
            double returnLift = 0.09 * size * Math.Sin(Math.PI * v);
            return new ClickMotionResult(
                OffsetDipX: targetX * easeBack,
                OffsetDipY: targetY * easeBack,
                LiftDip: returnLift,
                ScaleX: 1.0,
                ScaleY: 1.0,
                IsAirborne: returnLift > 0.25);
        }

        return ClickMotionResult.None;
    }

    private void StepToy(double dtMs, LoadedSkin skin, Win32Interop.POINT pointer, bool leftHeld, double compOffX, double compOffY, double feetDip)
    {
        if (_toyWindow?.TakeGrab() == true)
            _toy.Grab();
        if (_toyWindow?.PutAwayAsked == true || skin.PropBitmap is null)
            _toy.PutAway();

        ToyBounds bounds = default;
        if (_toy.Present)
        {
            var at = new Win32Interop.POINT { X = (int)Math.Round(_toy.X), Y = (int)Math.Round(_toy.Y) };
            _toyUnit = _input.DpiScaleAt(at);
            bounds = _input.WorkAreaAt(at);
            _toyRadius = Math.Max(12.0, (skin.Manifest.Prop?.DisplaySizePx ?? 0) / 2.0 * _displaySizeDip / 64.0) * _toyUnit;
        }
        _toyNow = _toy.Update(new ToyInput(
            dtMs, _toyUnit, _displaySizeDip * _toyUnit, _toyRadius, pointer.X, pointer.Y, leftHeld || _toyWindow?.Pressed == true,
            _physics.X, _physics.Y - feetDip * _toyUnit, compOffX * _toyUnit, (compOffY - feetDip) * _toyUnit,
            !_replaceMode && !_settings.ReducedMotion, bounds));
    }

    private void DrawToy(LoadedSkin skin)
    {
        _toyDrawn = false;
        if (_toy.Present)
        {
            _toyWindow ??= new ToyWindow(_captureHidden);
            _toyDrawn = _toyWindow.Draw(skin.PropBitmap!, _toyNow.X, _toyNow.Y, _toyNow.Spin, _toyRadius, _toyUnit, _alpha);
        }
        else if (_toyWindow is not null)
        {
            _toyWindow.Dispose();
            _toyWindow = null;
        }
    }

    /// <summary>Let go after a hold with the pointer barely moving: the pet walks over instead of sliding.</summary>
    private StateSnapshot StepAfterHold(StateSnapshot snap, double dx, double dy)
    {
        double gap = Math.Sqrt(dx * dx + dy * dy) / _displaySizeDip;
        // The smoothed speed is still high when the pointer has just stopped: no motion follows to make the pet walk.
        if (gap < 0.25 || (_act.Speed > 60.0 && !_pointerStill) || snap.State is not (PetStateIds.Idle or PetStateIds.Sit or PetStateIds.LieDown))
            return snap;
        snap = _stateMachine.Step(StateMachineEvent.ForceState(
            gap > 3.0 ? PetStateIds.Run : PetStateIds.Walk, 0, StateMachine.DirectionFromDelta(dx, dy), 260));
        PlayCueIfPresent(snap.Sound);
        _act = _act with { Act = null };   // a ritual chosen this very frame would flash for one frame
        return snap;
    }

    private void StopExitedLongSounds(string currentState, string? currentAct, LoadedSkin skin)
    {
        if (!string.Equals(_lastAudioState, currentState, StringComparison.Ordinal))
        {
            if (_lastAudioState is PetStateIds.Sleep or PetStateIds.PurrTurn or PetStateIds.Loading
                or PetStateIds.Roll or PetStateIds.SpinFall or PetStateIds.DragToy &&
                StateMachine.States.TryGetValue(_lastAudioState, out var prevDef) &&
                !string.IsNullOrEmpty(prevDef.EntrySound))
            {
                _soundEngine.StopCue(prevDef.EntrySound);
            }
            _lastAudioState = currentState;
        }

        if (!string.Equals(_lastAudioAct, currentAct, StringComparison.Ordinal))
        {
            if (!string.IsNullOrEmpty(_lastAudioAct) &&
                skin.Manifest.Acts.TryGetValue(_lastAudioAct, out var prevAct) &&
                !string.IsNullOrEmpty(prevAct.Sound))
            {
                _soundEngine.StopCue(prevAct.Sound);
            }
            _lastAudioAct = currentAct;
        }
    }

    private void PlayCueIfPresent(string? cue)
    {
        // Hidden behind a full-screen app: no sound from a pet nobody sees
        if (!string.IsNullOrEmpty(cue) && TargetAlpha() > 0.0)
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
            long flushStart = Stopwatch.GetTimestamp();
            int hr = Win32Interop.DwmFlush();
            double flushMs = (Stopwatch.GetTimestamp() - flushStart) * 1000.0 / Stopwatch.Frequency;
            if (hr == 0 && flushMs >= 0.5)
            {
                // The call really waited for VSync, whatever the refresh rate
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
            if (remaining >= 2.0)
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

    private void PumpWindowMessages()
    {
        while (Win32Interop.PeekMessageW(out var msg, IntPtr.Zero, 0, 0, Win32Interop.PM_REMOVE))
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
