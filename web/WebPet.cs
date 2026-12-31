using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Windows.Forms;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("browser")]

// Browser host of the desktop pet: the counterpart of the render loop in src/Desktop.cs, one call for each frame.
public static partial class WebPet
{
    // Chiikawa and The Secret Life of Pets belong to other rights holders; a public page must not serve them.
    static readonly int[] excludedGroups = { 1, 2 };

    static readonly PetStageRenderer stage = new PetStageRenderer();
    static readonly SquadMemberOverlay squad1 = new SquadMemberOverlay(1), squad2 = new SquadMemberOverlay(2);
    static readonly YarnBall ball = new YarnBall();
    static readonly LaserOverlay laser = new LaserOverlay();
    static readonly PowerEngine power = new PowerEngine();
    static readonly SpaceGuard guard = new SpaceGuard();
    static readonly Effects sounds = new Effects(true); // plays nothing itself, only notes what should be heard
    static readonly DesktopCat.Input input = new DesktopCat.Input();
    static readonly Layer pet = new Layer { Shown = true };

    struct Stroke { public int Scan; public string Text; }
    static readonly Queue<Stroke> strokes = new Queue<Stroke>();

    static readonly double[] result = GC.AllocateArray<double>(8 + 5 * 12, true);
    static float[] sparks = GC.AllocateArray<float>(12 * 512, true);

    static int coat = Characters.Solalion;
    static float size = 1;
    static int squadCount = 1, toy, powerOverride, idleToy = IdleToys.Any, reactions = ReactionFlags.All, theme;
    static bool avoidText = true, findSpace = true, keyboard = true, allowSleep = true, clearance, bones, glasses, sleepy;
    static PetLookOptions look;
    static int language, marker = -1, markerSize = 1;
    static readonly PomodoroManager companion = new PomodoroManager();
    static double companionAt;

    static int[] pixels;
    static Graphics drawing;
    static bool started, guarding, dragging, ignoreHeld;
    static Point dragFrom;
    static double[] page = new double[0];
    static string demo = "", state = "", report = "";
    static int frame;

    public static void Main() { }

    [JSExport]
    public static void Start()
    {
        SpaceGuard.Page = Paint;
        Graphics.TextWidth = (text, size) => (float)Measure(text, size);
        companion.OnPetReminder = (action, text) => { Say(text, 5.5); Act(action); };
    }

    [JSImport("measure", "host")]
    private static partial double Measure(string text, double size);

    static int Find(string key)
    {
        foreach (CharacterSpec spec in Characters.All)
            if (spec.Key == key && Array.IndexOf(excludedGroups, spec.Group) < 0) return spec.Id;
        return -1;
    }

    // Returns "" on success, otherwise the list of keys that can be used.
    [JSExport]
    public static string Select(string key)
    {
        int id = Find(key);
        if (id >= 0) { coat = id; return ""; }
        var keys = new List<string>();
        foreach (CharacterSpec spec in Characters.All)
            if (Array.IndexOf(excludedGroups, spec.Group) < 0) keys.Add(spec.Key);
        return string.Join(", ", keys);
    }

    // The order is that of `packOptions` in worker.js.
    [JSExport]
    public static void Configure(double[] o)
    {
        int i = 0;
        size = (float)o[i++];
        squadCount = (int)o[i++];
        powerOverride = (int)o[i++];
        toy = (int)o[i++];
        idleToy = (int)o[i++];
        reactions = (int)o[i++];
        avoidText = o[i++] != 0;
        findSpace = o[i++] != 0;
        keyboard = o[i++] != 0;
        allowSleep = o[i++] != 0;
        clearance = o[i++] != 0;
        glasses = o[i++] != 0;
        bones = o[i++] != 0;
        theme = (int)o[i++];
        sounds.SetVolume(o[i++] != 0 ? 100 : 0);
        look = PetLookOptions.Create((int)o[i++], (int)o[i++], (int)o[i++], (int)o[i++], (int)o[i++], (int)o[i++]);
        language = (int)o[i++];
        marker = (int)o[i++];
        markerSize = (int)o[i++];
        companion.EyeRest20Enabled = o[i++] != 0;
        companion.HydrationEnabled = o[i++] != 0;
        if (!keyboard) strokes.Clear();
    }

