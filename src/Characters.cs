using System;

internal enum BodyArchetype
{
    Cat, Chibi, Snowball, Bunny, Dog, Bear, Fox,
    Terrier, ShaggyGiant, PomFluff, FatCat, PugCompact, DachshundLong, GuineaPig,
    RedPanda, Crab, Capybara, Penguin
}

internal enum EarKind
{
    CatPointed, HachiwareCat, ChiikawaRound, UsagiBunny, SnowballEars,
    BunnyTall, RoundSmall, SquirrelCupped, OtterRound, KurimanjuNub,
    LionCurled, CrabHeadbandClaw, DogFloppy, FoxTall,
    TerrierFold, ShaggyDrop, SpitzPoint, PugButton, HoundLong, GuineaPetal,
    None, RedPandaRound, CrabEyeStalk
}

internal enum TailKind
{
    None, CatLong, FatCatStriped, HachiwareTail, ChibiPom, PomPom,
    SquirrelCloud, OtterTail, ShisaCoil, ShortWag, FoxFluffy, ShaggyBush, PomCurl, PugCurl,
    RingedPlume
}

internal enum FaceKind
{
    Feline, Chiikawa, Snowball,
    MaxTerrier, DukeShaggy, GidgetPom, ChloeFatCat, MelPug, BuddyDachshund, NormanGuinea,
    RedPanda, Crab, Capybara, Penguin
}

internal enum AccKind
{
    None, SantaHat, HeroCape,
    MomongaCheeks, RakkoCapeSword, ShisaMane, FuruhonyaBand,
    SnowballFluff, MaxCollar, DukeShaggyCollar, GidgetBowRuff, MelCollar, BuddyCollar,
    CapyYuzu,
    HeroHydroPack, HeroTwinScarf, HeroAeroWings, HeroSolarMane, HeroCyberHeadset, HeroPrismCrown
}

internal enum CostumeKind
{
    None,
    HeroSuitMask,
    HeroHood,
    HeroVisor
}

internal enum PowerKind
{
    None = 0,
    Lightning = 1,
    Fire = 2,
    Ice = 3,
    Quake = 4,
    Shadow = 5,
    Stars = 6,
    Water = 7,
    Nature = 8,
    Wind = 9,
    Solar = 10,
    Sonic = 11,
    Crystal = 12
}

// Signature personal prop for every character (drives the "Follow Pet's Signature Prop" cursor!)
internal enum PropKind
{
    Fish,
    CandyCane,
    SasumataPink,
    SasumataBlue,
    UsagiStaff,
    Peach,
    Sword,
    DrinkCan,
    RamenBowl,
    Book,
    Carrot,
    TennisBall,
    Bone,
    PinkPillow,
    RoastChicken,
    Acorn,
    MixerWhisk,
    SunflowerSeed,
    LightningBolt,
    FlameOrb,
    IceCrystal,
    EarthHammer,
    ShadowMask,
    StarWand,
    Berry,
    Bamboo,
    Seashell,
    Frisbee,
    Yuzu,
    IceFish,
    HydroTrident,
    BlossomFan,
    WindShuriken,
    SolarShield,
    SonicMic,
    PrismGem
}

internal struct PetLookOptions
{
    public int ShadingMode;  // 0 = Soft 3D, 1 = Flat Cartoon, 2 = Plush Velvet
    public int OutlineStyle; // 0 = Auto, 1 = Sticker White, 2 = Thin Ink, 3 = None
    public bool HasCustomFur;
    public int CustomFurRgb; // 0x00RRGGBB
    public bool HasCustomEye;
    public int CustomEyeRgb; // 0x00RRGGBB
    public int CoatVariant;  // 0 = Nguyên bản, 1 = Biến thể A, 2 = Biến thể B
    public bool HasCustomMark;
    public int CustomMarkRgb; // 0x00RRGGBB

    public static readonly PetLookOptions Default = new PetLookOptions();

    public bool IsDefault
    {
        get
        {
            return ShadingMode == 0 && OutlineStyle == 0 &&
                   !HasCustomFur && !HasCustomEye &&
                   CoatVariant == 0 && !HasCustomMark;
        }
    }

    public bool SameAs(PetLookOptions other)
    {
        return ShadingMode == other.ShadingMode &&
               OutlineStyle == other.OutlineStyle &&
               HasCustomFur == other.HasCustomFur &&
               (!HasCustomFur || CustomFurRgb == other.CustomFurRgb) &&
               HasCustomEye == other.HasCustomEye &&
               (!HasCustomEye || CustomEyeRgb == other.CustomEyeRgb) &&
               CoatVariant == other.CoatVariant &&
               HasCustomMark == other.HasCustomMark &&
               (!HasCustomMark || CustomMarkRgb == other.CustomMarkRgb);
    }

