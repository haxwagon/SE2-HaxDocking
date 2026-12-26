namespace Hax.Collar;

/// <summary>
/// Independent keyed crew joint. Local origin at the retracted face with +Z outward.
/// Geometric tests only. Floor continuity, lock engagement and atmospheric isolation need live proof.
/// </summary>
public static class WalkthroughLayout
{
    public const double Width = 2.50, Height = 2.50, Depth = 1.25;
    public const double RingDiameter = 2.40, BoreDiameter = 2.30, FloorY = -0.91;
    // Both walk-through shutters occupy the band 13.9 to 75 mm behind the face.
    public const double HatchZ = -0.04445, HatchThickness = 0.06110;
    public const double MaxStroke = CollarLayout.MaxStroke, ThresholdTolerance = 0.02;
    private const double Radius = BoreDiameter/2;
    private const double ThresholdHalfWidth = 0.55;

    public static Socket LockFace => new("walk-through", default, Vec3.ZAxis, RingDiameter, RingDiameter);
    // Midpoint of the fixed 0.75 m housing, behind the 0.50 m moving head.
    public const double SideZ = -Depth + 0.25;
    public static IReadOnlyList<Socket> Conveyors { get; } = Array.AsReadOnly<Socket>([
        new("left", new(-Width/2, 0, SideZ), -Vec3.XAxis, 0.5, 0.5),
        new("right", new(Width/2, 0, SideZ), Vec3.XAxis, 0.5, 0.5),
        new("top", new(0, Height/2, SideZ), Vec3.YAxis, 0.5, 0.5),
        new("bottom", new(0, -Height/2, SideZ), -Vec3.YAxis, 0.5, 0.5)
    ]);
    public static Box Envelope => new(new(0, 0, -Depth/2), new(Width, Height, Depth));
    public static Box HatchSweep => new(new(0, 0, HatchZ), new(RingDiameter, RingDiameter, HatchThickness));
    public static double FloorWidth => 2*Math.Sqrt(Radius*Radius - FloorY*FloorY);

    public static double ClearHeight(double lateral)
    {
        if (!(Math.Abs(lateral) <= FloorWidth/2)) return 0;
        return Math.Sqrt(Radius*Radius - lateral*lateral) - FloorY;
    }

    // A full rectangular body envelope rests on the floor. Check both lower and upper
    // corners at the furthest lateral extent, with side and overhead margins included.
    public static bool FitsStanding(double width, double height, double lateral, double margin)
    {
        if (!(width > 0 && height > 0 && margin >= 0)) return false;
        double edge = Math.Abs(lateral) + width/2 + margin;
        return edge < FloorWidth/2 && height + margin < ClearHeight(edge);
    }

    public static Vec3 Pivot(double extension)
    {
        if (extension is not (>= 0 and <= MaxStroke)) throw new ArgumentOutOfRangeException(nameof(extension));
        return Vec3.ZAxis*extension;
    }

    // Include the complete front assembly throughout the stroke, in both directions.
    public static Box StrokeSweep(double from, double to)
    {
        double start = Math.Min(Pivot(from).Z, Pivot(to).Z) - .10; // Keep the full front assembly clearance.
        double end = Math.Max(from, to);
        return new(new(0, 0, (start + end)/2), new(Width, Height, end - start));
    }

    // Mated faces meet wherever the two sleeves stop. Both irises follow those faces.
    public static double ChamberLength(double extensionA, double extensionB)
    {
        _ = Pivot(extensionA);
        _ = Pivot(extensionB);
        return -2*(HatchZ + HatchThickness/2);
    }

    public static Alignment Measure(MateKind mate, PortPose local, PortPose other, bool? localClear, bool? otherClear)
    {
        if (mate != MateKind.Walkthrough) return default;
        return Alignment.MeasurePivot(local, other, localClear, otherClear, null, Width, Height);
    }

    // Opposing frames reverse X. Compare both ends of a 1.10 m threshold strip in
    // both local bases so a rolled partner cannot pass a center-only floor test.
    public static bool ThresholdAligned(PortPose a, PortPose b) =>
        a.Valid && b.Valid && Vec3.Dot(a.Outward, b.Outward) < 0 &&
        EdgeAligned(a, b, ThresholdHalfWidth) && EdgeAligned(a, b, -ThresholdHalfWidth);

    private static bool EdgeAligned(PortPose a, PortPose b, double x)
    {
        Vec3 delta = b.World(new(-x, FloorY, 0)) - a.World(new(x, FloorY, 0));
        return WithinStep(delta, a) && WithinStep(-delta, b);
    }

    private static bool WithinStep(Vec3 delta, PortPose face) =>
        Math.Abs(Vec3.Dot(face.Right, delta)) <= ThresholdTolerance &&
        Math.Abs(Vec3.Dot(face.Up, delta)) <= ThresholdTolerance &&
        Vec3.Dot(face.Outward, delta) is >= 0 and <= ThresholdTolerance;
}
