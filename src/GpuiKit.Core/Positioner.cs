namespace GpuiKit.Core;

// Small framework-neutral geometry types standing in for gpui::{Point, Size, Bounds}<Pixels>.
// float matches Pixels (f32) so arithmetic rounds the same way as the Rust code.

public readonly record struct Point(float X, float Y);

public readonly record struct Size(float Width, float Height);

/// <summary>Axis-aligned rectangle (gpui <c>Bounds</c>); named Rect to avoid clashing with UI frameworks.</summary>
public readonly record struct Rect(Point Origin, Size Size)
{
    public Rect(float x, float y, float width, float height) : this(new Point(x, y), new Size(width, height))
    {
    }

    public float Left => Origin.X;
    public float Top => Origin.Y;
    public float Right => Origin.X + Size.Width;
    public float Bottom => Origin.Y + Size.Height;
    public Point Center => new(Origin.X + Size.Width / 2, Origin.Y + Size.Height / 2);

    /// <summary>
    /// Places the named corner/edge-midpoint of a rect of <paramref name="size"/> at
    /// <paramref name="position"/>. Semantics inferred from gpui's usage in scrollbar.rs
    /// (gpui source was not available to confirm).
    /// </summary>
    public static Rect FromAnchorAndSize(Anchor anchor, Point position, Size size)
    {
        var x = anchor switch
        {
            Anchor.TopLeft or Anchor.BottomLeft or Anchor.LeftCenter => position.X,
            Anchor.TopCenter or Anchor.BottomCenter => position.X - size.Width / 2,
            _ => position.X - size.Width,
        };
        var y = anchor switch
        {
            Anchor.TopLeft or Anchor.TopRight or Anchor.TopCenter => position.Y,
            Anchor.LeftCenter or Anchor.RightCenter => position.Y - size.Height / 2,
            _ => position.Y - size.Height,
        };
        return new Rect(new Point(x, y), size);
    }
}

/// <summary>gpui::Anchor: which point of the popup is pinned to the requested position.</summary>
public enum Anchor
{
    TopLeft,
    TopCenter,
    TopRight,
    LeftCenter,
    RightCenter,
    BottomLeft,
    BottomCenter,
    BottomRight,
}

/// <summary>Alignment of a popup along the side it is placed on.</summary>
public enum Align
{
    Start,
    Center, // Rust default
    End,
}

/// <summary>Which window edges are tiled against the screen (gpui <c>Tiling</c>).</summary>
public readonly record struct Tiling(bool Top, bool Right, bool Bottom, bool Left)
{
    public static Tiling Tiled => new(true, true, true, true);
}

/// <summary>How a popup derives its position.</summary>
public abstract record PositionStrategy
{
    private PositionStrategy()
    {
    }

    /// <summary>Place the anchor's corner at <paramref name="Position"/>, then clamp. Never flips.</summary>
    public sealed record Corner(Anchor Anchor, Point Position) : PositionStrategy;

    /// <summary>Place on the placement's side of the trigger, flipping when it does not fit, then clamp.</summary>
    public sealed record Side(Rect TriggerBounds, Placement? Placement, Align Align, float Offset) : PositionStrategy;
}

/// <summary>The bounds a popup resolved to, and the side it ended up on (null for corner positioning).</summary>
public readonly record struct ResolvedPosition(Rect Bounds, Placement? Placement);

/// <summary>
/// Port of the pure positioning logic in <c>positioner.rs</c> (collision, flipping, alignment,
/// viewport clamping). The GPUI <c>Positioner</c> element (layout/prepaint/paint, hitboxes) is
/// NOT ported: it is framework-bound and belongs in the Avalonia layer.
/// </summary>
public static class Positioner
{
    /// <summary>
    /// The part of the viewport that is frame rather than content. <paramref name="clientTiling"/> is null for a
    /// server-decorated window (no frame); otherwise the client inset applies on every untiled edge.
    /// </summary>
    public static Edges<float> FrameInsets(Tiling? clientTiling, float clientInset)
    {
        if (clientTiling is not { } t)
        {
            return Edges<float>.All(0f);
        }
        return new Edges<float>
        {
            Top = t.Top ? 0f : clientInset,
            Right = t.Right ? 0f : clientInset,
            Bottom = t.Bottom ? 0f : clientInset,
            Left = t.Left ? 0f : clientInset,
        };
    }

    /// <summary>Adds <paramref name="amount"/> to every edge.</summary>
    public static Edges<float> Inflate(Edges<float> edges, float amount) => new()
    {
        Top = edges.Top + amount,
        Right = edges.Right + amount,
        Bottom = edges.Bottom + amount,
        Left = edges.Left + amount,
    };

    /// <summary>
    /// Resolves the bounds of a popup of <paramref name="popupSize"/>. Side placement picks the
    /// preferred side when the popup fits, otherwise the opposite side, otherwise whichever has
    /// more room. The result is always clamped into the viewport, keeping <paramref name="margin"/>.
    /// </summary>
    public static ResolvedPosition Resolve(
        PositionStrategy strategy, Size popupSize, Size viewportSize, Edges<float> margin)
    {
        switch (strategy)
        {
            case PositionStrategy.Corner c:
                return new ResolvedPosition(
                    Clamp(Rect.FromAnchorAndSize(c.Anchor, c.Position, popupSize), viewportSize, margin),
                    null);
            case PositionStrategy.Side s:
                var placement = ResolvePlacement(s.TriggerBounds, popupSize, viewportSize, margin, s.Placement);
                var origin = SideOrigin(s.TriggerBounds, popupSize, placement, s.Align, s.Offset);
                return new ResolvedPosition(Clamp(new Rect(origin, popupSize), viewportSize, margin), placement);
            default:
                throw new ArgumentException("Unknown strategy", nameof(strategy));
        }
    }

