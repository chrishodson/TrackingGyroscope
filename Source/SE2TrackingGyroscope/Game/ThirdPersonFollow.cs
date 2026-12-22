using Keen.Game2.Client.GameSystems.CameraSystems.Modes;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.Movement;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;

namespace SE2TrackingGyroscope.Game;

internal static partial class SteeringDrive
{
    private static readonly CameraFollow follow = new();
    private static bool followApplied;

    // Inside the current cockpit's client reticle prefix, under Sync, AFTER
    // pilot detection. Never change the camera entity or the server solver.
    private static void FollowThirdPerson(ClientPlayersSessionComponent players, CubeBlockComponent seat,
        Quaternion current, TargetControlData data)
    {
        long now = Environment.TickCount64;
        if (!ownsTarget || Return.Pending || Gate.Owner == null || manual || Blocked(now) ||
            !SteeringSafety.Apply(Options.DryRun, Gate.Phase, Available) ||
            now - lastJob > 150 || scene == null || !ReferenceEquals(Hooks.Server?.Scene, scene))
        {
            follow.Reset();
            return;
        }

        var system = players.LocalPlayerController?.CameraSystem;
        var third = system?.ActiveCameraController?.TryGet<ThirdPersonCameraComponent>();
        bool eligible = CameraFollow.Supported(system?.ObservedEntity == seat.Entity,
            system?.ActiveCameraModeIndex, third?.InFirstPerson, data.Operable);
        bool looking = eligible && (seat.Data.Has<FreeLookActiveTag>() ||
            (seat.Data.TryGet<ThirdPersonFreeLookData>(out var look) && look.InputHeld));
        if (follow.Step(current, data.TargetOrientation, ownsTarget, eligible, looking) is not { } moved) return;

        // TargetOrientation is also the native pilot target. Only the exclusive
        // rate solver may be active here. Native reticle computation consumes
        // this input once, and CameraSpringUpdate applies its own smoothing.
        data.TargetOrientation = moved;
        seat.Grid.Data.Set(data);
        followApplied = true;
    }
}
