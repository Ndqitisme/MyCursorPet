using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Dedicated stage renderer for companion squad members:
// Evaluates Kitten physics/rest/foot-planting untouched, then layers stationary micro-social head/eye/ear expressions
// directly onto a local copy of Posture right before 3D rasterization (zero foot drift, zero rest/sleep clock resets!).
sealed class SquadStageRenderer : IDisposable
{
    readonly Kitten kitten = new Kitten();
    readonly DesktopCat.Pose poseBuf = new DesktopCat.Pose();
    Cat model;
    int density;
    Posture lastDrawnPose;

    public double PetScreenX { get; private set; }
    public double PetScreenY { get; private set; }
    public double CalmTime { get { return kitten.CalmTime; } }
    public double StillTime { get { return kitten.StillTime; } }
    public Posture BasePose { get { return kitten.pose; } }
    public Posture LastDrawnPose { get { return lastDrawnPose; } }
    public string State { get { return kitten.state; } }

    public void StepPhysics(
        Rectangle area,
        float scale,
        float dpi,
        float menuShrink,
        int coat,
        bool allowSleep,
        bool fastSleepSync,
        int idleToyMode,
        DesktopCat.Input input)
    {
        float unit = scale * dpi * Math.Max(0.5f, Math.Min(1.2f, menuShrink));
        var frame = new FrameInput
        {
            time = input.time,
            dt = input.dt,
            x = input.pointer.X - area.X,
            y = input.pointer.Y - area.Y,
            asideX = input.aside.X,
            asideY = input.aside.Y,
            width = area.Width,
            height = area.Height,
            unit = unit,
            dpi = dpi,
            press = input.press,
            scroll = input.scroll,
            volume = input.volume,
            toy = input.toy,
            idleToyMode = idleToyMode,
            coat = coat,
            grab = input.grab,
            busy = input.busy,
            reset = input.reset,
            fastRest = fastSleepSync,
            toyReaction = input.toyReaction,
            allowSleep = allowSleep,
            typed = input.typed,
            bongoOnType = input.bongoOnType,
            key = input.key,
            keyText = input.keyText,
            keyHeld = input.keyHeld,
            demo = input.demo,
            musicPeak = input.musicPeak,
            wearGlasses = input.wearGlasses,
            sweatDrop = input.sweatDrop,
            customBubble = input.customBubble,
            disabledReactions = input.disabledReactions,
            safeClickClearance = input.safeClickClearance
        };

        kitten.Step(frame);
        PetScreenX = area.X + kitten.x;
        PetScreenY = area.Y + kitten.y;
    }

    public Rectangle DrawCurrentFrame(
        IntPtr dibPixels,
        int side,
        Graphics bmpGraphics,
        Rectangle area,
        float scale,
        float dpi,
        float menuShrink,
        int coat,
        bool showBones,
        int langId,
        int theme,
        DesktopCat.Input input,
        double socialTurn,
        double socialNod,
        double socialTilt,
        double socialSmile,
        double socialHappy,
        double socialEarFold,
        double socialEarSpread,
        out DesktopCat.Pose pose)
    {
        float unit = scale * dpi * Math.Max(0.5f, Math.Min(1.2f, menuShrink));
        int need = unit > 1.85f ? 3 : 2;
        if (model == null || need != density)
        {
            if (model != null) model.Dispose();
            model = new Cat(need);
            density = need;
        }

        Posture drawPose = kitten.pose;
        bool canLayerSocial = kitten.state == "idle" || kitten.state == "sit";
        if (canLayerSocial &&
            (Math.Abs(socialTurn) > 1e-5 || Math.Abs(socialTilt) > 1e-5 ||
             Math.Abs(socialSmile) > 1e-5 || Math.Abs(socialEarFold) > 1e-5 ||
             Math.Abs(socialEarSpread) > 1e-5 || socialHappy > 1e-5))
        {
            drawPose.look.x = Ease.Bound(drawPose.look.x + socialTurn, -1.10, 1.10);
            drawPose.look.y = Ease.Bound(drawPose.look.y + socialNod, -0.45, 0.45);
            drawPose.look.z = Ease.Bound(drawPose.look.z + socialTilt, -0.42, 0.42);
            drawPose.gazeX = Ease.Bound(drawPose.gazeX + socialTurn * 1.15, -1.0, 1.0);
            drawPose.smile = Ease.Limit(drawPose.smile + socialSmile);
            if (socialHappy > drawPose.happy) drawPose.happy = Ease.Limit(socialHappy);
            if (drawPose.blush > 0.01) drawPose.blush = Ease.Limit(drawPose.blush + socialSmile * 0.24);
            drawPose.spark = Ease.Limit(drawPose.spark + socialSmile * 0.55);
            drawPose.earL += socialEarFold;
            drawPose.earR += socialEarFold;
            drawPose.spreadL += socialEarSpread;
            drawPose.spreadR += socialEarSpread;
        }
        lastDrawnPose = drawPose;

        int ox = (int)Math.Round(kitten.x - side * .5);
        int oy = (int)Math.Round(kitten.y - side * .725);
        float drawX = (float)(kitten.x - ox);
        float drawY = (float)(kitten.y - oy);

        Rectangle dirty = model.DrawDirect(
            dibPixels, side, side, bmpGraphics, drawX, drawY, unit,
            coat, drawPose, input.time, showBones, langId, theme, input.look);

        V grip = model.Grip;
        poseBuf.origin = new Point(area.X + ox, area.Y + oy);
        poseBuf.state = kitten.state;
        poseBuf.hit = kitten.hit;
        poseBuf.voice = kitten.voice;
        poseBuf.ball = kitten.ball
            ? (PointF?)new PointF(drawX + (float)(grip.x * unit), drawY + (float)((grip.y + 6) * unit))
            : null;
        pose = poseBuf;
        return dirty;
    }

    public void Dispose()
    {
        if (model != null)
        {
            model.Dispose();
            model = null;
        }
    }
}

// Shared lock-free VSync social micro-interaction scheduler for 2-pet & 3-pet squads:
// - Fires calm eye-contact / nod / ear-flick / double-take relay every 15..24s (~1.9s bell curve)
// - Fades out smoothly in <0.1s (0.070s) immediately whenever the lead pet moves or falls asleep
// - Never moves feet, never injects demos, never resets rest/sleep timers.
sealed class SquadSocialDirector
{
    public const double EpisodeDuration = 1.90;
    const double FastCancelSeconds = 0.070; // < 0.1s smooth fade-out contract
    static readonly double[] QuietIntervals = { 16.0, 19.6, 15.4, 22.8, 17.8, 23.5 };

    double lastFrameNow = double.NaN;
    double quietClock;
    double nextTriggerAt = QuietIntervals[0];
    double episodeElapsed;
    double fadeWeight;
    int cycleIdx = 1;
    int activeMode; // 0 = none, 2 = 2-pet glance & reply, 3 = 3-pet relay + double-take
    bool episodeRunning;
    bool episodeFadingOut;

