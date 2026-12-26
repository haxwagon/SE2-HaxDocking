using Hax.Docking;
using Hax.Collar;

int total = 0, passed = 0;
void Test(string name, Action check)
{
    total++;
    try { check(); passed++; Console.WriteLine($"PASS {name}"); }
    catch (Exception e) { Console.Error.WriteLine($"FAIL {name} {e}"); }
}
static void Require(bool ok)
{
    if (!ok) throw new Exception("Assertion failed");
}

var pair = new Pair(1, new(1, 3, 1), new(2, 4, 1), MateKind.Collar, Telescoping: true);
var pose = new Alignment(.05, 0, 0, 0, 0, .1, 0, 0, true, true);
var cabin = new Volume(20, 100_000, .21, 0, true, true);
var air = new Atmosphere(cabin, cabin with { CubicMeters = 3 }, cabin, true, 50_000, 40_000, 1000);
var approach = new Reading(1, pair, pose, true, true, Latch.Free, Hatch.Closed, Hatch.Closed,
    true, true, false, Seal.Absent, null, false, NativeCanConnect: true);
var held = approach with { Tick = 2, Latch = Latch.Locked, ConveyorsConnected = true, NativeCanConnect = false };
var sealedPair = held with { Tick = 3, Seal = Seal.Verified, Air = air,
    PassageClearanceVerified = true, ChamberFitsOccupant = true };
var shipment = new Shipment(1, Direction.AtoB, 1, 11, 12, Guid.NewGuid(), 4);
var route = new Route(shipment, true, true, true, 5, 4);

DockController Capture()
{
    var dock = new DockController(pair);
    var capture = dock.Step(approach, .1, Command.Capture);
    Require(capture.Operation == Operation.Capture && !capture.CargoEnabled);
    Require(dock.Step(held, .1).Stage == Stage.Captured);
    return dock;
}

