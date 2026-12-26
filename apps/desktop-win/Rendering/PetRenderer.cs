using System.Runtime.InteropServices;
using MyCursorPet.Core;
using MyCursorPet.Native;
using MyCursorPet.Skin;

namespace MyCursorPet.Rendering;

/// <summary>
/// Render-time click displacement, airborne leap lift, and anticipation squash computed in DIP.
/// </summary>
public readonly record struct ClickMotionResult(
    double OffsetDipX,
    double OffsetDipY,
    double LiftDip,
    double ScaleX,
    double ScaleY,
    bool IsAirborne)
{
    public static ClickMotionResult None => new(0.0, 0.0, 0.0, 1.0, 1.0, false);
}

/// <summary>
/// Per-frame visual motion context passed from OverlayWindow to PetRenderer (0 heap allocations).
/// </summary>
public readonly record struct MotionFrameContext(
    bool CompanionMode,
    double PointerDxDip,
    double PointerDyDip,
    bool HasPointerCanvas,
    float PointerCanvasX,
    float PointerCanvasY,
    bool ClickFlipX,
    double WheelDeltaY,
    double WheelAbsDelta,
    ClickMotionResult ClickMotion)
{
    public static MotionFrameContext Default => new(
        CompanionMode: true,
        PointerDxDip: -30.0,
        PointerDyDip: -28.0,
        HasPointerCanvas: false,
        PointerCanvasX: 0f,
        PointerCanvasY: 0f,
        ClickFlipX: false,
        WheelDeltaY: 0.0,
        WheelAbsDelta: 0.0,
        ClickMotion: ClickMotionResult.None);
}

internal readonly record struct RollStepResult(
    bool VisualRollActive,
    double VisualAngleDeg,
    int Dir,
    double ElapsedMs,
    double TuckScaleX,
    double TuckScaleY,
    bool LandedUpright);

/// <summary>
/// Elastic visual scroll-roll controller with smooth angular velocity (tau=70ms),
/// 110ms entry tuck squash, and guaranteed upright finish-out crossing 324 deg (or 36 deg in reverse)
/// even after StateMachine's 450ms roll hold exits.
/// </summary>
internal struct RollMotionController
{
    private bool _rollActive;
    private double _rollPhase;
    private double _rollVelDeg;
    private int _rollDir;
    private double _rollTurns;
    private double _rollQuietMs;
    private double _rollBlendIn;
    private bool _rollFinishOut;
    private double _rollRatePxPerSec;
    private double _rollElapsedMs;
    private double _rollFinishElapsedMs;
    private bool _rollSmCompleted;
    private string? _lastSmState;
    private double _lastSmRollDeg;
    private double _lastSmElapsedMs;

    public readonly bool IsActive => _rollActive;
    public readonly bool IsFinishOut => _rollFinishOut;
    public readonly bool IsSmRollCompleted => _rollSmCompleted;
    public readonly double Phase => _rollPhase;
    public readonly double VelocityDegPerSec => _rollVelDeg;
    public readonly double TotalTurns => _rollTurns;
    public readonly double VisualAngleDeg => NormalizeDeg(_rollPhase * 360.0);

    public void Reset()
    {
        _rollActive = false;
        _rollPhase = 0.0;
        _rollVelDeg = 0.0;
        _rollDir = 1;
        _rollTurns = 0.0;
        _rollQuietMs = 0.0;
        _rollBlendIn = 0.0;
        _rollFinishOut = false;
        _rollRatePxPerSec = 0.0;
        _rollElapsedMs = 0.0;
        _rollFinishElapsedMs = 0.0;
        _rollSmCompleted = false;
        _lastSmState = null;
        _lastSmRollDeg = 0.0;
        _lastSmElapsedMs = 0.0;
    }

    public RollStepResult Step(
        string smState,
        double smRollDeg,
        int smRollDir,
        double smElapsedMs,
        double wheelDeltaY,
        double wheelAbsDelta,
        double speedDipPerSec,
        bool reducedMotion,
        bool interruptedByAct,
        double dtMs)
    {
        double safeDtMs = Math.Max(0.0, dtMs);
        double dtSec = safeDtMs / 1000.0;

        if (reducedMotion || interruptedByAct)
        {
            CancelVisualRoll(smState, smRollDeg, smElapsedMs, clearSmCompleted: true);
            return new RollStepResult(false, 0.0, _rollDir == 0 ? 1 : _rollDir, 0.0, 1.0, 1.0, false);
        }

        // Any active non-roll, non-idle state (clicks, walk/run, shake, drag, voice, sit/sleep, etc.) cancels finish-out immediately.
        if (smState != PetStateIds.Roll && smState != PetStateIds.Idle)
        {
            CancelVisualRoll(smState, smRollDeg, smElapsedMs, clearSmCompleted: true);
            return new RollStepResult(false, 0.0, _rollDir == 0 ? 1 : _rollDir, 0.0, 1.0, 1.0, false);
        }

        if (smState == PetStateIds.Idle)
        {
            _rollSmCompleted = false;
            if (_rollActive && speedDipPerSec > 180.0)
            {
                CancelVisualRoll(smState, smRollDeg, smElapsedMs, clearSmCompleted: true);
                return new RollStepResult(false, 0.0, _rollDir == 0 ? 1 : _rollDir, 0.0, 1.0, 1.0, false);
            }
        }

        // Detect scroll input from raw wheel events OR StateMachine roll transitions/updates.
        bool hasRawWheel = wheelAbsDelta > 1e-6;
        bool smEnteredRoll = smState == PetStateIds.Roll && !string.Equals(_lastSmState, PetStateIds.Roll, StringComparison.Ordinal);
        bool smRollRestarted = smState == PetStateIds.Roll &&
                               string.Equals(_lastSmState, PetStateIds.Roll, StringComparison.Ordinal) &&
                               smElapsedMs < _lastSmElapsedMs - 1e-6;
        double smAngleDelta = NormalizeDeg(smRollDeg - _lastSmRollDeg);
        bool smAngleMoved = smState == PetStateIds.Roll && smAngleDelta > 1e-3 && smAngleDelta < 359.999;
        bool scrollImpulse = hasRawWheel || smEnteredRoll || smRollRestarted || smAngleMoved;

        double impulsePx = 0.0;
        int impulseDir = _rollDir != 0 ? _rollDir : 1;
        if (hasRawWheel)
        {
            impulsePx = wheelAbsDelta;
            impulseDir = wheelDeltaY > 0.0 ? 1 : (wheelDeltaY < 0.0 ? -1 : (smRollDir != 0 ? smRollDir : impulseDir));
        }
        else if (scrollImpulse)
        {
            double turned = smRollDir < 0 && smAngleDelta > 0.0 ? 360.0 - smAngleDelta : smAngleDelta;
            impulsePx = turned > 1e-3 ? turned / StateMachine.DegPerWheelUnit : 120.0;
            impulseDir = smRollDir != 0 ? smRollDir : impulseDir;
        }

        _lastSmState = smState;
        _lastSmRollDeg = smRollDeg;
        _lastSmElapsedMs = smElapsedMs;

        // Continuous-time exponential rate estimator (tau = 140ms)
        _rollRatePxPerSec *= Math.Exp(-dtSec / 0.140);

        if (scrollImpulse)
        {
            _rollRatePxPerSec = Math.Min(12000.0, _rollRatePxPerSec + impulsePx / 0.140);
            _rollDir = impulseDir;
            _rollQuietMs = 0.0;
            _rollFinishOut = false;
            _rollFinishElapsedMs = 0.0;
            _rollSmCompleted = false;

            if (!_rollActive)
            {
                _rollActive = true;
                _rollPhase = 0.0;
                _rollTurns = 0.0;
                _rollBlendIn = 0.0;
                _rollElapsedMs = 0.0;
                _rollVelDeg = 0.0;
            }
        }

        if (!_rollActive)
            return new RollStepResult(false, 0.0, _rollDir == 0 ? 1 : _rollDir, 0.0, 1.0, 1.0, false);

        if (!scrollImpulse)
            _rollQuietMs += safeDtMs;
        _rollBlendIn += safeDtMs;
        _rollElapsedMs += safeDtMs;

        if (_rollQuietMs >= 160.0)
            _rollFinishOut = true;

        double targetVelDeg;
        if (!_rollFinishOut)
        {
            double s = Smoothstep(250.0, 4500.0, _rollRatePxPerSec);
            targetVelDeg = _rollDir * (414.0 + (1080.0 - 414.0) * s);
        }
        else
        {
            _rollFinishElapsedMs += safeDtMs;
            int finishDir = Math.Abs(_rollVelDeg) > 10.0 ? Math.Sign(_rollVelDeg) : (_rollDir != 0 ? _rollDir : 1);
            targetVelDeg = finishDir * Math.Max(Math.Abs(_rollVelDeg), 1188.0);
        }

        // Smooth angular velocity (tau = 70ms)
        _rollVelDeg += (targetVelDeg - _rollVelDeg) * (1.0 - Math.Exp(-dtSec / 0.070));

        double prevPhase = _rollPhase;
        double dPhase = (_rollVelDeg / 360.0) * dtSec;
        _rollPhase += dPhase;
        _rollTurns += Math.Abs(dPhase);

        if (_rollFinishOut)
        {
            // Forward spin exits crossing 0.90 (324 deg -> approaching 360/0 upright);
            // Reverse spin exits symmetrically crossing 0.10 (36 deg -> approaching 0 upright).
            double upThreshold = _rollVelDeg >= 0.0 ? 0.90 : 0.10;
            bool crossedUpright = Math.Floor(prevPhase - upThreshold) != Math.Floor(_rollPhase - upThreshold);
            if ((_rollTurns >= 0.60 && crossedUpright) || _rollFinishElapsedMs >= 1500.0)
            {
                if (_rollFinishElapsedMs >= 1500.0 && !crossedUpright)
                    _rollPhase = Math.Round(_rollPhase);
                double exitAngle = NormalizeDeg(_rollPhase * 360.0);
                int exitDir = _rollDir != 0 ? _rollDir : 1;
                double exitElapsed = _rollElapsedMs;
                _rollActive = false;
                _rollFinishOut = false;
                _rollVelDeg = 0.0;
                _rollRatePxPerSec = 0.0;
                _rollFinishElapsedMs = 0.0;
                _rollSmCompleted = smState == PetStateIds.Roll;
                return new RollStepResult(false, exitAngle, exitDir, exitElapsed, 1.0, 1.0, LandedUpright: true);
            }
        }

        double tuckScaleX = 1.0;
        double tuckScaleY = 1.0;
        if (_rollBlendIn < 110.0)
        {
            double u = Math.Clamp(_rollBlendIn / 110.0, 0.0, 1.0);
            double sinU = Math.Sin(Math.PI * u);
            tuckScaleY = 1.0 - 0.14 * sinU;
            tuckScaleX = 1.0 + 0.12 * sinU;
        }

        return new RollStepResult(
            VisualRollActive: true,
            VisualAngleDeg: NormalizeDeg(_rollPhase * 360.0),
            Dir: _rollDir != 0 ? _rollDir : 1,
            ElapsedMs: _rollElapsedMs,
            TuckScaleX: tuckScaleX,
            TuckScaleY: tuckScaleY,
            LandedUpright: false);
    }

