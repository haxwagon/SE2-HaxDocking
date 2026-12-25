using System.Collections.Concurrent;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core.Game.GameSystems.Queries;
using Keen.VRage.Physics.Queries;
using System.Reflection;
using Keen.Game2.Client.UI.HUD.Movement;
using Keen.VRage.Multiplayer.Replications.InProcess;
using System.Runtime.CompilerServices;
using Keen.Game2.Simulation;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.Game2.Simulation.GameSystems.Permissions;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.Game2.Simulation.WorldObjects.Shared.Movement;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.GameSystems.GameTimes;
using Keen.VRage.Core.Game.GameSystems.Gravity;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Game.Utils;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.CoreData;
using Keen.VRage.DCS.Internal;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Multiplayer;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Character;
using Keen.VRage.Physics.Data;
using SE2Core;

namespace HaxCollars.Game;

// The stationary core is never a gravity volume. A rotating deck or room
// supplies the frame, regardless of which blocks were used to build it. Jobs read one immutable sample.
[FeatureDeclarations]
internal static class Rider
{
    sealed record Sample(CharacterMovementComponent Movement,DEntity Entity,Vector3D Position,
        Vector3 Up,Entity? Client,Vector3 Spin,bool Ground,Entity Bearing);
    static volatile Sample? current;
    static Feature feature=null!;
    static FieldInfo? target,camera;
    static Feature hud=null!;
    public static void Declare(){
        hud=Feature.Define("Spin gravity indicator",f=>{
            var type=typeof(MovementHUDScreenViewModel);
            target=f.NeedField(type,"_targetEntity");
            camera=f.NeedField(type,"<CameraEntity>k__BackingField");
            f.Postfix(type,"Update",typeof(Rider),nameof(Indicator),args:[]);
        });
        feature=Feature.Define("Rotating deck support",f=>{
            f.Postfix(typeof(Scene),"Tick",typeof(Rider),nameof(Tick),args:[typeof(bool)]);
            f.Postfix(typeof(CharacterMovementComponent),"GetActivity",typeof(Rider),nameof(Activity));
            f.Prefix(typeof(CharacterMovementComponent),"EntityAlign",typeof(Rider),nameof(Align));
        });
    }

    // The game refreshes the two probe readings before this callback. Add
    // apparent acceleration only to the engineer's artificial channel. The
    // natural channel, physical gravity fields and non-rider HUDs stay intact.
    static void Indicator(MovementHUDScreenViewModel __instance){
        try{
            if(!hud.On||!feature.On||current is not {} rider||Sessions.Client is not {} session||
               target!.GetValue(__instance) is not Entity client||client.Scene!=session.Scene||
               camera!.GetValue(__instance) is not Entity view)return;
            if(client!=rider.Client){
                // The player may already have a HUD before replication pairing.
                var controller=session.SessionComponents.Components.OfType<ClientPlayersSessionComponent>()
                    .FirstOrDefault()?.LocalPlayerController;
                if(controller?.GetBottomControllable()?.Entity!=client)return;
            }
            var frame=view.Data.GetWorldTransform();
            var value=__instance.LocalArtificialGravity+WorldTransform.TransformDirectionInv(rider.Spin,frame);
            if(!float.IsFinite(value.LengthSquared()))return;
            __instance.LocalArtificialGravity=value;
            if(value.LengthSquared()>0)__instance.ShowIndicator=true;
            if(lastShown!=client){
                lastShown=client;
                Log.Write($"Spin HUD active | {value.Length()/9.80665:F3} g");
            }
        }catch(Exception ex){Feature.HookFailed(typeof(Rider),nameof(Indicator),ex);}
    }

