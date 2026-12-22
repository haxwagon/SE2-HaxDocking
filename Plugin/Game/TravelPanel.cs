using System.Collections.Concurrent;
using Keen.Game2.Client.WorldObjects.CubeGrids;
using Keen.Game2.Client.WorldObjects.CubeBlocks.Render;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Model;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Render.Data;
using Keen.VRage.Render.EngineComponents;
using Keen.VRage.Core;
using Keen.VRage.Library.Extensions;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace HaxDocking.Game;

internal sealed class TravelPanel(CubeBlockComponent block,float radius)
{
    static readonly Guid Buttons=new("bc1b2db3-710c-5384-8b1e-6589ff14af53");
    static readonly ConcurrentDictionary<Entity,TravelPanel> panels=new();
    const RenderFlags Flags=RenderFlags.Visible|RenderFlags.IsBlockGrid|RenderFlags.ThirdPersonCharacter;
    RootEntity root;
    RelativeTransform last;
    readonly List<ModelEntity> parts=new();
    internal static void Define(Feature f){
        f.Postfix(typeof(CubeBlockComponent),"OnAddedToScene",typeof(TravelPanel),nameof(Add),args:[]);
        f.Prefix(typeof(CubeBlockComponent),"OnBeforeRemovedFromScene",typeof(TravelPanel),nameof(Remove),args:[]);
    }
    static void Add(CubeBlockComponent __instance){
        try{
            int i=DockVisual.Identify(__instance);
            if(i is 1 or 3&&__instance.Entity.Scene==Sessions.Client?.Scene)
                panels.TryAdd(__instance.Entity,new(__instance,i==1?.48f:1.154f));
        }catch(Exception ex){Feature.HookFailed(typeof(TravelPanel),nameof(Add),ex);}
    }
    static void Remove(CubeBlockComponent __instance){
        try{if(panels.TryRemove(__instance.Entity,out var panel))panel.Release();}
        catch(Exception ex){Feature.HookFailed(typeof(TravelPanel),nameof(Remove),ex);}
    }
    internal static void Retire(BlockRenderComponent render){
        if(panels.TryGetValue(render.Entity,out var panel))panel.Release();
    }
    internal static void Retire(GridRenderComponent grid){
        foreach(var panel in panels.Values)
            if(panel.root.IsValid&&panel.root.Id.Equals(grid.RenderRootEntity.Id))panel.Release();
    }
    internal static void Draw(){
        foreach(var (e,panel) in panels){
            if(e.Scene!=Sessions.Client?.Scene||!e.Scene.IsEntityAlive(e.DEntity))continue;
            panel.Show();
        }
    }
    void Show(){
        if(block.IsDestroyed||block.BuildProgress<1||block.Grid.GridClosing||
            block.Grid.Entity.TryGet<GridRenderComponent>() is not {} render||!render.RenderRootEntity.IsValid){
            Release();return;
        }
        var pose=block.Data.Get<RelativeTransform>();
        if(root.IsValid&&!root.Id.Equals(render.RenderRootEntity.Id))Release();
        if(parts.Count==2&&last.Equals(in pose))return;
        root=render.RenderRootEntity;
        for(int i=0;i<2;i++){
            int s=i*2-1;
            var local=new RelativeTransform(new Vector3(.125f+s*radius,.125f,.33f-s*.125f),
                i==0?Quaternion.CreateFromAxisAngle(Vector3.UnitY,MathF.PI):Quaternion.Identity);
            if(parts.Count==i)parts.Add(RenderEngineComponent.Instance.RenderContracts.CreateModelEntity(
                "Passage controls",new ResourceHandle<ModelAsset>(Buttons),pose*local,root,Flags));
            else parts[i].UpdateTransform(pose*local);
        }
        last=pose;
    }
    void Release(){
        foreach(var part in parts)part.Dispose();
        parts.Clear();root=default;
    }
}
