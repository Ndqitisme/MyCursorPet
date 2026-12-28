using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Stage 1 (Audited & Hardened): Smart Multi-Monitor Screen Capture + Z-Ordered DWM Cloaked-Aware Auto-Window Snapper
// + Non-Destructive Vector Annotation Engine (13 Tools, Undo/Redo, Gaussian Blur, Mosaic, Blackout, Step Numbers, Curved Arrows)
// + Sticky-Header-Resistant Vertical Scrolling Stitcher + Zoom-Fit Re-Annotator + Per-Monitor Clamped Toolbar.
enum SnipToolKind
{
    Select = 0,
    Rect = 1,
    RoundRect = 2,
    Ellipse = 3,
    Arrow = 4,
    CurvedArrow = 5,
    Freehand = 6,
    Highlighter = 7,
    Blur = 8,
    Mosaic = 9,
    Blackout = 10,
    StepNumber = 11,
    Text = 12
}

sealed class AnnotationItem
{
    public SnipToolKind Kind;
    public PointF Start, End;
    public List<PointF> Points;
    public Color Color;
    public float StrokeWidth;
    public int StepNum;
    public string Text;

    public AnnotationItem Clone()
    {
        var c = new AnnotationItem
        {
            Kind = Kind,
            Start = Start,
            End = End,
            Color = Color,
            StrokeWidth = StrokeWidth,
            StepNum = StepNum,
            Text = Text
        };
        if (Points != null) c.Points = new List<PointF>(Points);
        return c;
    }

    public RectangleF GetBounds()
    {
        if (Kind == SnipToolKind.Freehand || Kind == SnipToolKind.Highlighter)
        {
            if (Points == null || Points.Count == 0) return RectangleF.Empty;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i < Points.Count; i++)
            {
                PointF pt = Points[i];
                if (pt.X < x0) x0 = pt.X; if (pt.X > x1) x1 = pt.X;
                if (pt.Y < y0) y0 = pt.Y; if (pt.Y > y1) y1 = pt.Y;
            }
            return RectangleF.FromLTRB(x0 - 6, y0 - 6, x1 + 6, y1 + 6);
        }
        if (Kind == SnipToolKind.StepNumber)
        {
            float r = 14f;
            float x0 = Math.Min(Start.X - r, End.X - 6), y0 = Math.Min(Start.Y - r, End.Y - 6);
            float x1 = Math.Max(Start.X + r, End.X + 6), y1 = Math.Max(Start.Y + r, End.Y + 6);
            return RectangleF.FromLTRB(x0, y0, x1, y1);
        }
        if (Kind == SnipToolKind.Text)
        {
            float fontPx = Math.Max(13f, 11f + Math.Max(1.5f, StrokeWidth) * 1.4f);
            string normalized = (Text ?? "Text").Replace("\r\n", "\n");
            string[] lines = normalized.Split('\n');
            int maxLen = 4;
            for (int i = 0; i < lines.Length; i++) if (lines[i].Length > maxLen) maxLen = lines[i].Length;
            float w = Math.Max(64f, maxLen * fontPx * 0.62f + 22f);
            float h = Math.Max(28f, lines.Length * (fontPx * 1.38f) + 12f);
            return new RectangleF(Start.X, Start.Y, w, h);
        }
        float lx = Math.Min(Start.X, End.X), ty = Math.Min(Start.Y, End.Y);
        float rx = Math.Max(Start.X, End.X), by = Math.Max(Start.Y, End.Y);
        return RectangleF.FromLTRB(lx, ty, rx, by);
    }

    public void Offset(float dx, float dy)
    {
        Start = new PointF(Start.X + dx, Start.Y + dy);
        End = new PointF(End.X + dx, End.Y + dy);
        if (Points != null)
        {
            for (int i = 0; i < Points.Count; i++)
                Points[i] = new PointF(Points[i].X + dx, Points[i].Y + dy);
        }
    }
}

sealed class VectorAnnotationEngine
{
    readonly List<AnnotationItem> items = new List<AnnotationItem>();
    readonly Stack<List<AnnotationItem>> undoStack = new Stack<List<AnnotationItem>>();
    readonly Stack<List<AnnotationItem>> redoStack = new Stack<List<AnnotationItem>>();
    int nextStepNumber = 1;

    public int Count { get { return items.Count; } }
    public bool CanUndo { get { return undoStack.Count > 0; } }
    public bool CanRedo { get { return redoStack.Count > 0; } }
    public int NextStepNumber { get { return nextStepNumber; } }
    public AnnotationItem Get(int idx) { return items[idx]; }

    public void PushUndoState()
    {
        var snap = new List<AnnotationItem>(items.Count);
        for (int i = 0; i < items.Count; i++) snap.Add(items[i].Clone());
        undoStack.Push(snap);
        redoStack.Clear();
    }

    public void OffsetAll(float dx, float dy)
    {
        for (int i = 0; i < items.Count; i++) items[i].Offset(dx, dy);
    }

    public void Add(AnnotationItem item)
    {
        PushUndoState();
        if (item.Kind == SnipToolKind.StepNumber && item.StepNum <= 0)
            item.StepNum = nextStepNumber++;
        items.Add(item);
    }

    public void RemoveAt(int index)
    {
        if (index < 0 || index >= items.Count) return;
        PushUndoState();
        items.RemoveAt(index);
    }

    public void Clear()
    {
        if (items.Count == 0) return;
        PushUndoState();
        items.Clear();
        nextStepNumber = 1;
    }

    public bool Undo()
    {
        if (undoStack.Count == 0) return false;
        var cur = new List<AnnotationItem>(items.Count);
        for (int i = 0; i < items.Count; i++) cur.Add(items[i].Clone());
        redoStack.Push(cur);
        items.Clear();
        items.AddRange(undoStack.Pop());
        RecalcNextStep();
        return true;
    }

    public bool Redo()
    {
        if (redoStack.Count == 0) return false;
        var cur = new List<AnnotationItem>(items.Count);
        for (int i = 0; i < items.Count; i++) cur.Add(items[i].Clone());
        undoStack.Push(cur);
        items.Clear();
        items.AddRange(redoStack.Pop());
        RecalcNextStep();
        return true;
    }

    void RecalcNextStep()
    {
        int max = 0;
        for (int i = 0; i < items.Count; i++)
            if (items[i].Kind == SnipToolKind.StepNumber && items[i].StepNum > max) max = items[i].StepNum;
        nextStepNumber = max + 1;
    }

    public int HitTest(PointF pt)
    {
        for (int i = items.Count - 1; i >= 0; i--)
        {
            RectangleF r = items[i].GetBounds();
            r.Inflate(8f, 8f);
            if (r.Contains(pt)) return i;
        }
        return -1;
    }

