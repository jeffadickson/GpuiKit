namespace GpuiKit.Core;

public enum QuestionnaireItemStatus
{
    Unanswered,
    Answered,
    Skipped,
}

public enum QuestionnaireShortcutMode
{
    Letters,
    Numbers,
}

/// <summary>Why an item fails validation. Required/Unanswered carry no text (the presentation layer supplies the copy).</summary>
public abstract record QuestionnaireValidationError
{
    private QuestionnaireValidationError()
    {
    }

    public sealed record Required : QuestionnaireValidationError;

    public sealed record Unanswered : QuestionnaireValidationError;

    public sealed record Message(string Text) : QuestionnaireValidationError;
}

public abstract record QuestionnaireSchemaError
{
    private QuestionnaireSchemaError()
    {
    }

    public sealed record DuplicateItem(string Item) : QuestionnaireSchemaError;

    public sealed record DuplicateChoice(string Item, string Choice) : QuestionnaireSchemaError;

    public sealed record MultipleDefaultsForSingleItem(string Item) : QuestionnaireSchemaError;

    public sealed record UnknownItem(string Item) : QuestionnaireSchemaError;

    public sealed record UnknownChoice(string Item, string Choice) : QuestionnaireSchemaError;

    public sealed record AnswerDoesNotMatchItem(string Item) : QuestionnaireSchemaError;
}

public sealed class QuestionnaireSchemaException(QuestionnaireSchemaError error) : Exception($"Questionnaire schema error: {error}")
{
    public QuestionnaireSchemaError Error { get; } = error;
}

/// <summary>An answer: chosen values (schema order) and an optional free-form text. Input drafts are excluded.</summary>
public sealed record QuestionnaireAnswer(IReadOnlyList<string> Choices, string? Freeform)
{
    public static QuestionnaireAnswer Empty { get; } = new(Array.Empty<string>(), null);

    public static QuestionnaireAnswer OfChoices(params string[] choices) => new(choices, null);

    public QuestionnaireAnswer WithFreeform(string value) => this with { Freeform = value };

    public bool IsEmpty => Choices.Count == 0 && Freeform is null;

    public bool SameAs(QuestionnaireAnswer other) => Freeform == other.Freeform && Choices.SequenceEqual(other.Choices);
}

public sealed record QuestionnaireChoice(string Value, string AccessibilityLabel, string? Description = null, bool Disabled = false, bool DefaultSelected = false);

public sealed record QuestionnaireInput(string AccessibilityLabel, bool Disabled = false, string InitialValue = "");

/// <summary>Context handed to a validator: the item, its answer, and every enabled item's answer.</summary>
public sealed record QuestionnaireValidationContext(string Item, QuestionnaireAnswer Answer, IReadOnlyDictionary<string, QuestionnaireAnswer> Answers);

/// <summary>An item definition. Validator returns null for valid, or an error message.</summary>
public sealed record QuestionnaireItem(string Name, string AccessibilityLabel)
{
    public string? Description { get; init; }

    public bool Required { get; init; }

    public bool Multiple { get; init; }

    public bool Disabled { get; init; }

    public IReadOnlyList<QuestionnaireChoice> Choices { get; init; } = Array.Empty<QuestionnaireChoice>();

    public QuestionnaireInput? Input { get; init; }

    public Func<QuestionnaireValidationContext, string?>? Validator { get; init; }
}

/// <summary>
/// Where keyboard focus sits within the questionnaire. Replaces GPUI focus handles: the host reports the real focused control through
/// <see cref="QuestionnaireModel.Focus"/> and the model decides where arrows and shortcuts move it.
/// </summary>
public abstract record QuestionnaireFocus
{
    private QuestionnaireFocus()
    {
    }

    /// <summary>Nothing in this questionnaire is focused.</summary>
    public sealed record None : QuestionnaireFocus;

    /// <summary>The current item's group element (the container, not an answer).</summary>
    public sealed record Item : QuestionnaireFocus;

    /// <summary>One of the current item's choices.</summary>
    public sealed record Choice(string Value) : QuestionnaireFocus;

    /// <summary>The current item's free-form input.</summary>
    public sealed record Input : QuestionnaireFocus;
}

/// <summary>A keystroke as the router needs it. <see cref="Key"/> uses GPUI names: "enter", "up", "down", "left", "right", or a character.</summary>
public sealed record QuestionnaireKey(string Key, bool Control = false, bool Shift = false, bool Alt = false, bool Platform = false, bool IsHeld = false, bool IsImeInProgress = false, bool PreferCharacterInput = false)
{
    public int ModifierCount => (Control ? 1 : 0) + (Shift ? 1 : 0) + (Alt ? 1 : 0) + (Platform ? 1 : 0);

    /// <summary>GPUI "secondary" modifier: Cmd on macOS, Ctrl elsewhere.</summary>
    public bool Secondary(bool isMac) => isMac ? Platform : Control;
}

public sealed record QuestionnaireProgress(int Current, int Total);

public sealed record QuestionnaireNavigationState(bool PreviousVisible, bool NextVisible, bool SkipVisible, bool SubmitVisible, bool Confirmable);

