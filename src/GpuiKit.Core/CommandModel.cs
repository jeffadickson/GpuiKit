namespace GpuiKit.Core;

/// <summary>A command in a palette. Port of <c>CommandItem</c> in <c>command/item.rs</c> (without GPUI icon/action/content).</summary>
public sealed record CommandItem
{
    public string? Label { get; init; }

    /// <summary>Extra search terms besides the label.</summary>
    public IReadOnlyList<string> Keywords { get; init; } = Array.Empty<string>();

    public bool Disabled { get; init; }

    public bool Checked { get; init; }

    /// <summary>Caller-owned payload (e.g. a command id or delegate), returned on confirm.</summary>
    public object? Tag { get; init; }

    /// <summary>
    /// Case-insensitive substring match on the label or any keyword; an empty query matches everything.
    /// Uses invariant lower-casing, as Rust's <c>to_lowercase</c> is locale-independent.
    /// </summary>
    public bool Matches(string query)
    {
        if (query.Length == 0)
        {
            return true;
        }
        var q = query.ToLowerInvariant();
        return (Label is not null && Label.ToLowerInvariant().Contains(q, StringComparison.Ordinal))
            || Keywords.Any(k => k.ToLowerInvariant().Contains(q, StringComparison.Ordinal));
    }
}

/// <summary>An optionally headed group of items.</summary>
public sealed record CommandGroup(string? Heading, IReadOnlyList<CommandItem> Items);

/// <summary>A top-level palette entry: an ungrouped item, a group, or a separator.</summary>
public abstract record CommandEntry
{
    private CommandEntry()
    {
    }

    public sealed record Item(CommandItem Value) : CommandEntry;

    public sealed record Group(CommandGroup Value) : CommandEntry;

    public sealed record Separator : CommandEntry;
}

/// <summary>One rendered line: a heading, an item (index into <see cref="CommandModel.Matched"/>), or a separator rule.</summary>
public abstract record CommandRow
{
    private CommandRow()
    {
    }

    public sealed record Heading(string Text) : CommandRow;

    public sealed record ItemRow(int MatchedIndex) : CommandRow;

    public sealed record SeparatorRow : CommandRow;
}

/// <summary>An item that survived the query, and where it landed.</summary>
public sealed record MatchedItem(int EntryIndex, int ItemIndex, IndexPath IndexPath, int RowIndex, bool Disabled);

/// <summary>
/// Search, grouping and highlight behaviour of a command palette. Port of the pure parts of <c>CommandState</c> in <c>command/state.rs</c>.
/// <see cref="IndexPath"/>s identify items in the ORIGINAL, unfiltered model: ungrouped items are section 0 (rows by their ungrouped order),
/// and groups are numbered after that (+1 only when ungrouped items exist).
/// </summary>
public sealed class CommandModel
{
    private List<CommandEntry> _entries = new();
    private readonly List<CommandRow> _rows = new();
    private readonly List<MatchedItem> _matched = new();
    private string _query = "";
    private int? _selected;

    public bool Searchable { get; set; } = true;

    public bool Filterable { get; set; } = true;

    public IReadOnlyList<CommandRow> Rows => _rows;

    public IReadOnlyList<MatchedItem> Matched => _matched;

    public int MatchedCount => _matched.Count;

    public string Query => _query;

    /// <summary>Raised when the highlighted item path changes (not when it merely stays).</summary>
    public event Action<IndexPath>? Selected;

    /// <summary>Raised when an enabled item is confirmed, with its path and item.</summary>
    public event Action<IndexPath, CommandItem>? Confirmed;

    /// <summary>The row to scroll to after the last change, if any.</summary>
    public int? PendingScroll { get; private set; }

    public CommandModel(IEnumerable<CommandEntry>? entries = null)
    {
        _entries = entries?.ToList() ?? new List<CommandEntry>();
        UpdateMatches();
    }

    /// <summary>Replaces the entries; keeps the highlight only if it is still in range (Rust: <c>selected_index &lt; matched.len()</c>).</summary>
    public void SetEntries(IEnumerable<CommandEntry> entries)
    {
        _entries = entries.ToList();
        UpdateMatches();
    }

    /// <summary>Replaces the search text, re-filters, and moves the highlight to the first enabled item.</summary>
    public void SetQuery(string query)
    {
        if (_query == query)
        {
            return;
        }
        var previous = SelectedIndex;
        _query = query;
        UpdateMatches();
        ResetSelection();
        NotifyIfChanged(previous);
    }

    /// <summary>The highlighted item's original path, or null (also null when the highlighted item is disabled).</summary>
    public IndexPath? SelectedIndex =>
        _selected is { } s && s < _matched.Count && !_matched[s].Disabled ? _matched[s].IndexPath : null;

    /// <summary>Highlights an item by its original path, or clears with null. A path that is filtered out or disabled clears the highlight.</summary>
    public void SetSelectedIndex(IndexPath? index)
    {
        int? matchedIx = null;
        if (index is { } path)
        {
            for (var i = 0; i < _matched.Count; i++)
            {
                if (_matched[i].IndexPath == path && !_matched[i].Disabled)
                {
                    matchedIx = i;
                    break;
                }
            }
        }
        if (_selected == matchedIx)
        {
            return;
        }
        var previous = SelectedIndex;
        _selected = matchedIx;
        PendingScroll = matchedIx is { } m ? _matched[m].RowIndex : null;
        NotifyIfChanged(previous);
    }

