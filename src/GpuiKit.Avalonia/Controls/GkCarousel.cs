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
/// phases, wheel bursts, snap targets and the loop runway. This control measures, feeds pointer/wheel input to the model and renders its offset.
/// <para>
/// Snapping eases (ease-out-cubic over <see cref="SnapDuration"/>); <see cref="CarouselModel.ScrollOffset"/> is the rendered offset while it runs.
/// A looping wrap animates to the model's virtual target in the adjacent cycle (one item of travel, not the whole track) and then settles silently
/// back to the real snap offset. Looping renders three cycles' worth of positions by shifting each item into the cycle nearest the viewport; it assumes
/// no gap between items, as the control sizes items to the viewport itself.
/// </para>
/// </summary>
public class GkCarousel : TemplatedControl
{
    private const int TickMs = 16;

    public static readonly StyledProperty<int> SelectedIndexProperty =
        AvaloniaProperty.Register<GkCarousel, int>(nameof(SelectedIndex), 0, defaultBindingMode: global::Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<Orientation> OrientationProperty =
        AvaloniaProperty.Register<GkCarousel, Orientation>(nameof(Orientation), Orientation.Horizontal);

    public static readonly StyledProperty<bool> IsLoopingProperty =
        AvaloniaProperty.Register<GkCarousel, bool>(nameof(IsLooping));

    public static readonly StyledProperty<TimeSpan> SnapDurationProperty =
        AvaloniaProperty.Register<GkCarousel, TimeSpan>(nameof(SnapDuration), TimeSpan.FromMilliseconds(250));

    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(TickMs) };
    private Panel? _viewport;
    private StackPanel? _track;
    private Button? _previous;
    private Button? _next;
    private bool _syncing;
    private long _lastTickMs;

    private bool _animating;
    private GpuiKit.Core.Point _animFrom;
    private GpuiKit.Core.Point _animTo;
    private long _animElapsedMs;
    private long _animDurationMs;

    public GkCarousel()
    {
        Items.CollectionChanged += (_, _) => OnItemsChanged();
        _clock.Tick += (_, _) =>
        {
            var now = Environment.TickCount64;
            var elapsed = (int)Math.Clamp(now - _lastTickMs, 1, 100);
            _lastTickMs = now;
            Step(elapsed);
        };
        Model.Change += OnModelChange;
    }

    public AvaloniaList<Control> Items { get; } = new();

    /// <summary>The ported state machine. Exposed so hosts and tests can drive timers and inspect gesture state.</summary>
    public CarouselModel Model { get; } = new(0);

