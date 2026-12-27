using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// Autonomous Idle Toys converted from cat-cursor v1.4 (Toys.swift / Toys.cs):
// When left undisturbed for ~12s, the pet brings out a toy and plays with it on its own:
// - Yarn Ball: alternating paw batting with occasional high arcs
// - Wind-up Mouse: low stalking butt-wiggle, pounce leap, happy catch
// - Dangling Feather: upright jumping & swatting on a fading string
// - Plush Fish: batting then rolling onto its back, hugging & kicking with hind legs!
internal static class IdleToys
{
    public const int None    = 0;
    public const int Any     = 1;
    public const int Yarn    = 2;
    public const int Mouse   = 3;
    public const int Feather = 4;
    public const int Fish    = 5;
    public const int Count   = 6;

    public static int PickReal(int mode, Random rng)
    {
        if (mode == Any) return Yarn + rng.Next(4);
        if (mode >= Yarn && mode <= Fish) return mode;
        return Yarn;
    }

    static double Frac(double x) { return x - Math.Floor(x); }

    static void Bat(double t, out double side, out double q, out bool high)
    {
        double c = t / 0.75;
        int n = (int)Math.Floor(c);
        side = (n & 1) == 0 ? 1.0 : -1.0;
        q = Frac(c);
        high = (n % 5) == 4;
    }

    // Toy position in PawCursor model space: x = pet's left, y = up, z = forward (nose).
    public static void ToySpot(int kind, double t, out V pos, out double turn, out bool flipX)
    {
        pos = new V(0, 8.5, 42);
        turn = 0;
        flipX = false;
        switch (kind)
        {
            case Mouse:
            {
                double u = t % 5.6;
                double g = Ease.Tau * Ease.Smooth(u / 2.8);
                pos = new V(20.0 * Math.Sin(g), 5.0, 44.0 + 7.0 * Math.Sin(2.0 * g));
                flipX = u < 2.8 && Math.Cos(g) < 0;
                if (u > 3.1 && u < 4.6)
                {
                    pos.x = Math.Sin(t * 42.0) * 0.9;
                    turn = Math.Sin(t * 31.0) * 0.08;
                }
                break;
            }
            case Feather:
            {
                pos = new V(14.5 * Math.Sin(t * 1.9), 44.0 + 8.5 * Math.Sin(t * 3.1), 35.0 + 3.0 * Math.Sin(t * 2.3));
                turn = 0.45 * Math.Sin(t * 1.9 + 1.2) + 0.12 * Math.Sin(t * 9.0);
                break;
            }
            case Fish:
            {
                double u = t % 6.4;
                V floor = new V(0, 6.0, 40.0);
                V held = new V(0, 46.0, 4.0);
                if (u < 2.1)
                {
                    double q = Frac(u / 0.7);
                    double hop = 4.0 * q * (1.0 - q);
                    pos = floor + new V(0, 12.5 * hop, 0);
                    turn = Math.Sin(q * Ease.Tau) * 0.5;
                }
                else if (u < 5.4)
                {
                    double k = Ease.Smooth((u - 2.1) / 0.4);
                    pos = V.Mix(floor, held, k) + new V(Math.Sin(t * 15.0) * 1.0 * k, Math.Sin(t * 15.0) * 1.2 * k + 9.0 * Math.Sin(k * Math.PI), 0);
                    turn = k * (0.25 + Math.Sin(t * 15.0) * 0.10);
                }
                else
                {
                    double k = Ease.Smooth((u - 5.4) / 0.5);
                    pos = V.Mix(held, floor, k) + new V(0, 9.0 * Math.Sin(k * Math.PI), 0);
                    turn = (1.0 - k) * 0.25;
                }
                break;
            }
            default: // Yarn
            {
                double a, q;
                bool high;
                Bat(t, out a, out q, out high);
                double e = 1.0 - (1.0 - q) * (1.0 - q);
                double x = a * 12.0 * (1.0 - 2.0 * e);
                double y = 8.5 + (high ? 30.0 : 4.5) * 4.0 * q * (1.0 - q);
                pos = new V(x, y, 40.0);
                turn = -x / 8.5;
                break;
            }
        }
    }

