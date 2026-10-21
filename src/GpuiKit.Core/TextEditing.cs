namespace GpuiKit.Core;

/// <summary>
/// A half-open text range [Start, End). Port of <c>Selection</c> in <c>input/base/cursor.rs</c>.
/// OFFSETS ARE UTF-16 CODE UNITS here (Rust uses UTF-8 bytes); see <see cref="TextBoundary"/> and PORTING-NOTES.md.
/// </summary>
public readonly record struct TextSelection(int Start, int End)
{
    public int Length => Math.Max(0, End - Start);

    public bool IsEmpty => Start == End;

    /// <summary>Whether <paramref name="offset"/> lies in [Start, End).</summary>
    public bool Contains(int offset) => offset >= Start && offset < End;
}

/// <summary>
/// One text replacement in the coordinates of the document immediately before it was applied. Port of <c>Change</c>.
/// <see cref="TokenDelta"/> is an opaque marker for syntax-token edits (Rust: <c>Option&lt;Box&lt;TokenDelta&gt;&gt;</c>); a change carrying one
/// never coalesces.
/// </summary>
public sealed record TextChange(TextSelection OldRange, string OldText, TextSelection NewRange, string NewText, object? TokenDelta = null)
{
    public static TextChange Of(int oldStart, int oldEnd, string oldText, int newStart, int newEnd, string newText) =>
        new(new TextSelection(oldStart, oldEnd), oldText, new TextSelection(newStart, newEnd), newText);

    /// <summary>The same change as it would read after <paramref name="delta"/> units were inserted (positive) or removed (negative) ahead of it.</summary>
    public TextChange Shifted(int delta)
    {
        static int Clamp(int v) => Math.Max(0, v);
        return this with
        {
            OldRange = new TextSelection(Clamp(OldRange.Start + delta), Clamp(OldRange.End + delta)),
            NewRange = new TextSelection(Clamp(NewRange.Start + delta), Clamp(NewRange.End + delta)),
        };
    }

    // Records compare strings by value, but TokenDelta is compared by reference, matching a boxed Rust value only loosely.
}

/// <summary>Opaque cursor id (Rust <c>CursorId</c>).</summary>
public readonly record struct CursorId(int Value);

/// <summary>A cursor's selection with direction and sticky column. Port of <c>CursorSelection</c>.</summary>
public sealed class CursorSelection
{
    public CursorSelection(CursorId id, int start, int end)
    {
        Id = id;
        Start = start;
        End = end;
    }

    public CursorId Id { get; set; }

    public int Start { get; set; }

    public int End { get; set; }

    /// <summary>True when the cursor sits at <see cref="Start"/> (selection made right-to-left).</summary>
    public bool Reversed { get; set; }

    /// <summary>Sticky column (x position, line) kept while moving vertically.</summary>
    public (float X, int Line)? ColumnAnchor { get; set; }

    public int Length => Math.Max(0, End - Start);

    public bool IsEmpty => Start == End;

    public bool IsCollapsed => IsEmpty;

    public bool Contains(int offset) => offset >= Start && offset < End;

    public int CursorOffset => Reversed ? Start : End;

    public void Clear()
    {
        Start = 0;
        End = 0;
    }

    public void PlaceAt(int offset, (float X, int Line)? columnAnchor)
    {
        Start = offset;
        End = offset;
        Reversed = false;
        ColumnAnchor = columnAnchor;
    }

    public CursorSelection Clone() => (CursorSelection)MemberwiseClone();
}

/// <summary>Ordered set of cursors; always at least one, index 0 is active. Port of <c>Selections</c>.</summary>
public sealed class Selections
{
    private List<CursorSelection> _selections = new() { new CursorSelection(new CursorId(0), 0, 0) };
    private int _nextId = 1;

    public CursorSelection Active => _selections[0];

    public IReadOnlyList<CursorSelection> Items => _selections;

    public int Count => _selections.Count;

    public bool IsSingle => _selections.Count == 1;

    public CursorId GenerateId() => new(_nextId++);

    public void Add(CursorSelection selection) => _selections.Add(selection);

    /// <summary>Replaces all selections; an empty list is ignored to keep the at-least-one invariant.</summary>
    public void ReplaceAll(IEnumerable<CursorSelection> selections)
    {
        var list = selections.ToList();
        if (list.Count > 0)
        {
            _selections = list;
        }
    }

    public void RemoveAllButActive()
    {
        if (_selections.Count > 1)
        {
            _selections.RemoveRange(1, _selections.Count - 1);
        }
    }

