using System;
using System.Runtime.InteropServices;

// The part of GDI+ the shared core draws with, recorded as commands that worker.js and mac/App.swift replay.
// Opcodes and their operand order must match `replay` in both.
namespace System.Drawing
{
    using System.Drawing.Drawing2D;
    using System.Drawing.Imaging;

    internal enum Op
    {
        Save, Restore, Transform, Reset, Begin, Move, Line, Bezier, Ellipse, Close, Fill, Stroke, Clip, Text
    }

    internal sealed class CommandList
    {
        double[] data = GC.AllocateArray<double>(1024, true);
        public int Count { get; private set; }
        public nint Address { get { return Marshal.UnsafeAddrOfPinnedArrayElement(data, 0); } }
        public ReadOnlySpan<double> Items { get { return data.AsSpan(0, Count); } }
        public void Clear() { Count = 0; }

        public void Add(Op op, params ReadOnlySpan<double> operands)
        {
            Reserve(operands.Length + 1);
            data[Count++] = (int)op;
            operands.CopyTo(data.AsSpan(Count));
            Count += operands.Length;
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
            if (Count + extra <= data.Length) return;
            double[] grown = GC.AllocateArray<double>(Math.Max(data.Length * 2, Count + extra), true);
            Items.CopyTo(grown);
            data = grown;
        }
    }

    internal enum FlushIntention { Flush, Sync }

    internal sealed class Graphics
    {
        public readonly CommandList Commands = new CommandList();
        readonly GraphicsPath shape = new GraphicsPath();

        public void Flush(FlushIntention intention) { } // commands are replayed after the pixels; nothing to wait for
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
        public void SetClip(GraphicsPath path, CombineMode mode) { Outline(path); Commands.Add(Op.Clip); }

        public void FillPath(SolidBrush brush, GraphicsPath path)
        {
            Outline(path);
            Commands.Add(Op.Fill, brush.Color.ToArgb() & 0xffffff, brush.Color.A / 255.0);
        }
        public void DrawPath(Pen pen, GraphicsPath path)
        {
            Outline(path);
            Commands.Add(Op.Stroke, pen.Color.ToArgb() & 0xffffff, pen.Color.A / 255.0, pen.Width,
                pen.StartCap == LineCap.Round ? 1 : 0, pen.LineJoin == LineJoin.Round ? 1 : 0);
        }
        void Outline(GraphicsPath path) { Commands.Add(Op.Begin); Commands.Append(path.Commands); }

        public void FillEllipse(SolidBrush brush, float x, float y, float w, float h)
        { shape.Reset(); shape.AddEllipse(x, y, w, h); FillPath(brush, shape); }
        public void DrawEllipse(Pen pen, float x, float y, float w, float h)
        { shape.Reset(); shape.AddEllipse(x, y, w, h); DrawPath(pen, shape); }
        public void DrawArc(Pen pen, float x, float y, float w, float h, float start, float sweep)
        { shape.Reset(); shape.AddArc(x, y, w, h, start, sweep); DrawPath(pen, shape); }
        public void DrawLine(Pen pen, float x1, float y1, float x2, float y2)
        { shape.Reset(); shape.AddLine(x1, y1, x2, y2); DrawPath(pen, shape); }
        public void DrawLine(Pen pen, PointF a, PointF b) { DrawLine(pen, a.X, a.Y, b.X, b.Y); }
        public void DrawBezier(Pen pen, float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4)
        { shape.Reset(); shape.AddBezier(x1, y1, x2, y2, x3, y3, x4, y4); DrawPath(pen, shape); }
        public void FillPolygon(SolidBrush brush, PointF[] points) { Polygon(points); FillPath(brush, shape); }
        public void DrawPolygon(Pen pen, PointF[] points) { Polygon(points); DrawPath(pen, shape); }
        void Polygon(PointF[] points)
        {
            shape.Reset();
            for (int i = 1; i < points.Length; i++) shape.AddLine(points[i - 1].X, points[i - 1].Y, points[i].X, points[i].Y);
            shape.CloseFigure();
        }

        // GDI+ places the em box, inset by a sixth of an em, at (x, y); canvas places the baseline.
        public void DrawString(string text, Font font, SolidBrush brush, float x, float y)
        {
            foreach (char c in text)
                Commands.Add(Op.Text, c, font.Size, x + font.Size / 6, y + font.Size * .905, brush.Color.ToArgb() & 0xffffff, brush.Color.A / 255.0);
        }