    public static PetLookOptions Create(int shading, int outline, int furRgb, int eyeRgb)
    {
        return Create(shading, outline, furRgb, eyeRgb, 0, -1);
    }

    public static PetLookOptions Create(int shading, int outline, int furRgb, int eyeRgb, int coatVariant, int markRgb)
    {
        PetLookOptions opt = new PetLookOptions();
        opt.ShadingMode = shading >= 0 && shading <= 2 ? shading : 0;
        opt.OutlineStyle = outline >= 0 && outline <= 3 ? outline : 0;
        if (furRgb >= 0)
        {
            opt.HasCustomFur = true;
            opt.CustomFurRgb = furRgb & 0x00FFFFFF;
        }
        if (eyeRgb >= 0)
        {
            opt.HasCustomEye = true;
            opt.CustomEyeRgb = eyeRgb & 0x00FFFFFF;
        }
        opt.CoatVariant = coatVariant < 0 ? 0 : (coatVariant >= Characters.CoatVariantCount ? Characters.CoatVariantCount - 1 : coatVariant);
        if (markRgb >= 0)
        {
            opt.HasCustomMark = true;
            opt.CustomMarkRgb = markRgb & 0x00FFFFFF;
        }
        return opt;
    }
}

internal sealed class CharacterSpec
{
    public readonly int Id;
    public readonly int Group; // 0 = Cats (8), 1 = Chiikawa (8), 2 = Secret Life of Pets (8), 3 = Superheroes (12), 4 = Wild (6)
    public readonly string Key;
    public readonly BodyArchetype Body;
    public readonly EarKind Ears;
    public readonly TailKind Tail;
    public readonly FaceKind Face;
    public readonly AccKind Accessory;
    public readonly CostumeKind Costume;
    public readonly PowerKind DefaultPower;
    public readonly PropKind SignatureProp;
    public readonly int Fur, Mark, Iris, Seam, Border, Pupil, ShadeLo, ShadeHi, AccColor, AccColor2, PowerColor;
    public readonly string VoiceCue;
    public readonly string CallWord;

    public CharacterSpec(
        int id, int group, string key,
        BodyArchetype body, EarKind ears, TailKind tail, FaceKind face, AccKind acc, PropKind prop,
        int fur, int mark, int iris, int seam, int border, int pupil,
        int shadeLo, int shadeHi, int accColor, int accColor2,
        string voiceCue, string callWord,
        CostumeKind costume = CostumeKind.None, PowerKind power = PowerKind.None, int powerColor = 0)
    {
        Id = id; Group = group; Key = key;
        Body = body; Ears = ears; Tail = tail; Face = face; Accessory = acc; SignatureProp = prop;
        Costume = costume; DefaultPower = power;
        Fur = fur; Mark = mark; Iris = iris; Seam = seam; Border = border; Pupil = pupil;
        ShadeLo = shadeLo; ShadeHi = shadeHi; AccColor = accColor; AccColor2 = accColor2;
        PowerColor = powerColor != 0 ? powerColor : (accColor != 0 ? accColor : iris);
        VoiceCue = voiceCue; CallWord = callWord;
    }
}

internal static class Characters
{
    // Group 0: 7 Original PawCursor 3D Cats + Santa Paws (0..7)
    public const int PawBlack   = 0;
    public const int PawOrange  = 1;
    public const int PawWhite   = 2;
    public const int PawCalico  = 3;
    public const int PawSilver  = 4;
    public const int PawTabby   = 5;
    public const int PawSiamese = 6;
    public const int SantaPaws  = 7;

    // Group 1: 8 Official Chiikawa 3D Characters (8..15)
    public const int Chiikawa   = 8;
    public const int Hachiware  = 9;
    public const int Usagi      = 10;
    public const int Momonga    = 11;
    public const int Rakko      = 12;
    public const int Kurimanju  = 13;
    public const int Shisa      = 14;
    public const int Furuhonya  = 15;

    // Group 2: 8 The Secret Life of Pets ("Dang Cap Thu Cung") 3D Characters (16..23)
    public const int Snowball   = 16;
    public const int Max        = 17;
    public const int Duke       = 18;
    public const int Gidget     = 19;
    public const int Chloe      = 20;
    public const int Mel        = 21;
    public const int Buddy      = 22;
    public const int Norman     = 23;

    // Group 3: 6 Superheroes converted from cat-cursor Mac-only update (24..29)
    public const int Voltpaw    = 24;
    public const int Emberfox   = 25;
    public const int Frostbun   = 26;
    public const int Bouldor    = 27;
    public const int Duskclaw   = 28;
    public const int Novahound  = 29;

