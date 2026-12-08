using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using GpuiKit.Avalonia.Controls;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Tests;

// Real pointer hover cannot be simulated headlessly, so these raise the same PointerEntered/Exited/Pressed events the controls subscribe to and drive the
// lifecycle clock through Step. What is NOT covered: the DispatcherTimer cadence and the visual quality of the animations.
public class TooltipHoverCardControlTests
{
    private static (Window, Button) MakeTrigger(object tip, double left = 100, double top = 100)
    {
        var button = new Button { Content = "Trigger", Width = 80, Height = 30, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new global::Avalonia.Thickness(left, top, 0, 0) };
        GkTooltip.SetTip(button, tip);
        var win = new Window { Width = 500, Height = 400, Content = button };
        win.Show();
        return (win, button);
    }

    private static void Raise(Control c, global::Avalonia.Interactivity.RoutedEvent ev) =>
        c.RaiseEvent(new PointerEventArgs(ev, c, new Pointer(1, PointerType.Mouse, true), (global::Avalonia.Visual)c, new global::Avalonia.Point(5, 5),
            0, new PointerPointProperties(), KeyModifiers.None));

    private static void Enter(Control c) => Raise(c, InputElement.PointerEnteredEvent);

    private static void Leave(Control c) => Raise(c, InputElement.PointerExitedEvent);

    [AvaloniaFact]
    public void TheTooltipShowsOnlyAfterTheShowDelayAndHidesAfterTheGracePeriod()
    {
        var (_, b) = MakeTrigger("Save");
        var host = GkTooltip.HostFor(b)!;
        Enter(b);
        host.Step(499);
        Assert.Null(host.Surface);
        host.Step(1);
        Assert.NotNull(host.Surface);

        Leave(b);
        host.Step(299);
        Assert.NotNull(host.Surface);
        host.Step(1);
        Assert.Null(host.Surface);
    }

    [AvaloniaFact]
    public void TheTooltipSitsAboveTheTriggerByDefaultWithTheTwelvePixelMarginAsTheGap()
    {
        var (_, b) = MakeTrigger("Save");
        var host = GkTooltip.HostFor(b)!;
        b.SetValue(GkTooltip.ShowDelayProperty, 0);
        Enter(b);
        Assert.Equal(Placement.Top, host.ResolvedPlacement);
        var trigger = b.Bounds;
        var tip = host.ResolvedBounds!.Value;
        Assert.True(tip.Bottom <= trigger.Top + 0.5, $"tooltip {tip} should end above trigger {trigger}");
        Assert.True(Math.Abs(tip.Center.X - trigger.Center.X) < 1.5);
        Assert.Equal(12, host.Surface!.Margin.Top);   // Rust m_3: the gap to the trigger
    }

    [AvaloniaFact]
    public void ThePreferredPlacementIsHonouredAndFlipsWhenItDoesNotFit()
    {
        var (_, b) = MakeTrigger("Save", left: 100, top: 1);   // no room above
        var host = GkTooltip.HostFor(b)!;
        b.SetValue(GkTooltip.ShowDelayProperty, 0);
        Enter(b);
        Assert.Equal(Placement.Bottom, host.ResolvedPlacement);
        Leave(b);
        host.Model.Hide();

        GkTooltip.SetPlacement(b, Placement.Right);
        Enter(b);
        Assert.Equal(Placement.Right, host.ResolvedPlacement);
    }

    [AvaloniaFact]
    public void APressDismissesTheTooltipUntilThePointerLeavesTheTrigger()
    {
        var (_, b) = MakeTrigger("Save");
        var host = GkTooltip.HostFor(b)!;
        b.SetValue(GkTooltip.ShowDelayProperty, 0);
        Enter(b);
        Assert.NotNull(host.Surface);

        b.RaiseEvent(new PointerPressedEventArgs(b, new Pointer(1, PointerType.Mouse, true), b, new global::Avalonia.Point(5, 5), 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None));
        Assert.Null(host.Surface);

        Enter(b);                                          // still on the trigger: stays dismissed
        host.Step(2000);
        Assert.Null(host.Surface);

        Leave(b);
        Enter(b);                                          // left and came back: shows again
        Assert.NotNull(host.Surface);
    }

    [AvaloniaFact]
    public void MovingToAnotherTriggerWithinTheGracePeriodSwitchesWithoutTheShowDelay()
    {
        var a = new Button { Content = "A", Width = 60, Height = 30 };
        var c = new Button { Content = "B", Width = 60, Height = 30 };
        GkTooltip.SetTip(a, "first");
        GkTooltip.SetTip(c, "second");
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 40, Margin = new global::Avalonia.Thickness(100, 100, 0, 0), Children = { a, c } };
        var win = new Window { Width = 500, Height = 400, Content = panel };
        win.Show();
        var host = GkTooltip.HostFor(a)!;

        Enter(a);
        host.Step(500);
        Assert.Equal("first", ((TextBlock)host.Surface!.Child!).Text);

