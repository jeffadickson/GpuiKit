using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// One-to-one with #[test] fns in crates/base/src/undo_history.rs. All time-based tests use a
// fake clock (the Rust tests use a 60s interval and rely on the real clock not advancing 60s).
public class UndoHistoryTests
{
    private sealed class FakeClock
    {
        public long Now;
        public long Read() => Now;
    }

    private static UndoHistory<int> New(FakeClock? clock = null) =>
        new((clock ?? new FakeClock()).Read);

    [Fact]
    public void ExplicitGroupingUndoesNewestFirstAndRedoesOldestFirst()
    {
        var history = New();
        history.StartGrouping();
        history.Push(1);
        history.Push(2);
        history.Push(3);
        history.EndGrouping();

        Assert.Equal(new[] { 3, 2, 1 }, history.Undo());
        Assert.Equal(new[] { 1, 2, 3 }, history.Redo());
    }

    [Fact]
    public void UngroupedPushesFormSeparateTransactions()
    {
        var history = New();
        history.Push(1);
        history.Push(2);

        Assert.Equal(new[] { 2 }, history.Undo());
        Assert.Equal(new[] { 1 }, history.Undo());
    }

    [Fact]
    public void GroupIntervalCombinesImmediatePushes()
    {
        var history = New().GroupInterval(TimeSpan.FromSeconds(60));
        history.Push(1);
        history.Push(2);

        Assert.Equal(new[] { 2, 1 }, history.Undo());
    }

    [Fact]
    public void UndoBreaksTimedGroupingAcrossTheBranchBoundary()
    {
        var history = New();
        history.Push(1);
        history.Push(2);
        history = history.GroupInterval(TimeSpan.FromSeconds(60));
        Assert.Equal(new[] { 2 }, history.Undo());

        history.Push(3);

        Assert.Equal(new[] { 3 }, history.Undo());
        Assert.Equal(new[] { 1 }, history.Undo());
    }

    [Fact]
    public void RedoBreaksTimedGroupingAcrossTheBranchBoundary()
    {
        var history = New();
        history.Push(1);
        history.Push(2);
        Assert.Equal(new[] { 2 }, history.Undo());
        Assert.Equal(new[] { 2 }, history.Redo());
        history = history.GroupInterval(TimeSpan.FromSeconds(60));

        history.Push(3);

        Assert.Equal(new[] { 3 }, history.Undo());
        Assert.Equal(new[] { 2 }, history.Undo());
        Assert.Equal(new[] { 1 }, history.Undo());
    }

    [Fact]
    public void ExplicitGroupingStillAppendsAfterUndo()
    {
        var history = New();
        history.Push(1);
        history.Push(2);
        Assert.Equal(new[] { 2 }, history.Undo());

        history.StartGrouping();
        history.Push(3);
        history.EndGrouping();

        Assert.Equal(new[] { 3, 1 }, history.Undo());
    }

    [Fact]
    public void ANewPushClearsRedo()
    {
        var history = New();
        history.Push(1);
        history.Push(2);
        Assert.Equal(new[] { 2 }, history.Undo());

        history.Push(3);

        Assert.False(history.CanRedo);
        Assert.Null(history.Redo());
    }

    [Fact]
    public void IgnoringDropsPushes()
    {
        var history = New();
        history.IsIgnoring = true;
        history.Push(1);

        Assert.True(history.IsIgnoring);
        Assert.False(history.CanUndo);
        Assert.Null(history.Undo());
    }

    [Fact]
    public void ClearClearsBothDirections()
    {
        var history = New();
        history.Push(1);
        history.Undo();

        history.Clear();

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
    }

    [Fact]
    public void MaxUndosEvictsTheOldestTransaction()
    {
        var history = New().MaxUndos(2);
        history.Push(1);
        history.Push(2);
        history.Push(3);

        Assert.Equal(new[] { 3 }, history.Undo());
        Assert.Equal(new[] { 2 }, history.Undo());
        Assert.Null(history.Undo());
    }

    [Fact]
    public void LoweringMaxUndosEvictsOldestPopulatedTransactionsImmediately()
    {
        var history = New();
        history.Push(1);
        history.Push(2);
        history.Push(3);

        history = history.MaxUndos(2);

        Assert.Equal(new[] { 3 }, history.Undo());
        Assert.Equal(new[] { 2 }, history.Undo());
        Assert.Null(history.Undo());
    }

    [Fact]
    public void RedoAfterLoweringMaxUndosPreservesTheCap()
    {
        var history = New();
        history.Push(1);
        history.Push(2);
        history.Push(3);
        Assert.Equal(new[] { 3 }, history.Undo());

        history = history.MaxUndos(1);
        Assert.Equal(new[] { 3 }, history.Redo());

        Assert.Equal(new[] { 3 }, history.Undo());
        Assert.Null(history.Undo());
    }

    [Fact]
    public void RedoAtZeroMaxUndosKeepsTheTransactionAvailable()
    {
        var history = New();
        history.Push(1);
        Assert.Equal(new[] { 1 }, history.Undo());

        history = history.MaxUndos(0);

        Assert.Null(history.Redo());
        Assert.True(history.CanRedo);
        history = history.MaxUndos(1);
        Assert.Equal(new[] { 1 }, history.Redo());
    }

    [Fact]
    public void ZeroMaxUndosRetainsNoTransactions()
    {
        var history = New().MaxUndos(0);
        history.Push(1);

        Assert.False(history.CanUndo);
        Assert.Null(history.Undo());
    }

    // ---- Extra tests (no Rust counterpart): fake-clock coverage of the timing rules. ----

    [Fact]
    public void PushWithinIntervalGroupsAndOutsideIntervalSplits()
    {
        var clock = new FakeClock();
        var history = New(clock).GroupInterval(TimeSpan.FromMilliseconds(500));

        history.Push(1);
        clock.Now = 400;
        history.Push(2); // 400ms after 1: grouped
        clock.Now = 400 + 501;
        history.Push(3); // 501ms after 2: new transaction

        Assert.Equal(new[] { 3 }, history.Undo());
        Assert.Equal(new[] { 2, 1 }, history.Undo());
    }

    [Fact]
    public void IntervalBoundaryIsInclusive()
    {
        var clock = new FakeClock();
        var history = New(clock).GroupInterval(TimeSpan.FromMilliseconds(500));

        history.Push(1);
        clock.Now = 500; // elapsed == interval; Rust uses <=
        history.Push(2);

        Assert.Equal(new[] { 2, 1 }, history.Undo());
    }

    [Fact]
    public void GroupingWindowSlidesFromTheLastPush()
    {
        var clock = new FakeClock();
        var history = New(clock).GroupInterval(TimeSpan.FromMilliseconds(500));

        history.Push(1);
        clock.Now = 400;
        history.Push(2);
        clock.Now = 800; // 800 after first, but only 400 after the last push
        history.Push(3);

        Assert.Equal(new[] { 3, 2, 1 }, history.Undo());
    }

    [Fact]
    public void ElapsedTimeDoesNotGroupWithoutAnInterval()
    {
        var history = New();
        history.Push(1);
        history.Push(2);

        Assert.Equal(new[] { 2 }, history.Undo());
    }

    [Fact]
    public void TimedGroupingNeverMergesIntoAnEmptyUndoStack()
    {
        var clock = new FakeClock();
        var history = New(clock).GroupInterval(TimeSpan.FromSeconds(60));
        history.Push(1);
        history.Undo(); // clears the timestamp and the undo stack
        history.Push(2);

        Assert.Equal(new[] { 2 }, history.Undo());
        Assert.Null(history.Undo());
    }
}
