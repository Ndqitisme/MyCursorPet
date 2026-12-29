using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

internal enum HearingLevel { All, Administrator, Elsewhere }

// Desktop awareness utilities unified from cat-cursor v1.4 & MyCursorPet:
// - DwmFlush hardware VSync + timeBeginPeriod(1)
// - Admin-window & Secure Desktop awareness (OpenInputDesktop + TokenElevation -> never false-fades in Admin apps!)
// - Privacy-safe typing detection (GetLastInputInfo, reads no keys; the pet's keyboard uses KeySense)
// - Menu-open detection (GetGUIThreadInfo -> shrinks pet to 62% so menus stay clear)
// - Fullscreen game/movie detection (SHQueryUserNotificationState == 2 || 3)
// - Cached COM Windows Master Volume observer (zero per-tick COM Activate spam & leak-free try/finally!)
// - Cached Windows startup toggle (HKCU\Run)
static class DesktopSense
{
    [StructLayout(LayoutKind.Sequential)]
    struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int l, t, r, b; }

    [StructLayout(LayoutKind.Sequential)]
    struct GUITHREADINFO
    {
        public int cbSize, flags;
        public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
        public RECT rcCaret;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WINDOWPOS
    {
        public IntPtr hwnd, hwndInsertAfter;
        public int x, y, cx, cy;
        public uint flags;
    }

    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int val, int size);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    [DllImport("user32.dll")] static extern bool ValidateRect(IntPtr hwnd, IntPtr rect);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")] static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll", EntryPoint = "GetWindowLong")] static extern int GetWindowLong32(IntPtr hWnd, int nIndex);
    [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd, ref System.Drawing.Point p);
    [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr hwnd, out uint affinity);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr hwnd);
    [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint id, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object found);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(int flags, bool inherit, uint access);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr hDesktop);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr hObject);
    [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll")] static extern bool GetTokenInformation(IntPtr token, int what, out int value, int size, out int used);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr hProcess, int flags, System.Text.StringBuilder buf, ref int size);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr list);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr n);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr n);
        [PreserveSig] int GetChannelCount(out int n);
        [PreserveSig] int SetMasterVolumeLevel(float db, IntPtr ctx);
        [PreserveSig] int SetMasterVolumeLevelScalar(float v, IntPtr ctx);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
        [PreserveSig] int SetChannelVolumeLevel(int c, float db, IntPtr ctx);
        [PreserveSig] int SetChannelVolumeLevelScalar(int c, float v, IntPtr ctx);
        [PreserveSig] int GetChannelVolumeLevel(int c, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(int c, out float v);
        [PreserveSig] int SetMute(bool m, IntPtr ctx);
        [PreserveSig] int GetMute(out bool m);
    }
    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
        [PreserveSig] int GetMeteringChannelCount(out uint count);
        [PreserveSig] int GetChannelsPeakValues(uint count, [MarshalAs(UnmanagedType.LPArray)] float[] peaks);
        [PreserveSig] int QueryHardwareSupport(out uint mask);
    }

    static readonly bool WeAreAdmin = IsElevated(GetCurrentProcess());
    static readonly string ExePath = Application.ExecutablePath;
    static uint lastFgPid;
    static bool lastFgAdmin;
    static uint lastNamePid;
    static string lastFgProcName = "";
    static long prevCpuIdle, prevCpuKernel, prevCpuUser;
    static bool cpuPrimed;

    static readonly object comGate = new object();
    static IMMDeviceEnumerator enumerator;
    static IAudioEndpointVolume cachedVol;
    static IAudioMeterInformation cachedMeter;
    static int volBindTick;
    static int meterBindTick;
    static int volRetryAfterTick;
    static int meterRetryAfterTick;

    static bool IsElevated(IntPtr process)
    {
        IntPtr token;
        if (!OpenProcessToken(process, 8, out token)) return true;
        try
        {
            int on, used;
            return !GetTokenInformation(token, 20, out on, 4, out used) || on != 0;
        }
        finally
        {
            CloseHandle(token);
        }
    }

    public static HearingLevel GetHearing()
    {
        IntPtr desk = OpenInputDesktop(0, false, 1);
        if (desk == IntPtr.Zero) return HearingLevel.Elsewhere;
        CloseDesktop(desk);
        if (WeAreAdmin) return HearingLevel.All;
        uint pid;
        GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        if (pid == 0) return HearingLevel.All;
        if (pid != lastFgPid)
        {
            IntPtr proc = OpenProcess(0x1000, false, pid);
            lastFgAdmin = proc == IntPtr.Zero || IsElevated(proc);
            lastFgPid = pid;
            if (proc != IntPtr.Zero) CloseHandle(proc);
        }
        return lastFgAdmin ? HearingLevel.Administrator : HearingLevel.All;
    }

    static void ReleaseCachedVolume()
    {
        if (cachedVol != null)
        {
            try { Marshal.ReleaseComObject(cachedVol); } catch (Exception) { }
            cachedVol = null;
        }
    }

    static void ReleaseCachedMeter()
    {
        if (cachedMeter != null)
        {
            try { Marshal.ReleaseComObject(cachedMeter); } catch (Exception) { }
            cachedMeter = null;
        }
    }

    public static void FlushGdi()
    {
        try { GdiFlush(); } catch (Exception) { }
    }

    // Hardens WS_EX_LAYERED popup overlays against Win10/Win11 DWM border/corner/transition/Aero-Peek square artifacts!
    public static void HardenLayeredHwnd(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            int v1 = 1;
            DwmSetWindowAttribute(hwnd, 2, ref v1, 4);   // DWMWA_NCRENDERING_POLICY = DWMNCRP_DISABLED
            DwmSetWindowAttribute(hwnd, 3, ref v1, 4);   // DWMWA_TRANSITIONS_FORCEDISABLED = TRUE
            DwmSetWindowAttribute(hwnd, 12, ref v1, 4);  // DWMWA_EXCLUDED_FROM_PEEK = TRUE
            DwmSetWindowAttribute(hwnd, 33, ref v1, 4);  // Win11: DWMWA_WINDOW_CORNER_PREFERENCE = DWMWCP_DONOTROUND
            int none = unchecked((int)0xFFFFFFFE);
            DwmSetWindowAttribute(hwnd, 34, ref none, 4); // Win11: DWMWA_BORDER_COLOR = DWMWA_COLOR_NONE
        }
        catch (Exception) { }
    }

    public static bool HandleLayeredWndProc(ref Message m, IntPtr hwnd, bool clickThrough, Action onReset)
    {
        return HandleLayeredWndProc(ref m, hwnd, clickThrough, true, onReset);
    }

    // The click-through overlays are the only windows Task Manager and taskkill can see, so their WM_CLOSE means "quit the app".
    // Ignoring it gets the process killed before it can give the user's cursors back.
    public static Action OverlayCloseRequested;

    public static bool HandleLayeredWndProc(ref Message m, IntPtr hwnd, bool clickThrough, bool noActivate, Action onReset)
    {
        const int WM_CLOSE = 0x0010, WM_PAINT = 0x000F, WM_ERASEBKGND = 0x0014, WM_MOUSEACTIVATE = 0x0021;
        const int WM_NCHITTEST = 0x0084, WM_NCPAINT = 0x0085, WM_DWMCOMPOSITIONCHANGED = 0x031E, WM_DISPLAYCHANGE = 0x007E;
        if (clickThrough && m.Msg == WM_NCHITTEST) { m.Result = new IntPtr(-1); return true; }
        if (clickThrough && m.Msg == WM_CLOSE)
        {
            Action quit = OverlayCloseRequested;
            if (quit != null) quit();
            return true;
        }
        if (m.Msg == WM_ERASEBKGND) { m.Result = new IntPtr(1); return true; }
        if (m.Msg == WM_NCPAINT) { m.Result = IntPtr.Zero; return true; }
        if (m.Msg == WM_PAINT)
        {
            if (hwnd != IntPtr.Zero) ValidateRect(hwnd, IntPtr.Zero);
            m.Result = IntPtr.Zero;
            return true;
        }
        if (noActivate && m.Msg == WM_MOUSEACTIVATE) { m.Result = new IntPtr(3); return true; } // MA_NOACTIVATE
        if (m.Msg == WM_DWMCOMPOSITIONCHANGED || m.Msg == WM_DISPLAYCHANGE)
        {
            HardenLayeredHwnd(hwnd);
            if (onReset != null) onReset();
        }
        return false;
    }

    public static long GetWindowExStyle(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return 0L;
        return IntPtr.Size == 8 ? GetWindowLongPtr64(hwnd, -20).ToInt64() : (long)GetWindowLong32(hwnd, -20);
    }

    public static bool IsWindowTopMost(IntPtr hwnd)
    {
        return (GetWindowExStyle(hwnd) & 0x8L) != 0L;
    }

    // Returns true iff upper is strictly above lower in Win32 top-level z-order.
    public static bool IsAboveInZOrder(IntPtr upper, IntPtr lower)
    {
        if (upper == IntPtr.Zero || lower == IntPtr.Zero || upper == lower) return false;
        IntPtr cur = GetWindow(lower, 3u); // GW_HWNDPREV walks upward toward z-order top
        for (int hops = 0; cur != IntPtr.Zero && hops < 512; hops++)
        {
            if (cur == upper) return true;
            cur = GetWindow(cur, 3u);
        }
        return false;
    }

    // Returns true iff no foreign visible, uncloaked, non-empty window sits above anchor.
    public static bool IsOverlayAnchorAtTop(IntPtr anchor, IntPtr[] ourOverlays)
    {
        return IsOverlayAnchorAtTop(anchor, ourOverlays, IntPtr.Zero);
    }

    public static bool IsOverlayAnchorAtTop(IntPtr anchor, IntPtr[] ourOverlays, IntPtr ignoreHwnd)
    {
        if (anchor == IntPtr.Zero || !IsWindow(anchor) || !IsWindowVisible(anchor)) return false;
        IntPtr cur = GetWindow(anchor, 3u);
        for (int hops = 0; cur != IntPtr.Zero && hops < 512; hops++)
        {
            if (cur != ignoreHwnd && IsWindowVisible(cur))
            {
                bool ours = false;
                if (ourOverlays != null)
                {
                    for (int i = 0; i < ourOverlays.Length; i++)
                    {
                        if (ourOverlays[i] == cur) { ours = true; break; }
                    }
                }
                if (!ours)
                {
                    RECT r;
                    bool nonEmpty = GetWindowRect(cur, out r) && (r.r > r.l) && (r.b > r.t);
                    if (nonEmpty)
                    {
                        int cloaked = 0;
                        bool isCloaked = false;
                        try { isCloaked = DwmGetWindowAttribute(cur, 14, out cloaked, 4) == 0 && cloaked != 0; }
                        catch (Exception) { }
                        if (!isCloaked) return false;
                    }
                }
            }
            cur = GetWindow(cur, 3u);
        }
        return true;
    }

    // Resolves the lowest currently-visible, topmost overlay HWND from the published stack so a transient
    // hide of a lower FX layer (PowerOverlay/Laser/Scroll) never opens a race window for panels to jump above Pet.
    static IntPtr ResolveVisibleTopMostAnchor(IntPtr hintAnchor, IntPtr[] ours, IntPtr selfHwnd)
    {
        if (hintAnchor != IntPtr.Zero && hintAnchor != selfHwnd && IsWindow(hintAnchor) && IsWindowVisible(hintAnchor) && IsWindowTopMost(hintAnchor))
            return hintAnchor;
        if (ours != null)
        {
            for (int i = ours.Length - 1; i >= 0; i--)
            {
                IntPtr h = ours[i];
                if (h != IntPtr.Zero && h != selfHwnd && IsWindow(h) && IsWindowVisible(h) && IsWindowTopMost(h))
                    return h;
            }
        }
        return IntPtr.Zero;
    }

    // Keeps interactive topmost app panels (StudioWindow / TrayCatMenu) strictly beneath the click-through
    // pet overlay stack (Pet -> PowerOverlay -> Squad/FX) while still floating above the Taskbar and apps.
    public static void KeepBehindTopMostOverlay(
        ref Message m, IntPtr selfHwnd,
        Func<IntPtr> getAnchor, Func<IntPtr[]> getOverlaySet, Action requestOverlayRaise)
    {
        const int WM_WINDOWPOSCHANGING = 0x0046;
        const int WM_WINDOWPOSCHANGED = 0x0047;
        const uint SWP_NOZORDER = 0x0004u;
        const uint SWP_SHOWWINDOW = 0x0040u;

        if (selfHwnd == IntPtr.Zero || m.LParam == IntPtr.Zero) return;
        if (m.Msg == WM_WINDOWPOSCHANGING)
        {
            WINDOWPOS wp = (WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(WINDOWPOS));
            if ((wp.flags & SWP_NOZORDER) == 0)
            {
                IntPtr[] ours = getOverlaySet != null ? getOverlaySet() : null;
                IntPtr hint = getAnchor != null ? getAnchor() : IntPtr.Zero;
                IntPtr anchor = ResolveVisibleTopMostAnchor(hint, ours, selfHwnd);
                if (anchor != IntPtr.Zero)
                {
                    // Win32 can resolve HWND_TOP before WM_WINDOWPOSCHANGING to a concrete, cross-band, or hidden IME HWND.
                    // Only treat the move as safe if hwndInsertAfter is provably anchor itself, bottom/non-topmost,
                    // or a visible window strictly beneath anchor.
                    bool staysBelowAnchor = wp.hwndInsertAfter == anchor
                        || wp.hwndInsertAfter == new IntPtr(1)
                        || wp.hwndInsertAfter == new IntPtr(-2)
                        || (IsWindowVisible(wp.hwndInsertAfter) && IsAboveInZOrder(anchor, wp.hwndInsertAfter));
                    if (!staysBelowAnchor)
                    {
                        if (IsWindowTopMost(selfHwnd) && IsOverlayAnchorAtTop(anchor, ours, selfHwnd))
                        {
                            wp.hwndInsertAfter = anchor;
                            Marshal.StructureToPtr(wp, m.LParam, false);
                        }
                        else if (requestOverlayRaise != null)
                        {
                            requestOverlayRaise();
                        }
                    }
                }
            }
            return;
        }
        if (m.Msg == WM_WINDOWPOSCHANGED)
        {
            WINDOWPOS wp = (WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(WINDOWPOS));
            bool zOrShow = (wp.flags & SWP_NOZORDER) == 0 || (wp.flags & SWP_SHOWWINDOW) != 0;
            if (zOrShow && IsWindowVisible(selfHwnd) && requestOverlayRaise != null)
            {
                IntPtr[] ours = getOverlaySet != null ? getOverlaySet() : null;
                IntPtr hint = getAnchor != null ? getAnchor() : IntPtr.Zero;
                IntPtr anchor = ResolveVisibleTopMostAnchor(hint, ours, selfHwnd);
                if (anchor != IntPtr.Zero)
                {
                    IntPtr topOverlay = (ours != null && ours.Length > 0) ? ours[0] : anchor;
                    if (!IsAboveInZOrder(anchor, selfHwnd) || (topOverlay != IntPtr.Zero && topOverlay != selfHwnd && IsWindowVisible(topOverlay) && !IsAboveInZOrder(topOverlay, selfHwnd)))
                        requestOverlayRaise();
                }
            }
        }
    }

    public static void ReleaseCom()
    {
        lock (comGate)
        {
            ReleaseCachedVolume();
            ReleaseCachedMeter();
            if (enumerator != null)
            {
                try { Marshal.ReleaseComObject(enumerator); } catch (Exception) { }
                enumerator = null;
            }
        }
    }

    public static float ReadAudioPeak()
    {
        lock (comGate)
        {
            int nowTick = Environment.TickCount;
            try
            {
                if (cachedMeter != null && unchecked(nowTick - meterBindTick) >= 10000)
                    ReleaseCachedMeter();

                if (cachedMeter == null)
                {
                    if (meterRetryAfterTick != 0 && unchecked(nowTick - meterRetryAfterTick) < 0) return 0f;
                    if (enumerator == null) enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                    IMMDevice dev;
                    if (enumerator.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null)
                    {
                        meterRetryAfterTick = unchecked(nowTick + 5000);
                        return 0f;
                    }
                    try
                    {
                        Guid iid = typeof(IAudioMeterInformation).GUID;
                        object o;
                        int hr = dev.Activate(ref iid, 23, IntPtr.Zero, out o);
                        if (hr != 0 || o == null)
                        {
                            if (o != null) try { Marshal.ReleaseComObject(o); } catch (Exception) { }
                            meterRetryAfterTick = unchecked(nowTick + 5000);
                            return 0f;
                        }
                        try
                        {
                            cachedMeter = (IAudioMeterInformation)o;
                        }
                        catch (Exception)
                        {
                            try { Marshal.ReleaseComObject(o); } catch (Exception) { }
                            throw;
                        }
                        meterBindTick = nowTick;
                        meterRetryAfterTick = 0;
                    }
                    finally { Marshal.ReleaseComObject(dev); }
                }
                float peak;
                if (cachedMeter.GetPeakValue(out peak) != 0)
                {
                    ReleaseCachedMeter();
                    meterRetryAfterTick = unchecked(nowTick + 3000);
                    return 0f;
                }
                return peak < 0f ? 0f : (peak > 1f ? 1f : peak);
            }
            catch (Exception)
            {
                ReleaseCom();
                meterRetryAfterTick = unchecked(nowTick + 5000);
                return 0f;
            }
        }
    }

    public static string GetForegroundProcessName()
    {
        try
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return "";
            uint pid;
            GetWindowThreadProcessId(fg, out pid);
            if (pid == 0) return "";
            if (pid == lastNamePid) return lastFgProcName;
            IntPtr proc = OpenProcess(0x1000, false, pid);
            if (proc == IntPtr.Zero) { lastNamePid = pid; lastFgProcName = ""; return ""; }
            try
            {
                var sb = new System.Text.StringBuilder(1024);
                int cap = sb.Capacity;
                if (QueryFullProcessImageName(proc, 0, sb, ref cap) && cap > 0)
                {
                    string full = sb.ToString(0, Math.Min(cap, sb.Length));
                    string name = System.IO.Path.GetFileNameWithoutExtension(full).ToLowerInvariant();
                    lastNamePid = pid;
                    lastFgProcName = name;
                    return name;
                }
            }
            finally { CloseHandle(proc); }
            lastNamePid = pid;
            lastFgProcName = "";
            return "";
        }
        catch (Exception) { return ""; }
    }

    public static bool IsForegroundIdeOrTerminal()
    {
        string n = GetForegroundProcessName();
        return n == "code" || n == "devenv" || n == "windowsterminal" || n == "powershell" ||
               n == "pwsh" || n == "cmd" || n == "rider64" || n == "idea64" || n == "pycharm64" ||
               n == "cursor" || n == "sublime_text" || n == "notepad++";
    }

    public static void ResetCpuBaseline()
    {
        cpuPrimed = false;
    }

    public static float GetCpuLoadPercent()
    {
        long idle, kernel, user;
        if (!GetSystemTimes(out idle, out kernel, out user)) return 0f;
        if (!cpuPrimed)
        {
            prevCpuIdle = idle; prevCpuKernel = kernel; prevCpuUser = user;
            cpuPrimed = true;
            return 0f;
        }
        long dIdle = idle - prevCpuIdle;
        long dKernel = kernel - prevCpuKernel;
        long dUser = user - prevCpuUser;
        prevCpuIdle = idle; prevCpuKernel = kernel; prevCpuUser = user;
        long total = dKernel + dUser;
        if (total <= 0) return 0f;
        float busy = (float)(total - dIdle) * 100f / total;
        return busy < 0f ? 0f : (busy > 100f ? 100f : busy);
    }

    public static void GetBatteryInfo(out int percent, out bool onAc)
    {
        percent = -1;
        onAc = true;
        try
        {
            SYSTEM_POWER_STATUS ps;
            if (!GetSystemPowerStatus(out ps)) return;
            // BatteryFlag: 128 = No system battery, 255 = Unknown; BatteryLifePercent: 255 = Unknown
            if (ps.BatteryFlag == 255 || (ps.BatteryFlag & 128) != 0 || ps.BatteryLifePercent > 100) return;
            percent = ps.BatteryLifePercent;
            // Treat ACLineStatus == 0 strictly as Offline (battery); Online (1) or Unknown (255) won't false-trigger low battery!
            onAc = ps.ACLineStatus != 0;
        }
        catch (Exception) { }
    }

    public static float? ReadMasterVolume()
    {
        lock (comGate)
        {
            int nowTick = Environment.TickCount;
            try
            {
                // Periodically re-bind default endpoint (every ~10s wall-clock) so audio device switches are tracked
                if (cachedVol != null && unchecked(nowTick - volBindTick) >= 10000)
                    ReleaseCachedVolume();

                if (cachedVol == null)
                {
                    if (volRetryAfterTick != 0 && unchecked(nowTick - volRetryAfterTick) < 0) return null;
                    if (enumerator == null) enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                    IMMDevice dev;
                    if (enumerator.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null)
                    {
                        volRetryAfterTick = unchecked(nowTick + 5000);
                        return null;
                    }
                    try
                    {
                        Guid iid = typeof(IAudioEndpointVolume).GUID;
                        object o;
                        int hr = dev.Activate(ref iid, 23, IntPtr.Zero, out o);
                        if (hr != 0 || o == null)
                        {
                            if (o != null) try { Marshal.ReleaseComObject(o); } catch (Exception) { }
                            volRetryAfterTick = unchecked(nowTick + 5000);
                            return null;
                        }
                        try
                        {
                            cachedVol = (IAudioEndpointVolume)o;
                        }
                        catch (Exception)
                        {
                            try { Marshal.ReleaseComObject(o); } catch (Exception) { }
                            throw;
                        }
                        volBindTick = nowTick;
                        volRetryAfterTick = 0;
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(dev);
                    }
                }
                bool mute;
                float scalar;
                if (cachedVol.GetMute(out mute) != 0 || cachedVol.GetMasterVolumeLevelScalar(out scalar) != 0)
                {
                    ReleaseCachedVolume();
                    volRetryAfterTick = unchecked(nowTick + 3000);
                    return null;
                }
                return mute ? 0f : scalar;
            }
            catch (Exception)
            {
                ReleaseCom();
                volRetryAfterTick = unchecked(nowTick + 5000);
                return null;
            }
        }
    }

    public static uint GetLastInputTime()
    {
        var li = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
        return GetLastInputInfo(ref li) ? li.dwTime : 0u;
    }

    public static bool IsMenuOpen()
    {
        var gt = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
        return GetGUIThreadInfo(0, ref gt) && (gt.flags & 0x14) != 0;
    }

    // Whether a window shows in a screen capture. Asking to be left out is not enough: Windows 10 refuses it for windows
    // drawn with UpdateLayeredWindow.
    public static bool IsCaptured(IntPtr window)
    {
        uint affinity;
        return IsWindowVisible(window) && !(GetWindowDisplayAffinity(window, out affinity) && affinity == 0x11);
    }

    // Adds the places of the captured overlays, leaving out the first one, the pet itself.
    public static void AddCaptured(IntPtr[] overlays, System.Collections.Generic.List<System.Drawing.Rectangle> places)
    {
        RECT r;
        for (int i = 1; i < overlays.Length; i++)
            if (IsCaptured(overlays[i]) && GetWindowRect(overlays[i], out r))
                places.Add(System.Drawing.Rectangle.FromLTRB(r.l, r.t, r.r, r.b));
    }

    // Where the user's next character will appear, in screen pixels; empty when the program does not say. Classic programs
    // answer at once. Browsers and editors built on them draw their own and report it through accessibility, which waits
    // for the program: never call this on the render thread. Asks for the position only, never for the text.
    public static System.Drawing.Rectangle ReadTextCursor()
    {
        var gt = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
        if (!GetGUIThreadInfo(0, ref gt)) return System.Drawing.Rectangle.Empty;
        var box = System.Drawing.Rectangle.Empty;
        if (gt.hwndCaret != IntPtr.Zero)
        {
            var at = new System.Drawing.Point(gt.rcCaret.l, gt.rcCaret.t);
            if (ClientToScreen(gt.hwndCaret, ref at))
                box = new System.Drawing.Rectangle(at.X, at.Y, Math.Max(1, gt.rcCaret.r - gt.rcCaret.l), gt.rcCaret.b - gt.rcCaret.t);
        }
        else if (gt.hwndFocus != IntPtr.Zero && !IsHungAppWindow(gt.hwndFocus))
        {
            object found = null;
            try
            {
                var id = typeof(Accessibility.IAccessible).GUID;
                if (AccessibleObjectFromWindow(gt.hwndFocus, 0xFFFFFFF8, ref id, out found) != 0) return box;
                var caret = found as Accessibility.IAccessible;
                if (caret == null) return box;
                int x, y, w, h;
                caret.accLocation(out x, out y, out w, out h, 0);
                box = new System.Drawing.Rectangle(x, y, Math.Max(1, w), h);
            }
            catch (Exception) { return System.Drawing.Rectangle.Empty; } // foreign code: any program may answer badly
            finally { if (found != null && Marshal.IsComObject(found)) Marshal.ReleaseComObject(found); }
        }
        return box.Height > 4 && SystemInformation.VirtualScreen.IntersectsWith(box) ? box : System.Drawing.Rectangle.Empty;
    }

    static int fullscreenPolling;
    static volatile bool fullscreenActive;

    // Returns the last known state and refreshes it on a pool thread. Calling SHQueryUserNotificationState repeatedly on
    // a thread that owns windows makes Windows flag them as hung once the mouse rests ~5s: opaque black ghost + busy cursor.
    public static bool IsFullscreenAppActive()
    {
        if (Interlocked.CompareExchange(ref fullscreenPolling, 1, 0) == 0)
            ThreadPool.QueueUserWorkItem(delegate
            {
                int q;
                fullscreenActive = SHQueryUserNotificationState(out q) == 0 && (q == 2 || q == 3);
                Interlocked.Exchange(ref fullscreenPolling, 0);
            });
        return fullscreenActive;
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "MyCursorPet3D";
    static bool? cachedStartAtLogin;

    public static bool GetStartAtLogin()
    {
        if (cachedStartAtLogin.HasValue) return cachedStartAtLogin.Value;
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
            {
                if (k == null) { cachedStartAtLogin = false; return false; }
                string val = k.GetValue(RunName) as string;
                bool ok = !string.IsNullOrEmpty(val) && val.IndexOf(ExePath, StringComparison.OrdinalIgnoreCase) >= 0;
                cachedStartAtLogin = ok;
                return ok;
            }
        }
        catch (Exception) { return false; }
    }

    public static void SetStartAtLogin(bool enable)
    {
        try
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (k == null) return;
                if (enable) k.SetValue(RunName, "\"" + ExePath + "\" --background");
                else k.DeleteValue(RunName, false);
                cachedStartAtLogin = enable;
            }
        }
        catch (Exception) { }
    }
}
