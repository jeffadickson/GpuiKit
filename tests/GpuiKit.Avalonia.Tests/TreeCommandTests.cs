using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using GpuiKit.Avalonia.Controls;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Tests;

public class TreeCommandTests
{
    private static Window Show(Control content, double w = 600, double h = 500)
    {
        var win = new Window { Width = w, Height = h, Content = content };
        win.Show();
        win.UpdateLayout();
        return win;
    }

    /// <summary>Item containers of a ListBox exist only after a layout pass, so lay out first.</summary>
    private static List<ListBoxItem> Containers(Control c)
    {
        (TopLevel.GetTopLevel(c) as Window)?.UpdateLayout();
        return c.GetVisualDescendants().OfType<ListBoxItem>().ToList();
    }

    private static List<string> Labels(Control c) =>
        Containers(c).Select(i => ((i.Content as Control)?.GetVisualDescendants().OfType<TextBlock>().LastOrDefault()?.Text) ?? i.Content?.ToString() ?? "").ToList();

    private static IReadOnlyList<TreeItem> Sample() => new[]
    {
        new TreeItem("src", "src").Expanded(true).Child(new TreeItem("src/a.cs", "a.cs")).Child(new TreeItem("src/b.cs", "b.cs")),
        new TreeItem("docs", "docs").Child(new TreeItem("docs/x.md", "x.md")),
    };

    [AvaloniaFact]
    public void TreeShowsExpandedEntriesIndentedByDepth()
    {
        var tree = new GkTree { Items = Sample() };
        Show(tree);
        Assert.Equal(new[] { "src", "a.cs", "b.cs", "docs" }, Labels(tree));
        var rows = tree.GetVisualDescendants().OfType<StackPanel>().Where(p => p.Classes.Contains("gk-tree-row")).ToList();
        Assert.Equal(0, rows[0].Margin.Left);
        Assert.Equal(16, rows[1].Margin.Left);
    }

    [AvaloniaFact]
    public void TreeKeyboardExpandsCollapsesAndWraps()
    {
        var tree = new GkTree { Items = Sample() };
        var win = Show(tree);
        var events = new List<TreeEvent>();
        tree.Expansion += (_, e) => events.Add(e);
        tree.Focus();

        win.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);       // nothing selected -> acts like 0 -> 1
        Assert.Equal(1, tree.Model.SelectedIndex);
        win.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
        Assert.Equal(0, tree.Model.SelectedIndex);
        win.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);        // collapse src
        Assert.Equal(new[] { "src", "docs" }, Labels(tree));
        win.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);       // expand again
        Assert.Equal(4, tree.Model.Entries.Count);
        Assert.Equal(new TreeEvent[] { new TreeEvent.Collapsed("src"), new TreeEvent.Expanded("src") }, events);
    }

    [AvaloniaFact]
    public void TreeRevealExpandsAncestorsAndSelects()
    {
        var tree = new GkTree { Items = Sample() };
        Show(tree);
        tree.Reveal("docs/x.md");
        Assert.Equal(new[] { "src", "a.cs", "b.cs", "docs", "x.md" }, Labels(tree));
        Assert.Equal("docs/x.md", tree.Model.SelectedItem!.Id);
    }

    [AvaloniaFact]
    public void TreeClickTogglesAFolder()
    {
        var tree = new GkTree { Items = Sample() };
        Show(tree);
        tree.Model.Click(3);   // same call the pointer handler makes
        tree.Refresh();
        Assert.Equal(new[] { "src", "a.cs", "b.cs", "docs", "x.md" }, Labels(tree));
    }

    private static List<CommandEntry> Entries() => new()
    {
        new CommandEntry.Group(new CommandGroup("Suggestions", new[]
        {
            new CommandItem { Label = "Calendar" }, new CommandItem { Label = "Search Emoji" }, new CommandItem { Label = "Calculator", Disabled = true },
        })),
        new CommandEntry.Separator(),
        new CommandEntry.Group(new CommandGroup("Settings", new[] { new CommandItem { Label = "Profile" }, new CommandItem { Label = "Billing" } })),
    };

    [AvaloniaFact]
    public void CommandShowsGroupsHeadingsAndSeparator()
    {
        var cmd = new GkCommand();
        Show(cmd);
        cmd.SetEntries(Entries());
        var items = Containers(cmd);
        Assert.Equal(8, items.Count);        // heading, 3 items, separator, heading, 2 items
        Assert.Equal(2, items.Count(i => i.Classes.Contains("gk-command-heading")));
        Assert.Single(items, i => i.Classes.Contains("gk-command-sep"));
        Assert.False(items.Single(i => i.Content is "Calculator").IsEnabled);
    }

    [AvaloniaFact]
    public void CommandSearchFiltersAndNoResultsMessageShows()
    {
        var cmd = new GkCommand();
        Show(cmd);
        cmd.SetEntries(Entries());
        var search = cmd.GetVisualDescendants().OfType<TextBox>().Single();
        var empty = cmd.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_Empty");
        Assert.False(empty.IsVisible);

        search.Text = "Bil";
        Assert.Equal(1, cmd.Model.MatchedCount);
        Assert.Equal(2, Containers(cmd).Count);   // heading + Billing

        search.Text = "zzz";
        Assert.Equal(0, cmd.Model.MatchedCount);
        Assert.True(empty.IsVisible);
    }

    [AvaloniaFact]
    public void CommandArrowsSkipDisabledAndEnterConfirms()
    {
        var cmd = new GkCommand();
        var win = Show(cmd);
        cmd.SetEntries(Entries());
        cmd.Model.SetQuery("x"); cmd.Model.SetQuery("");
        CommandConfirmedEventArgs? confirmed = null;
        cmd.ItemConfirmed += (_, e) => confirmed = e;
        cmd.FocusSearch();

        win.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);   // Calendar -> Search Emoji
        win.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);   // skips disabled Calculator -> Profile
        Assert.Equal(IndexPath.New(0).WithSection(1), cmd.Model.SelectedIndex);
        win.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.Equal("Profile", confirmed!.Item.Label);
        Assert.Equal(IndexPath.New(0).WithSection(1), confirmed.Path);
    }

    [AvaloniaFact]
    public void CommandEscapeClearsQueryThenDismisses()
    {
        var cmd = new GkCommand();
        var win = Show(cmd);
        cmd.SetEntries(Entries());
        var dismissed = 0;
        cmd.Dismissed += (_, _) => dismissed++;
        var search = cmd.GetVisualDescendants().OfType<TextBox>().Single();
        cmd.FocusSearch();
        search.Text = "cal";

        win.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Equal("", search.Text);
        Assert.Equal(0, dismissed);
        win.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Equal(1, dismissed);
    }
}
