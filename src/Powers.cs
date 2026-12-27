using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Direct3D 11 GPU Superhero Power Engine (converted from cat-cursor Mac-only Powers.swift!):
// - Simulates all 6 elemental superhero powers: Lightning, Fire, Ice, Quake, Shadow, Stars
// - Renders all 8 analytical SDF glow shapes (bolt, flame, flake, star, ring, smoke, rock, core)
//   via Direct3D 11 hardware HLSL instanced shader (C# 5 COM vtable delegates, zero NuGet/DLLs)
// - Automatic 3-tier fallback: Hardware D3D11 GPU -> D3D11 WARP -> pure GDI+ fallback
// - Dynamic tight bounding-box layered overlay (0% GPU/CPU when idle/empty) + Studio live drift preview
internal enum SparkGlow : int
{
    Bolt = 0,
    Flame = 1,
    Flake = 2,
    Star = 3,
    Ring = 4,
    Smoke = 5,
    Rock = 6,
    Core = 7
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct SparkGpu
{
    public float ax, ay, bx, by;
    public float r, g, b, a;
    public float ra, rb, kind, turn;
}

internal sealed class PowerEngine
{
    struct Bit
    {
        public float px, py, vx, vy;
        public double age, life;
        public float r, grow, turn, spin;
        public SparkGlow kind;
        public float cr, cg, cb, ca;
        public float fall, floor;
    }

    struct Arc
    {
        public PointF[] pts;
        public double age, life;
        public float w;
        public float cr, cg, cb, ca;
    }

    struct TrailSample
    {
        public float x, y;
        public double t;
        public bool on;
    }

    readonly Random rng = new Random(0x504F5752);
    readonly List<Bit> bits = new List<Bit>(128);
    readonly List<Arc> arcs = new List<Arc>(32);
    readonly List<TrailSample> trail = new List<TrailSample>(64);
    readonly List<SparkGpu> outBuf = new List<SparkGpu>(256);
    readonly List<SparkGpu> coreBuf = new List<SparkGpu>(96);
    readonly List<PointF> pathPts = new List<PointF>(64);
    readonly List<double> pathAge = new List<double>(64);
    readonly float[][] strands = new float[4][];
    double clock, strandAt, nextIdle = 1.2, nextStateBurst;
    float owed;
    PowerKind kind = PowerKind.None;

    public PowerEngine()
    {
        for (int i = 0; i < 4; i++) strands[i] = new float[64];
        RefreshStrands();
    }

    public bool Empty
    {
        get
        {
            if (bits.Count > 0 || arcs.Count > 0) return false;
            for (int i = 0; i < trail.Count; i++)
                if (trail[i].on) return false;
            return true;
        }
    }

    public void Clear()
    {
        bits.Clear();
        arcs.Clear();
        trail.Clear();
        owed = 0;
        nextStateBurst = 0;
    }

    float Rand(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }

    static void UnpackColor(int rgb, float alpha, out float r, out float g, out float b, out float a)
    {
        r = ((rgb >> 16) & 255) / 255f;
        g = ((rgb >> 8) & 255) / 255f;
        b = (rgb & 255) / 255f;
        a = alpha;
    }

    void RefreshStrands()
    {
        for (int s = 0; s < 4; s++)
            for (int i = 0; i < 64; i++)
                strands[s][i] = Rand(-1f, 1f);
    }

    static void PowerPalette(PowerKind pk, CharacterSpec spec, out int mainRgb, out int secondRgb)
    {
        if (spec != null && spec.DefaultPower == pk && pk != PowerKind.None)
        {
            mainRgb = spec.PowerColor;
            secondRgb = spec.AccColor != 0 ? spec.AccColor : spec.PowerColor;
            return;
        }
        switch (pk)
        {
            case PowerKind.Lightning: mainRgb = 0x27C4F5; secondRgb = 0xFFC21F; break;
            case PowerKind.Fire:      mainRgb = 0xFF7A1A; secondRgb = 0xE8352B; break;
            case PowerKind.Ice:       mainRgb = 0x5BC4F0; secondRgb = 0xBFEAFB; break;
            case PowerKind.Quake:     mainRgb = 0xE0A03A; secondRgb = 0xE8702A; break;
            case PowerKind.Shadow:    mainRgb = 0x7A4FE0; secondRgb = 0x5038B0; break;
            case PowerKind.Stars:     mainRgb = 0xFFC933; secondRgb = 0xF0569A; break;
            default:                  mainRgb = 0xFFFFFF; secondRgb = 0xFFFFFF; break;
        }
    }

