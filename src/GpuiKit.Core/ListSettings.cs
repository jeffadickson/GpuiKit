using System.Text.Json.Serialization;

namespace GpuiKit.Core;

/// <summary>Global settings for list presentation. JSON: <c>{"active_highlight": bool}</c>.</summary>
public sealed record ListSettings
{
    /// <summary>Whether list items use the active highlight style by default.</summary>
    [JsonPropertyName("active_highlight")]
    public bool ActiveHighlight { get; init; } = true;
}
