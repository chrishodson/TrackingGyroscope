using Avalonia.Threading;
using Keen.Game2.Client.GameSystems.PlayerControl.PlayerInput.InputHandlers;
using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.Game2.Simulation.GameSystems.Permissions;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Movement;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Pilotable;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.Game2.Simulation.WorldObjects.Movement;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Utils;
using Keen.VRage.Physics.Data;
using Keen.VRage.Voxels.Components;
using SE2Core;

namespace SE2TrackingGyroscope.Game;

internal static partial class Hooks
{
    internal static bool InCockpit => cockpit != null && !stopping;
    internal static CockpitInputHandlerComponent? TraceCockpit => InCockpit ? cockpit : null;
    internal static bool CurrentCockpit(CockpitInputHandlerComponent handler) => cockpit == handler;
    private sealed record Engage(Session World, object Seat, long At, long Epoch, long Press);
    private static Engage? engage;
    private static bool steerDown;
    private static DispatcherTimer? focusWatch;

    private static void StopSteering(string reason)
    {
        var abandoned = Interlocked.Exchange(ref engage, null);
        SteeringDrive.Stop(reason);
        if (abandoned != null) SteeringDrive.KeyEvent(abandoned.Press, $"cancelled: {reason}");
    }

    private static void NoTarget()
    {
        if (Interlocked.Exchange(ref engage, null) is { } key)
        {
            SteeringDrive.Reject("Select an acquired ore");
            SteeringDrive.KeyEvent(key.Press, "rejected: no selected target");
        }
        SteeringDrive.Stop("No selected target");
    }

    internal static void WatchFocus()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (focusWatch == null)
            {
                focusWatch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
                focusWatch.Tick += (_, _) =>
                {
                    if (!SteeringDrive.Available || SteeringDrive.Owner == null)
                    {
                        focusWatch.Stop();
                        return;
                    }
                    try { SteeringDrive.Focus(OreWheel.CanSteer()); }
                    catch (Exception ex) { SteeringDrive.Fault(ex); }
                };
            }
            focusWatch.Start();
        });
    }

    private static readonly ShortcutEdges steeringEdges = new();
    internal static string SteeringLabel => Binding.SteeringLabel;
    private static void ReadSteeringKey(bool down, long id, bool edge)
    {
        if (down == steerDown)
        {
            if (edge) SteeringDrive.KeyEvent(id, "ignored: unchanged toggle latch");
            return;
        }
        steerDown = down;
        if (!down) return;
        if (!SteeringDrive.Available) { SteeringDrive.KeyEvent(id, "rejected: unavailable"); return; }
        if (Binding.Steer.Equals(Binding.Select)) { SteeringDrive.KeyEvent(id, "rejected: binding conflict"); return; }
        if (SteeringDrive.Owner != null)
        {
            StopSteering("Pilot disabled");
            SteeringDrive.KeyEvent(id, "decision=Off focusGate=not-required");
            return;
        }
        if (cockpit is not { } seat || Server is not { } world)
        {
            SteeringDrive.KeyEvent(id, cockpit == null ? "rejected: no cockpit" : "rejected: no server");
            return;
        }
        if (SteeringDrive.EngagementEpoch is not long epoch)
        {
            SteeringDrive.Reject("Manual input");
            SteeringDrive.KeyEvent(id, "rejected: manual input");
            return;
        }
        var work = new Engage(world, seat, Environment.TickCount64, epoch, id);
        SteeringDrive.KeyEvent(id, "decision=engage dispatch=UI");
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                if (cockpit != seat || Server != world) { SteeringDrive.KeyEvent(id, "rejected: seat/session changed at UI"); return; }
                if (!OreWheel.CanSteer(id)) return;
                var previous = Interlocked.Exchange(ref engage, work);
                if (previous != null) SteeringDrive.KeyEvent(previous.Press, $"superseded by {id}");
                SteeringDrive.KeyEvent(id, "queued for simulation");
            }
            catch (Exception e) { SteeringDrive.Fault(e); SteeringDrive.KeyEvent(id, $"UI error {e.GetType().Name}"); }
        });
    }

    private static void TickSteering(Session world, OreDetection service, Designations<Entity> state,
        LocalPilot? local, bool fresh)
    {
        long id = 0;
        try
        {
            var key = Interlocked.Exchange(ref engage, null);
            if (key != null)
            {
                id = key.Press;
                if (key.World != world || key.Seat != cockpit) SteeringDrive.KeyEvent(id, "rejected: seat/session changed at simulation");
                else if (Environment.TickCount64 - key.At > 500) SteeringDrive.KeyEvent(id, "rejected: request expired");
                else
                {
                    SteeringDrive.DecidingPress = id;
                    service.EngagePilot(state, local, null, key.Epoch);
                }
            }
            service.ValidateSteering(local, fresh);
            if (id != 0) SteeringDrive.KeyEvent(id, "simulation result");
        }
        catch (Exception e) { SteeringDrive.Fault(e); SteeringDrive.KeyEvent(id, $"simulation error {e.GetType().Name}"); }
        finally { SteeringDrive.DecidingPress = 0; }
    }
}

