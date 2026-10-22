using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Ports of the two pure #[test] fns on ThumbGeometry in scrollbar.rs, plus extras.
public class ThumbGeometryTests
{
    [Fact]
    public void FullTrackThumbDoesNotResetTheScrollOffset()
    {
        var g = ThumbGeometry.Create(20, 40, 40, 500, 0, 4, 64);
        var offset = new Point(0, -100);
        Assert.Equal(offset, g.DragOffset(Axis.Vertical, new Point(0, 50), new Point(0, 8), offset));
    }

    [Fact]
    public void ThumbGeometryMapsContentViewportToPaddedTrack()
    {
        var g = ThumbGeometry.Create(20, 96, 80, 160, 0, 0, 0);
        Assert.Equal(48f, g.Length);
        Assert.Equal(48f, g.Travel);
        Assert.Equal(80f, g.Extent);
        Assert.Equal(-80f, g.OffsetFor(68, 0));

        var barely = ThumbGeometry.Create(20, 96, 80, 85, 0, 0, 0);
        Assert.Equal(5f, barely.Extent);
        Assert.True(barely.Travel > 0f);
        Assert.Equal(-5f, barely.OffsetFor(20 + barely.Travel, 0));
    }

    [Fact]
    public void StartAndOffsetAreInverses()
    {
        var g = ThumbGeometry.Create(10, 200, 100, 400, 0, 2, 20);
        foreach (var offset in new[] { 0f, -50f, -150f, -300f })
        {
            var start = g.Start(offset);
            Assert.Equal(offset, g.OffsetFor(start, 0), 3);
        }
    }

    [Fact]
    public void MinimumLengthIsHonouredAndInsetIsCapped()
    {
        var g = ThumbGeometry.Create(0, 100, 10, 10_000, 0, 999, 30);
        Assert.Equal(30f, g.Length + g.Inset * 2f);   // logical length = min length
        Assert.Equal(15f, g.Inset);                   // inset capped at half the logical length
        Assert.Equal(0f, g.Length);
    }

    [Fact]
    public void MarginEndShrinksTheTrackAndPositionsClamp()
    {
        var g = ThumbGeometry.Create(0, 100, 50, 100, 20, 0, 0);
        Assert.Equal(80f, g.Length + g.Travel);        // track = 100 - 20
        Assert.Equal(0f, g.OffsetFor(-500, 0));        // clamped at the start
        Assert.Equal(-g.Extent, g.OffsetFor(500, 0));  // and at the end
    }

    [Fact]
    public void HorizontalDragChangesOnlyX()
    {
        var g = ThumbGeometry.Create(0, 100, 50, 100, 0, 0, 0);
        var r = g.DragOffset(Axis.Horizontal, new Point(25, 999), new Point(0, 0), new Point(-1, -7));
        Assert.Equal(-7f, r.Y);
        Assert.Equal(-g.Extent * 0.5f, r.X, 3);
    }
}
