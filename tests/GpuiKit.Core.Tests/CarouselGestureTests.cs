using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Ports of the gesture and looping #[gpui::test]s in carousel/state.rs. Rust timers (cx.executor().advance_clock) become CarouselModel.Advance.
public class CarouselGestureTests
{
    private static Rect R(float x, float y, float w, float h) => new(x, y, w, h);

    private static CarouselModel TwoItems(bool looping = false)
    {
        var m = new CarouselModel(2).WithLooping(looping);
        m.SetGeometry(R(0, 0, 100, 40), new[] { R(0, 0, 100, 40), R(100, 0, 100, 40) });
        return m;
    }

    private static List<int> Capture(CarouselModel m)
    {
        var events = new List<int>();
        m.Change += events.Add;
        return events;
    }

    [Fact]
    public void PointerDragLocksToThePrimaryAxis()
    {
        var m = new CarouselModel(3);
        Assert.True(m.BeginDrag(new Point(0, 0)));
        Assert.False(m.UpdateDrag(new Point(1, 1)));                  // inside the 2px dead zone
        Assert.True(m.IsInteracting);
        Assert.False(m.IsPointerDragLocked);
        Assert.False(m.UpdateDrag(new Point(4, 20)));                 // cross-axis: cancels
        Assert.False(m.IsInteracting);
        Assert.True(m.ShouldSuppressPointerClick);
        Assert.False(m.FinishDrag());
        Assert.False(m.ShouldSuppressPointerClick);

        Assert.True(m.BeginDrag(new Point(0, 0)));
        Assert.True(m.UpdateDrag(new Point(20, 4)));
        Assert.True(m.IsInteracting);
        Assert.True(m.IsPointerDragLocked);
        m.FinishDrag();
        Assert.False(m.IsInteracting);
    }

    [Fact]
    public void FinishingADragKeepsTheOffsetAsTheSnapAnimationOrigin()
    {
        var m = new CarouselModel(2);
        m.SetGeometry(R(0, 0, 100, 40), new[] { R(0, 0, 100, 40), R(100, 0, 100, 40) });
        Assert.True(m.BeginDrag(new Point(0, 0)));
        m.ScrollOffset = new Point(-60, 0);
        Assert.True(m.FinishDrag());
        Assert.Equal(1, m.SelectedIndex);
        Assert.Equal(new Point(-60, 0), m.ScrollOffset);
    }

    [Fact]
    public void DraggingMovesTheOffsetClampedToTheScrollRange()
    {
        var m = TwoItems();
        m.MaxScrollOffset = new Point(100, 0);
        m.BeginDrag(new Point(50, 0));
        Assert.True(m.UpdateDrag(new Point(-20, 0)));                 // 70 left of the start
        Assert.Equal(new Point(-70, 0), m.ScrollOffset);
        m.UpdateDrag(new Point(-500, 0));
        Assert.Equal(new Point(-100, 0), m.ScrollOffset);             // clamped to the max offset
        m.UpdateDrag(new Point(500, 0));
        Assert.Equal(new Point(0, 0), m.ScrollOffset);                // and at zero on the other side
    }

    [Fact]
    public void ADragNeedsTwoItems()
    {
        Assert.False(new CarouselModel(1).BeginDrag(default));
        Assert.False(new CarouselModel(0).BeginDrag(default));
    }

    [Fact]
    public void UserNavigationInvalidatesAnActiveTrackpadGesture()
    {
        var m = new CarouselModel(3);
        var events = Capture(m);

        m.HandleScrollDelta(Axis.Horizontal, -20, TouchPhase.Started);
        Assert.True(m.IsInteracting);
        Assert.True(m.SelectNext());
        Assert.False(m.IsInteracting);
        Assert.False(m.HandleScrollDelta(Axis.Horizontal, -20, TouchPhase.Moved));
        Assert.False(m.IsInteracting);
        Assert.True(m.IgnoringScrollUntilQuiet);

        m.Advance(CarouselModel.ScrollEventSeparationMs);

        Assert.False(m.IgnoringScrollUntilQuiet);
        Assert.False(m.HandleScrollDelta(Axis.Horizontal, -20, TouchPhase.Moved));
        Assert.True(m.IsInteracting);
        Assert.False(m.FinishScroll(true));
        Assert.False(m.IsInteracting);

        Assert.False(m.HandleScrollDelta(Axis.Horizontal, -20, TouchPhase.Started));
        Assert.True(m.IsInteracting);
        Assert.False(m.FinishScroll(true));
        Assert.False(m.IsInteracting);

        Assert.Equal(new[] { 1 }, events);
    }