        // Speech bubbles and Cat.Draw are reached only from the desktop app.
        public void DrawString(string text, Font font, SolidBrush brush, RectangleF area, StringFormat format) { throw new NotSupportedException(); }
        public SizeF MeasureString(string text, Font font) { throw new NotSupportedException(); }
        public SizeF MeasureString(string text, Font font, int width, StringFormat format) { throw new NotSupportedException(); }
        public void DrawImage(Bitmap image, RectangleF target, RectangleF source, GraphicsUnit unit) { throw new NotSupportedException(); }
    }

    internal sealed class SolidBrush : IDisposable
    {
        public Color Color { get; set; }
        public SolidBrush(Color color) { Color = color; }
        public void Dispose() { }
    }

    internal static class Brushes
    {
        public static readonly SolidBrush White = new SolidBrush(Color.White);
    }

    internal sealed class Pen : IDisposable
    {
        public Color Color { get; set; }
        public float Width { get; }
        public LineCap StartCap { get; set; }
        public LineCap EndCap { get; set; }
        public LineJoin LineJoin { get; set; }
        public Pen(Color color, float width) { Color = color; Width = width; }
        public void Dispose() { }
    }

    internal enum GraphicsUnit { Pixel }
    internal enum FontStyle { Bold }
    internal enum StringFormatFlags { NoWrap }
    internal enum StringAlignment { Center }
    internal enum StringTrimming { EllipsisCharacter }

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

    internal sealed class Bitmap : IDisposable
    {
        public Bitmap(int width, int height, PixelFormat format) { throw new NotSupportedException(); }
        public BitmapData LockBits(Rectangle area, ImageLockMode mode, PixelFormat format) { throw new NotSupportedException(); }
        public void UnlockBits(BitmapData data) { throw new NotSupportedException(); }
        public void Dispose() { }
    }
}

namespace System.Drawing.Imaging
{
    internal enum PixelFormat { Format32bppPArgb }
    internal enum ImageLockMode { WriteOnly }
    internal sealed class BitmapData { public IntPtr Scan0; public int Stride; }
}

namespace System.Drawing.Drawing2D
{
    internal enum LineCap { Flat, Round }
    internal enum LineJoin { Miter, Round }
    internal enum CombineMode { Intersect }
    internal sealed class GraphicsState { }

    internal sealed class Matrix : IDisposable
    {
        public double Cos = 1, Sin;
        public void Rotate(float degrees) { double a = degrees * Math.PI / 180; Cos = Math.Cos(a); Sin = Math.Sin(a); }
        public void Dispose() { }
    }

    internal sealed class GraphicsPath : IDisposable
    {
        public readonly CommandList Commands = new CommandList();
        bool open;

        public void Reset() { Commands.Clear(); open = false; }
        public void StartFigure() { open = false; }
        public void CloseFigure() { Commands.Add(Op.Close); open = false; }

        // Like GDI+, joins a new segment to the figure in progress with a line.
        void To(float x, float y) { Commands.Add(open ? Op.Line : Op.Move, x, y); open = true; }

        public void AddLine(float x1, float y1, float x2, float y2) { To(x1, y1); To(x2, y2); }
        public void AddBezier(float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4)
        {
            To(x1, y1);
            Commands.Add(Op.Bezier, x2, y2, x3, y3, x4, y4);
        }
        public void AddEllipse(float x, float y, float w, float h)
        {
            StartFigure();
            To(x + w, y + h / 2);
            Commands.Add(Op.Ellipse, x + w / 2, y + h / 2, w / 2, h / 2, 0, Math.PI * 2);
            CloseFigure();
        }
        public void AddArc(float x, float y, float w, float h, float start, float sweep)
        {
            double rx = w / 2, ry = h / 2, from = Parametric(start, rx, ry), to = Parametric(start + sweep, rx, ry);
            if (to < from) to += Math.PI * 2;
            To((float)(x + rx + rx * Math.Cos(from)), (float)(y + ry + ry * Math.Sin(from)));
            Commands.Add(Op.Ellipse, x + rx, y + ry, rx, ry, from, to);
        }
        // GDI+ measures arc angles on the drawn ellipse; canvas measures them on the unit circle.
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
