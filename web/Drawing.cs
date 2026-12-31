using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// The part of GDI+ the shared core draws with, recorded as commands that worker.js and mac/App.swift replay.
// Opcodes and their operand order must match `replay` in both.
namespace System.Drawing
{
    using System.Drawing.Drawing2D;
    using System.Drawing.Imaging;

    internal enum Op
    {
        Save, Restore, Transform, Reset, Begin, Move, Line, Bezier, Ellipse, Close, Fill, Stroke, Clip, Text,
        // Label: size, centre x and y, width to wrap at (0: one line), rgb, alpha, length, then the UTF-16 codes.
        // Linear: two points; Radial: centre and radius; both then rgb and alpha at the start and at the end.
        // Dash: length of the dash and of the gap, for the next stroke.
        Label, Linear, Radial, Dash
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

        public void AddText(string text)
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
            if (Count + extra <= data.Length) return;
            double[] grown = GC.AllocateArray<double>(Math.Max(data.Length * 2, Count + extra), true);
            Items.CopyTo(grown);
            data = grown;
        }
    }

    internal enum FlushIntention { Flush, Sync }

    internal sealed class Graphics : IDisposable
    {
        public readonly CommandList Commands = new CommandList();
        readonly GraphicsPath shape = new GraphicsPath();

        // Commands are replayed over the pixels. The pet's keyboard is the exception: Cat.DrawDirect flushes it out
        // before it blends the pet into the same picture, so commands up to that flush belong underneath.
        public int Under { get; private set; }
        public void Flush(FlushIntention intention) { if (Under == 0) Under = Commands.Count; }
        public void Start() { Commands.Clear(); Under = 0; }

        public static Graphics FromImage(Bitmap image) { return image.Graphics; }
        public SmoothingMode SmoothingMode { get; set; }
        public InterpolationMode InterpolationMode { get; set; }
        public PixelOffsetMode PixelOffsetMode { get; set; }
        public void Dispose() { }
        public void ResetClip() { } // only ever follows Clear or Restore
        public void Clear(Color color) { Start(); }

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

        public void SetClip(GraphicsPath path) { SetClip(path, CombineMode.Intersect); }

        public void FillPath(Brush brush, GraphicsPath path)
        {
            Outline(path);
            brush.Fill(Commands);
        }
        public void DrawPath(Pen pen, GraphicsPath path)
        {
            Outline(path);
            if (pen.DashStyle == DashStyle.Dash) Commands.Add(Op.Dash, pen.Width * 3, pen.Width);
            Commands.Add(Op.Stroke, pen.Color.ToArgb() & 0xffffff, pen.Color.A / 255.0, pen.Width,
                pen.StartCap == LineCap.Round ? 1 : 0, pen.LineJoin == LineJoin.Round ? 1 : 0);
        }
        void Outline(GraphicsPath path) { Commands.Add(Op.Begin); Commands.Append(path.Commands); }

        public void FillEllipse(Brush brush, float x, float y, float w, float h)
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
        public void FillPolygon(Brush brush, PointF[] points) { Polygon(points); FillPath(brush, shape); }
        public void FillEllipse(Brush brush, RectangleF r) { FillEllipse(brush, r.X, r.Y, r.Width, r.Height); }
        public void DrawEllipse(Pen pen, RectangleF r) { DrawEllipse(pen, r.X, r.Y, r.Width, r.Height); }
        public void FillRectangle(Brush brush, float x, float y, float w, float h) { Box(x, y, w, h); FillPath(brush, shape); }
        public void FillRectangle(Brush brush, RectangleF r) { FillRectangle(brush, r.X, r.Y, r.Width, r.Height); }
        public void DrawRectangle(Pen pen, float x, float y, float w, float h) { Box(x, y, w, h); DrawPath(pen, shape); }
        void Box(float x, float y, float w, float h) { shape.Reset(); shape.AddRectangle(new RectangleF(x, y, w, h)); }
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

        // Centred in the area, on as many lines as it takes unless the format says otherwise.
        public void DrawString(string text, Font font, SolidBrush brush, RectangleF area, StringFormat format)
        {
            bool wrap = (format.FormatFlags & StringFormatFlags.NoWrap) == 0;
            Commands.Add(Op.Label, font.Size, area.X + area.Width / 2, area.Y + area.Height / 2, wrap ? area.Width : 0,
                brush.Color.ToArgb() & 0xffffff, brush.Color.A / 255.0, text.Length);
            Commands.AddText(text);
        }

        public void DrawImage(Bitmap image, Rectangle place)
        {
            Save();
            TranslateTransform(place.X, place.Y);
            ScaleTransform(place.Width / (float)image.Width, place.Height / (float)image.Height);
            Commands.Append(image.Graphics.Commands);
            Restore(null);
        }
        public void DrawImage(Bitmap image, Rectangle place, int x, int y, int width, int height, GraphicsUnit unit, ImageAttributes changes) { DrawImage(image, place); }

        // Set by the host, which knows the font: text and size in pixels to width in pixels.
        public static Func<string, float, float> TextWidth = (text, size) => text.Length * size * .62f;

        public SizeF MeasureString(string text, Font font)
        {
            // GDI+ adds a sixth of an em on either side.
            return new SizeF(TextWidth(text, font.Size) + font.Size / 3, font.Size * 1.33f);
        }
        public SizeF MeasureString(string text, Font font, int width, StringFormat format)
        {
            SizeF line = MeasureString(text, font);
            return line.Width <= width ? line : new SizeF(width, line.Height * (float)Math.Ceiling(line.Width / width));
        }

        // Pictures are drawn only by Cat.Draw and by cursors loaded from a file, which these hosts never do.
        public void DrawImage(Bitmap image, RectangleF target, RectangleF source, GraphicsUnit unit) { throw new NotSupportedException(); }
        public void DrawImage(Image image, float x, float y, float w, float h) { throw new NotSupportedException(); }
        public IntPtr GetHdc() { throw new NotSupportedException(); }
        public void ReleaseHdc(IntPtr dc) { throw new NotSupportedException(); }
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
        public override void Fill(CommandList commands) { commands.Add(Op.Fill, Color.ToArgb() & 0xffffff, Color.A / 255.0); }
    }

    internal static class Brushes
    {
        public static readonly SolidBrush White = new SolidBrush(Color.White);
    }

    internal sealed class Pen : IDisposable
    {
        public Color Color { get; set; }
        public float Width { get; set; }
        public DashStyle DashStyle { get; set; }
        public LineCap StartCap { get; set; }
        public LineCap EndCap { get; set; }
        public LineJoin LineJoin { get; set; }
        public Pen(Color color, float width) { Color = color; Width = width; }
        public void Dispose() { }
    }

    internal enum GraphicsUnit { Pixel }
    internal enum FontStyle { Bold }
    [Flags] internal enum StringFormatFlags { None, NoWrap }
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
        public StringFormat(StringFormatFlags flags) { FormatFlags = flags; }
        public StringFormatFlags FormatFlags { get; set; }
        public void Dispose() { }
    }

    internal abstract class Image : IDisposable
    {
        public int Width { get; protected set; }
        public int Height { get; protected set; }
        public static Image FromStream(IO.Stream stream) { throw new NotSupportedException(); }
        public void Dispose() { }
    }

    internal sealed class Icon : IDisposable
    {
        public Icon(string path, Size size) { throw new NotSupportedException(); }
        public Bitmap ToBitmap() { throw new NotSupportedException(); }
        public void Dispose() { }
    }

    // A picture kept as drawing commands; the pixels, if any, belong to the caller. Where a cursor asks for a pixel
    // the answer is an opaque one, which leaves its hotspot where the drawing says.
    internal sealed class Bitmap : Image
    {
        public readonly Graphics Graphics = new Graphics();
        public Bitmap(int width, int height, PixelFormat format) { Width = width; Height = height; }
        // What is to be drawn over the pixels at each address.
        public static readonly Dictionary<IntPtr, Graphics> Over = new Dictionary<IntPtr, Graphics>();
        public Bitmap(int width, int height, int stride, PixelFormat format, IntPtr pixels) : this(width, height, format) { Over[pixels] = Graphics; }
        public Color GetPixel(int x, int y) { return Color.White; }
        public PixelFormat PixelFormat { get { return PixelFormat.Format32bppPArgb; } }
        // The drawing has no pixels yet, so there are none to read and what is written is lost.
        public unsafe BitmapData LockBits(Rectangle area, ImageLockMode mode, PixelFormat format)
        { return new BitmapData { Scan0 = (IntPtr)NativeMemory.AllocZeroed((nuint)(area.Width * area.Height), 4), Stride = area.Width * 4 }; }
        public unsafe void UnlockBits(BitmapData data) { NativeMemory.Free((void*)data.Scan0); }
    }
}

