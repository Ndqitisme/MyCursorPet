using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

// The names Windows gives the shared code, for the web page. A layered window becomes a Layer, which worker.js shows as
// a canvas of its own. The page is the only screen, measured in device pixels from the corner of the viewport.

// What UpdateLayeredWindow last put on the screen.
internal sealed class Layer
{
    public Rectangle Place;
    public Graphics Drawing;   // what to draw over the pixels
    public nint Pixels;        // premultiplied BGRA, Place.Width in a row
    public bool Shown, Changed;
}

internal static class Native
{
    public struct Header { public int size, width, height; public short planes, depth; public int format, length, x, y, used, important; }
    public struct Blend { public byte op, flags, opacity, alpha; }

    static readonly Dictionary<IntPtr, int[]> pictures = new Dictionary<IntPtr, int[]>(); // by address
    static readonly Dictionary<IntPtr, IntPtr> selected = new Dictionary<IntPtr, IntPtr>(); // picture in each context
    static readonly Dictionary<IntPtr, Layer> layers = new Dictionary<IntPtr, Layer>(); // by window
    static int handles;

    public static IntPtr NextHandle() { return new IntPtr(++handles); }

    public static Layer LayerOf(IntPtr window)
    {
        Layer layer;
        if (!layers.TryGetValue(window, out layer)) layers[window] = layer = new Layer();
        return layer;
    }

    public static void Forget(IntPtr window) { layers.Remove(window); }

    public static IntPtr CreateCompatibleDC(IntPtr dc) { return NextHandle(); }
    public static IntPtr CreateDIBSection(IntPtr dc, ref Header info, uint usage, out IntPtr pixels, IntPtr file, int offset)
    {
        int[] picture = GC.AllocateArray<int>(info.width * Math.Abs(info.height), true);
        pixels = Marshal.UnsafeAddrOfPinnedArrayElement(picture, 0);
        pictures[pixels] = picture;
        return pixels;
    }
    public static IntPtr SelectObject(IntPtr dc, IntPtr picture) { selected[dc] = picture; return IntPtr.Zero; }
    public static bool DeleteObject(IntPtr picture) { Bitmap.Over.Remove(picture); return pictures.Remove(picture); }
    public static bool DeleteDC(IntPtr dc) { return selected.Remove(dc); }

    public static bool UpdateLayeredWindow(IntPtr window, IntPtr target, ref Point topLeft, ref Size size, IntPtr dc, ref Point source, uint key, ref Blend blend, uint flags)
    {
        Layer layer = LayerOf(window);
        layer.Place = new Rectangle(topLeft, size);
        layer.Pixels = selected[dc];
        layer.Drawing = Bitmap.Over[layer.Pixels];
        layer.Changed = true;
        return true;
    }

    public static bool ShowWindow(IntPtr window, int cmd) { LayerOf(window).Shown = cmd != 0; return true; }
    // The page keeps the layers in the order in which WebPet lists them.
    public static bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags) { return true; }
    public static bool SetWindowDisplayAffinity(IntPtr window, uint affinity) { return false; }
    public static IntPtr MonitorFromPoint(Point pt, uint flags) { return IntPtr.Zero; }
    public static int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y) { x = y = 96; return 0; }
}

internal static class DesktopSense
{
    public static Rectangle TextCursor; // CSS pixels, as is everything SpaceGuard is told
    public static Rectangle ReadTextCursor() { return TextCursor; }
    public static void FlushGdi() { }
    public static void HardenLayeredHwnd(IntPtr window) { }
    public static bool HandleLayeredWndProc(ref System.Windows.Forms.Message m, IntPtr window, bool clickThrough, Action reset) { return false; }
    public static bool IsWindowTopMost(IntPtr window) { return true; }
    public static bool IsCaptured(IntPtr window) { return false; }
}

// The parts of the desktop host that the renderers pass around.
internal static class DesktopCat
{
    public class Input
    {
        public Point pointer, tapPoint;
        public PointF aside;
        public int press, scroll, volume, toy, disabledReactions;
        public bool grab, busy, reset, toyReaction, typed, bongoOnType, wearGlasses, sweatDrop, safeClickClearance;
        public bool hasTapPoint, leftHeld, pointerText, pointerPrecise;
        public string demo, customBubble, keyText;
        public int key;
        public bool keyHeld;
        public double time, dt, musicPeak, socialTurn, socialTilt, socialSmile, socialEar;
        public PetLookOptions look;
    }

    public class Pose
    {
        public Point origin;
        public string state;
        public int hit;
        public bool voice;
        public PointF? ball;
    }
}

// CursorToys.cs draws the pointer the page uses; what it installs into Windows is never called here.
internal enum CursorRole { AppStarting, Wait, Hand, IBeam, SizeAll }

