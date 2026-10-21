using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// text_boundary.rs has no #[test]s. Expectations are derived by hand-tracing the Rust code,
// translated to UTF-16 offsets (see TextBoundary class docs). Not verified by running Rust.
public class TextBoundaryTests
{
    private static string Word(string text, int offset)
    {
        var r = TextBoundary.WordRangeAt(text, offset);
        return r is { } range ? text[range.Start..range.End] : "<none>";
    }

    [Fact]
    public void WordRangeSelectsAsciiWord()
    {
        Assert.Equal("hello", Word("say hello world", 6));
        Assert.Equal(new TextRange(4, 9), TextBoundary.WordRangeAt("say hello world", 6));
    }

    [Fact]
    public void UnderscoreAndDigitsAreWordCharacters()
    {
        Assert.Equal("foo_bar9", Word("x foo_bar9 y", 5));
    }

    [Fact]
    public void PunctuationIsItsOwnSingleCharacterRange()
    {
        // kind Other never connects, even to another Other.
        Assert.Equal("-", Word("a--b", 1));
        Assert.Equal(new TextRange(1, 2), TextBoundary.WordRangeAt("a--b", 1));
    }

    [Fact]
    public void WhitespaceRunsConnect()
    {
        Assert.Equal("   ", Word("a   b", 2));
    }

    [Fact]
    public void NewlineNeverConnects()
    {
        Assert.Equal("\n", Word("a\n\nb", 1));
        Assert.Equal("\r", Word("a\r\nb", 1));
    }

    [Fact]
    public void WhitespaceDoesNotCrossNewline()
    {
        Assert.Equal("  ", Word("a  \n  b", 1 + 1));
    }

    [Fact]
    public void OffsetAtOrPastEndHasNoWord()
    {
        Assert.Null(TextBoundary.WordRangeAt("abc", 3));
        Assert.Null(TextBoundary.WordRangeAt("abc", 99));
        Assert.Null(TextBoundary.WordRangeAt("", 0));
    }

    [Fact]
    public void NegativeOffsetClampsToStart()
    {
        Assert.Equal("abc", Word("abc def", -5));
    }

    [Theory]
    [InlineData("café", "café")]       // U+00E9 in Latin-1 supplement range C0-24F
    [InlineData("привет", "привет")]   // Cyrillic 0400-04FF
    [InlineData("ệ", "ệ")]             // Latin Extended Additional 1E00-1EFF
    public void ExtendedRangesAreWordCharacters(string text, string expected)
    {
        Assert.Equal(expected, Word("  " + text + "  ", 2));
    }

    [Theory]
    [InlineData("日本語")]    // CJK: not in the Rust ranges
    [InlineData("αβγ")]      // Greek: not in the Rust ranges
    [InlineData("مرحبا")]    // Arabic
    public void ScriptsOutsideTheRustRangesAreNotWordCharacters(string text)
    {
        // Each char is kind Other, so the "word" is a single character. Deliberately NOT improved.
        Assert.Equal(text[0].ToString(), Word(text, 0));
    }

    [Fact]
    public void MultiplicationSignBoundaryMatchesRust()
    {
        // U+00C0 is the first Word char in the range; U+00BF (inverted ?) and U+00D7 (x) are also
        // inside C0-24F (Rust range has no holes), so U+00D7 IS a word char here.
        Assert.Equal("a×b", Word("a×b", 0));
        Assert.Equal("¿", Word("¿a", 0));
        Assert.Equal("Àa", Word("Àa", 0));
    }

    [Fact]
    public void CombiningMarksJoinTheirBaseWhenInRange()
    {
        // e + U+0301 (combining acute, in 0300-036F)
        Assert.Equal("café", Word("café x", 1));
        // cursor on the mark itself selects the whole word too
        Assert.Equal("café", Word("café x", 4));
    }

    [Fact]
    public void CombiningMarkOutsideTheRangeDoesNotJoin()
    {
        // U+20D7 (combining right arrow above) is outside 0300-036F: kind Other, splits from base.
        Assert.Equal("a", Word("a⃗", 0));
        Assert.Equal("⃗", Word("a⃗", 1));
    }

    [Fact]
    public void EmojiIsASingleCharacterRangeSpanningTwoUtf16Units()
    {
        const string text = "a😀b"; // 😀 = U+1F600 = D83D DE00
        Assert.Equal(4, text.Length);
        Assert.Equal(new TextRange(1, 3), TextBoundary.WordRangeAt(text, 1));
        Assert.Equal("😀", Word(text, 1));
    }

    [Fact]
    public void OffsetInsideSurrogatePairClipsLeft()
    {
        const string text = "a😀b";
        Assert.Equal(new TextRange(1, 3), TextBoundary.WordRangeAt(text, 2));
        Assert.Equal(1, TextBoundary.ClipOffsetLeft(text, 2));
    }

