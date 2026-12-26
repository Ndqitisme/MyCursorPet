using System;
using System.Drawing;
using System.Drawing.Drawing2D;

// Joint targets, inverse kinematics and continuous 3D silhouette builder.
// Exact PawCursor ground-plane & IK coordinate system with:
// - True upright marshmallow-chibi 2-legged + stubby-arm proportions for all 8 Chiikawa characters
// - True Illumination pear-head roly-poly proportions for Snowball
// - Zero-allocation bone overlay buffers
internal sealed partial class Cat : IDisposable
{
    const int Trunk = 1, Skull = 2, Ear = 3, Leg = 4, Tip = 8, Acc = 12, Acc2 = 13, Yarn = 14, Acc3 = 15, Tail = 16;
    const int Segments = 26;
    readonly V[] paws = new V[4], knees = new V[4], tail = new V[Segments + 1];
    readonly V[] mounts = new V[4], pawCenters = new V[4];
    readonly Axes[] pawAxes = new Axes[4];
    readonly V[] boneSpineBuf = new V[4], boneEarBuf = new V[3], boneLegBuf = new V[3], boneTailBuf = new V[10];
    readonly PointF[] boneScreenBuf = new PointF[10];
    V center, hips, chest, head, spine, forward, across, back, yarnPos;
    double length, stand, squish, wide, headSize, beat, yarnRadius;
    Axes body, face;
    Posture p;
    int coat;
    CharacterSpec spec;
    public V Grip { get { return (paws[0] + paws[1]) * .5; } }

    V Place(V q)
    {
        return center + body.Project(q.x * wide, (q.y - p.pivot) * squish, q.z * wide);
    }

    void HeadDims(out double rx, out double ry, out double rz)
    {
        if (spec.Body == BodyArchetype.Chibi)
        {
            // Authentic wide soft-square Nagano Chiikawa head (Kurimanju/Furuhonya slightly rounder/taller)
            if (coat == Characters.Usagi) { rx = 22.8; ry = 19.6; rz = 19.4; }
            else if (coat == Characters.Kurimanju) { rx = 23.0; ry = 19.2; rz = 19.4; }
            else if (coat == Characters.Rakko) { rx = 23.8; ry = 20.4; rz = 20.6; }
            else { rx = 24.4; ry = 19.8; rz = 19.8; }
        }
        else if (spec.Body == BodyArchetype.Snowball)
        {
            rx = 19.2; ry = 18.8; rz = 17.6;
        }
        else if (coat == Characters.Com || coat == Characters.Khoai)
        {
            rx = 20.6; ry = 17.4; rz = 17.6;
        }
        else
        {
            rx = 20.8; ry = 16.0; rz = 17.2;
        }
    }

    void CompactJoints(out V mHips, out V mChest, out V mHead)
    {
        if (spec.Body == BodyArchetype.Chibi)
        {
            // True upright marshmallow chibi torso (hips cleanly above stubby feet, chest directly above, head nestled!)
            mHips = new V(p.hips.x, Math.Max(13.0, p.hips.y * .72), p.hips.z * .24);
            mChest = new V(p.chest.x, Math.Max(19.0, p.chest.y * 1.00), p.chest.z * .24);
            mHead = new V(p.head.x, Math.Max(25.5, p.head.y * .92), p.head.z * .22);
        }
        else if (spec.Body == BodyArchetype.Snowball)
        {
            mHips = new V(p.hips.x, p.hips.y * .90, p.hips.z * .66);
            mChest = new V(p.chest.x, p.chest.y * .95, p.chest.z * .66);
            mHead = new V(p.head.x, p.head.y * .96, p.head.z * .64);
        }
        else
        {
            mHips = p.hips;
            mChest = p.chest;
            mHead = p.head;
        }
    }

    void Solve()
    {
        spec = Characters.Get(coat);
        bool isChibi = spec.Body == BodyArchetype.Chibi;
        bool isSnowball = spec.Body == BodyArchetype.Snowball;
        bool isBear = spec.Body == BodyArchetype.Bear;
        bool isBunny = spec.Body == BodyArchetype.Bunny;

        squish = Ease.Bound(p.scale, .68, 1.32);
        wide = 1 / Math.Sqrt(squish);
        body = Axes.Camera.Turn(p.yaw, p.pitch, p.roll);
        center = Axes.Camera.Transform(p.offset + V.Y * p.pivot);

        V mHips, mChest, mHead;
        CompactJoints(out mHips, out mChest, out mHead);

        hips = Place(mHips);
        chest = Place(mChest);
        double rolled = Ease.Ramp(Math.Abs(p.roll), .45, 1.45);
        double floorMin = isChibi ? (7 + 4.5 * rolled) : (8 + 5.4 * rolled);
        double lift = Math.Max(0, floorMin + p.offset.y - Math.Min(hips.Dot(Axes.Camera.up), chest.Dot(Axes.Camera.up)));
        center += Axes.Camera.up * lift;
        hips += Axes.Camera.up * lift;
        chest += Axes.Camera.up * lift;

        V d = mChest - mHips;
        length = Math.Max(1, d.Length);
        forward = d.Unit(V.Z);
        stand = Ease.Ramp(forward.y, .08, .84);
        V flat = new V(d.x, 0, Math.Max(d.z, 10 + 5 * stand)).Unit(V.Z);
        across = V.Y.Cross(flat);
        back = forward.Cross(across).Unit(V.Y);

        double arch = Ease.Mix(Ease.Bound(1.2 + .13 * (29 - length), -.8, 3.2), -2.6, rolled);
        spine = V.Mix(mHips, mChest, .5) + back * (isChibi ? arch * .35 : arch);
        face = body.Turn(p.look.x, p.look.y, p.look.z);

        double baseHeadScale = isChibi ? 1.15 : isSnowball ? 1.18 : isBear ? 1.11 : isBunny ? 1.08 : 1.045;
        headSize = baseHeadScale + .013 * p.spark;
        head = Place(V.Mix(mChest, mHead, isChibi ? .82 : isSnowball ? .87 : .85));

        double headRx, headRy, headRz;
        HeadDims(out headRx, out headRy, out headRz);
        double y = head.Dot(Axes.Camera.up) - p.offset.y;
        double right = face.side.Dot(Axes.Camera.up) * headRx;
        double nose = face.nose.Dot(Axes.Camera.up) * headRz;
        double brow = face.up.Dot(Axes.Camera.up) * headRy;
        double bottom = Math.Sqrt(right * right + nose * nose + brow * brow) * headSize;
        if (y < bottom) head += Axes.Camera.up * (bottom - y);

        for (int i = 0; i < 4; i++) SolveLeg(i, flat, mChest, mHips, isChibi, isSnowball);
        SolveTail(flat, mHips);
    }

