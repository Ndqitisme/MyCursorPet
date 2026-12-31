using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Everything the Swift side calls. Signatures must match PetCore.h.
internal static unsafe class MacPet
{
    static readonly MacStage stage = new MacStage();
    static readonly Studio studio = new Studio();
    static readonly PomodoroManager pomodoro = new PomodoroManager();
    static byte[] reply = GC.AllocateArray<byte>(4096, true);
    static string reminder = "";
    public static delegate* unmanaged<int, int, int, int, int*, int> Grab;

    public static int[] ReadScreen(Rectangle area)
    {
        if (Grab == null || area.Width < 1 || area.Height < 1) return null;
        var pixels = new int[area.Width * area.Height];
        fixed (int* p = pixels) return Grab(area.X, area.Y, area.Width, area.Height, p) != 0 ? pixels : null;
    }

    static nint Utf8(string value)
    {
        value ??= "";
        int need = Encoding.UTF8.GetByteCount(value) + 1;
        if (need > reply.Length) reply = GC.AllocateArray<byte>(need * 2, true);
        reply[Encoding.UTF8.GetBytes(value, reply)] = 0;
        return Marshal.UnsafeAddrOfPinnedArrayElement(reply, 0);
    }
    static string Read(byte* text) { return Marshal.PtrToStringUTF8((nint)text) ?? ""; }

    [UnmanagedCallersOnly(EntryPoint = "pet_start")]
    static void Start(delegate* unmanaged<char*, int, double, double, double*, void> measure, delegate* unmanaged<int, int, int, int, int*, int> grab)
    {
        Graphics.Measure = measure;
        Grab = grab;
        pomodoro.OnPetReminder = (action, message) => reminder = action + "\n" + message;
    }

    // Eight numbers per display: its frame and the part of it that is free of the menu bar and the Dock.
    [UnmanagedCallersOnly(EntryPoint = "pet_screens")]
    static void Screens(int* r, int count)
    {
        var all = new Screen[count];
        for (int i = 0; i < count; i++, r += 8)
            all[i] = new Screen { Bounds = new Rectangle(r[0], r[1], r[2], r[3]), WorkingArea = new Rectangle(r[4], r[5], r[6], r[7]) };
        Screen.AllScreens = all;
        stage.Forget();
    }

    [UnmanagedCallersOnly(EntryPoint = "pet_text_cursor")]
    static void TextCursor(int x, int y, int w, int h) { DesktopSense.TextCursor = new Rectangle(x, y, w, h); }

    [UnmanagedCallersOnly(EntryPoint = "pet_step")]
    static int Step(PetOptions* options, PetInput* input) { return stage.Step(ref *options, ref *input); }

    [UnmanagedCallersOnly(EntryPoint = "pet_layers")]
    static nint Layers(int* count) { return stage.Layers(out *count); }

    [UnmanagedCallersOnly(EntryPoint = "pet_cues")]
    static nint Cues() { return Utf8(stage.Cues); }

    [UnmanagedCallersOnly(EntryPoint = "pet_state")]
    static nint State() { return Utf8(stage.State); }

    [UnmanagedCallersOnly(EntryPoint = "pet_forget")]
    static void Forget() { stage.Forget(); }

    [UnmanagedCallersOnly(EntryPoint = "pet_demo")]
    static void Demo(byte* action) { stage.Demo(Read(action)); }

    [UnmanagedCallersOnly(EntryPoint = "pet_say")]
    static void Say(byte* text, double until) { stage.Say(Read(text), until); }

    [UnmanagedCallersOnly(EntryPoint = "pet_celebrate")]
    static void Celebrate(double until) { stage.Celebrate(until); }

    [UnmanagedCallersOnly(EntryPoint = "pet_perches")]
    static void Perches(int* r, int count)
    {
        var all = new Rectangle[count];
        for (int i = 0; i < count; i++, r += 4) all[i] = new Rectangle(r[0], r[1], r[2], r[3]);
        stage.Perch(all);
    }

    [UnmanagedCallersOnly(EntryPoint = "pet_ball_toggle")]
    static void BallToggle(int x, int y, double dpi, int theme) { stage.ToggleBall(x, y, dpi, theme); }
    [UnmanagedCallersOnly(EntryPoint = "pet_ball_touch")]
    static void BallTouch(int grab) { stage.TouchBall(grab != 0); }
    [UnmanagedCallersOnly(EntryPoint = "pet_ball_out")]
    static int BallOut() { return stage.BallOut ? 1 : 0; }

