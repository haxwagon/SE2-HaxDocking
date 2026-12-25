using System.Diagnostics;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Components;
using Keen.VRage.Physics.Data;
using Keen.VRage.Core.Game.Data;
using Keen.Game2.Simulation;
using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.VRage.Multiplayer;
using Keen.Game2.Simulation.GameSystems.Permissions;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.Utils;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Resources;
using Keen.VRage.Library.Utils;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Game.Utils;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Multiplayer.SecureIds;

using SE2Core;

using Keen.Game2.Simulation.GameSystems.Player;
using Keen.VRage.Core.Game.GameSystems.GameTimes;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.VRage.DCS.Scenes;
using System.Runtime.CompilerServices;

namespace HaxCollars.Game;

internal enum MotorAction {Spin, Park, Stop, Release, Front, Back, Close, CloseFront, CloseRear, Retarget}
internal sealed record Request(MotorAction Operation,double Value,long Sent);
internal sealed record Reading(string Status, double Angle=0,double Rpm=0,double Goal=0,double Power=0,double Inertia=0,bool Ready=false,double? AxialRpm=null,bool Locked=false,bool Front=false,bool Rear=false,bool Driving=false,double SetRpm=2);
internal sealed class Selection(EntityId id)
{
    internal Selection[] Members=[];
    public readonly EntityId Id=id;
    public volatile Reading View=new("Reading collar…");
    public Request? Pending;
    public long Seen;
}
internal sealed class Channel(Session server)
{
    public readonly Session Server=server;
    public Selection? Active;
    public long Last;
    public readonly Dictionary<PowerableBlockComponent,Drive> Running=new();
}
[FeatureDeclarations]
internal static class Hooks
{
    internal static volatile Channel? Current;
    static Feature control=null!;
    public static void Declare()=>control=Feature.Define("Spin collar motor",f=>{
        DriveSave.Define(f);
        f.NeedMethod(typeof(HingeComponent),"SetLocked",[typeof(bool)]);
        f.NeedMethod(typeof(HingeComponent),"SetVelocity",[typeof(float)]);
        f.NeedMethod(typeof(PowerableBlockComponent),"UpdateConsumedResource",Type.EmptyTypes);
        f.Postfix(typeof(PowerableBlockComponent),"RecomputeConsumedResource",typeof(Hooks),nameof(Demand),args:[]);
        f.Postfix(typeof(Scene),"Tick",typeof(Hooks),nameof(Simulation),args:[typeof(bool)]);
    });
    internal static void Tick(){
        var server=Sessions.Server;
        if(server==null || Sessions.Client==null || !control.On || !BlockSection.Available)Current=null;
        else if(Current?.Server!=server)Current=new(server);
    }
    static void Demand(PowerableBlockComponent __instance,ref FixedPoint __result){
        try{
            if(Drive.Tracked.TryGetValue(__instance,out var state)&&state.ExtraKw>0)
                __result+=(FixedPoint)state.ExtraKw;
        }catch(Exception e){ Feature.HookFailed(typeof(Hooks),nameof(Demand),e); }
    }
    static void Simulation(Scene __instance){
        try{
            if(control.On&&Current is {} link&&link.Server.Scene==__instance&&__instance.IsCurrentThreadDCS()&&!link.Server.IsUnloading)
                Drive.Update(link);
        }catch(Exception e){ Feature.HookFailed(typeof(Hooks),nameof(Simulation),e); }
    }
}

