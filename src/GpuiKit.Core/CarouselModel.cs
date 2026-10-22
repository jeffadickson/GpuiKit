namespace GpuiKit.Core;

/// <summary>
/// Selection, snap geometry and loop-runway logic of a carousel. Port of the non-gesture core of <c>CarouselState</c>
/// (component/src/carousel/state.rs). GPUI's <c>ScrollHandle</c> becomes <see cref="ScrollOffset"/>/<see cref="MaxScrollOffset"/>;
/// pointer/trackpad gesture tracking and settle timers are NOT ported (they belong to the UI layer). Scroll offsets are negative.
/// </summary>
public sealed class CarouselModel
{
    private sealed record LoopLayout(float CycleExtent, float TrackGap, float RunwayExtent, bool RunwayReady);

    private Rect? _viewport;
    private List<Rect> _items = new();
    private bool _geometryHasRunway;
    private LoopLayout? _loopLayout;
    private bool _loopLayoutRemovalPending;
    private Point? _loopMotionTarget;
    private bool _looping;

    public CarouselModel(int itemCount)
    {
        ItemCount = itemCount;
        SelectedIndex = itemCount > 0 ? 0 : null;
    }

    public int ItemCount { get; private set; }

    public int? SelectedIndex { get; private set; }

    public Axis Axis { get; private set; } = Axis.Horizontal;

    public bool IsLooping => _looping;

    /// <summary>The scroll handle's current offset (negative as content moves left/up).</summary>
    public Point ScrollOffset { get; set; }

    /// <summary>The scroll handle's max offset (positive magnitudes), used to bound snap targets when not looping.</summary>
    public Point MaxScrollOffset { get; set; }

    /// <summary>Advances only when the scroll coordinate is silently rebased to an equivalent cycle.</summary>
    public int MotionRevision { get; private set; }

    /// <summary>Raised once per successful user-facing selection (never for programmatic setters).</summary>
    public event Action<int>? Change;

    // ---- construction-style setters (silent) ----

    public CarouselModel WithSelectedIndex(int index)
    {
        SelectedIndex = ClampIndex(index);
        return this;
    }

    public CarouselModel WithAxis(Axis axis)
    {
        Axis = axis;
        return this;
    }

    public CarouselModel WithLooping(bool looping)
    {
        _looping = looping;
        return this;
    }

    public bool HasPrevious => SelectedIndex is { } i && NavigationIndex(i, false) is not null;

    public bool HasNext => SelectedIndex is { } i && NavigationIndex(i, true) is not null;

    // ---- programmatic (silent) ----

    public void SetSelectedIndex(int index)
    {
        RebasePendingLoopMotion();
        var next = ClampIndex(index);
        var current = SelectedIndex;
        var wrapped = current is { } c && next is { } n && IsLoopWrap(c, n);
        var loopTarget = wrapped && current is { } cc && next is { } nn ? AdjacentLoopTarget(cc, nn) : null;
        _loopMotionTarget = loopTarget is { } t && next is { } ix && SnapTargetFor(ix) is { } real && PrimaryOffset(real) != PrimaryOffset(t) ? t : null;
        if (wrapped && loopTarget is null)
        {
            MotionRevision++;
        }
        SelectedIndex = next;
    }

    public void SetItemCount(int itemCount)
    {
        if (ItemCount == itemCount)
        {
            return;
        }
        ItemCount = itemCount;
        SelectedIndex = SelectedIndex is { } i && itemCount > 0 ? Math.Min(i, itemCount - 1) : null;
        if (SelectedIndex is null && itemCount > 0)
        {
            SelectedIndex = 0;
        }
        if (_loopLayout is not null)
        {
            ScrollOffset = default;
            MotionRevision++;
        }
        _items.Clear();
        _loopLayout = null;
        _loopLayoutRemovalPending = _geometryHasRunway;
        _loopMotionTarget = null;
    }

    public void SetAxis(Axis axis)
    {
        if (Axis == axis) return;
        Axis = axis;
        ScrollOffset = default;
        _loopLayout = null;
        _loopLayoutRemovalPending = _geometryHasRunway;
        _loopMotionTarget = null;
        MotionRevision++;
    }

