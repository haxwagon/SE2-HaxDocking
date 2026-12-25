using System.Collections.Concurrent;
using Keen.Game2.Client.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.VRage.Library.Definitions;
using State=Keen.Game2.Client.WorldObjects.CubeBlocks.MechanicalBlocks.MechanicalBlockIndicatorState;
using IndicatorSignal=Keen.Game2.Client.WorldObjects.CubeBlocks.MechanicalBlocks.MechanicalBlockIndicatorComponent.OnStateUpdatedSignal;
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

namespace HaxMechanical.Game;

internal sealed class TravelPanel(CubeBlockComponent block,float radius)
{
    static readonly Guid[] Lights=[
        new("f3f468e1-5b8d-5627-9831-5d15217c0671"),new("926fcc28-f1ab-55bf-b2dc-85c748ca9359"),
        new("6f8d933e-3f2e-5d74-97ac-95746d0f75ba"),new("7aa3d0fb-66f9-5402-9d94-efcd07268c64"),
        new("14ecd3f1-b463-514a-8e87-f027708467de"),new("2fb059c1-385b-5cc1-802d-3c55e75f5763")];
    // The small block inherits Connector50 and all larger docks inherit Connector150.
    static readonly Guid SmallIndicator=new("45a7c174-6713-4804-8d79-96d87b3d89be");
    static readonly Guid LargeIndicator=new("db417124-eb2b-4d7f-a6a9-bdbdc35e2d5f");
    volatile State reported=State.Idle;
    State? signal;
    double extension=-1;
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
            if(DockVisual.IsConnector(i) && __instance.Entity.Scene==Sessions.Client?.Scene &&
                panels.TryAdd(__instance.Entity,new(__instance,i==1?.48f:i==3?1.154f:0)))
                IndicatorSignal.Subscribe(__instance.Entity,Changed);
        }catch(Exception ex){Feature.HookFailed(typeof(TravelPanel),nameof(Add),ex);}
    }
    // A signal can arrive during a render job. Apply materials on the draw tick only.
    static void Changed(Entity entity,State state){
        if(panels.TryGetValue(entity,out var panel))panel.reported=state;
    }
    static void Remove(CubeBlockComponent __instance){
        try{
            if(panels.TryRemove(__instance.Entity,out var panel)){
                panel.Release();
                IndicatorSignal.Unsubscribe(__instance.Entity,Changed);
            }
        }
        catch(Exception ex){Feature.HookFailed(typeof(TravelPanel),nameof(Remove),ex);}
    }
    internal static void Retire(BlockRenderComponent render){
        if(panels.TryGetValue(render.Entity,out var panel))panel.Release();
    }
    internal static void Retire(GridRenderComponent grid){
        foreach(var panel in panels.Values)
            if(panel.root.IsValid&&panel.root.Id.Equals(grid.RenderRootEntity.Id))panel.Release();
    }
    internal static void Draw(List<DockVisual> docks){
        foreach(var (e,panel) in panels){
            if(e.Scene!=Sessions.Client?.Scene||!e.Scene.IsEntityAlive(e.DEntity))continue;
            panel.Show(docks.Find(d=>d.ClientEntity==e));
        }
    }
    void Show(DockVisual? dock){
        if(block.IsDestroyed||block.BuildProgress<1||block.Grid.GridClosing||
            block.Grid.Entity.TryGet<GridRenderComponent>() is not {} render||!render.RenderRootEntity.IsValid){
            Release();return;
        }
        var pose=block.Data.Get<RelativeTransform>();
        if(root.IsValid&&!root.Id.Equals(render.RenderRootEntity.Id))Release();
        int index=DockVisual.Identify(block);
        double stroke=dock?.Drive.Position??0;
        var state=reported;
        if(state is not (State.NotFunctional or State.NotPowered or State.TurnedOff)){
            if(dock?.Landing.Attached==true)state=State.Connected;
            else if(state==State.Idle && dock?.Landing.Ready==true)state=State.ReadyToConnect;
        }
        if(parts.Count!=0 && last.Equals(in pose) && stroke==extension && signal==state)return;
        root=render.RenderRootEntity;
        void Part(int slot,Guid id,Vector3 point){
            var transform=pose*new RelativeTransform(point,Quaternion.Identity);
            if(parts.Count<=slot)parts.Add(RenderEngineComponent.Instance.RenderContracts.CreateModelEntity(
                "Dock indicators",new ResourceHandle<ModelAsset>(id),transform,root,Flags));
            else parts[slot].UpdateTransform(transform);
        }
        int pair=index==DockVisual.Small?4:index<2?0:2;
        float front=DockVisual.FaceZ(index);
        Part(0,Lights[pair],new(.125f,.125f,front-(float)stroke));
        Part(1,Lights[pair+1],new(.125f,.125f,front));
        if(radius>0)Part(2,Buttons,new(.125f+radius,.125f,0));
        if(signal!=state){
            // Use SE2's live material assignments, including its blink animation.
            // Both lamp meshes share the stock connector's EmissiveOff part names.
            var id=index==DockVisual.Small?SmallIndicator:LargeIndicator;
            if(!DefinitionManager.Instance.TryGetDefinition(id,out var definition) ||
                definition is not MechanicalBlockIndicatorDefinition indicator)return;
            if(indicator.MaterialReplacements.TryGetValue(state,out var models) && models.Count>0){
                var materials=models.First().Value;
                for(int i=0;i<2;i++)parts[i].SetMaterials(materials);
            }
            else for(int i=0;i<2;i++)parts[i].ResetMaterials();
        }
        signal=state;extension=stroke;last=pose;
    }
    void Release(){
        foreach(var part in parts)part.Dispose();
        parts.Clear();root=default;signal=null;
    }
}
