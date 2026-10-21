using System.Text;

namespace GpuiKit.Core;

/// <summary>A token of a mask pattern. Port of <c>MaskToken</c> in <c>input/base/mask_pattern.rs</c>.</summary>
public abstract record MaskToken
{
    private MaskToken()
    {
    }

    /// <summary>ASCII 0-9.</summary>
    public sealed record Digit : MaskToken;

    /// <summary>ASCII a-zA-Z.</summary>
    public sealed record Letter : MaskToken;

    /// <summary>ASCII a-zA-Z0-9.</summary>
    public sealed record LetterOrDigit : MaskToken;

    /// <summary>A literal character that is inserted automatically and skipped when unmasking.</summary>
    public sealed record Sep(Rune Char) : MaskToken;

    /// <summary>Any character.</summary>
    public sealed record Any : MaskToken;

    public bool IsAny => this is Any;

    public bool IsNumber => this is Digit;

    internal bool IsSep => this is Sep;

    /// <summary>Whether the token matches the character. A separator matches only itself.</summary>
    public bool IsMatch(Rune ch) => this switch
    {
        Digit => ch.Value is >= '0' and <= '9',
        Letter => IsAsciiLetter(ch),
        LetterOrDigit => IsAsciiLetter(ch) || ch.Value is >= '0' and <= '9',
        Any => true,
        Sep s => s.Char == ch,
        _ => false,
    };

    public Rune Placeholder() => this is Sep s ? s.Char : new Rune('_');

    internal Rune MaskChar(Rune ch) => this is Sep s ? s.Char : ch;

    internal Rune? UnmaskChar(Rune ch) => this is Sep ? null : ch;

    private static bool IsAsciiLetter(Rune ch) => ch.Value is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z');
}

/// <summary>
/// Input mask for text fields: a positional pattern ("(999)999-9999") or a grouped number format. Port of <c>MaskPattern</c>.
/// Characters are Unicode scalars (Rust <c>char</c>), so astral characters count as one position, as in Rust.
/// </summary>
public abstract record MaskPattern
{
    private MaskPattern()
    {
    }

    public sealed record NoMask : MaskPattern;

    public sealed record Pattern(string Source, IReadOnlyList<MaskToken> Tokens) : MaskPattern;

    /// <summary>Number format with optional group separator (e.g. ',') and optional max fraction digits.</summary>
    public sealed record Number(char? Separator, int? Fraction) : MaskPattern;

    public static MaskPattern None { get; } = new NoMask();

    /// <summary>
    /// <c>9</c> digit, <c>A</c> letter, <c>#</c> letter or digit, <c>*</c> any, anything else a separator.
    /// E.g. <c>(999)999-9999</c> (US phone), <c>99999-9999</c> (ZIP), <c>AAAA-99-####</c>.
    /// </summary>
    public static MaskPattern Create(string pattern)
    {
        var tokens = pattern.EnumerateRunes().Select(ch => ch.Value switch
        {
            '9' => (MaskToken)new MaskToken.Digit(),
            'A' => new MaskToken.Letter(),
            '#' => new MaskToken.LetterOrDigit(),
            '*' => new MaskToken.Any(),
            _ => new MaskToken.Sep(ch),
        }).ToList();
        return new Pattern(pattern, tokens);
    }

    public static MaskPattern NumberFormat(char? separator) => new Number(separator, null);

    public string? Placeholder() => this is Pattern p ? string.Concat(p.Tokens.Select(t => t.Placeholder().ToString())) : null;

    /// <summary>True for no mask, or a pattern with no tokens.</summary>
    public bool IsNone => this switch
    {
        Pattern p => p.Tokens.Count == 0,
        Number => false,
        _ => true,
    };

    /// <summary>Whether <paramref name="maskText"/> is a valid (possibly partial) masked value. Always true for no mask.</summary>
    public bool IsValid(string maskText)
    {
        if (IsNone)
        {
            return true;
        }

        switch (this)
        {
            case Pattern p:
            {
                var chars = Runes(maskText);
                var textIndex = 0;
                foreach (var token in p.Tokens)
                {
                    if (textIndex >= chars.Count) break;
                    if (token.IsMatch(chars[textIndex])) textIndex++;
                }
                return textIndex == chars.Count;
            }
            case Number n:
            {
                if (maskText.Length == 0) return true;
                var parts = maskText.Split('.');
                if (parts.Length > 2) return false;   // only one dot is valid
                var intPart = parts[0];
                var frac = parts.Length > 1 ? parts[1] : null;

                var signPositions = intPart.Select((c, i) => (c, i)).Where(x => IsSign(x.c)).Select(x => x.i).ToList();
                // only one sign, and only at the start
                if (signPositions.Count > 1 || (signPositions.Count > 0 && signPositions[0] > 0)) return false;

                for (var i = 0; i < intPart.Length; i++)
                {
                    var c = intPart[i];
                    if (!(c is >= '0' and <= '9' || (IsSign(c) && i == 0) || (n.Separator is { } s && c == s))) return false;
                }
                if (frac is not null && !frac.All(c => c is >= '0' and <= '9' || (n.Separator is { } s2 && c == s2))) return false;
                return true;
            }
            default:
                return true;
        }
    }

