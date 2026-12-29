using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Stage 2 (Audited & Hardened — Items 10-12): Presentation, Teaching & Recording Suite
// - Live Screen Draw (per-pixel alpha UpdateLayeredWindow, single-step Clear Undo, cached GDI, stroke HUD)
// - Spotlight Overlay (dirty-bbox partial pixel update, verified DIB error guards, WM_NCDESTROY safe)
// - Live Magnifier Lens (Format32bppRgb, OBS/Zoom visible via smart non-overlapping offset, cached GDI+)
// - Presentation HUD (zero-GC static arrays, AltGr password-safe filter, static-pill skip, multi-monitor ripples)

// ===================== ITEM 10: LIVE SCREEN DRAW OVERLAY =====================
sealed class LiveScreenDrawOverlay : Form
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

    static readonly Color[] Colors =
    {
        Color.FromArgb(238, 62, 62),
        Color.FromArgb(234, 126, 54),
        Color.FromArgb(245, 200, 38),
        Color.FromArgb(46, 188, 112),
        Color.FromArgb(52, 146, 245),
        Color.FromArgb(255, 255, 255)
    };

    readonly SnipAnnotationEngineV2 engine = new SnipAnnotationEngineV2();
    readonly int langId;
    readonly Rectangle monBounds;
    readonly Font barFont;
    readonly StringFormat fmtC;
    readonly SolidBrush barBgBrush, whiteBrush;
    readonly Pen barRimPen, swRimPen;
    readonly Stopwatch redrawClock = Stopwatch.StartNew();

    SnipAnnotationKind activeTool = SnipAnnotationKind.Freehand;
    Color activeColor = Colors[0];
    float strokeW = 3.5f;
    SnipAnnotationItem draft;
    double lastRedrawMs = -100;
    bool hasShown;

    IntPtr dc, dib, bits, prevObj;
    Bitmap surface;
    struct Btn { public Rectangle Rect; public string Tag; public int Id; }
    readonly List<Btn> btns = new List<Btn>();
    Rectangle barRect;

    public LiveScreenDrawOverlay(int lang)
    {
        langId = lang;
        monBounds = Screen.FromPoint(Cursor.Position).Bounds;

        barFont = new Font("Segoe UI", 10.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        barBgBrush = new SolidBrush(Color.FromArgb(242, 24, 26, 36));
        whiteBrush = new SolidBrush(Color.White);
        barRimPen = new Pen(Color.FromArgb(140, 234, 126, 54), 1.5f);
        swRimPen = new Pen(Color.FromArgb(150, 255, 255, 255), 1.1f);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Bounds = monBounds;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        Cursor = Cursors.Cross;
        Text = "MyCursorPet Live Screen Draw";

        AllocateSurface(monBounds.Width, monBounds.Height);
        Shown += delegate { hasShown = true; Bounds = monBounds; Redraw(true); Activate(); };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80000 | 0x80 | 0x8;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DesktopSense.HardenLayeredHwnd(Handle);
        if (surface != null) Redraw(true);
    }

    protected override void WndProc(ref Message m)
    {
        if (DesktopSense.HandleLayeredWndProc(ref m, Handle, clickThrough: false, noActivate: false, onReset: delegate { Redraw(true); })) return;
        base.WndProc(ref m);
    }

    void AllocateSurface(int w, int h)
    {
        ReleaseSurface();
        if (w <= 0 || h <= 0) return;
        IntPtr newDc = CreateCompatibleDC(IntPtr.Zero);
        if (newDc == IntPtr.Zero) return;
        var hdr = new Header { size = 40, width = w, height = -h, planes = 1, depth = 32 };
        IntPtr newBits;
        IntPtr newDib = CreateDIBSection(newDc, ref hdr, 0, out newBits, IntPtr.Zero, 0);
        if (newDib == IntPtr.Zero || newBits == IntPtr.Zero)
        {
            if (newDib != IntPtr.Zero) DeleteObject(newDib);
            DeleteDC(newDc);
            return;
        }
        IntPtr old = SelectObject(newDc, newDib);
        try
        {
            surface = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, newBits);
            dc = newDc; dib = newDib; bits = newBits; prevObj = old;
        }
        catch (Exception)
        {
            SelectObject(newDc, old);
            DeleteObject(newDib);
            DeleteDC(newDc);
        }
    }

    void ReleaseSurface()
    {
        if (surface != null) { surface.Dispose(); surface = null; }
        if (dc != IntPtr.Zero)
        {
            SelectObject(dc, prevObj);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            DeleteDC(dc);
            dc = IntPtr.Zero; dib = IntPtr.Zero; bits = IntPtr.Zero; prevObj = IntPtr.Zero;
        }
    }

    void Redraw(bool force)
    {
        if (surface == null || !IsHandleCreated) return;
        double nowMs = redrawClock.Elapsed.TotalMilliseconds;
        if (!force && nowMs - lastRedrawMs < 14.0) return;
        lastRedrawMs = nowMs;

        bool vi = langId == 0;
        using (var g = Graphics.FromImage(surface))
        {
            g.Clear(Color.FromArgb(1, 0, 0, 0));
            g.SmoothingMode = SmoothingMode.AntiAlias;

            for (int i = 0; i < engine.Count; i++) DrawLiveItem(g, engine.GetAt(i));
            if (draft != null) DrawLiveItem(g, draft);

            btns.Clear();
            int bw = 594, bh = 42;
            int bx = (monBounds.Width - bw) / 2, by = 14;
            barRect = new Rectangle(bx, by, bw, bh);
            g.FillRectangle(barBgBrush, barRect);
            g.DrawRectangle(barRimPen, barRect);

            int x = bx + 8, y = by + 7;
            string[,] tools =
            {
                { ((int)SnipAnnotationKind.Freehand).ToString(), vi ? "Bút" : "Pen" },
                { ((int)SnipAnnotationKind.Arrow).ToString(), vi ? "Mũi tên" : "Arrow" },
                { ((int)SnipAnnotationKind.Rect).ToString(), vi ? "Vuông" : "Rect" },
                { ((int)SnipAnnotationKind.Ellipse).ToString(), vi ? "Tròn" : "Oval" },
                { ((int)SnipAnnotationKind.Highlighter).ToString(), vi ? "Tô sáng" : "Mark" }
            };
            for (int i = 0; i < tools.GetLength(0); i++)
            {
                int tid = int.Parse(tools[i, 0]);
                int w = (i == 1 || i == 4) ? 54 : 44;
                var r = new Rectangle(x, y, w, 28);
                using (var br = new SolidBrush((int)activeTool == tid ? Color.FromArgb(234, 126, 54) : Color.FromArgb(46, 50, 64)))
                    g.FillRectangle(br, r);
                g.DrawString(tools[i, 1], barFont, whiteBrush, r, fmtC);
                btns.Add(new Btn { Rect = r, Tag = "tool", Id = tid });
                x += w + 4;
            }

            x += 4;
            for (int i = 0; i < Colors.Length; i++)
            {
                var cr = new Rectangle(x, y + 5, 18, 18);
                using (var br = new SolidBrush(Colors[i])) g.FillEllipse(br, cr);
                g.DrawEllipse(swRimPen, cr);
                if (activeColor.ToArgb() == Colors[i].ToArgb())
                    using (var wp = new Pen(Color.White, 2f)) g.DrawEllipse(wp, cr.X - 2, cr.Y - 2, cr.Width + 4, cr.Height + 4);
                btns.Add(new Btn { Rect = new Rectangle(cr.X - 2, cr.Y - 2, 22, 22), Tag = "color", Id = i });
                x += 22;
            }

            // Stroke width indicator pill (updates visibly on mouse wheel!)
            x += 4;
            var swRect = new Rectangle(x, y, 42, 28);
            using (var br = new SolidBrush(Color.FromArgb(38, 42, 54))) g.FillRectangle(br, swRect);
            g.DrawString(string.Format(CultureInfo.InvariantCulture, "{0:0.#}px", strokeW), barFont, whiteBrush, swRect, fmtC);
            x += 46;

            string[,] acts = { { "undo", "Undo", "60,64,78" }, { "clear", vi ? "Xóa" : "Clr", "60,64,78" }, { "close", "Esc", "190,64,64" } };
            for (int i = 0; i < acts.GetLength(0); i++)
            {
                string[] rgb = acts[i, 2].Split(',');
                var r = new Rectangle(x, y, 42, 28);
                using (var br = new SolidBrush(Color.FromArgb(int.Parse(rgb[0]), int.Parse(rgb[1]), int.Parse(rgb[2]))))
                    g.FillRectangle(br, r);
                g.DrawString(acts[i, 1], barFont, whiteBrush, r, fmtC);
                btns.Add(new Btn { Rect = r, Tag = acts[i, 0] });
                x += 46;
            }
            g.Flush(FlushIntention.Sync);
        }

        DesktopSense.FlushGdi();
        var origin = monBounds.Location;
        var size = monBounds.Size;
        var src = Point.Empty;
        var blend = new Blend { opacity = 255, alpha = 1 };
        if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref src, 0, ref blend, 2))
        {
            if (Visible && !IsDisposed)
            {
                if (hasShown) Close();
                else Hide();
            }
        }
    }

    static void DrawLiveItem(Graphics g, SnipAnnotationItem it)
    {
        float w = Math.Max(2f, it.StrokeWidth);
        if (it.Kind == SnipAnnotationKind.Rect)
        {
            RectangleF r = SnipAnnotationEngineV2.GetItemBounds(it);
            if (r.Width >= 2 && r.Height >= 2)
                using (var p = new Pen(it.Color, w)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
        }
        else if (it.Kind == SnipAnnotationKind.Ellipse)
        {
            RectangleF r = SnipAnnotationEngineV2.GetItemBounds(it);
            if (r.Width >= 2 && r.Height >= 2)
                using (var p = new Pen(it.Color, w)) g.DrawEllipse(p, r);
        }
        else if (it.Kind == SnipAnnotationKind.Arrow)
        {
            float dx = it.End.X - it.Start.X, dy = it.End.Y - it.Start.Y;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 4f) return;
            float hl = Math.Max(14f, w * 4f), hw = hl * 0.55f, ux = dx / len, uy = dy / len;
            using (var p = new Pen(it.Color, w) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(p, it.Start.X, it.Start.Y, it.End.X - ux * hl * 0.65f, it.End.Y - uy * hl * 0.65f);
            PointF[] tri =
            {
                it.End,
                new PointF(it.End.X - ux * hl - uy * hw, it.End.Y - uy * hl + ux * hw),
                new PointF(it.End.X - ux * hl + uy * hw, it.End.Y - uy * hl - ux * hw)
            };
            using (var br = new SolidBrush(it.Color)) g.FillPolygon(br, tri);
        }
        else if ((it.Kind == SnipAnnotationKind.Freehand || it.Kind == SnipAnnotationKind.Highlighter) && it.Points != null && it.Points.Count >= 2)
        {
            Color col = it.Kind == SnipAnnotationKind.Highlighter ? Color.FromArgb(120, it.Color.R, it.Color.G, it.Color.B) : it.Color;
            float pw = it.Kind == SnipAnnotationKind.Highlighter ? 18f : w;
            using (var p = new Pen(col, pw) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(p, it.Points.ToArray());
        }
    }

    static bool IsValidDraft(SnipAnnotationItem d)
    {
        if (d == null) return false;
        if (d.Kind == SnipAnnotationKind.Freehand || d.Kind == SnipAnnotationKind.Highlighter)
            return d.Points != null && d.Points.Count >= 2;
        float dx = Math.Abs(d.End.X - d.Start.X), dy = Math.Abs(d.End.Y - d.Start.Y);
        if (d.Kind == SnipAnnotationKind.Arrow) return dx * dx + dy * dy >= 16f;
        return dx >= 2f && dy >= 2f;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right) { Close(); return; }
        if (e.Button != MouseButtons.Left) return;
        if (barRect.Contains(e.Location))
        {
            for (int i = 0; i < btns.Count; i++)
            {
                if (!btns[i].Rect.Contains(e.Location)) continue;
                if (btns[i].Tag == "tool") activeTool = (SnipAnnotationKind)btns[i].Id;
                else if (btns[i].Tag == "color") activeColor = Colors[btns[i].Id];
                else if (btns[i].Tag == "undo") { Rectangle dummy = Rectangle.Empty; engine.Undo(ref dummy); }
                else if (btns[i].Tag == "clear") engine.Clear(Rectangle.Empty);
                else if (btns[i].Tag == "close") { Close(); return; }
                Redraw(true);
                return;
            }
            return;
        }
        draft = new SnipAnnotationItem { Kind = activeTool, Start = e.Location, End = e.Location, Color = activeColor, StrokeWidth = strokeW };
        if (activeTool == SnipAnnotationKind.Freehand || activeTool == SnipAnnotationKind.Highlighter)
            draft.Points = new List<PointF> { e.Location };
        Redraw(false);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (draft == null) return;
        draft.End = e.Location;
        if (draft.Points != null)
        {
            PointF prev = draft.Points[draft.Points.Count - 1];
            if ((e.X - prev.X) * (e.X - prev.X) + (e.Y - prev.Y) * (e.Y - prev.Y) >= 4f) draft.Points.Add(e.Location);
        }
        Redraw(false);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && draft != null)
        {
            if (IsValidDraft(draft)) engine.Add(draft, Rectangle.Empty);
            draft = null;
            Redraw(true);
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (draft != null) { draft = null; Redraw(true); }
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        strokeW = Math.Max(2f, Math.Min(12f, strokeW + (e.Delta > 0 ? 0.5f : -0.5f)));
        Redraw(true);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) Close();
        else if (e.Control && e.KeyCode == Keys.Z) { Rectangle dummy = Rectangle.Empty; engine.Undo(ref dummy); Redraw(true); }
        else if (!e.Control && !e.Alt && e.KeyCode == Keys.C) { engine.Clear(Rectangle.Empty); Redraw(true); }
        else if (!e.Control && !e.Alt && e.KeyCode == Keys.P) { activeTool = SnipAnnotationKind.Freehand; Redraw(true); }
        else if (!e.Control && !e.Alt && e.KeyCode == Keys.A) { activeTool = SnipAnnotationKind.Arrow; Redraw(true); }
        else if (!e.Control && !e.Alt && e.KeyCode == Keys.R) { activeTool = SnipAnnotationKind.Rect; Redraw(true); }
        else if (!e.Control && !e.Alt && e.KeyCode == Keys.E) { activeTool = SnipAnnotationKind.Ellipse; Redraw(true); }
        else if (!e.Control && !e.Alt && e.KeyCode == Keys.H) { activeTool = SnipAnnotationKind.Highlighter; Redraw(true); }
    }

    protected override void Dispose(bool disposing)
    {
        ReleaseSurface();
        base.Dispose(disposing);
        if (disposing)
        {
            engine.Dispose();
            barFont.Dispose(); fmtC.Dispose();
            barBgBrush.Dispose(); whiteBrush.Dispose();
            barRimPen.Dispose(); swRimPen.Dispose();
        }
    }
}

