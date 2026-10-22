using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// One-to-one with the pure #[test] fns in scrollbar.rs (visibility, width, policy, translation, radius). `Instant::now()` becomes a millisecond tick.
public class ScrollbarMotionTests
{
    private const long Enter = 300;
    private const long Exit = 500;
    private const long Expand = 300;
    private static readonly long Idle = (long)ScrollbarMotion.DefaultIdle.TotalMilliseconds;

    [Fact]
    public void ThumbRadiusIsLimitedByItsActualBounds()
    {
        var vertical = new Size(8, 80);
        var horizontal = new Size(80, 6);
        Assert.Equal(4f, ScrollbarPolicy.ClampThumbRadius(6, vertical));
        Assert.Equal(3f, ScrollbarPolicy.ClampThumbRadius(6, horizontal));
        Assert.Equal(0f, ScrollbarPolicy.ClampThumbRadius(0, vertical));
    }

    [Fact]
    public void VisibilityAnimationUsesDirectionSpecificCurvesAndDurations()
    {
        long start = 1000;
        var animation = VisibilityAnimation.Hidden(start);

        animation.SetVisible(true, ScrollbarEntrance.SlideAndFade, Enter, Exit, start);
        Assert.Equal(0f, animation.Sample(start).Opacity);
        var entering = animation.Sample(start + Enter / 2).Position;
        Assert.True(entering > 0.5f, "ease-out must advance quickly");
        var entered = animation.Sample(start + Enter);
        Assert.Equal(1f, entered.Opacity);
        Assert.Equal(1f, entered.Position);

        animation.SetVisible(false, ScrollbarEntrance.SlideAndFade, Enter, Exit, start + Enter);
        var exiting = animation.Sample(start + Enter + Exit / 2).Opacity;
        Assert.True(exiting > 0.5f, "ease-in must remain visible early in exit");
        Assert.Equal(0f, animation.Sample(start + Enter + Exit).Opacity);
    }

    [Fact]
    public void EntranceFadesLinearlyWhilePositionEasesOut()
    {
        long start = 0;
        var animation = VisibilityAnimation.Hidden(start);
        animation.SetVisible(true, ScrollbarEntrance.SlideAndFade, Enter, Exit, start);

        var halfway = animation.Sample(start + Enter / 2);
        Assert.True(Math.Abs(halfway.Opacity - 0.5f) < 0.001f);
        Assert.True(halfway.Position > halfway.Opacity);
    }

    [Fact]
    public void FadeEntranceSnapsPositionAndAnimatesOpacity()
    {
        long start = 0;
        var animation = VisibilityAnimation.Hidden(start);
        animation.SetVisible(true, ScrollbarEntrance.Fade, Enter, Exit, start);

        var initial = animation.Sample(start);
        Assert.Equal(0f, initial.Opacity);
        Assert.Equal(1f, initial.Position);
        var halfway = animation.Sample(start + Enter / 2);
        Assert.True(Math.Abs(halfway.Opacity - 0.5f) < 0.001f);
        Assert.Equal(1f, halfway.Position);
    }

    [Fact]
    public void ActiveVisibilityAdoptsAChangedEntrancePolicy()
    {
        long start = 0;
        var halfway = start + Enter / 2;
        var animation = VisibilityAnimation.Hidden(start);
        animation.SetVisible(true, ScrollbarEntrance.SlideAndFade, Enter, Exit, start);
        var before = animation.Sample(halfway);

        animation.SetVisible(true, ScrollbarEntrance.Fade, Enter, Exit, halfway);
        var after = animation.Sample(halfway);

        Assert.Equal(before.Opacity, after.Opacity);   // policy changes must not flash
        Assert.Equal(1f, after.Position);              // fade entrance must stop stale sliding
    }

    [Fact]
    public void BaseShipsNoMotionOfItsOwn()
    {
        var motion = new ScrollbarMotion();
        Assert.Equal(TimeSpan.Zero, motion.Enter);
        Assert.Equal(TimeSpan.Zero, motion.Exit);
        Assert.Equal(TimeSpan.Zero, motion.Expand);
        Assert.Equal(ScrollbarEntrance.Fade, motion.Entrance);
        Assert.Equal(ScrollbarEntrance.Fade, motion.ThumbHoverEntrance);
        Assert.Equal(ScrollbarMotion.DefaultIdle, motion.Idle);   // the visibility hold is behaviour, not motion, and must stay usable
    }

    [Fact]
    public void HoverModeSlidesOnlyWhenTheThumbIsHovered()
    {
        var motion = new ScrollbarMotion { Entrance = ScrollbarEntrance.Fade, ThumbHoverEntrance = ScrollbarEntrance.SlideAndFade };
        Assert.Equal(ScrollbarEntrance.Fade, motion.EntranceFor(ScrollbarMode.Hover, false));
        Assert.Equal(ScrollbarEntrance.SlideAndFade, motion.EntranceFor(ScrollbarMode.Hover, true));
        Assert.Equal(ScrollbarEntrance.Fade, motion.EntranceFor(ScrollbarMode.Scrolling, true));
    }

