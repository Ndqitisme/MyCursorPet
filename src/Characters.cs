using System;

internal enum BodyArchetype { Cat, Chibi, Snowball, Bunny, Dog, Bear, Fox }
internal enum EarKind
{
    CatPointed, HachiwareCat, ChiikawaRound, UsagiBunny, SnowballEars,
    BunnyTall, BunnyCurve, RoundSmall, SquirrelTall, SideTiny,
    LionCurled, CrabClaw, DogFloppy, FoxTall
}
internal enum TailKind { CatLong, HachiwareTail, TinyPom, PomPom, SquirrelHuge, FoxFluffy, ShisaCoil, ShortWag }
internal enum FaceKind { Feline, Chiikawa, Snowball }
internal enum AccKind
{
    None, SantaHat, TuxedoBow, MomongaCheeks, RakkoCapeSword, ShisaMane,
    SnowballCheeks, ComScarf, DauCollar, KhoaiBow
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
    Bone,
    Honey,
    MapleLeaf
}

internal sealed class CharacterSpec
{
    public readonly int Id;
    public readonly int Group; // 0 = Cats (8), 1 = Chiikawa (8), 2 = Friends (8)
    public readonly string Key;
    public readonly BodyArchetype Body;
    public readonly EarKind Ears;
    public readonly TailKind Tail;
    public readonly FaceKind Face;
    public readonly AccKind Accessory;
    public readonly PropKind SignatureProp;
    public readonly int Fur, Mark, Iris, Seam, Border, Pupil, ShadeLo, ShadeHi, AccColor, AccColor2;
    public readonly string VoiceCue;
    public readonly string CallWord;

    public CharacterSpec(
        int id, int group, string key,
        BodyArchetype body, EarKind ears, TailKind tail, FaceKind face, AccKind acc, PropKind prop,
        int fur, int mark, int iris, int seam, int border, int pupil,
        int shadeLo, int shadeHi, int accColor, int accColor2,
        string voiceCue, string callWord)
    {
        Id = id; Group = group; Key = key;
        Body = body; Ears = ears; Tail = tail; Face = face; Accessory = acc; SignatureProp = prop;
        Fur = fur; Mark = mark; Iris = iris; Seam = seam; Border = border; Pupil = pupil;
        ShadeLo = shadeLo; ShadeHi = shadeHi; AccColor = accColor; AccColor2 = accColor2;
        VoiceCue = voiceCue; CallWord = callWord;
    }
}

internal static class Characters
{
    // Group 0: 7 Original PawCursor 3D Cats + Santa Paws from cat-cursor (0..7)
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

    // Group 2: 7 Original MyCursorPet 3D Pets + Tuxedo Cat from cat-cursor (16..23)
    public const int Snowball   = 16;
    public const int MochiCat   = 17;
    public const int Muc        = 18;
    public const int Com        = 19;
    public const int Dau        = 20;
    public const int Khoai      = 21;
    public const int Que        = 22;
    public const int TuxedoCat  = 23;

    public const int Count = 24;

    public static readonly int[] GroupStart = { 0, 8, 16 };
    public static readonly int[] GroupCount = { 8, 8, 8 };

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
        new CharacterSpec(Chiikawa,   1, "chiikawa",    BodyArchetype.Chibi, EarKind.ChiikawaRound, TailKind.TinyPom,       FaceKind.Chiikawa, AccKind.None,           PropKind.SasumataPink,
            0xfffdfa, 0x3e2d28, 0x2e211e, 0x4b3833, 0x43322d, 0x241917, 0xe8e0da, 0xffffff, 0xffa6b8, 0, "chirp", "WAH~!"),
        new CharacterSpec(Hachiware,  1, "hachiware",   BodyArchetype.Chibi, EarKind.HachiwareCat,  TailKind.HachiwareTail, FaceKind.Chiikawa, AccKind.None,           PropKind.SasumataBlue,
            0xfffdfa, 0x7ca8d6, 0x2f3b4d, 0x445368, 0x3f4e63, 0x212a38, 0xdde5f0, 0xffffff, 0x7ca8d6, 0, "meow", "NYA~!"),
        new CharacterSpec(Usagi,      1, "usagi",       BodyArchetype.Chibi, EarKind.UsagiBunny,    TailKind.PomPom,        FaceKind.Chiikawa, AccKind.None,           PropKind.UsagiStaff,
            0xfff3c2, 0x443322, 0x3a2a1b, 0x5d4832, 0x56422d, 0x291e14, 0xe6d496, 0xfffce8, 0xffaac0, 0, "voice-bunny", "YAHA!!"),
        new CharacterSpec(Momonga,    1, "momonga",     BodyArchetype.Chibi, EarKind.SquirrelTall,  TailKind.SquirrelHuge,  FaceKind.Chiikawa, AccKind.MomongaCheeks,  PropKind.Peach,
            0xfffefd, 0x9cd8f7, 0x2d384a, 0x425166, 0x3e4d63, 0x1f2836, 0xdde8f2, 0xffffff, 0x9cd8f7, 0, "chirp", "LOOK!"),
        new CharacterSpec(Rakko,      1, "rakko",       BodyArchetype.Chibi, EarKind.SideTiny,      TailKind.ShortWag,      FaceKind.Chiikawa, AccKind.RakkoCapeSword, PropKind.Sword,
            0xfaf0d2, 0x382920, 0x382920, 0x4e3c30, 0x47362b, 0x241a14, 0xe0d1a8, 0xfffaf0, 0xffffff, 0xb8c5d6, "voice-dog", "ONWARD!"),
        new CharacterSpec(Kurimanju,  1, "kurimanju",   BodyArchetype.Chibi, EarKind.SideTiny,      TailKind.TinyPom,       FaceKind.Chiikawa, AccKind.None,           PropKind.DrinkCan,
            0xfdecc6, 0x876049, 0x3d2a1e, 0x5c402f, 0x543a2a, 0x281b13, 0xe2ca98, 0xfff8e8, 0x876049, 0, "voice-bear", "HAAA~!"),
        new CharacterSpec(Shisa,      1, "shisa",       BodyArchetype.Chibi, EarKind.LionCurled,    TailKind.ShisaCoil,     FaceKind.Chiikawa, AccKind.ShisaMane,      PropKind.RamenBowl,
            0xfbf2d8, 0xd88c5c, 0x3e281d, 0x5d3d2b, 0x563827, 0x291a12, 0xe2d2ab, 0xfffbf0, 0xd88c5c, 0xc37748, "voice-dog", "RAMEN!"),
        new CharacterSpec(Furuhonya,  1, "furuhonya",   BodyArchetype.Chibi, EarKind.CrabClaw,      TailKind.TinyPom,       FaceKind.Chiikawa, AccKind.None,           PropKind.Book,
            0xfeeaf2, 0xeb92b0, 0x442a35, 0x623f4d, 0x5a3947, 0x2b1a22, 0xe8c8d4, 0xfff6fa, 0xeb92b0, 0, "chirp", "READ~"),

