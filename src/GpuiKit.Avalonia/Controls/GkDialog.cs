using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// Modal dialog hosted in the TopLevel overlay with a scrim. Place it anywhere in the visual tree (it renders
/// nothing in place); set <see cref="IsOpen"/> to show. Escape and (optionally) scrim clicks close it.
/// Focus is moved into the dialog on open, restored on close, and Tab is kept inside it.
/// </summary>
public class GkDialog : ContentControl
{
    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<GkDialog, bool>(nameof(IsOpen));

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<GkDialog, string?>(nameof(Title));

    public static readonly StyledProperty<bool> CloseOnScrimClickProperty =
        AvaloniaProperty.Register<GkDialog, bool>(nameof(CloseOnScrimClick), true);

    public static readonly StyledProperty<double> DialogWidthProperty =
        AvaloniaProperty.Register<GkDialog, double>(nameof(DialogWidth), 420);

    private Grid? _host;
    private Border? _panel;
    private OverlayLayer? _layer;
    private TopLevel? _topLevel;
    private IInputElement? _previousFocus;
    private Control? _content;
    private IDisposable? _fill;

    public bool IsOpen { get => GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    public bool CloseOnScrimClick { get => GetValue(CloseOnScrimClickProperty); set => SetValue(CloseOnScrimClickProperty, value); }

    public double DialogWidth { get => GetValue(DialogWidthProperty); set => SetValue(DialogWidthProperty, value); }

    protected override Type StyleKeyOverride => typeof(GkDialog);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsOpenProperty)
        {
            if (change.GetNewValue<bool>()) Open(); else Close();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Close();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IsOpen) Open();
    }

    private void Open()
    {
        if (_host is not null) return;
        _layer = GkOverlay.LayerFor(this);
        if (_layer is null) return; // OnAttachedToVisualTree retries

        _topLevel = TopLevel.GetTopLevel(this);
        _previousFocus = _topLevel?.FocusManager?.GetFocusedElement();

        var content = Content as Control;
        _content = content;
        Content = null;

        var stack = new StackPanel { Spacing = 12 };
        if (!string.IsNullOrEmpty(Title))
        {
            var title = new TextBlock { Text = Title, FontWeight = FontWeight.SemiBold };
            title.Classes.Add("gk-dialog-title");
            stack.Children.Add(title);
        }
        if (content is not null) stack.Children.Add(content);

        _panel = new Border
        {
            Child = stack,
            Width = DialogWidth,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Focusable = true,
        };
        _panel.Classes.Add("gk-dialog");
        KeyboardNavigation.SetTabNavigation(_panel, KeyboardNavigationMode.Cycle);

        var scrim = new Border { Classes = { "gk-scrim" } };
        scrim.PointerPressed += (_, e) =>
        {
            if (CloseOnScrimClick) { SetCurrentValue(IsOpenProperty, false); e.Handled = true; }
        };

        _host = new Grid();
        _host.Children.Add(scrim);
        _host.Children.Add(_panel);
        _host.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        _layer.Children.Add(_host);
        if (_topLevel is not null) _fill = GkOverlay.FillTopLevel(_host, _topLevel);

        Dispatcher.UIThread.Post(() => _panel?.Focus(), DispatcherPriority.Loaded);
    }

    private void Close()
    {
        if (_host is null) return;
        if (_content is not null)
        {
            (_content.Parent as Panel)?.Children.Remove(_content);
            Content = _content; // hand content back so the dialog can reopen
            _content = null;
        }
        _fill?.Dispose();
        _fill = null;
        _layer?.Children.Remove(_host);
        (_previousFocus as InputElement)?.Focus();
        _host = null;
        _panel = null;
        _layer = null;
        _topLevel = null;
        _previousFocus = null;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            SetCurrentValue(IsOpenProperty, false);
            e.Handled = true;
        }
    }
}