    public void SetLooping(bool looping)
    {
        if (_looping == looping) return;
        _looping = looping;
        UpdateLoopLayout();
        _loopMotionTarget = null;
    }

    // ---- user-facing selection (emits Change once) ----

    public bool SelectIndex(int index)
    {
        if (index < 0 || index >= ItemCount)
        {
            return false;
        }
        var wrapped = SelectedIndex is { } c && IsLoopWrap(c, index);
        return SelectIndexWithWrap(index, wrapped);
    }

    public bool SelectPrevious() => Step(false);

    public bool SelectNext() => Step(true);

    public bool SelectFirst() => SelectIndex(0);

    public bool SelectLast() => ItemCount > 0 && SelectIndex(ItemCount - 1);

    private bool Step(bool next)
    {
        if (SelectedIndex is not { } current || NavigationIndex(current, next) is not { } index)
        {
            return false;
        }
        return SelectIndexWithWrap(index, IsLoopWrap(current, index));
    }

    private bool SelectIndexWithWrap(int index, bool wrapped)
    {
        if (ClampIndex(index) is not { } clamped)
        {
            return false;
        }
        RebasePendingLoopMotion();
        if (SelectedIndex == clamped)
        {
            return false;
        }
        var current = SelectedIndex;
        var loopTarget = wrapped && current is { } c ? AdjacentLoopTarget(c, clamped) : null;
        _loopMotionTarget = loopTarget is { } t && SnapTargetFor(clamped) is { } real && PrimaryOffset(real) != PrimaryOffset(t) ? t : null;
        SelectedIndex = clamped;
        if (wrapped && loopTarget is null)
        {
            MotionRevision++;
        }
        Change?.Invoke(clamped);
        return true;
    }

    private int? ClampIndex(int index) => ItemCount > 0 ? Math.Min(Math.Max(index, 0), ItemCount - 1) : null;

    private bool IsLoopWrap(int current, int next) =>
        RuntimeLooping && ItemCount > 1 && ((current == 0 && next + 1 == ItemCount) || (current + 1 == ItemCount && next == 0));

    /// <summary>Next logical item with a distinct physical snap point; falls back to logical neighbours until geometry is laid out.</summary>
    private int? NavigationIndex(int current, bool next)
    {
        if (RuntimeLooping || !GeometryIsReady)
        {
            return LogicalNavigationIndex(current, next);
        }
        if (SnapTargetFor(current) is not { } currentTarget)
        {
            return null;
        }
        var cur = PrimaryOffset(currentTarget);
        bool Distinct(int ix) => SnapTargetFor(ix) is { } t && PrimaryOffset(t) != cur;
        if (next)
        {
            for (var ix = current + 1; ix < ItemCount; ix++) if (Distinct(ix)) return ix;
        }
        else
        {
            for (var ix = current - 1; ix >= 0; ix--) if (Distinct(ix)) return ix;
        }
        return null;
    }

    private int? LogicalNavigationIndex(int current, bool next)
    {
        if (next)
        {
            if (current + 1 < ItemCount) return current + 1;
            return RuntimeLooping && ItemCount > 1 ? 0 : null;
        }
        if (current > 0) return current - 1;
        return RuntimeLooping && ItemCount > 1 ? ItemCount - 1 : null;
    }

    private bool GeometryIsReady => _viewport is not null && _items.Count == ItemCount;

    private bool RuntimeLooping => _looping && (!GeometryIsReady || _loopLayout is not null);

    // ---- geometry ----

    /// <summary>Records the scroll track (viewport) and item bounds after layout. Test/host entry point (Rust: <c>set_geometry</c>).</summary>
    public void SetGeometry(Rect viewport, IEnumerable<Rect> items) => SetGeometryWithRunway(viewport, items, _loopLayout is not null);

    public void SetGeometryWithRunway(Rect viewport, IEnumerable<Rect> items, bool hasRunway)
    {
        _viewport = viewport;
        _items = items.ToList();
        _geometryHasRunway = hasRunway;
        UpdateLoopLayout();
    }

    /// <summary>The runway reserved on both sides of the real item cycle.</summary>
    public float? LoopRunway => _loopLayout?.CycleExtent;

    public bool IsLoopLayoutTransitioning => _loopLayoutRemovalPending || _loopLayout is { RunwayReady: false };