    readonly double[] memberX = new double[3];
    readonly double[] memberY = new double[3];
    readonly double[] memberSeenAt = { -100.0, -100.0, -100.0 };
    readonly bool[] memberActive = new bool[3];
    readonly bool[] memberInRange = new bool[3];
    readonly bool[] memberSettled = new bool[3];

    public void Reset()
    {
        lastFrameNow = double.NaN;
        quietClock = 0.0;
        nextTriggerAt = QuietIntervals[0];
        cycleIdx = 1;
        episodeElapsed = 0.0;
        fadeWeight = 0.0;
        activeMode = 0;
        episodeRunning = false;
        episodeFadingOut = false;
        for (int i = 0; i < 3; i++)
        {
            memberSeenAt[i] = -100.0;
            memberActive[i] = false;
            memberInRange[i] = false;
            memberSettled[i] = false;
        }
    }

    public void NotifySlotDeactivated(int slot)
    {
        if (slot >= 1 && slot <= 2)
        {
            memberSeenAt[slot] = -100.0;
            memberActive[slot] = false;
            memberInRange[slot] = false;
            memberSettled[slot] = false;
            if (slot == 1)
            {
                episodeRunning = false;
                episodeFadingOut = false;
                fadeWeight = 0.0;
                quietClock = 0.0;
            }
            else if (activeMode == 3 && episodeRunning)
            {
                episodeRunning = false;
                episodeFadingOut = true;
            }
        }
    }

    public void ReportMember(int slot, double now, double sx, double sy, double distToLead, string memberState)
    {
        if (slot < 1 || slot > 2) return;
        memberX[slot] = sx;
        memberY[slot] = sy;
        memberSeenAt[slot] = now;
        memberActive[slot] = true;
        memberInRange[slot] = distToLead < 220.0;
        memberSettled[slot] = memberState == "idle" || memberState == "sit";
    }

    public void AdvanceOncePerFrame(double now, double dt, string leadState, int activeSquadCount)
    {
        if (!double.IsNaN(lastFrameNow))
        {
            if (Math.Abs(now - lastFrameNow) <= 1e-7) return;
            if (now < lastFrameNow - 0.20 || (now - lastFrameNow) > 8.0)
                Reset();
        }
        lastFrameNow = now;

        double stepDt = dt;
        if (stepDt < 0.001) stepDt = 0.001;
        else if (stepDt > 0.10) stepDt = 0.10;

        int wantMode = activeSquadCount >= 3 ? 3 : 2;
        bool leadQuietAwake = leadState == "idle" || leadState == "sit";
        bool slot1Ready = memberActive[1] && (now - memberSeenAt[1]) < 2.0 && memberInRange[1] && memberSettled[1];
        bool slot2Ready = wantMode < 3 || (memberActive[2] && (now - memberSeenAt[2]) < 2.0 && memberInRange[2] && memberSettled[2]);
        bool canRun = activeSquadCount >= 2 && leadQuietAwake && slot1Ready && slot2Ready;

        if (!canRun)
        {
            if (episodeRunning || episodeFadingOut)
            {
                episodeRunning = false;
                episodeFadingOut = true;
                fadeWeight -= stepDt / FastCancelSeconds;
                episodeElapsed += stepDt * 0.25;
                if (fadeWeight <= 0.0)
                {
                    fadeWeight = 0.0;
                    episodeFadingOut = false;
                    episodeElapsed = 0.0;
                    activeMode = 0;
                }
            }
            if (!leadQuietAwake)
            {
                // When lead sleeps or walks away, reset quiet scheduler accumulator so glances never fire right on wake
                quietClock = 0.0;
            }
            return;
        }

        if (episodeFadingOut)
        {
            fadeWeight -= stepDt / FastCancelSeconds;
            if (fadeWeight <= 0.0)
            {
                fadeWeight = 0.0;
                episodeFadingOut = false;
                episodeElapsed = 0.0;
                activeMode = 0;
            }
            return;
        }

        if (episodeRunning)
        {
            if (activeMode != wantMode)
            {
                episodeRunning = false;
                episodeFadingOut = true;
                return;
            }
            episodeElapsed += stepDt;
            if (episodeElapsed >= EpisodeDuration)
            {
                episodeRunning = false;
                episodeElapsed = 0.0;
                fadeWeight = 0.0;
                activeMode = 0;
            }
            return;
        }

        quietClock += stepDt;
        if (quietClock >= nextTriggerAt)
        {
            quietClock = 0.0;
            nextTriggerAt = QuietIntervals[cycleIdx % QuietIntervals.Length];
            cycleIdx++;
            activeMode = wantMode;
            episodeElapsed = 0.0;
            fadeWeight = 1.0;
            episodeRunning = true;
        }
    }

    static double ComputeComfortableHeadTurn(double currentWorldHeadYaw, double dirSign, double minTurn)
    {
        double goalYaw = dirSign * 0.56;
        double rawDelta = Ease.Delta(goalYaw - currentWorldHeadYaw);
        double signedMag = rawDelta * dirSign;
        if (signedMag < minTurn) signedMag = minTurn;
        else if (signedMag > 0.68) signedMag = 0.68;
        double turn = dirSign * signedMag;

        // Keep face within comfortable 3/4 viewer hemisphere so the pet never twists its head backward
        const double maxViewerYaw = 1.18;
        double projected = Ease.Delta(currentWorldHeadYaw + turn);
        if (dirSign > 0.0 && projected > maxViewerYaw && currentWorldHeadYaw < maxViewerYaw)
            turn = Math.Max(0.24, maxViewerYaw - currentWorldHeadYaw);
        else if (dirSign < 0.0 && projected < -maxViewerYaw && currentWorldHeadYaw > -maxViewerYaw)
            turn = Math.Min(-0.24, -maxViewerYaw - currentWorldHeadYaw);
        return turn;
    }

