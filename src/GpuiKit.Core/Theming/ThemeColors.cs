using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace GpuiKit.Core.Theming;

/// <summary>8-bit sRGB colour with alpha. UI-framework neutral.</summary>
public readonly record struct Rgba(byte R, byte G, byte B, byte A = 255)
{
    public static Rgba Transparent => new(0, 0, 0, 0);

    /// <summary>Multiplies alpha by <paramref name="factor"/> (gpui <c>Hsla::opacity</c>).</summary>
    public Rgba WithOpacity(float factor) =>
        this with { A = (byte)Math.Clamp((int)Math.Round(A * factor), 0, 255) };

    public override string ToString() => $"#{R:x2}{G:x2}{B:x2}{A:x2}";
}

/// <summary>
/// Port of <c>try_parse_color</c> (theme/color.rs): "#rgb[a]" / "#rrggbb[aa]", or "name[-scale][/opacity]"
/// resolved against the shadcn palette in <c>default-colors.json</c> (default scale 500).
/// </summary>
public static class ThemeColors
{
    private static readonly Lazy<Dictionary<string, Dictionary<int, Rgba>>> Palette = new(LoadPalette);

    public static Rgba Parse(string color)
    {
        if (!TryParse(color, out var rgba))
        {
            throw new FormatException($"Invalid theme colour '{color}'.");
        }
        return rgba;
    }

    public static bool TryParse(string color, out Rgba rgba)
    {
        rgba = default;
        if (string.IsNullOrEmpty(color))
        {
            return false;
        }
        if (color[0] == '#')
        {
            return TryParseHex(color.AsSpan(1), out rgba);
        }

        // name[-scale][/opacity]  (same small state machine as Rust: '-' only splits the name once)
        string name;
        int? scale = null;
        float? opacity = null;
        var slash = color.IndexOf('/');
        var head = slash >= 0 ? color[..slash] : color;
        if (slash >= 0)
        {
            if (!float.TryParse(color[(slash + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var o))
            {
                return false; // Rust: opacity parse failure leaves None; treat as invalid here (see PORTING-NOTES)
            }
            opacity = o;
        }
        var dash = head.IndexOf('-');
        if (dash >= 0)
        {
            name = head[..dash];
            scale = int.TryParse(head[(dash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var s) ? s : null;
        }
        else
        {
            name = head;
        }
        if (name.Length == 0)
        {
            return false;
        }

        if (name == "black")
        {
            rgba = new Rgba(0, 0, 0);
        }
        else if (name == "white")
        {
            rgba = new Rgba(255, 255, 255);
        }
        else if (Palette.Value.TryGetValue(name, out var scales) && scales.TryGetValue(scale ?? 500, out var c))
        {
            rgba = c;
        }
        else
        {
            return false;
        }

        if (opacity is { } op)
        {
            if (op > 100f)
            {
                return false;
            }
            rgba = rgba.WithOpacity(op / 100f);
        }
        return true;
    }

    private static bool TryParseHex(ReadOnlySpan<char> hex, out Rgba rgba)
    {
        rgba = default;
        static bool Nibble(char c, out int v) => (v = Uri.IsHexDigit(c) ? Convert.ToInt32(c.ToString(), 16) : -1) >= 0;

        switch (hex.Length)
        {
            case 3 or 4:
            {
                Span<int> n = stackalloc int[4] { 15, 15, 15, 15 };
                for (var i = 0; i < hex.Length; i++)
                {
                    if (!Nibble(hex[i], out n[i])) return false;
                }
                rgba = new Rgba((byte)(n[0] * 17), (byte)(n[1] * 17), (byte)(n[2] * 17), (byte)(n[3] * 17));
                return true;
            }
            case 6 or 8:
            {
                Span<int> b = stackalloc int[4] { 0, 0, 0, 255 };
                for (var i = 0; i < hex.Length / 2; i++)
                {
                    if (!Nibble(hex[2 * i], out var hi) || !Nibble(hex[2 * i + 1], out var lo)) return false;
                    b[i] = hi * 16 + lo;
                }
                rgba = new Rgba((byte)b[0], (byte)b[1], (byte)b[2], (byte)b[3]);
                return true;
            }
            default:
                return false;
        }
    }

    private static Dictionary<string, Dictionary<int, Rgba>> LoadPalette()
    {
        var asm = typeof(ThemeColors).Assembly;
        var resource = asm.GetManifestResourceNames().Single(n => n.EndsWith("default-colors.json", StringComparison.Ordinal));
        using var stream = asm.GetManifestResourceStream(resource)!;
        using var doc = JsonDocument.Parse(stream);
        var result = new Dictionary<string, Dictionary<int, Rgba>>();
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            if (prop.Value.ValueKind != JsonValueKind.Array)
            {
                continue; // "inherit", "_doc", "current", "transparent", and the black/white objects
            }
            var scales = new Dictionary<int, Rgba>();
            foreach (var entry in prop.Value.EnumerateArray())
            {
                scales[entry.GetProperty("scale").GetInt32()] = Parse(entry.GetProperty("hex").GetString()!);
            }
            result[prop.Name] = scales;
        }
        return result;
    }
}
