using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Keen.Game2.Client.UI.InGame;
using Keen.Game2.Client.UI.Library.Controls.QuickMenu;
using Keen.Game2.Client.UI.Library.Controls.RadialMenu;
using Keen.Game2.Simulation.WorldObjects.Tools.Voxels;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Utils;
using Keen.VRage.Voxels.Definitions;
using SE2Core;
using Keen.VRage.UI.Screens;
using Keen.Game2.Client.UI.TerminalScreen;
using static SE2TrackingGyroscope.Game.Hooks;

namespace SE2TrackingGyroscope.Game;

// UI thread only. SE2 owns the input-exclusive screen, pointer and focus stack.
// Never set a global cursor flag or patch flight controls.
internal sealed partial class OreWheel
{
    private static Hooks.Access? waiting;
    private static volatile OreWheel? open;
    internal static System.Reflection.PropertyInfo? InputBelow, LowerScreens;
    private readonly Hooks.Access access;
    private readonly Hooks.Recipient[] recipients;
    private readonly WheelGesture gesture;
    private readonly Menu? menu;
    private readonly RadialMenuViewModel layer;
    private readonly TextBlock heading = Text(22);
    private readonly TextBlock selected = Text(16);
    private readonly TextBlock identity = Text(17);
    private readonly Button off = new() { Content = "Tracking Off", HorizontalAlignment = HorizontalAlignment.Center };
    private readonly DispatcherTimer attach = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly Border currentMark = Dot(Brushes.White);
    private readonly Border hoverMark = Dot(Brushes.Cyan);
    private int attempts;
    private Window? window;
    private IObservableDisposable? screen;
    private string? closing;

    private static TextBlock Text(double size) => new()
    {
        FontSize = size, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
        Foreground = Brushes.White, MaxWidth = WheelLayout.CentreWidth
    };

    private static Border Dot(IBrush color) => new()
    {
        Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = color,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        IsHitTestVisible = false, IsVisible = false
    };

    private sealed class Menu(QuickMenuDefinition definition, OreWheel owner)
        : QuickMenuScreenViewModel(definition, new QuickMenuData())
    {
        protected override void OnCloseRequested()
        {
            owner.closing = "native CancelRadialMenu";
            Trace("Native close requested: CancelRadialMenu");
            base.OnCloseRequested();
        }

        protected override void SelectionChanged(BaseRadialMenuPanel? panel)
        {
            if (panel == null || owner.gesture.HeldMode) return;
            owner.Highlight(panel);
            owner.Finish(reason: "terminal ore click");
        }

        protected override void HoverChanged(BaseRadialMenuPanel? panel) => owner.Highlight(panel);
    }

    private static Keen.Game2.Simulation.WorldObjects.Items.ItemDefinition Item(Guid id)
    {
        var defs = Singleton<DefinitionManager>.Instance;
        if (!defs.TryGetDefinition<VoxelMaterialDefinition>(id, out var material))
            throw new InvalidOperationException($"Missing voxel material {id}");
        var mapping = defs.GetPostProcessor<VoxelMaterialGameDefinitionPostProcessor>().Get(material);
        if (!mapping.VoxelMaterialDefinition.Contains(material))
            throw new InvalidOperationException($"Missing ore mapping {id}");
        return mapping.YieldType;
    }

    internal static string NameOf(Guid? id) => id.HasValue ? Item(id.Value).DisplayName.EvaluateText() : "Off";

