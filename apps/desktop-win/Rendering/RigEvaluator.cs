using MyCursorPet.Native;
using MyCursorPet.Skin;

namespace MyCursorPet.Rendering;

/// <summary>
/// Evaluates the 20-bone 2.5D skeleton rig (`rig/rig.json`) using pure native GDI+ Flat API,
/// including keyframe interpolation, damped secondary-motion springs (ears/tail), and `zOrderByView`.
/// </summary>
public sealed class RigEvaluator
{
    private sealed class SpringState
    {
        public double AngleDeg;
        public double AngularVel;
    }

    private readonly record struct WorldBone(
        double X,
        double Y,
        double RotationDeg,
        double ScaleX,
        double ScaleY);

    private readonly Dictionary<string, SpringState> _springs = new(StringComparer.Ordinal);
    private string? _lastSkinId;

    public void Reset() => _springs.Clear();

    public bool DrawRig(
        IntPtr gp,
        LoadedSkin skin,
        string stateId,
        string canonicalView,
        string expressionId,
        double stateElapsedMs,
        double dtMs,
        double velDipX,
        double velDipY,
        float destAnchorX,
        float destAnchorY,
        float displaySizePx,
        bool flipX,
        bool reducedMotion)
    {
        var rig = skin.Rig;
        if (rig is null || rig.Bones.Count == 0 || rig.Parts.Count == 0 || skin.RigImages.Count == 0)
            return false;

        if (!string.Equals(_lastSkinId, skin.Manifest.Id, StringComparison.Ordinal))
        {
            _springs.Clear();
            _lastSkinId = skin.Manifest.Id;
        }

        rig.Animations.TryGetValue(stateId, out var anim);
        if (anim is null)
            rig.Animations.TryGetValue("idle", out anim);

        var poseDeltas = EvaluateAnimationDeltas(anim, canonicalView, stateElapsedMs, reducedMotion);

        double dtSec = Math.Clamp(dtMs / 1000.0, 0.001, 0.05);
        var springAngles = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var sp in rig.Springs)
        {
            if (!_springs.TryGetValue(sp.BoneId, out var st))
            {
                st = new SpringState();
                _springs[sp.BoneId] = st;
            }

            if (reducedMotion)
            {
                st.AngleDeg = 0;
                st.AngularVel = 0;
            }
            else
            {
                double signedVx = flipX ? -velDipX : velDipX;
                double targetAngle = Math.Clamp(
                    (-signedVx * 0.035 + velDipY * 0.02) * sp.VelocityInfluence + sp.GravityScale * 3.0,
                    sp.MinAngleDeg,
                    sp.MaxAngleDeg);

                double mass = Math.Max(0.1, sp.Mass);
                double force = -sp.Stiffness * (st.AngleDeg - targetAngle) - sp.Damping * st.AngularVel;
                double accel = force / mass;
                st.AngularVel += accel * dtSec;
                st.AngleDeg = Math.Clamp(st.AngleDeg + st.AngularVel * dtSec, sp.MinAngleDeg, sp.MaxAngleDeg);
            }

            springAngles[sp.BoneId] = st.AngleDeg;
        }

        // Forward kinematics in topological order (upright bind-pose offsets; animate only delta + spring)
        var worldBones = new Dictionary<string, WorldBone>(rig.Bones.Count, StringComparer.Ordinal);
        foreach (var bone in rig.Bones)
        {
            poseDeltas.TryGetValue(bone.Id, out var delta);
            springAngles.TryGetValue(bone.Id, out double springDeg);

            double lx = bone.X + (delta?.X ?? 0.0);
            double ly = bone.Y + (delta?.Y ?? 0.0);
            double lRot = (delta?.RotationDeg ?? 0.0) + springDeg;
            double lSx = bone.ScaleX * (delta?.ScaleX ?? 1.0);
            double lSy = bone.ScaleY * (delta?.ScaleY ?? 1.0);

            if (bone.Parent is not null && worldBones.TryGetValue(bone.Parent, out var parent))
            {
                double rad = parent.RotationDeg * Math.PI / 180.0;
                double cos = Math.Cos(rad);
                double sin = Math.Sin(rad);
                double sx = lx * parent.ScaleX;
                double sy = ly * parent.ScaleY;
                double wx = parent.X + sx * cos - sy * sin;
                double wy = parent.Y + sx * sin + sy * cos;
                worldBones[bone.Id] = new WorldBone(wx, wy, parent.RotationDeg + lRot, parent.ScaleX * lSx, parent.ScaleY * lSy);
            }
            else
            {
                worldBones[bone.Id] = new WorldBone(lx, ly, lRot, lSx, lSy);
            }
        }

        if (!rig.ZOrderByView.TryGetValue(canonicalView, out var order) || order.Count == 0)
            rig.ZOrderByView.TryGetValue("S", out order);

        var partsById = new Dictionary<string, RigPartDef>(rig.Parts.Count, StringComparer.Ordinal);
        foreach (var p in rig.Parts)
            partsById[p.Id] = p;

        var orderedParts = new List<RigPartDef>(rig.Parts.Count);
        if (order is { Count: > 0 })
        {
            foreach (string id in order)
            {
                if (partsById.TryGetValue(id, out var part))
                    orderedParts.Add(part);
            }
        }
        else
        {
            orderedParts.AddRange(rig.Parts);
        }

        float canvasW = Math.Max(1, rig.CanvasSize.Width);
        float canvasH = Math.Max(1, rig.CanvasSize.Height);
        float baselineY = (float)rig.CanvasSize.BaselineY;
        float scale = displaySizePx / Math.Max(canvasW, canvasH);

