using Walk = Hax.Collar.WalkthroughLayout;
using Hax.Collar;
using static Hax.Collar.CollarLayout;
using static Hax.Collar.Vec3;

int passed = 0, total = 0;
void Test(string name, Action check)
{
    total++;
    try { check(); passed++; Console.WriteLine($"PASS {name}"); }
    catch (Exception e) { Console.Error.WriteLine($"FAIL {name} {e}"); }
}
static void Require(bool value)
{
    if (!value) throw new Exception("Assertion failed.");
}
static void Near(double actual, double expected) => Require(Math.Abs(actual - expected) < 1e-8);
var a = new PortPose(default, ZAxis, YAxis, default, default, default);
var b = a with { Center = ZAxis*0.05, Outward = -ZAxis };
Alignment Measure(PortPose other) => Alignment.Measure(a, other, true, true);

Test("nominal 6 x 6 x 4 connector envelope and one centered pivot", () =>
{
    Require(Envelope.Size == new Vec3(1.5, 1.5, 1.0));
    Require(Envelope.Contains(HatchSweep));
    Near(Envelope.Max.Z, FrontZ);
    Near(Envelope.Min.Z, RearZ);
    Require(LockFace.Center == default && LockFace.Normal == ZAxis);
    Near(LockFace.Width, 1);
    Near(GasketWidth, 0.02);
    Near(Passage(0).Max.Z, 0);
    Near(Passage(1).Min.Z, RearZ);
});
Test("large rear and four small side conveyor points", () =>
{
    Require(Conveyors.Count == 5);
    var rear = Conveyors.Single(s => s.Normal == -ZAxis);
    Require(rear.Center == ZAxis*RearZ && rear.Width == 1.5 && rear.Height == 1.5);
    foreach (var axis in new[] { XAxis, -XAxis, YAxis, -YAxis })
    {
        var side = Conveyors.Single(s => s.Normal == axis);
        Require(side.Center == axis*0.75 + ZAxis*SideZ && side.Width == 0.5 && side.Height == 0.5);
        Require(side.Center.Z + side.Height/2 < HatchSweep.Min.Z);
    }
});
Test("walk-through has four fixed small sockets and a clear rear passage", () =>
{
    Require(Walk.Conveyors.Count==4);
    foreach(var axis in new[]{XAxis,-XAxis,YAxis,-YAxis})
    {
        var socket=Walk.Conveyors.Single(s=>s.Normal==axis);
        Require(socket.Center==axis*1.25+ZAxis*(-1.0));
        Require(socket.Width==.5 && socket.Height==.5);
        Require(socket.Center.Z-.25>=-Walk.Depth && socket.Center.Z+.25<=-.5);
    }
});
Test("nominal capsule radius clears the fully open bore axially only", () =>
{
    Require(FitsAxially(0.45, 0, 1));
    Require(!FitsAxially(0.45, 0.031, 1) && !FitsAxially(0.45, 0, 0.9));
    Require(!FitsAxially(0.45, 0, double.NaN) && !FitsAxially(0, 0, 1));
    Require(BoreDiameter < 1.24 && BoreDiameter < 1.74);
    Near(ChamberLength(0, 0), 0.68828072);
    Near(ChamberLength(1, 1), 2.68828072);
});
Test("unknown or obstructed sweeps inhibit movement", () =>
{
    var obstruction = new Box(new(0.6, 0, HatchZ), new(0.1, 0.1, 0.1));
    Require(!SweepClear(HatchSweep, [obstruction]));
    Require(SweepClear(Passage(0), [obstruction]));
    Require(!SweepClear(ApproachSweep, null) && !SweepClear(ApproachSweep, [default]));
    Require(!SweepClear(ApproachSweep, [new(default, new(1, 1, 1))]));
    Require(!Alignment.Measure(a, b, null, true).WithinCaptureLimits);
    Require(!Alignment.Measure(a, b, true, false).WithinCaptureLimits);
});
Test("opposed, centered faces and shared world motion", () =>
{
    var origin = new Vec3(1e7, 1e7, 1e7);
    var left = a with { Center = origin, LinearVelocity = YAxis*100 };
    var right = b with { Center = origin + b.Center, LinearVelocity = YAxis*100 - ZAxis*0.1 };
    var result = Alignment.Measure(left, right, true, true);
    Require(result.WithinCaptureLimits);
    Near(result.GapMeters, 0.05);
    Near(result.ClosingMetersPerSecond, 0.1);
    Near(result.TangentialMetersPerSecond, 0);
    Require(!Measure(a).Opposed);
    Require(!Measure(b with { Center = -b.Center }).WithinCaptureLimits);
});
Test("pitch, yaw and roll measured independently", () =>
{
    double s = Math.Sin(0.02), c = Math.Cos(0.02);
    var pitched = b with { Outward = new(0, s, -c), Up = new(0, c, s) };
    var yawed = b with { Outward = new(-s, 0, -c), Center = ZAxis*0.08 };
    var rolled = b with { Up = new(-s, c, 0) };
    Near(Measure(pitched).PitchRadians, 0.02);
    Near(Measure(yawed).YawRadians, 0.02);
    Near(Measure(rolled).RollRadians, 0.02);
    Require(Measure(pitched).WithinCaptureLimits && Measure(yawed).WithinCaptureLimits
        && Measure(rolled).WithinCaptureLimits);
    Require(!Measure(b with { Up = -YAxis }).WithinCaptureLimits);
    Require(!Measure(yawed with { Center = ZAxis*0.01 }).Clearance);
});
Test("off-center spin changes closing velocity", () =>
{
    var rotating = b with { CenterOfMass = b.Center - XAxis*6, AngularVelocity = YAxis*0.04 };
    var result = Measure(rotating);
    Near(result.AngularRadiansPerSecond, 0.04);
    Near(result.ClosingMetersPerSecond, 0.24);
    Require(!result.WithinCaptureLimits);
});
Test("inclusive limits reject unsafe, invalid or unknown samples", () =>
{
    var edge = new Alignment(0.10, 0.05, 0.035, -0.035, 0.035, 0.2, 0.1, 0.05, true, true);
    Require(edge.WithinCaptureLimits);
    foreach (var bad in new[] { edge with { GapMeters = double.NaN }, edge with { LateralMeters = -1 },
        edge with { PitchRadians = 0.04 }, edge with { YawRadians = -0.04 }, edge with { RollRadians = 1 },
        edge with { ClosingMetersPerSecond = -0.01 }, edge with { TangentialMetersPerSecond = 0.11 },
        edge with { AngularRadiansPerSecond = double.PositiveInfinity }, edge with { Opposed = false },
        Measure(b with { Outward = YAxis }), Measure(b with { Center = XAxis*double.NaN }),
        Measure(b with { Center = b.Center + XAxis*0.051 }), Measure(b with { Center = ZAxis*0.101 }) })
        Require(!bad.WithinCaptureLimits);
});
Test("one joint for both peers and stock large connectors", () =>
{
    foreach (var mate in new[] { MateKind.Collar, MateKind.Connector150 })
        Require(ConnectorLayout.Measure(a, mate, b, true, true).WithinCaptureLimits);
    Require(!ConnectorLayout.Measure(a, MateKind.Unknown, b, true, true).WithinCaptureLimits);
    Require(!ConnectorLayout.Measure(a, (MateKind)2, b, true, true).WithinCaptureLimits);
    var rolled = b with { Up = XAxis };
    Require(!ConnectorLayout.Measure(a, MateKind.Collar, rolled, true, true).WithinCaptureLimits);
    Require(ConnectorLayout.Measure(a, MateKind.Connector150, rolled, true, true).WithinCaptureLimits);
});
Test("combined stock pivot offset is limited to 0.10 m", () =>
{
    var far = b with { Center = XAxis*0.04 + ZAxis*0.095 };
    var match = ConnectorLayout.Measure(a, MateKind.Connector150, far, true, true);
    Require(match.PivotDistance > 0.1 && !match.WithinCaptureLimits && !match.Alignment.WithinCaptureLimits);
});
Test("extension preserves footprint at all nine detents", () =>
{
    for (int index = 0; index <= 8; index++)
    {
        double extension = index*Cell;
        var pose = a with { Center = Pivot(extension) };
        var target = b with { Center = pose.Center + b.Center };
        var sweep = StrokeSweep(0, extension);
        Require(sweep.Size.X <= Width && sweep.Size.Y <= Height);
        Near(sweep.Max.Z, extension);
        Require(sweep == StrokeSweep(extension, 0));
        Require(ConnectorLayout.Measure(pose, MateKind.Connector150, target, true, true).WithinCaptureLimits);
        var moving = pose with { LinearVelocity = ZAxis*0.3 };
        Require(!ConnectorLayout.Measure(moving, MateKind.Connector150, target, true, true).WithinCaptureLimits);
    }
    Require(!SweepClear(StrokeSweep(0, 1), [new(ZAxis*0.7, new(0.1, 0.1, 0.1))]));
    foreach (var invalid in new[] { double.NaN, -0.01, 2.01 })
    {
        try { Pivot(invalid); }
        catch (ArgumentOutOfRangeException) { continue; }
        throw new Exception("Invalid extension accepted");
    }
});
Test("compact flight radial budget is sensitive to angle and offset", () =>
{
    static double Margin(double degrees, double offset = 0) =>
        AxialFlight.EstimatedRadialMargin(0.45, 1.74, offset, degrees*Math.PI/180);
    Near(Margin(0), 0.03);
    Near(Margin(-1), Margin(1));
    Require(Margin(1) > 0 && Margin(2) < 0);
    Require(Margin(0.5, 0.02) > 0 && Margin(1, 0.02) < 0);
    try { Margin(double.NaN); }
    catch (ArgumentException) { return; }
    throw new Exception("Invalid projection accepted");
});
Test("large collar deck and overhead at the body corners", () =>
{
    Require(Walk.Envelope.Size == new Vec3(2.5, 2.5, 1.25));
    Require(Walk.Envelope.Contains(Walk.HatchSweep));
    Near(Walk.FloorWidth, 2*Math.Sqrt(0.4944));
    Near(Walk.ClearHeight(-0.45), 0.91 + Math.Sqrt(1.12));
    Near(Walk.ClearHeight(0.45), Walk.ClearHeight(-0.45));
    Require(Walk.FitsStanding(0.90, 1.74, 0, 0.10));
    Require(Walk.FitsStanding(0.90, 1.74, 0.10, 0.10));
    Require(!Walk.FitsStanding(0.90, 1.74, 0.16, 0.10));
    Require(!Walk.FitsStanding(0.90, 2.00, 0, 0));
    Require(!Walk.FitsStanding(0.90, 1.74, double.NaN, 0));
    Require(Walk.ClearHeight(0.71) == 0);
});
Test("large collar accepts only a matched walk-through joint and full face clearance", () =>
{
    Require(Walk.Measure(MateKind.Walkthrough, a, b, true, true).WithinCaptureLimits);
    foreach (var mate in new[] { MateKind.Collar, MateKind.Connector150, MateKind.Unknown })
        Require(!Walk.Measure(mate, a, b, true, true).WithinCaptureLimits);
    Require(!ConnectorLayout.Measure(a, MateKind.Walkthrough, b, true, true).WithinCaptureLimits);
    var tilted = b with { Center = ZAxis*0.02, Outward = new(-Math.Sin(0.02), 0, -Math.Cos(0.02)) };
    Require(Measure(tilted).WithinCaptureLimits);
    Require(!Walk.Measure(MateKind.Walkthrough, a, tilted, true, true).WithinCaptureLimits);
});
Test("large collar rejects threshold offset, roll, step and excessive gap", () =>
{
    var mate = b with { Center = ZAxis*0.01 };
    Require(Walk.ThresholdAligned(a, mate) && Walk.ThresholdAligned(mate, a));
    Require(!Walk.ThresholdAligned(a, b));
    Require(!Walk.ThresholdAligned(a, mate with { Center = XAxis*0.021 }));
    Require(!Walk.ThresholdAligned(a, mate with { Center = YAxis*0.021 }));
    Require(!Walk.ThresholdAligned(a, mate with { Up = new(-Math.Sin(0.03), Math.Cos(0.03), 0) }));
    Require(!Walk.ThresholdAligned(a, a));
});
Test("large collar extension reserves both deck and ring clearance", () =>
{
    Near(Walk.ChamberLength(0, 0), 1.10);
    Near(Walk.ChamberLength(1, 1), 3.10);
    Near(Walk.ChamberLength(2, 2), 5.10);
    var sweep = Walk.StrokeSweep(0, 2);
    Require(!SweepClear(StrokeSweep(0,2), [new(new(.66,.66,1.92),new(.03,.03,.03))]));
    Require(sweep.Size.X == 2.5 && sweep.Size.Y == 2.5 && sweep == Walk.StrokeSweep(2, 0));
    Require(!SweepClear(sweep, [new(new(1.1, 0, 0.7), new(0.10, 0.10, 0.10))]));
    Require(!SweepClear(sweep, [new(new(0, Walk.FloorY, 0.7), new(0.10, 0.10, 0.10))]));
});
Console.WriteLine($"{passed}/{total} collar checks passed.");
return passed == total ? 0 : 1;
