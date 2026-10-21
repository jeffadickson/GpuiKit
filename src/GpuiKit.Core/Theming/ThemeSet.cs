using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GpuiKit.Core.Theming;

public enum ThemeMode
{
    Light,
    Dark,
}

/// <summary>One theme variant from a theme JSON file (<c>themes/*.json</c>).</summary>
public sealed class ThemeConfig
{
    [JsonPropertyName("name")] public string Name { get; init; } = "";

    [JsonPropertyName("mode")] public string Mode { get; init; } = "light";

    [JsonPropertyName("is_default")] public bool IsDefault { get; init; }

    /// <summary>Dotted keys ("primary.hover.background") to colour strings. Not every key is present.</summary>
    [JsonPropertyName("colors")] public Dictionary<string, string> Colors { get; init; } = new();

    public ThemeMode ThemeMode => Mode == "dark" ? ThemeMode.Dark : ThemeMode.Light;

    /// <summary>Parses every colour. Keys whose value fails to parse are skipped and reported in <paramref name="errors"/>.</summary>
    public Dictionary<string, Rgba> Resolve(ICollection<string>? errors = null)
    {
        var result = new Dictionary<string, Rgba>(Colors.Count);
        foreach (var (key, value) in Colors)
        {
            if (ThemeColors.TryParse(value, out var rgba))
            {
                result[key] = rgba;
            }
            else
            {
                errors?.Add($"{Name}: {key} = '{value}'");
            }
        }
        return result;
    }
}

/// <summary>A theme file: a named set of variants (usually one light, one dark).</summary>
public sealed class ThemeSet
{
    [JsonPropertyName("name")] public string Name { get; init; } = "";

    [JsonPropertyName("author")] public string? Author { get; init; }

    [JsonPropertyName("themes")] public List<ThemeConfig> Themes { get; init; } = new();

    public static ThemeSet Parse(string json) =>
        JsonSerializer.Deserialize<ThemeSet>(json) ?? throw new JsonException("Empty theme file.");

    public static ThemeSet Load(string path) => Parse(File.ReadAllText(path));

    /// <summary>The bundled Default Light / Default Dark theme (from <c>default-theme.json</c>).</summary>
    public static ThemeSet Default()
    {
        var asm = typeof(ThemeSet).Assembly;
        var name = asm.GetManifestResourceNames().Single(n => n.EndsWith("default-theme.json", StringComparison.Ordinal));
        using var reader = new StreamReader(asm.GetManifestResourceStream(name)!);
        return Parse(reader.ReadToEnd());
    }
}
