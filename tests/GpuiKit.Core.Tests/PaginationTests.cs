using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Mirrors #[test] fns in pagination.rs. The two #[gpui::test] fns need a GPUI window; the request-validation one is ported
// against RequestPage (no window), the accessibility-landmark one belongs to the Avalonia control tests.
public class PaginationTests
{
    private static PaginationItem P(int n) => new PaginationItem.Page(n);

    private static PaginationItem E(int start, int end) => new PaginationItem.Ellipsis(start, end);

    [Fact]
    public void ClampsControlledValuesAndNavigationBoundaries()
    {
        var first = new PaginationState(0, 0);
        Assert.Equal(1, first.CurrentPage);
        Assert.Equal(1, first.TotalPages);
        Assert.Null(first.PreviousPage);
        Assert.Null(first.NextPage);

        var last = new PaginationState(20, 10);
        Assert.Equal(10, last.CurrentPage);
        Assert.Equal(9, last.PreviousPage);
        Assert.Null(last.NextPage);
        Assert.Null(last.WithDisabled(true).PreviousPage);
    }

    [Fact]
    public void CreatesPagesAndNavigableEllipsisRanges()
    {
        Assert.Equal(
            new[] { P(1), E(2, 3), P(3), P(4), P(5), P(6), P(7), E(8, 10), P(10) },
            new PaginationState(5, 10).WithVisiblePages(7).Items());
    }

    // Port of #[gpui::test] validates_every_page_change_request, minus the window.
    [Fact]
    public void ValidatesEveryPageChangeRequest()
    {
        int? requested = null;
        var state = new PaginationState(3, 5).WithOnChange(page => requested = page);

        state.RequestPage(3);
        state.RequestPage(0);
        state.RequestPage(6);
        Assert.Null(requested);

        state.RequestPage(4);
        Assert.Equal(4, requested);
        requested = null;
        state.WithDisabled(true).RequestPage(2);
        Assert.Null(requested);
    }

    // ---- Extra (no Rust counterpart) ----

    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 5)]
    public void FewPagesAreAllShownWithoutEllipsis(int current, int total)
    {
        var items = new PaginationState(current, total).Items();
        Assert.Equal(total, items.Count);
        Assert.All(items, i => Assert.IsType<PaginationItem.Page>(i));
    }

    [Fact]
    public void SinglePageHasNoItems() => Assert.Empty(new PaginationState(1, 1).Items());

    [Fact]
    public void NearTheStartCollapsesOnlyTheTail()
    {
        // default 5 visible: side_pages=1, start=2, end=3 (hand-traced from calculate_items)
        Assert.Equal(new[] { P(1), P(2), P(3), E(4, 10), P(10) }, new PaginationState(1, 10).Items());
    }

    [Fact]
    public void NearTheEndCollapsesOnlyTheHead()
    {
        Assert.Equal(new[] { P(1), E(2, 8), P(8), P(9), P(10) }, new PaginationState(10, 10).Items());
    }

    [Fact]
    public void VisiblePagesBelowFiveIsRaisedToFive()
    {
        Assert.Equal(5, new PaginationState(1, 20).WithVisiblePages(2).VisiblePages);
    }

    [Fact]
    public void EveryItemSetHasConsecutivePagesAndContiguousEllipses()
    {
        // Property check over a grid: pages ascend, ellipsis ranges bridge exactly the gap between neighbours, current is shown.
        for (var total = 2; total <= 40; total++)
        {
            for (var cur = 1; cur <= total; cur++)
            {
                var items = new PaginationState(cur, total).Items();
                Assert.Contains(P(cur), items);
                Assert.Equal(P(1), items[0]);
                Assert.Equal(P(total), items[^1]);
                for (var i = 1; i < items.Count; i++)
                {
                    var prevEnd = items[i - 1] is PaginationItem.Page pp ? pp.Number + 1 : ((PaginationItem.Ellipsis)items[i - 1]).End;
                    var thisStart = items[i] is PaginationItem.Page np ? np.Number : ((PaginationItem.Ellipsis)items[i]).Start;
                    Assert.True(prevEnd == thisStart, $"gap at total={total} cur={cur} idx={i}: {prevEnd} vs {thisStart}");
                }
            }
        }
    }
}