    private OreWheel(Hooks.Access access, Hooks.Recipient[] recipients)
    {
        this.access = access;
        this.recipients = recipients;
        gesture = new(access.Hold, recipients.Length);
        if (access.Terminal != null)
        {
            layer = new RadialMenuViewModel(new RadialMenuData(), TerminalSelection, Highlight);
        }
        else
        {
            var defs = Singleton<DefinitionManager>.Instance;
            if (!defs.TryGetDefinition<QuickMenuDefinition>(new Guid("183da096-9d49-4d8c-9954-7c00153ed90e"), out var def))
                throw new InvalidOperationException("Missing native QuickMenuDefinition");
            menu = new Menu(def, this);
            layer = menu.ActiveLayer;
        }
        foreach (var id in OreCatalog.Materials)
        {
            var item = Item(id);
            layer.RadialMenuPanels.Add(new BaseRadialMenuPanel
            {
                DisplayName = item.DisplayName.EvaluateText(), Icon = item.Icon, HoverIcon = item.Icon
            });
        }
        attach.Tick += (_, _) => AttachCentre();
    }

    internal static bool Reserve(Hooks.Access access)
    {
        Trace($"Reserve: open={open != null}, pending={waiting != null}");
        if (open != null || waiting != null) { Trace("Rejected: wheel already open or pending"); return false; }
        if (!FocusAllowed(access)) return false;
        waiting = access;
        DispatcherTimer.RunOnce(() =>
        {
            if (ReferenceEquals(waiting, access)) Cancel("server lookup timeout");
        }, TimeSpan.FromSeconds(3));
        return true;
    }

    // The VRage Avalonia adapter's Activate focuses InputRoot without invoking
    // WindowImpl.Activated. The actual game window owns foreground activation.
    internal static void LogFocus()
    {
        var host = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        var focus = host?.FocusManager?.GetFocusedElement();
        Trace($"Input focus: gameActive={Hooks.GameWindow?.IsActive.ToString() ?? "missing"}, avaloniaActive={host?.IsActive.ToString() ?? "missing"}, focus={focus?.GetType().Name ?? "none"}, directTextBox={focus is TextBox}");
    }

    internal static bool CanSteer(long press = 0)
    {
        if (open == null && waiting == null) return FocusAllowed(null, press);
        if (press != 0) SteeringDrive.KeyEvent(press, open != null ? "rejected: selector open" : "rejected: selector pending");
        return false;
    }

    private static bool FocusAllowed(Hooks.Access? access, long press = 0)
    {
        var host = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        var game = Hooks.GameWindow;
        var focus = host?.FocusManager?.GetFocusedElement();
        var visual = focus as Visual;
        bool typing = focus is TextBox || visual?.GetVisualAncestors().OfType<TextBox>().Any() == true;
        var focusedScreen = visual?.GetVisualAncestors().OfType<ScreenView>().FirstOrDefault();
        bool terminal = access?.Terminal != null;
        var screens = new List<WheelScreen>();
        foreach (var view in host?.GetVisualDescendants().OfType<ScreenView>() ?? [])
        {
            if (!view.IsEffectivelyVisible || !view.IsEnabled) continue;
            var vm = view.DataContext as ScreenViewModel;
            bool own = terminal && view is TerminalScreen && GyroInspector.OwnsTerminal(access!, view);
            screens.Add(new(view.GetType().Name, vm?.NeedsGeneralUIInput ?? true,
                vm != null && LowerScreens?.GetValue(vm) is true,
                vm != null && InputBelow?.GetValue(vm) is true, own, ReferenceEquals(view, focusedScreen)));
        }
        var blockers = screens.Where(s => s.Blocks(terminal)).ToArray();
        bool unrelated = blockers.Length != 0;
        bool chat = focus?.GetType().Name.Contains("Chat", StringComparison.OrdinalIgnoreCase) == true ||
            visual?.GetVisualAncestors().Any(x => x.GetType().Name.Contains("Chat", StringComparison.OrdinalIgnoreCase)) == true;
        if (access != null) Trace($"Focus: host={host != null}, avaloniaActive={host?.IsActive}, hostVisible={host?.IsVisible}, gameActive={game?.IsActive}, showCursor={game?.ShowCursor}, captured={game?.CaptureCursor}, focus={focus?.GetType().Name ?? "none"}, focusScreen={focusedScreen?.GetType().Name ?? "none"}, typing={typing}, chat={chat}, unrelated={unrelated}, passive=[{string.Join(",", screens.Where(s => s.Passive).Select(s => s.Name))}], blockers=[{string.Join(",", blockers.Select(s => s.Name))}]");
        string? reason = WheelScreen.Reject(host != null, game?.IsActive == true, typing, chat,
            terminal, game?.ShowCursor == true, screens);
        if (access != null && reason != null) Trace($"Rejected: {reason}");
        if (press != 0) SteeringDrive.KeyEvent(press, $"focus={reason ?? "allowed"} gameActive={game?.IsActive} uiActive={host?.IsActive} cursor={game?.ShowCursor} captured={game?.CaptureCursor} typing={typing} chat={chat} focused={focus?.GetType().Name} blockers={string.Join(",",blockers.Select(s=>s.Name))}");
        return reason == null;
    }

