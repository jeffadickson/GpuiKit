namespace GpuiKit.Core;

/// <summary>Motion durations and stack metrics for a toast stack (Sonner-style defaults). Port of <c>ToastMotion</c>.</summary>
public sealed record ToastMotion
{
    /// <summary>Time for a toast to become present (a deadline for the manager; a spring scale for layout).</summary>
    public TimeSpan Duration { get; init; } = TimeSpan.FromMilliseconds(400);

    /// <summary>How long an ending toast stays mounted before removal.</summary>
    public TimeSpan ExitDuration { get; init; } = TimeSpan.FromMilliseconds(200);

    public double CollapsedPeek { get; init; } = 14;

    public double ExpandedGap { get; init; } = 14;

    public double CollapsedScaleStep { get; init; } = 0.05;

    public int CollapsedVisible { get; init; } = 3;

    public static ToastMotion Sonner() => new();
}

/// <summary>The lifecycle phase of a toast.</summary>
public enum ToastTransitionStatus
{
    /// <summary>Just added; may run its enter transition.</summary>
    Starting,

    /// <summary>Fully present.</summary>
    Present,

    /// <summary>Closing; stays mounted until its exit transition completes.</summary>
    Ending,
}

/// <summary>Options applied when a toast enters a manager. <see cref="Timeout"/> null disables auto-hide.</summary>
public readonly record struct ToastOptions(TimeSpan? Timeout = null);

/// <summary>Changes produced by <see cref="ToastManager{TId, TValue}.Advance"/>.</summary>
public sealed record ToastAdvance<TId, TValue>(
    bool Changed,
    IReadOnlyList<TId> Presented,
    IReadOnlyList<TId> Ending,
    IReadOnlyList<(TId Id, TValue Value)> Removed);

/// <summary>
/// Ordered toast storage, lifecycle, auto-hide, limits and exit coordination. Port of <c>ToastManager</c> in <c>toast.rs</c>.
/// Time is an explicit monotonic millisecond tick (Rust passes <c>Instant</c>); this keeps the manager deterministic.
/// </summary>
public sealed class ToastManager<TId, TValue> where TId : notnull
{
    private sealed class Entry
    {
        public required TId Id;
        public required TValue Value;
        public ToastTransitionStatus Status;
        public TimeSpan? TimeoutRemaining;
        public TimeSpan TransitionElapsed;
        public long LastAdvanceMs;
    }

    private readonly List<Entry> _entries = new();
    private readonly TimeSpan _transitionDuration;
    private readonly TimeSpan _exitDuration;

    public ToastManager(ToastMotion motion)
    {
        _transitionDuration = motion.Duration;
        _exitDuration = motion.ExitDuration;
    }

    /// <summary>Mounted toasts, including ending ones.</summary>
    public int Count => _entries.Count;

    public bool IsEmpty => _entries.Count == 0;

    /// <summary>Mounted toasts in display order (oldest first).</summary>
    public IEnumerable<(TId Id, TValue Value, ToastTransitionStatus Status)> Items =>
        _entries.Select(e => (e.Id, e.Value, e.Status));

    /// <summary>The newest <paramref name="limit"/> active toasts plus every ending toast, in display order.</summary>
    public IEnumerable<(TId Id, TValue Value, ToastTransitionStatus Status)> Visible(int limit)
    {
        var first = Math.Max(0, _entries.Count(e => e.Status != ToastTransitionStatus.Ending) - limit);
        var activeIndex = 0;
        foreach (var e in _entries)
        {
            bool visible;
            if (e.Status == ToastTransitionStatus.Ending)
            {
                visible = true;
            }
            else
            {
                visible = activeIndex >= first;
                activeIndex++;
            }
            if (visible)
            {
                yield return (e.Id, e.Value, e.Status);
            }
        }
    }

    public bool TryGet(TId id, out TValue value)
    {
        var e = _entries.Find(x => EqualityComparer<TId>.Default.Equals(x.Id, id));
        value = e is null ? default! : e.Value;
        return e is not null;
    }

    /// <summary>Adds a newest toast, replacing any with the same id. Returns the replaced value, if any.</summary>
    public Option<TValue> Push(TId id, TValue value, ToastOptions options, long nowMs)
    {
        var replaced = Option<TValue>.None;
        var index = _entries.FindIndex(e => EqualityComparer<TId>.Default.Equals(e.Id, id));
        if (index >= 0)
        {
            replaced = Option.Some(_entries[index].Value);
            _entries.RemoveAt(index);
        }
        _entries.Add(new Entry
        {
            Id = id,
            Value = value,
            Status = ToastTransitionStatus.Starting,
            TimeoutRemaining = options.Timeout,
            TransitionElapsed = TimeSpan.Zero,
            LastAdvanceMs = nowMs,
        });
        return replaced;
    }

