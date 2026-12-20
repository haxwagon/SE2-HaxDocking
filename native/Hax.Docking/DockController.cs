namespace Hax.Docking;

/// <summary>
/// One server-owned collar pair for one world. Commands describe intent. The
/// controller advances only from a fresh reading in the same authority phase.
/// </summary>
public sealed class DockController(Pair expected)
{
    private long lastTick = -1;
    private long lastRequest;
    private Shipment? pending;
    private bool locked;
    private bool sealSeen;
    private Passage passage;
    private double elapsed;

    public Status Current { get; private set; }

    public void EndWorld()
    {
        pending = null;
        Current = new(Stage.Ended, default, false, Operation.Inhibit, "World ended");
    }

    // A route must be re-read for the exact same actor, item, direction and native
    // inventories under the transfer lock. Never use a UI-supplied route verdict.
    public bool Reserve(Reading live, Route route)
    {
        if (!Current.CargoEnabled || Current.Measured != live || !route.Allows ||
            pending.HasValue || route.Shipment.Request <= lastRequest) return false;
        lastRequest = route.Shipment.Request;
        pending = route.Shipment;
        return true;
    }

    public Shipment? TakeForCommit(Reading live, Route route)
    {
        var saved = pending;
        pending = null;
        return Current.CargoEnabled && live == Current.Measured && route.Allows &&
            route.Shipment == saved ? saved : null;
    }

