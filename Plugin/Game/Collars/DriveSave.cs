using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Keen.Game2.Game.SessionComponents;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Game.Utils;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.ObjectBuilders;
using Keen.VRage.DCS.Scenes;
using SE2Core;

namespace HaxCollars.Game;

// Native hinges save velocity and angle. The controller also needs the
// intended speed or park command. Never restart a motor from a blueprint.
internal static class DriveSave
{
    abstract class Context(Session session):GameEntitySerializer(session){
        internal static bool World=>CurrentSerialization?.ShouldSerializeCondition?.Target is WorldSessionComponent;
    }
    static readonly ConditionalWeakTable<Entity,MotorState> saved=new();
    static readonly ConditionalWeakTable<string,object> fromWorld=new();
    static readonly ConditionalWeakTable<Scene,ConcurrentQueue<Entity>> loading=new();
    static readonly HashSet<Guid> compositions=[
        new("e34bb174-79d0-54aa-b402-b6c04f61125d"),
        new("5cdfbd01-14a9-5bd8-9490-45d58e6cf745"),
        new("87ad5c71-116c-5008-ae6b-f3159af9764c"),
        new("62b7a810-f8b4-50bc-af8e-8beca21f8d6f")];

    internal static void Define(Feature f){
        f.Postfix(typeof(WorldSessionComponentObjectBuilder),"RunDataMigrations",typeof(DriveSave),nameof(Loading));
        f.Postfix(typeof(GameEntitySerializer),"SerializeComponents",typeof(DriveSave),nameof(Save));
        f.Postfix(typeof(GameEntitySerializer),"BuildWithEntity",typeof(DriveSave),nameof(Load));
    }
    internal static void Publish(Entity entity,MotorState? state){
        if(state==null)saved.Remove(entity);
        else if(!saved.TryGetValue(entity,out var prior)||prior!=state)saved.AddOrUpdate(entity,state);
    }
    static void Loading(WorldSessionComponentObjectBuilder __instance){
        try{
            var stack=new Stack<EntityObjectBuilder>();
            var seen=new HashSet<EntityObjectBuilder>(ReferenceEqualityComparer.Instance);
            foreach(var bundle in __instance.EntityBundles)
                foreach(var root in bundle.Builders)if(root!=null)stack.Push(root);
            while(stack.TryPop(out var ob)){
                if(!seen.Add(ob))continue;
                if(compositions.Contains(ob.Definition.Guid)&&MotorState.Read(ob.DebugName)!=null){
                    ob.DebugName=new string(ob.DebugName.AsSpan());
                    fromWorld.GetOrCreateValue(ob.DebugName);
                }
                foreach(var part in ob.ObjectBuilders.AsSpan())
                    if(part is HierarchyComponentObjectBuilder tree)
                        foreach(var child in tree.Children.AsSpan())if(child!=null)stack.Push(child);
            }
        }catch(Exception e){Feature.HookFailed(typeof(DriveSave),nameof(Loading),e);}
    }
    static void Save(Entity entity,EntityObjectBuilder eob){
        try{
            if(!compositions.Contains(eob.Definition.Guid))return;
            if(eob.DebugName!=null)eob.DebugName=MotorState.Strip(eob.DebugName);
            if(!Context.World||!saved.TryGetValue(entity,out var state))return;
            foreach(var part in eob.ObjectBuilders.AsSpan()){
                if(part is not CubeBlockObjectBuilder block||block.BuildProgress<1)continue;
                eob.DebugName+=state.Encode();break;
            }
        }catch(Exception e){Feature.HookFailed(typeof(DriveSave),nameof(Save),e);}
    }
    static void Load(EntityObjectBuilder builder,Entity __result){
        try{
            if(!compositions.Contains(builder.Definition.Guid)||builder.DebugName is not {} name||
               !fromWorld.TryGetValue(name,out _)||MotorState.Read(name) is not {} state)return;
            saved.AddOrUpdate(__result,state);
            loading.GetOrCreateValue(__result.Scene).Enqueue(__result);
        }catch(Exception e){Feature.HookFailed(typeof(DriveSave),nameof(Load),e);}
    }
    internal static bool Pending(Scene scene)=>loading.TryGetValue(scene,out var queue)&&!queue.IsEmpty;
    internal static void Register(Channel link){
        var scene=link.Server.Scene;
        if(!loading.TryGetValue(scene,out var queue))return;
        for(int i=0;i<12&&link.Running.Count<32&&queue.TryDequeue(out var entity);i++){
            if(!scene.IsEntityAlive(entity.DEntity)||!saved.TryGetValue(entity,out var state)||
               entity.TryGet<PowerableBlockComponent>() is not {} block||!Drive.IsCollar(block.Definition.Guid))continue;
            var drive=Drive.Tracked.GetOrCreateValue(block);
            drive.Resume=state;
            link.Running[block]=drive;
        }
    }
}