public sealed record QuestionnaireSubmissionItem(string Name, QuestionnaireItemStatus Status, QuestionnaireAnswer Answer);

public sealed record QuestionnaireSubmission(IReadOnlyList<QuestionnaireSubmissionItem> Items);

/// <summary>Events in the order Rust emits them.</summary>
public abstract record QuestionnaireEvent
{
    private QuestionnaireEvent()
    {
    }

    public sealed record CurrentItemChanged(string? Previous, string? Current) : QuestionnaireEvent;

    public sealed record AnswerChanged(string Item, QuestionnaireAnswer Answer, QuestionnaireItemStatus Status) : QuestionnaireEvent;

    public sealed record Completed(QuestionnaireSubmission Submission) : QuestionnaireEvent;

    public sealed record Submit(QuestionnaireSubmission Submission) : QuestionnaireEvent;
}

/// <summary>
/// Multi-step question/answer flow: schema validation, per-item answers (choices and free-form), required/optional/skip, validation errors, navigation among
/// enabled items, submit, shortcuts and single-choice auto-confirm. Port of the pure logic of <c>QuestionnaireState</c>
/// (base/questionnaire/state.rs). GPUI focus handles and <c>InputState</c> entities are not modelled: the free-form draft is a plain string the host sets with
/// <see cref="SetInputValue"/>, and the 150ms hold before a chosen single answer confirms is an explicit <see cref="CompletePendingConfirm"/> the UI timer calls.
/// </summary>
public sealed class QuestionnaireModel
{
    /// <summary>How long a newly chosen single answer stays on screen before confirming (Rust <c>CHOICE_CONFIRM_DELAY</c>).</summary>
    public static readonly TimeSpan ChoiceConfirmDelay = TimeSpan.FromMilliseconds(150);

    private sealed class Runtime
    {
        public bool Disabled;
        public bool[] ChoiceDisabled = Array.Empty<bool>();
        public bool InputDisabled;
        public List<string> Choices = new();
        public string? Freeform;
        public QuestionnaireAnswer InitialAnswer = QuestionnaireAnswer.Empty;
        public string InitialInputValue = "";
        public string InputDraft = "";
        public bool Skipped;
        public bool ValidationAttempted;
        public QuestionnaireValidationError? InternalError;
        public QuestionnaireValidationError? ExternalError;
    }

    private readonly IReadOnlyList<QuestionnaireItem> _items;
    private readonly List<Runtime> _runtime = new();
    private readonly string? _initialCurrent;
    private int? _current;
    private int? _pendingConfirm;
    private QuestionnaireFocus _focus = new QuestionnaireFocus.None();

    public QuestionnaireModel(IEnumerable<QuestionnaireItem> items)
    {
        _items = items.ToList();
        ValidateSchema(_items);
        foreach (var item in _items)
        {
            var rt = new Runtime
            {
                Disabled = item.Disabled,
                ChoiceDisabled = item.Choices.Select(c => c.Disabled).ToArray(),
                InputDisabled = item.Input?.Disabled ?? true,
                Choices = item.Choices.Where(c => c.DefaultSelected && !c.Disabled).Select(c => c.Value).ToList(),
            };
            if (item.Input is { } input)
            {
                rt.InitialInputValue = input.InitialValue;
                rt.InputDraft = input.InitialValue;
                if (input.InitialValue.Trim().Length > 0 && !input.Disabled)
                {
                    if (!item.Multiple)
                    {
                        rt.Choices.Clear();
                    }
                    rt.Freeform = input.InitialValue;
                }
            }
            rt.InitialAnswer = new QuestionnaireAnswer(rt.Choices.ToList(), rt.Freeform);
            _runtime.Add(rt);
        }
        _current = _runtime.FindIndex(r => !r.Disabled) is var ix && ix >= 0 ? ix : null;
        _initialCurrent = _current is { } c ? _items[c].Name : null;
    }

    public event Action<QuestionnaireEvent>? Event;

    public QuestionnaireShortcutMode? ShortcutMode { get; private set; }

    public bool IsComplete { get; private set; }

    public string? CurrentItem => _current is { } c ? _items[c].Name : null;

    /// <summary>Zero-based position of the current item among ENABLED items.</summary>
    public int? CurrentIndex => _current is { } c ? EnabledIndices().ToList().IndexOf(c) : null;

    public int Total => EnabledIndices().Count();

    public QuestionnaireProgress Progress => new(CurrentIndex is { } i ? i + 1 : 0, Total);

    public QuestionnaireModel WithShortcuts(QuestionnaireShortcutMode mode)
    {
        ShortcutMode = mode;
        return this;
    }

    public QuestionnaireModel WithCurrentItem(string name)
    {
        var ix = ItemIx(name);
        if (!_runtime[ix].Disabled)
        {
            _current = ix;
        }
        return this;
    }

