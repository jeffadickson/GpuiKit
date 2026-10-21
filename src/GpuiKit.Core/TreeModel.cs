namespace GpuiKit.Core;

/// <summary>
/// A tree node with a stable id, label, children and shared state. Port of <c>TreeItem</c> in <c>tree.rs</c>.
/// Rust clones of an item share their expanded/disabled flags (Rc&lt;RefCell&gt;). Here the item is a reference type; <see cref="Clone"/>
/// returns a new handle that still SHARES state and children, as in Rust.
/// </summary>
public sealed class TreeItem
{
    private sealed class SharedState
    {
        public bool Expanded;
        public bool Disabled;
    }

    private readonly SharedState _state;
    private readonly List<TreeItem> _children;

    public TreeItem(string id, string label)
    {
        Id = id;
        Label = label;
        _children = new List<TreeItem>();
        _state = new SharedState();
    }

    private TreeItem(TreeItem other)
    {
        Id = other.Id;
        Label = other.Label;
        _children = other._children;
        _state = other._state;
    }

    public string Id { get; }

    public string Label { get; }

    public IReadOnlyList<TreeItem> Children => _children;

    public bool IsFolder => _children.Count > 0;

    public bool IsExpanded => _state.Expanded;

    public bool IsDisabled => _state.Disabled;

    public TreeItem Child(TreeItem child)
    {
        _children.Add(child);
        return this;
    }

    public TreeItem AddChildren(IEnumerable<TreeItem> children)
    {
        _children.AddRange(children);
        return this;
    }

    public TreeItem Expanded(bool expanded)
    {
        _state.Expanded = expanded;
        return this;
    }

    public TreeItem Disabled(bool disabled)
    {
        _state.Disabled = disabled;
        return this;
    }

    /// <summary>A handle to the same node (shared state and children).</summary>
    public TreeItem Clone() => new(this);

    internal void SetExpanded(bool expanded) => _state.Expanded = expanded;

    /// <summary>The target's ancestors from nearest parent to root; null if the target is not in this subtree; empty if it is this item.</summary>
    public IReadOnlyList<TreeItem>? Ancestors(string targetId) => AncestorRefs(targetId);

    internal List<TreeItem>? AncestorRefs(string targetId)
    {
        if (Id == targetId)
        {
            return new List<TreeItem>();
        }
        foreach (var child in _children)
        {
            if (child.AncestorRefs(targetId) is { } path)
            {
                path.Add(this);
                return path;
            }
        }
        return null;
    }
}

/// <summary>A visible row: an item and its depth.</summary>
public sealed record TreeEntry(TreeItem Item, int Depth)
{
    public bool IsRoot => Depth == 0;

    public bool IsFolder => Item.IsFolder;

    public bool IsExpanded => Item.IsExpanded;

    public bool IsDisabled => Item.IsDisabled;
}

public abstract record TreeEvent
{
    private TreeEvent()
    {
    }

    public sealed record Expanded(string Id) : TreeEvent;

    public sealed record Collapsed(string Id) : TreeEvent;
}

/// <summary>
/// Flattened-tree behaviour: visible entries, selection, expand/collapse, keyboard navigation, reveal. Port of the logic in
/// <c>TreeState</c>. Scrolling (<c>scroll_to_item</c>) is UI and is reported through <see cref="ScrollRequested"/>.
/// </summary>
public sealed class TreeModel
{
    private readonly List<TreeEntry> _entries = new();

    public TreeModel(IEnumerable<TreeItem>? items = null)
    {
        if (items is not null)
        {
            ReplaceItems(items);
        }
    }

    public IReadOnlyList<TreeEntry> Entries => _entries;

    public int? SelectedIndex { get; private set; }

    public int? RightClickedIndex { get; private set; }

    public TreeItem? SelectedItem => SelectedIndex is { } i && i < _entries.Count ? _entries[i].Item : null;

    /// <summary>Raised on every expansion change.</summary>
    public event Action<TreeEvent>? Changed;

    /// <summary>Raised when navigation wants an item scrolled into view: (index, toTop). Up scrolls to the top edge, Down to the bottom.</summary>
    public event Action<int, bool>? ScrollRequested;

    /// <summary>Replaces the roots and resets selection (Rust <c>set_items</c>).</summary>
    public void SetItems(IEnumerable<TreeItem> items)
    {
        ReplaceItems(items);
        SelectedIndex = null;
        RightClickedIndex = null;
    }

    public void SetSelectedIndex(int? index) => SelectedIndex = index;