    // Coordinates are screen-space pixels (y down!). feet = pet ground contact point, k = unit scale (px/rig unit).
    public void Step(
        double dt, PowerKind power, CharacterSpec spec,
        float feetX, float feetY, float k,
        string state, int hit, bool voice,
        float pawX, float pawY,
        float driftX, float driftY, bool quiet)
    {
        if (power != kind)
        {
            Clear();
            kind = power;
        }
        if (dt <= 0) return;
        clock += dt;
        float d = (float)dt;
        int mainHex, secondHex;
        PowerPalette(power, spec, out mainHex, out secondHex);
        float mr, mg, mb, ma, sr, sg, sb, sa;
        UnpackColor(mainHex, 1f, out mr, out mg, out mb, out ma);
        UnpackColor(secondHex, 1f, out sr, out sg, out sb, out sa);

        float drag = (float)Math.Exp(-2.2 * dt);
        for (int i = bits.Count - 1; i >= 0; i--)
        {
            Bit b = bits[i];
            b.age += dt;
            if (b.fall > 0f) b.vy += b.fall * k * d; // y down: gravity adds +vy
            b.px += (b.vx + driftX) * d;
            b.py += (b.vy + driftY) * d;
            if (b.fall > 0f && b.py > b.floor)
            {
                b.py = b.floor;
                b.vy *= -0.35f;
                b.vx *= 0.6f;
            }
            b.vx *= drag;
            if (b.fall <= 0f) b.vy *= drag;
            b.r += b.grow * k * d;
            b.turn += b.spin * d;
            if (b.age >= b.life || b.r <= 0.35f) bits.RemoveAt(i);
            else bits[i] = b;
        }

        for (int i = arcs.Count - 1; i >= 0; i--)
        {
            Arc a = arcs[i];
            a.age += dt;
            if (a.age >= a.life) { arcs.RemoveAt(i); continue; }
            if (driftX != 0f || driftY != 0f)
            {
                for (int j = 0; j < a.pts.Length; j++)
                    a.pts[j] = new PointF(a.pts[j].X + driftX * d, a.pts[j].Y + driftY * d);
            }
            arcs[i] = a;
        }

        for (int i = trail.Count - 1; i >= 0; i--)
        {
            TrailSample ts = trail[i];
            if (clock - ts.t > 0.34) { trail.RemoveAt(i); continue; }
            if (driftX != 0f || driftY != 0f)
            {
                ts.x += driftX * d;
                ts.y += driftY * d;
                trail[i] = ts;
            }
        }

        if (power == PowerKind.None || quiet) return;

        float lastX = trail.Count > 0 ? trail[trail.Count - 1].x : feetX;
        float lastY = trail.Count > 0 ? trail[trail.Count - 1].y : feetY;
        float dx = feetX - lastX, dy = feetY - lastY;
        float dist = (float)Math.Sqrt(dx * dx + dy * dy);
        float speed = dist / Math.Max(d, 0.001f) / Math.Max(0.25f, k);
        bool fast = state == "run" || state == "pounce" || state == "heroHover" || state == "victoryDance" || state == "drift" || ((state == "walk" || state == "stretch") && speed > 145f) || Math.Abs(driftX) > 40f;
        trail.Add(new TrailSample { x = feetX, y = feetY, t = clock, on = fast });
        if (trail.Count > 48) trail.RemoveAt(0);

        float bodyX = feetX;
        float bodyY = feetY - 28f * k; // y down: above feet

        if (fast && power != PowerKind.Lightning && dist < 600f)
        {
            float effDist = dist > 1f ? dist : (Math.Abs(driftX) * d);
            float div = power == PowerKind.Fire ? 3.2f : power == PowerKind.Shadow ? 4.5f : 6.0f;
            owed += Math.Min(12f, effDist / Math.Max(0.25f, k) / div + 0.25f);
            while (owed >= 1f && bits.Count < 160)
            {
                owed -= 1f;
                float u = Rand(0f, 1f);
                float atX = lastX + dx * u + Rand(-9f, 9f) * k;
                float atY = lastY + dy * u - Rand(8f, 44f) * k;
                switch (power)
                {
                    case PowerKind.Fire:
                        AddFlame(atX, atY, k, mr, mg, mb, sr, sg, sb);
                        break;
                    case PowerKind.Ice:
                        if (rng.NextDouble() < 0.55)
                            AddBit(atX, atY, Rand(-20f, 20f) * k, Rand(-15f, 25f) * k, Rand(0.6f, 1.1f), Rand(3.2f, 6.5f) * k, -1.0f, Rand(0f, 3f), Rand(-2f, 2f), SparkGlow.Flake, mr, mg, mb, 1f, 0f, 0f);
                        else
                            AddBit(atX, feetY - Rand(-2f, 5f) * k, 0f, 0f, 0.9, Rand(4.2f, 8.2f) * k, -4.0f, 0f, 0f, SparkGlow.Smoke, 0.92f, 0.97f, 1.0f, 0.55f, 0f, 0f);
                        break;
                    case PowerKind.Quake:
                        if (rng.NextDouble() < 0.38)
                            AddRock(atX, feetY - 3f * k, k, Rand(-60f, 60f) * k, -Rand(65f, 150f) * k, feetY + Rand(-4f, 6f) * k);
                        else
                            AddBit(atX, feetY - Rand(0f, 6f) * k, Rand(-14f, 14f) * k, -Rand(5f, 24f) * k, 0.55, Rand(4f, 8f) * k, 12f, 0f, 0f, SparkGlow.Smoke, 0.80f, 0.72f, 0.61f, 0.52f, 0f, 0f);
                        break;
                    case PowerKind.Shadow:
                        AddSmoke(atX, atY, k, mr, mg, mb, sr, sg, sb);
                        break;
                    case PowerKind.Stars:
                        if (rng.NextDouble() < 0.65)
                            AddBit(atX, atY, Rand(-18f, 18f) * k, Rand(-18f, 18f) * k, Rand(0.5f, 1.0f), Rand(6f, 13f) * k, -7f, Rand(-0.4f, 0.4f), Rand(-1f, 1f), SparkGlow.Star, mr, mg, mb, 1f, 0f, 0f);
                        else
                            AddBit(atX, atY, Rand(-18f, 18f) * k, Rand(-18f, 18f) * k, Rand(0.5f, 1.0f), Rand(6f, 13f) * k, -7f, Rand(-0.4f, 0.4f), Rand(-1f, 1f), SparkGlow.Star, sr, sg, sb, 1f, 0f, 0f);
                        break;
                }
            }
        }

        if (clock - strandAt > 0.045)
        {
            strandAt = clock;
            RefreshStrands();
        }

        if (hit > 0)
            Burst(pawX, pawY, k, mr, mg, mb, sr, sg, sb, hit == 3 ? 1.5f : 1.0f, feetY);
        if (voice || state == "spinFall" || state == "heroHover" || state == "victoryDance" || state == "drift")
        {
            if (voice || (clock >= nextStateBurst && bits.Count < 16 && arcs.Count < 8))
            {
                Burst(bodyX, bodyY, k, mr, mg, mb, sr, sg, sb, 1.25f, feetY);
                if (!voice) nextStateBurst = clock + 0.16;
            }
        }

        if ((state == "idle" || state == "sit") && clock > nextIdle)
        {
            nextIdle = clock + Rand(0.35f, 1.05f);
            float side = rng.Next(2) == 0 ? 1f : -1f;
            float atX = bodyX + side * Rand(16f, 34f) * k;
            float atY = bodyY + Rand(-24f, 18f) * k;
            switch (power)
            {
                case PowerKind.Lightning:
                    bool useMain = rng.Next(2) == 0;
                    AddArc(atX, atY, atX + side * Rand(8f, 20f) * k, atY + Rand(-20f, 20f) * k, 1.2f * k, 0.17, useMain ? mr : sr, useMain ? mg : sg, useMain ? mb : sb, k);
                    break;
                case PowerKind.Fire:
                    AddFlame(atX, atY, k * 0.72f, mr, mg, mb, sr, sg, sb);
                    break;
                case PowerKind.Ice:
                    AddBit(atX, atY - 26f * k, Rand(-6f, 6f) * k, 22f * k, 1.55, 4.2f * k, -1.5f, 0f, 1f, SparkGlow.Flake, mr, mg, mb, 1f, 0f, 0f);
                    break;
                case PowerKind.Shadow:
                    AddSmoke(atX, feetY - 6f * k, k * 0.8f, mr, mg, mb, sr, sg, sb);
                    break;
                case PowerKind.Stars:
                    AddBit(atX, atY, 0f, -9f * k, 0.9, 9f * k, -5f, 0f, 0.8f, SparkGlow.Star, mr, mg, mb, 1f, 0f, 0f);
                    break;
            }
        }
    }

    void AddBit(float px, float py, float vx, float vy, double life, float r, float grow, float turn, float spin, SparkGlow g, float cr, float cg, float cb, float ca, float fall, float floor)
    {
        if (bits.Count >= 180) return;
        bits.Add(new Bit
        {
            px = px, py = py, vx = vx, vy = vy,
            age = 0, life = life, r = r, grow = grow, turn = turn, spin = spin,
            kind = g, cr = cr, cg = cg, cb = cb, ca = ca, fall = fall, floor = floor
        });
    }

    void AddFlame(float x, float y, float k, float mr, float mg, float mb, float sr, float sg, float sb)
    {
        bool useM = rng.NextDouble() < 0.6;
        AddBit(x, y, Rand(-14f, 14f) * k, -Rand(28f, 85f) * k, Rand(0.30f, 0.62f), Rand(9f, 17f) * k, -20f, 0f, 0f,
            SparkGlow.Flame, useM ? mr : sr, useM ? mg : sg, useM ? mb : sb, 1f, 0f, 0f);
    }

    void AddSmoke(float x, float y, float k, float mr, float mg, float mb, float sr, float sg, float sb)
    {
        bool useS = rng.NextDouble() < 0.7;
        AddBit(x, y, Rand(-16f, 16f) * k, -Rand(2f, 26f) * k, Rand(0.50f, 0.95f), Rand(9f, 16f) * k, 12f, Rand(0f, 6f), Rand(-2f, 2f),
            SparkGlow.Smoke, useS ? sr : mr, useS ? sg : mg, useS ? sb : mb, 0.56f, 0f, 0f);
    }

    void AddRock(float x, float y, float k, float vx, float vy, float floorY)
    {
        AddBit(x, y, vx, vy, Rand(0.55f, 0.90f), Rand(4.2f, 8.2f) * k, -1f, Rand(0f, 6f), Rand(-9f, 9f),
            SparkGlow.Rock, 0.545f, 0.482f, 0.420f, 1f, 620f, floorY);
    }

    void AddArc(float ax, float ay, float bx, float by, float w, double life, float cr, float cg, float cb, float k)
    {
        if (arcs.Count >= 40) return;
        const int n = 7;
        float dx = bx - ax, dy = by - ay;
        float len = Math.Max(1f, (float)Math.Sqrt(dx * dx + dy * dy));
        var pts = new PointF[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float u = (float)i / n;
            float j = (i == 0 || i == n) ? 0f : Rand(-1f, 1f) * Math.Min(9f * k, len * 0.2f);
            pts[i] = new PointF(ax + dx * u - dy / len * j, ay + dy * u + dx / len * j);
        }
        arcs.Add(new Arc { pts = pts, age = 0, life = life, w = w, cr = cr, cg = cg, cb = cb, ca = 1f });
    }

