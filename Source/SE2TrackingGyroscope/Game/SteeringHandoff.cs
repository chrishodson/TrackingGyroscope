using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Client.GameSystems.PlayerControl.PlayerInput.InputHandlers;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.Movement;
using Keen.Game2.Simulation.WorldObjects.Shared.Movement;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Mathematics;
using SE2Core;

namespace SE2TrackingGyroscope.Game;

internal static partial class SteeringDrive
{
    // Under Sync. Entity numbers are scoped to the bound pilot and server scene.
    private static readonly AttitudeHandoff Return = new();
    private static DEntity clientGrid, serverGrid;
    private static WeakReference<Scene>? boundScene;
    private static bool ownsTarget;
    private static int deliveryTicks;
    internal static DEntity ClientGrid { get { lock (Sync) return clientGrid; } }

    private static void BindPilot(DEntity client)
    {
        follow.Reset();
        clientGrid = client;
        ownsTarget = false;
        StartPoseTrace();
    }

    private static void ReleaseTarget(string reason)
    {
        follow.Reset();
        // Opening the terminal can precede switching off the detector. Do not
        // erase a handoff already in flight, or seed a second time on Off.
        if (!AttitudeHandoff.Allows(reason)) CancelHandoff();
        else if (ownsTarget)
        {
            Return.Begin(Hooks.InCockpit && scene != null && Available, Options.DryRun, reason);
            ownsTarget = false;
            deliveryTicks = 30;
        }
        MarkRelease(reason);
    }

    private static void CancelHandoff()
    {
        follow.Reset();
        Return.Begin(false, false, "Cancelled");
        ownsTarget = false;
    }

    internal static void LeaveSeat()
    {
        lock (Sync)
        {
            Stop("Seat exit");
            CancelHandoff();
            clientGrid = serverGrid = default;
            boundScene = null;
            pilotEpoch++;
            manual = false;
            Intent.Reset();
            FlushPoseTrace();
            ResetViewCapture();
            EndPilotSeat();
        }
    }

    private static bool HandoffPending()
    {
        if (!Return.Pending) return false;
        if (deliveryTicks > 0 && Available && Hooks.InCockpit &&
            boundScene != null && boundScene.TryGetTarget(out var world) &&
            ReferenceEquals(world, Hooks.Server?.Scene)) return true;
        CancelHandoff();
        Log.Write("[Handoff] Native target delivery unconfirmed, bridge expired");
        return false;
    }

    // Client simulation job. Use AddTargettingData's current-attitude convention,
    // keeping all other native fields and the original input computation intact.
    private static void BeforeReticle(CockpitInputHandlerComponent __instance,
        CubeBlockComponent ____observedBlock, MovementInputs ____movementInputs,
        ClientPlayersSessionComponent ____players, float ____lookLeft, float ____lookRight,
        float ____lookUp, float ____lookDown)
    {
        if (!Hooks.CurrentCockpit(__instance)) return;
        lock (Sync)
        {
            try
            {
                followApplied = false;
                Pilot(____movementInputs, "reticle", ____observedBlock,
                    ____lookLeft != 0 || ____lookRight != 0 || ____lookUp != 0 || ____lookDown != 0);
                if (!Return.Pending && poses == null && !ownsTarget) return;
                var grid = ____observedBlock.Grid;
                if (grid == null || grid.Entity.DEntity != clientGrid || !Hooks.CurrentCockpit(__instance))
                {
                    follow.Reset();
                    return;
                }
                var data = grid.Data.Get<TargetControlData>();
                var current = grid.Data.GetWorldTransform().Orientation;
                if (poses != null)
                {
                    try { RecordClient(current, ____observedBlock.Data.GetWorldTransform().Orientation, data.TargetOrientation); }
                    catch (Exception e) { DisablePoseTrace(e); }
                }
                if (!HandoffPending())
                {
                    if (ownsTarget) FollowThirdPerson(____players, ____observedBlock, current, data);
                    return;
                }
                if (!Return.NeedsSeed) return;
                data.TargetOrientation = Return.Seed(current);
                grid.Data.Set(data);
                if (poses != null) sample.Seed = current;
            }
            catch (Exception e) { CancelHandoff(); Fault(e); }
        }
    }

    private static void AfterReticle(CockpitInputHandlerComponent __instance, CubeBlockComponent ____observedBlock, bool __runOriginal)
    {
        if (!Hooks.CurrentCockpit(__instance)) return;
        lock (Sync)
        {
            TraceReticleResult(____observedBlock, __runOriginal);
            if (!Return.Pending && poses == null) return;
            try
            {
                var grid = ____observedBlock.Grid;
                if (grid == null || grid.Entity.DEntity != clientGrid) return;
                var target = grid.Data.Get<TargetControlData>().TargetOrientation;
                if (HandoffPending()) Return.ObservePilot(target);
                if (poses != null) ObserveView(target);
            }
            catch (Exception e) { CancelHandoff(); Fault(e); }
        }
    }

    // Only adjust this call's by-value input until the client's native target
    // arrives. Never skip a vanilla solve on release or touch shared body state.
    private static void ObserveTarget(DEntity grid, object data, Quaternion current, ref TargetControlData target)
    {
        if (grid != serverGrid || (!Return.Pending && poses == null) ||
            boundScene == null || !boundScene.TryGetTarget(out var world) ||
            !ReferenceEquals(world, jobScene?.GetValue(data)) || !ReferenceEquals(world, Hooks.Server?.Scene)) return;
        var received = target.TargetOrientation;
        if (HandoffPending())
            target.TargetOrientation = Return.Resolve(current, received);
        if (poses != null) RecordServer(current, received, target.TargetOrientation);
    }
}