    // The keys of the pets by number, as .petpack files count them; empty for those the web leaves out.
    [JSExport]
    public static string[] Pets()
    {
        var keys = new string[Characters.Count];
        foreach (CharacterSpec spec in Characters.All) keys[spec.Id] = Array.IndexOf(excludedGroups, spec.Group) < 0 ? spec.Key : "";
        return keys;
    }

    [JSExport]
    public static string PackError(int code) { return PetPackWords.PackErr(language, code); }

    // The focus timer. Returns what is left, or "" while it is off.
    [JSExport]
    public static string Focus(bool toggle)
    {
        if (toggle) companion.ToggleFocus();
        return companion.FormatBadge(language);
    }

    // The timers count the hours, also while the page is in the background and no frame is asked for.
    static void Remind(double now)
    {
        if (companionAt == 0) companionAt = now;
        for (; now - companionAt >= 1; companionAt += Math.Min(10, now - companionAt)) companion.Tick(Math.Min(10, now - companionAt), language);
    }

    [JSExport]
    public static void Act(string name)
    {
        strokes.Clear();
        demo = name;
    }

    // scan 0 is a key that must not be told apart, as in a password box.
    [JSExport]
    public static void Type(int scan, string text)
    {
        if (keyboard && strokes.Count < 12) strokes.Enqueue(new Stroke { Scan = scan, Text = text.Length > 0 ? text : null });
    }

    [JSExport]
    public static void Say(string text, double seconds) { bubble = text; bubbleFor = seconds; }
    static string bubble = "";
    static double bubbleFor;

    [JSExport]
    public static void Yarn(string what)
    {
        const int leftDown = 0x201, rightDown = 0x204;
        NativeWindow window = NativeWindow.Find("MyCursorPet Yarn Ball");
        if (what == "throw") ball.Toss(input.pointer, dpr, false, theme);
        else if (window == null) return;
        else if (what == "hold") window.Post(leftDown);
        else window.Post(rightDown);
    }

    static float dpr = 1;

    // What the page shows, for SpaceGuard: left, top, width, height and kind (0 text, 1 picture) of each box in CSS
    // pixels, after the four numbers of the text cursor.
    [JSExport]
    public static void Page(double[] boxes)
    {
        page = boxes;
        DesktopSense.TextCursor = new Rectangle((int)boxes[0], (int)boxes[1], (int)boxes[2], (int)boxes[3]);
        // The pet is never in this picture, so there is no need to tell the guard where it has been drawn.
        if (guard.Covering) { guard.FrameCovered(); guard.FrameCovered(); }
    }

    // A browser does not let a page read its own pixels. Text and pictures are painted as the detail they would show.
    static int[] Paint(Rectangle area)
    {
        var picture = new int[area.Width * area.Height];
        Array.Fill(picture, 0xFFFFFF);
        for (int i = 4; i + 4 < page.Length; i += 5)
        {
            bool text = page[i + 4] == 0;
            double height = page[i + 3], above = text ? height * .2 : 0, below = text ? height * .18 : 0; // the line's own margins
            int left = Math.Max(area.Left, (int)page[i]), right = Math.Min(area.Right, (int)Math.Ceiling(page[i] + page[i + 2]));
            int top = Math.Max(area.Top, (int)(page[i + 1] + above)), bottom = Math.Min(area.Bottom, (int)Math.Ceiling(page[i + 1] + height - below));
            for (int y = top; y < bottom; y++)
                for (int x = left, at = (y - area.Top) * area.Width + left - area.Left; x < right; x++, at++)
                    if ((x * 7 + y * 13 + x / 5) % 5 < 2) picture[at] = 0;
        }
        return picture;
    }

