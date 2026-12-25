using System.Runtime.CompilerServices;
using Hax.Docking;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.GameSystems.Queries;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Components;
using Keen.VRage.Physics.Data;
using Keen.VRage.Physics.Queries;
using Keen.VRage.Voxels.Components;
using SE2Core;
using Alignment=Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks.MechanicalBlockCounterpartAlignmentComponent;

namespace HaxMechanical.Game;

// A constraint component dedicated to this dock owns each scene's joint.
// Never fake a connector peer: a parked grid cannot convey to a voxel.
internal sealed class TerrainLatch
{
    static readonly ConditionalWeakTable<Entity,TerrainLatch> registered=new();
    internal LandingMode Mode {get;private set;}
    internal bool Held=>ground!=null || restoring;
    internal bool Attached=>ground!=null;
    internal bool Ready=>ready;
    internal bool Active=>Mode!=0 || Held || pending!=0 || command!=0;
    internal string Message {get;private set;}="";
    Entity? ground,source,clientGround;
    Vector3D site;
    bool restoring,inhibit,ready,ownRequest,wasConnected;
    int wait,scan,miss,command;
    DockAction pending;
    static readonly string Parking="Keen.Game2.Simulation.WorldObjects.Movement.IParkingBrake.";

    internal static void Define(Feature f)
    {
        f.Postfix(typeof(ConnectorComponent),"RequestConnect",typeof(TerrainLatch),nameof(Connect));
        f.Postfix(typeof(ConnectorComponent),"RequestDisconnect",typeof(TerrainLatch),nameof(Disconnect));
        f.Postfix(typeof(ConnectorComponent),"get_IsReadyToConnect",typeof(TerrainLatch),nameof(Available));
        f.Postfix(typeof(Alignment),"get_IsOpenToPairWithCounterpart",typeof(TerrainLatch),nameof(Pairable));
        f.Prefix(typeof(Alignment),"RequestStartAligning",typeof(TerrainLatch),nameof(BeginAlignment));
        f.Postfix(typeof(Alignment),Parking+"RequestToggle",typeof(TerrainLatch),nameof(Toggle));
        f.Postfix(typeof(Alignment),Parking+"get_IsParked",typeof(TerrainLatch),nameof(Parked));
        f.Postfix(typeof(Alignment),Parking+"get_CanPark",typeof(TerrainLatch),nameof(CanPark));
    }

    static void Connect(ConnectorComponent __instance)
    {
        if(registered.TryGetValue(__instance.Entity,out var l) && !l.ownRequest && l.Mode!=0 &&
            !l.Held && !__instance.IsConnected && __instance.ConnectedEntity==null)
            Interlocked.CompareExchange(ref l.command,1,0);
    }
    static void Disconnect(ConnectorComponent __instance)
    {
        if(registered.TryGetValue(__instance.Entity,out var l) && !l.ownRequest)
            Interlocked.Exchange(ref l.command,-1);
    }
    static void Available(ConnectorComponent __instance,ref bool __result)
    {
        if(__result && registered.TryGetValue(__instance.Entity,out var l) && l.Held)__result=false;
    }
    static bool BeginAlignment(Alignment __instance)=>
        !registered.TryGetValue(__instance.Entity,out var l) || !l.Held;
    static void Pairable(Alignment __instance,ref bool __result)
    {
        if(__result && registered.TryGetValue(__instance.Entity,out var l) && l.Held)__result=false;
    }
    static void Toggle(Alignment __instance)
    {
        if(__instance.UseForParking && registered.TryGetValue(__instance.Entity,out var l)){
            if(l.Held)Interlocked.Exchange(ref l.command,-1);
            else if(l.ready && __instance.CurrentStatus==0)Interlocked.CompareExchange(ref l.command,1,0);
        }
    }
    static void Parked(Alignment __instance,ref bool __result)
    {
        if(registered.TryGetValue(__instance.Entity,out var l) && l.Held)__result=true;
    }
    static void CanPark(Alignment __instance,ref bool __result)
    {
        if(__instance.UseForParking && registered.TryGetValue(__instance.Entity,out var l) && l.ready)__result=true;
    }
    internal void Send(DockAction action)=>pending=action;
    internal DockSave Save(DockSave state)=>state with {Landing=Mode,Anchored=Held,Inhibit=inhibit,
        Site=Held?(site.X,site.Y,site.Z):default};
    internal void Restore(DockSave state)
    {
        Mode=state.Landing;
        restoring=state.Anchored;
        site=new Vector3D(state.Site.X,state.Site.Y,state.Site.Z);
        inhibit=state.Inhibit;
    }

