using System.Globalization;

namespace GpuiKit.Core;

/// <summary>Float RGBA with channels 0..1 (gpui <c>Rgba</c>). Used where Rust truncates floats rather than rounding bytes.</summary>
public readonly record struct RgbaF(float R, float G, float B, float A);

/// <summary>Pure hex parsing/formatting from <c>color_picker.rs</c>.</summary>
public static class ColorPickerRules
{
    /// <summary>
    /// Parses <c>#rgb</c>, <c>#rgba</c>, <c>#rrggbb</c>, <c>#rrggbbaa</c>, with or without '#'. Rejects signs and non-hex
    /// characters (Rust's <c>from_str_radix</c> would accept a leading '+'). Port of <c>parse_hex</c>.
    /// </summary>
    public static RgbaF? ParseHex(string value)
    {
        if (value.StartsWith('#'))
        {
            value = value[1..];
        }
        foreach (var ch in value)
        {
            if (!Uri.IsHexDigit(ch) || ch > 'f')
            {
                return null;
            }
        }

        int width;
        bool hasAlpha;
        switch (value.Length)
        {
            case 3: width = 1; hasAlpha = false; break;
            case 4: width = 1; hasAlpha = true; break;
            case 6: width = 2; hasAlpha = false; break;
            case 8: width = 2; hasAlpha = true; break;
            default: return null;
        }

        float Component(int index)
        {
            var raw = int.Parse(value.AsSpan(index * width, width), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            // A single digit repeats itself rather than scaling, so #fff is white.
            if (width == 1)
            {
                raw *= 0x11;
            }
            return raw / 255f;
        }

        return new RgbaF(Component(0), Component(1), Component(2), hasAlpha ? Component(3) : 1f);
    }

    /// <summary>
    /// Formats as <c>#RRGGBB</c>, or <c>#RRGGBBAA</c> when translucent. Channels are truncated (<c>(v * 255) as u32</c>), not rounded,
    /// so 0.5 alpha is <c>7F</c>. Port of <c>hex_string</c>.
    /// </summary>
    public static string HexString(RgbaF c)
    {
        static uint Channel(float v) => v <= 0f || float.IsNaN(v) ? 0u : v >= 1f ? 255u : (uint)(v * 255f);
        return c.A < 1f
            ? $"#{Channel(c.R):X2}{Channel(c.G):X2}{Channel(c.B):X2}{Channel(c.A):X2}"
            : $"#{Channel(c.R):X2}{Channel(c.G):X2}{Channel(c.B):X2}";
    }
}
