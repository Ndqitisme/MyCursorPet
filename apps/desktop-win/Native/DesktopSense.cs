using System.Runtime.InteropServices;
using MyCursorPet.Core;

namespace MyCursorPet.Native;

/// <summary>
/// What the desktop is doing, read by polling only: no hook, no key content, no window text.
/// Owned by the overlay thread; call Poll once per frame.
/// </summary>
internal sealed unsafe class DesktopSense
{
    private const double SlowPollMs = 200.0;
    private const double BusyAfterMs = 220.0;
    private const double VolumeRepeatMs = 900.0;
    private const double MouseQuietMs = 150.0;
    private const double TypingHoldMs = 1500.0;

    private readonly IntPtr _waitCursor = Win32Interop.LoadCursorW(IntPtr.Zero, (IntPtr)32514);
    private readonly IntPtr _startingCursor = Win32Interop.LoadCursorW(IntPtr.Zero, (IntPtr)32650);
    private double _slowMs = SlowPollMs;
    private double _busyMs;
    private double _volumeWaitMs;
    private double _mouseQuietMs;
    private double _keyAgoMs = 1e9;
    private double _typedAgoMs = 1e9;
    private uint _lastInputTick;

    /// <summary>A window without a title bar covers the whole monitor the pointer is on.</summary>
    public bool Fullscreen { get; private set; }

    /// <summary>A classic menu is open in the foreground window.</summary>
    public bool MenuOpen { get; private set; }

    /// <summary>The pointer has shown the hourglass for a moment.</summary>
    public bool Busy => _busyMs > BusyAfterMs;

    /// <summary>True on the frame a volume up/down key is pressed.</summary>
    public bool VolumeChanged { get; private set; }

    public bool Typing => _typedAgoMs < TypingHoldMs;

    public void Poll(double dtMs, Win32Interop.POINT pointer, bool mouseActive)
    {
        var ci = new CURSORINFO { cbSize = sizeof(CURSORINFO) };
        bool wait = GetCursorInfo(&ci) != 0 && ci.hCursor != IntPtr.Zero && (ci.hCursor == _waitCursor || ci.hCursor == _startingCursor);
        _busyMs = wait ? _busyMs + dtMs : 0.0;

        _volumeWaitMs = Math.Max(0.0, _volumeWaitMs - dtMs);
        bool volumeKey = (Win32Interop.GetAsyncKeyState(0xAF) & 0x8000) != 0 || (Win32Interop.GetAsyncKeyState(0xAE) & 0x8000) != 0;
        VolumeChanged = volumeKey && _volumeWaitMs <= 0.0;
        if (VolumeChanged) _volumeWaitMs = VolumeRepeatMs;

        PollTyping(dtMs, mouseActive);

        _slowMs += dtMs;
        if (_slowMs < SlowPollMs) return;
        _slowMs = 0.0;
        IntPtr fg = GetForegroundWindow();
        Fullscreen = IsFullscreen(fg, pointer);
        var gui = new GUITHREADINFO { cbSize = sizeof(GUITHREADINFO) };
        MenuOpen = GetGUIThreadInfo(0, &gui) != 0 && (gui.flags & 0x14) != 0;   // GUI_INMENUMODE | GUI_POPUPMENUMODE
    }

    /// <summary>
    /// Input that is not the mouse is the keyboard. The clock of the last input is compared with the
    /// mouse's own activity; two keys close together count as typing, one shortcut does not.
    /// </summary>
    private void PollTyping(double dtMs, bool mouseActive)
    {
        _keyAgoMs += dtMs;
        _typedAgoMs += dtMs;
        _mouseQuietMs = mouseActive ? 0.0 : _mouseQuietMs + dtMs;
        var li = new LASTINPUTINFO { cbSize = (uint)sizeof(LASTINPUTINFO) };
        if (GetLastInputInfo(&li) == 0 || li.dwTime == _lastInputTick) return;
        bool first = _lastInputTick == 0;
        _lastInputTick = li.dwTime;
        if (first || _mouseQuietMs < MouseQuietMs) return;
        if (_keyAgoMs < 1000.0) _typedAgoMs = 0.0;
        _keyAgoMs = 0.0;
    }