    /// <summary>Visual offset of one item in the circular track.</summary>
    public Point LoopItemOffset(int index)
    {
        if (_loopLayout is not { } layout)
        {
            return default;
        }
        if (!layout.RunwayReady)
        {
            return AxisPoint(-layout.RunwayExtent);
        }
        if (_viewport is not { } viewport || index < 0 || index >= _items.Count)
        {
            return default;
        }
        var item = _items[index];
        var viewportCenter = PrimaryStart(viewport) + AlongAxis(viewport.Size) / 2f - PrimaryOffset(ScrollOffset);
        var itemCenter = PrimaryStart(item) + AlongAxis(item.Size) / 2f;
        var cycles = Math.Clamp(MathF.Round((viewportCenter - itemCenter) / layout.CycleExtent, MidpointRounding.AwayFromZero), -1f, 1f);
        return AxisPoint(layout.CycleExtent * cycles);
    }

    /// <summary>Target used by content motion: during a boundary wrap, the equivalent snap in the adjacent runway cycle.</summary>
    public Point? MotionTargetFor(int index) =>
        _loopMotionTarget is { } t && SelectedIndex == index ? t : SnapTargetFor(index);

    /// <summary>Geometry-derived snap offset for <paramref name="index"/>.</summary>
    public Point? SnapTargetFor(int index)
    {
        if (_viewport is not { } viewport || index < 0 || index >= _items.Count)
        {
            return null;
        }
        return SnapOffset(viewport, _items[index]);
    }

