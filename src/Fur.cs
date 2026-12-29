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
    int coatVar;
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
        accCol3 = RGB(coat == Characters.Rakko ? 0x6b4528
                    : coat == Characters.Snowball ? 0xe596a6
                    : coat == Characters.Frostbun ? 0xf2faff
                    : (spec.AccColor2 != 0 ? spec.AccColor2 : spec.Mark));

        muzzle = RGB(coat == Characters.PawSilver ? 0xf3f4f5
                   : coat == Characters.Chloe ? 0x8b98ad
                   : coat == Characters.Duke ? 0xa06438
                   : coat == Characters.Buddy ? 0xd6843c
                   : coat == Characters.Mel ? 0x453530
                   : 0xffda9e);
        apricot = RGB(0xf48c45);
        peach = RGB(0xff918b);

        bool darkCoat = coat == Characters.PawBlack || coat == Characters.SantaPaws || coat == Characters.Buddy || coat == Characters.Duskclaw || coat == Characters.Penguin || coat == Characters.Tideguin;
        bool pureWhite = coat == Characters.PawWhite || coat == Characters.Chiikawa || coat == Characters.Hachiware || coat == Characters.Momonga || coat == Characters.Snowball || coat == Characters.Gidget || coat == Characters.Frostbun;
        lid = darkCoat ? (coat == Characters.Penguin ? RGB(0xfdfeff) : iris) : coat == Siamese ? RGB(0xa5dbfd) : spec.Face == FaceKind.Chiikawa ? RGB(spec.Pupil) : RGB(0x36222b);
        velvetHiK = coat == Characters.Buddy ? .54 : (coat == Characters.PawBlack || coat == Characters.SantaPaws) ? .56 : coat == Characters.Penguin ? .44 : coat == Characters.CoralCrab ? .36 : darkCoat ? .46 : pureWhite ? 0 : coat == Characters.Duke ? .30 : spec.Group == 4 ? .26 : .20;
        velvetLoK = coat == Characters.Buddy ? .14 : darkCoat ? .18 : pureWhite ? .24 : spec.Group == 4 ? .26 : .24;
        if (coat == Characters.PawBlack || coat == Characters.SantaPaws)
            shadeHi = RGB(0x52487a); // Silky moonlight-violet velvet highlight!

        coatVar = look.CoatVariant >= 0 && look.CoatVariant < Characters.CoatVariantCount ? look.CoatVariant : 0;
        if (coatVar != 0)
            ApplyCoatVariantPalette();

        if (look.HasCustomFur)
        {
            fur = RGB(look.CustomFurRgb);
            double luma = 0.299 * ((fur >> 16) & 255) + 0.587 * ((fur >> 8) & 255) + 0.114 * (fur & 255);
            shadeLo = Blend(fur, RGB(0x181426), luma > 160 ? 0.24 : 0.40);
            shadeHi = Blend(fur, RGB(0xfffaf2), luma < 90 ? 0.36 : 0.18);
            seam = luma < 72 ? Blend(fur, RGB(0x8e86aa), 0.45) : Blend(fur, RGB(0x221824), 0.48);
            velvetHiK = luma < 75 ? 0.46 : luma > 230 ? 0.04 : 0.22;
            velvetLoK = luma < 75 ? 0.18 : 0.26;
            if (coat == Characters.PawTabby || coat == Characters.PawOrange || coat == Characters.PawSilver || coat == Characters.RedPanda || coat == Characters.Capybara)
                stripe = luma < 90 ? Blend(fur, RGB(0xfff4e0), 0.32) : Blend(fur, RGB(0x241612), 0.42);
            if (coat == Characters.RedPanda)
                accCol2 = luma < 90 ? Blend(fur, RGB(0xfff4e0), 0.28) : Blend(fur, RGB(0x1f1424), 0.34);
            if (coat == Characters.CoralCrab)
                accCol = Blend(fur, shadeHi, 0.16);
            if (luma < 85 && look.OutlineStyle == 0)
                border = RGB(0xf6f6f3);
            if (luma < 72)
                lid = look.HasCustomEye ? RGB(look.CustomEyeRgb) : iris;
        }
        if (look.HasCustomEye)
        {
            iris = RGB(look.CustomEyeRgb);
            if (darkCoat) lid = iris;
        }
        if (look.HasCustomMark)
            ApplyCustomMarkPalette();

        bool isChiikawa = spec.Face == FaceKind.Chiikawa;
        bool isSnowball = spec.Face == FaceKind.Snowball;
        if (isChiikawa)
        {
            double baseEye = coat == Characters.Momonga ? 5.10
                           : coat == Characters.Kurimanju ? 3.60
                           : (coat == Characters.Usagi || coat == Characters.Rakko) ? 3.72
                           : 4.18;
            eyeSize = baseEye + .16 * p.spark;
        }
        else if (isSnowball)
        {
            // Authentic Illumination big vertical egg-oval eyes (large gleaming sclera + sky-blue iris!)
            eyeSize = 7.60 + .14 * p.spark;
        }
        else if (spec.Face == FaceKind.MaxTerrier)
        {
            eyeSize = 3.90 + .12 * p.spark;
        }
        else if (spec.Face == FaceKind.DukeShaggy)
        {
            eyeSize = 3.85 + .10 * p.spark;
        }
        else if (spec.Face == FaceKind.GidgetPom)
        {
            eyeSize = 5.65 + .14 * p.spark;
        }
        else if (spec.Face == FaceKind.ChloeFatCat)
        {
            eyeSize = 4.10 + .08 * p.spark;
        }
        else if (spec.Face == FaceKind.MelPug)
        {
            // Mel (1:1 Mel_tranparent.png!): TINY close-set wide-eyed goofy marble eyes very high on his forehead!
            eyeSize = 3.50 + .10 * p.spark;
        }
        else if (spec.Face == FaceKind.BuddyDachshund)
        {
            // Buddy (1:1 BuddySmiling.webp!): TINY close-set cool sarcastic half-closed eyes high on his sleek head!
            eyeSize = 3.35 + .08 * p.spark;
        }
        else if (spec.Face == FaceKind.NormanGuinea)
        {
            // Norman (1:1 Norman_transparent.png!): TINY close-set startled eyes very high near top crown!
            eyeSize = 3.40 + .10 * p.spark;
        }
        else if (spec.Face == FaceKind.RedPanda)
        {
            eyeSize = 4.65 + .18 * p.spark;
        }
        else if (spec.Face == FaceKind.Crab)
        {
            eyeSize = 4.25 + .12 * p.spark;
        }
        else if (spec.Face == FaceKind.Capybara)
        {
            eyeSize = 3.25 + .10 * p.spark;
        }
        else if (spec.Face == FaceKind.Penguin)
        {
            eyeSize = 4.20 + .14 * p.spark;
        }
        else if (spec.Costume != CostumeKind.None)
        {
            // Expressive heroic comic-book lens scale!
            eyeSize = 5.65 + .22 * p.spark;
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
        double baseEyeY = isChiikawa ? 2.35
                        : isSnowball ? 4.45
                        : spec.Face == FaceKind.MaxTerrier ? 7.60
                        : spec.Face == FaceKind.DukeShaggy ? 10.20
                        : spec.Face == FaceKind.GidgetPom ? 8.80
                        : spec.Face == FaceKind.ChloeFatCat ? 4.20
                        : spec.Face == FaceKind.MelPug ? 8.80
                        : spec.Face == FaceKind.BuddyDachshund ? 7.40
                        : spec.Face == FaceKind.NormanGuinea ? 9.80
                        : spec.Face == FaceKind.RedPanda ? 2.60
                        : spec.Face == FaceKind.Capybara ? 6.20
                        : spec.Face == FaceKind.Penguin ? 3.20
                        : 1.94;
        double eyeY = baseEyeY + Ease.Bound(p.gazeY, -1, 1) * 1.38;
        double headRx, headRy, headRz;
        HeadDims(out headRx, out headRy, out headRz);
        double eyeSpread = isChiikawa ? (coat == Characters.Usagi ? .345 : coat == Characters.Momonga ? .405 : .375)
                         : isSnowball ? .335
                         : spec.Face == FaceKind.MaxTerrier ? .395
                         : spec.Face == FaceKind.DukeShaggy ? .235
                         : spec.Face == FaceKind.GidgetPom ? .258
                         : spec.Face == FaceKind.ChloeFatCat ? .355
                         : spec.Face == FaceKind.MelPug ? .22
                         : spec.Face == FaceKind.BuddyDachshund ? .36
                         : spec.Face == FaceKind.NormanGuinea ? .255
                         : spec.Face == FaceKind.RedPanda ? .435
                         : spec.Face == FaceKind.Capybara ? .495
                         : spec.Face == FaceKind.Penguin ? .415
                         : spec.Costume != CostumeKind.None ? .455
                         : .485;
        if (spec.Ears == EarKind.CrabEyeStalk)
        {
            // Exact 3D eyeball globe centers shared by Cat.Ears(), Fur.Pigment(Ear), and Accents.DrawScholarGlasses()!
            double wigL = Math.Sin(beat * 2.8 + 1.0) * 0.42;
            double wigR = Math.Sin(beat * 2.8 - 1.0) * 0.42;
            leftEye  = new V( 8.6 + Math.Sin(p.spreadL) * 2.2 + wigL, 11.6 + 13.4 * Math.Cos(p.earL * .45), 10.6 - Math.Sin(p.earL) * 2.2);
            rightEye = new V(-8.6 - Math.Sin(p.spreadR) * 2.2 + wigR, 11.6 + 13.4 * Math.Cos(p.earR * .45), 10.6 - Math.Sin(p.earR) * 2.2);
        }
        else
        {
            double h = Math.Sqrt(Math.Max(.1, 1 - eyeY * eyeY / (headRy * headRy)));
            leftEye = new V(headRx * h * Math.Sin(eyeSpread + turn), eyeY, headRz * h * Math.Cos(eyeSpread + turn));
            rightEye = new V(headRx * h * Math.Sin(turn - eyeSpread), eyeY, headRz * h * Math.Cos(turn - eyeSpread));
        }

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
                coat == Characters.Mel || coat == Characters.Norman ||
                coat == Characters.CoralCrab || coat == Characters.Capybara || coat == Characters.Penguin)
            {
                tailBase[j] = fur;
            }
            else if (coat == Characters.RedFox)
            {
                // RedFox: fiery fox-orange plume with crisp fluffy cream-white tip!
                tailBase[j] = f > .64 ? RGB(0xfffbf4) : fur;
            }
            else if (spec.Tail == TailKind.RingedPlume)
            {
                // RedPanda & Bloompan: thick alternating cinnamon-rust & warm cream ringed tail with dark chocolate tip!
                int darkTip = coat == Characters.Bloompan ? RGB(0x2e1a14) : stripe;
                tailBase[j] = f > .87 ? darkTip : (((int)(f * 9.0) % 2 == 1) ? RGB(0xfce2bc) : fur);
            }
            else if (coat == Characters.GoldenDog)
            {
                // GoldenDog: warm honey-gold feathery tail lightening gently to cream at tip!
                tailBase[j] = Blend(fur, accCol, Ease.Ramp(f, .52, 1.0) * .45);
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
                if (coat == Characters.Emberfox)
                    tailBase[j] = f > .68 ? RGB(0xffffff) : fur;
                else if (coat == Characters.Galewolf)
                    tailBase[j] = f > .72 ? Blend(stripe, accCol, Ease.Ramp(f, .72, 1.0) * 0.55) : fur;
                else if (coat == Characters.Solalion)
                    tailBase[j] = f > .74 ? Blend(accCol, accCol2, Ease.Ramp(f, .78, .98)) : fur;
                else if (coat == Characters.Pulsechip)
                    tailBase[j] = f < .46
                        ? Blend(stripe, accCol, Ease.Ramp(f, .06, .46))
                        : Blend(accCol, accCol2, Ease.Ramp(f, .46, .95));
                else
                    tailBase[j] = fur;
            }
            else if (coat == Characters.Hachiware)
            {
                tailBase[j] = f > .22 ? stripe : fur;
            }
            else if (coat == Characters.Momonga)
            {
                tailBase[j] = Blend(RGB(0x98d6f8), RGB(0xd2f0ff), Ease.Ramp(f, .08, .88));
            }
            else if (coat == Characters.Shisa || coat == Characters.Rakko)
            {
                tailBase[j] = stripe;
            }
            else if (coat == Characters.Max)
            {
                // Max: rich ginger-chestnut base with snowy white tip (1:1 Max.png!)
                tailBase[j] = f < .62 ? stripe : fur;
            }
            else if (coat == Characters.Chloe)
            {
                // Chloe (1:1 Chloe_transparent.png!): 100% SOLID smooth velvety Russian-Blue grey tail (ZERO tabby rings!)
                tailBase[j] = fur;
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
        if (coatVar != 0 || look.HasCustomMark)
            ApplyCoatVariantTail();
        for (int leg = 0; leg < 4; leg++) legSole[leg] = -pawAxes[leg].up.z;
    }

    static bool IsOtherClassicCat(int id)
    {
        return id == Characters.PawBlack || id == Characters.PawOrange ||
               id == Characters.PawCalico || id == Characters.PawSilver ||
               id == Characters.PawTabby || id == Characters.SantaPaws;
    }

    static double ColorLuma(int argb)
    {
        return 0.299 * ((argb >> 16) & 255) + 0.587 * ((argb >> 8) & 255) + 0.114 * (argb & 255);
    }

    void ApplyCoatVariantPalette()
    {
        // Group 0: Classic 8 Cats
        if (coat == Siamese)
        {
            if (coatVar == 1)
            {
                // Lynx Point Siamese: luminous light cream base + silver-slate tabby points + crisp bright whisker pads
                fur = RGB(0xf7f1e6);
                stripe = RGB(0x5c6270);
                muzzle = RGB(0xfdfaf4);
                shadeLo = RGB(0xd2ccbf);
                shadeHi = RGB(0xffffff);
                seam = RGB(0x5e6472);
                border = RGB(0x7a8090);
                lid = RGB(0x88c8f5);
            }
            else
            {
                // Star Point Siamese: frosty alabaster-pearl coat + elegant lilac-grey points + snow forehead star
                fur = RGB(0xf9f5fb);
                stripe = RGB(0x86759a);
                muzzle = RGB(0xfcf9fe);
                shadeLo = RGB(0xd5cbe0);
                shadeHi = RGB(0xffffff);
                seam = RGB(0x6c5d80);
                border = RGB(0x7d7091);
                lid = RGB(0xa8c8ff);
            }
            return;
        }
        if (coat == Characters.PawWhite)
        {
            if (coatVar == 1)
            {
                // Pure Snow White: spotless pearlescent white (heart removed, front-paw AO preserved)
                fur = RGB(0xfcfdff);
                shadeLo = RGB(0xcfd6ea);
                shadeHi = RGB(0xffffff);
                seam = RGB(0x747b92);
                border = RGB(0x7c839c);
                peach = RGB(0xffb4c0);
                iris = RGB(0x46c4d8);
            }
            else
            {
                // Turkish Van: pristine warm-white body with warm amber-peach ear & tail patches
                fur = RGB(0xfffdf9);
                apricot = RGB(0xf28d46);
                stripe = RGB(0xd46a28);
                shadeLo = RGB(0xded5cc);
                shadeHi = RGB(0xffffff);
                seam = RGB(0x7c6c65);
                border = RGB(0x88766e);
                iris = RGB(0x45b8c8);
            }
            return;
        }
        if (IsOtherClassicCat(coat))
        {
            if (coatVar == 1)
            {
                // Tuxedo / White Socks & Chest Bib
                if (coat == Characters.PawBlack || coat == Characters.SantaPaws)
                {
                    fur = RGB(0x1b1a28);
                    stripe = RGB(0xfbfaf6);
                    shadeHi = RGB(0x524c7a);
                }
                else if (coat == Characters.PawCalico)
                {
                    fur = RGB(0xfff7ea);
                    apricot = RGB(0xeb7e34);
                    stripe = RGB(0x2c2533);
                }
            }
            else
            {
                // Blaze Forehead Star & Dorsal Tabby Saddle
                if (coat == Characters.PawBlack || coat == Characters.SantaPaws)
                {
                    fur = RGB(0x232236);
                    stripe = RGB(0x7d82a3);
                    shadeLo = RGB(0x100f1c);
                    shadeHi = RGB(0x64628f);
                    seam = RGB(0x4e4b6b);
                    border = RGB(0xf6f6f3);
                }
                else if (coat == Characters.PawOrange)
                {
                    fur = RGB(0xf2822d);
                    stripe = RGB(0x8f3812);
                    shadeLo = RGB(0xb84c18);
                    shadeHi = RGB(0xffe2b5);
                }
                else if (coat == Characters.PawCalico)
                {
                    fur = RGB(0xfcf0d8);
                    apricot = RGB(0xe66f28);
                    stripe = RGB(0x2c2230);
                }
                else if (coat == Characters.PawSilver)
                {
                    fur = RGB(0xd6dee8);
                    stripe = RGB(0x343c4d);
                    shadeLo = RGB(0x8c97ab);
                }
                else if (coat == Characters.PawTabby)
                {
                    fur = RGB(0xc99a67);
                    stripe = RGB(0x3c2218);
                    shadeLo = RGB(0x8a5e3a);
                }
            }
            return;
        }

        // Group 4: 6 Wild 3D Animals (1 = Winter / Snow, 2 = Sunset / Deep Natural)
        if (spec.Group == 4)
        {
            if (coat == Characters.RedFox)
            {
                if (coatVar == 1)
                {
                    // Arctic Fox: silvery snow-white winter coat + soft ice-grey paws & dorsal frost
                    fur = RGB(0xf1f5fb);
                    stripe = RGB(0x8f9db5);
                    accCol = RGB(0xffffff);
                    accCol2 = RGB(0x8f9db5);
                    iris = RGB(0x5ebdf0);
                    shadeLo = RGB(0xc0cde0);
                    shadeHi = RGB(0xffffff);
                    seam = RGB(0x6c7a91);
                    border = RGB(0x7c8aa3);
                    velvetHiK = 0.08;
                    velvetLoK = 0.24;
                }
                else
                {
                    // Cross Fox: toasted russet-gold coat + iconic dark charcoal dorsal cross & stockings
                    fur = RGB(0xc96b30);
                    stripe = RGB(0x221a1c);
                    accCol = RGB(0xf2e4d0);
                    accCol2 = RGB(0x221a1c);
                    iris = RGB(0xf7aa28);
                    shadeLo = RGB(0x873b14);
                    shadeHi = RGB(0xeb985c);
                    seam = RGB(0x542410);
                    border = RGB(0xf6f6f3);
                }
            }
            else if (coat == Characters.RedPanda)
            {
                if (coatVar == 1)
                {
                    // Cream-Snow Winter Red Panda
                    fur = RGB(0xebd6bc);
                    stripe = RGB(0x75594c);
                    accCol = RGB(0xffffff);
                    accCol2 = RGB(0xbd8d6b);
                    shadeLo = RGB(0xc6ad90);
                    shadeHi = RGB(0xfffdf8);
                    seam = RGB(0x7a6052);
                    border = RGB(0x856d60);
                    velvetHiK = 0.14;
                }
                else
                {
                    // Deep Chestnut Autumn Red Panda
                    fur = RGB(0x8c2a1b);
                    stripe = RGB(0x1c1110);
                    accCol = RGB(0xfcecd8);
                    accCol2 = RGB(0x59180f);
                    shadeLo = RGB(0x54170e);
                    shadeHi = RGB(0xc45436);
                    seam = RGB(0x3a130d);
                    border = RGB(0xf6f6f3);
                }
            }
            else if (coat == Characters.CoralCrab)
            {
                if (coatVar == 1)
                {
                    // Sea-Pearl Turquoise Crab
                    fur = RGB(0x39b6c4);
                    stripe = RGB(0xebfcff);
                    accCol = RGB(0x2899a8);
                    accCol2 = RGB(0xbbf5fa);
                    shadeLo = RGB(0x1b6f7d);
                    shadeHi = RGB(0x9ff2f8);
                    seam = RGB(0x185561);
                    border = RGB(0x567e8a);
                }
                else
                {
                    // Deep Crimson Coral Crab with Burnished Gold Trim
                    fur = RGB(0x9e1b2a);
                    stripe = RGB(0xffe0a3);
                    accCol = RGB(0xb82433);
                    accCol2 = RGB(0xf7c242);
                    shadeLo = RGB(0x610d17);
                    shadeHi = RGB(0xe04858);
                    seam = RGB(0x4f0c14);
                    border = RGB(0xf6f6f3);
                }
            }
            else if (coat == Characters.GoldenDog)
            {
                if (coatVar == 1)
                {
                    // Platinum Cream Golden Retriever
                    fur = RGB(0xf5e8cf);
                    stripe = RGB(0xd4bc92);
                    accCol = RGB(0xfffdf6);
                    accCol2 = RGB(0xdfd0b2);
                    shadeLo = RGB(0xcfbba0);
                    shadeHi = RGB(0xffffff);
                    seam = RGB(0x8a7962);
                    border = RGB(0x877b6a);
                    velvetHiK = 0.10;
                }
                else
                {
                    // Mahogany Field Golden Retriever
                    fur = RGB(0xb85822);
                    stripe = RGB(0x7a3210);
                    accCol = RGB(0xe69e58);
                    accCol2 = RGB(0x994218);
                    shadeLo = RGB(0x7a3510);
                    shadeHi = RGB(0xe88e50);
                    seam = RGB(0x57240b);
                    border = RGB(0xf6f6f3);
                }
            }
            else if (coat == Characters.Capybara)
            {
                if (coatVar == 1)
                {
                    // Bright Honey Capybara + Lemon Yuzu
                    fur = RGB(0xd1a264);
                    stripe = RGB(0x8f6234);
                    accCol = RGB(0xffd84a);
                    accCol2 = RGB(0x5ac458);
                    shadeLo = RGB(0x9e7442);
                    shadeHi = RGB(0xf4d4a0);
                    seam = RGB(0x6e4c27);
                    border = RGB(0x7a5c3b);
                }
                else
                {
                    // Dark Espresso-Chocolate Capybara + Tangerine Yuzu
                    fur = RGB(0x5c3a26);
                    stripe = RGB(0x2e1b11);
                    accCol = RGB(0xff8a24);
                    accCol2 = RGB(0x2e8f3b);
                    shadeLo = RGB(0x362014);
                    shadeHi = RGB(0x8f6043);
                    seam = RGB(0x26150d);
                    border = RGB(0xf6f6f3);
                }
            }
            else if (coat == Characters.Penguin)
            {
                if (coatVar == 1)
                {
                    // Arctic Silver-Neck Penguin
                    fur = RGB(0x566c8c);
                    stripe = RGB(0xf8fbff);
                    accCol = RGB(0xf0a054);
                    accCol2 = RGB(0xdceeff);
                    shadeLo = RGB(0x364864);
                    shadeHi = RGB(0xa2bee6);
                    seam = RGB(0x2a3a52);
                    border = RGB(0xf6f6f3);
                }
                else
                {
                    // Royal Midnight-Blue & Burnished Gold Penguin
                    fur = RGB(0x131d3a);
                    stripe = RGB(0xfffdf5);
                    accCol = RGB(0xff7d1a);
                    accCol2 = RGB(0xffc924);
                    shadeLo = RGB(0x090f24);
                    shadeHi = RGB(0x364d88);
                    seam = RGB(0x1e2c52);
                    border = RGB(0xf6f6f3);
                }
            }
            return;
        }

        // Group 1: 8 Chiikawa Characters (1 = Pastel / Moonlight, 2 = Golden / Rich Contrast)
        if (spec.Group == 1)
        {
            if (coatVar == 1)
            {
                switch (coat)
                {
                    case Characters.Chiikawa:
                        fur = RGB(0xffedf4); shadeLo = RGB(0xe8c7d5); accCol = RGB(0xff8ab4); border = RGB(0x543c47); break;
                    case Characters.Hachiware:
                        fur = RGB(0xfaf8ff); stripe = RGB(0x9b92e8); accCol = stripe; shadeLo = RGB(0xdad4f2); seam = RGB(0x564e82); border = RGB(0x463f6e); break;
                    case Characters.Usagi:
                        fur = RGB(0xf1f7d4); stripe = RGB(0xfffefa); shadeLo = RGB(0xd0deb0); accCol = RGB(0xff9ec8); break;
                    case Characters.Momonga:
                        fur = RGB(0xf8f6ff); stripe = RGB(0xb8a4f8); accCol = RGB(0xd8ccff); accCol2 = stripe; shadeLo = RGB(0xd8d2f0); break;
                    case Characters.Rakko:
                        fur = RGB(0xf5eef8); stripe = RGB(0x5c4a66); shadeLo = RGB(0xd8cce0); accCol = RGB(0xffffff); accCol2 = RGB(0xb8a0f0); accCol3 = RGB(0x6e597a); break;
                    case Characters.Kurimanju:
                        fur = RGB(0xfcf2e8); stripe = RGB(0xa87690); accCol = stripe; shadeLo = RGB(0xe0cbd4); break;
                    case Characters.Shisa:
                        fur = RGB(0xfff4ea); stripe = RGB(0xf29eb4); accCol = stripe; accCol2 = RGB(0xdc7c98); shadeLo = RGB(0xe8d0d4); break;
                    case Characters.Furuhonya:
                        fur = RGB(0xf4ecff); stripe = RGB(0xc28ef0); accCol = stripe; accCol2 = RGB(0x9f68d6); shadeLo = RGB(0xdac8f0); break;
                }
            }
            else
            {
                switch (coat)
                {
                    case Characters.Chiikawa:
                        fur = RGB(0xfff0c8); shadeLo = RGB(0xdeb874); seam = RGB(0x6b4b24); border = RGB(0x52391c); accCol = RGB(0xf59e38); break;
                    case Characters.Hachiware:
                        fur = RGB(0xfff9ea); stripe = RGB(0x26599e); accCol = stripe; shadeLo = RGB(0xd4dcef); seam = RGB(0x1c3d6e); border = RGB(0x1c3252); break;
                    case Characters.Usagi:
                        fur = RGB(0xffd86b); stripe = RGB(0xfff7dc); shadeLo = RGB(0xd69d2c); seam = RGB(0x6b4714); border = RGB(0x54360e); accCol = RGB(0xf26b8a); break;
                    case Characters.Momonga:
                        fur = RGB(0xfffaf0); stripe = RGB(0x2b8ec9); accCol = RGB(0x7bc8f6); accCol2 = stripe; shadeLo = RGB(0xc8deee); break;
                    case Characters.Rakko:
                        fur = RGB(0xecd098); stripe = RGB(0x261712); shadeLo = RGB(0xc49f60); accCol = RGB(0xfff8e6); accCol2 = RGB(0xffbe24); accCol3 = RGB(0x5e3418); break;
                    case Characters.Kurimanju:
                        fur = RGB(0xf7dca0); stripe = RGB(0x6e3514); accCol = stripe; shadeLo = RGB(0xcfa462); break;
                    case Characters.Shisa:
                        fur = RGB(0xffe4a8); stripe = RGB(0xd94b1e); accCol = stripe; accCol2 = RGB(0xa82e10); shadeLo = RGB(0xd4a462); break;
                    case Characters.Furuhonya:
                        fur = RGB(0xffe6e0); stripe = RGB(0xd13b64); accCol = stripe; accCol2 = RGB(0x9e1f45); shadeLo = RGB(0xdcb4be); break;
                }
            }
            return;
        }

        // Group 2: 8 The Secret Life of Pets Characters (1 = Pastel / Moonlight, 2 = Golden / Rich Contrast)
        if (spec.Group == 2)
        {
            if (coatVar == 1)
            {
                switch (coat)
                {
                    case Characters.Snowball:
                        fur = RGB(0xf5f4ff); shadeLo = RGB(0xbec0e2); accCol = RGB(0x5ec7d4); accCol2 = RGB(0x7ae2b8); accCol3 = RGB(0xd8a8e0); seam = RGB(0x888ab2); border = RGB(0x8486ad); break;
                    case Characters.Max:
                        fur = RGB(0xfffdf8); stripe = RGB(0xd89d72); shadeLo = RGB(0xdad2ca); accCol = RGB(0x5ec4e8); accCol2 = RGB(0xffe07d); break;
                    case Characters.Duke:
                        fur = RGB(0xa68b76); stripe = RGB(0x705948); muzzle = RGB(0xc9b29d); shadeLo = RGB(0x6b5647); shadeHi = RGB(0xd8c6b6); accCol = RGB(0x45536b); accCol2 = RGB(0xe8d59a); break;
                    case Characters.Gidget:
                        fur = RGB(0xfff7fc); shadeLo = RGB(0xdccce0); accCol = RGB(0xc28af0); accCol2 = RGB(0x9a62cc); seam = RGB(0x9282a8); border = RGB(0x8d7da4); break;
                    case Characters.Chloe:
                        fur = RGB(0xa8afc4); stripe = RGB(0x848ca6); muzzle = RGB(0xc4cadb); shadeLo = RGB(0x7a829c); shadeHi = RGB(0xd8def0); accCol = RGB(0xe6b4c8); break;
                    case Characters.Mel:
                        fur = RGB(0xf5e8d4); stripe = RGB(0x7a655e); muzzle = stripe; shadeLo = RGB(0xd0bfa8); shadeHi = RGB(0xfffaf2); accCol = RGB(0x629ad6); break;
                    case Characters.Buddy:
                        fur = RGB(0x444558); stripe = RGB(0xecd09e); muzzle = stripe; shadeLo = RGB(0x2a2b3a); shadeHi = RGB(0x7c7e9c); accCol = RGB(0x8d84e8); break;
                    case Characters.Norman:
                        fur = RGB(0xfffcf8); stripe = RGB(0xf2a874); accCol = RGB(0x5c5362); accCol2 = RGB(0xfcb8c6); shadeLo = RGB(0xdcd4d2); break;
                }
            }
            else
            {
                switch (coat)
                {
                    case Characters.Snowball:
                        fur = RGB(0xfff5dc); shadeLo = RGB(0xd4bc8e); accCol = RGB(0xffa812); accCol2 = RGB(0x28b866); accCol3 = RGB(0xe88a96); seam = RGB(0x968262); border = RGB(0x8a7656); break;
                    case Characters.Max:
                        fur = RGB(0xfff7e8); stripe = RGB(0x8a3210); shadeLo = RGB(0xd2bfa8); accCol = RGB(0xd9363e); accCol2 = RGB(0xffc824); break;
                    case Characters.Duke:
                        fur = RGB(0x5c2e14); stripe = RGB(0x2d1407); muzzle = RGB(0x995826); shadeLo = RGB(0x2b1206); shadeHi = RGB(0xc47e42); accCol = RGB(0x8f1d24); accCol2 = RGB(0xffcf33); border = RGB(0xf6f6f3); break;
                    case Characters.Gidget:
                        fur = RGB(0xfff3d8); shadeLo = RGB(0xd6be94); accCol = RGB(0xe62e7a); accCol2 = RGB(0xffb824); seam = RGB(0x96805e); border = RGB(0x8d7756); break;
                    case Characters.Chloe:
                        fur = RGB(0x454f66); stripe = RGB(0x2e364a); muzzle = RGB(0x626f8a); shadeLo = RGB(0x252c3d); shadeHi = RGB(0x7c8aa8); accCol = RGB(0xf08ca4); border = RGB(0xf6f6f3); velvetHiK = 0.36; break;
                    case Characters.Mel:
                        fur = RGB(0xdba968); stripe = RGB(0x261a16); muzzle = stripe; shadeLo = RGB(0xa87a3e); shadeHi = RGB(0xf7d8a4); accCol = RGB(0xb83828); break;
                    case Characters.Buddy:
                        fur = RGB(0x100e16); stripe = RGB(0xf09226); muzzle = stripe; shadeLo = RGB(0x06050a); shadeHi = RGB(0x4c4266); accCol = RGB(0xd9382e); accCol2 = RGB(0xffcf36); break;
                    case Characters.Norman:
                        fur = RGB(0xfff8ec); stripe = RGB(0xd95f14); accCol = RGB(0x141012); accCol2 = RGB(0xf794a8); shadeLo = RGB(0xd4c2b2); break;
                }
            }
            return;
        }

        // Group 3: 12 Superheroes (1 = Moonlight / Pastel Suit, 2 = Golden Prestige / Rich Contrast Suit)
        if (spec.Group == 3)
        {
            if (coatVar == 1)
            {
                switch (coat)
                {
                    case Characters.Voltpaw:   fur = RGB(0xfff2d8); stripe = RGB(0x6f68c9); accCol = RGB(0x8cd4ff); accCol2 = RGB(0xffe066); break;
                    case Characters.Emberfox:  fur = RGB(0xf5a06e); stripe = RGB(0x525a75); accCol = RGB(0xff8a7a); accCol2 = RGB(0xffd078); break;
                    case Characters.Frostbun:  fur = RGB(0xffffff); stripe = RGB(0x6cc4d9); accCol = RGB(0xb8e6ff); accCol2 = RGB(0xe8d4ff); accCol3 = RGB(0xf4fbff); break;
                    case Characters.Bouldor:   fur = RGB(0xc99c7c); stripe = RGB(0x58a88c); accCol = RGB(0xf2b078); accCol2 = RGB(0xffe296); break;
                    case Characters.Duskclaw:  fur = RGB(0xc4c2d8); stripe = RGB(0x4c4478); accCol = RGB(0x9c86f0); accCol2 = RGB(0x9ef5d0); break;
                    case Characters.Novahound: fur = RGB(0xfff9f0); stripe = RGB(0x4eaec4); accCol = RGB(0xff9ec4); accCol2 = RGB(0xffe588); break;
                    case Characters.Tideguin:  fur = RGB(0x4e75a8); stripe = RGB(0x4ba8d8); accCol = RGB(0x8ef5ff); accCol2 = RGB(0xffc078); break;
                    case Characters.Bloompan:  fur = RGB(0xe89468); stripe = RGB(0x62bd8c); accCol = RGB(0xffa6cc); accCol2 = RGB(0xc8f5a2); break;
                    case Characters.Galewolf:  fur = RGB(0xf5f9ff); stripe = RGB(0x4e96a8); accCol = RGB(0x7ef2cc); accCol2 = RGB(0xe0fff6); break;
                    case Characters.Solalion:  fur = RGB(0xfff0c4); stripe = RGB(0xd96c82); accCol = RGB(0xffd266); accCol2 = RGB(0xfff7c8); break;
                    case Characters.Pulsechip: fur = RGB(0xfff0e0); stripe = RGB(0x5a5096); accCol = RGB(0xff82be); accCol2 = RGB(0x7ef2ff); break;
                    case Characters.Prismbara: fur = RGB(0xc9a482); stripe = RGB(0x8c68c9); accCol = RGB(0xdfa6ff); accCol2 = RGB(0x9ef5ff); break;
                }
            }
            else
            {
                switch (coat)
                {
                    case Characters.Voltpaw:   fur = RGB(0xffd06e); stripe = RGB(0x1b1636); accCol = RGB(0xffbe14); accCol2 = RGB(0xfff08a); break;
                    case Characters.Emberfox:  fur = RGB(0xd9461a); stripe = RGB(0x16141c); accCol = RGB(0xff9d1a); accCol2 = RGB(0xffe052); break;
                    case Characters.Frostbun:  fur = RGB(0xffffff); stripe = RGB(0x154082); accCol = RGB(0xffca3a); accCol2 = RGB(0x9ce8ff); accCol3 = RGB(0xfff7db); break;
                    case Characters.Bouldor:   fur = RGB(0x8f5632); stripe = RGB(0x124734); accCol = RGB(0xffb824); accCol2 = RGB(0xffe680); break;
                    case Characters.Duskclaw:  fur = RGB(0x5e5870); stripe = RGB(0x100d1a); accCol = RGB(0xf2b528); accCol2 = RGB(0x54e8a0); break;
                    case Characters.Novahound: fur = RGB(0xfff0cc); stripe = RGB(0x0a4a54); accCol = RGB(0xffc41f); accCol2 = RGB(0xf2467c); break;
                    case Characters.Tideguin:  fur = RGB(0x0e2046); stripe = RGB(0x103278); accCol = RGB(0xffc224); accCol2 = RGB(0x00e5ff); break;
                    case Characters.Bloompan:  fur = RGB(0xb53c1a); stripe = RGB(0x0e5c34); accCol = RGB(0xffbd2e); accCol2 = RGB(0xff5e9c); break;
                    case Characters.Galewolf:  fur = RGB(0xdce6f2); stripe = RGB(0x112d38); accCol = RGB(0xffc62e); accCol2 = RGB(0x4ef5c0); break;
                    case Characters.Solalion:  fur = RGB(0xffcf64); stripe = RGB(0x7a1020); accCol = RGB(0xffc800); accCol2 = RGB(0xfff8b8); break;
                    case Characters.Pulsechip: fur = RGB(0xf5cc9e); stripe = RGB(0x120e28); accCol = RGB(0xffbe1f); accCol2 = RGB(0xff2e88); break;
                    case Characters.Prismbara: fur = RGB(0x784e32); stripe = RGB(0x2e1458); accCol = RGB(0xffc226); accCol2 = RGB(0xd478ff); break;
                }
            }
            double suitLuma = ColorLuma(stripe);
            seam = suitLuma < 80 ? Blend(stripe, RGB(0x9a92ba), 0.36) : Blend(stripe, RGB(0x181426), 0.42);
            shadeLo = Blend(stripe, RGB(0x120f1e), suitLuma > 140 ? 0.30 : 0.44);
            shadeHi = Blend(fur, RGB(0xfffcf4), 0.24);
            if (suitLuma < 85 && look.OutlineStyle == 0)
                border = RGB(0xfafaf7);
        }
    }

    void ApplyCustomMarkPalette()
    {
        int markCol = RGB(look.CustomMarkRgb);
        double markLuma = ColorLuma(markCol);
        stripe = markCol;

        if (spec.Costume != CostumeKind.None)
        {
            // Superhero suit/mask takes CustomMarkRgb; harmonize seam & outline for readability on light/dark desktops
            seam = markLuma < 75 ? Blend(markCol, RGB(0x968eb8), 0.42) : Blend(markCol, RGB(0x1a1526), 0.44);
            if (markLuma < 85 && look.OutlineStyle == 0)
                border = RGB(0xfafaf7);
            return;
        }

        if (coat == Characters.SantaPaws)
        {
            accCol = markCol;
            peach = Blend(markCol, RGB(0xffd6dc), 0.40);
        }
        else if (coat == Characters.PawBlack)
        {
            peach = Blend(markCol, RGB(0xffe0e6), 0.32);
        }
        else if (coat == Characters.PawWhite)
        {
            apricot = markCol;
            peach = Blend(markCol, RGB(0xffe0e6), 0.38);
        }
        else if (coat == Characters.PawCalico)
        {
            apricot = Blend(apricot, markCol, 0.25);
        }
        else if (coat == Characters.Chiikawa || coat == Characters.Usagi)
        {
            accCol = markCol;
        }
        else if (coat == Characters.Hachiware || coat == Characters.Kurimanju)
        {
            accCol = markCol;
        }
        else if (coat == Characters.Momonga)
        {
            accCol = Blend(markCol, RGB(0xffffff), 0.32);
            accCol2 = markCol;
        }
        else if (coat == Characters.Shisa || coat == Characters.Furuhonya)
        {
            accCol = markCol;
            accCol2 = Blend(markCol, RGB(0x201218), markLuma > 130 ? 0.22 : 0.12);
        }
        else if (coat == Characters.Rakko)
        {
            accCol2 = Blend(markCol, RGB(0xffe49c), 0.45);
        }
        else if (coat == Characters.Snowball)
        {
            accCol = markCol;
            accCol3 = Blend(markCol, RGB(0xf8cad4), 0.40);
        }
        else if (coat == Characters.Gidget)
        {
            accCol = markCol;
            accCol2 = Blend(markCol, RGB(0x22101c), 0.26);
        }
        else if (coat == Characters.Chloe)
        {
            accCol = Blend(markCol, RGB(0xf5c4d0), 0.30);
            muzzle = Blend(fur, markCol, 0.38);
            shadeHi = Blend(fur, markCol, 0.34);
        }
        else if (coat == Characters.Mel)
        {
            muzzle = markCol;
        }
        else if (coat == Characters.Buddy)
        {
            muzzle = markCol;
        }
        else if (coat == Characters.RedPanda)
        {
            accCol2 = markLuma < 85 ? Blend(markCol, RGB(0xffe6d0), 0.24) : Blend(markCol, RGB(0x22120e), 0.24);
        }
        else if (coat == Characters.CoralCrab)
        {
            accCol = Blend(fur, markCol, 0.45);
            accCol2 = Blend(markCol, RGB(0xfff4d8), 0.32);
        }
        else if (coat == Characters.GoldenDog)
        {
            accCol = Blend(markCol, RGB(0xfff4dc), 0.36);
            accCol2 = markCol;
            muzzle = Blend(fur, markCol, 0.42);
        }
        else if (coat == Characters.Penguin)
        {
            accCol2 = Blend(markCol, RGB(0xffd268), 0.45);
        }

        if (!look.HasCustomFur)
        {
            double furLuma = ColorLuma(fur);
            if (markLuma < 80 && furLuma < 90 && look.OutlineStyle == 0)
                border = RGB(0xf6f6f3);
        }
    }

    void ApplyCoatVariantTail()
    {
        for (int j = 0; j <= Segments; j++)
        {
            double f = (double)j / Segments;
            if (coat == Siamese && coatVar != 0)
            {
                if (coatVar == 1)
                {
                    // Lynx Point: ringed silver-slate tabby tail with dark charcoal tip
                    int tipCol = Blend(stripe, RGB(0x222630), 0.48);
                    int bandLo = Blend(fur, stripe, 0.22);
                    tailBase[j] = f > 0.84 ? tipCol : (Ease.Fraction(f * 5.4 + 0.08) < 0.40 ? stripe : bandLo);
                }
                else
                {
                    // Star Point: lilac-grey gradient deepening toward plum-lilac with snow-white star tip
                    int deepLilac = Blend(stripe, RGB(0x4e3d66), 0.36);
                    int bodyCol = Blend(Blend(fur, stripe, 0.35), deepLilac, Ease.Ramp(f, 0.05, 0.72));
                    tailBase[j] = f > 0.86 ? RGB(0xffffff) : bodyCol;
                }
            }
            else if (coat == Characters.PawWhite && coatVar == 2)
            {
                // Turkish Van: full warm amber-peach plumed tail with subtle tonal amber rings
                int deepAmber = Blend(apricot, stripe, 0.42);
                tailBase[j] = f > 0.84 ? deepAmber : (Ease.Fraction(f * 4.5 + 0.12) < 0.34 ? deepAmber : apricot);
            }
            else if (IsOtherClassicCat(coat) && coatVar != 0)
            {
                if (coatVar == 1)
                {
                    // Tuxedo / Socks: snowy white tail tip
                    if (f > 0.68)
                        tailBase[j] = Blend(tailBase[j], RGB(0xfdfcf9), Ease.Ramp(f, 0.68, 0.78));
                }
                else
                {
                    // Blaze / Tabby: bold contrasting tabby rings & dark tip
                    if (coat == Characters.PawCalico)
                    {
                        int baseC = f < 0.45 ? apricot : fur;
                        tailBase[j] = f > 0.84 || Ease.Fraction(f * 5.0 + 0.10) < 0.38 ? stripe : baseC;
                    }
                    else
                    {
                        tailBase[j] = f > 0.84 || Ease.Fraction(f * 5.0 + 0.10) < 0.38 ? stripe : fur;
                    }
                }
            }
            else if (coat == Characters.RedFox && coatVar != 0)
            {
                if (coatVar == 1)
                {
                    // Arctic Fox: frosty silver-white plume with pure snow tip
                    tailBase[j] = f > 0.58 ? RGB(0xffffff) : Blend(fur, stripe, 0.24 * (1.0 - f));
                }
                else
                {
                    // Cross Fox: smoky charcoal-russet plume with warm cream tip
                    tailBase[j] = f > 0.72 ? accCol : Blend(fur, stripe, 0.52 + 0.30 * Ease.Ramp(f, 0.08, 0.62));
                }
            }
            else if (coat == Characters.RedPanda && coatVar != 0)
            {
                int ringLight = coatVar == 1 ? RGB(0xffffff) : RGB(0xf0c288);
                tailBase[j] = f > 0.87 ? stripe : (((int)(f * 9.0) % 2 == 1) ? ringLight : fur);
            }
            else if (coat == Characters.Momonga && (coatVar != 0 || look.HasCustomMark))
            {
                tailBase[j] = Blend(stripe, Blend(stripe, RGB(0xffffff), 0.52), Ease.Ramp(f, 0.08, 0.88));
            }
            else if (coat == Characters.Chloe && coatVar != 0)
            {
                if (coatVar == 1)
                {
                    int tipC = ColorLuma(fur) > 215 ? Blend(stripe, RGB(0x28243a), 0.35) : RGB(0xfffdf8);
                    if (f > 0.66) tailBase[j] = Blend(tailBase[j], tipC, Ease.Ramp(f, 0.66, 0.80));
                }
                else
                {
                    int ringC = Math.Abs(ColorLuma(fur) - ColorLuma(stripe)) > 28 ? stripe : Blend(stripe, RGB(0x1f1c2b), 0.45);
                    tailBase[j] = f > 0.82 || Ease.Fraction(f * 5.0 + 0.10) < 0.40 ? ringC : fur;
                }
            }
        }
    }

    int Velvet(int color, double shade)
    {
        int mode = look.ShadingMode;
        if (mode == 1) return color;
        if (mode == 2) shade = Ease.Bound(shade * 1.32, -0.85, 0.72);
        if (spec.Costume != CostumeKind.None)
        {
            // Natural luminance-aware volumetric shading: pure white/cream hero fur gets soft icy/warm shadows
            // (NEVER grey/green/teal cast on Frostbun or Novahound faces!), while suits keep rich dramatic depth!
            int lum = ((color >> 16) & 255) * 3 + ((color >> 8) & 255) * 6 + (color & 255);
            if (shade > 0)
                return Blend(color, RGB(0xfffaf2), shade * (coat == Characters.Duskclaw ? .34 : lum > 2200 ? .06 : .20));
            if (lum > 2100)
            {
                bool coolLight = coat == Characters.Frostbun || coat == Characters.Galewolf || coat == Characters.Tideguin;
                int lightShadow = coolLight ? RGB(0xb8d9f0) : RGB(0xd2bda4);
                return Blend(color, lightShadow, -shade * .30);
            }
            return Blend(color, RGB(0x161426), -shade * .28);
        }
        if (spec.Group == 2)
        {
            // Richer Pixar/Illumination 3D spherical fur shading strictly for Group 2 (The Secret Life of Pets)!
            if (shade > 0)
                return velvetHiK == 0 ? Blend(color, RGB(0xffffff), shade * .10) : Blend(color, shadeHi, shade * (velvetHiK + .08));
            return Blend(color, shadeLo, -shade * (velvetLoK + .12));
        }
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

    // Razor-sharp centered elemental chest emblems for all 12 Superheroes (returns 0=bg, 1=primary emblem, 2=hot inner core!)
    int HeroChestEmblem(double ex, double ey)
    {
        double ax = Math.Abs(ex), ay = Math.Abs(ey);
        if (ax > 1.12 || ay > 1.12) return 0;
        switch (coat)
        {
            case Characters.Voltpaw:
                // Sharp classic comic zigzag Lightning Bolt!
                bool bolt;
                if (ey > 0.06)
                    bolt = Math.Abs(ex - (ey * 0.48 - 0.14)) < 0.30 * (1.28 - ey * 0.36) && ey < 0.96;
                else if (ey < -0.06)
                    bolt = Math.Abs(ex - (ey * 0.48 + 0.18)) < 0.30 * (1.28 + ey * 0.36) && ey > -0.96;
                else
                    bolt = Math.Abs(ex) < 0.50;
                if (!bolt) return 0;
                return (Math.Abs(ex) < 0.16 && ay < 0.58) ? 2 : 1;
            case Characters.Emberfox:
                // Unmistakable sculpted Teardrop Flame with sharp upper tip + glowing hot-yellow inner flame core!
                double fY = ey + 0.18;
                double tipW = Ease.Bound(0.95 - Math.Max(0, ey + 0.10) * 0.86, 0.04, 0.95);
                double swayX = ex - 0.14 * Math.Sin((ey + 0.3) * 2.4) * Math.Max(0, ey + 0.2);
                bool outer = (swayX * swayX) / (0.64 * tipW * tipW) + (fY * fY) / 0.72 < 1.0 && ey > -0.82 && ey < 0.96;
                if (!outer) return 0;
                double coreY = ey + 0.30;
                double coreW = Ease.Bound(0.56 - Math.Max(0, ey + 0.22) * 0.72, 0.03, 0.56);
                bool inner = (ex * ex) / (0.50 * coreW * coreW) + (coreY * coreY) / 0.42 < 1.0 && ey > -0.68 && ey < 0.46;
                return inner ? 2 : 1;
            case Characters.Frostbun:
                // Razor-sharp 6-point Ice Crystal Star (3 crossing hex axes at 0°, +60°, -60°)!
                double r2 = ex * ex + ey * ey;
                if (r2 > 0.94) return 0;
                double d1 = ax;
                double d2 = Math.Abs(ex * 0.5 + ey * 0.8660254);
                double d3 = Math.Abs(ex * 0.5 - ey * 0.8660254);
                double arm = Math.Min(d1, Math.Min(d2, d3));
                if (r2 < 0.13) return 2;
                return arm < 0.165 ? 1 : 0;
            case Characters.Bouldor:
                // Bold Earth Hexagon Shield with inner geometric core!
                bool hexOut = ax < 0.80 && (ax * 0.577 + ay) < 0.96;
                bool hexRing = ax < 0.50 && (ax * 0.577 + ay) < 0.60;
                bool hexCore = ax < 0.28 && (ax * 0.577 + ay) < 0.34;
                if (!hexOut) return 0;
                if (hexCore) return 2;
                return !hexRing ? 1 : 0;
            case Characters.Duskclaw:
                // Crisp Shadow Crescent Moon (angled cleanly so both horns sparkle inside badge!)
                double cxM = ex * 0.94 + ey * 0.34;
                double cyM = -ex * 0.34 + ey * 0.94;
                bool moon = (cxM * cxM + cyM * cyM < 0.78) && ((cxM - 0.36) * (cxM - 0.36) + (cyM - 0.10) * (cyM - 0.10) > 0.46);
                return moon ? 1 : 0;
            case Characters.Tideguin:
            {
                // Curved Ocean-Wave Crest + bright white foam curl!
                double rW = Math.Sqrt(ex * ex + ey * ey);
                if (rW > 0.92) return 0;
                double curl = Math.Sqrt((ex - 0.14) * (ex - 0.14) + (ey - 0.16) * (ey - 0.16));
                bool waveBody = (ey < 0.18 + 0.44 * Math.Sin((ex + 0.35) * 2.6)) && (ey > -0.68 + 0.24 * ex * ex) && (curl > 0.28 || ex < 0.08);
                bool crestFoam = curl > 0.22 && curl < 0.46 && ey > 0.06 && ex > -0.35;
                if (crestFoam) return 2;
                return waveBody ? 1 : 0;
            }
            case Characters.Bloompan:
            {
                // 5-Petal Sakura Blossom with bright golden pollen core!
                double rP = Math.Sqrt(ex * ex + ey * ey);
                if (rP < 0.22) return 2;
                double ang = Math.Atan2(ey, ex);
                double petalLim = 0.58 + 0.32 * Math.Cos(5.0 * ang - Math.PI * 0.5);
                return rP < petalLim ? 1 : 0;
            }
            case Characters.Galewolf:
            {
                // 3-Blade Swirling Cyclone Wind Emblem!
                double rG = Math.Sqrt(ex * ex + ey * ey);
                if (rG > 0.94) return 0;
                if (rG < 0.20) return 2;
                double ang = Math.Atan2(ey, ex);
                double spiral = Math.Cos(3.0 * (ang + rG * 2.35));
                return spiral > 0.26 ? 1 : 0;
            }
            case Characters.Solalion:
            {
                // 8-Ray Radiant Sunburst Emblem with incandescent core!
                double rS = Math.Sqrt(ex * ex + ey * ey);
                if (rS > 0.96) return 0;
                if (rS < 0.28) return 2;
                if (rS < 0.44) return 1;
                double ang = Math.Atan2(ey, ex);
                return Math.Cos(8.0 * ang) > (0.42 - 0.16 * rS) ? 1 : 0;
            }
            case Characters.Pulsechip:
            {
                // 3-Bar Neon Sound Equalizer Emblem!
                bool barL = Math.Abs(ex + 0.48) < 0.17 && ey > -0.64 && ey < 0.32;
                bool barC = Math.Abs(ex) < 0.18 && ey > -0.64 && ey < 0.72;
                bool barR = Math.Abs(ex - 0.48) < 0.17 && ey > -0.64 && ey < 0.48;
                if (!(barL || barC || barR)) return 0;
                return ey > 0.14 ? 2 : 1;
            }
            case Characters.Prismbara:
            {
                // Faceted Crystal Diamond inside Geometric Hexagon Frame!
                double diam = ax * 1.05 + ay * 0.76;
                if (diam < 0.54) return (ex > 0 && ey > 0) ? 2 : 1;
                bool hexOutP = ax < 0.84 && (ax * 0.577 + ay) < 0.98;
                bool hexInP  = ax < 0.68 && (ax * 0.577 + ay) < 0.80;
                return (hexOutP && !hexInP) ? 1 : 0;
            }
            default:
                // Novahound: Sparkling 4-Point Cosmic Star with bright white-gold center!
                double s4 = Math.Pow(ax, 0.58) + Math.Pow(ay, 0.58);
                if (s4 >= 0.94) return 0;
                return s4 < 0.46 ? 2 : 1;
        }
    }

    int TrunkCoat(double qx, double qy, double qz)
    {
        if (spec.Costume != CostumeKind.None)
        {
            // 1) Crisp high-contrast Elemental Chest Badge & Emblem positioned cleanly for BOTH quadruped Idle and upright Sit!
            double cx = qx - chest.x, cy = qy - chest.y, cz = qz - chest.z;
            double cSide = cx * body.side.x + cy * body.side.y + cz * body.side.z;
            double cUp   = cx * body.up.x   + cy * body.up.y   + cz * body.up.z;
            double cFwd  = cx * body.nose.x + cy * body.nose.y + cz * body.nose.z;
            double badgeShiftY = spec.Body == BodyArchetype.Penguin ? 1.8 : Ease.Mix(1.5, 3.2, stand);
            double badgeRad = (spec.Body == BodyArchetype.Bear || spec.Body == BodyArchetype.Capybara) ? 5.2 : 4.8;
            if (cFwd > 4.6)
            {
                double ex = cSide / badgeRad;
                double ey = (cUp + badgeShiftY) / badgeRad;
                double er2 = ex * ex + ey * ey;
                if (er2 < 1.38)
                {
                    int badgeBg;
                    int emblemCol;
                    int coreCol;
                    int ringCol = accCol;
                    switch (coat)
                    {
                        case Characters.Voltpaw:   badgeBg = RGB(0x241254); emblemCol = RGB(0xffd42a); coreCol = RGB(0xfffbe6); break;
                        case Characters.Emberfox:  badgeBg = RGB(0x1a1722); emblemCol = RGB(0xff6b1a); coreCol = RGB(0xfff08a); break;
                        case Characters.Frostbun:  badgeBg = RGB(0x164a7e); emblemCol = RGB(0xdcf8ff); coreCol = RGB(0xffffff); ringCol = RGB(0x88e2ff); break;
                        case Characters.Bouldor:   badgeBg = RGB(0x114f38); emblemCol = RGB(0xf5b841); coreCol = RGB(0xffe69c); break;
                        case Characters.Duskclaw:  badgeBg = RGB(0x120f20); emblemCol = RGB(0x7cf0b4); coreCol = RGB(0xd8ffeb); break;
                        case Characters.Tideguin:  badgeBg = RGB(0x0a2552); emblemCol = RGB(0x00e8ff); coreCol = RGB(0xffffff); break;
                        case Characters.Bloompan:  badgeBg = RGB(0x0f4d2c); emblemCol = RGB(0xff7cb8); coreCol = RGB(0xfff2a6); break;
                        case Characters.Galewolf:  badgeBg = RGB(0x0b2e38); emblemCol = RGB(0x34f5b8); coreCol = RGB(0xe8fff8); break;
                        case Characters.Solalion:  badgeBg = RGB(0x6e101e); emblemCol = RGB(0xffc400); coreCol = RGB(0xfffbe0); break;
                        case Characters.Pulsechip: badgeBg = RGB(0x140e30); emblemCol = RGB(0x00f0ff); coreCol = RGB(0xff5eb0); break;
                        case Characters.Prismbara: badgeBg = RGB(0x2e1454); emblemCol = RGB(0x5ce8ff); coreCol = RGB(0xf2d4ff); break;
                        default:                   badgeBg = RGB(0x085256); emblemCol = RGB(0xffd23f); coreCol = RGB(0xfff9db); break;
                    }
                    if (coatVar != 0 || look.HasCustomMark)
                    {
                        badgeBg = Blend(stripe, pupil, 0.36);
                        ringCol = accCol;
                        if (coatVar == 2)
                            emblemCol = accCol;
                    }
                    if (er2 > 1.06) return ringCol;
                    int sym = HeroChestEmblem(ex, ey);
                    if (sym == 2) return coreCol;
                    if (sym == 1) return emblemCol;
                    return badgeBg;
                }
            }

            // 2) Crisp Hero Utility Belt + Visible Buckle (front-belly for upright Sit/Tideguin + twin lateral flank clasps + dorsal clasp for quadruped Idle/Run!)
            double rxH = qx - hips.x, ryH = qy - hips.y, rzH = qz - hips.z;
            double uH = (rxH * bodyFwd.x + ryH * bodyFwd.y + rzH * bodyFwd.z) * invLen;
            double highH = rxH * brow.x + ryH * brow.y + rzH * brow.z;
            double sideH = rxH * bodyAcr.x + ryH * bodyAcr.y + rzH * bodyAcr.z;
            if (uH > .33 && uH < .50)
            {
                bool beltEdge = uH < .355 || uH > .475;
                int buckleCol = (coat == Characters.Frostbun || coat == Characters.Tideguin || coat == Characters.Galewolf || coat == Characters.Pulsechip || coat == Characters.Prismbara)
                    ? accCol2 : RGB(0xffd23f);
                bool frontBuckle = Math.Abs(sideH) < 4.6 && highH < 2.8;
                bool flankBuckle = Math.Abs(sideH) > 8.6 && Math.Abs(highH) < 4.6;
                bool backBuckle  = Math.Abs(sideH) < 3.8 && highH > 8.2;
                if (frontBuckle || flankBuckle || backBuckle)
                    return beltEdge ? pupil : buckleCol;
                if (beltEdge) return pupil;
                return accCol;
            }

            // Tideguin: pearl-white lower tuxedo belly panel on cobalt hydro-suit (keeps Emperor Penguin identity unmistakable!)
            if (coat == Characters.Tideguin && cFwd > 3.2 && cUp < -6.2)
            {
                double maxW = 13.0 - Math.Max(0, -cUp - 11.0) * 0.28;
                double dEdge = maxW - Math.Abs(cSide);
                if (dEdge > -1.0)
                    return Blend(stripe, RGB(0xf4faff), Ease.Ramp(dEdge, -0.8, 1.4) * Ease.Ramp(cFwd, 3.2, 6.0));
            }
            return stripe;
        }

        if (coat == Characters.Snowball)
        {
            // Subtle volumetric CGI contact ambient-occlusion shadow on Snowball's white belly behind his tiny front arms
            double occ = 0;
            for (int a = 0; a < 2; a++)
            {
                V pa = paws[a] - body.up * 1.6 - body.nose * 2.0;
                double dxA = qx - pa.x, dyA = qy - pa.y, dzA = qz - pa.z;
                double d2A = dxA * dxA + dyA * dyA + dzA * dzA;
                if (d2A < 48.0)
                {
                    double wA = 1.0 - d2A / 48.0;
                    if (wA > occ) occ = wA;
                }
                V ka = knees[a] - body.up * 1.4 - body.nose * 1.6;
                double dxK = qx - ka.x, dyK = qy - ka.y, dzK = qz - ka.z;
                double d2K = dxK * dxK + dyK * dyK + dzK * dzK;
                if (d2K < 36.0)
                {
                    double wK = (1.0 - d2K / 36.0) * 0.60;
                    if (wK > occ) occ = wK;
                }
            }
            int aoCol = (coatVar != 0 || look.HasCustomFur) ? Blend(shadeLo, seam, 0.25) : RGB(0xb8c8de);
            return occ > 0 ? Blend(fur, aoCol, occ * 0.56) : fur;
        }

        if (coat == Characters.Gidget)
        {
            // Volumetric CGI contact ambient-occlusion shadow on Gidget's snow-white cloud belly behind her dainty white front paws (matching Snowball!)
            double occ = 0;
            for (int a = 0; a < 2; a++)
            {
                V pa = paws[a] - body.up * 1.8 - body.nose * 2.4;
                double dxA = qx - pa.x, dyA = qy - pa.y, dzA = qz - pa.z;
                double d2A = dxA * dxA + dyA * dyA + dzA * dzA;
                if (d2A < 78.0)
                {
                    double wA = 1.0 - d2A / 78.0;
                    if (wA > occ) occ = wA;
                }
                V ka = knees[a] - body.up * 1.6 - body.nose * 1.8;
                double dxK = qx - ka.x, dyK = qy - ka.y, dzK = qz - ka.z;
                double d2K = dxK * dxK + dyK * dyK + dzK * dzK;
                if (d2K < 60.0)
                {
                    double wK = (1.0 - d2K / 60.0) * 0.65;
                    if (wK > occ) occ = wK;
                }
            }
            int aoCol = (coatVar != 0 || look.HasCustomFur) ? Blend(shadeLo, seam, 0.25) : RGB(0xc2cde0);
            return occ > 0 ? Blend(fur, aoCol, occ * 0.68) : fur;
        }

        if (coat >= Characters.Chiikawa && coat <= Characters.Furuhonya)
        {
            // Soft volumetric contact ambient-occlusion shadow on Chiikawa marshmallow torso right behind/under both front arms
            // so cute stubby waving arms NEVER wash out against white/cream/pink/yellow bodies!
            double occ = 0;
            for (int a = 0; a < 2; a++)
            {
                V pa = paws[a] - body.up * 1.6 - body.nose * 2.4;
                double dxA = qx - pa.x, dyA = qy - pa.y, dzA = qz - pa.z;
                double d2A = dxA * dxA + dyA * dyA + dzA * dzA;
                if (d2A < 82.0)
                {
                    double wA = 1.0 - d2A / 82.0;
                    if (wA > occ) occ = wA;
                }
                V ka = knees[a] - body.up * 1.4 - body.nose * 2.0;
                double dxK = qx - ka.x, dyK = qy - ka.y, dzK = qz - ka.z;
                double d2K = dxK * dxK + dyK * dyK + dzK * dzK;
                if (d2K < 66.0)
                {
                    double wK = (1.0 - d2K / 66.0) * 0.72;
                    if (wK > occ) occ = wK;
                }
            }
            int baseChibi = fur;
            if (coat == Characters.Chiikawa && look.HasCustomMark)
            {
                double cxC = qx - chest.x, cyC = qy - chest.y, czC = qz - chest.z;
                double cSideC = cxC * body.side.x + cyC * body.side.y + czC * body.side.z;
                double cUpC   = cxC * body.up.x   + cyC * body.up.y   + czC * body.up.z;
                double cFwdC  = cxC * body.nose.x + cyC * body.nose.y + czC * body.nose.z;
                double medD = (cSideC * cSideC) / 64.0 + ((cUpC + 2.0) * (cUpC + 2.0)) / 56.0;
                if (cFwdC > 4.0 && medD < 1.0)
                    baseChibi = Blend(baseChibi, accCol, Ease.Ramp(medD, 1.0, 0.25) * Ease.Ramp(cFwdC, 4.0, 8.0) * 0.62);
            }
            if (coatVar != 0 && (coat == Characters.Usagi || coat == Characters.Momonga || coat == Characters.Rakko ||
                coat == Characters.Kurimanju || coat == Characters.Shisa || coat == Characters.Furuhonya))
            {
                double cxC = qx - chest.x, cyC = qy - chest.y, czC = qz - chest.z;
                double cSideC = cxC * body.side.x + cyC * body.side.y + czC * body.side.z;
                double cUpC   = cxC * body.up.x   + cyC * body.up.y   + czC * body.up.z;
                double cFwdC  = cxC * body.nose.x + cyC * body.nose.y + czC * body.nose.z;
                if (coatVar == 1)
                {
                    // Moonlight / Pastel geometric chest bib medallion (distinct even when CustomFur+CustomMark are active!)
                    int v1Col = ColorLuma(fur) > 215 ? Blend(stripe, RGB(0x2e2a44), 0.34) : RGB(0xfffdf8);
                    double bibD = (cSideC * cSideC) / 68.0 + ((cUpC + 1.5) * (cUpC + 1.5)) / 58.0;
                    if (cFwdC > 3.5 && bibD < 1.0)
                        baseChibi = Blend(baseChibi, v1Col, Ease.Ramp(bibD, 1.0, 0.30) * Ease.Ramp(cFwdC, 3.5, 7.5) * 0.85);
                }
                else
                {
                    // Golden / Contrast geometric waist sash & dorsal shoulder trim
                    int v2Col = Math.Abs(ColorLuma(fur) - ColorLuma(stripe)) > 32 ? stripe
                              : (ColorLuma(stripe) > 125 ? Blend(stripe, RGB(0x261a14), 0.42) : Blend(stripe, RGB(0xffdf82), 0.48));
                    double sashDist = Math.Abs(cUpC + 5.2);
                    if (sashDist < 3.4)
                        baseChibi = Blend(baseChibi, v2Col, Ease.Ramp(sashDist, 3.4, 1.1) * 0.84);
                    else if (cFwdC < 1.5 && Math.Abs(cSideC) < 10.5 && cUpC > -1.0 && cUpC < 9.5)
                    {
                        double bBar = Math.Abs(Math.Sin(cUpC * 0.72));
                        if (bBar > 0.48)
                            baseChibi = Blend(baseChibi, v2Col, Ease.Ramp(bBar, 0.48, 0.85) * 0.72);
                    }
                }
            }
            return occ > 0 ? Blend(baseChibi, Blend(shadeLo, seam, 0.25), occ * 0.74) : baseChibi;
        }

        if (coat == Characters.PawWhite)
        {
            // Soft volumetric cool-lavender contact ambient-occlusion on PawWhite's snowy chest right behind both front paws & knees
            // so snowy white paws stand out crisply instead of blending white-on-white into the chest!
            double occ = 0;
            for (int a = 0; a < 2; a++)
            {
                V pa = paws[a] - body.up * 1.4 - body.nose * 2.8;
                double dxA = qx - pa.x, dyA = qy - pa.y, dzA = qz - pa.z;
                double d2A = dxA * dxA + dyA * dyA + dzA * dzA;
                if (d2A < 92.0)
                {
                    double wA = 1.0 - d2A / 92.0;
                    if (wA > occ) occ = wA;
                }
                V ka = knees[a] - body.up * 1.6 - body.nose * 2.4;
                double dxK = qx - ka.x, dyK = qy - ka.y, dzK = qz - ka.z;
                double d2K = dxK * dxK + dyK * dyK + dzK * dzK;
                if (d2K < 78.0)
                {
                    double wK = (1.0 - d2K / 78.0) * 0.78;
                    if (wK > occ) occ = wK;
                }
            }
            int aoCol = (coatVar != 0 || look.HasCustomFur) ? Blend(shadeLo, seam, 0.25) : RGB(0xc2c5da);
            int whiteCol = occ > 0 ? Blend(fur, aoCol, occ * 0.72) : fur;
            if (coatVar == 2)
            {
                // Turkish Van: subtle warm amber-peach rump thumbprint near tail root (front paws stay spotless with AO!)
                double rxV = qx - hips.x, ryV = qy - hips.y, rzV = qz - hips.z;
                double uV = (rxV * bodyFwd.x + ryV * bodyFwd.y + rzV * bodyFwd.z) * invLen;
                double highV = rxV * brow.x + ryV * brow.y + rzV * brow.z;
                double sideV = rxV * bodyAcr.x + ryV * bodyAcr.y + rzV * bodyAcr.z;
                double dVan = (uV + 0.04) * (uV + 0.04) * 14.0 + (highV - 8.0) * (highV - 8.0) / 72.0 + sideV * sideV / 96.0;
                if (dVan < 1.15)
                    return Blend(whiteCol, apricot, Ease.Ramp(dVan, 1.15, 0.55));
            }
            return whiteCol;
        }

        if (coat == Characters.Mel)
            return fur;

        if ((coat == Characters.PawBlack || coat == Characters.SantaPaws) && coatVar == 0)
        {
            if (coat == Characters.PawBlack && look.HasCustomMark)
            {
                // Sleek custom-mark chest locket tuft on PawBlack V0 (0px impact when !HasCustomMark)
                double cxB = qx - chest.x, cyB = qy - chest.y, czB = qz - chest.z;
                double cSideB = cxB * body.side.x + cyB * body.side.y + czB * body.side.z;
                double cUpB   = cxB * body.up.x   + cyB * body.up.y   + czB * body.up.z;
                double cFwdB  = cxB * body.nose.x + cyB * body.nose.y + czB * body.nose.z;
                double locketD = (cSideB * cSideB) / 48.0 + ((cUpB + 1.2) * (cUpB + 1.2)) / 62.0;
                if (cFwdB > 4.6 && locketD < 1.0)
                    return Blend(fur, stripe, Ease.Ramp(locketD, 1.0, 0.28) * Ease.Ramp(cFwdB, 4.6, 8.2) * 0.92);
            }
            return fur;
        }

        double rx = qx - hips.x, ry = qy - hips.y, rz = qz - hips.z;
        double u = (rx * bodyFwd.x + ry * bodyFwd.y + rz * bodyFwd.z) * invLen;
        double high = rx * brow.x + ry * brow.y + rz * brow.z;
        double side = rx * bodyAcr.x + ry * bodyAcr.y + rz * bodyAcr.z;

        if (IsOtherClassicCat(coat) && coatVar != 0)
        {
            if (coatVar == 1)
            {
                // Tuxedo / White Socks & Chest Bib across all 6 classic cats
                int baseCoat = coat == Characters.PawCalico ? CalicoBody(rx, ry, rz) : fur;
                if (coat == Characters.PawCalico)
                {
                    // Richer saddle mantle on Calico Tuxedo so the pure snowy chest bib & socks contrast sharply
                    double saddleK = Ease.Ramp(high, -2.5, 8.5) * Ease.Ramp(u, 0.96, 0.08);
                    if (saddleK > 0)
                        baseCoat = Blend(baseCoat, side < 0 ? stripe : apricot, saddleK * 0.58);
                }
                else if (coat == Characters.PawOrange && u > -.17 && u < .94 && high > -1.5)
                {
                    double sO = (u + .16) * 4.25 + .06 * Math.Sin(high * .36 + u * 5);
                    double tO = Ease.Limit((high + 1.5) * (1 / 15.0));
                    if (Math.Abs(sO - Math.Round(sO)) < .18 * Math.Sqrt(tO)) baseCoat = stripe;
                }
                else if ((coat == Characters.PawSilver || coat == Characters.PawTabby) && u <= 1.08 && high > -5)
                {
                    double mT = u * (coat == Characters.PawSilver ? 3 : 4) + .09 * Math.Sin(high * .25);
                    if (Math.Abs(mT - Math.Round(mT)) < .038 + .16 * Ease.Limit((high + 5) * (1 / 16.0))) baseCoat = stripe;
                }
                double cxB = qx - chest.x, cyB = qy - chest.y, czB = qz - chest.z;
                double cSideB = cxB * body.side.x + cyB * body.side.y + czB * body.side.z;
                double cUpB   = cxB * body.up.x   + cyB * body.up.y   + czB * body.up.z;
                double cFwdB  = cxB * body.nose.x + cyB * body.nose.y + czB * body.nose.z;
                double bibHalfW = 9.2 * Ease.Limit(0.45 + (cUpB + 9.5) / 19.0);
                double bibEdge = bibHalfW - Math.Abs(cSideB);
                if (cFwdB > 4.2 && cUpB > -9.6 && cUpB < 10.5 && bibEdge > -1.2)
                {
                    double bibK = Ease.Ramp(bibEdge, -1.0, 1.4) * Ease.Ramp(cFwdB, 4.2, 7.2) * Ease.Ramp(cUpB, -9.6, -6.2);
                    int bibCol = (coat == Characters.PawBlack || coat == Characters.SantaPaws) && look.HasCustomMark ? stripe : RGB(0xfdfcf9);
                    return Blend(baseCoat, bibCol, bibK);
                }
                // Subtle narrow belly stripe connecting chest bib smoothly downward
                if (high < -5.8 && Math.Abs(side) < 5.6 && u > 0.25 && u < 0.92)
                {
                    int bibCol = (coat == Characters.PawBlack || coat == Characters.SantaPaws) && look.HasCustomMark ? stripe : RGB(0xfdfcf9);
                    return Blend(baseCoat, bibCol, Ease.Ramp(-high, 5.8, 8.8) * Ease.Ramp(5.6 - Math.Abs(side), 0, 2.2) * 0.85);
                }
                return baseCoat;
            }
            else
            {
                // CoatVariant 2: Dorsal Saddle & Bold Tabby Stripes across all 6 classic cats
                int baseCoat = coat == Characters.PawCalico ? CalicoBody(rx, ry, rz) : fur;
                if (u <= 1.08 && high > -5.0)
                {
                    // Bold dorsal spine saddle band along top back
                    double spineK = Ease.Ramp(high, 5.0, 11.5) * Ease.Ramp(7.2 - Math.Abs(side), 0.0, 3.2) * Ease.Ramp(u, 1.08, 0.72);
                    double ribMark = u * 4.4 + 0.11 * Math.Sin(high * 0.28);
                    double ribW = 0.075 + 0.19 * Ease.Limit((high + 5.0) * (1 / 15.0));
                    double ribK = Math.Abs(ribMark - Math.Round(ribMark)) < ribW ? Ease.Ramp(high, -5.0, 1.5) : 0.0;
                    double k = Math.Max(spineK * 0.82, ribK * 0.92);
                    if (k > 0) return Blend(baseCoat, stripe, k);
                }
                return baseCoat;
            }
        }

        if (coat == Characters.PawCalico) return CalicoBody(rx, ry, rz);

        if (coat == Characters.Max)
        {
            // Max: crisp creamy-white terrier coat with warm ginger-chestnut hind saddle patch + cute flank oval spot (1:1 Max.png!)
            double dRump = (u - .12) * (u - .12) * 5.6 + (side - 2.0) * (side - 2.0) / 210.0;
            double dSpot = (u - .48) * (u - .48) * 16.0 + (side - 10.5) * (side - 10.5) / 48.0 + (high - 1.5) * (high - 1.5) / 56.0;
            if (high > -1.5 && (dRump < 1.0 || dSpot < 1.0)) return stripe;
            return fur;
        }
        if (coat == Characters.Duke)
        {
            // Duke (1:1 Duke.png!): rich multi-tone VERTICAL shaggy cascading hair-strand shading (chestnut #7A4624 + deep umber clumps #4E2A12 + warm sunlit strands #A06438)!
            double fwdD = (qx - chest.x) * body.nose.x + (qy - chest.y) * body.nose.y + (qz - chest.z) * body.nose.z;
            double sideD = (qx - chest.x) * body.side.x + (qy - chest.y) * body.side.y + (qz - chest.z) * body.side.z;
            double upD = (qx - chest.x) * body.up.x + (qy - chest.y) * body.up.y + (qz - chest.z) * body.up.z;
            double ang = Math.Atan2(sideD, fwdD + 1e-4);
            double clump = Math.Sin(ang * 13.0 + upD * 0.045) * 0.55 + Math.Sin(ang * 25.0 - upD * 0.06) * 0.45;
            double fine = Math.Sin(ang * 44.0 + upD * 0.09);
            int col = clump > 0
                ? Blend(fur, muzzle, clump * 0.46)
                : Blend(fur, stripe, -clump * 0.62);
            if (fine > 0.35) col = Blend(col, shadeHi, (fine - 0.35) * 0.32);
            else if (fine < -0.40) col = Blend(col, stripe, (-fine - 0.40) * 0.48);
            // Deeper grounded umber shadow near the floor-length shaggy hem
            if (upD < -10.0) col = Blend(col, stripe, Ease.Ramp(-upD, 10.0, 20.0) * 0.44);
            return col;
        }
        if (coat == Characters.Chloe)
        {
            // Chloe (1:1 Chloe_transparent.png!): 100% SOLID SMOOTH VELVETY RUSSIAN-BLUE GREY (ZERO stripes, ZERO white chest bib!)
            double upC = (qx - chest.x) * body.up.x + (qy - chest.y) * body.up.y + (qz - chest.z) * body.up.z;
            double sideC = (qx - chest.x) * body.side.x + (qy - chest.y) * body.side.y + (qz - chest.z) * body.side.z;
            double fwdC = (qx - chest.x) * body.nose.x + (qy - chest.y) * body.nose.y + (qz - chest.z) * body.nose.z;
            // Subtle velvety pale-silver sheen across upper chest/shoulders + gentle depth under massive pear belly!
            int col = fur;
            if (fwdC > 6.0 && Math.Abs(sideC) < 16.0 && upC > -12.0)
            {
                double sheen = (1.0 - Math.Abs(sideC) / 16.0) * Ease.Ramp(fwdC, 6.0, 20.0) * Ease.Ramp(upC, -12.0, 8.0);
                col = Blend(col, shadeHi, sheen * 0.34);
            }
            if (upC < -12.0)
                col = Blend(col, shadeLo, Ease.Ramp(-upC, 12.0, 22.0) * 0.36);
            // Soft volumetric contact ambient-occlusion right behind her tiny front paws pressed close together!
            double occ = 0;
            for (int a = 0; a < 2; a++)
            {
                V pa = paws[a] - body.up * 1.2 - body.nose * 2.2;
                double dxA = qx - pa.x, dyA = qy - pa.y, dzA = qz - pa.z;
                double d2A = dxA * dxA + dyA * dyA + dzA * dzA;
                if (d2A < 68.0) { double wA = 1.0 - d2A / 68.0; if (wA > occ) occ = wA; }
            }
            if (occ > 0) col = Blend(col, shadeLo, occ * 0.56);
            if (coatVar == 1)
            {
                // Moonlight Tuxedo Chloe: snowy chest bib locket (0px impact at CoatVariant 0!)
                int bibCol = ColorLuma(fur) > 215 ? Blend(stripe, RGB(0x28243a), 0.35) : RGB(0xfffdf8);
                double bibD = (sideC * sideC) / 110.0 + ((upC - 0.5) * (upC - 0.5)) / 88.0;
                if (fwdC > 7.5 && bibD < 1.0)
                    col = Blend(col, bibCol, Ease.Ramp(bibD, 1.0, 0.28) * Ease.Ramp(fwdC, 7.5, 13.0) * 0.90);
            }
            else if (coatVar == 2)
            {
                // Royal Tabby Chloe: bold mackerel flank & back tabby stripes
                int tabCol = Math.Abs(ColorLuma(fur) - ColorLuma(stripe)) > 28 ? stripe
                           : (ColorLuma(stripe) > 125 ? Blend(stripe, RGB(0x1f1c2b), 0.45) : Blend(stripe, RGB(0xffdf82), 0.45));
                double bar = Math.Sin(upC * 0.44 + Math.Abs(sideC) * 0.16);
                if (upC > -14.0 && bar > 0.42)
                    col = Blend(col, tabCol, Ease.Ramp(bar, 0.42, 0.82) * 0.78);
            }
            return col;
        }
        if (coat == Characters.Buddy)
        {
            // Buddy (1:1 BuddySmiling.webp!): glossy jet-black Dachshund sausage tube with neat golden-tan chest pips & sleek tan underbelly!
            double upB = (qx - chest.x) * body.up.x + (qy - chest.y) * body.up.y + (qz - chest.z) * body.up.z;
            double fwdB = (qx - chest.x) * body.nose.x + (qy - chest.y) * body.nose.y + (qz - chest.z) * body.nose.z;
            if (fwdB > 4.2 && upB < 2.5 && upB > -6.8 && Math.Abs(Math.Abs(side) - 4.0) < 2.8) return stripe;
            if (high < -6.8) return stripe;
            return fur;
        }
        if (coat == Characters.Norman)
        {
            // Norman (1:1 Norman_transparent.png!): EXACT HORIZONTAL BANDS!
            // Broad solid JET-BLACK / DARK-ESPRESSO horizontal chest/belly band directly below his giant snow-white cheeks,
            // transitioning cleanly into a RICH PROMINENT GINGER-ORANGE LOWER BASE & PLUMP RUMP visible across bottom front!
            double upN = (qx - hips.x) * body.up.x + (qy - hips.y) * body.up.y + (qz - hips.z) * body.up.z;
            double fwdN = (qx - hips.x) * body.nose.x + (qy - hips.y) * body.nose.y + (qz - hips.z) * body.nose.z;
            double bandWave = 0.55 * Math.Sin(side * .15) + 0.40 * Math.Cos(fwdN * .14);
            double bandY = upN + bandWave;
            // Smooth rear calico wrap matching upper head seamlessly at Back 180° (ZERO harsh vertical split!)
            if (upN > 19.0 && fwdN < 2.0)
                return Blend(stripe, accCol, Ease.Ramp(side + 1.5, -4.5, 4.5));
            // Prominent warm rich ginger-orange lower base along floor & lower rump (~25% front height, exact Norman_transparent.png!)
            if (bandY < 4.2)
                return Blend(accCol, stripe, Ease.Ramp(4.2 - bandY, 0.0, 2.6));
            return accCol;
        }
        if (coat == Characters.RedFox)
        {
            // RedFox: fiery orange coat with lush creamy-white chest bib & belly!
            double upF = (qx - chest.x) * body.up.x + (qy - chest.y) * body.up.y + (qz - chest.z) * body.up.z;
            double fwdF = (qx - chest.x) * body.nose.x + (qy - chest.y) * body.nose.y + (qz - chest.z) * body.nose.z;
            int foxCol = fur;
            if (coatVar == 1)
            {
                // Arctic Fox: subtle frosted silver-grey dorsal veil for winter depth
                double frost = Ease.Ramp(high, 1.5, 13.0) * Ease.Ramp(u, 1.15, -0.2);
                if (frost > 0) foxCol = Blend(foxCol, stripe, frost * 0.30);
            }
            else if (coatVar == 2)
            {
                // Cross Fox: iconic bold dark charcoal dorsal spine stripe + intersecting shoulder cross band!
                double spine = Ease.Ramp(high, 2.0, 7.5) * Ease.Ramp(5.6 - Math.Abs(side), 0.0, 2.4) * Ease.Ramp(u, 1.12, -0.15);
                double shBand = Ease.Ramp(high, -2.5, 3.0) * Ease.Ramp(0.18 - Math.Abs(u - 0.70), 0.0, 0.08);
                double crossK = Math.Max(spine, shBand * 0.90);
                if (crossK > 0) foxCol = Blend(foxCol, stripe, crossK * 0.92);
            }
            if (high < -3.2 || (fwdF > 6.5 && Math.Abs(side) < 9.5 && upF < 7.5))
                return Blend(foxCol, accCol, Ease.Limit(Math.Max(Ease.Ramp(-high, 3.2, 6.2), Ease.Ramp(fwdF, 6.5, 10.5) * Ease.Ramp(9.5 - Math.Abs(side), 0, 3.5))));
            return foxCol;
        }
        if (coat == Characters.RedPanda)
        {
            // RedPanda: rich cinnamon-rust back & shoulders, deep dark chocolate-brown chest & belly!
            double upR = (qx - chest.x) * body.up.x + (qy - chest.y) * body.up.y + (qz - chest.z) * body.up.z;
            double fwdR = (qx - chest.x) * body.nose.x + (qy - chest.y) * body.nose.y + (qz - chest.z) * body.nose.z;
            double bellyMix = Ease.Ramp(-high, 0.5, 4.2);
            double chestMix = Ease.Ramp(fwdR, 7.2, 11.2) * Ease.Ramp(5.0 - upR, 0.0, 4.0) * Ease.Ramp(11.5 - Math.Abs(side), 0.0, 3.5);
            double m = Math.Max(bellyMix, chestMix);
            return m > 0 ? Blend(fur, stripe, m) : fur;
        }
        if (coat == Characters.CoralCrab)
        {
            // CoralCrab: warm smooth cream underbelly cushion underneath the glossy coral carapace!
            return stripe;
        }
        if (coat == Characters.GoldenDog)
        {
            // GoldenDog: warm honey-gold coat with lush creamy-gold chest ruff & belly!
            double upG = (qx - chest.x) * body.up.x + (qy - chest.y) * body.up.y + (qz - chest.z) * body.up.z;
            double fwdG = (qx - chest.x) * body.nose.x + (qy - chest.y) * body.nose.y + (qz - chest.z) * body.nose.z;
            double ruff = Ease.Ramp(fwdG, 6.8, 12.2) * Ease.Ramp(12.2 - Math.Abs(side), 0, 4.2) * Ease.Ramp(7.5 - upG, 0, 4.5);
            double belly = Ease.Ramp(-high, 4.0, 8.2) * 0.72;
            double k = Math.Max(ruff, belly);
            return k > 0 ? Blend(fur, accCol, k) : fur;
        }
        if (coat == Characters.Capybara)
        {
            // Capybara: chunky warm brown coat with subtle deeper umber underbelly & coarse warm fur texture!
            double grain = Math.Sin(side * 0.65 + u * 8.0) * 0.5 + Math.Cos(high * 0.55 - u * 6.0) * 0.5;
            int col = grain > 0 ? Blend(fur, shadeHi, grain * 0.14) : Blend(fur, shadeLo, -grain * 0.16);
            if (high < -5.5) col = Blend(col, stripe, Ease.Ramp(-high, 5.5, 11.0) * 0.45);
            return col;
        }
        if (coat == Characters.Penguin)
        {
            // Emperor Penguin: sleek slate-navy back, snowy white pear belly, warm golden-amber neck gradient!
            double upP = (qx - chest.x) * body.up.x + (qy - chest.y) * body.up.y + (qz - chest.z) * body.up.z;
            double sideP = (qx - chest.x) * body.side.x + (qy - chest.y) * body.side.y + (qz - chest.z) * body.side.z;
            double fwdP = (qx - chest.x) * body.nose.x + (qy - chest.y) * body.nose.y + (qz - chest.z) * body.nose.z;
            if (fwdP > 2.5)
            {
                double maxW = 13.8 - Math.Max(0, upP) * 0.24 - Math.Max(0, -upP - 10.0) * 0.25;
                double dEdge = maxW - Math.Abs(sideP);
                if (dEdge > -1.2 && upP < 15.5)
                {
                    double whiteMask = Ease.Ramp(dEdge, -1.0, 1.4) * Ease.Ramp(fwdP, 2.5, 5.5);
                    int frontCol = stripe; // snowy white belly
                    // Warm golden-amber Emperor Penguin upper chest/neck gradient right beneath chin!
                    if (upP > 4.2)
                    {
                        double goldK = Ease.Ramp(upP, 4.2, 12.2);
                        frontCol = Blend(frontCol, accCol2, goldK * 0.88);
                    }
                    return Blend(fur, frontCol, whiteMask);
                }
            }
            return fur;
        }
        if (coat == Siamese)
        {
            if (coatVar == 1)
            {
                // Lynx Point Siamese: silver-cream shaded saddle + soft ghostly tabby flank bars
                double saddle = Ease.Ramp(high, -4, 15) * Ease.Ramp(u, 1.18, -.28);
                int col = saddle > 0 ? Blend(fur, Blend(fur, stripe, 0.42), saddle * .62) : fur;
                if (u <= 1.05 && high > -4.5)
                {
                    double lm = u * 4.2 + 0.08 * Math.Sin(high * 0.26);
                    if (Math.Abs(lm - Math.Round(lm)) < 0.05 + 0.14 * Ease.Limit((high + 4.5) * (1 / 16.0)))
                        col = Blend(col, stripe, 0.46 * Ease.Ramp(high, -4.5, 3.0));
                }
                return col;
            }
            if (coatVar == 2)
            {
                // Star Point Siamese: delicate frosted lilac-pearl dorsal veil
                double saddle = Ease.Ramp(high, -2, 16) * Ease.Ramp(u, 1.12, -.28);
                return saddle > 0 ? Blend(fur, Blend(fur, stripe, 0.48), saddle * .52) : fur;
            }
            double saddle0 = Ease.Ramp(high, -6, 16) * Ease.Ramp(u, 1.2, -.3);
            return saddle0 > 0 ? Blend(fur, RGB(0xc99f77), saddle0 * .68) : fur;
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
            // Buddy's Dachshund tail has warm golden-tan underside; GoldenDog has creamy feathery underside!
            if (coat == Characters.Buddy)
            {
                V tp = tail[ti];
                double dy = (qx - tp.x) * body.up.x + (qy - tp.y) * body.up.y + (qz - tp.z) * body.up.z;
                if (dy < -0.6) tcol = stripe;
            }
            else if (coat == Characters.GoldenDog)
            {
                V tp = tail[ti];
                double dy = (qx - tp.x) * body.up.x + (qy - tp.y) * body.up.y + (qz - tp.z) * body.up.z;
                if (dy < -0.4) tcol = Blend(tcol, accCol, Ease.Ramp(-dy, 0.4, 3.2) * 0.85);
            }
            return Velvet(tcol, shade);
        }
        if (id == Acc)
        {
            if (coat == Characters.Snowball)
            {
                // 3D beveled Carrot Key shading: glossy warm highlights + deeper carrot ridges!
                double ridge = Math.Sin(qy * 0.85);
                int cCol = ridge > 0.55 ? Blend(accCol, RGB(0xc24c10), (ridge - 0.55) * 0.65) : accCol;
                return shade > 0 ? Blend(cCol, RGB(0xffd08a), shade * 0.45) : Blend(cCol, RGB(0xa83b08), -shade * 0.52);
            }
            if (coat == Characters.Capybara)
            {
                // 3D Golden Yuzu citrus fruit: subtle citrus peel dimple texture + warm sunny top highlight!
                double dimple = Math.Sin(qx * 1.45 + qy * 1.35) * Math.Cos(qz * 1.40 - qx * 1.15);
                int yCol = dimple > 0 ? Blend(accCol, RGB(0xffe578), dimple * 0.24) : Blend(accCol, RGB(0xd98b12), -dimple * 0.20);
                if (look.ShadingMode == 1) return yCol;
                return shade > 0 ? Blend(yCol, RGB(0xfff6b8), shade * 0.42) : Blend(yCol, RGB(0xc2720a), -shade * 0.42);
            }
            if (spec.Costume != CostumeKind.None)
            {
                // Subtle cloth fold shading + crystalline/energy shimmer for Hero capes & 3D gear!
                double fold = Math.Sin(qx * 0.36 + qy * 0.22 - qz * 0.26);
                int gCol = accCol;
                if (coat == Characters.Prismbara)
                    gCol = Blend(accCol, accCol2, 0.22 + 0.18 * fold);
                else if (coat == Characters.Frostbun)
                    gCol = fold > 0.2 ? Blend(accCol, RGB(0xeafaff), (fold - 0.2) * 0.28) : accCol;
                else
                    gCol = fold > 0 ? Blend(accCol, RGB(0xffffff), fold * 0.08) : Blend(accCol, pupil, -fold * 0.10);
                double charge = Ease.Limit(Math.Max((p.wind - 0.55) * 1.4, p.spark * 0.85));
                if (charge > 0.08 && shade > 0.08)
                    gCol = Blend(gCol, RGB(spec.PowerColor), charge * shade * 0.28);
                return Velvet(gCol, shade);
            }
            return Velvet(accCol, shade);
        }
        if (id == Acc2)
        {
            if (coat == Characters.Capybara)
            {
                // Fresh emerald-green Yuzu citrus leaf with crisp bright lime highlight!
                if (look.ShadingMode == 1) return accCol2;
                return shade > 0 ? Blend(accCol2, RGB(0x9be66a), shade * 0.42) : Blend(accCol2, RGB(0x1f6b29), -shade * 0.42);
            }
            if (spec.Costume != CostumeKind.None)
            {
                // Glowing two-tone trim, clasps, pauldrons, aero-wing tips, LED headphone rings & prism crystal highlights!
                int gCol2 = accCol2;
                double charge = Ease.Limit(Math.Max((p.wind - 0.50) * 1.4, Math.Max(p.spark * 0.90, coat == Characters.Pulsechip ? p.musicPeak * 1.25 : 0.0)));
                double pulse = 0.78 + 0.22 * Math.Sin(beat * 6.4);
                if (charge > 0.05)
                    gCol2 = Blend(gCol2, RGB(spec.PowerColor), charge * pulse * 0.24);
                if (look.ShadingMode == 1) return gCol2;
                return shade > 0
                    ? Blend(gCol2, RGB(0xffffff), shade * (0.28 + 0.18 * charge))
                    : Blend(gCol2, pupil, -shade * 0.24);
            }
            if (coat == Characters.Duke)
            {
                // Gleaming metallic gold "D" chest medal with crisp subtle engraved rim & specular sheen!
                V dBase = V.Mix(hips, chest, .54);
                double gLift = Math.Min(hips.Dot(Axes.Camera.up), chest.Dot(Axes.Camera.up)) - p.offset.y;
                V dFloor = dBase - Axes.Camera.up * Math.Max(0, gLift - 8.4);
                V mc = V.Mix(dFloor, head, .27) + body.Project(0, 0.4, 27.0);
                double mx = (qx - mc.x) * body.side.x + (qy - mc.y) * body.side.y + (qz - mc.z) * body.side.z;
                double my = (qx - mc.x) * body.up.x + (qy - mc.y) * body.up.y + (qz - mc.z) * body.up.z;
                int goldCol = shade > 0 ? Blend(accCol2, RGB(0xfff5c2), shade * 0.56) : Blend(accCol2, RGB(0xa87616), -shade * 0.54);
                double mr2 = mx * mx + my * my;
                if (mr2 > 20.0 && mr2 < 27.5) goldCol = Blend(goldCol, RGB(0x9a6b12), 0.55);
                // Crisp subtle engraved "D" emblem in center of Duke's gold dog tag!
                bool dStem = Math.Abs(mx + 1.35) < 0.58 && Math.Abs(my) < 2.25;
                double dArcR = Math.Sqrt((mx + 0.9) * (mx + 0.9) + my * my);
                bool dArc = mx > -1.1 && Math.Abs(dArcR - 2.15) < 0.55 && Math.Abs(my) < 2.25;
                if (dStem || dArc) goldCol = Blend(goldCol, RGB(0x7c5008), 0.65);
                return goldCol;
            }
            if (coat == Characters.Mel)
            {
                // Mel (1:1 Mel_tranparent.png!): gleaming brushed silver "MEL" medal hanging clearly on his lower beige belly!
                V melBase = V.Mix(hips, chest, .66) + body.up * 1.6;
                V mc = melBase + body.Project(0, -8.8, 24.8);
                double mx = (qx - mc.x) * body.side.x + (qy - mc.y) * body.side.y + (qz - mc.z) * body.side.z;
                double my = (qx - mc.x) * body.up.x + (qy - mc.y) * body.up.y + (qz - mc.z) * body.up.z;
                int silCol = shade > 0 ? Blend(accCol2, RGB(0xffffff), shade * 0.58) : Blend(accCol2, RGB(0x98a2b2), -shade * 0.52);
                double mr2 = mx * mx + my * my;
                if (mr2 > 19.5 && mr2 < 27.5) silCol = Blend(silCol, RGB(0x747e8e), 0.55);
                // Crisp subtle engraved "MEL" bar hint across medal center
                if (Math.Abs(my) < 1.35 && Math.Abs(mx) < 3.0)
                {
                    bool glyph = Math.Abs(mx + 2.0) < 0.48 || Math.Abs(mx) < 0.45 || Math.Abs(mx - 2.0) < 0.45 || (Math.Abs(my) < 0.40 && mx > -1.0 && mx < 1.2);
                    if (glyph) silCol = Blend(silCol, RGB(0x636c7a), 0.62);
                }
                return silCol;
            }
            if (coat == Characters.Buddy)
            {
                // Buddy (1:1 BuddySmiling.webp!): shiny brushed silver round dog tag hanging clearly on front chest!
                V bNeck = V.Mix(chest, head, .38);
                V mc = bNeck + body.Project(0, -5.4, 10.6);
                double mx = (qx - mc.x) * body.side.x + (qy - mc.y) * body.side.y + (qz - mc.z) * body.side.z;
                double my = (qx - mc.x) * body.up.x + (qy - mc.y) * body.up.y + (qz - mc.z) * body.up.z;
                int silCol = shade > 0 ? Blend(accCol2, RGB(0xffffff), shade * 0.62) : Blend(accCol2, RGB(0x8a95a6), -shade * 0.55);
                double mr2 = mx * mx + my * my;
                if (mr2 > 8.5 && mr2 < 13.5) silCol = Blend(silCol, RGB(0x6b7485), 0.55);
                return silCol;
            }
            return Velvet(accCol2, shade);
        }
        if (id == Acc3)
        {
            if (coat == Characters.Snowball)
            {
                // Concave warm dusty-rose inner ear depth gradient (deeper cozy rose in center/base, soft blush toward rim!)
                double dy = ((qx - head.x) * face.up.x + (qy - head.y) * face.up.y + (qz - head.z) * face.up.z) * invHead;
                double depthMix = Ease.Ramp(dy, 48.0, 22.0);
                int rimPink = (coatVar != 0 || look.HasCustomMark) ? accCol3 : RGB(0xeca4b2);
                int deepPink = (coatVar != 0 || look.HasCustomMark) ? Blend(accCol3, RGB(0x5a3044), 0.36) : RGB(0xb86a78);
                int earPink = Blend(rimPink, deepPink, depthMix * 0.72);
                return Velvet(earPink, shade * 0.85);
            }
            return Velvet(accCol3, shade);
        }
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
                case FaceKind.RedPanda:       return MaskRedPanda(tx, ty, tz, shade);
                case FaceKind.Crab:           return MaskCrab(tx, ty, tz, shade);
                case FaceKind.Capybara:       return MaskCapybara(tx, ty, tz, shade);
                case FaceKind.Penguin:        return MaskPenguin(tx, ty, tz, shade);
                default:                      return MaskFeline(tx, ty, tz, shade);
            }
        }

        if (id == Ear)
        {
            double dx = qx - head.x, dy = qy - head.y, dz = qz - head.z;
            double tx = (dx * face.side.x + dy * face.side.y + dz * face.side.z) * invHead;
            double ty = (dx * face.up.x + dy * face.up.y + dz * face.up.z) * invHead;
            double tz = (dx * face.nose.x + dy * face.nose.y + dz * face.nose.z) * invHead;

            if (spec.Ears == EarKind.CrabEyeStalk)
            {
                // CoralCrab: coral-red stalk stem topped by plump glossy pearl-white 3D eyeball + expressive iris/pupil!
                V ec = tx > 0 ? leftEye : rightEye;
                double eu = tx - ec.x, ev = ty - ec.y, ew = tz - ec.z;
                if (eu * eu + ev * ev + ew * ew < 5.35 * 5.35 && ev > -4.3)
                {
                    int sclera = look.ShadingMode == 1 ? RGB(0xffffff)
                               : (shade > 0 ? RGB(0xffffff) : Blend(RGB(0xffffff), RGB(0xcad4e6), -shade * 0.45));
                    if (ew > 1.0)
                    {
                        double d2 = eu * eu + ev * ev;
                        if (p.dizzy > .12 && d2 < 3.9 * 3.9)
                        {
                            double d = Math.Sqrt(d2);
                            if (Math.Cos(Math.Atan2(ev, eu) - d * 3.1 + p.phase * Ease.Tau) > .05) return pupil;
                        }
                        else if (p.open < .19 || p.happy > .67)
                        {
                            if (Math.Abs(eu) < 3.4)
                            {
                                double k = p.happy > .5 ? 1.0 : -0.85;
                                double arc = (0.95 - 1.8 * eu * eu / 11.5) * k;
                                if (Math.Abs(ev - arc) < 0.85) return pupil;
                            }
                        }
                        else
                        {
                            double ey = ev * invEyeOpen;
                            double ed2 = eu * eu + ey * ey;
                            double irR = 3.25;
                            double pupR = look.HasCustomEye ? 1.95 : 2.55;
                            if (ed2 < irR * irR)
                            {
                                double g1 = (eu + 1.05) * (eu + 1.05) + (ev - 1.15) * (ev - 1.15);
                                double g2 = (eu - 1.00) * (eu - 1.00) + (ev + 0.85) * (ev + 0.85);
                                if (g1 < 0.88 * eyeOpen || g2 < 0.24 * eyeOpen) return RGB(0xffffff);
                                if (ed2 < pupR * pupR) return pupil;
                                double rn = Math.Sqrt(ed2) / irR;
                                int ringCol = look.HasCustomEye ? iris : RGB(0x2d4363);
                                return Blend(ringCol, pupil, Ease.Ramp(rn, 0.72, 1.0) * 0.50);
                            }
                        }
                    }
                    return sclera;
                }
                return Velvet(fur, shade);
            }

            if (spec.Ears == EarKind.RedPandaRound)
            {
                // RedPanda & Bloompan: cinnamon-rust ear with crisp snowy-white outer ear rim & dark warm inner hollow!
                double axE = Math.Abs(tx);
                double edgeDist = Math.Sqrt((axE - 14.8) * (axE - 14.8) * 0.85 + (ty - 19.6) * (ty - 19.6) * 0.75);
                int rimWhite = spec.Costume != CostumeKind.None ? RGB(0xfff6ec) : accCol;
                int earInner = spec.Costume != CostumeKind.None ? RGB(0x522114) : Blend(fur, stripe, 0.55);
                if (tz > 0.3 && edgeDist < 3.6 && ty > 15.6 && ty < 22.8)
                    return Velvet(earInner, shade);
                if (tz > -1.4 && (ty > 22.0 || axE > 17.8 || edgeDist > 4.2))
                    return Velvet(rimWhite, shade);
                return Velvet(fur, shade);
            }

            int baseColor = fur;
            if (spec.Costume == CostumeKind.HeroHood)
                baseColor = stripe;
            else if (coat == Characters.PawCalico)
                baseColor = tx < 0 ? stripe : apricot;
            else if (coat == Characters.Max)
                // Max: BOTH Terrier V-folded ears are rich amber-chestnut (1:1 Max.png!)
                baseColor = stripe;
            else if (coat == Characters.GoldenDog)
                baseColor = Blend(fur, stripe, 0.48);
            else if (spec.Body == BodyArchetype.Capybara)
                baseColor = coat == Characters.Prismbara ? RGB(0x6e4728) : stripe;
            else if (coat == Characters.Duke)
            {
                double earStrand = Math.Sin(tx * 1.1 + ty * .55);
                baseColor = earStrand > 0 ? fur : Blend(fur, stripe, .55);
            }
            else if (coat == Characters.Mel)
                baseColor = (coatVar != 0 || look.HasCustomMark) ? Blend(stripe, pupil, 0.25) : RGB(0x362622);
            else if (coat == Characters.Buddy)
            {
                // Buddy: glossy jet-black hound ears with warm golden-tan inner cheek-facing edge (1:1 BuddySmiling!)
                if (tz > 1.2 && Math.Abs(tx) < 15.6 && ty > -6.0 && ty < 8.5)
                    baseColor = Blend(fur, stripe, .68);
                else
                    baseColor = fur;
            }
            else if (coat == Characters.Norman)
                // Norman (1:1 Norman_transparent.png!): tiny coral-pink petal ears with soft ginger (left) / dark espresso (right) outer rim!
                baseColor = tz > 0.2 ? accCol2 : (tx < 0 ? Blend(stripe, accCol2, .45) : Blend(accCol, accCol2, .42));
            else if (coat == Siamese)
            {
                baseColor = Blend(fur, stripe, Ease.Ramp(ty, 7, 19));
                if (coatVar == 1 && tz < -0.8 && ty > 14.5 && ty < 22.5 && Math.Abs(Math.Abs(tx) - 12.2) < 3.6)
                    baseColor = Blend(baseColor, fur, 0.42); // Lynx Point pale silver ear thumbprint on back of ear
            }
            else if (coat == Characters.PawWhite && coatVar == 2)
                // Turkish Van: warm amber-peach ears darkening gently toward tips
                baseColor = Blend(apricot, stripe, Ease.Ramp(ty, 14.0, 27.0) * 0.36);
            else if (coat == Characters.Hachiware || coat == Characters.Rakko || coat == Characters.Furuhonya)
                baseColor = stripe;

            if (spec.Ears == EarKind.SnowballEars)
            {
                // Inner-ear pastel salmon pink is now rendered as flush 3D geometry (Acc3) inside Cat.Ears()
                // so it follows every 3D tip-flop and pin-back angle seamlessly with zero back bleed!
            }
            else if (spec.Ears == EarKind.UsagiBunny)
            {
                // Clean front-only warm coral-pink inner ear strip (ZERO bleed on Back 180°!)
                if (tz > 0.35 && ty > 18.8 && ty < 39.8)
                {
                    double ax = Math.Abs(tx) - 4.7;
                    if (Math.Abs(ax) < 1.95)
                        return Velvet(Blend(baseColor, (coatVar != 0 || look.HasCustomMark) ? accCol : RGB(0xffa4bc), .88), shade);
                }
            }
            else if (spec.Ears == EarKind.ChiikawaRound)
            {
                if (tz > 0.4 && Math.Abs(Math.Abs(tx) - 15.2) < 2.0 && Math.Abs(ty - 19.0) < 1.7)
                    return Velvet(Blend(baseColor, (coatVar != 0 || look.HasCustomMark) ? Blend(accCol, RGB(0xffffff), 0.35) : RGB(0xf9d2dc), .58), shade);
            }
            else if (spec.Ears == EarKind.BunnyTall)
            {
                if (tz > 0.25 && ty > 16.8 && ty < 37.5)
                {
                    double ax = Math.Abs(tx) - 8.4;
                    if (Math.Abs(ax) < 2.25)
                        return Velvet(Blend(baseColor, coat == Characters.Frostbun ? ((coatVar != 0 || look.HasCustomMark) ? Blend(accCol, RGB(0xffffff), 0.25) : RGB(0x9ee4ff)) : RGB(0xf0c0ba), .84), shade);
                }
            }
            else if (spec.Ears == EarKind.RoundSmall)
            {
                if (spec.Body == BodyArchetype.Capybara)
                {
                    if (tz > -4.6)
                    {
                        double edx = (Math.Abs(tx) - 13.8) / 2.6;
                        double edy = (ty - 12.6) / 2.5;
                        if (edx * edx + edy * edy < 1.0)
                            return Velvet(Blend(baseColor, fur, 0.55), shade);
                    }
                }
                else if (tz > 0.35)
                {
                    // Bouldor: smooth round warm-tan inner bear ear oval (front-only!)
                    double edx = (Math.Abs(tx) - 14.8) / 3.7;
                    double edy = (ty - 15.2) / 3.5;
                    if (edx * edx + edy * edy < 1.0)
                        return Velvet(RGB(0xd9b48c), shade);
                }
            }
            else if (coat == Characters.Momonga)
            {
                // BIG unmistakable vivid powder-blue inner ear oval on Momonga's plump cupped ears (front-only!)
                if (tz > 0.35 && ty > 15.2 && ty < 26.2)
                {
                    double edx = (Math.Abs(tx) - 17.6) / 3.9;
                    double edy = (ty - 20.6) / 4.8;
                    if (edx * edx + edy * edy < 1.0)
                        return Velvet((coatVar != 0 || look.HasCustomMark) ? accCol : RGB(0xbce6fe), shade);
                }
            }
            else if (coat == Characters.Pulsechip)
            {
                // Pulsechip: sleek neon-pink/indigo inner cupped squirrel ear!
                if (tz > -0.6 && ty > 12.6 && ty < 22.0)
                {
                    double edx = (Math.Abs(tx) - 14.2) / 3.2;
                    double edy = (ty - 17.2) / 3.8;
                    if (edx * edx + edy * edy < 1.0)
                        return Velvet(Blend(accCol, stripe, 0.35), shade);
                }
            }
            else if (coat == Characters.Shisa || coat == Characters.Solalion)
            {
                // Curved inner lion ear swirl (front-only!)
                double minY = coat == Characters.Solalion ? 13.2 : 17.0;
                double maxY = coat == Characters.Solalion ? 18.2 : 21.6;
                double midX = coat == Characters.Solalion ? 13.8 : 15.8;
                double midY = coat == Characters.Solalion ? 15.2 : 18.8;
                if (tz > 0.35 && ty > minY && ty < maxY)
                {
                    double ex = Math.Abs(tx) - midX;
                    double swirlY = midY + ex * 0.42 - 0.14 * ex * ex;
                    if (Math.Abs(ex) < 2.2 && Math.Abs(ty - swirlY) < 0.85)
                        return Velvet(Blend(baseColor, coat == Characters.Solalion ? stripe : pupil, .78), shade);
                }
            }
            else if (coat == Characters.Norman)
            {
                if (tz > -0.2 && Math.Abs(Math.Abs(tx) - 10.4) < 3.2 && Math.Abs(ty - 18.0) < 3.2)
                    return Velvet(RGB(0xf7a4b2), shade);
            }
            else if (spec.Ears == EarKind.CatPointed || spec.Ears == EarKind.FoxTall || spec.Ears == EarKind.SpitzPoint)
            {
                // Emberfox, RedFox & Galewolf: sleek smooth dark ear tips!
                if ((coat == Characters.Emberfox || coat == Characters.RedFox) && ty > 27.2)
                    baseColor = Blend(baseColor, (coat == Characters.RedFox && (coatVar != 0 || look.HasCustomMark)) ? stripe : RGB(0x281e1c), Ease.Ramp(ty, 27.2, 33.0) * 0.88);
                else if (coat == Characters.Galewolf && ty > 26.8)
                    baseColor = Blend(baseColor, stripe, Ease.Ramp(ty, 26.8, 32.8) * 0.86);
                bool isSlopEar = coat == Characters.Gidget || coat == Characters.Chloe;
                double topLim = spec.Ears == EarKind.SpitzPoint ? 28.6 : coat == Characters.Chloe ? 23.0 : spec.Ears == EarKind.FoxTall ? 31.5 : 28.5;
                double midX = spec.Ears == EarKind.SpitzPoint ? 17.8 : coat == Characters.Chloe ? 7.6 : spec.Ears == EarKind.FoxTall ? 12.8 : 12.4;
                double botLim = spec.Ears == EarKind.SpitzPoint ? 23.8 : coat == Characters.Chloe ? 12.4 : 15.2;
                double zLim = spec.Ears == EarKind.SpitzPoint ? 0.5 : coat == Characters.Chloe ? 0.3 : 1.3;
                double yMid = spec.Ears == EarKind.SpitzPoint ? 25.8 : coat == Characters.Chloe ? 16.8 : spec.Ears == EarKind.FoxTall ? 20.8 : 19.2;
                double slope = spec.Ears == EarKind.SpitzPoint ? .42 : coat == Characters.Chloe ? .34 : .35;
                if (ty > botLim && ty < topLim && tz > zLim)
                {
                    double ax = Math.Abs(tx) - midX;
                    if (Math.Abs(ax) < (topLim + 0.4 - ty) * slope && ax * ax + (ty - yMid) * (ty - yMid) * .24 < 12.5)
                    {
                        int innerCol = coat == Characters.Voltpaw ? RGB(0xffc83d)
                                     : coat == Characters.Duskclaw ? RGB(0x645299)
                                     : coat == Characters.Emberfox ? RGB(0x3a2019)
                                     : coat == Characters.Galewolf ? accCol
                                     : coat == Characters.RedFox ? accCol
                                     : coat == Characters.Gidget ? ((coatVar != 0 || look.HasCustomMark) ? Blend(accCol, RGB(0xffd4e2), 0.38) : RGB(0xffb8cc))
                                     : coat == Characters.Chloe ? ((coatVar != 0 || look.HasCustomMark) ? accCol : RGB(0xc29cb0))
                                     : peach;
                        double innerK = (coat == Characters.Voltpaw || coat == Characters.Duskclaw || coat == Characters.Emberfox || coat == Characters.RedFox || coat == Characters.Galewolf) ? .86
                                      : coat == Characters.PawBlack || coat == Characters.SantaPaws ? .74 : coat == Characters.Chloe ? .62 : isSlopEar ? .76 : .74;
                        return Velvet(Blend(baseColor, innerCol, innerK), shade);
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
            if (coat == Characters.Tideguin)
            {
                if (leg < 2)
                {
                    // Tideguin: cobalt hydro-flippers with glowing aqua speed cuffs!
                    double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
                    double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
                    if (d < 6.4) lcol = accCol;
                    else if (d < 8.0) lcol = pupil;
                    else lcol = stripe;
                }
                else
                {
                    // Tideguin: vibrant coral-orange webbed feet matching his coral beak!
                    V pc = pawCenters[leg];
                    Axes pa = pawAxes[leg];
                    double px = qx - pc.x, py = qy - pc.y, pz = qz - pc.z;
                    double lx = px * pa.side.x + py * pa.side.y + pz * pa.side.z;
                    double lz = px * pa.nose.x + py * pa.nose.y + pz * pa.nose.z;
                    lcol = accCol2;
                    if (lz > 0.5 && (Math.Abs(lx - 1.65) < 0.36 || Math.Abs(lx + 1.65) < 0.36))
                        lcol = Blend(accCol2, RGB(0x9a4208), 0.52);
                }
            }
            else
            {
                double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
                double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
                // Crisp Superhero Gloves & Boots with sleek contrasting cuff band (all 4 paws!)
                int cuffCol = coat == Characters.Frostbun ? RGB(0xe6f8ff) : accCol2;
                if (d < 9.4) lcol = accCol;
                else if (d < 11.4) lcol = cuffCol;
                else if (d < 12.2) lcol = pupil;
                else lcol = stripe;
            }
        }
        else if (coat == Characters.PawWhite && leg < 2)
        {
            // Delicate cool-lavender underside contour on PawWhite's snowy front paws for crisp 3D depth!
            V pc = pawCenters[leg];
            double pdx = qx - pc.x, pdy = qy - pc.y, pdz = qz - pc.z;
            double down = pdx * body.up.x + pdy * body.up.y + pdz * body.up.z;
            if (down < -0.2)
                lcol = Blend(fur, RGB(0xc2c5dc), Ease.Ramp(-down, 0.2, 3.4) * 0.68);
        }
        else if (coat == Characters.Rakko)
        {
            // Canon Rakko: crisp dark espresso sea-otter arms & feet (tight clean shoulder transition, zero muddy smudge over white cape!)
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
            lcol = Blend(fur, stripe, Ease.Ramp(d, 11.4, 8.8));
        }
        else if (coat >= Characters.Chiikawa && coat <= Characters.Furuhonya && leg < 2)
        {
            // Subtle volumetric underside contour on Chibi marshmallow front arms so they read cleanly in 3D!
            V pc = pawCenters[leg];
            double pdx = qx - pc.x, pdy = qy - pc.y, pdz = qz - pc.z;
            double down = pdx * body.up.x + pdy * body.up.y + pdz * body.up.z;
            if (down < -0.2)
                lcol = Blend(fur, shadeLo, Ease.Ramp(-down, 0.2, 3.0) * 0.65);
        }
        else if (coat == Characters.Buddy)
        {
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
            lcol = Blend(fur, stripe, Ease.Ramp(d, 13.5, 6.2));
        }
        else if (coat == Characters.Norman)
        {
            // Norman (1:1 Norman_transparent.png!): tiny dusty pink-grey toes barely peeking at bottom front!
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
            lcol = Blend(stripe, RGB(0xc8a4a2), Ease.Ramp(d, 8.0, 3.2));
        }
        else if (coat == Characters.Gidget && leg < 2)
        {
            // Crisp volumetric CGI contour shading on Gidget's dainty white front paws so they NEVER wash out into her white fluff!
            V pc = pawCenters[leg];
            double pdx = qx - pc.x, pdy = qy - pc.y, pdz = qz - pc.z;
            double down = pdx * body.up.x + pdy * body.up.y + pdz * body.up.z;
            if (down < -0.2)
                lcol = Blend(fur, RGB(0xbbc8dc), Ease.Ramp(-down, 0.2, 3.4) * 0.72);
        }
        else if (coat == Characters.Snowball && leg < 2)
        {
            // Soft Illumination CGI shading + delicate finger separation on Snowball's tiny white bunny hands
            V pc = pawCenters[leg];
            Axes pa = pawAxes[leg];
            double pdx = qx - pc.x, pdy = qy - pc.y, pdz = qz - pc.z;
            double down = pdx * body.up.x + pdy * body.up.y + pdz * body.up.z;
            double fwd = pdx * pa.nose.x + pdy * pa.nose.y + pdz * pa.nose.z;
            double sideP = pdx * pa.side.x + pdy * pa.side.y + pdz * pa.side.z;
            if (down < -0.3)
                lcol = Blend(fur, RGB(0xb8c8df), Ease.Ramp(-down, 0.3, 3.2) * 0.58);
            if (fwd > 1.5 && down > -1.8 && down < 1.8 && (Math.Abs(sideP - 0.95) < 0.26 || Math.Abs(sideP + 0.95) < 0.26))
                lcol = Blend(lcol, RGB(0x8e9fb6), 0.52);
        }
        else if (coat == Characters.Chloe)
        {
            // Chloe (1:1 Chloe_transparent.png!): solid sleek velvety Russian-blue paws (subtle slate shading, no bright white socks!)
            V pc = pawCenters[leg];
            double pdx = qx - pc.x, pdy = qy - pc.y, pdz = qz - pc.z;
            double down = pdx * body.up.x + pdy * body.up.y + pdz * body.up.z;
            lcol = down < -0.2 ? Blend(fur, shadeLo, Ease.Ramp(-down, 0.2, 2.8) * 0.48) : fur;
        }
        else if (coat == Siamese)
        {
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double along = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
            int topFur = rootBlend > 0 ? Blend(fur, TrunkCoat(qx, qy, qz), rootBlend) : fur;
            if (coatVar == 1)
            {
                // Lynx Point: silver-slate lower paws + crisp ankle tabby bracelets!
                double w = Ease.Ramp(along, leg < 2 ? 11.5 : 13.0, 5.2);
                int baseLeg = Blend(topFur, Blend(fur, stripe, 0.35), Ease.Ramp(along, 22.0, 10.0));
                bool bracelet = (along > 10.2 && along < 12.6) || (along > 15.0 && along < 17.4) || (along > 19.6 && along < 21.6);
                lcol = bracelet ? Blend(baseLeg, stripe, 0.82) : Blend(baseLeg, stripe, w * 0.85);
            }
            else if (coatVar == 2)
            {
                // Star Point: lilac-grey stockings + crisp snowy-white toe tips!
                double w = Ease.Ramp(along, leg < 2 ? 16.8 : 19.0, 7.5);
                int sockCol = Blend(Blend(topFur, Blend(fur, stripe, 0.45), Ease.Ramp(along, 23, 12)), stripe, w);
                lcol = along < 7.2 ? Blend(sockCol, RGB(0xffffff), Ease.Ramp(along, 7.2, 5.2)) : sockCol;
            }
            else
            {
                double w = Ease.Ramp(along, leg < 2 ? 16.5 : 18.8, 7);
                lcol = Blend(Blend(topFur, RGB(0xa87e64), Ease.Ramp(along, 23, 11)), stripe, w);
            }
        }
        else if (IsOtherClassicCat(coat) && coatVar != 0)
        {
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double along = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
            int topFur = rootBlend > 0 ? Blend(fur, TrunkCoat(qx, qy, qz), rootBlend * .85) : fur;
            if (coatVar == 1)
            {
                // Tuxedo / White Socks: all 4 paws wear crisp snowy mittens with delicate 3D underside depth!
                int sockCol = (coat == Characters.PawBlack || coat == Characters.SantaPaws) && look.HasCustomMark ? stripe : RGB(0xfdfcf9);
                double sockLim = leg < 2 ? 11.4 : 12.6;
                double sockK = Ease.Ramp(along, sockLim + 1.8, sockLim - 1.4);
                V pc = pawCenters[leg];
                double down = (qx - pc.x) * body.up.x + (qy - pc.y) * body.up.y + (qz - pc.z) * body.up.z;
                if (sockK > 0.25 && down < -0.2)
                    sockCol = Blend(sockCol, RGB(0xc5cadc), Ease.Ramp(-down, 0.2, 3.4) * 0.62);
                lcol = Blend(topFur, sockCol, sockK);
            }
            else
            {
                // Blaze / Tabby: crisp horizontal tabby bracelets on all 4 legs
                lcol = topFur;
                if ((along > 7.5 && along < 10.2) || (along > 13.0 && along < 15.8))
                    lcol = Blend(lcol, stripe, 0.88);
            }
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
        else if (coat == Characters.RedFox)
        {
            // RedFox: signature dark charcoal socks on all 4 paws!
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
            lcol = Blend(fur, stripe, Ease.Ramp(d, 14.8, 8.2));
        }
        else if (coat == Characters.RedPanda)
        {
            // RedPanda: dark chocolate-brown legs & paws blending softly into cinnamon shoulders!
            lcol = rootBlend > 0 ? Blend(stripe, fur, rootBlend * 0.65) : stripe;
        }
        else if (coat == Characters.CoralCrab)
        {
            if (leg < 2)
            {
                // Glossy vibrant coral-vermilion pincers with warm peach-cream inner pincer ridge (gleaming gold ridge & tip on V2!)
                V pc = pawCenters[leg];
                double down = (qx - pc.x) * body.up.x + (qy - pc.y) * body.up.y + (qz - pc.z) * body.up.z;
                double fwdP = (qx - pc.x) * body.nose.x + (qy - pc.y) * body.nose.y + (qz - pc.z) * body.nose.z;
                if (coatVar == 2 && fwdP > 3.2)
                    lcol = Blend(accCol, accCol2, Ease.Ramp(fwdP, 3.2, 6.2) * 0.85);
                else
                    lcol = down < -1.2 ? Blend(accCol, accCol2, Ease.Ramp(-down, 1.2, 4.2) * (coatVar == 2 ? 0.82 : 0.58)) : accCol;
            }
            else
            {
                lcol = id >= Tip ? Blend(fur, coatVar == 2 ? accCol2 : shadeLo, coatVar == 2 ? 0.55 : 0.30) : fur;
            }
        }
        else if (coat == Characters.GoldenDog)
        {
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
            lcol = Blend(fur, accCol, Ease.Ramp(d, 11.5, 4.5) * 0.42);
        }
        else if (coat == Characters.Capybara)
        {
            double pdx = qx - pw.x, pdy = qy - pw.y, pdz = qz - pw.z;
            double d = Math.Sqrt(pdx * pdx + pdy * pdy + pdz * pdz);
            lcol = Blend(fur, stripe, Ease.Ramp(d, 13.0, 5.5) * 0.78);
        }
        else if (coat == Characters.Penguin)
        {
            if (leg < 2)
            {
                // Emperor Penguin flippers: glossy slate-navy outer blade with delicate pale ice-white inner edge!
                double pdx = qx - m.x, pdy = qy - m.y, pdz = qz - m.z;
                double sideIn = (leg == 0 ? -1.0 : 1.0) * (pdx * body.side.x + pdy * body.side.y + pdz * body.side.z);
                lcol = sideIn > 1.0 ? Blend(fur, RGB(0xdbe8f7), Ease.Ramp(sideIn, 1.0, 4.5) * 0.45) : fur;
            }
            else
            {
                // Vibrant Emperor Penguin orange webbed feet with subtle dark-orange toe-webbing grooves!
                V pc = pawCenters[leg];
                Axes pa = pawAxes[leg];
                double px = qx - pc.x, py = qy - pc.y, pz = qz - pc.z;
                double lx = px * pa.side.x + py * pa.side.y + pz * pa.side.z;
                double lz = px * pa.nose.x + py * pa.nose.y + pz * pa.nose.z;
                lcol = accCol;
                if (lz > 0.5 && (Math.Abs(lx - 1.65) < 0.36 || Math.Abs(lx + 1.65) < 0.36))
                    lcol = Blend(accCol, RGB(0xa84c08), 0.52);
            }
        }

        if (id >= Tip && spec.Face != FaceKind.Chiikawa && spec.Costume == CostumeKind.None &&
            coat != Characters.CoralCrab && coat != Characters.Penguin && coat != Characters.Capybara)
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

    // Shared sleek wrap-around glowing HUD HeroVisor renderer (works seamlessly across Feline, Penguin, RedPanda & Capybara!)
    bool TryHeroVisor(double tx, double ty, double tz, out int visorCol)
    {
        visorCol = 0;
        if (spec.Costume != CostumeKind.HeroVisor) return false;
        double x = Math.Abs(tx);
        double frontMix = Ease.Ramp(tz, -1.5, 5.5);

        double frontTop, frontBot, rearTop, rearBot;
        if (spec.Face == FaceKind.Penguin)
        {
            // Tideguin: sleek aqua HUD visor cleanly above his coral-orange beak (ty in [0.8..6.4])!
            frontTop = 6.5 - 0.012 * x * x;
            frontBot = 0.8 + 0.010 * x * x + 0.55 * Math.Exp(-(x * x) / 14.0);
            rearTop = 5.4; rearBot = 2.0;
        }
        else if (coat == Characters.Galewolf)
        {
            // Galewolf: aerodynamic angular emerald-mint speed visor lifting toward outer wings!
            double wingLift = Math.Max(0, x - 6.0) * 0.28 - Math.Max(0, x - 14.5) * 0.45;
            frontTop = 6.2 + wingLift - 0.90 * Math.Exp(-(x * x) / 12.0);
            frontBot = -1.2 + wingLift * 0.85 + 1.45 * Math.Exp(-(x * x) / 9.0);
            rearTop = 4.9; rearBot = 1.2;
        }
        else
        {
            // Pulsechip (and generic visor): sleek synthwave cyber-visor framing eyes cleanly!
            frontTop = 6.0 + Math.Max(0, x - 8.5) * 0.14 - 0.55 * Math.Exp(-(x * x) / 14.0);
            frontBot = -0.8 + Math.Max(0, x - 8.5) * 0.24 + 1.05 * Math.Exp(-(x * x) / 10.0);
            rearTop = 4.8; rearBot = 1.2;
        }

        double topEdge = Ease.Mix(rearTop, frontTop, frontMix);
        double botEdge = Ease.Mix(rearBot, frontBot, frontMix);
        if (ty > topEdge + 0.85 || ty < botEdge - 0.85) return false;

        bool inside = ty <= topEdge && ty >= botEdge;
        bool onFrame = !inside || ty > topEdge - 0.72 || ty < botEdge + 0.72;
        if (onFrame)
        {
            visorCol = pupil;
            return true;
        }
        if (tz < 1.5)
        {
            // Smooth matte dark frame strap wrapping cleanly around sides & back of skull
            visorCol = Blend(stripe, pupil, 0.38);
            return true;
        }

        // Luminous front HUD visor glass with animated scanline & expressive holographic eye arcs!
        double midY = (topEdge + botEdge) * 0.5;
        double halfH = Math.Max(0.8, (topEdge - botEdge) * 0.5);
        double ny = (ty - midY) / halfH; // -1 .. +1
        int mainGlow = look.HasCustomEye ? iris
                     : coat == Characters.Tideguin ? RGB(0x00e8ff)
                     : coat == Characters.Galewolf ? RGB(0x1ee09e)
                     : Blend(RGB(0x00f0ff), RGB(0xff2e93), Ease.Limit(0.5 + tx / 26.0));
        int deepGlass = Blend(mainGlow, pupil, 0.45);
        int glass = ny > 0.0
            ? Blend(mainGlow, RGB(0xffffff), Ease.Ramp(ny, 0.15, 0.95) * 0.42)
            : Blend(mainGlow, deepGlass, Ease.Ramp(-ny, 0.0, 0.95) * 0.55);

        // Animated holographic HUD expression arcs (happy smile, sleep blink, dizzy spiral) inside visor!
        if (tz > 7.0)
        {
            V eye = tx > 0 ? leftEye : rightEye;
            double eu = tx - eye.x, ev = ty - midY;
            if (Math.Abs(eu) < 4.4)
            {
                if (p.dizzy > .12 && eu * eu + ev * ev < 9.5)
                {
                    if (Math.Cos(Math.Atan2(ev, eu) - Math.Sqrt(eu * eu + ev * ev) * 3.0 + p.phase * Ease.Tau) > 0.1)
                    { visorCol = RGB(0xffffff); return true; }
                }
                else if (p.open < .19 || p.happy > .67)
                {
                    double k = p.happy > .5 ? 1.0 : -0.85;
                    double arc = (0.75 - 0.12 * eu * eu) * k;
                    if (Math.Abs(ev - arc) < 0.72)
                    { visorCol = RGB(0xffffff); return true; }
                }
            }
        }

        // Crisp specular reflection slit + subtle elemental charge pulse!
        double scanShift = Math.Sin(beat * 4.5 + (coat == Characters.Pulsechip ? p.musicPeak * 6.0 : 0.0)) * 0.22;
        double diagGlint = Math.Abs((tx - 4.5) * 0.28 - (ty - midY));
        double charge = Ease.Limit(Math.Max((p.wind - 0.50) * 1.3, Math.Max(p.spark * 0.85, coat == Characters.Pulsechip ? p.musicPeak * 1.2 : 0.0)));
        if (Math.Abs(ny - (0.36 + scanShift)) < 0.18 || (tz > 8.0 && diagGlint < 0.72))
            glass = Blend(glass, RGB(0xffffff), 0.52 + 0.25 * charge);
        visorCol = glass;
        return true;
    }

    int MarkingsFeline(double tx, double ty, double tz)
    {
        double x = Math.Abs(tx);

        // Sleek sculpted Superhero Cowls (HeroHood), Smooth Winged Domino Masks (HeroSuitMask) & Visors (HeroVisor)!
        if (spec.Costume == CostumeKind.HeroHood)
        {
            // Sculpted Batman/Panther-style hero cowl with smooth contoured open lower muzzle (ZERO side-cheek notch!)
            double bridgeDip = 1.65 * Math.Exp(-(x * x) / 8.5);
            double muzzleArc = -2.2 - bridgeDip - 0.045 * x * x;
            double muzzleOval = (x * x) / 108.0 + (ty + 7.4) * (ty + 7.4) / 48.0;
            double muzzleZ = Ease.Ramp(tz, 5.2, 7.6);
            if (muzzleZ > 0.02 && ty < muzzleArc && muzzleOval < 1.0)
                return Blend(stripe, fur, muzzleZ * Ease.Ramp(muzzleOval, 1.0, 0.84));

            int trimCol = (coatVar != 0 || look.HasCustomMark) ? accCol
                        : coat == Characters.Voltpaw ? RGB(0xffca2c)
                        : coat == Characters.Duskclaw ? RGB(0x7a56e8)
                        : accCol;
            int browAccent = (coatVar != 0 || look.HasCustomMark) ? accCol2
                           : coat == Characters.Voltpaw ? RGB(0x3ad4ff)
                           : coat == Characters.Duskclaw ? RGB(0x7cf0b4)
                           : accCol2;
            // Crisp cowl edge piping curving cleanly along the open muzzle border!
            if (tz > 6.8 && Math.Abs(ty - muzzleArc) < 0.78 && x < 10.6 && muzzleOval < 1.18)
                return trimCol;
            // Sleek contrasting hero brow-chevron piping ABOVE the eyes + sharp forehead V-bolt emblem!
            if (tz > 8.0 && ty > 5.8 && ty < 14.2)
            {
                double browPipeY = 7.4 + x * 0.24 - 1.1 * Math.Exp(-(x * x) / 10.0);
                if (x < 13.5 && Math.Abs(ty - browPipeY) < 0.78)
                    return trimCol;
                if (x < 4.0 && Math.Abs(ty - (9.8 + x * 0.88)) < 0.82)
                    return browAccent;
            }
            return stripe;
        }
        if (spec.Costume == CostumeKind.HeroSuitMask)
        {
            // Species-authentic base fur (Emberfox snowy lower fox cheeks, Bouldor warm tan bear muzzle, Solalion sunlit muzzle!)
            int baseFur = fur;
            if (coat == Characters.Emberfox && tz > 4.2 && ty < -2.6 && (x * x) / 290.0 + (ty + 7.5) * (ty + 7.5) / 46.0 < 1.0)
                baseFur = RGB(0xfff5e8);
            else if (coat == Characters.Bouldor && tz > 7.2 && (x * x) / 84.0 + (ty + 5.4) * (ty + 5.4) / 36.0 < 1.0)
                baseFur = RGB(0xd9b48c);
            else if (coat == Characters.Solalion && tz > 7.0 && (x * x) / 96.0 + (ty + 5.8) * (ty + 5.8) / 38.0 < 1.0)
                baseFur = RGB(0xfff2c8);

            // Smooth continuous Winged Comic-Book Domino Mask (interpolated across tz in [-1.0, 5.0] -> ZERO temple step notch!)
            double frontMix = Ease.Ramp(tz, -1.0, 5.0);
            double wingOut = Math.Max(0, x - 7.8);
            double frontTop = 6.2 + wingOut * 0.42 - 1.45 * Math.Exp(-(x * x) / 11.0) - Math.Max(0, x - 14.5) * 0.88;
            double frontBot = -3.4 + wingOut * 0.48 + 1.85 * Math.Exp(-(x * x) / 7.5) + Math.Max(0, x - 14.5) * 0.45;
            double topEdge = Ease.Mix(4.8, frontTop, frontMix);
            double botEdge = Ease.Mix(0.4, frontBot, frontMix);
            if (ty <= topEdge + 0.88 && ty >= botEdge - 0.88)
            {
                bool insideMask = ty <= topEdge && ty >= botEdge;
                bool onBorder = !insideMask || (ty > topEdge - 0.68) || (ty < botEdge + 0.68);
                if (onBorder)
                    return pupil;
                if (frontMix > 0.35 && ty > topEdge - 1.55)
                    return Blend(stripe, coat == Characters.Solalion ? RGB(0xffe078) : RGB(0xffffff), 0.18 * frontMix);
                return stripe;
            }
            return baseFur;
        }
        if (spec.Costume == CostumeKind.HeroVisor)
        {
            // Galewolf snowy-silver wolf muzzle cheeks; Pulsechip warm cyber-squirrel cream fur!
            if (coat == Characters.Galewolf && tz > 3.5 && ty < -1.8)
                return Blend(fur, RGB(0xffffff), Ease.Ramp(-ty, 1.8, 5.0) * 0.65);
            return fur;
        }

        if (coat == Siamese)
        {
            if (tz <= 1) return fur;
            double eye = (x - 7.3) * (x - 7.3) * (1 / 108.0) + (ty + .20) * (ty + .20) * (1 / 82.0);
            double nose = x * x * (1 / 138.0) + (ty + 5.0) * (ty + 5.0) * (1 / 110.0);
            double mask = eye < nose ? eye : nose;
            double depth = Ease.Ramp(tz, 1.0, 9.5);
            if (coatVar == 1)
            {
                // Lynx Point Siamese: soft silver-slate face mask + bright whisker pads + sharp forehead M + 2 cheek stripes!
                int silverHalo = Blend(fur, stripe, 0.42);
                int col = Blend(fur, silverHalo, depth * Ease.Ramp(mask, 2.25, .68));
                col = Blend(col, stripe, depth * Ease.Ramp(mask, 1.38, .28) * 0.72);
                // Soft pale spectacle rings around eyes
                double specD = (x - 7.3) * (x - 7.3) / 56.0 + (ty - 1.8) * (ty - 1.8) / 48.0;
                if (tz > 7.0 && specD < 1.15 && specD > 0.42)
                    col = Blend(col, muzzle, 0.46 * Ease.Ramp(Math.Abs(specD - 0.78), 0.36, 0.05));
                // Bright cream whisker pads on lower muzzle
                if (tz > 7.5 && ty < -2.3 && (x * x) / 76.0 + (ty + 6.4) * (ty + 6.4) / 20.0 < 1.0)
                    col = Blend(col, muzzle, 0.86);
                // Crisp dark silver-slate tabby M-marking on forehead!
                int lynxInk = Blend(stripe, RGB(0x232732), 0.42);
                if (tz > 5.0 && ty > 4.6 && ty < 15.8)
                {
                    double tU = (ty - 4.6) / 11.2;
                    double taper = Math.Sqrt(Ease.Limit(tU));
                    if (x < 0.28 + 1.05 * taper && ty > 5.2) return lynxInk;
                    double outerX = 3.20 + 3.45 * Math.Pow(tU, 0.86);
                    if (Math.Abs(x - outerX) < 0.26 + 0.95 * taper && ty > 5.0) return lynxInk;
                    if (ty > 4.8 && ty < 9.5)
                    {
                        double mU = (ty - 4.8) / 4.7;
                        double innerX = 2.05 - 0.85 * mU;
                        if (Math.Abs(x - innerX) < 0.44 * Math.Sin(mU * Math.PI)) return lynxInk;
                    }
                }
                // 2 crisp cheek tabby whisker stripes on each side!
                if (tz > 3.2 && x > 11.8 && x < 20.0 && Math.Abs(Math.Abs(ty + .18 * (x - 11.8) + 2.2) - 2.0) < 0.92)
                    return lynxInk;
                return col;
            }
            if (coatVar == 2)
            {
                // Star Point Siamese: soft lilac-grey point mask + bright luminous 4-point snow-white diamond star on forehead!
                int lilacHalo = Blend(fur, stripe, 0.46);
                int col = Blend(fur, lilacHalo, depth * Ease.Ramp(mask, 2.30, .66));
                col = Blend(col, stripe, depth * Ease.Ramp(mask, 1.54, .30));
                if (tz > 6.0 && ty > 2.6 && ty < 15.6 && x < 6.8)
                {
                    double sx = x / 5.4;
                    double sy = Math.Abs(ty - 9.0) / 5.8;
                    double starD = Math.Pow(sx, 0.72) + Math.Pow(sy, 0.72);
                    if (starD < 1.0)
                        return Blend(col, RGB(0xffffff), Ease.Ramp(starD, 1.0, 0.74));
                }
                return col;
            }
            int warm = Blend(fur, RGB(0xb88968), depth * Ease.Ramp(mask, 2.38, .70));
            return Blend(warm, stripe, depth * Ease.Ramp(mask, 1.60, .34));
        }
        if (coat == Characters.PawWhite)
        {
            if (coatVar == 0 && tz > 0 && ty > 1.5)
            {
                // Razor-crisp plump symmetrical grey heart blaze centered cleanly on PawWhite's forehead!
                double hx = x / 7.4;
                double hy = (ty - 8.5) / 5.7;
                if (hx < 1.25 && hy > -1.25 && hy < 1.25)
                {
                    double cyH = hy - 0.50 * Math.Pow(hx, 0.72);
                    double hd = hx * hx * 1.04 + cyH * cyH * 1.18;
                    if (hd < 0.74) return stripe;
                }
            }
            else if (coatVar == 2 && ty > 6.5)
            {
                // Turkish Van: twin symmetrical warm amber-peach crown ear-base patches framing a clean white center forehead blaze!
                double dxV = (x - 12.0) / 9.2;
                double dyV = (ty - 13.8) / 7.4;
                double dzV = (tz + 2.0) / 14.5;
                double vanD = dxV * dxV + dyV * dyV + dzV * dzV * 0.45;
                if (vanD < 1.18 && x > 3.6)
                    return Blend(fur, apricot, Ease.Ramp(vanD, 1.18, 0.62) * Ease.Ramp(x, 3.6, 6.2));
            }
            return fur;
        }
        if (IsOtherClassicCat(coat) && coatVar != 0)
        {
            int col = fur;
            if (coat == Characters.PawCalico)
            {
                double w = 1.4 * Math.Sin(.18 * tz);
                double dxC = tx + 11.5 - w, dyC = ty - 10.2, dzC = tz + 1.5;
                double dChar = dxC * dxC * (1 / 185.0) + dyC * dyC * (1 / 115.0) + dzC * dzC * (1 / 320.0);
                double dxG = tx - 11.8 - w, dyG = ty - 9.6, dzG = tz + .5;
                double dGing = dxG * dxG * (1 / 195.0) + dyG * dyG * (1 / 125.0) + dzG * dzG * (1 / 320.0);
                double kChar = Ease.Ramp(dChar, 1.38, .58) * Ease.Ramp(tx, 1.5, -3.0);
                double kGing = Ease.Ramp(dGing, 1.38, .58) * Ease.Ramp(tx, -1.5, 3.0);
                col = kGing > 0 ? Blend(col, apricot, kGing) : col;
                col = kChar > 0 ? Blend(col, stripe, kChar) : col;
                if (coatVar == 2 && ty > 5.0 && tz > 1.0)
                {
                    // Torbie crown hood so the bright forehead star/blaze pops crisply!
                    double hood = Ease.Ramp(ty, 5.0, 10.5) * Ease.Ramp(14.5 - x, 0.0, 5.0);
                    col = Blend(col, tx < 0 ? stripe : apricot, hood * 0.72);
                }
            }
            else if (coat == Characters.PawOrange || coat == Characters.PawSilver || coat == Characters.PawTabby || coatVar == 2)
            {
                if (tz > 5.6)
                {
                    if ((coat == Characters.PawSilver || coat == Characters.PawTabby) && ty < -2.4 && tx * tx * (1 / 72.4) + (ty + 7.2) * (ty + 7.2) * (1 / 16.6) < 1)
                        col = muzzle;
                    if (ty > 4.8 && ty < 15.6)
                    {
                        double tU = (ty - 4.8) / 10.8;
                        double taper = Math.Sqrt(Ease.Limit(tU));
                        double outerX = 3.25 + 3.45 * Math.Pow(tU, 0.86);
                        if (Math.Abs(x - outerX) < 0.24 + 0.96 * taper && ty > 5.2) col = stripe;
                        if (coatVar == 1 && x < 0.25 + 1.08 * taper && ty > 5.4) col = stripe;
                    }
                    if (x > 12.6 && x < 20.2 && Math.Abs(Math.Abs(ty + .18 * (x - 12.6) + 2.4) - 2.0) < 0.98)
                        col = stripe;
                }
            }

            if (coatVar == 1)
            {
                // Tuxedo / Socks: neat snowy-white chin & lower muzzle locket!
                if (tz > 8.0 && ty < -2.6 && (x * x) / 68.0 + (ty + 6.8) * (ty + 6.8) / 22.0 < 1.0)
                {
                    int chinCol = (coat == Characters.PawBlack || coat == Characters.SantaPaws) && look.HasCustomMark ? stripe : RGB(0xfdfcf9);
                    return Blend(col, chinCol, Ease.Ramp(tz, 8.0, 11.2));
                }
            }
            else
            {
                // Blaze / Tabby: bright tapered forehead star & nose-bridge blaze!
                if (tz > 6.4 && ty > -2.2 && ty < 14.6 && x < 5.6)
                {
                    double nt = Ease.Limit((ty + 2.2) / 16.8);
                    double bridgeW = 2.15 * Math.Sin(nt * Math.PI);
                    double starFlare = 2.65 * Math.Exp(-((ty - 9.0) * (ty - 9.0)) / 9.0);
                    double maxW = bridgeW + starFlare;
                    if (x < maxW + 0.7)
                        return Blend(col, RGB(0xfffdf8), Ease.Ramp(x, maxW + 0.7, Math.Max(0.0, maxW - 0.55)));
                }
            }
            return col;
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
            // Authentic graceful feline tabby forehead M-marking (smooth tapered center spear + twin sweeping brow-arch stripes)!
            if (ty > 4.8 && ty < 15.6)
            {
                double tU = (ty - 4.8) / 10.8;
                double taper = Math.Sqrt(Ease.Limit(tU));
                // Clean tapered center forehead spear
                if (x < 0.25 + 1.08 * taper && ty > 5.4) return stripe;
                // Sleek outer sweeping tabby stripes curving gracefully from inner brow up toward crown
                double outerX = 3.25 + 3.45 * Math.Pow(tU, 0.86);
                if (Math.Abs(x - outerX) < 0.24 + 0.96 * taper && ty > 5.2) return stripe;
                // Delicate short inner M-brow accents hugging right above the inner eye corners (classic tabby M!)
                if (ty > 4.9 && ty < 9.4)
                {
                    double mU = (ty - 4.9) / 4.5;
                    double innerX = 2.05 - 0.85 * mU;
                    if (Math.Abs(x - innerX) < 0.42 * Math.Sin(mU * Math.PI)) return stripe;
                }
            }
            // Crisp tabby cheek whisker bars!
            if (x > 12.6 && x < 20.2 && Math.Abs(Math.Abs(ty + .18 * (x - 12.6) + 2.4) - 2.0) < 0.98) return stripe;
        }
        if (coat == Characters.RedFox)
        {
            // RedFox: fiery fox-orange upper head & snout bridge + snowy-cream fluffy cheeks & lower muzzle!
            int headCol = fur;
            if (coatVar == 2 && tz > 5.0)
            {
                // Cross Fox: smoky dark charcoal bridge & brow mask framing the eyes cleanly
                double bridgeD = (x * x) / 30.0 + (ty - 1.5) * (ty - 1.5) / 54.0;
                double maskD = (x - 7.0) * (x - 7.0) / 34.0 + (ty - 1.5) * (ty - 1.5) / 28.0;
                double m = Math.Min(bridgeD, maskD);
                if (m < 1.25)
                    headCol = Blend(headCol, stripe, Ease.Ramp(m, 1.25, 0.50) * 0.76);
            }
            double cheekY = -1.6 + Math.Max(0, x - 6.0) * 0.24 - Math.Max(0, x - 15.0) * 0.45;
            if (tz > 2.5 && ty < cheekY)
                return Blend(headCol, accCol, Ease.Ramp(cheekY - ty, 0.0, 2.2) * Ease.Ramp(tz, 2.5, 6.2));
            return headCol;
        }
        if (coat == Characters.GoldenDog)
        {
            // GoldenDog: warm honey-gold head with soft creamy lower muzzle & gentle creamy eyebrow highlights!
            if (tz > 7.5 && ty < -2.6 && (x * x) / 140.0 + (ty + 6.4) * (ty + 6.4) / 40.0 < 1.0)
                return Blend(fur, accCol, 0.72);
            double browG = (x - 6.6) * (x - 6.6) / 10.5 + (ty - 7.8) * (ty - 7.8) / 4.2;
            if (tz > 8.5 && browG < 1.0)
                return Blend(fur, accCol, Ease.Ramp(browG, 1.0, 0.35) * 0.55);
            return fur;
        }
        return fur;
    }

    int MaskFeline(double tx, double ty, double tz, double shade)
    {
        int visorCol;
        if (TryHeroVisor(tx, ty, tz, out visorCol))
            return Velvet(visorCol, shade * 0.55);
        int baseColor = Velvet(MarkingsFeline(tx, ty, tz), shade);
        if (tz < 4.5) return baseColor;
        double ax = Math.Abs(tx);
        V eye = tx > 0 ? leftEye : rightEye;
        double u = (tx - eye.x) * 1.035, v = ty - eye.y;
        double rLim = eyeSize + 1.0;
        if (spec.Costume != CostumeKind.HeroVisor && Math.Abs(u) < rLim && Math.Abs(v) < rLim)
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
                // Razor-sharp Comic-Book Superhero Eye Lenses (clean angled brow cut + crisp comic outline + elemental power glow rim!)
                if (spec.Costume != CostumeKind.None)
                {
                    double inOut = (tx > 0 ? 1.0 : -1.0) * u; // negative toward nose bridge, positive toward outer wing!
                    double eu = u * 0.86;
                    double ev = (v - 0.15) * invEyeOpen * 1.16;
                    double lensD = eu * eu + ev * ev;
                    double lensR = eyeSize * 0.96;
                    double browCut = eyeSize * 0.34 + inOut * 0.36;
                    if (lensD < (lensR + 0.85) * (lensR + 0.85) && v <= browCut + 0.85)
                    {
                        bool inLens = lensD < lensR * lensR && v <= browCut;
                        bool onOutline = !inLens || v > browCut - 0.78 || lensD > (lensR - 0.82) * (lensR - 0.82);
                        if (onOutline) return pupil;
                        double normR = Math.Sqrt(lensD) / lensR;
                        int coreCol = coat == Characters.Duskclaw ? RGB(0xd8ffeb)
                                    : coat == Characters.Solalion ? RGB(0xfffbe0)
                                    : RGB(0xffffff);
                        int glowCol = look.HasCustomEye ? iris
                                    : coat == Characters.Duskclaw ? RGB(0x63ebaa)
                                    : coat == Characters.Solalion ? RGB(0xffc933)
                                    : coat == Characters.Novahound ? (v < -0.5 ? RGB(0xf0569a) : RGB(0xffd23f))
                                    : RGB(spec.PowerColor);
                        int lensCol = Blend(coreCol, glowCol, Ease.Ramp(normR, 0.24, 0.92) * (coat == Characters.Duskclaw ? 0.78 : 0.62));
                        // Crisp comic specular glint on upper-outer lens!
                        double gSq = (u + 1.15) * (u + 1.15) + (v - 0.65) * (v - 0.65);
                        if (gSq < 0.72 * eyeOpen) return RGB(0xffffff);
                        return lensCol;
                    }
                }
                else
                {
                    // Flagship 8 Cats: luminous multi-tone jewel iris + upper-lid depth shadow + vibrant lower crescent glow + razor-crisp twin catchlights!
                    if (d >= eyeRSq && d < (eyeSize + 0.56) * (eyeSize + 0.56))
                    {
                        // Delicate upper-lash & soft limbal rim framing every feline eye cleanly!
                        double lashAlpha = v > 0.6 ? 0.82 : v > -1.2 ? 0.42 : 0.22;
                        int lashCol = (coat == Characters.PawBlack || coat == Characters.SantaPaws) ? Blend(iris, pupil, 0.55) : RGB(0x281b24);
                        return Blend(baseColor, lashCol, lashAlpha);
                    }
                    if (d < eyeRSq)
                    {
                        double glow = (u + 1.38) * (u + 1.38) + (v - 1.68) * (v - 1.68);
                        double glow2 = (u - 1.45) * (u - 1.45) + (v + 1.05) * (v + 1.05);
                        if (glow < glintSq * 0.96 || glow2 < glint2Sq * 0.96) return RGB(0xffffff);
                        if (u * u * uNarrowSq + y * y >= pupilRSq)
                        {
                            double vn = v * invEyeR;
                            double rad = Math.Sqrt(d) * invEyeR;
                            // Rich upper-lid depth shadow + glowing lower crescent highlight + soft dark outer iris limbal ring!
                            int jewelDeep = look.HasCustomEye ? Blend(iris, pupil, 0.44)
                                          : (coat == Characters.PawBlack || coat == Characters.SantaPaws) ? RGB(0xc97b14)
                                          : coat == Characters.PawOrange ? RGB(0xd9821e)
                                          : coat == Characters.PawCalico ? RGB(0xb87616)
                                          : coat == Characters.PawSiamese ? RGB(0x1874c8)
                                          : coat == Characters.PawWhite ? RGB(0x238a8c)
                                          : Blend(iris, pupil, 0.42);
                            int jewelGlow = look.HasCustomEye ? Blend(iris, RGB(0xffffff), 0.58)
                                          : coat == Characters.PawSiamese ? RGB(0xd4f4ff)
                                          : coat == Characters.PawWhite ? RGB(0xbefaf5)
                                          : RGB(0xfff9de);
                            int irisCol = vn > 0.05
                                ? Blend(iris, jewelDeep, Ease.Ramp(vn, 0.05, 0.88) * 0.68)
                                : Blend(iris, jewelGlow, Ease.Ramp(-vn, 0.04, 0.86) * 0.66);
                            double limbal = Ease.Ramp(rad, 0.78, 1.0);
                            return Blend(irisCol, pupil, limbal * 0.48);
                        }
                        // Rich glossy dark pupil with subtle deep top tint!
                        return pupil;
                    }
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
            double d = (ax - 12.55) * (ax - 12.55) * (1 / 17.5) + (ty + 4.10) * (ty + 4.10) * (1 / 4.8);
            if (d < 1)
            {
                double cheekK = (coat == Characters.PawBlack || coat == Characters.SantaPaws) ? (.42 + .42 * p.blush) : (.38 + .44 * p.blush);
                int cheekCol = coat == Characters.PawOrange ? RGB(0xff7272) : RGB(0xff8692);
                return Blend(baseColor, cheekCol, cheekK * (1 - d * d));
            }
        }
        // Emberfox, RedFox & Galewolf: glossy dark fox/wolf nose perched cleanly right on the tapered 3D snout tip (visible at Front 0° & Side 90°!)
        bool foxSnout = coat == Characters.Emberfox || coat == Characters.RedFox || coat == Characters.Galewolf;
        if (foxSnout && tz > 19.2 && ax < 2.8 && ty < -3.2 && ty > -7.4)
        {
            double fnd = (ax * ax) / 6.0 + (ty + 5.1) * (ty + 5.1) / 3.5;
            if (fnd < 1.0)
                return (ty > -4.6 && ax < 1.1) ? RGB(0x4a3b38) : RGB(0x1e1514);
        }
        // GoldenDog: friendly cheerful pink retriever tongue peek when happy!
        if (coat == Characters.GoldenDog && p.mouth <= .08 && p.happy > .45 && tz > 14.0 && ax < 2.6 && ty < -4.8 && ty > -8.6)
        {
            if (tx * tx / 5.4 + (ty + 6.5) * (ty + 6.5) / 3.6 < 1.0)
                return RGB(0xf7869a);
        }
        if (ax < 3.6 && ty < -1.5 && ty > -7.2)
        {
            bool darkNose = foxSnout || coat == Characters.Bouldor || coat == Characters.Novahound || coat == Characters.GoldenDog || coat == Characters.Solalion;
            bool pinkNose = coat == Characters.PawBlack || coat == Characters.SantaPaws || coat == Siamese || coat == Characters.Frostbun || coat == Characters.Pulsechip;
            bool isBearNose = coat == Characters.Bouldor;
            double noseTop = isBearNose ? -2.35 : darkNose ? -1.85 : -1.96;
            double noseBot = isBearNose ? -5.05 : darkNose ? -4.15 : -3.95;
            double maxNoseX = isBearNose ? 2.65 : darkNose ? 2.35 : 1.72;
            if (!foxSnout && ty > noseBot && ty < noseTop && ax < (ty - noseBot + (isBearNose ? 0.45 : 0.14)) * .96 && ax < maxNoseX)
            {
                int nc = darkNose ? RGB(0x201715) : pinkNose ? RGB(0xfca4a0) : RGB(0xb86464);
                // Delicate velvet nose top sheen!
                if (ty > noseTop - 0.72 && ax < (darkNose ? 1.15 : 0.85))
                    return Blend(nc, RGB(0xffe6e6), darkNose ? 0.24 : 0.42);
                return nc;
            }
            if (p.mouth < .13 && Math.Abs(ty + (isBearNose ? 4.85 : 4.12) + p.smile * .58 - .44 * (ax - 1.5) * (ax - 1.5)) < .48 && ax < 2.98)
                return pinkNose ? RGB(0xf7b6a4) : RGB(0x5c3632);
        }
        return baseColor;
    }

    // 1:1 Illumination Snowball ("Thỏ Đại Ca" — The Secret Life of Pets 2016) CGI face shader:
    // Rebuilt directly against sewer-scene movie frames & independent 3D critique:
    // - Big close-set vertical egg-oval eyes with crisp nose bridge, upper-lid sclera shadow & sky-blue iris
    // - All 6 movie expressions with genuine 3D soft-fur folds (ZERO flat 2D stick lines, ZERO Cyclops sleep fusion!)
    // - Dainty vivid coral-pink button nose with warm SSS tint + twin plush bunny whisker-pad shading
    // - Clean closed velvet bunny muzzle at rest; deep maroon interior + wide close-set white buck teeth when grinning/snarling!
    int MaskSnowball(double tx, double ty, double tz, double shade)
    {
        int baseColor = Velvet(fur, shade);
        if (tz < 5.5) return baseColor;
        double ax = Math.Abs(tx);

        double psycho = Ease.Limit(Math.Max(p.snowPsycho, (p.slapL + p.slapR) > .04 ? 1.0 : 0.0));
        double heavy = Ease.Limit(p.snowHeavyLids);
        double squeeze = Ease.Limit(p.snowSqueeze);
        double manic = Ease.Limit(p.snowManic);
        bool isSqueeze = squeeze > 0.30;
        bool isHeavy = !isSqueeze && heavy > 0.20;
        bool isPsycho = !isSqueeze && !isHeavy && psycho > 0.25;
        bool isManic = !isSqueeze && !isHeavy && !isPsycho && manic > 0.25;
        double noseLift = p.snowNose * 0.55;

        // Soft volumetric Illumination CGI shading under plush lower cheek-jowls & sculpted side-cheek volume (90° depth!)
        if (ty < -8.0 && ty > -22.0)
            baseColor = Blend(baseColor, RGB(0xbccce2), Ease.Ramp(-ty, 8.0, 20.5) * 0.36);
        if (ax > 11.5 && ty > -12.0 && ty < 2.0 && tz > 4.0 && tz < 16.5)
        {
            double ckC = ((ax - 16.5) * (ax - 16.5)) / 42.0 + ((ty + 4.5) * (ty + 4.5)) / 48.0;
            if (ckC < 1.0)
                baseColor = Blend(baseColor, RGB(0xffffff), (1.0 - ckC) * 0.22);
            else if (ckC < 1.65 && ty < -5.5)
                baseColor = Blend(baseColor, RGB(0xb8c8de), (1.65 - ckC) * 0.24);
        }

        // Subtle warm SSS rosy skin glow around nose bridge & lower eye crease
        if (tz > 14.0 && ax < 4.5 && ty > -3.5 && ty < 2.5)
        {
            double sss = 1.0 - Math.Min(1.0, (tx * tx / 20.0 + (ty + 0.5) * (ty + 0.5) / 9.0));
            if (sss > 0) baseColor = Blend(baseColor, RGB(0xffebe9), sss * 0.16);
        }

        // Soft volumetric 3D brow-furrow shadow & sculpted bridge pinch during Psycho / Squeeze Scream
        double furrowAmt = Math.Max(psycho, squeeze);
        if (furrowAmt > 0.20 && tz > 12.5 && ax < 6.8 && ty > 1.5 && ty < 14.2)
        {
            double fd = (tx * tx) / 26.0 + (ty - 5.6) * (ty - 5.6) / 22.0;
            if (fd < 1.0)
                baseColor = Blend(baseColor, RGB(0x96aac6), (1.0 - fd) * 0.62 * furrowAmt);
            double scowlV = Math.Abs(ty - (3.5 + ax * 0.65));
            if (ax < 3.6 && scowlV < 0.52)
                baseColor = Blend(baseColor, RGB(0x6d7f9a), (1.0 - scowlV / 0.52) * 0.48 * furrowAmt);
            // Extra soft V-strain forehead creases when squeezing eyes tightly shut to yell (00:25.2)!
            if (squeeze > 0.25 && ax > 0.8 && ax < 5.6 && ty > 7.8 && ty < 13.4)
            {
                double strV = Math.Abs(ty - (8.4 + ax * 0.72));
                if (strV < 0.95)
                    baseColor = Blend(baseColor, RGB(0x8da0bc), (1.0 - strV / 0.95) * 0.44 * squeeze);
            }
        }

        // 1. BIG VERTICAL EGG-OVAL ILLUMINATION EYES (tx < 0 = viewer's LEFT eye, tx > 0 = viewer's RIGHT eye)
        V eye = tx > 0 ? leftEye : rightEye;
        bool viewerRightEye = tx > 0;
        double rawU = tx - eye.x;
        double rawV = ty - eye.y;
        double eggTop = rawV > 0 ? (1.0 + 0.08 * Ease.Limit(rawV / eyeSize)) : 1.0;
        double u = rawU * 1.15 * eggTop;
        double v = rawV * 0.88;
        double rLim = eyeSize + 2.4;
        if (Math.Abs(rawU) < rLim && Math.Abs(rawV) < rLim * 1.22)
        {
            if (p.dizzy > .12)
            {
                double d2 = u * u + v * v;
                if (d2 < eyeRSq)
                {
                    double d = Math.Sqrt(d2);
                    if (Math.Cos(Math.Atan2(v, u) - d * 3.05 + p.phase * Ease.Tau) > .05) return RGB(0x1f2b3d);
                }
            }
            else if (isSqueeze)
            {
                // Soft sculpted 3D furry squeezed-shut scream folds (00:25.2 — ZERO harsh straight "> <" stick lines!)
                if (Math.Abs(rawU) < eyeSize * 0.68 && ax > 1.45)
                {
                    double su = viewerRightEye ? -rawU : rawU; // + toward nose bridge
                    double norm = su / (eyeSize * 0.68);       // [-1 .. +1]
                    // Gentle curved fur pinch crease dipping slightly toward inner bridge
                    double creaseY = -0.55 - 1.35 * norm + 0.85 * norm * norm;
                    double dyC = rawV - creaseY;
                    double ady = Math.Abs(dyC);
                    if (ady < 0.45)
                        return Blend(baseColor, RGB(0x5c6d87), (1.0 - ady / 0.45) * 0.82);
                    if (ady < 2.6)
                    {
                        // Soft pillowed upper brow & lower cheek fur folds pushing into the crease!
                        double foldAO = (1.0 - ady / 2.6);
                        return Blend(baseColor, RGB(0x9fb2cc), foldAO * foldAO * 0.62);
                    }
                }
            }
            else if (!isPsycho && !isHeavy && !isManic && (p.open < .19 || p.happy > .67))
            {
                // Strictly separated cute sleeping / blissful closed eyes (guaranteed crisp white nose bridge, ZERO Cyclops fusion!)
                if (Math.Abs(rawU) < eyeSize * 0.58 && ax > 1.65)
                {
                    double nu = rawU / (eyeSize * 0.58);
                    double k = p.happy > .5 ? 1.0 : -0.82;
                    double arc = (1.15 - 1.85 * nu * nu) * k;
                    double dArc = Math.Abs(rawV - arc);
                    if (dArc < 0.62) return RGB(0x55525f);
                    if (dArc < 1.85) return Blend(baseColor, RGB(0xb8c6db), (1.0 - dArc / 1.85) * 0.48);
                }
            }
            else
            {
                double effInvOpen = (isPsycho || isHeavy || isManic) ? 1.0 : invEyeOpen;
                double effOpen = (isPsycho || isHeavy || isManic) ? 1.0 : eyeOpen;
                double y = v * effInvOpen;
                double d = u * u + y * y;

                // Expression-driven sculpted 3D white-fur eyelids
                double upperLidY = eyeSize + 1.6;
                double lowerLidY = -eyeSize - 1.6;
                if (isHeavy)
                {
                    // Heavy-lidded sarcastic curved eyelid (00:20.8: curved over eye dome + subtle asymmetry, NEVER ruler-flat!)
                    double domeCurve = 1.65 - 0.045 * rawU * rawU + (viewerRightEye ? -rawU * 0.14 : rawU * 0.06);
                    upperLidY = Ease.Mix(eyeSize + 1.2, domeCurve, heavy);
                    lowerLidY = -eyeSize * 0.84 + 0.02 * rawU * rawU;
                }
                else if (isPsycho)
                {
                    // Curved 3D overhanging Illumination brow ridge + fierce asymmetric snarl squint (00:22.2, 00:24.1, 00:28.1)!
                    double inward = viewerRightEye ? -rawU : rawU; // + toward bridge, - toward outer temple
                    double asym = (p.snowAngerFx > 0.30 || p.mouth > 0.72) && viewerRightEye ? -1.15 : 0.0;
                    double arch = 1.65 - inward * 0.58 - 0.025 * rawU * rawU + asym;
                    upperLidY = Ease.Mix(eyeSize + 1.2, arch, psycho);
                    // Cheek push-up lower lid squeezing up sharply when snarling!
                    double cheekPush = -3.15 + inward * 0.16 - asym * 0.45 - 0.02 * rawU * rawU;
                    lowerLidY = Ease.Mix(-eyeSize - 1.2, cheekPush, psycho);
                }
                else if (isManic)
                {
                    // Joyful "Follow me!" bright eyes + happy smiling cheek push-up curve (00:31.3)!
                    upperLidY = eyeSize + 1.5;
                    lowerLidY = -eyeSize * 0.56 - 0.025 * rawU * rawU + (viewerRightEye ? -rawU * 0.10 : rawU * 0.10);
                }
                else
                {
                    // Cute innocent tall vertical glossy oval (00:00.2, 00:30.7)
                    upperLidY = eyeSize + 1.5;
                    lowerLidY = -eyeSize * 0.90;
                }

                // Sculpted velvety white-fur eyelids with volumetric shadow ridge
                if (d < (eyeSize + 1.8) * (eyeSize + 1.8))
                {
                    if (v > upperLidY)
                    {
                        if (v < upperLidY + 0.50 && d < (eyeSize + 0.32) * (eyeSize + 0.32))
                            return RGB(0x3a485e);
                        if (v < upperLidY + 2.45 && d < (eyeSize + 1.6) * (eyeSize + 1.6))
                            return Blend(baseColor, RGB(0x96a9c4), (1.0 - (v - upperLidY) / 2.45) * (isPsycho ? 0.68 : isHeavy ? 0.62 : 0.48));
                        return baseColor;
                    }
                    if (v < lowerLidY)
                    {
                        if (v > lowerLidY - 0.40 && d < (eyeSize + 0.28) * (eyeSize + 0.28))
                            return Blend(baseColor, RGB(0x889ab2), isPsycho ? 0.66 : 0.46);
                        if (v > lowerLidY - 1.85 && d < (eyeSize + 1.25) * (eyeSize + 1.25))
                            return Blend(baseColor, RGB(0xb6c5dc), (1.0 - (lowerLidY - v) / 1.85) * 0.46);
                        return baseColor;
                    }
                }

                // Delicate upper lash rim + soft socket crease (no heavy dark circle around bottom!)
                if (d >= eyeRSq && d < (eyeSize + .46) * (eyeSize + .46))
                {
                    double rimAlpha = v > 1.8 ? 0.58 : v > -0.5 ? 0.26 : 0.14;
                    return Blend(baseColor, RGB(0x4a5b74), rimAlpha);
                }

                if (d < eyeRSq)
                {
                    // Parallel converged Illumination eye gaze (NEVER cross-eyed!)
                    double gShiftX = Ease.Bound(p.gazeX * 1.40, -1.85, 1.85);
                    double gShiftY = Ease.Bound(p.gazeY * 1.15, -1.45, 1.45);
                    double shiftX = isHeavy
                        ? (viewerRightEye ? 0.85 : 0.55)       // glancing sideways-down sarcastically (00:20.8)
                        : isPsycho
                            ? (viewerRightEye ? 1.15 : -0.65) - gShiftX * 0.45
                            : isManic
                                ? (viewerRightEye ? 1.95 : 1.35) // playful side-up glance like 00:31.3!
                                : -gShiftX * 0.72;               // clean straight/parallel natural gaze!
                    double shiftY = isHeavy
                        ? 1.15  // looking gently down under curved heavy lids!
                        : isPsycho
                            ? -0.25 - gShiftY * 0.35 // Kubrick stare glancing UP from under furrowed brow!
                            : isManic
                                ? -0.45
                                : 0.15 - gShiftY * 0.65;

                    double iu = (rawU + shiftX) * 1.05;
                    double iv = (rawV + shiftY) * 1.00;
                    double id2 = iu * iu + iv * iv;

                    // Authentic Illumination proportion: ~58-66% luminous white sclera + vibrant sky-blue iris!
                    double irisR = eyeSize * (isPsycho ? 0.43 : isHeavy ? 0.45 : isManic ? 0.48 : 0.47);
                    double pupR  = irisR * (isPsycho ? 0.54 : isHeavy ? 0.58 : (0.61 + 0.04 * Math.Max(0, p.pupil)));

                    // Crisp glossy catchlights
                    double g1 = (iu + irisR * .34) * (iu + irisR * .34) + (iv - irisR * .36) * (iv - irisR * .36);
                    double g2 = (iu - irisR * .32) * (iu - irisR * .32) + (iv + irisR * .32) * (iv + irisR * .32);
                    double g1R = isPsycho ? 0.72 : 1.20;
                    if (g1 < g1R * effOpen || (!isPsycho && !isHeavy && g2 < .24 * effOpen)) return RGB(0xffffff);

                    if (id2 < pupR * pupR) return RGB(0x090f1a);
                    if (id2 < irisR * irisR)
                    {
                        double rad = Math.Sqrt(id2) / irisR;
                        double rimDark = Ease.Ramp(rad, .72, 1.0);
                        int loCol = look.HasCustomEye ? Blend(iris, RGB(0xffffff), 0.28) : RGB(0x62bcff);
                        int hiCol = look.HasCustomEye ? Blend(iris, pupil, 0.40) : RGB(0x1b62c8);
                        int irisCol = Blend(loCol, hiCol, Ease.Limit(.22 + (iv / irisR) * .62));
                        return Blend(irisCol, RGB(0x0d2d62), rimDark * .84);
                    }
                    // Luminous white sclera with REAL volumetric upper-eyelid cast shadow (Kubrick depth + spherical shading!)
                    double lidShadow = (isPsycho || isHeavy)
                        ? Ease.Ramp(v - (upperLidY - 2.65), 0.0, 2.65)
                        : Ease.Ramp(v, eyeSize * .32, eyeSize * .98);
                    double rimShadow = Ease.Ramp(Math.Sqrt(d) / eyeSize, .78, 1.0);
                    return Blend(RGB(0xffffff), RGB(0xb4c4dc), Math.Max(lidShadow * (isPsycho ? .84 : isHeavy ? .78 : .52), rimShadow * .34));
                }
            }
        }

        // 2. DAINTY VIVID CORAL-PINK BUTTON NOSE (clearly readable at BOTH 2x zoom AND 1x desktop & Sleep!)
        double nty = ty - noseLift;
        if (tz > 13.5 && ax < 3.0 && nty > -1.95 && nty < 1.15)
        {
            double ny = nty + 1.85;
            double topArc = nty > 0.20 ? Math.Sqrt(Math.Max(0, 1.0 - ((nty - 0.20) / 0.95) * ((nty - 0.20) / 0.95))) : 1.0;
            double maxHalf = Math.Min(2.70, ny * 1.24) * topArc;
            if (ny > 0 && ax < maxHalf)
            {
                if (nty > -0.15 && ax < 1.25) return RGB(0xffc6d2);
                if (ny < 0.46) return RGB(0xc2586c);
                return RGB(0xf07c90);
            }
        }

        // 3. AUTHENTIC ILLUMINATION MOUTH & WIDE CLOSE-SET BUCK TEETH (ZERO LIPSTICK OUTLINE!)
        bool openAngry = (isPsycho || isSqueeze) && (p.mouth > .14 || psycho > .45 || isSqueeze);
        bool openHappy = !openAngry && (isManic || p.mouth > .18 || (isHeavy && p.mouth > .12));

        if (openAngry && ax < 11.4 && ty < -1.6 && ty > -14.2)
        {
            // Mode A — FIERCE BOSS SNARL / SCREAM (00:13.3, 00:22.2, 00:24.1, 00:25.2, 00:28.1)
            // Placed cleanly on the forward-facing muzzle/chin plane so mouth + dark throat + tongue NEVER tuck away!
            double halfW = isSqueeze ? 8.2 : 8.6;
            double uX = tx / halfW;
            if (Math.Abs(uX) < 1.0)
            {
                double archL = Math.Exp(-((tx + 3.0) * (tx + 3.0)) / 18.0) * (isSqueeze ? 1.5 : 2.3);
                double archR = Math.Exp(-((tx - 3.6) * (tx - 3.6)) / 18.0) * 0.7;
                double topLim = -3.7 + archL + archR - uX * uX * 1.9;
                double botLim = (isSqueeze ? -11.4 : -10.8) + Math.Pow(Math.Abs(uX), 2.4) * 4.2 + (tx > 0 ? tx * 0.12 : 0.0);
                if (ty < topLim + 0.75 && ty > botLim - 0.75)
                {
                    if (ty >= topLim || ty <= botLim)
                    {
                        double edgeD = ty >= topLim ? (ty - topLim) : (botLim - ty);
                        return Blend(baseColor, RGB(0x9aaac2), (1.0 - edgeD / 0.75) * 0.56);
                    }
                    // Wide close-set rounded-square bunny buck teeth with subtle upper-lip shadow!
                    if (ty > topLim - 2.95 && ty < topLim - 0.05 && tx > -2.45 && tx < 2.75)
                    {
                        if (Math.Abs(tx - 0.15) < 0.16) return RGB(0x522028);
                        double rootSh = Ease.Ramp(ty, topLim - 1.0, topLim - 0.05) * 0.22;
                        if (tx < -2.22 || tx > 2.52 || ty < topLim - 2.65) return RGB(0xd6dfec);
                        return Blend(RGB(0xffffff), RGB(0xcad4e4), rootSh);
                    }
                    // Subtle lower incisors peeking up at bottom center
                    if (ty < botLim + 1.45 && tx > -1.45 && tx < 1.75 && Math.Abs(tx - 0.15) > 0.14)
                        return RGB(0xf1f5f9);
                    // Natural rosy-coral tongue clearly visible inside deep dark maroon mouth cavity!
                    double td = (tx + 1.2) * (tx + 1.2) / 18.0 + (ty - (botLim + 1.7)) * (ty - (botLim + 1.7)) / 4.8;
                    if (td < 1.0) return RGB(0xd66b77);
                    return RGB(0x2a080e);
                }
            }
        }
        else if (openHappy && ax < 10.2 && ty < -1.6 && ty > -13.8)
        {
            // Mode B — COMPACT HAPPY D-GRIN ("Follow me!", 00:31.3) or Asymmetric Heavy-Lid Smirk/Mumble (00:20.8)!
            double mOpen = isHeavy ? Math.Max(0.65, p.mouth) : Math.Max(isManic ? 0.96 : 0.0, p.mouth);
            double mx = isHeavy ? (tx + 1.55) : tx;
            double halfW = (isHeavy ? 4.9 : 6.4) * (0.78 + 0.22 * mOpen);
            double uX = mx / halfW;
            if (Math.Abs(uX) < 1.0)
            {
                double topLip = isHeavy ? (-3.8 - 0.5 * uX * uX + mx * 0.08) : (-3.3 + 1.2 * uX * uX);
                double botLip = topLip - (isHeavy ? 5.6 : 7.8) * mOpen + (isHeavy ? 3.8 : 6.2) * uX * uX;
                if (ty < topLip + 0.65 && ty > botLip - 0.65)
                {
                    if (ty >= topLip || ty <= botLip)
                    {
                        double edgeD = ty >= topLip ? (ty - topLip) : (botLip - ty);
                        return Blend(baseColor, RGB(0xa4b4cb), (1.0 - edgeD / 0.65) * 0.52);
                    }
                    // Adorable clearly readable close-set bright white buck teeth popping against deep dark maroon throat!
                    double mAx = Math.Abs(mx);
                    if (ty > topLip - 3.35 && ty < topLip - 0.05 && mAx < 2.45)
                    {
                        if (mAx < 0.16) return RGB(0x4c1a22);
                        double rootSh = Ease.Ramp(ty, topLip - 1.0, topLip - 0.05) * 0.20;
                        if (mAx > 2.22 || ty < topLip - 3.05) return RGB(0xd8e0ec);
                        return Blend(RGB(0xffffff), RGB(0xcad4e4), rootSh);
                    }
                    // Warm rosy tongue sitting visibly in lower D-grin!
                    double td = mx * mx / 13.0 + (ty - (botLip + 1.8)) * (ty - (botLip + 1.8)) / 4.2;
                    if (td < 1.0) return RGB(0xdc727e);
                    return RGB(0x300a11);
                }
            }
        }
        else if (tz > 13.5 && ax < 7.2 && ty < -1.5 && ty > -10.5)
        {
            // Mode C — CLEAN VELVET CLOSED BUNNY MUZZLE ("ω" plush whisker pads, ZERO boxy floating teeth at rest!)
            double philtrum = ax / 0.45;
            if (philtrum < 1.0 && ty > -4.2 && ty <= -1.7 + noseLift)
                baseColor = Blend(baseColor, RGB(0xb4c2d6), (1.0 - philtrum) * 0.48);

            // Soft sculpted bunny ω lip curve with subtle shaded underside
            double lipY = -4.25 + 0.14 * (ax - 2.1) * (ax - 2.1) - p.smile * 0.28;
            if (ax < 5.2 && Math.Abs(ty - lipY) < 0.55)
                baseColor = Blend(baseColor, RGB(0x96a6be), (1.0 - Math.Abs(ty - lipY) / 0.55) * 0.58);
            // Soft subtle dimple shadow beneath the center bunny lip
            if (ax < 2.4 && ty < lipY && ty > lipY - 1.45)
                baseColor = Blend(baseColor, RGB(0xbdcade), (1.0 - (lipY - ty) / 1.45) * (1.0 - ax / 2.4) * 0.42);
        }
        return baseColor;
    }

    // Dedicated 1:1 Illumination CGI face & coat markings for the 7 Secret Life of Pets characters (Max..Norman)!
    int MarkingsSecretPets(double tx, double ty, double tz)
    {
        double ax = Math.Abs(tx);
        switch (spec.Face)
        {
            case FaceKind.MaxTerrier:
            {
                // Max (1:1 Max.png!): clean chestnut-ginger patch wrapping ONE side of his upper face/right eye (tx > 0.6),
                // leaving his center-left forehead blaze, left eye, AND entire protruding white terrier muzzle & chin spotless creamy-white!
                if (tz > 14.5 && ty < 1.8) return fur;
                if (ty < -0.5 && tz > 7.0) return fur;
                double de = (tx - 7.4) * (tx - 7.4) / 70.0 + (ty - 8.8) * (ty - 8.8) / 106.0;
                if (de < 1.12 && tx > 0.65) return Blend(fur, stripe, Ease.Ramp(de, 1.12, .66));
                return fur;
            }
            case FaceKind.DukeShaggy:
            {
                // Duke (1:1 Duke.png!): organic shaggy hair-strands radiating softly outward & cascading diagonally down his cheeks & crown (NOT stiff vertical corduroy!)
                double radAng = Math.Atan2(tx, 16.0 - ty);
                double clump = Math.Sin(radAng * 14.0 + Math.Sin(ty * 0.22) * 0.65) * 0.58 + Math.Cos(radAng * 26.0 - ty * 0.14) * 0.42;
                double fine = Math.Sin(radAng * 42.0 + tx * 0.55);
                int col = clump > 0 ? Blend(fur, muzzle, clump * 0.46) : Blend(fur, stripe, -clump * 0.60);
                if (fine > 0.36) col = Blend(col, shadeHi, (fine - 0.36) * 0.34);
                else if (fine < -0.40) col = Blend(col, stripe, (-fine - 0.40) * 0.46);
                if (tz > 13.5 && ty < 5.5 && ty > -9.5 && tx * tx / 145.0 + (ty + 1.5) * (ty + 1.5) / 64.0 < 1.0)
                    col = Blend(col, muzzle, 0.30);
                if (ty > 14.0) col = Blend(col, stripe, Ease.Ramp(ty, 14.0, 21.5) * .36);
                return col;
            }
            case FaceKind.GidgetPom:
                return fur;
            case FaceKind.ChloeFatCat:
            {
                // Chloe (1:1 Chloe_transparent.png!): 100% SOLID SMOOTH VELVETY RUSSIAN-BLUE (ZERO white bib/muzzle, ZERO forehead M-stripes!)
                int col = fur;
                if (tz > 9.0 && ty < -1.0 && ty > -7.5 && ax < 6.0)
                    col = Blend(col, muzzle, Ease.Ramp(6.0 - ax, 0.0, 4.5) * 0.32);
                if (coatVar == 1 && tz > 8.5)
                {
                    int starCol = ColorLuma(fur) > 215 ? Blend(stripe, RGB(0x28243a), 0.35) : RGB(0xfffdf8);
                    double dStar = Math.Abs(tx) * 0.72 + Math.Abs(ty - 10.6) * 0.68;
                    if (dStar < 3.4) col = Blend(col, starCol, Ease.Ramp(dStar, 3.4, 1.4) * 0.90);
                }
                else if (coatVar == 2 && tz > 8.0 && ty > 6.5 && ty < 16.5 && ax < 9.5)
                {
                    int tabCol = Math.Abs(ColorLuma(fur) - ColorLuma(stripe)) > 28 ? stripe
                               : (ColorLuma(stripe) > 125 ? Blend(stripe, RGB(0x1f1c2b), 0.45) : Blend(stripe, RGB(0xffdf82), 0.45));
                    double m = Math.Abs(ax - 3.6);
                    if (ax < 1.35 || m < 1.25 || Math.Abs(ax - 7.2) < 1.15)
                        col = Blend(col, tabCol, 0.80);
                }
                return col;
            }
            case FaceKind.MelPug:
            {
                // Mel (1:1 Mel_tranparent.png!): warm champagne-fawn Pug dome with soft warm taupe-brown muzzle mask hugging his GIANT laughing mouth
                // + crisp arched fawn forehead wrinkles right above his tiny high close-set marble eyes!
                if (tz > 5.5)
                {
                    int maskCol = (coatVar != 0 || look.HasCustomMark) ? stripe : RGB(0x58423c);
                    double mMuzzle = tx * tx / 262.0 + (ty + 3.8) * (ty + 3.8) / 140.0;
                    double mNose   = tx * tx / 58.0  + (ty - 4.4) * (ty - 4.4) / 38.0;
                    double mEyes   = (ax - 4.0) * (ax - 4.0) / 34.0 + (ty - 8.2) * (ty - 8.2) / 22.0;
                    double maskD = Math.Min(mMuzzle, Math.Min(mNose * 1.12, mEyes * 1.32));
                    if (maskD < 1.18)
                        return Blend(fur, maskCol, Ease.Ramp(maskD, 1.18, .48));
                    // Crisp arched fawn forehead wrinkles right above Mel's tiny high eyes!
                    double w1 = 13.0 - 0.026 * tx * tx;
                    double w2 = 15.4 - 0.022 * tx * tx;
                    if (ax < 12.2 && Math.Abs(ty - w1) < .62)
                        return Blend(fur, RGB(0x8e6a44), (1.0 - Math.Abs(ty - w1) / .62) * 0.84);
                    if (ax < 9.2 && Math.Abs(ty - w2) < .55)
                        return Blend(fur, RGB(0x9d7a52), (1.0 - Math.Abs(ty - w2) / .55) * 0.72);
                }
                return fur;
            }
            case FaceKind.BuddyDachshund:
            {
                // Buddy (1:1 BuddySmiling.webp!): sleek glossy jet-black Dachshund head & top snout bridge,
                // TWO CRISP GOLDEN-TAN EYEBROW DOTS above his separated tiny high eyes + warm golden-tan lower jaw/cheeks!
                if (tz > 4.5)
                {
                    // Two crisp separated golden-tan eyebrow dots sitting neatly above each flat eyelid!
                    double browDot = (ax - 4.4) * (ax - 4.4) / 4.2 + (ty - 11.2) * (ty - 11.2) / 2.1;
                    if (browDot < 1.0) return Blend(fur, RGB(0xe29244), Ease.Ramp(browDot, 1.0, .48));
                    // Warm golden-tan lower snout jaw & cheek flanks (leaving glossy black top snout bridge & black nose tip clean!)
                    if (tz < 24.0 && ty < -2.4 && (ty < -4.2 || ax > 2.3))
                        return Blend(fur, stripe, Ease.Ramp(ty, -2.0, -3.6));
                    // Warm tan cheek spots right under outer eyes
                    double cheekTan = (ax - 8.0) * (ax - 8.0) / 14.0 + (ty + 1.4) * (ty + 1.4) / 9.5;
                    if (tz > 7.0 && tz < 17.0 && cheekTan < 1.0)
                        return Blend(fur, stripe, Ease.Ramp(cheekTan, 1.0, .55));
                }
                return fur;
            }
            case FaceKind.NormanGuinea:
            {
                // Norman (1:1 Norman_transparent.png! — ZERO fake 50/50 vertical clown split!):
                // - ENORMOUS puffy snow-white cheeks filling 100% of middle-lower face width!
                // - Soft WHITE CENTER FOREHEAD BLAZE flaring downward between his tiny high eyes into his huge white face!
                // - Warm golden-ginger cap on viewer's left (tx < 0) & deep espresso-black cap on viewer's right (tx > 0)!
                double cheekLine = 6.6 - 0.008 * tx * tx;
                if (tz > 1.5 && ty < cheekLine) return fur;
                if (tz > 5.0 && ty >= cheekLine)
                {
                    // Soft white center blaze flaring upward right between his tiny close-set eyes!
                    double bx = tx + 0.5;
                    double blazeHalf = Math.Max(0.0, 5.0 - (ty - cheekLine) * 0.30);
                    if (Math.Abs(bx) < blazeHalf + 1.6)
                    {
                        double bMix = Ease.Ramp(Math.Abs(bx), blazeHalf + 1.6, Math.Max(0.0, blazeHalf - 0.8));
                        int capCol = bx < 0 ? stripe : accCol;
                        return Blend(capCol, fur, bMix);
                    }
                }
                double splitX = -0.8 + 0.5 * Math.Sin(ty * 0.28);
                double blkMix = Ease.Ramp(tx - splitX, -3.2, 3.2);
                int topCol = Blend(stripe, accCol, blkMix);
                if (tz > 1.5)
                    return Blend(fur, topCol, Ease.Ramp(ty - cheekLine, -0.5, 2.0));
                return topCol;
            }
            default:
                return fur;
        }
    }

    // 1:1 Illumination CGI Face Shader for Max, Duke, Gidget, Chloe, Mel, Buddy & Norman (matching Snowball's volumetric standard!):
    // - Soft volumetric CGI eye-socket rim (ZERO harsh cartoon wire circles around sclera!)
    // - Spherical upper-eyelid ambient occlusion shadow on luminous white sclera
    // - Rich 3-tone iris gradients + dark limbal ring + crisp Illumination catchlights
    // - Character-faithful eyelids, brows, snouts, noses, toothy grins, lolling tongues & rodent buck teeth!
    int MaskSecretPets(double tx, double ty, double tz, double shade)
    {
        int baseColor = Velvet(MarkingsSecretPets(tx, ty, tz), shade);
        if (tz < 4.5) return baseColor;
        double ax = Math.Abs(tx);

        // Soft volumetric chin/muzzle ambient occlusion on bright white-faced characters (Gidget, Max, Norman)
        if ((spec.Face == FaceKind.GidgetPom || spec.Face == FaceKind.MaxTerrier || spec.Face == FaceKind.NormanGuinea) && ty < -9.5 && ty > -19.0)
        {
            int chinAo = (coatVar != 0 || look.HasCustomFur) ? Blend(shadeLo, seam, 0.25) : RGB(0xcad6e6);
            baseColor = Blend(baseColor, chinAo, Ease.Ramp(-ty, 9.5, 18.0) * 0.28);
        }

        // 1. VOLUMETRIC ILLUMINATION CGI EYES
        V eye = tx > 0 ? leftEye : rightEye;
        bool viewerRightEye = tx > 0;
        // Gidget (1:1 Gidget_dog.png!): refined medium horizontal-oval sky-blue eyes (NO thick spiky anime eyelash wings!)
        // Buddy & Norman: slight sleek horizontal compression keeping close-set eyes crisply separated by a clean fur bridge!
        double u = (tx - eye.x) * (spec.Face == FaceKind.GidgetPom ? 0.90
                                 : spec.Face == FaceKind.BuddyDachshund ? 1.12
                                 : spec.Face == FaceKind.NormanGuinea ? 1.08 : 1.01);
        double v = (ty - eye.y) * (spec.Face == FaceKind.GidgetPom ? 1.08 : 1.00);
        double rLim = eyeSize + 2.2;
        if (Math.Abs(u) < rLim && Math.Abs(v) < rLim)
        {
            if (p.dizzy > .12)
            {
                double d2 = u * u + v * v;
                if (d2 < eyeRSq)
                {
                    double d = Math.Sqrt(d2);
                    if (Math.Cos(Math.Atan2(v, u) - d * 3.05 + p.phase * Ease.Tau) > .05) return RGB(0x221d1b);
                }
            }
            else if (p.open < .19 || p.happy > .67)
            {
                if (Math.Abs(u) < eyeSize * .92)
                {
                    double k = p.happy > .5 ? 1.0 : -0.82;
                    double arc = (1.10 - 1.95 * u * u / eyeRSq) * k;
                    if (Math.Abs(v - arc) < .88) return RGB(0x282120);
                }
            }
            else
            {
                double y = v * invEyeOpen;
                double d = u * u + y * y;

                // Character-authentic sculpted 3D upper & lower eyelids (cheek push-up!)
                double upperLidY = eyeSize + 1.2;
                double lowerLidY = -eyeSize * 0.78 - 0.02 * u * u;
                int lidFurCol = baseColor;
                int lashCol = RGB(0x1f1a1d);

                if (spec.Face == FaceKind.ChloeFatCat)
                {
                    // Chloe (1:1 Chloe_transparent.png!): heavy flat unimpressed deadpan upper eyelids covering top ~48% of her tiny green eyes!
                    double ou = viewerRightEye ? u : -u;
                    upperLidY = 0.24 - 0.20 * p.slopExpr - ou * 0.05;
                    lowerLidY = -eyeSize * 0.74;
                    lidFurCol = Velvet(RGB(0x6d7a90), shade);
                    lashCol = RGB(0x202734);
                }
                else if (spec.Face == FaceKind.BuddyDachshund)
                {
                    // Buddy (1:1 BuddySmiling.webp!): cool sarcastic flat chill upper eyelids covering top ~44% of his separated close-set eyes!
                    upperLidY = 0.42 - 0.14 * p.slopExpr;
                    lowerLidY = -eyeSize * 0.72;
                    lidFurCol = Velvet(fur, shade);
                    lashCol = RGB(0x09080c);
                }
                else if (spec.Face == FaceKind.MaxTerrier)
                {
                    // Max (1:1 Max.png!): relaxed warm expressive almond upper lid + gentle worried inner-brow raise when cursor moves far away!
                    double innerSlope = viewerRightEye ? -u * 0.22 : u * 0.22;
                    upperLidY = eyeSize * 0.62 - 0.24 * p.slopExpr + innerSlope * p.slopExpr;
                    lowerLidY = -eyeSize * 0.64;
                    lashCol = RGB(0x2c1b12);
                }
                else if (spec.Face == FaceKind.DukeShaggy)
                {
                    // Duke: warm shaggy brown fur sweeping gently across the top + big smile cheek push-up from below (1:1 Duke_transparent!)
                    upperLidY = eyeSize * 0.78;
                    lowerLidY = -eyeSize * 0.56;
                    lidFurCol = Velvet(stripe, shade);
                    lashCol = RGB(0x2b170c);
                }
                else if (spec.Face == FaceKind.GidgetPom)
                {
                    // Gidget: wide sparkling cute eyes normally; fierce protective karate-queen glare when swatting/pouncing!
                    double fierce = Ease.Limit(p.slopExpr);
                    if (fierce > 0.15)
                    {
                        double slant = viewerRightEye ? u * 0.44 : -u * 0.44;
                        upperLidY = Ease.Mix(eyeSize + 1.0, 1.85 + slant, fierce);
                        lowerLidY = Ease.Mix(-eyeSize * 0.76, -eyeSize * 0.48, fierce);
                    }
                    else
                    {
                        lowerLidY = -eyeSize * 0.76 - 0.02 * u * u;
                    }
                    lashCol = RGB(0x181e2c);
                }
                else if (spec.Face == FaceKind.MelPug)
                {
                    // Mel (1:1 Mel_tranparent.png!): wide-eyed goofy round marble Pug eyes high on his forehead!
                    upperLidY = eyeSize * 0.94;
                    lowerLidY = -eyeSize * 0.80;
                    lidFurCol = Velvet(RGB(0x523e38), shade);
                    lashCol = RGB(0x201714);
                }
                else if (spec.Face == FaceKind.NormanGuinea)
                {
                    // Norman (1:1 Norman_transparent.png!): tiny startled eyes cradled below by massive puffy snow-white cheeks!
                    upperLidY = eyeSize * 0.92;
                    lowerLidY = -eyeSize * 0.58 - 0.02 * u * u;
                    lashCol = RGB(0x281e1a);
                }

                // Sculpted volumetric fur upper & lower eyelids (NO cartoon wire boxes!)
                if (d < (eyeSize + 1.35) * (eyeSize + 1.35))
                {
                    if (v > upperLidY)
                    {
                        if (v < upperLidY + 0.68 && d < (eyeSize + 0.35) * (eyeSize + 0.35))
                            return lashCol;
                        if (v < upperLidY + 1.75 && d < (eyeSize + 1.15) * (eyeSize + 1.15))
                            return Blend(lidFurCol, lashCol, (1.0 - (v - upperLidY) / 1.75) * 0.34);
                        return lidFurCol;
                    }
                    if (v < lowerLidY)
                    {
                        if (v > lowerLidY - 0.44 && d < (eyeSize + 0.30) * (eyeSize + 0.30))
                            return Blend(baseColor, lashCol, 0.48);
                        if (v > lowerLidY - 1.55 && d < (eyeSize + 1.05) * (eyeSize + 1.05))
                            return Blend(baseColor, lashCol, (1.0 - (lowerLidY - v) / 1.55) * 0.24);
                        return baseColor;
                    }
                }

                    // Soft volumetric CGI eye-socket rim (crisp thin upper lash line on Gidget, ZERO thick cartoon rings!)
                if (d >= eyeRSq && d < (eyeSize + (spec.Face == FaceKind.GidgetPom ? .44 : .56)) * (eyeSize + (spec.Face == FaceKind.GidgetPom ? .44 : .56)))
                {
                    double rimW = spec.Face == FaceKind.MelPug ? (v > 1.2 ? 0.56 : 0.24)
                                : spec.Face == FaceKind.GidgetPom ? (v > 1.0 ? 0.80 : v > -0.6 ? 0.24 : 0.12)
                                : (v > 1.2 ? 0.76 : v > -0.8 ? 0.34 : 0.18);
                    return Blend(baseColor, lashCol, rimW);
                }

                if (d < eyeRSq)
                {
                    // Character-authentic gaze & iris proportions (1:1 movie stills!)
                    double shiftX = spec.Face == FaceKind.MelPug ? (viewerRightEye ? 0.34 : -0.34)        // excited focused goofy marble eyes right above nose!
                                  : spec.Face == FaceKind.DukeShaggy ? (viewerRightEye ? 0.45 : -0.45)    // sweet eager center gaze
                                  : spec.Face == FaceKind.NormanGuinea ? (viewerRightEye ? 0.38 : -0.38)  // startled tiny close-set clueless gaze
                                  : spec.Face == FaceKind.BuddyDachshund ? 0.25                           // cool chill unimpressed gaze
                                  : spec.Face == FaceKind.ChloeFatCat ? 0.38                              // lazy side-eye "meh"
                                  : (viewerRightEye ? 0.30 : -0.30);
                    double shiftY = spec.Face == FaceKind.DukeShaggy ? 0.55
                                  : spec.Face == FaceKind.NormanGuinea ? 0.12
                                  : spec.Face == FaceKind.MelPug ? 0.12
                                  : spec.Face == FaceKind.BuddyDachshund ? 0.18
                                  : spec.Face == FaceKind.ChloeFatCat ? 0.20
                                  : 0.15;
                    double iu = u + shiftX;
                    double iv = v + shiftY;
                    double id2 = iu * iu + iv * iv;

                    // Authentic Illumination iris-to-sclera ratios (HUGE sclera on Mel/Duke/Norman/Gidget!)
                    double irisFrac = spec.Face == FaceKind.MelPug ? 0.48
                                    : spec.Face == FaceKind.DukeShaggy ? 0.50
                                    : spec.Face == FaceKind.NormanGuinea ? 0.50
                                    : spec.Face == FaceKind.BuddyDachshund ? 0.56
                                    : spec.Face == FaceKind.MaxTerrier ? 0.55
                                    : spec.Face == FaceKind.ChloeFatCat ? 0.58
                                    : 0.58; // Gidget refined turquoise-blue iris ring framed by crisp white sclera!
                    double pupFrac = spec.Face == FaceKind.MelPug ? 0.28
                                   : spec.Face == FaceKind.DukeShaggy ? 0.28
                                   : spec.Face == FaceKind.NormanGuinea ? 0.32
                                   : spec.Face == FaceKind.GidgetPom ? 0.36
                                   : (spec.Face == FaceKind.MaxTerrier || spec.Face == FaceKind.ChloeFatCat) ? 0.33
                                   : 0.36;
                    double irisR = eyeSize * irisFrac;
                    double pupR = eyeSize * pupFrac;

                    // Crisp Illumination specular catchlights positioned cleanly on iris/pupil
                    double g1 = (iu + irisR * .34) * (iu + irisR * .34) + (iv - irisR * .38) * (iv - irisR * .38);
                    double g2 = (iu - irisR * .34) * (iu - irisR * .34) + (iv + irisR * .32) * (iv + irisR * .32);
                    double g1R = Math.Max(0.55, irisR * irisR * 0.16);
                    if (g1 < g1R * eyeOpen || (spec.Face == FaceKind.GidgetPom && g2 < 0.32 * eyeOpen))
                        return RGB(0xffffff);

                    if (id2 < pupR * pupR) return pupil;
                    if (id2 < irisR * irisR)
                    {
                        double rad = Math.Sqrt(id2) / irisR;
                        double rimDark = Ease.Ramp(rad, .68, 1.0);
                        int loCol = look.HasCustomEye ? Blend(iris, RGB(0xffffff), 0.28)
                                  : spec.Face == FaceKind.GidgetPom ? RGB(0x36c8ff)
                                  : spec.Face == FaceKind.ChloeFatCat ? RGB(0x8be884)
                                  : spec.Face == FaceKind.MaxTerrier ? RGB(0xd27828)
                                  : Blend(iris, RGB(0xffc978), .45);
                        int hiCol = look.HasCustomEye ? Blend(iris, pupil, 0.42)
                                  : spec.Face == FaceKind.GidgetPom ? RGB(0x0b5ec2)
                                  : spec.Face == FaceKind.ChloeFatCat ? RGB(0x2d8438)
                                  : spec.Face == FaceKind.MaxTerrier ? RGB(0x5e280a)
                                  : Blend(iris, pupil, .38);
                        int irisCol = Blend(loCol, hiCol, Ease.Limit(.26 + (iv / irisR) * .56));
                        return Blend(irisCol, pupil, rimDark * .76);
                    }
                    // Luminous white sclera with natural CGI spherical upper-eyelid ambient occlusion!
                    double lidShadow = Ease.Ramp(v - (upperLidY - 1.65), 0.0, 1.65);
                    double rimShadow = Ease.Ramp(Math.Sqrt(d) / eyeSize, .76, 1.0);
                    return Blend(RGB(0xffffff), RGB(0xc2cedf), Math.Max(lidShadow * .70, rimShadow * .38));
                }
            }
        }

        // Expressive raised brows for Max perched cleanly ABOVE his high close-set terrier eyes (1:1 Max.png!)
        if (spec.Face == FaceKind.MaxTerrier && tz > 10.0 && ax > 1.8 && ax < 8.4)
        {
            double worryLift = p.slopExpr * (1.8 - (ax - 1.8) * 0.25);
            double by = 12.6 + worryLift - 0.10 * (ax - 5.0) * (ax - 5.0);
            if (Math.Abs(ty - by) < 0.62) return viewerRightEye ? RGB(0x633010) : RGB(0x9a5c2c);
        }

        // Gidget's soft rosy blush when happy/petted
        if (spec.Face == FaceKind.GidgetPom && p.blush > 0.15 && ty < 2.0 && ty > -5.0 && ax > 10.0 && ax < 20.0)
        {
            double dB = (ax - 14.5) * (ax - 14.5) / 18.0 + (ty + 1.2) * (ty + 1.2) / 6.0;
            if (dB < 1.0) return Blend(baseColor, RGB(0xff9eb8), (.22 + .42 * p.blush) * (1.0 - dB));
        }

        // 2. SPECIES-ACCURATE 3D NOSES, TOOTHY GRINS, LOLLING TONGUES & RODENT TEETH!
        if (spec.Face == FaceKind.BuddyDachshund)
        {
            // Buddy (1:1 BuddySmiling.webp!): shiny glossy black oval tip nose on far tip of his ultra-long horizontal snout + subtle sly confident smirk!
            if (tz > 22.4 && ax < 4.4 && ty > -6.4 && ty < -0.2)
            {
                if (ax * ax / 15.8 + (ty + 3.2) * (ty + 3.2) / 6.8 < 1.0)
                    return (ty > -1.8 && ax < 1.9) ? RGB(0x666678) : RGB(0x0f0e13);
            }
            if (tz > 11.5 && tz < 22.8 && ty < -2.6 && ty > -7.2 && ax < 6.4)
            {
                double smirk = -5.1 + 0.08 * (20.0 - tz) + 0.06 * ax * ax;
                if (Math.Abs(ty - smirk) < .58 && ax > 1.4 && ax < 5.6) return RGB(0x22130a);
            }
            return baseColor;
        }
        if (spec.Face == FaceKind.MaxTerrier)
        {
            // Max (1:1 Max.png!): OVERSIZED ROUND GLOSSY BLACK OVAL NOSE (width ~10.4, height ~6.4, ZERO flat-top clip!) crowning his prominent white terrier snout!
            if (tz > 14.8 && ax < 5.6 && ty > -1.8 && ty < 5.4)
            {
                double nw = ty < 1.4 ? (5.2 - (1.4 - ty) * 0.20) : 5.2;
                if (ax * ax / (nw * nw) + (ty - 1.8) * (ty - 1.8) / 10.4 < 1.0)
                {
                    if (ty > 2.9 && ax < 2.4) return RGB(0x62626e);
                    if (ty < 0.2 && Math.Abs(ax - 2.1) < 0.85) return RGB(0x070505);
                    return RGB(0x131011);
                }
            }
            if ((p.mouth > .10 || p.slopPant > .40) && ax < 5.6 && ty < -3.0 && ty > -10.4)
            {
                double md = tx * tx / 22.0 + (ty + 6.2) * (ty + 6.2) / 8.4;
                if (md < 1.0) return ty < -6.2 ? RGB(0xf7869a) : RGB(0x631e2a);
            }
            else if (tz > 14.2 && ax < 6.4 && ty < -2.4 && ty > -8.2)
            {
                double smY = -4.4 + .065 * tx * tx - p.smile * .26;
                if (Math.Abs(ty - smY) < .46) return RGB(0x503e36);
            }
            return baseColor;
        }
        if (spec.Face == FaceKind.DukeShaggy)
        {
            // Duke (1:1 Duke.png!): ENORMOUS ROUND BULBOUS GLOSSY BLACK TRUFFLE NOSE (width ~13.0, height ~8.6, ZERO flat-top clip!)
            // + HUGE WIDE CURVED ILLUMINATION TOOTHY GRIN directly underneath!
            if (tz > 14.5 && ax < 7.0 && ty > -1.4 && ty < 8.4)
            {
                double nw = ty < 3.0 ? (6.5 - (3.0 - ty) * 0.16) : 6.5;
                if (ax * ax / (nw * nw) + (ty - 3.4) * (ty - 3.4) / 18.5 < 1.0)
                {
                    if (ty > 4.9 && ax < 3.1) return RGB(0x605854);
                    if (ty < 1.1 && Math.Abs(ax - 2.5) < 1.0) return RGB(0x070504);
                    return RGB(0x151110);
                }
            }
            if (tz > 14.2 && ax < 12.6 && ty < -0.2 && ty > -10.4)
            {
                // HUGE wide curved goofy Illumination toothy grin stretching right beneath his giant bulbous nose!
                double uX = tx / 12.2;
                if (Math.Abs(uX) < 1.0)
                {
                    double topLip = -1.4 + 4.4 * uX * uX;
                    double botLip = -7.0 + 6.8 * uX * uX - p.slopPant * 1.4;
                    if (ty < topLip && ty > botLip)
                    {
                        if (ty > topLip - 0.56 || ty < botLip + 0.56 || Math.Abs(uX) > 0.93)
                            return RGB(0x26140b);
                        double toothBot = botLip + 0.56 + p.slopPant * 1.2;
                        if (ty > toothBot)
                        {
                            double toothDiv = Math.Abs(Ease.Fraction((tx + 12.0) * 0.50) - 0.5);
                            if (toothDiv > 0.43) return RGB(0x9aa2ae);
                            return Blend(RGB(0xffffff), RGB(0xdad4cc), uX * uX * 0.30);
                        }
                        if (ax < 3.8) return RGB(0xf48498);
                        return RGB(0x3a1018);
                    }
                }
            }
            return baseColor;
        }
        if (spec.Face == FaceKind.MelPug)
        {
            // Mel (1:1 Mel_tranparent.png!): small flat glossy dark pug nose directly under his tiny close-set eyes
            // + ENORMOUS WIDE-OPEN JET-BLACK LAUGHING MOUTH (halfW=12.4, happy upward smile arc!)
            // + crisp white upper teeth row + GIANT FLOPPY BRIGHT PINK TONGUE lolling WAY OUT to viewer's left-bottom (tx < 0)!
            if (tz > 14.0 && ax < 3.8 && ty > 2.4 && ty < 6.0)
            {
                if (ax * ax / 11.4 + (ty - 4.1) * (ty - 4.1) / 2.6 < 1.0)
                {
                    if (ty > 4.7 && ax < 1.6) return RGB(0x5e5854);
                    if (ty < 3.4 && Math.Abs(ax - 1.35) < 0.60) return RGB(0x060404);
                    return RGB(0x141010);
                }
            }
            if (tz > 9.0 && ax < 13.4 && ty < 2.8 && ty > -14.8)
            {
                double pantDrop = 0.6 + 1.0 * p.slopPant;
                // 1) GIANT FLOPPY BRIGHT PINK TONGUE (width ~12.4, height ~9.8) lolling WAY OUT to viewer's left-bottom (tx < 0, draping over lower-left lip!)
                double tDx = tx + 4.2;
                double tDy = ty + 8.8 + pantDrop * 0.45;
                double tu = tDx * 0.94 - tDy * 0.34;
                double tv = tDx * 0.34 + tDy * 0.94;
                double td = (tu * tu) / 38.5 + (tv * tv) / 24.0;
                if (td < 1.0)
                {
                    if (td > 0.87) return RGB(0xb84662); // clean rounded 3D tongue lip edge!
                    if (Math.Abs(tu) < 0.48 && tv > -2.6) return RGB(0xcc4c68); // crisp center tongue groove
                    if (tv > 1.0 && Math.Abs(tu) < 3.4) return RGB(0xffb4c6); // glossy top tongue sheen
                    return RGB(0xf67696);
                }

                // 2) ENORMOUS WIDE-OPEN JET-BLACK LAUGHING CAVERN + CRISP BRIGHT ROW OF TINY WHITE UPPER TEETH!
                double uX = tx / 12.4;
                if (Math.Abs(uX) < 1.0)
                {
                    // Happy upward-curved upper smile arch (corners lift cheerfully like Mel_tranparent.png!)
                    double topLip = 1.2 + 1.15 * uX * uX;
                    double botLip = -11.4 - pantDrop + 9.8 * Math.Pow(Math.Abs(uX), 2.1);
                    if (ty < topLip && ty > botLip)
                    {
                        if (ty > topLip - 0.52 || ty < botLip + 0.58 || Math.Abs(uX) > 0.94)
                            return RGB(0x281a18);
                        // Crisp bright row of tiny white upper teeth along top edge!
                        if (ty > topLip - 1.70 && Math.Abs(uX) < 0.88)
                        {
                            double tDiv = Math.Abs(Ease.Fraction((tx + 12.0) * 0.58) - 0.5);
                            if (tDiv > 0.42) return RGB(0xa8a4a2);
                            return Blend(RGB(0xffffff), RGB(0xdcd6d2), uX * uX * 0.28);
                        }
                        return RGB(0x160a0d);
                    }
                }
            }
            return baseColor;
        }
        if (spec.Face == FaceKind.GidgetPom)
        {
            // Gidget (1:1 Gidget_dog.png!): SMALL glossy dark-slate/black pointy spitz nose (width ~3.8) nestled right beneath her eyes + soft dainty smile!
            if (tz > 21.6 && ax < 2.2 && ty > 2.5 && ty < 5.4)
            {
                double nw = ty < 4.0 ? Math.Max(0.4, 2.0 * (ty - 2.5) / 1.5) : 2.0;
                if (ax * ax / (nw * nw) + (ty - 4.0) * (ty - 4.0) / 2.0 < 1.0)
                    return (ty > 4.4 && ax < 0.9) ? RGB(0x646e86) : RGB(0x1a1e2e);
            }
            if (tz > 20.2 && ax < 3.6 && ty < 2.4 && ty > -1.6)
            {
                double smY = 0.6 + .16 * ax * ax - p.smile * .24;
                if (Math.Abs(ty - smY) < .40 && ax < 3.2) return RGB(0x4b4252);
            }
            return baseColor;
        }
        if (spec.Face == FaceKind.ChloeFatCat)
        {
            // Chloe (1:1 Chloe_transparent.png!): tiny muted dusty-pink triangular cat nose + tiny flat unamused deadpan frown!
            if (tz > 11.2 && ty > -1.6 && ty < 0.6 && ax < (ty + 1.75) * .86 && ax < 1.75)
                return ty > -0.1 && ax < 0.78 ? RGB(0xf2c2ce) : accCol;
            if (tz > 10.6 && ax < 3.4 && ty < -1.6 && ty > -5.0)
            {
                double mehMouth = -2.9 - 0.08 * tx - 0.07 * ax * ax;
                if (Math.Abs(ty - mehMouth) < .46 && ax < 2.6) return RGB(0x424c5e);
            }
            return baseColor;
        }
        if (spec.Face == FaceKind.NormanGuinea)
        {
            // Norman (1:1 Norman_transparent.png!): ENORMOUS PLUMP FLESHY CORAL-PINK MUZZLE/SMILE PAD
            // centered prominently in his giant fluffy white cheeks + rosy lower lip cushion + TWO BIG PROMINENT SQUARE WHITE BUCK TEETH!
            double wigY = p.slopWiggle * 0.55;
            double mty = ty - wigY;
            if (tz > 12.5 && ax < 11.4 && mty > -9.6 && mty < 6.6)
            {
                double padD = tx * tx / 80.0 + (mty + 1.2) * (mty + 1.2) / 38.0;
                if (padD < 1.0)
                {
                    int pinkPad = mty > 0.6 ? RGB(0xfcbcc7) : mty > -2.4 ? RGB(0xf59eb0) : RGB(0xec869c);
                    baseColor = Blend(baseColor, pinkPad, Ease.Ramp(padD, 1.0, .36) * 0.96);
                }

                // Soft coral-pink Y-shaped guinea-pig nose crease near upper center of plump pink pad
                if (mty > 0.8 && mty < 3.8 && ax < 3.6)
                {
                    double noseV = Math.Abs(mty - (1.6 + ax * 0.54));
                    if (noseV < 0.55) return RGB(0xd66b80);
                }

                // Big rosy curved happy smiling lip across middle-lower half of pink pad (plenty of rosy lower lip pillow below teeth!)
                double smY = -1.5 + 0.056 * tx * tx;
                if (ax < 6.8 && Math.Abs(mty - smY) < 0.62)
                    return RGB(0xa8475d);
                // TWO BIG PROMINENT SQUARE WHITE BUCK TEETH gleaming boldly right over his rosy lower lip!
                if (ax < 2.80 && mty < smY - 0.05 && mty > smY - 3.55)
                {
                    if (ax < 0.30) return RGB(0xa24258); // crisp center divider between big buck teeth
                    if (ax > 2.48 || mty < smY - 3.20) return RGB(0xcad2e0);
                    return RGB(0xffffff);
                }
            }
            return baseColor;
        }

        return baseColor;
    }

    // Authentic Nagano Chiikawa head markings (1:1 Official Nagano character sheets!)
    int MarkingsChiikawa(double tx, double ty, double tz)
    {
        double ax = Math.Abs(tx);
        if (coat == Characters.Hachiware)
        {
            // Canon Hachiware ("八" — 1:1 hachiware.png!): sharp unmistakable inverted-V ("八") center white forehead peak
            // parting two gracefully curved sky-blue bangs dipping toward mid-brow and sweeping cleanly out to the temples!
            if (tz > -2.0)
            {
                double u = Math.Min(1.0, ax / 14.0);
                // Crisp peak at center forehead (ax=0, ty=14.4), sweeping DOWN into an arched curtain (ty=9.4 at ax=11) then curving out!
                double hachiSplit = 14.4 - 5.2 * Math.Sin(u * Math.PI * 0.56) + (ax > 11.0 ? (ax - 11.0) * 0.18 : 0.0);
                if (ty > hachiSplit)
                {
                    double edgeBand = ty - hachiSplit;
                    // Crisp authentic Nagano ink parting contour right along the "八" bangs edge!
                    if (edgeBand < 0.85)
                        return Blend(stripe, pupil, (1.0 - edgeBand / 0.85) * 0.72);
                    return Blend(fur, stripe, Ease.Ramp(edgeBand, 0.0, 0.50));
                }
                return fur;
            }
            double backCut = 9.0 - ax * 0.04;
            return ty > backCut ? Blend(fur, stripe, Ease.Ramp(ty - backCut, 0.0, 0.7)) : fur;
        }
        int res = fur;
        if (coat == Characters.Kurimanju)
        {
            // Canon Kurimanju (1:1 kurimanju.png!): smooth 360° glossy roasted-chestnut brown glazed bun dome
            // Front edge curves gently CONCAVE-UPWARD from center forehead toward the tiny side ears; zero bald patch at 180°!
            double frontCurve = tz > 0 ? (11.2 + 0.0115 * tx * tx - 0.0028 * tz * tz) : (10.6 - 0.0038 * (tx * tx + tz * tz));
            if (ty > frontCurve - 0.35)
            {
                int glaze = stripe;
                // Subtle warm glossy baked-chestnut highlight near crown
                double gloss = Ease.Ramp(ty, 14.5, 19.2) * Ease.Ramp(Math.Sqrt(tx * tx + (tz - 4.0) * (tz - 4.0)), 14.0, 3.0);
                if (gloss > 0) glaze = Blend(glaze, RGB(0xb8764b), gloss * 0.45);
                res = Blend(fur, glaze, Ease.Ramp(ty - frontCurve, -0.35, 0.60));
            }
        }
        else if (coat == Characters.Furuhonya)
        {
            // Delicate soft slightly-deeper pastel-rose front bangs right beneath her 3D coral-pink crab headband (back stays soft blush-pink!)
            if (tz > 4.6)
            {
                double bangs = 14.8 - 0.0045 * tx * tx;
                if (ty > bangs)
                    res = Blend(fur, stripe, Ease.Ramp(ty - bangs, 0.0, 0.75) * 0.42);
            }
        }
        else if (coat == Characters.Rakko)
        {
            // Canon Rakko: bright cream-white oval sea-otter muzzle framing his prominent dark otter nose & proud mouth!
            if (tz > 9.5 && tx * tx / 60.0 + (ty + 1.2) * (ty + 1.2) / 28.0 < 1.0)
                res = RGB(0xfffdf8);
        }
        else if (coat == Characters.Momonga)
        {
            // Canon Momonga (1:1 momonga.png!): crisp unmistakable soft powder-blue oval shadow bridge right between the huge starry eyes!
            if (tz > 10.5)
            {
                double dBridge = tx * tx / 16.5 + (ty - 2.3) * (ty - 2.3) / 14.5;
                if (dBridge < 1.0) res = Blend(fur, (coatVar != 0 || look.HasCustomMark) ? accCol : RGB(0xbbe5fd), Ease.Ramp(dBridge, 1.0, 0.32) * 0.94);
            }
        }
        if (coatVar != 0 && tz > 8.5 && (coat == Characters.Usagi || coat == Characters.Momonga || coat == Characters.Rakko ||
            coat == Characters.Kurimanju || coat == Characters.Shisa || coat == Characters.Furuhonya))
        {
            if (coatVar == 1)
            {
                int starCol = ColorLuma(res) > 215 ? Blend(stripe, RGB(0x2e2a44), 0.36) : RGB(0xfffdf8);
                double dStar = Math.Abs(tx) * 0.74 + Math.Abs(ty - 12.2) * 0.70;
                if (dStar < 3.4)
                    res = Blend(res, starCol, Ease.Ramp(dStar, 3.4, 1.3) * 0.90);
            }
            else
            {
                int crownCol = Math.Abs(ColorLuma(res) - ColorLuma(stripe)) > 32 ? stripe
                             : (ColorLuma(stripe) > 125 ? Blend(stripe, RGB(0x261a14), 0.42) : Blend(stripe, RGB(0xffdf82), 0.48));
                double chev = Math.Abs(ty - (13.4 - ax * 0.42));
                if (ax < 7.2 && chev < 1.45)
                    res = Blend(res, crownCol, Ease.Ramp(chev, 1.45, 0.45) * 0.86);
            }
        }
        return res;
    }

    int MaskChiikawa(double tx, double ty, double tz, double shade)
    {
        int baseColor = Velvet(MarkingsChiikawa(tx, ty, tz), shade);
        if (tz < 5.0) return baseColor;

        double ax = Math.Abs(tx);
        int ink = pupil;

        // 1. Official Nagano Eyebrows & Rakko's Forehead Warrior X-Scar (Kurimanju canonically has ZERO eyebrows!)
        if (coat == Characters.Rakko && tz > 9.0)
        {
            // Bold crisp warrior X-scar clearly above viewer's left eye (1:1 rakko.png!)
            double sx = tx + 8.6, sy = ty - 11.8;
            double u1 = sx * .72 - sy * .69;
            double u2 = sx * .69 + sy * .72;
            if ((Math.Abs(u1) < .72 && Math.Abs(u2) < 3.55) || (Math.Abs(u2) < .72 && Math.Abs(u1) < 3.55))
                return ink;
            // Determined angled warrior brows right above inner eyes
            if (ax > 2.4 && ax < 7.4)
            {
                double by = 7.4 + (ax - 2.4) * .30;
                if (Math.Abs(ty - by) < .74) return ink;
            }
        }
        else if (coat == Characters.Shisa && tz > 9.5)
        {
            // Iconic bold upward-curving fluffy caramel cloud eyebrows clearly above Shisa's bright enthusiastic eyes (1:1 shisa.png!)
            double bx = ax - 7.8;
            double by = ty - (9.2 + (ax - 7.8) * 0.24);
            double lobe1 = (bx + 2.2) * (bx + 2.2) / 6.8 + (by + .15) * (by + .15) / 4.2;
            double lobe2 = bx * bx / 6.2 + (by - .75) * (by - .75) / 4.2;
            double lobe3 = (bx - 2.2) * (bx - 2.2) / 6.8 + (by - .15) * (by - .15) / 4.0;
            double d = Math.Min(lobe1, Math.Min(lobe2, lobe3));
            if (d < 1.48)
                return d > .82 ? ink : Velvet(stripe, shade);
        }
        else if (coat == Characters.Usagi && tz > 8.6)
        {
            // ICONIC Usagi (1:1 usagi.png!): tall, wide sweeping HIGH-ARCHED mischievous Nagano crescent eyebrows
            // arching proudly high above the eyes and curving gracefully down along the outer temples!
            if (ax > 3.6 && ax < 16.4 && ty > 3.8)
            {
                double dxB = (ax - 6.4) / 9.8;
                double browArc = 13.8 - 9.4 * dxB * dxB;
                if (Math.Abs(ty - browArc) < 0.72) return ink;
            }
        }
        else if (coat == Characters.Furuhonya && tz > 10.0)
        {
            // Sweet gentle arched brows cleanly above big expressive eyes (1:1 furuhonya.png!)
            if (ax > 5.2 && ax < 9.6)
            {
                double bY = 9.4 - 0.08 * (ax - 7.4) * (ax - 7.4);
                if (Math.Abs(ty - bY) < .60) return ink;
            }
        }
        else if (coat == Characters.Momonga && tz > 10.0)
        {
            // Delicate needy demanding inner-angled eyebrows (1:1 momonga.png!)
            if (ax > 3.8 && ax < 7.2)
            {
                double bY = 7.6 + (ax - 3.8) * 0.36;
                if (Math.Abs(ty - bY) < .64) return ink;
            }
        }
        else if (coat == Characters.Chiikawa && tz > 10.0)
        {
            // Sweet gentle slightly-slanted shy Chiikawa eyebrows (1:1 chiikawa.png!)
            if (ax > 5.4 && ax < 9.8)
            {
                double bY = 9.0 - (ax - 5.4) * 0.16;
                if (Math.Abs(ty - bY) < .66) return ink;
            }
        }
        else if (coat == Characters.Hachiware && tz > 10.0)
        {
            // Cheerful crisp Nagano brows cleanly centered inside the white forehead beneath the "八" blue bangs!
            if (ax > 5.0 && ax < 8.4 && Math.Abs(ty - 8.4) < .62)
                return ink;
        }

        // 2. Authentic Nagano Glossy Ink-Bead Eyes (rich dark ink + crisp upper white dot + bright curved lower crescent!)
        V eye = tx > 0 ? leftEye : rightEye;
        double eyeStretchX = coat == Characters.Momonga ? 0.94 : 1.03;
        double u = (tx - eye.x) * eyeStretchX, v = ty - eye.y;
        double rLim = eyeSize + 1.2;
        bool happyClose = (p.open < .19 || p.happy > .67 || (coat == Characters.Kurimanju && p.chibiSigh > .30));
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
            else if (happyClose)
            {
                if (Math.Abs(u) < eyeSize * .96)
                {
                    double k = (p.happy > .45 || p.chibiSigh > .30) ? 1.0 : -1.0;
                    double arc = (1.15 - 2.05 * u * u / eyeRSq) * k;
                    if (Math.Abs(v - arc) < .96) return ink;
                }
            }
            else
            {
                double y = v * invEyeOpen;
                double d = u * u + y * y;
                if (d < eyeRSq)
                {
                    double hiBoost = (coat == Characters.Momonga ? 0.04 * p.chibiExpr : 0.0);
                    double hiR = (coat == Characters.Momonga ? .33 : (coat == Characters.Kurimanju || coat == Characters.Rakko) ? .28 : .31) + hiBoost;
                    double g1 = (u + eyeSize * .18) * (u + eyeSize * .18) + (v - eyeSize * .28) * (v - eyeSize * .28);
                    if (g1 < (eyeSize * hiR) * (eyeSize * hiR) * eyeOpen) return RGB(0xffffff);

                    // Momonga extra tiny starry sparkle pin-dot!
                    if (coat == Characters.Momonga)
                    {
                        double gStar = (u - eyeSize * .36) * (u - eyeSize * .36) + (v - eyeSize * .12) * (v - eyeSize * .12);
                        if (gStar < (eyeSize * (.12 + .04 * p.chibiExpr)) * (eyeSize * (.12 + .04 * p.chibiExpr)) * eyeOpen)
                            return RGB(0xffffff);
                    }

                    // Crisp bright curved Nagano lower white crescent hugging bottom curve of ink eye!
                    double loW = coat == Characters.Momonga ? .34 : (coat == Characters.Kurimanju || coat == Characters.Rakko || coat == Characters.Usagi) ? .24 : .30;
                    double loH = coat == Characters.Momonga ? .15 : .13;
                    double lc = u * u / (eyeRSq * loW) + (v + eyeSize * .44) * (v + eyeSize * .44) / (eyeRSq * loH);
                    if (lc < 1.0 && v < -eyeSize * .18) return RGB(0xffffff);
                    if (look.HasCustomEye)
                    {
                        double rad = Math.Sqrt(d) * invEyeR;
                        if (rad > 0.52 && rad < 0.92)
                            return Blend(iris, ink, Ease.Ramp(rad, 0.74, 0.96) * 0.45);
                    }
                    return ink;
                }
            }
        }

        // 3. Rosy Oval Pink Cheeks + 3 Crisp Finite Nagano Pen Strokes (///)!
        if (ty < 2.2 && ty > -6.0 && ax > 8.2 && ax < 20.6)
        {
            double cx = ax - 14.2, cy = ty + 1.5;
            double d = cx * cx / 21.5 + cy * cy / 7.8;
            if (d < 1.0)
            {
                double blushAmt = (coat == Characters.Kurimanju && p.chibiSigh > .25) ? .76
                                : (coat == Characters.Kurimanju || coat == Characters.Rakko) ? .52
                                : .64;
                int blushCol = (coat == Characters.Chiikawa && look.HasCustomMark) ? accCol : RGB(0xffa4bc);
                int blushed = Blend(baseColor, blushCol, (blushAmt + .28 * p.blush) * (1.0 - .28 * d));
                // 3 crisp, countable finite diagonal Nagano ink strokes (///)!
                double lx = tx - (tx > 0 ? 14.2 : -14.2);
                double s = lx * 0.88 - cy * 0.46;
                double t = lx * 0.46 + cy * 0.88;
                if (Math.Abs(t) < 1.48)
                {
                    if (Math.Abs(s + 1.75) < 0.42 || Math.Abs(s) < 0.42 || Math.Abs(s - 1.75) < 0.42)
                        return Blend(blushed, ink, .84);
                }
                return blushed;
            }
        }

        // Kurimanju canonical warm rosy nose-bridge oval blush (1:1 kurimanju.png!)
        if (coat == Characters.Kurimanju && tz > 11.0 && ax < 3.6 && ty > 0.2 && ty < 4.4)
        {
            double nd = tx * tx / 9.2 + (ty - 2.3) * (ty - 2.3) / 3.8;
            if (nd < 1.0)
            {
                int nBlush = Blend(baseColor, RGB(0xffa4bc), (.54 + .28 * p.chibiSigh) * (1.0 - .30 * nd));
                double ns = tx * 0.88 - (ty - 2.3) * 0.46;
                double nt = tx * 0.46 + (ty - 2.3) * 0.88;
                if (Math.Abs(nt) < 0.85 && (Math.Abs(ns + 1.25) < 0.30 || Math.Abs(ns) < 0.30 || Math.Abs(ns - 1.25) < 0.30))
                    return Blend(nBlush, ink, .72);
                return nBlush;
            }
        }

        // 4. Canonical Nagano Nose right above the 'w' mouth!
        if (tz > 11.0)
        {
            if (coat == Characters.Rakko)
            {
                // Rakko's prominent dark oval sea-otter nose!
                if (tx * tx / 3.10 + (ty + 0.05) * (ty + 0.05) / 1.45 < 1.0)
                    return ink;
            }
            else if (coat == Characters.Shisa)
            {
                if (tx * tx / 1.55 + (ty + 0.05) * (ty + 0.05) / 0.85 < 1.0)
                    return ink;
            }
            else
            {
                if (tx * tx / 0.85 + (ty + 0.15) * (ty + 0.15) / 0.62 < 1.0)
                    return ink;
            }
        }

        // 5. Mouth: Usagi manic "YAHA!!" shout, Kurimanju blissed "HAAA~!" sigh, open cheer (with tiny fang!), or Nagano 'w' smile!
        double effMouth = Math.Max(p.mouth, Math.Max(p.chibiYaha * 1.15, coat == Characters.Kurimanju ? p.chibiSigh * 0.85 : 0.0));
        if (effMouth > .08 && ax < 6.4 && ty < -0.1)
        {
            double widthSq = (coat == Characters.Usagi && p.chibiYaha > .25) ? 18.5 : 13.5;
            double my = (ty + 3.4) / Math.Max(.38, effMouth);
            double md = tx * tx / widthSq + my * my / 12.0;
            if (md < 1.28)
            {
                if (md > .82) return ink;
                if ((coat == Characters.Hachiware || coat == Characters.Furuhonya || coat == Characters.Shisa) && my > .30 && Math.Abs(ax - 1.75) < .62)
                    return RGB(0xffffff);
                return my < -.12 ? RGB(0xff92a8) : RGB(0x8e2d3b);
            }
        }
        if (effMouth < .14 && ax < 4.8 && ty < 0.3 && ty > -6.0)
        {
            double wSpan = coat == Characters.Usagi ? 3.85 : 3.25;
            double wCurve = -1.85 - p.smile * .28 + .42 * (ax - 1.58) * (ax - 1.58);
            if (Math.Abs(ty - wCurve) < .60 && ax < wSpan)
                return ink;
            // Hachiware & Furuhonya: joyful mini smile pouch beneath 'w' with CRISP TINY WHITE SINGLE FANG (never white-on-white!)
            if ((coat == Characters.Hachiware || coat == Characters.Furuhonya) && ty < wCurve - .05 && ty > -4.55 && ax < 2.45)
            {
                double pouchD = tx * tx / 5.2 + (ty + 2.85) * (ty + 2.85) / 2.65;
                if (pouchD < 1.18)
                {
                    if (pouchD > 0.72) return ink;
                    if (tx > 0.45 && tx < 1.75 && ty > -2.95) return RGB(0xffffff); // crisp gleaming tiny white single fang!
                    return ty < -3.05 ? RGB(0xff9eb4) : RGB(0x6e2430);
                }
            }

            double lipW = coat == Characters.Usagi ? 2.15 : 1.25;
            double lipY = (coat == Characters.Hachiware || coat == Characters.Furuhonya) ? (-4.95 + .16 * ax * ax) : (-3.75 + .18 * ax * ax);
            if (ax < lipW && Math.Abs(ty - lipY) < .52)
                return ink;
        }

        return baseColor;
    }

    // Group 4 Wild #31 Red Panda & Group 3 #37 Bloompan: white cheek/muzzle mask, rust tear-stripes + optional hero shinobi mask/visor!
    int MaskRedPanda(double tx, double ty, double tz, double shade)
    {
        int visorCol;
        if (TryHeroVisor(tx, ty, tz, out visorCol))
            return Velvet(visorCol, shade * 0.55);

        double ax = Math.Abs(tx);
        bool isHero = spec.Costume != CostumeKind.None;
        int cheekWhite = isHero ? RGB(0xfff6ec) : accCol;
        int tearRust = isHero ? RGB(0x9c3214) : accCol2;
        int coatCol = fur;
        if (tz > 3.5)
        {
            // White cheek puffs & white muzzle mask (strictly preserved on Bloompan!)
            double cheekW = (ax - 13.5) * (ax - 13.5) / 86.0 + (ty + 4.4) * (ty + 4.4) / 48.0;
            double muzzleW = (tx * tx) / 76.0 + (ty + 4.4) * (ty + 4.4) / 36.0;
            if (cheekW < 1.0 || muzzleW < 1.0)
                coatCol = cheekWhite;
            // Crisp white eyebrow spots cleanly above each eye!
            double browPip = (ax - 7.0) * (ax - 7.0) / 12.5 + (ty - 8.4) * (ty - 8.4) / 6.2;
            if (tz > 7.5 && browPip < 1.0)
                coatCol = Blend(coatCol, cheekWhite, Ease.Ramp(browPip, 1.0, 0.45));
            // Signature cinnamon-rust vertical tear-stripes descending from under each eye!
            if (tz > 6.5 && ty < 0.8 && ty > -10.2 && Math.Abs(ax - 7.8) < 2.25)
                coatCol = Blend(coatCol, tearRust, Ease.Ramp(2.25 - Math.Abs(ax - 7.8), 0.0, 1.0) * 0.92);
        }
        if (spec.Costume == CostumeKind.HeroSuitMask)
        {
            // Bloompan: Sleek Spring-Jade Shinobi Forehead Band (cleanly ABOVE white eyebrow pips!) & cheek-sweep domino + sakura gem!
            double frontMix = Ease.Ramp(tz, -1.0, 5.0);
            double bandTop = Ease.Mix(12.0, 13.0 - 0.012 * ax * ax, frontMix);
            double bandBot = Ease.Mix(9.2, 9.6 - 0.008 * ax * ax, frontMix);
            if (ty <= bandTop + 0.55 && ty >= bandBot - 0.55)
            {
                bool onEdge = ty > bandTop || ty < bandBot || ty > bandTop - 0.50 || ty < bandBot + 0.50;
                coatCol = onEdge ? pupil : stripe;
                // Glowing sakura-pink forehead gem centered on shinobi headband!
                if (tz > 9.5 && ax * ax + (ty - 11.3) * (ty - 11.3) < 3.4)
                    return (ax * ax + (ty - 11.5) * (ty - 11.5) < 1.3) ? RGB(0xfff0f6) : accCol;
            }
            // Sleek emerald shinobi domino wing framing outer eye corners cleanly ABOVE white cheeks
            double domTop = Ease.Mix(5.0, 6.2 + Math.Max(0, ax - 8.5) * 0.25 - 1.2 * Math.Exp(-(ax * ax) / 12.0), frontMix);
            double domBot = Ease.Mix(1.0, -0.4 + Math.Max(0, ax - 8.5) * 0.22 + 1.1 * Math.Exp(-(ax * ax) / 10.0), frontMix);
            if (ty <= domTop + 0.65 && ty >= domBot - 0.65)
            {
                bool onEdge = ty > domTop || ty < domBot || ty > domTop - 0.55 || ty < domBot + 0.55;
                coatCol = onEdge ? pupil : stripe;
            }
        }
        int baseColor = Velvet(coatCol, shade);
        if (tz < 5.0) return baseColor;

        // Expressive Red Panda eyes with delicate colored iris ring (vivid when HasCustomEye)
        V eye = tx > 0 ? leftEye : rightEye;
        double u = (tx - eye.x) * 1.02, v = ty - eye.y;
        double rLim = eyeSize + 1.0;
        if (Math.Abs(u) < rLim && Math.Abs(v) < rLim)
        {
            if (p.dizzy > .12)
            {
                double d2 = u * u + v * v;
                if (d2 < eyeRSq && Math.Cos(Math.Atan2(v, u) - Math.Sqrt(d2) * 3.05 + p.phase * Ease.Tau) > .05) return pupil;
            }
            else if (p.open < .19 || p.happy > .67)
            {
                if (Math.Abs(u) < eyeSize * .94)
                {
                    double k = p.happy > .5 ? 1.0 : -0.9;
                    double arc = (1.10 - 2.0 * u * u / eyeRSq) * k;
                    if (Math.Abs(v - arc) < 0.95) return pupil;
                }
            }
            else
            {
                double y = v * invEyeOpen;
                double d = u * u + y * y;
                if (d < eyeRSq)
                {
                    double g1 = (u + 1.25) * (u + 1.25) + (v - 1.45) * (v - 1.45);
                    double g2 = (u - 1.20) * (u - 1.20) + (v + 0.95) * (v + 0.95);
                    if (g1 < 1.35 * eyeOpen || g2 < 0.34 * eyeOpen) return RGB(0xffffff);
                    double rad = Math.Sqrt(d) * invEyeR;
                    double pupLim = look.HasCustomEye ? 0.56 : 0.72;
                    if (rad > pupLim)
                        return Blend(iris, pupil, Ease.Ramp(rad, 0.80, 1.0) * 0.48);
                    return pupil;
                }
            }
        }
        // Soft rosy blush on white cheeks
        if (p.blush > 0.15 && ty < -1.5 && ty > -8.0 && ax > 10.5 && ax < 18.5)
        {
            double db = (ax - 14.5) * (ax - 14.5) / 15.0 + (ty + 4.8) * (ty + 4.8) / 5.5;
            if (db < 1.0) baseColor = Blend(baseColor, RGB(0xff8e9e), (.22 + .42 * p.blush) * (1.0 - db));
        }
        // Glossy dark button nose + cheerful red panda smile / open "YUFF!" mouth
        if (tz > 14.5 && ax < 2.8 && ty < -1.2 && ty > -4.6)
        {
            if (tx * tx / 6.2 + (ty + 2.8) * (ty + 2.8) / 2.6 < 1.0)
                return (ty > -2.2 && ax < 1.1) ? RGB(0x523b34) : RGB(0x1b100c);
        }
        if (p.mouth > .08 && ax < 5.2 && ty < -3.6 && ty > -10.5)
        {
            double my = (ty + 6.4) / Math.Max(.35, p.mouth);
            double md = tx * tx / 16.0 + my * my / 12.0;
            if (md < 1.0) return my < -.2 ? RGB(0xff94a8) : RGB(0x7c2832);
        }
        else if (tz > 13.5 && ax < 4.0 && ty < -4.2 && ty > -8.4)
        {
            double smY = -5.6 - p.smile * .35 + .36 * (ax - 1.55) * (ax - 1.55);
            if (Math.Abs(ty - smY) < .52 && ax < 3.4) return RGB(0x3a2018);
        }
        return baseColor;
    }

    // Group 4 Wild #32: Coral Crab — glossy coral-red domed shell with warm sun-sheen & adorable happy crab smile!
    int MaskCrab(double tx, double ty, double tz, double shade)
    {
        double ax = Math.Abs(tx);
        int shellCol = fur;
        // Subtle glossy coral carapace dome highlights & warm shell speckles
        if (ty > 3.5 && (tx * tx / 260.0 + (tz - 2.0) * (tz - 2.0) / 150.0) < 1.0)
            shellCol = Blend(shellCol, shadeHi, Ease.Ramp(ty, 3.5, 13.5) * 0.28);
        if (coatVar == 1 && ty > 1.0 && tz > -10.0)
        {
            // Sea-Pearl Crab: subtle luminous seafoam shell pearl spots
            double sp = Math.Sin(tx * 0.45) * Math.Cos(tz * 0.42 + ty * 0.25);
            if (sp > 0.72)
                shellCol = Blend(shellCol, accCol2, Ease.Ramp(sp, 0.72, 0.96) * 0.55);
        }
        // Subtle warm peach-coral rim along lower shell lip (vivid golden lip trim on CoatVariant 2!)
        if (coatVar == 2 && ty < -6.2)
            shellCol = Blend(shellCol, accCol2, Ease.Ramp(-ty, 6.2, 10.6) * 0.90);
        else if (ty < -8.0)
            shellCol = Blend(shellCol, accCol2, Ease.Ramp(-ty, 8.0, 12.8) * 0.40);

        int baseColor = Velvet(shellCol, shade);
        if (tz < 12.5) return baseColor;

        // Cute rosy coral-pink crab cheeks on front shell!
        if (ty < 2.0 && ty > -6.5 && ax > 7.5 && ax < 17.0)
        {
            double db = (ax - 12.2) * (ax - 12.2) / 18.0 + (ty + 1.8) * (ty + 1.8) / 7.0;
            if (db < 1.0)
                baseColor = Blend(baseColor, RGB(0xffb4c4), (.36 + .38 * p.blush) * (1.0 - db * 0.7));
        }
        // Cheerful crab mouth on front shell (opens happily for "SNIP!")
        if (p.mouth > .08 && ax < 5.6 && ty < 0.8 && ty > -7.2)
        {
            double my = (ty + 2.8) / Math.Max(.36, p.mouth);
            double md = tx * tx / 19.0 + my * my / 11.0;
            if (md < 1.0) return my < -.2 ? RGB(0xff9eb0) : RGB(0x6e1822);
        }
        else if (ax < 6.4 && ty < 0.5 && ty > -6.2)
        {
            double smY = -3.4 - p.smile * .45 + .075 * tx * tx;
            if (Math.Abs(ty - smY) < .62 && ax < 5.8) return RGB(0x4a1210);
        }
        return baseColor;
    }

    // Group 4 Wild #34 Zen Capybara & Group 3 #41 Prismbara: boxy chestnut snout, serene half-closed Zen eyes + Mystic Brow Circlet!
    int MaskCapybara(double tx, double ty, double tz, double shade)
    {
        int visorCol;
        if (TryHeroVisor(tx, ty, tz, out visorCol))
            return Velvet(visorCol, shade * 0.55);

        double ax = Math.Abs(tx);
        bool isHero = spec.Costume != CostumeKind.None;
        int snoutTint = isHero ? RGB(0x6e4728) : stripe;
        int coatCol = fur;
        // Darker chestnut-brown capybara boxy snout & bridge patch (kept warm chestnut on Prismbara!)
        if (tz > 13.5 && ty < 4.8 && ty > -9.5 && ax < 10.2)
            coatCol = Blend(fur, snoutTint, Ease.Ramp(tz, 13.5, 19.0) * 0.62);
        if (spec.Costume == CostumeKind.HeroSuitMask)
        {
            // Prismbara: Amethyst-Gold Mystic Brow Circlet cleanly ABOVE serene Zen eyes (never covers eyes!) + glowing cyan third-eye prism diamond!
            double frontMix = Ease.Ramp(tz, -1.0, 5.0);
            double cTop = Ease.Mix(11.6, 12.6 - 0.010 * ax * ax, frontMix);
            double cBot = Ease.Mix(8.8, 9.2 - 0.008 * ax * ax, frontMix);
            if (ty <= cTop + 0.60 && ty >= cBot - 0.60)
            {
                bool onTrim = ty > cTop || ty < cBot || ty > cTop - 0.55 || ty < cBot + 0.55;
                coatCol = onTrim ? RGB(0xffd66b) : stripe;
            }
            if (tz > 9.5)
            {
                double dGem = ax * 1.15 + Math.Abs(ty - 10.8) * 0.72;
                if (dGem < 2.65)
                {
                    if (dGem > 2.05) return RGB(0xffd66b);
                    return (tx > 0 && ty > 10.8) ? RGB(0xeaffff) : accCol2;
                }
            }
        }
        int baseColor = Velvet(coatCol, shade);
        if (tz < 5.5) return baseColor;

        // Serene half-closed Zen Eyes (open gently when startled/excited/swatting!)
        V eye = tx > 0 ? leftEye : rightEye;
        double u = (tx - eye.x) * 1.02, v = ty - eye.y;
        double rLim = eyeSize + 1.2;
        if (Math.Abs(u) < rLim && Math.Abs(v) < rLim)
        {
            if (p.dizzy > .12)
            {
                double d2 = u * u + v * v;
                if (d2 < eyeRSq && Math.Cos(Math.Atan2(v, u) - Math.Sqrt(d2) * 3.05 + p.phase * Ease.Tau) > .05) return pupil;
            }
            else if (p.open < .19 || p.happy > .67)
            {
                // Blissful closed hot-spring zen smile eyes
                if (Math.Abs(u) < eyeSize * .95)
                {
                    double arc = p.happy > .5 ? (0.45 - 0.9 * u * u / eyeRSq) : (-0.35 + 0.6 * u * u / eyeRSq);
                    if (Math.Abs(v - arc) < 0.85) return pupil;
                }
            }
            else
            {
                double alert = Ease.Limit(Math.Max(p.spark * 0.85, Math.Max(p.pupil, Math.Max(p.slapL + p.slapR, p.open > 1.01 ? 1.0 : 0.0))));
                double upperLidY = Ease.Mix(0.15, eyeSize * 0.72, alert);
                double y = v * invEyeOpen * 1.18;
                double d = u * u + y * y;
                if (d < eyeRSq)
                {
                    if (v > upperLidY)
                    {
                        if (v < upperLidY + 0.78) return pupil; // crisp serene zen flat upper lid line!
                        return Velvet(Blend(coatCol, shadeLo, 0.25), shade);
                    }
                    double g1 = (u + 0.80) * (u + 0.80) + (v - (upperLidY - 0.90)) * (v - (upperLidY - 0.90));
                    if (g1 < 0.48 * eyeOpen) return RGB(0xffffff);
                    double rad = Math.Sqrt(d) * invEyeR;
                    if (look.HasCustomEye && rad > 0.46 && rad < 0.92)
                        return Blend(iris, pupil, Ease.Ramp(rad, 0.74, 0.98) * 0.42);
                    return pupil;
                }
            }
        }
        // Soft warm rosy hot-spring blush
        if (p.blush > 0.12 && ty < 2.0 && ty > -4.5 && ax > 9.0 && ax < 16.5)
        {
            double db = (ax - 12.6) * (ax - 12.6) / 14.0 + (ty + 1.0) * (ty + 1.0) / 5.5;
            if (db < 1.0) baseColor = Blend(baseColor, RGB(0xff9298), (.20 + .38 * p.blush) * (1.0 - db));
        }
        // Iconic wide-set capybara slit nostrils & calm inverted-Y mouth on front face of boxy snout!
        if (tz > 19.5 && ax < 6.4 && ty < 2.2 && ty > -7.8)
        {
            double ndx = ax - 3.6, ndy = ty + 0.4;
            double rotN = ndx * 0.82 - ndy * 0.56;
            double rotM = ndx * 0.56 + ndy * 0.82;
            if (rotN * rotN / 1.45 + rotM * rotM / 0.52 < 1.0)
                return RGB(0x24140b);
            if (p.mouth > .08 && ax < 4.5 && ty < -2.6)
            {
                double my = (ty + 4.8) / Math.Max(.35, p.mouth);
                if (tx * tx / 14.0 + my * my / 9.0 < 1.0)
                    return my < -.15 ? RGB(0xff9aa8) : RGB(0x6b262e);
            }
            else
            {
                // Calm capybara vertical philtrum + gentle curved inverted-Y mouth
                if (ax < 0.48 && ty < -1.0 && ty > -4.2) return RGB(0x2d1a0f);
                double yM = -4.2 - 0.36 * ax;
                if (ax < 4.2 && Math.Abs(ty - yM) < 0.52) return RGB(0x2d1a0f);
            }
        }
        return baseColor;
    }

    // Group 4 Wild #35 Emperor Penguin & Group 3 #36 Tideguin: sleek orange/coral 3D beak + glowing aqua HeroVisor!
    int MaskPenguin(double tx, double ty, double tz, double shade)
    {
        double ax = Math.Abs(tx);
        bool isHero = spec.Costume != CostumeKind.None;
        // 3D Sculpted Vibrant Orange/Coral Beak protruding cleanly at front (strictly preserved on Tideguin!)
        if (tz > 14.2 && ax < 6.0 && ty < 1.6 && ty > -7.6)
        {
            if (p.mouth > .08 && tz > 15.2 && ax < 3.4 && ty < -2.2 && ty > -5.6)
            {
                double my = (ty + 3.6) / Math.Max(.35, p.mouth);
                if (tx * tx / 9.5 + my * my / 5.2 < 1.0)
                    return my < -0.15 ? RGB(0xff90a0) : RGB(0x8c242e);
            }
            int beakCol = isHero ? accCol2 : accCol;
            if (ty > -1.4 && ax < 2.2) beakCol = Blend(beakCol, RGB(0xffd078), 0.38);
            else if (Math.Abs(ty + 2.9 + 0.08 * ax) < 0.42 && ax < 4.2) beakCol = RGB(0xa84b0c);
            else if (ty < -3.0) beakCol = Blend(beakCol, RGB(0xd96814), 0.35);
            return Velvet(beakCol, shade);
        }

        int visorCol;
        if (TryHeroVisor(tx, ty, tz, out visorCol))
            return Velvet(visorCol, shade * 0.55);

        int coatCol = fur;
        // Iconic Emperor Penguin twin golden-amber ear patches (or subtle aqua hydro-cheek trims on Tideguin!)
        if (tz > -3.0 && ax > 7.8 && ty < 3.4 && ty > -11.5)
        {
            double gx = (ax - 12.6) / 5.2;
            double gy = (ty + 3.6) / 6.8;
            double gd = gx * gx + gy * gy;
            if (gd < 1.0)
            {
                if (isHero)
                    coatCol = Blend(coatCol, accCol, Ease.Ramp(gd, 1.0, 0.48) * 0.36);
                else
                {
                    int goldPatch = Blend(accCol2, RGB(0xfff0b0), Ease.Ramp(-ty, -1.0, 9.0) * 0.45);
                    coatCol = Blend(coatCol, goldPatch, Ease.Ramp(gd, 1.0, 0.38));
                }
            }
        }
        int baseColor = Velvet(coatCol, shade);
        if (tz < 5.0) return baseColor;

        // Expressive Glossy Emperor Penguin Eyes (bright catchlights + optional custom iris ring!)
        V eye = tx > 0 ? leftEye : rightEye;
        double u = (tx - eye.x) * 1.02, v = ty - eye.y;
        double rLim = eyeSize + 1.0;
        if (Math.Abs(u) < rLim && Math.Abs(v) < rLim)
        {
            if (p.dizzy > .12)
            {
                double d2 = u * u + v * v;
                if (d2 < eyeRSq && Math.Cos(Math.Atan2(v, u) - Math.Sqrt(d2) * 3.05 + p.phase * Ease.Tau) > .05) return RGB(0xfdfeff);
            }
            else if (p.open < .19 || p.happy > .67)
            {
                if (Math.Abs(u) < eyeSize * .94)
                {
                    double k = p.happy > .5 ? 1.0 : -0.9;
                    double arc = (1.05 - 2.0 * u * u / eyeRSq) * k;
                    if (Math.Abs(v - arc) < 0.92) return RGB(0xfdfeff);
                }
            }
            else
            {
                double y = v * invEyeOpen;
                double d = u * u + y * y;
                if (d < eyeRSq)
                {
                    // Soft pale-white outer ring so dark penguin eyes pop crisply against the slate-navy crown!
                    double rad = Math.Sqrt(d) * invEyeR;
                    if (rad > 0.84) return Blend(RGB(0xdce8f8), baseColor, Ease.Ramp(rad, 0.84, 1.0) * 0.55);
                    double g1 = (u + 1.15) * (u + 1.15) + (v - 1.30) * (v - 1.30);
                    double g2 = (u - 1.05) * (u - 1.05) + (v + 0.85) * (v + 0.85);
                    if (g1 < 1.15 * eyeOpen || g2 < 0.28 * eyeOpen) return RGB(0xffffff);
                    if (look.HasCustomEye && rad > 0.48)
                        return Blend(iris, pupil, Ease.Ramp(rad, 0.68, 0.84) * 0.40);
                    return pupil;
                }
            }
        }
        // Cute rosy pink cheek blush when happy/petted
        if (p.blush > 0.15 && ty < 0.5 && ty > -5.5 && ax > 8.0 && ax < 14.5)
        {
            double db = (ax - 11.0) * (ax - 11.0) / 11.0 + (ty + 2.2) * (ty + 2.2) / 5.0;
            if (db < 1.0) baseColor = Blend(baseColor, RGB(0xff92a4), (.24 + .38 * p.blush) * (1.0 - db));
        }
        return baseColor;
    }
}
