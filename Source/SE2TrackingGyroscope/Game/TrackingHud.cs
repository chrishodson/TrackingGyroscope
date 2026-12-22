using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Keen.Game2.Client.UI.HUD.Cockpit;
using SE2Core;

namespace SE2TrackingGyroscope.Game;

// Avalonia only. The native cockpit grid owns our non-interactive overlay.
internal sealed class TrackingHud : Grid
{
    private static readonly IBrush Cyan = Brush("#54E2EF"), Gold = Brush("#FFBA50"),
        Green = Brush("#85F598"), White = Brush("#ECF8FF");
    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
    private static readonly DispatcherTimer Timer = new() { Interval = TimeSpan.FromMilliseconds(25) };
    private static TrackingHud? overlay;
    private static CockpitHUDScreen? screen;
    private static long retry;

    private readonly Indicators cues = new();
    private readonly TextBlock name = new() { Foreground = Gold, FontSize = 16, MaxWidth = 145,
        TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock steering = new() { Foreground = White, FontSize = 14 };
    private readonly TextBlock status = new() { Foreground = Cyan, FontSize = 14 };
    private readonly TextBlock values = new() { Foreground = White, FontSize = 16 };
    private Guid? material;
    private (double, double)? numbers;

    static TrackingHud() => Timer.Tick += (_, _) =>
    {
        if (!Hooks.FeedbackAvailable) { Detach("feature unavailable"); Timer.Stop(); return; }
        Hooks.RenderGuard(RefreshSafely);
    };

    private TrackingHud()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        row.Children.Add(name);
        row.Children.Add(values);
        var content = new StackPanel { Spacing = 2 };
        content.Children.Add(row);
        content.Children.Add(status);
        content.Children.Add(steering);
        var plate = new Border
        {
            Background = Brush("#D209202C"), BorderBrush = Cyan, BorderThickness = new Thickness(2,0,0,0),
            Padding = new Thickness(12,6), Child = content
        };
        // Top centre leaves the native bottom resource clusters and flight reticle clear.
        Children.Add(new Viewbox
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
            MaxWidth = 360, MaxHeight = 86, Margin = new Thickness(24,80,24,0),
            Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = plate
        });
        Children.Add(cues);
    }

    internal static void Start()
    {
        if (!Timer.IsEnabled) Timer.Start();
    }

    private static void Detach(string reason)
    {
        if (overlay == null) { screen = null; return; }
        if (overlay?.Parent is Grid grid) grid.Children.Remove(overlay);
        Log.Write($"[HUD 005a] Detached from cockpit grid. Reason={reason}, parentCleared={overlay?.Parent == null}");
        overlay = null;
        screen = null;
    }

    private static void RefreshSafely()
    {
        try { Refresh(); }
        catch
        {
            Detach("UI error");
            retry = Environment.TickCount64 + 1000;
            throw;
        }
    }

    private static void Refresh()
    {
        if (Hooks.ReadFrame() is not { } frame)
        {
            Detach("no current HUD frame");
            Timer.Stop();
            retry = 0;
            return;
        }
        if (screen == null || !screen.IsEffectivelyVisible || screen.GetVisualRoot() == null ||
            overlay?.Parent != screen.Content)
        {
            Detach("cockpit screen hidden or replaced");
            long now = Environment.TickCount64;
            if (now < retry) return;
            retry = now + 500;
            var root = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
            var candidate = root?.GetVisualDescendants().OfType<CockpitHUDScreen>()
                .FirstOrDefault(s => s.IsEffectivelyVisible && s.Content is Grid);
            if (candidate?.Content is not Grid host) return;
            screen = candidate;
            overlay = new TrackingHud();
            SetRowSpan(overlay, Math.Max(1,host.RowDefinitions.Count));
            SetColumnSpan(overlay, Math.Max(1,host.ColumnDefinitions.Count));
            host.Children.Add(overlay);
            Log.Write($"[HUD 005a] Attached to native cockpit grid. Gyro #{frame.Gyro}, seat={frame.Seat}");
        }
        if (overlay == null) return;
        bool visible = screen.DataContext is CockpitHUDScreenViewModel vm &&
            vm.FlightHUDViewModel is { HiddenByToggle: false };
        if (overlay.IsVisible != visible) Log.Write($"[HUD] Native visibility={visible}.");
        overlay.IsVisible = visible;
        if (visible) overlay.Display(frame);
    }

    private void Display(in HudFrame frame)
    {
        if (material != frame.Material)
        {
            name.Text = OreWheel.NameOf(frame.Material);
            material = frame.Material;
            Log.Write($"[HUD] Displaying {name.Text}, viewport={Bounds.Size}.");
        }
        var mode = SteeringDrive.Status(frame.Gyro);
        if (steering.Text != mode) steering.Text = mode;
        var info = frame.Info;
        if (status.Text != info.Status)
        {
            status.Text = info.Status;
            status.Foreground = info.Aim?.Band == AlignmentBand.Aligned ? Green : Cyan;
        }
        (double,double)? next = info.Aim is { } a ? (Math.Round(a.Metres,1), Math.Round(a.Degrees,2)) : null;
        if (next != numbers)
        {
            values.Text = info.Values;
            numbers = next;
        }
        cues.Update(frame);
    }

    private sealed class Indicators : Control
    {
        private static readonly Pen Axis = new(Cyan,2), Deposit = new(Gold,2.4),
            Lock = new(Green,2.5), Outline = new(Brush("#DD061419"),4.5);
        private HudFrame current;
        private readonly OrientationTrace trace = new();
        private bool diagnosticError;

        internal void Update(in HudFrame frame)
        {
            current = frame;
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            var w = Bounds.Width;
            var h = Bounds.Height;
            var projected = HudProjection.Project(current.Camera, current.Forward, true, w, h);
            if (projected is { } axis)
                DrawCue(context, axis, true, current.Info.Aim?.Band == AlignmentBand.Aligned);
            if (current.Info.Centre is { } p && HudProjection.Project(current.Camera, p, false, w, h) is { } target)
                DrawCue(context, target, false, false);
            if (!diagnosticError && w > 0 && h > 0)
            {
                try { TraceRenderedCue(projected, w, h); }
                catch (Exception ex)
                {
                    diagnosticError = true;
                    Log.Write($"[HUD 005a] Orientation diagnostics unavailable: {ex.GetType().Name}");
                }
            }
        }

        private void TraceRenderedCue(Cue? projected, double width, double height)
        {
            var basis = current.Basis;
            var f = current.Forward;
            var state = new OrientationState(current.Gyro, current.Seat, current.Material, basis.Describe(f),
                projected?.Edge, current.Info.State, current.Info.Aim?.Band, width, height);
            if (!trace.Changed(state, Environment.TickCount64)) return;
            string position = "unprojectable";
            if (projected is { } cue)
            {
                position = FormattableString.Invariant(
                    $"{(cue.Edge ? "edge-clamped" : "on-screen")} localDip=({cue.X:F2},{cue.Y:F2})");
                if (TopLevel.GetTopLevel(this) is { } top &&
                    this.TranslatePoint(new Point(cue.X, cue.Y), top) is { } pt)
                {
                    var scale = top.RenderScaling;
                    position += FormattableString.Invariant(
                        $" viewportPx=({pt.X*scale:F2},{pt.Y*scale:F2}) scale={scale:F3}");
                }
                else position += " viewportPx=unavailable";
            }
            var m = current.Camera;
            var clip = new Vector3D(f.X*m.M11 + f.Y*m.M21 + f.Z*m.M31,
                f.X*m.M12 + f.Y*m.M22 + f.Z*m.M32, f.X*m.M14 + f.Y*m.M24 + f.Z*m.M34);
            Log.Write($"[HUD 005a] Gyro #{current.Gyro} seat={current.Seat} cockpit world forward={basis.Forward} " +
                $"up={basis.Up} right={basis.Right} gyroForward={f} relative={state.Relative} " +
                $"dot(F,U,R)={basis.Components(f)} clip(X,Y,W)={clip} boundsDip={width}x{height} " +
                $"reticle={position} status={current.Info.Status} angleDeg={current.Info.Aim?.Degrees.ToString("F4") ?? "unavailable"}");
        }

        private static void DrawCue(DrawingContext dc, Cue cue, bool axis, bool aligned)
        {
            var pen = axis ? Axis : Deposit;
            var centre = new Point(cue.X, cue.Y);
            if (axis)
            {
                dc.DrawEllipse(null, Outline, centre, 13, 13);
                dc.DrawEllipse(null, Axis, centre, 13, 13);
                for (int k = 0; k < 4; k++)
                {
                    var d = Cardinal(k);
                    Line(dc, Axis, centre + d*10, centre + d*17);
                }
                if (aligned) dc.DrawEllipse(null, Lock, centre, 20, 20);
            }
            else
            {
                for (int k = 0; k < 4; k++)
                    Line(dc, Deposit, centre + Cardinal(k)*8, centre + Cardinal(k+1)*8);
            }
            if (!cue.Edge) return;
            var dir = new Vector(cue.Dx, cue.Dy);
            var side = new Vector(-cue.Dy, cue.Dx)*5;
            var tip = centre + dir*(axis ? 21 : 12);
            Line(dc, pen, tip, tip-dir*5+side);
            Line(dc, pen, tip, tip-dir*5-side);
        }

        private static Vector Cardinal(int i) => (i & 3) switch
        {
            0 => new(0,-1), 1 => new(1,0), 2 => new(0,1), _ => new(-1,0)
        };

        private static void Line(DrawingContext dc, Pen pen, Point a, Point b)
        {
            dc.DrawLine(Outline,a,b);
            dc.DrawLine(pen,a,b);
        }
    }
}
