namespace GpuiKit.Core;

/// <summary>Where a stepped easing jumps (CSS <c>steps()</c>).</summary>
public enum StepPosition
{
    JumpStart,
    JumpEnd,
    JumpNone,
    JumpBoth,
}

/// <summary>One output and its optional input position in a CSS-like <c>linear()</c> curve.</summary>
public readonly record struct LinearStop(float Output, float? Input = null)
{
    public static LinearStop At(float output, float input) => new(output, input);
}

public enum EasingError
{
    InvalidBezierControlPoint,
    InvalidStepCount,
    InvalidLinearStops,
}

public sealed class EasingException(EasingError error, string message) : ArgumentException(message)
{
    public EasingError Error { get; } = error;
}

/// <summary>
/// CSS-compatible easing. Port of <c>motion/easing.rs</c> and the cubic Bezier solver in <c>animation.rs</c>.
/// Immutable; build with the static factories (the ones that can fail throw <see cref="EasingException"/>, Rust returns <c>Err</c>).
/// <see cref="Sample"/> clamps its input to 0..1 but leaves the output unclamped (Bezier y control points outside 0..1 anticipate or overshoot).
/// </summary>
public abstract class Easing
{
    private Easing()
    {
    }

    public static Easing Linear { get; } = new LinearEasing();

    public static Easing Ease { get; } = new Bezier(0.25f, 0.1f, 0.25f, 1.0f, clamped: true);

    public static Easing EaseIn { get; } = new Bezier(0.42f, 0f, 1f, 1f, clamped: true);

    /// <summary>Rust default.</summary>
    public static Easing EaseOut { get; } = new Bezier(0f, 0f, 0.58f, 1f, clamped: true);

    public static Easing EaseInOut { get; } = new Bezier(0.42f, 0f, 0.58f, 1f, clamped: true);

    public static Easing CubicBezier(float x1, float y1, float x2, float y2)
    {
        if (!float.IsFinite(x1) || !float.IsFinite(x2) || x1 is < 0f or > 1f || x2 is < 0f or > 1f
            || !float.IsFinite(y1) || !float.IsFinite(y2))
        {
            throw new EasingException(EasingError.InvalidBezierControlPoint,
                "cubic Bézier control points must be finite and x must be within 0..=1");
        }
        return new Bezier(x1, y1, x2, y2, clamped: false);
    }

    public static Easing Steps(uint count, StepPosition position)
    {
        if (count == 0 || (position == StepPosition.JumpNone && count == 1))
        {
            throw new EasingException(EasingError.InvalidStepCount, "step easing requires a valid step count");
        }
        return new StepEasing(count, position);
    }

    public static Easing LinearStops(IEnumerable<LinearStop> stops)
    {
        var list = stops.ToList();
        if (list.Count < 2 || list.Any(s => !float.IsFinite(s.Output) || (s.Input is { } i && !float.IsFinite(i))))
        {
            throw new EasingException(EasingError.InvalidLinearStops, "linear easing stops are invalid");
        }

        var inputs = list.Select(s => s.Input).ToArray();
        inputs[0] ??= 0f;
        var last = list.Count - 1;
        inputs[last] ??= 1f;

        var anchor = 0;
        while (anchor < last)
        {
            var next = -1;
            for (var ix = anchor + 1; ix <= last; ix++)
            {
                if (inputs[ix] is not null) { next = ix; break; }
            }
            if (next < 0)
            {
                throw new EasingException(EasingError.InvalidLinearStops, "linear easing stops are invalid");
            }
            var from = inputs[anchor]!.Value;
            var to = inputs[next]!.Value;
            if (from is < 0f or > 1f || to is < 0f or > 1f || to < from)
            {
                throw new EasingException(EasingError.InvalidLinearStops, "linear easing stops are invalid");
            }
            var span = (float)(next - anchor);
            for (var offset = 0; offset < next - anchor - 1; offset++)
            {
                inputs[anchor + 1 + offset] = from + (to - from) * (offset + 1) / span;
            }
            anchor = next;
        }
        return new LinearStopsEasing(list.Select((s, i) => (inputs[i]!.Value, s.Output)).ToArray());
    }

    public static Easing Custom(Func<float, float> curve) => new CustomEasing(curve);

    /// <summary>Maps elapsed <paramref name="progress"/> (clamped to 0..1) through the curve.</summary>
    public float Sample(float progress) => SampleCore(Math.Clamp(progress, 0f, 1f));

    protected abstract float SampleCore(float progress);