    private static void ValidateSchema(IReadOnlyList<QuestionnaireItem> items)
    {
        var names = new HashSet<string>();
        foreach (var item in items)
        {
            if (!names.Add(item.Name))
            {
                throw new QuestionnaireSchemaException(new QuestionnaireSchemaError.DuplicateItem(item.Name));
            }
            var values = new HashSet<string>();
            var defaults = 0;
            foreach (var choice in item.Choices)
            {
                if (!values.Add(choice.Value))
                {
                    throw new QuestionnaireSchemaException(new QuestionnaireSchemaError.DuplicateChoice(item.Name, choice.Value));
                }
                defaults += choice.DefaultSelected ? 1 : 0;
            }
            if (!item.Multiple && defaults > 1)
            {
                throw new QuestionnaireSchemaException(new QuestionnaireSchemaError.MultipleDefaultsForSingleItem(item.Name));
            }
        }
    }

    // ---- reads ----

    public QuestionnaireItem? ItemDefinition(string name) => _items.FirstOrDefault(i => i.Name == name);

    public QuestionnaireItemStatus? ItemStatus(string name) => ItemIxOpt(name) is { } ix ? Status(ix) : null;

    public bool IsItemDisabled(string name) => ItemIxOpt(name) is { } ix && _runtime[ix].Disabled;

    public bool IsItemInvalid(string name) => ItemIxOpt(name) is { } ix && ErrorAt(ix) is not null;

    public bool IsChoiceSelected(string item, string value) =>
        ItemIxOpt(item) is { } ix && ChoiceIxOpt(ix, value) is not null && _runtime[ix].Choices.Contains(value);

    public bool IsChoiceDisabled(string item, string value) =>
        ItemIxOpt(item) is { } ix && ChoiceIxOpt(ix, value) is { } c && (_runtime[ix].Disabled || _runtime[ix].ChoiceDisabled[c]);

    /// <summary>The draft text of an item's input (separate from the semantic answer).</summary>
    public string? InputDraft(string name) => ItemIxOpt(name) is { } ix && _items[ix].Input is not null ? _runtime[ix].InputDraft : null;

    /// <summary>One-based position of a choice among its item's enabled choices, with the enabled total.</summary>
    public (int Position, int Total)? ChoicePosition(string item, string value)
    {
        if (ItemDefinition(item) is not { } def)
        {
            return null;
        }
        var enabled = def.Choices.Where(c => !IsChoiceDisabled(item, c.Value)).ToList();
        var pos = enabled.FindIndex(c => c.Value == value);
        return pos >= 0 ? (pos + 1, enabled.Count) : null;
    }

    public QuestionnaireNavigationState Navigation
    {
        get
        {
            if (CurrentIndex is not { } ix || _current is not { } item)
            {
                return new QuestionnaireNavigationState(false, false, false, false, false);
            }
            var total = Total;
            return new QuestionnaireNavigationState(ix > 0, ix + 1 < total, !_items[item].Required, ix + 1 == total, Status(item) != QuestionnaireItemStatus.Unanswered);
        }
    }

    public QuestionnaireAnswer? Answer(string name) => ItemIxOpt(name) is { } ix ? EffectiveAnswer(ix) : null;

    /// <summary>Answers of every enabled item, in schema order.</summary>
    public IReadOnlyDictionary<string, QuestionnaireAnswer> Answers() =>
        EnabledIndices().ToDictionary(ix => _items[ix].Name, EffectiveAnswer);

    public QuestionnaireValidationError? Error(string name) => ItemIxOpt(name) is { } ix ? ErrorAt(ix) : null;

    // ---- shortcuts ----

    public string? ShortcutForChoice(string item, string value)
    {
        if (ShortcutMode is not { } mode || ItemIxOpt(item) is not { } itemIx || ChoiceIxOpt(itemIx, value) is not { } choiceIx)
        {
            return null;
        }
        if (_runtime[itemIx].Disabled || _runtime[itemIx].ChoiceDisabled[choiceIx])
        {
            return null;
        }
        var enabledPosition = Enumerable.Range(0, choiceIx + 1).Count(i => !_runtime[itemIx].ChoiceDisabled[i]) - 1;
        if (enabledPosition < 0)
        {
            return null;
        }
        return mode switch
        {
            QuestionnaireShortcutMode.Letters when enabledPosition < 26 => ((char)('A' + enabledPosition)).ToString(),
            QuestionnaireShortcutMode.Numbers when enabledPosition < 9 => (enabledPosition + 1).ToString(),
            _ => null,
        };
    }

    public string? ChoiceForShortcut(string item, string key)
    {
        if (ItemIxOpt(item) is not { } ix)
        {
            return null;
        }
        return _items[ix].Choices
            .FirstOrDefault(c => ShortcutForChoice(item, c.Value) is { } s && string.Equals(s, key, StringComparison.OrdinalIgnoreCase))?.Value;
    }

    /// <summary>Applies a shortcut key to the current item's choice (as a person's activation: single answers confirm).</summary>
    public bool ActivateShortcut(string key)
    {
        if (_current is not { } ix || ChoiceForShortcut(_items[ix].Name, key) is not { } choice)
        {
            return false;
        }
        Choose(_items[ix].Name, choice);
        return true;
    }

    // ---- setters ----

    public void SetCurrentItem(string name)
    {
        var ix = ItemIx(name);
        if (!_runtime[ix].Disabled)
        {
            _pendingConfirm = null;
            _current = ix;
        }
    }