    // f: time, dt, pointer x and y, viewport width and height (CSS pixels), device pixels in one of them, buttons pressed
    // since the last frame, buttons held, wheel, PointerKind (3 hidden, 4 busy), page scrolled, volume, key held, music,
    // code in view, tired (the battery is low or the computer overloaded).
    // Returns the address of: rest, look wanted, report changed, count of sparks, address and place of the layers.
    [JSExport]
    public static int Frame(double[] f)
    {
        double now = f[0], dt = Math.Max(.001, Math.Min(f[1], .06));
        dpr = (float)f[6];
        var at = new Point((int)Math.Round(f[2]), (int)Math.Round(f[3])); // SpaceGuard works in CSS pixels
        var area = new Rectangle(0, 0, (int)(f[4] * dpr), (int)(f[5] * dpr));
        var cursor = new Point((int)Math.Round(f[2] * dpr), (int)Math.Round(f[3] * dpr));
        int edge = (int)f[7], wheel = (int)f[9], kind = (int)f[10];
        bool held = ((int)f[8] & 1) != 0, scrolled = wheel != 0 || f[11] != 0;
        PointerKind? pointer = kind == 3 ? null : kind == 4 ? PointerKind.Arrow : (PointerKind)kind;

        Remind(now);
        var stroke = default(Stroke);
        bool typed = false;
        if (demo == "" && strokes.Count > 0) { stroke = strokes.Dequeue(); typed = true; }

        input.pointer = cursor; input.time = now; input.dt = dt; input.reset = !started;
        input.demo = demo; input.toy = toy; input.toyReaction = true;
        input.typed = typed; input.bongoOnType = keyboard; input.key = stroke.Scan; input.keyText = stroke.Text; input.keyHeld = f[13] != 0;
        input.disabledReactions = ~reactions & ReactionFlags.All; input.safeClickClearance = clearance; input.look = look;
        input.press = 0; input.scroll = 0; input.volume = (int)f[12]; input.grab = false; input.hasTapPoint = false;
        input.busy = kind == 4 && (reactions & ReactionFlags.BusySpin) != 0;
        input.pointerText = pointer == PointerKind.Text; input.pointerPrecise = pointer == PointerKind.Precise;
        input.wearGlasses = glasses || f[15] != 0; input.sweatDrop = f[16] != 0; input.musicPeak = f[14];
        input.socialTurn = squad1.LeadGlanceTurn + squad2.LeadGlanceTurn;
        input.socialTilt = squad1.LeadGlanceTilt + squad2.LeadGlanceTilt;
        input.socialSmile = squad1.LeadGlanceSmile + squad2.LeadGlanceSmile;
        input.socialEar = squad1.LeadGlanceEar + squad2.LeadGlanceEar;
        bubbleFor -= dt;
        input.customBubble = bubbleFor > 0 && bubble.Length > 0 ? bubble : null;
        demo = "";

        if (ball.Present)
        {
            ball.Step(dt, cursor, held, dpr, theme);
            if (ball.Present)
            {
                input.pointer = ball.Position;
                input.toy = CursorToys.Yarn;
                if (ball.NudgeFromPet(stage.PetScreenX, stage.PetScreenY, stage.PetSpeed)) input.press = frame % 2 == 0 ? 1 : 2;
            }
        }
        // The button that threw or held the ball is not a click for the pet.
        if (ball.Held) ignoreHeld = true;
        else if (!held) ignoreHeld = false;
        bool own = !ball.Present && !ignoreHeld;
        if (!own || !held) dragging = false;
        else if ((edge & 1) != 0) dragFrom = at;
        else if (Math.Abs(at.X - dragFrom.X) + Math.Abs(at.Y - dragFrom.Y) > 9) dragging = true;
        input.leftHeld = own && held;

        Screen.PrimaryScreen.WorkingArea = new Rectangle(0, 0, (int)f[4], (int)f[5]);
        if (started && !ball.Present && (avoidText || findSpace))
        {
            guarding = true;
            PointF aside = guard.Step(now, dt, at, pointer, own && (edge & 1) != 0, own && held, scrolled, typed,
                new PointF((float)stage.PetScreenX / dpr, (float)stage.PetScreenY / dpr), size, 1, avoidText, findSpace, keyboard);
            input.aside = new PointF(aside.X * dpr, aside.Y * dpr);
            if (guard.Choosing) input.typed = false;
        }
        else
        {
            if (guarding) { guard.ResetAside(); guarding = false; }
            input.aside = PointF.Empty;
        }
        Point tap;
        int press = guard.FilterPress(now, dt, own ? edge : 0, own && held, at, pointer, scrolled || !own, typed, 1, true, out tap);
        if (press != 0)
        {
            input.press = Math.Min(3, press);
            input.hasTapPoint = true;
            input.tapPoint = new Point((int)(tap.X * dpr), (int)(tap.Y * dpr));
        }
        if (own)
        {
            input.grab = (reactions & ReactionFlags.DragYarn) != 0 && (dragging && !guard.Selecting || guard.HoldYarnActive);
            input.scroll = wheel;
        }

        int side = Math.Max(140, Math.Min(1280, (int)Math.Ceiling(232 * size * dpr)));
        if (side != pet.Place.Width)
        {
            pixels = GC.AllocateArray<int>(side * side, true);
            pet.Pixels = Marshal.UnsafeAddrOfPinnedArrayElement(pixels, 0);
            pet.Drawing = drawing = new Graphics();
        }
        else Array.Clear(pixels);
        drawing.Start();
        DesktopCat.Pose pose;
        stage.RenderFrame(pet.Pixels, side, drawing, area, size, dpr, 1, coat, bones, allowSleep, false, idleToy, language, theme, input, out pose);
        pet.Place = new Rectangle(pose.origin, new Size(side, side));
        pet.Changed = true;
        started = true;
        frame++;

        report = "";
        if (pose.state != state) { state = pose.state; report = "-"; } // the browser stops what plays on, such as a purr
        sounds.Tested.Clear();
        sounds.Step(pose.state, now, Characters.Get(coat).VoiceCue, pose.hit, pose.voice);
        sounds.StepSurface(coat, pose.state, stage.PetSpeed, dt, now, (reactions & ReactionFlags.FootstepAudio) != 0);
        foreach (string cue in sounds.Tested) report += " " + cue;

        Companion(squad1, 2, 1, now, dt, side, area, pose.state, cursor);
        Companion(squad2, 3, 2, now, dt, side, area, pose.state, cursor);
        laser.Step(cursor, now, dpr, toy == CursorToys.Laser && kind != 3, false);

        PowerKind kindOfPower = Characters.EffectivePower(coat, powerOverride);
        power.Step(dt, kindOfPower, Characters.Get(coat), (float)stage.PetScreenX, (float)stage.PetScreenY, size * dpr,
            pose.state, pose.hit, pose.voice, stage.PawScreenX, stage.PawScreenY, 0, 0, false);

        int n = 0;
        result[n++] = pose.state == "sleep" ? 2 : pose.state == "idle" || pose.state == "sit" ? 1 : 0;
        if (ball.Moving || input.customBubble != null || !power.Empty || typed || guard.Choosing) result[0] = 0;
        result[n++] = guard.Covering ? 1 : 0;
        result[n++] = report.Length > 0 ? 1 : 0;
        int count = power.Empty ? 0 : Collect(power.CollectSparks(Characters.Get(coat), size * dpr));
        result[n++] = count;
        result[n++] = Marshal.UnsafeAddrOfPinnedArrayElement(sparks, 0);
        NativeWindow yarn = NativeWindow.Find("MyCursorPet Yarn Ball");
        n = 8;
        Show(ref n, laser);
        Show(ref n, squad2);
        Show(ref n, squad1);
        Show(ref n, pet);
        Show(ref n, yarn);
        return Marshal.UnsafeAddrOfPinnedArrayElement(result, 0).ToInt32();
    }