    public void EvaluateForSlot(
        int slot,
        double leadPetX,
        double currentWorldHeadYaw,
        out double memberTurn,
        out double memberNod,
        out double memberTilt,
        out double memberSmile,
        out double memberHappy,
        out double memberEarFold,
        out double memberEarSpread,
        out double leadTurn,
        out double leadTilt,
        out double leadSmile,
        out double leadEar)
    {
        memberTurn = memberNod = memberTilt = memberSmile = memberHappy = memberEarFold = memberEarSpread = 0.0;
        leadTurn = leadTilt = leadSmile = leadEar = 0.0;

        if ((!episodeRunning && !episodeFadingOut) || fadeWeight <= 1e-5 || activeMode < 2)
            return;

        double u = Ease.Limit(episodeElapsed / EpisodeDuration);
        double fade = fadeWeight;
        double dirToLead = (leadPetX >= memberX[slot]) ? 1.0 : -1.0;

        if (activeMode == 2)
        {
            if (slot == 1)
            {
                // 2-pet squad: Companion 1 tilts head, turns toward lead, flicks ears & smiles;
                // half a beat later (~0.35s, u ~= 0.184) lead pet glances back and smiles in reply!
                double w1 = Ease.Window(u, 0.00, 0.22, 0.64, 0.88) * fade;
                double baseTurn = ComputeComfortableHeadTurn(currentWorldHeadYaw, dirToLead, 0.36);
                double flick = Ease.Pulse(u, 0.26, 0.10) + 0.65 * Ease.Pulse(u, 0.44, 0.09);
                memberTurn = w1 * baseTurn;
                memberTilt = w1 * 0.22 * dirToLead;
                memberNod = w1 * 0.07 * Math.Sin(Math.PI * Ease.Limit(u / 0.88));
                memberSmile = w1 * 0.64;
                memberHappy = w1 * 0.50;
                memberEarFold = w1 * (-0.08 + 0.20 * flick);
                memberEarSpread = w1 * (0.09 + 0.08 * flick);

                double wLead = Ease.Window(u, 0.184, 0.40, 0.76, 1.00) * fade;
                double leadDirToM1 = (memberX[1] <= leadPetX) ? -1.0 : 1.0;
                double leadFlick = Ease.Pulse(u, 0.48, 0.11);
                leadTurn = wLead * 0.42 * leadDirToM1;
                leadTilt = wLead * 0.16 * leadDirToM1;
                leadSmile = wLead * 0.65;
                leadEar = wLead * (0.14 + 0.12 * leadFlick);
            }
            return;
        }

        // 3-pet squad ("message-passing chain" + comical double-take):
        // Phase 0.00..0.48: Pet 1 leans & tilts toward Lead
        // Phase 0.24..0.72: Lead glances across toward Pet 2
        // Phase 0.42..0.62: Pet 2 mistakenly looks the WRONG way first, then
        // Phase 0.64..1.00: Pet 2 snaps back in a double-take with squinty happy eyes & perked ears!
        if (slot == 1)
        {
            double w1 = Ease.Window(u, 0.00, 0.14, 0.34, 0.48) * fade;
            double baseTurn1 = ComputeComfortableHeadTurn(currentWorldHeadYaw, dirToLead, 0.36);
            double flick1 = Ease.Pulse(u, 0.20, 0.09);
            memberTurn = w1 * baseTurn1;
            memberTilt = w1 * 0.24 * dirToLead;
            memberNod = w1 * 0.08;
            memberSmile = w1 * 0.58;
            memberHappy = w1 * 0.42;
            memberEarFold = w1 * (-0.09 + 0.18 * flick1);
            memberEarSpread = w1 * (0.09 + 0.07 * flick1);

            // Emit LeadGlance* on slot 1 only (slot 2 emits 0) so both additive & max-picking integrators get exact signal
            double wLead = Ease.Window(u, 0.24, 0.37, 0.59, 0.72) * fade;
            double leadDirToM2 = (memberX[2] >= leadPetX) ? 1.0 : -1.0;
            double leadFlick = Ease.Pulse(u, 0.45, 0.10);
            leadTurn = wLead * 0.44 * leadDirToM2;
            leadTilt = wLead * 0.17 * leadDirToM2;
            leadSmile = wLead * 0.62;
            leadEar = wLead * (0.14 + 0.10 * leadFlick);
        }
        else if (slot == 2)
        {
            double wWrong = Ease.Window(u, 0.42, 0.48, 0.56, 0.62) * fade;
            double wTake = Ease.Window(u, 0.635, 0.73, 0.88, 1.00) * fade;
            if (wWrong > 0.0)
            {
                double wrongDir = -dirToLead;
                double wrongTurn = ComputeComfortableHeadTurn(currentWorldHeadYaw, wrongDir, 0.34);
                memberTurn = wWrong * wrongTurn;
                memberTilt = wWrong * 0.14 * wrongDir;
                memberNod = wWrong * 0.03;
                memberEarFold = wWrong * 0.10;
                memberEarSpread = wWrong * 0.07;
            }
            else if (wTake > 0.0)
            {
                double rightTurn = ComputeComfortableHeadTurn(currentWorldHeadYaw, dirToLead, 0.38);
                double snapOvershoot = 1.0 + 0.16 * Ease.Pulse(u, 0.72, 0.06);
                double startlePop = Ease.Pulse(u, 0.69, 0.05) * fade;
                memberTurn = wTake * rightTurn * snapOvershoot;
                memberTilt = wTake * 0.24 * dirToLead;
                memberNod = -0.09 * startlePop + 0.06 * wTake;
                memberSmile = wTake * 0.86;
                memberHappy = wTake * 0.86; // Squinty-eyed beaming grin (^ ^)
                memberEarFold = -0.15 * wTake - 0.05 * startlePop; // Perked alert forward ears
                memberEarSpread = 0.14 * wTake;
            }
        }
    }
}

// Stage 3 (Item 18): Multi-Pet Squad (up to 3 simultaneous 3D pets on desktop with calm social micro-interactions!)
// Hosted cleanly on DesktopCat's existing VSync render thread — zero extra threads, zero handle leaks, full WM_NCDESTROY recovery.
sealed class SquadMemberOverlay : NativeWindow, IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Header { public int size, width, height; public short planes, depth; public int format, length, x, y, used, important; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Blend { public byte op, flags, opacity, alpha; }

    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Header info, uint usage, out IntPtr pixels, IntPtr file, int offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref Point at, ref Size size, IntPtr src, ref Point from, uint key, ref Blend b, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    const int WM_NCDESTROY = 0x0082;
    const uint WM_CLOSE = 0x0010;

    static readonly SquadSocialDirector SharedSocial = new SquadSocialDirector();

    SquadStageRenderer stage;
    readonly DesktopCat.Input localInput = new DesktopCat.Input();
    readonly int slotIndex; // 1 or 2

    IntPtr dc, dib, bits, prevObj;
    Bitmap bitmap;
    Graphics bmpGraphics;
    int side;
    int ownerThreadId;
    Rectangle prevDirty = Rectangle.Empty;
    Point lastOrigin;
    Size lastSize;
    byte lastOpacity = 255;
    bool visible, ready, lastCapHide, affinityApplied, justShown;
    volatile bool disposed;

    double orbitPhase;
    double leadSleepHold;
    string lastLeadMirror = "";
    string pendingMirror = "";
    double mirrorAt;
    string lastPoseState = "idle";

    double leadGlanceTurn, leadGlanceTilt, leadGlanceSmile, leadGlanceEar;
    double memberGlanceTurn, memberGlanceTilt, memberGlanceSmile, memberGlanceEar;

    public bool Active { get { return visible; } }
    public double LeadGlanceTurn { get { return leadGlanceTurn; } }
    public double LeadGlanceTilt { get { return leadGlanceTilt; } }
    public double LeadGlanceSmile { get { return leadGlanceSmile; } }
    public double LeadGlanceEar { get { return leadGlanceEar; } }