        Leave(a);
        Enter(c);                                           // inside the grace period: no show delay
        Assert.Equal("second", ((TextBlock)host.Surface!.Child!).Text);
        Assert.IsType<TooltipTransition.Switch>(host.Model.Transition);
        Assert.True(host.IsTransitioning);
        host.Step(250);                                     // the slide (200ms) finishes
        Assert.False(host.IsTransitioning);
    }

    [AvaloniaFact]
    public void TheEnterTransitionFadesAndSlidesThenSettlesAtFullOpacity()
    {
        var (_, b) = MakeTrigger("Save");
        var host = GkTooltip.HostFor(b)!;
        b.SetValue(GkTooltip.ShowDelayProperty, 0);
        Enter(b);
        var wrap = (Control)host.Surface!.Parent!;
        Assert.True(host.IsTransitioning);
        Assert.True(wrap.Opacity < 1);
        host.Step(75);
        Assert.InRange(wrap.Opacity, 0.5, 1);               // ease-out: more than half done by half time
        host.Step(100);
        Assert.False(host.IsTransitioning);
        Assert.Equal(1, wrap.Opacity);
    }

    [AvaloniaFact]
    public void ATriggerRemovedFromTheTreeDropsItsTooltip()
    {
        var (win, b) = MakeTrigger("Save");
        var host = GkTooltip.HostFor(b)!;
        b.SetValue(GkTooltip.ShowDelayProperty, 0);
        Enter(b);
        Assert.NotNull(host.Surface);
        win.Content = null;
        Assert.Null(host.Surface);
        host.Step(5000);
        Assert.Null(host.Surface);
    }

    [AvaloniaFact]
    public void ARemovedTipStopsTheTooltipAndStaleHandlersDoNotShowOne()
    {
        var (_, b) = MakeTrigger("Save");
        var host = GkTooltip.HostFor(b)!;
        b.SetValue(GkTooltip.ShowDelayProperty, 0);
        Enter(b);
        Assert.NotNull(host.Surface);
        GkTooltip.SetTip(b, null);
        Assert.Null(host.Surface);
        Enter(b);
        Assert.Null(host.Surface);
    }

    [AvaloniaFact]
    public void AControlCanBeUsedAsTheTip()
    {
        var content = new StackPanel { Children = { new TextBlock { Text = "Save" }, new TextBlock { Text = "Ctrl+S" } } };
        var (_, b) = MakeTrigger(content);
        var host = GkTooltip.HostFor(b)!;
        b.SetValue(GkTooltip.ShowDelayProperty, 0);
        Enter(b);
        Assert.Same(content, host.Surface!.Child);
    }

    // ---- hover card ----

    private static (Window, GkHoverCard) MakeCard(Action<GkHoverCard>? configure = null)
    {
        var card = new GkHoverCard
        {
            Content = new TextBlock { Text = "@user", Margin = new global::Avalonia.Thickness(4) },
            CardContent = new TextBlock { Text = "Profile card" },
            OpenDelay = 100,
            CloseDelay = 100,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new global::Avalonia.Thickness(120, 120, 0, 0),
        };
        configure?.Invoke(card);
        var win = new Window { Width = 500, Height = 400, Content = card };
        win.Show();
        return (win, card);
    }

    [AvaloniaFact]
    public void TheCardOpensAfterTheOpenDelayAndClosesAfterTheCloseDelay()
    {
        var (_, card) = MakeCard();
        var changes = new List<bool>();
        card.OpenChanged += changes.Add;

        Raise(card, InputElement.PointerEnteredEvent);
        card.Step(99);
        Assert.False(card.IsOpen);
        Assert.Empty(changes);
        card.Step(1);
        Assert.True(card.IsOpen);
        Assert.NotNull(card.Surface);
        Assert.Equal(new[] { true }, changes);

        Raise(card, InputElement.PointerExitedEvent);
        card.Step(100);
        Assert.False(card.IsOpen);
        Assert.Null(card.Surface);
        Assert.Equal(new[] { true, false }, changes);
    }

    [AvaloniaFact]
    public void TheCardStaysOpenWhileThePointerIsOverIt()
    {
        var (_, card) = MakeCard();
        Raise(card, InputElement.PointerEnteredEvent);
        card.Step(100);
        Assert.True(card.IsOpen);

        Raise(card, InputElement.PointerExitedEvent);        // crosses from the trigger to the card
        Raise(card.Surface!, InputElement.PointerEnteredEvent);
        card.Step(2000);
        Assert.True(card.IsOpen);

        Raise(card.Surface!, InputElement.PointerExitedEvent);
        card.Step(100);
        Assert.False(card.IsOpen);
    }

    [AvaloniaFact]
    public void TheCardSitsBelowTheTriggerByDefault()
    {
        var (_, card) = MakeCard();
        Raise(card, InputElement.PointerEnteredEvent);
        card.Step(100);
        Assert.Equal(Placement.Bottom, card.Popover.ResolvedPlacement);
        Assert.True(card.Popover.ResolvedBounds!.Value.Top >= card.Bounds.Bottom - 0.5);
    }

    [AvaloniaFact]
    public void TapToOpenIgnoresHoverAndTogglesOnTap()
    {
        var (_, card) = MakeCard(c => c.TapToOpen = true);
        var changes = new List<bool>();
        card.OpenChanged += changes.Add;

        Raise(card, InputElement.PointerEnteredEvent);
        card.Step(5000);
        Assert.Empty(changes);

        card.Model.TapTrigger();
        Assert.True(card.IsOpen);
        card.Model.TapTrigger();
        Assert.False(card.IsOpen);
        Assert.Equal(new[] { true, false }, changes);
    }

    [AvaloniaFact]
    public void EscapeClosesTheCardAndTheModelFollows()
    {
        var (win, card) = MakeCard();
        Raise(card, InputElement.PointerEnteredEvent);
        card.Step(100);
        Assert.True(card.IsOpen);
        win.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = win });
        Assert.False(card.IsOpen);
        Assert.False(card.Popover.IsOpen);
    }

    [AvaloniaFact]
    public void ChangingTheDelaysTakesEffect()
    {
        var (_, card) = MakeCard();
        card.OpenDelay = 400;
        Raise(card, InputElement.PointerEnteredEvent);
        card.Step(399);
        Assert.False(card.IsOpen);
        card.Step(1);
        Assert.True(card.IsOpen);
    }
}
