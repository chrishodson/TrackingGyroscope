using System.Runtime.CompilerServices;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Detectors;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Movement;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Voxels.Components;
using SE2Core;

namespace SE2TrackingGyroscope.Game;

internal static partial class Hooks
{
    private static Feature live = null!, initial = null!;
    private static readonly ConditionalWeakTable<Session, OreDetection> Detectors = new();
    private static volatile LocalPilot? pilotIdentity;

    private static void DeclareDetection()
    {
        // No detour on Session.Dispose. Session.Update is already installed by main.
        live = Feature.Define("LiveOreDetection", f =>
        {
            f.NeedField(typeof(Session), nameof(Session.OnBeforeEntityRemovedFromScene));
            f.NeedProperty(typeof(Session), nameof(Session.SessionComponents));
        }, selector);
        initial = Feature.Define("InitialOreSnapshot", DetectorSnapshot.Declare, live);
    }

    // On session switch, only release directly on a synchronized scene thread.
    // Otherwise the old world's next update or native removal events own teardown.
    private static void DetachDetection(Session? world)
    {
        if (world == null || !Detectors.TryGetValue(world, out _)) return;
        if (world.Scene?.IsCurrentThreadDCS() == true) EndDetection(world);
    }

    private static void EndDetection(Session world)
    {
        if (world == server || world == Sessions.Client) { StopSteering("Session ended"); SteeringDrive.LeaveSeat(); ClearFeedback(); }
        if (Detectors.TryGetValue(world, out var service) && Detectors.Remove(world))
            service.Dispose();
        if (ReferenceEquals(pilotIdentity?.World, world)) pilotIdentity = null;
    }

    private static void DropGyro(Session world, long id)
    {
        if (Detectors.TryGetValue(world, out var service)) service.Drop(id);
    }

    private static void UpdateDetection(Session world)
    {
        if (stopping || world.IsUnloading || !live.On || !selector.On)
        {
            EndDetection(world);
            return;
        }
        if (ReferenceEquals(world, Sessions.Client))
        {
            live.Run(() => ObservePlayer(world));
            return;
        }
        if (world != Server)
        {
            if (Detectors.TryGetValue(world, out _)) EndDetection(world);
            return;
        }
        if (!BySession.TryGetValue(world, out var state)) { NoTarget(); return; }
        live.Run(() =>
        {
            try
            {
                if (!Detectors.TryGetValue(world, out var service))
                {
                    if (!state.Requested.Any()) { NoTarget(); return; }
                    service = new OreDetection(world);
                    Detectors.Add(world, service);
                    service.WatchUnload(EndDetection);
                }
                var current = pilotIdentity;
                bool fresh = service.Due(state.Revision, current);
                if (fresh)
                    service.Sample(state, current, initial.On);
                TickSteering(world, service, state, current, fresh);
                if (FeedbackAvailable) service.PublishFeedback();
            }
            catch
            {
                EndDetection(world);
                foreach (var pair in state.Requested)
                {
                    pair.Value.Status = "Detection unavailable";
                    pair.Value.Report(SignalState.Unavailable);
                }
                throw;
            }
        });
    }
}

// Only the server update reads entities or resolves a target. No UI object or
// client entity is passed across the simulation boundary.
internal sealed partial class OreDetection(Session world) : IDisposable
{
    private sealed class Lock(CubeGridComponent grid, Guid material)
    {
        internal readonly CubeGridComponent Grid = grid;
        internal readonly Guid Material = material;
        internal readonly TargetResolver<OreDetectionId> Resolver = new();
        internal bool Lost;
        internal string? Last;
        internal OreDetectionId? LastId;
        internal long LastLog;
    }

    private readonly Dictionary<long, Lock> locks = new();
    private readonly Subscriptions<Entity, DetectorLease> leases = new();
    private long next, revision = -1;
    private object? pilot;

    private Action<Entity>? unload;
    private bool disposed;

