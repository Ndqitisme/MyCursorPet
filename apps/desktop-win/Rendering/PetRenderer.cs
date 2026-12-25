using MyCursorPet.Core;
using MyCursorPet.Native;
using MyCursorPet.Skin;

namespace MyCursorPet.Rendering;

/// <summary>
/// Renders premultiplied 32-bit ARGB pet frames directly via native GDI+ Flat API (`gdiplus.dll`).
/// Supports Atlas sprite sheets (with 5-view mirroring), 2.5D Rig evaluation, Phase-0 PNGs,
/// fallback vector bunny, draggable prop, comic speech bubbles, and animated particle effects.
/// </summary>
public sealed unsafe class PetRenderer : IDisposable
{
    private readonly RigEvaluator _rigEvaluator = new();
    private IntPtr _segoeFamily;
    private IntPtr _centerFormat;
    private bool _disposed;

    private string _lastState = PetStateIds.Idle;
    private int _speechLineIndex;
    private double _globalTimeSec;

    public static (int CanvasW, int CanvasH, float AnchorX, float AnchorY) ComputeCanvasMetrics(int displaySizeDip, double dpiScale)
    {
        float petPx = Math.Max(32f, (float)(displaySizeDip * dpiScale));
        int canvasW = Math.Max(112, (int)Math.Ceiling(petPx * 2.4f));
        int canvasH = Math.Max(104, (int)Math.Ceiling(petPx * 2.05f));
        if ((canvasW & 1) != 0) canvasW++;
        if ((canvasH & 1) != 0) canvasH++;
        return (canvasW, canvasH, canvasW * 0.5f, canvasH * 0.86f);
    }

    /// <summary>
    /// Computes natural sprite-atlas playback FPS (parity with macOS SkinLoader.resolvePlaybackFps):
    /// sheet animations honor their authored fps; mode="rig" animations authored at 60 FPS for bone
    /// interpolation are paced smoothly across their 4-8 baked atlas keyframes instead of strobing.
    /// </summary>
    public static double ResolvePlaybackFps(string stateId, AnimationSpec? animSpec, int frameCount, bool loop)
    {
        double rawFps = animSpec?.Fps is > 0 ? animSpec.Fps : 12.0;
        if (!string.Equals(animSpec?.Mode, "rig", StringComparison.OrdinalIgnoreCase) || rawFps <= 24.0 || frameCount <= 1)
            return Math.Clamp(rawFps, 1.0, 60.0);

        if (!loop && StateMachine.States.TryGetValue(stateId, out var def) && def.DefaultDurationMs is > 0.0)
            return Math.Max(2.0, frameCount / (def.DefaultDurationMs.Value / 1000.0));

        return stateId switch
        {
            PetStateIds.Idle or PetStateIds.Sit or PetStateIds.LieDown or PetStateIds.Sleep => Math.Min(rawFps, 6.0),
            PetStateIds.Run => Math.Min(rawFps, 15.0),
            _ => Math.Min(rawFps, 12.0)
        };
    }

    /// <summary>Step clock for walk/run/drag_toy: runs faster or slower with the pet's real speed.</summary>
    private double _gaitMs;

    /// <summary>Continuous roll: the state machine restarts its clock and jumps its angle on every wheel event.</summary>
    private double _rollMs;
    private double _rollVisualDeg;
    private double _rollTargetDeg;
    private double _rollLastDeg;

    /// <summary>Pet speed at which each gait plays at its authored fps; 0 = not a gait.</summary>
    private static double GaitRefDipPerSec(string stateId) => stateId switch
    {
        PetStateIds.Walk or PetStateIds.DragToy => 220.0,
        PetStateIds.Run => 900.0,
        _ => 0.0
    };

    public void ResetRig() => _rigEvaluator.Reset();

    private void EnsureTextResources()
    {
        if (_segoeFamily == IntPtr.Zero)
            GdiPlusFlat.GdipCreateFontFamilyFromName("Segoe UI", IntPtr.Zero, out _segoeFamily);
        if (_centerFormat == IntPtr.Zero && GdiPlusFlat.GdipCreateStringFormat(0, 0, out _centerFormat) == 0)
        {
            GdiPlusFlat.GdipSetStringFormatAlign(_centerFormat, GdiPlusFlat.StringAlignmentCenter);
            GdiPlusFlat.GdipSetStringFormatLineAlign(_centerFormat, GdiPlusFlat.StringAlignmentCenter);
            GdiPlusFlat.GdipSetStringFormatTrimming(_centerFormat, GdiPlusFlat.StringTrimmingEllipsisCharacter);
        }
    }

