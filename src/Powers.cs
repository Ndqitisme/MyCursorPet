using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// Direct3D 11 GPU Cinematic Superhero Power Engine:
// - Simulates all 12 elemental superhero powers: Lightning, Fire, Ice, Quake, Shadow, Stars, Water, Nature, Wind, Solar, Sonic, Crystal
// - Renders 19 analytical HLSL SDF & volumetric light primitives via Direct3D 11 hardware GPU shader (vs_4_0 / ps_4_0, C# 5 COM vtables)
//   including razor-tapered SlashArc blades, smooth EnergyRibbon streams, Anamorphic LensFlares, volumetric GodRays with spectral
//   prism dispersion, 3D-tilted ShockWaves, Chromatic-Split SonicArcs, and Sacred-Geometry Arcane Mandalas (RuneHex)
// - Dual Light/Dark optical contrast via tight rich deep-chroma bloom (zero cartoon black borders on energy!) + strict Windows DWM
//   Premultiplied Alpha invariant (0 <= R,G,B <= A <= 1 on every pixel)
// - Automatic 3-tier fallback: Hardware D3D11 GPU -> D3D11 WARP -> full 19-primitive GDI+ parity fallback
internal enum SparkGlow : int
{
    Bolt = 0,
    Flame = 1,
    Flake = 2,
    Star = 3,
    Ring = 4,
    Smoke = 5,
    Rock = 6,
    Core = 7,
    Crescent = 8,
    Droplet = 9,
    Petal = 10,
    Prism = 11,
    SonicArc = 12,
    RuneHex = 13,
    SlashArc = 14,
    EnergyRibbon = 15,
    LensFlare = 16,
    GodRay = 17,
    ShockWave = 18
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
        public float r, r2, grow, turn, spin;
        public SparkGlow kind;
        public float cr, cg, cb, ca;
        public float fall, floor;
    }

    struct Arc
    {
        public PointF[] pts;
        public double age, life;
        public float w, wEnd, phase;
        public SparkGlow kind;
        public float cr, cg, cb, ca;
    }

    struct TrailSample
    {
        public float x, y;
        public double t;
        public bool on;
    }

    const int MaxBits = 240;
    const int MaxArcs = 64;

    readonly Random rng = new Random(0x504F5752);
    readonly List<Bit> bits = new List<Bit>(180);
    readonly List<Arc> arcs = new List<Arc>(64);
    readonly List<TrailSample> trail = new List<TrailSample>(80);
    readonly List<SparkGpu> outBuf = new List<SparkGpu>(300);
    readonly List<SparkGpu> coreBuf = new List<SparkGpu>(96);
    readonly List<SparkGpu> frontBuf = new List<SparkGpu>(48);
    readonly List<PointF> pathPts = new List<PointF>(76);
    readonly List<double> pathAge = new List<double>(76);
    readonly float[][] strands = new float[4][];

    double clock, strandAt, nextIdle = 0.85, nextStateBurst, nextHoverArc, nextMusicPulse, nextHeroSlash;
    float owed;
    float activeMotion, hoverBlend;
    float anchorFeetX, anchorFeetY, anchorBodyX, anchorBodyY, anchorAng;
    int pulseParity;
    PowerKind kind = PowerKind.None;

    public PowerEngine()
    {
        for (int i = 0; i < 4; i++) strands[i] = new float[76];
        RefreshStrands();
    }

    public bool Empty
    {
        get
        {
            if (bits.Count > 0 || arcs.Count > 0 || activeMotion > 0.015f) return false;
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
        owed = 0f;
        activeMotion = 0f;
        hoverBlend = 0f;
        nextStateBurst = 0;
        nextHoverArc = 0;
        nextMusicPulse = 0;
        nextHeroSlash = 0;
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
            for (int i = 0; i < 76; i++)
                strands[s][i] = Rand(-1f, 1f);
    }

    static bool IsCinematicSix(PowerKind pk)
    {
        return pk == PowerKind.Water || pk == PowerKind.Nature || pk == PowerKind.Wind ||
               pk == PowerKind.Solar || pk == PowerKind.Sonic || pk == PowerKind.Crystal;
    }

    static void PowerPalette(PowerKind pk, CharacterSpec spec, out int mainRgb, out int secondRgb)
    {
        switch (pk)
        {
            case PowerKind.Lightning: mainRgb = 0x27C4F5; secondRgb = 0xFFC21F; break;
            case PowerKind.Fire:      mainRgb = 0xFF7A1A; secondRgb = 0xE8352B; break;
            case PowerKind.Ice:       mainRgb = 0x5BC4F0; secondRgb = 0xBFEAFB; break;
            case PowerKind.Quake:     mainRgb = 0xE0A03A; secondRgb = 0xE8702A; break;
            case PowerKind.Shadow:    mainRgb = 0x7A4FE0; secondRgb = 0x7CF0B4; break;
            case PowerKind.Stars:     mainRgb = 0xFFC933; secondRgb = 0xF0569A; break;
            case PowerKind.Water:     mainRgb = 0x0E90FF; secondRgb = 0x00F2FF; break;
            case PowerKind.Nature:    mainRgb = 0xFF56A4; secondRgb = 0x1EE880; break;
            case PowerKind.Wind:      mainRgb = 0x10EC9E; secondRgb = 0xC4FFF5; break;
            case PowerKind.Solar:     mainRgb = 0xFFB800; secondRgb = 0xFF4814; break;
            case PowerKind.Sonic:     mainRgb = 0xFF1A8E; secondRgb = 0x00F2FF; break;
            case PowerKind.Crystal:   mainRgb = 0xC448FF; secondRgb = 0x28EEFF; break;
            default:
                mainRgb = spec != null && spec.PowerColor != 0 ? spec.PowerColor : 0xFFFFFF;
                secondRgb = spec != null && spec.AccColor != 0 ? spec.AccColor : mainRgb;
                break;
        }
    }

    // Coordinates are screen-space pixels (y down!). feet = pet ground contact point, k = unit scale (px/rig unit).
    public void Step(
        double dt, PowerKind power, CharacterSpec spec,
        float feetX, float feetY, float k,
        string state, int hit, bool voice,
        float pawX, float pawY,
        float driftX, float driftY, bool quiet,
        float musicPeak = 0f)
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
                b.vy *= b.kind == SparkGlow.Droplet ? -0.22f : -0.35f;
                b.vx *= 0.62f;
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

        double trailLife = IsCinematicSix(power) ? 0.72 : 0.34;
        for (int i = trail.Count - 1; i >= 0; i--)
        {
            TrailSample ts = trail[i];
            if (clock - ts.t > trailLife) { trail.RemoveAt(i); continue; }
            if (driftX != 0f || driftY != 0f)
            {
                ts.x += driftX * d;
                ts.y += driftY * d;
                trail[i] = ts;
            }
        }

        if (power == PowerKind.None || quiet)
        {
            activeMotion = Math.Max(0f, activeMotion - d * 4.5f);
            hoverBlend = Math.Max(0f, hoverBlend - d * 4.5f);
            return;
        }

        float lastX = trail.Count > 0 ? trail[trail.Count - 1].x : feetX;
        float lastY = trail.Count > 0 ? trail[trail.Count - 1].y : feetY;
        float dx = feetX - lastX, dy = feetY - lastY;
        float dist = (float)Math.Sqrt(dx * dx + dy * dy);
        float speed = dist / Math.Max(d, 0.001f) / Math.Max(0.25f, k);
        bool heroActive = state == "heroHover" || state == "victoryDance" || state == "spinFall" || state == "drift";
        bool fast = state == "run" || state == "pounce" || heroActive || ((state == "walk" || state == "stretch") && speed > 145f) || Math.Abs(driftX) > 40f;
        trail.Add(new TrailSample { x = feetX, y = feetY, t = clock, on = fast });
        if (trail.Count > 72) trail.RemoveAt(0);

        float bodyX = feetX;
        float bodyY = feetY - 28f * k;
        float moveVx = (dist > 0.5f) ? (dx / Math.Max(d, 0.001f)) : -driftX;
        float moveVy = (dist > 0.5f) ? (dy / Math.Max(d, 0.001f)) : -driftY;
        float moveAng = (Math.Abs(moveVx) + Math.Abs(moveVy) > 5f) ? (float)Math.Atan2(-moveVy, moveVx) : 0f;

        anchorFeetX = feetX;
        anchorFeetY = feetY;
        anchorBodyX = bodyX;
        anchorBodyY = bodyY;
        anchorAng = moveAng;

        float targetMotion = (fast || hit > 0 || voice || musicPeak > 0.25f) ? 1f : 0f;
        float rampRate = targetMotion > activeMotion ? 7.0f : 3.8f;
        activeMotion = Math.Max(0f, Math.Min(1f, activeMotion + (targetMotion - activeMotion) * Math.Min(1f, d * rampRate)));
        float targetHover = heroActive ? 1f : 0f;
        hoverBlend = Math.Max(0f, Math.Min(1f, hoverBlend + (targetHover - hoverBlend) * Math.Min(1f, d * 5.2f)));

        if (fast && dist < 600f)
        {
            float effDist = dist > 1f ? dist : (Math.Abs(driftX) * d);
            if (power == PowerKind.Lightning)
            {
                owed += Math.Min(6f, effDist / Math.Max(0.25f, k) / 14f + 0.16f);
                while (owed >= 1f && bits.Count < MaxBits - 20)
                {
                    owed -= 1f;
                    bool useM = rng.Next(2) == 0;
                    float sx = bodyX + Rand(-22f, 22f) * k;
                    float sy = bodyY + Rand(-20f, 18f) * k;
                    AddBit(sx, sy, Rand(-35f, 35f) * k, Rand(-35f, 25f) * k, Rand(0.22f, 0.42f), Rand(4.2f, 8.0f) * k, -10f, Rand(0f, 3f), Rand(-5f, 5f),
                        SparkGlow.Star, useM ? mr : sr, useM ? mg : sg, useM ? mb : sb, 1f, 0f, 0f);
                }
                if (heroActive && effDist < 2.2f && clock >= nextHoverArc)
                {
                    nextHoverArc = clock + Rand(0.07f, 0.12f);
                    for (int aIdx = 0; aIdx < 2; aIdx++)
                    {
                        float side = (aIdx == 0) ? 1f : -1f;
                        float ax = bodyX + side * Rand(12f, 26f) * k;
                        float ay = bodyY + Rand(-24f, 14f) * k;
                        float bx = ax + side * Rand(12f, 28f) * k;
                        float by = ay + Rand(-24f, 22f) * k;
                        bool ev = (aIdx == 0) ^ (rng.Next(2) == 0);
                        AddArc(ax, ay, bx, by, Rand(1.3f, 2.0f) * k, Rand(0.14f, 0.24f), ev ? mr : sr, ev ? mg : sg, ev ? mb : sb, k);
                    }
                }
            }
            else if (IsCinematicSix(power))
            {
                // Distinct signature kinetic cues per hero along the dash wake (NO uniform circle donuts!)
                float backX = -(float)Math.Cos(moveAng);
                float backY = (float)Math.Sin(moveAng);
                if (clock >= nextHeroSlash)
                {
                    switch (power)
                    {
                        case PowerKind.Water:
                        {
                            // Open Hokusai / Demon-Slayer crashing wave-crest sickle arcs + crisp floor caustic ripple rings!
                            nextHeroSlash = clock + 0.14;
                            pulseParity++;
                            bool upper = (pulseParity & 1) == 0;
                            float sAng = moveAng + (upper ? 0.90f : -0.72f) + Rand(-0.16f, 0.16f);
                            AddBitEx(bodyX + backX * Rand(22f, 54f) * k, bodyY + (upper ? -14f : 6f) * k,
                                backX * 22f * k, Rand(-12f, 8f) * k, 0.36, Rand(24f, 34f) * k, 1.18f, 16f,
                                sAng, upper ? 2.2f : -2.2f, SparkGlow.SlashArc,
                                upper ? sr : mr, upper ? sg : mg, upper ? sb : mb, 0.98f, 0f, 0f);
                            AddBitEx(feetX + backX * Rand(10f, 30f) * k, feetY + 3f * k,
                                0f, 0f, 0.48, 10f * k, 0.34f, 76f, 0f, 0f, SparkGlow.ShockWave,
                                upper ? sr : mr, upper ? sg : mg, upper ? sb : mb, 0.94f, 0f, 0f);
                            break;
                        }
                        case PowerKind.Nature:
                        {
                            // Delicate wispy translucent emerald wind-flourish curving cleanly behind Bloompan
                            nextHeroSlash = clock + 0.19;
                            pulseParity++;
                            bool upper = (pulseParity & 1) == 0;
                            float sAng = moveAng + (upper ? 0.78f : -0.82f);
                            AddBitEx(bodyX + backX * Rand(28f, 62f) * k, bodyY + (upper ? -12f : 8f) * k,
                                backX * 18f * k, Rand(-8f, 8f) * k, 0.42, Rand(26f, 36f) * k, 1.08f, 14f,
                                sAng, upper ? 1.5f : -1.5f, SparkGlow.SlashArc, sr, sg, sb, 0.72f, 0f, 0f);
                            break;
                        }
                        case PowerKind.Wind:
                        {
                            // Razor-sharp diagonal aero-scythe slashes + staggered fighter-jet 3D Mach vapor rings spaced cleanly along wake!
                            nextHeroSlash = clock + 0.11;
                            pulseParity++;
                            bool ev = (pulseParity & 1) == 0;
                            float sAng = moveAng + (ev ? 0.96f : -0.96f) + Rand(-0.20f, 0.20f);
                            AddBitEx(bodyX + backX * Rand(20f, 56f) * k, bodyY + (ev ? -10f : 10f) * k,
                                backX * 30f * k, Rand(-8f, 8f) * k, 0.30, Rand(32f, 44f) * k, 1.12f, 22f,
                                sAng, ev ? 3.2f : -3.2f, SparkGlow.SlashArc,
                                ev ? mr : sr, ev ? mg : sg, ev ? mb : sb, 0.98f, 0f, 0f);
                            // Staggered fighter-jet Mach-cone vapor rings streaking behind Galewolf (spaced out, not bunched!)
                            float ringOff = (pulseParity % 3 == 0) ? 18f : ((pulseParity % 3 == 1) ? 46f : 74f);
                            AddBitEx(bodyX + backX * ringOff * k, bodyY + 1f * k,
                                backX * 42f * k, 0f, 0.34, 14f * k, 0.30f, 54f,
                                moveAng + 1.5708f, 0f, SparkGlow.ShockWave, sr, sg, sb, 0.94f, 0f, 0f);
                            break;
                        }
                        case PowerKind.Solar:
                        {
                            // Slender fiery plasma prominence lick peeling off the corona!
                            nextHeroSlash = clock + 0.17;
                            pulseParity++;
                            bool gold = (pulseParity & 1) == 0;
                            float sAng = moveAng + (gold ? 1.1f : -1.1f) + Rand(-0.25f, 0.25f);
                            AddBitEx(bodyX + backX * 10f * k, bodyY - 2f * k, backX * 10f * k, -6f * k,
                                0.34, Rand(24f, 34f) * k, 1.02f, 16f, sAng, gold ? 2.0f : -2.0f, SparkGlow.SlashArc,
                                gold ? mr : sr, gold ? mg : sg, gold ? mb : sb, 0.88f, 0f, 0f);
                            break;
                        }
                        case PowerKind.Sonic:
                        {
                            // Propagating concentric Spider-Verse chromatic-split bass shockwaves fanned cleanly along the wake!
                            nextHeroSlash = clock + 0.13;
                            pulseParity++;
                            bool flip = (pulseParity & 1) == 0;
                            float wAng = moveAng + 3.14159f + Rand(-0.20f, 0.20f);
                            AddBitEx(bodyX + backX * 16f * k, bodyY - 2f * k,
                                (float)Math.Cos(wAng) * 46f * k, -(float)Math.Sin(wAng) * 26f * k,
                                0.42, Rand(22f, 30f) * k, 0f, 34f, wAng, 0f, SparkGlow.SonicArc,
                                flip ? mr : sr, flip ? mg : sg, flip ? mb : sb, 0.98f, 0f, 0f);
                            break;
                        }
                        case PowerKind.Crystal:
                        {
                            // Piercing iridescent prismatic refraction laser lance splitting off Prismbara's mandala!
                            nextHeroSlash = clock + 0.15;
                            pulseParity++;
                            bool useM = (pulseParity & 1) == 0;
                            float rAng = moveAng + 3.14159f + Rand(-1.05f, 1.05f);
                            float rLen = Rand(54f, 88f) * k;
                            AddBeam(bodyX, bodyY - 4f * k,
                                bodyX + (float)Math.Cos(rAng) * rLen, bodyY - 4f * k - (float)Math.Sin(rAng) * rLen * 0.72f,
                                1.3f * k, 3.0f * k, 0.36, useM ? mr : sr, useM ? mg : sg, useM ? mb : sb, 0.95f, SparkGlow.GodRay, 2.0f);
                            break;
                        }
                    }
                }

                // Tuned per-hero particle cadence: rich sunlit petals for Nature, crisp jewels for Crystal, leaner spray for Water so ribbons shine!
                float div = (power == PowerKind.Nature) ? 4.0f
                    : (power == PowerKind.Crystal) ? 6.2f
                    : (power == PowerKind.Wind) ? 6.2f
                    : (power == PowerKind.Water) ? 7.4f
                    : 8.2f;
                owed += Math.Min(9f, effDist / Math.Max(0.25f, k) / div + 0.20f);
                while (owed >= 1f && bits.Count < MaxBits - 28)
                {
                    owed -= 1f;
                    float u = Rand(0f, 1f);
                    float atX = lastX + dx * u + backX * Rand(4f, 22f) * k + Rand(-12f, 12f) * k;
                    float atY = lastY + dy * u - Rand(6f, 50f) * k;
                    switch (power)
                    {
                        case PowerKind.Water:
                        {
                            double rp = rng.NextDouble();
                            if (rp < 0.62)
                                AddBit(atX, atY, backX * Rand(32f, 86f) * k + Rand(-24f, 24f) * k, -Rand(45f, 112f) * k,
                                    Rand(0.46f, 0.78f), Rand(3.8f, 6.8f) * k, -1.6f,
                                    Rand(-0.5f, 0.5f), Rand(-2.4f, 2.4f), SparkGlow.Droplet,
                                    rng.Next(2) == 0 ? mr : sr, rng.Next(2) == 0 ? mg : sg, rng.Next(2) == 0 ? mb : sb, 0.98f, 360f, feetY + Rand(-2f, 5f) * k);
                            else
                                AddBitEx(atX, atY, backX * Rand(20f, 58f) * k, -Rand(18f, 52f) * k, Rand(0.36f, 0.62f), Rand(4.0f, 7.2f) * k, -1f, -5.0f,
                                    Rand(0f, 1.57f), Rand(-3f, 3f), SparkGlow.Star, sr, sg, sb, 0.98f, 0f, 0f);
                            break;
                        }
                        case PowerKind.Nature:
                        {
                            double rp = rng.NextDouble();
                            if (rp < 0.76)
                            {
                                // Vibrant 3-scale sunlit anime sakura petals (76% sakura pink/pale blossom, 24% spring jade leaf)!
                                bool isLeaf = rng.NextDouble() < 0.24;
                                bool paleBlossom = !isLeaf && rng.NextDouble() < 0.36;
                                float pr = isLeaf ? sr : (paleBlossom ? 1.0f : mr);
                                float pg = isLeaf ? sg : (paleBlossom ? 0.64f : mg);
                                float pb = isLeaf ? sb : (paleBlossom ? 0.84f : mb);
                                float sc = rp < 0.24 ? Rand(9.2f, 13.4f) : (rp < 0.54 ? Rand(6.2f, 9.0f) : Rand(4.2f, 6.0f));
                                AddBit(atX, atY, backX * Rand(12f, 48f) * k + Rand(-16f, 16f) * k, Rand(-24f, 24f) * k,
                                    Rand(0.75f, 1.25f), sc * k, -1.2f,
                                    Rand(0f, 6.28f), Rand(-4.2f, 4.2f), SparkGlow.Petal, pr, pg, pb, 0.98f, 0f, 0f);
                            }
                            else
                            {
                                // Radiant golden spirit-pollen motes!
                                AddBitEx(atX, atY, backX * Rand(10f, 34f) * k, -Rand(14f, 34f) * k, Rand(0.50f, 0.88f), Rand(4.0f, 7.0f) * k, -1f, -3.6f,
                                    Rand(0f, 3f), Rand(-2f, 2f), SparkGlow.Star, 1.0f, 0.88f, 0.36f, 1f, 0f, 0f);
                            }
                            break;
                        }
                        case PowerKind.Wind:
                        {
                            double rp = rng.NextDouble();
                            if (rp < 0.66)
                            {
                                // Razor-thin hyper-velocity needle speed-lances streaking horizontally!
                                float sl = Rand(46f, 92f) * k;
                                float ca = (float)Math.Cos(moveAng), sa2 = -(float)Math.Sin(moveAng);
                                bool useM = rng.NextDouble() < 0.45;
                                AddBeam(atX + ca * sl * 0.25f, atY + sa2 * sl * 0.25f,
                                    atX - ca * sl * 0.75f, atY - sa2 * sl * 0.75f,
                                    1.3f * k, 0.32f * k, 0.24, useM ? mr : sr, useM ? mg : sg, useM ? mb : sb, 0.96f, SparkGlow.GodRay, 0f);
                            }
                            else
                            {
                                AddBitEx(atX, atY, backX * Rand(28f, 65f) * k, Rand(-16f, 16f) * k, Rand(0.28f, 0.50f), Rand(4.0f, 6.8f) * k, -1f, -5.5f,
                                    moveAng, Rand(-4f, 4f), SparkGlow.Star, sr, sg, sb, 0.95f, 0f, 0f);
                            }
                            break;
                        }
                        case PowerKind.Solar:
                        {
                            double rp = rng.NextDouble();
                            if (rp < 0.68)
                                AddBitEx(atX, atY, backX * Rand(16f, 48f) * k + Rand(-16f, 16f) * k, -Rand(22f, 62f) * k,
                                    Rand(0.46f, 0.80f), Rand(4.6f, 8.6f) * k, -1f, -5.0f,
                                    Rand(0f, 1.57f), Rand(-2.4f, 2.4f), SparkGlow.Star,
                                    rng.NextDouble() < 0.65 ? mr : 1.0f, rng.NextDouble() < 0.65 ? mg : 0.94f, rng.NextDouble() < 0.65 ? mb : 0.48f, 1f, 0f, 0f);
                            else
                                AddFlame(atX, atY, k * 0.56f, mr, mg, mb, sr, sg, sb);
                            break;
                        }
                        case PowerKind.Sonic:
                        {
                            pulseParity++;
                            bool useM = (pulseParity & 1) == 0;
                            if (rng.NextDouble() < 0.50)
                            {
                                AddBitEx(atX, atY, backX * Rand(20f, 55f) * k, Rand(-24f, 24f) * k, Rand(0.36f, 0.62f), Rand(4.6f, 8.2f) * k, -1f, -5.4f,
                                    Rand(0f, 1.57f), Rand(-4f, 4f), SparkGlow.Star,
                                    useM ? mr : sr, useM ? mg : sg, useM ? mb : sb, 1f, 0f, 0f);
                            }
                            else
                            {
                                // Crisp neon equalizer laser tick
                                float sl = Rand(20f, 40f) * k;
                                float ca = (float)Math.Cos(moveAng), sa2 = -(float)Math.Sin(moveAng);
                                AddBeam(atX, atY, atX - ca * sl, atY - sa2 * sl, 1.5f * k, 0.45f * k, 0.24,
                                    useM ? sr : mr, useM ? sg : mg, useM ? sb : mb, 0.96f, SparkGlow.GodRay, 0f);
                            }
                            break;
                        }
                        case PowerKind.Crystal:
                        {
                            double rp = rng.NextDouble();
                            if (rp < 0.66)
                            {
                                // Crisp glowing levitating glass-crystal Prism shards trailing cleanly!
                                bool useM = rng.NextDouble() < 0.50;
                                AddBit(atX, atY, backX * Rand(14f, 44f) * k + Rand(-14f, 14f) * k, Rand(-24f, 14f) * k,
                                    Rand(0.62f, 1.02f), Rand(6.5f, 11.2f) * k, -1.8f,
                                    Rand(0f, 6.28f), Rand(-2.4f, 2.4f), SparkGlow.Prism,
                                    useM ? mr : sr, useM ? mg : sg, useM ? mb : sb, 1f, 0f, 0f);
                            }
                            else
                            {
                                AddBitEx(atX, atY, backX * Rand(12f, 38f) * k, -Rand(12f, 26f) * k, Rand(0.45f, 0.78f), Rand(4.8f, 8.4f) * k, -1f, -4.8f,
                                    Rand(0f, 1.57f), Rand(-2f, 2f), SparkGlow.Star, sr, sg, sb, 1f, 0f, 0f);
                            }
                            break;
                        }
                    }
                }
            }
            else
            {
                // Original 5 non-Lightning heroes (Fire, Ice, Quake, Shadow, Stars) — preserved crisp!
                float div = (power == PowerKind.Fire) ? 3.6f : (power == PowerKind.Shadow) ? 4.6f : 5.8f;
                owed += Math.Min(12f, effDist / Math.Max(0.25f, k) / div + 0.24f);
                while (owed >= 1f && bits.Count < MaxBits - 24)
                {
                    owed -= 1f;
                    float u = Rand(0f, 1f);
                    float atX = lastX + dx * u + Rand(-10f, 10f) * k;
                    float atY = lastY + dy * u - Rand(8f, 44f) * k;
                    switch (power)
                    {
                        case PowerKind.Fire:
                        {
                            double rpick = rng.NextDouble();
                            if (rpick < 0.62)
                                AddFlame(atX, atY, k, mr, mg, mb, sr, sg, sb);
                            else if (rpick < 0.84)
                                AddBit(atX, atY, Rand(-22f, 22f) * k, -Rand(35f, 80f) * k, Rand(0.38f, 0.72f), Rand(4.2f, 7.6f) * k, -5f, Rand(0f, 3f), Rand(-4f, 4f),
                                    SparkGlow.Star, 1.0f, 0.84f, 0.28f, 1f, 0f, 0f);
                            else
                                AddBit(atX, atY - 4f * k, Rand(-12f, 12f) * k, -Rand(18f, 42f) * k, Rand(0.45f, 0.80f), Rand(7f, 12f) * k, 9f, Rand(0f, 6f), Rand(-2f, 2f),
                                    SparkGlow.Smoke, 0.44f, 0.17f, 0.16f, 0.62f, 0f, 0f);
                            break;
                        }
                        case PowerKind.Ice:
                        {
                            double rpick = rng.NextDouble();
                            if (rpick < 0.44)
                                AddBit(atX, atY, Rand(-20f, 20f) * k, Rand(-14f, 22f) * k, Rand(0.60f, 1.05f), Rand(4.2f, 7.4f) * k, -1.2f, Rand(0f, 3f), Rand(-2.6f, 2.6f),
                                    SparkGlow.Flake, mr, mg, mb, 1f, 0f, 0f);
                            else if (rpick < 0.76)
                                AddBit(atX, atY, Rand(-26f, 26f) * k, Rand(-22f, 14f) * k, Rand(0.42f, 0.75f), Rand(5.0f, 8.8f) * k, -3.5f, Rand(0f, 6.28f), Rand(-4f, 4f),
                                    SparkGlow.Prism, sr, sg, sb, 1f, 0f, 0f);
                            else
                                AddBit(atX, feetY - Rand(0f, 7f) * k, Rand(-10f, 10f) * k, -Rand(4f, 16f) * k, 0.75, Rand(5.5f, 9.5f) * k, 4.0f, Rand(0f, 6f), Rand(-1.5f, 1.5f),
                                    SparkGlow.Smoke, 0.78f, 0.94f, 1.0f, 0.64f, 0f, 0f);
                            break;
                        }
                        case PowerKind.Quake:
                        {
                            double rpick = rng.NextDouble();
                            if (rpick < 0.36)
                                AddRock(atX, feetY - 3f * k, k, Rand(-64f, 64f) * k, -Rand(70f, 155f) * k, feetY + Rand(-4f, 6f) * k);
                            else if (rpick < 0.84)
                                AddBit(atX, feetY - Rand(0f, 7f) * k, Rand(-16f, 16f) * k, -Rand(6f, 26f) * k, 0.58, Rand(5.5f, 9.5f) * k, 11f, Rand(0f, 6f), Rand(-2f, 2f),
                                    SparkGlow.Smoke, 0.84f, 0.70f, 0.48f, 0.68f, 0f, 0f);
                            else
                                AddArc(atX - Rand(8f, 16f) * k, feetY - 1f * k, atX + Rand(8f, 16f) * k, feetY + Rand(-4f, 3f) * k, 1.4f * k, 0.22, mr, mg, mb, k);
                            break;
                        }
                        case PowerKind.Shadow:
                        {
                            if (rng.NextDouble() < 0.72)
                                AddSmoke(atX, atY, k, mr, mg, mb, 0.42f, 0.24f, 0.78f);
                            else
                                AddBit(atX, atY, Rand(-42f, 42f) * k, Rand(-28f, 28f) * k, Rand(0.34f, 0.58f), Rand(7.2f, 11.8f) * k, -4f,
                                    Rand(0f, 6.28f), Rand(-6.5f, 6.5f), SparkGlow.Crescent, sr, sg, sb, 1f, 0f, 0f);
                            break;
                        }
                        case PowerKind.Stars:
                        {
                            double rpick = rng.NextDouble();
                            if (rpick < 0.82)
                            {
                                bool useM = rng.NextDouble() < 0.62;
                                AddBit(atX, atY, Rand(-20f, 20f) * k, Rand(-20f, 20f) * k, Rand(0.50f, 0.96f), Rand(6.5f, 13.0f) * k, -6.5f, Rand(-0.4f, 0.4f), Rand(-1.6f, 1.6f),
                                    SparkGlow.Star, useM ? mr : sr, useM ? mg : sg, useM ? mb : sb, 1f, 0f, 0f);
                            }
                            else
                                AddBit(atX, atY, Rand(-10f, 10f) * k, -Rand(6f, 18f) * k, Rand(0.36f, 0.56f), Rand(5f, 8f) * k, 22f, 0f, 0f,
                                    SparkGlow.Ring, sr, sg, sb, 0.92f, 0f, 0f);
                            break;
                        }
                    }
                }
            }
        }

        if (clock - strandAt > 0.045)
        {
            strandAt = clock;
            RefreshStrands();
        }

        // Cyberpunk Bass Overdrive musicPeak synergy for Sonic (symmetrical stereo bass waves — no generic lens-flare bar!)
        if (power == PowerKind.Sonic && musicPeak > 0.20f && clock >= nextMusicPulse)
        {
            nextMusicPulse = clock + 0.22;
            float amp = Math.Min(1.50f, 0.90f + musicPeak * 0.90f);
            pulseParity++;
            bool flip = (pulseParity & 1) == 0;
            AddBitEx(bodyX - 12f * k, bodyY - 4f * k, -38f * k * amp, -2f * k, 0.42, 24f * k * amp, 0f, 40f * amp, 3.14159f, 0f,
                SparkGlow.SonicArc, flip ? mr : sr, flip ? mg : sg, flip ? mb : sb, 1f, 0f, 0f);
            AddBitEx(bodyX + 12f * k, bodyY - 4f * k, 38f * k * amp, -2f * k, 0.42, 24f * k * amp, 0f, 40f * amp, 0f, 0f,
                SparkGlow.SonicArc, flip ? sr : mr, flip ? sg : mg, flip ? sb : mb, 1f, 0f, 0f);
            AddBitEx(bodyX, bodyY, 0f, 0f, 0.36, 15f * k, 0.52f, 96f * amp, flip ? 0.34f : -0.34f, 0f,
                SparkGlow.ShockWave, flip ? mr : sr, flip ? mg : sg, flip ? mb : sb, 0.92f, 0f, 0f);
        }

        if (hit > 0)
            Burst(pawX, pawY, k, mr, mg, mb, sr, sg, sb, hit == 3 ? 1.38f : 1.0f, feetY);
        if (voice || heroActive)
        {
            if (voice || (clock >= nextStateBurst && bits.Count < 140 && arcs.Count < 38))
            {
                Burst(bodyX, bodyY, k, mr, mg, mb, sr, sg, sb, voice ? 1.18f : 0.92f, feetY);
                if (!voice) nextStateBurst = clock + (state == "spinFall" ? 0.24 : 0.38);
            }
        }

        if ((state == "idle" || state == "sit") && clock > nextIdle)
        {
            nextIdle = clock + (power == PowerKind.Sonic ? Rand(0.50f, 0.68f) : Rand(0.42f, 0.98f));
            float side = rng.Next(2) == 0 ? 1f : -1f;
            float atX = bodyX + side * Rand(18f, 34f) * k;
            float atY = bodyY + Rand(-24f, 14f) * k;
            switch (power)
            {
                case PowerKind.Lightning:
                {
                    bool useMain = rng.Next(2) == 0;
                    AddArc(atX, atY, atX + side * Rand(10f, 22f) * k, atY + Rand(-20f, 20f) * k, 1.35f * k, 0.19, useMain ? mr : sr, useMain ? mg : sg, useMain ? mb : sb, k);
                    if (rng.NextDouble() < 0.45)
                        AddBit(atX, atY, Rand(-12f, 12f) * k, Rand(-14f, 10f) * k, 0.30, 5.2f * k, -8f, 0f, 3f, SparkGlow.Star, useMain ? sr : mr, useMain ? sg : mg, useMain ? sb : mb, 1f, 0f, 0f);
                    break;
                }
                case PowerKind.Fire:
                {
                    AddFlame(atX, atY, k * 0.74f, mr, mg, mb, sr, sg, sb);
                    if (rng.NextDouble() < 0.5)
                        AddBit(atX + Rand(-5f, 5f) * k, atY - 6f * k, Rand(-8f, 8f) * k, -Rand(22f, 44f) * k, 0.58, 4.4f * k, -4f, 0f, 2f, SparkGlow.Star, 1.0f, 0.85f, 0.30f, 1f, 0f, 0f);
                    break;
                }
                case PowerKind.Ice:
                {
                    AddBit(atX, atY - 22f * k, Rand(-7f, 7f) * k, 20f * k, 1.45, 5.2f * k, -1.2f, Rand(0f, 3f), 1.4f, SparkGlow.Flake, mr, mg, mb, 1f, 0f, 0f);
                    if (rng.NextDouble() < 0.42)
                        AddBit(bodyX + side * Rand(12f, 26f) * k, feetY - 3f * k, side * 6f * k, -5f * k, 0.85, 6.2f * k, 3.5f, 0f, 0.6f, SparkGlow.Smoke, 0.80f, 0.95f, 1.0f, 0.55f, 0f, 0f);
                    break;
                }
                case PowerKind.Quake:
                {
                    AddBit(bodyX + side * Rand(12f, 26f) * k, feetY - 2f * k, side * Rand(6f, 16f) * k, -Rand(6f, 16f) * k, 0.72, Rand(5.2f, 8.4f) * k, 7f, Rand(0f, 6f), Rand(-1.5f, 1.5f),
                        SparkGlow.Smoke, 0.88f, 0.72f, 0.44f, 0.62f, 0f, 0f);
                    AddBit(bodyX - side * Rand(14f, 26f) * k, feetY - Rand(8f, 16f) * k, 0f, -Rand(14f, 22f) * k, 0.95, Rand(4.0f, 5.8f) * k, -0.8f, Rand(0f, 6f), Rand(-3.5f, 3.5f),
                        SparkGlow.Rock, 0.72f, 0.58f, 0.42f, 1f, 38f, feetY - 2f * k);
                    break;
                }
                case PowerKind.Shadow:
                {
                    AddSmoke(atX, feetY - 6f * k, k * 0.82f, mr, mg, mb, 0.40f, 0.24f, 0.76f);
                    if (rng.NextDouble() < 0.45)
                        AddBit(atX, atY, side * 12f * k, -8f * k, 0.48, 7.6f * k, -3f, Rand(0f, 6.28f), side * 4.5f, SparkGlow.Crescent, sr, sg, sb, 0.98f, 0f, 0f);
                    break;
                }
                case PowerKind.Stars:
                {
                    bool useM = rng.NextDouble() < 0.65;
                    AddBit(atX, atY, Rand(-5f, 5f) * k, -12f * k, 0.95, 8.8f * k, -4.5f, 0f, 1.2f, SparkGlow.Star, useM ? mr : sr, useM ? mg : sg, useM ? mb : sb, 1f, 0f, 0f);
                    break;
                }
                case PowerKind.Water:
                {
                    AddBitEx(bodyX, feetY + 2f * k, 0f, 0f, 0.68, 12f * k, 0.36f, 44f, 0f, 0f, SparkGlow.ShockWave, sr, sg, sb, 0.82f, 0f, 0f);
                    AddBit(atX, atY + 4f * k, Rand(-6f, 6f) * k, -Rand(18f, 32f) * k, 0.85, Rand(4.4f, 6.8f) * k, -1.2f, 0f, 1.2f, SparkGlow.Droplet, mr, mg, mb, 0.94f, 0f, 0f);
                    break;
                }
                case PowerKind.Nature:
                {
                    bool useLeaf = rng.NextDouble() < 0.25;
                    AddBit(atX, atY - 22f * k, side * Rand(10f, 20f) * k, Rand(16f, 26f) * k, 1.50, Rand(6.5f, 10.2f) * k, -0.8f, Rand(0f, 6.28f), side * Rand(2.2f, 3.8f),
                        SparkGlow.Petal, useLeaf ? sr : mr, useLeaf ? sg : mg, useLeaf ? sb : mb, 0.98f, 0f, 0f);
                    break;
                }
                case PowerKind.Wind:
                {
                    float ang = side > 0 ? 0.55f : 2.58f;
                    AddBitEx(bodyX, bodyY - 2f * k, side * 14f * k, -8f * k, 0.48, Rand(24f, 34f) * k, 1.12f, 14f, ang, side * 3.4f,
                        SparkGlow.SlashArc, rng.Next(2) == 0 ? mr : sr, rng.Next(2) == 0 ? mg : sg, rng.Next(2) == 0 ? mb : sb, 0.88f, 0f, 0f);
                    break;
                }
                case PowerKind.Solar:
                {
                    AddBitEx(bodyX, bodyY - 8f * k, 0f, -4f * k, 0.82, 46f * k, 0.28f, 6f, 0f, 0f, SparkGlow.LensFlare, mr, mg, mb, 0.72f, 0f, 0f);
                    AddBitEx(atX, atY, Rand(-6f, 6f) * k, -Rand(16f, 28f) * k, 0.88, Rand(4.8f, 7.6f) * k, -1f, -3.5f, 0f, 1.4f, SparkGlow.Star, 1.0f, 0.92f, 0.46f, 0.94f, 0f, 0f);
                    break;
                }
                case PowerKind.Sonic:
                {
                    pulseParity++;
                    bool useM = (pulseParity & 1) == 0;
                    float sAng = side > 0 ? 0.16f : 2.98f;
                    AddBitEx(bodyX + side * 12f * k, bodyY - 12f * k, side * 22f * k, -4f * k, 0.50, 18f * k, 0f, 28f, sAng, 0f,
                        SparkGlow.SonicArc, useM ? mr : sr, useM ? mg : sg, useM ? mb : sb, 0.96f, 0f, 0f);
                    break;
                }
                case PowerKind.Crystal:
                {
                    bool useM = rng.Next(2) == 0;
                    AddBitEx(bodyX, bodyY - 4f * k, 0f, 0f, 0.95, 34f * k, 0f, 6f, (float)(clock * 0.6), side * 0.9f,
                        SparkGlow.RuneHex, mr, mg, mb, 0.82f, 0f, 0f);
                    AddBit(bodyX + side * Rand(20f, 32f) * k, bodyY + Rand(-16f, 4f) * k, Rand(-4f, 4f) * k, -Rand(6f, 14f) * k, 1.15, Rand(6.2f, 9.6f) * k, -1.0f,
                        Rand(-0.35f, 0.35f), side * 1.6f, SparkGlow.Prism, useM ? mr : sr, useM ? mg : sg, useM ? mb : sb, 0.98f, 0f, 0f);
                    break;
                }
            }
        }
    }

    void AddBit(float px, float py, float vx, float vy, double life, float r, float grow, float turn, float spin, SparkGlow g, float cr, float cg, float cb, float ca, float fall, float floor)
    {
        AddBitEx(px, py, vx, vy, life, r, 0f, grow, turn, spin, g, cr, cg, cb, ca, fall, floor);
    }

    void AddBitEx(float px, float py, float vx, float vy, double life, float r, float r2, float grow, float turn, float spin, SparkGlow g, float cr, float cg, float cb, float ca, float fall, float floor)
    {
        if (bits.Count >= MaxBits) return;
        bits.Add(new Bit
        {
            px = px, py = py, vx = vx, vy = vy,
            age = 0, life = life, r = r, r2 = r2, grow = grow, turn = turn, spin = spin,
            kind = g, cr = cr, cg = cg, cb = cb, ca = ca, fall = fall, floor = floor
        });
    }

    void AddFlame(float x, float y, float k, float mr, float mg, float mb, float sr, float sg, float sb)
    {
        bool useM = rng.NextDouble() < 0.6;
        AddBit(x, y, Rand(-14f, 14f) * k, -Rand(26f, 78f) * k, Rand(0.42f, 0.76f), Rand(8.5f, 16.0f) * k, -13f, Rand(0f, 6.28f), Rand(-5f, 5f),
            SparkGlow.Flame, useM ? mr : sr, useM ? mg : sg, useM ? mb : sb, 1f, 0f, 0f);
    }

    void AddSmoke(float x, float y, float k, float mr, float mg, float mb, float sr, float sg, float sb)
    {
        bool useS = rng.NextDouble() < 0.58;
        AddBit(x, y, Rand(-16f, 16f) * k, -Rand(3f, 26f) * k, Rand(0.55f, 0.96f), Rand(9.5f, 16.5f) * k, 11f, Rand(0f, 6f), Rand(-2f, 2f),
            SparkGlow.Smoke, useS ? sr : mr, useS ? sg : mg, useS ? sb : mb, 0.82f, 0f, 0f);
    }

    void AddRock(float x, float y, float k, float vx, float vy, float floorY)
    {
        bool warm = rng.NextDouble() < 0.55;
        AddBit(x, y, vx, vy, Rand(0.58f, 0.94f), Rand(4.8f, 8.8f) * k, -1f, Rand(0f, 6f), Rand(-9f, 9f),
            SparkGlow.Rock, warm ? 0.72f : 0.56f, warm ? 0.54f : 0.49f, warm ? 0.36f : 0.42f, 1f, 620f, floorY);
    }

    void AddArc(float ax, float ay, float bx, float by, float w, double life, float cr, float cg, float cb, float k)
    {
        if (arcs.Count >= MaxArcs) return;
        const int n = 7;
        float dx = bx - ax, dy = by - ay;
        float len = Math.Max(1f, (float)Math.Sqrt(dx * dx + dy * dy));
        var pts = new PointF[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float u = (float)i / n;
            float j = (i == 0 || i == n) ? 0f : Rand(-1f, 1f) * Math.Min(9f * k, len * 0.22f);
            pts[i] = new PointF(ax + dx * u - dy / len * j, ay + dy * u + dx / len * j);
        }
        arcs.Add(new Arc { pts = pts, age = 0, life = life, w = w, wEnd = w * 0.22f, kind = SparkGlow.Bolt, cr = cr, cg = cg, cb = cb, ca = 1f });
    }

    void AddBeam(float ax, float ay, float bx, float by, float wStart, float wEnd, double life, float cr, float cg, float cb, float ca, SparkGlow beamKind, float phase)
    {
        if (arcs.Count >= MaxArcs) return;
        arcs.Add(new Arc
        {
            pts = new[] { new PointF(ax, ay), new PointF(bx, by) },
            age = 0, life = life, w = wStart, wEnd = wEnd, phase = phase,
            kind = beamKind, cr = cr, cg = cg, cb = cb, ca = ca
        });
    }

    void Burst(float x, float y, float k, float mr, float mg, float mb, float sr, float sg, float sb, float big, float floorY)
    {
        float off = Rand(0f, 6.283f);
        switch (kind)
        {
            case PowerKind.Lightning:
            {
                int cnt = (int)(8 * big);
                for (int i = 0; i < cnt; i++)
                {
                    float g = off + (float)i / Math.Max(1, cnt) * 6.28318f + Rand(-0.2f, 0.2f);
                    float l = Rand(28f, 56f) * k * big;
                    bool ev = (i & 1) == 0;
                    AddArc(x, y, x + (float)Math.Cos(g) * l, y + (float)Math.Sin(g) * l * 0.75f, 1.6f * k, Rand(0.15f, 0.30f), ev ? mr : sr, ev ? mg : sg, ev ? mb : sb, k);
                }
                AddBit(x, y, 0f, 0f, 0.24, 6f * k, 138f * big, 0f, 0f, SparkGlow.Ring, mr, mg, mb, 1f, 0f, 0f);
                AddBit(x, y, 0f, 0f, 0.30, 4f * k, 96f * big, 0f, 0f, SparkGlow.Ring, sr, sg, sb, 0.95f, 0f, 0f);
                for (int i = 0; i < 6; i++)
                {
                    float g = off + i * 1.047f;
                    bool ev = (i & 1) == 0;
                    AddBit(x, y, (float)Math.Cos(g) * Rand(50f, 110f) * k * big, (float)Math.Sin(g) * Rand(40f, 90f) * k * big,
                        0.38, Rand(5.5f, 9.5f) * k, -10f, 0f, 3f, SparkGlow.Star, ev ? sr : mr, ev ? sg : mg, ev ? sb : mb, 1f, 0f, 0f);
                }
                break;
            }
            case PowerKind.Fire:
            {
                AddBit(x, y + 6f * k, 0f, 0f, 0.34, 6f * k, 115f * big, 0f, 0f, SparkGlow.Ring, mr, mg, mb, 0.96f, 0f, 0f);
                int cnt = (int)(14 * big);
                for (int i = 0; i < cnt; i++)
                {
                    float g = off + (float)i / Math.Max(1, cnt) * 6.28318f + Rand(-0.2f, 0.2f);
                    bool useM = rng.NextDouble() < 0.6;
                    AddBit(x, y, (float)Math.Cos(g) * Rand(50f, 125f) * k * big, (float)Math.Sin(g) * Rand(30f, 78f) * k * big - 32f * k,
                        Rand(0.38f, 0.72f), Rand(9f, 16.5f) * k, -14f, Rand(0f, 6.28f), Rand(-4f, 4f), SparkGlow.Flame,
                        useM ? mr : sr, useM ? mg : sg, useM ? mb : sb, 1f, 0f, 0f);
                }
                for (int i = 0; i < 6; i++)
                {
                    float g = off + i * 1.047f + 0.3f;
                    AddBit(x, y, (float)Math.Cos(g) * Rand(65f, 130f) * k * big, (float)Math.Sin(g) * Rand(40f, 90f) * k * big - 25f * k,
                        0.58, Rand(4.8f, 8.2f) * k, -6f, 0f, 3f, SparkGlow.Star, 1.0f, 0.86f, 0.32f, 1f, 0f, 0f);
                }
                break;
            }
            case PowerKind.Ice:
            {
                AddBit(x, y, 0f, 0f, 0.46, 9f * k, 78f * big, off * 0.2f, 1.2f, SparkGlow.RuneHex, mr, mg, mb, 0.98f, 0f, 0f);
                AddBit(x, floorY, 0f, 0f, 0.38, 6f * k, 102f * big, 0f, 0f, SparkGlow.Ring, sr, sg, sb, 0.90f, 0f, 0f);
                int cnt = (int)(8 * big);
                for (int i = 0; i < cnt; i++)
                {
                    float g = off + (float)i / Math.Max(1, cnt) * 6.28318f + Rand(-0.12f, 0.12f);
                    float cg = (float)Math.Cos(g), sg2 = (float)Math.Sin(g);
                    float vx = cg * Rand(72f, 146f) * k * big;
                    float vy = sg2 * Rand(54f, 110f) * k * big - 14f * k;
                    float shardTurn = (float)Math.Atan2(-vy, vx) - 1.5708f;
                    AddBit(x + cg * 10f * k, y + sg2 * 8f * k, vx, vy, Rand(0.46f, 0.74f), Rand(7.2f, 11.4f) * k, -4.2f, shardTurn, Rand(-1.0f, 1.0f),
                        SparkGlow.Prism, (i & 1) == 0 ? sr : mr, (i & 1) == 0 ? sg : mg, (i & 1) == 0 ? sb : mb, 1f, 0f, 0f);
                    AddBit(x + cg * 6f * k, y + sg2 * 5f * k, (float)Math.Cos(g + 0.35f) * Rand(46f, 105f) * k * big, (float)Math.Sin(g + 0.35f) * Rand(34f, 82f) * k * big - 16f * k,
                        0.84, Rand(5.4f, 8.6f) * k, -2.2f, Rand(0f, 3f), Rand(-3.5f, 3.5f), SparkGlow.Flake, mr, mg, mb, 1f, 0f, 0f);
                }
                break;
            }
            case PowerKind.Quake:
            {
                for (int i = 0; i < 2; i++)
                    AddBit(x, floorY, 0f, 0f, 0.44 + i * 0.14, (5f - i * 2f) * k + 1f, (124f - i * 36f) * big, 0f, 0f,
                        SparkGlow.Ring, i == 0 ? mr : sr, i == 0 ? mg : sg, i == 0 ? mb : sb, 1f, 0f, 0f);
                AddBit(x, floorY - 6f * k, 0f, 0f, 0.42, 7f * k, 68f * big, 0.52f, 0.8f, SparkGlow.RuneHex, mr, mg, mb, 0.94f, 0f, 0f);
                int cnt = (int)(10 * big);
                for (int i = 0; i < cnt; i++)
                {
                    float g = off + (float)i / Math.Max(1, cnt) * 6.28318f + Rand(-0.2f, 0.2f);
                    AddRock(x, y, k, (float)Math.Cos(g) * Rand(54f, 134f) * k, -Rand(115f, 235f) * k * big, floorY + Rand(-4f, 10f) * k);
                }
                break;
            }
            case PowerKind.Shadow:
            {
                AddBit(x, y, 0f, 0f, 0.38, 8f * k, 122f * big, 0f, 0f, SparkGlow.Ring, mr, mg, mb, 0.96f, 0f, 0f);
                int cnt = (int)(11 * big);
                for (int i = 0; i < cnt; i++)
                {
                    float g = off + (float)i / Math.Max(1, cnt) * 6.28318f + Rand(-0.2f, 0.2f);
                    bool dark = rng.NextDouble() < 0.55;
                    AddBit(x, y, (float)Math.Cos(g) * Rand(42f, 104f) * k * big, (float)Math.Sin(g) * Rand(26f, 66f) * k * big,
                        Rand(0.52f, 0.92f), Rand(9.5f, 16.0f) * k, 11f, Rand(0f, 6f), Rand(-2f, 2f), SparkGlow.Smoke,
                        dark ? 0.40f : mr, dark ? 0.22f : mg, dark ? 0.76f : mb, 0.84f, 0f, 0f);
                }
                int blades = Math.Max(4, (int)(4 * big));
                for (int i = 0; i < blades; i++)
                {
                    float g = off + (float)i / blades * 6.28318f;
                    float cg = (float)Math.Cos(g), sg2 = (float)Math.Sin(g);
                    float vx = cg * Rand(92f, 158f) * k * big;
                    float vy = sg2 * Rand(72f, 122f) * k * big;
                    float bTurn = (float)Math.Atan2(-vy, vx) + 3.14159f;
                    AddBit(x + cg * 12f * k, y + sg2 * 10f * k, vx, vy, Rand(0.36f, 0.56f), Rand(9.0f, 13.2f) * k, -4f, bTurn, (i & 1) == 0 ? 5.5f : -5.5f,
                        SparkGlow.Crescent, sr, sg, sb, 1f, 0f, 0f);
                }
                break;
            }
            case PowerKind.Stars:
            {
                AddBit(x, y, 0f, 0f, 0.44, 7f * k, 74f * big, off, 1.8f, SparkGlow.RuneHex, mr, mg, mb, 0.96f, 0f, 0f);
                AddBit(x, y, 0f, 0f, 0.36, 5f * k, 108f * big, 0f, 0f, SparkGlow.Ring, sr, sg, sb, 0.92f, 0f, 0f);
                int cnt = (int)(14 * big);
                for (int i = 0; i < cnt; i++)
                {
                    float g = off + (float)i / Math.Max(1, cnt) * 6.28318f + Rand(-0.2f, 0.2f);
                    bool useS = (i % 3) == 0;
                    AddBit(x, y, (float)Math.Cos(g) * Rand(62f, 152f) * k * big, (float)Math.Sin(g) * Rand(50f, 112f) * k * big,
                        Rand(0.46f, 0.82f), Rand(8.5f, 15.0f) * k, -8.5f, Rand(-0.5f, 0.5f), Rand(-2.4f, 2.4f), SparkGlow.Star,
                        useS ? sr : mr, useS ? sg : mg, useS ? sb : mb, 1f, 0f, 0f);
                }
                break;
            }
            case PowerKind.Water:
            {
                // Hydro-Jet Abyssal Surge: wide floor caustic water rings + open crashing wave crests + arcing sea-spray jewels (NO circle donut, NO lens bar!)
                for (int i = 0; i < 2; i++)
                {
                    AddBitEx(x, floorY + 3f * k, 0f, 0f, 0.52 + i * 0.14, (16f - i * 5f) * k, 0.34f, (124f - i * 34f) * big, 0f, 0f,
                        SparkGlow.ShockWave, i == 0 ? mr : sr, i == 0 ? mg : sg, i == 0 ? mb : sb, 0.96f, 0f, 0f);
                }
                // Two dramatic OPEN crashing wave-crest sickles (120 deg sweep, offset asymmetrically!)
                AddBitEx(x - 16f * k, y - 6f * k, -18f * k, -10f * k, 0.40, 38f * k * big, 1.24f, 22f * big, 1.05f, 2.8f,
                    SparkGlow.SlashArc, mr, mg, mb, 0.98f, 0f, 0f);
                AddBitEx(x + 6f * k, y + 4f * k, 10f * k, -8f * k, 0.38, 32f * k * big, 1.12f, 24f * big, -0.55f, -2.8f,
                    SparkGlow.SlashArc, sr, sg, sb, 0.96f, 0f, 0f);
                // Crisp arcing pressurized sea-spray droplets flying cleanly outward into negative space!
                int cnt = (int)(8 * big);
                for (int i = 0; i < cnt; i++)
                {
                    float g = off + (float)i / Math.Max(1, cnt) * 6.28318f + Rand(-0.18f, 0.18f);
                    bool ev = (i & 1) == 0;
                    AddBit(x + (float)Math.Cos(g) * 24f * k, y + (float)Math.Sin(g) * 16f * k,
                        (float)Math.Cos(g) * Rand(86f, 168f) * k * big, -Rand(85f, 185f) * k * big,
                        Rand(0.50f, 0.82f), Rand(4.2f, 7.2f) * k, -1.6f, Rand(-0.4f, 0.4f), Rand(-2.4f, 2.4f),
                        SparkGlow.Droplet, ev ? mr : sr, ev ? mg : sg, ev ? mb : sb, 0.98f, 380f, floorY + Rand(-2f, 6f) * k);
                }
                for (int i = 0; i < 8; i++)
                {
                    float g = off + i * 0.785f + 0.35f;
                    AddBitEx(x + (float)Math.Cos(g) * 26f * k, y + (float)Math.Sin(g) * 18f * k,
                        (float)Math.Cos(g) * Rand(54f, 118f) * k * big, (float)Math.Sin(g) * Rand(38f, 86f) * k * big - 18f * k,
                        0.50, Rand(4.5f, 7.6f) * k, -1f, -5.2f, 0f, 2.5f, SparkGlow.Star, sr, sg, sb, 0.98f, 0f, 0f);
                }
                break;
            }
            case PowerKind.Nature:
            {
                // Anime Sakura Tempest: lush swirling storm of 18+ sunlit notched sakura petals + delicate emerald wind-arc + golden spirit-pollen!
                AddBitEx(x, floorY - 2f * k, 0f, 0f, 0.52, 16f * k, 0.36f, 108f * big, 0f, 0f,
                    SparkGlow.ShockWave, sr, sg, sb, 0.84f, 0f, 0f);
                // Airy open emerald wind-whip framing the petal swirl (translucent, never covers the petals!)
                AddBitEx(x - 10f * k, y - 4f * k, -12f * k, -8f * k, 0.46, 40f * k * big, 1.22f, 18f * big, 0.85f, 2.0f,
                    SparkGlow.SlashArc, sr, sg, sb, 0.74f, 0f, 0f);
                int cnt = (int)(16 * big);
                for (int i = 0; i < cnt; i++)
                {
                    float g = off + (float)i / Math.Max(1, cnt) * 6.28318f + Rand(-0.14f, 0.14f);
                    bool isLeaf = (i % 4) == 0;
                    bool palePink = !isLeaf && (i % 3) == 1;
                    float pr = isLeaf ? sr : (palePink ? 1.0f : mr);
                    float pg = isLeaf ? sg : (palePink ? 0.64f : mg);
                    float pb = isLeaf ? sb : (palePink ? 0.84f : mb);
                    float radStart = Rand(26f, 48f) * k;
                    float spd = Rand(78f, 162f) * k * big;
                    float sc = (i % 3 == 0) ? Rand(9.2f, 13.0f) : ((i % 3 == 1) ? Rand(6.2f, 8.8f) : Rand(4.2f, 6.0f));
                    AddBit(x + (float)Math.Cos(g) * radStart, y - 4f * k + (float)Math.Sin(g) * radStart * 0.78f,
                        (float)Math.Cos(g) * spd, (float)Math.Sin(g) * spd * 0.76f - 28f * k,
                        Rand(0.75f, 1.28f), sc * k, -1.2f, g, (i & 1) == 0 ? 4.2f : -4.2f,
                        SparkGlow.Petal, pr, pg, pb, 0.98f, 0f, 0f);
                }
                for (int i = 0; i < 10; i++)
                {
                    float g = off + i * 0.628f + 0.2f;
                    AddBitEx(x + (float)Math.Cos(g) * 18f * k, y + (float)Math.Sin(g) * 14f * k,
                        (float)Math.Cos(g) * Rand(46f, 118f) * k * big, (float)Math.Sin(g) * Rand(34f, 88f) * k * big - 24f * k,
                        0.72, Rand(4.5f, 7.8f) * k, -1f, -3.8f, 0f, 2.0f, SparkGlow.Star, 1.0f, 0.90f, 0.40f, 1f, 0f, 0f);
                }
                break;
            }
            case PowerKind.Wind:
            {
                // Supersonic Tempest Blade: razor-sharp diagonal aero-scythes + 3D stacked Mach vapor cones + long needle speed-lances!
                AddBitEx(x, y + 2f * k, 0f, 0f, 0.36, 16f * k, 0.34f, 118f * big, anchorAng + 1.5708f, 0f,
                    SparkGlow.ShockWave, sr, sg, sb, 0.96f, 0f, 0f);
                AddBitEx(x - 24f * k, y + 2f * k, -22f * k, 0f, 0.40, 14f * k, 0.34f, 92f * big, anchorAng + 1.5708f, 0f,
                    SparkGlow.ShockWave, mr, mg, mb, 0.90f, 0f, 0f);
                // 3 sleek razor-sharp OPEN aero-scythe blades (never a fuzzy green fog ball!)
                for (int i = 0; i < 3; i++)
                {
                    float a0 = off + i * 2.0944f;
                    bool ev = (i & 1) == 0;
                    AddBitEx(x + (float)Math.Cos(a0) * 10f * k, y + (float)Math.Sin(a0) * 8f * k,
                        (float)Math.Cos(a0) * 24f * k, (float)Math.Sin(a0) * 16f * k,
                        0.36, (36f + i * 7f) * k * big, 1.20f, 26f * big, a0, 4.2f,
                        SparkGlow.SlashArc, ev ? mr : sr, ev ? mg : sg, ev ? mb : sb, 0.98f, 0f, 0f);
                }
                // 8 piercing tangential & slipstream hyper-velocity speed-lances!
                for (int i = 0; i < 8; i++)
                {
                    float g = off + i * 0.785f;
                    float rad = Rand(20f, 44f) * k * big;
                    float cx = x + (float)Math.Cos(g) * rad;
                    float cy = y + (float)Math.Sin(g) * rad * 0.74f;
                    float tx = -(float)Math.Sin(g) * 34f * k * big;
                    float ty = (float)Math.Cos(g) * 24f * k * big;
                    AddBeam(cx - tx * 0.5f, cy - ty * 0.5f, cx + tx, cy + ty, 1.4f * k, 0.32f * k, 0.28,
                        (i & 1) == 0 ? mr : sr, (i & 1) == 0 ? mg : sg, (i & 1) == 0 ? mb : sb, 0.96f, SparkGlow.GodRay, 0f);
                }
                break;
            }
            case PowerKind.Solar:
            {
                // Supernova God-Ray Corona (EXCLUSIVE Anamorphic Cinema Sunburst King!):
                // Crisp piercing golden sunbeams + blinding horizontal anamorphic cross + blazing corona + molten sparks!
                AddBitEx(x, y - 4f * k, 0f, 0f, 0.46, 76f * k * big, 0.30f, 18f * big, 0f, 0f,
                    SparkGlow.LensFlare, mr, mg, mb, 1f, 0f, 0f);
                AddBitEx(x, y - 2f * k, 0f, 0f, 0.42, 16f * k, 0.92f, 112f * big, 0f, 0f,
                    SparkGlow.ShockWave, mr, mg, mb, 0.96f, 0f, 0f);
                // 8 crisp distinct radiating crepuscular golden God-Ray shafts!
                int rays = 8;
                for (int i = 0; i < rays; i++)
                {
                    float g = off + (float)i / rays * 6.28318f + Rand(-0.05f, 0.05f);
                    float len = ((i & 1) == 0 ? Rand(80f, 112f) : Rand(54f, 76f)) * k * big;
                    bool ev = (i & 1) == 0;
                    AddBeam(x, y - 4f * k,
                        x + (float)Math.Cos(g) * len, y - 4f * k + (float)Math.Sin(g) * len * 0.82f,
                        (ev ? 1.8f : 1.2f) * k, (ev ? 6.4f : 4.0f) * k, 0.44,
                        ev ? mr : sr, ev ? mg : sg, ev ? mb : sb, ev ? 0.96f : 0.86f, SparkGlow.GodRay, 0f);
                }
                AddBitEx(x, y - 2f * k, 0f, 0f, 0.38, 34f * k * big, 1.15f, 20f * big, off, 2.2f,
                    SparkGlow.SlashArc, sr, sg, sb, 0.90f, 0f, 0f);
                for (int i = 0; i < 10; i++)
                {
                    float g = off + i * 0.628f + 0.3f;
                    AddBitEx(x + (float)Math.Cos(g) * 18f * k, y + (float)Math.Sin(g) * 14f * k,
                        (float)Math.Cos(g) * Rand(64f, 140f) * k * big, (float)Math.Sin(g) * Rand(48f, 108f) * k * big - 16f * k,
                        0.60, Rand(5.0f, 9.2f) * k, -1f, -6.0f, 0f, 2.2f, SparkGlow.Star, 1.0f, 0.95f, 0.56f, 1f, 0f, 0f);
                }
                break;
            }
            case PowerKind.Sonic:
            {
                // Spider-Verse / Cyberpunk Bass Overdrive: symmetrical chromatic-split shockwaves + counter-tilted holographic cyber-rings (NO horizontal lens bar!)
                AddBitEx(x, y, 0f, 0f, 0.38, 16f * k, 0.54f, 114f * big, 0.36f, 0f,
                    SparkGlow.ShockWave, mr, mg, mb, 0.98f, 0f, 0f);
                AddBitEx(x, y, 0f, 0f, 0.44, 12f * k, 0.54f, 90f * big, -0.36f, 0f,
                    SparkGlow.ShockWave, sr, sg, sb, 0.96f, 0f, 0f);
                float[] waveAngs = { 3.14159f, 0f, 2.52f, -2.52f };
                for (int i = 0; i < waveAngs.Length; i++)
                {
                    float g = waveAngs[i] + Rand(-0.14f, 0.14f);
                    bool ev = (i & 1) == 0;
                    float cg = (float)Math.Cos(g), sg2 = (float)Math.Sin(g);
                    AddBitEx(x + cg * 12f * k, y - sg2 * 10f * k, cg * 58f * k * big, -sg2 * 40f * k * big,
                        0.44, Rand(24f, 34f) * k * big, 0f, 40f * big, g, 0f,
                        SparkGlow.SonicArc, ev ? mr : sr, ev ? mg : sg, ev ? mb : sb, 1f, 0f, 0f);
                }
                for (int i = 0; i < 8; i++)
                {
                    float g = off + i * 0.785f;
                    bool ev = (i & 1) == 0;
                    float len = Rand(34f, 64f) * k * big;
                    AddBeam(x + (float)Math.Cos(g) * 16f * k, y + (float)Math.Sin(g) * 12f * k,
                        x + (float)Math.Cos(g) * (16f * k + len), y + (float)Math.Sin(g) * (12f * k + len * 0.78f),
                        1.7f * k, 0.45f * k, 0.30, ev ? mr : sr, ev ? mg : sg, ev ? mb : sb, 0.95f, SparkGlow.GodRay, 0f);
                    AddBitEx(x + (float)Math.Cos(g + 0.4f) * 20f * k, y + (float)Math.Sin(g + 0.4f) * 14f * k,
                        (float)Math.Cos(g + 0.4f) * Rand(68f, 134f) * k * big, (float)Math.Sin(g + 0.4f) * Rand(50f, 98f) * k * big,
                        0.50, Rand(5.0f, 8.6f) * k, -1f, -5.2f, 0f, 4f, SparkGlow.Star, ev ? sr : mr, ev ? sg : mg, ev ? sb : mb, 1f, 0f, 0f);
                }
                break;
            }
            case PowerKind.Crystal:
            {
                // Arcane Prism Singularity: Doctor Strange counter-rotating sacred-geometry mandalas + rainbow-splitting prismatic laser beams + orbiting glass crystals!
                AddBitEx(x, y - 2f * k, 0f, 0f, 0.60, 26f * k, 0f, 70f * big, 0f, 0.9f,
                    SparkGlow.RuneHex, mr, mg, mb, 1f, 0f, 0f);
                AddBitEx(x, y - 2f * k, 0f, 0f, 0.52, 16f * k, 0f, 48f * big, 0.5236f, -1.3f,
                    SparkGlow.RuneHex, sr, sg, sb, 0.96f, 0f, 0f);
                // 6 long razor-slender iridescent prismatic laser-refraction beams shooting far past the mandala!
                for (int i = 0; i < 6; i++)
                {
                    float g = i * 1.0472f + 0.24f + Rand(-0.06f, 0.06f);
                    float len = ((i & 1) == 0 ? Rand(86f, 118f) : Rand(62f, 86f)) * k * big;
                    bool ev = (i & 1) == 0;
                    AddBeam(x, y - 2f * k,
                        x + (float)Math.Cos(g) * len, y - 2f * k + (float)Math.Sin(g) * len * 0.82f,
                        1.5f * k, 3.4f * k, 0.46, ev ? mr : sr, ev ? mg : sg, ev ? mb : sb, 0.98f, SparkGlow.GodRay, 2.0f);
                }
                // 8 crisp levitating faceted glass-crystal Prism shards orbiting OUTSIDE the mandala rim so sacred geometry stays 100% crisp!
                int cnt = (int)(8 * big);
                for (int i = 0; i < cnt; i++)
                {
                    float g = off + (float)i / Math.Max(1, cnt) * 6.28318f;
                    bool ev = (i & 1) == 0;
                    float cg = (float)Math.Cos(g), sg2 = (float)Math.Sin(g);
                    float vx = cg * Rand(86f, 158f) * k * big;
                    float vy = sg2 * Rand(68f, 124f) * k * big;
                    AddBit(x + cg * 40f * k, y + sg2 * 30f * k, vx, vy, Rand(0.58f, 0.92f), Rand(7.0f, 11.4f) * k, -2.0f,
                        (float)Math.Atan2(-vy, vx) - 1.5708f, ev ? 2.4f : -2.4f,
                        SparkGlow.Prism, ev ? mr : sr, ev ? mg : sg, ev ? mb : sb, 1f, 0f, 0f);
                }
                for (int i = 0; i < 6; i++)
                {
                    float g = off + i * 1.047f + 0.52f;
                    AddBitEx(x + (float)Math.Cos(g) * 28f * k, y + (float)Math.Sin(g) * 22f * k,
                        (float)Math.Cos(g) * Rand(46f, 102f) * k * big, (float)Math.Sin(g) * Rand(36f, 82f) * k * big,
                        0.56, Rand(5.0f, 8.6f) * k, -1f, -4.8f, 0f, 2.0f, SparkGlow.Star, sr, sg, sb, 1f, 0f, 0f);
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

    void PushFront(float ax, float ay, float bx, float by, float ra, float rb, float cr, float cg, float cb, float ca, SparkGlow g, float turn)
    {
        frontBuf.Add(new SparkGpu { ax = ax, ay = ay, bx = bx, by = by, r = cr, g = cg, b = cb, a = ca, ra = ra, rb = rb, kind = (float)g, turn = turn });
    }

    static bool IsBackLayer(SparkGlow g)
    {
        return g == SparkGlow.Smoke || g == SparkGlow.Ring || g == SparkGlow.RuneHex || g == SparkGlow.ShockWave;
    }

    static bool IsFrontBit(SparkGlow g)
    {
        return g == SparkGlow.LensFlare;
    }

    void BuildTrailPath(float gap, double maxAge)
    {
        pathPts.Clear();
        pathAge.Clear();
        float carry = 0f;
        for (int i = trail.Count - 1; i > 0; i--)
        {
            if (!trail[i].on) continue;
            float ax = trail[i].x, ay = trail[i].y, bx = trail[i - 1].x, by = trail[i - 1].y;
            float dx = bx - ax, dy = by - ay;
            float l = (float)Math.Sqrt(dx * dx + dy * dy);
            if (l <= 0.01f || l >= 900f) continue;
            while (carry <= l && pathPts.Count < 72)
            {
                float u = carry / l;
                double age = clock - (trail[i].t + (trail[i - 1].t - trail[i].t) * u);
                if (age > maxAge) break;
                pathPts.Add(new PointF(ax + dx * u, ay + dy * u));
                pathAge.Add(age);
                carry += gap;
            }
            carry -= l;
        }
    }

    // Emits dramatic sweeping multi-strand luminous EnergyRibbons streaming up to ~150px along the pet's dash path!
    void EmitCinematicRibbons(float k, float mr, float mg, float mb, float sr, float sg, float sb)
    {
        BuildTrailPath(9.5f * Math.Max(0.4f, k), 0.72);
        if (pathPts.Count >= 3)
        {
            int ribbonCount = (kind == PowerKind.Water || kind == PowerKind.Wind) ? 3 : 2;
            float maxAge = 0.72f;
            for (int rIdx = 0; rIdx < ribbonCount; rIdx++)
            {
                float cr = mr, cg = mg, cb = mb, baseW = 4.6f, baseH = 28f, amp = 9f, freq = 0.50f, spd = 11f, ph = rIdx * 2.1f, alphaMul = 0.96f;
                switch (kind)
                {
                    case PowerKind.Water:
                        // Bold sweeping 3-tier ocean wave jets: deep royal-blue surge + electric hydro-azure + bright aqua foam crest!
                        if (rIdx == 0) { cr = 0.04f; cg = 0.44f; cb = 1.0f; baseW = 6.8f; baseH = 18f; amp = 13.0f; freq = 0.40f; spd = 10f; ph = 0.0f; alphaMul = 0.98f; }
                        else if (rIdx == 1) { cr = mr; cg = mg; cb = mb; baseW = 5.0f; baseH = 32f; amp = 11.5f; freq = 0.48f; spd = 12f; ph = 1.9f; alphaMul = 0.98f; }
                        else { cr = sr; cg = sg; cb = sb; baseW = 3.2f; baseH = 44f; amp = 9.5f; freq = 0.58f; spd = 14f; ph = 3.8f; alphaMul = 1.0f; }
                        break;
                    case PowerKind.Nature:
                        // Silky sweeping S-curve spiritual jade-emerald gale + warm sunlit gold ribbon!
                        if (rIdx == 0) { cr = sr; cg = sg; cb = sb; baseW = 4.6f; baseH = 26f; amp = 16.0f; freq = 0.34f; spd = 8.0f; ph = 0.0f; alphaMul = 0.92f; }
                        else { cr = 1.0f; cg = 0.80f; cb = 0.44f; baseW = 2.8f; baseH = 38f; amp = 13.5f; freq = 0.42f; spd = 9.2f; ph = 3.14f; alphaMul = 0.92f; }
                        break;
                    case PowerKind.Wind:
                        // Sleek razor-taut aerodynamic slipstream vortex ribbons off Galewolf's aero-wings!
                        if (rIdx == 0) { cr = mr; cg = mg; cb = mb; baseW = 3.8f; baseH = 32f; amp = 10.0f; freq = 0.58f; spd = 16f; ph = 0.0f; alphaMul = 0.98f; }
                        else if (rIdx == 1) { cr = sr; cg = sg; cb = sb; baseW = 2.2f; baseH = 42f; amp = 8.0f; freq = 0.68f; spd = 18f; ph = 2.1f; alphaMul = 0.98f; }
                        else { cr = mr; cg = mg; cb = mb; baseW = 2.2f; baseH = 18f; amp = 7.5f; freq = 0.64f; spd = 17f; ph = 4.2f; alphaMul = 0.92f; }
                        break;
                    case PowerKind.Solar:
                        // Blazing molten-gold & solar-crimson plasma corona streamers!
                        if (rIdx == 0) { cr = mr; cg = mg; cb = mb; baseW = 5.2f; baseH = 34f; amp = 10.5f; freq = 0.44f; spd = 11f; ph = 0.0f; alphaMul = 0.98f; }
                        else { cr = sr; cg = sg; cb = sb; baseW = 3.6f; baseH = 20f; amp = 11.5f; freq = 0.54f; spd = 13f; ph = 2.8f; alphaMul = 0.96f; }
                        break;
                    case PowerKind.Sonic:
                        // Crisp Dual-Channel Synthwave Neon Laser-Ribbon Equalizer (Hot Magenta + Electric Cyan stereo oscilloscope)!
                        if (rIdx == 0) { cr = mr; cg = mg; cb = mb; baseW = 4.0f; baseH = 40f; amp = 11.0f; freq = 1.05f; spd = 20f; ph = 0.0f; alphaMul = 1.0f; }
                        else { cr = sr; cg = sg; cb = sb; baseW = 3.8f; baseH = 18f; amp = 11.0f; freq = 1.05f; spd = 20f; ph = 3.14f; alphaMul = 1.0f; }
                        break;
                    case PowerKind.Crystal:
                        // Sleek iridescent Amethyst + Prismatic Cyan refracted light streams!
                        if (rIdx == 0) { cr = mr; cg = mg; cb = mb; baseW = 3.4f; baseH = 35f; amp = 7.5f; freq = 0.44f; spd = 9.0f; ph = 0.0f; alphaMul = 0.94f; }
                        else { cr = sr; cg = sg; cb = sb; baseW = 2.6f; baseH = 22f; amp = 7.5f; freq = 0.52f; spd = 10.5f; ph = 3.14f; alphaMul = 0.96f; }
                        break;
                }

                float prevX = 0f, prevY = 0f, prevW = 0f;
                for (int i = 0; i < pathPts.Count; i++)
                {
                    float f = Math.Max(0f, 1f - (float)(pathAge[i] / maxAge));
                    if (f <= 0.02f && i > 1) break;
                    PointF pPrev = pathPts[Math.Max(0, i - 1)];
                    PointF pNext = pathPts[Math.Min(pathPts.Count - 1, i + 1)];
                    float tx = pNext.X - pPrev.X, ty = pNext.Y - pPrev.Y;
                    float tl = Math.Max(0.01f, (float)Math.Sqrt(tx * tx + ty * ty));
                    float nx = -ty / tl, ny = tx / tl;

                    float growIn = Math.Min(1f, i / 1.8f);
                    float wave = (float)Math.Sin(i * freq - clock * spd + ph);
                    if (kind == PowerKind.Sonic)
                        wave = wave * 0.65f + (float)Math.Sin(i * freq * 2.5f - clock * spd * 1.5f + ph) * 0.42f;
                    float offN = wave * amp * k * growIn * (0.45f + 0.55f * f);
                    float px = pathPts[i].X + nx * offN;
                    float py = pathPts[i].Y - baseH * k + ny * offN;
                    float wCur = baseW * k * (float)Math.Pow(f, 0.92) * (0.42f + 0.58f * growIn);

                    if (i > 0)
                    {
                        float segAl = Math.Min(1f, f * 1.85f) * alphaMul;
                        if (kind == PowerKind.Sonic)
                            PushFront(prevX, prevY, px, py, prevW, wCur, cr, cg, cb, segAl, SparkGlow.EnergyRibbon, (float)(i * 0.16 - clock * 2.5));
                        else
                            PushSeg(prevX, prevY, px, py, prevW, wCur, cr, cg, cb, segAl, SparkGlow.EnergyRibbon, (float)(i * 0.16 - clock * 2.5));
                    }
                    prevX = px; prevY = py; prevW = wCur;
                }
            }
        }
        else if (hoverBlend > 0.05f)
        {
            // Stationary HeroHover / VictoryDance: twin sweeping 3D ascending vortex ribbons!
            int segs = 16;
            for (int h = 0; h < 2; h++)
            {
                bool useM = (h == 0);
                float cr = useM ? mr : sr, cg = useM ? mg : sg, cb = useM ? mb : sb;
                if (kind == PowerKind.Nature && !useM) { cr = 1.0f; cg = 0.84f; cb = 0.44f; }
                float prevX = 0f, prevY = 0f, prevW = 0f;
                for (int i = 0; i <= segs; i++)
                {
                    float u = (float)i / segs;
                    float ang = (float)(clock * 4.2 + h * 3.14159 + u * 5.2);
                    float radX = (28f + 22f * (float)Math.Sin(u * 3.14159)) * k;
                    float px = anchorBodyX + (float)Math.Cos(ang) * radX;
                    float py = anchorFeetY - (2f + u * 66f) * k + (float)Math.Sin(ang) * 10f * k;
                    float wCur = (float)Math.Sin(u * 3.14159) * (useM ? 4.4f : 3.0f) * k + 0.4f * k;
                    if (i > 0)
                        PushSeg(prevX, prevY, px, py, prevW, wCur, cr, cg, cb, 0.92f * hoverBlend, SparkGlow.EnergyRibbon, u * 2.0f);
                    prevX = px; prevY = py; prevW = wCur;
                }
            }
        }
    }

    // Live procedural signature centerpieces anchored behind active heroes (each hero completely unique!)
    void EmitCinematicCenterpieces(float k, float mr, float mg, float mb, float sr, float sg, float sb)
    {
        if (activeMotion <= 0.02f) return;
        float am = activeMotion;
        float bx = anchorBodyX, by = anchorBodyY - 2f * k;

        if (kind == PowerKind.Solar)
        {
            // EXCLUSIVE Supernova Anamorphic Cross + 8 crisp piercing Golden God-Rays + blazing Corona Ring!
            float breath = 0.94f + 0.06f * (float)Math.Sin(clock * 6.5);
            PushSeg(bx, by, bx, by, 36f * k * breath, 0.92f, mr, mg, mb, 0.90f * am, SparkGlow.ShockWave, (float)(clock * 0.6));
            int rays = 8;
            for (int i = 0; i < rays; i++)
            {
                float g = (float)(clock * 0.40) + i * 0.7854f;
                float len = ((i & 1) == 0 ? 86f : 56f) * k * breath;
                bool ev = (i & 1) == 0;
                PushSeg(bx, by, bx + (float)Math.Cos(g) * len, by + (float)Math.Sin(g) * len * 0.84f,
                    (ev ? 1.8f : 1.2f) * k, (ev ? 6.2f : 3.8f) * k,
                    ev ? mr : sr, ev ? mg : sg, ev ? mb : sb, (ev ? 0.90f : 0.76f) * am, SparkGlow.GodRay, 0f);
            }
            PushFront(bx, by - 2f * k, bx, by - 2f * k, 74f * k * breath, 0.30f, mr, mg, mb, 0.98f * am, SparkGlow.LensFlare, 0f);
        }
        else if (kind == PowerKind.Crystal)
        {
            // Doctor Strange Rotating Dual-Layer Sacred-Geometry Mandala + 6 Piercing Rainbow-Splitting Prismatic Lasers!
            float breath = 0.96f + 0.04f * (float)Math.Sin(clock * 4.5);
            PushSeg(bx, by, bx, by, 50f * k * breath, 0f, mr, mg, mb, 0.98f * am, SparkGlow.RuneHex, (float)(clock * 0.55));
            PushSeg(bx, by, bx, by, 32f * k * breath, 0f, sr, sg, sb, 0.92f * am, SparkGlow.RuneHex, (float)(-clock * 0.82 + 0.5236));
            for (int i = 0; i < 6; i++)
            {
                float g = (float)(clock * 0.32) + i * 1.0472f + 0.26f;
                float len = ((i & 1) == 0 ? 92f : 64f) * k * breath;
                bool ev = (i & 1) == 0;
                PushSeg(bx, by, bx + (float)Math.Cos(g) * len, by + (float)Math.Sin(g) * len * 0.82f,
                    1.4f * k, 3.2f * k, ev ? mr : sr, ev ? mg : sg, ev ? mb : sb, 0.92f * am, SparkGlow.GodRay, 2.0f);
            }
            // Crisp diagonal diamond star-sparkle at mandala center (NOT a horizontal bar!)
            PushFront(bx, by, bx, by, 14f * k * breath, -1f, sr, sg, sb, 0.95f * am, SparkGlow.Star, (float)(clock * 0.8));
        }
        else if (kind == PowerKind.Sonic)
        {
            // Counter-tilted holographic neon cyber-rings orbiting Pulsechip!
            float pulse = 0.90f + 0.12f * (float)Math.Sin(clock * 11.0);
            PushSeg(bx, by + 2f * k, bx, by + 2f * k, 38f * k * pulse, 0.52f, mr, mg, mb, 0.82f * am, SparkGlow.ShockWave, 0.36f);
            PushSeg(bx, by + 2f * k, bx, by + 2f * k, 29f * k * (1.88f - pulse), 0.52f, sr, sg, sb, 0.78f * am, SparkGlow.ShockWave, -0.36f);
        }
        else if (kind == PowerKind.Water)
        {
            // Wide luminous floor caustic water ripples framing Tideguin's feet!
            for (int r = 0; r < 2; r++)
            {
                float wPhase = (float)((clock * 1.6 + r * 0.5) % 1.0);
                float rad = (18f + wPhase * 42f) * k;
                float fade = (1f - wPhase) * am * 0.88f;
                PushSeg(anchorFeetX - 4f * k, anchorFeetY + 3f * k, anchorFeetX - 4f * k, anchorFeetY + 3f * k,
                    rad, 0.34f, r == 0 ? sr : mr, r == 0 ? sg : mg, r == 0 ? sb : mb, fade, SparkGlow.ShockWave, 0f);
            }
        }
    }

    public List<SparkGpu> CollectSparks(CharacterSpec spec, float k)
    {
        outBuf.Clear();
        coreBuf.Clear();
        frontBuf.Clear();
        int mainHex, secondHex;
        PowerPalette(kind, spec, out mainHex, out secondHex);
        float mr, mg, mb, ma, sr, sg, sb, sa;
        UnpackColor(mainHex, 1f, out mr, out mg, out mb, out ma);
        UnpackColor(secondHex, 1f, out sr, out sg, out sb, out sa);

        // Layer 1 (Back): Hero centerpieces + back bits (Smoke, Ring, ShockWave, RuneHex)
        if (IsCinematicSix(kind))
            EmitCinematicCenterpieces(k, mr, mg, mb, sr, sg, sb);

        for (int i = 0; i < bits.Count; i++)
        {
            Bit b = bits[i];
            if (!IsBackLayer(b.kind)) continue;
            float u = (float)(b.age / Math.Max(0.01, b.life));
            float al = b.ca * Math.Min(1f, (1f - u) * (b.kind == SparkGlow.Smoke ? 1.35f : 2.1f));
            if (al <= 0.01f) continue;
            float rb = b.r2 != 0f ? b.r2 : b.r;
            PushSeg(b.px, b.py, b.px, b.py, b.r, rb, b.cr, b.cg, b.cb, al, b.kind, b.turn);
        }

        // Layer 2 (Mid): Continuous motion ribbons (Lightning bolts OR 6 New Heroes' smooth curved EnergyRibbons!)
        if (kind == PowerKind.Lightning && trail.Count > 2)
        {
            BuildTrailPath(15f * Math.Max(0.4f, k), 0.34);
            if (pathPts.Count > 1)
            {
                float[] highs = { 48f, 32f, 18f, 8f };
                for (int n = 0; n < 4; n++)
                {
                    bool ev = (n & 1) == 0;
                    float cr = ev ? mr : sr, cg = ev ? mg : sg, cb = ev ? mb : sb;
                    float w = n == 1 ? 3.0f : 2.1f;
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
                        if (i > 1 && Math.Abs(strands[(n + 2) & 3][i]) > 0.85f)
                        {
                            PushSeg(p0x, p0y,
                                p0x + strands[n][i + 1] * 18f * k,
                                p0y + strands[(n + 3) & 3][i] * 20f * k,
                                1.2f * k * f, 0.35f * k, cr, cg, cb, al, SparkGlow.Bolt, 0f);
                        }
                    }
                }
            }
        }
        else if (IsCinematicSix(kind))
        {
            EmitCinematicRibbons(k, mr, mg, mb, sr, sg, sb);
        }

        // Layer 3 (Focal): Sweeping SlashArcs, Chromatic SonicArcs, Sunlit Petals, Refractive Prisms, Caustic Droplets, Flames, Flakes, Rocks, Stars
        for (int i = 0; i < bits.Count; i++)
        {
            Bit b = bits[i];
            if (IsBackLayer(b.kind) || IsFrontBit(b.kind)) continue;
            float u = (float)(b.age / Math.Max(0.01, b.life));
            float al = b.ca * Math.Min(1f, (1f - u) * 2.25f);
            if (al <= 0.01f) continue;
            float rb = b.r2 != 0f ? b.r2 : b.r;
            PushSeg(b.px, b.py, b.px, b.py, b.r, rb, b.cr, b.cg, b.cb, al, b.kind, b.turn);
        }

        // Layer 4 (Front): Crackling arcs, volumetric GodRays, prismatic lasers, anamorphic LensFlares & white plasma cores
        for (int i = 0; i < arcs.Count; i++)
        {
            Arc a = arcs[i];
            float f = Math.Max(0f, 1f - (float)(a.age / Math.Max(0.01, a.life)));
            float al = Math.Min(1f, f * 1.85f) * a.ca;
            int segs = a.pts.Length - 1;
            for (int j = 0; j < segs; j++)
            {
                float u0 = (float)j / segs;
                float u1 = (float)(j + 1) / segs;
                float r0 = a.w + (a.wEnd - a.w) * u0;
                float r1 = a.w + (a.wEnd - a.w) * u1;
                PushSeg(a.pts[j].X, a.pts[j].Y, a.pts[j + 1].X, a.pts[j + 1].Y, r0, r1, a.cr, a.cg, a.cb, al, a.kind, a.phase);
            }
        }

        for (int i = 0; i < bits.Count; i++)
        {
            Bit b = bits[i];
            if (!IsFrontBit(b.kind)) continue;
            float u = (float)(b.age / Math.Max(0.01, b.life));
            float al = b.ca * Math.Min(1f, (1f - u) * 2.15f);
            if (al <= 0.01f) continue;
            float rb = b.r2 != 0f ? b.r2 : 0.30f;
            PushSeg(b.px, b.py, b.px, b.py, b.r, rb, b.cr, b.cg, b.cb, al, b.kind, b.turn);
        }

        for (int i = 0; i < frontBuf.Count; i++) outBuf.Add(frontBuf[i]);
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
                created = true;
                return shared;
            }
        }
    }

    static volatile bool created;
    static int preparing;

    // Opening the device and compiling the shaders takes most of a second, which on the render thread freezes the pet.
    // True once it can draw; until then the work goes on in the background and the pet moves without its sparks.
    public static bool Prepare()
    {
        if (created) return true;
        if (Interlocked.Exchange(ref preparing, 1) == 0)
            ThreadPool.QueueUserWorkItem(delegate { var renderer = Shared; });
        return false;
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
    int k = int(q.shape.z + 0.5);
    bool isSeg = (k == 0 || k == 7 || k == 15 || k == 17);
    float r = isSeg ? max(q.shape.x, q.shape.y) : q.shape.x;
    float pad = (k == 0 || k == 7) ? r * 4.4 + 4.0
              : (k == 15 || k == 17) ? r * 3.8 + 6.0
              : r * 1.95 + 4.0;
    float2 c = float2((v & 1) != 0 ? 1.0 : -1.0, (v & 2) != 0 ? 1.0 : -1.0);
    float2 p = (c.x > 0.0 ? b : a) + d * (c.x * pad) + float2(-d.y, d.x) * (c.y * pad);
    VOut o;
    float ndcX = ((p.x - view.x) / view.z) * 2.0 - 1.0;
    float ndcY = 1.0 - ((p.y - view.y) / view.w) * 2.0;
    o.pos = float4(ndcX, ndcY, 0.0, 1.0);
    o.p = p; o.color = q.color; o.ab = q.ab; o.shape = q.shape;
    return o;
}
float ndot2(float2 a, float2 b) { return a.x * b.x - a.y * b.y; }
float sdEqTri(float2 p, float r) {
    float k = 1.7320508;
    p.x = abs(p.x) - r;
    p.y = p.y + r / k;
    if (p.x + k * p.y > 0.0) p = float2(p.x - k * p.y, -k * p.x - p.y) * 0.5;
    p.x -= clamp(p.x, -2.0 * r, 0.0);
    return -length(p) * sign(p.y);
}
// Rich jewel-toned deep-chroma optical glow hue: vibrant & luminous on dark, crisp colorful contrast cushion on white!
float3 deepChroma(float3 col) {
    float mx = max(col.r, max(col.g, col.b));
    float mn = min(col.r, min(col.g, col.b));
    float3 sat = (mx - mn > 0.04) ? saturate((col - mn * 0.80) / max(mx - mn * 0.80, 0.12)) : col;
    return saturate(pow(max(sat, 0.002), 1.32) * 0.52 + float3(0.012, 0.015, 0.036));
}
// Classic crisp 3-tier comic compositor (preserved for Bolt, Flame, Flake, Rock, Smoke, Ring, classic Crescent/Star)
float4 compose3Tier(float d, float e, float r, float2 q, float3 col, float3 interiorRgb, float3 darkRim, float A, float rimScale, float rimOp, float auraStr, float auraDecay) {
    float rimW = clamp((1.55 * rimScale) / max(r, 1.0), 0.045 * rimScale, 0.23 * rimScale);
    float inA = saturate(0.5 - d / e);
    float rimA = saturate(0.5 - (d - rimW) / e) * rimOp;
    float dOut = max(0.0, d - rimW * 0.35);
    float quadGuard = 1.0 - smoothstep(1.38, 1.85, length(q));
    float auraFade = (1.0 - smoothstep(rimW + 0.10, rimW + 0.48, max(0.0, d))) * quadGuard;
    float auraA = auraStr * exp(-dOut * dOut * auraDecay) * auraFade;
    float3 auraCol = saturate(col * 1.16);
    float3 rgb12 = darkRim * rimA + (auraCol * auraA) * (1.0 - rimA);
    float  a12   = rimA + auraA * (1.0 - rimA);
    float3 rgbF  = saturate(interiorRgb) * inA + rgb12 * (1.0 - inA);
    float  aF    = inA + a12 * (1.0 - inA);
    float  aIn   = saturate(A);
    float  fa    = saturate(aF * aIn);
    float3 pm    = clamp(rgbF * aIn, 0.0, fa);
    return float4(pm, fa);
}
// Crisp Cinema HDR bloom compositor: tight luminous optical halo -> vivid energy body -> white-hot core (ZERO blurry smudge, ZERO cartoon black ink!)
float4 composeCinematic(float d, float e, float2 q, float3 col, float3 bodyRgb, float hotK, float A, float haloW, float haloStr, float bodyOp) {
    float inA = saturate(0.5 - d / e) * bodyOp;
    float dPos = max(0.0, d);
    float quadGuard = 1.0 - smoothstep(1.32, 1.84, length(q));
    float tightGlow = exp(-pow(dPos / max(haloW * 0.32, 0.025), 2.0));
    float wideGlow  = exp(-pow(dPos / max(haloW, 0.08), 2.0));
    float haloA = saturate((tightGlow * 0.78 + wideGlow * 0.26) * haloStr) * quadGuard;
    float3 deepCol = deepChroma(col);
    float3 glowCol = lerp(deepCol, saturate(col * 1.04), tightGlow * 0.56);
    float3 innerCol = lerp(saturate(bodyRgb), float3(1.0, 0.99, 0.97), saturate(hotK));
    float3 rgbF = innerCol * inA + (glowCol * haloA) * (1.0 - inA);
    float  aF   = inA + haloA * (1.0 - inA);
    float  aIn  = saturate(A);
    float  fa   = saturate(aF * aIn);
    return float4(clamp(rgbF * aIn, 0.0, fa), fa);
}
// Pure volumetric optical light compositor (Anamorphic Lens Flares, God-Rays, EnergyRibbons, ShockWaves)
float4 composeVolumetricLight(float coreI, float midI, float haloI, float3 col, float A) {
    float3 deepCol = deepChroma(col);
    float hA = saturate(haloI);
    float mA = saturate(midI);
    float cA = saturate(coreI);
    float3 rgb = deepCol * hA;
    float  a   = hA;
    float3 midCol = saturate(col * 1.20);
    rgb = midCol * mA + rgb * (1.0 - mA);
    a   = mA + a * (1.0 - mA);
    float3 hotCol = lerp(saturate(col * 1.12 + 0.38), float3(1.0, 0.99, 0.96), 0.86);
    rgb = hotCol * cA + rgb * (1.0 - cA);
    a   = cA + a * (1.0 - cA);
    float aIn = saturate(A);
    float fa  = saturate(a * aIn);
    return float4(clamp(rgb * aIn, 0.0, fa), fa);
}
float4 ps(VOut inp) : SV_Target {
    float2 a = inp.ab.xy, b = inp.ab.zw, p = inp.p;
    float aa = max(0.5, length(fwidth(p)) * 0.7);
    float r = max(inp.shape.x, 0.01);
    float A = saturate(inp.color.a);
    float3 col = saturate(inp.color.rgb);
    float3 defaultRim = col * 0.20 + float3(0.025, 0.02, 0.06);
    int kind = int(inp.shape.z + 0.5);

    if (kind == 0) {
        float2 ba = b - a;
        float t = clamp(dot(p - a, ba) / max(dot(ba, ba), 1e-4), 0.0, 1.0);
        float w = lerp(inp.shape.x, inp.shape.y, t);
        float d = length(p - a - ba * t);
        float coreW = w * 1.18 + 0.35;
        float rimW = clamp(w * 0.60 + 1.15, 1.25, 2.5);
        float inA = saturate(0.5 - (d - coreW) / aa);
        float rimA = saturate(0.5 - (d - (coreW + rimW)) / aa) * 0.92;
        float fadeEdge = 1.0 - smoothstep(w * 2.3 + 1.5, w * 4.1 + 3.0, d);
        float auraA = 0.44 * exp(-d * d / (w * w * 5.2 + 2.4)) * fadeEdge * step(0.05, w);
        float3 innerCol = lerp(saturate(col * 1.16), float3(1.0, 0.99, 0.95), 1.0 - smoothstep(0.0, w * 0.72 + 0.3, d));
        float3 darkRim = col * 0.18 + float3(0.02, 0.02, 0.08);
        float3 auraCol = saturate(col * 1.15);
        float3 rgb12 = darkRim * rimA + (auraCol * auraA) * (1.0 - rimA);
        float  a12   = rimA + auraA * (1.0 - rimA);
        float3 rgbF  = innerCol * inA + rgb12 * (1.0 - inA);
        float  aF    = inA + a12 * (1.0 - inA);
        float  fa    = saturate(aF * A);
        return float4(clamp(rgbF * A, 0.0, fa), fa);
    }
    if (kind == 7) {
        float2 ba = b - a;
        float t = clamp(dot(p - a, ba) / max(dot(ba, ba), 1e-4), 0.0, 1.0);
        float al = saturate(clamp(0.5 - (length(p - a - ba * t) - lerp(inp.shape.x, inp.shape.y, t) * 0.52) / aa, 0.0, 1.0) * A);
        return float4(al, al, al, al);
    }
    if (kind == 15) {
        // EnergyRibbon: razor-silky glowing motion ribbon / hydro-jet / synthwave laser trail
        float2 ba = b - a;
        float baDot = max(dot(ba, ba), 1e-4);
        float uLine = dot(p - a, ba) / baDot;
        float t = clamp(uLine, 0.0, 1.0);
        float w = max(lerp(inp.shape.x, inp.shape.y, t), 0.25);
        float d = length(p - a - ba * t);
        float jointSoft = 0.62 + 0.38 * smoothstep(-0.28, 0.14, uLine);
        float edgeGuard = 1.0 - smoothstep(w * 2.1 + 2.0, w * 3.4 + 5.0, d);
        float shim = 0.90 + 0.10 * sin((t + inp.shape.w) * 6.28318);
        float haloI = exp(-pow(d / (w * 1.68 + 1.3), 2.0)) * 0.50 * jointSoft * edgeGuard;
        float midI  = (saturate(0.5 - (d - w * 1.06) / (aa * 1.15)) * 0.92 + exp(-pow(d / (w * 1.25 + 0.5), 2.0)) * 0.34) * shim * edgeGuard;
        float coreI = saturate(0.5 - (d - w * 0.44) / (aa * 1.05)) * 0.96 * shim;
        return composeVolumetricLight(coreI, midI, haloI, col, A);
    }
    if (kind == 17) {
        // GodRay: sharp volumetric golden sunbeam / speed-lance / rainbow-splitting prismatic laser (turn > 1.5)
        float2 ba = b - a;
        float baLen = max(length(ba), 1e-4);
        float2 dir = ba / baLen;
        float2 nrm = float2(-dir.y, dir.x);
        float tRaw = dot(p - a, dir) / baLen;
        float t = clamp(tRaw, 0.0, 1.0);
        float sPerp = dot(p - a, nrm);
        float dPerp = abs(sPerp);
        float dEnd = max(0.0, max(-tRaw, tRaw - 1.0)) * baLen;
        float dEff = length(float2(dPerp, dEnd));
        float w = max(lerp(inp.shape.x, inp.shape.y, t), 0.32);
        float along = smoothstep(-0.02, 0.10, tRaw) * pow(saturate(1.0 - tRaw), 1.18);
        float edgeGuard = 1.0 - smoothstep(w * 1.9 + 2.0, w * 3.4 + 5.0, dEff);
        float coreI = exp(-pow(dEff / max(w * 0.40, 0.44), 2.0)) * along * 0.98;
        float midI  = exp(-pow(dEff / max(w * 0.95, 0.85), 2.0)) * along * 0.90;
        float haloI = exp(-pow(dEff / max(w * 1.65 + 1.2, 1.7), 2.0)) * along * 0.48 * edgeGuard;
        float3 rayCol = col;
        if (inp.shape.w > 1.5) {
            float uDisp = clamp(sPerp / max(w * 1.08, 0.9), -1.0, 1.0);
            float3 cCyan = float3(0.05, 0.96, 1.00);
            float3 cOrch = float3(0.95, 0.24, 1.00);
            float3 cGold = float3(1.00, 0.88, 0.34);
            rayCol = (uDisp < 0.0) ? lerp(col, cCyan, -uDisp) : lerp(col, lerp(cOrch, cGold, saturate(uDisp * 1.45 - 0.45)), uDisp);
        }
        return composeVolumetricLight(coreI, midI, haloI, rayCol, A);
    }

    float2 q = float2(p.x - a.x, a.y - p.y) / r;
    float e = max(aa / r, 0.008);
    float cs = cos(inp.shape.w), sn = sin(inp.shape.w);
    float2 g = float2(q.x * cs + q.y * sn, -q.x * sn + q.y * cs);

    if (kind == 1) {
        float sway = sin(q.y * 3.2 + inp.shape.w) * 0.10 * saturate(q.y + 0.4);
        float2 fq = float2((q.x + sway) * (1.0 + max(0.0, q.y + 0.12) * 0.72), (q.y - 0.04) * (q.y > 0.0 ? 0.74 : 1.08));
        float d = length(fq) - 0.76;
        float coreK = 1.0 - smoothstep(0.06, 0.58, length(float2(q.x * 1.15, q.y + 0.22)));
        float3 interior = lerp(saturate(col * 1.14), float3(1.0, 0.97, 0.74), coreK);
        float3 flameRim = col * 0.20 + float3(0.07, 0.015, 0.015);
        return compose3Tier(d, e * 1.15, r, q, col, interior, flameRim, A, 0.95, 0.90, 0.34, 5.2);
    }
    if (kind == 2) {
        float an = (dot(g, g) > 1e-6) ? atan2(g.y, g.x) : 0.0;
        float s6 = 1.04719755;
        an = abs(frac(an / s6 + 0.5) - 0.5) * s6;
        float2 h = length(g) * float2(cos(an), sin(an));
        float d = max(h.y - 0.095, h.x - 0.92);
        float2 n1 = h - float2(0.54, 0.0);
        d = min(d, max(abs(n1.y - n1.x) - 0.085, max(n1.x - 0.26, -n1.x)));
        d = min(d, length(g) - 0.23);
        float hubCore = 1.0 - smoothstep(0.08, 0.28, length(g));
        float armCore = smoothstep(0.02, -0.06, d) * 0.60;
        float3 interior = lerp(saturate(col * 1.15), float3(1.0, 1.0, 1.0), max(hubCore * 0.92, armCore));
        float3 iceRim = float3(0.06, 0.16, 0.34);
        return compose3Tier(d, e, r, q, col, interior, iceRim, A, 1.0, 0.95, 0.30, 6.0);
    }
    if (kind == 3) {
        float2 h = abs(g);
        float d = (sqrt(h.x) + sqrt(h.y) - 0.96) * 0.62;
        float coreK = 1.0 - smoothstep(-0.34, -0.04, d);
        if (inp.shape.y < 0.0) {
            return composeCinematic(d, e * 1.12, q, col, saturate(col * 1.18), coreK * 0.96, A, 0.36, 0.72, 0.98);
        }
        float3 interior = lerp(saturate(col * 1.16), float3(1.0, 0.99, 0.94), coreK);
        return compose3Tier(d, e * 1.1, r, q, col, interior, defaultRim, A, 1.0, 0.94, 0.34, 6.2);
    }
    if (kind == 4) {
        float2 h = float2(q.x, q.y / 0.52);
        float ringErr = abs(length(h) - 0.80);
        float d = (ringErr - 0.085) * 0.68;
        float ridge = 1.0 - smoothstep(0.0, 0.048, ringErr);
        float3 interior = lerp(saturate(col * 1.14), float3(1.0, 0.99, 0.96), ridge * 0.72);
        return compose3Tier(d, e * 1.15, r, q, col, interior, defaultRim, A * 0.94, 0.95, 0.92, 0.26, 6.5);
    }
    if (kind == 5) {
        float d1 = length(g - float2(0.24, 0.08)) - 0.56;
        float d2 = length(g + float2(0.28, -0.06)) - 0.48;
        float d3 = length(g + float2(0.02, 0.24)) - 0.50;
        float d = min(d1, min(d2, d3));
        float3 hiCol = lerp(saturate(col * 1.24), float3(0.96, 0.95, 1.0), 0.30);
        float3 loCol = saturate(col * 0.62 + float3(0.03, 0.02, 0.06));
        float3 interior = lerp(loCol, hiCol, smoothstep(-0.42, 0.48, q.y + 0.10 * q.x));
        return compose3Tier(d, e * 1.45, r, q, col, interior, defaultRim, A, 0.85, 0.76, 0.20, 4.8);
    }
    if (kind == 6) {
        float d = max(max(abs(g.x), abs(g.y)), (abs(g.x) + abs(g.y)) * 0.72) - 0.76;
        float topLit = smoothstep(-0.12, 0.35, q.y - q.x * 0.35);
        float edgeBevel = smoothstep(-0.22, -0.04, d);
        float3 baseCol = lerp(col * 0.66, saturate(col * 1.22 + float3(0.10, 0.07, 0.02)), topLit);
        float3 interior = lerp(baseCol, lerp(baseCol, float3(0.98, 0.90, 0.72), 0.36), edgeBevel * step(0.0, q.y));
        float3 earthRim = float3(0.14, 0.09, 0.06);
        return compose3Tier(d, e, r, q, col, interior, earthRim, A, 1.05, 0.96, 0.14, 7.5);
    }
    if (kind == 8) {
        float dOut = length(g) - 0.88;
        float dIn = length(g - float2(0.32, 0.0)) - 0.84;
        float d = max(dOut, -dIn);
        float leadEdge = saturate(1.0 - abs(dOut + 0.06) / 0.14);
        float3 interior = lerp(saturate(col * 1.16), float3(1.0, 1.0, 0.98), leadEdge * 0.80);
        return compose3Tier(d, e, r, q, col, interior, defaultRim, A, 0.95, 0.94, 0.32, 6.0);
    }
    if (kind == 9) {
        // Crisp Caustic Hydro-Gem / Sparkling Sea-Spray Droplet (tight jewel glow, zero black ink!)
        float2 dq = float2(g.x * (1.0 + max(0.0, g.y + 0.10) * 0.68), (g.y - 0.04) * (g.y > 0.0 ? 0.76 : 1.08));
        float d = length(dq) - 0.72;
        float3 aquaBody = lerp(saturate(col * 1.20), deepChroma(col) * 1.25 + float3(0.02, 0.12, 0.34), smoothstep(-0.30, 0.52, g.y));
        float bounce = 1.0 - smoothstep(0.06, 0.42, length(g - float2(0.12, -0.34)));
        float spec = 1.0 - smoothstep(0.04, 0.22, length(float2((g.x + 0.22) * 1.25, g.y - 0.12)));
        float3 body = lerp(aquaBody, float3(0.72, 0.98, 1.0), bounce * 0.64);
        return composeCinematic(d, e * 1.0, q, col, body, spec * 0.96, A, 0.34, 0.68, 0.98);
    }
    if (kind == 10) {
        // Sunlit Anime Sakura Petal w/ crisp cleft notch & golden backlit glow (zero cartoon black border!)
        float2 pg = float2(g.x, g.y * (1.0 + max(0.0, -g.x) * 0.46));
        float2 vp = abs(pg.yx);
        float vb = 0.88;
        float dVes = ((vp.y - vb) * 0.58 > vp.x * vb) ? length(vp - float2(0.0, vb)) : (length(vp - float2(-0.58, 0.0)) - 1.06);
        float dNotch = length(g - float2(0.92, 0.0)) - 0.22;
        float d = max(dVes, -dNotch);
        float tipGrad = smoothstep(-0.45, 0.78, g.x);
        float vein = (1.0 - smoothstep(0.014, 0.068, abs(g.y))) * step(abs(g.x), 0.66);
        float3 baseCol = lerp(deepChroma(col) * 1.18 + col * 0.48, saturate(col * 1.20 + float3(0.14, 0.08, 0.10)), tipGrad);
        float hotK = max(vein * 0.68, smoothstep(0.36, 0.86, g.x) * 0.44);
        return composeCinematic(d, e * 1.02, q, col, baseCol, hotK, A, 0.30, 0.62, 0.98);
    }
    if (kind == 11) {
        // Refractive Glass-Crystal Facet Shard with sharp iridescent dispersion & specular glint!
        float2 rp = abs(g);
        float2 rb = float2(0.46, 0.92);
        float rh = clamp(ndot2(rb - 2.0 * rp, rb) / dot(rb, rb), -1.0, 1.0);
        float d = length(rp - 0.5 * rb * float2(1.0 - rh, 1.0 + rh)) * sign(rp.x * rb.y + rp.y * rb.x - rb.x * rb.y);
        float3 irid = saturate(float3(col.b * 0.8 + 0.2, col.g * 0.9 + 0.15, col.r * 0.8 + 0.25));
        float3 fTL = lerp(saturate(col * 1.15), float3(1.0, 1.0, 1.0), 0.74);
        float3 fTR = lerp(saturate(col * 1.15), irid, 0.44);
        float3 fBL = saturate(col * 1.14);
        float3 fBR = deepChroma(col) * 1.25;
        float3 facet = (g.y >= 0.0) ? ((g.x <= 0.0) ? fTL : fTR) : ((g.x <= 0.0) ? fBL : fBR);
        float ridge = max(1.0 - smoothstep(0.0, 0.052, abs(g.x)), 1.0 - smoothstep(0.0, 0.052, abs(g.y)));
        float crownGlint = 1.0 - smoothstep(0.04, 0.26, length(g - float2(-0.10, 0.34)));
        return composeCinematic(d, e * 0.98, q, col, facet, max(ridge * 0.68, crownGlint * 0.90), A, 0.34, 0.70, 0.98);
    }
    if (kind == 12) {
        // Crisp Spider-Verse / Cyberpunk Chromatic-Split Neon Shockwave Arc (tight clean neon glow, zero muddy cloud!)
        float rad = length(g);
        float ang = (dot(g, g) > 1e-6) ? atan2(g.y, g.x) : 0.0;
        float halfSpan = 1.14;
        float uAng = clamp(abs(ang) / halfSpan, 0.0, 1.0);
        float taper = pow(saturate(1.0 - uAng * uAng), 0.90);
        float ripple = sin(ang * 10.0) * 0.020 * taper;
        float dAng1 = max(0.0, abs(ang) - halfSpan) * max(rad, 0.35);
        float r1 = 0.85 + ripple, w1 = 0.068 * taper + 0.005;
        float d1r = abs(rad - r1) - w1;
        float d1 = (dAng1 > 0.0) ? length(float2(max(d1r, 0.0), dAng1)) : d1r;
        float r2 = 0.67 - ripple * 0.7, w2 = 0.054 * taper + 0.004;
        float d2r = abs(rad - r2) - w2;
        float d2 = (dAng1 > 0.0) ? length(float2(max(d2r, 0.0), dAng1)) : d2r;
        float u3 = clamp(abs(ang) / 0.86, 0.0, 1.0);
        float t3 = pow(saturate(1.0 - u3 * u3), 0.92);
        float dAng3 = max(0.0, abs(ang) - 0.86) * max(rad, 0.30);
        float d3r = abs(rad - 0.46) - (0.036 * t3 + 0.003);
        float d3 = (dAng3 > 0.0) ? length(float2(max(d3r, 0.0), dAng3)) : d3r;
        float3 compCol = (col.r > col.b) ? float3(0.0, 0.95, 1.0) : float3(1.0, 0.14, 0.58);
        float quadGuard = 1.0 - smoothstep(1.32, 1.84, length(q));
        float a1 = saturate(0.5 - d1 / (e * 1.02));
        float a2 = saturate(0.5 - d2 / (e * 1.02));
        float a3 = saturate(0.5 - d3 / (e * 1.02)) * 0.88;
        float h1 = exp(-pow(max(0.0, d1) / 0.13, 2.0)) * 0.64 * quadGuard;
        float h2 = exp(-pow(max(0.0, d2) / 0.12, 2.0)) * 0.56 * quadGuard;
        float h3 = exp(-pow(max(0.0, d3) / 0.10, 2.0)) * 0.42 * quadGuard;
        float3 glow1 = lerp(deepChroma(col), saturate(col * 1.05), exp(-max(0.0, d1) * 14.0) * 0.60);
        float3 glow2 = lerp(deepChroma(compCol), saturate(compCol * 1.05), exp(-max(0.0, d2) * 14.0) * 0.60);
        float3 rgb = glow2 * h2;
        float  aF  = h2;
        float  h13 = saturate(h1 + h3 * 0.7);
        rgb = glow1 * h13 + rgb * (1.0 - h13);
        aF  = h13 + aF * (1.0 - h13);
        float3 c2 = lerp(saturate(compCol * 1.20), float3(1.0, 1.0, 1.0), smoothstep(0.0, -0.036, d2) * 0.84);
        rgb = c2 * a2 + rgb * (1.0 - a2);
        aF  = a2 + aF * (1.0 - a2);
        float3 c3 = lerp(saturate(col * 1.16), float3(1.0, 0.99, 1.0), smoothstep(0.0, -0.026, d3) * 0.72);
        rgb = c3 * a3 + rgb * (1.0 - a3);
        aF  = a3 + aF * (1.0 - a3);
        float3 c1 = lerp(saturate(col * 1.22), float3(1.0, 1.0, 1.0), smoothstep(0.0, -0.044, d1) * 0.94);
        rgb = c1 * a1 + rgb * (1.0 - a1);
        aF  = a1 + aF * (1.0 - a1);
        float fa = saturate(aF * A);
        return float4(clamp(rgb * A, 0.0, fa), fa);
    }
    if (kind == 13) {
        // Razor-Crisp Doctor Strange / Arcane Sacred-Geometry Mandala Sigil!
        float rad = length(g);
        float ang = (dot(g, g) > 1e-6) ? atan2(g.y, g.x) : 0.0;
        float dOuter = abs(rad - 0.86) - 0.028;
        float dInner = abs(rad - 0.44) - 0.022;
        float dStar  = min(abs(sdEqTri(g, 0.728)), abs(sdEqTri(-g, 0.728))) - 0.024;
        float s6 = 1.04719755;
        float a6 = abs(frac((ang - 0.5235988) / s6 + 0.5) - 0.5) * s6;
        float2 p6 = rad * float2(cos(a6), sin(a6));
        float dNode = length(p6 - float2(0.84, 0.0)) - 0.064;
        float s12 = 0.5235988;
        float a12 = abs(frac(ang / s12 + 0.5) - 0.5) * s12;
        float2 p12 = rad * float2(cos(a12), sin(a12));
        float dTick = max(abs(p12.y) - 0.015, max(p12.x - 0.85, 0.74 - p12.x));
        float d = min(min(dOuter, dInner), min(min(dStar, dNode), dTick));
        float3 accent = lerp(col, float3(0.28, 0.96, 1.0), 0.38);
        float3 body = (dStar < dOuter || dNode < dOuter) ? saturate(accent * 1.20) : saturate(col * 1.18);
        float hotK = max(smoothstep(0.01, -0.038, dNode) * 0.96, smoothstep(0.0, -0.020, d) * 0.80);
        float4 res = composeCinematic(d, e * 0.92, q, col, body, hotK, A, 0.19, 0.72, 0.98);
        float diskA = exp(-pow(rad / 0.80, 2.0)) * 0.09 * A;
        float3 diskCol = deepChroma(col) * 1.10;
        float3 outRgb = res.rgb + (diskCol * diskA) * (1.0 - res.a);
        float  outA   = saturate(res.a + diskA * (1.0 - res.a));
        return float4(clamp(outRgb, 0.0, outA), outA);
    }
    if (kind == 14) {
        // SlashArc: Razor-Sharp Tapered Anime Energy Slash / Aero-Scythe / Crashing Wave Crest (tight optical glow, ZERO pool-noodle fog!)
        float rad = length(g);
        float ang = (dot(g, g) > 1e-6) ? atan2(g.y, g.x) : 0.0;
        float halfSpan = (inp.shape.y > 0.35 && inp.shape.y < 3.0) ? inp.shape.y : 1.20;
        float u = ang / halfSpan;
        float tLead  = pow(saturate(1.0 - (u - 0.25) / 0.75), 1.35);
        float tTrail = pow(saturate((u + 1.0) / 1.25), 1.55);
        float taper = (u > 0.25) ? tLead : tTrail;
        float rCenter = 0.82 - 0.12 * saturate(-u);
        float halfW = 0.078 * taper + 0.003;
        float dRad = abs(rad - rCenter) - halfW;
        float dAng = max(0.0, abs(ang) - halfSpan) * max(rad, 0.35);
        float dMain = (dAng > 0.0) ? length(float2(max(dRad, 0.0), dAng)) : dRad;
        float rWake = rCenter - halfW * 1.85 - 0.028;
        float dWakeR = abs(rad - rWake) - (0.018 * taper + 0.002);
        float dWake = (dAng > 0.0) ? length(float2(max(dWakeR, 0.0), dAng)) : dWakeR;
        float d = min(dMain, dWake);
        float edgeHot = exp(-pow((rad - (rCenter + halfW * 0.45)) / max(0.022, halfW * 0.42), 2.0)) * taper;
        float streak = 0.5 + 0.5 * sin((rad - rCenter) * 48.0 - u * 11.0);
        float3 body = lerp(saturate(col * 1.14), saturate(col * 1.28 + 0.18), streak * 0.46);
        return composeCinematic(d, e * 0.96, q, col, body, saturate(edgeHot * 0.96 + streak * 0.22 * taper), A, 0.18, 0.68, 0.98);
    }
    if (kind == 16) {
        // LensFlare: Crisp Cinematic Anamorphic Horizontal Sunburst Cross + Lens Ring (Solalion signature!)
        float rad = length(g);
        float coreSc = (inp.shape.y > 0.08 && inp.shape.y < 1.2) ? inp.shape.y : 0.30;
        float qGuard = (1.0 - smoothstep(1.22, 1.82, abs(g.x))) * (1.0 - smoothstep(1.22, 1.82, abs(g.y)));
        float hCore = exp(-abs(g.y) / (0.032 * coreSc + 0.006)) * exp(-abs(g.x) * 1.32);
        float hHalo = exp(-abs(g.y) / (0.105 * coreSc + 0.018)) * exp(-abs(g.x) * 1.05);
        float vRay  = exp(-abs(g.x) / (0.042 * coreSc + 0.008)) * exp(-abs(g.y) * 2.9);
        float d1 = abs(g.x - g.y) * 0.7071, d2 = abs(g.x + g.y) * 0.7071;
        float diag = (exp(-d1 / (0.036 * coreSc + 0.007)) + exp(-d2 / (0.036 * coreSc + 0.007))) * exp(-rad * 3.3) * 0.74;
        float sunCore = exp(-pow(rad / (0.20 * coreSc + 0.032), 2.0));
        float sunMid  = exp(-pow(rad / (0.48 * coreSc + 0.068), 2.0));
        float lensRing = exp(-pow((rad - (0.68 * coreSc + 0.16)) / 0.034, 2.0)) * 0.36;
        float coreI = saturate(sunCore * 1.15 + hCore * 0.94 + vRay * 0.68 + diag * 0.58) * qGuard;
        float midI  = saturate(sunMid * 0.90 + hCore * 0.76 + hHalo * 0.48 + vRay * 0.54 + diag * 0.48 + lensRing) * qGuard;
        float haloI = saturate(exp(-pow(rad / (0.82 * coreSc + 0.18), 2.0)) * 0.54 + hHalo * 0.54 + lensRing * 0.65) * qGuard;
        return composeVolumetricLight(coreI, midI, haloI, col, A);
    }
    // kind == 18: ShockWave (Crisp Volumetric 3D-Tilted Mach Cone / Floor Caustic Water Ripple / Corona / Cyber Ring)
    float asp = (inp.shape.y > 0.15 && inp.shape.y <= 1.05) ? inp.shape.y : 1.0;
    float2 hs = float2(g.x, g.y / asp);
    float radS = length(hs);
    float angS = (dot(hs, hs) > 1e-6) ? atan2(hs.y, hs.x) : 0.0;
    float shimS = 0.86 + 0.14 * sin(angS * 6.0 + inp.shape.w * 5.0);
    float qGuardS = 1.0 - smoothstep(1.30, 1.84, length(q));
    float wake = step(radS, 0.84) * exp(-(0.82 - radS) * 7.5) * smoothstep(0.36, 0.64, radS) * 0.50 * shimS;
    float crestCore = exp(-pow((radS - 0.82) / 0.025, 2.0)) * shimS;
    float crestMid  = exp(-pow((radS - 0.82) / 0.056, 2.0)) * shimS;
    float outerHalo = exp(-pow(max(0.0, radS - 0.82) / 0.12, 2.0)) * step(0.80, radS) * 0.52 + wake * 0.68;
    return composeVolumetricLight(crestCore * 0.96 * qGuardS, saturate(crestMid * 0.92 + wake * 0.54) * qGuardS, saturate(outerHalo + crestMid * 0.50) * qGuardS, col, A);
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
        int[] reqLevels = { 0xB100, 0xB000, 0xA100, 0xA000 };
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
        fnIASetTopology(ctx, 5);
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

    static Color ToDeepGlowColor(SparkGpu s, float alphaMul)
    {
        int a = Math.Max(0, Math.Min(255, (int)Math.Round(s.a * alphaMul * 255f)));
        float mx = Math.Max(s.r, Math.Max(s.g, s.b));
        float mn = Math.Min(s.r, Math.Min(s.g, s.b));
        float denom = Math.Max(mx - mn * 0.80f, 0.12f);
        float sr = (mx - mn > 0.04f) ? Math.Max(0f, Math.Min(1f, (s.r - mn * 0.80f) / denom)) : s.r;
        float sg = (mx - mn > 0.04f) ? Math.Max(0f, Math.Min(1f, (s.g - mn * 0.80f) / denom)) : s.g;
        float sb = (mx - mn > 0.04f) ? Math.Max(0f, Math.Min(1f, (s.b - mn * 0.80f) / denom)) : s.b;
        int r = Math.Max(0, Math.Min(255, (int)Math.Round((Math.Pow(Math.Max(sr, 0.002f), 1.32) * 0.52 + 0.012) * 255.0)));
        int g = Math.Max(0, Math.Min(255, (int)Math.Round((Math.Pow(Math.Max(sg, 0.002f), 1.32) * 0.52 + 0.015) * 255.0)));
        int b = Math.Max(0, Math.Min(255, (int)Math.Round((Math.Pow(Math.Max(sb, 0.002f), 1.32) * 0.52 + 0.036) * 255.0)));
        return Color.FromArgb(a, r, g, b);
    }

    static Color ToDarkRimColor(SparkGpu s, float alphaMul)
    {
        int a = Math.Max(0, Math.Min(255, (int)Math.Round(s.a * alphaMul * 255f)));
        int r = Math.Max(0, Math.Min(255, (int)Math.Round((s.r * 0.20f + 0.025f) * 255f)));
        int g = Math.Max(0, Math.Min(255, (int)Math.Round((s.g * 0.20f + 0.020f) * 255f)));
        int b = Math.Max(0, Math.Min(255, (int)Math.Round((s.b * 0.20f + 0.060f) * 255f)));
        return Color.FromArgb(a, r, g, b);
    }

    static Color ToHotCoreColor(SparkGpu s, float whiteMix, float alphaMul)
    {
        int a = Math.Max(0, Math.Min(255, (int)Math.Round(s.a * alphaMul * 255f)));
        int r = Math.Max(0, Math.Min(255, (int)Math.Round((s.r + (1f - s.r) * whiteMix) * 255f)));
        int g = Math.Max(0, Math.Min(255, (int)Math.Round((s.g + (0.99f - s.g) * whiteMix) * 255f)));
        int b = Math.Max(0, Math.Min(255, (int)Math.Round((s.b + (0.95f - s.b) * whiteMix) * 255f)));
        return Color.FromArgb(a, r, g, b);
    }

    internal static void RenderGdiFallback(List<SparkGpu> sparks, float ox, float oy, Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 0; i < sparks.Count; i++)
        {
            SparkGpu s = sparks[i];
            int k = (int)(s.kind + 0.5f);
            float ax = s.ax - ox, ay = s.ay - oy, bx = s.bx - ox, by = s.by - oy;
            float r = Math.Max(1.2f, s.ra);
            float rimW = Math.Max(1.3f, Math.Min(2.4f, r * 0.16f + 1.1f));

            if (k == 0) // Bolt
            {
                using (var aura = new Pen(ToColor(s, 0.34f), r * 3.8f + 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(aura, ax, ay, bx, by);
                using (var rim = new Pen(ToDarkRimColor(s, 0.92f), r * 2.6f + 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(rim, ax, ay, bx, by);
                using (var body = new Pen(ToColor(s, 1f), r * 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(body, ax, ay, bx, by);
                continue;
            }
            if (k == 7) // Core
            {
                using (var p = new Pen(Color.FromArgb(Math.Max(0, Math.Min(255, (int)(s.a * 255))), 255, 255, 255), Math.Max(1f, r * 0.95f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(p, ax, ay, bx, by);
                continue;
            }
            if (k == 15 || k == 17) // EnergyRibbon / GodRay
            {
                float mw = Math.Max(1.1f, (s.ra + Math.Max(0.3f, s.rb)) * 0.5f);
                using (var halo = new Pen(ToDeepGlowColor(s, 0.42f), mw * 3.2f + 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var body = new Pen(ToColor(s, 0.90f), mw * 1.9f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var core = new Pen(ToHotCoreColor(s, 0.88f, 0.95f), Math.Max(0.8f, mw * 0.78f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(halo, ax, ay, bx, by);
                    g.DrawLine(body, ax, ay, bx, by);
                    g.DrawLine(core, ax, ay, bx, by);
                }
                continue;
            }
            if (k == 1) // Flame
            {
                using (var path = new GraphicsPath())
                {
                    path.AddBezier(ax, ay - r * 1.05f, ax + r * 0.78f, ay - r * 0.15f, ax + r * 0.72f, ay + r * 0.78f, ax, ay + r * 0.74f);
                    path.AddBezier(ax, ay + r * 0.74f, ax - r * 0.72f, ay + r * 0.78f, ax - r * 0.78f, ay - r * 0.15f, ax, ay - r * 1.05f);
                    path.CloseFigure();
                    using (var rim = new Pen(ToDarkRimColor(s, 0.90f), rimW * 1.4f) { LineJoin = LineJoin.Round })
                        g.DrawPath(rim, path);
                    using (var br = new SolidBrush(ToColor(s, 1f)))
                        g.FillPath(br, path);
                    using (var core = new SolidBrush(ToHotCoreColor(s, 0.78f, 0.96f)))
                        g.FillEllipse(core, ax - r * 0.34f, ay - r * 0.08f, r * 0.68f, r * 0.68f);
                }
                continue;
            }
            if (k == 4) // Ring
            {
                float rx = r * 0.82f, ry = r * 0.43f;
                float bw = Math.Max(1.8f, r * 0.14f);
                using (var rim = new Pen(ToDarkRimColor(s, 0.90f), bw + 2.6f))
                    g.DrawEllipse(rim, ax - rx, ay - ry, rx * 2f, ry * 2f);
                using (var body = new Pen(ToColor(s, 0.94f), bw))
                    g.DrawEllipse(body, ax - rx, ay - ry, rx * 2f, ry * 2f);
                using (var hi = new Pen(ToHotCoreColor(s, 0.75f, 0.9f), Math.Max(0.9f, bw * 0.42f)))
                    g.DrawEllipse(hi, ax - rx, ay - ry, rx * 2f, ry * 2f);
                continue;
            }

            var st = g.Save();
            g.TranslateTransform(ax, ay);
            g.RotateTransform(-s.turn * (180f / (float)Math.PI));

            if (k == 2) // Flake
            {
                using (var rim = new Pen(Color.FromArgb(Math.Max(0, Math.Min(255, (int)(s.a * 242))), 16, 42, 88), Math.Max(2.6f, r * 0.34f)) { StartCap = LineCap.Round })
                using (var body = new Pen(ToColor(s, 1f), Math.Max(1.4f, r * 0.19f)) { StartCap = LineCap.Round })
                using (var core = new Pen(ToHotCoreColor(s, 0.85f, 1f), Math.Max(0.8f, r * 0.10f)) { StartCap = LineCap.Round })
                {
                    for (int pass = 0; pass < 2; pass++)
                    {
                        for (int arm = 0; arm < 6; arm++)
                        {
                            double ang = arm * Math.PI / 3.0;
                            float ca = (float)Math.Cos(ang), sa = (float)Math.Sin(ang);
                            float ex = ca * r * 0.92f, ey = sa * r * 0.92f;
                            float bx0 = ca * r * 0.54f, by0 = sa * r * 0.54f;
                            float lx = (float)Math.Cos(ang + 0.78) * r * 0.30f, ly = (float)Math.Sin(ang + 0.78) * r * 0.30f;
                            float rx2 = (float)Math.Cos(ang - 0.78) * r * 0.30f, ry2 = (float)Math.Sin(ang - 0.78) * r * 0.30f;
                            Pen pUse = pass == 0 ? rim : body;
                            g.DrawLine(pUse, 0f, 0f, ex, ey);
                            if (pass == 1) g.DrawLine(core, 0f, 0f, ex * 0.82f, ey * 0.82f);
                            g.DrawLine(pUse, bx0, by0, bx0 + lx, by0 + ly);
                            g.DrawLine(pUse, bx0, by0, bx0 + rx2, by0 + ry2);
                        }
                    }
                }
            }
            else if (k == 3) // Star
            {
                var pts = new PointF[8];
                for (int j = 0; j < 8; j++)
                {
                    double ang = j * Math.PI * 0.25;
                    float rad = (j & 1) == 0 ? r * 0.95f : r * 0.24f;
                    pts[j] = new PointF((float)Math.Cos(ang) * rad, (float)Math.Sin(ang) * rad);
                }
                if (s.rb < 0f)
                {
                    using (var halo = new Pen(ToDeepGlowColor(s, 0.50f), Math.Max(1.8f, r * 0.26f)) { LineJoin = LineJoin.Round })
                        g.DrawPolygon(halo, pts);
                }
                else
                {
                    using (var rim = new Pen(ToDarkRimColor(s, 0.94f), rimW * 1.4f) { LineJoin = LineJoin.Round })
                        g.DrawPolygon(rim, pts);
                }
                using (var br = new SolidBrush(ToColor(s, 1f))) g.FillPolygon(br, pts);
                using (var core = new SolidBrush(ToHotCoreColor(s, 0.90f, 1f))) g.FillEllipse(core, -r * 0.22f, -r * 0.22f, r * 0.44f, r * 0.44f);
            }
            else if (k == 5) // Smoke
            {
                using (var rim = new SolidBrush(ToDarkRimColor(s, 0.65f)))
                using (var fill = new SolidBrush(ToColor(s, 0.92f)))
                using (var hi = new SolidBrush(ToHotCoreColor(s, 0.32f, 0.85f)))
                {
                    float[] cx = { r * 0.24f, -r * 0.28f, -r * 0.02f };
                    float[] cy = { -r * 0.08f, r * 0.06f, -r * 0.24f };
                    float[] cr = { r * 0.56f, r * 0.48f, r * 0.50f };
                    for (int j = 0; j < 3; j++) g.FillEllipse(rim, cx[j] - cr[j] - 1.3f, cy[j] - cr[j] - 1.3f, (cr[j] + 1.3f) * 2f, (cr[j] + 1.3f) * 2f);
                    for (int j = 0; j < 3; j++) g.FillEllipse(fill, cx[j] - cr[j], cy[j] - cr[j], cr[j] * 2f, cr[j] * 2f);
                    g.FillEllipse(hi, -r * 0.28f, -r * 0.54f, r * 0.56f, r * 0.38f);
                }
            }
            else if (k == 6) // Rock
            {
                float a1 = r * 0.76f, a2 = r * 0.34f;
                PointF[] oct = {
                    new PointF(-a2, -a1), new PointF(a2, -a1), new PointF(a1, -a2), new PointF(a1, a2),
                    new PointF(a2, a1), new PointF(-a2, a1), new PointF(-a1, a2), new PointF(-a1, -a2)
                };
                using (var rim = new Pen(Color.FromArgb(Math.Max(0, Math.Min(255, (int)(s.a * 245))), 36, 23, 15), rimW * 1.4f) { LineJoin = LineJoin.Round })
                using (var br = new SolidBrush(ToColor(s, 1f)))
                using (var lit = new SolidBrush(ToHotCoreColor(s, 0.32f, 0.95f)))
                {
                    g.DrawPolygon(rim, oct);
                    g.FillPolygon(br, oct);
                    g.FillPolygon(lit, new[] { oct[7], oct[0], oct[1], new PointF(0f, 0f) });
                }
            }
            else if (k == 8) // Crescent
            {
                using (var path = new GraphicsPath())
                {
                    path.AddArc(-r * 0.88f, -r * 0.88f, r * 1.76f, r * 1.76f, 72f, 216f);
                    path.AddBezier(r * 0.27f, -r * 0.84f, -r * 0.58f, -r * 0.52f, -r * 0.58f, r * 0.52f, r * 0.27f, r * 0.84f);
                    path.CloseFigure();
                    using (var rim = new Pen(ToDarkRimColor(s, 0.94f), rimW * 1.35f) { LineJoin = LineJoin.Round }) g.DrawPath(rim, path);
                    using (var br = new SolidBrush(ToColor(s, 1f))) g.FillPath(br, path);
                    using (var edge = new Pen(ToHotCoreColor(s, 0.85f, 0.95f), Math.Max(0.9f, r * 0.11f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawArc(edge, -r * 0.78f, -r * 0.78f, r * 1.56f, r * 1.56f, 84f, 192f);
                }
            }
            else if (k == 9) // Droplet
            {
                using (var path = new GraphicsPath())
                {
                    path.AddBezier(0f, -r * 0.96f, r * 0.72f, -r * 0.12f, r * 0.70f, r * 0.74f, 0f, r * 0.72f);
                    path.AddBezier(0f, r * 0.72f, -r * 0.70f, r * 0.74f, -r * 0.72f, -r * 0.12f, 0f, -r * 0.96f);
                    path.CloseFigure();
                    using (var glow = new Pen(ToDeepGlowColor(s, 0.52f), Math.Max(2.0f, r * 0.28f)) { LineJoin = LineJoin.Round }) g.DrawPath(glow, path);
                    using (var br = new SolidBrush(ToColor(s, 0.96f))) g.FillPath(br, path);
                    using (var glint = new SolidBrush(Color.FromArgb(Math.Max(0, Math.Min(255, (int)(s.a * 245))), 255, 255, 255)))
                        g.FillEllipse(glint, -r * 0.34f, -r * 0.24f, r * 0.26f, r * 0.34f);
                }
            }
            else if (k == 10) // Petal
            {
                using (var path = new GraphicsPath())
                {
                    path.AddBezier(-r * 0.88f, 0f, -r * 0.36f, -r * 0.54f, r * 0.38f, -r * 0.56f, r * 0.82f, -r * 0.16f);
                    path.AddLine(r * 0.82f, -r * 0.16f, r * 0.68f, 0f);
                    path.AddLine(r * 0.68f, 0f, r * 0.82f, r * 0.16f);
                    path.AddBezier(r * 0.82f, r * 0.16f, r * 0.38f, r * 0.56f, -r * 0.36f, r * 0.54f, -r * 0.88f, 0f);
                    path.CloseFigure();
                    using (var glow = new Pen(ToDeepGlowColor(s, 0.46f), Math.Max(1.8f, r * 0.24f)) { LineJoin = LineJoin.Round }) g.DrawPath(glow, path);
                    using (var br = new SolidBrush(ToColor(s, 0.96f))) g.FillPath(br, path);
                    using (var vein = new Pen(ToHotCoreColor(s, 0.78f, 0.88f), Math.Max(0.8f, r * 0.08f)) { StartCap = LineCap.Round })
                        g.DrawLine(vein, -r * 0.58f, 0f, r * 0.54f, 0f);
                }
            }
            else if (k == 11) // Prism
            {
                PointF top = new PointF(0f, -r * 0.92f), right = new PointF(r * 0.46f, 0f);
                PointF bot = new PointF(0f, r * 0.92f), left = new PointF(-r * 0.46f, 0f), mid = new PointF(0f, 0f);
                PointF[] all = { top, right, bot, left };
                using (var glow = new Pen(ToDeepGlowColor(s, 0.54f), Math.Max(2.0f, r * 0.26f)) { LineJoin = LineJoin.Round }) g.DrawPolygon(glow, all);
                using (var brTL = new SolidBrush(ToHotCoreColor(s, 0.74f, 1f))) g.FillPolygon(brTL, new[] { top, mid, left });
                using (var brTR = new SolidBrush(ToHotCoreColor(s, 0.40f, 1f))) g.FillPolygon(brTR, new[] { top, right, mid });
                using (var brBL = new SolidBrush(ToColor(s, 1f))) g.FillPolygon(brBL, new[] { left, mid, bot });
                using (var brBR = new SolidBrush(ToDeepGlowColor(s, 0.92f))) g.FillPolygon(brBR, new[] { right, bot, mid });
            }
            else if (k == 12) // SonicArc (chromatic split)
            {
                float r1 = r * 0.85f, r2 = r * 0.67f, r3 = r * 0.46f;
                float w1 = Math.Max(1.6f, r * 0.11f), w2 = Math.Max(1.3f, r * 0.09f);
                Color comp = s.r > s.b ? Color.FromArgb(Math.Max(0, Math.Min(255, (int)(s.a * 240))), 0, 242, 255) : Color.FromArgb(Math.Max(0, Math.Min(255, (int)(s.a * 240))), 255, 36, 148);
                using (var glow = new Pen(ToDeepGlowColor(s, 0.42f), w1 * 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var b1 = new Pen(ToColor(s, 0.98f), w1) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var b2 = new Pen(comp, w2) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var b3 = new Pen(ToColor(s, 0.84f), Math.Max(0.9f, w2 * 0.68f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var c1 = new Pen(ToHotCoreColor(s, 0.90f, 1f), Math.Max(0.8f, w1 * 0.44f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawArc(glow, -r1, -r1, r1 * 2f, r1 * 2f, -64f, 128f);
                    g.DrawArc(b2, -r2, -r2, r2 * 2f, r2 * 2f, -60f, 120f);
                    g.DrawArc(b3, -r3, -r3, r3 * 2f, r3 * 2f, -48f, 96f);
                    g.DrawArc(b1, -r1, -r1, r1 * 2f, r1 * 2f, -64f, 128f);
                    g.DrawArc(c1, -r1, -r1, r1 * 2f, r1 * 2f, -56f, 112f);
                }
            }
            else if (k == 13) // RuneHex (Sacred-Geometry Mandala)
            {
                float ro = r * 0.86f, ri = r * 0.44f, rt = r * 0.84f;
                float lw = Math.Max(1.2f, r * 0.052f);
                var t1 = new PointF[3];
                var t2 = new PointF[3];
                for (int j = 0; j < 3; j++)
                {
                    double a1 = j * Math.PI * 2.0 / 3.0 - Math.PI * 0.5;
                    double a2 = a1 + Math.PI / 3.0;
                    t1[j] = new PointF((float)Math.Cos(a1) * rt, (float)Math.Sin(a1) * rt);
                    t2[j] = new PointF((float)Math.Cos(a2) * rt, (float)Math.Sin(a2) * rt);
                }
                using (var glow = new Pen(ToDeepGlowColor(s, 0.46f), lw * 2.6f) { LineJoin = LineJoin.Round })
                using (var body = new Pen(ToColor(s, 0.98f), lw) { LineJoin = LineJoin.Round })
                using (var core = new Pen(ToHotCoreColor(s, 0.84f, 0.94f), Math.Max(0.8f, lw * 0.46f)) { LineJoin = LineJoin.Round })
                using (var nodeB = new SolidBrush(ToHotCoreColor(s, 0.90f, 1f)))
                {
                    g.DrawEllipse(glow, -ro, -ro, ro * 2f, ro * 2f);
                    g.DrawPolygon(glow, t1);
                    g.DrawPolygon(glow, t2);
                    g.DrawEllipse(body, -ro, -ro, ro * 2f, ro * 2f);
                    g.DrawEllipse(body, -ri, -ri, ri * 2f, ri * 2f);
                    g.DrawPolygon(body, t1);
                    g.DrawPolygon(body, t2);
                    g.DrawPolygon(core, t1);
                    g.DrawPolygon(core, t2);
                    float nr = Math.Max(1.5f, r * 0.064f);
                    for (int j = 0; j < 3; j++)
                    {
                        g.FillEllipse(nodeB, t1[j].X - nr, t1[j].Y - nr, nr * 2f, nr * 2f);
                        g.FillEllipse(nodeB, t2[j].X - nr, t2[j].Y - nr, nr * 2f, nr * 2f);
                    }
                }
            }
            else if (k == 14) // SlashArc
            {
                float halfDeg = ((s.rb > 0.35f && s.rb < 3.0f) ? s.rb : 1.20f) * (180f / (float)Math.PI);
                float sr2 = r * 0.80f;
                float bw = Math.Max(1.6f, r * 0.11f);
                using (var glow = new Pen(ToDeepGlowColor(s, 0.46f), bw * 2.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var body = new Pen(ToColor(s, 0.96f), bw) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var core = new Pen(ToHotCoreColor(s, 0.92f, 0.98f), Math.Max(0.9f, bw * 0.44f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawArc(glow, -sr2, -sr2, sr2 * 2f, sr2 * 2f, -halfDeg, halfDeg * 2f);
                    g.DrawArc(body, -sr2, -sr2, sr2 * 2f, sr2 * 2f, -halfDeg, halfDeg * 2f);
                    g.DrawArc(core, -sr2, -sr2, sr2 * 2f, sr2 * 2f, -halfDeg * 0.85f, halfDeg * 1.7f);
                }
            }
            else if (k == 16) // LensFlare
            {
                float cSc = (s.rb > 0.08f && s.rb < 1.2f) ? s.rb : 0.30f;
                float cr = r * cSc;
                using (var halo = new Pen(ToDeepGlowColor(s, 0.40f), Math.Max(2.6f, cr * 0.36f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var mid = new Pen(ToColor(s, 0.92f), Math.Max(1.6f, cr * 0.18f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var core = new Pen(ToHotCoreColor(s, 0.94f, 0.98f), Math.Max(0.9f, cr * 0.09f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var orb = new SolidBrush(ToHotCoreColor(s, 0.94f, 0.96f)))
                {
                    g.DrawLine(halo, -r * 0.95f, 0f, r * 0.95f, 0f);
                    g.DrawLine(mid, -r * 0.92f, 0f, r * 0.92f, 0f);
                    g.DrawLine(core, -r * 0.82f, 0f, r * 0.82f, 0f);
                    g.DrawLine(mid, 0f, -cr * 1.4f, 0f, cr * 1.4f);
                    g.DrawLine(core, 0f, -cr * 1.1f, 0f, cr * 1.1f);
                    g.FillEllipse(orb, -cr * 0.36f, -cr * 0.36f, cr * 0.72f, cr * 0.72f);
                }
            }
            else // kind == 18: ShockWave
            {
                float asp = (s.rb > 0.15f && s.rb <= 1.05f) ? s.rb : 1.0f;
                float rx = r * 0.82f, ry = rx * asp;
                float bw = Math.Max(1.4f, r * 0.075f);
                using (var glow = new Pen(ToDeepGlowColor(s, 0.42f), bw * 2.2f))
                using (var body = new Pen(ToColor(s, 0.94f), bw))
                using (var core = new Pen(ToHotCoreColor(s, 0.90f, 0.98f), Math.Max(0.8f, bw * 0.44f)))
                {
                    g.DrawEllipse(glow, -rx, -ry, rx * 2f, ry * 2f);
                    g.DrawEllipse(body, -rx, -ry, rx * 2f, ry * 2f);
                    g.DrawEllipse(core, -rx, -ry, rx * 2f, ry * 2f);
                }
            }
            g.Restore(st);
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
    bool visible, affinitySet, currentHide, justShown;

    public bool Active { get { return visible; } }

    public void CoverIn(SpaceGuard guard) { if (visible) guard.Cover(Handle, dc, lastOrigin); }

    public bool ConsumeJustShown()
    {
        bool v = justShown;
        justShown = false;
        return v;
    }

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

    public void RaiseTopMost()
    {
        if (visible && Handle != IntPtr.Zero)
            SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x041B);
    }

    public void RaiseBehind(IntPtr petHwnd)
    {
        if (visible && Handle != IntPtr.Zero && petHwnd != IntPtr.Zero)
        {
            if (!DesktopSense.IsWindowTopMost(Handle))
                SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x041B);
            SetWindowPos(Handle, petHwnd, 0, 0, 0, 0, 0x041B);
        }
    }

    public void Step(
        double dt, PowerKind power, CharacterSpec spec,
        float feetX, float feetY, float unit,
        string state, int hit, bool voice,
        float pawX, float pawY, double fadeAlpha, bool hideFromCapture, IntPtr petHwnd,
        float musicPeak = 0f)
    {
        engine.Step(dt, power, spec, feetX, feetY, unit, state, hit, voice, pawX, pawY, 0f, 0f, fadeAlpha < 0.35, musicPeak);
        if (engine.Empty || fadeAlpha < 0.02)
        {
            if (visible && Handle != IntPtr.Zero) { ShowWindow(Handle, 0); visible = false; }
            return;
        }

        List<SparkGpu> sparks = engine.CollectSparks(spec, unit);
        if (sparks.Count == 0 || !D3D11SparkRenderer.Prepare())
        {
            if (visible && Handle != IntPtr.Zero) { ShowWindow(Handle, 0); visible = false; }
            return;
        }

        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int i = 0; i < sparks.Count; i++)
        {
            SparkGpu s = sparks[i];
            int sk = (int)(s.kind + 0.5f);
            bool isSeg = (sk == 0 || sk == 7 || sk == 15 || sk == 17);
            float rad = isSeg ? Math.Max(s.ra, s.rb) : s.ra;
            float pad = (sk == 0 || sk == 7) ? rad * 4.5f + 6f
                      : isSeg ? rad * 4.0f + 8f
                      : rad * 2.05f + 7f;
            float lx = Math.Min(s.ax, s.bx) - pad, rx = Math.Max(s.ax, s.bx) + pad;
            float ty = Math.Min(s.ay, s.by) - pad, by = Math.Max(s.ay, s.by) + pad;
            if (lx < minX) minX = lx; if (rx > maxX) maxX = rx;
            if (ty < minY) minY = ty; if (by > maxY) maxY = by;
        }

        // Quantize bbox to 64px buckets with shrink hysteresis so running ribbons/rays never clip or thrash DIBs!
        int maxCap = unit >= 1.4f ? 1408 : 1024;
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
                justShown = true;
                if (petHwnd != IntPtr.Zero) RaiseBehind(petHwnd);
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