internal sealed class Drive
{
    internal static readonly ConditionalWeakTable<PowerableBlockComponent,Drive> Tracked=new();
    static readonly HashSet<Guid> Bases=[
        new("daef4495-13cc-55e0-b940-2c8bb876bfe9"),
        new("78349e5e-d3fe-5877-b423-b0b32c8824a9"),
        new("76770efc-c665-5f2b-b329-4b04b53a9b98"),
        new("f63956fb-5cd4-5638-9268-d5075c011478")
    ];
    internal static bool IsCollar(Guid id)=>Bases.Contains(id);
    internal static bool Walkthrough(Guid id)=>id==PortSpec.FlyBase||id==new Guid("f63956fb-5cd4-5638-9268-d5075c011478");
    internal static Guid MatchingHead(Guid motor)=>motor==PortSpec.FlyBase?PortSpec.FlyHead:motor==new Guid("78349e5e-d3fe-5877-b423-b0b32c8824a9")?
        new("fa913d78-e526-5825-9984-38420436dc65"):motor==new Guid("76770efc-c665-5f2b-b329-4b04b53a9b98")?
        new("b551d1bd-2583-5153-a877-307637cd4f4d"):new("e7e6e166-f390-5565-bc80-6f97e38259cd");
    internal double ExtraKw;
    const double Rad=Math.PI/30;
    double lastAngle, goal;
    double? parking;
    RotorDynamics.Parking? approach;
    long lastSample;
    float? command;
    bool driving;
    internal MotorState? Resume;
    Request? button;
    // Keep the signed set point when parking. A newly placed collar uses
    // the same initial target as the control panel.
    double spinTarget=2;
    internal static bool FromInside(PowerableBlockComponent block,MotorAction action){
        if(Hooks.Current is not {} link||block.Entity.Scene!=link.Server.Scene||
           link.Running.Count>=32&&!link.Running.ContainsKey(block))return false;
        var drive=Tracked.GetOrCreateValue(block);
        link.Running[block]=drive;
        drive.button=new(action,action==MotorAction.Spin?drive.spinTarget:0,Environment.TickCount64);
        return true;
    }
    int wait;