    void Burst(float x, float y, float k, float mr, float mg, float mb, float sr, float sg, float sb, float big, float floorY)
    {
        float off = Rand(0f, 6.283f);
        switch (kind)
        {
            case PowerKind.Lightning:
            {
                int cnt = (int)(7 * big);
                for (int i = 0; i < cnt; i++)
                {
                    float g = off + (float)i / Math.Max(1, cnt) * 6.28318f + Rand(-0.2f, 0.2f);
                    float l = Rand(26f, 52f) * k * big;
                    bool ev = (i & 1) == 0;
                    AddArc(x, y, x + (float)Math.Cos(g) * l, y + (float)Math.Sin(g) * l * 0.75f, 1.5f * k, Rand(0.14f, 0.30f), ev ? mr : sr, ev ? mg : sg, ev ? mb : sb, k);
                }
                AddBit(x, y, 0f, 0f, 0.22, 6f * k, 130f * big, 0f, 0f, SparkGlow.Ring, mr, mg, mb, 1f, 0f, 0f);
                break;
            }
            case PowerKind.Fire:
            {
                int cnt = (int)(16 * big);
                for (int i = 0; i < cnt; i++)
                {
                    float g = off + (float)i / Math.Max(1, cnt) * 6.28318f + Rand(-0.2f, 0.2f);
                    bool useM = rng.NextDouble() < 0.6;
                    AddBit(x, y, (float)Math.Cos(g) * Rand(50f, 130f) * k * big, (float)Math.Sin(g) * Rand(30f, 80f) * k * big - 35f * k,
                        Rand(0.30f, 0.62f), Rand(9f, 17f) * k, -20f, 0f, 0f, SparkGlow.Flame,
                        useM ? mr : sr, useM ? mg : sg, useM ? mb : sb, 1f, 0f, 0f);
                }
                break;
            }
            case PowerKind.Ice:
            {
                int cnt = (int)(8 * big);
                for (int i = 0; i < cnt; i++)
                {
                    float g = off + (float)i / Math.Max(1, cnt) * 6.28318f + Rand(-0.2f, 0.2f);
                    float l = Rand(16f, 30f) * k * big;
                    if (arcs.Count < 40)
                        arcs.Add(new Arc { pts = new[] { new PointF(x, y), new PointF(x + (float)Math.Cos(g) * l, y + (float)Math.Sin(g) * l * 0.7f) }, age = 0, life = 0.4, w = 2.5f * k, cr = mr, cg = mg, cb = mb, ca = 1f });
                    AddBit(x, y, (float)Math.Cos(g) * Rand(40f, 110f) * k, (float)Math.Sin(g) * Rand(30f, 80f) * k - 20f * k,
                        0.75, Rand(4f, 7f) * k, -3f, 0f, Rand(-4f, 4f), SparkGlow.Flake, mr, mg, mb, 1f, 0f, 0f);
                }
                break;
            }
            case PowerKind.Quake:
            {
                for (int i = 0; i < 2; i++)
                    AddBit(x, floorY, 0f, 0f, 0.42 + i * 0.14, (4f - i * 2f) * k + 1f, (120f - i * 35f) * big, 0f, 0f,
                        SparkGlow.Ring, i == 0 ? mr : sr, i == 0 ? mg : sg, i == 0 ? mb : sb, 1f, 0f, 0f);
                int cnt = (int)(9 * big);
                for (int i = 0; i < cnt; i++)
                {
                    float g = off + (float)i / Math.Max(1, cnt) * 6.28318f + Rand(-0.2f, 0.2f);
                    AddRock(x, y, k, (float)Math.Cos(g) * Rand(50f, 130f) * k, -Rand(110f, 230f) * k * big, floorY + Rand(-4f, 10f) * k);
                }
                break;
            }
            case PowerKind.Shadow:
            {
                int cnt = (int)(12 * big);
                for (int i = 0; i < cnt; i++)
                {
                    float g = off + (float)i / Math.Max(1, cnt) * 6.28318f + Rand(-0.2f, 0.2f);
                    bool useS = rng.NextDouble() < 0.7;
                    AddBit(x, y, (float)Math.Cos(g) * Rand(40f, 100f) * k * big, (float)Math.Sin(g) * Rand(25f, 60f) * k * big,
                        Rand(0.50f, 0.95f), Rand(9f, 16f) * k, 12f, Rand(0f, 6f), Rand(-2f, 2f), SparkGlow.Smoke,
                        useS ? sr : mr, useS ? sg : mg, useS ? sb : mb, 0.56f, 0f, 0f);
                }
                break;
            }
            case PowerKind.Stars:
            {
                int cnt = (int)(12 * big);
                for (int i = 0; i < cnt; i++)
                {
                    float g = off + (float)i / Math.Max(1, cnt) * 6.28318f + Rand(-0.2f, 0.2f);
                    bool useS = (i % 3) == 0;
                    AddBit(x, y, (float)Math.Cos(g) * Rand(60f, 150f) * k * big, (float)Math.Sin(g) * Rand(50f, 110f) * k * big,
                        Rand(0.45f, 0.80f), Rand(8f, 15f) * k, -9f, Rand(-0.5f, 0.5f), Rand(-2f, 2f), SparkGlow.Star,
                        useS ? sr : mr, useS ? sg : mg, useS ? sb : mb, 1f, 0f, 0f);
                }
                break;
            }
        }
    }

    void PushSeg(float ax, float ay, float bx, float by, float ra, float rb, float cr, float cg, float cb, float ca, SparkGlow g, float turn)
    {
        var s = new SparkGpu { ax = ax, ay = ay, bx = bx, by = by, r = cr, g = cg, b = cb, a = ca, ra = ra, rb = rb, kind = (float)g, turn = turn };
        outBuf.Add(s);
        if (g == SparkGlow.Bolt)
        {
            s.kind = (float)SparkGlow.Core;
            coreBuf.Add(s);
        }
    }