    public static Posture BuildPose(int kind, double t)
    {
        V spot;
        double turn;
        bool flipX;
        ToySpot(kind, t, out spot, out turn, out flipX);

        Posture p = Moves.Sit(t, false);
        p.idleToyKind = kind;
        p.idleToyTime = t;
        p.idleToyShow = 1.0;
        p.tailRise = 0.35;
        p.bend = 0.25;
        p.tailSide = Math.Sin(t * 5.0) * 0.55;
        p.smile = 0.8;
        p.spark = 0.7;

        switch (kind)
        {
            case Mouse:
            {
                double u = t % 5.6;
                p.tailRise = 0.95;
                if (u < 2.8)
                {
                    // Low crouch stalking + butt wiggle!
                    double w = u > 1.7 ? 1.0 : 0.3;
                    p.hips = new V(Math.Sin(t * 17.0) * 2.8 * w, 31.0, -15.0);
                    p.chest = new V(0, 19.5, 11.0);
                    p.head = new V(spot.x * 0.22, 34.0, 22.0);
                    p.look = new V(Ease.Bound(spot.x * 0.032, -0.55, 0.55), -0.14, 0);
                    p.fl = new V(7, 0, 23); p.fr = new V(-7, 0, 23);
                    p.tailSide = Math.Sin(t * 9.0) * 0.5;
                }
                else if (u < 3.1)
                {
                    // Pounce jump!
                    double k = Math.Sin((u - 2.8) / 0.3 * Math.PI);
                    p.offset.y = 14.0 * k;
                    p.scale = 1.0 + 0.07 * k;
                    p.hips = new V(0, 33.0, -11.0);
                    p.chest = new V(0, 32.0, 14.0);
                    p.head = new V(0, 48.0, 26.0);
                    p.look = new V(0, -0.22, 0);
                    p.fl = new V(7, 16, 33); p.fr = new V(-7, 16, 33);
                }
                else if (u < 4.6)
                {
                    // Caught it! Happy bounce
                    double b = Math.Sin(t * 12.0) * 1.4;
                    p.hips = new V(0, 34.0, -13.0);
                    p.chest = new V(0, 20.5, 14.0);
                    p.head = new V(0, 37.0 + b, 24.0);
                    p.look = new V(0, -0.26 + b * 0.04, Math.Sin(t * 6.0) * 0.12);
                    p.fl = new V(6, 2, 37); p.fr = new V(-6, 2, 37);
                    p.happy = 0.88;
                    p.blush = 0.7;
                    p.tailSide = Math.Sin(t * 11.0) * 0.5;
                }
                else
                {
                    p.hips = new V(0, 27.0, -14.0);
                    p.chest = new V(0, 28.0, 8.0);
                    p.head = new V(0, 49.0, 18.0);
                    p.look = new V(0, -0.10, 0.18);
                }
                break;
            }
            case Feather:
            {
                double c = t / 0.7;
                double q = Frac(c);
                bool jump = ((int)Math.Floor(c) % 4) == 3;
                bool left = spot.x > 0;
                p.hips = new V(0, 19.0, -9.0);
                p.chest = new V(0, 37.0, 4.0);
                p.head = new V(spot.x * 0.18, 58.0, 10.0);
                p.look = new V(Ease.Bound(spot.x * 0.028, -0.5, 0.5), 0.18 + (spot.y - 44.0) * 0.018, spot.x * 0.008);
                if (jump && q < 0.6)
                {
                    double k = Math.Sin(q / 0.6 * Math.PI);
                    p.offset.y = 10.0 * k;
                    p.scale = 1.0 + 0.06 * k;
                    p.fl = new V(spot.x + 5, spot.y - 8, 28);
                    p.fr = new V(spot.x - 5, spot.y - 8, 28);
                }
                else if (q < 0.45)
                {
                    V reach = new V(spot.x, spot.y - 6.0 + 6.0 * Math.Cos(q / 0.45 * Math.PI), 28);
                    if (left) p.fl = reach; else p.fr = reach;
                }
                else
                {
                    V up = new V(left ? 9 : -9, 25, 22);
                    if (left) p.fl = up; else p.fr = up;
                }
                break;
            }
            case Fish:
            {
                double u = t % 6.4;
                if (u < 2.1)
                {
                    double q = Frac(u / 0.7);
                    bool left = (((int)Math.Floor(u / 0.7)) & 1) == 0;
                    p.head.y += (spot.y - 6.0) * 0.35;
                    p.look = new V(0, -0.25 + (spot.y - 6.0) * 0.02, 0);
                    V paw = q < 0.25 ? new V(left ? 4 : -4, 7, 34) : new V(left ? 8 : -8, 4 + 13 * Ease.Smooth((q - 0.6) / 0.3), 25);
                    if (left) p.fl = paw; else p.fr = paw;
                }
                else if (u < 5.4)
                {
                    // Rolled onto back, hugging the plush fish and bunny-kicking!
                    double kick = Math.Sin(t * 15.0) * 6.5;
                    p.roll = Math.PI * 0.90;
                    p.pivot = 23.0;
                    p.hips = new V(0, 30.0, -15.0);
                    p.chest = new V(0, 31.0, 12.0);
                    p.head = new V(0, 32.0, 26.0);
                    p.look = new V(0.25, -0.45, 0);
                    p.fl = new V(9, 4, 12); p.fr = new V(-9, 4, 12);
                    p.bl = new V(8, 3, -14 + kick); p.br = new V(-8, 3, -14 - kick);
                    p.happy = 0.92;
                    p.blush = 0.75;
                    p.tailRise = 0.1;
                }
                break;
            }
            default: // Yarn
            {
                double a, q;
                bool high;
                Bat(t, out a, out q, out high);
                p.head.x = spot.x * 0.28;
                p.look = new V(Ease.Bound(spot.x * 0.032, -0.55, 0.55), -0.20 + (high ? (spot.y - 8.5) * 0.02 : 0), -spot.x * 0.008);
                if (high) p.head.y += (spot.y - 8.5) * 0.28;
                V hitP = new V(a * (12.0 - 10.0 * Math.Min(1.0, q / 0.25)), 10.0, 34.0);
                V waitP = new V(-a * 13.0, 6.0 + 11.0 * Ease.Smooth((q - 0.45) / 0.3), 28.0);
                if (q < 0.35) { if (a > 0) p.fl = hitP; else p.fr = hitP; }
                if (q > 0.45) { if (a > 0) p.fr = waitP; else p.fl = waitP; }
                break;
            }
        }
        return p;
    }

