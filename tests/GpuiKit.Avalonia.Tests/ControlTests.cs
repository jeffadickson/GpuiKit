using Size = Avalonia.Size;
using Point = Avalonia.Point;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using GpuiKit.Avalonia.Controls;
using GpuiKit.Avalonia.Theming;
using GpuiKit.Core;
using GpuiKit.Core.Theming;

namespace GpuiKit.Avalonia.Tests;

public class ControlTests
{
    private static Window Show(Control content, double w = 500, double h = 400)
    {
        var win = new Window { Width = w, Height = h, Content = content };
        win.Show();
        return win;
    }

    [AvaloniaFact]
    public void ThemeBuildsLightAndDarkBrushesAndTokens()
    {
        var d = GkThemeManager.BuildDefault();
        Assert.True(d.ThemeDictionaries.ContainsKey(ThemeVariant.Light));
        Assert.True(d.ThemeDictionaries.ContainsKey(ThemeVariant.Dark));
        var light = (ResourceDictionary)d.ThemeDictionaries[ThemeVariant.Light];
        var brush = Assert.IsType<SolidColorBrush>(light["GkPrimaryBackground"]);
        Assert.Equal(Color.FromRgb(0x17, 0x17, 0x17), brush.Color); // neutral-900
        Assert.True(light.ContainsKey("GkPrimaryHoverBackground")); // derived
        Assert.True(light.ContainsKey("GkDangerActiveBackground")); // derived
        Assert.Equal(new CornerRadius(6), d["GkRadiusMd"]);
    }

    [AvaloniaFact]
    public void KeyForMapsDottedThemeKeys()
    {
        Assert.Equal("GkPrimaryHoverBackground", GkThemeManager.KeyFor("primary.hover.background"));
        Assert.Equal("GkListActiveBorder", GkThemeManager.KeyFor("list.active.border"));
        Assert.Equal("GkInputBorder", GkThemeManager.KeyFor("input_border"));
    }

    [AvaloniaFact]
    public void ButtonUsesThemeColoursAndFollowsThemeVariant()
    {
        var button = new GkButton { Content = "Save" };
        var win = Show(button);
        var light = Assert.IsAssignableFrom<ISolidColorBrush>(button.Background);
        Assert.Equal(Color.FromRgb(0x17, 0x17, 0x17), light.Color);

        win.RequestedThemeVariant = ThemeVariant.Dark;
        win.UpdateLayout();
        var dark = Assert.IsAssignableFrom<ISolidColorBrush>(button.Background);
        Assert.NotEqual(light.Color, dark.Color);
    }

    [AvaloniaFact]
    public void ButtonVariantControlThemesApply()
    {
        var button = new GkButton { Content = "Delete" };
        button.Theme = (ControlTheme)Application.Current!.FindResource("GkButtonDanger")!;
        Show(button);
        var bg = Assert.IsAssignableFrom<ISolidColorBrush>(button.Background);
        Assert.Equal(ThemeColors.Parse("red-500").R, bg.Color.R);
    }

    [AvaloniaFact]
    public void ButtonClickRaisesCommand()
    {
        var clicked = 0;
        var button = new GkButton { Content = "Go", Command = new Cmd(() => clicked++) };
        var win = Show(button);
        button.Focus();
        win.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        win.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        Assert.Equal(1, clicked);
    }

    [AvaloniaFact]
    public void PopoverPlacesBelowTriggerAndFlipsAboveNearBottom()
    {
        var trigger = new GkButton { Content = "Open", Width = 80, Height = 30 };
        var pop = new GkPopover { Trigger = trigger, Content = new Border { Width = 100, Height = 60 }, Offset = 0 };
        var panel = new Canvas();
        Canvas.SetLeft(trigger, 100);
        Canvas.SetTop(trigger, 50);
        panel.Children.Add(trigger);
        var win = Show(panel);

        pop.IsOpen = true;
        win.UpdateLayout();
        Assert.Equal(Placement.Bottom, pop.ResolvedPlacement);
        Assert.Equal(80, pop.ResolvedBounds!.Value.Top, 1); // trigger bottom

        pop.IsOpen = false;
        Assert.Null(pop.ResolvedPlacement);

        Canvas.SetTop(trigger, 340); // bottom edge at 370 of 400: no room for 60px below
        win.UpdateLayout();
        pop.IsOpen = true;
        win.UpdateLayout();
        Assert.Equal(Placement.Top, pop.ResolvedPlacement);
        Assert.True(pop.ResolvedBounds!.Value.Bottom <= 340.5);
    }

    [AvaloniaFact]
    public void PopoverEscapeClosesAndContentIsReusable()
    {
        var trigger = new GkButton { Content = "T" };
        var content = new Border { Width = 50, Height = 20 };
        var pop = new GkPopover { Trigger = trigger, Content = content };
        var win = Show(trigger);

        pop.IsOpen = true;
        win.UpdateLayout();
        Assert.NotNull(content.Parent);
        Assert.NotNull(pop.ResolvedBounds);

        win.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(pop.IsOpen);
        Assert.Same(content, pop.Content);

        pop.IsOpen = true; // reopening works
        win.UpdateLayout();
        Assert.NotNull(pop.ResolvedBounds);
    }

