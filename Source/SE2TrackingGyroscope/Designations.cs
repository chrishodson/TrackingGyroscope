using System.Runtime.CompilerServices;

namespace SE2TrackingGyroscope;

// Scoped to one world. A replacement at the same cell gets a new identity.
internal sealed class Designations<T> where T : class
{
    internal sealed class Entry(long id)
    {
        public long Id { get; } = id;
        public bool Designated { get; set; }
        public Guid? Target { get; set; }
        public string Status { get; set; } = "Tracking Off";
    }

    public long Revision { get; private set; }
    public IEnumerable<KeyValuePair<T, Entry>> Requested =>
        blocks.Where(x => x.Value.Designated && x.Value.Target.HasValue);
    private long next;
    private readonly ConditionalWeakTable<T, Entry> blocks = new();
    public Entry? Find(T block) => blocks.TryGetValue(block, out var entry) ? entry : null;
    public Entry Observe(T block) => blocks.GetValue(block, _ => new Entry(++next));
    public void Remove(T block) { if (blocks.Remove(block)) Revision++; }

    public bool Set(T block, long? expected, bool value)
    {
        var entry = Find(block);
        if (entry == null || entry.Id != expected) return false;
        entry.Designated = value;
        if (!value) { entry.Target = null; entry.Status = "Tracking Off"; }
        Revision++;
        return true;
    }

    public bool Select(T block, long expected, TargetChoice? choice)
    {
        var entry = Find(block);
        if (choice == null || entry == null || !entry.Designated || entry.Id != expected ||
            (choice.Material is Guid id && !OreCatalog.Materials.Contains(id))) return false;
        entry.Target = choice.Material;
        entry.Status = choice.Material == null ? "Tracking Off" : "Searching";
        Revision++;
        return true;
    }
}
