using Hax.Collar;

namespace Hax.Docking;

// World, grid and block are non-recycled lifetime tokens supplied by the server.
public readonly record struct Port(long Grid, long Block, long Topology);
// A is local. Only the compact variant can use a native connector counterpart.
public readonly record struct Pair(long World, Port A, Port B, MateKind Mate, MateKind Local = MateKind.Collar, bool Telescoping = false)
{
    public bool Stock => Local == MateKind.Collar && Mate == MateKind.Connector150;
    public bool Walkthrough => Local == MateKind.Walkthrough && Mate == MateKind.Walkthrough;
    public bool Valid => (Walkthrough || Stock || (Local == MateKind.Collar && Mate == MateKind.Collar)) &&
        World > 0 && A is { Grid: > 0, Block: > 0, Topology: > 0 }
        && B is { Grid: > 0, Block: > 0, Topology: > 0 } && A.Grid != B.Grid && A.Block != B.Block;
}

public enum Latch { Unknown, Free, Engaging, Locked, Releasing, Broken }
public enum Hatch { Unknown, Closed, Opening, Open, Closing, Jammed, Destroyed, NotPresent }
public enum Seal { Unknown, Absent, Verified, Breached }
public enum Passage { None, A, B, Both }
public enum Command
{
    Observe, Capture, EqualizeA, EqualizeB, OpenA, OpenB, OpenBoth,
    Close, PrepareRelease, Unlock, Acknowledge, Cancel
}
public enum Operation
{
    None, Capture, Dose, OpenA, OpenB, OpenBoth, Close, Isolate, Unlock, Inhibit,
    CaptureWalkthrough, UnlockWalkthrough
}
public enum Stage
{
    Separated, Aligned, Capturing, Captured, Sealed, Equalizing, Ready,
    Opening, Open, Closing, Isolating, ReleaseReady, Releasing, Fault, Ended
}

// Locked means that the native constraint and both partner identities were checked.
// NativeCanConnect includes same-size connector eligibility, exact target and alignment.
// A clear hatch sweep and an empty vestibule are different observations.
public readonly record struct Reading(
    long Tick, Pair Pair, Alignment Alignment, bool Operational, bool Authorized,
    Latch Latch, Hatch HatchA, Hatch HatchB, bool SweepsClear, bool VestibuleEmpty,
    bool ConveyorsConnected, Seal Seal, Atmosphere? Air, bool ReleaseIsolationVerified,
    bool NativeCanConnect)
{
    public bool Closed => HatchA == Hatch.Closed && HatchB == (Pair.Stock ? Hatch.NotPresent : Hatch.Closed);
    // A straight transit can fit even when a person cannot shelter between the two irises.
    // Neither proof follows from alignment, pressure or a nominal model diameter.
    public bool PassageClearanceVerified { get; init; }
    public bool ChamberFitsOccupant { get; init; }

    // The large collars have a separate physical lock and level walking surface.
    // None of these observations may be inferred from the stock connector flag.
    public bool WalkthroughLockReady { get; init; }
    public bool WalkthroughLockVerified { get; init; }
    public bool ThresholdAligned { get; init; }
    public bool ThresholdClearanceVerified { get; init; }
    public bool PassageClear => PassageClearanceVerified && (!Pair.Walkthrough ||
        (ThresholdAligned && ThresholdClearanceVerified));
}

// Consume an operation immediately on the owner thread. It expires with the reading.
// Inhibit cancels requests and gas flow. It must never move a hatch or unlock a latch.
public readonly record struct Status(
    Stage Stage, Reading Measured, bool CargoEnabled, Operation Operation,
    string? Reason = null, double DosePaM3 = 0)
{
    // The arm must still check the physical stroke and swept clearance.
    public bool CanMoveArm => Measured.Pair.Telescoping && Stage is Stage.Aligned or Stage.Separated &&
        Operation == Operation.None && Measured.Latch == Latch.Free &&
        Measured.Closed && Measured.SweepsClear && Measured.VestibuleEmpty &&
        !Measured.ConveyorsConnected;
}

public enum Direction { None, AtoB, BtoA }

// All fields are bound to one authoritative item route, actor and transaction.
// Amounts use the same smallest native fixed-point item unit.
public readonly record struct Shipment(
    long Request, Direction Direction, long Actor, long FromInventory, long ToInventory,
    Guid Item, long Amount)
{
    public bool Valid => Request > 0 && Direction is Direction.AtoB or Direction.BtoA &&
        Actor > 0 && FromInventory > 0 && ToInventory > 0 && FromInventory != ToInventory &&
        Item != Guid.Empty && Amount > 0;
}
public readonly record struct Route(
    Shipment Shipment, bool Authorized, bool Reachable, bool FiltersAndSizeAllow,
    long Available, long Fits)
{
    public bool Allows => Shipment.Valid && Authorized && Reachable && FiltersAndSizeAllow &&
        Available >= Shipment.Amount && Fits >= Shipment.Amount;
}
