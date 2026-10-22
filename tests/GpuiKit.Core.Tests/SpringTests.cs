using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Ports of the Spring tests in motion.rs. The two pure #[test]s (parameter validation, epsilon) are exact. The #[gpui::test]s are ported as
// qualitative assertions only, because the integrator here is an independent analytic one (see Spring docs), not GPUI's SpringConfig.
public class SpringTests
{
    private static Spring S(int ms) => new(TimeSpan.FromMilliseconds(ms));

    [Fact]
    public void SpringRejectsNonFiniteOrNegativePhysicalParameters()
    {
        var spring = S(300);
        Assert.Null(spring.TryWithDamping(float.NaN));
        Assert.Null(spring.TryWithDamping(-0.1f));
        Assert.Null(spring.TryWithEpsilon(float.PositiveInfinity));
        Assert.Null(spring.TryWithEpsilon(-0.1f));
        Assert.Equal(SpringError.InvalidDamping, Assert.Throws<SpringException>(() => spring.WithDamping(-1f)).Error);
        Assert.Equal(SpringError.InvalidEpsilon, Assert.Throws<SpringException>(() => spring.WithEpsilon(0f)).Error);
    }

    [Fact]
    public void SpringReportsItsUnitSpecificSettlingTolerance()
    {
        var normalized = S(180);
        var pixels = S(180).WithEpsilon(0.1f);
        Assert.True(normalized.Epsilon < 0.01f);
        Assert.Equal(0.1f, pixels.Epsilon);
    }

    [Fact]
    public void ASpringAdoptsItsFirstTargetImmediately()
    {
        var v = new SpringValue();
        Assert.Equal(0f, v.Sample(0f, S(300), 0));
    }

    [Fact]
    public void ASpringTravelsTowardItsTargetOverTime()
    {
        var spring = S(300);
        var v = new SpringValue();
        v.Sample(0f, spring, 0);
        Assert.Equal(0f, v.Sample(1f, spring, 0));
        var early = v.Sample(1f, spring, 50);
        var late = v.Sample(1f, spring, 100);
        Assert.True(0f < early && early < late && late < 1f, $"expected monotonic approach, got {early} then {late}");
    }

    [Fact]
    public void AReversedSpringKeepsItsMomentumBeforeTurningAround()
    {
        var spring = S(300);
        var v = new SpringValue();
        v.Sample(0f, spring, 0);
        v.Sample(1f, spring, 0);
        var reversedAt = v.Sample(1f, spring, 100);

        // Retarget mid-flight: a duration transition restarts its easing and moves away at once; a spring carries its velocity.
        Assert.Equal(reversedAt, v.Sample(0f, spring, 100));
        var next = v.Sample(0f, spring, 116);
        Assert.True(next > reversedAt, $"expected the spring to carry its velocity past {reversedAt}, got {next}");

        Assert.Equal(0f, v.Sample(0f, spring, 1116));
    }

    [Fact]
    public void ABouncySpringOvershootsItsTarget()
    {
        var spring = S(350).WithDamping(0.7f);
        var v = new SpringValue();
        v.Sample(0f, spring, 0);
        var peak = v.Sample(1f, spring, 0);
        long now = 0;
        for (var i = 0; i < 30; i++)
        {
            now += 16;
            peak = Math.Max(peak, v.Sample(1f, spring, now));
        }
        Assert.True(peak > 1f, $"expected an overshoot past 1.0, got {peak}");
    }

    [Fact]
    public void ASettledSpringStopsRequestingFrames()
    {
        var spring = S(300);
        var v = new SpringValue();
        v.Sample(0f, spring, 0);
        v.Sample(1f, spring, 0);
        Assert.True(v.NeedsFrame);

        Assert.Equal(1f, v.Sample(1f, spring, 2000));
        Assert.False(v.NeedsFrame);
        v.Sample(1f, spring, 2016);
        Assert.False(v.NeedsFrame);
    }

    [Fact]
    public void ASpringThatIsNotTravellingAdoptsItsTargetOnTheSpot()
    {
        var travelling = S(300);
        var v = new SpringValue();
        v.Sample(0f, travelling.WithTravel(false), 0);

        Assert.Equal(1f, v.Sample(1f, travelling.WithTravel(false), 0));
        Assert.False(v.NeedsFrame);
        Assert.Equal(5f, v.Sample(5f, travelling.WithTravel(false), 100));

        // Travel resumes from the value the suspension left behind.
        Assert.Equal(5f, v.Sample(6f, travelling, 100));
        var next = v.Sample(6f, travelling, 150);
        Assert.True(5f < next && next < 6f, $"expected travel to resume from 5.0, got {next}");
    }

    [Fact]
    public void AZeroResponseSpringResolvesInsteadOfDividingByItsPeriod()
    {
        var v = new SpringValue();
        v.Sample(0f, new Spring(TimeSpan.Zero), 0);
        Assert.Equal(1f, v.Sample(1f, new Spring(TimeSpan.Zero), 0));
        Assert.False(v.NeedsFrame);
    }

    [Fact]
    public void ReducedMotionAdoptsTheSpringTargetWithoutRequestingAFrame()
    {
        var spring = S(350).WithDamping(0.7f);
        var v = new SpringValue();
        v.Sample(0f, spring, 0, reduceMotion: true);
        Assert.Equal(1f, v.Sample(1f, spring, 0, reduceMotion: true));
        Assert.False(v.NeedsFrame);
    }

    // ---- Extra: properties of the analytic integrator itself ----

    [Theory]
    [InlineData(0.5f)]
    [InlineData(1.0f)]
    [InlineData(2.5f)]
    public void SteppingConvergesToTheTargetForEveryDampingRegime(float damping)
    {
        var spring = S(300).WithDamping(damping);
        var state = new SpringState(0f, 0f);
        for (var i = 0; i < 600; i++)
        {
            state = spring.Step(state, 1f, 0.016f);
        }
        Assert.True(spring.IsSettled(state, 1f), $"damping {damping}: {state}");
    }

    [Fact]
    public void StepIsTimeSliceInvariant()
    {
        // Exact analytic stepping: one 100ms step equals ten 10ms steps (up to float rounding).
        var spring = S(300).WithDamping(0.6f);
        var one = spring.Step(new SpringState(0f, 0f), 1f, 0.1f);
        var many = new SpringState(0f, 0f);
        for (var i = 0; i < 10; i++) many = spring.Step(many, 1f, 0.01f);
        Assert.Equal(one.Position, many.Position, 3);
        Assert.Equal(one.Velocity, many.Velocity, 3);
    }

    [Fact]
    public void ZeroTimeLeavesTheStateAndAtRestStaysAtRest()
    {
        var spring = S(300);
        var state = new SpringState(0.3f, 0.2f);
        Assert.Equal(state, spring.Step(state, 1f, 0f));
        Assert.Equal(new SpringState(1f, 0f), spring.Step(new SpringState(1f, 0f), 1f, 5f));
    }

    [Fact]
    public void UndampedSpringKeepsOscillating()
    {
        var spring = S(300).WithDamping(0f);
        var state = new SpringState(0f, 0f);
        var crossings = 0;
        var previous = -1f;
        for (var i = 0; i < 300; i++)
        {
            state = spring.Step(state, 1f, 0.01f);
            if (previous < 1f && state.Position >= 1f) crossings++;
            previous = state.Position;
        }
        Assert.True(crossings >= 5, $"expected sustained oscillation, got {crossings} upward crossings");
        Assert.False(spring.IsSettled(state, 1f));
    }
}
