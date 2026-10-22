namespace GpuiKit.Core;

/// <summary>Hue, saturation, lightness, alpha, each 0..1 (gpui <c>Hsla</c>).</summary>
public readonly record struct Hsla(float H, float S, float L, float A)
{
    /// <summary>gpui <c>From&lt;Hsla&gt; for Rgba</c>: standard HSL to RGB with hue in 0..1.</summary>
    public RgbaF ToRgba()
    {
        var h = (H % 1f + 1f) % 1f * 6f;    // wrap into [0,6)
        var c = (1f - MathF.Abs(2f * L - 1f)) * S;
        var x = c * (1f - MathF.Abs(h % 2f - 1f));
        var m = L - c / 2f;
        var (r, g, b) = (int)MathF.Floor(h) switch
        {
            0 => (c, x, 0f),
            1 => (x, c, 0f),
            2 => (0f, c, x),
            3 => (0f, x, c),
            4 => (x, 0f, c),
            _ => (c, 0f, x),
        };
        return new RgbaF(r + m, g + m, b + m, A);
    }

    /// <summary>gpui <c>From&lt;Rgba&gt; for Hsla</c>.</summary>
    public static Hsla FromRgba(RgbaF c)
    {
        var max = MathF.Max(c.R, MathF.Max(c.G, c.B));
        var min = MathF.Min(c.R, MathF.Min(c.G, c.B));
        var l = (max + min) / 2f;
        var d = max - min;
        if (d == 0f)
        {
            return new Hsla(0f, 0f, l, c.A);
        }
        var s = l > 0.5f ? d / (2f - max - min) : d / (max + min);
        float h;
        if (max == c.R) h = (c.G - c.B) / d + (c.G < c.B ? 6f : 0f);
        else if (max == c.G) h = (c.B - c.R) / d + 2f;
        else h = (c.R - c.G) / d + 4f;
        return new Hsla(h / 6f, s, l, c.A);
    }
}

/// <summary>Hex text parsing/formatting over <see cref="Hsla"/>, matching the Rust <c>parse_hex</c>/<c>hex_string</c> contract.</summary>
public static class HslaHex
{
    /// <summary>Regex the hex input field is restricted to (Rust <c>HEX_PATTERN</c>): '#' then up to 8 hex digits.</summary>
    public const string InputPattern = @"^#[0-9a-fA-F]{0,8}$";

    public static Hsla? Parse(string text) => ColorPickerRules.ParseHex(text) is { } rgba ? Hsla.FromRgba(rgba) : null;

    public static string Format(Hsla color) => ColorPickerRules.HexString(color.ToRgba());
}

/// <summary>
/// State of a color picker: committed color, transient preview, open state, active tab, and the hex text plus HSLA component values kept in sync.
/// Port of the pure parts of <c>ColorPickerState</c> (base/color_picker.rs). Sliders are plain 0..1 numbers here; the control binds real sliders to them.
/// </summary>
public sealed class ColorPickerModel
{
    public Hsla? Value { get; private set; }

    public Hsla? Preview { get; private set; }

    public bool IsOpen { get; private set; }

    public int ActiveTab { get; private set; }

    /// <summary>The hex field text (what the input shows).</summary>
    public string HexText { get; private set; } = "";

    /// <summary>The H, S, L, A slider values (0..1), full precision (not round-tripped through hex).</summary>
    public (float H, float S, float L, float A) Sliders { get; private set; }

    /// <summary>Raised when a USER action commits a color (select, hex commit, slider); never for programmatic <see cref="SetValue"/>.</summary>
    public event Action<Hsla?>? Change;

    /// <summary>The previewed color, falling back to the committed one.</summary>
    public Hsla? DisplayedColor => Preview ?? Value;

    public ColorPickerModel DefaultValue(Hsla value)
    {
        UpdateValue(value, emit: false);
        return this;
    }

    public void SetValue(Hsla value) => UpdateValue(value, emit: false);

    public void ClearValue() => UpdateValue(null, emit: false);

    /// <summary>Updates the transient preview and the hex field that shows it.</summary>
    public void PreviewColor(Hsla value)
    {
        Preview = value;
        HexText = HslaHex.Format(value);
    }

    /// <summary>Drops the transient preview, restoring the committed color (and its hex).</summary>
    public void ClearPreview()
    {
        if (Preview == Value)
        {
            return;
        }
        Preview = Value;
        HexText = Value is { } v ? HslaHex.Format(v) : "";
    }

    /// <summary>Parses hex into the transient preview. Invalid or incomplete input leaves the preview unchanged. Does NOT rewrite the hex field (safe while typing).</summary>
    public bool PreviewHex(string text)
    {
        if (HslaHex.Parse(text) is not { } color)
        {
            return false;
        }
        Preview = color;
        return true;
    }

    /// <summary>Called when the user types in the hex field: previews it and, if valid, drives the sliders from it. The hex text stays as typed.</summary>
    public void TypeHex(string text)
    {
        HexText = text;
        if (PreviewHex(text))
        {
            WriteSliders(Preview!.Value);
        }
    }

    /// <summary>Parses and commits a hex color, closing the picker on success. Returns the color, or null if invalid (state untouched).</summary>
    public Hsla? CommitHex(string text)
    {
        if (HslaHex.Parse(text) is not { } color)
        {
            return null;
        }
        SelectColor(color);
        return color;
    }

    /// <summary>Commits a color and closes the picker, as a palette selection does.</summary>
    public void SelectColor(Hsla value)
    {
        IsOpen = false;
        UpdateValue(value, emit: true);
    }

    /// <summary>Commits a color WITHOUT changing the open state, as a slider drag does.</summary>
    public void UpdateColor(Hsla value) => UpdateValue(value, emit: true);

    /// <summary>A slider moved: commits the slider color and rewrites the hex, but leaves the sliders alone (rewriting them would fight the drag).</summary>
    public void SetSliders(float h, float s, float l, float a)
    {
        Sliders = (h, s, l, a);
        var color = new Hsla(h, s, l, a);
        Value = color;
        Preview = color;
        HexText = HslaHex.Format(color);
        Change?.Invoke(color);
    }

    public void SetOpen(bool open) => IsOpen = open;

    public void ToggleOpen() => IsOpen = !IsOpen;

    public void SetActiveTab(int tab) => ActiveTab = tab;

    private void UpdateValue(Hsla? value, bool emit)
    {
        Value = value;
        Preview = value;
        HexText = value is { } v ? HslaHex.Format(v) : "";
        // Drive the sliders from the full-precision color rather than letting the hex round-trip do it.
        if (value is { } color)
        {
            WriteSliders(color);
        }
        if (emit)
        {
            Change?.Invoke(value);
        }
    }

    private void WriteSliders(Hsla c) => Sliders = (c.H, c.S, c.L, c.A);
}