    public void RenderFrame(
        IntPtr gp,
        int canvasW,
        int canvasH,
        LoadedSkin skin,
        StateSnapshot snapshot,
        int displaySizeDip,
        double dpiScale,
        string language,
        double dtMs,
        double velDipX,
        double velDipY,
        ActOutput act = default)
    {
        _globalTimeSec += Math.Max(0.0, dtMs) / 1000.0;

        double gaitRef = GaitRefDipPerSec(snapshot.State);
        if (gaitRef > 0.0)
            _gaitMs += Math.Max(0.0, dtMs) * Math.Clamp(Math.Sqrt(velDipX * velDipX + velDipY * velDipY) / gaitRef, 0.6, 1.7);
        else
            _gaitMs = 0.0;

        if (snapshot.State == PetStateIds.Roll)
        {
            _rollMs += Math.Max(0.0, dtMs);
            // The machine's angle wraps at 360: unwrap it along the wheel's own direction.
            double turned = ((snapshot.RollAngleDeg - _rollLastDeg) % 360.0 + 360.0) % 360.0;
            _rollTargetDeg += snapshot.RollDirection < 0 && turned > 0.0 ? turned - 360.0 : turned;
            _rollLastDeg = snapshot.RollAngleDeg;
            _rollVisualDeg += (_rollTargetDeg - _rollVisualDeg) * (1.0 - Math.Exp(-Math.Max(0.0, dtMs) / 70.0));
            snapshot = snapshot with { StateElapsedMs = _rollMs, RollAngleDeg = _rollVisualDeg };
        }
        else
        {
            _rollMs = 0.0;
            _rollVisualDeg = _rollTargetDeg = _rollLastDeg = snapshot.RollAngleDeg;
        }

        if (snapshot.State == PetStateIds.Idle)
        {
            string facing = PetDirections.TurnTowardViewer(snapshot.Direction, snapshot.StateElapsedMs);
            var (view, flip) = PetDirections.ResolveCanonical(facing);
            snapshot = snapshot with { Direction = facing, CanonicalView = view, FlipX = flip };
        }

        if (snapshot.State != _lastState)
        {
            if (snapshot.Effect == "speech_bubble")
                _speechLineIndex++;
            _lastState = snapshot.State;
        }

        AnimationSpec? actSpec = null;
        if (act.Act is not null && skin.ActDurations.ContainsKey(act.Act))
        {
            actSpec = skin.Manifest.Acts[act.Act];
            string facing = act.Leap is { } l && l.Dx * l.Dx + l.Dy * l.Dy > 16.0
                ? StateMachine.DirectionFromDelta(l.Dx, l.Dy)
                : snapshot.Direction;
            var (view, flip) = PetDirections.ResolveCanonical(actSpec.Directional ? facing : PetDirections.S);
            snapshot = snapshot with
            {
                Direction = actSpec.Directional ? facing : PetDirections.S,
                CanonicalView = view,
                FlipX = flip,
                Effect = actSpec.Effect ?? "none",
                StateElapsedMs = act.ActMs
            };
        }

        // Critical for premultiplied ARGB UpdateLayeredWindow: anti-alias text, NEVER ClearType!
        GdiPlusFlat.GdipSetCompositingMode(gp, GdiPlusFlat.CompositingModeSourceCopy);
        GdiPlusFlat.GdipGraphicsClear(gp, 0);
        GdiPlusFlat.GdipSetCompositingMode(gp, GdiPlusFlat.CompositingModeSourceOver);
        GdiPlusFlat.GdipSetCompositingQuality(gp, GdiPlusFlat.CompositingQualityHighQuality);
        GdiPlusFlat.GdipSetInterpolationMode(gp, GdiPlusFlat.InterpolationModeHighQualityBicubic);
        GdiPlusFlat.GdipSetSmoothingMode(gp, GdiPlusFlat.SmoothingModeAntiAlias);
        GdiPlusFlat.GdipSetPixelOffsetMode(gp, GdiPlusFlat.PixelOffsetModeHighQuality);
        GdiPlusFlat.GdipSetTextRenderingHint(gp, GdiPlusFlat.TextRenderingHintAntiAlias);

        float petPx = Math.Max(32f, (float)(displaySizeDip * dpiScale));
        float anchorX = canvasW * 0.5f;
        float anchorY = canvasH * 0.86f;

        if (snapshot.Effect == "dust" && !snapshot.ReducedMotion)
            DrawDustEffect(gp, anchorX, anchorY, petPx, snapshot.FlipX);

        if (actSpec is not null && act.Leap is { } air)
        {
            DrawGroundShadow(gp, anchorX, anchorY, petPx);   // the clip has none: the pet leaves the ground
            anchorY -= (float)(air.Lift * dpiScale);
        }

        GdiPlusFlat.GdipSaveGraphics(gp, out uint charSave);
        try
        {
            if (actSpec is not null &&
                DrawFromAtlas(gp, skin.ActsAtlas!, skin.ActsBitmap!, skin.ActsImageScale, act.Act!, actSpec, snapshot, anchorX, anchorY, petPx))
            {
                // drawn
            }
            else if (!DrawPetBody(gp, skin, snapshot, anchorX, anchorY, petPx, dtMs, velDipX, velDipY))
                DrawVectorFallbackBunny(gp, snapshot, anchorX, anchorY, petPx);
        }
        finally
        {
            GdiPlusFlat.GdipRestoreGraphics(gp, charSave);
        }

        if (snapshot.State == PetStateIds.DragToy && skin.PropBitmap is not null &&
            skin.Atlas?.Frames.ContainsKey(PetStateIds.DragToy) != true)   // atlas frames already hold the toy
            DrawDraggedProp(gp, skin, anchorX, anchorY, petPx, snapshot.FlipX, snapshot.ReducedMotion);

        switch (snapshot.Effect)
        {
            case "speech_bubble":
                DrawSpeechBubble(gp, canvasW, anchorX, anchorY - petPx * 0.86f, dpiScale, skin, snapshot.State, language);
                break;
            case "zzz":
                DrawZzzEffect(gp, anchorX, anchorY - petPx * 0.72f, petPx, dpiScale, snapshot.ReducedMotion);
                break;
            case "hearts":
                DrawHeartsEffect(gp, anchorX, anchorY - petPx * 0.80f, petPx, snapshot.StateElapsedMs, snapshot.ReducedMotion);
                break;
            case "stars":
                DrawDizzyStarsEffect(gp, anchorX, anchorY - petPx * 0.88f, petPx, snapshot.StateElapsedMs, snapshot.ReducedMotion);
                break;
            case "impact_left":
                DrawImpactEffect(gp, anchorX - petPx * 0.42f, anchorY - petPx * 0.45f, petPx * 0.32f, snapshot.StateElapsedMs);
                break;
            case "impact_right":
                DrawImpactEffect(gp, anchorX + petPx * 0.42f, anchorY - petPx * 0.45f, petPx * 0.32f, snapshot.StateElapsedMs);
                break;
            case "impact_both":
                DrawImpactEffect(gp, anchorX - petPx * 0.45f, anchorY - petPx * 0.48f, petPx * 0.34f, snapshot.StateElapsedMs);
                DrawImpactEffect(gp, anchorX + petPx * 0.45f, anchorY - petPx * 0.48f, petPx * 0.34f, snapshot.StateElapsedMs);
                break;
            case "sweat":
                DrawSweatEffect(gp, anchorX + petPx * 0.34f, anchorY - petPx * 0.78f, petPx, snapshot.ReducedMotion);
                break;
        }
    }

