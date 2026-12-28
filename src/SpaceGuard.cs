using System;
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
    Point anchor, last;
    double textFor, arrowFor, stillSince, sampledAt = -10, typingUntil;
    bool yielding, selecting, wantSample = true;
    volatile bool sampling;
    int generation;
    int keys;       // pressed since the page was last looked at
    int arrivals;   // looks in a row that found fresh typing at the pet
    int[] page;     // the page at the previous look, in cells of pageArea
    Rectangle pageArea;

    public bool Selecting { get { return selecting; } }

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
        lock (gate) { generation++; found = null; }
        wantSample = true;
    }

    // A null kind means the pointer is hidden, which many editors do while the user types.
    public PointF Step(double now, double dt, Point cursor, PointerKind? kind, bool pressed, bool held, bool scrolled, bool typed, bool seated,
        PointF pet, bool petInCapture, float unit, float dpi, bool avoidText, bool findSpace)
    {
        double slack = now < typingUntil ? Kitten.PointerSlack * dpi : 3;
        bool pointerMoved = Distance(cursor, last) > slack;
        if (pointerMoved || pressed || scrolled) { typingUntil = 0; Choosing = false; }
        else if (typed)
        {
            if (now >= typingUntil) { Choosing = findSpace && (wantSample || sampling); page = null; }
            keys++;
            typingUntil = now + Kitten.KeyboardHold;
        }
        // Once seated the pet keeps its place, and only the user's own text arriving there makes it move.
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

        PointF? spot = null;
        if (findSpace)
        {
            Point from;
            lock (gate) { spot = found; from = anchor; }
            if (wantSample && !held && !sampling && (Choosing || !typing && now - stillSince > .55 && now - sampledAt > 1.0))
            {
                sampledAt = now; wantSample = false;
                Sample(cursor, pet, petInCapture, unit, dpi, avoidText && yielding, 0);
            }
            else if (Choosing) Choosing = sampling;
            else if (typing && seated && keys > 0 && !petInCapture && !sampling && now - sampledAt > .6)
            {
                sampledAt = now;
                Sample(cursor, pet, false, unit, dpi, false, keys);
                keys = 0;
            }
            if (spot.HasValue) spot = new PointF(spot.Value.X - from.X, spot.Value.Y - from.Y);
        }
        else Choosing = false;

        PointF goal = PointF.Empty;
        if (spot.HasValue) goal = spot.Value;
        else if (avoidText && yielding) goal = Aside(cursor, unit, dpi, Screen.FromPoint(cursor).WorkingArea);

        float gx = goal.X - offset.X, gy = goal.Y - offset.Y;
        double gap = Math.Sqrt(gx * gx + gy * gy);
        double step = Math.Min(2400, Math.Max(260 * dpi, gap * 6)) * dt;
        offset = gap <= step ? goal : new PointF(offset.X + (float)(gx * step / gap), offset.Y + (float)(gy * step / gap));
        return offset;
    }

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

    // Reading the desktop waits for the compositor, so it never runs on the render thread. Nothing is kept or sent.
    void Sample(Point cursor, PointF pet, bool petInCapture, float unit, float dpi, bool overText, int typedKeys)
    {
        bool writing = typedKeys > 0, room = Choosing;
        int ticket;
        lock (gate) { ticket = generation; if (!writing) anchor = cursor; }
        sampling = true;
        bool away = !offset.IsEmpty;
        var area = Rectangle.Intersect(Screen.FromPoint(cursor).WorkingArea,
            Rectangle.FromLTRB(cursor.X - (int)(300 * unit), cursor.Y - (int)(230 * unit), cursor.X + (int)(300 * unit), cursor.Y + (int)(230 * unit)));
        ThreadPool.QueueUserWorkItem(delegate
        {
            PointF? spot = null;
            try
            {
                int[] pixels = Grab(area);
                if (pixels != null)
                    spot = writing ? Escape(pixels, area, cursor, pet, unit, dpi, typedKeys) : Choose(pixels, area, cursor, pet, petInCapture, away, unit, dpi, overText, room);
            }
            catch (OutOfMemoryException) { }
            finally
            {
                lock (gate)
                    if (ticket == generation && (spot.HasValue || !writing))
                    {
                        found = spot; anchor = cursor;
                    }
                sampling = false;
            }
        });
    }

    // Text the user types shows up as a small patch that fits the keys pressed since the last look. Anything larger is
    // the page scrolling or a program printing, which is no reason to leave. Two looks in a row rule out a coincidence.
    PointF? Escape(int[] pixels, Rectangle area, Point cursor, PointF pet, float unit, float dpi, int typedKeys)
    {
        int cols = area.Width / Cell, rows = area.Height / Cell;
        if (cols < 4 || rows < 4) return null;
        int[] before = pageArea == area ? page : null, now = Detail(pixels, area, cols, rows);
        page = now; pageArea = area;
        if (before == null) { arrivals = 0; return null; }
        float half = HalfWidth * unit, near = 20 * dpi;
        int fresh = 0, atPet = 0;
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                if (now[r * cols + c] == 0 || before[r * cols + c] != 0) continue;
                fresh++;
                float x = area.X + (c + .5f) * Cell, y = area.Y + (r + .5f) * Cell;
                if (x > pet.X - half - near && x < pet.X + half && y > pet.Y - Above * unit && y < pet.Y + Below * unit) atPet++;
            }
        const double Letter = 5; // cells one character may touch at 96 dpi, generously
        if (atPet == 0 || fresh > (typedKeys + 3) * Letter * dpi * dpi) { arrivals = 0; return null; }
        if (++arrivals < 2) return null;
        arrivals = 0; page = null;
        return Choose(pixels, area, cursor, pet, false, true, unit, dpi, false, true);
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
    internal static PointF? Choose(int[] pixels, Rectangle area, Point cursor, PointF pet, bool petInCapture, bool away, float unit, float dpi, bool overText, bool writing)
    {
        int cols = area.Width / Cell, rows = area.Height / Cell;
        if (cols < 4 || rows < 4) return null;
        int[] cells = Detail(pixels, area, cols, rows);

        float left = HalfWidth * unit, top = Above * unit, bottom = Below * unit;
        if (petInCapture)
        {
            // The pet hides what is behind it: assume the page continues from both sides.
            int c0 = Clamp((int)((pet.X - area.X - left * 1.3f) / Cell), cols), c1 = Clamp((int)((pet.X - area.X + left * 1.3f) / Cell) + 1, cols);
            int r0 = Clamp((int)((pet.Y - area.Y - top * 1.2f) / Cell), rows), r1 = Clamp((int)((pet.Y - area.Y + bottom * 1.5f) / Cell) + 1, rows);
            for (int r = r0; r < r1; r++)
            {
                int before = cells[r * cols + Math.Max(0, c0 - 1)], after = cells[r * cols + Math.Min(cols - 1, c1)];
                for (int c = c0; c < c1; c++) cells[r * cols + c] = (before + after) / 2;
            }
        }

        int[] sum = Totals(cells, cols, rows);

        float cx = cursor.X - area.X, cy = cursor.Y - area.Y, keep = 16 * dpi;
        float px = pet.X - area.X, py = pet.Y - area.Y;
        double here = Busy(sum, cols, rows, px, py, left, top, bottom);
        if (here <= Blank)
        {
            // Already clear: stay put, whether beside the pointer or in a place found earlier.
            if (!away && !overText) return null;
            if (away && !Touches(px, py, left, top, bottom, cx, cy, keep)) return pet;
        }

        PointF best = PointF.Empty;
        double bestCost = double.MaxValue, bestBusy = 1;
        for (float y = top; y + bottom <= area.Height; y += Cell * 2)
            for (float x = left; x + left <= area.Width; x += Cell * 2)
            {
                if (Touches(x, y, left, top, bottom, cx, cy, keep)) continue;
                double busy = Busy(sum, cols, rows, x, y, left, top, bottom);
                double far = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / (300 * unit);
                double cost = busy + .06 * far;
                // Writing runs on to the right and down: leave it room, or the pet would be moving again a line later.
                if (writing) cost += .1 * Math.Min(1, Busy(sum, cols, rows, x - left, y, left * 2, top * 2, bottom) / Blank);
                if (cost < bestCost) { bestCost = cost; bestBusy = busy; best = new PointF(area.X + x, area.Y + y); }
            }
        bool worthIt = bestCost < double.MaxValue && (bestBusy <= Blank || bestBusy < here * .4);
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
        int n = 0;
        for (int y = y0; y < y0 + cell; y += 2)
            for (int x = x0; x < x0 + cell; x += 2)
            {
                int c = Light(px[y * w + x]);
                int right = Light(px[y * w + Math.Min(w - 1, x + 2)]), down = Light(px[Math.Min(h - 1, y + 2) * w + x]);
                if (Math.Abs(c - right) > 22 || Math.Abs(c - down) > 22) n++;
            }
        return n;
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

    public static void RunSelfTest()
    {
        const int W = 640, H = 480;
        var area = new Rectangle(100, 50, W, H);
        var cursor = new Point(100 + 250, 50 + 150);
        var beside = new PointF(cursor.X + 30, cursor.Y + 16);
        var page = new int[W * H];
        for (int i = 0; i < page.Length; i++) page[i] = 0xFFFFFF;
        if (Choose(page, area, cursor, beside, false, false, 1f, 1f, false, false) != null)
            throw new InvalidOperationException("SpaceGuard moved the pet off an empty page");
        // Lines of text everywhere except the right-hand margin.
        for (int y = 0; y < H; y++)
            for (int x = 0; x < 420; x++)
                if (y % 18 < 9 && x % 6 < 2) page[y * W + x] = 0;
        PointF? spot = Choose(page, area, cursor, beside, false, false, 1f, 1f, false, false);
        if (spot == null || spot.Value.X - HalfWidth < 100 + 420 - 8)
            throw new InvalidOperationException("SpaceGuard ignored the empty margin: " + spot);
        if (Choose(page, area, cursor, spot.Value, false, true, 1f, 1f, false, false) != spot)
            throw new InvalidOperationException("SpaceGuard left a clear place it had already found");

        // Over text the pet stands clear of the line; a selection holds it still; leaving the text brings it back.
        var guard = new SpaceGuard();
        var work = Screen.PrimaryScreen.WorkingArea;
        var p = new Point(work.X + work.Width / 2, work.Y + work.Height / 3);
        double t = 1;
        PointF o = PointF.Empty;
        for (int i = 0; i < 60; i++) o = guard.Step(t += .016, .016, p, PointerKind.Text, false, false, false, false, false, p, false, 1f, 1f, true, false);
        if (o.Y - Above < 20) throw new InvalidOperationException("SpaceGuard covers the line under the pointer: " + o);
        float stand = p.X + o.X;
        guard.Step(t += .016, .016, p, PointerKind.Text, true, true, false, false, false, p, false, 1f, 1f, true, false);
        for (int i = 0; i < 40; i++) { p.X += 5; o = guard.Step(t += .016, .016, p, PointerKind.Text, false, true, false, false, false, p, false, 1f, 1f, true, false); }
        if (!guard.Selecting || Math.Abs(p.X + o.X - stand) > .5f) throw new InvalidOperationException("SpaceGuard followed a text selection");
        // Typing holds the pet in place even though the editor changes or hides the pointer.
        for (int i = 0; i < 60; i++) o = guard.Step(t += .016, .016, p, PointerKind.Text, false, false, false, false, false, p, false, 1f, 1f, true, false);
        PointF held = o;
        for (int i = 0; i < 90; i++) o = guard.Step(t += .016, .016, p, i < 45 ? PointerKind.Arrow : (PointerKind?)null, false, false, false, i % 9 == 0, false, p, false, 1f, 1f, true, false);
        if (Distance(o, held) > .5) throw new InvalidOperationException("SpaceGuard moved the pet while typing: " + o);
        t += Kitten.KeyboardHold;
        for (int i = 0; i < 90; i++) o = guard.Step(t += .016, .016, i < 40 ? new Point(p.X += 4, p.Y) : p, PointerKind.Arrow, false, false, false, false, false, p, false, 1f, 1f, true, false);
        if (guard.Selecting || !o.IsEmpty) throw new InvalidOperationException("SpaceGuard did not release the pet: " + o);
    }

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int op);
}
