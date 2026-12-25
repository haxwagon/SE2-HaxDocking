using System.Collections.Concurrent;
using System.Reflection;
using Keen.VRage.DCS.Scenes;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.Game2.Simulation.WorldObjects.Shared.Movement;
using Hax.Docking;
using System.Runtime.CompilerServices;
using Keen.VRage.Library.Utils;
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

namespace HaxMechanical.Game;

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
        DockJoint.Define(f);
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
            if(dock.variant==DockVisual.Small){
                // A native front interaction is attached to the retracted mesh. Move
                // only its picking volume. A nearer grid or character still wins.
                double t=SmallDock.FaceHit(a.X-.125,a.Y-.125,a.Z,b.X-.125,b.Y-.125,b.Z,state.Extension);
                if(picking && t<nearest && (t<=firstHit ||
                    hits.Length>0 && hits[0].Body==grid.Entity.DEntity && HasLeaf(hits[0].SubCollider) &&
                    dock.body.TryGetEntityFromSubCollider(hits[0].SubCollider)==entry.Key &&
                    dock.body.TryGetBlockSubColliderKey(hits[0].SubCollider) is {} key && HasLeaf(key) &&
                    dock.compound.GetLocalColliderIndex(key)==dock.ids[^1])){
                    target=dock;nearest=t;front=true;hits=hits[..0];
                }
                continue;
            }
            bool wide=dock.face.Z<-.5;
            double plane=state.IrisPlane(dock.variant);
            var from=dock.Head?a.Y:a.Z;
            var to=dock.Head?b.Y:b.Z;
            bool crosses=dock.Head
                ? DockClearance.CrossesHead(a.X-.125,a.Z-.125,from,b.X-.125,b.Z-.125,to,dock.variant==5)
                : DockClearance.CrossesShutter(a.X-.125,a.Y-.125,from,b.X-.125,b.Y-.125,to,plane,wide);
            if(state.Closed>=.999 && crosses){
                double stop=(plane-from)/(to-from);
                // The open placement mesh misses rays through the centre seam.
                // A nearer physical hit still has priority, including a sleeve wall.
                if(picking && stop<=firstHit && stop<nearest){
                    target=dock;nearest=stop;front=dock.Head?from>plane:from<plane;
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
                    target=dock;nearest=hit.Fraction;front=dock.Head?from>plane:from<plane;
                }
                // Avoid allowing the stock open-mesh fallback to pick through a blade.
                hits=hits[..(args.DetectDummies?i:i+1)];
                break;
            }
        }
        if(target==null || !hits.IsEmpty || target.ShutterTarget(front) is not {} dummy)return;
        var entity=target.block.Entity;
        var transform=target.block.Data.GetWorldTransform();
        var normal=(target.Head?transform.Orientation.GetUp():transform.Orientation.GetForward())*(front?1f:-1f);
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
        if(variant==DockVisual.Small){
            frontTarget??=block.Entity.TryGet<ModelComponent>()?.Definition.Dummies
                .FirstOrDefault(d=>d.Name==DockUse.Front)?.DeepClone();
            if(frontTarget==null)return null;
            frontTarget.Transform=new RelativeTransformWithEulerHint(
                new Vector3(.125f,.125f,(float)(SmallDock.FaceZ-pose.Extension+.04)),Quaternion.Identity);
            frontTarget.Scale=new Vector3(.482f,.482f,.10f);
            return frontTarget;
        }
        // Keep a stable identity for the interactor's cached action. Never move
        // the shared front/back rim dummies used for closing an open dock.
        ref var cached=ref (front?ref frontTarget:ref backTarget);
        if(cached!=null && (Head || Math.Abs(cached.Transform.Transform.Position.Z-pose.IrisPlane(variant))<.0001))return cached;
        var name=front?"HaxHatchFront":"HaxHatchBack";
        var source=block.Entity.TryGet<ModelComponent>()?.Definition.Dummies.FirstOrDefault(d=>d.Name==name);
        if(source==null)return null;
        bool wide=face.Z<-.5;
        var copy=source.DeepClone();
        copy.Transform=new RelativeTransformWithEulerHint(Head?new Vector3(.125f,.585f,.125f):new Vector3(.125f,.125f,(float)pose.IrisPlane(variant)),
            source.Transform.Transform.Orientation);
        copy.Scale=Head?new Vector3(variant==5?1.5f:1,variant==5?2.5f:1,.25f):new Vector3(wide?2.3f:.96f,wide?2.3f:.96f,.25f);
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
    readonly ConnectorComponent? connector;
    readonly int variant;
    bool Head=>variant is 4 or 5;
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
    internal bool Captured=>connector?.IsConnected==true;
    internal void ReleaseAttraction(){
        if(connector is {IsConnected:false,ConnectedEntity:null} &&
            block.Entity.TryGet<MechanicalBlockCounterpartAlignmentComponent>() is {} alignment &&
            ((int)alignment.CurrentStatus & 2)!=0)alignment.RequestStopAligning();
    }

    bool Registered()=>registry!.GetValue(body) is Dictionary<Entity,uint> entries && entries.ContainsKey(block.Entity);
    internal static DockCollider Mount(Session session,CubeBlockComponent block,int index,InspectionModel? iris)
    {
        if(mounted.TryGetValue(block.Entity,out var existing))return existing;
        return new DockCollider(session,block,index,iris);
    }
    DockCollider(Session session,CubeBlockComponent dock,int index,InspectionModel? model)
    {
        block=dock;
        body=block.Grid.Entity.Get<GridPhysicsComponent>();
        world=session.SessionComponents.Components.OfType<IPhysics>().Single();
        variant=index;
        if(!Head){
            connector=block.Entity.Get<ConnectorComponent>();
            home=homes.TryGetValue(connector,out var originalPivot)?originalPivot.Home:connector.Pivot;
        }
        face=new(.125f,.125f,DockVisual.FaceZ(index));
        sleeves=index is 1 or 3?Sleeve.Build(index>=2):[];
        if(!Registered())throw new PendingMountException();
        var original=BlockPhysicsUtils.TryGetBlockCurrentCollider(block.Entity)
            ?? throw new InvalidOperationException("Missing dock frame collider");
        var blades=model?.Parts.Where(DockVisual.IsBlade).ToArray()??[];
        int stages=variant==DockVisual.Small?SmallDock.Stages+1:sleeves.Length;
        compound=(ICompoundCollider)world.Colliders.AllocateCollider<DynamicCompoundColliderArgs>(
            new DynamicCompoundColliderArgs(1+stages+blades.Length,animated:true));
        try{
            compound.AddSubCollider(new Instance(original));
            foreach(var sleeve in sleeves)AddSleeve(sleeve);
            if(variant==DockVisual.Small){
                for(int i=1;i<=SmallDock.Stages;i++)
                    AddStage(SmallDock.Width(i),SmallDock.Front(i),SmallDock.Back(i),SmallDock.Ratio(i));
                AddStage(SmallDock.CrownWidth,0,SmallDock.CrownBack,1);
            }
            foreach(var blade in blades){
                var vertices=blade.Faces.SelectMany(f=>new[]{f.A,f.B,f.C}).Distinct().Select(DockVisual.Convert).ToArray();
                // The compact vanes are 3 mm thick including raised details.
                var shape=Hull(vertices,index<2?.0004f:.002f);
                Add(new(shape,Head?new Vector3(.125f,.585f,.125f):face,Quaternion.Identity,0,blade));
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

    IPhysicsCollider Hull(IEnumerable<Vector3> vertices,float radius=.002f)
    {
        using Buffer<Vector4> buffer=default;
        foreach(var v in vertices)buffer.Add(new Vector4(v,0));
        var args=new ConvexColliderArgs(buffer);
        args.Parameters.ConvexRadius=radius;
        args.Parameters.BuildMassProperties=false;
        var collider=world.Colliders.AllocateCollider<ConvexColliderArgs>(args);
        owned.Add(collider);
        return collider;
    }
    void Add(Child part)
    {
        children.Add(part);
        indices.Add(compound.AddSubCollider(Place(part,default)));
    }
    void AddStage(float width,float front,float back,float ratio)
    {
        var h=width/2;
        var vertices=Enumerable.Range(0,8).Select(i=>new Vector3(
            (i&1)==0?-h:h,(i&2)==0?-h:h,(i&4)==0?front:back));
        Add(new(Hull(vertices,.001f),face,Quaternion.Identity,ratio,null));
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

    Instance Place(Child child,DockPose value)
    {
        var offset=child.Origin;
        var rotation=child.Rotation;
        if(child.Blade is {} blade){
            offset.Z-=(float)value.IrisOffset(variant);
            DockVisual.BladePose(blade,value.Closed,ref offset,ref rotation);
        }
        else offset.Z-=(float)value.Extension*child.Travel;
        return new(child.Shape,offset,rotation);
    }
    // Placement cells can outlive the leaves that occupied them. Use the same
    // server-side, post-collision fraction as the leak scanner. No plugin
    // reference and no exemption for a missing or stale bay.
    static bool OpenBay(Entity other,Vector3I cell)
    {
        const string key="SE2.HaxBayDoors.Server.OpenFraction.v1";
        if(AppContext.GetData(key) is not ConditionalWeakTable<Entity,StrongBox<float>> values ||
           !values.TryGetValue(other,out var fraction) || other.TryGet<CubeBlockComponent>() is not {} bay ||
           bay.IsDestroyed || bay.BuildProgress<1)return false;
        var lo=bay.AABB.Min;
        var hi=bay.AABB.Max;
        (int Index,int Count) Axis(Base6Directions.Direction local){
            var dir=Base6Directions.GetIntVector(bay.BlockOrientation.TransformDirection(local));
            if(dir.X!=0)return (dir.X>0?cell.X-lo.X:hi.X-cell.X,hi.X-lo.X+1);
            if(dir.Y!=0)return (dir.Y>0?cell.Y-lo.Y:hi.Y-cell.Y,hi.Y-lo.Y+1);
            return (dir.Z>0?cell.Z-lo.Z:hi.Z-cell.Z,hi.Z-lo.Z+1);
        }
        var (x,w)=Axis(Base6Directions.Direction.Right);
        var (y,h)=Axis(Base6Directions.Direction.Up);
        var (z,l)=Axis(Base6Directions.Direction.Backward);
        return DockClearance.OpenBayCell(w,h,l,x,y,z,Volatile.Read(ref fraction.Value));
    }

    // Nearest queries can return a grid section with no leaf key. They cannot
    // distinguish our own door leaves from armor on the same grid. Resolve the
    // leading wall against actual cells instead. The closed iris also sweeps the centre.
    bool GridClear(double next,WorldTransform parent)
    {
        var grid=block.Grid;
        var gridPose=grid.Data.GetWorldTransform();
        if(variant==DockVisual.Small){
            // Other grids, terrain and characters are checked by Clear. The
            // housing grid is excluded there, so inspect its four swept cells.
            int layers=(int)Math.Ceiling(4*next-1e-6);
            for(int z=0;z<layers;z++)
            for(int x=-1;x<=0;x++)
            for(int y=-1;y<=0;y++){
                var centre=(Vector3D)face+new Vector3D(x+.5,y+.5,-z-.5)*.25;
                var local=WorldTransform.TransformInv(WorldTransform.Transform(centre,parent),gridPose);
                var cell=CubeGridCoords.LocalToGrid((Vector3)local);
                if(grid.GetBlock(cell) is {} other && other!=block.Entity && !OpenBay(other,cell)){
                    Blocker="Connector blocked by this grid";
                    Log.Write($"{Blocker} · cell {cell} · block {other.TryGet<CubeBlockComponent>()?.Definition.UIData.Name.TextId} · stroke {pose.Extension:F3}");
                    return false;
                }
            }
            return true;
        }
        int half=face.Z<-.5?5:3;
        if(pose.Closed>0){
            double inset=face.Z-pose.IrisPlane(variant)-pose.Extension;
            double halfThickness=variant==1?.021:.031;
            double lead=Math.Max(next,pose.Extension)+inset+halfThickness;
            for(int z=Math.Max(0,(int)Math.Floor((Math.Min(next,pose.Extension)+inset-halfThickness)*4));z<lead*4;z++)
            for(int x=-half;x<half;x++)
            for(int y=-half;y<half;y++){
                double u=(Math.Abs(x+.5)-.5)*.25,v=(Math.Abs(y+.5)-.5)*.25;
                if(u*u+v*v>Math.Pow(variant==1?.48:1.15,2))continue;
                var centre=(Vector3D)face+new Vector3D(x+.5,y+.5,-z-.5)*.25;
                var cell=CubeGridCoords.LocalToGrid((Vector3)WorldTransform.TransformInv(WorldTransform.Transform(centre,parent),gridPose));
                if(grid.GetBlock(cell) is {} obstacle && obstacle!=block.Entity && !OpenBay(obstacle,cell)){
                    Blocker="Hatch blocked by this grid";return false;
                }
            }
        }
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
                if(grid.GetBlock(cell) is not {} obstacle || obstacle==block.Entity || OpenBay(obstacle,cell))continue;
                Blocker="Sleeve blocked by this grid";
                Log.Write($"{Blocker} · cell {cell} · block {obstacle.DEntity} · stroke {pose.Extension:F3}");
                return false;
            }
        }
        return true;
    }

    bool Clear(Child child,Instance at,WorldTransform parent,double compensation=0)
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
        // In the mate's frame the locked crown stays put and the housing
        // moves backwards as travel increases. Never ignore the partner grid.
        if(compensation!=0)at=new Instance(child.Shape,at.Translation+Vector3.Backward*(float)compensation,at.Orientation);
        using var query=Probe(at);
        world.QueryCollider(hits,in query,CollisionPreset.Default);
        using var baseline=Keen.VRage.Library.Memory.Buffer.Inline4<NearestQueryHit>("HaxDock previous");
        bool sampled=false;
        foreach(var hit in hits)
        {
            if(hit.SeparatingDistance>0)continue;
            if(hit.Body==block.Grid.Entity.DEntity || hit.Body==block.Entity.DEntity)continue;
            // A grounded passenger on the inboard face rides the retracting
            // shutter. Leave character contact resolution to the game. Never
            // waive an obstruction during closure, or on the outer face.
            if(child.Blade!=null && pose.Closed==1 && sleeves.Length>0 &&
               at.Translation.Z>Place(child,pose).Translation.Z &&
               block.Entity.Scene.IsEntityAlive(hit.Body) &&
               Entity.TryGetFromDataEntity(new DEntityContext(block.Entity.Scene,hit.Body)) is {} rider &&
               rider.TryGet<CharacterMovementComponent>()?.CurrentMovementState==CharacterMovementState.Ground){
                var feet=WorldTransform.TransformInv(rider.Data.GetWorldTransform().Position,parent);
                if(DockClearance.SupportsRider(feet.X-.125,feet.Y-.125,feet.Z-pose.IrisPlane(variant),variant==3))continue;
            }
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

    internal bool Move(DockPose next,bool test,bool attached=false)
    {
        if(!Alive || !Registered()){Blocker="Waiting for grid collision";return false;}
        if(pose==next)return true;
        bool arm=pose.Extension!=next.Extension;
        if(test && arm && Captured && !attached){Blocker="Waiting for connector drive";return false;}
        var parent=block.Data.GetWorldTransform();
        if(test && arm && !GridClear(next.Extension,parent))return false;
        int samples=DockClearance.Samples(pose,next);
        int first=arm?0:sleeves.Length;
        int end=children.Count;
        for(int i=first;i<end;i++){
            var child=children[i];
            var at=updates[i]=Place(child,next);
            if(!test)continue;
            for(int j=1;j<samples;j++){
                var sample=new DockPose(pose.Extension+(next.Extension-pose.Extension)*j/samples,
                    pose.Closed+(next.Closed-pose.Closed)*j/samples);
                if(!Clear(child,Place(child,sample),parent,attached?sample.Extension-pose.Extension:0))return false;
            }
            if(!Clear(child,at,parent,attached?next.Extension-pose.Extension:0))return false;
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
            if(connector!=null)pivot!.SetValue(connector,home);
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
