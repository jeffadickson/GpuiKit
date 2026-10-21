using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using DiffPlex.DiffBuilder.Model;
using GpuiKit.Integrations;

namespace GpuiKit.Integrations.Tests;

public class DiffEngineTests
{
    [Fact]
    public void IdenticalTextHasNoChanges()
    {
        var lines = DiffEngine.Compute("a\nb\nc", "a\nb\nc");
        Assert.All(lines, l => Assert.Equal(ChangeType.Unchanged, l.Type));
        Assert.Equal(new[] { 1, 2, 3 }, lines.Select(l => l.OldNumber!.Value));
        Assert.Equal(new[] { 1, 2, 3 }, lines.Select(l => l.NewNumber!.Value));
    }

    [Fact]
    public void InsertAndDeleteGetOnlyTheirOwnLineNumber()
    {
        var lines = DiffEngine.Compute("a\nb\nc", "a\nx\nc");
        var removed = Assert.Single(lines, l => l.Type == ChangeType.Deleted);
        var added = Assert.Single(lines, l => l.Type == ChangeType.Inserted);
        Assert.Equal("b", removed.Text);
        Assert.Equal(2, removed.OldNumber);
        Assert.Null(removed.NewNumber);
        Assert.Equal("x", added.Text);
        Assert.Null(added.OldNumber);
        Assert.Equal(2, added.NewNumber);
        // numbering stays consistent after the change: the trailing unchanged line is line 3 on both sides
        Assert.Equal(3, lines[^1].OldNumber);
        Assert.Equal(3, lines[^1].NewNumber);
    }

    [Fact]
    public void EmptyToTextIsAllInsertions()
    {
        var lines = DiffEngine.Compute("", "one\ntwo");
        Assert.Equal(2, lines.Count(l => l.Type == ChangeType.Inserted));
        Assert.DoesNotContain(lines, l => l.Type == ChangeType.Deleted && l.Text != "");
    }

    [Fact]
    public void IgnoreWhitespaceTreatsIndentChangesAsUnchanged()
    {
        var lines = DiffEngine.Compute("a\n  b", "a\n    b", ignoreWhitespace: true);
        Assert.All(lines, l => Assert.Equal(ChangeType.Unchanged, l.Type));
    }
}

public class ControlTests
{
    private static Window Show(Control content, double w = 600, double h = 400)
    {
        var win = new Window { Width = w, Height = h, Content = content };
        win.Show();
        win.UpdateLayout();
        return win;
    }

    [AvaloniaFact]
    public void DiffViewRendersRowsAndCountsStats()
    {
        var view = new GkDiffView { OldText = "a\nb\nc", NewText = "a\nB\nc\nd" };
        Show(view);
        Assert.Equal((2, 1), view.Stats);   // B and d added, b removed
        var rows = view.GetVisualDescendants().OfType<Grid>().Where(g => g.Classes.Contains("gk-diff-row")).ToList();
        Assert.Equal(5, rows.Count);
        Assert.Equal(2, rows.Count(r => r.Classes.Contains(":added")));
        Assert.Single(rows, r => r.Classes.Contains(":removed"));
    }

    [AvaloniaFact]
    public void MarkdownExtractsHeadings()
    {
        var headings = GkMarkdown.Headings("# Title\n\ntext\n\n## Sub *section*\n\n### Deep");
        Assert.Equal(3, headings.Count);
        Assert.Equal((1, "Title"), headings[0]);
        Assert.Equal(2, headings[1].Level);
        Assert.Contains("Sub", headings[1].Text);
        Assert.Equal(3, headings[2].Level);
    }

    [AvaloniaFact]
    public void MarkdownViewConstructsAndTakesSource()
    {
        var md = new GkMarkdown { Source = "# Hello\n\n- a\n- b" };
        Show(md);
        Assert.Equal("# Hello\n\n- a\n- b", md.Source);
        Assert.True(md.Bounds.Width > 0);
    }

    [AvaloniaFact]
    public void CodeEditorPicksGrammarByExtensionAndFallsBackToPlainText()
    {
        var ed = new GkCodeEditor { Text = "var x = 1;" };
        Show(ed);
        ed.Language = ".cs";
        Assert.Equal("source.cs", ed.ActiveScope);
        ed.Language = ".json";
        Assert.Equal("source.json", ed.ActiveScope);
        ed.Language = ".definitely-not-a-language";
        Assert.Null(ed.ActiveScope);
        Assert.Equal("var x = 1;", ed.Text);
    }

    [AvaloniaFact]
    public void ChartUsesThemeColoursForSeries()
    {
        var chart = new GkChart { Width = 300, Height = 200 };
        Show(chart);
        chart.ApplyTheme();
        var s0 = chart.AddLine(new double[] { 1, 2, 3 }, new double[] { 1, 4, 9 }, "a");
        var s1 = chart.AddLine(new double[] { 1, 2, 3 }, new double[] { 2, 3, 4 }, "b");
        Assert.NotEqual(s0.Color, s1.Color);
        Assert.Equal(chart.SeriesColor(0), s0.Color);
        // chart.1 is #93c5fd in the default light theme; not the Blue fallback used when a token is missing
        Assert.Equal(new ScottPlot.Color(0x93, 0xc5, 0xfd, 0xff), s0.Color);
        Assert.NotEqual(ScottPlot.Colors.Blue, s0.Color);
    }

    [AvaloniaFact]
    public void DockLayoutBuildsToolsAndDocuments()
    {
        var dock = GkDockLayout.Create(
            new[] { new GkPanel("files", "Files", new TextBlock { Text = "tree" }) },
            new[] { new GkPanel("a", "A.cs", new TextBlock { Text = "doc a" }), new GkPanel("b", "B.cs", new TextBlock { Text = "doc b" }) },
            new[] { new GkPanel("out", "Output", new TextBlock { Text = "log" }) });
        Assert.NotNull(dock.Layout);
        Assert.NotNull(dock.Factory);
        Show(dock, 800, 500);
    }
}
