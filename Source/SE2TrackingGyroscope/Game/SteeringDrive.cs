using System.Reflection;
using System.Text.Json;
using Keen.Game2.Client.GameSystems.CameraSystems.Modes;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.DCS.Components;
using Keen.Game2.Client.GameSystems.PlayerControl.PlayerInput.InputHandlers;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Movement;
using Keen.Game2.Simulation.WorldObjects.Movement;
using Keen.Game2.Simulation.WorldObjects.Shared.Movement;
using Keen.VRage.Core;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Physics.Data;
using SE2Core;

namespace SE2TrackingGyroscope.Game;

// A powered test requires an explicit local opt-in before launch. No setting can arm a block.
internal sealed record SteeringOptions
{
    public bool DryRun { get; init; } = true;
    public bool Diagnostics { get; init; } = true;
    public bool PilotDiagnostics { get; init; }
    public double Deadband { get; init; } = .02;

    internal static SteeringOptions Read()
    {
        try
        {
            string path = Path.Combine(Path.GetDirectoryName(typeof(SteeringDrive).Assembly.Location)!, "steering.json");
            if (File.Exists(path) && JsonSerializer.Deserialize<SteeringOptions>(File.ReadAllText(path))
                is { Deadband: >= 0 and <= .1 } settings) return settings;
        }
        catch (Exception e) { Log.Write($"Steering config rejected: {e.GetType().Name}"); }
        return new();
    }
}

// Only value data from the validated server grid crosses into physics jobs.
// Scene identity is checked separately because DEntity is only unique within its scene.
internal static partial class SteeringDrive
{
    internal const double StepSeconds = 1d / 60; // Both native paths integrate impulses at 60 Hz.
    private static readonly object Sync = new();
    private static readonly SteeringGate Gate = new();
    private static readonly PilotIntent Intent = new();
    private static long clientUpdate;
    private static readonly RateController Rates = new();
    private static readonly SteeringOptions Options = SteeringOptions.Read();
    private static Feature feature = null!;
    private static FieldInfo? jobScene, inputs;
    private static DrivePhase reported;
    private static IRateJob? rateJob;

    // Close over the private EntityData<T> parameter once. No dynamic dispatch in the solver.
    private interface IRateJob
    {
        void Run(DEntity grid, WorldTransform pose, AngularControlData rate, in RigidBodyData body,
            in RigidBodyMassProperties mass, in MaxTorqueData limit, object data, in MovementData movement);
    }

    private sealed class RateJob<T>(MethodInfo method) : IRateJob
    {
        private delegate void Solve(DEntity grid, WorldTransform pose, AngularControlData rate,
            in RigidBodyData body, in RigidBodyMassProperties mass, in MaxTorqueData limit,
            T data, in MovementData movement);
        private readonly Solve solve = method.CreateDelegate<Solve>();
        public void Run(DEntity grid, WorldTransform pose, AngularControlData rate, in RigidBodyData body,
            in RigidBodyMassProperties mass, in MaxTorqueData limit, object data, in MovementData movement)
            => solve(grid, pose, rate, body, mass, limit, (T)data, movement);
    }
    private static Scene? scene;
    private static DEntity gridId;
    private static RelativeTransform mount;
    private static Vector3D centre;
    private static bool manual, paused = true;
    private static long pilotEpoch;
    internal static long? EngagementEpoch { get { lock (Sync) return manual ? null : pilotEpoch; } }
    private static long focusAt, issuedAt, lastJob, nextReport;
    private static string lastState = "Steering OFF";
    private static long lastOwner;
    private static string? refusal;
    private static long refusedUntil;

