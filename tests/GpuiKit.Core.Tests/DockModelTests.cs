using System.Text.Json;
using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// One-to-one with the #[test] fns in dock/dock_placement.rs (7) and dock/active.rs (7). DockPlacement JSON tags are asserted too,
// because the Rust comment says the tags are a frozen on-disk schema.
public class DockModelTests
{
    private const float Min = DockSizing.PanelMinSize;

    // ---- dock_placement.rs ----

    [Fact]
    public void ALeftDockCannotSqueezePastTheRightDock()
    {
        var sizing = new DockSizing(DockPlacement.Left).WithAreaWidth(1000f).WithOppositeDockSize(300f);
        Assert.Equal(1000f - Min - 300f, sizing.Clamp(900f));
    }

    [Fact]
    public void ADockNeverClampsBelowTheMinimum()
    {
        var sizing = new DockSizing(DockPlacement.Bottom).WithAreaHeight(120f);
        Assert.Equal(Min, sizing.Clamp(1f));
    }

    [Fact]
    public void ABottomDockMeasuresFromTheAreaBottom()
    {
        var sizing = new DockSizing(DockPlacement.Bottom).WithAreaBounds(new Rect(0, 0, 800, 600));
        Assert.Equal(200f, sizing.SizeFromPointer(new Point(400, 400)));
    }

    [Fact]
    public void ARightDockMeasuresFromTheAreaRightEdge()
    {
        var sizing = new DockSizing(DockPlacement.Right).WithAreaBounds(new Rect(0, 0, 800, 600));
        Assert.Equal(300f, sizing.SizeFromPointer(new Point(500, 0)));
    }

    [Fact]
    public void ADockNeverShrinksBelowTheMinimum()
    {
        var dock = new Dock(240f);
        dock.SetSize(1f);
        Assert.Equal(Min, dock.Size);

        dock.SetSize(400f);
        Assert.Equal(400f, dock.Size);   // a size above the floor is kept
    }

    [Fact]
    public void TheCenterPlacementIsAnsweredRatherThanThrowing()
    {
        var sizing = new DockSizing(DockPlacement.Center).WithAreaBounds(new Rect(0, 0, 800, 600));
        Assert.Equal(7f, sizing.Clamp(7f));                                  // the center clamps nothing
        Assert.Equal(0f, sizing.SizeFromPointer(new Point(400, 300)));
    }

    [Fact]
    public void DockStateDefaultsToOpenAndCollapsible()
    {
        var dock = new Dock(240f);
        Assert.True(dock.IsOpen);
        Assert.True(dock.IsCollapsible);
        Assert.Equal(240f, dock.Size);
        Assert.False(dock.IsResizing);
    }

    // ---- active.rs ----

    private static PanelId P(ulong n) => PanelId.FromU64(n);

    [Fact]
    public void TheFirstReconcileAnnouncesTheDisplayedPanelOnly()
    {
        var tracker = new ActiveTracker();
        Assert.Equal(new[] { (P(1), true) }, tracker.Reconcile(new[] { P(1), P(2) }, P(1)));
    }

    [Fact]
    public void SwitchingReportsTheOldPanelFalseThenTheNewPanelTrue()
    {
        var tracker = new ActiveTracker();
        tracker.Reconcile(new[] { P(1), P(2) }, P(1));
        Assert.Equal(new[] { (P(1), false), (P(2), true) }, tracker.Reconcile(new[] { P(1), P(2) }, P(2)));
    }

    [Fact]
    public void ReselectingTheDisplayedPanelIsSilent()
    {
        var tracker = new ActiveTracker();
        tracker.Reconcile(new[] { P(1) }, P(1));
        Assert.Empty(tracker.Reconcile(new[] { P(1) }, P(1)));
    }

    [Fact]
    public void ARemovedPanelIsForgottenRatherThanToldFalse()
    {
        var tracker = new ActiveTracker();
        tracker.Reconcile(new[] { P(1), P(2) }, P(1));
        // panel 1 left the group; on_removed is its deactivation signal
        Assert.Equal(new[] { (P(2), true) }, tracker.Reconcile(new[] { P(2) }, P(2)));
        Assert.False(tracker.Tracks(P(1)));
    }

    [Fact]
    public void SeedingAMovedPanelPreventsASpuriousReactivation()
    {
        var tracker = new ActiveTracker();
        tracker.Seed(P(1), true);
        Assert.Empty(tracker.Reconcile(new[] { P(1) }, P(1)));   // a panel dragged in while displayed must not be told true twice
    }

    [Fact]
    public void NoPanelDisplayedDeactivatesThePreviousOne()
    {
        var tracker = new ActiveTracker();
        tracker.Reconcile(new[] { P(1) }, P(1));
        Assert.Equal(new[] { (P(1), false) }, tracker.Reconcile(new[] { P(1) }, null));
    }

    [Fact]
    public void LastNotifiedReadsAPanelsStateForHandoffToAnotherTracker()
    {
        var source = new ActiveTracker();
        source.Reconcile(new[] { P(1), P(2) }, P(1));

        Assert.Equal(true, source.LastNotified(P(1)));
        Assert.Equal(false, source.LastNotified(P(2)));
        Assert.Null(source.LastNotified(P(3)));   // a panel never reconciled has no recorded state

        var destination = new ActiveTracker();
        destination.Seed(P(1), source.LastNotified(P(1))!.Value);
        Assert.Empty(destination.Reconcile(new[] { P(1) }, P(1)));   // seeded: the move must not look like a fresh edge
    }

    // ---- Extra ----

    [Theory]
    [InlineData(DockPlacement.Center, "\"center\"")]
    [InlineData(DockPlacement.Left, "\"left\"")]
    [InlineData(DockPlacement.Bottom, "\"bottom\"")]
    [InlineData(DockPlacement.Right, "\"right\"")]
    public void PlacementJsonTagsAreTheFrozenSchema(DockPlacement value, string json)
    {
        Assert.Equal(json, JsonSerializer.Serialize(value));
        Assert.Equal(value, JsonSerializer.Deserialize<DockPlacement>(json));
    }

    [Fact]
    public void PlacementAxisMatchesRust()
    {
        Assert.Equal(Axis.Horizontal, DockPlacement.Left.Axis());
        Assert.Equal(Axis.Horizontal, DockPlacement.Right.Axis());
        Assert.Equal(Axis.Horizontal, DockPlacement.Center.Axis());
        Assert.Equal(Axis.Vertical, DockPlacement.Bottom.Axis());
    }

    [Fact]
    public void ClampWhenAreaIsNarrowerThanBothMinimumsKeepsAValidRange()
    {
        var sizing = new DockSizing(DockPlacement.Left).WithAreaWidth(150f).WithOppositeDockSize(100f);
        Assert.Equal(Min, sizing.Clamp(50f));
        Assert.Equal(Min, sizing.Clamp(500f));   // max = max(150-100-100, 100) = 100
    }

    [Fact]
    public void SyncSchedulingCoalescesUntilFinished()
    {
        var t = new ActiveTracker();
        Assert.True(t.ScheduleSync());
        Assert.False(t.ScheduleSync());
        t.SyncFinished();
        Assert.True(t.ScheduleSync());
    }
}
