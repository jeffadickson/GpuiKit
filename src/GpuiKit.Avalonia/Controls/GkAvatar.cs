using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace GpuiKit.Avalonia.Controls;

/// <summary>Circular avatar: an image when <see cref="Source"/> is set, otherwise initials derived from <see cref="DisplayName"/>.</summary>
public class GkAvatar : TemplatedControl
{
    public static readonly StyledProperty<string?> DisplayNameProperty =
        AvaloniaProperty.Register<GkAvatar, string?>(nameof(DisplayName));

    public static readonly StyledProperty<IImage?> SourceProperty =
        AvaloniaProperty.Register<GkAvatar, IImage?>(nameof(Source));

    public static readonly DirectProperty<GkAvatar, string> InitialsProperty =
        AvaloniaProperty.RegisterDirect<GkAvatar, string>(nameof(Initials), o => o.Initials);

    private string _initials = "?";

    public string? DisplayName { get => GetValue(DisplayNameProperty); set => SetValue(DisplayNameProperty, value); }

    public IImage? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }

    public string Initials => _initials;

    protected override Type StyleKeyOverride => typeof(GkAvatar);

    /// <summary>"Ada Lovelace" -> "AL"; "ada" -> "A"; null/blank -> "?". At most two letters.</summary>
    public static string InitialsOf(string? name)
    {
        var parts = (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length switch
        {
            0 => "?",
            1 => char.ToUpperInvariant(parts[0][0]).ToString(),
            _ => string.Concat(char.ToUpperInvariant(parts[0][0]), char.ToUpperInvariant(parts[^1][0])),
        };
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DisplayNameProperty)
        {
            var old = _initials;
            _initials = InitialsOf(change.GetNewValue<string?>());
            RaisePropertyChanged(InitialsProperty, old, _initials);
        }
    }
}
