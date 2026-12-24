using System.Reflection;
using Keen.VRage.Core.Game.Systems;
using Keen.Game2.Client.WorldObjects.CubeGrids;

using Keen.Game2.Client.GameSystems.CameraSystems;
using Keen.Game2.Client.GameSystems.GPS;
using Keen.VRage.Core.Render;
using Keen.VRage.DCS.Scenes;
using SE2Core;
using Keen.Game2.Client.WorldObjects.CubeBlocks.Render;

namespace HaxMechanical.Game;

// Keep UI commands, physics steps and render poses serialized.
[FeatureDeclarations]
internal static class Hooks
{
    static Feature display=null!;
    static FieldInfo? camera,draw;
    static readonly object Gate = new();
    internal static FieldInfo? DockRenderer;
    static Instruments? current;
    static bool fired;

    // Explicit children must leave the render queue before the engine removes a grid root.
    static void BeforeUnload(Session __instance)
    {
        try { BeforeUnloadCore(__instance); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(Hooks), nameof(BeforeUnload), failure); }
    }

    static void BeforeUnloadCore(Session __instance)
    {
        // Dispose cancels the lifetime before the first root leaves the scene.
        if(!__instance.IsUnloading)return;
        lock(Gate){
            if(current==null || current.Session!=__instance)return;
            var old=current;
            current=null;
            old.Leaving=true;
            old.Dispose();
        }
    }
    static void BeforeGridRemoval(GridRenderComponent __instance)
    {
        try { BeforeGridRemovalCore(__instance); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(Hooks), nameof(BeforeGridRemoval), failure); }
    }

    static void BeforeGridRemovalCore(GridRenderComponent __instance)
    {
        lock(Gate){TravelPanel.Retire(__instance);current?.ReleaseRender(__instance,null);}
    }
    static void BeforeBlockRemoval(BlockRenderComponent __instance)
    {
        try { BeforeBlockRemovalCore(__instance); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(Hooks), nameof(BeforeBlockRemoval), failure); }
    }

    static void BeforeBlockRemovalCore(BlockRenderComponent __instance)
    {
        lock(Gate){TravelPanel.Retire(__instance);current?.ReleaseRender(null,__instance);}
    }

    public static void Declare()
    {
        display=Feature.Define("HaxMechanical instruments",f=>{
            TravelPanel.Define(f);
            f.Prefix(typeof(Session),nameof(Session.RemoveEntityFromScene),typeof(Hooks),nameof(BeforeUnload),
                args:[typeof(Keen.VRage.DCS.Components.Entity)]);
            f.Prefix(typeof(GridRenderComponent),"OnBeforeRemovedFromScene",typeof(Hooks),nameof(BeforeGridRemoval),args:Type.EmptyTypes);
            f.Prefix(typeof(BlockRenderComponent),"Destroy",typeof(Hooks),nameof(BeforeBlockRemoval),args:Type.EmptyTypes);

            var type=typeof(GPSMarkerRenderSessionComponent);
            camera=f.NeedField(type,"_cameraComponent");
            draw=f.NeedField(type,"_debugDraw");
            f.Postfix(typeof(GPSMarkerRenderSessionComponent),"DrawHUDMarkers",typeof(Hooks),nameof(Render));
        });
        DockRenderer=Bind.Field(typeof(BlockRenderComponent),"_renderer",out _);
        DockTerminal.Declare(display);
        var collision=Feature.Define("Moving dock collision and pivot",f=>{
            DockCollider.Define(f);
            f.Postfix(typeof(Scene),"Tick",typeof(Hooks),nameof(PhysicsStep),args:[typeof(bool)]);
        },display);
        Feature.Define("Dock world persistence",DockPersistence.Define,collision);
        Feature.Define("Dock terrain parking",TerrainLatch.Define,collision);
        Feature.Define("Dock interaction occlusion",DockCollider.DefineOcclusion,display);
        Feature.Define("Server conveyor inspection",f=>
            f.Postfix(typeof(Scene),"Tick",typeof(ConveyorSurvey),nameof(ConveyorSurvey.Tick),args:[typeof(bool)]),display);
    }

    static void PhysicsStep(Scene __instance)
    {
        try { PhysicsStepCore(__instance); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(Hooks), nameof(PhysicsStep), failure); }
    }

    static void PhysicsStepCore(Scene __instance)
    {
        if(!__instance.IsCurrentThreadDCS() || Sessions.Client is not {} client || client.IsUnloading ||
            Sessions.Server is not {} server || server.IsUnloading)return;
        lock(Gate){
            if(__instance!=client.Scene && __instance!=server.Scene)return;
            current??=new Instruments(client);
            if(current.Session!=client)return;
            if(__instance==client.Scene)current.ClientStep();
            else if(__instance==server.Scene)current.ServerStep(server);
        }
    }

    internal static void Travel(Keen.Game2.Simulation.WorldObjects.CubeBlocks.CubeBlockComponent block,int sign)
    {
        lock(Gate)if(current!=null&&current.Session==Sessions.Client)current.QueueTravel(block,sign);
    }
    internal static bool Hatch(Keen.Game2.Simulation.WorldObjects.CubeBlocks.CubeBlockComponent block,bool toggle)
    {
        lock(Gate)return current!=null && current.Session==Sessions.Client && current.Hatch(block,toggle);
    }

    internal static void UpdateTerminal(Scene scene)
    {
        if((DockTerminal.Active==null && !BlockSection.Inspecting) || Sessions.Client?.Scene!=scene || !scene.IsCurrentThreadDCS())return;
        lock(Gate)
        {
            if(current?.Session==Sessions.Client && current!=null && !current.Session.IsUnloading)
                current.ReadTerminal();
        }
    }

    public static void Tick()
    {
        BlockContent.Check();
        lock(Gate)
        if(current!=null && (display==null || !display.On || current.Session!=Sessions.Client || Sessions.Server==null))
        {
            var old=current;
            current=null;
            try { old.Dispose(); }
            catch(Exception e){Log.Write($"Display cleanup failed: {e.Message}");}
        }
    }

    private static void Render(GPSMarkerRenderSessionComponent __instance)
    {
        try { RenderCore(__instance); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(Hooks), nameof(Render), failure); }
    }

    private static void RenderCore(GPSMarkerRenderSessionComponent __instance)
    {
        lock(Gate) Draw(__instance);
    }

    private static void Draw(GPSMarkerRenderSessionComponent __instance)
    {
        var client=Sessions.Client;
        if(client==null || client.IsUnloading || Sessions.Server==null || !ReferenceEquals(client.SessionComponents,__instance.Entity)
           || camera?.GetValue(__instance) is not CameraComponent view
           || !Instruments.Alive(client,view)
           || draw?.GetValue(__instance) is not IDebugDraw renderer) return;
        if(!fired){Log.Write("Dock controls ready.");fired=true;}
        if(current?.Session!=client)
        {
            current?.Dispose();
            current=new Instruments(client);
        }
        current.Draw(view,renderer);
    }
}
