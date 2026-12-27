using System;

internal enum BodyArchetype
{
    Cat, Chibi, Snowball, Bunny, Dog, Bear, Fox,
    Terrier, ShaggyGiant, PomFluff, FatCat, PugCompact, DachshundLong, GuineaPig
}

internal enum EarKind
{
    CatPointed, HachiwareCat, ChiikawaRound, UsagiBunny, SnowballEars,
    BunnyTall, RoundSmall, SquirrelCupped, OtterRound, KurimanjuNub,
    LionCurled, CrabHeadbandClaw, DogFloppy, FoxTall,
    TerrierFold, ShaggyDrop, SpitzPoint, PugButton, HoundLong, GuineaPetal
}

internal enum TailKind
{
    None, CatLong, FatCatStriped, HachiwareTail, ChibiPom, PomPom,
    SquirrelCloud, OtterTail, ShisaCoil, ShortWag, FoxFluffy, ShaggyBush, PomCurl, PugCurl
}

internal enum FaceKind
{
    Feline, Chiikawa, Snowball,
    MaxTerrier, DukeShaggy, GidgetPom, ChloeFatCat, MelPug, BuddyDachshund, NormanGuinea
}

internal enum AccKind
{
    None, SantaHat, HeroCape,
    MomongaCheeks, RakkoCapeSword, ShisaMane, FuruhonyaBand,
    SnowballFluff, MaxCollar, DukeShaggyCollar, GidgetBowRuff, MelCollar, BuddyCollar
}

internal enum CostumeKind
{
    None,
    HeroSuitMask,
    HeroHood
}

internal enum PowerKind
{
    None = 0,
    Lightning = 1,
    Fire = 2,
    Ice = 3,
    Quake = 4,
    Shadow = 5,
    Stars = 6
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
    StarWand
}

internal sealed class CharacterSpec
{
    public readonly int Id;
    public readonly int Group; // 0 = Cats (8), 1 = Chiikawa (8), 2 = Secret Life of Pets (8), 3 = Superheroes (6)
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

    public const int Count = 30;
    public const int GroupTotal = 4;

