using System.Text;
using System.Globalization;

namespace GpuiKit.Core;

public enum StepAction
{
    Decrement,
    Increment,
}

/// <summary>Pure editing rules from <c>number_input.rs</c> and <c>otp_input.rs</c>.</summary>
public static class InputRules
{
    /// <summary>
    /// Steps a numeric string, preserving decimal precision and range direction. Port of <c>step_value</c>.
    /// Returns null when the step would not move the value (e.g. already at the bound).
    /// </summary>
    public static string? StepValue(string value, StepAction action, double step, double? min, double? max)
    {
        double? current = TryParse(value.Trim());
        var delta = action == StepAction.Increment ? step : -step;
        var newValue = (current ?? 0d) + delta;
        var digits = Math.Max(FractionDigits(value), FractionDigits(RustDisplay(step)));
        if (min is { } lo && newValue < lo)
        {
            newValue = lo;
            digits = Math.Max(digits, FractionDigits(RustDisplay(lo)));
        }
        if (max is { } hi && newValue > hi)
        {
            newValue = hi;
            digits = Math.Max(digits, FractionDigits(RustDisplay(hi)));
        }

        if (current is { } c)
        {
            var moved = action == StepAction.Increment ? newValue > c : newValue < c;
            if (!moved)
            {
                return null;
            }
        }
        return newValue.ToString("F" + digits, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Digits after the '.' in the text (Rust: <c>value.split('.').nth(1).len()</c>, so only the first fractional segment counts
    /// and any trailing characters, such as an exponent, are counted as digits too).
    /// </summary>
    private static int FractionDigits(string value)
    {
        var parts = value.Split('.');
        return parts.Length > 1 ? parts[1].Length : 0;
    }

    // Rust's f64 parse accepts "1e3", "inf", "nan", "+5", ".5", "5."; .NET's accepts most but not "inf"/"nan" by the same names.
    private static double? TryParse(string s)
    {
        if (s.Length == 0)
        {
            return null;
        }
        var lower = s.ToLowerInvariant();
        switch (lower.TrimStart('+', '-'))
        {
            case "inf" or "infinity":
                return lower.StartsWith('-') ? double.NegativeInfinity : double.PositiveInfinity;
            case "nan":
                return double.NaN;
        }
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    /// <summary>Rust <c>f64::to_string()</c>: shortest round-trip digits, never in exponent form.</summary>
    internal static string RustDisplay(double d)
    {
        var r = d.ToString("R", CultureInfo.InvariantCulture);
        if (!r.Contains('E'))
        {
            return r;
        }
        return ((decimal)d).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// OTP keyboard editing: "backspace" removes the last char; a digit (ASCII or full-width U+FF10..FF19, taken from
    /// <paramref name="key"/> then <paramref name="keyChar"/>) appends if under <paramref name="length"/>; anything else is
    /// ignored (null). Port of <c>OtpState::edit_value</c>. Lengths count Unicode scalars, as Rust's <c>chars()</c> does.
    /// </summary>
    public static string? OtpEditValue(string value, string key, string? keyChar, int length)
    {
        var chars = value.EnumerateRunes().Select(r => r.ToString()).ToList();
        if (key == "backspace")
        {
            if (chars.Count > 0)
            {
                chars.RemoveAt(chars.Count - 1);
            }
        }
        else
        {
            var digit = ToDigitChar(FirstRune(key)) ?? ToDigitChar(FirstRune(keyChar));
            if (digit is null)
            {
                return null;
            }
            if (chars.Count >= length)
            {
                return null;
            }
            chars.Add(digit.Value.ToString());
        }
        return string.Concat(chars);
    }

    private static Rune? FirstRune(string? s)
    {
        if (string.IsNullOrEmpty(s))
        {
            return null;
        }
        return s.EnumerateRunes().First();
    }

    /// <summary>ASCII digit as-is; full-width digit (U+FF10..FF19) mapped to ASCII; otherwise null.</summary>
    private static char? ToDigitChar(Rune? rune)
    {
        if (rune is not { } r)
        {
            return null;
        }
        if (r.Value is >= '0' and <= '9')
        {
            return (char)r.Value;
        }
        // Rust: (value as u32).checked_sub('０') then char::from_digit(d, 10) => 0..=9 only.
        var offset = r.Value - 0xFF10;
        return offset is >= 0 and <= 9 ? (char)('0' + offset) : null;
    }
}
