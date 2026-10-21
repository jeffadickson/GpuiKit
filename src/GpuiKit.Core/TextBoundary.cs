namespace GpuiKit.Core;

/// <summary>A half-open range [Start, End) of offsets. Rust's <c>Range&lt;usize&gt;</c>.</summary>
public readonly record struct TextRange(int Start, int End)
{
    public int Length => End - Start;
}

/// <summary>
/// Word and line boundary lookup. Port of <c>text_boundary.rs</c>.
/// <para>
/// OFFSET CONVENTION: all offsets are UTF-16 code-unit indices into the <see cref="string"/>
/// (what <c>string[i]</c>, <c>Substring</c> and Avalonia's text APIs use), NOT UTF-8 bytes as in
/// Rust. Every place Rust adds <c>char::len_utf8()</c> this port adds the scalar's UTF-16 length
/// (1 for BMP, 2 for a surrogate pair). The "128 characters" flank limit counts Unicode scalars
/// (Rust <c>char</c>s), not UTF-16 units. A lone (unpaired) surrogate, which Rust strings cannot
/// contain, is treated as a single 1-unit "Other" character.
/// </para>
/// <para>
/// Offsets that fall inside a surrogate pair are clipped left to the pair's start, mirroring
/// Rust's <c>clip_offset_left</c> on UTF-8 char boundaries. Offsets are clamped to [0, length].
/// Note that this is scalar-based, like Rust: it is NOT grapheme-cluster aware, so e.g. an emoji
/// ZWJ sequence or a base letter plus combining mark outside the word ranges is split.
/// </para>
/// </summary>
public static class TextBoundary
{
    private const int FlankLimit = 128;

    private enum CharacterKind
    {
        Word,
        Whitespace,
        Newline,
        Other,
    }

    /// <summary>
    /// Classifies a scalar value (or a lone surrogate code unit). Matches the Rust set exactly:
    /// '_', ASCII alphanumerics, U+00C0–024F, U+0400–04FF, U+1E00–1EFF, U+0300–036F are Word.
    /// Everything else (CJK, Greek, Arabic, emoji, ...) is NOT a word character, by design.
    /// </summary>
    private static CharacterKind Classify(int c)
    {
        if (c == '_'
            || (c is >= '0' and <= '9')
            || (c is >= 'a' and <= 'z')
            || (c is >= 'A' and <= 'Z')
            || c is (>= 0x00C0 and <= 0x024F) or (>= 0x0400 and <= 0x04FF) or (>= 0x1E00 and <= 0x1EFF) or (>= 0x0300 and <= 0x036F))
        {
            return CharacterKind.Word;
        }
        if (c is '\n' or '\r')
        {
            return CharacterKind.Newline;
        }
        if (IsRustWhitespace(c))
        {
            return CharacterKind.Whitespace;
        }
        return CharacterKind.Other;
    }

    /// <summary>Unicode White_Space property, listed explicitly to match Rust's <c>char::is_whitespace</c>.</summary>
    private static bool IsRustWhitespace(int c) =>
        c is (>= 0x0009 and <= 0x000D) or 0x0020 or 0x0085 or 0x00A0 or 0x1680
            or (>= 0x2000 and <= 0x200A) or 0x2028 or 0x2029 or 0x202F or 0x205F or 0x3000;

    private static int Utf16Length(int scalar) => scalar >= 0x10000 ? 2 : 1;

    private static bool Connects(CharacterKind kind, int next)
    {
        var nextKind = Classify(next);
        return kind == nextKind && kind is CharacterKind.Word or CharacterKind.Whitespace;
    }

    /// <summary>
    /// Port of <c>word_range_from_chars</c>. <paramref name="offset"/> is the UTF-16 offset of
    /// <paramref name="character"/> (a scalar value). <paramref name="previous"/> yields the
    /// scalars before it, nearest first; <paramref name="following"/> those after it.
    /// </summary>
    public static TextRange WordRangeFromChars(
        int offset, int character, IEnumerable<int> previous, IEnumerable<int> following)
    {
        var kind = Classify(character);

        var start = offset;
        foreach (var c in previous.Take(FlankLimit))
        {
            if (!Connects(kind, c))
            {
                break;
            }
            start -= Utf16Length(c);
        }

        var end = offset + Utf16Length(character);
        foreach (var c in following.Take(FlankLimit))
        {
            if (!Connects(kind, c))
            {
                break;
            }
            end += Utf16Length(c);
        }

        return new TextRange(start, end);
    }

    /// <summary>
    /// Port of <c>word_range_at</c>. Returns null when <paramref name="offset"/> is at or past
    /// the end of the text (no character there).
    /// </summary>
    public static TextRange? WordRangeAt(string text, int offset)
    {
        ArgumentNullException.ThrowIfNull(text);
        offset = ClipOffsetLeft(text, offset);
        if (offset >= text.Length)
        {
            return null;
        }
        var character = ScalarAt(text, offset);
        var end = offset + Utf16Length(character);
        return WordRangeFromChars(offset, character, ScalarsBackward(text, offset), ScalarsForward(text, end));
    }

    /// <summary>Port of <c>line_range_at</c>: the range between '\n' separators (excluded) around the offset.</summary>
    public static TextRange LineRangeAt(string text, int offset)
    {
        ArgumentNullException.ThrowIfNull(text);
        offset = ClipOffsetLeft(text, offset);
        var prev = offset == 0 ? -1 : text.LastIndexOf('\n', offset - 1);
        var start = prev < 0 ? 0 : prev + 1;
        var next = text.IndexOf('\n', offset);
        var end = next < 0 ? text.Length : next;
        return new TextRange(start, end);
    }

    /// <summary>Clamps to [0, length] and moves left off the second half of a surrogate pair.</summary>
    public static int ClipOffsetLeft(string text, int offset)
    {
        offset = Math.Clamp(offset, 0, text.Length);
        if (offset > 0 && offset < text.Length
            && char.IsLowSurrogate(text[offset]) && char.IsHighSurrogate(text[offset - 1]))
        {
            offset--;
        }
        return offset;
    }

    /// <summary>The scalar starting at <paramref name="index"/> (a lone surrogate yields its code unit).</summary>
    private static int ScalarAt(string text, int index)
    {
        var c = text[index];
        if (char.IsHighSurrogate(c) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
        {
            return char.ConvertToUtf32(c, text[index + 1]);
        }
        return c;
    }

    private static IEnumerable<int> ScalarsForward(string text, int index)
    {
        while (index < text.Length)
        {
            var scalar = ScalarAt(text, index);
            yield return scalar;
            index += Utf16Length(scalar);
        }
    }

    /// <summary>Scalars strictly before <paramref name="index"/>, nearest first.</summary>
    private static IEnumerable<int> ScalarsBackward(string text, int index)
    {
        while (index > 0)
        {
            var c = text[index - 1];
            if (char.IsLowSurrogate(c) && index >= 2 && char.IsHighSurrogate(text[index - 2]))
            {
                yield return char.ConvertToUtf32(text[index - 2], c);
                index -= 2;
            }
            else
            {
                yield return c;
                index--;
            }
        }
    }
}