    [Fact]
    public void MovedOnlyTrackpadGestureSettlesAfterTheQuietPeriod()
    {
        var m = new CarouselModel(2);
        var events = Capture(m);
        m.SetGeometry(R(0, 0, 100, 40), new[] { R(0, 0, 100, 40), R(100, 0, 100, 40) });

        m.HandleScrollDelta(Axis.Horizontal, -60, TouchPhase.Moved);
        m.ScrollOffset = new Point(-60, 0);
        Assert.True(m.IsInteracting);

        m.Advance(CarouselModel.ScrollEventSeparationMs);

        Assert.Equal(1, m.SelectedIndex);
        Assert.False(m.IsInteracting);
        Assert.Equal(new[] { 1 }, events);
    }

    [Fact]
    public void MovingKeepsPushingBackTheSettleTimer()
    {
        var m = TwoItems();
        m.MaxScrollOffset = new Point(100, 0);
        m.HandleScrollDelta(Axis.Horizontal, -30, TouchPhase.Started);
        m.Advance(20);
        m.HandleScrollDelta(Axis.Horizontal, -30, TouchPhase.Moved);   // restarts the quiet period
        m.Advance(20);
        Assert.True(m.IsInteracting);                                   // 40ms since start but only 20ms since the last event
        m.Advance(8);
        Assert.False(m.IsInteracting);
        Assert.Equal(1, m.SelectedIndex);                               // -60 is nearer item 1
    }

    [Fact]
    public void InvalidBoundaryNavigationStillCancelsTheActiveGesture()
    {
        var m = new CarouselModel(2);
        m.HandleScrollDelta(Axis.Horizontal, 20, TouchPhase.Started);
        Assert.True(m.IsInteracting);
        Assert.False(m.SelectPrevious());
        Assert.False(m.IsInteracting);
        Assert.False(m.HandleScrollDelta(Axis.Horizontal, 20, TouchPhase.Moved));
        Assert.False(m.FinishScroll(false));

        Assert.True(m.SelectLast());
        m.HandleScrollDelta(Axis.Horizontal, -20, TouchPhase.Started);
        Assert.True(m.IsInteracting);
        Assert.False(m.SelectNext());
        Assert.False(m.IsInteracting);
        Assert.False(m.FinishScroll(false));
    }

    [Fact]
    public void ACancelledScrollRestoresTheOffsetAndNeverSelects()
    {
        var m = TwoItems();
        m.MaxScrollOffset = new Point(100, 0);
        var events = Capture(m);
        m.HandleScrollDelta(Axis.Horizontal, -80, TouchPhase.Started);
        Assert.Equal(new Point(-80, 0), m.ScrollOffset);
        m.FinishScroll(cancelled: true);
        Assert.Equal(new Point(0, 0), m.ScrollOffset);
        Assert.Empty(events);
    }

    [Fact]
    public void ScrollDeltasOnTheWrongAxisOrWithOneItemAreNotConsumed()
    {
        var m = TwoItems();
        Assert.False(m.HandleScrollDelta(Axis.Vertical, -20, TouchPhase.Started));
        Assert.False(new CarouselModel(1).HandleScrollDelta(Axis.Horizontal, -20, TouchPhase.Started));
    }

    [Fact]
    public void WheelBurstsAreAssignedByTheFirstEvent()
    {
        var m = new CarouselModel(3);
        var events = Capture(m);
        Assert.True(m.HandleWheelStep(Axis.Horizontal, -1));            // next
        Assert.True(m.WheelBurstActive);
        Assert.True(m.HandleWheelStep(Axis.Horizontal, -1));            // same burst: swallowed, no second step
        Assert.Equal(new[] { 1 }, events);
        m.Advance(CarouselModel.ScrollEventSeparationMs);
        Assert.False(m.WheelBurstActive);
        Assert.True(m.HandleWheelStep(Axis.Horizontal, -1));            // new burst steps again
        Assert.Equal(new[] { 1, 2 }, events);
    }

    [Fact]
    public void AWheelBurstThatCannotStepBelongsToAnAncestor()
    {
        var m = new CarouselModel(2);
        Assert.False(m.HandleWheelStep(Axis.Horizontal, 1));            // previous at the start: cannot step
        Assert.True(m.IgnoringScrollUntilQuiet);
        Assert.False(m.HandleWheelStep(Axis.Horizontal, -1));           // the rest of the burst is ignored too
        Assert.Equal(0, m.SelectedIndex);
        m.Advance(CarouselModel.ScrollEventSeparationMs);
        Assert.False(m.IgnoringScrollUntilQuiet);
        Assert.True(m.HandleWheelStep(Axis.Horizontal, -1));            // a later burst can step
        Assert.False(m.HandleWheelStep(Axis.Vertical, -1));             // wrong axis
        Assert.False(m.HandleWheelStep(Axis.Horizontal, 0));            // zero delta
    }

