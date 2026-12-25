using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Hax.Docking;
using Keen.Game2.Client.UI.TerminalScreen;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using SE2Core;

namespace HaxMechanical.Game;

internal enum DockAction { Apply, Extend, Retract, Stop, Hatch, Open, Close, Reverse, Configure, Reset,
    Lock, Unlock, ConnectorOnly, Manual, Automatic }
internal sealed record DockRequest(DockAction Action,double Target,double Speed,double Min,double Max);
internal sealed record DockStatus(string Text, DockRequest? Settings, double Position=0, double Velocity=0, bool Closing=false, bool Locked=false, double Closed=0,
    LandingMode Mode=0,bool Anchored=false,string LandingText="",bool Cycling=false){
    internal int HatchMode=>Cycling?(Closing?2:0):Closed==1?2:Closed==0?0:1;
    internal int TravelMode=>Velocity>0?0:Velocity<0?2:1;
}

// Only the client scene consumes commands. The UI holds an identity token and
// updates its display from immutable snapshots, never the live drive.
internal sealed class DockTerminal(CubeBlockComponent block)
{
    internal readonly CubeBlockComponent Block=block;
    internal Keen.VRage.Multiplayer.SecureIds.EntityId? SecureId;
    internal DockRequest? Request;
    internal volatile DockStatus Status=new("Reading dock…",null);
    internal long AlertUntil;
    internal static DockTerminal? Active;
    static FieldInfo? header,headerKey;
    static PropertyInfo? screens;
    static Feature terminal=null!;

    internal static void Declare(Feature display)
    {
        terminal=Feature.Define("Docking terminal", f=>{
            header=f.NeedField(typeof(TerminalSubScreen),"<LocalizedHeader>k__BackingField");
            headerKey=f.NeedField(typeof(TerminalSubScreen),"_header");
            screens=f.NeedProperty(typeof(TerminalScreenViewModel),"SubScreens");
            f.Postfix(typeof(TerminalScreenViewModel),".ctor",typeof(DockTerminal),nameof(AddTab),allOverloads:true);
            f.Postfix(typeof(Scene),"Tick",typeof(DockTerminal),nameof(Tick),args:[typeof(bool)]);
        },display);
    }

