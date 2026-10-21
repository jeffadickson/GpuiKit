namespace GpuiKit.Core;

/// <summary>How a sidebar behaves when collapsed (shadcn/ui modes). Port of <c>SidebarCollapsible</c>.</summary>
public enum SidebarCollapsible
{
    /// <summary>Collapse to icon width (Rust default).</summary>
    Icon,

    /// <summary>Slide out completely and release the layout width.</summary>
    Offcanvas,

    /// <summary>Never collapse.</summary>
    None,
}

public abstract record SidebarWrapperLayout
{
    private SidebarWrapperLayout()
    {
    }

    /// <summary>No wrapper: the sidebar lays out as authored.</summary>
    public sealed record Unwrapped : SidebarWrapperLayout;

    /// <summary>A fixed-width wrapper (used to release the width of an offcanvas sidebar without an animation).</summary>
    public sealed record Static(double Width) : SidebarWrapperLayout;

    /// <summary>A wrapper whose width animates to <paramref name="TargetWidth"/>.</summary>
    public sealed record Animated(double TargetWidth) : SidebarWrapperLayout;
}

/// <summary>Resolved layout of a sidebar for a collapse mode. Port of <c>SidebarLayout</c> in <c>sidebar/mod.rs</c>.</summary>
public sealed record SidebarLayout(bool IconCollapsed, bool OffcanvasCollapsed, bool AlignChildToEnd, SidebarWrapperLayout Wrapper)
{
    public const double DefaultWidth = 255;
    public const double CollapsedWidth = 48;

    /// <param name="expandedWidth">The authored pixel width, or null when the width is not a fixed pixel value.</param>
    public static SidebarLayout Create(SidebarCollapsible collapsible, bool collapsed, double? expandedWidth, Side side)
    {
        collapsed = collapsed && collapsible != SidebarCollapsible.None;
        SidebarWrapperLayout wrapper = collapsible switch
        {
            SidebarCollapsible.None => new SidebarWrapperLayout.Unwrapped(),
            SidebarCollapsible.Icon => expandedWidth is { } w
                ? new SidebarWrapperLayout.Animated(collapsed ? CollapsedWidth : w)
                : new SidebarWrapperLayout.Unwrapped(),
            _ => (expandedWidth, collapsed) switch
            {
                ({ }, true) => new SidebarWrapperLayout.Animated(0),
                ({ } w, false) => new SidebarWrapperLayout.Animated(w),
                (null, true) => new SidebarWrapperLayout.Static(0),
                (null, false) => new SidebarWrapperLayout.Unwrapped(),
            },
        };
        var alignChildToEnd = collapsible == SidebarCollapsible.Offcanvas ? side.IsLeft() : side.IsRight();
        return new SidebarLayout(
            collapsed && collapsible == SidebarCollapsible.Icon,
            collapsed && collapsible == SidebarCollapsible.Offcanvas,
            alignChildToEnd,
            wrapper);
    }

    /// <summary>Rust <c>From&lt;bool&gt;</c>: true keeps the old behaviour (icon collapse), false disables collapsing.</summary>
    public static SidebarCollapsible FromBool(bool collapsible) => collapsible ? SidebarCollapsible.Icon : SidebarCollapsible.None;
}

/// <summary>
/// Width animation bookkeeping for an offcanvas sidebar: the child stays rendered until the collapse animation has finished, and a
/// re-expand cancels a pending hide. Port of <c>SidebarAnimationState</c>.
/// </summary>
public sealed class SidebarAnimationState
{
    public SidebarAnimationState(double targetWidth, bool renderChild)
    {
        FromWidth = targetWidth;
        TargetWidth = targetWidth;
        RenderChild = renderChild;
    }

    public double FromWidth { get; private set; }

    public double TargetWidth { get; private set; }

    public bool RenderChild { get; private set; }

    public bool HideScheduled { get; private set; }

    public ulong HideRequest { get; private set; }

    public bool NeedsUpdate(double targetWidth, bool offcanvasCollapsed)
    {
        var childStateChanged = offcanvasCollapsed ? RenderChild && !HideScheduled : !RenderChild || HideScheduled;
        return TargetWidth != targetWidth || childStateChanged;
    }

    /// <summary>Retargets the width. Returns a hide-request token when a delayed child hide must be scheduled, else null.</summary>
    public ulong? UpdateTarget(double targetWidth, bool offcanvasCollapsed)
    {
        if (TargetWidth != targetWidth)
        {
            FromWidth = TargetWidth;
            TargetWidth = targetWidth;
        }

        if (offcanvasCollapsed)
        {
            if (RenderChild && !HideScheduled)
            {
                HideScheduled = true;
                HideRequest = unchecked(HideRequest + 1);
                return HideRequest;
            }
            return null;
        }

        RenderChild = true;
        if (HideScheduled)
        {
            HideRequest = unchecked(HideRequest + 1);   // invalidates the pending hide
        }
        HideScheduled = false;
        return null;
    }

    /// <summary>Completes a scheduled hide if it is still the current request and the width reached zero.</summary>
    public bool FinishHide(ulong request)
    {
        if (RenderChild && HideScheduled && HideRequest == request && TargetWidth == 0)
        {
            RenderChild = false;
            HideScheduled = false;
            return true;
        }
        return false;
    }
}

/// <summary>Display helpers of a sidebar menu item. Port of the testable parts of <c>SidebarMenuItem</c>.</summary>
public sealed record SidebarMenuItemInfo(string Label, bool HasIcon = false, bool Collapsed = false)
{
    /// <summary>When collapsed to icons, the label becomes the tooltip; otherwise (expanded or iconless) there is none.</summary>
    public string? CollapsedTooltip => Collapsed && HasIcon ? Label : null;

    public string CaretAccessibilityLabel => $"Toggle {Label} submenu";
}