    internal static bool Available => feature?.On == true && Hooks.FeedbackAvailable;
    internal static long? Owner { get { lock (Sync) return Gate.Owner; } }
    internal static GridCoordinator ControlOn(Scene world, DEntity grid)
    {
        lock (Sync) return GridCoordinator.For(Gate.Owner, ReferenceEquals(scene, world), grid == gridId);
    }
    internal static bool? PoweredAlignment(long id)
    {
        lock (Sync)
        {
            if (Options.DryRun || Gate.Owner != id) return null;
            return Gate.Phase == DrivePhase.Active && Rates.Settled;
        }
    }
    internal static string Mode => Options.DryRun ? "DRY RUN" : "LIVE";
    internal static string Status(long id)
    {
        lock (Sync)
        {
            if (Gate.Owner != null && !Available) return "Steering unavailable";
            if (Gate.Owner == null && Environment.TickCount64 < refusedUntil && refusal != null) return refusal;
            return Gate.Owner != null && id != Gate.Owner ? "Steering standby" :
                id == lastOwner ? lastState : "Steering OFF";
        }
    }

    internal static void Declare(Feature parent)
    {
        feature = Feature.Define("AutomaticRotation", f =>
        {
            var type = typeof(GridGyroscopesComponent);
            GridWatch.Check(f);
            var active = type.GetNestedType("ActiveGridGyroscopeData", BindingFlags.NonPublic);
            f.Need("native gyro job data", () => active != null);
            if (active != null && f.NeedMethod(type, "ComputeTorqueAngular") is MethodInfo solver)
            {
                var data = typeof(EntityData<>).MakeGenericType(active);
                jobScene = f.NeedField(data, "_scene");
                f.Need("native rate solver", () =>
                {
                    rateJob = Activator.CreateInstance(typeof(RateJob<>).MakeGenericType(data), solver) as IRateJob;
                    return rateJob != null;
                });
            }
            f.NeedField(typeof(CockpitInputHandlerComponent), "_observedBlock");
            f.NeedField(typeof(CockpitInputHandlerComponent), "_players");
            foreach (var name in new[] { "_lookLeft", "_lookRight", "_lookUp", "_lookDown" })
            {
                var field = f.NeedField(typeof(CockpitInputHandlerComponent), name);
                f.Need($"digital cockpit input {name}", () => field?.FieldType == typeof(float));
            }
            f.Prefix(typeof(CockpitInputHandlerComponent), "ComputeReticlePositioning", typeof(SteeringDrive), nameof(BeforeReticle));
            f.Prefix(typeof(CockpitInputHandlerComponent), "UpdateRotationData", typeof(SteeringDrive), nameof(BeforeAngularInput));
            f.Postfix(typeof(CockpitInputHandlerComponent), "ComputeReticlePositioning", typeof(SteeringDrive), nameof(AfterReticle));
            inputs = f.NeedField(typeof(CockpitInputHandlerComponent), "_movementInputs");
            f.Postfix(typeof(CockpitInputHandlerComponent), "UpdateControlData", typeof(SteeringDrive), nameof(Input));
            f.Prefix(type, "ComputeTorqueAngular", typeof(SteeringDrive), nameof(Angular));
            DeclareImpulsePath(f, type, active);
            f.Prefix(type, "ComputeTorqueTarget", typeof(SteeringDrive), nameof(Target),
                pick: m => m.GetParameters().FirstOrDefault()?.ParameterType == typeof(DEntity));
        }, parent);
        Log.Write($"Steering {Mode}, default OFF, deadband={Options.Deadband}, diagnostics={Options.Diagnostics}");
    }

    internal static void Reject(string why)
    {
        lock (Sync)
        {
            refusal = "Steering OFF · " + why;
            refusedUntil = Environment.TickCount64 + 4000;
            Log.Write($"[Steer] Request rejected: {why}");
            if (DecidingPress != 0) KeyEvent(DecidingPress, $"rejected: {why}");
        }
    }

    internal static bool Arm(long id, Scene world, DEntity grid, DEntity client, long requestedEpoch)
    {
        lock (Sync)
        {
            if (manual || requestedEpoch != pilotEpoch)
            {
                Reject(manual ? "Manual input" : "Pilot or controller changed");
                return false;
            }
            if (HandoffPending()) { Reject("Handoff pending"); return false; }
            if (!Gate.Arm(id, Available && !grid.IsEmpty && !client.IsEmpty))
            {
                KeyEvent(DecidingPress, $"rejected: arm gate available={Available} emptyServer={grid.IsEmpty} emptyClient={client.IsEmpty}");
                return false;
            }
            pilotEpoch++; // Invalidate delayed keyboard requests across an ownership change.
            armedBy = DecidingPress;
            serverGrid = grid;
            boundScene = new(world);
            BindPilot(client);
            started = false;
            scene = world;
            gridId = grid;
            lastOwner = id;
            refusal = null;
            nextReport = focusAt = 0;
            paused = true;
            Rates.Reset();
            lastJob = Environment.TickCount64;
            State();
            return true;
        }
    }