    private bool DrawPetBody(
        IntPtr gp,
        LoadedSkin skin,
        StateSnapshot snapshot,
        float anchorX,
        float anchorY,
        float petPx,
        double dtMs,
        double velDipX,
        double velDipY)
    {
        skin.Manifest.Animations.TryGetValue(snapshot.State, out var animSpec);

        // Mode 1: Pre-baked Atlas sprite sheet when state exists in atlas.json
        if (skin.Atlas is not null && skin.AtlasBitmap is not null &&
            skin.Atlas.Frames.ContainsKey(snapshot.State))
        {
            if (DrawFromAtlas(gp, skin.Atlas, skin.AtlasBitmap, skin.AtlasImageScale, snapshot.State, animSpec, snapshot, anchorX, anchorY, petPx))
                return true;
        }

        // Mode 2: 2.5D Rig renderer
        if (skin.Rig is not null && skin.RigImages.Count > 0)
        {
            if (_rigEvaluator.DrawRig(
                gp, skin, snapshot.State, snapshot.CanonicalView, snapshot.Expression,
                snapshot.StateElapsedMs, dtMs, velDipX, velDipY,
                anchorX, anchorY, petPx, snapshot.FlipX, snapshot.ReducedMotion))
                return true;
        }

        // Mode 3: Atlas idle fallback
        if (skin.Atlas is not null && skin.AtlasBitmap is not null)
        {
            if (DrawFromAtlas(gp, skin.Atlas, skin.AtlasBitmap, skin.AtlasImageScale, PetStateIds.Idle, animSpec, snapshot, anchorX, anchorY, petPx))
                return true;
        }

        // Mode 4: Phase 0 processed PNG fallback
        if (skin.Phase0Bitmaps.Count > 0)
            return DrawPhase0Sprite(gp, skin, snapshot, anchorX, anchorY, petPx);

        return false;
    }

    private bool DrawFromAtlas(
        IntPtr gp,
        SkinAtlas atlas,
        PArgbImage atlasBmp,
        double imgScale,
        string clipId,
        AnimationSpec? animSpec,
        StateSnapshot snapshot,
        float anchorX,
        float anchorY,
        float petPx)
    {
        if (!atlas.Frames.TryGetValue(clipId, out var dirMap) || dirMap.Count == 0)
            return false;

        List<AtlasFrameRect>? seq = null;
        bool shouldFlipX = false;

        if (dirMap.TryGetValue(snapshot.Direction, out var exactSeq) && exactSeq.Count > 0)
        {
            seq = exactSeq;
            shouldFlipX = false;
        }
        else if (animSpec?.MirrorMap is not null &&
                 animSpec.MirrorMap.TryGetValue(snapshot.Direction, out var mirroredSource) &&
                 dirMap.TryGetValue(mirroredSource, out var mirSeq) && mirSeq.Count > 0)
        {
            seq = mirSeq;
            shouldFlipX = true;
        }
        else if (dirMap.TryGetValue(snapshot.CanonicalView, out var canonSeq) && canonSeq.Count > 0)
        {
            seq = canonSeq;
            shouldFlipX = snapshot.FlipX;
        }
        else if (dirMap.TryGetValue(PetDirections.S, out var sSeq) && sSeq.Count > 0)
        {
            seq = sSeq;
            shouldFlipX = snapshot.FlipX && (animSpec?.Directional ?? false);
        }
        else
        {
            foreach (var v in dirMap.Values)
            {
                if (v.Count > 0) { seq = v; break; }
            }
            shouldFlipX = snapshot.FlipX;
        }

        if (seq is null || seq.Count == 0)
            return false;

        int frameIdx = 0;
        if (!snapshot.ReducedMotion && seq.Count > 1)
        {
            bool loop = animSpec?.Loop ?? (StateMachine.States.TryGetValue(clipId, out var def) ? def.Loop : true);
            double fps = ResolvePlaybackFps(clipId, animSpec, seq.Count, loop);
            double clockMs = GaitRefDipPerSec(clipId) > 0.0 ? _gaitMs : snapshot.StateElapsedMs;
            int rawIdx = (int)Math.Floor(clockMs * fps / 1000.0);
            frameIdx = loop ? (rawIdx % seq.Count) : Math.Clamp(rawIdx, 0, seq.Count - 1);
            if (frameIdx < 0) frameIdx = 0;
        }

        var frame = seq[frameIdx];
        float srcX = (float)(frame.X * imgScale);
        float srcY = (float)(frame.Y * imgScale);
        float srcW = Math.Max(1f, (float)(frame.W * imgScale));
        float srcH = Math.Max(1f, (float)(frame.H * imgScale));

        float logicalFrameW = frame.SourceW ?? atlas.FrameWidth;
        float logicalFrameH = frame.SourceH ?? atlas.FrameHeight;
        float drawScale = petPx / Math.Max(1f, Math.Max(logicalFrameW, logicalFrameH));

        float drawW = frame.W * drawScale;
        float drawH = frame.H * drawScale;
        float offX = (frame.OffsetX ?? 0) * drawScale;
        float offY = (frame.OffsetY ?? 0) * drawScale;
        float aX = (float)frame.AnchorX * drawScale;
        float aY = (float)frame.AnchorY * drawScale;

        GdiPlusFlat.GdipSaveGraphics(gp, out uint saved);
        try
        {
            GdiPlusFlat.GdipTranslateWorldTransform(gp, anchorX, anchorY, GdiPlusFlat.MatrixOrderPrepend);
            if (clipId == PetStateIds.Roll && !snapshot.ReducedMotion)
            {
                // Spin around the middle of the drawn ball; untrimmed frames use the usual body height.
                float spinX = frame.OffsetX is null ? 0f : (offX - aX + drawW * 0.5f) * (shouldFlipX ? -1f : 1f);
                float spinY = frame.OffsetY is null ? -petPx * 0.42f : offY - aY + drawH * 0.5f;
                GdiPlusFlat.GdipTranslateWorldTransform(gp, spinX, spinY, GdiPlusFlat.MatrixOrderPrepend);
                GdiPlusFlat.GdipRotateWorldTransform(gp, (float)snapshot.RollAngleDeg, GdiPlusFlat.MatrixOrderPrepend);
                GdiPlusFlat.GdipTranslateWorldTransform(gp, -spinX, -spinY, GdiPlusFlat.MatrixOrderPrepend);
            }
            if (shouldFlipX)
                GdiPlusFlat.GdipScaleWorldTransform(gp, -1f, 1f, GdiPlusFlat.MatrixOrderPrepend);

            GdiPlusFlat.GdipDrawImageRectRect(
                gp,
                atlasBmp.NativeBitmap,
                offX - aX, offY - aY, drawW, drawH,
                srcX, srcY, srcW, srcH,
                GdiPlusFlat.UnitPixel,
                IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            return true;
        }
        finally
        {
            GdiPlusFlat.GdipRestoreGraphics(gp, saved);
        }
    }

    private static void DrawGroundShadow(IntPtr gp, float x, float y, float petPx)
    {
        for (int ring = 3; ring >= 1; ring--)
        {
            float rx = petPx * 0.21f * (0.55f + ring * 0.15f);
            float ry = rx * 0.26f;
            if (GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(13, 15, 23, 42), out IntPtr brush) != 0) return;
            GdiPlusFlat.GdipFillEllipse(gp, brush, x - rx, y - ry, rx * 2f, ry * 2f);
            GdiPlusFlat.GdipDeleteBrush(brush);
        }
    }

