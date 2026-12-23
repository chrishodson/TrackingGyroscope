using System.Reflection;
using System.Runtime.Loader;
using Keen.VRage.Core;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Physics.Data;

// Exercise the installed consumer against a stack-local synthetic body only.
internal static class NativeImpulseChecks
{
    private delegate void Apply<T>(in T active, in RigidBodyMassProperties mass,
        in WorldTransform pose, Writable<RigidBodyData> body) where T : unmanaged;

    internal static void Run(string game, Action<bool,string> check)
    {
        var type = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game, "Game2.Simulation.dll"))
            .GetType("Keen.Game2.Simulation.WorldObjects.CubeGrids.Movement.GridGyroscopesComponent", true)!;
        var method = type.GetMethod("ApplyAngularImpulseAngular", BindingFlags.Static | BindingFlags.NonPublic)!;
        typeof(NativeImpulseChecks).GetMethod(nameof(Exercise), BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(method.GetParameters()[0].ParameterType.GetElementType()!)
            .Invoke(null, [method, check]);
    }

    private static unsafe void Exercise<T>(MethodInfo method, Action<bool,string> check) where T : unmanaged
    {
        var apply = method.CreateDelegate<Apply<T>>();
        var mass = new RigidBodyMassProperties {
            InvInertiaTensor = new Vector3(.001f,.00025f,.0005f),
            InertiaMajorAxisRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .6f)
        };
        var pose = WorldTransform.Identity;
        var body = new RigidBodyData(Vector3.Zero, new Vector3(0,.014f,0));
        bool changed = false;
        var writable = new Writable<RigidBodyData>(&body, &changed);
        var delta = new Vector3(.001f,0,0);
        var impulse = mass.LocalAngularVelocityToAngularImpulseLocal(in delta);
        check(Math.Abs(impulse.Y) > .01f, "Asymmetric inertia needs an axial impulse for pure swing");
        object slot = default(T);
        var field = typeof(T).GetField("ComputedGyroscopePerFrame")!;
        field.SetValue(slot, impulse);
        apply((T)slot, mass, pose, writable);
        check(changed && (body.AngularVelocity - new Vector3(.001f,.014f,0)).Length() < 1e-7f,
            "Native angular consumer produces pure swing and preserves existing roll");
        field.SetValue(slot, -impulse);
        apply((T)slot, mass, pose, writable);
        check((body.AngularVelocity - new Vector3(0,.014f,0)).Length() < 1e-7f,
            "Opposite braking impulse stops swing without injecting roll");
        changed = false;
        apply(default, mass, pose, writable);
        check(!changed, "Native zero impulse leaves synthetic body untouched");
    }
}
