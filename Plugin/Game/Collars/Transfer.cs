using System;
namespace HaxCollars;

// Publish both strokes together so a frame cannot combine two ticks.
internal sealed record TransferPose(float Front,float Rear)
{
    public static readonly TransferPose Shut=new(0,0);
    public float At(int side)=>side<0?Front:side>0?Rear:0;
    public TransferPose Set(int side,float value)=>At(side)==value?this:
        side<0?this with {Front=value}:this with {Rear=value};
    public TransferPose Advance(int side,bool open,float seconds)=>
        Set(side,Transfer.Step(At(side),side,seconds,open));
}
internal static class Transfer
{
    public static float Bridge(float phase)=>Math.Clamp(MathF.Abs(phase),0,1);
    public static float Gates(float phase)=>Math.Clamp(MathF.Abs(phase)-1,0,1);
    public static float Step(float phase,int side,float seconds,bool ready){
        if(side is not (-1 or 1)||!ready||phase*side<0)side=0;
        float target=side*2;
        float step=Math.Clamp(seconds,0,.125f)*.8f;
        var next=Math.Clamp(target,phase-step,phase+step);
        // Seat for one full simulation sample before moving either gate.
        if((Math.Abs(phase)-1)*(Math.Abs(next)-1)<0)return MathF.Sign(phase);
        return next;
    }
}
