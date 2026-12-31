using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// What the renderers shared with the Windows app take and give; there DesktopCat itself declares them.
internal static class DesktopCat
{
    public class Input
    {
        public Point pointer, tapPoint;
        public PointF aside;
        public int press, scroll, volume, toy, disabledReactions;
        public bool grab, busy, reset, toyReaction, typed, bongoOnType, wearGlasses, sweatDrop, safeClickClearance;
        public bool hasTapPoint, leftHeld, pointerText, pointerPrecise;
        public string demo, customBubble, keyText;
        public int key;
        public bool keyHeld;
        public double time, dt, musicPeak, socialTurn, socialTilt, socialSmile, socialEar;
        public PetLookOptions look;
    }

    public class Pose
    {
        public Point origin;
        public string state;
        public int hit;
        public bool voice;
        public PointF? ball;
    }
}

[Flags]
internal enum Habit
{
    AvoidText = 1, FindSpace = 2, TypeAlong = 4, FadeWhileTyping = 8, ShowBones = 16, AllowSleep = 32, ToyReaction = 64,
    SafeClickClearance = 128, Glasses = 256, ContextAware = 512, LaserTrail = 1024, HidePet = 2048, MusicDance = 4096
}

[Flags]
internal enum Moment
{
    Fullscreen = 1, MenuOpen = 2, OverOwnWindow = 4, OwnWindowOpen = 8, Developing = 16, Strained = 32, Busy = 64, KeyHeld = 128, Typed = 256, MouseUsed = 512
}

// What the user chose in the Studio. Matches PetOptions in PetCore.h.
[StructLayout(LayoutKind.Sequential)]
internal struct PetOptions
{
    public int Character, Size, Opacity, Power, Toy, IdleToy, Theme, Language;
    public int Shading, Outline, Fur, Eyes, Variant, Marks, Reactions, Squad, Marker, MarkerSize;
    public Habit Habits;

    public PetLookOptions Look { get { return PetLookOptions.Create(Shading, Outline, Fur, Eyes, Variant, Marks); } }
    public bool Has(Habit h) { return (Habits & h) != 0; }
}

// What happened since the previous frame. Matches PetInput in PetCore.h; coordinates are pixels from the top left corner of the desktop.
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct PetInput
{
    public double Time, Dt, X, Y, Dpi, Music;
    public int Buttons, Clicks; // bits: 1 left, 2 right, 4 middle
    public int Wheel, SideWheel, Pointer, Key, Volume; // Pointer: -1 hidden, 0 arrow, 1 text, 2 precise
    public Moment Now;
    public byte* KeyText;

    public bool Is(Moment m) { return (Now & m) != 0; }
}

// One picture on screen. Matches PetLayer in PetCore.h.
[StructLayout(LayoutKind.Sequential)]
internal struct PetLayer
{
    public long Id;
    public nint Pixels, Commands, Sparks;
    public int CommandCount, SparkCount, Changed, Kind; // Kind: 0 a picture, 1 the user's own cursor image, 2 the yarn ball
    public double X, Y, Width, Height, Opacity;
}

// The counterpart of DesktopCat.RenderLoop: one call per frame moves the pet and everything around it.
internal sealed class MacStage
{
    public const int CustomImage = 1, Ball = 2;
    public static readonly float[] Sizes = { .46f, .70f, 1.06f, 1.42f, 1.78f }; // the same steps as sizeScales in Desktop.cs

    readonly PetStageRenderer stage = new PetStageRenderer();
    readonly DesktopCat.Input input = new DesktopCat.Input();
    readonly SpaceGuard guard = new SpaceGuard();
    readonly PowerOverlay powers = new PowerOverlay();
    readonly LaserOverlay laser = new LaserOverlay();
    readonly ScrollCursorOverlay wheelCue = new ScrollCursorOverlay();
    readonly SquadMemberOverlay first = new SquadMemberOverlay(1), second = new SquadMemberOverlay(2);
    readonly YarnBall ball = new YarnBall();
    readonly ToyOverlay toy = new ToyOverlay();
    readonly PetWindow window = new PetWindow();
    readonly Effects effects = new Effects(true); // only says which sounds to play; Sounds.swift plays them

