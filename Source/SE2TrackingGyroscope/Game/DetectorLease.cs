using System.Collections;
using System.Reflection;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Voxels.Components;
using SE2Core;
using Added = Keen.VRage.Voxels.Components.OreDetectorComponent.OreDetectionAddedSignal;
using Removed = Keen.VRage.Voxels.Components.OreDetectorComponent.OreDetectionRemovedSignal;

namespace SE2TrackingGyroscope.Game;

// Optional binding. Only read the detector's own in-range records on the server
// after simulation jobs complete. Never query the global deposit store.
internal static class DetectorSnapshot
{
    private static FieldInfo? records;
    private static PropertyInfo? inRange, deposit;
    internal static void Declare(Feature f)
    {
        records = f.NeedField(typeof(OreDetectorComponent), "_deposits");
        var type = f.NeedType("Keen.VRage.Voxels.Components.OreDetectorComponent+Detection");
        inRange = f.NeedProperty(type, "InRange");
        deposit = f.NeedProperty(type, "Deposit");
        f.Need("Detector record shape", () => inRange?.PropertyType == typeof(bool) &&
            deposit?.PropertyType == typeof(VoxelMaterialDeposit) &&
            records?.FieldType == typeof(Dictionary<,>).MakeGenericType(typeof(OreDetectionId), type!));
    }

    internal static bool Seed(OreDetectorComponent detector, Dictionary<OreDetectionId, VoxelMaterialDeposit> map)
    {
        if (records?.GetValue(detector) is not IDictionary table) return false;
        foreach (DictionaryEntry row in table)
            if (inRange!.GetValue(row.Value) is true)
                map[(OreDetectionId)row.Key] = (VoxelMaterialDeposit)deposit!.GetValue(row.Value)!;
        return map.Count == detector.Detections;
    }
}

internal sealed class DetectorLease : IDisposable
{
    private readonly Session world;
    private readonly Action<Entity> removed;
    private readonly Added.ExternalApi added;
    private readonly Removed.ExternalApi lost;
    private readonly DetectionFeed<OreDetectionId, VoxelMaterialDeposit> feed = new();
    private int disposed;
    private bool watchesRemoval, hasAdded, hasLost, subscribed;
    public Entity Entity { get; }
    public OreDetectorComponent Detector { get; }
    public bool Complete { get; private set; }
    internal bool Contains(OreDetectionId id, Guid ore, Keen.VRage.Library.Mathematics.Vector3D position)
    {
        if (!feed.Known.TryGetValue(id, out var deposit) || deposit.Material.Guid != ore ||
            !OreProvider<OreDetectionId>.InRange(deposit.Bounds.Min, deposit.Bounds.Max, position, Detector.Range))
            return false;
        foreach (var material in Detector.SearchedMaterials)
            if (material.Guid == ore) return true;
        return false;
    }
    public IEnumerable<KeyValuePair<OreDetectionId, VoxelMaterialDeposit>> Known => feed.Known;

    public DetectorLease(Session world, Entity entity, OreDetectorComponent detector,
        Action<Entity> remove, bool snapshot)
    {
        this.world = world;
        Entity = entity;
        Detector = detector;
        // Native callbacks can run in jobs. Only enqueue value copies here.
        added = (_, id, value) => { if (Volatile.Read(ref disposed) == 0) feed.Added(id, value); };
        lost = (_, id, _) => { if (Volatile.Read(ref disposed) == 0) feed.Removed(id); };
        removed = e =>
        {
            if (Volatile.Read(ref disposed) != 0) return;
            // SE2 collected and cleared this event partition before calling us.
            watchesRemoval = false;
            remove(e);
        };
        try
        {
            world.OnBeforeEntityRemovedFromScene.Add(entity, removed);
            watchesRemoval = true;
            Added.Subscribe(entity, added);
            hasAdded = true;
            Removed.Subscribe(entity, lost);
            hasLost = true;
            // AddSubscriber increments before raising SubscriberCountChanged.
            subscribed = true;
            detector.AddSubscriber();
            if (!snapshot) Log.Write("Detector initial snapshot unavailable. Live signals only, coverage partial.");
            if (snapshot)
            {
                try { Complete = DetectorSnapshot.Seed(detector, feed.Known); }
                catch (Exception e)
                {
                    feed.Known.Clear();
                    Log.Write($"Detector initial snapshot unavailable: {e.Message}. Coverage partial.");
                }
            }
            Log.Write($"Detector subscribed. In range={feed.Known.Count}, complete={Complete}");
        }
        catch { Dispose(); throw; }
    }

    public void Drain()
    {
        feed.Drain();
        if (feed.Known.Count != Detector.Detections) Complete = false;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        // Continue cleanup even if one native operation fails. Never subtract
        // another consumer's subscription by retrying a partial release.
        void Release(ref bool held, Action action)
        {
            if (!held) return;
            held = false;
            try { action(); }
            catch (Exception e) { Log.Write($"Detector cleanup failed: {e}"); }
        }
        Release(ref watchesRemoval, () => world.OnBeforeEntityRemovedFromScene.Remove(Entity, removed));
        Release(ref hasAdded, () =>
        {
            if (!Added.Unsubscribe(Entity, added)) Log.Write("Detector add handler was already absent.");
        });
        Release(ref hasLost, () =>
        {
            if (!Removed.Unsubscribe(Entity, lost)) Log.Write("Detector remove handler was already absent.");
        });
        Release(ref subscribed, () => Detector.RemoveSubscriber());
        feed.Clear();
        Log.Write("Detector released.");
    }
}