    private void CancelVisualRoll(string smState, double smRollDeg, double smElapsedMs, bool clearSmCompleted)
    {
        _rollActive = false;
        _rollFinishOut = false;
        _rollVelDeg = 0.0;
        _rollRatePxPerSec = 0.0;
        _rollFinishElapsedMs = 0.0;
        if (clearSmCompleted) _rollSmCompleted = false;
        _lastSmState = smState;
        _lastSmRollDeg = smRollDeg;
        _lastSmElapsedMs = smElapsedMs;
    }

    private static double Smoothstep(double edge0, double edge1, double x)
    {
        double t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    private static double NormalizeDeg(double deg) => ((deg % 360.0) + 360.0) % 360.0;
}

/// <summary>
/// Renders premultiplied 32-bit ARGB pet frames directly via native GDI+ Flat API (`gdiplus.dll`).
/// Supports Atlas sprite sheets (with 5-view mirroring), 2.5D Rig evaluation, Phase-0 PNGs,
/// fallback vector bunny, draggable prop, comic speech bubbles, and animated particle effects.
/// </summary>
public sealed unsafe class PetRenderer : IDisposable
{
    private const int ColorAdjustTypeBitmap = 1;
    private const int ColorMatrixFlagsDefault = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct GdipColorMatrix
    {
        public float M00, M01, M02, M03, M04;
        public float M10, M11, M12, M13, M14;
        public float M20, M21, M22, M23, M24;
        public float M30, M31, M32, M33, M34;
        public float M40, M41, M42, M43, M44;

        public static GdipColorMatrix CreateAlpha(float alpha) => new()
        {
            M00 = 1f, M11 = 1f, M22 = 1f, M33 = alpha, M44 = 1f
        };
    }

    [DllImport("gdiplus.dll")]
    private static extern int GdipCreateImageAttributes(out IntPtr imageattr);

    [DllImport("gdiplus.dll")]
    private static extern int GdipDisposeImageAttributes(IntPtr imageattr);

    [DllImport("gdiplus.dll")]
    private static extern int GdipSetImageAttributesColorMatrix(
        IntPtr imageattr,
        int type,
        int enableFlag,
        ref GdipColorMatrix colorMatrix,
        IntPtr grayMatrix,
        int flags);

    private struct CachedAtlasFrame
    {
        public bool Valid;
        public LoadedSkin? Skin;
        public PArgbImage? AtlasBitmap;
        public string ClipId;
        public string ViewKey;
        public float SrcX, SrcY, SrcW, SrcH;
        public float DstX, DstY, DstW, DstH;
        public float SpinX, SpinY;
        public bool FlipX;
        public bool Is2DRoll;
        public float RollDeg;
    }

    private readonly RigEvaluator _rigEvaluator = new();
    private IntPtr _segoeFamily;
    private IntPtr _centerFormat;
    private IntPtr _crossfadeImgAttrs;
    private bool _disposed;

    private string _lastState = PetStateIds.Idle;
    private double _lastStateElapsedMs;
    private int _speechLineIndex;
    private double _globalTimeSec;

    // Clean-room runtime motion polish (all gated off under ReducedMotion)
    private string _visualDir = PetDirections.SW;
    private bool _visualDirInitialized;
    private double _turnStepTimerMs;
    private bool _lastEffectiveFlipX;
    private double _flipSqueezeMs;
    private double _bankDeg;
    private double _vxLag;
    private double _squashPos;
    private double _squashVel;
    private bool _pawContactKicked;
    private bool _wasLeaping;

    // Zero-RAM atlas crossfade state (caches rect + bitmap reference only; 0 extra DIBs)
    private CachedAtlasFrame _lastDrawnFrame;
    private CachedAtlasFrame _crossfadeFrom;
    private double _crossfadeElapsedMs;
    private double _crossfadeDurationMs;

    public static (int CanvasW, int CanvasH, float AnchorX, float AnchorY) ComputeCanvasMetrics(int displaySizeDip, double dpiScale)
    {
        float petPx = Math.Max(32f, (float)(displaySizeDip * dpiScale));
        int canvasW = Math.Max(112, (int)Math.Ceiling(petPx * 2.4f));
        int canvasH = Math.Max(104, (int)Math.Ceiling(petPx * 2.05f));
        if ((canvasW & 1) != 0) canvasW++;
        if ((canvasH & 1) != 0) canvasH++;
        return (canvasW, canvasH, canvasW * 0.5f, canvasH * 0.86f);
    }

    /// <summary>
    /// Computes natural sprite-atlas playback FPS (parity with macOS SkinLoader.resolvePlaybackFps):
    /// sheet animations honor their authored fps; mode="rig" animations authored at 60 FPS for bone
    /// interpolation are paced smoothly across their 4-8 baked atlas keyframes instead of strobing.
    /// </summary>
    public static double ResolvePlaybackFps(string stateId, AnimationSpec? animSpec, int frameCount, bool loop)
    {
        double rawFps = animSpec?.Fps is > 0 ? animSpec.Fps : 12.0;
        if (!string.Equals(animSpec?.Mode, "rig", StringComparison.OrdinalIgnoreCase) || rawFps <= 24.0 || frameCount <= 1)
            return Math.Clamp(rawFps, 1.0, 60.0);

        if (!loop && StateMachine.States.TryGetValue(stateId, out var def) && def.DefaultDurationMs is > 0.0)
            return Math.Max(2.0, frameCount / (def.DefaultDurationMs.Value / 1000.0));

        return stateId switch
        {
            PetStateIds.Idle or PetStateIds.Sit or PetStateIds.LieDown or PetStateIds.Sleep => Math.Min(rawFps, 6.0),
            PetStateIds.Run => Math.Min(rawFps, 15.0),
            _ => Math.Min(rawFps, 12.0)
        };
    }

    /// <summary>Continuous normalized stride phase in [0, 1), preserved across walk &lt;-&gt; run with zero floor skating.</summary>
    private double _gaitPhase;

    /// <summary>Elastic scroll-roll controller with smooth velocity and guaranteed upright finish-out.</summary>
    private RollMotionController _roll;

    /// <summary>True while visual roll finish-out, crossfade, inertial lean, or landing squash still needs 60fps pacing.</summary>
    internal bool IsVisualMotionActive =>
        _roll.IsActive ||
        _crossfadeDurationMs > 0.0 ||
        Math.Abs(_vxLag) > 2.0 ||
        Math.Abs(_squashPos) > 0.002 ||
        Math.Abs(_squashVel) > 0.02;

    internal static bool IsGaitState(string stateId) =>
        stateId is PetStateIds.Walk or PetStateIds.Run or PetStateIds.DragToy;

    /// <summary>
    /// Advances normalized distance-coupled stride phase [0, 1) without treadmill floor skating or
    /// walk &lt;-&gt; run phase resets, easing gently toward grounded stance (0.0 or 0.5) on stop.
    /// </summary>
    internal static double StepGaitPhase(double currentPhase, string stateId, double speedDipPerSec, double displaySizeDip, double dtMs)
    {
        double dtSec = Math.Max(0.0, dtMs) / 1000.0;
        double phase = currentPhase - Math.Floor(currentPhase);
        if (dtSec <= 0.0) return phase;

        double size = Math.Max(16.0, displaySizeDip);
        if (IsGaitState(stateId))
        {
            double strideFactor = stateId == PetStateIds.Run ? 2.55 : 1.40;
            double rawCycPerSec = Math.Max(0.0, speedDipPerSec) / (strideFactor * size);
            double cycPerSec = stateId == PetStateIds.Run
                ? Math.Clamp(rawCycPerSec, 1.5, 4.6)
                : Math.Clamp(rawCycPerSec, 0.0, 3.5);
            double next = phase + cycPerSec * dtSec;
            return next - Math.Floor(next);
        }

        // Coast smoothly to nearest grounded stance (0.0 or 0.5) so re-starting stride never pops.
        double target = (phase >= 0.25 && phase < 0.75) ? 0.5 : (phase >= 0.75 ? 1.0 : 0.0);
        double eased = phase + (target - phase) * (1.0 - Math.Exp(-dtSec / 0.070));
        if (Math.Abs(target - eased) < 0.004)
            eased = target;
        return eased - Math.Floor(eased);
    }

    /// <summary>
    /// Computes velocity-lag inertial braking/acceleration lean clamped to [-5, +5] deg.
    /// </summary>
    internal static double ComputeInertialBrakeLeanDeg(ref double vxLag, double vxDipPerSec, double dtMs)
    {
        double dtSec = Math.Max(0.0, dtMs) / 1000.0;
        if (dtSec > 0.0)
            vxLag += (vxDipPerSec - vxLag) * (1.0 - Math.Exp(-dtSec / 0.055));
        if (Math.Abs(vxDipPerSec) < 0.5 && Math.Abs(vxLag) < 0.5)
            vxLag = 0.0;
        return Math.Clamp((vxDipPerSec - vxLag) * 0.012, -5.0, 5.0);
    }

    /// <summary>
    /// Companion mode settles facing the cursor (SW by default, SE if cursor is right of pet &gt; 4 DIP);
    /// Replace mode preserves standard viewer-facing TurnTowardViewer behavior.
    /// </summary>
    internal static string ResolveIdleRestingDirection(string smDirection, double idleElapsedMs, bool companionMode, double pointerDxDip)
    {
        if (!companionMode)
            return PetDirections.TurnTowardViewer(smDirection, idleElapsedMs);

        string target = pointerDxDip > 4.0 ? PetDirections.SE : PetDirections.SW;
        if (string.Equals(smDirection, PetDirections.S, StringComparison.Ordinal) ||
            string.Equals(smDirection, target, StringComparison.Ordinal))
            return target;

        int steps = (int)Math.Floor((idleElapsedMs - 350.0) / 90.0) + 1;
        if (steps <= 0)
            return smDirection;

        string cur = smDirection;
        for (int i = 0; i < steps && !string.Equals(cur, target, StringComparison.Ordinal); i++)
            cur = StepFrontPassDirection(cur, target);
        return cur;
    }

    /// <summary>Resolves crossfade duration in [70..110]ms for clip and view transitions.</summary>
    internal static double ResolveCrossfadeDurationMs(string prevClip, string curClip, string prevView, string curView)
    {
        if (string.Equals(prevClip, curClip, StringComparison.Ordinal))
            return 70.0;
        if (string.Equals(prevClip, PetStateIds.Roll, StringComparison.Ordinal) ||
            string.Equals(curClip, PetStateIds.Roll, StringComparison.Ordinal))
            return 95.0;
        if (prevClip is PetStateIds.Sit or PetStateIds.LieDown or PetStateIds.Sleep ||
            curClip is PetStateIds.Sit or PetStateIds.LieDown or PetStateIds.Sleep)
            return 110.0;
        return 75.0;
    }