Test("unsafe approaches refuse capture", () =>
{
    foreach (var bad in new[] { pose with { GapMeters = -.01 }, pose with { RollRadians = .1 },
        pose with { ClosingMetersPerSecond = 1 }, pose with { AngularRadiansPerSecond = .09 },
        pose with { Opposed = false }, pose with { Clearance = false }, pose with { YawRadians = double.NaN } })
        Require(new DockController(pair).Step(approach with { Alignment = bad }, .1,
            Command.Capture).Stage == Stage.Separated);
    Require(!(pair with { B = pair.B with { Grid = 1 } }).Valid);
    Require(new DockController(pair).Step(approach with { Authorized = false }, .1,
        Command.Capture).Stage == Stage.Fault);
});
Test("request does not imply a constraint", () =>
{
    var dock = new DockController(pair);
    Require(dock.Step(approach, .1).Stage == Stage.Aligned);
    dock.Step(approach with { Tick = 2 }, .1, Command.Capture);
    for (int i = 3; i <= 13; i++)
        Require(!dock.Step(held with { Tick = i, Latch = Latch.Engaging }, 1).CargoEnabled);
    Require(dock.Current.Stage == Stage.Fault);
});
Test("bad final capture geometry rejects a reported lock", () =>
{
    var dock = new DockController(pair);
    dock.Step(approach, .1, Command.Capture);
    var bad = held with { Alignment = pose with { Clearance = false } };
    Require(dock.Step(bad, .1).Stage == Stage.Fault && !dock.Current.CargoEnabled);
});
Test("lock independent of conveyor", () =>
{
    var dock = Capture();
    Require(!dock.Step(sealedPair with { ConveyorsConnected = false }, .1).CargoEnabled);
    Require(!dock.Reserve(dock.Current.Measured, route));
});
Test("bidirectional one-shot cargo with both hatches shut", () =>
{
    var dock = Capture();
    Require(dock.Reserve(held, route));
    Require(dock.TakeForCommit(held, route) == shipment);
    Require(!dock.TakeForCommit(held, route).HasValue && !dock.Reserve(held, route));
    var reverse = route with { Shipment = shipment with
        { Request = 2, Direction = Direction.BtoA, FromInventory = 12, ToInventory = 11 } };
    Require(dock.Reserve(held, reverse) && dock.TakeForCommit(held, reverse) == reverse.Shipment);
});
Test("route permissions and capacity checked twice", () =>
{
    foreach (var bad in new[] { route with { Authorized = false }, route with { Reachable = false },
        route with { FiltersAndSizeAllow = false }, route with { Available = 3 }, route with { Fits = 3 } })
    {
        var dock = Capture();
        Require(!dock.Reserve(held, bad) && dock.Reserve(held, route));
        Require(dock.TakeForCommit(held, bad) == null);
    }
});
Test("stale cargo refuses changed actor, lost link, and stale tick", () =>
{
    var dock = Capture();
    Require(dock.Reserve(held, route));
    Require(dock.TakeForCommit(held, route with { Shipment = shipment with { Actor = 42 } }) == null);
    dock = Capture();
    Require(dock.Reserve(held, route));
    Require(dock.TakeForCommit(held with { ConveyorsConnected = false }, route) == null);
    dock = Capture();
    Require(dock.Reserve(held, route));
    dock.Step(sealedPair, .1);
    Require(dock.TakeForCommit(held, route) == null);
});
Test("unknown or unstable atmosphere inhibits passage", () =>
{
    foreach (var unsafeReading in new[] { sealedPair with { Seal = Seal.Unknown }, sealedPair with { Air = null },
        sealedPair with { Air = air with { ValvesClosed = false } },
        sealedPair with { Air = air with { A = cabin with { Stable = false } } },
        sealedPair with { Air = air with { B = cabin with { OxygenFraction = .18 } } },
        sealedPair with { Air = air with { A = cabin with { PressurePa = double.NaN } } },
        sealedPair with { Air = air with { Chamber = cabin with { LeakPaM3PerSecond = 500 } } } })
        Require(Capture().Step(unsafeReading, .1, Command.OpenBoth).Operation != Operation.OpenBoth);
});
Test("metered flow bounded by volume, leakage, supply, recovery and time", () =>
{
    var low = air with { Chamber = air.Chamber with { PressurePa = 99_000, LeakPaM3PerSecond = 5 } };
    Require(low.Dose(Passage.A, .1) == 100);
    Require((low with { SupplyPaM3 = 20 }).Dose(Passage.B, .1) == 20);
    Require((low with { MaxFlowPaM3PerSecond = 4000 }).Dose(Passage.A, 1) == 3005);
    var high = air with { Chamber = air.Chamber with { PressurePa = 110_000 }, RecoveryCapacityPaM3 = 5 };
    Require(high.Dose(Passage.A, 1) == -5 && high.Dose(Passage.A, double.NaN) == 0);
});
Test("unverified player clearance allows cargo only", () =>
{
    var unverified = sealedPair with { PassageClearanceVerified = false };
    foreach (var action in new[] { Command.OpenBoth, Command.OpenA, Command.EqualizeA })
    {
        var status = Capture().Step(unverified, .1, action);
        Require(status.Stage == Stage.Sealed && status.Operation == Operation.None && status.CargoEnabled);
    }
});
Test("short chamber permits only compatible straight-through passage", () =>
{
    var compact = sealedPair with { ChamberFitsOccupant = false };
    foreach (var action in new[] { Command.OpenA, Command.OpenB })
        Require(Capture().Step(compact, .1, action).Operation == Operation.None);
    var transit = Capture();
    Require(transit.Step(compact, .1, Command.OpenBoth).Operation == Operation.OpenBoth);
    var unequal = compact with { Air = air with { B = cabin with { PressurePa = 80_000 } } };
    Require(Capture().Step(unequal, .1, Command.OpenBoth).Operation == Operation.None);
    var occupied = compact with { VestibuleEmpty = false };
    Require(Capture().Step(occupied, .1, Command.EqualizeA).Operation == Operation.None);
    var crossing = occupied with { Tick = 4, HatchA = Hatch.Open, HatchB = Hatch.Open };
    Require(transit.Step(crossing, .1, Command.Close).Operation == Operation.Inhibit);
});
Test("unequal cabins allow one side at a time", () =>
{
    var dock = Capture();
    var lower = cabin with { PressurePa = 80_000 };
    var different = air with { B = lower };
    var sample = sealedPair with { Air = different };
    Require(dock.Step(sample, .1, Command.OpenBoth).Operation == Operation.None);
    Require(dock.Step(sample with { Tick = 4 }, .1, Command.OpenA).Operation == Operation.OpenA);
    sample = sample with { HatchA = Hatch.Open, VestibuleEmpty = false };
    Require(dock.Step(sample with { Tick = 5 }, .1).Stage == Stage.Open);
    Require(dock.Step(sample with { Tick = 6 }, .1, Command.OpenB).Operation == Operation.None);
    Require(dock.Step(sample with { Tick = 7 }, .1, Command.Close).Operation == Operation.Close);
    sample = sample with { HatchA = Hatch.Closed };
    Require(dock.Step(sample with { Tick = 8 }, .1, Command.EqualizeB).Stage == Stage.Equalizing);
    var dose = dock.Step(sample with { Tick = 9 }, .1);
    Require(dose.Operation == Operation.Dose && dose.DosePaM3 == -100 && dose.CargoEnabled);
    Require(dock.Step(sample with { Tick = 10 }, .1, Command.OpenB).Stage == Stage.Equalizing);
    sample = sample with { Air = different with { Chamber = lower with { CubicMeters = 3 } } };
    Require(dock.Step(sample with { Tick = 11 }, .1).Stage == Stage.Ready);
    Require(dock.Step(sample with { Tick = 12 }, .1, Command.OpenB).Operation == Operation.OpenB);
});
Test("hatches require observed motion and confirmed closure", () =>
{
    var dock = Capture();
    Require(dock.Step(sealedPair, .1, Command.OpenBoth).Stage == Stage.Opening);
    var open = sealedPair with { HatchA = Hatch.Open, HatchB = Hatch.Open };
    Require(dock.Step(open with { Tick = 4, HatchB = Hatch.Opening }, .1).Stage == Stage.Opening);
    Require(dock.Step(open with { Tick = 5 }, .1, Command.Unlock).Stage == Stage.Open);
    Require(dock.Current.CargoEnabled && dock.Current.Operation == Operation.None);
    Require(dock.Step(open with { Tick = 6 }, .1, Command.Close).Stage == Stage.Closing);
    Require(dock.Step(open with { Tick = 7, HatchA = Hatch.Closing }, .1, Command.Unlock).Stage == Stage.Closing);
    Require(dock.Step(sealedPair with { Tick = 8 }, .1).Stage == Stage.Ready);
});
Test("normal release needs proof and physical separation", () =>
{
    var dock = Capture();
    Require(dock.Step(sealedPair, .1, Command.Unlock).Operation == Operation.None);
    Require(dock.Step(sealedPair with { Tick = 4 }, .1, Command.PrepareRelease).Operation == Operation.Isolate);
    Require(!dock.Current.CargoEnabled);
    Require(dock.Step(sealedPair with { Tick = 5 }, .1, Command.Unlock).Stage == Stage.Isolating);
    var isolated = sealedPair with { ReleaseIsolationVerified = true };
    Require(dock.Step(isolated with { Tick = 6 }, .1).Stage == Stage.ReleaseReady);
    Require(dock.Step(isolated with { Tick = 7 }, .1, Command.Unlock).Operation == Operation.Unlock);
    Require(dock.Step(isolated with { Tick = 8, Latch = Latch.Releasing }, .1).Stage == Stage.Releasing);
    Require(dock.Step(isolated with { Tick = 9, Latch = Latch.Free }, .1).Stage == Stage.Separated);
});
Test("unstable pressure vetoes release even after ready", () =>
{
    var dock = Capture();
    dock.Step(sealedPair, .1, Command.PrepareRelease);
    var isolated = sealedPair with { Tick = 4, ReleaseIsolationVerified = true };
    Require(dock.Step(isolated, .1).Stage == Stage.ReleaseReady);
    var unstable = isolated with { Tick = 5, Air = air with { A = cabin with { Stable = false } } };
    Require(dock.Step(unstable, .1, Command.Unlock).Operation != Operation.Unlock);
});
Test("faults invalidate transfers and never unlock", () =>
{
    foreach (var fault in new[] { sealedPair with { Latch = Latch.Free }, sealedPair with { Seal = Seal.Breached },
        sealedPair with { Operational = false }, sealedPair with { SweepsClear = false },
        sealedPair with { HatchB = Hatch.Jammed }, sealedPair with { HatchA = Hatch.Destroyed },
        sealedPair with { Pair = pair with { A = pair.A with { Topology = 2 } } },
        sealedPair with { Pair = pair with { B = pair.B with { Block = 5 } } } })
    {
        var dock = Capture();
        Require(dock.Reserve(held, route));
        var status = dock.Step(fault, .1, Command.Unlock);
        Require(status.Stage == Stage.Fault && status.Operation == Operation.Inhibit &&
            !status.CargoEnabled && dock.TakeForCommit(held, route) == null);
        Require(dock.Step(sealedPair with { Tick = 4 }, .1, Command.Unlock).Stage == Stage.Fault);
    }
});
Test("occupancy blocks release", () => Require(Capture().Step(sealedPair with
    { VestibuleEmpty = false }, .1, Command.PrepareRelease).Stage == Stage.Fault));
