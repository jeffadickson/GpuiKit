using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// Ports of the #[gpui::test] / #[test] fns in base/src/hover_card.rs (3) and base/src/tooltip.rs (4). The Rust tests drive GPUI's test window (mouse moves,
// fake clock, draws); here the model is driven directly with the same delays and the same asserted outcomes. "Content is rendered" == model state is open.
// Then extras for behaviour the Rust tests do not reach (marked Extra).
public class HoverCardTooltipTests
{
    private static Rect Bounds(float x, float y, float w, float h) => new(x, y, w, h);

    // ---- hover_card.rs ----

    [Fact]
    public void PublicHoverCardOwnsDelayedOpenAndClose()
    {
        var card = new HoverCardModel(openDelayMs: 100, closeDelayMs: 100);

        card.OnTriggerHover(true);                       // mouse moves onto the trigger
        card.Advance(100);
        Assert.True(card.IsOpen);                        // content is drawn

        card.OnTriggerHover(false);                      // mouse moves away
        card.Advance(100);
        Assert.False(card.IsOpen);                       // content is gone
    }

    [Fact]
    public void PublicHoverCardReportsEachOpenChange()
    {
        var changes = new List<bool>();
        var card = new HoverCardModel(100, 100);
        card.OpenChange += changes.Add;

        card.OnTriggerHover(true);
        Assert.Empty(changes);                           // nothing is announced until the delay passes

        card.Advance(100);
        Assert.Equal(new[] { true }, changes);

        card.OnTriggerHover(false);
        card.Advance(100);
        Assert.Equal(new[] { true, false }, changes);
    }

    [Fact]
    public void TapCardIgnoresHoverAndTogglesAndDismisses()
    {
        var changes = new List<bool>();
        var card = new HoverCardModel(100, 100, tapToOpen: true);
        card.OpenChange += changes.Add;

        card.OnTriggerHover(true);                       // hover does nothing in tap mode, however long it rests
        card.Advance(1000);
        Assert.Empty(changes);

        card.TapTrigger();                               // a click opens it
        Assert.True(card.IsOpen);
        card.OnTriggerHover(false);                      // moving the mouse away neither closes nor reports
        card.OnContentHover(false);
        card.Advance(1000);
        Assert.Equal(new[] { true }, changes);

        card.TapTrigger();                               // clicking the trigger again closes it
        Assert.False(card.IsOpen);
        Assert.Equal(new[] { true, false }, changes);

        card.TapTrigger();                               // open again
        Assert.True(card.IsOpen);
        // A click on the content is not a dismissal: the host only calls DismissOutside for presses OUTSIDE it.
        Assert.Equal(new[] { true, false, true }, changes);
        card.DismissOutside();                           // a click elsewhere
        Assert.False(card.IsOpen);
        Assert.Equal(new[] { true, false, true, false }, changes);
    }

    // ---- tooltip.rs ----

    [Fact]
    public void ProviderOwnsGraceSwitchAndDismiss()
    {
        var overlay = new TooltipOverlayModel { HadRecentTooltip = true };
        overlay.RequestShow(new TooltipRequest(Bounds(0, 0, 20, 20), () => throw new InvalidOperationException("content is not rendered by this lifecycle test")));
        Assert.NotNull(overlay.Content);                 // a recent tooltip shows the next one at once

        overlay.Hide();
        Assert.Null(overlay.Content);
    }

    [Fact]
    public void ShowDelayFollowsDefaultsAndRequestOverride()
    {
        var defaults = new TooltipDefaults().WithShowDelay(100);
        var overlay = new TooltipOverlayModel(defaults: () => defaults);
        TooltipRequest Request() => new(Bounds(0, 0, 20, 20), () => null);

        overlay.RequestShow(Request());
        overlay.Advance(99);
        Assert.Null(overlay.Content);
        overlay.Advance(1);
        Assert.NotNull(overlay.Content);

        overlay.Hide();
        overlay.RequestShow(Request().WithShowDelay(0));
        Assert.NotNull(overlay.Content);
        Assert.False(overlay.ShowPending);
    }

