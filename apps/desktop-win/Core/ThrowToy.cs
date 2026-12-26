namespace MyCursorPet.Core;

public readonly record struct ToyBounds(double Left, double Top, double Right, double Bottom);

/// <param name="Unit">Screen px per logical px: speeds are logical.</param>
/// <param name="Size">Pet display size, screen px like every position here.</param>
/// <param name="Down">Left button is down.</param>
/// <param name="PetX">Middle of the pet.</param>
/// <param name="OffsetX">Where that middle rests relative to the pointer.</param>
/// <param name="CanChase">The pet may leave the pointer: beside-the-arrow mode, motion allowed.</param>
/// <param name="Bounds">Screen the toy is on.</param>
public readonly record struct ToyInput(
    double DtMs, double Unit, double Size, double Radius, double PointerX, double PointerY, bool Down,
    double PetX, double PetY, double OffsetX, double OffsetY, bool CanChase, ToyBounds Bounds);

/// <param name="Spin">Radians.</param>
/// <param name="Look">Where the pet should think the pointer is; null = the real pointer.</param>
/// <param name="Paw">"left" or "right" on the frame the pet bats the toy.</param>
public readonly record struct ToyOutput(double X, double Y, double Spin, bool Held, (double X, double Y)? Look, string? Paw);

/// <summary>
/// The skin's own toy loose on the screen: drag it, throw it, knock it with a fast pointer. After a throw the
/// pet runs after it and bats it about, then comes back. The pet's side of it is only a stand-in pointer.
/// Same rules and numbers as "toy" in state-machine.spec.json and throw-toy.ts (checked by toy.tests.json).
/// </summary>
public sealed class ThrowToy(Func<double>? random = null)
{
    private const double Friction = 1.5;
    private const double Bounce = 0.7;
    private const double StopSpeed = 3.0;
    private const double MaxThrow = 1600.0;
    private const double KnockSpeed = 420.0;
    private const double ChaseSpeed = 120.0;
    private const double LookSpeed = 2500.0;   // below the startle speed, or the pet would jump at its own toy
    private const int Bats = 3;
    private const double BatPauseMs = 450.0;
    private const double ChaseMaxMs = 9000.0;

    private readonly Func<double> _random = random ?? Random.Shared.NextDouble;
    private double _x, _y, _vx, _vy, _spin;
    private bool _held;
    private double _lastX = double.NaN;
    private double _lastY = double.NaN;
    private (double X, double Y)? _look;
    private bool _chasing;
    private double _chaseMs;
    private int _bats;
    private double _batWaitMs;

    public bool Present { get; private set; }
    public double X => _x;
    public double Y => _y;

    /// <summary>Throw a new one from here, sideways.</summary>
    public void Toss(double x, double y, double unit)
    {
        Present = true;
        _held = false;
        _x = x;
        _y = y;
        double speed = 380.0 + _random() * 240.0;
        _vx = (_random() < 0.5 ? -speed : speed) * unit;
        _vy = (_random() * 600.0 - 300.0) * unit;
        Chase();
    }

    /// <summary>The user has pressed on the toy; it is let go when Down ends.</summary>
    public void Grab()
    {
        _held = Present;
        _chasing = false;
        _vx = _vy = 0.0;
    }

    public void PutAway() => Present = _held = _chasing = false;

    public ToyOutput Update(in ToyInput i)
    {
        double dt = i.DtMs / 1000.0;
        double stepX = double.IsNaN(_lastX) ? 0.0 : i.PointerX - _lastX;
        double stepY = double.IsNaN(_lastY) ? 0.0 : i.PointerY - _lastY;
        _lastX = i.PointerX;
        _lastY = i.PointerY;

        string? paw = null;
        if (Present && dt > 0.0)
        {
            if (_held) Carry(i, stepX / dt, stepY / dt);
            else Roll(i, dt, stepX / dt, stepY / dt);
            paw = Bat(i);
        }
        if (_chasing || _look is not null) MoveLook(i, dt);
        return new ToyOutput(_x, _y, _spin, _held, _look, paw);
    }

    private void Chase()
    {
        _chasing = true;
        _chaseMs = 0.0;
        _bats = Bats;
        _batWaitMs = 0.0;
    }