internal sealed partial class OreDetection
{
    // Authority is independent of the most recently displayed HUD and its visibility.
    private readonly Dictionary<long, Source> stations = new();
    private Source? pinned;
    private GridWatch? watch;
    private Entity? seatedPilot;
    private OreDetectionId? pinnedTarget;
    private Guid? pinnedOre;

    private void ClearPilot()
    {
        watch?.Dispose();
        watch = null;
        pinned = null;
        seatedPilot = null;
        pinnedTarget = null;
        pinnedOre = null;
    }

    internal void EngagePilot(Designations<Entity> state, Hooks.LocalPilot? local, long? selected, long epoch)
    {
        bool shortcut = !selected.HasValue;
        if (SteeringDrive.Owner != null) { SteeringDrive.Reject("Another controller active"); return; }
        if (stations.Count == 0)
        {
            SteeringDrive.Reject("No eligible seated gyro");
            return;
        }
        var seat = stations.Values.First().Seat;
        var grid = seat.Grid;
        if (grid == null || stations.Values.Any(s => s.Seat != seat || s.Grid != grid))
        {
            SteeringDrive.Reject("Ambiguous pilot grid");
            return;
        }
        var control = SteeringDrive.ControlOn(world.Scene, grid.Entity.DEntity);
        var ids = state.Designated.Where(x => world.IsEntityInScene(x.Key) &&
            x.Key.TryGet<CubeBlockComponent>()?.Grid == grid).Select(x => x.Value.Id);
        selected = control.Choose(ids, selected, out var rejection);
        if (!selected.HasValue) { SteeringDrive.Reject(rejection!); return; }
        if (!stations.TryGetValue(selected.Value, out var station))
        {
            SteeringDrive.Reject("Check cockpit, access and target");
            return;
        }
        var reason = Invalid(station, local);
        if (reason != null) { SteeringDrive.Reject(reason); return; }
        ClearPilot();
        watch = new GridWatch(world, grid.Entity, selected.Value);
        try
        {
            watch.Start();
            if (!SteeringDrive.Arm(selected.Value, world.Scene, grid.Entity.DEntity, local!.ClientGrid, epoch))
            {
                ClearPilot();
                return;
            }
        }
        catch { ClearPilot(); throw; }
        pinned = station;
        seatedPilot = station.Seat.Entity.Get<SeatComponent>().Pilot;
        pinnedTarget = locks[selected.Value].LastId;
        pinnedOre = station.Entry.Target;
        Log.Write($"[Grid] Controller #{selected.Value} armed via {(shortcut ? "shortcut" : "terminal")}. Other designated gyros standby.");
        Hooks.WatchFocus();
    }

    internal void ValidateSteering(Hooks.LocalPilot? player, bool fresh)
    {
        if (SteeringDrive.Owner is not long id) { ClearPilot(); return; }
        if (pinned is not { } station || station.Entry.Id != id || !stations.TryGetValue(id, out var current) ||
            current != station || station.Seat.Entity.TryGet<SeatComponent>()?.Pilot != seatedPilot)
        {
            SteeringDrive.Stop("Seat, grid or access changed");
            ClearPilot();
            return;
        }
        string? problem = Invalid(station, player);
        if (problem == null && (pinnedOre != station.Entry.Target ||
            !Nullable.Equals(locks[id].LastId, pinnedTarget))) problem = "Target changed";
        if (problem != null)
        {
            SteeringDrive.Stop(problem);
            ClearPilot();
            return;
        }
        SteeringDrive.Prepare(id, world.Scene, station.Grid.Entity.DEntity,
            station.Gyro.Data.Get<RelativeTransform>(), station.Entry.Centre!.Value, fresh);
    }

