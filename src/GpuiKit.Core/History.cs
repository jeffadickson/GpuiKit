namespace GpuiKit.Core;

/// <summary>
/// A browser-style linear trail with a current entry. Port of <c>history.rs</c>.
/// Entries before the current one can be revisited with <see cref="Back"/>, and entries left
/// behind by going back can be restored with <see cref="Forward"/>. Pushing after going back
/// starts a new branch and drops the forward entries.
/// </summary>
public sealed class History<T>
{
    private readonly List<T> _entries = new();
    private readonly List<T> _forwardEntries = new(); // last element = nearest forward entry
    private int _maxEntries = 1000;

    /// <summary>
    /// Sets the maximum number of root-to-current entries to keep (default 1000). Lowering the
    /// limit immediately removes the oldest entries. Mutates and returns this instance
    /// (Rust consumes and returns by value).
    /// </summary>
    public History<T> MaxEntries(int maxEntries)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxEntries);
        _maxEntries = maxEntries;
        EnforceMaxEntries();
        return this;
    }

    public void Push(T entry)
    {
        _forwardEntries.Clear();
        if (_maxEntries == 0)
        {
            return;
        }
        _entries.Add(entry);
        EnforceMaxEntries();
    }

    public Option<T> Current => _entries.Count > 0 ? Option.Some(_entries[^1]) : Option<T>.None;

    public void ReplaceCurrent(T entry)
    {
        if (_entries.Count > 0)
        {
            _entries[^1] = entry;
        }
        else
        {
            Push(entry);
        }
    }

    /// <summary>Removes and returns the current entry without changing the forward branch.</summary>
    public Option<T> RemoveCurrent()
    {
        if (_entries.Count == 0)
        {
            return Option<T>.None;
        }
        var last = _entries[^1];
        _entries.RemoveAt(_entries.Count - 1);
        return Option.Some(last);
    }

    public bool CanBack => _entries.Count > 1;

    public bool CanForward => _forwardEntries.Count > 0;

    public Option<T> Back()
    {
        if (_entries.Count <= 1)
        {
            return Option<T>.None;
        }
        _forwardEntries.Add(_entries[^1]);
        _entries.RemoveAt(_entries.Count - 1);
        return Current;
    }

    public Option<T> Forward()
    {
        if (_maxEntries == 0 || _forwardEntries.Count == 0)
        {
            return Option<T>.None;
        }
        var entry = _forwardEntries[^1];
        _forwardEntries.RemoveAt(_forwardEntries.Count - 1);
        _entries.Add(entry);
        EnforceMaxEntries();
        return Current;
    }

    /// <summary>Entries from the root to the current entry (live view).</summary>
    public IReadOnlyList<T> Entries => _entries;

    /// <summary>Forward entries from the nearest to the furthest (snapshot).</summary>
    public IReadOnlyList<T> ForwardEntries
    {
        get
        {
            var copy = new List<T>(_forwardEntries);
            copy.Reverse();
            return copy;
        }
    }

    /// <summary>Keeps only entries accepted by <paramref name="keep"/>, on both sides of the current position.</summary>
    public void Retain(Func<T, bool> keep)
    {
        _entries.RemoveAll(e => !keep(e));
        _forwardEntries.RemoveAll(e => !keep(e));
    }

    public void Clear()
    {
        _entries.Clear();
        _forwardEntries.Clear();
    }

    private void EnforceMaxEntries()
    {
        var excess = Math.Max(0, _entries.Count - _maxEntries);
        if (excess > 0)
        {
            _entries.RemoveRange(0, excess);
        }
    }
}
