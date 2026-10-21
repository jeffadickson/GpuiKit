namespace GpuiKit.Core;

/// <summary>
/// A history of grouped undo transactions. Port of <c>undo_history.rs</c>.
/// </summary>
public sealed class UndoHistory<T>
{
    private readonly List<List<T>> _undos = new();
    private readonly List<List<T>> _redos = new();
    private readonly Func<long> _clockMs;
    private long? _lastChangedAt;
    private int _maxUndos = 1000;
    private TimeSpan? _groupInterval;
    private bool _grouping;

    /// <summary>Creates a history using <see cref="Environment.TickCount64"/> (monotonic ms) as the clock.</summary>
    public UndoHistory() : this(() => Environment.TickCount64)
    {
    }

    /// <param name="clockMs">Monotonic clock in milliseconds; injectable for tests.</param>
    public UndoHistory(Func<long> clockMs)
    {
        _clockMs = clockMs ?? throw new ArgumentNullException(nameof(clockMs));
    }

    /// <summary>Sets the max number of transactions (default 1000). Lowering evicts the oldest immediately.</summary>
    public UndoHistory<T> MaxUndos(int maxUndos)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxUndos);
        _maxUndos = maxUndos;
        EnforceMaxUndos();
        return this;
    }

    /// <summary>
    /// Sets the interval in which consecutive changes are grouped. A successful undo or redo ends
    /// timed grouping. Explicit grouping is independent.
    /// </summary>
    public UndoHistory<T> GroupInterval(TimeSpan groupInterval)
    {
        _groupInterval = groupInterval;
        return this;
    }

    public void StartGrouping() => _grouping = true;

    public void EndGrouping() => _grouping = false;

    /// <summary>Whether history recording is currently ignored.</summary>
    public bool IsIgnoring { get; set; }

    public void Push(T item)
    {
        if (IsIgnoring || _maxUndos == 0)
        {
            return;
        }

        var now = _clockMs();
        var groupWithPrevious = _grouping
            || (_lastChangedAt is { } last
                && _groupInterval is { } interval
                && TimeSpan.FromMilliseconds(now - last) <= interval);

        if (groupWithPrevious && _undos.Count > 0)
        {
            _undos[^1].Add(item);
        }
        else
        {
            _undos.Add(new List<T> { item });
            EnforceMaxUndos();
        }

        _lastChangedAt = now;
        _redos.Clear();
    }

    /// <summary>Undoes the latest transaction, returning changes newest first; null when empty.</summary>
    public IReadOnlyList<T>? Undo()
    {
        if (_undos.Count == 0)
        {
            return null;
        }
        var transaction = _undos[^1];
        _undos.RemoveAt(_undos.Count - 1);
        var changes = new List<T>(transaction);
        changes.Reverse();
        _redos.Add(transaction);
        _lastChangedAt = null;
        return changes;
    }

    /// <summary>Redoes the latest undone transaction, returning changes oldest first; null when unavailable.</summary>
    public IReadOnlyList<T>? Redo()
    {
        if (_maxUndos == 0 || _redos.Count == 0)
        {
            return null;
        }
        var transaction = _redos[^1];
        _redos.RemoveAt(_redos.Count - 1);
        var changes = new List<T>(transaction);
        _undos.Add(transaction);
        EnforceMaxUndos();
        _lastChangedAt = null;
        return changes;
    }

    public bool CanUndo => _undos.Count > 0;

    public bool CanRedo => _redos.Count > 0;

    public void Clear()
    {
        _undos.Clear();
        _redos.Clear();
        _lastChangedAt = null;
    }

    private void EnforceMaxUndos()
    {
        var excess = Math.Max(0, _undos.Count - _maxUndos);
        if (excess > 0)
        {
            _undos.RemoveRange(0, excess);
        }
    }
}
