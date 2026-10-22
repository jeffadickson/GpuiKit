using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Ports of the focus-dependent assertions in questionnaire/state.rs tests, and of handle_key_down (keyboard.rs, which has no Rust tests of its own).
// GPUI focus handles become QuestionnaireModel.Focus.
public class QuestionnaireFocusTests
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

    private static QuestionnaireModel Model() => new QuestionnaireModel(Items()).WithShortcuts(QuestionnaireShortcutMode.Letters);

    // ---- ports of the focus parts of preserves_schema_order_... ----

    [Fact]
    public void FilledMultipleChoicesAreFocusedInSchemaOrderWithoutToggling()
    {
        var m = Model();
        m.SetAnswer("second", new QuestionnaireAnswer(new[] { "y", "x", "y" }, "valid"));
        m.SetCurrentItem("second");
        m.FocusCurrentItem();
        Assert.True(m.FocusNextAnswer());
        Assert.Equal("x", m.FocusedCurrentChoice);                          // filled choices are focused in schema order
        Assert.Equal(new[] { "x", "y" }, m.Answer("second")!.Choices);      // focusing a filled choice does not toggle it
    }

    // ---- ports of the focus parts of shortcuts_disabled_current_fallback_and_recompletion_are_deterministic ----

    [Fact]
    public void TheFirstMoveFromTheItemGroupFocusesTheExistingAnswer()
    {
        var m = Model();
        m.SetAnswer("first", QuestionnaireAnswer.OfChoices("b"));
        m.FocusCurrentItem();
        Assert.True(m.FocusNextAnswer());
        Assert.Equal("b", m.FocusedCurrentChoice);
        Assert.Equal("b", m.Answer("first")!.Choices[0]);                   // focusing the filled radio does not replace the answer
    }

    [Fact]
    public void AnEmptyFocusedInputMayMoveToAndActivateARadio()
    {
        var m = Model();
        m.FocusInput("first");
        Assert.False(m.CurrentInputHasText);
        Assert.True(m.FocusNextAnswer());
        Assert.Equal("a", m.Answer("first")!.Choices[0]);                   // wrapped from the input to the first radio, activating it
        Assert.Equal("a", m.FocusedCurrentChoice);
    }

    [Fact]
    public void AnInputWithTextKeepsFocusAndBlocksArrowMovement()
    {
        var m = Model();
        m.SetInputValue("first", "draft");
        m.FocusInput("first");
        Assert.True(m.CurrentInputHasText);
        Assert.False(m.FocusNextAnswer());
        Assert.True(m.IsCurrentInputFocused);
    }

    [Fact]
    public void MovingFromTheItemGroupWithNoAnswerGoesToTheFirstOrLastTarget()
    {
        var m = Model();
        m.FocusCurrentItem();
        Assert.True(m.FocusNextAnswer());                                   // forward: the first enabled target
        Assert.Equal("a", m.FocusedCurrentChoice);
        Assert.Equal("a", m.Answer("first")!.Choices[0]);                   // moving from the item group to a radio activates it

        var back = Model();
        back.FocusCurrentItem();
        Assert.True(back.FocusPreviousAnswer());                            // backward: the LAST target, which is the input
        Assert.True(back.IsCurrentInputFocused);
    }

    [Fact]
    public void RadioToRadioArrowsAreLeftToTheRadioGroup()
    {
        var m = Model();
        m.ActivateChoice("first", "a");
        m.FocusChoice("first", "a");
        Assert.False(m.FocusNextAnswer());                                  // a -> b is MoveCurrentRadio's job
        Assert.True(m.MoveCurrentRadio(1));
        Assert.Equal("b", m.FocusedCurrentChoice);
        Assert.Equal("b", m.Answer("first")!.Choices[0]);
    }

    [Fact]
    public void LastRadioWrapsToTheInputThenBack()
    {
        var m = Model();
        m.ActivateChoice("first", "b");
        m.FocusChoice("first", "b");
        Assert.True(m.FocusNextAnswer());                                   // b -> input (crossing out of the radios stays here)
        Assert.True(m.IsCurrentInputFocused);
        Assert.True(m.FocusPreviousAnswer());                               // input (empty) -> b
        Assert.Equal("b", m.FocusedCurrentChoice);
    }

    [Fact]
    public void MoveCurrentRadioWrapsAndStartsFromTheSelectionWhenNothingIsFocused()
    {
        var m = Model();
        m.ActivateChoice("first", "b");
        Assert.True(m.MoveCurrentRadio(1));                                 // starts from the selected b, wraps to a
        Assert.Equal("a", m.Answer("first")!.Choices[0]);
        m.Focus = new QuestionnaireFocus.None();
        Assert.True(m.MoveCurrentRadio(-1));                                // from a going back wraps to b
        Assert.Equal("b", m.Answer("first")!.Choices[0]);
        Assert.False(Model().WithCurrentItem("second").MoveCurrentRadio(1));   // multiple-answer items have no radios
        var focusedInput = Model();
        focusedInput.FocusInput("first");
        Assert.False(focusedInput.MoveCurrentRadio(1));
    }

    [Fact]
    public void FocusInvalidItemPicksTheMostRelevantControl()
    {
        var m = Model();
        m.FocusInvalidItem("first");
        Assert.Equal("a", m.FocusedCurrentChoice);                          // no answer: first enabled choice

        m.ActivateChoice("first", "b");
        m.FocusInvalidItem("first");
        Assert.Equal("b", m.FocusedCurrentChoice);                          // a selected choice wins

        m.SetInputValue("first", "free");
        m.FocusInvalidItem("first");
        Assert.True(m.IsCurrentInputFocused);                               // a filled input wins over choices

        var noAnswers = new QuestionnaireModel(new[] { new QuestionnaireItem("only", "Only") });
        noAnswers.FocusInvalidItem("only");
        Assert.IsType<QuestionnaireFocus.Item>(noAnswers.Focus);            // nothing to focus: the item group
        Assert.False(noAnswers.FocusInvalidItem("missing"));
    }

    [Fact]
    public void FailedNavigationFocusesTheInvalidItem()
    {
        var m = Model();
        Assert.False(m.GoNext());                                           // "first" is required and empty
        Assert.Equal("a", m.FocusedCurrentChoice);
    }

    [Fact]
    public void ChangingTheCurrentItemFocusesItsGroup()
    {
        var m = Model();
        m.ActivateChoice("first", "a");
        m.GoNext();
        Assert.IsType<QuestionnaireFocus.Item>(m.Focus);
        Assert.Equal("second", m.CurrentItem);
    }

    // ---- key router ----

    private static QuestionnaireKey K(string key, bool ctrl = false, bool shift = false) => new(key, Control: ctrl, Shift: shift);

    [Fact]
    public void ArrowsMoveBetweenAnswersAndItems()
    {
        var m = Model();
        m.FocusCurrentItem();
        Assert.True(m.HandleKey(K("down")));
        Assert.Equal("a", m.FocusedCurrentChoice);
        Assert.True(m.HandleKey(K("down")));                                // a -> b via the radio group
        Assert.Equal("b", m.FocusedCurrentChoice);

        Assert.True(m.HandleKey(K("up")));
        Assert.Equal("a", m.FocusedCurrentChoice);
        Assert.True(m.HandleKey(K("right")));                               // radio focused: left/right move the radio too
        Assert.Equal("b", m.FocusedCurrentChoice);
        Assert.True(m.HandleKey(K("left")));
        Assert.Equal("a", m.FocusedCurrentChoice);
    }

    [Fact]
    public void LeftAndRightNavigateItemsWhenNoSingleRadioIsFocused()
    {
        var m = Model();
        m.ActivateChoice("first", "a");
        m.FocusCurrentItem();
        Assert.True(m.HandleKey(K("right")));                               // confirmable (answered) -> next item
        Assert.Equal("second", m.CurrentItem);
        Assert.True(m.HandleKey(K("left")));                                // back
        Assert.Equal("first", m.CurrentItem);
        Assert.False(m.HandleKey(K("left")));                               // at the first item
    }

    [Fact]
    public void RightIsIgnoredWhileTheCurrentItemIsUnanswered()
    {
        var m = Model();
        m.FocusCurrentItem();
        Assert.False(m.HandleKey(K("right")));
        Assert.Equal("first", m.CurrentItem);
    }

    [Fact]
    public void EnterConfirmsOnlyAFilledFocusedAnswer()
    {
        var m = Model();
        m.FocusChoice("first", "a");
        Assert.False(m.HandleKey(K("enter")));                              // a is not selected yet
        m.ActivateChoice("first", "a");
        Assert.True(m.HandleKey(K("enter")));
        Assert.Equal("second", m.CurrentItem);
    }

    [Fact]
    public void SecondaryEnterAlwaysConfirms()
    {
        var m = Model();
        m.ActivateChoice("first", "a");
        Assert.True(m.HandleKey(K("enter", ctrl: true)));
        Assert.Equal("second", m.CurrentItem);

        var mac = Model();
        mac.ActivateChoice("first", "a");
        Assert.False(mac.HandleKey(new QuestionnaireKey("enter", Control: true), isMac: true));   // Ctrl is not the secondary key on macOS
        Assert.True(mac.HandleKey(new QuestionnaireKey("enter", Platform: true), isMac: true));
    }

    [Fact]
    public void BareLettersActivateShortcutsAndModifiedKeysDoNot()
    {
        var m = Model();
        Assert.True(m.HandleKey(K("b")));                                   // shortcut B selects choice b, then holds before confirming
        Assert.True(m.IsChoiceSelected("first", "b"));
        Assert.True(m.PendingConfirm);
        Assert.False(m.HandleKey(K("a", ctrl: true)));                      // modified: not a shortcut
        Assert.False(m.HandleKey(K("q")));                                  // no such shortcut
    }

    [Fact]
    public void InputFocusedArrowsMoveOnlyWhenTheInputIsEmpty()
    {
        var m = Model();
        m.FocusInput("first");
        Assert.True(m.HandleKey(K("down")));                                // empty input: down wraps to the first radio
        Assert.Equal("a", m.FocusedCurrentChoice);

        var typed = Model();
        typed.SetInputValue("first", "text");
        typed.FocusInput("first");
        Assert.False(typed.HandleKey(K("down")));                           // text present: the arrow edits the draft
        Assert.False(typed.HandleKey(K("left")));                           // other keys are the input's own
        Assert.True(typed.HandleKey(K("enter")));                           // a filled input confirms on Enter
        Assert.Equal("second", typed.CurrentItem);
    }

    [Fact]
    public void HeldImeAndCharacterInputKeysAreIgnored()
    {
        var m = Model();
        Assert.False(m.HandleKey(new QuestionnaireKey("b", IsHeld: true)));
        Assert.False(m.HandleKey(new QuestionnaireKey("b", IsImeInProgress: true)));
        Assert.False(m.HandleKey(new QuestionnaireKey("b", PreferCharacterInput: true)));
        Assert.False(m.IsChoiceSelected("first", "b"));
    }
}
