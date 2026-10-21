namespace GpuiKit.Core.Theming;

/// <summary>
/// Colour operations used by Rust's theme fallbacks (theme/color.rs <c>Colorize</c>) and the derived
/// hover/active colours in <c>apply_config</c>.
/// </summary>
public static class ColorOps
{
    /// <summary>Multiplies HSL lightness by <c>1 - factor</c> (Rust <c>darken</c>); alpha preserved.</summary>
    public static Rgba Darken(this Rgba c, float factor)
    {
        var (h, s, l) = ToHsl(c);
        l *= 1f - Math.Clamp(factor, 0f, 1f);
        return FromHsl(h, s, l, c.A);
    }

    /// <summary>
    /// <paramref name="top"/> composited over <paramref name="bottom"/> (source-over, in sRGB). Stands in for
    /// gpui <c>bottom.blend(top)</c>; gpui's source wasn't available, so exact rounding may differ.
    /// </summary>
    public static Rgba Over(this Rgba top, Rgba bottom)
    {
        var ta = top.A / 255f;
        var ba = bottom.A / 255f;
        var oa = ta + ba * (1 - ta);
        if (oa <= 0f) return Rgba.Transparent;
        byte Ch(byte t, byte b) => (byte)Math.Clamp((int)Math.Round((t * ta + b * ba * (1 - ta)) / oa), 0, 255);
        return new Rgba(Ch(top.R, bottom.R), Ch(top.G, bottom.G), Ch(top.B, bottom.B), (byte)Math.Round(oa * 255));
    }

    public static (float H, float S, float L) ToHsl(Rgba c)
    {
        float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2f;
        if (max == min) return (0f, 0f, l);
        var d = max - min;
        var s = l > 0.5f ? d / (2f - max - min) : d / (max + min);
        float h;
        if (max == r) h = (g - b) / d + (g < b ? 6f : 0f);
        else if (max == g) h = (b - r) / d + 2f;
        else h = (r - g) / d + 4f;
        return (h / 6f, s, l);
    }

    public static Rgba FromHsl(float h, float s, float l, byte alpha)
    {
        static float Hue(float p, float q, float t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1f / 6) return p + (q - p) * 6 * t;
            if (t < 0.5f) return q;
            if (t < 2f / 3) return p + (q - p) * (2f / 3 - t) * 6;
            return p;
        }
        float r, g, b;
        if (s == 0) { r = g = b = l; }
        else
        {
            var q = l < 0.5f ? l * (1 + s) : l + s - l * s;
            var p = 2 * l - q;
            r = Hue(p, q, h + 1f / 3); g = Hue(p, q, h); b = Hue(p, q, h - 1f / 3);
        }
        byte B(float v) => (byte)Math.Clamp((int)Math.Round(v * 255), 0, 255);
        return new Rgba(B(r), B(g), B(b), alpha);
    }
}

/// <summary>
/// Fills in the derived keys Rust computes when a theme omits them (schema.rs ~L787–950):
/// <c>X.hover.background = background.blend(X.opacity(0.9))</c> and
/// <c>X.active.background = X.darken(0.1 light | 0.2 dark)</c> for primary, secondary and danger.
/// Only these three families are covered so far; other fallbacks are not yet ported.
/// </summary>
public static class ThemeDerivation
{
    public static Dictionary<string, Rgba> WithDerived(Dictionary<string, Rgba> colors, ThemeMode mode)
    {
        var result = new Dictionary<string, Rgba>(colors);
        var activeDarken = mode == ThemeMode.Dark ? 0.2f : 0.1f;
        if (!colors.TryGetValue("background", out var background)) return result;

        foreach (var family in new[] { "primary", "secondary", "danger" })
        {
            if (!colors.TryGetValue($"{family}.background", out var baseColor)) continue;
            result.TryAdd($"{family}.hover.background", baseColor.WithOpacity(0.9f).Over(background));
            result.TryAdd($"{family}.active.background", baseColor.Darken(activeDarken));
        }
        return result;
    }
}
