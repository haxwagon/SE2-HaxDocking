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
    internal static (double Rpm,bool Lock) Next(double currentAngleDeg,double currentRpm,double targetRpm,
        double? parkAngleDeg,double maxRpm,double deltaSeconds,double maxRpmPerSecond=1)
    {
        if(!double.IsFinite(currentAngleDeg+currentRpm+targetRpm+(parkAngleDeg??0)+maxRpm+deltaSeconds+maxRpmPerSecond)
            ||maxRpm<=0||deltaSeconds<=0||maxRpmPerSecond<=0)return (0,false);
        double step=maxRpmPerSecond*deltaSeconds;
        if(parkAngleDeg is double park){
            double error=Math.IEEERemainder(park-currentAngleDeg,360);
            if(Math.Abs(error)<=.1&&Math.Abs(currentRpm)<=.01)return (0,true);
            // One RPM is six degrees per second. Start braking before reaching
            // the index, leaving one sampling interval for the final stop.
            double speed=Math.Sqrt(step*step+maxRpmPerSecond*Math.Abs(error)/3)-step;
            targetRpm=Math.Abs(error)<=.1?0:Math.CopySign(Math.Min(speed,Math.Abs(error)/(6*deltaSeconds)),error);
        }
        double desired=Math.Clamp(targetRpm,-maxRpm,maxRpm);
        return (currentRpm+Math.Clamp(desired-currentRpm,-step,step),false);
    }
}
