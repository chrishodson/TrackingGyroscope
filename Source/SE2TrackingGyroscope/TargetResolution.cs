using System.Collections.Concurrent;
using Keen.VRage.Library.Mathematics;

namespace SE2TrackingGyroscope;

internal readonly record struct Candidate<T>(T Id, Vector3D Position) where T : notnull;
internal interface ITargetProvider<T> where T : notnull
{
    IEnumerable<Candidate<T>> Candidates();
}

internal readonly record struct Deposit<T>(T Id, Guid Material, Vector3D Min, Vector3D Max) where T : notnull;

// A detector sees bounds, not just the centre. Never extend its range by rounding.
internal sealed class OreProvider<T>(Guid material) : ITargetProvider<T> where T : notnull
{
    private readonly Dictionary<T, Vector3D> centres = new();
    internal void Observe(Deposit<T> ore, Vector3D detector, double range)
    {
        if (ore.Material == material && InRange(ore.Min, ore.Max, detector, range))
            centres.TryAdd(ore.Id, ore.Min + (ore.Max - ore.Min) * 0.5);
    }

    internal static bool InRange(Vector3D min, Vector3D max, Vector3D detector, double range)
    {
        if (!double.IsFinite(range) || range <= 0 ||
            !(min.X <= max.X && min.Y <= max.Y && min.Z <= max.Z)) return false;
        var nearest = new Vector3D(Math.Clamp(detector.X, min.X, max.X),
            Math.Clamp(detector.Y, min.Y, max.Y), Math.Clamp(detector.Z, min.Z, max.Z));
        return (nearest - detector).LengthSquared() < range * range;
    }

    public IEnumerable<Candidate<T>> Candidates() => centres.Select(c => new Candidate<T>(c.Key, c.Value));
}

internal sealed record Aim<T>(T Id, Vector3D Position, double Metres, Vector3D Direction) where T : notnull;
internal sealed record Resolution<T>(int Matches, Aim<T>? Target, bool Lost) where T : notnull;

internal sealed class TargetResolver<T>(double marginMetres = 2, double marginFraction = 0.05) where T : notnull
{
    private Aim<T>? locked;

    public Resolution<T> Resolve(Vector3D origin, ITargetProvider<T> provider)
    {
        Aim<T>? nearest = null, previous = null;
        int count = 0;
        foreach (var point in provider.Candidates())
        {
            var offset = point.Position - origin;
            double metres = offset.Length();
            if (!double.IsFinite(metres) || metres < 1e-6) continue;
            count++;
            var candidate = new Aim<T>(point.Id, point.Position, metres, offset / metres);
            if (nearest == null || metres < nearest.Metres) nearest = candidate;
            if (locked != null && EqualityComparer<T>.Default.Equals(locked.Id, point.Id)) previous = candidate;
        }
        if (previous != null && nearest != null &&
            previous.Metres - nearest.Metres <= Math.Max(marginMetres, previous.Metres * marginFraction))
            nearest = previous;
        bool lost = locked != null && nearest == null;
        locked = nearest;
        return new(count, nearest, lost);
    }
}

// Simulation jobs only publish transitions. The session owner drains them after
// Scene.Tick. Silence does not expire a stationary detection.
internal sealed class DetectionFeed<TKey, TValue> where TKey : notnull where TValue : struct
{
    private readonly ConcurrentQueue<(TKey Id, TValue? Value)> changes = new();
    internal readonly Dictionary<TKey, TValue> Known = new();
    internal void Added(TKey key, TValue value) => changes.Enqueue((key, value));
    internal void Removed(TKey key) => changes.Enqueue((key, null));
    internal void Drain()
    {
        while (changes.TryDequeue(out var change))
            if (change.Value is { } value) Known[change.Id] = value;
            else Known.Remove(change.Id);
    }

    internal void Clear()
    {
        changes.Clear();
        Known.Clear();
    }
}

// One owned lease per detector regardless of how many gyros request it.
internal sealed class Subscriptions<TKey, TLease> : IDisposable
    where TKey : notnull where TLease : class, IDisposable
{
    private readonly Dictionary<TKey, TLease> leases = new();
    private readonly Dictionary<long, HashSet<TKey>> sources = new();
    private bool closed;
    public IEnumerable<TLease> Active => leases.Values;

    public void ReconcileOwners(IEnumerable<(long Owner, TKey Key)> demand, Func<TKey, TLease> acquire)
    {
        if (closed) return;
        sources.Clear();
        foreach (var (owner, key) in demand)
        {
            if (!sources.TryGetValue(owner, out var keys)) sources.Add(owner, keys = new());
            keys.Add(key);
        }
        Reconcile(sources.Values.SelectMany(keys => keys), acquire);
    }

    public void DropOwner(long owner)
    {
        if (!sources.Remove(owner, out var keys)) return;
        foreach (var key in keys)
            if (!sources.Values.Any(other => other.Contains(key))) Remove(key);
    }

    public void Reconcile(IEnumerable<TKey> required, Func<TKey, TLease> acquire)
    {
        if (closed) return;
        var needed = required.ToHashSet();
        foreach (var key in leases.Keys.Where(k => !needed.Contains(k)).ToArray()) Remove(key);
        foreach (var key in needed)
        {
            if (closed) return;
            if (leases.ContainsKey(key)) continue;
            var lease = acquire(key);
            if (closed) lease.Dispose();
            else leases.Add(key, lease);
        }
    }

    public void Remove(TKey key)
    {
        foreach (var keys in sources.Values) keys.Remove(key);
        if (leases.Remove(key, out var lease)) lease.Dispose();
    }

    // A temporary loss of demand can be reversed. Closing a session cannot.
    public void Dispose()
    {
        if (closed) return;
        closed = true;
        Clear();
    }

    public void Clear()
    {
        sources.Clear();
        List<Exception>? errors = null;
        foreach (var key in leases.Keys.ToArray())
            try { Remove(key); } catch (Exception e) { (errors ??= []).Add(e); }
        if (errors != null) throw new AggregateException(errors);
    }
}
