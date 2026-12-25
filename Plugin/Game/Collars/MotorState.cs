using System;
using System.Globalization;

namespace HaxCollars;

internal sealed record MotorState(bool Locked,double Goal,double? Index)
{
    private const string Marker="|HaxCollars1=";
    internal string Encode()=>Marker+(Locked?"L":Index.HasValue?"P":"S")+
        (Index??Goal).ToString("R",CultureInfo.InvariantCulture);
    internal static string Strip(string? name){
        int n=name?.LastIndexOf(Marker,StringComparison.Ordinal)??-1;
        return n<0?name??"":name![..n];
    }
    internal static MotorState? Read(string? name){
        int n=name?.LastIndexOf(Marker,StringComparison.Ordinal)??-1;
        if(n<0||name==null)return null;
        var text=name.AsSpan(n+Marker.Length);
        if(text.Length is <2 or >32||!double.TryParse(text[1..],NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||
            !double.IsFinite(value))return null;
        return text[0] switch{
            'L' when Math.Abs(value)<=60=>new(true,value,null),
            'P' when value>=0&&value<360=>new(false,0,value),
            'S' when Math.Abs(value)<=60=>new(false,value,null),
            _=>null
        };
    }
}