    private void Carry(in ToyInput i, double pvx, double pvy)
    {
        if (i.Down)
        {
            double f = 1.0 - Math.Exp(-i.DtMs / 39.0);
            _vx += (pvx - _vx) * f;
            _vy += (pvy - _vy) * f;
            _spin += (i.PointerX - _x) / i.Radius;
            _x = i.PointerX;
            _y = i.PointerY;
            return;
        }
        _held = false;
        double speed = Hypot(_vx, _vy);
        double k = Math.Min(1.0, MaxThrow * i.Unit / Math.Max(speed, 1.0));
        _vx *= k;
        _vy *= k;
        if (speed > ChaseSpeed * i.Unit) Chase();
    }

    private void Roll(in ToyInput i, double dt, double pvx, double pvy)
    {
        double ox = _x - i.PointerX;
        double oy = _y - i.PointerY;
        double gap = Hypot(ox, oy);
        double speed = Hypot(pvx, pvy);
        if (!i.Down && gap < i.Radius + 4.0 * i.Unit && speed > KnockSpeed * i.Unit)
        {
            double push = Math.Min(700.0 * i.Unit, speed * 0.45);
            double n = Math.Max(gap, 1.0);
            _vx = push * (ox / n * 0.4 + pvx / speed);
            _vy = push * (oy / n * 0.4 + pvy / speed);
        }

        _x += _vx * dt;
        _y += _vy * dt;
        _spin += _vx * dt / i.Radius;
        double f = Math.Exp(-Friction * dt);
        _vx *= f;
        _vy *= f;
        if (Hypot(_vx, _vy) < StopSpeed * i.Unit) _vx = _vy = 0.0;

        double x = Math.Max(i.Bounds.Left + i.Radius, Math.Min(i.Bounds.Right - i.Radius, _x));
        double y = Math.Max(i.Bounds.Top + i.Radius, Math.Min(i.Bounds.Bottom - i.Radius, _y));
        if (x != _x) _vx = Math.Abs(_vx) * Bounce * Math.Sign(x - _x);
        if (y != _y) _vy = Math.Abs(_vy) * Bounce * Math.Sign(y - _y);
        _x = x;
        _y = y;
    }

    private string? Bat(in ToyInput i)
    {
        if (!_chasing) return null;
        _chaseMs += i.DtMs;
        _batWaitMs = Math.Max(0.0, _batWaitMs - i.DtMs);
        bool slow = Hypot(_vx, _vy) < 140.0 * i.Unit;
        if (!i.CanChase || _chaseMs > ChaseMaxMs || (_bats == 0 && slow && _batWaitMs <= 0.0))
        {
            _chasing = false;
            return null;
        }
        double ox = _x - i.PetX;
        double oy = _y - i.PetY;
        if (_bats == 0 || _batWaitMs > 0.0 || !slow || Hypot(ox, oy) > i.Size * 0.8 + i.Radius) return null;
        _bats--;
        _batWaitMs = BatPauseMs;
        double angle = Math.Atan2(oy, ox) + (_random() - 0.5) * 1.2;
        double push = (260.0 + _random() * 200.0) * i.Unit;
        _vx = Math.Cos(angle) * push;
        _vy = Math.Sin(angle) * push;
        return ox < 0.0 ? "left" : "right";
    }

    /// <summary>The stand-in pointer walks to the toy, or home to the real pointer.</summary>
    private void MoveLook(in ToyInput i, double dt)
    {
        var at = _look ?? (i.PointerX, i.PointerY);
        double toX = i.PointerX;
        double toY = i.PointerY;
        if (_chasing)
        {
            // The pet stops beside the toy, on the side it comes from.
            double side = i.PetX < _x ? -1.0 : 1.0;
            toX = _x + side * (i.Size * 0.35 + i.Radius) - i.OffsetX;
            toY = _y - i.OffsetY;
        }
        double gap = Hypot(toX - at.X, toY - at.Y);
        double step = LookSpeed * i.Unit * dt;
        if (gap > step) _look = (at.X + (toX - at.X) * step / gap, at.Y + (toY - at.Y) * step / gap);
        else _look = _chasing ? (toX, toY) : null;
    }

    private static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);
}
