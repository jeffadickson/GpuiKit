using Rect = Avalonia.Rect;
using Size = Avalonia.Size;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// Popover anchored to a trigger. Positioning is the ported Core <see cref="Positioner"/> (side preference,
/// flip, align, viewport clamp), so behaviour matches the Rust tests; Avalonia only supplies measurement and an
/// overlay host. Light-dismiss: Escape, or a pointer press outside the popover.
/// </summary>
public class GkPopover : ContentControl
{
    public static readonly StyledProperty<Control?> TriggerProperty =
        AvaloniaProperty.Register<GkPopover, Control?>(nameof(Trigger));

    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<GkPopover, bool>(nameof(IsOpen));

    public static readonly StyledProperty<Placement?> PlacementProperty =
        AvaloniaProperty.Register<GkPopover, Placement?>(nameof(Placement), Core.Placement.Bottom);

    public static readonly StyledProperty<Align> AlignProperty =
        AvaloniaProperty.Register<GkPopover, Align>(nameof(Align), Align.Center);

    public static readonly StyledProperty<double> OffsetProperty =
        AvaloniaProperty.Register<GkPopover, double>(nameof(Offset), 4);

    public static readonly StyledProperty<double> ViewportMarginProperty =
        AvaloniaProperty.Register<GkPopover, double>(nameof(ViewportMargin), 4);

    private Canvas? _host;
    private Border? _popup;
    private OverlayLayer? _layer;
    private TopLevel? _topLevel;

    public Control? Trigger { get => GetValue(TriggerProperty); set => SetValue(TriggerProperty, value); }

    public bool IsOpen { get => GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }

    public Placement? Placement { get => GetValue(PlacementProperty); set => SetValue(PlacementProperty, value); }

    public Align Align { get => GetValue(AlignProperty); set => SetValue(AlignProperty, value); }

    public double Offset { get => GetValue(OffsetProperty); set => SetValue(OffsetProperty, value); }

    public double ViewportMargin { get => GetValue(ViewportMarginProperty); set => SetValue(ViewportMarginProperty, value); }

    /// <summary>Raised with the popup's surface when it opens and with null when it closes (hover tracking and tests hook the surface).</summary>
    internal event Action<Border?>? SurfaceChanged;

    /// <summary>The placement actually used after flipping; null while closed.</summary>
    public Placement? ResolvedPlacement { get; private set; }

    /// <summary>Final popup bounds in overlay coordinates; null while closed.</summary>
    public Rect? ResolvedBounds { get; private set; }

    protected override Type StyleKeyOverride => typeof(GkPopover);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsOpenProperty)
        {
            if (change.GetNewValue<bool>()) Open(); else Close();
        }
        else if (IsOpen && (change.Property == PlacementProperty || change.Property == AlignProperty
                            || change.Property == OffsetProperty || change.Property == ViewportMarginProperty))
        {
            Reposition();
        }
    }

    private void Open()
    {
        if (_host is not null || Trigger is null) return;
        _layer = GkOverlay.LayerFor(Trigger);
        if (_layer is null)
        {
            // Trigger not in a visual tree yet: retry once it is.
            Dispatcher.UIThread.Post(() => { if (IsOpen && _host is null) Open(); }, DispatcherPriority.Loaded);
            return;
        }

        _topLevel = TopLevel.GetTopLevel(Trigger);
        _popup = new Border { Classes = { "gk-popover" } };
        // Move the content out of this control's own logical tree and into the popup.
        var content = Content as Control;
        Content = null;
        _popup.Child = content;
        _host = new Canvas();
        _host.Children.Add(_popup);
        _layer.Children.Add(_host);
        _popup.SizeChanged += (_, _) => Reposition();
        _topLevel!.AddHandler(InputElement.PointerPressedEvent, OnOutsidePress, RoutingStrategies.Tunnel, handledEventsToo: true);
        _topLevel.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        Reposition();
        SurfaceChanged?.Invoke(_popup);
    }

    private void Close()
    {
        if (_host is null) return;
        _topLevel?.RemoveHandler(InputElement.PointerPressedEvent, OnOutsidePress);
        _topLevel?.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
        var content = _popup?.Child;
        if (_popup is not null) _popup.Child = null;
        Content = content; // hand the content back so the popover can reopen
        _layer?.Children.Remove(_host);
        _host = null;
        _popup = null;
        _layer = null;
        _topLevel = null;
        ResolvedPlacement = null;
        ResolvedBounds = null;
        SurfaceChanged?.Invoke(null);
    }

    /// <summary>Recomputes the position from current trigger and popup geometry.</summary>
    public void Reposition()
    {
        if (_host is null || _layer is null || Trigger is null || _popup is null) return;
        if (GkOverlay.BoundsIn(Trigger, _layer) is not { } trigger) return;

        _popup.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = _popup.DesiredSize;
        // The overlay layer reports 0x0 until its first layout pass; the TopLevel's client size is valid at once.
        var viewport = _topLevel?.ClientSize ?? _layer.Bounds.Size;
        _host.Width = viewport.Width;
        _host.Height = viewport.Height;

        var strategy = new PositionStrategy.Side(GkOverlay.ToCore(trigger), Placement, Align, (float)Offset);
        var resolved = Positioner.Resolve(
            strategy,
            new Core.Size((float)size.Width, (float)size.Height),
            new Core.Size((float)viewport.Width, (float)viewport.Height),
            Edges<float>.All((float)ViewportMargin));

        Canvas.SetLeft(_popup, resolved.Bounds.Left);
        Canvas.SetTop(_popup, resolved.Bounds.Top);
        ResolvedPlacement = resolved.Placement;
        ResolvedBounds = new Rect(resolved.Bounds.Left, resolved.Bounds.Top, resolved.Bounds.Size.Width, resolved.Bounds.Size.Height);
    }

    private void OnOutsidePress(object? sender, PointerPressedEventArgs e)
    {
        if (_popup is null || e.Source is not Visual src) return;
        if (src == _popup || _popup.IsVisualAncestorOf(src)) return;
        if (Trigger is not null && (src == Trigger || Trigger.IsVisualAncestorOf(src))) return; // trigger toggles itself
        SetCurrentValue(IsOpenProperty, false);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            SetCurrentValue(IsOpenProperty, false);
            e.Handled = true;
        }
    }
}