Test("lost seal during passage faults without motion", () =>
{
    var dock = Capture();
    dock.Step(sealedPair, .1, Command.OpenB);
    var status = dock.Step(sealedPair with { Tick = 4, HatchB = Hatch.Open, Seal = Seal.Unknown }, .1);
    Require(status.Stage == Stage.Fault && status.Operation == Operation.Inhibit);
});
Test("locked reload quarantines until revalidated", () =>
{
    var dock = new DockController(pair);
    Require(dock.Step(sealedPair, .1, Command.OpenBoth).Stage == Stage.Fault);
    Require(!dock.Current.CargoEnabled);
    var recovery = dock.Step(held with { Tick = 4 }, .1, Command.Acknowledge);
    Require(recovery.Stage == Stage.Captured && recovery.Operation == Operation.None);
    Require(dock.Step(held with { Tick = 5 }, .1, Command.OpenBoth).Operation == Operation.None);
});
Test("duplicate tick and unload expire work", () =>
{
    var dock = Capture();
    Require(dock.Step(held, .1).Stage == Stage.Fault);
    dock = Capture();
    Require(dock.Reserve(held, route));
    dock.EndWorld();
    Require(!dock.TakeForCommit(held, route).HasValue && dock.Step(sealedPair, .1).Stage == Stage.Ended);
});
Test("unknown mate or failed native checks never request a lock", () =>
{
    Require(!(pair with { Mate = MateKind.Unknown }).Valid);
    foreach (var mate in new[] { MateKind.Collar, MateKind.Connector150 })
    {
        var target = pair with { Mate = mate };
        var unready = approach with { Pair = target, NativeCanConnect = false,
            HatchB = target.Stock ? Hatch.NotPresent : Hatch.Closed };
        Require(new DockController(target).Step(unready, .1, Command.Capture).Operation == Operation.None);
    }
});
Test("unsupported and obsolete mate identities fail closed", () =>
{
    foreach (var unsupported in new[] { (MateKind)2, (MateKind)999 })
    {
        var invalid = pair with { Mate = unsupported };
        var status = new DockController(invalid).Step(approach with { Pair = invalid }, .1, Command.Capture);
        Require(!invalid.Valid && !status.CargoEnabled && status.Operation == Operation.Inhibit);
    }
});
{
    var target = pair with { Mate = MateKind.Connector150 };
    var free = approach with { Pair = target, HatchB = Hatch.NotPresent };
    var joint = held with { Pair = target, HatchB = Hatch.NotPresent };
    Test("Connector150 uses native lock, gated cargo and isolated release", () =>
    {
        var dock = new DockController(target);
        Require(dock.Step(free, .1, Command.Capture).Operation == Operation.Capture);
        Require(!dock.Current.CanMoveArm && !dock.Current.CargoEnabled);
        Require(dock.Step(joint, .1).CargoEnabled);
        Require(!dock.Reserve(joint, route with { Reachable = false }));
        Require(dock.Reserve(joint, route) && dock.TakeForCommit(joint, route) == shipment);
        Require(dock.Step(joint with { Tick = 3 }, .1, Command.PrepareRelease).Operation == Operation.Isolate);
        Require(!dock.Current.CargoEnabled && !dock.Current.CanMoveArm);
        Require(dock.Step(joint with { Tick = 4 }, .1, Command.Unlock).Stage == Stage.Isolating);
        var safe = joint with { ReleaseIsolationVerified = true };
        Require(dock.Step(safe with { Tick = 5 }, .1).Stage == Stage.ReleaseReady);
        Require(dock.Step(safe with { Tick = 6 }, .1, Command.Unlock).Operation == Operation.Unlock);
        Require(!dock.Current.CanMoveArm);
        Require(dock.Step(free with { Tick = 7, ReleaseIsolationVerified = true }, .1).CanMoveArm);
    });
    Test("Connector150 never exposes passage or assumes a second hatch", () =>
    {
        var dock = new DockController(target);
        dock.Step(free, .1, Command.Capture);
        long tick = 2;
        foreach (var action in new[] { Command.OpenA, Command.OpenB, Command.OpenBoth,
            Command.EqualizeA, Command.EqualizeB })
        {
            var status = dock.Step(joint with { Tick = tick++, Air = air }, .1, action);
            Require(status.Stage == Stage.Captured && status.Operation == Operation.None);
        }
        Require(dock.Step(joint with { Tick = tick, Air = air, Seal = Seal.Verified }, .1,
            Command.OpenBoth).Stage == Stage.Fault);
        foreach (var bad in new[] { free with { HatchA = Hatch.Open }, free with { HatchB = Hatch.Closed },
            free with { HatchB = Hatch.Unknown }, approach })
            Require(new DockController(target).Step(bad, .1, Command.Capture).Stage == Stage.Fault);
    });
}
Test("arm motion needs a clear, idle, disconnected face", () =>
{
    Require(!default(Status).CanMoveArm);
    var dock = new DockController(pair);
    Require(dock.Step(approach, .1).CanMoveArm);
    Require(!dock.Step(approach with { Tick = 2, ConveyorsConnected = true }, .1).CanMoveArm);
    Require(!dock.Step(approach with { Tick = 3 }, .1, Command.Capture).CanMoveArm);
    Require(!dock.Step(held with { Tick = 4 }, .1).CanMoveArm);
    Require(!dock.Step(approach with { Tick = 5 }, .1).CanMoveArm);
    dock.EndWorld();
    Require(!dock.Current.CanMoveArm);
});
var parked = new ArmReading(0,0,true,true,true);
Test("travel blocks capture until detent and brake are confirmed", () =>
{
    var arm = new TelescopingArm(pair);
    var dock = new DockController(pair);
    var start = dock.Step(arm.Gate(approach, parked, ArmCommand.Extend), .1, Command.Capture);
    Require(start.Operation == Operation.None);
    var run = arm.Step(start, parked, ArmCommand.Extend);
    Require(run is { Mode: ArmMode.Move, Target: .25, Speed: .75, ReadyForLock: false });
    var moving = parked with { Extension = .15, Speed = .1, BrakeEngaged = false };
    var live = approach with { Tick = 2 };
    var status = dock.Step(arm.Gate(live,moving,ArmCommand.Hold), .1, Command.Capture);
    Require(status.Operation == Operation.None && arm.Step(status,moving).Mode == ArmMode.Move);
    var there = parked with { Extension = .25 };
    live = live with { Tick = 3 };
    status = dock.Step(arm.Gate(live,there,ArmCommand.Hold), .1, Command.Capture);
    Require(status.Operation == Operation.None && arm.Step(status,there).Mode == ArmMode.Brake);
    live = live with { Tick = 4 };
    Require(dock.Step(arm.Gate(live,there,ArmCommand.Hold), .1, Command.Capture).Operation == Operation.Capture);
});
Test("no motion while locked, jammed, obstructed, stale or unloaded", () =>
{
    var arm = new TelescopingArm(pair);
    var dock = Capture();
    Require(arm.Step(dock.Current,parked,ArmCommand.Extend).Mode == ArmMode.Inhibit);
    var failed = arm.Gate(sealedPair,parked with { BrakeEngaged = false },ArmCommand.Hold);
    Require(dock.Step(failed,.1).Stage == Stage.Fault);
    var idle = new DockController(pair).Step(approach,.1);
    foreach (var blocked in new[] { parked with { StrokeClear = false }, parked with { StrokeClear = null },
        parked with { DriveHealthy = false }, parked with { Extension = double.NaN } })
        Require(new TelescopingArm(pair).Step(idle,blocked,ArmCommand.Extend).Mode == ArmMode.Inhibit);
    arm = new TelescopingArm(pair);
    Require(arm.Step(idle,parked,ArmCommand.Extend).Mode == ArmMode.Move);
    Require(arm.Step(idle,parked).Mode == ArmMode.Inhibit);
    arm.EndWorld();
    Require(!arm.Gate(approach,parked,ArmCommand.Hold).NativeCanConnect);
});
Test("retract, stop halfway and resume with explicit input", () =>
{
    var arm = new TelescopingArm(pair);
    var dock = new DockController(pair);
    Status Read(long t) => dock.Step(approach with {Tick = t},.1);
    var output = arm.Step(Read(1), parked with {Extension = 1}, ArmCommand.Retract);
    Require(output.Target == .75 && output.Speed < 0);
    var mid = parked with {Extension = .85};
    Require(arm.Step(Read(2),mid with {StrokeClear = false}).Mode == ArmMode.Inhibit);
    Require(!arm.Step(Read(3),mid).ReadyForLock);
    Require(arm.Step(Read(4),mid,ArmCommand.Retract).Target == .75);
});

