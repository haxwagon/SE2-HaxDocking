using Hax.Docking;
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

namespace HaxMechanical.Game;

// Rigid models are built by the SDK. All children share the grid's render
// origin and motion history, even when the player is far from world zero.
internal sealed class DockVisual(CubeBlockComponent block, int index) : IDisposable
{
    static readonly Guid[] Ids =
    [
        new("6f0a79fa-11a7-8805-bcd5-de52b2bde8fc"), new("fa947de2-5c0e-8742-92d4-564a1edef51c"),
        new("61efb2e5-cbe9-8188-868e-8eb2d4ceb40b"), new("a9139e5d-73bf-86ad-97d1-bbc81831c7b3"),
        new("cccb9d9e-528b-56be-a918-48926a773a4b"), new("b73979cc-a1a1-5c3f-9daf-cd2ba77556b6")
    ];
    internal static IEnumerable<Guid> BlockIds => Ids.Concat(DockUse.Bases);
    internal static int RigIndex(int i)=>i<4?i&~1:i;
    internal static int Identify(Guid id) => Array.IndexOf(Ids,id);
    internal static int Identify(CubeBlockComponent b) => Identify(b.Definition.Guid);
    internal readonly CubeBlockComponent Block = block;
    internal int Index=>index;
    internal Keen.VRage.Multiplayer.SecureIds.EntityId? SecureId;
    internal Keen.VRage.DCS.Components.Entity? ServerEntity;
    internal bool Paired,SecureMiss;
    internal readonly Keen.VRage.DCS.Components.Entity ClientEntity=block.Entity;
    internal DockCollider? ClientShape,ServerShape;
    internal int ClientMountAttempts;
    internal long RetryMount;
    internal bool Captured;
    internal bool ReturnHome;
    internal bool Retiring;
    internal long RetryRender;
    internal string Fault="";
    internal readonly DockMotion Drive = new(index is 1 or 3);
    internal string Family => index>=4?"Passage head":index < 2 ? "Compact" : "Walk-through";
    internal readonly TerrainLatch Landing=new();
    internal bool Locked => Landing.Held || Captured || Block.Entity.Components.OfType<ConnectorComponent>().Any(c=>c.IsConnected);
    internal double Setpoint = index is 1 or 3 ? 2 : 0;
    internal bool Reset()
    {
        if(Locked || Drive.Cycling)return false;
        Drive.Stop();
        if(Drive.Telescoping){
            Drive.SetLimits(0,TelescopingArm.MaxStroke);
            Drive.SetSpeed(TelescopingArm.MaxSpeed);
            Setpoint=TelescopingArm.MaxStroke;
        }
        // Never teleport a collider. Reset opens a shut iris first.
        ReturnHome=Drive.Closed>0 && Drive.Position>0;
        return Drive.Closed>0?Drive.SetHatch(false):!Drive.Telescoping || Drive.Go(0,false);
    }
    readonly List<(ModelEntity Entity,InspectionModel.Part? Iris,float Stroke)> groups=new();
    // In this SE2 build this flag excludes dynamic geometry from the
    // ray-tracing scene and the static grid shadow cascades. Only apply
    // it to our own temporary render entities, never to the original block.
    const RenderFlags MovingFlags=RenderFlags.Visible | RenderFlags.IsBlockGrid | RenderFlags.ThirdPersonCharacter;
    ModelEntity shutter;
    bool swapped;
    RootEntity root; // Borrowed from GridRenderComponent.
    readonly List<MeshEffectHandle> highlights=new();
    void ClearHighlights()
    {
        foreach(var highlight in highlights)highlight.Dispose();
        highlights.Clear();
    }
    internal bool HasModel=>root.IsValid;
    internal bool Uses(GridRenderComponent? grid,BlockRenderComponent? part)=>
        root.IsValid && (grid!=null?root.Id.Equals(grid.RenderRootEntity.Id):ReferenceEquals(part?.Entity,ClientEntity));
    internal void RetireRender()
    {
        // The engine is destroying the housing. Swapping it back would enqueue
        // a resource update against a renderer that is about to disappear.
        swapped=false;
        Dispose();
    }
    RelativeTransform lastPose;
    DockPose lastDrive;
    ColorHSV? lastColor;
    BlockModelRenderer? owner;
    RenderId ownerId;
    ResourceHandle<ModelAsset> original;
    DockAssembly assembly;
    static readonly StringId IrisSection=StringId.Get("HaxIris");
    readonly double face = index < 2 ? -.375 : -.625;

