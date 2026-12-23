namespace SE2TrackingGyroscope;

// One local pilot. The steering gate owns the only command slot. Never keep
// a queue of standby requests or derive authority from HUD focus or target range.
internal readonly record struct GridCoordinator(long? Owner)
{
    internal static GridCoordinator For(long? owner, bool sameScene, bool sameGrid) =>
        new(sameScene && sameGrid ? owner : null);

    internal bool Standby(long id, bool designated) =>
        designated && Owner.HasValue && Owner != id;

    internal bool ShowFeedback(long id, bool visible) => visible && (Owner == null || Owner == id);

    // Includes designated blocks with tracking Off, no power or no detector.
    // Only an explicit terminal request may resolve a tie.
    internal long? Choose(IEnumerable<long> designated, long? requested, out string? rejection)
    {
        rejection = null;
        if (Owner.HasValue) { rejection = $"Disable gyro #{Owner} first"; return null; }
        long? single = null;
        foreach (var id in designated)
        {
            if (requested.HasValue)
            {
                if (requested == id) return id;
                continue;
            }
            if (single.HasValue) { rejection = "Choose gyro in terminal"; return null; }
            single = id;
        }
        if (!single.HasValue) rejection = "No matching designated gyro";
        return single;
    }

    internal static string? TopologyChange(bool split, int added) =>
        split ? "Grid split" : added > 0 ? "Grid expanded" : null;
}
