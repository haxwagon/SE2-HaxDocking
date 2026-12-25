using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Hax.Docking;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Utils;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.ObjectBuilders;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Multiplayer.Replications.InProcess;
using Keen.VRage.Library.Extensions;
using SE2Core;

namespace HaxMechanical.Game;

internal static class DockPersistence
{
    // Server composition IDs, in the same order as DockVisual's block IDs.
    static readonly Guid[] Compositions=[
        new("19fc1723-ce6c-8a07-94c7-bae1c3db9c78"),new("4ac36dae-8991-8991-91ee-097a70257fd2"),
        new("a1b22bd9-6b4e-8420-ac13-24c0cece69ed"),new("c1295dac-f18c-82da-9c03-8870220a03f6"),
        new("9cbe80e0-a8f6-5c04-acf2-7b17bfea05b4"),new("7e23d6bd-ce71-5f29-a3f6-6a35e68736f9"),
        new("eee6409e-1aa7-57de-83f9-a3b48b1dbcd9")];

    // The serializer can run on workers. Publish immutable snapshots and
    // never acquire the simulation lock or visit scene objects while saving.
    internal sealed record Copy(int Variant,DockSave State);
    internal static bool HasTravel(Guid composition)=>composition==Compositions[1]||composition==Compositions[3]||composition==Compositions[DockVisual.Small]||
        composition==new Guid("ea9af0c2-f6ca-818d-9ce3-a610a3042e05")||
        composition==new Guid("cac5bacd-5fe1-882c-a44a-5f67ce934ea4");
    static readonly ConditionalWeakTable<Entity,Copy> snapshots=new();
    static readonly ConditionalWeakTable<Scene,ConcurrentQueue<Entity>> incoming=new();

    internal static void Define(Feature f)
    {
        f.Postfix(typeof(GameEntitySerializer),"SerializeComponents",typeof(DockPersistence),nameof(Save));
        f.Postfix(typeof(GameEntitySerializer),"BuildWithEntity",typeof(DockPersistence),nameof(Load));
    }

    static bool Complete(EntityObjectBuilder eob)
    {
        foreach(var component in eob.ObjectBuilders.AsSpan())
            if(component is CubeBlockObjectBuilder block)return block.BuildProgress>=1;
        return false;
    }

    static void Save(Entity entity,EntityObjectBuilder eob)
    {
        try { SaveCore(entity, eob); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(DockPersistence), nameof(Save), failure); }
    }

    static void SaveCore(Entity entity,EntityObjectBuilder eob)
    {
        if(!snapshots.TryGetValue(entity,out var copy) ||
            eob.Definition.Guid!=Compositions[copy.Variant])return;
        var text=eob.DebugName??"";
        eob.DebugName=Complete(eob) ? copy.State.Write(text,copy.Variant) : DockSave.Strip(text);
    }

    static void Load(EntityObjectBuilder builder,Entity __result)
    {
        try { LoadCore(builder, __result); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(DockPersistence), nameof(Load), failure); }
    }

    static void LoadCore(EntityObjectBuilder builder,Entity __result)
    {
        int index=Array.IndexOf(Compositions,builder.Definition.Guid);
        if(index<0 || !DockSave.TryRead(builder.DebugName,index,out var state) || !Complete(builder))return;
        try{
            // BuildWithEntity has finished component Init. Native links are
            // still staged, so set the pivot before constraints are created.
            snapshots.AddOrUpdate(__result,new(index,state));
            incoming.GetOrCreateValue(__result.Scene).Enqueue(__result);
            if(state.Extension!=0)
                DockCollider.PreparePivot(__result.Components.OfType<ConnectorComponent>().Single(),state.Extension);
        }catch(Exception e){Log.Write($"Dock restore deferred · {e.Message}");}
    }

    internal static void Publish(Entity serverBlock,DockVisual dock)
    {
        var state=dock.Landing.Save(DockSave.Capture(dock.Drive,dock.Setpoint,dock.ReturnHome));
        if(snapshots.TryGetValue(serverBlock,out var last) && last.State==state)return;
        if(state.Valid(dock.Drive.Telescoping,!dock.HasHatch))snapshots.AddOrUpdate(serverBlock,new(dock.Index,state));
    }

    internal static void ResetIncomplete(Entity entity,int index)
    {
        var slide=DockVisual.HasTravel(index);
        snapshots.AddOrUpdate(entity,new(index,DockSave.Capture(new DockMotion(slide,index==DockVisual.Small),DockVisual.TravelLimit(index),false)));
    }

    internal static bool Read(Entity entity,out Copy? copy)=>snapshots.TryGetValue(entity,out copy);

    internal static bool TryTake(Scene scene,out Entity? entity)
    {
        entity=null;
        return incoming.TryGetValue(scene,out var queue) && queue.TryDequeue(out entity);
    }
}

