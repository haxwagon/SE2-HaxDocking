using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Input;
using Keen.VRage.Multiplayer.SecureIds;

namespace HaxCollars.Game;
internal sealed partial class BlockSection
{
    Channel? bound;
    Selection? selection;
    Action? update;
    void Disconnect()
    {
        if(bound!=null && selection!=null)Interlocked.CompareExchange(ref bound.Active,null,selection);
        bound=null;selection=null;update=null;
    }
    void Refresh()
    {
        if(selection is not {} item)return;
        if(Hooks.Current!=bound){
            if(bound!=null){Clear();return;}
            bound=Hooks.Current;
        }
        if(bound!=null){
            Interlocked.Exchange(ref item.Seen,Environment.TickCount64);
            Interlocked.Exchange(ref bound.Active,item);
        }
        update?.Invoke();
    }
    Control Create(EntityId id,Guid definition){
        var items=selected!.Select(b=>new Selection(b.Model.EntityId)).ToArray();
        var item=selection=items[0];
        item.Members=items;
        var panel=new StackPanel{Spacing=6};
        var title=Label("HaxMechanical   /   Spin control",19);
        title.Foreground=Brushes.LightSkyBlue;
        var status=Label("",16);
        var telemetry=Label("",15);
        panel.Children.Add(title);
        panel.Children.Add(status);
        panel.Children.Add(telemetry);
        TextBox Number(string caption,string initial){

            var box=new TextBox{Text=initial,MaxLength=10,HorizontalAlignment=HorizontalAlignment.Stretch};
            TerminalRow.Add(panel,caption,box);return box;
        }
        var target=Number("Speed  ·  −60 to +60 rpm","2");
        bool initialized=false;
        string? committed=target.Text;
        var drive=new StackPanel();
        panel.Children.Add(drive);
        var park=Number("Park angle  ·  0 to 360°","0");
        var indexes=new WrapPanel();
        TerminalRow.Add(panel,"Park presets",indexes);
        foreach(int deg in new[]{0,90,180,270})
            indexes.Children.Add(Command(deg+"°",()=>park.Text=deg.ToString()));
        var parking=new StackPanel();
        panel.Children.Add(parking);
        var radius=Number("Deck radius  ·  metres","10");
        panel.Children.Add(Label("Measure from the spin axis to the floor. Gravity presets fill in the speed.",14));
        var gravities=new WrapPanel();
        TerminalRow.Add(panel,"Target gravity",gravities);
        var g=Label("",15);
        panel.Children.Add(g);
        var warning=Label("",14);
        warning.Foreground=Brushes.Gold;
        panel.Children.Add(warning);
        panel.Children.Add(Label("Running motors accept a new speed on Enter or when you leave the field. Negative RPM reverses direction. Spin up starts stopped motors. Park aligns and locks.",14));
        static bool Parse(TextBox box,out double value)=>double.TryParse(box.Text,System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.CurrentCulture,out value)&&double.IsFinite(value);
        void Send(MotorAction op,TextBox? box=null,double min=0,double max=0){
            if(!Matches()||bound==null||bound!=Hooks.Current||Volatile.Read(ref bound.Active)!=item)return;
            double n=0;
            if(box!=null&&(!Parse(box,out n)||n<min||n>max)){
                warning.Text=$"Enter a number from {min} to {max}.";return;
            }
            warning.Text="";
            if(box==target)committed=target.Text;
            foreach(var member in items)if(member.View.Ready){
                var next=new Request(op,n,Environment.TickCount64);
                if(op==MotorAction.Retarget){
                    if(member.View.Driving)Interlocked.CompareExchange(ref member.Pending,next,null);
                }else Interlocked.Exchange(ref member.Pending,next);
            }
        }
        void CommitSpeed(){
            if(target.Text==committed||!items.Any(x=>x.View.Driving))return;
            Send(MotorAction.Retarget,target,-60,60);
        }
        target.KeyDown+=(_,e)=>{
            if(e.Key!=Key.Enter)return;
            Guard(CommitSpeed);
            e.Handled=true;
        };
        target.LostFocus+=(_,_)=>Guard(CommitSpeed);
        Choice? front=null,rear=null;
        Button? board=null;
        if(selected!.All(b=>Drive.Walkthrough(b.VisualsDetailModel!.BlockDefinition!.Guid))){
            board=Command("Align and lock",()=>{park.Text="0";Send(MotorAction.Park,park,0,360);});
            board.HorizontalAlignment=HorizontalAlignment.Stretch;
            panel.Children.Insert(3,board);
            var transfer=new StackPanel{Spacing=4};
            front=new Choice(transfer,"Front gates",["Open","Close"],i=>Send(i==0?MotorAction.Front:MotorAction.CloseFront));
            rear=new Choice(transfer,"Rear gates",["Open","Close"],i=>Send(i==0?MotorAction.Back:MotorAction.CloseRear));
            transfer.Children.Add(Command("Close collar gates",()=>Send(MotorAction.Close)));
            panel.Children.Insert(4,transfer);
            panel.Children.Insert(5,Label(PortSpec.Find(definition)?.Walk==true?"Lock at 0°. Use F on either side independently. Both sides can stay open. Close collar gates to spin. The passage iris is independent.":"Lock at 0°. Open one side at a time. Without a matching piston, the doors close after 15 seconds.",15));
        }
        foreach(var desired in new[]{.16,.38,.5,1.0})
            gravities.Children.Add(Command($"{desired:0.##} g",()=>{
                if(!Parse(radius,out double r)||r<=0||r>100000){warning.Text="Enter the deck radius first.";return;}
                double rpm=RotorDynamics.RpmForGravity(r,desired);
                if(rpm>60){warning.Text="This radius requires more than 60 rpm. Increase the passage length.";return;}
                if(Parse(target,out double old)&&old<0)rpm=-rpm;
                target.Text=rpm.ToString("0.####",System.Globalization.CultureInfo.CurrentCulture);
                warning.Text="";
                CommitSpeed();
            }));
        var motor=new Choice(drive,"Motor",["Spin up","Stop"],i=>{
            if(i==0)Send(MotorAction.Spin,target,-60,60);else Send(MotorAction.Stop);
        });
        var parkMode=new Choice(parking,"Park & lock",["Park","Unlock"],i=>{
            if(i==0)Send(MotorAction.Park,park,0,360);else Send(MotorAction.Release);
        });
        update=()=>{
            var v=item.View;
            if(!initialized&&items.All(m=>m.View.Ready)){
                initialized=true;
                if(!target.IsFocused&&target.Text==committed){
                    var shared=items.All(m=>m.View.SetRpm==v.SetRpm);
                    target.Watermark=shared?"RPM":"Mixed";
                    committed=target.Text=shared?v.SetRpm.ToString("0.####",System.Globalization.CultureInfo.CurrentCulture):"";
                }
            }
            motor.Show(Common(items,x=>x.View.Driving?0:1));
            parkMode.Show(Common(items,x=>x.View.Locked?0:1));
            front?.Show(Common(items,x=>x.View.Front?0:1));
            rear?.Show(Common(items,x=>x.View.Rear?0:1));
            if(items.Length>1){
                int count=items.Count(x=>x.View.Ready);
                status.Text=$"{count}/{items.Length} ready"+(items.Any(x=>x.View.Status!=v.Status)?" · Mixed":$" · {v.Status}");
                telemetry.Text=$"{items.Sum(x=>x.View.Power):0.00} kW combined";
                drive.IsEnabled=parking.IsEnabled=count>0;
                if(board!=null)board.IsEnabled=count>0;
                g.Text="Choose a radius and gravity to set the same RPM on all selected motors.";
                return;
            }
            status.Text=v.Status;
            if(board!=null)board.IsEnabled=v.Ready;
            telemetry.Text=$"{v.Angle:0.0}°    {v.Rpm:0.00} rpm    {v.Power:0.00} kW"+
                (v.Inertia>0?$"\nDriven inertia   {v.Inertia:N0} kg·m²":"");
            drive.IsEnabled=parking.IsEnabled=v.Ready;
            if(!Parse(radius,out var metres)||metres<=0||metres>100000){g.Text="Enter a positive deck radius.";return;}
            var actual=v.AxialRpm??Math.Abs(v.Rpm);
            g.Text=$"Current deck   {RotorDynamics.GravityG(metres,actual):0.000} g   ·   {actual*metres*Math.PI/30:0.0} m/s";
            if(Parse(target,out double speed)&&Math.Abs(speed)<=60){
                g.Text+=$"\nFixed-base target   {RotorDynamics.GravityG(metres,speed):0.000} g   ·   {Math.Abs(speed)*metres*Math.PI/30:0.0} m/s";
                if(v.Inertia>0){
                    var start=RotorDynamics.EnergyJ(v.Inertia,speed)/RotorDynamics.Efficiency/3600000;
                    g.Text+=$"\nFrom rest   {start:0.###} kWh   ·   Steady   {RotorDynamics.PowerKw(v.Inertia,speed,speed,1):0.00} kW";
                }
            }
        };
        update();
        return panel;
    }
}
