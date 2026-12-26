namespace MyCursorPet.Core;

/// <summary>
/// Deterministic cross-platform cursor pet state machine implementing
/// packages/core-spec/state-machine.spec.json (schemaVersion 1.0.0).
/// </summary>
public sealed class StateMachine
{
    // Stillness thresholds (ms)
    public const double SitAfterMs = 3000.0;
    public const double LieDownAfterMs = 8000.0;
    public const double SleepAfterMs = 14000.0;

    // Movement thresholds (DIP / DIP per second / ms)
    public const double DirectionMinDeltaPx = 2.0;
    public const double DirectionLeashPx = 10.0;
    public const double DirectionHysteresisDeg = 6.0;
    public const double MovementActiveThresholdPx = 2.0;
    public const double WakeMovementThresholdPx = 4.0;
    public const double WalkSpeedPxPerSec = 40.0;
    public const double RunSpeedPxPerSec = 650.0;
    public const double RunToWalkSpeedPxPerSec = 480.0;
    public const double LocomotionStopGraceMs = 120.0;

    // Shake detector constants
    public const double ShakeWindowMs = 600.0;
    public const double ShakeHardWindowMs = 900.0;
    public const double ShakeMinSegmentPx = 18.0;
    public const int GentleMinReversals = 3;
    public const double GentleMinDistancePx = 120.0;
    public const int HardMinReversals = 5;
    public const double HardMinDistancePx = 420.0;
    public const double PurrCooldownMs = 800.0;

    // Scroll roll constants
    public const double RollHoldMs = 450.0;
    public const double DegPerWheelUnit = 1.5;
    public const double MinDtMsForSpeed = 16.0;
    public const double MaxSpeedDegPerSec = 1080.0;

    public static readonly IReadOnlyDictionary<string, StateDefinition> States = new Dictionary<string, StateDefinition>(StringComparer.Ordinal)
    {
        [PetStateIds.Idle]      = new(PetStateIds.Idle,      10,  null,   true,  null,                "neutral",      "none",          null),
        [PetStateIds.Sit]       = new(PetStateIds.Sit,       10,  null,   true,  null,                "puppy_plead",  "none",          null),
        [PetStateIds.LieDown]   = new(PetStateIds.LieDown,   10,  null,   true,  null,                "sleepy",       "none",          null),
        [PetStateIds.Sleep]     = new(PetStateIds.Sleep,     10,  null,   true,  null,                "sleepy",       "zzz",           "sleep"),
        [PetStateIds.Walk]      = new(PetStateIds.Walk,      20,  null,   true,  null,                "neutral",      "none",          null),
        [PetStateIds.Run]       = new(PetStateIds.Run,       30,  null,   true,  null,                "cheeky",       "dust",          null),
        [PetStateIds.Stretch]   = new(PetStateIds.Stretch,   45,  800.0,  false, PetStateIds.Idle,    "neutral",      "none",          null),
        [PetStateIds.Loading]   = new(PetStateIds.Loading,   60,  null,   true,  null,                "chaotic_rage", "sweat",         "loading"),
        [PetStateIds.Roll]      = new(PetStateIds.Roll,      65,  450.0,  true,  null,                "happy_purr",   "none",          "roll"),
        [PetStateIds.Voice]     = new(PetStateIds.Voice,     70,  700.0,  false, null,                "chaotic_rage", "speech_bubble", "voice"),
        [PetStateIds.PurrTurn]  = new(PetStateIds.PurrTurn,  75,  1100.0, false, null,                "happy_purr",   "hearts",        "purr_turn"),
        [PetStateIds.LeftPaw]   = new(PetStateIds.LeftPaw,   80,  350.0,  false, null,                "cheeky",       "impact_left",   "left_paw"),
        [PetStateIds.RightPaw]  = new(PetStateIds.RightPaw,  80,  350.0,  false, null,                "cheeky",       "impact_right",  "right_paw"),
        [PetStateIds.BothPaws]  = new(PetStateIds.BothPaws,  80,  550.0,  false, null,                "chaotic_rage", "impact_both",   "both_paws"),
        [PetStateIds.WakeUp]    = new(PetStateIds.WakeUp,    85,  550.0,  false, PetStateIds.Stretch, "surprised",    "none",          "wake_up"),
        [PetStateIds.DragToy]   = new(PetStateIds.DragToy,   90,  null,   true,  null,                "cheeky",       "none",          "drag_toy"),
        [PetStateIds.SpinFall]  = new(PetStateIds.SpinFall,  100, 1400.0, false, null,                "dizzy",        "stars",         "spin_fall"),
    };

