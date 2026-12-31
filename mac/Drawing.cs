using System;
using System.Runtime.InteropServices;

// The part of GDI+ the shared code draws with, recorded as commands that Canvas.swift replays.
// Opcodes and their operand order must match `replay` there.
namespace System.Drawing
{
    using System.Drawing.Drawing2D;
    using System.Drawing.Imaging;

    internal enum Op
    {
        Save, Restore, Transform, Reset, Begin, Move, Line, Bezier, Ellipse, Close, Fill, Stroke, Clip, Text, Gradient, Glow
    }

    internal sealed class CommandList
    {
        double[] data = GC.AllocateArray<double>(256, true);
        bool stale;
        public int Count { get; private set; }
        public nint Address { get { return Marshal.UnsafeAddrOfPinnedArrayElement(data, 0); } }
        public ReadOnlySpan<double> Items { get { return data.AsSpan(0, Count); } }
        public void Clear() { Count = 0; stale = false; }

        // Called when the picture goes on screen: the next command starts a new one.
        public void Present()
        {
            if (stale) Count = 0;
            stale = true;
        }

        public void Add(Op op, params ReadOnlySpan<double> operands)
        {
            Reserve(operands.Length + 1);
            data[Count++] = (int)op;
            operands.CopyTo(data.AsSpan(Count));
            Count += operands.Length;
        }

        public void Append(string text)
        {
            Reserve(text.Length);
            foreach (char c in text) data[Count++] = c;
        }

        public void Append(CommandList other)
        {
            Reserve(other.Count);
            other.Items.CopyTo(data.AsSpan(Count));
            Count += other.Count;
        }

        public Span<double> Edit() { return data.AsSpan(0, Count); }

        void Reserve(int extra)
        {
            if (stale) Clear();
            if (Count + extra <= data.Length) return;
            double[] grown = GC.AllocateArray<double>(Math.Max(data.Length * 2, Count + extra), true);
            Items.CopyTo(grown);
            data = grown;
        }
    }

    internal enum FlushIntention { Flush, Sync }

    internal sealed unsafe class Graphics : IDisposable
    {
        public readonly CommandList Commands = new CommandList();
        readonly GraphicsPath shape = new GraphicsPath();

        // Text is laid out by the system's own engine: characters, length, em size, width to wrap at (0: one line), result.
        public static delegate* unmanaged<char*, int, double, double, double*, void> Measure;

        public static Graphics FromImage(Bitmap image) { return image.Painter; }
        public SmoothingMode SmoothingMode { get; set; }
        public InterpolationMode InterpolationMode { get; set; }
        public PixelOffsetMode PixelOffsetMode { get; set; }
        public void Dispose() { }
        public void Flush(FlushIntention intention) { }
        public void Clear(Color color) { Commands.Clear(); }
        public void ResetClip() { } // only ever called on an empty picture

        public void ResetTransform() { Commands.Add(Op.Reset); }
        public void TranslateTransform(float x, float y) { Commands.Add(Op.Transform, 1, 0, 0, 1, x, y); }
        public void ScaleTransform(float x, float y) { Commands.Add(Op.Transform, x, 0, 0, y, 0, 0); }
        public void RotateTransform(float degrees)
        {
            double a = degrees * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
            Commands.Add(Op.Transform, c, s, -s, c, 0, 0);
        }
        public GraphicsState Save() { Commands.Add(Op.Save); return null; }
        public void Restore(GraphicsState state) { Commands.Add(Op.Restore); }
        public void SetClip(GraphicsPath path) { Outline(path); Commands.Add(Op.Clip); }
        public void SetClip(GraphicsPath path, CombineMode mode) { SetClip(path); }

        public void FillPath(Brush brush, GraphicsPath path)
        {
            Outline(path);
            brush.Fill(Commands);
        }
        public void DrawPath(Pen pen, GraphicsPath path)
        {
            Outline(path);
            Commands.Add(Op.Stroke, pen.Color.ToArgb() & 0xffffff, pen.Color.A / 255.0, pen.Width,
                pen.StartCap == LineCap.Round ? 1 : 0, pen.LineJoin == LineJoin.Round ? 1 : 0, pen.DashStyle == DashStyle.Dash ? 1 : 0);
        }
        void Outline(GraphicsPath path) { Commands.Add(Op.Begin); Commands.Append(path.Commands); }

