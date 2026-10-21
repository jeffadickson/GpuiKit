using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// Month calendar with day/month/year pickers, laid out by the ported <see cref="CalendarRules"/>.
/// Single-date selection via <see cref="SelectedDate"/>. Not yet ported from Rust: range selection, year-range paging bounds,
/// disabled-date predicates.
/// </summary>
public class GkCalendar : TemplatedControl
{
    public static readonly StyledProperty<DateOnly?> SelectedDateProperty =
        AvaloniaProperty.Register<GkCalendar, DateOnly?>(nameof(SelectedDate), defaultBindingMode: global::Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<DayOfWeek> FirstDayOfWeekProperty =
        AvaloniaProperty.Register<GkCalendar, DayOfWeek>(nameof(FirstDayOfWeek), DayOfWeek.Sunday);

    private int _year = DateTime.Today.Year;
    private int _month = DateTime.Today.Month;
    private CalendarView _view = CalendarView.Day;
    private int _yearPageStart;
    private ContentControl? _body;
    private TextBlock? _title;

    public DateOnly? SelectedDate { get => GetValue(SelectedDateProperty); set => SetValue(SelectedDateProperty, value); }

    public DayOfWeek FirstDayOfWeek { get => GetValue(FirstDayOfWeekProperty); set => SetValue(FirstDayOfWeekProperty, value); }

    /// <summary>The month shown (year, month).</summary>
    public (int Year, int Month) DisplayMonth => (_year, _month);

    public CalendarView View => _view;

    protected override Type StyleKeyOverride => typeof(GkCalendar);

    /// <summary>Shows the given month without changing the selection.</summary>
    public void ShowMonth(int year, int month)
    {
        _year = year;
        _month = month;
        _view = CalendarView.Day;
        Rebuild();
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _body = e.NameScope.Find<ContentControl>("PART_Body");
        _title = e.NameScope.Find<TextBlock>("PART_Title");
        if (e.NameScope.Find<Button>("PART_Prev") is { } prev) prev.Click += (_, _) => Navigate(-1);
        if (e.NameScope.Find<Button>("PART_Next") is { } next) next.Click += (_, _) => Navigate(1);
        if (e.NameScope.Find<Button>("PART_TitleButton") is { } title) title.Click += (_, _) => CycleView();
        if (SelectedDate is { } d)
        {
            _year = d.Year;
            _month = d.Month;
        }
        Rebuild();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SelectedDateProperty && SelectedDate is { } d && _view == CalendarView.Day)
        {
            _year = d.Year;
            _month = d.Month;
        }
        if (change.Property == SelectedDateProperty || change.Property == FirstDayOfWeekProperty) Rebuild();
    }

    private void Navigate(int delta)
    {
        switch (_view)
        {
            case CalendarView.Day:
                var d = new DateOnly(_year, _month, 1).AddMonths(delta);
                _year = d.Year;
                _month = d.Month;
                break;
            case CalendarView.Month:
                _year += delta;
                break;
            case CalendarView.Year:
                _yearPageStart += delta * 20;
                break;
        }
        Rebuild();
    }

    private void CycleView()
    {
        _view = _view switch
        {
            CalendarView.Day => CalendarView.Month,
            CalendarView.Month => CalendarView.Year,
            _ => CalendarView.Day,
        };
        if (_view == CalendarView.Year) _yearPageStart = _year / 20 * 20;
        Rebuild();
    }

    private void Rebuild()
    {
        if (_body is null || _title is null) return;
        switch (_view)
        {
            case CalendarView.Day:
                _title.Text = new DateOnly(_year, _month, 1).ToString("MMMM yyyy", CultureInfo.CurrentCulture);
                _body.Content = DayGrid();
                break;
            case CalendarView.Month:
                _title.Text = _year.ToString(CultureInfo.InvariantCulture);
                _body.Content = PickerGrid(Enumerable.Range(1, 12).Select(m =>
                    (CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedMonthName(m), m == _month, (Action)(() => { _month = m; _view = CalendarView.Day; Rebuild(); }))),
                    CalendarRules.PickerGridLayout(CalendarView.Month)!.Value.Columns);
                break;
            default:
                _title.Text = $"{_yearPageStart} - {_yearPageStart + 19}";
                _body.Content = PickerGrid(Enumerable.Range(_yearPageStart, 20).Select(y =>
                    (y.ToString(CultureInfo.InvariantCulture), y == _year, (Action)(() => { _year = y; _view = CalendarView.Month; Rebuild(); }))),
                    CalendarRules.PickerGridLayout(CalendarView.Year)!.Value.Columns);
                break;
        }
    }

