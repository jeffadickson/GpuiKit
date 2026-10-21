namespace GpuiKit.Core.Theming;

// Port of the scalar parts of theme_tokens.rs. Colours are not duplicated here: the semantic colour
// palette lives in the theme JSON (see ThemeConfig). Values below are the Rust defaults, in px.

public sealed record RadiusTokens(double None = 0, double Sm = 3, double Md = 6, double Lg = 8, double Xl = 12, double Full = 9999);

public sealed record SpacingTokens(double Xxs = 2, double Xs = 4, double Sm = 8, double Md = 12, double Lg = 16, double Xl = 24, double Xxl = 32);

public sealed record TextStyleToken(double Size, double LineHeight, int Weight = 400);

public sealed record TypographyTokens
{
    public string Sans { get; init; } = "";
    public string Mono { get; init; } = OperatingSystem.IsWindows() ? "Consolas" : OperatingSystem.IsMacOS() ? "Menlo" : "DejaVu Sans Mono";
    public TextStyleToken Xs { get; init; } = new(12, 16);
    public TextStyleToken Sm { get; init; } = new(14, 20);
    public TextStyleToken Md { get; init; } = new(16, 24);
    public TextStyleToken Lg { get; init; } = new(18, 28);
    public TextStyleToken Xl { get; init; } = new(20, 28);
    public TextStyleToken MonoMd { get; init; } = new(13, 20);
}

/// <summary>A drop shadow (gpui <c>BoxShadow</c>, non-inset).</summary>
public sealed record ShadowToken(double OffsetX, double OffsetY, double Blur, double Spread);

public sealed record ShadowTokens
{
    public ShadowToken Sm { get; init; } = new(0, 1, 2, 0);
    public ShadowToken Md { get; init; } = new(0, 4, 8, -2);
    public ShadowToken Lg { get; init; } = new(0, 12, 24, -4);
}

public sealed record SemanticTokens
{
    public RadiusTokens Radius { get; init; } = new();
    public SpacingTokens Spacing { get; init; } = new();
    public TypographyTokens Typography { get; init; } = new();
    public ShadowTokens Shadow { get; init; } = new();
}
