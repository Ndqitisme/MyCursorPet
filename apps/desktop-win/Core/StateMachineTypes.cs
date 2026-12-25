namespace MyCursorPet.Core;

public static class PetStateIds
{
    public const string Idle = "idle";
    public const string Walk = "walk";
    public const string Run = "run";
    public const string Sit = "sit";
    public const string Loading = "loading";
    public const string LieDown = "lie_down";
    public const string Sleep = "sleep";
    public const string WakeUp = "wake_up";
    public const string Stretch = "stretch";
    public const string LeftPaw = "left_paw";
    public const string RightPaw = "right_paw";
    public const string BothPaws = "both_paws";
    public const string DragToy = "drag_toy";
    public const string Roll = "roll";
    public const string Voice = "voice";
    public const string PurrTurn = "purr_turn";
    public const string SpinFall = "spin_fall";

    public static readonly string[] All =
    [
        Idle, Walk, Run, Sit, Loading, LieDown, Sleep, WakeUp, Stretch,
        LeftPaw, RightPaw, BothPaws, DragToy, Roll, Voice, PurrTurn, SpinFall
    ];
}

public static class PetDirections
{
    public const string S = "S";
    public const string SW = "SW";
    public const string W = "W";
    public const string NW = "NW";
    public const string N = "N";
    public const string NE = "NE";
    public const string E = "E";
    public const string SE = "SE";

    public static readonly string[] Ordered8 = [S, SW, W, NW, N, NE, E, SE];
    public static readonly string[] Canonical5 = [S, SW, W, NW, N];
    public static readonly string[] AngleSectorsClockwiseFromEast = [E, SE, S, SW, W, NW, N, NE];

    /// <summary>After a short rest the idle pet turns, one view at a time, until its face is visible.</summary>
    public static string TurnTowardViewer(string direction, double idleMs)
    {
        int steps = (int)Math.Floor((idleMs - 350.0) / 90.0) + 1;
        int i = Array.IndexOf(Ordered8, direction);
        int away = i > 4 ? 8 - i : i;
        if (steps <= 0 || away <= 1) return direction;
        int now = Math.Max(1, away - steps);
        return Ordered8[i > 4 ? 8 - now : now];
    }

    public static (string CanonicalView, bool FlipX) ResolveCanonical(string direction) => direction switch
    {
        S => (S, false),
        SW => (SW, false),
        W => (W, false),
        NW => (NW, false),
        N => (N, false),
        SE => (SW, true),
        E => (W, true),
        NE => (NW, true),
        _ => (S, false)
    };
}

public sealed record StateDefinition(
    string Id,
    int Priority,
    double? DefaultDurationMs,
    bool Loop,
    string? NextState,
    string Expression,
    string Effect,
    string? EntrySound);

public sealed record StateMachineEvent
{
    public required string Type { get; init; }
    public double DtMs { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public string? Button { get; init; }
    public double DeltaY { get; init; }
    public double DeltaX { get; init; }
    public string? PropId { get; init; }
    public double? Volume { get; init; }
    public double? DurationMs { get; init; }
    public string? State { get; init; }
    public string? Direction { get; init; }
    public bool Enabled { get; init; }

    public static StateMachineEvent Tick(double dtMs) => new() { Type = "tick", DtMs = dtMs };
    public static StateMachineEvent PointerMove(double x, double y, double dtMs) => new() { Type = "pointer_move", X = x, Y = y, DtMs = dtMs };
    public static StateMachineEvent MouseDown(string button, double dtMs) => new() { Type = "mouse_down", Button = button, DtMs = dtMs };
    public static StateMachineEvent Wheel(double deltaY, double dtMs, double deltaX = 0) => new() { Type = "wheel", DeltaY = deltaY, DeltaX = deltaX, DtMs = dtMs };
    public static StateMachineEvent DragStart(double dtMs, string? propId = null) => new() { Type = "drag_start", PropId = propId, DtMs = dtMs };
    public static StateMachineEvent DragEnd(double dtMs) => new() { Type = "drag_end", DtMs = dtMs };
    public static StateMachineEvent VoiceTrigger(double dtMs, double? volume = null) => new() { Type = "voice_trigger", Volume = volume, DtMs = dtMs };
    public static StateMachineEvent LoadingStart(double dtMs, double? durationMs = null) => new() { Type = "loading_start", DurationMs = durationMs, DtMs = dtMs };
    public static StateMachineEvent LoadingEnd(double dtMs) => new() { Type = "loading_end", DtMs = dtMs };
    public static StateMachineEvent ForceState(string state, double dtMs = 0, string? direction = null, double? durationMs = null) =>
        new() { Type = "force_state", State = state, Direction = direction, DurationMs = durationMs, DtMs = dtMs };
    public static StateMachineEvent SetReducedMotion(bool enabled, double dtMs = 0) =>
        new() { Type = "set_reduced_motion", Enabled = enabled, DtMs = dtMs };
    public static StateMachineEvent Reset() => new() { Type = "reset" };
}

public sealed record StateSnapshot(
    string State,
    string Direction,
    string CanonicalView,
    bool FlipX,
    string Expression,
    string Effect,
    string? Sound,
    double RollAngleDeg,
    int RollDirection,
    double RollSpeedDegPerSec,
    double StateElapsedMs,
    double StillMs,
    bool LoadingActive,
    bool Dragging,
    bool ReducedMotion);
