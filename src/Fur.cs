using System;

internal sealed partial class Cat
{
    static int RGB(int c) { return c | unchecked((int)0xff000000); }
    static int Blend(int a, int b, double f)
    {
        int w = f <= 0 ? 0 : f >= 1 ? 255 : (int)(255 * f + .5);
        int iw = 255 - w;
        int r = ((a >> 16 & 255) * iw + (b >> 16 & 255) * w + 127) / 255;
        int g = ((a >> 8 & 255) * iw + (b >> 8 & 255) * w + 127) / 255;
        int v = ((a & 255) * iw + (b & 255) * w + 127) / 255;
        return unchecked((int)0xff000000) | (r << 16) | (g << 8) | v;
    }

    const int Siamese = Characters.PawSiamese;
    int fur, stripe, seam, iris, lid, border, pupil, muzzle, peach, apricot, shadeLo, shadeHi, accCol, accCol2, accCol3;
    V leftEye, rightEye, brow, bodyFwd, bodyAcr;
    double eyeSize, invLen, invHead, velvetHiK, velvetLoK;
    double eyeOpen, invEyeOpen, eyeRSq, invEyeR, pupilRSq, uNarrowSq, glintSq, glint2Sq;
    double yarnCa, yarnSa, invYarnR;
    readonly int[] tailBase = new int[Segments + 1];
    readonly double[] legSole = new double[4];

    void Palette()
    {
        spec = Characters.Get(coat);
        fur = RGB(spec.Fur);
        stripe = RGB(spec.Mark);
        iris = RGB(spec.Iris);
        seam = RGB(spec.Seam);
        border = RGB(spec.Border);
        pupil = RGB(spec.Pupil);
        shadeLo = RGB(spec.ShadeLo);
        shadeHi = RGB(spec.ShadeHi);
        accCol = RGB(spec.AccColor != 0 ? spec.AccColor : spec.Mark);
        accCol2 = RGB(spec.AccColor2 != 0 ? spec.AccColor2 : 0xfbbf24);
        accCol3 = RGB(coat == Characters.Rakko ? 0x4b5563 : (spec.AccColor2 != 0 ? spec.AccColor2 : spec.Mark));

        muzzle = RGB(coat == Characters.PawSilver ? 0xf3f4f5
                   : coat == Characters.Khoai ? 0xd8cfe8
                   : coat == Characters.Com ? 0xebe1ce
                   : coat == Characters.Dau ? 0xf8f5ef
                   : coat == Characters.Que ? 0xeee7dc
                   : 0xffda9e);
        apricot = RGB(coat == Characters.MochiCat ? 0xee9c46 : 0xf48c45);
        peach = RGB(0xff918b);

        bool darkCoat = coat == Characters.PawBlack || coat == Characters.Muc || coat == Characters.SantaPaws || coat == Characters.TuxedoCat;
        bool pureWhite = coat == Characters.PawWhite || coat == Characters.Chiikawa || coat == Characters.Hachiware || coat == Characters.Momonga || coat == Characters.Snowball;
        lid = darkCoat ? iris : coat == Siamese ? RGB(0xa5dbfd) : spec.Face == FaceKind.Chiikawa ? RGB(spec.Pupil) : RGB(0x36222b);
        velvetHiK = darkCoat ? .46 : pureWhite ? 0 : .20;
        velvetLoK = darkCoat ? .18 : pureWhite ? .24 : .24;

        bool isChiikawa = spec.Face == FaceKind.Chiikawa;
        bool isSnowball = spec.Face == FaceKind.Snowball;
        if (isChiikawa)
        {
            // Authentic per-character eye scale matching uploaded_media_1798291904827.jpg:
            // Momonga = biggest pleading eyes; Chiikawa/Hachiware/Shisa/Furuhonya = cute balanced eyes;
            // Usagi, Kurimanju & Rakko = smaller crisp eyes!
            double baseEye = coat == Characters.Momonga ? 4.65
                           : (coat == Characters.Usagi || coat == Characters.Kurimanju || coat == Characters.Rakko) ? 3.55
                           : 3.95;
            eyeSize = baseEye + .16 * p.spark;
        }
        else if (isSnowball)
        {
            eyeSize = 6.15 + .22 * p.spark;
        }
        else
        {
            eyeSize = 5.32 + .25 * p.spark;
        }
        eyeRSq = eyeSize * eyeSize;
        invEyeR = 1.0 / eyeSize;
        eyeOpen = Ease.Bound(p.open * (1 - .65 * p.happy), .14, 1.1);
        invEyeOpen = 1.0 / eyeOpen;
        double pVal = Ease.Bound(p.pupil, -.6, 1.0);
        double pr = eyeSize - 1.54 + .64 * pVal;
        pupilRSq = pr * pr;
        double narrow = 1 + .22 * Math.Max(0, -pVal);
        uNarrowSq = narrow * narrow;
        glintSq = (1.46 + .24 * Math.Max(0, pVal)) * eyeOpen;
        glint2Sq = .38 * eyeOpen;

        double turn = p.gazeX * .12;
        double eyeY = (isChiikawa ? 0.55 : isSnowball ? 2.8 : 1.94) + Ease.Bound(p.gazeY, -1, 1) * 1.43;
        double headRx, headRy, headRz;
        HeadDims(out headRx, out headRy, out headRz);
        double eyeSpread = isChiikawa ? (coat == Characters.Usagi ? .35 : .385) : isSnowball ? .355 : .485;
        double h = Math.Sqrt(Math.Max(.1, 1 - eyeY * eyeY / (headRy * headRy)));
        leftEye = new V(headRx * h * Math.Sin(eyeSpread + turn), eyeY, headRz * h * Math.Cos(eyeSpread + turn));
        rightEye = new V(headRx * h * Math.Sin(turn - eyeSpread), eyeY, headRz * h * Math.Cos(turn - eyeSpread));

        brow = body.Transform(back);
        bodyFwd = body.Transform(forward);
        bodyAcr = body.Transform(across);
        invLen = 1.0 / length;
        invHead = 1.0 / headSize;
        double yang = beat * 2.6;
        yarnCa = Math.Cos(yang); yarnSa = Math.Sin(yang);
        invYarnR = 1.0 / Math.Max(1, yarnRadius);

        for (int j = 0; j <= Segments; j++)
        {
            double f = (double)j / Segments;
            if (coat == Characters.PawBlack || coat == Characters.PawWhite || coat == Characters.Muc || coat == Characters.SantaPaws ||
                coat == Characters.Chiikawa || coat == Characters.Usagi || coat == Characters.Kurimanju ||
                coat == Characters.Furuhonya || coat == Characters.Snowball)
            {
                tailBase[j] = fur;
            }
            else if (coat == Characters.Hachiware)
            {
                // Official Hachiware: white tail with blue-slate tip!
                tailBase[j] = f > .62 ? stripe : fur;
            }
            else if (coat == Characters.TuxedoCat)
            {
                tailBase[j] = f > .74 ? stripe : fur;
            }
            else if (coat == Characters.Momonga)
            {
                tailBase[j] = Blend(RGB(0xa6dcf8), RGB(0xc2eafd), Ease.Ramp(f, .12, .85));
            }
            else if (coat == Characters.Shisa)
            {
                tailBase[j] = stripe;
            }
            else if (coat == Characters.Rakko)
            {
                tailBase[j] = f > .52 ? stripe : fur;
            }
            else if (coat == Characters.Que)
            {
                // Official orig_que.png: rich cinnamon brush tail with bold cream-white tip!
                tailBase[j] = f > .62 ? muzzle : fur;
            }
            else if (coat == Characters.Com || coat == Characters.Khoai)
            {
                tailBase[j] = muzzle;
            }
            else if (coat == Characters.Dau)
            {
                tailBase[j] = f > .55 ? stripe : fur;
            }
            else if (coat == Siamese)
            {
                tailBase[j] = Blend(RGB(0x916650), stripe, Ease.Ramp(f, 0, .56));
            }
            else if (coat == Characters.MochiCat)
            {
                // orig_mochi-cat.png: cream tail with warm honey-orange tip & small cocoa spot!
                int tc = f > .62 ? apricot : fur;
                if (f > .38 && f < .50) tc = stripe;
                tailBase[j] = tc;
            }
            else if (coat == Characters.PawCalico)
            {
                int tc = Blend(fur, apricot, Ease.Ramp(f, .14, .36));
                tailBase[j] = Blend(tc, stripe, Ease.Ramp(f, .54, .78));
            }
            else
            {
                tailBase[j] = f > .855 || Ease.Fraction(f * 4.6 + .11) < .33 ? stripe : fur;
            }
        }
        for (int leg = 0; leg < 4; leg++) legSole[leg] = -pawAxes[leg].up.z;
    }

