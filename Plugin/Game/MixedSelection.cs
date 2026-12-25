using Avalonia.Controls;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel;
using Keen.Game2.Simulation;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.Game2.Simulation.GameSystems.Permissions;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Doors;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Library.Utils;
using Keen.VRage.Multiplayer;
using Keen.VRage.Multiplayer.SecureIds;
using Keen.VRage.Multiplayer.Replications.InProcess;
using SE2Core;
using Member=Keen.Game2.Client.UI.TerminalScreen.ControlPanel.ControlPanelEntityViewModel;
using Contribution=System.Tuple<string,Keen.Game2.Client.UI.TerminalScreen.ControlPanel.ControlPanelEntityViewModel[],System.Func<bool>,System.Action<int>,System.Func<int>>;

namespace HaxMechanical.Game;
internal sealed partial class BlockSection
{
    // A contribution lives on its own inspector slot. No assembly dependency,
    // global registry or matching against localized button captions.
    const string Contract="Hax.Doors.2";
    Func<int>? sharedState;
    Member[] own=[];
    Action? refreshShared;
    sealed record NativeOrder(Session Server,MemberToken[] Members,int Code,long Time);
    readonly record struct MemberToken(EntityId Id,Guid Definition);
    static NativeOrder? pendingNative;

    Control BuildSection(StackPanel host){
        var all=selected!;
        own=all.Where(b=>Accepts(b.VisualsDetailModel!.BlockDefinition!.Guid)).ToArray();
        var usual=BuildOwn();
        if(own.Length==all.Length)return usual;
        var contribution=Tuple.Create(Contract,own,(Func<bool>)(()=>Matches()&&ReadyForGroup()),sendShared!,sharedState!);
        slot.Resources[Contract]=contribution;
        var panel=new StackPanel{Spacing=5};
        var row=new StackPanel();
        Choice? motion=null;
        var summary=Label("");
        var hint=Label("");
        panel.Children.Add(summary);panel.Children.Add(row);panel.Children.Add(hint);
        Contribution[] Peers()=>host.Children.OfType<Border>().Select(c=>c.Resources.TryGetValue(Contract,out var value)?value:null).OfType<Contribution>()
            .Where(p=>p.Item1==Contract && p.Item2.Length>0 && p.Item2.All(all.Contains)).ToArray();
        static bool Has(Member m,string name)=>m.Model.DetailViewTypes.Any(t=>t.Type.Name==name||t.Type.Name==name+"Server"||t.Type.Name==name+"Client");
        int kind=0;
        void Inspect(bool run=false,int code=0){
            var peers=Peers();
            var claims=peers.SelectMany(p=>p.Item2).ToHashSet();
            var stock=all.Where(b=>!claims.Contains(b)).ToArray();
            bool first=peers.FirstOrDefault()==contribution;
            bool doors=own.All(b=>DockVisual.Identify(b.VisualsDetailModel!.BlockDefinition!.Guid)!=DockVisual.Small)&&stock.All(b=>Has(b,"DoorBlockDetailModel"));
            bool piston=!doors&&peers.Length==1&&CanReverse()&&stock.All(b=>Has(b,"PistonBlockDetailModel"));
            int next=doors?(stock.Length==0?3:1):piston?2:0;
            if(!first||next==0){slot.IsVisible=false;return;}
            slot.IsVisible=true;
            summary.Text=$"{all.Length} selected · {stock.Length} stock · {claims.Count} custom";
            row.IsEnabled=peers.All(p=>p.Item3());
            if(run){
                if(kind!=next||!row.IsEnabled||!Matches()||!slot.Resources.TryGetValue(Contract,out var stored)||stored!=contribution)return;
                if(stock.Length>0){
                    if(Sessions.Server is not {} server)return;
                    var members=stock.Select(b=>new MemberToken(b.Model.EntityId,b.VisualsDetailModel!.BlockDefinition!.Guid)).ToArray();
                    Interlocked.Exchange(ref pendingNative,new(server,members,code,Environment.TickCount64));
                }
                foreach(var peer in peers)peer.Item4(code);
                hint.Text="Command sent. Each block keeps its own power and safety checks.";
                return;
            }
            if(next!=kind){
                row.Children.Clear();kind=next;motion=null;
                if(doors){
                    bool hold=stock.Length==0;
                    motion=new Choice(row,"Doors",hold?["Open","Hold","Close"]:["Open","Close"],
                        i=>Inspect(true,hold?i+1:i==0?1:3));
                }else row.Children.Add(Command("Reverse",()=>Inspect(true,7)));
            }
            motion?.Show(stock.Length==0?Common(peers,p=>p.Item5()):-2);
        }
        refreshShared=()=>Inspect();
        return panel;
    }
    Action<int>? sendShared;
    internal static void RunNative(Session server){
        if(Interlocked.Exchange(ref pendingNative,null) is not {} order||order.Server!=server||
           server.IsUnloading||Environment.TickCount64-order.Time>1000)return;
        var parts=server.SessionComponents.Components;
        var ids=parts.OfType<IdentitiesSessionComponent>().SingleOrDefault();
        var player=server.TryGet<IInProcessClientProvider>();
        var secure=parts.OfType<SinglePlayerSecureEntityIdsSessionComponent>().SingleOrDefault();
        var permissions=parts.OfType<PermissionsSessionComponent>().SingleOrDefault();
        if(ids==null||player==null||secure==null||permissions==null||!ids.LocalIdentity.IsValid()||
            ids.TryGetClientFromIdentity(ids.LocalIdentity)!=player.LocalClientId||
            ids.GetClientIds().Any(id=>id!=player.LocalClientId))return;
        foreach(var token in order.Members){
            var entity=secure.TryGetEntity(token.Id,null);
            if(entity==null||!server.Scene.IsEntityAlive(entity.DEntity)||entity.TryGet<CubeBlockComponent>() is not {} b||
                b.Definition.Guid!=token.Definition||b.IsDestroyed||b.BuildProgress<1||b.Grid.GridClosing||
                !permissions.IsOwner(b.Grid.Entity,ids.LocalIdentity)||
                (entity.TryGet<BlockPermissionsComponent>()!=null&&!permissions.CanUseBlockAction(entity,b.Grid.Entity,ids.LocalIdentity,StringId.Get("Unrestricted"))))continue;
            if(order.Code is 1 or 3)entity.TryGet<DoorServerComponent>()?.ToggleOpenState(order.Code==1);
            if(order.Code==7&&entity.TryGet<PistonComponent>() is {} piston&&!piston.Locked)piston.SetVelocity(-piston.Velocity);
        }
    }
}
