using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// One-question-at-a-time form driven by the ported <see cref="QuestionnaireModel"/>. The model owns answers, validation, navigation, shortcuts and
/// focus; this control renders the current item and forwards clicks, text and key presses to it. GPUI focus handles are mirrored: real focus changes
/// update <see cref="QuestionnaireModel.Focus"/>, and focus the model moves is applied to the matching control after each rebuild.
/// The single-choice hold-then-confirm delay (150ms in Rust) is a <see cref="DispatcherTimer"/> here.
/// </summary>
public class GkQuestionnaire : TemplatedControl
{
    public static readonly DirectProperty<GkQuestionnaire, QuestionnaireModel?> ModelProperty =
        AvaloniaProperty.RegisterDirect<GkQuestionnaire, QuestionnaireModel?>(nameof(Model), o => o.Model, (o, v) => o.Model = v);

    private QuestionnaireModel? _model;
    private StackPanel? _body;
    private TextBlock? _progress;
    private Button? _back;
    private Button? _next;
    private Button? _skip;
    private Button? _submit;
    private DispatcherTimer? _confirm;
    private bool _rebuilding;
    private bool _typing;

    public QuestionnaireModel? Model
    {
        get => _model;
        set
        {
            var old = _model;
            if (ReferenceEquals(old, value)) return;
            if (old is not null) old.Event -= OnModelEvent;
            _model = value;
            if (value is not null) value.Event += OnModelEvent;
            RaisePropertyChanged(ModelProperty, old, value);
            Rebuild();
        }
    }

    /// <summary>Raised when the user submits; also available as <see cref="QuestionnaireEvent.Submit"/> on the model.</summary>
    public event Action<QuestionnaireSubmission>? Submitted;