    string demo = "", bubble = "", soundState = "";
    double bubbleUntil, fireworksUntil, volumeAt = -1, swatAt, typedAt, lastX = double.NaN, lastY;
    double fade = 1, shrink = 1, music;
    int swat, buttons, frames;
    bool ready, dragging, ignored, guarding, typing;
    Point dragAnchor;
    Rectangle[] perches = Array.Empty<Rectangle>();

    public bool BallOut { get { return ball.Present; } }
    public string State { get; private set; } = "idle";
    public string Cues { get; private set; } = "";

    public MacStage() { effects.SetVolume(100); }

    public void Demo(string action)
    {
        if (action == "swats3") { swat = 1; swatAt = 0; }
        else demo = action;
    }
    public void Say(string text, double until) { bubble = text; bubbleUntil = until; }
    public void Celebrate(double until) { fireworksUntil = until; }
    public void Perch(Rectangle[] places) { perches = places; }
    public void Forget() { ready = false; }

    public void ToggleBall(int x, int y, double dpi, int theme)
    {
        if (ball.Present) ball.Remove();
        else ball.Toss(new Point(x, y), (float)dpi, false, theme);
    }
    public void TouchBall(bool grab) { NativeWindow.Named("MyCursorPet Yarn Ball")?.Send(grab ? 0x201 : 0x204); }

    void HideAll()
    {
        window.Hide(); powers.HideOverlay(); first.HideOverlay(); second.HideOverlay();
        laser.HideOverlay(); wheelCue.HideOverlay(); toy.Hide();
    }