    private sealed class LinearEasing : Easing
    {
        protected override float SampleCore(float progress) => progress;
    }

    private sealed class CustomEasing(Func<float, float> curve) : Easing
    {
        protected override float SampleCore(float progress) => curve(progress);
    }

    private sealed class Bezier : Easing
    {
        private readonly float _ax, _bx, _cx, _ay, _by, _cy;
        private readonly bool _clamped;

        public Bezier(float x1, float y1, float x2, float y2, bool clamped)
        {
            // Polynomial form of the unit bezier with p0 = (0,0) and p3 = (1,1).
            _cx = 3f * x1;
            _cy = 3f * y1;
            _bx = 3f * (x2 - x1) - _cx;
            _by = 3f * (y2 - y1) - _cy;
            _ax = 1f - _cx - _bx;
            _ay = 1f - _cy - _by;
            _clamped = clamped;
        }

        private float SampleX(float t) => ((_ax * t + _bx) * t + _cx) * t;

        private float SampleY(float t) => ((_ay * t + _by) * t + _cy) * t;

        private float SlopeX(float t) => (3f * _ax * t + 2f * _bx) * t + _cx;

        /// <summary>Solves x(s) = t for the curve parameter s: Newton, then bisection (same as the Rust solver).</summary>
        private float SolveS(float t)
        {
            var s = t;
            for (var i = 0; i < 8; i++)
            {
                var error = SampleX(s) - t;
                if (MathF.Abs(error) < 1e-6f) return s;
                var slope = SlopeX(s);
                if (MathF.Abs(slope) < 1e-6f) break;
                s = Math.Clamp(s - error / slope, 0f, 1f);
            }

            float low = 0f, high = 1f;
            s = t;
            for (var i = 0; i < 32; i++)
            {
                var x = SampleX(s);
                if (MathF.Abs(x - t) < 1e-6f) break;
                if (x < t) low = s; else high = s;
                s = (low + high) / 2f;
            }
            return s;
        }

        protected override float SampleCore(float progress)
        {
            var y = SampleY(SolveS(progress));
            return _clamped ? Math.Clamp(y, 0f, 1f) : y;
        }
    }

    private sealed class StepEasing(uint count, StepPosition position) : Easing
    {
        protected override float SampleCore(float progress)
        {
            var c = (float)count;
            var (jumps, offset) = position switch
            {
                StepPosition.JumpStart => (c, 1f),
                StepPosition.JumpEnd => (c, 0f),
                StepPosition.JumpNone => (c - 1f, 0f),
                _ => (c + 1f, 1f),
            };
            return Math.Clamp(MathF.Floor(progress * c) + offset, 0f, jumps) / jumps;
        }
    }

    private sealed class LinearStopsEasing((float Input, float Output)[] stops) : Easing
    {
        protected override float SampleCore(float progress)
        {
            // partition_point(|input| input <= progress): first index whose input > progress
            var lo = 0;
            var hi = stops.Length;
            while (lo < hi)
            {
                var mid = (lo + hi) / 2;
                if (stops[mid].Input <= progress) lo = mid + 1; else hi = mid;
            }
            var upper = lo;
            if (upper == 0) return stops[0].Output;
            if (upper == stops.Length) return stops[^1].Output;
            var (x0, y0) = stops[upper - 1];
            var (x1, y1) = stops[upper];
            return x0 == x1 ? y1 : y0 + (y1 - y0) * ((progress - x0) / (x1 - x0));
        }
    }
}

/// <summary>A delay that may be negative (starts inside the active interval). Port of <c>SignedDuration</c>.</summary>
public readonly record struct SignedDuration(TimeSpan Value, bool IsNegative)
{
    public static SignedDuration Zero => new(TimeSpan.Zero, false);

    public static SignedDuration Positive(TimeSpan d) => new(d, false);

    public static SignedDuration Negative(TimeSpan d) => new(d, true);

    /// <summary>Elapsed time inside the active interval, or null while still before it.</summary>
    internal TimeSpan? ActiveElapsed(TimeSpan elapsed) => IsNegative
        ? elapsed + Value
        : elapsed >= Value ? elapsed - Value : null;
}

public readonly record struct IterationCount(ulong? Count)
{
    public static IterationCount Finite(ulong count) => new(count);

    public static IterationCount Infinite => new(null);
}

public enum PlaybackDirection
{
    Normal,
    Reverse,
    Alternate,
    AlternateReverse,
}

