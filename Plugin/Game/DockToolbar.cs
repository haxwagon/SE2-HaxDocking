using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using Keen.Game2.Simulation;
using Keen.Game2.Simulation.GameSystems.Toolbars;
using Keen.Game2.Simulation.GameSystems.Toolbars.Actions;
using Keen.Game2.Simulation.StreamedUI.Terminal.ControlPanel;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Tools;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Toolbar;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Game.Utils;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Definitions;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.UI.PropertyInspector;
using Keen.VRage.Multiplayer;
using Keen.VRage.Multiplayer.Replications.InProcess;
using SE2Core;

namespace HaxMechanical.Game;

// Toolbar slots store the declaring type and method. Reuse stock localized
// captions so this also works with the existing Workshop block definitions.
internal sealed class DockButtons
{
    [Label("MoveForward"),ActionIcon("ActionIconButton")] public void Extend(){}
    [Label("TerminalScreenScriptStop"),ActionIcon("ActionIconButton")] public void Stop(){}
    [Label("MoveBack"),ActionIcon("ActionIconButton")] public void Retract(){}
}

[FeatureDeclarations]
internal static class DockToolbar
{
    static readonly Dictionary<string,MethodInfo> buttons=typeof(DockButtons).GetMethods(
        BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly).ToDictionary(m=>m.Name);
    internal sealed record Order(int Sign,long Expiry);
    internal static readonly ConditionalWeakTable<Scene,ConcurrentDictionary<Entity,Order>> Orders=new();
    static Feature feature=null!;
    public static void Declare()=>feature=Feature.Define("Telescoping dock actions",f=>{
        var t=typeof(DockToolbar);
        f.Postfix(typeof(StreamedControlPanelSessionComponent),"GetAvailableActions",t,nameof(Offer),
            args:[typeof(BlockToolsDefinition),typeof(EntityCompositeDefinition)]);
        f.Prefix(typeof(DetailModelButtonToolbarAction),"get_Method",t,nameof(Method));
        f.Prefix(typeof(DetailModelButtonToolbarAction),"TryRun",t,nameof(Run));
    });
    static void Offer(EntityCompositeDefinition block,List<IToolbarAction> __result){
        try{
            if(!feature.On||!DockPersistence.HasTravel(block.Guid))return;
            foreach(var method in buttons.Values)__result.Add(new DetailModelButtonToolbarAction(method));
        }catch(Exception ex){Feature.HookFailed(typeof(DockToolbar),nameof(Offer),ex);}
    }
    static bool Method(DetailModelButtonToolbarAction __instance,ref MethodInfo? __result){
        if(__instance.DetailModelType!=typeof(DockButtons).FullName)return true;
        __result=buttons.GetValueOrDefault(__instance.MethodName??"");
        return false;
    }
    static bool Run(DetailModelButtonToolbarAction __instance,Entity block,ref bool __result){
        if(__instance.DetailModelType!=typeof(DockButtons).FullName)return true;
        __result=false;
        try{
            if(feature.On&&Sessions.Server is {} s&&block.Scene==s.Scene&&s.Scene.IsCurrentThreadDCS()&&
                s.Scene.IsEntityAlive(block.DEntity)&&block.TryGet<CubeBlockComponent>() is {BuildProgress:>=1} b&&
                DockVisual.HasTravel(DockVisual.Identify(b))&&Instruments.Valid(s,b)&&Instruments.Authorized(s,b)&&
                __instance.MethodName is "Extend" or "Retract" or "Stop"){
                int sign=__instance.MethodName switch{"Extend"=>1,"Retract"=>-1,_=>0};
                Orders.GetOrCreateValue(s.Scene)[block]=new(sign,Environment.TickCount64+5000);
                __result=true;
            }
        }catch(Exception ex){Feature.HookFailed(typeof(DockToolbar),nameof(Run),ex);}
        return false;
    }
}

internal sealed partial class Instruments
{
    // Cross-scene work is serialized by Hooks.Gate. Never inspect the
    // replicated block on the server or a server component on the client.
    readonly Dictionary<Entity,(Entity Server,int Order)> clientOrders=new();
    void ReadToolbar(Session server){
        if(!DockToolbar.Orders.TryGetValue(server.Scene,out var orders)||orders.IsEmpty)return;
        var pairs=server.SessionComponents.Components.OfType<IInProcessReplicationPairingProvider>().FirstOrDefault();
        foreach(var item in orders){
            var entity=item.Key;
            // Only remove the exact order read. A newer stop supersedes it.
            if(item.Value.Expiry<Environment.TickCount64||!server.Scene.IsEntityAlive(entity.DEntity)||
                entity.TryGet<CubeBlockComponent>() is not {} b||!DockVisual.HasTravel(DockVisual.Identify(b))||
                !Valid(server,b)||!Authorized(server,b)){
                orders.TryRemove(item);
                continue;
            }
            if(restoring.Contains(entity))continue;
            try{
                if(pairs?.GetPairedObject(entity) is {} client&&orders.TryRemove(item))
                    clientOrders[client]=(entity,item.Value.Sign);
            }catch(NoMatchingLocalPairingException){}
        }
    }
    void ApplyToolbar(){
        foreach(var (client,cmd) in clientOrders){
            if(client.Scene!=Session.Scene||!Session.Scene.IsEntityAlive(client.DEntity)||
                client.TryGet<CubeBlockComponent>() is not {} b||!Valid(b)||b.BuildProgress<1)continue;
            int index=DockVisual.Identify(b);
            if(!DockVisual.HasTravel(index))continue;
            var dock=docks.Find(d=>d.Block==b);
            if(dock==null)docks.Add(dock=new DockVisual(b,index){ServerEntity=cmd.Server,Paired=true});
            if(dock.Retiring)continue;
            var rig=dock.Drive;
            dock.ReturnHome=false;
            if(cmd.Order==0)rig.Stop();
            else rig.Go(cmd.Order>0?rig.Maximum:rig.Minimum,false);
        }
        clientOrders.Clear();
    }
}