    static GCHandle clip;
    [UnmanagedCallersOnly(EntryPoint = "pet_clip")]
    static nint Clip(byte* name, int* rate, int* channels, int* length)
    {
        short[] samples = stage.Clip(Read(name), out *rate, out *channels);
        *length = samples == null ? 0 : samples.Length;
        if (samples == null) return 0;
        if (clip.IsAllocated) clip.Free();
        clip = GCHandle.Alloc(samples, GCHandleType.Pinned);
        return clip.AddrOfPinnedObject();
    }

    // The Studio's live preview: the sparks and the pet, in that order.
    [UnmanagedCallersOnly(EntryPoint = "pet_preview")]
    static nint Preview(PetOptions* options, double time, double dt, double scale, double x, double y, int press, byte* action)
    { return studio.Preview(ref *options, time, dt, (float)scale, x, y, press, Read(action)); }

    [UnmanagedCallersOnly(EntryPoint = "pet_portrait")]
    static nint Portrait(PetOptions* options, int side, double yaw, int card) { return studio.Portrait(ref *options, side, yaw, card != 0); }

    [UnmanagedCallersOnly(EntryPoint = "pet_tint")]
    static int Tint(PetOptions* options) { return Characters.EffectiveBadgeTintRgb(options->Character, options->Look); }

    // Kind 0: a cursor toy. Kind 1: a toy the pet plays with by itself.
    [UnmanagedCallersOnly(EntryPoint = "pet_icon")]
    static nint Icon(int kind, int id, int side, PetOptions* options, int accent, int muted) { return studio.Icon(kind, id, side, ref *options, accent, muted); }

    [UnmanagedCallersOnly(EntryPoint = "pet_count")]
    static int Count() { return Characters.Count; }
    [UnmanagedCallersOnly(EntryPoint = "pet_group")]
    static int Group(int character) { return Characters.Get(character).Group; }

    // A string of the shared translations by the name of its field. An index picks from a list.
    [UnmanagedCallersOnly(EntryPoint = "pet_text")]
    static nint Text(byte* name, int index, int language, int snip)
    {
        string field = Read(name);
        object value = snip != 0
            ? typeof(SnipUiStrings).GetField(field)?.GetValue(SnipUiStrings.ForLang(language))
            : typeof(Locale).GetField(field)?.GetValue(Locale.Get(language));
        return Utf8(value is string[] list ? index >= 0 && index < list.Length ? list[index] : "" : value as string);
    }

    static Bitmap Wrap(nint pixels, int w, int h) { return new Bitmap(w, h, w * 4, System.Drawing.Imaging.PixelFormat.Format32bppArgb, pixels); }

    // Two pictures of the same place while it is being scrolled. Answers how far the page moved, 0 when that is not certain;
    // `fixedRows` gets the rows at the top and at the bottom that stayed where they were.
    [UnmanagedCallersOnly(EntryPoint = "pet_scroll_shift")]
    static int ScrollShift(nint before, nint after, int width, int height, int expected, int* fixedRows)
    {
        Bitmap a = Wrap(before, width, height), b = Wrap(after, width, height);
        ScrollCaptureEngineV2.ScrollShift shift = ScrollCaptureEngineV2.FindScrollShift(a, b, expected);
        // Repeating content can also line up downwards after the user scrolls back up.
        if (shift.Delta > 0 && expected == 0 && ScrollCaptureEngineV2.FindScrollShift(b, a, 0).Score > shift.Score) shift.Delta = 0;
        fixedRows[0] = shift.Header; fixedRows[1] = shift.Footer;
        return shift.Delta;
    }

    [UnmanagedCallersOnly(EntryPoint = "pet_scroll_still")]
    static int ScrollStill(nint before, nint after, int width, int height)
    { return ScrollCaptureEngineV2.FramesIdenticalInContentBand(Wrap(before, width, height), Wrap(after, width, height)) ? 1 : 0; }

    // Everything that is asked for now and then rather than every frame.
    [UnmanagedCallersOnly(EntryPoint = "pet_ask")]
    static nint Ask(byte* question, byte* argument)
    {
        try { return Utf8(Answer(Read(question), Read(argument))); }
        catch (Exception e) { return Utf8("!" + e.Message); }
    }

