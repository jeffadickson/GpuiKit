using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Ports of the pure #[test] fns in motion.rs (the easing/timing/keyframe/discrete/stagger ones), motion/easing.rs (error_tests)
// and animation.rs (cubic_bezier_*). The gpui::test transition/spring/presence/sequence tests need GPUI's frame clock and the Spring
// integrator and are NOT ported.
public class MotionTests
{
    [Theory]
    [InlineData("Ease", 0.2f, 0.295f)]
    [InlineData("Ease", 0.5f, 0.802f)]
    [InlineData("Ease", 0.8f, 0.976f)]
    [InlineData("EaseIn", 0.2f, 0.062f)]
    [InlineData("EaseIn", 0.5f, 0.315f)]
    [InlineData("EaseIn", 0.8f, 0.692f)]
    [InlineData("EaseOut", 0.2f, 0.308f)]
    [InlineData("EaseOut", 0.5f, 0.685f)]
    [InlineData("EaseOut", 0.8f, 0.938f)]
    [InlineData("EaseInOut", 0.2f, 0.082f)]
    [InlineData("EaseInOut", 0.5f, 0.5f)]
    [InlineData("EaseInOut", 0.8f, 0.918f)]
    public void CssKeywordEasingMatchesPublishedReferenceSamples(string name, float progress, float expected)
    {
        var easing = name switch
        {
            "Ease" => Easing.Ease,
            "EaseIn" => Easing.EaseIn,
            "EaseOut" => Easing.EaseOut,
            _ => Easing.EaseInOut,
        };
        Assert.True(Math.Abs(easing.Sample(progress) - expected) < 0.002f, $"{name}({progress}) = {easing.Sample(progress)}, expected {expected}");
    }

    [Fact]
    public void CubicBezierEasingKeepsAnticipationAndOvershoot()
    {
        var anticipate = Easing.CubicBezier(1.0f, -0.4f, 0.35f, 0.95f);
        var overshoot = Easing.CubicBezier(0.175f, 0.885f, 0.32f, 1.275f);
        Assert.True(anticipate.Sample(0.2f) < 0f);
        Assert.True(overshoot.Sample(0.8f) > 1f);
        foreach (var e in new[] { anticipate, overshoot })
        {
            Assert.Equal(0f, e.Sample(-1f));
            Assert.Equal(1f, e.Sample(2f));
        }
    }

    [Fact]
    public void StepEasingObservesCssJumpPositions()
    {
        var start = Easing.Steps(4, StepPosition.JumpStart);
        var end = Easing.Steps(4, StepPosition.JumpEnd);
        Assert.Equal(0.25f, start.Sample(0f));
        Assert.Equal(0.25f, start.Sample(0.24f));
        Assert.Equal(0.5f, start.Sample(0.25f));
        Assert.Equal(0f, end.Sample(0f));
        Assert.Equal(0f, end.Sample(0.24f));
        Assert.Equal(0.25f, end.Sample(0.25f));
        Assert.Throws<EasingException>(() => Easing.Steps(0, StepPosition.JumpEnd));

        var none = Easing.Steps(4, StepPosition.JumpNone);
        var both = Easing.Steps(4, StepPosition.JumpBoth);
        Assert.Equal(0f, none.Sample(0f));
        Assert.True(Math.Abs(none.Sample(0.5f) - 2f / 3f) < float.Epsilon + 1e-7f);
        Assert.Equal(1f, none.Sample(1f));
        Assert.Equal(0.2f, both.Sample(0f));
        Assert.Equal(1f, both.Sample(1f));
        Assert.Throws<EasingException>(() => Easing.Steps(1, StepPosition.JumpNone));
    }

    [Fact]
    public void LinearStopsFillOmittedPositionsBeforeSampling()
    {
        var easing = Easing.LinearStops(new[] { LinearStop.At(0f, 0f), new LinearStop(0.2f), new LinearStop(0.8f), LinearStop.At(1f, 1f) });
        Assert.True(Math.Abs(easing.Sample(1f / 3f) - 0.2f) < 1e-6f);
        Assert.True(Math.Abs(easing.Sample(0.5f) - 0.5f) < 1e-6f);
        Assert.Throws<EasingException>(() => Easing.LinearStops(new[] { LinearStop.At(0f, 0.8f), LinearStop.At(1f, 0.2f) }));
    }

    [Fact]
    public void NegativeDelayStartsInsideTheActiveInterval()
    {
        var timing = new Timing(TimeSpan.FromMilliseconds(100)).Delay(SignedDuration.Negative(TimeSpan.FromMilliseconds(25)));
        var sample = timing.Sample(TimeSpan.Zero);
        Assert.Equal(MotionPhase.Active, sample.Phase);
        Assert.True(Math.Abs(sample.DirectedProgress - 0.25f) < 1e-7f);
        Assert.True(sample.Active);
        Assert.False(sample.Finished);
    }

