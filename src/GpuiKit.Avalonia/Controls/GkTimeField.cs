using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// Segmented time-of-day editor driven by the ported <see cref="TimeSegmentEditor"/>. One Tab stop; Up/Down step the
/// selected segment (wrapping), Left/Right and Tab move between segments, digits type with a two-digit buffer, a/p set AM/PM,
/// Backspace/Delete reset the segment.
/// </summary>
public class GkTimeField : TemplatedControl
{
    public static readonly StyledProperty<TimeOnly> TimeProperty =
        AvaloniaProperty.Register<GkTimeField, TimeOnly>(nameof(Time), TimeOnly.MinValue,
            defaultBindingMode: global::Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<TimePrecision> PrecisionProperty =
        AvaloniaProperty.Register<GkTimeField, TimePrecision>(nameof(Precision));

    public static readonly StyledProperty<HourCycle> HourCycleProperty =
        AvaloniaProperty.Register<GkTimeField, HourCycle>(nameof(HourCycle));

    private readonly TimeSegmentEditor _editor = new();
    private StackPanel? _host;
    private bool _syncing;

    static GkTimeField() => FocusableProperty.OverrideDefaultValue<GkTimeField>(true);

    public TimeOnly Time { get => GetValue(TimeProperty); set => SetValue(TimeProperty, value); }

    public TimePrecision Precision { get => GetValue(PrecisionProperty); set => SetValue(PrecisionProperty, value); }

    public HourCycle HourCycle { get => GetValue(HourCycleProperty); set => SetValue(HourCycleProperty, value); }

    /// <summary>The currently selected segment.</summary>
    public TimeSegment SelectedSegment => _editor.Segment;

    protected override Type StyleKeyOverride => typeof(GkTimeField);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _host = e.NameScope.Find<StackPanel>("PART_Segments");
        Sync();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (_syncing) return;
        if (change.Property == PrecisionProperty) { _editor.SetPrecision(Precision); Sync(); }
        else if (change.Property == HourCycleProperty) { _editor.SetHourCycle(HourCycle); Sync(); }
        else if (change.Property == TimeProperty) { _editor.SetTime(Time); Sync(); }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        bool? changed = e.Key switch
        {
            Key.Up => _editor.Step(1),
            Key.Down => _editor.Step(-1),
            Key.Left => _editor.MoveSegment(-1) | true,
            Key.Right => _editor.MoveSegment(1) | true,
            Key.Back or Key.Delete => _editor.ClearSegment(),
            Key.A => _editor.InputPeriod(false),
            Key.P => _editor.InputPeriod(true),
            Key.Tab when e.KeyModifiers == KeyModifiers.None && _editor.MoveSegment(1) => true,
            Key.Tab when e.KeyModifiers == KeyModifiers.Shift && _editor.MoveSegment(-1) => true,
            >= Key.D0 and <= Key.D9 => _editor.InputDigit(e.Key - Key.D0),
            >= Key.NumPad0 and <= Key.NumPad9 => _editor.InputDigit(e.Key - Key.NumPad0),
            _ => null,
        };
        if (changed is null) return; // unhandled keys (including Tab at the ends) fall through to focus navigation
        e.Handled = true;
        Commit();
    }

    private void Commit()
    {
        _syncing = true;
        try { SetCurrentValue(TimeProperty, _editor.Time); }
        finally { _syncing = false; }
        Sync();
    }

    private void Sync()
    {
        if (_host is null) return;
        _host.Children.Clear();
        var segments = _editor.Segments;
        for (var i = 0; i < segments.Count; i++)
        {
            var segment = segments[i];
            if (i > 0 && segment != TimeSegment.Period)
            {
                _host.Children.Add(new TextBlock { Text = ":", Classes = { "gk-time-separator" } });
            }
            var tb = new TextBlock { Text = _editor.Label(segment), Classes = { "gk-time-segment" } };
            tb.Classes.Set("selected", segment == _editor.Segment);
            tb.PointerPressed += (_, e) =>
            {
                Focus();
                _editor.SelectSegment(segment);
                Sync();
                e.Handled = true;
            };
            _host.Children.Add(tb);
        }
    }
}