    public Status Step(Reading sample, double seconds, Command command = Command.Observe)
    {
        pending = null;
        if (Current.Stage == Stage.Ended) return Current;
        if (sample.Tick <= lastTick || !(seconds is > 0 and <= 1))
            return Fault(sample, "Invalid or repeated simulation step");
        lastTick = sample.Tick;
        elapsed += seconds;
        if (!expected.Valid || sample.Pair != expected)
            return Fault(sample, "Grid, port, world or topology changed");
        if (!sample.Operational || !sample.Authorized)
            return Fault(sample, "Port power, function or access lost");
        if (expected.Stock && (!sample.Closed || sample.Seal != Seal.Absent))
            return Fault(sample, "Stock mate requires an isolated collar and no passage");
        if (!Healthy(sample.HatchA) || (!expected.Stock && !Healthy(sample.HatchB)))
            return Fault(sample, "Hatch state unknown, jammed or destroyed");
        if (!sample.SweepsClear) return Fault(sample, "Hatch sweep obstructed");
        if (sample.Seal == Seal.Breached) return Fault(sample, "Seal breached");
        if (expected.Walkthrough && sample.Latch == Latch.Locked &&
            (!sample.WalkthroughLockVerified || !sample.ThresholdAligned))
            return Fault(sample, "Walk-through constraint or threshold alignment unverified");
        if (expected.Walkthrough && sample.Latch == Latch.Free && sample.WalkthroughLockVerified)
            return Fault(sample, "Latch reports free with a walk-through constraint still present");
        if (Current.Stage == Stage.Fault)
        {
            if (command != Command.Acknowledge || !sample.Closed || !sample.VestibuleEmpty ||
                sample.Latch is not (Latch.Free or Latch.Locked))
                return Fault(sample, Current.Reason!);
            locked = sample.Latch == Latch.Locked;
            sealSeen = false;
            passage = Passage.None;
            command = Command.Observe;
        }

        if (Current.Stage == Stage.Releasing)
        {
            if (!CanRelease(sample)) return Fault(sample, "Release interlock lost");
            if (sample.Latch == Latch.Free)
            {
                locked = sealSeen = false;
                return Publish(sample, Stage.Separated);
            }
            if (sample.Latch is not (Latch.Locked or Latch.Releasing))
                return Fault(sample, "Unexpected latch state during release");
            return Wait(sample, Stage.Releasing);
        }

        if (!locked)
        {
            if (!sample.Closed || !sample.VestibuleEmpty)
                return Fault(sample, "Approach requires closed hatches and empty vestibule");
            if (Current.Stage == Stage.Capturing)
            {
                if (!sample.Alignment.WithinCaptureLimits || (expected.Walkthrough && !sample.ThresholdAligned))
                    return Fault(sample, "Capture lost alignment or clearance");
                if (sample.Latch == Latch.Locked) locked = true;
                else if (sample.Latch is Latch.Free or Latch.Engaging) return Wait(sample, Stage.Capturing);
                else return Fault(sample, "Capture lost latch feedback");
            }
            else if (sample.Latch != Latch.Free)
                return Fault(sample, "Unverified existing latch. Inspect and acknowledge");
            else if (!sample.Alignment.WithinCaptureLimits)
                return Publish(sample, Stage.Separated, reason: "Approach outside capture limits");
            else if (expected.Walkthrough && (!sample.WalkthroughLockReady || !sample.ThresholdAligned))
                return Publish(sample, Stage.Separated, reason: "Walk-through lock or threshold not ready");
            else if (!expected.Walkthrough && !sample.NativeCanConnect)
                return Publish(sample, Stage.Separated, reason: "Native connector cannot lock this partner");
            else if (command == Command.Capture)
                return Publish(sample, Stage.Capturing,
                    expected.Walkthrough ? Operation.CaptureWalkthrough : Operation.Capture);
            else return Publish(sample, Stage.Aligned);
        }

        if (sample.Latch != Latch.Locked) return Fault(sample, "Forced separation or lock lost");
        if (sealSeen && sample.Seal != Seal.Verified) return Fault(sample, "Seal confirmation lost");
        sealSeen = sample.Seal == Seal.Verified;

        if (Current.Stage == Stage.Closing && !sample.Closed)
            return CanContain(sample) ? Wait(sample, Stage.Closing) :
                Fault(sample, "Occupied passage too short for closure");
        if (Current.Stage is Stage.Opening or Stage.Open)
        {
            if (!Safe(sample, passage)) return Fault(sample, "Unsafe pressure or passage clearance");
            if (!ExpectedHatches(sample)) return Fault(sample, "Unexpected hatch motion");
            if (command == Command.Close)
            {
                if (!CanContain(sample)) return Fault(sample, "Clear the short passage before closing");
                return Publish(sample, Stage.Closing, Operation.Close);
            }
            if (!ConfirmedOpen(sample)) return Wait(sample, Stage.Opening);
            return Publish(sample, Stage.Open, reason: Denial(command));
        }
        if (!sample.Closed) return Fault(sample, "Unexpected hatch opening");

        if (command == Command.Cancel)
            return Publish(sample, Stage.Captured, Operation.Inhibit);

        if (Current.Stage is Stage.Isolating or Stage.ReleaseReady)
        {
            if (!sample.VestibuleEmpty) return Fault(sample, "Passage occupied");
            if (!CanRelease(sample)) return Wait(sample, Stage.Isolating);
            if (command == Command.Unlock && Current.Stage == Stage.ReleaseReady)
                return Publish(sample, Stage.Releasing,
                    expected.Walkthrough ? Operation.UnlockWalkthrough : Operation.Unlock);
            return Publish(sample, Stage.ReleaseReady, reason: Denial(command));
        }
        if (command == Command.PrepareRelease)
        {
            if (!sample.VestibuleEmpty) return Fault(sample, "Passage occupied");
            return Publish(sample, Stage.Isolating, Operation.Isolate);
        }

        // An ordinary connector never exposes an air passage, even with a
        // spurious pressure reading. Capture and release use the same operations.
        if (expected.Stock)
            return Publish(sample, Stage.Captured, reason: command == Command.Observe ? null :
                "Stock connector supports lock and cargo only");

        if (Current.Stage == Stage.Equalizing)
        {
            if (!sealSeen || sample.Air is not { Valid: true } air || !CanCondition(sample))
                return Fault(sample, "Air, clearance or seal reading lost");
            if (air.Safe(passage)) return Idle(sample, null);
            if (elapsed > 60) return Fault(sample, "Equalization timeout");
            if (!air.ValvesClosed) return Publish(sample, Stage.Equalizing);
            double dose = air.Dose(passage, seconds);
            if (dose != 0) return Publish(sample, Stage.Equalizing, Operation.Dose, dose: dose);
            if (!air.Chamber.Stable && air.Chamber.LeakPaM3PerSecond / air.Chamber.CubicMeters <= 10)
                return Publish(sample, Stage.Equalizing);
            return Fault(sample, "Supply, recovery, leakage or gas quality prevents matching");
        }

        if (command is Command.EqualizeA or Command.EqualizeB)
        {
            if (!sealSeen || sample.Air is not { Valid: true, ValvesClosed: true } || !CanCondition(sample))
                return Idle(sample, "Verified seal, passage clearance and gas readings required");
            passage = command == Command.EqualizeA ? Passage.A : Passage.B;
            return Publish(sample, Stage.Equalizing);
        }
        if (command is Command.OpenA or Command.OpenB or Command.OpenBoth)
        {
            passage = command switch
            {
                Command.OpenA => Passage.A,
                Command.OpenB => Passage.B,
                _ => Passage.Both
            };
            if (!sample.PassageClear)
                return Idle(sample, "Player or threshold clearance unverified");
            if (passage != Passage.Both && !sample.ChamberFitsOccupant)
                return Idle(sample, "Insufficient room between hatches for staged passage");
            if (!Safe(sample, passage)) return Idle(sample, "Seal, pressure or oxygen unsafe");
            return Publish(sample, Stage.Opening, command switch
            {
                Command.OpenA => Operation.OpenA,
                Command.OpenB => Operation.OpenB,
                _ => Operation.OpenBoth
            });
        }
        return Idle(sample, Denial(command));
    }

