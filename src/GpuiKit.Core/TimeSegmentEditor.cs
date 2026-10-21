namespace GpuiKit.Core;

public enum TimePrecision
{
    /// <summary>Hours and minutes, e.g. 09:30 (Rust default).</summary>
    Minute,

    /// <summary>Hours, minutes and seconds, e.g. 09:30:15.</summary>
    Second,
}

public enum HourCycle
{
    /// <summary>24-hour clock, 00..23 (Rust default).</summary>
    H23,

    /// <summary>12-hour clock, 12..11, with an AM/PM segment.</summary>
    H12,
}

public enum TimeSegment
{
    Hour,
    Minute,
    Second,

    /// <summary>AM or PM; present with <see cref="HourCycle.H12"/>.</summary>
    Period,
}

/// <summary>
/// Pure editing rules of a segmented time field. Port of <c>SegmentEditor</c> in <c>time_field.rs</c>. Time of day is
/// a <see cref="TimeSpan"/>-free (hour, minute, second) triple; the Rust <c>NaiveTime</c> sub-second part is not modelled.
/// </summary>
public sealed class TimeSegmentEditor
{
    private int? _pendingDigit;

    public TimeSegmentEditor()
    {
        Segment = TimeSegment.Hour;
    }

    public TimeOnly Time { get; private set; } = TimeOnly.MinValue;

    public TimePrecision Precision { get; private set; }

    public HourCycle HourCycle { get; private set; }

    public TimeSegment Segment { get; private set; }

    public IReadOnlyList<TimeSegment> Segments => (Precision, HourCycle) switch
    {
        (TimePrecision.Minute, HourCycle.H23) => new[] { TimeSegment.Hour, TimeSegment.Minute },
        (TimePrecision.Second, HourCycle.H23) => new[] { TimeSegment.Hour, TimeSegment.Minute, TimeSegment.Second },
        (TimePrecision.Minute, HourCycle.H12) => new[] { TimeSegment.Hour, TimeSegment.Minute, TimeSegment.Period },
        _ => new[] { TimeSegment.Hour, TimeSegment.Minute, TimeSegment.Second, TimeSegment.Period },
    };

    /// <summary>The inclusive range a segment's displayed value takes.</summary>
    public (int Min, int Max) Bounds(TimeSegment segment) => (segment, HourCycle) switch
    {
        (TimeSegment.Hour, HourCycle.H23) => (0, 23),
        (TimeSegment.Hour, HourCycle.H12) => (1, 12),
        (TimeSegment.Period, _) => (0, 1),
        _ => (0, 59),
    };

    /// <summary>Displayed value: hour follows the cycle; period is 0 for AM and 1 for PM.</summary>
    public int Value(TimeSegment segment) => (segment, HourCycle) switch
    {
        (TimeSegment.Hour, HourCycle.H23) => Time.Hour,
        (TimeSegment.Hour, HourCycle.H12) => (Time.Hour + 11) % 12 + 1,
        (TimeSegment.Minute, _) => Time.Minute,
        (TimeSegment.Second, _) => Time.Second,
        _ => Time.Hour / 12,
    };

    public string Label(TimeSegment segment) => segment == TimeSegment.Period
        ? (Value(segment) == 0 ? "AM" : "PM")
        : Value(segment).ToString("00");

    public void SetPrecision(TimePrecision precision)
    {
        Precision = precision;
        Time = Truncate(Time, precision);
        ResetSegment();
    }

    public void SetHourCycle(HourCycle hourCycle)
    {
        HourCycle = hourCycle;
        ResetSegment();
    }

    /// <summary>Sets the time (truncated to the precision). Returns false, keeping a half-typed segment, if unchanged.</summary>
    public bool SetTime(TimeOnly time)
    {
        time = Truncate(time, Precision);
        if (Time == time)
        {
            return false;
        }
        Time = time;
        _pendingDigit = null;
        return true;
    }