    /// <summary>Silently replaces an item's answer (no AnswerChanged event). Choices are normalised to schema order without duplicates.</summary>
    public void SetAnswer(string item, QuestionnaireAnswer answer)
    {
        var itemIx = ItemIx(item);
        var before = EffectiveAnswer(itemIx);
        var beforeStatus = Status(itemIx);
        var freeform = answer.Freeform is { } f && f.Trim().Length == 0 ? null : answer.Freeform;
        CheckAnswer(itemIx, answer.Choices, freeform);
        var normalized = _items[itemIx].Choices.Where(c => answer.Choices.Contains(c.Value)).Select(c => c.Value).ToList();
        _runtime[itemIx].Choices = normalized;
        _runtime[itemIx].Freeform = freeform;
        _runtime[itemIx].Skipped = false;
        if (freeform is not null && _items[itemIx].Input is not null)
        {
            _runtime[itemIx].InputDraft = freeform;
        }
        if (!before.SameAs(EffectiveAnswer(itemIx)) || beforeStatus != Status(itemIx))
        {
            AnswerDidChange(itemIx, emit: false);
        }
    }

    /// <summary>Sets an item's input text; the answer follows it (blank clears the free-form answer; non-blank clears single-choice picks).</summary>
    public void SetInputValue(string item, string value) => SetInputValue(item, value, emit: false);

    /// <summary>Same, but as typed by a person: emits AnswerChanged when the semantic answer changes.</summary>
    public void TypeInput(string item, string value) => SetInputValue(item, value, emit: true);

    private void SetInputValue(string item, string value, bool emit)
    {
        var ix = ItemIx(item);
        if (_items[ix].Input is null)
        {
            throw new QuestionnaireSchemaException(new QuestionnaireSchemaError.AnswerDoesNotMatchItem(_items[ix].Name));
        }
        _runtime[ix].InputDraft = value;
        SyncInputAnswer(ix, emit);
    }

    public void SetItemDisabled(string name, bool disabled)
    {
        var ix = ItemIx(name);
        if (_runtime[ix].Disabled == disabled)
        {
            return;
        }
        _runtime[ix].Disabled = disabled;
        _pendingConfirm = null;
        IsComplete = false;
        if (_current == ix && disabled)
        {
            // next enabled item after, else the nearest enabled before
            _current = EnabledIndices().Where(c => c > ix).Cast<int?>().FirstOrDefault()
                ?? EnabledIndices().Where(c => c < ix).Cast<int?>().LastOrDefault();
        }
        else if (_current is null && !disabled)
        {
            _current = ix;
        }
    }

    public void SetChoiceDisabled(string item, string value, bool disabled)
    {
        var itemIx = ItemIx(item);
        var choiceIx = ChoiceIx(itemIx, value);
        if (_runtime[itemIx].ChoiceDisabled[choiceIx] == disabled)
        {
            return;
        }
        _runtime[itemIx].ChoiceDisabled[choiceIx] = disabled;
        AnswerDidChange(itemIx, emit: false);
    }

    public void SetExternalError(string item, string message)
    {
        _runtime[ItemIx(item)].ExternalError = new QuestionnaireValidationError.Message(message);
        IsComplete = false;
    }

    public void ClearExternalError(string item) => _runtime[ItemIx(item)].ExternalError = null;

    public void Reset()
    {
        for (var ix = 0; ix < _items.Count; ix++)
        {
            var rt = _runtime[ix];
            rt.Choices = rt.InitialAnswer.Choices.ToList();
            rt.Freeform = rt.InitialAnswer.Freeform;
            rt.Skipped = false;
            rt.ValidationAttempted = false;
            rt.InternalError = null;
            if (_items[ix].Input is not null)
            {
                rt.InputDraft = rt.InitialInputValue;
            }
        }
        IsComplete = false;
        _pendingConfirm = null;
        _current = _initialCurrent is { } name ? ItemIxOpt(name) : null;
        if (_current is { } c && _runtime[c].Disabled)
        {
            _current = EnabledIndices().Cast<int?>().FirstOrDefault();
        }
    }

    // ---- choosing ----

    /// <summary>Selects (single) or toggles (multiple) a choice WITHOUT confirming. Arrow-key radio movement uses this.</summary>
    public void ActivateChoice(string item, string value)
    {
        var itemIx = ItemIx(item);
        var choiceIx = ChoiceIx(itemIx, value);
        if (_runtime[itemIx].Disabled || _runtime[itemIx].ChoiceDisabled[choiceIx])
        {
            return;
        }
        var before = EffectiveAnswer(itemIx);
        var beforeStatus = Status(itemIx);
        var rt = _runtime[itemIx];
        if (_items[itemIx].Multiple)
        {
            if (!rt.Choices.Remove(value))
            {
                rt.Choices.Add(value);
            }
        }
        else
        {
            rt.Choices.Clear();
            rt.Choices.Add(value);
            rt.Freeform = null;
        }
        rt.Skipped = false;
        if (!before.SameAs(EffectiveAnswer(itemIx)) || beforeStatus != Status(itemIx))
        {
            AnswerDidChange(itemIx, emit: true);
        }
    }

