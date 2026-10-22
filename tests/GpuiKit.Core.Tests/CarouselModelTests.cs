using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Ports of the pure #[test] fns in carousel/state.rs (constructors, snap points, duplicate tie-break, looping fallback, runway),
// plus the navigation/event #[gpui::test]s that need only the model. Gesture tests are not ported.
public class CarouselModelTests
{
    private static Rect R(float x, float y, float w, float h) => new(x, y, w, h);

    [Fact]
    public void ConstructorsAndProgrammaticSettersClampWithoutEvents()
    {
        var state = new CarouselModel(3).WithSelectedIndex(99).WithAxis(Axis.Vertical).WithLooping(true);
        Assert.Equal(3, state.ItemCount);
        Assert.Equal(2, state.SelectedIndex);
        Assert.Equal(Axis.Vertical, state.Axis);
        Assert.True(state.IsLooping);
        Assert.True(state.HasPrevious);
        Assert.True(state.HasNext);

        var empty = new CarouselModel(0);
        Assert.Null(empty.SelectedIndex);
        Assert.False(empty.HasPrevious);
        Assert.False(empty.HasNext);
    }

    [Fact]
    public void GeometryProducesAxisSpecificSnapPoints()
    {
        var state = new CarouselModel(2).WithAxis(Axis.Horizontal);
        state.SetGeometry(R(10, 20, 100, 40), new[] { R(10, 20, 100, 40), R(110, 20, 100, 40) });
        Assert.Equal(new Point(0, 0), state.SnapTargetFor(0));
        Assert.Equal(new Point(-100, 0), state.SnapTargetFor(1));

        var vertical = new CarouselModel(2).WithAxis(Axis.Vertical);
        vertical.SetGeometry(R(10, 20, 40, 100), new[] { R(10, 20, 40, 100), R(10, 120, 40, 100) });
        Assert.Equal(new Point(0, -100), vertical.SnapTargetFor(1));

        // Items overflow the viewport only by 50: the last snap point clamps to the max offset.
        var narrow = new CarouselModel(3);
        narrow.SetGeometry(R(0, 0, 100, 40), new[] { R(0, 0, 50, 40), R(50, 0, 50, 40), R(100, 0, 50, 40) });
        Assert.Equal(new Point(-50, 0), narrow.SnapTargetFor(2));
    }

    [Fact]
    public void NearestIndexKeepsTheFirstTrailingDuplicateAsCanonical()
    {
        var state = new CarouselModel(3);
        state.SetGeometry(R(0, 0, 100, 40), new[] { R(0, 0, 50, 40), R(50, 0, 50, 40), R(100, 0, 50, 40) });

        Assert.Equal(new Point(-50, 0), state.SnapTargetFor(1));
        Assert.Equal(new Point(-50, 0), state.SnapTargetFor(2));
        Assert.Equal(1, state.NearestIndex(new Point(-50, 0)));
    }

    [Fact]
    public void GeometryNavigationSkipsDuplicateSnapPoints()
    {
        // Mirrors the gpui::test of the same name: items 1 and 2 share one physical snap point.
        var state = new CarouselModel(3);
        state.SetGeometry(R(0, 0, 100, 40), new[] { R(0, 0, 50, 40), R(50, 0, 50, 40), R(100, 0, 50, 40) });
        state.WithSelectedIndex(2);
        Assert.False(state.HasNext);                 // no distinct snap point beyond index 2
        Assert.True(state.HasPrevious);
        Assert.True(state.SelectPrevious());
        Assert.Equal(0, state.SelectedIndex);        // skipped the duplicate group back to the distinct point
    }

    [Fact]
    public void NonLoopingNavigationStopsAtBothBoundaries()
    {
        var state = new CarouselModel(3);
        var events = new List<int>();
        state.Change += events.Add;

        Assert.False(state.SelectPrevious());
        Assert.False(state.SelectFirst());
        Assert.True(state.SelectLast());
        Assert.False(state.SelectNext());
        Assert.False(state.SelectLast());
        Assert.Equal(new[] { 2 }, events);
    }

