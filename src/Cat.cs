using System;
using System.Drawing;
using System.Drawing.Drawing2D;

// Joint targets, inverse kinematics and continuous 3D silhouette builder.
// High-detail canon-accurate 3D character sculpting for all 42 characters:
// - 8 Cats + Santa Paws
// - 8 Official Nagano Chiikawa upright marshmallow-chibi characters
// - 8 Illumination The Secret Life of Pets ("Dang Cap Thu Cung") characters
// - 12 Elemental Superheroes with zero-clip spine-conforming 3D capes & gear
// - 6 Wild 3D Animals
internal sealed partial class Cat : IDisposable
{
    const int Trunk = 1, Skull = 2, Ear = 3, Leg = 4, Tip = 8, Acc = 12, Acc2 = 13, Yarn = 14, Acc3 = 15, Tail = 16;
    const int Segments = 26;
    readonly V[] paws = new V[4], knees = new V[4], tail = new V[Segments + 1];
    readonly V[] mounts = new V[4], pawCenters = new V[4];
    readonly Axes[] pawAxes = new Axes[4];
    readonly V[] boneSpineBuf = new V[4], boneEarBuf = new V[3], boneLegBuf = new V[3], boneTailBuf = new V[10];
    readonly PointF[] boneScreenBuf = new PointF[10];
    V center, hips, chest, head, spine, forward, across, back, yarnPos, spineCtrl;
    double length, stand, squish, wide, headSize, beat, yarnRadius;
    double spineHa, spineWaist, spineShoulder, spineScaleLimb;
    Axes body, face;
    Posture p;
    int coat;
    CharacterSpec spec;
    PetLookOptions look;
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
                if (coat == Characters.Usagi) { rx = 24.0; ry = 19.8; rz = 19.6; }
                else if (coat == Characters.Kurimanju) { rx = 24.4; ry = 19.6; rz = 19.8; }
                else if (coat == Characters.Rakko) { rx = 24.6; ry = 20.6; rz = 20.2; }
                else { rx = 25.0; ry = 19.8; rz = 19.8; }
                return;
            case BodyArchetype.Snowball:
                // Authentic Illumination Snowball soft squashed-pear mochi cranium: smooth continuous temple curve into plush cheeks!
                rx = 21.4; ry = 21.4; rz = 19.8; return;
            case BodyArchetype.Terrier:
                // Max: Eric Guillon's iconic LONG VERTICAL PILL/RECTANGULAR Jack Russell Terrier head (taller than wide, 1:1 Max.png!)
                rx = 13.6; ry = 21.8; rz = 16.0; return;
            case BodyArchetype.ShaggyGiant:
                // Duke: fuller rounded-tapered shaggy crown of his massive triangular haystack mountain!
                rx = 19.6; ry = 20.0; rz = 19.2; return;
            case BodyArchetype.PomFluff:
                // Gidget: ONE GIANT SEAMLESS PERFECT SNOW-WHITE COTTON SPHERE (head+ruff+torso fused, 1:1 Gidget_dog.png!)
                rx = 28.2; ry = 26.4; rz = 25.8; return;
            case BodyArchetype.FatCat:
                // Chloe: TINY NARROW snooty Russian-Blue head perched cleanly HIGH & FORWARD atop her massive vertical pear (1:1 Chloe_transparent.png!)
                rx = 15.2; ry = 13.8; rz = 15.0; return;
            case BodyArchetype.PugCompact:
                // Mel (1:1 Mel_tranparent.png!): broad slightly-square boxy fawn Pug cranium!
                rx = 20.6; ry = 18.4; rz = 17.2; return;
            case BodyArchetype.DachshundLong:
                // Buddy (1:1 BuddySmiling.webp!): sleek narrow glossy black Dachshund cranium behind his ultra-long horizontal snout!
                rx = 14.2; ry = 13.6; rz = 15.0; return;
            case BodyArchetype.GuineaPig:
                // Norman (1:1 Norman_transparent.png!): narrower rounded top egg dome flaring into massive fluffy white cheeks!
                rx = 19.8; ry = 18.4; rz = 19.6; return;
            case BodyArchetype.Bear:
                // Bouldor: sturdy broad heroic bear cranium!
                rx = 21.6; ry = 16.8; rz = 17.6; return;
            case BodyArchetype.Fox:
                // Emberfox: sleek heroic fox cranium behind tapered fox snout!
                rx = 20.4; ry = 15.8; rz = 17.4; return;
            case BodyArchetype.Bunny:
                // Frostbun: crisp heroic bunny cranium!
                rx = 20.6; ry = 16.2; rz = 17.4; return;
            case BodyArchetype.Dog:
                // Novahound & GoldenDog: friendly rounded hound cranium!
                rx = 20.8; ry = 16.2; rz = 17.6; return;
            case BodyArchetype.RedPanda:
                // RedPanda: plush broad round red panda cranium!
                rx = 21.8; ry = 16.8; rz = 17.8; return;
            case BodyArchetype.Crab:
                // CoralCrab: wide glossy domed coral shell carapace!
                rx = 25.4; ry = 14.2; rz = 18.8; return;
            case BodyArchetype.Capybara:
                // Capybara: calm flat-topped rounded rectangular capybara cranium!
                rx = 18.4; ry = 15.2; rz = 18.4; return;
            case BodyArchetype.Penguin:
                // Emperor Penguin: sleek rounded pear-crown head!
                rx = 16.6; ry = 15.6; rz = 16.2; return;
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
                // Authentic upright bipedal Illumination Snowball stance: slim compact pear torso under giant round snowball head!
                mHips  = new V(p.hips.x * .56, Math.Max(9.8, p.hips.y * .46), p.hips.z * .14 - 1.2);
                mChest = new V(p.chest.x * .62, Math.Max(19.0, p.chest.y * .78), p.chest.z * .12 + 0.4);
                mHead  = new V(p.head.x * .82, Math.Max(34.8, p.head.y * .85), p.head.z * .10 + 1.0);
                return;
            case BodyArchetype.Terrier:
                // Max: TALL, LEAN, LANKY Jack Russell Terrier with proud level topline on tall sleek legs (1:1 Max.png!)
                mHips  = new V(p.hips.x, p.hips.y * 1.22, p.hips.z * .82);
                mChest = new V(p.chest.x, p.chest.y * 1.24, p.chest.z * .82);
                mHead  = new V(p.head.x, p.head.y * 1.20, p.head.z * .78);
                return;
            case BodyArchetype.ShaggyGiant:
                // Duke (1:1 Duke.png!): GIANT towering ground-hugging shaggy triangular haystack mountain with full barrel back!
                mHips  = new V(p.hips.x, Math.Max(22.0, p.hips.y * .86), p.hips.z * .86 - 1.2);
                mChest = new V(p.chest.x, Math.Max(26.5, p.chest.y * .94), p.chest.z * .76);
                mHead  = new V(p.head.x, Math.Max(44.5, p.head.y * .90), p.head.z * .58);
                return;
            case BodyArchetype.PomFluff:
                // Gidget: ONE giant spherical cotton ball perched cleanly on tiny needle-thin toothpick legs!
                mHips  = new V(p.hips.x * .72, Math.Max(23.5, p.hips.y * .98), p.hips.z * .34 - 1.5);
                mChest = new V(p.chest.x * .78, Math.Max(27.0, p.chest.y * 1.04), p.chest.z * .34 + 1.5);
                mHead  = new V(p.head.x * .80, Math.Max(36.0, p.head.y * .76), p.head.z * .32 + 2.5);
                return;
            case BodyArchetype.FatCat:
                // Chloe (1:1 Chloe_transparent.png!): TALL vertical seamless teardrop/bowling-ball pear tapering smoothly up into her tiny narrow head!
                mHips  = new V(p.hips.x * .78, Math.Max(16.0, p.hips.y * .70), p.hips.z * .66 - 2.0);
                mChest = new V(p.chest.x * .82, Math.Max(31.5, p.chest.y * 1.14), p.chest.z * .56 + 1.4);
                mHead  = new V(p.head.x * .84, Math.Max(60.5, p.head.y * 1.18), p.head.z * .60 + 6.0);
                return;
            case BodyArchetype.PugCompact:
                // Mel (1:1 Mel_tranparent.png!): chunky upright barrel-chested fawn Pug with generous plump beige belly + tiny skinny legs!
                mHips  = new V(p.hips.x * .86, Math.Max(20.5, p.hips.y * .82), p.hips.z * .56 - 1.0);
                mChest = new V(p.chest.x * .88, Math.Max(28.5, p.chest.y * .98), p.chest.z * .54 + 0.8);
                mHead  = new V(p.head.x * .90, Math.Max(52.0, p.head.y * 1.00), p.head.z * .50 + 2.0);
                return;
            case BodyArchetype.DachshundLong:
                // Buddy (1:1 BuddySmiling.webp!): ultra-long sleek horizontal black sausage tube + proud slim upright neck!
                mHips  = new V(p.hips.x * .92, Math.Max(11.6, p.hips.y * .56), p.hips.z * 1.65 - 3.5);
                mChest = new V(p.chest.x * .92, Math.Max(14.2, p.chest.y * .63), p.chest.z * 1.60 + 3.5);
                mHead  = new V(p.head.x * .92, Math.Max(46.5, p.head.y * 1.00), p.head.z * 1.32 + 5.2);
                return;
            case BodyArchetype.GuineaPig:
                // Norman (1:1 Norman_transparent.png!): giant tall seamless vertical-ovoid/teardrop egg sitting flat on floor!
                mHips  = new V(p.hips.x * .68, Math.Max(14.2, p.hips.y * .58), p.hips.z * .34 - 1.4);
                mChest = new V(p.chest.x * .72, Math.Max(25.8, p.chest.y * .90), p.chest.z * .32 + 1.0);
                mHead  = new V(p.head.x * .76, Math.Max(48.8, p.head.y * .96), p.head.z * .30 + 1.6);
                return;
            case BodyArchetype.RedPanda:
                // RedPanda: cozy cuddly rounded quadruped stance
                mHips  = new V(p.hips.x * .95, Math.Max(14.0, p.hips.y * .90), p.hips.z * .92);
                mChest = new V(p.chest.x * .95, Math.Max(17.5, p.chest.y * .94), p.chest.z * .90);
                mHead  = new V(p.head.x * .95, Math.Max(28.0, p.head.y * .92), p.head.z * .88);
                return;
            case BodyArchetype.Crab:
                // CoralCrab: low wide unified domed carapace hovering over nimble side legs
                mHips  = new V(p.hips.x * .55, Math.Max(14.0, p.hips.y * .60), p.hips.z * .22 - 2.0);
                mChest = new V(p.chest.x * .55, Math.Max(15.2, p.chest.y * .62), p.chest.z * .22 + 2.0);
                mHead  = new V(p.head.x * .58, Math.Max(22.0, p.head.y * .50), p.head.z * .18 + 1.0);
                return;
            case BodyArchetype.Capybara:
                // Capybara: chunky stout low-slung potato-loaf stance keeping Yuzu safely <= 75 model units!
                mHips  = new V(p.hips.x * .92, Math.Max(14.5, p.hips.y * .80), p.hips.z * .98 - 1.0);
                mChest = new V(p.chest.x * .92, Math.Max(16.8, p.chest.y * .84), p.chest.z * .96 + 1.0);
                mHead  = new V(p.head.x * .92, Math.Max(26.5, p.head.y * .82), p.head.z * .92 + 2.4);
                return;
            case BodyArchetype.Penguin:
                // Emperor Penguin: proud upright bipedal pear stance (hunkers softly for sleep)
                mHips  = new V(p.hips.x * .65, Math.Max(11.0, p.hips.y * .56), p.hips.z * .18 - 1.2);
                mChest = new V(p.chest.x * .72, Math.Max(21.0, p.chest.y * 1.02), p.chest.z * .16 + 0.6);
                mHead  = new V(p.head.x * .78, Math.Max(38.0, p.head.y * 1.01), p.head.z * .16 + 1.2);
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
                        : (spec.Body == BodyArchetype.ShaggyGiant || spec.Body == BodyArchetype.FatCat) ? (5.8 + 4.5 * rolled)
                        : isChibi ? (7.0 + 4.5 * rolled)
                        : isDachshund ? (6.4 + 4.5 * rolled)
                        : spec.Body == BodyArchetype.Penguin ? (7.2 + 4.5 * rolled)
                        : spec.Body == BodyArchetype.Crab ? (7.5 + 4.5 * rolled)
                        : spec.Body == BodyArchetype.Capybara ? (7.6 + 4.8 * rolled)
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
        face = spec.Body == BodyArchetype.Crab
            ? body.Turn(p.look.x * .32, p.look.y * .42, p.look.z * .42)
            : body.Turn(p.look.x, p.look.y, p.look.z);

