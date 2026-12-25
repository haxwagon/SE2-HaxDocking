using System.Runtime.CompilerServices;
using Hax.Docking;
using Keen.VRage.Core;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Components;
using Keen.VRage.Physics.Constraints;
using Keen.VRage.Physics.Constraints.Arguments;
using Keen.VRage.Physics.Constraints.Data;
using Keen.VRage.Physics.Data;
using SE2Core;

namespace HaxMechanical.Game;

// The derived scope grants access to SE2's protected weak references. No extra
// component is registered. Native connector groups and terrain cleanup stay intact.
internal abstract class DockJoint : SharedMotionPhysicsConstraintComponent
{
    static readonly ConditionalWeakTable<Entity,Slide> joints=new();
    internal static void Define(Feature f){
        f.Prefix(typeof(ConnectorComponent),"CreateConstraint",typeof(DockJoint),nameof(Connect),args:[]);
        f.Postfix(typeof(ConnectorComponent),"DestroyConstraint",typeof(DockJoint),nameof(Disconnect),args:[]);
        f.Prefix(typeof(SharedMotionPhysicsConstraintComponent),"Initialize",typeof(DockJoint),nameof(Terrain));
    }
    static bool Telescoping(Entity e)=>e.TryGet<CubeBlockComponent>() is {} b && DockVisual.HasTravel(DockVisual.Identify(b));
    static bool Connect(ConnectorComponent __instance,IPhysics ____physics,ref IPhysicsConstraint __result){
        try{
            if((Sessions.Client!=null && Sessions.Server==null) || __instance.ConnectedEntity is not {} other ||
                (!Telescoping(__instance.Entity) && !Telescoping(other)))return true;
            // During restore, constraints can be created before the first
            // Sessions.Refresh. The local component owns its own physics world.
            var primary=Telescoping(__instance.Entity)?__instance:other.Get<ConnectorComponent>();
            var peer=primary.GetConnectedComponent();
            var slide=new Slide(____physics,primary.Entity,peer.Entity,primary.RootEntity,peer.RootEntity);
            __result=slide.Joint;
            return false;
        }catch(Exception ex){Feature.HookFailed(typeof(DockJoint),nameof(Connect),ex);return true;}
    }
    static void Disconnect(ConnectorComponent __instance){
        try{if(joints.TryGetValue(__instance.Entity,out var slide))slide.Release(false);}
        catch(Exception ex){Feature.HookFailed(typeof(DockJoint),nameof(Disconnect),ex);}
    }
    static bool Terrain(SharedMotionPhysicsConstraintComponent __instance,ref WeakConstraintReferenceBase? reference,
        Entity selfBody,Entity targetBody){
        try{
            if(!Telescoping(__instance.Entity))return true;
            var link=reference as Anchor??new Anchor(__instance);
            link.SelfBody=selfBody;
            link.TargetBody=targetBody;
            reference=link;
            return false;
        }catch(Exception ex){Feature.HookFailed(typeof(DockJoint),nameof(Terrain),ex);return true;}
    }
    sealed class Anchor(PhysicsConstraintBaseComponent owner):WeakConstraintReferenceBase(owner)
    {
        Slide? active;
        public override void CreateConstraint(){
            try{active=new Slide(Physics,Component.Entity,null,SelfBody!,TargetBody!);}
            catch(Exception ex){Log.Write("Terrain slide unavailable: "+ex.Message);}
        }
        public override void TryDestroyConstraint(){
            var joint=active;
            active=null;
            joint?.Release(true);
        }
    }
    internal static bool Find(Entity entity,out Slide? slide)=>joints.TryGetValue(entity,out slide);

    internal sealed class Slide
    {
        readonly IPhysics world;
        readonly Entity primary,baseBody,targetBody;
        readonly Entity? peer;
        readonly IConstraintMotor motor;
        internal readonly IPhysicsConstraint Joint;
        readonly IPrismaticConstraint axis;
        readonly Vector3D targetPoint,basePoint,localDirection;
        double target;
        internal Slide(IPhysics physics,Entity block,Entity? other,Entity housing,Entity mate){
            world=physics;primary=block;peer=other;baseBody=housing;targetBody=mate;
            if(housing==mate || !world.HasBody(housing.DEntity) || !world.HasBody(mate.DEntity))
                throw new InvalidOperationException("Missing or identical dock bodies");
            // Both frames describe the SAME world axis at lock, including the
            // actual roll and separation. Only subsequent length deltas matter.
            var origin=block.Get<ConnectorComponent>().WorldSpacePivotTransform.Position;
            var direction=block.Data.GetWorldTransform().Orientation.GetForward();
            var frames=ConstraintHelper.CreateHinge(mate.Data,housing.Data,origin,direction);
            targetPoint=(Vector3D)frames.PivotA.Translation;
            basePoint=(Vector3D)frames.PivotB.Translation;
            localDirection=(Vector3D)frames.PivotB.Forward;
            var args=ConstraintHelper.CreatePiston(frames.PivotA,frames.PivotB,(-.003f,.003f));
            float force=DockVisual.Identify(block.Get<CubeBlockComponent>())==DockVisual.Small?500000f:5000000f;
            motor=physics.AllocateMotor<PositionConstraintMotorArgs>(new PositionConstraintMotorArgs{MinForce=-force,MaxForce=force});
            try{
                args.Motor=motor;
                Joint=physics.AllocateConstraint(mate.Data,housing.Data,args);
                axis=Joint.Get<IPrismaticConstraint>();
                axis.MotorTargetPosition=0;
                axis.MotorEnabled=true;
                joints.Add(primary,this);
                if(peer!=null)joints.Add(peer,this);
            }catch{
                if(joints.TryGetValue(primary,out var value)&&value==this)joints.Remove(primary);
                if(Joint!=null)world.DestroyConstraint(Joint);
                motor.Dispose();
                throw;
            }
        }
        internal void Release(bool owned){
            joints.Remove(primary);
            if(peer!=null)joints.Remove(peer);
            if(owned)world.DestroyConstraint(Joint);
            motor.Dispose();
        }
        internal bool Ready(out string reason){
            static bool Dynamic(Entity body)=>body.TryGet<GridPhysicsComponent>() is {} grid &&
                ((IPhysicsMotionProvider)grid).Motion==BodyArgs.Motion.Dynamic;
            reason="Neither grid can move";
            if(!Dynamic(baseBody) && !Dynamic(targetBody))return false;
            var pose=baseBody.Data.GetWorldTransform();
            var separation=WorldTransform.Transform(targetPoint,targetBody.Data.GetWorldTransform())-WorldTransform.Transform(basePoint,pose);
            double actual=Vector3D.Dot(separation,WorldTransform.TransformDirection(localDirection,pose));
            reason="Travel stopped under load";
            return DockMotion.Following(target,actual);
        }
        internal void Move(double delta){
            // Both extending ends increase separation. Limit the guide's free
            // play, leaving the motor to do the pulling rather than the stops.
            target+=delta;
            float next=(float)target;
            if(delta>0)axis.MaxLinearLimit=next+.04f;
            else axis.MinLinearLimit=next-.04f;
            axis.MotorTargetPosition=next;
            if(delta>0)axis.MinLinearLimit=next-.04f;
            else axis.MaxLinearLimit=next+.04f;
        }
    }
}
