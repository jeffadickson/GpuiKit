using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Ports of questionnaire/state.rs tests, using the Rust Harness fixture. Focus-management assertions (focus_next_answer, focused_current_choice,
// current_input_has_text) are GPUI-focus-handle behaviour and are not ported; the semantic assertions of each test are.
public class QuestionnaireTests
{
    private static List<QuestionnaireItem> Items() => new()
    {
        new QuestionnaireItem("first", "First question")
        {
            Required = true,
            Choices = new[] { new QuestionnaireChoice("a", "A"), new QuestionnaireChoice("b", "B") },
            Input = new QuestionnaireInput("Another answer"),
        },
        new QuestionnaireItem("second", "Second question")
        {
            Multiple = true,
            Choices = new[] { new QuestionnaireChoice("x", "X"), new QuestionnaireChoice("y", "Y") },
            Input = new QuestionnaireInput("Another answer", InitialValue: "initial draft"),
            Validator = ctx => ctx.Answer.Freeform == "valid" ? null : "Use the valid answer",
        },
        new QuestionnaireItem("disabled", "Disabled") { Disabled = true },
    };

    private static (QuestionnaireModel Model, List<string> Events) Harness()
    {
        var model = new QuestionnaireModel(Items()).WithShortcuts(QuestionnaireShortcutMode.Letters);
        var events = new List<string>();
        model.Event += e => events.Add(e switch
        {
            QuestionnaireEvent.CurrentItemChanged => "current",
            QuestionnaireEvent.AnswerChanged => "answer",
            QuestionnaireEvent.Completed => "completed",
            _ => "submit",
        });
        return (model, events);
    }

    [Fact]
    public void SchemaRejectsDuplicateNamesAndInvalidSingleDefaults()
    {
        var dup = Assert.Throws<QuestionnaireSchemaException>(() => new QuestionnaireModel(new[]
        {
            new QuestionnaireItem("same", "One"), new QuestionnaireItem("same", "Two"),
        }));
        Assert.Equal(new QuestionnaireSchemaError.DuplicateItem("same"), dup.Error);

        var invalidDefault = Assert.Throws<QuestionnaireSchemaException>(() => new QuestionnaireModel(new[]
        {
            new QuestionnaireItem("single", "Single")
            {
                Choices = new[] { new QuestionnaireChoice("a", "A", DefaultSelected: true), new QuestionnaireChoice("b", "B", DefaultSelected: true) },
            },
        }));
        Assert.Equal(new QuestionnaireSchemaError.MultipleDefaultsForSingleItem("single"), invalidDefault.Error);

        var dupChoice = Assert.Throws<QuestionnaireSchemaException>(() => new QuestionnaireModel(new[]
        {
            new QuestionnaireItem("item", "Item") { Choices = new[] { new QuestionnaireChoice("same", "One"), new QuestionnaireChoice("same", "Two") } },
        }));
        Assert.Equal(new QuestionnaireSchemaError.DuplicateChoice("item", "same"), dupChoice.Error);
    }

    [Fact]
    public void ValidatesNavigatesSkipsAndEmitsCompletionBeforeSubmit()
    {
        var (m, events) = Harness();

        Assert.Equal(1, m.Progress.Current);
        Assert.Equal(2, m.Progress.Total);                       // the disabled item is not counted
        Assert.Equal(QuestionnaireItemStatus.Unanswered, m.ItemStatus("first"));
        Assert.False(m.Submit());
        Assert.NotNull(m.Error("first"));
        Assert.Equal(new QuestionnaireValidationError.Message("Use the valid answer"), m.Error("second"));

        m.SetInputValue("first", "draft");
        Assert.Null(m.Error("first"));
        m.SetInputValue("first", "");
        Assert.NotNull(m.Error("first"));                        // once validation has been attempted, clearing updates the error live

        m.ActivateChoice("first", "a");
        Assert.True(m.GoNext());
        Assert.Equal("second", m.CurrentItem);
        Assert.True(m.SkipCurrent());

        Assert.True(m.IsComplete);
        Assert.Equal(QuestionnaireItemStatus.Skipped, m.ItemStatus("second"));
        Assert.Equal(new[] { "answer", "current", "answer", "completed", "submit" }, events);
    }

    [Fact]
    public void KeepsInputDraftSeparateAndSynchronizesSilentSettersAndReset()
    {
        var (m, events) = Harness();
        var initial = events.Count;

        m.SetAnswer("first", QuestionnaireAnswer.Empty.WithFreeform("  custom  "));
        Assert.Equal(initial, events.Count);                      // programmatic setters are silent
        Assert.Equal("  custom  ", m.InputDraft("first"));
        Assert.Equal("  custom  ", m.Answer("first")!.Freeform);

        m.SetAnswer("first", QuestionnaireAnswer.OfChoices("a"));
        Assert.Equal("  custom  ", m.InputDraft("first"));       // the draft survives a choice answer
        Assert.Null(m.Answer("first")!.Freeform);
        Assert.Equal("a", m.Answer("first")!.Choices[0]);

        m.SetInputValue("first", "");                             // editing an unselected draft does not change the semantic answer
        Assert.Equal(initial, events.Count);
        Assert.Equal("a", m.Answer("first")!.Choices[0]);

        m.ActivateChoice("first", "b");
        m.Reset();
        Assert.Equal("", m.InputDraft("first"));
        Assert.Equal("initial draft", m.InputDraft("second"));
        Assert.True(m.Answer("first")!.IsEmpty);
        Assert.Equal("initial draft", m.Answer("second")!.Freeform);
        Assert.Equal(initial + 1, events.Count);                  // only ActivateChoice("first","b") emitted
    }

    [Fact]
    public void ValidatesAllItemsAndReturnsToTheFirstInvalidItem()
    {
        var (m, _) = Harness();
        m.ActivateChoice("first", "a");

        Assert.False(m.Submit());
        Assert.Equal("second", m.CurrentItem);
        Assert.Equal(new QuestionnaireValidationError.Message("Use the valid answer"), m.Error("second"));

        m.SetExternalError("first", "Server rejected it");
        Assert.False(m.Submit());
        Assert.Equal("first", m.CurrentItem);

        m.ClearExternalError("first");
        m.SetInputValue("second", "valid");
        Assert.True(m.Submit());
    }

    [Fact]
    public void PreservesSchemaOrderAndTemporarilyExcludesDisabledAnswers()
    {
        var (m, _) = Harness();
        m.SetAnswer("second", new QuestionnaireAnswer(new[] { "y", "x", "y" }, "valid"));
        Assert.Equal(new[] { "x", "y" }, m.Answer("second")!.Choices);

        m.SetChoiceDisabled("second", "x", true);
        Assert.Equal(new[] { "y" }, m.Answer("second")!.Choices);
        m.SetChoiceDisabled("second", "x", false);
        Assert.Equal(new[] { "x", "y" }, m.Answer("second")!.Choices);   // re-enabling restores it

        var ex = Assert.Throws<QuestionnaireSchemaException>(() => m.SetAnswer("second", QuestionnaireAnswer.OfChoices("unknown")));
        Assert.Equal(new QuestionnaireSchemaError.UnknownChoice("second", "unknown"), ex.Error);
    }

    [Fact]
    public void ShortcutsAreDeterministicAndSkipDisabledChoices()
    {
        var (m, _) = Harness();
        Assert.Equal("A", m.ShortcutForChoice("first", "a"));
        Assert.Equal("B", m.ShortcutForChoice("first", "b"));
        Assert.Equal("b", m.ChoiceForShortcut("first", "B"));
        Assert.Equal("b", m.ChoiceForShortcut("first", "b"));           // case-insensitive
        m.SetChoiceDisabled("first", "a", true);
        Assert.Null(m.ShortcutForChoice("first", "a"));
        Assert.Equal("A", m.ShortcutForChoice("first", "b"));           // letters count ENABLED choices
        Assert.Null(m.ShortcutForChoice("first", "nope"));

        var numbers = new QuestionnaireModel(Items()).WithShortcuts(QuestionnaireShortcutMode.Numbers);
        Assert.Equal("2", numbers.ShortcutForChoice("first", "b"));
        Assert.Null(new QuestionnaireModel(Items()).ShortcutForChoice("first", "a"));   // no mode set
    }

    // ---- choose (the ChooseHarness tests) ----

    private static QuestionnaireModel ThreeSingles() => new(new[]
    {
        new QuestionnaireItem("first", "First") { Choices = new[] { new QuestionnaireChoice("a", "A"), new QuestionnaireChoice("b", "B") }, Input = new QuestionnaireInput("other") },
        new QuestionnaireItem("second", "Second") { Choices = new[] { new QuestionnaireChoice("c", "C"), new QuestionnaireChoice("d", "D") } },
        new QuestionnaireItem("third", "Third") { Choices = new[] { new QuestionnaireChoice("e", "E"), new QuestionnaireChoice("f", "F") } },
    });

    [Fact]
    public void ChoosingASingleAnswerHoldsItThenConfirms()
    {
        var m = ThreeSingles();
        var events = new List<string>();
        m.Event += e => events.Add(e.GetType().Name);

        m.Choose("first", "a");
        Assert.Equal("first", m.CurrentItem);                    // held on screen, not yet confirmed
        Assert.True(m.PendingConfirm);
        Assert.True(m.IsChoiceSelected("first", "a"));

        Assert.True(m.CompletePendingConfirm());
        Assert.Equal("second", m.CurrentItem);

        m.Choose("second", "c");
        m.Choose("second", "c");                                  // choosing the selected answer again confirms at once
        Assert.Equal("third", m.CurrentItem);

        m.Choose("third", "e");
        Assert.True(m.CompletePendingConfirm());                  // last item: confirm submits
        Assert.Equal(1, events.Count(e => e == "Submit"));
        Assert.Equal(1, events.Count(e => e == "Completed"));

        m.Choose("third", "e");                                   // re-choosing the same answer submits again; Completed fires once
        Assert.Equal(2, events.Count(e => e == "Submit"));
        Assert.Equal(1, events.Count(e => e == "Completed"));
    }

    [Fact]
    public void ArrowsMultipleChoicesAndTypingNeverConfirm()
    {
        var m = ThreeSingles();
        Assert.True(m.MoveCurrentRadio(1));
        Assert.True(m.IsChoiceSelected("first", "a"));             // none selected: down starts at the first
        Assert.True(m.MoveCurrentRadio(1));
        Assert.True(m.IsChoiceSelected("first", "b"));
        Assert.True(m.MoveCurrentRadio(1));
        Assert.True(m.IsChoiceSelected("first", "a"));             // wraps
        Assert.True(m.MoveCurrentRadio(-1));
        Assert.True(m.IsChoiceSelected("first", "b"));             // and wraps backwards
        Assert.Equal("first", m.CurrentItem);                      // an arrow never confirms
        Assert.False(m.PendingConfirm);

        m.TypeInput("first", "typed");
        Assert.Equal("first", m.CurrentItem);
        Assert.NotNull(m.Answer("first")!.Freeform);
        Assert.False(m.IsChoiceSelected("first", "b"));            // a typed answer replaces the single choice

        var multi = new QuestionnaireModel(new[]
        {
            new QuestionnaireItem("m", "M") { Multiple = true, Choices = new[] { new QuestionnaireChoice("p", "P"), new QuestionnaireChoice("q", "Q") } },
            new QuestionnaireItem("n", "N"),
        });
        multi.Choose("m", "p");
        Assert.Equal("m", multi.CurrentItem);                      // a multiple item only toggles
        Assert.False(multi.PendingConfirm);
        Assert.False(multi.MoveCurrentRadio(1));                   // arrows do nothing on multiple items
    }

    [Fact]
    public void ARejectedChoiceStaysOnItsItem()
    {
        var m = new QuestionnaireModel(new[]
        {
            new QuestionnaireItem("first", "First") { Choices = new[] { new QuestionnaireChoice("a", "A") }, Validator = _ => "no" },
            new QuestionnaireItem("second", "Second"),
        });
        var current = 0;
        m.Event += e => { if (e is QuestionnaireEvent.CurrentItemChanged) current++; };

        m.Choose("first", "a");
        Assert.True(m.CompletePendingConfirm() is false);          // confirm ran but validation rejected it
        Assert.Equal("first", m.CurrentItem);
        Assert.Equal(new QuestionnaireValidationError.Message("no"), m.Error("first"));
        Assert.Equal(0, current);
    }

    [Fact]
    public void ReducedMotionConfirmsWithoutTheHold()
    {
        var m = ThreeSingles();
        m.Choose("first", "a", reduceMotion: true);
        Assert.Equal("second", m.CurrentItem);
        Assert.False(m.PendingConfirm);
    }

    // ---- Extra ----

    [Fact]
    public void ChangingItemCancelsAPendingConfirm()
    {
        var m = ThreeSingles();
        m.Choose("first", "a");
        Assert.True(m.PendingConfirm);
        m.SetCurrentItem("third");
        Assert.False(m.PendingConfirm);
        Assert.False(m.CompletePendingConfirm());
    }

    [Fact]
    public void DisablingTheCurrentItemMovesToTheNextEnabledThenPrevious()
    {
        var m = ThreeSingles();
        m.SetCurrentItem("second");
        m.SetItemDisabled("second", true);
        Assert.Equal("third", m.CurrentItem);
        m.SetItemDisabled("third", true);
        Assert.Equal("first", m.CurrentItem);
        Assert.Equal(1, m.Total);
        m.SetItemDisabled("first", true);
        Assert.Null(m.CurrentItem);
        m.SetItemDisabled("second", false);
        Assert.Equal("second", m.CurrentItem);
    }

    [Fact]
    public void DefaultSelectedChoicesStartAnswered_ButDisabledDefaultsDoNot()
    {
        var m = new QuestionnaireModel(new[]
        {
            new QuestionnaireItem("q", "Q") { Multiple = true, Choices = new[]
            {
                new QuestionnaireChoice("a", "A", DefaultSelected: true),
                new QuestionnaireChoice("b", "B", Disabled: true, DefaultSelected: true),
            } },
        });
        Assert.Equal(new[] { "a" }, m.Answer("q")!.Choices);
        Assert.Equal(QuestionnaireItemStatus.Answered, m.ItemStatus("q"));
    }

    [Fact]
    public void ChoicePositionCountsOnlyEnabledChoices()
    {
        var m = new QuestionnaireModel(new[]
        {
            new QuestionnaireItem("q", "Q") { Choices = new[]
            {
                new QuestionnaireChoice("a", "A"), new QuestionnaireChoice("b", "B", Disabled: true), new QuestionnaireChoice("c", "C"),
            } },
        });
        Assert.Equal((1, 2), m.ChoicePosition("q", "a"));
        Assert.Equal((2, 2), m.ChoicePosition("q", "c"));
        Assert.Null(m.ChoicePosition("q", "b"));
    }

    [Fact]
    public void NavigationStateReflectsPositionAndRequiredness()
    {
        var (m, _) = Harness();
        var first = m.Navigation;
        Assert.False(first.PreviousVisible);
        Assert.True(first.NextVisible);
        Assert.False(first.SkipVisible);            // first is required
        Assert.False(first.SubmitVisible);
        Assert.False(first.Confirmable);            // unanswered
        m.ActivateChoice("first", "a");
        m.GoNext();
        var second = m.Navigation;
        Assert.True(second.PreviousVisible);
        Assert.False(second.NextVisible);
        Assert.True(second.SkipVisible);
        Assert.True(second.SubmitVisible);
    }

    [Fact]
    public void UnknownNamesThrowSchemaErrors()
    {
        var (m, _) = Harness();
        Assert.Equal(new QuestionnaireSchemaError.UnknownItem("zzz"), Assert.Throws<QuestionnaireSchemaException>(() => m.SetCurrentItem("zzz")).Error);
        Assert.Null(m.Answer("zzz"));
    }

    [Fact]
    public void AnAnswerThatDoesNotMatchTheItemIsRejected()
    {
        var (m, _) = Harness();
        // "first" is single-answer: two sources (a choice AND free-form text) are not allowed.
        var ex = Assert.Throws<QuestionnaireSchemaException>(() => m.SetAnswer("first", new QuestionnaireAnswer(new[] { "a" }, "text")));
        Assert.Equal(new QuestionnaireSchemaError.AnswerDoesNotMatchItem("first"), ex.Error);

        // "disabled" has no input, so free-form text is not allowed.
        var noInput = Assert.Throws<QuestionnaireSchemaException>(() => m.SetAnswer("disabled", QuestionnaireAnswer.Empty.WithFreeform("x")));
        Assert.Equal(new QuestionnaireSchemaError.AnswerDoesNotMatchItem("disabled"), noInput.Error);

        // A disabled choice cannot be part of an answer.
        m.SetChoiceDisabled("first", "a", true);
        Assert.Throws<QuestionnaireSchemaException>(() => m.SetAnswer("first", QuestionnaireAnswer.OfChoices("a")));
    }
}
