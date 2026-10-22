using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Ports of the Sequence #[gpui::test]s in motion.rs with GPUI's clock replaced by an explicit millisecond tick.
public class SequenceTests
{
    private static Transition Linear(int ms) => new Transition(TimeSpan.FromMilliseconds(ms)).Ease(t => t);

    private static SequenceStep<float> Step(float target, Transition t) => new(target, t);

    /// <summary>Mirrors the Rust SequenceFixture: a view that re-samples one tracker with the CURRENT steps each "render".</summary>
    private sealed class Fixture
    {
        private readonly SequenceTracker<float> _tracker = new(FloatInterpolator.Instance);
        public List<SequenceStep<float>> Steps;
        public long Now;
        public List<SequenceSample<float>> Samples = new();
        public bool ReduceMotion;

        public Fixture(List<SequenceStep<float>> steps, bool reduceMotion = false)
        {
            Steps = steps;
            ReduceMotion = reduceMotion;
            Render();
        }

        public SequenceSample<float> Last => Samples[^1];

        public bool NeedsFrame => _tracker.NeedsFrame;

        public SequenceSample<float> Render()
        {
            Samples.Add(_tracker.Sample(0f, Steps, Now, ReduceMotion));
            return Last;
        }

        public SequenceSample<float> Advance(long ms)
        {
            Now += ms;
            return Render();
        }
    }

    private static void AssertSample(SequenceSample<float> sample, float value, int step, MotionStatus status)
    {
        Assert.Equal(value, sample.Value);
        Assert.Equal(step, sample.Step);
        Assert.Equal(status, sample.Status);
    }

    [Fact]
    public void SequenceStepsAdvanceInOrderAtTheirBoundaries()
    {
        var f = new Fixture(new() { Step(10f, Linear(100)), Step(20f, Linear(100).Delay(TimeSpan.FromMilliseconds(50))) });
        AssertSample(f.Last, 0f, 0, MotionStatus.Running);
        AssertSample(f.Advance(50), 5f, 0, MotionStatus.Running);

        AssertSample(f.Advance(50), 10f, 1, MotionStatus.Delayed);
        AssertSample(f.Advance(50), 10f, 1, MotionStatus.Running);
        AssertSample(f.Advance(50), 15f, 1, MotionStatus.Running);
        AssertSample(f.Advance(50), 20f, 1, MotionStatus.Finished);
    }

    [Fact]
    public void ASequenceStartsItsNextStepWhereThePreviousEndedNotAtTheFrame()
    {
        var f = new Fixture(new() { Step(10f, Linear(100)), Step(20f, Linear(100)) });
        f.Advance(50);
        AssertSample(f.Advance(125), 17.5f, 1, MotionStatus.Running);
    }

    [Fact]
    public void ZeroDurationStepsCompleteWithinTheFrameThatReachesThem()
    {
        var f = new Fixture(new() { Step(5f, Linear(0)), Step(6f, Linear(0)), Step(10f, Linear(100)) });
        AssertSample(f.Last, 6f, 2, MotionStatus.Running);
        AssertSample(f.Advance(50), 8f, 2, MotionStatus.Running);
    }

    [Fact]
    public void ASequenceReportsFinishedOnceAndThenStopsRequestingFrames()
    {
        var f = new Fixture(new() { Step(10f, Linear(100)), Step(20f, Linear(100)) });
        Assert.True(f.NeedsFrame);

        f.Advance(100);
        Assert.True(f.NeedsFrame);
        Assert.Equal(MotionStatus.Running, f.Last.Status);
        Assert.All(f.Samples, s => Assert.False(s.IsFinished));   // the first step's end must not read as the sequence finishing

        AssertSample(f.Advance(100), 20f, 1, MotionStatus.Finished);
        Assert.False(f.NeedsFrame);
        AssertSample(f.Advance(1000), 20f, 1, MotionStatus.Finished);
    }

    [Fact]
    public void ReducedMotionAdoptsASequencesLastTargetWithoutRequestingAFrame()
    {
        var f = new Fixture(new() { Step(10f, Linear(100)), Step(20f, Linear(100)) }, reduceMotion: true);
        AssertSample(f.Last, 20f, 1, MotionStatus.Finished);
        Assert.False(f.NeedsFrame);
    }

    [Fact]
    public void AChangedStepTargetRestartsTheSequenceFromTheSampledValue()
    {
        var f = new Fixture(new() { Step(10f, Linear(100)), Step(20f, Linear(100)) });
        f.Advance(150);
        AssertSample(f.Last, 15f, 1, MotionStatus.Running);

        f.Steps = new() { Step(10f, Linear(100)), Step(35f, Linear(100)) };
        AssertSample(f.Render(), 15f, 0, MotionStatus.Running);
        AssertSample(f.Advance(50), 12.5f, 0, MotionStatus.Running);
        AssertSample(f.Advance(100), 22.5f, 1, MotionStatus.Running);

        f.Steps = new() { Step(0f, Linear(100)) };
        AssertSample(f.Render(), 22.5f, 0, MotionStatus.Running);
        AssertSample(f.Advance(100), 0f, 0, MotionStatus.Finished);
    }

    [Fact]
    public void AChangeToAStepNotBeingPlayedDoesNotRestartTheSequence()
    {
        var f = new Fixture(new() { Step(10f, Linear(100)), Step(20f, Linear(100)) });
        f.Advance(50);
        f.Steps = new() { Step(10f, Linear(100)), Step(30f, Linear(100)) };
        AssertSample(f.Render(), 5f, 0, MotionStatus.Running);
        AssertSample(f.Advance(100), 20f, 1, MotionStatus.Running);   // 10 -> 30 over step 1: halfway = 20
    }

    [Fact]
    public void ASingleStepSequenceMatchesAPlainTransition()
    {
        var policy = new Transition(TimeSpan.FromMilliseconds(100)).Delay(TimeSpan.FromMilliseconds(20)).Ease(Easing.EaseInOut);
        var sequence = new SequenceTracker<float>(FloatInterpolator.Instance);
        var plain = new ValueTransition<float>(FloatInterpolator.Instance);
        long now = 0;
        plain.Sample(0f, policy, now);                                     // "plain" is armed at 0 before the sequence exists
        var steps = new List<SequenceStep<float>> { Step(10f, policy) };
        foreach (var ms in new long[] { 0, 10, 30, 70, 120 })
        {
            now += ms;
            var s = sequence.Sample(0f, steps, now);
            var p = plain.Sample(10f, policy, now);
            Assert.Equal(p.Value, s.Value);
            Assert.Equal(p.Status, s.Status);
            Assert.Equal(0, s.Step);
        }
    }

    [Fact]
    public void AnEmptySequenceIdlesAtItsStartingValue()
    {
        var f = new Fixture(new());
        AssertSample(f.Last, 0f, 0, MotionStatus.Idle);
        Assert.False(f.NeedsFrame);
    }
}
