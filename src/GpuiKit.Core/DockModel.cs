using System.Text.Json.Serialization;

namespace GpuiKit.Core;

/// <summary>Where a dock sits. JSON tags are frozen by the Rust persisted-schema contract: "center" | "left" | "bottom" | "right".</summary>
[JsonConverter(typeof(LowerCaseEnumConverter<DockPlacement>))]
public enum DockPlacement
{
    Center,
    Left,
    Bottom,
    Right,
}

public static class DockPlacementExt
{
    /// <summary>Center is horizontal (as in Rust), only Bottom is vertical.</summary>
    public static Axis Axis(this DockPlacement p) => p == DockPlacement.Bottom ? Core.Axis.Vertical : Core.Axis.Horizontal;

    public static bool IsLeft(this DockPlacement p) => p == DockPlacement.Left;

    public static bool IsBottom(this DockPlacement p) => p == DockPlacement.Bottom;

    public static bool IsRight(this DockPlacement p) => p == DockPlacement.Right;
}

/// <summary>
/// Pure arithmetic for resizing one dock (left/right/bottom). Port of <c>DockSizing</c> in <c>dock/dock_placement.rs</c>.
/// The caller supplies the area bounds and the opposite dock's size. Immutable builder.
/// </summary>
public sealed record DockSizing
{
    /// <summary>Rust <c>PANEL_MIN_SIZE</c> (resizable/mod.rs).</summary>
    public const float PanelMinSize = 100f;

    public DockSizing(DockPlacement placement) => Placement = placement;

    public DockPlacement Placement { get; }

    public Rect Area { get; init; }

    public float OppositeDockSize { get; init; }

    public DockSizing WithAreaBounds(Rect area) => this with { Area = area };

    /// <summary>Sets only the area width, leaving origin and height untouched.</summary>
    public DockSizing WithAreaWidth(float width) => this with { Area = Area with { Size = Area.Size with { Width = width } } };

    /// <summary>Sets only the area height, leaving origin and width untouched.</summary>
    public DockSizing WithAreaHeight(float height) => this with { Area = Area with { Size = Area.Size with { Height = height } } };

    public DockSizing WithOppositeDockSize(float size) => this with { OppositeDockSize = size };

    /// <summary>
    /// The dock size the pointer implies, before clamping. Center has no edge to measure from and answers zero rather than throwing
    /// (a base-layer helper must not crash an app over a value its own enum permits).
    /// </summary>
    public float SizeFromPointer(Point pointer) => Placement switch
    {
        DockPlacement.Left => pointer.X - Area.Left,
        DockPlacement.Right => Area.Right - pointer.X,
        DockPlacement.Bottom => Area.Bottom - pointer.Y,
        _ => 0f,
    };

    /// <summary>
    /// Clamps a size into the range the dock may occupy: never below <see cref="PanelMinSize"/>, never so large it squeezes the opposite dock
    /// below it. The <c>max(PanelMinSize)</c> on the computed maximum keeps the range non-empty when the area is narrower than both minimums.
    /// Center constrains nothing and returns the size unchanged.
    /// </summary>
    public float Clamp(float size)
    {
        float max;
        switch (Placement)
        {
            case DockPlacement.Left or DockPlacement.Right:
                max = Math.Max(Area.Size.Width - PanelMinSize - OppositeDockSize, PanelMinSize);
                break;
            case DockPlacement.Bottom:
                max = Math.Max(Area.Size.Height - PanelMinSize, PanelMinSize);
                break;
            default:
                return size;
        }
        return Math.Clamp(size, PanelMinSize, max);
    }
}

/// <summary>Runtime state of one dock: open, collapsible, size, and whether it is mid-resize. Port of <c>Dock</c>.</summary>
public sealed class Dock
{
    private float _size;

    public Dock(float size) => _size = size;

    public bool IsOpen { get; set; } = true;

    public bool IsCollapsible { get; set; } = true;

    public bool IsResizing { get; set; }

    /// <summary>A size below the minimum that a drag in progress is showing; never persisted.</summary>
    public float? LiveSize { get; set; }

    public float Size => _size;

    /// <summary>Sets the size, never below <see cref="DockSizing.PanelMinSize"/> (a smaller value would collapse the dock and persist that).</summary>
    public void SetSize(float size) => _size = Math.Max(size, DockSizing.PanelMinSize);
}

/// <summary>Identifies a panel in a tab group (Rust <c>PanelId</c>).</summary>
public readonly record struct PanelId(ulong Value)
{
    public static PanelId FromU64(ulong n) => new(n);
}

/// <summary>
/// Tracks what each panel was last told about its active state so a group emits exactly one notification per real edge.
/// Port of <c>ActiveTracker</c> in <c>dock/active.rs</c>.
/// </summary>
public sealed class ActiveTracker
{
    private readonly Dictionary<PanelId, bool> _notified = new();
    private bool _syncScheduled;

    /// <summary>
    /// Compares the group's membership and displayed panel with what each panel was last told and returns only the real edges, with
    /// deactivations before the single possible activation. A panel that left the group is forgotten, not deactivated.
    /// </summary>
    public IReadOnlyList<(PanelId Panel, bool Active)> Reconcile(IReadOnlyList<PanelId> panels, PanelId? displayed)
    {
        foreach (var gone in _notified.Keys.Where(k => !panels.Contains(k)).ToList())
        {
            _notified.Remove(gone);
        }

        var deactivations = new List<(PanelId, bool)>();
        (PanelId, bool)? activation = null;

        foreach (var panel in panels)
        {
            var shouldBeActive = displayed == panel;
            bool? wasActive = _notified.TryGetValue(panel, out var v) ? v : null;
            if (wasActive == shouldBeActive)
            {
                continue;
            }
            if (!shouldBeActive && wasActive is null)
            {
                // Never announce false to a panel that was never told true.
                _notified[panel] = false;
                continue;
            }

            _notified[panel] = shouldBeActive;
            if (shouldBeActive)
            {
                activation = (panel, true);
            }
            else
            {
                deactivations.Add((panel, false));
            }
        }

        if (activation is { } a)
        {
            deactivations.Add(a);
        }
        return deactivations;
    }

    /// <summary>Records what a panel was last told without emitting anything (for a panel moved between groups while displayed).</summary>
    public void Seed(PanelId panel, bool active) => _notified[panel] = active;

    /// <summary>What this tracker last told <paramref name="panel"/>, if anything. A pure read.</summary>
    public bool? LastNotified(PanelId panel) => _notified.TryGetValue(panel, out var v) ? v : null;

    public bool Tracks(PanelId panel) => _notified.ContainsKey(panel);

    /// <summary>Returns whether a sync needs scheduling (false if one is already pending).</summary>
    public bool ScheduleSync()
    {
        var needed = !_syncScheduled;
        _syncScheduled = true;
        return needed;
    }

    public void SyncFinished() => _syncScheduled = false;
}
