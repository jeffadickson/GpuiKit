using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using GpuiKit.Core;
using System.Diagnostics;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// A card that opens after the pointer rests on its trigger and closes after it leaves both the trigger and the card. The delays and the open/close rules are the
/// ported <see cref="HoverCardModel"/>; positioning and the card surface are a <see cref="GkPopover"/>. <see cref="ContentControl.Content"/> is the trigger and
/// <see cref="CardContent"/> is what the card shows. On Android and iOS a tap toggles it instead of hover (<see cref="TapToOpen"/>).
/// <para>
/// Differences from Rust: the card is a <see cref="GkPopover"/>, so a press outside it (or Escape) closes it in hover mode too, where Rust only dismisses in tap
/// mode; the card's anchor is a <see cref="Core.Placement"/> and <see cref="Core.Align"/> (default below the trigger, centred) instead of GPUI's <c>Anchor</c>.
/// </para>
/// </summary>
public class GkHoverCard : ContentControl
{
    private const int TickMs = 16;

    public static readonly StyledProperty<object?> CardContentProperty =
        AvaloniaProperty.Register<GkHoverCard, object?>(nameof(CardContent));

    public static readonly StyledProperty<Placement?> PlacementProperty =
        AvaloniaProperty.Register<GkHoverCard, Placement?>(nameof(Placement), Core.Placement.Bottom);

    public static readonly StyledProperty<Align> AlignProperty =
        AvaloniaProperty.Register<GkHoverCard, Align>(nameof(Align), Align.Center);

    /// <summary>Milliseconds the pointer must rest on the trigger before the card opens (Rust default 600).</summary>
    public static readonly StyledProperty<int> OpenDelayProperty =
        AvaloniaProperty.Register<GkHoverCard, int>(nameof(OpenDelay), (int)HoverCardModel.DefaultOpenDelayMs);

    /// <summary>Milliseconds the pointer may be away from both trigger and card before the card closes (Rust default 300).</summary>
    public static readonly StyledProperty<int> CloseDelayProperty =
        AvaloniaProperty.Register<GkHoverCard, int>(nameof(CloseDelay), (int)HoverCardModel.DefaultCloseDelayMs);

    public static readonly StyledProperty<bool> TapToOpenProperty =
        AvaloniaProperty.Register<GkHoverCard, bool>(nameof(TapToOpen), OperatingSystem.IsAndroid() || OperatingSystem.IsIOS());

    private readonly GkPopover _popover = new() { Offset = 4 };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(TickMs) };
    private readonly Stopwatch _clock = new();
    private long _lastMs;
    private Border? _surface;
    private bool _openAtPress;

    public GkHoverCard()
    {
        _popover.Trigger = this;
        Model = new HoverCardModel(tapToOpen: TapToOpen);
        Model.OpenChange += OnModelOpenChange;
        _popover.SurfaceChanged += OnSurfaceChanged;
        _popover.GetObservable(GkPopover.IsOpenProperty).Subscribe(new Observer(OnPopoverOpenChanged));
        _timer.Tick += (_, _) =>
        {
            var now = _clock.ElapsedMilliseconds;
            Step((int)Math.Clamp(now - _lastMs, 1, 100));
            _lastMs = now;
        };
    }

    /// <summary>The ported state machine. Exposed so hosts and tests can drive its clock and read its state.</summary>
    public HoverCardModel Model { get; }

    /// <summary>What the card shows: a string becomes text, a control is used as is.</summary>
    public object? CardContent { get => GetValue(CardContentProperty); set => SetValue(CardContentProperty, value); }

    public Placement? Placement { get => GetValue(PlacementProperty); set => SetValue(PlacementProperty, value); }

    public Align Align { get => GetValue(AlignProperty); set => SetValue(AlignProperty, value); }

    public int OpenDelay { get => GetValue(OpenDelayProperty); set => SetValue(OpenDelayProperty, value); }

    public int CloseDelay { get => GetValue(CloseDelayProperty); set => SetValue(CloseDelayProperty, value); }

    /// <summary>Tap toggles the card and hover does nothing. Defaults to true on Android and iOS only.</summary>
    public bool TapToOpen { get => GetValue(TapToOpenProperty); set => SetValue(TapToOpenProperty, value); }

    public bool IsOpen => Model.IsOpen;

    /// <summary>The card's surface while open (in the overlay layer), else null.</summary>
    public Border? Surface => _surface;

    /// <summary>The popover that positions the card; exposed for geometry checks.</summary>
    internal GkPopover Popover => _popover;

    /// <summary>Raised with the new state each time the card opens or closes.</summary>
    public event Action<bool>? OpenChanged;

    protected override Type StyleKeyOverride => typeof(GkHoverCard);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == OpenDelayProperty) Model.OpenDelayMs = OpenDelay;
        else if (change.Property == CloseDelayProperty) Model.CloseDelayMs = CloseDelay;
        else if (change.Property == TapToOpenProperty) Model.TapToOpen = TapToOpen;
        else if (change.Property == PlacementProperty) _popover.Placement = Placement;
        else if (change.Property == AlignProperty) _popover.Align = Align;
        else if (change.Property == CardContentProperty) SetCard(change.NewValue);
    }

    protected override void OnLoaded(global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        base.OnLoaded(e);
        _popover.Placement = Placement;
        _popover.Align = Align;
        SetCard(CardContent);
    }

    private void SetCard(object? value)
    {
        if (_popover.IsOpen) return;
        _popover.Content = value switch
        {
            Control c => c,
            string s => new TextBlock { Text = s },
            null => null,
            var o => new ContentPresenter { Content = o },
        };
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        Model.OnTriggerHover(true);
        EnsureClock();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Model.OnTriggerHover(false);
        EnsureClock();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _openAtPress = Model.IsOpen;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (Model.TapToOpen && e.InitialPressMouseButton == MouseButton.Left)
        {
            Model.TapTrigger(_openAtPress);
        }
    }

    private void OnSurfaceChanged(Border? surface)
    {
        if (_surface is not null)
        {
            _surface.PointerEntered -= OnCardEntered;
            _surface.PointerExited -= OnCardExited;
        }
        _surface = surface;
        if (surface is not null)
        {
            surface.PointerEntered += OnCardEntered;
            surface.PointerExited += OnCardExited;
        }
    }

    private void OnCardEntered(object? sender, PointerEventArgs e)
    {
        Model.OnContentHover(true);
        EnsureClock();
    }

    private void OnCardExited(object? sender, PointerEventArgs e)
    {
        Model.OnContentHover(false);
        EnsureClock();
    }

    private void OnModelOpenChange(bool open)
    {
        _popover.SetCurrentValue(GkPopover.IsOpenProperty, open);
        OpenChanged?.Invoke(open);
    }

    /// <summary>The popover closed itself (a press outside, or Escape): bring the model in line.</summary>
    private void OnPopoverOpenChanged(bool open)
    {
        if (!open && Model.IsOpen)
        {
            Model.DismissOutside();
        }
    }

    private void EnsureClock()
    {
        if (!Model.HasPendingTimer || _timer.IsEnabled) return;
        _clock.Restart();
        _lastMs = 0;
        _timer.Start();
    }

    /// <summary>Advances the model's clock by <paramref name="ms"/>. The timer calls this; tests call it directly.</summary>
    public void Step(int ms)
    {
        Model.Advance(ms);
        if (!Model.HasPendingTimer) _timer.Stop();
    }

    private sealed class Observer(Action<bool> onNext) : IObserver<bool>
    {
        public void OnCompleted() { }

        public void OnError(Exception error) { }

        public void OnNext(bool value) => onNext(value);
    }
}