    /// <summary>
    /// A person's activation of a choice (click, Space/Enter, shortcut). Multiple: only toggles. Single: selects, then confirms the item as
    /// <see cref="ConfirmCurrent"/> does. A changed answer is held briefly first (see <see cref="PendingConfirm"/>/<see cref="CompletePendingConfirm"/>);
    /// choosing the already-selected answer confirms at once. With <paramref name="reduceMotion"/> the hold is skipped.
    /// </summary>
    public void Choose(string item, string value, bool reduceMotion = false)
    {
        var itemIx = ItemIx(item);
        var choiceIx = ChoiceIx(itemIx, value);
        if (_runtime[itemIx].Disabled || _runtime[itemIx].ChoiceDisabled[choiceIx])
        {
            return;
        }
        var before = EffectiveAnswer(itemIx);
        ActivateChoice(item, value);
        if (_items[itemIx].Multiple || _current != itemIx)
        {
            return;
        }
        if (before.SameAs(EffectiveAnswer(itemIx)))
        {
            ConfirmCurrent();
        }
        else if (reduceMotion)
        {
            ConfirmCurrent();
        }
        else
        {
            _pendingConfirm = itemIx;
        }
    }

    /// <summary>True while a chosen single answer is being held on screen before confirming.</summary>
    public bool PendingConfirm => _pendingConfirm is not null;

    /// <summary>Runs the held confirm (the UI calls this after <see cref="ChoiceConfirmDelay"/>); does nothing if another item became current meanwhile.</summary>
    public bool CompletePendingConfirm()
    {
        if (_pendingConfirm is not { } itemIx)
        {
            return false;
        }
        _pendingConfirm = null;
        return _current == itemIx && ConfirmCurrent();
    }

    // ---- navigation ----

    public bool ConfirmCurrent()
    {
        if (CurrentIndex is not { } ix)
        {
            return false;
        }
        return ix + 1 == Total ? Submit() : GoNext();
    }

    public bool GoPrevious()
    {
        _pendingConfirm = null;
        if (CurrentIndex is not { } ix || ix == 0)
        {
            return false;
        }
        ChangeCurrent(EnabledIndices().ElementAt(ix - 1));
        return true;
    }

    public bool GoNext()
    {
        _pendingConfirm = null;
        if (_current is not { } current)
        {
            return false;
        }
        if (!ValidateItem(current))
        {
            FocusInvalidItem(_items[current].Name);
            return false;
        }
        if (CurrentIndex is not { } ix)
        {
            return false;
        }
        var enabled = EnabledIndices().ToList();
        if (ix + 1 >= enabled.Count)
        {
            return false;
        }
        ChangeCurrent(enabled[ix + 1]);
        return true;
    }

    public bool SkipCurrent()
    {
        if (_current is not { } ix || _items[ix].Required)
        {
            return false;
        }
        _runtime[ix].Choices.Clear();
        _runtime[ix].Freeform = null;
        _runtime[ix].Skipped = true;
        IsComplete = false;
        EmitAnswerChanged(ix);
        return CurrentIndex is { } c && c + 1 == Total ? Submit() : GoNext();
    }

    /// <summary>Validates every enabled item. On failure returns to the first invalid item and returns false; otherwise emits Completed (once) then Submit.</summary>
    public bool Submit()
    {
        _pendingConfirm = null;
        int? firstInvalid = null;
        foreach (var ix in EnabledIndices().ToList())
        {
            if (!ValidateItem(ix) && firstInvalid is null)
            {
                firstInvalid = ix;
            }
        }
        if (firstInvalid is { } bad)
        {
            ChangeCurrent(bad);
            FocusInvalidItem(_items[bad].Name);
            return false;
        }

        var submission = BuildSubmission();
        if (!IsComplete)
        {
            IsComplete = true;
            Event?.Invoke(new QuestionnaireEvent.Completed(submission));
        }
        Event?.Invoke(new QuestionnaireEvent.Submit(submission));
        return true;
    }


    // ---- focus model (replaces GPUI focus handles) ----

    /// <summary>Where focus currently is. The host sets it from real focus changes; the model also moves it when it handles keys.</summary>
    public QuestionnaireFocus Focus
    {
        get => _focus;
        set => _focus = value;
    }

    public bool IsCurrentInputFocused => _focus is QuestionnaireFocus.Input && _current is { } c && _items[c].Input is not null;

    /// <summary>Whether the active item's free-form input currently holds text. Decides whether an arrow key moves focus or edits the draft.</summary>
    public bool CurrentInputHasText => _current is { } c && _items[c].Input is not null && _runtime[c].InputDraft.Trim().Length > 0;

    /// <summary>The focused choice of the current item, if a choice is focused.</summary>
    public string? FocusedCurrentChoice =>
        _focus is QuestionnaireFocus.Choice { Value: var v } && _current is { } c && ChoiceIxOpt(c, v) is not null ? v : null;

    /// <summary>Focuses the current item's group element.</summary>
    public bool FocusCurrentItem()
    {
        if (_current is null)
        {
            return false;
        }
        _focus = new QuestionnaireFocus.Item();
        return true;
    }

