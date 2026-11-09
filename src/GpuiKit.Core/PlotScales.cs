using System.Numerics;

namespace GpuiKit.Core;

// Port of crates/base/src/plot/scale.rs and scale/{linear,band,point,ordinal}.rs (d3-scale style scales). Rust builders that consume `self` become
// fluent mutators returning `this`, as elsewhere in Core. Rust `Option<f32>` is `float?`; `Option<R>` for the ordinal range is `Option<R>` because R may be a
// value type.

/// <summary>Maps a domain value to a position, and a position back to the nearest discrete domain index.</summary>
public interface IScale<in T>
{
    /// <summary>The position of <paramref name="value"/>, or null when the scale has none for it.</summary>
    float? Tick(T value);

    /// <summary>The index of the domain value whose position is nearest <paramref name="tick"/>; 0 for an empty domain or a scale without discrete positions.</summary>
    int NearestIndex(float tick) => 0;
}

/// <summary>Float-to-int conversions with Rust's saturating <c>as</c> semantics (NaN is 0), which C# leaves unspecified.</summary>
internal static class SaturatingCast
{
    public static int ToInt(float v)
    {
        if (float.IsNaN(v)) return 0;
        if (v >= int.MaxValue) return int.MaxValue;
        if (v <= int.MinValue) return int.MinValue;
        return (int)v;
    }

    /// <summary>Rust <c>f32 as usize</c> clamped to what an int index can hold: negatives and NaN are 0.</summary>
    public static int ToIndex(float v) => v <= 0f || float.IsNaN(v) ? 0 : ToInt(v);
}

/// <summary>
/// Linear scale: the smallest domain value maps to <c>range[0]</c> and the largest to <c>range[1]</c>, so a reversed range such as <c>[height, 0]</c>
/// puts larger values higher. T is a floating-point type (<c>float</c>, <c>double</c>, <c>decimal</c>); integers are left out on purpose, as in Rust,
/// because a linear scale divides values and integer division would truncate every position.
/// </summary>
public sealed class ScaleLinear<T> : IScale<T> where T : struct, IFloatingPoint<T>
{
    private readonly T _domainStart;
    private readonly T _domainDiff;
    private readonly float _rangeStart;
    private readonly float _rangeDiff;

    public ScaleLinear(IEnumerable<T> domain, (float Start, float End) range)
    {
        var any = false;
        T min = T.Zero, max = T.Zero;
        foreach (var v in domain)
        {
            if (!any)
            {
                min = max = v;
                any = true;
                continue;
            }
            // Comparisons are false for NaN, so a NaN after the first value never becomes an extreme.
            if (v < min) min = v;
            if (v > max) max = v;
        }
        _domainStart = any ? min : T.Zero;
        _domainDiff = any ? max - min : T.Zero;
        _rangeStart = range.Start;
        _rangeDiff = range.End - range.Start;
    }

    public float? Tick(T value)
    {
        if (T.IsZero(_domainDiff))
        {
            return null;
        }
        var ratio = float.CreateTruncating((value - _domainStart) / _domainDiff);
        return ratio * _rangeDiff + _rangeStart;
    }
}

/// <summary>Ordinal scale: domain values map to range values, cycling when the domain is longer than the range.</summary>
public sealed class ScaleOrdinal<D, R> where D : notnull
{
    private List<D> _domain = new();
    private List<R> _range = new();
    private Option<R> _unknown;

    public ScaleOrdinal()
    {
    }

    public ScaleOrdinal(IEnumerable<D> domain, IEnumerable<R> range)
    {
        _domain = domain.ToList();
        _range = range.ToList();
    }

    public ScaleOrdinal<D, R> Domain(IEnumerable<D> domain)
    {
        _domain = domain.ToList();
        return this;
    }

    public ScaleOrdinal<D, R> Range(IEnumerable<R> range)
    {
        _range = range.ToList();
        return this;
    }

    /// <summary>The output for input values that are not in the domain.</summary>
    public ScaleOrdinal<D, R> Unknown(R unknown)
    {
        _unknown = Option<R>.Some(unknown);
        return this;
    }

    /// <summary>The range value for <paramref name="value"/>: cycled by its domain index; the unknown value when it is not in the domain; none for an empty range.</summary>
    public Option<R> Map(D value)
    {
        var index = _domain.FindIndex(v => EqualityComparer<D>.Default.Equals(v, value));
        if (index < 0)
        {
            return _unknown;
        }
        return _range.Count == 0 ? Option<R>.None : Option<R>.Some(_range[index % _range.Count]);
    }
}

/// <summary>Point scale: discrete domain values evenly spread over a range, the first and last on its boundaries; a single value sits in the middle.</summary>
public sealed class ScalePoint<T> : IScale<T> where T : notnull
{
    private readonly List<T> _domain;
    private readonly float _rangeStart;
    private readonly float _rangeTick;