    public int SelectedIndex { get => GetValue(SelectedIndexProperty); set => SetValue(SelectedIndexProperty, value); }

    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }

    /// <summary>Wraps past either end. Falls back to non-looping when one cycle of items cannot cover the viewport (the model decides).</summary>
    public bool IsLooping { get => GetValue(IsLoopingProperty); set => SetValue(IsLoopingProperty, value); }

    /// <summary>Length of the snap animation; <see cref="TimeSpan.Zero"/> jumps.</summary>
    public TimeSpan SnapDuration { get => GetValue(SnapDurationProperty); set => SetValue(SnapDurationProperty, value); }

    /// <summary>Whether a snap animation is currently running.</summary>
    public bool IsSnapping => _animating;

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
                ApplySnap(animate: true);
            }
        }
        else if (change.Property == OrientationProperty)
        {
            Model.SetAxis(Axis);
            if (_track is not null) _track.Orientation = Orientation;
            Rebuild();
        }
        else if (change.Property == IsLoopingProperty)
        {
            Model.SetLooping(IsLooping);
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
        ApplySnap(animate: true);
    }

    private void OnNext(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        Model.SelectNext();
        ApplySnap(animate: true);
    }

    private void OnViewportSizeChanged(object? sender, SizeChangedEventArgs e) => Rebuild();

    private void OnModelChange(int index)
    {
        _syncing = true;
        SetCurrentValue(SelectedIndexProperty, index);
        _syncing = false;
        UpdateButtons();
    }

    /// <summary>Re-sizes the items to the viewport and re-feeds the model its geometry (with the loop runway once the model asks for it).</summary>
    private void Rebuild()
    {
        if (_viewport is null || _track is null)
        {
            return;
        }
        StopAnimation();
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
        Model.SetLooping(IsLooping);
        var along = Orientation == Orientation.Horizontal ? w : h;
        var viewport = new GpuiKit.Core.Rect(0, 0, w, h);

        List<GpuiKit.Core.Rect> Rects(float shift) => Enumerable.Range(0, Items.Count).Select(i => Orientation == Orientation.Horizontal
            ? new GpuiKit.Core.Rect(shift + i * w, 0, w, h)
            : new GpuiKit.Core.Rect(0, shift + i * h, w, h)).ToList();

        // The model reserves a runway before the first item once a loop layout exists: lay out plainly first, then again with the runway in place.
        if (Model.LoopRunway is { } ready && !Model.IsLoopLayoutTransitioning)
        {
            Model.SetGeometryWithRunway(viewport, Rects(ready), hasRunway: true);
        }
        else
        {
            Model.SetGeometryWithRunway(viewport, Rects(0), hasRunway: false);
            if (Model.LoopRunway is { } runway)
            {
                Model.SetGeometryWithRunway(viewport, Rects(runway), hasRunway: true);
            }
        }

        var extra = Math.Max(0f, (Items.Count - 1) * along);
        var bound = Model.LoopRunway is { } r && !Model.IsLoopLayoutTransitioning ? extra + 2 * r : extra;
        Model.MaxScrollOffset = Orientation == Orientation.Horizontal ? new GpuiKit.Core.Point(bound, 0) : new GpuiKit.Core.Point(0, bound);

        if (Model.SelectedIndex is null && Items.Count > 0)
        {
            Model.SetSelectedIndex(Math.Clamp(SelectedIndex, 0, Items.Count - 1));
        }
        ApplySnap(animate: false);
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        if (_previous is not null) _previous.IsEnabled = Model.HasPrevious;
        if (_next is not null) _next.IsEnabled = Model.HasNext;
    }

    private bool LoopReady => Model.LoopRunway is not null && !Model.IsLoopLayoutTransitioning;

    /// <summary>Moves (or eases) the track to the selected item. A looping wrap targets the virtual position in the adjacent cycle.</summary>
    private void ApplySnap(bool animate)
    {
        StopAnimation();
        if (Model.SelectedIndex is not { } index || Model.MotionTargetFor(index) is not { } target)
        {
            ApplyOffset();
            return;
        }
        var from = Model.ScrollOffset;
        var duration = (long)SnapDuration.TotalMilliseconds;
        if (!animate || duration <= 0 || from == target)
        {
            Model.ScrollOffset = target;
            Model.SettleLoopMotion(target);
            ApplyOffset();
            return;
        }
        _animFrom = from;
        _animTo = target;
        _animElapsedMs = 0;
        _animDurationMs = duration;
        _animating = true;
        ApplyOffset();
        StartClock();
    }

    private void StopAnimation() => _animating = false;

    private void StartClock()
    {
        _lastTickMs = Environment.TickCount64;
        _clock.Start();
    }

    /// <summary>Advances the model's timers and the snap animation by <paramref name="ms"/>. The clock calls this; tests call it directly.</summary>
    internal void Step(int ms)
    {
        Model.Advance(ms);
        if (_animating)
        {
            _animElapsedMs += ms;
            if (_animElapsedMs >= _animDurationMs)
            {
                _animating = false;
                Model.ScrollOffset = _animTo;
                Model.SettleLoopMotion(_animTo);
            }
            else
            {
                var t = _animElapsedMs / (float)_animDurationMs;
                var eased = 1f - MathF.Pow(1f - t, 3f);
                Model.ScrollOffset = new GpuiKit.Core.Point(
                    _animFrom.X + (_animTo.X - _animFrom.X) * eased,
                    _animFrom.Y + (_animTo.Y - _animFrom.Y) * eased);
            }
            ApplyOffset();
        }
        if (!_animating && !Model.IsInteracting && !Model.WheelBurstActive && !Model.IgnoringScrollUntilQuiet)
        {
            _clock.Stop();
        }
    }

    private void ApplyOffset()
    {
        if (_track?.RenderTransform is not TranslateTransform t)
        {
            return;
        }
        // With a loop runway the model's coordinates include it; items are laid out without it, so add it back.
        var shift = LoopReady ? Model.LoopRunway!.Value : 0f;
        t.X = Model.ScrollOffset.X + (Orientation == Orientation.Horizontal ? shift : 0);
        t.Y = Model.ScrollOffset.Y + (Orientation == Orientation.Vertical ? shift : 0);

        for (var i = 0; i < Items.Count; i++)
        {
            var item = Items[i];
            if (LoopReady)
            {
                var o = Model.LoopItemOffset(i);
                if (item.RenderTransform is not TranslateTransform it)
                {
                    item.RenderTransform = it = new TranslateTransform();
                }
                it.X = o.X;
                it.Y = o.Y;
            }
            else if (item.RenderTransform is TranslateTransform stale)
            {
                stale.X = 0;
                stale.Y = 0;
            }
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
        StopAnimation();
        if (Model.BeginDrag(ViewportPoint(e)))
        {
            e.Pointer.Capture(this);
            StartClock();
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
            ApplySnap(animate: true);
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (Model.FinishDrag()) ApplySnap(animate: true);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var delta = Orientation == Orientation.Horizontal && e.Delta.X != 0 ? e.Delta.X : e.Delta.Y;
        if (Model.HandleWheelStep(Axis, (float)delta))
        {
            ApplySnap(animate: true);
            e.Handled = true;
        }
        StartClock();
    }

    /// <summary>Finishes any pending gesture (host/test hook equivalent to the settle timer firing).</summary>
    public void SettleGestures()
    {
        Step((int)CarouselModel.ScrollEventSeparationMs);
        if (!Model.IsInteracting && !_animating)
        {
            ApplySnap(animate: true);
        }
    }
}