    static void Companion(SquadMemberOverlay member, int from, int slot, double now, double dt, int side, Rectangle area, string leadState, Point cursor)
    {
        if (squadCount < from) { if (member.Active) member.Deactivate(); return; }
        Layer layer = Native.LayerOf(member.Handle);
        if (layer.Drawing != null) layer.Drawing.Start();
        member.StepAndRender(now, dt, MultiPetSquad.PickCompanionCoat(coat, slot), side, area, size, dpr, 1, 1, bones, allowSleep, idleToy,
            language, theme, false, stage.PetScreenX, stage.PetScreenY, leadState, cursor, IntPtr.Zero, false, look, squadCount);
    }

    static int Collect(List<SparkGpu> list)
    {
        Span<float> data = MemoryMarshal.Cast<SparkGpu, float>(CollectionsMarshal.AsSpan(list));
        if (data.Length > sparks.Length) sparks = GC.AllocateArray<float>(data.Length * 2, true);
        data.CopyTo(sparks);
        return list.Count;
    }

    static void Show(ref int n, NativeWindow window) { Show(ref n, window == null || window.Handle == IntPtr.Zero ? null : Native.LayerOf(window.Handle)); }

    static void Show(ref int n, Layer layer)
    {
        bool shown = layer != null && layer.Shown && layer.Drawing != null;
        result[n] = shown ? 1 : 0;
        if (shown)
        {
            result[n + 1] = layer.Changed ? 1 : 0;
            result[n + 2] = layer.Place.X; result[n + 3] = layer.Place.Y;
            result[n + 4] = layer.Place.Width; result[n + 5] = layer.Place.Height;
            result[n + 6] = layer.Pixels;
            result[n + 7] = layer.Drawing.Commands.Address; result[n + 8] = layer.Drawing.Commands.Count;
            result[n + 9] = layer == pet ? layer.Drawing.Under : 0;
            layer.Changed = false;
        }
        n += 12;
    }