    [Fact]
    public void DeferringToAnAncestorIgnoresScrollUntilQuiet()
    {
        var m = TwoItems();
        m.HandleScrollDelta(Axis.Horizontal, -10, TouchPhase.Started);
        m.DeferScrollToAncestor();
        Assert.False(m.HasScrollGesture);
        Assert.True(m.IgnoringScrollUntilQuiet);
        Assert.False(m.HandleScrollDelta(Axis.Horizontal, -10, TouchPhase.Moved));
        m.Advance(CarouselModel.ScrollEventSeparationMs);
        Assert.False(m.IgnoringScrollUntilQuiet);
    }

    // ---- looping ----

    [Fact]
    public void LoopingBoundariesEmitOneEventAndAdvanceMotionRevision()
    {
        var m = new CarouselModel(2).WithLooping(true);
        var events = Capture(m);
        Assert.True(m.SelectPrevious());
        Assert.Equal(1, m.SelectedIndex);
        Assert.Equal(1, m.MotionRevision);
        Assert.True(m.SelectNext());
        Assert.Equal(0, m.SelectedIndex);
        Assert.Equal(2, m.MotionRevision);
        Assert.Equal(new[] { 1, 0 }, events);
    }

    private static CarouselModel LaidOutLoop(Axis axis = Axis.Horizontal)
    {
        var m = new CarouselModel(2).WithAxis(axis).WithLooping(true);
        if (axis == Axis.Horizontal)
        {
            var viewport = R(0, 0, 100, 40);
            m.SetGeometry(viewport, new[] { R(0, 0, 100, 40), R(100, 0, 100, 40) });
            Assert.Equal(200f, m.LoopRunway);
            m.SetGeometry(viewport, new[] { R(200, 0, 100, 40), R(300, 0, 100, 40) });
        }
        else
        {
            var viewport = R(0, 0, 40, 100);
            m.SetGeometry(viewport, new[] { R(0, 0, 40, 100), R(0, 100, 40, 100) });
            m.SetGeometry(viewport, new[] { R(0, 200, 40, 100), R(0, 300, 40, 100) });
        }
        return m;
    }

    [Fact]
    public void LoopingUsesAdjacentCycleTargetsAndRebasesWithoutAnExtraEvent()
    {
        var m = LaidOutLoop();
        var events = Capture(m);
        Assert.Equal(new Point(-200, 0), m.ScrollOffset);

        Assert.True(m.SelectPrevious());
        Assert.Equal(1, m.SelectedIndex);
        var previousTarget = m.MotionTargetFor(1)!.Value;
        Assert.Equal(new Point(-100, 0), previousTarget);
        Assert.Equal(100f, previousTarget.X - m.ScrollOffset.X);
        Assert.Equal(new Point(-300, 0), m.SettleLoopMotion(previousTarget));

        Assert.True(m.SelectNext());
        Assert.Equal(0, m.SelectedIndex);
        var nextTarget = m.MotionTargetFor(0)!.Value;
        Assert.Equal(new Point(-400, 0), nextTarget);
        Assert.Equal(-100f, nextTarget.X - m.ScrollOffset.X);
        Assert.Equal(new Point(-200, 0), m.SettleLoopMotion(nextTarget));

        Assert.Equal(new[] { 1, 0 }, events);
    }

    [Fact]
    public void ProgrammaticLoopWrapUsesTheAdjacentCycleWithoutEmitting()
    {
        var m = LaidOutLoop();
        var events = Capture(m);

        m.SetSelectedIndex(1);
        m.ScrollOffset = m.SnapTargetFor(1)!.Value;
        m.SetSelectedIndex(0);

        Assert.Equal(0, m.SelectedIndex);
        Assert.Equal(new Point(-400, 0), m.MotionTargetFor(0));
        Assert.Equal(new Point(-200, 0), m.SettleLoopMotion(new Point(-400, 0)));
        Assert.Empty(events);
    }

    [Fact]
    public void VerticalLoopWrapUsesTheAdjacentCycle()
    {
        var m = LaidOutLoop(Axis.Vertical);
        Assert.True(m.SelectPrevious());
        Assert.Equal(new Point(0, -100), m.MotionTargetFor(1));
        Assert.Equal(new Point(0, -300), m.SettleLoopMotion(new Point(0, -100)));
    }