    public static void DrawInScene(Graphics g, int kind, double t, double show, V center, Axes body, Color yarnAccent)
    {
        if (show < 0.02 || kind < Yarn || kind > Fish) return;
        V local;
        double turn;
        bool flipX;
        ToySpot(kind, t, out local, out turn, out flipX);

        V world = center + body.Project(local.x, local.y - 23.0, local.z);
        V ground = center + body.Project(local.x, -23.0, local.z);
        float px = (float)world.x, py = (float)world.y;
        float gx = (float)ground.x, gy = (float)ground.y;
        float far = (float)Math.Max(0.4, 1.0 - local.y / 90.0);
        float k = (float)Ease.Limit(show);

        // Contact shadow under the toy
        float sw = (kind == Fish ? 24f : 18f) * far * k;
        float sh = 6.2f * far * k;
        using (var sb = new SolidBrush(Color.FromArgb((int)(42 * k * far), 30, 22, 22)))
            g.FillEllipse(sb, gx - sw * 0.5f, gy - sh * 0.5f, sw, sh);

        // Feather string rising up and fading gracefully
        if (kind == Feather)
        {
            float topX = px * 0.55f;
            float topY = py - 84f;
            using (var pen = new Pen(Color.FromArgb(215, 138, 106, 90), 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                for (int i = 0; i < 12; i++)
                {
                    float f0 = i / 12f, f1 = (i + 1) / 12f;
                    int al = Math.Max(0, Math.Min(255, (int)((1f - f0) * 215f * k)));
                    pen.Color = Color.FromArgb(al, 138, 106, 90);
                    g.DrawLine(pen,
                        px + (topX - px) * f0 * f0, py + (topY - py) * f0,
                        px + (topX - px) * f1 * f1, py + (topY - py) * f1);
                }
            }
        }

        var st = g.Save();
        g.TranslateTransform(px, py);
        g.ScaleTransform(k * (flipX ? -1f : 1f), k);
        g.RotateTransform((float)(turn * 57.29578));
        PaintToy(g, kind, (float)t, yarnAccent);
        g.Restore(st);
    }

    static Pen RoundPen(Color c, float w)
    {
        return new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
    }

    // Draws one toy centered at (0,0), ~24 units wide (y-down standard GDI+ coordinates).
    public static void PaintToy(Graphics g, int kind, float t, Color yarnAccent)
    {
        switch (kind)
        {
            case Mouse:
            {
                float wag = (float)Math.Sin(t * 14f) * 3f;
                float kw = 1.2f + (float)Math.Abs(Math.Cos(t * 9f)) * 3.4f;
                using (var tail = new GraphicsPath())
                using (var body = new GraphicsPath())
                using (var ear = new GraphicsPath())
                using (var key = new GraphicsPath())
                {
                    tail.AddBezier(-10, 2, -15, 5, -18, -5 + wag, -23, -1 - wag);
                    body.AddBezier(13, 2, 8, -11, -11, -12, -11, 4);
                    body.AddBezier(-11, 4, -9, 6, 10, 6, 13, 2);
                    body.CloseFigure();
                    ear.AddEllipse(0f, -9.8f, 7.2f, 7.6f);
                    key.AddLine(-3, -6, -3, -10);
                    key.StartFigure(); key.AddEllipse(-3 - kw, -14.4f, kw, 4.4f);
                    key.StartFigure(); key.AddEllipse(-3, -14.4f, kw, 4.4f);

                    using (var halo = RoundPen(Color.FromArgb(250, 250, 247), 3.6f))
                    {
                        g.DrawPath(halo, tail); g.DrawPath(halo, body); g.DrawPath(halo, ear); g.DrawPath(halo, key);
                    }
                    using (var tp = RoundPen(Color.FromArgb(229, 139, 152), 1.8f)) g.DrawPath(tp, tail);
                    using (var kp = RoundPen(Color.FromArgb(217, 160, 43), 1.7f)) g.DrawPath(kp, key);
                    using (var bb = new SolidBrush(Color.FromArgb(154, 166, 181)))
                    using (var eb = new SolidBrush(Color.FromArgb(185, 195, 207)))
                    using (var ep = new SolidBrush(Color.FromArgb(240, 169, 180)))
                    using (var ink = RoundPen(Color.FromArgb(62, 0, 0, 0), 0.8f))
                    {
                        g.FillPath(bb, body); g.DrawPath(ink, body);
                        g.FillPath(eb, ear); g.DrawPath(ink, ear);
                        g.FillEllipse(ep, 1.7f, -8.0f, 4.0f, 4.4f);
                    }
                    using (var eye = new SolidBrush(Color.FromArgb(29, 29, 31))) g.FillEllipse(eye, 6.8f, -3.0f, 2.4f, 2.8f);
                    using (var nose = new SolidBrush(Color.FromArgb(229, 139, 152))) g.FillEllipse(nose, 11.6f, 0.3f, 2.8f, 2.6f);
                }
                break;
            }
            case Feather:
            {
                float f = (float)Math.Sin(t * 11f) * 0.06f;
                float[] turns = { -0.62f - f, 0.62f + f, 0f };
                Color[] cols = { Color.FromArgb(55, 166, 160), Color.FromArgb(240, 163, 58), Color.FromArgb(224, 86, 122) };
                var plumes = new GraphicsPath[3];
                try
                {
                    for (int i = 0; i < 3; i++)
                    {
                        float len = i == 2 ? 18f : 14.5f;
                        var p = new GraphicsPath();
                        p.AddBezier(0, 0, -6f, len * 0.35f, -3.8f, len * 0.9f, 0, len);
                        p.AddBezier(0, len, 3.8f, len * 0.9f, 6f, len * 0.35f, 0, 0);
                        p.CloseFigure();
                        using (var m = new Matrix()) { m.Rotate(turns[i] * 57.29578f); p.Transform(m); }
                        plumes[i] = p;
                    }
                    using (var halo = RoundPen(Color.FromArgb(250, 250, 247), 3.4f))
                    {
                        for (int i = 0; i < 3; i++) g.DrawPath(halo, plumes[i]);
                        g.DrawEllipse(halo, -2.8f, -2.8f, 5.6f, 5.6f);
                    }
                    using (var ink = RoundPen(Color.FromArgb(62, 0, 0, 0), 0.75f))
                    using (var qPen = RoundPen(Color.FromArgb(180, 255, 255, 255), 0.95f))
                    {
                        for (int i = 0; i < 3; i++)
                        {
                            using (var br = new SolidBrush(cols[i])) g.FillPath(br, plumes[i]);
                            g.DrawPath(ink, plumes[i]);
                            g.DrawLine(qPen, 0, 0, -(float)Math.Sin(turns[i]) * 10.5f, (float)Math.Cos(turns[i]) * 10.5f);
                        }
                    }
                    using (var bead = new SolidBrush(Color.FromArgb(122, 75, 46)))
                        g.FillEllipse(bead, -2.8f, -2.8f, 5.6f, 5.6f);
                }
                finally
                {
                    for (int i = 0; i < 3; i++) if (plumes[i] != null) plumes[i].Dispose();
                }
                break;
            }
            case Fish:
            {
                float w = (float)Math.Sin(t * 13f) * 2f;
                using (var fin = new GraphicsPath())
                using (var body = new GraphicsPath())
                {
                    fin.AddLine(-8, 0, -16.5f, -6.5f - w);
                    fin.AddBezier(-16.5f, -6.5f - w, -12.5f, -w, -12.5f, -w, -16.5f, 6.5f - w);
                    fin.CloseFigure();
                    body.AddBezier(14, 0, 8, -10.5f, -4, -9, -10, 0);
                    body.AddBezier(-10, 0, -4, 9, 8, 10.5f, 14, 0);
                    body.CloseFigure();

                    using (var halo = RoundPen(Color.FromArgb(250, 250, 247), 3.6f)) { g.DrawPath(halo, fin); g.DrawPath(halo, body); }
                    using (var fb = new SolidBrush(Color.FromArgb(240, 138, 75)))
                    using (var bb = new SolidBrush(Color.FromArgb(79, 169, 216)))
                    using (var ink = RoundPen(Color.FromArgb(62, 0, 0, 0), 0.75f))
                    {
                        g.FillPath(fb, fin); g.DrawPath(ink, fin);
                        g.FillPath(bb, body); g.DrawPath(ink, body);
                    }
                    using (var sp = RoundPen(Color.FromArgb(190, 255, 255, 255), 1.2f))
                    {
                        float[] xs = { -4.5f, -0.5f, 3.5f };
                        for (int i = 0; i < xs.Length; i++)
                            g.DrawBezier(sp, xs[i], -4.5f, xs[i] + 2.4f, 0, xs[i] + 2.4f, 0, xs[i], 4.5f);
                    }
                    using (var xp = RoundPen(Color.FromArgb(29, 29, 31), 1.15f))
                    {
                        g.DrawLine(xp, 7.6f, -3.0f, 10.0f, -0.6f);
                        g.DrawLine(xp, 10.0f, -3.0f, 7.6f, -0.6f);
                    }
                }
                break;
            }
            default: // Yarn ball
            {
                using (var oval = new GraphicsPath())
                using (var tail = new GraphicsPath())
                {
                    oval.AddEllipse(-8.5f, -8.5f, 17f, 17f);
                    tail.AddBezier(6, 6, 10, 11, 12, 1, 17, 5);
                    using (var halo = RoundPen(Color.FromArgb(250, 250, 247), 3.6f)) { g.DrawPath(halo, oval); g.DrawPath(halo, tail); }
                    using (var tp = RoundPen(yarnAccent, 1.7f)) g.DrawPath(tp, tail);
                    using (var br = new SolidBrush(yarnAccent))
                    using (var ink = RoundPen(Color.FromArgb(62, 0, 0, 0), 0.8f))
                    {
                        g.FillPath(br, oval);
                        g.DrawPath(ink, oval);
                    }
                    var st = g.Save();
                    g.SetClip(oval, CombineMode.Intersect);
                    using (var dk = RoundPen(Color.FromArgb(64, 0, 0, 0), 1.0f))
                    using (var lt = RoundPen(Color.FromArgb(150, 255, 255, 255), 1.0f))
                    {
                        g.DrawBezier(dk, -2, 8, -6, 1, -4, -3, -1, -8);
                        g.DrawBezier(dk, 2, 8, -1, 1, 2, -3, 4, -7);
                        g.DrawBezier(lt, -8, -3, 1, -8, 4, -6, 8, -1);
                        g.DrawBezier(lt, -8, 1, 1, -4, 4, -2, 8, 2);
                        g.DrawBezier(lt, -7, 5, 1, 0, 4, 2, 7, 5);
                    }
                    g.Restore(st);
                }
                break;
            }
        }
    }

    public static void DrawIcon(Graphics g, RectangleF r, int mode, Color yarnAccent, Color inkMuted)
    {
        float side = Math.Min(r.Width, r.Height);
        float cx = r.X + r.Width * 0.5f, cy = r.Y + r.Height * 0.5f;
        float one = side / 34f;
        var st = g.Save();
        g.TranslateTransform(cx, cy);
        if (mode == None)
        {
            using (var pen = RoundPen(inkMuted, 1.8f))
            {
                float rad = side * 0.28f;
                g.DrawEllipse(pen, -rad, -rad, rad * 2f, rad * 2f);
                g.DrawLine(pen, -rad * 0.7f, -rad * 0.7f, rad * 0.7f, rad * 0.7f);
            }
        }
        else if (mode == Any)
        {
            int[] all = { Yarn, Mouse, Feather, Fish };
            float[] ox = { -7.5f, 7.5f, -7.5f, 7.5f };
            float[] oy = { -7.0f, -7.0f, 7.5f, 7.5f };
            for (int i = 0; i < 4; i++)
            {
                var s2 = g.Save();
                g.TranslateTransform(ox[i] * one, oy[i] * one);
                g.ScaleTransform(one * 0.46f, one * 0.46f);
                if (all[i] == Feather) g.TranslateTransform(0, -8f);
                PaintToy(g, all[i], 0.1f, yarnAccent);
                g.Restore(s2);
            }
        }
        else
        {
            g.ScaleTransform(one * 0.96f, one * 0.96f);
            if (mode == Feather) g.TranslateTransform(0, -8f);
            if (mode == Mouse) g.TranslateTransform(2f, 2f);
            PaintToy(g, mode, 0.1f, yarnAccent);
        }
        g.Restore(st);
    }
}
