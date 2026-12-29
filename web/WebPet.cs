using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.JavaScript;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("browser")]

// Browser host of PetFrame.
public static partial class WebPet
{
    // Chiikawa and The Secret Life of Pets belong to other rights holders; a public page must not serve them.
    static readonly int[] excludedGroups = { 1, 2 };

    static int coat = Characters.Solalion;
    static bool started;

    public static void Main() { }

    // Returns "" on success, otherwise the list of keys that can be used.
    [JSExport]
    public static string Select(string key)
    {
        var keys = new List<string>();
        foreach (CharacterSpec spec in Characters.All)
        {
            if (Array.IndexOf(excludedGroups, spec.Group) >= 0) continue;
            if (spec.Key == key) { coat = spec.Id; return ""; }
            keys.Add(spec.Key);
        }
        return string.Join(", ", keys);
    }

    // All coordinates are device pixels relative to the viewport. Returns the address of the PetFrame result.
    [JSExport]
    public static int Frame(double time, double dt, double x, double y, double width, double height,
        double scale, double dpr, int press, double scroll, bool grab)
    {
        nint result = PetFrame.Render(new FrameInput
        {
            time = time, dt = dt, x = x, y = y, width = width, height = height, unit = scale * dpr, dpi = dpr,
            press = press, scroll = (int)scroll, grab = grab, coat = coat, idleToyMode = IdleToys.Any,
            allowSleep = true, reset = !started
        });
        started = true;
        return result.ToInt32();
    }
}

internal static class Locale
{
    public static string LocalizeCallWord(int langId, string raw) { return raw; }
    public static string FontFamilyOf(int langId) { return "Segoe UI"; }
}
