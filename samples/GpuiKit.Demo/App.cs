using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using GpuiKit.Avalonia.Theming;
using GpuiKit.Core.Theming;

namespace GpuiKit.Demo;

public class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(new Uri("avares://GpuiKit.Avalonia/"))
        {
            Source = new Uri("avares://GpuiKit.Avalonia/Controls/GkControls.axaml"),
        });
        GkThemeManager.Apply(this, ThemeSet.Default());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