        GdiPlusFlat.GdipSaveGraphics(gp, out uint saved);
        try
        {
            GdiPlusFlat.GdipTranslateWorldTransform(gp, destAnchorX, destAnchorY, GdiPlusFlat.MatrixOrderPrepend);
            if (flipX)
                GdiPlusFlat.GdipScaleWorldTransform(gp, -1f, 1f, GdiPlusFlat.MatrixOrderPrepend);
            GdiPlusFlat.GdipScaleWorldTransform(gp, scale, scale, GdiPlusFlat.MatrixOrderPrepend);
            GdiPlusFlat.GdipTranslateWorldTransform(gp, -canvasW * 0.5f, -baselineY, GdiPlusFlat.MatrixOrderPrepend);

            bool drewAny = false;
            foreach (var part in orderedParts)
            {
                if (!worldBones.TryGetValue(part.BoneId, out var wb))
                    continue;

                string? imgKey = null;
                if (part.ImagesByView is not null && part.ImagesByView.TryGetValue(canonicalView, out var viewImg))
                    imgKey = viewImg;
                imgKey ??= part.Image;

                if (imgKey is null || !skin.RigImages.TryGetValue(imgKey, out var bmp))
                    continue;

                GdiPlusFlat.GdipSaveGraphics(gp, out uint pState);
                try
                {
                    GdiPlusFlat.GdipTranslateWorldTransform(gp, (float)wb.X, (float)wb.Y, GdiPlusFlat.MatrixOrderPrepend);
                    GdiPlusFlat.GdipRotateWorldTransform(gp, (float)wb.RotationDeg, GdiPlusFlat.MatrixOrderPrepend);
                    GdiPlusFlat.GdipScaleWorldTransform(gp, (float)wb.ScaleX, (float)wb.ScaleY, GdiPlusFlat.MatrixOrderPrepend);

                    float drawW = (float)part.Width;
                    float drawH = (float)part.Height;
                    float px = (float)(-part.PivotX * drawW + part.OffsetX);
                    float py = (float)(-part.PivotY * drawH + part.OffsetY);

                    // On front views (S/SW), expression image replaces head sprite directly (matching skins/*/rig/rig.json)
                    PArgbImage drawBmp = bmp;
                    if (string.Equals(part.Id, "head", StringComparison.OrdinalIgnoreCase) &&
                        (canonicalView is "S" or "SW") &&
                        rig.Expressions.TryGetValue(expressionId, out var expr) &&
                        !string.IsNullOrWhiteSpace(expr.OverlayImage) &&
                        skin.RigImages.TryGetValue(expr.OverlayImage, out var exprBmp))
                    {
                        drawBmp = exprBmp;
                    }

                    GdiPlusFlat.GdipDrawImageRect(gp, drawBmp.NativeBitmap, px, py, drawW, drawH);
                    drewAny = true;
                }
                finally
                {
                    GdiPlusFlat.GdipRestoreGraphics(gp, pState);
                }
            }

            return drewAny;
        }
        finally
        {
            GdiPlusFlat.GdipRestoreGraphics(gp, saved);
        }
    }

    private static Dictionary<string, BonePoseDelta> EvaluateAnimationDeltas(
        RigAnimation? anim,
        string canonicalView,
        double stateElapsedMs,
        bool reducedMotion)
    {
        var result = new Dictionary<string, BonePoseDelta>(StringComparer.Ordinal);
        if (anim is null || reducedMotion)
            return result;

        var keyframes = anim.Keyframes;
        if (anim.ViewOverrides is not null &&
            anim.ViewOverrides.TryGetValue(canonicalView, out var ov) &&
            ov.Keyframes.Count >= 2)
        {
            keyframes = ov.Keyframes;
        }

        if (keyframes.Count == 0)
            return result;

        double dur = Math.Max(1.0, anim.DurationMs);
        double normT = anim.Loop
            ? (stateElapsedMs % dur) / dur
            : Math.Clamp(stateElapsedMs / dur, 0.0, 1.0);

        RigKeyframe k0 = keyframes[0];
        RigKeyframe k1 = keyframes[^1];
        for (int i = 0; i < keyframes.Count - 1; i++)
        {
            if (normT >= keyframes[i].T && normT <= keyframes[i + 1].T)
            {
                k0 = keyframes[i];
                k1 = keyframes[i + 1];
                break;
            }
        }

        double span = Math.Max(1e-6, k1.T - k0.T);
        double localT = Math.Clamp((normT - k0.T) / span, 0.0, 1.0);
        double alpha = anim.Interpolation switch
        {
            "step" => 0.0,
            "linear" => localT,
            _ => localT * localT * (3.0 - 2.0 * localT)
        };

        var boneIds = new HashSet<string>(k0.Bones.Keys, StringComparer.Ordinal);
        foreach (string id in k1.Bones.Keys) boneIds.Add(id);

        foreach (string id in boneIds)
        {
            k0.Bones.TryGetValue(id, out var d0);
            k1.Bones.TryGetValue(id, out var d1);

            result[id] = new BonePoseDelta
            {
                X = Lerp(d0?.X ?? 0.0, d1?.X ?? 0.0, alpha),
                Y = Lerp(d0?.Y ?? 0.0, d1?.Y ?? 0.0, alpha),
                RotationDeg = Lerp(d0?.RotationDeg ?? 0.0, d1?.RotationDeg ?? 0.0, alpha),
                ScaleX = Lerp(d0?.ScaleX ?? 1.0, d1?.ScaleX ?? 1.0, alpha),
                ScaleY = Lerp(d0?.ScaleY ?? 1.0, d1?.ScaleY ?? 1.0, alpha),
            };
        }

        return result;
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
}
