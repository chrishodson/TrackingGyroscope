using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;
using SE2TrackingGyroscope;
using SE2TrackingGyroscope.Game;

// Resolve math types in place, without copying game DLLs to the test folder.
var game = Path.GetFullPath(args.Single());
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var path = Path.Combine(game, name.Name + ".dll");
    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};
CheckPoses();
var state = new Designations<object>();
var a = new object();
var b = new object();
var first = state.Observe(a);
var second = state.Observe(b);
Check(first.Id != second.Id && !first.Designated && !second.Designated, "Distinct, initially vanilla");
Check(state.Set(a, first.Id, true) && first.Designated && !second.Designated, "Designate A alone");
Check(state.Set(b, second.Id, true) && state.Set(a, first.Id, false) &&
    !first.Designated && second.Designated, "Remove A designation independently");
state.Remove(b);
Check(state.Find(b) == null && !state.Set(b, second.Id, true), "Reject removed block");
var replacement = state.Observe(b);
Check(!state.Set(b, second.Id, true) && !replacement.Designated, "Reject stale identity after reuse");
Check(new Designations<object>().Find(a) == null, "New session starts empty");

[MethodImpl(MethodImplOptions.NoInlining)]
static void CheckPoses()
{
    var quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
    var grid = new WorldTransform(new Vector3D(10000000, 25, 0), quarter);
    var straight = MountedPose.From(new RelativeTransform(Vector3.Zero, Quaternion.Identity), grid);
    var sideways = MountedPose.From(new RelativeTransform(Vector3.UnitX, quarter), grid);
    Check((straight.Forward + Vector3.UnitX).Length() < 1e-5 &&
        (sideways.Forward - Vector3.UnitZ).Length() < 1e-5, "Independent world axes on rotated grid");
    Check((sideways.Position - new Vector3D(10000000, 25, -1)).Length() < 1e-5,
        "World position includes rotated mounting offset");
    var tilted = MountedPose.From(new RelativeTransform(Vector3.Zero,
        Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2)), grid);
    Check((tilted.Forward - Vector3.UnitY).Length() < 1e-5, "Noncommuting rotations use block then grid");
}

static void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException(label);
    Console.WriteLine($"PASS  {label}");
}