internal sealed class CustomCursorSlot
{
    public string Path { get; set; }
    public bool HasFile { get { return false; } }
    public bool HasCustomHotspot { get { return false; } }
    public int HotXPermille { get { return -1; } }
    public int HotYPermille { get { return -1; } }
    public void ResolveHotspot(int size, int autoX, int autoY, out int x, out int y) { x = autoX; y = autoY; }
}

internal sealed class CustomCursorSuite
{
    public CustomCursorSlot Normal { get { return new CustomCursorSlot(); } }
    public CustomCursorSlot Get(CursorRole role) { return Normal; }
    public bool HasAnyExplicitFile() { return false; }
    public bool HasAnyCustomHotspot() { return false; }
    public bool HasAnyNonNormalOverride() { return false; }
    public CustomCursorSuite Clone() { return this; }
}

internal static class AniCursorEncoder
{
    public static bool IsAniFileBytes(byte[] raw) { return false; }
    public static byte[] PatchAniHotspot(byte[] raw, int x, int y) { throw new NotSupportedException(); }
    public static byte[] ConvertGifToAni(string path, int size, int x, int y, out int hotX, out int hotY) { throw new NotSupportedException(); }
    public static bool ReadNativeHotspot(IntPtr cursor, out int x, out int y, out int w, out int h) { throw new NotSupportedException(); }
    public static byte[] EncodeAni(Bitmap[] frames, int hotX, int hotY, int rate, string name) { throw new NotSupportedException(); }
}

internal static class CursorRoleRenderer
{
    public static void GetAccentPair(int coat, int theme, out Color main, out Color light, int tint = -1) { throw new NotSupportedException(); }
    public static Color SampleDominantAccent(Bitmap image, Color fallback) { throw new NotSupportedException(); }
    public static Bitmap[] RenderAnimatedAppStarting(Bitmap image, int hotX, int hotY, int size, Color main, Color light, out int x, out int y) { throw new NotSupportedException(); }
    public static Bitmap[] RenderAnimatedWait(int size, Color main, Color light, out int x, out int y) { throw new NotSupportedException(); }
    public static Bitmap RenderHand(int size, Color main, Color light, out int x, out int y) { throw new NotSupportedException(); }
    public static Bitmap RenderIBeam(int size, Color main, Color light, out int x, out int y) { throw new NotSupportedException(); }
    public static Bitmap RenderSizeAll(int size, Color main, Color light, out int x, out int y) { throw new NotSupportedException(); }
    public static Bitmap RenderCross(int size, Color main, Color light, out int x, out int y) { throw new NotSupportedException(); }
    public static Bitmap RenderUpArrow(int size, Color main, Color light, out int x, out int y) { throw new NotSupportedException(); }
    public static Bitmap RenderResizeArrow(int size, float angle, Color main, Color light, out int x, out int y) { throw new NotSupportedException(); }
    public static Bitmap RenderNo(Bitmap image, int size, out int x, out int y) { throw new NotSupportedException(); }
    public static Bitmap RenderHelp(Bitmap image, int hotX, int hotY, int size, Color main, Color light, out int x, out int y) { throw new NotSupportedException(); }
}

namespace System.Windows.Forms
{
    internal struct Message { public IntPtr HWnd, WParam, LParam, Result; public int Msg; }
    internal sealed class CreateParams { public string Caption { get; set; } public int Style { get; set; } public int ExStyle { get; set; } }

    internal class NativeWindow
    {
        static readonly System.Collections.Generic.Dictionary<string, NativeWindow> open = new System.Collections.Generic.Dictionary<string, NativeWindow>();
        public static NativeWindow Find(string caption) { NativeWindow window; return open.TryGetValue(caption, out window) && window.Handle != IntPtr.Zero ? window : null; }

        public IntPtr Handle { get; private set; }
        public void CreateHandle(CreateParams options) { Handle = Native.NextHandle(); open[options.Caption] = this; }
        public void DestroyHandle()
        {
            const int destroyed = 0x0082;
            Post(destroyed);
            Native.Forget(Handle);
            Handle = IntPtr.Zero;
        }
        public void Post(int message) { var m = new Message { HWnd = Handle, Msg = message }; WndProc(ref m); }
        protected virtual void WndProc(ref Message m) { }
    }

    internal sealed class Screen
    {
        public static readonly Screen PrimaryScreen = new Screen();
        public static Screen FromPoint(Point point) { return PrimaryScreen; }
        public Rectangle WorkingArea { get; set; }
        public Rectangle Bounds { get { return WorkingArea; } }
    }

    internal sealed class Cursor
    {
        public static Point Position { get { return Point.Empty; } }
        public IntPtr Handle { get; } = Native.NextHandle();
    }
    internal static class Cursors
    {
        public static readonly Cursor IBeam = new Cursor(), SizeNS = new Cursor(), SizeWE = new Cursor(), SizeNWSE = new Cursor(),
            SizeNESW = new Cursor(), Cross = new Cursor();
    }
}

namespace Microsoft.Win32
{
    internal static class SystemEvents { public static event EventHandler SessionEnded { add { } remove { } } }
}
