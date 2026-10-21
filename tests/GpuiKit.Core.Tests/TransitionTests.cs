using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Ports of the #[gpui::test] fns in motion.rs that exercise value transitions and presence (status, negative delay, reversal,
// presence enter/exit/re-entry, reduced motion, completion). GPUI's frame clock becomes an explicit millisecond tick.
public class TransitionTests
{
    private static Transition Linear(int ms) => new Transition(TimeSpan.FromMilliseconds(ms)).Ease(t => t);

    private static ValueTransition<float> NewValue() => new(FloatInterpolator.Instance);

    [Fact]
    public void StatusTransitionReportsDelayRunningAndFinished()
    {
        var policy = new Transition(TimeSpan.FromMilliseconds(100)).Delay(TimeSpan.FromMilliseconds(20));
        var v = NewValue();
        long now = 0;
        v.Sample(0f, policy, now);                         // first target adopted
        Assert.Equal(MotionStatus.Delayed, v.Sample(1f, policy, now).Status);

        now += 20;
        Assert.Equal(MotionStatus.Running, v.Sample(1f, policy, now).Status);
        now += 100;
        Assert.Equal(MotionStatus.Finished, v.Sample(1f, policy, now).Status);
    }

    [Fact]
    public void NegativeDelaySamplesATargetChangeInsideItsInterval()
    {
        var policy = new Transition(TimeSpan.FromMilliseconds(100))
            .Delay(SignedDuration.Negative(TimeSpan.FromMilliseconds(25)))
            .Ease(t => t);
        var v = NewValue();
        v.Sample(0f, policy, 0);
        var sample = v.Sample(1f, policy, 0);
        Assert.Equal(MotionStatus.Running, sample.Status);
        Assert.Equal(0.25f, sample.Value);
    }

    [Fact]
    public void ADirectReversalShortensTheReturnTransition()
    {
        var policy = Linear(100);
        var v = NewValue();
        long now = 0;
        v.Sample(0f, policy, now);
        Assert.Equal(0f, v.Sample(1f, policy, now).Value);
        now += 50;
        Assert.Equal(0.5f, v.Sample(0f, policy, now).Value);
        now += 25;
        Assert.Equal(0.25f, v.Sample(0f, policy, now).Value);
    }

    [Fact]
    public void AZeroDurationTargetChangeIsImmediate()
    {
        var v = NewValue();
        var policy = new Transition(TimeSpan.Zero);
        v.Sample(0f, policy, 0);
        var s = v.Sample(5f, policy, 0);
        Assert.Equal(5f, s.Value);
        Assert.Equal(MotionStatus.Finished, s.Status);
        Assert.False(v.NeedsFrame);
    }

    [Fact]
    public void AChangedTargetTransitionsOverTime()
    {
        var policy = Linear(100);
        var v = NewValue();
        v.Sample(0f, policy, 0);
        Assert.Equal(0f, v.Sample(10f, policy, 0).Value);
        Assert.Equal(5f, v.Sample(10f, policy, 50).Value);
        Assert.Equal(10f, v.Sample(10f, policy, 100).Value);
    }

    [Fact]
    public void ACompletedTransitionStopsRequestingFrames()
    {
        var policy = Linear(100);
        var v = NewValue();
        v.Sample(0f, policy, 0);
        v.Sample(1f, policy, 0);
        Assert.True(v.NeedsFrame);
        v.Sample(1f, policy, 150);
        Assert.False(v.NeedsFrame);
    }

    [Fact]
    public void ReducedMotionAdoptsTheTargetWithoutRequestingAFrame()
    {
        var v = NewValue();
        var policy = Linear(100);
        v.Sample(0f, policy, 0);
        var s = v.Sample(1f, policy, 0, reduceMotion: true);
        Assert.Equal(1f, s.Value);
        Assert.Equal(MotionStatus.Finished, s.Status);
        Assert.False(v.NeedsFrame);
    }

    [Fact]
    public void DelayHoldsThePreviousValueBeforeInterpolation()
    {
        var policy = new Transition(TimeSpan.FromMilliseconds(100)).Delay(TimeSpan.FromMilliseconds(50)).Ease(t => t);
        var v = NewValue();
        v.Sample(0f, policy, 0);
        Assert.Equal(0f, v.Sample(1f, policy, 0).Value);
        Assert.Equal(0f, v.Sample(1f, policy, 40).Value);     // still in the delay
        Assert.Equal(0.5f, v.Sample(1f, policy, 100).Value);  // 50ms into the 100ms run
    }

    // ---- presence ----

    [Fact]
    public void PresenceEntersExitsAndOnlyUnmountsAfterExit()
    {
        var t = Linear(100);
        var p = new PresenceTracker();
        long now = 0;
        var entering = p.Sample(true, t, now);
        Assert.Equal(PresencePhase.Entering, entering.Phase);
        Assert.Equal(0f, entering.Progress);
        Assert.True(entering.ShouldRender);

        now += 100;
        var present = p.Sample(true, t, now);
        Assert.Equal(PresencePhase.Present, present.Phase);
        Assert.Equal(1f, present.Progress);

        var exiting = p.Sample(false, t, now);
        Assert.Equal(PresencePhase.Exiting, exiting.Phase);
        Assert.Equal(1f, exiting.Progress);
        Assert.True(exiting.ShouldRender);

        now += 100;
        var absent = p.Sample(false, t, now);
        Assert.Equal(PresencePhase.Absent, absent.Phase);
        Assert.Equal(0f, absent.Progress);
        Assert.False(absent.ShouldRender);
    }

    [Fact]
    public void PresenceReentryReversesFromTheExitSample()
    {
        var t = Linear(100);
        var p = new PresenceTracker();
        long now = 0;
        p.Sample(true, t, now);
        now += 100;
        p.Sample(true, t, now);
        p.Sample(false, t, now);
        now += 40;
        var reentering = p.Sample(true, t, now);
        Assert.Equal(PresencePhase.Entering, reentering.Phase);
        Assert.Equal(0.6f, reentering.Progress, 5);
    }

    [Fact]
    public void ReducedMotionResolvesPresenceWithoutAPendingFrame()
    {
        var p = new PresenceTracker();
        var s = p.Sample(true, Linear(100), 0, reduceMotion: true);
        Assert.Equal(PresencePhase.Present, s.Phase);
        Assert.False(p.NeedsFrame);
        Assert.Equal(PresencePhase.Absent, p.Sample(false, Linear(100), 0, reduceMotion: true).Phase);
    }

    // ---- Transition helpers ----

    [Theory]
    [InlineData(20, 100, false, 120)]   // positive delay: delay + duration
    [InlineData(25, 100, true, 75)]     // negative delay: duration - delay
    [InlineData(500, 100, true, 0)]     // saturating
    public void FinishesAfterMatchesDelaySign(int delayMs, int durationMs, bool negative, int expectedMs)
    {
        var t = new Transition(TimeSpan.FromMilliseconds(durationMs))
            .Delay(negative ? SignedDuration.Negative(TimeSpan.FromMilliseconds(delayMs)) : SignedDuration.Positive(TimeSpan.FromMilliseconds(delayMs)));
        Assert.Equal(TimeSpan.FromMilliseconds(expectedMs), t.FinishesAfter());
    }

    [Fact]
    public void DefaultEasingIsEaseOutCubic()
    {
        var t = new Transition(TimeSpan.FromMilliseconds(100));
        Assert.Equal(0f, t.Sample(0f));
        Assert.Equal(1f, t.Sample(1f));
        Assert.Equal(1f - MathF.Pow(0.5f, 3f), t.Sample(0.5f), 5);
    }
}
