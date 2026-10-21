using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Ports of the model-level #[gpui::test] fns in command/state.rs and #[test] in command/item.rs, run without a window.
// Selection after a query follows the Rust flow: set_query -> update_matches + reset_selection.
public class CommandModelTests
{
    private static CommandItem Item(string label, bool disabled = false, params string[] keywords) =>
        new() { Label = label, Disabled = disabled, Keywords = keywords };

    private static CommandEntry Group(string heading, params CommandItem[] items) =>
        new CommandEntry.Group(new CommandGroup(heading, items));

    private static List<CommandEntry> SuggestionEntries() => new()
    {
        Group("Suggestions", Item("Calendar"), Item("Search Emoji"), Item("Calculator", disabled: true)),
        new CommandEntry.Separator(),
        Group("Settings", Item("Profile"), Item("Billing")),
    };

    private static IndexPath P(int row, int section) => IndexPath.New(row).WithSection(section);

    [Fact]
    public void MatchesLabelAndKeywords()
    {
        var item = Item("Profile", false, "account", "user");
        Assert.True(item.Matches(""));
        Assert.True(item.Matches("PRO"));
        Assert.True(item.Matches("Account"));
        Assert.False(item.Matches("billing"));
    }

    [Fact]
    public void LabelIsOptionalForCustomContent()
    {
        Assert.Null(new CommandItem().Label);
        Assert.Equal("Calendar", new CommandItem { Label = "Calendar" }.Label);
        Assert.False(new CommandItem().Matches("x"));
    }

    [Fact]
    public void QueryHidesTheGroupsThatHaveNoMatch()
    {
        var model = new CommandModel(SuggestionEntries());
        Assert.Equal(5, model.MatchedCount);
        Assert.Equal(2, model.Rows.OfType<CommandRow.Heading>().Count());
        Assert.Single(model.Rows.OfType<CommandRow.SeparatorRow>());

        // "Bil" only matches an item of the second group, so the first group's heading and the separator between them both go.
        model.SetQuery("Bil");
        Assert.Equal(1, model.MatchedCount);
        Assert.Equal(P(1, 1), model.SelectedIndex);
        Assert.Empty(model.Rows.OfType<CommandRow.SeparatorRow>());
        Assert.IsType<CommandRow.Heading>(model.Rows[0]);
    }

    [Fact]
    public void AQueryThatMatchesNothingLeavesNoRows()
    {
        var model = new CommandModel(SuggestionEntries());
        model.SetQuery("zzz");
        Assert.Equal(0, model.MatchedCount);
        Assert.Empty(model.Rows);
        Assert.Null(model.SelectedIndex);
    }

    [Fact]
    public void FilterableOffKeepsEveryItemAndResetsTheHighlight()
    {
        var model = new CommandModel(SuggestionEntries()) { Filterable = false };
        model.SetEntries(SuggestionEntries());
        model.SetQuery("zzz");
        Assert.Equal(5, model.MatchedCount);
        Assert.Equal(P(0, 0), model.SelectedIndex);   // first enabled item
    }

    [Fact]
    public void KeywordsMatchWhenTheLabelDoesNot()
    {
        var model = new CommandModel(new[] { (CommandEntry)new CommandEntry.Item(Item("Profile", false, "account")) });
        model.SetQuery("account");
        Assert.Equal(1, model.MatchedCount);
    }

    [Fact]
    public void NonSearchableCommandKeepsEveryItem()
    {
        var model = new CommandModel(new CommandEntry[] { new CommandEntry.Item(Item("alpha")), new CommandEntry.Item(Item("beta")) }) { Searchable = false };
        model.SetEntries(new CommandEntry[] { new CommandEntry.Item(Item("alpha")), new CommandEntry.Item(Item("beta")) });
        model.SetQuery("missing");
        Assert.Equal(2, model.MatchedCount);
    }

    [Fact]
    public void FilteredUngroupedItemKeepsItsOriginalIndexPath()
    {
        var model = new CommandModel(new CommandEntry[]
        {
            new CommandEntry.Item(Item("alpha")), new CommandEntry.Item(Item("beta")), new CommandEntry.Item(Item("gamma")),
        });
        IndexPath? confirmed = null;
        model.Confirmed += (path, _) => confirmed = path;
        model.SetQuery("gamma");
        Assert.True(model.Confirm());
        Assert.Equal(P(2, 0), confirmed);
    }

    [Fact]
    public void InitiallyDisabledFirstItemSelectsAndConfirmsTheFirstEnabledItem()
    {
        var model = new CommandModel(new CommandEntry[] { new CommandEntry.Item(Item("disabled", true)), new CommandEntry.Item(Item("enabled")) });
        model.SetQuery("x");
        model.SetQuery("");                              // re-filter to trigger the reset
        IndexPath? confirmed = null;
        model.Confirmed += (path, _) => confirmed = path;
        Assert.Equal(P(1, 0), model.SelectedIndex);
        Assert.True(model.Confirm());
        Assert.Equal(P(1, 0), confirmed);
    }

