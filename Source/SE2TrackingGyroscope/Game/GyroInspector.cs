using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel;
using SE2Core;
using Keen.VRage.UI.Screens;

namespace SE2TrackingGyroscope.Game;

// All controls and selection state stay on the Avalonia UI thread.
internal sealed class GyroInspector
{
    private static GyroInspector? active;
    private readonly ControlPanelViewModel model;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly TextBlock label = new() { FontSize = 16, TextWrapping = TextWrapping.Wrap };
    private readonly Button toggle = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button select = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button steer = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button hud = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly StackPanel panel = new() { Spacing = 6, Margin = new Thickness(8), IsVisible = false };
    private readonly StackPanel wrapper = new();
    private ScrollViewer? scroll;
    private ItemsControl? list;
    private Hooks.Request? current;
    private Hooks.Reading? displayed;
    private long sentAt;
    private readonly Border[] markers = new Border[3];
    private int misses;

    private GyroInspector(ControlPanelViewModel vm)
    {
        model = vm;
        panel.Children.Add(label);
        // A signed dot plot stays in the inspector and disappears with the selection.
        for (int i = 0; i < markers.Length; i++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var track = new Canvas { Width = 126, Height = 18 };
            var bar = new Border { Width = 120, Height = 2, Background = Brushes.Gray };
            Canvas.SetTop(bar, 8);
            Canvas.SetLeft(bar, 3);
            track.Children.Add(bar);
            var zero = new Border { Width = 2, Height = 16, Background = Brushes.Gray };
            Canvas.SetLeft(zero, 62);
            track.Children.Add(zero);
            markers[i] = new Border { Width = 6, Height = 10, Background = Brushes.Cyan };
            Canvas.SetTop(markers[i], 4);
            track.Children.Add(markers[i]);
            row.Children.Add(new TextBlock { Text = "XYZ"[i] + "   -1" });
            row.Children.Add(track);
            row.Children.Add(new TextBlock { Text = "+1" });
            panel.Children.Add(row);
        }
        panel.Children.Add(toggle);
        panel.Children.Add(select);
        panel.Children.Add(hud);
        panel.Children.Add(steer);
        steer.Click += (_, _) => Guard(() =>
        {
            if (current == null || displayed is not { Designated: true, StandbyFor: null } || !Matches(current)) return;
            steer.IsEnabled = hud.IsEnabled = toggle.IsEnabled = select.IsEnabled = false;
            if (displayed.Armed) SteeringDrive.Stop("Pilot disabled", displayed.Identity);
            // Off is immediate. The server refresh must not replay it on a later engagement.
            var epoch = displayed.Armed ? null : SteeringDrive.EngagementEpoch;
            if (!displayed.Armed && epoch == null) SteeringDrive.Reject("Manual input");
            sentAt = Environment.TickCount64;
            current = current with { ArmEpoch = epoch, ExpectedIdentity = displayed.Identity };
            Hooks.Submit(current);
        });
        hud.Click += (_, _) => Guard(() =>
        {
            if (current == null || displayed is not { Designated: true } || !Matches(current)) return;
            steer.IsEnabled = hud.IsEnabled = toggle.IsEnabled = select.IsEnabled = false;
            sentAt = Environment.TickCount64;
            current = current with { Hud = !displayed.ShowHud, ExpectedIdentity = displayed.Identity };
            Hooks.Submit(current);
        });
        select.Click += (_, _) =>
        {
            Hooks.Trace($"Terminal Select Target clicked, active={active == this}, enabled={select.IsEnabled}, visible={select.IsEffectivelyVisible}");
            if (active != this) { Hooks.Trace("Rejected: stale terminal inspector"); return; }
            Guard(() => { OreWheel.LogFocus(); OpenTarget(false); });
        };
        toggle.Click += (_, _) => Guard(Change);
        timer.Tick += (_, _) => Guard(Poll);
    }

    public static void Open(ControlPanelViewModel vm)
    {
        active?.Detach();
        active = new GyroInspector(vm);
        active.timer.Start();
    }

    public static void Close(ControlPanelViewModel vm)
    {
        if (active?.model != vm) return;
        active.Detach();
        active = null;
    }

    private void Guard(Action action)
    {
        if (active != this) return;
        try { action(); }
        catch (Exception ex)
        {
            Log.Write($"Inspector disabled: {ex}");
            Close(model);
        }
    }

    private void Reset()
    {
        OreWheel.CancelTerminal();
        Hooks.Submit(null);
        current = null;
        displayed = null;
        sentAt = 0;
        panel.IsVisible = false;
        misses = 0;
    }

    private void Detach()
    {
        timer.Stop();
        Reset();
        wrapper.Children.Clear();
        if (scroll?.Content == wrapper) scroll.Content = list;
    }

    private bool Mount()
    {
        if (scroll?.Content == wrapper) return true;
        if (model.Inspector == null || Application.Current?.ApplicationLifetime is not
            IClassicDesktopStyleApplicationLifetime { MainWindow: { } window }) return false;
        // Look only for this inspector's native property list. Leave unknown layouts untouched.
        var items = window.GetVisualDescendants().OfType<ItemsControl>().FirstOrDefault(x =>
            x.IsEffectivelyVisible && ReferenceEquals(x.ItemsSource, model.Inspector.PropertyElements));
        if (items?.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault() is not { } host ||
            !ReferenceEquals(host.Content, items)) return false;

        list = items;
        scroll = host;
        host.Content = null;
        try
        {
            wrapper.Children.Add(panel);
            wrapper.Children.Add(items);
            host.Content = wrapper;
        }
        catch
        {
            wrapper.Children.Clear();
            host.Content = items;
            throw;
        }
        Log.Write("Control Panel gyroscope inspector attached.");
        return true;
    }

