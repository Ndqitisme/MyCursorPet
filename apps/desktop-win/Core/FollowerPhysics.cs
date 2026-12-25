namespace MyCursorPet.Core;

/// <summary>
/// Smooth critically-damped cursor follower physics in virtual physical screen space.
/// In Replace mode it locks crisply to the cursor hotspot; in Companion mode it trails
/// smoothly beside the OS pointer with natural spring follow-through.
/// </summary>
public sealed class FollowerPhysics
{
    private bool _initialized;

    public double X { get; private set; }
    public double Y { get; private set; }
    public double VelocityX { get; private set; }
    public double VelocityY { get; private set; }

    public void Reset(double x, double y)
    {
        X = x;
        Y = y;
        VelocityX = 0.0;
        VelocityY = 0.0;
        _initialized = true;
    }

    /// <summary>Put the pet somewhere, at rest (used while it jumps).</summary>
    public void PlaceAt(double x, double y) => Reset(x, y);

    public void Update(
        double cursorPhysX,
        double cursorPhysY,
        double companionOffsetDipX,
        double companionOffsetDipY,
        double dpiScale,
        bool replaceMode,
        bool reducedMotion,
        double dtMs)
    {
        double targetX = replaceMode ? cursorPhysX : cursorPhysX + companionOffsetDipX * dpiScale;
        double targetY = replaceMode ? cursorPhysY : cursorPhysY + companionOffsetDipY * dpiScale;

        if (!_initialized || dtMs <= 0.0)
        {
            Reset(targetX, targetY);
            return;
        }

        // In Replace mode or Reduced Motion, snap tightly so pointer alignment has 0 lag.
        if (replaceMode || reducedMotion)
        {
            double dtSecSnap = Math.Max(dtMs / 1000.0, 0.001);
            VelocityX = (targetX - X) / dtSecSnap;
            VelocityY = (targetY - Y) / dtSecSnap;
            X = targetX;
            Y = targetY;
            return;
        }

        double dtSec = Math.Clamp(dtMs / 1000.0, 0.001, 0.05);
        double dx = targetX - X;
        double dy = targetY - Y;
        double dist = Math.Sqrt(dx * dx + dy * dy);

        // Teleport snap if user moved across huge multi-monitor gap (> 1200 DIP)
        if (dist > 1200.0 * dpiScale)
        {
            Reset(targetX, targetY);
            return;
        }

        // Critically-damped spring (smoothTime ~ 55ms -> lively yet zero jitter)
        const double omega = 22.0; // rad/s
        double f = 1.0 + omega * dtSec;
        double exp = Math.Exp(-omega * dtSec);

        double prevX = X;
        double prevY = Y;

        double tempX = (VelocityX + omega * (-dx)) * dtSec;
        VelocityX = (VelocityX - omega * tempX) * exp;
        X = targetX + (-dx + tempX) * exp;

        double tempY = (VelocityY + omega * (-dy)) * dtSec;
        VelocityY = (VelocityY - omega * tempY) * exp;
        Y = targetY + (-dy + tempY) * exp;

        // Avoid tiny sub-pixel creep when settled
        if (Math.Abs(targetX - X) < 0.25 && Math.Abs(VelocityX) < 1.0)
        {
            X = targetX;
            VelocityX = 0.0;
        }
        if (Math.Abs(targetY - Y) < 0.25 && Math.Abs(VelocityY) < 1.0)
        {
            Y = targetY;
            VelocityY = 0.0;
        }

        // Guard against NaN
        if (!double.IsFinite(X) || !double.IsFinite(Y))
        {
            X = prevX;
            Y = prevY;
            VelocityX = 0.0;
            VelocityY = 0.0;
        }
    }
}
