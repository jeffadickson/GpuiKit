namespace GpuiKit.Core;

/// <summary>A visible destination in a pagination control: a page, or an ellipsis standing for a range of pages.</summary>
public abstract record PaginationItem
{
    private PaginationItem()
    {
    }

    public sealed record Page(int Number) : PaginationItem;

    /// <summary>Half-open range of hidden pages [Start, End), as Rust's <c>Range&lt;usize&gt;</c>.</summary>
    public sealed record Ellipsis(int Start, int End) : PaginationItem;
}

/// <summary>
/// Controlled pagination state. Port of <c>PaginationState</c> in <c>pagination.rs</c>. Immutable: the Rust
/// builders (<c>visible_pages</c>, <c>disabled</c>, <c>on_change</c>) become <c>With*</c> methods returning copies,
/// matching Rust's by-value <c>Clone</c> semantics. The GPUI <c>Window</c>/<c>App</c> handler arguments are dropped.
/// </summary>
public sealed record PaginationState
{
    private Action<int>? _onChange;

    public PaginationState(int currentPage, int totalPages)
    {
        TotalPages = Math.Max(totalPages, 1);
        CurrentPage = Math.Clamp(currentPage, 1, TotalPages);
    }

    public int CurrentPage { get; }

    public int TotalPages { get; }

    /// <summary>How many items are shown (always at least 5).</summary>
    public int VisiblePages { get; private init; } = 5;

    public bool IsDisabled { get; private init; }

    public bool HasOnChange => _onChange is not null;

    public PaginationState WithVisiblePages(int visiblePages) => this with { VisiblePages = Math.Max(visiblePages, 5) };

    public PaginationState WithDisabled(bool disabled) => this with { IsDisabled = disabled };

    public PaginationState WithOnChange(Action<int> handler) => this with { _onChange = handler };

    public int? PreviousPage => !IsDisabled && CurrentPage > 1 ? CurrentPage - 1 : null;

    public int? NextPage => !IsDisabled && CurrentPage < TotalPages ? CurrentPage + 1 : null;

    /// <summary>Requests a page change, applying the disabled, bounds and same-page guards. Invokes the handler only if valid.</summary>
    public void RequestPage(int page)
    {
        if (IsDisabled || page == CurrentPage || page < 1 || page > TotalPages)
        {
            return;
        }
        _onChange?.Invoke(page);
    }

    public IReadOnlyList<PaginationItem> Items() => CalculateItems(CurrentPage, TotalPages, VisiblePages);

    internal static List<PaginationItem> CalculateItems(int current, int total, int maxVisible)
    {
        if (total <= 1)
        {
            return new List<PaginationItem>();
        }

        maxVisible = Math.Max(maxVisible, 5);
        if (total <= maxVisible)
        {
            return Enumerable.Range(1, total).Select(p => (PaginationItem)new PaginationItem.Page(p)).ToList();
        }

        var pages = new List<PaginationItem> { new PaginationItem.Page(1) };
        var sidePages = (maxVisible - 3) / 2;
        int start;
        if (current <= sidePages + 1)
        {
            start = 2;
        }
        else if (current > total - sidePages - 1)
        {
            start = total - sidePages - 1;
        }
        else
        {
            start = current - sidePages;
        }

        if (start > 2)
        {
            pages.Add(new PaginationItem.Ellipsis(2, start));
        }

        int end;
        if (current >= total - sidePages)
        {
            end = total - 1;
        }
        else if (current <= sidePages + 1)
        {
            end = sidePages + 2;
        }
        else
        {
            end = current + sidePages;
        }

        for (var p = start; p <= end; p++)
        {
            pages.Add(new PaginationItem.Page(p));
        }
        if (end < total - 1)
        {
            pages.Add(new PaginationItem.Ellipsis(end + 1, total));
        }
        pages.Add(new PaginationItem.Page(total));
        return pages;
    }
}
