using Hax.Docking;
using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;
using SE2Core;

namespace HaxMechanical.Game;

internal sealed partial class Instruments
{
    static readonly string[] DockNames = ["dock","previous","next","decrease","increase","apply","stop","hatch"];
    static readonly string[] DockDefaults = ["Insert","Up","Down","Left","Right","Enter","Back","E"];
    readonly int[] dockKeys = DockNames.Select((id,i)=>PluginKeys.GetVirtualKey(id,"Keyboard::"+DockDefaults[i])).ToArray();
    readonly List<DockVisual> docks = new();
    readonly InspectionModel?[] rigs = new InspectionModel?[4];
    DockVisual? selected;
    int row, dockHeld=-1;
    InspectionModel Rig(int i) => i>=4 ? HeadIris.Tracks[i-4] : rigs[i] ??= new InspectionModel(Models[i]);

    void DockInput(WorldTransform view, bool focused)
    {
        int down=0;
        if (focused)
        {
            for (int i=0;i<dockKeys.Length;i++)
                if (GetAsyncKeyState(dockKeys[i])<0) down|=1<<i;
        }
        int edge=down&~dockHeld;
        dockHeld=focused?down:-1;
        if (!focused || edge==0 || GetAsyncKeyState(0xA4)>=0 || GetAsyncKeyState(0x10)<0 ||
            GetAsyncKeyState(0x11)<0) return;
        if ((edge&1)!=0)
        {
            var block=Aim(view);
            int index=block==null?-1:DockVisual.Identify(block);
            if (selected!=null && (index<0 || selected.Block==block)) { selected=null; return; }
            if (block==null || index<0 || block.BuildProgress<1)
            { Notice("Aim at a complete Hax dock within 12 m"); return; }
            selected=docks.Find(d=>ReferenceEquals(d.Block,block));
            if (selected==null)
            {

                docks.Add(selected=new DockVisual(block,index));
            }
            row=selected.Drive.Telescoping?0:6;
            return;
        }
        if (selected==null) return;
        var rig=selected.Drive;
        if ((edge&64)!=0) { selected.ReturnHome=false;rig.Stop();return; }
        if ((edge&128)!=0) { Hatch(); return; }
        int first=rig.Telescoping?0:6;
        if ((edge&2)!=0) row=row==first?7:row-1;
        if ((edge&4)!=0) row=row==7?first:row+1;
        double step=(edge&8)!=0?-1:(edge&16)!=0?1:0;
        if (step!=0)
        {
            switch (row)
            {
                case 2: selected.Setpoint+=step*.05; break;
                case 3: rig.SetSpeed(Math.Clamp(rig.Speed+step*.01,.01,TelescopingArm.MaxSpeed)); break;
                case 4 or 5 when selected.Locked || rig.Cycling: Notice("Unlock and finish hatch travel first");break;
                case 4: selected.ReturnHome=false;rig.SetLimits(Math.Clamp(rig.Minimum+step*.05,0,rig.Maximum),rig.Maximum); break;
                case 5: selected.ReturnHome=false;rig.SetLimits(rig.Minimum,Math.Clamp(rig.Maximum+step*.05,rig.Minimum,TelescopingArm.MaxStroke)); break;
            }
            selected.Setpoint=Math.Clamp(selected.Setpoint,rig.Minimum,rig.Maximum);
        }
        if ((edge&32)==0) return;
        if (row==6) Hatch();
        else if (row==7) { if(!selected.Reset())Notice("Unlock and stop hatch travel first"); }
        else if (row<=2)
        {
            double target=row==0?rig.Maximum:row==1?rig.Minimum:selected.Setpoint;
            if (!rig.Go(target,selected.Locked)) Notice("Unlock the connector and stop hatch travel first");
        }
        void Hatch() { if(selected.Landing.Held){Notice("Release terrain lock first");return;}
            selected.ReturnHome=false;if (!rig.ToggleHatch()) Notice("Stop the extension first"); }
    }

    void UpdateDocks(WorldTransform view)
    {
        long now=Environment.TickCount64;
        GetWindowThreadProcessId(GetForegroundWindow(),out var pid);
        bool focused=pid==Environment.ProcessId;
        ApplyHatch(now,focused);
        for(int i=docks.Count-1;i>=0;i--)
        {
            var dock=docks[i];
            var rig=dock.Drive;
            try
            {
                if (!dock.Retiring && Valid(dock.Block) && dock.Block.BuildProgress>=1)
                {
                    double distance=(Position(dock.Block)-view.Position).Length();
                    if (distance>16 && selected==dock) selected=null;
                    // Keep the same model through repeated cycles and let SE2 cull it.
                    // Dropping the model at a distance exposes the open, retracted mesh.
                    if ((dock.HasModel || rig.Position>0 || rig.Closed>0) && now>=dock.RetryRender)
                        dock.Show(Rig);
                    if (selected==dock || dock.Landing.Active || dock.ServerShape!=null || rig.Moving || rig.Cycling || rig.Position>0 || rig.Closed>0 ||
                        DockTerminal.Active?.Block==dock.Block || BlockSection.InspectingBlock(dock.Block) || rig.Speed!=TelescopingArm.MaxSpeed ||
                        rig.Telescoping && (rig.Minimum!=0 || rig.Maximum!=TelescopingArm.MaxStroke || dock.Setpoint!=2)) continue;
                }
            }
            catch(Exception e) {
                // A streaming render model can temporarily disappear. Keep its physical pose.
                dock.RetryRender=now+1500;
                dock.Dispose();
                Fault(dock,"Dock animation unavailable",e);
                continue;
            }
            if (selected==dock) selected=null;
            if(dock.ServerShape!=null || dock.ClientShape!=null){
                dock.Retiring=true;
                rig.Stop();
                dock.Dispose();
                continue;
            }
            docks.RemoveAt(i);
            dock.Dispose();
        }
        if(DockTerminal.Active==null && !BlockSection.Inspecting) DockInput(view,focused);
        else selected=null;
    }

    void DockReadout(WorldTransform view)
    {
        if (selected==null) return;
        var rig=selected.Drive;
        var line=row switch {
            0=>$"Extend to {rig.Maximum:F2} m", 1=>$"Retract to {rig.Minimum:F2} m",
            2=>$"Target   {selected.Setpoint:F2} m", 3=>$"Speed   {rig.Speed:F2} m/s",
            4=>$"Lower limit   {rig.Minimum:F2} m", 5=>$"Upper limit   {rig.Maximum:F2} m",
            6=>rig.Closing?"Open hatch":"Close hatch", _=>"Reset visual and controls"
        };
        string progress=rig.Telescoping?$"{rig.Position:F2} m   {rig.Velocity:+0.00;-0.00;0.00} m/s":"Fixed";
        string lockState=selected.Locked?"  LOCKED":"";
        mesh!.AddText(Local(view,new(0,-.19,-1)), $"{selected.Family}   {progress}{lockState}   Hatch {1-rig.Closed:P0} open",Cyan,.59f);
        mesh.AddText(Local(view,new(0,-.23,-1)), $"[ {line} ]    {selected.Fault}",White,.63f);
        mesh.AddText(Local(view,new(0,-.27,-1)), "Left Alt + Up/Down select   Left/Right edit   Enter apply   Back stop   E hatch   Insert hide",Cyan,.48f);
    }
}