    [Fact]
    public void AlternateDirectionReversesOddIterations()
    {
        var timing = new Timing(TimeSpan.FromMilliseconds(100))
            .WithIterations(IterationCount.Finite(2))
            .WithDirection(PlaybackDirection.Alternate)
            .Ease(Easing.Linear);
        var first = timing.Sample(TimeSpan.FromMilliseconds(25));
        var second = timing.Sample(TimeSpan.FromMilliseconds(125));
        var finished = timing.Sample(TimeSpan.FromMilliseconds(200));

        Assert.Equal(0UL, first.Iteration);
        Assert.Equal(0.25f, first.DirectedProgress);
        Assert.Equal(1UL, second.Iteration);
        Assert.Equal(0.75f, second.DirectedProgress);
        Assert.Equal(MotionPhase.After, finished.Phase);
        Assert.Equal(0f, finished.DirectedProgress);
        Assert.True(finished.Finished);
    }

    [Fact]
    public void KeyframesValidateOffsetsAndSampleEachSegmentsEasing()
    {
        var f = FloatInterpolator.Instance;
        Assert.Equal(KeyframeError.MissingEndpoint,
            Assert.Throws<KeyframeException>(() => new Keyframes<float>(new[] { new Keyframe<float>(0.2f, 0f), new Keyframe<float>(1f, 1f) }, f)).Error);
        Assert.Equal(KeyframeError.OffsetsNotMonotonic,
            Assert.Throws<KeyframeException>(() => new Keyframes<float>(new[]
            {
                new Keyframe<float>(0f, 0f), new Keyframe<float>(0.8f, 1f), new Keyframe<float>(0.7f, 2f), new Keyframe<float>(1f, 3f),
            }, f)).Error);

        var track = new Keyframes<float>(new[]
        {
            new Keyframe<float>(0f, 0f).Ease(Easing.Steps(2, StepPosition.JumpEnd)),
            new Keyframe<float>(0.5f, 10f).Ease(Easing.Linear),
            new Keyframe<float>(1f, 20f),
        }, f);

        Assert.Equal(0f, track.Sample(0.2f));
        Assert.Equal(5f, track.Sample(0.3f));
        Assert.Equal(15f, track.Sample(0.75f));
        Assert.Equal(20f, track.Sample(1f));
    }

