using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

enum PointerKind { Arrow, Text, Precise }

// Decides where the pet stands relative to the pointer so it stays off whatever is being read or edited.
// The result is an offset in pixels: zero means "beside the pointer, as usual".
sealed class SpaceGuard
{
    // Pet silhouette around its feet, in model units.
    const float HalfWidth = 46f, Above = 92f, Below = 12f;
    // The same with the keyboard in front of the pet.
    const float DeskHalfWidth = 50f, DeskBelow = 28f;

    // Whether the pet's keyboard is switched off, may come out here later, or is out.
    enum Desk { None, Room, Out }

    readonly object gate = new object();
    PointF offset, parked;
    PointF? found;
    readonly HashSet<int> painted = new HashSet<int>(); // cells of the screen this app has drawn on in the frames around a look
    volatile int frames; // how many frames that covers
    bool wanted;     // a look is due and waits for them
    Point anchor, last;
    double textFor, arrowFor, stillSince, sampledAt = -10, typingUntil;
    bool yielding, selecting, wantSample = true;
    volatile bool sampling;
    int generation;
    PointF lastPet;
    double petStillSince;
    volatile bool stale;      // the page has been scrolled or left: what the looks remember no longer holds

    // Used by the look in progress only, and there is never more than one.
    Sheet sheet;
    double nextMove;          // the earliest time text may send the pet away again
    volatile int covered;     // looks in a row that found the page showing something under the pet
    Rectangle mark;           // the text cursor at the previous look
    float lower;              // where to stand once typed text reached the place below the pointer; 0 until then
    PointF? roomAt;           // where the pet was last seen with a clear place for the keyboard as well

    bool leftPending, holdTracking, prevLeftHeld, holdYarnActive;
    Point leftDownPt, holdYarnAnchor;
    double leftDownAt, holdElapsed, holdYarnUntil;

    public bool Selecting { get { return selecting; } }
    public bool HoldYarnActive { get { return holdYarnActive; } }

    const double LookEvery = .5, LookAgain = .2;
    // A pointer at rest this long has arrived. The pet is still running then, so it can head straight for a clear place.
    const double Arrived = .08;

    // Typing has begun but the place for it is still being picked: the keyboard stays away until it is known.
    public bool Choosing { get; private set; }

    public static PointerKind Classify(IntPtr cursor)
    {
        if (cursor == Cursors.IBeam.Handle) return PointerKind.Text;
        if (cursor == Cursors.SizeNS.Handle || cursor == Cursors.SizeWE.Handle ||
            cursor == Cursors.SizeNWSE.Handle || cursor == Cursors.SizeNESW.Handle || cursor == Cursors.Cross.Handle)
            return PointerKind.Precise;
        return PointerKind.Arrow;
    }

    public void ResetAside()
    {
        offset = PointF.Empty;
        textFor = arrowFor = typingUntil = 0;
        yielding = selecting = Choosing = false;
        Forget();
    }

    public void Reset()
    {
        ResetAside();
        leftPending = holdTracking = prevLeftHeld = holdYarnActive = false;
        leftDownAt = holdElapsed = holdYarnUntil = 0;
    }

    static bool InWorkingArea(Point cursor)
    {
        return Screen.FromPoint(cursor).WorkingArea.Contains(cursor);
    }

    public int FilterPress(double now, double dt, int rawEdge, bool leftHeld, Point cursor, PointerKind? kind,
        bool scrolled, bool typed, float dpi, bool smartFilter, out Point tapPixel)
    {
        double effDpi = dpi > 0 ? dpi : 1f;
        tapPixel = cursor;

        if (holdYarnActive)
        {
            if (now >= holdYarnUntil - 1e-6 || scrolled || typed ||
                (rawEdge & 7) != 0 || leftHeld ||
                kind == PointerKind.Text || kind == PointerKind.Precise ||
                Distance(cursor, holdYarnAnchor) > 3.0 * effDpi || !InWorkingArea(cursor))
            {
                holdYarnActive = false;
            }
        }

        if ((rawEdge & 6) != 0)
        {
            int outEdge = rawEdge & 6;
            if ((rawEdge & 1) != 0)
            {
                if (!smartFilter || (!scrolled && !typed && !selecting))
                    outEdge |= 1;
            }
            else if (smartFilter && (rawEdge & 2) != 0 && leftPending && !scrolled && !typed && !selecting &&
                Distance(cursor, leftDownPt) <= 6.0 * effDpi && (now - leftDownAt) < 0.039)
            {
                outEdge |= 1;
            }
            leftPending = false;
            holdTracking = false;
            holdYarnActive = false;
            prevLeftHeld = leftHeld;
            tapPixel = cursor;
            return smartFilter ? outEdge : rawEdge;
        }

        int result = 0;
        bool leftDownEdge = (rawEdge & 1) != 0;

        if (leftDownEdge)
        {
            int priorResult = 0;
            Point priorTap = cursor;
            if (smartFilter && leftPending && !scrolled && !typed && !selecting)
            {
                double prevDist = Distance(cursor, leftDownPt);
                double prevDur = now > leftDownAt ? (now - leftDownAt) : holdElapsed;
                if (prevDist <= 6.0 * effDpi && prevDur < 0.5 - 1e-6)
                {
                    priorResult = 1;
                    priorTap = leftDownPt;
                }
            }

            holdYarnActive = false;
            leftDownPt = cursor;
            leftDownAt = now;
            holdElapsed = 0;

            if (!leftHeld)
            {
                leftPending = false;
                holdTracking = false;
                if (!smartFilter || (!scrolled && !typed && !selecting))
                {
                    tapPixel = cursor;
                    result = 1;
                }
                else if (priorResult != 0)
                {
                    tapPixel = priorTap;
                    result = priorResult;
                }
                prevLeftHeld = false;
                return result;
            }

            holdTracking = kind == PointerKind.Arrow && !scrolled && !typed && !selecting && InWorkingArea(cursor);
            if (smartFilter)
            {
                leftPending = !scrolled && !typed && !selecting;
                if (priorResult != 0)
                {
                    tapPixel = priorTap;
                    result = priorResult;
                }
            }
            else
            {
                leftPending = false;
                tapPixel = cursor;
                result = 1;
            }
            prevLeftHeld = true;
            return result;
        }

        if (leftHeld)
        {
            if (!prevLeftHeld)
            {
                holdYarnActive = false;
                leftDownPt = cursor;
                leftDownAt = now;
                holdElapsed = 0;
                holdTracking = kind == PointerKind.Arrow && !scrolled && !typed && !selecting && InWorkingArea(cursor);
                leftPending = smartFilter && !scrolled && !typed && !selecting;
            }
            else
            {
                double dist = Distance(cursor, leftDownPt);
                holdElapsed += Math.Max(0, dt);
                if (holdTracking)
                {
                    if (dist > 3.0 * effDpi || kind != PointerKind.Arrow || scrolled || typed || selecting || !InWorkingArea(cursor))
                        holdTracking = false;
                }
                if (leftPending)
                {
                    if (dist > 6.0 * effDpi || scrolled || typed || selecting)
                        leftPending = false;
                }
            }
            prevLeftHeld = true;
            return 0;
        }

        if (prevLeftHeld || leftPending || holdTracking)
        {
            double dist = Distance(cursor, leftDownPt);
            double heldDur = now > leftDownAt ? (now - leftDownAt) : holdElapsed;
            bool holdReady = holdTracking && dist <= 3.0 * effDpi &&
                kind == PointerKind.Arrow && !scrolled && !typed && !selecting &&
                InWorkingArea(cursor) && heldDur >= 0.5 - 1e-6;

            if (holdReady)
            {
                holdYarnActive = true;
                holdYarnUntil = now + 1.2;
                holdYarnAnchor = cursor;
                result = 0;
            }
            else if (smartFilter && leftPending && dist <= 6.0 * effDpi &&
                !scrolled && !typed && !selecting && heldDur < 0.5 - 1e-6)
            {
                tapPixel = leftDownPt;
                result = 1;
            }
            leftPending = false;
            holdTracking = false;
        }

        prevLeftHeld = false;
        return result;
    }