    public double MemberGlanceTurn { get { return memberGlanceTurn; } }
    public double MemberGlanceTilt { get { return memberGlanceTilt; } }
    public double MemberGlanceSmile { get { return memberGlanceSmile; } }
    public double MemberGlanceEar { get { return memberGlanceEar; } }

    internal Posture LastBasePose { get { return stage != null ? stage.BasePose : default(Posture); } }
    internal Posture LastDrawnPose { get { return stage != null ? stage.LastDrawnPose : default(Posture); } }
    internal double CalmTime { get { return stage != null ? stage.CalmTime : 0.0; } }
    internal Bitmap SurfaceBitmap { get { return bitmap; } }

    public void CoverIn(SpaceGuard guard) { if (visible) guard.Cover(Handle, dc, lastOrigin); }

    public bool ConsumeJustShown()
    {
        bool v = justShown;
        justShown = false;
        return v;
    }

    public string PendingLeadEcho { get; private set; }
    public string LastState { get { return lastPoseState; } }

    public string ConsumeLeadEcho()
    {
        string e = PendingLeadEcho;
        PendingLeadEcho = null;
        return e;
    }

    public SquadMemberOverlay(int slot)
    {
        slotIndex = slot;
        orbitPhase = slot == 1 ? 2.55 : -0.58;
    }