    private static void State()
    {
        if (reported == Gate.Phase) return;
        Intent.Reset();
        reported = Gate.Phase;
        var label = Gate.Phase switch {
            DrivePhase.Interface => "UI paused",
            DrivePhase.Waiting => "Waiting",
            _ => "Active"
        };
        string value = $"Steering {Mode} · {label}";
        if (lastState == value) return;
        lastState = value;
        Log.Write($"[Steer] #{lastOwner} {value}");
        KeyEvent(armedBy, "phase changed");
    }

    internal static void Stop(string reason, long? only = null)
    {
        lock (Sync)
        {
            if (!Gate.CanRelease(only)) return;
            Impulses.Cancel();
            ReleaseTarget(reason);
            FinishRow(reason);
            Gate.Stop(reason);
            pilotEpoch++;
            Intent.Reset();
            reported = DrivePhase.Off;
            scene = null;
            gridId = default;
            centre = default;
            mount = default;
            Rates.Reset();
            lastState = $"Steering OFF · {reason}";
            Log.Write($"[Steer] #{lastOwner} {lastState}");
            if (armedBy != 0) KeyEvent(armedBy, $"ended: {reason}");
            armedBy = 0;
        }
    }

    internal static void Focus(bool allowed)
    {
        lock (Sync)
        {
            paused = !allowed;
            if (paused) Intent.Reset();
            focusAt = Environment.TickCount64;
            if (paused && Gate.Owner != null) Suspend(DrivePhase.Interface);
        }
    }

    private static void Suspend(DrivePhase why)
    {
        Impulses.Cancel();
        if (ownsTarget) ReleaseTarget("UI pause");
        if (capture != null && (Gate.Pending || row.Outcome == "skipped:plan not accepted"))
            row.Outcome = $"skipped:{why}";
        Rates.Reset();
        Gate.Hold(why);
        State();
    }

    internal static void EndPilotTick()
    {
        lock (Sync)
        {
            clientUpdate++;
            EndPilotTraceTick();
        }
    }

    internal static void Seated(CockpitInputHandlerComponent handler)
    {
        try
        {
            lock (Sync)
            {
                Intent.Reset();
                if (inputs?.GetValue(handler) is MovementInputs sample) Pilot(sample);
            }
        }
        catch (Exception ex) { Fault(ex); }
    }

    // Pilot data comes from the cockpit's input handler, never from torque or angular velocity.
    private static void Input(CockpitInputHandlerComponent __instance, MovementInputs ____movementInputs,
        CubeBlockComponent ____observedBlock, float ____lookLeft, float ____lookRight,
        float ____lookUp, float ____lookDown, bool __runOriginal)
    {
        if (!__runOriginal || !Hooks.CurrentCockpit(__instance)) return;
        try
        {
            Pilot(____movementInputs, "control", ____observedBlock,
                ____lookLeft != 0 || ____lookRight != 0 || ____lookUp != 0 || ____lookDown != 0);
        }
        catch (Exception e) { Fault(e); }
    }

    // Angular mode has a separate consumer and a smaller mouse coefficient.
    // Normalize only the takeover decision. Native flight receives its original values.
    private static void BeforeAngularInput(CockpitInputHandlerComponent __instance, MovementInputs ____movementInputs,
        CubeBlockComponent ____observedBlock, float ____lookLeft, float ____lookRight,
        float ____lookUp, float ____lookDown)
    {
        if (!Hooks.CurrentCockpit(__instance)) return;
        try
        {
            var definition = __instance.Definition;
            double scale = definition.TargetInput.AnalogCoefficient / (double)definition.AngularInput.AnalogCoefficient;
            if (!double.IsFinite(scale) || scale <= 0)
            {
                Stop("Invalid cockpit sensitivity");
                return;
            }
            Pilot(____movementInputs, "angular", ____observedBlock,
                ____lookLeft != 0 || ____lookRight != 0 || ____lookUp != 0 || ____lookDown != 0, scale);
        }
        catch (Exception e) { Fault(e); }
    }

