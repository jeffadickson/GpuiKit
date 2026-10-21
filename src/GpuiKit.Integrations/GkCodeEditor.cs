using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.TextMate;
using TextMateSharp.Grammars;

namespace GpuiKit.Integrations;

/// <summary>
/// Code editor: AvaloniaEdit's <see cref="TextEditor"/> with TextMate syntax highlighting, themed from the Gk brushes
/// (background/foreground/selection) and the Gk mono font. <see cref="Language"/> takes a file extension such as ".cs".
/// </summary>
public class GkCodeEditor : TextEditor
{
    public static readonly StyledProperty<string?> LanguageProperty =
        AvaloniaProperty.Register<GkCodeEditor, string?>(nameof(Language));

    private TextMate.Installation? _textMate;
    private RegistryOptions? _registry;
    private bool _dark;

    public GkCodeEditor()
    {
        ShowLineNumbers = true;
        FontSize = 13;
        this[!BackgroundProperty] = new global::Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("GkBackground");
        this[!ForegroundProperty] = new global::Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("GkForeground");
        this[!FontFamilyProperty] = new global::Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("GkFontMono");
        Options.HighlightCurrentLine = true;
        Options.EnableHyperlinks = false;
        Options.EnableEmailHyperlinks = false;
        ActualThemeVariantChanged += (_, _) => ApplyGrammar();
    }

    protected override Type StyleKeyOverride => typeof(TextEditor);

    /// <summary>File extension (".cs", ".json", ".md", ...) selecting the grammar; null/unknown = plain text.</summary>
    public string? Language { get => GetValue(LanguageProperty); set => SetValue(LanguageProperty, value); }

    /// <summary>Scope name of the grammar currently applied (e.g. "source.cs"), or null for plain text.</summary>
    public string? ActiveScope { get; private set; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ApplyGrammar();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _textMate?.Dispose();
        _textMate = null;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LanguageProperty)
        {
            ApplyGrammar();
        }
    }

    private void ApplyGrammar()
    {
        var dark = ActualThemeVariant == global::Avalonia.Styling.ThemeVariant.Dark;
        if (_registry is null || _dark != dark)
        {
            _dark = dark;
            _registry = new RegistryOptions(dark ? ThemeName.DarkPlus : ThemeName.LightPlus);
            _textMate?.Dispose();
            _textMate = TextMate.InstallTextMate(this, _registry);
        }

        ActiveScope = null;
        if (!string.IsNullOrEmpty(Language) && _textMate is not null)
        {
            var lang = _registry.GetLanguageByExtension(Language);
            if (lang is not null)
            {
                ActiveScope = _registry.GetScopeByLanguageId(lang.Id);
                _textMate.SetGrammar(ActiveScope);
            }
        }
        if (ActiveScope is null)
        {
            _textMate?.SetGrammar(null);
        }
    }
}