    internal static void Update(Channel link){
        var server=link.Server;
        var time=server.Get<IGameTime>();
        long frame=time.FrameTime.Ticks;
        if(time.DeltaTime!=UpdateTime.TIME_PER_FRAME||server.TryGet<ILoadingPhase>()?.SyncLoading==true||
            frame-link.Last<TimeSpan.TicksPerSecond/12)return;
        link.Last=frame;
        var panel=Volatile.Read(ref link.Active);
        long now=Environment.TickCount64;
        if(panel!=null&&now-Interlocked.Read(ref panel.Seen)>500)panel=null;
        if(panel==null&&link.Running.Count==0&&!DriveSave.Pending(server.Scene))return;
        var ids=server.SessionComponents.Components.OfType<IdentitiesSessionComponent>().FirstOrDefault();
        var local=server.TryGet<IInProcessClientProvider>();
        var secure=server.SessionComponents.Components.OfType<SinglePlayerSecureEntityIdsSessionComponent>().FirstOrDefault();
        var permissions=server.SessionComponents.Components.OfType<PermissionsSessionComponent>().FirstOrDefault();
        if(ids==null||local==null||secure==null||permissions==null||!ids.LocalIdentity.IsValid()||
           ids.TryGetClientFromIdentity(ids.LocalIdentity)!=local.LocalClientId||ids.GetClientIds().Any(id=>id!=local.LocalClientId)){
            if(panel!=null)panel.View=new("Single-player only.");
            return;
        }
        DriveSave.Register(link);
        var resolved=panel==null?null:new Dictionary<PowerableBlockComponent,Selection>();
        if(panel!=null)foreach(var member in panel.Members){
            var selected=secure.TryGetEntity(member.Id,null)?.TryGet<PowerableBlockComponent>();
            if(selected==null||!IsCollar(selected.Definition.Guid))member.View=new("Select a completed spin collar.");
            else if(link.Running.Count>=32&&!link.Running.ContainsKey(selected))member.View=new("Motor controller at capacity.");
            else{
                link.Running.TryAdd(selected,Tracked.GetOrCreateValue(selected));
                resolved![selected]=member;
            }
        }
        // Native controls can take over the motor. Never keep an entity after
        // destruction or carry a pending command across worlds or owners.
        foreach(var (block,drive) in link.Running.ToArray()){
            var show=resolved?.GetValueOrDefault(block);
            var e=block.Entity;
            if(e==null||e.Scene!=server.Scene||!server.Scene.IsEntityAlive(e.DEntity)||block.IsDestroyed||
               !server.Scene.IsEntityAlive(block.Grid.Entity.DEntity)||block.Grid.GridClosing){
                link.Running.Remove(block);continue;
            }
            // The native rotor template may omit the optional per-block permissions
            // component. CanUseBlockAction accesses it with Get(), which throws.
            bool owner=permissions.IsOwner(block.Grid.Entity,ids.LocalIdentity)&&
                (!e.Components.OfType<BlockPermissionsComponent>().Any()||
                 permissions.CanUseBlockAction(e,block.Grid.Entity,ids.LocalIdentity,StringId.Get("Unrestricted")));
            if(!owner||block.BuildProgress<1||!block.Functional||e.TryGet<HingeComponent>() is not {} hinge){
                if(show!=null)show.View=new(owner?"Complete or repair the motor.":"Use an owned grid in single player.");
                drive.Resume=null;drive.button=null;
                DriveSave.Publish(e,null);
                drive.Reset(block);link.Running.Remove(block);continue;
            }
            if(hinge.IsConnected && hinge.ConnectedEntity?.TryGet<CubeBlockComponent>() is {} head &&
               head.Definition.Guid!=MatchingHead(block.Definition.Guid)){
                if(show!=null)show.View=new("Attach the matching spin collar ring.");
                drive.Resume=null;drive.Reset(block);DriveSave.Publish(e,null);
                link.Running.Remove(block);continue;
            }
            if(show!=null||drive.driving||drive.Resume!=null||drive.button!=null){
                Request? request=Interlocked.Exchange(ref drive.button,null)??(show==null?null:Interlocked.Exchange(ref show.Pending,null));
                if(request!=null&&(now-request.Sent>1000||show!=null&&Volatile.Read(ref link.Active)!=panel))request=null;
                if(request!=null)drive.Resume=null;
                if(drive.Resume is {} resume){
                    // During load the HingeComponent can exist before its top or
                    // power distributor. Give it time to reconnect to the saved grid.
                    if(!hinge.IsConnected||hinge.ConnectedEntity==null||!block.Supplied||
                       !hinge.Data.TryGet<HingeComponent.HingeData>(out _)){
                        if(++drive.wait<60)continue;
                    }else if(resume.Locked){
                        if(resume.Goal!=0)drive.spinTarget=resume.Goal;
                        hinge.SetVelocity(0);
                        if(!hinge.Locked)hinge.SetLocked(true);
                    }else if(!hinge.Locked&&!hinge.EnableLocalLimits&&block.Enabled&&block.Grid.GridIsTurnedOn){
                        // Sample twice before issuing the first acceleration command.
                        if(drive.lastSample==0){drive.Step(block,hinge,frame,null);continue;}
                        if(resume.Goal!=0)drive.spinTarget=resume.Goal;
                        drive.goal=resume.Goal;drive.parking=resume.Index;drive.approach=null;drive.driving=true;
                    }
                    drive.Resume=null;
                }
                var status=drive.Step(block,hinge,frame,request);
                DriveSave.Publish(e,hinge.Locked?new(true,drive.spinTarget,null):
                    drive.driving?new(false,drive.goal,drive.parking):null);
                if(show!=null){
                    PortHooks.active.TryGetValue(block.Entity,out var port);
                    show.View=status with{Locked=hinge.Locked,Front=port?.FrontRequested==true,
                        Rear=port?.RearRequested==true,Driving=drive.driving&&drive.goal!=0,SetRpm=drive.spinTarget};
                }
            }
            if(!drive.driving&&show==null)link.Running.Remove(block);
        }
    }

