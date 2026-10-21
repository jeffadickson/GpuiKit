using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Ports of the #[test] fns in input/base/cursor.rs (7 of 8; the Position line/column test needs the input module's Position type)
// and input/base/undo_manager.rs (8). Offsets are UTF-16 units; the tests use ASCII so they agree with Rust byte offsets.
public class TextEditingTests
{
    private static TextChange Typing(int offset, string text)
    {
        var end = offset + text.Length;
        return TextChange.Of(offset, offset, "", offset, end, text);
    }

    // ---- cursor.rs ----

    [Fact]
    public void SelectionKeepsItsPublicRangeApi()
    {
        var selection = new TextSelection(2, 5);
        Assert.Equal(new TextSelection(2, 5), selection);
        Assert.Equal(3, selection.Length);
        Assert.True(selection.Contains(2));
        Assert.False(selection.Contains(5));   // half-open
    }

    [Fact]
    public void TestCursorOffsetReversed()
    {
        var sel = new CursorSelection(new CursorId(0), 5, 10);
        Assert.Equal(10, sel.CursorOffset);
        sel.Reversed = true;
        Assert.Equal(5, sel.CursorOffset);
    }

    [Fact]
    public void TestPlaceAt()
    {
        var sel = new CursorSelection(new CursorId(0), 5, 10) { Reversed = true };
        sel.PlaceAt(7, (12f, 3));
        Assert.Equal(7, sel.Start);
        Assert.Equal(7, sel.End);
        Assert.True(sel.IsCollapsed);
        Assert.False(sel.Reversed);
        Assert.Equal((12f, 3), sel.ColumnAnchor);
    }

    [Fact]
    public void TestSelectionsNeverEmpty()
    {
        var selections = new Selections();
        Assert.Equal(1, selections.Count);
        Assert.Equal(new CursorId(0), selections.Active.Id);
        selections.ReplaceAll(Array.Empty<CursorSelection>());   // ignored
        Assert.Equal(1, selections.Count);
    }

    [Fact]
    public void TestSelectionsActiveMut()
    {
        var selections = new Selections();
        selections.Active.PlaceAt(4, null);
        Assert.Equal(4, selections.Active.CursorOffset);
    }

    [Fact]
    public void TestSelectionsMergeOverlapping()
    {
        var selections = new Selections();
        var id1 = selections.GenerateId();
        var id2 = selections.GenerateId();
        var id3 = selections.GenerateId();
        selections.ReplaceAll(new[]
        {
            new CursorSelection(id1, 0, 10),
            new CursorSelection(id2, 5, 15),    // overlaps the first
            new CursorSelection(id3, 20, 30),   // does not
        });

        selections.MergeOverlapping();

        Assert.Equal(2, selections.Count);
        Assert.Equal(id1, selections.Active.Id);
        Assert.Equal((0, 15), (selections.Active.Start, selections.Active.End));
        var ranges = selections.Items.Select(s => (s.Start, s.End)).ToList();
        Assert.Contains((0, 15), ranges);
        Assert.Contains((20, 30), ranges);
    }

    [Fact]
    public void MergingPreservesTheActiveSelectionDirection()
    {
        var selections = new Selections();
        var activeId = selections.GenerateId();
        var otherId = selections.GenerateId();
        var active = new CursorSelection(activeId, 5, 15) { Reversed = true };
        var other = new CursorSelection(otherId, 0, 10);
        selections.ReplaceAll(new[] { active, other });

        selections.MergeOverlapping();

        Assert.Equal(activeId, selections.Active.Id);
        Assert.True(selections.Active.Reversed);
    }

    // ---- undo_manager.rs ----

    [Fact]
    public void AdjacentTypingTransactionsCoalesce()
    {
        var m = new UndoManager();
        m.RecordTransaction(Typing(0, "a"), EditIntent.Typing);
        m.RecordTransaction(Typing(1, "b"), EditIntent.Typing);

        // The run is kept as one insertion, so undo replays a single change.
        Assert.Equal(new[] { Typing(0, "ab") }, m.Undo()!.Changes);
        Assert.Null(m.Undo());
    }

    [Fact]
    public void ExplicitTransactionCollectsMultipleChanges()
    {
        var m = new UndoManager();
        m.BeginTransaction();
        m.RecordTransaction(Typing(0, "a"), EditIntent.Typing);
        m.RecordTransaction(Typing(1, "b"), EditIntent.Typing);
        m.CommitTransaction();

        var transaction = m.Undo()!.Changes;
        Assert.Equal(2, transaction.Count);
        Assert.Equal("b", transaction[0].NewText);
        Assert.Equal("a", transaction[1].NewText);
        Assert.Null(m.Undo());
    }