    private ControlPanelEntityViewModel? Selected() =>
        model.BlockTerminalSelection.Count == 1
            ? model.BlockTerminalSelection[0] as ControlPanelEntityViewModel : null;

    private bool Matches(Hooks.Request r) =>
        ReferenceEquals(r.World, Hooks.Server) && Selected() is { } selected &&
        selected.Model.EntityId == r.Block && model.ControlPanelModel is { } view &&
        view.InteractedEntity == r.Accessor;

    private void Poll()
    {
        if (current != null && !Matches(current)) Reset();
        if (sentAt != 0 && Environment.TickCount64 - sentAt > 3000) Reset();
        if (sentAt != 0 || Hooks.Server is not { } world || Selected() is not { } selected ||
            model.ControlPanelModel is not { } view) return;
        current ??= new(world, view.InteractedEntity, selected.Model.EntityId, null, null);
        sentAt = Environment.TickCount64;
        Hooks.Submit(current);
    }

    private void Change()
    {
        if (current == null || displayed == null || !Matches(current)) { Reset(); return; }
        steer.IsEnabled = hud.IsEnabled = toggle.IsEnabled = select.IsEnabled = false;
        sentAt = Environment.TickCount64;
        current = current with { Desired = !displayed.Designated, ExpectedIdentity = displayed.Identity };
        Hooks.Submit(current);
    }

    internal static bool OwnsTerminal(Hooks.Access access, ScreenView screen) =>
        active is { } view && access.Terminal is { } request && view.Matches(request) &&
        view.displayed is { Designated: true } reading && reading.Identity == access.Block &&
        view.select.IsEffectivelyVisible && view.select.IsEnabled &&
        ReferenceEquals(view.select.GetVisualAncestors().OfType<ScreenView>().FirstOrDefault(), screen);

    internal static bool TryShortcut()
    {
        if (active == null) return false;
        active.Guard(() => active.OpenTarget(true));
        return true;
    }

    private void OpenTarget(bool hold)
    {
        var matches = current != null && Matches(current);
        Hooks.Trace($"Terminal lookup: held={hold}, count={model.BlockTerminalSelection.Count}, request={current != null}, match={matches}, id={displayed?.Identity}, designated={displayed?.Designated}, ready={toggle.IsEnabled}, panel={panel.IsEffectivelyVisible}");
        if (current == null || !matches || displayed is not { Designated: true } ||
            !toggle.IsEnabled || !panel.IsEffectivelyVisible)
        {
            Hooks.Trace("Rejected: terminal requires a visible, ready, matching single designated gyro");
            return;
        }
        Hooks.Begin(new(current.World, current, displayed.Identity, null, hold));
    }

    public static void Receive(Hooks.Request request, Hooks.Reading? reading)
    {
        if (active is { } view) view.Guard(() => view.Apply(request, reading));
    }

    private void Apply(Hooks.Request request, Hooks.Reading? reading)
    {
        if (!ReferenceEquals(request, current)) return;
        if (!Matches(request)) { Reset(); return; }
        sentAt = 0;
        current = request with { Desired = null, ExpectedIdentity = null, Hud = null, ArmEpoch = null };
        displayed = reading;
        if (reading == null) { panel.IsVisible = false; return; }
        if (misses >= 8) return;
        if (!Mount())
        {
            if (++misses == 8) Log.Write("Gyroscope selected but terminal property list was not found.");
            return;
        }
        var f = reading.Forward;
        var m = reading.Mount;
        string axis = Math.Abs(m.X) > .5 ? (m.X > 0 ? "+X" : "-X") :
            Math.Abs(m.Y) > .5 ? (m.Y > 0 ? "+Y" : "-Y") : (m.Z > 0 ? "+Z" : "-Z");
        label.Text = $"#{reading.Identity}  {Selected()?.DisplayName}  ·  cell {reading.Cell}\n" +
            $"{(reading.Designated ? "Designated" : "Vanilla")}   |   {reading.Steering}\n" +
            (reading.Designated ? (reading.Target == null ? "Tracking Off\n" :
                $"{OreWheel.NameOf(reading.Target)} · {reading.Feedback.Status}\n" +
                (reading.Feedback.Aim.HasValue ? reading.Feedback.Values + "\n" : "") +
                (reading.Coverage.Length > 0 ? reading.Coverage + "\n" : "")) : "") +
            $"Mount → grid {axis}";
        Canvas.SetLeft(markers[0], 60 + 60 * f.X);
        Canvas.SetLeft(markers[1], 60 + 60 * f.Y);
        Canvas.SetLeft(markers[2], 60 + 60 * f.Z);
        toggle.Content = reading.Designated ? "Remove designation" : "Designate as Tracking Gyroscope";
        select.IsVisible = reading.Designated && Hooks.Available;
        if (select.IsVisible)
            select.Content = $"Select Target  ·  {OreWheel.NameOf(reading.Target)}";
        steer.IsVisible = reading.Designated && SteeringDrive.Available;
        steer.Content = reading.StandbyFor is long owner ? $"Standby  ·  Disable gyro #{owner} first" :
            $"Enable Steering  ·  {(reading.Armed ? "On" : "Off")}  ·  {SteeringDrive.Mode}";
        hud.IsVisible = reading.Designated && Hooks.FeedbackAvailable;
        hud.Content = reading.ShowHud ? "Show Tracking HUD  ·  On" : "Show Tracking HUD  ·  Off";
        steer.IsEnabled = reading.StandbyFor == null;
        hud.IsEnabled = toggle.IsEnabled = select.IsEnabled = true;
        panel.IsVisible = true;
    }
}
