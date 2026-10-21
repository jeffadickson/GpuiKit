using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// One-to-one with #[test] fns in crates/base/src/positioner.rs (all 15 of them, including the
// ones "migrated from tooltip"). The Rust element-level code is not ported, so no tests for it.
public class PositionerTests
{
    private const float MarginPx = 4f;
    private static readonly Size Viewport = new(500f, 400f);
    private static Edges<float> M(float v = MarginPx) => Edges<float>.All(v);

    private static Rect Trigger(float x, float y, float w, float h) => new(x, y, w, h);

    private static ResolvedPosition Side(Rect trigger, Placement? placement, Align align, Size popup) =>
        Positioner.Resolve(new PositionStrategy.Side(trigger, placement, align, 0f), popup, Viewport, M());

    [Fact]
    public void PrefersTheRequestedSideWhenItFits()
    {
        var position = Side(Trigger(200, 200, 40, 20), Placement.Top, Align.Center, new Size(80, 30));

        Assert.Equal(Placement.Top, position.Placement);
        Assert.Equal(200f, position.Bounds.Bottom);
    }

    [Fact]
    public void FlipsToTheOppositeSideWhenThePreferredSideDoesNotFit()
    {
        var position = Side(Trigger(200, 10, 40, 20), Placement.Top, Align.Center, new Size(80, 60));

        Assert.Equal(Placement.Bottom, position.Placement);
        Assert.Equal(30f, position.Bounds.Top);
    }

    [Fact]
    public void ClampsIntoTheViewportWhileKeepingTheFlippedSide()
    {
        var position = Side(Trigger(480, 200, 40, 20), Placement.Bottom, Align.Center, new Size(120, 30));

        Assert.Equal(Placement.Bottom, position.Placement);
        Assert.Equal(Viewport.Width - MarginPx, position.Bounds.Right);
    }

    [Fact]
    public void AlignmentSelectsTheLeadingCenterOrTrailingEdge()
    {
        var trigger = Trigger(200, 200, 100, 20);
        var popup = new Size(40, 30);

        var start = Side(trigger, Placement.Bottom, Align.Start, popup);
        var center = Side(trigger, Placement.Bottom, Align.Center, popup);
        var end = Side(trigger, Placement.Bottom, Align.End, popup);

        Assert.Equal(200f, start.Bounds.Left);
        Assert.Equal(230f, center.Bounds.Left);
        Assert.Equal(260f, end.Bounds.Left);
    }

    [Fact]
    public void SideOffsetAddsAGapBetweenTriggerAndPopup()
    {
        var position = Positioner.Resolve(
            new PositionStrategy.Side(Trigger(200, 200, 40, 20), Placement.Bottom, Align.Center, 8f),
            new Size(40, 30), Viewport, M());

        Assert.Equal(228f, position.Bounds.Top);
    }

    [Fact]
    public void CornerPositioningPlacesTheNamedCornerAndNeverReportsASide()
    {
        var position = Positioner.Resolve(
            new PositionStrategy.Corner(Anchor.TopLeft, new Point(100, 100)),
            new Size(40, 30), Viewport, M());

        Assert.Null(position.Placement);
        Assert.Equal(new Point(100, 100), position.Bounds.Origin);
    }

    [Fact]
    public void CornerPositioningClampsButDoesNotFlip()
    {
        var position = Positioner.Resolve(
            new PositionStrategy.Corner(Anchor.TopLeft, new Point(480, 390)),
            new Size(40, 30), Viewport, M());

        Assert.Null(position.Placement);
        Assert.Equal(Viewport.Width - MarginPx, position.Bounds.Right);
        Assert.Equal(Viewport.Height - MarginPx, position.Bounds.Bottom);
    }

    [Fact]
    public void CornerPositionCanBeUpdatedWithoutRebuildingThePositioner()
    {
        var spec = PositionerSpec.Corner(Anchor.TopLeft, new Point(10, 20)).WithPosition(new Point(30, 40));

        var corner = Assert.IsType<PositionStrategy.Corner>(spec.Strategy);
        Assert.Equal(new Point(30, 40), corner.Position);
    }

    // A tiled edge draws no shadow, so a popup may run right up to the margin there.
    [Fact]
    public void FrameInsetsApplyTheClientInsetOnlyOnUntiledEdges()
    {
        const float inset = 20f;

        // a server-decorated window has no frame to keep clear of
        Assert.Equal(Edges<float>.All(0f), Positioner.FrameInsets(null, inset));
        // a window tiled on every side draws no shadow padding
        Assert.Equal(Edges<float>.All(0f), Positioner.FrameInsets(Tiling.Tiled, inset));
        Assert.Equal(
            new Edges<float> { Top = inset, Right = inset, Bottom = 0f, Left = 0f },
            Positioner.FrameInsets(new Tiling(Top: false, Right: false, Bottom: true, Left: true), inset));
    }