    void Forget()
    {
        lock (gate) { generation++; found = null; lower = 0; roomAt = null; }
        stale = true;
        wantSample = true;
    }

    // A null kind means the pointer is hidden, which many editors do while the user types.
    public PointF Step(double now, double dt, Point cursor, PointerKind? kind, bool pressed, bool held, bool scrolled, bool typed,
        PointF pet, float unit, float dpi, bool avoidText, bool findSpace, bool keyboard)
    {
        wanted = false;
        double slack = now < typingUntil ? Kitten.PointerSlack * dpi : 3;
        bool pointerMoved = Distance(cursor, last) > slack;
        if (pointerMoved || pressed || scrolled) { typingUntil = 0; Choosing = false; }
        else if (typed)
        {
            if (now >= typingUntil)
            {
                // The keyboard needs more room than the pet did: a place not known to have it is looked at first.
                if (keyboard)
                    lock (gate) wantSample |= !roomAt.HasValue || Distance(roomAt.Value, pet) > 2;
                Choosing = findSpace && (wantSample || sampling);
            }
            typingUntil = now + Kitten.KeyboardHold;
        }
        // While the user types the pet keeps its place, and only text arriving there makes it move.
        bool typing = now < typingUntil;
        Desk desk = !keyboard ? Desk.None : typing ? Desk.Out : Desk.Room;

        // A pointer that is not being moved says nothing new, whatever shape the program gives it meanwhile.
        if (pointerMoved) stillSince = now;
        if (typing || now - stillSince > .5) { }
        else if (kind == PointerKind.Arrow) { arrowFor += dt; textFor = 0; }
        else if (kind.HasValue) { textFor += dt; arrowFor = 0; }
        // The pointer flickers between the I-beam and the arrow from line to line, so leaving takes longer than entering.
        if (textFor > .12) yielding = true;
        else if (arrowFor > .30) yielding = false;

        if (holdYarnActive)
        {
            double effDpi = dpi > 0 ? dpi : 1f;
            if (now >= holdYarnUntil - 1e-6 || scrolled || typed ||
                kind == PointerKind.Text || kind == PointerKind.Precise ||
                Distance(cursor, holdYarnAnchor) > 3.0 * effDpi || !InWorkingArea(cursor))
            {
                holdYarnActive = false;
            }
        }

        if (pressed && avoidText && (kind == PointerKind.Text || kind == PointerKind.Precise))
        {
            selecting = true;
            parked = new PointF(cursor.X + offset.X, cursor.Y + offset.Y);
        }
        if (selecting && (!held || !avoidText)) selecting = false;
        if (selecting)
        {
            leftPending = false;
            holdTracking = false;
            holdYarnActive = false;
            offset = new PointF(parked.X - cursor.X, parked.Y - cursor.Y);
            last = cursor; stillSince = now;
            return offset;
        }

        if (pointerMoved || scrolled)
        {
            last = cursor; stillSince = now;
            if (scrolled || Distance(cursor, anchor) > 48 * dpi) Forget();
        }

        if (Distance(pet, lastPet) > 1) { lastPet = pet; petStillSince = now; }

        PointF? spot = null;
        float under;
        lock (gate) under = lower;
        bool watch = (avoidText || findSpace) && !held && !sampling && now - stillSince > .55 && now - petStillSince > .25 && now - sampledAt > (covered == 1 ? LookAgain : LookEvery);
        if (findSpace)
        {
            Point from;
            lock (gate) { spot = found; from = anchor; }
            if (wantSample && !held && !sampling && (Choosing || !typing && now - stillSince > Arrived && now - sampledAt > .25) && Prepared())
            {
                sampledAt = now; wantSample = false;
                bool there = now - petStillSince > .25;
                Sample(cursor, there ? pet : Destination(cursor, pet, unit, Pursuit.Radius), there ? pet : Destination(cursor, pet, unit, Kitten.SitRadius), unit, dpi, avoidText && yielding, there, desk);
            }
            else if (Choosing) Choosing = wantSample || sampling; // a look may still be waiting for its frames
            else if (watch && !wantSample && Prepared())
            {
                sampledAt = now;
                Watch(now, cursor, pet, unit, dpi, true, typing, desk);
            }
            if (spot.HasValue) spot = new PointF(spot.Value.X - from.X, spot.Value.Y - from.Y);
        }
        else
        {
            Choosing = false;
            if (watch) { sampledAt = now; Watch(now, cursor, pet, unit, dpi, false, typing, desk); }
        }

        if (!wanted && !sampling && frames > 0) Uncover();

        PointF goal = PointF.Empty;
        if (spot.HasValue) goal = spot.Value;
        else if (avoidText && under > 0) goal = new PointF(0, under - cursor.Y);
        else if (avoidText && yielding) goal = Aside(cursor, unit, dpi, Screen.FromPoint(cursor).WorkingArea, desk);

        float gx = goal.X - offset.X, gy = goal.Y - offset.Y;
        double gap = Math.Sqrt(gx * gx + gy * gy);
        double step = Math.Min(2400, Math.Max(260 * dpi, gap * 6)) * dt;
        offset = gap <= step ? goal : new PointF(offset.X + (float)(gx * step / gap), offset.Y + (float)(gy * step / gap));
        return offset;
    }

    // Where a running pet will stop when it keeps that distance: beside the pointer, on the side it comes from.
    static PointF Destination(Point cursor, PointF pet, float unit, double radius)
    {
        // The floor is seen at a slant, so the pet keeps less room above and below the pointer than beside it.
        double x = pet.X - cursor.X, y = pet.Y - cursor.Y, depth = y / Axes.Below;
        double gap = Math.Sqrt(x * x + depth * depth), rest = radius * unit;
        if (gap <= rest) return pet;
        return new PointF((float)(cursor.X + x * rest / gap), (float)(cursor.Y + y * rest / gap));
    }

    // A look needs to know what this app itself has put on the screen: the frame being shown and the one before it.
    bool Prepared()
    {
        wanted = true;
        return frames >= 2;
    }

    // Whether the windows of this frame have to be passed to Cover, followed by one call of FrameCovered.
    public bool Covering { get { return wanted || sampling; } }

    public void FrameCovered() { frames++; }

    void Uncover() { lock (gate) { painted.Clear(); frames = 0; } }

    void Finished()
    {
        Uncover();
        sampling = false;
    }

    // Marks where a layered window hides the page or draws something that could pass for text. A soft glow does neither.
    public unsafe void Cover(IntPtr window, IntPtr surface, Point at)
    {
        var image = new Surface();
        if (!DesktopSense.IsCaptured(window) || GetObject(GetCurrentObject(surface, 7), Marshal.SizeOf(typeof(Surface)), ref image) == 0 || image.bits == IntPtr.Zero) return;
        var px = (uint*)image.bits;
        int w = image.width, h = image.height;
        lock (gate)
            // The same pixels Edges looks at, and the next one it compares each of them with.
            for (int y = at.Y & 1; y < h; y += 2)
                for (int x = at.X & 1; x < w; x += 2)
                {
                    uint c = px[y * w + x], right = x + 2 < w ? px[y * w + x + 2] : 0, below = y + 2 < h ? px[(y + 2) * w + x] : 0;
                    if ((c | right | below) == 0 || c >> 24 < Opaque && !Differs(c, right) && !Differs(c, below)) continue;
                    painted.Add(Key((at.X + x) >> 3, (at.Y + y) >> 3));
                }
    }