    internal static void Show(Hooks.Access access, Hooks.Recipient[] blocks, SessionInGameUISessionComponent ui)
    {
        Trace($"Show entered: sameRequest={ReferenceEquals(waiting, access)}, recipients={blocks.Length}");
        if (!ReferenceEquals(waiting, access)) { Trace("Rejected: cancelled or superseded"); return; }
        waiting = null;
        if (!FocusAllowed(access)) return;
        if (blocks.Length == 0)
        {
            Log.Write("No eligible designated gyro on this grid.");
            return;
        }
        Trace("Constructing native radial panels");
        OreWheel wheel;
        try { wheel = new OreWheel(access, blocks); }
        catch (Exception ex) { Trace($"Construction failed: {ex}"); throw; }
        Trace($"Constructed {wheel.layer.RadialMenuPanels.Count} panels, terminalOverlay={wheel.menu == null}");
        open = wheel;
        try
        {
            if (wheel.menu == null) wheel.OpenTerminal();
            else
            {
                wheel.screen = ui.OpenQuickMenu(wheel.menu) ?? throw new InvalidOperationException("Quick menu unavailable");
                wheel.screen.OnDisposed += wheel.Disposed;
            }
            wheel.attach.Start();
            Log.Write($"Native ore menu opened for {blocks.Length} eligible gyro(s).");
        }
        catch (Exception ex)
        {
            Trace($"Menu opening failed: {ex}");
            wheel.Finish(cancel: true, reason: "screen creation failed");
            throw;
        }
    }

    internal static void CancelTerminal()
    {
        if (waiting?.Terminal != null || open?.access.Terminal != null) Cancel("terminal selection reset");
    }

    internal static void Cancel() => Cancel("session or feature changed");
    internal static void Cancel(string reason)
    {
        if (waiting != null) Trace($"Pending request cancelled: {reason}");
        waiting = null;
        open?.Finish(cancel: true, reason: reason);
    }

    internal static void Release()
    {
        if (waiting?.Hold == true) Cancel("shortcut released before menu ready");
        else if (open?.gesture.HeldMode == true) open.Finish(cancel: Hooks.GameWindow?.IsActive != true, reason: "shortcut release");
        else Trace("Release ignored: no held wheel");
    }

    private void AttachCentre()
    {
        try
        {
            var root = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
            var radial = root?.GetVisualDescendants().OfType<RadialMenu>()
                .FirstOrDefault(r => ReferenceEquals(r.DataContext, layer));
            if (root == null || radial?.Slices.FirstOrDefault()?.Parent is not Grid host)
            {
                if (attempts == 0) Trace($"Waiting for native layer: root={root != null}, radial={radial != null}, slices={radial?.Slices.Count()}");
                if (++attempts < 30) return;
                throw new InvalidOperationException("Native radial content unavailable");
            }
            attach.Stop();
            window = root;
            window.Deactivated += Deactivated;
            var centre = Refine(radial, host);
            Refresh();
            Trace($"Attached: layer={host.GetType().Name}, radialVisible={radial.IsEffectivelyVisible}, centreVisible={centre.IsEffectivelyVisible}, slices={radial.Slices.Count()}, bounds={radial.Bounds}, cursor={Hooks.GameWindow?.ShowCursor}");
        }
        catch (Exception ex)
        {
            Log.Write($"Ore wheel UI failed: {ex}");
            Finish(cancel: true, reason: "UI attachment failure");
        }
    }

