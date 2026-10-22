using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// Carousel driven by the ported <see cref="CarouselModel"/>: every item fills the viewport, and the model owns selection, drag axis lock, trackpad
/// phases, wheel bursts and snap targets. This control only measures, feeds pointer/wheel input to the model and applies the resulting offset.
/// Not ported: the snap animation (the offset jumps to the target) and the looping runway rendering (<see cref="CarouselModel.IsLooping"/> is not exposed).
/// </summary>
public class GkCarousel : TemplatedControl
{
    private const int TickMs = 16;

    public static readonly StyledProperty<int> SelectedIndexProperty =
        AvaloniaProperty.Register<GkCarousel, int>(nameof(SelectedIndex), 0, defaultBindingMode: global::Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<Orientation> OrientationProperty =
        AvaloniaProperty.Register<GkCarousel, Orientation>(nameof(Orientation), Orientation.Horizontal);

    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(TickMs) };
    private Panel? _viewport;
    private StackPanel? _track;
    private Button? _previous;
    private Button? _next;
    private bool _syncing;

    public GkCarousel()
    {
        Items.CollectionChanged += (_, _) => OnItemsChanged();
        _clock.Tick += (_, _) =>
        {
            Model.Advance(TickMs);
            if (!Model.IsInteracting && !Model.WheelBurstActive && !Model.IgnoringScrollUntilQuiet)
            {
                _clock.Stop();
            }
        };
        Model.Change += OnModelChange;
    }

    public AvaloniaList<Control> Items { get; } = new();

    /// <summary>The ported state machine. Exposed so hosts and tests can drive timers and inspect gesture state.</summary>
    public CarouselModel Model { get; } = new(0);

    public int SelectedIndex { get => GetValue(SelectedIndexProperty); set => SetValue(SelectedIndexProperty, value); }

    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }

    protected override Type StyleKeyOverride => typeof(GkCarousel);

    private Axis Axis => Orientation == Orientation.Horizontal ? Axis.Horizontal : Axis.Vertical;

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (_viewport is not null)
        {
            _viewport.SizeChanged -= OnViewportSizeChanged;
        }
        if (_previous is not null) _previous.Click -= OnPrevious;
        if (_next is not null) _next.Click -= OnNext;

        _viewport = e.NameScope.Find<Panel>("PART_Viewport");
        _track = e.NameScope.Find<StackPanel>("PART_Track");
        _previous = e.NameScope.Find<Button>("PART_Previous");
        _next = e.NameScope.Find<Button>("PART_Next");
        if (_viewport is not null) _viewport.SizeChanged += OnViewportSizeChanged;
        if (_previous is not null) _previous.Click += OnPrevious;
        if (_next is not null) _next.Click += OnNext;
        if (_track is not null)
        {
            _track.RenderTransform = new TranslateTransform();
            _track.Children.Clear();
            _track.Children.AddRange(Items);
        }
        Rebuild();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SelectedIndexProperty && !_syncing)
        {
            if (SelectedIndex >= 0 && SelectedIndex < Model.ItemCount)
            {
                Model.SelectIndex(SelectedIndex);
                ApplySnap();
            }
        }
        else if (change.Property == OrientationProperty)
        {
            Model.SetAxis(Axis);
            if (_track is not null) _track.Orientation = Orientation;
            Rebuild();
        }
    }

    private void OnItemsChanged()
    {
        if (_track is not null)
        {
            _track.Children.Clear();
            _track.Children.AddRange(Items);
        }
        Rebuild();
    }

    private void OnPrevious(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        Model.SelectPrevious();
        ApplySnap();
    }

    private void OnNext(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        Model.SelectNext();
        ApplySnap();
    }

    private void OnViewportSizeChanged(object? sender, SizeChangedEventArgs e) => Rebuild();

    private void OnModelChange(int index)
    {
        _syncing = true;
        SetCurrentValue(SelectedIndexProperty, index);
        _syncing = false;
        UpdateButtons();
    }

    /// <summary>Re-sizes the items to the viewport and re-feeds the model its geometry.</summary>
    private void Rebuild()
    {
        if (_viewport is null || _track is null)
        {
            return;
        }
        var w = (float)_viewport.Bounds.Width;
        var h = (float)_viewport.Bounds.Height;
        _track.Orientation = Orientation;
        foreach (var item in Items)
        {
            item.Width = w;
            item.Height = h;
        }

        if (Model.ItemCount != Items.Count)
        {
            Model.SetItemCount(Items.Count);
        }
        Model.SetAxis(Axis);
        var along = Orientation == Orientation.Horizontal ? w : h;
        var rects = Enumerable.Range(0, Items.Count).Select(i => Orientation == Orientation.Horizontal
            ? new GpuiKit.Core.Rect(i * w, 0, w, h)
            : new GpuiKit.Core.Rect(0, i * h, w, h)).ToList();
        Model.SetGeometry(new GpuiKit.Core.Rect(0, 0, w, h), rects);
        var extra = Math.Max(0f, (Items.Count - 1) * along);
        Model.MaxScrollOffset = Orientation == Orientation.Horizontal ? new GpuiKit.Core.Point(extra, 0) : new GpuiKit.Core.Point(0, extra);

        if (Model.SelectedIndex is null && Items.Count > 0)
        {
            Model.SetSelectedIndex(Math.Clamp(SelectedIndex, 0, Items.Count - 1));
        }
        ApplySnap();
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        if (_previous is not null) _previous.IsEnabled = Model.HasPrevious;
        if (_next is not null) _next.IsEnabled = Model.HasNext;
    }

    /// <summary>Moves the track to the selected item's snap offset.</summary>
    private void ApplySnap()
    {
        if (Model.SelectedIndex is { } index && Model.SnapTargetFor(index) is { } target)
        {
            Model.ScrollOffset = target;
        }
        ApplyOffset();
    }

    private void ApplyOffset()
    {
        if (_track?.RenderTransform is TranslateTransform t)
        {
            t.X = Model.ScrollOffset.X;
            t.Y = Model.ScrollOffset.Y;
        }
    }

    private GpuiKit.Core.Point ViewportPoint(PointerEventArgs e)
    {
        var p = e.GetPosition((global::Avalonia.Visual?)_viewport ?? this);
        return new GpuiKit.Core.Point((float)p.X, (float)p.Y);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_viewport is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (Model.BeginDrag(ViewportPoint(e)))
        {
            e.Pointer.Capture(this);
            _clock.Start();
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Model.UpdateDrag(ViewportPoint(e)))
        {
            ApplyOffset();
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Pointer.Captured == this) e.Pointer.Capture(null);
        if (Model.FinishDrag())
        {
            ApplySnap();
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (Model.FinishDrag()) ApplySnap();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var delta = Orientation == Orientation.Horizontal && e.Delta.X != 0 ? e.Delta.X : e.Delta.Y;
        if (Model.HandleWheelStep(Axis, (float)delta))
        {
            ApplySnap();
            e.Handled = true;
        }
        _clock.Start();
    }

    /// <summary>Finishes any pending gesture (host/test hook equivalent to the settle timer firing).</summary>
    public void SettleGestures()
    {
        Model.Advance(CarouselModel.ScrollEventSeparationMs);
        if (!Model.IsInteracting)
        {
            ApplySnap();
        }
    }
}