    [Fact]
    public void AllDisabledItemsHaveNoSelectedIndexAndIgnoreEnter()
    {
        var model = new CommandModel(new CommandEntry[] { new CommandEntry.Item(Item("a", true)), new CommandEntry.Item(Item("b", true)) });
        model.SetQuery("x");
        model.SetQuery("");
        Assert.Null(model.SelectedIndex);
        Assert.False(model.Confirm());
    }

    [Fact]
    public void MovingTheHighlightSkipsDisabledItemsAndWraps()
    {
        var model = new CommandModel(SuggestionEntries());
        model.SetQuery("a"); model.SetQuery("");          // reset_selection
        Assert.Equal(P(0, 0), model.SelectedIndex);

        model.SelectBy(1);
        Assert.Equal(P(1, 0), model.SelectedIndex);

        // "Calculator" is disabled, so it is stepped over.
        model.SelectBy(1);
        Assert.Equal(P(0, 1), model.SelectedIndex);

        model.SelectBy(-1);
        Assert.Equal(P(1, 0), model.SelectedIndex);

        // Wraps around the end, skipping the disabled item again.
        model.SelectBy(-1);
        Assert.Equal(P(0, 0), model.SelectedIndex);
        model.SelectBy(-1);
        Assert.Equal(P(1, 1), model.SelectedIndex);
    }

    [Fact]
    public void OwnerCanSetAndClearSelectionByOriginalIndexPath()
    {
        var initiallyEmpty = new CommandModel();
        initiallyEmpty.SetSelectedIndex(null);
        initiallyEmpty.SetEntries(SuggestionEntries());
        Assert.Null(initiallyEmpty.SelectedIndex);

        var model = new CommandModel(SuggestionEntries());
        var target = P(1, 1);
        model.SetSelectedIndex(target);
        Assert.Equal(target, model.SelectedIndex);

        model.SetSelectedIndex(null);
        Assert.Null(model.SelectedIndex);

        model.SetEntries(SuggestionEntries());
        Assert.Null(model.SelectedIndex);

        model.SetQuery("calendar");
        model.SetSelectedIndex(target);                   // filtered out -> clears
        Assert.Null(model.SelectedIndex);
    }

    [Fact]
    public void ConfirmingADisabledItemDoesNothing()
    {
        var model = new CommandModel(new CommandEntry[] { new CommandEntry.Item(Item("enabled")), new CommandEntry.Item(Item("disabled", true)) });
        var confirmed = 0;
        model.Confirmed += (_, _) => confirmed++;
        Assert.Equal(2, model.MatchedCount);
        Assert.False(model.Confirm(1));
        Assert.Equal(0, confirmed);
    }

    // ---- Extra ----

    [Fact]
    public void SeparatorsDroppedWhenLeadingTrailingOrDoubled()
    {
        var model = new CommandModel(new CommandEntry[]
        {
            new CommandEntry.Separator(),
            new CommandEntry.Item(Item("a")),
            new CommandEntry.Separator(),
            new CommandEntry.Separator(),
            new CommandEntry.Item(Item("b")),
            new CommandEntry.Separator(),
        });
        Assert.Equal(new[] { "ItemRow", "SeparatorRow", "ItemRow" }, model.Rows.Select(r => r.GetType().Name));
    }

    [Fact]
    public void GroupSectionNumbersShiftWhenUngroupedItemsExist()
    {
        var withUngrouped = new CommandModel(new[] { (CommandEntry)new CommandEntry.Item(Item("u")), Group("G", Item("x")) });
        Assert.Equal(P(0, 1), withUngrouped.Matched[1].IndexPath);
        var groupsOnly = new CommandModel(new[] { Group("G", Item("x")) });
        Assert.Equal(P(0, 0), groupsOnly.Matched[0].IndexPath);
    }

    [Fact]
    public void CancelClearsTheQueryFirstThenLeaves()
    {
        var model = new CommandModel(SuggestionEntries());
        model.SetQuery("cal");
        Assert.True(model.Cancel());
        Assert.Equal("", model.Query);
        Assert.False(model.Cancel());
        var nonSearchable = new CommandModel(SuggestionEntries()) { Searchable = false };
        nonSearchable.SetQuery("x");
        Assert.False(nonSearchable.Cancel());
    }

    [Fact]
    public void SelectionEventFiresOnlyOnChangeAndHoverDoesNotScroll()
    {
        var model = new CommandModel(SuggestionEntries());
        model.SetQuery("a"); model.SetQuery("");
        var seen = new List<IndexPath>();
        model.Selected += seen.Add;
        model.SelectBy(1);
        Assert.Equal(new[] { P(1, 0) }, seen);
        var scrollBefore = model.PendingScroll;
        model.Hover(3);
        Assert.Equal(scrollBefore, model.PendingScroll);
        Assert.Equal(P(0, 1), model.SelectedIndex);
        model.Hover(3);
        Assert.Equal(2, seen.Count);
    }

    [Fact]
    public void QueryIsTrimmedForMatchingButStoredAsTyped()
    {
        var model = new CommandModel(SuggestionEntries());
        model.SetQuery("  cal  ");
        Assert.Equal(2, model.MatchedCount);              // Calendar, Calculator
        Assert.Equal("  cal  ", model.Query);
    }
}