    private void TerminalSelection(BaseRadialMenuPanel? panel)
    {
        if (panel == null || gesture.HeldMode || open != this) return;
        Highlight(panel);
        Finish(reason: "terminal ore click");
    }

    private void Highlight(BaseRadialMenuPanel? panel)
    {
        if (open != this) return;
        gesture.Hover = panel == null ? -1 : layer.RadialMenuPanels.IndexOf(panel);
        Refresh();
    }

    private static void Mark(Border mark, int index, double radius)
    {
        mark.IsVisible = index >= 0;
        if (index < 0) return;
        double angle = 2 * Math.PI * index / OreCatalog.Materials.Count;
        mark.RenderTransform = new TranslateTransform(radius * Math.Sin(angle), -radius * Math.Cos(angle));
    }

    private void Refresh()
    {
        var panels = layer.RadialMenuPanels;
        var block = gesture.Recipient < 0 ? null : recipients[gesture.Recipient];
        int index = -1;
        if (block?.Target is Guid id)
            for (int i = 0; i < OreCatalog.Materials.Count; i++)
                if (OreCatalog.Materials[i] == id) index = i;
        identity.Text = block == null ? "Choose / next gyro" : $"Gyro #{block.Id}  ·  {block.Cell}" +
            (recipients.Length > 1 ? "  ·  Next ›" : "");
        off.IsEnabled = block != null;
        selected.Text = "Current: " + (index < 0 ? "Off" : panels[index]?.DisplayName);
        heading.Text = gesture.Hover < 0 ? "Select ore" : panels[gesture.Hover]?.DisplayName;
        UpdateMaterial(gesture.Hover >= 0 ? gesture.Hover : index);
        Mark(currentMark, index, 237);
        Mark(hoverMark, gesture.Hover, 380);
    }

    private void Deactivated(object? sender, EventArgs e) => Finish(cancel: true, reason: "window deactivated");

    private void Disposed(IObservableDisposable _)
    {
        Trace($"Screen disposed: {closing ?? "native dismissal or cancellation"}");
        if (screen != null) screen.OnDisposed -= Disposed;
        if (Dispatcher.UIThread.CheckAccess()) Cleanup();
        else Dispatcher.UIThread.Post(Cleanup);
    }

    private void Cleanup()
    {
        if (open == this) open = null;
        attach.Stop();
        if (window != null) window.Deactivated -= Deactivated;
        DetachLayout();
    }

    private void Finish(bool cancel = false, bool offAction = false, string reason = "explicit Off")
    {
        if (open != this) return;
        cancel |= closing != null;
        if (!cancel && access.Terminal != null &&
            (GameWindow?.IsActive != true || terminalRoot?.GetVisualAncestors().OfType<TerminalScreen>()
                .FirstOrDefault() is not { } owner || !GyroInspector.OwnsTerminal(access, owner)))
        {
            cancel = true;
            reason = "terminal focus or block changed";
        }
        var choice = gesture.Finish(cancel, offAction);
        closing = reason;
        Trace($"Closing: {reason}, cancel={cancel}, hover={gesture.Hover}, recipient={gesture.Recipient}, result={(choice == null ? "unchanged" : choice.Material?.ToString() ?? "Off")}");
        Cleanup();
        try { menu?.DismissCurrent(); }
        catch (Exception ex)
        {
            Log.Write($"Ore wheel dismissal failed: {ex}");
            screen?.Dispose();
            return;
        }
        if (choice != null) Hooks.Commit(access, recipients[gesture.Recipient].Id, choice);
    }
}
