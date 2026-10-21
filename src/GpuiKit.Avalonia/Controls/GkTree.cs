using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// Virtualized tree driven by the ported <see cref="TreeModel"/>: one flat <see cref="ListBox"/> of visible entries (virtualized by
/// Avalonia), indented by depth. Click/Enter toggles folders; Left/Right collapse/expand; Up/Down wrap, as in the Rust control.
/// </summary>
public class GkTree : TemplatedControl
{
    public static readonly StyledProperty<IReadOnlyList<TreeItem>?> ItemsProperty =
        AvaloniaProperty.Register<GkTree, IReadOnlyList<TreeItem>?>(nameof(Items));

    private ListBox? _list;
    private bool _syncing;

    static GkTree() => FocusableProperty.OverrideDefaultValue<GkTree>(true);

    public GkTree()
    {
        Model.Changed += e => Expansion?.Invoke(this, e);
        Model.ScrollRequested += (ix, _) => _list?.ScrollIntoView(ix);
    }

    public TreeModel Model { get; } = new();

    public IReadOnlyList<TreeItem>? Items { get => GetValue(ItemsProperty); set => SetValue(ItemsProperty, value); }

    /// <summary>Raised when a folder is expanded or collapsed (including ancestors expanded to reveal an item).</summary>
    public event EventHandler<TreeEvent>? Expansion;

    protected override Type StyleKeyOverride => typeof(GkTree);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _list = e.NameScope.Find<ListBox>("PART_List");
        if (_list is not null)
        {
            _list.SelectionChanged += (_, _) =>
            {
                if (_syncing) return;
                Model.SetSelectedIndex(_list.SelectedIndex >= 0 ? _list.SelectedIndex : null);
            };
            _list.AddHandler(PointerReleasedEvent, OnRowReleased, global::Avalonia.Interactivity.RoutingStrategies.Bubble);
        }
        Refresh();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ItemsProperty)
        {
            Model.SetItems(Items ?? Array.Empty<TreeItem>());
            Refresh();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var handled = true;
        switch (e.Key)
        {
            case Key.Up: Model.Up(); break;
            case Key.Down: Model.Down(); break;
            case Key.Left: handled = Model.Left(); break;
            case Key.Right: handled = Model.Right(); break;
            case Key.Enter or Key.Space: handled = Model.Confirm(); break;
            default: handled = false; break;
        }
        if (!handled) return;
        e.Handled = true;
        Refresh();
    }

    /// <summary>Selects an item (expanding ancestors if hidden) and scrolls it into view.</summary>
    public void Reveal(string id)
    {
        Model.RevealItem(id);
        Model.SetSelectedIndex(Model.IndexOf(id));
        Refresh();
    }

    private void OnRowReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>() is { } item && _list is not null)
        {
            var ix = _list.IndexFromContainer(item);
            if (ix >= 0)
            {
                Model.Click(ix);
                Refresh();
            }
        }
    }

    /// <summary>Rebuilds the flat entry list from the model, keeping the selection.</summary>
    public void Refresh()
    {
        if (_list is null) return;
        _syncing = true;
        try
        {
            _list.ItemsSource = Model.Entries.Select(Row).ToList();
            _list.SelectedIndex = Model.SelectedIndex ?? -1;
        }
        finally
        {
            _syncing = false;
        }
    }

    private static Control Row(TreeEntry entry)
    {
        var chevron = new TextBlock
        {
            Text = entry.IsFolder ? (entry.IsExpanded ? "v" : ">") : "",
            Width = 14,
            Classes = { "gk-tree-chevron" },
            VerticalAlignment = VerticalAlignment.Center,
        };
        var label = new TextBlock { Text = entry.Item.Label, VerticalAlignment = VerticalAlignment.Center };
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Margin = new Thickness(entry.Depth * 16, 0, 0, 0),
            Children = { chevron, label },
            IsEnabled = !entry.IsDisabled,
        };
        row.Classes.Add("gk-tree-row");
        global::Avalonia.Automation.AutomationProperties.SetName(row, entry.Item.Label);
        return row;
    }
}
