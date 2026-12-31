using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// The Windows calls that the shared overlays (pet, companions, powers, yarn ball, laser) make to put a picture on screen.
// Here a layered window is an entry in a list, which Overlay.swift shows as one layer each.
internal sealed class Dib
{
    public int Width, Height;
    public IntPtr Pixels;
    public Graphics Painter;
    public SparkGpu[] Sparks = Array.Empty<SparkGpu>();
    public int SparkCount;
}

internal sealed class LayeredWindow
{
    public IntPtr Handle;
    public string Name;
    public Point Origin;
    public Size Size;
    public byte Opacity;
    public bool Visible, Changed;
    public Dib Image;
}

static class Native
{
    public struct Header { public int size, width, height; public short planes, depth; public int format, length, x, y, used, important; }
    public struct Blend { public byte op, flags, opacity, alpha; }

    static readonly Dictionary<IntPtr, Dib> images = new Dictionary<IntPtr, Dib>();
    static readonly Dictionary<IntPtr, IntPtr> selected = new Dictionary<IntPtr, IntPtr>();
    public static readonly List<LayeredWindow> Windows = new List<LayeredWindow>(); // back to front
    static int handles;

    static IntPtr NewHandle() { return (IntPtr)(++handles); }

    public static IntPtr CreateCompatibleDC(IntPtr dc) { return NewHandle(); }
    public static unsafe IntPtr CreateDIBSection(IntPtr dc, ref Header info, uint usage, out IntPtr pixels, IntPtr file, int offset)
    {
        var image = new Dib { Width = info.width, Height = -info.height };
        image.Pixels = pixels = (IntPtr)NativeMemory.AllocZeroed((nuint)(image.Width * image.Height * 4));
        IntPtr handle = NewHandle();
        images[handle] = image;
        return handle;
    }
    public static IntPtr SelectObject(IntPtr dc, IntPtr obj)
    {
        IntPtr old;
        selected.TryGetValue(dc, out old);
        selected[dc] = obj;
        return old;
    }
    public static unsafe bool DeleteObject(IntPtr obj)
    {
        Dib image;
        if (!images.Remove(obj, out image)) return false;
        foreach (LayeredWindow w in Windows) if (w.Image == image) w.Image = null;
        NativeMemory.Free((void*)image.Pixels);
        return true;
    }
    public static bool DeleteDC(IntPtr dc) { return selected.Remove(dc); }

    static Dib At(IntPtr pixels)
    {
        foreach (Dib image in images.Values) if (image.Pixels == pixels) return image;
        return null;
    }
    public static void Attach(IntPtr pixels, Graphics painter)
    {
        Dib image = At(pixels);
        if (image != null) image.Painter = painter;
    }
    public static void Attach(IntPtr pixels, List<SparkGpu> sparks)
    {
        Dib image = At(pixels);
        if (image.Sparks.Length < sparks.Count) image.Sparks = GC.AllocateArray<SparkGpu>(sparks.Count * 2, true);
        sparks.CopyTo(image.Sparks);
        image.SparkCount = sparks.Count;
    }

    public static bool UpdateLayeredWindow(IntPtr window, IntPtr target, ref Point topLeft, ref Size size, IntPtr dc, ref Point source, uint key, ref Blend blend, uint flags)
    {
        LayeredWindow w = Find(window);
        w.Origin = topLeft; w.Size = size; w.Opacity = blend.opacity; w.Changed = true;
        w.Image = images[selected[dc]];
        if (w.Image.Painter != null) w.Image.Painter.Commands.Present();
        return true;
    }