    // Returns how soon the next frame is due: 0 at once, 1 calm, 2 asleep or invisible.
    public unsafe int Step(ref PetOptions o, ref PetInput f)
    {
        double now = f.Time, dt = Math.Max(.001, Math.Min(f.Dt, .06));
        float dpi = (float)f.Dpi;
        var pointer = new Point((int)Math.Round(f.X), (int)Math.Round(f.Y));
        int edge = (f.Buttons & ~buttons) | f.Clicks;
        buttons = f.Buttons;
        Cues = "";
        if (!double.IsNaN(lastX) && (lastX != f.X || lastY != f.Y)) DailyStats.RecordMouseMove(f.X - lastX, f.Y - lastY);
        lastX = f.X; lastY = f.Y;
        if (edge != 0) DailyStats.RecordClick();

        PointerKind? kind = f.Pointer < 0 ? (PointerKind?)null : (PointerKind)f.Pointer;
        bool fullscreen = f.Is(Moment.Fullscreen);
        double wanted = Math.Max(0, Math.Min(100, o.Opacity)) / 100.0;

        if (o.Has(Habit.HidePet))
        {
            window.Hide(); powers.HideOverlay(); first.HideOverlay(); second.HideOverlay();
            if (ball.Present) ball.Remove();
            ready = false;
            return StepPointer(ref o, ref f, pointer, dpi, now, kind, fullscreen) ? 0 : 1;
        }

        // Typing: the pet either taps along on its keyboard or fades out of the way.
        bool typed = f.Is(Moment.Typed) && !f.Is(Moment.OwnWindowOpen) && demo == "";
        if (typed) { typedAt = now; if (o.Has(Habit.FadeWhileTyping) && !o.Has(Habit.TypeAlong)) typing = true; }
        if (f.Is(Moment.MouseUsed) || !o.Has(Habit.FadeWhileTyping) || o.Has(Habit.TypeAlong) || f.Is(Moment.OwnWindowOpen) || demo != "" || now - typedAt > 30) typing = false;

        double target = fullscreen ? 0 : typing ? .18 * wanted : wanted;
        fade += (target - fade) * (1 - Math.Exp(-10 * dt));
        if (Math.Abs(target - fade) < .008) fade = target;
        if (fullscreen && fade < .005)
        {
            HideAll();
            ball.SetTemporarilyHidden(true);
            if (soundState != "") { Cues = "-"; soundState = ""; }
            return 2;
        }
        if (ball.Present) ball.SetTemporarilyHidden(false);

        music += ((o.Has(Habit.MusicDance) ? f.Music : 0) - music) * (1 - Math.Exp(-12 * dt));
        if (music < .015) music = 0;

        bool context = o.Has(Habit.ContextAware);
        input.pointer = pointer;
        input.time = now; input.dt = dt;
        input.demo = demo; demo = "";
        input.toy = o.Toy; input.toyReaction = o.Has(Habit.ToyReaction);
        input.typed = typed; input.bongoOnType = o.Has(Habit.TypeAlong);
        input.key = f.Key; input.keyText = f.KeyText == null ? null : Marshal.PtrToStringUTF8((nint)f.KeyText); input.keyHeld = f.Is(Moment.KeyHeld);
        input.disabledReactions = ~o.Reactions & ReactionFlags.All;
        input.safeClickClearance = o.Has(Habit.SafeClickClearance);
        input.look = o.Look;
        input.press = input.scroll = input.volume = 0;
        input.grab = input.reset = input.hasTapPoint = false;
        input.pointerText = kind == PointerKind.Text; input.pointerPrecise = kind == PointerKind.Precise;
        input.socialTurn = input.socialTilt = input.socialSmile = input.socialEar = 0;
        if (o.Squad >= 2) Glance(first);
        if (o.Squad >= 3) Glance(second);
        input.musicPeak = music;
        input.wearGlasses = o.Has(Habit.Glasses) || context && f.Is(Moment.Developing);
        input.sweatDrop = context && f.Is(Moment.Strained);
        input.customBubble = now < bubbleUntil ? bubble : null;

        // A pinned picture is a place to sit on.
        if (!dragging && !ball.Present)
            foreach (Rectangle p in perches)
                if (pointer.X >= p.Left && pointer.X <= p.Right && pointer.Y >= p.Top - 21 * dpi && pointer.Y <= p.Top + 9 * dpi)
                {
                    input.pointer = new Point(pointer.X, p.Top - 2);
                    break;
                }

        bool held = (buttons & 1) != 0;
        if (ball.Present)
        {
            ball.Step(dt, pointer, held, dpi, o.Theme);
            if (ball.Present)
            {
                input.pointer = ball.Position;
                input.toy = CursorToys.Yarn;
                if (ball.NudgeFromPet(stage.PetScreenX, stage.PetScreenY, stage.PetSpeed)) input.press = frames % 2 == 0 ? 1 : 2;
            }
        }

        bool blocked = f.Is(Moment.OverOwnWindow) || ball.Held;
        int clicks = edge;
        bool down = held;
        if (blocked || ball.Present) { ignored = held; clicks = 0; down = false; }
        else if (ignored) { clicks &= ~1; down = false; if (!held) ignored = false; }
        input.leftHeld = down;
        if (blocked || ignored) dragging = false;
        else
        {
            if ((clicks & 1) != 0) dragAnchor = pointer;
            if (!down) dragging = false;
            else if (Math.Abs(pointer.X - dragAnchor.X) + Math.Abs(pointer.Y - dragAnchor.Y) > 9 * dpi) dragging = true;
        }

        bool scrolled = f.Wheel != 0 || f.SideWheel != 0;
        float scale = Sizes[Math.Max(0, Math.Min(Sizes.Length - 1, o.Size))];
        input.aside = PointF.Empty;
        if (!ready) { guard.Reset(); guarding = false; }
        else if (input.pointer == pointer && !f.Is(Moment.OwnWindowOpen) && (o.Has(Habit.AvoidText) || o.Has(Habit.FindSpace)))
        {
            guarding = true;
            input.aside = guard.Step(now, dt, pointer, kind, (clicks & 1) != 0, down, scrolled, typed,
                new PointF((float)stage.PetScreenX, (float)stage.PetScreenY), scale * dpi, dpi,
                o.Has(Habit.AvoidText), o.Has(Habit.FindSpace), o.Has(Habit.TypeAlong));
            if (guard.Choosing) input.typed = false;
            // The app's own windows are left out of what it reads, so there is nothing to cover.
            if (guard.Covering) guard.FrameCovered();
        }
        else if (guarding) { guard.ResetAside(); guarding = false; }

        Point tap;
        if (!blocked && !ball.Present)
        {
            int press = guard.FilterPress(now, dt, clicks, down, pointer, kind, scrolled, typed, dpi, true, out tap);
            if (press != 0) { input.press = Math.Min(press, 3); input.hasTapPoint = true; input.tapPoint = tap; }
            input.grab = (o.Reactions & ReactionFlags.DragYarn) != 0 && (dragging && !guard.Selecting || guard.HoldYarnActive);
        }
        else guard.FilterPress(now, dt, 0, false, pointer, kind, true, false, dpi, true, out tap);
        if (!blocked) input.scroll = f.Wheel;
        input.busy = (o.Reactions & ReactionFlags.BusySpin) != 0 && f.Is(Moment.Busy);
        if ((o.Reactions & ReactionFlags.VolumeCall) != 0 && f.Volume != 0 && now - volumeAt > .28) { input.volume = f.Volume; volumeAt = now; }

        if (swat != 0)
        {
            if (swatAt <= 0) swatAt = now + .08;
            if (input.press != 0 || input.grab || input.scroll != 0 || input.volume != 0 || input.demo != "") swat = 0;
            else if (now >= swatAt)
            {
                input.demo = swat == 1 ? "pawLeft" : swat == 2 ? "pawRight" : "pawBoth";
                swat = swat == 3 ? 0 : swat + 1;
                swatAt = now + .78;
            }
        }

        input.reset |= !ready;
        ready = true;
        shrink += ((f.Is(Moment.MenuOpen) ? .62 : 1) - shrink) * (1 - Math.Exp(-12 * dt));
        bool sleepy = o.Has(Habit.AllowSleep), bones = o.Has(Habit.ShowBones);
        var area = Rectangle.Empty;
        foreach (Screen s in Screen.AllScreens) area = area.IsEmpty ? s.Bounds : Rectangle.Union(area, s.Bounds);
        int side = Math.Max(140, Math.Min(1280, (int)Math.Ceiling(232 * scale * dpi)));

        DesktopCat.Pose pose;
        window.Prepare(side);
        stage.RenderFrame(window.Pixels, side, window.Painter, area, scale, dpi, (float)shrink, o.Character, bones, sleepy, false,
            o.IdleToy, o.Language, o.Theme, input, out pose);
        window.Show(pose.origin, fade);
        State = pose.state;

        Sound(pose, o, now, dt);

        bool celebrating = now < fireworksUntil;
        CharacterSpec spec = Characters.Get(o.Character);
        powers.Step(dt, celebrating ? PowerKind.Stars : Characters.EffectivePower(o.Character, o.Power), spec,
            (float)stage.PetScreenX, (float)stage.PetScreenY, scale * dpi * (float)Math.Max(.5, Math.Min(1.2, shrink)),
            celebrating ? "victoryDance" : pose.state, celebrating ? 3 : pose.hit, celebrating || pose.voice,
            stage.PawScreenX, stage.PawScreenY, fade, false, window.Handle, (float)music);

        PetLookOptions look = PetLookOptions.Create(o.Shading, o.Outline, -1, -1, o.Variant, o.Marks);
        StepCompanion(first, 1, ref o, look, side, area, scale, dpi, now, dt, pose, pointer);
        StepCompanion(second, 2, ref o, look, side, area, scale, dpi, now, dt, pose, pointer);

        bool pointing = StepPointer(ref o, ref f, pointer, dpi, now, kind, fullscreen);
        frames++;
        if (pose.state == "sleep" || fade < .02) return pointing ? 0 : 2;
        bool calm = (pose.state == "idle" || pose.state == "sit") && input.press == 0 && input.scroll == 0 && !input.grab
            && !ball.Moving && !powers.Active && !pointing && input.aside == PointF.Empty && music == 0;
        return calm ? 1 : 0;
    }

