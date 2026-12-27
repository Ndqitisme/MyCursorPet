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
        accCol3 = RGB(coat == Characters.Rakko ? 0x3b4252 : (spec.AccColor2 != 0 ? spec.AccColor2 : spec.Mark));

        muzzle = RGB(coat == Characters.PawSilver ? 0xf3f4f5
                   : coat == Characters.Chloe ? 0xeef3f8
                   : coat == Characters.Duke ? 0xb57b50
                   : coat == Characters.Buddy ? 0xd18038
                   : coat == Characters.Mel ? 0x281f1b
                   : 0xffda9e);
        apricot = RGB(0xf48c45);
        peach = RGB(0xff918b);

        bool darkCoat = coat == Characters.PawBlack || coat == Characters.SantaPaws || coat == Characters.Buddy || coat == Characters.Duskclaw;
        bool pureWhite = coat == Characters.PawWhite || coat == Characters.Chiikawa || coat == Characters.Hachiware || coat == Characters.Momonga || coat == Characters.Snowball || coat == Characters.Gidget || coat == Characters.Frostbun;
        lid = darkCoat ? iris : coat == Siamese ? RGB(0xa5dbfd) : spec.Face == FaceKind.Chiikawa ? RGB(spec.Pupil) : RGB(0x36222b);
        velvetHiK = darkCoat ? .46 : pureWhite ? 0 : .20;
        velvetLoK = darkCoat ? .18 : pureWhite ? .24 : .24;

        bool isChiikawa = spec.Face == FaceKind.Chiikawa;
        bool isSnowball = spec.Face == FaceKind.Snowball;
        if (isChiikawa)
        {
            double baseEye = coat == Characters.Momonga ? 4.82
                           : coat == Characters.Kurimanju ? 3.45
                           : (coat == Characters.Usagi || coat == Characters.Rakko) ? 3.58
                           : 4.00;
            eyeSize = baseEye + .16 * p.spark;
        }
        else if (isSnowball)
        {
            eyeSize = 6.25 + .22 * p.spark;
        }
        else if (spec.Face == FaceKind.MelPug)
        {
            eyeSize = 6.15 + .20 * p.spark;
        }
        else if (spec.Face == FaceKind.GidgetPom)
        {
            eyeSize = 5.75 + .22 * p.spark;
        }
        else if (spec.Face == FaceKind.NormanGuinea)
        {
            eyeSize = 4.65 + .18 * p.spark;
        }
        else
        {
            eyeSize = 5.32 + .24 * p.spark;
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
        double baseEyeY = isChiikawa ? 0.15
                        : isSnowball ? 2.25
                        : spec.Face == FaceKind.DukeShaggy ? 1.55
                        : spec.Face == FaceKind.MelPug ? 1.65
                        : spec.Face == FaceKind.BuddyDachshund ? 1.80
                        : spec.Face == FaceKind.NormanGuinea ? 1.70
                        : 1.94;
        double eyeY = baseEyeY + Ease.Bound(p.gazeY, -1, 1) * 1.38;
        double headRx, headRy, headRz;
        HeadDims(out headRx, out headRy, out headRz);
        double eyeSpread = isChiikawa ? (coat == Characters.Usagi ? .345 : coat == Characters.Momonga ? .395 : .375)
                         : isSnowball ? .375
                         : spec.Face == FaceKind.DukeShaggy ? .38
                         : spec.Face == FaceKind.MaxTerrier ? .42
                         : spec.Face == FaceKind.BuddyDachshund ? .43
                         : spec.Face == FaceKind.GidgetPom ? .44
                         : spec.Face == FaceKind.ChloeFatCat ? .44
                         : spec.Face == FaceKind.NormanGuinea ? .50
                         : spec.Face == FaceKind.MelPug ? .53
                         : .485;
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
            if (coat == Characters.PawBlack || coat == Characters.PawWhite || coat == Characters.SantaPaws ||
                coat == Characters.Chiikawa || coat == Characters.Kurimanju ||
                coat == Characters.Furuhonya || coat == Characters.Snowball || coat == Characters.Gidget ||
                coat == Characters.Mel || coat == Characters.Norman)
            {
                tailBase[j] = fur;
            }
            else if (coat == Characters.Usagi)
            {
                // Canon Usagi: warm cream-white downy tail pom contrasting softly with yellow coat!
                tailBase[j] = stripe;
            }
            else if (coat == Characters.Duke)
            {
                tailBase[j] = Blend(fur, stripe, Ease.Ramp(f, .35, .95) * .65);
            }
            else if (coat == Characters.Buddy)
            {
                tailBase[j] = fur;
            }
            else if (spec.Costume != CostumeKind.None)
            {
                tailBase[j] = (coat == Characters.Emberfox && f > .68) ? RGB(0xffffff) : fur;
            }
            else if (coat == Characters.Hachiware)
            {
                tailBase[j] = f > .58 ? stripe : fur;
            }
            else if (coat == Characters.Momonga)
            {
                tailBase[j] = Blend(RGB(0x8ecdf5), RGB(0xc6ebff), Ease.Ramp(f, .10, .88));
            }
            else if (coat == Characters.Shisa || coat == Characters.Rakko)
            {
                tailBase[j] = stripe;
            }
            else if (coat == Characters.Max)
            {
                tailBase[j] = f < .45 ? stripe : fur;
            }
            else if (coat == Characters.Chloe)
            {
                tailBase[j] = (f > .82 || Ease.Fraction(f * 5.2) < .42) ? stripe : fur;
            }
            else if (coat == Siamese)
            {
                tailBase[j] = Blend(RGB(0x916650), stripe, Ease.Ramp(f, 0, .56));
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

    // Distinct elemental chest emblems for each of the 6 Superheroes!
    bool HeroChestEmblem(double sideH, double uH)
    {
        double ex = sideH * 0.22;
        double ey = (uH - 0.78) * 7.2;
        double ax = Math.Abs(ex), ay = Math.Abs(ey);
        if (ax > 1.35 || ay > 1.35) return false;
        switch (coat)
        {
            case Characters.Voltpaw:
                // Sharp diagonal lightning bolt
                return Math.Abs(ex - ey * 0.55) < 0.34 * (1.3 - ay * 0.5);
            case Characters.Emberfox:
                // Teardrop flame crest
                return ex * ex * 1.4 + (ey + 0.2) * (ey + 0.2) < 0.85 * (1.15 - ey * 0.45);
            case Characters.Frostbun:
                // Crisp 4-point ice crystal star
                return Math.Pow(ax, 0.65) + Math.Pow(ay, 0.65) < 0.95;
            case Characters.Bouldor:
                // Bold earth hexagon shield
                return ax < 0.85 && (ax * 0.55 + ay) < 1.05;
            case Characters.Duskclaw:
                // Crescent shadow moon
                return (ex * ex + ey * ey < 0.95) && ((ex - 0.38) * (ex - 0.38) + (ey - 0.22) * (ey - 0.22) > 0.52);
            default:
                // Novahound 4-point cosmic star
                return Math.Pow(ax, 0.58) + Math.Pow(ay, 0.58) < 0.92;
        }
    }

    int TrunkCoat(double qx, double qy, double qz)
    {
        if (spec.Costume != CostumeKind.None)
        {
            double rxH = qx - hips.x, ryH = qy - hips.y, rzH = qz - hips.z;
            double uH = (rxH * bodyFwd.x + ryH * bodyFwd.y + rzH * bodyFwd.z) * invLen;
            double highH = rxH * brow.x + ryH * brow.y + rzH * brow.z;
            double sideH = rxH * bodyAcr.x + ryH * bodyAcr.y + rzH * bodyAcr.z;
            if (uH > .36 && uH < .50)
            {
                if (Math.Abs(sideH) < 4.8 && highH < 2.2) return accCol2;
                return accCol;
            }
            if (uH > .60 && uH < .96 && Math.Abs(sideH) < 7.2 && highH < 3.0 && HeroChestEmblem(sideH, uH))
                return accCol2;
            return stripe;
        }

        if (coat == Characters.PawBlack || coat == Characters.PawWhite || coat == Characters.SantaPaws ||
            (coat >= Characters.Chiikawa && coat <= Characters.Furuhonya) || coat == Characters.Snowball ||
            coat == Characters.Gidget || coat == Characters.Mel)
            return fur;

        double rx = qx - hips.x, ry = qy - hips.y, rz = qz - hips.z;
        if (coat == Characters.PawCalico) return CalicoBody(rx, ry, rz);

        double u = (rx * bodyFwd.x + ry * bodyFwd.y + rz * bodyFwd.z) * invLen;
        double high = rx * brow.x + ry * brow.y + rz * brow.z;
        double side = rx * bodyAcr.x + ry * bodyAcr.y + rz * bodyAcr.z;

        if (coat == Characters.Max)
        {
            // Max: crisp white coat with warm chestnut back saddle patch + tail-base patch!
            double dSaddle = (u - .38) * (u - .38) * 5.2 + (side - 3.5) * (side - 3.5) / 165.0;
            double dRump = (u + .05) * (u + .05) * 9.0 + side * side / 120.0;
            if (high > 0.5 && (dSaddle < 1.0 || dRump < 1.0)) return stripe;
            return fur;
        }
        if (coat == Characters.Duke)
        {
            // Duke: rich shaggy brown with darker saddle along spine & softer warm chest!
            if (high < -3.5 && u > .52 && Math.Abs(side) < 9.8) return Blend(fur, RGB(0xcda47c), .65);
            if (high > 6.5) return Blend(fur, stripe, Ease.Ramp(high, 6.5, 14.5) * .65);
            return fur;
        }
        if (coat == Characters.Chloe)
        {
            // Chloe: broad cream-white chest bib & belly + Russian-blue tabby stripes across fat flanks & back!
            if (high < -4.8 || (u > .62 && Math.Abs(side) < 11.2 && high < 3.5)) return muzzle;
            double st = u * 4.4 + 0.07 * Math.Sin(high * .24);
            if (high > -1.5 && Math.Abs(st - Math.Round(st)) < .18) return stripe;
            return fur;
        }
        if (coat == Characters.Buddy)
        {
            // Buddy: glossy black Dachshund back with rich golden-tan chest patches & warm tan underbelly!
            if (high < -3.2) return stripe;
            if (u > .70 && high < 2.2 && Math.Abs(Math.Abs(side) - 4.2) < 4.4) return stripe;
            return fur;
        }
        if (coat == Characters.Norman)
        {
            // Organic rounded tri-color calico guinea-pig patches (orange saddle + black rump spot + snow-white belly/chest!)
            if (high < -4.2) return fur;
            double wv = 0.08 * Math.Sin(side * .25);
            double dOrange = (u - .54 + wv) * (u - .54 + wv) * 4.2 + (side - 6.5) * (side - 6.5) / 220.0 + (high - 4.5) * (high - 4.5) / 210.0;
            double dBlack  = (u - .06 - wv) * (u - .06 - wv) * 4.6 + (side + 5.8) * (side + 5.8) / 210.0 + (high - 4.0) * (high - 4.0) / 200.0;
            if (dOrange < 1.05) return Blend(fur, stripe, Ease.Ramp(dOrange, 1.05, .72));
            if (dBlack < 1.05) return Blend(fur, accCol, Ease.Ramp(dBlack, 1.05, .72));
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
            if (ti < 0) ti = 0;
            if (ti > Segments) ti = Segments;
            int tcol = tailBase[ti];
            // Buddy's Dachshund tail has warm golden-tan underside!
            if (coat == Characters.Buddy)
            {
                V tp = tail[ti];
                double dy = (qx - tp.x) * body.up.x + (qy - tp.y) * body.up.y + (qz - tp.z) * body.up.z;
                if (dy < -0.6) tcol = stripe;
            }
            return Velvet(tcol, shade);
        }
        if (id == Acc) return Velvet(accCol, shade);
        if (id == Acc2) return Velvet(accCol2, shade);
        if (id == Acc3) return Velvet(accCol3, shade);
        if (id == Yarn) return YarnPigment(qx, qy, qz, shade);

        if (id == Skull)
        {
            double dx = qx - head.x, dy = qy - head.y, dz = qz - head.z;
            double tx = (dx * face.side.x + dy * face.side.y + dz * face.side.z) * invHead;
            double ty = (dx * face.up.x + dy * face.up.y + dz * face.up.z) * invHead;
            double tz = (dx * face.nose.x + dy * face.nose.y + dz * face.nose.z) * invHead;
            switch (spec.Face)
            {
                case FaceKind.Chiikawa:       return MaskChiikawa(tx, ty, tz, shade);
                case FaceKind.Snowball:       return MaskSnowball(tx, ty, tz, shade);
                case FaceKind.MaxTerrier:
                case FaceKind.DukeShaggy:
                case FaceKind.GidgetPom:
                case FaceKind.ChloeFatCat:
                case FaceKind.MelPug:
                case FaceKind.BuddyDachshund:
                case FaceKind.NormanGuinea:   return MaskSecretPets(tx, ty, tz, shade);
                default:                      return MaskFeline(tx, ty, tz, shade);
            }
        }

        if (id == Ear)
        {
            double dx = qx - head.x, dy = qy - head.y, dz = qz - head.z;
            double tx = (dx * face.side.x + dy * face.side.y + dz * face.side.z) * invHead;
            double ty = (dx * face.up.x + dy * face.up.y + dz * face.up.z) * invHead;
            double tz = (dx * face.nose.x + dy * face.nose.y + dz * face.nose.z) * invHead;

            int baseColor = fur;
            if (spec.Costume == CostumeKind.HeroHood)
                baseColor = stripe;
            else if (coat == Characters.PawCalico)
                baseColor = tx < 0 ? stripe : apricot;
            else if (coat == Characters.Max)
                // Max: patched side ear rich chestnut brown; opposite ear brown flap with clean white base transition!
                baseColor = tx < 0 ? stripe : (ty < 17.5 && tz < 3.0 ? fur : stripe);
            else if (coat == Characters.Duke || coat == Characters.Mel)
                baseColor = stripe;
            else if (coat == Characters.Norman)
                baseColor = tx > 0 ? Blend(stripe, accCol2, .55) : Blend(accCol, accCol2, .52);
            else if (coat == Siamese)
                baseColor = Blend(fur, stripe, Ease.Ramp(ty, 7, 19));
            else if (coat == Characters.Hachiware || coat == Characters.Rakko || coat == Characters.Furuhonya)
                baseColor = stripe;

            if (spec.Ears == EarKind.SnowballEars)
            {
                if (tz > -0.6 && ty > 17.5 && ty < 48.5)
                {
                    double tipBend = tx > 0 ? 1.0 : 0.62;
                    double u = Ease.Limit((ty - 16.8) / 33.0);
                    double earMidX = 4.4 + u * 8.2 + Math.Pow(Math.Max(0, u - .44) / .56, 1.95) * (7.8 * tipBend);
                    double ax = Math.Abs(tx) - earMidX;
                    double halfW = 2.35 * (1.0 - .18 * u);
                    if (Math.Abs(ax) < halfW)
                    {
                        double soft = 1.0 - (ax * ax) / (halfW * halfW) * .35;
                        return Velvet(Blend(baseColor, RGB(0xf99cb2), .88 * soft), shade);
                    }
                }
            }
            else if (spec.Ears == EarKind.UsagiBunny)
            {
                if (tz > -0.2 && ty > 18.5 && ty < 40.5)
                {
                    double ax = Math.Abs(tx) - 5.4;
                    if (Math.Abs(ax) < 2.1)
                        return Velvet(Blend(baseColor, RGB(0xffa4ba), .86), shade);
                }
            }
            else if (spec.Ears == EarKind.ChiikawaRound)
            {
                if (tz > 0.3 && Math.Abs(Math.Abs(tx) - 15.8) < 2.1 && Math.Abs(ty - 18.4) < 1.8)
                    return Velvet(Blend(baseColor, RGB(0xf7cfd8), .58), shade);
            }
            else if (spec.Ears == EarKind.BunnyTall)
            {
                if (tz > 0.0 && ty > 17 && ty < 38)
                {
                    double ax = Math.Abs(tx) - 8.6;
                    if (Math.Abs(ax) < 2.2)
                        return Velvet(Blend(baseColor, coat == Characters.Frostbun ? RGB(0x9adcf8) : RGB(0xf0c0ba), .78), shade);
                }
            }
            else if (coat == Characters.Momonga)
            {
                if (tz > 0.2 && ty > 15.0 && ty < 24.0 && Math.Abs(Math.Abs(tx) - 16.6) < 2.8)
                    return Velvet(Blend(baseColor, RGB(0xb8e3fc), .85), shade);
            }
            else if (coat == Characters.Shisa)
            {
                if (tz > 0.2 && Math.Abs(Math.Abs(tx) - 16.0) < 2.6 && Math.Abs(ty - 16.6) < 2.1)
                    return Velvet(Blend(baseColor, pupil, .72), shade);
            }
            else if (coat == Characters.Norman)
            {
                if (tz > -0.2 && Math.Abs(Math.Abs(tx) - 18.5) < 2.6 && Math.Abs(ty - 10.2) < 2.6)
                    return Velvet(accCol2, shade);
            }
            else if (spec.Ears == EarKind.CatPointed || spec.Ears == EarKind.FoxTall || spec.Ears == EarKind.SpitzPoint)
            {
                double topLim = spec.Ears == EarKind.SpitzPoint ? 24.5 : 28.5;
                double midX = spec.Ears == EarKind.SpitzPoint ? 12.8 : 12.4;
                if (ty > 15.2 && ty < topLim && tz > 1.3)
                {
                    double ax = Math.Abs(tx) - midX;
                    if (Math.Abs(ax) < (topLim + 0.4 - ty) * .35 && ax * ax + (ty - 19.2) * (ty - 19.2) * .24 < 12.5)
                    {
                        int innerCol = spec.Costume == CostumeKind.HeroHood ? accCol
                                     : coat == Characters.Gidget ? RGB(0xffabc2)
                                     : coat == Characters.Chloe ? RGB(0xe8a4b2)
                                     : peach;
                        return Velvet(Blend(baseColor, innerCol, coat == Characters.PawBlack ? .70 : .74), shade);
                    }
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

        if (spec.Costume != CostumeKind.None)
        {
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
            lcol = d < 9.6 ? accCol : stripe;
        }
        else if (coat == Characters.Rakko)
        {
            // Canon Rakko: BOTH stubby hands/arms AND both feet are rich dark sea-otter brown!
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
            lcol = Blend(fur, stripe, Ease.Ramp(d, 13.0, 6.8));
        }
        else if (coat == Characters.Buddy)
        {
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
            lcol = Blend(fur, stripe, Ease.Ramp(d, 12.5, 6.5));
        }
        else if (coat == Characters.Norman)
        {
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
            lcol = Blend(fur, RGB(0xd9929e), Ease.Ramp(d, 8.5, 4.5));
        }
        else if (coat == Characters.Chloe)
        {
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
            lcol = Blend(fur, muzzle, Ease.Ramp(d, 9.5, 5.8));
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

        if (id >= Tip && spec.Face != FaceKind.Chiikawa && spec.Costume == CostumeKind.None)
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
                        int pad = coat == Characters.PawBlack ? RGB(0x664e5f) : coat == Siamese ? RGB(0x7c4e53) : RGB(0xff9ea7);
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

        // Sleek sculpted superhero cowl & winged domino mask!
        if (spec.Costume == CostumeKind.HeroHood)
        {
            double browCut = -1.4 - 0.05 * tx * tx;
            bool openMuzzle = tz > 6.5 && ty < browCut && tx * tx / 94.0 + (ty + 6.4) * (ty + 6.4) / 44.0 < 1.0;
            if (openMuzzle) return fur;
            // Crisp accent piping along the cowl brow edge!
            if (tz > 7.5 && Math.Abs(ty - browCut) < 0.72 && x < 10.2) return accCol;
            return stripe;
        }
        if (spec.Costume == CostumeKind.HeroSuitMask)
        {
            if (tz > 3.5)
            {
                double wingLift = x > 7.5 ? (x - 7.5) * 0.34 : 0.0;
                double my = ty - 2.0 - wingLift + 0.06 * Math.Abs(x - 7.5);
                if (my > -4.6 && my < 5.6 && x < 18.2)
                {
                    if (x < 2.1 && my < -1.8) return fur;
                    if (my > 4.65 || (my < -3.75 && x > 2.3)) return Blend(stripe, accCol2, .42);
                    return stripe;
                }
            }
            return fur;
        }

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
                    // Sharp comic-book Superhero eyes: angled heroic brow cut + dark comic liner + power-glow core!
                    if (spec.Costume != CostumeKind.None)
                    {
                        double slant = (tx > 0 ? 1.0 : -1.0) * u * 0.28;
                        double browLine = eyeSize * 0.42 + slant;
                        if (v > browLine) return stripe;
                        if (v > browLine - 0.85 || d > (eyeSize - 0.85) * (eyeSize - 0.85))
                            return pupil;
                        double coreD = Math.Sqrt(d) * invEyeR;
                        return Blend(RGB(0xffffff), RGB(spec.PowerColor), Ease.Ramp(coreD, 0.35, 0.88) * 0.45);
                    }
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
                return y < -.35 + .12 * tx * tx ? peach : RGB(coat == Characters.PawBlack ? 0xa32a38 : 0x7c3235);
            }
        }
        if (ty < -.8 && ty > -9 && ax > 7.7 && spec.Costume == CostumeKind.None)
        {
            double d = (ax - 12.65) * (ax - 12.65) * (1 / 17.0) + (ty + 4.15) * (ty + 4.15) * (1 / 4.5);
            if (d < 1) return Blend(baseColor, RGB(0xff8c92), (.36 + .46 * p.blush) * (1 - d * d));
        }
        if (ax < 3.5 && ty < -1.5 && ty > -6.7)
        {
            bool darkNose = coat == Characters.Emberfox || coat == Characters.Bouldor || coat == Characters.Novahound;
            bool pinkNose = coat == Characters.PawBlack || coat == Characters.SantaPaws || coat == Siamese || coat == Characters.Frostbun;
            if (ty > -3.95 && ty < -1.96 && ax < (ty + 4.08) * .94 && ax < (darkNose ? 2.2 : 1.65))
                return darkNose ? RGB(0x231a18) : pinkNose ? RGB(0xfca6a1) : RGB(0xae625f);
            if (p.mouth < .13 && Math.Abs(ty + 4.1 + p.smile * .58 - .44 * (ax - 1.5) * (ax - 1.5)) < .48 && ax < 2.94)
                return pinkNose ? RGB(0xf7b6a4) : RGB(0x673f39);
        }
        return baseColor;
    }

    // Illumination-faithful 3D Snowball ("Thỏ đại ca") face:
    // Close-set tall oval sky-blue CGI eyes (NO cross-eyed squint!), delicate upper lid & lash,
    // tiny pink bunny nose nestled between plump whisker pads, arched split rabbit upper lip
    // showcasing TWO CRISP ROUNDED WHITE BUCK TEETH, plus fierce Boss V-brows when swatting/shouting!
    int MaskSnowball(double tx, double ty, double tz, double shade)
    {
        int baseColor = Velvet(fur, shade);
        if (tz < 5.0) return baseColor;
        double ax = Math.Abs(tx);
        bool bossMode = p.spark > .72 || p.mouth > .18 || p.call > .04 || p.slapL > .04 || p.slapR > .04;

        V eye = tx > 0 ? leftEye : rightEye;
        double u = (tx - eye.x) * 1.14, v = (ty - eye.y) * 0.95;
        double rLim = eyeSize + 1.5;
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
            else if (!bossMode && (p.open < .19 || p.happy > .67))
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
                double effInvOpen = bossMode ? 1.0 : invEyeOpen;
                double effOpen = bossMode ? 1.0 : eyeOpen;
                double y = v * effInvOpen;
                double d = u * u + y * y;
                double bossSlant = bossMode ? (eyeSize * 0.52 + (tx > 0 ? 1.0 : -1.0) * u * 0.44) : 99.0;
                if (bossMode && v > bossSlant && d < (eyeSize + .7) * (eyeSize + .7))
                    return Math.Abs(v - bossSlant) < .82 ? RGB(0x2d3748) : baseColor;

                // Delicate Illumination upper lash & soft pale eyelid fold (NEVER thick black goggle arches!)
                if (v > 2.0 && d >= eyeRSq && d < (eyeSize + .42) * (eyeSize + .42))
                    return Blend(baseColor, RGB(0x475569), .68);
                if (v > 2.6 && d >= (eyeSize + .65) * (eyeSize + .65) && d < (eyeSize + 1.05) * (eyeSize + 1.05))
                    return Blend(baseColor, RGB(0x94a3b8), .35);
                if (d < eyeRSq)
                {
                    double iu = u + (tx > 0 ? 0.16 : -0.16);
                    double iv = v + 0.15;
                    double id2 = iu * iu + iv * iv;
                    double irisR = eyeSize * .76;
                    double pupR = eyeSize * (bossMode ? .31 : (.42 + .07 * Math.Max(0, p.pupil)));
                    double g1 = (iu + 1.25) * (iu + 1.25) + (iv - 1.38) * (iv - 1.38);
                    double g2 = (iu - 1.22) * (iu - 1.22) + (iv + 1.15) * (iv + 1.15);
                    if (g1 < 2.05 * effOpen || g2 < .52 * effOpen) return RGB(0xffffff);
                    if (id2 < pupR * pupR) return RGB(0x0b1220);
                    if (id2 < irisR * irisR)
                    {
                        double rad = Math.Sqrt(id2) / irisR;
                        double rimDark = Ease.Ramp(rad, .68, 1.0);
                        int midBlue = Blend(RGB(0x70ceff), RGB(0x2582e6), Ease.Limit(.25 + (iv / irisR) * .55));
                        return Blend(midBlue, RGB(0x124385), rimDark * .72);
                    }
                    return v > eyeSize * .46 ? RGB(0xd9e3f0) : RGB(0xffffff);
                }
            }
        }

        // Subtle high arched innocent brows in normal mode; bold V-brows in Boss mode!
        if (!bossMode && tz > 10.5 && ax > 3.2 && ax < 8.4)
        {
            double innocentBrow = 9.4 - 0.08 * (ax - 5.6) * (ax - 5.6);
            if (Math.Abs(ty - innocentBrow) < 0.45) return Blend(baseColor, RGB(0x94a3b8), .55);
        }

        // Soft warm rosy glow on pillowy pear cheeks
        if (ty < -2.2 && ty > -10.5 && ax > 8.6 && ax < 19.6)
        {
            double d = (ax - 13.8) * (ax - 13.8) / 21.0 + (ty + 6.2) * (ty + 6.2) / 8.2;
            if (d < 1.0) return Blend(baseColor, RGB(0xffa4b8), (.22 + .36 * p.blush) * (1 - d));
        }

        // Dainty rosy-pink triangular bunny nose at apex of whisker pads
        if (tz > 13.5 && ax < 2.8 && ty > -3.1 && ty < -0.7)
        {
            double ny = ty + 3.0;
            if (ny > 0 && ax < ny * .95 && ty < -0.85)
                return ty > -1.35 && ax < 0.8 ? RGB(0xffb8c9) : RGB(0xf57e98);
        }

        // Open shouting mouth OR iconic split-lip bunny smile WITH TWO CRISP WHITE BUCK TEETH!
        if (p.mouth > .14 && ax < 6.2 && ty < -3.0 && ty > -12.4)
        {
            double my = (ty + 7.4) / Math.Max(.45, p.mouth);
            double md = tx * tx / 24.0 + my * my / 16.5;
            if (md < 1.0)
            {
                if (ty > -6.3 && ty < -3.7 && ax < 2.35 && ax > .18)
                    return RGB(0xffffff);
                return my < -.35 + .1 * tx * tx ? RGB(0xff8fa3) : RGB(0x782436);
            }
        }
        else if (tz > 12.5 && ax < 6.4 && ty < -2.6 && ty > -10.5)
        {
            // Short philtrum line from pink nose down to cheerful curved Illumination bunny smile!
            if (ax < .32 && ty > -4.0 && ty <= -2.9) return RGB(0x88757e);
            double upperLip = -4.25 + .11 * ax * ax - p.smile * .32;
            if (Math.Abs(ty - upperLip) < .42 && ax < 4.8) return RGB(0x75636c);

            // Two gleaming crisp rounded white buck teeth nestled cleanly under the smiling upper lip!
            double toothBottom = -6.85 + .14 * (ax - 1.10) * (ax - 1.10);
            if (ax < 2.25 && ty < upperLip - .08 && ty > toothBottom)
            {
                if (ax < .17) return RGB(0x947d86); // clean fine center division between the 2 teeth
                if (ax > 2.02 || ty < toothBottom + .28) return RGB(0x9ca3af);
                return RGB(0xffffff);
            }
        }
        return baseColor;
    }

    // Dedicated Illumination-style faces & coat markings for the 7 Secret Life of Pets characters!
    int MarkingsSecretPets(double tx, double ty, double tz)
    {
        double ax = Math.Abs(tx);
        switch (spec.Face)
        {
            case FaceKind.MaxTerrier:
            {
                // Max: crisp chestnut-brown eye & temple patch on one side + snow-white snout & blaze!
                if (tz > 13.5 && ty < -0.5) return fur;
                double de = (tx + 8.4) * (tx + 8.4) / 88.0 + (ty - 3.6) * (ty - 3.6) / 86.0;
                if (de < 1.08) return Blend(fur, stripe, Ease.Ramp(de, 1.08, .72));
                return fur;
            }
            case FaceKind.DukeShaggy:
            {
                // Duke: warm shaggy brown with slightly lighter tan-brown broad muzzle & darker shaggy crown/brows!
                if (tz > 13.5 && ty < -0.8 && tx * tx / 115.0 + (ty + 5.0) * (ty + 5.0) / 56.0 < 1.0)
                    return Blend(fur, muzzle, .62);
                if (ty > 7.0) return Blend(fur, stripe, Ease.Ramp(ty, 7.0, 15.0) * .55);
                return fur;
            }
            case FaceKind.GidgetPom:
                return fur;
            case FaceKind.ChloeFatCat:
            {
                // Chloe: dusty Russian-blue face with cream-white muzzle/chin pad & 3 dark tabby forehead M-stripes!
                if (tz > 5.5 && ty < -2.2 && tx * tx / 92.0 + (ty + 6.6) * (ty + 6.6) / 40.0 < 1.0)
                    return muzzle;
                if (tz > 5.0 && ty > 5.2 && (ax < .18 * (ty - 4.6) || Math.Abs(ax - 4.4 - .18 * ty) < .18 * (ty - 5.2)))
                    return stripe;
                return fur;
            }
            case FaceKind.MelPug:
            {
                // Mel: fawn Pug face with iconic dark charcoal-brown muzzle & eye-bridge mask + 2 arched Pug forehead wrinkles!
                if (tz > 6.5)
                {
                    double mMuzzle = tx * tx / 108.0 + (ty + 4.8) * (ty + 4.8) / 54.0;
                    double mEyes = (ax - 8.2) * (ax - 8.2) / 36.0 + (ty - 1.5) * (ty - 1.5) / 32.0;
                    if (mMuzzle < 1.0 || mEyes < 0.92)
                        return Blend(fur, stripe, Ease.Ramp(Math.Min(mMuzzle, mEyes), 1.0, .74));
                    // Pug forehead wrinkle arcs!
                    double w1 = 8.4 - 0.045 * tx * tx;
                    double w2 = 10.8 - 0.040 * tx * tx;
                    if ((ax < 9.5 && Math.Abs(ty - w1) < .46) || (ax < 7.2 && Math.Abs(ty - w2) < .42))
                        return RGB(0x9c784c);
                }
                return fur;
            }
            case FaceKind.BuddyDachshund:
            {
                // Buddy: glossy black Dachshund head with 2 bold golden-tan eyebrow ovals & warm tan lower snout sides/jaw!
                if (tz > 5.5)
                {
                    double browDot = (ax - 5.8) * (ax - 5.8) / 6.2 + (ty - 6.8) * (ty - 6.8) / 3.4;
                    if (browDot < 1.0) return stripe;
                    // Tan sides & underside of the long snout (leaving dark black top nose-bridge!)
                    if (ty < -1.8 && (ty < -4.2 || ax > 2.6))
                        return Blend(fur, stripe, Ease.Ramp(ty, -1.4, -3.2));
                }
                return fur;
            }
            case FaceKind.NormanGuinea:
            {
                // Norman: snow-white center blaze & puffy lower cheeks, bright ginger-orange left patch, dark black right crown patch!
                double blazeW = 3.4 + Math.Max(0, -ty + 2.0) * 1.15;
                if (tz > 6.0 && ax < blazeW) return fur;
                if (tx > 0)
                {
                    double dOrg = (tx - 10.5) * (tx - 10.5) / 145.0 + (ty - 4.5) * (ty - 4.5) / 155.0;
                    if (dOrg < 1.15) return Blend(fur, stripe, Ease.Ramp(dOrg, 1.15, .75));
                }
                else
                {
                    double dBlk = (tx + 11.0) * (tx + 11.0) / 135.0 + (ty - 5.5) * (ty - 5.5) / 130.0;
                    if (dBlk < 1.12) return Blend(fur, accCol, Ease.Ramp(dBlk, 1.12, .75));
                }
                return fur;
            }
            default:
                return fur;
        }
    }

    int MaskSecretPets(double tx, double ty, double tz, double shade)
    {
        int baseColor = Velvet(MarkingsSecretPets(tx, ty, tz), shade);
        if (tz < 4.5) return baseColor;
        double ax = Math.Abs(tx);

        // 1. Illumination CGI Eyes (with species-specific sclera, gaze, Gidget eyelashes, Chloe droopy "meh" lids & Mel Pug bulge!)
        V eye = tx > 0 ? leftEye : rightEye;
        double u = (tx - eye.x) * 1.02, v = ty - eye.y;
        double rLim = eyeSize + 1.3;
        if (Math.Abs(u) < rLim && Math.Abs(v) < rLim)
        {
            // Gidget's 3 curved feminine outer-upper eyelashes!
            if (spec.Face == FaceKind.GidgetPom && p.open >= .19 && p.happy <= .67 && p.dizzy <= .12)
            {
                double ou = tx > 0 ? u : -u;
                if (ou > eyeSize * .42 && ou < eyeSize + 1.25 && v > eyeSize * .22 && v < eyeSize + 1.15)
                {
                    double lash1 = Math.Abs((v - eyeSize * .55) - (ou - eyeSize * .65) * .65);
                    double lash2 = Math.Abs((v - eyeSize * .28) - (ou - eyeSize * .78) * .38);
                    if (lash1 < .44 || lash2 < .42) return RGB(0x1f2433);
                }
            }

            if (p.dizzy > .12)
            {
                double d2 = u * u + v * v;
                if (d2 < eyeRSq)
                {
                    double d = Math.Sqrt(d2);
                    if (Math.Cos(Math.Atan2(v, u) - d * 3.05 + p.phase * Ease.Tau) > .05) return RGB(0x282220);
                }
            }
            else if (p.open < .19 || p.happy > .67)
            {
                if (Math.Abs(u) < eyeSize * .94)
                {
                    double k = p.happy > .5 ? 1 : -1;
                    double arc = (1.15 - 2.1 * u * u / eyeRSq) * k;
                    if (Math.Abs(v - arc) < .98) return RGB(0x2b211e);
                }
            }
            else
            {
                double y = v * invEyeOpen;
                double d = u * u + y * y;
                // Crisp upper lash rim on Gidget, Max, Chloe & Mel
                if (v > 0.8 && d >= eyeRSq && d < (eyeSize + .56) * (eyeSize + .56))
                    return RGB(0x241d22);

                if (d < eyeRSq)
                {
                    // Chloe's iconic heavy half-closed droopy "meh" lids; Duke's warm shaggy brow hood; Buddy's cool relaxed lid!
                    if (spec.Face == FaceKind.ChloeFatCat)
                    {
                        double lidDrop = eyeSize * 0.14 - (tx > 0 ? 1.0 : -1.0) * u * 0.06;
                        if (v > lidDrop)
                            return v < lidDrop + 0.72 ? RGB(0x262e38) : Velvet(RGB(0x637285), shade);
                    }
                    else if (spec.Face == FaceKind.DukeShaggy)
                    {
                        double shaggyLid = eyeSize * 0.56 - (tx > 0 ? 1.0 : -1.0) * u * 0.12;
                        if (v > shaggyLid)
                            return v < shaggyLid + 0.65 ? RGB(0x2e1a0e) : Velvet(stripe, shade);
                    }
                    else if (spec.Face == FaceKind.BuddyDachshund)
                    {
                        double chillLid = eyeSize * 0.58;
                        if (v > chillLid)
                            return v < chillLid + 0.60 ? RGB(0x100e14) : Velvet(fur, shade);
                    }

                    if (spec.Face == FaceKind.NormanGuinea)
                    {
                        // Norman: glossy dark-espresso guinea-pig bead eyes with thin outer cream-sclera crescent & bright double glint!
                        double gN1 = (u + 1.15) * (u + 1.15) + (v - 1.25) * (v - 1.25);
                        double gN2 = (u - 1.05) * (u - 1.05) + (v + 0.95) * (v + 0.95);
                        if (gN1 < 1.55 * eyeOpen || gN2 < 0.38 * eyeOpen) return RGB(0xffffff);
                        if (d > (eyeSize - 0.75) * (eyeSize - 0.75) && u * (tx > 0 ? 1 : -1) > 0.4) return RGB(0xf8f5f0);
                        return d < (eyeSize * .62) * (eyeSize * .62) ? pupil : iris;
                    }

                    // Illumination CGI sclera + iris + pupil!
                    double shiftX = spec.Face == FaceKind.MelPug ? (tx > 0 ? -0.55 : 0.55)
                                  : spec.Face == FaceKind.ChloeFatCat ? 0.35
                                  : (tx > 0 ? 0.20 : -0.20);
                    double shiftY = spec.Face == FaceKind.DukeShaggy ? 0.15
                                  : spec.Face == FaceKind.ChloeFatCat ? -0.25
                                  : 0.10;
                    double iu = u + shiftX;
                    double iv = v + shiftY;
                    double id2 = iu * iu + iv * iv;
                    double irisFrac = spec.Face == FaceKind.MelPug ? 0.68
                                    : (spec.Face == FaceKind.DukeShaggy || spec.Face == FaceKind.BuddyDachshund) ? 0.81
                                    : spec.Face == FaceKind.GidgetPom ? 0.79
                                    : 0.75;
                    double irisR = eyeSize * irisFrac;
                    double pupR = eyeSize * (spec.Face == FaceKind.GidgetPom ? .44 : .41);
                    double g1 = (iu + 1.18) * (iu + 1.18) + (iv - 1.25) * (iv - 1.25);
                    double g2 = (iu - 1.12) * (iu - 1.12) + (iv + 0.98) * (iv + 0.98);
                    if (g1 < 1.75 * eyeOpen || g2 < .42 * eyeOpen) return RGB(0xffffff);
                    if (id2 < pupR * pupR) return pupil;
                    if (id2 < irisR * irisR)
                    {
                        double rad = Math.Sqrt(id2) / irisR;
                        int hiIris = spec.Face == FaceKind.GidgetPom ? RGB(0x6ad0ff)
                                   : spec.Face == FaceKind.ChloeFatCat ? RGB(0x96eb9c)
                                   : Blend(iris, RGB(0xffd99c), .35);
                        int midCol = Blend(hiIris, iris, Ease.Limit(.30 + (iv / irisR) * .55));
                        return Blend(midCol, pupil, Ease.Ramp(rad, .72, 1.0) * .55);
                    }
                    return v > eyeSize * .52 ? RGB(0xdce2ec) : RGB(0xffffff);
                }
            }
        }

        // Expressive brows for Max
        if (spec.Face == FaceKind.MaxTerrier && tz > 10.5 && ax > 4.2 && ax < 9.5)
        {
            double by = 8.4 - 0.08 * (ax - 6.6) * (ax - 6.6);
            if (Math.Abs(ty - by) < 0.52) return tx < 0 ? RGB(0x4a2912) : RGB(0x7c5338);
        }

        // Gidget's sweet pink cheek blush
        if (spec.Face == FaceKind.GidgetPom && ty < -1.5 && ty > -8.0 && ax > 8.5 && ax < 17.5)
        {
            double dB = (ax - 12.8) * (ax - 12.8) / 15.0 + (ty + 4.4) * (ty + 4.4) / 5.2;
            if (dB < 1.0) return Blend(baseColor, RGB(0xff9eb8), (.32 + .38 * p.blush) * (1.0 - dB));
        }

        // 2. Species-accurate 3D Noses & Mouths (on protruding snouts!)
        if (spec.Face == FaceKind.BuddyDachshund)
        {
            // Glossy black nose button right on the tip of Buddy's long 3D Dachshund snout!
            if (tz > 20.5 && ax < 2.8 && ty > -6.6 && ty < -2.4)
                return (ty > -3.8 && ax < 1.0) ? RGB(0x52525b) : RGB(0x141216);
            if (tz > 14.0 && ty < -5.8 && ty > -7.2 && ax < 3.6 && Math.Abs(ty + 6.4 - .08 * ax * ax) < .45)
                return RGB(0x3b2314);
            return baseColor;
        }
        if (spec.Face == FaceKind.MaxTerrier)
        {
            // Glossy black dog nose on tip of Max's terrier snout + friendly smile!
            if (tz > 18.8 && ax < 3.1 && ty > -5.2 && ty < -1.8)
            {
                if (ax * ax / 7.8 + (ty + 3.4) * (ty + 3.4) / 2.6 < 1.0)
                    return (ty > -2.8 && ax < 1.1) ? RGB(0x52525b) : RGB(0x171312);
            }
            if (p.mouth > .10 && ax < 4.8 && ty < -4.8 && ty > -10.5)
            {
                double md = tx * tx / 16.0 + (ty + 7.2) * (ty + 7.2) / 7.5;
                if (md < 1.0) return ty < -7.0 ? RGB(0xff8da1) : RGB(0x6e2430);
            }
            else if (tz > 14.5 && ax < 4.4 && Math.Abs(ty + 6.1 - .14 * ax * ax + p.smile * .35) < .46)
                return RGB(0x4a3730);
            return baseColor;
        }
        if (spec.Face == FaceKind.DukeShaggy)
        {
            // Duke's BIG lovable glossy black dog nose + warm smile with pink tongue tip!
            if (tz > 18.2 && ax < 4.6 && ty > -5.8 && ty < -1.2)
            {
                if (ax * ax / 17.5 + (ty + 3.4) * (ty + 3.4) / 4.6 < 1.0)
                    return (ty > -2.3 && ax < 1.6) ? RGB(0x4b4442) : RGB(0x17110e);
            }
            if (tz > 15.0 && ax < 6.0 && ty < -5.8 && ty > -10.6)
            {
                double smY = -7.6 + .10 * ax * ax;
                if (Math.Abs(ty - smY) < .54 && ax < 5.4) return RGB(0x3b2212);
                if (ax < 2.4 && ty < smY - .15 && ty > smY - 2.3) return RGB(0xf4889a); // happy tongue peek!
            }
            return baseColor;
        }
        if (spec.Face == FaceKind.MelPug)
        {
            // Mel: flat black Pug nose + jowly Pug frown-smile arch + adorable pink blep tongue!
            if (tz > 15.5 && ax < 3.0 && ty > -4.2 && ty < -1.6)
            {
                if (ax * ax / 7.2 + (ty + 2.8) * (ty + 2.8) / 1.8 < 1.0)
                    return ty > -2.3 && ax < 1.0 ? RGB(0x57534e) : RGB(0x120e0c);
            }
            if (tz > 14.5 && ax < 5.8 && ty < -3.8 && ty > -10.2)
            {
                double pugLip = -5.3 - .14 * ax * ax;
                if (Math.Abs(ty - pugLip) < .52 && ax < 4.8) return RGB(0x140e0c);
                // Mel's cute pink Pug tongue sticking slightly out!
                double td = (tx - 0.8) * (tx - 0.8) / 4.2 + (ty + 7.2) * (ty + 7.2) / 3.8;
                if (ty < pugLip - .1 && td < 1.0)
                    return Math.Abs(tx - 0.8) < .24 && ty > -7.5 ? RGB(0xd9687e) : RGB(0xff8fa3);
            }
            return baseColor;
        }
        if (spec.Face == FaceKind.GidgetPom)
        {
            // Gidget's tiny dainty black button nose + sweet smile on her petite Pomeranian muzzle!
            if (tz > 16.5 && ax < 1.9 && ty > -4.0 && ty < -2.0)
            {
                if (ax * ax / 2.8 + (ty + 2.9) * (ty + 2.9) / 1.1 < 1.0) return RGB(0x221a22);
            }
            if (tz > 15.2 && ax < 3.4 && Math.Abs(ty + 4.8 + p.smile * .35 - .36 * (ax - 1.35) * (ax - 1.35)) < .44)
                return RGB(0x5c4450);
            return baseColor;
        }
        if (spec.Face == FaceKind.ChloeFatCat)
        {
            // Chloe's small pink cat nose + unamused deadpan "meh" cat mouth!
            if (tz > 12.0 && ty > -4.1 && ty < -2.1 && ax < (ty + 4.25) * .88 && ax < 1.75)
                return accCol;
            if (tz > 11.5 && ax < 3.4 && ty < -3.8 && ty > -7.2)
            {
                double mehMouth = -5.2 - .08 * ax * ax;
                if (Math.Abs(ty - mehMouth) < .46 && ax < 2.8) return RGB(0x566173);
            }
            return baseColor;
        }
        if (spec.Face == FaceKind.NormanGuinea)
        {
            // Norman's rosy pink rodent nose + 'w' mouth + two tiny white guinea-pig nibble teeth!
            if (tz > 16.2 && ax < 2.2 && ty > -3.8 && ty < -1.6)
            {
                if (ax * ax / 3.8 + (ty + 2.6) * (ty + 2.6) / 1.3 < 1.0) return accCol2;
            }
            if (tz > 15.0 && ax < 3.8 && ty < -3.4 && ty > -8.5)
            {
                double wM = -4.9 + .38 * (ax - 1.3) * (ax - 1.3);
                if (Math.Abs(ty - wM) < .46 && ax < 2.8) return RGB(0x6e524a);
                if (ax < 1.45 && ty < wM - .12 && ty > wM - 1.75)
                    return ax < .16 ? RGB(0x8c736d) : RGB(0xffffff);
            }
            return baseColor;
        }

        return baseColor;
    }

    // Authentic Nagano Chiikawa head markings (NO fake black helmet borders on Hachiware/Kurimanju, NO swim-cap on Furuhonya!)
    int MarkingsChiikawa(double tx, double ty, double tz)
    {
        double ax = Math.Abs(tx);
        if (coat == Characters.Hachiware)
        {
            // Canon Hachiware ("八"): inverted-V center white forehead peak parting two smooth sky-blue bangs!
            if (tz > -3.0)
            {
                double hachiSplit = 14.2 - ax * 0.46 + 1.15 * Math.Sin(Math.Min(1.0, ax / 16.5) * Math.PI);
                if (ty > hachiSplit && ax > Math.Max(0.0, (14.4 - ty) * 0.52))
                    return Blend(fur, stripe, Ease.Ramp(ty - hachiSplit, 0.0, 0.65));
                return fur;
            }
            double backCut = 8.4 - ax * 0.05;
            return ty > backCut ? Blend(fur, stripe, Ease.Ramp(ty - backCut, 0.0, 0.7)) : fur;
        }
        if (coat == Characters.Kurimanju)
        {
            // Canon Kurimanju: smooth 360° baked roasted-chestnut bun glaze dome (no black wire rim, no back bald patch!)
            double dome = 10.6 - 0.0052 * (tx * tx + tz * tz);
            if (ty > dome - 0.35)
                return Blend(fur, stripe, Ease.Ramp(ty - dome, -0.35, 0.65));
            return fur;
        }
        if (coat == Characters.Furuhonya)
        {
            // Delicate soft pastel-rose front bangs below her 3D coral-pink crab headband (back of skull stays soft pink fur!)
            if (tz > 4.5)
            {
                double bangs = 12.8 - 0.0065 * tx * tx;
                if (ty > bangs)
                    return Blend(fur, stripe, Ease.Ramp(ty - bangs, 0.0, 0.8) * 0.48);
            }
            return fur;
        }
        if (coat == Characters.Rakko)
        {
            // Canon Rakko: bright cream-white oval sea-otter muzzle framing his dark otter nose & mouth!
            if (tz > 9.5 && tx * tx / 46.0 + (ty + 3.6) * (ty + 3.6) / 23.0 < 1.0)
                return RGB(0xfffdf8);
            return fur;
        }
        if (coat == Characters.Momonga)
        {
            // Canon Momonga: soft powder-blue bridge shadow between the big pleading eyes!
            if (tz > 11.0)
            {
                double dBridge = tx * tx / 14.0 + (ty - 0.8) * (ty - 0.8) / 11.0;
                if (dBridge < 1.0) return Blend(fur, RGB(0xbde3fa), (1.0 - dBridge) * 0.85);
            }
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

        // 1. Official Nagano Eyebrows & Rakko's Forehead X-Scar (Kurimanju canonically has NO eyebrows!)
        if (coat == Characters.Rakko && tz > 9.0)
        {
            // Bold crisp 2-stroke intersecting warrior X-scar clearly visible even at small sizes!
            double sx = tx + 6.9, sy = ty - 9.8;
            double u1 = sx * .72 - sy * .69;
            double u2 = sx * .69 + sy * .72;
            if ((Math.Abs(u1) < .64 && Math.Abs(u2) < 3.35) || (Math.Abs(u2) < .64 && Math.Abs(u1) < 3.35))
                return ink;
            // Determined warrior brows
            if (ax > 2.6 && ax < 8.0)
            {
                double by = 5.2 + (ax - 2.6) * .28;
                if (Math.Abs(ty - by) < .68) return ink;
            }
        }
        else if (coat == Characters.Shisa && tz > 9.5)
        {
            // Heroic upward-angled Okinawan cloud eyebrows cleanly above the eyes!
            double bx = ax - 7.4;
            double by = ty - (7.6 + (ax - 7.4) * 0.28);
            double lobe1 = (bx + 1.8) * (bx + 1.8) / 5.4 + (by + .1) * (by + .1) / 3.2;
            double lobe2 = bx * bx / 5.0 + (by - .6) * (by - .6) / 3.2;
            double lobe3 = (bx - 1.8) * (bx - 1.8) / 5.4 + (by - .1) * (by - .1) / 3.2;
            double d = Math.Min(lobe1, Math.Min(lobe2, lobe3));
            if (d < 1.42)
                return d > .86 ? ink : Velvet(stripe, shade);
        }
        else if (coat == Characters.Usagi && tz > 9.5)
        {
            // Graceful long curved eyebrows ARCHED HIGH ABOVE the eyes (no more side-eye parentheses!)
            if (ax > 4.0 && ax < 10.6)
            {
                double browArc = 7.4 - 0.10 * (ax - 7.2) * (ax - 7.2);
                if (Math.Abs(ty - browArc) < 0.56) return ink;
            }
        }
        else if (coat == Characters.Furuhonya && tz > 10.5)
        {
            if (ax > 5.8 && ax < 9.6)
            {
                double bY = 6.6 - 0.08 * (ax - 7.6) * (ax - 7.6);
                if (Math.Abs(ty - bY) < .52) return ink;
            }
        }
        else if (coat == Characters.Momonga && tz > 10.5)
        {
            if (ax > 4.8 && ax < 7.4)
            {
                double bY = 7.2 - (ax - 4.8) * 0.16;
                if (Math.Abs(ty - bY) < .56) return ink;
            }
        }
        else if (coat == Characters.Chiikawa && tz > 10.5)
        {
            // Sweet shy slightly-slanted Chiikawa brows
            if (ax > 5.4 && ax < 9.2)
            {
                double bY = 6.7 - (ax - 5.4) * 0.12;
                if (Math.Abs(ty - bY) < .56) return ink;
            }
        }
        else if (coat == Characters.Hachiware && tz > 10.5)
        {
            if (ax > 5.4 && ax < 9.2 && Math.Abs(ty - 6.6) < .56)
                return ink;
        }

        // 2. Authentic Nagano Ink-Bead Eyes (rich dark ink + crisp upper white circle + delicate lower white dot!)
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
                    double g1 = (u + eyeSize * .24) * (u + eyeSize * .24) + (v - eyeSize * .28) * (v - eyeSize * .28);
                    double hiR = coat == Characters.Momonga ? .32 : (coat == Characters.Kurimanju || coat == Characters.Rakko) ? .25 : .28;
                    if (g1 < (eyeSize * hiR) * (eyeSize * hiR) * eyeOpen) return RGB(0xffffff);

                    // Lower white dot/crescent proportional to personality (Momonga big & starry; Kurimanju/Rakko/Usagi subtle!)
                    double loW = coat == Characters.Momonga ? .36 : (coat == Characters.Kurimanju || coat == Characters.Rakko || coat == Characters.Usagi) ? .16 : .26;
                    double loH = coat == Characters.Momonga ? .18 : .11;
                    double lc = u * u / (eyeRSq * loW) + (v + eyeSize * .46) * (v + eyeSize * .46) / (eyeRSq * loH);
                    if (lc < 1.0 && v < -eyeSize * .20) return RGB(0xfdf8f5);
                    return ink;
                }
            }
        }

        // 3. Rosy Pink Cheek Blush + 3 Crisp Finite Nagano Pen Hatch Strokes (///)!
        if (ty < -0.2 && ty > -7.8 && ax > 8.8 && ax < 19.6)
        {
            double cx = ax - 13.8, cy = ty + 3.6;
            double d = cx * cx / 18.5 + cy * cy / 6.0;
            if (d < 1.0)
            {
                double blushAmt = (coat == Characters.Kurimanju || coat == Characters.Rakko) ? .42 : .56;
                int blushed = Blend(baseColor, RGB(0xff9cb2), (blushAmt + .32 * p.blush) * (1.0 - .35 * d));
                // 3 discrete finite diagonal strokes k = -1, 0, +1 (never blurs into muddy bands!)
                double s = (tx - (tx > 0 ? 13.8 : -13.8)) * 0.88 - cy * 0.46;
                double t = (tx - (tx > 0 ? 13.8 : -13.8)) * 0.46 + cy * 0.88;
                if (Math.Abs(t) < 1.35)
                {
                    if (Math.Abs(s + 1.55) < 0.30 || Math.Abs(s) < 0.30 || Math.Abs(s - 1.55) < 0.30)
                        return Blend(blushed, ink, .72);
                }
                return blushed;
            }
        }

        // 4. Canonical Nagano Nose right above the 'w' mouth!
        if (tz > 11.0)
        {
            if (coat == Characters.Rakko)
            {
                // Rakko's prominent cute dark oval sea-otter nose!
                if (tx * tx / 2.75 + (ty + 2.05) * (ty + 2.05) / 1.25 < 1.0)
                    return ink;
            }
            else if (coat == Characters.Shisa)
            {
                if (tx * tx / 1.45 + (ty + 2.15) * (ty + 2.15) / 0.78 < 1.0)
                    return ink;
            }
            else
            {
                if (tx * tx / 0.72 + (ty + 2.25) * (ty + 2.25) / 0.52 < 1.0)
                    return ink;
            }
        }

        // 5. Mouth: open cheering oval (with tiny fangs on Hachiware/Furuhonya/Shisa!), or Nagano 'w' smile + curved bottom lip!
        if (p.mouth > .08 && ax < 5.4 && ty < -2.2)
        {
            double my = (ty + 5.6) / Math.Max(.35, p.mouth);
            double md = tx * tx / 12.5 + my * my / 11.5;
            if (md < 1.25)
            {
                if (md > .85) return ink;
                if ((coat == Characters.Hachiware || coat == Characters.Furuhonya || coat == Characters.Shisa) && my > .35 && Math.Abs(ax - 1.65) < .55)
                    return RGB(0xffffff);
                return my < -.15 ? RGB(0xff8fa3) : RGB(0x8e2f3d);
            }
        }
        if (p.mouth < .14 && ax < 4.0 && ty < -1.8 && ty > -7.2)
        {
            double wCurve = -4.05 - p.smile * .30 + .46 * (ax - 1.52) * (ax - 1.52);
            if (Math.Abs(ty - wCurve) < .54 && ax < 3.10)
                return ink;
            // Hachiware & Furuhonya tiny cute white fang peeking under one corner of 'w' smile!
            if ((coat == Characters.Hachiware || coat == Characters.Furuhonya) && tx > 1.05 && tx < 2.15 && ty < wCurve - .15 && ty > wCurve - 1.25)
                return RGB(0xffffff);

            double lipW = coat == Characters.Usagi ? 1.75 : 1.05;
            double lipY = -5.75 + .18 * ax * ax;
            if (ax < lipW && Math.Abs(ty - lipY) < .46)
                return ink;
        }

        return baseColor;
    }
}
