using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using GpuiKit.Avalonia.Controls;

namespace GpuiKit.Avalonia.Tests;

public class CarouselControlTests
{
    private static (Window, GkCarousel) Make(int count = 3, Orientation o = Orientation.Horizontal, bool loop = false, bool instant = true)
    {
        var c = new GkCarousel { Orientation = o, IsLooping = loop };
        if (instant) c.SnapDuration = TimeSpan.Zero;
        for (var i = 0; i < count; i++) c.Items.Add(new TextBlock { Text = $"Slide {i}" });
        var win = new Window { Width = 400, Height = 300, Content = c };
        win.Show();
        return (win, c);
    }

    private static double Offset(GkCarousel c) => ((TranslateTransform)c.FindTrack().RenderTransform!).X;

    private static double ItemShift(GkCarousel c, int i) => c.Items[i].RenderTransform is TranslateTransform t ? t.X : 0;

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

    [AvaloniaFact]
    public void SnapEasesTowardTheTargetAndLandsExactly()
    {
        var (_, c) = Make(instant: false);
        var w = c.Items[0].Width;
        c.SelectedIndex = 1;
        Assert.True(c.IsSnapping);
        Assert.Equal(0, Offset(c), 3);                          // starts where it was
        c.Step(125);                                            // half of the default 250ms
        var mid = Offset(c);
        Assert.True(mid < -w * 0.5 && mid > -w, $"ease-out is past halfway at half time, was {mid}");
        c.Step(200);
        Assert.False(c.IsSnapping);
        Assert.Equal(-w, Offset(c), 3);
    }

    [AvaloniaFact]
    public void ANewSelectionRestartsTheAnimationFromTheCurrentOffset()
    {
        var (_, c) = Make(instant: false);
        var w = c.Items[0].Width;
        c.SelectedIndex = 2;
        c.Step(100);
        var partway = Offset(c);
        c.SelectedIndex = 0;
        Assert.Equal(partway, Offset(c), 3);                    // no jump when retargeting
        c.Step(400);
        Assert.Equal(0, Offset(c), 3);
        _ = w;
    }

    [AvaloniaFact]
    public void ResizingStopsAnyAnimationAndRealignsWithoutEasing()
    {
        var (win, c) = Make(instant: false);
        c.SelectedIndex = 2;
        c.Step(50);
        c.Width = 300;   // the headless window cannot be resized, so resize the carousel itself
        win.UpdateLayout();
        Assert.False(c.IsSnapping);
        Assert.Equal(-2 * c.Items[0].Width, Offset(c), 3);
    }

    [AvaloniaFact]
    public void LoopingCarouselKeepsAllButtonsEnabledAndWrapsAround()
    {
        var (_, c) = Make(loop: true);
        Assert.NotNull(c.Model.LoopRunway);
        Assert.True(c.FindPart<Button>("PART_Previous").IsEnabled);   // looping: both directions always available
        c.Model.SelectPrevious();                                      // 0 -> 2 wraps backwards
        Assert.Equal(2, c.Model.SelectedIndex);
        c.Model.SelectNext();                                          // 2 -> 0 wraps forwards
        Assert.Equal(0, c.Model.SelectedIndex);
    }

    [AvaloniaFact]
    public void ALoopWrapTravelsOneSlideInsteadOfTheWholeTrack()
    {
        var (_, c) = Make(loop: true, instant: false);
        var w = c.Items[0].Width;
        var start = Offset(c);
        c.FindPart<Button>("PART_Previous").RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));   // 0 -> 2, wrapped
        Assert.True(c.IsSnapping);
        c.Step(100);
        var mid = Offset(c);
        Assert.True(Math.Abs(mid - start) < w, $"a wrap must move less than one slide at this point, moved {Math.Abs(mid - start)}");
        c.Step(400);
        Assert.False(c.IsSnapping);
        Assert.Equal(2, c.SelectedIndex);
    }

    [AvaloniaFact]
    public void LoopingPaintsItemsInTheCycleNearestTheViewport()
    {
        var (_, c) = Make(loop: true);
        c.SelectedIndex = 2;
        // Settled on the last slide: the first slide should be painted one cycle ahead (to the right of slide 2), not far to the left.
        var cycle = c.Model.LoopRunway!.Value;
        Assert.Equal(cycle, ItemShift(c, 0), 3);
        Assert.Equal(0, ItemShift(c, 2), 3);
    }

    [AvaloniaFact]
    public void NonLoopingCarouselHasNoItemShifts()
    {
        var (_, c) = Make();
        c.SelectedIndex = 2;
        Assert.All(Enumerable.Range(0, 3), i => Assert.Equal(0, ItemShift(c, i), 3));
    }
}

internal static class CarouselTestExt
{
    public static StackPanel FindTrack(this GkCarousel c) => c.FindPart<StackPanel>("PART_Track");

    public static T FindPart<T>(this GkCarousel c, string name) where T : Control =>
        global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(c).OfType<T>().First(x => x.Name == name);
}