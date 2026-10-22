namespace GpuiKit.Core;

public enum SpringError
{
    InvalidDamping,
    InvalidEpsilon,
}

public sealed class SpringException(SpringError error) : ArgumentException(error switch
{
    SpringError.InvalidDamping => "spring damping must be finite and non-negative",
    _ => "spring epsilon must be finite and greater than zero",
})
{
    public SpringError Error { get; } = error;
}

/// <summary>Position and velocity of a spring-driven value.</summary>
public readonly record struct SpringState(float Position, float Velocity);

/// <summary>
/// A physical spring policy for values that can be retargeted while still moving; velocity carries across a retarget (unlike a duration transition).
/// API port of <c>Spring</c> in <c>motion.rs</c>. <b>The integrator is NOT a port:</b> in Rust the stepping lives in GPUI's <c>SpringConfig</c> (a different
/// repository, unavailable here). This is an independent damped-harmonic-oscillator integrator (exact analytic step) built from the same parameters
/// Rust passes: stiffness = (2π/response)², damping coefficient = 2·ζ·(2π/response), mass 1. Numerical values may therefore differ slightly from GPUI's;
/// only qualitative behaviour (monotonic approach at ζ=1, overshoot below 1, velocity carry-over, settling) is asserted by the tests.
/// </summary>
public sealed record Spring
{
    /// <summary>Rust <c>DEFAULT_SPRING_EPSILON</c>, GPUI's default settling tolerance.</summary>
    public const float DefaultEpsilon = 0.001f;

    /// <param name="response">Period of one undamped oscillation (the time scale the motion is felt at), not a duration to completion.</param>
    public Spring(TimeSpan response) => Response = response;

    public TimeSpan Response { get; }

    /// <summary>Damping ratio ζ; 1 (default) = no overshoot.</summary>
    public float Damping { get; private init; } = 1f;

    public float Epsilon { get; private init; } = DefaultEpsilon;

    /// <summary>When false the spring adopts its target on the spot (e.g. a value a drag is already moving).</summary>
    public bool Travel { get; private init; } = true;

    public Spring WithDamping(float ratio) => TryWithDamping(ratio) ?? throw new SpringException(SpringError.InvalidDamping);

    /// <summary>Returns null for a negative or non-finite ratio (Rust returns Err).</summary>
    public Spring? TryWithDamping(float ratio) => float.IsFinite(ratio) && ratio >= 0f ? this with { Damping = ratio } : null;

    public Spring WithEpsilon(float epsilon) => TryWithEpsilon(epsilon) ?? throw new SpringException(SpringError.InvalidEpsilon);

    public Spring? TryWithEpsilon(float epsilon) => float.IsFinite(epsilon) && epsilon > 0f ? this with { Epsilon = epsilon } : null;

    public Spring WithTravel(bool travel) => this with { Travel = travel };

    /// <summary>Advances a state toward <paramref name="target"/> by <paramref name="seconds"/>. Requires a non-zero response.</summary>
    public SpringState Step(SpringState state, float target, float seconds)
    {
        if (seconds <= 0f)
        {
            return state;
        }
        double omega = 2.0 * Math.PI / Response.TotalSeconds;     // undamped angular frequency
        double zeta = Damping;
        double x0 = state.Position - target;                      // displacement from the target
        double v0 = state.Velocity;
        double t = seconds;
        double x, v;

        if (Math.Abs(zeta - 1.0) < 1e-9)
        {
            // critically damped: x(t) = (x0 + (v0 + ω x0) t) e^(-ωt)
            var e = Math.Exp(-omega * t);
            x = (x0 + (v0 + omega * x0) * t) * e;
            v = (v0 - (v0 + omega * x0) * omega * t) * e;
        }
        else if (zeta < 1.0)
        {
            // underdamped: oscillates and overshoots
            var wd = omega * Math.Sqrt(1.0 - zeta * zeta);
            var e = Math.Exp(-zeta * omega * t);
            var c = (v0 + zeta * omega * x0) / wd;
            var cos = Math.Cos(wd * t);
            var sin = Math.Sin(wd * t);
            x = e * (x0 * cos + c * sin);
            // derivative of e*(x0 cos + c sin): e*(-ζω(x0 cos + c sin) + (-x0 wd sin + c wd cos))
            v = e * (-zeta * omega * (x0 * cos + c * sin) + (-x0 * wd * sin + c * wd * cos));
        }
        else
        {
            // overdamped: sum of two decaying exponentials
            var root = omega * Math.Sqrt(zeta * zeta - 1.0);
            var r1 = -zeta * omega + root;
            var r2 = -zeta * omega - root;
            var c2 = (v0 - r1 * x0) / (r2 - r1);
            var c1 = x0 - c2;
            x = c1 * Math.Exp(r1 * t) + c2 * Math.Exp(r2 * t);
            v = c1 * r1 * Math.Exp(r1 * t) + c2 * r2 * Math.Exp(r2 * t);
        }
        return new SpringState((float)(target + x), (float)v);
    }

    /// <summary>Settled when both the distance to the target and the speed are within <see cref="Epsilon"/>.</summary>
    public bool IsSettled(SpringState state, float target) =>
        MathF.Abs(state.Position - target) < Epsilon && MathF.Abs(state.Velocity) < Epsilon;
}

/// <summary>
/// Retained state of one spring-animated scalar. Port of the logic of <c>spring()</c> in <c>motion.rs</c>: the first target is adopted immediately; a
/// retarget carries velocity; reduced motion, a zero response or <c>Travel == false</c> adopts the target on the spot; a settled spring asks for no frame.
/// </summary>
public sealed class SpringValue
{
    private bool _started;
    private SpringState _state;
    private float _target;
    private long _updatedAtMs;

    /// <summary>Whether another frame is needed.</summary>
    public bool NeedsFrame { get; private set; }

    public float Sample(float target, Spring policy, long nowMs, bool reduceMotion = false)
    {
        if (!_started)
        {
            _started = true;
            _state = new SpringState(target, 0f);
            _target = target;
            _updatedAtMs = nowMs;
        }

        // The overwhelmingly common case: a spring nothing is moving. Writes nothing, asks for no frame.
        if (_state.Position == target && _state.Velocity == 0f)
        {
            NeedsFrame = false;
            return target;
        }

        void Settle()
        {
            _state = new SpringState(target, 0f);
            _target = target;
            _updatedAtMs = nowMs;
            NeedsFrame = false;
        }

        if (reduceMotion || !policy.Travel || policy.Response == TimeSpan.Zero)
        {
            Settle();
            return target;
        }

        // Advance over the frame that just elapsed, which the PREVIOUS target governed, before adopting the new one.
        var elapsed = Math.Max(0, nowMs - _updatedAtMs) / 1000f;
        var stepped = policy.Step(_state, _target, elapsed);
        if (policy.IsSettled(stepped, target))
        {
            Settle();
            return target;
        }

        _state = stepped;
        _target = target;
        _updatedAtMs = nowMs;
        NeedsFrame = true;
        return stepped.Position;
    }
}
