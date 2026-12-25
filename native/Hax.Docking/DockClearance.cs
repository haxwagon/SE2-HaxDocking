namespace Hax.Docking;

public static class DockClearance
{
    public static bool HasLeaf(ulong key) => (key & uint.MaxValue)!=uint.MaxValue;

    // HaxBayDoors uses 25 cm cells. Only waive cells within a known clear
    // volume. Each side rail occupies one cell and the end posts take two.
    public static bool OpenBayCell(int width,int height,int length,int x,int y,int z,float fraction)
    {
        if(fraction!=1 || x<1 || x>=width-1 || y<0 || y>=height || z<0 || z>=length)return false;
        bool known=width switch {
            10=>height is 2 or 12 && length is 20 or 30,
            14=>height is 2 or 14 && length is 26 or 40,
            _=>false
        };
        if(!known)return false;
        if(z>=2 && z<length-2)return true;
        return y<height-2 && x>=2 && x<width-2;
    }

    // Both distances refer to the same body and sub-collider. Negative values
    // mean overlap. Reject new or deepening contact, allow sliding and withdrawal.
    public static bool Blocks(double next,double? before)
    {
        if(!double.IsFinite(next))return true;
        if(next>0)return false;
        return before is not double old || !double.IsFinite(old) || old>0 || next<old-.000001;
    }

    // Grid cells are 25 cm. Test the swept annulus ahead of the block only.
    // The 16-sided sleeves have their flat sides tangent to the bore.
    public static bool SweepsCell(Sleeve sleeve,double from,double to,int x,int y,int layer)
    {
        const double cell=.25;
        if(layer<0 || from==to)return false;
        double before=sleeve.Front(from),after=sleeve.Front(to);
        if(to>from ? after<=layer*cell || before>=(layer+1)*cell :
            sleeve.Back(to)>=(layer+1)*cell || sleeve.Back(from)<=layer*cell)return false;
        // x and y count outwards from the intersection of the four centre cells.
        double u=(x<0?-1-x:x)*cell, v=(y<0?-1-y:y)*cell;
        static double Radius(double x,double y)
        {
            double hi=Math.Max(x,y),lo=Math.Min(x,y);
            // The sector normals lie halfway between successive 22.5 degree rays.
            return Math.Max(hi*.9807852804032304+lo*.19509032201612825,
                hi*.8314696123025452+lo*.5555702330196022);
        }
        return Radius(u,v)<sleeve.Outside && Radius(u+cell,v+cell)>sleeve.Bore;
    }

    // Sample the entire travel, even if a slow simulation tick spans half a metre.
    public static int Samples(DockPose from,DockPose to) => Math.Max(1,(int)Math.Ceiling(Math.Max(
        Math.Abs(to.Closed-from.Closed)*240,Math.Abs(to.Extension-from.Extension)/.025)));

    public static bool SupportsRider(double x,double y,double z,bool wide)
    {
        var clear=wide?.91:.28;
        return z>=-.02 && z<.18 && x*x+y*y<clear*clear;
    }

    public static bool CrossesHead(double ax,double az,double ay,double bx,double bz,double by,bool walk)
    {
        if(Math.Abs(by-ay)<1e-9)return false;
        double t=(new DockPose().IrisPlane(4)-ay)/(by-ay);
        return t>0 && t<1 && Math.Abs(ax+(bx-ax)*t)<=(walk?.75:.5) && Math.Abs(az+(bz-az)*t)<=(walk?1.25:.5);
    }

    // Local XY is centred on the bore and the segment ends at the interaction hit.
    public static bool CrossesShutter(double ax,double ay,double az,double bx,double by,double bz,
        double plane,bool walkThrough)
    {
        if(Math.Abs(az-bz)<1e-9)return false;
        double t=(plane-az)/(bz-az);
        if(t<=0 || t>=1)return false;
        double x=ax+(bx-ax)*t,y=ay+(by-ay)*t;
        double radius=walkThrough?1.15:.48;
        return x*x+y*y<=radius*radius;
    }
}
