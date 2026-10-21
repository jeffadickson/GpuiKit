using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Ports of the model-level tests in tree.rs (4). The mouse click/drag tests depend on GPUI event simulation and are covered at control level.
public class TreeModelTests
{
    [Fact]
    public void ClonesShareStateAndAncestorsKeepNearestFirstOrder()
    {
        var leaf = new TreeItem("leaf", "Leaf");
        var branch = new TreeItem("branch", "Branch").Child(leaf.Clone());
        var root = new TreeItem("root", "Root").Child(branch.Clone());

        leaf.Clone().Disabled(true).Expanded(true);
        Assert.True(leaf.IsDisabled);
        Assert.True(leaf.IsExpanded);

        var ancestors = root.Ancestors("leaf")!;
        Assert.Equal(new[] { "branch", "root" }, ancestors.Select(i => i.Id));
    }

    [Fact]
    public void StateFlattensExpandedItemsAndResetsSelection()
    {
        var items = new[]
        {
            new TreeItem("src", "src").Expanded(true).Child(new TreeItem("src/lib.rs", "lib.rs")),
            new TreeItem("README.md", "README.md"),
        };
        var model = new TreeModel(items);
        Assert.Equal(3, model.Entries.Count);
        Assert.Equal(1, model.Entries[1].Depth);
        model.SetSelectedIndex(1);
        model.SetItems(new[] { new TreeItem("Cargo.toml", "Cargo.toml") });
        Assert.Null(model.SelectedIndex);
        Assert.Single(model.Entries);
    }

    [Fact]
    public void SelectingHiddenItemExpandsItsAncestors()
    {
        var target = new TreeItem("src/ui/tree.rs", "tree.rs");
        var root = new TreeItem("src", "src").Child(new TreeItem("src/ui", "ui").Child(target.Clone()));
        var model = new TreeModel(new[] { root });

        model.SetSelectedItem(target);
        Assert.Equal(3, model.Entries.Count);
        Assert.Equal("src/ui/tree.rs", model.SelectedItem!.Id);
    }

    [Fact]
    public void RevealingItemUnderLaterRootKeepsOtherSubtrees()
    {
        var guide = new TreeItem("docs/guide", "guide").Child(new TreeItem("docs/guide/a", "a"));
        var docs = new TreeItem("docs", "docs").Expanded(true).Child(guide);
        var ui = new TreeItem("src/ui", "ui").Child(new TreeItem("src/ui/tree.rs", "tree.rs"));
        var src = new TreeItem("src", "src").Child(ui);
        var model = new TreeModel(new[] { docs, src });

        Assert.Equal(3, model.Entries.Count);
        model.RevealItem("src/ui/tree.rs");
        Assert.Equal(
            new[] { ("docs", 0), ("docs/guide", 1), ("src", 0), ("src/ui", 1), ("src/ui/tree.rs", 2) },
            model.Entries.Select(e => (e.Item.Id, e.Depth)));
        Assert.True(model.Entries[0].IsFolder);
        Assert.Single(model.Entries[0].Item.Children);

        model.ToggleExpand(1);
        Assert.Equal(2, model.IndexOf("docs/guide/a"));
    }

    // ---- Extra (keyboard and events; behaviour read from the Rust action handlers) ----

    private static TreeModel Sample() => new(new[]
    {
        new TreeItem("a", "a").Child(new TreeItem("a1", "a1")),
        new TreeItem("b", "b"),
    });

    [Fact]
    public void ClickSelectsAndTogglesFoldersAndEmitsEvents()
    {
        var model = Sample();
        var events = new List<TreeEvent>();
        model.Changed += events.Add;
        model.Click(0);
        Assert.Equal(0, model.SelectedIndex);
        Assert.Equal(3, model.Entries.Count);                       // a expanded -> a, a1, b
        Assert.Equal(new TreeEvent.Expanded("a"), Assert.Single(events));
        model.Click(0);
        Assert.Equal(new TreeEvent.Collapsed("a"), events[1]);
        Assert.Equal(2, model.Entries.Count);
    }

    [Fact]
    public void DisabledEntriesIgnoreClicks()
    {
        var model = new TreeModel(new[] { new TreeItem("d", "d").Disabled(true).Child(new TreeItem("d1", "d1")) });
        model.Click(0);
        Assert.Null(model.SelectedIndex);
        Assert.Single(model.Entries);
    }

    [Fact]
    public void ArrowKeysWrapAndRequestScrollEdges()
    {
        var model = Sample();
        var scrolls = new List<(int, bool)>();
        model.ScrollRequested += (i, top) => scrolls.Add((i, top));
        model.Down();                                        // from nothing: acts like 0 -> 1
        Assert.Equal(1, model.SelectedIndex);
        model.Down();                                        // wraps
        Assert.Equal(0, model.SelectedIndex);
        model.Up();                                          // wraps to last
        Assert.Equal(1, model.SelectedIndex);
        Assert.Equal(new[] { (1, false), (0, false), (1, true) }, scrolls);
    }

    [Fact]
    public void LeftAndRightCollapseAndExpandOnlyWhenApplicable()
    {
        var model = Sample();
        model.SetSelectedIndex(0);
        Assert.False(model.Left());                          // already collapsed
        Assert.True(model.Right());
        Assert.False(model.Right());                         // already expanded
        Assert.True(model.Left());
        model.SetSelectedIndex(1);                           // a leaf
        Assert.False(model.Right());
        Assert.False(model.Confirm());
    }

    [Fact]
    public void RevealingExpandsAncestorsOutermostFirst()
    {
        var model = new TreeModel(new[] { new TreeItem("r", "r").Child(new TreeItem("m", "m").Child(new TreeItem("l", "l"))) });
        var events = new List<TreeEvent>();
        model.Changed += events.Add;
        model.RevealItem("l");
        Assert.Equal(new TreeEvent[] { new TreeEvent.Expanded("r"), new TreeEvent.Expanded("m") }, events);
    }

    [Fact]
    public void RightClickMarksOnlyEnabledEntriesAndTogglingClearsIt()
    {
        var model = Sample();
        model.RightClick(0);
        Assert.Equal(0, model.RightClickedIndex);
        model.ToggleExpand(0);
        Assert.Null(model.RightClickedIndex);
    }
}