        public void FillEllipse(Brush brush, RectangleF r) { FillEllipse(brush, r.X, r.Y, r.Width, r.Height); }
        public void DrawEllipse(Pen pen, RectangleF r) { DrawEllipse(pen, r.X, r.Y, r.Width, r.Height); }
        public void FillEllipse(Brush brush, float x, float y, float w, float h)
        { shape.Reset(); shape.AddEllipse(x, y, w, h); FillPath(brush, shape); }
        public void DrawEllipse(Pen pen, float x, float y, float w, float h)
        { shape.Reset(); shape.AddEllipse(x, y, w, h); DrawPath(pen, shape); }
        public void FillRectangle(Brush brush, RectangleF r) { FillRectangle(brush, r.X, r.Y, r.Width, r.Height); }
        public void FillRectangle(Brush brush, float x, float y, float w, float h)
        { shape.Reset(); shape.AddRectangle(new RectangleF(x, y, w, h)); FillPath(brush, shape); }
        public void DrawRectangle(Pen pen, float x, float y, float w, float h)
        { shape.Reset(); shape.AddRectangle(new RectangleF(x, y, w, h)); DrawPath(pen, shape); }
        public void DrawArc(Pen pen, RectangleF r, float start, float sweep) { DrawArc(pen, r.X, r.Y, r.Width, r.Height, start, sweep); }
        public void DrawArc(Pen pen, float x, float y, float w, float h, float start, float sweep)
        { shape.Reset(); shape.AddArc(x, y, w, h, start, sweep); DrawPath(pen, shape); }
        public void DrawLine(Pen pen, float x1, float y1, float x2, float y2)
        { shape.Reset(); shape.AddLine(x1, y1, x2, y2); DrawPath(pen, shape); }
        public void DrawLine(Pen pen, PointF a, PointF b) { DrawLine(pen, a.X, a.Y, b.X, b.Y); }
        public void DrawLines(Pen pen, PointF[] points) { Lines(points); DrawPath(pen, shape); }
        public void DrawBezier(Pen pen, float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4)
        { shape.Reset(); shape.AddBezier(x1, y1, x2, y2, x3, y3, x4, y4); DrawPath(pen, shape); }
        public void FillPolygon(Brush brush, PointF[] points) { Polygon(points); FillPath(brush, shape); }
        public void DrawPolygon(Pen pen, PointF[] points) { Polygon(points); DrawPath(pen, shape); }
        void Polygon(PointF[] points) { Lines(points); shape.CloseFigure(); }
        void Lines(PointF[] points) { shape.Reset(); shape.AddLines(points); }

        // GDI+ places the em box, inset by a sixth of an em, at (x, y); Core Text places the baseline.
        public void DrawString(string text, Font font, SolidBrush brush, float x, float y)
        {
            Write(text, font, brush, x + font.Size / 6, y + font.Size * .905, 0, 0, false);
        }

        // Centred in the box in both directions, which is the only way the shared code asks for it.
        public void DrawString(string text, Font font, SolidBrush brush, RectangleF area, StringFormat format)
        {
            Write(text, font, brush, area.X, area.Y, area.Width, area.Height, format.Trimming == StringTrimming.EllipsisCharacter);
        }

        // Operands: em size, colour, alpha, x, y, width, height, wrap, length, UTF-16 units. A width of 0 means "baseline at x, y".
        void Write(string text, Font font, SolidBrush brush, double x, double y, double w, double h, bool wrap)
        {
            Commands.Add(Op.Text, font.Size, brush.Color.ToArgb() & 0xffffff, brush.Color.A / 255.0, x, y, w, h, wrap ? 1 : 0, text.Length);
            Commands.Append(text);
        }

        public SizeF MeasureString(string text, Font font) { return MeasureString(text, font, 0, null); }
        public SizeF MeasureString(string text, Font font, int width, StringFormat format)
        {
            double* size = stackalloc double[2];
            if (Measure == null) { size[0] = text.Length * font.Size * .58; size[1] = font.Size * 1.2; }
            else fixed (char* c = text) Measure(c, text.Length, font.Size, width, size);
            // GDI+ adds a sixth of an em on either side.
            return new SizeF((float)size[0] + font.Size / 3, (float)size[1]);
        }

        public void DrawImage(Bitmap image, RectangleF target, RectangleF source, GraphicsUnit unit) { throw new NotSupportedException(); }
        public void DrawImage(Bitmap image, float x, float y, float w, float h) { throw new NotSupportedException(); }
    }

    internal abstract class Brush : IDisposable
    {
        public abstract void Fill(CommandList commands);
        public void Dispose() { }
    }

