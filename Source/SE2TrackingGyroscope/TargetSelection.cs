namespace SE2TrackingGyroscope;

// Stable voxel material IDs, in wheel order. Resolve labels and assets from the
// running build. This catalogue never scans voxels or holds any detection data.
internal static class OreCatalog
{
    public static readonly IReadOnlyList<Guid> Materials = Array.AsReadOnly(new Guid[]
    {
        new("30ca48a2-d182-4892-8629-60433c18883f"), // Iron
        new("1f5d7d9b-9fe5-4fbc-8b88-42794e005137"), // Nickel
        new("8ce42d81-0100-40f2-b37f-8ae519e8f0c0"), // Cobalt
        new("99252318-6504-471b-a0ed-1dbc3ed4cf74"), // Copper
        new("35f1586f-1355-4f29-a7c5-b4ac9cd5c9b3"), // Gold
        new("68110eea-4d3d-4ab5-97ae-be03d75b4ec6"), // Silver
        new("e3886d85-0a72-404d-89f4-5bfeb47ce1a2"), // Platinum
        new("4c7d4cd3-ede4-430c-92fc-1a04eebf9077"), // Uranium
        new("4af460d1-5dd1-420d-af7b-be9c91409a8d"), // Titanium
        new("2aa5841a-6422-4e95-bb30-7f9822197759"), // Chromium
        new("92203377-1768-46d8-a37a-81546c65ca46"), // Lead
        new("d0eced28-90a4-4320-ade3-786c87ae3f5f"), // Magnesium
        new("b177cb28-26d2-4c2a-bbf9-1d327a469984"), // Silicon
        new("35aca48e-3a67-419e-8d1c-e53f12691dc2"), // Ice
    });
}

// A null command is cancellation. Only the explicit Off command clears a target.
internal sealed record TargetChoice(Guid? Material)
{
    public static readonly TargetChoice Off = new((Guid?)null);
    public static TargetChoice? Highlight(int index) =>
        index >= 0 && index < OreCatalog.Materials.Count ? new(OreCatalog.Materials[index]) : null;
}

internal sealed class WheelGesture(bool hold, int recipientCount = 1)
{
    private bool finished;
    public int Hover { get; set; } = -1;
    public bool HeldMode => hold;
    public int Recipient { get; private set; } = recipientCount == 1 ? 0 : -1;
    public void NextRecipient()
    {
        if (recipientCount > 0 && !finished) Recipient = (Recipient + 1) % recipientCount;
    }

    public TargetChoice? Finish(bool cancel = false, bool off = false)
    {
        if (finished) return null;
        finished = true;
        return cancel || Recipient < 0 ? null : off ? TargetChoice.Off : TargetChoice.Highlight(Hover);
    }
}
