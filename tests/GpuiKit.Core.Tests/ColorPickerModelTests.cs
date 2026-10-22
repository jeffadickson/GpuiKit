using System.Text.RegularExpressions;
using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Ports of the model-level #[gpui::test]s in color_picker.rs (the ColorPicker root keyboard test needs GPUI focus and is not ported).
public class ColorPickerModelTests
{
    [Fact]
    public void DefaultValueReachesTheHexFieldAndSliders()
    {
        var model = new ColorPickerModel().DefaultValue(new Hsla(0f, 1f, 0.5f, 1f));
        Assert.Equal("#FF0000", model.HexText);
        Assert.Equal(0.5f, model.Sliders.L);
    }

    [Fact]
    public void PreviewDoesNotChangeTheCommittedValue()
    {
        var model = new ColorPickerModel();
        var committed = new Hsla(0.1f, 0.2f, 0.3f, 1f);
        var previewed = new Hsla(0.6f, 0.7f, 0.8f, 1f);
        model.SetValue(committed);
        model.PreviewColor(previewed);
        Assert.Equal(committed, model.Value);
        Assert.Equal(previewed, model.DisplayedColor);

        model.ClearPreview();
        Assert.Equal(committed, model.DisplayedColor);
    }

    [Fact]
    public void InvalidHexLeavesPreviewAndValueAlone()
    {
        var model = new ColorPickerModel();
        var color = new Hsla(0.1f, 0.2f, 0.3f, 1f);
        model.SetValue(color);
        Assert.False(model.PreviewHex("#nope"));
        Assert.Null(model.CommitHex("#12"));
        Assert.Equal(color, model.Preview);
        Assert.Equal(color, model.Value);
    }

    [Fact]
    public void PaletteSelectionClosesButASliderUpdateStaysOpen()
    {
        var model = new ColorPickerModel();
        var changes = new List<Hsla?>();
        model.Change += changes.Add;

        model.SetOpen(true);
        model.UpdateColor(new Hsla(0.2f, 0.3f, 0.4f, 1f));
        Assert.True(model.IsOpen);

        model.SelectColor(new Hsla(0.5f, 0.6f, 0.7f, 1f));
        Assert.False(model.IsOpen);
        Assert.Equal(2, changes.Count);
    }

    [Fact]
    public void CommittingHexUpdatesTheValueAndCloses()
    {
        var model = new ColorPickerModel();
        model.SetOpen(true);
        var committed = model.CommitHex("#ff0000");
        Assert.Equal(committed, model.Value);
        Assert.Equal(committed, model.Preview);
        Assert.False(model.IsOpen);
    }

    [Fact]
    public void OpenAndActivePanelAreControlled()
    {
        var model = new ColorPickerModel();
        model.ToggleOpen();
        model.SetActiveTab(1);
        Assert.True(model.IsOpen);
        Assert.Equal(1, model.ActiveTab);
    }

    // ---- Extra ----

    [Fact]
    public void ProgrammaticSettersAreSilentButUserActionsEmit()
    {
        var model = new ColorPickerModel();
        var count = 0;
        model.Change += _ => count++;
        model.SetValue(new Hsla(0.1f, 0.5f, 0.5f, 1f));
        model.ClearValue();
        model.DefaultValue(new Hsla(0.3f, 0.5f, 0.5f, 1f));
        Assert.Equal(0, count);
        model.UpdateColor(new Hsla(0.4f, 0.5f, 0.5f, 1f));
        model.SetSliders(0.5f, 0.5f, 0.5f, 1f);
        Assert.Equal(2, count);
    }

    [Fact]
    public void SliderChangeRewritesHexButNotTheSliders()
    {
        var model = new ColorPickerModel();
        model.SetSliders(0f, 1f, 0.5f, 1f);
        Assert.Equal("#FF0000", model.HexText);
        Assert.Equal((0f, 1f, 0.5f, 1f), model.Sliders);
        Assert.Equal(new Hsla(0f, 1f, 0.5f, 1f), model.Value);
    }

    [Fact]
    public void TypingValidHexDrivesTheSlidersWithoutRewritingTheText()
    {
        var model = new ColorPickerModel();
        model.TypeHex("#00ff00");
        Assert.Equal("#00ff00", model.HexText);                 // text stays exactly as typed
        Assert.Equal(1f / 3f, model.Sliders.H, 3);              // green hue
        Assert.Null(model.Value);                               // typing previews; it does not commit
        model.TypeHex("#00f");                                  // valid 3-digit
        Assert.Equal(2f / 3f, model.Sliders.H, 3);
        model.TypeHex("#00");                                   // incomplete: sliders keep their last value
        Assert.Equal(2f / 3f, model.Sliders.H, 3);
    }

    [Fact]
    public void ClearPreviewRestoresTheCommittedHex()
    {
        var model = new ColorPickerModel();
        model.SetValue(new Hsla(0f, 1f, 0.5f, 1f));
        model.PreviewColor(new Hsla(0.5f, 1f, 0.5f, 1f));
        Assert.Equal("#00FFFF", model.HexText);
        model.ClearPreview();
        Assert.Equal("#FF0000", model.HexText);
        model.ClearPreview();                                   // already equal: no-op
        Assert.Equal("#FF0000", model.HexText);
    }

    [Fact]
    public void ClearValueEmptiesTheHexField()
    {
        var model = new ColorPickerModel().DefaultValue(new Hsla(0f, 1f, 0.5f, 1f));
        model.ClearValue();
        Assert.Null(model.Value);
        Assert.Equal("", model.HexText);
    }

    [Theory]
    [InlineData("#", true)]
    [InlineData("#fff", true)]
    [InlineData("#12345678", true)]
    [InlineData("#123456789", false)]
    [InlineData("fff", false)]
    [InlineData("#xyz", false)]
    public void HexInputPatternMatchesRust(string text, bool expected)
    {
        Assert.Equal(expected, Regex.IsMatch(text, HslaHex.InputPattern));
    }

    [Theory]
    [InlineData(0f, 1f, 0.5f, 255, 0, 0)]
    [InlineData(1f / 3f, 1f, 0.5f, 0, 255, 0)]
    [InlineData(2f / 3f, 1f, 0.5f, 0, 0, 255)]
    [InlineData(0f, 0f, 1f, 255, 255, 255)]
    [InlineData(0f, 0f, 0f, 0, 0, 0)]
    public void HslToRgbMatchesStandardColours(float h, float s, float l, int r, int g, int b)
    {
        var rgba = new Hsla(h, s, l, 1f).ToRgba();
        Assert.Equal(r, (int)Math.Round(rgba.R * 255));
        Assert.Equal(g, (int)Math.Round(rgba.G * 255));
        Assert.Equal(b, (int)Math.Round(rgba.B * 255));
    }

    [Fact]
    public void RgbaHslaRoundTrips()
    {
        foreach (var rgba in new[] { new RgbaF(0.8f, 0.2f, 0.4f, 1f), new RgbaF(0.1f, 0.9f, 0.5f, 0.5f), new RgbaF(0.3f, 0.3f, 0.3f, 1f) })
        {
            var back = Hsla.FromRgba(rgba).ToRgba();
            Assert.Equal(rgba.R, back.R, 4);
            Assert.Equal(rgba.G, back.G, 4);
            Assert.Equal(rgba.B, back.B, 4);
            Assert.Equal(rgba.A, back.A, 4);
        }
    }
}
