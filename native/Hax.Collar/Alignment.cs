namespace Hax.Collar;

/// <summary>Relative pose and point velocities in A's mating frame. SI units.</summary>
public readonly partial record struct Alignment(
    double GapMeters, double LateralMeters, double PitchRadians, double YawRadians, double RollRadians,
    double ClosingMetersPerSecond, double TangentialMetersPerSecond, double AngularRadiansPerSecond,
    bool Opposed, bool Clearance)
{
    // Prototype tolerances only. Bounded comparisons also reject infinity and NaN.
    public bool WithinCaptureLimits => Opposed && Clearance
        && GapMeters is >= 0 and <= 0.10 && LateralMeters is >= 0 and <= 0.05
        && Math.Abs(PitchRadians) <= 0.035 && Math.Abs(YawRadians) <= 0.035
        && Math.Abs(RollRadians) <= 0.035 && ClosingMetersPerSecond is >= 0 and <= 0.20
        && TangentialMetersPerSecond is >= 0 and <= 0.10
        && AngularRadiansPerSecond is >= 0 and <= 0.05;
}