    BlockModelRenderer? Current()
    {
        var render = Block.Entity.Components.OfType<BlockRenderComponent>().FirstOrDefault();
        return render == null ? null : Hooks.DockRenderer?.GetValue(render) as BlockModelRenderer;
    }

    internal void Show(Func<int,InspectionModel> load)
    {
        var state=Drive.Pose;
        if(state.Assembly==DockAssembly.Original)
        {
            Dispose();
            return;
        }
        var current=Current();
        if(current==null || !current.FullRenderModel.IsValid || current.DamagedRenderModel.IsValid)
            throw new InvalidOperationException("Undamaged full dock model required");
        var model=current.FullRenderModel;
        var gridRoot=Block.Grid.Entity.Get<GridRenderComponent>().RenderRootEntity;
        if(!gridRoot.IsValid)throw new InvalidOperationException("Grid render root unavailable");
        var pose=Block.Data.Get<RelativeTransform>();
        if(root.IsValid && (!gridRoot.Id.Equals(root.Id) || !ReferenceEquals(current,owner) ||
            !model.Id.Equals(ownerId)))Dispose();
        bool retracted=state.NativeHousing;
        bool passage=index>=4;
        bool animate=state.SeparateBlades || passage;
        bool closed=state.Closed==1 && !passage;
        RelativeTransform ShutterPose()=>pose*new RelativeTransform(
            new Vector3(0,0,-(float)state.IrisOffset(index)),Quaternion.Identity);
        if(!root.IsValid || assembly!=state.Assembly || retracted!=lastDrive.NativeHousing)
        {
            // The static shell never owns the hatch. A closed shutter travels
            // as a single rigid mesh. Only a cycling iris needs separate leaves.
            var shell=retracted?default:Resolve(DockAssets.Shells[index].Bare);
            var blades=animate ? load(RigIndex(index)).Parts.Where(IsBlade).ToArray() : [];
            var parts=passage ? HeadIris.Models[index-4].Select((asset,i)=>new DockAssets.Part(asset,0,i)).ToArray()
                              : DockAssets.Models[index];
            if(animate && blades.Length!=parts.Count(p=>p.Blade>=0))
                throw new InvalidDataException("Dock shutter tracks do not match baked models");
            ReleaseParts();
            root=gridRoot;
            var contracts=RenderEngineComponent.Instance.RenderContracts;
            foreach(var part in parts)
            {
                if(!(part.Blade>=0 ? animate : !retracted))continue;
                var track=part.Blade<0 ? null : blades[part.Blade];
                float stroke=part.TravelMm*.001f;
                var entity=contracts.CreateModelEntity("Hax dock part",Resolve(part.Asset),
                    pose*Local(track,stroke),root,MovingFlags);
                groups.Add((entity,track,stroke));
            }
            if(owner==null){
                owner=current;
                original=current.CurrentFullModelHandle;
                ownerId=model.Id;
            }
            assembly=state.Assembly;
            if(retracted){
                // Hatch-only cycles never replace the native model or touch
                // its material slots. The shell includes the parked sleeves.
                RestoreHousing();

            }
            else{
                swapped=true;
                model.UpdateModel(shell);
                current.OnFullModelCreated?.Invoke(model);
            }
            Log.Write($"Dock visual {index} · {assembly} · {(swapped?"extended":"native")} housing · {groups.Count} moving parts");
            if(closed)shutter=contracts.CreateModelEntity("Hax closed shutter",
                Resolve(DockAssets.Shells[index].Closed),ShutterPose(),root,MovingFlags);
        }
        else
        {
            bool moved=!pose.Equals(in lastPose);
            if(shutter.IsValid && (moved || lastDrive.Extension!=state.Extension))shutter.UpdateTransform(ShutterPose());
            if(moved || lastDrive!=state)
                foreach(var (entity,iris,stroke) in groups)
                    if(moved || lastDrive.Extension!=state.Extension || iris!=null && lastDrive.Closed!=state.Closed)
                        entity.UpdateTransform(pose*Local(iris,stroke));
        }
        lastPose=pose;
        lastDrive=Drive.Pose;
        if(Drive.Closed>0 && DockUse.Highlight(Block) is {} glow){
            if(highlights.Count==0){
                var effects=RenderEngineComponent.Instance.RenderContracts.GetMeshEffectSystem();
                if(animate){
                    foreach(var group in groups)
                        if(group.Iris!=null)highlights.Add(effects.CreateHighlight(group.Entity,glow,null));
                }
                else highlights.Add(effects.CreateHighlight(shutter.IsValid?shutter:model,glow,IrisSection));
            }
        }
        else if(highlights.Count!=0)ClearHighlights();
        var color=Block.Color;
        if(!Nullable.Equals(lastColor,color))
        {
            ColoringCustomData? paint=color is {} value ? new ColoringCustomData{PrimaryColoringHSV=value} : null;
            if(shutter.IsValid)shutter.SetEntityCustomData(paint);
            foreach(var group in groups)group.Entity.SetEntityCustomData(paint);
            lastColor=color;
        }
        RelativeTransform Local(InspectionModel.Part? iris,float stroke)
        {
            Vector3 offset=new(.125f,.125f,(float)(face-stroke*Drive.Position/TelescopingArm.MaxStroke));
            var rotation=Quaternion.Identity;
            if(passage)offset=new(.125f,.585f,.125f);
            else if(iris!=null)offset.Z-=(float)state.IrisOffset(index);
            if(iris!=null)BladePose(iris,Drive.Closed,ref offset,ref rotation);
            return new(offset,rotation);
        }
    }

