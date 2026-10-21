using System.Text;
using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// One-to-one with the 8 #[test] fns in input/base/mask_pattern.rs, plus extras.
public class MaskPatternTests
{
    private static Rune R(char c) => new(c);

    private static IReadOnlyList<MaskToken> Tokens(MaskPattern p) => ((MaskPattern.Pattern)p).Tokens;

    [Fact]
    public void TestIsMatch()
    {
        Assert.True(new MaskToken.Sep(R('(')).IsMatch(R('(')));
        Assert.False(new MaskToken.Sep(R('-')).IsMatch(R('(')));
        Assert.False(new MaskToken.Sep(R('-')).IsMatch(R('3')));

        var digit = new MaskToken.Digit();
        Assert.True(digit.IsMatch(R('0')));
        Assert.True(digit.IsMatch(R('9')));
        Assert.False(digit.IsMatch(R('a')));
        Assert.False(digit.IsMatch(R('C')));

        var letter = new MaskToken.Letter();
        Assert.True(letter.IsMatch(R('a')));
        Assert.True(letter.IsMatch(R('Z')));
        Assert.False(letter.IsMatch(R('3')));
        Assert.False(letter.IsMatch(R('-')));

        var lod = new MaskToken.LetterOrDigit();
        foreach (var c in "09aZ3") Assert.True(lod.IsMatch(R(c)));

        var any = new MaskToken.Any();
        foreach (var c in "a3- ") Assert.True(any.IsMatch(R(c)));
    }

    [Fact]
    public void TestMaskNone()
    {
        var mask = MaskPattern.None;
        Assert.True(mask.IsNone);
        Assert.True(mask.IsValid("1124124ASLDJKljk"));
        Assert.Equal("hello-world", mask.Mask("hello-world"));
        Assert.Equal("hello-world", mask.Unmask("hello-world"));
    }

    [Fact]
    public void TestMaskPattern1()
    {
        var mask = MaskPattern.Create("(AA)999-999");
        Assert.Equal(
            new MaskToken[]
            {
                new MaskToken.Sep(R('(')), new MaskToken.Letter(), new MaskToken.Letter(), new MaskToken.Sep(R(')')),
                new MaskToken.Digit(), new MaskToken.Digit(), new MaskToken.Digit(), new MaskToken.Sep(R('-')),
                new MaskToken.Digit(), new MaskToken.Digit(), new MaskToken.Digit(),
            },
            Tokens(mask));

        Assert.True(mask.IsValidAt(R('('), 0));
        Assert.True(mask.IsValidAt(R('H'), 0));
        Assert.False(mask.IsValidAt(R('3'), 0));
        Assert.False(mask.IsValidAt(R('-'), 0));
        Assert.False(mask.IsValidAt(R(')'), 1));
        Assert.True(mask.IsValidAt(R('H'), 1));
        Assert.False(mask.IsValidAt(R('1'), 1));
        Assert.True(mask.IsValidAt(R('e'), 2));
        Assert.True(mask.IsValidAt(R(')'), 3));
        Assert.True(mask.IsValidAt(R('1'), 3));
        Assert.True(mask.IsValidAt(R('2'), 4));

        Assert.True(mask.IsValid("(AB)123-456"));

        Assert.Equal("(AB)123-456", mask.Mask("AB123456"));
        Assert.Equal("(AB)123-456", mask.Mask("(AB)123-456"));
        Assert.Equal("(AB)123-456", mask.Mask("(AB123456"));
        Assert.Equal("(AB)123-456", mask.Mask("AB123-456"));
        Assert.Equal("(AB)123-", mask.Mask("AB123-"));
        Assert.Equal("(AB)123-", mask.Mask("AB123--"));
        Assert.Equal("(AB)123-4", mask.Mask("AB123-4"));

        Assert.Equal("AB123456", mask.Unmask("(AB)123-456"));

        Assert.False(mask.IsValid("12AB345"));
        Assert.False(mask.IsValid("(11)123-456"));
        Assert.False(mask.IsValid("##"));
        Assert.True(mask.IsValid("(AB)123456"));
    }

