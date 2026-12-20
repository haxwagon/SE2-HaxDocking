namespace Hax.Docking;

// Distances measured from the fixed front plane along the extension axis.
// The overlapping lips keep the tube continuous between the five moving stages.
public readonly record struct Sleeve(double Ratio,double Bore,double Outside,double Lip,double Depth)
{
    public double Front(double stroke)=>Ratio*stroke-Lip;
    public double Back(double stroke)=>Front(stroke)-Depth;
    public static Sleeve[] Build(bool walkThrough)
    {
        var stages=new Sleeve[5];
        for(int i=0;i<5;i++){
            double lip=i==4?0:walkThrough?.092-.023*i:.198-.021*i;
            double back=.769-.024*i;
            double outer=walkThrough?1.22-.009*i:.698-.013*i;
            stages[i]=new((i+1)/5d,walkThrough?1.15:.48,outer,lip,back-lip);
        }
        return stages;
    }
}