    void SolveLeg(int i, V flat, V mChest, V mHips, bool isChibi, bool isSnowball)
    {
        bool front = i < 2;
        double sign = (i % 2 == 0 ? 1 : -1), twist = front ? p.chestTilt : p.hipTilt;
        if (isChibi)
        {
            // Authentic Chiikawa 2-legged chibi anatomy:
            // - Front pair (i=0,1) = adorable short stubby arms tucked at both sides (lift & wave when swatting/carrying!)
            // - Hind pair  (i=2,3) = cute tiny stubby legs right under the plump round belly!
            V rawFoot = p.Foot(i);
            if (front)
            {
                bool activeArm = rawFoot.y > 6.5 || p.stretch > .15;
                V shoulder = mChest + across * (sign * 19.5) + V.Y * (-2.2) + flat * 2.5;
                V restHand = mChest + across * (sign * 21.5) + V.Y * (-9.8) + flat * (3.5 + rawFoot.z * .18);
                V activeTarget = new V(rawFoot.x * .95, Math.Max(11.0, rawFoot.y * .82), rawFoot.z * .78);
                V target = activeArm ? V.Mix(restHand, activeTarget, Ease.Ramp(rawFoot.y + p.stretch * 20, 5, 16)) : restHand;
                V mid = V.Mix(shoulder, target, .5) + across * (sign * 1.8) + flat * 1.5;
                mounts[i] = Place(shoulder);
                knees[i] = Place(mid);
                paws[i] = Place(target);
            }
            else
            {
                V hipMount = mHips + across * (sign * 13.0) + V.Y * (-3.2);
                // Keep stubby chibi feet directly under the plump belly (distinct cute 2-foot stance!)
                double stepZ = Ease.Bound((rawFoot.z + 17.0) * .44, -10.0, 11.0);
                double liftY = Math.Max(0, rawFoot.y * .65);
                V footTarget = new V(sign * 13.2, liftY + 2.2, stepZ);
                V mid = V.Mix(hipMount, footTarget, .5) + flat * 1.4;
                mounts[i] = Place(hipMount);
                knees[i] = Place(mid);
                paws[i] = Place(footTarget);
            }
            return;
        }

        double width = sign * (front ? (isSnowball ? 9.4 : 8.6) : (isSnowball ? 9.8 : 9.2) + 2 * stand);
        double drop = front ? 5 + stand : 5 - 4 * stand;
        V joint = (front ? mChest : mHips) + flat * (front ? 1 + 9.5 * stand : 2.5 * stand)
            + across * (width * Math.Cos(twist) + drop * Math.Sin(twist))
            + V.Y * (width * Math.Sin(twist) - drop * Math.Cos(twist));
        V raw = p.Foot(i);
        if (isSnowball && raw.y < 14) raw = new V(raw.x, raw.y, raw.z * .76);
        V tgt = raw + V.Y * 4.6;
        V ray = tgt - joint;
        V axis = ray.Unit(V.Y * (-1));
        double reach = ray.Length;
        double bone = (front ? 10.5 : 11.5);
        double horizontal = axis.Dot(across);
        V bend = (flat * (front ? -1 : 1) + across * (sign * .29) + V.Y * ((front ? -1 : 1) * .75 * horizontal * horizontal))
            .Reject(axis).Unit(across * sign);
        double extension = Ease.Bound(reach / (bone * 1.97), 1, 1.8);
        double radius = bone * extension;
        double flex = Math.Sqrt(Math.Max(.01, radius * radius - .25 * reach * reach));
        mounts[i] = Place(joint);
        knees[i] = Place((joint + tgt) * .5 + bend * flex);
        paws[i] = Place(tgt);
    }

    void SolveTail(V flat, V mHips)
    {
        double heading = p.tailSide, rise = p.tailRise;
        if (spec.Tail == TailKind.SquirrelHuge)
        {
            // Momonga's fluffy blue tail fans wide beside viewer-right cheek/hip (NEVER towering above the ear!)
            heading += 1.24;
            rise = Ease.Mix(rise, 0.34, .78);
        }
        else if (spec.Tail == TailKind.HachiwareTail)
        {
            heading += 0.35;
            rise = Ease.Mix(rise, .32, .45);
        }
        else if (spec.Tail == TailKind.ShisaCoil)
        {
            heading += 0.25;
            rise = .18;
        }
        else if (spec.Tail == TailKind.FoxFluffy)
        {
            heading += 0.28;
            rise = Ease.Mix(rise, .42, .40);
        }
        V course = across * Math.Sin(heading) - flat * Math.Cos(heading);
        V right = across * Math.Cos(heading) + flat * Math.Sin(heading);
        V aim = course * Math.Cos(rise) + V.Y * Math.Sin(rise);
        V up = V.Y * Math.Cos(rise) - course * Math.Sin(rise);
        V root = spec.Body == BodyArchetype.Chibi
            ? (mHips - flat * (spec.Tail == TailKind.SquirrelHuge ? 10.5 : 14.5) + V.Y * (spec.Tail == TailKind.SquirrelHuge ? 0.5 : 2.5) + (spec.Tail == TailKind.SquirrelHuge ? across * 13.5 : new V()))
            : (mHips - flat * (3 + 7 * stand) - forward * (9 + stand) + back * (3 * (1 - stand)));
        V point = Place(root);
        double floor = 4.55 + p.offset.y;
        double altitude = point.Dot(Axes.Camera.up);
        point += Axes.Camera.up * (p.ground * Math.Max(0, floor - altitude));
        tail[0] = point;

        double totalLen = spec.Tail == TailKind.TinyPom ? 6.0
                        : spec.Tail == TailKind.PomPom ? 9.5
                        : spec.Tail == TailKind.ShisaCoil ? 12.0
                        : spec.Tail == TailKind.ShortWag ? 14.0
                        : spec.Tail == TailKind.HachiwareTail ? 24.0
                        : spec.Tail == TailKind.SquirrelHuge ? 35.0
                        : spec.Tail == TailKind.FoxFluffy ? 58.0
                        : 52.0;
        double step = totalLen / Segments;
        V flatMotion = body.Transform(aim).Reject(Axes.Camera.up).Unit(body.nose * (-1));
        for (int j = 1; j <= Segments; j++)
        {
            double u = (j - .5) / Segments;
            double upRate = (spec.Tail == TailKind.SquirrelHuge ? Math.Max(0.56, p.bend + .30) : p.bend) / Segments;
            double turn = (p.hook + 3.5 * p.ripple * Math.Cos(p.wave - u * 3.6) + p.tiltTip * u * u * 3) / Segments;
            V next = aim + up * upRate + right * turn;
            next = next.Unit(aim);
            V move = body.Transform(V.Mix(aim, next, 1.55).Unit(aim));
            double v = move.Dot(Axes.Camera.up);
            double height = point.Dot(Axes.Camera.up);
            double minY = p.offset.y + 4.55 - 2.75 * Math.Pow(u, .9);
            if (p.ground > 0 && height + v * step < minY)
            {
                double dy = Ease.Bound((minY - height) / step, -1, 1);
                V plane = move.Reject(Axes.Camera.up).Unit(flatMotion);
                if (plane.Dot(flatMotion) < 0) plane = flatMotion;
                move = V.Mix(move, plane * Math.Sqrt(Math.Max(0, 1 - dy * dy)) + Axes.Camera.up * dy, p.ground);
                next = body.Inverse(move).Unit(aim);
            }
            flatMotion = move.Reject(Axes.Camera.up).Unit(flatMotion);
            point += move * step;
            tail[j] = point;
            right = right.Reject(next).Unit(right);
            up = right.Cross(next).Unit(up);
            aim = next;
        }
    }

