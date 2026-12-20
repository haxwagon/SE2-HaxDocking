namespace Hax.Collar;

/// <summary>Axis-aligned in the collar's local frame, measured in metres.</summary>
public readonly record struct Box(Vec3 Center, Vec3 Size)
{
    public Vec3 Min => Center - Size*0.5;
    public Vec3 Max => Center + Size*0.5;
    public bool Valid => Min.Finite && Max.Finite && Size is { X: > 0, Y: > 0, Z: > 0 };
    public bool Contains(Box other) => Valid && other.Valid &&
        Min.X <= other.Min.X && Min.Y <= other.Min.Y && Min.Z <= other.Min.Z &&
        Max.X >= other.Max.X && Max.Y >= other.Max.Y && Max.Z >= other.Max.Z;

    // Adjacent faces may share a plane. Unknown geometry obstructs the sweep.
    public bool Obstructs(Box other) => !Valid || !other.Valid ||
        (Min.X < other.Max.X && Max.X > other.Min.X &&
         Min.Y < other.Max.Y && Max.Y > other.Min.Y &&
         Min.Z < other.Max.Z && Max.Z > other.Min.Z);
}

public readonly record struct Socket(string Name, Vec3 Center, Vec3 Normal, double Width, double Height);

/// <summary>
/// Connector150 layout. Origin at the retracted pivot, +Z out toward the mating ship.
/// The nominal body and approach volumes are conservative bounds, never solid colliders.
/// </summary>
public static class CollarLayout
{
    public const double Cell = 0.25, Width = 6*Cell, Height = 6*Cell, Depth = 4*Cell;
    public const double RingDiameter = 1, BoreDiameter = 0.96;
    public const double PassageWidth = BoreDiameter, PassageHeight = BoreDiameter;
    public const double GasketWidth = (RingDiameter - BoreDiameter)/2;
    // The stock model front conveyor plane is at -0.375, the pivot at -0.39414036.
    public const double PivotStandOff = 0.01914036;
    public const double FrontZ = -PivotStandOff, RearZ = FrontZ - Depth;
    public const double SideZ = FrontZ - 0.75;
    public const double HatchZ = FrontZ - 0.375, HatchThickness = 0.10;
    public const double MaxStroke = 8*Cell;
    public const double SleeveDiameter = 1.25;

    public static Box Envelope => new(new(0, 0, FrontZ - Depth/2), new(Width, Height, Depth));
    public static Box HatchSweep => new(new(0, 0, HatchZ), new(1.4, 1.4, HatchThickness));
    public static Box ApproachSweep => new(new(0, 0, 0.05), new(Width, Height, 0.10));
    public static Socket LockFace => new("front", default, Vec3.ZAxis, RingDiameter, RingDiameter);

    // Rear conveyor is mutually exclusive with a crew route through the same rear aperture.
    public static IReadOnlyList<Socket> Conveyors { get; } = Array.AsReadOnly<Socket>([
        new("rear", new(0, 0, RearZ), -Vec3.ZAxis, Width, Height),
        new("left", new(-Width/2, 0, SideZ), -Vec3.XAxis, 0.5, 0.5),
        new("right", new(Width/2, 0, SideZ), Vec3.XAxis, 0.5, 0.5),
        new("top", new(0, Height/2, SideZ), Vec3.YAxis, 0.5, 0.5),
        new("bottom", new(0, -Height/2, SideZ), -Vec3.YAxis, 0.5, 0.5)
    ]);

    public static Vec3 Pivot(double extension)
    {
        if (extension is not (>= 0 and <= MaxStroke)) throw new ArgumentOutOfRangeException(nameof(extension));
        return Vec3.ZAxis * extension;
    }

    public static Box Passage(double extension)
    {
        double length = Pivot(extension).Z - RearZ;
        return new(new(0, 0, RearZ + length/2), new(BoreDiameter, BoreDiameter, length));
    }

    public static Box StrokeSweep(double from, double to)
    {
        double start = Math.Min(Pivot(from).Z, Pivot(to).Z) + FrontZ;
        double end = Math.Max(from, to);
        return new(new(0, 0, (start + end)/2), new(Width, Height, end - start));
    }

    // Ideal cylindrical capsule coaxial with the bore. This excludes controller
    // margins and does not substitute for a live character sweep.
    public static bool FitsAxially(double radius, double centerOffset, double irisOpenFraction) =>
        radius > 0 && centerOffset >= 0 && irisOpenFraction is >= 0 and <= 1 &&
        radius + centerOffset < BoreDiameter/2 * irisOpenFraction;

    // The inner iris surface stays in the base. No usable length is inferred across a gap.
    public static double ChamberLength(double extensionA, double extensionB) =>
        Pivot(extensionA).Z + Pivot(extensionB).Z - 2*(HatchZ + HatchThickness/2);

    // Obstacles must include the full movement of foreign actors during the stroke.
    public static bool SweepClear(Box sweep, IEnumerable<Box>? blockers) =>
        sweep.Valid && blockers != null && !blockers.Any(sweep.Obstructs);
}
