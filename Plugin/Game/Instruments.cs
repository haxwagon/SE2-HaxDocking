using System.Runtime.InteropServices;
using Keen.Game2.Client.GameSystems.CameraSystems;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Game.Utils;
using Keen.VRage.Core.Render;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using SE2Core;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using V=Keen.VRage.Library.Mathematics.Vector3D;

namespace HaxMechanical.Game;

internal sealed partial class Instruments(Session session):IDisposable
{
    internal Session Session { get; }=session;
    internal bool Leaving;
    MeshBuilder? mesh;
    readonly WeakComponentReference<CubeBlockComponent> portRef=new();
    CubeBlockComponent? connector {get=>portRef.Component; set=>portRef.Component=value;}
    string status="";
    long expires;
    static readonly string[] Bindings=["release","connector"];
    const string Letters="XC";
    readonly int[] keys=Bindings.Select((id,i)=>PluginKeys.GetVirtualKey(id,"Keyboard::"+Letters[i])).ToArray();
    int held;
    readonly int modelKey=PluginKeys.GetVirtualKey("model","Keyboard::G");
    readonly int pinKey=PluginKeys.GetVirtualKey("pin","Keyboard::P");
    readonly int playKey=PluginKeys.GetVirtualKey("play","Keyboard::O");
    bool incomplete;
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);

    static Vector3D Local(WorldTransform pose,V point)=>WorldTransform.Transform(point,pose);
    internal static bool Alive(Session session,Component? component)=>component?.Entity is { } entity &&
        ReferenceEquals(entity.Scene,session.Scene) && session.Scene.IsEntityAlive(entity.DEntity);
    internal static bool Valid(Session session,CubeBlockComponent? block)=>block!=null &&
        Alive(session,block) && !block.IsDestroyed && Alive(session,block.Grid) && !block.Grid.GridClosing;
    bool Valid(CubeBlockComponent? block)=>Valid(Session,block);
    static Vector3D Position(CubeBlockComponent b)=>b.Data.GetWorldTransform().Position;
    static readonly ColorSRGB White=new(255,252,211), Cyan=new(77,229,255);

    // Use the exact block intersection in each grid's local coordinates.
    // A short selection ray prevents choosing a distant grid across the scene.
    CubeBlockComponent? Aim(WorldTransform view)
    {
        incomplete=false;
        var end=Local(view,new(0,0,-12));
        CubeBlockComponent? best=null;
        double nearest=1.001;
        int count=0;
        foreach(var entity in Session.GetEntitiesOfType<CubeGridComponent>())
        {
            if(++count>128){incomplete=true;return null;}
            var grid=entity.TryGet<CubeGridComponent>();
            if(grid==null || grid.GridClosing)continue;
            MatrixD transform=grid.Data.GetWorldTransform();
            var inverse=MatrixD.Invert(transform);
            var a=(Vector3)Vector3D.Transform(view.Position,inverse);
            var b=(Vector3)Vector3D.Transform(end,inverse);
            if(grid.TryGetClosestIntersectedBlock(a,b,out var t,out var block).HasValue &&
                t>=0 && t<nearest && Valid(block)) {nearest=t;best=block;}
        }
        return best;
    }

    void Notice(string text)
    {
        status=text; expires=Environment.TickCount64+4200;
        Log.Write(text);
    }

    void Input(WorldTransform view)
    {
        GetWindowThreadProcessId(GetForegroundWindow(),out var pid);
        if(pid!=Environment.ProcessId){held=-1;return;}
        if(GetAsyncKeyState(0xA4)>=0){held=0;return;} // Left Alt
        int down=0;
        if(GetAsyncKeyState(modelKey)<0)down|=1<<14;
        if(GetAsyncKeyState(pinKey)<0)down|=1<<15;
        if(GetAsyncKeyState(playKey)<0)down|=1<<16;
        for(int i=0;i<keys.Length;i++)if(GetAsyncKeyState(keys[i])<0)down|=1<<i;
        var pressed=down&~held;held=down;
        // Filter the rising edge only. Releasing a modifier while a key is held
        // must not trigger the corresponding action in another active plugin.
        int previewModifiers=(GetAsyncKeyState(0x10)<0?1:0)|(GetAsyncKeyState(0x11)<0?2:0);
        if(previewModifiers!=1)pressed&=~((1<<15)|(1<<16)|1);
        if(pressed==0)return;
        bool Hit(int i)=>(pressed&(1<<i))!=0;
        if(Hit(14))NextModel(GetAsyncKeyState(0x10)<0?-1:1);
        if(Hit(15) && model!=null){pinned=pinned.HasValue?null:view;Notice(pinned.HasValue?"Preview pinned · no collision":"Preview follows camera");}
        if(Hit(16) && model!=null)model.Toggle();
        if(Hit(0))
        {
            connector=null;
            model=null;pinned=null;modelIndex=-1;
            Notice("HaxMechanical · cleared");return;
        }
        if(Hit(1)){
            connector=Aim(view);
            ConveyorSurvey.Select(connector);
            Notice(connector==null?"No block selected":"Inspect connector");
        }
        if(incomplete){Notice("Selection unavailable · survey exceeds 128 grids");incomplete=false;}
    }

    void DrawConnector(CubeBlockComponent block)
    {
        var port=block.Entity.Components.OfType<ConnectorComponent>().FirstOrDefault();
        var other=port?.ConnectedEntity?.Components.OfType<ConnectorComponent>().FirstOrDefault();
        if(!Alive(Session,other))other=null;
        var locked=port?.IsConnected==true && other?.IsConnected==true && other.ConnectedEntity==block.Entity;
        if(!locked)ConveyorSurvey.Clear();
        var position=port?.WorldSpacePivotTransform.Position??Position(block);
        var summary=port==null?"Select a connector":locked?$"Locked · {ConveyorSurvey.Status} · seal unverified":
            port.IsConnected?"Partner unverified":"Unlocked";
        mesh!.AddText(position,summary,locked?Cyan:new ColorSRGB(255,184,70),.65f);
    }

    internal void Draw(CameraComponent camera,IDebugDraw renderer)
    {
        var view=camera.Data.GetWorldTransform();
        if(!Valid(connector))connector=null;
        UpdateDocks(view);
        Input(view);
        if(connector==null)ConveyorSurvey.Clear();
        bool feedback=Environment.TickCount64<expires;
        if(model==null && connector==null && !feedback && selected==null)
        {
            mesh?.Dispose();mesh=null;return;
        }
        mesh??=renderer.MeshBuilderFactory.CreateMeshBuilder(MeshBuilder.Type.UI3D,0,4096,"HaxMechanical");
        mesh.SetPrimitiveOffset(view.Position);
        mesh.UpdateEntityTransform(new WorldTransform(view.Position));
        if(feedback)mesh.AddText(Local(view,new(0,-.34,-1)),status,White,.75f);
        if(connector!=null)DrawConnector(connector);
        DockReadout(view);
        if(model!=null)DrawModel(view);
        mesh.Commit();
    }

    internal void ReleaseRender(Keen.Game2.Client.WorldObjects.CubeGrids.GridRenderComponent? grid,
        Keen.Game2.Client.WorldObjects.CubeBlocks.Render.BlockRenderComponent? block)
    {
        foreach(var dock in docks)if(dock.Uses(grid,block))dock.RetireRender();
    }

    public void Dispose()
    {
        foreach(var dock in docks){
            if(Leaving || Session.IsUnloading)dock.RetireRender();
            else dock.Dispose();
        }
        docks.Clear();
        selected=null;
        ConveyorSurvey.Clear();
        portRef.Dispose();
        var old=mesh;mesh=null;old?.Dispose();
    }
}