    [Fact]
    public void TestMaskPattern2()
    {
        var mask = MaskPattern.Create("999-999-******");
        Assert.Equal(14, Tokens(mask).Count);
        Assert.Equal(6, Tokens(mask).Count(t => t is MaskToken.Any));

        const string text = "123456A(111)";
        var masked = mask.Mask(text);
        Assert.Equal("123-456-A(111)", masked);
        Assert.Equal("123456A(111)", mask.Unmask(masked));
        Assert.True(mask.IsValid(masked));
    }

    [Fact]
    public void TestIsValidWithNonAsciiText()
    {
        var mask = MaskPattern.Create("9999年99月");
        Assert.True(mask.IsValid("2024年"));
        Assert.True(mask.IsValid("2024年12月"));
        Assert.False(mask.IsValid("2024年1x"));

        mask = MaskPattern.Create("*999");
        Assert.True(mask.IsValid("€"));
        Assert.True(mask.IsValid("€123"));
    }

    [Fact]
    public void TestNumberWithGroupSeparator()
    {
        var comma = MaskPattern.NumberFormat(',');
        Assert.Equal("1,234,567", comma.Mask("1234567"));
        Assert.Equal("1,234,567", comma.Mask("1,234,567"));
        Assert.Equal("1234567", comma.Unmask("1,234,567"));
        Assert.Equal("1,234,567.89", comma.Mask("1234567.89"));
        Assert.Equal("1234567.89", comma.Unmask("1,234,567.89"));

        var space = MaskPattern.NumberFormat(' ');
        Assert.Equal("1 234 567", space.Mask("1234567"));
        Assert.Equal("1234567", space.Unmask("1 234 567"));
        Assert.Equal("1 234 567.89", space.Mask("1234567.89"));
        Assert.Equal("1234567.89", space.Unmask("1 234 567.89"));

        var none = MaskPattern.NumberFormat(null);
        Assert.Equal("1234567", none.Mask("1234567"));
        Assert.Equal("1234567", none.Unmask("1234567"));
        Assert.Equal("1234567.89", none.Mask("1234567.89"));
        Assert.Equal("1234567.89", none.Unmask("1234567.89"));
    }

    [Fact]
    public void TestNumberWithFractionDigits()
    {
        var mask = new MaskPattern.Number(',', 4);
        Assert.Equal("1,234,567", mask.Mask("1234567"));
        Assert.Equal("1234567", mask.Unmask("1,234,567"));
        Assert.Equal("1,234,567.", mask.Mask("1234567."));
        Assert.Equal("1,234,567.89", mask.Mask("1234567.89"));
        Assert.Equal("1234567.89", mask.Unmask("1,234,567.890"));
        Assert.Equal("1,234,567.891", mask.Mask("1234567.891"));
        Assert.Equal("1,234,567.8912", mask.Mask("1234567.891234"));

        Assert.Equal("1,234,567.1234567", new MaskPattern.Number(',', null).Mask("1234567.1234567"));
        Assert.Equal("1,234,567", new MaskPattern.Number(',', 0).Mask("1234567.1234567"));
    }

    [Fact]
    public void TestSignedNumberNumbers()
    {
        var mask = new MaskPattern.Number(',', 2);
        foreach (var ok in new[] { "-", "-1234567", "-1,234,567", "-1234567.", "-1234567.89", "+", "+1234567", "+1,234,567", "+1234567.", "+1234567.89" })
        {
            Assert.True(mask.IsValid(ok), ok);
        }
        // Only one sign is valid
        foreach (var bad in new[] { "+-", "-+", "+-1234567", "1,-234,567", "12-34567.89", "+1234567.-" })
        {
            Assert.False(mask.IsValid(bad), bad);
        }

        // The separator does not show up before the sign, i.e. -,123
        Assert.Equal("-123", mask.Mask("-123"));
        Assert.Equal("-1,234,567", mask.Mask("-1234567"));
        Assert.Equal("+1,234,567", mask.Mask("+1234567"));
        Assert.Equal("-1234567", mask.Unmask("-1,234,567"));
        Assert.Equal("-1,234,567.", mask.Mask("-1234567."));
        Assert.Equal("-1,234,567.89", mask.Mask("-1234567.89"));
    }

