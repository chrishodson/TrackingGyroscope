using Keen.Game2.Client.GameSystems.CameraSystems;
using Keen.Game2.Client.GameSystems.CameraSystems.Modes;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.Movement;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using SE2Core;

namespace SE2TrackingGyroscope.Game;

internal static partial class SteeringDrive
{
    private struct ViewFrame
    {
        internal long Frame, Ms;
        internal int? Mode;
        internal string? Controller;
        internal Guid? Composition;
        internal bool? FreeLook, StateFreeLook, Inside, Operable;
        internal bool ObservingSeat, Pilot, FollowApplied;
        internal DrivePhase Phase;
        internal Quaternion Grid, Seat, Render;
        internal Quaternion? Target, Follow;
        internal Vector3D? FollowPoint;
        internal Vector3D RenderPosition, ClipW;
    }

    // Capture on the client Session.Update postfix. Do not join unrelated
    // render, input and server timestamps into a synthetic frame.
    private static ViewWindow<ViewFrame>? view;
    private static long viewFrame, viewSequence, viewPose, viewPress;
    private static bool viewPowered, priorPilot, viewFailed;
    private static int viewTail, manualCaptures;
    private static string? viewRelease;

    internal static void SampleView(PlayerControllerComponent? player, CubeBlockComponent seat)
    {
        if (!Options.Diagnostics || traceFeature?.On != true || player == null) return;
        lock (Sync)
        {
            if (viewFailed) return;
            try
            {
                long frame = ++viewFrame;
                bool beginPilot = manual && !priorPilot && Gate.Owner == null;
                priorPilot = manual;
                bool driving = Gate.Phase == DrivePhase.Active && seat.Grid.Entity.DEntity == clientGrid;
                if (driving && (view == null || !viewPowered || viewPose != poseId))
                {
                    FlushView("new engagement");
                    BeginView(true);
                }
                else if (beginPilot && view == null && manualCaptures < 6)
                {
                    manualCaptures++;
                    BeginView(false);
                }
                if (view == null) return;
                var system = player.CameraSystem;
                var render = system?.RenderCameraEntity?.TryGet<CameraComponent>();
                if (system != null && render != null)
                {
                    var active = system.ActiveCameraController;
                    var observed = system.ObservedEntity;
                    var third = active?.TryGet<ThirdPersonCameraComponent>();
                    var pose = render.Data.GetWorldTransform();
                    var vp = render.ViewProjectionMatrix;
                    var row = new ViewFrame {
                        Frame = frame, Ms = Environment.TickCount64, Mode = system.ActiveCameraModeIndex,
                        Composition = active?.GetComposition().Guid,
                        Controller = third != null ? "ThirdPerson" :
                            active?.TryGet<FirstPersonCameraWithInputComponent>() != null ? "FirstPersonWithInput" :
                            active?.TryGet<FirstPersonCameraComponent>() != null ? "FirstPerson" :
                            active?.TryGet<FreeMoveCameraComponent>() != null ? "FreeMove" : active == null ? "none" : "other",
                        Inside = third?.InFirstPerson,
                        FreeLook = observed?.Data.Has<FreeLookActiveTag>(),
                        StateFreeLook = system.ActiveCameraState.FreeLookActive,
                        ObservingSeat = observed == seat.Entity,
                        Pilot = manual, Phase = Gate.Phase, FollowApplied = followApplied,
                        Grid = seat.Grid.Data.GetWorldTransform().Orientation,
                        Seat = seat.Data.GetWorldTransform().Orientation,
                        Render = pose.Orientation, RenderPosition = pose.Position,
                        ClipW = new Vector3D(vp.M14, vp.M24, vp.M34)
                    };
                    // The native third-person spring uses the observed entity's
                    // root target and the cockpit-relative rotation, before smoothing.
                    if (observed != null && observed.Data.GetTopLevelParent().TryGet<TargetControlData>(out var data))
                    {
                        row.Operable = data.Operable;
                        row.Target = data.TargetOrientation;
                        var follow = data.TargetOrientation * data.RelativeCockpitOrientation;
                        row.Follow = follow;
                        row.FollowPoint = observed.Data.GetWorldTransform().Position + follow.GetForward() * data.LastDistance;
                    }
                    view.Push(row);
                }
                if (!viewPowered && !manual && viewTail == 0) viewTail = 16;
                if (viewTail > 0 && --viewTail == 0) FlushView("tail complete");
            }
            catch (Exception e)
            {
                viewFailed = true;
                view = null;
                Log.Write($"[View] capture disabled for seat: {e.GetType().Name} {e.Message}");
            }
        }
    }

    private static void BeginView(bool powered)
    {
        view = new();
        viewPowered = powered;
        viewTail = 0;
        viewRelease = null;
        viewPose = powered ? poseId : 0;
        viewPress = powered ? armedBy : 0;
    }

    private static void EndPoweredView(string reason)
    {
        if (view != null && viewPowered)
        {
            viewRelease = reason;
            viewTail = 16;
        }
    }

    private static void ResetViewCapture()
    {
        FlushView("seat/session ended");
        priorPilot = viewFailed = false;
        manualCaptures = 0;
    }

    private static void FlushView(string reason)
    {
        if (view is not { } window) return;
        view = null;
        long id = ++viewSequence;
        string category = !viewPowered ? "manual" : Options.DryRun ? "dry-run" : "live";
        string header = $"[View {id}] {category} pose={viewPose} press={viewPress} frames={window.Count} release={viewRelease ?? "-"} end={reason}";
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                Log.Write(header);
                foreach (var r in window.Rows())
                    Log.Write($"[View {id}] frame={r.Frame} ms={r.Ms} phase={r.Phase} pilot={r.Pilot} followApplied={r.FollowApplied} controller={r.Controller} composition={r.Composition} mode={r.Mode} " +
                        $"inside={r.Inside} observingSeat={r.ObservingSeat} freeLook={r.FreeLook} stateFreeLook={r.StateFreeLook} operable={r.Operable} " +
                        $"gridQ={r.Grid} seatQ={r.Seat} targetQ={r.Target} followQ={r.Follow} followPoint={r.FollowPoint} renderPos={r.RenderPosition} renderQ={r.Render} viewProjectionW={r.ClipW}");
            }
            catch (Exception e) { Log.Write($"[View {id}] export failed: {e.GetType().Name}"); }
        });
    }
}