    void ClearGlanceOutputs()
    {
        leadGlanceTurn = leadGlanceTilt = leadGlanceSmile = leadGlanceEar = 0.0;
        memberGlanceTurn = memberGlanceTilt = memberGlanceSmile = memberGlanceEar = 0.0;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCDESTROY)
        {
            visible = false;
            affinityApplied = false;
            ReleaseSurface();
        }
        if (DesktopSense.HandleLayeredWndProc(ref m, Handle, true, null)) return;
        base.WndProc(ref m);
    }

    void EnsureWindow()
    {
        if (Handle != IntPtr.Zero) return;
        ownerThreadId = Thread.CurrentThread.ManagedThreadId;
        affinityApplied = false;
        visible = false;
        CreateHandle(new CreateParams
        {
            Caption = "MyCursorPet Squad " + slotIndex,
            Style = unchecked((int)0x80000000),
            ExStyle = 0x80000 | 0x20 | 0x8 | 0x80 | 0x08000000
        });
        DesktopSense.HardenLayeredHwnd(Handle);
    }

    bool EnsureSurface(int wantSide)
    {
        if (wantSide <= 0) return false;
        if (wantSide == side && dc != IntPtr.Zero && bits != IntPtr.Zero && bmpGraphics != null) return true;
        ReleaseSurface();
        IntPtr newDc = CreateCompatibleDC(IntPtr.Zero);
        if (newDc == IntPtr.Zero) return false;
        var hdr = new Header { size = 40, width = wantSide, height = -wantSide, planes = 1, depth = 32 };
        IntPtr newBits;
        IntPtr newDib = CreateDIBSection(newDc, ref hdr, 0, out newBits, IntPtr.Zero, 0);
        if (newDib == IntPtr.Zero || newBits == IntPtr.Zero)
        {
            if (newDib != IntPtr.Zero) DeleteObject(newDib);
            DeleteDC(newDc);
            return false;
        }
        IntPtr old = SelectObject(newDc, newDib);
        try
        {
            bitmap = new Bitmap(wantSide, wantSide, wantSide * 4, PixelFormat.Format32bppPArgb, newBits);
            bmpGraphics = Graphics.FromImage(bitmap);
            bmpGraphics.SmoothingMode = SmoothingMode.AntiAlias;
            bmpGraphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
            bmpGraphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            dc = newDc; dib = newDib; bits = newBits; prevObj = old; side = wantSide;
            prevDirty = Rectangle.Empty;
            return true;
        }
        catch (Exception)
        {
            if (bmpGraphics != null) { bmpGraphics.Dispose(); bmpGraphics = null; }
            if (bitmap != null) { bitmap.Dispose(); bitmap = null; }
            SelectObject(newDc, old);
            DeleteObject(newDib);
            DeleteDC(newDc);
            return false;
        }
    }

    static unsafe void ClearRect(IntPtr pxBits, int s, Rectangle dirty)
    {
        if (pxBits == IntPtr.Zero || s <= 0 || dirty.IsEmpty) return;
        int x0 = Math.Max(0, dirty.Left), y0 = Math.Max(0, dirty.Top);
        int x1 = Math.Min(s - 1, dirty.Right - 1), y1 = Math.Min(s - 1, dirty.Bottom - 1);
        if (x0 > x1 || y0 > y1) return;
        int span = x1 - x0 + 1;
        int* basePtr = (int*)pxBits;
        for (int y = y0; y <= y1; y++)
        {
            int* p = basePtr + y * s + x0;
            int n = span;
            while (n-- > 0) *p++ = 0;
        }
    }

    void ReleaseSurface()
    {
        if (bmpGraphics != null) { bmpGraphics.Dispose(); bmpGraphics = null; }
        if (bitmap != null) { bitmap.Dispose(); bitmap = null; }
        if (dc != IntPtr.Zero)
        {
            SelectObject(dc, prevObj);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            DeleteDC(dc);
            dc = IntPtr.Zero; dib = IntPtr.Zero; bits = IntPtr.Zero; prevObj = IntPtr.Zero;
        }
        side = 0;
        prevDirty = Rectangle.Empty;
    }

    public void HideOverlay()
    {
        if (visible && Handle != IntPtr.Zero) { ShowWindow(Handle, 0); visible = false; }
        pendingMirror = "";
        PendingLeadEcho = null;
        ClearGlanceOutputs();
    }

    public void SetCaptureHide(bool hide)
    {
        if (visible && Handle != IntPtr.Zero && (!affinityApplied || hide != lastCapHide))
        {
            lastCapHide = hide;
            affinityApplied = true;
            try
            {
                if (SetWindowDisplayAffinity(Handle, hide ? 0x11u : 0x00u) && dc != IntPtr.Zero && lastSize.Width > 0 && lastSize.Height > 0)
                {
                    var origin = lastOrigin;
                    var sz = lastSize;
                    var srcPt = Point.Empty;
                    var blend = new Blend { opacity = lastOpacity, alpha = 1 };
                    if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref sz, dc, ref srcPt, 0, ref blend, 2))
                    {
                        ShowWindow(Handle, 0);
                        visible = false;
                    }
                }
            }
            catch (Exception) { }
        }
        else if (!visible)
        {
            lastCapHide = hide;
            affinityApplied = false;
        }
    }

    // Full deactivation when user switches squadCount back down (releases DIB + 3D Cat buffers cleanly!)
    public void Deactivate()
    {
        HideOverlay();
        ReleaseSurface();
        if (stage != null) { stage.Dispose(); stage = null; }
        ready = false;
        leadSleepHold = 0.0;
        lastLeadMirror = "";
        pendingMirror = "";
        mirrorAt = 0;
        PendingLeadEcho = null;
        lastPoseState = "idle";
        ClearGlanceOutputs();
        SharedSocial.NotifySlotDeactivated(slotIndex);
    }

    public void RaiseTopMost()
    {
        if (visible && Handle != IntPtr.Zero)
            SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x041B);
    }

    public void RaiseBehind(IntPtr leadHwnd)
    {
        if (visible && Handle != IntPtr.Zero && leadHwnd != IntPtr.Zero)
        {
            if (!DesktopSense.IsWindowTopMost(Handle))
                SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x041B);
            SetWindowPos(Handle, leadHwnd, 0, 0, 0, 0, 0x041B);
        }
    }

    // Companion AI: follows primary pet at playful social spacing, settles quietly beside lead when resting
    // (exchanging stationary micro-glances / double-take relays instead of noisy full-body acrobatics),
    // mirrors intentional lead showcases (victoryDance/backflip/heroHover/bongoPaws), and syncs sleep!
    public void StepAndRender(
        double now, double dt, int coatId, int wantSide, Rectangle area,
        float scale, float dpi, float menuShrink, double fadeAlpha,
        bool showBones, bool allowSleep, int idleToyMode, int lang, int theme,
        bool hideFromCapture, double leadPetX, double leadPetY, string leadState,
        Point cursorPt, IntPtr leadHwnd, bool headlessTest,
        PetLookOptions look = default(PetLookOptions),
        int activeSquadCount = 2)
    {
        if (disposed || fadeAlpha < 0.02) { HideOverlay(); return; }
        if (!headlessTest)
        {
            EnsureWindow();
            if (Handle == IntPtr.Zero) return;
        }
        if (stage == null) stage = new SquadStageRenderer();
        if (!EnsureSurface(wantSide)) return;

        double restAng = slotIndex == 1 ? 2.55 : -0.58;
        bool leadCalm = leadState == "idle" || leadState == "sit" || leadState == "sleep";
        if (!ready)
        {
            if (leadCalm) orbitPhase = restAng;
            if (slotIndex == 1) SharedSocial.Reset();
            leadSleepHold = 0.0;
            lastLeadMirror = "";
            pendingMirror = "";
            PendingLeadEcho = null;
            ClearGlanceOutputs();
        }
        else if (!leadCalm)
        {
            orbitPhase += dt * (slotIndex == 1 ? 0.35 : 0.28);
        }
        else
        {
            // Gently settle to tidy left/right side spots beside the resting lead pet and lock cleanly so feet stay planted
            double diff = Math.Atan2(Math.Sin(restAng - orbitPhase), Math.Cos(restAng - orbitPhase));
            if (Math.Abs(diff) < 0.002) orbitPhase = restAng;
            else orbitPhase += diff * Math.Min(1.0, dt * 1.8);
        }

        double offDist = (slotIndex == 1 ? 84.0 : 122.0) * scale * dpi;
        int tx = (int)Math.Round(leadPetX + Math.Cos(orbitPhase) * offDist);
        int ty = (int)Math.Round(leadPetY + Math.Sin(orbitPhase) * offDist * 0.42);
        tx = Math.Max(area.Left + 40, Math.Min(area.Right - 40, tx));
        ty = Math.Max(area.Top + 40, Math.Min(area.Bottom - 40, ty));

        localInput.pointer = new Point(tx, ty);
        localInput.time = now;
        localInput.dt = dt;
        localInput.toy = CursorToys.Default;
        localInput.toyReaction = true;
        localInput.press = 0;
        localInput.scroll = 0;
        localInput.volume = 0;
        localInput.grab = false;
        localInput.busy = false;
        localInput.typed = false;
        localInput.reset = !ready;
        localInput.demo = "";
        localInput.disabledReactions = ReactionFlags.IdleQuirks;
        localInput.look = look;

        if (ready)
        {
            double dx0 = stage.PetScreenX - leadPetX;
            double dy0 = stage.PetScreenY - leadPetY;
            double dist0 = Math.Sqrt(dx0 * dx0 + dy0 * dy0);
            bool isMirrorState = leadState == "victoryDance" || leadState == "backflip" ||
                                 leadState == "heroHover" || leadState == "bongoPaws";
            if (isMirrorState && leadState != lastLeadMirror && dist0 < 260.0)
            {
                lastLeadMirror = leadState;
                pendingMirror = leadState;
                mirrorAt = now + slotIndex * 0.14;
            }
            else if (!isMirrorState)
            {
                lastLeadMirror = "";
            }

            if (!string.IsNullOrEmpty(pendingMirror) && (leadState == "sleep" || now > mirrorAt + 0.8))
                pendingMirror = "";

            if (!string.IsNullOrEmpty(pendingMirror) && now >= mirrorAt)
            {
                localInput.demo = pendingMirror;
                pendingMirror = "";
            }

            if (leadState == "sleep" && dist0 < 220.0)
                leadSleepHold += dt;
            else
                leadSleepHold = 0.0;
        }

        ready = true;
        bool syncSleepNow = allowSleep && leadState == "sleep" && leadSleepHold >= slotIndex * 0.35;
        bool companionAllowSleep = allowSleep && (leadState == "sleep" || leadState == "lieDown");
        stage.StepPhysics(area, scale * 0.92f, dpi, menuShrink, coatId, companionAllowSleep, syncSleepNow, IdleToys.None, localInput);

        double dxLead = stage.PetScreenX - leadPetX;
        double dyLead = stage.PetScreenY - leadPetY;
        double distToLead = Math.Sqrt(dxLead * dxLead + dyLead * dyLead);

        int effSquadCount = activeSquadCount < 2 ? 2 : (activeSquadCount > 3 ? 3 : activeSquadCount);
        SharedSocial.ReportMember(slotIndex, now, stage.PetScreenX, stage.PetScreenY, distToLead, stage.State);
        SharedSocial.AdvanceOncePerFrame(now, dt, leadState, effSquadCount);

        Posture baseP = stage.BasePose;
        double worldHeadYaw = Ease.Delta(baseP.yaw + baseP.look.x);
        double sTurn, sNod, sTilt, sSmile, sHappy, sEarFold, sEarSpread;
        SharedSocial.EvaluateForSlot(
            slotIndex, leadPetX, worldHeadYaw,
            out sTurn, out sNod, out sTilt, out sSmile, out sHappy, out sEarFold, out sEarSpread,
            out leadGlanceTurn, out leadGlanceTilt, out leadGlanceSmile, out leadGlanceEar);

        if (leadState == "sleep" || stage.State == "sleep")
        {
            sTurn = sNod = sTilt = sSmile = sHappy = sEarFold = sEarSpread = 0.0;
            leadGlanceTurn = leadGlanceTilt = leadGlanceSmile = leadGlanceEar = 0.0;
        }

        memberGlanceTurn = sTurn;
        memberGlanceTilt = sTilt;
        memberGlanceSmile = sSmile;
        memberGlanceEar = Math.Abs(sEarFold) + sEarSpread;

        DesktopSense.FlushGdi();
        ClearRect(bits, side, prevDirty);
        DesktopCat.Pose pose;
        prevDirty = stage.DrawCurrentFrame(
            bits, side, bmpGraphics, area, scale * 0.92f, dpi, menuShrink,
            coatId, showBones, lang, theme, localInput,
            sTurn, sNod, sTilt, sSmile, sHappy, sEarFold, sEarSpread,
            out pose);
        lastPoseState = pose != null ? pose.state : "idle";
        bmpGraphics.Flush(FlushIntention.Sync);
        DesktopSense.FlushGdi();

        if (headlessTest) return;

        var sz = new Size(side, side);
        var srcPt = Point.Empty;
        byte op = (byte)Math.Round(255.0 * Math.Max(0.0, Math.Min(1.0, fadeAlpha)));
        var blend = new Blend { opacity = op, alpha = 1 };
        if (UpdateLayeredWindow(Handle, IntPtr.Zero, ref pose.origin, ref sz, dc, ref srcPt, 0, ref blend, 2))
        {
            lastOrigin = pose.origin;
            lastSize = sz;
            lastOpacity = op;
            if (!visible)
            {
                ShowWindow(Handle, 8);
                visible = true;
                justShown = true;
                RaiseBehind(leadHwnd);
            }
            if (!affinityApplied || hideFromCapture != lastCapHide)
            {
                lastCapHide = hideFromCapture;
                affinityApplied = true;
                try
                {
                    if (SetWindowDisplayAffinity(Handle, hideFromCapture ? 0x11u : 0x00u))
                        UpdateLayeredWindow(Handle, IntPtr.Zero, ref pose.origin, ref sz, dc, ref srcPt, 0, ref blend, 2);
                }
                catch (Exception) { }
            }
        }
        else if (visible)
        {
            ShowWindow(Handle, 0);
            visible = false;
        }
    }

    public bool HasRenderedPixels()
    {
        return !prevDirty.IsEmpty && prevDirty.Width >= 8 && prevDirty.Height >= 8;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        HideOverlay();
        ReleaseSurface();
        if (stage != null) { stage.Dispose(); stage = null; }
        SharedSocial.NotifySlotDeactivated(slotIndex);
        IntPtr h = Handle;
        if (h != IntPtr.Zero)
        {
            if (ownerThreadId == 0 || Thread.CurrentThread.ManagedThreadId == ownerThreadId)
                DestroyHandle();
            else
                PostMessage(h, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }
    }
}