    // Group 4: 6 Wild 3D Animals (30..35, IDs preserved for backward compatibility)
    public const int RedFox     = 30;
    public const int RedPanda   = 31;
    public const int CoralCrab  = 32;
    public const int GoldenDog  = 33;
    public const int Capybara   = 34;
    public const int Penguin    = 35;

    // Group 3 (Expanded): 6 New Superheroes (36..41)
    public const int Tideguin   = 36;
    public const int Bloompan   = 37;
    public const int Galewolf   = 38;
    public const int Solalion   = 39;
    public const int Pulsechip  = 40;
    public const int Prismbara  = 41;

    public const int Count = 42;
    public const int PropCount = (int)PropKind.PrismGem + 1;
    public const int CoatVariantCount = 3;
    public const int PowerCount = 12;
    public const int PowerOverrideCount = 14;
    public const int GroupTotal = 5;

    public static readonly int[][] GroupMembers =
    {
        new[] { 0, 1, 2, 3, 4, 5, 6, 7 },
        new[] { 8, 9, 10, 11, 12, 13, 14, 15 },
        new[] { 16, 17, 18, 19, 20, 21, 22, 23 },
        new[] { 24, 25, 26, 27, 28, 29, 36, 37, 38, 39, 40, 41 },
        new[] { 30, 31, 32, 33, 34, 35 }
    };

