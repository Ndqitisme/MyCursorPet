namespace MyCursorPet.Core;

public static class PetActIds
{
    public const string Pet = "pet";
    public const string Wash = "wash";
    public const string Knead = "knead";
    public const string EarScratch = "ear_scratch";
    public const string PeekBug = "peek_bug";
    public const string Pounce = "pounce";
    public const string Startle = "startle";

    public static readonly string[] All = [Pet, Wash, Knead, EarScratch, PeekBug, Pounce, Startle];
}

/// <param name="Companion">Beside-the-arrow mode. In replace mode the pet is the pointer, so nothing applies.</param>
/// <param name="Size">Display size; every distance scales with it. All positions share its unit.</param>
/// <param name="PetX">Middle of the pet.</param>
/// <param name="ToyKind">Optional active cursor pointer toy ("laser"/"mouse"/"yarn"/"feather") for hunter alertness boost (MIT port from PawCursor); null keeps exact core-spec defaults.</param>
public readonly record struct ActInput(
    double DtMs, string State, double StateElapsedMs, bool Companion, double Size,
    double PointerX, double PointerY, double PetX, double PetY, double PetVx, double PetVy, double TargetX, double TargetY,
    string? ToyKind = null);

/// <summary>Middle of the pet during a pounce, its height above the ground, and the way it jumps.</summary>
public readonly record struct ActLeap(double X, double Y, double Lift, double Dx, double Dy);

/// <param name="Hold">The pet stays put: the pointer is only reaching over to it.</param>
public readonly record struct ActOutput(string? Act, double ActMs, bool Started, double Speed, bool Hold, ActLeap? Leap);

/// <summary>
/// Decides when the optional extra movements play on top of the 17 states. Same rules and numbers as
/// "acts" in state-machine.spec.json, act-director.ts and ActDirector.swift (checked by acts.tests.json).
/// </summary>
public sealed class ActDirector(Func<double>? random = null)
{
    private const double SpeedTauMs = 40.0;
    private const double ReachSpeed = 350.0;
    private const double ReachSize = 1.0;
    private const double PetMinSpeed = 10.0;
    private const double PetEnterSize = 0.42;
    private const double PetExitSize = 0.6;
    private const double RitualChance = 0.65;
    private const double PounceMinSize = 1.2;
    private const double PounceArmSize = 2.8;
    private const double PounceMaxSize = 5.0;
    private const double PounceChance = 0.5;
    private const double PounceLiftSize = 0.28;
    private const double StartleSpeed = 3000.0;
    private const double StartleSize = 0.35;
    private static readonly (string Id, double Weight)[] Rituals =
        [(PetActIds.Wash, 0.3), (PetActIds.Knead, 0.25), (PetActIds.EarScratch, 0.23), (PetActIds.PeekBug, 0.22)];

    private readonly Func<double> _random = random ?? Random.Shared.NextDouble;
    private string? _act;
    private double _actMs;
    private double _speed;
    private double _lastX = double.NaN;
    private double _lastY = double.NaN;
    private double _charge;
    private double _ritualAtMs = -1.0;
    private double _ritualWaitMs = 6000.0;
    private double _pounceWaitMs;
    private double _startleWaitMs;
    private string? _pending;
    private double _pinnedMs;   // petting asked for by code has no hand to keep it going
    private bool _armed;
    private double _fromX, _fromY, _toX, _toY, _slideX, _slideY;

    /// <summary>Play an act on request. A pounce with nowhere to go is a hop on the spot.</summary>
    public void Play(string id) => _pending = id;

