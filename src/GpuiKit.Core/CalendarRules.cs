namespace GpuiKit.Core;

public enum CalendarView
{
    Day,
    Month,
    Year,
}

/// <summary>Pure calendar layout rules from <c>calendar.rs</c>.</summary>
public static class CalendarRules
{
    /// <summary>
    /// The month's weeks as rows of 7 dates, starting on <paramref name="firstDay"/>, padded with the neighbouring months'
    /// days. <paramref name="month"/> may be outside 1..12 and rolls into adjacent years (Rust: <c>total = year*12 + month - 1</c>).
    /// Port of <c>days_in_month</c>.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<DateOnly>> DaysInMonth(int year, int month, DayOfWeek firstDay)
    {
        var total = (long)year * 12 + month - 1;
        var y = (int)Math.Floor(total / 12.0);
        var m = (int)(total - (long)y * 12) + 1;

        var first = new DateOnly(y, m, 1);
        var next = first.AddMonths(1);
        var offset = ((int)first.DayOfWeek + 7 - (int)firstDay) % 7;
        var start = first.AddDays(-offset);
        var span = next.DayNumber - start.DayNumber;
        var count = (span + 6) / 7 * 7;

        var weeks = new List<IReadOnlyList<DateOnly>>();
        for (var week = 0; week < count / 7; week++)
        {
            var row = new DateOnly[7];
            for (var d = 0; d < 7; d++)
            {
                row[d] = start.AddDays(week * 7 + d);
            }
            weeks.Add(row);
        }
        return weeks;
    }

    /// <summary>Columns and row-height ratio of the month/year picker grids; null for the day view. Port of <c>picker_grid_layout</c>.</summary>
    public static (int Columns, float Rows)? PickerGridLayout(CalendarView view) => view switch
    {
        CalendarView.Day => null,
        CalendarView.Month => (3, 4f),
        _ => (5, 4f),
    };
}