    public static readonly CharacterSpec[] All =
    {
        // --- Group 0: 7 PawCursor Cats + Santa Paws (0..7) ---
        new CharacterSpec(PawBlack,   0, "paw-black",   BodyArchetype.Cat, EarKind.CatPointed, TailKind.CatLong, FaceKind.Feline, AccKind.None, PropKind.Fish,
            0x181622, 0x050505, 0xffcc53, 0x3d364b, 0xf6f6f3, 0x0d0b17, 0x090810, 0x3a3552, 0, 0, "meow", "MEOW!"),
        new CharacterSpec(PawOrange,  0, "paw-orange",  BodyArchetype.Cat, EarKind.CatPointed, TailKind.CatLong, FaceKind.Feline, AccKind.None, PropKind.Fish,
            0xff9d49, 0xc15b27, 0xffedaf, 0xb4520f, 0xf6f6f3, 0x1d0d04, 0xc96228, 0xfff9ee, 0, 0, "chirp", "MEOW!"),
        new CharacterSpec(PawWhite,   0, "paw-white",   BodyArchetype.Cat, EarKind.CatPointed, TailKind.CatLong, FaceKind.Feline, AccKind.None, PropKind.Fish,
            0xfffdf8, 0x868a94, 0x55c8c5, 0x716f78, 0x827c91, 0x241f28, 0xd7d6e6, 0xffffff, 0, 0, "meow", "MEOW!"),
        new CharacterSpec(PawCalico,  0, "paw-calico",  BodyArchetype.Cat, EarKind.CatPointed, TailKind.CatLong, FaceKind.Feline, AccKind.None, PropKind.Fish,
            0xfff1d8, 0x322b37, 0xe6ba50, 0x844b32, 0x8b695b, 0x241f28, 0xd4b6a4, 0xfff9ee, 0, 0, "meow", "MEOW!"),
        new CharacterSpec(PawSilver,  0, "paw-silver",  BodyArchetype.Cat, EarKind.CatPointed, TailKind.CatLong, FaceKind.Feline, AccKind.None, PropKind.Fish,
            0xc8cfd8, 0x424855, 0xc1df74, 0x384354, 0xf6f6f3, 0x241f28, 0x8f9aad, 0xfff9ee, 0, 0, "meow", "MEOW!"),
        new CharacterSpec(PawTabby,   0, "paw-tabby",   BodyArchetype.Cat, EarKind.CatPointed, TailKind.CatLong, FaceKind.Feline, AccKind.None, PropKind.Fish,
            0xc0906b, 0x4d3027, 0xcfde78, 0x55301f, 0xf6f6f3, 0x241f28, 0x8d6347, 0xfff9ee, 0, 0, "meow", "MEOW!"),
        new CharacterSpec(PawSiamese, 0, "paw-siamese", BodyArchetype.Cat, EarKind.CatPointed, TailKind.CatLong, FaceKind.Feline, AccKind.None, PropKind.Fish,
            0xf5dfc0, 0x422d32, 0x5dcafa, 0x825f55, 0x896760, 0x191422, 0xc7a387, 0xfff9ee, 0, 0, "meow", "MEOW!"),
        new CharacterSpec(SantaPaws,  0, "santa-paws",  BodyArchetype.Cat, EarKind.CatPointed, TailKind.CatLong, FaceKind.Feline, AccKind.SantaHat, PropKind.CandyCane,
            0x181622, 0x050505, 0xffcc53, 0x3d364b, 0xf6f6f3, 0x0d0b17, 0x090810, 0x3a3552, 0xd9362b, 0xfcfbf8, "meow", "HO HO!"),

        // --- Group 1: 8 Official Chiikawa 3D Characters (8..15) ---
        new CharacterSpec(Chiikawa,   1, "chiikawa",    BodyArchetype.Chibi, EarKind.ChiikawaRound,   TailKind.ChibiPom,      FaceKind.Chiikawa, AccKind.None,           PropKind.SasumataPink,
            0xfffefa, 0x362824, 0x241916, 0x4b3934, 0x382a26, 0x1e1513, 0xe7ded8, 0xffffff, 0xffaac0, 0, "chirp", "WAH~!"),
        new CharacterSpec(Hachiware,  1, "hachiware",   BodyArchetype.Chibi, EarKind.HachiwareCat,    TailKind.HachiwareTail, FaceKind.Chiikawa, AccKind.None,           PropKind.SasumataBlue,
            0xfffefa, 0x77adc9, 0x222c3a, 0x425268, 0x323f52, 0x1a222d, 0xdce5f0, 0xffffff, 0x77adc9, 0xffffff, "meow", "NYA~!"),
        new CharacterSpec(Usagi,      1, "usagi",       BodyArchetype.Chibi, EarKind.UsagiBunny,      TailKind.PomPom,        FaceKind.Chiikawa, AccKind.None,           PropKind.UsagiStaff,
            0xfff2be, 0xfffdf6, 0x2b1e14, 0x57432d, 0x413020, 0x20160e, 0xe6d18a, 0xfffded, 0xffa6bd, 0, "voice-bunny", "YAHA!!"),
        new CharacterSpec(Momonga,    1, "momonga",     BodyArchetype.Chibi, EarKind.SquirrelCupped,  TailKind.SquirrelCloud, FaceKind.Chiikawa, AccKind.MomongaCheeks,  PropKind.Peach,
            0xfffefd, 0x9cd8f8, 0x222d3e, 0x415268, 0x314054, 0x1a222f, 0xdbe7f4, 0xffffff, 0xc0e7fc, 0x9cd8f8, "chirp", "LOOK!"),
        new CharacterSpec(Rakko,      1, "rakko",       BodyArchetype.Chibi, EarKind.OtterRound,      TailKind.OtterTail,     FaceKind.Chiikawa, AccKind.RakkoCapeSword, PropKind.Sword,
            0xf6e8ca, 0x32241d, 0x261b15, 0x4f3c30, 0x3b2c22, 0x1e1510, 0xdec9a0, 0xfffdf8, 0xffffff, 0xe2a83c, "voice-dog", "ONWARD!"),
        new CharacterSpec(Kurimanju,  1, "kurimanju",   BodyArchetype.Chibi, EarKind.KurimanjuNub,    TailKind.ChibiPom,      FaceKind.Chiikawa, AccKind.None,           PropKind.DrinkCan,
            0xfcebc4, 0x965b38, 0x2c1d14, 0x563c2a, 0x422d1f, 0x20150e, 0xe2c794, 0xfff9ea, 0x965b38, 0, "voice-bear", "HAAA~!"),
        new CharacterSpec(Shisa,      1, "shisa",       BodyArchetype.Chibi, EarKind.LionCurled,      TailKind.ShisaCoil,     FaceKind.Chiikawa, AccKind.ShisaMane,      PropKind.RamenBowl,
            0xfcf2d6, 0xee8d50, 0x2e1d14, 0x593824, 0x442b1c, 0x22150e, 0xe4d0a4, 0xfffcf2, 0xee8d50, 0xdc783c, "voice-dog", "RAMEN!"),
        new CharacterSpec(Furuhonya,  1, "furuhonya",   BodyArchetype.Chibi, EarKind.CrabHeadbandClaw,TailKind.None,          FaceKind.Chiikawa, AccKind.FuruhonyaBand,  PropKind.Book,
            0xfeeaf0, 0xf28fae, 0x351f28, 0x603b4a, 0x482c38, 0x24151c, 0xe8c6d3, 0xfff7fa, 0xf28fae, 0xda6c8f, "chirp", "READ~"),

        // --- Group 2: 8 The Secret Life of Pets ("Dang Cap Thu Cung") 3D Characters (16..23) ---
        new CharacterSpec(Snowball,   2, "snowball",    BodyArchetype.Snowball,      EarKind.SnowballEars, TailKind.PomPom,        FaceKind.Snowball,       AccKind.SnowballFluff,    PropKind.Carrot,
            0xffffff, 0xe898a6, 0x2e82eb, 0x9aaac0, 0x9eb0c6, 0x0b1220, 0xb0c2da, 0xffffff, 0xf97316, 0x22c55e, "voice-bunny", "BOSS!"),
        new CharacterSpec(Max,        2, "max",         BodyArchetype.Terrier,       EarKind.TerrierFold,  TailKind.ShortWag,      FaceKind.MaxTerrier,     AccKind.MaxCollar,        PropKind.TennisBall,
            0xfcf9f4, 0xb85c22, 0x944a18, 0x6b5c52, 0x584a42, 0x140d09, 0xd2cbc2, 0xffffff, 0x1b80e6, 0xf4c034, "voice-dog", "WOOF!"),
        new CharacterSpec(Duke,       2, "duke",        BodyArchetype.ShaggyGiant,   EarKind.ShaggyDrop,   TailKind.ShaggyBush,    FaceKind.DukeShaggy,     AccKind.DukeShaggyCollar, PropKind.Bone,
            0x7a4624, 0x4e2a12, 0x82461c, 0x3b1f0d, 0x321a0b, 0x120a05, 0x48240f, 0xa86b3e, 0x242022, 0xf2c238, "voice-bear", "BARK!"),
        new CharacterSpec(Gidget,     2, "gidget",      BodyArchetype.PomFluff,      EarKind.SpitzPoint,   TailKind.PomCurl,       FaceKind.GidgetPom,      AccKind.GidgetBowRuff,    PropKind.PinkPillow,
            0xffffff, 0xf8b0c4, 0x1ab0f6, 0x8a95ad, 0x8792aa, 0x0d1320, 0xd6dfee, 0xffffff, 0xf272a6, 0xd84b84, "voice-fox", "MAX~!"),
        new CharacterSpec(Chloe,      2, "chloe",       BodyArchetype.FatCat,        EarKind.CatPointed,   TailKind.FatCatStriped, FaceKind.ChloeFatCat,    AccKind.None,             PropKind.RoastChicken,
            0x7a879c, 0x657288, 0x62b862, 0x4e596c, 0x444e60, 0x101812, 0x566276, 0x9eaac0, 0xdba0ac, 0x657288, "meow", "MEH."),
        new CharacterSpec(Mel,        2, "mel",         BodyArchetype.PugCompact,    EarKind.PugButton,    TailKind.PugCurl,       FaceKind.MelPug,         AccKind.MelCollar,        PropKind.Acorn,
            0xe6cda6, 0x453530, 0x8c4a18, 0x755e44, 0x4c3c2c, 0x140d0a, 0xbda076, 0xfbf2e0, 0x8f5630, 0xe4e8ee, "voice-dog", "SQUIRREL!"),
        new CharacterSpec(Buddy,      2, "buddy",       BodyArchetype.DachshundLong, EarKind.HoundLong,    TailKind.ShortWag,      FaceKind.BuddyDachshund, AccKind.BuddyCollar,      PropKind.MixerWhisk,
            0x1e1c22, 0xd6843c, 0x78441e, 0x4c485a, 0xf2efe9, 0x0f0b08, 0x0e0d12, 0x524e62, 0x2b78d6, 0xe8edf2, "voice-dog", "AAAH~"),
        new CharacterSpec(Norman,     2, "norman",      BodyArchetype.GuineaPig,     EarKind.GuineaPetal,  TailKind.None,          FaceKind.NormanGuinea,   AccKind.None,             PropKind.SunflowerSeed,
            0xfffdf9, 0xe67e28, 0x6b3a16, 0x624f44, 0x483931, 0x160f0b, 0xd8cfc6, 0xffffff, 0x29201e, 0xf6a9b6, "chirp", "LOST?!"),

        // --- Group 3: 6 Superheroes converted from cat-cursor Mac-only update (24..29) ---
        new CharacterSpec(Voltpaw,    3, "voltpaw",     BodyArchetype.Cat,   EarKind.CatPointed, TailKind.CatLong,   FaceKind.Feline, AccKind.HeroCape, PropKind.LightningBolt,
            0xffd9a0, 0x4b2a9b, 0xffffff, 0x3a2078, 0xfafaf7, 0x1b1036, 0x2e1966, 0xffecc8, 0xffc21f, 0x27c4f5, "meow", "ZAP!",
            CostumeKind.HeroHood, PowerKind.Lightning, 0x27c4f5),
        new CharacterSpec(Emberfox,   3, "emberfox",    BodyArchetype.Fox,   EarKind.FoxTall,    TailKind.FoxFluffy, FaceKind.Feline, AccKind.HeroCape, PropKind.FlameOrb,
            0xe2642b, 0x2c2a33, 0xffffff, 0x1f1d26, 0xfafaf7, 0x1a0e0a, 0x1d1b22, 0xff9154, 0xe8352b, 0xff7a1a, "voice-fox", "FWOOSH!",
            CostumeKind.HeroSuitMask, PowerKind.Fire, 0xff7a1a),
        new CharacterSpec(Frostbun,   3, "frostbun",    BodyArchetype.Bunny, EarKind.BunnyTall,  TailKind.PomPom,    FaceKind.Feline, AccKind.HeroCape, PropKind.IceCrystal,
            0xffffff, 0x3d8fd1, 0xffffff, 0x29689e, 0x537ba3, 0x123a5e, 0xc9e0f2, 0xffffff, 0x7fd8fa, 0x5bc4f0, "voice-bunny", "BRRR!",
            CostumeKind.HeroSuitMask, PowerKind.Ice, 0x5bc4f0),
        new CharacterSpec(Bouldor,    3, "bouldor",     BodyArchetype.Bear,  EarKind.RoundSmall, TailKind.PomPom,    FaceKind.Feline, AccKind.HeroCape, PropKind.EarthHammer,
            0xa8704a, 0x1f8a63, 0xffffff, 0x166347, 0xfafaf7, 0x160c07, 0x166347, 0xd9a882, 0xe8702a, 0xe0a03a, "voice-bear", "BOOM!",
            CostumeKind.HeroSuitMask, PowerKind.Quake, 0xe0a03a),
        new CharacterSpec(Duskclaw,   3, "duskclaw",    BodyArchetype.Cat,   EarKind.CatPointed, TailKind.CatLong,   FaceKind.Feline, AccKind.HeroCape, PropKind.ShadowMask,
            0x8d8797, 0x1e1b2b, 0x7cf0b4, 0x352e4d, 0xfafaf7, 0x10131a, 0x12101c, 0xb4aec2, 0x5038b0, 0x7a4fe0, "meow", "POOF!",
            CostumeKind.HeroHood, PowerKind.Shadow, 0x7a4fe0),
        new CharacterSpec(Novahound,  3, "novahound",   BodyArchetype.Dog,   EarKind.DogFloppy,  TailKind.ShortWag,  FaceKind.Feline, AccKind.HeroCape, PropKind.StarWand,
            0xfff4e2, 0x0f8b8d, 0xffffff, 0x0b6366, 0x4b6b70, 0x1b110b, 0x0b6366, 0xfffaf0, 0xf0569a, 0xffc933, "voice-dog", "TA-DA!",
            CostumeKind.HeroSuitMask, PowerKind.Stars, 0xffc933),

        // --- Group 4: 6 Wild 3D Animals (30..35) ---
        new CharacterSpec(RedFox,     4, "red-fox",     BodyArchetype.Fox,      EarKind.FoxTall,       TailKind.FoxFluffy,   FaceKind.Feline,   AccKind.None,     PropKind.Berry,
            0xe36426, 0x281c1a, 0xf5b836, 0x6b2c12, 0xf6f6f3, 0x1b1210, 0xa63c12, 0xff9a5c, 0xfff7ec, 0x281c1a, "voice-fox", "YIP!"),
        new CharacterSpec(RedPanda,   4, "red-panda",   BodyArchetype.RedPanda, EarKind.RedPandaRound, TailKind.RingedPlume, FaceKind.RedPanda, AccKind.None,     PropKind.Bamboo,
            0xc44921, 0x2e1a14, 0x6b3a1e, 0x5e2310, 0xf6f6f3, 0x1a0e0a, 0x8c2e11, 0xef7b4a, 0xfff8ee, 0x9c3214, "chirp", "YUFF!"),
        new CharacterSpec(CoralCrab,  4, "coral-crab",  BodyArchetype.Crab,     EarKind.CrabEyeStalk,  TailKind.None,        FaceKind.Crab,     AccKind.None,     PropKind.Seashell,
            0xe84b3c, 0xfff0d4, 0x1c2536, 0x8f2219, 0xf6f6f3, 0x141820, 0xb0281d, 0xff8a75, 0xf55d47, 0xffc49c, "tap", "SNIP!"),
        new CharacterSpec(GoldenDog,  4, "golden-dog",  BodyArchetype.Dog,      EarKind.DogFloppy,     TailKind.ShaggyBush,  FaceKind.Feline,   AccKind.None,     PropKind.Frisbee,
            0xe8b258, 0xd49134, 0x59341a, 0x7c4f1d, 0x8c6334, 0x1b1008, 0xb57b28, 0xffe2a8, 0xfce8be, 0xd99b3c, "voice-dog", "WOOF!"),
        new CharacterSpec(Capybara,   4, "capybara",    BodyArchetype.Capybara, EarKind.RoundSmall,    TailKind.None,        FaceKind.Capybara, AccKind.CapyYuzu, PropKind.Yuzu,
            0x9c6b43, 0x634024, 0x362216, 0x4d311c, 0xf6f6f3, 0x1c110a, 0x6e4728, 0xc9976b, 0xf7b924, 0x43a847, "voice-bear", "ZEN~"),
        new CharacterSpec(Penguin,    4, "penguin",     BodyArchetype.Penguin,  EarKind.None,          TailKind.ShortWag,    FaceKind.Penguin,  AccKind.None,     PropKind.IceFish,
            0x222a3a, 0xfdfeff, 0x3a6ea5, 0x111620, 0xf6f6f3, 0x0c0f16, 0x111621, 0x4d5c78, 0xf58b29, 0xf7b731, "chirp", "NOOT!"),

        // --- Group 3 (Expanded): 6 Brand-New Elemental Superheroes (36..41) ---
        new CharacterSpec(Tideguin,   3, "tideguin",    BodyArchetype.Penguin,  EarKind.None,          TailKind.ShortWag,    FaceKind.Penguin,  AccKind.HeroHydroPack,    PropKind.HydroTrident,
            0x163868, 0x1158b8, 0x00f0ff, 0x0c2a5c, 0xfafafa, 0x091a36, 0x0b234a, 0x4688e0, 0x00d8f0, 0xff9e2c, "chirp", "SPLASH!",
            CostumeKind.HeroVisor, PowerKind.Water, 0x1ca8ff),
        new CharacterSpec(Bloompan,   3, "bloompan",    BodyArchetype.RedPanda, EarKind.RedPandaRound, TailKind.RingedPlume, FaceKind.RedPanda, AccKind.HeroTwinScarf,    PropKind.BlossomFan,
            0xd95c2b, 0x1d9958, 0x7cf56a, 0x14663b, 0xfafaf7, 0x152b1e, 0x136e3e, 0xf49664, 0xff6ba8, 0x8af058, "chirp", "BLOOM!",
            CostumeKind.HeroSuitMask, PowerKind.Nature, 0xff6ba8),
        new CharacterSpec(Galewolf,   3, "galewolf",    BodyArchetype.Fox,      EarKind.FoxTall,       TailKind.ShaggyBush,  FaceKind.Feline,   AccKind.HeroAeroWings,    PropKind.WindShuriken,
            0xe8f0f8, 0x165260, 0x34f5b8, 0x0f3a45, 0x466d78, 0x0b242b, 0x0e3b46, 0xffffff, 0x1ee09e, 0xb2ffee, "voice-dog", "WHOOSH!",
            CostumeKind.HeroVisor, PowerKind.Wind, 0x1ee09e),
        new CharacterSpec(Solalion,   3, "solalion",    BodyArchetype.Cat,      EarKind.LionCurled,    TailKind.CatLong,     FaceKind.Feline,   AccKind.HeroSolarMane,    PropKind.SolarShield,
            0xffe094, 0xc4253b, 0xfff4a8, 0x7d1625, 0xfafaf7, 0x2e0b12, 0x8a1829, 0xfff2c6, 0xffb300, 0xfff18a, "voice-bear", "ROAR!",
            CostumeKind.HeroSuitMask, PowerKind.Solar, 0xffae00),
        new CharacterSpec(Pulsechip,  3, "pulsechip",   BodyArchetype.Cat,      EarKind.SquirrelCupped,TailKind.SquirrelCloud,FaceKind.Feline,  AccKind.HeroCyberHeadset, PropKind.SonicMic,
            0xffe4c8, 0x241e4e, 0x00f5ff, 0x181338, 0xfafaf7, 0x100b26, 0x161136, 0xfff2e2, 0xff2e93, 0x00f0ff, "chirp", "BEAT!",
            CostumeKind.HeroVisor, PowerKind.Sonic, 0xff2e93),
        new CharacterSpec(Prismbara,  3, "prismbara",   BodyArchetype.Capybara, EarKind.RoundSmall,    TailKind.None,        FaceKind.Capybara, AccKind.HeroPrismCrown,   PropKind.PrismGem,
            0xa67852, 0x5e2e9e, 0x5ee8ff, 0x3e1d6b, 0xfafaf7, 0x1e1033, 0x421f73, 0xd4a882, 0xc95cff, 0x5ce8ff, "voice-bear", "PRISM!",
            CostumeKind.HeroSuitMask, PowerKind.Crystal, 0xc95cff)
    };