    int Velvet(int color, double shade)
    {
        if (shade > 0) return velvetHiK == 0 ? color : Blend(color, shadeHi, shade * velvetHiK);
        return Blend(color, shadeLo, -shade * velvetLoK);
    }

    int CalicoBody(double rx, double ry, double rz)
    {
        double u = (rx * bodyFwd.x + ry * bodyFwd.y + rz * bodyFwd.z) * invLen;
        double high = rx * brow.x + ry * brow.y + rz * brow.z;
        double side = rx * bodyAcr.x + ry * bodyAcr.y + rz * bodyAcr.z;
        double wave = .05 * Math.Sin(side * .22) + .04 * Math.Cos(high * .25);
        double backClip = Ease.Ramp(high, -5.5, 4.5);
        double du1 = u - .66 + wave, dh1 = high - 7.5, ds1 = side - 5.5;
        double g1 = du1 * du1 * (1 / .18) + dh1 * dh1 * (1 / 210.0) + ds1 * ds1 * (1 / 260.0);
        double ginger = backClip * Ease.Ramp(g1, 1.42, .54);
        double du2 = u - .10, dh2 = high - 2.5, ds2 = side - 9.0;
        double g2 = du2 * du2 * (1 / .09) + dh2 * dh2 * (1 / 115.0) + ds2 * ds2 * (1 / 135.0);
        double g2v = Ease.Ramp(high, -6.0, 2.5) * Ease.Ramp(g2, 1.30, .48);
        if (g2v > ginger) ginger = g2v;
        double du3 = u - .18 - wave, dh3 = high - 8.0, ds3 = side + 5.0;
        double c1 = du3 * du3 * (1 / .19) + dh3 * dh3 * (1 / 215.0) + ds3 * ds3 * (1 / 260.0);
        double charcoal = backClip * Ease.Ramp(c1, 1.42, .54);
        int col = ginger > 0 ? Blend(fur, apricot, ginger) : fur;
        return charcoal > 0 ? Blend(col, stripe, charcoal) : col;
    }

    int MochiBody(double rx, double ry, double rz)
    {
        // orig_mochi-cat.png: soft cream-mochi body with warm honey-orange patch + cute small cocoa spot on flank!
        double u = (rx * bodyFwd.x + ry * bodyFwd.y + rz * bodyFwd.z) * invLen;
        double high = rx * brow.x + ry * brow.y + rz * brow.z;
        double side = rx * bodyAcr.x + ry * bodyAcr.y + rz * bodyAcr.z;
        double d1 = (u - .32) * (u - .32) * 5.2 + (high - 5.0) * (high - 5.0) / 145.0 + (side - 8.0) * (side - 8.0) / 150.0;
        double d2 = (u - .16) * (u - .16) * 8.5 + (high - 4.0) * (high - 4.0) / 80.0 + (side - 10.0) * (side - 10.0) / 90.0;
        int col = d1 < 1.15 ? Blend(fur, apricot, Ease.Ramp(d1, 1.15, .55)) : fur;
        if (d2 < 1.0) col = Blend(col, stripe, Ease.Ramp(d2, 1.0, .45));
        return col;
    }

