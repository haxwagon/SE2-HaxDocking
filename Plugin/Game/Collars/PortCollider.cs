using System.Collections.Concurrent;
using System.Reflection;
using Keen.Game2.Simulation.GameSystems.EntityDetection;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Model;
using Keen.VRage.Game.Components.Models;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Definitions;
using Keen.VRage.Core.Game.GameSystems.Queries;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Memory;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Colliders;
using Keen.VRage.Physics.Queries;
using SE2Core;
using Instance=Keen.VRage.Physics.Colliders.ICompoundCollider.CompoundInstance;
using CatalogBlock=Keen.VRage.Physics.Colliders.ISparseGridCollider.Block;

namespace HaxCollars.Game;

// Each scene has its own compound. Never give Havok a mutable shape shared
// between bodies. The stock frame remains child zero, as on a vanilla piston.
internal sealed class PortCollider
{
    static readonly ConcurrentDictionary<Entity,PortCollider> mounted=new();
    static FieldInfo? registry,gridCollider;
    static MethodBase? invalidate,rebuild;
    internal static void Define(Feature f)
    {
        registry=f.NeedField(typeof(GridPhysicsComponent),"_blockToIds");
        gridCollider=f.NeedField(typeof(GridPhysicsComponent),"_sparseCollider");
        invalidate=f.NeedMethod("Keen.VRage.Physics.Havok.Colliders.Large.LargeSimdTreeGridShape","MarkBoundsDirty",args:[]);
        rebuild=f.NeedMethod(typeof(GridPhysicsComponent),"BlockColliderChangedImplementation",
            args:[typeof(CubeBlockComponent),typeof(CubeGridComponent.BlockColliderChangedSource)]);
        f.Prefix(typeof(GridPhysicsComponent),"AddCatalogColliders",typeof(PortCollider),nameof(Catalog));
        f.Postfix(typeof(BlockPhysicsUtils),"TryGetBlockCurrentCollider",typeof(PortCollider),nameof(Current));
        f.Postfix(typeof(CubeBlockComponent),"OnBeforeRemovedFromScene",typeof(PortCollider),nameof(Removed));
    }
    internal static void DefinePicking(Feature f)=>
        f.Prefix(typeof(RaycastEntityDetectorComponent),"ProcessHits",typeof(PortCollider),nameof(Pick));
    readonly ModelDummy?[] targets=new ModelDummy?[2];
    ModelDummy? Target(int side){
        if(Math.Abs(side)>1)return block.Entity.TryGet<ModelComponent>()?.Definition.Dummies.FirstOrDefault(d=>GateUse.Sign(d.Name)==side);
        int i=side<0?0:1;
        if(targets[i]!=null)return targets[i];
        var template=block.Entity.TryGet<ModelComponent>()?.Definition.Dummies.FirstOrDefault(d=>GateUse.Sign(d.Name)==side);
        if(template==null)return null;
        var gate=template.DeepClone();
        gate.Transform=new RelativeTransformWithEulerHint(new Vector3(.125f,.125f,.125f+side*((spec.Moving?2.82f:1.5f)+(spec.Walk?.039f:0))),
            template.Transform.Transform.Orientation);
        gate.Scale=new Vector3(2*spec.Height,2*spec.Width,spec.Walk?.152f:.074f);
        return targets[i]=gate;
    }
    static void Pick(RaycastEntityDetectorComponent __instance,ref ReadOnlySpan<SweepQueryHit> hits,
        in RayD worldRay,ref DetectionResult result,in DetectionArgs args){
        try{
            if(!args.Occlusion||!args.DetectDummies||mounted.IsEmpty||__instance.Entity.Scene!=Sessions.Client?.Scene)return;
            var scene=__instance.Entity.Scene;
            double nearest=1;
            PortCollider? selected=null;
            int side=0;
            foreach(var (entity,port) in mounted){
                if(!port.Alive||entity.Scene!=scene||!scene.IsEntityAlive(entity.DEntity))continue;
                var grid=port.block.Grid;
                if(args.IgnoredEntity==entity.DEntity||args.IgnoredEntity==grid.Entity.DEntity)continue;
                if(args.LayerFilter is {} mask&&grid.Data.TryGet<EntityLayerData>(out var layer)&&
                   !EntityLayerFilter.GetSanitized(mask.Filter).Contains(layer))continue;
                var transform=port.block.Data.GetWorldTransform();
                var segment=new LineD(worldRay.Position,worldRay.Position+worldRay.Direction);
                var ray=WorldTransform.TransformInv(in segment,in transform);
                for(int sign=-PortSpec.LastKey;sign<=PortSpec.LastKey;sign++){
                    if(sign==0)continue;
                    bool key=Math.Abs(sign)>1;
                    double t=key?port.spec.KeyHit(ray.From,ray.To,sign):port.spec.Hit(ray.From,ray.To,sign,port.Fraction.At(sign));
                    if(t>=nearest)continue;
                    // Do not let a ray through the back of the housing select a key.
                    if((key||port.Fraction.At(sign)*sign>=2)&&!hits.IsEmpty && hits[0].Fraction<t-.002/Math.Max(.001,worldRay.Direction.Length()))continue;
                    // A closer ship, wall or piece of equipment always wins.
                    if(!hits.IsEmpty&&hits[0].Fraction<t&&
                        (hits[0].Body!=grid.Entity.DEntity||
                         (System.Runtime.CompilerServices.Unsafe.BitCast<SubColliderKey,ulong>(hits[0].SubCollider)&uint.MaxValue)==uint.MaxValue||
                         port.body.TryGetEntityFromSubCollider(hits[0].SubCollider)!=entity))continue;
                    selected=port;side=sign;nearest=t;
                }
            }
            if(selected==null||selected.Target(side) is not {} dummy)return;
            var block=selected.block;
            var point=worldRay.Position+nearest*worldRay.Direction;
            var normal=block.Data.GetWorldTransform().Orientation.GetForward();
            if(Vector3D.Dot(normal,worldRay.Direction)>0)normal=-normal;
            hits=hits[..0];
            if(args.DetectTopMostEntities){
                result.Hierarchies.Add((result.Entities.Count,1));
                result.Entities.Add(block.Grid.Entity);
                result.Positions.Add(point);result.Normals.Add(normal);
            }
            result.Entities.Add(block.Entity);result.Positions.Add(point);result.Normals.Add(normal);
            result.Dummies.Add(new DetectedDummy{Dummy=dummy,Entity=block.Entity,Priority=int.MaxValue});
        }catch(Exception ex){Feature.HookFailed(typeof(PortCollider),nameof(Pick),ex);}
    }
    static void Current(Entity block,ref IPhysicsCollider? __result)
    {
        try { CurrentCore(block, ref __result); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(PortCollider), nameof(Current), failure); }
    }

    static void CurrentCore(Entity block,ref IPhysicsCollider? __result)
    {
        if(mounted.TryGetValue(block,out var mount) && mount.Alive)__result=mount.compound;
    }
    // Replace only the collar entry at the actual point of insertion. The small
    // TryGetBlockCustomCollider helper can be inlined by the client.
    static void Catalog(GridPhysicsComponent __instance,ref ReadOnlySpan<CatalogBlock> blocks,
        Span<int> indices,Span<CubeBlockComponent> components)
    {
        try { CatalogCore(__instance, ref blocks, indices, components); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(PortCollider), nameof(Catalog), failure); }
    }

    static void CatalogCore(GridPhysicsComponent __instance,ref ReadOnlySpan<CatalogBlock> blocks,
        Span<int> indices,Span<CubeBlockComponent> components)
    {
        // Placement, loading and grid splits all pass through this path.
        // Register here too, then defer any physics work to the scene tick.
        CatalogBlock[]? changed=null;
        for(int i=0;i<blocks.Length;i++){
            var candidate=components[indices[i]];
            if(PortSpec.Find(candidate.Definition.Guid)!=null)PortHooks.Added(candidate);
            if(!mounted.TryGetValue(candidate.Entity,out var mount) || mount.disposed || mount.body!=__instance)continue;
            changed??=blocks.ToArray();
            var entry=blocks[i];
            changed[i]=new(entry.BlockIndex,entry.Position,entry.Orientation,mount.compound);
            mount.bound=true;
        }
        if(changed!=null)blocks=changed;
    }
    static void Removed(CubeBlockComponent __instance)
    {
        try { RemovedCore(__instance); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(PortCollider), nameof(Removed), failure); }
    }

    static void RemovedCore(CubeBlockComponent __instance)
    {
        if(mounted.TryRemove(__instance.Entity,out var old))old.Release();
    }

    readonly CubeBlockComponent block;
    readonly GridPhysicsComponent body;
    readonly IPhysics world;
    readonly PortSpec spec;
    readonly ICompoundCollider compound;
    readonly List<IPhysicsCollider> owned=new();
    readonly IPhysicsCollider[] pieces;
    readonly IPhysicsCollider occupancy;
    readonly uint[] ids;
    readonly Instance[] updates;
    bool bound,disposed,direct;
    internal bool Alive=>bound&&!disposed;
    internal TransferPose Fraction {get; private set;}=TransferPose.Shut;
    bool Registered()=>registry!.GetValue(body) is Dictionary<Entity,uint> entries && entries.ContainsKey(block.Entity);
    internal static PortCollider? Mount(Session session,CubeBlockComponent block,PortSpec spec){
        if(mounted.TryGetValue(block.Entity,out var existing))return existing;
        if(block.Grid.Entity.TryGet<GridPhysicsComponent>() is not {} body||
            registry!.GetValue(body) is not Dictionary<Entity,uint> entries||!entries.ContainsKey(block.Entity))return null;
        return new PortCollider(session,block,spec,body);
    }
    PortCollider(Session session,CubeBlockComponent block,PortSpec spec,GridPhysicsComponent body){
        this.spec=spec;this.block=block;this.body=body;
        world=session.SessionComponents.Components.OfType<IPhysics>().Single();
        var original=BlockPhysicsUtils.TryGetBlockCurrentCollider(block.Entity)??throw new InvalidOperationException("Collar housing missing");
        compound=(ICompoundCollider)world.Colliders.AllocateCollider<DynamicCompoundColliderArgs>(
            new DynamicCompoundColliderArgs(1+spec.Count,animated:true));
        try{
            compound.AddSubCollider(new Instance(original));
            var cache=new Dictionary<Vector3,IPhysicsCollider>();
            pieces=spec.Parts.Select(p=>cache.TryGetValue(p.Size,out var v)?v:cache[p.Size]=Hull(PortSpec.Hull(p.Size))).ToArray();
            occupancy=Hull(PortSpec.Hull(new Vector3(2*spec.Height-.04f,2*spec.Width-.08f,1.62f)));
            ids=new uint[spec.Count];updates=new Instance[spec.Count];
            for(int i=0;i<ids.Length;i++)ids[i]=compound.AddSubCollider(At(i,TransferPose.Shut));
            if(original.TryGetMassProperties(out var mass))compound.SetMassProperties(in mass);
            if(!mounted.TryAdd(block.Entity,this))throw new InvalidOperationException("Transfer already mounted");
            block.Grid.BlockColliderChanged(block,CubeGridComponent.BlockColliderChangedSource.Door);
            if(!bound&&Registered()){
                direct=true;
                rebuild!.Invoke(body,[block,CubeGridComponent.BlockColliderChangedSource.Door]);
            }
            if(bound)Log.Write($"Collision installed {block.Definition.Guid} · {ids.Length} parts");
            if(!bound)throw new InvalidOperationException("Grid did not accept transfer collision");
        }catch{
            if(bound)Detach();else {mounted.TryRemove(block.Entity,out _);Release();}
            throw;
        }
    }
    IPhysicsCollider Hull(IEnumerable<Vector3> vertices)
    {
        using Buffer<Vector4> buffer=default;
        foreach(var v in vertices)buffer.Add(new Vector4(v,0));
        var args=new ConvexColliderArgs(buffer);
        args.Parameters.ConvexRadius=.002f;
        args.Parameters.BuildMassProperties=false;
        var collider=world.Colliders.AllocateCollider<ConvexColliderArgs>(args);
        owned.Add(collider);
        return collider;
    }

    Instance At(int i,TransferPose fraction)=>new(pieces[i],spec.Offset(i,fraction),Quaternion.Identity);
    bool Clear(IPhysicsCollider shape,Vector3 offset,Entity? opposite){
        var parent=block.Data.GetWorldTransform();
        var transform=new WorldTransform(WorldTransform.Transform((Vector3D)offset,parent),parent.Orientation);
        using var hits=Keen.VRage.Library.Memory.Buffer.Inline4<NearestQueryHit>("Collar transfer");
        using var query=new ColliderQueryArgs{Collider=shape,Transform=transform,MaxDistance=0};
        world.QueryCollider(hits,in query,CollisionPreset.Default);
        foreach(var hit in hits){
            if(hit.SeparatingDistance>0||hit.Body==block.Entity.DEntity||hit.Body==block.Grid.Entity.DEntity||
               (opposite!=null&&hit.Body==opposite.DEntity))continue;
            return false;
        }
        return true;
    }
    internal bool CanMove(TransferPose next,Entity? opposite){
        if(!Alive||!Registered())return false;
        if(next==Fraction)return true;
        // Avoid trapping an engineer between the two closing leaves.
        if(!spec.Moving||opposite==null)
            for(int side=-1;side<=1;side+=2)
                if(Math.Abs(next.At(side))<Math.Abs(Fraction.At(side))&&
                   !Clear(occupancy,new Vector3(.125f,.125f,.125f+side*2.15f),opposite))return false;
        for(int i=0;i<ids.Length;i++){
            var a=spec.Offset(i,Fraction);
            var b=spec.Offset(i,next);
            if(a==b)continue;
            int n=Math.Max(1,(int)MathF.Ceiling((b-a).Length()/.02f));
            for(int j=1;j<=n;j++)if(!Clear(pieces[i],a+(b-a)*(j/(float)n),opposite))return false;
        }
        return true;
    }
    internal bool Move(TransferPose next){
        if(!Alive||!Registered())return false;
        if(Fraction==next)return true;
        for(int i=0;i<ids.Length;i++)updates[i]=At(i,next);
        compound.UpdateSubColliderList(ids.AsSpan(),updates.AsSpan());
        var sparse=gridCollider!.GetValue(body);
        if(invalidate!.DeclaringType!.IsInstanceOfType(sparse))invalidate.Invoke(sparse,null);
        Fraction=next;
        return true;
    }
    void RefreshGrid()
    {
        if(direct)rebuild!.Invoke(body,[block,CubeGridComponent.BlockColliderChangedSource.Door]);
        else block.Grid.BlockColliderChanged(block,CubeGridComponent.BlockColliderChangedSource.Door);
    }
    internal void Detach()
    {
        if(disposed || !mounted.TryRemove(block.Entity,out _))return;
        if(Registered()){
            RefreshGrid();
        }
        Release();
    }
    void Release()
    {
        if(disposed)return;
        disposed=true;
        compound.Dispose();
        for(int i=owned.Count-1;i>=0;i--)owned[i].Dispose();
    }
}