    [Fact]
    public void TooltipPriorityExceedsPopupLayer()
    {
        Assert.True(TooltipOverlayModel.Priority > TooltipOverlayModel.PopupPriority);
    }

    [Fact]
    public void DisabledProviderIgnoresDelayedAndImmediateRequests()
    {
        var overlay = new TooltipOverlayModel(enabled: false);
        foreach (var hadRecent in new[] { false, true })
        {
            overlay.HadRecentTooltip = hadRecent;
            overlay.RequestShow(new TooltipRequest(Bounds(0, 0, 20, 20), () => throw new InvalidOperationException("disabled tooltips must not build content")));
            Assert.Null(overlay.Content);
            Assert.False(overlay.ShowPending);
            Assert.False(overlay.HidePending);
            Assert.Equal(0, overlay.AnimationEpoch);
        }
    }

    // ---- Extra: behaviour the Rust tests do not reach ----

    [Fact]
    public void ExtraBaseDefaultsAreFiveHundredAndThreeHundredMilliseconds()
    {
        var d = new TooltipDefaults();
        Assert.Equal(500, d.ShowDelayMs);
        Assert.Equal(300, d.GracePeriodMs);
        Assert.Equal(600, HoverCardModel.DefaultOpenDelayMs);
        Assert.Equal(300, HoverCardModel.DefaultCloseDelayMs);
    }

    [Fact]
    public void ExtraInstalledDefaultsReachAnOverlayAlreadyWaiting()
    {
        try
        {
            var overlay = new TooltipOverlayModel();
            new TooltipDefaults().WithShowDelay(100).Install();
            overlay.RequestShow(new TooltipRequest(Bounds(0, 0, 1, 1), () => null));
            overlay.Advance(100);
            Assert.NotNull(overlay.Content);
        }
        finally
        {
            TooltipDefaults.Reset();
        }
        Assert.Equal(500, TooltipDefaults.Global.ShowDelayMs);
    }

    [Fact]
    public void ExtraGracePeriodSwitchesTriggersWithoutTheShowDelayAndReportsASwitch()
    {
        var overlay = new TooltipOverlayModel(defaults: () => new TooltipDefaults());
        var first = Bounds(0, 0, 20, 20);
        var second = Bounds(100, 0, 20, 20);

        overlay.RequestShow(new TooltipRequest(first, () => "a"));
        overlay.Advance(500);
        Assert.IsType<TooltipTransition.Enter>(overlay.Transition);

        overlay.RequestHide();                           // pointer leaves: the tooltip stays through the grace period
        overlay.Advance(299);
        Assert.NotNull(overlay.Content);
        overlay.RequestShow(new TooltipRequest(second, () => "b"));   // enters another trigger inside the grace period
        Assert.Equal("b", overlay.Content!.Build());
        var transition = Assert.IsType<TooltipTransition.Switch>(overlay.Transition);
        Assert.Equal(first, transition.Previous);
        Assert.Equal(second, transition.Current);
        overlay.Advance(10_000);                         // the cancelled hide never fires
        Assert.NotNull(overlay.Content);
    }

    [Fact]
    public void ExtraHideWaitsForTheGracePeriodThenForgetsTheRecentTooltip()
    {
        var overlay = new TooltipOverlayModel();
        overlay.RequestShow(new TooltipRequest(Bounds(0, 0, 1, 1), () => null).WithShowDelay(0));
        overlay.RequestHide();
        Assert.True(overlay.HadRecentTooltip);
        overlay.Advance(299);
        Assert.NotNull(overlay.Content);
        overlay.Advance(1);
        Assert.Null(overlay.Content);
        Assert.False(overlay.HadRecentTooltip);
        // After the grace period the show delay applies again.
        overlay.RequestShow(new TooltipRequest(Bounds(0, 0, 1, 1), () => null));
        Assert.Null(overlay.Content);
        Assert.True(overlay.ShowPending);
    }

