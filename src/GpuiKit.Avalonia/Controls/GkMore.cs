using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace GpuiKit.Avalonia.Controls;

/// <summary>Star rating (gpui <c>rating</c>). Value is clamped to 0..Max; clicking the current value clears to 0 only if <see cref="AllowClear"/>.</summary>
public class GkRating : TemplatedControl
{
    public static readonly StyledProperty<int> ValueProperty =
        AvaloniaProperty.Register<GkRating, int>(nameof(Value), defaultBindingMode: global::Avalonia.Data.BindingMode.TwoWay,
            coerce: (o, v) => Math.Clamp(v, 0, ((GkRating)o).Max));

    public static readonly StyledProperty<int> MaxProperty =
        AvaloniaProperty.Register<GkRating, int>(nameof(Max), 5, coerce: (_, v) => Math.Max(1, v));

    public static readonly StyledProperty<bool> AllowClearProperty =
        AvaloniaProperty.Register<GkRating, bool>(nameof(AllowClear));

    private StackPanel? _host;

    public int Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public int Max { get => GetValue(MaxProperty); set => SetValue(MaxProperty, value); }

    public bool AllowClear { get => GetValue(AllowClearProperty); set => SetValue(AllowClearProperty, value); }

    protected override Type StyleKeyOverride => typeof(GkRating);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _host = e.NameScope.Find<StackPanel>("PART_Stars");
        Rebuild();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == MaxProperty) CoerceValue(ValueProperty);
        if (change.Property == ValueProperty || change.Property == MaxProperty || change.Property == IsEnabledProperty) Rebuild();
    }

    private void Rebuild()
    {
        if (_host is null) return;
        _host.Children.Clear();
        for (var i = 1; i <= Max; i++)
        {
            var star = i;
            var b = new Button { Content = star <= Value ? "★" : "☆", IsEnabled = IsEnabled };
            b.Classes.Add("gk-star");
            b.Classes.Set("on", star <= Value);
            global::Avalonia.Automation.AutomationProperties.SetName(b, $"{star} star{(star == 1 ? "" : "s")}");
            b.Click += (_, _) => SetCurrentValue(ValueProperty, star == Value && AllowClear ? 0 : star);
            _host.Children.Add(b);
        }
    }
}

/// <summary>One crumb of a <see cref="GkBreadcrumb"/>.</summary>
public sealed record GkCrumb(string Label, Action? OnClick = null, bool Disabled = false);

/// <summary>Navigation trail; the last crumb is the current page (not clickable).</summary>
public class GkBreadcrumb : TemplatedControl
{
    public static readonly StyledProperty<IReadOnlyList<GkCrumb>?> ItemsProperty =
        AvaloniaProperty.Register<GkBreadcrumb, IReadOnlyList<GkCrumb>?>(nameof(Items));

    private StackPanel? _host;

    public IReadOnlyList<GkCrumb>? Items { get => GetValue(ItemsProperty); set => SetValue(ItemsProperty, value); }

    protected override Type StyleKeyOverride => typeof(GkBreadcrumb);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _host = e.NameScope.Find<StackPanel>("PART_Crumbs");
        Rebuild();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ItemsProperty) Rebuild();
    }

    private void Rebuild()
    {
        if (_host is null) return;
        _host.Children.Clear();
        var items = Items ?? Array.Empty<GkCrumb>();
        for (var i = 0; i < items.Count; i++)
        {
            var crumb = items[i];
            var last = i == items.Count - 1;
            if (i > 0) _host.Children.Add(new TextBlock { Text = "/", Classes = { "gk-crumb-sep" } });
            if (last)
            {
                _host.Children.Add(new TextBlock { Text = crumb.Label, Classes = { "gk-crumb-current" } });
                continue;
            }
            var b = new Button { Content = crumb.Label, IsEnabled = !crumb.Disabled };
            b.Classes.Add("gk-crumb");
            b.Click += (_, _) => crumb.OnClick?.Invoke();
            _host.Children.Add(b);
        }
    }
}