    void Glance(SquadMemberOverlay member)
    {
        input.socialTurn += member.LeadGlanceTurn; input.socialTilt += member.LeadGlanceTilt;
        input.socialSmile += member.LeadGlanceSmile; input.socialEar += member.LeadGlanceEar;
    }

    void StepCompanion(SquadMemberOverlay member, int slot, ref PetOptions o, PetLookOptions look, int side, Rectangle area, float scale, float dpi,
        double now, double dt, DesktopCat.Pose lead, Point pointer)
    {
        if (o.Squad <= slot) { member.Deactivate(); return; }
        member.StepAndRender(now, dt, MultiPetSquad.PickCompanionCoat(o.Character, slot), side, area, scale, dpi, (float)shrink, fade,
            o.Has(Habit.ShowBones), o.Has(Habit.AllowSleep), o.IdleToy, o.Language, o.Theme, false,
            stage.PetScreenX, stage.PetScreenY, lead.state, pointer, window.Handle, false, look, o.Squad);
    }

    // What is drawn at the pointer itself. Returns whether it moves by itself and needs every frame.
    bool StepPointer(ref PetOptions o, ref PetInput f, Point pointer, float dpi, double now, PointerKind? kind, bool fullscreen)
    {
        bool shown = kind.HasValue && !fullscreen, beam = shown && o.Toy == CursorToys.Laser && o.Has(Habit.LaserTrail);
        laser.Step(pointer, now, dpi, beam, false);
        wheelCue.Step(pointer, now, dpi, f.Wheel, f.SideWheel, false, o.Theme, o.Character, shown && o.Toy != CursorToys.Default, false);
        // Over text and while a button is down the prop would be in the way.
        toy.Step(pointer, dpi, o.Toy, o.Character, o.Marker, o.MarkerSize, shown && o.Toy != CursorToys.Default && kind != PointerKind.Text && (f.Buttons & 1) == 0);
        return beam || wheelCue.Active;
    }

