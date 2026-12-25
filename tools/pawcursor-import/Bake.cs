using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

// Poses PawCursor's cat (MIT, (c) 2026 miniongk) and writes one PNG strip per clip and view.
// Compiled together with PawCursor's own Posture, Movement, Gestures, Cat, Surface, Fur and Accents sources.
internal static class Bake
{
    delegate Posture Pose(double t);

    static int frame, baseline;
    static double unit;
    static string dir;
    static Cat cat;
    static int coat;
    static IntPtr pixels;

    static readonly string[] Views = { "S", "SW", "W", "NW", "N" };
    static readonly string[] Front = { "S" };

    static int Main(string[] a)
    {
        frame = int.Parse(a[1]); baseline = int.Parse(a[2]);
        unit = double.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture);
        coat = int.Parse(a[4]);
        dir = a[0];
        pixels = Marshal.AllocHGlobal(frame * frame * 4);
        Directory.CreateDirectory(dir);
        using (cat = new Cat(3))
        {
            Loop("idle", 12, Views, 0, t => Moves.Idle(4 * t));
            Loop("walk", 12, Views, 0, t => Moves.Locomotion(0, t, 40));
            Loop("run", 10, Views, 0, t => Moves.Locomotion(1, t, 100));
            Loop("drag_toy", 10, Views, 0, t => { var p = Posture.Stand(); Moves.Carry(ref p, 2.2 * t, 1); return p; });
            Loop("sit", 12, Front, 32, t => Moves.Sit(4 * t, false));
            Loop("loading", 16, Front, 0, t => Moves.Sit(3.2 * t, true));
            Once("lie_down", 20, Front, 38, t => Moves.Settle(.28 + .72 * t));
            Loop("sleep", 12, Front, 38, t => Moves.Sleep(3.6 * t));
            Once("wake_up", 14, Front, 38, t => Moves.Wake(.36 * t));
            Once("stretch", 22, Front, 38, t => Moves.Wake(.36 + .64 * t));
            Once("left_paw", 10, Front, 0, t => Paw(2, t));
            Once("right_paw", 10, Front, 0, t => Paw(1, t));
            Once("both_paws", 14, Front, 0, t => Paw(3, t));
            Loop("roll", 8, Front, 62, t => { var p = Moves.Roll(0); p.offset.y = 2 * Ease.Smooth(.5 + .5 * Math.Cos(Ease.Tau * t)); return p; });
            Once("voice", 16, Front, 28, t => { var p = Moves.Idle(0); Moves.Call(ref p, 1.1 * t, 1); return p; });
            Once("purr_turn", 24, Front, 0, t => Moves.Purr(t));
            Once("spin_fall", 26, Front, 0, t => Moves.Stumble(t));

            Blend("act_pet", 22, Front, 20, 1.82, t => Moves.Pet(t, 0, false));
            Once("act_wash", 28, Front, 24, t => Moves.Wash(t));
            Once("act_knead", 28, Front, 24, t => Moves.Knead(t));
            Once("act_ear_scratch", 30, Front, 24, t => Moves.EarScratch(t));
            Once("act_peek_bug", 28, Front, 18, t => Moves.PeekBug(t));
            // The runtime supplies the height of the leap, so the frames stay on the ground line.
            Once("act_pounce", 14, Views, 0, t => Moves.Pounce(t, 0));
            Once("act_startle", 12, Front, 12, t => Moves.Startle(t));
        }
        return 0;
    }

    static Posture Paw(int hand, double t)
    {
        var p = Moves.Idle(0);
        Moves.Swat(ref p, hand, t, 0, 0);
        return p;
    }

    static void Loop(string name, int n, string[] views, double yaw, Pose pose) { Write(name, n, views, yaw, i => pose((double)i / n)); }
    static void Once(string name, int n, string[] views, double yaw, Pose pose) { Write(name, n, views, yaw, i => pose((double)i / (n - 1))); }

    // Rhythms that do not share a period are closed into a loop by fading into the cycle before.
    static void Blend(string name, int n, string[] views, double yaw, double seconds, Pose pose)
    {
        Write(name, n, views, yaw, i =>
        {
            double t = seconds * i / n;
            return Posture.Mix(pose(t + seconds), pose(t), Ease.Ramp((double)i / n, 0, .3));
        });
    }

    static void Write(string name, int n, string[] views, double yaw, Pose pose)
    {
        foreach (string view in views)
        {
            using (var strip = new Bitmap(frame * n, frame, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(strip))
            {
                for (int i = 0; i < n; i++)
                {
                    Posture p = pose(i);
                    p.yaw -= (views.Length == 1 ? yaw : 45 * Array.IndexOf(Views, view)) * Math.PI / 180;
                    // The tail streams far behind in a leap: slide the whole cat forward to keep it inside the cell.
                    if (name == "act_pounce") p.offset += new V(Math.Sin(p.yaw), 0, Math.Cos(p.yaw)) * 16;
                    // The runtime draws these itself, in the project's own style.
                    p.hearts = p.stars = p.call = p.spinner = p.snooze = p.slapL = p.slapR = 0;
                    using (var one = Paint(p, i * .06)) g.DrawImageUnscaled(one, i * frame, 0);
                }
                strip.Save(Path.Combine(dir, name + "." + view + ".png"), ImageFormat.Png);
            }
        }
    }

    static Bitmap Paint(Posture p, double clock)
    {
        // The cat is written straight to memory while GDI+ draws the yarn thread on the same pixels.
        Marshal.Copy(new byte[frame * frame * 4], 0, pixels, frame * frame * 4);
        using (var shared = new Bitmap(frame, frame, frame * 4, PixelFormat.Format32bppPArgb, pixels))
        {
            using (var g = Graphics.FromImage(shared))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                cat.DrawDirect(pixels, frame, g, frame * .5f, baseline, (float)unit, coat, p, clock);
            }
            return new Bitmap(shared);
        }
    }
}
