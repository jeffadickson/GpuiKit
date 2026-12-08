using Rect = Avalonia.Rect;
using Size = Avalonia.Size;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GpuiKit.Core;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// Tooltips for any control: <c>GkTooltip.SetTip(button, "Save")</c> or <c>GkTooltip.Tip="Save"</c> in XAML. The lifecycle (show delay, grace-period switching
/// between triggers, delayed hide, dismissal on press) is the ported <see cref="TooltipOverlayModel"/>; this class supplies pointer input, the overlay surface and
/// the enter/switch animations. This is separate from Avalonia's own <c>ToolTip.Tip</c>, which is untouched.
/// <para>
/// Behaviour from the Rust component layer: a press dismisses the tooltip until the pointer leaves the trigger; a trigger removed from the tree cancels a pending
/// or visible tooltip. Not ported: touch platforms are not detected (Rust disables tooltips on iOS/Android), keyboard focus does not show tooltips (Rust does not
/// either), and the key-binding hint (<c>Kbd</c>) beside the text.
/// </para>
/// </summary>
public static class GkTooltip
{
    public static readonly AttachedProperty<object?> TipProperty =
        AvaloniaProperty.RegisterAttached<Control, Control, object?>("Tip", null);

    /// <summary>Preferred side; the tooltip falls back to the opposite side when it does not fit. Default (null) prefers above.</summary>
    public static readonly AttachedProperty<Placement?> PlacementProperty =
        AvaloniaProperty.RegisterAttached<Control, Control, Placement?>("Placement", null);

    /// <summary>Per-trigger show delay in milliseconds, overriding <see cref="TooltipDefaults.ShowDelayMs"/>.</summary>
    public static readonly AttachedProperty<int?> ShowDelayProperty =
        AvaloniaProperty.RegisterAttached<Control, Control, int?>("ShowDelay", null);

    private static readonly ConditionalWeakTable<Control, object> Pressed = new();

    static GkTooltip()
    {
        TipProperty.Changed.AddClassHandler<Control>(OnTipChanged);
    }

    public static object? GetTip(Control c) => c.GetValue(TipProperty);

    public static void SetTip(Control c, object? value) => c.SetValue(TipProperty, value);

    public static Placement? GetPlacement(Control c) => c.GetValue(PlacementProperty);

    public static void SetPlacement(Control c, Placement? value) => c.SetValue(PlacementProperty, value);

    public static int? GetShowDelay(Control c) => c.GetValue(ShowDelayProperty);

    public static void SetShowDelay(Control c, int? value) => c.SetValue(ShowDelayProperty, value);

    /// <summary>The tooltip host for the window <paramref name="c"/> is in, or null when it is not in a window yet. Exposed for hosts and tests.</summary>
    public static GkTooltipHost? HostFor(Control c) => TopLevel.GetTopLevel(c) is { } top ? GkTooltipHost.For(top) : null;

    private static void OnTipChanged(Control c, AvaloniaPropertyChangedEventArgs e)
    {
        var had = e.OldValue is not null;
        var has = e.NewValue is not null;
        if (has && !had)
        {
            c.PointerEntered += OnEntered;
            c.PointerExited += OnExited;
            c.AddHandler(InputElement.PointerPressedEvent, OnPressed, global::Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
            c.DetachedFromVisualTree += OnDetached;
        }
        else if (!has && had)
        {
            c.PointerEntered -= OnEntered;
            c.PointerExited -= OnExited;
            c.RemoveHandler(InputElement.PointerPressedEvent, OnPressed);
            c.DetachedFromVisualTree -= OnDetached;
            HostFor(c)?.Forget(c);
        }
    }

    private static void OnEntered(object? sender, PointerEventArgs e)
    {
        if (sender is not Control c || Pressed.TryGetValue(c, out _))
        {
            return;   // a press keeps the tooltip dismissed until the pointer leaves
        }
        HostFor(c)?.Show(c);
    }

    private static void OnExited(object? sender, PointerEventArgs e)
    {
        if (sender is not Control c) return;
        Pressed.Remove(c);
        HostFor(c)?.RequestHide(c);
    }

    private static void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control c) return;
        Pressed.AddOrUpdate(c, new object());
        HostFor(c)?.Dismiss();
    }

    private static void OnDetached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is not Control c) return;
        Pressed.Remove(c);
        // The visual root is not dependable at detach time, so use the host that showed this trigger.
        if (GkTooltipHost.OwnerOf(c) is { } host) host.Forget(c);
    }
}