    const uint Opaque = 170;

    // Whether two neighbours of a layered picture would make an edge on a page that is black, white or anything between.
    static bool Differs(uint a, uint b)
    {
        int alpha = (int)(a >> 24) - (int)(b >> 24), light = Light((int)(a & 0xFFFFFF)) - Light((int)(b & 0xFFFFFF));
        return Math.Abs(light) > 11 || Math.Abs(light - alpha) > 11;
    }

    static int Key(int column, int row) { return (row + 8192) * 16384 + column + 8192; }

    // Below the line, where the text still to come is usually empty; above it at the bottom of the screen.
    static PointF Aside(Point cursor, float unit, float dpi, Rectangle work, Desk desk)
    {
        // The place is kept when typing starts, so it has room for the keyboard from the beginning.
        float under = 24 * dpi + Above * unit, below = (desk == Desk.None ? Below : DeskBelow) * unit;
        return new PointF(0, cursor.Y + under + below <= work.Bottom ? under : -(18 * dpi + below));
    }

    static double Distance(PointF a, PointF b)
    {
        double x = a.X - b.X, y = a.Y - b.Y;
        return Math.Sqrt(x * x + y * y);
    }

    // The pointer's surroundings and the pet's own place, which may lie outside them.
    static Rectangle Surroundings(Point cursor, PointF pet, float unit, float dpi, float reach)
    {
        // A small pet needs less room, but the gaps in a page are no closer for it.
        int across = (int)(reach * Math.Max(300 * unit, 420 * dpi)), down = (int)(reach * Math.Max(230 * unit, 300 * dpi));
        var near = Rectangle.FromLTRB(cursor.X - across, cursor.Y - down, cursor.X + across, cursor.Y + down);
        var own = Rectangle.FromLTRB((int)(pet.X - HalfWidth * 1.5f * unit), (int)(pet.Y - Above * 1.2f * unit), (int)(pet.X + HalfWidth * 1.5f * unit), (int)(pet.Y + DeskBelow * 1.3f * unit));
        var work = Screen.FromPoint(cursor).WorkingArea;
        var area = Rectangle.Intersect(work, own.IntersectsWith(work) ? Rectangle.Union(near, own) : near);
        // On a fixed grid, so that a place keeps its cells when the pointer trembles.
        Func<int, int> grid = v => (int)Math.Ceiling(v / (double)Cell) * Cell;
        return Rectangle.FromLTRB(grid(area.Left), grid(area.Top), Math.Max(grid(area.Left), grid(area.Right - Cell + 1)), Math.Max(grid(area.Top), grid(area.Bottom - Cell + 1)));
    }

    // Reading the desktop waits for the compositor, so it never runs on the render thread. Nothing is kept or sent.
    void Sample(Point cursor, PointF pet, PointF farther, float unit, float dpi, bool overText, bool resting, Desk desk)
    {
        bool writing = Choosing;
        int ticket;
        lock (gate) { ticket = generation; anchor = cursor; }
        sampling = true;
        bool away = !offset.IsEmpty;
        Rectangle area = Surroundings(cursor, pet, unit, dpi, 1), wide = Surroundings(cursor, pet, unit, dpi, 1.8f);
        ThreadPool.QueueUserWorkItem(delegate
        {
            PointF? spot = null, room = null;
            try
            {
                if (Look(area))
                {
                    Rectangle textCursor = DesktopSense.ReadTextCursor();
                    spot = Choose(sheet, cursor, pet, resting, away, unit, dpi, overText, writing, textCursor, desk);
                    // A page of solid text: its margins may be further away. The view is wider only this once.
                    if (Under(spot ?? pet, unit, desk) > Blank && Look(wide)) spot = Choose(sheet, cursor, pet, resting, away, unit, dpi, overText, writing, textCursor, desk);
                    // It may sit down sooner than expected; with text there it has to be told to come closer.
                    if (!spot.HasValue && Under(farther, unit, desk) > Blank && Under(pet, unit, desk) <= Blank) spot = pet;
                    if (resting && HasRoom(pet, unit, dpi, textCursor)) room = pet;
                }
            }
            catch (OutOfMemoryException) { }
            finally
            {
                lock (gate)
                    if (ticket == generation) { found = spot; anchor = cursor; roomAt = room; }
                Finished();
            }
        });
    }

