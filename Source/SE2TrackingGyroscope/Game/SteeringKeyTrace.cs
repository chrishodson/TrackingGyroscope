using SE2Core;

namespace SE2TrackingGyroscope.Game;

internal static partial class SteeringDrive
{
    // Only the synchronous server evaluation uses this scope. The queued request
    // carries its own ID across the input, UI and simulation threads.
    [ThreadStatic] internal static long DecidingPress;
    private static long armedBy;

    internal static void Edge(long press, bool down, bool keyboard)
    {
        if (!Options.Diagnostics) return;
        try
        {
            var window = Hooks.GameWindow;
            KeyEvent(press, $"edge={(down ? "press" : "release")} source=OnBeforeProcessInput key={Hooks.SteeringLabel} " +
                $"keyboard={keyboard} cockpit={Hooks.InCockpit} server={Hooks.Server != null} active={window?.IsActive} " +
                $"cursor={window?.ShowCursor} captured={window?.CaptureCursor}");
        }
        catch (Exception e) { KeyEvent(press, $"edge={(down ? "press" : "release")} context unavailable {e.GetType().Name}"); }
    }

    internal static void KeyEvent(long press, string stage)
    {
        if (press == 0 || !Options.Diagnostics) return;
        try
        {
            lock (Sync)
            {
                long now = Environment.TickCount64;
                Log.Write($"[SteerKey {press}] ms={now} {stage} state={Gate.Phase} owner={Gate.Owner?.ToString() ?? "-"} " +
                    $"pending={Gate.Pending} manual={manual} paused={paused} focusAgeMs={(focusAt == 0 ? -1 : now-focusAt)} " +
                    $"handoff={Return.Pending} pose={poseId} viewFrame={viewFrame}");
            }
        }
        catch (Exception) { /* Diagnostic output must never change a toggle decision. */ }
    }
}