    [Fact]
    public void HiddenScrollingModeDoesNotTrackThumbHover()
    {
        Assert.False(ScrollbarPolicy.TracksThumbHover(ScrollbarMode.Scrolling, false));
        Assert.True(ScrollbarPolicy.TracksThumbHover(ScrollbarMode.Scrolling, true));
        Assert.True(ScrollbarPolicy.TracksThumbHover(ScrollbarMode.Hover, false));
    }

    [Fact]
    public void VisibleScrollingModeStaysVisibleWhileHovered()
    {
        Assert.False(ScrollbarPolicy.HoverKeepsVisible(ScrollbarMode.Scrolling, true, false));
        Assert.True(ScrollbarPolicy.HoverKeepsVisible(ScrollbarMode.Scrolling, true, true));
        Assert.True(ScrollbarPolicy.HoverKeepsVisible(ScrollbarMode.Hover, true, false));
    }

    [Fact]
    public void MotionlessBaseSnapsEveryTransition()
    {
        long now = 0;
        var motion = new ScrollbarMotion();
        var visibility = VisibilityAnimation.Hidden(now);
        long enter = (long)motion.Enter.TotalMilliseconds, exit = (long)motion.Exit.TotalMilliseconds;

        visibility.SetVisible(true, motion.Entrance, enter, exit, now);
        var shown = visibility.Sample(now);
        Assert.Equal(1f, shown.Opacity);
        Assert.Equal(1f, shown.Position);
        Assert.False(shown.Running);   // a motionless theme must request no frames
        Assert.Equal(default, ScrollbarPolicy.VisibilityTranslation(Axis.Vertical, 16, shown.Position));

        visibility.SetVisible(false, motion.Entrance, enter, exit, now);
        var hidden = visibility.Sample(now);
        Assert.Equal(0f, hidden.Opacity);
        Assert.Equal(0f, hidden.Position);
        Assert.False(hidden.Running);

        var width = new WidthAnimation(now);
        Assert.Equal((8f, false), width.SetTarget(8, (long)motion.Expand.TotalMilliseconds, now));
    }

    [Fact]
    public void AZeroDurationSettlesATransitionAlreadyInFlight()
    {
        long start = 0;
        var animation = VisibilityAnimation.Hidden(start);
        animation.SetVisible(true, ScrollbarEntrance.SlideAndFade, Enter, Exit, start);

        var midway = start + Enter / 2;   // reduced motion turns on midway through the entrance
        animation.SetVisible(true, ScrollbarEntrance.SlideAndFade, 0, 0, midway);
        var settled = animation.Sample(midway);
        Assert.Equal(1f, settled.Opacity);
        Assert.Equal(1f, settled.Position);
        Assert.False(settled.Running);
    }

    [Fact]
    public void ThumbExpansionAnimatesInBothDirections()
    {
        long start = 0;
        var animation = new WidthAnimation(start);
        Assert.Equal((6f, false), animation.SetTarget(6, Expand, start));      // the first target is adopted

        var (initial, running) = animation.SetTarget(8, Expand, start);
        Assert.Equal(6f, initial);
        Assert.True(running);
        Assert.True(animation.Sample(start + Expand / 2).Width > 7f);

        var reversal = start + Expand / 2;
        var before = animation.Sample(reversal).Width;
        var (afterReversal, runningAgain) = animation.SetTarget(6, Expand, reversal);
        Assert.Equal(before, afterReversal);
        Assert.True(runningAgain);
        Assert.Equal(6f, animation.Sample(reversal + Expand).Width);
    }

    [Fact]
    public void ReducedMotionSnapsThumbExpansion()
    {
        var animation = new WidthAnimation(0);
        Assert.Equal((8f, false), animation.SetTarget(8, 0, 0));
    }

    [Fact]
    public void VisibilityTranslationMovesTowardTheNearestEdge()
    {
        Assert.Equal(new Point(16, 0), ScrollbarPolicy.VisibilityTranslation(Axis.Vertical, 16, 0f));
        Assert.Equal(new Point(0, 16), ScrollbarPolicy.VisibilityTranslation(Axis.Horizontal, 16, 0f));
        Assert.Equal(default, ScrollbarPolicy.VisibilityTranslation(Axis.Vertical, 16, 1f));
    }