    [Fact]
    public void UnequalItemsKeepTheRequestedDirectionAcrossALoopBoundary()
    {
        var m = new CarouselModel(2).WithLooping(true);
        var viewport = R(0, 0, 100, 40);
        m.SetGeometry(viewport, new[] { R(0, 0, 80, 40), R(96, 0, 200, 40) });
        m.SetGeometry(viewport, new[] { R(328, 0, 80, 40), R(424, 0, 200, 40) });

        m.SetSelectedIndex(1);
        m.ScrollOffset = new Point(-424, 0);
        Assert.True(m.SelectNext());
        Assert.Equal(new Point(-640, 0), m.MotionTargetFor(0));
        Assert.Equal(new Point(-328, 0), m.SettleLoopMotion(new Point(-640, 0)));

        Assert.True(m.SelectPrevious());
        Assert.Equal(new Point(-112, 0), m.MotionTargetFor(1));
    }

    [Fact]
    public void ActiveLoopGestureRebasesBeforeReachingARunwayEdge()
    {
        var m = LaidOutLoop();
        Assert.True(m.BeginDrag(new Point(0, 0)));
        m.ScrollOffset = new Point(-420, 0);
        Assert.True(m.NormalizeLoopCoordinate());
        Assert.Equal(new Point(-220, 0), m.ScrollOffset);
        Assert.Equal(new Point(0, 0), m.PointerStartOffset);

        Assert.Equal(1, m.NearestIndex(new Point(-110, 0)));
        Assert.Equal(0, m.NearestIndex(new Point(-390, 0)));
    }

    [Fact]
    public void LoopRunwayResizeAndRemovalPreserveTheVisibleCoordinate()
    {
        var m = new CarouselModel(2).WithLooping(true);
        var viewport = R(0, 0, 100, 40);
        m.SetGeometry(viewport, new[] { R(0, 0, 100, 40), R(100, 0, 100, 40) });
        m.SetGeometry(viewport, new[] { R(200, 0, 100, 40), R(300, 0, 100, 40) });

        m.SetGeometry(viewport, new[] { R(200, 0, 150, 40), R(350, 0, 150, 40) });
        Assert.Equal(300f, m.LoopRunway);
        Assert.True(m.IsLoopLayoutTransitioning);
        Assert.Equal(new Point(0, 0), m.ScrollOffset);

        m.SetGeometry(viewport, new[] { R(300, 0, 150, 40), R(450, 0, 150, 40) });
        Assert.False(m.IsLoopLayoutTransitioning);
        Assert.Equal(new Point(-300, 0), m.ScrollOffset);

        m.SetLooping(false);
        Assert.Null(m.LoopRunway);
        Assert.True(m.IsLoopLayoutTransitioning);
        Assert.Equal(new Point(0, 0), m.ScrollOffset);
        m.SetGeometry(viewport, new[] { R(0, 0, 150, 40), R(150, 0, 150, 40) });
        Assert.False(m.IsLoopLayoutTransitioning);
    }

    [Fact]
    public void LayingOutTheRunwayNormalizesAnActiveDragSnapshot()
    {
        var m = new CarouselModel(2).WithLooping(true);
        var viewport = R(0, 0, 100, 40);
        m.SetGeometry(viewport, new[] { R(0, 0, 100, 40), R(100, 0, 100, 40) });
        Assert.True(m.BeginDrag(new Point(0, 0)));
        m.SetGeometry(viewport, new[] { R(200, 0, 100, 40), R(300, 0, 100, 40) });

        Assert.Equal(new Point(-200, 0), m.ScrollOffset);
        Assert.Equal(new Point(-200, 0), m.PointerStartOffset);
    }

    // ---- loop wrap by dragging ----

    [Fact]
    public void DraggingPastTheFirstItemByAQuarterViewportWrapsToTheLast()
    {
        var m = LaidOutLoop();
        var events = Capture(m);
        m.BeginDrag(new Point(0, 0));
        m.UpdateDrag(new Point(30, 0));                 // 30 >= 25% of the 100px viewport, heading "back" from item 0
        Assert.True(m.FinishDrag());
        Assert.Equal(1, m.SelectedIndex);
        Assert.Equal(new[] { 1 }, events);
    }

    [Fact]
    public void ASmallDragAtTheBoundaryDoesNotWrap()
    {
        var m = LaidOutLoop();
        m.BeginDrag(new Point(0, 0));
        m.UpdateDrag(new Point(10, 0));                 // under the quarter-viewport threshold
        m.FinishDrag();
        Assert.Equal(0, m.SelectedIndex);
    }
}
