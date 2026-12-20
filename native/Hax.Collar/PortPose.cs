namespace Hax.Collar;

public readonly record struct Vec3(double X, double Y, double Z)
{
    public static Vec3 XAxis => new(1, 0, 0);
    public static Vec3 YAxis => new(0, 1, 0);
    public static Vec3 ZAxis => new(0, 0, 1);
    public bool Finite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z);
    public double Length => Math.Sqrt(Dot(this, this));
    public static double Dot(Vec3 a, Vec3 b) => a.X*b.X + a.Y*b.Y + a.Z*b.Z;
    public static Vec3 Cross(Vec3 a, Vec3 b) =>
        new(a.Y*b.Z - a.Z*b.Y, a.Z*b.X - a.X*b.Z, a.X*b.Y - a.Y*b.X);
    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X+b.X, a.Y+b.Y, a.Z+b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X-b.X, a.Y-b.Y, a.Z-b.Z);
    public static Vec3 operator -(Vec3 a) => new(-a.X, -a.Y, -a.Z);
    public static Vec3 operator *(Vec3 a, double s) => new(a.X*s, a.Y*s, a.Z*s);
}

/// <summary>World-space measurements. Center is the face center. Outward and Up must be unit axes.</summary>
public readonly record struct PortPose(Vec3 Center, Vec3 Outward, Vec3 Up,
    Vec3 CenterOfMass, Vec3 LinearVelocity, Vec3 AngularVelocity)
{
    public Vec3 Right => Vec3.Cross(Up, Outward);
    public Vec3 FaceVelocity => LinearVelocity + Vec3.Cross(AngularVelocity, Center - CenterOfMass);
    public Vec3 World(Vec3 local) => Center + Right*local.X + Up*local.Y + Outward*local.Z;
    public bool Valid => Center.Finite && CenterOfMass.Finite && FaceVelocity.Finite && AngularVelocity.Finite
        && Math.Abs(Outward.Length - 1) < 1e-6 && Math.Abs(Up.Length - 1) < 1e-6
        && Math.Abs(Vec3.Dot(Up, Outward)) < 1e-6;
}

public readonly partial record struct Alignment
{
    // Clearance means a recent positive obstacle sweep on BOTH sides. Unknown is unsafe.
    public static Alignment Measure(PortPose a, PortPose b, bool? approachClearA, bool? approachClearB) =>
        MeasurePivot(a, b, approachClearA, approachClearB, null);

    internal static Alignment MeasurePivot(PortPose a, PortPose b, bool? approachClearA, bool? approachClearB,
        double? contactRadius, double width = CollarLayout.Width, double height = CollarLayout.Height)
    {
        if (!a.Valid || !b.Valid) return default;
        Vec3 delta = b.Center - a.Center;
        Vec3 relative = b.FaceVelocity - a.FaceVelocity;
        double gap = Vec3.Dot(delta, a.Outward);
        double approach = -Vec3.Dot(relative, a.Outward);

        // Express B's corrected (-right, up, -outward) basis in A. Z-Y-X Euler angles.
        Vec3 right = -b.Right;
        double pitch = Math.Atan2(Vec3.Dot(a.Outward, b.Up), Vec3.Dot(a.Outward, -b.Outward));
        double yaw = Math.Asin(Math.Clamp(-Vec3.Dot(a.Outward, right), -1, 1));
        double roll = Math.Atan2(Vec3.Dot(a.Up, right), Vec3.Dot(a.Right, right));
        return new(gap, (delta - a.Outward*gap).Length, pitch, yaw, roll, approach,
            (relative + a.Outward*approach).Length, (b.AngularVelocity - a.AngularVelocity).Length,
            Vec3.Dot(a.Outward, b.Outward) < 0,
            approachClearA == true && approachClearB == true
                && FacesClear(a, b, contactRadius, width, height) && FacesClear(b, a, contactRadius, width, height));
    }

    // A positive center gap can still hide a penetrating edge on a tilted face.
    private static bool FacesClear(PortPose a, PortPose b, double? contactRadius, double width, double height)
    {
        double x = Math.Abs(Vec3.Dot(a.Outward, b.Right));
        double y = Math.Abs(Vec3.Dot(a.Outward, b.Up));
        double halfSpan = contactRadius is { } radius
            ? radius * Math.Sqrt(x*x + y*y)
            : x*width/2 + y*height/2;
        return Vec3.Dot(b.Center - a.Center, a.Outward) >= halfSpan;
    }
}