    // The state, then "|", then the sounds of this frame; a leading "-" ends the ones that play on.
    [JSExport]
    public static string Report() { return state + "|" + report; }

    // One pet, alone, `seconds` into an action. Returns the address of: pixels, commands, their count, how many go under.
    [JSExport]
    public static int Portrait(string key, string action, double seconds, int side, double unit)
    {
        int id = key == "" ? coat : Find(key);
        var kitten = new Kitten();
        var f = new FrameInput
        {
            dt = 1 / 30.0, x = side * .5 + 30 * unit, y = side * .8, width = side, height = side, unit = unit, dpi = 1, coat = id,
            idleToyMode = idleToy, allowSleep = false, reset = true, bongoOnType = true
        };
        for (int i = 0; i < 12; i++) { f.time += f.dt; kitten.Step(f); f.reset = false; }
        f.demo = action;
        for (double t = 0; t < seconds; t += f.dt) { f.time += f.dt; kitten.Step(f); f.demo = null; }
        var picture = GC.AllocateArray<int>(side * side, true);
        var g = new Graphics();
        portraits ??= new Cat(3);
        portraits.DrawDirect(Marshal.UnsafeAddrOfPinnedArrayElement(picture, 0), side, side, g, side * .5f, side * .8f, (float)unit, id,
            kitten.pose, f.time, false, language, theme, key == "" ? look : default(PetLookOptions));
        kept = picture; keptDrawing = g;
        portrait[0] = Marshal.UnsafeAddrOfPinnedArrayElement(picture, 0);
        portrait[1] = g.Commands.Address; portrait[2] = g.Commands.Count; portrait[3] = g.Under;
        return Marshal.UnsafeAddrOfPinnedArrayElement(portrait, 0).ToInt32();
    }
    static Cat portraits;
    static int[] kept; // until the browser has read them
    static Graphics keptDrawing;
    static readonly double[] portrait = GC.AllocateArray<double>(4, true);