    private readonly record struct ShakeSample(double TimeMs, double Dx, double Dy, double Dist);

    private string _state = PetStateIds.Idle;
    private string _direction = PetDirections.S;
    private string _canonicalView = PetDirections.S;
    private bool _flipX;
    private string _expression = "neutral";
    private string _effect = "none";
    private string? _sound;
    private double _nowMs;
    private double _stateElapsedMs;
    private double? _stateDurationMs;
    private double _stillMs;
    private double _noMoveMs;
    private bool _hasPointer;
    private double _pointerX;
    private double _pointerY;
    // Trails the pointer on a short leash, so hand jitter does not flip the facing direction.
    private double _anchorX;
    private double _anchorY;
    private readonly List<ShakeSample> _shakeSamples = new(64);
    private double _purrCooldownUntilMs;
    private double _rollAngleDeg;
    private int _rollDirection;
    private double _rollSpeedDegPerSec;
    private bool _dragging;
    private string? _activePropId;
    private bool _loadingActive;
    private double? _loadingRemainingMs;
    private bool _reducedMotion;

    public StateMachine()
    {
        Reset();
    }

    public string? ActivePropId => _activePropId;
    public double NowMs => _nowMs;

    public void Reset()
    {
        var def = States[PetStateIds.Idle];
        var (view, flip) = PetDirections.ResolveCanonical(PetDirections.S);
        _state = PetStateIds.Idle;
        _direction = PetDirections.S;
        _canonicalView = view;
        _flipX = flip;
        _expression = def.Expression;
        _effect = def.Effect;
        _sound = null;
        _nowMs = 0.0;
        _stateElapsedMs = 0.0;
        _stateDurationMs = def.DefaultDurationMs;
        _stillMs = 0.0;
        _noMoveMs = 0.0;
        _hasPointer = false;
        _pointerX = 0.0;
        _pointerY = 0.0;
        _anchorX = 0.0;
        _anchorY = 0.0;
        _shakeSamples.Clear();
        _purrCooldownUntilMs = 0.0;
        _rollAngleDeg = 0.0;
        _rollDirection = 0;
        _rollSpeedDegPerSec = 0.0;
        _dragging = false;
        _activePropId = null;
        _loadingActive = false;
        _loadingRemainingMs = null;
        _reducedMotion = false;
    }

    /// <summary>Move the pointer reference without treating it as motion (the pointer is reaching over to the pet).</summary>
    public void SyncPointer(double x, double y)
    {
        _pointerX = _anchorX = x;
        _pointerY = _anchorY = y;
    }

    /// <summary>The motion so far was not a hand shaking the pointer.</summary>
    public void ForgetShake() => _shakeSamples.Clear();

    /// <summary>
    /// Keeps stillness below `SleepAfterMs` when the user disables "Nap when away" (`AllowSleep = false`)
    /// without altering the deterministic core-spec `Step()` contract.
    /// </summary>
    public void ClampStillnessBeforeSleep()
    {
        if (_stillMs > SleepAfterMs - 500.0)
            _stillMs = SleepAfterMs - 500.0;
        if (_state == PetStateIds.Sleep)
            EnterState(PetStateIds.Idle, false, null, emitSound: false, false, null);
    }

    public StateSnapshot Snapshot() => new(
        _state,
        _direction,
        _canonicalView,
        _flipX,
        _expression,
        _effect,
        _sound,
        _rollAngleDeg,
        _rollDirection,
        _rollSpeedDegPerSec,
        _stateElapsedMs,
        _stillMs,
        _loadingActive,
        _dragging,
        _reducedMotion);

