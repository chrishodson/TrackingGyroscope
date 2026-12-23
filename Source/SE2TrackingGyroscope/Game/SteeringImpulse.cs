using System.Reflection;
using System.Runtime.CompilerServices;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Physics.Data;
using SE2Core;

namespace SE2TrackingGyroscope.Game;

internal static partial class SteeringDrive
{
    private static readonly ImpulseWindow<Scene, DEntity> Impulses = new();
    private static IAngularConsumer? angularConsumer;

    private interface IAngularConsumer
    {
        void Run(Scene world, DEntity grid, in RigidBodyMassProperties mass,
            in WorldTransform pose, Writable<RigidBodyData> body);
    }

    // T is the game's private ActiveGridGyroscopeData. Re-read the live slot
    // after the job barrier, including a first-tick deferred component addition.
    private sealed class AngularConsumer<T>(MethodInfo method) : IAngularConsumer where T : unmanaged
    {
        private delegate void Apply(in T active, in RigidBodyMassProperties mass,
            in WorldTransform pose, Writable<RigidBodyData> body);
        private readonly Apply apply = method.CreateDelegate<Apply>();

        public void Run(Scene world, DEntity grid, in RigidBodyMassProperties mass,
            in WorldTransform pose, Writable<RigidBodyData> body)
        {
            ref readonly var active = ref new EntityData<T>(world).TryGetReadPtr(grid);
            if (Unsafe.IsNullRef(in active)) throw new InvalidOperationException("Missing gyro impulse");
            apply(in active, in mass, in pose, body);
        }
    }

    private static void DeclareImpulsePath(Feature f, Type type, Type? active)
    {
        if (active != null && f.NeedMethod(type, "ApplyAngularImpulseAngular") is MethodInfo method)
            f.Need("native angular impulse consumer", () =>
                (angularConsumer = Activator.CreateInstance(typeof(AngularConsumer<>).MakeGenericType(active),
                    method) as IAngularConsumer) != null);
        f.NeedMethod(typeof(EntityData<RigidBodyMassProperties>), "TryGetReadPtr");
        f.Prefix(typeof(Session), "Update", typeof(SteeringDrive), nameof(BeginImpulseTick), args: [typeof(bool)]);
        f.Prefix(type, "ApplyAngularImpulseTarget", typeof(SteeringDrive), nameof(ApplyRateImpulse));
    }

    // Session.Update wraps exactly one Scene.Tick. Hooks.AfterUpdate closes
    // this window even when a zero solve removed the slot and no apply job ran.
    private static void BeginImpulseTick(Session __instance)
    {
        if (Options.DryRun || !ReferenceEquals(__instance, Hooks.Server)) return;
        lock (Sync) Impulses.Begin(__instance.Scene);
    }

    // Generated application stubs pass the actual component references from
    // the same row as the writable body. Never match copied values or cache pointers.
    private static bool SameComponent<T>(Scene world, DEntity grid, in T argument) where T : unmanaged
    {
        ref readonly var current = ref new EntityData<T>(world).TryGetReadPtr(grid);
        return ImpulseWindow<Scene, DEntity>.SameStorage(in current, in argument);
    }

    private static bool ApplyRateImpulse(in RigidBodyMassProperties massProperties,
        in WorldTransform worldTransform, Writable<RigidBodyData> body)
    {
        lock (Sync)
        {
            if (!Impulses.Pending || Impulses.World is not { } world) return true;
            var grid = Impulses.Grid;
            bool matched = false;
            try
            {
                if (!SameComponent(world, grid, in massProperties) ||
                    !SameComponent(world, grid, in worldTransform)) return true;
                matched = true;
                bool live = ReferenceEquals(scene, world) && grid == gridId &&
                    Hooks.Server is { IsUnloading: false } server && ReferenceEquals(server.Scene, world) &&
                    !manual && !paused && SteeringSafety.Apply(Options.DryRun, Gate.Phase, Available);
                var route = Impulses.Consume(matched, live);
                if (route == ImpulseRoute.Angular)
                {
                    if (capture != null)
                    {
                        massKey = Key(massProperties);
                        Applying(in massProperties, in worldTransform, body);
                        row.Consumer = "angular";
                    }
                    angularConsumer!.Run(world, grid, in massProperties, in worldTransform, body);
                }
                else if (capture != null) row.Consumer = "cancelled";
                return false;
            }
            catch (Exception e)
            {
                Fault(e);
                return !matched; // Never retry a matched impulse after a partial application.
            }
        }
    }
}