    static void Activity(in WorldTransform __0,AdvancedCharacterControlData __4,DEntity __6,
                         ref Vector3? __9,ref CharacterPhysicsData.Activity __result){
        if(!feature.On||current is not {Ground:true} rider||!rider.Entity.Equals(__6)||
           (__0.Position-rider.Position).LengthSquared()>1)return;
        __9=rider.Up;
        __result=__4.IsJumping?CharacterPhysicsData.Activity.Jumping:CharacterPhysicsData.Activity.Walking;
    }
    static void Align(CharacterMovementComponent __instance,ref CharacterMovementComponent.EntityAlignData __0){
        // Vanilla converges once for static ground. Here the normal changes continuously.
        if(feature.On&&current is {Ground:true} r&&r.Movement==__instance)__0.Timer=0;
    }
    internal static readonly ConcurrentDictionary<Entity,byte> Bearings=new();
    static readonly List<Entity> pilots=new();
    static Entity? lastShown;
    static long nextReport;
    static readonly ConditionalWeakTable<Entity,Branch> branches=new();
    sealed class Branch
    {
        // Revisit downstream joints on topology changes, without walking the
        // whole ship every frame. Never cross the fixed side or another collar.
        readonly HashSet<CubeGridComponent> grids=new();
        readonly Queue<CubeGridComponent> queue=new();
        readonly HashSet<DEntity> rotating=new();
        long refresh,probe;
        CubeGridComponent? root;
        DEntity occupant;
        bool inside;
        internal bool Contains(Session session,Entity pilot,CubeGridComponent ring,CubeGridComponent hub,
                               Vector3D center,Vector3D axis,Vector3D down,double omega,long now){
            if(root!=ring||now>=refresh){
                grids.Clear();queue.Clear();grids.Add(ring);queue.Enqueue(ring);
                root=ring;refresh=now+TimeSpan.TicksPerSecond/3;probe=0;
                while(queue.TryDequeue(out var grid)&&grids.Count<64){
                    foreach(var block in grid.CubeBlockStorage.GetAllCubeBlocks()){
                        if(block==null||block.IsDestroyed||Drive.IsCollar(block.Definition.Guid)||
                           block.Entity.Components.OfType<MechanicalBlockComponent>().FirstOrDefault() is not {IsConnected:true,ConnectedEntity:{} peer}||
                           !session.Scene.IsEntityAlive(peer.DEntity)||
                           peer.TryGet<CubeBlockComponent>() is not {IsDestroyed:false} neighbour||
                           neighbour.Grid==hub||neighbour.Grid.GridClosing||Drive.IsCollar(neighbour.Definition.Guid)||
                           !grids.Add(neighbour.Grid))continue;
                        queue.Enqueue(neighbour.Grid);
                        if(grids.Count>=64)break;
                    }
                }
            }
            rotating.Clear();
            foreach(var grid in grids){
                if(grid==hub||grid.Entity is not {} e||!session.Scene.IsEntityAlive(e.DEntity)||grid.GridClosing||
                   !e.Data.TryGet<RigidBodyData>(out var body))continue;
                double spin=Vector3D.Dot((Vector3D)body.AngularVelocity,axis);
                if(RotorDynamics.CoRotating(omega,spin))rotating.Add(e.DEntity);
            }
            if(rotating.Count==0)return false;
            // Standing on an open deck works without a roof or a sealed room.
            if(pilot.Data.TryGet<CharacterSupportData>(out var supports)){
                bool contact=false;
                foreach(var hit in supports.CharacterContacts){
                    if(!hit.IsSupportContact)continue;
                    if(!rotating.Contains(hit.Entity)){probe=0;return false;}
                    contact=true;
                }
                if(contact){probe=0;return true;}
            }
            // Jumping or floating inside a room has no ground contact. Count
            // only the nearest real surface along each ray, including occlusion
            // by the static hub. No box around the whole swept cylinder.
            if(occupant==pilot.DEntity&&now<probe)return inside;
            occupant=pilot.DEntity;probe=now+TimeSpan.TicksPerSecond/12;
            inside=false;
            var physics=session.SessionComponents.Components.OfType<IPhysics>().FirstOrDefault();
            if(physics==null)return false;
            double Wall(Vector3D direction){
                using var hits=Keen.VRage.Library.Memory.Buffer.Inline4<SweepQueryHit>("Spin deck");
                using var ray=RayCastArgs.CreateFromTo(center,center+direction*64);
                physics.CastRay(hits,in ray,CollisionPreset.Default);
                double nearest=double.PositiveInfinity;
                bool moving=false;
                foreach(var hit in hits){
                    if(hit.Body==pilot.DEntity)continue;
                    double distance=(hit.Position-center).Length();
                    if(distance>=nearest)continue;
                    nearest=distance;moving=rotating.Contains(hit.Body);
                }
                return moving?nearest:double.PositiveInfinity;
            }
            var cross=Vector3D.Cross(axis,down);
            double floor=Wall(down);
            if(floor<=1.35)return inside=true;
            return inside=RotorDynamics.InRoom(floor,Wall(-down),Wall(axis),Wall(-axis),Wall(cross),Wall(-cross));
        }
    }