    public StateSnapshot Step(StateMachineEvent ev)
    {
        double dtMs = ev.DtMs;
        _sound = null;

        // 1. Reset
        if (ev.Type == "reset")
        {
            Reset();
            return Snapshot();
        }

        // 2. Clock & timed loading countdown
        _nowMs += dtMs;
        bool transitionedByExpiry = false;
        if (_loadingActive && _loadingRemainingMs.HasValue)
        {
            _loadingRemainingMs = _loadingRemainingMs.Value - dtMs;
            if (_loadingRemainingMs.Value <= 0.0)
            {
                _loadingActive = false;
                _loadingRemainingMs = null;
                if (_state == PetStateIds.Loading)
                {
                    ReturnToRestingState();
                    transitionedByExpiry = true;
                }
            }
        }

        // 3. Control events
        if (ev.Type == "set_reduced_motion")
        {
            _reducedMotion = ev.Enabled;
            if (_reducedMotion)
            {
                _shakeSamples.Clear();
                _dragging = false;
                _activePropId = null;
                _loadingActive = false;
                _loadingRemainingMs = null;
                _stillMs = 0.0;
                EnterState(PetStateIds.Idle, hasDurationOverride: false, durationOverride: null, emitSound: false, hasSoundOverride: false, soundOverride: null);
            }
            return Snapshot();
        }

        if (ev.Type == "force_state")
        {
            if (string.IsNullOrEmpty(ev.State) || !States.ContainsKey(ev.State))
                throw new ArgumentException($"Unknown force_state target: {ev.State}");

            if (!string.IsNullOrEmpty(ev.Direction))
                SetDirection(ev.Direction);

            // A timed drag ends by itself; only an open-ended one waits for drag_end.
            _dragging = ev.State == PetStateIds.DragToy && !(ev.DurationMs is > 0.0);
            bool indefiniteOverride = ev.DurationMs.HasValue && ev.DurationMs.Value < 0.0;
            if (ev.State == PetStateIds.Loading)
            {
                _loadingActive = true;
                _loadingRemainingMs = ev.DurationMs is > 0.0 ? ev.DurationMs : null;
            }
            else
            {
                _loadingActive = false;
                _loadingRemainingMs = null;
            }

            _stillMs = ev.State switch
            {
                PetStateIds.Sit => SitAfterMs,
                PetStateIds.LieDown => LieDownAfterMs,
                PetStateIds.Sleep => SleepAfterMs,
                _ => 0.0
            };

            EnterState(
                ev.State,
                hasDurationOverride: ev.DurationMs.HasValue,
                durationOverride: indefiniteOverride ? null : ev.DurationMs,
                emitSound: true,
                hasSoundOverride: false,
                soundOverride: null);
            return Snapshot();
        }

        // 4. Reduced motion guard
        if (_reducedMotion)
            return Snapshot();

        // 5. Advance timed state expiry
        _stateElapsedMs += dtMs;
        if (_stateDurationMs.HasValue && _stateElapsedMs >= _stateDurationMs.Value)
        {
            ReturnToRestingState();
            transitionedByExpiry = true;
        }

        // 6. Dispatch input event
        bool isStationary = false;

        switch (ev.Type)
        {
            case "tick":
                isStationary = true;
                break;

            case "loading_start":
                _loadingActive = true;
                _loadingRemainingMs = ev.DurationMs is > 0.0 ? ev.DurationMs : null;
                if (CurrentPriority() <= States[PetStateIds.Loading].Priority)
                {
                    EnterState(
                        PetStateIds.Loading,
                        hasDurationOverride: true,
                        durationOverride: null,
                        emitSound: _state != PetStateIds.Loading,
                        hasSoundOverride: false,
                        soundOverride: null);
                }
                break;

            case "loading_end":
                _loadingActive = false;
                _loadingRemainingMs = null;
                if (_state == PetStateIds.Loading)
                    ReturnToRestingState();
                break;

            case "drag_start":
                _dragging = true;
                _activePropId = ev.PropId ?? "default";
                _stillMs = 0.0;
                if (CurrentPriority() < States[PetStateIds.DragToy].Priority)
                {
                    EnterState(PetStateIds.DragToy, false, null, emitSound: true, false, null);
                }
                break;

            case "drag_end":
                _dragging = false;
                _activePropId = null;
                if (_state == PetStateIds.DragToy)
                    ReturnToRestingState();
                break;

            case "mouse_down":
            {
                string target = ev.Button switch
                {
                    "left" => PetStateIds.LeftPaw,
                    "right" => PetStateIds.RightPaw,
                    "middle" => PetStateIds.BothPaws,
                    _ => throw new ArgumentException($"Unknown mouse button: {ev.Button}")
                };
                if (CurrentPriority() <= States[target].Priority)
                {
                    EnterState(target, false, null, emitSound: true, false, null);
                }
                break;
            }

            case "voice_trigger":
                if (CurrentPriority() <= States[PetStateIds.Voice].Priority)
                {
                    bool muted = ev.Volume.HasValue && ev.Volume.Value <= 0.0;
                    EnterState(
                        PetStateIds.Voice,
                        false,
                        null,
                        emitSound: !muted,
                        hasSoundOverride: true,
                        soundOverride: muted ? null : "voice");
                }
                break;

            case "wheel":
            {
                double deltaY = ev.DeltaY;
                if (deltaY != 0.0 && CurrentPriority() <= States[PetStateIds.Roll].Priority)
                {
                    double dAngle = deltaY * DegPerWheelUnit;
                    _rollAngleDeg = (((_rollAngleDeg + dAngle) % 360.0) + 360.0) % 360.0;
                    _rollDirection = deltaY > 0.0 ? 1 : -1;
                    double effDt = Math.Max(dtMs, MinDtMsForSpeed);
                    double rawSpeed = (dAngle / effDt) * 1000.0;
                    _rollSpeedDegPerSec = Math.Clamp(rawSpeed, -MaxSpeedDegPerSec, MaxSpeedDegPerSec);
                    _stillMs = 0.0;
                    if (_state == PetStateIds.Roll)
                    {
                        _stateElapsedMs = 0.0;
                        _stateDurationMs = RollHoldMs;
                    }
                    else
                    {
                        EnterState(PetStateIds.Roll, true, RollHoldMs, emitSound: true, false, null);
                    }
                }
                break;
            }

            case "pointer_move":
            {
                double dx = 0.0;
                double dy = 0.0;
                double dist = 0.0;
                double speedPxPerSec = 0.0;

                if (!_hasPointer)
                {
                    _hasPointer = true;
                    _pointerX = ev.X;
                    _pointerY = ev.Y;
                    _anchorX = ev.X;
                    _anchorY = ev.Y;
                }
                else
                {
                    dx = ev.X - _pointerX;
                    dy = ev.Y - _pointerY;
                    dist = Math.Sqrt(dx * dx + dy * dy);
                    _pointerX = ev.X;
                    _pointerY = ev.Y;
                    speedPxPerSec = dtMs > 0.0 ? (dist / dtMs) * 1000.0 : 0.0;
                }

                double leashX = ev.X - _anchorX;
                double leashY = ev.Y - _anchorY;
                double leash = Math.Sqrt(leashX * leashX + leashY * leashY);
                bool taut = leash > DirectionLeashPx;
                if ((dist >= DirectionMinDeltaPx || taut) && leash >= DirectionMinDeltaPx)
                    TurnTo(leashX, leashY, dist);
                if (taut)
                {
                    _anchorX = ev.X - leashX / leash * DirectionLeashPx;
                    _anchorY = ev.Y - leashY / leash * DirectionLeashPx;
                }

                if (dist > 0.0 && _state != PetStateIds.SpinFall)
                {
                    _shakeSamples.Add(new ShakeSample(_nowMs, dx, dy, dist));
                    var hard = EvaluateShake(ShakeHardWindowMs);
                    if (hard.Reversals >= HardMinReversals && hard.TotalDistancePx >= HardMinDistancePx)
                    {
                        EnterState(PetStateIds.SpinFall, false, null, emitSound: true, false, null);
                        return Snapshot();
                    }
                    var (reversals, totalDistancePx) = EvaluateShake(ShakeWindowMs);
                    if (reversals >= GentleMinReversals &&
                        totalDistancePx >= GentleMinDistancePx &&
                        _nowMs >= _purrCooldownUntilMs &&
                        CurrentPriority() < States[PetStateIds.PurrTurn].Priority)
                    {
                        EnterState(PetStateIds.PurrTurn, false, null, emitSound: true, false, null);
                        return Snapshot();
                    }
                }

                if (dist < MovementActiveThresholdPx)
                {
                    isStationary = true;
                }
                else if (_state == PetStateIds.Sleep)
                {
                    if (dist >= WakeMovementThresholdPx)
                    {
                        _noMoveMs = 0.0;
                        EnterState(PetStateIds.WakeUp, false, null, emitSound: true, false, null);
                    }
                }
                else if (CurrentPriority() <= States[PetStateIds.Run].Priority)
                {
                    _stillMs = 0.0;
                    string target = _state;
                    if (speedPxPerSec >= RunSpeedPxPerSec)
                    {
                        _noMoveMs = 0.0;
                        target = PetStateIds.Run;
                    }
                    else if (_state == PetStateIds.Run && speedPxPerSec >= RunToWalkSpeedPxPerSec)
                    {
                        _noMoveMs = 0.0;
                        target = PetStateIds.Run;
                    }
                    else if (speedPxPerSec >= WalkSpeedPxPerSec)
                    {
                        _noMoveMs = 0.0;
                        target = PetStateIds.Walk;
                    }
                    else if (_state is PetStateIds.Sit or PetStateIds.LieDown)
                    {
                        if (dist >= WakeMovementThresholdPx)
                        {
                            _noMoveMs = 0.0;
                            target = PetStateIds.Idle;
                        }
                    }
                    else if (_state is PetStateIds.Walk or PetStateIds.Run)
                    {
                        isStationary = true;
                    }

                    if (!isStationary && target != _state)
                    {
                        EnterState(target, false, null, emitSound: true, false, null);
                    }
                }
                break;
            }

            default:
                throw new ArgumentException($"Unknown event type: {ev.Type}");
        }

        // 7. Stationary progression (locomotion stop grace & stillness chain)
        if (isStationary && !transitionedByExpiry)
        {
            if (_state is PetStateIds.Walk or PetStateIds.Run)
            {
                _noMoveMs += dtMs;
                if (_stateDurationMs is null && _noMoveMs >= LocomotionStopGraceMs)
                    ReturnToRestingState();
            }
            else if (IsPassiveState(_state))
            {
                _stillMs += dtMs;
                if (_stillMs >= SleepAfterMs && _state != PetStateIds.Sleep)
                {
                    EnterState(PetStateIds.Sleep, false, null, emitSound: true, false, null);
                }
                else if (_stillMs >= LieDownAfterMs && _stillMs < SleepAfterMs && _state != PetStateIds.LieDown)
                {
                    EnterState(PetStateIds.LieDown, false, null, emitSound: true, false, null);
                }
                else if (_stillMs >= SitAfterMs && _stillMs < LieDownAfterMs && _state != PetStateIds.Sit)
                {
                    EnterState(PetStateIds.Sit, false, null, emitSound: true, false, null);
                }
            }
        }

        return Snapshot();
    }