    void Power(PowerableBlockComponent block,double additional){
        additional=Math.Round(Math.Clamp(additional,0,1e7),2);
        if(ExtraKw==additional)return;
        ExtraKw=additional;
        block.UpdateConsumedResource();
    }
    void Reset(PowerableBlockComponent block){
        driving=false;parking=null;approach=null;command=null;Power(block,0);
    }
    // A telescoping habitat is a separate grid. Track each piston branch once,
    // then re-evaluate its moment arm as the cabin moves.
    static double Inertia(HingeComponent hinge){
        if(hinge.ConnectedEntity?.TryGet<CubeBlockComponent>()?.Grid is not {} top)return 0;
        var roots=new HashSet<CubeGridComponent>{top};
        var queue=new Queue<CubeGridComponent>();
        queue.Enqueue(top);
        double total=0;
        while(queue.TryDequeue(out var current)){
            double i=GridInertia(hinge,current);
            if(i<=0)return 0;
            total+=i;
            foreach(var block in current.CubeBlockStorage.GetAllCubeBlocks()){
                if(block==null||block.IsDestroyed||block.Entity.TryGet<PistonComponent>() is not {IsConnected:true} piston||
                    piston.ConnectedEntity?.TryGet<CubeBlockComponent>()?.Grid is not {} cabin||
                    cabin==hinge.Entity.Get<CubeBlockComponent>().Grid||!roots.Add(cabin))continue;
                if(roots.Count>64)return 0;
                queue.Enqueue(cabin);
            }
        }
        return total;
    }
    static double GridInertia(HingeComponent hinge,CubeGridComponent top){
        var data=top.Data;
        if(!data.TryGet<RigidBodyMassProperties>(out var m)||!(m.InvMass>0&&m.InvInertiaTensor.X>0&&
           m.InvInertiaTensor.Y>0&&m.InvInertiaTensor.Z>0))return 0;
        var transform=data.GetWorldTransform();
        var pivot=hinge.WorldSpacePivotTransform;
        var axis=WorldTransform.TransformDirection(new Vector3D(0,0,-1),pivot);
        var r=WorldTransform.Transform(m.CenterOfMass,transform)-pivot.Position;
        var distance=Vector3D.Cross(r,axis).Length();
        var u=Vector3D.TransformNormal(axis,MatrixD.Invert((MatrixD)transform));
        var i=m.CalculateMomentOfInertia();
        var center=u.X*(i.M11*u.X+i.M12*u.Y+i.M13*u.Z)+u.Y*(i.M21*u.X+i.M22*u.Y+i.M23*u.Z)+
            u.Z*(i.M31*u.X+i.M32*u.Y+i.M33*u.Z);
        var result=RotorDynamics.AxialInertia(m.Mass,distance,center);
        return double.IsFinite(result)?result:0;
    }

