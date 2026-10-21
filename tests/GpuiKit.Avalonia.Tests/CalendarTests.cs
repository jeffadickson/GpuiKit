using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using GpuiKit.Avalonia.Controls;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Tests;

public class CalendarTests
{
    private static Window Show(Control content)
    {
        var win = new Window { Width = 500, Height = 500, Content = content };
        win.Show();
        win.UpdateLayout();
        return win;
    }

    private static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static List<Button> Days(Control c) => c.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("gk-cal-day")).ToList();

    [AvaloniaFact]
    public void CalendarShowsWholeWeeksForTheMonth()
    {
        var cal = new GkCalendar { FirstDayOfWeek = DayOfWeek.Sunday };
        Show(cal);
        cal.ShowMonth(2026, 10);
        var days = Days(cal);
        Assert.Equal(35, days.Count); // 5 weeks, per the Core layout test
        Assert.Equal("27", days[0].Content);                      // Sep 27
        Assert.Contains("outside", days[0].Classes);
        Assert.Equal("1", days[4].Content);
        Assert.DoesNotContain("outside", days[4].Classes);
        Assert.Equal(4, days.Count(b => b.Classes.Contains("outside")));  // Sep 27-30; Oct 31 is a Saturday so no trailing days
    }

    [AvaloniaFact]
    public void ClickingADaySelectsItAndHighlightsOnlyThatDay()
    {
        var cal = new GkCalendar();
        Show(cal);
        cal.ShowMonth(2026, 10);
        Click(Days(cal)[14]); // Oct 11
        Assert.Equal(new DateOnly(2026, 10, 11), cal.SelectedDate);
        var selected = Days(cal).Where(b => b.Classes.Contains("selected")).ToList();
        Assert.Single(selected);
        Assert.Equal("11", selected[0].Content);
    }

    [AvaloniaFact]
    public void NavigationMovesMonthsAcrossYearBoundaries()
    {
        var cal = new GkCalendar();
        Show(cal);
        cal.ShowMonth(2026, 12);
        var next = cal.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_Next");
        var prev = cal.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_Prev");
        Click(next);
        Assert.Equal((2027, 1), cal.DisplayMonth);
        Click(prev);
        Click(prev);
        Assert.Equal((2026, 11), cal.DisplayMonth);
    }

    [AvaloniaFact]
    public void TitleCyclesDayMonthYearAndPickingDrillsBackDown()
    {
        var cal = new GkCalendar();
        Show(cal);
        cal.ShowMonth(2026, 10);
        var title = cal.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_TitleButton");

        Click(title);
        Assert.Equal(CalendarView.Month, cal.View);
        var months = cal.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("gk-cal-cell")).ToList();
        Assert.Equal(12, months.Count);

        Click(title);
        Assert.Equal(CalendarView.Year, cal.View);
        var years = cal.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("gk-cal-cell")).ToList();
        Assert.Equal(20, years.Count);
        Assert.Equal("2020", years[0].Content);

        Click(years.Single(y => (string?)y.Content == "2025"));
        Assert.Equal(CalendarView.Month, cal.View);
        Click(cal.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("gk-cal-cell")).ElementAt(2)); // March
        Assert.Equal(CalendarView.Day, cal.View);
        Assert.Equal((2025, 3), cal.DisplayMonth);
    }

    [AvaloniaFact]
    public void FirstDayOfWeekReordersColumns()
    {
        var cal = new GkCalendar { FirstDayOfWeek = DayOfWeek.Monday };
        Show(cal);
        cal.ShowMonth(2026, 10);
        Assert.Equal("28", Days(cal)[0].Content); // Mon Sep 28
    }

    [AvaloniaFact]
    public void DatePickerShowsPlaceholderThenSelectedDate()
    {
        var picker = new GkDatePicker();
        Show(picker);
        Assert.Equal("Pick a date", picker.DisplayText);
        picker.SelectedDate = new DateOnly(2026, 10, 21);
        Assert.Contains("2026", picker.DisplayText);
        Assert.Contains("21", picker.DisplayText);
    }

    [AvaloniaFact]
    public void DatePickerOpensPopoverAndPickingClosesIt()
    {
        var picker = new GkDatePicker();
        var win = Show(picker);
        var trigger = picker.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_Trigger");
        var popover = picker.GetVisualDescendants().OfType<GkPopover>().Single();

        Click(trigger);
        win.UpdateLayout();
        Assert.True(popover.IsOpen);
        var cal = win.GetVisualDescendants().OfType<GkCalendar>().Single();
        Click(Days(cal).First(b => !b.Classes.Contains("outside")));
        Assert.False(popover.IsOpen);
        Assert.NotNull(picker.SelectedDate);
    }
}