    private static bool IsPassiveState(string state) =>
        state is PetStateIds.Idle or PetStateIds.Sit or PetStateIds.LieDown or PetStateIds.Sleep;

    private int CurrentPriority() => States[_state].Priority;

    private void SetDirection(string dir)
    {
        var (view, flip) = PetDirections.ResolveCanonical(dir);
        _direction = dir;
        _canonicalView = view;
        _flipX = flip;
    }

    public static string DirectionFromDelta(double dx, double dy)
    {
        double angleDeg = Math.Atan2(dy, dx) * 180.0 / Math.PI;
        double norm = ((angleDeg % 360.0) + 360.0) % 360.0;
        int sector = (int)Math.Floor(((norm + 22.5) % 360.0) / 45.0);
        return PetDirections.AngleSectorsClockwiseFromEast[sector];
    }

    private void EnterState(
        string nextState,
        bool hasDurationOverride,
        double? durationOverride,
        bool emitSound,
        bool hasSoundOverride,
        string? soundOverride)
    {
        var def = States[nextState];
        _state = nextState;
        _stateElapsedMs = 0.0;
        _stateDurationMs = hasDurationOverride ? durationOverride : def.DefaultDurationMs;
        _expression = def.Expression;
        _effect = def.Effect;
        _sound = hasSoundOverride ? soundOverride : (emitSound ? def.EntrySound : null);

        if (nextState == PetStateIds.SpinFall)
            _shakeSamples.Clear();

        if (nextState == PetStateIds.PurrTurn && _stateDurationMs.HasValue)
            _purrCooldownUntilMs = _nowMs + _stateDurationMs.Value + PurrCooldownMs;

        if (nextState == PetStateIds.Idle)
        {
            _noMoveMs = 0.0;
            _rollDirection = 0;
            _rollSpeedDegPerSec = 0.0;
        }

        if (!IsPassiveState(nextState))
            _stillMs = 0.0;
    }

