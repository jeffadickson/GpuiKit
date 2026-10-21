using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using GpuiKit.Avalonia.Controls;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Tests;

// The headless platform does not run animations, so these check the TARGET width the sidebar sets and the state transitions,
// not the interpolated frames. The visual transition is only covered by screenshots.
public class SidebarTests
{
    private static Window Show(Control content)
    {
        var win = new Window { Width = 800, Height = 500, Content = content };
        win.Show();
        win.UpdateLayout();
        return win;
    }

    private static Border Frame(GkSidebar s) => s.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Frame");

    [AvaloniaFact]
    public void ExpandedUsesTheConfiguredWidth()
    {
        var s = new GkSidebar { ExpandedWidth = 240, Body = new TextBlock { Text = "nav" } };
        Show(s);
        Assert.Equal(240, s.TargetWidth);
        Assert.Equal(240, Frame(s).Width);   // no animation has run yet, so the live width is the target
        Assert.False(s.Layout.IconCollapsed);
    }

    [AvaloniaFact]
    public void IconModeCollapsesToIconWidthAndBack()
    {
        var s = new GkSidebar { ExpandedWidth = 240 };
        Show(s);
        s.IsCollapsed = true;
        Assert.Equal(SidebarLayout.CollapsedWidth, s.TargetWidth);
        Assert.Contains(":icon-collapsed", s.Classes);
        s.IsCollapsed = false;
        Assert.Equal(240, s.TargetWidth);
        Assert.DoesNotContain(":icon-collapsed", s.Classes);
    }

    [AvaloniaFact]
    public void NoneModeIgnoresCollapse()
    {
        var s = new GkSidebar { ExpandedWidth = 240, CollapseMode = SidebarCollapsible.None };
        Show(s);
        s.Toggle();
        Assert.False(s.IsCollapsed);
        s.IsCollapsed = true;
        Assert.Equal(new SidebarWrapperLayout.Unwrapped(), s.Layout.Wrapper);
        Assert.False(s.Layout.IconCollapsed);
    }

    [AvaloniaFact]
    public void OffcanvasCollapsesToZeroAndHidesTheChildOnlyAfterTheAnimation()
    {
        var s = new GkSidebar { ExpandedWidth = 240, CollapseMode = SidebarCollapsible.Offcanvas, Body = new TextBlock { Text = "nav" } };
        Show(s);
        var content = Frame(s).Child!;
        Assert.True(content.IsVisible);

        s.IsCollapsed = true;
        Assert.Equal(0, s.TargetWidth);
        Assert.True(content.IsVisible);           // still rendered while the width animates out
        s.CompletePendingHide();
        Assert.False(content.IsVisible);
        Assert.False(s.ChildRendered);

        s.IsCollapsed = false;                    // re-expanding renders the child again immediately
        Assert.Equal(240, s.TargetWidth);
        Assert.True(content.IsVisible);
    }

    [AvaloniaFact]
    public void ReExpandingBeforeTheHideFinishesCancelsIt()
    {
        var s = new GkSidebar { ExpandedWidth = 240, CollapseMode = SidebarCollapsible.Offcanvas };
        Show(s);
        s.IsCollapsed = true;
        s.IsCollapsed = false;
        s.CompletePendingHide();                  // nothing pending now
        Assert.True(Frame(s).Child!.IsVisible);
    }

    [AvaloniaFact]
    public void RightSideAnchorsTheFrameToTheRight()
    {
        var s = new GkSidebar { Side = Side.Right };
        Show(s);
        Assert.Equal(global::Avalonia.Layout.HorizontalAlignment.Right, Frame(s).HorizontalAlignment);
    }

    [AvaloniaFact]
    public void HeaderFooterAndBodyAreHosted()
    {
        var s = new GkSidebar { Header = new TextBlock { Text = "H" }, Footer = new TextBlock { Text = "F" }, Body = new TextBlock { Text = "B" } };
        Show(s);
        var texts = s.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("H", texts);
        Assert.Contains("F", texts);
        Assert.Contains("B", texts);
    }
}
