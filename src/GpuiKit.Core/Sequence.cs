namespace GpuiKit.Core;

/// <summary>One target of a <see cref="SequenceTracker{T}"/> and the transition that reaches it.</summary>
public sealed record SequenceStep<T>(T Target, Transition Transition);

/// <summary>What a sequence reports for the current frame.</summary>
public readonly record struct SequenceSample<T>(T Value, int Step, MotionStatus Status)
{
    /// <summary>Finished is reported only once the LAST step has completed; a step handing over to the next reports that step's Delayed/Running instead.</summary>
    public bool IsFinished => Status == MotionStatus.Finished;

    internal bool IsActive => Status is MotionStatus.Delayed or MotionStatus.Running;
}

/// <summary>
/// A chain of value transitions, each starting when the previous one ends. Port of <c>Sequence</c> in <c>motion/sequence.rs</c>.
/// A sequence begins at <c>from</c> on the frame it is first sampled. A step ends at an ABSOLUTE instant (its start plus delay and duration) and the next
/// step starts at that same instant, so a late frame samples the next step where it would have been rather than starting it late. Zero-duration steps
/// complete within the frame that reaches them. Handing the step being played a different target restarts the sequence from the sampled value;
/// changes to other steps are read when reached and do not restart. Under reduced motion the last target is adopted at once.
/// Time is an explicit millisecond tick.
/// </summary>
public sealed class SequenceTracker<T>
{
    private sealed record State(int Step, T From, T Target, Transition Transition, long StartedAtMs);

    private readonly IInterpolator<T> _interpolator;
    private readonly IEqualityComparer<T> _equality;
    private State? _state;

    public SequenceTracker(IInterpolator<T> interpolator, IEqualityComparer<T>? equality = null)
    {
        _interpolator = interpolator;
        _equality = equality ?? EqualityComparer<T>.Default;
    }

    /// <summary>Whether another frame is needed (a step is delayed or running).</summary>
    public bool NeedsFrame { get; private set; }

    private State Start(int step, T from, IReadOnlyList<SequenceStep<T>> steps, long startedAt) =>
        new(step, from, steps[step].Target, steps[step].Transition, startedAt);

    private (float Progress, MotionStatus Status) Progress(State s, long nowMs) =>
        s.Transition.Progress(TimeSpan.FromMilliseconds(Math.Max(0, nowMs - s.StartedAtMs)), s.Transition.Duration);

    private T ValueAt(State s, float progress) => _interpolator.Interpolate(s.From, s.Target, s.Transition.Sample(progress));

    /// <summary>Starts the next step where this finished one ended (its absolute end), not at "now".</summary>
    private State HandOver(State s, IReadOnlyList<SequenceStep<T>> steps) =>
        Start(s.Step + 1, s.Target, steps, s.StartedAtMs + (long)s.Transition.FinishesAfter().TotalMilliseconds);

    public SequenceSample<T> Sample(T from, IReadOnlyList<SequenceStep<T>> steps, long nowMs, bool reduceMotion = false)
    {
        if (steps.Count == 0)
        {
            NeedsFrame = false;
            return new SequenceSample<T>(from, 0, MotionStatus.Idle);
        }
        var lastStep = steps.Count - 1;
        var last = steps[lastStep];
        _state ??= Start(0, from, steps, nowMs);

        if (reduceMotion)
        {
            if (_state.Step != lastStep || !_equality.Equals(_state.From, last.Target))
            {
                _state = Start(lastStep, last.Target, steps, nowMs);
            }
            NeedsFrame = false;
            return new SequenceSample<T>(last.Target, lastStep, MotionStatus.Finished);
        }

        var snapshot = _state;
        var (progress, status) = Progress(snapshot, nowMs);
        var retargeted = snapshot.Step > lastStep || !_equality.Equals(steps[snapshot.Step].Target, snapshot.Target);
        var handingOver = status == MotionStatus.Finished && snapshot.Step < lastStep;

        if (!retargeted && !handingOver)
        {
            var sample = new SequenceSample<T>(ValueAt(snapshot, progress), snapshot.Step, status);
            NeedsFrame = sample.IsActive;
            return sample;
        }

        // Only a boundary or a restart writes state. A restart begins the new sequence's first step from the value the old one had reached.
        var next = retargeted ? Start(0, ValueAt(snapshot, progress), steps, nowMs) : HandOver(snapshot, steps);
        T value;
        while (true)
        {
            var (p, st) = Progress(next, nowMs);
            if (st == MotionStatus.Finished && next.Step < lastStep)
            {
                next = HandOver(next, steps);
                continue;
            }
            value = ValueAt(next, p);
            status = st;
            break;
        }
        var result = new SequenceSample<T>(value, next.Step, status);
        _state = next;
        NeedsFrame = result.IsActive;
        return result;
    }
}