    private void ReturnToRestingState()
    {
        var def = States[_state];
        if (def.NextState is not null && _stateDurationMs.HasValue && _stateElapsedMs >= _stateDurationMs.Value)
        {
            EnterState(def.NextState, false, null, emitSound: true, false, null);
            return;
        }

        if (_dragging)
        {
            EnterState(PetStateIds.DragToy, false, null, emitSound: false, false, null);
        }
        else if (_loadingActive)
        {
            EnterState(PetStateIds.Loading, false, null, emitSound: false, false, null);
        }
        else
        {
            _stillMs = 0.0;
            EnterState(PetStateIds.Idle, false, null, emitSound: false, false, null);
        }
    }

    /// <summary>Faces along (dx, dy), but on a step shorter than the leash keeps the current view until the angle is clearly past the sector edge.</summary>
    private void TurnTo(double dx, double dy, double dist)
    {
        double center = Array.IndexOf(PetDirections.AngleSectorsClockwiseFromEast, _direction) * 45.0;
        double off = Math.Abs(Math.IEEERemainder(Math.Atan2(dy, dx) * 180.0 / Math.PI - center, 360.0));
        if (dist >= DirectionLeashPx || off > 22.5 + DirectionHysteresisDeg)
            SetDirection(DirectionFromDelta(dx, dy));
    }