// ===================== ITEM 11A: CURSOR SPOTLIGHT OVERLAY (PARTIAL DIRTY BBOX UPDATE!) =====================
sealed class SpotlightOverlay : NativeWindow, IDisposable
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

    const int WM_NCDESTROY = 0x0082;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    IntPtr dc, dib, bits, prevObj;
    int bufW, bufH;
    Rectangle monBounds, prevSpotRect;
    Point lastCursor = new Point(int.MinValue, int.MinValue);
    int radius = 145;
    int darkAlpha = 165;
    bool visible, disposed;
    public bool Active { get; private set; }

    public SpotlightOverlay()
    {
        timer.Interval = 16;
        timer.Tick += delegate { Step(); };
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCDESTROY)
        {
            timer.Stop();
            Active = false;
            visible = false;
            ReleaseSurface();
        }
        if (DesktopSense.HandleLayeredWndProc(ref m, Handle, true, delegate { lastCursor = new Point(int.MinValue, int.MinValue); })) return;
        base.WndProc(ref m);
    }

    public void Toggle() { if (Active) Stop(); else Start(); }
    public void AdjustRadius(int delta) { radius = Math.Max(70, Math.Min(340, radius + delta)); lastCursor = new Point(int.MinValue, int.MinValue); }
    public void CycleRadius()
    {
        if (radius < 150) AdjustRadius(170 - radius);
        else if (radius < 230) AdjustRadius(250 - radius);
        else if (radius < 310) AdjustRadius(320 - radius);
        else AdjustRadius(110 - radius);
    }

    public void Start()
    {
        if (disposed) return;
        if (Handle == IntPtr.Zero)
        {
            CreateHandle(new CreateParams
            {
                Caption = "MyCursorPet Spotlight",
                Style = unchecked((int)0x80000000),
                ExStyle = 0x80000 | 0x20 | 0x8 | 0x80 | 0x08000000
            });
            DesktopSense.HardenLayeredHwnd(Handle);
        }
        Active = true;
        lastCursor = new Point(int.MinValue, int.MinValue);
        Step();
        timer.Start();
    }

    public void Stop()
    {
        timer.Stop();
        Active = false;
        if (visible && Handle != IntPtr.Zero) ShowWindow(Handle, 0);
        visible = false;
        ReleaseSurface();
    }

    unsafe bool EnsureSurface(int w, int h)
    {
        if (w <= 0 || h <= 0) return false;
        if (w == bufW && h == bufH && dc != IntPtr.Zero && bits != IntPtr.Zero) return true;
        ReleaseSurface();
        IntPtr newDc = CreateCompatibleDC(IntPtr.Zero);
        if (newDc == IntPtr.Zero) return false;
        var hdr = new Header { size = 40, width = w, height = -h, planes = 1, depth = 32 };
        IntPtr newBits;
        IntPtr newDib = CreateDIBSection(newDc, ref hdr, 0, out newBits, IntPtr.Zero, 0);
        if (newDib == IntPtr.Zero || newBits == IntPtr.Zero)
        {
            if (newDib != IntPtr.Zero) DeleteObject(newDib);
            DeleteDC(newDc);
            return false;
        }
        prevObj = SelectObject(newDc, newDib);
        dc = newDc; dib = newDib; bits = newBits; bufW = w; bufH = h;
        // Fill full surface dark ONCE; per-frame Step() only touches previous + new spotlight circle!
        int darkPx = (darkAlpha << 24);
        int* pDst = (int*)bits;
        int total = w * h;
        for (int i = 0; i < total; i++) pDst[i] = darkPx;
        prevSpotRect = Rectangle.Empty;
        return true;
    }

    void ReleaseSurface()
    {
        if (dc != IntPtr.Zero)
        {
            SelectObject(dc, prevObj);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            DeleteDC(dc);
            dc = IntPtr.Zero; dib = IntPtr.Zero; bits = IntPtr.Zero; prevObj = IntPtr.Zero;
        }
        bufW = bufH = 0;
        prevSpotRect = Rectangle.Empty;
    }

    unsafe bool Step()
    {
        if (!Active || Handle == IntPtr.Zero) return false;
        Point cp = Cursor.Position;
        Rectangle mb = Screen.FromPoint(cp).Bounds;
        if (cp == lastCursor && mb == monBounds && visible) return true;
        lastCursor = cp;
        monBounds = mb;

        if (!EnsureSurface(mb.Width, mb.Height))
        {
            if (visible) { ShowWindow(Handle, 0); visible = false; }
            return false;
        }

        int w = bufW, h = bufH;
        int darkPx = (darkAlpha << 24);
        int* pDst = (int*)bits;

        // 1. Restore only previous spotlight rectangle back to darkPx (O(r^2) instead of O(W*H)!)
        if (!prevSpotRect.IsEmpty)
        {
            int px0 = Math.Max(0, prevSpotRect.Left), py0 = Math.Max(0, prevSpotRect.Top);
            int px1 = Math.Min(w - 1, prevSpotRect.Right), py1 = Math.Min(h - 1, prevSpotRect.Bottom);
            for (int y = py0; y <= py1; y++)
            {
                int* row = pDst + y * w;
                for (int x = px0; x <= px1; x++) row[x] = darkPx;
            }
        }

        // 2. Carve smooth radial spotlight circle around cursor
        int cx = cp.X - mb.X, cy = cp.Y - mb.Y;
        int rIn = Math.Max(40, radius - 26);
        int rOut = radius + 24;
        int rIn2 = rIn * rIn, rOut2 = rOut * rOut;
        float invSpan = 1f / Math.Max(1, rOut - rIn);

        int yMin = Math.Max(0, cy - rOut), yMax = Math.Min(h - 1, cy + rOut);
        int xMin = Math.Max(0, cx - rOut), xMax = Math.Min(w - 1, cx + rOut);
        if (xMin <= xMax && yMin <= yMax)
        {
            for (int y = yMin; y <= yMax; y++)
            {
                int* row = pDst + y * w;
                int dy = y - cy, dy2 = dy * dy;
                for (int x = xMin; x <= xMax; x++)
                {
                    int dx = x - cx;
                    int d2 = dx * dx + dy2;
                    if (d2 <= rIn2) row[x] = 0;
                    else if (d2 < rOut2)
                    {
                        float t = ((float)Math.Sqrt(d2) - rIn) * invSpan;
                        float s = t * t * (3f - 2f * t);
                        row[x] = ((int)(darkAlpha * s) << 24);
                    }
                }
            }
            prevSpotRect = Rectangle.FromLTRB(xMin, yMin, xMax, yMax);
        }
        else prevSpotRect = Rectangle.Empty;

        DesktopSense.FlushGdi();
        var origin = mb.Location;
        var size = mb.Size;
        var src = Point.Empty;
        var blend = new Blend { opacity = 255, alpha = 1 };
        if (UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref src, 0, ref blend, 2))
        {
            if (!visible) { ShowWindow(Handle, 8); visible = true; }
            return true;
        }
        if (visible) { ShowWindow(Handle, 0); visible = false; }
        return false;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Stop();
        timer.Dispose();
        if (Handle != IntPtr.Zero) DestroyHandle();
    }
}