    static ResourceHandle<ModelAsset> Resolve(Guid id)
    {
        var handle=new ResourceHandle<ModelAsset>(id);
        if(!handle.IsGuid() || !handle.TryGetFileHandle(out _))
            throw new InvalidDataException($"Missing dock model {id}");
        return handle;
    }

    // Blender's FBX axis conversion followed by SE2 import, as in models/export.py.
    internal static Vector3 Convert(N p) => new(-p.X,p.Y,-p.Z);
    internal static bool IsBlade(InspectionModel.Part part)=>part.Poses.Length==2 || Math.Abs(part.Poses[^1].Rotation.Z)>.01;
    internal static void BladePose(InspectionModel.Part blade,double closed,ref Vector3 offset,ref Quaternion rotation)
    {
        var m=InspectionModel.Transform(blade,(float)(closed*(blade.Poses.Length-1)));
        var q=System.Numerics.Quaternion.CreateFromRotationMatrix(m);
        offset+=Convert(m.Translation);
        rotation*=new Quaternion(-q.X,q.Y,-q.Z,q.W);
    }

    void ReleaseParts()
    {
        ClearHighlights();
        if(shutter.IsValid)shutter.Dispose();
        shutter=default;
        foreach(var group in groups)group.Entity.Dispose();
        groups.Clear();
        lastColor=null;
    }

    void RestoreHousing()
    {
        if(!swapped)return;
        if(owner is {} renderer && renderer.FullRenderModel is { IsValid:true } model &&
            model.Id.Equals(ownerId))
        {
            model.UpdateModel(original);
            renderer.OnFullModelCreated?.Invoke(model);
        }
        swapped=false;
    }

    public void Dispose()
    {
        try
        {
            try{ReleaseParts();}
            finally{RestoreHousing();}
        }
        finally
        {
            swapped=false;
            owner=null;
            root=default;
            assembly=DockAssembly.Original;
        }
    }
}