    int TrunkCoat(double qx, double qy, double qz)
    {
        if (coat == Characters.PawBlack || coat == Characters.PawWhite || coat == Characters.SantaPaws ||
            (coat >= Characters.Chiikawa && coat <= Characters.Furuhonya) || coat == Characters.Snowball)
            return fur;

        double rx = qx - hips.x, ry = qy - hips.y, rz = qz - hips.z;
        if (coat == Characters.PawCalico) return CalicoBody(rx, ry, rz);
        if (coat == Characters.MochiCat) return MochiBody(rx, ry, rz);

        double u = (rx * bodyFwd.x + ry * bodyFwd.y + rz * bodyFwd.z) * invLen;
        double high = rx * brow.x + ry * brow.y + rz * brow.z;
        double side = rx * bodyAcr.x + ry * bodyAcr.y + rz * bodyAcr.z;

        if (coat == Characters.Muc)
        {
            // EXACT orig_muc.png: snow-white crescent moon emblem right on the front chest!
            if (u > .62 && Math.Abs(side) < 7.5 && high > -7.5 && high < 5.5)
            {
                double mx = side, my = high + 1.2;
                double outer = mx * mx + my * my;
                double cut = (mx - 2.2) * (mx - 2.2) + (my - 1.6) * (my - 1.6);
                if (outer < 24.0 && cut > 16.5) return RGB(0xffffff);
            }
            return fur;
        }
        if (coat == Characters.TuxedoCat)
        {
            if (high < -4.2 || (u > .68 && high < 2.2)) return stripe;
            return fur;
        }
        if (coat == Characters.Que)
        {
            // EXACT orig_que.png: crisp cream-white chest bib & belly
            if (high < -4.5 || (u > .65 && Math.Abs(side) < 9.5 && high < 4.5)) return muzzle;
            return fur;
        }
        if (coat == Characters.Com || coat == Characters.Khoai)
        {
            // EXACT orig_com.png & orig_khoai.png: pale belly & front chest patch with tiny cute edge dashes!
            if (high < -6.2 || (u > .64 && Math.Abs(side) < 8.6 && high < 3.5))
            {
                if (u > .64 && Math.Abs(side) > 5.4 && Math.Abs(side) < 8.4 && (Math.Abs(high + 1.5) < 0.8 || Math.Abs(high + 4.0) < 0.8))
                    return fur;
                return muzzle;
            }
            return fur;
        }
        if (coat == Characters.Dau)
        {
            // EXACT orig_dau.png: chocolate-brown spots on shoulder & rump
            double ds1 = (u - .32) * (u - .32) * 7.5 + (side - 8.5) * (side - 8.5) / 115.0;
            double ds2 = (u - .72) * (u - .72) * 14.0 + (side - 7.5) * (side - 7.5) / 55.0;
            if (high > -1.0 && (ds1 < 1.0 || ds2 < 1.0)) return stripe;
            return fur;
        }
        if (coat == Siamese)
        {
            double saddle = Ease.Ramp(high, -6, 16) * Ease.Ramp(u, 1.2, -.3);
            return saddle > 0 ? Blend(fur, RGB(0xc99f77), saddle * .68) : fur;
        }
        if (u > 1.08) return fur;
        if (coat == Characters.PawSilver && u < .47)
        {
            if (Math.Abs(side) > 8)
            {
                double whorl = (u - .03) * length;
                double r = whorl * whorl + (high - 1) * (high - 1);
                if (r < 143) return r < 19 || (r > 58 && r < 126) ? stripe : fur;
            }
        }
        if (coat == Characters.PawOrange)
        {
            if (u <= -.17 || u >= .94 || high <= -1.5) return fur;
            double s = (u + .16) * 4.25 + .06 * Math.Sin(high * .36 + u * 5);
            double t = Ease.Limit((high + 1.5) * (1 / 15.0));
            return Math.Abs(s - Math.Round(s)) < .18 * Math.Sqrt(t) ? stripe : fur;
        }
        if (high <= -5) return fur;
        double mark = u * (coat == Characters.PawSilver ? 3 : 4) + .09 * Math.Sin(high * .25);
        return Math.Abs(mark - Math.Round(mark)) < .038 + .16 * Ease.Limit((high + 5) * (1 / 16.0)) ? stripe : fur;
    }

    int YarnPigment(double qx, double qy, double qz, double shade)
    {
        double rx0 = (qx - yarnPos.x) * invYarnR, ry0 = (qy - yarnPos.y) * invYarnR, rz0 = (qz - yarnPos.z) * invYarnR;
        double lx = rx0 * body.side.x + ry0 * body.side.y + rz0 * body.side.z;
        double ly = rx0 * body.up.x + ry0 * body.up.y + rz0 * body.up.z;
        double lz = rx0 * body.nose.x + ry0 * body.nose.y + rz0 * body.nose.z;
        double ry = ly * yarnCa - lz * yarnSa, rz = ly * yarnSa + lz * yarnCa;
        double g1 = Math.Abs(Math.Sin((lx * .86 + ry * .50) * 13.5));
        double g2 = Math.Abs(Math.Sin((ry * .82 - rz * .57) * 12.0 + .7));
        double g3 = Math.Abs(Math.Sin((rz * .78 + lx * .62) * 11.5 + 1.4));
        double groove = g1 < g2 ? (g1 < g3 ? g1 : g3) : (g2 < g3 ? g2 : g3);
        int pink = RGB(0xff69b4), deep = RGB(0xbe2d59), hi = RGB(0xffd6e6);
        int col = Blend(deep, pink, Ease.Ramp(groove, .10, .38));
        if (shade > 0) col = Blend(col, hi, shade * .52);
        else col = Blend(col, deep, -shade * .38);
        return col;
    }

