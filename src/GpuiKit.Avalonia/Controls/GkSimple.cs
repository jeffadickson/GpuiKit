using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace GpuiKit.Avalonia.Controls;

/// <summary>Placeholder block shown while content loads. Pulses via a style animation.</summary>
public class GkSkeleton : TemplatedControl
{
    protected override Type StyleKeyOverride => typeof(GkSkeleton);
}

/// <summary>Indeterminate loading arc. Rotation is a style animation, enabled while <see cref="IsSpinning"/>.</summary>
public class GkSpinner : TemplatedControl
{
    public static readonly StyledProperty<bool> IsSpinningProperty =
        AvaloniaProperty.Register<GkSpinner, bool>(nameof(IsSpinning), true);

    static GkSpinner() => IsSpinningProperty.Changed.AddClassHandler<GkSpinner>((s, e) =>
        ((IPseudoClasses)s.Classes).Set(":spinning", e.GetNewValue<bool>()));

    public GkSpinner() => ((IPseudoClasses)Classes).Set(":spinning", true);

    public bool IsSpinning { get => GetValue(IsSpinningProperty); set => SetValue(IsSpinningProperty, value); }

    protected override Type StyleKeyOverride => typeof(GkSpinner);
}
