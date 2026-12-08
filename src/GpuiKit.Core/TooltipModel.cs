namespace GpuiKit.Core;

// Port of the lifecycle in base/src/tooltip.rs (TooltipDefaults, TooltipRequest, TooltipTransition, TooltipOverlay). NOT ported: the unstyled `Tooltip` element
// and `TooltipPositioner` (a view of Positioner; the Avalonia control calls Positioner directly). Delays run on an explicit millisecond clock (`Advance`).

/// <summary>Application-wide tooltip timing. Rust reads the global on every show and hide request, so new defaults reach windows already open.</summary>
public sealed record TooltipDefaults
{
    /// <summary>How long the pointer must rest on a trigger before its tooltip shows. Base default 500ms.</summary>
    public long ShowDelayMs { get; init; } = 500;

    /// <summary>How long a tooltip stays after the pointer leaves its trigger; entering another trigger within it switches without the show delay. Base default 300ms.</summary>
    public long GracePeriodMs { get; init; } = 300;

    public TooltipDefaults WithShowDelay(long ms) => this with { ShowDelayMs = ms };

    public TooltipDefaults WithGracePeriod(long ms) => this with { GracePeriodMs = ms };

    private static TooltipDefaults _global = new();

    /// <summary>The installed defaults, or the Base ones when none were.</summary>
    public static TooltipDefaults Global => Volatile.Read(ref _global);

    /// <summary>Installs these defaults for the whole application.</summary>
    public void Install() => Volatile.Write(ref _global, this);

    /// <summary>Restores the Base defaults (test and shutdown hook; Rust has no counterpart since a process never uninstalls a global).</summary>
    public static void Reset() => Volatile.Write(ref _global, new TooltipDefaults());
}

/// <summary>What a tooltip trigger asks to show. <c>Build</c> runs only when the tooltip is rendered, never by the lifecycle itself.</summary>
public sealed record TooltipRequest(Rect TriggerBounds, Func<object?> Build)
{
    /// <summary>A side for the tooltip, falling back when it does not fit.</summary>
    public Placement? PreferredPlacement { get; init; }

    /// <summary>Overrides <see cref="TooltipDefaults.ShowDelayMs"/> for this trigger.</summary>
    public long? ShowDelayMs { get; init; }

    public TooltipRequest WithPlacement(Placement placement) => this with { PreferredPlacement = placement };

    public TooltipRequest WithShowDelay(long ms) => this with { ShowDelayMs = ms };
}

/// <summary>Presentation transition the lifecycle asks the renderer for.</summary>
public abstract record TooltipTransition
{
    private TooltipTransition()
    {
    }

    public sealed record Enter(int Epoch) : TooltipTransition;

    public sealed record Switch(int Epoch, Rect Previous, Rect Current) : TooltipTransition;
}

/// <summary>
/// The tooltip lifecycle for one window: delayed show, grace-period switching between triggers, delayed hide, and immediate dismissal.
/// Port of <c>TooltipOverlay</c>. Disabled overlays (touch platforms in Rust) ignore every show request.
/// </summary>
public sealed class TooltipOverlayModel
{
    /// <summary>Rust: <c>TOOLTIP_PRIORITY</c>, above <see cref="PopupPriority"/> so a tooltip draws over a popup.</summary>
    public const int Priority = 200;

    /// <summary>Rust: <c>POPUP_PRIORITY</c> (base/src/popup.rs).</summary>
    public const int PopupPriority = 100;

    /// <summary>Rust: <c>WINDOW_MARGIN</c>, the viewport margin kept around a tooltip.</summary>
    public const float WindowMargin = 4f;

    private long _now;
    private int _epoch;
    private (long Due, int Epoch, TooltipRequest Request)? _show;
    private (long Due, int Epoch)? _hide;

    public TooltipOverlayModel(bool enabled = true, Func<TooltipDefaults>? defaults = null)
    {
        Enabled = enabled;
        Defaults = defaults ?? (() => TooltipDefaults.Global);
    }

    public bool Enabled { get; }

    /// <summary>Read on every request, so changes apply to a tooltip already pending.</summary>
    public Func<TooltipDefaults> Defaults { get; }

    public TooltipRequest? Content { get; private set; }

    public Rect? PreviousBounds { get; private set; }

    /// <summary>True from the first hide request until the grace period ends: a trigger entered now shows at once.</summary>
    public bool HadRecentTooltip { get; internal set; }

    public int AnimationEpoch { get; private set; }

    public bool IsSwitching { get; private set; }

    public bool ShowPending => _show is not null;

    public bool HidePending => _hide is not null;

    /// <summary>Raised whenever what is shown (or its transition) changes; Rust: <c>cx.notify()</c>.</summary>
    public event Action? Changed;

    /// <summary>The transition to render the current content with, or null when nothing is shown.</summary>
    public TooltipTransition? Transition => Content is null
        ? null
        : IsSwitching && PreviousBounds is { } previous
            ? new TooltipTransition.Switch(AnimationEpoch, previous, Content.TriggerBounds)
            : new TooltipTransition.Enter(AnimationEpoch);

    public void RequestShow(TooltipRequest content)
    {
        // Gates both the delayed show and the immediate grace-period switch, so every managed component shares the policy.
        if (!Enabled)
        {
            return;
        }
        _hide = null;
        var showDelay = content.ShowDelayMs ?? Defaults().ShowDelayMs;
        var wasVisible = Content is not null;
        if (wasVisible || HadRecentTooltip || showDelay == 0)
        {
            PreviousBounds = Content?.TriggerBounds;
            Content = content;
            _show = null;
            IsSwitching = wasVisible;
            AnimationEpoch++;
            Changed?.Invoke();
            return;
        }

        var epoch = ++_epoch;
        _show = (_now + showDelay, epoch, content);
    }

    public void RequestHide()
    {
        _show = null;
        if (Content is null)
        {
            return;
        }
        var epoch = ++_epoch;
        HadRecentTooltip = true;
        _hide = (_now + Defaults().GracePeriodMs, epoch);
    }

    /// <summary>Dismisses at once, cancelling anything pending. Notifies only if something was there.</summary>
    public void Hide()
    {
        var changed = Content is not null || PreviousBounds is not null || HadRecentTooltip || _show is not null || _hide is not null;
        Content = null;
        PreviousBounds = null;
        HadRecentTooltip = false;
        IsSwitching = false;
        _show = null;
        _hide = null;
        if (changed)
        {
            Changed?.Invoke();
        }
    }

    /// <summary>Advances the clock, firing due timers in deadline order.</summary>
    public void Advance(long ms)
    {
        _now += ms;
        while (true)
        {
            var show = _show is { } s && s.Due <= _now;
            var hide = _hide is { } h && h.Due <= _now;
            if (!show && !hide)
            {
                return;
            }
            if (show && (!hide || _show!.Value.Due <= _hide!.Value.Due))
            {
                var (_, epoch, request) = _show!.Value;
                _show = null;
                if (_epoch == epoch)
                {
                    Content = request;
                    PreviousBounds = null;
                    IsSwitching = false;
                    AnimationEpoch++;
                    Changed?.Invoke();
                }
            }
            else
            {
                var epoch = _hide!.Value.Epoch;
                _hide = null;
                if (_epoch == epoch)
                {
                    Content = null;
                    PreviousBounds = null;
                    HadRecentTooltip = false;
                    Changed?.Invoke();
                }
            }
        }
    }
}