    /// <summary>Draws a bitmap region with alpha modulation via GDI+ Flat ImageAttributes ColorMatrix (0 extra DIBs).</summary>
    internal static bool TryDrawBitmapWithAlpha(
        IntPtr gp,
        IntPtr nativeBitmap,
        float dstX, float dstY, float dstW, float dstH,
        float srcX, float srcY, float srcW, float srcH,
        float alpha,
        ref IntPtr reusableImgAttrs)
    {
        IntPtr attrs = IntPtr.Zero;
        if (alpha < 0.995f)
        {
            if (reusableImgAttrs == IntPtr.Zero)
                GdipCreateImageAttributes(out reusableImgAttrs);
            if (reusableImgAttrs != IntPtr.Zero)
            {
                var cm = GdipColorMatrix.CreateAlpha(Math.Clamp(alpha, 0f, 1f));
                if (GdipSetImageAttributesColorMatrix(
                        reusableImgAttrs, ColorAdjustTypeBitmap, 1, ref cm, IntPtr.Zero, ColorMatrixFlagsDefault) == 0)
                    attrs = reusableImgAttrs;
            }
        }

        return GdiPlusFlat.GdipDrawImageRectRect(
            gp,
            nativeBitmap,
            dstX, dstY, dstW, dstH,
            srcX, srcY, srcW, srcH,
            GdiPlusFlat.UnitPixel,
            attrs, IntPtr.Zero, IntPtr.Zero) == 0;
    }

    public void ResetRig()
    {
        _rigEvaluator.Reset();
        _visualDir = PetDirections.SW;
        _visualDirInitialized = false;
        _turnStepTimerMs = 0.0;
        _lastEffectiveFlipX = false;
        _flipSqueezeMs = 0.0;
        _bankDeg = 0.0;
        _vxLag = 0.0;
        _squashPos = 0.0;
        _squashVel = 0.0;
        _pawContactKicked = false;
        _wasLeaping = false;
        _gaitPhase = 0.0;
        _roll.Reset();
        _lastDrawnFrame = default;
        _crossfadeFrom = default;
        _crossfadeElapsedMs = 0.0;
        _crossfadeDurationMs = 0.0;
        _lastState = PetStateIds.Idle;
        _lastStateElapsedMs = 0.0;
    }

    /// <summary>
    /// Steps `current` one 45° sector closer to `target` preferring the front-pass arc (through S)
    /// when reversing horizontally so the pet turns through the viewer-facing side instead of snapping.
    /// </summary>
    internal static string StepFrontPassDirection(string current, string target)
    {
        if (string.Equals(current, target, StringComparison.Ordinal)) return target;
        int cur = Array.IndexOf(PetDirections.Ordered8, current);
        int dst = Array.IndexOf(PetDirections.Ordered8, target);
        if (cur < 0 || dst < 0) return target;
        int cw = (dst - cur + 8) % 8;
        int ccw = (cur - dst + 8) % 8;
        if (cw == 1 || ccw == 1) return target;

        // Pick shorter arc; on 180° reversal (cw == 4) or horizontal cross (W<->E, NW<->NE),
        // steer through S (index 0) so the face stays visible to the viewer.
        int step;
        if (cw == 4)
            step = cur <= 3 ? -1 : 1; // SW(1)/W(2)/NW(3) step down toward S(0); NE(5)/E(6)/SE(7) step up toward 8=S(0)
        else
            step = cw < ccw ? 1 : -1;

        return PetDirections.Ordered8[(cur + step + 8) % 8];
    }

    /// <summary>Maps continuous roll angle (degrees) directly onto a 3D somersault frame sequence.</summary>
    internal static int ResolveRollFrameIndex(double rollAngleDeg, int frameCount)
    {
        if (frameCount <= 1) return 0;
        double norm = ((rollAngleDeg % 360.0) + 360.0) % 360.0;
        int idx = (int)Math.Floor(norm / 360.0 * frameCount) % frameCount;
        return Math.Clamp(idx, 0, frameCount - 1);
    }

    private void EnsureTextResources()
    {
        if (_segoeFamily == IntPtr.Zero)
            GdiPlusFlat.GdipCreateFontFamilyFromName("Segoe UI", IntPtr.Zero, out _segoeFamily);
        if (_centerFormat == IntPtr.Zero && GdiPlusFlat.GdipCreateStringFormat(0, 0, out _centerFormat) == 0)
        {
            GdiPlusFlat.GdipSetStringFormatAlign(_centerFormat, GdiPlusFlat.StringAlignmentCenter);
            GdiPlusFlat.GdipSetStringFormatLineAlign(_centerFormat, GdiPlusFlat.StringAlignmentCenter);
            GdiPlusFlat.GdipSetStringFormatTrimming(_centerFormat, GdiPlusFlat.StringTrimmingEllipsisCharacter);
        }
    }

    public void RenderFrame(
        IntPtr gp,
        int canvasW,
        int canvasH,
        LoadedSkin skin,
        StateSnapshot snapshot,
        int displaySizeDip,
        double dpiScale,
        string language,
        double dtMs,
        double velDipX,
        double velDipY,
        ActOutput act = default,
        float scaleMultiplier = 1.0f) =>
        RenderFrame(gp, canvasW, canvasH, skin, snapshot, displaySizeDip, dpiScale, language, dtMs, velDipX, velDipY, act, scaleMultiplier, MotionFrameContext.Default);

