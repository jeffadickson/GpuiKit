using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using GpuiKit.Avalonia.Controls;

namespace GpuiKit.Avalonia.Tests;

public class ThemeIntegrityTests
{
    /// <summary>Every public Gk control type that is styled through a ControlTheme keyed by its own type.</summary>
    private static IEnumerable<Type> StyledControlTypes() =>
        typeof(GkButton).Assembly.GetTypes()
            .Where(t => t.IsPublic && !t.IsAbstract && t.Name.StartsWith("Gk", StringComparison.Ordinal) && typeof(Control).IsAssignableFrom(t))
            .Where(t => t != typeof(GkGauge) && t != typeof(GkTable)); // Gauge draws itself; Table reuses DataGrid's theme

    [AvaloniaFact]
    public void EveryGkControlTypeResolvesAValidControlTheme()
    {
        var app = Application.Current!;
        var missing = new List<string>();
        var broken = new List<string>();
        foreach (var type in StyledControlTypes())
        {
            try
            {
                if (!app.TryFindResource(type, app.ActualThemeVariant, out var theme) || theme is not ControlTheme)
                {
                    missing.Add(type.Name);
                }
            }
            catch (Exception ex)
            {
                broken.Add($"{type.Name}: {ex.Message}");
            }
        }
        Assert.True(broken.Count == 0, "ControlThemes that failed to build:\n" + string.Join("\n", broken));
        // Types that style via a Button theme key or have none are listed explicitly so a new control cannot be forgotten silently.
        var allowedWithoutOwnTheme = new HashSet<string> { "GkButton" };
        var unexpected = missing.Where(m => !allowedWithoutOwnTheme.Contains(m)).ToList();
        Assert.True(unexpected.Count == 0, "Controls without a ControlTheme keyed by type:\n" + string.Join("\n", unexpected));
    }

    [AvaloniaTheory]
    [InlineData("GkButtonPrimary")]
    [InlineData("GkButtonSecondary")]
    [InlineData("GkButtonDanger")]
    [InlineData("GkButtonGhost")]
    [InlineData("GkSeparator")]
    [InlineData("GkPlainToggle")]
    public void NamedControlThemesBuild(string key)
    {
        var app = Application.Current!;
        Assert.True(app.TryFindResource(key, app.ActualThemeVariant, out var theme));
        Assert.IsType<ControlTheme>(theme);
    }
}
