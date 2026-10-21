using Avalonia;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;

namespace GpuiKit.Integrations;

/// <summary>
/// Registers the third-party control themes the integrations depend on (AvaloniaEdit's Fluent theme and Dock's Fluent theme).
/// Call <see cref="Register"/> once at startup, after the Fluent theme and before showing windows.
/// </summary>
public static class GkIntegrationStyles
{
    private static readonly string[] Sources =
    {
        "avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml",
    };

    public static void Register(Application app)
    {
        foreach (var source in Sources)
        {
            if (!app.Styles.OfType<StyleInclude>().Any(s => s.Source?.ToString() == source))
            {
                app.Styles.Add(new StyleInclude(new Uri(source)) { Source = new Uri(source) });
            }
        }
    }
}