    /// <summary>Nearest item for a scroll offset (ties keep the first, which makes the first trailing duplicate canonical).</summary>
    public int? NearestIndex(Point offset)
    {
        if (_viewport is not { } viewport || _items.Count == 0)
        {
            return null;
        }
        int? best = null;
        var bestDistance = float.PositiveInfinity;
        for (var i = 0; i < _items.Count; i++)
        {
            var d = LoopingDistance(offset, viewport, _items[i]);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = i;
            }
        }
        return best;
    }

    private Point SnapOffset(Rect viewport, Rect item)
    {
        var offset = ScrollOffset;
        var target = Axis == Axis.Horizontal ? viewport.Left - item.Left : viewport.Top - item.Top;
        if (_loopLayout is { RunwayReady: true } layout)
        {
            var contentInset = _items.Count > 0
                ? PrimaryStart(_items[0]) - PrimaryStart(viewport) - layout.RunwayExtent
                : 0f;
            target += contentInset;
        }
        else
        {
            target = Math.Clamp(target, -MaxSnapOffset(), 0f);
        }
        return SetPrimary(offset, target);
    }

    private float MaxSnapOffset()
    {
        var handleMax = Math.Max(PrimaryOffset(MaxScrollOffset), 0f);
        if (_viewport is not { } viewport || _items.Count == 0)
        {
            return handleMax;
        }
        var start = _items.Min(PrimaryStart);
        var end = _items.Max(PrimaryEnd);
        return Math.Max(handleMax, Math.Max(end - start - AlongAxis(viewport.Size), 0f));
    }

    private float LoopingDistance(Point offset, Rect viewport, Rect item)
    {
        var target = PrimaryOffset(SnapOffset(viewport, item));
        var current = PrimaryOffset(offset);
        var distance = MathF.Abs(current - target);
        if (_loopLayout is not { RunwayReady: true } layout)
        {
            return distance;
        }
        return Math.Min(distance, Math.Min(MathF.Abs(current - (target - layout.CycleExtent)), MathF.Abs(current - (target + layout.CycleExtent))));
    }

    private Point? AdjacentLoopTarget(int current, int next)
    {
        if (_loopLayout is not { RunwayReady: true } layout || SnapTargetFor(next) is not { } target)
        {
            return null;
        }
        float cycle;
        if (current + 1 == ItemCount && next == 0) cycle = -layout.CycleExtent;
        else if (current == 0 && next + 1 == ItemCount) cycle = layout.CycleExtent;
        else return null;
        return SetPrimary(target, PrimaryOffset(target) + cycle);
    }

    private void UpdateLoopLayout()
    {
        var previous = _loopLayout;
        var metrics = MeasuredCycleMetrics();
        (float Extent, float Gap)? next = metrics is { } m
            && _looping && ItemCount > 1 && m.Extent > 0f && _viewport is { } vp && m.Extent >= AlongAxis(vp.Size)
            ? m
            : null;

        if (next is not { } n)
        {
            if (previous is { RunwayReady: true } prev)
            {
                ShiftScrollCoordinate(prev.RunwayExtent);
                MotionRevision++;
            }
            if (previous is not null)
            {
                _loopLayoutRemovalPending = _geometryHasRunway;
            }
            else if (_loopLayoutRemovalPending && !_geometryHasRunway)
            {
                _loopLayoutRemovalPending = false;
            }
            _loopLayout = null;
            _loopMotionTarget = null;
            return;
        }

        var sameExtent = previous is not null
            && MathF.Abs(previous.CycleExtent - n.Extent) <= 0.5f
            && MathF.Abs(previous.TrackGap - n.Gap) <= 0.5f;
        if (!sameExtent)
        {
            if (previous is { RunwayReady: true } prev)
            {
                ShiftScrollCoordinate(prev.RunwayExtent);
                _loopMotionTarget = null;
                MotionRevision++;
            }
            _loopLayoutRemovalPending = false;
            _loopLayout = new LoopLayout(n.Extent, n.Gap, n.Extent + n.Gap, false);
            return;
        }

        if (previous is { RunwayReady: false } layout && _geometryHasRunway)
        {
            ShiftScrollCoordinate(-layout.RunwayExtent);
            _loopLayout = layout with { RunwayReady = true };
            MotionRevision++;
        }
    }

    private (float Extent, float Gap)? MeasuredCycleMetrics()
    {
        if (_items.Count == 0)
        {
            return null;
        }
        var first = _items[0];
        var last = _items[^1];
        var gap = _items.Count > 1 ? Math.Max(PrimaryStart(_items[1]) - PrimaryEnd(first), 0f) : 0f;
        return (Math.Max(PrimaryEnd(last) - PrimaryStart(first) + gap, 0f), gap);
    }

    private void ShiftScrollCoordinate(float delta)
    {
        ScrollOffset = SetPrimary(ScrollOffset, PrimaryOffset(ScrollOffset) + delta);
        if (_loopMotionTarget is { } t)
        {
            _loopMotionTarget = SetPrimary(t, PrimaryOffset(t) + delta);
        }
    }

    private bool RebasePendingLoopMotion()
    {
        if (_loopMotionTarget is not { } virtualTarget)
        {
            return false;
        }
        if (SelectedIndex is not { } sel || SnapTargetFor(sel) is not { } real)
        {
            _loopMotionTarget = null;
            return false;
        }
        ShiftScrollCoordinate(PrimaryOffset(real) - PrimaryOffset(virtualTarget));
        _loopMotionTarget = null;
        MotionRevision++;
        return true;
    }

    /// <summary>Silently returns a settled virtual target to the middle cycle. Null if not yet settled (within 0.01px).</summary>
    public Point? SettleLoopMotion(Point rendered)
    {
        if (_loopMotionTarget is not { } target || MathF.Abs(PrimaryOffset(rendered) - PrimaryOffset(target)) > 0.01f)
        {
            return null;
        }
        if (SelectedIndex is not { } sel || SnapTargetFor(sel) is not { } real)
        {
            return null;
        }
        _loopMotionTarget = null;
        ScrollOffset = real;
        MotionRevision++;
        return real;
    }

    // ---- axis helpers ----

    private float PrimaryOffset(Point p) => Axis == Axis.Horizontal ? p.X : p.Y;

    private float PrimaryStart(Rect r) => Axis == Axis.Horizontal ? r.Left : r.Top;

    private float PrimaryEnd(Rect r) => Axis == Axis.Horizontal ? r.Right : r.Bottom;

    private float AlongAxis(Size s) => Axis == Axis.Horizontal ? s.Width : s.Height;

    private Point AxisPoint(float v) => Axis == Axis.Horizontal ? new Point(v, 0f) : new Point(0f, v);

    private Point SetPrimary(Point p, float v) => Axis == Axis.Horizontal ? p with { X = v } : p with { Y = v };
}
