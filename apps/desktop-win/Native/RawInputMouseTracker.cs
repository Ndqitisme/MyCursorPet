using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MyCursorPet.Native;

public readonly record struct MouseInputEvent(string Kind, string? Button, double WheelDeltaY);

/// <summary>
/// Pure Win32 hidden top-level message window (ZERO WinForms runtime overhead!) providing:
/// 1. Raw Input mouse tracking (`RIDEV_INPUTSINK`) for wheel scroll and fast clicks WITHOUT `WH_MOUSE_LL` or Admin rights,
/// 2. Global emergency hotkey `Ctrl+Alt+Shift+P` (`RegisterHotKey`),
/// 3. OS shutdown / logoff safety (`WM_QUERYENDSESSION` / `WM_ENDSESSION`),
/// 4. Tray icon callback routing (`WM_TRAYICON`) and Explorer restart recovery (`TaskbarCreated`).
/// </summary>
public sealed class RawInputMouseTracker : IPointerInput, IDisposable
{
    public const int EmergencyHotkeyId = 0x5045;  // "PE" -> Ctrl+Alt+Shift+P
    public const int QuickPanelHotkeyId = 0x5051; // "PQ" -> Alt+P

    private readonly ConcurrentQueue<MouseInputEvent> _events = new();
    private readonly long[] _lastRawButtonTick = new long[3];
    private readonly uint _taskbarCreatedMsg;

    private string _className = "";
    private Win32Interop.WndProcDelegate? _wndProcDelegate; // Keep alive from GC
    private IntPtr _hwnd;
    private bool _rawInputRegistered;
    private bool _hotkeyRegistered;
    private bool _quickPanelHotkeyRegistered;
    private bool _disposed;

    // Hybrid button state for GetAsyncKeyState deduplication
    private bool _prevLeftDown;
    private bool _prevRightDown;
    private bool _prevMiddleDown;

    public event Action? EmergencyHotkeyPressed;
    public event Action? QuickPanelHotkeyPressed;
    public event Action? SessionEnding;
    public event Action? CloseRequested;
    public event Action? TrayLeftClick;
    public event Action? TrayRightClick;
    public event Action? TaskbarRecreated;

    public IntPtr Handle => _hwnd;
    public bool IsRawInputActive => _rawInputRegistered;
    public bool IsHotkeyActive => _hotkeyRegistered;
    public bool IsQuickPanelHotkeyActive => _quickPanelHotkeyRegistered;

    public RawInputMouseTracker()
    {
        _taskbarCreatedMsg = Win32Interop.RegisterWindowMessageW("TaskbarCreated");
        CreateMessageWindow();
        if (_hwnd != IntPtr.Zero)
        {
            RegisterRawMouseInput();
            RegisterEmergencyHotkey();
            RegisterQuickPanelHotkey();
        }
    }

    public bool TryDequeueEvent(out MouseInputEvent ev) => _events.TryDequeue(out ev);

    /// <summary>True when the user swapped primary/secondary mouse buttons for left-handed use (`SM_SWAPBUTTON`).</summary>
    internal static bool AreMouseButtonsSwapped() => Win32Interop.GetSystemMetrics(Win32Interop.SM_SWAPBUTTON) != 0;

    /// <summary>
    /// Polls `GetAsyncKeyState` as a UIPI-safe complement to Raw Input, honoring Windows `SM_SWAPBUTTON`.
    /// </summary>
    public bool PollAsyncButtons(out bool leftHeld)
    {
        bool swapped = AreMouseButtonsSwapped();
        bool physLeft = (Win32Interop.GetAsyncKeyState(Win32Interop.VK_LBUTTON) & 0x8000) != 0;
        bool physRight = (Win32Interop.GetAsyncKeyState(Win32Interop.VK_RBUTTON) & 0x8000) != 0;
        bool leftNow = swapped ? physRight : physLeft;
        bool rightNow = swapped ? physLeft : physRight;
        bool middleNow = (Win32Interop.GetAsyncKeyState(Win32Interop.VK_MBUTTON) & 0x8000) != 0;

        long nowTicks = Stopwatch.GetTimestamp();
        long dedupWindowTicks = (long)(Stopwatch.Frequency * 0.08);

        if (leftNow && !_prevLeftDown && (nowTicks - Volatile.Read(ref _lastRawButtonTick[0]) > dedupWindowTicks))
            _events.Enqueue(new MouseInputEvent("mouse_down", "left", 0));

        if (rightNow && !_prevRightDown && (nowTicks - Volatile.Read(ref _lastRawButtonTick[1]) > dedupWindowTicks))
            _events.Enqueue(new MouseInputEvent("mouse_down", "right", 0));

        if (middleNow && !_prevMiddleDown && (nowTicks - Volatile.Read(ref _lastRawButtonTick[2]) > dedupWindowTicks))
            _events.Enqueue(new MouseInputEvent("mouse_down", "middle", 0));

        _prevLeftDown = leftNow;
        _prevRightDown = rightNow;
        _prevMiddleDown = middleNow;
        leftHeld = leftNow;
        return leftNow || rightNow || middleNow;
    }