    public void RenderFrame(
        IntPtr gp,
        int canvasW,
        int canvasH,
        LoadedSkin skin,
        StateSnapshot snapshot,
        int displaySizeDip,
        double dpiScale,
        string language,
        double dtMs,
        double velDipX,
        double velDipY,
        ActOutput act,
        float scaleMultiplier,
        MotionFrameContext motion)
    {
        double safeDtMs = Math.Max(0.0, dtMs);
        _globalTimeSec += safeDtMs / 1000.0;
        double speedDipPerSec = Math.Sqrt(velDipX * velDipX + velDipY * velDipY);

        // 1. Elastic Scroll-Roll with Upright Finish-Out (runs independently of StateMachine's 450ms roll hold)
        var rollStep = _roll.Step(
            snapshot.State,
            snapshot.RollAngleDeg,
            snapshot.RollDirection,
            snapshot.StateElapsedMs,
            motion.WheelDeltaY,
            motion.WheelAbsDelta,
            speedDipPerSec,
            snapshot.ReducedMotion,
            interruptedByAct: act.Act is not null,
            safeDtMs);

        if (rollStep.LandedUpright && !snapshot.ReducedMotion)
            _squashVel -= 3.2;

        if (rollStep.VisualRollActive)
        {
            snapshot = snapshot with
            {
                State = PetStateIds.Roll,
                StateElapsedMs = rollStep.ElapsedMs,
                RollAngleDeg = rollStep.VisualAngleDeg,
                RollDirection = rollStep.Dir,
                Effect = "none"
            };
        }
        else if (snapshot.State == PetStateIds.Roll && _roll.IsSmRollCompleted && !snapshot.ReducedMotion)
        {
            // Upright finish-out completed before StateMachine's 450ms roll hold expired: transition cleanly into idle!
            snapshot = snapshot with
            {
                State = PetStateIds.Idle,
                StateElapsedMs = 0.0,
                Effect = "none"
            };
        }

        // 2. Continuous Distance-Coupled Stride Phase (preserved across walk <-> run, zero 0.6 floor)
        if (snapshot.ReducedMotion)
            _gaitPhase = 0.0;
        else
            _gaitPhase = StepGaitPhase(_gaitPhase, snapshot.State, speedDipPerSec, displaySizeDip, safeDtMs);

        // 3. Companion resting orientation defaults to SW (facing pointer) after settling
        if (snapshot.State == PetStateIds.Idle)
        {
            string facing = snapshot.ReducedMotion
                ? (motion.CompanionMode ? (motion.PointerDxDip > 4.0 ? PetDirections.SE : PetDirections.SW) : PetDirections.S)
                : ResolveIdleRestingDirection(snapshot.Direction, snapshot.StateElapsedMs, motion.CompanionMode, motion.PointerDxDip);
            var (view, flip) = PetDirections.ResolveCanonical(facing);
            snapshot = snapshot with { Direction = facing, CanonicalView = view, FlipX = flip };
        }

        bool isClickState = snapshot.State is PetStateIds.LeftPaw or PetStateIds.RightPaw or PetStateIds.BothPaws;
        bool stateRestarted = isClickState && snapshot.State == _lastState && snapshot.StateElapsedMs < _lastStateElapsedMs - 1e-6;

        if (snapshot.State != _lastState || stateRestarted)
        {
            if (snapshot.Effect == "speech_bubble")
                _speechLineIndex++;
            if (!snapshot.ReducedMotion)
            {
                if (snapshot.State == PetStateIds.Idle && _lastState is PetStateIds.Walk or PetStateIds.Run)
                    _squashVel -= 2.2;
                else if (snapshot.State is PetStateIds.WakeUp or PetStateIds.Stretch)
                    _squashVel += 3.6;
            }
            _pawContactKicked = false;
            _lastState = snapshot.State;
        }
        _lastStateElapsedMs = snapshot.StateElapsedMs;

        // Kick squash spring at exact contact: LMB/RMB at t=0.38 (133ms), MMB double-paw slam at t=0.40 (220ms, -4.2!)
        if (!snapshot.ReducedMotion)
        {
            if (!_pawContactKicked && isClickState)
            {
                double contactMs = snapshot.State == PetStateIds.BothPaws ? 220.0 : 133.0;
                if (snapshot.StateElapsedMs >= contactMs)
                {
                    _pawContactKicked = true;
                    _squashVel += snapshot.State == PetStateIds.BothPaws ? -4.2 : 2.6;
                }
            }
            bool leapingNow = act.Leap is not null;
            if (_wasLeaping && !leapingNow)
                _squashVel -= 3.2;
            _wasLeaping = leapingNow;
        }
        else
        {
            _wasLeaping = false;
        }

        // Front-pass 45ms direction turn smoothing on directional animations (disabled under ReducedMotion)
        skin.Manifest.Animations.TryGetValue(snapshot.State, out var stateAnimSpec);
        if (!_visualDirInitialized)
        {
            _visualDir = snapshot.Direction;
            _visualDirInitialized = true;
            _turnStepTimerMs = 0.0;
        }
        if (act.Act is null && !snapshot.ReducedMotion && !isClickState && (stateAnimSpec?.Directional ?? false))
        {
            if (!string.Equals(_visualDir, snapshot.Direction, StringComparison.Ordinal))
            {
                _turnStepTimerMs += safeDtMs;
                while (_turnStepTimerMs >= 45.0 && !string.Equals(_visualDir, snapshot.Direction, StringComparison.Ordinal))
                {
                    _visualDir = StepFrontPassDirection(_visualDir, snapshot.Direction);
                    _turnStepTimerMs -= 45.0;
                }
                if (string.Equals(_visualDir, snapshot.Direction, StringComparison.Ordinal))
                    _turnStepTimerMs = 0.0;
            }
            else
            {
                _turnStepTimerMs = 0.0;
            }
            var (vView, vFlip) = PetDirections.ResolveCanonical(_visualDir);
            snapshot = snapshot with { Direction = _visualDir, CanonicalView = vView, FlipX = vFlip };
        }
        else if (!isClickState)
        {
            _visualDir = snapshot.Direction;
            _turnStepTimerMs = 0.0;
        }

        AnimationSpec? actSpec = null;
        if (act.Act is not null && skin.ActDurations.ContainsKey(act.Act))
        {
            actSpec = skin.Manifest.Acts[act.Act];
            string facing = act.Leap is { } l && l.Dx * l.Dx + l.Dy * l.Dy > 16.0
                ? StateMachine.DirectionFromDelta(l.Dx, l.Dy)
                : snapshot.Direction;
            var (view, flip) = PetDirections.ResolveCanonical(actSpec.Directional ? facing : PetDirections.S);
            snapshot = snapshot with
            {
                Direction = actSpec.Directional ? facing : PetDirections.S,
                CanonicalView = view,
                FlipX = flip,
                Effect = actSpec.Effect ?? "none",
                StateElapsedMs = act.ActMs
            };
        }

        // Dynamic click mirroring: mirror clicks (flipX = true) ONLY when cursor is to the right of the pet (dx > 4)
        bool effectiveFlipNow = isClickState && actSpec is null
            ? motion.ClickFlipX
            : snapshot.FlipX && (actSpec?.Directional ?? stateAnimSpec?.Directional ?? false);

        // Runtime secondary motion polish: 85ms flip-squeeze, velocity bank + inertial brake lean (+-5 deg),
        // roll entry tuck squash (110ms), MMB coil/leap stretch, and 1D transition squash spring
        float polishScaleX = 1f, polishScaleY = 1f, polishBankDeg = 0f;
        if (snapshot.ReducedMotion)
        {
            _lastEffectiveFlipX = effectiveFlipNow;
            _flipSqueezeMs = 0.0;
            _bankDeg = 0.0;
            _vxLag = 0.0;
            _squashPos = 0.0;
            _squashVel = 0.0;
            _lastDrawnFrame = default;
            _crossfadeFrom = default;
            _crossfadeElapsedMs = 0.0;
            _crossfadeDurationMs = 0.0;
        }
        else
        {
            if (effectiveFlipNow != _lastEffectiveFlipX)
            {
                _lastEffectiveFlipX = effectiveFlipNow;
                _flipSqueezeMs = 85.0;
            }
            else if (_flipSqueezeMs > 0.0)
            {
                _flipSqueezeMs = Math.Max(0.0, _flipSqueezeMs - safeDtMs);
            }
            double flipU = 1.0 - (_flipSqueezeMs / 85.0);
            float flipSqueezeX = _flipSqueezeMs > 0.0
                ? (float)(0.78 + 0.22 * (1.0 - (1.0 - flipU) * (1.0 - flipU)))
                : 1f;

            // Velocity bank + velocity-lag inertial braking lean (+-5 deg on sudden stops/turns)
            double accelLeanDeg = ComputeInertialBrakeLeanDeg(ref _vxLag, velDipX, safeDtMs);
            bool allowLean = actSpec is null && !rollStep.VisualRollActive && !isClickState &&
                             snapshot.State is PetStateIds.Idle or PetStateIds.Walk or PetStateIds.Run or PetStateIds.DragToy;
            double steadyBank = allowLean && IsGaitState(snapshot.State)
                ? Math.Clamp(velDipX / 450.0, -1.0, 1.0) * 6.0
                : 0.0;
            double targetBank = allowLean ? Math.Clamp(steadyBank + accelLeanDeg, -10.0, 10.0) : 0.0;
            _bankDeg += (targetBank - _bankDeg) * (1.0 - Math.Exp(-safeDtMs / 65.0));
            if (Math.Abs(_bankDeg) < 0.05 && Math.Abs(targetBank) < 0.05) _bankDeg = 0.0;

            double dtSec = Math.Clamp(safeDtMs / 1000.0, 0.001, 0.05);
            const double omega = 26.0;
            double exp = Math.Exp(-omega * dtSec);
            double temp = (_squashVel + omega * _squashPos) * dtSec;
            _squashVel = (_squashVel - omega * temp) * exp;
            _squashPos = (_squashPos + temp) * exp;
            if (Math.Abs(_squashPos) < 0.001 && Math.Abs(_squashVel) < 0.01)
                _squashPos = _squashVel = 0.0;

            float s = (float)Math.Clamp(_squashPos, -0.18, 0.18);
            float clickSx = motion.ClickMotion.ScaleX > 0.0 ? (float)motion.ClickMotion.ScaleX : 1f;
            float clickSy = motion.ClickMotion.ScaleY > 0.0 ? (float)motion.ClickMotion.ScaleY : 1f;
            float tuckSx = rollStep.VisualRollActive ? (float)rollStep.TuckScaleX : 1f;
            float tuckSy = rollStep.VisualRollActive ? (float)rollStep.TuckScaleY : 1f;

            polishScaleX = (1f - s) * flipSqueezeX * clickSx * tuckSx;
            polishScaleY = (1f + s) * clickSy * tuckSy;
            polishBankDeg = (float)_bankDeg;
        }

        // Critical for premultiplied ARGB UpdateLayeredWindow: anti-alias text, NEVER ClearType!
        GdiPlusFlat.GdipSetCompositingMode(gp, GdiPlusFlat.CompositingModeSourceCopy);
        GdiPlusFlat.GdipGraphicsClear(gp, 0);
        GdiPlusFlat.GdipSetCompositingMode(gp, GdiPlusFlat.CompositingModeSourceOver);
        GdiPlusFlat.GdipSetCompositingQuality(gp, GdiPlusFlat.CompositingQualityHighQuality);
        GdiPlusFlat.GdipSetInterpolationMode(gp, GdiPlusFlat.InterpolationModeHighQualityBicubic);
        GdiPlusFlat.GdipSetSmoothingMode(gp, GdiPlusFlat.SmoothingModeAntiAlias);
        GdiPlusFlat.GdipSetPixelOffsetMode(gp, GdiPlusFlat.PixelOffsetModeHighQuality);
        GdiPlusFlat.GdipSetTextRenderingHint(gp, GdiPlusFlat.TextRenderingHintAntiAlias);

        float petPx = Math.Max(20f, (float)(displaySizeDip * dpiScale) * Math.Clamp(scaleMultiplier, 0.35f, 1.5f));
        float anchorX = canvasW * 0.5f;
        float anchorY = canvasH * 0.86f;

        if (snapshot.Effect == "dust" && !snapshot.ReducedMotion)
            DrawDustEffect(gp, anchorX, anchorY, petPx, snapshot.FlipX);

        double totalLiftDip = (actSpec is not null && act.Leap is { } air ? air.Lift : 0.0)
                              + (snapshot.ReducedMotion ? 0.0 : motion.ClickMotion.LiftDip);
        float drawAnchorY = anchorY;
        if (totalLiftDip > 0.25)
        {
            float liftFrac = Math.Clamp((float)(totalLiftDip / Math.Max(1.0, displaySizeDip)), 0f, 0.45f);
            DrawGroundShadow(gp, anchorX, anchorY, petPx * (1f - liftFrac * 0.65f));
            drawAnchorY -= (float)(totalLiftDip * dpiScale);
        }

        GdiPlusFlat.GdipSaveGraphics(gp, out uint charSave);
        try
        {
            if (!snapshot.ReducedMotion &&
                (MathF.Abs(polishScaleX - 1f) > 0.001f || MathF.Abs(polishScaleY - 1f) > 0.001f || MathF.Abs(polishBankDeg) > 0.05f))
            {
                GdiPlusFlat.GdipTranslateWorldTransform(gp, anchorX, drawAnchorY, GdiPlusFlat.MatrixOrderPrepend);
                if (MathF.Abs(polishBankDeg) > 0.05f)
                    GdiPlusFlat.GdipRotateWorldTransform(gp, polishBankDeg, GdiPlusFlat.MatrixOrderPrepend);
                GdiPlusFlat.GdipScaleWorldTransform(gp, polishScaleX, polishScaleY, GdiPlusFlat.MatrixOrderPrepend);
                GdiPlusFlat.GdipTranslateWorldTransform(gp, -anchorX, -drawAnchorY, GdiPlusFlat.MatrixOrderPrepend);
            }

            if (actSpec is not null &&
                DrawFromAtlas(gp, skin, skin.ActsAtlas!, skin.ActsBitmap!, skin.ActsImageScaleX, skin.ActsImageScaleY, act.Act!, actSpec, snapshot, anchorX, drawAnchorY, petPx, safeDtMs, motion.ClickFlipX))
            {
                // drawn
            }
            else if (!DrawPetBody(gp, skin, snapshot, anchorX, drawAnchorY, petPx, safeDtMs, velDipX, velDipY, effectiveFlipNow, motion.ClickFlipX))
            {
                _lastDrawnFrame = default;
                _crossfadeFrom = default;
                _crossfadeDurationMs = 0.0;
                DrawVectorFallbackBunny(gp, snapshot, effectiveFlipNow, anchorX, drawAnchorY, petPx);
            }
        }
        finally
        {
            GdiPlusFlat.GdipRestoreGraphics(gp, charSave);
        }

        if (snapshot.State == PetStateIds.DragToy && skin.PropBitmap is not null &&
            skin.Atlas?.Frames.ContainsKey(PetStateIds.DragToy) != true)   // atlas frames already hold the toy
            DrawDraggedProp(gp, skin, anchorX, drawAnchorY, petPx, snapshot.FlipX, snapshot.ReducedMotion);

        // Compute exact pointer canvas coordinate for LMB/RMB/MMB impact bursts + ground contact rings
        float impactMargin = Math.Max(10f, petPx * 0.16f);
        float impactX = motion.HasPointerCanvas
            ? Math.Clamp(motion.PointerCanvasX, impactMargin, Math.Max(impactMargin, canvasW - impactMargin))
            : anchorX + (motion.ClickFlipX ? petPx * 0.22f : -petPx * 0.22f);
        float impactY = motion.HasPointerCanvas
            ? Math.Clamp(motion.PointerCanvasY, impactMargin, Math.Max(impactMargin, canvasH - impactMargin))
            : anchorY - petPx * 0.14f;

        switch (snapshot.Effect)
        {
            case "speech_bubble":
                DrawSpeechBubble(gp, canvasW, anchorX, drawAnchorY - petPx * 0.86f, dpiScale, skin, snapshot.State, language);
                break;
            case "zzz":
                DrawZzzEffect(gp, anchorX, drawAnchorY - petPx * 0.72f, petPx, dpiScale, snapshot.ReducedMotion);
                break;
            case "hearts":
                DrawHeartsEffect(gp, anchorX, drawAnchorY - petPx * 0.80f, petPx, snapshot.StateElapsedMs, snapshot.ReducedMotion);
                break;
            case "stars":
                DrawDizzyStarsEffect(gp, anchorX, drawAnchorY - petPx * 0.88f, petPx, snapshot.StateElapsedMs, snapshot.ReducedMotion);
                break;
            case "impact_left":
            case "impact_right":
                DrawImpactEffect(gp, impactX, impactY, petPx * 0.28f, snapshot.StateElapsedMs, contactMs: 133.0, durationMs: 217.0, snapshot.ReducedMotion);
                break;
            case "impact_both":
                DrawDualImpactEffect(gp, impactX, impactY, petPx, snapshot.StateElapsedMs, snapshot.ReducedMotion);
                break;
            case "sweat":
                DrawSweatEffect(gp, anchorX + petPx * 0.34f, drawAnchorY - petPx * 0.78f, petPx, snapshot.ReducedMotion);
                break;
        }
    }