    int Pigment(double qx, double qy, double qz, int id, double shade)
    {
        if (id == Trunk) return Velvet(TrunkCoat(qx, qy, qz), shade);
        if (id >= Tail)
        {
            int ti = id - Tail;
            int col = Velvet(tailBase[ti], shade);
            // Momonga's signature fluffy fur-edge notch ticks along the huge sky-blue squirrel tail!
            if (coat == Characters.Momonga && ti >= 3 && ti <= Segments - 1 && (ti % 2 == 0))
            {
                V tp = tail[ti];
                double dsq = (qx - tp.x) * (qx - tp.x) + (qy - tp.y) * (qy - tp.y);
                double u = (double)ti / Segments;
                double rad = 5.8 + 8.8 * Math.Sin(Math.Pow(u, .64) * Math.PI * .94);
                if (dsq > (rad - 2.6) * (rad - 2.6))
                    return Blend(col, pupil, .66);
            }
            return col;
        }
        if (id == Acc)
        {
            // Rakko's white warrior scarf-cape: ONLY 2 delicate horizontal cloth fold creases (NO zebra stripes!)
            if (coat == Characters.Rakko)
            {
                double ly = (qy - hips.y) * body.up.y + (qx - hips.x) * body.up.x + (qz - hips.z) * body.up.z;
                if (Math.Abs(ly - 2.2) < .52 || Math.Abs(ly - 6.8) < .52)
                    return Blend(Velvet(accCol, shade), seam, .52);
            }
            return Velvet(accCol, shade);
        }
        if (id == Acc2) return Velvet(accCol2, shade);
        if (id == Acc3) return Velvet(accCol3, shade);
        if (id == Yarn) return YarnPigment(qx, qy, qz, shade);

        if (id == Skull)
        {
            double dx = qx - head.x, dy = qy - head.y, dz = qz - head.z;
            double tx = (dx * face.side.x + dy * face.side.y + dz * face.side.z) * invHead;
            double ty = (dx * face.up.x + dy * face.up.y + dz * face.up.z) * invHead;
            double tz = (dx * face.nose.x + dy * face.nose.y + dz * face.nose.z) * invHead;
            if (spec.Face == FaceKind.Chiikawa) return MaskChiikawa(tx, ty, tz, shade);
            if (spec.Face == FaceKind.Snowball) return MaskSnowball(tx, ty, tz, shade);
            return MaskFeline(tx, ty, tz, shade);
        }

        if (id == Ear)
        {
            double dx = qx - head.x, dy = qy - head.y, dz = qz - head.z;
            double tx = (dx * face.side.x + dy * face.side.y + dz * face.side.z) * invHead;
            double ty = (dx * face.up.x + dy * face.up.y + dz * face.up.z) * invHead;
            double tz = (dx * face.nose.x + dy * face.nose.y + dz * face.nose.z) * invHead;

            int baseColor = fur;
            if (coat == Characters.PawCalico)
                baseColor = tx < 0 ? stripe : apricot;
            else if (coat == Characters.MochiCat)
                baseColor = tx < 0 ? apricot : fur; // orig_mochi-cat: viewer-left ear orange, viewer-right white!
            else if (coat == Characters.Dau)
                baseColor = tx > 0 ? stripe : fur;  // orig_dau: viewer-right ear chocolate brown, viewer-left cream!
            else if (coat == Siamese)
                baseColor = Blend(fur, stripe, Ease.Ramp(ty, 7, 19));
            else if (coat == Characters.Hachiware || coat == Characters.Rakko || coat == Characters.Furuhonya)
                baseColor = stripe;

            // Inner ear coloration per species!
            if (spec.Ears == EarKind.SnowballEars)
            {
                if (tz > -0.8 && ty > 17 && ty < 45)
                {
                    double u = Ease.Limit((ty - 15.2) / 31.0);
                    double earMidX = 5.8 + u * 8.6 + Math.Pow(Math.Max(0, u - .40) / .60, 2.05) * 11.2;
                    double ax = Math.Abs(tx) - earMidX;
                    if (Math.Abs(ax) < 2.4 * (1.0 - .22 * u))
                        return Velvet(Blend(baseColor, RGB(0xf7a2b4), .84), shade);
                }
            }
            else if (spec.Ears == EarKind.UsagiBunny)
            {
                if (tz > -0.2 && ty > 19 && ty < 41)
                {
                    double ax = Math.Abs(tx) - 5.3;
                    if (Math.Abs(ax) < 1.95)
                        return Velvet(Blend(baseColor, RGB(0xf9a4b8), .84), shade);
                }
            }
            else if (spec.Ears == EarKind.BunnyTall || spec.Ears == EarKind.BunnyCurve)
            {
                if (tz > 0.0 && ty > 17 && ty < 38)
                {
                    double ax = Math.Abs(tx) - 9.0;
                    if (Math.Abs(ax) < 2.2)
                        return Velvet(Blend(baseColor, RGB(0xf0c0ba), .78), shade);
                }
            }
            else if (coat == Characters.Momonga)
            {
                if (tz > 0.3 && ty > 15 && ty < 28)
                    return Velvet(Blend(baseColor, RGB(0xbbe5fc), .80), shade);
            }
            else if (coat == Characters.Shisa)
            {
                // Reference sheet Shisa: cute dark inner ear hollow inside top-corner lion ears!
                if (tz > 0.2 && Math.Abs(Math.Abs(tx) - 15.8) < 2.6 && Math.Abs(ty - 16.4) < 2.1)
                    return Velvet(Blend(baseColor, pupil, .72), shade);
            }
            else if (coat == Characters.Khoai)
            {
                if (tz > 0.5 && Math.Abs(Math.Abs(tx) - 14.4) < 3.4 && Math.Abs(ty - 14.8) < 3.4)
                    return Velvet(muzzle, shade);
            }
            else if (spec.Ears == EarKind.CatPointed || spec.Ears == EarKind.FoxTall)
            {
                if (ty > 16 && ty < 28.5 && tz > 1.7)
                {
                    double ax = Math.Abs(tx) - 12.4;
                    if (Math.Abs(ax) < (28.6 - ty) * .34 && ax * ax + (ty - 20) * (ty - 20) * .23 < 13)
                        return Blend(baseColor, coat == Characters.Que ? RGB(0xd87c68) : peach, coat == Characters.PawBlack || coat == Characters.Muc ? .7 : .66);
                }
            }
            return Velvet(baseColor, shade);
        }

        // Leg / Tip
        int leg = (id - Leg) & 3;
        int lcol = fur;
        V m = mounts[leg], pw = paws[leg];
        double mdx = qx - m.x, mdy = qy - m.y, mdz = qz - m.z;
        double mSq = mdx * mdx + mdy * mdy + mdz * mdz;
        double rootBlend = mSq >= 225 ? 0 : mSq <= 25 ? 1 : Ease.Ramp(Math.Sqrt(mSq), 15.0, 5.0);

        if (coat == Characters.Rakko)
        {
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
            lcol = Blend(fur, stripe, Ease.Ramp(d, 14.5, 7.5));
        }
        else if (coat == Characters.Muc)
        {
            // orig_muc.png: ONE crisp white sock on front-left paw (leg == 0)!
            if (leg == 0)
            {
                double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
                double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
                lcol = Blend(fur, RGB(0xffffff), Ease.Ramp(d, 13.0, 8.5));
            }
        }
        else if (coat == Characters.Com)
        {
            // orig_com.png: crisp cream socks on BOTH front paws!
            if (leg < 2)
            {
                double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
                double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
                lcol = Blend(fur, muzzle, Ease.Ramp(d, 12.5, 8.0));
            }
        }
        else if (coat == Characters.Khoai || coat == Characters.Que)
        {
            // orig_khoai.png & orig_que.png: crisp pale tips on front paws!
            if (leg < 2)
            {
                double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
                double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
                lcol = Blend(fur, muzzle, Ease.Ramp(d, 9.8, 6.2));
            }
        }
        else if (coat == Characters.TuxedoCat)
        {
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
            lcol = Blend(fur, stripe, Ease.Ramp(d, 11.5, 7.5));
        }
        else if (coat == Siamese)
        {
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double along = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
            double w = Ease.Ramp(along, leg < 2 ? 16.5 : 18.8, 7);
            int topFur = rootBlend > 0 ? Blend(fur, TrunkCoat(qx, qy, qz), rootBlend) : fur;
            lcol = Blend(Blend(topFur, RGB(0xa87e64), Ease.Ramp(along, 23, 11)), stripe, w);
        }
        else if (coat == Characters.PawCalico)
        {
            if (rootBlend > 0) lcol = Blend(fur, CalicoBody(qx - hips.x, qy - hips.y, qz - hips.z), rootBlend);
        }
        else if (coat == Characters.MochiCat)
        {
            if (rootBlend > 0) lcol = Blend(fur, MochiBody(qx - hips.x, qy - hips.y, qz - hips.z), rootBlend);
        }
        else if (coat == Characters.PawOrange)
        {
            if (rootBlend > 0) lcol = Blend(fur, TrunkCoat(qx, qy, qz), rootBlend * .85);
            if (leg >= 2)
            {
                double t = (qx - pw.x) * body.up.x + (qy - pw.y) * body.up.y + (qz - pw.z) * body.up.z;
                if (t > 5 && t < 16 && Math.Abs(t - 11) > 2 && Math.Abs(t - 11) < 3.25 && Math.Abs(mdx * body.side.x + mdy * body.side.y + mdz * body.side.z) > 4.5)
                    lcol = stripe;
            }
        }
        else if (coat == Characters.PawSilver || coat == Characters.PawTabby)
        {
            if (rootBlend > 0) lcol = Blend(fur, TrunkCoat(qx, qy, qz), rootBlend * .85);
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double d = pdx * pdx + pdy * pdy + pdz * pdz;
            if (d < 105 && leg < 2) lcol = muzzle;
            else if ((d > 70 && d < 108) || (d > 167 && d < 220)) lcol = stripe;
        }

        if (id >= Tip && spec.Face != FaceKind.Chiikawa)
        {
            double sole = legSole[leg];
            if (sole > .12)
            {
                V pc = pawCenters[leg];
                Axes pa = pawAxes[leg];
                double px = qx - pc.x, py = qy - pc.y, pz = qz - pc.z;
                double ly = (px * pa.up.x + py * pa.up.y + pz * pa.up.z) * (1 / 1.055);
                if (ly < -.9)
                {
                    double lx = (px * pa.side.x + py * pa.side.y + pz * pa.side.z) * (1 / 1.055);
                    double lz = (px * pa.nose.x + py * pa.nose.y + pz * pa.nose.z) * (1 / 1.055);
                    double mainPad = lx * lx * (1 / 5.2) + (lz + .5) * (lz + .5) * (1 / 4.2);
                    double toeC = lx * lx * (1 / 1.45) + (lz - 3.3) * (lz - 3.3) * (1 / 1.65);
                    double toeL = (lx - 2.3) * (lx - 2.3) * (1 / 1.35) + (lz - 2.2) * (lz - 2.2) * (1 / 1.55);
                    double toeR = (lx + 2.3) * (lx + 2.3) * (1 / 1.35) + (lz - 2.2) * (lz - 2.2) * (1 / 1.55);
                    if (mainPad < 1 || toeC < 1 || toeL < 1 || toeR < 1)
                    {
                        int pad = (coat == Characters.PawBlack || coat == Characters.Muc) ? RGB(0x664e5f) : coat == Siamese ? RGB(0x7c4e53) : RGB(0xff9ea7);
                        return Blend(Velvet(lcol, shade), pad, Ease.Ramp(sole, .12, .45));
                    }
                }
            }
        }
        return Velvet(lcol, shade);
    }