    public static CharacterSpec Get(int id)
    {
        return All[id >= 0 && id < All.Length ? id : 0];
    }

    // How large a pet is drawn in a portrait, and how far down it stands, so that tall ears and hats stay inside.
    public static void GetPortraitFraming(int id, out float scale, out float foot)
    {
        CharacterSpec s = Get(id);
        if (s.Ears == EarKind.SnowballEars || s.Ears == EarKind.UsagiBunny || s.Ears == EarKind.BunnyTall) { scale = .78f; foot = .99f; }
        else if (id == Galewolf) { scale = .80f; foot = .98f; }
        else if (id == Prismbara) { scale = .94f; foot = .97f; }
        else if (id == Solalion) { scale = .86f; foot = .97f; }
        else if (id == Pulsechip) { scale = .88f; foot = .97f; }
        else if (id == Tideguin || id == Bloompan) { scale = .93f; foot = .97f; }
        else if (s.Accessory == AccKind.SantaHat || s.Ears == EarKind.FoxTall) { scale = .86f; foot = .98f; }
        else if (s.Body == BodyArchetype.GuineaPig || s.Body == BodyArchetype.DachshundLong) { scale = 1.18f; foot = .90f; }
        else if (s.Body == BodyArchetype.Capybara) { scale = .88f; foot = .98f; }
        else if (s.Body == BodyArchetype.Crab) { scale = 1.06f; foot = .88f; }
        else { scale = 1; foot = .96f; }
    }

