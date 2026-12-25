namespace Hax.Docking;

// Positive travel is forward from the fixed contact plane. The crown
// and the innermost sleeve share the last stage, at the full stroke.
public static class SmallDock
{
    public const double MaxStroke = 3;
    public const int Stages = 9;
    public const int Variant = 6;
    public const float FaceZ = -.125f;
    public static float Ratio(int stage) => (float)stage / Stages;
    public static float Width(int stage) => .438f - .036f * Math.Min(stage - 1,2) - .028f * Math.Max(stage - 3,0);
    public static float Back(int stage) => .5f - (.040f + .001875f * (stage - 1));
    public static float Front(int stage) => Back(stage) - .359f;
    public const float CrownBack = .086f;
    public static double FaceHit(double x,double y,double z,double toX,double toY,double toZ,double extension)
    {
        if(toZ<=z || extension<=0 || extension>MaxStroke)return double.PositiveInfinity;
        double t=(FaceZ-extension-z)/(toZ-z);
        x=Math.Abs(x+(toX-x)*t);y=Math.Abs(y+(toY-y)*t);
        return t>=0 && t<=1 && x<=.215 && y<=.215 && x+y<=.373 ? t : double.PositiveInfinity;
    }
    public const float CrownWidth = .434f;
}
