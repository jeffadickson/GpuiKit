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
