using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Which key was pressed, for the pet's keyboard. Listens only while that option is on. Keys live in memory for the
// moment they are drawn: nothing is stored or sent. In a password box, or when the focused box cannot be identified
// in time, the key is passed on without saying which one it was.
internal sealed class KeySense
{
    [StructLayout(LayoutKind.Sequential)] struct Device { public ushort page, usage; public uint flags; public IntPtr target; }
    [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(Device[] dev, uint n, uint size);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern short GetKeyState(int vk);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr process);
    [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short VkKeyScanEx(char c, IntPtr layout);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, StringBuilder text, int size, uint flags, IntPtr layout);

    public struct Stroke { public int Scan, Vk; public string Text; public double At; public int Ticket; }

    const int Packet = 0xE7;
    const double Patience = .25; // seconds to wait for the password check
    readonly Queue<Stroke> waiting = new Queue<Stroke>();
    readonly bool[] down = new bool[256];
    readonly double[] pressedAt = new double[256];
    readonly byte[] state = new byte[256];
    readonly StringBuilder typed = new StringBuilder(8);
    readonly PasswordProbe probe = new PasswordProbe();
    double erasedAt = -1, resentAt = -1;
    int lastVk;
    bool asked;

    public bool Active { get; private set; }
    public bool Held { get { return Active && lastVk != 0 && GetAsyncKeyState(lastVk) < 0; } }

    // Called every frame; registers only when the option changes.
    public void Listen(IntPtr window, bool on)
    {
        if (on == asked) return;
        asked = on;
        const uint inputSink = 0x100, remove = 1;
        var device = new Device { page = 1, usage = 6, flags = on ? inputSink : remove, target = on ? window : IntPtr.Zero };
        bool done = RegisterRawInputDevices(new[] { device }, 1, (uint)Marshal.SizeOf(typeof(Device)));
        Active = on && done;
        Forget();
    }

    public void Forget() { waiting.Clear(); lastVk = 0; }

    static IntPtr ForegroundLayout() { return GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero)); }
    static bool Down(int vk) { return GetAsyncKeyState(vk) < 0; }

    // body: the RAWKEYBOARD part of a WM_INPUT message.
    public void Read(byte[] raw, int body, bool injected, double now)
    {
        int scan = BitConverter.ToUInt16(raw, body), flags = BitConverter.ToUInt16(raw, body + 2), vk = BitConverter.ToUInt16(raw, body + 6);
        if (vk == 0 || vk >= 255) return;
        if ((flags & 1) != 0) { down[vk] = false; return; }
        if (vk == Packet)
        {
            // A Vietnamese input method swallows the key that adds an accent, erases back to the letter it changes and
            // resends from there. That is one key press, and the first letter resent is the one that changed.
            char c = (char)scan;
            if (c <= ' ' || char.IsSurrogate(c)) return;
            if (now - resentAt < .06) { resentAt = now; return; }
            if (now - erasedAt < .06) resentAt = now;
            string plain = c == '\u0111' ? "d" : c == '\u0110' ? "D" : c.ToString().Normalize(NormalizationForm.FormD);
            uint key = (uint)VkKeyScanEx(plain[0], ForegroundLayout());
            Add(new Stroke { Scan = (key & 0xFF) == 0xFF ? 0 : (int)MapVirtualKey(key & 0xFF, 0), Text = c.ToString() }, now);
            return;
        }
        bool repeat = down[vk] && now - pressedAt[vk] < .6;
        down[vk] = true;
        pressedAt[vk] = now;
        bool modifier = vk >= 0x10 && vk <= 0x12 || vk >= 0xA0 && vk <= 0xA5 || vk == 0x5B || vk == 0x5C;
        bool media = vk >= 0xA6 && vk <= 0xB7 || vk == 0x2C;
        if (injected && vk == 8) { erasedAt = now; return; }
        if (repeat || modifier || media) return;
        bool ctrl = Down(0x11), alt = Down(0x12);
        if (alt && !ctrl || Down(0x5B) || Down(0x5C)) return; // window switching and global shortcuts are not typing
        lastVk = vk;
        if ((flags & 2) != 0) scan |= 0x100;
        Add(new Stroke { Scan = scan, Vk = vk, Text = ctrl && !alt ? null : Name(vk, scan) }, now);
    }

    void Add(Stroke s, double now)
    {
        if (waiting.Count >= 12) return;
        s.At = now;
        s.Ticket = probe.Ask();
        waiting.Enqueue(s);
    }

    public bool Next(double now, out Stroke s)
    {
        s = default(Stroke);
        if (waiting.Count == 0) return false;
        s = waiting.Peek();
        bool open;
        if (!probe.Answer(s.Ticket, out open) && now - s.At < Patience) return false;
        waiting.Dequeue();
        if (!open) { s.Scan = 0; s.Text = null; }
        return true;
    }

    string Name(int vk, int scan)
    {
        switch (vk)
        {
            case 0x08: return "Bksp";
            case 0x09: return "Tab";
            case 0x0D: return "Enter";
            case 0x14: return "Caps";
            case 0x1B: return "Esc";
            case 0x20: return "Space";
            case 0x21: return "PgUp";
            case 0x22: return "PgDn";
            case 0x23: return "End";
            case 0x24: return "Home";
            case 0x25: return "\u2190";
            case 0x26: return "\u2191";
            case 0x27: return "\u2192";
            case 0x28: return "\u2193";
            case 0x2D: return "Ins";
            case 0x2E: return "Del";
        }
        if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
        Array.Clear(state, 0, state.Length);
        if (Down(0x10)) state[0x10] = 0x80;
        if (Down(0x11)) state[0x11] = 0x80;
        if (Down(0x12)) state[0x12] = 0x80;
        if ((GetKeyState(0x14) & 1) != 0) state[0x14] = 1;
        if ((GetKeyState(0x90) & 1) != 0) state[0x90] = 1;
        typed.Length = 0;
        const uint leaveDeadKeysAlone = 4;
        int n = ToUnicodeEx((uint)vk, (uint)(scan & 0xFF), state, typed, typed.Capacity, leaveDeadKeysAlone, ForegroundLayout());
        return n != 0 && typed.Length > 0 && typed[0] > ' ' ? typed[0].ToString() : null;
    }
}

