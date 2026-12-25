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
using Keen.VRage.Render.Data;
using Keen.VRage.Library.Localization;
using Keen.VRage.Library.Utils;
using SE2Core;
using Keen.VRage.Input;

namespace HaxMechanical.Game;

[FeatureDeclarations]
internal static class DockUse
{
    static Feature use=null!;
    internal const string Front="SmallConveyor_Front_01";
    static volatile WeakReference<FaceAction>? face;
    internal static HighlightProperties? FaceHighlight(CubeBlockComponent block)
    {
        if(face==null || !face.TryGetTarget(out var action) || action.Entity!=block.Entity || !action.Active)return null;
        var effect=action.Definition.HighlightEffect;
        return effect==null ? new HighlightProperties(new ColorSRGB(100,225,255),0)
            : new HighlightProperties(effect.Color,effect.StrobePeriod);
    }
    // Inherit the stock inventory, control panel, deposit and hint behavior.
    sealed class FaceAction(UseConveyorAction src)
        :UseConveyorAction(src.ModelDummy,src.Entity,src.Interactor,src.Definition)
    {
        internal bool Active=>_hint!=null;
        public override IDisposable OnHover(){
            if(ModelDummy.Scale.Z>.2f)return base.OnHover();
            // The original block now renders the housing. Only highlight the
            // moving crown, while keeping the stock hint and input context.
            var lifetime=Entity.GetSession<InGameUI>().CreateInteractionHint("",out _hint);
            SetHintTarget(_hint);
            PopulateHint(_hint);
            face=new(this);
            return new Disposable(()=>{_hint=null;lifetime?.Dispose();});
        }
    }
    static volatile WeakReference<HatchAction>? hover;
    internal static HighlightProperties? Highlight(CubeBlockComponent block)
    {
        if(hover is not {} current || !current.TryGetTarget(out var action) ||
            action.Entity!=block.Entity || !action.Active)return null;
        var effect=action.Definition.HighlightEffect;
        return effect==null ? new HighlightProperties(new ColorSRGB(100,225,255),0)
            : new HighlightProperties(effect.Color,effect.StrobePeriod);
    }
    public static void Declare()=>use=Feature.Define("Dock hover actions",f=>
        f.Postfix(typeof(InteractorEntityComponent),"TryCreateUseAction",typeof(DockUse),nameof(Replace)));