    public Bitmap RenderComposite(Bitmap source, AnnotationItem activeDraft, int selectedIndex)
    {
        var dst = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dst))
            g.DrawImageUnscaled(source, 0, 0);

        for (int i = 0; i < items.Count; i++) ApplyPixelFilterIfPrivacy(dst, items[i]);
        if (activeDraft != null) ApplyPixelFilterIfPrivacy(dst, activeDraft);

        using (var g = Graphics.FromImage(dst))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            for (int i = 0; i < items.Count; i++) DrawVectorItem(g, items[i], i == selectedIndex);
            if (activeDraft != null) DrawVectorItem(g, activeDraft, false);
        }
        return dst;
    }

    public static void ApplyPixelFilterIfPrivacy(Bitmap bmp, AnnotationItem item)
    {
        if (item.Kind != SnipToolKind.Blur && item.Kind != SnipToolKind.Mosaic && item.Kind != SnipToolKind.Blackout)
            return;
        RectangleF rf = item.GetBounds();
        int x0 = Math.Max(0, (int)Math.Floor(rf.Left));
        int y0 = Math.Max(0, (int)Math.Floor(rf.Top));
        int x1 = Math.Min(bmp.Width - 1, (int)Math.Ceiling(rf.Right));
        int y1 = Math.Min(bmp.Height - 1, (int)Math.Ceiling(rf.Bottom));
        if (x1 <= x0 + 1 || y1 <= y0 + 1) return;

        if (item.Kind == SnipToolKind.Blackout)
        {
            using (var g = Graphics.FromImage(bmp))
            using (var br = new SolidBrush(Color.FromArgb(255, 22, 24, 30)))
                g.FillRectangle(br, x0, y0, x1 - x0 + 1, y1 - y0 + 1);
            return;
        }
        if (item.Kind == SnipToolKind.Mosaic)
        {
            ApplyMosaic(bmp, new Rectangle(x0, y0, x1 - x0 + 1, y1 - y0 + 1), Math.Max(8, (int)(item.StrokeWidth * 3.5f)));
            return;
        }
        ApplyBoxGaussianBlur(bmp, new Rectangle(x0, y0, x1 - x0 + 1, y1 - y0 + 1), Math.Max(5, (int)(item.StrokeWidth * 2.5f)));
    }

    static unsafe void ApplyMosaic(Bitmap bmp, Rectangle roi, int blockSize)
    {
        BitmapData bd = bmp.LockBits(roi, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            byte* scan0 = (byte*)bd.Scan0;
            int stride = bd.Stride;
            int w = roi.Width, h = roi.Height;
            for (int by = 0; by < h; by += blockSize)
            {
                int ey = Math.Min(h, by + blockSize);
                for (int bx = 0; bx < w; bx += blockSize)
                {
                    int ex = Math.Min(w, bx + blockSize);
                    int sr = 0, sg = 0, sb = 0, sa = 0, cnt = 0;
                    for (int y = by; y < ey; y++)
                    {
                        byte* row = scan0 + y * stride;
                        for (int x = bx; x < ex; x++)
                        {
                            sb += row[x * 4];
                            sg += row[x * 4 + 1];
                            sr += row[x * 4 + 2];
                            sa += row[x * 4 + 3];
                            cnt++;
                        }
                    }
                    if (cnt == 0) continue;
                    byte ar = (byte)(sr / cnt), ag = (byte)(sg / cnt), ab = (byte)(sb / cnt), aa = (byte)(sa / cnt);
                    for (int y = by; y < ey; y++)
                    {
                        byte* row = scan0 + y * stride;
                        for (int x = bx; x < ex; x++)
                        {
                            row[x * 4] = ab;
                            row[x * 4 + 1] = ag;
                            row[x * 4 + 2] = ar;
                            row[x * 4 + 3] = aa;
                        }
                    }
                }
            }
        }
        finally { bmp.UnlockBits(bd); }
    }

    static void ApplyBoxGaussianBlur(Bitmap bmp, Rectangle roi, int radius)
    {
        int w = roi.Width, h = roi.Height;
        if (w <= 2 || h <= 2) return;
        radius = Math.Max(2, Math.Min(24, radius));
        BitmapData bd = bmp.LockBits(roi, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            int stride = bd.Stride;
            byte[] src = new byte[w * h * 4];
            byte[] tmp = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + y * stride), src, y * w * 4, w * 4);

            for (int pass = 0; pass < 2; pass++)
            {
                for (int y = 0; y < h; y++)
                {
                    int rowOff = y * w * 4;
                    int sb = 0, sg = 0, sr = 0, sa = 0, cnt = 0;
                    for (int kx = 0; kx <= Math.Min(w - 1, radius); kx++)
                    {
                        int p = rowOff + kx * 4;
                        sb += src[p]; sg += src[p + 1]; sr += src[p + 2]; sa += src[p + 3]; cnt++;
                    }
                    for (int x = 0; x < w; x++)
                    {
                        int dp = rowOff + x * 4;
                        tmp[dp] = (byte)(sb / cnt);
                        tmp[dp + 1] = (byte)(sg / cnt);
                        tmp[dp + 2] = (byte)(sr / cnt);
                        tmp[dp + 3] = (byte)(sa / cnt);
                        int addX = x + radius + 1;
                        if (addX < w) { int p = rowOff + addX * 4; sb += src[p]; sg += src[p + 1]; sr += src[p + 2]; sa += src[p + 3]; cnt++; }
                        int remX = x - radius;
                        if (remX >= 0) { int p = rowOff + remX * 4; sb -= src[p]; sg -= src[p + 1]; sr -= src[p + 2]; sa -= src[p + 3]; cnt--; }
                    }
                }
                for (int x = 0; x < w; x++)
                {
                    int sb = 0, sg = 0, sr = 0, sa = 0, cnt = 0;
                    for (int ky = 0; ky <= Math.Min(h - 1, radius); ky++)
                    {
                        int p = (ky * w + x) * 4;
                        sb += tmp[p]; sg += tmp[p + 1]; sr += tmp[p + 2]; sa += tmp[p + 3]; cnt++;
                    }
                    for (int y = 0; y < h; y++)
                    {
                        int dp = (y * w + x) * 4;
                        src[dp] = (byte)(sb / cnt);
                        src[dp + 1] = (byte)(sg / cnt);
                        src[dp + 2] = (byte)(sr / cnt);
                        src[dp + 3] = (byte)(sa / cnt);
                        int addY = y + radius + 1;
                        if (addY < h) { int p = (addY * w + x) * 4; sb += tmp[p]; sg += tmp[p + 1]; sr += tmp[p + 2]; sa += tmp[p + 3]; cnt++; }
                        int remY = y - radius;
                        if (remY >= 0) { int p = (remY * w + x) * 4; sb -= tmp[p]; sg -= tmp[p + 1]; sr -= tmp[p + 2]; sa -= tmp[p + 3]; cnt--; }
                    }
                }
            }

            for (int y = 0; y < h; y++)
                Marshal.Copy(src, y * w * 4, new IntPtr(bd.Scan0.ToInt64() + y * stride), w * 4);
        }
        finally { bmp.UnlockBits(bd); }
    }

    static void DrawVectorItem(Graphics g, AnnotationItem it, bool selected)
    {
        float w = Math.Max(1.5f, it.StrokeWidth);
        if (it.Kind == SnipToolKind.Rect || it.Kind == SnipToolKind.RoundRect)
        {
            RectangleF r = it.GetBounds();
            if (r.Width < 1 || r.Height < 1) return;
            using (var pen = new Pen(it.Color, w) { LineJoin = LineJoin.Round })
            {
                if (it.Kind == SnipToolKind.Rect) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                else
                {
                    float rad = Math.Min(14f, Math.Min(r.Width, r.Height) * 0.3f);
                    using (var gp = MakeRoundPath(r, rad)) g.DrawPath(pen, gp);
                }
            }
        }
        else if (it.Kind == SnipToolKind.Ellipse)
        {
            RectangleF r = it.GetBounds();
            if (r.Width < 1 || r.Height < 1) return;
            using (var pen = new Pen(it.Color, w)) g.DrawEllipse(pen, r);
        }
        else if (it.Kind == SnipToolKind.Arrow || it.Kind == SnipToolKind.CurvedArrow)
        {
            float dx = it.End.X - it.Start.X, dy = it.End.Y - it.Start.Y;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 4f) return;
            float headLen = Math.Max(12f, w * 3.8f);
            float headW = headLen * 0.56f;
            float ux, uy;
            using (var pen = new Pen(it.Color, w) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                if (it.Kind == SnipToolKind.Arrow)
                {
                    ux = dx / len; uy = dy / len;
                    g.DrawLine(pen, it.Start.X, it.Start.Y, it.End.X - ux * headLen * 0.65f, it.End.Y - uy * headLen * 0.65f);
                }
                else
                {
                    float mx = (it.Start.X + it.End.X) * 0.5f - (dy / len) * Math.Min(56f, len * 0.28f);
                    float my = (it.Start.Y + it.End.Y) * 0.5f + (dx / len) * Math.Min(56f, len * 0.28f);
                    PointF c1 = new PointF(it.Start.X + (mx - it.Start.X) * 0.67f, it.Start.Y + (my - it.Start.Y) * 0.67f);
                    PointF c2 = new PointF(it.End.X + (mx - it.End.X) * 0.67f, it.End.Y + (my - it.End.Y) * 0.67f);
                    float tdx = it.End.X - mx, tdy = it.End.Y - my;
                    float tlen = Math.Max(1f, (float)Math.Sqrt(tdx * tdx + tdy * tdy));
                    ux = tdx / tlen; uy = tdy / tlen;
                    PointF tipBack = new PointF(it.End.X - ux * headLen * 0.6f, it.End.Y - uy * headLen * 0.6f);
                    g.DrawBezier(pen, it.Start, c1, c2, tipBack);
                }
            }
            PointF[] tri =
            {
                it.End,
                new PointF(it.End.X - ux * headLen - uy * headW, it.End.Y - uy * headLen + ux * headW),
                new PointF(it.End.X - ux * headLen + uy * headW, it.End.Y - uy * headLen - ux * headW)
            };
            using (var br = new SolidBrush(it.Color)) g.FillPolygon(br, tri);
        }
        else if ((it.Kind == SnipToolKind.Freehand || it.Kind == SnipToolKind.Highlighter) && it.Points != null && it.Points.Count >= 2)
        {
            Color col = it.Kind == SnipToolKind.Highlighter ? Color.FromArgb(115, it.Color.R, it.Color.G, it.Color.B) : it.Color;
            float pw = it.Kind == SnipToolKind.Highlighter ? Math.Max(14f, w * 4.5f) : w;
            using (var pen = new Pen(col, pw) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, it.Points.ToArray());
        }
        else if (it.Kind == SnipToolKind.StepNumber)
        {
            float dx = it.End.X - it.Start.X, dy = it.End.Y - it.Start.Y;
            if (dx * dx + dy * dy > 225f)
            {
                using (var pen = new Pen(it.Color, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.ArrowAnchor })
                    g.DrawLine(pen, it.Start, it.End);
            }
            float rad = 13.5f;
            var cr = new RectangleF(it.Start.X - rad, it.Start.Y - rad, rad * 2f, rad * 2f);
            using (var br = new SolidBrush(it.Color)) g.FillEllipse(br, cr);
            using (var wp = new Pen(Color.White, 2.2f)) g.DrawEllipse(wp, cr);
            using (var f = new Font("Segoe UI", 13.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var wb = new SolidBrush(Color.White))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(it.StepNum.ToString(CultureInfo.InvariantCulture), f, wb, cr, sf);
        }
        else if (it.Kind == SnipToolKind.Text && !string.IsNullOrEmpty(it.Text))
        {
            using (var f = new Font("Segoe UI", Math.Max(13f, 11f + w * 1.4f), FontStyle.Bold, GraphicsUnit.Pixel))
            {
                SizeF sz = g.MeasureString(it.Text, f);
                var pill = new RectangleF(it.Start.X, it.Start.Y, sz.Width + 16f, sz.Height + 10f);
                using (var gp = MakeRoundPath(pill, 6f))
                using (var bg = new SolidBrush(Color.FromArgb(228, 255, 255, 255)))
                using (var border = new Pen(it.Color, 1.8f))
                {
                    g.FillPath(bg, gp);
                    g.DrawPath(border, gp);
                }
                using (var tb = new SolidBrush(it.Color))
                    g.DrawString(it.Text, f, tb, pill.X + 8f, pill.Y + 5f);
            }
        }

        if (selected)
        {
            RectangleF b = it.GetBounds();
            b.Inflate(4f, 4f);
            using (var selPen = new Pen(Color.FromArgb(220, 48, 152, 245), 1.4f) { DashStyle = DashStyle.Dash })
                g.DrawRectangle(selPen, b.X, b.Y, b.Width, b.Height);
        }
    }

    static GraphicsPath MakeRoundPath(RectangleF r, float rad)
    {
        float d = Math.Max(2f, Math.Min(rad * 2f, Math.Min(r.Width, r.Height)));
        var gp = new GraphicsPath();
        gp.AddArc(r.X, r.Y, d, d, 180, 90);
        gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        gp.CloseFigure();
        return gp;
    }

    public static void RunSelfTest()
    {
        using (var src = new Bitmap(280, 200, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(src))
            {
                g.Clear(Color.FromArgb(242, 244, 248));
                using (var br = new SolidBrush(Color.FromArgb(25, 30, 40)))
                    for (int x = 10; x < 260; x += 12) g.FillRectangle(br, x, 10, 6, 180);
            }
            var eng = new VectorAnnotationEngine();
            eng.Add(new AnnotationItem { Kind = SnipToolKind.Rect, Start = new PointF(12, 12), End = new PointF(80, 60), Color = Color.Red, StrokeWidth = 3f });
            eng.Add(new AnnotationItem { Kind = SnipToolKind.RoundRect, Start = new PointF(90, 12), End = new PointF(160, 60), Color = Color.Orange, StrokeWidth = 3f });
            eng.Add(new AnnotationItem { Kind = SnipToolKind.Ellipse, Start = new PointF(170, 12), End = new PointF(240, 60), Color = Color.Blue, StrokeWidth = 3f });
            eng.Add(new AnnotationItem { Kind = SnipToolKind.Arrow, Start = new PointF(20, 90), End = new PointF(100, 120), Color = Color.Red, StrokeWidth = 3f });
            eng.Add(new AnnotationItem { Kind = SnipToolKind.CurvedArrow, Start = new PointF(110, 90), End = new PointF(200, 120), Color = Color.Green, StrokeWidth = 3f });
            eng.Add(new AnnotationItem { Kind = SnipToolKind.Freehand, Points = new List<PointF> { new PointF(15, 140), new PointF(40, 155), new PointF(70, 142) }, Color = Color.Purple, StrokeWidth = 3f });
            eng.Add(new AnnotationItem { Kind = SnipToolKind.Highlighter, Points = new List<PointF> { new PointF(80, 150), new PointF(160, 150) }, Color = Color.Yellow, StrokeWidth = 3f });
            eng.Add(new AnnotationItem { Kind = SnipToolKind.Blur, Start = new PointF(20, 20), End = new PointF(70, 55), StrokeWidth = 3f });
            eng.Add(new AnnotationItem { Kind = SnipToolKind.Mosaic, Start = new PointF(100, 20), End = new PointF(150, 55), StrokeWidth = 3f });
            eng.Add(new AnnotationItem { Kind = SnipToolKind.Blackout, Start = new PointF(180, 140), End = new PointF(240, 170), StrokeWidth = 3f });
            eng.Add(new AnnotationItem { Kind = SnipToolKind.StepNumber, Start = new PointF(220, 90), End = new PointF(255, 110), Color = Color.Crimson, StrokeWidth = 3f });
            eng.Add(new AnnotationItem { Kind = SnipToolKind.Text, Start = new PointF(20, 165), Color = Color.Navy, StrokeWidth = 3f, Text = "Test Tiếng Việt" });

            if (eng.Count != 12 || !eng.CanUndo) throw new InvalidDataException("VectorEngine add/undo state invalid");
            if (eng.HitTest(new PointF(220, 90)) < 0) throw new InvalidDataException("VectorEngine HitTest failed");
            eng.Undo();
            if (eng.Count != 11 || !eng.CanRedo) throw new InvalidDataException("VectorEngine Undo failed");
            eng.Redo();
            if (eng.Count != 12) throw new InvalidDataException("VectorEngine Redo failed");

            using (var outBmp = eng.RenderComposite(src, null, -1))
            {
                Color blk = outBmp.GetPixel(210, 155);
                if (blk.R > 40 || blk.G > 40 || blk.B > 45)
                    throw new InvalidDataException("Blackout filter did not darken pixels");
                int diffBlur = 0;
                for (int x = 25; x < 65; x++)
                    if (outBmp.GetPixel(x, 38).R != src.GetPixel(x, 38).R) diffBlur++;
                if (diffBlur < 10) throw new InvalidDataException("Gaussian Blur did not affect ROI pixels");
            }
        }
    }
}