    // All positions are in the same block frame as DockCollider. Reject grids
    // and other intervening bodies, even if a terrain hit is also in the ray.
    static Entity? Probe(Session session,CubeBlockComponent block,DockVisual dock,bool maintain,
        out bool obstruction,out bool touching)
    {
        obstruction=touching=false;
        var world=session.SessionComponents.Components.OfType<IPhysics>().FirstOrDefault();
        var grid=block.Grid.Entity;
        if(world==null || !world.HasBody(grid.DEntity) || grid.TryGet<GridPhysicsComponent>() is not {} body ||
            ((IPhysicsMotionProvider)body).Motion!=BodyArgs.Motion.Dynamic)return null;
        var pose=block.Data.GetWorldTransform();
        bool wide=dock.Index is 2 or 3;
        var face=new Vector3D(.125,.125,DockVisual.FaceZ(dock.Index)-dock.Drive.Position);
        var centre=WorldTransform.Transform(face,pose);
        var axis=WorldTransform.Transform(face+Vector3D.Forward,pose)-centre;
        double radius=dock.HasHatch?(wide?1.19:.625):.19;
        Entity? voxel=null;
        int supported=0;
        for(int i=0;i<5;i++){
            var offset=i switch{0=>Vector3D.Zero,1=>Vector3D.Right,2=>Vector3D.Left,3=>Vector3D.Up,_=>Vector3D.Down};
            var tip=WorldTransform.Transform(face+offset*radius,pose);
            using var hits=Keen.VRage.Library.Memory.Buffer.Inline4<SweepQueryHit>("Dock rim");
            using var ray=RayCastArgs.CreateFromTo(tip-axis*.09,tip+axis*(maintain?.16:.10));
            world.CastRay(hits,in ray,CollisionPreset.Default);
            bool support=false;
            foreach(var hit in hits){
                if(hit.Body==grid.DEntity)continue;
                if(!session.Scene.IsEntityAlive(hit.Body)){obstruction=true;continue;}
                var entity=Entity.TryGetFromDataEntity(new DEntityContext(session.Scene,hit.Body));
                if(entity?.TryGet<VoxelStorageComponentBase>()==null){obstruction=true;continue;}
                touching=true;
                if(hit.IsInsideHit() || Vector3D.Dot(axis,(Vector3D)hit.Normal)>-.94)continue;
                if(voxel!=null && entity!=voxel){obstruction=true;continue;}
                voxel=entity;
                support=true;
            }
            if(i!=0 && support)supported++;
        }
        if(voxel==null || !world.HasBody(voxel.DEntity))return null;
        if(maintain)return supported>=2?voxel:null;
        if(!grid.Data.TryGet<RigidBodyData>(out var rb) ||
           !grid.Data.TryGet<RigidBodyMassProperties>(out var mass))return null;
        var pivot=WorldTransform.Transform(mass.CenterOfMass,grid.Data.GetWorldTransform());
        var velocity=(Vector3D)rb.LinearVelocity+Vector3D.Cross((Vector3D)rb.AngularVelocity,centre-pivot);
        if(voxel.Data.TryGet<RigidBodyData>(out var other)){
            velocity-=(Vector3D)other.LinearVelocity;
            if(voxel.Data.TryGet<RigidBodyMassProperties>(out var vm))
                velocity-=Vector3D.Cross((Vector3D)other.AngularVelocity,centre-WorldTransform.Transform(vm.CenterOfMass,voxel.Data.GetWorldTransform()));
        }
        return LandingRule.Contact(supported,obstruction,velocity.Length(),rb.AngularVelocity.Length())?voxel:null;
    }
    void Release(Entity server,string message)
    {
        if(ground!=null)server.TryGet<SharedMotionPhysicsConstraintComponent>()?.ClearConstraints();
        ground=source=null;
        restoring=ready=false;
        inhibit=Mode!=0;
        wait=scan=miss=0;
        Message=message;
    }

    static bool TryAttach(SharedMotionPhysicsConstraintComponent slot,Entity entity,Entity rock){
        if(!slot.TryAddConstraint(rock.DEntity))return false;
        if(entity.TryGet<CubeBlockComponent>() is {} block && DockVisual.HasTravel(DockVisual.Identify(block)) &&
            !DockJoint.Find(entity,out _)){slot.ClearConstraints();return false;}
        return true;
    }

    internal void Client(Session session,DockVisual dock)
    {
        if(!DockVisual.IsConnector(dock.Index) || !Instruments.Valid(session,dock.Block))return;
        var entity=dock.Block.Entity;
        if(clientGround==null && ground==null)return;
        var slot=entity.TryGet<SharedMotionPhysicsConstraintComponent>();
        if(slot==null)return;
        if(dock.Retiring || ground==null){
            if(clientGround!=null)slot.ClearConstraints();
            clientGround=null;
            registered.Remove(entity);
            return;
        }
        if(clientGround!=null && slot.Count==1)return;
        clientGround=null;
        if(slot.Count!=0)return;
        var local=Probe(session,dock.Block,dock,true,out _,out _);
        if(local!=null && TryAttach(slot,entity,local)){
            clientGround=local;
            registered.AddOrUpdate(entity,this);
        }
    }

