using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

internal enum HearingLevel { All, Administrator, Elsewhere }

// Desktop awareness utilities unified from cat-cursor v1.4 & MyCursorPet:
// - DwmFlush hardware VSync + timeBeginPeriod(1)
// - Admin-window & Secure Desktop awareness (OpenInputDesktop + TokenElevation -> never false-fades in Admin apps!)
// - Privacy-safe typing detection (GetLastInputInfo, never reads keys!)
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

    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
    [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);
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

    static readonly bool WeAreAdmin = IsElevated(GetCurrentProcess());
    static readonly string ExePath = Application.ExecutablePath;
    static uint lastFgPid;
    static bool lastFgAdmin;

    static IMMDeviceEnumerator enumerator;
    static IAudioEndpointVolume cachedVol;
    static int volTicksSinceRefresh;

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

    public static void ReleaseCom()
    {
        ReleaseCachedVolume();
        if (enumerator != null)
        {
            try { Marshal.ReleaseComObject(enumerator); } catch (Exception) { }
            enumerator = null;
        }
    }

    public static float? ReadMasterVolume()
    {
        try
        {
            // Periodically re-bind default endpoint (every ~10s at 180ms poll) so audio device switches are tracked
            if (cachedVol != null && ++volTicksSinceRefresh >= 55)
            {
                volTicksSinceRefresh = 0;
                ReleaseCachedVolume();
            }
            if (cachedVol == null)
            {
                if (enumerator == null) enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                IMMDevice dev;
                if (enumerator.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return null;
                try
                {
                    Guid iid = typeof(IAudioEndpointVolume).GUID;
                    object o;
                    int hr = dev.Activate(ref iid, 23, IntPtr.Zero, out o);
                    if (hr != 0 || o == null) return null;
                    cachedVol = (IAudioEndpointVolume)o;
                    volTicksSinceRefresh = 0;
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
                return null;
            }
            return mute ? 0f : scalar;
        }
        catch (Exception)
        {
            ReleaseCom();
            return null;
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

    public static bool IsFullscreenAppActive()
    {
        int q;
        return SHQueryUserNotificationState(out q) == 0 && (q == 2 || q == 3);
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