    /// <summary>Selects an item, expanding its ancestors if it is hidden.</summary>
    public void SetSelectedItem(TreeItem? item)
    {
        if (item is null)
        {
            SelectedIndex = null;
            return;
        }
        SelectedIndex = IndexOf(item.Id);
        if (SelectedIndex is null)
        {
            ExpandAncestors(item.Id);
            SelectedIndex = IndexOf(item.Id);
        }
    }

    public TreeEntry? Entry(int index) => index >= 0 && index < _entries.Count ? _entries[index] : null;

    public int? IndexOf(string id)
    {
        var i = _entries.FindIndex(e => e.Item.Id == id);
        return i >= 0 ? i : null;
    }

    /// <summary>Expands the ancestors of <paramref name="id"/> and requests a scroll to it.</summary>
    public void RevealItem(string id)
    {
        ExpandAncestors(id);
        if (IndexOf(id) is { } ix)
        {
            ScrollRequested?.Invoke(ix, true);
        }
    }

    public void ToggleExpand(int index)
    {
        if (Entry(index) is not { IsFolder: true } entry)
        {
            return;
        }
        var expanded = !entry.IsExpanded;
        entry.Item.SetExpanded(expanded);
        Changed?.Invoke(expanded ? new TreeEvent.Expanded(entry.Item.Id) : new TreeEvent.Collapsed(entry.Item.Id));
        RightClickedIndex = null;
        RebuildEntries();
    }

    /// <summary>A full click: selects the entry and toggles it if it is a folder. Disabled entries ignore clicks (as in Rust's render).</summary>
    public void Click(int index)
    {
        if (Entry(index) is not { } entry || entry.IsDisabled)
        {
            return;
        }
        SelectedIndex = index;
        ToggleExpand(index);
    }

    public void RightClick(int index)
    {
        if (Entry(index) is { IsDisabled: false })
        {
            RightClickedIndex = index;
        }
    }

    /// <summary>Enter/Space: toggles the selected folder.</summary>
    public bool Confirm()
    {
        if (SelectedIndex is { } ix && Entry(ix) is { IsFolder: true })
        {
            ToggleExpand(ix);
            return true;
        }
        return false;
    }

    /// <summary>Left arrow: collapses the selected expanded folder.</summary>
    public bool Left()
    {
        if (SelectedIndex is { } ix && Entry(ix) is { IsFolder: true, IsExpanded: true })
        {
            ToggleExpand(ix);
            return true;
        }
        return false;
    }

    /// <summary>Right arrow: expands the selected collapsed folder.</summary>
    public bool Right()
    {
        if (SelectedIndex is { } ix && Entry(ix) is { IsFolder: true, IsExpanded: false })
        {
            ToggleExpand(ix);
            return true;
        }
        return false;
    }

    /// <summary>Up arrow: previous entry, wrapping to the last. With nothing selected it acts as if entry 0 were selected.</summary>
    public void Up()
    {
        var ix = SelectedIndex ?? 0;
        ix = ix > 0 ? ix - 1 : Math.Max(0, _entries.Count - 1);
        SelectedIndex = ix;
        ScrollRequested?.Invoke(ix, true);
    }

    /// <summary>Down arrow: next entry, wrapping to the first.</summary>
    public void Down()
    {
        var ix = SelectedIndex ?? 0;
        ix = ix + 1 < _entries.Count ? ix + 1 : 0;
        SelectedIndex = ix;
        ScrollRequested?.Invoke(ix, false);
    }

    private void ReplaceItems(IEnumerable<TreeItem> items)
    {
        _entries.Clear();
        foreach (var item in items)
        {
            AddEntry(item, 0);
        }
    }

    private void AddEntry(TreeItem item, int depth)
    {
        _entries.Add(new TreeEntry(item, depth));
        if (item.IsExpanded)
        {
            foreach (var child in item.Children)
            {
                AddEntry(child, depth + 1);
            }
        }
    }

    private void RebuildEntries() => ReplaceItems(_entries.Where(e => e.IsRoot).Select(e => e.Item).ToList());

    private void ExpandAncestors(string targetId)
    {
        // Entries are depth-first, so the root containing the target precedes every descendant entry whose subtree could also contain it.
        List<TreeItem>? ancestors = null;
        foreach (var entry in _entries.Where(e => e.IsRoot))
        {
            ancestors = entry.Item.AncestorRefs(targetId);
            if (ancestors is not null)
            {
                break;
            }
        }
        if (ancestors is null || ancestors.Count == 0)
        {
            return;
        }
        // Root first, so expansion events arrive outermost to innermost.
        for (var i = ancestors.Count - 1; i >= 0; i--)
        {
            var ancestor = ancestors[i];
            if (!ancestor.IsExpanded)
            {
                ancestor.SetExpanded(true);
                Changed?.Invoke(new TreeEvent.Expanded(ancestor.Id));
            }
        }
        RebuildEntries();
    }
}