    internal void Step(Session session,CubeBlockComponent block,DockVisual dock,bool authorized)
    {
        var entity=block.Entity;
        var action=pending;
        pending=default;
        int signal=Interlocked.Exchange(ref command,0);
        if(dock.Retiring || !authorized || block.BuildProgress<1 || !Instruments.Valid(session,block)){
            if(Held)Release(entity,"Anchor released");
            registered.Remove(entity);
            Mode=0;ready=false;
            return;
        }
        var connector=entity.TryGet<ConnectorComponent>();
        if(connector==null)return;
        var alignment=entity.TryGet<Alignment>();
        bool linked=connector.IsConnected || connector.ConnectedEntity!=null;
        bool power=block is PowerableBlockComponent {Functional:true,Enabled:true,Supplied:true};
        var drive=dock.Drive;
        bool stopped=!drive.Moving && !drive.Cycling && !dock.ReturnHome;
        bool shut=!dock.HasHatch || drive.Closed==1;
        var slot=entity.TryGet<SharedMotionPhysicsConstraintComponent>();
        if(action==DockAction.ConnectorOnly){
            if(Held){Message="Unlock terrain first";return;}
            Mode=0;ready=inhibit=false;
            registered.Remove(entity);
            Message="";
            return;
        }
        if(action is DockAction.Manual or DockAction.Automatic){
            if(slot==null){Message="Update the HaxMechanical blocks to use terrain lock";return;}
            Mode=action==DockAction.Automatic?LandingMode.Automatic:LandingMode.Manual;
            scan=0;
        }
        if(Mode!=0 && !registered.TryGetValue(entity,out _))registered.AddOrUpdate(entity,this);
        if(wasConnected && !linked)inhibit=true;
        wasConnected=linked;
        if(action==DockAction.Unlock || signal<0){
            Release(entity,"Released · move clear to rearm");
            if(linked && action==DockAction.Unlock){
                ownRequest=true;
                try{connector.RequestDisconnect();}finally{ownRequest=false;}
            }
            else if(action==DockAction.Unlock && alignment!=null)alignment.RequestStopAligning();
            return;
        }
        if(ground!=null){
            if(linked || source!=block.Grid.Entity || slot?.Count!=1 || !session.Scene.IsEntityAlive(ground.DEntity) ||
                block is not PowerableBlockComponent {Functional:true}){
                drive.Stop();Release(entity,"Support lost");return;
            }
            if(!shut || drive.Cycling){drive.Stop();dock.ReturnHome=false;}
            site=block.Data.GetWorldTransform().Position;
            if(--scan>0)return;
            scan=10;
            if(Probe(session,block,dock,true,out _,out _)==ground)miss=0;
            else if(++miss>=3){drive.Stop();Release(entity,"Terrain contact lost");}
            return;
        }
        bool request=signal>0 || action==DockAction.Lock;
        if(linked){restoring=ready=false;Message="Connector locked";return;}
        if(!restoring && (!stopped || !power)){
            ready=false;
            Message=!stopped?"Stop travel before locking":"Power the dock";
            return;
        }
        if(!request && --scan>0)return;
        scan=8;
        bool candidate=alignment?.CurrentStatus is >0 ||
            entity.Components.OfType<IMechanicalBlockCounterpartProvider>().Any(p=>p.TryGetCounterpart()!=null);
        bool blocked=false,touching=false;
        Entity? rock=null;
        if(Mode!=0 && !candidate && (shut||inhibit) && slot!=null)
            rock=Probe(session,block,dock,false,out blocked,out touching);
        if(inhibit && !candidate && !blocked && !touching)inhibit=false;
        ready=rock!=null && !inhibit && shut;
        if(restoring && rock==null){
            if(candidate || ++wait>=30){drive.Stop();Release(entity,"Saved terrain contact unavailable");}
            return;
        }
        if(restoring && (block.Data.GetWorldTransform().Position-site).Length()>.20){
            drive.Stop();Release(entity,"Saved landing position changed");return;
        }
        var choice=LandingRule.Decide(Mode,false,false,request||restoring,false,candidate,stopped||restoring,shut,inhibit,rock!=null);
        if(choice==LandingDecision.Connector){
            ownRequest=true;
            try{connector.RequestConnect();}finally{ownRequest=false;}
            Message=connector.IsConnected?"Connector locked":"Connector nearby · align to lock";
            return;
        }
        if(choice!=LandingDecision.Anchor || rock==null || slot==null){
            Message=candidate?"Connector nearby":Mode==0?"Align a connector":!shut?"Close hatch for terrain":
                blocked?"Face obstructed":inhibit?"Move clear to rearm":rock!=null?"Terrain ready":
                touching?"Level the rim and slow down":"No terrain contact";
            return;
        }
        if(slot.Count!=0 || !TryAttach(slot,entity,rock)){Message="Terrain lock unavailable";return;}
        ground=rock;source=block.Grid.Entity;
        site=block.Data.GetWorldTransform().Position;
        restoring=inhibit=ready=false;
        Message="Anchored to terrain";
        VoxelStorageComponentBase.TryMakeSerializableVoxel(rock);
    }
}