static class MultiPetSquad
{
    public static int PickCompanionCoat(int primaryCoat, int slot)
    {
        // Smart thematic pairing!
        if (primaryCoat == Characters.Snowball) return slot == 1 ? Characters.Max : Characters.Gidget;
        if (primaryCoat == Characters.Chiikawa) return slot == 1 ? Characters.Hachiware : Characters.Usagi;
        if (primaryCoat == Characters.Voltpaw) return slot == 1 ? Characters.Emberfox : Characters.Frostbun;
        if (primaryCoat == Characters.Tideguin) return slot == 1 ? Characters.Galewolf : Characters.Prismbara;
        if (primaryCoat == Characters.Bloompan) return slot == 1 ? Characters.Solalion : Characters.Pulsechip;
        if (primaryCoat == Characters.Galewolf) return slot == 1 ? Characters.Tideguin : Characters.Voltpaw;
        if (primaryCoat == Characters.Solalion) return slot == 1 ? Characters.Emberfox : Characters.Bloompan;
        if (primaryCoat == Characters.Pulsechip) return slot == 1 ? Characters.Voltpaw : Characters.Novahound;
        if (primaryCoat == Characters.Prismbara) return slot == 1 ? Characters.Frostbun : Characters.Tideguin;
        if (primaryCoat == Characters.RedPanda) return slot == 1 ? Characters.RedFox : Characters.Capybara;
        if (primaryCoat == Characters.CoralCrab) return slot == 1 ? Characters.Penguin : Characters.Capybara;
        if (primaryCoat == Characters.RedFox) return slot == 1 ? Characters.RedPanda : Characters.GoldenDog;
        if (primaryCoat == Characters.Capybara) return slot == 1 ? Characters.RedPanda : Characters.Penguin;
        if (primaryCoat == Characters.Penguin) return slot == 1 ? Characters.Capybara : Characters.CoralCrab;
        if (primaryCoat == Characters.GoldenDog) return slot == 1 ? Characters.RedFox : Characters.Capybara;
        int group = Characters.GroupOf(primaryCoat);
        int[] members = Characters.GroupMembers[group];
        int idx = Array.IndexOf(members, primaryCoat);
        if (idx < 0) idx = 0;
        return members[(idx + slot) % members.Length];
    }

