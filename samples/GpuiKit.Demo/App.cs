using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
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
        GpuiKit.Integrations.GkIntegrationStyles.Register(this);
        GkThemeManager.Apply(this, ThemeSet.Default());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            desktop.MainWindow = window;
            // `--screenshot out.png [dark]` renders the window with Avalonia's own renderer, then exits.
            var args = desktop.Args ?? Array.Empty<string>();
            var i = Array.IndexOf(args, "--screenshot");
            if (i >= 0 && i + 1 < args.Length)
            {
                if (!args.Contains("overlays") && !args.Contains("tooltips")) window.Height = 3000; // taller than the gallery so one capture shows everything
                if (args.Contains("dark")) window.RequestedThemeVariant = ThemeVariant.Dark;
                window.Opened += async (_, _) =>
                {
                    await Task.Delay(800); // let layout, templates and animations settle
                    Dispatcher.UIThread.RunJobs();
                    // `overlays` captures the whole window with a dialog, toast and popover open instead of the gallery body.
                    var overlays = args.Contains("overlays");
                    if (args.Contains("tooltips"))
                    {
                        window.ScrollToTooltips();
                        await Task.Delay(300);
                        Dispatcher.UIThread.RunJobs();
                        window.OpenTooltipsForCapture();
                        await Task.Delay(400);
                        Dispatcher.UIThread.RunJobs();
                    }
                    if (overlays)
                    {
                        window.OpenOverlaysForCapture();
                        await Task.Delay(600);
                        Dispatcher.UIThread.RunJobs();
                    }
                    global::Avalonia.Controls.Control target = overlays || args.Contains("tooltips") ? window : window.Gallery; // full content height, independent of the screen size
                    var size = new PixelSize((int)Math.Ceiling(target.Bounds.Width), (int)Math.Ceiling(target.Bounds.Height));
                    using var bitmap = new RenderTargetBitmap(size);
                    bitmap.Render(target);
                    using (var fs = File.Create(args[i + 1])) bitmap.Save(fs, new PngBitmapEncoderOptions());
                    desktop.Shutdown();
                };
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
