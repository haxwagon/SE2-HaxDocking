namespace Hax.Docking;

public enum LandingMode : byte { ConnectorOnly, Manual, Automatic }
public enum LandingDecision { None, Hold, Release, Connector, Align, Wait, Shut, Separate, Anchor }

// A failed alignment must never fall through to the rock under a connector.
public static class LandingRule
{
    public static LandingDecision Decide(LandingMode mode,bool anchor,bool release,bool request,
        bool connected,bool candidate,bool stationary,bool closed,bool inhibited,bool contact)
    {
        if(release)return LandingDecision.Release;
        if(anchor)return LandingDecision.Hold;
        if(connected)return LandingDecision.Hold;
        if(!request && (mode!=LandingMode.Automatic || inhibited))return LandingDecision.None;
        if(!stationary)return LandingDecision.Wait;
        if(candidate)return LandingDecision.Connector;
        if(mode==LandingMode.ConnectorOnly)return LandingDecision.Align;
        if(!closed)return LandingDecision.Shut;
        return contact?LandingDecision.Anchor:LandingDecision.Separate;
    }

    public static bool Contact(int rimHits,bool obstructed,double speed,double spin) =>
        !obstructed && rimHits>=3 && speed is >=0 and <=1.5 && spin is >=0 and <=.25;
}
