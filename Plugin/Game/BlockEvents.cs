using System.Runtime.CompilerServices;
using Keen.Game2.Simulation;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.Game2.Simulation.GameSystems.Parameters;
using Keen.Game2.Simulation.GameSystems.Permissions;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Parameters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Toolbar;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Game.GameSystems.GameTimes;
using Keen.VRage.Multiplayer.Replications.InProcess;
using Keen.VRage.Core.Game.Utils;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Utils;
using Keen.VRage.Multiplayer;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using SE2Core;

namespace HaxMechanical.Game;

// Only supply measurements for stock conditions that the block lacks.
// SE2 owns the picker, comparisons, actions, selected blocks and serialization.
[FeatureDeclarations]
internal static class BlockEvents
{
    static bool Supports(Guid id,Type? type){
        int index=DockVisual.Identify(id);
        return type==typeof(DoorOpenedParameter)?index is >=0 and <DockVisual.Small||DockUse.Bases.Contains(id):
            type==typeof(PistonDistanceParameter)&&DockVisual.HasTravel(index);
    }
    static float Sample(CubeBlockComponent block,Type type){
        var entity=block.Entity;
        if(DockVisual.Identify(block)<0){
            // The iris is on the moving head. A missing head leaves the opening clear.
            if(entity.TryGet<PistonComponent>()?.ConnectedEntity is not {} head||
               head.TryGet<CubeBlockComponent>() is not {} part||DockVisual.Identify(part)<4)return 1;
            entity=head;
        }
        DockPersistence.Read(entity,out var snapshot);
        var state=snapshot?.State??default;
        if(type==typeof(PistonDistanceParameter))return (float)state.Extension;
        return state.Closed<1?1:0;
    }

    static Feature feature=null!;
    static readonly ConditionalWeakTable<Scene,List<Observer>> live=new();
    public static void Declare()=>feature=Feature.Define("HaxMechanical · Passages standard events",f=>{
        f.Postfix(typeof(ParameterPostProcessor),"IsCompatible",typeof(BlockEvents),nameof(Compatible));
        f.Prefix(typeof(ParameterPostProcessor),"TryCreateParameter",typeof(BlockEvents),nameof(Create));
        f.Postfix(typeof(Scene),"Tick",typeof(BlockEvents),nameof(Poll),args:[typeof(bool)]);
    });

    static void Compatible(SubclassOf<EntityParameterBase> parameter,Entity e,ref bool __result){
        try{
            if(!__result&&feature.On&&e.TryGet<CubeBlockComponent>() is {} block)
                __result=Supports(block.Definition.Guid,parameter.Type);
        }catch(Exception ex){Feature.HookFailed(typeof(BlockEvents),nameof(Compatible),ex);}
    }
    static bool Create(ParameterPostProcessor __instance,SubclassOf<EntityParameterBase> parameter,
        IEntityEvent entityEvent,Entity e,ref EntityParameterBase? __result){
        try{
            if(!feature.On||entityEvent is not EventControllerServerComponent ec||
               e.TryGet<CubeBlockComponent>() is not {} block||!Supports(block.Definition.Guid,parameter.Type)||
               !__instance.Parameters.TryGetValue(parameter,out var native))return true;
            // Preserve the game's own subscription if an SDK update supplies the component.
            foreach(var component in e.Components)
                foreach(var type in native.Types)
                    if(type.IsInstanceOfType(component))return true;
            var watch=new Observer(block,ec,parameter.Type!);
            watch.Info.Type=native.Type;
            watch.Info.Label=native.Label;
            watch.Value.Type=native.Type;
            watch.OnAddedToScene(entityEvent,e);
            live.GetOrCreateValue(e.Scene).Add(watch);
            __result=watch;
            return false;
        }catch(Exception ex){Feature.HookFailed(typeof(BlockEvents),nameof(Create),ex);return false;}
    }

    // Defer initial evaluation until the simulation has restored the block.
    [Parameter(ParameterValue.ValueType.Bool,"ParameterDoorOpened",false,false)]
    sealed class Observer(CubeBlockComponent block,EventControllerServerComponent controller,Type kind):EntityParameterBase
    {
        internal readonly CubeBlockComponent Block=block;
        internal readonly EventControllerServerComponent Controller=controller;
        bool first=true;
        internal void Read(){
            var value=Sample(Block,kind);
            if(!float.IsFinite(value))return;
            if(Info.Type==ParameterValue.ValueType.Float)SetValue(value);
            else SetValue(value>0);
            if(first){first=false;Controller.Evaluate();}
        }
        public override void OnBeforeRemovedFromScene(){
            if(_entity!=null&&live.TryGetValue(_entity.Scene,out var list))list.Remove(this);
            base.OnBeforeRemovedFromScene();
        }
    }

    static void Poll(Scene __instance){
        try{
            if(!feature.On||!live.TryGetValue(__instance,out var list)||list.Count==0||
               !__instance.IsCurrentThreadDCS()||Sessions.Server is not {} server||
               server.Scene!=__instance||server.IsUnloading||Sessions.Client==null||
               server.TryGet<ILoadingPhase>()?.SyncLoading==true)return;
            var components=server.SessionComponents.Components;
            var ids=components.OfType<IdentitiesSessionComponent>().FirstOrDefault();
            var permissions=components.OfType<PermissionsSessionComponent>().FirstOrDefault();
            var player=server.TryGet<IInProcessClientProvider>();
            if(ids==null||permissions==null||player==null||!ids.LocalIdentity.IsValid()||
               ids.TryGetClientFromIdentity(ids.LocalIdentity)!=player.LocalClientId||
               ids.GetClientIds().Any(id=>id!=player.LocalClientId))return;
            bool Owned(CubeBlockComponent b)=>__instance.IsEntityAlive(b.Entity.DEntity)&&!b.IsDestroyed&&
                permissions.IsOwner(b.Grid.Entity,ids.LocalIdentity);
            foreach(var watch in list)
                if(Owned(watch.Controller.Block)&&Owned(watch.Block))watch.Read();
        }catch(Exception ex){Feature.HookFailed(typeof(BlockEvents),nameof(Poll),ex);}
    }
}
