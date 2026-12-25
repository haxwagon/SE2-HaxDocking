using Hax.Docking;
using Avalonia.Controls;
using Keen.Game2.Client.UI.Library.Controls.ContentControls;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Multiplayer.SecureIds;
using Keen.VRage.Multiplayer.Sessions;
using Keen.VRage.Library.Threading;
using SE2Core;

namespace HaxMechanical.Game;

internal sealed partial class BlockSection
{
    static bool Supports(Guid guid)=>DockVisual.Identify(guid)>=0;
    static void Define(Feature f)=>f.Postfix(typeof(Scene),"Tick",typeof(BlockSection),nameof(ClientTick),args:[typeof(bool)]);
    sealed class Selection(EntityId id,Guid guid,object lifetime)
    {
        public readonly object Lifetime=lifetime;
        public readonly EntityId Id=id;
        public readonly Guid Guid=guid;
        public volatile Entity? Resolved;
        public volatile DockTerminal? Link;
        public volatile string Message="Reading block…";
        public int Attempts;
        public long RetryAt;
    }
    static Selection[]? current;
    Selection[]? selection;
    static bool Current(Selection item)=>Volatile.Read(ref current)?.Contains(item)==true;
    internal static bool Inspecting=>Volatile.Read(ref current)!=null;
    internal static bool InspectingBlock(CubeBlockComponent block)=>Volatile.Read(ref current)?.Any(s=>s.Link?.Block==block)==true;
    internal static IEnumerable<DockTerminal> Links(){
        if(Volatile.Read(ref current) is {} items)
            foreach(var item in items)if(item.Link is {} link)yield return link;
    }
    Action? update;
    static async Keen.VRage.Library.Threading.Task Resolve(Session client,Selection item)
    {
        try{
            // VRage validates each async state machine separately. The replication
            // request's lifetime does not cover this static caller's continuation.
            await Keen.VRage.Library.Threading.Task.SetLifetime(item.Lifetime);
            var entity=await client.Get<IEntityReplication>().TryResolveReplicatedEntityAsync(item.Id,item.Lifetime);
            if(Current(item) && Sessions.Client==client){
                if(entity!=null)item.Resolved=entity;
                else if(item.Attempts<3)Interlocked.Exchange(ref item.RetryAt,Environment.TickCount64+300);
                else item.Message="Dock unavailable · reselect the block";
            }
        }catch(Exception e){
            if(!Current(item))return;
            item.Message="Dock lookup failed · reselect the block";
            Log.Write($"Dock selection {item.Guid} · {e}");
        }
    }
    static void ClientTick(Scene __instance)
    {
        try { ClientTickCore(__instance); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(BlockSection), nameof(ClientTick), failure); }
    }

    static void ClientTickCore(Scene __instance)
    {
        var items=Volatile.Read(ref current);
        var client=Sessions.Client;
        if(client==null || client.Scene!=__instance ||
            client.IsUnloading || !__instance.IsCurrentThreadDCS())return;
        if(items!=null)foreach(var item in items)Poll(client,__instance,item);
    }
    static void Poll(Session client,Scene __instance,Selection item)
    {
        if(item.Link!=null)return;
        if(item.Resolved==null && Environment.TickCount64>=Interlocked.Read(ref item.RetryAt)){
            Interlocked.Exchange(ref item.RetryAt,long.MaxValue);
            item.Attempts++;
            Resolve(client,item).SkipWait();
        }
        if(item.Resolved is not {} entity)return;
        if(entity.Scene!=__instance || !__instance.IsEntityAlive(entity.DEntity) ||
            entity.TryGet<CubeBlockComponent>() is not {} block || block.Definition.Guid!=item.Guid){
            item.Message="Dock unavailable";return;
        }
        var target=new DockTerminal(block){SecureId=item.Id};
        Log.Write($"Control Panel resolved dock {item.Guid}");
        item.Link=target;
    }
    void Disconnect()
    {
        if(selection is {} items){
            Interlocked.CompareExchange(ref current,null,items);
            foreach(var item in items)if(item.Link is {} link)Interlocked.Exchange(ref link.Request,null);
        }
        selection=null;update=null;groupReady=null;
    }
    void Refresh()=>update?.Invoke();

    Control Create((EntityId Id,Guid Guid)[] blocks)
    {
        var items=selection=blocks.Select(b=>new Selection(b.Id,b.Guid,screen.DataContext!)).ToArray();
        var body=new StackPanel{Spacing=7};
        var live=Label("Reading docks…",15);
        bool hasHatch=items.All(i=>DockVisual.Identify(i.Guid)!=DockVisual.Small);
        if(hasHatch)body.Children.Add(Label(items.Length==1?"Hatch":$"Hatches · {items.Length} docks",19));
        var doors=new StackPanel();
        body.Children.Add(doors);
        body.Children.Add(live);
        bool ready=false,loading=false;
        SliderControl? velocity=null,lower=null,upper=null,target=null;
        void Send(DockAction action,string? property=null)
        {
            if((!ready && action!=DockAction.Stop) || loading || !Matches() || Volatile.Read(ref current)!=items)return;
            foreach(var item in items){
                if(item.Link is not {} link)continue;
                var state=link.Status;
                if(state.Settings==null && action!=DockAction.Stop)continue;
                var settings=Volatile.Read(ref link.Request)??state.Settings??new DockRequest(action,0,0,0,0);
                double Value(string key,SliderControl? slider,double original)=>
                    property==key && slider!=null?slider.Value/100:original;
                var speed=property=="speed" && velocity!=null && velocity.Value!=0?Math.Abs(velocity.Value/100):settings.Speed;
                double min=Math.Min(Value("min",lower,settings.Min),settings.Max);
                double max=Math.Max(Value("max",upper,settings.Max),settings.Min);
                Interlocked.Exchange(ref link.Request,new DockRequest(action,Value("target",target,settings.Target),speed,min,max));
            }
        }
        groupReady=()=>ready&&items.All(i=>i.Link?.Status.Settings!=null);
        sendShared=code=>Send(code switch{1=>DockAction.Open,2=>DockAction.Stop,3=>DockAction.Close,7=>DockAction.Reverse,_=>DockAction.Stop});
        sharedState=()=>Common(items,x=>x.Link?.Status.HatchMode??-1);
        var hatch=hasHatch?new Choice(doors,"Hatch",["Open","Hold","Close"],i=>sendShared?.Invoke(i+1)):null;
        Choice? landingMode=null,locks=null,travel=null;
        var landing=Label("",15);
        if(items.All(i=>DockVisual.IsConnector(DockVisual.Identify(i.Guid)))){
            body.Children.Add(Label("Landing lock · connectors first",18));
            locks=new Choice(body,"Lock",["Lock","Unlock"],i=>Send(i==0?DockAction.Lock:DockAction.Unlock));
            landingMode=new Choice(body,"Landing",["Connector only","Terrain","Auto-lock"],
                i=>Send(i==0?DockAction.ConnectorOnly:i==1?DockAction.Manual:DockAction.Automatic));
            body.Children.Add(landing);
        }
        var piston=new StackPanel{Spacing=6};
        if(items.All(item=>DockVisual.HasTravel(DockVisual.Identify(item.Guid))))
        {
            body.Children.Add(piston);
            piston.Children.Add(Label("Piston",19));
            travel=new Choice(piston,"Travel",["Extend","Stop","Retract"],
                i=>Send(i==0?DockAction.Extend:i==1?DockAction.Stop:DockAction.Retract));
            piston.Children.Add(Command("Reverse",()=>Send(DockAction.Reverse)));
            SliderControl Slider(string title,int min,int max,Action<double>? changed)
            {
                string Caption(double value)=>$"{title}    {value/100:F2} "+(title=="Velocity"?"m/s":"m");
                var caption=Label(Caption(0));
                var slider=new SliderControl{Minimum=min,Maximum=max,Increment=1,Rounding=0,
                    TickFrequency=1,IsSnapToTickEnabled=true,Name="PART_Slider",FormatString="{0:0}",MinHeight=32};
                slider.ValueChanged+=(_,_)=>Guard(()=>{
                    caption.Text=Caption(slider.Value);
                    if(!loading && ready)changed?.Invoke(slider.Value);
                });
                TerminalRow.Add(piston,caption,slider);
                return slider;
            }
            const int limit=(int)(TelescopingArm.MaxSpeed*100);
            velocity=Slider("Velocity",-limit,limit,v=>Send(v>0?DockAction.Extend:v<0?DockAction.Retract:DockAction.Stop,"speed"));
            int range=(int)(100*items.Min(i=>DockVisual.TravelLimit(DockVisual.Identify(i.Guid))));
            lower=Slider("Minimum length",0,range,_=>Send(DockAction.Configure,"min"));
            upper=Slider("Maximum length",0,range,_=>Send(DockAction.Configure,"max"));
            target=Slider("Target position",0,range,_=>Send(DockAction.Configure,"target"));
            piston.Children.Add(Command("Move to target",()=>Send(DockAction.Apply)));
        }

        body.Children.Add(Command("Reset",()=>Send(DockAction.Reset)));
        body.Children.Add(Label("Retract while locked to pull the grids together. Stop travel before cycling a hatch.",14));
        double? lastVelocity=null;
        DockRequest? displayed=null;
        update=()=>{
            var states=items.Select(i=>i.Link?.Status).OfType<DockStatus>().ToArray();
            var available=states.Where(s=>s.Settings!=null).ToArray();
            var settings=available.FirstOrDefault()?.Settings;
            live.Text=items.Length==1?items[0].Link?.Status.Text??items[0].Message:
                $"{available.Length}/{items.Length} ready · {available.Count(s=>s.Velocity!=0)} moving · {available.Count(s=>s.Locked)} locked"+
                (available.Select(s=>s.Settings).Distinct().Count()>1?" · Mixed settings":"")+
                (states.FirstOrDefault(s=>s.Settings==null) is {} alert?" · "+alert.Text:"");
            if(settings==null || states.Length!=items.Length || states.Any(s=>s.Text=="Reading dock…")){
                ready=false;lastVelocity=null;piston.IsEnabled=doors.IsEnabled=false;
                return;
            }
            piston.IsEnabled=available.Length>0;
            string mode=available.Any(s=>s.Mode!=available[0].Mode)?"Mixed":available[0].Mode switch {
                LandingMode.Manual=>"Terrain enabled",LandingMode.Automatic=>"Auto-lock",_=>"Connector only"};
            landing.Text=items.Length==1 ? mode+(available[0].LandingText==""?"":" · "+available[0].LandingText):
                $"{mode} · {available.Count(s=>s.Anchored)} on terrain";
            doors.IsEnabled=true;
            hatch?.Show(sharedState?.Invoke()??-1);
            locks?.Show(Common(available,s=>s.Locked||s.Anchored?0:1));
            landingMode?.Show(Common(available,s=>(int)s.Mode));
            travel?.Show(Common(available,s=>s.TravelMode));
            var speed=available.All(s=>s.Velocity==available[0].Velocity)?available[0].Velocity:0;
            loading=true;
            try{
                if(!ready || items.All(i=>i.Link?.Request==null) &&
                   (displayed!=settings || lower!=null && Math.Abs(lower.Value-settings.Min*100)>.01 ||
                    upper!=null && Math.Abs(upper.Value-settings.Max*100)>.01)){
                    displayed=settings;
                    if(lower!=null)lower.Value=settings.Min*100;
                    if(upper!=null)upper.Value=settings.Max*100;
                    if(target!=null)target.Value=settings.Target*100;
                    ready=true;
                }
                if(velocity!=null && lastVelocity!=speed && items.All(i=>i.Link?.Request==null)){
                    velocity.Value=speed*100;
                    lastVelocity=speed;
                }
            } finally{loading=false;}
        };
        Interlocked.Exchange(ref current,items);
        return body;
    }
}