    static void Tick(Scene __instance){
        if(!feature.On||Sessions.Server is not {} server||server.Scene!=__instance||!__instance.IsCurrentThreadDCS())return;
        Sample? result=null;
        try{
            var previous=current;
            if(Bearings.IsEmpty||server.IsUnloading||Sessions.Client==null||
               server.TryGet<ILoadingPhase>()?.SyncLoading==true||server.Get<IGameTime>().DeltaTime!=UpdateTime.TIME_PER_FRAME)return;
            var local=server.TryGet<IInProcessClientProvider>();
            var ids=server.SessionComponents.Components.OfType<IdentitiesSessionComponent>().FirstOrDefault();
            var access=server.SessionComponents.Components.OfType<PermissionsSessionComponent>().FirstOrDefault();
            if(local==null||access==null||ids==null||!ids.LocalIdentity.IsValid()||
               ids.TryGetClientFromIdentity(ids.LocalIdentity)!=local.LocalClientId||
               ids.GetClientIds().Any(id=>id!=local.LocalClientId))return;
            pilots.Clear();
            server.TryFillAliveCharacters(pilots);
            var e=pilots.FirstOrDefault(p=>p.AsInterface<IOwnerProvider>()?.Owner==ids.LocalIdentity);
            if(e==null||e.TryGet<CharacterMovementComponent>() is not {} movement||
               movement.CurrentMovementState is not (CharacterMovementState.Ground or CharacterMovementState.Jetpack))return;
            var location=e.Data.GetWorldTransform();
            bool hasMass=e.Data.TryGet<RigidBodyMassProperties>(out var mass)&&mass.InvMass>0;
            var center=hasMass?WorldTransform.Transform((Vector3D)mass.CenterOfMass,location):location.Position;
            long now=server.Get<IGameTime>().FrameTime.Ticks;
            int spinning=0;
            foreach(var (motor,_) in Bearings){
                if(motor.Scene!=__instance||!__instance.IsEntityAlive(motor.DEntity)||
                   motor.TryGet<CubeBlockComponent>() is not {IsDestroyed:false,BuildProgress:>=1} block||
                   motor.TryGet<HingeComponent>() is not {Locked:false,IsConnected:true,ConnectedEntity:{} head} hinge||
                   !__instance.IsEntityAlive(head.DEntity)||
                   head.TryGet<CubeBlockComponent>() is not {IsDestroyed:false,BuildProgress:>=1} top||
                   top.Definition.Guid!=Drive.MatchingHead(block.Definition.Guid)||top.Grid==block.Grid||
                   top.Grid.GridClosing||block.Grid.GridClosing||!access.IsOwner(block.Grid.Entity,ids.LocalIdentity)||
                   !top.Grid.Data.TryGet<RigidBodyData>(out var rb))continue;
                var pivot=hinge.WorldSpacePivotTransform;
                var axis=WorldTransform.TransformDirection(new Vector3D(0,0,-1),pivot);
                double omega=Vector3D.Dot((Vector3D)rb.AngularVelocity,axis);
                var r=center-pivot.Position;
                var a=RotorDynamics.SpinPull(r.X,r.Y,r.Z,axis.X,axis.Y,axis.Z,omega);
                var spin=new Vector3D(a.X,a.Y,a.Z);
                double gravity=spin.Length();
                if(!double.IsFinite(gravity)||gravity<1e-7)continue;
                spinning++;
                var down=spin/gravity;
                var branch=branches.GetValue(motor,_=>new Branch());
                if(!branch.Contains(server,e,top.Grid,block.Grid,center,axis,down,omega,now))continue;
                var tangent=Vector3D.Cross(axis,down);
                var net=spin;
                if(e.Data.TryGet<GravityEffectData>(out var ambient))net+=(Vector3D)ambient.GravitySum;
                bool ground=movement.CurrentMovementState==CharacterMovementState.Ground&&
                    net.LengthSquared()>1e-10&&double.IsFinite(net.LengthSquared());
                var client=previous?.Movement==movement?previous.Client:null;
                if(client==null||client.Scene!=Sessions.Client?.Scene){
                    try{client=server.SessionComponents.Components.OfType<IInProcessReplicationPairingProvider>()
                        .FirstOrDefault()?.GetPairedObject(movement.Entity);}
                    catch(NoMatchingLocalPairingException){client=null;}
                }
                result=new(movement,e.DEntity,location.Position,ground?(Vector3)(-net/net.Length()):default,
                    client,(Vector3)spin,ground,motor);
                if(previous?.Bearing!=motor||previous.Ground!=ground||previous.Client!=client||now>=nextReport){
                    nextReport=now+10*TimeSpan.TicksPerSecond;
                    Log.Write($"Spin rider {movement.CurrentMovementState} | radius {gravity/(omega*omega):F2} m | {omega*30/Math.PI:F2} rpm | {gravity/9.80665:F3} g | HUD paired {client!=null}");
                }
                if(!ground||!hasMass||!e.Data.TryGet<CharacterPhysicsState>(out var state)||
                   !e.Data.TryGet<CharacterPhysicsData>(out var input)||!e.Data.TryGet<RigidBodyData>(out var body)||
                   !top.Grid.Data.TryGet<RigidBodyMassProperties>(out var gridMass))return;
                // In the inertial simulation the deck already supplies the
                // centripetal force. Only correct residual tangential drift.
                var deck=rb.GetLinearVelocityAtPoint(gridMass,top.Grid.Data.GetWorldTransform(),center);
                double slip=Vector3D.Dot((Vector3D)(deck-body.LinearVelocity),tangent);
                double change=RotorDynamics.RiderDelta(slip,UpdateTime.TIME_PER_FRAME.TotalSeconds,
                    input.InputFB!=0||input.InputLR!=0,state.State==CharacterState.Jumping);
                if(change!=0){
                    var impulse=(Vector3)(tangent*(change*mass.Mass));
                    ref var live=ref e.Data.TryGetWritePtr<RigidBodyData>();
                    if(!Unsafe.IsNullRef(ref live)&&float.IsFinite(impulse.LengthSquared()))live.ApplyLinearImpulse(in mass,in impulse);
                }
                return;
            }
            if(spinning>0&&(previous!=null||now>=nextReport)){
                nextReport=now+10*TimeSpan.TicksPerSecond;
                Log.Write($"Spin | {spinning} rotating rings | no matching deck or room");
            }
        }catch(Exception ex){result=null;Feature.HookFailed(typeof(Rider),nameof(Tick),ex);}
        finally{current=result;pilots.Clear();}
    }
}