    void Sound(DesktopCat.Pose pose, PetOptions o, double now, double dt)
    {
        effects.Tested.Clear();
        effects.Step(pose.state, now, Characters.Get(o.Character).VoiceCue, pose.hit, pose.voice);
        effects.StepSurface(o.Character, pose.state, stage.PetSpeed, dt, now, (o.Reactions & ReactionFlags.FootstepAudio) != 0);
        if (pose.state != soundState) { if (soundState != "") Cues = "-"; soundState = pose.state; }
        foreach (string name in effects.Tested) Cues += " " + name;
    }

    public short[] Clip(string name, out int rate, out int channels) { return effects.Samples(name, out rate, out channels); }

    PetLayer[] layers = GC.AllocateArray<PetLayer>(16, true);
    public nint Layers(out int count)
    {
        count = 0;
        foreach (LayeredWindow w in Native.Windows)
        {
            bool own = w.Name == ToyOverlay.Caption && toy.IsCustom;
            if (!w.Visible || w.Image == null && !own || w.Opacity == 0) continue;
            if (count == layers.Length) break;
            ref PetLayer l = ref layers[count++];
            l = new PetLayer { Id = w.Handle, X = w.Origin.X, Y = w.Origin.Y, Width = w.Size.Width, Height = w.Size.Height, Opacity = w.Opacity / 255.0, Changed = w.Changed ? 1 : 0 };
            l.Kind = own ? CustomImage : w.Name == "MyCursorPet Yarn Ball" ? Ball : 0;
            if (own) continue;
            l.Pixels = w.Image.Pixels;
            if (w.Image.Painter != null) { l.Commands = w.Image.Painter.Commands.Address; l.CommandCount = w.Image.Painter.Commands.Count; }
            if (w.Image.SparkCount > 0) { l.Sparks = Marshal.UnsafeAddrOfPinnedArrayElement(w.Image.Sparks, 0); l.SparkCount = w.Image.SparkCount; }
            w.Changed = false;
        }
        return Marshal.UnsafeAddrOfPinnedArrayElement(layers, 0);
    }
}

// The pet's own window: the surface part of DesktopCat.
internal sealed class PetWindow : NativeWindow
{
    IntPtr dc, dib, pixels;
    Bitmap bitmap;
    int side;