var walkPair = pair with { Local = MateKind.Walkthrough, Mate = MateKind.Walkthrough };
var deckA = new PortPose(default, Vec3.ZAxis, Vec3.YAxis, default, default, default);
var deckB = deckA with { Outward = -Vec3.ZAxis };
var walkApproach = approach with
{
    Pair = walkPair, NativeCanConnect = false, WalkthroughLockReady = true,
    ThresholdAligned = WalkthroughLayout.ThresholdAligned(deckA, deckB),
    Alignment = WalkthroughLayout.Measure(walkPair.Mate, deckA, deckB, true, true)
};
Test("fixed variants have no drive and can still lock", () =>
{
    foreach (var example in new[] { approach, walkApproach })
    {
        var fixedPair = example.Pair with { Telescoping = false };
        var sample = example with { Pair = fixedPair };
        var dock = new DockController(fixedPair);
        var idle = dock.Step(sample,.1);
        Require(!idle.CanMoveArm);
        Require(new TelescopingArm(fixedPair).Step(idle,parked,ArmCommand.Extend).Mode == ArmMode.Inhibit);
        Require(dock.Step(sample with { Tick=2 },.1,Command.Capture).Operation ==
            (fixedPair.Walkthrough ? Operation.CaptureWalkthrough : Operation.Capture));
    }
});
Test("both drives reach two metres in quarter-metre steps", () =>
{
    foreach (var sample in new[] { approach, walkApproach })
    {
        var dock = new DockController(sample.Pair);
        var arm = new TelescopingArm(sample.Pair);
        long tick = 0;
        for(int n=0;n<8;n++)
        {
            var idle = dock.Step(sample with { Tick=++tick },.1);
            var go = arm.Step(idle,parked with { Extension=n*.25 },ArmCommand.Extend);
            Require(go.Mode==ArmMode.Move && go.Target==(n+1)*.25);
            var at = parked with { Extension=(n+1)*.25 };
            Require(arm.Step(dock.Step(sample with { Tick=++tick },.1),at).Mode==ArmMode.Brake);
        }
        Require(TelescopingArm.Secured(parked with { Extension=2 }));
        Require(!TelescopingArm.Secured(parked with { Extension=2.25 }));
    }
});
var walkLock = walkApproach with { Tick = 2, Latch = Latch.Locked, WalkthroughLockReady = false,
    WalkthroughLockVerified = true, ConveyorsConnected = true };
var walkway = walkLock with { Tick = 3, Air = air, Seal = Seal.Verified,
    PassageClearanceVerified = WalkthroughLayout.FitsStanding(.90, 1.74, 0, .05),
    ChamberFitsOccupant = true, ThresholdClearanceVerified = true };
DockController WalkCapture()
{
    var dock = new DockController(walkPair);
    Require(dock.Step(walkApproach, .1, Command.Capture).Operation == Operation.CaptureWalkthrough);
    return dock;
}
Test("walk-through lock refuses mixed partners in either direction", () =>
{
    foreach (var kind in new[] { MateKind.Collar, MateKind.Connector150, MateKind.Unknown })
    foreach (var mixed in new[] { walkPair with { Local = kind }, walkPair with { Mate = kind } })
    {
        var dock = new DockController(mixed);
        var status = dock.Step(walkApproach with { Pair = mixed, NativeCanConnect = true }, .1, Command.Capture);
        Require(!mixed.Valid && status.Stage == Stage.Fault && !status.CargoEnabled);
    }
});
Test("stock eligibility cannot substitute for walk-through lock or deck alignment", () =>
{
    foreach (var invalid in new[] { walkApproach with { WalkthroughLockReady = false },
        walkApproach with { ThresholdAligned = false } })
        Require(new DockController(walkPair).Step(invalid with { NativeCanConnect = true }, .1,
            Command.Capture).Operation == Operation.None);
    Require(WalkCapture().Step(walkLock with { WalkthroughLockVerified = false }, .1).Stage == Stage.Fault);
    Require(WalkCapture().Step(walkLock with { ThresholdAligned = false }, .1).Stage == Stage.Fault);
    var contradictory = walkApproach with { WalkthroughLockVerified = true };
    Require(new DockController(walkPair).Step(contradictory, .1, Command.Capture).Stage == Stage.Fault);
});
Test("all compatible fixed and extending pairs support both directions only over a live route", () =>
{
    foreach(var extending in new[]{false,true})
    foreach(var mate in new[]{MateKind.Collar,MateKind.Connector150,MateKind.Walkthrough})
    {
        bool crew=mate==MateKind.Walkthrough;
        var link=(crew?walkPair:pair) with {Mate=mate,Telescoping=extending};
        var doors=link.Stock?Hatch.NotPresent:Hatch.Closed;
        var available=(crew?walkApproach:approach) with {Pair=link,HatchB=doors};
        var locked=(crew?walkLock:held) with {Pair=link,HatchB=doors};
        var dock=new DockController(link);
        Require(dock.Step(available,.1,Command.Capture).Operation==
            (crew?Operation.CaptureWalkthrough:Operation.Capture));
        Require(dock.Step(locked,.1).CargoEnabled);
        foreach(var reverse in new[]{false,true})
        {
            var order=reverse?shipment with {Request=2,Direction=Direction.BtoA,
                FromInventory=shipment.ToInventory,ToInventory=shipment.FromInventory}:shipment;
            var path=route with {Shipment=order};
            Require(!dock.Reserve(locked,path with {Reachable=false}));
            Require(!dock.Reserve(locked,path with {Authorized=false}));
            Require(dock.Reserve(locked,path) && dock.TakeForCommit(locked,path)==order);
        }
        var queued=route with {Shipment=shipment with {Request=3}};
        Require(dock.Reserve(locked,queued));
        var cut=locked with {Tick=locked.Tick+1,ConveyorsConnected=false};
        Require(!dock.Step(cut,.1).CargoEnabled && dock.TakeForCommit(cut,queued)==null);
    }
});
Test("both cargo directions stay available through every normal hatch cycle", () =>
{
    foreach (bool crew in new[] { false, true })
    foreach (bool extending in new[] { false, true })
    foreach (var open in new[] { Command.OpenA, Command.OpenB, Command.OpenBoth })
    {
        var link = (crew ? walkPair : pair) with { Telescoping = extending };
        var dock = new DockController(link);
        var start = (crew ? walkApproach : approach) with { Pair = link };
        var ready = (crew ? walkway : sealedPair) with { Pair = link };
        Require(dock.Step(start, .1, Command.Capture).Stage == Stage.Capturing);
        Require(dock.Step((crew ? walkLock : held) with { Pair = link }, .1).CargoEnabled);
        long tick = 2, request = 0;
        void Check(Hatch state, Command command, Stage stage)
        {
            var live = ready with {
                Tick = ++tick,
                HatchA = open == Command.OpenB ? Hatch.Closed : state,
                HatchB = open == Command.OpenA ? Hatch.Closed : state,
                VestibuleEmpty = state != Hatch.Open
            };
            var status = dock.Step(live, .1, command);
            Require(status.Stage == stage && status.CargoEnabled);
            foreach (bool reverse in new[] { false, true })
            {
                var order = shipment with {
                    Request = ++request, Direction = reverse ? Direction.BtoA : Direction.AtoB,
                    FromInventory = reverse ? 12 : 11, ToInventory = reverse ? 11 : 12
                };
                var path = route with { Shipment = order };
                Require(!dock.Reserve(live, path with { Reachable = false }));
                Require(dock.Reserve(live, path) && dock.TakeForCommit(live, path) == order);
            }
        }
        Check(Hatch.Closed, open, Stage.Opening);
        Check(Hatch.Opening, Command.Observe, Stage.Opening);
        Check(Hatch.Open, Command.Observe, Stage.Open);
        Check(Hatch.Open, Command.Close, Stage.Closing);
        Check(Hatch.Closing, Command.Observe, Stage.Closing);
        Check(Hatch.Closed, Command.Observe, Stage.Ready);
    }
});
Test("an open passage cannot bypass loss of the cargo route or lock", () =>
{
    var dock = Capture();
    dock.Step(sealedPair, .1, Command.OpenBoth);
    var open = sealedPair with { Tick = 4, HatchA = Hatch.Open, HatchB = Hatch.Open };
    Require(dock.Step(open, .1).CargoEnabled && dock.Reserve(open, route));
    var cut = open with { ConveyorsConnected = false };
    Require(dock.TakeForCommit(cut, route) == null);
    Require(dock.Step(cut with { Tick = 5 }, .1).Stage == Stage.Open && !dock.Current.CargoEnabled);
    Require(dock.Step(open with { Tick = 6, Latch = Latch.Free }, .1).Stage == Stage.Fault);
    Require(!dock.Current.CargoEnabled);
});
Test("walk-through cargo expires on lost lock or replaced port", () =>
{
    var dock = WalkCapture();
    Require(dock.Step(walkLock, .1).CargoEnabled && dock.Reserve(walkLock, route));
    Require(dock.TakeForCommit(walkLock with { Pair = pair }, route) == null);
    Require(dock.Reserve(walkLock, route with { Shipment = shipment with { Request = 2 } }));
    var lost = dock.Step(walkway with { WalkthroughLockVerified = false }, .1);
    Require(lost.Stage == Stage.Fault && !lost.CargoEnabled && !dock.Reserve(walkLock, route));
});
Test("walk-through opening requires floor, full-body, gasket and atmosphere evidence", () =>
{
    foreach (var invalid in new[] { walkway with { PassageClearanceVerified = false },
        walkway with { ThresholdClearanceVerified = false }, walkway with { Seal = Seal.Unknown },
        walkway with { Air = null }, walkway with { Air = air with { B = cabin with { PressurePa = 80_000 } } } })
        Require(WalkCapture().Step(invalid, .1, Command.OpenBoth).Operation != Operation.OpenBoth);
    var dock = WalkCapture();
    Require(dock.Step(walkway, .1, Command.OpenBoth).Operation == Operation.OpenBoth);
    var open = walkway with { Tick = 4, HatchA = Hatch.Open, HatchB = Hatch.Open };
    Require(dock.Step(open, .1, Command.Unlock).Stage == Stage.Open && dock.Current.CargoEnabled);
    Require(dock.Step(open with { Tick = 5, ThresholdClearanceVerified = false }, .1).Stage == Stage.Fault);
    Require(!dock.Current.CargoEnabled);
});
Test("walk-through release requires measured isolation and its own actuator", () =>
{
    var dock = WalkCapture();
    Require(dock.Step(walkway, .1, Command.PrepareRelease).Operation == Operation.Isolate);
    Require(dock.Step(walkway with { Tick = 4 }, .1, Command.Unlock).Stage == Stage.Isolating);
    var isolated = walkway with { Tick = 5, ReleaseIsolationVerified = true };
    Require(dock.Step(isolated, .1).Stage == Stage.ReleaseReady);
    Require(dock.Step(isolated with { Tick = 6 }, .1, Command.Unlock).Operation == Operation.UnlockWalkthrough);
    Require(dock.Step(isolated with { Tick = 7, Latch = Latch.Free, WalkthroughLockVerified = false,
        ConveyorsConnected = false }, .1).Stage == Stage.Separated);
});
Test("walk-through arm cannot capture while extending or between detents", () =>
{
    var arm = new TelescopingArm(walkPair);
    Require(!arm.Gate(walkApproach, parked, ArmCommand.Extend).WalkthroughLockReady);
    Require(!arm.Gate(walkApproach, parked with { Extension = .1 }, ArmCommand.Hold).WalkthroughLockReady);
    Require(arm.Gate(walkApproach, parked, ArmCommand.Hold).WalkthroughLockReady);
});