    [AvaloniaFact]
    public void DialogOpensInOverlayAndEscapeCloses()
    {
        var content = new TextBlock { Text = "Are you sure?" };
        var dialog = new GkDialog { Title = "Confirm", Content = content };
        var win = Show(new StackPanel { Children = { dialog } });

        dialog.IsOpen = true;
        win.UpdateLayout();
        Assert.NotNull(content.Parent); // moved into the overlay
        Assert.NotSame(dialog, content.Parent);

        win.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(dialog.IsOpen);
        Assert.Same(content, dialog.Content);
        Assert.Same(dialog, content.Parent); // back in the dialog's own logical tree, out of the overlay
    }

    [AvaloniaFact]
    public void TableVirtualizesRows()
    {
        var items = Enumerable.Range(0, 10_000).Select(i => new Row(i, $"Name {i}")).ToList();
        var table = new GkTable { ItemsSource = items };
        table.Columns.Add(new DataGridTextColumn { Header = "Id", Binding = new global::Avalonia.Data.Binding(nameof(Row.Id)) });
        table.Columns.Add(new DataGridTextColumn { Header = "Name", Binding = new global::Avalonia.Data.Binding(nameof(Row.Name)) });
        var win = Show(table, 500, 300);
        win.UpdateLayout();

        var realized = table.GetVisualDescendants().OfType<DataGridRow>().Count();
        Assert.InRange(realized, 1, 60); // far fewer than 10,000
        Assert.Contains("gk-table", table.Classes);
        Assert.IsAssignableFrom<ISolidColorBrush>(table.Background);
    }

    private sealed record Row(int Id, string Name);

    private sealed class Cmd(Action a) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => a();
    }
}

public class OverlayLayoutTests
{
    private static Window Show(Control content, double w = 600, double h = 400)
    {
        var win = new Window { Width = w, Height = h, Content = content };
        win.Show();
        win.UpdateLayout();
        return win;
    }

    [AvaloniaFact]
    public void DialogScrimCoversTheWholeWindowAndPanelIsCentred()
    {
        var dialog = new GkDialog { Title = "T", Content = new TextBlock { Text = "x" }, DialogWidth = 200 };
        var win = Show(new StackPanel { Children = { dialog } });
        dialog.IsOpen = true;
        win.UpdateLayout();

        var scrim = win.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("gk-scrim"));
        Assert.Equal(600, scrim.Bounds.Width, 1);
        Assert.Equal(400, scrim.Bounds.Height, 1);
        var panel = win.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("gk-dialog"));
        var centre = panel.TranslatePoint(new Point(panel.Bounds.Width / 2, panel.Bounds.Height / 2), win)!.Value;
        Assert.Equal(300, centre.X, 1);
        Assert.Equal(200, centre.Y, 1);
    }

    [AvaloniaFact]
    public void FillTopLevelSizesTheHostToTheClientAreaAndCanBeDisposed()
    {
        // NOTE: resize-tracking is NOT tested. ClientSize is read-only here and the headless window does not re-flow after Show(),
        // so a resize cannot be simulated; it is verified by reading the code only (see PORTING-NOTES.md).
        var win = Show(new Border());
        var host = new Border();
        var fill = GkOverlay.FillTopLevel(host, win);
        Assert.Equal(600, host.Width);
        Assert.Equal(400, host.Height);
        fill.Dispose();   // must not throw, and is idempotent
        fill.Dispose();
    }

    [AvaloniaFact]
    public void SheetFillsItsEdgeOfTheWindow()
    {
        var sheet = new GkSheet { Side = GkSheetSide.Right, Size = 250, Content = new TextBlock { Text = "x" } };
        var win = Show(new StackPanel { Children = { sheet } });
        sheet.IsOpen = true;
        win.UpdateLayout();
        var panel = win.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("gk-sheet"));
        var topLeft = panel.TranslatePoint(default, win)!.Value;
        Assert.Equal(350, topLeft.X, 1);              // 600 - 250
        Assert.Equal(0, topLeft.Y, 1);
        Assert.Equal(400, panel.Bounds.Height, 1);    // full height
    }

    [AvaloniaFact]
    public void DialogButtonLabelsKeepTheirOwnForeground()
    {
        // Regression: a "Border.gk-dialog TextBlock" style used to recolour button labels to the popover foreground.
        var button = new GkButton { Content = "OK" };
        var dialog = new GkDialog { Content = button };
        var win = Show(new StackPanel { Children = { dialog } });
        dialog.IsOpen = true;
        win.UpdateLayout();
        var label = button.GetVisualDescendants().OfType<TextBlock>().Single();
        var fg = Assert.IsAssignableFrom<ISolidColorBrush>(label.Foreground);
        var primaryFg = Assert.IsAssignableFrom<ISolidColorBrush>(button.Foreground);
        Assert.Equal(primaryFg.Color, fg.Color);
    }

    [AvaloniaFact]
    public void ToastHostDoesNotBlockClicksOnTheAppBelow()
    {
        var win = Show(new Border());
        var toaster = new GkToaster(win);
        toaster.Show(new GkToast("Hi"));
        win.UpdateLayout();
        var toast = win.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("gk-toast"));
        // the toast sits bottom-right inside the window
        var p = toast.TranslatePoint(default, win)!.Value;
        Assert.True(p.X > 600 - 400 && p.Y > 400 - 150, $"toast at {p}");
        // a point in the middle of the window hits the app content, not the toast host
        var hit = win.InputHitTest(new Point(100, 100));
        Assert.DoesNotContain((hit as Visual)?.GetSelfAndVisualAncestors().OfType<Border>() ?? Enumerable.Empty<Border>(), b => b.Classes.Contains("gk-toast"));
    }
}
