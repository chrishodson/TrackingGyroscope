using Avalonia.Threading;
using Keen.Game2.Client.GameSystems.CameraSystems;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Client.UI.HUD.Flight;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Pilotable;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using SE2Core;

namespace SE2TrackingGyroscope.Game;

internal readonly record struct HudFrame(Guid Material, Vector3D Forward, TargetFeedback Info, MatrixD Camera,
    long Gyro, Vector3I Seat, CockpitBasis Basis);

internal static partial class Hooks
{
    private static Feature feedback = null!;
    private static readonly object FrameGate = new();
    private static MatrixD cameraMatrix;
    private static long cameraTime, frameTime;
    private static HudFrame? frame;
    private static bool polling;
    internal static bool FeedbackAvailable => !stopping && feedback?.On == true && live.On && selector.On;

    private static void DeclareFeedback()
    {
        feedback = Feature.Define("TargetFeedback", f =>
        {
            f.NeedProperty(typeof(CameraComponent), nameof(CameraComponent.ViewProjectionMatrix));
            f.NeedProperty(typeof(FlightHUDViewModel), nameof(FlightHUDViewModel.HiddenByToggle));
        }, live);
    }

    // Read the client's actual render camera on its simulation thread, including third person.
    private static void CaptureCamera(PlayerControllerComponent? controller)
    {
        try
        {
            var camera = controller?.CameraSystem?.RenderCameraEntity?.TryGet<CameraComponent>();
            if (camera == null) { ClearFeedback(); return; }
            var matrix = camera.ViewProjectionMatrix;
            SteeringDrive.RenderView(matrix);
            lock (FrameGate)
            {
                cameraMatrix = matrix;
                cameraTime = Environment.TickCount64;
            }
        }
        catch (Exception error)
        {
            ClearFeedback();
            ReportCameraError(error);
        }
    }

    // Keep camera failures out of the player identity and detector access path.
    private static void ReportCameraError(Exception error) => feedback.Run(() => throw error);

    internal static void ClearFeedback()
    {
        lock (FrameGate) { frame = null; cameraTime = 0; }
    }

    internal static void Publish(Guid ore, Vector3D forward, TargetFeedback info,
        long gyro, Vector3I seat, CockpitBasis basis)
    {
        lock (FrameGate)
        {
            long now = Environment.TickCount64;
            if (cameraTime == 0 || now - cameraTime > 500 || cockpit == null) { frame = null; return; }
            frame = new(ore, forward, info, cameraMatrix, gyro, seat, basis);
            frameTime = now;
            if (polling) return;
            polling = true;
        }
        Dispatcher.UIThread.Post(TrackingHud.Start);
    }

    internal static HudFrame? ReadFrame()
    {
        lock (FrameGate)
        {
            if (frame.HasValue && HudVisibility.Current(cockpit != null,
                FeedbackAvailable && Server != null, Environment.TickCount64 - frameTime)) return frame;
            polling = false;
            return null;
        }
    }

    internal static void RenderGuard(Action action) => feedback.Run(action);
}

internal sealed partial class OreDetection
{
    // Only the server uses these references. Replace them at every detector sample.
    private readonly record struct Source(CubeBlockComponent Gyro, CubeGridComponent Grid,
        CubeBlockComponent Seat, Designations<Entity>.Entry Entry);
    private Source? source;
    private Action? updateHud;

    private void ResetSource()
    {
        source = null;
        Hooks.ClearFeedback();
    }

    internal void PublishFeedback()
    {
        if (source == null && pinned == null) { Hooks.ClearFeedback(); return; }
        Hooks.RenderGuard(updateHud ??= UpdatePose);
    }

    private void UpdatePose()
    {
        // Resolve after engagement each update. A hidden controller must not
        // make standby HUD focus look like the axis currently steering the grid.
        var control = new GridCoordinator(SteeringDrive.Owner);
        var display = control.Owner.HasValue ? pinned : source;
        if (display is not { } s || !control.ShowFeedback(s.Entry.Id, s.Entry.ShowHud) ||
            !world.IsEntityInScene(s.Gyro.Entity) ||
            !world.IsEntityInScene(s.Seat.Entity) || !world.IsEntityInScene(s.Grid.Entity) ||
            s.Seat.Entity.TryGet<SeatComponent>()?.Pilot == null ||
            !HudVisibility.Eligible(s.Seat.Grid == s.Grid && s.Gyro.Grid == s.Grid,
                s.Entry.Designated, s.Entry.Target.HasValue, s.Entry.ShowHud) ||
            s.Entry.Target is not Guid ore)
        {
            Hooks.ClearFeedback();
            return;
        }
        var grid = s.Grid.Data.GetWorldTransform();
        var pose = MountedPose.From(s.Gyro.Data.Get<RelativeTransform>(), grid);
        var forward = (Vector3D)pose.Forward;
        var basis = CockpitBasis.From(s.Seat.Data.Get<RelativeTransform>(), grid);
        Hooks.Publish(ore, forward, TargetFeedback.Resolve(s.Entry.Signal, pose.Position, forward, s.Entry.Centre,
            SteeringDrive.PoweredAlignment(s.Entry.Id)),
            s.Entry.Id, s.Seat.AABB.Min, basis);
    }
}