    static int Int(string s) { return int.Parse(s, CultureInfo.InvariantCulture); }

    static string Answer(string question, string argument)
    {
        switch (question)
        {
            case "shader": return SparkShader.HlslSource;
            case "language": return Locale.NativeNames[Int(argument)];
            case "languages": return string.Join(",", Locale.SearchLanguages(argument));
            case "code": return Locale.Codes[Int(argument)];
            case "key": return Characters.Get(Int(argument)).Key;
            case "group": return string.Join(",", Characters.GroupMembers[Int(argument)]);
            case "prop": return ((int)Characters.Get(Int(argument)).SignatureProp).ToString(CultureInfo.InvariantCulture);
            case "variant": { string[] a = argument.Split(','); return Locale.Get(Int(a[2])).GetCoatVariantLabel(Int(a[0]), Int(a[1])); }
            case "clips": return string.Join(",", Effects.Names) + "," + string.Join(",", Effects.SurfaceClipNames);

            case "focus": pomodoro.ToggleFocus(); return "";
            case "badge": return pomodoro.FormatBadge(Int(argument));
            case "tick": // eye rest, water, language; answers with a reminder that has come due: action, new line, message
            {
                string[] a = argument.Split(',');
                pomodoro.EyeRest20Enabled = a[0] == "1"; pomodoro.HydrationEnabled = a[1] == "1";
                reminder = "";
                pomodoro.Tick(1, Int(a[2]));
                return reminder;
            }

            case "stats": return DailyStats.FormatSummary(Int(argument));
            case "captured": DailyStats.RecordCapture(); return "";
            case "recognized": DailyStats.RecordOcr(); return "";
            case "flush": DailyStats.Flush(); return "";

            case "wise": return Rows(DonateInfo.WiseRows);
            case "swift": return Rows(DonateInfo.SwiftRows);
            case "wise block": return DonateInfo.FormatWiseBlock();
            case "swift block": return DonateInfo.FormatSwiftBlock();
            case "vietqr": return DonateInfo.VietQrPayload;
            case "account": return DonateInfo.AccountNumber;
            case "bank": return "VietinBank · BIN " + DonateInfo.BankBin;

            case "export pack": return Export(argument.Split('\n'));
            case "import pack": return Import(argument.Split('\n'));
            case "test": return Test();
        }
        throw new ArgumentException("Unknown question: " + question);
    }

    static string Rows(DonateInfo.FieldRow[] rows)
    {
        var s = new StringBuilder();
        foreach (DonateInfo.FieldRow r in rows) s.Append(r.Label).Append('\t').Append(r.Value).Append('\n');
        return s.ToString().TrimEnd('\n');
    }

    // Path, name, cursor picture, then "key=value" with the keys below.
    static string Export(string[] a)
    {
        var v = new Dictionary<string, int>();
        for (int i = 3; i < a.Length; i++) { int e = a[i].IndexOf('='); v[a[i].Substring(0, e)] = Int(a[i].Substring(e + 1)); }
        PetPackManager.ExportPack(a[0], new PetPackManifest
        {
            Name = a[1], Coat = v["character"], Size = v["size"], PowerOverride = v["power"], IdleToyMode = v["idleToy"], Theme = v["theme"],
            CursorToy = v["toy"], WearGlasses = v["glasses"] != 0, ShadingMode = v["shading"], OutlineStyle = v["outline"],
            CustomFurRgb = v["fur"], CustomEyeRgb = v["eyes"], CoatVariant = v["variant"], CustomMarkRgb = v["marks"], ReactionMask = v["reactions"],
            MarkerRgb = v["marker"], MarkerSizeStep = v["markerSize"], SafeClickClearance = v["safeClick"] != 0
        }, a[2]);
        return "";
    }

    // Path, language. Answers with the name, the cursor picture and the same keys, or "!" and what is wrong with the file.
    static string Import(string[] a)
    {
        PetPackManifest m;
        string cursor, error;
        if (!PetPackManager.ImportPack(a[0], Int(a[1]), out m, out cursor, out error)) return "!" + error;
        return string.Join("\n", m.Name, cursor ?? "", "character=" + m.Coat, "size=" + m.Size, "power=" + m.PowerOverride, "idleToy=" + m.IdleToyMode,
            "theme=" + m.Theme, "toy=" + m.CursorToy, "glasses=" + (m.WearGlasses ? 1 : 0), "shading=" + m.ShadingMode, "outline=" + m.OutlineStyle,
            "fur=" + m.CustomFurRgb, "eyes=" + m.CustomEyeRgb, "variant=" + m.CoatVariant, "marks=" + m.CustomMarkRgb, "reactions=" + m.ReactionMask,
            "marker=" + m.MarkerRgb, "markerSize=" + m.MarkerSizeStep, "safeClick=" + (m.SafeClickClearance ? 1 : 0));
    }

