using Avalonia;
using Avalonia.Controls;

namespace GpuiKit.Avalonia.Controls;

/// <summary>Inline message box with optional title; content is the body.</summary>
public class GkAlert : ContentControl
{
    public static readonly StyledProperty<GkVariant> VariantProperty =
        AvaloniaProperty.Register<GkAlert, GkVariant>(nameof(Variant));

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<GkAlert, string?>(nameof(Title));

    static GkAlert() => VariantProperty.Changed.AddClassHandler<GkAlert>((a, e) => GkVariants.Apply(a, e.GetNewValue<GkVariant>()));

    public GkAlert() => GkVariants.Apply(this, Variant);

    public GkVariant Variant { get => GetValue(VariantProperty); set => SetValue(VariantProperty, value); }

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    protected override Type StyleKeyOverride => typeof(GkAlert);
}