    [Fact]
    public void ClampingKeepsOnlyTheMarginOnATiledEdge()
    {
        var popup = new Size(120, 30);
        var corner = new PositionStrategy.Corner(Anchor.TopRight, new Point(Viewport.Width - 10f, 100f));
        const float inset = 20f;

        var tiled = Positioner.Resolve(corner, popup, Viewport, M());
        Assert.Equal(Viewport.Width - 10f, tiled.Bounds.Right);

        var untiled = Positioner.Resolve(corner, popup, Viewport, Positioner.Inflate(M(), inset));
        Assert.Equal(Viewport.Width - MarginPx - inset, untiled.Bounds.Right);
    }

    // ---- "migrated from tooltip" tests ----

    private static (Rect Bounds, Placement Placement) TooltipPlacement(
        Rect trigger, Size popup, Size viewport, float margin, Placement? placement)
    {
        var r = Positioner.Resolve(
            new PositionStrategy.Side(trigger, placement, Align.Center, 0f), popup, viewport, M(margin));
        return (r.Bounds, r.Placement!.Value);
    }

    [Fact]
    public void PrefersAboveWhenSpaceAllows()
    {
        var (bounds, placement) = TooltipPlacement(
            new Rect(100, 80, 80, 24), new Size(120, 30), new Size(300, 200), MarginPx, null);

        Assert.Equal(Placement.Top, placement);
        Assert.Equal(new Point(80, 50), bounds.Origin);
    }

    [Fact]
    public void FlipsAndClampsOnEachAxis()
    {
        var top = TooltipPlacement(
            new Rect(24, 4, 120, 32), new Size(240, 32), new Size(520, 260), MarginPx, null);
        Assert.Equal(Placement.Bottom, top.Placement);

        var right = TooltipPlacement(
            new Rect(260, 60, 32, 32), new Size(120, 30), new Size(300, 200), MarginPx, Placement.Right);
        Assert.Equal(Placement.Left, right.Placement);

        var leftEdge = TooltipPlacement(
            new Rect(4, 80, 24, 24), new Size(120, 30), new Size(300, 200), MarginPx, null);
        Assert.Equal(MarginPx, leftEdge.Bounds.Left);
    }

    [Fact]
    public void PlacesTooltipToTheRight()
    {
        var trigger = new Rect(20, 60, 32, 32);
        var (bounds, placement) = TooltipPlacement(
            trigger, new Size(120, 30), new Size(300, 200), MarginPx, Placement.Right);

        Assert.Equal(Placement.Right, placement);
        Assert.Equal(trigger.Right, bounds.Left);
        Assert.Equal(trigger.Center.Y, bounds.Center.Y);
    }

    [Fact]
    public void RightPlacementClampsVerticalEdges()
    {
        var trigger = new Rect(20, 2, 32, 20);
        var (bounds, placement) = TooltipPlacement(
            trigger, new Size(120, 40), new Size(300, 200), MarginPx, Placement.Right);

        Assert.Equal(Placement.Right, placement);
        Assert.Equal(MarginPx, bounds.Top);
        Assert.Equal(trigger.Right, bounds.Left);
    }

    [Fact]
    public void UsesLargerSideWhenNeitherVerticalSideFits()
    {
        var (bounds, placement) = TooltipPlacement(
            new Rect(120, 20, 40, 20), new Size(160, 120), new Size(300, 100), MarginPx, null);

        Assert.Equal(Placement.Bottom, placement);
        Assert.Equal(MarginPx, bounds.Top);
        Assert.Equal(60f, bounds.Left);
    }

    // ---- Extra (no Rust counterpart) ----

    [Fact]
    public void LeftPlacementMirrorsRight()
    {
        var narrowLeft = Positioner.ResolvePlacement(
            new Rect(20, 60, 32, 32), new Size(120, 30), new Size(300, 200), M(), Placement.Left);
        Assert.Equal(Placement.Right, narrowLeft); // 16 available left < 120; right has room

        var fits = Positioner.ResolvePlacement(
            new Rect(200, 60, 32, 32), new Size(120, 30), new Size(300, 200), M(), Placement.Left);
        Assert.Equal(Placement.Left, fits);
    }

    [Theory]
    [InlineData(Anchor.TopLeft, 100f, 100f)]
    [InlineData(Anchor.TopCenter, 80f, 100f)]
    [InlineData(Anchor.TopRight, 60f, 100f)]
    [InlineData(Anchor.LeftCenter, 100f, 90f)]
    [InlineData(Anchor.RightCenter, 60f, 90f)]
    [InlineData(Anchor.BottomLeft, 100f, 80f)]
    [InlineData(Anchor.BottomCenter, 80f, 80f)]
    [InlineData(Anchor.BottomRight, 60f, 80f)]
    public void FromAnchorAndSizePinsTheNamedPoint(Anchor anchor, float x, float y)
    {
        // Pins semantics inferred from scrollbar.rs usage; gpui source was unavailable.
        var r = Rect.FromAnchorAndSize(anchor, new Point(100, 100), new Size(40, 20));
        Assert.Equal(new Point(x, y), r.Origin);
    }

    [Fact]
    public void PopupLargerThanViewportPinsToTheLeadingMargin()
    {
        var r = Positioner.Clamp(new Rect(50, 50, 900, 900), Viewport, M());
        Assert.Equal(new Point(MarginPx, MarginPx), r.Origin);
    }
}