    static void Tick(Scene __instance)
    {
        try { TickCore(__instance); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(DockTerminal), nameof(Tick), failure); }
    }

    static void TickCore(Scene __instance)=>Hooks.UpdateTerminal(__instance);

    static void AddTab(TerminalScreenViewModel __instance)
    {
        try { AddTabCore(__instance); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(DockTerminal), nameof(AddTab), failure); }
    }

    static void AddTabCore(TerminalScreenViewModel __instance)
    {
        var vm=__instance;
        var grid=vm.SubScreens.FirstOrDefault(t=>t.Id.Value=="Grid/ControlPanel");
        var block=vm.Interacted?.TryGet<CubeBlockComponent>();
        if(grid==null || block==null || DockVisual.Identify(block)<0 ||
            vm.SubScreens.Any(t=>t.Id.Value=="Grid/HaxMechanical"))return;
        var link=new DockTerminal(block);
        if(headerKey?.GetValue(grid) is not Keen.VRage.Library.Localization.LocKey key)return;
        var tab=new TerminalSubScreen(grid.Category,new TerminalScreenId("Grid/HaxMechanical"),key,true,
            null,_=>link.CreateView(vm));
        header!.SetValue(tab,"Docking");
        screens!.SetValue(vm,vm.SubScreens.Append(tab).ToArray());
    }

    object CreateView(TerminalScreenViewModel vm)
    {
        Control? panel=null;
        terminal.Run(()=>panel=Build(vm));
        return panel ?? new TextBlock { Text="Dock controls unavailable" };
    }

    Control Build(TerminalScreenViewModel vm)
    {
        var cyan=Brush.Parse("#83E7F5");
        var light=Brush.Parse("#E8F6FF");

        TextBlock Label(string text,int size=17)=>new(){ Text=text,FontSize=size,Foreground=light };
        var body=new StackPanel {Spacing=15,MaxWidth=740,Margin=new Thickness(32),HorizontalAlignment=HorizontalAlignment.Stretch};
        var title=Label("DOCKING",22); title.Foreground=cyan;
        var live=Label(Status.Text);
        body.Children.Add(title);
        body.Children.Add(live);
        var settings=new StackPanel {Spacing=12};
        body.Children.Add(settings);
        var actions=new WrapPanel();
        var driveButtons=new StackPanel{Spacing=5};
        settings.Children.Add(driveButtons);
        var speed=new Adjuster("Velocity",.01,TelescopingArm.MaxSpeed,.01,"m/s");
        double stroke=DockVisual.Identify(Block)==DockVisual.Small?SmallDock.MaxStroke:TelescopingArm.MaxStroke;
        var target=new Adjuster("Target extension",0,stroke,.05,"m");
        var lower=new Adjuster("Minimum length",0,stroke,.05,"m");
        var upper=new Adjuster("Maximum length",0,stroke,.05,"m");
        foreach(var range in new[]{target,speed,lower,upper}) settings.Children.Add(range.View);
        body.Children.Add(actions);
        body.Children.Add(Label("Travel while locked moves the attached grids.",15));
        bool loaded=false;
        void Button(Panel host,string caption,DockAction action)=>
            host.Children.Add(BlockSection.Command(caption,()=>terminal.Run(()=>Send(action))));
        void Send(DockAction action){
            if(!loaded||Volatile.Read(ref Active)!=this||vm.Interacted==null)return;
            Interlocked.Exchange(ref Request,new DockRequest(action,target.Value,speed.Value,lower.Value,upper.Value));
            if(action==DockAction.Reset)loaded=false;
        }
        var travel=new BlockSection.Choice(driveButtons,"Travel",["Extend","Stop","Retract"],
            i=>Send(i==0?DockAction.Extend:i==1?DockAction.Stop:DockAction.Retract));
        Button(driveButtons,"Move to target",DockAction.Apply);
        var hatch=DockVisual.Identify(Block)==DockVisual.Small?null:new BlockSection.Choice(body,"Hatch",["Open","Hold","Close"],
            i=>Send(i==0?DockAction.Open:i==1?DockAction.Stop:DockAction.Close));
        Button(actions,"Reset",DockAction.Reset);
        settings.IsVisible=false;
        var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(125)};
        timer.Tick+=(_,_)=>terminal.Run(()=>{
            var snapshot=Status;
            live.Text=snapshot.Text;travel.Show(snapshot.TravelMode);hatch?.Show(snapshot.HatchMode);
            if(loaded || snapshot.Settings is not {} s || Volatile.Read(ref Request)!=null)return;
            loaded=true;
            settings.IsVisible=s.Max>0 || s.Speed>0;
            target.Set(s.Target);speed.Set(s.Speed);lower.Set(s.Min);upper.Set(s.Max);
        });
        body.AttachedToVisualTree+=(_,_)=>{Interlocked.Exchange(ref Active,this);timer.Start();};
        body.DetachedFromVisualTree+=(_,_)=>{
            timer.Stop();
            Interlocked.CompareExchange(ref Active,null,this);
            Interlocked.Exchange(ref Request,null);
        };
        return new ScrollViewer {Content=body};
    }

    // Draw the track explicitly, independent of the stock menu's fixed-size control themes.
    sealed class Adjuster
    {
        internal readonly StackPanel View=new(){Spacing=5};
        internal double Value {get; private set;}
        readonly Action<double> display;
        internal void Set(double number) {Value=number;display(number);}
        internal Adjuster(string label,double min,double max,double step,string units)
        {
            var caption=new TextBlock {Foreground=Brush.Parse("#DDF2FA"),FontSize=16};
            var fill=new Border {Background=Brush.Parse("#42ACC2"),HorizontalAlignment=HorizontalAlignment.Left};
            var bar=new Border {Height=18,Background=Brush.Parse("#193B4B"),
                HorizontalAlignment=HorizontalAlignment.Left,Child=fill};
            BlockSection.TerminalRow.Add(View,caption,bar);
            bar.SizeChanged+=(_,_)=>fill.Width=bar.Bounds.Width*Math.Clamp((Value-min)/(max-min),0,1);
            display=value=>{
                caption.Text=$"{label}    {value:0.00} {units}";
                fill.Width=bar.Bounds.Width*Math.Clamp((value-min)/(max-min),0,1);
            };
            void Slide(double x)=>Set(Math.Clamp(Math.Round((min+(max-min)*x/Math.Max(1,bar.Bounds.Width))/step)*step,min,max));
            bar.PointerPressed+=(_,e)=>{e.Handled=true; e.Pointer.Capture(bar); terminal.Run(()=>Slide(e.GetPosition(bar).X));};
            bar.PointerMoved+=(_,e)=>{if(e.Pointer.Captured==bar)terminal.Run(()=>Slide(e.GetPosition(bar).X));};
            bar.PointerReleased+=(_,e)=>{if(e.Pointer.Captured==bar)e.Pointer.Capture(null);};
        }
    }
}

