using System;
using System.Collections.Generic;
using Keen.VRage.Library.Mathematics;

namespace HaxCollars.Game;

internal sealed class PortSpec
{
    internal static readonly Guid WalkBase=new("f63956fb-5cd4-5638-9268-d5075c011478"),
        WalkHead=new("e7e6e166-f390-5565-bc80-6f97e38259cd"),
        FlyBase=new("daef4495-13cc-55e0-b940-2c8bb876bfe9"),
        FlyHead=new("94f469dc-824f-5098-8b18-eef22eb688b0");
    internal static PortSpec? Find(Guid id)=>id==WalkBase?walk:id==WalkHead?walkHead:id==FlyBase?fly:id==FlyHead?flyHead:null;
    // Model IDs must be initialized before the four specs construct their parts.
    // Same axial relief as the static ring hulls in collars.py.
    internal const float FlyInset=.025f;
    internal const int LastKey=3;
    static readonly (Guid Normal,Guid Lit)[] keys=[
        (new("399874dd-cb44-5765-8a1b-236a2bcf35e4"),new("eb381354-838b-5dc2-a2cb-f56bde2ec0dc")), // Park
        (new("03083e21-e983-5655-be9b-ae0d650804a8"),new("a33214bc-2050-58d9-b221-94337fb27247")), // Spin
    ];
    static readonly PortSpec walk=new(false,false),walkHead=new(true,false),fly=new(false,true),flyHead=new(true,true);
    internal readonly Guid Passage,LitGate;
    internal Guid Lit(Piece p)=>IsKey(p)?keys[Math.Abs(p.Side)-2].Lit:LitGate;
    internal static bool IsKey(Piece p)=>Math.Abs(p.Side)>=2;
    static float KeyX(int key)=>(2.5f-Math.Abs(key))*.168f;
    internal readonly bool Moving;
    internal readonly float Height,Width;
    internal bool Walk=>Width>.5f;
    internal readonly record struct Piece(int Side,Guid Model,Vector3 Size,Vector3 Centre,Vector3 Stroke,bool Gate);
    internal readonly List<Piece> Parts=new();
    internal int Count=>Parts.Count;
    PortSpec(bool moving,bool compact){
        Moving=moving;
        LitGate=new(compact?"ec19135d-c462-5ea6-9123-8cef39820bf8":"5a16646e-c152-5cdc-9f9e-3486d66b7a80");
        Passage=new(compact?"44ae45bc-2bb6-5fc8-a247-f26552c0bcf9":"1005ab36-346c-5f35-a332-738f52a24982");
        Guid door=new(compact?"3e0b8a59-79c5-54f7-b3d3-65a1c24a3330":"f6c8f4f0-f3e7-5858-9d2a-2e86292ac0a6"),
             deck=new(compact?"53008ad0-ac07-54ae-be95-8da04f9a8a8e":"f559bddb-2b32-50fa-9eec-c8be34ad72aa"),
             jamb=new(compact?"be0425c4-2b8e-583a-8737-ffceb564ac9a":"5e51f2a8-08c2-5738-94c6-74d426dc5685");
        float x=Height=compact?.5f:1.25f;
        float y=Width=compact?.5f:.75f;
        float inset=compact?FlyInset:0;
        // Only the stationary walk-through core extends 250 mm per end.
        float end=!moving&&!compact?1.5f:y+.5f, post=compact?1.1f:1.35f, bore=compact?1.36f:1.51f;
        foreach(int s in new[]{-1,1})foreach(int k in new[]{-1,1}){
            // Two telescoping sections per half fit inside each 0.5 m pocket.
            float leaf=compact?.5f:.375f;
            // Only the outside edge of the one-piece fly-through leaf
            // reaches the end face when parked inside its pocket.
            float solid=moving&&compact?leaf-inset:leaf;
            for(int j=0;j<(compact?1:2);j++)
                Parts.Add(new(s,door,new(2*x,solid,.074f),new(0,k*(j*leaf+.5f*solid),s*((moving?2.82f:1.5f)+j*.078f)),new(0,k*(y-j*leaf),0),true));
            if(moving){
                // Overlap both sockets without ending flush with the outer socket.
                Vector3 stroke=new(0,0,-s*.595f);
                Parts.Add(new(s,deck,new(.05f,2*y+.10f,.6f),new(k*(x+.028f),0,s*2.475f),stroke,false));
                Parts.Add(new(s,jamb,new(2*x,.05f,.6f),new(0,k*(y+.028f),s*2.475f),stroke,false));
                Parts.Add(new(s,default,new(.05f,2*y+.10f,.70f),new(k*(x+.025f),0,s*2.52f),default,false));
                Parts.Add(new(s,default,new(2*x,.05f,.70f),new(0,k*(y+.025f),s*2.52f),default,false));
            }else{
                float rim=compact?1.5f:x+.5f;
                Parts.Add(new(s,default,new(rim-x,.225f,2*(y+.5f)),new(k*(x+rim)/2,s*(end-.1125f),0),default,false));
                // The walk-through model now owns both end lintels in its static hull.
                if(compact)Parts.Add(new(s,default,new(2*x,.225f,bore-y),new(0,s*(end-.1125f),k*(bore+y)/2),default,false));
            }
            float outside=moving?x+.5f:post, width=moving?end-inset:y+.11f;
            float depth=moving?.13f:.299f, z=s*(moving?2.935f:1.4395f);
            Parts.Add(new(s,default,new(outside-x,2*width,depth),new(k*(x+outside)/2,0,z),default,false));
            Parts.Add(new(s,default,new(2*x,width-y,depth),new(0,k*(width+y)/2,z),default,false));
            if(k==-1){
                float widthOfPost=moving?.5f-inset:.5f;
                float near=moving?2.17f:bore, far=moving?3f:compact?1.78f:1.59f;
                Parts.Add(new(s,default,new(moving?2*x:2*post,widthOfPost,far-near),new(0,-y-widthOfPost/2,s*(near+far)/2),default,false));
            }
        }
        if(!moving)foreach(int sign in new[]{-1,1})
            for(int key=2;key<=LastKey;key++)
                Parts.Add(new(sign*key,keys[key-2].Normal,new(.134f,.226f,.036f),new(KeyX(key),y+.145f,sign*1.259f),default,false));
        float floor=compact?-1.133f:-1.288f;
        if(moving){
            foreach(int sign in new[]{-1,1})
                Parts.Add(new(sign,default,new(.066f,2*end-.07f,1.098f),new(floor,0,sign*2.446f),default,false));
        }else Parts.Add(new(0,default,new(.066f,2*end-.07f,compact?3.54f:3.24f),new(floor,0,0),default,false));
    }
    // Pick from the bore, at the actual key face ahead of the jamb.
    internal double KeyHit(Vector3D a,Vector3D b,int key){
        double dz=b.Z-a.Z;
        int sign=Math.Sign(key);
        if(Moving || dz*sign<=0 || Math.Abs(key) is <2 or >LastKey)return double.PositiveInfinity;
        double t=(.125+sign*1.238-a.Z)/dz;
        if(t<=0||t>1)return double.PositiveInfinity;
        double x=a.X+(b.X-a.X)*t-.125, y=a.Y+(b.Y-a.Y)*t-.125;
        return Math.Abs(x-KeyX(key))<=.067 && Math.Abs(y-Width-.145)<=.113?t:double.PositiveInfinity;
    }
    internal double Hit(Vector3D a,Vector3D b,int side,float phase){
        double dz=b.Z-a.Z;
        if(Math.Abs(dz)<1e-9)return double.PositiveInfinity;
        // The door plane remains an interaction target when the leaves
        // are inside their pockets. This adds no solid body to the opening.
        if(Transfer.Gates(phase)>0){
            double t=(.125+side*(Moving?2.82:1.5)-a.Z)/dz;
            if(t>0&&t<=1&&Math.Abs(a.X+(b.X-a.X)*t-.125)<=Height &&
                Math.Abs(a.Y+(b.Y-a.Y)*t-.125)<=Width)return t;
        }
        double best=double.PositiveInfinity;
        foreach(var p in Parts){
            if(!p.Gate||p.Side!=side)continue;
            double t=(.125+p.Centre.Z-Math.Sign(dz)*p.Size.Z/2-a.Z)/dz;
            if(!(t>0&&t<=1&&t<best))continue;
            double x=Math.Abs(a.X+(b.X-a.X)*t-.125);
            double y=a.Y+(b.Y-a.Y)*t-.125;
            double centre=p.Centre.Y+(phase*side>0?Transfer.Gates(phase)*p.Stroke.Y:0);
            if(x<=Height&&Math.Abs(y)<Width&&Math.Abs(y-centre)<=p.Size.Y/2)best=t;
        }
        return best;
    }
    internal Vector3 Offset(int index,TransferPose pose)=>Offset(index,IsKey(Parts[index])?0:pose.At(Parts[index].Side));
    internal Vector3 Offset(int index,float phase){
        var p=Parts[index];
        float t=phase*p.Side<=0?0:p.Gate?Transfer.Gates(phase):Transfer.Bridge(phase);
        return new Vector3(.125f)+p.Centre+p.Stroke*t;
    }
    internal Vector3 VisualOffset(int index,TransferPose pose){
        var point=Offset(index,pose);
        var piece=Parts[index];
        if(Moving&&!Walk&&piece.Gate)point.Y+=Math.Sign(piece.Centre.Y)*FlyInset/2;
        return point;
    }
    internal static IEnumerable<Vector3> Hull(Vector3 size){
        for(int i=0;i<8;i++)yield return new((i%2==0?-.5f:.5f)*size.X,(i%4<2?-.5f:.5f)*size.Y,(i<4?-.5f:.5f)*size.Z);
    }
}
