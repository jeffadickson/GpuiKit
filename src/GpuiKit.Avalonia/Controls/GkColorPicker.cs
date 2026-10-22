using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// Colour picker driven by the ported <see cref="ColorPickerModel"/>: a swatch button that opens a popup with a palette, H/S/L/A sliders and a hex field.
/// The model owns the committed colour, the preview, the open state and the hex/slider sync; this control renders it. Two-way <see cref="Color"/>.
/// Not ported: the Rust gradient/saturation-lightness canvas and the tab strip (<c>ActiveTab</c> is unused).
/// </summary>
public class GkColorPicker : TemplatedControl
{
    public static readonly StyledProperty<Color?> ColorProperty =
        AvaloniaProperty.Register<GkColorPicker, Color?>(nameof(Color), null, defaultBindingMode: global::Avalonia.Data.BindingMode.TwoWay);

    private static readonly string[] PaletteHex =
    {
        "#ef4444", "#f97316", "#eab308", "#22c55e", "#14b8a6", "#3b82f6", "#8b5cf6", "#ec4899",
        "#171717", "#525252", "#a3a3a3", "#ffffff",
    };

    private readonly Dictionary<string, Slider> _sliders = new();
    private ToggleButton? _swatch;
    private Border? _preview;
    private Popup? _popup;
    private TextBox? _hex;
    private bool _syncing;

    public GkColorPicker()
    {
        Model.Change += OnModelChange;
    }

    /// <summary>The ported state machine.</summary>
    public ColorPickerModel Model { get; } = new();

    public Color? Color { get => GetValue(ColorProperty); set => SetValue(ColorProperty, value); }

    protected override Type StyleKeyOverride => typeof(GkColorPicker);

    internal static Color ToColor(Hsla c)
    {
        var rgba = c.ToRgba();
        static byte B(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
        return global::Avalonia.Media.Color.FromArgb(B(rgba.A), B(rgba.R), B(rgba.G), B(rgba.B));
    }

    internal static Hsla ToHsla(Color c) => Hsla.FromRgba(new RgbaF(c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f));

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (_swatch is not null) _swatch.IsCheckedChanged -= OnSwatchToggled;
        if (_hex is not null) _hex.PropertyChanged -= OnHexChanged;
        foreach (var s in _sliders.Values) s.PropertyChanged -= OnSliderChanged;
        _sliders.Clear();

        _swatch = e.NameScope.Find<ToggleButton>("PART_Swatch");
        _preview = e.NameScope.Find<Border>("PART_Preview");
        _popup = e.NameScope.Find<Popup>("PART_Popup");
        _hex = e.NameScope.Find<TextBox>("PART_Hex");
        foreach (var name in new[] { "H", "S", "L", "A" })
        {
            if (e.NameScope.Find<Slider>("PART_" + name) is { } s)
            {
                s.Minimum = 0;
                s.Maximum = 1;
                s.PropertyChanged += OnSliderChanged;
                _sliders[name] = s;
            }
        }
        if (_swatch is not null) _swatch.IsCheckedChanged += OnSwatchToggled;
        if (_hex is not null) _hex.PropertyChanged += OnHexChanged;
        if (e.NameScope.Find<WrapPanel>("PART_Palette") is { } palette)
        {
            palette.Children.Clear();
            foreach (var hex in PaletteHex)
            {
                var color = global::Avalonia.Media.Color.Parse(hex);
                var button = new Button
                {
                    Width = 24, Height = 24, Padding = new Thickness(0), Margin = new Thickness(2),
                    Background = new SolidColorBrush(color), Tag = hex,
                };
                button.Click += (_, _) => Select(ToHsla(color));
                palette.Children.Add(button);
            }
        }
        if (Color is { } c) Model.SetValue(ToHsla(c));
        Refresh();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ColorProperty && !_syncing)
        {
            if (Color is { } c) Model.SetValue(ToHsla(c));
            else Model.ClearValue();
            Refresh();
        }
    }

    private void OnSwatchToggled(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_syncing || _swatch is null) return;
        Model.SetOpen(_swatch.IsChecked == true);
        Refresh();
    }

    private void Select(Hsla color)
    {
        Model.SelectColor(color);
        Refresh();
    }

    private void OnSliderChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_syncing || e.Property != RangeBase.ValueProperty) return;
        float V(string n) => _sliders.TryGetValue(n, out var s) ? (float)s.Value : 0f;
        Model.SetSliders(V("H"), V("S"), V("L"), V("A"));
        Refresh(sliders: false);
    }

    private void OnHexChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_syncing || e.Property != TextBox.TextProperty || _hex is null) return;
        Model.TypeHex(_hex.Text ?? "");
        if (HslaHex.Parse(_hex.Text ?? "") is { } color)
        {
            Model.UpdateColor(color);
            Refresh(hex: false);
        }
    }

    private void OnModelChange(Hsla? value)
    {
        _syncing = true;
        SetCurrentValue(ColorProperty, value is { } v ? ToColor(v) : null);
        _syncing = false;
    }

    /// <summary>Pushes model state into the controls without echoing it back as user input.</summary>
    private void Refresh(bool sliders = true, bool hex = true)
    {
        var was = _syncing;
        _syncing = true;
        try
        {
            if (_preview is not null)
            {
                _preview.Background = Model.DisplayedColor is { } c ? new SolidColorBrush(ToColor(c)) : Brushes.Transparent;
            }
            if (_swatch is not null) _swatch.IsChecked = Model.IsOpen;
            if (_popup is not null) _popup.IsOpen = Model.IsOpen;
            if (hex && _hex is not null && _hex.Text != Model.HexText) _hex.Text = Model.HexText;
            if (sliders)
            {
                var (h, s, l, a) = Model.Sliders;
                Set("H", h);
                Set("S", s);
                Set("L", l);
                Set("A", a);
            }
        }
        finally
        {
            _syncing = was;
        }
    }

    private void Set(string name, float value)
    {
        if (_sliders.TryGetValue(name, out var s)) s.Value = value;
    }
}