Test("maximum drive covers two metres each way in one second with intermediate checks", () =>
{
    var rig=new DockMotion(true);
    Require(rig.Speed==2);
    foreach(double target in new[]{2d,0d}){
        Require(rig.Go(target,false));
        for(int i=0;i<4;i++){
            var start=rig.Pose;
            Require(rig.TryAdvance(.25,false,next=>DockClearance.Samples(start,next)==20));
        }
        Require(!rig.Moving && rig.Position==target);
    }
    Require(DockClearance.Samples(new(0,0),new(1d/30,0))==2);
    Require(DockClearance.Samples(new(2,0),new(2,.25))==60);
});
Test("placed dock target, speed, limits, reversal and emergency stop", () =>
{
    var rig = new DockMotion(true);
    rig.SetSpeed(.1);
    rig.SetLimits(0, 1.5);
    Require(rig.Go(2, false) && rig.Target == 1.5);
    for (int i = 0; i < 20; i++) rig.Advance(.1, false);
    Require(Math.Abs(rig.Position - .2) < 1e-6 && !rig.ToggleHatch());
    rig.SetLimits(.1, .5);
    Require(rig.Target == .5 && rig.Go(0, false) && rig.Velocity < 0);
    rig.Advance(.1, false);
    rig.Stop();
    Require(!rig.Moving && rig.Position == rig.Target && !rig.Go(.5, true));
    Require(rig.Go(.5, false));
    rig.Advance(.1, true);
    Require(!rig.Moving && !rig.Go(double.NaN, false));
    Require(rig.Go(0, false));
    for (int i = 0; i < 20; i++) rig.Advance(.1, false);
    Require(rig.Position == .1 && !rig.Moving);
});
Test("edited stops drive to the nearest bound and preserve physical pose on save",()=>{
    var rig=new DockMotion(true);
    rig.SetSpeed(1);
    rig.SetLimits(.75,1.75);
    Require(rig.Position==0 && rig.Target==.75 && !rig.ToggleHatch());
    rig.Advance(.125,false);
    var text=DockSave.Capture(rig,1,false).Write("test",1);
    Require(DockSave.TryRead(text,1,out var state));
    var restored=new DockMotion(true);
    restored.Restore(state);
    Require(restored.Position==.125 && restored.Target==.75);
    for(int i=0;i<8;i++)restored.Advance(.125,false);
    Require(restored.Position==.75&&!restored.Moving);
    restored.SetLimits(.25,.5);
    Require(restored.Position==.75 && restored.Target==.5);
    Require(!restored.TryAdvance(.1,false,_=>false)&&restored.Position==.75&&!restored.Moving);
    Require(DockSave.Capture(restored,.5,false).Valid(true));
    Require(restored.Go(2,false));
    restored.Advance(.25,false);
    Require(restored.Position==.5);
    restored.SetLimits(.375,.375);
    restored.Advance(.25,false);
    Require(restored.Position==.375&&!restored.Moving);
    restored.SetLimits(0,2);
    Require(!restored.Moving);
    Require(!(state with { Extension=2.01 }).Valid(true));
    Require(!(state with { Target=.25 }).Valid(true));
});
Test("fixed and telescoping hatches stop and reverse independently", () =>
{
    foreach (var slide in new[] { false, true })
    {
        var rig = new DockMotion(slide);
        Require(rig.ToggleHatch() && !rig.Go(2, false));
        rig.Advance(.25, true);
        rig.Stop();
        rig.Advance(.25, false);
        Require(rig.Closed == .25 && rig.ToggleHatch());
        rig.Advance(.25, true);
        Require(rig.Closed == 0 && !rig.Cycling && rig.Go(2, false) == slide);
    }
});
Test("all dock variants reload closed, open and interrupted shutter positions",()=>{
    for(int i=0;i<4;i++){
        bool slides=(i&1)!=0;
        var rig=new DockMotion(slides);
        double target=slides?1.25:0;
        void RoundTrip(){
            var state=DockSave.Capture(rig,target,false);
            string record=state.Write("ship · 港",i);
            Require(DockSave.TryRead(record,i,out var read) && read==state);
            Require(read.Write(record,i)==record && DockSave.Strip(record)=="ship · 港");
            Require(!DockSave.TryRead(record,i^2,out _));
            var loaded=new DockMotion(slides);
            loaded.Restore(read);
            Require(DockSave.Capture(loaded,read.Setpoint,read.ReturnHome)==state);
            rig=loaded;
        }
        RoundTrip();
        Require(rig.SetHatch(true));
        rig.Advance(.125,false);RoundTrip();
        Require(rig.Cycling && rig.Closing && rig.Closed==.125);
        for(int j=0;j<4;j++)rig.Advance(.25,false);
        RoundTrip();
        Require(rig.Closed==1 && !rig.Cycling);
        Require(rig.SetHatch(false));rig.Advance(.25,false);rig.Stop();
        RoundTrip();rig.Advance(.1,false);
        Require(rig.Closed==.75 && !rig.Cycling && !rig.Closing);
    }
});
Test("telescoping save restores exact stroke, motor, limits and independent setpoint",()=>{
    var rig=new DockMotion(true);
    rig.SetSpeed(.625);
    Require(rig.Go(1.5,false));
    for(int i=0;i<4;i++)rig.Advance(.25,false);
    rig.SetLimits(.25,1.75);
    foreach(int variant in new[]{1,3}){
        var record=DockSave.Capture(rig,1.375,false).Write("Dock",variant);
        Require(DockSave.TryRead(record,variant,out var saved));
        var loaded=new DockMotion(true);
        loaded.Restore(saved);
        Require(loaded.Position==.625 && loaded.Target==1.5 && loaded.Speed==.625 && saved.Setpoint==1.375);
        Require(loaded.Minimum==.25 && loaded.Maximum==1.75 && loaded.Velocity==.625);
        loaded.Advance(.2,false);
        Require(loaded.Position==.75 && loaded.Go(.25,false));
        var reverse=DockSave.Capture(loaded,1.375,false);
        loaded.Restore(reverse);
        Require(loaded.Velocity==-.625);
        loaded.Advance(.1,true);
        Require(!loaded.Moving && loaded.Position==.75);
        loaded.Restore(reverse);
        Require(!loaded.TryAdvance(.1,false,_=>false) && loaded.Position==.75 && !loaded.Moving);
        var stopped=DockSave.Capture(loaded,1.375,false);
        loaded.Restore(stopped);
        loaded.Advance(.25,false);
        Require(loaded.Position==.75);
    }
});
Test("save records stay independent on identical docks and preserve a reset in progress",()=>{
    var records=new List<string>();
    for(int i=1;i<=12;i++){
        var rig=new DockMotion(true);
        Require(rig.Go(i*.125,false));
        for(int j=0;j<20 && rig.Moving;j++)rig.Advance(.25,false);
        Require(rig.SetHatch(true));rig.Advance(.25,false);Require(rig.SetHatch(false));
        records.Add(DockSave.Capture(rig,2,true).Write("Dock",1));
    }
    for(int i=12;i>0;i--){
        Require(DockSave.TryRead(records[i-1],1,out var read) && read.Extension==i*.125 &&
            read.ReturnHome && read.Cycling && !read.Closing && read.Closed==.25);
    }
});
Test("old saves, truncated data, invalid ranges and incompatible variants are ignored",()=>{
    var start=DockSave.Capture(new DockMotion(true),2,false);
    var txt=start.Write("dock",1);
    foreach(var bad in new string?[]{null,"","dock",txt[..^2],txt[..^2]+"?!",txt.Replace("Dock1","Dock2")})
        Require(!DockSave.TryRead(bad,1,out _));
    Require(!(start with{Closed=double.NaN}).Valid(true));
    Require(!(start with{Extension=2.1}).Valid(true));
    Require(!(start with{Speed=double.PositiveInfinity}).Valid(true));
    Require(!(start with{Target=-.1}).Valid(true));
    Require(!(start with{Minimum=.5,Maximum=.25}).Valid(true));
    Require(!(start with{Minimum=.5,Target=.25}).Valid(true));
    Require(!(start with{Cycling=true,Closing=true,Target=1}).Valid(true));
    Require(!start.Valid(false));
});
Test("fixed and telescoping irises share the face recess in both dock sizes",()=>{
    static void Near(double a,double b)=>Require(Math.Abs(a-b)<1e-9);
    var fixedPose=new DockPose(0,1);
    Require(fixedPose.IrisPlane(0)==fixedPose.IrisPlane(1));
    Require(fixedPose.IrisPlane(0)+.375 is >.045 and <.046);
    Require(fixedPose.IrisPlane(2)==fixedPose.IrisPlane(3));
    Near(fixedPose.IrisPlane(2)+.625,-WalkthroughLayout.HatchZ);
    foreach(double closed in new[]{0,.25,.5,.75,1}){
        var pose=new DockPose(0,closed);
        var plane=pose.IrisPlane(2);
        Near(plane,-.58055);
        Require(DockClearance.CrossesShutter(0,0,-.8,0,0,-.45,plane,true));
        Require(DockClearance.CrossesShutter(0,0,-.45,0,0,-.8,plane,true));
        Require(!DockClearance.CrossesShutter(0,0,-.2,0,0,.2,plane,true));
    }
    foreach(int variant in new[]{1,3})
    for(int i=0;i<=200;i++){
        var pose=new DockPose(i*.01,1);
        var face=(variant==1?-.375:-.625)-pose.Extension;
        var plane=pose.IrisPlane(variant);
        Require(plane-face is >.04 and <.05);
        Require(DockClearance.CrossesShutter(0,0,face-.1,0,0,face+.2,plane,variant==3));
        Require(!DockClearance.CrossesShutter(0,0,face+.1,0,0,1,plane,variant==3));
        Require(pose.IrisPlane(variant-1)==fixedPose.IrisPlane(variant));
        Near(plane+pose.Extension,pose.IrisPlane(variant-1));
    }
    Require(DockClearance.SupportsRider(0,0,.04,false));
    Require(!DockClearance.SupportsRider(0,0,-.25,true));
    Require(!DockClearance.SupportsRider(.4,0,.04,false));
});
Test("passage head saves its own iris and intercepts only the rectangular opening",()=>{
    foreach(int i in new[]{4,5}){
        var motion=new DockMotion(false);
        Require(motion.SetHatch(true));
        motion.Advance(.25,false);
        var state=DockSave.Capture(motion,0,false);
        var text=state.Write("Head",i);
        Require(DockSave.TryRead(text,i,out var loaded)&&loaded==state);
        Require(!DockSave.TryRead(text,i^1,out _));
        Require(DockClearance.CrossesHead(0,0,1,0,0,0,i==5));
        Require(DockClearance.CrossesHead(.2,.9,0,.2,.9,1,i==5)==(i==5));
        Require(DockClearance.CrossesHead(.74,1.24,1,.74,1.24,0,i==5)==(i==5));
        Require(!DockClearance.CrossesHead(.76,0,1,.76,0,0,i==5));
        Require(!DockClearance.CrossesHead(0,0,0,0,0,.51,i==5));
    }
});
Test("retracted hatch cycles retain the native housing and never spawn piston sleeves",()=>{
    foreach(var (extension,closed,expected) in new[]{
        (0d,0d,DockAssembly.Original),(0d,1d,DockAssembly.Closed),
        (2d,0d,DockAssembly.Extended),(2d,1d,DockAssembly.ExtendedClosed),
        (.6,0d,DockAssembly.TravelOpen),(.6,1d,DockAssembly.TravelClosed),
        (0d,.4,DockAssembly.Bare),(2d,.6,DockAssembly.Bare),(.9,.5,DockAssembly.Bare)
    }){
        var pose=new DockPose(extension,closed);
        Require(pose.Assembly==expected);
        Require(pose.SeparateBlades==(closed>0 && closed<1));
        Require(pose.NativeHousing==(extension==0));
        Require(pose.SeparateSleeves==(extension>0 && (pose.SeparateBlades || extension<2)));
    }
});
Test("explicit hatch commands are repeatable and respect the arm interlock", () =>
{
    foreach (bool slide in new[] {false,true})
    {
        var rig=new DockMotion(slide);
        Require(rig.SetHatch(false) && !rig.Cycling);
        Require(rig.SetHatch(true));
        rig.Advance(.25,false);
        Require(rig.SetHatch(true) && rig.Closing && rig.Closed==.25);
        Require(rig.SetHatch(false) && !rig.Closing);
        rig.Advance(.25,false);
        Require(!rig.Cycling && rig.Closed==0);
        if(slide)Require(rig.Go(2,false) && !rig.SetHatch(true));
    }
});
Test("blocked hatch and piston steps cannot change the last accepted collision pose",()=>{
    var drive=new DockMotion(true);
    Require(drive.Go(2,false));
    drive.Advance(.1,false);
    var start=drive.Pose;
    Require(!drive.TryAdvance(.1,false,_=>false) && !drive.Moving && start==drive.Pose);
    Require(drive.SetHatch(true));
    Require(!drive.TryAdvance(.1,false,_=>false) && !drive.Cycling && start==drive.Pose);
    Require(drive.Go(0,false));
    Require(!drive.TryAdvance(.1,false,_=>false) && start==drive.Pose);
    Require(drive.Go(2,false));
    drive.TryAdvance(.1,true,_=>throw new Exception("Moved while captured"));
    Require(start==drive.Pose && !drive.Moving);
});
Test("every sleeve overlaps its neighbor for the entire two metre stroke",()=>{
    foreach(bool walk in new[]{false,true})
    for(int i=0;i<=200;i++){
        double stroke=i/100d,front=0;
        foreach(var stage in Sleeve.Build(walk)){
            Require(stage.Back(stroke)<=front && stage.Bore==(walk?1.15:.48) && stage.Bore<stage.Outside);
            front=stage.Front(stroke);
        }
        Require(Math.Abs(front-stroke)<1e-8);
    }
});
Test("section-only contacts from the walk-through grid have no leaf to resolve",()=>{
    Require(!DockClearance.HasLeaf(0x00000000FFFFFFFFUL));
    Require(!DockClearance.HasLeaf(0x00000003FFFFFFFFUL));
    Require(!DockClearance.HasLeaf(ulong.MaxValue));
    Require(DockClearance.HasLeaf(0x0000000300FFFFFFUL));
});
Test("only a fully open bay admits a connector through its clear span",()=>{
    foreach(var (w,h,l) in new[]{(10,12,20),(10,12,30),(14,14,26),(14,14,40),(10,2,20),(10,2,30),(14,2,26),(14,2,40)}){
        bool Clear(int x,int y,int z,float f=1)=>DockClearance.OpenBayCell(w,h,l,x,y,z,f);
        for(int x=w/2-1;x<=w/2;x++)for(int z=l/2-1;z<=l/2;z++){
            for(int y=0;y<h;y++)Require(Clear(x,y,z));
            foreach(float f in new[]{0f,.5f,.9999f,float.NaN,1.01f})Require(!Clear(x,h-1,z,f));
        }
        foreach(int x in new[]{0,w-1})Require(!Clear(x,h-1,l/2));
        foreach(int z in new[]{0,1,l-2,l-1}){
            Require(!Clear(w/2,h-2,z) && !Clear(w/2,h-1,z));
            Require(!Clear(1,0,z) && !Clear(w-2,0,z));
            Require(Clear(w/2,0,z)==(h>2));
        }
        Require(!Clear(w/2,h,l/2) && !Clear(w/2,-1,l/2));
        Require(!DockClearance.OpenBayCell(w,h,l+1,w/2,h-1,l/2,1));
    }
});

