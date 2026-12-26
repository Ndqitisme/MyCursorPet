using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

// Poses PawCursor's cat (MIT, (c) 2026 miniongk) and writes one borderless PNG strip per clip and view,
// plus optional MIT toy prop icons via `--props <dir>`.
// Compiled together with PawCursor's own Posture, Movement, Gestures, Cat, Surface, Fur, Accents and CursorToys sources.
internal static class Bake
{
    delegate Posture Pose(double t);

    static int frame, drawY;
    static double unit;
    static string dir;
    static Cat cat;
    static int coat;
    static IntPtr pixels;

    static readonly string[] Views = { "S", "SW", "W", "NW", "N" };
    static readonly string[] Front = { "S" };

    static int Main(string[] a)
    {
        if (a.Length >= 2 && a[0] == "--props")
        {
            RenderProps(a[1], a.Length >= 3 ? int.Parse(a[2]) : 512);
            return 0;
        }

        dir = a[0];
        frame = int.Parse(a[1]);
        drawY = int.Parse(a[2]);
        unit = double.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture);
        coat = int.Parse(a[4]);
        Directory.CreateDirectory(dir);
        pixels = Marshal.AllocHGlobal(frame * frame * 4);
        try
        {
            using (cat = new Cat(3))
            {
                // Track C Motion Overhaul (478 main frames <= 480, atlas << 4096x4096):
                // - Alive 12f idle (genuine blink + double ear-twitch)
                // - Crisp articulated 16f walk (distance=46) & 12f rotary gallop run (distance=108)
                // - Cute seamless 24f 3D roll (yaw=62 deg) with dynamic ear-flop & crown bounce
                // - Cursor-targeted SW (yaw=45 deg, facing=-pi/4) LMB/RMB/MMB strikes + MMB leap-pounce
                // - Preserve silky 32f purr_turn & Nyquist-safe 32f spin_fall
                Loop("idle", 12, Views, 0, t => IdlePose(t));
                Loop("walk", 16, Views, 0, t => WalkPose(t));
                Loop("run", 12, Views, 0, t => RunPose(t));
                Loop("drag_toy", 10, Views, 0, t => { var p = Posture.Stand(); Moves.Carry(ref p, 2.2 * t, 1); return p; });
                Loop("sit", 12, Front, 32, t => Moves.Sit(4 * t, false));
                Loop("loading", 12, Front, 0, t => Moves.Sit(3.2 * t, true));
                Once("lie_down", 16, Front, 38, t => Moves.Settle(.28 + .72 * t));
                Loop("sleep", 12, Front, 38, t => Moves.Sleep(3.6 * t));
                Once("wake_up", 14, Front, 38, t => Moves.Wake(.36 * t));
                Once("stretch", 18, Front, 38, t => Moves.Wake(.36 + .64 * t));
                Once("left_paw", 12, Front, 45, t => Paw(1, t));
                Once("right_paw", 12, Front, 45, t => Paw(2, t));
                Once("both_paws", 16, Front, 45, t => Paw(3, t));
                Loop("roll", 24, Front, 62, t => RollPose(t));
                Once("voice", 16, Front, 28, t => { var p = Moves.Idle(0); Moves.Call(ref p, 1.1 * t, 1); return p; });
                Once("purr_turn", 32, Front, 0, t => Moves.Purr(t));
                Once("spin_fall", 32, Front, 0, t => StumbleSmooth(t));

                Blend("act_pet", 22, Front, 20, 1.82, t => Moves.Pet(t, 0, false));
                Once("act_wash", 28, Front, 24, t => Moves.Wash(t));
                Once("act_knead", 28, Front, 24, t => Moves.Knead(t));
                Once("act_ear_scratch", 30, Front, 24, t => Moves.EarScratch(t));
                Once("act_peek_bug", 28, Front, 18, t => Moves.PeekBug(t));
                // The runtime supplies the height of the leap, so the frames stay on the ground line.
                Once("act_pounce", 14, Views, 0, t => Moves.Pounce(t, 0));
                Once("act_startle", 12, Front, 12, t => Moves.Startle(t));
            }
        }
        finally
        {
            if (pixels != IntPtr.Zero) Marshal.FreeHGlobal(pixels);
        }
        return 0;
    }

    static void RenderProps(string outDir, int size)
    {
        Directory.CreateDirectory(outDir);
        var items = new[]
        {
            Tuple.Create("dried_fish", CursorToys.Fish),
            Tuple.Create("yarn", CursorToys.Yarn),
            Tuple.Create("feather", CursorToys.Feather),
            Tuple.Create("toy_mouse", CursorToys.Mouse)
        };
        float pad = size * 0.11f;
        var rect = new RectangleF(pad, pad, size - 2f * pad, size - 2f * pad);
        foreach (var item in items)
        {
            using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                CursorToys.DrawToyIcon(g, rect, item.Item2, false, null, false);
                bmp.Save(Path.Combine(outDir, item.Item1 + ".png"), ImageFormat.Png);
            }
        }
    }

    static Posture IdlePose(double t)
    {
        // Shift phase by +0.05 so frame 0 is wide-open baseline stance and frame 3 (t=0.25 -> 0.30)
        // lands dead-center on Moves.Idle's genuine eye blink (p.open = 0).
        Posture p = Moves.Idle(4.0 * Ease.Fraction(t + 0.05));
        // Expressive double ear-twitch around frames 7-8 (t=0.583, 0.667) without disturbing stance baseline.
        double flickL = Ease.Pulse(t, 0.583, 0.09);
        double flickR = Ease.Pulse(t, 0.667, 0.09);
        p.earL += 0.26 * flickL;
        p.spreadL += 0.32 * flickL;
        p.earR += 0.22 * flickR;
        p.spreadR += 0.26 * flickR;
        return p;
    }

    static Posture WalkPose(double t)
    {
        Posture p = Moves.Locomotion(0, t, 46);
        // Slightly amplify swinging-paw lift while preserving y == 0 stance lock for crisp 48-64px readability.
        for (int i = 0; i < 4; i++)
        {
            V foot = p.Foot(i);
            if (foot.y > 0.0)
            {
                foot.y *= 1.15;
                p.Put(i, foot);
            }
        }
        return p;
    }

    static Posture RunPose(double t)
    {
        Posture p = Moves.Locomotion(1, t, 108);
        for (int i = 0; i < 4; i++)
        {
            V foot = p.Foot(i);
            if (foot.y > 0.0)
            {
                foot.y *= 1.12;
                p.Put(i, foot);
            }
        }
        return p;
    }

    static Posture RollPose(double t)
    {
        Posture p = Moves.Roll(t);
        // Periodic crown-bounce + dynamic ear-flop modulation (a(0) == a(1) for seamless 24f loop).
        double a = Math.Pow(0.5 + 0.5 * Math.Cos(Ease.Tau * t - 2.27), 1.5);
        p.offset.y = 2.6 * a;
        p.Ears(0.18 + 1.35 * a, 0.14 * a);
        p.happy = 0.65;
        p.smile = 0.72;
        p.blush = 0.35;
        return p;
    }

    static Posture Paw(int hand, double t)
    {
        var p = Moves.Idle(0);
        // Aim at SW cursor (facing = -pi/4):
        // - hand=1 (left_paw / FL): opens chest +24 deg on windup, slams straight onto cursor target.
        // - hand=2 (right_paw / FR): keeps torso aimed at cursor (zero away-turn), reaches forward-inward onto exact same target.
        // - hand=3 (both_paws / FL+FR): crouch coil -> airborne rear-up & forward pounce arc -> double-paw slam -> spring rebound.
        Moves.Swat(ref p, hand, t, -Math.PI / 4.0, 0);

        // Pull single-paw strike contact onto exact forward cursor centerline (x=0, z=41.5), matching Kitten.Strike().
        double targetPull = Ease.Window(t, 0.18, 0.38, 0.56, 0.82);
        if (hand == 1)
            p.fl += new V(-5.0, 0.0, 1.5) * targetPull;
        else if (hand == 2)
            p.fr += new V(5.0, 0.0, 1.5) * targetPull;
        else if (hand == 3)
        {
            // 1. Anticipation crouch coil (0..14%)
            double crouch = Ease.Window(t, 0.0, 0.06, 0.10, 0.17);
            p.hips.y -= 3.0 * crouch;
            p.chest.y -= 3.5 * crouch;
            p.head.y -= 3.0 * crouch;
            p.scale *= 1.0 - 0.045 * crouch;

            // 2. Airborne rear-up & forward SW pounce arc (14..40%, peaking at t=0.27, slamming at t=0.40 = f6/15)
            double uAir = Ease.Limit((t - 0.14) / 0.26);
            double airArc = Math.Sin(Math.PI * uAir);
            double surge = Ease.Window(t, 0.18, 0.38, 0.54, 0.78);
            p.offset.y += 8.0 * airArc;
            p.offset += new V(-0.70710678, 0.0, 0.70710678) * (2.5 * surge);
            // Lift hind paws cleanly off floor at peak leap so airborne silhouette reads unmistakably.
            p.bl.y += 4.5 * airArc;
            p.br.y += 4.5 * airArc;
            p.curlBL = Math.Max(p.curlBL, 0.35 * airArc);
            p.curlBR = Math.Max(p.curlBR, 0.35 * airArc);

            // 3. Double-paw slam onto cursor target + spring rebound hop (56..86%)
            p.fl += new V(0.0, 0.0, 1.5) * targetPull;
            p.fr += new V(0.0, 0.0, 1.5) * targetPull;
            double slam = Ease.Pulse(t, 0.43, 0.08);
            p.scale *= 1.0 - 0.055 * slam;

            double uReb = Ease.Limit((t - 0.56) / 0.30);
            double rebound = Math.Sin(Math.PI * uReb);
            p.offset.y += 3.2 * rebound;
            p.bl.y += 2.0 * rebound;
            p.br.y += 2.0 * rebound;
        }
        return p;
    }

    // Smooth Nyquist-safe 360-deg dizzy spin (peak <= 21.51 deg/frame over 32 frames)
    // transitioning naturally into PawCursor's wobble, side-fall, belly-up flop and recovery.
    static double SpinCurve(double t)
    {
        const double d = 0.64, e0 = 0.04, e1 = 0.16;
        const double area = d - 0.5 * (e0 + e1);
        if (t <= 0.0) return 0.0;
        if (t < e0) return (t * t / (2.0 * e0)) / area;
        if (t <= d - e1) return (0.5 * e0 + (t - e0)) / area;
        if (t < d) return (area - (d - t) * (d - t) / (2.0 * e1)) / area;
        return 1.0;
    }

    static Posture StumbleSmooth(double t)
    {
        double u = t <= 0.54
            ? 0.40 * (t / 0.54)
            : 0.40 + 0.60 * ((t - 0.54) / 0.46);
        Posture p = Moves.Stumble(u);
        double yaw = Ease.Tau * SpinCurve(t);
        p.yaw = yaw;
        if (u < 0.51)
        {
            double spin = Ease.Ramp(u, 0.05, 0.13) * (1.0 - Ease.Ramp(u, 0.345, 0.415));
            p.offset = new V(Math.Sin(yaw), 0.0, Math.Cos(yaw)) * (spin * 3.5);
        }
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
        // Render pure borderless cat (+ trailing yarn thread on drag_toy) into premultiplied ARGB memory.
        Marshal.Copy(new byte[frame * frame * 4], 0, pixels, frame * frame * 4);
        using (var shared = new Bitmap(frame, frame, frame * 4, PixelFormat.Format32bppPArgb, pixels))
        {
            using (var g = Graphics.FromImage(shared))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                cat.DrawBorderless(pixels, frame, g, frame * .5f, drawY, (float)unit, coat, p, clock);
            }
            return new Bitmap(shared);
        }
    }
}

