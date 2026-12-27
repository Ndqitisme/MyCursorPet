using System;
using System.Drawing;
using System.Drawing.Drawing2D;

// Joint targets, inverse kinematics and continuous 3D silhouette builder.
// High-detail canon-accurate 3D character sculpting for all 30 characters:
// - 8 Cats + Santa Paws
// - 8 Official Nagano Chiikawa upright marshmallow-chibi characters
// - 8 Illumination The Secret Life of Pets ("Dang Cap Thu Cung") characters
// - 6 Elemental Superheroes with wind-driven billowing 3D capes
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
        switch (spec.Body)
        {
            case BodyArchetype.Chibi:
                if (coat == Characters.Usagi) { rx = 23.6; ry = 19.8; rz = 19.6; }
                else if (coat == Characters.Kurimanju) { rx = 23.8; ry = 19.4; rz = 19.6; }
                else if (coat == Characters.Rakko) { rx = 24.0; ry = 20.2; rz = 20.2; }
                else { rx = 24.4; ry = 19.8; rz = 19.8; }
                return;
            case BodyArchetype.Snowball:
                // Smooth narrow Illumination bunny cranium flaring seamlessly into pear cheeks!
                rx = 16.6; ry = 18.4; rz = 16.8; return;
            case BodyArchetype.Terrier:
                rx = 17.8; ry = 17.2; rz = 17.6; return;
            case BodyArchetype.ShaggyGiant:
                rx = 22.8; ry = 20.2; rz = 20.6; return;
            case BodyArchetype.PomFluff:
                rx = 20.6; ry = 18.8; rz = 18.4; return;
            case BodyArchetype.FatCat:
                rx = 20.8; ry = 16.4; rz = 17.2; return;
            case BodyArchetype.PugCompact:
                rx = 21.2; ry = 18.4; rz = 16.2; return;
            case BodyArchetype.DachshundLong:
                rx = 15.8; ry = 15.2; rz = 17.4; return;
            case BodyArchetype.GuineaPig:
                rx = 19.6; ry = 16.8; rz = 18.8; return;
            default:
                rx = 20.8; ry = 16.0; rz = 17.2; return;
        }
    }

    void CompactJoints(out V mHips, out V mChest, out V mHead)
    {
        switch (spec.Body)
        {
            case BodyArchetype.Chibi:
                // True upright Nagano marshmallow-chibi posture (no diagonal forward potato tilt at 90°!)
                mHips  = new V(p.hips.x * .68, Math.Max(12.4, p.hips.y * .68), p.hips.z * .08 - 0.8);
                mChest = new V(p.chest.x * .74, Math.Max(18.8, p.chest.y * .94), p.chest.z * .09 + 0.6);
                mHead  = new V(p.head.x * .82, Math.Max(26.6, p.head.y * .93), p.head.z * .08 + 0.8);
                return;
            case BodyArchetype.Snowball:
                // Compact roly-poly semi-upright Illumination dwarf rabbit stance!
                mHips  = new V(p.hips.x * .84, Math.Max(12.8, p.hips.y * .66), p.hips.z * .42 - 2.2);
                mChest = new V(p.chest.x * .88, Math.Max(20.6, p.chest.y * .86), p.chest.z * .36 + 1.8);
                mHead  = new V(p.head.x * .92, Math.Max(31.8, p.head.y * .92), p.head.z * .34 + 2.2);
                return;
            case BodyArchetype.Terrier:
                mHips  = new V(p.hips.x, p.hips.y * .92, p.hips.z * .84);
                mChest = new V(p.chest.x, p.chest.y * .96, p.chest.z * .86);
                mHead  = new V(p.head.x, p.head.y * .96, p.head.z * .86);
                return;
            case BodyArchetype.ShaggyGiant:
                mHips  = new V(p.hips.x, p.hips.y * 1.02, p.hips.z * .98);
                mChest = new V(p.chest.x, p.chest.y * 1.05, p.chest.z * 1.00);
                mHead  = new V(p.head.x, p.head.y * .99, p.head.z * .98);
                return;
            case BodyArchetype.PomFluff:
                mHips  = new V(p.hips.x, p.hips.y * .84, p.hips.z * .66);
                mChest = new V(p.chest.x, p.chest.y * .88, p.chest.z * .68);
                mHead  = new V(p.head.x, p.head.y * .90, p.head.z * .68);
                return;
            case BodyArchetype.FatCat:
                mHips  = new V(p.hips.x, p.hips.y * .90, p.hips.z * .92);
                mChest = new V(p.chest.x, p.chest.y * .92, p.chest.z * .90);
                mHead  = new V(p.head.x, p.head.y * .93, p.head.z * .88);
                return;
            case BodyArchetype.PugCompact:
                mHips  = new V(p.hips.x, p.hips.y * .84, p.hips.z * .72);
                mChest = new V(p.chest.x, p.chest.y * .88, p.chest.z * .74);
                mHead  = new V(p.head.x, p.head.y * .88, p.head.z * .74);
                return;
            case BodyArchetype.DachshundLong:
                // Authentic long low-rider Dachshund body with proud alert head height!
                mHips  = new V(p.hips.x, Math.Max(11.0, p.hips.y * .64), p.hips.z * 1.42 - 1.5);
                mChest = new V(p.chest.x, Math.Max(12.4, p.chest.y * .68), p.chest.z * 1.36 + 2.5);
                mHead  = new V(p.head.x, Math.Max(25.2, p.head.y * .84), p.head.z * 1.26 + 3.5);
                return;
            case BodyArchetype.GuineaPig:
                // Low ground-hugging neckless roly-poly guinea pig potato!
                mHips  = new V(p.hips.x * .85, Math.Max(9.8, p.hips.y * .48), p.hips.z * .70);
                mChest = new V(p.chest.x * .85, Math.Max(11.2, p.chest.y * .52), p.chest.z * .68);
                mHead  = new V(p.head.x * .88, Math.Max(15.2, p.head.y * .56), p.head.z * .68);
                return;
            default:
                mHips = p.hips;
                mChest = p.chest;
                mHead = p.head;
                return;
        }
    }

    void Solve()
    {
        spec = Characters.Get(coat);
        bool isChibi = spec.Body == BodyArchetype.Chibi;
        bool isSnowball = spec.Body == BodyArchetype.Snowball;
        bool isGuinea = spec.Body == BodyArchetype.GuineaPig;
        bool isDachshund = spec.Body == BodyArchetype.DachshundLong;
        bool isBear = spec.Body == BodyArchetype.Bear || spec.Body == BodyArchetype.ShaggyGiant;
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
        double floorMin = isGuinea ? (5.2 + 3.8 * rolled)
                        : isChibi ? (7.0 + 4.5 * rolled)
                        : isDachshund ? (6.4 + 4.5 * rolled)
                        : (8.0 + 5.4 * rolled);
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
        spine = V.Mix(mHips, mChest, .5) + back * (isChibi ? arch * .20 : isDachshund ? arch * .25 : arch);
        face = body.Turn(p.look.x, p.look.y, p.look.z);

        double baseHeadScale = isChibi ? 1.15
                             : isSnowball ? 1.18
                             : spec.Body == BodyArchetype.FatCat ? 0.93
                             : isDachshund ? 0.98
                             : isGuinea ? 1.08
                             : spec.Body == BodyArchetype.PomFluff ? 1.10
                             : spec.Body == BodyArchetype.PugCompact ? 1.10
                             : isBear ? 1.14
                             : isBunny ? 1.08
                             : 1.045;
        headSize = baseHeadScale + .013 * p.spark;
        double neckMix = isChibi ? .83
                       : isSnowball ? .88
                       : isGuinea ? .74
                       : spec.Body == BodyArchetype.PugCompact ? .76
                       : .85;
        head = Place(V.Mix(mChest, mHead, neckMix));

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
            V rawFoot = p.Foot(i);
            if (front)
            {
                bool activeArm = rawFoot.y > 6.5 || p.stretch > .15;
                // Slightly forward-mounted stubby arms so they silhouette clearly at 0°, 90°, AND 180°!
                V shoulder = mChest + across * (sign * 16.4) + V.Y * (-1.4) + flat * 4.4;
                V restHand = mChest + across * (sign * 19.6) + V.Y * (-8.8) + flat * (7.8 + rawFoot.z * .16);
                V activeTarget = new V(rawFoot.x * .95, Math.Max(11.0, rawFoot.y * .82), rawFoot.z * .78);
                V target = activeArm ? V.Mix(restHand, activeTarget, Ease.Ramp(rawFoot.y + p.stretch * 20, 5, 16)) : restHand;
                V mid = V.Mix(shoulder, target, .5) + across * (sign * 2.0) + flat * 1.8;
                mounts[i] = Place(shoulder);
                knees[i] = Place(mid);
                paws[i] = Place(target);
            }
            else
            {
                V hipMount = mHips + across * (sign * 10.6) + V.Y * (-2.8);
                double stepZ = Ease.Bound((rawFoot.z + 17.0) * .36, -8.0, 9.0);
                double stepX = Ease.Bound((rawFoot.x - sign * 8.0) * .25, -3.2, 3.2);
                double liftY = Math.Max(0, rawFoot.y * .65);
                V footTarget = new V(sign * 11.0 + stepX, liftY + 2.0, stepZ);
                V mid = V.Mix(hipMount, footTarget, .5) + flat * 1.2;
                mounts[i] = Place(hipMount);
                knees[i] = Place(mid);
                paws[i] = Place(footTarget);
            }
            return;
        }

        if (isSnowball)
        {
            V raw = p.Foot(i);
            if (front)
            {
                // Snowball's cute short prizefighter bunny arms tucked visibly on his chest + V-splayed hopper feet!
                bool activeArm = raw.y > 5.5 || p.stretch > .10 || p.slapL > .02 || p.slapR > .02;
                V shoulder = mChest + across * (sign * 9.8) + V.Y * (-2.2) + flat * 6.0;
                V restPaw = new V(sign * 8.4, Math.Max(6.4, mChest.y - 10.6), mChest.z + 11.4 + (raw.z - 17.0) * .28);
                V activePaw = raw + V.Y * 4.2;
                double reachMix = activeArm ? Ease.Ramp(raw.y + p.stretch * 22 + (p.slapL + p.slapR) * 18, 3.5, 13.0) : 0.0;
                V tgt = V.Mix(restPaw, activePaw, reachMix);
                V mid = (shoulder + tgt) * .5 + across * (sign * 2.8) + flat * 2.2;
                mounts[i] = Place(shoulder);
                knees[i] = Place(mid);
                paws[i] = Place(tgt);
            }
            else
            {
                // Plump rabbit haunches + wide V-splayed grounded hopper hind feet!
                V hipJoint = mHips + across * (sign * 11.4) + V.Y * (-3.6) + flat * 0.8;
                V footRaw = new V(sign * 11.8 + (raw.x - sign * 10.0) * .42, raw.y * .78, (raw.z + 17.0) * .50 - 8.2);
                V tgt = footRaw + V.Y * 3.4;
                V mid = (hipJoint + tgt) * .5 + flat * 3.6 + across * (sign * 2.2);
                mounts[i] = Place(hipJoint);
                knees[i] = Place(mid);
                paws[i] = Place(tgt);
            }
            return;
        }

        if (spec.Body == BodyArchetype.GuineaPig)
        {
            // Tiny low guinea-pig feet peeking right under the chubby potato belly!
            V raw = p.Foot(i);
            V mount = (front ? mChest : mHips) + across * (sign * (front ? 9.8 : 10.4)) + V.Y * (-4.4) + flat * (front ? 3.5 : -2.5);
            V tgt = new V(sign * (front ? 10.2 : 10.8), Math.Max(2.2, raw.y * .45 + 2.2), (front ? 10.5 : -10.5) + (raw.z - (front ? 17 : -17)) * .38);
            V mid = (mount + tgt) * .5 + flat * (front ? 1.0 : -0.8) + across * (sign * 1.0);
            mounts[i] = Place(mount);
            knees[i] = Place(mid);
            paws[i] = Place(tgt);
            return;
        }

        bool isDach = spec.Body == BodyArchetype.DachshundLong;
        bool isFat = spec.Body == BodyArchetype.FatCat;
        bool isGiant = spec.Body == BodyArchetype.ShaggyGiant;
        bool isPom = spec.Body == BodyArchetype.PomFluff;
        double baseW = isGiant ? 10.8 : isFat ? 8.2 : isPom ? 7.6 : isDach ? 7.6 : 8.6;
        double width = sign * ((front ? baseW : baseW + 0.6) + 2 * stand);
        double drop = isDach ? 3.6 : (front ? 5 + stand : 5 - 4 * stand);
        V joint = (front ? mChest : mHips) + flat * (front ? 1 + 9.5 * stand : 2.5 * stand)
            + across * (width * Math.Cos(twist) + drop * Math.Sin(twist))
            + V.Y * (width * Math.Sin(twist) - drop * Math.Cos(twist));
        V rawP = p.Foot(i);
        if (isDach && rawP.y < 10)
            rawP = new V(rawP.x * .86, rawP.y * .58, front ? (rawP.z * 1.28 + 2.5) : (rawP.z * 1.34 - 2.0));
        else if ((isPom || spec.Body == BodyArchetype.PugCompact) && rawP.y < 12)
            rawP = new V(rawP.x * .88, rawP.y * .80, rawP.z * .74);

        V tgtP = rawP + V.Y * (isDach ? 3.4 : isPom ? 3.8 : 4.6);
        V ray = tgtP - joint;
        V axis = ray.Unit(V.Y * (-1));
        double reach = ray.Length;
        double bone = isDach ? 6.8 : isPom ? 8.6 : spec.Body == BodyArchetype.PugCompact ? 8.8 : isGiant ? 12.2 : (front ? 10.5 : 11.5);
        double horizontal = axis.Dot(across);
        V bend = (flat * (front ? -1 : 1) + across * (sign * .29) + V.Y * ((front ? -1 : 1) * .75 * horizontal * horizontal))
            .Reject(axis).Unit(across * sign);
        double extension = Ease.Bound(reach / (bone * 1.97), 1, 1.8);
        double radius = bone * extension;
        double flex = Math.Sqrt(Math.Max(.01, radius * radius - .25 * reach * reach));
        mounts[i] = Place(joint);
        knees[i] = Place((joint + tgtP) * .5 + bend * flex);
        paws[i] = Place(tgtP);
    }

    void SolveTail(V flat, V mHips)
    {
        double heading = p.tailSide, rise = p.tailRise;
        if (spec.Tail == TailKind.SquirrelCloud)
        {
            heading += 1.22;
            rise = Ease.Mix(rise, 0.32, .80);
        }
        else if (spec.Tail == TailKind.HachiwareTail)
        {
            heading += 0.44;
            rise = Ease.Mix(rise, .28, .55);
        }
        else if (spec.Tail == TailKind.OtterTail)
        {
            heading += 0.16;
            rise = -0.22;
        }
        else if (spec.Tail == TailKind.ShisaCoil)
        {
            heading += 0.25;
            rise = .18;
        }
        else if (spec.Tail == TailKind.ShaggyBush)
        {
            // Duke's shaggy tail wags low & warm out to the side-back (NEVER poking above his crown at Front 0°!)
            heading += 0.56;
            rise = Ease.Mix(rise, -0.04, .88);
        }
        else if (spec.Tail == TailKind.ShortWag)
        {
            // Max, Buddy & Novahound: natural dog wag peeking cheerfully beside the hip (NEVER projecting behind crown in top-down camera!)
            heading += (coat == Characters.Buddy ? 0.96 : 0.48);
            rise = Ease.Mix(rise, coat == Characters.Buddy ? -0.10 : 0.16, .90);
        }
        else if (spec.Tail == TailKind.FoxFluffy)
        {
            heading += 0.28;
            rise = Ease.Mix(rise, .42, .40);
        }
        else if (spec.Tail == TailKind.PomCurl)
        {
            heading += 0.18;
            rise = 0.92;
        }
        else if (spec.Tail == TailKind.PugCurl)
        {
            rise = 0.88;
        }
        V course = across * Math.Sin(heading) - flat * Math.Cos(heading);
        V right = across * Math.Cos(heading) + flat * Math.Sin(heading);
        V aim = course * Math.Cos(rise) + V.Y * Math.Sin(rise);
        V up = V.Y * Math.Cos(rise) - course * Math.Sin(rise);
        V root = spec.Body == BodyArchetype.Chibi
            ? (mHips - flat * (spec.Tail == TailKind.SquirrelCloud ? 10.0 : 14.2)
                     + V.Y * (spec.Tail == TailKind.SquirrelCloud ? 0.5 : spec.Tail == TailKind.OtterTail ? -1.8 : 1.0)
                     + (spec.Tail == TailKind.SquirrelCloud ? across * 13.0 : new V()))
            : spec.Body == BodyArchetype.DachshundLong
            ? (mHips - flat * 10.5 + V.Y * 3.5)
            : (mHips - flat * (3 + 7 * stand) - forward * (9 + stand) + back * (3 * (1 - stand)));
        V point = Place(root);
        double floor = 4.55 + p.offset.y;
        double altitude = point.Dot(Axes.Camera.up);
        point += Axes.Camera.up * (p.ground * Math.Max(0, floor - altitude));
        tail[0] = point;

        double totalLen = spec.Tail == TailKind.None ? 0.0
                        : spec.Tail == TailKind.ChibiPom ? 7.5
                        : spec.Tail == TailKind.PomPom ? 10.5
                        : spec.Tail == TailKind.ShisaCoil ? 12.0
                        : spec.Tail == TailKind.PugCurl ? 15.0
                        : spec.Tail == TailKind.ShortWag ? (coat == Characters.Buddy ? 17.5 : 18.0)
                        : spec.Tail == TailKind.OtterTail ? 19.0
                        : spec.Tail == TailKind.HachiwareTail ? 26.0
                        : spec.Tail == TailKind.PomCurl ? 24.0
                        : spec.Tail == TailKind.SquirrelCloud ? 35.0
                        : spec.Tail == TailKind.ShaggyBush ? 34.0
                        : spec.Tail == TailKind.FoxFluffy ? 58.0
                        : 52.0;
        double step = totalLen / Segments;
        V flatMotion = body.Transform(aim).Reject(Axes.Camera.up).Unit(body.nose * (-1));
        for (int j = 1; j <= Segments; j++)
        {
            double u = (j - .5) / Segments;
            double baseBend = (spec.Tail == TailKind.ShaggyBush || spec.Tail == TailKind.ShortWag) ? p.bend * .14
                            : spec.Tail == TailKind.OtterTail ? -0.15
                            : p.bend;
            double upRate = (spec.Tail == TailKind.SquirrelCloud ? Math.Max(0.56, p.bend + .30)
                           : spec.Tail == TailKind.PomCurl ? 2.35
                           : spec.Tail == TailKind.PugCurl ? 2.6
                           : baseBend) / Segments;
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
            // Authentic Nagano pear-bean marshmallow torso: narrower shoulders below wide cheeks + round chubby belly!
            V torsoCenter = V.Mix(hips, chest, .46);
            double bRx = coat == Characters.Usagi ? 18.4 : coat == Characters.Kurimanju ? 19.2 : 19.0;
            double bRy = coat == Characters.Kurimanju ? 16.0 : 15.4;
            double bRz = 15.6;
            Oval(torsoCenter, body, bRx, bRy, bRz, Trunk);
            V neckJoin = V.Mix(chest, head, .44);
            Oval(neckJoin, body, bRx * .79, 11.4, bRz * .84, Trunk);
            Oval(hips + body.Transform(V.Y) * 0.6, body, bRx * .97, 12.2, bRz * .94, Trunk);
            return;
        }

        if (spec.Body == BodyArchetype.GuineaPig)
        {
            // Low-slung neckless roly-poly guinea-pig pill body hugging the ground!
            V pill = V.Mix(hips, chest, .48) - body.up * 1.2;
            Oval(pill, body, 20.4, 14.8, 23.6, Trunk);
            Oval(hips - body.nose * 4.2 - body.up * 0.8, body, 19.2, 13.8, 16.2, Trunk);
            Oval(V.Mix(chest, head, .48), body, 18.6, 15.0, 16.8, Trunk);
            return;
        }

        bool isSnowball = spec.Body == BodyArchetype.Snowball;
        bool isFatCat = spec.Body == BodyArchetype.FatCat;
        bool isDach = spec.Body == BodyArchetype.DachshundLong;
        bool isGiant = spec.Body == BodyArchetype.ShaggyGiant;
        bool isPom = spec.Body == BodyArchetype.PomFluff;
        bool isPug = spec.Body == BodyArchetype.PugCompact;
        bool isBear = spec.Body == BodyArchetype.Bear || isGiant;

        double width = isDach ? 0.96 : Ease.Bound(Math.Pow(29 / length, .25), .93, 1.13);
        double plump = isFatCat ? 1.34
                     : isPom ? 1.20
                     : isGiant ? 1.28
                     : isPug ? 1.16
                     : isDach ? 0.82
                     : isSnowball ? 1.14
                     : isBear ? 1.13 : 1.0;
        double rolled = Ease.Ramp(Math.Abs(p.roll), .45, 1.45);
        double ha = (14.75 + 4.2 * stand) * width * (isSnowball ? 1.20 : isFatCat ? 1.42 : plump);
        double waist = (14.55 + 4.55 * stand + 2.0 * rolled) * width * (isFatCat ? 1.50 : isSnowball ? 1.15 : plump);
        double shoulder = (14.65 + 1.75 * stand) * width * (isSnowball ? 0.92 : isFatCat ? 1.14 : plump);

        V mHips, mChest, mHead;
        CompactJoints(out mHips, out mChest, out mHead);
        V ctrl = Place(spine * 2 - (mHips + mChest) * .5);
        int spineSteps = isDach ? 22 : 14;
        for (int i = 0; i <= spineSteps; i++)
        {
            double t = i / (double)spineSteps;
            double r = Ease.Mix(Ease.Mix(ha, waist, t), Ease.Mix(waist, shoulder, t), t);
            Round(V.Quad(hips, ctrl, chest, t), r, Trunk);
        }

        if (isFatCat)
        {
            // Chloe's comically wide, heavy pear-shaped obese belly bulging clearly past her front legs at 0°, 90°, AND 180°!
            V fatBelly = V.Mix(hips, chest, .44) - body.up * 2.4;
            Oval(fatBelly, body, 27.8, 18.8, 22.8, Trunk);
            Oval(hips - body.up * 1.4, body, 25.2, 17.4, 19.4, Trunk);
        }
        else if (isSnowball)
        {
            // Snowball's roly-poly lower bunny belly + iconic 3D fluffy chest fur tuft beneath his chin!
            Oval(V.Mix(hips, chest, .36) - body.up * 1.2, body, 18.2, 15.6, 17.4, Trunk);
            V tuftMid = chest + body.Project(0, 1.4, 13.4);
            Oval(tuftMid, body.Turn(0, -0.25, 0), 7.4, 5.8, 5.6, Trunk);
            for (int s = -1; s <= 1; s += 2)
            {
                V sideTuft = chest + body.Project(s * 4.6, 2.4, 11.8);
                Oval(sideTuft, body.Turn(0, -0.18, s * 0.28), 5.6, 4.6, 4.8, Trunk);
            }
        }
        else if (isPom)
        {
            // Gidget's cloud-fluff Pomeranian chest & shoulder ruff (12 plush white fur puffs)!
            V ruffCenter = V.Mix(chest, head, .34);
            for (int k = 0; k < 12; k++)
            {
                double ang = k * Ease.Tau / 12.0;
                double frontBoost = Math.Max(0, Math.Sin(ang)) * 2.2;
                V rp = ruffCenter + body.Project((15.8 + frontBoost * .4) * Math.Cos(ang), -1.8 - frontBoost * .5, (14.8 + frontBoost) * Math.Sin(ang));
                Ball(rp, (float)(7.4 + (k % 2) * 0.8), Trunk);
            }
        }
        else if (isGiant)
        {
            // Duke's multi-layered shaggy shoulder, flank & chest fur tufts (leaving black collar + gold "D" tag clear above)!
            for (int s = -1; s <= 1; s += 2)
            {
                Oval(chest + body.Project(s * 16.4, -2.0, 4.2), body.Turn(0, 0, s * 0.28), 8.6, 9.8, 9.4, Trunk);
                Oval(chest + body.Project(s * 18.2, -5.8, 1.5), body.Turn(0, 0, s * 0.36), 6.2, 7.4, 7.2, Trunk);
                Oval(hips + body.Project(s * 15.6, 0.5, -3.5), body.Turn(0, 0, s * 0.24), 8.2, 9.0, 9.2, Trunk);
                Oval(hips + body.Project(s * 16.8, -3.6, -6.0), body.Turn(0, 0, s * 0.32), 5.8, 6.8, 6.8, Trunk);
            }
            Oval(chest + body.Project(0, -6.6, 13.4), body, 10.4, 6.8, 7.4, Trunk);
        }

        V neck = V.Mix(chest, head, .42) + body.Transform(forward) * (isPug ? 1.4 : 3.0);
        double neckEndR = isSnowball ? 11.4 : isPug ? 14.8 : isDach ? 10.4 : isGiant ? 14.6 : 11.0;
        for (int i = 1; i < 9; i++)
        {
            double t = i / 9.0;
            double nr = Ease.Mix(shoulder, neckEndR + 1.4 * stand, Math.Sqrt(t));
            Round(V.Quad(chest, neck, head, t), nr, Trunk);
        }
    }

    void DrawLeg(int i)
    {
        bool front = i < 2;
        bool isChibi = spec.Body == BodyArchetype.Chibi;
        if (isChibi)
        {
            V a = mounts[i], b = paws[i], mid = knees[i];
            double rRoot = front ? 4.6 : 5.1;
            double rMid = front ? 3.8 : 4.1;
            double rTip = front ? 3.2 : 3.4;
            int steps = 7;
            for (int j = 0; j <= steps; j++)
            {
                double t = (double)j / steps;
                double r = Ease.Mix(Ease.Mix(rRoot, rMid, t), Ease.Mix(rMid, rTip, t), t);
                int partId = t <= .15 ? Trunk : (front && t > .48) ? Tip + i : Leg + i;
                Ball(V.Quad(a, mid, b, t), (float)r, partId);
            }
            pawCenters[i] = b;
            pawAxes[i] = body;
            Ball(b, (float)(rTip * 1.06), Tip + i);
            return;
        }

        bool isSnowball = spec.Body == BodyArchetype.Snowball;
        if (isSnowball)
        {
            V anchorS = front ? chest : hips;
            V saS = V.Mix(mounts[i], anchorS, .25), sbS = paws[i];
            V hingeS = V.Mix(saS, sbS, .5) + (knees[i] - V.Mix(saS, sbS, .5)) * 1.45;
            double r0 = front ? 6.8 : 11.2;
            double r1 = front ? 4.8 : 6.8;
            double r2 = front ? 3.6 : 4.4;
            int stS = 9;
            for (int j = 0; j <= stS; j++)
            {
                double t = (double)j / stS;
                double r = Ease.Mix(Ease.Mix(r0, r1, t), Ease.Mix(r1, r2, t), t);
                Round(V.Quad(saS, hingeS, sbS, t), r, t <= .18 ? Trunk : (front && t > .55) ? Tip + i : Leg + i);
            }
            V aheadS = body.Transform(across.Cross(V.Y));
            V pathS = (sbS - knees[i]).Unit(body.nose);
            double splaySign = (i % 2 == 0) ? 1.0 : -1.0;
            V hopperDir = (aheadS + body.side * (splaySign * 0.24)).Unit(aheadS);
            V dirS = front
                ? V.Mix(aheadS, (pathS + aheadS * .85).Unit(aheadS), Ease.Ramp(p.Foot(i).y, 4, 15) * .85)
                : hopperDir;
            V xS = body.up.Cross(dirS).Unit(body.side);
            V yS = dirS.Cross(xS).Unit(body.up);
            Axes pfS = new Axes(xS, yS, dirS);
            V pcS = front ? (sbS + dirS * 1.4) : (sbS + dirS * 3.8 - body.up * .3);
            pawCenters[i] = pcS;
            pawAxes[i] = pfS;
            if (front)
                Oval(pcS, pfS, 4.2, 3.7, 5.2, Tip + i);
            else
                // Authentic long flat V-splayed Illumination rabbit hopper hind feet!
                Oval(pcS, pfS, 5.2, 3.7, 10.8, Tip + i);
            return;
        }

        V anchor = front ? chest : hips;
        V sa = V.Mix(mounts[i], anchor, .28), sb = paws[i];
        V hinge = V.Mix(sa, sb, .5) + (knees[i] - V.Mix(sa, sb, .5)) * 1.62;
        double scaleLimb = spec.Body == BodyArchetype.GuineaPig ? .48
                         : spec.Body == BodyArchetype.PomFluff ? .72
                         : spec.Body == BodyArchetype.DachshundLong ? .74
                         : spec.Body == BodyArchetype.FatCat ? .88
                         : spec.Body == BodyArchetype.PugCompact ? .86
                         : spec.Body == BodyArchetype.ShaggyGiant ? 1.22 : 1.0;
        double thigh = (front ? 11.5 + .7 * stand : 12.8 + 1.5 * stand) * scaleLimb;
        double elbow = (front ? 7.55 : 8.55 + 1.0 * stand) * scaleLimb;
        double ankle = 5.1 * scaleLimb;
        int nSteps = Math.Max(8, (int)((sb - sa).Length * .55));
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
        V pawCenter = sb + dir * (spec.Body == BodyArchetype.GuineaPig ? 1.1 : 1.8) - body.up * .2;
        Axes pawFrame = new Axes(x, y, dir);
        pawCenters[i] = pawCenter;
        pawAxes[i] = pawFrame;
        double pr = scaleLimb;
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
            case EarKind.SpitzPoint:
            {
                // Gidget's Pomeranian ears are smaller, wider-set cute triangles leaving room for her pink bow!
                bool isSpitz = spec.Ears == EarKind.SpitzPoint;
                double tall = spec.Ears == EarKind.FoxTall ? 1.24 : isSpitz ? 0.72 : 1.0;
                double baseX = isSpitz ? 13.0 : 12.25;
                double widthScale = isSpitz ? 0.80 : 1.0;
                for (int n = 0; n <= 20; n++)
                {
                    double u = n / 20.0;
                    double height = (19.65 * tall) - (27.8 * tall) * u, hinge = Math.Max(height, 0);
                    double fan = 1 - Math.Pow(1 - u, 1.72);
                    double radius = size * widthScale * (1.16 + 8.6 * Math.Pow(fan, .86));
                    double x = baseX - fan * (isSpitz ? 0.6 : 1.1) + hinge * Math.Sin(outwards);
                    double y = (isSpitz ? 13.4 : 12.8) + height + hinge * (Math.Cos(outwards) * Math.Cos(fold) - 1);
                    double z = -1.5 - hinge * Math.Sin(fold);
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold, -outwards * sign), radius, 1.4 + fan * 2.2, (1.45 + 8.55 * fan) * widthScale, Ear);
                }
                break;
            }
            case EarKind.HachiwareCat:
            {
                for (int n = 0; n <= 14; n++)
                {
                    double u = n / 14.0;
                    double h = (1.0 - u) * 12.6;
                    double fan = 1 - Math.Pow(1 - u, 1.55);
                    double rad = size * (2.20 + 6.4 * Math.Pow(fan, .85));
                    double x = 15.4 - fan * 2.6 + h * Math.Sin(outwards) * .55;
                    double y = 15.2 + h * Math.Cos(fold);
                    double z = -0.4 - h * Math.Sin(fold) * .55;
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .75, (-0.18 - outwards * .55) * sign), rad, 1.9 + fan * 2.2, 2.2 + 5.2 * fan, Ear);
                }
                break;
            }
            case EarKind.ChiikawaRound:
            {
                // Plump round hamster-like Nagano ears perched neatly on upper-outer corners!
                for (int n = 0; n <= 5; n++)
                {
                    double u = n / 5.0;
                    double h = u * 5.8;
                    double x = 15.4 + u * 0.9 + Math.Sin(outwards) * 2.2;
                    double y = 16.8 + h * Math.Cos(fold);
                    double z = -0.5 - h * Math.Sin(fold) * .45;
                    double r = size * (4.55 - 0.55 * u);
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .5, -outwards * sign * .4), r * .95, r * 1.05, r * .76, Ear);
                }
                break;
            }
            case EarKind.UsagiBunny:
            {
                for (int n = 0; n <= 16; n++)
                {
                    double u = n / 16.0;
                    double h = u * 25.0;
                    double x = 5.2 + u * 0.7 + Math.Sin(outwards) * h * .32;
                    double y = 16.6 + h * Math.Cos(fold);
                    double z = -0.4 - h * Math.Sin(fold) * .52;
                    double rSide = size * (3.85 + 1.05 * Math.Sin(u * Math.PI) * (1.0 - .10 * u));
                    double rDepth = size * (2.9 + 0.85 * Math.Sin(u * Math.PI));
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .75, -outwards * sign * .42), rSide, rSide * 1.12, rDepth, Ear);
                }
                break;
            }
            case EarKind.SnowballEars:
            {
                // Graceful V-splayed Illumination rabbit ears with natural S-curve & subtle playful tip asymmetry!
                double tipBend = sign == 1 ? 1.0 : 0.62;
                for (int n = 0; n <= 20; n++)
                {
                    double u = n / 20.0;
                    double h = u * 34.8;
                    double curlOut = Math.Pow(Math.Max(0, u - .44) / .56, 1.95) * (7.8 * tipBend);
                    double curlDrop = Math.Pow(Math.Max(0, u - .60) / .40, 2.05) * (3.8 * tipBend);
                    double x = 4.4 + u * 8.2 + curlOut + Math.Sin(outwards) * h * .32;
                    double y = 16.8 + h * Math.Cos(fold) - curlDrop;
                    double z = -0.6 - h * Math.Sin(fold) * .52 + u * u * 2.2;
                    double rSide = size * (3.5 + 2.15 * Math.Sin(u * Math.PI * .88) * (1.0 - .18 * u));
                    double rDepth = size * (3.1 + 1.15 * Math.Sin(u * Math.PI * .88));
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .7, (-0.18 - u * .36 * tipBend - outwards * .4) * sign), rSide, rSide * 1.12, rDepth, Ear);
                }
                break;
            }
            case EarKind.BunnyTall:
            {
                double baseX = 7.4, baseY = 14.5, earLen = 25.5;
                for (int n = 0; n <= 16; n++)
                {
                    double u = n / 16.0;
                    double h = u * earLen;
                    double sway = Math.Sin(outwards) * h * .42 + u * 1.4;
                    double fwd = -0.8 - h * Math.Sin(fold) * .62;
                    double x = baseX + sway;
                    double y = baseY + h * Math.Cos(fold);
                    double rSide = size * (3.7 + 1.3 * Math.Sin(u * Math.PI) * (1.0 - .20 * u));
                    double rDepth = size * (2.6 + 0.8 * Math.Sin(u * Math.PI));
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
                Oval(origin, face.Turn(0, -fold * .5, -outwards * sign * .4), 6.4 * size, 6.0 * size, 4.4 * size, Ear);
                break;
            }
            case EarKind.GuineaPetal:
            {
                // Norman's soft drooping petal guinea-pig ears on upper sides of head!
                double dx = 17.6 + Math.Sin(outwards) * 2.2;
                double dy = 11.2 + (Math.Cos(fold) - 1) * 2.2;
                double dz = 0.4 - Math.Sin(fold) * 2.2;
                V eBase = head + face.Project(dx * sign, dy, dz) * size;
                Oval(eBase, face.Turn(0, -fold * .4, -0.35 * sign), 4.6 * size, 5.2 * size, 3.2 * size, Ear);
                V eTip = head + face.Project((dx + 2.2) * sign, dy - 2.4, dz + 0.6) * size;
                Oval(eTip, face.Turn(0, -fold * .4, -0.55 * sign), 3.6 * size, 4.0 * size, 2.6 * size, Ear);
                break;
            }
            case EarKind.SquirrelCupped:
            {
                // Momonga's wide-set plump cupped flying-squirrel ears (not tall bunny loops!)
                for (int n = 0; n <= 8; n++)
                {
                    double u = n / 8.0;
                    double h = u * 9.4;
                    double x = 15.6 + Math.Sin(u * Math.PI) * 2.2 + h * Math.Sin(outwards) * .38;
                    double y = 14.8 + h * Math.Cos(fold);
                    double z = -0.4 - h * Math.Sin(fold) * .48;
                    double r = size * (4.7 + 1.1 * Math.Sin(u * Math.PI));
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .5, -outwards * sign * .35), r * .94, r * 1.04, r * .74, Ear);
                }
                break;
            }
            case EarKind.OtterRound:
            {
                double ex = 20.8 + Math.Sin(outwards) * 1.8;
                double ey = 13.4 + (Math.Cos(fold) - 1) * 1.8;
                double ez = 1.4 - Math.Sin(fold) * 1.8;
                V origin = head + face.Project(ex * sign, ey, ez) * size;
                Oval(origin, face.Turn(0, -fold * .35, -outwards * sign * .25), 4.0 * size, 3.8 * size, 3.4 * size, Ear);
                break;
            }
            case EarKind.KurimanjuNub:
            {
                double ex = 22.8 + Math.Sin(outwards) * 1.6;
                double ey = 10.2 + (Math.Cos(fold) - 1) * 1.6;
                double ez = -0.2 - Math.Sin(fold) * 1.6;
                V origin = head + face.Project(ex * sign, ey, ez) * size;
                Oval(origin, face.Turn(0, -fold * .35, -outwards * sign * .25), 4.0 * size, 2.7 * size, 2.8 * size, Ear);
                break;
            }
            case EarKind.LionCurled:
            {
                double ex = 16.0 + Math.Sin(outwards) * 2.4;
                double ey = 16.8 + (Math.Cos(fold) - 1) * 2.4;
                double ez = 0.2 - Math.Sin(fold) * 2.4;
                V baseE = head + face.Project(ex * sign, ey, ez) * size;
                Oval(baseE, face.Turn(0, -fold * .45, (-0.24 - outwards * .35) * sign), 5.8 * size, 4.8 * size, 4.0 * size, Ear);
                break;
            }
            case EarKind.CrabHeadbandClaw:
            {
                // Furuhonya's plump 3D crab pincers with a deep, unmistakable V-pincer gap even at small cursor sizes!
                double bx = 15.2 + Math.Sin(outwards) * 2.0;
                double by = 18.2 + (Math.Cos(fold) - 1) * 2.0;
                double bz = 1.4 - Math.Sin(fold) * 2.0;
                // Compact wrist base mounted on headband
                V clawBase = head + face.Project((bx + 0.6) * sign, by + 0.8, bz) * size;
                Oval(clawBase, face.Turn(0, -fold * .4, -0.25 * sign), 4.6 * size, 3.8 * size, 4.0 * size, Ear);
                // Plump curved outer pincer finger arching high & curving inward
                V outerMid = head + face.Project((bx + 4.0) * sign, by + 4.6, bz + 0.2) * size;
                Oval(outerMid, face.Turn(0, -fold * .4, -0.15 * sign), 3.4 * size, 4.6 * size, 3.8 * size, Ear);
                V outerTip = head + face.Project((bx + 2.6) * sign, by + 8.4, bz + 0.3) * size;
                Oval(outerTip, face.Turn(0, -fold * .4, 0.52 * sign), 2.8 * size, 3.8 * size, 3.4 * size, Ear);
                // Distinct inner thumb pincer separated by a crisp deep V-notch!
                V innerThumb = head + face.Project((bx - 2.8) * sign, by + 5.2, bz + 0.3) * size;
                Oval(innerThumb, face.Turn(0, -fold * .4, -0.45 * sign), 2.5 * size, 3.8 * size, 3.2 * size, Ear);
                break;
            }
            case EarKind.TerrierFold:
            {
                // Max's Jack Russell Terrier V-folded triangular ears dropping briskly forward at the temples!
                for (int n = 0; n <= 12; n++)
                {
                    double u = n / 12.0;
                    double upY = u < 0.42 ? 13.5 + u * 16.5 : 20.4 - (u - 0.42) * 19.5;
                    double outX = 11.2 + u * 7.6 + Math.Sin(outwards) * 2.8;
                    double fwdZ = u < 0.42 ? -0.4 + u * 3.0 : 0.86 + (u - 0.42) * 12.5;
                    double r = size * (4.8 - 1.4 * u);
                    V origin = head + face.Project(outX * sign, upY, fwdZ) * size;
                    Oval(origin, face.Turn(0, -fold * .35, -outwards * sign * .3), r * .95, r * .95, r * .78, Ear);
                }
                break;
            }
            case EarKind.PugButton:
            {
                // Mel's folded dark-velvet Pug button ears anchored seamlessly into the upper temples (zero gap at 90°!)
                for (int n = 0; n <= 10; n++)
                {
                    double u = n / 10.0;
                    double y = 14.8 - u * 10.8;
                    double x = 13.8 + Math.Sin(u * Math.PI * .75) * 5.6 + Math.Sin(outwards) * 2.0;
                    double z = 0.8 + u * 4.8;
                    double r = size * (5.4 - 1.3 * u);
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .3, -0.22 * sign), r * .88, r * 1.05, r * .92, Ear);
                }
                break;
            }
            case EarKind.ShaggyDrop:
            {
                // Duke's thick, heavy shaggy brown ears framing his massive head!
                for (int n = 0; n <= 12; n++)
                {
                    double u = n / 12.0;
                    double dropY = 11.0 - u * 21.5;
                    double outX = 17.5 + Math.Sin(u * Math.PI * .82) * 5.2 + Math.Sin(outwards) * u * 5.0;
                    double fwdZ = 1.2 - u * 1.8 - Math.Sin(fold) * u * 4.0;
                    double r = size * (5.6 + 2.8 * Math.Sin(u * Math.PI * .85));
                    V origin = head + face.Project(outX * sign, dropY, fwdZ) * size;
                    Oval(origin, face.Turn(0, -fold * .3, -outwards * sign * .3), r * .82, r * 1.18, r * 1.02, Ear);
                }
                break;
            }
            case EarKind.HoundLong:
            {
                // Buddy's low-set long smooth velvety Dachshund hound ears draping down past his jaw!
                for (int n = 0; n <= 14; n++)
                {
                    double u = n / 14.0;
                    double dropY = 8.4 - u * 21.0;
                    double outX = 13.0 + Math.Sin(u * Math.PI * .75) * 4.6 + Math.Sin(outwards) * u * 4.5;
                    double fwdZ = 0.5 + Math.Sin(u * Math.PI) * 1.6 - Math.Sin(fold) * u * 3.5;
                    double r = size * (4.4 + 2.6 * Math.Sin(u * Math.PI * .82));
                    V origin = head + face.Project(outX * sign, dropY, fwdZ) * size;
                    Oval(origin, face.Turn(0, -fold * .3, -outwards * sign * .25), r * .68, r * 1.16, r * 1.05, Ear);
                }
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
            case TailKind.None:
                break;
            case TailKind.ChibiPom:
            {
                // Protrudes cleanly past Chibi rump (dz > 7.2) so Back 180° & Side 90° always show a crisp round tail!
                V tpos = hips - body.nose * 18.6 - body.up * 0.8;
                Round(tpos, 5.2, Tail + 10);
                break;
            }
            case TailKind.PomPom:
            {
                bool isSnow = coat == Characters.Snowball;
                bool isUsagi = coat == Characters.Usagi;
                V tpos = isSnow ? (hips - body.nose * 19.8 + body.up * 2.0)
                       : isUsagi ? (hips - body.nose * 19.0 - body.up * 0.4)
                       : tail[6];
                double r = isSnow ? 10.6 : 6.8;
                Round(tpos, r, Tail + 10);
                for (int k = 0; k < 6; k++)
                {
                    double ang = k * Ease.Tau / 6.0 + .3;
                    V puff = tpos + body.Project(Math.Cos(ang) * (r * .36), Math.Sin(ang) * (r * .32), -1.6);
                    Round(puff, r * .68, Tail + 10);
                }
                break;
            }
            case TailKind.ShisaCoil:
            {
                V root = hips - body.nose * 17.2 - body.up * 1.2;
                for (int k = 0; k <= 10; k++)
                {
                    double u = k / 10.0;
                    double ang = u * 4.7 - 0.6;
                    double rad = 6.2 * (1.0 - .50 * u);
                    V sp = root + body.Project(Math.Cos(ang) * rad + 2.2, Math.Sin(ang) * rad + 4.4, -2.5 - u * 2.5);
                    Round(sp, 3.8 - 0.8 * u, (k % 2 == 0) ? Acc : Acc2);
                }
                break;
            }
            case TailKind.PugCurl:
            {
                // Mel's signature tightly-coiled cinnamon-roll Pug donut tail perched prominently atop his rear rump (dz > 7.5 at 180°)!
                V curlCenter = hips - body.nose * 21.2 + body.up * 6.4 + body.side * 1.5;
                for (int k = 0; k <= 12; k++)
                {
                    double u = k / 12.0;
                    double ang = -0.9 + u * 5.5;
                    double rad = 5.2 * (1.0 - 0.42 * u);
                    V cp = curlCenter + body.Project(Math.Cos(ang) * (rad * .72), Math.Sin(ang) * rad, -Math.Sin(ang * .5) * 2.2 - u * 1.2);
                    Round(cp, 3.9 - 1.0 * u, Tail + k);
                }
                break;
            }
            case TailKind.PomCurl:
            {
                // Gidget's fluffy white Pomeranian plume curling proudly up over her back!
                V basePt = hips - body.nose * 15.5 + body.up * 3.2;
                for (int k = 0; k <= 10; k++)
                {
                    double u = k / 10.0;
                    double arcA = u * 2.35;
                    V pt = basePt + body.Project(Math.Sin(u * 3.1) * 1.8, Math.Sin(arcA) * 11.5 + u * 2.5, -Math.Sin(arcA * .7) * 5.5 + (u > .45 ? (u - .45) * 12.0 : 0));
                    double r = 5.4 + 3.8 * Math.Sin(u * Math.PI * .9);
                    Round(pt, r, Tail + k);
                    if (k % 2 == 1 && k < 9)
                    {
                        Round(pt + body.Project(2.8, 1.2, -1.8), r * .68, Tail + k);
                        Round(pt + body.Project(-2.8, 1.2, -1.8), r * .68, Tail + k);
                    }
                }
                break;
            }
            case TailKind.HachiwareTail:
            {
                for (int i = 0; i <= Segments; i++)
                    Round(tail[i], 3.7 - 1.3 * Math.Pow((double)i / Segments, .85), Tail + i);
                break;
            }
            case TailKind.OtterTail:
            {
                for (int i = 0; i <= Segments; i++)
                {
                    double u = (double)i / Segments;
                    Oval(tail[i], body, 5.4 - 2.8 * u, 3.5 - 1.6 * u, 5.0 - 2.4 * u, Tail + i);
                }
                break;
            }
            case TailKind.SquirrelCloud:
            {
                // Momonga's lush cloud-plume sky-blue flying-squirrel tail (real 3D cloud tufts, NO cogwheel dark dots!)
                for (int i = 0; i <= Segments; i++)
                {
                    double u = (double)i / Segments;
                    double r = 5.8 + 8.8 * Math.Sin(Math.Pow(u, .64) * Math.PI * .94);
                    Round(tail[i], r, Tail + i);
                    if (i >= 4 && i <= Segments - 2 && (i % 4 == 0))
                    {
                        double sideSign = ((i / 4) % 2 == 0) ? 1.0 : -0.65;
                        V cloudPuff = tail[i] + body.Project(3.6, sideSign * 2.6, -2.0);
                        Round(cloudPuff, r * .74, Tail + i);
                    }
                }
                break;
            }
            case TailKind.FatCatStriped:
            {
                // Chloe's thick, plush striped tabby tail!
                for (int i = 0; i <= Segments; i++)
                {
                    double u = (double)i / Segments;
                    double r = 5.8 - 2.1 * Math.Pow(u, .85);
                    Round(tail[i], r, Tail + i);
                }
                break;
            }
            case TailKind.FoxFluffy:
            case TailKind.ShaggyBush:
            {
                double baseR = spec.Tail == TailKind.ShaggyBush ? 5.4 : 5.0;
                double bulge = spec.Tail == TailKind.ShaggyBush ? 4.8 : 6.4;
                for (int i = 0; i <= Segments; i++)
                {
                    double u = (double)i / Segments;
                    double r = baseR + bulge * Math.Sin(Math.Pow(u, .70) * Math.PI) * (1.0 - .18 * u);
                    if (r < 2.8) r = 2.8;
                    Round(tail[i], r, Tail + i);
                }
                break;
            }
            case TailKind.ShortWag:
            {
                double baseR = coat == Characters.Buddy ? 3.4 : 4.0;
                for (int i = 0; i <= Segments; i++)
                {
                    double u = (double)i / Segments;
                    Round(tail[i], baseR - 1.7 * Math.Pow(u, .85), Tail + i);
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

    // Wind-driven superhero flowing 3D cape (silky smooth collar & cloth drape!)
    void BuildHeroCape()
    {
        double wind = Ease.Bound(p.wind, 0, 1.4);
        V neckBase = V.Mix(chest, head, .34);
        for (int k = 0; k < 24; k++)
        {
            double ang = k * Ease.Tau / 24.0;
            V pt = neckBase + body.Project(14.0 * Math.Cos(ang), -1.8, 13.2 * Math.Sin(ang));
            Ball(pt, 2.8f, Acc);
        }
        int rows = 9;
        for (int row = 0; row <= rows; row++)
        {
            double u = row / (double)rows;
            double billow = Math.Sin(u * Math.PI) * (6.5 + 14.0 * wind) + u * (4.0 + 18.0 * wind);
            double flutter = Math.Sin(beat * (6.5 + 6.0 * wind) - u * 4.4) * (1.2 + 3.4 * wind) * u;
            double dropY = 3.0 - u * (25.0 - 11.5 * wind) + billow * 0.42;
            double backZ = -12.2 - u * (15.5 + 16.5 * wind);
            double halfW = 11.2 + u * (11.2 + 4.0 * wind);
            int cols = 7;
            for (int c = 0; c <= cols; c++)
            {
                double s = (c / (double)cols) * 2.0 - 1.0;
                double arcZ = -s * s * (3.2 + 1.8 * u);
                double waveY = Math.Cos(beat * 5.2 + s * 2.0 - u * 3.0) * (0.9 + 1.8 * wind) * u;
                V pt = neckBase + body.Project(s * halfW + flutter, dropY + waveY, backZ + arcZ);
                float rad = (float)(3.8 + 0.8 * (1.0 - u));
                Ball(pt, rad, Acc);
            }
        }
        V clasp = neckBase + body.Project(0, -2.8, 15.2);
        Oval(clasp, body, 3.3, 3.0, 2.4, Acc2);
    }

    // Smooth continuous 28-segment fitted collar (eliminates floating bead gaps on Max, Duke, Mel & Buddy!)
    void BuildFittedCollar(double rx, double rz, double yOff, float bandR, bool squareTag)
    {
        V neckBase = V.Mix(chest, head, .36);
        for (int k = 0; k < 28; k++)
        {
            double ang = k * Ease.Tau / 28.0;
            V pt = neckBase + body.Project(rx * Math.Cos(ang), yOff, rz * Math.Sin(ang));
            Ball(pt, bandR, Acc);
        }
        V tagPos = neckBase + body.Project(0, yOff - bandR * 1.15, rz + 2.1);
        if (squareTag)
            Oval(tagPos, body, 4.2, 4.0, 2.2, Acc2); // Duke's bold gold "D" plate
        else
            Oval(tagPos, body, 3.6, 3.6, 2.0, Acc2); // Max/Mel/Buddy medal tag
    }

    // Species-specific 3D facial geometry (protruding dog snouts, pug flat muzzle, shaggy brows, pear cheeks!)
    void BuildHeadSculpt()
    {
        double size = headSize;
        switch (spec.Body)
        {
            case BodyArchetype.Chibi:
            {
                // Subtle Nagano lower-cheek mochi fullness ("shimobukure")
                for (int s = -1; s <= 1; s += 2)
                {
                    V mochiCheek = head + face.Project(s * 10.6, -4.4, 2.8) * size;
                    Oval(mochiCheek, face, 14.2 * size, 11.4 * size, 13.8 * size, Skull);
                }
                break;
            }
            case BodyArchetype.Terrier:
            {
                // Max's perky 3D protruding Jack Russell Terrier snout!
                Oval(head + face.Project(0, -3.6, 12.6) * size, face, 8.6 * size, 6.4 * size, 7.2 * size, Skull);
                Oval(head + face.Project(0, -4.2, 17.6) * size, face, 6.2 * size, 4.8 * size, 5.6 * size, Skull);
                break;
            }
            case BodyArchetype.ShaggyGiant:
            {
                // Duke's massive square shaggy muzzle, fluffy tufted cheek-beard, shaggy crown locks & warm overhanging brows!
                Oval(head + face.Project(0, -5.0, 14.8) * size, face, 11.8 * size, 7.8 * size, 8.8 * size, Skull);
                for (int s = -1; s <= 1; s += 2)
                {
                    // Multi-tuft shaggy cheek-beard locks giving Duke an unmistakable fluffy silhouette!
                    Oval(head + face.Project(s * 19.2, -2.5, 3.0) * size, face.Turn(0, 0, s * -.25), 7.8 * size, 8.8 * size, 8.4 * size, Skull);
                    Oval(head + face.Project(s * 21.4, -6.2, 2.2) * size, face.Turn(0, 0, s * -.38), 5.2 * size, 4.4 * size, 5.4 * size, Skull);
                    Oval(head + face.Project(s * 16.8, -9.2, 5.4) * size, face.Turn(0, 0, s * -.18), 6.8 * size, 6.4 * size, 7.4 * size, Skull);
                    // Overhanging shaggy brow locks resting gently right over the top of Duke's kind eyes
                    Oval(head + face.Project(s * 6.4, 5.4, 15.8) * size, face.Turn(0, 0, s * .10), 7.2 * size, 3.0 * size, 5.4 * size, Skull);
                }
                // Shaggy tousled crown fur tufts
                Oval(head + face.Project(0, 19.0, 2.5) * size, face.Turn(0, 0.2, 0), 7.6 * size, 4.8 * size, 6.8 * size, Skull);
                Oval(head + face.Project(-5.2, 18.2, 3.8) * size, face.Turn(0, 0.2, -0.35), 5.6 * size, 3.8 * size, 5.2 * size, Skull);
                Oval(head + face.Project(5.0, 17.8, 3.2) * size, face.Turn(0, 0.2, 0.32), 5.2 * size, 3.5 * size, 4.8 * size, Skull);
                break;
            }
            case BodyArchetype.PomFluff:
            {
                // Gidget's fluffy Pomeranian cheek puffs + dainty petite spitz muzzle!
                for (int s = -1; s <= 1; s += 2)
                {
                    Oval(head + face.Project(s * 14.2, -3.2, 3.4) * size, face, 9.4 * size, 8.2 * size, 9.0 * size, Skull);
                    Oval(head + face.Project(s * 17.2, -0.5, 0.8) * size, face, 6.4 * size, 5.8 * size, 6.4 * size, Skull);
                }
                Oval(head + face.Project(0, -3.8, 14.6) * size, face, 5.4 * size, 4.2 * size, 5.2 * size, Skull);
                break;
            }
            case BodyArchetype.FatCat:
            {
                // Chloe's plush chubby cat jowls
                for (int s = -1; s <= 1; s += 2)
                    Oval(head + face.Project(s * 11.4, -4.8, 3.8) * size, face, 10.4 * size, 7.8 * size, 9.2 * size, Skull);
                break;
            }
            case BodyArchetype.PugCompact:
            {
                // Mel's wide flat brachycephalic Pug muzzle cushion & chubby wrinkled cheeks!
                Oval(head + face.Project(0, -4.6, 13.4) * size, face, 10.2 * size, 6.8 * size, 5.4 * size, Skull);
                for (int s = -1; s <= 1; s += 2)
                    Oval(head + face.Project(s * 12.2, -4.4, 4.6) * size, face, 9.6 * size, 7.8 * size, 8.2 * size, Skull);
                break;
            }
            case BodyArchetype.DachshundLong:
            {
                // Buddy's signature long tapered 3D Dachshund snout!
                for (int k = 1; k <= 4; k++)
                {
                    double u = k / 4.0;
                    V sp = head + face.Project(0, -2.6 - u * 1.8, 11.2 + u * 11.2) * size;
                    Oval(sp, face, (7.8 - 3.6 * u) * size, (5.8 - 2.4 * u) * size, 4.6 * size, Skull);
                }
                break;
            }
            case BodyArchetype.GuineaPig:
            {
                // Norman's chubby round guinea-pig whisker cheeks & blunt cute rodent snout!
                for (int s = -1; s <= 1; s += 2)
                    Oval(head + face.Project(s * 10.8, -4.4, 5.6) * size, face, 9.8 * size, 8.0 * size, 9.8 * size, Skull);
                Oval(head + face.Project(0, -4.2, 14.2) * size, face, 8.2 * size, 6.4 * size, 6.8 * size, Skull);
                break;
            }
        }
    }

    void BuildAccessories()
    {
        double size = headSize;
        switch (spec.Accessory)
        {
            case AccKind.HeroCape:
                BuildHeroCape();
                break;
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
            case AccKind.SnowballFluff:
            {
                // Silky continuous 360° Illumination pear-head taper (encompasses back of cheeks smoothly -> ZERO shadow groove at Back 180°!)
                Oval(head + face.Project(0, -1.0, 0.8) * size, face, 18.8 * size, 15.2 * size, 17.2 * size, Skull);
                Oval(head + face.Project(0, -5.0, 2.8) * size, face, 21.0 * size, 11.4 * size, 17.4 * size, Skull);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    V cheek = head + face.Project(10.6 * sign, -5.6, 5.2) * size;
                    Oval(cheek, face.Turn(0, 0, sign * -.14), 10.6 * size, 9.2 * size, 10.6 * size, Skull);
                    // Twin plump bunny whisker pads flanking the pink triangle nose!
                    V pad = head + face.Project(3.6 * sign, -5.0, 13.4) * size;
                    Oval(pad, face, 5.4 * size, 4.4 * size, 5.8 * size, Skull);
                }
                // Soft forehead crown fluff tuft
                Oval(head + face.Project(0, 18.2, 3.6) * size, face.Turn(0, 0.25, 0), 4.8 * size, 3.4 * size, 4.2 * size, Skull);
                // 3D furrowed "Boss Bunny" brow ridges when swatting, pouncing, or shouting!
                if (p.spark > .72 || p.mouth > .18 || p.call > .04 || p.slapL > .04 || p.slapR > .04)
                {
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        V browRidge = head + face.Project(5.8 * sign, 7.6, 14.2) * size;
                        Oval(browRidge, face.Turn(0, 0, sign * .32), 5.6 * size, 2.4 * size, 4.2 * size, Skull);
                    }
                }
                break;
            }
            case AccKind.MaxCollar:
                BuildFittedCollar(13.4, 13.0, -2.2, 2.9f, false);
                break;
            case AccKind.DukeShaggyCollar:
            {
                // Prominent BLACK leather collar + shiny GOLD "D" plate sitting cleanly proud of Duke's shaggy brown chest!
                V dNeck = V.Mix(chest, head, .38) + body.Project(0, 0, 1.4);
                for (int k = 0; k < 28; k++)
                {
                    double ang = k * Ease.Tau / 28.0;
                    V pt = dNeck + body.Project(18.0 * Math.Cos(ang), -1.4, 17.6 * Math.Sin(ang));
                    Ball(pt, 3.6f, Acc);
                }
                Oval(dNeck + body.Project(0, -5.2, 19.8), body, 4.5, 4.2, 2.4, Acc2);
                break;
            }
            case AccKind.MelCollar:
                BuildFittedCollar(15.8, 15.2, -2.2, 3.0f, false);
                break;
            case AccKind.BuddyCollar:
                // Snug low neck fit cleanly below & inside Buddy's long drooping hound ears (zero blue pixels on ears at Back 180°!)
                BuildFittedCollar(9.2, 10.8, -3.4, 2.4f, false);
                break;
            case AccKind.GidgetBowRuff:
            {
                // Gidget's iconic plump magenta-pink ribbon bow perched gracefully atop her fluffy crown (NO collar!)
                Axes bowAx = face.Turn(0, -0.10, -0.14);
                V bowCenter = head + face.Project(2.8, 18.2, 5.4) * size;
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    V wing = bowCenter + bowAx.Project(sign * 5.2, 0.8, -0.3) * size;
                    Oval(wing, bowAx.Turn(0, 0, sign * .26), 5.0 * size, 3.8 * size, 3.0 * size, Acc);
                }
                Ball(bowCenter + bowAx.Project(0, 0.2, 0.6) * size, (float)(2.9 * size), Acc2);
                break;
            }
            case AccKind.MomongaCheeks:
            {
                // Momonga's 3 soft downward-sweeping fluffy flying-squirrel cheek tufts!
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    double[] yVals = { 1.8, -2.2, -6.0 };
                    double[] xVals = { 23.0, 23.8, 22.0 };
                    double[] tilts = { -0.22, -0.34, -0.46 };
                    for (int k = 0; k < 3; k++)
                    {
                        V tuft = head + face.Project(xVals[k] * sign, yVals[k], 1.2 - k * .2) * size;
                        Oval(tuft, face.Turn(0, 0, sign * tilts[k]), 4.2 * size, 2.5 * size, 3.6 * size, Skull);
                    }
                }
                break;
            }
            case AccKind.ShisaMane:
            {
                // 5 curly terracotta/caramel mane scallops on BOTH cheeks + continuous nape mane around Back (180°)!
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    for (int k = 0; k < 5; k++)
                    {
                        double u = k / 4.0;
                        double yOff = -10.8 + u * 22.0;
                        double xOff = 22.2 + Math.Sin(u * Math.PI) * 5.2 + (k % 2 == 0 ? 1.0 : -0.3);
                        double zOff = -1.2 - Math.Abs(u - .5) * 2.4 + (k % 2 == 0 ? 0.8 : -0.8);
                        V lobe = head + face.Project(xOff * sign, yOff, zOff) * size;
                        Oval(lobe, face.Turn(0, 0, sign * (u - .5) * .55), 5.8 * size, 4.2 * size, 5.2 * size, (k % 2 == 0) ? Acc : Acc2);
                    }
                }
                // Lush 2-tier overlapping curly guardian-lion back mane (looks like thick curly fur, not a bead necklace!)
                for (int row = 0; row < 2; row++)
                {
                    for (int b = -3; b <= 3; b++)
                    {
                        double ang = b * 0.35 + (row == 1 ? 0.16 : 0.0);
                        if (Math.Abs(ang) > 1.15) continue;
                        double yBack = (row == 0 ? 2.4 : -4.4) + Math.Cos(ang * 1.3) * 2.2;
                        V backLobe = head + face.Project(Math.Sin(ang) * 21.8, yBack, -Math.Cos(ang) * 16.8) * size;
                        Oval(backLobe, face, 6.8 * size, 6.0 * size, 6.0 * size, ((b + row + 4) % 2 == 0) ? Acc : Acc2);
                    }
                }
                break;
            }
            case AccKind.FuruhonyaBand:
            {
                // Crisp 3D coral-pink crab-claw headband arcing cleanly from temple to temple across the crown!
                for (int k = 0; k <= 16; k++)
                {
                    double ang = -1.24 + k * (2.48 / 16.0);
                    V bandPt = head + face.Project(Math.Sin(ang) * 24.0, Math.Cos(ang) * 19.6, 1.4 + Math.Cos(ang) * 1.0) * size;
                    Oval(bandPt, face.Turn(0, 0, -ang), 2.8 * size, 2.2 * size, 3.6 * size, Acc);
                }
                break;
            }
            case AccKind.RakkoCapeSword:
            {
                // 1) Delicate fluffy otter head ticks
                for (int k = 0; k < 7; k++)
                {
                    double ang = -0.95 + k * (1.90 / 6.0);
                    V furTip = head + face.Project(Math.Sin(ang) * 23.6, Math.Cos(ang) * 20.2, 0.5) * size;
                    Ball(furTip, (float)(1.9 * size), Skull);
                }
                // 2) Clean snug White Warrior Shoulder Mantle + Collar Clasp (smooth front shoulder drape, ZERO waist scallops, BOTH dark-brown hands clear!)
                V neckCape = V.Mix(chest, head, .38);
                for (int k = 0; k <= 24; k++)
                {
                    double ang = 0.14 + k * ((Ease.Tau - 0.28) / 24.0);
                    V pt = neckCape + body.Project(15.8 * Math.Sin(ang), -0.6, 14.4 * Math.Cos(ang));
                    Ball(pt, 3.6f, Acc);
                }
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Oval(neckCape + body.Project(sign * 10.5, -2.4, 10.8), body.Turn(0, 0, sign * -0.22), 7.2, 3.6, 6.2, Acc);
                }
                // Neat golden-tan front cape clasp right below chin
                Ball(neckCape + body.Project(0, -1.6, 16.0), 2.9f, Acc2);

                // Smooth back cloak drape tucked cleanly within shoulder width so front silhouette has zero jagged bumps!
                for (int row = 1; row <= 5; row++)
                {
                    double u = row / 5.0;
                    for (int c = 0; c <= 14; c++)
                    {
                        double ang = (0.73 + (c / 14.0) * 0.54) * Ease.Tau;
                        double rxC = 14.6 + u * 2.4;
                        double rzC = 14.2 + u * 3.4;
                        V cp = neckCape + body.Project(rxC * Math.Sin(ang), -0.8 - u * 13.4, rzC * Math.Cos(ang));
                        Ball(cp, (float)(4.5 + u * 0.3), Acc);
                    }
                }
                // 3) Heroic Broadsword Hilt + Crossguard extending cleanly PAST the left side of Rakko's head so it's unmistakable at 0°, 3/4 & 180°!
                V hiltBase = neckCape + body.Project(-18.2, 3.2, -9.2);
                V hiltTip  = neckCape + body.Project(-31.8, 14.8, -6.8);
                for (int k = 0; k <= 9; k++)
                {
                    double u = k / 9.0;
                    Ball(V.Mix(hiltBase, hiltTip, u), (float)(u > .84 ? 3.1 : 2.4), Acc3);
                }
                V guard = V.Mix(hiltBase, hiltTip, .28);
                V sDir = (hiltTip - hiltBase).Unit(V.Y);
                V gSide = sDir.Cross(body.nose).Unit(body.up);
                for (int g = -2; g <= 2; g++)
                    Ball(guard + gSide * (g * 2.2), 2.15f, Acc2);
                // Diagonal wooden scabbard strapped across the back of the white cape!
                V scabEnd = hips + body.Project(12.8, -2.2, -19.0);
                V scabTop = neckCape + body.Project(-17.0, 2.2, -17.5);
                for (int k = 0; k <= 10; k++)
                {
                    double u = k / 10.0;
                    Ball(V.Mix(scabEnd, scabTop, u), 2.8f, Acc2);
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
        if (sit > 0 && spec.Body != BodyArchetype.Chibi && spec.Body != BodyArchetype.GuineaPig && spec.Body != BodyArchetype.Snowball)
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
        V skullCenter = spec.Body == BodyArchetype.Snowball ? (head + face.up * (1.8 * headSize)) : head;
        Oval(skullCenter, face, headRx * headSize, headRy * headSize, headRz * headSize, Skull);
        BuildHeadSculpt();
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
            case EarKind.FoxTall:          ex0 = 11.0; ey0 = 13.0; ex1 = 13.0; ey1 = 33.5; break;
            case EarKind.SpitzPoint:       ex0 = 11.5; ey0 = 13.0; ex1 = 13.0; ey1 = 25.0; break;
            case EarKind.HachiwareCat:     ex0 = 12.6; ey0 = 15.5; ex1 = 15.4; ey1 = 27.8; break;
            case EarKind.ChiikawaRound:    ex0 = 14.2; ey0 = 16.2; ex1 = 16.2; ey1 = 22.8; break;
            case EarKind.UsagiBunny:       ex0 = 5.0;  ey0 = 16.8; ex1 = 5.8;  ey1 = 41.2; break;
            case EarKind.SnowballEars:     ex0 = 5.0;  ey0 = 17.0; ex1 = 16.5; ey1 = 47.0; break;
            case EarKind.BunnyTall:        ex0 = 7.4;  ey0 = 14.5; ex1 = 8.4;  ey1 = 36.5; break;
            case EarKind.RoundSmall:       ex0 = 11.5; ey0 = 13.0; ex1 = 15.0; ey1 = 19.0; break;
            case EarKind.SquirrelCupped:   ex0 = 14.5; ey0 = 14.5; ex1 = 17.2; ey1 = 24.2; break;
            case EarKind.OtterRound:       ex0 = 18.0; ey0 = 12.5; ex1 = 21.5; ey1 = 13.8; break;
            case EarKind.KurimanjuNub:     ex0 = 18.5; ey0 = 10.0; ex1 = 23.2; ey1 = 10.4; break;
            case EarKind.LionCurled:       ex0 = 13.8; ey0 = 16.0; ex1 = 19.6; ey1 = 19.8; break;
            case EarKind.CrabHeadbandClaw: ex0 = 14.0; ey0 = 16.0; ex1 = 18.5; ey1 = 25.0; break;
            case EarKind.DogFloppy:
            case EarKind.ShaggyDrop:
            case EarKind.HoundLong:        ex0 = 15.0; ey0 = 8.5;  ex1 = 18.5; ey1 = -9.0; break;
            case EarKind.TerrierFold:      ex0 = 11.5; ey0 = 15.0; ex1 = 18.0; ey1 = 11.0; break;
            case EarKind.PugButton:        ex0 = 14.0; ey0 = 14.0; ex1 = 18.5; ey1 = 5.0;  break;
            case EarKind.GuineaPetal:      ex0 = 15.5; ey0 = 11.2; ex1 = 19.8; ey1 = 9.0;  break;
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

        if (spec.Tail != TailKind.None)
        {
            int tc = 0;
            boneTailBuf[tc++] = hips;
            if (spec.Tail == TailKind.PomPom || spec.Tail == TailKind.ChibiPom || spec.Tail == TailKind.ShisaCoil || spec.Tail == TailKind.PugCurl)
            {
                boneTailBuf[tc++] = tail[0];
                boneTailBuf[tc++] = spec.Tail == TailKind.ChibiPom ? (hips - body.nose * 18.6) : tail[5];
            }
            else
            {
                for (int i = 0; i <= Segments && tc < boneTailBuf.Length - 1; i += 4)
                    boneTailBuf[tc++] = tail[i];
                boneTailBuf[tc++] = tail[Segments];
            }
            DrawBoneChain(g, boneTailBuf, tc, Color.FromArgb(230, 154, 107, 232));
        }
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

    public void Draw(Graphics g, int id, Posture pose, double clock, bool showBones = false, int langId = 0, int theme = 0)
    {
        p = pose;
        coat = id; beat = clock;
        accentLang = langId; accentTheme = theme;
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