    /// <param name="durations">Length in ms of each act the skin really has.</param>
    public ActOutput Update(in ActInput i, IReadOnlyDictionary<string, double> durations)
    {
        string? was = _act;
        bool resting = i.State is PetStateIds.Idle or PetStateIds.Sit or PetStateIds.LieDown or PetStateIds.Sleep;
        bool moving = i.State is PetStateIds.Idle or PetStateIds.Walk or PetStateIds.Run;
        double stepX = double.IsNaN(_lastX) ? 0.0 : i.PointerX - _lastX;
        double stepY = double.IsNaN(_lastY) ? 0.0 : i.PointerY - _lastY;
        double step = Hypot(stepX, stepY);
        _lastX = i.PointerX;
        _lastY = i.PointerY;
        if (i.DtMs > 0.0)
            _speed += (step / i.DtMs * 1000.0 - _speed) * (1.0 - Math.Exp(-i.DtMs / SpeedTauMs));

        _pinnedMs = Math.Max(0.0, _pinnedMs - i.DtMs);
        double dist = Hypot(i.PointerX - i.PetX, i.PointerY - i.PetY) / i.Size;
        _ritualWaitMs = Math.Max(0.0, _ritualWaitMs - i.DtMs);
        _pounceWaitMs = Math.Max(0.0, _pounceWaitMs - i.DtMs);
        _startleWaitMs = Math.Max(0.0, _startleWaitMs - i.DtMs);

        // Petting builds up while the pointer strokes the pet and fades once it leaves.
        bool hasPet = durations.TryGetValue(PetActIds.Pet, out double petMs);
        bool canPet = i.Companion && hasPet && resting && i.State != PetStateIds.Sleep;
        bool petting = _act == PetActIds.Pet;
        bool stroking = canPet && _speed >= PetMinSpeed && _speed <= ReachSpeed * (petting ? 1.4 : 1.0) &&
                        dist <= (petting ? PetExitSize : PetEnterSize);
        _charge = stroking
            ? Math.Min(1.5, _charge + i.DtMs / 1000.0 * 3.4)
            : Math.Max(0.0, _charge - i.DtMs / 1000.0 * (petting && dist <= PetExitSize ? 0.75 : 2.8));

        if (_act is not null)
        {
            _actMs += i.DtMs;
            bool over = petting
                ? !resting || (_pinnedMs <= 0.0 && _charge <= 0.1)
                : _actMs >= durations.GetValueOrDefault(_act);
            bool allowed = _act switch
            {
                PetActIds.Pounce => moving,
                PetActIds.Startle => resting || moving,
                _ => resting
            };
            if (over || !allowed)
            {
                if (_act == PetActIds.Pounce) _pounceWaitMs = 3500.0 + _random() * 2000.0;
                _act = null;
            }
        }

        if (_pending is not null && durations.ContainsKey(_pending))
        {
            _act = _pending;
            _actMs = 0.0;
            if (_act == PetActIds.Pet) _pinnedMs = 2.0 * petMs;
            Aim(i);
        }
        else if (_act is null || (_act is not (PetActIds.Pet or PetActIds.Pounce or PetActIds.Startle) && canPet && _charge >= 0.65))
        {
            string? next = canPet && _charge >= 0.65 ? PetActIds.Pet : Choose(i, durations, resting, moving, dist, stepX, stepY, step);
            if (next is not null)
            {
                _act = next;
                _actMs = 0.0;
            }
        }
        _pending = null;
        if (i.State != PetStateIds.Sit) _ritualAtMs = -1.0;

        bool hold = i.Companion && hasPet && resting && (_act == PetActIds.Pet || (dist < ReachSize && _speed < ReachSpeed));
        return new ActOutput(
            _act,
            _actMs,
            _act is not null && (_act != was || _actMs == 0.0),
            _speed,
            hold || _act == PetActIds.Startle,
            _act == PetActIds.Pounce ? Leap(i, durations[PetActIds.Pounce]) : null);
    }

