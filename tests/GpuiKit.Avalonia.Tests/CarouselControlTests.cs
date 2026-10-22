using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using GpuiKit.Avalonia.Controls;

namespace GpuiKit.Avalonia.Tests;

public class CarouselControlTests
{
    private static (Window, GkCarousel) Make(int count = 3, Orientation o = Orientation.Horizontal)
    {
        var c = new GkCarousel { Orientation = o };
        for (var i = 0; i < count; i++) c.Items.Add(new TextBlock { Text = $"Slide {i}" });
        var win = new Window { Width = 400, Height = 300, Content = c };
        win.Show();
        return (win, c);
    }

    private static double Offset(GkCarousel c) => ((TranslateTransform)c.FindTrack().RenderTransform!).X;

    [AvaloniaFact]
    public void ItemsFillTheViewportAndSelectionStartsAtZero()
    {
        var (_, c) = Make();
        Assert.Equal(3, c.Model.ItemCount);
        Assert.Equal(0, c.SelectedIndex);
        Assert.All(c.Items, i => Assert.True(i.Width > 100));
        Assert.Equal(0, Offset(c));
    }

    [AvaloniaFact]
    public void SelectedIndexMovesTheTrackBySlideWidth()
    {
        var (_, c) = Make();
        c.SelectedIndex = 2;
        Assert.Equal(2, c.Model.SelectedIndex);
        Assert.Equal(-2 * c.Items[0].Width, Offset(c), 3);
    }

    [AvaloniaFact]
    public void NextAndPreviousButtonsFollowTheModel()
    {
        var (_, c) = Make();
        Assert.False(c.FindPart<Button>("PART_Previous").IsEnabled);
        c.FindPart<Button>("PART_Next").RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(1, c.SelectedIndex);
        c.SelectedIndex = 2;
        Assert.False(c.FindPart<Button>("PART_Next").IsEnabled);
    }

    [AvaloniaFact]
    public void ADragPastHalfASlideSelectsTheNextSlideOnRelease()
    {
        var (win, c) = Make();
        var w = c.Items[0].Width;
        Assert.True(c.Model.BeginDrag(new GpuiKit.Core.Point(300, 50)));
        Assert.True(c.Model.UpdateDrag(new GpuiKit.Core.Point((float)(300 - w * 0.7), 50)));
        Assert.True(c.Model.FinishDrag());
        Assert.Equal(1, c.Model.SelectedIndex);
        _ = win;
    }

    [AvaloniaFact]
    public void VerticalOrientationStacksSlides()
    {
        var (_, c) = Make(3, Orientation.Vertical);
        c.SelectedIndex = 1;
        Assert.Equal(-c.Items[0].Height, ((TranslateTransform)c.FindTrack().RenderTransform!).Y, 3);
    }
}

internal static class CarouselTestExt
{
    public static StackPanel FindTrack(this GkCarousel c) => c.FindPart<StackPanel>("PART_Track");

    public static T FindPart<T>(this GkCarousel c, string name) where T : Control =>
        global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(c).OfType<T>().First(x => x.Name == name);
}
