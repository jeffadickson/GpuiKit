using Avalonia;
using Avalonia.Controls;

namespace GpuiKit.Avalonia.Controls;

/// <summary>Small pill label (status, count, tag). Variant picks the colour role.</summary>
public class GkBadge : ContentControl
{
    public static readonly StyledProperty<GkVariant> VariantProperty =
        AvaloniaProperty.Register<GkBadge, GkVariant>(nameof(Variant));

    static GkBadge() => VariantProperty.Changed.AddClassHandler<GkBadge>((b, e) => GkVariants.Apply(b, e.GetNewValue<GkVariant>()));

    public GkBadge() => GkVariants.Apply(this, Variant);

    public GkVariant Variant { get => GetValue(VariantProperty); set => SetValue(VariantProperty, value); }

    protected override Type StyleKeyOverride => typeof(GkBadge);
}
