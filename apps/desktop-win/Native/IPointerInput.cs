using MyCursorPet.Core;

namespace MyCursorPet.Native;

/// <summary>The pointer, its buttons and the screens under it: the real ones, or those of a smoke-test script.</summary>
internal interface IPointerInput
{
    bool TryGetPosition(out Win32Interop.POINT pt) => Win32Interop.GetCursorPos(out pt);
    double DpiScaleAt(Win32Interop.POINT pt) => Win32Interop.GetDpiScaleForPoint(pt);
    ToyBounds WorkAreaAt(Win32Interop.POINT pt) => DesktopSense.WorkAreaAt(pt);
    bool PollAsyncButtons(out bool leftHeld);
    bool TryDequeueEvent(out MouseInputEvent ev);
}
