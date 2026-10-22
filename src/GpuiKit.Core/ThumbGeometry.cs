namespace GpuiKit.Core;

/// <summary>
/// Longitudinal scrollbar thumb geometry shared by painting, track clicks and dragging. Port of <c>ThumbGeometry</c> in <c>scrollbar.rs</c>.
/// <see cref="Length"/> excludes the inset; <see cref="Travel"/> excludes the full logical thumb. Scroll offsets are NEGATIVE (content moves up/left).
/// </summary>
public readonly record struct ThumbGeometry(float Origin, float Inset, float Length, float Travel, float Extent)
{
    public static ThumbGeometry Create(float origin, float trackSize, float viewportSize, float content, float marginEnd, float inset, float minLength)
    {
        var track = Math.Max(trackSize - marginEnd, 0f);
        var logicalLength = Math.Min(Math.Max(viewportSize / content * track, minLength), track);
        var clampedInset = Math.Clamp(inset, 0f, logicalLength / 2f);
        return new ThumbGeometry(origin, clampedInset, logicalLength - clampedInset * 2f, track - logicalLength, content - viewportSize);
    }

    /// <summary>Thumb start position for a scroll offset.</summary>
    public float Start(float offset) => Origin + Inset + Math.Clamp(-offset / Extent, 0f, 1f) * Travel;

    /// <summary>Scroll offset for a pointer position and grab point; 0 when the thumb cannot travel.</summary>
    public float OffsetFor(float position, float grab) =>
        Travel <= 0f ? 0f : -Extent * Math.Clamp((position - Origin - Inset - grab) / Travel, 0f, 1f);

    /// <summary>Updates the dragged axis of <paramref name="offset"/>; unchanged when the thumb fills the track.</summary>
    public Point DragOffset(Axis axis, Point position, Point grab, Point offset)
    {
        if (Travel <= 0f)
        {
            return offset;
        }
        return axis == Axis.Vertical
            ? offset with { Y = OffsetFor(position.Y, grab.Y) }
            : offset with { X = OffsetFor(position.X, grab.X) };
    }
}