    [Fact]
    public void VisibilityAnimationReversesFromCurrentProgress()
    {
        long start = 0;
        var animation = VisibilityAnimation.Hidden(start);
        animation.SetVisible(true, ScrollbarEntrance.SlideAndFade, Enter, Exit, start);
        var reversalTime = start + 60;
        var before = animation.Sample(reversalTime);

        animation.SetVisible(false, ScrollbarEntrance.SlideAndFade, Enter, Exit, reversalTime);
        var reversed = animation.Sample(reversalTime);
        Assert.Equal(before.Opacity, reversed.Opacity);
        Assert.Equal(before.Position, reversed.Position);
        var after = animation.Sample(reversalTime + 10);
        Assert.True(after.Opacity < before.Opacity);
        Assert.True(after.Position < before.Position);
    }

    [Fact]
    public void AlwaysHoverDragAndRecentScrollRequestVisibility()
    {
        long now = 100_000;
        Assert.True(ScrollbarPolicy.WantsVisible(ScrollbarMode.Always, false, false, null, ScrollbarMotion.DefaultIdle, now));
        Assert.True(ScrollbarPolicy.WantsVisible(ScrollbarMode.Hover, true, false, null, ScrollbarMotion.DefaultIdle, now));
        Assert.True(ScrollbarPolicy.WantsVisible(ScrollbarMode.Scrolling, false, true, null, ScrollbarMotion.DefaultIdle, now));
        Assert.True(ScrollbarPolicy.WantsVisible(ScrollbarMode.Scrolling, false, false, now - Idle + 1, ScrollbarMotion.DefaultIdle, now));
        Assert.False(ScrollbarPolicy.WantsVisible(ScrollbarMode.Scrolling, false, false, now - Idle, ScrollbarMotion.DefaultIdle, now));

        var settled = VisibilityAnimation.Hidden(now - Enter);
        settled.SetVisible(true, ScrollbarEntrance.SlideAndFade, Enter, Exit, now - Enter);
        Assert.False(settled.Sample(now).Running);   // the idle hold must not animate
    }

    [Fact]
    public void LeavingHoverStartsAFreshIdleHold()
    {
        long enteredAt = 0;
        long leftAt = enteredAt + 5000;
        var state = new ScrollbarInteraction();

        var hovered = state.WithHovered(Axis.Vertical, enteredAt);
        Assert.Equal(enteredAt, hovered.LastScrollTimeMs);
        var left = hovered.WithHovered(null, leftAt);
        Assert.Equal(leftAt, left.LastScrollTimeMs);
        Assert.True(ScrollbarPolicy.WantsVisible(ScrollbarMode.Hover, false, false, left.LastScrollTimeMs, ScrollbarMotion.DefaultIdle, leftAt + Idle - 1));
    }

    [Fact]
    public void IdleBoundaryStartsTheExitWithoutAJump()
    {
        long activity = 10_000;
        long exitStart = activity + Idle;
        var animation = VisibilityAnimation.Hidden(activity - Enter);
        animation.SetVisible(true, ScrollbarEntrance.Fade, Enter, Exit, activity - Enter);
        Assert.False(ScrollbarPolicy.WantsVisible(ScrollbarMode.Scrolling, false, false, activity, ScrollbarMotion.DefaultIdle, exitStart));

        animation.SetVisible(false, ScrollbarEntrance.Fade, Enter, Exit, exitStart);
        var start = animation.Sample(exitStart);
        Assert.Equal(1f, start.Opacity);
        Assert.Equal(1f, start.Position);
        Assert.Equal(0f, animation.Sample(exitStart + Exit).Opacity);
    }

    // ---- Extra ----

    [Fact]
    public void ThumbHoverOnlyExtendsTheHoldWhileVisible()
    {
        var s = new ScrollbarInteraction { LastScrollTimeMs = 5 };
        Assert.Equal(5, s.WithHoveredOnThumb(Axis.Vertical, isVisible: false, nowMs: 99).LastScrollTimeMs);
        Assert.Equal(99, s.WithHoveredOnThumb(Axis.Vertical, isVisible: true, nowMs: 99).LastScrollTimeMs);
        Assert.Equal(5, s.WithHoveredOnThumb(null, isVisible: true, nowMs: 99).LastScrollTimeMs);   // leaving the thumb does not extend it
    }

    [Fact]
    public void EndingADragRefreshesTheHold()
    {
        var s = new ScrollbarInteraction { DraggedAxis = Axis.Vertical };
        var ended = s.WithUnsetDrag(777);
        Assert.Null(ended.DraggedAxis);
        Assert.Equal(777, ended.LastScrollTimeMs);
    }

    [Fact]
    public void ARunningTransitionReportsRunningUntilItCompletes()
    {
        var a = VisibilityAnimation.Hidden(0);
        a.SetVisible(true, ScrollbarEntrance.SlideAndFade, Enter, Exit, 0);
        Assert.True(a.Sample(100).Running);
        Assert.False(a.Sample(Enter).Running);
        Assert.False(a.Sample(Enter * 10).Running);
    }
}
