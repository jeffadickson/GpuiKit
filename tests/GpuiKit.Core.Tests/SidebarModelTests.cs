using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// One-to-one with the #[test] fns in sidebar/mod.rs (9) and sidebar/menu.rs (3), plus tests for SidebarAnimationState (no Rust test).
public class SidebarModelTests
{
    private static SidebarLayout Layout(SidebarCollapsible c, bool collapsed, double? width, Side side) =>
        SidebarLayout.Create(c, collapsed, width, side);

    [Fact]
    public void BoolCollapsibleShouldRemainBackwardCompatible()
    {
        Assert.Equal(SidebarCollapsible.Icon, SidebarLayout.FromBool(true));
        Assert.Equal(SidebarCollapsible.None, SidebarLayout.FromBool(false));
    }

    [Fact]
    public void IconCollapsedShouldUseIconWidthAndIconRendering()
    {
        var layout = Layout(SidebarCollapsible.Icon, true, 240, Side.Left);
        Assert.True(layout.IconCollapsed);
        Assert.False(layout.OffcanvasCollapsed);
        Assert.False(layout.AlignChildToEnd);
        Assert.Equal(new SidebarWrapperLayout.Animated(SidebarLayout.CollapsedWidth), layout.Wrapper);
    }

    [Fact]
    public void IconExpandedShouldUseExpandedWidth()
    {
        var layout = Layout(SidebarCollapsible.Icon, false, 240, Side.Left);
        Assert.False(layout.IconCollapsed);
        Assert.False(layout.OffcanvasCollapsed);
        Assert.Equal(new SidebarWrapperLayout.Animated(240), layout.Wrapper);
    }

    [Fact]
    public void IconExpandedWithNonPixelWidthShouldKeepOriginalLayout()
    {
        var layout = Layout(SidebarCollapsible.Icon, false, null, Side.Left);
        Assert.False(layout.IconCollapsed);
        Assert.False(layout.OffcanvasCollapsed);
        Assert.Equal(new SidebarWrapperLayout.Unwrapped(), layout.Wrapper);
    }

    [Fact]
    public void NoneShouldIgnoreCollapsedState()
    {
        var layout = Layout(SidebarCollapsible.None, true, 240, Side.Right);
        Assert.False(layout.IconCollapsed);
        Assert.False(layout.OffcanvasCollapsed);
        Assert.True(layout.AlignChildToEnd);
        Assert.Equal(new SidebarWrapperLayout.Unwrapped(), layout.Wrapper);
    }

    [Fact]
    public void OffcanvasCollapsedWithPixelWidthShouldAnimateToZero()
    {
        var layout = Layout(SidebarCollapsible.Offcanvas, true, 240, Side.Left);
        Assert.False(layout.IconCollapsed);
        Assert.True(layout.OffcanvasCollapsed);
        Assert.True(layout.AlignChildToEnd);
        Assert.Equal(new SidebarWrapperLayout.Animated(0), layout.Wrapper);
    }

    [Fact]
    public void OffcanvasExpandedWithPixelWidthShouldUseExpandedWidth()
    {
        var layout = Layout(SidebarCollapsible.Offcanvas, false, 240, Side.Left);
        Assert.False(layout.IconCollapsed);
        Assert.False(layout.OffcanvasCollapsed);
        Assert.Equal(new SidebarWrapperLayout.Animated(240), layout.Wrapper);
    }

    [Fact]
    public void OffcanvasCollapsedWithNonPixelWidthShouldStaticallyReleaseLayout()
    {
        var layout = Layout(SidebarCollapsible.Offcanvas, true, null, Side.Left);
        Assert.False(layout.IconCollapsed);
        Assert.True(layout.OffcanvasCollapsed);
        Assert.Equal(new SidebarWrapperLayout.Static(0), layout.Wrapper);
    }

    [Fact]
    public void OffcanvasExpandedWithNonPixelWidthShouldKeepOriginalLayout()
    {
        var layout = Layout(SidebarCollapsible.Offcanvas, false, null, Side.Left);
        Assert.False(layout.IconCollapsed);
        Assert.False(layout.OffcanvasCollapsed);
        Assert.Equal(new SidebarWrapperLayout.Unwrapped(), layout.Wrapper);
    }

    [Fact]
    public void OffcanvasShouldAnchorChildTowardTheContentEdge()
    {
        var left = Layout(SidebarCollapsible.Offcanvas, true, 240, Side.Left);
        var right = Layout(SidebarCollapsible.Offcanvas, true, 240, Side.Right);
        Assert.True(left.AlignChildToEnd);
        Assert.False(right.AlignChildToEnd);
    }

    // sidebar/menu.rs
    [Fact]
    public void CollapsedIconItemUsesLabelAsTooltip()
    {
        Assert.Equal("Projects", new SidebarMenuItemInfo("Projects", HasIcon: true, Collapsed: true).CollapsedTooltip);
    }

    [Fact]
    public void ExpandedOrIconlessItemHasNoCollapsedTooltip()
    {
        Assert.Null(new SidebarMenuItemInfo("Projects", HasIcon: true).CollapsedTooltip);
        Assert.Null(new SidebarMenuItemInfo("Projects", Collapsed: true).CollapsedTooltip);
    }

    [Fact]
    public void SubmenuCaretIsNamedAfterTheItem()
    {
        Assert.Equal("Toggle Projects submenu", new SidebarMenuItemInfo("Projects").CaretAccessibilityLabel);
    }

    // ---- SidebarAnimationState (no Rust test; behaviour read from the code) ----

    [Fact]
    public void CollapsingSchedulesAHideOnceAndTheChildStaysUntilFinished()
    {
        var s = new SidebarAnimationState(240, renderChild: true);
        Assert.False(s.NeedsUpdate(240, offcanvasCollapsed: false));
        Assert.True(s.NeedsUpdate(0, offcanvasCollapsed: true));

        var request = s.UpdateTarget(0, offcanvasCollapsed: true);
        Assert.Equal(1UL, request);
        Assert.Equal(240, s.FromWidth);
        Assert.True(s.RenderChild);
        Assert.Null(s.UpdateTarget(0, offcanvasCollapsed: true));   // already scheduled: no second request

        Assert.True(s.FinishHide(request!.Value));
        Assert.False(s.RenderChild);
        Assert.False(s.FinishHide(request.Value));                  // idempotent
    }

    [Fact]
    public void ReExpandingCancelsAPendingHide()
    {
        var s = new SidebarAnimationState(240, true);
        var request = s.UpdateTarget(0, true)!.Value;
        s.UpdateTarget(240, offcanvasCollapsed: false);
        Assert.False(s.HideScheduled);
        Assert.False(s.FinishHide(request));                        // stale token
        Assert.True(s.RenderChild);
    }

    [Fact]
    public void FinishHideRequiresTheWidthToHaveReachedZero()
    {
        var s = new SidebarAnimationState(240, true);
        var request = s.UpdateTarget(0, true)!.Value;
        s.UpdateTarget(100, offcanvasCollapsed: true);              // retargeted mid-collapse
        Assert.False(s.FinishHide(request));
    }

    [Fact]
    public void ExpandingFromHiddenRendersTheChildAgain()
    {
        var s = new SidebarAnimationState(0, renderChild: false);
        Assert.True(s.NeedsUpdate(240, offcanvasCollapsed: false));
        Assert.Null(s.UpdateTarget(240, offcanvasCollapsed: false));
        Assert.True(s.RenderChild);
        Assert.Equal(0, s.FromWidth);
        Assert.Equal(240, s.TargetWidth);
    }
}
