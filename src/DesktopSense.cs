using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

// Best desktop awareness utilities unified from cat-cursor & MyCursorPet:
// - DwmFlush hardware VSync + timeBeginPeriod(1)
// - Privacy-safe typing detection (GetLastInputInfo, never reads keys!)
// - Menu-open detection (GetGUIThreadInfo -> shrinks pet to 62% so menus stay clear)
// - Fullscreen game/movie detection (SHQueryUserNotificationState == 3)
// - Windows Master Volume COM observer (MMDeviceEnumerator -> reacts to ANY volume change!)
// - Clean Windows startup toggle (HKCU\Run)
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

    static IMMDeviceEnumerator enumerator;

    public static float? ReadMasterVolume()
    {
        try
        {
            if (enumerator == null) enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDevice dev;
            if (enumerator.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return null;
            Guid iid = typeof(IAudioEndpointVolume).GUID;
            object o;
            int hr = dev.Activate(ref iid, 23, IntPtr.Zero, out o);
            Marshal.ReleaseComObject(dev);
            if (hr != 0 || o == null) return null;
            var vol = (IAudioEndpointVolume)o;
            bool mute;
            float scalar;
            vol.GetMute(out mute);
            vol.GetMasterVolumeLevelScalar(out scalar);
            Marshal.ReleaseComObject(o);
            return mute ? 0f : scalar;
        }
        catch (Exception)
        {
            enumerator = null;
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

    public static bool GetStartAtLogin()
    {
        try
        {
            string exe = Process.GetCurrentProcess().MainModule.FileName;
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
            {
                if (k == null) return false;
                string val = k.GetValue(RunName) as string;
                return !string.IsNullOrEmpty(val) && val.IndexOf(exe, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }
        catch (Exception) { return false; }
    }

    public static void SetStartAtLogin(bool enable)
    {
        try
        {
            string exe = Process.GetCurrentProcess().MainModule.FileName;
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (k == null) return;
                if (enable) k.SetValue(RunName, "\"" + exe + "\" --background");
                else k.DeleteValue(RunName, false);
            }
        }
        catch (Exception) { }
    }
}
