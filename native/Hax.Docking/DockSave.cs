using System.Buffers.Binary;

namespace Hax.Docking;

// Immutable hand-off between simulation and the parallel entity serializer.
// The target of the current drive and the terminal's editable setpoint differ.
public readonly record struct DockSave(double Extension,double Closed,double Target,double Minimum,
    double Maximum,double Speed,double Setpoint,bool Closing,bool Cycling,bool ReturnHome)
{
    public LandingMode Landing { get; init; }
    public bool Anchored { get; init; }
    public (double X,double Y,double Z) Site { get; init; }
    public bool Inhibit { get; init; }
    public static DockSave Capture(DockMotion drive,double setpoint,bool returnHome) =>
        new(drive.Position,drive.Closed,drive.Target,drive.Minimum,drive.Maximum,drive.Speed,
            setpoint,drive.Closing,drive.Cycling,returnHome);
    public bool Valid(bool telescoping,bool solidFace=false) =>
        (!solidFace || Closed==0 && !Cycling && !Closing && !ReturnHome) &&
        (byte)Landing<=2 && (!Anchored || Landing!=LandingMode.ConnectorOnly && !Inhibit &&
            (solidFace || Closed==1) && !Cycling && !ReturnHome &&
            double.IsFinite(Site.X) && double.IsFinite(Site.Y) && double.IsFinite(Site.Z)) &&
        Minimum>=0 && Minimum<=Maximum && Maximum<=DockMotion.TravelLimit(telescoping,solidFace) &&
        Extension>=0 && Extension<=DockMotion.TravelLimit(telescoping,solidFace) &&
        // During correction the physical position can lie outside the new
        // range. A stop or obstruction holds that position until commanded.
        (Target==Extension || Target>=Minimum && Target<=Maximum) && Setpoint>=Minimum && Setpoint<=Maximum &&
        Speed>0 && Speed<=TelescopingArm.MaxSpeed && Closed>=0 && Closed<=1 &&
        (!Cycling || Target==Extension && Closed!=(Closing?1:0)) &&
        (!ReturnHome || telescoping && !Closing && Minimum==0 && Target==Extension);

    // A connector has no mod storage in this SDK. Attach one bounded record
    // to the serialized diagnostic string, never to its terminal display name.
    // Only small connectors use this bit. An old 2 m default can upgrade once
    // without mistaking a later player-selected 2 m limit for the old default.
    const byte LongStroke = 128;
    const string Marker="|HaxDock1:";
    const string SiteMarker="|HaxSite1:";
    const int SiteSize=24, SiteEncoded=32;
    const int Size=2+7*sizeof(double);
    const int Encoded=4*((Size+2)/3);

    public static string Strip(string text)
    {
        int i=text.Length-Encoded-Marker.Length;
        if(i<0 || !text.AsSpan(i,Marker.Length).SequenceEqual(Marker))return text;
        int j=i-SiteEncoded-SiteMarker.Length;
        return text[..(j>=0 && text.AsSpan(j,SiteMarker.Length).SequenceEqual(SiteMarker)?j:i)];
    }

    public string Write(string text,int variant)
    {
        if((uint)variant>SmallDock.Variant || variant is 4 or 5 && (Landing!=0 || Inhibit) || !Valid(variant is 1 or 3 or SmallDock.Variant,variant==SmallDock.Variant))throw new InvalidDataException("Invalid dock state");
        Span<byte> data=stackalloc byte[Size];
        data[0]=(byte)variant;
        data[1]=(byte)((Closing?1:0)|(Cycling?2:0)|(ReturnHome?4:0)|((int)Landing<<3)|(Anchored?32:0)|(Inhibit?64:0));
        if(variant==SmallDock.Variant)data[1]|=LongStroke;
        BinaryPrimitives.WriteDoubleLittleEndian(data[2..],Extension);
        BinaryPrimitives.WriteDoubleLittleEndian(data[10..],Closed);
        BinaryPrimitives.WriteDoubleLittleEndian(data[18..],Target);
        BinaryPrimitives.WriteDoubleLittleEndian(data[26..],Minimum);
        BinaryPrimitives.WriteDoubleLittleEndian(data[34..],Maximum);
        BinaryPrimitives.WriteDoubleLittleEndian(data[42..],Speed);
        BinaryPrimitives.WriteDoubleLittleEndian(data[50..],Setpoint);
        string prefix=Strip(text);
        if(Anchored){
            Span<byte> xyz=stackalloc byte[SiteSize];
            BinaryPrimitives.WriteDoubleLittleEndian(xyz,Site.X);
            BinaryPrimitives.WriteDoubleLittleEndian(xyz[8..],Site.Y);
            BinaryPrimitives.WriteDoubleLittleEndian(xyz[16..],Site.Z);
            prefix+=SiteMarker+Convert.ToBase64String(xyz);
        }
        return prefix+Marker+Convert.ToBase64String(data);
    }

    public static bool TryRead(string? text,int variant,out DockSave state)
    {
        state=default;
        if(text==null || (uint)variant>SmallDock.Variant || Strip(text).Length==text.Length)return false;
        Span<byte> data=stackalloc byte[Size];
        if(!Convert.TryFromBase64Chars(text.AsSpan(^Encoded),data,out int count) ||
            count!=Size || data[0]!=variant || (variant!=SmallDock.Variant && data[1]>(variant is 4 or 5?7:127)))return false;
        var saved=new DockSave(BinaryPrimitives.ReadDoubleLittleEndian(data[2..]),
            BinaryPrimitives.ReadDoubleLittleEndian(data[10..]),BinaryPrimitives.ReadDoubleLittleEndian(data[18..]),
            BinaryPrimitives.ReadDoubleLittleEndian(data[26..]),BinaryPrimitives.ReadDoubleLittleEndian(data[34..]),
            BinaryPrimitives.ReadDoubleLittleEndian(data[42..]),BinaryPrimitives.ReadDoubleLittleEndian(data[50..]),
            (data[1]&1)!=0,(data[1]&2)!=0,(data[1]&4)!=0){
                Landing=(LandingMode)((data[1]>>3)&3),Anchored=(data[1]&32)!=0,Inhibit=(data[1]&64)!=0};
        if(saved.Anchored){
            int start=text.Length-Encoded-Marker.Length-SiteEncoded;
            Span<byte> xyz=stackalloc byte[SiteSize];
            if(start<SiteMarker.Length || !text.AsSpan(start-SiteMarker.Length,SiteMarker.Length).SequenceEqual(SiteMarker) ||
                !Convert.TryFromBase64Chars(text.AsSpan(start,SiteEncoded),xyz,out int n) || n!=SiteSize)return false;
            saved=saved with{Site=(BinaryPrimitives.ReadDoubleLittleEndian(xyz),
                BinaryPrimitives.ReadDoubleLittleEndian(xyz[8..]),BinaryPrimitives.ReadDoubleLittleEndian(xyz[16..]))};
        }
        if(!saved.Valid(variant is 1 or 3 or SmallDock.Variant,variant==SmallDock.Variant))return false;
        if(variant==SmallDock.Variant && (data[1]&LongStroke)==0){
            if(saved.Maximum>TelescopingArm.MaxStroke || saved.Extension>TelescopingArm.MaxStroke)return false;
            if(saved.Minimum==0 && saved.Maximum==TelescopingArm.MaxStroke)
                saved=saved with { Maximum=SmallDock.MaxStroke,
                    Setpoint=saved.Setpoint==saved.Maximum?SmallDock.MaxStroke:saved.Setpoint };
        }
        state=saved;
        return true;
    }
}