    [Fact]
    public void NestedTransactionsCommitAsOneEntry()
    {
        var m = new UndoManager();
        m.BeginTransaction();
        m.RecordTransaction(Typing(0, "a"), EditIntent.Typing);
        m.BeginTransaction();
        m.RecordTransaction(Typing(1, "b"), EditIntent.Typing);
        m.CommitTransaction();
        Assert.False(m.HasUndos);                        // the inner bracket does not close the transaction
        m.RecordTransaction(Typing(2, "c"), EditIntent.Typing);
        m.CommitTransaction();

        Assert.Equal(3, m.Undo()!.Changes.Count);
        Assert.Null(m.Undo());
    }

    [Fact]
    public void BatchesOfTheSameShapeAndIntentCoalesce()
    {
        var m = new UndoManager();

        // Two cursors typing "a" then "b": a batch applies from the highest offset down, and the second burst sees the shifted offsets.
        m.BeginTransactionWith(EditIntent.Typing);
        m.RecordTransaction(Typing(5, "a"), EditIntent.Typing);
        m.RecordTransaction(Typing(0, "a"), EditIntent.Typing);
        m.CommitTransaction();
        m.BeginTransactionWith(EditIntent.Typing);
        m.RecordTransaction(Typing(7, "b"), EditIntent.Typing);
        m.RecordTransaction(Typing(1, "b"), EditIntent.Typing);
        m.CommitTransaction();

        Assert.Equal(4, m.Undo()!.Changes.Count);
        Assert.Null(m.Undo());
    }

    [Fact]
    public void ABatchDoesNotCoalesceIntoADifferentlyShapedOne()
    {
        var m = new UndoManager();
        m.BeginTransactionWith(EditIntent.Typing);
        m.RecordTransaction(Typing(5, "a"), EditIntent.Typing);
        m.RecordTransaction(Typing(0, "a"), EditIntent.Typing);
        m.CommitTransaction();
        // One cursor left: a single change cannot continue a two-cursor batch.
        m.RecordTransaction(Typing(1, "b"), EditIntent.Typing);

        Assert.Single(m.Undo()!.Changes);
        Assert.Equal(2, m.Undo()!.Changes.Count);
    }

    [Fact]
    public void AnAtomicBatchNeverCoalesces()
    {
        var m = new UndoManager();
        m.BeginTransaction();
        m.RecordTransaction(Typing(0, "a"), EditIntent.Typing);
        m.CommitTransaction();
        m.RecordTransaction(Typing(1, "b"), EditIntent.Typing);

        Assert.Single(m.Undo()!.Changes);
        Assert.Single(m.Undo()!.Changes);
    }

    [Fact]
    public void LimitsTheNumberOfRetainedTransactions()
    {
        var m = new UndoManager();
        for (var offset = 0; offset < 1100; offset++)
        {
            m.RecordTransaction(Typing(offset, "a"), EditIntent.Atomic);
        }
        for (var i = 0; i < UndoManager.MaxUndoTransactions; i++)
        {
            Assert.NotNull(m.Undo());
        }
        Assert.Null(m.Undo());
    }

    [Fact]
    public void SplitsACoalescedTransactionBeforeItsChangeListGrowsTooLarge()
    {
        var m = new UndoManager();
        for (var offset = 0; offset < 1100; offset++)
        {
            m.RecordTransaction(Typing(offset, "a"), EditIntent.Typing);
        }
        // Each run is merged into one insertion, but the split still happens after the same number of keystrokes.
        Assert.Equal(new[] { Typing(UndoManager.MaxChangesPerTransaction, new string('a', 100)) }, m.Undo()!.Changes);
        Assert.Equal(new[] { Typing(0, new string('a', UndoManager.MaxChangesPerTransaction)) }, m.Undo()!.Changes);
        Assert.Null(m.Undo());
    }

    // ---- Extra (no Rust counterpart) ----

    [Fact]
    public void BackspaceRunsCoalesceGoingBackwards()
    {
        var m = new UndoManager();
        // Deleting "c" at 2..3 then "b" at 1..2 then "a" at 0..1.
        m.RecordTransaction(TextChange.Of(2, 3, "c", 2, 2, ""), EditIntent.Backspace);
        m.RecordTransaction(TextChange.Of(1, 2, "b", 1, 1, ""), EditIntent.Backspace);
        m.RecordTransaction(TextChange.Of(0, 1, "a", 0, 0, ""), EditIntent.Backspace);
        Assert.Equal(3, m.Undo()!.Changes.Count);
        Assert.Null(m.Undo());
    }

