using SE2Core;
using Keen.Game2.Client.WorldObjects.CubeGrids;
using Keen.VRage.Core.Model;
using Keen.VRage.Library.Extensions;
using Keen.VRage.Render.Data;
using Keen.Game2.Client.WorldObjects.CubeBlocks.Render;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Render.EngineComponents;
using Keen.VRage.Render.Materials.Templates;
using N = System.Numerics.Vector3;

using Keen.VRage.Core.Game.Components;
using Keen.VRage.Multiplayer.SecureIds;
using Keen.Game2.Simulation.GameSystems.Permissions;
using Keen.Game2.Simulation;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Production;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Resources;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.ResourceDistribution.Resources;
using Keen.VRage.Multiplayer;
using Keen.VRage.Multiplayer.Replications.InProcess;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Game.GameSystems.GameTimes;
using Keen.VRage.Core.Game.Utils;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.DCS.Components;
using System.Collections.Concurrent;

namespace HaxCollars.Game;
[FeatureDeclarations]
internal static class PortHooks
{
    static Feature feature=null!;
    internal static readonly ConcurrentDictionary<Entity,Port> active=new();

    public static void Declare()=>feature=Feature.Define("Collar gates",f=>{
        PortCollider.Define(f);
        // The powered override can inline the tiny base scene callback.
        f.Postfix(typeof(PowerableBlockComponent),"OnAddedToScene",typeof(PortHooks),nameof(Added),args:[]);
        f.Prefix(typeof(PowerableBlockComponent),"OnBeforeRemovedFromScene",typeof(PortHooks),nameof(Removed),args:[]);
        f.Postfix(typeof(CubeBlockComponent),"OnAddedToScene",typeof(PortHooks),nameof(Added),args:[]);
        f.Prefix(typeof(CubeBlockComponent),"OnBeforeRemovedFromScene",typeof(PortHooks),nameof(Removed),args:[]);
        f.Prefix(typeof(GridRenderComponent),"OnBeforeRemovedFromScene",typeof(PortHooks),nameof(ReleaseGrid),args:[]);
        f.Prefix(typeof(BlockRenderComponent),"Destroy",typeof(PortHooks),nameof(ReleaseBlock),args:[]);
        f.Postfix(typeof(Scene),"Tick",typeof(PortHooks),nameof(Step),args:[typeof(bool)]);
        f.Prefix(typeof(HingeComponent),"SetLocked",typeof(PortHooks),nameof(KeepLocked),args:[typeof(bool)]);
    });
    static bool KeepLocked(HingeComponent __instance,bool __0)=>
        __0||!active.TryGetValue(__instance.Entity,out var p)||!p.Busy;
    // A sleeve may serve one transfer at a time. This reservation never
    // changes the passage motor, its velocity or the player's piston lock.
    internal static readonly ConcurrentDictionary<Entity,Port> reservations=new();
    internal static string? Request(PowerableBlockComponent b,MotorAction? action){
        bool open=action is MotorAction.Front or MotorAction.Back;
        if(!active.ContainsKey(b.Entity))Added(b);
        if(!active.TryGetValue(b.Entity,out var p)||!feature.On)return open?"Transfer controller unavailable.":null;
        if(action==MotorAction.Close)p.Close();
        if(action is MotorAction.CloseFront or MotorAction.CloseRear)p.CloseSide(action==MotorAction.CloseFront);
        if(open){
            p.Expiry=0;
            var result=p.Open(action==MotorAction.Front?-1:1);
            if(!p.Busy||!p.Status.Contains(result)){p.Reason=result;p.Expiry=Environment.TickCount64+4000;}
            return result;
        }
        if(action!=null)p.Expiry=0;
        if(Environment.TickCount64<p.Expiry&&b.Entity.TryGet<HingeComponent>() is {Locked:true})return p.Reason;
        if(!p.Busy)return null;
        return action!=null?"Close the collar gates and wait for the sleeves.":p.Status;
    }
    internal static void Added(CubeBlockComponent __instance){
        try{
            if(Drive.IsCollar(__instance.Definition.Guid))Rider.Bearings.TryAdd(__instance.Entity,0);
            if(__instance is CubeBlockComponent b&&PortSpec.Find(b.Definition.Guid) is {} spec)
                if(!active.ContainsKey(b.Entity)&&active.TryAdd(b.Entity,new Port(b,spec)))
                    Log.Write($"Collar registered {b.Definition.Guid} · {(b.Entity.Scene==Sessions.Server?.Scene?"server":"client")}");
        }catch(Exception ex){Feature.HookFailed(typeof(PortHooks),nameof(Added),ex);}
    }
    static void Removed(CubeBlockComponent __instance){
        try{Rider.Bearings.TryRemove(__instance.Entity,out _);if(active.TryRemove(__instance.Entity,out var drive))drive.Remove();}
        catch(Exception ex){Feature.HookFailed(typeof(PortHooks),nameof(Removed),ex);}
    }
    static void ReleaseGrid(GridRenderComponent __instance){
        try{foreach(var d in active.Values)if(d.Uses(__instance))d.Release();}
        catch(Exception ex){Feature.HookFailed(typeof(PortHooks),nameof(ReleaseGrid),ex);}
    }
    static void ReleaseBlock(BlockRenderComponent __instance){
        try{if(active.TryGetValue(__instance.Entity,out var d))d.Release();}
        catch(Exception ex){Feature.HookFailed(typeof(PortHooks),nameof(ReleaseBlock),ex);}
    }
    static void Step(Scene __instance){
        try{
            if(active.IsEmpty||!feature.On||!__instance.IsCurrentThreadDCS()||Sessions.Client is not {} client||
               Sessions.Server is not {} server||client.IsUnloading||server.IsUnloading)return;
            bool sim=__instance==server.Scene;
            if(!sim&&__instance!=client.Scene)return;
            var session=sim?server:client;
            var time=session.Get<IGameTime>();
            if(time.DeltaTime!=UpdateTime.TIME_PER_FRAME||session.TryGet<ILoadingPhase>()?.SyncLoading==true)return;
            if(sim){
                var player=server.TryGet<IInProcessClientProvider>();
                var ids=server.SessionComponents.Components.OfType<IdentitiesSessionComponent>().FirstOrDefault();
                if(player==null||ids==null||!ids.LocalIdentity.IsValid()||ids.GetClientIds().Any(id=>id!=player.LocalClientId))return;
                if(Interlocked.Exchange(ref GateUse.Pending,null) is {} request&&
                    Environment.TickCount64-request.Sent<650&&active.TryGetValue(request.Target,out var selected)&&
                    request.Target.Scene==__instance&&__instance.IsEntityAlive(request.Target.DEntity)){
                    var motor=selected.Motor();
                    var access=server.SessionComponents.Components.OfType<PermissionsSessionComponent>().FirstOrDefault();
                    request.Status=motor==null?"Reconnect the collar ring.":access==null||!access.IsOwner(motor.Grid,ids.LocalIdentity)
                        ?"Use the owning collar grid.":motor.Toggle(request.Side);
                    Log.Write($"Collar F · {request.Status}");
                }
            }
            if(!sim)GateUse.Refresh();
            foreach(var (e,d) in active){
                if(e.Scene!=__instance||!__instance.IsEntityAlive(e.DEntity)||!d.Prepare(session))continue;
                if(sim)d.Step(time.FrameTime.Ticks);
                else {
                    d.Server??=session.SessionComponents.Components.OfType<IInProcessReplicationPairingProvider>().FirstOrDefault()?.GetPairedObject(e);
                    if(d.Server!=null&&active.TryGetValue(d.Server,out var src)){d.Ready=src.Ready;d.Show(client,src.Fraction);}
                }
            }
        }catch(Exception ex){Feature.HookFailed(typeof(PortHooks),nameof(Step),ex);}
    }
}
internal sealed class Port(CubeBlockComponent block,PortSpec spec)
{
    internal long Expiry;
    internal string? Reason;
    public Entity? Server;
    public volatile TransferPose Fraction=TransferPose.Shut;
    internal bool Walk=>spec.Walk;
    internal volatile bool Ready;
    long last;
    PortCollider? shape;
    Port? mate,controller;
    internal Entity Grid=>block.Grid.Entity;
    internal Port? Motor(){
        if(!spec.Moving)return this;
        var parent=block.Entity.Components.OfType<MechanicalBlockComponent>().FirstOrDefault()?.ConnectedEntity;
        if(parent?.TryGet<PowerableBlockComponent>() is {} motor&&
            parent.Scene==block.Entity.Scene&&parent.TryGet<HingeComponent>()?.ConnectedEntity==block.Entity){
            PortHooks.Added(motor);
            if(PortHooks.active.TryGetValue(parent,out var linked)&&!linked.Spec.Moving&&linked.Spec.Passage==spec.Passage)
                return linked;
        }
        return PortHooks.active.Values.FirstOrDefault(p=>!p.Spec.Moving&&p.Block.Entity.Scene==block.Entity.Scene&&
            p.Block.Entity.TryGet<HingeComponent>()?.ConnectedEntity==block.Entity);
    }
    internal string Toggle(int sign){
        if(Math.Abs(sign) is <1 or >PortSpec.LastKey)return "Unknown collar control.";
        if(Math.Abs(sign)==3){
            if(Busy)return "Close the collar gates and wait for the sleeves.";
            if(!Locked(out _))return "Park and lock the collar first.";
            return block is PowerableBlockComponent motor && Drive.FromInside(motor,MotorAction.Spin)
                ?"Resuming spin…":"Motor unavailable.";
        }
        if(Math.Abs(sign)==2){
            if(Busy)return "Close the collar gates before parking.";
            if(Locked(out _))return "Parked and locked.";
            return block is PowerableBlockComponent b&&Drive.FromInside(b,MotorAction.Park)?"Parking at 0°…":"Motor unavailable.";
        }
        var route=RouteFor(sign);
        if(!route.Active)return Open(sign);
        if(!route.Requested)return route.Message;
        route.Requested=false;
        return route.Name+" · closing paired gates";
    }
    sealed class Route(int side){
        internal readonly int Side=side;
        internal string Name=>Side<0?"Front":"Rear";
        internal bool Active,Requested;
        internal PistonComponent? Passage;
        internal Entity? Entity;
        internal long Deadline;
        internal string Message="Closed";
        internal void Reset(){
            if(Entity!=null)PortHooks.reservations.TryRemove(Entity,out _);
            Passage=null;Entity=null;Active=Requested=false;Deadline=0;Message="Closed";
        }
    }
    readonly Route front=new(-1),rear=new(1);
    Route RouteFor(int side)=>side<0?front:rear;
    public bool Busy=>front.Active||rear.Active||Fraction!=TransferPose.Shut;
    public string Status=>front.Active&&rear.Active?front.Message+" · "+rear.Message:
        front.Active?front.Message:rear.Active?rear.Message:"Gates closed";
    internal bool FrontRequested=>front.Requested;
    internal bool RearRequested=>rear.Requested;
    internal void CloseSide(bool first){(first?front:rear).Requested=false;}
    public void Close(){front.Requested=rear.Requested=false;}
    public void Remove(){
        front.Reset();rear.Reset();
        if(mate!=null)mate.controller=null;
        if(controller!=null)controller.Close();
        mate=controller=null;
        Release();
    }
    bool Locked(out Port? ring){
        ring=null;
        if(block is not PowerableBlockComponent {Enabled:true,Supplied:true,Functional:true} power||
           !power.Grid.GridIsTurnedOn||block.Entity.TryGet<HingeComponent>() is not {Locked:true,IsConnected:true} h||
           h.ConnectedEntity is not {} e||!PortHooks.active.TryGetValue(e,out ring)||ring.Spec.Passage!=spec.Passage||
           !ring.Spec.Moving||ring.shape is not {Alive:true}||ring.Block.BuildProgress<1||ring.Block.IsDestroyed)return false;
        var a=block.Data.GetWorldTransform();
        var b=ring.Block.Data.GetWorldTransform();
        var origin=new Vector3D(.125,.125,.125);
        if((WorldTransform.Transform(origin,a)-WorldTransform.Transform(origin,b)).Length()>.005)return false;
        foreach(var axis in new[]{new Vector3D(1,0,0),new Vector3D(0,0,1)})
            if(!RotorDynamics.DecksAligned(Vector3D.Dot(WorldTransform.TransformDirection(axis,a),WorldTransform.TransformDirection(axis,b))))return false;
        return true;
    }
    internal PortSpec Spec=>spec;
    internal CubeBlockComponent Block=>block;
    internal bool Fits(CubeBlockComponent candidate,int sign){
        if(candidate.IsDestroyed||candidate.Definition.Guid!=spec.Passage||candidate.BuildProgress<1||candidate.Grid!=block.Grid)return false;
        var frame=block.Data.GetWorldTransform();
        var target=candidate.Data.GetWorldTransform();
        var face=WorldTransform.Transform(new Vector3D(.125,.125,.125+sign*3),frame);
        var baseCentre=WorldTransform.Transform(new Vector3D(.125,.125,.125),target);
        var axial=WorldTransform.TransformDirection(new Vector3D(0,0,sign),frame);
        var piston=WorldTransform.TransformDirection(new Vector3D(0,1,0),target);
        return (face-baseCentre).Length()<.005&&Vector3D.Dot(axial,piston)>.999999;
    }
    static bool Complete(PistonComponent p)=>p.IsConnected&&
        p.ConnectedEntity?.TryGet<CubeBlockComponent>() is {IsDestroyed:false,BuildProgress:>=1};
    public string Open(int sign){
        var route=RouteFor(sign);
        if(route.Active)return route.Message;
        if(Busy&&!spec.Walk)return "Close the current transfer first.";
        if(Sessions.Server is not {} session||!Prepare(session))return "Waiting for stationary gate collision.";
        if(block.Entity.TryGet<HingeComponent>()?.ConnectedEntity?.TryGet<CubeBlockComponent>() is {} head){
            PortHooks.Added(head);
            if(!PortHooks.active.TryGetValue(head.Entity,out var other)||!other.Prepare(session))
                return "Waiting for rotating gate collision.";
        }else return "No ring on this hinge.";
        if(!Locked(out var ring)||ring==null)return "Align and lock the powered collar at 0° first.";
        if((mate!=null&&mate!=ring)||(ring.controller!=null&&ring.controller!=this))return "Wait for sleeve withdrawal.";
        foreach(var c in ring.Block.Grid.CubeBlockStorage.GetAllCubeBlocks()){
            if(c==null||c.IsDestroyed||c.Entity.TryGet<PistonComponent>() is not {} p)continue;
            if(!ring.Fits(c,sign)){
                var center=WorldTransform.Transform(new Vector3D(.125,.125,.125+3*sign),ring.Block.Data.GetWorldTransform());
                var other=WorldTransform.Transform(new Vector3D(.125,.125,.125),c.Data.GetWorldTransform());
                if((center-other).Length()<.75)return "Check the passage size, alignment and construction.";
                continue;
            }
            if(spec.Height>.75f&&Math.Abs(Vector3D.Dot(
                WorldTransform.TransformDirection(new Vector3D(1,0,0),ring.Block.Data.GetWorldTransform()),
                WorldTransform.TransformDirection(new Vector3D(0,0,1),c.Data.GetWorldTransform())))<.9999)
                return "Rotate the passage a quarter turn so the tall edges line up.";
            if(!Complete(p))return "Connect and finish building the passage head before boarding.";
            if(!PortHooks.reservations.TryAdd(p.Entity,this))return "Passage already in use.";
            route.Passage=p;route.Entity=c.Entity;
            break;
        }
        // The walk-through is a manually controlled corridor. Only the
        // compact fly-through retains its timed single-outlet interlock.
        if(!spec.Walk&&route.Passage==null)route.Deadline=last+15*TimeSpan.TicksPerSecond;
        route.Active=route.Requested=true;
        mate=ring;ring.controller=this;
        return route.Message=route.Name+" · seating sleeve";
    }
    public void Step(long now){
        float dt=(float)Math.Clamp((now-last)/(double)TimeSpan.TicksPerSecond,0,.05);last=now;
        if(spec.Moving){
            if(Fraction!=TransferPose.Shut&&controller==null){
                var closing=Fraction.Advance(-1,false,dt).Advance(1,false,dt);
                if(shape!.CanMove(closing,null)&&shape.Move(closing))Fraction=closing;
            }
            return;
        }
        Ready=Locked(out var ring);
        if(block.Entity.TryGet<HingeComponent>()?.ConnectedEntity is {} head&&PortHooks.active.TryGetValue(head,out var connected))
            connected.Ready=Ready&&connected==ring;
        if(!Busy)return;
        if(!Ready||ring!=mate)Close();
        Advance(front,now,dt);
        Advance(rear,now,dt);
        if(!Busy&&mate!=null){mate.controller=null;mate=null;}
    }
    void Advance(Route route,long now,float dt){
        if(!route.Active)return;
        if(route.Requested&&((route.Deadline!=0&&now>=route.Deadline)||
            (route.Passage is {} piston&&(route.Entity==null||!block.Entity.Scene.IsEntityAlive(route.Entity.DEntity)||
             !Complete(piston)||mate==null||!mate.Fits(route.Entity.Get<CubeBlockComponent>(),route.Side)))))
            route.Requested=false;
        var next=Fraction.Advance(route.Side,route.Requested,dt);
        if(route.Requested&&next==Fraction)return;
        if(mate?.shape is {Alive:true} partner&&mate.Block.Grid!=null){
            if(!shape!.CanMove(next,mate.Block.Grid.Entity)||!partner.CanMove(next,block.Grid.Entity)){
                if(!route.Message.EndsWith("obstructed"))Log.Write(route.Name+" transfer sweep blocked");
                route.Message=route.Name+" · obstructed";return;
            }
            if(!partner.Move(next))return;
            mate.Fraction=next;
        }else if(!shape!.CanMove(next,null)){
            route.Message=route.Name+" · clear the stationary gate";return;
        }
        if(!shape!.Move(next))return;
        Fraction=next;
        float stroke=Math.Abs(next.At(route.Side));
        if(!route.Requested&&stroke==0){route.Reset();return;}
        route.Message=route.Name+(!route.Requested?(stroke>1?" · closing":" · withdrawing"):
            stroke>=2?(route.Deadline!=0?" · timed crossing":" · open"):stroke<=1?" · seating":" · opening");
    }
    const RenderFlags Flags=RenderFlags.Visible|RenderFlags.IsBlockGrid|RenderFlags.ThirdPersonCharacter;
    RootEntity root;
    readonly Dictionary<int,ModelEntity> parts=new();
    RelativeTransform previous;
    TransferPose? drawn;
    public bool Prepare(Session session){
        if(block.IsDestroyed||block.Grid.GridClosing||block.BuildProgress<1&&!Busy)return false;
        shape??=PortCollider.Mount(session,block,spec);
        return shape is {Alive:true};
    }
    public bool Uses(GridRenderComponent grid)=>root.IsValid&&grid.RenderRootEntity.Id.Equals(root.Id);
    ColorHSV? paint;
    public void Show(Session session,TransferPose fraction){
        if(!Prepare(session)||!shape!.Move(fraction))return;
        Fraction=fraction;
        if(block.Grid.Entity.TryGet<GridRenderComponent>() is not {} render||!render.RenderRootEntity.IsValid)return;
        if(root.IsValid&&!Uses(render))Release();
        var pose=block.Data.Get<RelativeTransform>();
        if(drawn==fraction&&previous.Equals(in pose)&&Nullable.Equals(paint,block.Color)){Glow();return;}
        root=render.RenderRootEntity;
        var contracts=RenderEngineComponent.Instance.RenderContracts;
        for(int i=0;i<spec.Count;i++){
            var piece=spec.Parts[i];
            // At the end stop the leaf is inside the pocket. Its inner edge
            // is coplanar with the jamb. Retire only that leaf's renderer.
            if(piece.Gate&&Transfer.Gates(fraction.At(piece.Side))>=1){
                if(parts.Remove(i,out var hidden))hidden.Dispose();
                continue;
            }
            var model=piece.Model;
            if(model==Guid.Empty)continue;
            var offset=spec.VisualOffset(i,fraction);
            var transform=pose*new RelativeTransform(offset,Quaternion.Identity);
            if(parts.TryGetValue(i,out var existing))existing.UpdateTransform(transform);
            else {
                if(piece.Gate&&piece.Side==lit)model=spec.Lit(piece);
                var added=contracts.CreateModelEntity("Collar gate",new ResourceHandle<ModelAsset>(model),transform,root,Flags);
                parts.Add(i,added);
                if(paint is {} tint)added.SetEntityCustomData(new ColoringCustomData{PrimaryColoringHSV=tint});
            }
        }
        if(!Nullable.Equals(paint,block.Color)){
            paint=block.Color;
            ColoringCustomData? color=paint is {} hsv?new ColoringCustomData{PrimaryColoringHSV=hsv}:null;
            foreach(var leaf in parts.Values)leaf.SetEntityCustomData(color);
        }
        previous=pose;drawn=fraction;Glow();
    }
    int lit;
    void Glow(){
        int side=GateUse.Highlight(block.Entity);
        if(side==lit)return;
        static bool Focus(PortSpec.Piece p,int target)=>p.Side==target;
        foreach(var (index,entity) in parts){
            var p=spec.Parts[index];
            if((p.Gate||PortSpec.IsKey(p))&&Focus(p,side)!=Focus(p,lit)){
                entity.UpdateModel(new ResourceHandle<ModelAsset>(Focus(p,side)?spec.Lit(p):p.Model));
                ColoringCustomData? data=paint is {} hsv?new ColoringCustomData{PrimaryColoringHSV=hsv}:null;
                entity.SetEntityCustomData(data);
            }
        }
        lit=side;
    }
    public void Release(){
        lit=0;
        foreach(var p in parts.Values)p.Dispose();
        parts.Clear();paint=null;root=default;drawn=null;
    }
}