// ===================== ITEM 11B: LIVE MAGNIFIER LENS (OBS/ZOOM VISIBLE, ZERO SELF-MIRROR, CACHED GDI+) =====================
sealed class LiveMagnifierOverlay : NativeWindow, IDisposable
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

    const int WM_NCDESTROY = 0x0082;
    const int LensSize = 224;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly GraphicsPath clipPath = new GraphicsPath();
    readonly Pen crossPen = new Pen(Color.FromArgb(165, 234, 126, 54), 1.4f);
    readonly Pen rimPen = new Pen(Color.FromArgb(245, 234, 126, 54), 3.2f);
    readonly SolidBrush pillBg = new SolidBrush(Color.FromArgb(215, 24, 26, 36));
    readonly SolidBrush whiteBrush = new SolidBrush(Color.White);
    readonly Font pillFont = new Font("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel);
    readonly StringFormat fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

    IntPtr dc, dib, bits, prevObj;
    Bitmap lensBmp, grabBmp;
    int zoom = 3;
    int errBackoff;
    bool visible, disposed;
    public bool Active { get; private set; }

    public LiveMagnifierOverlay()
    {
        clipPath.AddEllipse(4, 4, LensSize - 8, LensSize - 8);
        timer.Interval = 24;
        timer.Tick += delegate { Step(); };
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCDESTROY)
        {
            timer.Stop();
            Active = false;
            visible = false;
            ReleaseSurface();
        }
        if (DesktopSense.HandleLayeredWndProc(ref m, Handle, true, null)) return;
        base.WndProc(ref m);
    }

    public void Toggle() { if (Active) Stop(); else Start(); }
    public void CycleZoom() { zoom = zoom >= 6 ? 2 : zoom + 1; }

    public void Start()
    {
        if (disposed) return;
        if (Handle == IntPtr.Zero)
        {
            CreateHandle(new CreateParams
            {
                Caption = "MyCursorPet Live Magnifier",
                Style = unchecked((int)0x80000000),
                ExStyle = 0x80000 | 0x20 | 0x8 | 0x80 | 0x08000000
            });
            DesktopSense.HardenLayeredHwnd(Handle);
        }
        if (!EnsureSurface()) return;
        Active = true;
        errBackoff = 0;
        Step();
        timer.Start();
    }

    public void Stop()
    {
        timer.Stop();
        Active = false;
        if (visible && Handle != IntPtr.Zero) ShowWindow(Handle, 0);
        visible = false;
        ReleaseSurface();
    }

    bool EnsureSurface()
    {
        if (dc != IntPtr.Zero && lensBmp != null) return true;
        ReleaseSurface();
        IntPtr newDc = CreateCompatibleDC(IntPtr.Zero);
        if (newDc == IntPtr.Zero) return false;
        var hdr = new Header { size = 40, width = LensSize, height = -LensSize, planes = 1, depth = 32 };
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
            lensBmp = new Bitmap(LensSize, LensSize, LensSize * 4, PixelFormat.Format32bppPArgb, newBits);
            dc = newDc; dib = newDib; bits = newBits; prevObj = old;
            return true;
        }
        catch (Exception)
        {
            SelectObject(newDc, old);
            DeleteObject(newDib);
            DeleteDC(newDc);
            return false;
        }
    }

    void ReleaseSurface()
    {
        if (grabBmp != null) { grabBmp.Dispose(); grabBmp = null; }
        if (lensBmp != null) { lensBmp.Dispose(); lensBmp = null; }
        if (dc != IntPtr.Zero)
        {
            SelectObject(dc, prevObj);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            DeleteDC(dc);
            dc = IntPtr.Zero; dib = IntPtr.Zero; bits = IntPtr.Zero; prevObj = IntPtr.Zero;
        }
    }

    bool Step()
    {
        if (!Active || lensBmp == null || Handle == IntPtr.Zero) return false;
        if (errBackoff > 0) { errBackoff--; return false; }

        Point cp = Cursor.Position;
        int srcSide = Math.Max(24, LensSize / zoom);
        if (grabBmp == null || grabBmp.Width != srcSide)
        {
            if (grabBmp != null) grabBmp.Dispose();
            // Format32bppRgb forces opaque alpha (0xFF) on all GPU/RDP drivers!
            grabBmp = new Bitmap(srcSide, srcSide, PixelFormat.Format32bppRgb);
        }
        try
        {
            // Place lens strictly OUTSIDE capture box so it stays visible in Zoom/OBS & NEVER self-mirrors!
            int gap = Math.Max(26, srcSide / 2 + 12);
            Rectangle wa = Screen.FromPoint(cp).Bounds;
            int ox = cp.X + gap, oy = cp.Y + gap;
            if (ox + LensSize > wa.Right) ox = cp.X - LensSize - gap;
            if (oy + LensSize > wa.Bottom) oy = cp.Y - LensSize - gap;
            ox = Math.Max(wa.Left + 2, Math.Min(wa.Right - LensSize - 2, ox));
            oy = Math.Max(wa.Top + 2, Math.Min(wa.Bottom - LensSize - 2, oy));

            using (var gg = Graphics.FromImage(grabBmp))
            {
                gg.Clear(Color.Black);
                gg.CopyFromScreen(cp.X - srcSide / 2, cp.Y - srcSide / 2, 0, 0, new Size(srcSide, srcSide), CopyPixelOperation.SourceCopy);
            }

            using (var g = Graphics.FromImage(lensBmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var st = g.Save();
                g.SetClip(clipPath);
                g.InterpolationMode = zoom >= 4 ? InterpolationMode.NearestNeighbor : InterpolationMode.Bilinear;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(grabBmp, new Rectangle(4, 4, LensSize - 8, LensSize - 8));
                g.Restore(st);

                int m = LensSize / 2;
                g.DrawLine(crossPen, m - 10, m, m + 10, m);
                g.DrawLine(crossPen, m, m - 10, m, m + 10);
                g.DrawEllipse(rimPen, 4, 4, LensSize - 8, LensSize - 8);
                var pill = new RectangleF(LensSize / 2f - 22f, LensSize - 28f, 44f, 18f);
                g.FillRectangle(pillBg, pill);
                g.DrawString(zoom + "×", pillFont, whiteBrush, pill, fmtC);
                g.Flush(FlushIntention.Sync);
            }

            DesktopSense.FlushGdi();
            var origin = new Point(ox, oy);
            var size = new Size(LensSize, LensSize);
            var src = Point.Empty;
            var blend = new Blend { opacity = 255, alpha = 1 };
            if (UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref src, 0, ref blend, 2))
            {
                if (!visible) { ShowWindow(Handle, 8); visible = true; }
                return true;
            }
            if (visible) { ShowWindow(Handle, 0); visible = false; }
            return false;
        }
        catch (Exception)
        {
            if (visible && Handle != IntPtr.Zero) { ShowWindow(Handle, 0); visible = false; }
            errBackoff = 15; // Graceful backoff during UAC / Lock Screen (~360ms)
            return false;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Stop();
        timer.Dispose();
        clipPath.Dispose(); crossPen.Dispose(); rimPen.Dispose();
        pillBg.Dispose(); whiteBrush.Dispose(); pillFont.Dispose(); fmtC.Dispose();
        if (Handle != IntPtr.Zero) DestroyHandle();
    }
}