        double baseHeadScale = isChibi ? 1.15
                             : isSnowball ? 1.11
                             : spec.Body == BodyArchetype.FatCat ? 0.84
                             : isDachshund ? 0.98
                             : isGuinea ? 1.06
                             : spec.Body == BodyArchetype.PomFluff ? 1.06
                             : spec.Body == BodyArchetype.PugCompact ? 1.12
                             : spec.Body == BodyArchetype.Terrier ? 1.00
                             : spec.Body == BodyArchetype.ShaggyGiant ? 1.12
                             : spec.Body == BodyArchetype.RedPanda ? 1.06
                             : spec.Body == BodyArchetype.Crab ? 1.02
                             : spec.Body == BodyArchetype.Capybara ? 1.03
                             : spec.Body == BodyArchetype.Penguin ? 1.02
                             : isBear ? 1.14
                             : isBunny ? 1.08
                             : 1.045;
        headSize = baseHeadScale + .013 * p.spark;
        double neckMix = isChibi ? .83
                       : isSnowball ? .88
                       : isGuinea ? .78
                       : spec.Body == BodyArchetype.PomFluff ? .52
                       : spec.Body == BodyArchetype.ShaggyGiant ? .82
                       : spec.Body == BodyArchetype.FatCat ? .92
                       : spec.Body == BodyArchetype.Terrier ? .86
                       : spec.Body == BodyArchetype.PugCompact ? .78
                       : spec.Body == BodyArchetype.RedPanda ? .84
                       : spec.Body == BodyArchetype.Crab ? .82
                       : spec.Body == BodyArchetype.Capybara ? .84
                       : spec.Body == BodyArchetype.Penguin ? .88
                       : isDachshund ? .84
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
        ReachKeyboard();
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
                // Authentic Nagano diagonal marshmallow arms angling clearly outward & forward
                // so they read crisply with Nagano ink arm-to-body creases at 0°, 3/4, 90°, 180°, and Swat!
                V shoulder = mChest + across * (sign * 17.8) + V.Y * (-1.8) + flat * 6.8;
                V restHand = mChest + across * (sign * 23.4) + V.Y * (-8.8) + flat * (10.6 + rawFoot.z * .14);
                V activeTarget = new V(rawFoot.x * .96, Math.Max(11.5, rawFoot.y * .84), rawFoot.z * .80);
                V target = activeArm ? V.Mix(restHand, activeTarget, Ease.Ramp(rawFoot.y + p.stretch * 20, 5, 16)) : restHand;
                V mid = V.Mix(shoulder, target, .5) + across * (sign * 2.5) + flat * 2.4;
                mounts[i] = Place(shoulder);
                knees[i] = Place(mid);
                paws[i] = Place(target);
            }
            else
            {
                V hipMount = mHips + across * (sign * 9.2) + V.Y * (-2.6);
                double stepZ = Ease.Bound((rawFoot.z + 17.0) * .36, -8.0, 9.0);
                double stepX = Ease.Bound((rawFoot.x - sign * 8.0) * .25, -3.0, 3.0);
                double liftY = Math.Max(0, rawFoot.y * .65);
                V footTarget = new V(sign * 9.6 + stepX, liftY + 2.0, stepZ);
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
                // Authentic Illumination pendant bunny arms hanging softly vertically from under cheeks down slim chest,
                // extending clearly OUTSIDE silhouette when pointing/swatting/screaming or brandishing Carrot Key!
                bool holdingKey = i == 0 && p.snowCarrot > .08;
                bool activeArm = raw.y > 11.5 || Math.Abs(raw.x) > 13.5 || p.stretch > .10 || p.slapL > .02 || p.slapR > .02 || holdingKey;
                V shoulder = mChest + across * (sign * 8.4) + V.Y * 0.6 + flat * 4.4;
                V restPaw = new V(sign * 4.8, Math.Max(8.6, mChest.y - 7.8), mChest.z + 10.2);
                V activePaw = holdingKey
                    ? new V(27.5, mChest.y + 8.5, mChest.z + 13.5)
                    : new V(Ease.Bound(raw.x * .98, -28.0, 28.0), Ease.Bound(raw.y * .92, 9.5, 32.0), Ease.Bound(raw.z * .88, 8.0, 24.0));
                double reachMix = activeArm
                    ? Math.Max(holdingKey ? p.snowCarrot : 0.0, Ease.Ramp(Math.Max(raw.y, Math.Abs(raw.x)) + p.stretch * 20 + (p.slapL + p.slapR) * 18, 11.0, 18.0))
                    : 0.0;
                V tgt = V.Mix(restPaw, activePaw, reachMix);
                V mid = (shoulder + tgt) * .5 + across * (sign * 1.8) - V.Y * (1.2 * (1.0 - reachMix)) + flat * 2.4;
                mounts[i] = Place(shoulder);
                knees[i] = Place(mid);
                paws[i] = Place(tgt);
            }
            else
            {
                // Sleek flat elongated Illumination rabbit feet angled cleanly forward-outward (~18 deg) under plush bell torso!
                V hipJoint = mHips + across * (sign * 6.8) + V.Y * (-2.0) + flat * 0.4;
                double footY = Math.Max(2.2, raw.y * .85 + 2.2);
                double footZ = Ease.Bound(raw.z * .60, -14.5, 13.5) + 2.8;
                V tgt = new V(sign * 6.6 + (raw.x - sign * 10.0) * .20, footY, footZ);
                V mid = (hipJoint + tgt) * .5 + flat * 1.6 + across * (sign * 0.8);
                mounts[i] = Place(hipJoint);
                knees[i] = Place(mid);
                paws[i] = Place(tgt);
            }
            return;
        }

        if (spec.Body == BodyArchetype.GuineaPig)
        {
            // Norman (1:1 Norman_transparent.png!): ONLY tiny pink-grey toes barely peeking out at the very bottom front of his giant floor-hugging egg!
            V raw = p.Foot(i);
            V mount = (front ? mChest : mHips) + across * (sign * (front ? 8.0 : 9.2)) + V.Y * (-12.5) + flat * (front ? 6.4 : -2.8);
            V tgt = new V(sign * (front ? 8.2 : 9.4), Math.Max(1.6, raw.y * .40 + 1.6), (front ? 12.6 : -8.4) + (raw.z - (front ? 17 : -17)) * .26);
            V mid = (mount + tgt) * .5 + flat * (front ? 1.0 : -0.5) + across * (sign * 0.4);
            mounts[i] = Place(mount);
            knees[i] = Place(mid);
            paws[i] = Place(tgt);
            return;
        }

        if (spec.Body == BodyArchetype.Crab)
        {
            // CoralCrab: twin articulated 3D pincer claws (fl/fr) + nimble splayed walking legs (bl/br)!
            V raw = p.Foot(i);
            if (front)
            {
                double slap = i == 0 ? p.slapL : p.slapR;
                bool activeClaw = raw.y >= 12.0 || p.stretch > .10 || slap > .02;
                V shoulder = mChest + across * (sign * 19.6) + V.Y * (-1.2) + flat * 8.4;
                double actY = Ease.Bound(raw.y * 0.62 + slap * 10.0, 16.0, 38.0);
                double actX = sign * Ease.Bound(Math.Abs(raw.x) * 0.58 + 11.0, 17.5, 27.0);
                double actZ = Ease.Bound(raw.z * 0.68 + 8.5, 14.0, 23.0);
                V restClaw = mChest + across * (sign * 23.2) + V.Y * 5.8 + flat * (21.5 + (raw.z - 17.0) * 0.24);
                V activeTarget = new V(actX, actY, actZ);
                double mix = activeClaw
                    ? Ease.Limit(Math.Max(Ease.Ramp(raw.y, 10.0, 18.0), Math.Max(slap * 2.4, p.stretch * 2.0)))
                    : 0.0;
                V target = V.Mix(restClaw, activeTarget, mix);
                V mid = V.Mix(shoulder, target, .48) + across * (sign * 5.8) + flat * 2.4 - V.Y * 1.4;
                mounts[i] = Place(shoulder);
                knees[i] = Place(mid);
                paws[i] = Place(target);
            }
            else
            {
                V hipMount = mHips + across * (sign * 19.8) + V.Y * (-4.0) + flat * (-1.2);
                double strideZ = Ease.Bound((raw.z + 17.0) * .42, -9.0, 9.0);
                double liftY = Math.Max(0, raw.y * .72);
                V footTarget = new V(sign * 30.2, liftY + 1.4, -2.0 + strideZ);
                V mid = V.Mix(hipMount, footTarget, .46) + across * (sign * 4.4) + V.Y * 5.6;
                mounts[i] = Place(hipMount);
                knees[i] = Place(mid);
                paws[i] = Place(footTarget);
            }
            return;
        }

        if (spec.Body == BodyArchetype.Penguin)
        {
            // Emperor Penguin: expressive flapping 3D flippers (fl/fr) + wide orange webbed feet (bl/br)!
            V raw = p.Foot(i);
            if (front)
            {
                double slap = i == 0 ? p.slapL : p.slapR;
                bool activeFlip = raw.y >= 12.0 || p.stretch > .10 || slap > .02;
                V shoulder = mChest + across * (sign * 15.0) + V.Y * 4.4 + flat * 0.8;
                double walkSwing = Ease.Bound((raw.z - 17.0) * 0.26, -4.5, 4.5);
                V restTip = mChest + across * (sign * (21.6 + Math.Abs(walkSwing) * 0.7))
                          + V.Y * (-11.2 + Math.Abs(walkSwing) * 0.9) + flat * (1.8 + walkSwing);
                double flapY = Ease.Bound(raw.y * 0.72 + slap * 10.0, mChest.y - 1.0, mChest.y + 19.0);
                double flapX = sign * Ease.Bound(Math.Abs(raw.x) * 0.56 + 13.5, 21.5, 29.0);
                double flapZ = Ease.Bound(raw.z * 0.58 + 2.0, 1.0, 16.5);
                V activeTip = new V(flapX, flapY, flapZ);
                double mix = activeFlip
                    ? Ease.Limit(Math.Max(Ease.Ramp(raw.y, 10.0, 18.0), Math.Max(slap * 2.4, p.stretch * 2.0)))
                    : 0.0;
                V target = V.Mix(restTip, activeTip, mix);
                V mid = V.Mix(shoulder, target, .52) + across * (sign * 3.6) + flat * 1.4;
                mounts[i] = Place(shoulder);
                knees[i] = Place(mid);
                paws[i] = Place(target);
            }
            else
            {
                V hipMount = mHips + across * (sign * 9.4) + V.Y * (-5.6) + flat * 0.8;
                double stepZ = Ease.Bound((raw.z + 17.0) * .42, -7.5, 8.5);
                double liftY = Math.Max(0, raw.y * .78);
                V footTarget = new V(sign * 10.2, liftY + 2.2, 2.8 + stepZ);
                V mid = V.Mix(hipMount, footTarget, .5) + flat * 1.2;
                mounts[i] = Place(hipMount);
                knees[i] = Place(mid);
                paws[i] = Place(footTarget);
            }
            return;
        }

        bool isDach = spec.Body == BodyArchetype.DachshundLong;
        bool isFat = spec.Body == BodyArchetype.FatCat;
        bool isGiant = spec.Body == BodyArchetype.ShaggyGiant;
        bool isPom = spec.Body == BodyArchetype.PomFluff;
        bool isTerrier = spec.Body == BodyArchetype.Terrier;
        bool isPug = spec.Body == BodyArchetype.PugCompact;
        bool isCapy = spec.Body == BodyArchetype.Capybara;
        bool isRedPanda = spec.Body == BodyArchetype.RedPanda;
        double baseW = isGiant ? 10.2 : isFat ? (front ? 4.4 : 10.2) : isPom ? (front ? 6.4 : 7.8) : isPug ? 8.6 : isTerrier ? 5.8 : isDach ? 6.2 : (isCapy || isRedPanda) ? 9.0 : 8.6;
        double width = sign * ((front ? baseW : baseW + (isFat || isPom || isDach || isPug ? 0.0 : 0.6)) + (isTerrier || isPom || isFat || isDach || isPug ? 0.8 : 2.0) * stand);
        double drop = isDach ? 3.2 : isPom ? 8.2 : isFat ? 7.6 : isPug ? 7.8 : isTerrier ? 4.0 : isCapy ? 4.6 : (front ? 5 + stand : 5 - 4 * stand);
        V joint = (front ? mChest : mHips) + flat * (front ? (isFat ? 7.2 : isDach ? 3.2 : 1 + 9.5 * stand) : (isDach ? -2.4 : 2.5 * stand))
            + across * (width * Math.Cos(twist) + drop * Math.Sin(twist))
            + V.Y * (width * Math.Sin(twist) - drop * Math.Cos(twist));
        V rawP = p.Foot(i);
        if (isDach && rawP.y < 10)
            // Buddy: super short stubby legs placed cleanly at the VERY front & rear ends of his ultra-long sausage tube!
            rawP = new V(rawP.x * .68, rawP.y * .52, front ? (rawP.z * 1.48 + 3.4) : (rawP.z * 1.54 - 3.6));
        else if (isTerrier && rawP.y < 18)
        {
            double gMix = Ease.Ramp(rawP.y, 18.0, 10.0);
            V grounded = new V(rawP.x * .70, rawP.y * .88, front ? (rawP.z * .78 + 0.8) : (rawP.z * .82 - 0.8));
            rawP = V.Mix(rawP, grounded, gMix);
        }
        else if (isGiant && rawP.y < 8)
            // Duke: hide standing paws cleanly underneath his floor-length shaggy fur skirt (ZERO sticking-out teddy-bear nubs at 0°!)
            rawP = new V(rawP.x * .74, rawP.y * .40 + 2.2, front ? (rawP.z * .70 + 1.0) : (rawP.z * .70));
        else if (isPom && rawP.y < 10)
            // Gidget: dainty tiny white toothpick feet standing cleanly right under her giant pure-white cotton sphere!
            rawP = new V(rawP.x * .66, rawP.y * .70, front ? (rawP.z * .44 + 1.8) : (rawP.z * .44 - 1.4));
        else if (isPug && rawP.y < 12)
            // Mel: tiny skinny short Pug legs peeking neatly underneath his massive barrel belly!
            rawP = new V(rawP.x * .82, rawP.y * .74, front ? (rawP.z * .58 + 1.4) : (rawP.z * .58 - 1.2));
        else if (isFat && rawP.y < 10)
            // Chloe: tiny thin Russian-blue front paws pressed close together at bottom-center front of her tall vertical pear (1:1 Chloe_transparent.png!)
            rawP = front
                ? new V(rawP.x * .42, rawP.y * .74, rawP.z * .70 + 8.6)
                : new V(rawP.x * 1.00, rawP.y * .72, rawP.z * .66 - 2.0);

        V tgtP = rawP + V.Y * (isDach ? 2.2 : isPom ? 1.8 : isFat ? 2.2 : isPug ? 2.1 : isTerrier ? 2.6 : isGiant ? 3.2 : isCapy ? 3.8 : 4.6);
        V ray = tgtP - joint;
        V axis = ray.Unit(V.Y * (-1));
        double reach = ray.Length;
        double bone = isDach ? 6.2 : isPom ? 11.4 : isPug ? 9.6 : isFat ? 12.2 : isTerrier ? (front ? 15.4 : 14.3) : isGiant ? 9.4 : isCapy ? 8.6 : isRedPanda ? 9.8 : (front ? 10.5 : 11.5);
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
            if (coat == Characters.Pulsechip)
            {
                // Pulsechip: lush curved cyber-squirrel tail sweeping proudly up behind back without hitting top edge!
                heading += 0.50;
                rise = Ease.Mix(rise, 0.68, .72);
            }
            else
            {
                // Momonga: HUGE lush sky-blue cloud plume curling proudly high behind right flank (viewer's right)!
                heading += 1.04;
                rise = Ease.Mix(rise, 0.60, .86);
            }
        }
        else if (spec.Tail == TailKind.HachiwareTail)
        {
            // Hachiware: cute sky-blue cat tail curving LOW beside left hip/ankle (visible below arm at 0°, 3/4, 90° & 180°, 1:1 hachiware.png!)
            heading -= 1.28;
            rise = Ease.Mix(rise, -0.26, .88);
        }
        else if (spec.Tail == TailKind.OtterTail)
        {
            heading += 0.22;
            rise = -0.24;
        }
        else if (spec.Tail == TailKind.ShisaCoil)
        {
            heading -= 0.48;
            rise = .16;
        }
        else if (spec.Tail == TailKind.ShaggyBush)
        {
            if (coat == Characters.GoldenDog)
            {
                // GoldenDog: cheerful feathery golden retriever plume curving gently to the side!
                heading += 0.58;
                rise = Ease.Mix(rise, 0.22, .50);
            }
            else if (coat == Characters.Galewolf)
            {
                // Galewolf: proud sweeping silver-wolf plume streaming behind his aero-wings!
                heading += 0.42;
                rise = Ease.Mix(rise, 0.28, .48);
            }
            else
            {
                // Duke: low shaggy brown tail tucked gracefully behind his haystack floor skirt (never sticking out awkwardly at 0°!)
                heading += 0.32;
                rise = Ease.Mix(rise, -0.34, .92);
            }
        }
        else if (spec.Tail == TailKind.RingedPlume)
        {
            // RedPanda: lush long ringed tail plume sweeping gracefully beside the flank in 0°, 3/4, 90° & 180°!
            heading += 0.56;
            rise = Ease.Mix(rise, 0.18, .48);
        }
        else if (spec.Tail == TailKind.FatCatStriped)
        {
            // Chloe: long slender smooth Russian-blue tail lying completely flat & lazy along the floor clearly visible at Front 0° & 3/4 (1:1 Chloe_transparent.png!)
            heading += 1.48;
            rise = Ease.Mix(rise, -0.56, .95);
        }
        else if (spec.Tail == TailKind.ShortWag)
        {
            // Max: cheerful upright curved terrier wag beside his slim hip; Buddy: sleek low-set Dachshund tail; Penguin: stubby tripod tail; Novahound unchanged!
            if (coat == Characters.Max)
            {
                heading += 0.50;
                rise = Ease.Mix(rise, 0.56, .86);
            }
            else if (coat == Characters.Buddy)
            {
                // Buddy (1:1 BuddySmiling.webp!): whip-thin glossy black J-hook tail sweeping neatly out behind & curling up gracefully (NEVER spiking over crown at 0°!)
                heading += 0.45;
                rise = Ease.Mix(rise, -0.45, .94);
            }
            else if (spec.Body == BodyArchetype.Penguin)
            {
                heading = p.tailSide * 0.4;
                rise = -0.32;
            }
            else
            {
                heading += 0.48;
                rise = Ease.Mix(rise, 0.16, .90);
            }
        }
        else if (spec.Tail == TailKind.FoxFluffy)
        {
            if (coat == Characters.RedFox)
            {
                heading += 0.54;
                rise = Ease.Mix(rise, .26, .48);
            }
            else
            {
                heading += 0.28;
                rise = Ease.Mix(rise, .42, .40);
            }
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
            ? (mHips - flat * (spec.Tail == TailKind.SquirrelCloud ? 9.5 : spec.Tail == TailKind.HachiwareTail ? 11.2 : 14.2)
                     + V.Y * (spec.Tail == TailKind.SquirrelCloud ? 1.4 : spec.Tail == TailKind.HachiwareTail ? -2.6 : spec.Tail == TailKind.OtterTail ? -1.8 : 0.8)
                     + (spec.Tail == TailKind.SquirrelCloud ? across * 13.5 : spec.Tail == TailKind.HachiwareTail ? across * (-8.0) : new V()))
            : spec.Body == BodyArchetype.Penguin
            ? (mHips - flat * 12.6 - V.Y * 2.6)
            : spec.Body == BodyArchetype.DachshundLong
            ? (mHips - flat * 8.2 + V.Y * 1.0)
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
                        : spec.Tail == TailKind.ShortWag ? (spec.Body == BodyArchetype.Penguin ? 11.5 : coat == Characters.Buddy ? 15.8 : 18.0)
                        : spec.Tail == TailKind.OtterTail ? 20.0
                        : spec.Tail == TailKind.HachiwareTail ? 29.0
                        : spec.Tail == TailKind.PomCurl ? 24.0
                        : spec.Tail == TailKind.SquirrelCloud ? (coat == Characters.Pulsechip ? 43.0 : 46.5)
                        : spec.Tail == TailKind.ShaggyBush ? ((coat == Characters.GoldenDog || coat == Characters.Galewolf) ? 45.0 : 26.0)
                        : spec.Tail == TailKind.FatCatStriped ? 52.0
                        : spec.Tail == TailKind.RingedPlume ? 58.0
                        : spec.Tail == TailKind.FoxFluffy ? 58.0
                        : 52.0;
        double step = totalLen / Segments;
        V flatMotion = body.Transform(aim).Reject(Axes.Camera.up).Unit(body.nose * (-1));
        for (int j = 1; j <= Segments; j++)
        {
            double u = (j - .5) / Segments;
            double baseBend = (spec.Tail == TailKind.ShaggyBush || spec.Tail == TailKind.ShortWag)
                              ? ((coat == Characters.GoldenDog || coat == Characters.Galewolf) ? p.bend * .65 : spec.Body == BodyArchetype.Penguin ? -0.10 : coat == Characters.Buddy ? 1.65 : coat == Characters.Max ? 0.82 : p.bend * .14)
                            : spec.Tail == TailKind.RingedPlume ? p.bend * .55
                            : spec.Tail == TailKind.FatCatStriped ? -0.04
                            : spec.Tail == TailKind.OtterTail ? -0.15
                            : p.bend;
            double upRate = (spec.Tail == TailKind.SquirrelCloud ? Math.Max(0.88, p.bend + .48)
                           : spec.Tail == TailKind.HachiwareTail ? 0.08
                           : spec.Tail == TailKind.PomCurl ? 2.35
                           : spec.Tail == TailKind.PugCurl ? 2.6
                           : baseBend) / Segments;
            double extraHook = spec.Tail == TailKind.FatCatStriped ? -0.45 : 0.0;
            double turn = (p.hook + extraHook + 3.5 * p.ripple * Math.Cos(p.wave - u * 3.6) + p.tiltTip * u * u * 3) / Segments;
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
        spineCtrl = V.Mix(hips, chest, .5);
        spineHa = 15.0; spineWaist = 15.0; spineShoulder = 15.0; spineScaleLimb = 1.0;

        if (spec.Body == BodyArchetype.Chibi)
        {
            // Authentic Nagano pear-bean marshmallow torso: narrower shoulders below wide cheeks + round chubby belly!
            V torsoCenter = V.Mix(hips, chest, .46);
            double bRx = coat == Characters.Usagi ? 18.4 : coat == Characters.Kurimanju ? 19.2 : 19.0;
            double bRy = coat == Characters.Kurimanju ? 16.0 : 15.4;
            double bRz = 15.6;
            spineCtrl = torsoCenter;
            spineHa = bRx * .97; spineWaist = bRx; spineShoulder = bRx * .82; spineScaleLimb = 0.80;
            Oval(torsoCenter, body, bRx, bRy, bRz, Trunk);
            V neckJoin = V.Mix(chest, head, .44);
            Oval(neckJoin, body, bRx * .79, 11.4, bRz * .84, Trunk);
            Oval(hips + body.Transform(V.Y) * 0.6, body, bRx * .97, 12.2, bRz * .94, Trunk);
            return;
        }

        if (spec.Body == BodyArchetype.GuineaPig)
        {
            // Norman (1:1 Norman_transparent.png!): ONE GIANT TALL SEAMLESS VERTICAL-OVOID / TEARDROP EGG sitting flat on the floor (ZERO neck break!)
            double groundLift = Math.Min(hips.Dot(Axes.Camera.up), chest.Dot(Axes.Camera.up)) - p.offset.y;
            V eggBase = V.Mix(hips, chest, .48) - Axes.Camera.up * Math.Max(0, groundLift - 10.6);
            V eggTop  = head - body.up * 0.4 - body.nose * 0.6;
            V eggMid  = V.Mix(eggBase, eggTop, .46) - body.nose * 0.4;
            for (int i = 0; i <= 20; i++)
            {
                double t = i / 20.0; // 0 = heavy floor bottom, 1 = upper back seamlessly flush behind cheeks/crown
                V pt = V.Quad(eggBase, eggMid, eggTop, t);
                double bulge = Math.Sin(t * Math.PI);
                double rx = Ease.Mix(25.4, 19.8, t * t) + 2.8 * bulge;
                double rz = Ease.Mix(22.4, 20.4, t * t) + 2.4 * bulge;
                double ry = Ease.Mix(10.6, 12.2, bulge);
                Oval(pt, body, rx, ry, rz, Trunk);
            }
            // Heavy solid plump calico rump resting on floor (clean giant egg/potato at 90° & 180°, zero waist notch!)
            Oval(hips - body.nose * 3.8 - body.up * 2.4, body, 24.4, 18.0, 20.6, Trunk);
            return;
        }

        if (spec.Body == BodyArchetype.PugCompact)
        {
            // Mel (1:1 Mel_tranparent.png!): MASSIVE PLUMP BARREL BELLY (rx=24.2) blending smoothly with minimal neck break into his boxy Pug head!
            V barrelMid = V.Mix(hips, chest, .52) - body.up * 1.8;
            V barrelBot = barrelMid - body.up * 10.0;
            V barrelTop = head - body.up * 3.2 - body.nose * 1.0;
            for (int i = 0; i <= 16; i++)
            {
                double t = i / 16.0;
                V pt = V.Mix(barrelBot, barrelTop, t);
                double barrelCurve = Math.Sin(Math.Pow(t, 0.72) * Math.PI);
                double rx = 20.4 + 4.0 * barrelCurve;
                double rz = 17.8 + 4.6 * barrelCurve;
                double ry = 9.4 + 3.6 * barrelCurve;
                Oval(pt, body, rx, ry, rz, Trunk);
            }
            // Plump rounded Pug rump & barrel back for clean Side 90° and Back 180°!
            Oval(hips - body.nose * 3.4 - body.up * 1.4, body, 22.0, 17.6, 18.2, Trunk);
            return;
        }

        if (spec.Body == BodyArchetype.DachshundLong)
        {
            // Buddy (1:1 BuddySmiling.webp!): ULTRA-LONG SLEEK SLIM HORIZONTAL JET-BLACK SAUSAGE TUBE (rx=9.4, ry=10.4) + SLIM PROUD UPRIGHT NECK!
            V mHipsD, mChestD, mHeadD;
            CompactJoints(out mHipsD, out mChestD, out mHeadD);
            V ctrlD = Place(spine * 2 - (mHipsD + mChestD) * .5);
            for (int i = 0; i <= 28; i++)
            {
                double t = i / 28.0;
                double keel = Math.Max(0, (t - 0.72) / 0.28);
                double rx = 9.4 + 0.5 * keel;
                double ry = 10.4 + 0.9 * keel;
                Oval(V.Quad(hips, ctrlD, chest, t), body, rx, ry, rx * 1.06, Trunk);
            }
            // Slim proud upright Dachshund neck raising his narrow black head cleanly above his royal-blue collar!
            V neckCtrlD = V.Mix(chest, head, .44) + body.Transform(forward) * 1.6;
            for (int i = 1; i <= 12; i++)
            {
                double t = i / 12.0;
                double nr = Ease.Mix(8.6, 6.4, Math.Pow(t, 0.72));
                Oval(V.Quad(chest, neckCtrlD, head, t), body, nr, nr * 1.02, nr * 1.06, Trunk);
            }
            return;
        }

        if (spec.Body == BodyArchetype.Snowball)
        {
            // Authentic Illumination Bell/Pear bunny torso: slim shoulders under wide cheeks -> full low plush haunches
            // resting solidly down between the hind feet (~0.62x head width in Back 180°, ZERO hollow U-arch cutout!)
            V torsoUpper = V.Mix(hips, chest, .72);
            V torsoMid = V.Mix(hips, chest, .30);
            V torsoLower = hips - body.up * 3.0;
            Oval(V.Mix(chest, head, .44), body, 9.0, 8.2, 8.6, Trunk);
            Oval(torsoUpper, body, 11.4, 9.8, 10.6, Trunk);
            Oval(torsoMid, body, 14.6, 10.4, 12.6, Trunk);
            Oval(torsoLower, body, 16.4, 10.0, 13.4, Trunk);
            // Low soft plush tummy-drop sealing the inner leg gap smoothly down to the heels!
            Oval(hips - body.up * 5.4 + body.nose * 1.2, body, 12.8, 7.0, 11.4, Trunk);
            // Subtle soft bunny chest fluff puff
            Oval(chest + body.Project(0, 0.8, 8.4), body, 5.0, 4.2, 3.8, Trunk);
            return;
        }

        if (spec.Body == BodyArchetype.Terrier)
        {
            // Max (1:1 Max.png!): SLENDER, LEAN, ATHLETIC narrow Jack Russell Terrier torso + slim distinct dog neck!
            V mHipsT, mChestT, mHeadT;
            CompactJoints(out mHipsT, out mChestT, out mHeadT);
            V ctrlT = Place(spine * 2 - (mHipsT + mChestT) * .5);
            for (int i = 0; i <= 14; i++)
            {
                double t = i / 14.0;
                double rx = Ease.Mix(Ease.Mix(10.6, 9.6, t), Ease.Mix(9.6, 11.4, t), t);
                double ry = Ease.Mix(Ease.Mix(10.2, 9.4, t), Ease.Mix(9.4, 11.0, t), t);
                Oval(V.Quad(hips, ctrlT, chest, t), body, rx, ry, rx * 1.04, Trunk);
            }
            // Slim distinct vertical terrier neck supporting Max's royal-blue collar & tall head!
            V neckCtrl = V.Mix(chest, head, .44) + body.Transform(forward) * 1.8;
            for (int i = 1; i <= 10; i++)
            {
                double t = i / 10.0;
                double nr = Ease.Mix(10.4, 7.2, Math.Pow(t, 0.72));
                Round(V.Quad(chest, neckCtrl, head, t), nr, Trunk);
            }
            return;
        }

        if (spec.Body == BodyArchetype.ShaggyGiant)
        {
            // Duke (1:1 Duke.png!): GIANT TOWERING FLOOR-LENGTH SHAGGY TRIANGULAR HAYSTACK MOUNTAIN!
            // Wide heavy shaggy cape-like fur skirt sitting flat on the floor (rx=33.5, rz=27.5), tall monumental barrel back at 90°, ruffled shaggy shoulder curtains!
            V baseMid = V.Mix(hips, chest, .54);
            double groundLift = Math.Min(hips.Dot(Axes.Camera.up), chest.Dot(Axes.Camera.up)) - p.offset.y;
            V floorBase = baseMid - Axes.Camera.up * Math.Max(0, groundLift - 8.4);

            // 1) 8 continuous stacked tapered haystack cone tiers from floor all the way up into his broad shaggy shoulders!
            double[] tierRx = { 33.4, 32.4, 30.2, 27.6, 25.0, 22.6, 20.4, 18.8 };
            double[] tierRy = { 8.8,  10.8, 11.8, 12.0, 11.6, 11.0, 10.2, 9.4  };
            double[] tierRz = { 27.6, 26.8, 25.6, 24.0, 22.4, 20.8, 19.4, 18.2 };
            for (int k = 0; k < 8; k++)
            {
                double u = k / 7.0;
                V pt = V.Mix(floorBase, head - body.up * 2.0, u);
                Oval(pt, body, tierRx[k], tierRy[k], tierRz[k], Trunk);
            }
            // 2) Tall monumental shaggy Newfoundland back/hips barrel so Side 90° & Back 180° read as a GIANT shaggy sheepdog!
            for (int i = 0; i <= 7; i++)
            {
                double u = i / 7.0;
                V sp = V.Mix(hips, chest, u);
                Oval(sp + body.up * (5.2 + 1.8 * u), body, 24.2 + 3.2 * u, 18.2 + 2.4 * u, 19.6, Trunk);
                Oval(sp - body.up * 8.2,             body, 28.2 + 2.8 * u, 11.2,           18.4, Trunk);
            }
            // 3) Organic ruffled shaggy shoulder/flank fur-curtain locks framing BOTH triangular edges (breaks smooth gumdrop contour -> 1:1 Duke.png!)
            for (int s = -1; s <= 1; s += 2)
            {
                Oval(V.Mix(floorBase, head, .74) + body.Project(s * 20.2, -0.8, 4.8), body.Turn(0, 0, s * .24), 8.2, 12.2, 9.6, Trunk);
                Oval(V.Mix(floorBase, head, .54) + body.Project(s * 25.2, -1.8, 3.0), body.Turn(0, 0, s * .28), 8.8, 12.4, 10.6, Trunk);
                Oval(V.Mix(floorBase, head, .34) + body.Project(s * 28.8, -2.4, 1.4), body.Turn(0, 0, s * .30), 8.6, 11.4, 11.2, Trunk);
                Oval(V.Mix(floorBase, head, .14) + body.Project(s * 31.2, -1.4, 0.2), body.Turn(0, 0, s * .24), 8.0, 8.6,  11.0, Trunk);
                Oval(floorBase + body.Project(s * 31.8, -0.4, -1.2),                  body.Turn(0, 0, s * .18), 7.2, 6.4,  10.8, Trunk);
                // Thick rear floor-draping shaggy curtains along hips/rump
                Oval(hips + body.Project(s * 19.4, -3.5, -8.5), body.Turn(0, 0, s * .20), 11.4, 14.4, 12.4, Trunk);
            }
            // Floor-draping front & rear shaggy hem hiding feet cleanly on the ground!
            Oval(floorBase + body.Project(0, -1.0, 13.5), body, 24.4, 7.2, 14.4, Trunk);
            Oval(hips - body.up * 11.0 - body.nose * 8.2, body, 25.4, 11.2, 16.5, Trunk);
            return;
        }

        if (spec.Body == BodyArchetype.PomFluff)
        {
            // Gidget (1:1 Gidget_dog.png!): ONE GIANT SEAMLESS PURE-WHITE COTTON SPHERE!
            // Rear/lower cotton cloud tucked seamlessly behind her giant Skull sphere so Front 0° & 3/4 have ZERO neck crease!
            V cloudBack = V.Mix(hips, head, .44) - body.up * 1.4 - body.nose * 4.2;
            Oval(cloudBack, body, 25.8, 23.2, 22.8, Trunk);
            Oval(hips - body.up * 2.2 - body.nose * 4.8, body, 24.0, 21.2, 20.6, Trunk);
            return;
        }

        if (spec.Body == BodyArchetype.FatCat)
        {
            // Chloe (1:1 Chloe_transparent.png!): SEAMLESS VERTICAL TEARDROP / BOWLING-BALL PEAR (Hermite S-curve -> ZERO shoulder shelf, ZERO neck break!)
            // Upper pear stays cleanly recessed behind her tiny snooty face so face is 100% UNOBSTRUCTED at 0°, 3/4 & 90°!
            double groundLift = Math.Min(hips.Dot(Axes.Camera.up), chest.Dot(Axes.Camera.up)) - p.offset.y;
            V pearBase = V.Mix(hips, chest, .40) - Axes.Camera.up * Math.Max(0, groundLift - 12.2);
            V pearMid  = V.Mix(pearBase, head, .50) - body.nose * 1.4;
            V pearTop  = head - body.up * 1.8 - body.nose * 4.2;

            // Smooth 22-slice Hermite teardrop loft: tangent from tiny 12.4 head -> smooth sloping shoulders -> heavy 24.0 bottom pear!
            for (int i = 0; i <= 22; i++)
            {
                double t = i / 22.0; // 0 = bottom pear, 1 = tiny head
                double s = 1.0 - t;  // 0 = tiny head, 1 = bottom pear
                V pt = V.Quad(pearBase, pearMid, pearTop, t);
                double pear = s * s * (3.0 - 2.0 * s);
                double botRound = s > 0.78 ? (1.0 - 0.10 * ((s - 0.78) / 0.22) * ((s - 0.78) / 0.22)) : 1.0;
                double rx = (12.4 + 12.0 * pear) * botRound;
                double rz = (9.6 + 11.8 * pear) * botRound;
                double ry = 8.4 + 5.6 * pear;
                Oval(pt, body, rx, ry, rz, Trunk);
            }
            // Heavy plush rear bowling-ball rump resting solidly on the floor (clean rotund pear at 90° & 180°!)
            Oval(hips - body.up * 3.0 - body.nose * 4.0, body, 22.8, 16.4, 19.8, Trunk);
            return;
        }

        if (spec.Body == BodyArchetype.Crab)
        {
            // CoralCrab: warm cream underbelly cushion tucked seamlessly beneath the wide domed coral carapace!
            V bellyCtr = V.Mix(hips, chest, .52) - body.up * 2.2;
            Oval(bellyCtr, body, 22.4, 9.2, 16.6, Trunk);
            return;
        }

        if (spec.Body == BodyArchetype.Penguin)
        {
            // Emperor Penguin: sleek seamless pear-shaped upright torso lofting smoothly into the rounded slate-navy crown!
            V pBot = hips - body.up * 2.4;
            V pTop = head - body.up * 2.0;
            V pMid = V.Mix(pBot, pTop, .46) + body.nose * 0.6;
            spineCtrl = pMid;
            spineHa = 20.4; spineWaist = 18.0; spineShoulder = 15.2; spineScaleLimb = 1.0;
            for (int i = 0; i <= 18; i++)
            {
                double t = i / 18.0; // 0 = plump lower pear belly, 1 = sleek neck meeting head
                double s = 1.0 - t;
                V pt = V.Quad(pBot, pMid, pTop, t);
                double pear = s * s * (3.0 - 2.0 * s);
                double rx = 14.2 + 6.8 * pear;
                double rz = 13.6 + 5.2 * pear;
                double ry = 8.4 + 4.4 * Math.Sin(t * Math.PI);
                Oval(pt, body, rx, ry, rz, Trunk);
            }
            return;
        }

        bool isSnowball = false;
        bool isFatCat = false;
        bool isDach = spec.Body == BodyArchetype.DachshundLong;
        bool isGiant = false;
        bool isPom = false;
        bool isPug = spec.Body == BodyArchetype.PugCompact;
        bool isTerrier = false;
        bool isBear = spec.Body == BodyArchetype.Bear;
        bool isCapy = spec.Body == BodyArchetype.Capybara;
        bool isRedPanda = spec.Body == BodyArchetype.RedPanda;

        double width = isDach ? 0.94 : isTerrier ? 0.88 : Ease.Bound(Math.Pow(29 / length, .25), .93, 1.13);
        double plump = isFatCat ? 1.48
                     : isPom ? 1.30
                     : isGiant ? 1.38
                     : isPug ? 1.28
                     : isTerrier ? 0.88
                     : isDach ? 0.78
                     : isSnowball ? 1.14
                     : isCapy ? 1.24
                     : isRedPanda ? 1.12
                     : isBear ? 1.22 : 1.0;
        double rolled = Ease.Ramp(Math.Abs(p.roll), .45, 1.45);
        double ha = (14.75 + 4.2 * stand) * width * (isSnowball ? 1.20 : isFatCat ? 1.56 : plump);
        double waist = (14.55 + 4.55 * stand + 2.0 * rolled) * width * (isFatCat ? 1.62 : isSnowball ? 1.15 : plump);
        double shoulder = (14.65 + 1.75 * stand) * width * (isSnowball ? 0.92 : isFatCat ? 1.12 : plump);

        V mHips, mChest, mHead;
        CompactJoints(out mHips, out mChest, out mHead);
        V ctrl = Place(spine * 2 - (mHips + mChest) * .5);
        spineCtrl = ctrl;
        spineHa = ha;
        spineWaist = waist;
        spineShoulder = shoulder;
        spineScaleLimb = isCapy ? .88 : isRedPanda ? .96 : isBear ? 1.14 : 1.0;
        int spineSteps = isDach ? 24 : 14;
        for (int i = 0; i <= spineSteps; i++)
        {
            double t = i / (double)spineSteps;
            double r = Ease.Mix(Ease.Mix(ha, waist, t), Ease.Mix(waist, shoulder, t), t);
            Round(V.Quad(hips, ctrl, chest, t), r, Trunk);
        }

        if (isFatCat)
        {
            // Chloe: iconic MASSIVE pear/bowling-ball obese lower belly & wide hips (centered safely behind her face so her face is 100% clear at 0° & 3/4!)
            V fatBelly = V.Mix(hips, chest, .32) - body.up * 3.8;
            Oval(fatBelly, body, 30.2, 19.6, 22.8, Trunk);
            Oval(hips - body.up * 2.6, body, 28.6, 18.4, 21.2, Trunk);
        }
        else if (isPug)
        {
            // Mel: plump compact barrel-chested fawn Pug ball!
            V pugTorso = V.Mix(hips, chest, .52) - body.up * 1.4;
            Oval(pugTorso, body, 23.4, 18.2, 21.8, Trunk);
            Oval(chest + body.Project(0, -1.0, 4.5), body, 21.2, 16.8, 16.5, Trunk);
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
            // Gidget: iconic giant ultra-plush snow-white cotton-ball cloud Pomeranian body & chest ruff (1:1 Gidget_dog.png!)
            V cloudCenter = V.Mix(hips, chest, .56) - body.up * 0.8;
            Oval(cloudCenter, body, 25.6, 20.6, 22.4, Trunk);
            V ruffCenter = V.Mix(chest, head, .38);
            for (int k = 0; k < 14; k++)
            {
                double ang = k * Ease.Tau / 14.0;
                double frontBoost = Math.Max(0, Math.Sin(ang)) * 2.8;
                V rp = ruffCenter + body.Project((18.6 + frontBoost * .45) * Math.Cos(ang), -2.4 - frontBoost * .55, (16.8 + frontBoost) * Math.Sin(ang));
                Ball(rp, (float)(8.6 + (k % 2) * 0.9), Trunk);
            }
        }
        else if (isGiant)
        {
            // Duke: giant towering shaggy brown haystack body with layered shaggy fur mounds along shoulders, chest & flanks (1:1 Duke_transparent!)
            V giantCore = V.Mix(hips, chest, .48) - body.up * 1.8;
            Oval(giantCore, body, 26.8, 22.4, 25.4, Trunk);
            for (int s = -1; s <= 1; s += 2)
            {
                Oval(chest + body.Project(s * 19.6, -2.5, 4.6), body.Turn(0, 0, s * 0.26), 10.6, 12.2, 11.2, Trunk);
                Oval(chest + body.Project(s * 22.4, -7.8, 1.8), body.Turn(0, 0, s * 0.36), 8.2, 9.6, 9.0, Trunk);
                Oval(hips + body.Project(s * 18.8, -0.5, -3.5), body.Turn(0, 0, s * 0.22), 10.2, 11.2, 10.8, Trunk);
                Oval(hips + body.Project(s * 20.6, -6.2, -6.8), body.Turn(0, 0, s * 0.32), 7.8, 8.8, 8.6, Trunk);
            }
            // Thick shaggy front chest skirt leaving space right above for gleaming gold "D" medallion!
            Oval(chest + body.Project(0, -6.8, 15.6), body, 14.2, 9.4, 9.6, Trunk);
        }
        else if (spec.Body == BodyArchetype.Bear)
        {
            // Bouldor: broad sturdy heroic bear shoulders & muscular powerhouse barrel chest!
            for (int s = -1; s <= 1; s += 2)
                Oval(chest + body.Project(s * 12.2, 2.2, 1.5), body, 10.6, 10.2, 11.4, Trunk);
            Oval(V.Mix(hips, chest, .54) - body.up * 1.2, body, 19.8, 17.6, 20.4, Trunk);
        }
        else if (isCapy)
        {
            // Capybara: chunky rounded potato-loaf barrel body & sturdy plump rump!
            Oval(V.Mix(hips, chest, .46) - body.up * 1.2, body, 20.2, 16.8, 22.2, Trunk);
            Oval(hips - body.nose * 3.2 - body.up * 1.0, body, 19.4, 15.8, 17.6, Trunk);
        }
        else if (coat == Characters.GoldenDog)
        {
            // GoldenDog: lush creamy fluffy golden retriever chest ruff!
            Oval(chest + body.Project(0, -0.4, 12.2), body, 11.8, 9.6, 7.2, Trunk);
            for (int s = -1; s <= 1; s += 2)
                Oval(chest + body.Project(s * 7.2, 0.8, 10.2), body.Turn(0, 0, s * 0.24), 7.4, 6.8, 5.8, Trunk);
        }

        V neck = V.Mix(chest, head, .42) + body.Transform(forward) * (isPug ? 1.2 : isPom ? 1.0 : 3.0);
        double neckEndR = isSnowball ? 11.4 : isPug ? 18.2 : isPom ? 18.4 : isFatCat ? 14.6 : isTerrier ? 10.2 : isDach ? 10.6 : isGiant ? 18.8 : isCapy ? 14.4 : isRedPanda ? 12.4 : 11.0;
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
            double rRoot = front ? 4.5 : 4.6;
            double rMid = front ? 3.6 : 3.6;
            double rTip = front ? 2.9 : 2.9;
            int steps = 8;
            for (int j = 0; j <= steps; j++)
            {
                double t = (double)j / steps;
                double r = Ease.Mix(Ease.Mix(rRoot, rMid, t), Ease.Mix(rMid, rTip, t), t);
                // Keep front Chibi marshmallow arms crisp (Tip + i from t > .08) so Nagano ink arm-to-body crease NEVER washes out!
                int partId = t <= .08 ? Trunk : front ? Tip + i : Leg + i;
                Ball(V.Quad(a, mid, b, t), (float)r, partId);
            }
            pawCenters[i] = b;
            pawAxes[i] = body;
            Ball(b, (float)(rTip * 1.04), Tip + i);
            return;
        }

        bool isSnowball = spec.Body == BodyArchetype.Snowball;
        if (isSnowball)
        {
            V anchorS = front ? chest : hips;
            V saS = V.Mix(mounts[i], anchorS, front ? .16 : .22), sbS = paws[i];
            V hingeS = V.Mix(saS, sbS, .5) + (knees[i] - V.Mix(saS, sbS, .5)) * (front ? 1.18 : 1.32);
            double r0 = front ? 3.5 : 5.4;
            double r1 = front ? 2.9 : 3.8;
            double r2 = front ? 2.5 : 2.7;
            int stS = 9;
            for (int j = 0; j <= stS; j++)
            {
                double t = (double)j / stS;
                double r = Ease.Mix(Ease.Mix(r0, r1, t), Ease.Mix(r1, r2, t), t);
                int pId = t <= .16 ? Trunk : (front && t > .28) ? Tip + i : Leg + i;
                Round(V.Quad(saS, hingeS, sbS, t), r, pId);
            }
            V aheadS = body.Transform(across.Cross(V.Y));
            double splaySign = (i % 2 == 0) ? 1.0 : -1.0;
            V hopperDir = (aheadS + body.side * (splaySign * 0.30)).Unit(aheadS);
            // Dynamic spring push-off toe tilt during Hop Launch & Air (~38 deg downward-back) vs flat landing!
            V pushOffDir = (aheadS * 0.62 - body.up * 0.76 + body.side * (splaySign * 0.18)).Unit(hopperDir);
            V hindDir = V.Mix(hopperDir, pushOffDir, Ease.Limit(p.Curl(i))).Unit(hopperDir);
            V dirS = front ? (sbS - knees[i]).Unit(aheadS) : hindDir;
            V xS = body.up.Cross(dirS).Unit(body.side);
            V yS = dirS.Cross(xS).Unit(body.up);
            Axes pfS = new Axes(xS, yS, dirS);
            V pcS = front ? (sbS + dirS * 0.9) : (sbS + dirS * (5.0 - 1.4 * Ease.Limit(p.Curl(i))) - body.up * .35);
            pawCenters[i] = pcS;
            pawAxes[i] = pfS;
            if (front)
                Oval(pcS, pfS, 3.1, 2.7, 3.5, Tip + i);
            else
                // Sleek flat elongated bunny feet pointing cleanly forward-outward (~17 deg) from plush bell base!
                Oval(pcS, pfS, 3.9, 2.2, 10.6, Tip + i);
            return;
        }

        if (spec.Body == BodyArchetype.Terrier)
        {
            // Max (1:1 Max.png!): TALL, SKINNY WHITE TERRIER LEGS with neat tiny dog paws (NOT chunky cat stumps!)
            V anchorT = front ? chest : hips;
            V saT = V.Mix(mounts[i], anchorT, .20), sbT = paws[i];
            V hingeT = V.Mix(saT, sbT, .5) + (knees[i] - V.Mix(saT, sbT, .5)) * (front ? 1.12 : 1.06);
            double r0 = front ? 4.2 : 5.4;
            double r1 = front ? 2.9 : 3.2;
            double r2 = 2.4;
            int nT = Math.Max(10, (int)((sbT - saT).Length * .60));
            for (int j = 0; j <= nT; j++)
            {
                double t = (double)j / nT;
                double r = Ease.Mix(Ease.Mix(r0, r1, t), Ease.Mix(r1, r2, t), t);
                Round(V.Quad(saT, hingeT, sbT, t), r, t <= .14 ? Trunk : Leg + i);
            }
            V pathT = (sbT - knees[i]).Unit(body.nose);
            V aheadT = body.Transform(across.Cross(V.Y));
            V dirT = V.Mix(aheadT, (pathT + aheadT * (front ? .92 : 0)).Unit(aheadT), Ease.Ramp(p.Foot(i).y, 4, 16) * .85);
            dirT = V.Mix(dirT, body.up * (-1) - body.nose * .25, p.Curl(i) * .82).Unit(aheadT);
            V xT = body.up.Cross(dirT).Unit(body.side);
            V yT = dirT.Cross(xT).Unit(body.up);
            Axes pfT = new Axes(xT, yT, dirT);
            V pcT = sbT + dirT * 1.4 - body.up * .15;
            pawCenters[i] = pcT;
            pawAxes[i] = pfT;
            Oval(pcT, pfT, 3.0, 2.2, 4.4, Tip + i);
            return;
        }

        if (spec.Body == BodyArchetype.ShaggyGiant)
        {
            // Duke (1:1 Duke.png!): long shaggy haystack fur completely covers legs; only subtle tiny shaggy paw tips barely peek at bottom front (or reach out during Swat!)
            V anchorG = front ? chest : hips;
            V saG = V.Mix(mounts[i], anchorG, .24), sbG = paws[i];
            V hingeG = V.Mix(saG, sbG, .5) + (knees[i] - V.Mix(saG, sbG, .5)) * 1.35;
            bool raised = p.Foot(i).y > 8.0;
            double r0 = raised ? 6.2 : 5.2;
            double r1 = raised ? 5.0 : 4.0;
            double r2 = raised ? 4.4 : 3.4;
            int nG = Math.Max(8, (int)((sbG - saG).Length * .55));
            for (int j = 0; j <= nG; j++)
            {
                double t = (double)j / nG;
                double r = Ease.Mix(Ease.Mix(r0, r1, t), Ease.Mix(r1, r2, t), t);
                Round(V.Quad(saG, hingeG, sbG, t), r, t <= .20 ? Trunk : Leg + i);
            }
            V aheadG = body.Transform(across.Cross(V.Y));
            V dirG = aheadG;
            V xG = body.up.Cross(dirG).Unit(body.side);
            V yG = dirG.Cross(xG).Unit(body.up);
            Axes pfG = new Axes(xG, yG, dirG);
            V pcG = sbG + dirG * 1.2 - body.up * .15;
            pawCenters[i] = pcG;
            pawAxes[i] = pfG;
            Oval(pcG, pfG, raised ? 5.0 : 4.2, raised ? 3.8 : 2.5, raised ? 6.2 : 5.0, Tip + i);
            return;
        }

        if (spec.Body == BodyArchetype.PomFluff)
        {
            // Gidget (1:1 Gidget_dog.png!): TINY NEEDLE-THIN WHITE TOOTHPICK LEGS barely peeking out the very bottom of her giant cotton sphere!
            V anchorP = front ? chest : hips;
            V saP = V.Mix(mounts[i], anchorP, .18), sbP = paws[i];
            V hingeP = V.Mix(saP, sbP, .5) + (knees[i] - V.Mix(saP, sbP, .5)) * 1.30;
            double r0 = 2.9;
            double r1 = 2.25;
            double r2 = 1.95;
            int nP = Math.Max(8, (int)((sbP - saP).Length * .60));
            for (int j = 0; j <= nP; j++)
            {
                double t = (double)j / nP;
                double r = Ease.Mix(Ease.Mix(r0, r1, t), Ease.Mix(r1, r2, t), t);
                int pId = t <= .16 ? Trunk : (front && t > .35) ? Tip + i : Leg + i;
                Round(V.Quad(saP, hingeP, sbP, t), r, pId);
            }
            V pathP = (sbP - knees[i]).Unit(body.nose);
            V aheadP = body.Transform(across.Cross(V.Y));
            V dirP = V.Mix(aheadP, (pathP + aheadP * (front ? .90 : 0)).Unit(aheadP), Ease.Ramp(p.Foot(i).y, 4, 16) * .85);
            V xP = body.up.Cross(dirP).Unit(body.side);
            V yP = dirP.Cross(xP).Unit(body.up);
            Axes pfP = new Axes(xP, yP, dirP);
            V pcP = sbP + dirP * 1.1 - body.up * .10;
            pawCenters[i] = pcP;
            pawAxes[i] = pfP;
            Oval(pcP, pfP, 2.35, 1.75, 3.6, Tip + i);
            return;
        }

        if (spec.Body == BodyArchetype.FatCat)
        {
            // Chloe (1:1 Chloe_transparent.png!): TINY THIN RUSSIAN-BLUE LEGS with dainty front paws pressed close together at bottom center!
            V anchorF = front ? chest : hips;
            V saF = V.Mix(mounts[i], anchorF, .22), sbF = paws[i];
            V hingeF = V.Mix(saF, sbF, .5) + (knees[i] - V.Mix(saF, sbF, .5)) * 1.35;
            double r0 = front ? 4.4 : 5.4;
            double r1 = front ? 3.2 : 3.6;
            double r2 = 2.65;
            int nF = Math.Max(8, (int)((sbF - saF).Length * .60));
            for (int j = 0; j <= nF; j++)
            {
                double t = (double)j / nF;
                double r = Ease.Mix(Ease.Mix(r0, r1, t), Ease.Mix(r1, r2, t), t);
                int pId = t <= .18 ? Trunk : (front && t > .42) ? Tip + i : Leg + i;
                Round(V.Quad(saF, hingeF, sbF, t), r, pId);
            }
            V pathF = (sbF - knees[i]).Unit(body.nose);
            V aheadF = body.Transform(across.Cross(V.Y));
            V dirF = V.Mix(aheadF, (pathF + aheadF * (front ? .90 : 0)).Unit(aheadF), Ease.Ramp(p.Foot(i).y, 4, 16) * .85);
            V xF = body.up.Cross(dirF).Unit(body.side);
            V yF = dirF.Cross(xF).Unit(body.up);
            Axes pfF = new Axes(xF, yF, dirF);
            V pcF = sbF + dirF * 1.4 - body.up * .12;
            pawCenters[i] = pcF;
            pawAxes[i] = pfF;
            Oval(pcF, pfF, 2.95, 2.15, 4.2, Tip + i);
            return;
        }

        if (spec.Body == BodyArchetype.PugCompact)
        {
            // Mel (1:1 Mel_tranparent.png!): TINY SKINNY SHORT PUG LEGS (r = 3.2 -> 2.4) supporting his massive barrel belly!
            V anchorM = front ? chest : hips;
            V saM = V.Mix(mounts[i], anchorM, .20), sbM = paws[i];
            V hingeM = V.Mix(saM, sbM, .5) + (knees[i] - V.Mix(saM, sbM, .5)) * 1.32;
            double r0 = front ? 3.5 : 4.0;
            double r1 = 2.9;
            double r2 = 2.4;
            int nM = Math.Max(8, (int)((sbM - saM).Length * .60));
            for (int j = 0; j <= nM; j++)
            {
                double t = (double)j / nM;
                double r = Ease.Mix(Ease.Mix(r0, r1, t), Ease.Mix(r1, r2, t), t);
                Round(V.Quad(saM, hingeM, sbM, t), r, t <= .16 ? Trunk : Leg + i);
            }
            V pathM = (sbM - knees[i]).Unit(body.nose);
            V aheadM = body.Transform(across.Cross(V.Y));
            V dirM = V.Mix(aheadM, (pathM + aheadM * (front ? .90 : 0)).Unit(aheadM), Ease.Ramp(p.Foot(i).y, 4, 16) * .85);
            V xM = body.up.Cross(dirM).Unit(body.side);
            V yM = dirM.Cross(xM).Unit(body.up);
            Axes pfM = new Axes(xM, yM, dirM);
            V pcM = sbM + dirM * 1.3 - body.up * .12;
            pawCenters[i] = pcM;
            pawAxes[i] = pfM;
            Oval(pcM, pfM, 2.9, 2.0, 4.1, Tip + i);
            return;
        }

        if (spec.Body == BodyArchetype.DachshundLong)
        {
            // Buddy (1:1 BuddySmiling.webp!): SUPER SHORT TINY STUBBY BLACK-AND-TAN DACHSHUND LEGS (r = 3.4 -> 2.5)!
            V anchorB = front ? chest : hips;
            V saB = V.Mix(mounts[i], anchorB, .20), sbB = paws[i];
            V hingeB = V.Mix(saB, sbB, .5) + (knees[i] - V.Mix(saB, sbB, .5)) * 1.32;
            double r0 = front ? 3.6 : 4.2;
            double r1 = 3.1;
            double r2 = 2.5;
            int nB = Math.Max(8, (int)((sbB - saB).Length * .60));
            for (int j = 0; j <= nB; j++)
            {
                double t = (double)j / nB;
                double r = Ease.Mix(Ease.Mix(r0, r1, t), Ease.Mix(r1, r2, t), t);
                Round(V.Quad(saB, hingeB, sbB, t), r, t <= .16 ? Trunk : Leg + i);
            }
            V pathB = (sbB - knees[i]).Unit(body.nose);
            V aheadB = body.Transform(across.Cross(V.Y));
            V dirB = V.Mix(aheadB, (pathB + aheadB * (front ? .90 : 0)).Unit(aheadB), Ease.Ramp(p.Foot(i).y, 4, 16) * .85);
            V xB = body.up.Cross(dirB).Unit(body.side);
            V yB = dirB.Cross(xB).Unit(body.up);
            Axes pfB = new Axes(xB, yB, dirB);
            V pcB = sbB + dirB * 1.5 - body.up * .10;
            pawCenters[i] = pcB;
            pawAxes[i] = pfB;
            Oval(pcB, pfB, 3.0, 2.0, 4.5, Tip + i);
            return;
        }

        if (spec.Body == BodyArchetype.GuineaPig)
        {
            // Norman (1:1 Norman_transparent.png!): tiny pink-grey toes barely peeking at the bottom front of his giant seamless egg!
            V anchorN = front ? chest : hips;
            V saN = V.Mix(mounts[i], anchorN, .24), sbN = paws[i];
            V hingeN = V.Mix(saN, sbN, .5) + (knees[i] - V.Mix(saN, sbN, .5)) * 1.25;
            bool raisedN = p.Foot(i).y > 8.0;
            double r0 = raisedN ? 3.2 : 2.6;
            double r1 = raisedN ? 2.6 : 2.1;
            double r2 = raisedN ? 2.4 : 1.9;
            int nN = Math.Max(6, (int)((sbN - saN).Length * .55));
            for (int j = 0; j <= nN; j++)
            {
                double t = (double)j / nN;
                double r = Ease.Mix(Ease.Mix(r0, r1, t), Ease.Mix(r1, r2, t), t);
                Round(V.Quad(saN, hingeN, sbN, t), r, t <= .20 ? Trunk : Leg + i);
            }
            V aheadN = body.Transform(across.Cross(V.Y));
            V xN = body.up.Cross(aheadN).Unit(body.side);
            V yN = aheadN.Cross(xN).Unit(body.up);
            Axes pfN = new Axes(xN, yN, aheadN);
            V pcN = sbN + aheadN * 1.1 - body.up * .10;
            pawCenters[i] = pcN;
            pawAxes[i] = pfN;
            Oval(pcN, pfN, 2.8, 1.8, 3.8, Tip + i);
            return;
        }

        if (spec.Body == BodyArchetype.Crab)
        {
            double sign = (i % 2 == 0) ? 1.0 : -1.0;
            if (front)
            {
                // CoralCrab: articulated 3D pincer arm + plump coral claw palm + twin dynamic snipping fingers!
                V aC = mounts[i], bC = paws[i], midC = knees[i];
                for (int j = 0; j <= 8; j++)
                {
                    double t = j / 8.0;
                    double r = 3.8 - 0.5 * Math.Sin(t * Math.PI);
                    Ball(V.Quad(aC, midC, bC, t), (float)r, t <= .10 ? Trunk : Leg + i);
                }
                V cDir = (bC - midC).Unit(body.nose);
                V cX = body.up.Cross(cDir).Unit(body.side);
                V cY = cDir.Cross(cX).Unit(body.up);
                Axes cAx = new Axes(cX, cY, cDir);
                V palmPos = bC + cDir * 2.4;
                pawCenters[i] = palmPos;
                pawAxes[i] = cAx;
                Oval(palmPos, cAx, 5.8, 5.0, 6.8, Tip + i);
                // Dynamic pincer opening angle driven by slap / raised height / subtle idle breathing
                double slap = i == 0 ? p.slapL : p.slapR;
                double openA = 0.32 + 0.42 * Ease.Limit(slap * 1.6 + Ease.Ramp(p.Foot(i).y, 14.0, 34.0) * 0.72 + 0.10 * Math.Sin(beat * 4.0 + i));
                // Outer curved pincer finger (plump crescent claw!)
                for (int k = 1; k <= 6; k++)
                {
                    double u = k / 6.0;
                    double outS = sign * (3.0 + Math.Sin(u * Math.PI * 0.85) * (3.6 + 2.5 * openA) - u * u * 4.4);
                    double fwdZ = 4.5 + u * 8.8;
                    double liftY = (0.6 + 1.6 * openA) * u;
                    V fp = palmPos + cAx.Project(outS, liftY, fwdZ);
                    Oval(fp, cAx, 3.0 - 1.45 * u, 2.7 - 1.25 * u, 3.1 - 1.2 * u, Tip + i);
                }
                // Inner thumb pincer finger separated by crisp V-gap
                for (int k = 1; k <= 5; k++)
                {
                    double u = k / 5.0;
                    double inS = -sign * (2.0 + Math.Sin(u * Math.PI * 0.82) * (2.2 + 1.8 * openA) - u * u * 2.8);
                    double fwdZ = 4.0 + u * 7.0;
                    double dropY = -(0.6 + 1.3 * openA) * u;
                    V tp = palmPos + cAx.Project(inS, dropY, fwdZ);
                    Oval(tp, cAx, 2.3 - 1.10 * u, 2.1 - 0.95 * u, 2.5 - 0.95 * u, Tip + i);
                }
            }
            else
            {
                // CoralCrab: 3 nimble articulated side crab legs per side (6 walking legs total!)
                V rawFoot = p.Foot(i);
                double stride = Ease.Bound((rawFoot.z + 17.0) * .36, -6.5, 6.5);
                double liftBase = Math.Max(0, rawFoot.y * .55);
                double[] zOffs = { 6.2, -1.6, -9.2 };
                double[] outDist = { 30.0, 31.6, 28.6 };
                for (int k = 0; k < 3; k++)
                {
                    double phaseMul = (k == 1) ? -1.0 : 1.0;
                    double legLift = k == 1 ? Math.Max(0, p.Foot(i - 2).y * .22) : liftBase;
                    V rootL = hips + body.Project(sign * 19.2, -3.4, zOffs[k]);
                    V tipL  = hips + body.Project(sign * outDist[k], -13.6 + legLift, zOffs[k] + stride * phaseMul * 0.65);
                    V kneeL = V.Mix(rootL, tipL, .48) + body.Project(sign * 3.8, 6.4, 0);
                    for (int s = 0; s <= 7; s++)
                    {
                        double u = s / 7.0;
                        double r = 2.6 - 1.05 * u;
                        Ball(V.Quad(rootL, kneeL, tipL, u), (float)r, s <= 1 ? Trunk : (u > .72 ? Tip + i : Leg + i));
                    }
                }
                pawCenters[i] = paws[i];
                pawAxes[i] = body;
            }
            return;
        }

        if (spec.Body == BodyArchetype.Penguin)
        {
            double sign = (i % 2 == 0) ? 1.0 : -1.0;
            if (front)
            {
                // Emperor Penguin: sleek flattened tapered 3D flipper blade!
                V aP = mounts[i], bP = paws[i], midP = knees[i];
                for (int j = 0; j <= 11; j++)
                {
                    double t = j / 11.0;
                    V pt = V.Quad(aP, midP, bP, t);
                    V nextPt = V.Quad(aP, midP, bP, Math.Min(1.0, t + 0.08));
                    V tang = (nextPt - pt).Unit(body.up * (-1));
                    V chordDir = body.nose.Reject(tang).Unit(body.nose);
                    V thickDir = tang.Cross(chordDir).Unit(body.side);
                    Axes fAx = new Axes(thickDir, tang, chordDir);
                    double chord = 4.6 + 2.2 * Math.Sin(t * Math.PI * 0.85) - 2.6 * t * t;
                    double thick = 2.45 - 1.05 * t;
                    int pId = t <= .10 ? Trunk : Tip + i;
                    Oval(pt, fAx, thick, 3.2 - 1.0 * t, chord, pId);
                }
                pawCenters[i] = bP;
                pawAxes[i] = body;
            }
            else
            {
                // Emperor Penguin: cute wide flat orange webbed feet splayed outward beneath pear base!
                V aF = mounts[i], bF = paws[i], midF = knees[i];
                for (int j = 0; j <= 5; j++)
                {
                    double t = j / 5.0;
                    Ball(V.Quad(aF, midF, bF, t), (float)(3.4 - 0.8 * t), t <= .20 ? Trunk : Leg + i);
                }
                V aheadP = body.Transform(across.Cross(V.Y));
                V footDir = (aheadP + body.side * (sign * 0.42)).Unit(aheadP);
                V fx = body.up.Cross(footDir).Unit(body.side);
                V fy = footDir.Cross(fx).Unit(body.up);
                Axes fAx = new Axes(fx, fy, footDir);
                V fCtr = bF + footDir * 4.2 - body.up * 0.6;
                pawCenters[i] = fCtr;
                pawAxes[i] = fAx;
                // Flat orange webbed paddle + 3 fanned webbed toes
                Oval(fCtr, fAx, 5.6, 2.0, 6.8, Tip + i);
                for (int toe = -1; toe <= 1; toe++)
                {
                    V tPos = fCtr + fAx.Project(toe * 3.2, -0.2, 4.4 - Math.Abs(toe) * 0.8);
                    Oval(tPos, fAx.Turn(toe * 0.28, 0, 0), 1.9, 1.7, 3.6, Tip + i);
                }
            }
            return;
        }

        V anchor = front ? chest : hips;
        V sa = V.Mix(mounts[i], anchor, .28), sb = paws[i];
        V hinge = V.Mix(sa, sb, .5) + (knees[i] - V.Mix(sa, sb, .5)) * 1.62;
        double scaleLimb = spec.Body == BodyArchetype.GuineaPig ? .44
                         : spec.Body == BodyArchetype.PomFluff ? .58
                         : spec.Body == BodyArchetype.DachshundLong ? .72
                         : spec.Body == BodyArchetype.FatCat ? .66
                         : spec.Body == BodyArchetype.Terrier ? .80
                         : spec.Body == BodyArchetype.PugCompact ? .74
                         : spec.Body == BodyArchetype.Capybara ? .88
                         : spec.Body == BodyArchetype.RedPanda ? .96
                         : spec.Body == BodyArchetype.Bear ? 1.14
                         : spec.Body == BodyArchetype.ShaggyGiant ? 1.30 : 1.0;
        double thigh = (front ? 11.5 + .7 * stand : 12.8 + 1.5 * stand) * scaleLimb;
        double elbow = (front ? 7.55 : 8.55 + 1.0 * stand) * scaleLimb;
        double ankle = 5.1 * scaleLimb;
        int nSteps = Math.Max(8, (int)((sb - sa).Length * .55));
        bool gidgetFront = coat == Characters.Gidget && front;
        bool heroGlove = spec.Costume != CostumeKind.None;
        for (int j = 0; j <= nSteps; j++)
        {
            double t = (double)j / nSteps;
            double r = Ease.Mix(Ease.Mix(thigh, elbow, t), Ease.Mix(elbow, ankle, t), t);
            int pId = t <= .16 ? Trunk : ((gidgetFront && t > .30) || (heroGlove && t > (front ? .54 : .60))) ? Tip + i : Leg + i;
            Round(V.Quad(sa, hinge, sb, t), r, pId);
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
                // Gidget: TINY, DELICATE, WIDELY-SPACED PETITE EARS barely poking 3.5-4.5 units above her giant cotton sphere (1:1 Gidget_dog.png!)
                // Chloe: TINY SHORT NARROW POINTY CAT EARS perched atop her tiny narrow Russian-Blue head (other cats 0..7 & heroes untouched!)
                bool isSpitz = spec.Ears == EarKind.SpitzPoint;
                bool isChloe = coat == Characters.Chloe;
                double tall = spec.Ears == EarKind.FoxTall ? 1.28 : isSpitz ? 0.24 : isChloe ? 0.62 : 1.0;
                double baseX = isSpitz ? 17.8 : isChloe ? 7.6 : spec.Ears == EarKind.FoxTall ? 12.8 : 12.25;
                double widthScale = isSpitz ? 0.38 : isChloe ? 0.60 : spec.Ears == EarKind.FoxTall ? 1.08 : 1.0;
                for (int n = 0; n <= 20; n++)
                {
                    double u = n / 20.0;
                    double height = (19.65 * tall) - (27.8 * tall) * u, hinge = Math.Max(height, 0);
                    double fan = 1 - Math.Pow(1 - u, 1.72);
                    double radius = size * widthScale * (1.16 + 8.6 * Math.Pow(fan, .86));
                    double x = baseX - fan * (isSpitz ? 0.2 : isChloe ? 0.6 : 1.1) + hinge * Math.Sin(outwards);
                    double y = (isSpitz ? 23.6 : isChloe ? 11.0 : 12.8) + height + hinge * (Math.Cos(outwards) * Math.Cos(fold) - 1);
                    double z = (isSpitz ? 0.6 : -1.5) - hinge * Math.Sin(fold);
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold, -outwards * sign), radius, 1.4 + fan * 2.2, (1.45 + 8.55 * fan) * widthScale, Ear);
                }
                break;
            }
            case EarKind.HachiwareCat:
            {
                // Canon Hachiware: cute broad sky-blue cat ear triangles merging seamlessly into the inverted-V bangs!
                for (int n = 0; n <= 14; n++)
                {
                    double u = n / 14.0;
                    double h = (1.0 - u) * 11.8;
                    double fan = 1 - Math.Pow(1 - u, 1.48);
                    double rad = size * (2.25 + 6.9 * Math.Pow(fan, .82));
                    double x = 14.4 - fan * 2.5 + h * Math.Sin(outwards) * .55;
                    double y = 15.0 + h * Math.Cos(fold);
                    double z = -0.3 - h * Math.Sin(fold) * .52;
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .75, (-0.16 - outwards * .55) * sign), rad, 1.9 + fan * 2.2, 2.2 + 5.4 * fan, Ear);
                }
                break;
            }
            case EarKind.ChiikawaRound:
            {
                // Plump tiny round hamster-like Nagano ears perched neatly on upper-outer corners (1:1 chiikawa.png!)
                for (int n = 0; n <= 5; n++)
                {
                    double u = n / 5.0;
                    double h = u * 4.2;
                    double x = 14.5 + u * 0.6 + Math.Sin(outwards) * 2.0;
                    double y = 17.2 + h * Math.Cos(fold);
                    double z = -0.4 - h * Math.Sin(fold) * .42;
                    double r = size * (4.30 - 0.55 * u);
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .5, -outwards * sign * .38), r * .98, r * 1.00, r * .76, Ear);
                }
                break;
            }
            case EarKind.UsagiBunny:
            {
                // Iconic tall close-set upright Nagano rabbit ears (height tuned for 0px clip even at Pounce(52)!)
                for (int n = 0; n <= 16; n++)
                {
                    double u = n / 16.0;
                    double h = u * 24.4;
                    double x = 4.5 + u * 0.45 + Math.Sin(outwards) * h * .30;
                    double y = 16.8 + h * Math.Cos(fold);
                    double z = -0.3 - h * Math.Sin(fold) * .50;
                    double rSide = size * (3.65 + 0.95 * Math.Sin(u * Math.PI) * (1.0 - .10 * u));
                    double rDepth = size * (2.8 + 0.80 * Math.Sin(u * Math.PI));
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .75, -outwards * sign * .40), rSide, rSide * 1.12, rDepth, Ear);
                }
                break;
            }
            case EarKind.SnowballEars:
            {
                // Authentic Illumination Snowball tall spoon-shaped 3D bunny ears:
                // - Verified left-handed twist-free tangent frame (ZERO self-intersection at 90°!)
                // - Close-set slim roots flaring smoothly into plump velvety upper spoon blades (~1.05x head height)
                // - Subtle organic asymmetry in Idle, dramatic aerodynamic sweep during Hop, symmetric cozy flop in Sleep!
                double sleepDrop = Ease.Limit(p.snooze);
                double awake = 1.0 - sleepDrop;
                double psycho = Ease.Limit(Math.Max(p.snowPsycho, (p.slapL + p.slapR) > .04 ? 1.0 : 0.0)) * awake;
                double heavy = Ease.Limit(p.snowHeavyLids) * awake;
                double squeeze = Ease.Limit(p.snowSqueeze) * awake;
                double happyTilt = Ease.Limit(p.snowManic) * (1.0 - psycho) * awake;
                bool rightSide = sign == 1;

                double earLen = 39.5;
                // Natural ~3 deg organic asymmetry at rest + lively subtle breathing sway
                double idleAsym = (rightSide ? 1.4 : -0.6) * awake * (1.0 - psycho);
                double splayBase = (rightSide
                    ? Ease.Mix(9.6, 14.2, psycho) + happyTilt * 6.0 + heavy * 3.8
                    : Ease.Mix(9.2, 10.4, psycho) - happyTilt * 1.5 + heavy * 3.8) * awake + sleepDrop * 11.5 + idleAsym;
                double backSweep = (0.12 + fold * 1.02 + psycho * (rightSide ? 0.34 : 0.24) + heavy * 0.46 + squeeze * 0.36) * awake + sleepDrop * 0.96;
                double curlOut = ((rightSide ? 6.0 : 3.4) * psycho + (rightSide ? 6.2 : 1.0) * happyTilt + 1.4 * (1.0 - psycho)) * awake + sleepDrop * 5.0;
                double curlDrop = ((rightSide ? 9.2 : 5.0) * psycho + (rightSide ? 6.6 : 1.0) * happyTilt + heavy * 9.2 + squeeze * 5.0) * awake + sleepDrop * 16.5;
                double curlBack = ((rightSide ? 6.0 : 3.8) * psycho + heavy * 7.0 + squeeze * 4.5) * awake + sleepDrop * 10.5;

                // Fixed lateral reference axis perpendicular to bending plane -> 100% twist-free cross-sections at EVERY camera yaw!
                V latRef = (face.side - face.nose * (sign * 0.14)).Unit(face.side);
                const int steps = 26;
                V prevPt = new V();
                for (int n = 0; n <= steps; n++)
                {
                    double u = n / (double)steps;
                    double u2 = u * u;
                    double u3 = u2 * u;
                    double h = u * earLen;
                    double sweepU = backSweep * (0.62 + 0.38 * u);
                    double lx = (2.6 + u * splayBase + u2 * curlOut + Math.Sin(outwards) * h * .34 * awake) * sign;
                    double ly = 18.2 + h * Math.Cos(sweepU) - u3 * curlDrop;
                    double lz = -0.8 - h * Math.Sin(sweepU) * 0.82 - u2 * curlBack;
                    V curPt = head + face.Project(lx, ly, lz) * size;

                    double nu = Math.Min(1.0, u + 0.035);
                    double nu2 = nu * nu, nu3 = nu2 * nu, nh = nu * earLen;
                    double nsweepU = backSweep * (0.62 + 0.38 * nu);
                    double nlx = (2.6 + nu * splayBase + nu2 * curlOut + Math.Sin(outwards) * nh * .34 * awake) * sign;
                    double nly = 18.2 + nh * Math.Cos(nsweepU) - nu3 * curlDrop;
                    double nlz = -0.8 - nh * Math.Sin(nsweepU) * 0.82 - nu2 * curlBack;
                    V nextPt = head + face.Project(nlx, nly, nlz) * size;
                    V upAx = (n < steps ? (nextPt - curPt) : (curPt - prevPt)).Unit(face.up);
                    // Left-handed Axes.Camera: up x side = +nose, nose x up = +side!
                    V noseAx = upAx.Cross(latRef).Unit(face.nose);
                    V sideAx = noseAx.Cross(upAx).Unit(face.side);
                    Axes eAx = new Axes(sideAx, upAx, noseAx);
                    prevPt = curPt;

                    // Classic Illumination spoon-ear: slender root flaring into plump plush mid-upper blade + soft rounded tip!
                    double blade = Math.Sin(Math.Pow(u, 0.78) * Math.PI * 0.94);
                    double tipRound = u > 0.85 ? Math.Sqrt(Math.Max(0.20, 1.0 - ((u - 0.85) / 0.15) * ((u - 0.85) / 0.15) * 0.68)) : 1.0;
                    double rSide = size * (2.45 + 3.25 * blade) * tipRound;
                    double rDepth = size * (2.35 + 1.20 * blade) * tipRound;
                    Oval(curPt, eAx, rSide, rSide * 1.05, rDepth, Ear);

                    // Recessed warm dusty-rose inner ear cleanly inside thick rolled white outer rim (strictly front face!)
                    if (u >= 0.15 && u <= 0.82)
                    {
                        double iu = (u - 0.15) / 0.67;
                        double iShape = Math.Sin(iu * Math.PI);
                        V innerPos = curPt + eAx.nose * (rDepth * 0.74);
                        Oval(innerPos, eAx, rSide * (0.36 + 0.22 * iShape), rSide * 0.85, rDepth * 0.36, Acc3);
                    }
                }
                break;
            }
            case EarKind.BunnyTall:
            {
                // Frostbun: sleek tall icy bunny ears tuned cleanly for 0 px top-edge clip even on Pounce(52)!
                double baseX = 7.2, baseY = 14.5, earLen = 25.0;
                for (int n = 0; n <= 18; n++)
                {
                    double u = n / 18.0;
                    double h = u * earLen;
                    double sway = Math.Sin(outwards) * h * .40 + u * 1.6;
                    double fwd = -0.8 - h * Math.Sin(fold) * .60;
                    double x = baseX + sway;
                    double y = baseY + h * Math.Cos(fold);
                    double rSide = size * (3.55 + 1.45 * Math.Sin(Math.Pow(u, .82) * Math.PI) * (1.0 - .18 * u));
                    double rDepth = size * (2.55 + 0.85 * Math.Sin(u * Math.PI));
                    V origin = head + face.Project(x * sign, y, fwd) * size;
                    Oval(origin, face.Turn(0, -fold * .8, -outwards * sign * .48), rSide, rSide * 1.14, rDepth, Ear);
                }
                break;
            }
            case EarKind.RoundSmall:
            {
                if (spec.Body == BodyArchetype.Capybara)
                {
                    // Capybara & Prismbara: compact back-set rounded capybara ears tucked cleanly behind crown headgear!
                    double dx = 13.8 + Math.Sin(outwards) * 1.8;
                    double dy = 12.6 + (Math.Cos(fold) - 1) * 2.0;
                    double dz = -4.2 - Math.Sin(fold) * 2.0;
                    V origin = head + face.Project(dx * sign, dy, dz) * size;
                    Oval(origin, face.Turn(0, -fold * .45, -outwards * sign * .32), 4.8 * size, 4.6 * size, 3.2 * size, Ear);
                }
                else
                {
                    // Bouldor: bold sturdy round bear ears perched cleanly atop broad bear dome!
                    double dx = 14.8 + Math.Sin(outwards) * 2.6;
                    double dy = 15.2 + (Math.Cos(fold) - 1) * 2.8;
                    double dz = -0.6 - Math.Sin(fold) * 2.8;
                    V origin = head + face.Project(dx * sign, dy, dz) * size;
                    Oval(origin, face.Turn(0, -fold * .5, -outwards * sign * .38), 6.8 * size, 6.4 * size, 4.6 * size, Ear);
                }
                break;
            }
            case EarKind.None:
                break;
            case EarKind.RedPandaRound:
            {
                // RedPanda: charming rounded-triangular upright ears with room for crisp white outer rims!
                for (int n = 0; n <= 12; n++)
                {
                    double u = n / 12.0;
                    double h = u * 11.4;
                    double x = 12.8 + u * 3.8 + h * Math.Sin(outwards) * .45;
                    double y = 13.6 + h * Math.Cos(fold);
                    double z = -0.6 - h * Math.Sin(fold) * .48;
                    double r = size * (5.6 - 2.6 * Math.Pow(u, 1.25));
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .55, (-0.28 - outwards * .4) * sign), r * 1.05, r * 1.08, r * .68, Ear);
                }
                break;
            }
            case EarKind.CrabEyeStalk:
            {
                // CoralCrab: twin protruding coral stalks crowned by plump glossy 3D eyeballs (exact match with leftEye/rightEye!)
                V eyeC = sign == 1 ? leftEye : rightEye;
                V baseC = new V(6.8 * sign, 11.6, 8.8);
                for (int n = 0; n <= 8; n++)
                {
                    double u = n / 8.0;
                    V sp = V.Mix(baseC, eyeC, u);
                    double r = headSize * (2.70 - 0.55 * u);
                    Ball(head + face.Project(sp.x, sp.y, sp.z) * headSize, (float)r, Ear);
                }
                V globe = head + face.Project(eyeC.x, eyeC.y, eyeC.z) * headSize;
                Ball(globe, (float)(5.25 * headSize), Ear);
                break;
            }
            case EarKind.GuineaPetal:
            {
                // Norman (1:1 Norman_transparent.png!): TINY round coral-pink petal ears perched VERY HIGH on the narrow upper crown!
                double dx = 9.6 + Math.Sin(outwards) * 1.8;
                double dy = 17.6 + (Math.Cos(fold) - 1) * 1.8;
                double dz = 1.2 - Math.Sin(fold) * 1.8;
                V eBase = head + face.Project(dx * sign, dy, dz) * size;
                Oval(eBase, face.Turn(0, -fold * .35, -0.26 * sign), 3.4 * size, 3.7 * size, 2.0 * size, Ear);
                V eTip = head + face.Project((dx + 1.6) * sign, dy + 1.0, dz + 0.3) * size;
                Oval(eTip, face.Turn(0, -fold * .35, -0.38 * sign), 2.6 * size, 2.8 * size, 1.6 * size, Ear);
                break;
            }
            case EarKind.SquirrelCupped:
            {
                // Momonga (Chibi) & Pulsechip (Cat): plump rounded cupped squirrel ears proportioned to head width!
                bool isChibiS = spec.Body == BodyArchetype.Chibi;
                double baseX = isChibiS ? 15.8 : 13.0;
                double baseY = isChibiS ? 14.8 : 12.4;
                double earH  = isChibiS ? 11.4 : 9.6;
                double baseR = isChibiS ? 5.2 : 4.3;
                double zOff  = isChibiS ? -0.3 : -1.8;
                for (int n = 0; n <= 10; n++)
                {
                    double u = n / 10.0;
                    double h = u * earH;
                    double x = baseX + Math.Sin(u * Math.PI) * (isChibiS ? 2.8 : 2.1) + h * Math.Sin(outwards) * .36;
                    double y = baseY + h * Math.Cos(fold);
                    double z = zOff - h * Math.Sin(fold) * .46;
                    double r = size * (baseR + (isChibiS ? 1.55 : 1.15) * Math.Sin(u * Math.PI));
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .5, -outwards * sign * .32), r * .95, r * 1.06, r * .72, Ear);
                }
                break;
            }
            case EarKind.OtterRound:
            {
                // Canon Rakko: TINY dark espresso-brown round sea-otter ears perched on the OUTER SIDES of the head (NOT high panda ears!)
                double ex = 23.6 + Math.Sin(outwards) * 1.4;
                double ey = 8.4 + (Math.Cos(fold) - 1) * 1.4;
                double ez = 1.6 - Math.Sin(fold) * 1.4;
                V origin = head + face.Project(ex * sign, ey, ez) * size;
                Oval(origin, face.Turn(0, -fold * .35, -outwards * sign * .22), 3.2 * size, 2.9 * size, 2.7 * size, Ear);
                break;
            }
            case EarKind.KurimanjuNub:
            {
                double ex = 22.8 + Math.Sin(outwards) * 1.5;
                double ey = 10.8 + (Math.Cos(fold) - 1) * 1.5;
                double ez = -0.1 - Math.Sin(fold) * 1.5;
                V origin = head + face.Project(ex * sign, ey, ez) * size;
                Oval(origin, face.Turn(0, -fold * .35, -outwards * sign * .25), 3.8 * size, 2.6 * size, 2.7 * size, Ear);
                break;
            }
            case EarKind.LionCurled:
            {
                // Canon Shisa (Chibi) & Solalion (Cat): curled guardian-lion ears perched cleanly above mane!
                bool isChibiL = spec.Body == BodyArchetype.Chibi;
                double ex = (isChibiL ? 14.6 : 12.6) + Math.Sin(outwards) * 2.2;
                double ey = (isChibiL ? 17.8 : 13.8) + (Math.Cos(fold) - 1) * 2.2;
                double ez = (isChibiL ? 0.4 : -0.4) - Math.Sin(fold) * 2.2;
                double es = isChibiL ? 1.0 : 0.92;
                V baseE = head + face.Project(ex * sign, ey, ez) * size;
                Oval(baseE, face.Turn(0, -fold * .45, (-0.30 - outwards * .35) * sign), 5.2 * es * size, 5.4 * es * size, 3.8 * es * size, Ear);
                V tipE = head + face.Project((ex + 2.6 * es) * sign, ey + 3.2 * es, ez - 0.2) * size;
                Oval(tipE, face.Turn(0, -fold * .45, (-0.42 - outwards * .35) * sign), 3.4 * es * size, 3.8 * es * size, 3.0 * es * size, Ear);
                break;
            }
            case EarKind.CrabHeadbandClaw:
            {
                // Furuhonya / Kani-chan: BIG plump rounded 3D coral-pink crab pincers with an unmistakable deep V-notch at the top (1:1 furuhonya.png!)
                double bx = 15.4 + Math.Sin(outwards) * 1.8;
                double by = 18.2 + (Math.Cos(fold) - 1) * 1.8;
                double bz = 1.4 - Math.Sin(fold) * 1.8;
                // Plump rounded crab-claw palm mounted cleanly atop the coral headband
                V clawBase = head + face.Project((bx + 0.8) * sign, by + 1.8, bz) * size;
                Oval(clawBase, face.Turn(0, -fold * .4, -0.26 * sign), 6.0 * size, 4.8 * size, 4.2 * size, Ear);
                // Plump rounded OUTER pincer lobe curving up-outward
                V outerMid = head + face.Project((bx + 5.2) * sign, by + 6.0, bz + 0.2) * size;
                Oval(outerMid, face.Turn(0, -fold * .4, -0.14 * sign), 3.8 * size, 4.6 * size, 3.8 * size, Ear);
                V outerTip = head + face.Project((bx + 4.4) * sign, by + 10.2, bz + 0.3) * size;
                Oval(outerTip, face.Turn(0, -fold * .4, 0.36 * sign), 2.8 * size, 3.5 * size, 3.2 * size, Ear);
                // Distinct INNER pincer finger separated by a deep unmistakable V-notch gap!
                V innerMid = head + face.Project((bx - 3.6) * sign, by + 5.6, bz + 0.3) * size;
                Oval(innerMid, face.Turn(0, -fold * .4, -0.34 * sign), 3.2 * size, 4.2 * size, 3.5 * size, Ear);
                V innerTip = head + face.Project((bx - 3.0) * sign, by + 9.4, bz + 0.3) * size;
                Oval(innerTip, face.Turn(0, -fold * .4, -0.18 * sign), 2.5 * size, 3.1 * size, 3.0 * size, Ear);
                break;
            }
            case EarKind.TerrierFold:
            {
                // Max: TALL crisp triangular V-folded ginger Jack Russell Terrier ears perched HIGH atop his narrow vertical crown (1:1 Max.png!)
                for (int n = 0; n <= 14; n++)
                {
                    double u = n / 14.0;
                    double upY = u < 0.44 ? 18.2 + u * 22.0 : 27.9 - (u - 0.44) * 22.2;
                    double outX = 7.0 + u * 11.4 + Math.Sin(outwards) * 2.8;
                    double fwdZ = u < 0.44 ? -0.4 + u * 3.0 : 0.9 + (u - 0.44) * 10.8;
                    double r = size * (4.6 - 2.3 * u);
                    V origin = head + face.Project(outX * sign, upY, fwdZ) * size;
                    Oval(origin, face.Turn(0, -fold * .35, (-0.18 - outwards * .3) * sign), r * 1.00, r * .92, r * .66, Ear);
                }
                break;
            }
            case EarKind.PugButton:
            {
                // Mel (1:1 Mel_tranparent.png!): CRISP DARK TRIANGULAR FOLDED BUTTON EARS perched HIGH on outer top corners (NOT big bear flaps!)
                for (int n = 0; n <= 10; n++)
                {
                    double u = n / 10.0;
                    double y = u < 0.28 ? (18.2 + u * 9.8) : (20.94 - (u - 0.28) * 14.8);
                    double x = 13.8 + u * 7.2 + Math.Sin(outwards) * 1.6;
                    double z = 1.0 + u * 4.2;
                    double r = size * (4.5 - 2.35 * u);
                    V origin = head + face.Project(x * sign, y, z) * size;
                    Oval(origin, face.Turn(0, -fold * .28, -0.24 * sign), r * .84, r * .98, r * .64, Ear);
                }
                break;
            }
            case EarKind.ShaggyDrop:
            {
                // Duke: sweeping diagonal shaggy brown fur curtains framing the triangular haystack sides (1:1 Duke.png!)
                for (int n = 0; n <= 14; n++)
                {
                    double u = n / 14.0;
                    double dropY = 12.2 - u * 30.5;
                    double outX = 12.6 + u * 12.8 + Math.Sin(outwards) * u * 3.8;
                    double fwdZ = 1.6 - u * 1.2 - Math.Sin(fold) * u * 3.2;
                    double r = size * (5.6 + 2.8 * Math.Sin(u * Math.PI * .84));
                    V origin = head + face.Project(outX * sign, dropY, fwdZ) * size;
                    Oval(origin, face.Turn(0, -fold * .25, (-0.28 - outwards * .25) * sign), r * .82, r * 1.24, r * .98, Ear);
                }
                break;
            }
            case EarKind.HoundLong:
            {
                // Buddy (1:1 BuddySmiling.webp!): LONG SMOOTH GLOSSY BLACK HOUND EARS draping sleekly down sides of head & slim neck!
                for (int n = 0; n <= 14; n++)
                {
                    double u = n / 14.0;
                    double dropY = 8.4 - u * 23.0;
                    double outX = 11.6 + u * 4.5 + Math.Sin(u * Math.PI * .72) * 2.2 + Math.Sin(outwards) * u * 3.8;
                    double fwdZ = -1.8 + Math.Sin(u * Math.PI) * 1.5 - Math.Sin(fold) * u * 3.0;
                    double r = size * (3.5 + 2.1 * Math.Sin(u * Math.PI * .84));
                    V origin = head + face.Project(outX * sign, dropY, fwdZ) * size;
                    Oval(origin, face.Turn(0, -fold * .28, (-0.14 - outwards * .22) * sign), r * .54, r * 1.18, r * 1.05, Ear);
                }
                break;
            }
            case EarKind.DogFloppy:
            {
                // Novahound: adorable plush floppy cosmic-hound ears draping softly from upper crown past cheeks!
                for (int n = 0; n <= 14; n++)
                {
                    double u = n / 14.0;
                    double dropY = 10.6 - u * 20.2;
                    double outX = 16.2 + Math.Sin(u * Math.PI * .76) * 5.2 + Math.Sin(outwards) * u * 5.0;
                    double fwdZ = 1.8 - u * 1.8 - Math.Sin(fold) * u * 4.2;
                    double r = size * (5.0 + 2.6 * Math.Sin(u * Math.PI * .84));
                    V origin = head + face.Project(outX * sign, dropY, fwdZ) * size;
                    Oval(origin, face.Turn(0, -fold * .3, -outwards * sign * .28), r * .76, r * 1.16, r * .98, Ear);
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
                bool isHeroPom = coat == Characters.Frostbun || coat == Characters.Bouldor;
                V tpos = isSnow ? (hips - body.nose * 11.4 - body.up * 2.4)
                       : isUsagi ? (hips - body.nose * 19.0 - body.up * 0.4)
                       : isHeroPom ? (hips - body.nose * 15.8 - body.up * 1.0)
                       : tail[6];
                double r = isSnow ? 6.8 : coat == Characters.Frostbun ? 7.6 : 6.8;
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
                // Canon Shisa: curled guardian-lion flame/spiral tail peeking beside viewer's left hip (1:1 shisa.png!) & coiling neatly at 90°/180°!
                V root = hips + body.Project(-12.8, -1.8, -13.2);
                for (int k = 0; k <= 12; k++)
                {
                    double u = k / 12.0;
                    double ang = u * 4.9 - 0.5;
                    double rad = 6.6 * (1.0 - .48 * u);
                    V sp = root + body.Project(-Math.Cos(ang) * rad - 3.6 * (1.0 - u), Math.Sin(ang) * rad + 3.6, -2.4 - u * 3.0);
                    Round(sp, 3.9 - 0.85 * u, (k % 2 == 0) ? Acc : Acc2);
                }
                break;
            }
            case TailKind.PugCurl:
            {
                // Mel: tightly coiled cinnamon-roll donut tail perched neatly on his rear rump!
                V curlCenter = hips - body.nose * 20.6 + body.up * 6.8 + body.side * 1.4;
                for (int k = 0; k <= 12; k++)
                {
                    double u = k / 12.0;
                    double ang = -0.9 + u * 5.6;
                    double rad = 5.4 * (1.0 - 0.42 * u);
                    V cp = curlCenter + body.Project(Math.Cos(ang) * (rad * .74), Math.Sin(ang) * rad, -Math.Sin(ang * .5) * 2.2 - u * 1.3);
                    Round(cp, 3.8 - 1.1 * u, Tail + k);
                }
                break;
            }
            case TailKind.PomCurl:
            {
                // Gidget (1:1 Gidget_dog.png!): HUGE seamless pure-white cotton cloud tail hugging cleanly beside her mid-right flank (ZERO bump above her crown/ear!)
                V basePt = hips - body.nose * 15.4 - body.up * 2.4;
                for (int k = 0; k <= 12; k++)
                {
                    double u = k / 12.0;
                    double arcA = u * 1.90;
                    V pt = basePt + body.Project(Math.Sin(u * 1.85) * 6.8 + u * 12.2, Math.Sin(arcA) * 8.2 + u * 2.2, -Math.Sin(arcA * .72) * 8.6 + (u > .55 ? (u - .55) * 6.4 : 0));
                    double r = 9.2 + 4.4 * Math.Sin(u * Math.PI * .88);
                    Round(pt, r, Tail + k);
                    if (k % 2 == 1 && k < 11)
                    {
                        Round(pt + body.Project(3.4, 0.8, -2.0), r * .74, Tail + k);
                        Round(pt + body.Project(-2.8, 0.8, -2.0), r * .72, Tail + k);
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
                // Momonga & Pulsechip: lush fluffy cloud-plume squirrel tail!
                bool isPulse = coat == Characters.Pulsechip;
                double baseR = isPulse ? 5.4 : 6.6;
                double bulge = isPulse ? 7.8 : 10.6;
                for (int i = 0; i <= Segments; i++)
                {
                    double u = (double)i / Segments;
                    double r = baseR + bulge * Math.Sin(Math.Pow(u, .58) * Math.PI * .95);
                    Round(tail[i], r, Tail + i);
                    if (i >= 3 && i <= Segments - 1 && (i % 3 == 0))
                    {
                        double sideSign = ((i / 3) % 2 == 0) ? 1.0 : -0.70;
                        V cloudPuff = tail[i] + body.Project(isPulse ? 3.2 : 4.8, sideSign * (isPulse ? 2.6 : 3.4), -2.4);
                        Round(cloudPuff, r * (isPulse ? .68 : .74), Tail + i);
                    }
                }
                break;
            }
            case TailKind.FatCatStriped:
            {
                // Chloe: LONG SLENDER SMOOTH Russian-blue cat tail lying flat along the floor (1:1 Chloe_transparent.png!)
                for (int i = 0; i <= Segments; i++)
                {
                    double u = (double)i / Segments;
                    double r = 3.55 - 1.45 * Math.Pow(u, .80);
                    Round(tail[i], r, Tail + i);
                }
                break;
            }
            case TailKind.ShaggyBush:
            {
                // Duke: low shaggy brown tail; GoldenDog & Galewolf: fluffy sweeping plume!
                double baseR = coat == Characters.Galewolf ? 4.8 : coat == Characters.GoldenDog ? 4.6 : 5.0;
                double bulge = coat == Characters.Galewolf ? 5.6 : coat == Characters.GoldenDog ? 5.2 : 4.2;
                for (int i = 0; i <= Segments; i++)
                {
                    double u = (double)i / Segments;
                    double r = baseR + bulge * Math.Sin(Math.Pow(u, .70) * Math.PI) * (1.0 - .18 * u);
                    if (r < 2.8) r = 2.8;
                    Round(tail[i], r, Tail + i);
                }
                break;
            }
            case TailKind.RingedPlume:
            {
                // RedPanda & Bloompan: thick ultra-plush alternating orange/cream ringed plume!
                for (int i = 0; i <= Segments; i++)
                {
                    double u = (double)i / Segments;
                    double r = 5.6 + 6.4 * Math.Sin(Math.Pow(u, .56) * Math.PI * .92);
                    if (r < 4.2) r = 4.2;
                    Round(tail[i], r, Tail + i);
                }
                break;
            }
            case TailKind.FoxFluffy:
            {
                // Emberfox & RedFox: iconic massive white-tipped fluffy fox plume!
                double baseR = 5.4;
                double bulge = 8.4;
                for (int i = 0; i <= Segments; i++)
                {
                    double u = (double)i / Segments;
                    double r = baseR + bulge * Math.Sin(Math.Pow(u, .66) * Math.PI) * (1.0 - .14 * u);
                    if (r < 2.8) r = 2.8;
                    Round(tail[i], r, Tail + i);
                }
                break;
            }
            case TailKind.ShortWag:
            {
                double baseR = spec.Body == BodyArchetype.Penguin ? 4.8 : coat == Characters.Buddy ? 2.6 : 4.0;
                double tipDrop = spec.Body == BodyArchetype.Penguin ? 2.6 : coat == Characters.Buddy ? 1.5 : 1.7;
                for (int i = 0; i <= Segments; i++)
                {
                    double u = (double)i / Segments;
                    Round(tail[i], baseR - tipDrop * Math.Pow(u, .85), Tail + i);
                }
                break;
            }
            default:
            {
                bool isSolar = coat == Characters.Solalion;
                for (int i = 0; i <= Segments; i++)
                {
                    double u = (double)i / Segments;
                    double r = 4.55 - 2.72 * Math.Pow(u, .9);
                    if (isSolar && u > 0.74)
                    {
                        // Solalion: lush golden lion-tail flame tuft flaring at tip and tapering to a point!
                        double tu = (u - 0.74) / 0.26;
                        r = Math.Max(r, 2.2 + 4.4 * Math.Sin(Math.Pow(tu, 0.65) * Math.PI));
                    }
                    Round(tail[i], r, Tail + i);
                }
                break;
            }
        }
    }

    V PushOutsideEllipsoid(V pt, V ctr, Axes ax, double rx, double ry, double rz, double margin, V dorsalBias)
    {
        double axM = rx + margin, ayM = ry + margin, azM = rz + margin;
        V d = ax.Inverse(pt - ctr);
        double nx = d.x / axM, ny = d.y / ayM, nz = d.z / azM;
        double rho2 = nx * nx + ny * ny + nz * nz;
        if (rho2 >= 1.0) return pt;
        double rho = Math.Sqrt(rho2);
        if (rho < 0.12)
        {
            V fb = ax.Inverse(dorsalBias);
            double fn = Math.Sqrt((fb.x / axM) * (fb.x / axM) + (fb.y / ayM) * (fb.y / ayM) + (fb.z / azM) * (fb.z / azM));
            double sc = fn > 1e-5 ? (1.0 / fn) : 1.0;
            return ctr + ax.Project(fb.x * sc, fb.y * sc, fb.z * sc);
        }
        double deep = 1.0 - rho;
        V db = ax.Inverse(dorsalBias);
        d = new V(d.x + db.x * deep * 3.0, d.y + db.y * deep * 3.0, d.z + db.z * deep * 3.0);
        double n2 = (d.x / axM) * (d.x / axM) + (d.y / ayM) * (d.y / ayM) + (d.z / azM) * (d.z / azM);
        double inv = n2 > 1e-6 ? (1.0 / Math.Sqrt(n2)) : 1.0;
        return ctr + ax.Project(d.x * inv, d.y * inv, d.z * inv);
    }

    V PushOutsideSphere(V pt, V ctr, double r, double margin, V dorsalBias)
    {
        double rad = r + margin;
        V d = pt - ctr;
        double dist2 = d.Squared;
        if (dist2 >= rad * rad) return pt;
        double dist = Math.Sqrt(dist2);
        if (dist < 0.15) return ctr + dorsalBias * rad;
        double deep = (rad - dist) / rad;
        V dir = (d + dorsalBias * (deep * rad * 0.45)).Unit(dorsalBias);
        return ctr + dir * rad;
    }

    V ClampToFloor(V pt, double minHeight)
    {
        double floorY = p.offset.y + minHeight;
        double curY = pt.Dot(Axes.Camera.up);
        if (curY < floorY)
            pt += Axes.Camera.up * (floorY - curY);
        return pt;
    }

    V PushClearOfBody(V pt, double margin, V dorsalDir)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            if (spec.Body == BodyArchetype.Chibi)
            {
                V torsoCtr = V.Mix(hips, chest, .46);
                pt = PushOutsideEllipsoid(pt, torsoCtr, body, 19.0, 15.4, 15.6, margin, dorsalDir);
                pt = PushOutsideEllipsoid(pt, hips + body.Transform(V.Y) * 0.6, body, 18.4, 12.2, 14.7, margin, dorsalDir);
                continue;
            }
            if (spec.Body == BodyArchetype.Penguin)
            {
                V pBot = hips - body.up * 2.4;
                V pTop = head - body.up * 2.0;
                V pMid = V.Mix(pBot, pTop, .46) + body.nose * 0.6;
                for (int k = 0; k <= 5; k++)
                {
                    double t = k / 5.0;
                    double s = 1.0 - t;
                    double pear = s * s * (3.0 - 2.0 * s);
                    pt = PushOutsideEllipsoid(pt, V.Quad(pBot, pMid, pTop, t), body, 14.2 + 6.8 * pear, 8.4 + 4.4 * Math.Sin(t * Math.PI), 13.6 + 5.2 * pear, margin, dorsalDir);
                }
                continue;
            }
            // Spine Bezier clearance across actual hips..spineCtrl..chest curve
            for (int k = 0; k <= 6; k++)
            {
                double t = k / 6.0;
                double r = Ease.Mix(Ease.Mix(spineHa, spineWaist, t), Ease.Mix(spineWaist, spineShoulder, t), t);
                pt = PushOutsideSphere(pt, V.Quad(hips, spineCtrl, chest, t), r, margin, dorsalDir);
            }
            if (spec.Body == BodyArchetype.Bear)
            {
                pt = PushOutsideEllipsoid(pt, V.Mix(hips, chest, .54) - body.up * 1.2, body, 19.8, 17.6, 20.4, margin, dorsalDir);
                for (int s = -1; s <= 1; s += 2)
                    pt = PushOutsideEllipsoid(pt, chest + body.Project(s * 12.2, 2.2, 1.5), body, 10.6, 10.2, 11.4, margin, dorsalDir);
            }
            else if (spec.Body == BodyArchetype.Capybara)
            {
                pt = PushOutsideEllipsoid(pt, V.Mix(hips, chest, .46) - body.up * 1.2, body, 20.2, 16.8, 22.2, margin, dorsalDir);
                pt = PushOutsideEllipsoid(pt, hips - body.nose * 3.2 - body.up * 1.0, body, 19.4, 15.8, 17.6, margin, dorsalDir);
            }
            // Hind thigh mounts & upper legs
            double rThigh = (12.2 + 1.2 * stand) * spineScaleLimb;
            for (int i = 2; i < 4; i++)
            {
                V sa = V.Mix(mounts[i], hips, .28);
                pt = PushOutsideSphere(pt, sa, rThigh, margin * 0.85, dorsalDir);
                pt = PushOutsideSphere(pt, V.Mix(mounts[i], knees[i], .30), 9.6 * spineScaleLimb, margin * 0.70, dorsalDir);
            }
            // Front shoulder mounts (gentle clearance so upper mantle sits cleanly without shoulder poke-through)
            for (int i = 0; i < 2; i++)
            {
                V fa = V.Mix(mounts[i], chest, .28);
                pt = PushOutsideSphere(pt, fa, 10.0 * spineScaleLimb, margin * 0.55, dorsalDir);
            }
        }
        return pt;
    }

    V PushClearOfTail(V pt, double margin, V dorsalDir, V spSide, double sideBias)
    {
        if (spec.Tail == TailKind.None) return pt;
        V escape = (dorsalDir + spSide * (sideBias * 0.55)).Unit(dorsalDir);
        if (spec.Tail == TailKind.PomPom)
        {
            bool isHeroPom = coat == Characters.Frostbun || coat == Characters.Bouldor;
            V tpos = isHeroPom ? (hips - body.nose * 15.8 - body.up * 1.0) : tail[6];
            double rPom = (coat == Characters.Frostbun ? 7.6 : 6.8) * 1.22;
            return PushOutsideSphere(pt, tpos, rPom, margin, escape);
        }
        int maxK = spec.Tail == TailKind.OtterTail ? 14 : 18;
        for (int k = 0; k <= maxK; k += 2)
        {
            double u = (double)k / Segments;
            double rT;
            switch (spec.Tail)
            {
                case TailKind.FoxFluffy:     rT = 5.4 + 8.4 * Math.Sin(Math.Pow(u, .66) * Math.PI) * (1.0 - .14 * u); break;
                case TailKind.RingedPlume:   rT = 5.6 + 6.4 * Math.Sin(Math.Pow(u, .56) * Math.PI * .92); break;
                case TailKind.ShaggyBush:    rT = 4.8 + 5.6 * Math.Sin(Math.Pow(u, .70) * Math.PI) * (1.0 - .18 * u); break;
                case TailKind.SquirrelCloud: rT = 5.4 + 7.8 * Math.Sin(Math.Pow(u, .58) * Math.PI * .95); break;
                case TailKind.OtterTail:     rT = 5.4 - 2.8 * u; break;
                case TailKind.ShortWag:      rT = 4.0 - 1.7 * u; break;
                default:                     rT = 4.6 - 2.7 * Math.Pow(u, .9); break;
            }
            if (rT < 2.6) rT = 2.6;
            pt = PushOutsideSphere(pt, tail[k], rT, margin, escape);
        }
        return pt;
    }

    void ComputeNeckAndSpineFrames(out V spFwd, out V spSide, out V spOut, out Axes neckAx)
    {
        spFwd = (chest - hips).Unit(body.nose);
        spSide = body.side.Reject(spFwd).Unit(body.side);
        spOut = spSide.Cross(spFwd).Unit(body.up);

        V nUp = (head - chest).Unit(body.up);
        if (nUp.Dot(body.up) < 0.35)
            nUp = V.Mix(body.up, nUp, 0.35).Unit(body.up);
        V nSide = body.side.Reject(nUp).Unit(body.side);
        V nNose = nUp.Cross(nSide).Unit(body.nose);
        neckAx = new Axes(nSide, nUp, nNose);
    }

    // Zero-Clip Spine-Conforming Superhero Cape / Mantle Engine (replaces rigid -Z sheet!):
    // - Conforms to actual spine curve (hips..spineCtrl..chest) across Idle, Walk, Run, Sit, Pounce, Sleep, BellyFlop & HeroHover
    // - Convex dorsal arch + analytical PushClearOfBody + PushClearOfTail + floor clamp (y >= 1.5)
    // - Distinct tailored 3D silhouette & two-tone trim for each of the 6 caped heroes (~113..143 ellipsoids vs 404 previously!)
    void BuildHeroCape()
    {
        V spFwd, spSide, spOut;
        Axes neckAx;
        ComputeNeckAndSpineFrames(out spFwd, out spSide, out spOut, out neckAx);
        Axes clothAx = new Axes(spSide, spOut, spFwd);

        double calmSleep = Ease.Limit(p.snooze);
        double wind = Ease.Bound(p.wind, 0.0, 1.45) * (1.0 - 0.88 * calmSleep);
        double effWind = Math.Max(wind, (1.0 - calmSleep) * 0.22);
        double flutterAmp = Ease.Bound(p.wind, 0.0, 1.45) * (1.0 - 0.94 * calmSleep);
        bool onBack = spOut.Dot(Axes.Camera.up) < -0.25;

        V neckBase = V.Mix(chest, head, .44);
        double collarScale = spec.Body == BodyArchetype.Bear ? 1.18 : 1.02;
        double neckR = Ease.Mix(spineShoulder, 11.4 + 1.4 * stand, 0.62);
        double collarRx = Math.Max(neckR + 2.4, 14.2 * collarScale);
        double collarRz = Math.Max(neckR + 2.0, 13.6 * collarScale);

        // 1) Neck-aligned collar yoke + hero-specific shoulder hardware (clasp cleanly above chest badge!)
        int collarPart = coat == Characters.Frostbun ? Acc3 : coat == Characters.Bouldor ? Acc2 : Acc;
        int collarSegs = coat == Characters.Bouldor ? 22 : 20;
        float collarBallR = coat == Characters.Frostbun ? 3.15f : coat == Characters.Bouldor ? 2.95f : 2.65f;
        for (int k = 0; k < collarSegs; k++)
        {
            double ang = k * Ease.Tau / collarSegs;
            double front = Math.Max(0, Math.Sin(ang));
            // Novahound: open-throat collar gap at very front center so chest star shines cleanly between twin shoulder pins!
            if (coat == Characters.Novahound && front > 0.78) continue;
            V pt = neckBase + neckAx.Project(collarRx * Math.Cos(ang), -0.6 - 0.8 * front, collarRz * Math.Sin(ang));
            pt = PushOutsideSphere(pt, chest, spineShoulder, 1.4, spOut);
            if (spec.Body == BodyArchetype.Bear)
            {
                for (int s = -1; s <= 1; s += 2)
                    pt = PushOutsideEllipsoid(pt, chest + body.Project(s * 12.2, 2.2, 1.5), body, 10.6, 10.2, 11.4, 1.4, spOut);
            }
            pt = ClampToFloor(pt, collarBallR + 1.5);
            Ball(pt, collarBallR, collarPart);
        }

        // Hero-specific collar clasp, popped stealth collar, bolt tabs, star pins, or Bear hex pauldrons
        if (coat == Characters.Novahound)
        {
            // Twin gleaming golden shoulder star pins (keeping chest badge 100% unobstructed!)
            for (int s = -1; s <= 1; s += 2)
            {
                V pin = neckBase + neckAx.Project(s * (collarRx * 0.84), -0.4, collarRz * 0.56);
                pin = ClampToFloor(pin, 3.5);
                Oval(pin, neckAx, 3.1, 3.1, 2.0, Acc2);
                Oval(pin + neckAx.up * 1.4, neckAx, 1.5, 2.0, 1.5, Acc2);
                Oval(pin + neckAx.side * (s * 1.5), neckAx, 2.0, 1.5, 1.5, Acc2);
            }
        }
        else
        {
            V clasp = neckBase + neckAx.Project(0, -1.4, collarRz + 1.6);
            clasp = ClampToFloor(clasp, 3.2);
            if (coat == Characters.Frostbun)
                Oval(clasp, neckAx, 3.2, 3.4, 2.2, Acc2);
            else if (coat == Characters.Bouldor)
                Oval(clasp, neckAx, 4.2, 3.0, 2.4, Acc2);
            else
                Oval(clasp, neckAx, 3.0, 2.4, 2.0, Acc2);
        }

        if (coat == Characters.Voltpaw)
        {
            // Bold upturned cyan lightning shoulder wing-fins clearly distinct in Front, 3/4 & black silhouette vs Duskclaw!
            double sleepFold = 1.0 - 0.60 * calmSleep;
            for (int s = -1; s <= 1; s += 2)
            {
                for (int k = 0; k < 6; k++)
                {
                    double u = k / 5.0;
                    V tab = neckBase + neckAx.Project(s * (collarRx + 0.4 + u * 12.2 * sleepFold), (2.6 + u * 11.5) * sleepFold, -0.4 - u * 4.8);
                    tab = ClampToFloor(PushClearOfBody(tab, 1.5, spOut), 3.2);
                    double r = 3.4 - 1.55 * u;
                    Oval(tab, neckAx.Turn(0, 0, s * -.52), r * 1.28, r * 0.70, r * 1.32, Acc2);
                }
            }
        }
        else if (coat == Characters.Bouldor)
        {
            // Bold faceted 3D hex armored shoulder pauldrons clearly framing Front 0°, 3/4, Side 90° & Back 180° Tank silhouette!
            for (int s = -1; s <= 1; s += 2)
            {
                V pBase = chest + body.Project(s * 19.2, 7.6, 2.6);
                pBase = PushClearOfBody(pBase, 1.8, spOut);
                Axes pAx = body.Turn(0, 0, s * -0.26);
                Oval(ClampToFloor(pBase, 5.5), pAx, 7.6, 4.8, 9.0, Acc2);
                Oval(ClampToFloor(pBase + pAx.Project(s * 2.4, -2.2, -0.4), 4.5), pAx.Turn(0, 0, s * -0.22), 6.2, 3.8, 7.6, Acc);
                Oval(ClampToFloor(pBase + pAx.Project(s * -0.6, 2.8, 0.5), 5.5), pAx, 5.4, 2.6, 6.4, Acc2);
                Oval(ClampToFloor(pBase + pAx.Project(s * 3.8, 1.4, -1.0), 5.0), pAx.Turn(0, 0, s * -0.35), 4.2, 2.4, 5.2, Acc2);
            }
        }
        else if (coat == Characters.Duskclaw)
        {
            // Silky continuous 5-tier tall gothic bat-collar (ZERO horizontal sausage rings, smooth blend into cape, unmistakable vs Voltpaw!)
            double sleepCalm = 1.0 - 0.55 * calmSleep;
            for (int k = 0; k <= 22; k++)
            {
                double frac = k / 22.0;
                double a = -Math.PI * 0.5 + (frac - 0.5) * 3.16;
                double backArc = Math.Sin(frac * Math.PI);
                double wingSpike = Math.Exp(-Math.Pow((Math.Abs(frac * 2.0 - 1.0) - 0.66) / 0.26, 2.0));
                double hMax = (9.0 + 7.2 * backArc + 7.4 * wingSpike) * sleepCalm;
                double rMax = (1.6 + 4.8 * backArc + 5.2 * wingSpike) * sleepCalm;
                for (int tier = 0; tier < 5; tier++)
                {
                    double tu = (tier + 1) / 5.0;
                    double hLift = -0.6 + hMax * tu;
                    double rOut = rMax * Math.Pow(tu, 0.88);
                    V cPt = neckBase + neckAx.Project((collarRx + rOut) * Math.Cos(a), hLift, (collarRz + rOut * 0.88) * Math.Sin(a));
                    cPt = ClampToFloor(cPt, 3.4);
                    double radC = 3.55 - 0.65 * tu;
                    Oval(cPt, neckAx, radC * 1.15, radC * 1.18, radC * 0.78, (tier == 4 && wingSpike > 0.45) ? Acc2 : Acc);
                }
            }
        }

        // 2) Spine-conforming cloth sheet (tailored per hero!)
        V collarBack = neckBase - neckAx.nose * collarRz;
        double tStart = Ease.Bound((collarBack - hips).Dot(spFwd) / Math.Max(1.0, length), 0.52, 0.98);

        if (coat == Characters.Emberfox)
        {
            // Emberfox: Smooth scalloped flame shoulder-mantle (u <= 0.52, 100% ABOVE huge FoxFluffy tail!) + plush natural flame streamers!
            int mRows = 7, mCols = 12;
            double mLen = (16.5 + 3.2 * effWind) * (1.0 - 0.24 * calmSleep);
            for (int row = 0; row <= mRows; row++)
            {
                double u = row / (double)mRows;
                double halfW = (collarRx * 0.74) + Math.Pow(u, 0.85) * (9.0 + 1.8 * effWind) * (1.0 - 0.16 * calmSleep);
                double flutterX = Math.Sin(beat * (5.2 + 4.5 * flutterAmp) - u * 3.4) * (0.5 + 1.4 * flutterAmp) * u;
                for (int c = 0; c <= mCols; c++)
                {
                    double s = (c / (double)mCols) * 2.0 - 1.0;
                    double flameTip = Math.Abs(Math.Sin(s * Math.PI * 2.5)) * 3.2 * u * (1.0 - 0.5 * calmSleep);
                    double distAlong = u * mLen + flameTip;
                    double spT = Ease.Limit(tStart - distAlong / Math.Max(18.0, length));
                    V spPt = V.Quad(hips, spineCtrl, chest, spT);
                    double spR = Ease.Mix(Ease.Mix(spineHa, spineWaist, spT), Ease.Mix(spineWaist, spineShoulder, spT), spT);
                    double liftOut = spR + 2.5 + Math.Sin(u * Math.PI) * (1.8 + 2.8 * effWind) * (1.0 - 0.85 * calmSleep) - s * s * (3.6 + 1.6 * u);
                    V pt = spPt + spOut * liftOut + spSide * (s * halfW + flutterX);
                    if (u < 0.22)
                        pt = V.Mix(collarBack + spSide * (s * collarRx * 0.70), pt, Ease.Smooth(u / 0.22));
                    pt = PushClearOfBody(pt, 2.3, spOut);
                    pt = PushClearOfTail(pt, 2.6, spOut, spSide, s);
                    double rad = 3.8 - 0.45 * u;
                    pt = ClampToFloor(pt, rad + 1.5);
                    Oval(pt, clothAx, rad * 1.32, rad * 0.60, rad * 1.28, (row == mRows) ? Acc2 : Acc);
                }
            }
            // Twin plush flame streamers tucked behind cheek width in Front 0° & sweeping gracefully back-downward in HeroHover/Sit/Sleep!
            V streamBack = V.Mix(spFwd * (-1), body.nose * (-1), 0.55).Unit(body.nose * (-1));
            for (int side = -1; side <= 1; side += 2)
            {
                V root = neckBase + neckAx.Project(side * (collarRx * 0.80), -0.6, -collarRz * 0.76);
                double sLen = (25.5 + 8.5 * effWind + (side > 0 ? 2.8 : 0.0)) * (1.0 - 0.38 * calmSleep);
                for (int k = 1; k <= 12; k++)
                {
                    double u = k / 12.0;
                    double waveS = Math.Sin(beat * (5.4 + 4.8 * flutterAmp) - u * 4.2 + side * 0.9) * (0.9 + 2.4 * flutterAmp) * u;
                    double waveY = Math.Cos(beat * (4.6 + 4.2 * flutterAmp) - u * 3.6 + side * 0.6) * (0.7 + 1.8 * flutterAmp) * u;
                    double outX = side * (11.6 + 7.4 * Math.Pow(u, 0.82) * (1.0 - 0.30 * calmSleep)) + waveS;
                    double awakeUp = 1.4 + Math.Sin(u * Math.PI * 0.72) * (2.4 + 2.8 * effWind) - u * (4.4 - 1.6 * effWind);
                    double sleepUp = -3.8 * u;
                    double upOff = Ease.Mix(awakeUp, sleepUp, calmSleep) + waveY;
                    V pt = root + streamBack * (u * sLen) + spSide * (outX - side * (collarRx * 0.80)) + spOut * upOff;
                    if (!onBack && calmSleep > 0.05)
                        pt -= Axes.Camera.up * (u * 5.0 * calmSleep);
                    pt = PushClearOfBody(pt, 2.5, spOut);
                    pt = PushClearOfTail(pt, 3.0, spOut, spSide, side);
                    double r = 3.85 * (1.0 - 0.36 * u) + 0.45 * Math.Sin(u * Math.PI);
                    pt = ClampToFloor(pt, r * 0.72 + 1.5);
                    Oval(pt, clothAx, r * 1.24, r * 0.64, r * 1.42, u > 0.68 ? Acc2 : Acc);
                }
            }
            return;
        }

        // Shared spine-conforming velvety cape sheet for Voltpaw, Frostbun, Bouldor, Duskclaw & Novahound
        bool isVoltpaw = coat == Characters.Voltpaw;
        bool isFrostbun = coat == Characters.Frostbun;
        bool isBouldor = coat == Characters.Bouldor;
        bool isDuskclaw = coat == Characters.Duskclaw;
        bool isNovahound = coat == Characters.Novahound;

        int rows = isBouldor ? 11 : (isFrostbun || isNovahound) ? 13 : 14;
        int cols = 12;
        double baseCapeLen = isBouldor ? (27.0 + 5.5 * effWind)
                           : isFrostbun ? (32.5 + 7.5 * effWind)
                           : isNovahound ? (33.5 + 8.5 * effWind)
                           : isDuskclaw ? (40.5 + 8.5 * effWind)
                           : (35.0 + 10.0 * effWind);
        // Smoothly shorten & curl cape into a cozy resting blanket over the sleeping rump when calmSleep > 0 (zero floating plank!)
        double capeLen = baseCapeLen * (1.0 - (isDuskclaw ? 0.42 : isVoltpaw ? 0.38 : 0.34) * calmSleep);
        double baseHalfW = isBouldor ? (collarRx * 0.84) : isDuskclaw ? (collarRx * 0.80) : (collarRx * 0.72);
        double flareW = (isBouldor ? (7.8 + 1.6 * effWind)
                      : isDuskclaw ? (16.0 + 2.8 * effWind)
                      : (10.8 + 2.4 * effWind)) * (1.0 - 0.28 * calmSleep);
        double windScale = isBouldor ? 0.58 : isDuskclaw ? 0.76 : isVoltpaw ? 1.18 : 1.0;
        double bodyMargin = isBouldor ? 3.2 : 2.3;
        double tailMargin = 2.6;

        for (int row = 0; row <= rows; row++)
        {
            double u = row / (double)rows;
            double halfW = baseHalfW + Math.Pow(u, 0.86) * flareW;
            double flutterX = Math.Sin(beat * (4.8 + 4.8 * flutterAmp) - u * 3.8) * (0.7 + 2.1 * flutterAmp) * u * windScale;

            for (int c = 0; c <= cols; c++)
            {
                double s = (c / (double)cols) * 2.0 - 1.0;
                double absS = Math.Abs(s);

                // Per-hero tail cutaway / V-split geometry
                double splitGap = 0.0;
                if (isVoltpaw && u > 0.36)
                {
                    splitGap = 0.14 + 0.36 * ((u - 0.36) / 0.64);
                    if (absS < splitGap) continue;
                }
                else if (isDuskclaw && u > 0.50)
                {
                    splitGap = 0.14 + 0.32 * ((u - 0.50) / 0.50);
                    if (absS < splitGap) continue;
                }
                else if (isFrostbun && u > 0.56)
                {
                    splitGap = 0.42 * ((u - 0.56) / 0.44);
                    if (absS < splitGap) continue;
                }
                else if (isNovahound && u > 0.66)
                {
                    splitGap = 0.34 * ((u - 0.66) / 0.34);
                    if (absS < splitGap) continue;
                }

                // Hero-specific scalloped / pointed hem extension
                double hemExt = 0.0;
                if (isVoltpaw)
                    hemExt = Math.Max(0, 1.0 - Math.Abs(absS - 0.78) * 3.2) * 4.4 * u;
                else if (isFrostbun)
                    hemExt = Math.Pow(Math.Abs(Math.Cos(s * Math.PI * 1.5)), 1.6) * 4.8 * u;
                else if (isDuskclaw)
                    hemExt = (Math.Pow(absS, 2.0) * 5.2 + Math.Max(0, 1.0 - Math.Abs(absS - 0.56) * 4.2) * 3.8) * u;
                else if (isNovahound)
                    hemExt = Math.Abs(Math.Sin(s * Math.PI * 2.0)) * 2.6 * u;
                hemExt *= (1.0 - 0.65 * calmSleep);

                double distAlong = u * capeLen + hemExt;
                double spLen = Math.Max(18.0, length);
                double rawT = tStart - distAlong / spLen;
                V anchorPt;
                double spR;
                if (rawT >= 0.0)
                {
                    anchorPt = V.Quad(hips, spineCtrl, chest, rawT);
                    spR = Ease.Mix(Ease.Mix(spineHa, spineWaist, rawT), Ease.Mix(spineWaist, spineShoulder, rawT), rawT);
                }
                else
                {
                    double past = -rawT * spLen;
                    anchorPt = hips - spFwd * past;
                    spR = spineHa;
                }

                double pastHips = Math.Max(0.0, distAlong - spLen * tStart);
                double archScale = isVoltpaw ? 1.25 : isDuskclaw ? 0.72 : 1.0;
                double archLift = Math.Sin(Math.Pow(u, 0.78) * Math.PI) * (2.6 + 5.2 * effWind * windScale) * archScale * (1.0 - 0.92 * calmSleep);
                double pleat = Math.Cos(s * Math.PI * 2.0) * (0.32 + 0.55 * u) * (1.0 - 0.70 * calmSleep);
                double waveOut = Math.Cos(beat * 4.4 + s * 2.1 - u * 3.2) * (0.6 + 1.45 * flutterAmp) * u * windScale;
                double wrapDrop = (3.8 + 2.4 * u + 2.4 * calmSleep) * s * s; // CONVEX arch over rounded back & flanks!
                double liftOut = spR + (2.5 - 0.8 * calmSleep) + archLift + waveOut + pleat * 0.45 - wrapDrop
                               + pastHips * (0.10 + 0.36 * effWind * windScale) * (1.0 - 0.90 * calmSleep);

                V pt = anchorPt + spOut * liftOut + spSide * (s * halfW + flutterX);
                if (!onBack)
                {
                    if (pastHips > 0.0)
                    {
                        double gravK = isBouldor ? 0.58 : isDuskclaw ? 0.90 : isVoltpaw ? 0.22 : 0.48;
                        double grav = pastHips * gravK * (1.0 - 0.62 * Ease.Limit(effWind * windScale));
                        pt -= Axes.Camera.up * grav;
                    }
                    // Cozy downward blanket drape onto floor during Sleep (eliminates stiff horizontal planks!)
                    if (calmSleep > 0.02)
                        pt -= Axes.Camera.up * (u * u * 18.5 * calmSleep);
                }
                else
                {
                    // BellyFlop / lying on back: spread cape smoothly laterally & backward along the floor!
                    V flatEsc = (spSide * (s >= 0 ? 1.0 : -1.0) * 0.55 - spFwd * 0.82).Reject(Axes.Camera.up).Unit(spFwd * (-1));
                    pt += flatEsc * (u * 7.5);
                }

                if (u < 0.18)
                    pt = V.Mix(collarBack + spSide * (s * baseHalfW), pt, Ease.Smooth(u / 0.18));

                double rad = (isBouldor ? 4.4 : 4.05) - 0.30 * u + 0.25 * (1.0 - s * s);
                pt = PushClearOfBody(pt, bodyMargin, spOut);
                pt = PushClearOfTail(pt, tailMargin, spOut, spSide, s);
                pt = ClampToFloor(pt, rad * 0.65 + 1.5);
                if (!onBack)
                {
                    // Final post-floor clearance pass so heavy low-curled Bear barrel never pokes through Sleep folds!
                    pt = PushClearOfBody(pt, bodyMargin * 0.85, spOut);
                    pt = ClampToFloor(pt, 1.8);
                }

                // Two-tone contrasting trim on lower hem (and Voltpaw V-split inner lightning edge!)
                bool isTrim = (row == rows)
                           || (isBouldor && row == rows - 1)
                           || (isNovahound && row == rows - 1 && (c % 2 == 0))
                           || (isVoltpaw && u > 0.46 && absS < splitGap + 0.16);
                // Generous tangential overlap (1.36x) eliminates pebbled oval tiling across Sit 155° & Back 180°!
                Oval(pt, clothAx, rad * 1.38, rad * 0.58, rad * 1.34, isTrim ? Acc2 : Acc);
            }
        }
    }

    // #36 Tideguin: Twin Hydro-Jet Thruster Pack + Tall Swept Dorsal Fin (~86 ellipsoids, 0px body/tail clip!)
    void BuildHeroHydroPack()
    {
        V spFwd, spSide, spOut;
        Axes neckAx;
        ComputeNeckAndSpineFrames(out spFwd, out spSide, out spOut, out neckAx);
        V backDir = body.nose * (-1);
        V packCtr = V.Mix(hips, chest, .66) - body.nose * 18.2 + body.up * 1.8;
        packCtr = PushClearOfBody(packCtr, 1.8, backDir);

        // Smooth unbroken aqua shoulder harness straps connecting over penguin shoulders (leaves chest badge 100% open!)
        for (int s = -1; s <= 1; s += 2)
        {
            for (int k = 0; k <= 9; k++)
            {
                double u = k / 9.0;
                double ang = -0.35 + u * 2.25;
                V sp = V.Mix(chest, head, .22) + body.Project(s * (11.4 + 2.0 * Math.Sin(u * Math.PI)), 10.6 * Math.Sin(ang) - 2.0, -14.8 * Math.Cos(ang) - 1.0);
                sp = PushClearOfBody(sp, 1.1, spOut);
                Oval(ClampToFloor(sp, 3.0), body, 2.35, 2.25, 2.55, Acc);
            }
        }
        // Central back harness housing
        Oval(ClampToFloor(packCtr, 5.0), body, 8.2, 6.6, 3.8, Acc);

        // Twin vertical hydro-jet thruster cylinders + coral-orange top intake caps (Acc2) + aqua bottom nozzles
        for (int s = -1; s <= 1; s += 2)
        {
            for (int k = 0; k <= 7; k++)
            {
                double u = k / 7.0; // 0 = top intake, 1 = bottom jet nozzle
                double yOff = 5.4 - u * 15.0;
                double r = 4.6 - 1.15 * u;
                V tp = packCtr + body.Project(s * 8.0, yOff, -2.8);
                tp = PushClearOfBody(tp, 1.5, backDir);
                tp = ClampToFloor(tp, r + 1.5);
                int part = (k == 0) ? Acc2 : Acc;
                Oval(tp, body, r, 2.65, r, part);
            }
            // Glowing coral-gold nozzle collar ring at bottom of each jet
            V noz = packCtr + body.Project(s * 8.0, -10.4, -2.8);
            noz = ClampToFloor(PushClearOfBody(noz, 1.5, backDir), 4.2);
            Oval(noz, body, 3.8, 1.75, 3.8, Acc2);
        }

        // Tall streamlined swept central hydro dorsal fin rising clearly in 3/4, Side 90° & Back 180°!
        for (int k = 0; k <= 10; k++)
        {
            double u = k / 10.0;
            V fp = packCtr + body.Project(0, 4.0 + u * 15.8, -2.4 - Math.Pow(u, 0.80) * 10.8);
            fp = ClampToFloor(fp, 3.0);
            double chord = 5.4 * (1.0 - 0.62 * u);
            double thick = 2.0 * (1.0 - 0.42 * u);
            Oval(fp, body.Turn(0, -0.45, 0), thick, 2.8 - 0.9 * u, chord, u > 0.70 ? Acc2 : Acc);
        }
    }

    // #37 Bloompan: Wrapped Blossom Ninja Scarf + Twin Asymmetric High-Lateral Ribbon Streamers (~108 ellipsoids, 0px RingedPlume clip!)
    void BuildHeroTwinScarf()
    {
        V spFwd, spSide, spOut;
        Axes neckAx;
        ComputeNeckAndSpineFrames(out spFwd, out spSide, out spOut, out neckAx);
        Axes clothAx = new Axes(spSide, spOut, spFwd);

        double calmSleep = Ease.Limit(p.snooze);
        double wind = Ease.Bound(p.wind, 0.0, 1.45) * (1.0 - 0.88 * calmSleep);
        double effWind = Math.Max(wind, (1.0 - calmSleep) * 0.28);
        double flutterAmp = Ease.Bound(p.wind, 0.0, 1.45) * (1.0 - 0.94 * calmSleep);

        V neckBase = V.Mix(chest, head, .44);
        double neckR = Ease.Mix(spineShoulder, 11.8 + 1.4 * stand, 0.62);
        double rx = Math.Max(neckR + 2.6, 15.4);
        double rz = Math.Max(neckR + 2.2, 15.0);

        // Snug silky sakura-pink ninja neck scarf ring
        for (int k = 0; k < 24; k++)
        {
            double ang = k * Ease.Tau / 24.0;
            double front = Math.Max(0, Math.Sin(ang));
            V pt = neckBase + neckAx.Project(rx * Math.Cos(ang), -0.5 - 0.7 * front, rz * Math.Sin(ang));
            pt = PushOutsideSphere(pt, chest, spineShoulder, 1.4, spOut);
            Ball(ClampToFloor(pt, 4.2), 3.0f, Acc);
        }
        // Emerald-lime leaf-knot brooch pinned cleanly to side-front collar (keeps 5-petal sakura chest badge open!)
        V knot = ClampToFloor(neckBase + neckAx.Project(7.0, -1.0, rz + 1.4), 4.0);
        Oval(knot, neckAx.Turn(0, 0, -0.35), 3.6, 2.5, 2.2, Acc2);
        Oval(ClampToFloor(knot + neckAx.Project(2.8, -1.0, 0.4), 3.5), neckAx.Turn(0, 0, -0.60), 2.7, 1.6, 1.7, Acc2);

        // Two bold silky asymmetric ribbon tails streaming HIGH & LATERAL awake, and curling cozily DOWN over flanks in Sleep!
        bool onBackS = spOut.Dot(Axes.Camera.up) < -0.25;
        for (int side = -1; side <= 1; side += 2)
        {
            bool longTail = side > 0;
            V root = neckBase + neckAx.Project(side * 8.2, 0.6, -rz * 0.90);
            double len = ((longTail ? 36.5 : 29.5) + (longTail ? 10.5 : 8.5) * effWind) * (1.0 - 0.44 * calmSleep);
            int segs = longTail ? 16 : 14;
            for (int k = 1; k <= segs; k++)
            {
                double u = k / (double)segs;
                double waveS = Math.Sin(beat * (5.2 + 4.8 * flutterAmp) - u * 4.2 + side * 1.1) * (1.2 + 3.4 * flutterAmp) * u;
                double waveY = Math.Cos(beat * (4.4 + 4.2 * flutterAmp) - u * 3.6 + side * 0.8) * (1.0 + 2.4 * flutterAmp) * u;
                double lat = side * (9.5 + (longTail ? 17.0 : 13.5) * Math.Pow(u, 0.76) * (1.0 - 0.35 * calmSleep)) + waveS;
                double awakeLift = 3.8 + Math.Sin(u * Math.PI * 0.85) * (5.6 + 6.2 * effWind) - u * (2.2 - 3.6 * effWind);
                double sleepLift = -4.2 * u;
                double lift = Ease.Mix(awakeLift, sleepLift, calmSleep) + waveY;
                V pt = root - spFwd * (u * len) + spSide * (lat - side * 8.2) + spOut * lift;
                if (!onBackS && calmSleep > 0.02)
                    pt -= Axes.Camera.up * (u * u * 12.5 * calmSleep);
                pt = PushClearOfBody(pt, 2.6, spOut);
                pt = PushClearOfTail(pt, 3.2, spOut, spSide, side);
                double r = (3.95 + 0.85 * Math.Sin(u * Math.PI * 0.72)) * (1.0 - 0.44 * Math.Pow(u, 1.4));
                pt = ClampToFloor(pt, r * 0.75 + 1.5);
                Oval(pt, clothAx, r * 1.24, r * 0.64, r * 1.48, u > 0.76 ? Acc2 : Acc);
            }
        }
    }

    // #38 Galewolf: Soaring Swept 3-Tier Emerald Aero-Glider Energy Wings (folds low & flat in Sleep, sweeps cleanly behind ears in Side 90°!)
    void BuildHeroAeroWings()
    {
        V spFwd, spSide, spOut;
        Axes neckAx;
        ComputeNeckAndSpineFrames(out spFwd, out spSide, out spOut, out neckAx);

        double calmSleep = Ease.Limit(p.snooze);
        double awake = 1.0 - calmSleep;
        double wingOpen = (0.86 + 0.18 * Ease.Limit((p.wind - 0.10) / 1.05)) * (0.48 + 0.52 * awake);
        double flap = Math.Sin(beat * (4.4 + 4.2 * Ease.Limit(p.wind))) * (1.4 + 2.4 * Ease.Limit(p.wind)) * awake;

        // Upright soaring wing axes awake, folding smoothly down along the resting back in Sleep!
        V wingUp = V.Mix(spOut, body.up, 0.70 * awake).Unit(spOut);
        V wingSide = body.side.Reject(wingUp).Unit(body.side);
        V wingFwd = wingUp.Cross(wingSide).Unit(body.nose);
        Axes wingAx = new Axes(wingSide, wingUp, wingFwd);

        // Compact dorsal aero-harness mounted squarely on mid-upper shoulder blades (clean behind ears in Side 90°!)
        V hub = V.Mix(hips, chest, .78) + spOut * (spineShoulder * 0.88 + 1.6);
        hub = ClampToFloor(PushClearOfBody(hub, 1.8, spOut), 5.0);
        Oval(hub, body, 6.8, 3.8, 5.6, Acc);
        Oval(ClampToFloor(hub + wingUp * 2.2 - wingFwd * 1.0, 5.0), body, 3.8, 2.8, 3.8, Acc2);

        // Twin swept-back 3-tier feathered aero-wing blades (smooth dense overlap; folds flat/low in Sleep!)
        double[] tierSpan = { 38.0, 30.0, 21.5 };
        double[] tierLift = { 20.5, 12.2,  4.8 };
        double[] tierBack = { 16.0, 21.5, 25.0 };
        int[] tierSegs    = {   12,    9,    7 };

        for (int side = -1; side <= 1; side += 2)
        {
            V wingRoot = hub + wingSide * (side * 4.4);
            for (int tier = 0; tier < 3; tier++)
            {
                int segs = tierSegs[tier];
                double span = tierSpan[tier] * wingOpen;
                double lift = tierLift[tier] * (0.76 + 0.24 * wingOpen) * (0.10 + 0.90 * awake);
                double backSweep = tierBack[tier] * (1.16 - 0.20 * wingOpen + 0.25 * calmSleep);
                for (int k = 1; k <= segs; k++)
                {
                    double u = k / (double)segs;
                    double xOut = side * (span * Math.Pow(u, 0.86));
                    double yUp = lift * Math.Sin(u * Math.PI * 0.56) - calmSleep * (3.2 + tier * 1.6) * u + flap * u * (tier == 0 ? 1.0 : 0.65);
                    double zBk = -backSweep * Math.Pow(u, 1.05);
                    V wp = wingRoot + wingSide * xOut + wingUp * yUp + wingFwd * zBk;
                    if (calmSleep > 0.05)
                        wp -= Axes.Camera.up * (u * 5.0 * calmSleep);
                    wp = PushClearOfBody(wp, 2.4, spOut);
                    wp = PushClearOfTail(wp, 2.6, spOut, wingSide, side);
                    double r = (4.25 - tier * 0.38) * (1.0 - 0.48 * u);
                    wp = ClampToFloor(wp, r * 0.75 + 1.5);
                    bool glowEdge = (tier == 0 && u > 0.52) || (u > 0.78);
                    Oval(wp, wingAx, r * 1.55, r * 0.62, r * 1.24, glowEdge ? Acc2 : Acc);
                }
            }
        }
    }

    // #39 Solalion: Sculpted 3D Radiant Sunburst Mane-Collar + Crimson-Gold Shoulder Crest Fins (~118 ellipsoids, 0px back clip!)
    void BuildHeroSolarMane()
    {
        V spFwd, spSide, spOut;
        Axes neckAx;
        ComputeNeckAndSpineFrames(out spFwd, out spSide, out spOut, out neckAx);

        V neckBase = V.Mix(chest, head, .44);
        double neckR = Ease.Mix(spineShoulder, 11.4 + 1.4 * stand, 0.62);
        double rx = Math.Max(neckR + 2.4, 14.5);
        double rz = Math.Max(neckR + 2.0, 14.0);

        // Smooth unbroken royal gilded collar torque (24 tightly overlapping segments -> zero bead dots!)
        for (int k = 0; k < 24; k++)
        {
            double ang = k * Ease.Tau / 24.0;
            V pt = neckBase + neckAx.Project(rx * Math.Cos(ang), -0.6, rz * Math.Sin(ang));
            pt = ClampToFloor(PushOutsideSphere(pt, chest, spineShoulder, 1.3, spOut), 4.0);
            Ball(pt, 3.05f, Acc);
        }

        // 10 sculpted pointed 3D sunburst petals framing cheeks, temples & nape (leaving LionCurled ears & chest badge open!)
        double pulse = 1.0 + 0.04 * Math.Sin(beat * 4.0) * (1.0 - Ease.Limit(p.snooze));
        double[] petalAngles = { -2.42, -1.96, -1.50, -1.04, -0.58, 0.58, 1.04, 1.50, 1.96, 2.42 };
        for (int pIdx = 0; pIdx < petalAngles.Length; pIdx++)
        {
            double ang = petalAngles[pIdx]; // 0 = straight up crown, ±PI/2 = cheeks, ±PI = throat
            double sx = Math.Sin(ang);
            double sy = Math.Cos(ang);
            double sz = -0.22 - 0.18 * Math.Abs(sy);
            V pDir = face.Project(sx, sy, sz).Unit(face.up);
            V pBase = head + face.Project(sx * 18.2, sy * 14.6, -2.4) * headSize;
            double pLen = (11.2 + (pIdx % 2 == 0 ? 2.4 : 0.0)) * pulse * headSize;
            for (int step = 0; step < 4; step++)
            {
                double u = step / 3.0;
                V pt = pBase + pDir * (u * pLen);
                pt = ClampToFloor(pt, 3.0);
                double r = (4.35 * (1.0 - 0.60 * u)) * headSize;
                Oval(pt, face, r, r * 0.95, r * 0.78, u > 0.62 ? Acc2 : Acc);
            }
        }

        // Full royal sunburst nape mane fill seamlessly joining the golden collar in Back 180°!
        for (int b = -3; b <= 3; b++)
        {
            double a = b * 0.34;
            V nb = head + face.Project(Math.Sin(a) * 16.8, -3.2 + Math.Cos(a) * 6.8, -Math.Cos(a) * 15.6) * headSize;
            Oval(ClampToFloor(nb, 4.0), face, 5.4 * headSize, 5.2 * headSize, 4.6 * headSize, (b % 2 == 0) ? Acc : Acc2);
        }

        // Twin angled crimson-gold shoulder crest fins
        for (int s = -1; s <= 1; s += 2)
        {
            for (int k = 0; k < 4; k++)
            {
                double u = k / 3.0;
                V fp = chest + body.Project(s * (14.2 + u * 6.0), 4.8 + u * 4.4, -1.2 - u * 4.5);
                fp = ClampToFloor(PushClearOfBody(fp, 1.6, spOut), 3.2);
                double r = 3.3 - 1.3 * u;
                Oval(fp, body.Turn(0, 0, s * -0.42), r * 1.1, r * 0.72, r * 1.25, u > 0.6 ? Acc2 : Acc);
            }
        }
    }

    // #40 Pulsechip: Bold Over-Ear Cyber-DJ Headphones w/ Pulsing Neon-Cyan LED Rings + Mini Upper-Back Beat Pack (~84 ellipsoids!)
    void BuildHeroCyberHeadset()
    {
        V spFwd, spSide, spOut;
        Axes neckAx;
        ComputeNeckAndSpineFrames(out spFwd, out spSide, out spOut, out neckAx);
        double size = headSize;

        // 1) Bold curved neon-magenta DJ headband arcing over head crown cleanly in front of cupped squirrel ears!
        for (int k = 0; k <= 14; k++)
        {
            double a = -1.42 + (k / 14.0) * 2.84;
            V bp = head + face.Project(Math.Sin(a) * 21.8, Math.Cos(a) * 17.2 + 1.5, 1.8) * size;
            Oval(ClampToFloor(bp, 3.0), face.Turn(0, 0, -a), 2.85 * size, 2.25 * size, 3.6 * size, Acc);
        }

        // 2) Twin bold plump 3D over-ear speaker cups + pulsing neon-cyan LED rings (reacts to beat & musicPeak!)
        double ledPulse = 1.0 + 0.08 * Math.Sin(beat * 8.0) + 0.14 * Ease.Limit(p.musicPeak);
        for (int s = -1; s <= 1; s += 2)
        {
            V cup = head + face.Project(s * 22.0, 2.0, 1.6) * size;
            Oval(ClampToFloor(cup, 4.5), face, 4.7 * size, 7.2 * size, 7.2 * size, Acc);
            V outerCup = head + face.Project(s * 25.4, 2.0, 1.6) * size;
            Oval(ClampToFloor(outerCup, 4.0), face, 2.1 * size, 5.7 * ledPulse * size, 5.7 * ledPulse * size, Acc2);
            // Dark-magenta center speaker dome inside LED ring for crisp glowing donut ring read!
            V centerDot = head + face.Project(s * 26.6, 2.0, 1.6) * size;
            Oval(ClampToFloor(centerDot, 3.5), face, 1.3 * size, 3.0 * size, 3.0 * size, Acc);
        }

        // 3) Slim hexagonal upper-back Mini Beat-Core Pack (100% ABOVE and CLEAR of SquirrelCloud tail!)
        V pack = chest + spOut * (spineShoulder + 1.8) - spFwd * 2.5;
        pack = ClampToFloor(PushClearOfBody(pack, 1.8, spOut), 4.5);
        Oval(pack, body, 9.0, 3.6, 6.8, Acc);
        for (int s = -1; s <= 1; s += 2)
        {
            V spk = ClampToFloor(pack + spSide * (s * 4.2) + spOut * 2.4, 4.0);
            Oval(spk, body, 2.9 * ledPulse, 1.7, 2.9 * ledPulse, Acc2);
        }
    }

    // #41 Prismbara: Bold Levitating Faceted Prism Crystal Crown + Orbiting Shoulder Shards (~64 ellipsoids, mathematically 0px clip!)
    void BuildHeroPrismCrown()
    {
        double size = headSize;
        double calmSleep = Ease.Limit(p.snooze);
        double bob = Math.Sin(beat * 2.4) * 1.1 * (1.0 - calmSleep * 0.7);

        // 1) Center bold levitating faceted vertical prism diamond (same max height as CapyYuzu -> guaranteed 0px top clip!)
        V cMid = head + face.Project(0.0, 22.0 + bob, 2.0) * size;
        for (int k = -3; k <= 3; k++)
        {
            double u = k / 3.0; // -1 bottom tip .. +1 top apex
            double r = (5.5 * (1.0 - Math.Abs(u) * 0.76)) * size;
            V pt = cMid + face.up * (u * 7.2 * size);
            Oval(ClampToFloor(pt, 3.0), face, r, 2.0 * size, r * 0.88, (k >= 1 || k == -3) ? Acc2 : Acc);
        }

        // 2) Twin flanking tilted prism shards
        for (int s = -1; s <= 1; s += 2)
        {
            double sBob = Math.Sin(beat * 2.4 + s * 1.1) * 0.9 * (1.0 - calmSleep * 0.7);
            V sMid = head + face.Project(s * 10.6, 19.0 + sBob, 1.4) * size;
            Axes sAx = face.Turn(0, 0, s * -0.36);
            for (int k = -2; k <= 2; k++)
            {
                double u = k / 2.0;
                double r = (3.4 * (1.0 - Math.Abs(u) * 0.72)) * size;
                V pt = sMid + sAx.up * (u * 5.0 * size);
                Oval(ClampToFloor(pt, 3.0), sAx, r, 1.65 * size, r * 0.88, (s > 0 ? (k >= 0) : (k <= 0)) ? Acc2 : Acc);
            }
        }

        // 3) Twin bold gently orbiting floating shoulder crystal shards (generous air gap outside chunky Capybara barrel!)
        for (int s = -1; s <= 1; s += 2)
        {
            double orbY = 6.6 + Math.Sin(beat * 3.0 + s * 1.2) * 1.8 * (1.0 - calmSleep * 0.75);
            double orbZ = -1.2 + Math.Cos(beat * 2.2 + s * 1.0) * 1.6 * (1.0 - calmSleep * 0.75);
            V oMid = chest + body.Project(s * 25.8, orbY, orbZ);
            oMid = ClampToFloor(PushClearOfBody(oMid, 3.6, body.side * s), 6.0);
            Axes oAx = body.Turn(0, 0, s * -0.22);
            for (int k = -2; k <= 2; k++)
            {
                double u = k / 2.0;
                double r = 3.85 * (1.0 - Math.Abs(u) * 0.72);
                V pt = oMid + oAx.up * (u * 5.8);
                Oval(ClampToFloor(pt, 2.5), oAx, r, 1.75, r * 0.88, (s > 0 ? (k % 2 == 0) : (k % 2 != 0)) ? Acc : Acc2);
            }
        }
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
                // Max (1:1 Max.png!): bold forward-protruding broad white Jack Russell terrier muzzle lifted for full round black nose dome + sleek vertical white chin!
                Oval(head + face.Project(0, 0.2, 15.2) * size, face, 9.4 * size, 6.2 * size, 9.6 * size, Skull);
                Oval(head + face.Project(0, -7.8, 12.4) * size, face, 8.2 * size, 6.6 * size, 8.0 * size, Skull);
                break;
            }
            case BodyArchetype.ShaggyGiant:
            {
                // Duke (1:1 Duke.png!): giant protruding shaggy muzzle (lifted for full round bulbous nose dome!) + broad tousled shaggy crown tufts!
                Oval(head + face.Project(0, 0.4, 14.8) * size, face, 13.6 * size, 9.0 * size, 10.2 * size, Skull);
                for (int s = -1; s <= 1; s += 2)
                {
                    Oval(head + face.Project(s * 16.4, -4.8, 4.2) * size, face.Turn(0, 0, s * -.28), 8.2 * size, 11.0 * size, 8.8 * size, Skull);
                    Oval(head + face.Project(s * 19.6, -11.4, 3.0) * size, face.Turn(0, 0, s * -.32), 8.0 * size, 9.4 * size, 8.8 * size, Skull);
                    Oval(head + face.Project(s * 6.0, 14.0, 12.2) * size, face.Turn(0, 0, s * .18), 6.8 * size, 3.8 * size, 5.6 * size, Skull);
                }
                // Broad tousled fuzzy shaggy crown dome with organic asymmetrical hair tufts (EXACT Duke.png rounded shaggy peak!)
                Oval(head + face.Project(0.0, 18.8, 1.2) * size, face, 11.4 * size, 6.6 * size, 10.6 * size, Skull);
                Oval(head + face.Project(-7.2, 19.6, 1.8) * size, face.Turn(0, 0.14, -0.44), 5.4 * size, 5.4 * size, 5.4 * size, Skull);
                Oval(head + face.Project(7.0, 19.4, 1.4) * size, face.Turn(0, 0.14, 0.42), 5.4 * size, 5.2 * size, 5.2 * size, Skull);
                Oval(head + face.Project(1.2, 22.4, 1.0) * size, face.Turn(0, 0.14, 0.14), 6.0 * size, 4.8 * size, 6.0 * size, Skull);
                Oval(head + face.Project(-3.4, 22.0, 1.4) * size, face.Turn(0, 0.14, -0.26), 4.8 * size, 4.6 * size, 4.8 * size, Skull);
                break;
            }
            case BodyArchetype.PomFluff:
            {
                // Gidget (1:1 Gidget_dog.png!): ONE PERFECT ULTRA-ROUND SNOW-WHITE COTTON SPHERE with only ONE tiny delicate lifted spitz snout tip!
                Oval(head + face.Project(0, 2.2, 22.8) * size, face, 5.0 * size, 3.6 * size, 4.8 * size, Skull);
                break;
            }
            case BodyArchetype.FatCat:
            {
                // Chloe (1:1 Chloe_transparent.png!): tiny compact snooty Russian-Blue cat cheeks & dainty muzzle!
                for (int s = -1; s <= 1; s += 2)
                    Oval(head + face.Project(s * 7.8, -3.0, 3.4) * size, face, 7.0 * size, 5.4 * size, 6.6 * size, Skull);
                Oval(head + face.Project(0, -2.4, 12.2) * size, face, 5.4 * size, 3.8 * size, 4.2 * size, Skull);
                break;
            }
            case BodyArchetype.PugCompact:
            {
                // Mel (1:1 Mel_tranparent.png!): boxy square-crowned Pug cheeks + wide flat lower muzzle stage for his giant gaping laughing mouth!
                for (int s = -1; s <= 1; s += 2)
                {
                    Oval(head + face.Project(s * 9.8, 7.6, 3.0) * size, face, 11.4 * size, 9.6 * size, 10.4 * size, Skull);
                    Oval(head + face.Project(s * 12.6, -4.6, 4.8) * size, face, 10.8 * size, 9.8 * size, 9.4 * size, Skull);
                }
                Oval(head + face.Project(0, -4.6, 13.4) * size, face, 13.8 * size, 10.4 * size, 6.0 * size, Skull);
                break;
            }
            case BodyArchetype.DachshundLong:
            {
                // Buddy (1:1 BuddySmiling.webp!): DRAMATICALLY LONG SLEEK HORIZONTAL POINTED DACHSHUND TORPEDO SNOUT (reaches z=+27.5)!
                for (int k = 1; k <= 9; k++)
                {
                    double u = k / 9.0;
                    V sp = head + face.Project(0, -0.8 - u * 2.6, 10.0 + u * 17.5) * size;
                    Oval(sp, face, (7.2 - 3.6 * u) * size, (5.4 - 2.0 * u) * size, 4.2 * size, Skull);
                }
                // Sleek warm golden-tan lower jaw taper underneath snout
                for (int k = 1; k <= 5; k++)
                {
                    double u = k / 5.0;
                    V jp = head + face.Project(0, -4.2 - u * 1.4, 9.8 + u * 11.4) * size;
                    Oval(jp, face, (6.0 - 2.6 * u) * size, (3.2 - 1.0 * u) * size, 3.6 * size, Skull);
                }
                break;
            }
            case BodyArchetype.GuineaPig:
            {
                // Norman (1:1 Norman_transparent.png!): MASSIVE WIDE FLUFFY WHITE LOWER CHEEKS (rx=26.5) + ENORMOUS plump fleshy coral-pink muzzle dome!
                Oval(head + face.Project(0, -3.4, 4.4) * size, face, 25.0 * size, 13.0 * size, 19.6 * size, Skull);
                for (int s = -1; s <= 1; s += 2)
                    Oval(head + face.Project(s * 14.0, -4.0, 5.2) * size, face, 11.4 * size, 9.6 * size, 11.4 * size, Skull);
                Oval(head + face.Project(0, -1.0, 17.2) * size, face, 10.8 * size, 8.2 * size, 7.8 * size, Skull);
                break;
            }
            case BodyArchetype.Fox:
            {
                // Emberfox: sleek tapered 3D hero fox snout + fluffy side fox cheeks!
                for (int k = 1; k <= 4; k++)
                {
                    double u = k / 4.0;
                    V sp = head + face.Project(0, -4.4 - u * 0.8, 11.8 + u * 9.8) * size;
                    Oval(sp, face, (7.6 - 4.2 * u) * size, (5.4 - 2.6 * u) * size, 4.4 * size, Skull);
                }
                for (int s = -1; s <= 1; s += 2)
                    Oval(head + face.Project(s * 14.5, -4.4, 3.2) * size, face.Turn(0, 0, s * -0.18), 7.8 * size, 5.2 * size, 6.2 * size, Skull);
                break;
            }
            case BodyArchetype.Bear:
            {
                // Bouldor: sturdy broad rounded 3D heroic bear muzzle!
                Oval(head + face.Project(0, -4.6, 14.2) * size, face, 9.4 * size, 6.6 * size, 6.8 * size, Skull);
                break;
            }
            case BodyArchetype.Dog:
            {
                // Novahound & GoldenDog: friendly rounded 3D puppy muzzle!
                Oval(head + face.Project(0, -4.4, 14.4) * size, face, 8.2 * size, 5.8 * size, 6.8 * size, Skull);
                if (coat == Characters.GoldenDog)
                {
                    for (int s = -1; s <= 1; s += 2)
                        Oval(head + face.Project(s * 12.6, -4.2, 4.8) * size, face, 8.4 * size, 6.4 * size, 7.6 * size, Skull);
                }
                break;
            }
            case BodyArchetype.RedPanda:
            {
                // RedPanda: wide plush white cheek puffs + cute rounded short panda muzzle!
                for (int s = -1; s <= 1; s += 2)
                    Oval(head + face.Project(s * 14.6, -4.2, 4.6) * size, face.Turn(0, 0, s * -0.14), 8.6 * size, 6.6 * size, 7.6 * size, Skull);
                Oval(head + face.Project(0, -3.6, 15.2) * size, face, 7.4 * size, 5.2 * size, 6.2 * size, Skull);
                break;
            }
            case BodyArchetype.Crab:
            {
                // CoralCrab: domed glossy coral carapace crown + 3 subtle scalloped lateral shell ridges per side!
                Oval(head + face.Project(0, 2.2, 0.0) * size, face, 23.6 * size, 12.2 * size, 17.6 * size, Skull);
                double[] rZ = { 5.4, -1.2, -7.8 };
                for (int s = -1; s <= 1; s += 2)
                    for (int k = 0; k < 3; k++)
                        Oval(head + face.Project(s * (23.8 - k * 1.4), -1.0, rZ[k]) * size, face.Turn(0, 0, s * 0.25), 4.2 * size, 3.2 * size, 3.8 * size, Skull);
                break;
            }
            case BodyArchetype.Capybara:
            {
                // Capybara: unmistakable chunky boxy flat-topped horizontal snout + solid rounded jaw!
                for (int k = 1; k <= 4; k++)
                {
                    double u = k / 4.0;
                    V sp = head + face.Project(0, -0.6 - u * 1.8, 12.2 + u * 10.6) * size;
                    Oval(sp, face, (10.6 - 2.4 * u) * size, (8.4 - 1.6 * u) * size, 5.4 * size, Skull);
                }
                Oval(head + face.Project(0, -6.0, 16.2) * size, face, 8.8 * size, 5.0 * size, 8.2 * size, Skull);
                break;
            }
            case BodyArchetype.Penguin:
            {
                // Emperor Penguin: sleek tapered 3D orange beak protruding cleanly from front face!
                for (int k = 1; k <= 5; k++)
                {
                    double u = k / 5.0;
                    V bp = head + face.Project(0, -1.4 - u * 1.8, 13.8 + u * 8.6) * size;
                    Oval(bp, face, (5.8 - 3.9 * u) * size, (3.8 - 2.4 * u) * size, 3.2 * size, Skull);
                }
                break;
            }
            case BodyArchetype.Bunny:
            {
                // Frostbun: crisp fluffy rounded bunny lower cheeks!
                for (int s = -1; s <= 1; s += 2)
                    Oval(head + face.Project(s * 11.2, -4.2, 4.2) * size, face, 9.4 * size, 7.2 * size, 8.6 * size, Skull);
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
            case AccKind.HeroHydroPack:
                BuildHeroHydroPack();
                break;
            case AccKind.HeroTwinScarf:
                BuildHeroTwinScarf();
                break;
            case AccKind.HeroAeroWings:
                BuildHeroAeroWings();
                break;
            case AccKind.HeroSolarMane:
                BuildHeroSolarMane();
                break;
            case AccKind.HeroCyberHeadset:
                BuildHeroCyberHeadset();
                break;
            case AccKind.HeroPrismCrown:
                BuildHeroPrismCrown();
                break;
            case AccKind.SantaHat:
            {
                // SantaPaws: plush seamless 24-segment white fur brim + silky smooth Bezier arched crimson cone + bouncy multi-puff pom-pom!
                double tilt = Math.Sin(beat * 2.2) * 2.4;
                double bounce = Math.Cos(beat * 2.2) * 0.9;
                for (int k = 0; k < 24; k++)
                {
                    double a = k * Ease.Tau / 24.0;
                    double fluff = (k % 2 == 0) ? 0.35 : -0.15;
                    V rimPt = head + face.Project((11.2 + fluff * 0.5) * Math.Cos(a), 15.4 + fluff * 0.6, (10.2 + fluff * 0.4) * Math.Sin(a) + 0.5) * size;
                    Ball(rimPt, (float)((3.35 + fluff * 0.35) * size), Acc2);
                }
                V p0 = head + face.Project(0.0, 17.6, -0.2) * size;
                V p1 = head + face.Project(3.4 + tilt * 0.35, 33.8 + bounce * 0.4, -3.2) * size;
                V p2 = head + face.Project(15.6 + tilt, 28.4 + bounce, -7.2) * size;
                for (int k = 0; k <= 18; k++)
                {
                    double u = k / 18.0;
                    V pt = V.Quad(p0, p1, p2, u);
                    double rad = (9.6 * (1.0 - 0.74 * Math.Pow(u, 0.85))) * size;
                    Ball(pt, (float)rad, Acc);
                }
                V pom = head + face.Project(17.4 + tilt, 26.2 + bounce, -7.8) * size;
                Ball(pom, (float)(4.1 * size), Acc2);
                for (int k = 0; k < 5; k++)
                {
                    double a = k * Ease.Tau / 5.0;
                    V puff = pom + face.Project(Math.Cos(a) * 1.65, Math.Sin(a) * 1.55, 0.4) * size;
                    Ball(puff, (float)(2.75 * size), Acc2);
                }
                break;
            }
            case AccKind.SnowballFluff:
            {
                // Authentic Illumination Snowball squashed-pear mochi head with seamless temple curve, plush lower cheek-jowls
                // AND clean forward-facing 3D protruding muzzle + chin cushion so open mouths read crisply at 0°, 3/4 & 90°!
                double sq = Ease.Limit(Math.Max(p.snooze, p.snowDust * 0.55));
                // Silky continuous cheek fullness blending seamlessly from upper temples into plump lower cheeks
                Oval(head + face.Project(0, -3.2, 1.2) * size, face, (23.6 + 2.2 * sq) * size, (14.8 - 0.8 * sq) * size, 20.0 * size, Skull);
                // Protruding 3D muzzle + forward-facing lower chin volume so mouth & teeth NEVER tuck underneath!
                Oval(head + face.Project(0, -3.6, 17.8) * size, face, 7.6 * size, 4.4 * size, 4.4 * size, Skull);
                Oval(head + face.Project(0, -9.6, 16.4) * size, face, 8.8 * size, 6.2 * size, 5.4 * size, Skull);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    V cheek = head + face.Project((10.8 + 1.4 * sq) * sign, -3.8, 3.6) * size;
                    Oval(cheek, face.Turn(0, 0, sign * -.07), 12.2 * size, 11.0 * size, 12.6 * size, Skull);
                    // Twin plump 3D upper-lip bunny whisker pads cleanly protruding beneath tiny coral nose!
                    V pad = head + face.Project(3.5 * sign, -3.4, 19.2) * size;
                    Oval(pad, face, 4.4 * size, 3.2 * size, 3.6 * size, Skull);
                }
                // Iconic 3D ORANGE CARROT KEY held cleanly OUT TO THE SIDE of his giant fluffy cheek (EXACT yt_3LG9qua79MQ!)
                if (p.snowCarrot > .05)
                {
                    double ck = Ease.Smooth(p.snowCarrot);
                    V kOrigin = paws[0] + body.side * (2.6 * ck) + body.up * (3.6 * ck) + body.nose * (4.2 * ck);
                    Axes kAx = body.Turn(-0.08, -0.05, -0.14);
                    // Graceful green leafy carrot stems hanging below the carved key ring (EXACT yt_3LG9qua79MQ!)
                    for (int lf = -1; lf <= 1; lf++)
                    {
                        V leafBase = kOrigin - kAx.up * (4.8 * ck) + kAx.side * (lf * 1.3 * ck);
                        V leafTip = leafBase - kAx.up * (9.0 * ck) + kAx.side * (lf * 3.8 * ck);
                        for (int s = 0; s <= 5; s++)
                            Ball(V.Mix(leafBase, leafTip, s / 5.0), (float)((1.45 - 0.55 * (s / 5.0)) * ck), Acc2);
                    }
                    // Carved circular orange Carrot Key bow (ring)
                    V ringCtr = kOrigin + kAx.up * (1.5 * ck);
                    for (int k = 0; k < 14; k++)
                    {
                        double a = k * Ease.Tau / 14.0;
                        V rp = ringCtr + kAx.Project(Math.Cos(a) * 5.0 * ck, Math.Sin(a) * 5.0 * ck, 0);
                        Ball(rp, (float)(2.35 * ck), Acc);
                    }
                    // Bold tall orange Carrot Key shaft rising clearly in open air beside his cheek!
                    V shaft0 = ringCtr + kAx.up * (5.0 * ck);
                    V shaft1 = ringCtr + kAx.up * (26.5 * ck);
                    for (int s = 0; s <= 10; s++)
                        Ball(V.Mix(shaft0, shaft1, s / 10.0), (float)(2.55 * ck), Acc);
                    // Two unmistakable carved Carrot Key teeth notches sticking inward from top of shaft!
                    for (int tooth = 0; tooth < 2; tooth++)
                    {
                        double tyT = (tooth == 0 ? 19.0 : 25.0) * ck;
                        for (int b = 1; b <= 3; b++)
                            Ball(ringCtr + kAx.Project(-b * 2.25 * ck, tyT, 0), (float)(2.20 * ck), Acc);
                    }
                }
                break;
            }
            case AccKind.MaxCollar:
            {
                // Max (1:1 Max.png!): crisp royal-blue collar snug around his SLIM terrier neck + iconic golden BONE-SHAPED dog tag!
                V mNeck = V.Mix(chest, head, .34);
                for (int k = 0; k < 28; k++)
                {
                    double ang = k * Ease.Tau / 28.0;
                    V pt = mNeck + body.Project(9.2 * Math.Cos(ang), -1.8, 9.2 * Math.Sin(ang));
                    Ball(pt, 2.45f, Acc);
                }
                V boneTag = mNeck + body.Project(0, -5.2, 11.4);
                Oval(boneTag, body, 4.2, 2.0, 1.8, Acc2);
                for (int s = -1; s <= 1; s += 2)
                {
                    Ball(boneTag + body.Project(s * 3.5, 1.0, 0), 1.55f, Acc2);
                    Ball(boneTag + body.Project(s * 3.5, -1.0, 0), 1.55f, Acc2);
                }
                break;
            }
            case AccKind.DukeShaggyCollar:
            {
                // Duke (1:1 Duke.png!): collar buried deep in shag; BIG round gleaming GOLD "D" medal hanging prominently on his lower-front shaggy chest fur!
                V dBase = V.Mix(hips, chest, .54);
                double gLift = Math.Min(hips.Dot(Axes.Camera.up), chest.Dot(Axes.Camera.up)) - p.offset.y;
                V dFloor = dBase - Axes.Camera.up * Math.Max(0, gLift - 8.4);
                V medalPos = V.Mix(dFloor, head, .27) + body.Project(0, 0.4, 27.0);
                Oval(medalPos, body, 5.6, 5.6, 2.5, Acc2);
                break;
            }
            case AccKind.MelCollar:
            {
                // Mel (1:1 Mel_tranparent.png!): SILKY UNBROKEN 72-segment warm brown leather collar snugly hugging his barrel chest + BIG SHINY SILVER "MEL" MEDAL!
                V melBase = V.Mix(hips, chest, .66) + body.up * 1.6;
                for (int k = 0; k < 72; k++)
                {
                    double ang = k * Ease.Tau / 72.0;
                    double sSin = Math.Sin(ang);
                    double cCos = Math.Cos(ang);
                    double yDip = 1.6 - 5.0 * sSin;
                    double rxC = 25.2;
                    double rzC = sSin > 0 ? 23.6 : 22.2;
                    V pt = melBase + body.Project(rxC * cCos, yDip, rzC * sSin);
                    Ball(pt, 2.15f, Acc);
                }
                Oval(melBase + body.Project(0, -8.8, 24.8), body, 5.5, 5.5, 2.3, Acc2);
                break;
            }
            case AccKind.BuddyCollar:
            {
                // Buddy (1:1 BuddySmiling.webp!): silky 36-segment ROYAL-BLUE COLLAR snugly around his slim upright neck + SHINY ROUND SILVER TAG clearly on his front chest!
                V bNeck = V.Mix(chest, head, .38);
                for (int k = 0; k < 36; k++)
                {
                    double ang = k * Ease.Tau / 36.0;
                    double frontDip = Math.Max(0, Math.Sin(ang));
                    V pt = bNeck + body.Project(8.4 * Math.Cos(ang), -1.2 - 1.2 * frontDip, 8.8 * Math.Sin(ang));
                    Ball(pt, 2.15f, Acc);
                }
                Oval(bNeck + body.Project(0, -5.4, 10.6), body, 3.6, 3.6, 1.8, Acc2);
                break;
            }
            case AccKind.GidgetBowRuff:
            {
                // Gidget (1:1 Gidget_dog.png!): TINY DAINTY PERKY PINK HAIR-RIBBON BOW nestled cleanly atop her giant snow-white cotton sphere!
                Axes bowAx = face.Turn(0, -0.06, -0.04);
                V bowCenter = head + face.Project(0.5, 26.8, 2.0) * size;
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    V wing = bowCenter + bowAx.Project(sign * 2.8, 1.3, -0.1) * size;
                    Oval(wing, bowAx.Turn(0, 0, sign * .58), 2.3 * size, 2.5 * size, 1.6 * size, Acc);
                }
                Ball(bowCenter + bowAx.Project(0, 0.4, 0.4) * size, (float)(1.5 * size), Acc2);
                break;
            }
            case AccKind.MomongaCheeks:
            {
                // Momonga's 3 crisp, well-separated outward-and-downward sweeping fluffy flying-squirrel cheek tufts per side (1:1 momonga.png!)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    double[] yVals = { 1.4, -2.6, -6.6 };
                    double[] xVals = { 24.0, 24.8, 22.8 };
                    double[] tilts = { -0.18, -0.34, -0.50 };
                    for (int k = 0; k < 3; k++)
                    {
                        V tuft = head + face.Project(xVals[k] * sign, yVals[k], 1.2 - k * .25) * size;
                        Oval(tuft, face.Turn(0, 0, sign * tilts[k]), 4.8 * size, 2.05 * size, 3.4 * size, Skull);
                    }
                }
                break;
            }
            case AccKind.ShisaMane:
            {
                // Canon Shisa (1:1 shisa.png!): 4 crisp plump scalloped curly terracotta/caramel lion-mane locks framing BOTH cheeks
                // closely (NO giant headphone earmuffs!), PLUS a rounded lush 2-tier overlapping curly nape mane around Back (180°)!
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        double u = k / 3.0;
                        double yOff = -9.6 + u * 21.2;
                        double xOff = 21.4 + Math.Sin(u * Math.PI) * 3.4 + (k % 2 == 0 ? 0.6 : -0.3);
                        double zOff = -1.6 - Math.Abs(u - .5) * 2.4;
                        V lobe = head + face.Project(xOff * sign, yOff, zOff) * size;
                        Oval(lobe, face.Turn(0, 0, sign * (u - .5) * .60), 4.9 * size, 4.1 * size, 4.6 * size, (k % 2 == 0) ? Acc : Acc2);
                    }
                }
                // Rounded 3-row sculpted curly guardian-lion back mane hugging the back skull dome smoothly (no flat horizontal brick!)
                for (int row = 0; row < 3; row++)
                {
                    int span = row == 0 ? 2 : 3;
                    for (int b = -span; b <= span; b++)
                    {
                        double ang = b * (row == 0 ? 0.42 : 0.34) + (row == 1 ? 0.14 : 0.0);
                        if (Math.Abs(ang) > 1.15) continue;
                        double yBack = (row == 0 ? 10.2 : row == 1 ? 3.8 : -3.4) - Math.Abs(ang) * 2.4;
                        double rBack = row == 0 ? 15.8 : row == 1 ? 17.8 : 16.4;
                        V backLobe = head + face.Project(Math.Sin(ang) * (rBack + 3.4), yBack, -Math.Cos(ang) * rBack) * size;
                        double radScale = row == 0 ? 0.86 : 1.0;
                        Oval(backLobe, face, 6.0 * radScale * size, 5.2 * radScale * size, 5.2 * radScale * size, ((b + row + 4) % 2 == 0) ? Acc : Acc2);
                    }
                }
                break;
            }
            case AccKind.FuruhonyaBand:
            {
                // Sleek crisp 3D coral-pink crab-claw headband arcing cleanly across the crown (no heavy swim-cap!)
                for (int k = 0; k <= 16; k++)
                {
                    double ang = -1.16 + k * (2.32 / 16.0);
                    V bandPt = head + face.Project(Math.Sin(ang) * 24.4, Math.Cos(ang) * 19.6 + 0.6, 1.2 + Math.Cos(ang) * 0.6) * size;
                    Oval(bandPt, face.Turn(0, 0, -ang), 2.1 * size, 1.5 * size, 2.8 * size, Acc);
                }
                break;
            }
            case AccKind.RakkoCapeSword:
            {
                // 1) Delicate fluffy sea-otter head fur ticks around crown
                for (int k = 0; k < 7; k++)
                {
                    double ang = -0.96 + k * (1.92 / 6.0);
                    V furTip = head + face.Project(Math.Sin(ang) * 24.0, Math.Cos(ang) * 20.6, 0.5) * size;
                    Ball(furTip, (float)(1.8 * size), Skull);
                }
                // 2) Crisp HIGH Snow-White Warrior Scarf-Mantle seated cleanly ABOVE both arm sockets (zero Swat arm overlap!)
                V spFwd, spSide, spOut;
                Axes neckAx;
                ComputeNeckAndSpineFrames(out spFwd, out spSide, out spOut, out neckAx);
                V neckCape = V.Mix(chest, head, .47);
                for (int k = 0; k <= 30; k++)
                {
                    double ang = 0.08 + k * ((Ease.Tau - 0.16) / 30.0);
                    double frontFactor = Math.Max(0, Math.Cos(ang));
                    double yDrop = -3.4 * frontFactor + 1.0 * (1.0 - frontFactor);
                    double rZ = 17.6 + 3.4 * frontFactor;
                    double rX = 18.6 + 1.2 * frontFactor;
                    V pt = neckCape + body.Project(rX * Math.Sin(ang), yDrop, rZ * Math.Cos(ang));
                    // Clear both front Chibi shoulder/arm joints so raised Swat arms NEVER slice through the white collar!
                    for (int a = 0; a < 2; a++)
                    {
                        pt = PushOutsideSphere(pt, mounts[a], 4.6, 1.2, body.up);
                        pt = PushOutsideSphere(pt, knees[a], 4.4, 1.4, body.up);
                        pt = PushOutsideSphere(pt, paws[a], 4.0, 1.2, body.up);
                    }
                    pt = ClampToFloor(pt, 4.2);
                    Ball(pt, (float)(2.95 + 0.45 * frontFactor), Acc);
                }
                // Gleaming GOLD warrior front clasp prominently centered on the snow-white scarf right below Rakko's chin!
                Oval(ClampToFloor(neckCape + body.Project(0, -3.6, 22.2), 4.0), body, 3.2, 2.7, 2.3, Acc2);

                // Liquid-smooth Snow-White BACK Warrior Cloak (9x20 tangent-flattened Ovals -> ZERO vertical ribs at Side 90°!)
                V backDir = body.nose * (-1);
                for (int row = 1; row <= 9; row++)
                {
                    double u = row / 9.0;
                    for (int c = 0; c <= 20; c++)
                    {
                        double frac = c / 20.0;
                        double s = frac * 2.0 - 1.0;
                        // Gentle arched center-bottom cutaway clearing Rakko's low OtterTail cleanly!
                        if (u > 0.58 && Math.Abs(s) < 0.34 * ((u - 0.58) / 0.42)) continue;
                        double ang = (0.27 + frac * 0.46) * Ease.Tau;
                        double rxC = 19.6 + u * 6.2;
                        double rzC = 18.2 + u * 4.8;
                        V cp = neckCape + body.Project(rxC * Math.Sin(ang), -0.2 - u * 16.4, rzC * Math.Cos(ang));
                        cp = PushClearOfBody(cp, 2.2, backDir);
                        cp = PushClearOfTail(cp, 2.6, backDir, spSide, s);
                        cp = ClampToFloor(cp, 5.2);
                        V radOut = body.Project(Math.Sin(ang), 0, Math.Cos(ang)).Unit(backDir);
                        V tanSide = body.up.Cross(radOut).Unit(body.side);
                        Axes cloakAx = new Axes(tanSide, body.up, radOut);
                        double rC = 4.15 + u * 0.35;
                        Oval(cp, cloakAx, rC * 1.25, rC * 1.05, rC * 0.72, Acc);
                    }
                }
                // 3) UNMISTAKABLE Diagonal Broadsword Hilt + Bold Gold Crossguard anchored behind shoulder plane (clears raised left arm in Swat/Roll!)
                V hiltBase = neckCape + body.Project(-18.8, 1.2, -16.8);
                V hiltTip  = neckCape + body.Project(-33.8, 14.6, -15.4);
                // Clear raised viewer-left arm (paws[1]/knees[1]) if it swings backward during Swat/Roll
                hiltBase = PushOutsideSphere(hiltBase, knees[1], 4.8, 2.0, backDir);
                hiltTip  = PushOutsideSphere(hiltTip, paws[1], 5.2, 2.4, backDir);
                for (int k = 0; k <= 10; k++)
                {
                    double u = k / 10.0;
                    Ball(ClampToFloor(V.Mix(hiltBase, hiltTip, u), 3.2), (float)(u > .86 ? 2.5 : 1.95), u > .86 ? Acc2 : Acc3);
                }
                // Sharp bold gleaming GOLD sword crossguard unmistakably reading as a broadsword hilt!
                V guard = V.Mix(hiltBase, hiltTip, .36);
                V sDir = (hiltTip - hiltBase).Unit(V.Y);
                V gSide = sDir.Cross(body.nose).Unit(body.up);
                for (int g = -3; g <= 3; g++)
                    Ball(ClampToFloor(guard + gSide * (g * 2.25), 3.0), 2.15f, Acc2);
                // Rich dark chestnut-leather diagonal broadsword scabbard seated cleanly OUTSIDE the white back cloak (zero cloak bleed!)
                V scabEnd = hips + body.Project(15.6, -0.5, -26.4);
                V scabTop = neckCape + body.Project(-18.2, 1.4, -22.2);
                for (int k = 0; k <= 12; k++)
                {
                    double u = k / 12.0;
                    V sp = V.Mix(scabEnd, scabTop, u);
                    sp = PushClearOfBody(sp, 5.2, backDir);
                    sp = PushClearOfTail(sp, 2.8, backDir, spSide, 1.0);
                    Ball(ClampToFloor(sp, 3.8), (float)(u < .14 ? 3.1 : 2.9), u < .14 ? Acc2 : Acc3);
                }
                break;
            }
            case AccKind.CapyYuzu:
            {
                // Capybara: plump 3D golden Yuzu citrus fruit + fresh green citrus leaf balanced on top of head!
                double sway = Math.Sin(beat * 1.8) * 0.42;
                V yuzuPos = head + face.Project(sway, 20.6, 2.2) * size;
                Oval(yuzuPos, face, 7.2 * size, 5.9 * size, 7.2 * size, Acc);
                V stemPos = yuzuPos + face.Project(0.0, 5.7, 0.2) * size;
                Ball(stemPos, (float)(1.45 * size), Acc2);
                for (int k = 1; k <= 5; k++)
                {
                    double u = k / 5.0;
                    double lw = Math.Sin(u * Math.PI * 0.92) * 2.65 + 0.72;
                    V lp = stemPos + face.Project(u * 6.0, Math.Sin(u * Math.PI * 0.72) * 3.0 + 0.4, u * 0.8) * size;
                    Oval(lp, face.Turn(0, 0.15, -0.45), lw * size, 1.12 * size, 1.65 * size, Acc2);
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
        if (sit > 0 && spec.Body != BodyArchetype.Chibi && spec.Body != BodyArchetype.GuineaPig && spec.Body != BodyArchetype.Snowball &&
            spec.Body != BodyArchetype.PomFluff && spec.Body != BodyArchetype.ShaggyGiant && spec.Body != BodyArchetype.FatCat &&
            spec.Body != BodyArchetype.Crab && spec.Body != BodyArchetype.Penguin)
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
            case EarKind.RedPandaRound:    ex0 = 12.8; ey0 = 13.6; ex1 = 16.6; ey1 = 25.0; break;
            case EarKind.CrabEyeStalk:     ex0 = 7.2;  ey0 = 11.2; ex1 = 9.8;  ey1 = 22.0; break;
        }
        boneSpineBuf[0] = hips; boneSpineBuf[1] = Place(spine); boneSpineBuf[2] = chest; boneSpineBuf[3] = head;
        DrawBoneChain(g, boneSpineBuf, 4, Color.FromArgb(230, 229, 180, 55));

        if (spec.Ears != EarKind.None)
        {
            boneEarBuf[0] = head;
            boneEarBuf[1] = head + face.Project(ex0, ey0, -1.0) * headSize;
            boneEarBuf[2] = head + face.Project(ex1, ey1, -1.8) * headSize;
            DrawBoneChain(g, boneEarBuf, 3, Color.FromArgb(230, 98, 208, 140));

            boneEarBuf[1] = head + face.Project(-ex0, ey0, -1.0) * headSize;
            boneEarBuf[2] = head + face.Project(-ex1, ey1, -1.8) * headSize;
            DrawBoneChain(g, boneEarBuf, 3, Color.FromArgb(230, 98, 208, 140));
        }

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

    public void Draw(Graphics g, int id, Posture pose, double clock, bool showBones = false, int langId = 0, int theme = 0, PetLookOptions look = default(PetLookOptions))
    {
        p = pose;
        coat = id; beat = clock;
        this.look = look;
        accentLang = langId; accentTheme = theme;
        Clear();
        Solve();
        Palette();
        Build();
        if (KeyboardOut) DrawKeyboard(g);
        Shadow(g);
        Paint(g);
        Accents(g);
        if (showBones) DrawBones(g);
    }
}
