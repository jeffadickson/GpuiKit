using System.Text.Json;
using System.Text.Json.Serialization;

namespace GpuiKit.Core;

/// <summary>
/// Serializes enum members as their exact lowercase names ("top"). Strict like serde's
/// <c>#[serde(rename)]</c>: case-sensitive, strings only. (System.Text.Json's built-in enum
/// converter matches names case-insensitively, so it cannot be used.)
/// </summary>
public sealed class LowerCaseEnumConverter<TEnum> : JsonConverter<TEnum> where TEnum : struct, Enum
{
    private static readonly Dictionary<string, TEnum> ByName =
        Enum.GetValues<TEnum>().ToDictionary(v => v.ToString().ToLowerInvariant());

    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String
            && reader.GetString() is { } s
            && ByName.TryGetValue(s, out var value))
        {
            return value;
        }
        throw new JsonException($"Invalid {typeof(TEnum).Name} value; expected one of: {string.Join(", ", ByName.Keys)}.");
    }

    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString().ToLowerInvariant());
}

public enum Axis
{
    Horizontal,
    Vertical,
}

/// <summary>Placement of an element. JSON: "top" | "bottom" | "left" | "right".</summary>
[JsonConverter(typeof(LowerCaseEnumConverter<Placement>))]
public enum Placement
{
    Top,
    Bottom,
    Left,
    Right,
}

public static class PlacementExt
{
    public static bool IsHorizontal(this Placement p) => p is Placement.Left or Placement.Right;

    public static bool IsVertical(this Placement p) => p is Placement.Top or Placement.Bottom;

    public static Axis Axis(this Placement p) => p.IsVertical() ? Core.Axis.Vertical : Core.Axis.Horizontal;

    /// <summary>Rust <c>Display</c>: "Top", "Bottom", "Left", "Right".</summary>
    public static string Display(this Placement p) => p.ToString();
}

/// <summary>Left or right side. JSON: "left" | "right".</summary>
[JsonConverter(typeof(LowerCaseEnumConverter<Side>))]
public enum Side
{
    Left,
    Right,
}

public static class SideExt
{
    public static bool IsLeft(this Side s) => s == Side.Left;

    public static bool IsRight(this Side s) => s == Side.Right;
}

public static class AxisExt
{
    public static bool IsHorizontal(this Axis a) => a == Axis.Horizontal;

    public static bool IsVertical(this Axis a) => a == Axis.Vertical;
}

/// <summary>
/// Edges of an element. JSON: <c>{"top","right","bottom","left"}</c>, all required (as with serde).
/// </summary>
public sealed record Edges<T>
{
    [JsonPropertyName("top"), JsonRequired] public T Top { get; init; } = default!;
    [JsonPropertyName("right"), JsonRequired] public T Right { get; init; } = default!;
    [JsonPropertyName("bottom"), JsonRequired] public T Bottom { get; init; } = default!;
    [JsonPropertyName("left"), JsonRequired] public T Left { get; init; } = default!;

    public static Edges<T> All(T value) => new() { Top = value, Right = value, Bottom = value, Left = value };
}