    void Spine()
    {
        if (spec.Body == BodyArchetype.Chibi)
        {
            // Authentic marshmallow / rounded bean torso directly beneath the plump Chiikawa head!
            // Slightly wider horizontally (x) than front-to-back (z) so Front/Back silhouette matches Nagano's art!
            V torsoCenter = V.Mix(hips, chest, .52);
            double bRx = coat == Characters.Usagi ? 21.0 : coat == Characters.Kurimanju ? 21.8 : 22.4;
            double bRy = coat == Characters.Kurimanju ? 17.5 : 16.5;
            double bRz = 18.2;
            Oval(torsoCenter, body, bRx, bRy, bRz, Trunk);
            // Smooth waist fill connecting head seamlessly to plump torso (no skinny cat neck!)
            V neckJoin = V.Mix(chest, head, .48);
            Oval(neckJoin, body, bRx * .96, 13.5, bRz * .95, Trunk);
            // Soft bottom belly cushion
            Oval(hips + body.Transform(V.Y) * 1.5, body, bRx * .94, 11.8, bRz * .90, Trunk);
            return;
        }

        bool isSnowball = spec.Body == BodyArchetype.Snowball;
        bool isBear = spec.Body == BodyArchetype.Bear;
        double width = Ease.Bound(Math.Pow(29 / length, .25), .93, 1.13);
        double plump = isSnowball ? 1.10 : isBear ? 1.13 : 1.0;
        double rolled = Ease.Ramp(Math.Abs(p.roll), .45, 1.45);
        double ha = (14.75 + 4.2 * stand) * width * plump;
        double waist = (14.55 + 4.55 * stand + 2.0 * rolled) * width * (isSnowball ? 1.16 : plump);
        double shoulder = (14.65 + 1.75 * stand) * width * plump;
        V mHips, mChest, mHead;
        CompactJoints(out mHips, out mChest, out mHead);
        V ctrl = Place(spine * 2 - (mHips + mChest) * .5);
        for (int i = 0; i <= 14; i++)
        {
            double t = i / 14.0;
            double r = Ease.Mix(Ease.Mix(ha, waist, t), Ease.Mix(waist, shoulder, t), t);
            Round(V.Quad(hips, ctrl, chest, t), r, Trunk);
        }
        V neck = V.Mix(chest, head, .42) + body.Transform(forward) * 3;
        for (int i = 1; i < 9; i++)
        {
            double t = i / 9.0;
            double nr = Ease.Mix(shoulder, (isSnowball ? 12.2 : 11.0) + 1.6 * stand, Math.Sqrt(t));
            Round(V.Quad(chest, neck, head, t), nr, Trunk);
        }
    }

    void DrawLeg(int i)
    {
        bool front = i < 2;
        bool isChibi = spec.Body == BodyArchetype.Chibi;
        if (isChibi)
        {
            // Delicate cute stubby Chiikawa arms (front) and tiny legs (hind) matching Nagano's sheet!
            V a = mounts[i], b = paws[i], mid = knees[i];
            double rRoot = front ? 4.4 : 4.9;
            double rMid = front ? 3.5 : 3.9;
            double rTip = front ? 2.8 : 3.1;
            int steps = 7;
            for (int j = 0; j <= steps; j++)
            {
                double t = (double)j / steps;
                double r = Ease.Mix(Ease.Mix(rRoot, rMid, t), Ease.Mix(rMid, rTip, t), t);
                Ball(V.Quad(a, mid, b, t), (float)r, t <= .15 ? Trunk : Leg + i);
            }
            pawCenters[i] = b;
            pawAxes[i] = body;
            Ball(b, (float)(rTip * 1.05), Tip + i);
            return;
        }

        bool isSnowball = spec.Body == BodyArchetype.Snowball;
        V anchor = front ? chest : hips;
        V sa = V.Mix(mounts[i], anchor, .28), sb = paws[i];
        V hinge = V.Mix(sa, sb, .5) + (knees[i] - V.Mix(sa, sb, .5)) * 1.62;
        double scaleLimb = isSnowball ? .86 : 1.0;
        double thigh = (front ? 11.5 + .7 * stand : 12.8 + 1.5 * stand) * scaleLimb;
        double elbow = (front ? 7.55 : 8.55 + 1.0 * stand) * scaleLimb;
        double ankle = isSnowball ? 4.6 : 5.1;
        int nSteps = Math.Max(10, (int)((sb - sa).Length * .55));
        for (int j = 0; j <= nSteps; j++)
        {
            double t = (double)j / nSteps;
            double r = Ease.Mix(Ease.Mix(thigh, elbow, t), Ease.Mix(elbow, ankle, t), t);
            Round(V.Quad(sa, hinge, sb, t), r, t <= .16 ? Trunk : Leg + i);
        }
        V path = (sb - knees[i]).Unit(body.nose);
        V ahead = body.Transform(across.Cross(V.Y));
        V dir = V.Mix(ahead, (path + ahead * (front ? .92 : 0)).Unit(ahead), Ease.Ramp(p.Foot(i).y, 4, 16) * .85);
        dir = V.Mix(dir, body.up * (-1) - body.nose * .25, p.Curl(i) * .82).Unit(ahead);
        V x = body.up.Cross(dir).Unit(body.side);
        V y = dir.Cross(x).Unit(body.up);
        const double radius = 1.055;
        V pawCenter = sb + dir * 1.8 - body.up * .2;
        Axes pawFrame = new Axes(x, y, dir);
        pawCenters[i] = pawCenter;
        pawAxes[i] = pawFrame;
        double pr = isSnowball ? 0.90 : 1.0;
        Oval(pawCenter, pawFrame, 5.2 * radius * pr, 4.5 * radius * pr, 7.0 * radius * pr, Tip + i);
    }