    private bool DrawPetBody(
        IntPtr gp,
        LoadedSkin skin,
        StateSnapshot snapshot,
        float anchorX,
        float anchorY,
        float petPx,
        double dtMs,
        double velDipX,
        double velDipY,
        bool effectiveFlipX,
        bool clickFlipX)
    {
        skin.Manifest.Animations.TryGetValue(snapshot.State, out var animSpec);

        // Mode 1: Pre-baked Atlas sprite sheet when state exists in atlas.json
        if (skin.Atlas is not null && skin.AtlasBitmap is not null &&
            skin.Atlas.Frames.ContainsKey(snapshot.State))
        {
            if (DrawFromAtlas(gp, skin, skin.Atlas, skin.AtlasBitmap, skin.AtlasImageScaleX, skin.AtlasImageScaleY, snapshot.State, animSpec, snapshot, anchorX, anchorY, petPx, dtMs, clickFlipX))
                return true;
        }

        // Mode 2: 2.5D Rig renderer
        if (skin.Rig is not null && skin.RigImages.Count > 0)
        {
            _lastDrawnFrame = default;
            _crossfadeFrom = default;
            _crossfadeDurationMs = 0.0;
            if (_rigEvaluator.DrawRig(
                gp, skin, snapshot.State, snapshot.CanonicalView, snapshot.Expression,
                snapshot.StateElapsedMs, dtMs, velDipX, velDipY,
                anchorX, anchorY, petPx, effectiveFlipX, snapshot.ReducedMotion))
                return true;
        }

        // Mode 3: Atlas idle fallback
        if (skin.Atlas is not null && skin.AtlasBitmap is not null)
        {
            if (DrawFromAtlas(gp, skin, skin.Atlas, skin.AtlasBitmap, skin.AtlasImageScaleX, skin.AtlasImageScaleY, PetStateIds.Idle, animSpec, snapshot, anchorX, anchorY, petPx, dtMs, clickFlipX))
                return true;
        }

        // Mode 4: Phase 0 processed PNG fallback
        if (skin.Phase0Bitmaps.Count > 0)
        {
            _lastDrawnFrame = default;
            _crossfadeFrom = default;
            _crossfadeDurationMs = 0.0;
            return DrawPhase0Sprite(gp, skin, snapshot, effectiveFlipX, anchorX, anchorY, petPx);
        }

        return false;
    }

    private bool DrawFromAtlas(
        IntPtr gp,
        LoadedSkin skin,
        SkinAtlas atlas,
        PArgbImage atlasBmp,
        double imgScaleX,
        double imgScaleY,
        string clipId,
        AnimationSpec? animSpec,
        StateSnapshot snapshot,
        float anchorX,
        float anchorY,
        float petPx,
        double dtMs,
        bool clickFlipX)
    {
        if (!atlas.Frames.TryGetValue(clipId, out var dirMap) || dirMap.Count == 0)
            return false;

        List<AtlasFrameRect>? seq = null;
        string resolvedDirKey = PetDirections.S;
        bool shouldFlipX = false;
        bool isClickClip = clipId is PetStateIds.LeftPaw or PetStateIds.RightPaw or PetStateIds.BothPaws;

        if (isClickClip)
        {
            // Click animations are authored facing viewer-left (SW/S); mirror dynamically ONLY when cursor is right of pet (dx > 4).
            if (clickFlipX && dirMap.TryGetValue(PetDirections.SE, out var seSeq) && seSeq.Count > 0)
            {
                seq = seSeq;
                resolvedDirKey = PetDirections.SE;
                shouldFlipX = false;
            }
            else if (dirMap.TryGetValue(PetDirections.SW, out var swSeq) && swSeq.Count > 0)
            {
                seq = swSeq;
                resolvedDirKey = PetDirections.SW;
                shouldFlipX = clickFlipX;
            }
            else if (dirMap.TryGetValue(PetDirections.S, out var sClickSeq) && sClickSeq.Count > 0)
            {
                seq = sClickSeq;
                resolvedDirKey = PetDirections.S;
                shouldFlipX = clickFlipX;
            }
            else
            {
                foreach (var kv in dirMap)
                {
                    if (kv.Value.Count > 0)
                    {
                        seq = kv.Value;
                        resolvedDirKey = kv.Key;
                        break;
                    }
                }
                shouldFlipX = clickFlipX;
            }
        }
        else if (dirMap.TryGetValue(snapshot.Direction, out var exactSeq) && exactSeq.Count > 0)
        {
            seq = exactSeq;
            resolvedDirKey = snapshot.Direction;
            shouldFlipX = false;
        }
        else if (animSpec?.MirrorMap is not null &&
                 animSpec.MirrorMap.TryGetValue(snapshot.Direction, out var mirroredSource) &&
                 dirMap.TryGetValue(mirroredSource, out var mirSeq) && mirSeq.Count > 0)
        {
            seq = mirSeq;
            resolvedDirKey = mirroredSource;
            shouldFlipX = !string.Equals(mirroredSource, snapshot.Direction, StringComparison.Ordinal);
        }
        else if (dirMap.TryGetValue(snapshot.CanonicalView, out var canonSeq) && canonSeq.Count > 0)
        {
            seq = canonSeq;
            resolvedDirKey = snapshot.CanonicalView;
            shouldFlipX = snapshot.FlipX && (animSpec?.Directional ?? true);
        }
        else if (dirMap.TryGetValue(PetDirections.S, out var sSeq) && sSeq.Count > 0)
        {
            seq = sSeq;
            resolvedDirKey = PetDirections.S;
            shouldFlipX = snapshot.FlipX && (animSpec?.Directional ?? false);
        }
        else
        {
            foreach (var kv in dirMap)
            {
                if (kv.Value.Count > 0)
                {
                    seq = kv.Value;
                    resolvedDirKey = kv.Key;
                    break;
                }
            }
            shouldFlipX = snapshot.FlipX && (animSpec?.Directional ?? false);
        }

        if (seq is null || seq.Count == 0)
            return false;

        // Scroll-coupled 3D-vs-2D roll:
        // >= 12 frames = true 3D somersault -> scrub frameIdx from rollAngleDeg with zero 2D rotation;
        // < 12 frames = 2D curled ball -> apply 60fps 2D canvas rotate(rollAngleDeg).
        bool is3dRollScrub = clipId == PetStateIds.Roll && seq.Count >= 12;
        bool is2dRollRotate = clipId == PetStateIds.Roll && !is3dRollScrub && !snapshot.ReducedMotion;
        int frameIdx = 0;
        if (!snapshot.ReducedMotion && seq.Count > 1)
        {
            if (is3dRollScrub)
            {
                frameIdx = ResolveRollFrameIndex(snapshot.RollAngleDeg, seq.Count);
            }
            else if (IsGaitState(clipId))
            {
                frameIdx = (int)Math.Floor(_gaitPhase * seq.Count) % seq.Count;
                if (frameIdx < 0) frameIdx += seq.Count;
            }
            else
            {
                bool loop = animSpec?.Loop ?? (StateMachine.States.TryGetValue(clipId, out var def) ? def.Loop : true);
                double fps = ResolvePlaybackFps(clipId, animSpec, seq.Count, loop);
                int rawIdx = (int)Math.Floor(snapshot.StateElapsedMs * fps / 1000.0);
                frameIdx = loop ? (rawIdx % seq.Count) : Math.Clamp(rawIdx, 0, seq.Count - 1);
                if (frameIdx < 0) frameIdx = 0;
            }
        }

        var frame = seq[frameIdx];
        float srcX = (float)(frame.X * imgScaleX);
        float srcY = (float)(frame.Y * imgScaleY);
        float srcW = Math.Max(1f, (float)(frame.W * imgScaleX));
        float srcH = Math.Max(1f, (float)(frame.H * imgScaleY));

        float logicalFrameW = frame.SourceW ?? atlas.FrameWidth;
        float logicalFrameH = frame.SourceH ?? atlas.FrameHeight;
        float drawScale = petPx / Math.Max(1f, Math.Max(logicalFrameW, logicalFrameH));

        float drawW = frame.W * drawScale;
        float drawH = frame.H * drawScale;
        float offX = (frame.OffsetX ?? 0) * drawScale;
        float offY = (frame.OffsetY ?? 0) * drawScale;
        float aX = (float)frame.AnchorX * drawScale;
        float aY = (float)frame.AnchorY * drawScale;

        float spinX = frame.OffsetX is null ? 0f : (offX - aX + drawW * 0.5f) * (shouldFlipX ? -1f : 1f);
        float spinY = frame.OffsetY is null ? -petPx * 0.42f : offY - aY + drawH * 0.5f;

        var curFrame = new CachedAtlasFrame
        {
            Valid = true,
            Skin = skin,
            AtlasBitmap = atlasBmp,
            ClipId = clipId,
            ViewKey = shouldFlipX ? $"{resolvedDirKey}:1" : $"{resolvedDirKey}:0",
            SrcX = srcX,
            SrcY = srcY,
            SrcW = srcW,
            SrcH = srcH,
            DstX = offX - aX,
            DstY = offY - aY,
            DstW = drawW,
            DstH = drawH,
            SpinX = spinX,
            SpinY = spinY,
            FlipX = shouldFlipX,
            Is2DRoll = is2dRollRotate,
            RollDeg = is2dRollRotate ? (float)snapshot.RollAngleDeg : 0f
        };

        // Zero-RAM clip/view crossfade (70-110ms) using cached atlas rect + GDI+ ImageAttributes alpha
        if (!snapshot.ReducedMotion &&
            _lastDrawnFrame.Valid &&
            ReferenceEquals(_lastDrawnFrame.Skin, skin) &&
            (!string.Equals(_lastDrawnFrame.ClipId, curFrame.ClipId, StringComparison.Ordinal) ||
             !string.Equals(_lastDrawnFrame.ViewKey, curFrame.ViewKey, StringComparison.Ordinal)))
        {
            _crossfadeFrom = _lastDrawnFrame;
            _crossfadeDurationMs = ResolveCrossfadeDurationMs(_lastDrawnFrame.ClipId, curFrame.ClipId, _lastDrawnFrame.ViewKey, curFrame.ViewKey);
            _crossfadeElapsedMs = 0.0;
        }

        if (_crossfadeDurationMs > 0.0 && !snapshot.ReducedMotion &&
            _crossfadeFrom.Valid && ReferenceEquals(_crossfadeFrom.Skin, skin))
        {
            _crossfadeElapsedMs += Math.Max(0.0, dtMs);
            if (_crossfadeElapsedMs >= _crossfadeDurationMs)
            {
                _crossfadeFrom = default;
                _crossfadeDurationMs = 0.0;
                DrawCachedAtlasFrame(gp, in curFrame, anchorX, anchorY, 1f);
            }
            else
            {
                double u = Math.Clamp(_crossfadeElapsedMs / _crossfadeDurationMs, 0.0, 1.0);
                double s = u * u * (3.0 - 2.0 * u);
                float prevAlpha = (float)(1.0 - s);
                float curAlpha = (float)s;
                if (prevAlpha > 0.01f)
                    DrawCachedAtlasFrame(gp, in _crossfadeFrom, anchorX, anchorY, prevAlpha);
                if (curAlpha > 0.01f)
                    DrawCachedAtlasFrame(gp, in curFrame, anchorX, anchorY, curAlpha);
            }
        }
        else
        {
            _crossfadeFrom = default;
            _crossfadeDurationMs = 0.0;
            DrawCachedAtlasFrame(gp, in curFrame, anchorX, anchorY, 1f);
        }

        _lastDrawnFrame = curFrame;
        return true;
    }