    private (int Reversals, double TotalDistancePx) EvaluateShake(double windowMs)
    {
        double cutoff = _nowMs - ShakeHardWindowMs;
        double from = _nowMs - windowMs;
        int removeCount = 0;
        while (removeCount < _shakeSamples.Count && _shakeSamples[removeCount].TimeMs < cutoff)
            removeCount++;
        if (removeCount > 0)
            _shakeSamples.RemoveRange(0, removeCount);

        double totalDistancePx = 0.0;
        double accX = 0.0;
        int lastDirX = 0;
        int reversalsX = 0;
        double accY = 0.0;
        int lastDirY = 0;
        int reversalsY = 0;

        for (int i = 0; i < _shakeSamples.Count; i++)
        {
            var s = _shakeSamples[i];
            if (s.TimeMs < from) continue;
            totalDistancePx += s.Dist;

            accX += s.Dx;
            if (Math.Abs(accX) >= ShakeMinSegmentPx)
            {
                int dir = accX > 0.0 ? 1 : -1;
                if (lastDirX != 0 && dir != lastDirX) reversalsX++;
                lastDirX = dir;
                accX = 0.0;
            }

            accY += s.Dy;
            if (Math.Abs(accY) >= ShakeMinSegmentPx)
            {
                int dir = accY > 0.0 ? 1 : -1;
                if (lastDirY != 0 && dir != lastDirY) reversalsY++;
                lastDirY = dir;
                accY = 0.0;
            }
        }

        return (Math.Max(reversalsX, reversalsY), totalDistancePx);
    }
}
