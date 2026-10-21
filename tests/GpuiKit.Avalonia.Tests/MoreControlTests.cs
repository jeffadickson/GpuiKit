using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using GpuiKit.Avalonia.Controls;

namespace GpuiKit.Avalonia.Tests;

public class MoreControlTests
{
    private static Window Show(Control content)
    {
        var win = new Window { Width = 500, Height = 400, Content = content };
        win.Show();
        win.UpdateLayout();
        return win;
    }

    private static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [AvaloniaFact]
    public void RatingClampsAndClicksSetValue()
    {
        var r = new GkRating { Value = 99 };
        Show(r);
        Assert.Equal(5, r.Value); // clamped to Max
        var stars = r.GetVisualDescendants().OfType<Button>().ToList();
        Assert.Equal(5, stars.Count);
        Click(stars[1]);
        Assert.Equal(2, r.Value);
        Assert.Equal(new[] { "★", "★", "☆", "☆", "☆" }, r.GetVisualDescendants().OfType<Button>().Select(b => b.Content));
        Click(r.GetVisualDescendants().OfType<Button>().ElementAt(1));
        Assert.Equal(2, r.Value);            // AllowClear false: re-click keeps value
        r.AllowClear = true;
        Click(r.GetVisualDescendants().OfType<Button>().ElementAt(1));
        Assert.Equal(0, r.Value);
    }

    [AvaloniaFact]
    public void RatingLoweringMaxReclampsValue()
    {
        var r = new GkRating { Value = 5 };
        Show(r);
        r.Max = 3;
        Assert.Equal(3, r.Value);
        Assert.Equal(3, r.GetVisualDescendants().OfType<Button>().Count());
    }

    [AvaloniaFact]
    public void BreadcrumbLastCrumbIsCurrentAndOthersClick()
    {
        string? clicked = null;
        var b = new GkBreadcrumb
        {
            Items = new[]
            {
                new GkCrumb("Home", () => clicked = "Home"),
                new GkCrumb("Docs", () => clicked = "Docs"),
                new GkCrumb("Page"),
            },
        };
        Show(b);
        var buttons = b.GetVisualDescendants().OfType<Button>().ToList();
        Assert.Equal(new[] { "Home", "Docs" }, buttons.Select(x => x.Content));
        Assert.Equal("Page", b.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("gk-crumb-current")).Text);
        Assert.Equal(2, b.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Text == "/"));
        Click(buttons[1]);
        Assert.Equal("Docs", clicked);
    }

    [AvaloniaFact]
    public void StepperMarksDoneAndActiveSteps()
    {
        var s = new GkStepper { Steps = new[] { new GkStep("Account"), new GkStep("Plan", "Pick one"), new GkStep("Pay") }, Current = 1 };
        Show(s);
        var dots = s.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("gk-step-dot")).ToList();
        Assert.Equal(3, dots.Count);
        Assert.Contains("done", dots[0].Classes);
        Assert.Contains("active", dots[1].Classes);
        Assert.False(dots[2].Classes.Contains("done") || dots[2].Classes.Contains("active"));
        Assert.Equal("✓", ((TextBlock)dots[0].Child!).Text);
        Assert.Equal("2", ((TextBlock)dots[1].Child!).Text);

        s.Current = 3; // past the end: all complete
        dots = s.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("gk-step-dot")).ToList();
        Assert.All(dots, d => Assert.Contains("done", d.Classes));
    }

    [AvaloniaFact]
    public void TagRaisesRemovedWhenRemovable()
    {
        var removed = 0;
        var t = new GkTag { Content = "rust", IsRemovable = true };
        t.Removed += (_, _) => removed++;
        Show(t);
        var x = t.GetVisualDescendants().OfType<Button>().Single();
        Assert.True(x.IsVisible);
        Click(x);
        Assert.Equal(1, removed);

        var plain = new GkTag { Content = "c#" };
        Show(plain);
        Assert.False(plain.GetVisualDescendants().OfType<Button>().Single().IsVisible);
    }

    [AvaloniaFact]
    public void SheetOpensInOverlayAnchoredToSideAndEscapeCloses()
    {
        var content = new TextBlock { Text = "Settings" };
        var sheet = new GkSheet { Title = "Panel", Side = GkSheetSide.Left, Size = 300, Content = content };
        var win = Show(new StackPanel { Children = { sheet } });

        sheet.IsOpen = true;
        win.UpdateLayout();
        var panel = win.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("gk-sheet"));
        Assert.Equal(300, panel.Width);
        Assert.Equal(global::Avalonia.Layout.HorizontalAlignment.Left, panel.HorizontalAlignment);
        Assert.Contains(":left", panel.Classes);

        win.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(sheet.IsOpen);
        Assert.Same(content, sheet.Content);
        Assert.Same(sheet, content.Parent);
    }

    [AvaloniaFact]
    public void KbdAndEmptyRender()
    {
        var empty = new GkEmpty { Title = "No results", Description = "Try another search", Content = new GkKbd { Content = "Ctrl K" } };
        var win = Show(empty);
        var texts = win.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("No results", texts);
        Assert.Contains("Try another search", texts);
        Assert.NotEmpty(empty.GetVisualDescendants().OfType<GkKbd>());
    }
}
