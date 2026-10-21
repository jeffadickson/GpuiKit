using Avalonia;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using GpuiKit.Avalonia.Theming;
using GpuiKit.Core.Theming;

[assembly: AvaloniaTestApplication(typeof(GpuiKit.Integrations.Tests.TestApp))]

namespace GpuiKit.Integrations.Tests;

public class TestApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(new Uri("avares://GpuiKit.Avalonia/")) { Source = new Uri("avares://GpuiKit.Avalonia/Controls/GkControls.axaml") });
        GpuiKit.Integrations.GkIntegrationStyles.Register(this);
        GkThemeManager.Apply(this, ThemeSet.Default());
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
