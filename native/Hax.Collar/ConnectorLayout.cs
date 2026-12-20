namespace Hax.Collar;

/// <summary>Geometry only. Recheck native target, CanConnectTo, alignment and readiness on the server.</summary>
public readonly record struct LockGeometry(MateKind Counterpart, Alignment Alignment, double PivotDistance)
{
    public bool WithinCaptureLimits => Counterpart is MateKind.Collar or MateKind.Connector150
        && Alignment.WithinCaptureLimits && PivotDistance is >= 0 and <= ConnectorLayout.MaxPivotDistance;
}

public static class ConnectorLayout
{
    public const double MaxPivotDistance = 0.10;
    public const double MaxForwardAngleRadians = 5 * Math.PI / 180;

    /// <summary>
    /// One centered, Connector150-size native pivot. Both poses are live world pivot transforms.
    /// For telescoping variants sample the moving plate's position and motion, never its base.
    /// </summary>
    public static LockGeometry Measure(PortPose local, MateKind mate, PortPose other,
        bool? localClear, bool? otherClear)
    {
        if (mate is not (MateKind.Collar or MateKind.Connector150) || !local.Valid || !other.Valid)
            return default;
        double distance = (other.Center - local.Center).Length;
        if (!double.IsFinite(distance)) return default;
        bool nativeGeometry = distance <= MaxPivotDistance &&
            Vec3.Dot(local.Outward, -other.Outward) >= Math.Cos(MaxForwardAngleRadians);
        bool peer = mate == MateKind.Collar;

        // A stock connector has no up-angle limit. Remove twist around its normal,
        // preserving tilt and measured velocity. Keep the collar's keyed orientation.
        if (!peer)
        {
            var up = local.Up - other.Outward * Vec3.Dot(local.Up, other.Outward);
            if (up.Length < 1e-6) return default;
            other = other with { Up = up * (1 / up.Length) };
        }

        // Query both entire swept envelopes separately from the circular contact.
        var pose = peer ? Alignment.Measure(local, other, localClear, otherClear)
            : Alignment.MeasurePivot(local, other, localClear, otherClear, CollarLayout.RingDiameter/2);
        if (!nativeGeometry) pose = pose with { Clearance = false };
        return new(mate, pose, distance);
    }
}