    public bool FocusChoice(string item, string value)
    {
        if (ItemIxOpt(item) is not { } itemIx || ChoiceIxOpt(itemIx, value) is null)
        {
            return false;
        }
        _focus = new QuestionnaireFocus.Choice(value);
        return true;
    }

    public bool FocusInput(string item)
    {
        if (ItemIxOpt(item) is not { } ix || _items[ix].Input is null)
        {
            return false;
        }
        _focus = new QuestionnaireFocus.Input();
        return true;
    }

    /// <summary>
    /// Focuses the most relevant control of an invalid item: the filled input, else the first selected enabled choice, else the first enabled choice,
    /// else the enabled input, else the item group.
    /// </summary>
    public bool FocusInvalidItem(string item)
    {
        if (ItemIxOpt(item) is not { } itemIx)
        {
            return false;
        }
        var rt = _runtime[itemIx];
        if (rt.Freeform is not null && !rt.InputDisabled && _items[itemIx].Input is not null)
        {
            _focus = new QuestionnaireFocus.Input();
            return true;
        }
        for (var i = 0; i < _items[itemIx].Choices.Count; i++)
        {
            if (rt.Choices.Contains(_items[itemIx].Choices[i].Value) && !rt.ChoiceDisabled[i])
            {
                _focus = new QuestionnaireFocus.Choice(_items[itemIx].Choices[i].Value);
                return true;
            }
        }
        var firstEnabled = Array.FindIndex(rt.ChoiceDisabled, d => !d);
        if (firstEnabled >= 0)
        {
            _focus = new QuestionnaireFocus.Choice(_items[itemIx].Choices[firstEnabled].Value);
            return true;
        }
        if (!rt.InputDisabled && _items[itemIx].Input is not null)
        {
            _focus = new QuestionnaireFocus.Input();
            return true;
        }
        _focus = new QuestionnaireFocus.Item();
        return true;
    }

    public bool FocusPreviousAnswer() => FocusAdjacentAnswer(-1);

    public bool FocusNextAnswer() => FocusAdjacentAnswer(1);

    private abstract record Target
    {
        private Target()
        {
        }

        public sealed record ChoiceTarget(int Index) : Target;

        public sealed record InputTarget : Target;
    }

    /// <summary>
    /// Moves focus to the previous/next answer control (enabled choices then the input), wrapping. From the item group it first lands on an existing answer.
    /// Inside a radio group moving to another radio is left to <see cref="MoveCurrentRadio"/> (returns false). Moving onto a single-answer radio selects it.
    /// </summary>
    private bool FocusAdjacentAnswer(int direction)
    {
        if (_current is not { } itemIx)
        {
            return false;
        }
        if (IsCurrentInputFocused && CurrentInputHasText)
        {
            return false;
        }
        var rt = _runtime[itemIx];
        var item = _items[itemIx];

        var targets = new List<Target>();
        for (var i = 0; i < item.Choices.Count; i++)
        {
            if (!rt.ChoiceDisabled[i]) targets.Add(new Target.ChoiceTarget(i));
        }
        if (item.Input is not null && !rt.InputDisabled)
        {
            targets.Add(new Target.InputTarget());
        }
        if (targets.Count == 0)
        {
            return false;
        }

        int? focused = null;
        for (var t = 0; t < targets.Count; t++)
        {
            var isFocused = targets[t] switch
            {
                Target.ChoiceTarget c => _focus is QuestionnaireFocus.Choice { Value: var v } && v == item.Choices[c.Index].Value,
                _ => IsCurrentInputFocused,
            };
            if (isFocused) { focused = t; break; }
        }

        // From the item group, land on an existing answer first (last one going back, first one going forward).
        if (focused is null && _focus is QuestionnaireFocus.Item)
        {
            var filled = new List<int>();
            for (var t = 0; t < targets.Count; t++)
            {
                if (targets[t] is Target.ChoiceTarget c && rt.Choices.Contains(item.Choices[c.Index].Value)) filled.Add(t);
                else if (targets[t] is Target.InputTarget && rt.Freeform is not null) filled.Add(t);
            }
            int? filledIx = direction < 0 ? (filled.Count > 0 ? filled[^1] : null) : (filled.Count > 0 ? filled[0] : null);
            if (filledIx is { } fi)
            {
                _focus = targets[fi] is Target.ChoiceTarget c2
                    ? new QuestionnaireFocus.Choice(item.Choices[c2.Index].Value)
                    : new QuestionnaireFocus.Input();
                return true;
            }
        }

        int targetIx;
        if (focused is { } f)
        {
            targetIx = direction < 0 ? (f == 0 ? targets.Count - 1 : f - 1) : (f + 1) % targets.Count;
        }
        else
        {
            targetIx = direction < 0 ? targets.Count - 1 : 0;
        }

        // Radio-to-radio movement belongs to the radio group (MoveCurrentRadio); crossing to/from the input stays here.
        if (!item.Multiple && focused is { } fo && targets[fo] is Target.ChoiceTarget && targets[targetIx] is Target.ChoiceTarget)
        {
            return false;
        }

        switch (targets[targetIx])
        {
            case Target.ChoiceTarget c3:
                if (!item.Multiple)
                {
                    ActivateChoice(item.Name, item.Choices[c3.Index].Value);
                }
                _focus = new QuestionnaireFocus.Choice(item.Choices[c3.Index].Value);
                break;
            default:
                _focus = new QuestionnaireFocus.Input();
                break;
        }
        return true;
    }

