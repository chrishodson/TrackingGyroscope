using System.Reflection;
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

internal static partial class SteeringDrive
{
    // All mutable capture state is protected by Sync. No engine handles in exported rows.
    private struct TraceRow
    {
        internal string? Mode, Outcome, Release, Consumer;
        internal double? Error, QualifiedMs, SwingDeg, CorrectionDeg;
        internal bool? Settled, NativeTargetRan;
        internal Quaternion? Pose, TargetInput, TargetBefore, TargetAfter;
        internal Vector3? Actual, Before, After, ApplyInput, ApplyVelocity, Delta;
        internal Vector3D? Desired, Axis;
        internal bool Computed, Finished, ApplyEntered;
        internal long At;
    }

    private interface ISlot
    {
        Vector3? Read(Scene owner, DEntity grid);
    }

    private sealed class Slot<T>(FieldInfo field) : ISlot where T : unmanaged
    {
        public Vector3? Read(Scene owner, DEntity grid) =>
            new EntityData<T>(owner).TryReadFrom(grid, out var active) ? (Vector3?)field.GetValue(active) : null;
    }

    private static ISlot? slot;
    private static Feature traceFeature = null!;
    private static TraceWindow<TraceRow>? capture;
    private static TraceRow row;
    private static bool started;
    private static nuint massKey;
    private static long captureId;

    internal static void DeclareTrace()
    {
        traceFeature = Feature.Define("SteeringTrace", f =>
        {
            var type = typeof(GridGyroscopesComponent);
            var active = type.GetNestedType("ActiveGridGyroscopeData", BindingFlags.NonPublic);
            var field = f.NeedField(active, "ComputedGyroscopePerFrame");
            f.Need("read-only native gyro impulse", () => active != null && field?.FieldType == typeof(Vector3)
                && (slot = Activator.CreateInstance(typeof(Slot<>).MakeGenericType(active), field) as ISlot) != null);
            f.Postfix(type, "ComputeTorqueAngular", typeof(SteeringDrive), nameof(AngularResult));
            f.Postfix(type, "ComputeTorqueTarget", typeof(SteeringDrive), nameof(TargetResult),
                pick: m => m.GetParameters().FirstOrDefault()?.ParameterType == typeof(DEntity));
            foreach (var name in new[] { "ApplyAngularImpulseAngular", "ApplyAngularImpulseTarget" })
            {
                f.Prefix(type, name, typeof(SteeringDrive), nameof(Applying));
                f.Postfix(type, name, typeof(SteeringDrive), nameof(Applied));
            }
        }, feature);
    }

    // Both generated job stubs pass the same native per-grid mass component by readonly
    // reference. Use its address ONLY as an equality token until the server update ends.
    // Never dereference a saved address. A moved component produces an unknown application.
    private static unsafe nuint Key(in RigidBodyMassProperties value)
    {
        fixed (RigidBodyMassProperties* address = &value) return (nuint)address;
    }

    private static void FailTrace(Exception e)
    {
        capture = null;
        massKey = 0;
        row = default;
        Log.Write($"[Turn] capture unavailable: {e.GetType().Name} {e.Message}");
    }

    private static void BeginTrace()
    {
        if (started || !Options.Diagnostics || traceFeature?.On != true) return;
        started = true;
        captureId++;
        capture = new();
        row = default;
        massKey = 0;
    }

    private static Quaternion? ReadTarget() =>
        new EntityData<TargetControlData>(scene!).TryReadFrom(gridId, out var value) ? value.TargetOrientation : null;

    private static void ObserveJob(DEntity grid, WorldTransform pose, in RigidBodyMassProperties mass,
        Vector3 actual, object data, Quaternion? input)
    {
        // A target postfix can itself call the angular solver. Keep the outer job's identity.
        if (capture == null || grid != gridId || row.Mode != null || scene == null) return;
        try
        {
            if (!ReferenceEquals(jobScene?.GetValue(data), scene)) return;
            massKey = Key(mass);
            row.At = Environment.TickCount64;
            row.Mode = input.HasValue ? "target" : "angular";
            row.Pose = pose.Orientation;
            row.Actual = actual;
            row.TargetInput = input;
            if (input.HasValue) row.TargetBefore = ReadTarget();
            row.Before = slot!.Read(scene, grid);
            row.Computed = true;
            row.Outcome ??= Gate.Pending ? "skipped:plan not accepted" : $"skipped:no pending command ({Gate.Phase})";
            var world = mount * pose;
            row.Error = Alignment.Measure(world.Position,
                (Vector3D)WorldTransform.TransformDirection(Vector3.Forward, world), centre)?.Degrees;
        }
        catch (Exception e) { FailTrace(e); }
    }

    private static void ObservePlan(RotationPlan plan)
    {
        if (capture == null || row.Mode == null) return;
        row.Error = plan.Error;
        row.Settled = plan.Settled;
        row.QualifiedMs = Rates.QualifiedSeconds * 1000;
        row.SwingDeg = Rates.SwingRate / RateController.Rad;
        row.CorrectionDeg = Rates.CorrectionRate / RateController.Rad;
        row.Axis = plan.Axis;
        row.Desired = plan.Desired;
        row.Outcome = Options.DryRun ? "skipped:dry run" : "skipped:write gate closed";
    }