internal sealed partial class Instruments
{
    sealed class Restore(Entity server,DockPersistence.Copy copy)
    {
        internal readonly Entity Server=server;
        internal readonly DockPersistence.Copy Copy=copy;
        internal Entity? Client;
        internal DockCollider? Shape;
        internal long Retry;
        internal bool Reported;
    }
    const int RestoreBudget=4;
    readonly Queue<Restore> waitingForServer=new(),waitingForClient=new();
    readonly HashSet<Entity> restoring=new();

    // Invoked on the server scene thread under Hooks.Gate, even when there
    // have been no terminal selections or commands in this session.
    void RestoreServer(Session server)
    {
        while(DockPersistence.TryTake(server.Scene,out var entity))
            if(entity!=null && DockPersistence.Read(entity,out var saved) && saved!=null && restoring.Add(entity))
                waitingForServer.Enqueue(new(entity,saved));
        if(waitingForServer.Count==0)return;
        var pairs=server.SessionComponents.Components.OfType<IInProcessReplicationPairingProvider>().FirstOrDefault();
        long now=Environment.TickCount64;
        int remaining=Math.Min(RestoreBudget,waitingForServer.Count);
        while(remaining-->0){
            var item=waitingForServer.Dequeue();
            var source=item.Server;
            if(source.Scene!=server.Scene || !server.Scene.IsEntityAlive(source.DEntity)){
                restoring.Remove(source);
                continue;
            }
            if(now<item.Retry){waitingForServer.Enqueue(item);continue;}
            item.Retry=now+100;
            try{
                var block=source.TryGet<CubeBlockComponent>();
                if(block==null || !Valid(server,block))continue;
                if(block.BuildProgress<1 || DockVisual.Identify(block)!=item.Copy.Variant){
                    restoring.Remove(source);
                    if(block.BuildProgress<1)DockPersistence.ResetIncomplete(source,item.Copy.Variant);
                    continue;
                }
                var state=item.Copy.State;
                var pose=new DockPose(state.Extension,state.Closed);
                if(pose!=default){
                    if(block.Grid.Entity.TryGet<GridPhysicsComponent>()==null)continue;
                    if(item.Shape is not {Alive:true})
                        item.Shape=DockCollider.Mount(server,block,item.Copy.Variant,item.Copy.Variant==DockVisual.Small?null:Rig(DockVisual.RigIndex(item.Copy.Variant)));
                    // Recreate an already accepted pose. Subsequent motion
                    // goes through the normal obstruction and power checks.
                    if(!item.Shape.Move(pose,false))continue;
                }
                item.Client=pairs?.GetPairedObject(source);
            }catch(NoMatchingLocalPairingException){item.Retry=now+300;}
            catch(DockCollider.PendingMountException){}
            catch(Exception e){
                if(!item.Reported)Log.Write($"Dock restore waiting · {e}");
                item.Reported=true;
                item.Retry=now+1000;
            }
            finally{
                if(restoring.Contains(source))
                    (item.Client==null?waitingForServer:waitingForClient).Enqueue(item);
            }
        }
    }

    // Only inspect the replicated entity on its owning client scene thread.
    void RestoreClient()
    {
        int remaining=Math.Min(RestoreBudget,waitingForClient.Count);
        while(remaining-->0){
            var item=waitingForClient.Dequeue();
            if(item.Client is not {} client || client.Scene!=Session.Scene || !Session.Scene.IsEntityAlive(client.DEntity) ||
                client.TryGet<CubeBlockComponent>() is not {} block || !Valid(block) || block.BuildProgress<1 ||
                DockVisual.Identify(block)!=item.Copy.Variant){
                item.Client=null;
                waitingForServer.Enqueue(item);
                continue;
            }
            var dock=docks.Find(d=>ReferenceEquals(d.Block,block));
            if(dock==null)docks.Add(dock=new DockVisual(block,item.Copy.Variant));
            var state=item.Copy.State;
            dock.Drive.Restore(state);
            dock.Landing.Restore(state);
            dock.Setpoint=state.Setpoint;
            dock.ReturnHome=state.ReturnHome;
            dock.ServerEntity=item.Server;
            dock.Paired=true;
            dock.ServerShape=item.Shape;
            restoring.Remove(item.Server);
            Log.Write($"Restored dock {dock.Index} · extension {state.Extension:F3} m · closed {state.Closed:P1}");
        }
    }
}