    /// <summary>
    /// Radio-group arrow movement (single-answer item, input not focused): activates the next/previous ENABLED choice, wrapping, and focuses it. Never confirms.
    /// Starts from the focused choice, else the selected one, else the first (down) or last (up).
    /// </summary>
    public bool MoveCurrentRadio(int direction)
    {
        if (_current is not { } itemIx || _items[itemIx].Multiple || IsCurrentInputFocused)
        {
            return false;
        }
        var enabled = Enumerable.Range(0, _items[itemIx].Choices.Count).Where(i => !_runtime[itemIx].ChoiceDisabled[i]).ToList();
        if (enabled.Count == 0)
        {
            return false;
        }
        int? current = null;
        if (FocusedCurrentChoice is { } fc)
        {
            var pos = enabled.FindIndex(i => _items[itemIx].Choices[i].Value == fc);
            if (pos >= 0) current = pos;
        }
        if (current is null)
        {
            var pos = enabled.FindIndex(i => _runtime[itemIx].Choices.Contains(_items[itemIx].Choices[i].Value));
            if (pos >= 0) current = pos;
        }
        var target = (current, direction < 0) switch
        {
            ({ } ix, true) => ix == 0 ? enabled.Count - 1 : ix - 1,
            ({ } ix, false) => (ix + 1) % enabled.Count,
            (null, true) => enabled.Count - 1,
            (null, false) => 0,
        };
        var choice = _items[itemIx].Choices[enabled[target]].Value;
        ActivateChoice(_items[itemIx].Name, choice);
        _focus = new QuestionnaireFocus.Choice(choice);
        return true;
    }

    /// <summary>Whether the focused answer already holds an answer, so Enter may confirm.</summary>
    private bool FocusedAnswerIsFilled()
    {
        if (CurrentItem is not { } item)
        {
            return false;
        }
        if (IsCurrentInputFocused)
        {
            return Answer(item)?.Freeform is not null;
        }
        return FocusedCurrentChoice is { } v && IsChoiceSelected(item, v);
    }

    /// <summary>
    /// Routes a key press to questionnaire behaviour and reports whether it was consumed. Contract: arrows move between answers and items, Enter confirms a
    /// filled answer, a bare letter or digit activates a shortcut; Secondary+Enter always confirms. Port of <c>handle_key_down</c> in keyboard.rs.
    /// </summary>
    public bool HandleKey(QuestionnaireKey e, bool isMac = false)
    {
        if (e.IsHeld || e.PreferCharacterInput || e.IsImeInProgress)
        {
            return false;
        }
        var key = e.Key;
        var inputFocused = IsCurrentInputFocused;
        var inputHasText = inputFocused && CurrentInputHasText;
        var singleRadioFocused = CurrentItem is { } ci
            && ItemDefinition(ci) is { Multiple: false }
            && FocusedCurrentChoice is not null;

        if (key == "enter" && e.Secondary(isMac) && e.ModifierCount == 1)
        {
            return ConfirmCurrent();
        }
        if (e.ModifierCount != 0)
        {
            return false;
        }
        if (inputFocused)
        {
            return key switch
            {
                "enter" when FocusedAnswerIsFilled() => ConfirmCurrent(),
                "up" when !inputHasText => FocusPreviousAnswer(),
                "down" when !inputHasText => FocusNextAnswer(),
                _ => false,
            };
        }
        return key switch
        {
            "up" => FocusPreviousAnswer() || (singleRadioFocused && MoveCurrentRadio(-1)),
            "down" => FocusNextAnswer() || (singleRadioFocused && MoveCurrentRadio(1)),
            "left" when singleRadioFocused => MoveCurrentRadio(-1),
            "right" when singleRadioFocused => MoveCurrentRadio(1),
            "left" => GoPrevious(),
            "right" when Navigation.Confirmable => GoNext(),
            "right" => false,
            "enter" when FocusedAnswerIsFilled() => ConfirmCurrent(),
            "enter" => false,
            _ => ActivateShortcut(key),
        };
    }

    // ---- internals ----

    private void ChangeCurrent(int? next)
    {
        if (_current == next)
        {
            return;
        }
        _pendingConfirm = null;
        var previous = _current is { } p ? _items[p].Name : null;
        _current = next;
        FocusCurrentItem();
        Event?.Invoke(new QuestionnaireEvent.CurrentItemChanged(previous, next is { } n ? _items[n].Name : null));
    }

    private IEnumerable<int> EnabledIndices() =>
        _runtime.Select((r, ix) => (r, ix)).Where(x => !x.r.Disabled).Select(x => x.ix);

    private int ItemIx(string name) =>
        ItemIxOpt(name) ?? throw new QuestionnaireSchemaException(new QuestionnaireSchemaError.UnknownItem(name));

    private int? ItemIxOpt(string name)
    {
        for (var i = 0; i < _items.Count; i++)
        {
            if (_items[i].Name == name) return i;
        }
        return null;
    }

