namespace Hax.Collar;

/// <summary>
/// Conservative projection of a centered bounding cylinder in the compact, fully open bore.
/// Absorbs all lateral error into the worst tilt direction. No controller or collision claims.
/// </summary>
public static class AxialFlight
{
    public static double EstimatedRadialMargin(double radius, double length,
        double centerOffset, double tiltRadians)
    {
        if (!(double.IsFinite(radius) && radius > 0 && double.IsFinite(length) && length > 0 &&
              double.IsFinite(centerOffset) && centerOffset >= 0 && Math.Abs(tiltRadians) <= Math.PI/2))
            throw new ArgumentException("Use finite body dimensions, a nonnegative offset and a tilt within ±90°.");

        // The projected radial extent cannot exceed the body's full radius plus
        // the transverse displacement of its furthest end from the midpoint.
        return CollarLayout.BoreDiameter/2 - radius - centerOffset - length/2*Math.Abs(Math.Sin(tiltRadians));
    }
}