// Win32 True Z-Order + DWMWA_CLOAKED-Aware Window & Child-Control Bounds Collector
sealed class SnapWindowEntry
{
    public Rectangle Bounds;
    public List<Rectangle> Children = new List<Rectangle>();
}

static class WindowSnapper
{
    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int L, T, R, B; }

    delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rc);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT pv, int cb);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int pv, int cb);

    public static List<SnapWindowEntry> CaptureWindowHierarchy(IntPtr ignoreHwnd)
    {
        var list = new List<SnapWindowEntry>(48);
        Rectangle vs = SystemInformation.VirtualScreen;
        EnumWindows(delegate(IntPtr h, IntPtr lp)
        {
            if (h == ignoreHwnd || !IsWindowVisible(h) || IsIconic(h)) return true;
            // Skip invisible UWP/virtual-desktop cloaked windows & click-through overlays!
            int cloaked;
            if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
            int ex = GetWindowLong(h, -20);
            if ((ex & 0x20) != 0) return true; // WS_EX_TRANSPARENT

            Rectangle r = GetVisibleBounds(h);
            r.Intersect(vs);
            if (r.Width >= 24 && r.Height >= 24)
            {
                var entry = new SnapWindowEntry { Bounds = r };
                int childCap = 0;
                EnumChildWindows(h, delegate(IntPtr ch, IntPtr clp)
                {
                    if (++childCap > 40) return false;
                    if (!IsWindowVisible(ch)) return true;
                    Rectangle cr = GetVisibleBounds(ch);
                    cr.Intersect(r);
                    if (cr.Width >= 20 && cr.Height >= 20 && (cr.Width < r.Width - 6 || cr.Height < r.Height - 6))
                        entry.Children.Add(cr);
                    return true;
                }, IntPtr.Zero);
                list.Add(entry);
            }
            return list.Count < 80;
        }, IntPtr.Zero);
        return list;
    }

    static Rectangle GetVisibleBounds(IntPtr hwnd)
    {
        RECT r;
        if (DwmGetWindowAttribute(hwnd, 9, out r, Marshal.SizeOf(typeof(RECT))) == 0 && r.R > r.L && r.B > r.T)
            return Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
        if (GetWindowRect(hwnd, out r) && r.R > r.L && r.B > r.T)
            return Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
        return Rectangle.Empty;
    }

    // Strictly honors Z-order: starts with topmost window's child controls -> topmost window -> monitor!
    public static Rectangle HitTestHierarchy(List<SnapWindowEntry> zOrdered, Point pt, int depthOffset)
    {
        if (zOrdered != null)
        {
            for (int i = 0; i < zOrdered.Count; i++)
            {
                if (!zOrdered[i].Bounds.Contains(pt)) continue;
                var stack = new List<Rectangle>(8);
                List<Rectangle> ch = zOrdered[i].Children;
                for (int j = 0; j < ch.Count; j++)
                    if (ch[j].Contains(pt)) stack.Add(ch[j]);
                stack.Sort(delegate(Rectangle a, Rectangle b)
                {
                    return ((long)a.Width * a.Height).CompareTo((long)b.Width * b.Height);
                });
                stack.Add(zOrdered[i].Bounds);
                stack.Add(Screen.FromPoint(pt).Bounds);
                int idx = Math.Max(0, Math.Min(stack.Count - 1, depthOffset));
                return stack[idx];
            }
        }
        return Screen.FromPoint(pt).Bounds;
    }
}