// Asks Windows, off the render thread, whether the focused box is a password box. Each key waits for a check that began
// after it was pressed, and the check before that must have been clear as well, so a late answer cannot reveal a password.
internal sealed class PasswordProbe
{
    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomation
    {
        void CompareElements(); void CompareRuntimeIds(); void GetRootElement(); void ElementFromHandle(); void ElementFromPoint();
        [PreserveSig] int GetFocusedElement(out IUIAutomationElement element);
    }
    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationElement
    {
        void SetFocus(); void GetRuntimeId(); void FindFirst(); void FindAll(); void FindFirstBuildCache(); void FindAllBuildCache(); void BuildUpdatedCache();
        [PreserveSig] int GetCurrentPropertyValue(int property, [MarshalAs(UnmanagedType.Struct)] out object value);
    }

    const int IsPassword = 30019;
    readonly object gate = new object();
    IUIAutomation automation;
    int asked, answered;
    bool running, clear, clearBefore;

    public int Ask()
    {
        lock (gate)
        {
            asked++;
            if (!running) { running = true; ThreadPool.QueueUserWorkItem(delegate { Run(); }); }
            return asked;
        }
    }

    public bool Answer(int ticket, out bool open)
    {
        lock (gate) { open = answered >= ticket && clear && clearBefore; return answered >= ticket; }
    }

    void Run()
    {
        while (true)
        {
            int ticket;
            lock (gate) ticket = asked;
            bool ok = FocusIsOpen();
            lock (gate)
            {
                clearBefore = answered == 0 || clear;
                clear = ok;
                answered = ticket;
                if (asked == ticket) { running = false; return; }
            }
        }
    }

    bool FocusIsOpen()
    {
        IUIAutomationElement element = null;
        try
        {
            if (automation == null)
                automation = (IUIAutomation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("ff48dba4-60ef-4201-aa87-54103eef594e")));
            object value;
            return automation.GetFocusedElement(out element) == 0 && element != null &&
                element.GetCurrentPropertyValue(IsPassword, out value) == 0 && value is bool && !(bool)value;
        }
        catch (COMException) { return false; }
        catch (InvalidCastException) { return false; }
        finally { if (element != null) Marshal.ReleaseComObject(element); }
    }
}