    /// <summary>
    /// Sorts by start and folds overlapping or adjacent selections together. The active selection's id and direction are propagated
    /// onto the merged result if it was absorbed, the column anchor is reset on a real merge, and the active one is re-fronted.
    /// </summary>
    public void MergeOverlapping()
    {
        if (_selections.Count <= 1)
        {
            return;
        }
        var activeId = Active.Id;
        // Stable sort by start (Rust sort_by_key is stable).
        var sorted = _selections.Select((s, i) => (s, i)).OrderBy(x => x.s.Start).ThenBy(x => x.i).Select(x => x.s).ToList();

        var merged = new List<CursorSelection>(sorted.Count);
        foreach (var selection in sorted)
        {
            if (merged.Count > 0 && selection.Start <= merged[^1].End)
            {
                var last = merged[^1];
                var didMerge = selection.Start != last.Start || selection.End != last.End;
                last.End = Math.Max(last.End, selection.End);
                if (selection.Id == activeId)
                {
                    last.Id = activeId;
                    last.Reversed = selection.Reversed;
                }
                if (didMerge)
                {
                    last.ColumnAnchor = null;
                }
                continue;
            }
            merged.Add(selection.Clone());
        }

        var pos = merged.FindIndex(s => s.Id == activeId);
        if (pos > 0)
        {
            (merged[0], merged[pos]) = (merged[pos], merged[0]);
        }
        _selections = merged;
    }
}

public enum EditIntent
{
    Typing,
    Backspace,
    DeleteForward,
    Atomic,
}

/// <summary>One transaction handed back to be replayed, with the cursors to restore afterwards.</summary>
public sealed record Replay(IReadOnlyList<TextChange> Changes, IReadOnlyList<CursorSelection>? Selections, object? AutoClosedPairs);

/// <summary>
/// Coordinates undo and redo as explicit editing transactions, coalescing compatible adjacent edits (typing runs, repeated backspace /
/// delete, multi-cursor bursts) until a boundary. Port of <c>UndoManager</c> in <c>input/base/undo_manager.rs</c>.
/// <c>AutoClosedPairs</c> snapshots are carried as opaque objects.
/// </summary>
public sealed class UndoManager
{
    public const int MaxUndoTransactions = 1000;
    public const int MaxChangesPerTransaction = 1000;

    private sealed class Transaction
    {
        public required EditIntent Intent;
        public required List<TextChange> Changes;
        public int LastBatchLen;
        public int RecordedChanges;
        public List<CursorSelection>? SelectionsBefore;
        public List<CursorSelection>? SelectionsAfter;
        public object? AutoClosedPairsBefore;
        public object? AutoClosedPairsAfter;

        public IEnumerable<TextChange> TrailingBatch => Changes.Skip(Changes.Count - LastBatchLen);
    }

    private sealed class Pending
    {
        public required EditIntent Intent;
        public List<TextChange> Changes = new();
        public List<CursorSelection>? SelectionsBefore;
        public List<CursorSelection>? SelectionsAfter;
        public object? AutoClosedPairsBefore;
        public object? AutoClosedPairsAfter;
    }

    private readonly List<Transaction> _undos = new();
    private readonly List<Transaction> _redos = new();
    private bool _ignoring;
    private int _depth;
    private Pending? _pending;
    private EditIntent? _pendingIntent;
    private bool _coalescingBoundary;

    public bool IsIgnoring
    {
        get => _ignoring;
        set
        {
            _ignoring = value;
            if (value)
            {
                CommitAllTransactions();
            }
        }
    }

    public bool HasOpenTransaction => _depth > 0;

    public bool HasUndos => _undos.Count > 0;

    public int UndoCount => _undos.Count;

    /// <summary>The intent requested for the next recorded change, taken (and cleared) by the edit that records it.</summary>
    public EditIntent? TakePendingIntent()
    {
        var intent = _pendingIntent;
        _pendingIntent = null;
        return intent;
    }

    public void SetPendingIntent(EditIntent intent) => _pendingIntent = intent;

    /// <summary>Records a change. Returns false when ignored, or when the change is a no-op (which also breaks coalescing).</summary>
    public bool RecordTransaction(TextChange change, EditIntent intent)
    {
        if (_ignoring)
        {
            return false;
        }
        if (change.TokenDelta is null && change.OldRange == change.NewRange && change.OldText == change.NewText)
        {
            BreakTransactionCoalescing();
            return false;
        }

        if (_pending is { } pending)
        {
            pending.Changes.Add(change);
        }
        else
        {
            PushBatch(new List<TextChange> { change }, intent);
        }
        return true;
    }