Test("only cells swept in front of the sleeve obstruct travel",()=>{
    foreach(bool wide in new[]{true,false}){
        var sleeves=Sleeve.Build(wide);
        int outer=wide?4:2;
        var tip=sleeves[^1];
        Require(DockClearance.SweepsCell(tip,0,.03,outer,0,0));
        Require(DockClearance.SweepsCell(tip,0,.03,-1-outer,-1,0));
        Require(!DockClearance.SweepsCell(tip,0,.03,outer,0,1));
        Require(!DockClearance.SweepsCell(tip,0,.03,outer,0,-1));
        Require(!DockClearance.SweepsCell(tip,0,.03,0,0,0));
        Require(!DockClearance.SweepsCell(tip,0,.03,outer+1,0,0));
        Require(DockClearance.SweepsCell(tip,1.99,2,outer,0,7));
        Require(DockClearance.SweepsCell(tip,2,1.9,outer,0,5));
        Require(!DockClearance.SweepsCell(sleeves[0],0,.03,outer,0,0));
    }
});
Test("existing external contact permits travel, new and deeper contact stop",()=>{
    Require(!DockClearance.Blocks(-.003,-.003));
    Require(DockClearance.Blocks(-.18805797,-.18804035));
    Require(DockClearance.Blocks(-.00001,null));
    Require(!DockClearance.Blocks(-.001,-.003));
    Require(DockClearance.Blocks(-.004,-.003));
    Require(DockClearance.Blocks(-.001,null));
    Require(DockClearance.Blocks(0,null));
});
Test("closed shutter hides the far side from either direction and preserves near controls",()=>{
    foreach(bool wide in new[]{false,true}){
        double plane=wide?0:.038;
        Require(DockClearance.CrossesShutter(0,0,-2,0,0,2,plane,wide));
        Require(DockClearance.CrossesShutter(.25,.25,2,-.25,-.25,-2,plane,wide));
        Require(!DockClearance.CrossesShutter(0,0,-2,0,0,-.2,plane,wide));
        Require(!DockClearance.CrossesShutter(1.4,0,-2,1.4,0,2,plane,wide));
        Require(!DockClearance.CrossesShutter(0,0,1,1,0,1,plane,wide));
    }
});
Test("both manual and automatic locks reserve a connector even above terrain",()=>{
    foreach(var mode in Enum.GetValues<LandingMode>()){
        foreach(var contact in new[]{false,true}){
            Require(LandingRule.Decide(mode,false,false,true,false,true,true,true,false,contact)==LandingDecision.Connector);
            Require(LandingRule.Decide(mode,true,false,true,false,true,true,true,false,contact)==LandingDecision.Hold);
            Require(LandingRule.Decide(mode,true,true,true,false,true,true,true,false,contact)==LandingDecision.Release);
            Require(LandingRule.Decide(mode,false,false,true,true,false,true,true,false,contact)==LandingDecision.Hold);
        }
    }
});
Test("landing requires opt-in, a shut stopped dock and three unobstructed slow rim contacts",()=>{
    Require(LandingRule.Contact(3,false,1.5,.25));
    Require(!LandingRule.Contact(2,false,0,0));
    Require(!LandingRule.Contact(4,true,0,0));
    Require(!LandingRule.Contact(4,false,1.51,0));
    Require(!LandingRule.Contact(4,false,0,.26));
    Require(!LandingRule.Contact(4,false,double.NaN,0));
    for(int bits=0;bits<64;bits++){
        bool Bit(int n)=>(bits&(1<<n))!=0;
        foreach(var mode in Enum.GetValues<LandingMode>()){
            var choice=LandingRule.Decide(mode,false,false,Bit(0),false,Bit(1),Bit(2),Bit(3),Bit(4),Bit(5));
            bool expected=mode!=0 && !Bit(1) && Bit(2) && Bit(3) && Bit(5) && (Bit(0) || mode==LandingMode.Automatic&&!Bit(4));
            Require((choice==LandingDecision.Anchor)==expected);
        }
    }
});
Test("terrain settings, held state and departure inhibit survive a dock save",()=>{
    for(int i=0;i<4;i++){
        var motion=new DockMotion(i%2==1);
        motion.SetHatch(true);
        for(int n=0;n<300;n++)motion.Advance(1.0/60,false);
        var original=DockSave.Capture(motion,i%2==1?2:0,false);
        foreach(var state in new[]{original,original with{Landing=LandingMode.Automatic,Inhibit=true},
            original with{Landing=LandingMode.Manual,Anchored=true,Site=(1e7,-360.25,777)}}){
            var text=state.Write("pad",i);
            Require(DockSave.TryRead(text,i,out var saved) && saved==state);
            Require(state.Write(text,i)==text && DockSave.Strip(text)=="pad");
            if(state.Anchored)Require(!DockSave.TryRead(text.Replace("|HaxSite1:","|Missing:"),i,out _));
        }
        Require(!(original with{Landing=LandingMode.Manual,Anchored=true,Closed=.9}).Valid(i%2==1));
    }
});
Test("Small connector crown, sleeves and lock point stay coupled over the full stroke",()=>{
    for(int mm=0;mm<=3000;mm++){
        float travel=mm*.001f;
        float lip=0;
        for(int i=1;i<=SmallDock.Stages;i++){
            float delta=SmallDock.Ratio(i)*travel;
            Require(SmallDock.Back(i)-delta>=lip-.00001f);
            lip=SmallDock.Front(i)-delta;
            Require(lip>=-travel);
        }
        Require(Math.Abs(lip-(SmallDock.CrownBack-travel))<.0001f);
        Require(Math.Abs(SmallDock.FaceZ-travel-(-.125-mm/1000d))<.00001);
    }
});
Test("Small dock stores travel limits and terrain lock without a hatch",()=>{
    var drive=new DockMotion(true,true);
    Require(drive.Maximum==3 && !drive.SetHatch(true));
    drive.SetLimits(.1,2.8);
    Require(drive.Go(2.5,false));
    while(drive.Moving)Require(drive.TryAdvance(1d/60,false,_=>true));
    Require(!drive.Go(0,true));
    var state=DockSave.Capture(drive,2.5,false) with{Landing=LandingMode.Automatic,Anchored=true,Site=(3,4,5)};
    var text=state.Write("Small",SmallDock.Variant);
    Require(DockSave.TryRead(text,SmallDock.Variant,out var saved)&&saved==state);
    Require(!DockSave.TryRead(text,1,out _));
    Require(!(state with{Closed=1}).Valid(true,true));
    var restored=new DockMotion(true,true);
    restored.Restore(saved);
    Require(restored.Position==2.5&&restored.Minimum==.1&&restored.Maximum==2.8);
});
Test("Upgrade only the old small connector limit without changing its physical position",()=>{
    var drive=new DockMotion(true);
    Require(drive.Maximum==2);
    Require(drive.Go(2,false));
    for(int i=0;i<120;i++)drive.Advance(1d/60,false);
    var state=DockSave.Capture(drive,2,false);
    var text=state.Write("",SmallDock.Variant);
    Require(DockSave.TryRead(text,SmallDock.Variant,out var limited)&&limited==state);
    var split=text.LastIndexOf(':')+1;
    var bytes=Convert.FromBase64String(text[split..]);
    bytes[1]&=127;
    var old=text[..split]+Convert.ToBase64String(bytes);
    Require(DockSave.TryRead(old,SmallDock.Variant,out var upgraded));
    Require(upgraded.Maximum==3 && upgraded.Setpoint==3 && upgraded.Extension==2 && upgraded.Target==2);
    var small=new DockMotion(true,true);
    small.Restore(upgraded);
    Require(!small.Moving && small.Go(3,false));
    while(small.Moving)small.TryAdvance(1d/60,false,p=>p.Extension<2.7);
    Require(small.Position>2 && small.Position<2.7);
    Require(small.Go(3,false));
    while(small.Moving)small.Advance(1d/60,false);
    Require(small.Position==3);
    Require(!DockSave.Capture(small,3,false).Valid(true));
});
Test("Face interaction tracks the small head and rejects the rear, corners and shorter rays",()=>{
    for(int i=1;i<=3000;i++){
        double d=i/1000d;
        double t=SmallDock.FaceHit(.1,0,-4,.1,0,0,d);
        Require(Math.Abs(-4+4*t-(SmallDock.FaceZ-d))<1e-8);
        Require(!double.IsFinite(SmallDock.FaceHit(.21,.21,-4,.21,.21,0,d)));
        Require(!double.IsFinite(SmallDock.FaceHit(0,0,0,0,0,-4,d)));
        Require(!double.IsFinite(SmallDock.FaceHit(0,0,-4,0,0,-d-.2,d)));
    }
});
Test("Powered locked travel respects stops, motor speed and obstructions",()=>{
    foreach(bool small in new[]{false,true}){
        var rig=new DockMotion(true,small);
        rig.SetSpeed(2);
        Require(rig.Go(rig.Stroke,false));
        Require(rig.TryAdvance(.1,false,_=>true,attached:true) && rig.Position==.1);
        rig.SetLimits(.05,rig.Stroke);
        Require(rig.Go(0,false));
        Require(rig.TryAdvance(.1,false,_=>true,attached:true) && rig.Position==.05);
        Require(rig.Go(rig.Stroke,false));
        Require(!rig.TryAdvance(.1,false,_=>false,attached:true) && !rig.Moving && rig.Position==.05);
        Require(rig.Go(.2,false) && rig.TryAdvance(.1,false,_=>true));
    }
    Require(DockMotion.Following(-.5,-.49) && !DockMotion.Following(.5,.47));
    Require(!DockMotion.Following(double.NaN,0));
});
Test("Anchored motion can restore without changing the contact pose",()=>{
    var rig=new DockMotion(true,true);
    Require(rig.Go(3,false)&&rig.TryAdvance(.1,false,_=>true,true));
    Require(rig.Go(0,false));
    var record=DockSave.Capture(rig,3,false) with {Landing=LandingMode.Manual,Anchored=true,Site=(1,2,3)};
    Require(DockSave.TryRead(record.Write("",6),6,out var saved)&&saved==record);
    var copy=new DockMotion(true,true);copy.Restore(saved);
    Require(copy.Position==.1 && copy.Target==0 && copy.Moving);
});
Console.WriteLine($"{passed}/{total} docking checks passed.");
return passed == total ? 0 : 1;
