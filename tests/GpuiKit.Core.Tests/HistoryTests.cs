using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// One-to-one with #[test] fns in crates/base/src/history.rs.
public class HistoryTests
{
    private static Option<int> Some(int v) => Option.Some(v);

    [Fact]
    public void NavigationMovesBetweenEntriesWithoutBackingPastTheRoot()
    {
        var history = new History<int>().MaxEntries(3);
        history.Push(1);
        history.Push(2);
        history.Push(3);

        Assert.Equal(Some(3), history.Current);
        Assert.Equal(Some(2), history.Back());
        Assert.Equal(Some(1), history.Back());
        Assert.Equal(Option<int>.None, history.Back());
        Assert.Equal(Some(2), history.Forward());
        Assert.Equal(new[] { 1, 2 }, history.Entries);
        Assert.Equal(new[] { 2, 1 }, history.Entries.Reverse());
        Assert.Equal(new[] { 3 }, history.ForwardEntries);
        Assert.True(history.CanBack);
        Assert.True(history.CanForward);
    }

    [Fact]
    public void PushingAfterBackTruncatesTheForwardBranch()
    {
        var history = new History<int>();
        history.Push(1);
        history.Push(2);
        history.Push(3);
        Assert.Equal(Some(2), history.Back());

        history.Push(4);

        Assert.Equal(new[] { 1, 2, 4 }, history.Entries);
        Assert.False(history.CanForward);
        Assert.Equal(Option<int>.None, history.Forward());
    }

    [Fact]
    public void RepeatedEntriesPreserveEveryNavigationStep()
    {
        var history = new History<int>();
        history.Push(1);
        history.Push(2);
        history.Push(1);

        Assert.Equal(new[] { 1, 2, 1 }, history.Entries);
        Assert.Equal(Some(2), history.Back());
        Assert.Equal(Some(1), history.Back());
    }

    [Fact]
    public void MaxEntriesEvictsTheOldestEntry()
    {
        var history = new History<int>().MaxEntries(2);
        history.Push(1);
        history.Push(2);
        history.Push(3);

        Assert.Equal(new[] { 2, 3 }, history.Entries);
        Assert.Equal(Some(2), history.Back());
        Assert.Equal(Option<int>.None, history.Back());
    }

    [Fact]
    public void LoweringMaxEntriesTruncatesPopulatedEntriesAndCapsForwardRestores()
    {
        var history = new History<int>();
        history.Push(1);
        history.Push(2);
        history.Push(3);
        Assert.Equal(Some(2), history.Back());

        history = history.MaxEntries(1);

        Assert.Equal(new[] { 2 }, history.Entries);
        Assert.Equal(Some(3), history.Forward());
        Assert.Equal(new[] { 3 }, history.Entries);
        Assert.Equal(Option<int>.None, history.Back());
    }

    [Fact]
    public void ZeroMaxEntriesRetainsNothing()
    {
        var history = new History<int>().MaxEntries(0);
        history.Push(1);

        Assert.Equal(Option<int>.None, history.Current);
        Assert.Empty(history.Entries);
        Assert.False(history.CanBack);
        Assert.False(history.CanForward);
    }

    [Fact]
    public void ReplaceCurrentUpdatesInPlaceAndPushesWhenEmpty()
    {
        var history = new History<int>();
        history.ReplaceCurrent(1);
        history.Push(2);
        history.ReplaceCurrent(3);

        Assert.Equal(new[] { 1, 3 }, history.Entries);
    }

    [Fact]
    public void RemoveCurrentPreservesForwardEntries()
    {
        var history = new History<int>();
        history.Push(1);
        history.Push(2);
        history.Push(3);
        Assert.Equal(Some(2), history.Back());

        Assert.Equal(Some(2), history.RemoveCurrent());

        Assert.Equal(Some(1), history.Current);
        Assert.Equal(new[] { 3 }, history.ForwardEntries);
        Assert.Equal(Some(3), history.Forward());
    }

    [Fact]
    public void RetainFiltersBackAndForwardEntriesWithoutReordering()
    {
        var history = new History<int>();
        for (var entry = 1; entry <= 8; entry++)
        {
            history.Push(entry);
        }
        history.Back();
        history.Back();
        history.Back();
        history.Back();

        history.Retain(entry => entry % 2 == 0);

        Assert.Equal(new[] { 2, 4 }, history.Entries);
        Assert.Equal(new[] { 6, 8 }, history.ForwardEntries);
        Assert.Equal(Some(6), history.Forward());
        Assert.Equal(Some(8), history.Forward());
    }

    [Fact]
    public void ClearRemovesBackAndForwardEntries()
    {
        var history = new History<int>();
        history.Push(1);
        history.Push(2);
        history.Back();

        history.Clear();

        Assert.Equal(Option<int>.None, history.Current);
        Assert.Empty(history.Entries);
        Assert.Empty(history.ForwardEntries);
        Assert.False(history.CanBack);
        Assert.False(history.CanForward);
    }
}