    private int ChoiceIx(int itemIx, string value) =>
        ChoiceIxOpt(itemIx, value) ?? throw new QuestionnaireSchemaException(new QuestionnaireSchemaError.UnknownChoice(_items[itemIx].Name, value));

    private int? ChoiceIxOpt(int itemIx, string value)
    {
        var choices = _items[itemIx].Choices;
        for (var i = 0; i < choices.Count; i++)
        {
            if (choices[i].Value == value) return i;
        }
        return null;
    }

    private void CheckAnswer(int itemIx, IReadOnlyList<string> choices, string? freeform)
    {
        var item = _items[itemIx];
        var sources = choices.Count + (freeform is not null ? 1 : 0);
        if ((!item.Multiple && sources > 1) || (freeform is not null && item.Input is null))
        {
            throw new QuestionnaireSchemaException(new QuestionnaireSchemaError.AnswerDoesNotMatchItem(item.Name));
        }
        foreach (var choice in choices)
        {
            var choiceIx = ChoiceIx(itemIx, choice);
            if (_runtime[itemIx].ChoiceDisabled[choiceIx])
            {
                throw new QuestionnaireSchemaException(new QuestionnaireSchemaError.AnswerDoesNotMatchItem(item.Name));
            }
        }
    }

    private void SyncInputAnswer(int itemIx, bool emit)
    {
        var rt = _runtime[itemIx];
        if (rt.Disabled || rt.InputDisabled)
        {
            return;
        }
        var before = EffectiveAnswer(itemIx);
        var beforeStatus = Status(itemIx);
        var value = rt.InputDraft;
        if (value.Trim().Length == 0)
        {
            rt.Freeform = null;
        }
        else
        {
            if (!_items[itemIx].Multiple)
            {
                rt.Choices.Clear();
            }
            rt.Freeform = value;
            rt.Skipped = false;
        }
        if (!before.SameAs(EffectiveAnswer(itemIx)) || beforeStatus != Status(itemIx))
        {
            AnswerDidChange(itemIx, emit);
        }
    }

    private void AnswerDidChange(int itemIx, bool emit)
    {
        _pendingConfirm = null;
        if (_runtime[itemIx].ValidationAttempted)
        {
            ValidateItem(itemIx);
        }
        else
        {
            _runtime[itemIx].InternalError = null;
        }
        IsComplete = false;
        if (emit)
        {
            EmitAnswerChanged(itemIx);
        }
    }

    private void EmitAnswerChanged(int itemIx) =>
        Event?.Invoke(new QuestionnaireEvent.AnswerChanged(_items[itemIx].Name, EffectiveAnswer(itemIx), Status(itemIx)));

    private bool ValidateItem(int itemIx)
    {
        var rt = _runtime[itemIx];
        if (rt.Disabled || rt.Skipped)
        {
            return true;
        }
        rt.ValidationAttempted = true;
        var answer = EffectiveAnswer(itemIx);
        QuestionnaireValidationError? error;
        if (answer.IsEmpty)
        {
            error = _items[itemIx].Required ? new QuestionnaireValidationError.Required() : new QuestionnaireValidationError.Unanswered();
        }
        else if (_items[itemIx].Validator is { } validator)
        {
            error = validator(new QuestionnaireValidationContext(_items[itemIx].Name, answer, Answers())) is { } message
                ? new QuestionnaireValidationError.Message(message)
                : null;
        }
        else
        {
            error = null;
        }
        rt.InternalError = error;
        return ErrorAt(itemIx) is null;
    }

    private QuestionnaireValidationError? ErrorAt(int itemIx)
    {
        var rt = _runtime[itemIx];
        if (rt.Skipped || rt.Disabled)
        {
            return null;
        }
        return rt.ExternalError ?? (rt.ValidationAttempted ? rt.InternalError : null);
    }

    private QuestionnaireItemStatus Status(int itemIx) =>
        _runtime[itemIx].Skipped ? QuestionnaireItemStatus.Skipped
        : EffectiveAnswer(itemIx).IsEmpty ? QuestionnaireItemStatus.Unanswered
        : QuestionnaireItemStatus.Answered;

    /// <summary>The answer as seen from outside: disabled items answer nothing; disabled choices and a disabled input are excluded; choices are in schema order.</summary>
    private QuestionnaireAnswer EffectiveAnswer(int itemIx)
    {
        var rt = _runtime[itemIx];
        if (rt.Disabled)
        {
            return QuestionnaireAnswer.Empty;
        }
        var choices = _items[itemIx].Choices
            .Select((c, i) => (c, i))
            .Where(x => rt.Choices.Contains(x.c.Value) && !rt.ChoiceDisabled[x.i])
            .Select(x => x.c.Value)
            .ToList();
        return new QuestionnaireAnswer(choices, rt.InputDisabled ? null : rt.Freeform);
    }

    private QuestionnaireSubmission BuildSubmission() =>
        new(EnabledIndices().Select(ix => new QuestionnaireSubmissionItem(_items[ix].Name, Status(ix), EffectiveAnswer(ix))).ToList());
}
