using System;

namespace HaxCollars;

internal static class RotorDynamics
{
    const double RadPerRpm=Math.PI/30, G=9.80665;
    internal const double Efficiency=.90;
    internal static bool DecksAligned(double dot)=>double.IsFinite(dot)&&dot>=Math.Cos(.15*Math.PI/180);
    internal static double GravityG(double radiusMeters,double rpm)=>
        Math.Max(0,radiusMeters)*Math.Pow(rpm*RadPerRpm,2)/G;
    internal static double RpmForGravity(double radiusMeters,double gravityG)=>
        radiusMeters>0?Math.Sqrt(Math.Max(0,gravityG)*G/radiusMeters)/RadPerRpm:0;
    internal static double EnergyJ(double inertiaKgM2,double rpm)=>
        .5*Math.Max(0,inertiaKgM2)*Math.Pow(rpm*RadPerRpm,2);
    internal static double Momentum(double inertiaKgM2,double rpm)=>Math.Max(0,inertiaKgM2)*rpm*RadPerRpm;
    internal static double AxialInertia(double massKg,double radiusMeters,double centerInertiaKgM2)=>
        Math.Max(0,centerInertiaKgM2)+Math.Max(0,massKg)*radiusMeters*radiusMeters;
    internal static double TorqueNm(double inertiaKgM2,double currentRpm,double targetRpm,double deltaSeconds)=>
        deltaSeconds>0?Momentum(inertiaKgM2,targetRpm-currentRpm)/deltaSeconds:0;

    // A brake dumps energy to heat. No electrical generation. A reversal
    // dissipates the first direction's energy before driving the other way.
    internal static double BrakeHeatJ(double inertiaKgM2,double currentRpm,double targetRpm)=>
        Math.Max(0,EnergyJ(inertiaKgM2,currentRpm)-(currentRpm*targetRpm<0?0:EnergyJ(inertiaKgM2,targetRpm)));
    internal static double PowerKw(double inertiaKgM2,double currentRpm,double targetRpm,double deltaSeconds,double idleKw=.5)
    {
        if(!double.IsFinite(inertiaKgM2+currentRpm+targetRpm+deltaSeconds+idleKw)||deltaSeconds<=0)return 0;
        double previous=EnergyJ(inertiaKgM2,currentRpm),next=EnergyJ(inertiaKgM2,targetRpm);
        double increase=Math.Max(0,next-(currentRpm*targetRpm<0?0:previous));
        // Gameplay tuning: friction dissipates 0.1 percent of kinetic energy per second.
        return Math.Max(0,idleKw)+(increase/deltaSeconds/Efficiency+previous*.001)/1000;
    }
    internal static double PowerLimitedRpm(double inertiaKgM2,double currentRpm,double requestedRpm,double deltaSeconds,double suppliedKw,double idleKw=.5)
    {
        if(!(deltaSeconds>0)||!double.IsFinite(inertiaKgM2+currentRpm+requestedRpm+deltaSeconds+suppliedKw+idleKw))return 0;
        if(suppliedKw<idleKw)return currentRpm;
        if(inertiaKgM2<=0)return requestedRpm;
        double budget=Math.Max(0,suppliedKw-PowerKw(inertiaKgM2,currentRpm,currentRpm,deltaSeconds,idleKw));
        double previous=currentRpm*requestedRpm<0?0:EnergyJ(inertiaKgM2,currentRpm);
        double limit=Math.Sqrt(2*(budget*1000*deltaSeconds*Efficiency+previous)/inertiaKgM2)/RadPerRpm;
        return Math.CopySign(Math.Min(Math.Abs(requestedRpm),limit),requestedRpm);
    }
    // Project the engineer's displacement onto the plane normal to the
    // bearing. Travel along the axle contributes no centrifugal acceleration.
    internal static (double X,double Y,double Z) SpinPull(double x,double y,double z,
        double ax,double ay,double az,double omega){
        double norm=ax*ax+ay*ay+az*az;
        if(!double.IsFinite(x+y+z+norm+omega)||norm<1e-12||Math.Abs(omega)<.002)return default;
        double along=(x*ax+y*ay+z*az)/norm, k=omega*omega;
        return ((x-ax*along)*k,(y-ay*along)*k,(z-az*along)*k);
    }