    [Fact]
    public void ExtraALaterShowRequestSupersedesAPendingOne()
    {
        var overlay = new TooltipOverlayModel();
        overlay.RequestShow(new TooltipRequest(Bounds(0, 0, 1, 1), () => "first"));
        overlay.Advance(250);
        overlay.RequestShow(new TooltipRequest(Bounds(5, 5, 1, 1), () => "second"));
        overlay.Advance(250);                            // the first would have fired now
        Assert.Null(overlay.Content);
        overlay.Advance(250);
        Assert.Equal("second", overlay.Content!.Build());
    }

    [Fact]
    public void ExtraLeavingBeforeTheDelayCancelsTheShow()
    {
        var overlay = new TooltipOverlayModel();
        overlay.RequestShow(new TooltipRequest(Bounds(0, 0, 1, 1), () => null));
        overlay.Advance(100);
        overlay.RequestHide();                           // nothing was shown, so there is nothing to hide
        overlay.Advance(10_000);
        Assert.Null(overlay.Content);
        Assert.False(overlay.HadRecentTooltip);
    }

    [Fact]
    public void ExtraHideNotifiesOnlyWhenSomethingWasThere()
    {
        var overlay = new TooltipOverlayModel();
        var notified = 0;
        overlay.Changed += () => notified++;
        overlay.Hide();
        Assert.Equal(0, notified);
        overlay.RequestShow(new TooltipRequest(Bounds(0, 0, 1, 1), () => null).WithShowDelay(0));
        Assert.Equal(1, notified);
        overlay.Hide();
        Assert.Equal(2, notified);
    }

    [Fact]
    public void ExtraAHoverCardStaysOpenWhileEitherTheTriggerOrTheContentIsHovered()
    {
        var card = new HoverCardModel(100, 100);
        card.OnTriggerHover(true);
        card.Advance(100);
        card.OnTriggerHover(false);                      // pointer crosses from the trigger to the card
        card.OnContentHover(true);
        card.Advance(1000);
        Assert.True(card.IsOpen);
        card.OnContentHover(false);                      // and leaves the card
        card.Advance(99);
        Assert.True(card.IsOpen);
        card.Advance(1);
        Assert.False(card.IsOpen);
    }

    [Fact]
    public void ExtraReenteringTheTriggerDuringTheCloseDelayKeepsTheCardOpen()
    {
        var card = new HoverCardModel(100, 100);
        card.OnTriggerHover(true);
        card.Advance(100);
        card.OnTriggerHover(false);
        card.Advance(50);
        card.OnTriggerHover(true);                       // re-arms an open, which is a no-op while open, and cancels the close
        card.Advance(1000);
        Assert.True(card.IsOpen);
    }

    [Fact]
    public void ExtraLeavingBeforeTheOpenDelayNeverOpens()
    {
        var changes = new List<bool>();
        var card = new HoverCardModel(100, 100);
        card.OpenChange += changes.Add;
        card.OnTriggerHover(true);
        card.Advance(60);
        card.OnTriggerHover(false);
        card.Advance(1000);
        Assert.False(card.IsOpen);
        Assert.Empty(changes);
    }

    [Fact]
    public void ExtraATapRendersStateBeatsAnOutsideDismissalHandledFirst()
    {
        var card = new HoverCardModel(tapToOpen: true);
        card.TapTrigger();
        Assert.True(card.IsOpen);
        // The same release dismisses the card (press outside) and then reaches the trigger, which was drawn open: it must stay closed, not reopen.
        card.DismissOutside();
        card.TapTrigger(renderedOpen: true);
        Assert.False(card.IsOpen);
    }

    [Fact]
    public void ExtraOpenAndCloseDelaysCanBeChangedWhileOpen()
    {
        var card = new HoverCardModel(100, 100) { CloseDelayMs = 400 };
        card.OnTriggerHover(true);
        card.Advance(100);
        card.OnTriggerHover(false);
        card.Advance(399);
        Assert.True(card.IsOpen);
        card.Advance(1);
        Assert.False(card.IsOpen);
    }
}
