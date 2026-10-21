using Avalonia.Controls;

namespace GpuiKit.Avalonia.Controls;

/// <summary>Semantic colour role shared by Badge, Alert and friends; each maps to an <c>X.background/foreground</c> token pair.</summary>
public enum GkVariant
{
    Default,
    Secondary,
    Success,
    Warning,
    Danger,
    Info,
    Outline,
}

internal static class GkVariants
{
    /// <summary>Sets exactly one variant pseudo-class (<c>:success</c>, ...) so ControlThemes can select on it.</summary>
    public static void Apply(Control control, GkVariant variant)
    {
        var classes = (IPseudoClasses)control.Classes;
        foreach (var v in Enum.GetValues<GkVariant>())
        {
            classes.Set(":" + v.ToString().ToLowerInvariant(), v == variant);
        }
    }
}
