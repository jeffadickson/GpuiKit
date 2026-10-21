namespace GpuiKit.Core;

/// <summary>Pure scrolling maths from <c>virtual_list.rs</c> and <c>auto_scroll.rs</c>.</summary>
public static class Scrolling
{
    /// <summary>
    /// The items to draw for a viewport: from the first item ending past <paramref name="viewportStart"/> to one item of overdraw past
    /// the end (two when the last visible item is not the final one), never beyond the item count. Both edges are binary searches.
    /// <paramref name="origins"/>[i] + <paramref name="sizes"/>[i] is item i's end and must be non-decreasing. Port of <c>visible_range</c>.
    /// </summary>
    public static (int Start, int End) VisibleRange(IReadOnlyList<float> origins, IReadOnlyList<float> sizes, float viewportStart, float viewportEnd)
    {
        var count = origins.Count;
        int EndsBefore(float edge)
        {
            int low = 0, high = count;
            while (low < high)
            {
                var mid = low + (high - low) / 2;
                if (origins[mid] + sizes[mid] <= edge) low = mid + 1; else high = mid;
            }
            return low;
        }

        var first = EndsBefore(viewportStart);
        var pastEnd = EndsBefore(viewportEnd);
        var last = pastEnd == count ? count : Math.Min(pastEnd + 2, count);
        return (first, Math.Max(last, first));
    }

    /// <summary>Cumulative origins for a list of item sizes (the Rust test helper <c>layout</c>).</summary>
    public static float[] OriginsFor(IReadOnlyList<float> sizes)
    {
        var origins = new float[sizes.Count];
        var cumulative = 0f;
        for (var i = 0; i < sizes.Count; i++)
        {
            origins[i] = cumulative;
            cumulative += sizes[i];
        }
        return origins;
    }

    /// <summary>
    /// Auto-scroll speed (px per tick, negative = up) for a pointer Y while dragging near the edges of a viewport, or null in the dead zone.
    /// Trigger zone starts 16px inside the bounds; speed ramps 12..64 over 96px. Port of <c>AutoScroll::compute_delta</c>.
    /// </summary>
    public static float? AutoScrollDelta(float y, float boundsTop, float boundsBottom)
    {
        const float MinSpeed = 12f;
        const float MaxSpeed = 64f;
        const float InnerZone = 16f;
        const float OuterRamp = 80f;

        var bottomTrigger = boundsBottom - InnerZone;
        var topTrigger = boundsTop + InnerZone;
        if (y > bottomTrigger)
        {
            var t = Math.Min((y - bottomTrigger) / (InnerZone + OuterRamp), 1f);
            return MinSpeed + t * (MaxSpeed - MinSpeed);
        }
        if (y < topTrigger)
        {
            var t = Math.Min((topTrigger - y) / (InnerZone + OuterRamp), 1f);
            return -(MinSpeed + t * (MaxSpeed - MinSpeed));
        }
        return null;
    }
}
