namespace Hax.Docking;

public enum DockAssembly { Original, Closed, Extended, ExtendedClosed, TravelOpen, TravelClosed, Bare }

public readonly record struct DockPose(double Extension,double Closed)
{
    // Distances from the authored shutter to the moving crown, in block space.
    // Leave the outermost blade just behind the connector mating plane.
    public double IrisOffset(int variant)=>variant switch {0=>.370,1=>.370+Extension,3=>.575+Extension,_=>0};
    public double IrisPlane(int variant)=>variant switch {
        4 or 5=>.585,
        _=>(variant<2?.0405:-.00555)-IrisOffset(variant)
    };
    // Select by accepted pose, including when power loss or an obstruction
    // has stopped the drive between end stops.
    public DockAssembly Assembly => (Extension,Closed) switch
    {
        (0,0)=>DockAssembly.Original,
        (0,1)=>DockAssembly.Closed,
        (TelescopingArm.MaxStroke,0)=>DockAssembly.Extended,
        (TelescopingArm.MaxStroke,1)=>DockAssembly.ExtendedClosed,
        (_,0)=>DockAssembly.TravelOpen,
        (_,1)=>DockAssembly.TravelClosed,
        _=>DockAssembly.Bare
    };
    public bool NativeHousing=>Extension==0;
    public bool SeparateSleeves=>!NativeHousing && Assembly is (DockAssembly.Bare or DockAssembly.TravelOpen or DockAssembly.TravelClosed);
    public bool SeparateBlades=>Assembly==DockAssembly.Bare;
}

/// <summary>Drive shared by the renderer and single-player fixed step.</summary>
public sealed class DockMotion(bool telescoping,bool smallConnector=false)
{
    public const double LockedSpeed=1;
    public static bool Following(double requested,double actual) => Math.Abs(requested-actual)<=.020;
    public bool Telescoping { get; } = telescoping;
    public double Position { get; private set; }
    public double Target { get; private set; }
    public double Minimum { get; private set; }
    public static double TravelLimit(bool slides,bool small) =>
        !slides ? 0 : small ? SmallDock.MaxStroke : TelescopingArm.MaxStroke;
    public double Stroke { get; } = TravelLimit(telescoping,smallConnector);
    public double Maximum { get; private set; } = TravelLimit(telescoping,smallConnector);
    public double Speed { get; private set; } = TelescopingArm.MaxSpeed;
    public double Closed { get; private set; }
    public bool Closing { get; private set; }
    public bool Moving => Position != Target;
    public double Velocity => Math.Sign(Target - Position) * Speed;
    public bool Cycling { get; private set; }

    public void Restore(DockSave saved)
    {
        if(!saved.Valid(Telescoping,smallConnector))throw new InvalidDataException("Invalid saved dock motion");
        Position=saved.Extension;
        Target=saved.Target;
        Minimum=saved.Minimum;
        Maximum=saved.Maximum;
        Speed=saved.Speed;
        Closed=saved.Closed;
        Closing=saved.Closing;
        Cycling=saved.Cycling;
    }

    public void SetLimits(double min, double max)
    {
        if (!Telescoping || !(min >= 0 && min <= max && max <= Stroke))
            throw new ArgumentOutOfRangeException(nameof(min), "Invalid extension range.");
        if(Cycling)throw new InvalidOperationException("Finish hatch travel first.");
        Minimum = min;
        Maximum = max;
        // Set a destination only. The usual swept collision test owns motion.
        Target = Position<min ? min : Position>max ? max : Math.Clamp(Target,min,max);
    }

    public void SetSpeed(double metresPerSecond)
    {
        if (!(metresPerSecond > 0 && metresPerSecond <= TelescopingArm.MaxSpeed))
            throw new ArgumentOutOfRangeException(nameof(metresPerSecond));
        Speed = metresPerSecond;
    }

    public bool Go(double metres, bool travelBlocked)
    {
        if (!Telescoping || travelBlocked || Cycling || !double.IsFinite(metres)) return false;
        Target = Math.Clamp(metres, Minimum, Maximum);
        return true;
    }

    public bool ToggleHatch()=>SetHatch(!Closing);

    public bool SetHatch(bool close)
    {
        if (Moving || smallConnector) return false;
        Closing=close;
        Cycling=Closed!=(close?1:0);
        return true;
    }

    public void Stop()
    {
        Target = Position;
        Cycling = false;
    }

    public DockPose Pose=>new(Position,Closed);

    public bool TryAdvance(double seconds,bool travelBlocked,Func<DockPose,bool> commit,bool attached=false)
    {
        if (travelBlocked) Target = Position;
        if (!(seconds > 0 && seconds <= .25)) return false;
        double goal = Closing ? 1 : 0;
        var next=new DockPose(Step(Position,Target,seconds*(attached?Math.Min(Speed,LockedSpeed):Speed)),Cycling?Step(Closed,goal,seconds):Closed);
        if(next==Pose)return true;
        if(!commit(next)){Stop();return false;}
        Position=next.Extension;
        Closed=next.Closed;
        Cycling=Cycling && Closed!=goal;
        return true;
    }

    public void Advance(double seconds,bool travelBlocked)=>TryAdvance(seconds,travelBlocked,_=>true);

    static double Step(double value, double goal, double distance) =>
        Math.Abs(goal - value) <= distance ? goal : value + Math.Sign(goal - value) * distance;
}