    /// <summary>Whether <paramref name="ch"/> is acceptable at scalar position <paramref name="pos"/> (a separator position also accepts the next token's character).</summary>
    public bool IsValidAt(Rune ch, int pos)
    {
        if (IsNone)
        {
            return true;
        }
        if (this is Pattern p)
        {
            if (pos < p.Tokens.Count)
            {
                var token = p.Tokens[pos];
                if (token.IsMatch(ch)) return true;
                if (token.IsSep && pos + 1 < p.Tokens.Count && p.Tokens[pos + 1].IsMatch(ch)) return true;
            }
            return false;
        }
        return true;
    }

    /// <summary>Formats raw text with the mask, e.g. pattern (999)999-999 and text 123456789 give (123)456-789.</summary>
    public string Mask(string text)
    {
        if (IsNone)
        {
            return text;
        }
        switch (this)
        {
            case Number n:
            {
                if (n.Separator is not { } sep)
                {
                    return text;
                }
                text = text.Replace(sep.ToString(), "");
                var parts = text.Split('.');
                var intPart = parts[0];
                // Limit the fraction to the given digit count (not padded).
                string? frac = parts.Length > 1 ? string.Concat(Runes(parts[1]).Take(n.Fraction ?? int.MaxValue).Select(r => r.ToString())) : null;

                var chars = intPart.Reverse().ToList();
                char? sign = null;
                var signIx = chars.FindIndex(IsSign);
                if (signIx >= 0)
                {
                    sign = chars[signIx];
                    chars.RemoveAt(signIx);
                }

                var grouped = new StringBuilder();
                for (var i = 0; i < chars.Count; i++)
                {
                    if (i > 0 && i % 3 == 0) grouped.Append(sep);
                    grouped.Append(chars[i]);
                }
                var intWithSep = new string(grouped.ToString().Reverse().ToArray());

                var final = frac is not null && n.Fraction != 0 ? $"{intWithSep}.{frac}" : intWithSep;
                return sign is { } s ? $"{s}{final}" : final;
            }
            case Pattern p:
            {
                var result = new StringBuilder();
                var textIndex = 0;
                var chars = Runes(text);
                for (var pos = 0; pos < p.Tokens.Count; pos++)
                {
                    if (textIndex >= chars.Count) break;
                    var token = p.Tokens[pos];
                    var ch = chars[textIndex];
                    // Stop when a non-separator position does not accept the typed character.
                    if (!token.IsSep && !IsValidAt(ch, pos)) break;
                    var maskCh = token.MaskChar(ch);
                    result.Append(maskCh.ToString());
                    if (ch == maskCh) textIndex++;
                }
                return result.ToString();
            }
            default:
                return text;
        }
    }

    /// <summary>Extracts the original text from masked text (drops separators).</summary>
    public string Unmask(string maskText)
    {
        switch (this)
        {
            case Number n:
            {
                if (n.Separator is not { } sep)
                {
                    return maskText;
                }
                var result = maskText.Replace(sep.ToString(), "");
                // Rust: trim_end_matches('0') only when a '.' is present; this also strips zeros after the dot but never the dot.
                if (result.Contains('.'))
                {
                    result = result.TrimEnd('0');
                }
                return result;
            }
            case Pattern p:
            {
                var result = new StringBuilder();
                var chars = Runes(maskText);
                for (var i = 0; i < p.Tokens.Count && i < chars.Count; i++)
                {
                    if (p.Tokens[i].UnmaskChar(chars[i]) is { } ch)
                    {
                        result.Append(ch.ToString());
                    }
                }
                return result.ToString();
            }
            default:
                return maskText;
        }
    }

    /// <summary>
    /// Normalizes full-width / CJK number characters to ASCII (e.g. <c>123。5</c> to <c>123.5</c>). Port of <c>normalize_number_input</c>.
    /// Every mapping is one UTF-16 unit to one UTF-16 unit, so IME marked ranges (UTF-16) stay valid. Returns the same instance when
    /// nothing needs normalizing.
    /// </summary>
    public static string NormalizeNumberInput(string text)
    {
        static char? Map(char c) => c switch
        {
            >= '０' and <= '９' => (char)('0' + (c - '０')),
            '＋' => '+',
            '－' or '−' => '-',
            '．' or '。' => '.',
            '，' => ',',
            _ => null,
        };

        if (!text.Any(c => Map(c) is not null))
        {
            return text;
        }
        return new string(text.Select(c => Map(c) ?? c).ToArray());
    }

    private static bool IsSign(char c) => c is '+' or '-';

    private static List<Rune> Runes(string s) => s.EnumerateRunes().ToList();
}
