using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// One-to-one with the #[test] fns in crates/fps/src/sampler.rs (23), plus extras for Tick, which the Rust tests cannot reach (it needs GPUI's collector).
// `Instant::now()` becomes an arbitrary TimeSpan origin; `f32::EPSILON` is spelled out because C# float.Epsilon is the smallest denormal.
public class FrameSamplerTests
{
    private const float F32Epsilon = 1.1920929E-07f;
    private static readonly TimeSpan Origin = TimeSpan.FromSeconds(100);

    private static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms);

    private static FrameSampler WarmedSampler(long windowId, int capacity) => new FrameSampler(windowId, capacity).Warmed();

    private static FrameTiming Coalesced(long windowId, TimeSpan draw, ulong invalidations) =>
        new(windowId, invalidations, Origin, Origin + draw);

    private static FrameTiming Timing(long windowId, TimeSpan draw) => Coalesced(windowId, draw, 1);

    private static FrameTiming FrameAt(long windowId, TimeSpan start, TimeSpan draw, ulong invalidations) =>
        new(windowId, invalidations, start, start + draw);

    private static FrameSampler SamplerOf(IEnumerable<long> draws)
    {
        var sampler = WarmedSampler(1, 256);
        foreach (var millis in draws)
        {
            sampler.IngestDraws(new[] { Timing(1, Ms(millis)) });
        }
        return sampler;
    }

    [Fact]
    public void TheFrameAnsweringTheHudsOwnClockIsNotASample()
    {
        var sampler = WarmedSampler(1, 8);
        var tick = Origin;

        sampler.ExpectOwnFrame(tick);
        sampler.IngestDraws(new[] { FrameAt(1, tick + Ms(1), Ms(12), 1) });   // only the clock's notify was pending: this draw is the HUD's
        Assert.Empty(sampler.Samples);

        sampler.IngestDraws(new[] { FrameAt(1, tick + Ms(200), Ms(5), 1) });  // the frames after it are the application's again
        Assert.Equal(Ms(5), sampler.MeanDraw());
    }

    [Fact]
    public void AFrameTheApplicationAlsoAskedForStaysASample()
    {
        var sampler = WarmedSampler(1, 8);
        var tick = Origin;

        sampler.ExpectOwnFrame(tick);
        sampler.IngestDraws(new[] { FrameAt(1, tick + Ms(1), Ms(12), 2) });   // coalesced with an application invalidation: the work was wanted
        Assert.Equal(Ms(12), sampler.MeanDraw());

        sampler.IngestDraws(new[] { FrameAt(1, tick + Ms(300), Ms(6), 1) });  // and it consumed the announcement: the next lone frame is not the HUD's
        Assert.Equal(2, sampler.Samples.Count);
    }

    [Fact]
    public void SeveralUnansweredTicksAreStillOneFrameOfTheHuds()
    {
        var sampler = WarmedSampler(1, 8);
        var tick = Origin;

        // An occluded window is not drawn, so the clock's notifies pile up in the frame that is finally drawn when it comes back.
        sampler.ExpectOwnFrame(tick);
        sampler.ExpectOwnFrame(tick + Ms(500));
        sampler.ExpectOwnFrame(tick + Ms(1000));
        sampler.IngestDraws(new[] { FrameAt(1, tick + Ms(1100), Ms(30), 3) });
        Assert.Empty(sampler.Samples);

        // One more invalidation than the clock accounts for is the application's, and the frame is sampled.
        sampler.ExpectOwnFrame(tick + Ms(1500));
        sampler.ExpectOwnFrame(tick + Ms(2000));
        sampler.IngestDraws(new[] { FrameAt(1, tick + Ms(2100), Ms(9), 3) });
        Assert.Equal(Ms(9), sampler.MeanDraw());
    }

    [Fact]
    public void AFrameDrawnBeforeTheClockFiredIsTheApplications()
    {
        var sampler = WarmedSampler(1, 8);
        var tick = Origin;

        sampler.ExpectOwnFrame(tick);
        sampler.IngestDraws(new[] { FrameAt(1, tick - Ms(5), Ms(7), 1) });    // drawn before the clock fired; the announcement waits for the draw that answers it
        Assert.Single(sampler.Samples);

        sampler.IngestDraws(new[] { FrameAt(1, tick + Ms(1), Ms(12), 1) });
        Assert.Single(sampler.Samples);                                        // the clock's own frame was sampled
        Assert.Equal(Ms(7), sampler.MeanDraw());
    }

    [Fact]
    public void AResetSamplerKeepsNothingAndWarmsUpAgain()
    {
        var sampler = WarmedSampler(1, 8);
        sampler.IngestDraws(new[] { Timing(1, Ms(5)) });
        sampler.IngestPresents(new[] { Origin }, Origin);
        Assert.Single(sampler.Samples);

        sampler.Reset();
        Assert.Empty(sampler.Samples);
        Assert.Equal(0f, sampler.Fps());
        Assert.Equal(8, sampler.Capacity);

        sampler.IngestDraws(new[] { Timing(1, Ms(5)) });                       // the first frames after coming back are warm-up again
        Assert.Empty(sampler.Samples);
    }

    [Fact]
    public void IgnoresFramesFromOtherWindows()
    {
        var sampler = WarmedSampler(1, 8);
        sampler.IngestDraws(new[] { Timing(1, Ms(8)), Timing(2, Ms(40)), Timing(1, Ms(9)) });

        Assert.Equal(2, sampler.Samples.Count);
        Assert.Equal(Ms(9), sampler.PeakDraw());
    }

    [Fact]
    public void DropsOldestSamplesBeyondCapacity()
    {
        var sampler = WarmedSampler(1, 2);
        foreach (var millis in new[] { 5, 6, 7 })
        {
            sampler.IngestDraws(new[] { Timing(1, Ms(millis)) });
        }
        Assert.Equal(new[] { Ms(6), Ms(7) }, sampler.Samples.Select(s => s.Draw));
    }

    private static float MeasureFps(long count, TimeSpan interval)
    {
        var sampler = WarmedSampler(1, 256);
        for (long frame = 0; frame < count; frame++)
        {
            var presented = Origin + interval * frame;
            sampler.IngestPresents(new[] { presented }, presented);
        }
        return sampler.Fps();
    }

    [Fact]
    public void TheColdStartNeverReachesTheReadings()
    {
        var sampler = new FrameSampler(1, 256);
        var budget = TimeSpan.FromTicks(166_670);   // 16_667 us

        // What a window costs before any cache is warm, followed by what it costs to run. Ingested straight, without the drain Tick does.
        sampler.IngestDraws(new[] { Timing(1, Ms(100)) });
        for (var i = 1; i < FrameSampler.WarmupFrames; i++)
        {
            sampler.IngestDraws(new[] { Timing(1, Ms(40)) });
        }
        for (var i = 0; i < 20; i++)
        {
            sampler.IngestDraws(new[] { Timing(1, Ms(5)) });
        }

        Assert.Equal(Ms(5), sampler.MeanDraw());
        Assert.Equal(Ms(5), sampler.PercentileDraw(0.95f));
        Assert.Equal(0f, sampler.OverBudgetRatio(budget));   // a window that opened is not a window that is dropping frames
    }

    [Fact]
    public void FpsIsTakenFromWhenFramesWerePresentedNotWhenTheyWereRead()
    {
        var sampler = WarmedSampler(1, 256);
        var start = Origin;
        var interval = Ms(10);

        // A whole batch of presents read at once, long after the first: stamped with the read time, 61 frames would collapse onto one instant and report
        // no rate; stamped with their own times they cover 600ms => 100 fps.
        var presents = Enumerable.Range(0, 61).Select(f => start + interval * f).ToList();
        var readAt = start + Ms(600);
        sampler.IngestPresents(presents, readAt);
        Assert.True(MathF.Abs(sampler.Fps() - 100f) < 0.5f, sampler.Fps().ToString());
        Assert.True(MathF.Abs((float)sampler.PresentInterval().TotalSeconds * 1000f - 10f) < 0.1f, sampler.PresentInterval().ToString());

        // Read again a second later with nothing new: everything has aged out of the window, and the honest rate is zero.
        sampler.IngestPresents(Array.Empty<TimeSpan>(), readAt + Ms(1100));
        Assert.Equal(0f, sampler.Fps());
        Assert.Equal(TimeSpan.Zero, sampler.PresentInterval());
    }

    [Fact]
    public void FpsIsFramesDividedByTheSpanTheyCover()
    {
        // The rate is (n - 1) / span, not n / span: n frames delimit n - 1 intervals. 11 frames 10ms apart cover 100ms => 10 intervals => 100 fps.
        Assert.True(MathF.Abs(MeasureFps(11, Ms(10)) - 100f) < 0.5f);
        Assert.True(MathF.Abs(MeasureFps(101, Ms(1)) - 1000f) < 5f);   // the same span sampled more finely reports the same rate
    }

    [Fact]
    public void FpsMatchesTheCommonRefreshRates()
    {
        foreach (var (intervalMicros, expected) in new (long, float)[] { (16_667, 60f), (8_333, 120f), (33_333, 30f), (6_944, 144f) })
        {
            var interval = TimeSpan.FromTicks(intervalMicros * 10);   // 1 us = 10 ticks
            var count = 1_000_000 / intervalMicros;                   // a full second of frames at that interval
            var measured = MeasureFps(count, interval);
            Assert.True(MathF.Abs(measured - expected) < 1f, $"{intervalMicros}us frames measured {measured}, expected {expected}");
        }
    }

    [Fact]
    public void FpsNeedsTwoFramesToHaveARateAtAll()
    {
        Assert.Equal(0f, MeasureFps(0, Ms(10)));   // a single frame delimits no interval, so the honest answer is zero rather than a guess
        Assert.Equal(0f, MeasureFps(1, Ms(10)));
        Assert.True(MeasureFps(2, Ms(10)) > 0f);
    }

    // ---- resource_history ----

    [Fact]
    public void ResourceReadingsAverageOverTheWindow()
    {
        var history = new ResourceHistory(TimeSpan.FromSeconds(3));
        var start = Origin;

        // Four readings a second apart, all inside a three second window: the oldest is exactly the window's age, and the window is inclusive of it.
        foreach (var (second, cpu) in new[] { (0, 400f), (1, 100f), (2, 200f), (3, 300f) })
        {
            history.Push(ResourceSample.Of(cpu, 100UL * 1024 * 1024, cpu / 10f), start + TimeSpan.FromSeconds(second));
        }

        var mean = history.Mean()!.Value;
        Assert.True(MathF.Abs(mean.CpuPercent - 250f) < 0.01f);
        Assert.True(MathF.Abs(mean.GpuPercent!.Value - 25f) < 0.01f);
        Assert.Equal(100UL * 1024 * 1024, mean.MemoryBytes);

        // A fifth a second later pushes the first out, so the reading that was four times the others stops weighing on the mean.
        history.Push(ResourceSample.Of(100f, 100UL * 1024 * 1024, 10f), start + TimeSpan.FromSeconds(4));
        Assert.True(MathF.Abs(history.Mean()!.Value.CpuPercent - 175f) < 0.01f);
    }

    [Fact]
    public void AveragingDoesNotCapTheCpuReading()
    {
        var history = new ResourceHistory(TimeSpan.FromSeconds(3));
        history.Push(ResourceSample.Of(150f, 0), Origin);
        history.Push(ResourceSample.Of(250f, 0), Origin);
        Assert.True(MathF.Abs(history.Mean()!.Value.CpuPercent - 200f) < 0.01f);   // a process holding two cores busy reads 200
    }

    [Fact]
    public void AGapInTheGpuCounterDoesNotReadAsADip()
    {
        var history = new ResourceHistory(TimeSpan.FromSeconds(3));
        history.Push(ResourceSample.Of(0f, 0, 60f), Origin);
        history.Push(ResourceSample.Of(0f, 0), Origin);     // missed the counter: averaging it in as a zero would report 40%
        history.Push(ResourceSample.Of(0f, 0, 60f), Origin);
        Assert.Equal(60f, history.Mean()!.Value.GpuPercent);
    }

    [Fact]
    public void APlatformWithNoGpuCounterStaysWithoutOne()
    {
        var history = new ResourceHistory(TimeSpan.FromSeconds(3));
        Assert.Null(history.Mean());                         // nothing has been sampled yet
        history.Push(ResourceSample.Of(12f, 0), Origin);
        Assert.Null(history.Mean()!.Value.GpuPercent);
    }

    [Fact]
    public void SimultaneousFramesDoNotDivideByZero()
    {
        var sampler = WarmedSampler(1, 64);
        sampler.IngestPresents(new[] { Origin, Origin, Origin }, Origin);   // three presents on one instant span nothing
        Assert.Equal(0f, sampler.Fps());
    }

    [Fact]
    public void ThePercentileIsTheFrameAtTheNearestRank()
    {
        // Twenty frames, so the 95th percentile is rank 0.95 * 19 = 18.05, which rounds to the second slowest.
        var sampler = SamplerOf(Enumerable.Range(1, 20).Reverse().Select(i => (long)i));
        Assert.Equal(Ms(19), sampler.PercentileDraw(0.95f));
        Assert.Equal(Ms(20), sampler.PercentileDraw(1f));
        Assert.Equal(Ms(1), sampler.PercentileDraw(0f));
    }

    [Fact]
    public void ThePercentileSeparatesAStutterTheMeanAbsorbs()
    {
        // Eighteen quick frames and two twenty times as long: the mean stays inside a 60Hz budget while the tail is well past it.
        var draws = Enumerable.Repeat(4L, 18).Concat(new[] { 80L, 80L });
        var sampler = SamplerOf(draws);
        Assert.True(sampler.MeanDraw() < Ms(12));
        Assert.Equal(Ms(80), sampler.PercentileDraw(0.95f));
    }

    [Fact]
    public void OneSlowFrameInTwentyDoesNotMoveThePercentile()
    {
        // A single frame is the top 5% of twenty, so it stays out of the 95th. The peak still shows it.
        var sampler = SamplerOf(Enumerable.Repeat(4L, 19).Concat(new[] { 80L }));
        Assert.Equal(Ms(4), sampler.PercentileDraw(0.95f));
        Assert.Equal(Ms(80), sampler.PeakDraw());
    }

    [Fact]
    public void AnEmptySamplerHasNoPercentileRatherThanAGuess()
    {
        var sampler = WarmedSampler(1, 8);
        Assert.Equal(TimeSpan.Zero, sampler.PercentileDraw(0.95f));
        Assert.Equal(0f, sampler.MeanInvalidations());
    }

    [Fact]
    public void InvalidationsAverageOverTheRetainedFrames()
    {
        var sampler = WarmedSampler(1, 8);
        foreach (var invalidations in new ulong[] { 1, 3, 1 })   // a window asked to redraw five times for every three frames it drew
        {
            sampler.IngestDraws(new[] { Coalesced(1, Ms(4), invalidations) });
        }
        Assert.True(MathF.Abs(sampler.MeanInvalidations() - 5f / 3f) < F32Epsilon);
    }

    [Fact]
    public void FramesOutsideTheRollingWindowStopCounting()
    {
        var sampler = WarmedSampler(1, 64);
        var start = Origin;

        for (var frame = 0; frame < 10; frame++)
        {
            var presented = start + Ms(frame * 10);
            sampler.IngestDraws(new[] { Timing(1, Ms(4)) });
            sampler.IngestPresents(new[] { presented }, presented);
        }
        Assert.True(sampler.Fps() > 0f);

        // Two seconds later the window has gone idle: every retained frame is older than the rolling window, so the rate collapses to zero.
        sampler.IngestPresents(Array.Empty<TimeSpan>(), start + TimeSpan.FromSeconds(2));
        Assert.Equal(0f, sampler.Fps());
        Assert.Equal(10, sampler.Samples.Count);   // the chart history survives so the last known shape stays on screen
    }

    // ---- Extra: Tick, which Rust only reaches through GPUI's collector ----

    [Fact]
    public void ExtraTickDiscardsTheBacklogAsExtraWarmupOnTheFirstCallOnly()
    {
        var sampler = new FrameSampler(1, 64);
        var backlog = Enumerable.Range(0, 5).Select(_ => (FrameEvent)new FrameEvent.Draw(Timing(1, Ms(50)))).ToList();
        backlog.Add(new FrameEvent.Draw(Timing(2, Ms(50))));   // another window's frame does not lengthen our warm-up
        sampler.Tick(backlog, Origin);
        Assert.Empty(sampler.Samples);

        // 8 + 5 = 13 frames to skip; 5 were consumed by the backlog itself, so 8 more are warm-up.
        sampler.Tick(Enumerable.Range(0, 10).Select(_ => (FrameEvent)new FrameEvent.Draw(Timing(1, Ms(5)))), Origin);
        Assert.Equal(2, sampler.Samples.Count);
        sampler.Tick(new[] { (FrameEvent)new FrameEvent.Draw(Timing(1, Ms(5))) }, Origin);
        Assert.Equal(3, sampler.Samples.Count);                // no second backlog drain
    }

    [Fact]
    public void ExtraTickKeepsOnlyThisWindowsPresents()
    {
        var sampler = new FrameSampler(1, 8).Warmed();
        var events = new List<FrameEvent>();
        for (var i = 0; i <= 10; i++)
        {
            events.Add(new FrameEvent.Present(1, Origin + Ms(i * 10)));
            events.Add(new FrameEvent.Present(2, Origin + Ms(i * 1)));
        }
        sampler.Tick(events, Origin + Ms(100));
        Assert.True(MathF.Abs(sampler.Fps() - 100f) < 0.5f);
    }

    [Fact]
    public void ExtraShrinkingTheCapacityDropsTheOldestAndClampsToOne()
    {
        var sampler = SamplerOf(new long[] { 1, 2, 3, 4 });
        sampler.SetCapacity(2);
        Assert.Equal(new[] { Ms(3), Ms(4) }, sampler.Samples.Select(s => s.Draw));
        sampler.SetCapacity(0);
        Assert.Equal(1, sampler.Capacity);
        Assert.Single(sampler.Samples);
    }

    [Fact]
    public void ExtraOverBudgetRatioCountsStrictlyOverTheBudget()
    {
        var sampler = SamplerOf(new long[] { 10, 16, 17, 40 });
        Assert.Equal(0.5f, sampler.OverBudgetRatio(Ms(16)));   // 16 is not over 16
        Assert.Equal(0f, WarmedSampler(1, 4).OverBudgetRatio(Ms(16)));
    }
}
