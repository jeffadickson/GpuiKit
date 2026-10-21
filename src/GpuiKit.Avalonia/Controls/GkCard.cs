using Avalonia;
using Avalonia.Controls;

namespace GpuiKit.Avalonia.Controls;

/// <summary>Bordered container with an optional title (gpui group_box / ReaLTaiizor Card).</summary>
public class GkCard : ContentControl
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<GkCard, string?>(nameof(Title));

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    protected override Type StyleKeyOverride => typeof(GkCard);
}
