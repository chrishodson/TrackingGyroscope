using Keen.Game2.Client.GameSystems.CameraSystems.Modes;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using SE2Core;

namespace SE2TrackingGyroscope.Game;

internal static partial class SteeringDrive
{
    // Keep each clock separate. Client and render samples can be missing or older
    // than the server step. Only value snapshots leave the simulation thread.
    private struct PoseSample
    {
        internal long ServerMs, ClientMs, RenderMs;
        internal Quaternion? Ship, Received, Effective, Client, Seat, Before, Seed, After;
        internal Vector3? Compensation, Increment;
        internal Vector3D? ViewW;
        internal bool? FirstPerson, Bridging;
        internal string? Release;
    }

    private static PoseSample[]? poses;
    private const int Early = 12, Stride = 12, Recent = 60;
    private static PoseSample sample;
    private static int poseCount, tail;
    private static long poseId;

    private static void StartPoseTrace()
    {
        FlushPoseTrace();
        if (!Options.Diagnostics || traceFeature?.On != true) return;
        poses = new PoseSample[Early + Recent];
        poseId++;
        poseCount = tail = 0;
        sample = default;
    }

    private static void MarkRelease(string reason)
    {
        if (reason != "UI pause") EndPoweredView(reason);
        if (poses == null) return;
        sample.Release = reason;
        if (reason != "UI pause") tail = 16;
    }

    private static void RecordServer(Quaternion current, Quaternion received, Quaternion effective)
    {
        sample.ServerMs = Environment.TickCount64;
        sample.Ship = current;
        sample.Received = received;
        sample.Effective = effective;
        sample.Bridging = Return.Pending;
    }

    private static void RecordClient(Quaternion grid, Quaternion seat, Quaternion before)
    {
        sample.ClientMs = Environment.TickCount64;
        sample.Client = grid;
        sample.Seat = seat;
        sample.Before = before;
    }

    private static void ObserveView(Quaternion target)
    {
        try
        {
            sample.After = target;
            // Match the native reticle's camera lookup. Presence does not prove
            // which camera is rendering. The projection sample is independent.
            var camera = Sessions.Client?.GetEntitiesOfType<FirstPersonCameraWithInputComponent>().FirstOrDefault();
            sample.FirstPerson = camera != null;
            if (camera == null) return;
            if (camera.Data.TryGet<FirstPersonCameraWithInputComponent.RotationData>(out var rotation))
                sample.Compensation = rotation.Rotation;
            if (camera.Data.TryGet<FirstPersonCameraWithInputComponent.IncrementRotationData>(out var increment))
                sample.Increment = increment.IncrementRotationBy;
        }
        catch (Exception e) { DisablePoseTrace(e); }
    }

    private static void DisablePoseTrace(Exception e)
    {
        poses = null;
        Log.Write($"[Pose] Camera observation disabled: {e.GetType().Name}");
    }

    internal static void RenderView(MatrixD matrix)
    {
        lock (Sync)
        {
            if (poses == null) return;
            sample.RenderMs = Environment.TickCount64;
            sample.ViewW = new Vector3D(matrix.M14, matrix.M24, matrix.M34);
        }
    }

    private static void EndPoseTick()
    {
        if (poses == null) return;
        // Preserve a sample of the powered turn even after a long settled hold.
        if (poseCount < Early * Stride && poseCount % Stride == 0)
            poses[poseCount / Stride] = sample;
        poses[Early + poseCount++ % Recent] = sample;
        sample = default;
        if (tail > 0 && --tail == 0) FlushPoseTrace();
    }

    private static void FlushPoseTrace()
    {
        if (poses is not { } rows) return;
        poses = null;
        int count = poseCount;
        long id = poseId;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                int start = Math.Max(0, count - Recent);
                for (int i = 0; i < Math.Min(start, Early * Stride); i += Stride)
                    Write(i, rows[i / Stride]);
                for (int i = start; i < count; ++i)
                    Write(i, rows[Early + i % Recent]);

                void Write(int i, PoseSample r)
                {
                    Log.Write($"[Pose {id}] step={i} release={r.Release ?? "-"} serverMs={r.ServerMs} shipQ={r.Ship} receivedQ={r.Received} solverQ={r.Effective} pending={r.Bridging} " +
                        $"clientMs={r.ClientMs} gridQ={r.Client} seatQ={r.Seat} priorQ={r.Before} seedQ={r.Seed} outputQ={r.After} " +
                        $"firstPersonPresent={r.FirstPerson} rotationDeg={r.Compensation} incrementDeg={r.Increment} renderMs={r.RenderMs} viewProjectionW={r.ViewW}");
                }
            }
            catch (Exception e) { Log.Write($"[Pose {id}] export failed: {e.GetType().Name}"); }
        });
    }
}
