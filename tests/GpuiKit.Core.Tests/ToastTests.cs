using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// One-to-one with the pure #[test] fns in toast.rs (6). The #[gpui::test] fns (alert semantics, stack measurement) need a GPUI
// window and belong to Avalonia control tests. Rust `Instant` values become millisecond ticks.
public class ToastTests
{
    private static readonly ToastMotion Motion = ToastMotion.Sonner();
    private static long Ms(TimeSpan t) => (long)t.TotalMilliseconds;

    [Fact]
    public void ManagerPausesTimeoutAndRemovesOnlyAfterExit()
    {
        long start = 1_000;
        var manager = new ToastManager<string, int>(Motion);
        manager.Push("a", 1, new ToastOptions(TimeSpan.FromSeconds(5)), start);
        manager.Advance(start + Ms(Motion.Duration), false);
        manager.Advance(start + Ms(Motion.Duration) + 4_000, true);
        Assert.Equal(ToastTransitionStatus.Present, manager.Items.First().Status);

        var ending = manager.Advance(start + Ms(Motion.Duration) + 9_000, false);
        Assert.Equal(new[] { "a" }, ending.Ending);
        Assert.Empty(ending.Removed);

        var removed = manager.Advance(start + Ms(Motion.Duration) + Ms(Motion.ExitDuration) + 9_000, false);
        Assert.Equal(new[] { ("a", 1) }, removed.Removed);
    }

    [Fact]
    public void ManagerLimitKeepsEndingToastsMounted()
    {
        long now = 0;
        var manager = new ToastManager<string, string>(Motion);
        foreach (var id in new[] { "a", "b", "c" })
        {
            manager.Push(id, id, default, now);
        }
        manager.Dismiss("a", now);
        Assert.Equal(new[] { "a", "c" }, manager.Visible(1).Select(v => v.Id));
    }

    [Fact]
    public void ManagerReplacesDuplicateIdsAsTheNewestToast()
    {
        long now = 0;
        var manager = new ToastManager<string, int>(Motion);
        manager.Push("a", 1, default, now);
        manager.Push("b", 2, default, now);
        Assert.Equal(Option.Some(1), manager.Push("a", 3, default, now));
        Assert.Equal(new[] { ("b", 2), ("a", 3) }, manager.Items.Select(i => (i.Id, i.Value)));
    }

    [Fact]
    public void ManagerResetsClockWhenReusedAfterBecomingEmpty()
    {
        long start = 0;
        var manager = new ToastManager<string, int>(Motion);
        manager.Push("old", 1, default, start);
        manager.Dismiss("old", start);
        manager.Advance(start + Ms(Motion.ExitDuration), false);
        long later = start + 60_000;
        manager.Push("new", 2, default, later);
        manager.Advance(later + 50, false);
        Assert.Equal(ToastTransitionStatus.Starting, manager.Items.First().Status);
    }

    [Fact]
    public void NewlyPushedToastDoesNotInheritExistingEntryClock()
    {
        long start = 0;
        var manager = new ToastManager<string, int>(Motion);
        manager.Push("old", 1, default, start);
        long later = start + 60_000;
        manager.Push("new", 2, default, later);
        manager.Advance(later + 50, false);
        Assert.Equal(ToastTransitionStatus.Starting, manager.Items.First(i => i.Id == "new").Status);
    }

    [Fact]
    public void StackGeometryAnchorsNewestItemAndSupportsVariableHeights()
    {
        var heights = new[] { 40.0, 60.0, 80.0 };
        var (collapsed, expanded, top) = ToastStackGeometry.Compute(heights, 12, 12, false);
        Assert.Equal(104, collapsed);
        Assert.Equal(204, expanded);
        Assert.Equal(new[] { (24.0, 164.0), (12.0, 92.0), (0.0, 0.0) }, top);

        var (_, _, bottom) = ToastStackGeometry.Compute(heights, 12, 12, true);
        Assert.Equal(new[] { (40.0, 0.0), (32.0, 52.0), (24.0, 124.0) }, bottom);

        var tallBehind = new[] { 180.0, 60.0 };
        var (collapsed2, _, top2) = ToastStackGeometry.Compute(tallBehind, 14, 14, false);
        Assert.Equal(194, collapsed2);
        Assert.Equal(14, top2[0].Collapsed);
        Assert.True(top2[0].Collapsed + tallBehind[0] <= collapsed2);
        Assert.Equal(14, top2[0].Collapsed - top2[1].Collapsed);

        var (_, _, bottom2) = ToastStackGeometry.Compute(tallBehind, 14, 14, true);
        Assert.True(bottom2[0].Collapsed >= 0);
        Assert.True(bottom2[0].Collapsed + tallBehind[0] <= collapsed2);
        Assert.Equal(14, (bottom2[1].Collapsed + tallBehind[1]) - (bottom2[0].Collapsed + tallBehind[0]));
    }

    // ---- Extra (no Rust counterpart) ----

    [Fact]
    public void DismissAllReturnsOnlyActiveIdsAndIsIdempotent()
    {
        var manager = new ToastManager<string, int>(Motion);
        manager.Push("a", 1, default, 0);
        manager.Push("b", 2, default, 0);
        manager.Dismiss("a", 0);
        Assert.Equal(new[] { "b" }, manager.DismissAll(0));
        Assert.Empty(manager.DismissAll(0));
        Assert.False(manager.Dismiss("missing", 0));
    }

    [Fact]
    public void TimeoutOnlyRunsWhilePresentAndNotPaused()
    {
        var manager = new ToastManager<string, int>(Motion);
        manager.Push("a", 1, new ToastOptions(TimeSpan.FromSeconds(1)), 0);
        manager.Advance(10_000, false); // starting -> present only; timeout has not started counting yet
        Assert.Equal(ToastTransitionStatus.Present, manager.Items.Single().Status);
        manager.Advance(10_500, true); // paused: no countdown
        Assert.Equal(ToastTransitionStatus.Present, manager.Items.Single().Status);
        manager.Advance(11_000, false); // 500ms of delta since last advance (paused delta is discarded)
        Assert.Equal(ToastTransitionStatus.Present, manager.Items.Single().Status);
        manager.Advance(11_600, false);
        Assert.Equal(ToastTransitionStatus.Ending, manager.Items.Single().Status);
    }

    [Fact]
    public void EmptyStackGeometryIsZero()
    {
        var (c, e, o) = ToastStackGeometry.Compute(Array.Empty<double>(), 10, 10, false);
        Assert.Equal(0, c);
        Assert.Equal(0, e);
        Assert.Empty(o);
    }
}
