using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using GpuiKit.Avalonia.Controls;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Tests;

public class QuestionnaireControlTests
{
    private static List<QuestionnaireItem> Items() => new()
    {
        new QuestionnaireItem("first", "First question")
        {
            Required = true,
            Choices = new[] { new QuestionnaireChoice("a", "Alpha"), new QuestionnaireChoice("b", "Beta") },
            Input = new QuestionnaireInput("Other"),
        },
        new QuestionnaireItem("second", "Second question")
        {
            Multiple = true,
            Choices = new[] { new QuestionnaireChoice("x", "X"), new QuestionnaireChoice("y", "Y") },
        },
    };

    private static (Window, GkQuestionnaire, QuestionnaireModel) Make()
    {
        var model = new QuestionnaireModel(Items()).WithShortcuts(QuestionnaireShortcutMode.Letters);
        var q = new GkQuestionnaire { Model = model };
        var win = new Window { Width = 500, Height = 400, Content = q };
        win.Show();
        return (win, q, model);
    }

    private static List<T> All<T>(Control c) where T : Control => c.GetVisualDescendants().OfType<T>().ToList();

    [AvaloniaFact]
    public void RendersTheCurrentItemWithItsChoicesAndProgress()
    {
        var (_, q, _) = Make();
        Assert.Equal(2, All<ToggleButton>(q).Count);
        Assert.Contains(All<TextBlock>(q), t => t.Text == "First question");
        Assert.Contains(All<TextBlock>(q), t => t.Text == "1 / 2");
        Assert.Single(All<TextBox>(q));
    }

    [AvaloniaFact]
    public void ModelChangesRerenderTheControl()
    {
        var (_, q, m) = Make();
        m.ActivateChoice("first", "a");
        Assert.True(All<ToggleButton>(q).First(t => (string?)t.Tag == "a").IsChecked);
        m.GoNext();
        Assert.Contains(All<TextBlock>(q), t => t.Text == "Second question");
        Assert.Empty(All<TextBox>(q));
    }

    [AvaloniaFact]
    public void NextIsDisabledUntilTheRequiredItemIsAnswered()
    {
        var (_, q, m) = Make();
        var next = All<Button>(q).First(b => b.Name == "PART_Next");
        Assert.False(next.IsEnabled);
        m.ActivateChoice("first", "b");
        Assert.True(next.IsEnabled);
    }

    [AvaloniaFact]
    public void TypingInTheInputUpdatesTheModelWithoutLosingTheTextBox()
    {
        var (_, q, m) = Make();
        var box = All<TextBox>(q).Single();
        box.Text = "hello";
        Assert.Equal("hello", m.Answer("first")!.Freeform);
        Assert.Same(box, All<TextBox>(q).Single());
    }

    [AvaloniaFact]
    public void KeyNamesMapToTheModelVocabulary()
    {
        Assert.Equal("up", GkQuestionnaire.KeyName(Key.Up));
        Assert.Equal("enter", GkQuestionnaire.KeyName(Key.Return));
        Assert.Equal("b", GkQuestionnaire.KeyName(Key.B));
        Assert.Equal("3", GkQuestionnaire.KeyName(Key.D3));
        Assert.Null(GkQuestionnaire.KeyName(Key.F1));
    }

    [AvaloniaFact]
    public void ArrowKeysFocusTheFirstChoice()
    {
        var (_, q, m) = Make();
        m.FocusCurrentItem();
        q.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Down, Source = q });
        Assert.Equal("a", m.FocusedCurrentChoice);
        Assert.True(m.IsChoiceSelected("first", "a"));
    }
}