    public bool SelectSegment(TimeSegment segment)
    {
        if (!Segments.Contains(segment))
        {
            return false;
        }
        Segment = segment;
        _pendingDigit = null;
        return true;
    }

    /// <summary>Moves the selection by <paramref name="offset"/>; false at either end.</summary>
    public bool MoveSegment(int offset)
    {
        var segments = Segments;
        var ix = Math.Max(0, IndexOf(segments, Segment));
        var next = ix + offset;
        if (next < 0 || next >= segments.Count)
        {
            return false;
        }
        return SelectSegment(segments[next]);
    }

    /// <summary>Steps the selected segment by <paramref name="delta"/>, wrapping within the segment (no carry).</summary>
    public bool Step(int delta)
    {
        _pendingDigit = null;
        var (min, max) = Bounds(Segment);
        var span = max - min + 1;
        var value = (((Value(Segment) - min + delta) % span) + span) % span;
        return ReplaceSegment(value + min);
    }

    /// <summary>Types a digit with a two-digit buffer; advances once no further digit could fit.</summary>
    public bool InputDigit(int digit)
    {
        if (Segment == TimeSegment.Period)
        {
            return false;
        }
        var (min, max) = Bounds(Segment);
        int value;
        bool complete;
        var first = _pendingDigit;
        _pendingDigit = null;
        if (first is { } f && f * 10 + digit >= min && f * 10 + digit <= max)
        {
            value = f * 10 + digit;
            complete = true;
        }
        else
        {
            // The two digits cannot form a valid value, so the new digit starts over.
            value = digit;
            complete = digit * 10 > max;
        }
        if (!complete)
        {
            _pendingDigit = digit;
        }
        var changed = ReplaceSegment(value);
        if (complete)
        {
            MoveSegment(1);
        }
        return changed;
    }

    /// <summary>Types 'a' (<paramref name="pm"/> false) or 'p' into the period segment.</summary>
    public bool InputPeriod(bool pm) => Segment == TimeSegment.Period && ReplaceSegment(pm ? 1 : 0);

    /// <summary>Resets the selected segment to its first value: zero, or 12 / AM on a 12-hour clock.</summary>
    public bool ClearSegment()
    {
        _pendingDigit = null;
        return ReplaceSegment(0);
    }

    private void ResetSegment()
    {
        if (!Segments.Contains(Segment))
        {
            Segment = TimeSegment.Hour;
        }
        _pendingDigit = null;
    }

    private bool ReplaceSegment(int value)
    {
        var time = WithValue(Segment, value);
        var changed = time != Time;
        Time = time;
        return changed;
    }

    private TimeOnly WithValue(TimeSegment segment, int value)
    {
        var t = Time;
        var pmOffset = t.Hour / 12 * 12;
        int h = t.Hour, m = t.Minute, s = t.Second;
        switch (segment, HourCycle)
        {
            case (TimeSegment.Hour, HourCycle.H23):
                h = value;
                break;
            case (TimeSegment.Hour, HourCycle.H12):
                h = value % 12 + pmOffset; // 12 AM is midnight and 12 PM is noon
                break;
            case (TimeSegment.Minute, _):
                m = value;
                break;
            case (TimeSegment.Second, _):
                s = value;
                break;
            default:
                h = t.Hour % 12 + value * 12;
                break;
        }
        // Rust: with_*(..).unwrap_or(time) -> an out-of-range value leaves the time unchanged.
        return h is >= 0 and < 24 && m is >= 0 and < 60 && s is >= 0 and < 60 ? new TimeOnly(h, m, s) : t;
    }

    private static TimeOnly Truncate(TimeOnly time, TimePrecision precision) =>
        new(time.Hour, time.Minute, precision == TimePrecision.Minute ? 0 : time.Second);

    private static int IndexOf(IReadOnlyList<TimeSegment> list, TimeSegment item)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == item) return i;
        }
        return -1;
    }
}
