using System;
using System.Drawing;
using System.Runtime.InteropServices;

// Windows functions called from three or more files. One used in a single place stays declared next to its caller.
static class Native
{
    // BITMAPINFOHEADER
    [StructLayout(LayoutKind.Sequential)]
    public struct Header { public int size, width, height; public short planes, depth; public int format, length, x, y, used, important; }

    // BLENDFUNCTION
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Blend { public byte op, flags, opacity, alpha; }

    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref Header info, uint usage, out IntPtr pixels, IntPtr file, int offset);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindow(IntPtr window, IntPtr target, ref Point topLeft, ref Size size, IntPtr dc, ref Point source, uint key, ref Blend blend, uint flags);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int cmd);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(Point pt, uint flags);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
}