    static void Replace(ref UseAction? __result)
    {
        try { ReplaceCore(ref __result); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(DockUse), nameof(Replace), failure); }
    }

    static void ReplaceCore(ref UseAction? __result)
    {
        if(__result is UseConveyorAction pad && pad.ModelDummy.Name==Front &&
            pad.Entity.TryGet<CubeBlockComponent>() is {} small && DockVisual.Identify(small)==DockVisual.Small){
            __result=new FaceAction(pad);
            return;
        }
        if(__result is UseTerminalAction button&&button.ModelDummy.Name is "HaxExtendLeft" or "HaxExtendRight" or "HaxRetractLeft" or "HaxRetractRight"&&
           button.Entity.TryGet<CubeBlockComponent>() is {} b&&Sessions.Server!=null&&
           (DockVisual.Identify(b) is 1 or 3||Passage(b))){
            __result=new TravelAction(button,b,button.ModelDummy.Name.StartsWith("HaxExtend")?1:-1);
            return;
        }
        if(__result is UseTerminalAction src && src.ModelDummy.Name is "HaxHatchFront" or "HaxHatchBack" or "HaxIrisToggle" &&
            src.Entity.TryGet<CubeBlockComponent>() is {} block && DockVisual.Identify(block)>=0 &&
            Sessions.Server!=null)
            __result=new HatchAction(src,block);
    }

    static readonly Guid[] passages=[
        new("44ae45bc-2bb6-5fc8-a247-f26552c0bcf9"),new("1005ab36-346c-5f35-a332-738f52a24982"),
        new("cccb9d9e-528b-56be-a918-48926a773a4b"),new("b73979cc-a1a1-5c3f-9daf-cd2ba77556b6")];
    internal static IEnumerable<Guid> Bases=>passages.Take(2);
    internal static bool Passage(CubeBlockComponent block)=>passages.Contains(block.Definition.Guid);
    sealed class TravelAction(UseTerminalAction src,CubeBlockComponent block,int sign)
        :UseTerminalAction(src.ModelDummy,src.Entity,src.Interactor,src.Definition)
    {
        protected override void PopulateHint(InteractionHintScreenViewModel hint){
            base.PopulateHint(hint);
            hint.Text=sign>0?"F · Extend passage":"F · Retract passage";
        }
        public override InputContext PrepareContext(){
            var c=new InputContext(_definition.InputContextDefinition);
            c.SetHandler<bool>(_definition.InteractPrimary,(pressed,_)=>{if(pressed)InteractPrimaryStart();},ControlActivationFlags.Start);
            c.SetHandler<bool>(_definition.InteractSecondary,(pressed,_)=>{if(pressed)InteractSecondaryStart();},ControlActivationFlags.Start);
            return c;
        }
        public override void InteractPrimaryStart()=>use.Run(()=>Hooks.Travel(block,sign));
        public override void InteractSecondaryStart()=>OpenTerminal(Definition.PrimaryScreen);
    }

    sealed class HatchAction(UseTerminalAction src,CubeBlockComponent block)
        :UseTerminalAction(src.ModelDummy,src.Entity,src.Interactor,src.Definition)
    {
        internal bool Active=>_hint!=null;
        public override IDisposable OnHover()
        {
            // Keep the normal rim action on open docks. On the shutter the
            // visible parts are runtime models, not the block's service ports.
            if(ModelDummy.Scale.Z<.2f)return base.OnHover();
            var hint=Entity.GetSession<InGameUI>().CreateInteractionHint("",out _hint);
            SetHintTarget(_hint);
            PopulateHint(_hint);
            hover=new(this);
            return new Disposable(()=>{
                _hint=null;
                hint?.Dispose();
            });
        }
        static string Prompt(bool closing)=>Singleton<TextManager>.Instance.GetText(
            LocKey.FromString(closing?"UseDoorOpen":"UseDoorClose"));
        protected override void PopulateHint(InteractionHintScreenViewModel hint)
        {
            base.PopulateHint(hint);
            use.Run(()=>hint.Text=Prompt(Hooks.Hatch(block,false)));
        }
        public override void InteractPrimaryStart()=>use.Run(()=>{
            bool closing=Hooks.Hatch(block,true);
            if(_hint!=null)_hint.Text=Prompt(closing);
        });
        public override void InteractSecondaryStart()=>OpenTerminal(Definition.PrimaryScreen);
    }
}

internal sealed partial class Instruments
{
    // Called under the same gate as UpdateDocks. Defer all scene checks to the draw tick.
    (CubeBlockComponent Block,bool Close,long Time)? pendingHatch;
    internal bool Hatch(CubeBlockComponent block,bool toggle)
    {
        bool closing=pendingHatch is {} p && p.Block==block?p.Close:
            docks.Find(d=>d.Block==block)?.Drive.Closing==true;
        if(!toggle || GetAsyncKeyState(0x12)<0 || GetAsyncKeyState(0x11)<0 || GetAsyncKeyState(0x10)<0)return closing;
        if(docks.Find(d=>d.Block==block)?.Drive.Moving==true){Notice("Stop the extension first");return closing;}
        pendingHatch=(block,!closing,Environment.TickCount64);
        return !closing;
    }
    void ApplyHatch(long now,bool focused)
    {
        if(pendingHatch is not {} p)return;
        pendingHatch=null;
        if(DockVisual.Identify(p.Block)==DockVisual.Small)return;
        if(!focused || now-p.Time>500 || !Valid(p.Block) || p.Block.BuildProgress<1)return;
        var dock=docks.Find(d=>d.Block==p.Block);
        if(dock==null){
            int index=DockVisual.Identify(p.Block);
            if(index<0)return;

            docks.Add(dock=new DockVisual(p.Block,index));
        }
        dock.ReturnHome=false;
        if(dock.Landing.Held){Notice("Release terrain lock first");return;}
        if(!dock.Drive.SetHatch(p.Close))Notice("Stop the extension first");
    }
}