    /// <summary>Opens an atomic transaction whose changes commit as one undo entry. Brackets nest.</summary>
    public void BeginTransaction() => BeginTransactionWith(EditIntent.Atomic);

    /// <summary>Opens a transaction that commits with <paramref name="intent"/>; only the outermost bracket decides the intent.</summary>
    public void BeginTransactionWith(EditIntent intent)
    {
        _depth++;
        if (_depth == 1)
        {
            _pending = new Pending { Intent = intent };
        }
    }

    public void CommitTransaction()
    {
        if (_depth == 0)
        {
            return;
        }
        _depth--;
        if (_depth > 0)
        {
            return;
        }
        if (_pending is not { } pending)
        {
            return;
        }
        _pending = null;
        // A composition that ends where it started leaves the document untouched and must not become an undo entry.
        if (pending.Changes.Count == 0 || IsNoopBatch(pending.Changes))
        {
            return;
        }
        PushBatch(pending.Changes, pending.Intent);
        if (pending.SelectionsBefore is { } before) RecordSelectionsBefore(before);
        if (pending.SelectionsAfter is { } after) RecordSelectionsAfter(after);
        if (_undos.Count > 0)
        {
            var t = _undos[^1];
            if (pending.AutoClosedPairsBefore is { } pb) t.AutoClosedPairsBefore ??= pb;
            if (pending.AutoClosedPairsAfter is { } pa) t.AutoClosedPairsAfter = pa;
        }
    }

    private void PushBatch(List<TextChange> changes, EditIntent intent)
    {
        if (changes.Count == 0)
        {
            return;
        }
        _redos.Clear();

        var canCoalesce = !_coalescingBoundary
            && intent != EditIntent.Atomic
            && _undos.Count > 0
            && _undos[^1] is { } previous
            && previous.Intent == intent
            && previous.LastBatchLen == changes.Count
            && previous.RecordedChanges + changes.Count <= MaxChangesPerTransaction
            && IsAdjacentBatch(intent, previous.TrailingBatch.ToList(), changes);

        if (canCoalesce)
        {
            var previous2 = _undos[^1];
            previous2.LastBatchLen = changes.Count;
            previous2.RecordedChanges += changes.Count;
            // Adjacent single-cursor keystrokes form one contiguous insertion; keep it as ONE change so undo replays a single edit.
            if (intent == EditIntent.Typing && changes.Count == 1 && previous2.Changes.Count > 0)
            {
                var change = changes[0];
                var last = previous2.Changes[^1];
                var keep = change.OldRange.Start - last.NewRange.Start;
                var newText = last.NewText[..Math.Min(Math.Max(keep, 0), last.NewText.Length)] + change.NewText;
                previous2.Changes[^1] = last with
                {
                    NewText = newText,
                    NewRange = new TextSelection(last.NewRange.Start, change.NewRange.End),
                };
                return;
            }
            previous2.Changes.AddRange(changes);
            return;
        }

        if (_undos.Count >= MaxUndoTransactions)
        {
            _undos.RemoveAt(0);
        }
        _undos.Add(new Transaction
        {
            Intent = intent,
            LastBatchLen = changes.Count,
            RecordedChanges = changes.Count,
            Changes = changes,
        });
        _coalescingBoundary = intent == EditIntent.Atomic;
    }

    /// <summary>Records the cursors around the transaction being built (or the most recent one). A transaction keeps the cursors it was entered with.</summary>
    public void RecordSelections(IEnumerable<CursorSelection> before, IEnumerable<CursorSelection> after)
    {
        if (_ignoring)
        {
            return;
        }
        RecordSelectionsBefore(before.Select(s => s.Clone()).ToList());
        RecordSelectionsAfter(after.Select(s => s.Clone()).ToList());
    }

    public void RecordAutoClosedPairs(object before, object after)
    {
        if (_ignoring)
        {
            return;
        }
        if (_pending is { } p) p.AutoClosedPairsBefore ??= before;
        else if (_undos.Count > 0) _undos[^1].AutoClosedPairsBefore ??= before;
        RecordAutoClosedPairsAfter(after);
    }

    public void RecordAutoClosedPairsAfter(object after)
    {
        if (_ignoring)
        {
            return;
        }
        if (_pending is { } p) p.AutoClosedPairsAfter = after;
        else if (_undos.Count > 0) _undos[^1].AutoClosedPairsAfter = after;
    }