    [Fact]
    public void DeleteForwardRunsCoalesceAtTheSameOffset()
    {
        var m = new UndoManager();
        m.RecordTransaction(TextChange.Of(2, 3, "c", 2, 2, ""), EditIntent.DeleteForward);
        m.RecordTransaction(TextChange.Of(2, 3, "d", 2, 2, ""), EditIntent.DeleteForward);
        Assert.Equal(2, m.Undo()!.Changes.Count);
        Assert.Null(m.Undo());
    }

    [Fact]
    public void TypingAcrossANewlineStartsANewEntry()
    {
        var m = new UndoManager();
        m.RecordTransaction(Typing(0, "a"), EditIntent.Typing);
        m.RecordTransaction(Typing(1, "\n"), EditIntent.Typing);
        Assert.Single(m.Undo()!.Changes);
        Assert.Single(m.Undo()!.Changes);
    }

    [Fact]
    public void BreakingCoalescingStartsANewEntry()
    {
        var m = new UndoManager();
        m.RecordTransaction(Typing(0, "a"), EditIntent.Typing);
        m.BreakTransactionCoalescing();
        m.RecordTransaction(Typing(1, "b"), EditIntent.Typing);
        Assert.Equal(2, m.UndoCount);
    }

    [Fact]
    public void ANoOpChangeIsDroppedAndBreaksCoalescing()
    {
        var m = new UndoManager();
        m.RecordTransaction(Typing(0, "a"), EditIntent.Typing);
        Assert.False(m.RecordTransaction(TextChange.Of(1, 1, "", 1, 1, ""), EditIntent.Typing));
        m.RecordTransaction(Typing(1, "b"), EditIntent.Typing);
        Assert.Equal(2, m.UndoCount);
    }

    [Fact]
    public void ATypedThenCancelledCompositionLeavesNoUndoEntry()
    {
        var m = new UndoManager();
        m.BeginTransaction();
        m.RecordTransaction(TextChange.Of(0, 0, "", 0, 2, "ab"), EditIntent.Typing);
        m.RecordTransaction(TextChange.Of(0, 2, "ab", 0, 0, ""), EditIntent.Typing);
        m.CommitTransaction();
        Assert.False(m.HasUndos);
    }

    [Fact]
    public void RedoReplaysInOrderAndANewEditClearsIt()
    {
        var m = new UndoManager();
        m.RecordTransaction(Typing(0, "a"), EditIntent.Atomic);
        m.RecordTransaction(Typing(1, "b"), EditIntent.Atomic);
        m.Undo();
        Assert.Equal(new[] { Typing(1, "b") }, m.Redo()!.Changes);
        m.Undo();
        m.RecordTransaction(Typing(1, "z"), EditIntent.Atomic);
        Assert.Null(m.Redo());
    }

    [Fact]
    public void SelectionsRoundTripThroughUndoAndRedo()
    {
        var m = new UndoManager();
        var before = new[] { new CursorSelection(new CursorId(0), 0, 0) };
        var after = new[] { new CursorSelection(new CursorId(0), 1, 1) };
        m.RecordTransaction(Typing(0, "a"), EditIntent.Atomic);
        m.RecordSelections(before, after);
        before[0].PlaceAt(99, null);                       // later mutation must not leak into the snapshot
        Assert.Equal(0, m.Undo()!.Selections![0].Start);
        Assert.Equal(1, m.Redo()!.Selections![0].Start);
    }

    [Fact]
    public void IgnoringDropsEditsAndFlushesAnOpenBracket()
    {
        var m = new UndoManager();
        m.BeginTransaction();
        m.RecordTransaction(Typing(0, "a"), EditIntent.Typing);
        m.IsIgnoring = true;                               // flushes the open bracket
        Assert.False(m.HasOpenTransaction);
        Assert.Equal(1, m.UndoCount);
        Assert.False(m.RecordTransaction(Typing(1, "b"), EditIntent.Typing));
        m.IsIgnoring = false;
    }

    [Fact]
    public void PendingIntentIsTakenOnce()
    {
        var m = new UndoManager();
        m.SetPendingIntent(EditIntent.Backspace);
        Assert.Equal(EditIntent.Backspace, m.TakePendingIntent());
        Assert.Null(m.TakePendingIntent());
    }

    [Fact]
    public void ShiftedClampsAtZero()
    {
        var c = TextChange.Of(1, 2, "x", 1, 3, "yy").Shifted(-5);
        Assert.Equal(new TextSelection(0, 0), c.OldRange);
        Assert.Equal(new TextSelection(0, 0), c.NewRange);
    }
}
