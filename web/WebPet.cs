using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("browser")]

// Browser counterpart of PetStageRenderer: one behaviour step plus one rendered frame per call.
public static partial class WebPet
{
    // Chiikawa and The Secret Life of Pets belong to other rights holders; a public page must not serve them.
    static readonly int[] excludedGroups = { 1, 2 };

    static readonly Kitten kitten = new Kitten();
    static readonly Graphics graphics = new Graphics();
    static readonly double[] result = GC.AllocateArray<double>(7, true);
    static Cat model;
    static int density, coat = Characters.Solalion, side;
    static int[] pixels;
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

    // All coordinates are device pixels relative to the viewport. Returns the address of:
    // left, top, side, pixel address, drawing commands address, command count, rest level.
    [JSExport]
    public static int Frame(double time, double dt, double x, double y, double width, double height,
        double scale, double dpr, int press, double scroll, bool grab)
    {
        double unit = scale * dpr;
        int want = Math.Max(140, Math.Min(1280, (int)Math.Ceiling(232 * unit)));
        if (want != side) { side = want; pixels = GC.AllocateArray<int>(side * side, true); }
        else Array.Clear(pixels);

        kitten.Step(new FrameInput
        {
            time = time, dt = dt, x = x, y = y, width = width, height = height, unit = unit, dpi = dpr,
            press = press, scroll = (int)scroll, grab = grab, coat = coat, idleToyMode = IdleToys.Any,
            allowSleep = true, reset = !started
        });
        started = true;

        int need = unit > 1.85 ? 3 : 2;
        if (need != density) { density = need; model = new Cat(need); }
        int left = (int)Math.Round(kitten.x - side * .5), top = (int)Math.Round(kitten.y - side * .725);
        graphics.Commands.Clear();
        IntPtr target = Marshal.UnsafeAddrOfPinnedArrayElement(pixels, 0);
        model.DrawDirect(target, side, side, graphics, (float)(kitten.x - left), (float)(kitten.y - top),
            (float)unit, coat, kitten.pose, time);
        result[0] = left; result[1] = top; result[2] = side; result[3] = target.ToInt32();
        result[4] = graphics.Commands.Address; result[5] = graphics.Commands.Count;
        result[6] = kitten.state == "sleep" ? 2 : kitten.state == "idle" || kitten.state == "sit" ? 1 : 0;
        return Marshal.UnsafeAddrOfPinnedArrayElement(result, 0).ToInt32();
    }
}

// Names the shared core expects from desktop-only files. The page never hands the pet a cursor toy.
internal static class CursorToys
{
    public const int Default = 0, Laser = 1, Fish = 2, Yarn = 3, Feather = 4, Mouse = 5, Signature = 8,
        Sword = 9, Book = 10, Peach = 11, Carrot = 12;
}

internal static class Locale
{
    public static string LocalizeCallWord(int langId, string raw) { return raw; }
}
