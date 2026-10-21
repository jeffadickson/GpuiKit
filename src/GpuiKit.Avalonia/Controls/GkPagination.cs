using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// Page navigator driven by the ported <see cref="PaginationState"/>: previous/next buttons, page buttons and ellipses.
/// Two-way <see cref="CurrentPage"/>; changes are validated through <c>RequestPage</c> (bounds, disabled, same-page).
/// </summary>
public class GkPagination : TemplatedControl
{
    public static readonly StyledProperty<int> CurrentPageProperty =
        AvaloniaProperty.Register<GkPagination, int>(nameof(CurrentPage), 1, defaultBindingMode: global::Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<int> TotalPagesProperty =
        AvaloniaProperty.Register<GkPagination, int>(nameof(TotalPages), 1);

    public static readonly StyledProperty<int> VisiblePagesProperty =
        AvaloniaProperty.Register<GkPagination, int>(nameof(VisiblePages), 5);

    private StackPanel? _host;

    public int CurrentPage { get => GetValue(CurrentPageProperty); set => SetValue(CurrentPageProperty, value); }

    public int TotalPages { get => GetValue(TotalPagesProperty); set => SetValue(TotalPagesProperty, value); }

    public int VisiblePages { get => GetValue(VisiblePagesProperty); set => SetValue(VisiblePagesProperty, value); }

    protected override Type StyleKeyOverride => typeof(GkPagination);

    /// <summary>The state the control currently renders from (clamped, as in Rust).</summary>
    public PaginationState State => new PaginationState(CurrentPage, TotalPages)
        .WithVisiblePages(VisiblePages)
        .WithDisabled(!IsEnabled)
        .WithOnChange(page => SetCurrentValue(CurrentPageProperty, page));

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _host = e.NameScope.Find<StackPanel>("PART_Items");
        Rebuild();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == CurrentPageProperty || change.Property == TotalPagesProperty
            || change.Property == VisiblePagesProperty || change.Property == IsEnabledProperty)
        {
            Rebuild();
        }
    }

    private void Rebuild()
    {
        if (_host is null) return;
        _host.Children.Clear();
        var state = State;

        _host.Children.Add(Nav("<", "Previous page", state.PreviousPage, state));
        foreach (var item in state.Items())
        {
            switch (item)
            {
                case PaginationItem.Page p:
                    var btn = Button(p.Number.ToString(), $"Page {p.Number}", () => state.RequestPage(p.Number));
                    btn.Classes.Set("current", p.Number == state.CurrentPage);
                    _host.Children.Add(btn);
                    break;
                case PaginationItem.Ellipsis:
                    _host.Children.Add(new TextBlock { Text = "…", VerticalAlignment = VerticalAlignment.Center, Classes = { "gk-pagination-ellipsis" } });
                    break;
            }
        }
        _host.Children.Add(Nav(">", "Next page", state.NextPage, state));
    }

    private Button Nav(string glyph, string label, int? target, PaginationState state)
    {
        var b = Button(glyph, label, () => { if (target is { } t) state.RequestPage(t); });
        b.IsEnabled = target is not null;
        return b;
    }

    private static Button Button(string text, string automationName, Action onClick)
    {
        var b = new Button { Content = text };
        b.Classes.Add("gk-pagination-button");
        global::Avalonia.Automation.AutomationProperties.SetName(b, automationName);
        b.Click += (_, _) => onClick();
        return b;
    }
}
