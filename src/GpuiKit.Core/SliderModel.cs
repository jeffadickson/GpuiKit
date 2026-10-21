using System.Globalization;

namespace GpuiKit.Core;

/// <summary>A slider value: one thumb, or a start/end range. Port of <c>SliderValue</c> in <c>slider.rs</c>.</summary>
public abstract record SliderValue
{
    private SliderValue()
    {
    }

    public sealed record Single(float Value) : SliderValue
    {
        public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
    }

    public sealed record Range(float Start, float End) : SliderValue
    {
        public override string ToString() =>
            Start.ToString(CultureInfo.InvariantCulture) + ".." + End.ToString(CultureInfo.InvariantCulture);
    }

    public bool IsSingle => this is Single;

    public bool IsRange => this is Range;

    /// <summary>Clamps every component into [min, max].</summary>
    public SliderValue Clamp(float min, float max) => this switch
    {
        Single s => new Single(Math.Clamp(s.Value, min, max)),
        Range r => new Range(Math.Clamp(r.Start, min, max), Math.Clamp(r.End, min, max)),
        _ => throw new InvalidOperationException(),
    };

    public static implicit operator SliderValue(float value) => new Single(value);

    public static implicit operator SliderValue((float Start, float End) range) => new Range(range.Start, range.End);
}

public enum SliderScale
{
    /// <summary>Uniform across the range (default).</summary>
    Linear,

    /// <summary>Distance between values grows exponentially; requires 0 &lt; min &lt; max.</summary>
    Logarithmic,
}

/// <summary>
/// Value/percentage model of a slider. Port of the pure parts of <c>SliderState</c> (min/max/step/scale, value &lt;-&gt; percentage
/// mapping). Pointer/drag handling is UI and not ported. Rust's `assert!` panics become <see cref="InvalidOperationException"/>.
/// Mutating fluent setters return <c>this</c> (Rust consumes and returns by value).
/// </summary>
public sealed class SliderModel
{
    private float _min;
    private float _max = 100f;
    private SliderValue _value = new SliderValue.Single(0f);
    private SliderScale _scale;

    public SliderModel()
    {
        UpdateThumbPos();
    }

    public float MinValue => _min;

    public float MaxValue => _max;

    public float StepValue { get; private set; } = 1f;

    public SliderValue Value => _value;

    public SliderScale Scale => _scale;

    /// <summary>Thumb positions as fractions 0..1. For a single value, <c>Start</c> is always 0.</summary>
    public (float Start, float End) Percentage { get; private set; }

    public SliderModel Min(float min)
    {
        if (_scale == SliderScale.Logarithmic)
        {
            Require(min > 0f, "`min` must be greater than 0 for SliderScale::Logarithmic");
            Require(min < _max, "`min` must be less than `max` for Logarithmic scale");
        }
        _min = min;
        UpdateThumbPos();
        return this;
    }

    public SliderModel Max(float max)
    {
        if (_scale == SliderScale.Logarithmic)
        {
            Require(max > _min, "`max` must be greater than `min` for Logarithmic scale");
        }
        _max = max;
        UpdateThumbPos();
        return this;
    }

    public SliderModel Step(float step)
    {
        StepValue = step;
        return this;
    }

    public SliderModel WithScale(SliderScale scale)
    {
        if (scale == SliderScale.Logarithmic)
        {
            Require(_min > 0f, "`min` must be greater than 0 for Logarithmic scale");
            Require(_max > _min, "`max` must be greater than `min` for Logarithmic scale");
        }
        _scale = scale;
        UpdateThumbPos();
        return this;
    }

    public SliderModel DefaultValue(SliderValue value) => SetValue(value);

    public SliderModel SetValue(SliderValue value)
    {
        _value = value;
        UpdateThumbPos();
        return this;
    }

    /// <summary>Maps a 0..1 fraction to a value in [min, max] according to the scale.</summary>
    public float PercentageToValue(float percentage) => _scale switch
    {
        SliderScale.Linear => _min + (_max - _min) * percentage,
        _ => Math.Clamp(MathF.Pow(_max / _min, percentage) * _min, _min, _max),
    };

    /// <summary>Maps a value to a 0..1 fraction according to the scale.</summary>
    public float ValueToPercentage(float value)
    {
        if (_scale == SliderScale.Linear)
        {
            var range = _max - _min;
            return range <= 0f ? 0f : (value - _min) / range;
        }
        var b = _max / _min;
        return Math.Clamp(MathF.Log(value / _min) / MathF.Log(b), 0f, 1f);
    }

    private void UpdateThumbPos()
    {
        switch (_value)
        {
            case SliderValue.Single s:
                Percentage = (0f, ValueToPercentage(Math.Clamp(s.Value, _min, _max)));
                break;
            case SliderValue.Range r:
                Percentage = (
                    ValueToPercentage(Math.Clamp(r.Start, _min, _max)),
                    ValueToPercentage(Math.Clamp(r.End, _min, _max)));
                break;
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
