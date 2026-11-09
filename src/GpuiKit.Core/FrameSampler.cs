namespace GpuiKit.Core;

// Port of the pure parts of crates/fps/src/sampler.rs. Rust `Instant` becomes a TimeSpan offset from an arbitrary origin (durations here are below a
// millisecond, so the millisecond ticks used elsewhere are too coarse). NOT ported: GPUI's FrameTimingCollector (the process-wide frame trace) and the
// sysinfo-based ResourceProbe; hosts feed events and readings in through Tick and ResourceHistory.Push.

/// <summary>One drawn frame.</summary>
public readonly record struct FrameSample(TimeSpan Draw, ulong Invalidations);

/// <summary>A frame's draw timing as reported by the host's frame trace.</summary>
public sealed record FrameTiming(long WindowId, ulong Invalidations, TimeSpan DrawStart, TimeSpan DrawEnd)
{
    public TimeSpan DrawDuration => DrawEnd - DrawStart;
}

/// <summary>An event from the frame trace: a draw, or a present (a frame handed to the display).</summary>
public abstract record FrameEvent
{
    private FrameEvent()
    {
    }

    public sealed record Draw(FrameTiming Timing) : FrameEvent;

    public sealed record Present(long WindowId, TimeSpan PresentEnd) : FrameEvent;
}

/// <summary>
/// Collects per-frame timings for one window: a rolling window of draw costs plus when frames were presented. Port of <c>FrameSampler</c>.
/// </summary>
public sealed class FrameSampler
{
    /// <summary>Frames presented longer ago than this stop contributing to the FPS readout.</summary>
    public static readonly TimeSpan FpsWindow = TimeSpan.FromSeconds(1);

    /// <summary>Frames dropped before any count: a window's first frames are cold (shaders, atlas, caches) and are not what the application costs.</summary>
    public const uint WarmupFrames = 8;

    private readonly long _windowId;
    private readonly LinkedList<FrameSample> _samples = new();
    private readonly LinkedList<TimeSpan> _presentTimes = new();
    private uint _warmup = WarmupFrames;
    private bool _drainedBacklog;
    private (TimeSpan Since, ulong Notifies)? _ownFramePending;

    public FrameSampler(long windowId, int capacity)
    {
        _windowId = windowId;
        Capacity = Math.Max(capacity, 1);
    }

    public int Capacity { get; private set; }

    /// <summary>The retained frames, oldest first.</summary>
    public IReadOnlyList<FrameSample> Samples => _samples.ToList();

    /// <summary>Test hook: a sampler past its warm-up, which is where every statistic is measured from.</summary>
    internal FrameSampler Warmed()
    {
        _warmup = 0;
        _drainedBacklog = true;
        return this;
    }

    /// <summary>
    /// Announces that the HUD itself is about to dirty the window, so the frame that answers is not counted as the application's. The notifies are counted
    /// rather than flagged: an occluded window accumulates one per tick, and the draw that finally answers carries all of them.
    /// </summary>
    public void ExpectOwnFrame(TimeSpan at) =>
        _ownFramePending = _ownFramePending is { } p ? (p.Since, p.Notifies + 1) : (at, 1UL);

    /// <summary>
    /// Ingests the events recorded since the previous call. The first call discards the backlog (history the HUD was not there for) by adding the
    /// backlog's draws to the warm-up.
    /// </summary>
    public void Tick(IEnumerable<FrameEvent> events, TimeSpan now)
    {
        var draws = new List<FrameTiming>();
        var presents = new List<TimeSpan>();
        foreach (var e in events)
        {
            switch (e)
            {
                case FrameEvent.Draw d:
                    draws.Add(d.Timing);
                    break;
                case FrameEvent.Present p when p.WindowId == _windowId:
                    presents.Add(p.PresentEnd);
                    break;
            }
        }
        if (!_drainedBacklog)
        {
            _drainedBacklog = true;
            var backlog = (uint)draws.Count(t => t.WindowId == _windowId);
            _warmup = _warmup > uint.MaxValue - backlog ? uint.MaxValue : _warmup + backlog;
        }
        IngestDraws(draws);
        IngestPresents(presents, now);
    }

    /// <summary>Starts over, as for a HUD shown again after a spell hidden: nothing retained, and the first frames back are cold.</summary>
    public void Reset()
    {
        _samples.Clear();
        _presentTimes.Clear();
        _warmup = WarmupFrames;
        _drainedBacklog = false;
        _ownFramePending = null;
    }

    public void SetCapacity(int capacity)
    {
        Capacity = Math.Max(capacity, 1);
        while (_samples.Count > Capacity)
        {
            _samples.RemoveFirst();
        }
    }

    /// <summary>
    /// Frames presented per second over the frames still inside <see cref="FpsWindow"/>. n frames span n-1 intervals, so the rate is derived from the
    /// elapsed span rather than the raw count; zero with fewer than two frames or no span.
    /// </summary>
    public float Fps()
    {
        if (_presentTimes.Count < 2)
        {
            return 0f;
        }
        var span = (float)(_presentTimes.Last!.Value - _presentTimes.First!.Value).TotalSeconds;
        if (span <= 0f)
        {
            return 0f;
        }
        return (_presentTimes.Count - 1) / span;
    }

    /// <summary>Mean time between consecutive presents; the reciprocal of <see cref="Fps"/>, zero when there is no rate.</summary>
    public TimeSpan PresentInterval()
    {
        var fps = Fps();
        return fps <= 0f ? TimeSpan.Zero : TimeSpan.FromSeconds(1f / fps);
    }

