namespace GpuiKit.Core;

public enum MotionStatus
{
    Idle,
    Delayed,
    Running,
    Finished,
}

/// <summary>A sampled value and where its motion is.</summary>
public readonly record struct MotionValue<T>(T Value, MotionStatus Status);

/// <summary>
/// CSS-like timing policy for a target-value transition (duration, delay, easing). Port of <c>Transition</c> in <c>motion.rs</c>.
/// Default easing is ease-out-cubic, as in Rust.
/// </summary>
public sealed record Transition
{
    public Transition(TimeSpan duration) => Duration = duration;

    public TimeSpan Duration { get; }

    public SignedDuration DelayValue { get; init; } = SignedDuration.Zero;

    public Easing EasingValue { get; init; } = Easing.Custom(t => 1f - MathF.Pow(1f - Math.Clamp(t, 0f, 1f), 3f));

    public Transition Delay(SignedDuration delay) => this with { DelayValue = delay };

    public Transition Delay(TimeSpan delay) => this with { DelayValue = SignedDuration.Positive(delay) };

    public Transition Ease(Easing easing) => this with { EasingValue = easing };

    public Transition Ease(Func<float, float> curve) => this with { EasingValue = Easing.Custom(curve) };

    public float Sample(float progress) => EasingValue.Sample(progress);

    /// <summary>Progress (0..1, un-eased) and status after <paramref name="elapsed"/> for a run of <paramref name="duration"/>.</summary>
    public (float Progress, MotionStatus Status) Progress(TimeSpan elapsed, TimeSpan duration)
    {
        if (DelayValue.ActiveElapsed(elapsed) is not { } active)
        {
            return (0f, MotionStatus.Delayed);
        }
        if (duration == TimeSpan.Zero || active >= duration)
        {
            return (1f, MotionStatus.Finished);
        }
        return ((float)(active.TotalSeconds / duration.TotalSeconds), MotionStatus.Running);
    }

    /// <summary>Elapsed time at which <see cref="Progress"/> over the transition's own duration first reports Finished.</summary>
    public TimeSpan FinishesAfter() => DelayValue.IsNegative
        ? (Duration > DelayValue.Value ? Duration - DelayValue.Value : TimeSpan.Zero)
        : DelayValue.Value + Duration;
}

/// <summary>
/// Retained state of one animated value. Port of the keyed state behind <c>transition_with_status</c>.
/// Call <see cref="Sample"/> with the current target and a monotonic clock (milliseconds). The first target is adopted immediately; later
/// changes transition from the value sampled at that instant, a direct reversal shortens the return, and reduced motion or a zero
/// duration adopts the target on the spot.
/// </summary>
public sealed class ValueTransition<T>
{
    private readonly IInterpolator<T> _interpolator;
    private readonly IEqualityComparer<T> _equality;
    private bool _started;
    private T _from = default!;
    private T _target = default!;
    private long _startedAtMs;
    private double _reversingFactor = 1.0;
    private TimeSpan _duration;

    public ValueTransition(IInterpolator<T> interpolator, IEqualityComparer<T>? equality = null)
    {
        _interpolator = interpolator;
        _equality = equality ?? EqualityComparer<T>.Default;
    }

    /// <summary>Whether another frame is needed (a delayed or running status was last returned).</summary>
    public bool NeedsFrame { get; private set; }