    private void DrawCachedAtlasFrame(IntPtr gp, in CachedAtlasFrame frame, float anchorX, float anchorY, float alpha)
    {
        if (!frame.Valid || frame.AtlasBitmap is null) return;
        GdiPlusFlat.GdipSaveGraphics(gp, out uint saved);
        try
        {
            GdiPlusFlat.GdipTranslateWorldTransform(gp, anchorX, anchorY, GdiPlusFlat.MatrixOrderPrepend);
            if (frame.Is2DRoll)
            {
                GdiPlusFlat.GdipTranslateWorldTransform(gp, frame.SpinX, frame.SpinY, GdiPlusFlat.MatrixOrderPrepend);
                GdiPlusFlat.GdipRotateWorldTransform(gp, frame.RollDeg, GdiPlusFlat.MatrixOrderPrepend);
                GdiPlusFlat.GdipTranslateWorldTransform(gp, -frame.SpinX, -frame.SpinY, GdiPlusFlat.MatrixOrderPrepend);
            }
            if (frame.FlipX)
                GdiPlusFlat.GdipScaleWorldTransform(gp, -1f, 1f, GdiPlusFlat.MatrixOrderPrepend);

            TryDrawBitmapWithAlpha(
                gp,
                frame.AtlasBitmap.NativeBitmap,
                frame.DstX, frame.DstY, frame.DstW, frame.DstH,
                frame.SrcX, frame.SrcY, frame.SrcW, frame.SrcH,
                alpha,
                ref _crossfadeImgAttrs);
        }
        finally
        {
            GdiPlusFlat.GdipRestoreGraphics(gp, saved);
        }
    }

    private static void DrawGroundShadow(IntPtr gp, float x, float y, float petPx)
    {
        for (int ring = 3; ring >= 1; ring--)
        {
            float rx = petPx * 0.21f * (0.55f + ring * 0.15f);
            float ry = rx * 0.26f;
            if (GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(13, 15, 23, 42), out IntPtr brush) != 0) return;
            GdiPlusFlat.GdipFillEllipse(gp, brush, x - rx, y - ry, rx * 2f, ry * 2f);
            GdiPlusFlat.GdipDeleteBrush(brush);
        }
    }

    private bool DrawPhase0Sprite(
        IntPtr gp,
        LoadedSkin skin,
        StateSnapshot snapshot,
        bool effectiveFlipX,
        float anchorX,
        float anchorY,
        float petPx)
    {
        string key = snapshot.State switch
        {
            PetStateIds.Loading => "loading_dumbbell",
            PetStateIds.LeftPaw or PetStateIds.RightPaw or PetStateIds.BothPaws or PetStateIds.Voice or PetStateIds.SpinFall => "rage_left_paw",
            _ => "master_idle"
        };

        if (!skin.Phase0Bitmaps.TryGetValue(key, out var bmp) &&
            !skin.Phase0Bitmaps.TryGetValue("master_idle", out bmp))
        {
            foreach (var v in skin.Phase0Bitmaps.Values) { bmp = v; break; }
        }
        if (bmp is null) return false;

        float sx = 1f, sy = 1f, yHop = 0f, rotDeg = 0f;
        if (!snapshot.ReducedMotion)
        {
            double t = _globalTimeSec;
            switch (snapshot.State)
            {
                case PetStateIds.Idle:
                    sy = 1f + (float)(Math.Sin(t * 3.5) * 0.03);
                    sx = 1f - (float)(Math.Sin(t * 3.5) * 0.02);
                    break;
                case PetStateIds.Walk:
                    double wPhase = Math.Abs(Math.Sin(t * 11.0));
                    yHop = (float)(-wPhase * petPx * 0.14f);
                    sy = 0.94f + (float)(wPhase * 0.12);
                    sx = 1.06f - (float)(wPhase * 0.08);
                    rotDeg = (float)(Math.Sin(t * 11.0) * 6.0);
                    break;
                case PetStateIds.Run:
                    double rPhase = Math.Abs(Math.Sin(t * 17.0));
                    yHop = (float)(-rPhase * petPx * 0.22f);
                    sy = 0.90f + (float)(rPhase * 0.16);
                    sx = 1.10f - (float)(rPhase * 0.12);
                    rotDeg = -10f;
                    break;
                case PetStateIds.Sit: sy = 0.92f; sx = 1.07f; break;
                case PetStateIds.LieDown:
                case PetStateIds.Sleep:
                    sy = 0.78f + (float)(Math.Sin(t * 2.0) * 0.03);
                    sx = 1.16f;
                    break;
                case PetStateIds.WakeUp: yHop = -petPx * 0.18f; sy = 1.12f; sx = 0.92f; break;
                case PetStateIds.Stretch: sy = 1.14f; sx = 0.88f; break;
                case PetStateIds.LeftPaw:
                case PetStateIds.RightPaw:
                case PetStateIds.BothPaws:
                    double p = Math.Sin(Math.Min(1.0, snapshot.StateElapsedMs / 350.0) * Math.PI);
                    sx = 1f + (float)(p * 0.12);
                    sy = 1f - (float)(p * 0.08);
                    rotDeg = snapshot.State == PetStateIds.RightPaw ? 12f : -12f;
                    break;
                case PetStateIds.PurrTurn:
                    rotDeg = (float)(Math.Sin(t * 14.0) * 14.0);
                    yHop = (float)(-Math.Abs(Math.Sin(t * 10.0)) * petPx * 0.1f);
                    break;
                case PetStateIds.SpinFall:
                    rotDeg = (float)((snapshot.StateElapsedMs / 1400.0) * 720.0);
                    break;
                case PetStateIds.Loading:
                    yHop = (float)(-Math.Abs(Math.Sin(t * 8.0)) * petPx * 0.08f);
                    break;
                case PetStateIds.Voice:
                    sx = 1.08f; sy = 1.08f;
                    rotDeg = (float)(Math.Sin(t * 32.0) * 5.0);
                    break;
            }
        }

        GdiPlusFlat.GdipSaveGraphics(gp, out uint saved);
        try
        {
            GdiPlusFlat.GdipTranslateWorldTransform(gp, anchorX, anchorY + yHop, GdiPlusFlat.MatrixOrderPrepend);
            if (effectiveFlipX)
                GdiPlusFlat.GdipScaleWorldTransform(gp, -1f, 1f, GdiPlusFlat.MatrixOrderPrepend);
            GdiPlusFlat.GdipRotateWorldTransform(gp, rotDeg, GdiPlusFlat.MatrixOrderPrepend);
            GdiPlusFlat.GdipScaleWorldTransform(gp, sx, sy, GdiPlusFlat.MatrixOrderPrepend);
            GdiPlusFlat.GdipDrawImageRect(gp, bmp.NativeBitmap, -petPx * 0.5f, -petPx * (224f / 256f), petPx, petPx);
            return true;
        }
        finally
        {
            GdiPlusFlat.GdipRestoreGraphics(gp, saved);
        }
    }

