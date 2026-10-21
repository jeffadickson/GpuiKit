using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// One-to-one with #[test] fns in time_field.rs (the 10 SegmentEditor tests).
public class TimeSegmentEditorTests
{
    private static TimeOnly Hms(int h, int m, int s) => new(h, m, s);

    private static TimeSegmentEditor Editor(TimePrecision precision, HourCycle cycle)
    {
        var e = new TimeSegmentEditor();
        e.SetPrecision(precision);
        e.SetHourCycle(cycle);
        return e;
    }

    private static void TypeKeys(TimeSegmentEditor e, string keys)
    {
        foreach (var ch in keys)
        {
            if (ch == 'a') e.InputPeriod(false);
            else if (ch == 'p') e.InputPeriod(true);
            else e.InputDigit(ch - '0');
        }
    }

    [Fact]
    public void TypingFillsSegmentsAndAdvances()
    {
        var e = Editor(TimePrecision.Second, HourCycle.H23);
        TypeKeys(e, "093015");
        Assert.Equal(Hms(9, 30, 15), e.Time);
        // The last segment stays selected once it is complete.
        Assert.Equal(TimeSegment.Second, e.Segment);
    }

    [Fact]
    public void ADigitThatCannotStartTwoDigitsCompletesTheSegment()
    {
        var e = Editor(TimePrecision.Minute, HourCycle.H23);
        TypeKeys(e, "7");
        Assert.Equal(Hms(7, 0, 0), e.Time);
        Assert.Equal(TimeSegment.Minute, e.Segment);
        TypeKeys(e, "8");
        Assert.Equal(Hms(7, 8, 0), e.Time);
    }

    [Fact]
    public void AnOutOfRangePairRestartsFromTheSecondDigit()
    {
        var e = Editor(TimePrecision.Minute, HourCycle.H23);
        // 2 then 5 cannot form 25 hours, so 5 starts a new entry and completes it.
        TypeKeys(e, "25");
        Assert.Equal(Hms(5, 0, 0), e.Time);
        Assert.Equal(TimeSegment.Minute, e.Segment);
    }

    [Fact]
    public void SteppingWrapsWithoutCarry()
    {
        var e = Editor(TimePrecision.Minute, HourCycle.H23);
        e.SetTime(Hms(23, 59, 0));
        e.Step(1);
        Assert.Equal(Hms(0, 59, 0), e.Time);
        e.SelectSegment(TimeSegment.Minute);
        e.Step(1);
        Assert.Equal(Hms(0, 0, 0), e.Time);
        e.Step(-1);
        Assert.Equal(Hms(0, 59, 0), e.Time);
    }

    [Fact]
    public void SegmentMovementStopsAtTheEnds()
    {
        var e = Editor(TimePrecision.Minute, HourCycle.H23);
        Assert.False(e.MoveSegment(-1));
        Assert.True(e.MoveSegment(1));
        Assert.False(e.MoveSegment(1));
        Assert.False(e.SelectSegment(TimeSegment.Second));
        Assert.False(e.SelectSegment(TimeSegment.Period));
    }

    [Fact]
    public void PrecisionTruncatesSeconds()
    {
        var e = Editor(TimePrecision.Second, HourCycle.H23);
        e.SetTime(Hms(9, 30, 15));
        e.SelectSegment(TimeSegment.Second);
        e.SetPrecision(TimePrecision.Minute);
        Assert.Equal(Hms(9, 30, 0), e.Time);
        Assert.Equal(TimeSegment.Hour, e.Segment);
    }

    [Fact]
    public void ClearingResetsOnlyTheSelectedSegment()
    {
        var e = Editor(TimePrecision.Minute, HourCycle.H23);
        e.SetTime(Hms(9, 30, 0));
        e.SelectSegment(TimeSegment.Minute);
        Assert.True(e.ClearSegment());
        Assert.Equal(Hms(9, 0, 0), e.Time);
    }

    [Fact]
    public void TwelveHourLabelsMapMidnightAndNoonToTwelve()
    {
        var e = Editor(TimePrecision.Minute, HourCycle.H12);
        foreach (var (hour, label, period) in new[] { (0, "12", "AM"), (9, "09", "AM"), (12, "12", "PM"), (23, "11", "PM") })
        {
            e.SetTime(Hms(hour, 0, 0));
            Assert.Equal(label, e.Label(TimeSegment.Hour));
            Assert.Equal(period, e.Label(TimeSegment.Period));
        }
    }

    [Fact]
    public void TwelveHourTypingKeepsThePeriodUntilItIsTyped()
    {
        var e = Editor(TimePrecision.Minute, HourCycle.H12);
        // "1" may start 10-12, so it waits; "2" makes 12, which is midnight in AM.
        TypeKeys(e, "12");
        Assert.Equal(Hms(0, 0, 0), e.Time);
        TypeKeys(e, "30p");
        Assert.Equal(Hms(12, 30, 0), e.Time);
        Assert.Equal(TimeSegment.Period, e.Segment);
        e.SelectSegment(TimeSegment.Hour);
        TypeKeys(e, "9");
        Assert.Equal(Hms(21, 30, 0), e.Time);
        // "00" is not an hour on a 12-hour clock.
        e.SelectSegment(TimeSegment.Hour);
        TypeKeys(e, "00");
        Assert.Equal(TimeSegment.Hour, e.Segment);
    }

    [Fact]
    public void TwelveHourSteppingWrapsWithinThePeriod()
    {
        var e = Editor(TimePrecision.Minute, HourCycle.H12);
        e.SetTime(Hms(11, 0, 0));
        e.Step(1);
        Assert.Equal(Hms(0, 0, 0), e.Time); // 11 AM steps to 12 AM
        e.SelectSegment(TimeSegment.Period);
        e.Step(1);
        Assert.Equal(Hms(12, 0, 0), e.Time);
        e.Step(1);
        Assert.Equal(Hms(0, 0, 0), e.Time);
        Assert.False(e.InputDigit(1)); // digits do not edit the period
    }
}