    internal sealed class SolidBrush : Brush
    {
        public Color Color { get; set; }
        public SolidBrush(Color color) { Color = color; }
        public override void Fill(CommandList c) { c.Add(Op.Fill, Color.ToArgb() & 0xffffff, Color.A / 255.0); }
    }

    internal static class Brushes
    {
        public static readonly SolidBrush White = new SolidBrush(Color.White);
    }

    internal sealed class Pen : IDisposable
    {
        public Color Color { get; set; }
        public float Width { get; set; }
        public LineCap StartCap { get; set; }
        public LineCap EndCap { get; set; }
        public LineJoin LineJoin { get; set; }
        public DashStyle DashStyle { get; set; }
        public Pen(Color color, float width) { Color = color; Width = width; }
        public void Dispose() { }
    }

    internal enum GraphicsUnit { Pixel }
    internal enum FontStyle { Regular, Bold }
    internal enum StringFormatFlags { NoWrap }
    internal enum StringAlignment { Near, Center }
    internal enum StringTrimming { None, EllipsisCharacter }

    internal sealed class Font : IDisposable
    {
        public float Size { get; }
        public Font(string family, float size, FontStyle style, GraphicsUnit unit) { Size = size; }
        public void Dispose() { }
    }

    internal sealed class StringFormat : IDisposable
    {
        public StringAlignment Alignment { get; set; }
        public StringAlignment LineAlignment { get; set; }
        public StringTrimming Trimming { get; set; }
        public StringFormat() { }
        public StringFormat(StringFormatFlags flags) { }
        public void Dispose() { }
    }

    // Pixels that belong to somebody else, and the commands drawn on top of them.
    public sealed class Bitmap : IDisposable
    {
        internal readonly Graphics Painter = new Graphics();
        public readonly int Width, Height;
        readonly int stride;
        readonly IntPtr pixels;
        public Bitmap(int width, int height, int stride, PixelFormat format, IntPtr pixels)
        {
            Width = width; Height = height;
            this.stride = stride; this.pixels = pixels;
            Native.Attach(pixels, Painter);
        }
        public Bitmap(int width, int height, PixelFormat format) { throw new NotSupportedException(); }
        public BitmapData LockBits(Rectangle area, ImageLockMode mode, PixelFormat format)
        {
            return new BitmapData { Scan0 = pixels + area.Y * stride + area.X * 4, Stride = stride };
        }
        public void UnlockBits(BitmapData data) { }
        public void Dispose() { }
    }
}

namespace System.Drawing.Imaging
{
    public enum PixelFormat { Format32bppPArgb, Format32bppArgb }
    public enum ImageLockMode { ReadOnly, WriteOnly }
    public sealed class BitmapData { public IntPtr Scan0; public int Stride; }
}

namespace System.Drawing.Drawing2D
{
    internal enum LineCap { Flat, Round }
    internal enum LineJoin { Miter, Round }
    internal enum DashStyle { Solid, Dash }
    internal enum CombineMode { Intersect }
    internal enum SmoothingMode { AntiAlias }
    internal enum InterpolationMode { HighQualityBilinear }
    internal enum PixelOffsetMode { HighQuality }
    internal sealed class GraphicsState { }

    internal sealed class LinearGradientBrush : Brush
    {
        readonly double x0, y0, x1, y1;
        readonly Color from, to;
        // The gradient line runs through the middle of the box and ends where its corners are.
        public LinearGradientBrush(RectangleF box, Color from, Color to, float degrees)
        {
            double a = degrees * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
            double half = (Math.Abs(box.Width * c) + Math.Abs(box.Height * s)) / 2, x = box.X + box.Width / 2, y = box.Y + box.Height / 2;
            x0 = x - c * half; y0 = y - s * half; x1 = x + c * half; y1 = y + s * half;
            this.from = from; this.to = to;
        }
        public override void Fill(CommandList c)
        {
            c.Add(Op.Gradient, x0, y0, x1, y1, from.ToArgb() & 0xffffff, from.A / 255.0, to.ToArgb() & 0xffffff, to.A / 255.0);
        }
    }

