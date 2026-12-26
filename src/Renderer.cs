using System;
using System.Drawing;

// Dedicated 3D PawCursor frame renderer hosted on our VSync overlay loop (or headless --test).
sealed class PetStageRenderer : IDisposable
{
    readonly Kitten kitten = new Kitten();
    Cat model;
    int density;

    public double PetScreenX { get; private set; }
    public double PetScreenY { get; private set; }

    public void RenderFrame(
        IntPtr dibPixels,
        int side,
        Graphics bmpGraphics,
        Rectangle area,
        float scale,
        float dpi,
        float menuShrink,
        int coat,
        bool showBones,
        bool allowSleep,
        bool fastRest,
        DesktopCat.Input input,
        out DesktopCat.Pose pose)
    {
        float unit = scale * dpi * Math.Max(0.5f, Math.Min(1.2f, menuShrink));
        var frame = new FrameInput
        {
            time = input.time,
            dt = input.dt,
            x = input.pointer.X - area.X,
            y = input.pointer.Y - area.Y,
            width = area.Width,
            height = area.Height,
            unit = unit,
            dpi = dpi,
            press = input.press,
            scroll = input.scroll,
            volume = input.volume,
            toy = input.toy,
            grab = input.grab,
            busy = input.busy,
            reset = input.reset,
            fastRest = fastRest,
            toyReaction = input.toyReaction,
            allowSleep = allowSleep,
            demo = input.demo
        };

        kitten.Step(frame);
        PetScreenX = area.X + kitten.x;
        PetScreenY = area.Y + kitten.y;

        int need = unit > 1.85f ? 3 : 2;
        if (model == null || need != density)
        {
            if (model != null) model.Dispose();
            model = new Cat(need);
            density = need;
        }

        int ox = (int)Math.Round(kitten.x - side * .5);
        int oy = (int)Math.Round(kitten.y - side * .7);
        float drawX = (float)(kitten.x - ox);
        float drawY = (float)(kitten.y - oy);

        model.DrawDirect(dibPixels, side, bmpGraphics, drawX, drawY, unit, coat, kitten.pose, input.time, showBones);

        pose = new DesktopCat.Pose
        {
            origin = new Point(area.X + ox, area.Y + oy),
            state = kitten.state,
            hit = kitten.hit,
            voice = kitten.voice
        };

        if (kitten.ball)
        {
            V grip = model.Grip;
            pose.ball = new PointF(drawX + (float)(grip.x * unit), drawY + (float)((grip.y + 6) * unit));
        }
    }

    public void Dispose()
    {
        if (model != null)
        {
            model.Dispose();
            model = null;
        }
    }
}
