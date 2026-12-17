using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Keen.Game2.Client.UI.Library.Controls.RadialMenu;
using Keen.Game2.Client.UI.TerminalScreen;
using Keen.VRage.UI.AvaloniaInterface.Bitmaps;
using static SE2TrackingGyroscope.Game.Hooks;

namespace SE2TrackingGyroscope.Game;

internal sealed partial class OreWheel
{
    private Grid? terminalRoot;
    private Border? overlay;
    private volatile TerminalScreenViewModel? terminalOwner;
    private IInputElement? previousFocus;
    private RadialMenu? wheelView;
    private readonly Image icon = new() { Width = 54, Height = 54, Stretch = Stretch.Uniform };
    private readonly Dictionary<int, Avalonia.Media.Imaging.Bitmap> icons = new();
    private bool pointerLogged;

    private void OpenTerminal()
    {
        var root = (Application.Current?.ApplicationLifetime as
            Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        var owner = root?.GetVisualDescendants().OfType<TerminalScreen>()
            .SingleOrDefault(s => GyroInspector.OwnsTerminal(access, s));
        if (owner?.Content is not Grid grid || owner.DataContext is not TerminalScreenViewModel vm)
            throw new InvalidOperationException("Designated terminal root unavailable");

        terminalRoot = grid;
        previousFocus = root?.FocusManager?.GetFocusedElement();
        var radial = new RadialMenu
        {
            Width = WheelLayout.Diameter, Height = WheelLayout.Diameter, InnerRadius = 202, OuterRadius = 214,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            DataContext = layer
        };
        radial.PropertyChanged += (_, e) =>
        {
            if (e.Property == RadialMenu.HoveredItemProperty) layer.HoveredItem = radial.HoveredItem;
        };
        overlay = new Border
        {
            Background = Brush.Parse("#A008101B"), ZIndex = int.MaxValue, Focusable = true,
            Child = radial, ClipToBounds = true
        };
        Grid.SetColumnSpan(overlay, Math.Max(1, grid.ColumnDefinitions.Count));
        Grid.SetRowSpan(overlay, Math.Max(1, grid.RowDefinitions.Count));
        grid.Children.Add(overlay);
        terminalOwner = vm;
        overlay.Focus();
        overlay.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Right && open == this)
                Finish(cancel: true, reason: "terminal right click");
            e.Handled = true;
        };
        Trace($"Terminal overlay: root={grid.Bounds}, z={overlay.ZIndex}, focus={overlay.IsFocused}, hit={overlay.IsHitTestVisible}");
    }

    // The terminal routes its close action through this VM, separately from Avalonia key events.
    internal static bool ConsumeTerminalClose(TerminalScreenViewModel owner)
    {
        var current = open;
        if (current == null || !ReferenceEquals(current.terminalOwner, owner)) return false;
        void CloseOverlay()
        {
            if (open == current) current.Finish(cancel: true, reason: "terminal Escape");
        }
        if (Dispatcher.UIThread.CheckAccess()) CloseOverlay();
        else Dispatcher.UIThread.Post(CloseOverlay);
        return true;
    }

    private void DetachLayout()
    {
        terminalOwner = null;
        if (window != null) window.SizeChanged -= Resize;
        if (wheelView != null) wheelView.PointerMoved -= PointerProbe;
        if (overlay != null && terminalRoot != null)
        {
            bool restore = overlay.IsKeyboardFocusWithin && Hooks.GameWindow?.IsActive == true;
            terminalRoot.Children.Remove(overlay);
            if (restore && previousFocus is Control { IsEffectivelyVisible: true } control)
                control.Focus();
            Trace($"Terminal overlay removed: focusRestored={previousFocus?.IsFocused}");
        }
        icon.Source = null;
        foreach (var bitmap in icons.Values) bitmap.Dispose();
        icons.Clear();
    }

    private void PointerProbe(object? sender, PointerEventArgs e)
    {
        if (pointerLogged) return;
        pointerLogged = true;
        Trace($"Wheel pointer: source={e.Source?.GetType().Name}, captured={e.Pointer.Captured?.GetType().Name ?? "none"}, position={e.GetPosition(wheelView)}");
    }

    private void Resize(object? sender, SizeChangedEventArgs e) =>
        Dispatcher.UIThread.Post(() => { if (open == this) Fit(); }, DispatcherPriority.Background);

    private void Fit()
    {
        if (wheelView == null || window == null) return;
        var size = window.ClientSize;
        // Translate both viewport corners into the native layout's units. The parent
        // can already be scaled by SE2, so never apply the monitor DPI a second time.
        if (wheelView.GetVisualParent() is not Visual parent ||
            window.TranslatePoint(default, parent) is not Point start ||
            window.TranslatePoint(new Point(size.Width, size.Height), parent) is not Point end) return;
        var placement = WheelLayout.Place(start.X, start.Y, end.X, end.Y,
            wheelView.Bounds.Center.X, wheelView.Bounds.Center.Y);
        double scale = placement.Scale;
        wheelView.RenderTransformOrigin = RelativePoint.Center;
        wheelView.RenderTransform = new MatrixTransform(new Matrix(scale, 0, 0, scale, placement.X, placement.Y));
        Dispatcher.UIThread.Post(() =>
        {
            if (open != this) return;
            var corner = wheelView.TranslatePoint(default, window);
            var centre = wheelView.TranslatePoint(new Rect(wheelView.Bounds.Size).Center, window);
            Trace($"Layout: viewport={size}, dpi={window.RenderScaling}, scale={scale}, origin={corner}, centre={centre}, bounds={wheelView.Bounds}, parent={wheelView.Parent?.GetType().Name}, hit={wheelView.IsHitTestVisible}, clip={wheelView.ClipToBounds}, overlay={overlay?.Bounds}");
        }, DispatcherPriority.Background);
    }

    private Control Refine(RadialMenu radial, Grid host)
    {
        wheelView = radial;
        radial.PointerMoved += PointerProbe;
        window!.SizeChanged += Resize;
        Fit();

        // RadialMenu.Draw preserves the first template child and appends slices and paths.
        // Suppress the native centre only on this instance.
        if (host.Children.FirstOrDefault() is Control native && native is not RadialSlice)
            native.IsVisible = false;
        host.Children.Add(new Border
        {
            Width = 832, Height = 832, CornerRadius = new CornerRadius(416), ZIndex = -1,
            Background = Brush.Parse("#ED081521"), IsHitTestVisible = false
        });
        foreach (var slice in radial.Slices)
        {
            slice.ContentSize = 104;
            var path = slice.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()
                .FirstOrDefault(p => p.Name == "PART_Slice");
            if (path == null) continue;
            var accent = Brush.Parse("#72F3FF");
            void Outline(bool hovered)
            {
                path.Stroke = hovered ? accent : Brushes.Transparent;
                path.StrokeThickness = hovered ? 5 : 0;
            }
            slice.PointerEntered += (_, _) => Outline(true);
            slice.PointerExited += (_, _) => Outline(false);
            Outline(slice.IsPointerOver);
        }
        host.Children.Add(new Border
        {
            Width = 400, Height = 400, CornerRadius = new CornerRadius(200),
            Background = Brush.Parse("#FC0C1926"), IsHitTestVisible = false
        });
        var panel = new Grid
        {
            Width = WheelLayout.CentreWidth, Height = WheelLayout.CentreHeight,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            RowDefinitions = new RowDefinitions("32,42,58,52,48,40")
        };
        void Row(int row, Control child)
        {
            var box = new Viewbox
            {
                Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
                Child = child, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(box, row);
            panel.Children.Add(box);
        }
        var title = Text(21);
        title.Text = "Tracking Gyroscope";
        title.FontWeight = FontWeight.Bold;
        Row(0, title);
        if (recipients.Length > 1)
        {
            var next = new Button { Content = identity };
            next.Click += (_, _) => { gesture.NextRecipient(); Refresh(); };
            Row(1, next);
        }
        else Row(1, identity);
        Row(2, icon);
        heading.Foreground = Brushes.Cyan;
        Row(3, new StackPanel { Children = { heading, selected } });
        off.Click += (_, _) => Finish(offAction: true);
        Row(4, off);
        var hint = Text(15);
        hint.Text = gesture.HeldMode ? "Release to select  ·  Esc to cancel" : "Click to select  ·  Esc to cancel";
        Row(5, hint);
        host.Children.Add(currentMark);
        host.Children.Add(hoverMark);
        host.Children.Add(panel);
        return panel;
    }

    private void UpdateMaterial(int index)
    {
        if (wheelView == null || index < 0) { icon.Source = null; return; }
        if (!icons.TryGetValue(index, out var bitmap))
        {
            icon.Source = null;
            if (MarkupImageConvert.Convert(layer.RadialMenuPanels[index]?.Icon)
                is not Avalonia.Media.Imaging.Bitmap image) return;
            icons.Add(index, bitmap = image);
        }
        icon.Source = bitmap;
    }
}

