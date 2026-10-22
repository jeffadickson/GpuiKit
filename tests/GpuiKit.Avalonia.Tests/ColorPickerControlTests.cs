using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using GpuiKit.Avalonia.Controls;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Tests;

public class ColorPickerControlTests
{
    private static (Window, GkColorPicker) Make(Color? initial = null)
    {
        var p = new GkColorPicker { Color = initial };
        var win = new Window { Width = 400, Height = 300, Content = p };
        win.Show();
        return (win, p);
    }

    // Popup content lives in its own visual root, so search the popup child as well as the control.
    private static IEnumerable<Control> Everything(GkColorPicker p)
    {
        var popup = p.GetVisualDescendants().OfType<Popup>().First();
        var inner = popup.Child is { } child ? new[] { child }.Concat(child.GetVisualDescendants().OfType<Control>()) : Enumerable.Empty<Control>();
        return p.GetVisualDescendants().OfType<Control>().Concat(inner);
    }

    private static T Part<T>(GkColorPicker p, string name) where T : Control =>
        Everything(p).OfType<T>().First(x => x.Name == name);

    [AvaloniaFact]
    public void ColorPropertyFeedsTheModelAndTheSwatch()
    {
        var (_, p) = Make(Color.FromRgb(255, 0, 0));
        Assert.Equal("#ff0000", p.Model.HexText.ToLowerInvariant().Substring(0, 7));
        var brush = Assert.IsType<SolidColorBrush>(Part<Border>(p, "PART_Preview").Background);
        Assert.Equal(Color.FromRgb(255, 0, 0), brush.Color);
    }

    [AvaloniaFact]
    public void HslaRoundTripsThroughAvaloniaColour()
    {
        var c = Color.FromRgb(59, 130, 246);
        Assert.Equal(c, GkColorPicker.ToColor(GkColorPicker.ToHsla(c)));
    }

    [AvaloniaFact]
    public void PaletteClickCommitsClosesAndRaisesTheColourProperty()
    {
        var (_, p) = Make();
        p.Model.SetOpen(true);
        var swatch = Everything(p).OfType<Button>().First(b => (string?)b.Tag == "#3b82f6");
        swatch.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.False(p.Model.IsOpen);
        Assert.Equal(Color.Parse("#3b82f6"), p.Color);
    }

    [AvaloniaFact]
    public void SlidersCommitAndRewriteHexWithoutMovingThemselves()
    {
        var (_, p) = Make(Color.FromRgb(255, 0, 0));
        var l = Part<Slider>(p, "PART_L");
        l.Value = 0.25;
        Assert.NotNull(p.Color);
        Assert.Equal(0.25, l.Value, 3);
        Assert.Equal(p.Model.HexText, Part<TextBox>(p, "PART_Hex").Text);
    }

    [AvaloniaFact]
    public void TypingAValidHexCommitsWithoutRewritingTheField()
    {
        var (_, p) = Make();
        var hex = Part<TextBox>(p, "PART_Hex");
        hex.Text = "#00ff00";
        Assert.Equal(Color.FromRgb(0, 255, 0), p.Color);
        Assert.Equal("#00ff00", hex.Text);
        hex.Text = "#00ff0";   // 5 digits is invalid: leaves the committed colour alone
        Assert.Equal(Color.FromRgb(0, 255, 0), p.Color);
    }

    [AvaloniaFact]
    public void ClearingTheColourClearsTheModel()
    {
        var (_, p) = Make(Color.FromRgb(1, 2, 3));
        p.Color = null;
        Assert.Null(p.Model.Value);
        Assert.Equal("", p.Model.HexText);
    }
}