    int MarkingsFeline(double tx, double ty, double tz)
    {
        double x = Math.Abs(tx);
        if (coat == Siamese)
        {
            if (tz <= 1) return fur;
            double eye = (x - 7.3) * (x - 7.3) * (1 / 110.0) + (ty + .25) * (ty + .25) * (1 / 84.0);
            double nose = x * x * (1 / 142.0) + (ty + 5) * (ty + 5) * (1 / 114.0);
            double mask = eye < nose ? eye : nose;
            double depth = Ease.Ramp(tz, 1, 10);
            int warm = Blend(fur, RGB(0xb48667), depth * Ease.Ramp(mask, 2.35, .72));
            return Blend(warm, stripe, depth * Ease.Ramp(mask, 1.64, .36));
        }
        if (coat == Characters.PawWhite && tz > 0 && ty > 0)
        {
            double u = x * (1 / 7.6);
            if (u < 1)
            {
                double v = (.75 * tz - .661 * ty) * 1.25;
                if (v >= -1.8 - 5.9 * Math.Sqrt(4 * u * (1 - u)) && v <= 9.2 - 11 * u * Math.Sqrt(u)) return stripe;
            }
        }
        if (coat == Characters.PawCalico)
        {
            double w = 1.4 * Math.Sin(.18 * tz);
            double dxC = tx + 11.5 - w, dyC = ty - 10.2, dzC = tz + 1.5;
            double dChar = dxC * dxC * (1 / 185.0) + dyC * dyC * (1 / 115.0) + dzC * dzC * (1 / 320.0);
            double dxG = tx - 11.8 - w, dyG = ty - 9.6, dzG = tz + .5;
            double dGing = dxG * dxG * (1 / 195.0) + dyG * dyG * (1 / 125.0) + dzG * dzG * (1 / 320.0);
            double kChar = Ease.Ramp(dChar, 1.28, .62) * Ease.Ramp(tx, 1.5, -3.0);
            double kGing = Ease.Ramp(dGing, 1.28, .62) * Ease.Ramp(tx, -1.5, 3.0);
            int col = kGing > 0 ? Blend(fur, apricot, kGing) : fur;
            return kChar > 0 ? Blend(col, stripe, kChar) : col;
        }
        if (coat == Characters.MochiCat)
        {
            // EXACT orig_mochi-cat.png: broad warm honey-orange patch on viewer-right forehead/cheek,
            // smaller orange temple patch on viewer-left, plus two cute cocoa brow dots!
            double dR = (tx - 11.5) * (tx - 11.5) / 195.0 + (ty - 8.2) * (ty - 8.2) / 145.0;
            double dL = (tx + 12.2) * (tx + 12.2) / 105.0 + (ty - 10.8) * (ty - 10.8) / 85.0;
            int col = fur;
            if (dR < 1.15 && tx > 1.0) col = Blend(col, apricot, Ease.Ramp(dR, 1.15, .65));
            if (dL < 1.15 && tx < -2.0) col = Blend(col, apricot, Ease.Ramp(dL, 1.15, .65));
            if (tz > 7.5 && (tx - 5.2) * (tx - 5.2) + (ty - 9.2) * (ty - 9.2) < 4.5) col = stripe;
            return col;
        }
        if (coat == Characters.Dau)
        {
            // EXACT orig_dau.png: big chocolate patch around viewer-left eye + bright snow-white muzzle!
            if (tz > 4.0)
            {
                if (ty < -1.0 && tx * tx / 54.0 + (ty + 5.2) * (ty + 5.2) / 28.0 < 1.0) return muzzle;
                double de = (tx + 9.2) * (tx + 9.2) / 76.0 + (ty - 2.2) * (ty - 2.2) / 68.0;
                if (de < 1.1) return Blend(fur, stripe, Ease.Ramp(de, 1.1, .70));
            }
            return fur;
        }
        if (coat == Characters.Khoai || coat == Characters.Com || coat == Characters.Que)
        {
            // EXACT orig_com / orig_khoai / orig_que: crisp rounded pale muzzle oval!
            if (tz > 5.0 && ty < -0.5 && tx * tx / 86.0 + (ty + 5.8) * (ty + 5.8) / 36.0 < 1.0)
                return muzzle;
            return fur;
        }
        if (coat == Characters.TuxedoCat)
        {
            if (tz > 4.0)
            {
                double bib = tx * tx / 108.0 + (ty + 7.2) * (ty + 7.2) / 56.0;
                bool blaze = Math.Abs(tx) < (1.9 - Math.Max(0, ty) * .12) && ty > -6.0 && ty < 8.5;
                if (bib < 1.0 || blaze) return stripe;
            }
            return fur;
        }
        if ((coat == Characters.PawOrange || coat == Characters.PawSilver || coat == Characters.PawTabby) && tz > 5.6)
        {
            if ((coat == Characters.PawSilver || coat == Characters.PawTabby) && ty < -2.4 && tx * tx * (1 / 72.4) + (ty + 7.2) * (ty + 7.2) * (1 / 16.6) < 1) return muzzle;
            if (ty > 4.8 && (x < .17 * (ty - 4) || Math.Abs(x - 3.68 - .2 * ty) < .17 * (ty - 5.6))) return stripe;
            if (x > 12.8 && x < 20 && Math.Abs(Math.Abs(ty + .18 * (x - 12.8) + 2.4) - 2) < 1.04) return stripe;
        }
        return fur;
    }