    private Control DayGrid()
    {
        var grid = new UniformGrid { Columns = 7 };
        var culture = CultureInfo.CurrentCulture.DateTimeFormat;
        for (var i = 0; i < 7; i++)
        {
            var day = (DayOfWeek)(((int)FirstDayOfWeek + i) % 7);
            grid.Children.Add(new TextBlock { Text = culture.GetAbbreviatedDayName(day)[..2], Classes = { "gk-cal-head" }, HorizontalAlignment = HorizontalAlignment.Center });
        }
        foreach (var week in CalendarRules.DaysInMonth(_year, _month, FirstDayOfWeek))
        {
            foreach (var date in week)
            {
                var d = date;
                var b = new Button { Content = d.Day.ToString(CultureInfo.InvariantCulture) };
                b.Classes.Add("gk-cal-day");
                b.Classes.Set("outside", d.Month != _month);
                b.Classes.Set("selected", SelectedDate == d);
                b.Classes.Set("today", d == DateOnly.FromDateTime(DateTime.Today));
                global::Avalonia.Automation.AutomationProperties.SetName(b, d.ToString("D", CultureInfo.CurrentCulture));
                b.Click += (_, _) => SetCurrentValue(SelectedDateProperty, d);
                grid.Children.Add(b);
            }
        }
        return grid;
    }

    private static Control PickerGrid(IEnumerable<(string Label, bool Selected, Action Pick)> items, int columns)
    {
        var grid = new UniformGrid { Columns = columns };
        foreach (var (label, selected, pick) in items)
        {
            var b = new Button { Content = label };
            b.Classes.Add("gk-cal-cell");
            b.Classes.Set("selected", selected);
            b.Click += (_, _) => pick();
            grid.Children.Add(b);
        }
        return grid;
    }
}

/// <summary>Text button that opens a <see cref="GkCalendar"/> in a <see cref="GkPopover"/>.</summary>
public class GkDatePicker : TemplatedControl
{
    public static readonly StyledProperty<DateOnly?> SelectedDateProperty =
        AvaloniaProperty.Register<GkDatePicker, DateOnly?>(nameof(SelectedDate), defaultBindingMode: global::Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<string> PlaceholderProperty =
        AvaloniaProperty.Register<GkDatePicker, string>(nameof(Placeholder), "Pick a date");

    public static readonly DirectProperty<GkDatePicker, string> DisplayTextProperty =
        AvaloniaProperty.RegisterDirect<GkDatePicker, string>(nameof(DisplayText), o => o.DisplayText);

    private GkPopover? _popover;
    private GkCalendar? _calendar;
    private string _displayText = "";

    public DateOnly? SelectedDate { get => GetValue(SelectedDateProperty); set => SetValue(SelectedDateProperty, value); }

    public string Placeholder { get => GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }

    public string DisplayText => _displayText;

    protected override Type StyleKeyOverride => typeof(GkDatePicker);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        var trigger = e.NameScope.Find<Button>("PART_Trigger");
        _popover = e.NameScope.Find<GkPopover>("PART_Popover");
        if (trigger is null || _popover is null) return;
        _popover.Trigger = trigger;
        _popover.Placement = Placement.Bottom;
        _popover.Align = Align.Start;
        _calendar = new GkCalendar { SelectedDate = SelectedDate };
        _calendar.PropertyChanged += (_, args) =>
        {
            if (args.Property == GkCalendar.SelectedDateProperty)
            {
                SetCurrentValue(SelectedDateProperty, _calendar.SelectedDate);
                _popover.IsOpen = false;
            }
        };
        _popover.Content = _calendar;
        trigger.Click += (_, _) => _popover.IsOpen = !_popover.IsOpen;
        UpdateText();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SelectedDateProperty)
        {
            if (_calendar is not null && _calendar.SelectedDate != SelectedDate) _calendar.SelectedDate = SelectedDate;
            UpdateText();
        }
        else if (change.Property == PlaceholderProperty) UpdateText();
    }

    private void UpdateText()
    {
        var old = _displayText;
        _displayText = SelectedDate?.ToString("D", CultureInfo.CurrentCulture) ?? Placeholder;
        RaisePropertyChanged(DisplayTextProperty, old, _displayText);
    }
}