    /// <summary>Moves the highlight by <paramref name="step"/> items, wrapping and skipping disabled ones.</summary>
    public void SelectBy(int step)
    {
        var len = _matched.Count;
        if (len == 0)
        {
            return;
        }
        var next = _selected ?? (step >= 0 ? Math.Max(0, len - 1) : 0);
        int? enabled = null;
        for (var i = 0; i < len; i++)
        {
            next = (((next + step) % len) + len) % len;
            if (!_matched[next].Disabled)
            {
                enabled = next;
                break;
            }
        }
        if (enabled is { } e && _selected != e)
        {
            var previous = SelectedIndex;
            PendingScroll = _matched[e].RowIndex;
            _selected = e;
            NotifyIfChanged(previous);
        }
    }

    /// <summary>Hover highlight: selects without requesting a scroll (revealing a half-clipped row would move it under the cursor).</summary>
    public void Hover(int matchedIndex)
    {
        if (matchedIndex < 0 || matchedIndex >= _matched.Count || _selected == matchedIndex)
        {
            return;
        }
        var previous = SelectedIndex;
        _selected = matchedIndex;
        NotifyIfChanged(previous);
    }

    /// <summary>Confirms the highlighted item. Returns false when nothing is highlighted or the item is disabled.</summary>
    public bool Confirm() => _selected is { } s && Confirm(s);

    /// <summary>Confirms a specific matched item; a disabled item does nothing.</summary>
    public bool Confirm(int matchedIndex)
    {
        if (ItemAt(matchedIndex) is not { } item || item.Disabled)
        {
            return false;
        }
        Confirmed?.Invoke(_matched[matchedIndex].IndexPath, item);
        return true;
    }

    /// <summary>
    /// Escape: clears a non-empty query first (returns true = handled); otherwise returns false, meaning "leave the palette"
    /// (the host closes on the second press). A non-searchable palette never clears.
    /// </summary>
    public bool Cancel()
    {
        if (Searchable && _query.Length > 0)
        {
            SetQuery("");
            return true;
        }
        return false;
    }

    public CommandItem? ItemAt(int matchedIndex)
    {
        if (matchedIndex < 0 || matchedIndex >= _matched.Count)
        {
            return null;
        }
        var m = _matched[matchedIndex];
        return _entries[m.EntryIndex] switch
        {
            CommandEntry.Item i => i.Value,
            CommandEntry.Group g => g.Value.Items[m.ItemIndex],
            _ => null,
        };
    }

    private bool ItemMatches(CommandItem item, string query) =>
        !Searchable || !Filterable || query.Length == 0 || item.Matches(query);

    /// <summary>Highlights the first enabled matched item and requests a scroll to its row (row 0 when none).</summary>
    private void ResetSelection()
    {
        _selected = null;
        for (var i = 0; i < _matched.Count; i++)
        {
            if (!_matched[i].Disabled)
            {
                _selected = i;
                break;
            }
        }
        PendingScroll = _selected is { } s ? _matched[s].RowIndex : 0;
    }

    private void NotifyIfChanged(IndexPath? previous)
    {
        var now = SelectedIndex;
        if (now != previous && now is { } path)
        {
            Selected?.Invoke(path);
        }
    }

    /// <summary>Recomputes rows and matches for the current query. Separators are drawn only once something follows them.</summary>
    private void UpdateMatches()
    {
        var query = _query.Trim();
        _rows.Clear();
        _matched.Clear();
        var hasUngrouped = _entries.Any(e => e is CommandEntry.Item);
        var ungroupedIx = 0;
        var groupIx = 0;
        var pendingSeparator = false;

        for (var entryIx = 0; entryIx < _entries.Count; entryIx++)
        {
            switch (_entries[entryIx])
            {
                case CommandEntry.Separator:
                    pendingSeparator = _rows.Count > 0;
                    break;

                case CommandEntry.Item item:
                {
                    var itemIx = ungroupedIx++;
                    if (!ItemMatches(item.Value, query))
                    {
                        break;
                    }
                    if (pendingSeparator)
                    {
                        _rows.Add(new CommandRow.SeparatorRow());
                        pendingSeparator = false;
                    }
                    _matched.Add(new MatchedItem(entryIx, 0, IndexPath.New(itemIx).WithSection(0), _rows.Count, item.Value.Disabled));
                    _rows.Add(new CommandRow.ItemRow(_matched.Count - 1));
                    break;
                }

                case CommandEntry.Group group:
                {
                    var sectionIx = groupIx + (hasUngrouped ? 1 : 0);
                    groupIx++;
                    var visible = group.Value.Items
                        .Select((it, ix) => (it, ix))
                        .Where(p => ItemMatches(p.it, query))
                        .ToList();
                    if (visible.Count == 0)
                    {
                        break;
                    }
                    if (pendingSeparator)
                    {
                        _rows.Add(new CommandRow.SeparatorRow());
                        pendingSeparator = false;
                    }
                    if (group.Value.Heading is { } heading)
                    {
                        _rows.Add(new CommandRow.Heading(heading));
                    }
                    foreach (var (it, ix) in visible)
                    {
                        _matched.Add(new MatchedItem(entryIx, ix, IndexPath.New(ix).WithSection(sectionIx), _rows.Count, it.Disabled));
                        _rows.Add(new CommandRow.ItemRow(_matched.Count - 1));
                    }
                    break;
                }
            }
        }

        if (_selected is { } s && s >= _matched.Count)
        {
            _selected = null;
        }
    }
}