    static int[] CaptureArgbSnapshot(Bitmap bmp, int side)
    {
        int[] copy = new int[side * side];
        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, side, side), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            Marshal.Copy(bd.Scan0, copy, 0, copy.Length);
        }
        finally
        {
            bmp.UnlockBits(bd);
        }
        return copy;
    }

    static double FootDistance(Posture a, Posture b)
    {
        return (a.fl - b.fl).Length + (a.fr - b.fr).Length + (a.bl - b.bl).Length + (a.br - b.br).Length;
    }

    public static void RunSelfTest()
    {
        var area = new Rectangle(0, 0, 1280, 720);
        using (var m1 = new SquadMemberOverlay(1))
        using (var m2 = new SquadMemberOverlay(2))
        {
            int c1 = PickCompanionCoat(Characters.Snowball, 1);
            int c2 = PickCompanionCoat(Characters.Snowball, 2);
            if (c1 != Characters.Max || c2 != Characters.Gidget)
                throw new InvalidDataException("Squad pairing mismatch");
            if (PickCompanionCoat(Characters.RedPanda, 1) != Characters.RedFox ||
                PickCompanionCoat(Characters.RedPanda, 2) != Characters.Capybara ||
                PickCompanionCoat(Characters.CoralCrab, 1) != Characters.Penguin ||
                PickCompanionCoat(Characters.CoralCrab, 2) != Characters.Capybara)
                throw new InvalidDataException("Wild squad pairing mismatch");
            if (PickCompanionCoat(Characters.Tideguin, 1) != Characters.Galewolf ||
                PickCompanionCoat(Characters.Tideguin, 2) != Characters.Prismbara ||
                PickCompanionCoat(Characters.Novahound, 1) != Characters.Tideguin ||
                !Characters.IsHero(PickCompanionCoat(Characters.Duskclaw, 2)))
                throw new InvalidDataException("Expanded Hero squad pairing mismatch");

            for (int f = 0; f < 4; f++)
            {
                m1.StepAndRender(f * 0.032, 0.032, c1, 240, area, 1f, 1f, 1f, 1.0, false, true, 0, 0, 0, false, 640, 360, "idle", new Point(640, 360), IntPtr.Zero, true);
                m2.StepAndRender(f * 0.032, 0.032, c2, 240, area, 1f, 1f, 1f, 1.0, false, true, 0, 0, 0, false, 640, 360, "idle", new Point(640, 360), IntPtr.Zero, true);
            }
            if (!m1.HasRenderedPixels() || !m2.HasRenderedPixels())
                throw new InvalidDataException("Multi-pet squad rendered empty frames");

            // 1. Verify staggered squad mirroring of intentional "victoryDance" showcase
            bool mirrored = false;
            double tNow = 0.2;
            for (int f = 0; f < 16; f++)
            {
                tNow += 0.032;
                m1.StepAndRender(tNow, 0.032, c1, 240, area, 1f, 1f, 1f, 1.0, false, true, 0, 0, 0, false, 640, 360, "victoryDance", new Point(640, 360), IntPtr.Zero, true);
                if (m1.LastState == "victoryDance") { mirrored = true; break; }
            }
            if (!mirrored)
                throw new InvalidDataException("Multi-pet squad failed to mirror victoryDance (last=" + m1.LastState + ")");

            // 2. Verify 2-pet calm social micro-interaction (activeSquadCount == 2):
            //    - Zero noisy full-body acrobatics while lead is sitting/reading
            //    - Pet 1 turns & tilts toward lead first, ~0.35s later LeadGlance* replies smoothly
            //    - Zero foot movement and continuous CalmTime accumulation (never resets rest/sleep timer!)
            //    - Cancels smoothly to 0 in <0.1s as soon as lead moves!
            m1.Deactivate();
            m2.Deactivate();
            const double dt = 0.02;
            double t2 = 100.0;
            double m1FirstTurnAt = -1.0;
            double leadReplyFirstAt = -1.0;
            double peakM1Turn = 0.0, peakLeadReplyTurn = 0.0, peakLeadSmile = 0.0, peakLeadEar = 0.0;
            double prevCalm = 0.0;
            Posture settledFeet = default(Posture);
            bool capturedFeet = false;

            for (int step = 0; step < 960; step++) // 19.2 seconds across first 16.0s quiet interval + 1.9s episode
            {
                t2 += dt;
                m1.StepAndRender(t2, dt, c1, 240, area, 1f, 1f, 1f, 1.0, false, false, 0, 0, 0, false, 640, 360, "sit", new Point(640, 360), IntPtr.Zero, true, PetLookOptions.Default, 2);
                string st = m1.LastState;
                if (st == "backflip" || st == "pounce" || st == "bellyFlop" || st == "victoryDance" || st == "heroHover" || st == "waveHello")
                    throw new InvalidDataException("2-pet squad fired noisy acrobatics '" + st + "' during calm reading!");
                if (m1.ConsumeLeadEcho() != null)
                    throw new InvalidDataException("2-pet squad emitted demo echo that would reset lead rest timer");

                if (step > 40)
                {
                    if (m1.CalmTime + 1e-6 < prevCalm)
                        throw new InvalidDataException("2-pet social glance reset companion CalmTime!");
                    prevCalm = m1.CalmTime;
                }

                if (Math.Abs(m1.MemberGlanceTurn) > 0.04)
                {
                    if (!capturedFeet) { settledFeet = m1.LastDrawnPose; capturedFeet = true; }
                    else if (FootDistance(settledFeet, m1.LastDrawnPose) > 1e-4)
                        throw new InvalidDataException("2-pet social glance shifted planted feet!");
                    if (m1FirstTurnAt < 0.0) m1FirstTurnAt = t2;
                    if (Math.Abs(m1.MemberGlanceTurn) > Math.Abs(peakM1Turn)) peakM1Turn = m1.MemberGlanceTurn;
                }
                if (Math.Abs(m1.LeadGlanceTurn) > 0.04)
                {
                    if (leadReplyFirstAt < 0.0) leadReplyFirstAt = t2;
                    if (Math.Abs(m1.LeadGlanceTurn) > Math.Abs(peakLeadReplyTurn)) peakLeadReplyTurn = m1.LeadGlanceTurn;
                    if (m1.LeadGlanceSmile > peakLeadSmile) peakLeadSmile = m1.LeadGlanceSmile;
                    if (m1.LeadGlanceEar > peakLeadEar) peakLeadEar = m1.LeadGlanceEar;
                }
            }
            if (!m1.HasRenderedPixels())
                throw new InvalidDataException("2-pet social glance rendered empty frame");
            if (m1FirstTurnAt < 0.0 || leadReplyFirstAt < 0.0)
                throw new InvalidDataException("2-pet social glance failed to trigger within 15..24s window");
            double replyLag = leadReplyFirstAt - m1FirstTurnAt;
            if (replyLag < 0.20 || replyLag > 0.60)
                throw new InvalidDataException("2-pet lead glance reply lag out of ~0.35s range: " + replyLag);
            if (peakM1Turn <= 0.15 || peakLeadReplyTurn >= -0.15 || peakLeadSmile < 0.40 || peakLeadEar < 0.10)
                throw new InvalidDataException("2-pet glance direction/amplitude invalid (m1=" + peakM1Turn + ", lead=" + peakLeadReplyTurn + ")");

            // Verify < 0.1s fast smooth cancel when lead starts moving mid-episode
            m1.Deactivate();
            t2 = 200.0;
            bool midEpisode = false;
            for (int step = 0; step < 900; step++)
            {
                t2 += dt;
                m1.StepAndRender(t2, dt, c1, 240, area, 1f, 1f, 1f, 1.0, false, false, 0, 0, 0, false, 640, 360, "idle", new Point(640, 360), IntPtr.Zero, true, PetLookOptions.Default, 2);
                if (Math.Abs(m1.MemberGlanceTurn) > 0.22 && Math.Abs(m1.LeadGlanceTurn) > 0.15) { midEpisode = true; break; }
            }
            if (!midEpisode)
                throw new InvalidDataException("Failed to reach mid-episode for <0.1s cancel check");
            for (int cStep = 0; cStep < 5; cStep++) // 5 * 0.02s = 0.10s
            {
                t2 += dt;
                m1.StepAndRender(t2, dt, c1, 240, area, 1f, 1f, 1f, 1.0, false, false, 0, 0, 0, false, 700 + cStep * 18, 360, "run", new Point(760, 360), IntPtr.Zero, true, PetLookOptions.Default, 2);
            }
            if (Math.Abs(m1.MemberGlanceTurn) > 1e-4 || Math.Abs(m1.LeadGlanceTurn) > 1e-4)
                throw new InvalidDataException("Social glance failed to fade out cleanly within <0.1s on lead movement");

            // 3. Verify 3-pet squad ("message-passing chain" + comical double-take, activeSquadCount == 3):
            //    Pet 1 leans to Lead -> Lead glances toward Pet 2 -> Pet 2 looks WRONG way first then snaps back (sign flip!) with happy squint & perked ears!
            m1.Deactivate();
            m2.Deactivate();
            double t3 = 300.0;
            double p1PeakAt = -1.0, leadPeakAt = -1.0, p2WrongPeakAt = -1.0, p2TakePeakAt = -1.0;
            double p1Max = 0.0, leadTo2Max = 0.0;
            double p2WrongTurn = 0.0, p2TakeTurn = 0.0, p2MaxHappy = 0.0, p2MinEarFold = 0.0;
            int[] wrongPixels = null;
            int[] takePixels = null;

            for (int step = 0; step < 960; step++)
            {
                t3 += dt;
                m1.StepAndRender(t3, dt, c1, 240, area, 1f, 1f, 1f, 1.0, false, false, 0, 0, 0, false, 640, 360, "sit", new Point(640, 360), IntPtr.Zero, true, PetLookOptions.Default, 3);
                m2.StepAndRender(t3, dt, c2, 240, area, 1f, 1f, 1f, 1.0, false, false, 0, 0, 0, false, 640, 360, "sit", new Point(640, 360), IntPtr.Zero, true, PetLookOptions.Default, 3);

                if (m2.LeadGlanceTurn != 0.0 || m2.LeadGlanceSmile != 0.0)
                    throw new InvalidDataException("Slot 2 must keep LeadGlance* == 0 to prevent double-summing on lead pet");

                if (m1.MemberGlanceTurn > p1Max) { p1Max = m1.MemberGlanceTurn; p1PeakAt = t3; }
                if (m1.LeadGlanceTurn > leadTo2Max) { leadTo2Max = m1.LeadGlanceTurn; leadPeakAt = t3; }

                // Pet 2 sits on the right (X > 640): wrong-way glance turns right (> 0), double-take snaps left (< 0) toward lead!
                if (m2.MemberGlanceTurn > p2WrongTurn)
                {
                    p2WrongTurn = m2.MemberGlanceTurn;
                    p2WrongPeakAt = t3;
                    wrongPixels = CaptureArgbSnapshot(m2.SurfaceBitmap, 240);
                }
                if (m2.MemberGlanceTurn < p2TakeTurn)
                {
                    p2TakeTurn = m2.MemberGlanceTurn;
                    p2TakePeakAt = t3;
                    takePixels = CaptureArgbSnapshot(m2.SurfaceBitmap, 240);
                }
                Posture d2 = m2.LastDrawnPose;
                Posture b2 = m2.LastBasePose;
                if (d2.happy > p2MaxHappy) p2MaxHappy = d2.happy;
                double earDelta = d2.earL - b2.earL;
                if (earDelta < p2MinEarFold) p2MinEarFold = earDelta;
            }

            if (p1Max < 0.20 || leadTo2Max < 0.20)
                throw new InvalidDataException("3-pet relay failed on Pet 1 or Lead->Pet 2 stage (p1=" + p1Max + ", lead=" + leadTo2Max + ")");
            if (!(p2WrongTurn > 0.20 && p2TakeTurn < -0.20 && (p2WrongTurn * p2TakeTurn) < 0.0))
                throw new InvalidDataException("3-pet Pet 2 double-take failed sign reversal (wrong=" + p2WrongTurn + ", take=" + p2TakeTurn + ")");
            if (!(p1PeakAt < leadPeakAt && leadPeakAt < p2WrongPeakAt && p2WrongPeakAt < p2TakePeakAt))
                throw new InvalidDataException("3-pet relay phase ordering mismatch (" + p1PeakAt + " -> " + leadPeakAt + " -> " + p2WrongPeakAt + " -> " + p2TakePeakAt + ")");
            if (p2MaxHappy < 0.68 || p2MinEarFold > -0.08)
                throw new InvalidDataException("3-pet Pet 2 double-take missing squinty happy smile or perked ears (happy=" + p2MaxHappy + ", earFold=" + p2MinEarFold + ")");
            if (wrongPixels == null || takePixels == null || !m2.HasRenderedPixels())
                throw new InvalidDataException("3-pet Pet 2 double-take missing rendered frames");
            int diffPx = 0;
            for (int k = 0; k < wrongPixels.Length; k++)
                if (wrongPixels[k] != takePixels[k]) diffPx++;
            if (diffPx < 120)
                throw new InvalidDataException("3-pet Pet 2 wrong-way vs double-take rendered frames lacked visual delta (diffPx=" + diffPx + ")");

            // 4. Verify sleeping pets ("sleep") sync naturally, are NEVER woken up, and never emit social glances
            m1.Deactivate();
            m2.Deactivate();
            double t4 = 500.0;
            bool m1EnteredSleep = false, m2EnteredSleep = false;
            for (int step = 0; step < 1100; step++)
            {
                t4 += dt;
                m1.StepAndRender(t4, dt, c1, 240, area, 1f, 1f, 1f, 1.0, false, true, 0, 0, 0, false, 640, 360, "sleep", new Point(640, 360), IntPtr.Zero, true, PetLookOptions.Default, 3);
                m2.StepAndRender(t4, dt, c2, 240, area, 1f, 1f, 1f, 1.0, false, true, 0, 0, 0, false, 640, 360, "sleep", new Point(640, 360), IntPtr.Zero, true, PetLookOptions.Default, 3);
                if (m1.LastState == "sleep") m1EnteredSleep = true;
                else if (m1EnteredSleep && m1.LastState != "sleep")
                    throw new InvalidDataException("Sleeping companion pet 1 was woken up during calm sleep!");
                if (m2.LastState == "sleep") m2EnteredSleep = true;
                else if (m2EnteredSleep && m2.LastState != "sleep")
                    throw new InvalidDataException("Sleeping companion pet 2 was woken up during calm sleep!");
                if (m1.LeadGlanceTurn != 0.0 || m1.MemberGlanceTurn != 0.0 || m2.MemberGlanceTurn != 0.0 || m1.ConsumeLeadEcho() != null)
                    throw new InvalidDataException("Squad emitted social glance or echo while leadState == 'sleep'");
            }
            if (!m1EnteredSleep || !m2EnteredSleep || !m1.HasRenderedPixels() || !m2.HasRenderedPixels())
                throw new InvalidDataException("Squad failed sleep synchronization or rendered empty sleeping frame");

            m1.Deactivate();
            m2.Deactivate();
        }

        // 5. Cross-verify synthesized 0 KB PCM16 surface/footstep audio engine in Effects
        using (var surfaceFx = new Effects(true))
        {
            surfaceFx.RunSurfaceSelfTest();
        }
    }
}
