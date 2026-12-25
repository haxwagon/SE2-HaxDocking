// compat-host <plugin.dll> <Game2Dir>
// Loads the game build's assemblies and the plugin into this process (nothing of the game runs),
// then calls SE2Core.Compat.RunOffline() inside the plugin and prints its report.
// Exit: 0 ran, 2 usage, 3 plugin not on SE2Core, 4 the check itself crashed.
using System.Reflection;
using System.Runtime.Loader;

if (args.Length < 2)
{
    Console.Error.WriteLine("usage: compat-host <plugin.dll> <Game2Dir>");
    return 2;
}
string plugin = Path.GetFullPath(args[0]);
string game = Path.GetFullPath(args[1]);
string pluginDir = Path.GetDirectoryName(plugin)!;

// Plugin-local dependencies (0Harmony) first, then the game folder.
AssemblyLoadContext.Default.Resolving += (ctx, name) =>
{
    foreach (var dir in new[] { pluginDir, game })
    {
        string path = Path.Combine(dir, name.Name + ".dll");
        if (File.Exists(path))
            return ctx.LoadFromAssemblyPath(path);
    }
    return null;
};

// Load every game assembly up front so lookups by type name (AccessTools.TypeByName) see them all,
// exactly as they would in the running game.
foreach (var dll in Directory.GetFiles(game, "*.dll"))
{
    string n = Path.GetFileNameWithoutExtension(dll);
    if (!(n.StartsWith("VRage", StringComparison.Ordinal) || n.StartsWith("Game2", StringComparison.Ordinal) || n.StartsWith("Keen", StringComparison.Ordinal)))
        continue;
    try { AssemblyLoadContext.Default.LoadFromAssemblyPath(dll); }
    catch { /* native or duplicate - irrelevant for type lookups */ }
}

Assembly asm;
try { asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(plugin); }
catch (Exception ex)
{
    Console.WriteLine($"CRASH|plugin did not load: {ex.Message}");
    return 4;
}

var compat = asm.GetType("SE2Core.Compat");
if (compat?.GetMethod("RunOffline") is not MethodInfo run)
{
    Console.WriteLine("NOCORE|plugin does not use SE2Core - only the rebuild check applies");
    return 3;
}
try
{
    Console.Write((string)run.Invoke(null, null)!);
    // Exercise actual game vectors against both stations on both fixed cores.
    var type=asm.GetType("HaxCollars.Game.PortSpec",true)!;
    const BindingFlags hidden=BindingFlags.NonPublic|BindingFlags.Static;
    var hit=type.GetMethod("KeyHit",BindingFlags.NonPublic|BindingFlags.Instance)!;
    var vector=hit.GetParameters()[0].ParameterType;
    object Point(double x,double y,double z)=>Activator.CreateInstance(vector,x+.125,y+.125,z+.125)!;
    foreach(bool walk in new[]{true,false}){
        var spec=type.GetField(walk?"walk":"fly",hidden)!.GetValue(null);
        var head=type.GetField(walk?"walkHead":"flyHead",hidden)!.GetValue(null);
        var moving=(System.Collections.IEnumerable)type.GetField("Parts",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(head)!;
        double limit=walk?1.25:.975;
        foreach(var piece in moving){
            double Y(string property){
                object v=piece.GetType().GetProperty(property)!.GetValue(piece)!;
                return (float)v.GetType().GetField("Y")!.GetValue(v)!;
            }
            // Linear travel reaches its axial extremum at a stroke endpoint.
            double y=Y("Centre"), h=Y("Size")/2;
            if(Math.Max(Math.Abs(y),Math.Abs(y+Y("Stroke")))+h>limit+.00001)
                throw new InvalidOperationException("Moving collar collides with adjacent end face");
        }
        Console.WriteLine($"OK|{(walk?"Walk":"Fly")} ring collision clears both stacking planes");
        var pieces=(System.Collections.IEnumerable)type.GetField("Parts",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(spec)!;
        var visibleKeys=new HashSet<int>();
        foreach(var p in pieces){
            var k=(int)p.GetType().GetProperty("Side")!.GetValue(p)!;
            if(Math.Abs(k)>1&&(Guid)p.GetType().GetProperty("Model")!.GetValue(p)! != Guid.Empty)visibleKeys.Add(k);
        }
        if(!visibleKeys.SetEquals(new[]{-3,-2,2,3}))throw new InvalidOperationException("Missing collar key model");
        var gate=type.GetMethod("Hit",BindingFlags.NonPublic|BindingFlags.Instance)!;
        foreach(int s in new[]{-1,1})foreach(float phase in new[]{0f,1.6f,2f}){
            double Ray(double x)=>(double)gate.Invoke(spec,new object[]{Point(x,0,0),Point(x,0,s*2),s,phase*s})!;
            if(!(Ray(.1) is >0 and <1)||double.IsFinite(Ray(1.3)))throw new InvalidOperationException("Doorway hit");
        }
        foreach(int sign in new[]{-1,1})foreach(int key in new[]{2,3}){
            double x=(2.5-key)*.168,y=(walk?.75:.5)+.145;
            double Trace(double lateral,double start,double end)=>(double)hit.Invoke(spec,
                new object[]{Point(lateral,y,start*sign),Point(lateral,y,end*sign),sign*key})!;
            if(!(Trace(x,0,2) is >0 and <1)||double.IsFinite(Trace(-x,0,2))||
                double.IsFinite(Trace(x,2,0))||double.IsFinite(Trace(x,0,1)))
                throw new InvalidOperationException("Incorrect motor key picking");
        }
    }
    var motor=asm.GetType("HaxCollars.MotorState",true)!;
    foreach(string value in new[]{"L0","L-3.25","L2","L61","LNaN"}){
        var state=motor.GetMethod("Read",hidden)!.Invoke(null,new object[]{"|HaxCollars1="+value});
        if((state!=null)!=(value is "L0" or "L-3.25" or "L2"))throw new InvalidOperationException("Invalid parked speed");
        if(state!=null && (string?)motor.GetMethod("Encode",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(state,null)!="|HaxCollars1="+value)
            throw new InvalidOperationException("Lost parked speed");
    }
    Console.WriteLine("OK|Crew collar key rays and parked speed round trips");
    return 0;
}
catch (TargetInvocationException ex)
{
    Console.WriteLine($"CRASH|{ex.InnerException?.GetType().Name}: {ex.InnerException?.Message}");
    return 4;
}