    [Fact]
    public void TestNumberLeadingDot()
    {
        var mask = MaskPattern.NumberFormat(null);
        foreach (var ok in new[] { ".", ".5", "-.", "-.5" }) Assert.True(mask.IsValid(ok), ok);
        Assert.False(mask.IsValid("1.2.3"));
        Assert.False(mask.IsValid("1.."));

        // A bare leading dot is kept as-is (not completed to "0.") so that deleting the integer part of "1.2" keeps ".2".
        Assert.Equal(".", mask.Mask("."));
        Assert.Equal(".5", mask.Mask(".5"));
        Assert.Equal("-.5", mask.Mask("-.5"));
        Assert.Equal("+.5", mask.Mask("+.5"));

        var withSep = MaskPattern.NumberFormat(',');
        Assert.Equal(".5", withSep.Mask(".5"));
        Assert.Equal("-.5", withSep.Mask("-.5"));
    }

    [Fact]
    public void TestNormalizeNumberInput()
    {
        // Fast path: same instance when there is nothing to normalize.
        var plain = "-1,234.5";
        Assert.Same(plain, MaskPattern.NormalizeNumberInput(plain));

        Assert.Equal("0123456789", MaskPattern.NormalizeNumberInput("０１２３４５６７８９"));
        Assert.Equal("+1.5", MaskPattern.NormalizeNumberInput("＋1．5"));
        Assert.Equal("-1,234", MaskPattern.NormalizeNumberInput("－1，234"));
        Assert.Equal("-1.5", MaskPattern.NormalizeNumberInput("−1.5"));      // U+2212 minus
        Assert.Equal("12.5", MaskPattern.NormalizeNumberInput("12。5"));       // ideographic full stop
        Assert.Equal("ab 中 1", MaskPattern.NormalizeNumberInput("ab 中 1"));
    }

    // ---- Extra ----

    [Fact]
    public void PlaceholderShowsUnderscoresForSlotsAndSeparatorsAsIs()
    {
        Assert.Equal("(___)___-____", MaskPattern.Create("(999)999-9999").Placeholder());
        Assert.Null(MaskPattern.NumberFormat(',').Placeholder());
        Assert.Null(MaskPattern.None.Placeholder());
    }

    [Fact]
    public void EmptyPatternBehavesLikeNone()
    {
        var empty = MaskPattern.Create("");
        Assert.True(empty.IsNone);
        Assert.Equal("anything", empty.Mask("anything"));
        Assert.True(empty.IsValid("anything"));
    }

    [Fact]
    public void AstralCharactersCountAsOnePositionLikeRustChars()
    {
        var mask = MaskPattern.Create("*9");
        Assert.True(mask.IsValid("\U0001F600" + "1"));
        Assert.Equal("\U0001F600" + "1", mask.Mask("\U0001F600" + "1"));
        Assert.Equal("\U0001F600" + "1", mask.Unmask("\U0001F600" + "1"));
    }

    [Fact]
    public void NumberWithoutFractionAllowsEmptyAndRejectsLetters()
    {
        var mask = MaskPattern.NumberFormat(',');
        Assert.True(mask.IsValid(""));
        Assert.False(mask.IsValid("12a"));
        Assert.True(mask.IsValidAt(R('x'), 0));   // Rust: Number always accepts at a position; validity is checked on the whole text
    }
}
