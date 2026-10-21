using Avalonia;
using Avalonia.Controls;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Markdown.Avalonia;

namespace GpuiKit.Integrations;

/// <summary>Markdown renderer (Markdown.Avalonia). <see cref="Source"/> is raw markdown text.</summary>
public class GkMarkdown : UserControl
{
    public static readonly StyledProperty<string?> SourceProperty = AvaloniaProperty.Register<GkMarkdown, string?>(nameof(Source));

    private readonly MarkdownScrollViewer _viewer = new();

    public GkMarkdown()
    {
        Content = _viewer;
    }

    public string? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SourceProperty)
        {
            _viewer.Markdown = Source ?? "";
        }
    }

    /// <summary>Headings found in the source (level, text), via Markdig. UI-independent; handy for a table of contents.</summary>
    public static IReadOnlyList<(int Level, string Text)> Headings(string markdown)
    {
        var doc = Markdig.Markdown.Parse(markdown ?? "");
        return doc.Descendants().OfType<HeadingBlock>()
            .Select(h => (h.Level, h.Inline?.FirstChild is { } c ? ToText(h.Inline) : ""))
            .ToList();
    }

    private static string ToText(Markdig.Syntax.Inlines.ContainerInline inline) =>
        string.Concat(inline.Descendants().OfType<LiteralInline>().Select(l => l.Content.ToString()));
}
