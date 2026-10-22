namespace GpuiKit.Core;

public enum TouchPhase
{
    Started,
    Moved,
    Ended,
    Cancelled,
}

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

    // gestures (Rust: PointerGesture / ScrollGesture and the settle bookkeeping)
    private sealed class PointerGesture
    {
        public Point StartPosition;
        public Point StartOffset;
        public int? StartIndex;
        public float TotalDelta;
        public bool AxisLocked;
    }

    private sealed class ScrollGesture
    {
        public Point StartOffset;
        public int? StartIndex;
        public float TotalDelta;
    }

    private PointerGesture? _pointer;
    private ScrollGesture? _scroll;
    private bool _ignoreScrollUntilQuiet;
    private int _scrollSettleEpoch;
    private bool _suppressPointerClick;
    private bool _wheelBurstActive;
    private int _wheelBurstEpoch;
    private long _now;
    private readonly List<(long Due, Action Fire)> _timers = new();

    /// <summary>Pointer axis-lock threshold in px (Rust POINTER_AXIS_LOCK_THRESHOLD).</summary>
    public const float PointerAxisLockThreshold = 2f;

    /// <summary>Quiet period that ends a trackpad gesture (Rust SCROLL_EVENT_SEPARATION, aligned with GPUI OngoingScroll timeout).</summary>
    public const long ScrollEventSeparationMs = 28;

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
        CancelInteractions();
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
        CancelInteractions();
    }

    public void SetAxis(Axis axis)
    {
        if (Axis == axis) return;
        Axis = axis;
        ScrollOffset = default;
        _loopLayout = null;
        _loopLayoutRemovalPending = _geometryHasRunway;
        _loopMotionTarget = null;
        CancelInteractions();
        MotionRevision++;
    }

    public void SetLooping(bool looping)
    {
        if (_looping == looping) return;
        _looping = looping;
        UpdateLoopLayout();
        _loopMotionTarget = null;
        CancelInteractions();
    }

    // ---- user-facing selection (emits Change once) ----

    public bool SelectIndex(int index)
    {
        if (index < 0 || index >= ItemCount)
        {
            CancelInteractions();
            return false;
        }
        var wrapped = SelectedIndex is { } c && IsLoopWrap(c, index);
        return SelectIndexWithWrap(index, wrapped);
    }

    public bool SelectPrevious() => Step(false);

    public bool SelectNext() => Step(true);

    public bool SelectFirst() => SelectIndex(0);

    public bool SelectLast()
    {
        if (ItemCount == 0)
        {
            CancelInteractions();
            return false;
        }
        return SelectIndex(ItemCount - 1);
    }

    private bool Step(bool next)
    {
        if (SelectedIndex is not { } current)
        {
            return false;
        }
        if (NavigationIndex(current, next) is not { } index)
        {
            CancelInteractions();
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
        CancelInteractions();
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
                _pointer = null;
                _scroll = null;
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
        if (_pointer is { } pg) pg.StartOffset = SetPrimary(pg.StartOffset, PrimaryOffset(pg.StartOffset) + delta);
        if (_scroll is { } sg) sg.StartOffset = SetPrimary(sg.StartOffset, PrimaryOffset(sg.StartOffset) + delta);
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

    // ---- interaction state ----

    /// <summary>Whether pointer or trackpad input is currently active.</summary>
    public bool IsInteracting => _pointer is not null || _scroll is not null;

    public bool HasScrollGesture => _scroll is not null;

    internal Point? PointerStartOffset => _pointer?.StartOffset;

    /// <summary>Whether the active pointer gesture has committed to this axis.</summary>
    public bool IsPointerDragLocked => _pointer is { AxisLocked: true };

    /// <summary>A cross-axis move cancelled this pointer sequence; the release should be swallowed.</summary>
    public bool ShouldSuppressPointerClick => _suppressPointerClick;

    /// <summary>True while trackpad events are being ignored (handed to an ancestor scroller) until a quiet period.</summary>
    public bool IgnoringScrollUntilQuiet => _ignoreScrollUntilQuiet;

    public bool WheelBurstActive => _wheelBurstActive;

    // ---- timers (Rust spawns background timers; here an explicit clock) ----

    /// <summary>Advances the model clock, firing due timers in deadline order.</summary>
    public void Advance(long ms)
    {
        _now += ms;
        while (_timers.Count > 0)
        {
            var next = _timers.Select((t, i) => (t, i)).OrderBy(x => x.t.Due).ThenBy(x => x.i).First();
            if (next.t.Due > _now) break;
            _timers.RemoveAt(next.i);
            next.t.Fire();
        }
    }

    private void Schedule(Action fire) => _timers.Add((_now + ScrollEventSeparationMs, fire));

    private void ScheduleScrollSettle()
    {
        var epoch = ++_scrollSettleEpoch;
        Schedule(() =>
        {
            if (_scrollSettleEpoch == epoch && _scroll is not null) FinishScroll(false);
        });
    }

    private void ScheduleIgnoredScrollRecovery()
    {
        var epoch = ++_scrollSettleEpoch;
        Schedule(() =>
        {
            if (_scrollSettleEpoch == epoch) _ignoreScrollUntilQuiet = false;
        });
    }

    private void ScheduleWheelBurstEnd()
    {
        var epoch = ++_wheelBurstEpoch;
        Schedule(() =>
        {
            if (_wheelBurstEpoch == epoch) _wheelBurstActive = false;
        });
    }

    private void InvalidateScrollSettle() => _scrollSettleEpoch++;

    private void CancelInteractions()
    {
        var cancelledScroll = _scroll is not null;
        _pointer = null;
        _scroll = null;
        InvalidateScrollSettle();
        if (cancelledScroll)
        {
            _ignoreScrollUntilQuiet = true;
            ScheduleIgnoredScrollRecovery();
        }
    }

    // ---- pointer drag ----

    /// <summary>Begins a pointer drag. Returns false when there is nothing to scroll (fewer than 2 items).</summary>
    public bool BeginDrag(Point position)
    {
        var cancelledScroll = _scroll is not null;
        _suppressPointerClick = false;
        if (ItemCount < 2)
        {
            return false;
        }
        RebasePendingLoopMotion();
        _pointer = new PointerGesture { StartPosition = position, StartOffset = ScrollOffset, StartIndex = SelectedIndex };
        if (_scroll is not null)
        {
            _ignoreScrollUntilQuiet = true;
        }
        _scroll = null;
        InvalidateScrollSettle();
        if (cancelledScroll)
        {
            ScheduleIgnoredScrollRecovery();
        }
        return true;
    }

    /// <summary>
    /// Updates the drag after locking it to the carousel axis. Within the 2px dead zone nothing happens; a cross-axis drag cancels this gesture
    /// (so an ancestor can handle it) and suppresses the click. Returns whether the drag is active and moving this axis.
    /// </summary>
    public bool UpdateDrag(Point position)
    {
        if (_pointer is not { } gesture)
        {
            return false;
        }
        var delta = new Point(position.X - gesture.StartPosition.X, position.Y - gesture.StartPosition.Y);
        var primary = Axis == Axis.Horizontal ? delta.X : delta.Y;
        if (!gesture.AxisLocked)
        {
            var cross = Axis == Axis.Horizontal ? delta.Y : delta.X;
            if (Math.Max(MathF.Abs(primary), MathF.Abs(cross)) <= PointerAxisLockThreshold)
            {
                return false;
            }
            if (MathF.Abs(cross) > MathF.Abs(primary))
            {
                _pointer = null;
                _suppressPointerClick = true;
                return false;
            }
            gesture.AxisLocked = true;
        }
        gesture.TotalDelta = primary;
        ScrollOffset = SetPrimary(gesture.StartOffset, ClampedOffset(PrimaryOffset(gesture.StartOffset) + primary));
        NormalizeLoopCoordinate();
        return true;
    }

    /// <summary>Finishes a pointer drag by selecting the nearest item. The offset is left where the drag put it (the snap animation origin).</summary>
    public bool FinishDrag()
    {
        _suppressPointerClick = false;
        if (_pointer is not { } gesture)
        {
            return false;
        }
        _pointer = null;
        return FinishSnapshot(gesture.StartOffset, gesture.StartIndex, gesture.TotalDelta);
    }

    // ---- trackpad scroll ----

    /// <summary>
    /// Applies a precise trackpad delta. Returns whether the delta moved the offset or can be consumed by a looping carousel (so the host should not
    /// pass it on). Ignored while the gesture is handed to an ancestor.
    /// </summary>
    public bool HandleScrollDelta(Axis axis, float delta, TouchPhase phase)
    {
        if (axis != Axis || ItemCount < 2)
        {
            return false;
        }
        RebasePendingLoopMotion();

        if (_ignoreScrollUntilQuiet)
        {
            switch (phase)
            {
                case TouchPhase.Started:
                    _ignoreScrollUntilQuiet = false;
                    InvalidateScrollSettle();
                    break;
                case TouchPhase.Ended or TouchPhase.Cancelled:
                    _ignoreScrollUntilQuiet = false;
                    InvalidateScrollSettle();
                    return false;
                default:
                    ScheduleIgnoredScrollRecovery();
                    return false;
            }
        }

        if (phase == TouchPhase.Started && _scroll is not null)
        {
            FinishScroll(false);
        }
        if (_scroll is null)
        {
            _pointer = null;
            _scroll = new ScrollGesture { StartOffset = ScrollOffset, StartIndex = SelectedIndex };
        }
        _scroll.TotalDelta += delta;

        var previous = ScrollOffset;
        ScrollOffset = SetPrimary(ScrollOffset, ClampedOffset(PrimaryOffset(ScrollOffset) + delta));
        NormalizeLoopCoordinate();
        var moved = ScrollOffset != previous;
        if (phase is TouchPhase.Started or TouchPhase.Moved)
        {
            ScheduleScrollSettle();
        }
        return moved || RuntimeLooping;
    }

    /// <summary>Finishes a precise trackpad gesture. A cancelled gesture restores the original offset and never selects.</summary>
    public bool FinishScroll(bool cancelled)
    {
        InvalidateScrollSettle();
        if (_ignoreScrollUntilQuiet)
        {
            _ignoreScrollUntilQuiet = false;
            return false;
        }
        if (_scroll is not { } gesture)
        {
            return false;
        }
        _scroll = null;
        if (cancelled)
        {
            ScrollOffset = gesture.StartOffset;
            return false;
        }
        return FinishSnapshot(gesture.StartOffset, gesture.StartIndex, gesture.TotalDelta);
    }

    /// <summary>Hands a trackpad gesture that began at an edge to an ancestor scroller until it ends or goes quiet.</summary>
    public void DeferScrollToAncestor()
    {
        _scroll = null;
        InvalidateScrollSettle();
        _ignoreScrollUntilQuiet = true;
        ScheduleIgnoredScrollRecovery();
    }

    /// <summary>
    /// One mouse-wheel notch. Line deltas carry no phases, so events within one quiet period form a burst that the first event assigns: a step keeps the
    /// whole burst here; a burst that cannot step belongs to an ancestor. Positive delta = previous.
    /// </summary>
    public bool HandleWheelStep(Axis axis, float delta)
    {
        if (axis != Axis || delta == 0f)
        {
            return false;
        }
        if (_ignoreScrollUntilQuiet)
        {
            ScheduleIgnoredScrollRecovery();
            return false;
        }
        if (_wheelBurstActive)
        {
            ScheduleWheelBurstEnd();
            return true;
        }
        var stepped = delta > 0f ? SelectPrevious() : SelectNext();
        if (stepped)
        {
            _wheelBurstActive = true;
            ScheduleWheelBurstEnd();
        }
        else
        {
            _ignoreScrollUntilQuiet = true;
            ScheduleIgnoredScrollRecovery();
        }
        return stepped;
    }

    private bool FinishSnapshot(Point startOffset, int? startIndex, float totalDelta)
    {
        var current = ScrollOffset;
        int? selected = RuntimeLooping
            ? LoopBoundaryIndex(startIndex, totalDelta) ?? NearestIndex(current)
            : NearestIndex(current);

        var changed = false;
        if (selected is { } index && SelectedIndex != index)
        {
            var wrapped = SelectedIndex is { } c && IsLoopWrap(c, index);
            changed = SelectIndexWithWrap(index, wrapped);
        }
        if (selected is null)
        {
            ScrollOffset = startOffset;
        }
        return changed;
    }

    /// <summary>A drag of at least a quarter viewport past the first/last item wraps to the opposite end.</summary>
    private int? LoopBoundaryIndex(int? startIndex, float totalDelta)
    {
        if (startIndex is not { } start)
        {
            return null;
        }
        var threshold = SnapExtent() * 0.25f;
        if (MathF.Abs(totalDelta) < Math.Max(threshold, 1f))
        {
            return null;
        }
        if (start == 0 && totalDelta > 0f) return ItemCount > 0 ? ItemCount - 1 : null;
        if (start + 1 == ItemCount && totalDelta < 0f) return 0;
        return null;
    }

    private float SnapExtent() =>
        _viewport is { } vp ? AlongAxis(vp.Size)
        : _items.Count > 0 ? AlongAxis(_items[0].Size)
        : 1f;

    private float ClampedOffset(float value)
    {
        var bound = Math.Max(PrimaryOffset(MaxScrollOffset), 0f);
        return Math.Clamp(value, -bound, 0f);
    }

    /// <summary>
    /// Keeps an active gesture inside the middle runway: moving by one full cycle is visually identical (every item is painted in the closest cycle),
    /// so gesture snapshots move with the offset and continuous input never reaches the finite runway edge.
    /// </summary>
    internal bool NormalizeLoopCoordinate()
    {
        if (_loopLayout is not { RunwayReady: true } layout || layout.CycleExtent <= 0f
            || SnapTargetFor(0) is not { } firstT || ItemCount <= 0 || SnapTargetFor(ItemCount - 1) is not { } lastT)
        {
            return false;
        }
        var first = PrimaryOffset(firstT);
        var last = PrimaryOffset(lastT);
        var current = PrimaryOffset(ScrollOffset);
        var delta = 0f;
        while (current <= first - layout.CycleExtent)
        {
            current += layout.CycleExtent;
            delta += layout.CycleExtent;
        }
        while (current >= last + layout.CycleExtent)
        {
            current -= layout.CycleExtent;
            delta -= layout.CycleExtent;
        }
        if (delta == 0f)
        {
            return false;
        }
        ShiftScrollCoordinate(delta);
        return true;
    }

    // ---- axis helpers ----

    private float PrimaryOffset(Point p) => Axis == Axis.Horizontal ? p.X : p.Y;

    private float PrimaryStart(Rect r) => Axis == Axis.Horizontal ? r.Left : r.Top;

    private float PrimaryEnd(Rect r) => Axis == Axis.Horizontal ? r.Right : r.Bottom;

    private float AlongAxis(Size s) => Axis == Axis.Horizontal ? s.Width : s.Height;

    private Point AxisPoint(float v) => Axis == Axis.Horizontal ? new Point(v, 0f) : new Point(0f, v);

    private Point SetPrimary(Point p, float v) => Axis == Axis.Horizontal ? p with { X = v } : p with { Y = v };
}