    [Fact]
    public void DiscreteValuesSwitchOnlyAtTheRequestedProgress()
    {
        var value = new Discrete<string>("old", "new").SwitchAt(0.75f);
        Assert.Equal("old", value.Sample(0.749f));
        Assert.Equal("new", value.Sample(0.75f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Discrete<int>(0, 1).SwitchAt(float.NaN));
    }

    [Fact]
    public void StaggerOriginsProduceStableDelays()
    {
        var interval = TimeSpan.FromMilliseconds(20);
        var first = new Stagger(interval, StaggerOrigin.First);
        var last = new Stagger(interval, StaggerOrigin.Last);
        var center = new Stagger(interval, StaggerOrigin.Center);
        Assert.Equal(TimeSpan.FromMilliseconds(60), first.Delay(3, 5));
        Assert.Equal(TimeSpan.FromMilliseconds(20), last.Delay(3, 5));
        Assert.Equal(TimeSpan.Zero, center.Delay(2, 5));
        Assert.Equal(TimeSpan.FromMilliseconds(40), center.Delay(0, 5));
        Assert.Equal(TimeSpan.Zero, first.Delay(7, 0));
    }

    [Fact]
    public void BezierErrorsNameTheInvalidControlPoint()
    {
        var ex = Assert.Throws<EasingException>(() => Easing.CubicBezier(0.2f, float.NaN, 0.8f, 1f));
        Assert.Equal(EasingError.InvalidBezierControlPoint, ex.Error);
        Assert.Equal("cubic Bézier control points must be finite and x must be within 0..=1", ex.Message);
    }

    [Fact]
    public void CommonGeometryInterpolatesChannelByChannel()
    {
        var size = SizeInterpolator.Instance.Interpolate(new Size(10, 20), new Size(30, 60), 0.5f);
        Assert.Equal(new Size(20, 40), size);
        var rect = RectInterpolator.Instance.Interpolate(new Rect(0, 0, 10, 10), new Rect(10, 20, 30, 50), 0.5f);
        Assert.Equal(new Rect(5, 10, 20, 30), rect);
    }

    // ---- animation.rs: cubic_bezier_* ----

    private static Easing ClampedBezier(float x1, float y1, float x2, float y2) =>
        Easing.CubicBezier(x1, y1, x2, y2); // the production unclamped solver; values here stay within 0..1 so clamping is moot

    [Fact]
    public void CubicBezierMatchesEnginePublishedValues()
    {
        var ease = ClampedBezier(0.25f, 0.1f, 0.25f, 1f);
        foreach (var (t, expected) in new[] { (0f, 0f), (0.2f, 0.295f), (0.5f, 0.802f), (0.8f, 0.976f), (1f, 1f) })
        {
            Assert.True(Math.Abs(ease.Sample(t) - expected) < 1e-3f, $"ease({t}) = {ease.Sample(t)}, expected {expected}");
        }

        // Chromium's CubicBezier(0.25, 0, 0.75, 1) expectations (ui/gfx/geometry/cubic_bezier_unittest.cc).
        var curve = ClampedBezier(0.25f, 0f, 0.75f, 1f);
        foreach (var (t, expected) in new[]
        {
            (0.05f, 0.01136f), (0.1f, 0.03978f), (0.15f, 0.07978f), (0.2f, 0.12803f), (0.25f, 0.18235f), (0.3f, 0.24115f),
            (0.35f, 0.30323f), (0.4f, 0.36761f), (0.45f, 0.43345f), (0.5f, 0.5f), (0.6f, 0.63238f), (0.65f, 0.69676f),
            (0.7f, 0.75884f), (0.75f, 0.81764f), (0.8f, 0.87196f), (0.85f, 0.92021f), (0.9f, 0.96021f), (0.95f, 0.98863f),
        })
        {
            Assert.True(Math.Abs(curve.Sample(t) - expected) < 3e-4f, $"curve({t}) = {curve.Sample(t)}, Chromium says {expected}");
        }
    }

    [Fact]
    public void CubicBezierWithThirdsXMapsTimeIdentically()
    {
        var ease = ClampedBezier(1f / 3f, 0.72f, 2f / 3f, 1f);
        for (var step = 0; step <= 100; step++)
        {
            var t = step / 100f;
            var oneT = 1f - t;
            var expected = 3f * 0.72f * oneT * oneT * t + 3f * oneT * t * t + t * t * t;
            Assert.True(Math.Abs(ease.Sample(t) - expected) < 1e-4f, $"ease({t}) = {ease.Sample(t)}, expected {expected}");
        }
    }

    [Fact]
    public void CubicBezierMatchesTheCssDefinition()
    {
        // Reference solver straight off the CSS definition: bisect x(s) = t in double, then sample y(s).
        static double Reference(double x1, double y1, double x2, double y2, double t)
        {
            static double At(double p1, double p2, double s) => 3 * p1 * (1 - s) * (1 - s) * s + 3 * p2 * (1 - s) * s * s + s * s * s;
            double low = 0, high = 1;
            for (var i = 0; i < 64; i++)
            {
                var mid = (low + high) / 2;
                if (At(x1, x2, mid) < t) low = mid; else high = mid;
            }
            return At(y1, y2, (low + high) / 2);
        }

        foreach (var (x1, y1, x2, y2) in new[] { (0.25, 0.1, 0.25, 1.0), (0.42, 0.0, 0.58, 1.0), (0.0, 0.0, 0.58, 1.0), (0.1, 0.9, 0.9, 0.1), (0.7, 0.0, 0.3, 1.0) })
        {
            var easing = Easing.CubicBezier((float)x1, (float)y1, (float)x2, (float)y2);
            for (var step = 0; step <= 50; step++)
            {
                var t = step / 50.0;
                Assert.True(Math.Abs(easing.Sample((float)t) - Reference(x1, y1, x2, y2, t)) < 5e-4,
                    $"({x1},{y1},{x2},{y2}) at {t}: {easing.Sample((float)t)} vs {Reference(x1, y1, x2, y2, t)}");
            }
        }
    }

    // ---- Extra ----

    [Fact]
    public void ZeroDurationAndInfiniteIterationsBehave()
    {
        Assert.True(new Timing(TimeSpan.Zero).Sample(TimeSpan.FromSeconds(1)).Finished);
        var loop = new Timing(TimeSpan.FromMilliseconds(100)).WithIterations(IterationCount.Infinite);
        var s = loop.Sample(TimeSpan.FromMilliseconds(350));
        Assert.Equal(MotionPhase.Active, s.Phase);
        Assert.Equal(3UL, s.Iteration);
        Assert.True(Math.Abs(s.DirectedProgress - 0.5f) < 1e-5f);
        Assert.False(s.Finished);
    }

    [Fact]
    public void PositiveDelayHoldsTheStartBeforeActivating()
    {
        var t = new Timing(TimeSpan.FromMilliseconds(100)).Delay(SignedDuration.Positive(TimeSpan.FromMilliseconds(50)));
        Assert.Equal(MotionPhase.Before, t.Sample(TimeSpan.FromMilliseconds(49)).Phase);
        Assert.Equal(0f, t.Sample(TimeSpan.FromMilliseconds(10)).DirectedProgress);
        Assert.Equal(MotionPhase.Active, t.Sample(TimeSpan.FromMilliseconds(50)).Phase);
    }
}
