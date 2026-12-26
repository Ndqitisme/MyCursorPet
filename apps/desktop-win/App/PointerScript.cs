using System.Diagnostics;
using System.Globalization;
using MyCursorPet.Core;
using MyCursorPet.Native;
using MyCursorPet.Rendering;

namespace MyCursorPet.App;

/// <summary>
/// A scripted pointer for `--smoke-test --pointer-script`: plays a text file in real time through the real overlay
/// and writes one CSV line per frame. The user's mouse is neither read nor moved. Screens placed right of the real
/// desktop keep both windows out of sight (they stop just past its edge). Steps, one per line:
/// <code>
/// seed N                      fixed random draws
/// screen L T R B SCALE        a screen; the first point of the script is its middle
/// move MS X Y                 to a point of the desktop
/// pet MS DX DY | toy MS DX DY to a point beside the middle of the pet / the toy, logical px, where it is when the step starts
/// wait MS
/// down left|right, up left|right
/// wheel DY
/// toy_menu                    the tray item "Throw toy" / "Put toy away"
/// note TEXT                   label for the CSV lines that follow
/// </code>
/// </summary>
internal sealed class PointerScript : IPointerInput, IDisposable
{
    private readonly List<string[]> _steps = [];
    private readonly List<(ToyBounds Area, double Scale)> _screens = [];
    private readonly Queue<MouseInputEvent> _events = new();
    private readonly Stopwatch _clock = new();
    private readonly StreamWriter _csv;
    private FrameTrace _last;
    private string _note = "";
    private int _next;
    private double _stepStartMs, _stepMs;
    private double _fromX, _fromY, _toX, _toY;
    private Win32Interop.POINT _at;
    private bool _leftHeld;

    public OverlayWindow? Overlay { get; set; }
    public Func<double> Random { get; } = System.Random.Shared.NextDouble;
    public bool Finished { get; private set; }

    public PointerScript(string scriptPath, string csvPath)
    {
        foreach (string line in File.ReadLines(scriptPath))
        {
            string[] w = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length == 0 || w[0].StartsWith('#')) continue;
            if (w[0] == "seed")
                Random = new Random(int.Parse(w[1])).NextDouble;
            else if (w[0] == "screen")
                _screens.Add((new ToyBounds(Num(w[1]), Num(w[2]), Num(w[3]), Num(w[4])), Num(w[5])));
            else
                _steps.Add(w);
        }
        var first = _screens[0].Area;
        _fromX = _toX = (first.Left + first.Right) / 2.0;
        _fromY = _toY = (first.Top + first.Bottom) / 2.0;
        _csv = new StreamWriter(csvPath);
        _csv.WriteLine("t,dt,note,px,py,fx,fy,state,dir,act,actMs,hold,leapLift,petX,petY,scale,alpha,toyOut,toyX,toyY,spin,held,look,paw,speed");
    }

    private static double Num(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    public bool TryGetPosition(out Win32Interop.POINT pt)
    {
        _clock.Start();
        double now = _clock.Elapsed.TotalMilliseconds;
        while (!Finished && now >= _stepStartMs + _stepMs)
        {
            _stepStartMs += _stepMs;
            (_fromX, _fromY, _stepMs) = (_toX, _toY, 0.0);
            if (_next == _steps.Count) Finished = true;
            else Begin(_steps[_next++]);
        }
        double k = _stepMs > 0.0 ? Math.Min(1.0, (now - _stepStartMs) / _stepMs) : 1.0;
        _at = new Win32Interop.POINT
        {
            X = (int)Math.Round(_fromX + (_toX - _fromX) * k),
            Y = (int)Math.Round(_fromY + (_toY - _fromY) * k)
        };
        pt = _at;
        return true;
    }

    private void Begin(string[] w)
    {
        switch (w[0])
        {
            case "move": Go(Num(w[2]), Num(w[3])); break;
            case "pet": Go(_last.PetX + Num(w[2]) * _last.DpiScale, _last.PetY + Num(w[3]) * _last.DpiScale); break;
            case "toy": Go(_last.Toy.X + Num(w[2]) * _last.DpiScale, _last.Toy.Y + Num(w[3]) * _last.DpiScale); break;
            case "wait": Go(_toX, _toY); break;
            case "down": Press(w[1], true); break;
            case "up": Press(w[1], false); break;
            case "wheel": _events.Enqueue(new MouseInputEvent("wheel", null, Num(w[1]))); break;
            case "toy_menu": Overlay!.ToggleToy(); break;
            case "note": _note = string.Join(' ', w[1..]); break;
            default: throw new InvalidDataException($"Unknown pointer step '{w[0]}'");
        }

        void Go(double x, double y) => (_toX, _toY, _stepMs) = (x, y, Num(w[1]));
    }

    /// <summary>As Windows does it: Raw Input hears every press, the toy's window only those on it and their release.</summary>
    private void Press(string button, bool down)
    {
        bool left = button == "left";
        if (left) _leftHeld = down;
        if (down) _events.Enqueue(new MouseInputEvent("mouse_down", button, 0));
        double reach = 16.0 * DpiScaleAt(_at);
        if (_last.ToyOut && (!down || Math.Abs(_toX - _last.Toy.X) < reach && Math.Abs(_toY - _last.Toy.Y) < reach))
            Win32Interop.PostMessageW(
                Overlay!.ToyWindowHandle,
                left ? (down ? Win32Interop.WM_LBUTTONDOWN : Win32Interop.WM_LBUTTONUP) : (down ? Win32Interop.WM_RBUTTONDOWN : Win32Interop.WM_RBUTTONUP),
                IntPtr.Zero, IntPtr.Zero);
    }

    private (ToyBounds Area, double Scale) ScreenAt(Win32Interop.POINT pt) => _screens.MinBy(s =>
        Math.Max(0.0, Math.Max(s.Area.Left - pt.X, pt.X - s.Area.Right + 1.0)) + Math.Max(0.0, Math.Max(s.Area.Top - pt.Y, pt.Y - s.Area.Bottom + 1.0)));

    public double DpiScaleAt(Win32Interop.POINT pt) => ScreenAt(pt).Scale;
    public ToyBounds WorkAreaAt(Win32Interop.POINT pt) => ScreenAt(pt).Area;

    public bool PollAsyncButtons(out bool leftHeld) => leftHeld = _leftHeld;

    public bool TryDequeueEvent(out MouseInputEvent ev) => _events.TryDequeue(out ev);

    public void Log(FrameTrace f)
    {
        _last = f;
        _csv.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "{0:F0},{1:F1},{2},{3},{4},{5},{6},{7},{8},{9},{10:F0},{11},{12:F1},{13:F1},{14:F1},{15},{16:F2},{17},{18:F1},{19:F1},{20:F2},{21},{22},{23},{24:F0}",
            _clock.Elapsed.TotalMilliseconds, f.DtMs, _note, f.Pointer.X, f.Pointer.Y, f.Followed.X, f.Followed.Y,
            f.Snap.State, f.Snap.Direction, f.Act.Act, f.Act.ActMs, f.Act.Hold ? 1 : 0, f.Act.Leap?.Lift,
            f.PetX, f.PetY, f.DpiScale, f.Alpha, f.ToyOut ? 1 : 0, f.Toy.X, f.Toy.Y, f.Toy.Spin, f.Toy.Held ? 1 : 0, f.Toy.Look is null ? 0 : 1, f.Toy.Paw, f.Act.Speed));
    }

    public void Dispose() => _csv.Dispose();
}