namespace System.Drawing.Imaging
{
    internal enum PixelFormat { Format32bppPArgb, Format32bppArgb, Format32bppRgb }
    internal enum ImageLockMode { WriteOnly, ReadOnly, ReadWrite }
    internal sealed class ColorMatrix { public float Matrix33 { get; set; } }
    internal sealed class ImageAttributes : IDisposable { public void SetColorMatrix(ColorMatrix matrix) { } public void Dispose() { } }
    internal sealed class BitmapData { public IntPtr Scan0; public int Stride; }
}

namespace System.Drawing.Drawing2D
{
    internal enum LineCap { Flat, Round }
    internal enum LineJoin { Miter, Round }
    internal enum DashStyle { Solid, Dash }
    internal enum CombineMode { Intersect }
    internal enum SmoothingMode { None, AntiAlias }
    internal enum InterpolationMode { Default, HighQualityBicubic, HighQualityBilinear }
    internal enum PixelOffsetMode { Default, HighQuality }
    internal sealed class GraphicsState { }

    internal sealed class LinearGradientBrush : Brush
    {
        readonly RectangleF area;
        readonly Color from, to;
        readonly double angle;
        public LinearGradientBrush(RectangleF area, Color from, Color to, float angle)
        { this.area = area; this.from = from; this.to = to; this.angle = angle * Math.PI / 180; }

