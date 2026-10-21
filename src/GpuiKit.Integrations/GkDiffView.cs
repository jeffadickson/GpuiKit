using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using DiffPlex.DiffBuilder;
using DiffPlex.DiffBuilder.Model;

namespace GpuiKit.Integrations;

/// <summary>One rendered line of a diff.</summary>
public sealed record DiffLine(ChangeType Type, int? OldNumber, int? NewNumber, string Text);

/// <summary>Computes line diffs with DiffPlex (no UI).</summary>
public static class DiffEngine
{
    public static IReadOnlyList<DiffLine> Compute(string oldText, string newText, bool ignoreWhitespace = false)
    {
        var model = new InlineDiffBuilder(new DiffPlex.Differ()).BuildDiffModel(oldText ?? "", newText ?? "", ignoreWhitespace);
        var lines = new List<DiffLine>();
        int oldNo = 0, newNo = 0;
        foreach (var line in model.Lines)
        {
            switch (line.Type)
            {
                case ChangeType.Inserted:
                    lines.Add(new DiffLine(line.Type, null, ++newNo, line.Text ?? ""));
                    break;
                case ChangeType.Deleted:
                    lines.Add(new DiffLine(line.Type, ++oldNo, null, line.Text ?? ""));
                    break;
                case ChangeType.Imaginary:
                    break; // placeholder lines used only by side-by-side builders
                default:
                    lines.Add(new DiffLine(line.Type, ++oldNo, ++newNo, line.Text ?? ""));
                    break;
            }
        }
        return lines;
    }
}

/// <summary>Unified (inline) diff view: gutter numbers, +/- markers, added/removed rows tinted with the success/danger tokens.</summary>
public class GkDiffView : UserControl
{
    public static readonly StyledProperty<string?> OldTextProperty = AvaloniaProperty.Register<GkDiffView, string?>(nameof(OldText));

    public static readonly StyledProperty<string?> NewTextProperty = AvaloniaProperty.Register<GkDiffView, string?>(nameof(NewText));

    private readonly StackPanel _rows = new();

    public GkDiffView()
    {
        Content = new ScrollViewer { Content = _rows, HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
    }

    public string? OldText { get => GetValue(OldTextProperty); set => SetValue(OldTextProperty, value); }

    public string? NewText { get => GetValue(NewTextProperty); set => SetValue(NewTextProperty, value); }

    /// <summary>Counts of (added, removed) lines in the current diff.</summary>
    public (int Added, int Removed) Stats { get; private set; }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == OldTextProperty || change.Property == NewTextProperty)
        {
            Rebuild();
        }
    }

    private void Rebuild()
    {
        _rows.Children.Clear();
        var lines = DiffEngine.Compute(OldText ?? "", NewText ?? "");
        Stats = (lines.Count(l => l.Type == ChangeType.Inserted), lines.Count(l => l.Type == ChangeType.Deleted));
        foreach (var line in lines)
        {
            var marker = line.Type switch { ChangeType.Inserted => "+", ChangeType.Deleted => "-", _ => " " };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("40,40,20,*") };
            row.Classes.Add("gk-diff-row");
            ((IPseudoClasses)row.Classes).Set(line.Type == ChangeType.Inserted ? ":added" : line.Type == ChangeType.Deleted ? ":removed" : ":same", true);
            row.Children.Add(Cell(line.OldNumber?.ToString() ?? "", 0, "gk-diff-no"));
            row.Children.Add(Cell(line.NewNumber?.ToString() ?? "", 1, "gk-diff-no"));
            row.Children.Add(Cell(marker, 2, "gk-diff-mark"));
            row.Children.Add(Cell(line.Text, 3, "gk-diff-text"));
            _rows.Children.Add(row);
        }
    }

    private static TextBlock Cell(string text, int column, string cls)
    {
        var tb = new TextBlock { Text = text, Classes = { cls } };
        Grid.SetColumn(tb, column);
        return tb;
    }
}