    [Fact]
    public void WordContainingEmojiNeighborStopsAtEmoji()
    {
        const string text = "abc😀def";
        Assert.Equal("abc", Word(text, 1));
        Assert.Equal("def", Word(text, 5)); // 'd' sits at UTF-16 index 5
    }

    [Fact]
    public void EmojiZwjSequenceIsSplitPerScalarLikeRust()
    {
        // Man + ZWJ + Woman: no grapheme awareness. Each emoji is Other (single), ZWJ is Other.
        const string text = "👨‍👩";
        Assert.Equal("👨", Word(text, 0));
        Assert.Equal("‍", Word(text, 2));
        Assert.Equal("👩", Word(text, 3));
    }

    [Fact]
    public void LoneSurrogateIsASingleOtherUnit()
    {
        const string text = "a\uD83Db"; // lone high surrogate
        Assert.Equal("\uD83D", Word(text, 1));
        Assert.Equal("b", Word(text, 2));
    }

    [Fact]
    public void FlankLimitIs128ScalarsEachSide()
    {
        var text = new string('a', 300);
        var r = TextBoundary.WordRangeAt(text, 150)!.Value;
        // 128 before + the char + 128 after.
        Assert.Equal(new TextRange(150 - 128, 150 + 1 + 128), r);
    }

    [Fact]
    public void FlankLimitCountsScalarsNotUtf16Units()
    {
        // Word chars are all BMP, so use whitespace-run of astral... astral is never Word/Whitespace,
        // so verify via the pure function with an iterator of 200 BMP word scalars.
        var prev = Enumerable.Repeat((int)'a', 200);
        var next = Enumerable.Repeat((int)'a', 200);
        var r = TextBoundary.WordRangeFromChars(500, 'a', prev, next);
        Assert.Equal(new TextRange(500 - 128, 500 + 1 + 128), r);
    }

    [Fact]
    public void WordRangeFromCharsAdvancesByUtf16LengthOfAstralScalar()
    {
        // Astral 'character' (Other): range is just its two units.
        var r = TextBoundary.WordRangeFromChars(10, 0x1F600, new[] { (int)'a' }, new[] { (int)'a' });
        Assert.Equal(new TextRange(10, 12), r);
    }

    [Fact]
    public void WhitespaceSetMatchesUnicodeWhiteSpace()
    {
        // Rust char::is_whitespace == Unicode White_Space. Each must classify as Whitespace
        // (connect with another space) and be a one-char run when next to a letter.
        int[] whitespace =
        {
            0x09, 0x0B, 0x0C, 0x20, 0x85, 0xA0, 0x1680, 0x2000, 0x2005, 0x200A,
            0x2028, 0x2029, 0x202F, 0x205F, 0x3000,
        };
        foreach (var c in whitespace)
        {
            var s = "a" + (char)c + " b";
            Assert.Equal(((char)c).ToString() + " ", Word(s, 1));
        }
        // Not White_Space: zero-width space, BOM, Mongolian vowel separator (removed in Unicode 6.3).
        foreach (var c in new[] { 0x200B, 0xFEFF, 0x180E })
        {
            var s = "a" + (char)c + " b";
            Assert.Equal(((char)c).ToString(), Word(s, 1));
        }
    }

    [Fact]
    public void LineRangeFindsLineBetweenNewlines()
    {
        const string text = "one\ntwo\nthree";
        Assert.Equal(new TextRange(0, 3), TextBoundary.LineRangeAt(text, 0));
        Assert.Equal(new TextRange(4, 7), TextBoundary.LineRangeAt(text, 5));
        Assert.Equal(new TextRange(8, 13), TextBoundary.LineRangeAt(text, 13));
    }

    [Fact]
    public void LineRangeOnNewlineOffsetEndsAtThatNewline()
    {
        // offset 3 is the '\n' itself: start scans back from offset (exclusive), end finds it at offset.
        Assert.Equal(new TextRange(0, 3), TextBoundary.LineRangeAt("one\ntwo", 3));
        // offset just after it belongs to the next line.
        Assert.Equal(new TextRange(4, 7), TextBoundary.LineRangeAt("one\ntwo", 4));
    }

    [Fact]
    public void LineRangeKeepsCarriageReturn()
    {
        // Only '\n' separates lines in line_range_at.
        Assert.Equal(new TextRange(0, 4), TextBoundary.LineRangeAt("one\r\ntwo", 1));
    }

    [Fact]
    public void LineRangeHandlesEmptyAndOutOfRange()
    {
        Assert.Equal(new TextRange(0, 0), TextBoundary.LineRangeAt("", 0));
        Assert.Equal(new TextRange(0, 3), TextBoundary.LineRangeAt("abc", 50));
        Assert.Equal(new TextRange(4, 4), TextBoundary.LineRangeAt("abc\n", 4));
    }

    [Fact]
    public void LineRangeClipsInsideSurrogatePair()
    {
        const string text = "😀\nx";
        Assert.Equal(new TextRange(0, 2), TextBoundary.LineRangeAt(text, 1));
    }
}