    private bool ExpectedHatches(Reading sample) =>
        Expected(sample.HatchA, passage is Passage.A or Passage.Both) &&
        Expected(sample.HatchB, passage is Passage.B or Passage.Both);

    private bool Expected(Hatch hatch, bool requested) => requested
        ? hatch == Hatch.Open || (Current.Stage == Stage.Opening && hatch is Hatch.Opening or Hatch.Closed)
        : hatch == Hatch.Closed;

    private bool ConfirmedOpen(Reading sample) =>
        (passage == Passage.B || sample.HatchA == Hatch.Open) &&
        (passage == Passage.A || sample.HatchB == Hatch.Open);

    private static bool Healthy(Hatch hatch) =>
        hatch is Hatch.Closed or Hatch.Opening or Hatch.Open or Hatch.Closing;
    private static bool CanRelease(Reading sample) => sample.Closed && sample.VestibuleEmpty &&
        sample.ReleaseIsolationVerified && (sample.Pair.Stock || sample.Air is { ValvesClosed: true,
            A.Holding: true, B.Holding: true, Chamber.Holding: true });
    private static bool CanContain(Reading sample) => sample.VestibuleEmpty || sample.ChamberFitsOccupant;
    private static bool CanCondition(Reading sample) =>
        sample.PassageClear && CanContain(sample);
    private static bool Safe(Reading sample, Passage side) =>
        sample.PassageClear && (side == Passage.Both || sample.ChamberFitsOccupant) &&
        sample.Seal == Seal.Verified && sample.Air is { } air && air.Safe(side);
    private static string? Denial(Command command) =>
        command == Command.Observe ? null : "Command unavailable in this state";

    private Status Idle(Reading sample, string? reason)
    {
        bool ready = Safe(sample, Passage.Both) || Safe(sample, passage);
        return Publish(sample, ready ? Stage.Ready : sealSeen ? Stage.Sealed : Stage.Captured,
            reason: reason);
    }

    private Status Wait(Reading sample, Stage stage) => elapsed > 10
        ? Fault(sample, "Actuator feedback timeout") : Publish(sample, stage);

    private Status Fault(Reading sample, string reason) =>
        Publish(sample, Stage.Fault, Operation.Inhibit, reason);

    private Status Publish(Reading sample, Stage stage, Operation operation = Operation.None,
        string? reason = null, double dose = 0)
    {
        if (stage != Current.Stage) elapsed = 0;
        // The conveyor path bypasses the passage. Keep it available throughout
        // normal hatch and pressure cycles, including the actuation ticks.
        bool inService = stage is Stage.Captured or Stage.Sealed or Stage.Ready or
            Stage.Equalizing or Stage.Opening or Stage.Open or Stage.Closing;
        bool cargo = inService && operation != Operation.Inhibit &&
            sample.ConveyorsConnected && sample.Latch == Latch.Locked;
        return Current = new(stage, sample, cargo, operation, reason, dose);
    }
}