    private void RecordSelectionsBefore(List<CursorSelection> before)
    {
        if (_pending is { } p) p.SelectionsBefore ??= before;
        else if (_undos.Count > 0) _undos[^1].SelectionsBefore ??= before;
    }

    private void RecordSelectionsAfter(List<CursorSelection> after)
    {
        if (_pending is { } p) p.SelectionsAfter = after;
        else if (_undos.Count > 0) _undos[^1].SelectionsAfter = after;
    }

    /// <summary>Starts a new undo entry for the next edit (cursor moves, selection changes, ...). Never closes a bracket the caller still owns.</summary>
    public void BreakTransactionCoalescing()
    {
        if (_depth == 0)
        {
            CommitAllTransactions();
        }
        _coalescingBoundary = true;
    }

    private void CommitAllTransactions()
    {
        if (_depth == 0)
        {
            return;
        }
        _depth = 1;
        CommitTransaction();
    }

    public void Clear()
    {
        _undos.Clear();
        _redos.Clear();
        _depth = 0;
        _pending = null;
        _pendingIntent = null;
        _coalescingBoundary = false;
    }

    public Replay? Undo()
    {
        CommitAllTransactions();
        if (_undos.Count == 0)
        {
            return null;
        }
        var t = _undos[^1];
        _undos.RemoveAt(_undos.Count - 1);
        var changes = new List<TextChange>(t.Changes);
        changes.Reverse();
        var replay = new Replay(changes, t.SelectionsBefore?.Select(s => s.Clone()).ToList(), t.AutoClosedPairsBefore);
        _redos.Add(t);
        _coalescingBoundary = true;
        return replay;
    }

    public Replay? Redo()
    {
        CommitAllTransactions();
        if (_redos.Count == 0)
        {
            return null;
        }
        var t = _redos[^1];
        _redos.RemoveAt(_redos.Count - 1);
        var replay = new Replay(new List<TextChange>(t.Changes), t.SelectionsAfter?.Select(s => s.Clone()).ToList(), t.AutoClosedPairsAfter);
        _undos.Add(t);
        _coalescingBoundary = true;
        return replay;
    }

    /// <summary>True when a chain of changes, each rewriting the region the previous produced, leaves the document as found.</summary>
    private static bool IsNoopBatch(List<TextChange> changes)
    {
        if (changes.Any(c => c.TokenDelta is not null))
        {
            return false;
        }
        var first = changes[0];
        var last = first;
        for (var i = 1; i < changes.Count; i++)
        {
            var c = changes[i];
            if (last.NewRange.Start != c.OldRange.Start || last.NewRange.End != c.OldRange.End)
            {
                return false;
            }
            last = c;
        }
        return first.OldRange.Start == last.NewRange.Start
            && first.OldRange.End == last.NewRange.End
            && first.OldText == last.NewText;
    }

    /// <summary>True when every change in <paramref name="current"/> continues the change at the same position in <paramref name="previous"/>.</summary>
    private static bool IsAdjacentBatch(EditIntent intent, List<TextChange> previous, List<TextChange> current)
    {
        if (previous.Count != current.Count)
        {
            return false;
        }
        // A batch applies from the highest offset down, so each change is shifted by the ones after it before the next batch lines up.
        var shifts = new int[previous.Count];
        var shift = 0;
        for (var i = previous.Count - 1; i >= 0; i--)
        {
            shifts[i] = shift;
            shift += previous[i].NewText.Length - previous[i].OldText.Length;
        }
        for (var i = 0; i < previous.Count; i++)
        {
            if (!IsAdjacent(intent, previous[i].Shifted(shifts[i]), current[i]))
            {
                return false;
            }
        }
        return true;
    }

    private static bool IsAdjacent(EditIntent intent, TextChange previous, TextChange current)
    {
        if (previous.TokenDelta is not null || current.TokenDelta is not null)
        {
            return false;
        }
        return intent switch
        {
            EditIntent.Typing =>
                previous.OldRange.IsEmpty
                && previous.NewText.IndexOfAny(new[] { '\n', '\r' }) < 0
                && current.NewText.IndexOfAny(new[] { '\n', '\r' }) < 0
                && previous.NewRange.Start <= current.OldRange.Start
                && previous.NewRange.End == current.OldRange.End,
            EditIntent.Backspace =>
                previous.NewText.Length == 0 && current.NewText.Length == 0 && current.OldRange.End == previous.OldRange.Start,
            EditIntent.DeleteForward =>
                previous.NewText.Length == 0 && current.NewText.Length == 0 && current.OldRange.Start == previous.OldRange.Start,
            _ => false,
        };
    }
}
