using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Ports of the pure #[test] fns in slider.rs (4), number_input.rs (1) and otp_input.rs (2).
public class InputModelTests
{
    [Fact]
    public void LegacyValueConversionsAndClampingArePreserved()
    {
        Assert.Equal(new SliderValue.Single(5f), (SliderValue)5f);
        Assert.Equal(new SliderValue.Range(2f, 8f), (SliderValue)(2f, 8f));
        Assert.Equal(
            new SliderValue.Range(0f, 10f),
            new SliderValue.Range(-1f, 12f).Clamp(0f, 10f));
    }

    [Fact]
    public void LegacyLinearStateKeepsPercentageAndRangeOrdering()
    {
        var state = new SliderModel().Min(0f).Max(200f).DefaultValue((50f, 150f));
        Assert.Equal(new SliderValue.Range(50f, 150f), state.Value);
        Assert.Equal((0.25f, 0.75f), state.Percentage);
    }

    [Fact]
    public void LegacyLogarithmicStateKeepsMapping()
    {
        var state = new SliderModel().Min(1f).Max(1000f).WithScale(SliderScale.Logarithmic).DefaultValue(10f);
        Assert.True(Math.Abs(state.Percentage.End - 1f / 3f) < 0.0001f);
    }

    [Fact]
    public void LegacyLogarithmicValidationIsPreserved()
    {
        // #[should_panic(expected = "`min` must be greater than 0")]: new() has min 0, so switching to log must fail.
        var ex = Assert.Throws<InvalidOperationException>(() => new SliderModel().WithScale(SliderScale.Logarithmic));
        Assert.Contains("`min` must be greater than 0", ex.Message);
    }

    [Fact]
    public void SteppingPreservesPrecisionAndDirectionalBounds()
    {
        Assert.Equal("0.3", InputRules.StepValue("0.1", StepAction.Increment, 0.2, null, null));
        Assert.Null(InputRules.StepValue("10", StepAction.Decrement, 1, 10, null));
        Assert.Equal("100.0", InputRules.StepValue("99.5", StepAction.Increment, 1, null, 100));
        Assert.Null(InputRules.StepValue("10", StepAction.Increment, 1, null, 10));
        Assert.Equal("0", InputRules.StepValue("5", StepAction.Decrement, 10, 0, null));
    }

    [Fact]
    public void KeyboardEditingBackspacesAndStopsAtLength()
    {
        Assert.Equal("1", InputRules.OtpEditValue("12", "backspace", null, 4));
        Assert.Equal("123", InputRules.OtpEditValue("12", "３", null, 4)); // full-width 3
        Assert.Null(InputRules.OtpEditValue("1234", "5", null, 4));
        Assert.Null(InputRules.OtpEditValue("12", "left", null, 4));
    }

    [Fact]
    public void ProgrammaticValuesRemainUnfilteredForCompatibility()
    {
        // Rust asserts SharedString identity (trivially true) and that a non-digit key is ignored.
        Assert.Null(InputRules.OtpEditValue("token", "x", null, 2));
    }

    // ---- Extra (no Rust counterpart) ----

    [Theory]
    [InlineData("", StepAction.Increment, 1.0, "1")]
    [InlineData("abc", StepAction.Increment, 1.0, "1")]
    [InlineData("  7 ", StepAction.Increment, 1.0, "8")]
    [InlineData("1.25", StepAction.Increment, 1.0, "2.25")]
    [InlineData("1", StepAction.Increment, 0.5, "1.5")]
    [InlineData("0", StepAction.Decrement, 1.0, "-1")]
    public void StepValueEdgeCases(string value, StepAction action, double step, string expected)
    {
        Assert.Equal(expected, InputRules.StepValue(value, action, step, null, null));
    }

    [Fact]
    public void StepClampsToBoundsAndUsesTheirPrecision()
    {
        // digits = max(value digits, step digits, bound digits): "2.4"->1, step "1"->0, bound "2.5"->1  => "2.5"
        Assert.Equal("2.5", InputRules.StepValue("2.4", StepAction.Increment, 1, null, 2.5));
        // "0.05" has 2 fractional digits, so the clamped result keeps that precision
        Assert.Equal("0.00", InputRules.StepValue("0.05", StepAction.Decrement, 1, 0, null));
    }

    [Fact]
    public void LogarithmicMappingRoundTripsAndEndpointsAreExact()
    {
        var s = new SliderModel().Min(1f).Max(1000f).WithScale(SliderScale.Logarithmic);
        Assert.Equal(1f, s.PercentageToValue(0f), 3);
        Assert.Equal(1000f, s.PercentageToValue(1f), 2);
        Assert.Equal(0.5f, s.ValueToPercentage(s.PercentageToValue(0.5f)), 4);
    }

    [Fact]
    public void LinearMappingAndEmptyRange()
    {
        var s = new SliderModel().Min(10f).Max(20f);
        Assert.Equal(15f, s.PercentageToValue(0.5f));
        Assert.Equal(0.5f, s.ValueToPercentage(15f));
        var empty = new SliderModel().Min(5f).Max(5f);
        Assert.Equal(0f, empty.ValueToPercentage(5f));
    }

    [Fact]
    public void SingleValueIsClampedForThumbPositionOnly()
    {
        var s = new SliderModel().Min(0f).Max(10f).DefaultValue(50f);
        Assert.Equal(new SliderValue.Single(50f), s.Value);   // stored value is not clamped (as in Rust)
        Assert.Equal((0f, 1f), s.Percentage);                 // thumb is
    }

    [Fact]
    public void OtpIgnoresNonDigitsKeyCharFallbackAndCountsScalars()
    {
        Assert.Equal("12", InputRules.OtpEditValue("1", "unidentified", "2", 4)); // falls back to key_char
        Assert.Null(InputRules.OtpEditValue("", "٣", null, 4));               // Arabic-indic digit: not accepted
        Assert.Equal("", InputRules.OtpEditValue("", "backspace", null, 4));
        Assert.Equal("", InputRules.OtpEditValue("1", "backspace", null, 4));
        // a value holding an astral scalar counts it as one char and backspace removes it whole
        Assert.Equal("1", InputRules.OtpEditValue("1😀", "backspace", null, 4));
    }
}
