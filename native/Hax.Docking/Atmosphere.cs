namespace Hax.Docking;

// SI test envelope only. No setter here can modify a real gas volume.
public readonly record struct Volume(
    double CubicMeters, double PressurePa, double OxygenFraction,
    double LeakPaM3PerSecond, bool Stable, bool Breathable)
{
    public bool Valid => double.IsFinite(CubicMeters) && CubicMeters > 0 &&
        double.IsFinite(PressurePa) && PressurePa >= 0 && OxygenFraction is >= 0 and <= 1 &&
        double.IsFinite(LeakPaM3PerSecond) && LeakPaM3PerSecond >= 0;

    public bool Holding => Valid && Stable && LeakPaM3PerSecond / CubicMeters <= 10;

    public bool Compatible(Volume other) => Holding && other.Holding && Breathable &&
        other.Breathable && PressurePa > 0 && other.PressurePa > 0 &&
        OxygenFraction > 0 && other.OxygenFraction > 0 &&
        Math.Abs(PressurePa - other.PressurePa) <= 500 &&
        Math.Abs(PressurePa * OxygenFraction - other.PressurePa * other.OxygenFraction) <= 250;
}

public readonly record struct Atmosphere(
    Volume A, Volume Chamber, Volume B, bool ValvesClosed,
    double SupplyPaM3, double RecoveryCapacityPaM3, double MaxFlowPaM3PerSecond)
{
    public bool Valid => A.Valid && Chamber.Valid && B.Valid;

    public bool Safe(Passage side) => Valid && ValvesClosed && side switch
    {
        Passage.A => A.Compatible(Chamber),
        Passage.B => B.Compatible(Chamber),
        Passage.Both => A.Compatible(Chamber) && B.Compatible(Chamber) && A.Compatible(B),
        _ => false
    };

    // Signed request for a metered supply (+) or recovery (-) pulse. Assumes
    // constant temperature and a separate reservoir. The next sample must be real.
    public double Dose(Passage side, double seconds)
    {
        if (!Valid || !ValvesClosed || side is not (Passage.A or Passage.B) ||
            !(seconds is > 0 and <= 1) || !(MaxFlowPaM3PerSecond > 0) ||
            !double.IsFinite(MaxFlowPaM3PerSecond)) return 0;
        var cabin = side == Passage.A ? A : B;
        if (!cabin.Holding || !cabin.Breathable || cabin.PressurePa <= 0 ||
            cabin.OxygenFraction <= 0 || Chamber.LeakPaM3PerSecond / Chamber.CubicMeters > 10)
            return 0;
        double delta = cabin.PressurePa - Chamber.PressurePa;
        if (Math.Abs(delta) <= 500) return 0;
        double capacity = delta > 0 ? SupplyPaM3 : RecoveryCapacityPaM3;
        if (!double.IsFinite(capacity) || capacity <= 0) return 0;
        double required = delta * Chamber.CubicMeters + Chamber.LeakPaM3PerSecond * seconds;
        double limit = Math.Min(capacity, MaxFlowPaM3PerSecond * seconds);
        if (!double.IsFinite(required)) return 0;
        return Math.Clamp(required, -limit, limit);
    }
}
