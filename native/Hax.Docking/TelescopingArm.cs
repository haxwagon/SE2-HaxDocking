using Hax.Collar;

namespace Hax.Docking;

public enum ArmCommand { Hold, Extend, Retract, Stop }
public enum ArmMode { Brake, Move, Inhibit }

/// <summary>Positive speed extends the face. The sweep must include the full requested stroke.</summary>
public readonly record struct ArmReading(double Extension, double Speed, bool BrakeEngaged,
    bool DriveHealthy, bool? StrokeClear);

public readonly record struct ArmOutput(ArmMode Mode, double? Target, double Speed, bool ReadyForLock);

/// <summary>Optional travel controller. No state is integrated here. Each movement requires feedback.</summary>
public sealed class TelescopingArm(Pair pair)
{
    public const double MaxStroke = CollarLayout.MaxStroke;
    public const double MaxSpeed = 2.0;
    private const double Tolerance = .001;
    private long tick = -1;
    private double? target;
    private bool ended;

    public static bool Secured(ArmReading r) =>
        r.DriveHealthy && r.Extension is >= 0 and <= MaxStroke && Math.Abs(r.Speed) < Tolerance &&
        r.BrakeEngaged && Math.Abs(r.Extension - Math.Round(r.Extension / CollarLayout.Cell)*CollarLayout.Cell) <= Tolerance;

    // Neither lock may see an eligible capture during travel. This
    // runs before DockController.Step, with the same feedback passed to Step below.
    public Reading Gate(Reading reading, ArmReading r, ArmCommand command)
    {
        bool ready = pair.Telescoping && !ended && pair.Valid && reading.Pair == pair && target == null &&
            command == ArmCommand.Hold && Secured(r);
        return reading with { NativeCanConnect = reading.NativeCanConnect && ready,
            WalkthroughLockReady = reading.WalkthroughLockReady && ready,
            Operational = reading.Operational && !ended && reading.Pair == pair &&
                (reading.Latch == Latch.Free || (target == null && Secured(r))) };
    }

    public ArmOutput Step(Status status, ArmReading r, ArmCommand command = ArmCommand.Hold)
    {
        var live = status.Measured;
        if (!pair.Telescoping || ended || !pair.Valid || live.Pair != pair || live.Tick <= tick) return Stop();
        tick = live.Tick;
        if (!live.Operational || !live.Authorized || !r.DriveHealthy ||
            r.Extension is not (>= 0 and <= MaxStroke) || !(Math.Abs(r.Speed) <= MaxSpeed + Tolerance) ||
            !status.CanMoveArm || command == ArmCommand.Stop || !Enum.IsDefined(command))
            return Stop();

        if (command != ArmCommand.Hold && target == null)
        {
            // Recover from stopping between detents without skipping a detent.
            if (!r.BrakeEngaged || Math.Abs(r.Speed) > Tolerance) return Stop();
            double next = command == ArmCommand.Extend
                ? Math.Floor((r.Extension + Tolerance)/CollarLayout.Cell) + 1
                : Math.Ceiling((r.Extension - Tolerance)/CollarLayout.Cell) - 1;
            target = Math.Clamp(next*CollarLayout.Cell, 0, MaxStroke);
        }
        if (target is not double destination)
            return new(ArmMode.Brake, null, 0, Secured(r));

        double error = destination - r.Extension;
        if (r.StrokeClear != true || (r.Speed*error < 0 && Math.Abs(r.Speed) > Tolerance)) return Stop();
        if (Math.Abs(error) <= Tolerance)
        {
            if (Secured(r)) target = null;
            return new(ArmMode.Brake, destination, 0, false);
        }
        // The actuator enforces travel limits and braking. No transform writes.
        return new(ArmMode.Move, destination, Math.Clamp(3*error, -MaxSpeed, MaxSpeed), false);
    }

    public void EndWorld() { ended = true; target = null; }

    private ArmOutput Stop()
    {
        target = null;
        return new(ArmMode.Inhibit, null, 0, false);
    }
}