    public static Placement ResolvePlacement(
        Rect trigger, Size popup, Size viewport, Edges<float> margin, Placement? preferred)
    {
        var rightLimit = Math.Max(viewport.Width - margin.Right, margin.Left);
        var bottomLimit = Math.Max(viewport.Height - margin.Bottom, margin.Top);
        var availableLeft = Math.Max(trigger.Left - margin.Left, 0f);
        var availableRight = Math.Max(rightLimit - trigger.Right, 0f);
        var availableAbove = Math.Max(trigger.Top - margin.Top, 0f);
        var availableBelow = Math.Max(bottomLimit - trigger.Bottom, 0f);

        switch (preferred)
        {
            case Placement.Right:
                if (popup.Width <= availableRight) return Placement.Right;
                if (popup.Width <= availableLeft) return Placement.Left;
                return availableRight >= availableLeft ? Placement.Right : Placement.Left;
            case Placement.Left:
                if (popup.Width <= availableLeft) return Placement.Left;
                if (popup.Width <= availableRight) return Placement.Right;
                return availableLeft >= availableRight ? Placement.Left : Placement.Right;
            case Placement.Bottom:
                if (popup.Height <= availableBelow) return Placement.Bottom;
                if (popup.Height <= availableAbove) return Placement.Top;
                return availableBelow >= availableAbove ? Placement.Bottom : Placement.Top;
            default: // Some(Top) | None
                if (popup.Height <= availableAbove) return Placement.Top;
                if (popup.Height <= availableBelow) return Placement.Bottom;
                return availableBelow >= availableAbove ? Placement.Bottom : Placement.Top;
        }
    }

    public static Point SideOrigin(Rect trigger, Size popup, Placement placement, Align align, float offset)
    {
        var alignedX = align switch
        {
            Align.Start => trigger.Left,
            Align.Center => trigger.Center.X - popup.Width / 2,
            _ => trigger.Right - popup.Width,
        };
        var alignedY = align switch
        {
            Align.Start => trigger.Top,
            Align.Center => trigger.Center.Y - popup.Height / 2,
            _ => trigger.Bottom - popup.Height,
        };

        return placement switch
        {
            Placement.Top => new Point(alignedX, trigger.Top - popup.Height - offset),
            Placement.Bottom => new Point(alignedX, trigger.Bottom + offset),
            Placement.Left => new Point(trigger.Left - popup.Width - offset, alignedY),
            _ => new Point(trigger.Right + offset, alignedY),
        };
    }

    public static Rect Clamp(Rect bounds, Size viewport, Edges<float> margin)
    {
        var rightLimit = Math.Max(viewport.Width - margin.Right, margin.Left);
        var bottomLimit = Math.Max(viewport.Height - margin.Bottom, margin.Top);
        var x = bounds.Origin.X;
        var y = bounds.Origin.Y;

        // Order matters and mirrors Rust: shift left for the right limit, then pin to the left margin
        // (left wins when the popup is wider than the available space). Rust re-reads right() after
        // mutating only the origin, which is the same as using the original width here.
        if (bounds.Right > rightLimit) x -= bounds.Right - rightLimit;
        if (x < margin.Left) x = margin.Left;
        if (bounds.Bottom > bottomLimit) y -= bounds.Bottom - bottomLimit;
        if (y < margin.Top) y = margin.Top;

        return new Rect(new Point(x, y), bounds.Size);
    }
}

/// <summary>
/// Builder mirroring the configuration surface of the Rust <c>Positioner</c> (default margin 4,
/// preferred placement/align/offset only meaningful for side strategy, position only for corner).
/// </summary>
public sealed record PositionerSpec
{
    public PositionStrategy Strategy { get; init; } = new PositionStrategy.Side(default, null, Align.Center, 0f);

    public float Margin { get; init; } = 4f;

    public bool Occlude { get; init; }

    public static PositionerSpec Side(Rect triggerBounds) =>
        new() { Strategy = new PositionStrategy.Side(triggerBounds, null, Align.Center, 0f) };

    public static PositionerSpec Corner(Anchor anchor, Point position) =>
        new() { Strategy = new PositionStrategy.Corner(anchor, position) };

    public PositionerSpec WithPosition(Point position) =>
        Strategy is PositionStrategy.Corner c ? this with { Strategy = c with { Position = position } } : this;

    public PositionerSpec WithPlacement(Placement placement) =>
        Strategy is PositionStrategy.Side s ? this with { Strategy = s with { Placement = placement } } : this;

    public PositionerSpec WithAlign(Align align) =>
        Strategy is PositionStrategy.Side s ? this with { Strategy = s with { Align = align } } : this;

    public PositionerSpec WithOffset(float offset) =>
        Strategy is PositionStrategy.Side s ? this with { Strategy = s with { Offset = offset } } : this;

    public PositionerSpec WithMargin(float margin) => this with { Margin = margin };

    public PositionerSpec WithOcclude() => this with { Occlude = true };
}