    public static int GroupOf(int id)
    {
        return Get(id).Group;
    }

    public static bool IsHero(int id)
    {
        return GroupOf(id) == 3;
    }

    public static PowerKind EffectivePower(int coatId, int powerOverride)
    {
        // powerOverride: 0 = Character Default (Auto), 1 = Off (None), 2..13 = Lightning..Crystal
        if (powerOverride == 1) return PowerKind.None;
        if (powerOverride >= 2 && powerOverride <= 13) return (PowerKind)(powerOverride - 1);
        return Get(coatId).DefaultPower;
    }

    static int MixRgb(int a, int b, double t)
    {
        if (t <= 0.0) return a & 0x00FFFFFF;
        if (t >= 1.0) return b & 0x00FFFFFF;
        int ar = (a >> 16) & 255, ag = (a >> 8) & 255, ab = a & 255;
        int br = (b >> 16) & 255, bg = (b >> 8) & 255, bb = b & 255;
        int r = (int)Math.Round(ar + (br - ar) * t);
        int g = (int)Math.Round(ag + (bg - ag) * t);
        int bl = (int)Math.Round(ab + (bb - ab) * t);
        return ((r & 255) << 16) | ((g & 255) << 8) | (bl & 255);
    }

    public static int EffectiveBadgeTintRgb(int charId, PetLookOptions look)
    {
        CharacterSpec spec = Get(charId);
        int baseRgb;
        if (look.HasCustomFur)
        {
            baseRgb = look.CustomFurRgb;
        }
        else if (spec.Costume != CostumeKind.None)
        {
            baseRgb = look.HasCustomMark ? look.CustomMarkRgb : spec.Mark;
            if (!look.HasCustomMark && look.CoatVariant == 1)
                baseRgb = MixRgb(baseRgb, 0xD8E4FF, 0.34);
            else if (!look.HasCustomMark && look.CoatVariant == 2)
                baseRgb = MixRgb(baseRgb, 0x241B26, 0.32);
        }
        else
        {
            baseRgb = spec.Fur;
            if (look.CoatVariant == 1)
            {
                switch (spec.Id)
                {
                    case PawSiamese: baseRgb = 0xD8DCE4; break;
                    case PawWhite:   baseRgb = 0xF5E6CC; break;
                    case PawBlack:
                    case SantaPaws:  baseRgb = 0x2A2738; break;
                    case RedFox:     baseRgb = 0xE6EFF7; break;
                    case RedPanda:   baseRgb = 0xF2D4BA; break;
                    default:         baseRgb = MixRgb(baseRgb, 0xEAE4FA, 0.32); break;
                }
            }
            else if (look.CoatVariant == 2)
            {
                switch (spec.Id)
                {
                    case PawSiamese: baseRgb = 0xE2D4EC; break;
                    case PawWhite:   baseRgb = 0xF4CCA8; break;
                    case PawBlack:
                    case SantaPaws:  baseRgb = 0x3A2E44; break;
                    case RedFox:     baseRgb = 0x7A4636; break;
                    case RedPanda:   baseRgb = 0xB84624; break;
                    default:         baseRgb = MixRgb(baseRgb, 0xE8B454, 0.30); break;
                }
            }
        }
        if (look.HasCustomMark && spec.Costume == CostumeKind.None)
            baseRgb = MixRgb(baseRgb, look.CustomMarkRgb, 0.28);
        return baseRgb & 0x00FFFFFF;
    }
}
