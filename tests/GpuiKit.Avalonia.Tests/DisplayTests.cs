using Avalonia.Headless;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using GpuiKit.Avalonia.Controls;
using GpuiKit.Core.Theming;

namespace GpuiKit.Avalonia.Tests;

public class DisplayTests
{
    private static Window Show(Control content)
    {
        var win = new Window { Width = 400, Height = 300, Content = content };
        win.Show();
        return win;
    }

    [AvaloniaTheory]
    [InlineData(GkVariant.Default, "primary")]
    [InlineData(GkVariant.Secondary, "secondary")]
    [InlineData(GkVariant.Success, "success")]
    [InlineData(GkVariant.Warning, "warning")]
    [InlineData(GkVariant.Danger, "danger")]
    [InlineData(GkVariant.Info, "info")]
    public void BadgeBackgroundMatchesVariantToken(GkVariant variant, string token)
    {
        var badge = new GkBadge { Content = "x", Variant = variant };
        Show(badge);
        var bg = Assert.IsAssignableFrom<ISolidColorBrush>(badge.Background);
        var expected = ThemeSet.Default().Themes[0].Resolve()[$"{token}.background"];
        Assert.Equal(Color.FromArgb(expected.A, expected.R, expected.G, expected.B), bg.Color);
    }

    [AvaloniaFact]
    public void BadgeOutlineIsTransparentWithBorder()
    {
        var badge = new GkBadge { Content = "x", Variant = GkVariant.Outline };
        Show(badge);
        Assert.Equal(Colors.Transparent, Assert.IsAssignableFrom<ISolidColorBrush>(badge.Background).Color);
        Assert.NotEqual(Colors.Transparent, Assert.IsAssignableFrom<ISolidColorBrush>(badge.BorderBrush).Color);
    }

    [AvaloniaFact]
    public void ChangingVariantReplacesThePreviousPseudoClass()
    {
        var badge = new GkBadge { Variant = GkVariant.Success };
        Assert.Contains(":success", badge.Classes);
        badge.Variant = GkVariant.Danger;
        Assert.DoesNotContain(":success", badge.Classes);
        Assert.Contains(":danger", badge.Classes);
    }

    [AvaloniaFact]
    public void AlertShowsTitleOnlyWhenSet()
    {
        var withTitle = new GkAlert { Title = "Heads up", Content = "body" };
        var without = new GkAlert { Content = "body" };
        var win = Show(new StackPanel { Children = { withTitle, without } });
        win.UpdateLayout();
        var titles = win.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "PART_Title").ToList();
        Assert.Equal(2, titles.Count);
        Assert.True(titles[0].IsVisible);
        Assert.False(titles[1].IsVisible);
    }

    [AvaloniaTheory]
    [InlineData("Ada Lovelace", "AL")]
    [InlineData("ada", "A")]
    [InlineData("  grace   brewster  murray hopper ", "GH")]
    [InlineData("", "?")]
    [InlineData(null, "?")]
    public void AvatarInitials(string? name, string expected)
    {
        Assert.Equal(expected, GkAvatar.InitialsOf(name));
        var avatar = new GkAvatar { DisplayName = name };
        Assert.Equal(expected, avatar.Initials);
    }

    [AvaloniaFact]
    public void GaugeFractionClampsAndPicksThresholdColour()
    {
        var g = new GkGauge { Minimum = 0, Maximum = 200, Value = 50 };
        Assert.Equal(0.25, g.Fraction, 6);
        Assert.Equal("GkSuccessBackground", g.ValueBrushKey);
        g.Value = 140; // 0.70
        Assert.Equal("GkWarningBackground", g.ValueBrushKey);
        g.Value = 190; // 0.95
        Assert.Equal("GkDangerBackground", g.ValueBrushKey);
        g.Value = 999;
        Assert.Equal(1.0, g.Fraction);
        g.Value = -5;
        Assert.Equal(0.0, g.Fraction);
        g.Maximum = g.Minimum; // empty range must not divide by zero
        Assert.Equal(0.0, g.Fraction);
    }

    [AvaloniaFact]
    public void GaugeMeasuresAndLaysOut()  // headless has no renderer, so pixels are NOT checked
    {
        var g = new GkGauge { Value = 70, Width = 200 };
        var win = Show(g);
        win.UpdateLayout();
        Assert.True(g.Bounds.Width > 0 && g.Bounds.Height > 0);
        Assert.Equal(200, g.Bounds.Width);
        Assert.True(g.Bounds.Height >= 100); // semicircle: ~width/2
    }

    [AvaloniaFact]
    public void SkeletonSpinnerCardGetTemplates()
    {
        var card = new GkCard { Title = "T", Content = "c" };
        var skeleton = new GkSkeleton { Width = 100 };
        var spinner = new GkSpinner();
        var win = Show(new StackPanel { Children = { card, skeleton, spinner } });
        win.UpdateLayout();
        Assert.NotEmpty(card.GetVisualDescendants().OfType<Border>());
        Assert.NotEmpty(skeleton.GetVisualDescendants().OfType<Border>());
        Assert.NotEmpty(spinner.GetVisualDescendants().OfType<global::Avalonia.Controls.Shapes.Arc>());
        Assert.Contains(":spinning", spinner.Classes);
        spinner.IsSpinning = false;
        Assert.DoesNotContain(":spinning", spinner.Classes);
    }
}
