using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// Searchable command palette on the ported <see cref="CommandModel"/>: search box, grouped virtualized list, highlight that skips
/// disabled items. Up/Down move, Enter confirms, Escape clears the query (then raises <see cref="Dismissed"/>).
/// </summary>
public class GkCommand : TemplatedControl
{
    public static readonly StyledProperty<string> PlaceholderProperty =
        AvaloniaProperty.Register<GkCommand, string>(nameof(Placeholder), "Type a command or search...");

    private TextBox? _input;
    private ListBox? _list;
    private TextBlock? _empty;
    private bool _syncing;

    public GkCommand()
    {
        Model.Selected += _ => SyncSelection();
        Model.Confirmed += (path, item) => ItemConfirmed?.Invoke(this, new CommandConfirmedEventArgs(path, item));
    }

    public CommandModel Model { get; } = new();

    public string Placeholder { get => GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }

    /// <summary>Raised when an enabled item is confirmed (Enter or click).</summary>
    public event EventHandler<CommandConfirmedEventArgs>? ItemConfirmed;

    /// <summary>Raised when Escape is pressed with an empty query; the host should close.</summary>
    public event EventHandler? Dismissed;

    protected override Type StyleKeyOverride => typeof(GkCommand);

    public void SetEntries(IEnumerable<CommandEntry> entries)
    {
        Model.SetEntries(entries);
        Rebuild();
    }

    /// <summary>Moves focus into the search box.</summary>
    public void FocusSearch() => _input?.Focus();

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _input = e.NameScope.Find<TextBox>("PART_Search");
        _list = e.NameScope.Find<ListBox>("PART_List");
        _empty = e.NameScope.Find<TextBlock>("PART_Empty");
        if (_input is not null)
        {
            // Observe the property, not the TextChanged event: the event is not raised for every programmatic or templated change.
            _input.GetObservable(TextBox.TextProperty).Subscribe(new TextObserver(text =>
            {
                if (_syncing) return;
                Model.SetQuery(text ?? "");
                Rebuild();
            }));
            _input.AddHandler(InputElement.KeyDownEvent, OnKey, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
        }
        if (_list is not null)
        {
            _list.AddHandler(PointerReleasedEvent, OnRowReleased, global::Avalonia.Interactivity.RoutingStrategies.Bubble);
        }
        Rebuild();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Up: Model.SelectBy(-1); break;
            case Key.Down: Model.SelectBy(1); break;
            case Key.Enter: Model.Confirm(); break;
            case Key.Escape:
                if (!Model.Cancel()) Dismissed?.Invoke(this, EventArgs.Empty);
                else SyncInput();
                Rebuild();
                break;
            default: return;
        }
        e.Handled = true;
    }

    private void OnRowReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left || _list is null) return;
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>() is { Tag: int matchedIx })
        {
            Model.Hover(matchedIx);
            Model.Confirm(matchedIx);
        }
    }

    private void SyncInput()
    {
        if (_input is null) return;
        _syncing = true;
        try { _input.Text = Model.Query; }
        finally { _syncing = false; }
    }

    private void SyncSelection()
    {
        if (_list is null) return;
        var matched = Model.SelectedIndex is { } path
            ? Model.Matched.ToList().FindIndex(m => m.IndexPath == path)
            : -1;
        var rowIx = matched >= 0 ? Model.Matched[matched].RowIndex : -1;
        _syncing = true;
        try
        {
            _list.SelectedIndex = rowIx;
            if (rowIx >= 0) _list.ScrollIntoView(rowIx);
        }
        finally { _syncing = false; }
    }

    private void Rebuild()
    {
        if (_list is null) return;
        var rows = new List<Control>();
        foreach (var row in Model.Rows)
        {
            switch (row)
            {
                case CommandRow.Heading h:
                    rows.Add(new ListBoxItem { Content = h.Text, IsEnabled = false, Classes = { "gk-command-heading" } });
                    break;
                case CommandRow.SeparatorRow:
                    rows.Add(new ListBoxItem { Content = new Border { Height = 1, Classes = { "gk-command-rule" } }, IsEnabled = false, Classes = { "gk-command-sep" } });
                    break;
                case CommandRow.ItemRow ir:
                    var item = Model.ItemAt(ir.MatchedIndex)!;
                    var lbi = new ListBoxItem { Content = item.Label, IsEnabled = !item.Disabled, Tag = ir.MatchedIndex };
                    lbi.Classes.Add("gk-command-item");
                    rows.Add(lbi);
                    break;
            }
        }
        _list.ItemsSource = rows;
        if (_empty is not null) _empty.IsVisible = Model.MatchedCount == 0;
        SyncSelection();
    }
}

internal sealed class TextObserver(Action<string?> onNext) : IObserver<string?>
{
    public void OnCompleted() { }

    public void OnError(Exception error) { }

    public void OnNext(string? value) => onNext(value);
}

public sealed class CommandConfirmedEventArgs(IndexPath path, CommandItem item) : EventArgs
{
    public IndexPath Path { get; } = path;

    public CommandItem Item { get; } = item;
}
