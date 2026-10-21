using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using GpuiKit.Core.Theming;

namespace GpuiKit.Avalonia.Theming;

/// <summary>
/// Builds Avalonia resources from a <see cref="ThemeSet"/>. Each colour key such as
/// <c>primary.hover.background</c> becomes a <c>GkPrimaryHoverBackground</c> brush in the Light/Dark
/// <see cref="ResourceDictionary.ThemeDictionaries"/>, so <c>RequestedThemeVariant</c> switches themes natively.
/// Scalar tokens (radius, spacing, type) become plain resources.
/// </summary>
public static class GkThemeManager
{
    /// <summary>"primary.hover.background" -> "GkPrimaryHoverBackground".</summary>
    public static string KeyFor(string themeKey)
    {
        var sb = new System.Text.StringBuilder("Gk");
        foreach (var part in themeKey.Split('.', '-', '_'))
        {
            if (part.Length > 0)
            {
                sb.Append(char.ToUpperInvariant(part[0])).Append(part, 1, part.Length - 1);
            }
        }
        return sb.ToString();
    }

    public static ResourceDictionary Build(ThemeSet set, SemanticTokens? tokens = null, ICollection<string>? errors = null)
    {
        var dict = new ResourceDictionary();
        var defaults = ThemeSet.Default();
        foreach (var mode in new[] { ThemeMode.Light, ThemeMode.Dark })
        {
            // Overlay the theme's colours on the defaults, as Rust's apply_config does on ThemeColor::default().
            var colors = defaults.Themes.First(t => t.ThemeMode == mode).Resolve();
            var own = set.Themes.FirstOrDefault(t => t.ThemeMode == mode);
            if (own is not null)
            {
                foreach (var (key, value) in own.Resolve(errors))
                {
                    colors[key] = value;
                }
            }

            colors = ThemeDerivation.WithDerived(colors, mode);
            var variant = new ResourceDictionary();
            foreach (var (key, c) in colors)
            {
                variant[KeyFor(key)] = new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B));
            }
            dict.ThemeDictionaries[mode == ThemeMode.Dark ? ThemeVariant.Dark : ThemeVariant.Light] = variant;
        }

        AddTokens(dict, tokens ?? new SemanticTokens());
        return dict;
    }

    public static ResourceDictionary BuildDefault() => Build(ThemeSet.Default());

    /// <summary>Replaces any previously applied Gk theme in <paramref name="app"/>'s resources.</summary>
    public static void Apply(Application app, ThemeSet set, SemanticTokens? tokens = null)
    {
        var built = Build(set, tokens);
        if (_applied is not null)
        {
            app.Resources.MergedDictionaries.Remove(_applied);
        }
        app.Resources.MergedDictionaries.Add(built);
        _applied = built;
    }

    private static ResourceDictionary? _applied;

    private static void AddTokens(ResourceDictionary d, SemanticTokens t)
    {
        void Radius(string n, double v) => d[$"GkRadius{n}"] = new CornerRadius(v);
        Radius("None", t.Radius.None); Radius("Sm", t.Radius.Sm); Radius("Md", t.Radius.Md);
        Radius("Lg", t.Radius.Lg); Radius("Xl", t.Radius.Xl); Radius("Full", t.Radius.Full);

        void Space(string n, double v) { d[$"GkSpace{n}"] = v; d[$"GkPad{n}"] = new Thickness(v); }
        Space("Xxs", t.Spacing.Xxs); Space("Xs", t.Spacing.Xs); Space("Sm", t.Spacing.Sm); Space("Md", t.Spacing.Md);
        Space("Lg", t.Spacing.Lg); Space("Xl", t.Spacing.Xl); Space("Xxl", t.Spacing.Xxl);

        void Text(string n, TextStyleToken s) { d[$"GkFontSize{n}"] = s.Size; d[$"GkLineHeight{n}"] = s.LineHeight; }
        Text("Xs", t.Typography.Xs); Text("Sm", t.Typography.Sm); Text("Md", t.Typography.Md);
        Text("Lg", t.Typography.Lg); Text("Xl", t.Typography.Xl); Text("MonoMd", t.Typography.MonoMd);
        // Rust ".SystemUIFont" means "the platform UI font": leave Avalonia's default by not overriding the family.
        d["GkFontMono"] = new FontFamily(t.Typography.Mono);

        BoxShadows Shadow(ShadowToken s) =>
            new(new BoxShadow { OffsetX = s.OffsetX, OffsetY = s.OffsetY, Blur = s.Blur, Spread = s.Spread, Color = Color.FromArgb(40, 0, 0, 0) });
        d["GkShadowSm"] = Shadow(t.Shadow.Sm);
        d["GkShadowMd"] = Shadow(t.Shadow.Md);
        d["GkShadowLg"] = Shadow(t.Shadow.Lg);
    }
}