    private static void Result()
    {
        if (capture == null || scene == null || row.Mode == null) return;
        try
        {
            row.After = slot!.Read(scene, gridId);
            if (row.Mode == "target") row.TargetAfter = ReadTarget();
            row.Finished = true;
        }
        catch (Exception e) { FailTrace(e); }
    }

    // Harmony runs this observer even when the prefix replaced the original job.
    private static void TargetResult(DEntity grid, in RigidBodyMassProperties massData, bool __runOriginal)
    {
        lock (Sync)
        {
            if (row.Mode != "target" || grid != gridId || massKey != Key(massData)) return;
            row.NativeTargetRan = __runOriginal;
            Result();
        }
    }

    private static void AngularResult(DEntity grid, in RigidBodyMassProperties massData)
    {
        lock (Sync)
        {
            if (row.Mode == "angular" && grid == gridId && massKey == Key(massData)) Result();
        }
    }

    // Writable.Value is a read-only copy. Accessing WritableValue would mark data changed.
    private static void Applying(in RigidBodyMassProperties massProperties, in WorldTransform worldTransform,
        Writable<RigidBodyData> body)
    {
        lock (Sync)
        {
            if (capture == null || scene == null || massKey != Key(massProperties) ||
                !row.Finished || row.ApplyEntered || row.Pose is not { } orientation ||
                !worldTransform.Orientation.Equals(orientation)) return;
            try
            {
                row.ApplyInput = slot!.Read(scene, gridId);
                row.ApplyVelocity = body.Value.AngularVelocity;
                row.ApplyEntered = true;
            }
            catch (Exception e) { FailTrace(e); }
        }
    }

    private static void Applied(in RigidBodyMassProperties massProperties, Writable<RigidBodyData> body)
    {
        lock (Sync)
        {
            if (capture == null || !row.ApplyEntered || massKey != Key(massProperties)) return;
            try { row.Delta = body.Value.AngularVelocity - row.ApplyVelocity; }
            catch (Exception e) { FailTrace(e); }
        }
    }

    internal static void EndTraceTick()
    {
        lock (Sync)
        {
            Impulses.End();
            if (Return.Pending && --deliveryTicks <= 0) HandoffPending();
            FinishRow(null);
            EndPoseTick();
        }
    }

    private static void FinishRow(string? release)
    {
        if (capture == null) return;
        try
        {
            row.Release = release;
            row.Settled ??= Rates.Settled;
            row.Outcome ??= release == null ? $"skipped:no matching job ({Gate.Phase})" : "released";
            if (row.At == 0) row.At = Environment.TickCount64;
            var window = capture;
            window.Push(row, row.Error, release != null, row.Settled);
            massKey = 0;
            row = default;
            if (!window.Done) return;
            capture = null;
            var id = captureId;
            var owner = lastOwner;
            // Only format completed windows. Never perform file IO in a physics job.
            ThreadPool.QueueUserWorkItem(_ => Export(window, id, owner));
        }
        catch (Exception e) { FailTrace(e); }
    }

    private static void Export(TraceWindow<TraceRow> window, long id, long owner)
    {
        try
        {
            string tag = $"[Turn {id}]";
            Log.Write($"{tag} gyro=#{owner} {Mode} entry={window.Entry} settledAt={window.SettledAt} renewed={window.Rebound} " +
                "server updates, rates and applied delta in world rad/s, computed impulses and apply input grid-local, ?=unobserved");
            foreach (var (tick, r) in window.Rows())
            {
                string SlotValue(bool observed, Vector3? value) =>
                    !observed ? "?" : value?.ToString() ?? "absent";
                Log.Write($"{tag} tick={tick} ms={r.At} mode={r.Mode ?? "?"} errorDeg={r.Error?.ToString("F6") ?? "?"} " +
                    $"settled={r.Settled?.ToString() ?? "?"} qualifiedMs={r.QualifiedMs:F2} swingDegPerSec={r.SwingDeg:F6} correctionGoalDegPerSec={r.CorrectionDeg:F6} " +
                    $"nativeTargetRan={r.NativeTargetRan?.ToString() ?? "?"} command={r.Outcome} release={r.Release ?? "none"} " +
                    $"actual={r.Actual?.ToString() ?? "?"} desired={r.Desired?.ToString() ?? "?"} axis={r.Axis?.ToString() ?? "?"} " +
                    $"gridQ={r.Pose?.ToString() ?? "?"} nativeInputQ={r.TargetInput?.ToString() ?? "?"} " +
                    $"targetBeforeQ={r.TargetBefore?.ToString() ?? "?"} targetAfterQ={r.TargetAfter?.ToString() ?? "?"} " +
                    $"computedBefore={SlotValue(r.Computed,r.Before)} computedAfter={SlotValue(r.Finished,r.After)} " +
                    $"consumer={r.Consumer ?? "?"} applyInput={SlotValue(r.ApplyEntered,r.ApplyInput)} appliedDeltaOmega={r.Delta?.ToString() ?? "?"}");
            }
        }
        catch (Exception e) { Log.Write($"[Turn {id}] export failed: {e.GetType().Name}"); }
    }
}
