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

    public bool Selecting { get { return selecting; } }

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

    public void Reset()
    {
        offset = PointF.Empty;
        textFor = arrowFor = typingUntil = 0;
        yielding = selecting = Choosing = false;
        Forget();
    }

    void Forget()
    {
        lock (gate) { generation++; found = null; lower = 0; }
        stale = true;
        wantSample = true;
    }

    // A null kind means the pointer is hidden, which many editors do while the user types.
    public PointF Step(double now, double dt, Point cursor, PointerKind? kind, bool pressed, bool held, bool scrolled, bool typed,
        PointF pet, float unit, float dpi, bool avoidText, bool findSpace)
    {
        wanted = false;
        double slack = now < typingUntil ? Kitten.PointerSlack * dpi : 3;
        bool pointerMoved = Distance(cursor, last) > slack;
        if (pointerMoved || pressed || scrolled) { typingUntil = 0; Choosing = false; }
        else if (typed)
        {
            if (now >= typingUntil) Choosing = findSpace && (wantSample || sampling);
            typingUntil = now + Kitten.KeyboardHold;
        }
        // While the user types the pet keeps its place, and only text arriving there makes it move.
        bool typing = now < typingUntil;

        // A pointer that is not being moved says nothing new, whatever shape the program gives it meanwhile.
        if (pointerMoved) stillSince = now;
        if (typing || now - stillSince > .5) { }
        else if (kind == PointerKind.Arrow) { arrowFor += dt; textFor = 0; }
        else if (kind.HasValue) { textFor += dt; arrowFor = 0; }
        // The pointer flickers between the I-beam and the arrow from line to line, so leaving takes longer than entering.
        if (textFor > .12) yielding = true;
        else if (arrowFor > .30) yielding = false;

        if (pressed && avoidText && kind == PointerKind.Text)
        {
            selecting = true;
            parked = new PointF(cursor.X + offset.X, cursor.Y + offset.Y);
        }
        if (selecting && (!held || !avoidText)) selecting = false;
        if (selecting)
        {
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
                Sample(cursor, there ? pet : Destination(cursor, pet, unit, Pursuit.Radius), there ? pet : Destination(cursor, pet, unit, Kitten.SitRadius), unit, dpi, avoidText && yielding, there);
            }
            else if (Choosing) Choosing = sampling;
            else if (watch && !wantSample && Prepared())
            {
                sampledAt = now;
                Watch(now, cursor, pet, unit, dpi, true, typing);
            }
            if (spot.HasValue) spot = new PointF(spot.Value.X - from.X, spot.Value.Y - from.Y);
        }
        else
        {
            Choosing = false;
            if (watch) { sampledAt = now; Watch(now, cursor, pet, unit, dpi, false, typing); }
        }

        if (!wanted && !sampling && frames > 0) Uncover();

        PointF goal = PointF.Empty;
        if (spot.HasValue) goal = spot.Value;
        else if (avoidText && under > 0) goal = new PointF(0, under - cursor.Y);
        else if (avoidText && yielding) goal = Aside(cursor, unit, dpi, Screen.FromPoint(cursor).WorkingArea);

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
    static PointF Aside(Point cursor, float unit, float dpi, Rectangle work)
    {
        float under = 24 * dpi + Above * unit;
        return new PointF(0, cursor.Y + under + Below * unit <= work.Bottom ? under : -(18 * dpi + Below * unit));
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
        var own = Rectangle.FromLTRB((int)(pet.X - HalfWidth * 1.5f * unit), (int)(pet.Y - Above * 1.2f * unit), (int)(pet.X + HalfWidth * 1.5f * unit), (int)(pet.Y + Below * 1.5f * unit));
        var work = Screen.FromPoint(cursor).WorkingArea;
        var area = Rectangle.Intersect(work, own.IntersectsWith(work) ? Rectangle.Union(near, own) : near);
        // On a fixed grid, so that a place keeps its cells when the pointer trembles.
        Func<int, int> grid = v => (int)Math.Ceiling(v / (double)Cell) * Cell;
        return Rectangle.FromLTRB(grid(area.Left), grid(area.Top), Math.Max(grid(area.Left), grid(area.Right - Cell + 1)), Math.Max(grid(area.Top), grid(area.Bottom - Cell + 1)));
    }

    // Reading the desktop waits for the compositor, so it never runs on the render thread. Nothing is kept or sent.
    void Sample(Point cursor, PointF pet, PointF farther, float unit, float dpi, bool overText, bool resting)
    {
        bool room = Choosing;
        int ticket;
        lock (gate) { ticket = generation; anchor = cursor; }
        sampling = true;
        bool away = !offset.IsEmpty;
        Rectangle area = Surroundings(cursor, pet, unit, dpi, 1), wide = Surroundings(cursor, pet, unit, dpi, 1.8f);
        ThreadPool.QueueUserWorkItem(delegate
        {
            PointF? spot = null;
            try
            {
                if (Look(area))
                {
                    Rectangle textCursor = DesktopSense.ReadTextCursor();
                    spot = Choose(sheet, cursor, pet, resting, away, unit, dpi, overText, room, textCursor);
                    // A page of solid text: its margins may be further away. The view is wider only this once.
                    if (Under(spot ?? pet, unit) > Blank && Look(wide)) spot = Choose(sheet, cursor, pet, resting, away, unit, dpi, overText, room, textCursor);
                    // It may sit down sooner than expected; with text there it has to be told to come closer.
                    if (!spot.HasValue && Under(farther, unit) > Blank && Under(pet, unit) <= Blank) spot = pet;
                }
            }
            catch (OutOfMemoryException) { }
            finally
            {
                lock (gate)
                    if (ticket == generation) { found = spot; anchor = cursor; }
                Finished();
            }
        });
    }

    // Looks at the place the pet already has, because the page changes there without the pointer being touched.
    void Watch(double time, Point cursor, PointF pet, float unit, float dpi, bool readScreen, bool typing)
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
                if (!live) textCursor = Rectangle.Empty;
                PointF? spot = seen ? Notice(time, cursor, pet, unit, dpi, textCursor) : null;
                lock (gate)
                {
                    if (ticket != generation) return;
                    if (spot.HasValue) { found = spot; anchor = cursor; }
                    else if (!readScreen && Meets(Body(pet.X, pet.Y, unit), Ahead(textCursor, dpi)))
                    {
                        float clear = Later(textCursor, dpi).Bottom + 4 * dpi + Above * unit;
                        if (clear + Below * unit <= work.Bottom) lower = clear;
                    }
                }
            }
            catch (OutOfMemoryException) { }
            finally { Finished(); }
        });
    }

    // How much of the page a pet standing there covers.
    double Under(PointF feet, float unit)
    {
        return Busy(Totals(sheet.now, sheet.cols, sheet.rows), sheet.cols, sheet.rows, feet.X - sheet.area.X, feet.Y - sheet.area.Y, HalfWidth * unit, Above * unit, Below * unit);
    }

    // The typed line is reason enough to leave at once; anything else has to be there twice, so that a passing tooltip
    // does not chase the pet. Null keeps the place.
    PointF? Notice(double time, Point cursor, PointF pet, float unit, float dpi, Rectangle textCursor)
    {
        covered = Under(pet, unit) > Blank ? covered + 1 : 0;
        bool reached = Meets(Body(pet.X, pet.Y, unit), Ahead(textCursor, dpi));
        if (time < nextMove || !reached && covered < 2) return null;
        // First a place that has stayed clear; one that is clear just now will do when the page has come to rest.
        PointF? spot = Choose(sheet, cursor, pet, true, true, unit, dpi, false, true, textCursor);
        if ((!spot.HasValue || Distance(spot.Value, pet) <= Cell) && sheet.calm >= 2)
        {
            sheet.trail = sheet.now;
            spot = Choose(sheet, cursor, pet, true, true, unit, dpi, false, true, textCursor);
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
        int[] pixels = Grab(area);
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

    static RectangleF Body(float x, float y, float unit)
    {
        return RectangleF.FromLTRB(x - HalfWidth * unit, y - Above * unit, x + HalfWidth * unit, y + Below * unit);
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
    static PointF? Choose(Sheet page, Point cursor, PointF pet, bool resting, bool away, float unit, float dpi, bool overText, bool writing, Rectangle textCursor)
    {
        Rectangle area = page.area;
        int cols = page.cols, rows = page.rows;
        float left = HalfWidth * unit, top = Above * unit, bottom = Below * unit;
        float shortBy = (float)Kitten.AsideRadius * unit;
        double ignored = resting ? (Kitten.AsideRadius + Kitten.AsideSlack) * unit : 0; // the pet would not get up for it
        RectangleF ahead = Ahead(textCursor, dpi), later = Later(textCursor, dpi);
        int[] sum = Totals(page.now, cols, rows);

        float cx = cursor.X - area.X, cy = cursor.Y - area.Y, keep = 16 * dpi;
        float px = pet.X - area.X, py = pet.Y - area.Y;
        double here = Busy(sum, cols, rows, px, py, left, top, bottom);
        bool typedOn = Meets(Body(pet.X, pet.Y, unit), ahead);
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
                RectangleF body = Body(area.X + x, area.Y + y, unit);
                if (Touches(x, y, left, top, bottom, cx, cy, keep) || Meets(body, ahead)) continue;
                if (Distance(new PointF(x, y), new PointF(px, py)) < ignored) continue;
                double busy = Busy(sum, cols, rows, x, y, left, top, bottom);
                double far = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / Math.Max(300 * unit, 300 * dpi);
                double cost = busy + .06 * far;
                if (busy > Blank) cost += .1; // a longer walk is better than standing on text
                // The pet stops a little short of the place it is sent to.
                cost += .05 * Math.Min(1, Busy(sum, cols, rows, x, y, left + shortBy, top, bottom) / Blank);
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

    static Sheet Read(int[] pixels, Rectangle area) { return Read(pixels, area, new HashSet<int>(), null); }

    public static void RunSelfTest()
    {
        const int W = 640, H = 480;
        var area = new Rectangle(104, 48, W, H);
        var cursor = new Point(104 + 250, 48 + 150);
        var beside = new PointF(cursor.X + 30, cursor.Y + 16);
        var clean = new int[W * H];
        for (int i = 0; i < clean.Length; i++) clean[i] = 0xFFFFFF;
        if (Choose(Read(clean, area), cursor, beside, false, false, 1f, 1f, false, false, Rectangle.Empty) != null)
            throw new InvalidOperationException("SpaceGuard moved the pet off an empty page");
        // Lines of text everywhere except the right-hand margin.
        var page = (int[])clean.Clone();
        for (int y = 0; y < H; y++)
            for (int x = 0; x < 420; x++)
                if (y % 18 < 9 && x % 6 < 2) page[y * W + x] = 0;
        float margin = area.X + 420 - Cell;
        PointF? spot = Choose(Read(page, area), cursor, beside, false, false, 1f, 1f, false, false, Rectangle.Empty);
        if (spot == null || spot.Value.X - HalfWidth < margin)
            throw new InvalidOperationException("SpaceGuard ignored the empty margin: " + spot);
        if (Choose(Read(page, area), cursor, spot.Value, false, true, 1f, 1f, false, false, Rectangle.Empty) != spot)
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
            if (guard.Notice(at += .5, cursor, seat, 1f, 1f, Rectangle.Empty) != null)
                throw new InvalidOperationException("SpaceGuard left a place nothing had reached");
        }
        var wide = (int[])clean.Clone();
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                if (y > 200 && y % 18 < 9 && x % 6 < 2) wide[y * W + x] = 0;
        look(wide);
        if (guard.Notice(at += .5, cursor, seat, 1f, 1f, Rectangle.Empty) != null)
            throw new InvalidOperationException("SpaceGuard ran from a single look");
        look(wide);
        spot = guard.Notice(at += .5, cursor, seat, 1f, 1f, Rectangle.Empty);
        if (spot == null || spot.Value.Y + Below > area.Y + 200 + Cell)
            throw new InvalidOperationException("SpaceGuard sat still while text ran under the pet: " + spot);
        // An unknown text cursor is not the corner of the screen; a known one announces the line before it gets there.
        guard = new SpaceGuard { sheet = Read(clean, new Rectangle(0, 0, W, H)) };
        if (guard.Notice(at += .5, cursor, new PointF(20, 40), 1f, 1f, Rectangle.Empty) != null)
            throw new InvalidOperationException("SpaceGuard took an unknown text cursor for the corner of the screen");
        guard = new SpaceGuard { sheet = Read(clean, area) };
        var typedAt = new Rectangle((int)seat.X - 100, (int)seat.Y - 40, 1, 18);
        spot = guard.Notice(at, cursor, seat, 1f, 1f, typedAt);
        if (spot == null || Body(spot.Value.X, spot.Value.Y, 1f).IntersectsWith(Later(typedAt, 1f)))
            throw new InvalidOperationException("SpaceGuard ignored the text cursor: " + spot);
        // A column narrower than the pet, all of it hidden, still shows above and below.
        var column = (int[])clean.Clone();
        for (int y = 0; y < H; y++)
            for (int x = -30; x < 30; x++)
                if (y % 18 < 9 && (x + 30) % 6 < 2) column[y * W + (int)seat.X - area.X + x] = 0;
        guard = new SpaceGuard();
        look(column);
        if (Choose(guard.sheet, cursor, seat, false, false, 1f, 1f, false, false, Rectangle.Empty) == null)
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
            PointF? walk = guard.Notice(at += .5, cursor, seat, 1f, 1f, Rectangle.Empty);
            if (walk.HasValue) { walks++; seat = walk.Value; }
        }
        if (walks > 2) throw new InvalidOperationException("SpaceGuard paced up and down in a scrolling page: " + walks);

        // Over text the pet stands clear of the line; a selection holds it still; leaving the text brings it back.
        guard = new SpaceGuard();
        var work = Screen.PrimaryScreen.WorkingArea;
        var p = new Point(work.X + work.Width / 2, work.Y + work.Height / 3);
        double t = 1;
        PointF o = PointF.Empty;
        for (int i = 0; i < 60; i++) o = guard.Step(t += .016, .016, p, PointerKind.Text, false, false, false, false, p, 1f, 1f, true, false);
        if (o.Y - Above < 20) throw new InvalidOperationException("SpaceGuard covers the line under the pointer: " + o);
        float stand = p.X + o.X;
        guard.Step(t += .016, .016, p, PointerKind.Text, true, true, false, false, p, 1f, 1f, true, false);
        for (int i = 0; i < 40; i++) { p.X += 5; o = guard.Step(t += .016, .016, p, PointerKind.Text, false, true, false, false, p, 1f, 1f, true, false); }
        if (!guard.Selecting || Math.Abs(p.X + o.X - stand) > .5f) throw new InvalidOperationException("SpaceGuard followed a text selection");
        // Typing holds the pet in place even though the editor changes or hides the pointer.
        for (int i = 0; i < 60; i++) o = guard.Step(t += .016, .016, p, PointerKind.Text, false, false, false, false, p, 1f, 1f, true, false);
        PointF held = o;
        for (int i = 0; i < 90; i++) o = guard.Step(t += .016, .016, p, i < 45 ? PointerKind.Arrow : (PointerKind?)null, false, false, false, i % 9 == 0, p, 1f, 1f, true, false);
        if (Distance(o, held) > .5) throw new InvalidOperationException("SpaceGuard moved the pet while typing: " + o);
        t += Kitten.KeyboardHold;
        for (int i = 0; i < 90; i++) o = guard.Step(t += .016, .016, i < 40 ? new Point(p.X += 4, p.Y) : p, PointerKind.Arrow, false, false, false, false, p, 1f, 1f, true, false);
        if (guard.Selecting || !o.IsEmpty) throw new InvalidOperationException("SpaceGuard did not release the pet: " + o);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Surface { public int type, width, height, stride; public ushort planes, depth; public IntPtr bits; }

    [DllImport("gdi32.dll")] static extern IntPtr GetCurrentObject(IntPtr dc, int type);
    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] static extern int GetObject(IntPtr handle, int size, ref Surface info);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int op);
}
