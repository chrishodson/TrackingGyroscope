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
        public string Coverage { get; private set; } = "";
        public bool ShowHud { get; set; } = true;
        public long Focus { get; set; }
        public SignalState Signal { get; private set; }
        public Keen.VRage.Library.Mathematics.Vector3D? Centre { get; private set; }

        public void Report(SignalState signal, Keen.VRage.Library.Mathematics.Vector3D? centre = null,
            string coverage = "")
        {
            Signal = signal;
            Coverage = coverage;
            Centre = signal == SignalState.Acquired ? centre : null;
        }
    }

    public IEnumerable<KeyValuePair<T, Entry>> Designated => blocks.Where(x => x.Value.Designated);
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
        if (!value) { entry.Target = null; entry.Status = "Tracking Off"; entry.Report(SignalState.Searching); }
        Revision++;
        return true;
    }

    public bool SetHud(T block, long? expected, bool visible)
    {
        if (Find(block) is not { Designated: true } entry || entry.Id != expected) return false;
        entry.ShowHud = visible;
        entry.Focus = ++Revision;
        return true;
    }

    public bool Select(T block, long expected, TargetChoice? choice)
    {
        var entry = Find(block);
        if (choice == null || entry == null || !entry.Designated || entry.Id != expected ||
            (choice.Material is Guid id && !OreCatalog.Materials.Contains(id))) return false;
        entry.Target = choice.Material;
        entry.Report(SignalState.Searching);
        entry.Status = choice.Material == null ? "Tracking Off" : "Searching";
        entry.Focus = ++Revision;
        return true;
    }
}