    private static void Pilot(MovementInputs raw, string stage = "seat",
        CubeBlockComponent? block = null, bool digitalLook = false, double scale = 1)
    {
        lock (Sync)
        {
            var before = Gate.Phase;
            bool looking = block != null && PilotIntent.Looking(block.Data.Has<FreeLookActiveTag>(),
                block.Data.TryGet<ThirdPersonFreeLookData>(out var look) ? look.InputHeld : null);
            var decision = Intent.Evaluate(clientUpdate, stage is "reticle" or "angular", digitalLook, looking,
                Gate.Owner == null || !Blocked(Environment.TickCount64),
                raw.Pitch, raw.Yaw, raw.RollLeft, raw.RollRight, Options.Deadband, scale);
            bool deliberate = decision != PilotDecision.None;
            if (deliberate && !manual) pilotEpoch++;
            manual = deliberate;
            if (manual && Gate.Owner != null) Stop("Manual takeover");
            TraceDecision(stage, raw, decision, before);
        }
    }

    private static bool Blocked(long now) => paused || focusAt == 0 || now - focusAt > 200 ||
        !Hooks.InCockpit;

    public static void Prepare(long id, Scene world, DEntity grid, RelativeTransform local,
        Vector3D target, bool fresh)
    {
        lock (Sync)
        {
            if (Gate.Owner != id) return;
            long now = Environment.TickCount64;
            if (!Available || world != scene || grid != gridId) { Stop("Authority changed"); return; }
            if (manual) { Stop("Manual takeover"); return; }
            if (Gate.Pending) Rates.MissedSample();
            if (Gate.Pending && SteeringSafety.Expired(now, issuedAt))
            {
                Stop("Stale command");
                return;
            }
            bool blocked = Blocked(now);
            if (blocked && ownsTarget) ReleaseTarget("UI pause");
            if (!Gate.Tick(null, manual, blocked || HandoffPending(), fresh, StepSeconds))
            {
                lastJob = now;
                State();
                return;
            }
            if (now - lastJob > 500) { Stop("No fresh torque job"); return; }
            mount = local;
            centre = target;
            BeginTrace();
            issuedAt = now;
            State();
        }
    }

    private static void Angular(DEntity grid, WorldTransform transform, ref AngularControlData angularData,
        in RigidBodyData rigidBodyData, in RigidBodyMassProperties massData, in MaxTorqueData maxTorqueData,
        object gridGyros)
    {
        lock (Sync)
        {
            ObserveJob(grid, transform, massData, rigidBodyData.AngularVelocity, gridGyros, null);
            if (!Gate.Pending || grid != gridId) return;
            try
            {
                var route = Route(grid, gridGyros);
                if (route == TorqueRoute.Vanilla) return;
                if (Plan(transform, rigidBodyData.AngularVelocity, massData, maxTorqueData.MaxTorque,
                    "angular") is not { } plan || route != TorqueRoute.Rate) return;
                var local = WorldTransform.TransformDirectionInv((Vector3)plan.Desired, transform);
                if (SteeringSafety.Apply(Options.DryRun, Gate.Phase, Available))
                {
                    angularData.TargetAngularVelocity = local;
                    if (capture != null) row.Outcome = "consumed:angular rate argument";
                }
            }
            catch (Exception e) { Fault(e); }
        }
    }

    private static TorqueRoute Route(DEntity grid, object data)
    {
        bool matches = scene != null && ReferenceEquals(jobScene?.GetValue(data), scene);
        bool authorized = Available && ReferenceEquals(Hooks.Server?.Scene, scene);
        var route = Gate.Consume(grid == gridId, matches, Options.DryRun, authorized);
        if (matches && grid == gridId && !authorized) Stop("Authority changed");
        return route;
    }