    int MaskFeline(double tx, double ty, double tz, double shade)
    {
        int baseColor = Velvet(MarkingsFeline(tx, ty, tz), shade);
        if (tz < 4.5) return baseColor;
        double ax = Math.Abs(tx);
        V eye = tx > 0 ? leftEye : rightEye;
        double u = (tx - eye.x) * 1.035, v = ty - eye.y;
        double rLim = eyeSize + 1.0;
        if (Math.Abs(u) < rLim && Math.Abs(v) < rLim)
        {
            if (p.dizzy > .12)
            {
                double d2 = u * u + v * v;
                if (d2 < eyeRSq)
                {
                    double d = Math.Sqrt(d2);
                    if (Math.Cos(Math.Atan2(v, u) - d * 3.05 + p.phase * Ease.Tau) > .05) return lid;
                }
            }
            else if (p.open < .19 || p.happy > .67)
            {
                if (Math.Abs(u) < eyeSize * .96)
                {
                    double k = p.happy > .5 ? 1 : -1;
                    double arc = (1.15 - 2.1 * u * u / eyeRSq) * k;
                    if (Math.Abs(v - arc) < 1.03) return lid;
                }
            }
            else
            {
                double y = v * invEyeOpen;
                double d = u * u + y * y;
                if (d < eyeRSq)
                {
                    double glow = (u + 1.32) * (u + 1.32) + (v - 1.6) * (v - 1.6);
                    if (glow < glintSq || (u - 1.37) * (u - 1.37) + (v + .98) * (v + .98) < glint2Sq) return RGB(0xfffefc);
                    if (u * u * uNarrowSq + y * y >= pupilRSq) return Blend(iris, RGB(0xfff7d7), Ease.Limit(-v * invEyeR) * .58);
                    return pupil;
                }
            }
        }
        if (p.mouth > .08 && ax < 6 && ty < -2)
        {
            double y = (ty + 6.75) / p.mouth;
            double m = tx * tx * (1 / 19.0) + y * y * (1 / 16.0);
            if (m < 1)
            {
                if (y > 1.55 && Math.Abs(ax - 2.25) < .58 * (y - 1.55)) return RGB(0xfff6e6);
                return y < -.35 + .12 * tx * tx ? peach : RGB(coat == Characters.PawBlack || coat == Characters.Muc ? 0xa32a38 : 0x7c3235);
            }
        }
        if (ty < -.8 && ty > -9 && ax > 7.7)
        {
            double d = (ax - 12.65) * (ax - 12.65) * (1 / 17.0) + (ty + 4.15) * (ty + 4.15) * (1 / 4.5);
            if (d < 1) return Blend(baseColor, RGB(0xff8c92), (.36 + .46 * p.blush) * (1 - d * d));
        }
        if (ax < 3.5 && ty < -1.5 && ty > -6.7)
        {
            bool darkNose = coat == Characters.Dau || coat == Characters.Khoai || coat == Characters.Que;
            bool pinkNose = coat == Characters.PawBlack || coat == Characters.Muc || coat == Characters.SantaPaws || coat == Characters.TuxedoCat || coat == Siamese || coat == Characters.Com || coat == Characters.MochiCat;
            if (ty > -3.95 && ty < -1.96 && ax < (ty + 4.08) * .94 && ax < (darkNose ? 2.2 : 1.65))
                return darkNose ? RGB(0x2d1f1a) : pinkNose ? RGB(0xfca6a1) : RGB(0xae625f);
            if (p.mouth < .13 && Math.Abs(ty + 4.1 + p.smile * .58 - .44 * (ax - 1.5) * (ax - 1.5)) < .48 && ax < 2.94)
                return pinkNose ? RGB(0xf7b6a4) : RGB(0x673f39);
        }
        return baseColor;
    }