    static Bitmap[] turning;
    static int turningX, turningY;

    // The pointer that goes with the pet, or one of the others of its set: the roles of `roles` in pet.js. Returns the
    // address of: commands, their count, hotspot x and y.
    [JSExport]
    public static int Pointer(int kind, string role, int frame, int side)
    {
        int x, y, rgb = marker;
        if (kind == CursorToys.PawPrint && rgb < 0) rgb = theme == 1 ? 0xC23A54 : theme == 2 ? 0xE5B437 : -1;
        Color main, light;
        CursorRoleRenderer.GetAccentPair(coat, theme, out main, out light, kind == CursorToys.PawPrint || kind == CursorToys.Dot ? marker : -1);
        Bitmap own = CursorToys.RenderCursorBitmap(kind, coat, side, out x, out y, rgb, markerSize);
        // The pointers that turn are drawn whole when their first picture is asked for.
        if (frame == 0 && role == "progress") turning = CursorRoleRenderer.RenderAnimatedAppStarting(own, x, y, side, main, light, out turningX, out turningY);
        if (frame == 0 && role == "wait") turning = CursorRoleRenderer.RenderAnimatedWait(side, main, light, out turningX, out turningY);
        if (role is "progress" or "wait") { x = turningX; y = turningY; }
        Bitmap picture = role switch
        {
            "progress" or "wait" => turning[frame],
            "pointer" => CursorRoleRenderer.RenderHand(side, main, light, out x, out y),
            "text" => CursorRoleRenderer.RenderIBeam(side, main, light, out x, out y),
            "move" => CursorRoleRenderer.RenderSizeAll(side, main, light, out x, out y),
            "crosshair" => CursorRoleRenderer.RenderCross(side, main, light, out x, out y),
            "ew-resize" => CursorRoleRenderer.RenderResizeArrow(side, 0, main, light, out x, out y),
            "nwse-resize" => CursorRoleRenderer.RenderResizeArrow(side, 45, main, light, out x, out y),
            "ns-resize" => CursorRoleRenderer.RenderResizeArrow(side, 90, main, light, out x, out y),
            "nesw-resize" => CursorRoleRenderer.RenderResizeArrow(side, 135, main, light, out x, out y),
            "not-allowed" => CursorRoleRenderer.RenderNo(null, side, out x, out y),
            "help" => CursorRoleRenderer.RenderHelp(own, x, y, side, main, light, out x, out y),
            _ => own
        };
        keptDrawing = picture.Graphics;
        portrait[0] = keptDrawing.Commands.Address; portrait[1] = keptDrawing.Commands.Count; portrait[2] = x; portrait[3] = y;
        return Marshal.UnsafeAddrOfPinnedArrayElement(portrait, 0).ToInt32();
    }

    // Footsteps are made when the sounds are loaded, not read from a file: 16-bit samples, 24000 a second.
    [JSExport]
    [DynamicDependency("clips", typeof(Effects))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicFields, "Effects.Clip", "MyCursorPet.Web")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Both fields are kept by the attributes above.")]
    public static byte[] Footstep(string name)
    {
        var clips = (IDictionary)typeof(Effects).GetField("clips", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(sounds);
        object clip = clips[name];
        var samples = (short[])clip.GetType().GetField("Samples").GetValue(clip);
        return MemoryMarshal.AsBytes<short>(samples).ToArray();
    }
}

internal static partial class Locale
{
    public static string FontFamilyOf(int langId) { return "Segoe UI"; }
}
