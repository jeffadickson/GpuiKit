namespace GpuiKit.Core;

/// <summary>Scrollbar show mode. Port of <c>ScrollbarMode</c> in scrollbar.rs.</summary>
public enum ScrollbarMode
{
    /// <summary>Show when scrolling, fade out after idle (Rust default).</summary>
    Scrolling,

    /// <summary>Show on hover.</summary>
    Hover,

    /// <summary>Always show.</summary>
    Always,
}

/// <summary>How a scrollbar becomes visible. The styled layer chooses the choreography; this only plays it.</summary>
public enum ScrollbarEntrance
{
    /// <summary>Fade in without moving (Rust default).</summary>
    Fade,

    /// <summary>Slide in from the nearest edge while fading.</summary>
    SlideAndFade,
}

/// <summary>
/// Motion tokens for a scrollbar. Base installs NO motion of its own: every duration defaults to zero so visibility and thumb width snap. The idle hold is
/// behaviour, not motion, and defaults to 2s. Port of <c>ScrollbarMotion</c>. Immutable.
/// </summary>
public sealed record ScrollbarMotion
{
    /// <summary>Rust <c>DEFAULT_IDLE</c>: without this hold, Scrolling mode could never reveal the scrollbar.</summary>
    public static readonly TimeSpan DefaultIdle = TimeSpan.FromSeconds(2);

    public TimeSpan Idle { get; init; } = DefaultIdle;

    public TimeSpan Enter { get; init; } = TimeSpan.Zero;

    public TimeSpan Exit { get; init; } = TimeSpan.Zero;

    public TimeSpan Expand { get; init; } = TimeSpan.Zero;

    public ScrollbarEntrance Entrance { get; init; } = ScrollbarEntrance.Fade;

    public ScrollbarEntrance ThumbHoverEntrance { get; init; } = ScrollbarEntrance.Fade;

    /// <summary>The entrance to play: the thumb-hover one only in Hover mode while the thumb is hovered.</summary>
    public ScrollbarEntrance EntranceFor(ScrollbarMode mode, bool thumbHovered) =>
        mode == ScrollbarMode.Hover && thumbHovered ? ThumbHoverEntrance : Entrance;
}

/// <summary>A 2-value (from, target) timed transition. Port of Rust <c>ScalarTransition</c>; time is a millisecond tick.</summary>
internal struct ScalarTransition
{
    public float From;
    public float Target;
    public long StartedAtMs;
    public long DurationMs;

    public static ScalarTransition Settled(float value, long nowMs) => new() { From = value, Target = value, StartedAtMs = nowMs, DurationMs = 0 };

    /// <summary>Returns (value, running). <paramref name="interpolate"/> maps (from, target, linear 0..1).</summary>
    public readonly (float Value, bool Running) Sample(long nowMs, Func<float, float, float, float> interpolate)
    {
        if (From == Target || DurationMs == 0)
        {
            return (Target, false);
        }
        var linear = Math.Max(0, nowMs - StartedAtMs) / (float)DurationMs;
        return linear >= 1f ? (Target, false) : (interpolate(From, Target, Math.Clamp(linear, 0f, 1f)), true);
    }

    public void Start(float from, float target, long durationMs, long nowMs)
    {
        From = from;
        Target = target;
        StartedAtMs = nowMs;
        DurationMs = durationMs;
    }

    public void Settle(float target, long nowMs) => Start(target, target, 0, nowMs);
}

/// <summary>Thumb width animation (ease-out-cubic). A zero duration, or the very first target, is adopted immediately. Port of <c>WidthAnimation</c>.</summary>
public sealed class WidthAnimation
{
    private ScalarTransition _transition;
    private bool _initialized;

    public WidthAnimation(long nowMs) => _transition = ScalarTransition.Settled(0f, nowMs);

    public (float Width, bool Running) Sample(long nowMs) =>
        _transition.Sample(nowMs, (from, target, linear) => from + (target - from) * EaseOutCubic(linear));

    /// <summary>Moves toward <paramref name="target"/> over <paramref name="durationMs"/>; zero duration adopts it (reduced motion / motionless theme).</summary>
    public (float Width, bool Running) SetTarget(float target, long durationMs, long nowMs)
    {
        if (durationMs == 0 || !_initialized)
        {
            _transition.Settle(target, nowMs);
            _initialized = true;
        }
        else if (_transition.Target != target)
        {
            var from = Sample(nowMs).Width;
            _transition.Start(from, target, durationMs, nowMs);
        }
        return Sample(nowMs);
    }

    internal static float EaseOutCubic(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return 1f - MathF.Pow(1f - t, 3f);
    }
}

public readonly record struct VisibilitySample(float Opacity, float Position, bool Running);

/// <summary>
/// Fade/slide visibility animation. Entering fades linearly while position eases out; exiting eases both in. Reversing starts from the current progress and
/// runs for the full duration scaled by the distance left, so an interrupted transition keeps its speed. Port of <c>VisibilityAnimation</c>.
/// </summary>
public sealed class VisibilityAnimation
{
    private ScalarTransition _opacity;
    private ScalarTransition _position;
    private ScrollbarEntrance _entrance = ScrollbarEntrance.Fade;

    private VisibilityAnimation()
    {
    }