    public void PumpPendingMessages()
    {
        while (Win32Interop.PeekMessageW(out var msg, _hwnd, 0, 0, Win32Interop.PM_REMOVE))
        {
            Win32Interop.TranslateMessage(ref msg);
            Win32Interop.DispatchMessageW(ref msg);
        }
    }

    public void RunMessageLoop()
    {
        while (Win32Interop.GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            Win32Interop.TranslateMessage(ref msg);
            Win32Interop.DispatchMessageW(ref msg);
        }
    }

    private void CreateMessageWindow()
    {
        _className = "MyCursorPet_InputSink_" + Guid.NewGuid().ToString("N");
        _wndProcDelegate = WndProc;
        IntPtr hInstance = Win32Interop.GetModuleHandleW(null);

        var wc = new Win32Interop.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<Win32Interop.WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
            hInstance = hInstance,
            lpszClassName = _className
        };

        if (Win32Interop.RegisterClassExW(ref wc) == 0)
            return;

        _hwnd = Win32Interop.CreateWindowExW(
            Win32Interop.WS_EX_TOOLWINDOW | Win32Interop.WS_EX_NOACTIVATE,
            _className,
            "MyCursorPet_InputSink",
            Win32Interop.WS_POPUP,
            0, 0, 0, 0,
            IntPtr.Zero,
            IntPtr.Zero,
            hInstance,
            IntPtr.Zero);
    }

    private void RegisterRawMouseInput()
    {
        var devices = new Win32Interop.RAWINPUTDEVICE[]
        {
            new()
            {
                usUsagePage = Win32Interop.HID_USAGE_PAGE_GENERIC,
                usUsage = Win32Interop.HID_USAGE_GENERIC_MOUSE,
                dwFlags = Win32Interop.RIDEV_INPUTSINK,
                hwndTarget = _hwnd
            }
        };

        _rawInputRegistered = Win32Interop.RegisterRawInputDevices(
            devices,
            (uint)devices.Length,
            (uint)Marshal.SizeOf<Win32Interop.RAWINPUTDEVICE>());
    }

    private void RegisterEmergencyHotkey()
    {
        _hotkeyRegistered = Win32Interop.RegisterHotKey(
            _hwnd,
            EmergencyHotkeyId,
            Win32Interop.MOD_CONTROL | Win32Interop.MOD_ALT | Win32Interop.MOD_SHIFT | Win32Interop.MOD_NOREPEAT,
            Win32Interop.VK_P);
    }

    private void RegisterQuickPanelHotkey()
    {
        _quickPanelHotkeyRegistered = Win32Interop.RegisterHotKey(
            _hwnd,
            QuickPanelHotkeyId,
            Win32Interop.MOD_ALT | Win32Interop.MOD_NOREPEAT,
            Win32Interop.VK_P);
    }

    private unsafe IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == Win32Interop.WM_INPUT)
        {
            ProcessRawInput(lParam);
            return Win32Interop.DefWindowProcW(hWnd, msg, wParam, lParam);
        }

        if (msg == Win32Interop.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (id == EmergencyHotkeyId)
            {
                EmergencyHotkeyPressed?.Invoke();
                return IntPtr.Zero;
            }
            if (id == QuickPanelHotkeyId)
            {
                QuickPanelHotkeyPressed?.Invoke();
                return IntPtr.Zero;
            }
        }

        if (msg == Win32Interop.WM_TRAYICON)
        {
            uint mouseMsg = (uint)(lParam.ToInt64() & 0xFFFF);
            if (mouseMsg == Win32Interop.WM_RBUTTONUP || mouseMsg == Win32Interop.WM_CONTEXTMENU)
                TrayRightClick?.Invoke();
            else if (mouseMsg == Win32Interop.WM_LBUTTONUP)
                TrayLeftClick?.Invoke();
            return IntPtr.Zero;
        }

        if (_taskbarCreatedMsg != 0 && msg == _taskbarCreatedMsg)
        {
            TaskbarRecreated?.Invoke();
            return IntPtr.Zero;
        }

        if (msg == Win32Interop.WM_CLOSE)
        {
            CloseRequested?.Invoke();
            return IntPtr.Zero;
        }

        if (msg == Win32Interop.WM_QUERYENDSESSION || msg == Win32Interop.WM_ENDSESSION)
        {
            SessionEnding?.Invoke();
        }

        return Win32Interop.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private unsafe void ProcessRawInput(IntPtr hRawInput)
    {
        uint headerSize = (uint)Marshal.SizeOf<Win32Interop.RAWINPUTHEADER>();
        uint dataSize = 0;
        if (Win32Interop.GetRawInputData(hRawInput, Win32Interop.RID_INPUT, null, ref dataSize, headerSize) != 0 || dataSize == 0)
            return;

        if (dataSize > 512)
            return;

        byte* buffer = stackalloc byte[(int)dataSize];
        if (Win32Interop.GetRawInputData(hRawInput, Win32Interop.RID_INPUT, buffer, ref dataSize, headerSize) != dataSize)
            return;

        var header = Marshal.PtrToStructure<Win32Interop.RAWINPUTHEADER>((IntPtr)buffer);
        if (header.dwType != Win32Interop.RIM_TYPEMOUSE)
            return;

        if (dataSize < headerSize + (uint)Marshal.SizeOf<Win32Interop.RAWMOUSE>())
            return;

        var mouse = Marshal.PtrToStructure<Win32Interop.RAWMOUSE>((IntPtr)(buffer + headerSize));
        ushort flags = mouse.usButtonFlags;
        long nowTicks = Stopwatch.GetTimestamp();
        bool swapped = AreMouseButtonsSwapped();
        ushort primaryFlag = swapped ? Win32Interop.RI_MOUSE_RIGHT_BUTTON_DOWN : Win32Interop.RI_MOUSE_LEFT_BUTTON_DOWN;
        ushort secondaryFlag = swapped ? Win32Interop.RI_MOUSE_LEFT_BUTTON_DOWN : Win32Interop.RI_MOUSE_RIGHT_BUTTON_DOWN;

        if ((flags & primaryFlag) != 0)
        {
            Volatile.Write(ref _lastRawButtonTick[0], nowTicks);
            _events.Enqueue(new MouseInputEvent("mouse_down", "left", 0));
        }
        if ((flags & secondaryFlag) != 0)
        {
            Volatile.Write(ref _lastRawButtonTick[1], nowTicks);
            _events.Enqueue(new MouseInputEvent("mouse_down", "right", 0));
        }
        if ((flags & Win32Interop.RI_MOUSE_MIDDLE_BUTTON_DOWN) != 0)
        {
            Volatile.Write(ref _lastRawButtonTick[2], nowTicks);
            _events.Enqueue(new MouseInputEvent("mouse_down", "middle", 0));
        }
        if ((flags & Win32Interop.RI_MOUSE_WHEEL) != 0)
        {
            short rawWheel = unchecked((short)mouse.usButtonData);
            if (rawWheel != 0)
            {
                double deltaY = -(rawWheel / 120.0) * 60.0;
                _events.Enqueue(new MouseInputEvent("wheel", null, deltaY));
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_hwnd != IntPtr.Zero)
        {
            if (_hotkeyRegistered)
            {
                Win32Interop.UnregisterHotKey(_hwnd, EmergencyHotkeyId);
                _hotkeyRegistered = false;
            }
            if (_quickPanelHotkeyRegistered)
            {
                Win32Interop.UnregisterHotKey(_hwnd, QuickPanelHotkeyId);
                _quickPanelHotkeyRegistered = false;
            }
            if (_rawInputRegistered)
            {
                var remove = new Win32Interop.RAWINPUTDEVICE[]
                {
                    new()
                    {
                        usUsagePage = Win32Interop.HID_USAGE_PAGE_GENERIC,
                        usUsage = Win32Interop.HID_USAGE_GENERIC_MOUSE,
                        dwFlags = Win32Interop.RIDEV_REMOVE,
                        hwndTarget = IntPtr.Zero
                    }
                };
                Win32Interop.RegisterRawInputDevices(remove, 1, (uint)Marshal.SizeOf<Win32Interop.RAWINPUTDEVICE>());
                _rawInputRegistered = false;
            }

            Win32Interop.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }

        if (!string.IsNullOrEmpty(_className))
        {
            Win32Interop.UnregisterClassW(_className, Win32Interop.GetModuleHandleW(null));
            _className = "";
        }
    }
}