    private static bool IsFullscreen(IntPtr hwnd, Win32Interop.POINT pointer)
    {
        const long WS_CAPTION = 0x00C00000;
        if (hwnd == IntPtr.Zero || hwnd == GetShellWindow()) return false;
        if ((Win32Interop.GetWindowLongPtr(hwnd, -16) & WS_CAPTION) == WS_CAPTION) return false;
        var mi = new MONITORINFO { cbSize = sizeof(MONITORINFO) };
        RECT r;
        if (GetMonitorInfoW(MonitorFromPoint(pointer, 2), &mi) == 0 || GetWindowRect(hwnd, &r) == 0) return false;
        if (r.L > mi.rcMonitor.L || r.T > mi.rcMonitor.T || r.R < mi.rcMonitor.R || r.B < mi.rcMonitor.B) return false;
        // The desktop itself is a borderless window as large as the screen.
        char* name = stackalloc char[32];
        int n = GetClassNameW(hwnd, name, 32);
        return !(new ReadOnlySpan<char>(name, n) is "WorkerW" or "Progman");
    }

    /// <summary>The screen nearest to this point, without the taskbar.</summary>
    public static ToyBounds WorkAreaAt(Win32Interop.POINT pt)
    {
        var mi = new MONITORINFO { cbSize = sizeof(MONITORINFO) };
        GetMonitorInfoW(MonitorFromPoint(pt, 2), &mi);
        return new ToyBounds(mi.rcWork.L, mi.rcWork.T, mi.rcWork.R, mi.rcWork.B);
    }

    /// <summary>Windows setting "Show animations" is off.</summary>
    public static bool SystemReducedMotion()
    {
        const uint SPI_GETCLIENTAREAANIMATION = 0x1042;
        int on = 1;
        return SystemParametersInfoW(SPI_GETCLIENTAREAANIMATION, 0, &on, 0) != 0 && on == 0;
    }

    /// <summary>Leave the overlay out of screenshots, recordings and screen sharing (Windows 10 2004+).</summary>
    /// <remarks>
    /// Windows 10 refuses this (error 8) on a window drawn by UpdateLayeredWindow, but keeps a value set
    /// while the window is not layered. The next frame draws the window again.
    /// </remarks>
    public static bool SetHiddenFromCapture(IntPtr hwnd, bool hidden)
    {
        long ex = Win32Interop.GetWindowLongPtr(hwnd, Win32Interop.GWL_EXSTYLE);
        SetWindowLongPtrW(hwnd, Win32Interop.GWL_EXSTYLE, (nint)(ex & ~(long)Win32Interop.WS_EX_LAYERED));
        bool ok = SetWindowDisplayAffinity(hwnd, hidden ? 0x11u : 0u) != 0;
        SetWindowLongPtrW(hwnd, Win32Interop.GWL_EXSTYLE, (nint)ex);
        return ok;
    }

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] private struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public Win32Interop.POINT pt; }
    [StructLayout(LayoutKind.Sequential)] private struct LASTINPUTINFO { public uint cbSize, dwTime; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)]
    private struct GUITHREADINFO
    {
        public int cbSize, flags;
        public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
        public RECT rcCaret;
    }

    [DllImport("user32.dll")] private static extern int GetCursorInfo(CURSORINFO* info);
    [DllImport("user32.dll")] private static extern int GetLastInputInfo(LASTINPUTINFO* info);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern int GetWindowRect(IntPtr hwnd, RECT* rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Win32Interop.POINT pt, uint flags);
    [DllImport("user32.dll")] private static extern int GetMonitorInfoW(IntPtr monitor, MONITORINFO* info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr hwnd, char* name, int max);
    [DllImport("user32.dll")] private static extern int GetGUIThreadInfo(uint thread, GUITHREADINFO* info);
    [DllImport("user32.dll")] private static extern nint SetWindowLongPtrW(IntPtr hwnd, int index, nint value);
    [DllImport("user32.dll")] private static extern int SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    [DllImport("user32.dll")] private static extern int SystemParametersInfoW(uint action, uint param, int* value, uint winIni);
}