        // The colours run between the corners that lie furthest apart in the given direction.
        public override void Fill(CommandList commands)
        {
            double c = Math.Cos(angle), s = Math.Sin(angle), x = area.X + area.Width / 2, y = area.Y + area.Height / 2;
            double half = (Math.Abs(area.Width * c) + Math.Abs(area.Height * s)) / 2;
            commands.Add(Op.Linear, x - c * half, y - s * half, x + c * half, y + s * half,
                from.ToArgb() & 0xffffff, from.A / 255.0, to.ToArgb() & 0xffffff, to.A / 255.0);
        }
    }

    internal sealed class PathGradientBrush : Brush
    {
        readonly RectangleF bounds;
        public Color CenterColor { get; set; }
        public Color[] SurroundColors { get; set; }
        public PointF FocusScales { get; set; }
        public PathGradientBrush(GraphicsPath path) { bounds = path.GetBounds(); }
        public override void Fill(CommandList commands)
        {
            Color edge = SurroundColors[0];
            commands.Add(Op.Radial, bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2, Math.Max(bounds.Width, bounds.Height) / 2,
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
        public void AddEllipse(RectangleF r) { AddEllipse(r.X, r.Y, r.Width, r.Height); }
        public void AddRectangle(RectangleF r)
        {
            StartFigure();
            AddLine(r.Left, r.Top, r.Right, r.Top);
            AddLine(r.Right, r.Bottom, r.Left, r.Bottom);
            CloseFigure();
        }

        public RectangleF GetBounds()
        {
            double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
            Action<double, double> reach = (x, y) => { left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y); };
            Span<double> d = Commands.Edit();
            for (int i = 0; i < d.Length;)
            {
                Op op = (Op)(int)d[i++];
                if (op == Op.Ellipse) { reach(d[i] - d[i + 2], d[i + 1] - d[i + 3]); reach(d[i] + d[i + 2], d[i + 1] + d[i + 3]); i += 6; }
                else for (int points = op == Op.Bezier ? 3 : op == Op.Close ? 0 : 1; points > 0; points--, i += 2) reach(d[i], d[i + 1]);
            }
            return RectangleF.FromLTRB((float)left, (float)top, (float)right, (float)bottom);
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