    /// <summary>Begins a toast's exit transition; returns whether state changed.</summary>
    public bool Dismiss(TId id, long nowMs)
    {
        var e = _entries.Find(x => EqualityComparer<TId>.Default.Equals(x.Id, id));
        if (e is null || e.Status == ToastTransitionStatus.Ending)
        {
            return false;
        }
        BeginEnding(e, nowMs);
        return true;
    }

    /// <summary>Begins the exit transition for every active toast; returns their ids.</summary>
    public IReadOnlyList<TId> DismissAll(long nowMs)
    {
        var changed = new List<TId>();
        foreach (var e in _entries)
        {
            if (e.Status != ToastTransitionStatus.Ending)
            {
                BeginEnding(e, nowMs);
                changed.Add(e.Id);
            }
        }
        return changed;
    }

    /// <summary>Advances lifecycle time; active timers pause while <paramref name="paused"/> is true.</summary>
    public ToastAdvance<TId, TValue> Advance(long nowMs, bool paused)
    {
        var ending = new List<TId>();
        var presented = new List<TId>();
        var changed = false;
        foreach (var e in _entries)
        {
            // saturating_duration_since: never negative.
            var delta = TimeSpan.FromMilliseconds(Math.Max(0, nowMs - e.LastAdvanceMs));
            e.LastAdvanceMs = nowMs;
            switch (e.Status)
            {
                case ToastTransitionStatus.Starting:
                    e.TransitionElapsed += delta;
                    if (e.TransitionElapsed >= _transitionDuration)
                    {
                        e.Status = ToastTransitionStatus.Present;
                        e.TransitionElapsed = TimeSpan.Zero;
                        presented.Add(e.Id);
                        changed = true;
                    }
                    break;
                case ToastTransitionStatus.Present when !paused:
                    if (e.TimeoutRemaining is { } remaining)
                    {
                        remaining = remaining > delta ? remaining - delta : TimeSpan.Zero;
                        e.TimeoutRemaining = remaining;
                        if (remaining == TimeSpan.Zero)
                        {
                            e.Status = ToastTransitionStatus.Ending;
                            e.TransitionElapsed = TimeSpan.Zero;
                            ending.Add(e.Id);
                            changed = true;
                        }
                    }
                    break;
                case ToastTransitionStatus.Ending:
                    e.TransitionElapsed += delta;
                    break;
            }
        }

        var removed = new List<(TId, TValue)>();
        for (var i = 0; i < _entries.Count;)
        {
            var e = _entries[i];
            if (e.Status == ToastTransitionStatus.Ending && e.TransitionElapsed >= _exitDuration)
            {
                _entries.RemoveAt(i);
                removed.Add((e.Id, e.Value));
                changed = true;
            }
            else
            {
                i++;
            }
        }
        return new ToastAdvance<TId, TValue>(changed, presented, ending, removed);
    }

    private static void BeginEnding(Entry e, long nowMs)
    {
        e.Status = ToastTransitionStatus.Ending;
        e.TransitionElapsed = TimeSpan.Zero;
        e.LastAdvanceMs = nowMs;
    }
}

/// <summary>Layout maths for a collapsed/expanded toast stack. Port of <c>stack_geometry</c>.</summary>
public static class ToastStackGeometry
{
    /// <summary>
    /// Returns (collapsedHeight, expandedHeight, per-toast (collapsedOffset, expandedOffset)). <paramref name="heights"/> are
    /// oldest first; the newest toast is in front. <paramref name="peek"/> is the visible strip per hidden layer.
    /// </summary>
    public static (double Collapsed, double Expanded, IReadOnlyList<(double Collapsed, double Expanded)> Offsets) Compute(
        IReadOnlyList<double> heights, double gap, double peek, bool anchoredBottom)
    {
        var count = heights.Count;
        var expandedHeight = heights.Sum() + gap * Math.Max(0, count - 1);
        var frontHeight = count > 0 ? heights[^1] : 0;
        var collapsedHeight = frontHeight + peek * Math.Max(0, count - 1);
        for (var i = 0; i < count; i++)
        {
            var rank = count - 1 - i;
            collapsedHeight = Math.Max(collapsedHeight, heights[i] + peek * rank);
        }

        var offsets = new List<(double, double)>(count);
        for (var i = 0; i < count; i++)
        {
            var rank = count - 1 - i;
            var newerHeight = 0.0;
            for (var j = i + 1; j < count; j++) newerHeight += heights[j];

            var expanded = anchoredBottom
                ? expandedHeight - newerHeight - gap * rank - heights[i]
                : newerHeight + gap * rank;
            var collapsed = anchoredBottom
                ? collapsedHeight - heights[i] - peek * rank
                : peek * rank;
            offsets.Add((collapsed, expanded));
        }
        return (collapsedHeight, expandedHeight, offsets);
    }
}
