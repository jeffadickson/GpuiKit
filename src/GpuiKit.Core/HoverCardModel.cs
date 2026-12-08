namespace GpuiKit.Core;

/// <summary>
/// Delayed open/close state of a hover card. Port of <c>HoverCardState</c> in base/src/hover_card.rs. Rust runs the delays on background timers guarded by an
/// epoch; here the host feeds the clock through <see cref="Advance"/> (milliseconds), as with <see cref="CarouselModel"/>.
/// <para>
/// On touch platforms (<see cref="TapToOpen"/>) the Rust element wires a tap toggle and outside dismissal instead of hover; the element is what makes
/// hover inert there, so the model does it itself: hover input is ignored in tap mode.
/// </para>
/// </summary>
public sealed class HoverCardModel
{
    /// <summary>Rust default: 0.6s.</summary>
    public const long DefaultOpenDelayMs = 600;

    /// <summary>Rust default: 0.3s.</summary>
    public const long DefaultCloseDelayMs = 300;

    private long _now;
    private long? _openDue;
    private long? _closeDue;
    private int _epoch;
    private bool _hoveringTrigger;
    private bool _hoveringContent;

    public HoverCardModel(long openDelayMs = DefaultOpenDelayMs, long closeDelayMs = DefaultCloseDelayMs, bool tapToOpen = false)
    {
        OpenDelayMs = openDelayMs;
        CloseDelayMs = closeDelayMs;
        TapToOpen = tapToOpen;
    }

    public bool IsOpen { get; private set; }

    public long OpenDelayMs { get; set; }

    public long CloseDelayMs { get; set; }

    /// <summary>Tap toggles the card and a press outside dismisses it; hover does nothing.</summary>
    public bool TapToOpen { get; set; }

    /// <summary>Raised with the new state on every change. Announced from here (not from the element) because the delay timers outlive the element that carried the handler.</summary>
    public event Action<bool>? OpenChange;

    /// <summary>A delay is running.</summary>
    public bool HasPendingTimer => _openDue is not null || _closeDue is not null;

    public void OnTriggerHover(bool hovering)
    {
        if (TapToOpen)
        {
            return;
        }
        _hoveringTrigger = hovering;
        if (hovering)
        {
            ScheduleOpen();
        }
        else if (!_hoveringContent)
        {
            ScheduleClose();
        }
    }

    public void OnContentHover(bool hovering)
    {
        if (TapToOpen)
        {
            return;
        }
        _hoveringContent = hovering;
        if (hovering)
        {
            CancelTasks();
        }
        else if (!_hoveringTrigger)
        {
            ScheduleClose();
        }
    }

    /// <summary>
    /// A tap on the trigger in tap mode. Sets the OPPOSITE of <paramref name="renderedOpen"/>, the state the trigger was drawn with, so a toggle still closes
    /// the card when an outside dismissal already handled the same release first. Defaults to the current state.
    /// </summary>
    public void TapTrigger(bool? renderedOpen = null)
    {
        CancelTasks();
        SetOpen(!(renderedOpen ?? IsOpen));
    }

    /// <summary>A press outside the card in tap mode.</summary>
    public void DismissOutside()
    {
        CancelTasks();
        SetOpen(false);
    }

    /// <summary>Advances the clock, firing due delays in deadline order.</summary>
    public void Advance(long ms)
    {
        _now += ms;
        while (true)
        {
            var open = _openDue is { } o && o <= _now;
            var close = _closeDue is { } c && c <= _now;
            if (!open && !close)
            {
                return;
            }
            if (open && (!close || _openDue <= _closeDue))
            {
                var epoch = _epoch;
                _openDue = null;
                if (_epoch == epoch)
                {
                    SetOpen(true);
                }
            }
            else
            {
                _closeDue = null;
                if (!_hoveringTrigger && !_hoveringContent)
                {
                    SetOpen(false);
                }
            }
        }
    }

    private void ScheduleOpen()
    {
        CancelTasks();
        _epoch++;
        _openDue = _now + OpenDelayMs;
    }

    private void ScheduleClose()
    {
        CancelTasks();
        _epoch++;
        _closeDue = _now + CloseDelayMs;
    }

    private void CancelTasks()
    {
        _epoch++;
        _openDue = null;
        _closeDue = null;
    }

    private void SetOpen(bool open)
    {
        if (IsOpen == open)
        {
            return;
        }
        IsOpen = open;
        OpenChange?.Invoke(open);
    }
}