    public static VisibilityAnimation Hidden(long nowMs) => new()
    {
        _opacity = ScalarTransition.Settled(0f, nowMs),
        _position = ScalarTransition.Settled(0f, nowMs),
    };

    public VisibilitySample Sample(long nowMs)
    {
        var entering = _opacity.Target > _opacity.From || _position.Target > _position.From;
        var (opacity, opacityRunning) = _opacity.Sample(nowMs, (from, target, linear) =>
            from + (target - from) * (entering ? linear : EaseInCubic(linear)));
        var (position, positionRunning) = _position.Sample(nowMs, (from, target, linear) =>
            from + (target - from) * (entering ? WidthAnimation.EaseOutCubic(linear) : EaseInCubic(linear)));
        return new VisibilitySample(opacity, position, opacityRunning || positionRunning);
    }

    public void SetVisible(bool visible, ScrollbarEntrance entrance, long enterMs, long exitMs, long nowMs)
    {
        var target = visible ? 1f : 0f;
        var fullDuration = visible ? enterMs : exitMs;
        if (fullDuration == 0)
        {
            // A motionless policy adopts the target outright, even if a transition was in flight when the policy changed.
            _opacity.Settle(target, nowMs);
            _position.Settle(target, nowMs);
            _entrance = entrance;
            return;
        }
        if (_opacity.Target == target && _position.Target == target && _entrance == entrance)
        {
            return;
        }

        var sample = Sample(nowMs);
        var fromPosition = visible && entrance == ScrollbarEntrance.Fade ? 1f : sample.Position;
        var distance = MathF.Max(MathF.Abs(target - sample.Opacity), MathF.Abs(target - fromPosition));
        var duration = (long)MathF.Round(fullDuration * distance);
        _opacity.Start(sample.Opacity, target, duration, nowMs);
        _position.Start(fromPosition, target, duration, nowMs);
        _entrance = entrance;
    }

    private static float EaseInCubic(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * t;
    }
}

/// <summary>Scrollbar interaction state: hover, drag and last-activity time. Immutable. Port of the relevant parts of <c>ScrollbarStateInner</c>.</summary>
public sealed record ScrollbarInteraction
{
    public Axis? HoveredAxis { get; init; }

    public Axis? HoveredOnThumb { get; init; }

    public Axis? DraggedAxis { get; init; }

    public long? LastScrollTimeMs { get; init; }

    /// <summary>Hovering or leaving a track refreshes the idle hold, so leaving starts a FRESH hold rather than expiring at once.</summary>
    public ScrollbarInteraction WithHovered(Axis? axis, long nowMs) => this with { HoveredAxis = axis, LastScrollTimeMs = nowMs };

    /// <summary>Hovering the thumb extends the hold only when the scrollbar is already visible.</summary>
    public ScrollbarInteraction WithHoveredOnThumb(Axis? axis, bool isVisible, long nowMs) =>
        this with { HoveredOnThumb = axis, LastScrollTimeMs = isVisible && axis is not null ? nowMs : LastScrollTimeMs };

    public ScrollbarInteraction WithUnsetDrag(long nowMs) => this with { DraggedAxis = null, LastScrollTimeMs = nowMs };

    public ScrollbarInteraction WithLastScroll(long? timeMs) => this with { LastScrollTimeMs = timeMs };
}

/// <summary>Pure visibility/hover policy and geometry helpers of the scrollbar.</summary>
public static class ScrollbarPolicy
{
    /// <summary>Whether the scrollbar should be showing now: always, while dragging, hovered (Hover mode), or within the idle hold of the last activity.</summary>
    public static bool WantsVisible(ScrollbarMode mode, bool isHovered, bool isDragging, long? lastScrollTimeMs, TimeSpan idle, long nowMs) =>
        mode == ScrollbarMode.Always
        || isDragging
        || (mode == ScrollbarMode.Hover && isHovered)
        || (lastScrollTimeMs is { } last && Math.Max(0, nowMs - last) < (long)idle.TotalMilliseconds);

    /// <summary>A hidden Scrolling-mode scrollbar does not track thumb hover; Hover mode always does.</summary>
    public static bool TracksThumbHover(ScrollbarMode mode, bool isVisible) => mode == ScrollbarMode.Hover || isVisible;

    /// <summary>Hover keeps the bar up in Hover mode, and in Scrolling mode only while it is currently visible.</summary>
    public static bool HoverKeepsVisible(ScrollbarMode mode, bool isHovered, bool isCurrentlyVisible) =>
        isHovered && (mode == ScrollbarMode.Hover || (mode == ScrollbarMode.Scrolling && isCurrentlyVisible));

    /// <summary>Slide-in offset toward the nearest edge: a vertical bar slides in along X, a horizontal bar along Y.</summary>
    public static Point VisibilityTranslation(Axis axis, float trackWidth, float progress)
    {
        var offset = trackWidth * (1f - Math.Clamp(progress, 0f, 1f));
        return axis == Axis.Vertical ? new Point(offset, 0f) : new Point(0f, offset);
    }

    /// <summary>Limits a thumb corner radius by half the thumb's shorter side.</summary>
    public static float ClampThumbRadius(float radius, Size thumb) => MathF.Min(radius, MathF.Min(thumb.Width / 2f, thumb.Height / 2f));
}