// Sticky-Header-Resistant Vertical Scrolling Capture Stitcher (mid-lower band correlation + 1px refinement)
static class ScrollingCaptureEngine
{
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int dx, int dy, int data, UIntPtr extra);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

    public static Bitmap CaptureScrollingRegion(Rectangle region)
    {
        if (region.Width < 40 || region.Height < 40) return null;
        Bitmap cur = null;
        try
        {
            Cursor.Position = new Point(region.Left + region.Width / 2, region.Top + region.Height / 2);
            Thread.Sleep(120);
            cur = GrabRegion(region);

            for (int step = 0; step < 14; step++)
            {
                if ((GetAsyncKeyState((int)Keys.Escape) & 0x8000) != 0) break;
                mouse_event(0x0800, 0, 0, -360, UIntPtr.Zero);
                Thread.Sleep(240);
                using (Bitmap next = GrabRegion(region))
                {
                    if (FramesIdenticalInContentBand(cur, next)) break;
                    int overlap = FindVerticalOverlap(cur, next);
                    if (overlap >= region.Height - 4) break;
                    Bitmap stitched = StitchVertical(cur, next, overlap);
                    cur.Dispose();
                    cur = stitched;
                    if (cur.Height > 12000) break;
                }
            }
            Bitmap result = cur;
            cur = null;
            return result;
        }
        finally
        {
            if (cur != null) cur.Dispose();
        }
    }

    static Bitmap GrabRegion(Rectangle r)
    {
        var b = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(b))
            g.CopyFromScreen(r.Location, Point.Empty, r.Size, CopyPixelOperation.SourceCopy);
        return b;
    }

    static unsafe bool FramesIdenticalInContentBand(Bitmap top, Bitmap next)
    {
        int w = Math.Min(top.Width, next.Width);
        int h2 = next.Height;
        int yStart = Math.Max(0, top.Height - h2);
        int bandTop = (int)(h2 * 0.25);
        int bandBot = (int)(h2 * 0.85);
        if (bandBot <= bandTop + 4) { bandTop = 0; bandBot = h2; }
        BitmapData bd1 = top.LockBits(new Rectangle(0, yStart, w, h2), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        BitmapData bd2 = next.LockBits(new Rectangle(0, 0, w, h2), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte* p1 = (byte*)bd1.Scan0, p2 = (byte*)bd2.Scan0;
            int s1 = bd1.Stride, s2 = bd2.Stride;
            long diff = 0;
            int samples = 0;
            int stepX = Math.Max(1, w / 40), stepY = Math.Max(1, (bandBot - bandTop) / 24);
            for (int y = bandTop; y < bandBot; y += stepY)
            {
                byte* r1 = p1 + y * s1, r2 = p2 + y * s2;
                for (int x = w / 8; x < w - w / 8; x += stepX)
                {
                    int off = x * 4;
                    diff += Math.Abs(r1[off] - r2[off]) + Math.Abs(r1[off + 1] - r2[off + 1]) + Math.Abs(r1[off + 2] - r2[off + 2]);
                    samples++;
                }
            }
            return samples > 0 && ((double)diff / samples) < 2.5;
        }
        finally { top.UnlockBits(bd1); next.UnlockBits(bd2); }
    }

    // Skips top 22% (sticky headers) & bottom 8% (sticky footers), requires real contrast, refines to 1px!
    public static unsafe int FindVerticalOverlap(Bitmap top, Bitmap next)
    {
        int w = Math.Min(top.Width, next.Width);
        int h1 = top.Height, h2 = next.Height;
        int margin = Math.Min(w / 6, 36);
        int x0 = margin, x1 = Math.Max(x0 + 8, w - margin);
        int stepX = Math.Max(1, (x1 - x0) / 48);

        int topSkip = (int)(h2 * 0.22);
        int botSkip = (int)(h2 * 0.08);
        int maxOverlap = Math.Min(h1, h2 - 4);
        int minOverlap = Math.Max(topSkip + 12, Math.Min(32, h2 / 3));
        if (minOverlap >= maxOverlap) minOverlap = Math.Max(8, maxOverlap / 3);

        int bh1 = Math.Min(h1, h2);
        BitmapData bd1 = top.LockBits(new Rectangle(0, h1 - bh1, w, bh1), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        BitmapData bd2 = next.LockBits(new Rectangle(0, 0, w, h2), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte* p1 = (byte*)bd1.Scan0, p2 = (byte*)bd2.Scan0;
            int s1 = bd1.Stride, s2 = bd2.Stride;

            Func<int, double> evalOverlap = delegate(int ov)
            {
                int rStart = Math.Min(ov - 6, topSkip);
                int rEnd = Math.Min(ov, h2 - botSkip);
                if (rEnd - rStart < 8) { rStart = 0; rEnd = ov; }
                int rowStep = Math.Max(1, (rEnd - rStart) / 20);
                long err = 0;
                long varSum = 0;
                int samples = 0;
                for (int r = rStart; r < rEnd; r += rowStep)
                {
                    int y1 = bh1 - ov + r;
                    if (y1 < 0 || y1 >= bh1) continue;
                    byte* r1 = p1 + y1 * s1, r2 = p2 + r * s2;
                    int prevLuma = -1;
                    for (int x = x0; x < x1; x += stepX)
                    {
                        int off = x * 4;
                        err += Math.Abs(r1[off] - r2[off]) + Math.Abs(r1[off + 1] - r2[off + 1]) + Math.Abs(r1[off + 2] - r2[off + 2]);
                        int luma = (r2[off] + r2[off + 1] + r2[off + 2]) / 3;
                        if (prevLuma >= 0) varSum += Math.Abs(luma - prevLuma);
                        prevLuma = luma;
                        samples++;
                    }
                }
                if (samples == 0) return double.MaxValue;
                // Penalize flat solid-white matches slightly so rich content alignment wins cleanly
                double meanErr = (double)err / samples;
                double meanVar = (double)varSum / samples;
                return meanErr + (meanVar < 1.0 ? 8.0 : 0.0);
            };

            int bestOverlap = 0;
            double bestScore = double.MaxValue;
            for (int ov = maxOverlap; ov >= minOverlap; ov -= 2)
            {
                double sc = evalOverlap(ov);
                if (sc < bestScore) { bestScore = sc; bestOverlap = ov; }
            }
            // Exact 1px refinement around best coarse overlap
            for (int ov = Math.Max(minOverlap, bestOverlap - 2); ov <= Math.Min(maxOverlap, bestOverlap + 2); ov++)
            {
                double sc = evalOverlap(ov);
                if (sc < bestScore) { bestScore = sc; bestOverlap = ov; }
            }
            return bestScore < 24.0 ? bestOverlap : 0;
        }
        finally { top.UnlockBits(bd1); next.UnlockBits(bd2); }
    }

    public static Bitmap StitchVertical(Bitmap top, Bitmap next, int overlap)
    {
        overlap = Math.Max(0, Math.Min(next.Height - 1, overlap));
        int addH = next.Height - overlap;
        var outBmp = new Bitmap(top.Width, top.Height + addH, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(outBmp))
        {
            g.DrawImageUnscaled(top, 0, 0);
            g.DrawImage(next, new Rectangle(0, top.Height, next.Width, addH), new Rectangle(0, overlap, next.Width, addH), GraphicsUnit.Pixel);
        }
        return outBmp;
    }

    public static void RunSelfTest()
    {
        // Test WITH a 36px sticky header that never scrolls + scrolling textured body shifted by 55px (overlap = 145px)
        using (var a = new Bitmap(180, 200, PixelFormat.Format32bppArgb))
        using (var b = new Bitmap(180, 200, PixelFormat.Format32bppArgb))
        {
            using (var ga = Graphics.FromImage(a))
            using (var gb = Graphics.FromImage(b))
            {
                for (int y = 0; y < 200; y++)
                {
                    int rowA = y;
                    int rowB = y + 55;
                    for (int x = 0; x < 180; x += 12)
                    {
                        using (var ba = new SolidBrush(Color.FromArgb(40 + ((rowA * 3 + x) % 180), (rowA * 5) % 220, 200 - (rowA % 160))))
                            ga.FillRectangle(ba, x, y, 12, 1);
                        using (var bb = new SolidBrush(Color.FromArgb(40 + ((rowB * 3 + x) % 180), (rowB * 5) % 220, 200 - (rowB % 160))))
                            gb.FillRectangle(bb, x, y, 12, 1);
                    }
                }
                // Identical 36px sticky header on both frames!
                using (var hdr = new SolidBrush(Color.FromArgb(30, 34, 44)))
                {
                    ga.FillRectangle(hdr, 0, 0, 180, 36);
                    gb.FillRectangle(hdr, 0, 0, 180, 36);
                }
            }
            if (FramesIdenticalInContentBand(a, b))
                throw new InvalidDataException("Sticky header fooled identical-frame detector!");
            int ov = FindVerticalOverlap(a, b);
            if (Math.Abs(ov - 145) > 2) throw new InvalidDataException("Scrolling stitch overlap off with sticky header: expected 145, got " + ov);
            using (var st = StitchVertical(a, b, ov))
            {
                if (Math.Abs(st.Height - 255) > 2) throw new InvalidDataException("Stitched height invalid: " + st.Height);
            }
        }
    }
}

// Interactive Multi-Monitor Snip + Vector Annotation Overlay with Pet Watcher Badge (Audited & Leak-Free)
sealed class SnipOverlayForm : Form
{
    static readonly Color[] Palette =
    {
        Color.FromArgb(238, 62, 62),
        Color.FromArgb(234, 126, 54),
        Color.FromArgb(245, 198, 42),
        Color.FromArgb(46, 178, 108),
        Color.FromArgb(48, 136, 240),
        Color.FromArgb(148, 82, 232),
        Color.FromArgb(250, 250, 252),
        Color.FromArgb(28, 30, 38)
    };

    readonly Bitmap frozenScreen;
    readonly Rectangle virtualBounds;
    readonly List<SnapWindowEntry> snapHierarchy;
    readonly VectorAnnotationEngine engine = new VectorAnnotationEngine();
    readonly int langId;
    readonly bool standaloneEditMode;
    readonly Bitmap petWatcherBadge;
    float viewScale = 1f;

    public Action<Bitmap> OnOcrRequested { get; set; }
    public Action<Bitmap, string> OnQrShareRequested { get; set; }
    public Action<Rectangle> OnGifRecordRequested { get; set; }
    public Action<Rectangle> OnScrollCaptureRequested { get; set; }
    public Action OnShutterSound { get; set; }

    bool selecting = true;
    bool draggingSel, movingSel;
    int resizeHandle = -1;
    Point dragOrigin, moveOffset;
    Rectangle selRect;
    int wheelDepth;

    SnipToolKind activeTool = SnipToolKind.Arrow;
    Color activeColor = Palette[0];
    float activeStroke = 3f;
    AnnotationItem draftItem;
    int selectedItemIdx = -1;
    bool movingItem;
    PointF itemDragLast;

    Point mousePos;
    string toastMsg = "";
    DateTime toastUntil = DateTime.MinValue;
    readonly System.Windows.Forms.Timer toastTimer = new System.Windows.Forms.Timer();

    struct ToolBtn { public Rectangle Rect; public string Tag; public string Label; public int Id; }
    readonly List<ToolBtn> toolBtns = new List<ToolBtn>();
    Rectangle toolbarRect;
    TextBox inlineTextBox;
    Font inlineTextFont;
    Point inlineTextLocalPt;

    public SnipOverlayForm(Bitmap screenFreeze, Rectangle vBounds, List<SnapWindowEntry> windows, int lang, int coatId, bool editExisting)
    {
        frozenScreen = screenFreeze;
        virtualBounds = vBounds;
        snapHierarchy = windows ?? new List<SnapWindowEntry>();
        langId = lang;
        standaloneEditMode = editExisting;
        petWatcherBadge = StudioWindow.RenderRoundPortrait(coatId, 34);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        KeyPreview = true;
        Cursor = Cursors.Cross;

        if (editExisting)
        {
            Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
            int maxW = Math.Max(740, work.Width - 40);
            int maxH = Math.Max(360, work.Height - 40);
            float availW = maxW - 40f;
            float availH = maxH - 128f;
            viewScale = Math.Min(1f, Math.Min(availW / Math.Max(1, frozenScreen.Width), availH / Math.Max(1, frozenScreen.Height)));
            int dispW = Math.Max(16, (int)Math.Round(frozenScreen.Width * viewScale));
            int dispH = Math.Max(16, (int)Math.Round(frozenScreen.Height * viewScale));
            int w = Math.Max(740, Math.Min(maxW, dispW + 40));
            int h = Math.Max(280, Math.Min(maxH, dispH + 128));
            Bounds = new Rectangle(work.Left + (work.Width - w) / 2, work.Top + (work.Height - h) / 2, w, h);
            selecting = false;
            selRect = new Rectangle((w - dispW) / 2, 32, dispW, dispH);
            Cursor = Cursors.Default;
        }
        else
        {
            Bounds = vBounds;
        }

        toastTimer.Interval = 250;
        toastTimer.Tick += delegate { if (DateTime.UtcNow > toastUntil) { toastMsg = ""; toastTimer.Stop(); Invalidate(); } };
    }

    public static Bitmap CaptureVirtualScreen(out Rectangle bounds)
    {
        bounds = SystemInformation.VirtualScreen;
        var bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
            g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
        return bmp;
    }

    PointF ClientToImageLocal(Point clientPt)
    {
        float inv = standaloneEditMode ? (1f / Math.Max(0.05f, viewScale)) : 1f;
        float lx = (clientPt.X - selRect.X) * inv;
        float ly = (clientPt.Y - selRect.Y) * inv;
        float maxW = standaloneEditMode ? frozenScreen.Width : selRect.Width;
        float maxH = standaloneEditMode ? frozenScreen.Height : selRect.Height;
        return new PointF(Math.Max(0f, Math.Min(maxW, lx)), Math.Max(0f, Math.Min(maxH, ly)));
    }

    void ShowToast(string msg)
    {
        toastMsg = msg;
        toastUntil = DateTime.UtcNow.AddMilliseconds(1300);
        toastTimer.Start();
        Invalidate();
    }

    Bitmap BuildFinalCroppedBitmap()
    {
        if (standaloneEditMode)
            return engine.RenderComposite(frozenScreen, null, -1);

        Rectangle r = selRect;
        r.Intersect(new Rectangle(0, 0, frozenScreen.Width, frozenScreen.Height));
        if (r.Width < 2 || r.Height < 2) return null;
        using (var crop = frozenScreen.Clone(r, PixelFormat.Format32bppArgb))
            return engine.RenderComposite(crop, null, -1);
    }

    void CommitCopyAndClose()
    {
        CommitInlineText();
        using (var outBmp = BuildFinalCroppedBitmap())
        {
            if (outBmp != null)
            {
                try { Clipboard.SetImage(outBmp); } catch (Exception) { }
                DailyStats.RecordCapture();
                if (OnShutterSound != null) OnShutterSound();
            }
        }
        Close();
    }

    void CommitSaveAndClose()
    {
        CommitInlineText();
        using (var outBmp = BuildFinalCroppedBitmap())
        {
            if (outBmp != null)
            {
                try { CaptureStore.SaveBitmap(outBmp, "png"); }
                catch (Exception) { CaptureStore.ShowSaveError(this, langId); return; } // stay open so the capture is not lost
                try { Clipboard.SetImage(outBmp); } catch (Exception) { }
                if (OnShutterSound != null) OnShutterSound();
            }
        }
        Close();
    }

    void CommitPinAndClose()
    {
        CommitInlineText();
        using (var outBmp = BuildFinalCroppedBitmap())
        {
            if (outBmp != null)
            {
                Point screenAt = PointToScreen(selRect.Location);
                PinManager.PinBitmap(outBmp, screenAt, langId);
                DailyStats.RecordCapture();
                if (OnShutterSound != null) OnShutterSound();
            }
        }
        Close();
    }

    void CommitQrAndClose()
    {
        CommitInlineText();
        Bitmap outBmp = BuildFinalCroppedBitmap();
        if (outBmp != null)
        {
            if (OnShutterSound != null) OnShutterSound();
            Action<Bitmap, string> cb = OnQrShareRequested;
            Close();
            if (cb != null) cb(outBmp, Path.GetFileName(CaptureStore.NextFilePath("png")));
            else outBmp.Dispose();
        }
        else Close();
    }

    void CommitOcrAndClose()
    {
        CommitInlineText();
        Bitmap outBmp = BuildFinalCroppedBitmap();
        if (outBmp != null)
        {
            Action<Bitmap> cb = OnOcrRequested;
            Close();
            if (cb != null) cb(outBmp);
            else outBmp.Dispose();
        }
        else Close();
    }

    void DisposeInlineTextBox()
    {
        if (inlineTextBox != null)
        {
            Controls.Remove(inlineTextBox);
            inlineTextBox.Dispose();
            inlineTextBox = null;
        }
        if (inlineTextFont != null)
        {
            inlineTextFont.Dispose();
            inlineTextFont = null;
        }
    }

    void StartInlineText(Point clientPt, PointF imageLocal)
    {
        CommitInlineText();
        inlineTextLocalPt = new Point((int)Math.Round(imageLocal.X), (int)Math.Round(imageLocal.Y));
        inlineTextFont = new Font("Segoe UI", 14f, FontStyle.Bold, GraphicsUnit.Pixel);
        inlineTextBox = new TextBox
        {
            Multiline = true,
            BorderStyle = BorderStyle.FixedSingle,
            Font = inlineTextFont,
            ForeColor = activeColor,
            BackColor = Color.White,
            Bounds = new Rectangle(Math.Max(4, Math.Min(Width - 196, clientPt.X)), Math.Max(4, Math.Min(Height - 50, clientPt.Y)), 190, 44)
        };
        inlineTextBox.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { CancelInlineText(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.Enter) { CommitInlineText(); e.Handled = true; }
        };
        Controls.Add(inlineTextBox);
        inlineTextBox.Focus();
    }

    void CommitInlineText()
    {
        if (inlineTextBox == null) return;
        string txt = inlineTextBox.Text.Trim();
        DisposeInlineTextBox();
        if (!string.IsNullOrEmpty(txt))
        {
            engine.Add(new AnnotationItem
            {
                Kind = SnipToolKind.Text,
                Start = inlineTextLocalPt,
                Color = activeColor,
                StrokeWidth = activeStroke,
                Text = txt
            });
            Invalidate();
        }
    }

    void CancelInlineText()
    {
        if (inlineTextBox == null) return;
        DisposeInlineTextBox();
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (selecting && !draggingSel)
        {
            wheelDepth = Math.Max(0, wheelDepth + (e.Delta > 0 ? 1 : -1));
            UpdateAutoWindowSelection(e.Location);
            Invalidate();
        }
        else if (!selecting)
        {
            activeStroke = Math.Max(1.5f, Math.Min(12f, activeStroke + (e.Delta > 0 ? 0.5f : -0.5f)));
            if (selectedItemIdx >= 0 && selectedItemIdx < engine.Count)
            {
                engine.PushUndoState();
                engine.Get(selectedItemIdx).StrokeWidth = activeStroke;
            }
            ShowToast(string.Format("Size: {0:F1}px", activeStroke));
        }
        base.OnMouseWheel(e);
    }

    void UpdateAutoWindowSelection(Point clientPt)
    {
        Point scrPt = new Point(virtualBounds.X + clientPt.X, virtualBounds.Y + clientPt.Y);
        Rectangle r = WindowSnapper.HitTestHierarchy(snapHierarchy, scrPt, wheelDepth);
        selRect = new Rectangle(r.X - virtualBounds.X, r.Y - virtualBounds.Y, r.Width, r.Height);
    }

    int HitResizeHandle(Point p)
    {
        if (standaloneEditMode || selRect.Width < 12) return -1;
        Point[] pts = GetHandleCenters(selRect);
        for (int i = 0; i < pts.Length; i++)
            if (Math.Abs(p.X - pts[i].X) <= 7 && Math.Abs(p.Y - pts[i].Y) <= 7) return i;
        return -1;
    }

    static Point[] GetHandleCenters(Rectangle r)
    {
        int mx = r.Left + r.Width / 2, my = r.Top + r.Height / 2;
        return new[]
        {
            new Point(r.Left, r.Top), new Point(mx, r.Top), new Point(r.Right, r.Top),
            new Point(r.Right, my), new Point(r.Right, r.Bottom), new Point(mx, r.Bottom),
            new Point(r.Left, r.Bottom), new Point(r.Left, my)
        };
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        mousePos = e.Location;
        if (e.Button == MouseButtons.Right)
        {
            if (inlineTextBox != null) { CancelInlineText(); return; }
            if (!selecting && !standaloneEditMode)
            {
                selecting = true;
                selectedItemIdx = -1;
                Cursor = Cursors.Cross;
                Invalidate();
                return;
            }
            Close();
            return;
        }
        if (e.Button != MouseButtons.Left) return;

        if (!selecting && toolbarRect.Contains(e.Location))
        {
            CommitInlineText();
            for (int i = 0; i < toolBtns.Count; i++)
            {
                if (toolBtns[i].Rect.Contains(e.Location)) { HandleToolbarClick(toolBtns[i]); return; }
            }
            return;
        }

        if (selecting)
        {
            draggingSel = true;
            dragOrigin = e.Location;
            return;
        }

        CommitInlineText();

        if (activeTool == SnipToolKind.Select)
        {
            resizeHandle = HitResizeHandle(e.Location);
            if (resizeHandle >= 0)
            {
                if (engine.Count > 0) engine.PushUndoState();
                return;
            }
        }

        if (selRect.Contains(e.Location))
        {
            PointF local = ClientToImageLocal(e.Location);
            if (activeTool == SnipToolKind.Select)
            {
                int hit = engine.HitTest(local);
                selectedItemIdx = hit;
                if (hit >= 0) { movingItem = true; itemDragLast = local; engine.PushUndoState(); }
                else if (!standaloneEditMode) { movingSel = true; moveOffset = new Point(e.X - selRect.X, e.Y - selRect.Y); }
                Invalidate();
                return;
            }
            if (activeTool == SnipToolKind.Text)
            {
                StartInlineText(e.Location, local);
                return;
            }
            selectedItemIdx = -1;
            draftItem = new AnnotationItem
            {
                Kind = activeTool,
                Start = local,
                End = local,
                Color = activeColor,
                StrokeWidth = activeStroke,
                StepNum = activeTool == SnipToolKind.StepNumber ? engine.NextStepNumber : 0
            };
            if (activeTool == SnipToolKind.Freehand || activeTool == SnipToolKind.Highlighter)
                draftItem.Points = new List<PointF> { local };
            Invalidate();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        mousePos = e.Location;
        if (selecting)
        {
            if (draggingSel)
            {
                int x0 = Math.Min(dragOrigin.X, e.X), y0 = Math.Min(dragOrigin.Y, e.Y);
                int w = Math.Abs(e.X - dragOrigin.X), h = Math.Abs(e.Y - dragOrigin.Y);
                if (w >= 4 || h >= 4) selRect = new Rectangle(x0, y0, Math.Max(4, w), Math.Max(4, h));
            }
            else
            {
                UpdateAutoWindowSelection(e.Location);
            }
            Invalidate();
            return;
        }

        if (resizeHandle >= 0)
        {
            int oldL = selRect.Left, oldT = selRect.Top;
            int l = oldL, t = oldT, r = selRect.Right, b = selRect.Bottom;
            int ex = Math.Max(0, Math.Min(Width, e.X));
            int ey = Math.Max(0, Math.Min(Height, e.Y));
            if (resizeHandle == 0 || resizeHandle == 6 || resizeHandle == 7) l = Math.Min(r - 16, ex);
            if (resizeHandle == 2 || resizeHandle == 3 || resizeHandle == 4) r = Math.Max(l + 16, ex);
            if (resizeHandle == 0 || resizeHandle == 1 || resizeHandle == 2) t = Math.Min(b - 16, ey);
            if (resizeHandle == 4 || resizeHandle == 5 || resizeHandle == 6) b = Math.Max(t + 16, ey);
            selRect = Rectangle.FromLTRB(l, t, r, b);
            // Keep privacy Blur/Mosaic/Arrows anchored to exact underlying image pixels!
            if (l != oldL || t != oldT) engine.OffsetAll(oldL - l, oldT - t);
            Invalidate();
            return;
        }
        if (movingSel)
        {
            int nx = Math.Max(0, Math.Min(Width - selRect.Width, e.X - moveOffset.X));
            int ny = Math.Max(0, Math.Min(Height - selRect.Height, e.Y - moveOffset.Y));
            selRect = new Rectangle(nx, ny, selRect.Width, selRect.Height);
            Invalidate();
            return;
        }
        if (movingItem && selectedItemIdx >= 0 && selectedItemIdx < engine.Count)
        {
            PointF local = ClientToImageLocal(e.Location);
            engine.Get(selectedItemIdx).Offset(local.X - itemDragLast.X, local.Y - itemDragLast.Y);
            itemDragLast = local;
            Invalidate();
            return;
        }
        if (draftItem != null)
        {
            PointF local = ClientToImageLocal(e.Location);
            draftItem.End = local;
            if (draftItem.Points != null)
            {
                PointF prev = draftItem.Points[draftItem.Points.Count - 1];
                if ((local.X - prev.X) * (local.X - prev.X) + (local.Y - prev.Y) * (local.Y - prev.Y) >= 4f)
                    draftItem.Points.Add(local);
            }
            Invalidate();
            return;
        }
        if (toolbarRect.Contains(e.Location) || selRect.Contains(e.Location)) Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (selecting && draggingSel)
        {
            draggingSel = false;
            if (selRect.Width >= 8 && selRect.Height >= 8)
            {
                selecting = false;
                Cursor = Cursors.Default;
                Invalidate();
            }
            return;
        }
        resizeHandle = -1;
        movingSel = false;
        movingItem = false;
        if (draftItem != null)
        {
            bool valid = draftItem.Kind == SnipToolKind.StepNumber;
            if (!valid && (draftItem.Kind == SnipToolKind.Freehand || draftItem.Kind == SnipToolKind.Highlighter))
                valid = draftItem.Points != null && draftItem.Points.Count >= 2;
            else if (!valid)
            {
                float dx = Math.Abs(draftItem.End.X - draftItem.Start.X);
                float dy = Math.Abs(draftItem.End.Y - draftItem.Start.Y);
                valid = (dx >= 3f || dy >= 3f);
            }
            if (valid) engine.Add(draftItem);
            draftItem = null;
            Invalidate();
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        if (!selecting && selRect.Contains(e.Location) && activeTool == SnipToolKind.Select)
            CommitCopyAndClose();
        base.OnMouseDoubleClick(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (inlineTextBox != null) return;
        if (e.KeyCode == Keys.Escape) { Close(); return; }
        if (selecting && !e.Control && !e.Alt && e.KeyCode == Keys.C)
        {
            Color px = SamplePixelAt(mousePos);
            string hex = string.Format("#{0:X2}{1:X2}{2:X2}", px.R, px.G, px.B);
            try { Clipboard.SetText(hex); } catch (Exception) { }
            ShowToast((langId == 0 ? "Đã copy " : "Copied ") + hex);
            return;
        }
        if (e.Control && e.KeyCode == Keys.Z) { engine.Undo(); selectedItemIdx = -1; Invalidate(); return; }
        if (e.Control && e.KeyCode == Keys.Y) { engine.Redo(); selectedItemIdx = -1; Invalidate(); return; }
        if (!selecting)
        {
            if (e.KeyCode == Keys.Enter || (e.Control && e.KeyCode == Keys.C)) { CommitCopyAndClose(); return; }
            if (e.Control && e.KeyCode == Keys.S) { CommitSaveAndClose(); return; }
            if (e.Control && e.KeyCode == Keys.T) { CommitPinAndClose(); return; }
            if (e.KeyCode == Keys.Delete && selectedItemIdx >= 0) { engine.RemoveAt(selectedItemIdx); selectedItemIdx = -1; Invalidate(); return; }
            if (!e.Control && !e.Alt)
            {
                if (e.KeyCode == Keys.V) { activeTool = SnipToolKind.Select; Invalidate(); }
                else if (e.KeyCode == Keys.R) { activeTool = SnipToolKind.Rect; Invalidate(); }
                else if (e.KeyCode == Keys.U) { activeTool = SnipToolKind.RoundRect; Invalidate(); }
                else if (e.KeyCode == Keys.E) { activeTool = SnipToolKind.Ellipse; Invalidate(); }
                else if (e.KeyCode == Keys.A) { activeTool = SnipToolKind.Arrow; Invalidate(); }
                else if (e.KeyCode == Keys.W) { activeTool = SnipToolKind.CurvedArrow; Invalidate(); }
                else if (e.KeyCode == Keys.P) { activeTool = SnipToolKind.Freehand; Invalidate(); }
                else if (e.KeyCode == Keys.H) { activeTool = SnipToolKind.Highlighter; Invalidate(); }
                else if (e.KeyCode == Keys.B) { activeTool = SnipToolKind.Blur; Invalidate(); }
                else if (e.KeyCode == Keys.M) { activeTool = SnipToolKind.Mosaic; Invalidate(); }
                else if (e.KeyCode == Keys.K) { activeTool = SnipToolKind.Blackout; Invalidate(); }
                else if (e.KeyCode == Keys.N) { activeTool = SnipToolKind.StepNumber; Invalidate(); }
                else if (e.KeyCode == Keys.T) { activeTool = SnipToolKind.Text; Invalidate(); }
            }
        }
    }

    Color SamplePixelAt(Point p)
    {
        if (p.X < 0 || p.Y < 0 || p.X >= frozenScreen.Width || p.Y >= frozenScreen.Height) return Color.Black;
        return frozenScreen.GetPixel(p.X, p.Y);
    }

    void HandleToolbarClick(ToolBtn b)
    {
        if (b.Tag == "tool") { activeTool = (SnipToolKind)b.Id; selectedItemIdx = -1; Invalidate(); }
        else if (b.Tag == "color")
        {
            activeColor = Palette[b.Id];
            if (selectedItemIdx >= 0 && selectedItemIdx < engine.Count)
            {
                engine.PushUndoState();
                engine.Get(selectedItemIdx).Color = activeColor;
            }
            Invalidate();
        }
        else if (b.Tag == "undo") { engine.Undo(); selectedItemIdx = -1; Invalidate(); }
        else if (b.Tag == "redo") { engine.Redo(); selectedItemIdx = -1; Invalidate(); }
        else if (b.Tag == "ocr") CommitOcrAndClose();
        else if (b.Tag == "scroll")
        {
            if (!standaloneEditMode)
            {
                Rectangle scr = new Rectangle(virtualBounds.X + selRect.X, virtualBounds.Y + selRect.Y, selRect.Width, selRect.Height);
                Action<Rectangle> cb = OnScrollCaptureRequested;
                Close();
                if (cb != null) cb(scr);
            }
        }
        else if (b.Tag == "gif")
        {
            if (!standaloneEditMode)
            {
                Rectangle scr = new Rectangle(virtualBounds.X + selRect.X, virtualBounds.Y + selRect.Y, selRect.Width, selRect.Height);
                Action<Rectangle> cb = OnGifRecordRequested;
                Close();
                if (cb != null) cb(scr);
            }
        }
        else if (b.Tag == "qr") CommitQrAndClose();
        else if (b.Tag == "save") CommitSaveAndClose();
        else if (b.Tag == "pin") CommitPinAndClose();
        else if (b.Tag == "copy") CommitCopyAndClose();
        else if (b.Tag == "close") Close();
    }

    Rectangle GetMonitorClientRect(Point clientPt)
    {
        if (standaloneEditMode) return new Rectangle(0, 0, Width, Height);
        Point scr = new Point(virtualBounds.X + clientPt.X, virtualBounds.Y + clientPt.Y);
        Rectangle m = Screen.FromPoint(scr).Bounds;
        return new Rectangle(m.X - virtualBounds.X, m.Y - virtualBounds.Y, m.Width, m.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        if (standaloneEditMode)
        {
            g.Clear(Color.FromArgb(30, 32, 42));
            using (var preview = engine.RenderComposite(frozenScreen, draftItem, selectedItemIdx))
            {
                g.InterpolationMode = viewScale < 0.999f ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
                g.DrawImage(preview, selRect);
            }
        }
        else
        {
            g.DrawImageUnscaled(frozenScreen, 0, 0);
            using (var scrim = new SolidBrush(Color.FromArgb(118, 12, 14, 20)))
            {
                if (selRect.Width <= 0 || selRect.Height <= 0)
                {
                    g.FillRectangle(scrim, 0, 0, Width, Height);
                }
                else
                {
                    g.FillRectangle(scrim, 0, 0, Width, selRect.Top);
                    g.FillRectangle(scrim, 0, selRect.Bottom, Width, Height - selRect.Bottom);
                    g.FillRectangle(scrim, 0, selRect.Top, selRect.Left, selRect.Height);
                    g.FillRectangle(scrim, selRect.Right, selRect.Top, Width - selRect.Right, selRect.Height);
                }
            }

            if (!selecting && selRect.Width >= 2 && selRect.Height >= 2)
            {
                Rectangle clip = selRect;
                clip.Intersect(new Rectangle(0, 0, frozenScreen.Width, frozenScreen.Height));
                if (clip.Width >= 2 && clip.Height >= 2)
                {
                    using (var crop = frozenScreen.Clone(clip, PixelFormat.Format32bppArgb))
                    using (var comp = engine.RenderComposite(crop, draftItem, selectedItemIdx))
                        g.DrawImageUnscaled(comp, clip.X, clip.Y);
                }
            }
        }

        if (selRect.Width >= 4 && selRect.Height >= 4)
        {
            using (var pen = new Pen(Color.FromArgb(234, 126, 54), 2f))
                g.DrawRectangle(pen, selRect.X, selRect.Y, selRect.Width, selRect.Height);
            if (!selecting && !standaloneEditMode)
            {
                Point[] hs = GetHandleCenters(selRect);
                using (var wb = new SolidBrush(Color.White))
                using (var bp = new Pen(Color.FromArgb(234, 126, 54), 1.6f))
                {
                    for (int i = 0; i < hs.Length; i++)
                    {
                        var hr = new Rectangle(hs[i].X - 4, hs[i].Y - 4, 8, 8);
                        g.FillRectangle(wb, hr);
                        g.DrawRectangle(bp, hr);
                    }
                }
            }
            int dispW = standaloneEditMode ? frozenScreen.Width : selRect.Width;
            int dispH = standaloneEditMode ? frozenScreen.Height : selRect.Height;
            string dim = string.Format("{0} × {1} px", dispW, dispH);
            using (var f = new Font("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var bg = new SolidBrush(Color.FromArgb(215, 22, 24, 32)))
            using (var wb = new SolidBrush(Color.White))
            {
                SizeF ds = g.MeasureString(dim, f);
                int dw = Math.Max(92, (int)Math.Ceiling(ds.Width) + 14);
                int dy = selRect.Top >= 28 ? selRect.Top - 26 : selRect.Top + 6;
                int dx = selRect.Top >= 28 ? selRect.Left : selRect.Left + 6;
                g.FillRectangle(bg, dx, dy, dw, 22);
                g.DrawString(dim, f, wb, dx + 6, dy + 3);
            }
        }

        if (selecting) DrawMagnifierLoupe(g);
        else DrawFloatingToolbar(g);

        if (!string.IsNullOrEmpty(toastMsg))
        {
            using (var f = new Font("Segoe UI", 12.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var bg = new SolidBrush(Color.FromArgb(225, 28, 32, 42)))
            using (var wb = new SolidBrush(Color.White))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                SizeF sz = g.MeasureString(toastMsg, f);
                var r = new RectangleF((Width - sz.Width - 24) / 2f, 20, sz.Width + 24, 30);
                g.FillRectangle(bg, r);
                g.DrawString(toastMsg, f, wb, r, sf);
            }
        }
    }

    void DrawMagnifierLoupe(Graphics g)
    {
        Rectangle mon = GetMonitorClientRect(mousePos);
        int lw = 158, lh = 166;
        int lx = mousePos.X + 20, ly = mousePos.Y + 20;
        if (lx + lw > mon.Right - 8) lx = mousePos.X - lw - 20;
        if (ly + lh > mon.Bottom - 8) ly = mousePos.Y - lh - 20;
        lx = Math.Max(mon.Left + 8, Math.Min(mon.Right - lw - 8, lx));
        ly = Math.Max(mon.Top + 8, Math.Min(mon.Bottom - lh - 8, ly));

        using (var bg = new SolidBrush(Color.FromArgb(238, 24, 26, 34)))
        using (var border = new Pen(Color.FromArgb(234, 126, 54), 1.8f))
        {
            g.FillRectangle(bg, lx, ly, lw, lh);
            g.DrawRectangle(border, lx, ly, lw, lh);
        }

        // Exact crosshair-aligned 4x pixel magnification even at screen edges!
        int sx0 = mousePos.X - 17, sy0 = mousePos.Y - 12;
        Rectangle zoomBox = new Rectangle(lx + 9, ly + 7, 140, 100);
        using (var blk = new SolidBrush(Color.Black)) g.FillRectangle(blk, zoomBox);
        Rectangle srcR = new Rectangle(sx0, sy0, 35, 25);
        Rectangle validSrc = Rectangle.Intersect(srcR, new Rectangle(0, 0, frozenScreen.Width, frozenScreen.Height));
        if (validSrc.Width > 0 && validSrc.Height > 0)
        {
            Rectangle dstR = new Rectangle(
                zoomBox.X + (validSrc.X - sx0) * 4,
                zoomBox.Y + (validSrc.Y - sy0) * 4,
                validSrc.Width * 4,
                validSrc.Height * 4);
            var prevInterp = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(frozenScreen, dstR, validSrc, GraphicsUnit.Pixel);
            g.InterpolationMode = prevInterp;
        }

        using (var cross = new Pen(Color.FromArgb(215, 234, 126, 54), 1.5f))
        {
            g.DrawLine(cross, zoomBox.X + 70, zoomBox.Y, zoomBox.X + 70, zoomBox.Bottom);
            g.DrawLine(cross, zoomBox.X, zoomBox.Y + 50, zoomBox.Right, zoomBox.Y + 50);
        }

        Color c = SamplePixelAt(mousePos);
        string hex = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        string rgb = string.Format("RGB({0},{1},{2})", c.R, c.G, c.B);
        using (var sw = new SolidBrush(c)) g.FillRectangle(sw, lx + 9, ly + 114, 16, 16);
        using (var f = new Font("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fs = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var wb = new SolidBrush(Color.White))
        using (var mb = new SolidBrush(Color.FromArgb(180, 184, 198)))
        {
            g.DrawString(hex, f, wb, lx + 29, ly + 113);
            g.DrawString(rgb, fs, mb, lx + 9, ly + 133);
            g.DrawString(langId == 0 ? "C: Copy màu · Cuộn: Cửa sổ" : "C: Copy HEX · Wheel: Snap", fs, mb, lx + 9, ly + 148);
        }
    }

    static void DrawUndoRedoIcon(Graphics g, Rectangle r, bool isUndo, bool enabled)
    {
        Color col = enabled ? Color.White : Color.FromArgb(115, 120, 134);
        float cx = r.X + r.Width * 0.5f, cy = r.Y + r.Height * 0.52f;
        using (var pen = new Pen(col, 2.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            if (isUndo)
            {
                g.DrawArc(pen, cx - 6f, cy - 4f, 12f, 10f, 180, 180);
                g.DrawLine(pen, cx - 6f, cy + 1f, cx - 9f, cy - 2f);
                g.DrawLine(pen, cx - 6f, cy + 1f, cx - 2.5f, cy - 1.5f);
            }
            else
            {
                g.DrawArc(pen, cx - 6f, cy - 4f, 12f, 10f, 180, 180);
                g.DrawLine(pen, cx + 6f, cy + 1f, cx + 9f, cy - 2f);
                g.DrawLine(pen, cx + 6f, cy + 1f, cx + 2.5f, cy - 1.5f);
            }
        }
    }

    static void DrawStepNumberIcon(Graphics g, Rectangle r, bool active)
    {
        float cx = r.X + r.Width * 0.5f, cy = r.Y + r.Height * 0.5f;
        using (var pen = new Pen(Color.White, 1.6f))
            g.DrawEllipse(pen, cx - 8f, cy - 8f, 16f, 16f);
        using (var nf = new Font("Segoe UI", 10.5f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var wb = new SolidBrush(Color.White))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString("1", nf, wb, new RectangleF(cx - 8f, cy - 7.5f, 16f, 16f), sf);
    }

    void DrawFloatingToolbar(Graphics g)
    {
        toolBtns.Clear();
        bool vi = langId == 0;
        // Clamp toolbar strictly to the monitor containing selRect (never into multi-monitor dead zones!)
        Point anchor = new Point(Math.Max(0, selRect.Right - 1), Math.Max(0, selRect.Bottom - 1));
        Rectangle mon = GetMonitorClientRect(anchor);

        int tbW = 716, tbH = 76;
        int tx = Math.Max(mon.Left + 8, Math.Min(mon.Right - tbW - 8, selRect.Right - tbW));
        int ty = selRect.Bottom + 10;
        if (ty + tbH > mon.Bottom - 8) ty = selRect.Top - tbH - 10;
        if (ty < mon.Top + 8 || ty + tbH > mon.Bottom - 8) ty = mon.Bottom - tbH - 12;
        toolbarRect = new Rectangle(tx, ty, tbW, tbH);

        using (var bg = new SolidBrush(Color.FromArgb(245, 28, 30, 40)))
        using (var border = new Pen(Color.FromArgb(120, 234, 126, 54), 1.5f))
        {
            g.FillRectangle(bg, toolbarRect);
            g.DrawRectangle(border, toolbarRect);
        }

        if (petWatcherBadge != null)
            g.DrawImage(petWatcherBadge, tx + 7, ty + 5, 30, 30);

        // Row 1: 13 crisp tools evenly distributed across 716px (ends at tx + 702)
        string[] toolLabels = { "Chọn", "Vuông", "Bo góc", "Tròn", "Mũi tên", "Cong", "Bút", "Tô sáng", "Làm mờ", "Mosaic", "Che đen", "1·2·3", "Chữ" };
        string[] toolLabelsEn = { "Move", "Rect", "Round", "Oval", "Arrow", "Curve", "Pen", "Mark", "Blur", "Mosaic", "Redact", "1·2·3", "Text" };
        int x = tx + 44, y1 = ty + 6;
        using (var f = new Font("Segoe UI", 10.5f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            for (int i = 0; i < 13; i++)
            {
                string lbl = vi ? toolLabels[i] : toolLabelsEn[i];
                int bw = (i == 4 || i == 7 || i == 8 || i == 9 || i == 10) ? 54 : 44;
                var r = new Rectangle(x, y1, bw, 28);
                bool active = (int)activeTool == i;
                bool hov = r.Contains(mousePos);
                using (var br = new SolidBrush(active ? Color.FromArgb(234, 126, 54) : hov ? Color.FromArgb(62, 66, 82) : Color.FromArgb(42, 45, 58)))
                    g.FillRectangle(br, r);
                if (i == 11) DrawStepNumberIcon(g, r, active);
                else using (var tb = new SolidBrush(Color.White)) g.DrawString(lbl, f, tb, r, sf);
                toolBtns.Add(new ToolBtn { Rect = r, Tag = "tool", Label = lbl, Id = i });
                x += bw + 3;
            }

            // Row 2: 8 visible color swatches + crisp vector Undo/Redo + Actions flush-aligned with Row 1 right edge (tx + 702)!
            int cx = tx + 10, y2 = ty + 41;
            using (var rim = new Pen(Color.FromArgb(135, 255, 255, 255), 1.1f))
            {
                for (int i = 0; i < Palette.Length; i++)
                {
                    var cr = new Rectangle(cx, y2 + 4, 18, 18);
                    using (var sb = new SolidBrush(Palette[i])) g.FillEllipse(sb, cr);
                    g.DrawEllipse(rim, cr);
                    if (activeColor.ToArgb() == Palette[i].ToArgb())
                        using (var wp = new Pen(Color.White, 2f)) g.DrawEllipse(wp, cr.X - 2, cr.Y - 2, cr.Width + 4, cr.Height + 4);
                    toolBtns.Add(new ToolBtn { Rect = new Rectangle(cr.X - 2, cr.Y - 2, 22, 22), Tag = "color", Id = i });
                    cx += 23;
                }
            }

            cx += 26;
            string[,] acts =
            {
                { "undo", "", "58,62,76" },
                { "redo", "", "58,62,76" },
                { "ocr", "OCR", "54,126,214" },
                { "scroll", vi ? "Cuộn" : "Scroll", "54,126,214" },
                { "gif", "GIF", "192,72,118" },
                { "qr", "QR", "72,114,214" },
                { "save", vi ? "Lưu" : "Save", "62,68,84" },
                { "pin", vi ? "Ghim" : "Pin", "234,126,54" },
                { "copy", vi ? "Copy ✓" : "Copy ✓", "44,164,104" },
                { "close", "×", "184,64,64" }
            };
            for (int i = 0; i < acts.GetLength(0); i++)
            {
                string tag = acts[i, 0], lbl = acts[i, 1];
                string[] rgb = acts[i, 2].Split(',');
                Color bgc = Color.FromArgb(int.Parse(rgb[0]), int.Parse(rgb[1]), int.Parse(rgb[2]));
                int bw = tag == "copy" ? 68 : (tag == "undo" || tag == "redo" || tag == "close") ? 30 : 48;
                var r = new Rectangle(cx, y2, bw, 27);
                bool disabled = standaloneEditMode && (tag == "scroll" || tag == "gif");
                if (disabled)
                {
                    using (var br = new SolidBrush(Color.FromArgb(42, 45, 56))) g.FillRectangle(br, r);
                    using (var tb = new SolidBrush(Color.FromArgb(108, 112, 126))) g.DrawString(lbl, f, tb, r, sf);
                }
                else
                {
                    using (var br = new SolidBrush(r.Contains(mousePos) ? ControlPaint.Light(bgc, 0.15f) : bgc))
                        g.FillRectangle(br, r);
                    if (tag == "undo") DrawUndoRedoIcon(g, r, true, engine.CanUndo);
                    else if (tag == "redo") DrawUndoRedoIcon(g, r, false, engine.CanRedo);
                    else using (var tb = new SolidBrush(Color.White)) g.DrawString(lbl, f, tb, r, sf);
                    toolBtns.Add(new ToolBtn { Rect = r, Tag = tag, Label = lbl });
                }
                cx += bw + 4;
            }
        }
    }

    public static Bitmap RenderToolbarDemoSnapshot(int coatId)
    {
        using (var bg = new Bitmap(716, 250, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bg))
            {
                g.Clear(Color.FromArgb(244, 246, 250));
                using (var f = new Font("Segoe UI", 16f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var br = new SolidBrush(Color.FromArgb(35, 38, 48)))
                    g.DrawString("MyCursorPet Snip & Vector Annotation Demo — Tiếng Việt có dấu", f, br, 24, 18);
                using (var sb = new SolidBrush(Color.FromArgb(215, 224, 238)))
                    g.FillRectangle(sb, 24, 54, 668, 174);
                using (var f2 = new Font("Consolas", 13f, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var br = new SolidBrush(Color.FromArgb(30, 34, 46)))
                {
                    g.DrawString("Secret Token: sk-live-9876543210-SENSITIVE-DATA", f2, br, 38, 78);
                    g.DrawString("Phone Number: 0912-345-678 (Privacy Blur + Mosaic Demo)", f2, br, 38, 120);
                }
            }
            using (var f = new SnipOverlayForm(new Bitmap(bg), new Rectangle(0, 0, 716, 250), null, 0, coatId, true))
            {
                f.engine.Add(new AnnotationItem { Kind = SnipToolKind.Blur, Start = new PointF(145, 70), End = new PointF(510, 104), StrokeWidth = 4f });
                f.engine.Add(new AnnotationItem { Kind = SnipToolKind.Mosaic, Start = new PointF(145, 114), End = new PointF(340, 146), StrokeWidth = 3f });
                f.engine.Add(new AnnotationItem { Kind = SnipToolKind.RoundRect, Start = new PointF(20, 50), End = new PointF(696, 232), Color = Color.FromArgb(234, 126, 54), StrokeWidth = 3f });
                f.engine.Add(new AnnotationItem { Kind = SnipToolKind.CurvedArrow, Start = new PointF(560, 190), End = new PointF(410, 140), Color = Color.FromArgb(238, 62, 62), StrokeWidth = 3.5f });
                f.engine.Add(new AnnotationItem { Kind = SnipToolKind.StepNumber, Start = new PointF(580, 190), End = new PointF(580, 190), Color = Color.FromArgb(238, 62, 62), StrokeWidth = 3f });
                f.engine.Add(new AnnotationItem { Kind = SnipToolKind.Text, Start = new PointF(38, 170), Color = Color.FromArgb(36, 98, 214), StrokeWidth = 3f, Text = "Che thông tin nhạy cảm & vẽ mũi tên cong!" });
                f.viewScale = 1f;
                f.selRect = new Rectangle(12, 34, 716, 250);
                f.ClientSize = new Size(740, 384);
                var snap = new Bitmap(740, 384, PixelFormat.Format32bppArgb);
                using (var sg = Graphics.FromImage(snap))
                    f.OnPaint(new PaintEventArgs(sg, new Rectangle(0, 0, 740, 384)));
                return snap;
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            toastTimer.Stop(); toastTimer.Dispose();
            DisposeInlineTextBox();
            if (petWatcherBadge != null) petWatcherBadge.Dispose();
            if (frozenScreen != null) frozenScreen.Dispose();
        }
        base.Dispose(disposing);
    }
}