    // Illumination-faithful 3D Snowball ("Thỏ đại ca") face:
    // Close-set huge glossy CGI sky-blue eyes with crisp white sclera + delicate lash,
    // tiny pink bunny nose between pillowy cheeks, wide cute smile WITH TWO CRISP WHITE BUCK TEETH,
    // and feisty V-shaped "boss bunny" brows when swatting/pouncing/shouting!
    int MaskSnowball(double tx, double ty, double tz, double shade)
    {
        int baseColor = Velvet(fur, shade);
        if (tz < 5.0) return baseColor;
        double ax = Math.Abs(tx);

        V eye = tx > 0 ? leftEye : rightEye;
        double u = (tx - eye.x) * 1.02, v = ty - eye.y;
        double rLim = eyeSize + 1.4;
        if (Math.Abs(u) < rLim && Math.Abs(v) < rLim)
        {
            if (p.dizzy > .12)
            {
                double d2 = u * u + v * v;
                if (d2 < eyeRSq)
                {
                    double d = Math.Sqrt(d2);
                    if (Math.Cos(Math.Atan2(v, u) - d * 3.05 + p.phase * Ease.Tau) > .05) return RGB(0x28364a);
                }
            }
            else if (p.open < .19 || p.happy > .67)
            {
                if (Math.Abs(u) < eyeSize * .92)
                {
                    double k = p.happy > .5 ? 1 : -1;
                    double arc = (1.2 - 2.1 * u * u / eyeRSq) * k;
                    if (Math.Abs(v - arc) < .95) return RGB(0x3a475a);
                }
            }
            else
            {
                double y = v * invEyeOpen;
                double d = u * u + y * y;
                if (v > 1.8 && d >= eyeRSq * .90 && d < (eyeSize + .58) * (eyeSize + .58))
                    return RGB(0x6b7280);
                if (d < eyeRSq)
                {
                    double iu = u + (tx > 0 ? 0.55 : -0.55);
                    double iv = v + 0.35;
                    double id2 = iu * iu + iv * iv;
                    double irisR = eyeSize * .66;
                    double pupR = eyeSize * (.39 + .08 * Math.Max(0, p.pupil));
                    double g1 = (iu + 1.20) * (iu + 1.20) + (iv - 1.30) * (iv - 1.30);
                    double g2 = (iu - 1.28) * (iu - 1.28) + (iv + 1.08) * (iv + 1.08);
                    if (g1 < 1.95 * eyeOpen || g2 < .48 * eyeOpen) return RGB(0xffffff);
                    if (id2 < pupR * pupR) return RGB(0x0b1220);
                    if (id2 < irisR * irisR)
                    {
                        double rimDark = Ease.Ramp(Math.Sqrt(id2), irisR * .65, irisR);
                        return Blend(RGB(0x4eb0fa), RGB(0x16529a), Ease.Limit(.34 + v * .09 + rimDark * .46));
                    }
                    return v > eyeSize * .48 ? RGB(0xdbe4f0) : RGB(0xffffff);
                }
            }
        }

        // Boss-bunny angled eyebrows ONLY when swatting/pouncing/shouting/startled!
        if ((p.spark > .78 || p.mouth > .25) && tz > 9.5 && ty > 6.8 && ty < 12.2 && ax > 2.2 && ax < 11.2)
        {
            double browY = 7.4 + (ax - 2.2) * .36;
            if (Math.Abs(ty - browY) < 1.0) return RGB(0x374151);
        }

        // Soft warm pink cheek glow on pillowy lower cheeks
        if (ty < -2.2 && ty > -11.0 && ax > 9.8 && ax < 20.8)
        {
            double d = (ax - 15.0) * (ax - 15.0) / 23.0 + (ty + 6.6) * (ty + 6.6) / 8.8;
            if (d < 1.0) return Blend(baseColor, RGB(0xffa6b8), (.20 + .36 * p.blush) * (1 - d));
        }

        // Delicate pink triangular rabbit nose
        if (tz > 11.0 && ax < 3.1 && ty > -3.5 && ty < -0.5)
        {
            double ny = ty + 3.2;
            if (ny > 0 && ax < ny * .92 && ty < -0.80)
                return RGB(0xf4849a);
        }

        // Open shouting mouth OR iconic wide cute smile WITH TWO CRISP WHITE BUCK TEETH!
        if (p.mouth > .14 && ax < 6.5 && ty < -3.2 && ty > -13.0)
        {
            double my = (ty + 7.6) / Math.Max(.45, p.mouth);
            double md = tx * tx / 26.5 + my * my / 18.0;
            if (md < 1.0)
            {
                if (ty > -6.6 && ty < -4.1 && ax < 2.45 && ax > .22)
                    return RGB(0xffffff);
                return my < -.4 + .1 * tx * tx ? RGB(0xff8fa3) : RGB(0x7c2636);
            }
        }
        else if (tz > 10.5 && ax < 7.0 && ty < -3.2 && ty > -11.8)
        {
            if (ax < .42 && ty > -5.5 && ty < -3.2) return RGB(0x6b5b63);
            double smileY = -6.7 + .10 * ax * ax - p.smile * .45;
            if (Math.Abs(ty - smileY) < .52 && ax < 5.7) return RGB(0x6b5b63);
            if (ax < 2.55 && ty < smileY - .08 && ty > smileY - 2.85)
            {
                if (ax < .26) return RGB(0x9ca3af);
                if (ty < smileY - 2.48 || ax > 2.20) return RGB(0x8a95a6);
                return RGB(0xffffff);
            }
        }
        return baseColor;
    }

    // Authentic 3D Chiikawa head markings from official Nagano designs!
    int MarkingsChiikawa(double tx, double ty, double tz)
    {
        double ax = Math.Abs(tx);
        if (coat == Characters.Hachiware)
        {
            // Reference sheet Hachiware: TWO arched sky-blue bangs curving smoothly from a crisp center '^' part
            // with a subtle dark hairline edge, framing temples neatly!
            double arch = Math.Sin(Math.Min(1.0, ax / 17.5) * Math.PI) * 2.5;
            double frontCut = tz > 0 ? (10.8 + arch - ax * .05) : (8.8 - ax * .06);
            double edge = ty - frontCut;
            if (edge > 0)
                return edge < 1.15 ? pupil : stripe;
            return fur;
        }
        if (coat == Characters.Kurimanju)
        {
            // Reference sheet Kurimanju: smooth oval roasted-chestnut cap atop head with crisp dark rim!
            double capEdge = ty - (11.2 - .007 * tx * tx - .005 * (tz > 0 ? tz * tz : 0));
            if (capEdge > 0)
                return capEdge < 1.10 ? pupil : stripe;
            return fur;
        }
        if (coat == Characters.Furuhonya)
        {
            // Reference sheet Furuhonya: neat high coral-pink headband/bangs across upper forehead with delicate dark rim!
            double hairEdge = ty - (12.4 - .0065 * tx * tx);
            if (hairEdge > 0)
                return hairEdge < 0.90 ? Blend(stripe, pupil, .65) : stripe;
            return fur;
        }
        if (coat == Characters.Momonga)
        {
            // Reference sheet Momonga: delicate soft powder-blue bridge spot between the eyes!
            if (tz > 11.5 && tx * tx / 9.0 + (ty - 0.8) * (ty - 0.8) / 9.0 < 1.0)
                return RGB(0xcceafb);
            return fur;
        }
        return fur;
    }