// ===================== ITEM 12: KEYSTROKE HUD & CLICK RIPPLES (ZERO-GC, ALTGR PASSWORD SAFE) =====================
sealed class PresentationHudOverlay : NativeWindow, IDisposable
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
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

    const int WM_NCDESTROY = 0x0082;
    static readonly int[] MouseVks = { 1, 2, 4 };
    static readonly Color[] MouseCols = { Color.FromArgb(234, 126, 54), Color.FromArgb(46, 178, 224), Color.FromArgb(240, 194, 48) };
    static readonly int[] WatchKeys =
    {
        0x0D, 0x1B, 0x09, 0x2E, 0x25, 0x26, 0x27, 0x28,
        0x70, 0x71, 0x72, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7A, 0x7B,
        0x41, 0x42, 0x43, 0x44, 0x45, 0x46, 0x47, 0x48, 0x49, 0x4A, 0x4B, 0x4C, 0x4D,
        0x4E, 0x4F, 0x50, 0x51, 0x52, 0x53, 0x54, 0x55, 0x56, 0x57, 0x58, 0x59, 0x5A,
        0x30, 0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39,
        0xBB, 0xBD, 0xBF, 0xDB, 0xDD
    };

    struct Ripple { public Point Pt; public Color Col; public double StartSec; }

    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly Stopwatch watch = Stopwatch.StartNew();
    readonly List<Ripple> ripples = new List<Ripple>(12);
    readonly bool[] prevDown = new bool[256];
    readonly Font hudFont = new Font("Segoe UI", 18f, FontStyle.Bold, GraphicsUnit.Pixel);
    readonly StringFormat fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

    IntPtr dc, dib, bits, prevObj;
    Bitmap surface;
    Rectangle monBounds;
    string currentCombo = "", lastRenderedCombo = "";
    int lastRenderedAlpha = -1;
    double comboUntil = -10;
    bool visible, disposed;

    public bool Active { get; private set; }

    public PresentationHudOverlay()
    {
        timer.Interval = 16;
        timer.Tick += delegate { Step(); };
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCDESTROY)
        {
            timer.Stop();
            Active = false;
            visible = false;
            ReleaseSurface();
        }
        if (DesktopSense.HandleLayeredWndProc(ref m, Handle, true, null)) return;
        base.WndProc(ref m);
    }

    public void Toggle() { if (Active) Stop(); else Start(); }

    public void Start()
    {
        if (disposed) return;
        if (Handle == IntPtr.Zero)
        {
            CreateHandle(new CreateParams
            {
                Caption = "MyCursorPet Presentation HUD",
                Style = unchecked((int)0x80000000),
                ExStyle = 0x80000 | 0x20 | 0x8 | 0x80 | 0x08000000
            });
            DesktopSense.HardenLayeredHwnd(Handle);
        }
        // Snapshot currently held keys/buttons so opening click/hotkey never emits ghost ripple or combo!
        for (int i = 0; i < MouseVks.Length; i++) prevDown[MouseVks[i]] = IsDown(MouseVks[i]);
        for (int i = 0; i < WatchKeys.Length; i++) prevDown[WatchKeys[i]] = IsDown(WatchKeys[i]);
        Active = true;
        timer.Start();
    }

    public void Stop()
    {
        timer.Stop();
        Active = false;
        ripples.Clear();
        currentCombo = ""; lastRenderedCombo = ""; lastRenderedAlpha = -1;
        if (visible && Handle != IntPtr.Zero) { ShowWindow(Handle, 0); visible = false; }
        ReleaseSurface();
    }

    bool EnsureSurface(Rectangle mb)
    {
        if (mb.Width <= 0 || mb.Height <= 0) return false;
        if (mb == monBounds && surface != null && dc != IntPtr.Zero) return true;
        ReleaseSurface();
        IntPtr newDc = CreateCompatibleDC(IntPtr.Zero);
        if (newDc == IntPtr.Zero) return false;
        var hdr = new Header { size = 40, width = mb.Width, height = -mb.Height, planes = 1, depth = 32 };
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
            surface = new Bitmap(mb.Width, mb.Height, mb.Width * 4, PixelFormat.Format32bppPArgb, newBits);
            dc = newDc; dib = newDib; bits = newBits; prevObj = old;
            monBounds = mb;
            return true;
        }
        catch (Exception)
        {
            SelectObject(newDc, old);
            DeleteObject(newDib);
            DeleteDC(newDc);
            return false;
        }
    }

    void ReleaseSurface()
    {
        if (surface != null) { surface.Dispose(); surface = null; }
        if (dc != IntPtr.Zero)
        {
            SelectObject(dc, prevObj);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            DeleteDC(dc);
            dc = IntPtr.Zero; dib = IntPtr.Zero; bits = IntPtr.Zero; prevObj = IntPtr.Zero;
        }
        monBounds = Rectangle.Empty;
    }

    static bool IsDown(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }

    void PollInputs(double now)
    {
        for (int i = 0; i < MouseVks.Length; i++)
        {
            int vk = MouseVks[i];
            bool dn = IsDown(vk);
            if (dn && !prevDown[vk])
            {
                ripples.Add(new Ripple { Pt = Cursor.Position, Col = MouseCols[i], StartSec = now });
                if (ripples.Count > 12) ripples.RemoveAt(0);
            }
            prevDown[vk] = dn;
        }

        // Privacy-safe shortcut filter: exclude AltGr (VK_RMENU + VK_LCONTROL) so international password symbols NEVER leak!
        bool lCtrl = IsDown(0xA2), rCtrl = IsDown(0xA3);
        bool lAlt = IsDown(0xA4), rAlt = IsDown(0xA5);
        bool isAltGr = rAlt && lCtrl && !rCtrl && !lAlt;
        bool ctrl = (lCtrl || rCtrl) && !isAltGr;
        bool alt = (lAlt || rAlt) && !isAltGr;
        bool shift = IsDown(0x10);
        bool win = IsDown(0x5B) || IsDown(0x5C);
        bool hasMod = ctrl || alt || win;

        for (int i = 0; i < WatchKeys.Length; i++)
        {
            int vk = WatchKeys[i];
            bool dn = IsDown(vk);
            if (dn && !prevDown[vk])
            {
                bool isFuncOrNav = (vk == 0x1B) || (vk >= 0x70 && vk <= 0x7B);
                if (hasMod || isFuncOrNav)
                {
                    string name = FormatKeyCombo(ctrl, alt, shift, win, vk);
                    if (!string.IsNullOrEmpty(name))
                    {
                        currentCombo = name;
                        comboUntil = now + 1.35;
                    }
                }
            }
            prevDown[vk] = dn;
        }
    }

    public static string FormatKeyCombo(bool ctrl, bool alt, bool shift, bool win, int vk)
    {
        var parts = new List<string>(5);
        if (ctrl) parts.Add("Ctrl");
        if (alt) parts.Add("Alt");
        if (shift) parts.Add("Shift");
        if (win) parts.Add("Win");
        string kn;
        if (vk >= 0x41 && vk <= 0x5A) kn = ((char)vk).ToString();
        else if (vk >= 0x30 && vk <= 0x39) kn = ((char)vk).ToString();
        else if (vk >= 0x70 && vk <= 0x7B) kn = "F" + (vk - 0x6F).ToString(CultureInfo.InvariantCulture);
        else if (vk == 0x0D) kn = "Enter";
        else if (vk == 0x1B) kn = "Esc";
        else if (vk == 0x09) kn = "Tab";
        else if (vk == 0x2E) kn = "Del";
        else if (vk == 0x25) kn = "←";
        else if (vk == 0x26) kn = "↑";
        else if (vk == 0x27) kn = "→";
        else if (vk == 0x28) kn = "↓";
        else if (vk == 0xBB) kn = "+";
        else if (vk == 0xBD) kn = "-";
        else if (vk == 0xBF) kn = "/";
        else if (vk == 0xDB) kn = "[";
        else if (vk == 0xDD) kn = "]";
        else return "";
        parts.Add(kn);
        return string.Join(" + ", parts.ToArray());
    }

    void Step()
    {
        if (!Active || Handle == IntPtr.Zero) return;
        double now = watch.Elapsed.TotalSeconds;
        PollInputs(now);

        for (int i = ripples.Count - 1; i >= 0; i--)
            if (now - ripples[i].StartSec > 0.45) ripples.RemoveAt(i);

        bool hasCombo = !string.IsNullOrEmpty(currentCombo) && now < comboUntil;
        if (ripples.Count == 0 && !hasCombo)
        {
            if (visible) { ShowWindow(Handle, 0); visible = false; lastRenderedCombo = ""; lastRenderedAlpha = -1; }
            return;
        }

        int comboAlpha = 0;
        if (hasCombo)
        {
            double rem = comboUntil - now;
            comboAlpha = rem < 0.25 ? Math.Max(0, (int)(240 * (rem / 0.25))) : 240;
        }

        // Skip redundant 60fps 33MB redraws while static combo pill holds steady with 0 active ripples!
        Point anchorPt = ripples.Count > 0 ? ripples[ripples.Count - 1].Pt : Cursor.Position;
        Rectangle mb = Screen.FromPoint(anchorPt).Bounds;
        if (ripples.Count == 0 && visible && mb == monBounds && currentCombo == lastRenderedCombo && comboAlpha == lastRenderedAlpha)
            return;

        if (!EnsureSurface(mb)) return;
        lastRenderedCombo = hasCombo ? currentCombo : "";
        lastRenderedAlpha = comboAlpha;

        using (var g = Graphics.FromImage(surface))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            for (int i = 0; i < ripples.Count; i++)
            {
                Ripple rp = ripples[i];
                if (!mb.Contains(rp.Pt)) continue;
                float p = (float)((now - rp.StartSec) / 0.45);
                float rad = 8f + 34f * p;
                int a = Math.Max(0, (int)(225 * (1f - p) * (1f - p)));
                float x = rp.Pt.X - mb.X, y = rp.Pt.Y - mb.Y;
                using (var pen = new Pen(Color.FromArgb(a, rp.Col.R, rp.Col.G, rp.Col.B), 3.2f * (1f - 0.5f * p)))
                    g.DrawEllipse(pen, x - rad, y - rad, rad * 2f, rad * 2f);
                using (var br = new SolidBrush(Color.FromArgb(a / 4, rp.Col.R, rp.Col.G, rp.Col.B)))
                    g.FillEllipse(br, x - rad * 0.6f, y - rad * 0.6f, rad * 1.2f, rad * 1.2f);
            }

            if (hasCombo && comboAlpha > 0)
            {
                SizeF sz = g.MeasureString(currentCombo, hudFont);
                float pw = Math.Max(92f, sz.Width + 32f), ph = 42f;
                var pr = new RectangleF((mb.Width - pw) * 0.5f, mb.Height - 96f, pw, ph);
                using (var gp = MakePill(pr, 12f))
                using (var bg = new SolidBrush(Color.FromArgb(comboAlpha, 24, 26, 36)))
                using (var rim = new Pen(Color.FromArgb(comboAlpha, 234, 126, 54), 1.8f))
                using (var wb = new SolidBrush(Color.FromArgb(comboAlpha, 255, 255, 255)))
                {
                    g.FillPath(bg, gp);
                    g.DrawPath(rim, gp);
                    g.DrawString(currentCombo, hudFont, wb, pr, fmtC);
                }
            }
            g.Flush(FlushIntention.Sync);
        }

        DesktopSense.FlushGdi();
        var origin = mb.Location;
        var size = mb.Size;
        var src = Point.Empty;
        var blend = new Blend { opacity = 255, alpha = 1 };
        if (UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref src, 0, ref blend, 2))
        {
            if (!visible) { ShowWindow(Handle, 8); visible = true; }
        }
        else if (visible)
        {
            ShowWindow(Handle, 0);
            visible = false;
        }
    }

    static GraphicsPath MakePill(RectangleF r, float rad)
    {
        float d = Math.Min(rad * 2f, Math.Min(r.Width, r.Height));
        var gp = new GraphicsPath();
        gp.AddArc(r.X, r.Y, d, d, 180, 90);
        gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        gp.CloseFigure();
        return gp;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Stop();
        timer.Dispose();
        hudFont.Dispose(); fmtC.Dispose();
        if (Handle != IntPtr.Zero) DestroyHandle();
    }
}
