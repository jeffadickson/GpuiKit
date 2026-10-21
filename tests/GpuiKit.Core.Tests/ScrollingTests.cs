using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Ports of the pure #[test] fns in virtual_list.rs (4) and auto_scroll.rs (1 pure; stop_clears_* needs the shared mutex state).
public class ScrollingTests
{
    private static (float[] Origins, float[] Sizes) Layout(params float[] sizes) => (Scrolling.OriginsFor(sizes), sizes);

    [Fact]
    public void VisibleRangeStartsAtTheFirstItemCrossingTheViewport()
    {
        var (o, s) = Layout(Enumerable.Repeat(20f, 10).ToArray());
        Assert.Equal((0, 5), Scrolling.VisibleRange(o, s, 0, 60));
        Assert.Equal((2, 7), Scrolling.VisibleRange(o, s, 50, 110));
    }

    [Fact]
    public void VisibleRangeOverdrawsOneItemPastTheViewportButNotPastTheEnd()
    {
        var (o, s) = Layout(Enumerable.Repeat(20f, 10).ToArray());
        Assert.Equal((7, 10), Scrolling.VisibleRange(o, s, 150, 210));
        Assert.Equal((0, 10), Scrolling.VisibleRange(o, s, 0, 500));
    }

    [Fact]
    public void VisibleRangeHandlesUnevenSizes()
    {
        var (o, s) = Layout(10, 30, 5, 50);
        Assert.Equal((1, 4), Scrolling.VisibleRange(o, s, 12, 44));
        Assert.Equal((3, 4), Scrolling.VisibleRange(o, s, 45, 50));
    }

    [Fact]
    public void VisibleRangeIsEmptyWithoutItemsOrPastTheContent()
    {
        var (o, s) = Layout();
        Assert.Equal((0, 0), Scrolling.VisibleRange(o, s, 0, 60));
        (o, s) = Layout(Enumerable.Repeat(20f, 10).ToArray());
        var (start, end) = Scrolling.VisibleRange(o, s, 300, 360);
        Assert.Equal(start, end);
    }

    [Fact]
    public void AutoScrollDeltaUsesDeadZoneAndSymmetricEdgeRamps()
    {
        // bounds: top 100, height 100 -> bottom 200
        Assert.Null(Scrolling.AutoScrollDelta(150, 100, 200));
        var top = Scrolling.AutoScrollDelta(80, 100, 200)!.Value;
        var bottom = Scrolling.AutoScrollDelta(220, 100, 200)!.Value;
        Assert.Equal(-bottom, top);
        Assert.True(top < -12f);
    }

    // ---- Extra ----

    [Fact]
    public void AutoScrollSpeedRampsFromMinToMaxAndCaps()
    {
        Assert.Equal(12f + 52f / 96f, Scrolling.AutoScrollDelta(185, 100, 200)!.Value, 3);  // 1px past the trigger (184): 12 + 52 * 1/96
        Assert.Equal(12f, Scrolling.AutoScrollDelta(184.0001f, 100, 200)!.Value, 2);     // at the trigger the ramp starts at MIN_SPEED
        Assert.Equal(64f, Scrolling.AutoScrollDelta(184 + 96, 100, 200)!.Value, 3);   // end of the ramp
        Assert.Equal(64f, Scrolling.AutoScrollDelta(10_000, 100, 200)!.Value, 3);     // capped
        Assert.Null(Scrolling.AutoScrollDelta(116, 100, 200));                         // exactly on the top trigger: still dead zone
        Assert.NotNull(Scrolling.AutoScrollDelta(115.9f, 100, 200));
    }

    [Fact]
    public void VisibleRangeWorksOnAHundredThousandItemsQuickly()
    {
        var sizes = Enumerable.Repeat(24f, 100_000).ToArray();
        var origins = Scrolling.OriginsFor(sizes);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = (0, 0);
        for (var i = 0; i < 10_000; i++) r = Scrolling.VisibleRange(origins, sizes, 1_200_000, 1_200_600);
        Assert.True(sw.ElapsedMilliseconds < 500, $"10k lookups took {sw.ElapsedMilliseconds} ms");
        Assert.Equal((50_000, 50_027), r);
    }
}