    private string? Choose(in ActInput i, IReadOnlyDictionary<string, double> durations, bool resting, bool moving, double dist, double stepX, double stepY, double step)
    {
        if (!i.Companion) return null;
        if (durations.ContainsKey(PetActIds.Startle) && resting && i.State != PetStateIds.Sleep && _startleWaitMs <= 0.0 && _speed > StartleSpeed)
        {
            // Nearest point of this frame's pointer path, so a very fast pass is not missed between two frames.
            double u = step > 0.0
                ? Math.Clamp(((i.PetX - i.PointerX + stepX) * stepX + (i.PetY - i.PointerY + stepY) * stepY) / (step * step), 0.0, 1.0)
                : 1.0;
            double near = Hypot(i.PointerX - stepX * (1.0 - u) - i.PetX, i.PointerY - stepY * (1.0 - u) - i.PetY) / i.Size;
            if (near < StartleSize)
            {
                _startleWaitMs = 12000.0;
                return PetActIds.Startle;
            }
        }

        double gap = Hypot(i.TargetX - i.PetX, i.TargetY - i.PetY) / i.Size;
        if (durations.ContainsKey(PetActIds.Pounce) && moving)
        {
            // Toy-cursor reaction (MIT port from PawCursor Kitten.cs): prey toys (laser/mouse) lower pounce gap
            // and raise pounce probability; play toys (yarn/feather) apply a lighter boost.
            bool preyToy = i.ToyKind is "laser" or "mouse";
            bool playToy = i.ToyKind is "yarn" or "feather";
            double armSize = preyToy ? 2.2 : playToy ? 2.5 : PounceArmSize;
            double chance = preyToy ? 0.72 : playToy ? 0.62 : PounceChance;

            if (gap > armSize && !_armed && _pounceWaitMs <= 0.0)
            {
                _armed = _random() < chance;
                // One draw per dash: a lost draw waits for the next one.
                if (!_armed) _pounceWaitMs = 1500.0;
            }
            if (_armed && gap < PounceMinSize) _armed = false;
            // The pointer has stopped with the pet still far behind: jump the rest.
            if (_armed && _speed < ReachSpeed * 2.0 && gap <= PounceMaxSize)
            {
                _armed = false;
                Aim(i);
                return PetActIds.Pounce;
            }
        }
        else
        {
            _armed = false;
        }

        if (i.State != PetStateIds.Sit || dist >= 4.0) return null;
        if (_ritualAtMs < 0.0)
            _ritualAtMs = _ritualWaitMs > 0.0 ? double.PositiveInfinity : 600.0 + _random() * 1600.0;
        if (i.StateElapsedMs < _ritualAtMs) return null;
        _ritualAtMs = double.PositiveInfinity;

        double total = 0.0;
        string? last = null;
        foreach (var (id, weight) in Rituals)
        {
            if (!durations.ContainsKey(id)) continue;
            total += weight;
            last = id;
        }
        if (last is null || _random() >= RitualChance) return null;
        _ritualWaitMs = 20000.0 + _random() * 10000.0;
        double r = _random() * total;
        foreach (var (id, weight) in Rituals)
        {
            if (durations.ContainsKey(id) && (r -= weight) < 0.0) return id;
        }
        return last;
    }

    /// <summary>Take off from here; part of the running speed carries into the crouch.</summary>
    private void Aim(in ActInput i)
    {
        double v = Hypot(i.PetVx, i.PetVy);
        double k = v > 0.0 ? Math.Min(0.45, 1.5 * i.Size / v) : 0.0;
        _fromX = i.PetX;
        _fromY = i.PetY;
        _slideX = i.PetVx * k;
        _slideY = i.PetVy * k;
    }

    /// <summary>Crouch and slide to a stop, fly on a parabola, land.</summary>
    private ActLeap Leap(in ActInput i, double durationMs)
    {
        double u = Math.Clamp(_actMs / durationMs, 0.0, 1.0);
        if (u < 0.26)
        {
            double k = (1.0 - u / 0.26) * (i.DtMs / 1000.0);
            _fromX += _slideX * k;
            _fromY += _slideY * k;
        }
        if (u < 0.52)
        {
            _toX = i.TargetX;
            _toY = i.TargetY;
            double far = Hypot(_toX - _fromX, _toY - _fromY);
            double max = PounceMaxSize * i.Size;
            if (far > max)
            {
                _toX = _fromX + (_toX - _fromX) * max / far;
                _toY = _fromY + (_toY - _fromY) * max / far;
            }
        }
        double s = Math.Clamp((u - 0.26) / 0.52, 0.0, 1.0);
        double flight = 1.0 - Math.Pow(1.0 - s, 1.32);
        return new ActLeap(
            _fromX + (_toX - _fromX) * flight,
            _fromY + (_toY - _fromY) * flight,
            PounceLiftSize * i.Size * Math.Pow(4.0 * s * (1.0 - s), 0.92),
            _toX - _fromX,
            _toY - _fromY);
    }

    private static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);
}
