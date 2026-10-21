using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using GpuiKit.Avalonia.Controls;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Tests;

public class CompositeTests
{
    private static Window Show(Control content)
    {
        var win = new Window { Width = 500, Height = 400, Content = content };
        win.Show();
        win.UpdateLayout();
        return win;
    }

    private static string[] ButtonLabels(Control c) =>
        c.GetVisualDescendants().OfType<Button>().Select(b => b.Content?.ToString() ?? "").ToArray();

    [AvaloniaFact]
    public void PaginationRendersItemsFromTheCoreModel()
    {
        var p = new GkPagination { CurrentPage = 5, TotalPages = 10, VisiblePages = 7 };
        Show(p);
        // ‹ 1 … 3 4 5 6 7 … 10 ›  (matches the Rust test creates_pages_and_navigable_ellipsis_ranges)
        Assert.Equal(new[] { "<", "1", "3", "4", "5", "6", "7", "10", ">" }, ButtonLabels(p));
        Assert.Equal(2, p.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Text == "…"));
    }

    [AvaloniaFact]
    public void PaginationClickChangesCurrentPageAndRebuilds()
    {
        var p = new GkPagination { CurrentPage = 1, TotalPages = 5 };
        Show(p);
        var next = p.GetVisualDescendants().OfType<Button>().Last();
        next.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(2, p.CurrentPage);

        var prev = p.GetVisualDescendants().OfType<Button>().First();
        Assert.True(prev.IsEnabled);
        p.CurrentPage = 1;
        prev = p.GetVisualDescendants().OfType<Button>().First();
        Assert.False(prev.IsEnabled);
    }

    [AvaloniaFact]
    public void PaginationClampsOutOfRangeCurrentPageForDisplay()
    {
        var p = new GkPagination { CurrentPage = 99, TotalPages = 3 };
        Show(p);
        var current = p.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("current"));
        Assert.Equal("3", current.Content);
    }

    [AvaloniaFact]
    public void TimeFieldTypesDigitsAndStepsWithKeys()
    {
        var f = new GkTimeField { Precision = TimePrecision.Second };
        var win = Show(f);
        f.Focus();
        foreach (var key in new[] { PhysicalKey.Digit0, PhysicalKey.Digit9, PhysicalKey.Digit3, PhysicalKey.Digit0, PhysicalKey.Digit1, PhysicalKey.Digit5 })
        {
            win.KeyPressQwerty(key, RawInputModifiers.None);
            win.KeyReleaseQwerty(key, RawInputModifiers.None);
        }
        Assert.Equal(new TimeOnly(9, 30, 15), f.Time);
        Assert.Equal(TimeSegment.Second, f.SelectedSegment);

        win.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
        Assert.Equal(new TimeOnly(9, 30, 16), f.Time);
    }

    [AvaloniaFact]
    public void TimeFieldShowsTwelveHourLabelsAndPeriod()
    {
        var f = new GkTimeField { HourCycle = HourCycle.H12, Time = new TimeOnly(15, 5) };
        Show(f);
        var texts = f.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
        Assert.Equal(new[] { "03", ":", "05", "PM" }, texts);
    }

    [AvaloniaFact]
    public void TimeFieldExternalTimeSyncsToDisplay()
    {
        var f = new GkTimeField();
        Show(f);
        f.Time = new TimeOnly(7, 45);
        var texts = f.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
        Assert.Equal(new[] { "07", ":", "45" }, texts);
    }

    [AvaloniaFact]
    public void ToasterShowsAutoDismissesAndRemoves()
    {
        var win = Show(new Border());
        var toaster = new GkToaster(win);
        var id = toaster.Show(new GkToast("Saved", "ok", GkVariant.Success, TimeSpan.FromSeconds(1)));
        Assert.Equal(1, toaster.Count);
        Assert.Equal(ToastTransitionStatus.Starting, toaster.Statuses.Single().Status);

        toaster.Tick(500);                      // enter completes (400ms)
        Assert.Equal(ToastTransitionStatus.Present, toaster.Statuses.Single().Status);
        toaster.Tick(2000);                     // timeout elapsed -> ending
        Assert.Equal(ToastTransitionStatus.Ending, toaster.Statuses.Single().Status);
        toaster.Tick(2300);                     // exit (200ms) elapsed -> removed
        Assert.Equal(0, toaster.Count);
    }

    [AvaloniaFact]
    public void ToasterReplacesSameIdAndRespectsLimit()
    {
        var win = Show(new Border());
        var toaster = new GkToaster(win, limit: 2);
        toaster.Show(new GkToast("one"), "a");
        toaster.Show(new GkToast("two"), "b");
        toaster.Show(new GkToast("three"), "c");
        toaster.Show(new GkToast("three again"), "c");
        Assert.Equal(3, toaster.Count);       // replaced, not duplicated
        var overlay = win.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("gk-toast")).ToList();
        Assert.Equal(2, overlay.Count);       // limit 2 visible
        Assert.True(toaster.Dismiss("c"));
        Assert.False(toaster.Dismiss("c"));
    }
}
