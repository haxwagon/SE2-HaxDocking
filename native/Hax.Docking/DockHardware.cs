namespace Hax.Docking;

/// <summary>One command path for both fixed and telescoping hardware. Inputs are one server sample.</summary>
public sealed class DockHardware
{
    public DockController Controller { get; }
    private readonly TelescopingArm? arm;
    public bool Telescoping => arm != null;

    public DockHardware(Pair pair)
    {
        if (!pair.Valid) throw new ArgumentException("Invalid dock pair.");
        Controller = new(pair);
        if (pair.Telescoping) arm = new(pair);
    }

    public (Status Status, ArmOutput? Drive) Step(Reading sample, double seconds,
        Command command = Command.Observe, ArmReading? feedback = null, ArmCommand motion = ArmCommand.Hold)
    {
        if (arm == null) return (Controller.Step(sample,seconds,command), null);
        var reading = feedback.GetValueOrDefault();
        var gated = arm.Gate(sample,reading,motion);
        var status = Controller.Step(gated,seconds,command);
        return (status,arm.Step(status,reading,motion));
    }

    public void EndWorld()
    {
        arm?.EndWorld();
        Controller.EndWorld();
    }
}