    // The checks of the shared code that make sense here. Nothing is written to the user's statistics.
    static string Test()
    {
        DailyStats.ReadOnly = true;
        SpaceGuard.RunSelfTest();
        PomodoroManager.RunSelfTest();
        DonateInfo.RunSelfTest();
        using (var e = new Effects(true)) e.RunSurfaceSelfTest();
        string dir = Path.Combine(Path.GetTempPath(), "mycursorpet-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string file = Path.Combine(dir, "test.petpack");
            const string look = "character=7\nsize=3\npower=4\nidleToy=2\ntheme=1\ntoy=9\nglasses=1\nshading=2\noutline=3\nfur=1193046\neyes=-1\nvariant=2\nmarks=255\nreactions=511\nmarker=65280\nmarkerSize=0\nsafeClick=1";
            Export((file + "\nTest\n\n" + look).Split('\n'));
            string back = Import(new[] { file, "1" });
            if (back != "Test\n\n" + look) throw new InvalidDataException("A pack came back different: " + back);
        }
        finally { Directory.Delete(dir, true); }
        return "";
    }
}

// Pictures the Studio and the menu need: the live stage, character portraits and icons.
internal sealed class Studio
{
    readonly Kitten kitten = new Kitten();
    readonly PowerEngine powers = new PowerEngine();
    readonly PetLayer[] result = GC.AllocateArray<PetLayer>(2, true);
    SparkGpu[] sparks = GC.AllocateArray<SparkGpu>(256, true);
    readonly Canvas stage = new Canvas(), portrait = new Canvas();
    bool started;

    // A buffer of pixels with its own model.
    sealed class Canvas
    {
        public int[] Pixels = Array.Empty<int>();
        public readonly Graphics Painter = new Graphics();
        Cat model;
        int density;

        public unsafe void Prepare(int width, int height)
        {
            if (Pixels.Length != width * height) Pixels = GC.AllocateArray<int>(width * height, true);
            else Array.Clear(Pixels);
            Painter.Commands.Clear();
        }
        public Cat Model(float unit)
        {
            int want = unit > 1.85f ? 3 : 2;
            if (want != density) { model = new Cat(want); density = want; }
            return model;
        }
        public PetLayer Layer(int width, int height)
        {
            return new PetLayer
            {
                Width = width, Height = height, Opacity = 1, Changed = 1, Pixels = Pixels.Length == 0 ? 0 : Marshal.UnsafeAddrOfPinnedArrayElement(Pixels, 0),
                Commands = Painter.Commands.Address, CommandCount = Painter.Commands.Count
            };
        }
    }

    // The same stage as StudioWindow: 248 x 260 units with the pet standing at 77 % of the height.
    public nint Preview(ref PetOptions o, double time, double dt, float scale, double x, double y, int press, string action)
    {
        const int W = 248, H = 260;
        const float Unit = 1.18f;
        kitten.Step(new FrameInput
        {
            time = time, dt = dt, x = x, y = y, width = W, height = H, unit = Unit, dpi = 1, press = press, toy = o.Toy, idleToyMode = o.IdleToy, coat = o.Character,
            toyReaction = o.Has(Habit.ToyReaction), allowSleep = true, demo = action, reset = !started, disabledReactions = 0
        });
        started = true;
        CharacterSpec spec = Characters.Get(o.Character);
        string state = kitten.state;
        float drift = state == "run" || state == "pounce" || state == "drift" || state == "heroHover" || state == "victoryDance" ? -175 : state == "walk" ? -95 : 0;
        powers.Step(dt, Characters.EffectivePower(o.Character, o.Power), spec, W * .5f, H * .77f, Unit, state, kitten.hit, kitten.voice, W * .5f + 18, H * .77f - 22, drift, 0, false);

        int w = (int)(W * scale), h = (int)(H * scale);
        stage.Prepare(w, h);
        float unit = Unit * scale;
        stage.Model(unit).DrawDirect(Marshal.UnsafeAddrOfPinnedArrayElement(stage.Pixels, 0), w, h, stage.Painter, w * .5f, h * .77f, unit, o.Character, kitten.pose, time,
            o.Has(Habit.ShowBones), o.Language, o.Theme, o.Look);
        result[0] = new PetLayer { Width = w, Height = h, Opacity = 1, Changed = 1 };
        if (!powers.Empty)
        {
            List<SparkGpu> list = powers.CollectSparks(spec, Unit);
            if (list.Count > sparks.Length) sparks = GC.AllocateArray<SparkGpu>(list.Count * 2, true);
            for (int i = 0; i < list.Count; i++)
            {
                SparkGpu s = list[i];
                int kind = (int)(s.kind + .5f);
                bool line = kind == 0 || kind == 7 || kind == 15 || kind == 17;
                s.ax *= scale; s.ay *= scale; s.bx *= scale; s.by *= scale; s.ra *= scale;
                if (line) s.rb *= scale;
                sparks[i] = s;
            }
            result[0].Sparks = Marshal.UnsafeAddrOfPinnedArrayElement(sparks, 0);
            result[0].SparkCount = list.Count;
        }
        result[1] = stage.Layer(w, h);
        return Marshal.UnsafeAddrOfPinnedArrayElement(result, 0);
    }

