using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Controls;

/// <summary>Toast content shown by <see cref="GkToaster"/>.</summary>
public sealed record GkToast(string Title, string? Message = null, GkVariant Variant = GkVariant.Default, TimeSpan? Timeout = null);

/// <summary>
/// Hosts toasts in the TopLevel overlay layer, bottom-right. Lifecycle (enter, auto-hide with pause-on-hover, exit,
/// replacement by id, limit) is the ported <see cref="ToastManager{TId, TValue}"/>, ticked by a 100ms dispatcher timer.
/// Simplification vs Rust: no stacked/collapsed layout or spring motion; toasts are a plain expanded column.
/// </summary>
public sealed class GkToaster
{
    private readonly ToastManager<string, GkToast> _manager = new(ToastMotion.Sonner());
    private readonly Dictionary<string, Border> _views = new();
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private readonly DispatcherTimer _timer;
    private readonly StackPanel _stack = new()
    {
        Spacing = 8,
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Bottom,
        Margin = new Thickness(16),
        Width = 340,
    };
    private readonly Panel _host = new() { IsHitTestVisible = false };
    private OverlayLayer? _layer;
    private readonly TopLevel _topLevel;
    private IDisposable? _fill;
    private bool _hovered;
    private int _autoId;

    public GkToaster(TopLevel topLevel, int limit = 4)
    {
        Limit = limit;
        _topLevel = topLevel;
        _layer = OverlayLayer.GetOverlayLayer(topLevel);
        _host.Children.Add(_stack);
        _stack.IsHitTestVisible = true;
        _stack.PointerEntered += (_, _) => _hovered = true;
        _stack.PointerExited += (_, _) => _hovered = false;
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Normal, (_, _) => Tick());
    }

    /// <summary>Maximum active toasts shown at once (ending toasts are always kept until removed).</summary>
    public int Limit { get; set; }

    public int Count => _manager.Count;

    public IEnumerable<(string Id, ToastTransitionStatus Status)> Statuses => _manager.Items.Select(i => (i.Id, i.Status));

    private long Now => _clock.ElapsedMilliseconds;

    /// <summary>Shows a toast; a toast with the same id is replaced. Returns the id.</summary>
    public string Show(GkToast toast, string? id = null)
    {
        id ??= $"toast-{++_autoId}";
        if (_layer is not null && !_layer.Children.Contains(_host))
        {
            _layer.Children.Add(_host);
            _fill = GkOverlay.FillTopLevel(_host, _topLevel);
        }
        _manager.Push(id, toast, new ToastOptions(toast.Timeout ?? TimeSpan.FromSeconds(5)), Now);
        Render();
        _timer.Start();
        return id;
    }

    public bool Dismiss(string id)
    {
        var changed = _manager.Dismiss(id, Now);
        Render();
        return changed;
    }

    public void DismissAll()
    {
        _manager.DismissAll(Now);
        Render();
    }

    /// <summary>Advances the lifecycle clock once. Public so tests and hosts can drive time without waiting for the timer.</summary>
    public void Tick(long? nowMs = null)
    {
        var result = _manager.Advance(nowMs ?? Now, _hovered);
        if (result.Changed || result.Removed.Count > 0)
        {
            Render();
        }
        if (_manager.IsEmpty)
        {
            _timer.Stop();
            _fill?.Dispose();
            _fill = null;
            _layer?.Children.Remove(_host);
        }
    }

    private void Render()
    {
        var visible = _manager.Visible(Limit).ToList();
        var ids = visible.Select(v => v.Id).ToHashSet();
        foreach (var gone in _views.Keys.Where(k => !ids.Contains(k)).ToList())
        {
            _stack.Children.Remove(_views[gone]);
            _views.Remove(gone);
        }
        _stack.Children.Clear();
        foreach (var (id, toast, status) in visible)
        {
            if (!_views.TryGetValue(id, out var view))
            {
                view = Build(id, toast);
                _views[id] = view;
            }
            view.Opacity = status == ToastTransitionStatus.Ending ? 0 : 1;
            _stack.Children.Add(view);
        }
    }

    private Border Build(string id, GkToast toast)
    {
        var close = new Button { Content = "✕" };
        close.Classes.Add("gk-toast-close");
        global::Avalonia.Automation.AutomationProperties.SetName(close, "Dismiss");
        close.Click += (_, _) => Dismiss(id);

        var text = new StackPanel { Spacing = 2 };
        text.Children.Add(new TextBlock { Text = toast.Title, Classes = { "gk-toast-title" } });
        if (toast.Message is { Length: > 0 })
        {
            text.Children.Add(new TextBlock { Text = toast.Message, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap, Classes = { "gk-toast-message" } });
        }

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(close, 1);
        grid.Children.Add(text);
        grid.Children.Add(close);

        var border = new Border { Child = grid, Classes = { "gk-toast" } };
        global::Avalonia.Automation.AutomationProperties.SetAutomationId(border, id);
        ((IPseudoClasses)border.Classes).Set(":" + toast.Variant.ToString().ToLowerInvariant(), true);
        return border;
    }
}
