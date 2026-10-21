using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.VisualTree;
using GpuiKit.Avalonia.Controls;

namespace GpuiKit.Avalonia.Tests;

public class InputTests
{
    private static Window Show(Control content, double w = 400, double h = 300)
    {
        var win = new Window { Width = w, Height = h, Content = content };
        win.Show();
        win.UpdateLayout();
        return win;
    }

    [AvaloniaFact]
    public void SwitchTogglesOnSpaceAndMovesThumb()
    {
        var sw = new GkSwitch();
        var win = Show(sw);
        var thumb = sw.GetVisualDescendants().OfType<global::Avalonia.Controls.Shapes.Ellipse>().Single(e => e.Name == "Thumb");
        Assert.Equal(HorizontalAlignment.Left, thumb.HorizontalAlignment);

        sw.Focus();
        win.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        win.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        win.UpdateLayout();
        Assert.True(sw.IsChecked);
        Assert.Equal(HorizontalAlignment.Right, thumb.HorizontalAlignment);
    }

    [AvaloniaFact]
    public void CheckBoxTickShowsOnlyWhenChecked()
    {
        var cb = new GkCheckBox { Content = "x" };
        Show(cb);
        var tick = cb.GetVisualDescendants().OfType<global::Avalonia.Controls.Shapes.Path>().Single();
        Assert.False(tick.IsVisible);
        cb.IsChecked = true;
        Assert.True(tick.IsVisible);
    }

    [AvaloniaFact]
    public void RadioButtonsInAGroupAreExclusive()
    {
        var a = new GkRadioButton { Content = "a", GroupName = "g", IsChecked = true };
        var b = new GkRadioButton { Content = "b", GroupName = "g" };
        Show(new StackPanel { Children = { a, b } });
        b.IsChecked = true;
        Assert.False(a.IsChecked);
        Assert.True(b.IsChecked);
    }

    [AvaloniaFact]
    public void SliderThumbAndFillFollowValue()
    {
        var s = new GkSlider { Minimum = 0, Maximum = 100, Value = 50, Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
        Show(s);
        var thumb = s.GetVisualDescendants().OfType<Thumb>().Single();
        var fill = s.GetVisualDescendants().OfType<RepeatButton>().First(r => r.Name == "PART_DecreaseButton");
        Assert.True(fill.Bounds.Width > 100 && fill.Bounds.Width < 160, $"fill width {fill.Bounds.Width}");
        Assert.True(thumb.Bounds.X > 100 && thumb.Bounds.X < 150, $"thumb x {thumb.Bounds.X}");

        s.Value = 100;
        s.UpdateLayout();
        Assert.True(fill.Bounds.Width > 230, $"full fill width {fill.Bounds.Width}");
    }

    [AvaloniaFact]
    public void ProgressBarIndicatorWidthMatchesValue()
    {
        var p = new GkProgressBar { Value = 25, Width = 200 };
        Show(p);
        var indicator = p.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Indicator");
        Assert.Equal(50, indicator.Bounds.Width, 1);
        p.Value = 100;
        p.UpdateLayout();
        Assert.Equal(200, indicator.Bounds.Width, 1);
    }

    [AvaloniaFact]
    public void TextBoxShowsPlaceholderOnlyWhenEmpty()
    {
        var tb = new GkTextBox { PlaceholderText = "Search" };
        Show(tb);
        var ph = tb.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_Watermark");
        Assert.True(ph.IsVisible);
        tb.Text = "hello";
        Assert.False(ph.IsVisible);
    }

    [AvaloniaFact]
    public void TabControlShowsSelectedContent()
    {
        var tabs = new GkTabControl
        {
            Items =
            {
                new GkTabItem { Header = "One", Content = new TextBlock { Text = "first" } },
                new GkTabItem { Header = "Two", Content = new TextBlock { Text = "second" } },
            },
        };
        Show(tabs);
        Assert.Equal(0, tabs.SelectedIndex);
        Assert.Equal("first", ((TextBlock)tabs.SelectedContent!).Text);
        tabs.SelectedIndex = 1;
        Assert.Equal("second", ((TextBlock)tabs.SelectedContent!).Text);
    }

    [AvaloniaFact]
    public void ExpanderTogglesContentVisibility()
    {
        var e = new GkExpander { Header = "h", Content = new TextBlock { Text = "body" } };
        Show(e);
        var body = e.GetVisualDescendants().OfType<Border>().First(b => b.Child is ContentPresenter);
        Assert.False(body.IsVisible);
        e.IsExpanded = true;
        Assert.True(body.IsVisible);
    }
}