    protected override Type StyleKeyOverride => typeof(GkQuestionnaire);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        Unhook(_back, OnBack);
        Unhook(_next, OnNext);
        Unhook(_skip, OnSkip);
        Unhook(_submit, OnSubmit);
        _body = e.NameScope.Find<StackPanel>("PART_Body");
        _progress = e.NameScope.Find<TextBlock>("PART_Progress");
        _back = e.NameScope.Find<Button>("PART_Back");
        _next = e.NameScope.Find<Button>("PART_Next");
        _skip = e.NameScope.Find<Button>("PART_Skip");
        _submit = e.NameScope.Find<Button>("PART_Submit");
        Hook(_back, OnBack);
        Hook(_next, OnNext);
        Hook(_skip, OnSkip);
        Hook(_submit, OnSubmit);
        Rebuild();
    }

    private static void Hook(Button? b, EventHandler<RoutedEventArgs> h)
    {
        if (b is not null) b.Click += h;
    }

    private static void Unhook(Button? b, EventHandler<RoutedEventArgs> h)
    {
        if (b is not null) b.Click -= h;
    }

    private void OnBack(object? s, RoutedEventArgs e) => _model?.GoPrevious();

    private void OnNext(object? s, RoutedEventArgs e) => _model?.GoNext();

    private void OnSkip(object? s, RoutedEventArgs e) => _model?.SkipCurrent();

    private void OnSubmit(object? s, RoutedEventArgs e) => _model?.Submit();

    private void OnModelEvent(QuestionnaireEvent e)
    {
        if (e is QuestionnaireEvent.Submit s) Submitted?.Invoke(s.Submission);
        // Typing raises AnswerChanged; rebuilding then would replace the TextBox under the caret.
        if (e is QuestionnaireEvent.AnswerChanged && _rebuilding) return;
        Rebuild(keepInput: _typing);
    }

    /// <summary>Re-renders the current item. With <paramref name="keepInput"/> only the chrome (errors, buttons) is refreshed.</summary>
    private void Rebuild(bool keepInput = false)
    {
        if (_body is null || _model is null || _rebuilding) return;
        _rebuilding = true;
        try
        {
            RefreshChrome();
            if (keepInput) return;
            _body.Children.Clear();
            if (_model.CurrentItem is not { } name || _model.ItemDefinition(name) is not { } item) return;

            _body.Children.Add(new TextBlock { Text = item.AccessibilityLabel, FontWeight = global::Avalonia.Media.FontWeight.SemiBold, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap });
            if (item.Description is { } d) _body.Children.Add(new TextBlock { Text = d, Opacity = 0.7, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap });

            var group = new StackPanel { Spacing = 4, Name = "PART_Choices", Focusable = true };
            group.GotFocus += (_, ev) => { if (ReferenceEquals(ev.Source, group)) _model.FocusCurrentItem(); };
            foreach (var choice in item.Choices)
            {
                // Radio for single-answer items, check box for multiple: the model decides what a click means, the look follows the Gk themes.
                ToggleButton toggle = item.Multiple ? new GkCheckBox() : new GkRadioButton();
                toggle.Margin = new Thickness(0, 2);
                {
                    toggle.Content = Label(item, choice);
                    toggle.Tag = choice.Value;
                    toggle.IsChecked = _model.IsChoiceSelected(name, choice.Value);
                    toggle.IsEnabled = !_model.IsChoiceDisabled(name, choice.Value);
                }
                toggle.GotFocus += (_, _) => { if (!_rebuilding) _model.FocusChoice(name, choice.Value); };
                toggle.Click += (_, _) => OnChoiceClicked(name, choice.Value);
                group.Children.Add(toggle);
            }
            _body.Children.Add(group);

            if (item.Input is { } input)
            {
                var box = new GkTextBox { Name = "PART_Input", PlaceholderText = input.AccessibilityLabel, Text = _model.InputDraft(name) ?? "", IsEnabled = !input.Disabled };
                box.GotFocus += (_, _) => { if (!_rebuilding) _model.FocusInput(name); };
                box.PropertyChanged += (_, change) =>
                {
                    if (change.Property != TextBox.TextProperty || _rebuilding || _model is null) return;
                    if (_model.InputDraft(name) == box.Text) return;
                    _typing = true;
                    try { _model.TypeInput(name, box.Text ?? ""); }
                    finally { _typing = false; }
                };
                _body.Children.Add(box);
            }

            _body.Children.Add(new TextBlock { Name = "PART_Error", Foreground = global::Avalonia.Media.Brushes.IndianRed, IsVisible = false, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap });
            RefreshChrome();
        }
        finally
        {
            _rebuilding = false;
        }
        ApplyFocus();
    }

    private object Label(QuestionnaireItem item, QuestionnaireChoice choice)
    {
        var shortcut = _model?.ShortcutForChoice(item.Name, choice.Value);
        var text = shortcut is null ? choice.AccessibilityLabel : $"{shortcut.ToUpperInvariant()}  {choice.AccessibilityLabel}";
        return choice.Description is { } d ? $"{text} — {d}" : text;
    }

    private void OnChoiceClicked(string item, string value)
    {
        if (_model is null) return;
        _model.Choose(item, value);
        if (_model.PendingConfirm)
        {
            _confirm?.Stop();
            _confirm = new DispatcherTimer { Interval = QuestionnaireModel.ChoiceConfirmDelay };
            _confirm.Tick += (_, _) =>
            {
                _confirm?.Stop();
                _model?.CompletePendingConfirm();
            };
            _confirm.Start();
        }
    }

    private void RefreshChrome()
    {
        if (_model is null) return;
        if (_progress is not null)
        {
            var p = _model.Progress;
            _progress.Text = _model.IsComplete ? "Complete" : $"{p.Current} / {p.Total}";
        }
        var nav = _model.Navigation;
        if (_back is not null) _back.IsVisible = nav.PreviousVisible;
        if (_next is not null) { _next.IsVisible = nav.NextVisible; _next.IsEnabled = nav.Confirmable; }
        if (_skip is not null) _skip.IsVisible = nav.SkipVisible;
        if (_submit is not null) { _submit.IsVisible = nav.SubmitVisible; _submit.IsEnabled = nav.Confirmable; }

        if (_body?.Children.OfType<TextBlock>().FirstOrDefault(t => t.Name == "PART_Error") is { } error && _model.CurrentItem is { } cur)
        {
            var text = _model.Error(cur) switch
            {
                QuestionnaireValidationError.Required => "This question is required.",
                QuestionnaireValidationError.Unanswered => "Please answer this question.",
                QuestionnaireValidationError.Message m => m.Text,
                _ => null,
            };
            error.Text = text;
            error.IsVisible = text is not null;
        }
    }

    /// <summary>Applies the model's focus to the matching control, and re-syncs selection state of the choices.</summary>
    private void ApplyFocus()
    {
        if (_body is null || _model is null) return;
        Control? target = _model.Focus switch
        {
            QuestionnaireFocus.Choice c => _body.GetVisualDescendants().OfType<ToggleButton>().FirstOrDefault(t => (string?)t.Tag == c.Value),
            QuestionnaireFocus.Input => _body.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(),
            QuestionnaireFocus.Item => _body.Children.OfType<StackPanel>().FirstOrDefault(),
            _ => null,
        };
        target?.Focus();
    }

    /// <summary>Maps the Avalonia key to the lowercase names <see cref="QuestionnaireModel.HandleKey"/> expects, or null for keys it ignores.</summary>
    internal static string? KeyName(Key key) => key switch
    {
        Key.Up => "up",
        Key.Down => "down",
        Key.Left => "left",
        Key.Right => "right",
        Key.Enter or Key.Return => "enter",
        >= Key.A and <= Key.Z => ((char)('a' + (key - Key.A))).ToString(),
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => ((char)('0' + (key - Key.NumPad0))).ToString(),
        _ => null,
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _model is null || KeyName(e.Key) is not { } name) return;
        var m = e.KeyModifiers;
        var key = new QuestionnaireKey(name, Control: m.HasFlag(KeyModifiers.Control), Shift: m.HasFlag(KeyModifiers.Shift), Alt: m.HasFlag(KeyModifiers.Alt), Platform: m.HasFlag(KeyModifiers.Meta));
        // A letter typed into the free-form input is text, not a shortcut.
        if (_model.IsCurrentInputFocused && name.Length == 1 && m == KeyModifiers.None) return;
        if (_model.HandleKey(key, OperatingSystem.IsMacOS()))
        {
            e.Handled = true;
            Rebuild();
        }
    }
}
