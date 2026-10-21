using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// Collapsible navigation sidebar. Widths and offcanvas hide/restore follow the ported <see cref="SidebarLayout"/> and
/// <see cref="SidebarAnimationState"/> (Icon: shrink to 48px; Offcanvas: slide to 0 and release layout width; None: never collapses).
/// Width changes use a CSS-eased animation. Header, footer and the scrollable body are content slots.
/// </summary>
public class GkSidebar : TemplatedControl
{
    public static readonly StyledProperty<bool> IsCollapsedProperty =
        AvaloniaProperty.Register<GkSidebar, bool>(nameof(IsCollapsed), defaultBindingMode: global::Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<SidebarCollapsible> CollapseModeProperty =
        AvaloniaProperty.Register<GkSidebar, SidebarCollapsible>(nameof(CollapseMode), SidebarCollapsible.Icon);

    public static readonly StyledProperty<Side> SideProperty =
        AvaloniaProperty.Register<GkSidebar, Side>(nameof(Side), Core.Side.Left);

    public static readonly StyledProperty<double> ExpandedWidthProperty =
        AvaloniaProperty.Register<GkSidebar, double>(nameof(ExpandedWidth), SidebarLayout.DefaultWidth);

    public static readonly StyledProperty<object?> HeaderProperty = AvaloniaProperty.Register<GkSidebar, object?>(nameof(Header));

    public static readonly StyledProperty<object?> FooterProperty = AvaloniaProperty.Register<GkSidebar, object?>(nameof(Footer));

    public static readonly StyledProperty<object?> BodyProperty = AvaloniaProperty.Register<GkSidebar, object?>(nameof(Body));

    private Border? _frame;
    private SidebarAnimationState? _animation;
    private DispatcherTimerLike? _timer;

    public bool IsCollapsed { get => GetValue(IsCollapsedProperty); set => SetValue(IsCollapsedProperty, value); }

    public SidebarCollapsible CollapseMode { get => GetValue(CollapseModeProperty); set => SetValue(CollapseModeProperty, value); }

    public Side Side { get => GetValue(SideProperty); set => SetValue(SideProperty, value); }

    public double ExpandedWidth { get => GetValue(ExpandedWidthProperty); set => SetValue(ExpandedWidthProperty, value); }

    public object? Header { get => GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }

    public object? Footer { get => GetValue(FooterProperty); set => SetValue(FooterProperty, value); }

    public object? Body { get => GetValue(BodyProperty); set => SetValue(BodyProperty, value); }

    /// <summary>The resolved layout for the current settings.</summary>
    public SidebarLayout Layout => SidebarLayout.Create(CollapseMode, IsCollapsed, ExpandedWidth, Side);

    /// <summary>The width the sidebar is animating toward (or sits at). Unlike <c>Bounds.Width</c> this does not depend on animation progress.</summary>
    public double TargetWidth { get; private set; } = SidebarLayout.DefaultWidth;

    /// <summary>True while the child is rendered (false only after an offcanvas collapse has finished).</summary>
    public bool ChildRendered => _animation?.RenderChild ?? true;

    protected override Type StyleKeyOverride => typeof(GkSidebar);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _frame = e.NameScope.Find<Border>("PART_Frame");
        _animation = null;
        Apply(animate: false);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsCollapsedProperty || change.Property == CollapseModeProperty
            || change.Property == SideProperty || change.Property == ExpandedWidthProperty)
        {
            Apply(animate: true);
        }
    }

    /// <summary>Toggles collapsed state (no effect in <see cref="SidebarCollapsible.None"/> mode).</summary>
    public void Toggle()
    {
        if (CollapseMode != SidebarCollapsible.None)
        {
            IsCollapsed = !IsCollapsed;
        }
    }

    /// <summary>Called by a test or the host to complete a pending offcanvas hide without waiting for the timer.</summary>
    public void CompletePendingHide()
    {
        if (_animation is { HideScheduled: true } a && a.FinishHide(a.HideRequest))
        {
            ApplyChildVisibility();
        }
    }

    private void Apply(bool animate)
    {
        if (_frame is null) return;
        var layout = Layout;
        _frame.HorizontalAlignment = Side == Core.Side.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        ((IPseudoClasses)Classes).Set(":icon-collapsed", layout.IconCollapsed);
        ((IPseudoClasses)Classes).Set(":offcanvas-collapsed", layout.OffcanvasCollapsed);

        switch (layout.Wrapper)
        {
            case SidebarWrapperLayout.Animated a:
                _animation ??= new SidebarAnimationState(a.TargetWidth, renderChild: !layout.OffcanvasCollapsed);
                if (_animation.NeedsUpdate(a.TargetWidth, layout.OffcanvasCollapsed))
                {
                    var hide = _animation.UpdateTarget(a.TargetWidth, layout.OffcanvasCollapsed);
                    if (hide is { } token) ScheduleHide(token);
                }
                SetWidth(a.TargetWidth, animate);
                break;
            case SidebarWrapperLayout.Static s:
                _animation = null;
                SetWidth(s.Width, animate: false);
                break;
            default:
                _animation = null;
                TargetWidth = ExpandedWidth;
                _frame.ClearValue(Layoutable.WidthProperty);
                break;
        }
        ApplyChildVisibility();
    }

    private void SetWidth(double width, bool animate)
    {
        if (_frame is null) return;
        TargetWidth = width;
        // Animation: a Width transition on the frame (see the ControlTheme). Setting Width triggers it; the first layout sets it directly.
        _frame.Width = width;
        _frame.Transitions ??= new Transitions();
        var has = _frame.Transitions.OfType<DoubleTransition>().Any(t => t.Property == Layoutable.WidthProperty);
        if (animate && !has)
        {
            _frame.Transitions.Add(new DoubleTransition { Property = Layoutable.WidthProperty, Duration = TimeSpan.FromMilliseconds(200), Easing = new global::Avalonia.Animation.Easings.CubicEaseInOut() });
        }
        else if (!animate && has)
        {
            _frame.Transitions.Clear();
        }
    }

    private void ScheduleHide(ulong token)
    {
        _timer?.Stop();
        _timer = new DispatcherTimerLike(TimeSpan.FromMilliseconds(220), () =>
        {
            if (_animation?.FinishHide(token) == true) ApplyChildVisibility();
        });
        _timer.Start();
    }

    private void ApplyChildVisibility()
    {
        if (_frame?.Child is { } child) child.IsVisible = _animation?.RenderChild ?? true;
    }

    /// <summary>One-shot UI-thread timer (kept tiny so the logic above stays testable).</summary>
    private sealed class DispatcherTimerLike(TimeSpan interval, Action action)
    {
        private global::Avalonia.Threading.DispatcherTimer? _timer;

        public void Start()
        {
            _timer = new global::Avalonia.Threading.DispatcherTimer { Interval = interval };
            _timer.Tick += (_, _) => { _timer.Stop(); action(); };
            _timer.Start();
        }

        public void Stop() => _timer?.Stop();
    }
}