public enum MotionPhase
{
    Before,
    Active,
    After,
}

public readonly record struct TimingSample(MotionPhase Phase, float DirectedProgress, ulong Iteration, bool Active, bool Finished);

/// <summary>CSS-animation-like timing: delay, duration, iterations, direction, easing. Port of <c>motion/timing.rs</c>. Immutable.</summary>
public sealed record Timing
{
    private readonly TimeSpan _duration;

    public Timing(TimeSpan duration) => _duration = duration;

    public SignedDuration DelayValue { get; init; } = SignedDuration.Zero;

    public IterationCount Iterations { get; init; } = IterationCount.Finite(1);

    public PlaybackDirection Direction { get; init; } = PlaybackDirection.Normal;

    public Easing EasingValue { get; init; } = Easing.Linear;

    public Timing Delay(SignedDuration delay) => this with { DelayValue = delay };

    public Timing WithIterations(IterationCount iterations) => this with { Iterations = iterations };

    public Timing WithDirection(PlaybackDirection direction) => this with { Direction = direction };

    public Timing Ease(Easing easing) => this with { EasingValue = easing };

    public TimingSample Sample(TimeSpan elapsed)
    {
        if (DelayValue.ActiveElapsed(elapsed) is not { } activeElapsed)
        {
            return new TimingSample(MotionPhase.Before, EasingValue.Sample(Directed(0, 0f)), 0, false, false);
        }

        var finite = Iterations.Count;
        if (_duration == TimeSpan.Zero || finite == 0)
        {
            return AfterSample(finite ?? 1);
        }

        // Use integer ticks (100ns) in place of Rust's nanosecond u128 maths; ample range for any realistic animation.
        var durationTicks = (decimal)_duration.Ticks;
        var elapsedTicks = (decimal)activeElapsed.Ticks;
        if (finite is { } count && elapsedTicks >= durationTicks * count)
        {
            return AfterSample(count);
        }

        var iteration = (ulong)Math.Min((decimal)ulong.MaxValue, Math.Floor(elapsedTicks / durationTicks));
        var into = elapsedTicks - Math.Floor(elapsedTicks / durationTicks) * durationTicks;
        var progress = (float)((double)into / (double)durationTicks);
        return new TimingSample(MotionPhase.Active, EasingValue.Sample(Directed(iteration, progress)), iteration, true, false);
    }

    private TimingSample AfterSample(ulong count)
    {
        var iteration = count == 0 ? 0 : count - 1;
        return new TimingSample(MotionPhase.After, EasingValue.Sample(Directed(iteration, 1f)), iteration, false, true);
    }

    private float Directed(ulong iteration, float progress)
    {
        var reverse = Direction switch
        {
            PlaybackDirection.Normal => false,
            PlaybackDirection.Reverse => true,
            PlaybackDirection.Alternate => iteration % 2 == 1,
            _ => iteration % 2 == 0,
        };
        return reverse ? 1f - progress : progress;
    }
}

/// <summary>Linear interpolation between two values of <typeparamref name="T"/>. Port of the <c>Interpolate</c> trait.</summary>
public interface IInterpolator<T>
{
    T Interpolate(T from, T to, float progress);
}

public sealed class FloatInterpolator : IInterpolator<float>
{
    public static readonly FloatInterpolator Instance = new();

    public float Interpolate(float from, float to, float progress) => from + (to - from) * progress;
}

public sealed class DoubleInterpolator : IInterpolator<double>
{
    public static readonly DoubleInterpolator Instance = new();

    public double Interpolate(double from, double to, float progress) => from + (to - from) * progress;
}

public sealed class PointInterpolator : IInterpolator<Point>
{
    public static readonly PointInterpolator Instance = new();

    public Point Interpolate(Point a, Point b, float t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
}

public sealed class SizeInterpolator : IInterpolator<Size>
{
    public static readonly SizeInterpolator Instance = new();

    public Size Interpolate(Size a, Size b, float t) => new(a.Width + (b.Width - a.Width) * t, a.Height + (b.Height - a.Height) * t);
}

public sealed class RectInterpolator : IInterpolator<Rect>
{
    public static readonly RectInterpolator Instance = new();

