namespace SE2TrackingGyroscope;

// Snapshot on the UI thread. ScreenManager treats general input and blocking
// lower contexts separately. Only verified passive HUDs get an exception.
internal readonly record struct WheelScreen(string Name, bool General, bool AllowsLower,
    bool AllowsBelow, bool OwnTerminal = false, bool Focused = false)
{
    internal bool Passive => !General && AllowsLower && !Focused && Name is
        "HUDNotificationsScreen" or "NotificationsScreen" or "AlphaBannerOverlayScreen" or
        "MissionScreen" or "FanfareScreen" or "CockpitHUDScreen" or "ToolbarScreen" or "CockpitGyroScreen";

    internal bool Blocks(bool terminal) =>
        OwnTerminal ? !terminal : !Passive && (General || !AllowsLower || !AllowsBelow ||
            Focused || Name == "TerminalScreen" || Name.Contains("Chat", StringComparison.OrdinalIgnoreCase));

    internal static string? Reject(bool host, bool active, bool typing, bool chat, bool terminal,
        bool cursor, IReadOnlyList<WheelScreen> screens)
    {
        if (!host) return "no Avalonia host";
        if (!active) return "game window missing or inactive";
        if (typing || chat) return "text entry or chat";
        if (screens.Any(s => s.Blocks(terminal))) return "unrelated input-exclusive screen";
        if (terminal && !screens.Any(s => s.OwnTerminal)) return "designated terminal no longer active";
        if (!terminal && cursor) return "cockpit cursor owned by UI";
        return null;
    }
}

internal static class WheelLayout
{
    internal const double Diameter = 832;
    internal const double CentreWidth = 264, CentreHeight = 272;
    internal static (double Scale, double X, double Y) Place(double left, double top,
        double right, double bottom, double centreX, double centreY)
    {
        double scale = Math.Clamp((Math.Min(right - left, bottom - top) - 24) / Diameter, 0, 0.88);
        return (scale, (left + right) / 2 - centreX, (top + bottom) / 2 - centreY);
    }
}
