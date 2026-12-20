using System.Collections.Concurrent;
using System.Reflection;
using Hax.Docking;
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

namespace HaxDocking.Game;

// Each scene has its own compound. Never give Havok a mutable shape shared
// between bodies. The stock frame remains child zero, as on a vanilla piston.
internal sealed class DockCollider
{
    static readonly ConcurrentDictionary<Entity,DockCollider> mounted=new();
    static FieldInfo? registry,gridCollider;
    static MethodBase? invalidate,rebuild;
    static PropertyInfo? pivot;
    internal static void Define(Feature f)
    {
        registry=f.NeedField(typeof(GridPhysicsComponent),"_blockToIds");
        gridCollider=f.NeedField(typeof(GridPhysicsComponent),"_sparseCollider");
        invalidate=f.NeedMethod("Keen.VRage.Physics.Havok.Colliders.Large.LargeSimdTreeGridShape","MarkBoundsDirty",args:[]);
        pivot=f.NeedProperty(typeof(MechanicalBlockComponent),"Pivot");
        rebuild=f.NeedMethod(typeof(GridPhysicsComponent),"BlockColliderChangedImplementation",
            args:[typeof(CubeBlockComponent),typeof(CubeGridComponent.BlockColliderChangedSource)]);
        f.Prefix(typeof(GridPhysicsComponent),"AddCatalogColliders",typeof(DockCollider),nameof(Catalog));
        f.Postfix(typeof(BlockPhysicsUtils),"TryGetBlockCurrentCollider",typeof(DockCollider),nameof(Current));
        f.Postfix(typeof(CubeBlockComponent),"OnBeforeRemovedFromScene",typeof(DockCollider),nameof(Removed));
    }
    internal static void DefineOcclusion(Feature f)=>
        f.Prefix(typeof(RaycastEntityDetectorComponent),"ProcessHits",typeof(DockCollider),nameof(ClipHits));

    // Large grids can return a valid section with no leaf. The low 32 bits
    // then contain all ones, even though SubColliderKey.IsValid is true.
    static bool HasLeaf(SubColliderKey key) =>
        DockClearance.HasLeaf(System.Runtime.CompilerServices.Unsafe.BitCast<SubColliderKey,ulong>(key));

