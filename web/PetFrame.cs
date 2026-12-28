using System;
using System.Drawing;
using System.Runtime.InteropServices;

// Counterpart of PetStageRenderer for the hosts outside Windows (web page, macOS app):
// one behaviour step plus one rendered frame per call.
internal static class PetFrame
{
    public static readonly Kitten Kitten = new Kitten();
    static readonly Graphics graphics = new Graphics();
    static readonly double[] result = GC.AllocateArray<double>(7, true);
    static Cat model;
    static int density, side;
    static int[] pixels;

    // Returns the address of: left, top, side, pixel address, drawing commands address, command count, rest level.
    public static nint Render(FrameInput input)
    {
        int want = Math.Max(140, Math.Min(1280, (int)Math.Ceiling(232 * input.unit)));
        if (want != side) { side = want; pixels = GC.AllocateArray<int>(side * side, true); }
        else Array.Clear(pixels);

        Kitten.Step(input);

        int need = input.unit > 1.85 ? 3 : 2;
        if (need != density) { density = need; model = new Cat(need); }
        int left = (int)Math.Round(Kitten.x - side * .5), top = (int)Math.Round(Kitten.y - side * .725);
        graphics.Commands.Clear();
        nint target = Marshal.UnsafeAddrOfPinnedArrayElement(pixels, 0);
        model.DrawDirect(target, side, side, graphics, (float)(Kitten.x - left), (float)(Kitten.y - top),
            (float)input.unit, input.coat, Kitten.pose, input.time);
        result[0] = left; result[1] = top; result[2] = side; result[3] = target;
        result[4] = graphics.Commands.Address; result[5] = graphics.Commands.Count;
        result[6] = Kitten.state == "sleep" ? 2 : Kitten.state == "idle" || Kitten.state == "sit" ? 1 : 0;
        return Marshal.UnsafeAddrOfPinnedArrayElement(result, 0);
    }
}

// Names the shared core expects from a Windows-only file. These hosts never hand the pet a cursor toy.
internal static partial class CursorToys
{
    public const int Default = 0, Laser = 1, Fish = 2, Yarn = 3, Feather = 4, Mouse = 5, Signature = 8,
        Sword = 9, Book = 10, Peach = 11, Carrot = 12;
}