    public List<SparkGpu> CollectSparks(CharacterSpec spec, float k)
    {
        outBuf.Clear();
        coreBuf.Clear();
        int mainHex, secondHex;
        PowerPalette(kind, spec, out mainHex, out secondHex);
        float mr, mg, mb, ma, sr, sg, sb, sa;
        UnpackColor(mainHex, 1f, out mr, out mg, out mb, out ma);
        UnpackColor(secondHex, 1f, out sr, out sg, out sb, out sa);

        if (kind == PowerKind.Lightning && trail.Count > 2)
        {
            pathPts.Clear();
            pathAge.Clear();
            float carry = 0f, gap = 13f * Math.Max(0.4f, k);
            for (int i = trail.Count - 1; i > 0; i--)
            {
                if (!trail[i].on) continue;
                float ax = trail[i].x, ay = trail[i].y, bx = trail[i - 1].x, by = trail[i - 1].y;
                float dx = bx - ax, dy = by - ay;
                float l = (float)Math.Sqrt(dx * dx + dy * dy);
                if (l <= 0.01f || l >= 900f) continue;
                while (carry <= l && pathPts.Count < 62)
                {
                    float u = carry / l;
                    pathPts.Add(new PointF(ax + dx * u, ay + dy * u));
                    pathAge.Add(clock - trail[i].t);
                    carry += gap;
                }
                carry -= l;
            }
            if (pathPts.Count > 1)
            {
                float[] highs = { 48f, 32f, 18f, 8f };
                for (int n = 0; n < 4; n++)
                {
                    bool ev = (n & 1) == 0;
                    float cr = ev ? mr : sr, cg = ev ? mg : sg, cb = ev ? mb : sb;
                    float w = n == 1 ? 3.0f : 2.0f;
                    for (int i = 0; i < pathPts.Count - 1; i++)
                    {
                        float f = Math.Max(0f, 1f - (float)(pathAge[i] / 0.34));
                        float g = Math.Max(0f, 1f - (float)(pathAge[i + 1] / 0.34));
                        if (f <= 0.02f) break;
                        float out0 = Math.Min(1f, i / 3f);
                        float out1 = Math.Min(1f, (i + 1) / 3f);
                        float p0x = pathPts[i].X + strands[(n + 1) & 3][i] * 6f * k * out0;
                        float p0y = pathPts[i].Y - (highs[n] + strands[n][i] * 11f * out0) * k;
                        float p1x = pathPts[i + 1].X + strands[(n + 1) & 3][i + 1] * 6f * k * out1;
                        float p1y = pathPts[i + 1].Y - (highs[n] + strands[n][i + 1] * 11f * out1) * k;
                        float al = Math.Min(1f, f * 1.6f);
                        PushSeg(p0x, p0y, p1x, p1y, w * k * f, w * k * g, cr, cg, cb, al, SparkGlow.Bolt, 0f);
                        if (i > 1 && Math.Abs(strands[(n + 2) & 3][i]) > 0.86f)
                        {
                            PushSeg(p0x, p0y,
                                p0x + strands[n][i + 1] * 18f * k,
                                p0y + strands[(n + 3) & 3][i] * 20f * k,
                                1.1f * k * f, 0.3f * k, cr, cg, cb, al, SparkGlow.Bolt, 0f);
                        }
                    }
                }
            }
        }

        for (int i = 0; i < bits.Count; i++)
        {
            Bit b = bits[i];
            float u = (float)(b.age / Math.Max(0.01, b.life));
            float al = b.ca * Math.Min(1f, (1f - u) * (b.kind == SparkGlow.Smoke ? 1.2f : 2.2f));
            if (al <= 0.01f) continue;
            PushSeg(b.px, b.py, b.px, b.py, b.r, b.r, b.cr, b.cg, b.cb, al, b.kind, b.turn);
        }

        for (int i = 0; i < arcs.Count; i++)
        {
            Arc a = arcs[i];
            float f = Math.Max(0f, 1f - (float)(a.age / Math.Max(0.01, a.life)));
            float al = Math.Min(1f, f * 1.8f);
            int segs = a.pts.Length - 1;
            for (int j = 0; j < segs; j++)
            {
                float r0 = a.w * (1f - (float)j / segs * 0.8f);
                float r1 = a.w * (1f - (float)(j + 1) / segs * 0.8f);
                PushSeg(a.pts[j].X, a.pts[j].Y, a.pts[j + 1].X, a.pts[j + 1].Y, r0, r1, a.cr, a.cg, a.cb, al, SparkGlow.Bolt, 0f);
            }
        }

        for (int i = 0; i < coreBuf.Count; i++) outBuf.Add(coreBuf[i]);
        return outBuf;
    }
}

// Direct3D 11 Hardware GPU Spark Renderer (100% C# 5 compatible via Marshal.GetDelegateForFunctionPointer!)
// Automatically falls back Hardware D3D11 -> WARP -> GDI+ so it never fails on any Windows PC.
internal sealed unsafe class D3D11SparkRenderer
{
    static readonly object Gate = new object();
    static D3D11SparkRenderer shared;
    public static D3D11SparkRenderer Shared
    {
        get
        {
            lock (Gate)
            {
                if (shared == null) shared = new D3D11SparkRenderer();
                return shared;
            }
        }
    }

    public static void ShutdownShared()
    {
        lock (Gate)
        {
            if (shared != null) shared.Shutdown();
        }
    }

    public bool IsGpuHardware { get; private set; }
    public bool IsD3D11Active { get; private set; }
    public string BackendName { get; private set; }

    [StructLayout(LayoutKind.Sequential)]
    struct Tex2DDesc { public int w, h, mips, array, format, sc, sq, usage, bind, cpu, misc; }

    [StructLayout(LayoutKind.Sequential)]
    struct BufDesc { public int size, usage, bind, cpu, misc, stride; }

    [StructLayout(LayoutKind.Sequential)]
    struct MappedRes { public IntPtr data; public uint rowPitch, depthPitch; }

    [StructLayout(LayoutKind.Sequential)]
    struct Viewport { public float x, y, w, h, minZ, maxZ; }

    [StructLayout(LayoutKind.Sequential)]
    struct RtBlendDesc { public int blendEnable, srcBlend, destBlend, blendOp, srcAlpha, destAlpha, alphaOp, writeMask; }