    // Always an ellipse fading from its middle to its edge.
    internal sealed class PathGradientBrush : Brush
    {
        readonly RectangleF box;
        public Color CenterColor { get; set; }
        public Color[] SurroundColors { get; set; }
        public PointF FocusScales { get; set; }
        public PathGradientBrush(GraphicsPath path) { box = path.Ellipse; }
        public override void Fill(CommandList c)
        {
            Color edge = SurroundColors[0];
            c.Add(Op.Glow, box.X + box.Width / 2, box.Y + box.Height / 2, box.Width / 2, FocusScales.X,
                CenterColor.ToArgb() & 0xffffff, CenterColor.A / 255.0, edge.ToArgb() & 0xffffff, edge.A / 255.0);
        }
    }

    internal sealed class Matrix : IDisposable
    {
        public double Cos = 1, Sin;
        public void Rotate(float degrees) { double a = degrees * Math.PI / 180; Cos = Math.Cos(a); Sin = Math.Sin(a); }
        public void Dispose() { }
    }

    internal sealed class GraphicsPath : IDisposable
    {
        public readonly CommandList Commands = new CommandList();
        public RectangleF Ellipse { get; private set; } // the last one added
        bool open;

        public void Reset() { Commands.Clear(); open = false; }
        public void StartFigure() { open = false; }
        public void CloseFigure() { Commands.Add(Op.Close); open = false; }

        // Like GDI+, joins a new segment to the figure in progress with a line.
        void To(float x, float y) { Commands.Add(open ? Op.Line : Op.Move, x, y); open = true; }

        public void AddLine(float x1, float y1, float x2, float y2) { To(x1, y1); To(x2, y2); }
        public void AddLines(PointF[] points) { foreach (PointF p in points) To(p.X, p.Y); }
        public void AddPolygon(PointF[] points) { StartFigure(); AddLines(points); CloseFigure(); }
        public void AddRectangle(RectangleF r)
        {
            StartFigure();
            To(r.Left, r.Top); To(r.Right, r.Top); To(r.Right, r.Bottom); To(r.Left, r.Bottom);
            CloseFigure();
        }
        public void AddBezier(float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4)
        {
            To(x1, y1);
            Commands.Add(Op.Bezier, x2, y2, x3, y3, x4, y4);
        }
        public void AddBezier(PointF a, PointF b, PointF c, PointF d) { AddBezier(a.X, a.Y, b.X, b.Y, c.X, c.Y, d.X, d.Y); }
        public void AddEllipse(RectangleF r) { AddEllipse(r.X, r.Y, r.Width, r.Height); }
        public void AddEllipse(float x, float y, float w, float h)
        {
            Ellipse = new RectangleF(x, y, w, h);
            StartFigure();
            To(x + w, y + h / 2);
            Commands.Add(Op.Ellipse, x + w / 2, y + h / 2, w / 2, h / 2, 0, Math.PI * 2);
            CloseFigure();
        }
        public void AddArc(RectangleF r, float start, float sweep) { AddArc(r.X, r.Y, r.Width, r.Height, start, sweep); }
        public void AddArc(float x, float y, float w, float h, float start, float sweep)
        {
            double rx = w / 2, ry = h / 2, from = Parametric(start, rx, ry), to = Parametric(start + sweep, rx, ry);
            if (Math.Abs(sweep) >= 360) to = from + Math.PI * 2;
            else if (sweep > 0) while (to < from) to += Math.PI * 2;
            else while (to > from) to -= Math.PI * 2;
            To((float)(x + rx + rx * Math.Cos(from)), (float)(y + ry + ry * Math.Sin(from)));
            Commands.Add(Op.Ellipse, x + rx, y + ry, rx, ry, from, to);
        }
        // GDI+ measures arc angles on the drawn ellipse; Core Graphics measures them on the unit circle.
        static double Parametric(double degrees, double rx, double ry)
        {
            double a = degrees * Math.PI / 180;
            return Math.Atan2(rx * Math.Sin(a), ry * Math.Cos(a));
        }

        // The core only rotates paths made of Bezier segments.
        public void Transform(Matrix m)
        {
            Span<double> d = Commands.Edit();
            for (int i = 0; i < d.Length;)
            {
                Op op = (Op)(int)d[i++];
                int points = op == Op.Bezier ? 3 : op == Op.Move || op == Op.Line ? 1 : op == Op.Close ? 0 : throw new NotSupportedException();
                for (; points > 0; points--, i += 2)
                {
                    double x = d[i], y = d[i + 1];
                    d[i] = x * m.Cos - y * m.Sin;
                    d[i + 1] = x * m.Sin + y * m.Cos;
                }
            }
        }
        public void Dispose() { }
    }
}

// Namespaces the shared files name at the top without needing anything from them here.
namespace System.Drawing.Text { }
namespace Microsoft.Win32 { }