/// <summary>Keyboard-key cap label (gpui <c>kbd</c>).</summary>
public class GkKbd : ContentControl
{
    protected override Type StyleKeyOverride => typeof(GkKbd);
}

/// <summary>Removable label (gpui <c>tag</c>). Raises <see cref="Removed"/> when the close button is pressed.</summary>
public class GkTag : ContentControl
{
    public static readonly StyledProperty<bool> IsRemovableProperty =
        AvaloniaProperty.Register<GkTag, bool>(nameof(IsRemovable));

    public static readonly RoutedEvent<RoutedEventArgs> RemovedEvent =
        RoutedEvent.Register<GkTag, RoutedEventArgs>(nameof(Removed), RoutingStrategies.Bubble);

    public bool IsRemovable { get => GetValue(IsRemovableProperty); set => SetValue(IsRemovableProperty, value); }

    public event EventHandler<RoutedEventArgs>? Removed
    {
        add => AddHandler(RemovedEvent, value);
        remove => RemoveHandler(RemovedEvent, value);
    }

    protected override Type StyleKeyOverride => typeof(GkTag);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (e.NameScope.Find<Button>("PART_Remove") is { } b)
        {
            b.Click += (_, _) => RaiseEvent(new RoutedEventArgs(RemovedEvent));
        }
    }
}

/// <summary>Placeholder for an empty collection: title, description and an optional action in the content.</summary>
public class GkEmpty : ContentControl
{
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<GkEmpty, string?>(nameof(Title));

    public static readonly StyledProperty<string?> DescriptionProperty = AvaloniaProperty.Register<GkEmpty, string?>(nameof(Description));

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    public string? Description { get => GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    protected override Type StyleKeyOverride => typeof(GkEmpty);
}

/// <summary>One step of a <see cref="GkStepper"/>.</summary>
public sealed record GkStep(string Title, string? Description = null);

/// <summary>Multi-step progress indicator: completed steps show a check, the current step is highlighted.</summary>
public class GkStepper : TemplatedControl
{
    public static readonly StyledProperty<IReadOnlyList<GkStep>?> StepsProperty =
        AvaloniaProperty.Register<GkStepper, IReadOnlyList<GkStep>?>(nameof(Steps));

    public static readonly StyledProperty<int> CurrentProperty =
        AvaloniaProperty.Register<GkStepper, int>(nameof(Current), defaultBindingMode: global::Avalonia.Data.BindingMode.TwoWay);

    private StackPanel? _host;

    public IReadOnlyList<GkStep>? Steps { get => GetValue(StepsProperty); set => SetValue(StepsProperty, value); }

    /// <summary>Zero-based current step; values past the end mean all steps are complete.</summary>
    public int Current { get => GetValue(CurrentProperty); set => SetValue(CurrentProperty, value); }

    protected override Type StyleKeyOverride => typeof(GkStepper);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _host = e.NameScope.Find<StackPanel>("PART_Steps");
        Rebuild();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StepsProperty || change.Property == CurrentProperty) Rebuild();
    }

    private void Rebuild()
    {
        if (_host is null) return;
        _host.Children.Clear();
        var steps = Steps ?? Array.Empty<GkStep>();
        for (var i = 0; i < steps.Count; i++)
        {
            var done = i < Current;
            var active = i == Current;
            var dot = new Border
            {
                Child = new TextBlock { Text = done ? "✓" : (i + 1).ToString(), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                Classes = { "gk-step-dot" },
            };
            dot.Classes.Set("done", done);
            dot.Classes.Set("active", active);

            var text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = steps[i].Title, Classes = { "gk-step-title" } });
            if (steps[i].Description is { Length: > 0 } d) text.Children.Add(new TextBlock { Text = d, Classes = { "gk-step-desc" } });

            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { dot, text } };
            global::Avalonia.Automation.AutomationProperties.SetName(item, $"Step {i + 1}: {steps[i].Title}" + (done ? " (completed)" : active ? " (current)" : ""));
            _host.Children.Add(item);
            if (i < steps.Count - 1)
            {
                var bar = new Border { Height = 1, Width = 32, VerticalAlignment = VerticalAlignment.Center, Classes = { "gk-step-bar" } };
                bar.Classes.Set("done", done);
                _host.Children.Add(bar);
            }
        }
    }
}