    // Looks at the place the pet already has, because the page changes there without the pointer being touched.
    void Watch(double time, Point cursor, PointF pet, float unit, float dpi, bool readScreen, bool typing, Desk desk)
    {
        int ticket;
        lock (gate) ticket = generation;
        sampling = true;
        var area = Surroundings(cursor, pet, unit, dpi, 1);
        var work = Screen.FromPoint(cursor).WorkingArea;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                bool seen = readScreen && Look(area);
                Rectangle textCursor = DesktopSense.ReadTextCursor();
                bool live = typing || !mark.IsEmpty && textCursor != mark;
                mark = textCursor;
                PointF? room = seen && HasRoom(pet, unit, dpi, textCursor) ? pet : (PointF?)null;
                if (!live) textCursor = Rectangle.Empty;
                PointF? spot = seen ? Notice(time, cursor, pet, unit, dpi, textCursor, desk) : null;
                lock (gate)
                {
                    if (ticket != generation) return;
                    roomAt = room;
                    if (spot.HasValue) { found = spot; anchor = cursor; }
                    else if (!readScreen && Meets(Body(pet.X, pet.Y, unit, desk), Ahead(textCursor, dpi)))
                    {
                        float clear = Later(textCursor, dpi).Bottom + 4 * dpi + Above * unit;
                        if (clear + (desk == Desk.None ? Below : DeskBelow) * unit <= work.Bottom) lower = clear;
                    }
                }
            }
            catch (OutOfMemoryException) { }
            finally { Finished(); }
        });
    }

    // How much of the page a pet standing there covers.
    double Under(PointF feet, float unit, Desk desk)
    {
        bool deskOut = desk == Desk.Out;
        return Busy(Totals(sheet.now, sheet.cols, sheet.rows), sheet.cols, sheet.rows, feet.X - sheet.area.X, feet.Y - sheet.area.Y,
            (deskOut ? DeskHalfWidth : HalfWidth) * unit, Above * unit, (deskOut ? DeskBelow : Below) * unit);
    }

    // Whether the keyboard could come out there without covering text or the line about to be typed.
    bool HasRoom(PointF feet, float unit, float dpi, Rectangle textCursor)
    {
        return Under(feet, unit, Desk.Out) <= Blank && !Meets(Body(feet.X, feet.Y, unit, Desk.Out), Ahead(textCursor, dpi));
    }

    // The typed line is reason enough to leave at once; anything else has to be there twice, so that a passing tooltip
    // does not chase the pet. Null keeps the place.
    PointF? Notice(double time, Point cursor, PointF pet, float unit, float dpi, Rectangle textCursor, Desk desk)
    {
        covered = Under(pet, unit, desk) > Blank ? covered + 1 : 0;
        bool reached = Meets(Body(pet.X, pet.Y, unit, desk), Ahead(textCursor, dpi));
        if (time < nextMove || !reached && covered < 2) return null;
        // First a place that has stayed clear; one that is clear just now will do when the page has come to rest.
        PointF? spot = Choose(sheet, cursor, pet, true, true, unit, dpi, false, true, textCursor, desk);
        if ((!spot.HasValue || Distance(spot.Value, pet) <= Cell) && sheet.calm >= 2)
        {
            sheet.trail = sheet.now;
            spot = Choose(sheet, cursor, pet, true, true, unit, dpi, false, true, textCursor, desk);
        }
        if (!spot.HasValue || Distance(spot.Value, pet) <= Cell) return null;
        nextMove = time + 1.2;
        covered = 0;
        return spot;
    }

    // What is known about the page, in cells of a fixed grid.
    sealed class Sheet
    {
        public Rectangle area;
        public int cols, rows, looks;
        public int[] now;   // detail in each cell
        public int[] trail; // the same, fading slowly: in a page that scrolls every gap closes again
        public int calm;    // looks in a row that found the page unchanged
    }

    bool Look(Rectangle area)
    {
        if (stale) { stale = false; sheet = null; covered = 0; }
        if (area.Width < 4 * Cell || area.Height < 4 * Cell) return false;
        int[] pixels = Page(area);
        if (pixels == null) return false;
        HashSet<int> own;
        lock (gate) own = new HashSet<int>(painted);
        sheet = Read(pixels, area, own, sheet);
        return true;
    }

    const int Unknown = 2; // counts as text when a place is wanted, so one that is known to be clear comes first

    // What the app draws is part of the picture, because Windows 10 does not leave windows of this kind out. Behind it the
    // page is taken to be what it was before, until the text beside it changes and shows on both sides.
    static Sheet Read(int[] pixels, Rectangle area, HashSet<int> own, Sheet page)
    {
        var s = new Sheet { area = area, cols = area.Width / Cell, rows = area.Height / Cell, looks = page == null ? 0 : page.looks + 1 };
        s.now = Detail(pixels, area, s.cols, s.rows);
        var hidden = new bool[s.now.Length];
        for (int r = 0; r < s.rows; r++)
            for (int c = 0; c < s.cols; c++) hidden[r * s.cols + c] = own.Contains(Key(area.X / Cell + c, area.Y / Cell + r));
        int dc = page == null ? 0 : (area.X - page.area.X) / Cell, dr = page == null ? 0 : (area.Y - page.area.Y) / Cell;
        Func<int, int, int> old = (r, c) =>
        {
            r += dr; c += dc;
            return page == null || r < 0 || c < 0 || r >= page.rows || c >= page.cols ? -1 : r * page.cols + c;
        };
        const int Beside = 4;
        // A narrow column can disappear behind the pet altogether; then only the lines above and below it tell.
        Func<int, int, int, int> along = (r, c, way) =>
        {
            while (r >= 0 && r < s.rows && hidden[r * s.cols + c]) r += way;
            int total = 0;
            for (int i = 0; i < Beside && r >= 0 && r < s.rows; i++, r += way) total += s.now[r * s.cols + c];
            return total;
        };
        for (int r = 0; r < s.rows; r++)
            for (int c = 0; c < s.cols; c++)
            {
                if (!hidden[r * s.cols + c]) continue;
                int end = c;
                while (end < s.cols && hidden[r * s.cols + end]) end++;
                int left = 0, right = 0, count = 0, changed = 0;
                bool fromLeft = false, fromRight = false;
                for (int i = 1; i <= Beside * 2; i++)
                {
                    bool before = i <= Beside;
                    int q = before ? c - i : end + i - Beside - 1;
                    if (q < 0 || q >= s.cols || hidden[r * s.cols + q]) continue;
                    int v = s.now[r * s.cols + q], o = old(r, q);
                    if (before) left += v; else right += v;
                    count++;
                    if (o < 0 || v > 0 == page.now[o] > 0) continue;
                    changed++;
                    if (v == 0 || (i - 1) % Beside > 1) continue;
                    if (before) fromLeft = true; else fromRight = true;
                }
                for (int first = c; c < end; c++)
                {
                    int o = old(r, c);
                    // Text that has just come right up to one side is taken to go on behind, half of the way.
                    bool arrived = fromLeft && c - first <= (end - first) / 2 || fromRight && end - 1 - c <= (end - first) / 2;
                    int over = 0, under = 0;
                    if (o < 0 && left + right == 0) { over = along(r, c, -1); under = along(r, c, 1); }
                    s.now[r * s.cols + c] = arrived ? Math.Max(1, (left + right) / count)
                        : o >= 0 && changed < 3 ? page.now[o]
                        : left > 0 && right > 0 ? Math.Max(1, (left + right) / count)
                        : over > 0 && under > 0 ? Math.Max(1, (over + under) / (Beside * 2))
                        : left + right == 0 ? 0 : o >= 0 ? page.now[o] : Unknown;
                }
            }
        s.trail = (int[])s.now.Clone();
        int moved = 0;
        for (int r = 0; r < s.rows; r++)
            for (int c = 0; c < s.cols; c++)
            {
                int o = old(r, c);
                if (o < 0) continue;
                if (s.now[r * s.cols + c] > 0 != page.now[o] > 0) moved++;
                s.trail[r * s.cols + c] = Math.Max(s.trail[r * s.cols + c], page.trail[o] - (s.looks % 4 == 0 ? 1 : 0));
            }
        s.calm = page != null && moved * 50 < s.now.Length ? page.calm + 1 : 0;
        return s;
    }

    static RectangleF Body(float x, float y, float unit, Desk desk)
    {
        float half = (desk == Desk.Out ? DeskHalfWidth : HalfWidth) * unit;
        return RectangleF.FromLTRB(x - half, y - Above * unit, x + half, y + (desk == Desk.Out ? DeskBelow : Below) * unit);
    }

    // An unknown text cursor gives an empty zone, which must not count as the corner of the screen.
    static bool Meets(RectangleF body, RectangleF zone) { return !zone.IsEmpty && body.IntersectsWith(zone); }

    // Where the next words will appear on the line being typed.
    static RectangleF Ahead(Rectangle textCursor, float dpi)
    {
        if (textCursor.IsEmpty) return RectangleF.Empty;
        return RectangleF.FromLTRB(textCursor.Left - 12 * dpi, textCursor.Top - 2 * dpi, textCursor.Right + 60 * dpi, textCursor.Bottom + textCursor.Height * .5f);
    }

    // Where the text will be after the next few lines.
    static RectangleF Later(Rectangle textCursor, float dpi)
    {
        if (textCursor.IsEmpty) return RectangleF.Empty;
        return RectangleF.FromLTRB(textCursor.Left - 320 * dpi, textCursor.Top - 2 * dpi, textCursor.Right + 320 * dpi, textCursor.Bottom + textCursor.Height * 5);
    }

    const double Blank = .010;
    const int Cell = 8;

    static int[] Detail(int[] pixels, Rectangle area, int cols, int rows)
    {
        var cells = new int[cols * rows];
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                cells[r * cols + c] = Edges(pixels, area.Width, area.Height, c * Cell, r * Cell, Cell);
        return cells;
    }

    static int[] Totals(int[] cells, int cols, int rows)
    {
        var sum = new int[(cols + 1) * (rows + 1)];
        for (int r = 0; r < rows; r++)
        {
            int run = 0;
            for (int c = 0; c < cols; c++)
            {
                run += cells[r * cols + c];
                sum[(r + 1) * (cols + 1) + c + 1] = sum[r * (cols + 1) + c + 1] + run;
            }
        }
        return sum;
    }

    // Finds the emptiest standing place near the pointer. Null leaves the pet where it would stand anyway.
    static PointF? Choose(Sheet page, Point cursor, PointF pet, bool resting, bool away, float unit, float dpi, bool overText, bool writing, Rectangle textCursor, Desk desk)
    {
        Rectangle area = page.area;
        int cols = page.cols, rows = page.rows;
        float left = (desk == Desk.Out ? DeskHalfWidth : HalfWidth) * unit, top = Above * unit, bottom = (desk == Desk.Out ? DeskBelow : Below) * unit;
        float shortBy = (float)Kitten.AsideRadius * unit;
        double ignored = resting ? (Kitten.AsideRadius + Kitten.AsideSlack) * unit : 0; // the pet would not get up for it
        RectangleF ahead = Ahead(textCursor, dpi), later = Later(textCursor, dpi);
        int[] sum = Totals(page.now, cols, rows);

        float cx = cursor.X - area.X, cy = cursor.Y - area.Y, keep = 16 * dpi;
        float px = pet.X - area.X, py = pet.Y - area.Y;
        double here = Busy(sum, cols, rows, px, py, left, top, bottom);
        bool typedOn = Meets(Body(pet.X, pet.Y, unit, desk), ahead);
        if (here <= Blank && !typedOn)
        {
            // Already clear: stay put, whether beside the pointer or in a place found earlier.
            if (!away && !overText) return null;
            if (away && !Touches(px, py, left, top, bottom, cx, cy, keep)) return pet;
        }

        sum = Totals(page.trail, cols, rows);
        PointF best = PointF.Empty;
        double bestCost = double.MaxValue, bestBusy = 1;
        for (float y = top; y + bottom <= area.Height; y += Cell * 2)
            for (float x = left; x + left <= area.Width; x += Cell * 2)
            {
                RectangleF body = Body(area.X + x, area.Y + y, unit, desk);
                if (Touches(x, y, left, top, bottom, cx, cy, keep) || Meets(body, ahead)) continue;
                if (Distance(new PointF(x, y), new PointF(px, py)) < ignored) continue;
                double busy = Busy(sum, cols, rows, x, y, left, top, bottom);
                double far = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / Math.Max(300 * unit, 300 * dpi);
                double cost = busy + .06 * far;
                if (busy > Blank) cost += .1; // a longer walk is better than standing on text
                // The pet stops a little short of the place it is sent to.
                cost += .05 * Math.Min(1, Busy(sum, cols, rows, x, y, left + shortBy, top, bottom) / Blank);
                // Room for the keyboard now saves a walk when typing starts.
                if (desk == Desk.Room) cost += .05 * Math.Min(1, Busy(sum, cols, rows, x, y, DeskHalfWidth * unit, top, DeskBelow * unit) / Blank);
                // Writing runs on to the right and down: leave it room, or the pet would be moving again a line later.
                if (writing) cost += .1 * Math.Min(1, Busy(sum, cols, rows, x - left, y, left * 2, top * 2, bottom) / Blank);
                if (writing && Meets(body, later)) cost += .1;
                if (cost < bestCost) { bestCost = cost; bestBusy = busy; best = new PointF(area.X + x, area.Y + y); }
            }
        bool worthIt = bestCost < double.MaxValue && (typedOn || bestBusy <= Blank || bestBusy < here * .4);
        if (worthIt) return best;
        // Nowhere better: stay rather than walk back beside the pointer.
        return away && !Touches(px, py, left, top, bottom, cx, cy, keep) ? (PointF?)pet : null;
    }

    static bool Touches(float x, float y, float half, float top, float bottom, float cx, float cy, float keep)
    {
        return cx > x - half - keep && cx < x + half + keep && cy > y - top - keep && cy < y + bottom + keep;
    }

    // Share of the silhouette that sits on visible detail, 0..1.
    static double Busy(int[] sum, int cols, int rows, double x, double y, float half, float top, float bottom)
    {
        int c0 = Clamp((int)((x - half) / Cell), cols), c1 = Clamp((int)Math.Ceiling((x + half) / Cell), cols);
        int r0 = Clamp((int)((y - top) / Cell), rows), r1 = Clamp((int)Math.Ceiling((y + bottom) / Cell), rows);
        if (c1 <= c0 || r1 <= r0) return 1;
        int w = cols + 1;
        int hits = sum[r1 * w + c1] - sum[r0 * w + c1] - sum[r1 * w + c0] + sum[r0 * w + c0];
        return hits / (double)((c1 - c0) * (r1 - r0) * (Cell / 2) * (Cell / 2));
    }

    static int Clamp(int v, int max) { return v < 0 ? 0 : v > max ? max : v; }

    static int Edges(int[] px, int w, int h, int x0, int y0, int cell)
    {
        // One bit for each of the 4 x 4 pixels compared, row by row.
        int right = 0, below = 0, bit = 1;
        for (int y = y0; y < y0 + cell; y += 2)
            for (int x = x0; x < x0 + cell; x += 2, bit <<= 1)
            {
                int c = Light(px[y * w + x]);
                if (Math.Abs(c - Light(px[y * w + Math.Min(w - 1, x + 2)])) > 22) right |= bit;
                if (Math.Abs(c - Light(px[Math.Min(h - 1, y + 2) * w + x])) > 22) below |= bit;
            }
        if ((right | below) == 0) return 0;
        // Table rules and the sides of panels run straight through the cell. They may be covered; an empty table is empty.
        int rules = 0;
        for (int i = 0; i < 4; i++)
        {
            if ((right & 0x1111 << i) == 0x1111 << i) rules |= 0x1111 << i;
            if ((below & 0xF << 4 * i) == 0xF << 4 * i) rules |= 0xF << 4 * i;
        }
        int any = 0;
        for (int left = (right | below) & ~rules; left != 0; left &= left - 1) any++;
        // Letters change in both directions.
        return right == 0 || below == 0 ? any / 4 : any;
    }

    static int Light(int argb) { return (((argb >> 16) & 255) * 77 + ((argb >> 8) & 255) * 150 + (argb & 255) * 29) >> 8; }

    // Replaced where the screen is not ours to read, as on a web page.
    internal static Func<Rectangle, int[]> Page = Grab;

