using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// Numeric text field with stepper buttons. Text is edited freely; Up/Down keys and the buttons step it using the ported
/// <see cref="InputRules.StepValue"/> (precision-preserving, bound-aware). Text is kept as a string, like the Rust control.
/// </summary>
public class GkNumberInput : TemplatedControl
{
    public static readonly StyledProperty<string> TextProperty =
        AvaloniaProperty.Register<GkNumberInput, string>(nameof(Text), "", defaultBindingMode: global::Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<double> StepProperty = AvaloniaProperty.Register<GkNumberInput, double>(nameof(Step), 1);

    public static readonly StyledProperty<double?> MinimumProperty = AvaloniaProperty.Register<GkNumberInput, double?>(nameof(Minimum));

    public static readonly StyledProperty<double?> MaximumProperty = AvaloniaProperty.Register<GkNumberInput, double?>(nameof(Maximum));

    public string Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }

    public double Step { get => GetValue(StepProperty); set => SetValue(StepProperty, value); }

    public double? Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }

    public double? Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    protected override Type StyleKeyOverride => typeof(GkNumberInput);

    /// <summary>Steps the text; returns whether it changed (false at a bound).</summary>
    public bool StepBy(StepAction action)
    {
        var next = InputRules.StepValue(Text, action, Step, Minimum, Maximum);
        if (next is null) return false;
        SetCurrentValue(TextProperty, next);
        return true;
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (e.NameScope.Find<Button>("PART_Up") is { } up) up.Click += (_, _) => StepBy(StepAction.Increment);
        if (e.NameScope.Find<Button>("PART_Down") is { } down) down.Click += (_, _) => StepBy(StepAction.Decrement);
        if (e.NameScope.Find<TextBox>("PART_Input") is { } input)
        {
            input.AddHandler(InputElement.KeyDownEvent, (_, k) =>
            {
                if (k.Key == Key.Up) { StepBy(StepAction.Increment); k.Handled = true; }
                else if (k.Key == Key.Down) { StepBy(StepAction.Decrement); k.Handled = true; }
            }, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
        }
    }
}

/// <summary>
/// One-time-code input of fixed length that accepts digits only (ASCII or full-width) via the ported
/// <see cref="InputRules.OtpEditValue"/>. Raises <see cref="Completed"/> when the last digit is entered.
/// </summary>
public class GkOtpInput : TemplatedControl
{
    public static readonly StyledProperty<string> ValueProperty =
        AvaloniaProperty.Register<GkOtpInput, string>(nameof(Value), "", defaultBindingMode: global::Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<int> LengthProperty = AvaloniaProperty.Register<GkOtpInput, int>(nameof(Length), 6);

    private StackPanel? _host;

    static GkOtpInput() => FocusableProperty.OverrideDefaultValue<GkOtpInput>(true);

    public string Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public int Length { get => GetValue(LengthProperty); set => SetValue(LengthProperty, value); }

    public event EventHandler? Completed;

    protected override Type StyleKeyOverride => typeof(GkOtpInput);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _host = e.NameScope.Find<StackPanel>("PART_Cells");
        Rebuild();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty || change.Property == LengthProperty) Rebuild();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var key = e.Key switch
        {
            Key.Back => "backspace",
            >= Key.D0 and <= Key.D9 => ((char)('0' + (e.Key - Key.D0))).ToString(),
            >= Key.NumPad0 and <= Key.NumPad9 => ((char)('0' + (e.Key - Key.NumPad0))).ToString(),
            _ => e.Key.ToString().ToLowerInvariant(),
        };
        var next = InputRules.OtpEditValue(Value, key, e.KeySymbol, Length);
        if (next is null) return;
        e.Handled = true;
        SetCurrentValue(ValueProperty, next);
        if (next.Length == Length) Completed?.Invoke(this, EventArgs.Empty);
    }

    private void Rebuild()
    {
        if (_host is null) return;
        _host.Children.Clear();
        var chars = Value.EnumerateRunes().Select(r => r.ToString()).ToList();
        for (var i = 0; i < Length; i++)
        {
            var cell = new Border { Child = new TextBlock { Text = i < chars.Count ? chars[i] : "", HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center }, Classes = { "gk-otp-cell" } };
            cell.Classes.Set("filled", i < chars.Count);
            cell.Classes.Set("active", i == Math.Min(chars.Count, Length - 1));
            _host.Children.Add(cell);
        }
    }
}

/// <summary>Drop-down selector (gpui <c>select</c>/<c>combobox</c>); behaviour and keyboard handling are Avalonia's.</summary>
public class GkSelect : ComboBox
{
    protected override Type StyleKeyOverride => typeof(GkSelect);
}

public class GkSelectItem : ComboBoxItem
{
    protected override Type StyleKeyOverride => typeof(GkSelectItem);
}