    [StructLayout(LayoutKind.Sequential)]
    struct BlendDesc
    {
        public int alphaToCov, indepBlend;
        public RtBlendDesc rt0, rt1, rt2, rt3, rt4, rt5, rt6, rt7;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RastDesc
    {
        public int fillMode, cullMode, frontCcw, depthBias;
        public float depthBiasClamp, slopeBias;
        public int depthClip, scissor, multisample, aaLine;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct ViewCB { public float ox, oy, w, h; }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr BlobPtrFn(IntPtr blob);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateBufferFn(IntPtr dev, ref BufDesc d, IntPtr init, out IntPtr buf);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateTex2DFn(IntPtr dev, ref Tex2DDesc d, IntPtr init, out IntPtr tex);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateRtvFn(IntPtr dev, IntPtr res, IntPtr desc, out IntPtr rtv);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateShaderFn(IntPtr dev, IntPtr code, IntPtr len, IntPtr link, out IntPtr shader);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateBlendFn(IntPtr dev, ref BlendDesc d, out IntPtr bs);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateRastFn(IntPtr dev, ref RastDesc d, out IntPtr rs);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetCBsFn(IntPtr ctx, uint slot, uint count, IntPtr* bufs);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetShaderFn(IntPtr ctx, IntPtr shader, IntPtr inst, uint count);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int MapFn(IntPtr ctx, IntPtr res, uint sub, int mapType, uint flags, out MappedRes map);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void UnmapFn(IntPtr ctx, IntPtr res, uint sub);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DrawInstFn(IntPtr ctx, uint vpi, uint ic, uint sv, uint si);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetTopoFn(IntPtr ctx, int topo);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetRtvFn(IntPtr ctx, uint count, IntPtr* rtvs, IntPtr dsv);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetBlendFn(IntPtr ctx, IntPtr bs, float* factor, uint mask);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetRastFn(IntPtr ctx, IntPtr rs);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetVpFn(IntPtr ctx, uint count, ref Viewport vp);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void CopyResFn(IntPtr ctx, IntPtr dst, IntPtr src);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void UpdateSubFn(IntPtr ctx, IntPtr dst, uint sub, IntPtr box, void* src, uint rowP, uint depP);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void ClearRtvFn(IntPtr ctx, IntPtr rtv, float* rgba);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void FlushFn(IntPtr ctx);

    [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter, int type, IntPtr sw, uint flags, IntPtr levels, uint nLevels, uint sdk, out IntPtr dev, out int fl, out IntPtr ctx);
    [DllImport("d3dcompiler_47.dll")] static extern int D3DCompile(byte[] src, IntPtr len, string name, IntPtr defs, IntPtr inc, string entry, string target, uint f1, uint f2, out IntPtr code, out IntPtr err);

    const int MaxBatch = 256;

    const string HlslSource = @"
struct Spark { float4 ab; float4 color; float4 shape; };
cbuffer CView : register(b0) { float4 view; };
cbuffer CSparks : register(b1) { Spark sp[256]; };
struct VOut {
    float4 pos : SV_Position;
    float2 p : TEXCOORD0;
    nointerpolation float4 color : TEXCOORD1;
    nointerpolation float4 ab : TEXCOORD2;
    nointerpolation float4 shape : TEXCOORD3;
};
VOut vs(uint v : SV_VertexID, uint i : SV_InstanceID) {
    Spark q = sp[i];
    float2 a = q.ab.xy, b = q.ab.zw, d = b - a;
    float l = length(d);
    d = l > 0.001 ? d / l : float2(1.0, 0.0);
    float r = max(q.shape.x, q.shape.y);
    float pad = (int(q.shape.z) == 0 || int(q.shape.z) == 7) ? r * 4.0 + 3.0 : r * 1.5 + 2.0;
    float2 c = float2((v & 1) != 0 ? 1.0 : -1.0, (v & 2) != 0 ? 1.0 : -1.0);
    float2 p = (c.x > 0.0 ? b : a) + d * (c.x * pad) + float2(-d.y, d.x) * (c.y * pad);
    VOut o;
    float ndcX = ((p.x - view.x) / view.z) * 2.0 - 1.0;
    float ndcY = 1.0 - ((p.y - view.y) / view.w) * 2.0;
    o.pos = float4(ndcX, ndcY, 0.0, 1.0);
    o.p = p; o.color = q.color; o.ab = q.ab; o.shape = q.shape;
    return o;
}
float4 ps(VOut inp) : SV_Target {
    float2 a = inp.ab.xy, b = inp.ab.zw, p = inp.p;
    float aa = max(0.5, length(fwidth(p)) * 0.7);
    float r = inp.shape.x, A = inp.color.a;
    float3 col = inp.color.rgb;
    int kind = int(inp.shape.z);
    if (kind == 0) {
        float2 ba = b - a;
        float t = clamp(dot(p - a, ba) / max(dot(ba, ba), 1e-4), 0.0, 1.0);
        float w = lerp(inp.shape.x, inp.shape.y, t);
        float d = length(p - a - ba * t);
        float edge = clamp(0.5 - (d - w * 1.25 - 0.5) / aa, 0.0, 1.0);
        float fadeEdge = 1.0 - smoothstep(w * 2.4 + 1.0, w * 4.0 + 2.0, d);
        float glow = 0.34 * exp(-d * d / (w * w * 5.0 + 2.0)) * fadeEdge * step(0.05, w);
        float al = saturate(max(edge, glow) * A);
        return float4(saturate(col) * al, al);
    }
    if (kind == 7) {
        float2 ba = b - a;
        float t = clamp(dot(p - a, ba) / max(dot(ba, ba), 1e-4), 0.0, 1.0);
        float al = saturate(clamp(0.5 - (length(p - a - ba * t) - lerp(inp.shape.x, inp.shape.y, t) * 0.55) / aa, 0.0, 1.0) * A);
        return float4(al, al, al, al);
    }
    float2 q = float2(p.x - a.x, a.y - p.y) / max(r, 0.01);
    float e = aa / max(r, 0.01);
    float cs = cos(inp.shape.w), sn = sin(inp.shape.w);
    float2 g = float2(q.x * cs + q.y * sn, -q.x * sn + q.y * cs);
    if (kind == 1) {
        float d = length(float2(q.x * (1.0 + max(0.0, q.y) * 0.55), q.y * (q.y > 0.0 ? 0.78 : 1.0)));
        float al = saturate((1.0 - smoothstep(0.72, 1.0, d)) * A);
        float3 hot = lerp(col, float3(1.0, 0.96, 0.72), 1.0 - smoothstep(0.1, 0.62, length(q + float2(0.0, 0.22))));
        return float4(saturate(hot) * al, al);
    }
    if (kind == 2) {
        float an = (dot(g, g) > 1e-6) ? atan2(g.y, g.x) : 0.0;
        float s6 = 1.0471975;
        an = abs(frac(an / s6 + 0.5) - 0.5) * s6;
        float2 h = length(g) * float2(cos(an), sin(an));
        float d = max(h.y - 0.09, h.x - 1.0);
        float2 n = h - float2(0.52, 0.0);
        d = min(d, max(abs(n.y - n.x) - 0.09, max(n.x - 0.26, -n.x)));
        float in1 = clamp(0.5 - d / e, 0.0, 1.0);
        float rim = clamp(0.5 - (d - 0.13) / e, 0.0, 1.0) * 0.85;
        float al = saturate(max(in1, rim) * A);
        return float4(saturate(lerp(col, float3(1.0, 1.0, 1.0), in1)) * al, al);
    }
    if (kind == 3) {
        float2 h = abs(g);
        float d = (sqrt(h.x) + sqrt(h.y)) - 1.0;
        float al = clamp(0.5 - d / (e * 1.5 + 0.02), 0.0, 1.0);
        float glow = 0.25 * exp(-dot(g, g) * 5.0);
        float k2 = saturate(max(al, glow) * A);
        return float4(saturate(lerp(col, float3(1.0, 1.0, 1.0), 1.0 - smoothstep(-0.75, -0.35, d))) * k2, k2);
    }
    if (kind == 4) {
        float2 h = float2(q.x, q.y / 0.5);
        float d = abs(length(h) - 0.86) - 0.09;
        float al = saturate(clamp(0.5 - d / (e * 1.6), 0.0, 1.0) * A * 0.9);
        return float4(saturate(col) * al, al);
    }
    if (kind == 5) {
        float d = min(length(g - float2(0.25, 0.1)) / 0.72, min(length(g + float2(0.32, -0.08)) / 0.62, length(g + float2(0.0, 0.28)) / 0.66));
        float al = saturate((1.0 - smoothstep(0.55, 1.0, d)) * A);
        return float4(saturate(col) * al, al);
    }
    float dr = max(max(abs(g.x), abs(g.y)), (abs(g.x) + abs(g.y)) * 0.72) - 0.8;
    float inn = clamp(0.5 - (dr + 0.16) / e, 0.0, 1.0);
    float all = saturate(clamp(0.5 - dr / e, 0.0, 1.0) * A);
    float3 rc = saturate(lerp(float3(0.98, 0.97, 0.95), saturate(col * (q.y > 0.0 ? 1.12 : 0.85)), inn));
    return float4(min(rc * all, all), all);
}
";

    sealed class Target
    {
        public int w, h;
        public IntPtr tex, rtv, staging;
        public long used;
    }

    readonly List<Target> targets = new List<Target>(4);
    readonly SparkGpu[] batchBuf = new SparkGpu[MaxBatch];
    Bitmap compositeBmp;
    long useClock;
    IntPtr dev, ctx, vs, ps, cbView, cbSparks, blendState, rastState;

    CreateBufferFn fnCreateBuffer;
    CreateTex2DFn fnCreateTex2D;
    CreateRtvFn fnCreateRtv;
    CreateShaderFn fnCreateVS, fnCreatePS;
    CreateBlendFn fnCreateBlend;
    CreateRastFn fnCreateRast;
    SetCBsFn fnVSSetCBs, fnPSSetCBs;
    SetShaderFn fnVSSetShader, fnPSSetShader;
    MapFn fnMap;
    UnmapFn fnUnmap;
    DrawInstFn fnDrawInstanced;
    SetTopoFn fnIASetTopology;
    SetRtvFn fnOMSetRtv;
    SetBlendFn fnOMSetBlend;
    SetRastFn fnRSSetState;
    SetVpFn fnRSSetViewports;
    CopyResFn fnCopyResource;
    UpdateSubFn fnUpdateSubresource;
    ClearRtvFn fnClearRtv;
    FlushFn fnFlush;

    static T Bind<T>(IntPtr comObj, int slot) where T : class
    {
        IntPtr vtbl = Marshal.ReadIntPtr(comObj);
        IntPtr fnPtr = Marshal.ReadIntPtr(vtbl, slot * IntPtr.Size);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(fnPtr, typeof(T));
    }

    static void Release(ref IntPtr p)
    {
        if (p != IntPtr.Zero) { Marshal.Release(p); p = IntPtr.Zero; }
    }

    D3D11SparkRenderer()
    {
        TryInitD3D11();
    }

    void TryInitD3D11()
    {
        int[] reqLevels = { 0xB100, 0xB000, 0xA100, 0xA000 }; // Require FL 10.0+ for vs_4_0/ps_4_0!
        fixed (int* pLevels = reqLevels)
        {
            if (TryCreateD3D11Driver(1, (IntPtr)pLevels, (uint)reqLevels.Length, true, "Direct3D 11 Hardware GPU"))
                return;
            if (TryCreateD3D11Driver(5, (IntPtr)pLevels, (uint)reqLevels.Length, false, "Direct3D 11 WARP"))
                return;
        }
        CleanupD3D11();
        BackendName = "GDI+ Fallback";
    }

    bool TryCreateD3D11Driver(int driverType, IntPtr levelsPtr, uint nLevels, bool isHw, string label)
    {
        try
        {
            int fl;
            int hr = D3D11CreateDevice(IntPtr.Zero, driverType, IntPtr.Zero, 0x20u, levelsPtr, nLevels, 7u, out dev, out fl, out ctx);
            if (hr < 0 || dev == IntPtr.Zero || ctx == IntPtr.Zero)
            {
                CleanupD3D11();
                return false;
            }
            IsGpuHardware = isHw;
            BackendName = label;

            fnCreateBuffer = Bind<CreateBufferFn>(dev, 3);
            fnCreateTex2D = Bind<CreateTex2DFn>(dev, 5);
            fnCreateRtv = Bind<CreateRtvFn>(dev, 9);
            fnCreateVS = Bind<CreateShaderFn>(dev, 12);
            fnCreatePS = Bind<CreateShaderFn>(dev, 15);
            fnCreateBlend = Bind<CreateBlendFn>(dev, 20);
            fnCreateRast = Bind<CreateRastFn>(dev, 22);

            fnVSSetCBs = Bind<SetCBsFn>(ctx, 7);
            fnPSSetShader = Bind<SetShaderFn>(ctx, 9);
            fnVSSetShader = Bind<SetShaderFn>(ctx, 11);
            fnMap = Bind<MapFn>(ctx, 14);
            fnUnmap = Bind<UnmapFn>(ctx, 15);
            fnPSSetCBs = Bind<SetCBsFn>(ctx, 16);
            fnDrawInstanced = Bind<DrawInstFn>(ctx, 21);
            fnIASetTopology = Bind<SetTopoFn>(ctx, 24);
            fnOMSetRtv = Bind<SetRtvFn>(ctx, 33);
            fnOMSetBlend = Bind<SetBlendFn>(ctx, 35);
            fnRSSetState = Bind<SetRastFn>(ctx, 43);
            fnRSSetViewports = Bind<SetVpFn>(ctx, 44);
            fnCopyResource = Bind<CopyResFn>(ctx, 47);
            fnUpdateSubresource = Bind<UpdateSubFn>(ctx, 48);
            fnClearRtv = Bind<ClearRtvFn>(ctx, 50);
            fnFlush = Bind<FlushFn>(ctx, 111);

            IntPtr vsBlob = Compile("vs", "vs_4_0");
            IntPtr psBlob = Compile("ps", "ps_4_0");
            if (vsBlob == IntPtr.Zero || psBlob == IntPtr.Zero)
            {
                Release(ref vsBlob); Release(ref psBlob);
                CleanupD3D11();
                return false;
            }
            try
            {
                var getPtr = Bind<BlobPtrFn>(vsBlob, 3);
                var getLen = Bind<BlobPtrFn>(vsBlob, 4);
                int hr1 = fnCreateVS(dev, getPtr(vsBlob), getLen(vsBlob), IntPtr.Zero, out vs);
                var getPtr2 = Bind<BlobPtrFn>(psBlob, 3);
                var getLen2 = Bind<BlobPtrFn>(psBlob, 4);
                int hr2 = fnCreatePS(dev, getPtr2(psBlob), getLen2(psBlob), IntPtr.Zero, out ps);
                if (hr1 < 0 || hr2 < 0)
                {
                    CleanupD3D11();
                    return false;
                }
            }
            finally
            {
                Release(ref vsBlob);
                Release(ref psBlob);
            }

            var bvd = new BufDesc { size = 16, bind = 4 };
            var bsd = new BufDesc { size = Marshal.SizeOf(typeof(SparkGpu)) * MaxBatch, bind = 4 };
            if (fnCreateBuffer(dev, ref bvd, IntPtr.Zero, out cbView) < 0 ||
                fnCreateBuffer(dev, ref bsd, IntPtr.Zero, out cbSparks) < 0)
            {
                CleanupD3D11();
                return false;
            }

            var bd = new BlendDesc();
            bd.rt0 = new RtBlendDesc
            {
                blendEnable = 1,
                srcBlend = 2,
                destBlend = 6,
                blendOp = 1,
                srcAlpha = 2,
                destAlpha = 6,
                alphaOp = 1,
                writeMask = 0x0F
            };
            var rd = new RastDesc { fillMode = 3, cullMode = 1, depthClip = 1 };
            if (fnCreateBlend(dev, ref bd, out blendState) < 0 ||
                fnCreateRast(dev, ref rd, out rastState) < 0)
            {
                CleanupD3D11();
                return false;
            }
            IsD3D11Active = true;
            return true;
        }
        catch (Exception)
        {
            CleanupD3D11();
            return false;
        }
    }

    static IntPtr Compile(string entry, string target)
    {
        byte[] src = Encoding.ASCII.GetBytes(HlslSource);
        IntPtr code, err;
        int hr = D3DCompile(src, (IntPtr)src.Length, "sparks.hlsl", IntPtr.Zero, IntPtr.Zero, entry, target, 1u << 15, 0u, out code, out err);
        Release(ref err);
        return hr < 0 ? IntPtr.Zero : code;
    }

    void FreeTarget(Target t)
    {
        if (ctx != IntPtr.Zero && fnOMSetRtv != null)
            fnOMSetRtv(ctx, 0u, null, IntPtr.Zero);
        Release(ref t.rtv);
        Release(ref t.tex);
        Release(ref t.staging);
        if (ctx != IntPtr.Zero && fnFlush != null)
            fnFlush(ctx);
    }

    void CleanupD3D11()
    {
        for (int i = 0; i < targets.Count; i++) FreeTarget(targets[i]);
        targets.Clear();
        // NEVER dispose compositeBmp here — it is a CPU GDI+ bitmap that may be LockBits'd during TDR retry!
        Release(ref rastState);
        Release(ref blendState);
        Release(ref cbSparks);
        Release(ref cbView);
        Release(ref ps);
        Release(ref vs);
        Release(ref ctx);
        Release(ref dev);
        fnOMSetRtv = null;
        fnFlush = null;
        IsD3D11Active = false;
        IsGpuHardware = false;
    }

    public void Shutdown()
    {
        lock (Gate)
        {
            CleanupD3D11();
            if (compositeBmp != null) { compositeBmp.Dispose(); compositeBmp = null; }
        }
    }

    Target GetTarget(int w, int h)
    {
        for (int i = 0; i < targets.Count; i++)
        {
            if (targets[i].w == w && targets[i].h == h)
            {
                targets[i].used = ++useClock;
                return targets[i];
            }
        }
        if (targets.Count >= 4)
        {
            int oldest = 0;
            for (int i = 1; i < targets.Count; i++)
                if (targets[i].used < targets[oldest].used) oldest = i;
            FreeTarget(targets[oldest]);
            targets.RemoveAt(oldest);
        }
        var t = new Target { w = w, h = h, used = ++useClock };
        var d = new Tex2DDesc { w = w, h = h, mips = 1, array = 1, format = 87, sc = 1, bind = 0x20 };
        if (fnCreateTex2D(dev, ref d, IntPtr.Zero, out t.tex) < 0) return null;
        d.usage = 3; d.bind = 0; d.cpu = 0x20000;
        if (fnCreateTex2D(dev, ref d, IntPtr.Zero, out t.staging) < 0) { FreeTarget(t); return null; }
        if (fnCreateRtv(dev, t.tex, IntPtr.Zero, out t.rtv) < 0) { FreeTarget(t); return null; }
        targets.Add(t);
        return t;
    }

    bool RenderLockedWithRetry(List<SparkGpu> sparks, float viewX, float viewY, IntPtr dstBits, int dstStride, int w, int h)
    {
        if (!IsD3D11Active) return false;
        if (TryRenderD3D11(sparks, viewX, viewY, dstBits, dstStride, w, h)) return true;
        CleanupD3D11();
        TryInitD3D11();
        return IsD3D11Active && TryRenderD3D11(sparks, viewX, viewY, dstBits, dstStride, w, h);
    }

    // Renders sparks into premultiplied BGRA DIBSection memory (width x height, top-down).
    public bool RenderToDib(List<SparkGpu> sparks, float viewX, float viewY, IntPtr dstBits, int w, int h, Func<Graphics> gdiFallbackProvider)
    {
        if (sparks == null || sparks.Count == 0 || dstBits == IntPtr.Zero || w <= 0 || h <= 0) return false;
        lock (Gate)
        {
            if (RenderLockedWithRetry(sparks, viewX, viewY, dstBits, w * 4, w, h))
                return true;
        }
        Graphics gdiFallback = gdiFallbackProvider != null ? gdiFallbackProvider() : null;
        if (gdiFallback != null)
        {
            gdiFallback.Clear(Color.Transparent);
            RenderGdiFallback(sparks, viewX, viewY, gdiFallback);
            gdiFallback.Flush(FlushIntention.Sync);
            DesktopSense.FlushGdi();
            return true;
        }
        int total = w * h;
        long* p = (long*)dstBits;
        int quads = total >> 1;
        while (quads-- > 0) *p++ = 0;
        if ((total & 1) != 0) *(int*)p = 0;
        return false;
    }

    bool TryRenderD3D11(List<SparkGpu> sparks, float viewX, float viewY, IntPtr dstBits, int dstStride, int w, int h)
    {
        if (dev == IntPtr.Zero || ctx == IntPtr.Zero) return false;
        Target t = GetTarget(w, h);
        if (t == null) return false;

        var vcb = new ViewCB { ox = viewX, oy = viewY, w = w, h = h };
        fnUpdateSubresource(ctx, cbView, 0u, IntPtr.Zero, &vcb, 0u, 0u);

        IntPtr rtv = t.rtv;
        float* clearCol = stackalloc float[4];
        clearCol[0] = 0f; clearCol[1] = 0f; clearCol[2] = 0f; clearCol[3] = 0f;
        fnClearRtv(ctx, rtv, clearCol);
        fnOMSetRtv(ctx, 1u, &rtv, IntPtr.Zero);
        fnOMSetBlend(ctx, blendState, null, 0xFFFFFFFFu);
        fnRSSetState(ctx, rastState);
        var vp = new Viewport { x = 0f, y = 0f, w = w, h = h, minZ = 0f, maxZ = 1f };
        fnRSSetViewports(ctx, 1u, ref vp);
        fnIASetTopology(ctx, 5); // TriangleStrip (4 verts per spark quad)
        fnVSSetShader(ctx, vs, IntPtr.Zero, 0u);
        fnPSSetShader(ctx, ps, IntPtr.Zero, 0u);

        IntPtr* cbs = stackalloc IntPtr[2];
        cbs[0] = cbView;
        cbs[1] = cbSparks;
        fnVSSetCBs(ctx, 0u, 2u, cbs);

        int offset = 0;
        while (offset < sparks.Count)
        {
            int count = Math.Min(MaxBatch, sparks.Count - offset);
            for (int i = 0; i < count; i++) batchBuf[i] = sparks[offset + i];
            fixed (SparkGpu* pBuf = batchBuf)
            {
                fnUpdateSubresource(ctx, cbSparks, 0u, IntPtr.Zero, pBuf, 0u, 0u);
            }
            fnDrawInstanced(ctx, 4u, (uint)count, 0u, 0u);
            offset += count;
        }

        fnCopyResource(ctx, t.staging, t.tex);
        MappedRes map;
        if (fnMap(ctx, t.staging, 0u, 1, 0u, out map) < 0) return false;
        try
        {
            byte* src = (byte*)map.data;
            byte* dst = (byte*)dstBits;
            for (int y = 0; y < h; y++)
            {
                int* sRow = (int*)(src + y * map.rowPitch);
                int* dRow = (int*)(dst + y * dstStride);
                int n = w;
                while (n >= 4)
                {
                    dRow[0] = sRow[0]; dRow[1] = sRow[1]; dRow[2] = sRow[2]; dRow[3] = sRow[3];
                    dRow += 4; sRow += 4; n -= 4;
                }
                while (n-- > 0) *dRow++ = *sRow++;
            }
        }
        finally
        {
            fnUnmap(ctx, t.staging, 0u);
        }
        return true;
    }

    // Lock-safe, zero-alloc, HiDPI-correct composite onto Graphics (used by Studio stage preview & Gallery).
    public void CompositeOntoGraphics(List<SparkGpu> sparks, float viewX, float viewY, int w, int h, Graphics g, float destX, float destY)
    {
        if (sparks == null || sparks.Count == 0 || w <= 0 || h <= 0) return;
        lock (Gate)
        {
            if (IsD3D11Active)
            {
                if (compositeBmp == null || compositeBmp.Width != w || compositeBmp.Height != h)
                {
                    if (compositeBmp != null) compositeBmp.Dispose();
                    compositeBmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                }
                bool ok = false;
                var bd = compositeBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    ok = RenderLockedWithRetry(sparks, viewX, viewY, bd.Scan0, bd.Stride, w, h);
                }
                finally
                {
                    compositeBmp.UnlockBits(bd);
                }
                if (ok)
                {
                    // Explicit destination rect (w, h) avoids GDI+ DrawImageUnscaled HiDPI double-scaling!
                    g.DrawImage(compositeBmp, destX, destY, w, h);
                    return;
                }
            }
        }
        var st = g.Save();
        g.TranslateTransform(destX, destY);
        RenderGdiFallback(sparks, viewX, viewY, g);
        g.Restore(st);
    }