        // --- Group 2: 7 Original MyCursorPet Friends + Tuxedo Cat from cat-cursor (16..23) ---
        new CharacterSpec(Snowball,   2, "snowball",    BodyArchetype.Snowball, EarKind.SnowballEars, TailKind.PomPom,    FaceKind.Snowball, AccKind.SnowballCheeks, PropKind.Carrot,
            0xfffefd, 0xd8e0ec, 0x2478cc, 0x616f85, 0x66748a, 0x0d1522, 0xcfdbe8, 0xffffff, 0xff9eb6, 0xfffefd, "voice-bunny", "BOSS!"),
        new CharacterSpec(MochiCat,   2, "mochi-cat",   BodyArchetype.Cat,      EarKind.CatPointed,   TailKind.CatLong,   FaceKind.Feline,   AccKind.None,           PropKind.Fish,
            0xfff7e8, 0x6e4a35, 0xd98a36, 0x7c573f, 0x7d5840, 0x2c1b12, 0xe4d5bc, 0xfffcf6, 0xee9c46, 0, "meow", "MOCHI~"),
        new CharacterSpec(Muc,        2, "muc",         BodyArchetype.Cat,      EarKind.CatPointed,   TailKind.CatLong,   FaceKind.Feline,   AccKind.None,           PropKind.Fish,
            0x161824, 0x070810, 0x2ed8ab, 0x3b3d52, 0xf6f6f3, 0x0a1312, 0x090a14, 0x383b54, 0xffffff, 0, "meow", "MEO~"),
        new CharacterSpec(Com,        2, "com",         BodyArchetype.Bunny,    EarKind.BunnyCurve,   TailKind.PomPom,    FaceKind.Feline,   AccKind.ComScarf,       PropKind.Carrot,
            0xb37444, 0x87532d, 0x5c371d, 0x663e22, 0xf6f6f3, 0x1c1008, 0x87542e, 0xd9a072, 0x3e7444, 0x2e5b34, "voice-bunny", "SQUEAK!"),
        new CharacterSpec(Dau,        2, "dau",         BodyArchetype.Dog,      EarKind.DogFloppy,    TailKind.ShortWag,  FaceKind.Feline,   AccKind.DauCollar,      PropKind.Bone,
            0xdfd0b4, 0x6f4329, 0x59341d, 0x6e4b35, 0x785a46, 0x1c110a, 0xbfae90, 0xf7efe0, 0x2579ba, 0xf5f4f0, "voice-dog", "WOOF!"),
        new CharacterSpec(Khoai,      2, "khoai",       BodyArchetype.Bear,     EarKind.RoundSmall,   TailKind.PomPom,    FaceKind.Feline,   AccKind.KhoaiBow,       PropKind.Honey,
            0x745d96, 0x564178, 0x453263, 0x463463, 0xf6f6f3, 0x160f24, 0x523f70, 0xa28bc4, 0xf0b936, 0xd89f20, "voice-bear", "ROAR!"),
        new CharacterSpec(Que,        2, "que",         BodyArchetype.Fox,      EarKind.FoxTall,      TailKind.FoxFluffy, FaceKind.Feline,   AccKind.None,           PropKind.MapleLeaf,
            0xa13824, 0x6b2214, 0xf2b92e, 0x662216, 0xf6f6f3, 0x1e100a, 0x752616, 0xd16147, 0xeee7dc, 0, "voice-fox", "YIP!"),
        new CharacterSpec(TuxedoCat,  2, "tuxedo-cat",  BodyArchetype.Cat,      EarKind.CatPointed,   TailKind.CatLong,   FaceKind.Feline,   AccKind.TuxedoBow,      PropKind.Fish,
            0x181920, 0xfbfaf6, 0x8ccb5e, 0x3e4252, 0xf6f6f3, 0x0b0b0b, 0x0c0c12, 0x3c3e4d, 0xd8392f, 0xfbfaf6, "meow", "MEOW!")
    };

    public static CharacterSpec Get(int id)
    {
        return All[id >= 0 && id < All.Length ? id : 0];
    }

    public static int GroupOf(int id)
    {
        return Get(id).Group;
    }
}