    static LayeredWindow Find(IntPtr handle) { return Windows.Find(w => w.Handle == handle); }
    public static bool ShowWindow(IntPtr window, int cmd)
    {
        LayeredWindow w = Find(window);
        if (w != null) w.Visible = cmd != 0;
        return true;
    }
    // Only the order matters: -1 is "in front of everything", a handle is "right behind that one".
    public static bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags)
    {
        LayeredWindow w = Find(window), front = Find(after);
        if (w == null) return false;
        Windows.Remove(w);
        Windows.Insert(front == null ? Windows.Count : Windows.IndexOf(front), w);
        return true;
    }
    public static bool SetWindowDisplayAffinity(IntPtr window, uint affinity) { return false; } // the panels take care of it

    public static IntPtr Open(string name)
    {
        var w = new LayeredWindow { Handle = NewHandle(), Name = name };
        Windows.Add(w);
        return w.Handle;
    }
    public static void Close(IntPtr window) { Windows.Remove(Find(window)); }
}

static class DesktopSense
{
    public static Rectangle TextCursor; // kept up to date by Senses.swift where Accessibility allows it
    public static Rectangle ReadTextCursor() { return TextCursor; }
    public static bool HandleLayeredWndProc(ref Message m, IntPtr window, bool clickThrough, Action onSurfaceReset) { return true; }
    public static void HardenLayeredHwnd(IntPtr window) { }
    public static bool IsWindowTopMost(IntPtr window) { return true; }
    public static bool IsCaptured(IntPtr window) { return false; }
    public static void FlushGdi() { }
}

// The sparks of a frame are handed to Sparks.swift, which draws them with the same shader.
internal sealed class D3D11SparkRenderer
{
    public static readonly D3D11SparkRenderer Shared = new D3D11SparkRenderer();
    public static bool Prepare() { return true; }
    public bool RenderToDib(List<SparkGpu> sparks, float viewX, float viewY, IntPtr pixels, int w, int h, Func<Graphics> fallback)
    {
        Native.Attach(pixels, sparks);
        return true;
    }
}

namespace System.Windows.Forms
{
    internal struct Message { public IntPtr HWnd, WParam, LParam, Result; public int Msg; }

    internal sealed class CreateParams { public string Caption; public int Style, ExStyle; }

    internal class NativeWindow
    {
        static readonly Dictionary<string, NativeWindow> all = new Dictionary<string, NativeWindow>();
        string name;
        public IntPtr Handle { get; private set; }
        public void CreateHandle(CreateParams p) { Handle = Native.Open(name = p.Caption); all[name] = this; }
        public void DestroyHandle() { Native.Close(Handle); Handle = IntPtr.Zero; all.Remove(name); }
        public static NativeWindow Named(string name) { NativeWindow w; return all.TryGetValue(name, out w) ? w : null; }
        protected virtual void WndProc(ref Message m) { }
        public void Send(int message)
        {
            var m = new Message { HWnd = Handle, Msg = message };
            WndProc(ref m);
        }
    }

    // The display the pointer is on, less the menu bar and the Dock.
    internal sealed class Screen
    {
        public Rectangle Bounds, WorkingArea;
        public static Screen[] AllScreens = { new Screen { Bounds = new Rectangle(0, 0, 1440, 900), WorkingArea = new Rectangle(0, 25, 1440, 800) } };
        public static Screen PrimaryScreen { get { return AllScreens[0]; } }
        public static Screen FromPoint(Point p)
        {
            foreach (Screen s in AllScreens) if (s.Bounds.Contains(p)) return s;
            Screen nearest = null;
            long best = long.MaxValue;
            foreach (Screen s in AllScreens)
            {
                long x = Math.Max(Math.Max(s.Bounds.Left - p.X, p.X - s.Bounds.Right), 0), y = Math.Max(Math.Max(s.Bounds.Top - p.Y, p.Y - s.Bounds.Bottom), 0);
                if (x * x + y * y < best) { best = x * x + y * y; nearest = s; }
            }
            return nearest;
        }
    }

    internal sealed class Cursor
    {
        public IntPtr Handle;
        public Cursor(int id) { Handle = (IntPtr)id; }
    }

    internal static class Cursors
    {
        public static readonly Cursor IBeam = new Cursor(1), SizeNS = new Cursor(2), SizeWE = new Cursor(3), SizeNWSE = new Cursor(4), SizeNESW = new Cursor(5), Cross = new Cursor(6);
    }
}
