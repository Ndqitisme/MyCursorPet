using System;
using System.Drawing;

// Dedicated 3D PawCursor frame renderer hosted on our VSync overlay loop (or headless --test).
sealed class PetStageRenderer : IDisposable
{
    readonly Kitten kitten = new Kitten();
    readonly DesktopCat.Pose poseBuf = new DesktopCat.Pose();
    Cat model;
    int density;

    public double PetScreenX { get; private set; }
    public double PetScreenY { get; private set; }
    public float PawScreenX { get; private set; }
    public float PawScreenY { get; private set; }
    public double PetSpeed { get { return kitten.path.speed; } }
    public double CalmTime { get { return kitten.CalmTime; } }
    public double StillTime { get { return kitten.StillTime; } }

    public Rectangle RenderFrame(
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
        int idleToyMode,
        int langId,
        int theme,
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
            asideX = input.aside.X,
            asideY = input.aside.Y,
            width = area.Width,
            height = area.Height,
            unit = unit,
            dpi = dpi,
            press = input.press,
            scroll = input.scroll,
            volume = input.volume,
            toy = input.toy,
            idleToyMode = idleToyMode,
            coat = coat,
            grab = input.grab,
            busy = input.busy,
            reset = input.reset,
            fastRest = fastRest,
            toyReaction = input.toyReaction,
            allowSleep = allowSleep,
            typed = input.typed,
            bongoOnType = input.bongoOnType,
            key = input.key,
            keyText = input.keyText,
            keyHeld = input.keyHeld,
            demo = input.demo,
            musicPeak = input.musicPeak,
            wearGlasses = input.wearGlasses,
            sweatDrop = input.sweatDrop,
            customBubble = input.customBubble,
            disabledReactions = input.disabledReactions,
            safeClickClearance = input.safeClickClearance,
            hasTapPoint = input.hasTapPoint,
            tapX = input.tapPoint.X - area.X,
            tapY = input.tapPoint.Y - area.Y,
            leftHeld = input.leftHeld,
            pointerText = input.pointerText,
            pointerPrecise = input.pointerPrecise,
            socialTurn = input.socialTurn,
            socialTilt = input.socialTilt,
            socialSmile = input.socialSmile,
            socialEar = input.socialEar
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
        int oy = (int)Math.Round(kitten.y - side * .725);
        float drawX = (float)(kitten.x - ox);
        float drawY = (float)(kitten.y - oy);

        Rectangle dirty = model.DrawDirect(dibPixels, side, side, bmpGraphics, drawX, drawY, unit, coat, kitten.pose, input.time, showBones, langId, theme, input.look);

        V grip = model.Grip;
        PawScreenX = (float)(area.X + ox + drawX + grip.x * unit);
        PawScreenY = (float)(area.Y + oy + drawY + grip.y * unit);

        poseBuf.origin = new Point(area.X + ox, area.Y + oy);
        poseBuf.state = kitten.state;
        poseBuf.hit = kitten.hit;
        poseBuf.voice = kitten.voice;
        poseBuf.ball = kitten.ball
            ? (PointF?)new PointF(drawX + (float)(grip.x * unit), drawY + (float)((grip.y + 6) * unit))
            : null;
        pose = poseBuf;

        return dirty;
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