#if !PETCORE
    static int[] Grab(Rectangle area)
    {
        if (area.Width < 1 || area.Height < 1) return null;
        IntPtr screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) return null;
        try
        {
            using (var bmp = new Bitmap(area.Width, area.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    IntPtr dc = g.GetHdc();
                    try { if (!BitBlt(dc, 0, 0, area.Width, area.Height, screen, area.X, area.Y, 0x00CC0020)) return null; }
                    finally { g.ReleaseHdc(dc); }
                }
                var data = bmp.LockBits(new Rectangle(0, 0, area.Width, area.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, bmp.PixelFormat);
                var pixels = new int[area.Width * area.Height];
                try { Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); }
                finally { bmp.UnlockBits(data); }
                return pixels;
            }
        }
        finally { ReleaseDC(IntPtr.Zero, screen); }
    }

#else
    static int[] Grab(Rectangle area) { return MacPet.ReadScreen(area); }
#endif
    static Sheet Read(int[] pixels, Rectangle area) { return Read(pixels, area, new HashSet<int>(), null); }

    public static void RunSelfTest()
    {
        const int W = 640, H = 480;
        var area = new Rectangle(104, 48, W, H);
        var cursor = new Point(104 + 250, 48 + 150);
        var beside = new PointF(cursor.X + 30, cursor.Y + 16);
        var clean = new int[W * H];
        for (int i = 0; i < clean.Length; i++) clean[i] = 0xFFFFFF;
        if (Choose(Read(clean, area), cursor, beside, false, false, 1f, 1f, false, false, Rectangle.Empty, Desk.None) != null)
            throw new InvalidOperationException("SpaceGuard moved the pet off an empty page");
        // Lines of text everywhere except the right-hand margin.
        var page = (int[])clean.Clone();
        for (int y = 0; y < H; y++)
            for (int x = 0; x < 420; x++)
                if (y % 18 < 9 && x % 6 < 2) page[y * W + x] = 0;
        float margin = area.X + 420 - Cell;
        PointF? spot = Choose(Read(page, area), cursor, beside, false, false, 1f, 1f, false, false, Rectangle.Empty, Desk.None);
        if (spot == null || spot.Value.X - HalfWidth < margin)
            throw new InvalidOperationException("SpaceGuard ignored the empty margin: " + spot);
        if (Choose(Read(page, area), cursor, spot.Value, false, true, 1f, 1f, false, false, Rectangle.Empty, Desk.None) != spot)
            throw new InvalidOperationException("SpaceGuard left a clear place it had already found");

        // Text that comes to a pet at rest: one look may be a coincidence, two make it leave for a place that is clear.
        // The pet is in the picture throughout, and must not take itself for text.
        var guard = new SpaceGuard();
        var seat = new PointF(cursor.X + 90, cursor.Y + 160);
        var self = new HashSet<int>();
        for (int y = -96; y < 16; y += 4)
            for (int x = -48; x < 48; x += 4) self.Add(Key(((int)seat.X + x) / Cell, ((int)seat.Y + y) / Cell));
        Action<int[]> look = view =>
        {
            var shot = (int[])view.Clone();
            for (int y = -90; y < 10; y++)
                for (int x = -40; x < 40; x++)
                    if ((x / 3 + y / 3) % 2 == 0) shot[((int)seat.Y - area.Y + y) * W + (int)seat.X - area.X + x] = 0x802000;
            guard.sheet = Read(shot, area, self, guard.sheet);
        };
        double at = 10;
        for (int i = 0; i < 6; i++)
        {
            look(clean);
            if (guard.Notice(at += .5, cursor, seat, 1f, 1f, Rectangle.Empty, Desk.None) != null)
                throw new InvalidOperationException("SpaceGuard left a place nothing had reached");
        }
        var wide = (int[])clean.Clone();
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                if (y > 200 && y % 18 < 9 && x % 6 < 2) wide[y * W + x] = 0;
        look(wide);
        if (guard.Notice(at += .5, cursor, seat, 1f, 1f, Rectangle.Empty, Desk.None) != null)
            throw new InvalidOperationException("SpaceGuard ran from a single look");
        look(wide);
        spot = guard.Notice(at += .5, cursor, seat, 1f, 1f, Rectangle.Empty, Desk.None);
        if (spot == null || spot.Value.Y + Below > area.Y + 200 + Cell)
            throw new InvalidOperationException("SpaceGuard sat still while text ran under the pet: " + spot);
        // An unknown text cursor is not the corner of the screen; a known one announces the line before it gets there.
        guard = new SpaceGuard { sheet = Read(clean, new Rectangle(0, 0, W, H)) };
        if (guard.Notice(at += .5, cursor, new PointF(20, 40), 1f, 1f, Rectangle.Empty, Desk.None) != null)
            throw new InvalidOperationException("SpaceGuard took an unknown text cursor for the corner of the screen");
        guard = new SpaceGuard { sheet = Read(clean, area) };
        var typedAt = new Rectangle((int)seat.X - 100, (int)seat.Y - 40, 1, 18);
        spot = guard.Notice(at, cursor, seat, 1f, 1f, typedAt, Desk.None);
        if (spot == null || Body(spot.Value.X, spot.Value.Y, 1f, Desk.None).IntersectsWith(Later(typedAt, 1f)))
            throw new InvalidOperationException("SpaceGuard ignored the text cursor: " + spot);
        // A line just below the feet is clear of the pet but not of its keyboard.
        var line = (int[])clean.Clone();
        for (int x = 0; x < W; x++)
            for (int y = 0; y < 9; y++)
                if ((x * 7 + y * 13 + x / 5) % 5 < 2) line[((int)seat.Y - area.Y + 17 + y) * W + x] = 0;
        foreach (Desk desk in new[] { Desk.None, Desk.Room, Desk.Out })
        {
            guard = new SpaceGuard { sheet = Read(line, area) };
            guard.Notice(at += 2, cursor, seat, 1f, 1f, Rectangle.Empty, desk);
            spot = guard.Notice(at += .5, cursor, seat, 1f, 1f, Rectangle.Empty, desk);
            if (guard.HasRoom(seat, 1f, 1f, Rectangle.Empty) || spot.HasValue != (desk == Desk.Out) || spot.HasValue && !guard.HasRoom(spot.Value, 1f, 1f, Rectangle.Empty))
                throw new InvalidOperationException("SpaceGuard misjudged the line under the keyboard: " + desk + " " + spot);
        }
        // The look that typing asks for waits for its frames, and the keyboard waits for the look.
        guard = new SpaceGuard();
        var idle = new Point(Screen.PrimaryScreen.WorkingArea.X + 400, Screen.PrimaryScreen.WorkingArea.Y + 300);
        guard.Step(1, .016, idle, PointerKind.Arrow, false, false, false, false, idle, 1f, 1f, true, true, true);
        guard.Step(1.016, .016, idle, PointerKind.Arrow, false, false, false, true, idle, 1f, 1f, true, true, true);
        if (!guard.Choosing) throw new InvalidOperationException("SpaceGuard let the keyboard out before looking");
        // A column narrower than the pet, all of it hidden, still shows above and below.
        var column = (int[])clean.Clone();
        for (int y = 0; y < H; y++)
            for (int x = -30; x < 30; x++)
                if (y % 18 < 9 && (x + 30) % 6 < 2) column[y * W + (int)seat.X - area.X + x] = 0;
        guard = new SpaceGuard();
        look(column);
        if (Choose(guard.sheet, cursor, seat, false, false, 1f, 1f, false, false, Rectangle.Empty, Desk.None) == null)
            throw new InvalidOperationException("SpaceGuard did not see the column of text it was standing on");
        // Lines that keep changing place leave no gap worth walking to.
        guard = new SpaceGuard();
        int walks = 0;
        for (int i = 0; i < 40; i++)
        {
            var log = new int[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++) log[y * W + x] = (y / 18 + i) % 7 < 4 && y % 18 < 9 && x % 6 < 2 ? 0 : 0xFFFFFF;
            guard.sheet = Read(log, area, new HashSet<int>(), guard.sheet);
            PointF? walk = guard.Notice(at += .5, cursor, seat, 1f, 1f, Rectangle.Empty, Desk.None);
            if (walk.HasValue) { walks++; seat = walk.Value; }
        }
        if (walks > 2) throw new InvalidOperationException("SpaceGuard paced up and down in a scrolling page: " + walks);

        // Over text the pet stands clear of the line; a selection holds it still; leaving the text brings it back.
        guard = new SpaceGuard();
        var work = Screen.PrimaryScreen.WorkingArea;
        var p = new Point(work.X + work.Width / 2, work.Y + work.Height / 3);
        double t = 1;
        PointF o = PointF.Empty;
        for (int i = 0; i < 60; i++) o = guard.Step(t += .016, .016, p, PointerKind.Text, false, false, false, false, p, 1f, 1f, true, false, false);
        if (o.Y - Above < 20) throw new InvalidOperationException("SpaceGuard covers the line under the pointer: " + o);
        float stand = p.X + o.X;
        guard.Step(t += .016, .016, p, PointerKind.Text, true, true, false, false, p, 1f, 1f, true, false, false);
        for (int i = 0; i < 40; i++) { p.X += 5; o = guard.Step(t += .016, .016, p, PointerKind.Text, false, true, false, false, p, 1f, 1f, true, false, false); }
        if (!guard.Selecting || Math.Abs(p.X + o.X - stand) > .5f) throw new InvalidOperationException("SpaceGuard followed a text selection");
        // Typing holds the pet in place even though the editor changes or hides the pointer.
        for (int i = 0; i < 60; i++) o = guard.Step(t += .016, .016, p, PointerKind.Text, false, false, false, false, p, 1f, 1f, true, false, false);
        PointF held = o;
        for (int i = 0; i < 90; i++) o = guard.Step(t += .016, .016, p, i < 45 ? PointerKind.Arrow : (PointerKind?)null, false, false, false, i % 9 == 0, p, 1f, 1f, true, false, false);
        if (Distance(o, held) > .5) throw new InvalidOperationException("SpaceGuard moved the pet while typing: " + o);
        t += Kitten.KeyboardHold;
        for (int i = 0; i < 90; i++) o = guard.Step(t += .016, .016, i < 40 ? new Point(p.X += 4, p.Y) : p, PointerKind.Arrow, false, false, false, false, p, 1f, 1f, true, false, false);
        if (guard.Selecting || !o.IsEmpty) throw new InvalidOperationException("SpaceGuard did not release the pet: " + o);

        // Precise cursor classification (SizeNS/WE/NWSE/NESW, Cross).
        if (Classify(Cursors.SizeNS.Handle) != PointerKind.Precise ||
            Classify(Cursors.SizeWE.Handle) != PointerKind.Precise ||
            Classify(Cursors.SizeNWSE.Handle) != PointerKind.Precise ||
            Classify(Cursors.SizeNESW.Handle) != PointerKind.Precise ||
            Classify(Cursors.Cross.Handle) != PointerKind.Precise)
            throw new InvalidOperationException("SpaceGuard.Classify failed for Precise cursors");

        double[] dts = new double[] { 1.0 / 30.0, 1.0 / 60.0, 1.0 / 120.0 };
        for (int ri = 0; ri < dts.Length; ri++)
        {
            double dt = dts[ri];
            int hz = (int)Math.Round(1.0 / dt);

            // Precise window-border drag locks Selecting=true and suppresses click/yarn drag.
            guard = new SpaceGuard();
            var pt = new Point(work.X + work.Width / 2, work.Y + work.Height / 2);
            double now = 10.0;
            Point tapOut;
            o = guard.Step(now += dt, dt, pt, PointerKind.Precise, true, true, false, false, pt, 1f, 1f, true, false, false);
            int pDown = guard.FilterPress(now, dt, 1, true, pt, PointerKind.Precise, false, false, 1f, true, out tapOut);
            if (!guard.Selecting || pDown != 0)
                throw new InvalidOperationException("Precise press failed Selecting/FilterPress at " + hz + "Hz");
            float parkedX = pt.X + o.X;
            for (int i = 0; i < (int)(0.4 / dt); i++)
            {
                pt.X += 2;
                o = guard.Step(now += dt, dt, pt, PointerKind.Precise, false, true, false, false, pt, 1f, 1f, true, false, false);
                if (guard.FilterPress(now, dt, 0, true, pt, PointerKind.Precise, false, false, 1f, true, out tapOut) != 0)
                    throw new InvalidOperationException("Precise drag emitted click at " + hz + "Hz");
            }
            if (!guard.Selecting || Math.Abs(pt.X + o.X - parkedX) > 0.5f)
                throw new InvalidOperationException("SpaceGuard followed a Precise border drag at " + hz + "Hz");
            guard.Step(now += dt, dt, pt, PointerKind.Precise, false, false, false, false, pt, 1f, 1f, true, false, false);
            int pUp = guard.FilterPress(now, dt, 0, false, pt, PointerKind.Precise, false, false, 1f, true, out tapOut);
            if (guard.Selecting || pUp != 0 || guard.HoldYarnActive)
                throw new InvalidOperationException("Precise release leaked click or HoldYarn at " + hz + "Hz");

            // Click-on-release: short click (<0.5s, <=6*dpi) emits bit 1 at downPt; drag (>6*dpi) emits 0; right/middle passes immediately.
            guard = new SpaceGuard();
            var downPt = new Point(work.X + work.Width / 2, work.Y + work.Height / 2);
            now = 20.0;
            if (guard.FilterPress(now, dt, 1, true, downPt, PointerKind.Arrow, false, false, 1f, true, out tapOut) != 0)
                throw new InvalidOperationException("SmartFilter fired bit 1 prematurely on press down at " + hz + "Hz");
            var jitterPt = new Point(downPt.X + 2, downPt.Y + 1);
            now += dt;
            if (guard.FilterPress(now, dt, 0, true, jitterPt, PointerKind.Arrow, false, false, 1f, true, out tapOut) != 0)
                throw new InvalidOperationException("SmartFilter fired bit 1 while held at " + hz + "Hz");
            now += dt;
            int rel = guard.FilterPress(now, dt, 0, false, jitterPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            if (rel != 1 || tapOut != downPt || guard.HoldYarnActive)
                throw new InvalidOperationException("Short click release failed at " + hz + "Hz: rel=" + rel + " tap=" + tapOut);

            // Drag > 6*dpi cancels pending click.
            now += dt;
            guard.FilterPress(now, dt, 1, true, downPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            var draggedPt = new Point(downPt.X + 10, downPt.Y);
            now += dt;
            guard.FilterPress(now, dt, 0, true, draggedPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            now += dt;
            if (guard.FilterPress(now, dt, 0, false, draggedPt, PointerKind.Arrow, false, false, 1f, true, out tapOut) != 0)
                throw new InvalidOperationException("Drag > 6*dpi failed to cancel pending click at " + hz + "Hz");

            // Right/middle button passes immediately and cancels pending non-chord left hold (>= 50ms).
            now += dt;
            guard.FilterPress(now, dt, 1, true, downPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            now += 0.06;
            int rClick = guard.FilterPress(now, 0.06, 2, true, downPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            now += dt;
            int afterR = guard.FilterPress(now, dt, 0, false, downPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            if (rClick != 2 || afterR != 0)
                throw new InvalidOperationException("Right click pass-through/cancel failed at " + hz + "Hz: r=" + rClick + " after=" + afterR);

            // Simultaneous L+R (rawEdge=3) AND staggered L->R (<39ms) must both preserve pawBoth (3)!
            now += dt;
            int simBoth = guard.FilterPress(now, dt, 3, true, downPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            now += dt;
            int simRel = guard.FilterPress(now, dt, 0, false, downPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            if (simBoth != 3 || simRel != 0)
                throw new InvalidOperationException("Simultaneous L+R pawBoth failed at " + hz + "Hz: sim=" + simBoth + " rel=" + simRel);

            now += dt;
            int stagL = guard.FilterPress(now, dt, 1, true, downPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            double stagDt = Math.Min(dt, 0.025);
            now += stagDt;
            int stagR = guard.FilterPress(now, stagDt, 2, true, downPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            now += dt;
            int stagRel = guard.FilterPress(now, dt, 0, false, downPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            if (stagL != 0 || stagR != 3 || stagRel != 0)
                throw new InvalidOperationException("Staggered L->R (<39ms) pawBoth failed at " + hz + "Hz: L=" + stagL + " R=" + stagR + " rel=" + stagRel);

            // Rapid double-click at coarse frame rate (click 1 release + click 2 press in same tick) must emit BOTH clicks!
            var dcPt1 = new Point(downPt.X, downPt.Y);
            var dcPt2 = new Point(downPt.X + 2, downPt.Y);
            now += dt;
            int dc0 = guard.FilterPress(now, dt, 1, true, dcPt1, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            now += dt;
            int dc1 = guard.FilterPress(now, dt, 1, true, dcPt2, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            Point dcTap1 = tapOut;
            now += dt;
            int dc2 = guard.FilterPress(now, dt, 0, false, dcPt2, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            Point dcTap2 = tapOut;
            if (dc0 != 0 || dc1 != 1 || dcTap1 != dcPt1 || dc2 != 1 || dcTap2 != dcPt2)
                throw new InvalidOperationException("Rapid double-click dropped a click at " + hz + "Hz: " + dc0 + "," + dc1 + "," + dc2);

            // ResetAside() (e.g. while Studio is open) must preserve pending FilterPress click AND active HoldYarnActive!
            now += dt;
            guard.FilterPress(now, dt, 1, true, downPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            guard.ResetAside();
            now += dt;
            int afterAside = guard.FilterPress(now, dt, 0, false, downPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            if (afterAside != 1 || tapOut != downPt)
                throw new InvalidOperationException("ResetAside() wiped pending desktop click at " + hz + "Hz: res=" + afterAside);

            // HoldYarnActive: hold stationary (<= 3*dpi) >= 0.5s on Arrow -> active for 1.2s on release (returns 0).
            guard = new SpaceGuard();
            now = 30.0;
            var holdPt = new Point(work.X + work.Width / 2, work.Y + work.Height / 2);
            guard.FilterPress(now, dt, 1, true, holdPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            double holdStart = now;
            while (now - holdStart < 0.52)
            {
                now += dt;
                guard.FilterPress(now, dt, 0, true, new Point(holdPt.X + 2, holdPt.Y), PointerKind.Arrow, false, false, 1f, true, out tapOut);
            }
            now += dt;
            int holdRel = guard.FilterPress(now, dt, 0, false, new Point(holdPt.X + 2, holdPt.Y), PointerKind.Arrow, false, false, 1f, true, out tapOut);
            if (holdRel != 0 || !guard.HoldYarnActive)
                throw new InvalidOperationException("HoldYarnActive failed to trigger after 0.5s stationary Arrow hold at " + hz + "Hz");
            double yarnStart = now;
            while (now - yarnStart < 1.05)
            {
                now += dt;
                guard.FilterPress(now, dt, 0, false, new Point(holdPt.X + 2, holdPt.Y), PointerKind.Arrow, false, false, 1f, true, out tapOut);
                if (!guard.HoldYarnActive)
                    throw new InvalidOperationException("HoldYarnActive expired early at " + hz + "Hz: dt=" + (now - yarnStart));
            }
            now = yarnStart + 1.25;
            guard.FilterPress(now, dt, 0, false, new Point(holdPt.X + 2, holdPt.Y), PointerKind.Arrow, false, false, 1f, true, out tapOut);
            if (guard.HoldYarnActive)
                throw new InvalidOperationException("HoldYarnActive did not expire after 1.2s at " + hz + "Hz");

            // HoldYarnActive canceled if dragged > 3*dpi DURING the 0.5s hold.
            guard = new SpaceGuard();
            now = 40.0;
            guard.FilterPress(now, dt, 1, true, holdPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            holdStart = now;
            while (now - holdStart < 0.55)
            {
                now += dt;
                Point cur = (now - holdStart > 0.25) ? new Point(holdPt.X + 4, holdPt.Y) : holdPt;
                guard.FilterPress(now, dt, 0, true, cur, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            }
            now += dt;
            int movedRel = guard.FilterPress(now, dt, 0, false, new Point(holdPt.X + 4, holdPt.Y), PointerKind.Arrow, false, false, 1f, true, out tapOut);
            if (guard.HoldYarnActive || movedRel != 0)
                throw new InvalidOperationException("HoldYarnActive was not canceled when dragged > 3*dpi at " + hz + "Hz");

            // HoldYarnActive canceled immediately AFTER activation by >3*dpi move, scroll, type, right-click, or Text/Precise.
            for (int mode = 0; mode < 5; mode++)
            {
                guard = new SpaceGuard();
                now = 50.0 + mode * 5.0;
                guard.FilterPress(now, dt, 1, true, holdPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
                for (int i = 0; i < (int)Math.Ceiling(0.54 / dt); i++)
                {
                    now += dt;
                    guard.FilterPress(now, dt, 0, true, holdPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
                }
                now += dt;
                guard.FilterPress(now, dt, 0, false, holdPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
                if (!guard.HoldYarnActive)
                    throw new InvalidOperationException("HoldYarnActive setup failed for cancel mode " + mode + " at " + hz + "Hz");
                now += dt;
                Point cPt = mode == 0 ? new Point(holdPt.X + 5, holdPt.Y) : holdPt;
                bool cScroll = mode == 1;
                bool cType = mode == 2;
                int cEdge = mode == 3 ? 2 : 0;
                PointerKind cKind = mode == 4 ? PointerKind.Precise : PointerKind.Arrow;
                guard.FilterPress(now, dt, cEdge, false, cPt, cKind, cScroll, cType, 1f, true, out tapOut);
                if (guard.HoldYarnActive)
                    throw new InvalidOperationException("HoldYarnActive did not cancel on mode " + mode + " at " + hz + "Hz");
            }
        }

        // DPI-scaled thresholds (dpi=1.5: 3*dpi=4.5, 6*dpi=9.0) + out-of-WorkingArea guard.
        {
            guard = new SpaceGuard();
            double now = 100.0;
            Point tapOut;
            var centerPt = new Point(work.X + work.Width / 2, work.Y + work.Height / 2);
            guard.FilterPress(now, 0.02, 1, true, centerPt, PointerKind.Arrow, false, false, 1.5f, true, out tapOut);
            for (int i = 0; i < 28; i++)
            {
                now += 0.02;
                guard.FilterPress(now, 0.02, 0, true, new Point(centerPt.X + 4, centerPt.Y), PointerKind.Arrow, false, false, 1.5f, true, out tapOut);
            }
            now += 0.02;
            int dpiRel = guard.FilterPress(now, 0.02, 0, false, new Point(centerPt.X + 4, centerPt.Y), PointerKind.Arrow, false, false, 1.5f, true, out tapOut);
            if (dpiRel != 0 || !guard.HoldYarnActive)
                throw new InvalidOperationException("HoldYarnActive did not honor 3*dpi (4px <= 4.5px at dpi=1.5)");

            // Point strictly outside WorkingArea must NOT activate HoldYarnActive.
            guard = new SpaceGuard();
            now = 110.0;
            var outPt = new Point(work.X + work.Width / 2, work.Bottom + 500);
            guard.FilterPress(now, 0.02, 1, true, outPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            for (int i = 0; i < 30; i++)
            {
                now += 0.02;
                guard.FilterPress(now, 0.02, 0, true, outPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            }
            now += 0.02;
            guard.FilterPress(now, 0.02, 0, false, outPt, PointerKind.Arrow, false, false, 1f, true, out tapOut);
            if (guard.HoldYarnActive)
                throw new InvalidOperationException("HoldYarnActive activated outside WorkingArea");
        }

        Kitten.RunMotionSelfTest();
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Surface { public int type, width, height, stride; public ushort planes, depth; public IntPtr bits; }

    [DllImport("gdi32.dll")] static extern IntPtr GetCurrentObject(IntPtr dc, int type);
    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] static extern int GetObject(IntPtr handle, int size, ref Surface info);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int op);
}