    private string? Invalid(Source s, Hooks.LocalPilot? player)
    {
        if (disposed || world != Hooks.Server || world != Sessions.Server || world.IsUnloading ||
            !world.Scene.IsCurrentThreadDCS() || player?.World != Sessions.Client ||
            player?.Id is not { } identity || !player.Controller || !player.Player ||
            player.Failure != null || !SteeringDrive.Available) return "No authority";
        if (!world.IsEntityInScene(s.Gyro.Entity) || !world.IsEntityInScene(s.Seat.Entity) ||
            !world.IsEntityInScene(s.Grid.Entity) || s.Seat.Grid != s.Grid || s.Gyro.Grid != s.Grid ||
            (SteeringDrive.Owner != null && player.ClientGrid != SteeringDrive.ClientGrid) ||
            player.ControlCell is not { } cell || cell != s.Seat.AABB.Min ||
            s.Seat.Entity.TryGet<SeatComponent>()?.Pilot == null) return "Pilot or grid lost";
        if (s.Grid.Entity.TryGet<OwnershipComponent>() is not { } ownership ||
            !ownership.Owner.Equals(identity)) return "Owner changed";
        var permissions = world.SessionComponents.Components.OfType<PermissionsSessionComponent>().FirstOrDefault();
        if (permissions == null || !permissions.IsOwner(s.Grid.Entity, identity)) return "Grid access lost";
        bool Authorized(Entity block, bool gyro)
        {
            if (!permissions.IsOwner(block, identity)) return false;
            if (block.TryGet<BlockPermissionsComponent>() == null)
                return AccessFacts.KnownVanilla(block.GetComposition().Guid, gyro);
            var config = Singleton<DefinitionManager>.Instance.GetConfiguration<PermissionsConfiguration>();
            return config != null && permissions.CanUseBlockAction(block, s.Grid.Entity, identity, config.AdvancedUse);
        }
        if (!Authorized(s.Gyro.Entity, true)) return "Gyro access lost";
        if (s.Grid.HasActiveParkingBrake ||
            s.Grid.Entity.TryGet<GridPhysicsComponent>()?.GridMotionType != BodyArgs.Motion.Dynamic)
            return "Grid parked or static";
        if (!s.Gyro.Data.Has<GyroscopeData>() ||
            s.Gyro.Data.Get<GyroscopeData>().ParentGrid != s.Grid.Entity.DEntity) return "Gyro grid changed";
        if (!SteeringSafety.Working(s.Gyro.Data.Has<DisabledTag>(),
            s.Gyro.Entity.TryGet<FunctionalBlockComponent>()?.Working,
            s.Gyro.Data.Get<GyroscopeData>().MaxTorque)) return "Gyro offline";
        if (!s.Grid.Data.Has<TargetControlData>() && !s.Grid.Data.Has<AngularControlData>())
            return "No rotation mode";
        if (s.Entry.Target is not Guid material ||
            !SteeringSafety.Acquired(s.Entry.Designated, material, s.Entry.Signal, s.Entry.Centre) ||
            !locks.TryGetValue(s.Entry.Id, out var track) ||
            track.LastId is not { } target) return "No valid target";
        foreach (var lease in leases.Active)
        {
            if (!world.IsEntityInScene(lease.Entity) ||
                lease.Entity.TryGet<CubeBlockComponent>() is not { } detector || detector.Grid != s.Grid ||
                lease.Entity.TryGet<FunctionalBlockComponent>()?.Working != true ||
                !lease.Detector.Enabled || !(lease.Detector.Range > 0)) continue;
            lease.Drain();
            var position = MountedPose.From(detector.Data.Get<RelativeTransform>(), s.Grid.Data.GetWorldTransform()).Position;
            if (lease.Contains(target, material, position) && Authorized(lease.Entity, false)) return null;
        }
        return "Detector or target lost";
    }
}
