namespace GpuiKit.Core;

/// <summary>
/// Stand-in for Rust's <c>Option&lt;T&gt;</c>. Needed because <c>T?</c> cannot distinguish
/// "no value" from <c>default</c> for unconstrained generics (e.g. <c>int</c> 0).
/// </summary>
public readonly struct Option<T> : IEquatable<Option<T>>
{
    private readonly T _value;

    private Option(T value)
    {
        _value = value;
        HasValue = true;
    }

    public bool HasValue { get; }

    /// <summary>The wrapped value. Throws when <see cref="HasValue"/> is false.</summary>
    public T Value => HasValue ? _value : throw new InvalidOperationException("Option has no value.");

    public static Option<T> None => default;

    public static Option<T> Some(T value) => new(value);

    public bool Equals(Option<T> other) =>
        HasValue == other.HasValue && (!HasValue || EqualityComparer<T>.Default.Equals(_value, other._value));

    public override bool Equals(object? obj) => obj is Option<T> o && Equals(o);

    public override int GetHashCode() => HasValue ? EqualityComparer<T>.Default.GetHashCode(_value!) : 0;

    public static bool operator ==(Option<T> a, Option<T> b) => a.Equals(b);

    public static bool operator !=(Option<T> a, Option<T> b) => !a.Equals(b);

    public override string ToString() => HasValue ? $"Some({_value})" : "None";
}

public static class Option
{
    public static Option<T> Some<T>(T value) => Option<T>.Some(value);
}