    public ScalePoint(IEnumerable<T> domain, (float Start, float End) range)
    {
        _domain = domain.ToList();
        var rangeDiff = range.End - range.Start;
        (_rangeStart, _rangeTick) = _domain.Count switch
        {
            0 => (0f, 0f),
            1 => (range.Start, rangeDiff),
            var n => (range.Start, rangeDiff / (n - 1)),
        };
    }

    /// <summary>
    /// The position of the domain value at <paramref name="index"/>. Equivalent to <see cref="Tick"/> on that value for a domain of unique values, without
    /// searching the domain.
    /// </summary>
    public float? TickAt(int index)
    {
        var len = _domain.Count;
        if (index < 0 || index >= len)
        {
            return null;
        }
        return len == 1 ? _rangeStart + _rangeTick / 2f : _rangeStart + index * _rangeTick;
    }

    public float? Tick(T value)
    {
        var index = _domain.FindIndex(v => EqualityComparer<T>.Default.Equals(v, value));
        return index < 0 ? null : TickAt(index);
    }

    public int NearestIndex(float tick)
    {
        if (_domain.Count == 0 || _rangeTick == 0f)
        {
            return 0;
        }
        var index = SaturatingCast.ToIndex(MathF.Round((tick - _rangeStart) / _rangeTick, MidpointRounding.AwayFromZero));
        return Math.Min(index, _domain.Count - 1);
    }
}

/// <summary>
/// Band scale: the distinct values of a domain laid out as bands across a range, from its lower end in domain order. A repeated value keeps the index of its
/// first occurrence, so the band count follows the distinct values (as with d3's InternMap).
/// </summary>
public sealed class ScaleBand<T> : IScale<T> where T : notnull
{
    private readonly Dictionary<T, int> _indices = new();
    private int _bandCount;
    private float? _maxBandWidth;
    private readonly float _rangeStart;
    private readonly float _rangeDiff;
    private float _paddingInner;
    private float _paddingOuter;

    public ScaleBand(IEnumerable<T> domain, (float Start, float End) range)
    {
        foreach (var value in domain)
        {
            _indices.TryAdd(value, _indices.Count);
        }
        _rangeStart = MathF.Min(range.Start, range.End);
        _rangeDiff = MathF.Abs(range.End - range.Start);
    }

    /// <summary>The number of bands: one per distinct domain value, or the band count when larger.</summary>
    internal int Len => Math.Max(_indices.Count, _bandCount);

    /// <summary>The width of a band: the range divided among the bands, less the inner padding, and no wider than <see cref="MaxBandWidth"/> when set.</summary>
    public float BandWidth()
    {
        var width = AvgWidth() * (1f - _paddingInner);
        return _maxBandWidth is { } max ? MathF.Min(width, max) : width;
    }

    /// <summary>Caps the band width, so a few bands in a wide range stay narrow; a band still starts where it would uncapped.</summary>
    public ScaleBand<T> MaxBandWidth(float width)
    {
        _maxBandWidth = width;
        return this;
    }

    /// <summary>The distance between the starts of two adjacent bands: the band width plus the inner padding. The whole range for a single band.</summary>
    public float Step() => Len <= 1 ? _rangeDiff : DisplayAvgWidth() * Ratio();

    /// <summary>Lays the range out for <paramref name="count"/> bands, the domain taking the leading ones in order. A count below the domain's length has no effect.</summary>
    public ScaleBand<T> BandCount(int count)
    {
        _bandCount = count;
        return this;
    }

    public ScaleBand<T> PaddingInner(float paddingInner)
    {
        _paddingInner = paddingInner;
        return this;
    }

    public ScaleBand<T> PaddingOuter(float paddingOuter)
    {
        _paddingOuter = paddingOuter;
        return this;
    }

    public float? Tick(T value)
    {
        if (!_indices.TryGetValue(value, out var index))
        {
            return null;
        }
        var domainLen = Len;

        // When there is only one element, place it in the center.
        if (domainLen == 1)
        {
            return _rangeStart + (_rangeDiff - BandWidth()) / 2f;
        }

        var avgWidth = DisplayAvgWidth();
        var paddingOuterWidth = AvgWidth() * _paddingOuter;
        return _rangeStart + index * avgWidth * Ratio() + paddingOuterWidth;
    }

    public int NearestIndex(float tick)
    {
        var domainLen = Len;
        if (domainLen <= 1)
        {
            return 0;
        }

        var avgWidth = DisplayAvgWidth();
        var paddingOuterWidth = AvgWidth() * _paddingOuter;
        var adjustedTick = tick - _rangeStart - paddingOuterWidth;
        var index = SaturatingCast.ToInt(MathF.Round(adjustedTick / (avgWidth * Ratio()), MidpointRounding.AwayFromZero));
        return Math.Min(Math.Max(index, 0), domainLen - 1);
    }

    private float AvgWidth()
    {
        var len = (float)Len;
        return len == 0f ? 0f : _rangeDiff / len;
    }

    private float Ratio() => 1f + _paddingInner / (Len - 1);

    private float DisplayAvgWidth()
    {
        var paddingOuterWidth = AvgWidth() * _paddingOuter;
        return (_rangeDiff - paddingOuterWidth * 2f) / Len;
    }
}