    Reading Step(PowerableBlockComponent b,HingeComponent h,long time,Request? action){
        if(!h.IsConnected||h.ConnectedEntity==null||!h.Data.TryGet<HingeComponent.HingeData>(out var info)||
           !float.IsFinite(info.CurrentAngle)){
            Reset(b);lastSample=0;return new("Attach the matching head first.");
        }
        var angle=(info.CurrentAngle*180/Math.PI%360+360)%360;
        double seconds=(time-lastSample)/(double)TimeSpan.TicksPerSecond;
        var speed=lastSample==0||seconds<=0||seconds>.5||h.Locked?0:Math.IEEERemainder(angle-lastAngle,360)/(6*seconds);
        lastAngle=angle;lastSample=time;
        if(Walkthrough(b.Definition.Guid)){
            if(PortHooks.Request(b,action?.Operation) is {} message)
                return new(message,angle,speed,Ready:true);
            if(action?.Operation is MotorAction.Close or MotorAction.CloseFront or MotorAction.CloseRear or MotorAction.Front or MotorAction.Back)action=null;
        }
        if(!b.Enabled||!b.Supplied||!b.Grid.GridIsTurnedOn){
            if(driving&&!h.Locked)h.SetVelocity(0);
            Reset(b);return new("Power offline",angle,speed);
        }
        if(command is {} prior&&(prior!=h.Velocity||h.Locked||h.EnableLocalLimits))Reset(b);
        // A delayed text edit cannot restart a parked, stopped or disabled motor.
        if(action is {Operation:MotorAction.Retarget} edit){
            action=driving&&goal!=0&&!parking.HasValue&&!h.Locked&&!h.EnableLocalLimits
                ?edit with{Operation=MotorAction.Spin}:null;
        }
        if(action is {} a&&double.IsFinite(a.Value)){
            if(a.Operation==MotorAction.Release){
                Reset(b);h.SetVelocity(0);
                if(h.Locked)h.SetLocked(false);
            }else if(!h.EnableLocalLimits||a.Operation==MotorAction.Stop){
                if(h.Locked&&a.Operation==MotorAction.Stop){h.SetVelocity(0);return new("Locked",angle,Ready:true);}
                if(h.Locked){h.SetVelocity(0);h.SetLocked(false);}
                goal=a.Operation==MotorAction.Spin?Math.Clamp(a.Value,-60,60):0;
                if(goal!=0)spinTarget=goal;
                approach=null;
                parking=a.Operation==MotorAction.Park?(a.Value%360+360)%360:null;
                driving=true;command=null;
            }
        }
        if(h.EnableLocalLimits){if(action?.Operation==MotorAction.Stop)h.SetVelocity(0);Reset(b);return new("Disable native angle limits to use spin and indexing.",angle,speed);}
        if(h.Locked){
            if(!Walkthrough(b.Definition.Guid))return new("Locked",angle,Ready:true);
            // A locked hinge becomes a shared-motion joint. Check both deck
            // transforms, since the hinge angle alone can be stale on restore.
            var fixedDeck=WorldTransform.TransformDirection(new Vector3D(1,0,0),h.WorldSpacePivotTransform);
            var ringDeck=WorldTransform.TransformDirection(new Vector3D(1,0,0),h.GetConnectedComponent().WorldSpacePivotTransform);
            bool aligned=RotorDynamics.DecksAligned(Vector3D.Dot(fixedDeck,ringDeck));
            return new(aligned?"Locked · decks aligned. Press F on a door to open it.":"Locked off index · use Align and lock to board.",angle,Ready:true);
        }
        double inertia=Inertia(h);
        string text="Native control";
        double idle=(double)(b.Definition.ConsumedResource?.Amount??FixedPoint.Zero);
        if(driving){
            if(inertia<=0||seconds<=0||seconds>.5){
                Power(b,0);
                return new("Waiting for moving head physics",angle,speed,Ready:true);
            }
            double acceleration=Math.Min(1,h.Force/inertia/Rad);
            (double Rpm,bool Lock) step=parking is double index
                ?(approach??=new()).Next(angle,speed,index,seconds,acceleration)
                :(RotorDynamics.Next(speed,goal,60,seconds,acceleration),false);
            if(step.Lock){
                h.SetVelocity(0);h.SetLocked(true);Reset(b);
                return new("Checking lock…",angle,Ready:true);
            }
            double available=0;
            if(b.Grid.Entity.TryGet<ResourceDistributorComponent>()?.TryGetResourceStats(StringId.Get("ResourceElectricity")) is {} s)
                available=Math.Max(0,(double)(s.AvailableResources-s.ConsumedResources));
            var rpm=RotorDynamics.PowerLimitedRpm(inertia,speed,step.Rpm,seconds,idle+ExtraKw+available,idle);
            double requested=RotorDynamics.PowerKw(inertia,speed,rpm,seconds,idle);
            Power(b,requested-idle);
            command=(float)(rpm*Rad);
            if(h.Velocity!=command.Value)h.SetVelocity(command.Value);
            text=parking.HasValue?$"Indexing to {parking:0.0}°":$"Set point {goal:0.00} rpm";
            if(Math.Abs(rpm-step.Rpm)>.001)text+=" · power limited";
            if(goal==0&&parking==null&&Math.Abs(speed)<.01){h.SetVelocity(0);Reset(b);text="Stopped";}
        }
        double? absolute=null;
        if(h.ConnectedEntity?.TryGet<CubeBlockComponent>()?.Grid is {} top&&
           top.Data.TryGet<RigidBodyData>(out var body)){
            var axis=WorldTransform.TransformDirection(new Vector3D(0,0,-1),h.WorldSpacePivotTransform);
            absolute=Math.Abs(Vector3D.Dot((Vector3D)body.AngularVelocity,axis))/Rad;
        }
        return new(text,angle,speed,driving?goal:h.Velocity/Rad,idle+ExtraKw,inertia,true,absolute);
    }
}