    private bool DrawPhase0Sprite(
        IntPtr gp,
        LoadedSkin skin,
        StateSnapshot snapshot,
        float anchorX,
        float anchorY,
        float petPx)
    {
        string key = snapshot.State switch
        {
            PetStateIds.Loading => "loading_dumbbell",
            PetStateIds.LeftPaw or PetStateIds.RightPaw or PetStateIds.BothPaws or PetStateIds.Voice or PetStateIds.SpinFall => "rage_left_paw",
            _ => "master_idle"
        };

        if (!skin.Phase0Bitmaps.TryGetValue(key, out var bmp) &&
            !skin.Phase0Bitmaps.TryGetValue("master_idle", out bmp))
        {
            foreach (var v in skin.Phase0Bitmaps.Values) { bmp = v; break; }
        }
        if (bmp is null) return false;

        float sx = 1f, sy = 1f, yHop = 0f, rotDeg = 0f;
        if (!snapshot.ReducedMotion)
        {
            double t = _globalTimeSec;
            switch (snapshot.State)
            {
                case PetStateIds.Idle:
                    sy = 1f + (float)(Math.Sin(t * 3.5) * 0.03);
                    sx = 1f - (float)(Math.Sin(t * 3.5) * 0.02);
                    break;
                case PetStateIds.Walk:
                    double wPhase = Math.Abs(Math.Sin(t * 11.0));
                    yHop = (float)(-wPhase * petPx * 0.14f);
                    sy = 0.94f + (float)(wPhase * 0.12);
                    sx = 1.06f - (float)(wPhase * 0.08);
                    rotDeg = (float)(Math.Sin(t * 11.0) * 6.0);
                    break;
                case PetStateIds.Run:
                    double rPhase = Math.Abs(Math.Sin(t * 17.0));
                    yHop = (float)(-rPhase * petPx * 0.22f);
                    sy = 0.90f + (float)(rPhase * 0.16);
                    sx = 1.10f - (float)(rPhase * 0.12);
                    rotDeg = -10f;
                    break;
                case PetStateIds.Sit: sy = 0.92f; sx = 1.07f; break;
                case PetStateIds.LieDown:
                case PetStateIds.Sleep:
                    sy = 0.78f + (float)(Math.Sin(t * 2.0) * 0.03);
                    sx = 1.16f;
                    break;
                case PetStateIds.WakeUp: yHop = -petPx * 0.18f; sy = 1.12f; sx = 0.92f; break;
                case PetStateIds.Stretch: sy = 1.14f; sx = 0.88f; break;
                case PetStateIds.LeftPaw:
                case PetStateIds.RightPaw:
                case PetStateIds.BothPaws:
                    double p = Math.Sin(Math.Min(1.0, snapshot.StateElapsedMs / 350.0) * Math.PI);
                    sx = 1f + (float)(p * 0.12);
                    sy = 1f - (float)(p * 0.08);
                    rotDeg = snapshot.State == PetStateIds.RightPaw ? 12f : -12f;
                    break;
                case PetStateIds.PurrTurn:
                    rotDeg = (float)(Math.Sin(t * 14.0) * 14.0);
                    yHop = (float)(-Math.Abs(Math.Sin(t * 10.0)) * petPx * 0.1f);
                    break;
                case PetStateIds.SpinFall:
                    rotDeg = (float)((snapshot.StateElapsedMs / 1400.0) * 720.0);
                    break;
                case PetStateIds.Loading:
                    yHop = (float)(-Math.Abs(Math.Sin(t * 8.0)) * petPx * 0.08f);
                    break;
                case PetStateIds.Voice:
                    sx = 1.08f; sy = 1.08f;
                    rotDeg = (float)(Math.Sin(t * 32.0) * 5.0);
                    break;
            }
        }

        GdiPlusFlat.GdipSaveGraphics(gp, out uint saved);
        try
        {
            GdiPlusFlat.GdipTranslateWorldTransform(gp, anchorX, anchorY + yHop, GdiPlusFlat.MatrixOrderPrepend);
            if (snapshot.FlipX)
                GdiPlusFlat.GdipScaleWorldTransform(gp, -1f, 1f, GdiPlusFlat.MatrixOrderPrepend);
            GdiPlusFlat.GdipRotateWorldTransform(gp, rotDeg, GdiPlusFlat.MatrixOrderPrepend);
            GdiPlusFlat.GdipScaleWorldTransform(gp, sx, sy, GdiPlusFlat.MatrixOrderPrepend);
            GdiPlusFlat.GdipDrawImageRect(gp, bmp.NativeBitmap, -petPx * 0.5f, -petPx * (224f / 256f), petPx, petPx);
            return true;
        }
        finally
        {
            GdiPlusFlat.GdipRestoreGraphics(gp, saved);
        }
    }