    private static void DrawVectorFallbackBunny(IntPtr gp, StateSnapshot snapshot, bool effectiveFlipX, float anchorX, float anchorY, float petPx)
    {
        GdiPlusFlat.GdipSaveGraphics(gp, out uint saved);
        try
        {
            GdiPlusFlat.GdipTranslateWorldTransform(gp, anchorX, anchorY, GdiPlusFlat.MatrixOrderPrepend);
            if (effectiveFlipX)
                GdiPlusFlat.GdipScaleWorldTransform(gp, -1f, 1f, GdiPlusFlat.MatrixOrderPrepend);

            float r = petPx * 0.34f;
            float cx = 0f;
            float cy = -r * 1.15f;

            FillEllipseColor(gp, GdiPlusFlat.Argb(44, 15, 23, 42), -r * 0.95f, -r * 0.22f, r * 1.9f, r * 0.44f);

            GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(255, 255, 255, 255), Math.Max(3f, petPx * 0.07f), GdiPlusFlat.UnitPixel, out IntPtr outerPen);
            GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(255, 42, 48, 60), Math.Max(1.5f, petPx * 0.03f), GdiPlusFlat.UnitPixel, out IntPtr innerPen);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(255, 250, 251, 253), out IntPtr furBrush);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(255, 249, 168, 212), out IntPtr pinkBrush);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(255, 30, 58, 95), out IntPtr eyeBrush);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(255, 255, 255, 255), out IntPtr whiteBrush);
            try
            {
                float eLx = cx - r * 0.58f, eLy = cy - r * 1.75f, eW = r * 0.44f, eH = r * 1.1f;
                float eRx = cx + r * 0.14f;
                float bX = cx - r, bY = cy - r, bD = r * 2f;

                GdiPlusFlat.GdipDrawEllipse(gp, outerPen, eLx, eLy, eW, eH);
                GdiPlusFlat.GdipDrawEllipse(gp, outerPen, eRx, eLy, eW, eH);
                GdiPlusFlat.GdipDrawEllipse(gp, outerPen, bX, bY, bD, bD);

                GdiPlusFlat.GdipFillEllipse(gp, furBrush, eLx, eLy, eW, eH);
                GdiPlusFlat.GdipFillEllipse(gp, furBrush, eRx, eLy, eW, eH);
                GdiPlusFlat.GdipFillEllipse(gp, pinkBrush, eLx + r * 0.10f, eLy + r * 0.18f, eW - r * 0.20f, eH - r * 0.34f);
                GdiPlusFlat.GdipFillEllipse(gp, pinkBrush, eRx + r * 0.10f, eLy + r * 0.18f, eW - r * 0.20f, eH - r * 0.34f);
                GdiPlusFlat.GdipDrawEllipse(gp, innerPen, eLx, eLy, eW, eH);
                GdiPlusFlat.GdipDrawEllipse(gp, innerPen, eRx, eLy, eW, eH);

                GdiPlusFlat.GdipFillEllipse(gp, furBrush, bX, bY, bD, bD);
                GdiPlusFlat.GdipDrawEllipse(gp, innerPen, bX, bY, bD, bD);

                float eyeY = cy - r * 0.18f;
                float eyeS = r * 0.34f;
                GdiPlusFlat.GdipFillEllipse(gp, eyeBrush, cx - r * 0.50f, eyeY, eyeS, eyeS);
                GdiPlusFlat.GdipFillEllipse(gp, eyeBrush, cx + r * 0.16f, eyeY, eyeS, eyeS);
                GdiPlusFlat.GdipFillEllipse(gp, whiteBrush, cx - r * 0.42f, eyeY + eyeS * 0.15f, eyeS * 0.35f, eyeS * 0.35f);
                GdiPlusFlat.GdipFillEllipse(gp, whiteBrush, cx + r * 0.24f, eyeY + eyeS * 0.15f, eyeS * 0.35f, eyeS * 0.35f);
                GdiPlusFlat.GdipFillEllipse(gp, pinkBrush, cx - r * 0.12f, cy + r * 0.16f, r * 0.24f, r * 0.16f);
            }
            finally
            {
                if (outerPen != IntPtr.Zero) GdiPlusFlat.GdipDeletePen(outerPen);
                if (innerPen != IntPtr.Zero) GdiPlusFlat.GdipDeletePen(innerPen);
                if (furBrush != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(furBrush);
                if (pinkBrush != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(pinkBrush);
                if (eyeBrush != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(eyeBrush);
                if (whiteBrush != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(whiteBrush);
            }
        }
        finally
        {
            GdiPlusFlat.GdipRestoreGraphics(gp, saved);
        }
    }

    private void DrawDraggedProp(IntPtr gp, LoadedSkin skin, float anchorX, float anchorY, float petPx, bool flipX, bool reducedMotion)
    {
        float propPx = petPx * 0.56f;
        float bob = reducedMotion ? 0f : (float)(Math.Sin(_globalTimeSec * 12.0) * petPx * 0.05f);
        float px = anchorX + (flipX ? petPx * 0.42f : -petPx * 0.42f);
        float py = anchorY - petPx * 0.30f + bob;
        GdiPlusFlat.GdipDrawImageRect(gp, skin.PropBitmap!.NativeBitmap, px - propPx * 0.5f, py - propPx * 0.5f, propPx, propPx);
    }

    private void DrawSpeechBubble(
        IntPtr gp,
        int canvasW,
        float cx,
        float bottomY,
        double dpiScale,
        LoadedSkin skin,
        string stateId,
        string language)
    {
        EnsureTextResources();
        if (_segoeFamily == IntPtr.Zero) return;

        IReadOnlyList<string> lines = Array.Empty<string>();
        if (skin.Manifest.StateSpeechLines is not null &&
            skin.Manifest.StateSpeechLines.TryGetValue(stateId, out var stateLines))
            lines = stateLines.Resolve(language);
        if (lines.Count == 0)
            lines = skin.Manifest.SpeechLines.Resolve(language);

        string text = lines.Count > 0
            ? lines[_speechLineIndex % lines.Count]
            : (language == "vi" ? "XÙ BÔNG ĐÂY!" : "FLUFFY!");

        float fontPx = Math.Max(10f, (float)(10.5 * dpiScale));
        if (GdiPlusFlat.GdipCreateFont(_segoeFamily, fontPx, GdiPlusFlat.FontStyleBold, GdiPlusFlat.UnitPixel, out IntPtr font) != 0)
            return;

        IntPtr path = IntPtr.Zero;
        IntPtr fill = IntPtr.Zero;
        IntPtr border = IntPtr.Zero;
        IntPtr textBrush = IntPtr.Zero;
        try
        {
            var measureLayout = new GdiPlusFlat.RectF(0, 0, canvasW - 12f, 80f);
            GdiPlusFlat.GdipMeasureString(gp, text, text.Length, font, ref measureLayout, _centerFormat, out var bbox, out _, out _);

            float padX = (float)(9.0 * dpiScale);
            float padY = (float)(4.0 * dpiScale);
            float bh = bbox.Height + padY * 2f;
            float bw = Math.Min(canvasW - 8f, Math.Max(bbox.Width + padX * 2f, (float)(28.0 * dpiScale)));   // room for the tail under a one-letter line
            float bx = Math.Clamp(cx - bw * 0.5f, 4f, Math.Max(4f, canvasW - bw - 4f));
            float by = Math.Max(4f, bottomY - bh - (float)(6.0 * dpiScale));
            float radius = Math.Min(bh * 0.45f, (float)(9.0 * dpiScale));

            path = CreateRoundedRectPath(bx, by, bw, bh, radius);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(248, 255, 255, 255), out fill);
            GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(255, 42, 48, 60), Math.Max(1.5f, (float)(1.8 * dpiScale)), GdiPlusFlat.UnitPixel, out border);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(255, 24, 30, 40), out textBrush);

            GdiPlusFlat.GdipFillPath(gp, fill, path);
            GdiPlusFlat.GdipDrawPath(gp, border, path);

            float tailX = Math.Clamp(cx, bx + radius + 4f, bx + bw - radius - 4f);
            float tailSize = (float)(5.5 * dpiScale);
            GdiPlusFlat.PointF* tail = stackalloc GdiPlusFlat.PointF[3];
            tail[0] = new(tailX - tailSize * 0.6f, by + bh - 1f);
            tail[1] = new(tailX + tailSize * 0.6f, by + bh - 1f);
            tail[2] = new(tailX, by + bh + tailSize);
            GdiPlusFlat.GdipFillPolygon(gp, fill, tail, 3, GdiPlusFlat.FillModeAlternate);
            GdiPlusFlat.GdipDrawLine(gp, border, tail[0].X, tail[0].Y, tail[2].X, tail[2].Y);
            GdiPlusFlat.GdipDrawLine(gp, border, tail[1].X, tail[1].Y, tail[2].X, tail[2].Y);

            var textRect = new GdiPlusFlat.RectF(bx, by + padY * 0.55f, bw, bh - padY);
            GdiPlusFlat.GdipDrawString(gp, text, text.Length, font, ref textRect, _centerFormat, textBrush);
        }
        finally
        {
            if (path != IntPtr.Zero) GdiPlusFlat.GdipDeletePath(path);
            if (fill != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(fill);
            if (border != IntPtr.Zero) GdiPlusFlat.GdipDeletePen(border);
            if (textBrush != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(textBrush);
            GdiPlusFlat.GdipDeleteFont(font);
        }
    }

    private void DrawZzzEffect(IntPtr gp, float baseX, float baseY, float petPx, double dpiScale, bool reducedMotion)
    {
        EnsureTextResources();
        if (_segoeFamily == IntPtr.Zero) return;

        double t = reducedMotion ? 0.4 : _globalTimeSec;
        for (int i = 0; i < 3; i++)
        {
            double phase = (t * 0.55 + i * 0.33) % 1.0;
            float x = baseX + petPx * 0.25f + (float)(phase * petPx * 0.35 + Math.Sin(phase * 6.0) * 3.0);
            float y = baseY - (float)(phase * petPx * 0.55);
            int alpha = (int)Math.Clamp(Math.Sin(phase * Math.PI) * 240.0, 0, 240);
            float size = (float)((9.0 + i * 2.0) * dpiScale);
            if (GdiPlusFlat.GdipCreateFont(_segoeFamily, size, GdiPlusFlat.FontStyleBold, GdiPlusFlat.UnitPixel, out IntPtr font) != 0)
                continue;
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(alpha, 255, 255, 255), out IntPtr outline);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(alpha, 79, 126, 232), out IntPtr brush);
            try
            {
                string glyph = i == 2 ? "Z" : "z";
                var rOut = new GdiPlusFlat.RectF(x + 1f, y + 1f, size * 2f, size * 2f);
                var rIn = new GdiPlusFlat.RectF(x, y, size * 2f, size * 2f);
                GdiPlusFlat.GdipDrawString(gp, glyph, 1, font, ref rOut, IntPtr.Zero, outline);
                GdiPlusFlat.GdipDrawString(gp, glyph, 1, font, ref rIn, IntPtr.Zero, brush);
            }
            finally
            {
                if (outline != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(outline);
                if (brush != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(brush);
                GdiPlusFlat.GdipDeleteFont(font);
            }
        }
    }

    private void DrawHeartsEffect(IntPtr gp, float cx, float baseY, float petPx, double elapsedMs, bool reducedMotion)
    {
        double t = reducedMotion ? 0.4 : (elapsedMs / 1100.0);
        (int R, int G, int B)[] palette = [(244, 114, 182), (245, 183, 49), (251, 113, 133)];

        for (int i = 0; i < 3; i++)
        {
            double phase = (t + i * 0.22) % 1.0;
            float hx = cx + (i - 1) * petPx * 0.28f + (float)(Math.Sin(phase * 6.28) * petPx * 0.08);
            float hy = baseY - (float)(phase * petPx * 0.48);
            int alpha = (int)Math.Clamp(Math.Sin(phase * Math.PI) * 245.0, 0, 245);
            float hs = petPx * (0.14f + i * 0.02f);
            float r = hs * 0.5f;

            GdiPlusFlat.GdipCreatePath(GdiPlusFlat.FillModeAlternate, out IntPtr path);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(alpha, palette[i].R, palette[i].G, palette[i].B), out IntPtr brush);
            GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(alpha, 255, 255, 255), 1.3f, GdiPlusFlat.UnitPixel, out IntPtr pen);
            try
            {
                GdiPlusFlat.GdipAddPathBezier(path, hx, hy + r * 0.9f, hx - r * 1.4f, hy + r * 0.1f, hx - r * 1.1f, hy - r * 1.0f, hx, hy - r * 0.25f);
                GdiPlusFlat.GdipAddPathBezier(path, hx, hy - r * 0.25f, hx + r * 1.1f, hy - r * 1.0f, hx + r * 1.4f, hy + r * 0.1f, hx, hy + r * 0.9f);
                GdiPlusFlat.GdipClosePathFigure(path);
                GdiPlusFlat.GdipFillPath(gp, brush, path);
                GdiPlusFlat.GdipDrawPath(gp, pen, path);
            }
            finally
            {
                if (path != IntPtr.Zero) GdiPlusFlat.GdipDeletePath(path);
                if (brush != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(brush);
                if (pen != IntPtr.Zero) GdiPlusFlat.GdipDeletePen(pen);
            }
        }
    }

    private void DrawDizzyStarsEffect(IntPtr gp, float cx, float cy, float petPx, double elapsedMs, bool reducedMotion)
    {
        double angleOffset = reducedMotion ? 0.0 : (elapsedMs / 1000.0) * 5.2;
        float rx = petPx * 0.44f;
        float ry = petPx * 0.14f;

        GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(245, 250, 204, 21), out IntPtr fill);
        GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(240, 42, 48, 60), 1.2f, GdiPlusFlat.UnitPixel, out IntPtr pen);
        try
        {
            GdiPlusFlat.PointF* pts = stackalloc GdiPlusFlat.PointF[8];
            for (int i = 0; i < 4; i++)
            {
                double a = angleOffset + i * (Math.PI * 0.5);
                float sx = cx + (float)(Math.Cos(a) * rx);
                float sy = cy + (float)(Math.Sin(a) * ry);
                float r = petPx * (0.09f + (float)(Math.Sin(a) * 0.025));
                float inner = r * 0.36f;

                pts[0] = new(sx, sy - r);
                pts[1] = new(sx + inner, sy - inner);
                pts[2] = new(sx + r, sy);
                pts[3] = new(sx + inner, sy + inner);
                pts[4] = new(sx, sy + r);
                pts[5] = new(sx - inner, sy + inner);
                pts[6] = new(sx - r, sy);
                pts[7] = new(sx - inner, sy - inner);

                GdiPlusFlat.GdipFillPolygon(gp, fill, pts, 8, GdiPlusFlat.FillModeAlternate);
                GdiPlusFlat.GdipDrawPolygon(gp, pen, pts, 8);
            }
        }
        finally
        {
            if (fill != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(fill);
            if (pen != IntPtr.Zero) GdiPlusFlat.GdipDeletePen(pen);
        }
    }

    private static void DrawImpactEffect(IntPtr gp, float cx, float cy, float radius, double elapsedMs, double contactMs, double durationMs, bool reducedMotion)
    {
        if (elapsedMs < contactMs) return;
        double progress = Math.Clamp((elapsedMs - contactMs) / Math.Max(1.0, durationMs), 0.0, 1.0);
        if (progress >= 1.0) return;
        int alpha = (int)Math.Clamp((1.0 - progress) * 235.0, 0, 235);
        if (alpha <= 5) return;

        float r = radius * (0.45f + (float)progress * 0.78f);
        if (!reducedMotion)
        {
            int ringAlpha = (int)Math.Clamp((1.0 - progress) * 165.0, 0, 165);
            float ringRx = radius * (0.40f + (float)progress * 1.05f);
            float ringRy = ringRx * 0.36f;
            if (GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(ringAlpha, 245, 183, 49), 1.7f, GdiPlusFlat.UnitPixel, out IntPtr ringPen) == 0)
            {
                try { GdiPlusFlat.GdipDrawEllipse(gp, ringPen, cx - ringRx, cy - ringRy, ringRx * 2f, ringRy * 2f); }
                finally { GdiPlusFlat.GdipDeletePen(ringPen); }
            }
        }

        DrawImpactRays(gp, cx, cy, r, alpha, 2.1f);
    }

    private static void DrawDualImpactEffect(IntPtr gp, float cx, float cy, float petPx, double elapsedMs, bool reducedMotion)
    {
        // MMB double-paw slam touchdown at t = 0.40 (220ms) with dual impact rays + expanding ground ring at exact pointer
        const double contactMs = 220.0;
        const double durationMs = 260.0;
        if (elapsedMs < contactMs) return;
        double progress = Math.Clamp((elapsedMs - contactMs) / durationMs, 0.0, 1.0);
        if (progress >= 1.0) return;
        int alpha = (int)Math.Clamp((1.0 - progress) * 245.0, 0, 245);
        if (alpha <= 5) return;

        float baseRadius = petPx * 0.30f;
        if (!reducedMotion)
        {
            int outerAlpha = (int)Math.Clamp((1.0 - progress) * 190.0, 0, 190);
            float outerRx = baseRadius * (0.48f + (float)progress * 1.35f);
            float outerRy = outerRx * 0.36f;
            if (GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(outerAlpha, 245, 183, 49), 2.1f, GdiPlusFlat.UnitPixel, out IntPtr outerPen) == 0)
            {
                try { GdiPlusFlat.GdipDrawEllipse(gp, outerPen, cx - outerRx, cy - outerRy, outerRx * 2f, outerRy * 2f); }
                finally { GdiPlusFlat.GdipDeletePen(outerPen); }
            }

            int innerAlpha = (int)Math.Clamp((1.0 - progress) * 145.0, 0, 145);
            float innerRx = baseRadius * (0.28f + (float)progress * 0.85f);
            float innerRy = innerRx * 0.36f;
            if (GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(innerAlpha, 249, 115, 22), 1.5f, GdiPlusFlat.UnitPixel, out IntPtr innerPen) == 0)
            {
                try { GdiPlusFlat.GdipDrawEllipse(gp, innerPen, cx - innerRx, cy - innerRy, innerRx * 2f, innerRy * 2f); }
                finally { GdiPlusFlat.GdipDeletePen(innerPen); }
            }
        }

        float pawSpread = petPx * 0.11f;
        float rayR = baseRadius * (0.42f + (float)progress * 0.72f);
        DrawImpactRays(gp, cx - pawSpread, cy, rayR, alpha, 2.0f);
        DrawImpactRays(gp, cx + pawSpread, cy, rayR, alpha, 2.0f);
    }

    private static void DrawImpactRays(IntPtr gp, float cx, float cy, float r, int alpha, float strokeWidth)
    {
        if (GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(alpha, 249, 115, 22), strokeWidth, GdiPlusFlat.UnitPixel, out IntPtr pen) != 0)
            return;
        try
        {
            GdiPlusFlat.GdipSetPenStartCap(pen, GdiPlusFlat.LineCapRound);
            GdiPlusFlat.GdipSetPenEndCap(pen, GdiPlusFlat.LineCapRound);
            for (int i = 0; i < 6; i++)
            {
                double a = i * (Math.PI / 3.0) + 0.3;
                float x1 = cx + (float)(Math.Cos(a) * r * 0.42f);
                float y1 = cy + (float)(Math.Sin(a) * r * 0.42f);
                float x2 = cx + (float)(Math.Cos(a) * r);
                float y2 = cy + (float)(Math.Sin(a) * r);
                GdiPlusFlat.GdipDrawLine(gp, pen, x1, y1, x2, y2);
            }
        }
        finally
        {
            GdiPlusFlat.GdipDeletePen(pen);
        }
    }

    private void DrawDustEffect(IntPtr gp, float anchorX, float anchorY, float petPx, bool flipX)
    {
        float dirSign = flipX ? -1f : 1f;
        for (int i = 0; i < 3; i++)
        {
            double phase = (_globalTimeSec * 2.8 + i * 0.33) % 1.0;
            float dx = anchorX + dirSign * (petPx * 0.25f + (float)(phase * petPx * 0.45));
            float dy = anchorY - petPx * 0.08f - (float)(phase * petPx * 0.14);
            float r = petPx * (0.08f + (float)(phase * 0.06));
            int alpha = (int)Math.Clamp((1.0 - phase) * 140.0, 0, 140);
            FillEllipseColor(gp, GdiPlusFlat.Argb(alpha, 226, 232, 240), dx - r, dy - r, r * 2f, r * 2f);
        }
    }

    private void DrawSweatEffect(IntPtr gp, float x, float y, float petPx, bool reducedMotion)
    {
        double phase = reducedMotion ? 0.3 : (_globalTimeSec * 1.8) % 1.0;
        float dy = y + (float)(phase * petPx * 0.16);
        int alpha = (int)Math.Clamp(Math.Sin(phase * Math.PI) * 235.0, 60, 235);
        float w = petPx * 0.11f;
        float h = petPx * 0.18f;

        GdiPlusFlat.GdipCreatePath(GdiPlusFlat.FillModeAlternate, out IntPtr path);
        GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(alpha, 56, 189, 248), out IntPtr fill);
        GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(alpha, 255, 255, 255), 1.3f, GdiPlusFlat.UnitPixel, out IntPtr pen);
        try
        {
            GdiPlusFlat.GdipAddPathBezier(path, x, dy, x + w * 0.9f, dy + h * 0.6f, x + w * 0.6f, dy + h, x, dy + h);
            GdiPlusFlat.GdipAddPathBezier(path, x, dy + h, x - w * 0.6f, dy + h, x - w * 0.9f, dy + h * 0.6f, x, dy);
            GdiPlusFlat.GdipClosePathFigure(path);
            GdiPlusFlat.GdipFillPath(gp, fill, path);
            GdiPlusFlat.GdipDrawPath(gp, pen, path);
        }
        finally
        {
            if (path != IntPtr.Zero) GdiPlusFlat.GdipDeletePath(path);
            if (fill != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(fill);
            if (pen != IntPtr.Zero) GdiPlusFlat.GdipDeletePen(pen);
        }
    }

    private static void FillEllipseColor(IntPtr gp, uint argb, float x, float y, float w, float h)
    {
        if (GdiPlusFlat.GdipCreateSolidFill(argb, out IntPtr brush) == 0)
        {
            try { GdiPlusFlat.GdipFillEllipse(gp, brush, x, y, w, h); }
            finally { GdiPlusFlat.GdipDeleteBrush(brush); }
        }
    }

    private static IntPtr CreateRoundedRectPath(float x, float y, float w, float h, float r)
    {
        GdiPlusFlat.GdipCreatePath(GdiPlusFlat.FillModeAlternate, out IntPtr path);
        float d = Math.Max(2f, r * 2f);
        GdiPlusFlat.GdipAddPathArc(path, x, y, d, d, 180, 90);
        GdiPlusFlat.GdipAddPathArc(path, x + w - d, y, d, d, 270, 90);
        GdiPlusFlat.GdipAddPathArc(path, x + w - d, y + h - d, d, d, 0, 90);
        GdiPlusFlat.GdipAddPathArc(path, x, y + h - d, d, d, 90, 90);
        GdiPlusFlat.GdipClosePathFigure(path);
        return path;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_crossfadeImgAttrs != IntPtr.Zero)
        {
            GdipDisposeImageAttributes(_crossfadeImgAttrs);
            _crossfadeImgAttrs = IntPtr.Zero;
        }
        if (_centerFormat != IntPtr.Zero)
        {
            GdiPlusFlat.GdipDeleteStringFormat(_centerFormat);
            _centerFormat = IntPtr.Zero;
        }
        if (_segoeFamily != IntPtr.Zero)
        {
            GdiPlusFlat.GdipDeleteFontFamily(_segoeFamily);
            _segoeFamily = IntPtr.Zero;
        }
    }
}
