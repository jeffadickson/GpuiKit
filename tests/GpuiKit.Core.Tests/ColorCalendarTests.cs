using GpuiKit.Core;
using GpuiKit.Core.Theming;

namespace GpuiKit.Core.Tests;

// Ports of the pure #[test] fns in color_picker.rs (3) and calendar.rs (1: picker_views_use_stable_grid_layouts).
// days_in_month has no direct Rust test; those tests are hand-derived.
public class ColorCalendarTests
{
    [Fact]
    public void ParsesEverySupportedHexWidth()
    {
        var white = ColorPickerRules.ParseHex("#fff")!.Value;
        Assert.Equal("#FFFFFF", ColorPickerRules.HexString(white));
        Assert.Equal(white, ColorPickerRules.ParseHex("ffffff"));

        var half = ColorPickerRules.ParseHex("#ff000080")!.Value;
        Assert.True(Math.Abs(half.A - 0.5f) < 0.01f);
        // Rust compares hue of #f008 and #ff000080: both are red, so hue 0 and equal alpha 0x88 vs 0x80 differ only in alpha.
        var short4 = ColorPickerRules.ParseHex("#f008")!.Value;
        Assert.Equal(ColorOps.ToHsl(ToBytes(half)).H, ColorOps.ToHsl(ToBytes(short4)).H);
    }

    [Theory]
    [InlineData("#nope")]
    [InlineData("#12")]
    [InlineData("#1234567")]
    [InlineData("")]
    [InlineData("#+f0000")]
    [InlineData("#-fffff")]
    public void RejectsMalformedHex(string value)
    {
        Assert.Null(ColorPickerRules.ParseHex(value));
    }

    [Fact]
    public void FormatsAlphaOnlyWhenTranslucent()
    {
        Assert.Equal("#FF0000", ColorPickerRules.HexString(new RgbaF(1f, 0f, 0f, 1f)));
        Assert.Equal("#FF00007F", ColorPickerRules.HexString(new RgbaF(1f, 0f, 0f, 0.5f)));
    }

    [Fact]
    public void PickerViewsUseStableGridLayouts()
    {
        Assert.Equal((3, 4f), CalendarRules.PickerGridLayout(CalendarView.Month));
        Assert.Equal((5, 4f), CalendarRules.PickerGridLayout(CalendarView.Year));
        Assert.Null(CalendarRules.PickerGridLayout(CalendarView.Day));
    }

    // ---- Extra: days_in_month ----

    [Fact]
    public void DaysInMonthStartsOnTheRequestedWeekdayAndPadsWholeWeeks()
    {
        // October 2026: Oct 1 is a Thursday, 31 days.
        var sunday = CalendarRules.DaysInMonth(2026, 10, DayOfWeek.Sunday);
        Assert.Equal(new DateOnly(2026, 9, 27), sunday[0][0]);   // Sunday before Oct 1
        Assert.Equal(new DateOnly(2026, 10, 1), sunday[0][4]);
        Assert.Equal(5, sunday.Count);
        Assert.Equal(new DateOnly(2026, 10, 31), sunday[4][6]);  // Saturday

        var monday = CalendarRules.DaysInMonth(2026, 10, DayOfWeek.Monday);
        Assert.Equal(new DateOnly(2026, 9, 28), monday[0][0]);
        Assert.Equal(DayOfWeek.Monday, monday[0][0].DayOfWeek);
        Assert.Equal(new DateOnly(2026, 11, 1), monday[^1][^1]); // 31 Oct is Saturday, so the last row ends Sunday 1 Nov
    }

    [Fact]
    public void EveryRowHasSevenConsecutiveDays()
    {
        for (var month = 1; month <= 12; month++)
        {
            foreach (var first in new[] { DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Saturday })
            {
                var weeks = CalendarRules.DaysInMonth(2024, month, first);
                Assert.InRange(weeks.Count, 4, 6);
                DateOnly? prev = null;
                foreach (var row in weeks)
                {
                    Assert.Equal(7, row.Count);
                    Assert.Equal(first, row[0].DayOfWeek);
                    foreach (var d in row)
                    {
                        if (prev is { } p) Assert.Equal(p.AddDays(1), d);
                        prev = d;
                    }
                }
                Assert.Contains(new DateOnly(2024, month, 1), weeks.SelectMany(w => w));
            }
        }
    }

    [Fact]
    public void FebruaryStartingOnFirstDayNeedsOnlyFourWeeks()
    {
        // Feb 2026: Feb 1 is a Sunday, 28 days -> exactly 4 rows with Sunday start.
        Assert.Equal(4, CalendarRules.DaysInMonth(2026, 2, DayOfWeek.Sunday).Count);
        Assert.Equal(5, CalendarRules.DaysInMonth(2026, 2, DayOfWeek.Monday).Count);
    }

    [Fact]
    public void MonthOutsideOneToTwelveRollsIntoAdjacentYears()
    {
        Assert.Equal(CalendarRules.DaysInMonth(2027, 1, DayOfWeek.Sunday), CalendarRules.DaysInMonth(2026, 13, DayOfWeek.Sunday), new WeeksComparer());
        Assert.Equal(CalendarRules.DaysInMonth(2025, 12, DayOfWeek.Sunday), CalendarRules.DaysInMonth(2026, 0, DayOfWeek.Sunday), new WeeksComparer());
        Assert.Equal(CalendarRules.DaysInMonth(2025, 11, DayOfWeek.Sunday), CalendarRules.DaysInMonth(2026, -1, DayOfWeek.Sunday), new WeeksComparer());
    }

    private sealed class WeeksComparer : IEqualityComparer<IReadOnlyList<DateOnly>>
    {
        public bool Equals(IReadOnlyList<DateOnly>? x, IReadOnlyList<DateOnly>? y) => x!.SequenceEqual(y!);

        public int GetHashCode(IReadOnlyList<DateOnly> obj) => obj.Count;
    }

    private static Rgba ToBytes(RgbaF c) =>
        new((byte)Math.Round(c.R * 255), (byte)Math.Round(c.G * 255), (byte)Math.Round(c.B * 255), (byte)Math.Round(c.A * 255));
}