internal sealed partial class Instruments
{
    internal void ReadTerminal()
    {
        if(Volatile.Read(ref DockTerminal.Active) is {} legacy)ReadTerminal(legacy);
        foreach(var link in BlockSection.Links())ReadTerminal(link);
    }
    void ReadTerminal(DockTerminal link)
    {
        var block=link.Block;
        var request=Interlocked.Exchange(ref link.Request,null);
        if(request==null && Environment.TickCount64<link.AlertUntil)return;
        void Alert(string text)
        {
            link.AlertUntil=Environment.TickCount64+1800;
            link.Status=new(text,null);
        }
        if(!Valid(block) || block.BuildProgress<1 || DockVisual.Identify(block)<0)
        {link.Status=new("Dock unavailable or incomplete.",null);return;}
        var dock=docks.Find(d=>ReferenceEquals(d.Block,block));
        if(dock==null)
        {

            docks.Add(dock=new DockVisual(block,DockVisual.Identify(block)));
        }
        if(link.SecureId!=null)dock.SecureId=link.SecureId;
        var rig=dock.Drive;
        bool locked=dock.Locked;
        if(request!=null && (Volatile.Read(ref DockTerminal.Active)==link || BlockSection.InspectingBlock(block)))
        {
            if(request.Action==DockAction.Reset)
            {
                if(!dock.Reset()){Alert("Unlock and finish hatch travel first.");return;}
                link.Status=new("Resetting…",null);return;
            }
            dock.ReturnHome=false;
            if(request.Action is DockAction.Lock or DockAction.Unlock or DockAction.ConnectorOnly or DockAction.Manual or DockAction.Automatic){
                if(DockVisual.IsConnector(dock.Index))dock.Landing.Send(request.Action);
            }
            else if(request.Action==DockAction.Stop)rig.Stop();
            else if(request.Action is DockAction.Hatch or DockAction.Open or DockAction.Close)
            {
                if(dock.Landing.Held){Alert("Release terrain lock first.");return;}
                if(!dock.HasHatch)return;
                if(!rig.SetHatch(request.Action==DockAction.Hatch?!rig.Closing:request.Action==DockAction.Close))
                {Alert("Stop the extension before operating the hatch.");return;}
            }
            else if(rig.Telescoping)
            {
                if(rig.Cycling){Alert("Stop the hatch before moving the dock.");return;}
                if(!(request.Min>=0 && request.Min<=request.Max && request.Max<=rig.Stroke))
                {Alert("Minimum length must be at or below maximum length.");return;}
                if(request.Min!=rig.Minimum||request.Max!=rig.Maximum)
                    rig.SetLimits(request.Min,request.Max);
                rig.SetSpeed(request.Speed);
                dock.Setpoint=Math.Clamp(request.Target,rig.Minimum,rig.Maximum);
                if(request.Action!=DockAction.Configure)
                    rig.Go(request.Action switch { DockAction.Extend=>rig.Maximum,DockAction.Retract=>rig.Minimum,
                        DockAction.Reverse=>rig.Velocity>0 || (!rig.Moving && rig.Position>rig.Minimum) ? rig.Minimum:rig.Maximum,
                        _=>dock.Setpoint },false);
            }
        }
        var velocity=locked?Math.Clamp(rig.Velocity,-DockMotion.LockedSpeed,DockMotion.LockedSpeed):rig.Velocity;
        var travel=rig.Telescoping?$"{rig.Position:F2} m   {velocity:+0.00;-0.00;0.00} m/s":"Fixed";
        string text=$"{dock.Family}    {travel}"+(dock.HasHatch?$"    Hatch {1-rig.Closed:P0} open":"")+(locked?"    Locked":"");
        if(dock.Fault!="")text+="    "+dock.Fault;
        link.Status=new(text,new(DockAction.Apply,dock.Setpoint,rig.Telescoping?rig.Speed:0,rig.Minimum,rig.Maximum),
            rig.Position,velocity,rig.Closing,locked,rig.Closed,dock.Landing.Mode,dock.Landing.Held,dock.Landing.Message,rig.Cycling);
    }
}
