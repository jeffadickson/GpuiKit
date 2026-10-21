using GpuiKit.Core.Theming;

namespace GpuiKit.Core.Tests;

// No Rust tests exist for colour parsing; expectations come from default-colors.json and
// hand-reading try_parse_color.
public class ThemeTests
{
    [Theory]
    [InlineData("#fff", 255, 255, 255, 255)]
    [InlineData("#0008", 0, 0, 0, 136)]
    [InlineData("#112233", 0x11, 0x22, 0x33, 255)]
    [InlineData("#11223344", 0x11, 0x22, 0x33, 0x44)]
    [InlineData("white", 255, 255, 255, 255)]
    [InlineData("neutral-100", 0xf5, 0xf5, 0xf5, 255)]
    [InlineData("neutral-50", 0xfa, 0xfa, 0xfa, 255)]
    public void ParsesColours(string input, int r, int g, int b, int a)
    {
        Assert.Equal(new Rgba((byte)r, (byte)g, (byte)b, (byte)a), ThemeColors.Parse(input));
    }

    [Fact]
    public void NameWithoutScaleUses500AndOpacityScalesAlpha()
    {
        Assert.Equal(ThemeColors.Parse("red-500"), ThemeColors.Parse("red"));
        Assert.Equal(128, ThemeColors.Parse("black/50").A);
    }

    [Theory]
    [InlineData("")]
    [InlineData("#12")]
    [InlineData("#zzzzzz")]
    [InlineData("nosuchcolor-100")]
    [InlineData("neutral-123")]
    [InlineData("white/101")]
    public void RejectsInvalidColours(string input)
    {
        Assert.False(ThemeColors.TryParse(input, out _));
    }

    [Fact]
    public void DefaultThemeHasLightAndDarkAndEveryColourResolves()
    {
        var set = ThemeSet.Default();
        Assert.Equal(new[] { ThemeMode.Light, ThemeMode.Dark }, set.Themes.Select(t => t.ThemeMode));
        foreach (var theme in set.Themes)
        {
            var errors = new List<string>();
            var colors = theme.Resolve(errors);
            Assert.Empty(errors);
            Assert.Equal(theme.Colors.Count, colors.Count);
            Assert.True(colors.ContainsKey("primary.background"));
        }
        Assert.Equal(new Rgba(255, 255, 255), set.Themes[0].Resolve()["background"]);
    }

    [Fact]
    public void ThirdPartyThemeFileLoads()
    {
        var set = ThemeSet.Load(Path.Combine(AppContext.BaseDirectory, "Data", "ayu.json"));
        Assert.Equal("Ayu", set.Name);
        Assert.Contains(set.Themes, t => t.Name == "Ayu Light");
        var errors = new List<string>();
        foreach (var t in set.Themes) t.Resolve(errors);
        Assert.Empty(errors);
    }

    [Fact]
    public void SemanticDefaultsMatchRust()
    {
        var t = new SemanticTokens();
        Assert.Equal(6, t.Radius.Md);
        Assert.Equal(12, t.Spacing.Md);
        Assert.Equal(new TextStyleToken(14, 20), t.Typography.Sm);
        Assert.Equal(new ShadowToken(0, 4, 8, -2), t.Shadow.Md);
    }
}

public class ColorOpsTests
{
    [Fact]
    public void DarkenScalesHslLightness()
    {
        // neutral-900 (#171717 = 23) darkened by 0.1: 23 * 0.9 = 20.7 -> 21 after 8-bit rounding
        Assert.Equal(new Rgba(21, 21, 21), new Rgba(0x17, 0x17, 0x17).Darken(0.1f));
        Assert.Equal(new Rgba(255, 255, 255).Darken(0.1f).R, new Rgba(255, 255, 255).Darken(0.1f).G);
    }

    [Fact]
    public void HslRoundTripsForSaturatedColours()
    {
        var c = new Rgba(200, 60, 90);
        var (h, s, l) = ColorOps.ToHsl(c);
        Assert.Equal(c, ColorOps.FromHsl(h, s, l, 255));
    }

    [Fact]
    public void OverCompositesAlpha()
    {
        var r = new Rgba(0, 0, 0, 128).Over(new Rgba(255, 255, 255));
        Assert.InRange(r.R, 126, 128);
        Assert.Equal(255, r.A);
        Assert.Equal(new Rgba(1, 2, 3), new Rgba(1, 2, 3).Over(new Rgba(9, 9, 9)));
    }

    [Fact]
    public void DerivedKeysAreAddedOnlyWhenMissing()
    {
        var colors = new Dictionary<string, Rgba>
        {
            ["background"] = new Rgba(255, 255, 255),
            ["primary.background"] = new Rgba(23, 23, 23),
            ["secondary.background"] = new Rgba(200, 200, 200),
            ["secondary.hover.background"] = new Rgba(1, 1, 1),
        };
        var d = ThemeDerivation.WithDerived(colors, ThemeMode.Light);
        Assert.True(d.ContainsKey("primary.hover.background"));
        Assert.True(d.ContainsKey("primary.active.background"));
        Assert.Equal(new Rgba(1, 1, 1), d["secondary.hover.background"]);
        Assert.False(d.ContainsKey("danger.hover.background"));
    }
}