    // The head and shoulders of StudioWindow.RenderRoundPortrait. A card shows the whole pet from the given side.
    public nint Portrait(ref PetOptions o, int side, double yaw, bool card)
    {
        portrait.Prepare(side, side);
        Posture pose = Moves.Idle(.12);
        pose.yaw = yaw; pose.smile = .72; pose.blush = .45; pose.spark = .4;
        CharacterSpec spec = Characters.Get(o.Character);
        float scale, foot;
        Framing(o.Character, spec, out scale, out foot);
        float unit = side / 76f * scale * (card ? .84f : spec.Ears == EarKind.SnowballEars ? .82f : .86f);
        portrait.Model(unit).DrawDirect(Marshal.UnsafeAddrOfPinnedArrayElement(portrait.Pixels, 0), side, side, portrait.Painter,
            side * .5f, side * Math.Min(.96f, foot), unit, o.Character, pose, .25, false, 0, 0, o.Look);
        result[0] = portrait.Layer(side, side);
        return Marshal.UnsafeAddrOfPinnedArrayElement(result, 0);
    }

    // Same numbers as StudioWindow.GetPortraitFraming.
    static void Framing(int id, CharacterSpec s, out float scale, out float foot)
    {
        if (s.Ears == EarKind.SnowballEars || s.Ears == EarKind.UsagiBunny || s.Ears == EarKind.BunnyTall) { scale = .78f; foot = .99f; }
        else if (id == Characters.Galewolf) { scale = .80f; foot = .98f; }
        else if (id == Characters.Prismbara) { scale = .94f; foot = .97f; }
        else if (id == Characters.Solalion) { scale = .86f; foot = .97f; }
        else if (id == Characters.Pulsechip) { scale = .88f; foot = .97f; }
        else if (id == Characters.Tideguin || id == Characters.Bloompan) { scale = .93f; foot = .97f; }
        else if (s.Accessory == AccKind.SantaHat || s.Ears == EarKind.FoxTall) { scale = .86f; foot = .98f; }
        else if (s.Body == BodyArchetype.GuineaPig || s.Body == BodyArchetype.DachshundLong) { scale = 1.18f; foot = .90f; }
        else if (s.Body == BodyArchetype.Capybara) { scale = .88f; foot = .98f; }
        else if (s.Body == BodyArchetype.Crab) { scale = 1.06f; foot = .88f; }
        else { scale = 1; foot = .96f; }
    }

    public nint Icon(int kind, int id, int side, ref PetOptions o, int accent, int muted)
    {
        portrait.Prepare(0, 0);
        var box = new RectangleF(0, 0, side, side);
        if (kind == 0) CursorToys.DrawToyIcon(portrait.Painter, box, id, o.Character, false, null, false, o.Marker, o.MarkerSize);
        else IdleToys.DrawIcon(portrait.Painter, box, id, Color.FromArgb(255, Color.FromArgb(accent)), Color.FromArgb(255, Color.FromArgb(muted)));
        result[0] = portrait.Layer(side, side);
        return Marshal.UnsafeAddrOfPinnedArrayElement(result, 0);
    }
}