    // Harmony prefix. The original must never queue an addition before a
    // near-zero rate job tries to remove it. Match the consumer in SteeringImpulse.
    private static bool Target(DEntity grid, WorldTransform transform, ref TargetControlData targetData,
        in RigidBodyData rigidBodyData, in RigidBodyMassProperties massData, in MaxTorqueData maxTorqueData,
        object gridGyros, in MovementData movementData)
    {
        lock (Sync)
        {
            try { ObserveTarget(grid, gridGyros, transform.Orientation, ref targetData); }
            catch (Exception e) { CancelHandoff(); Fault(e); }
            ObserveJob(grid, transform, massData, rigidBodyData.AngularVelocity, gridGyros, targetData.TargetOrientation);
            if (!Gate.Pending || grid != gridId) return true;
            try
            {
                var route = Route(grid, gridGyros);
                if (route == TorqueRoute.Vanilla) return true;
                var settings = movementData.Definition.Value.TargetGyroRotation;
                float torque = Math.Min(settings.MaximumTorqueLimiterCoefficient * massData.Mass * massData.Mass,
                    maxTorqueData.MaxTorque * Math.Min(1f, settings.TorqueDampenerPowerMultiplier));
                if (Plan(transform, rigidBodyData.AngularVelocity, massData, torque,
                    "target") is not { } plan || route != TorqueRoute.Rate ||
                    !SteeringSafety.Apply(Options.DryRun, Gate.Phase, Available)) return true;
                if (!Impulses.CanSolve(scene) || !SameComponent(scene!, grid, in massData))
                {
                    Stop("Unverified gyro tick or grid");
                    return true;
                }
                var rate = new AngularControlData {
                    TargetAngularVelocity = WorldTransform.TransformDirectionInv((Vector3)plan.Desired, transform)
                };
                var limit = maxTorqueData;
                limit.MaxTorque = torque;
                rateJob!.Run(grid, transform, rate, rigidBodyData, massData, limit, gridGyros, movementData);
                Impulses.Queue(grid);
                ownsTarget = true;
                if (capture != null) row.Outcome = "consumed:exclusive rate solver";
                // IsZero removes the impulse. That is a successful control decision too.
                return false;
            }
            catch (Exception e) { Fault(e); return true; }
        }
    }

    private static RotationPlan? Plan(WorldTransform transform, Vector3 velocity, in RigidBodyMassProperties mass,
        float torque, string mode)
    {
        long now = Environment.TickCount64;
        if (!Available || SteeringSafety.Expired(now, issuedAt)) { Stop("Stale command"); return null; }
        if (manual) { Stop("Manual takeover"); return null; }
        if (Blocked(now)) { Suspend(DrivePhase.Interface); return null; }
        lastJob = now;
        var world = mount * transform;
        var forward = WorldTransform.TransformDirection(Vector3.Forward, world);
        var up = WorldTransform.TransformDirection(Vector3.Up, world);
        // Minimum inverse principal inertia gives a conservative acceleration bound.
        double accel = torque * (double)mass.InvInertiaTensor.Min();
        var result = Rates.Step(world.Position, (Vector3D)forward, (Vector3D)up, centre,
            (Vector3D)velocity, accel, StepSeconds);
        if (!float.IsFinite(mass.InvMass) || mass.InvMass <= 0 || result is not { } plan) { Stop("Invalid pose or torque"); return null; }
        ObservePlan(plan);
        if (Options.Diagnostics && now >= nextReport)
        {
            nextReport = now + 1000;
            Log.Write($"[Steer] #{lastOwner} {Mode} {mode} enabled=True manual={manual} errorDeg={plan.Error:F3} " +
                $"worldAxis={plan.Axis} desiredRad/s={plan.Desired} actualRad/s={velocity} torque={torque:F2}");
        }
        return plan;
    }

    internal static void Fault(Exception e)
    {
        Stop("Control error");
        Log.Write($"[Steer] {e.GetType().Name}: {e.Message}");
    }
}