    private static void DrawVectorFallbackBunny(IntPtr gp, StateSnapshot snapshot, float anchorX, float anchorY, float petPx)
    {
        GdiPlusFlat.GdipSaveGraphics(gp, out uint saved);
        try
        {
            GdiPlusFlat.GdipTranslateWorldTransform(gp, anchorX, anchorY, GdiPlusFlat.MatrixOrderPrepend);
            if (snapshot.FlipX)
                GdiPlusFlat.GdipScaleWorldTransform(gp, -1f, 1f, GdiPlusFlat.MatrixOrderPrepend);

            float r = petPx * 0.34f;
            float cx = 0f;
            float cy = -r * 1.15f;

            FillEllipseColor(gp, GdiPlusFlat.Argb(44, 15, 23, 42), -r * 0.95f, -r * 0.22f, r * 1.9f, r * 0.44f);

            GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(255, 255, 255, 255), Math.Max(3f, petPx * 0.07f), GdiPlusFlat.UnitPixel, out IntPtr outerPen);
            GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(255, 42, 48, 60), Math.Max(1.5f, petPx * 0.03f), GdiPlusFlat.UnitPixel, out IntPtr innerPen);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(255, 250, 251, 253), out IntPtr furBrush);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(255, 249, 168, 212), out IntPtr pinkBrush);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(255, 30, 58, 95), out IntPtr eyeBrush);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(255, 255, 255, 255), out IntPtr whiteBrush);
            try
            {
                float eLx = cx - r * 0.58f, eLy = cy - r * 1.75f, eW = r * 0.44f, eH = r * 1.1f;
                float eRx = cx + r * 0.14f;
                float bX = cx - r, bY = cy - r, bD = r * 2f;

                GdiPlusFlat.GdipDrawEllipse(gp, outerPen, eLx, eLy, eW, eH);
                GdiPlusFlat.GdipDrawEllipse(gp, outerPen, eRx, eLy, eW, eH);
                GdiPlusFlat.GdipDrawEllipse(gp, outerPen, bX, bY, bD, bD);

                GdiPlusFlat.GdipFillEllipse(gp, furBrush, eLx, eLy, eW, eH);
                GdiPlusFlat.GdipFillEllipse(gp, furBrush, eRx, eLy, eW, eH);
                GdiPlusFlat.GdipFillEllipse(gp, pinkBrush, eLx + r * 0.10f, eLy + r * 0.18f, eW - r * 0.20f, eH - r * 0.34f);
                GdiPlusFlat.GdipFillEllipse(gp, pinkBrush, eRx + r * 0.10f, eLy + r * 0.18f, eW - r * 0.20f, eH - r * 0.34f);
                GdiPlusFlat.GdipDrawEllipse(gp, innerPen, eLx, eLy, eW, eH);
                GdiPlusFlat.GdipDrawEllipse(gp, innerPen, eRx, eLy, eW, eH);

                GdiPlusFlat.GdipFillEllipse(gp, furBrush, bX, bY, bD, bD);
                GdiPlusFlat.GdipDrawEllipse(gp, innerPen, bX, bY, bD, bD);

                float eyeY = cy - r * 0.18f;
                float eyeS = r * 0.34f;
                GdiPlusFlat.GdipFillEllipse(gp, eyeBrush, cx - r * 0.50f, eyeY, eyeS, eyeS);
                GdiPlusFlat.GdipFillEllipse(gp, eyeBrush, cx + r * 0.16f, eyeY, eyeS, eyeS);
                GdiPlusFlat.GdipFillEllipse(gp, whiteBrush, cx - r * 0.42f, eyeY + eyeS * 0.15f, eyeS * 0.35f, eyeS * 0.35f);
                GdiPlusFlat.GdipFillEllipse(gp, whiteBrush, cx + r * 0.24f, eyeY + eyeS * 0.15f, eyeS * 0.35f, eyeS * 0.35f);
                GdiPlusFlat.GdipFillEllipse(gp, pinkBrush, cx - r * 0.12f, cy + r * 0.16f, r * 0.24f, r * 0.16f);
            }
            finally
            {
                if (outerPen != IntPtr.Zero) GdiPlusFlat.GdipDeletePen(outerPen);
                if (innerPen != IntPtr.Zero) GdiPlusFlat.GdipDeletePen(innerPen);
                if (furBrush != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(furBrush);
                if (pinkBrush != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(pinkBrush);
                if (eyeBrush != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(eyeBrush);
                if (whiteBrush != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(whiteBrush);
            }
        }
        finally
        {
            GdiPlusFlat.GdipRestoreGraphics(gp, saved);
        }
    }

    private void DrawDraggedProp(IntPtr gp, LoadedSkin skin, float anchorX, float anchorY, float petPx, bool flipX, bool reducedMotion)
    {
        float propPx = petPx * 0.56f;
        float bob = reducedMotion ? 0f : (float)(Math.Sin(_globalTimeSec * 12.0) * petPx * 0.05f);
        float px = anchorX + (flipX ? petPx * 0.42f : -petPx * 0.42f);
        float py = anchorY - petPx * 0.30f + bob;
        GdiPlusFlat.GdipDrawImageRect(gp, skin.PropBitmap!.NativeBitmap, px - propPx * 0.5f, py - propPx * 0.5f, propPx, propPx);
    }

    private void DrawSpeechBubble(
        IntPtr gp,
        int canvasW,
        float cx,
        float bottomY,
        double dpiScale,
        LoadedSkin skin,
        string stateId,
        string language)
    {
        EnsureTextResources();
        if (_segoeFamily == IntPtr.Zero) return;

        IReadOnlyList<string> lines = Array.Empty<string>();
        if (skin.Manifest.StateSpeechLines is not null &&
            skin.Manifest.StateSpeechLines.TryGetValue(stateId, out var stateLines))
            lines = stateLines.Resolve(language);
        if (lines.Count == 0)
            lines = skin.Manifest.SpeechLines.Resolve(language);

        string text = lines.Count > 0
            ? lines[_speechLineIndex % lines.Count]
            : (language == "vi" ? "XÙ BÔNG ĐÂY!" : "FLUFFY!");

        float fontPx = Math.Max(10f, (float)(10.5 * dpiScale));
        if (GdiPlusFlat.GdipCreateFont(_segoeFamily, fontPx, GdiPlusFlat.FontStyleBold, GdiPlusFlat.UnitPixel, out IntPtr font) != 0)
            return;

        IntPtr path = IntPtr.Zero;
        IntPtr fill = IntPtr.Zero;
        IntPtr border = IntPtr.Zero;
        IntPtr textBrush = IntPtr.Zero;
        try
        {
            var measureLayout = new GdiPlusFlat.RectF(0, 0, canvasW - 12f, 80f);
            GdiPlusFlat.GdipMeasureString(gp, text, text.Length, font, ref measureLayout, _centerFormat, out var bbox, out _, out _);

            float padX = (float)(9.0 * dpiScale);
            float padY = (float)(4.0 * dpiScale);
            float bh = bbox.Height + padY * 2f;
            float bw = Math.Min(canvasW - 8f, Math.Max(bbox.Width + padX * 2f, (float)(28.0 * dpiScale)));   // room for the tail under a one-letter line
            float bx = Math.Clamp(cx - bw * 0.5f, 4f, Math.Max(4f, canvasW - bw - 4f));
            float by = Math.Max(4f, bottomY - bh - (float)(6.0 * dpiScale));
            float radius = Math.Min(bh * 0.45f, (float)(9.0 * dpiScale));

            path = CreateRoundedRectPath(bx, by, bw, bh, radius);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(248, 255, 255, 255), out fill);
            GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(255, 42, 48, 60), Math.Max(1.5f, (float)(1.8 * dpiScale)), GdiPlusFlat.UnitPixel, out border);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(255, 24, 30, 40), out textBrush);

            GdiPlusFlat.GdipFillPath(gp, fill, path);
            GdiPlusFlat.GdipDrawPath(gp, border, path);

            float tailX = Math.Clamp(cx, bx + radius + 4f, bx + bw - radius - 4f);
            float tailSize = (float)(5.5 * dpiScale);
            GdiPlusFlat.PointF* tail = stackalloc GdiPlusFlat.PointF[3];
            tail[0] = new(tailX - tailSize * 0.6f, by + bh - 1f);
            tail[1] = new(tailX + tailSize * 0.6f, by + bh - 1f);
            tail[2] = new(tailX, by + bh + tailSize);
            GdiPlusFlat.GdipFillPolygon(gp, fill, tail, 3, GdiPlusFlat.FillModeAlternate);
            GdiPlusFlat.GdipDrawLine(gp, border, tail[0].X, tail[0].Y, tail[2].X, tail[2].Y);
            GdiPlusFlat.GdipDrawLine(gp, border, tail[1].X, tail[1].Y, tail[2].X, tail[2].Y);

            var textRect = new GdiPlusFlat.RectF(bx, by + padY * 0.55f, bw, bh - padY);
            GdiPlusFlat.GdipDrawString(gp, text, text.Length, font, ref textRect, _centerFormat, textBrush);
        }
        finally
        {
            if (path != IntPtr.Zero) GdiPlusFlat.GdipDeletePath(path);
            if (fill != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(fill);
            if (border != IntPtr.Zero) GdiPlusFlat.GdipDeletePen(border);
            if (textBrush != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(textBrush);
            GdiPlusFlat.GdipDeleteFont(font);
        }
    }

    private void DrawZzzEffect(IntPtr gp, float baseX, float baseY, float petPx, double dpiScale, bool reducedMotion)
    {
        EnsureTextResources();
        if (_segoeFamily == IntPtr.Zero) return;

        double t = reducedMotion ? 0.4 : _globalTimeSec;
        for (int i = 0; i < 3; i++)
        {
            double phase = (t * 0.55 + i * 0.33) % 1.0;
            float x = baseX + petPx * 0.25f + (float)(phase * petPx * 0.35 + Math.Sin(phase * 6.0) * 3.0);
            float y = baseY - (float)(phase * petPx * 0.55);
            int alpha = (int)Math.Clamp(Math.Sin(phase * Math.PI) * 240.0, 0, 240);
            float size = (float)((9.0 + i * 2.0) * dpiScale);
            if (GdiPlusFlat.GdipCreateFont(_segoeFamily, size, GdiPlusFlat.FontStyleBold, GdiPlusFlat.UnitPixel, out IntPtr font) != 0)
                continue;
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(alpha, 255, 255, 255), out IntPtr outline);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(alpha, 79, 126, 232), out IntPtr brush);
            try
            {
                string glyph = i == 2 ? "Z" : "z";
                var rOut = new GdiPlusFlat.RectF(x + 1f, y + 1f, size * 2f, size * 2f);
                var rIn = new GdiPlusFlat.RectF(x, y, size * 2f, size * 2f);
                GdiPlusFlat.GdipDrawString(gp, glyph, 1, font, ref rOut, IntPtr.Zero, outline);
                GdiPlusFlat.GdipDrawString(gp, glyph, 1, font, ref rIn, IntPtr.Zero, brush);
            }
            finally
            {
                if (outline != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(outline);
                if (brush != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(brush);
                GdiPlusFlat.GdipDeleteFont(font);
            }
        }
    }

    private void DrawHeartsEffect(IntPtr gp, float cx, float baseY, float petPx, double elapsedMs, bool reducedMotion)
    {
        double t = reducedMotion ? 0.4 : (elapsedMs / 1100.0);
        (int R, int G, int B)[] palette = [(244, 114, 182), (245, 183, 49), (251, 113, 133)];

        for (int i = 0; i < 3; i++)
        {
            double phase = (t + i * 0.22) % 1.0;
            float hx = cx + (i - 1) * petPx * 0.28f + (float)(Math.Sin(phase * 6.28) * petPx * 0.08);
            float hy = baseY - (float)(phase * petPx * 0.48);
            int alpha = (int)Math.Clamp(Math.Sin(phase * Math.PI) * 245.0, 0, 245);
            float hs = petPx * (0.14f + i * 0.02f);
            float r = hs * 0.5f;

            GdiPlusFlat.GdipCreatePath(GdiPlusFlat.FillModeAlternate, out IntPtr path);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(alpha, palette[i].R, palette[i].G, palette[i].B), out IntPtr brush);
            GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(alpha, 255, 255, 255), 1.3f, GdiPlusFlat.UnitPixel, out IntPtr pen);
            try
            {
                GdiPlusFlat.GdipAddPathBezier(path, hx, hy + r * 0.9f, hx - r * 1.4f, hy + r * 0.1f, hx - r * 1.1f, hy - r * 1.0f, hx, hy - r * 0.25f);
                GdiPlusFlat.GdipAddPathBezier(path, hx, hy - r * 0.25f, hx + r * 1.1f, hy - r * 1.0f, hx + r * 1.4f, hy + r * 0.1f, hx, hy + r * 0.9f);
                GdiPlusFlat.GdipClosePathFigure(path);
                GdiPlusFlat.GdipFillPath(gp, brush, path);
                GdiPlusFlat.GdipDrawPath(gp, pen, path);
            }
            finally
            {
                if (path != IntPtr.Zero) GdiPlusFlat.GdipDeletePath(path);
                if (brush != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(brush);
                if (pen != IntPtr.Zero) GdiPlusFlat.GdipDeletePen(pen);
            }
        }
    }

    private void DrawDizzyStarsEffect(IntPtr gp, float cx, float cy, float petPx, double elapsedMs, bool reducedMotion)
    {
        double angleOffset = reducedMotion ? 0.0 : (elapsedMs / 1000.0) * 5.2;
        float rx = petPx * 0.44f;
        float ry = petPx * 0.14f;

        GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(245, 250, 204, 21), out IntPtr fill);
        GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(240, 42, 48, 60), 1.2f, GdiPlusFlat.UnitPixel, out IntPtr pen);
        try
        {
            GdiPlusFlat.PointF* pts = stackalloc GdiPlusFlat.PointF[8];
            for (int i = 0; i < 4; i++)
            {
                double a = angleOffset + i * (Math.PI * 0.5);
                float sx = cx + (float)(Math.Cos(a) * rx);
                float sy = cy + (float)(Math.Sin(a) * ry);
                float r = petPx * (0.09f + (float)(Math.Sin(a) * 0.025));
                float inner = r * 0.36f;

                pts[0] = new(sx, sy - r);
                pts[1] = new(sx + inner, sy - inner);
                pts[2] = new(sx + r, sy);
                pts[3] = new(sx + inner, sy + inner);
                pts[4] = new(sx, sy + r);
                pts[5] = new(sx - inner, sy + inner);
                pts[6] = new(sx - r, sy);
                pts[7] = new(sx - inner, sy - inner);

                GdiPlusFlat.GdipFillPolygon(gp, fill, pts, 8, GdiPlusFlat.FillModeAlternate);
                GdiPlusFlat.GdipDrawPolygon(gp, pen, pts, 8);
            }
        }
        finally
        {
            if (fill != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(fill);
            if (pen != IntPtr.Zero) GdiPlusFlat.GdipDeletePen(pen);
        }
    }

    private static void DrawImpactEffect(IntPtr gp, float cx, float cy, float radius, double elapsedMs)
    {
        double progress = Math.Clamp(elapsedMs / 350.0, 0.0, 1.0);
        int alpha = (int)Math.Clamp((1.0 - progress) * 235.0, 0, 235);
        if (alpha <= 5) return;

        float r = radius * (0.5f + (float)progress * 0.7f);
        if (GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(alpha, 249, 115, 22), 2.2f, GdiPlusFlat.UnitPixel, out IntPtr pen) != 0)
            return;
        try
        {
            GdiPlusFlat.GdipSetPenStartCap(pen, GdiPlusFlat.LineCapRound);
            GdiPlusFlat.GdipSetPenEndCap(pen, GdiPlusFlat.LineCapRound);
            for (int i = 0; i < 6; i++)
            {
                double a = i * (Math.PI / 3.0) + 0.3;
                float x1 = cx + (float)(Math.Cos(a) * r * 0.45f);
                float y1 = cy + (float)(Math.Sin(a) * r * 0.45f);
                float x2 = cx + (float)(Math.Cos(a) * r);
                float y2 = cy + (float)(Math.Sin(a) * r);
                GdiPlusFlat.GdipDrawLine(gp, pen, x1, y1, x2, y2);
            }
        }
        finally
        {
            GdiPlusFlat.GdipDeletePen(pen);
        }
    }

    private void DrawDustEffect(IntPtr gp, float anchorX, float anchorY, float petPx, bool flipX)
    {
        float dirSign = flipX ? -1f : 1f;
        for (int i = 0; i < 3; i++)
        {
            double phase = (_globalTimeSec * 2.8 + i * 0.33) % 1.0;
            float dx = anchorX + dirSign * (petPx * 0.25f + (float)(phase * petPx * 0.45));
            float dy = anchorY - petPx * 0.08f - (float)(phase * petPx * 0.14);
            float r = petPx * (0.08f + (float)(phase * 0.06));
            int alpha = (int)Math.Clamp((1.0 - phase) * 140.0, 0, 140);
            FillEllipseColor(gp, GdiPlusFlat.Argb(alpha, 226, 232, 240), dx - r, dy - r, r * 2f, r * 2f);
        }
    }

    private void DrawSweatEffect(IntPtr gp, float x, float y, float petPx, bool reducedMotion)
    {
        double phase = reducedMotion ? 0.3 : (_globalTimeSec * 1.8) % 1.0;
        float dy = y + (float)(phase * petPx * 0.16);
        int alpha = (int)Math.Clamp(Math.Sin(phase * Math.PI) * 235.0, 60, 235);
        float w = petPx * 0.11f;
        float h = petPx * 0.18f;

        GdiPlusFlat.GdipCreatePath(GdiPlusFlat.FillModeAlternate, out IntPtr path);
        GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(alpha, 56, 189, 248), out IntPtr fill);
        GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(alpha, 255, 255, 255), 1.3f, GdiPlusFlat.UnitPixel, out IntPtr pen);
        try
        {
            GdiPlusFlat.GdipAddPathBezier(path, x, dy, x + w * 0.9f, dy + h * 0.6f, x + w * 0.6f, dy + h, x, dy + h);
            GdiPlusFlat.GdipAddPathBezier(path, x, dy + h, x - w * 0.6f, dy + h, x - w * 0.9f, dy + h * 0.6f, x, dy);
            GdiPlusFlat.GdipClosePathFigure(path);
            GdiPlusFlat.GdipFillPath(gp, fill, path);
            GdiPlusFlat.GdipDrawPath(gp, pen, path);
        }
        finally
        {
            if (path != IntPtr.Zero) GdiPlusFlat.GdipDeletePath(path);
            if (fill != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(fill);
            if (pen != IntPtr.Zero) GdiPlusFlat.GdipDeletePen(pen);
        }
    }

    private static void FillEllipseColor(IntPtr gp, uint argb, float x, float y, float w, float h)
    {
        if (GdiPlusFlat.GdipCreateSolidFill(argb, out IntPtr brush) == 0)
        {
            try { GdiPlusFlat.GdipFillEllipse(gp, brush, x, y, w, h); }
            finally { GdiPlusFlat.GdipDeleteBrush(brush); }
        }
    }

    private static IntPtr CreateRoundedRectPath(float x, float y, float w, float h, float r)
    {
        GdiPlusFlat.GdipCreatePath(GdiPlusFlat.FillModeAlternate, out IntPtr path);
        float d = Math.Max(2f, r * 2f);
        GdiPlusFlat.GdipAddPathArc(path, x, y, d, d, 180, 90);
        GdiPlusFlat.GdipAddPathArc(path, x + w - d, y, d, d, 270, 90);
        GdiPlusFlat.GdipAddPathArc(path, x + w - d, y + h - d, d, d, 0, 90);
        GdiPlusFlat.GdipAddPathArc(path, x, y + h - d, d, d, 90, 90);
        GdiPlusFlat.GdipClosePathFigure(path);
        return path;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_centerFormat != IntPtr.Zero)
        {
            GdiPlusFlat.GdipDeleteStringFormat(_centerFormat);
            _centerFormat = IntPtr.Zero;
        }
        if (_segoeFamily != IntPtr.Zero)
        {
            GdiPlusFlat.GdipDeleteFontFamily(_segoeFamily);
            _segoeFamily = IntPtr.Zero;
        }
    }
}