    int MaskChiikawa(double tx, double ty, double tz, double shade)
    {
        int baseColor = Velvet(MarkingsChiikawa(tx, ty, tz), shade);
        if (tz < 5.0) return baseColor;

        double ax = Math.Abs(tx);
        int ink = pupil;

        // 1. Official signature eyebrows & forehead details for each of the 8 Chiikawa characters!
        if (coat == Characters.Rakko && tz > 9.0)
        {
            // Iconic 4-point diagonal warrior X-scar on upper viewer-left forehead (light tan fill + crisp dark border!)
            double sx = tx + 8.8, sy = ty - 10.6;
            if (sx * sx + sy * sy < 24.0)
            {
                double u1 = sx * .72 - sy * .69;
                double u2 = sx * .69 + sy * .72;
                double arm1 = Math.Abs(u1) + .22 * Math.Abs(u2);
                double arm2 = Math.Abs(u2) + .22 * Math.Abs(u1);
                double dScar = Math.Min(arm1, arm2);
                if (dScar < 1.55 && Math.Abs(u1) < 5.0 && Math.Abs(u2) < 5.0)
                    return dScar < .65 ? RGB(0xe2be88) : ink;
            }
            // Determined short warrior brows angled inward
            if (ax > 2.2 && ax < 7.6)
            {
                double by = 5.4 + (ax - 2.2) * .26;
                if (Math.Abs(ty - by) < .72) return ink;
            }
        }
        else if (coat == Characters.Shisa && tz > 9.5)
        {
            // Thick curly terracotta-caramel Okinawan cloud eyebrows with crisp dark outline!
            double bx = ax - 7.6, by = ty - 6.8;
            double lobe1 = (bx + 1.8) * (bx + 1.8) / 6.8 + (by - .3) * (by - .3) / 4.4;
            double lobe2 = (bx - 1.8) * (bx - 1.8) / 6.8 + (by - .6) * (by - .6) / 4.4;
            double lobe3 = bx * bx / 5.8 + (by + 1.0) * (by + 1.0) / 3.8;
            double d = Math.Min(lobe1, Math.Min(lobe2, lobe3));
            if (d < 1.45)
                return d > .88 ? ink : Velvet(stripe, shade);
        }
        else if (coat == Characters.Usagi && tz > 8.5)
        {
            // Reference sheet Usagi: slender graceful curved eyebrows arching high & wrapping outer side of eyes!
            double ex = ax - 7.8, ey = ty - 0.4;
            double rad = Math.Sqrt(ex * ex + ey * ey);
            double ang = Math.Atan2(ey, ex);
            if (ang > 0.20 && ang < 1.66 && Math.Abs(rad - 7.6) < 0.62)
                return ink;
        }
        else if (coat == Characters.Furuhonya && tz > 10.5)
        {
            // Reference sheet Furuhonya: gentle curved short eyebrows
            if (ax > 6.4 && ax < 10.2 && Math.Abs(ty - 6.6) < .54)
                return ink;
        }
        else if (coat == Characters.Momonga && tz > 10.5)
        {
            // Momonga tiny cute upturned dot brows above big pleading eyes
            if (ax > 5.0 && ax < 7.2 && Math.Abs(ty - 6.8) < .58)
                return ink;
        }
        else if ((coat == Characters.Chiikawa || coat == Characters.Hachiware) && tz > 10.5)
        {
            // Sweet short horizontal eyebrows
            if (ax > 5.6 && ax < 9.4 && Math.Abs(ty - 6.8) < .62)
                return ink;
        }

        // 2. Signature glossy Chiikawa eyes (dark oval + bright upper catchlight + lower white crescent!)
        V eye = tx > 0 ? leftEye : rightEye;
        double u = (tx - eye.x) * 1.05, v = ty - eye.y;
        double rLim = eyeSize + 1.0;
        if (Math.Abs(u) < rLim && Math.Abs(v) < rLim)
        {
            if (p.dizzy > .12)
            {
                double d2 = u * u + v * v;
                if (d2 < eyeRSq)
                {
                    double d = Math.Sqrt(d2);
                    if (Math.Cos(Math.Atan2(v, u) - d * 3.1 + p.phase * Ease.Tau) > .05) return ink;
                }
            }
            else if (p.open < .19 || p.happy > .67)
            {
                if (Math.Abs(u) < eyeSize * .92)
                {
                    double k = p.happy > .5 ? 1 : -1;
                    double arc = (1.1 - 2.0 * u * u / eyeRSq) * k;
                    if (Math.Abs(v - arc) < .92) return ink;
                }
            }
            else
            {
                double y = v * invEyeOpen;
                double d = u * u + y * y;
                if (d < eyeRSq)
                {
                    // Upper-left bright glossy white catchlight
                    double g1 = (u + eyeSize * .24) * (u + eyeSize * .24) + (v - eyeSize * .28) * (v - eyeSize * .28);
                    if (g1 < (eyeSize * .30) * (eyeSize * .30) * eyeOpen) return RGB(0xffffff);
                    // Lower soft white crescent inside official Chiikawa eyes!
                    double lc = u * u / (eyeRSq * .44) + (v + eyeSize * .40) * (v + eyeSize * .40) / (eyeRSq * .22);
                    if (lc < 1.0 && v < -eyeSize * .12) return RGB(0xfdf8f5);
                    return ink;
                }
            }
        }

        // 3. Signature rosy pink cheek blush + 4 diagonal manga hatch strokes (////)!
        if (ty < -0.5 && ty > -8.2 && ax > 8.8 && ax < 19.8)
        {
            double cx = ax - 14.0, cy = ty + 3.9;
            double d = cx * cx / 19.5 + cy * cy / 6.5;
            if (d < 1.0)
            {
                int blushed = Blend(baseColor, RGB(0xff9eb2), (.54 + .34 * p.blush) * (1.0 - .32 * d));
                if (d < .62)
                {
                    double diag = (cx + cy * .48) * .56;
                    if (Math.Abs(diag - Math.Round(diag)) < .18)
                        return Blend(blushed, ink, .74);
                }
                return blushed;
            }
        }

        // 4. Mouth: happy open pink oval when cheering/calling, otherwise iconic Chiikawa 'w' smile + bottom lip!
        if (p.mouth > .08 && ax < 5.4 && ty < -1.8)
        {
            double my = (ty + 5.8) / Math.Max(.35, p.mouth);
            double md = tx * tx / 12.5 + my * my / 11.5;
            if (md < 1.25)
            {
                if (md > .85) return ink;
                return my < -.15 ? RGB(0xff8fa3) : RGB(0x8e2f3d);
            }
        }
        if (p.mouth < .14 && ax < 4.0 && ty < -1.4 && ty > -7.2)
        {
            double wCurve = -4.3 - p.smile * .32 + .46 * (ax - 1.55) * (ax - 1.55);
            if (Math.Abs(ty - wCurve) < .56 && ax < 3.15)
                return ink;
            // Official Chiikawa curved bottom lip / chin accent (more prominent on Usagi!)
            double lipW = coat == Characters.Usagi ? 1.55 : 1.05;
            double lipY = -6.05 + .18 * ax * ax;
            if (ax < lipW && Math.Abs(ty - lipY) < .46)
                return ink;
        }

        return baseColor;
    }
}
