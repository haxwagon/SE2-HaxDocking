using System.Buffers.Binary;

namespace Hax.Docking;

// Immutable hand-off between simulation and the parallel entity serializer.
// The target of the current drive and the terminal's editable setpoint differ.
public readonly record struct DockSave(double Extension,double Closed,double Target,double Minimum,
    double Maximum,double Speed,double Setpoint,bool Closing,bool Cycling,bool ReturnHome)
{
    public static DockSave Capture(DockMotion drive,double setpoint,bool returnHome) =>
        new(drive.Position,drive.Closed,drive.Target,drive.Minimum,drive.Maximum,drive.Speed,
            setpoint,drive.Closing,drive.Cycling,returnHome);
    public bool Valid(bool telescoping) =>
        Minimum>=0 && Minimum<=Extension && Extension<=Maximum &&
        Maximum<=(telescoping?TelescopingArm.MaxStroke:0) &&
        Target>=Minimum && Target<=Maximum && Setpoint>=Minimum && Setpoint<=Maximum &&
        Speed>0 && Speed<=TelescopingArm.MaxSpeed && Closed>=0 && Closed<=1 &&
        (!Cycling || Target==Extension && Closed!=(Closing?1:0)) &&
        (!ReturnHome || telescoping && !Closing && Minimum==0 && Target==Extension);

    // A connector has no mod storage in this SDK. Attach one bounded record
    // to the serialized diagnostic string, never to its terminal display name.
    const string Marker="|HaxDock1:";
    const int Size=2+7*sizeof(double);
    const int Encoded=4*((Size+2)/3);

    public static string Strip(string text)
    {
        int i=text.Length-Encoded-Marker.Length;
        return i>=0 && text.AsSpan(i,Marker.Length).SequenceEqual(Marker) ? text[..i] : text;
    }

    public string Write(string text,int variant)
    {
        if((uint)variant>5 || !Valid(variant is 1 or 3))throw new InvalidDataException("Invalid dock state");
        Span<byte> data=stackalloc byte[Size];
        data[0]=(byte)variant;
        data[1]=(byte)((Closing?1:0)|(Cycling?2:0)|(ReturnHome?4:0));
        BinaryPrimitives.WriteDoubleLittleEndian(data[2..],Extension);
        BinaryPrimitives.WriteDoubleLittleEndian(data[10..],Closed);
        BinaryPrimitives.WriteDoubleLittleEndian(data[18..],Target);
        BinaryPrimitives.WriteDoubleLittleEndian(data[26..],Minimum);
        BinaryPrimitives.WriteDoubleLittleEndian(data[34..],Maximum);
        BinaryPrimitives.WriteDoubleLittleEndian(data[42..],Speed);
        BinaryPrimitives.WriteDoubleLittleEndian(data[50..],Setpoint);
        return Strip(text)+Marker+Convert.ToBase64String(data);
    }

    public static bool TryRead(string? text,int variant,out DockSave state)
    {
        state=default;
        if(text==null || (uint)variant>5 || Strip(text).Length==text.Length)return false;
        Span<byte> data=stackalloc byte[Size];
        if(!Convert.TryFromBase64Chars(text.AsSpan(^Encoded),data,out int count) ||
            count!=Size || data[0]!=variant || data[1]>7)return false;
        var saved=new DockSave(BinaryPrimitives.ReadDoubleLittleEndian(data[2..]),
            BinaryPrimitives.ReadDoubleLittleEndian(data[10..]),BinaryPrimitives.ReadDoubleLittleEndian(data[18..]),
            BinaryPrimitives.ReadDoubleLittleEndian(data[26..]),BinaryPrimitives.ReadDoubleLittleEndian(data[34..]),
            BinaryPrimitives.ReadDoubleLittleEndian(data[42..]),BinaryPrimitives.ReadDoubleLittleEndian(data[50..]),
            (data[1]&1)!=0,(data[1]&2)!=0,(data[1]&4)!=0);
        if(!saved.Valid(variant is 1 or 3))return false;
        state=saved;
        return true;
    }
}