    [Fact]
    public void UserNavigationEmitsOnceAndProgrammaticChangesStaySilent()
    {
        var state = new CarouselModel(3);
        var events = new List<int>();
        state.Change += events.Add;

        state.SetSelectedIndex(2);
        Assert.Equal(2, state.SelectedIndex);
        Assert.Empty(events);                        // programmatic: silent

        Assert.True(state.SelectIndex(1));
        Assert.False(state.SelectIndex(1));          // unchanged: no event
        Assert.False(state.SelectIndex(7));          // out of range: rejected
        Assert.Equal(new[] { 1 }, events);
        Assert.Equal(1, state.SelectedIndex);
    }

    [Fact]
    public void LoopingBoundariesEmitOneEventAndWrap()
    {
        var state = new CarouselModel(3).WithLooping(true);
        var events = new List<int>();
        state.Change += events.Add;
        Assert.True(state.SelectPrevious());         // 0 -> 2
        Assert.Equal(2, state.SelectedIndex);
        Assert.True(state.SelectNext());             // 2 -> 0
        Assert.Equal(0, state.SelectedIndex);
        Assert.Equal(new[] { 2, 0 }, events);
        Assert.True(state.MotionRevision >= 2);      // no seamless runway yet, so each wrap advances the motion revision
    }

    [Fact]
    public void LoopingFallsBackWhenOneCycleCannotCoverTheViewport()
    {
        var state = new CarouselModel(2).WithLooping(true);
        state.SetGeometry(R(0, 0, 100, 40), new[] { R(0, 0, 40, 40), R(40, 0, 40, 40) });

        Assert.Null(state.LoopRunway);
        Assert.Equal(default, state.LoopItemOffset(0));
        Assert.False(state.HasPrevious);
        Assert.False(state.HasNext);

        state.WithSelectedIndex(1);
        Assert.False(state.HasPrevious);
        Assert.False(state.HasNext);
    }

    [Fact]
    public void LoopRunwayAccountsForTheTrackGapAndContentInset()
    {
        var state = new CarouselModel(2).WithLooping(true);
        var viewport = R(0, 0, 100, 40);
        state.SetGeometry(viewport, new[] { R(16, 0, 100, 40), R(132, 0, 100, 40) });

        Assert.Equal(232f, state.LoopRunway);

        state.SetGeometry(viewport, new[] { R(264, 0, 100, 40), R(380, 0, 100, 40) });
        Assert.Equal(new Point(-248, 0), state.ScrollOffset);
        Assert.Equal(new Point(-248, 0), state.SnapTargetFor(0));
        Assert.Equal(new Point(-364, 0), state.SnapTargetFor(1));
    }

    // ---- Extra ----

    [Fact]
    public void ShrinkingTheItemCountClampsTheSelection()
    {
        var state = new CarouselModel(5).WithSelectedIndex(4);
        state.SetItemCount(2);
        Assert.Equal(1, state.SelectedIndex);
        state.SetItemCount(0);
        Assert.Null(state.SelectedIndex);
        state.SetItemCount(3);
        Assert.Equal(0, state.SelectedIndex);
    }

    [Fact]
    public void ChangingAxisResetsTheOffsetAndAdvancesTheMotionRevision()
    {
        var state = new CarouselModel(3) { ScrollOffset = new Point(-40, 0) };
        var before = state.MotionRevision;
        state.SetAxis(Axis.Vertical);
        Assert.Equal(default, state.ScrollOffset);
        Assert.Equal(before + 1, state.MotionRevision);
        state.SetAxis(Axis.Vertical);
        Assert.Equal(before + 1, state.MotionRevision);   // unchanged axis: no-op
    }

    [Fact]
    public void SnapTargetsAreNullBeforeGeometryExists()
    {
        var state = new CarouselModel(3);
        Assert.Null(state.SnapTargetFor(0));
        Assert.Null(state.NearestIndex(default));
        Assert.True(state.SelectNext());                  // logical fallback without geometry
    }
}