/// <summary>Which edge a <see cref="GkSheet"/> slides from.</summary>
public enum GkSheetSide
{
    Left,
    Right,
    Top,
    Bottom,
}

/// <summary>Edge-anchored modal panel (gpui <c>sheet</c> / ReaLTaiizor Drawer). Hosted in the overlay; Escape or scrim click closes.</summary>
public class GkSheet : ContentControl
{
    public static readonly StyledProperty<bool> IsOpenProperty = AvaloniaProperty.Register<GkSheet, bool>(nameof(IsOpen));

    public static readonly StyledProperty<GkSheetSide> SideProperty = AvaloniaProperty.Register<GkSheet, GkSheetSide>(nameof(Side), GkSheetSide.Right);

    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<GkSheet, string?>(nameof(Title));

    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<GkSheet, double>(nameof(Size), 360);

    private Grid? _host;
    private Border? _panel;
    private OverlayLayer? _layer;
    private Control? _content;
    private IInputElement? _previousFocus;
    private IDisposable? _fill;

    public bool IsOpen { get => GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }

    public GkSheetSide Side { get => GetValue(SideProperty); set => SetValue(SideProperty, value); }

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <summary>Width (left/right) or height (top/bottom) of the panel.</summary>
    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    protected override Type StyleKeyOverride => typeof(GkSheet);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsOpenProperty)
        {
            if (change.GetNewValue<bool>()) Open(); else Close();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Close();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IsOpen) Open();
    }

    private void Open()
    {
        if (_host is not null) return;
        _layer = GkOverlay.LayerFor(this);
        if (_layer is null) return;
        _previousFocus = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();

        _content = Content as Control;
        Content = null;
        var stack = new StackPanel { Spacing = 12 };
        if (!string.IsNullOrEmpty(Title))
        {
            stack.Children.Add(new TextBlock { Text = Title, Classes = { "gk-dialog-title" }, FontWeight = FontWeight.SemiBold });
        }
        if (_content is not null) stack.Children.Add(_content);

        var vertical = Side is GkSheetSide.Top or GkSheetSide.Bottom;
        _panel = new Border
        {
            Child = stack,
            Focusable = true,
            Width = vertical ? double.NaN : Size,
            Height = vertical ? Size : double.NaN,
            HorizontalAlignment = Side switch { GkSheetSide.Left => HorizontalAlignment.Left, GkSheetSide.Right => HorizontalAlignment.Right, _ => HorizontalAlignment.Stretch },
            VerticalAlignment = Side switch { GkSheetSide.Top => VerticalAlignment.Top, GkSheetSide.Bottom => VerticalAlignment.Bottom, _ => VerticalAlignment.Stretch },
        };
        _panel.Classes.Add("gk-sheet");
        ((IPseudoClasses)_panel.Classes).Set(":" + Side.ToString().ToLowerInvariant(), true);

        var scrim = new Border { Classes = { "gk-scrim" } };
        scrim.PointerPressed += (_, e) => { SetCurrentValue(IsOpenProperty, false); e.Handled = true; };

        _host = new Grid();
        _host.Children.Add(scrim);
        _host.Children.Add(_panel);
        _host.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape) { SetCurrentValue(IsOpenProperty, false); e.Handled = true; }
        }, RoutingStrategies.Tunnel);
        _layer.Children.Add(_host);
        if (TopLevel.GetTopLevel(this) is { } top) _fill = GkOverlay.FillTopLevel(_host, top);
        Dispatcher.UIThread.Post(() => _panel?.Focus(), DispatcherPriority.Loaded);
    }

    private void Close()
    {
        if (_host is null) return;
        if (_content is not null)
        {
            (_content.Parent as Panel)?.Children.Remove(_content);
            Content = _content;
            _content = null;
        }
        _fill?.Dispose();
        _fill = null;
        _layer?.Children.Remove(_host);
        (_previousFocus as InputElement)?.Focus();
        _host = null;
        _panel = null;
        _layer = null;
        _previousFocus = null;
    }
}