    /// <summary>Share of the retained frames that overran <paramref name="budget"/>, in 0..1.</summary>
    public float OverBudgetRatio(TimeSpan budget) =>
        _samples.Count == 0 ? 0f : _samples.Count(s => s.Draw > budget) / (float)_samples.Count;

    public TimeSpan MeanDraw() =>
        _samples.Count == 0 ? TimeSpan.Zero : new TimeSpan(_samples.Sum(s => s.Draw.Ticks) / _samples.Count);

    /// <summary>
    /// The draw time that <paramref name="percentile"/> (0.95 = the 95th) of the retained frames came in at or under. The nearest rank, not an
    /// interpolation, so every value shown is a frame that was really drawn.
    /// </summary>
    public TimeSpan PercentileDraw(float percentile)
    {
        if (_samples.Count == 0)
        {
            return TimeSpan.Zero;
        }
        var draws = _samples.Select(s => s.Draw).OrderBy(d => d).ToList();
        var last = draws.Count - 1;
        var rank = (int)MathF.Round(Math.Clamp(percentile, 0f, 1f) * last, MidpointRounding.AwayFromZero);
        return draws[Math.Min(rank, last)];
    }

    /// <summary>Mean number of invalidations coalesced into one retained frame; well above one means redraws are being thrown away.</summary>
    public float MeanInvalidations()
    {
        if (_samples.Count == 0)
        {
            return 0f;
        }
        ulong total = 0;
        foreach (var s in _samples) total += s.Invalidations;
        return total / (float)_samples.Count;
    }

    /// <summary>The slowest retained frame, used to scale the chart's y axis.</summary>
    public TimeSpan PeakDraw() => _samples.Count == 0 ? TimeSpan.Zero : _samples.Max(s => s.Draw);

    internal void IngestDraws(IEnumerable<FrameTiming> timings)
    {
        foreach (var timing in timings)
        {
            if (timing.WindowId != _windowId)
            {
                continue;
            }

            if (_ownFramePending is { } pending && timing.DrawStart >= pending.Since)
            {
                // The first draw after the clock fired answers it; carrying nothing but the clock's notifies it is the HUD's frame.
                _ownFramePending = null;
                if (timing.Invalidations <= pending.Notifies)
                {
                    continue;
                }
            }

            if (_warmup > 0)
            {
                _warmup--;
                continue;
            }

            if (_samples.Count == Capacity)
            {
                _samples.RemoveFirst();
            }
            _samples.AddLast(new FrameSample(timing.DrawDuration, timing.Invalidations));
        }
    }

    /// <summary>Records when frames were presented (their own times, not the read time) and forgets those older than <see cref="FpsWindow"/> as of <paramref name="now"/>.</summary>
    internal void IngestPresents(IEnumerable<TimeSpan> presented, TimeSpan now)
    {
        foreach (var p in presented) _presentTimes.AddLast(p);
        while (_presentTimes.First is { } oldest)
        {
            // Rust's Instant::duration_since saturates at zero.
            if (Max0(now - oldest.Value) > FpsWindow)
            {
                _presentTimes.RemoveFirst();
            }
            else
            {
                break;
            }
        }
    }

    private static TimeSpan Max0(TimeSpan t) => t < TimeSpan.Zero ? TimeSpan.Zero : t;
}

/// <summary>One reading of the resource usage shown beside the frame numbers.</summary>
public readonly record struct ResourceSample(float CpuPercent, ulong MemoryBytes, float? GpuPercent)
{
    /// <summary>CPU is on the <c>top</c> scale: 100 is one saturated logical core, deliberately not divided by the core count.</summary>
    public static ResourceSample Of(float cpu, ulong memory, float? gpu = null) => new(cpu, memory, gpu);
}

/// <summary>Averages the resource readings taken inside a trailing window, so coarse samples do not jump between readings. Port of <c>ResourceHistory</c>.</summary>
public sealed class ResourceHistory
{
    private readonly LinkedList<(TimeSpan At, ResourceSample Sample)> _samples = new();
    private readonly TimeSpan _window;

    public ResourceHistory(TimeSpan window) => _window = window;

    public void Push(ResourceSample sample, TimeSpan now)
    {
        _samples.AddLast((now, sample));
        while (_samples.First is { } first)
        {
            var age = now - first.Value.At;
            if (age < TimeSpan.Zero) age = TimeSpan.Zero;
            if (age > _window)
            {
                _samples.RemoveFirst();
            }
            else
            {
                break;
            }
        }
    }

    /// <summary>
    /// The mean of the retained readings, or null before the first. The GPU share is averaged over the readings that carried one, so a momentary gap does
    /// not read as a dip to zero. Memory is summed wide so a fast cadence cannot overflow.
    /// </summary>
    public ResourceSample? Mean()
    {
        if (_samples.Count == 0)
        {
            return null;
        }
        var count = _samples.Count;
        var cpu = _samples.Sum(s => s.Sample.CpuPercent) / count;
        var memory = _samples.Aggregate(UInt128.Zero, (acc, s) => acc + s.Sample.MemoryBytes) / (UInt128)(uint)count;

        float gpuTotal = 0f;
        var readings = 0;
        foreach (var s in _samples)
        {
            if (s.Sample.GpuPercent is { } g)
            {
                gpuTotal += g;
                readings++;
            }
        }
        return new ResourceSample(cpu, (ulong)memory, readings > 0 ? gpuTotal / readings : null);
    }
}