    public IntPtr Pixels { get { return pixels; } }
    public Graphics Painter { get { return bitmap.Painter; } }

    public PetWindow() { CreateHandle(new CreateParams { Caption = "MyCursorPet 3D Overlay" }); }

    public unsafe void Prepare(int want)
    {
        if (want == side) { NativeMemory.Clear((void*)pixels, (nuint)(side * side * 4)); return; }
        if (side != 0) { Native.DeleteObject(dib); Native.DeleteDC(dc); }
        side = want;
        dc = Native.CreateCompatibleDC(IntPtr.Zero);
        var info = new Native.Header { width = side, height = -side };
        dib = Native.CreateDIBSection(dc, ref info, 0, out pixels, IntPtr.Zero, 0);
        Native.SelectObject(dc, dib);
        bitmap = new Bitmap(side, side, side * 4, System.Drawing.Imaging.PixelFormat.Format32bppPArgb, pixels);
    }

    public void Show(Point origin, double opacity)
    {
        var size = new Size(side, side);
        var from = Point.Empty;
        var blend = new Native.Blend { opacity = (byte)Math.Round(255 * Math.Max(0, Math.Min(1, opacity))), alpha = 1 };
        Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref from, 0, ref blend, 2);
        Native.ShowWindow(Handle, 8);
    }
    public void Hide() { Native.ShowWindow(Handle, 0); }
}

// The chosen cursor toy. macOS has no public way to replace the pointer in other apps, so the toy hangs beside it instead.
internal sealed class ToyOverlay : NativeWindow
{
    public const string Caption = "MyCursorPet Cursor Toy";
    IntPtr dc, dib;
    Graphics painter;
    int side, drawn = -1, drawnCharacter, drawnMarker, drawnStep;

    public bool IsCustom { get; private set; }

    public ToyOverlay() { CreateHandle(new CreateParams { Caption = Caption }); }
    public void Hide() { Native.ShowWindow(Handle, 0); }

    public void Step(Point pointer, float dpi, int id, int character, int marker, int markerSize, bool shown)
    {
        if (!shown) { Hide(); return; }
        IsCustom = id == CursorToys.Custom;
        bool atTip = id == CursorToys.Laser || id == CursorToys.Dot || id == CursorToys.PawPrint;
        int want = (int)Math.Round((atTip ? 32 : 26) * dpi);
        if (want != side || drawn != id || drawnCharacter != character || drawnMarker != marker || drawnStep != markerSize)
        {
            if (side != 0) { Native.DeleteObject(dib); Native.DeleteDC(dc); }
            side = want; drawn = id; drawnCharacter = character; drawnMarker = marker; drawnStep = markerSize;
            dc = Native.CreateCompatibleDC(IntPtr.Zero);
            var info = new Native.Header { width = side, height = -side };
            IntPtr pixels;
            dib = Native.CreateDIBSection(dc, ref info, 0, out pixels, IntPtr.Zero, 0);
            Native.SelectObject(dc, dib);
            painter = new Bitmap(side, side, side * 4, System.Drawing.Imaging.PixelFormat.Format32bppPArgb, pixels).Painter;
            if (!IsCustom) CursorToys.DrawToyIcon(painter, new RectangleF(0, 0, side, side), id, character, false, null, true, marker, markerSize);
        }
        Place(pointer, dpi, atTip);
        Native.ShowWindow(Handle, 8);
    }

    void Place(Point pointer, float dpi, bool atTip)
    {
        LayeredWindow w = Native.Windows.Find(x => x.Handle == Handle);
        var origin = atTip ? new Point(pointer.X - side / 2, pointer.Y - side / 2) : new Point(pointer.X + (int)(11 * dpi), pointer.Y + (int)(13 * dpi));
        if (w.Image != null && w.Size.Width == side) { w.Origin = origin; return; } // the picture is the same, only moved
        var size = new Size(side, side);
        var from = Point.Empty;
        var blend = new Native.Blend { opacity = 255, alpha = 1 };
        Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref from, 0, ref blend, 2);
    }
}
