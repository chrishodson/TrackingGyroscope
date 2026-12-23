namespace SE2TrackingGyroscope;

// Local client updates, independent of the server solver and rendered frames.
internal sealed class PilotWindow
{
    internal const int Attempts = 9, MaxTicks = 120, MaxRows = 384, Quiet = 15;
    internal int Attempt { get; private set; }
    internal int Tick { get; private set; }
    internal int Count { get; private set; }
    internal bool Open { get; private set; }
    private int idle = Quiet;

    internal bool Observe(bool motion)
    {
        if (motion)
        {
            if (!Open && idle >= Quiet && Attempt < Attempts)
            {
                Attempt++;
                Count = Tick = 0;
                Open = true;
            }
            idle = 0;
        }
        return Open;
    }

    internal bool Take()
    {
        if (!Open || Count == MaxRows) return false;
        Count++;
        return true;
    }

    internal bool EndTick()
    {
        if (idle < Quiet) idle++;
        if (!Open || (++Tick < MaxTicks && Count < MaxRows && idle < Quiet)) return false;
        Open = false;
        return true;
    }
}

// Independent of the toggle debounce. Only the configured input is sampled.
internal sealed class ShortcutEdges
{
    private bool down;
    private long sequence;
    internal long Current => sequence;
    internal bool Observe(bool pressed)
    {
        if (down == pressed) return false;
        down = pressed;
        if (pressed) sequence++;
        return true;
    }
}

// Separate client-update clock. Preserve turn onset and the most recent frames
// even if steering stays engaged for a long time.
internal sealed class ViewWindow<T> where T : struct
{
    internal const int Start = 72, Recent = 48;
    private readonly T[] frames = new T[Start + Recent];
    internal int Count { get; private set; }
    private static int Index(int i) => i < Start ? i : Start + (i-Start) % Recent;
    internal void Push(T sample) => frames[Index(Count++)] = sample;
    internal IEnumerable<T> Rows()
    {
        for (int i = 0; i < Math.Min(Count, Start); i++) yield return frames[i];
        for (int i = Math.Max(Start, Count-Recent); i < Count; i++) yield return frames[Index(i)];
    }
}

// One finite capture per engagement. Indexes count server scene updates, not wall time.
internal sealed class TraceWindow<T> where T : struct
{
    internal const int Before = 180, After = 180, Wait = 1200;
    private readonly T[] ring = new T[Before + 1 + Wait + After];
    private int head, count;
    internal int Tick { get; private set; }
    internal int? Entry { get; private set; }
    internal int? SettledAt { get; private set; }
    internal int? Rebound { get; private set; }
    internal bool Done { get; private set; }

    internal void Push(T row, double? error, bool release = false, bool? settled = null)
    {
        if (Done) return;
        int index = ++Tick;
        if (Entry == null && error < RateController.EntryDegrees) Entry = index;
        if (Entry != null && settled == true) SettledAt ??= index;
        if (SettledAt != null && settled == false && error >= RateController.ExitDegrees)
            Rebound ??= index;
        ring[(head + count++) % ring.Length] = row;
        if (Entry == null && count > Before)
        {
            head = (head + 1) % ring.Length;
            count--;
        }
        Done = release || (Rebound.HasValue ? index - Rebound.Value >= After :
            Entry.HasValue && index - Entry.Value >= Wait);
    }

    internal IEnumerable<(int Index, T Row)> Rows()
    {
        for (int i = 0; i < count; i++)
            yield return (Tick - count + i + 1, ring[(head + i) % ring.Length]);
    }
}