    public static readonly int[] GroupStart = { 0, 8, 16, 24 };
    public static readonly int[] GroupCount = { 8, 8, 8, 6 };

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
            0xfffdfa, 0x3e2d28, 0x2a1d1a, 0x59453f, 0x43322d, 0x241917, 0xeae1dc, 0xffffff, 0xffa6b8, 0, "chirp", "WAH~!"),
        new CharacterSpec(Hachiware,  1, "hachiware",   BodyArchetype.Chibi, EarKind.HachiwareCat,    TailKind.HachiwareTail, FaceKind.Chiikawa, AccKind.None,           PropKind.SasumataBlue,
            0xfffdfa, 0x72a6d8, 0x263242, 0x4a5b73, 0x3d4b5e, 0x202834, 0xdfe7f2, 0xffffff, 0x72a6d8, 0xffffff, "meow", "NYA~!"),
        new CharacterSpec(Usagi,      1, "usagi",       BodyArchetype.Chibi, EarKind.UsagiBunny,      TailKind.PomPom,        FaceKind.Chiikawa, AccKind.None,           PropKind.UsagiStaff,
            0xfff1b8, 0xfffdf5, 0x332417, 0x634d35, 0x4e3b28, 0x261b11, 0xe8d48e, 0xfffceb, 0xffa8be, 0, "voice-bunny", "YAHA!!"),
        new CharacterSpec(Momonga,    1, "momonga",     BodyArchetype.Chibi, EarKind.SquirrelCupped,  TailKind.SquirrelCloud, FaceKind.Chiikawa, AccKind.MomongaCheeks,  PropKind.Peach,
            0xfffefd, 0x94d2f6, 0x263142, 0x4a5a70, 0x3b4a5e, 0x1e2634, 0xdfeaf5, 0xffffff, 0xbbe4fa, 0x94d2f6, "chirp", "LOOK!"),
        new CharacterSpec(Rakko,      1, "rakko",       BodyArchetype.Chibi, EarKind.OtterRound,      TailKind.OtterTail,     FaceKind.Chiikawa, AccKind.RakkoCapeSword, PropKind.Sword,
            0xf3e2be, 0x382922, 0x2d201a, 0x574336, 0x453429, 0x231914, 0xdbc69c, 0xfffdf8, 0xffffff, 0x8b5e3c, "voice-dog", "ONWARD!"),
        new CharacterSpec(Kurimanju,  1, "kurimanju",   BodyArchetype.Chibi, EarKind.KurimanjuNub,    TailKind.ChibiPom,      FaceKind.Chiikawa, AccKind.None,           PropKind.DrinkCan,
            0xfceac2, 0x8c5230, 0x332218, 0x5e422f, 0x4f3727, 0x261a12, 0xe2c896, 0xfff8e8, 0x8c5230, 0, "voice-bear", "HAAA~!"),
        new CharacterSpec(Shisa,      1, "shisa",       BodyArchetype.Chibi, EarKind.LionCurled,      TailKind.ShisaCoil,     FaceKind.Chiikawa, AccKind.ShisaMane,      PropKind.RamenBowl,
            0xfbf0d1, 0xdf8548, 0x362217, 0x633f2a, 0x523423, 0x281911, 0xe4d1a4, 0xfffbf0, 0xdf8548, 0xc46b33, "voice-dog", "RAMEN!"),
        new CharacterSpec(Furuhonya,  1, "furuhonya",   BodyArchetype.Chibi, EarKind.CrabHeadbandClaw,TailKind.None,          FaceKind.Chiikawa, AccKind.FuruhonyaBand,  PropKind.Book,
            0xfde6ee, 0xe87fa2, 0x3d242e, 0x694252, 0x573644, 0x2b1921, 0xe8c5d2, 0xfff5f9, 0xe87fa2, 0xd4668b, "chirp", "READ~"),

        // --- Group 2: 8 The Secret Life of Pets ("Dang Cap Thu Cung") 3D Characters (16..23) ---
        new CharacterSpec(Snowball,   2, "snowball",    BodyArchetype.Snowball,      EarKind.SnowballEars, TailKind.PomPom,        FaceKind.Snowball,       AccKind.SnowballFluff,    PropKind.Carrot,
            0xfffefd, 0xf7a4b8, 0x3aa0f7, 0x6b7a90, 0x5e6c82, 0x0b1320, 0xd2dfed, 0xffffff, 0xffa6b8, 0x16529a, "voice-bunny", "BOSS!"),
        new CharacterSpec(Max,        2, "max",         BodyArchetype.Terrier,       EarKind.TerrierFold,  TailKind.ShortWag,      FaceKind.MaxTerrier,     AccKind.MaxCollar,        PropKind.TennisBall,
            0xfcfbf7, 0x9e5b2e, 0x6e3f1d, 0x63554b, 0x4a3f37, 0x17100b, 0xddd7ce, 0xffffff, 0x1e78d6, 0xf6c438, "voice-dog", "WOOF!"),
        new CharacterSpec(Duke,       2, "duke",        BodyArchetype.ShaggyGiant,   EarKind.ShaggyDrop,   TailKind.ShaggyBush,    FaceKind.DukeShaggy,     AccKind.DukeShaggyCollar, PropKind.Bone,
            0x8b542f, 0x5e351b, 0x63391c, 0x4a2a15, 0x3b2212, 0x140c07, 0x63391d, 0xb3764c, 0x24262b, 0xf2c038, "voice-bear", "BARK!"),
        new CharacterSpec(Gidget,     2, "gidget",      BodyArchetype.PomFluff,      EarKind.SpitzPoint,   TailKind.PomCurl,       FaceKind.GidgetPom,      AccKind.GidgetBowRuff,    PropKind.PinkPillow,
            0xfffdfc, 0xf4b6c8, 0x2aa8f8, 0x787385, 0x676275, 0x121824, 0xdce0ee, 0xffffff, 0xf25c9c, 0xd63b7e, "voice-fox", "MAX~!"),
        new CharacterSpec(Chloe,      2, "chloe",       BodyArchetype.FatCat,        EarKind.CatPointed,   TailKind.FatCatStriped, FaceKind.ChloeFatCat,    AccKind.None,             PropKind.RoastChicken,
            0x7f8fa3, 0x536173, 0x5ec96e, 0x495566, 0x3d4756, 0x111a14, 0x5e6d80, 0xebf0f5, 0xf095a4, 0x647285, "meow", "MEH."),
        new CharacterSpec(Mel,        2, "mel",         BodyArchetype.PugCompact,    EarKind.PugButton,    TailKind.PugCurl,       FaceKind.MelPug,         AccKind.MelCollar,        PropKind.Acorn,
            0xe6c693, 0x2d231e, 0x59361e, 0x6e563b, 0x4a3928, 0x140d09, 0xbe9c6b, 0xfaf0dc, 0x6e4427, 0xf0c038, "voice-dog", "SQUIRREL!"),
        new CharacterSpec(Buddy,      2, "buddy",       BodyArchetype.DachshundLong, EarKind.HoundLong,    TailKind.ShortWag,      FaceKind.BuddyDachshund, AccKind.BuddyCollar,      PropKind.MixerWhisk,
            0x1f1e26, 0xd18038, 0x5e361a, 0x3b353d, 0xeeebe6, 0x100b08, 0x100f14, 0x464454, 0x2276cc, 0xe2e8f0, "voice-dog", "AAAH~"),
        new CharacterSpec(Norman,     2, "norman",      BodyArchetype.GuineaPig,     EarKind.GuineaPetal,  TailKind.None,          FaceKind.NormanGuinea,   AccKind.None,             PropKind.SunflowerSeed,
            0xfffdf8, 0xe6782b, 0x422616, 0x665246, 0x4a3b32, 0x140d0a, 0xddd4ca, 0xffffff, 0x241f24, 0xf29cae, "chirp", "LOST?!"),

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
            CostumeKind.HeroSuitMask, PowerKind.Stars, 0xffc933)
    };

    public static CharacterSpec Get(int id)
    {
        return All[id >= 0 && id < All.Length ? id : 0];
    }

    public static int GroupOf(int id)
    {
        return Get(id).Group;
    }

    public static PowerKind EffectivePower(int coatId, int powerOverride)
    {
        // powerOverride: 0 = Character Default (Auto), 1 = Off (None), 2..7 = Lightning..Stars
        if (powerOverride == 1) return PowerKind.None;
        if (powerOverride >= 2 && powerOverride <= 7) return (PowerKind)(powerOverride - 1);
        return Get(coatId).DefaultPower;
    }
}