    static Color ToColor(SparkGpu s, float alphaMul)
    {
        int a = Math.Max(0, Math.Min(255, (int)Math.Round(s.a * alphaMul * 255f)));
        int r = Math.Max(0, Math.Min(255, (int)Math.Round(s.r * 255f)));
        int g = Math.Max(0, Math.Min(255, (int)Math.Round(s.g * 255f)));
        int b = Math.Max(0, Math.Min(255, (int)Math.Round(s.b * 255f)));
        return Color.FromArgb(a, r, g, b);
    }

    static void RenderGdiFallback(List<SparkGpu> sparks, float ox, float oy, Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 0; i < sparks.Count; i++)
        {
            SparkGpu s = sparks[i];
            int k = (int)s.kind;
            float ax = s.ax - ox, ay = s.ay - oy, bx = s.bx - ox, by = s.by - oy;
            float r = Math.Max(1f, s.ra);
            if (k == 0)
            {
                using (var p = new Pen(ToColor(s, 0.45f), r * 3.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(p, ax, ay, bx, by);
                using (var p = new Pen(ToColor(s, 1f), r * 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(p, ax, ay, bx, by);
            }
            else if (k == 7)
            {
                using (var p = new Pen(Color.FromArgb(Math.Max(0, Math.Min(255, (int)(s.a * 255))), 255, 255, 255), Math.Max(1f, r * 0.8f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(p, ax, ay, bx, by);
            }
            else if (k == 4)
            {
                using (var p = new Pen(ToColor(s, 0.9f), Math.Max(1.5f, r * 0.16f)))
                    g.DrawEllipse(p, ax - r, ay - r * 0.5f, r * 2f, r);
            }
            else if (k == 3)
            {
                var pts = new PointF[8];
                for (int j = 0; j < 8; j++)
                {
                    double ang = s.turn + j * Math.PI * 0.25;
                    float rad = (j & 1) == 0 ? r : r * 0.28f;
                    pts[j] = new PointF(ax + (float)Math.Cos(ang) * rad, ay + (float)Math.Sin(ang) * rad);
                }
                using (var br = new SolidBrush(ToColor(s, 1f))) g.FillPolygon(br, pts);
            }
            else
            {
                using (var br = new SolidBrush(ToColor(s, 0.85f)))
                    g.FillEllipse(br, ax - r, ay - r, r * 2f, r * 2f);
            }
        }
    }
}

// Click-through tight-bbox GPU layered window for superhero elemental powers (owned by VSync STA render thread).
internal sealed class PowerOverlay : NativeWindow, IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Header { public int size, width, height; public short planes, depth; public int format, length, x, y, used, important; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Blend { public byte op, flags, opacity, alpha; }

    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Header info, uint usage, out IntPtr pixels, IntPtr file, int offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref Point at, ref Size size, IntPtr src, ref Point from, uint key, ref Blend b, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, uint flags);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    readonly PowerEngine engine = new PowerEngine();
    IntPtr dc, dib, dibPixels, prevObj;
    Bitmap bmp;
    Graphics bmpG;
    int bufW, bufH, smallFrames;
    Point lastOrigin;
    Size lastSize;
    byte lastOpacity = 255;
    bool visible, affinitySet, currentHide;

    public bool Active { get { return visible; } }

    void EnsureWindow()
    {
        if (Handle != IntPtr.Zero) return;
        affinitySet = false;
        visible = false;
        CreateHandle(new CreateParams
        {
            Caption = "MyCursorPet Power Layer",
            Style = unchecked((int)0x80000000),
            ExStyle = 0x80000 | 0x20 | 0x8 | 0x80 | 0x08000000
        });
        DesktopSense.HardenLayeredHwnd(Handle);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0082) // WM_NCDESTROY
        {
            visible = false;
            affinitySet = false;
            ReleaseSurface();
        }
        if (DesktopSense.HandleLayeredWndProc(ref m, Handle, true, null)) return;
        base.WndProc(ref m);
    }

    void EnsureSurface(int w, int h)
    {
        if (w == bufW && h == bufH && dc != IntPtr.Zero) return;
        ReleaseSurface();
        dc = CreateCompatibleDC(IntPtr.Zero);
        if (dc == IntPtr.Zero) return;
        var hdr = new Header { size = 40, width = w, height = -h, planes = 1, depth = 32 };
        dib = CreateDIBSection(dc, ref hdr, 0, out dibPixels, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero)
        {
            DeleteDC(dc);
            dc = IntPtr.Zero;
            dibPixels = IntPtr.Zero;
            return;
        }
        prevObj = SelectObject(dc, dib);
        bufW = w; bufH = h;
    }

    Graphics EnsureGdiFallback()
    {
        if (bmpG == null && dibPixels != IntPtr.Zero && bufW > 0 && bufH > 0)
        {
            bmp = new Bitmap(bufW, bufH, bufW * 4, PixelFormat.Format32bppPArgb, dibPixels);
            bmpG = Graphics.FromImage(bmp);
        }
        return bmpG;
    }

    void ReleaseSurface()
    {
        if (bmpG != null) { bmpG.Dispose(); bmpG = null; }
        if (bmp != null) { bmp.Dispose(); bmp = null; }
        if (dc != IntPtr.Zero)
        {
            SelectObject(dc, prevObj);
            DeleteObject(dib);
            DeleteDC(dc);
            dc = IntPtr.Zero; dib = IntPtr.Zero; dibPixels = IntPtr.Zero;
        }
        bufW = bufH = 0;
    }

    public void SetCaptureHide(bool hide)
    {
        currentHide = hide;
        if (visible && Handle != IntPtr.Zero)
        {
            affinitySet = true;
            if (SetWindowDisplayAffinity(Handle, hide ? 0x11u : 0x00u) && dc != IntPtr.Zero && lastSize.Width > 0 && lastSize.Height > 0)
            {
                var origin = lastOrigin;
                var size = lastSize;
                var src = Point.Empty;
                var blend = new Blend { opacity = lastOpacity, alpha = 1 };
                if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref src, 0, ref blend, 2))
                {
                    ShowWindow(Handle, 0);
                    visible = false;
                }
            }
        }
        else affinitySet = false;
    }

    public void HideOverlay()
    {
        engine.Clear();
        if (visible && Handle != IntPtr.Zero) { ShowWindow(Handle, 0); visible = false; }
    }

    public void RaiseBehind(IntPtr petHwnd)
    {
        if (visible && Handle != IntPtr.Zero && petHwnd != IntPtr.Zero)
            SetWindowPos(Handle, petHwnd, 0, 0, 0, 0, 0x041B);
    }

    public void Step(
        double dt, PowerKind power, CharacterSpec spec,
        float feetX, float feetY, float unit,
        string state, int hit, bool voice,
        float pawX, float pawY, double fadeAlpha, bool hideFromCapture, IntPtr petHwnd)
    {
        engine.Step(dt, power, spec, feetX, feetY, unit, state, hit, voice, pawX, pawY, 0f, 0f, fadeAlpha < 0.35);
        if (engine.Empty || fadeAlpha < 0.02)
        {
            if (visible && Handle != IntPtr.Zero) { ShowWindow(Handle, 0); visible = false; }
            return;
        }

        List<SparkGpu> sparks = engine.CollectSparks(spec, unit);
        if (sparks.Count == 0)
        {
            if (visible && Handle != IntPtr.Zero) { ShowWindow(Handle, 0); visible = false; }
            return;
        }

        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int i = 0; i < sparks.Count; i++)
        {
            SparkGpu s = sparks[i];
            float pad = ((int)s.kind == 0 || (int)s.kind == 7) ? Math.Max(s.ra, s.rb) * 4f + 6f : Math.Max(s.ra, s.rb) * 1.6f + 4f;
            float lx = Math.Min(s.ax, s.bx) - pad, rx = Math.Max(s.ax, s.bx) + pad;
            float ty = Math.Min(s.ay, s.by) - pad, by = Math.Max(s.ay, s.by) + pad;
            if (lx < minX) minX = lx; if (rx > maxX) maxX = rx;
            if (ty < minY) minY = ty; if (by > maxY) maxY = by;
        }

        // Quantize bbox to 64px buckets with shrink hysteresis so running flames/bolts never thrash DIBs!
        int maxCap = unit >= 1.4f ? 1280 : 896;
        int rawW = Math.Max(64, (int)Math.Ceiling(maxX - minX));
        int rawH = Math.Max(64, (int)Math.Ceiling(maxY - minY));
        int wantW = Math.Min(maxCap, ((rawW + 63) / 64) * 64);
        int wantH = Math.Min(maxCap, ((rawH + 63) / 64) * 64);
        int w = wantW, h = wantH;
        if (bufW > 0 && bufH > 0 && wantW <= bufW && wantH <= bufH)
        {
            if (wantW < bufW - 64 || wantH < bufH - 64)
            {
                if (++smallFrames < 120) { w = bufW; h = bufH; }
                else smallFrames = 0;
            }
            else
            {
                smallFrames = 0;
                w = bufW; h = bufH;
            }
        }
        else smallFrames = 0;

        int ox = (int)Math.Floor((minX + maxX) * 0.5f - w * 0.5f);
        int oy = (int)Math.Floor((minY + maxY) * 0.5f - h * 0.5f);

        EnsureWindow();
        EnsureSurface(w, h);
        if (dibPixels == IntPtr.Zero) return;

        DesktopSense.FlushGdi();
        if (!D3D11SparkRenderer.Shared.RenderToDib(sparks, ox, oy, dibPixels, w, h, EnsureGdiFallback))
        {
            if (visible && Handle != IntPtr.Zero) { ShowWindow(Handle, 0); visible = false; }
            return;
        }
        DesktopSense.FlushGdi();

        var origin = new Point(ox, oy);
        var size = new Size(w, h);
        var src = Point.Empty;
        byte op = (byte)Math.Round(255.0 * Math.Max(0.0, Math.Min(1.0, fadeAlpha)));
        var blend = new Blend { opacity = op, alpha = 1 };
        if (UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref src, 0, ref blend, 2))
        {
            lastOrigin = origin;
            lastSize = size;
            lastOpacity = op;
            if (!visible)
            {
                ShowWindow(Handle, 8);
                visible = true;
                if (petHwnd != IntPtr.Zero) SetWindowPos(Handle, petHwnd, 0, 0, 0, 0, 0x041B);
            }
            if (!affinitySet || currentHide != hideFromCapture)
            {
                currentHide = hideFromCapture;
                affinitySet = true;
                if (SetWindowDisplayAffinity(Handle, hideFromCapture ? 0x11u : 0x00u))
                    UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref src, 0, ref blend, 2);
            }
        }
        else if (visible)
        {
            ShowWindow(Handle, 0);
            visible = false;
        }
    }

    public void Dispose()
    {
        ReleaseSurface();
        if (Handle != IntPtr.Zero) DestroyHandle();
        visible = false;
    }
}