    public MotionValue<T> Sample(T target, Transition policy, long nowMs, bool reduceMotion = false)
    {
        if (!_started)
        {
            _started = true;
            _from = target;
            _target = target;
            _startedAtMs = nowMs;
            _duration = policy.Duration;
        }

        if (reduceMotion || policy.Duration == TimeSpan.Zero)
        {
            _from = target;
            _target = target;
            _startedAtMs = nowMs;
            _reversingFactor = 1.0;
            _duration = policy.Duration;
            NeedsFrame = false;
            return new MotionValue<T>(target, MotionStatus.Finished);
        }

        var elapsed = TimeSpan.FromMilliseconds(Math.Max(0, nowMs - _startedAtMs));
        var (progress, status) = policy.Progress(elapsed, _duration);
        var sampled = _interpolator.Interpolate(_from, _target, policy.Sample(progress));

        T value;
        if (!_equality.Equals(_target, target))
        {
            var reversing = _equality.Equals(target, _from);
            var reversingFactor = reversing
                ? Math.Clamp(policy.Sample(progress) * _reversingFactor + (1.0 - _reversingFactor), 0.0, 1.0)
                : 1.0;
            var duration = TimeSpan.FromTicks((long)(policy.Duration.Ticks * reversingFactor));
            _from = sampled;
            _target = target;
            _startedAtMs = nowMs;
            _reversingFactor = reversingFactor;
            _duration = duration;
            var (initial, initialStatus) = policy.Progress(TimeSpan.Zero, duration);
            value = _interpolator.Interpolate(sampled, target, policy.Sample(initial));
            status = initialStatus;
        }
        else
        {
            value = sampled;
            if (_equality.Equals(_from, _target))
            {
                status = MotionStatus.Idle;
            }
        }
        NeedsFrame = status is MotionStatus.Delayed or MotionStatus.Running;
        return new MotionValue<T>(value, status);
    }
}

public enum PresencePhase
{
    Entering,
    Present,
    Exiting,
    Absent,
}

public readonly record struct PresenceSample(PresencePhase Phase, float Progress, MotionStatus Status)
{
    /// <summary>Whether the element should still be mounted (everything except Absent).</summary>
    public bool ShouldRender => Phase != PresencePhase.Absent;
}

/// <summary>
/// Mount/unmount choreography: an element enters when present becomes true and is only unmounted after its exit finishes; re-entering mid-exit
/// reverses from the sampled progress. Port of <c>Presence</c> in <c>motion/presence.rs</c>.
/// </summary>
public sealed class PresenceTracker
{
    private bool _started;
    private float _from;
    private float _target;
    private long _startedAtMs;
    private double _reversingFactor = 1.0;
    private TimeSpan _duration;

    public bool NeedsFrame { get; private set; }

    public PresenceSample Sample(bool present, Transition transition, long nowMs, bool reduceMotion = false)
    {
        float target = present ? 1f : 0f;
        if (!_started)
        {
            _started = true;
            _from = 0f;
            _target = target;
            _startedAtMs = nowMs;
            _duration = transition.Duration;
        }

        if (reduceMotion || transition.Duration == TimeSpan.Zero)
        {
            _from = target;
            _target = target;
            _startedAtMs = nowMs;
            _reversingFactor = 1.0;
            _duration = transition.Duration;
            NeedsFrame = false;
            return Stable(present);
        }

        var elapsed = TimeSpan.FromMilliseconds(Math.Max(0, nowMs - _startedAtMs));
        var (progress, status) = transition.Progress(elapsed, _duration);
        var sampled = Lerp(_from, _target, transition.Sample(progress));

        if (_target != target)
        {
            var reversing = target == _from;
            var reversingFactor = reversing
                ? Math.Clamp(transition.Sample(progress) * _reversingFactor + (1.0 - _reversingFactor), 0.0, 1.0)
                : 1.0;
            var duration = TimeSpan.FromTicks((long)(transition.Duration.Ticks * reversingFactor));
            _from = sampled;
            _target = target;
            _startedAtMs = nowMs;
            _reversingFactor = reversingFactor;
            _duration = duration;
            var (initial, initialStatus) = transition.Progress(TimeSpan.Zero, duration);
            progress = Lerp(sampled, target, transition.Sample(initial));
            status = initialStatus;
        }
        else
        {
            progress = sampled;
        }

        NeedsFrame = status is MotionStatus.Delayed or MotionStatus.Running;
        return status == MotionStatus.Finished
            ? Stable(present)
            : new PresenceSample(present ? PresencePhase.Entering : PresencePhase.Exiting, progress, status);
    }

    private static PresenceSample Stable(bool present) =>
        new(present ? PresencePhase.Present : PresencePhase.Absent, present ? 1f : 0f, MotionStatus.Finished);

    private static float Lerp(float from, float to, float t) => from + (to - from) * t;
}