    void Ears(int sign)
    {
        double fold = sign == 1 ? p.earL : p.earR;
        double outwards = sign == 1 ? p.spreadL : p.spreadR;
        double size = headSize * .965;

        switch (spec.Ears)
        {
            case EarKind.CatPointed:
            case EarKind.FoxTall:
            {
                double tall = spec.Ears == EarKind.FoxTall ? 1.24 : 1.0;
                double baseX = 12.25;
                for (int n = 0; n <= 20; n++)
                {
                    double u = n / 20.0;
                    double height = (19.65 * tall) - (27.8 * tall) * u, hinge = Math.Max(height, 0);
                    double fan = 1 - Math.Pow(1 - u, 1.72);
                    double radius = size * (1.16 + 8.6 * Math.Pow(fan, .86));
                    double x = baseX - fan * 1.1 + hinge * Math.Sin(outwards);
                    double y = 12.8 + height + hinge * (Math.Cos(outwards) * Math.Cos(fold) - 1);
                    double z = -1.5 - hinge * Math.Sin(fold);
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold, -outwards * sign), radius, 1.4 + fan * 2.2, 1.45 + 8.55 * fan, Ear);
                }
                break;
            }
            case EarKind.HachiwareCat:
            {
                // Reference sheet Hachiware: cute rounded outward-splayed blue cat ears perched atop arched bangs!
                for (int n = 0; n <= 14; n++)
                {
                    double u = n / 14.0;
                    double h = (1.0 - u) * 12.0;
                    double fan = 1 - Math.Pow(1 - u, 1.55);
                    double rad = size * (2.25 + 6.4 * Math.Pow(fan, .85));
                    double x = 15.6 - fan * 2.8 + h * Math.Sin(outwards) * .55;
                    double y = 15.2 + h * Math.Cos(fold);
                    double z = -0.4 - h * Math.Sin(fold) * .55;
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .75, (-0.18 - outwards * .55) * sign), rad, 1.9 + fan * 2.2, 2.2 + 5.2 * fan, Ear);
                }
                break;
            }
            case EarKind.ChiikawaRound:
            {
                // Reference sheet Chiikawa: tiny round nub ears right on the upper corners of the head!
                for (int n = 0; n <= 5; n++)
                {
                    double u = n / 5.0;
                    double h = u * 5.8;
                    double x = 14.0 + u * 0.8 + Math.Sin(outwards) * 2.2;
                    double y = 17.2 + h * Math.Cos(fold);
                    double z = -0.6 - h * Math.Sin(fold) * .45;
                    double r = size * (3.7 - 0.55 * u);
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .5, -outwards * sign * .4), r * .92, r * 1.06, r * .72, Ear);
                }
                break;
            }
            case EarKind.UsagiBunny:
            {
                // Reference sheet Usagi: close-set upright rounded-tip warm-yellow bunny ears!
                for (int n = 0; n <= 16; n++)
                {
                    double u = n / 16.0;
                    double h = u * 24.8;
                    double x = 5.1 + u * 0.7 + Math.Sin(outwards) * h * .32;
                    double y = 16.6 + h * Math.Cos(fold);
                    double z = -0.4 - h * Math.Sin(fold) * .52;
                    double rSide = size * (3.4 + 1.0 * Math.Sin(u * Math.PI) * (1.0 - .12 * u));
                    double rDepth = size * (2.6 + 0.8 * Math.Sin(u * Math.PI));
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .75, -outwards * sign * .42), rSide, rSide * 1.12, rDepth, Ear);
                }
                break;
            }
            case EarKind.SnowballEars:
            {
                for (int n = 0; n <= 20; n++)
                {
                    double u = n / 20.0;
                    double h = u * 35.5;
                    double curlOut = Math.Pow(Math.Max(0, u - .40) / .60, 2.05) * 11.8;
                    double curlDrop = Math.Pow(Math.Max(0, u - .56) / .44, 2.15) * 6.8;
                    double x = 5.8 + u * 8.6 + curlOut + Math.Sin(outwards) * h * .36;
                    double y = 15.2 + h * Math.Cos(fold) - curlDrop;
                    double z = -0.8 - h * Math.Sin(fold) * .56 + u * u * 2.4;
                    double rSide = size * (3.8 + 1.9 * Math.Sin(u * Math.PI * .92) * (1.0 - .28 * u));
                    double rDepth = size * (2.2 + 0.9 * Math.Sin(u * Math.PI * .9));
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .7, (-0.20 - u * .52 - outwards * .4) * sign), rSide, rSide * 1.12, rDepth, Ear);
                }
                break;
            }
            case EarKind.BunnyTall:
            case EarKind.BunnyCurve:
            {
                bool curve = spec.Ears == EarKind.BunnyCurve;
                double baseX = 7.4, baseY = 14.5, earLen = 25.5;
                for (int n = 0; n <= 16; n++)
                {
                    double u = n / 16.0;
                    double h = u * earLen;
                    double sway = Math.Sin(outwards) * h * .42 + (curve ? u * 2.6 + Math.Sin(u * Math.PI) * 1.5 : u * 1.4);
                    double fwd = -0.8 - h * Math.Sin(fold) * .62 + (curve ? u * u * 2.5 : 0);
                    double x = baseX + sway;
                    double y = baseY + h * Math.Cos(fold);
                    double rSide = size * (3.7 + 1.3 * Math.Sin(u * Math.PI) * (1.0 - .20 * u));
                    double rDepth = size * (2.3 + 0.8 * Math.Sin(u * Math.PI));
                    V origin = head + face.Project(x * sign, y, fwd) * size;
                    Oval(origin, face.Turn(0, -fold * .8, -outwards * sign * .5), rSide, rSide * 1.15, rDepth, Ear);
                }
                break;
            }
            case EarKind.RoundSmall:
            {
                double dx = 14.4 + Math.Sin(outwards) * 2.8;
                double dy = 14.8 + (Math.Cos(fold) - 1) * 3.0;
                double dz = -0.8 - Math.Sin(fold) * 3.0;
                V origin = head + face.Project(dx * sign, dy, dz) * size;
                Oval(origin, face.Turn(0, -fold * .5, -outwards * sign * .4), 6.9 * size, 6.5 * size, 5.0 * size, Ear);
                break;
            }
            case EarKind.SquirrelTall:
            {
                // Reference sheet Momonga: wide-set plump curved squirrel ears curving gently upward!
                for (int n = 0; n <= 10; n++)
                {
                    double u = n / 10.0;
                    double h = u * 13.0;
                    double x = 14.6 + Math.Sin(u * Math.PI) * 2.4 + h * Math.Sin(outwards) * .42;
                    double y = 14.8 + h * Math.Cos(fold);
                    double z = -0.6 - h * Math.Sin(fold) * .52;
                    double r = size * (4.4 + 1.3 * Math.Sin(u * Math.PI));
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .55, -outwards * sign * .38), r * .92, r * 1.06, r * .68, Ear);
                }
                break;
            }
            case EarKind.SideTiny:
            {
                // Reference sheet Rakko (distinct dark-brown round upper-side otter ears!) & Kurimanju (tiny horizontal side nubs!)
                if (coat == Characters.Rakko)
                {
                    double ex = 21.2 + Math.Sin(outwards) * 1.8;
                    double ey = 12.6 + (Math.Cos(fold) - 1) * 1.8;
                    double ez = 1.6 - Math.Sin(fold) * 1.8;
                    V origin = head + face.Project(ex * sign, ey, ez) * size;
                    Oval(origin, face.Turn(0, -fold * .35, -outwards * sign * .25), 3.9 * size, 3.6 * size, 3.2 * size, Ear);
                }
                else
                {
                    double ex = 22.8 + Math.Sin(outwards) * 1.8;
                    double ey = 11.4 + (Math.Cos(fold) - 1) * 1.8;
                    double ez = -0.4 - Math.Sin(fold) * 1.8;
                    V origin = head + face.Project(ex * sign, ey, ez) * size;
                    Oval(origin, face.Turn(0, -fold * .35, -outwards * sign * .25), 4.0 * size, 2.7 * size, 2.8 * size, Ear);
                }
                break;
            }
            case EarKind.LionCurled:
            {
                // Reference sheet Shisa: cute round-topped lion-dog guardian ears sitting neatly on upper corners!
                double ex = 15.8 + Math.Sin(outwards) * 2.4;
                double ey = 16.6 + (Math.Cos(fold) - 1) * 2.4;
                double ez = 0.2 - Math.Sin(fold) * 2.4;
                V baseE = head + face.Project(ex * sign, ey, ez) * size;
                Oval(baseE, face.Turn(0, -fold * .45, (-0.24 - outwards * .35) * sign), 5.6 * size, 4.6 * size, 3.8 * size, Ear);
                break;
            }
            case EarKind.CrabClaw:
            {
                // Reference sheet Furuhonya (Kani-chan): plump rounded mitten-like pink crab pincers (NOT skinny deer antlers!)
                double bx = 15.6 + Math.Sin(outwards) * 2.4;
                double by = 18.2 + (Math.Cos(fold) - 1) * 2.4;
                double bz = -0.2 - Math.Sin(fold) * 2.4;
                // Plump main crab-claw body
                V clawMain = head + face.Project((bx + 1.4) * sign, by + 2.0, bz) * size;
                Oval(clawMain, face.Turn(0, -fold * .4, -0.34 * sign), 5.8 * size, 6.2 * size, 3.8 * size, Ear);
                // Rounded outer pincer tip curving gently inward
                V tipOut = head + face.Project((bx + 3.4) * sign, by + 6.4, bz) * size;
                Oval(tipOut, face.Turn(0, -fold * .4, 0.22 * sign), 3.4 * size, 4.1 * size, 3.1 * size, Ear);
                // Smaller rounded inner thumb lobe leaving a neat crisp crab-pincer V-notch!
                V tipIn = head + face.Project((bx - 2.4) * sign, by + 5.6, bz) * size;
                Oval(tipIn, face.Turn(0, -fold * .4, -0.28 * sign), 2.8 * size, 3.5 * size, 2.9 * size, Ear);
                break;
            }
            case EarKind.DogFloppy:
            {
                for (int n = 0; n <= 12; n++)
                {
                    double u = n / 12.0;
                    double dropY = 9.0 - u * 18.5;
                    double outX = 16.5 + Math.Sin(u * Math.PI * .78) * 4.4 + Math.Sin(outwards) * u * 5.5;
                    double fwdZ = 1.6 - u * 2.2 - Math.Sin(fold) * u * 4.5;
                    double r = size * (4.6 + 2.4 * Math.Sin(u * Math.PI * .85));
                    V origin = head + face.Project(outX * sign, dropY, fwdZ) * size;
                    Oval(origin, face.Turn(0, -fold * .3, -outwards * sign * .3), r * .72, r * 1.15, r * .94, Ear);
                }
                break;
            }
        }
    }

    void BuildTail()
    {
        switch (spec.Tail)
        {
            case TailKind.TinyPom:
            {
                V tpos = tail[5];
                Round(tpos, 4.8, Tail + 10);
                break;
            }
            case TailKind.PomPom:
            {
                V tpos = tail[6];
                double r = coat == Characters.Snowball ? 9.8 : coat == Characters.Com ? 7.8 : 6.6;
                Round(tpos, r, Tail + 10);
                for (int k = 0; k < 5; k++)
                {
                    double ang = k * Ease.Tau / 5.0 + .3;
                    V puff = tpos + body.Project(Math.Cos(ang) * 3.0, Math.Sin(ang) * 2.6, -1.5);
                    Round(puff, r * .68, Tail + 10);
                }
                break;
            }
            case TailKind.ShisaCoil:
            {
                V root = tail[3];
                for (int k = 0; k <= 10; k++)
                {
                    double u = k / 10.0;
                    double ang = u * 4.7 - 0.6;
                    double rad = 6.2 * (1.0 - .52 * u);
                    V sp = root + body.Project(Math.Cos(ang) * rad + 2.8, Math.Sin(ang) * rad + 5.0, -3.5 - u * 2.5);
                    Round(sp, 3.6 - 0.8 * u, Acc);
                }
                break;
            }
            case TailKind.HachiwareTail:
            {
                for (int i = 0; i <= Segments; i++)
                    Round(tail[i], 3.5 - 1.3 * Math.Pow((double)i / Segments, .85), Tail + i);
                break;
            }
            case TailKind.SquirrelHuge:
            {
                // Momonga's lush fan-like sky-blue tail flanking viewer-right cheek/hip!
                for (int i = 0; i <= Segments; i++)
                {
                    double u = (double)i / Segments;
                    double r = 5.8 + 8.8 * Math.Sin(Math.Pow(u, .64) * Math.PI * .94);
                    Round(tail[i], r, Tail + i);
                }
                break;
            }
            case TailKind.FoxFluffy:
            {
                for (int i = 0; i <= Segments; i++)
                {
                    double u = (double)i / Segments;
                    double r = 5.0 + 6.4 * Math.Sin(Math.Pow(u, .70) * Math.PI) * (1.0 - .18 * u);
                    if (r < 2.6) r = 2.6;
                    Round(tail[i], r, Tail + i);
                }
                break;
            }
            case TailKind.ShortWag:
            {
                for (int i = 0; i <= Segments; i++)
                {
                    double u = (double)i / Segments;
                    Round(tail[i], 3.8 - 1.6 * Math.Pow(u, .85), Tail + i);
                }
                break;
            }
            default:
            {
                for (int i = 0; i <= Segments; i++)
                    Round(tail[i], 4.55 - 2.72 * Math.Pow((double)i / Segments, .9), Tail + i);
                break;
            }
        }
    }

    void BuildAccessories()
    {
        double size = headSize;
        switch (spec.Accessory)
        {
            case AccKind.SantaHat:
            {
                double tilt = Math.Sin(beat * 2.2) * 2.0;
                for (int k = 0; k < 12; k++)
                {
                    double a = k * Ease.Tau / 12.0;
                    V rimPt = head + face.Project(10.6 * Math.Cos(a), 15.8, 9.6 * Math.Sin(a) + 0.4) * size;
                    Ball(rimPt, (float)(3.6 * size), Acc2);
                }
                V c0 = head + face.Project(0, 18.2, -0.4) * size;
                V c1 = head + face.Project(2.5, 29.8, -3.5) * size;
                V c2 = head + face.Project(13.5 + tilt, 31.2, -7.8) * size;
                for (int k = 0; k <= 8; k++)
                {
                    double u = k / 8.0;
                    Ball(V.Mix(c0, c1, u), (float)((9.2 - 4.4 * u) * size), Acc);
                }
                for (int k = 1; k <= 5; k++)
                {
                    double u = k / 5.0;
                    Ball(V.Mix(c1, c2, u), (float)((4.8 - 2.3 * u) * size), Acc);
                }
                V pom = head + face.Project(16.8 + tilt, 27.6, -8.5) * size;
                Ball(pom, (float)(4.4 * size), Acc2);
                break;
            }
            case AccKind.TuxedoBow:
            {
                V neckBase = V.Mix(chest, head, .40);
                for (int k = 0; k < 14; k++)
                {
                    double ang = k * Ease.Tau / 14.0;
                    V pt = neckBase + body.Project(14.6 * Math.Cos(ang), -2.2, 13.8 * Math.Sin(ang));
                    Ball(pt, 2.8f, Acc);
                }
                V bowCenter = neckBase + body.Project(0, -4.4, 16.8);
                Ball(bowCenter, 3.1f, Acc);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    V wing = bowCenter + body.Project(sign * 6.8, .3, -0.6);
                    Oval(wing, body.Turn(0, 0, sign * .22), 6.0, 4.4, 3.2, Acc);
                }
                break;
            }
            case AccKind.SnowballCheeks:
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    V cheek = head + face.Project(13.8 * sign, -6.5, 4.4) * size;
                    Oval(cheek, face.Turn(0, 0, sign * -.16), 12.2 * size, 10.0 * size, 11.4 * size, Skull);
                }
                V muzzlePuff = head + face.Project(0, -6.6, 13.2) * size;
                Oval(muzzlePuff, face, 9.6 * size, 6.4 * size, 7.2 * size, Skull);
                break;
            }
            case AccKind.MomongaCheeks:
            {
                // Reference sheet Momonga: 3 soft delicate cheek fluff ticks on both sides (never jagged spikes!)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    double[] yVals = { -4.4, -0.4, 3.6 };
                    double[] xVals = { 22.0, 23.2, 21.8 };
                    double[] tilts = { -0.22, 0.0, 0.22 };
                    for (int k = 0; k < 3; k++)
                    {
                        V tuft = head + face.Project(xVals[k] * sign, yVals[k], 0.8 - k * .2) * size;
                        Oval(tuft, face.Turn(0, 0, sign * tilts[k]), 3.5 * size, 2.1 * size, 3.0 * size, Skull);
                    }
                }
                break;
            }
            case AccKind.ShisaMane:
            {
                // Reference sheet Shisa: 5 distinct curly caramel mane scallops framing BOTH cheeks!
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    for (int k = 0; k < 5; k++)
                    {
                        double u = k / 4.0;
                        double yOff = -11.5 + u * 23.0;
                        double xOff = 22.4 + Math.Sin(u * Math.PI) * 5.6 + (k % 2 == 0 ? 1.2 : -0.4);
                        double zOff = -0.6 - Math.Abs(u - .5) * 2.2 + (k % 2 == 0 ? 1.0 : -0.8);
                        V lobe = head + face.Project(xOff * sign, yOff, zOff) * size;
                        Oval(lobe, face.Turn(0, 0, sign * (u - .5) * .55), 5.6 * size, 3.8 * size, 4.6 * size, (k % 2 == 0) ? Acc : Acc2);
                    }
                }
                break;
            }
            case AccKind.RakkoCapeSword:
            {
                // Reference sheet Rakko:
                // 1) Delicate fluffy otter fur ticks around crown & cheeks!
                for (int k = 0; k < 9; k++)
                {
                    double ang = -1.18 + k * (2.36 / 8.0);
                    V furTip = head + face.Project(Math.Sin(ang) * 24.0, Math.Cos(ang) * 20.5, 0.5) * size;
                    Ball(furTip, (float)(2.1 * size), Skull);
                }
                // 2) Clean snug wrapped white warrior scarf-cape across mid-torso (NO wide flat pancake wings!)
                V waistWrap = V.Mix(hips, chest, .42);
                for (int k = 0; k < 20; k++)
                {
                    double ang = k * Ease.Tau / 20.0;
                    V pt = waistWrap + body.Project(23.2 * Math.Cos(ang), 1.0, 18.8 * Math.Sin(ang));
                    Ball(pt, 4.8f, Acc);
                }
                // Neat subtle triangular cape hem corners right beside the dark-brown otter feet
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        double u = k / 2.0;
                        V hem = waistWrap + body.Project(sign * (21.5 + u * 4.2), -3.5 - u * 6.2, -1.5 - u * 2.2);
                        Ball(hem, (float)(4.4 - u * .6), Acc);
                    }
                }
                // Neat back cape drape
                for (int row = 0; row < 3; row++)
                {
                    double u = row / 2.0;
                    V spinePt = V.Mix(waistWrap, hips, u) + body.Transform(back) * (15.5 + u * 2.8);
                    for (int s = -2; s <= 2; s++)
                    {
                        V cp = spinePt + body.Transform(across) * (s * (5.6 + u * 1.4));
                        Ball(cp, (float)(4.6 + u * .4), Acc);
                    }
                }
                // 3) Crisp diagonal wrapped warrior sword hilt protruding neatly viewer-left right above the white wrap!
                V hiltBase = waistWrap + body.Project(-20.5, 2.5, -1.5);
                V hiltTip = waistWrap + body.Project(-30.5, 11.2, 1.5);
                for (int k = 0; k <= 8; k++)
                {
                    double u = k / 8.0;
                    V sp = V.Mix(hiltBase, hiltTip, u);
                    Ball(sp, (float)(u > .85 ? 2.8 : 2.3), Acc3);
                }
                // Small crisp crossguard just above the cape wrap
                V guard = V.Mix(hiltBase, hiltTip, .28);
                V sDir = (hiltTip - hiltBase).Unit(V.Y);
                V gSide = sDir.Cross(body.nose).Unit(body.up);
                for (int g = -2; g <= 2; g++)
                    Ball(guard + gSide * (g * 2.0), 2.1f, Acc3);
                // Scabbard diagonal on back
                V scabEnd = hips + body.Project(14.0, -4.0, -17.5);
                for (int k = 0; k <= 8; k++)
                {
                    double u = k / 8.0;
                    Ball(V.Mix(scabEnd, hiltBase, u), 2.9f, Acc2);
                }
                break;
            }
            case AccKind.ComScarf:
            {
                V neckBase = V.Mix(chest, head, .38);
                for (int k = 0; k < 14; k++)
                {
                    double ang = k * Ease.Tau / 14.0;
                    V pt = neckBase + body.Project(15.4 * Math.Cos(ang), -2.4, 14.2 * Math.Sin(ang));
                    Ball(pt, 4.3f, Acc);
                }
                V tailStart = neckBase + body.Project(1.0, -4.2, 15.8);
                for (int k = 1; k <= 5; k++)
                {
                    double u = k / 5.0;
                    V tp = tailStart + body.Project(Math.Sin(beat * 2.8 + u) * 0.8, -u * 12.0, u * 1.2);
                    Ball(tp, (float)(3.8 - u * .4), Acc);
                }
                break;
            }
            case AccKind.DauCollar:
            {
                V neckBase = V.Mix(chest, head, .40);
                for (int k = 0; k < 14; k++)
                {
                    double ang = k * Ease.Tau / 14.0;
                    V pt = neckBase + body.Project(14.8 * Math.Cos(ang), -2.6, 14.0 * Math.Sin(ang));
                    Ball(pt, 3.5f, Acc);
                }
                V tag = neckBase + body.Project(0, -6.2, 16.8);
                Ball(tag, 4.2f, Acc2);
                break;
            }
            case AccKind.KhoaiBow:
            {
                V neckBase = V.Mix(chest, head, .40);
                for (int k = 0; k < 14; k++)
                {
                    double ang = k * Ease.Tau / 14.0;
                    V pt = neckBase + body.Project(14.4 * Math.Cos(ang), -2.8, 13.8 * Math.Sin(ang));
                    Ball(pt, 2.3f, Acc2);
                }
                V bowCenter = neckBase + body.Project(0, -5.0, 17.0);
                Ball(bowCenter, 3.6f, Acc2);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    V wing = bowCenter + body.Project(sign * 7.2, .4, -0.6);
                    Oval(wing, body.Turn(0, 0, sign * .16), 6.2, 4.6, 3.6, Acc);
                }
                break;
            }
        }
    }

    void Build()
    {
        BuildTail();
        Spine();
        for (int leg = 0; leg < 4; leg++) DrawLeg(leg);

        double sit = Ease.Ramp(p.hips.y, 18, 14) * Ease.Ramp(Math.Abs(p.roll), .6, .15);
        if (sit > 0 && spec.Body != BodyArchetype.Chibi)
        {
            for (int i = 0; i < 4; i++)
            {
                double press = sit * Ease.Ramp(p.Foot(i).y, 14, 1);
                if (press < .04) continue;
                for (int j = i + 1; j < 4; j++)
                {
                    if (p.Foot(j).y > 4) continue;
                    for (int k = 1; k <= 5; k++)
                        Round(V.Mix(paws[i], paws[j], k / 6.0) - V.Z * 9, 6.9 * press, Trunk);
                }
                if (i < 2 && stand > .05)
                    for (int k = 1; k <= 6; k++)
                        Round(V.Mix(paws[i], chest, k / 7.0) - V.Z * 8, press * stand * (7 + .79 * k), Trunk);
            }
        }

        double headRx, headRy, headRz;
        HeadDims(out headRx, out headRy, out headRz);
        Oval(head, face, headRx * headSize, headRy * headSize, headRz * headSize, Skull);
        Ears(-1);
        Ears(1);
        BuildAccessories();

        yarnRadius = 0;
        if (p.stretch > .06)
        {
            yarnRadius = 10.2 * Ease.Ramp(p.stretch, .06, .42);
            yarnPos = Place(new V(0, yarnRadius + .2, 43.2));
            double floorLift = yarnRadius - yarnPos.Dot(Axes.Camera.up) + p.offset.y;
            if (floorLift > 0) yarnPos += Axes.Camera.up * floorLift;
            Ball(yarnPos, (float)yarnRadius, Yarn);
        }
    }

    public void DrawBones(Graphics g)
    {
        double ex0 = 10.5, ey0 = 13.0, ex1 = 12.5, ey1 = 28.0;
        switch (spec.Ears)
        {
            case EarKind.FoxTall:       ex0 = 11.0; ey0 = 13.0; ex1 = 13.0; ey1 = 33.5; break;
            case EarKind.HachiwareCat:  ex0 = 12.6; ey0 = 15.5; ex1 = 15.8; ey1 = 28.0; break;
            case EarKind.ChiikawaRound: ex0 = 13.0; ey0 = 16.2; ex1 = 14.8; ey1 = 22.8; break;
            case EarKind.UsagiBunny:    ex0 = 4.9;  ey0 = 16.8; ex1 = 5.7;  ey1 = 41.0; break;
            case EarKind.SnowballEars:  ex0 = 6.5;  ey0 = 15.5; ex1 = 22.5; ey1 = 44.0; break;
            case EarKind.BunnyTall:     ex0 = 7.4;  ey0 = 14.5; ex1 = 8.4;  ey1 = 36.5; break;
            case EarKind.BunnyCurve:    ex0 = 7.6;  ey0 = 14.5; ex1 = 10.2; ey1 = 38.5; break;
            case EarKind.RoundSmall:    ex0 = 11.5; ey0 = 13.0; ex1 = 15.0; ey1 = 19.0; break;
            case EarKind.SquirrelTall:  ex0 = 14.0; ey0 = 14.0; ex1 = 18.0; ey1 = 27.5; break;
            case EarKind.SideTiny:      ex0 = 18.0; ey0 = 8.5;  ex1 = 23.5; ey1 = 9.5;  break;
            case EarKind.LionCurled:    ex0 = 13.8; ey0 = 16.0; ex1 = 19.6; ey1 = 19.8; break;
            case EarKind.CrabClaw:      ex0 = 14.0; ey0 = 16.0; ex1 = 19.5; ey1 = 25.0; break;
            case EarKind.DogFloppy:     ex0 = 15.5; ey0 = 8.5;  ex1 = 19.5; ey1 = -8.0; break;
        }
        boneSpineBuf[0] = hips; boneSpineBuf[1] = Place(spine); boneSpineBuf[2] = chest; boneSpineBuf[3] = head;
        DrawBoneChain(g, boneSpineBuf, 4, Color.FromArgb(230, 229, 180, 55));

        boneEarBuf[0] = head;
        boneEarBuf[1] = head + face.Project(ex0, ey0, -1.0) * headSize;
        boneEarBuf[2] = head + face.Project(ex1, ey1, -1.8) * headSize;
        DrawBoneChain(g, boneEarBuf, 3, Color.FromArgb(230, 98, 208, 140));

        boneEarBuf[1] = head + face.Project(-ex0, ey0, -1.0) * headSize;
        boneEarBuf[2] = head + face.Project(-ex1, ey1, -1.8) * headSize;
        DrawBoneChain(g, boneEarBuf, 3, Color.FromArgb(230, 98, 208, 140));

        for (int i = 0; i < 4; i++)
        {
            Color lc = (i % 2 == 0) ? Color.FromArgb(230, 232, 83, 107) : Color.FromArgb(230, 79, 179, 224);
            boneLegBuf[0] = mounts[i]; boneLegBuf[1] = knees[i]; boneLegBuf[2] = paws[i];
            DrawBoneChain(g, boneLegBuf, 3, lc);
        }

        int tc = 0;
        boneTailBuf[tc++] = hips;
        if (spec.Tail == TailKind.PomPom || spec.Tail == TailKind.TinyPom || spec.Tail == TailKind.ShisaCoil)
        {
            boneTailBuf[tc++] = tail[0];
            boneTailBuf[tc++] = tail[5];
        }
        else
        {
            for (int i = 0; i <= Segments && tc < boneTailBuf.Length - 1; i += 4)
                boneTailBuf[tc++] = tail[i];
            boneTailBuf[tc++] = tail[Segments];
        }
        DrawBoneChain(g, boneTailBuf, tc, Color.FromArgb(230, 154, 107, 232));
    }

    void DrawBoneChain(Graphics g, V[] pts, int count, Color col)
    {
        if (count < 2) return;
        using (var halo = new Pen(Color.FromArgb(140, 20, 18, 24), 3.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        using (var pen = new Pen(col, 1.55f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            for (int i = 0; i < count; i++)
                boneScreenBuf[i] = new PointF((float)pts[i].x, (float)pts[i].y);
            for (int i = 0; i < count - 1; i++)
            {
                g.DrawLine(halo, boneScreenBuf[i], boneScreenBuf[i + 1]);
                g.DrawLine(pen, boneScreenBuf[i], boneScreenBuf[i + 1]);
            }
            for (int i = 0; i < count; i++)
            {
                float bx = boneScreenBuf[i].X, by = boneScreenBuf[i].Y;
                g.FillEllipse(Brushes.White, bx - 2.1f, by - 2.1f, 4.2f, 4.2f);
                g.DrawEllipse(pen, bx - 2.1f, by - 2.1f, 4.2f, 4.2f);
            }
        }
    }

    public void Draw(Graphics g, int id, Posture pose, double clock, bool showBones = false)
    {
        p = pose;
        coat = id; beat = clock;
        Clear();
        Solve();
        Palette();
        Build();
        Shadow(g);
        Paint(g);
        Accents(g);
        if (showBones) DrawBones(g);
    }
}