/// <summary>The per-window tooltip surface: owns the <see cref="TooltipOverlayModel"/>, its clock, and the overlay element.</summary>
public sealed class GkTooltipHost
{
    private const int TickMs = 16;
    private const double EnterMs = 150;      // Rust ENTER_DURATION
    private const double SlideMs = 200;      // Rust SLIDE_DURATION
    private const double EnterSlidePx = 4;   // Rust slide_y(px(4.), px(0.))
    private const double SameRowPx = 10;     // Rust same_row threshold
    private const double ContentMargin = 12; // Rust `m_3`: the margin sits inside the positioned element, so it is also the gap to the trigger

    private static readonly ConditionalWeakTable<TopLevel, GkTooltipHost> Hosts = new();

    private readonly TopLevel _top;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(TickMs) };
    private readonly Stopwatch _clock = new();
    private long _lastMs;
    private Control? _requested;
    private Canvas? _canvas;
    private OverlayLayer? _layer;
    private Border? _wrap;

    private TooltipTransition? _anim;
    private double _animElapsed;
    private double _animFromX;

    private GkTooltipHost(TopLevel top)
    {
        _top = top;
        Model = new TooltipOverlayModel(enabled: !(OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()));
        Model.Changed += Rebuild;
        _timer.Tick += (_, _) =>
        {
            var now = _clock.ElapsedMilliseconds;
            var elapsed = (int)Math.Clamp(now - _lastMs, 1, 100);
            _lastMs = now;
            Step(elapsed);
        };
    }

    private static readonly ConditionalWeakTable<Control, GkTooltipHost> Owners = new();

    internal static GkTooltipHost? OwnerOf(Control trigger) => Owners.TryGetValue(trigger, out var host) ? host : null;

    internal static GkTooltipHost For(TopLevel top) => Hosts.GetValue(top, t => new GkTooltipHost(t));

    public TooltipOverlayModel Model { get; }

    /// <summary>The visible tooltip's own box (inside the 12px margin), or null.</summary>
    public Border? Surface => _wrap?.Child as Border;

    /// <summary>Final bounds of the positioned element (margin included) in overlay coordinates; null while hidden.</summary>
    public Rect? ResolvedBounds { get; private set; }

    public Placement? ResolvedPlacement { get; private set; }

    /// <summary>Whether an enter or switch animation is running.</summary>
    public bool IsTransitioning => _anim is not null;

    /// <summary>The trigger the visible (or pending) tooltip belongs to.</summary>
    public Control? Trigger => _requested;

    internal void Show(Control trigger)
    {
        var layer = GkOverlay.LayerFor(trigger);
        if (layer is null || GkOverlay.BoundsIn(trigger, layer) is not { } bounds)
        {
            return;
        }
        _requested = trigger;
        Owners.AddOrUpdate(trigger, this);
        var request = new TooltipRequest(GkOverlay.ToCore(bounds), () => GkTooltip.GetTip(trigger));
        if (GkTooltip.GetPlacement(trigger) is { } placement) request = request.WithPlacement(placement);
        if (GkTooltip.GetShowDelay(trigger) is { } delay) request = request.WithShowDelay(delay);
        Model.RequestShow(request);
        EnsureClock();
    }

    internal void RequestHide(Control trigger)
    {
        if (!ReferenceEquals(_requested, trigger)) return;
        Model.RequestHide();
        EnsureClock();
    }

    internal void Dismiss() => Model.Hide();

    /// <summary>The trigger left the tree or lost its tip: drop its tooltip, pending or visible, at once.</summary>
    internal void Forget(Control trigger)
    {
        if (!ReferenceEquals(_requested, trigger)) return;
        _requested = null;
        Model.Hide();
    }

    private void EnsureClock()
    {
        if (_timer.IsEnabled) return;
        _clock.Restart();
        _lastMs = 0;
        _timer.Start();
    }

    /// <summary>Advances the lifecycle clock and any running animation by <paramref name="ms"/>. The timer calls this; tests call it directly.</summary>
    public void Step(int ms)
    {
        Model.Advance(ms);
        if (_anim is not null)
        {
            _animElapsed += ms;
            ApplyAnimation();
        }
        if (!Model.ShowPending && !Model.HidePending && _anim is null)
        {
            _timer.Stop();
        }
    }

    private void Rebuild()
    {
        Remove();
        if (Model.Content is not { } content || _requested is null)
        {
            return;
        }
        if (GkOverlay.LayerFor(_requested) is not { } layer)
        {
            return;
        }
        _layer = layer;
        var tip = content.Build();
        Control body = tip switch
        {
            Control c => DetachFromParent(c),
            string s => new TextBlock { Text = s },
            null => new TextBlock(),
            var o => new ContentPresenter { Content = o },
        };
        var surface = new Border { Classes = { "gk-tooltip" }, Child = body, Margin = new Thickness(ContentMargin) };
        _wrap = new Border { Child = surface, IsHitTestVisible = false };
        _canvas = new Canvas { IsHitTestVisible = false };
        _canvas.Children.Add(_wrap);
        layer.Children.Add(_canvas);

        var viewport = _top.ClientSize;
        _canvas.Width = viewport.Width;
        _canvas.Height = viewport.Height;
        _wrap.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = _wrap.DesiredSize;
        var spec = PositionerSpec.Side(content.TriggerBounds).WithMargin(TooltipOverlayModel.WindowMargin);
        if (content.PreferredPlacement is { } p) spec = spec.WithPlacement(p);
        var resolved = Positioner.Resolve(spec.Strategy, new Core.Size((float)size.Width, (float)size.Height),
            new Core.Size((float)viewport.Width, (float)viewport.Height), Edges<float>.All(spec.Margin));
        Canvas.SetLeft(_wrap, resolved.Bounds.Left);
        Canvas.SetTop(_wrap, resolved.Bounds.Top);
        ResolvedPlacement = resolved.Placement;
        ResolvedBounds = new Rect(resolved.Bounds.Left, resolved.Bounds.Top, resolved.Bounds.Size.Width, resolved.Bounds.Size.Height);

        StartAnimation(Model.Transition);
    }

    private static Control DetachFromParent(Control c)
    {
        if (c.Parent is Panel panel) panel.Children.Remove(c);
        else if (c.Parent is Decorator d && ReferenceEquals(d.Child, c)) d.Child = null;
        else if (c.Parent is ContentControl cc && ReferenceEquals(cc.Content, c)) cc.Content = null;
        return c;
    }

    private void Remove()
    {
        if (_wrap?.Child is Border { Child: { } body } surface)
        {
            surface.Child = null;   // hand a Control tip back to nobody, but free it for the next show
            _ = body;
        }
        if (_canvas is not null) _layer?.Children.Remove(_canvas);
        _canvas = null;
        _wrap = null;
        _layer = null;
        ResolvedBounds = null;
        ResolvedPlacement = null;
        _anim = null;
    }

    // ---- animations (Rust: EffectTransition in component/src/tooltip.rs) ----

    private void StartAnimation(TooltipTransition? transition)
    {
        _anim = null;
        if (_wrap is null || transition is null) return;
        switch (transition)
        {
            case TooltipTransition.Switch s:
                // Only tooltips on the same row slide; anything else just appears where it belongs.
                if (Math.Abs(s.Current.Origin.Y - s.Previous.Origin.Y) >= SameRowPx) return;
                _animFromX = -(s.Current.Center.X - s.Previous.Center.X);
                break;
            default:
                _animFromX = 0;
                break;
        }
        _anim = transition;
        _animElapsed = 0;
        _wrap.RenderTransform = new TranslateTransform();
        ApplyAnimation();
    }

    private void ApplyAnimation()
    {
        if (_wrap is null || _anim is null || _wrap.RenderTransform is not TranslateTransform t)
        {
            _anim = null;
            return;
        }
        switch (_anim)
        {
            case TooltipTransition.Enter:
            {
                var p = Math.Clamp(_animElapsed / EnterMs, 0, 1);
                var e = 1 - Math.Pow(1 - p, 3);                       // ease_out_cubic
                _wrap.Opacity = e;
                t.Y = EnterSlidePx * (1 - e);
                t.X = 0;
                if (p >= 1) { _anim = null; _wrap.Opacity = 1; t.Y = 0; }
                break;
            }
            case TooltipTransition.Switch:
            {
                var p = Math.Clamp(_animElapsed / SlideMs, 0, 1);
                var e = p < 0.5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2;   // ease_in_out_cubic
                t.X = _animFromX * (1 - e);
                t.Y = 0;
                _wrap.Opacity = 1;
                if (p >= 1) { _anim = null; t.X = 0; }
                break;
            }
        }
    }
}
