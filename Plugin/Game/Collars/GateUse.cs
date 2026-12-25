using Keen.Game2.Client.GameSystems.Interaction;
using Keen.Game2.Client.UI.HUD.Interaction;
using Keen.Game2.Client.UI.InGame;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.DCS.Components;
using Keen.VRage.Core.Game.Utils;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.Game2.Simulation.Utils;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using SE2Core;
using Keen.VRage.Input;

namespace HaxCollars.Game;

[FeatureDeclarations]
internal static class GateUse
{
    static Feature use=null!;
    static volatile GateAction? focus;
    internal static int Highlight(Entity block)=>focus is {} a&&a.Entity==block?a.Side:0;
    internal sealed record Press(Entity Target,int Side,long Sent){
        internal volatile string? Status;
    }
    internal static void Refresh()=>focus?.RefreshHint();
    internal static Press? Pending;
    internal static int Sign(string? name)=>name switch{"TransferFront"=>-1,"TransferRear"=>1,"ParkLockA"=>-2,"ParkLockB"=>2,"ResumeSpinA"=>-3,"ResumeSpinB"=>3,
        _=>0};
    public static void Declare()=>use=Feature.Define("Collar door interaction",f=>{
        PortCollider.DefinePicking(f);
        f.Postfix(typeof(InteractorEntityComponent),"TryCreateUseAction",typeof(GateUse),nameof(Replace));
    });
    static void Replace(ref UseAction? __result){
        try{
            if(__result is UseTerminalAction src&&Sign(src.ModelDummy.Name)!=0&&
               PortHooks.active.TryGetValue(src.Entity,out var p)&&Sessions.Server!=null)
                __result=new GateAction(src,p);
        }catch(Exception ex){Feature.HookFailed(typeof(GateUse),nameof(Replace),ex);}
    }
    sealed class GateAction(UseTerminalAction source,Port port)
        :UseTerminalAction(source.ModelDummy,source.Entity,source.Interactor,source.Definition)
    {
        internal int Side=>Sign(ModelDummy.Name);
        Press? last;
        string Title=>Math.Abs(Side) switch {
            2=>"Lock",3=>"Spin",_=>Side<0?"Front transfer":"Rear transfer"
        };
        string Prompt=>Math.Abs(Side) switch {
            2=>port.Ready?"Aligned and locked at 0°":"F · Align and lock at 0°",
            3=>port.Fraction!=TransferPose.Shut?"Close the collar gates first":port.Ready?"F · Resume spin":"Align and lock first",
            _=>port.Fraction.At(Side)!=0?"F · Close gates":!port.Walk&&port.Fraction!=TransferPose.Shut?"Close opposite gates first":
                port.Ready?"F · Open gates":"Use LOCK to align and lock"
        };
        public override IDisposable OnHover(){
            var hint=Entity.GetSession<InGameUI>().CreateInteractionHint("",out _hint);
            SetHintTarget(_hint);
            PopulateHint(_hint);
            focus=this;
            return new Disposable(()=>{if(focus==this)focus=null;_hint=null;hint?.Dispose();});
        }
        protected override void PopulateHint(InteractionHintScreenViewModel hint){
            base.PopulateHint(hint);
            hint.Title=Title;
            hint.Text=Prompt;
        }
        internal void RefreshHint(){
            if(_hint==null)return;
            var text=last?.Status is {} status&&Environment.TickCount64-last.Sent<4000?status:Prompt;
            if(_hint.Text!=text)_hint.Text=text;
        }
        public override InputContext PrepareContext(){
            var c=new InputContext(_definition.InputContextDefinition);
            c.SetHandler<bool>(_definition.InteractPrimary,(pressed,_)=>{if(pressed)InteractPrimaryStart();},ControlActivationFlags.Start);
            c.SetHandler<bool>(_definition.InteractSecondary,(pressed,_)=>{if(pressed)InteractSecondaryStart();},ControlActivationFlags.Start);
            return c;
        }
        public override void InteractPrimaryStart()=>use.Run(()=>{
            if(port.Server is not {} target){Log.Write("Collar F · waiting for paired block");return;}
            last=new(target,Side,Environment.TickCount64){Status="Checking collar…"};
            if(focus is {} current&&current.Entity==Entity)current.last=last;
            Interlocked.Exchange(ref Pending,last);
            Log.Write($"Collar F · {ModelDummy.Name}");
        });
        public override void InteractSecondaryStart()=>OpenTerminal(Definition.PrimaryScreen);
    }
}