    internal static bool CoRotating(double motor,double grid)=>
        double.IsFinite(motor+grid)&&Math.Abs(motor)>=.002&&Math.Abs(grid-motor)<=.15*Math.Abs(motor);
    internal static bool InRoom(double floor,double ceiling,double left,double right,double front,double back){
        static int Hits(double a,double b)=>(double.IsFinite(a)?1:0)+(double.IsFinite(b)?1:0);
        int x=Hits(left,right),y=Hits(front,back),z=Hits(floor,ceiling);
        return floor<=1.35||x+y+z>=4||(double.IsFinite(floor)&&(x==2||y==2));
    }

    internal static double RiderDelta(double slip,double seconds,bool walking,bool jumping){
        if(walking||jumping||!double.IsFinite(slip+seconds)||seconds<=0||Math.Abs(slip)<.002)return 0;
        return Math.Clamp(slip,-6*seconds,6*seconds);
    }

    // Commit to one direction and an unwrapped target for the whole park.
    // Recomputing the shortest angle every tick can reverse the joint at 180°.
    internal sealed class Parking
    {
        int direction;
        double lastAngle, remaining, ceiling, rate;
        bool settling;
        internal (double Rpm,bool Lock) Next(double angle,double rpm,double index,double dt,double acceleration){
            if(!double.IsFinite(angle+rpm+index+dt+acceleration)||dt<=0||acceleration<=0)return (0,false);
            double error=Math.IEEERemainder(index-angle,360);
            if(Math.Abs(error)<=.1&&Math.Abs(rpm)<=.01)return (0,true);
            double v=Math.Abs(rpm);
            if(direction==0){
                bool moving=v>.01;
                direction=Math.Sign(moving?rpm:error);
                ceiling=moving?v:2;
                remaining=direction*error;
                // A request just past the mark at creep speed is a local correction.
                settling=remaining<0&&remaining>=-1&&v<=.15;
                if(!settling&&remaining<0)remaining+=360;
                // 6 degrees/s per rpm. Reserve two control samples for latency.
                double stopping=3*v*v/acceleration+12*v*dt;
                if(!settling&&remaining<stopping){
                    if(stopping-remaining<=1&&v<=.15)settling=true;
                    else remaining+=360*Math.Ceiling((stopping-remaining)/360);
                }
                rate=moving?Math.Min(acceleration,3*v*v/Math.Max(.01,remaining-12*v*dt)):acceleration;
            }else{
                remaining-=direction*Math.IEEERemainder(angle-lastAngle,360);
                if(remaining<-.1)settling=true;
            }
            lastAngle=angle;
            if(settling){
                // Stop before trimming a missed index. Do not choose another lap
                // or reverse the motor while it is still carrying momentum.
                if(direction*rpm>.01)return (RotorDynamics.Next(rpm,0,60,dt,acceleration),false);
                double trim=Math.Sign(error)*Math.Min(.12,Math.Abs(error)/Math.Max(1.8,12*dt));
                if(Math.Abs(error)<=.075)trim=0;
                if(Math.Abs(rpm)>.01&&rpm*trim<0)trim=0;
                return (RotorDynamics.Next(rpm,trim,60,dt,acceleration),false);
            }
            // Coast at most at entry speed. Brake to a near stop on the
            // approach side, then take up the last fraction at creep speed.
            double braking=Math.Min(acceleration,Math.Max(.01,rate));
            double step=braking*dt;
            double limit=Math.Sqrt(step*step+braking*Math.Max(0,remaining-.04)/3)-step;
            double goal=remaining<=.08?0:Math.Min(ceiling,limit);
            double along=direction*rpm;
            return (direction*Math.Max(0,along+Math.Clamp(goal-along,-acceleration*dt,acceleration*dt)),false);
        }
    }
    internal static double Next(double currentRpm,double targetRpm,double maxRpm,double deltaSeconds,double maxRpmPerSecond)
    {
        if(!double.IsFinite(currentRpm+targetRpm+maxRpm+deltaSeconds+maxRpmPerSecond)
            ||maxRpm<=0||deltaSeconds<=0||maxRpmPerSecond<=0)return 0;
        double step=maxRpmPerSecond*deltaSeconds;
        double desired=Math.Clamp(targetRpm,-maxRpm,maxRpm);
        // Treat residual hinge jitter after a zero command as rest.
        if(currentRpm*desired<0&&Math.Abs(currentRpm)>.001)desired=0;
        return currentRpm+Math.Clamp(desired-currentRpm,-step,step);
    }
}