    public Rect Interpolate(Rect a, Rect b, float t) =>
        new(PointInterpolator.Instance.Interpolate(a.Origin, b.Origin, t), SizeInterpolator.Instance.Interpolate(a.Size, b.Size, t));
}

public enum KeyframeError
{
    TooFewFrames,
    OffsetNotFinite,
    OffsetOutOfRange,
    OffsetsNotMonotonic,
    MissingEndpoint,
}

public sealed class KeyframeException(KeyframeError error) : ArgumentException($"Invalid keyframes: {error}")
{
    public KeyframeError Error { get; } = error;
}

/// <summary>A value at an offset (0..1) with the easing used for the segment that starts here.</summary>
public sealed record Keyframe<T>(float Offset, T Value, Easing? Easing = null)
{
    public Keyframe<T> Ease(Easing easing) => this with { Easing = easing };
}

/// <summary>Validated keyframe track. Port of <c>Keyframes</c> in <c>motion/keyframes.rs</c>.</summary>
public sealed class Keyframes<T>
{
    private readonly Keyframe<T>[] _frames;
    private readonly IInterpolator<T> _interpolator;

    public Keyframes(IEnumerable<Keyframe<T>> frames, IInterpolator<T> interpolator)
    {
        var list = frames.ToArray();
        if (list.Length < 2) throw new KeyframeException(KeyframeError.TooFewFrames);
        if (list.Any(f => !float.IsFinite(f.Offset))) throw new KeyframeException(KeyframeError.OffsetNotFinite);
        if (list.Any(f => f.Offset is < 0f or > 1f)) throw new KeyframeException(KeyframeError.OffsetOutOfRange);
        for (var i = 0; i + 1 < list.Length; i++)
        {
            if (list[i].Offset > list[i + 1].Offset) throw new KeyframeException(KeyframeError.OffsetsNotMonotonic);
        }
        if (list[0].Offset != 0f || list[^1].Offset != 1f) throw new KeyframeException(KeyframeError.MissingEndpoint);
        _frames = list;
        _interpolator = interpolator;
    }

    public int Count => _frames.Length;

    public T Sample(float progress)
    {
        progress = Math.Clamp(progress, 0f, 1f);
        var lo = 0;
        var hi = _frames.Length;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (_frames[mid].Offset <= progress) lo = mid + 1; else hi = mid;
        }
        var upper = lo;
        if (upper == 0) return _frames[0].Value;
        if (upper == _frames.Length) return _frames[^1].Value;
        var from = _frames[upper - 1];
        var to = _frames[upper];
        if (from.Offset == to.Offset) return to.Value;
        var segment = (progress - from.Offset) / (to.Offset - from.Offset);
        return _interpolator.Interpolate(from.Value, to.Value, (from.Easing ?? Easing.Linear).Sample(segment));
    }
}

/// <summary>A value that switches from one to another at a progress point (for non-interpolable values). Port of <c>Discrete</c>.</summary>
public sealed class Discrete<T>
{
    private readonly T _from;
    private readonly T _to;
    private float _switchAt = 0.5f;

    public Discrete(T from, T to)
    {
        _from = from;
        _to = to;
    }

    public Discrete<T> SwitchAt(float progress)
    {
        if (!float.IsFinite(progress) || progress is < 0f or > 1f)
        {
            throw new ArgumentOutOfRangeException(nameof(progress), "switch point must be finite and within 0..=1");
        }
        _switchAt = progress;
        return this;
    }

    public T Sample(float progress) => progress < _switchAt ? _from : _to;
}

public enum StaggerOriginKind
{
    First,
    Last,
    Center,
    Index,
}

/// <summary>Where a stagger delay is measured from.</summary>
public readonly record struct StaggerOrigin(StaggerOriginKind Kind, int Index = 0)
{
    public static StaggerOrigin First => new(StaggerOriginKind.First);

    public static StaggerOrigin Last => new(StaggerOriginKind.Last);

    public static StaggerOrigin Center => new(StaggerOriginKind.Center);

    public static StaggerOrigin At(int index) => new(StaggerOriginKind.Index, index);
}

/// <summary>Per-item delays for a list. Port of <c>Stagger</c>.</summary>
public readonly record struct Stagger(TimeSpan Interval, StaggerOrigin Origin)
{
    public TimeSpan Delay(int index, int count)
    {
        if (count <= 0)
        {
            return TimeSpan.Zero;
        }
        index = Math.Min(index, count - 1);
        var origin = Origin.Kind switch
        {
            StaggerOriginKind.First => 0,
            StaggerOriginKind.Last => count - 1,
            StaggerOriginKind.Center => (count - 1) / 2,
            _ => Math.Min(Origin.Index, count - 1),
        };
        return TimeSpan.FromTicks(Interval.Ticks * Math.Abs(index - origin));
    }
}