    internal void WatchUnload(Action<Session> end)
    {
        // Session.Dispose removes SessionComponents after all regular roots.
        // Each detector has its own earlier callback while the entity is valid.
        unload = _ =>
        {
            unload = null;
            if (!disposed) end(world);
        };
        world.OnBeforeEntityRemovedFromScene.Add(world.SessionComponents, unload);
        Log.Write("Detector cleanup attached to session and entity removal.");
    }

    internal void Drop(long gyro)
    {
        if (source?.Entry.Id == gyro) source = null;
        if (pinned?.Entry.Id == gyro)
        {
            SteeringDrive.Stop("Gyro removed or tracking off", gyro);
            ClearPilot();
        }
        if (pinned == null && source == null) Hooks.ClearFeedback();
        stations.Remove(gyro);
        locks.Remove(gyro);
        leases.DropOwner(gyro);
    }

    private void DetectorRemoved(Entity entity)
    {
        ResetSource();
        leases.Remove(entity);
        next = 0;
    }

    internal bool Due(long version, object? player)
    {
        long now = Environment.TickCount64;
        if (disposed) return false;
        if (revision == version && ReferenceEquals(player, pilot) && now < next) return false;
        next = now + 250;
        revision = version;
        pilot = player;
        return true;
    }

    internal void Sample(Designations<Entity> state, Hooks.LocalPilot? player, bool snapshot)
    {
        source = null;
        stations.Clear();
        var requests = state.Requested.ToArray();
        var ids = requests.Select(x => x.Value.Id).ToHashSet();
        foreach (var id in locks.Keys.Where(id => !ids.Contains(id)).ToArray()) locks.Remove(id);
        if (requests.Length == 0)
        {
            leases.Clear();
            next = long.MaxValue; // Selection, designation or removal increments Revision.
            return;
        }

        var active = new List<(CubeBlockComponent Block, Designations<Entity>.Entry Entry, Lock Track)>();
        foreach (var (entity, entry) in requests)
        {
            var access = CheckAccess(entity, entry.Id, player, out var block, out var seat);
            if (entry.ShowHud && seat != null && block?.Grid is { } gridForHud &&
                (source == null || entry.Focus > source.Value.Entry.Focus))
                source = new(block, gridForHud, seat, entry);
            if (!access.Granted || block?.Grid is not { } grid)
            {
                locks.Remove(entry.Id);
                entry.Status = $"{access.Status} · {access.Reason}";
                entry.Report(SignalState.Unavailable);
                continue;
            }
            if (seat != null) stations[entry.Id] = new(block, grid, seat, entry);
            var ore = entry.Target!.Value;
            if (!locks.TryGetValue(entry.Id, out var track) || track.Grid != grid || track.Material != ore)
                locks[entry.Id] = track = new(grid, ore);
            active.Add((block, entry, track));
        }

        var counts = new Dictionary<CubeGridComponent, (int Found, int Working)>();
        var detectorFailures = new Dictionary<CubeGridComponent, AccessResult>();
        var demand = new List<(long, Entity)>();
        if (active.Count == 0) { leases.Clear(); return; }
        foreach (var entity in world.GetEntitiesOfType<OreDetectorBlockServerComponent>())
        {
            var grid = entity.TryGet<CubeBlockComponent>()?.Grid;
            var requestedGrid = active.FirstOrDefault(a => a.Track.Grid == grid).Track?.Grid;
            if (grid == null || requestedGrid == null) continue;
            var access = CheckAccess(entity, null, player, out _, out _, requestedGrid.Entity);
            if (!access.Granted)
            {
                detectorFailures.TryAdd(grid, access);
                continue;
            }
            var detector = entity.Get<OreDetectorBlockServerComponent>().Detector;
            var count = counts.GetValueOrDefault(grid);
            count.Found++;
            if (entity.TryGet<FunctionalBlockComponent>()?.Working == true && detector.Range > 0)
            {
                count.Working++;
                foreach (var request in active)
                {
                    if (request.Track.Grid != grid ||
                        !detector.SearchedMaterials.Any(m => m.Guid == request.Track.Material)) continue;
                    demand.Add((request.Entry.Id, entity));
                }
            }
            counts[grid] = count;
        }

        leases.ReconcileOwners(demand, e => new DetectorLease(world, e,
            e.Get<OreDetectorBlockServerComponent>().Detector, DetectorRemoved, snapshot));
        foreach (var lease in leases.Active) lease.Drain();
        foreach (var (block, entry, track) in active)
        {
            var provider = new OreProvider<OreDetectionId>(track.Material);
            bool partial = false;
            foreach (var lease in leases.Active)
            {
                var detector = lease.Detector;
                var source = lease.Entity.Get<CubeBlockComponent>();
                if (source.Grid != track.Grid ||
                    !detector.SearchedMaterials.Any(m => m.Guid == track.Material)) continue;
                if (!detector.Enabled) { partial = true; continue; }
                partial |= !lease.Complete;
                var position = MountedPose.From(source.Data.Get<RelativeTransform>(),
                    track.Grid.Data.GetWorldTransform()).Position;
                foreach (var (key, deposit) in lease.Known)
                    provider.Observe(new(key, deposit.Material.Guid, deposit.Bounds.Min, deposit.Bounds.Max),
                        position, detector.Range);
            }
            var origin = MountedPose.From(block.Data.Get<RelativeTransform>(), track.Grid.Data.GetWorldTransform()).Position;
            var result = track.Resolver.Resolve(origin, provider);
            var count = counts.GetValueOrDefault(track.Grid);
            track.Lost = result.Lost || (track.Lost && result.Target == null);
            var aim = result.Target;
            var signal = count.Found == 0 ? detectorFailures.ContainsKey(track.Grid)
                    ? SignalState.Unavailable : SignalState.NoDetector :
                count.Working == 0 ? SignalState.Offline : aim != null ? SignalState.Acquired :
                track.Lost ? SignalState.Lost : SignalState.Searching;
            string status = signal switch
            {
                SignalState.Unavailable => $"Detector: {detectorFailures[track.Grid].Status} · {detectorFailures[track.Grid].Reason}",
                SignalState.NoDetector => "No Detector",
                SignalState.Offline => "Detector Offline",
                SignalState.Acquired => "Target Acquired",
                SignalState.Lost => "Target Lost",
                _ => "Searching"
            };
            string coverage = $"detectors {count.Working} · matches {result.Matches}" +
                (partial ? " · partial coverage" : "");
            string summary = $"{status} · {coverage}";
            entry.Report(signal, aim?.Position, coverage);
            entry.Status = summary + (aim == null ? "" : $" · {aim.Metres:F1} m");
            long now = Environment.TickCount64;
            if (summary != track.Last || !Nullable.Equals(track.LastId, aim?.Id) || (aim != null && now - track.LastLog >= 5000))
            {
                track.Last = summary;
                track.LastId = aim?.Id;
                track.LastLog = now;
                Log.Write($"Gyro #{entry.Id} ore={track.Material} {entry.Status}" +
                    (aim == null ? "" : $" centre={aim.Position} direction={aim.Direction}"));
            }
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        ClearPilot();
        stations.Clear();
        ResetSource();
        var callback = unload;
        unload = null;
        try
        {
            if (callback != null && world.SessionComponents != null)
                world.OnBeforeEntityRemovedFromScene.Remove(world.SessionComponents, callback);
        }
        catch (Exception e) { Log.Write($"Detector unload callback cleanup failed: {e}"); }
        locks.Clear();
        pilot = null;
        try { leases.Dispose(); }
        catch (Exception e) { Log.Write($"Detector release failed: {e}"); }
        Log.Write("Detector session cleanup complete.");
    }
}
