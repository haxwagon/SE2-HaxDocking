using Keen.Game2.Simulation;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.ResourceDistribution.Conveyors;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Conveyors;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.GameSystems.GameTimes;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Game.Utils;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Mathematics;
using SE2Core;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;

namespace HaxMechanical.Game;

// Read-only diagnostic. Never use this spatial comparison to authorize a transaction.
internal static class ConveyorSurvey
{
    sealed record Target(WeakReference<Session> World,Guid Definition,Vector3D Point,long Requested);
    sealed record Result(Target Target,string Text);
    static volatile Target? target;
    static volatile Result? result;

    public static void Clear(){target=null;result=null;}
    public static void Select(CubeBlockComponent? block)
    {
        Clear();
        if(block==null || Sessions.Server is not { } server)return;
        target=new(new(server),block.Definition.Guid,block.Data.GetWorldTransform().Position,Environment.TickCount64);
    }
    public static string Status
    {
        get
        {
            var query=target;
            if(query==null || Environment.TickCount64-query.Requested>5000)return "Alt+C to sample conveyor";
            if(result is not { } reading || !ReferenceEquals(reading.Target,query))return "Checking conveyor";
            return $"Sample {(Environment.TickCount64-query.Requested)/1000d:F1} s ago · {reading.Text}";
        }
    }
    internal static void Tick(Scene __instance)
    {
        try { TickCore(__instance); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(ConveyorSurvey), nameof(Tick), failure); }
    }

    internal static void TickCore(Scene __instance)
    {
        var query=target;
        if(query==null || ReferenceEquals(result?.Target,query) || !query.World.TryGetTarget(out var server) ||
            Sessions.Server!=server || server.Scene!=__instance || server.IsUnloading ||
            !__instance.IsCurrentThreadDCS() || server.TryGet<ILoadingPhase>()?.SyncLoading==true ||
            server.Get<IGameTime>().DeltaTime!=UpdateTime.TIME_PER_FRAME)return;
        var text=Environment.TickCount64-query.Requested>1000?"Sample expired":Observe(server,query);
        if(ReferenceEquals(target,query)){result=new(query,text);Log.Write("Connector sample · "+text);}
    }

    internal sealed record Anchor(Guid Definition, Vector3D Position);
    internal static CubeBlockComponent? Find(Session server,Anchor point)
    {
        CubeBlockComponent? candidate=null;
        int hits=0,visited=0;
        foreach(var entity in server.GetEntitiesOfType<CubeGridComponent>())
        {
            if(++visited>128)return null;
            var grid=entity.TryGet<CubeGridComponent>();
            if(grid==null || grid.GridClosing)continue;
            MatrixD transform=grid.Data.GetWorldTransform();
            var p=(Vector3)Vector3D.Transform(point.Position,MatrixD.Invert(transform));
            // Probe the block centre along all three local axes, then verify
            // definition and centre independently. Reject ambiguous overlaps.
            foreach(var axis in new[]{Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ})
            {
                if(!grid.TryGetClosestIntersectedBlock(p-axis*.12f,p+axis*.12f,out _,out var block).HasValue ||
                    block==null || block.IsDestroyed || block.Definition.Guid!=point.Definition ||
                    (block.Data.GetWorldTransform().Position-point.Position).Length()>.05)continue;
                candidate=block;hits++;break;
            }
        }
        return hits==1?candidate:null;
    }

    static string Observe(Session server,Target query)
    {
        var selected=Find(server,new(query.Definition,query.Point));
        if(selected==null || !Instruments.Valid(server,selected))return "No unique server match";
        var matches=selected.Entity.Components.OfType<ConnectorComponent>().Take(2).ToArray();
        if(matches.Length!=1)return "Not a unique connector";
        var first=matches[0];
        if(!Instruments.Alive(server,first))return "No server match";
        var peers=first.ConnectedEntity?.Components.OfType<ConnectorComponent>().Take(2).ToArray();
        if(!first.IsConnected || peers is not { Length:1 })return "No unique locked partner";
        var second=peers[0];
        if(!Instruments.Alive(server,second) ||
            !second.IsConnected || second.ConnectedEntity!=first.Entity)return "No reciprocal server lock";
        ConveyorSystemComponent? SystemOf(ConnectorComponent port)
        {
            var links=port.Entity.Components.OfType<MechanicalConveyorComponent>().Where(x=>x.IsConnected).Take(2).ToArray();
            if(links.Length!=1 || !Instruments.Alive(server,links[0]) ||
               !Instruments.Alive(server,links[0].Conveyor))return null;
            var block=port.Entity.Components.OfType<CubeBlockComponent>().FirstOrDefault();
            if(block==null || !Instruments.Valid(server,block))return null;
            var networks=block.Grid.Entity.Components.OfType<ConveyorSystemComponent>().Take(2).ToArray();
            return networks.Length==1?networks[0]:null;
        }
        var a=SystemOf(first);
        var b=SystemOf(second);
        if(a==null || b==null || a==b || !Instruments.Alive(server,a) || !Instruments.Alive(server,b))
            return "Mechanical conveyor link unconfirmed";
        return ConveyorSystemComponent.AreSystemsConnected(a,b)
            ?"Networks linked · item access untested":"Conveyor networks separate";
    }
}