    // SE2 may reject a hit on a moving part after testing the baked open mesh.
    // Clip the local detector's sorted span before it chooses or reuses an action.
    // Never modify the underlying hit buffer or shared detection settings.
    static void ClipHits(RaycastEntityDetectorComponent __instance,ref ReadOnlySpan<SweepQueryHit> hits,
        in RayD worldRay,ref DetectionResult result,in DetectionArgs args)
    {
        try { ClipHitsCore(__instance, ref hits, in worldRay, ref result, in args); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(DockCollider), nameof(ClipHits), failure); }
    }

    static void ClipHitsCore(RaycastEntityDetectorComponent __instance,ref ReadOnlySpan<SweepQueryHit> hits,
        in RayD worldRay,ref DetectionResult result,in DetectionArgs args)
    {
        if(!args.Occlusion || !(args.DetectChildEntities || args.DetectDummies) || mounted.IsEmpty)return;
        var scene=__instance.Entity.Scene;
        bool picking=args.DetectDummies && scene==Sessions.Client?.Scene;
        double firstHit=hits.IsEmpty?double.PositiveInfinity:hits[0].Fraction;
        DockCollider? target=null;
        double nearest=double.PositiveInfinity;
        bool front=false;
        foreach(var entry in mounted){
            var dock=entry.Value;
            if(!dock.Alive || entry.Key.Scene!=scene || !scene.IsEntityAlive(entry.Key.DEntity))continue;
            var grid=dock.block.Grid;
            if(args.IgnoredEntity==entry.Key.DEntity || args.IgnoredEntity==grid.Entity.DEntity)continue;
            if(args.LayerFilter is {} mask && grid.Data.TryGet<EntityLayerData>(out var layer) &&
                !EntityLayerFilter.GetSanitized(mask.Filter).Contains(layer))continue;
            var state=dock.pose;
            if(state.Closed<=0 && state.Extension<=0)continue;
            var parent=dock.block.Data.GetWorldTransform();
            var segment=new LineD(worldRay.Position,worldRay.Position+worldRay.Direction);
            var local=WorldTransform.TransformInv(in segment,in parent);
            var a=local.From;var b=local.To;
            bool wide=dock.face.Z<-.5;
            // Mid-plane from the baked closed blades, independent of sleeve travel.
            double plane=wide?0:.038;
            if(state.Closed>=.999 && DockClearance.CrossesShutter(a.X-.125,a.Y-.125,a.Z,
                b.X-.125,b.Y-.125,b.Z,plane,wide)){
                double stop=(plane-a.Z)/(b.Z-a.Z);
                // The open placement mesh misses rays through the centre seam.
                // A nearer physical hit still has priority, including a sleeve wall.
                if(picking && stop<=firstHit && stop<nearest){
                    target=dock;nearest=stop;front=a.Z<plane;
                }
                int i=0;
                while(i<hits.Length && hits[i].Fraction<=stop)i++;
                hits=hits[..i];
            }
            // Partially closed blades and extended walls occlude only where the
            // ray actually touches a moving child. Child zero is the stock frame.
            for(int i=0;i<hits.Length;i++){
                ref readonly var hit=ref hits[i];
                if(hit.Body!=dock.block.Grid.Entity.DEntity || !HasLeaf(hit.SubCollider) ||
                    dock.body.TryGetEntityFromSubCollider(hit.SubCollider)!=entry.Key ||
                    dock.body.TryGetBlockSubColliderKey(hit.SubCollider) is not {} child ||
                    !HasLeaf(child))continue;
                var id=dock.compound.GetLocalColliderIndex(child);
                if(id==0)continue;
                if(picking && i==0 && hit.Fraction<nearest && state.Closed>0 &&
                    Array.IndexOf(dock.ids,id)>=dock.sleeves.Length){
                    target=dock;nearest=hit.Fraction;front=a.Z<plane;
                }
                // Avoid allowing the stock open-mesh fallback to pick through a blade.
                hits=hits[..(args.DetectDummies?i:i+1)];
                break;
            }
        }
        if(target==null || !hits.IsEmpty || target.ShutterTarget(front) is not {} dummy)return;
        var entity=target.block.Entity;
        var transform=target.block.Data.GetWorldTransform();
        var normal=transform.Orientation.GetForward()*(front?1f:-1f);
        var point=worldRay.Position+worldRay.Direction*nearest;
        if(args.DetectTopMostEntities){
            result.Hierarchies.Add((result.Entities.Count,1));
            result.Entities.Add(target.block.Grid.Entity);
            result.Positions.Add(point);
            result.Normals.Add(normal);
        }
        result.Entities.Add(entity);
        result.Positions.Add(point);
        result.Normals.Add(normal);
        result.Dummies.Add(new DetectedDummy{Dummy=dummy,Entity=entity,Priority=int.MaxValue});
    }

    ModelDummy? frontTarget,backTarget;
    ModelDummy? ShutterTarget(bool front)
    {
        // Keep a stable identity for the interactor's cached action. Never move
        // the shared front/back rim dummies used for closing an open dock.
        ref var cached=ref (front?ref frontTarget:ref backTarget);
        if(cached!=null)return cached;
        var name=front?"HaxHatchFront":"HaxHatchBack";
        var source=block.Entity.TryGet<ModelComponent>()?.Definition.Dummies.FirstOrDefault(d=>d.Name==name);
        if(source==null)return null;
        bool wide=face.Z<-.5;
        var copy=source.DeepClone();
        copy.Transform=new RelativeTransformWithEulerHint(new Vector3(.125f,.125f,wide?0:.038f),
            source.Transform.Transform.Orientation);
        copy.Scale=new Vector3(wide?2.3f:.96f,wide?2.3f:.96f,.25f);
        return cached=copy;
    }
    static void Current(Entity block,ref IPhysicsCollider? __result)
    {
        try { CurrentCore(block, ref __result); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(DockCollider), nameof(Current), failure); }
    }

    static void CurrentCore(Entity block,ref IPhysicsCollider? __result)
    {
        if(mounted.TryGetValue(block,out var mount) && mount.Alive)__result=mount.compound;
    }
    // Replace only the dock entry at the actual point of insertion. The small
    // TryGetBlockCustomCollider helper can be inlined by the client.
    static void Catalog(GridPhysicsComponent __instance,ref ReadOnlySpan<CatalogBlock> blocks,
        Span<int> indices,Span<CubeBlockComponent> components)
    {
        try { CatalogCore(__instance, ref blocks, indices, components); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(DockCollider), nameof(Catalog), failure); }
    }

    static void CatalogCore(GridPhysicsComponent __instance,ref ReadOnlySpan<CatalogBlock> blocks,
        Span<int> indices,Span<CubeBlockComponent> components)
    {
        if(mounted.IsEmpty)return;
        CatalogBlock[]? changed=null;
        for(int i=0;i<blocks.Length;i++){
            var candidate=components[indices[i]];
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
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(DockCollider), nameof(Removed), failure); }
    }

    static void RemovedCore(CubeBlockComponent __instance)
    {
        if(mounted.TryRemove(__instance.Entity,out var old))old.Release();
    }

    readonly CubeBlockComponent block;
    readonly GridPhysicsComponent body;
    readonly IPhysics world;
    readonly ConnectorComponent connector;
    sealed record OriginalPivot(Matrix Home);
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ConnectorComponent,OriginalPivot> homes=new();
    internal static void PreparePivot(ConnectorComponent connector,double extension)
    {
        var original=homes.GetValue(connector,c=>new OriginalPivot(c.Pivot));
        var moved=original.Home;
        moved.Translation+=Vector3.Forward*(float)extension;
        pivot!.SetValue(connector,moved);
    }
    readonly Matrix home;
    readonly Vector3 face;
    readonly ICompoundCollider compound;
    readonly List<IPhysicsCollider> owned=new();
    readonly List<Child> children=new();
    readonly record struct Child(IPhysicsCollider Shape,Vector3 Origin,Quaternion Rotation,
        float Travel,InspectionModel.Part? Blade);
    readonly Sleeve[] sleeves;
    readonly List<uint> indices=new();
    uint[] ids=[];
    Instance[] updates=[];
    DockPose pose;
    double lastProbe;
    bool pendingProbe;
    int repairs;
    internal bool Checking=>repairs!=0;
    internal sealed class PendingMountException():InvalidOperationException("Waiting for grid collision registration");
    bool bound,disposed;
    internal string Blocker { get; private set; }="Dock collision unavailable";
    bool direct;
    internal bool Alive=>bound && !disposed;
    internal bool Captured=>connector.IsConnected || connector.ConnectedEntity!=null ||
        block.Entity.TryGet<MechanicalBlockCounterpartAlignmentComponent>() is {} alignment &&
        ((int)alignment.CurrentStatus & 6)!=0;

    bool Registered()=>registry!.GetValue(body) is Dictionary<Entity,uint> entries && entries.ContainsKey(block.Entity);
    internal static DockCollider Mount(Session session,CubeBlockComponent block,int index,InspectionModel iris)
    {
        if(mounted.TryGetValue(block.Entity,out var existing))return existing;
        return new DockCollider(session,block,index,iris);
    }
    DockCollider(Session session,CubeBlockComponent dock,int index,InspectionModel model)
    {
        block=dock;
        body=block.Grid.Entity.Get<GridPhysicsComponent>();
        world=session.SessionComponents.Components.OfType<IPhysics>().Single();
        connector=block.Entity.Get<ConnectorComponent>();
        home=homes.TryGetValue(connector,out var originalPivot)?originalPivot.Home:connector.Pivot;
        face=new(.125f,.125f,index<2?-.375f:-.625f);
        sleeves=(index&1)==0?[]:Sleeve.Build(index>=2);
        if(!Registered())throw new PendingMountException();
        var original=BlockPhysicsUtils.TryGetBlockCurrentCollider(block.Entity)
            ?? throw new InvalidOperationException("Missing dock frame collider");
        compound=(ICompoundCollider)world.Colliders.AllocateCollider<DynamicCompoundColliderArgs>(
            new DynamicCompoundColliderArgs(1+sleeves.Length+model.Parts.Count(DockVisual.IsBlade),animated:true));
        try{
            compound.AddSubCollider(new Instance(original));
            foreach(var sleeve in sleeves)AddSleeve(sleeve);
            foreach(var blade in model.Parts.Where(DockVisual.IsBlade)){
                var vertices=blade.Faces.SelectMany(f=>new[]{f.A,f.B,f.C}).Distinct().Select(DockVisual.Convert).ToArray();
                var shape=Hull(vertices);
                Add(new(shape,face,Quaternion.Identity,0,blade));
            }
            if(children.Count==0)throw new InvalidOperationException("No hatch geometry");
            if(original.TryGetMassProperties(out var mass))compound.SetMassProperties(in mass);
            ids=indices.ToArray();
            updates=new Instance[ids.Length];
            if(!mounted.TryAdd(block.Entity,this))throw new InvalidOperationException("Dock is already attached");
            block.Grid.BlockColliderChanged(block,CubeGridComponent.BlockColliderChangedSource.Door);
            if(!bound && Registered()){
                direct=true;
                rebuild!.Invoke(body,[block,CubeGridComponent.BlockColliderChangedSource.Door]);
            }
            if(!bound)throw new PendingMountException();
            Log.Write($"Dock physics mounted · {children.Count} moving shapes");
        }catch{
            if(bound)Detach();
            else {mounted.TryRemove(block.Entity,out _);Release();}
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
    void Add(Child part)
    {
        children.Add(part);
        indices.Add(compound.AddSubCollider(new Instance(part.Shape,part.Origin,part.Rotation)));
    }
    void AddSleeve(Sleeve sleeve)
    {
        // Open annular prism. The inner edge is tangent to the clear bore.
        const int sides=16;
        var points=new List<Vector3>();
        foreach(double radius in new[]{sleeve.Bore,sleeve.Outside})
        foreach(double sign in new[]{-1d,1d})
        foreach(double z in new[]{sleeve.Lip,sleeve.Lip+sleeve.Depth})
            points.Add(new((float)radius,(float)(sign*radius*Math.Tan(Math.PI/sides)),(float)z));
        var shape=Hull(points);
        // All sixteen sectors have one rigid motion. Expose a single piston
        // child to the grid, never sixteen independently moving segments.
        using Buffer<Instance> ring=default;
        for(int i=0;i<sides;i++)
            ring.Add(new Instance(shape,Vector3.Zero,Quaternion.CreateFromAxisAngle(Vector3.UnitZ,(i+.5f)*MathF.Tau/sides)));
        var stage=world.Colliders.AllocateCollider<StaticCompoundColliderArgs>(new StaticCompoundColliderArgs(ring));
        owned.Add(stage);
        Add(new(stage,face,Quaternion.Identity,(float)sleeve.Ratio,null));
    }

    static Instance Place(Child child,DockPose value)
    {
        var offset=child.Origin;
        var rotation=child.Rotation;
        if(child.Blade is {} blade)DockVisual.BladePose(blade,value.Closed,ref offset,ref rotation);
        else offset.Z-=(float)value.Extension*child.Travel;
        return new(child.Shape,offset,rotation);
    }
    // Nearest queries can return a grid section with no leaf key. They cannot
    // distinguish our own door leaves from armor on the same grid. Resolve the
    // leading wall against actual cells instead. The iris stays inside the block.
    bool GridClear(double next,WorldTransform parent)
    {
        var grid=block.Grid;
        var gridPose=grid.Data.GetWorldTransform();
        int half=face.Z<-.5?5:3;
        foreach(var sleeve in sleeves){
            double start=next>pose.Extension?sleeve.Front(pose.Extension):sleeve.Back(next);
            double end=next>pose.Extension?sleeve.Front(next):sleeve.Back(pose.Extension);
            for(int z=Math.Max(0,(int)Math.Floor(start*4));z<end*4;z++)
            for(int x=-half;x<half;x++)
            for(int y=-half;y<half;y++){
                if(!DockClearance.SweepsCell(sleeve,pose.Extension,next,x,y,z))continue;
                var centre=(Vector3D)face+new Vector3D(x+.5,y+.5,-z-.5)*.25;
                var local=WorldTransform.TransformInv(WorldTransform.Transform(centre,parent),gridPose);
                var cell=CubeGridCoords.LocalToGrid((Vector3)local);
                if(grid.GetBlock(cell) is not {} obstacle || obstacle==block.Entity)continue;
                Blocker="Sleeve blocked by this grid";
                Log.Write($"{Blocker} · cell {cell} · block {obstacle.DEntity} · stroke {pose.Extension:F3}");
                return false;
            }
        }
        return true;
    }

    bool Clear(Child child,Instance at,WorldTransform parent)
    {
        WorldTransform Placement(Instance transform)=>new(
            WorldTransform.Transform((Vector3D)transform.Translation,parent),parent.Orientation*transform.Orientation);
        using var hits=Keen.VRage.Library.Memory.Buffer.Inline4<NearestQueryHit>("HaxDock");
        ColliderQueryArgs Probe(Instance transform)
        {
            var args=new ColliderQueryArgs{Collider=child.Shape,Transform=Placement(transform),MaxDistance=0};
            args.IgnoredEntities.Add(block.Grid.Entity.DEntity);
            return args;
        }
        using var query=Probe(at);
        world.QueryCollider(hits,in query,CollisionPreset.Default);
        using var baseline=Keen.VRage.Library.Memory.Buffer.Inline4<NearestQueryHit>("HaxDock previous");
        bool sampled=false;
        foreach(var hit in hits)
        {
            if(hit.SeparatingDistance>0)continue;
            if(hit.Body==block.Grid.Entity.DEntity || hit.Body==block.Entity.DEntity)continue;
            if(!sampled){
                using var old=Probe(Place(child,pose));
                world.QueryCollider(baseline,in old,CollisionPreset.Default);
                sampled=true;
            }
            double? depth=null;
            foreach(var prior in baseline)
                if(prior.Body==hit.Body && prior.SubCollider==hit.SubCollider)
                    depth=Math.Min(depth??0,prior.SeparatingDistance);
            if(!DockClearance.Blocks(hit.SeparatingDistance,depth))continue;
            Blocker=(child.Blade==null?"Sleeve":"Hatch")+" blocked by an outside object";
            Log.Write($"{Blocker} · body {hit.Body} · subshape {hit.SubCollider} · position {hit.Position} · depth {depth} → {hit.SeparatingDistance} · stroke {pose.Extension:F3}");
            return false;
        }
        return true;
    }

    internal bool Move(DockPose next,bool test)
    {
        if(!Alive || !Registered()){Blocker="Waiting for grid collision";return false;}
        if(pose==next)return true;
        bool arm=pose.Extension!=next.Extension, hatch=pose.Closed!=next.Closed;
        if(test && arm && Captured){Blocker="Arm held during alignment or lock";return false;}
        var parent=block.Data.GetWorldTransform();
        if(test && arm && !GridClear(next.Extension,parent))return false;
        int samples=DockClearance.Samples(pose,next);
        int first=arm?0:sleeves.Length;
        int end=hatch?children.Count:sleeves.Length;
        for(int i=first;i<end;i++){
            var child=children[i];
            var at=updates[i]=Place(child,next);
            if(!test)continue;
            for(int j=1;j<samples;j++){
                var sample=new DockPose(pose.Extension+(next.Extension-pose.Extension)*j/samples,
                    pose.Closed+(next.Closed-pose.Closed)*j/samples);
                if(!Clear(child,Place(child,sample),parent))return false;
            }
            if(!Clear(child,at,parent))return false;
        }
        compound.UpdateSubColliderList(ids.AsSpan(first,end-first),updates.AsSpan(first,end-first));
        if(arm){
            // Native child changes update the section tree on the next physics
            // step. The enclosing grid also caches its own aggregate bounds.
            var sparse=gridCollider!.GetValue(body);
            if(invalidate!.DeclaringType!.IsInstanceOfType(sparse))invalidate.Invoke(sparse,null);
            pendingProbe=true;
            var moved=home;
            moved.Translation=home.Translation+Vector3.Forward*(float)next.Extension;
            pivot!.SetValue(connector,moved);
        }
        pose=next;
        return true;
    }
    // Check the actual world's outer sleeve after Havok has consumed the change.
    // A grid can have a valid block ID while still using the retracted catalog shape.
    internal void CheckSleeve(bool moving,string scene)
    {
        if(!pendingProbe || !Alive || pose.Extension<.08)return;
        if(!Registered()){repairs=0;pendingProbe=false;throw new PendingMountException();}
        if(!Checking && moving && Math.Abs(lastProbe-pose.Extension)<.25)return;
        lastProbe=pose.Extension;
        var parent=block.Data.GetWorldTransform();
        var tip=(Vector3D)face+Vector3D.Forward*(pose.Extension-.04);
        // Aim through the middle of a wall sector, away from the convex bevels.
        var radial=new Vector3D(Math.Cos(Math.PI/16),Math.Sin(Math.PI/16),0);
        var from=WorldTransform.Transform(tip+radial*1.45,parent);
        var to=WorldTransform.Transform(tip,parent);
        using var hits=Keen.VRage.Library.Memory.Buffer.Inline4<SweepQueryHit>("Hax dock sleeve");
        using var ray=RayCastArgs.CreateFromTo(from,to);
        world.CastRay(hits,in ray,CollisionPreset.Default);
        foreach(var hit in hits){
            if(hit.Body!=block.Grid.Entity.DEntity || !HasLeaf(hit.SubCollider) ||
                body.TryGetEntityFromSubCollider(hit.SubCollider)!=block.Entity)continue;
            if(!moving || repairs>0)Log.Write($"{scene} sleeve contact verified at {pose.Extension:F2} m");
            pendingProbe=false;repairs=0;
            return;
        }
        if(repairs++==0){
            Log.Write($"{scene} awaiting sleeve collision at {pose.Extension:F2} m");
            return;
        }
        pendingProbe=false;repairs=0;
        throw new InvalidOperationException($"{scene} sleeve absent from physics query at {pose.Extension:F2} m");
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
            pivot!.SetValue(connector,home);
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