internal sealed partial class Cat
{
    // Borderless, shadowless 3x-supersampled render so build_pawcursor.py can apply a crisp
    // unified 4-BG dual sticker outline (inner dark contour + pure #FFFFFF outer border) + shadow
    // consistently across all 7 coats without editing the read-only MIT PawCursor sources.
    public unsafe void DrawBorderless(IntPtr dibPixels, int side, Graphics g, float drawX, float drawY, float unit, int id, Posture pose, double clock)
    {
        p = pose;
        coat = id; beat = clock;
        Clear();
        Solve();
        Palette();
        Build();

        if (xMin <= xMax && yMin <= yMax)
        {
            Soften();
            int pad = radius + softD + 2;
            dirtyX0 = xMin - pad; dirtyX1 = xMax + pad;
            dirtyY0 = yMin - pad; dirtyY1 = yMax + pad;

            float k = 1f / samples;
            int gap = Math.Max(1, (int)Math.Round(.6 * samples));
            int gapW = gap * w;
            float nz = 2f * k;
            int spanY = yMax - yMin + 1;
            int area = spanY * (xMax - xMin + 1);
            if (area >= 9000 && Environment.ProcessorCount >= 4)
            {
                int chunks = Math.Min(4, spanY / 12);
                int step = (spanY + chunks - 1) / chunks;
                Parallel.For(0, chunks, c =>
                {
                    int ys = yMin + c * step;
                    int ye = Math.Min(yMax, ys + step - 1);
                    if (ys <= ye) PaintRows(ys, ye, gap, gapW, k, nz);
                });
            }
            else
            {
                PaintRows(yMin, yMax, gap, gapW, k, nz);
            }

            int sxMin = Math.Max(0, xMin - 2);
            int syMin = Math.Max(0, yMin - 2);
            int sxMax = Math.Min(w - 2, xMax + 2);
            int syMax = Math.Min(h - 2, yMax + 2);

            float scaleToScreen = unit / samples;
            int dx0 = Math.Max(0, (int)Math.Floor(drawX + (sxMin - X0 * samples) * scaleToScreen));
            int dy0 = Math.Max(0, (int)Math.Floor(drawY + (syMin - Y0 * samples) * scaleToScreen));
            int dx1 = Math.Min(side - 1, (int)Math.Ceiling(drawX + (sxMax - X0 * samples) * scaleToScreen));
            int dy1 = Math.Min(side - 1, (int)Math.Ceiling(drawY + (syMax - Y0 * samples) * scaleToScreen));

            if (dx0 <= dx1 && dy0 <= dy1)
            {
                double invScale = samples / (double)unit;
                int stepX16 = (int)Math.Round(invScale * 65536.0);
                double baseSx = ((dx0 + 0.5 - drawX) * invScale + X0 * samples - 0.5);
                double baseSy = ((dy0 + 0.5 - drawY) * invScale + Y0 * samples - 0.5);
                int startSx16 = (int)Math.Round(baseSx * 65536.0);
                int maxSx = w - 2, maxSy = h - 2;

                fixed (int* pSrc = pixels)
                {
                    int* pDstBase = (int*)dibPixels;
                    for (int dy = dy0; dy <= dy1; dy++)
                    {
                        int sy16 = (int)Math.Round((baseSy + (dy - dy0) * invScale) * 65536.0);
                        int sy = sy16 >> 16;
                        if (sy < 0 || sy > maxSy) continue;
                        int fy = (sy16 >> 8) & 255;
                        int ify = 256 - fy;
                        int* row0 = pSrc + sy * w;
                        int* row1 = row0 + w;
                        int* dst = pDstBase + dy * side + dx0;
                        int sx16 = startSx16;
                        for (int dx = dx0; dx <= dx1; dx++, sx16 += stepX16, dst++)
                        {
                            int sx = sx16 >> 16;
                            if (sx < 0 || sx > maxSx) continue;
                            int c00 = row0[sx], c10 = row0[sx + 1], c01 = row1[sx], c11 = row1[sx + 1];
                            if ((c00 | c10 | c01 | c11) == 0) continue;

                            int fx = (sx16 >> 8) & 255;
                            int ifx = 256 - fx;
                            int w00 = (ifx * ify) >> 8;
                            int w10 = (fx * ify) >> 8;
                            int w01 = (ifx * fy) >> 8;
                            int w11 = (fx * fy) >> 8;

                            int sa = (((c00 >> 24) & 255) * w00 + ((c10 >> 24) & 255) * w10 + ((c01 >> 24) & 255) * w01 + ((c11 >> 24) & 255) * w11 + 128) >> 8;
                            if (sa == 0) continue;
                            int sr = (((c00 >> 16) & 255) * w00 + ((c10 >> 16) & 255) * w10 + ((c01 >> 16) & 255) * w01 + ((c11 >> 16) & 255) * w11 + 128) >> 8;
                            int sg = (((c00 >> 8) & 255) * w00 + ((c10 >> 8) & 255) * w10 + ((c01 >> 8) & 255) * w01 + ((c11 >> 8) & 255) * w11 + 128) >> 8;
                            int sb = ((c00 & 255) * w00 + (c10 & 255) * w10 + (c01 & 255) * w01 + (c11 & 255) * w11 + 128) >> 8;
                            if (sa > 255) sa = 255;
                            if (sr > sa) sr = sa;
                            if (sg > sa) sg = sa;
                            if (sb > sa) sb = sa;
                            *dst = (sa << 24) | (sr << 16) | (sg << 8) | sb;
                        }
                    }
                }
            }
        }

        if (yarnRadius >= 3)
        {
            g.ResetTransform();
            g.TranslateTransform(drawX, drawY);
            g.ScaleTransform(unit, unit);
            Accents(g);
        }
    }
}
