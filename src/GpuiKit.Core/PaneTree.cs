namespace GpuiKit.Core;

/// <summary>Stable container identity; survives structural edits and normalization. Port of <c>NodeId</c> in <c>dock/layout/node.rs</c>.</summary>
public readonly record struct NodeId(ulong Value) : IComparable<NodeId>
{
    public int CompareTo(NodeId other) => Value.CompareTo(other.Value);
}

/// <summary>The shape of one container: a split (axis, children, per-slot sizes) or a tab group (panels, active index).</summary>
public sealed class PaneNode
{
    internal PaneNode(NodeId id, Axis axis, List<PaneNode> children, List<float?> sizes)
    {
        Id = id;
        IsSplit = true;
        Axis = axis;
        _children = children;
        _sizes = sizes;
        _panels = new List<PanelId>();
    }

    internal PaneNode(NodeId id, List<PanelId> panels, int activeIndex)
    {
        Id = id;
        IsSplit = false;
        _panels = panels;
        ActiveIndex = activeIndex;
        _children = new List<PaneNode>();
        _sizes = new List<float?>();
    }

    private List<PaneNode> _children;
    private List<float?> _sizes;
    private List<PanelId> _panels;

    public NodeId Id { get; }

    public bool IsSplit { get; private set; }

    public bool IsTabs => !IsSplit;

    /// <summary>Split axis (splits only).</summary>
    public Axis Axis { get; internal set; }

    public IReadOnlyList<PaneNode> Children => _children;

    /// <summary>Per-slot sizes in pixels; null = unconstrained (splits only).</summary>
    public IReadOnlyList<float?> Sizes => _sizes;

    public IReadOnlyList<PanelId> Panels => _panels;

    public int ActiveIndex { get; internal set; }

    internal List<PaneNode> ChildrenMut => _children;

    internal List<float?> SizesMut => _sizes;

    internal List<PanelId> PanelsMut => _panels;

    /// <summary>Depth-first pre-order walk over this node and its descendants.</summary>
    public void Walk(Action<PaneNode> f)
    {
        f(this);
        if (IsSplit)
        {
            foreach (var child in _children)
            {
                child.Walk(f);
            }
        }
    }

    /// <summary>Deep structural clone, keeping ids (Rust <c>Clone</c>).</summary>
    public PaneNode Clone() => IsSplit
        ? new PaneNode(Id, Axis, _children.Select(c => c.Clone()).ToList(), new List<float?>(_sizes))
        : new PaneNode(Id, new List<PanelId>(_panels), ActiveIndex);

    /// <summary>Structural equality including ids (Rust <c>PartialEq</c>).</summary>
    public bool StructurallyEquals(PaneNode other)
    {
        if (Id != other.Id || IsSplit != other.IsSplit) return false;
        if (IsSplit)
        {
            return Axis == other.Axis
                && _sizes.SequenceEqual(other._sizes)
                && _children.Count == other._children.Count
                && _children.Zip(other._children).All(p => p.First.StructurallyEquals(p.Second));
        }
        return ActiveIndex == other.ActiveIndex && _panels.SequenceEqual(other._panels);
    }
}

/// <summary>Whether the root of a tree is pinned to a split. The center of a dock area must stay a split even when empty.</summary>
public enum RootKind
{
    Split,
    Any,
}

/// <summary>Where a panel should land: into a tab group, or beside an existing node in a new tab group.</summary>
public abstract record InsertTarget
{
    private InsertTarget()
    {
    }

    public sealed record Tabs(NodeId Node, int? Index = null, bool Activate = false) : InsertTarget;

    public sealed record Split(NodeId Node, Placement Placement, float? Size = null) : InsertTarget;
}

/// <summary>What one edit changed (only whether anything changed, as in Rust).</summary>
public sealed record EditResult(bool Changed);

/// <summary>
/// One dock region's layout as pure data: splits and tab groups addressed by stable ids. Every edit normalizes before returning.
/// Port of <c>PaneTree</c> (dock/layout/{tree,edit,normalize}.rs). Node ids come from ONE process-wide counter, so ids are unique across
/// every tree (a dock area owns four trees and caches entities by node id).
/// </summary>
public sealed class PaneTree
{
    private const int MaxNormalizePasses = 64;
    private static long s_nextNodeId = -1;

    private PaneNode _root;

    public PaneTree(RootKind rootKind)
    {
        RootKind = rootKind;
        _root = new PaneNode(NextNodeId(), Axis.Horizontal, new List<PaneNode>(), new List<float?>());
    }

    public RootKind RootKind { get; }

    public PaneNode Root => _root;

    private static NodeId NextNodeId() => new((ulong)Interlocked.Increment(ref s_nextNodeId));

    public NodeId AllocateNodeId() => NextNodeId();

    public PaneTree Clone()
    {
        var copy = new PaneTree(RootKind);
        copy._root = _root.Clone();
        return copy;
    }

    public bool StructurallyEquals(PaneTree other) => RootKind == other.RootKind && _root.StructurallyEquals(other._root);

    /// <summary>Every container id, in pre-order.</summary>
    public IReadOnlyList<NodeId> NodeIds()
    {
        var ids = new List<NodeId>();
        _root.Walk(n => ids.Add(n.Id));
        return ids;
    }

    /// <summary>Every panel in the tree, in pre-order.</summary>
    public IReadOnlyList<PanelId> Panels()
    {
        var found = new List<PanelId>();
        _root.Walk(n =>
        {
            if (n.IsTabs) found.AddRange(n.Panels);
        });
        return found;
    }

    public bool ContainsPanel(PanelId panel) => Panels().Contains(panel);

    public PaneNode? FindNode(NodeId id) => PathOf(id) is { } path ? NodeAt(path) : null;

    /// <summary>The tab node holding <paramref name="panel"/> (the last one in pre-order if, wrongly, several do).</summary>
    public NodeId? FindPanelNode(PanelId panel)
    {
        NodeId? found = null;
        _root.Walk(n =>
        {
            if (n.IsTabs && n.Panels.Contains(panel)) found = n.Id;
        });
        return found;
    }

    // ---- edits ----

    public EditResult InsertPanel(PanelId panel, InsertTarget target) => Edit(() => ApplyInsert(panel, target));

    public EditResult RemovePanel(PanelId panel) => Edit(() => DetachPanel(panel));

    /// <summary>Moves a panel without ever removing it from the tree's perspective, so the caller never fires on_removed for a drag.</summary>
    public EditResult MovePanel(PanelId panel, InsertTarget target) => Edit(() =>
    {
        var detached = DetachPanel(panel);
        var inserted = ApplyInsert(panel, target);
        return detached || inserted;
    });

    public EditResult Split(NodeId at, PanelId panel, Placement placement, float? size) =>
        InsertPanel(panel, new InsertTarget.Split(at, placement, size));

    public EditResult SetActive(NodeId node, int index) => Edit(() =>
    {
        if (PathOf(node) is not { } path || NodeAt(path) is not { IsTabs: true } tabs || tabs.ActiveIndex == index)
        {
            return false;
        }
        tabs.ActiveIndex = index;
        return true;
    });

    /// <summary>Replaces a split's slot sizes wholesale; a no-op if the length does not match the child count.</summary>
    public EditResult SetSizes(NodeId node, IReadOnlyList<float?> newSizes) => Edit(() =>
    {
        if (PathOf(node) is not { } path || NodeAt(path) is not { IsSplit: true } split)
        {
            return false;
        }
        if (newSizes.Count != split.Children.Count || split.Sizes.SequenceEqual(newSizes))
        {
            return false;
        }
        split.SizesMut.Clear();
        split.SizesMut.AddRange(newSizes);
        return true;
    });

    /// <summary>Replaces every split's sizes with what it is actually drawn at (zeros mean "not laid out yet" and keep the old slot).</summary>
    public void AdoptMeasuredSizes(IReadOnlyDictionary<NodeId, IReadOnlyList<float>> measured)
    {
        void Walk(PaneNode node)
        {
            if (!node.IsSplit) return;
            if (measured.TryGetValue(node.Id, out var actual) && actual.Count == node.Sizes.Count)
            {
                for (var i = 0; i < actual.Count; i++)
                {
                    if (actual[i] > 0f) node.SizesMut[i] = actual[i];
                }
            }
            foreach (var child in node.Children) Walk(child);
        }
        Walk(_root);
    }

    /// <summary>Applies one mutation then collapses. A mutation that cannot resolve its target returns false and the edit is a no-op.</summary>
    private EditResult Edit(Func<bool> apply)
    {
        var mutated = apply();
        var collapsed = NormalizeReporting();
        return new EditResult(mutated || collapsed);
    }

    private bool ApplyInsert(PanelId panel, InsertTarget target)
    {
        switch (target)
        {
            case InsertTarget.Tabs t:
            {
                if (PathOf(t.Node) is not { } path || NodeAt(path) is not { IsTabs: true } node)
                {
                    return false;
                }
                var ix = Math.Min(t.Index ?? node.Panels.Count, node.Panels.Count);
                node.PanelsMut.Insert(ix, panel);
                if (t.Activate)
                {
                    node.ActiveIndex = ix;
                }
                else if (ix <= node.ActiveIndex && node.Panels.Count > 1)
                {
                    node.ActiveIndex++;   // keep the displayed panel displayed
                }
                return true;
            }
            case InsertTarget.Split s:
                return InsertBeside(s.Node, panel, s.Placement, s.Size);
            default:
                return false;
        }
    }

    /// <summary>Places the panel in a new tab group beside <paramref name="node"/>; wraps the node in a new split when the parent runs the other way.</summary>
    private bool InsertBeside(NodeId nodeId, PanelId panel, Placement placement, float? size)
    {
        if (PathOf(nodeId) is not { } path)
        {
            return false;
        }
        var group = new PaneNode(NextNodeId(), new List<PanelId> { panel }, 0);
        var before = placement is Placement.Left or Placement.Top;

        if (path.Count > 0)
        {
            var parentPath = path.Take(path.Count - 1).ToList();
            var ix = path[^1];
            var parent = NodeAt(parentPath);
            if (parent.IsSplit && parent.Axis == placement.Axis())
            {
                // The new group splits the slot it landed beside; a caller-named size is exact and leaves the neighbour alone.
                float? share;
                if (size is { } named)
                {
                    share = named;
                }
                else
                {
                    share = parent.Sizes[ix] is { } slot ? slot / 2f : null;
                    parent.SizesMut[ix] = share;
                }
                var at = before ? ix : ix + 1;
                parent.ChildrenMut.Insert(at, group);
                parent.SizesMut.Insert(at, share);
                return true;
            }
        }

        // Wrap the target in a new split of the placement's axis.
        var wrapperId = NextNodeId();
        var target = NodeAt(path);
        var wrapper = before
            ? new PaneNode(wrapperId, placement.Axis(), new List<PaneNode> { group, target }, new List<float?> { size, null })
            : new PaneNode(wrapperId, placement.Axis(), new List<PaneNode> { target, group }, new List<float?> { null, size });
        ReplaceAt(path, wrapper);
        return true;
    }

    private bool DetachPanel(PanelId panel)
    {
        if (FindPanelNode(panel) is not { } id || PathOf(id) is not { } path || NodeAt(path) is not { IsTabs: true } node)
        {
            return false;
        }
        var ix = node.Panels.ToList().IndexOf(panel);
        if (ix < 0)
        {
            return false;
        }
        node.PanelsMut.RemoveAt(ix);
        if (ix < node.ActiveIndex)
        {
            node.ActiveIndex--;
        }
        return true;
    }

    // ---- paths ----

    private List<int>? PathOf(NodeId id)
    {
        bool Search(PaneNode node, List<int> path)
        {
            if (node.Id == id) return true;
            if (node.IsSplit)
            {
                for (var i = 0; i < node.Children.Count; i++)
                {
                    path.Add(i);
                    if (Search(node.Children[i], path)) return true;
                    path.RemoveAt(path.Count - 1);
                }
            }
            return false;
        }
        var p = new List<int>();
        return Search(_root, p) ? p : null;
    }

    private PaneNode NodeAt(IReadOnlyList<int> path)
    {
        var node = _root;
        foreach (var ix in path)
        {
            node = node.Children[ix];
        }
        return node;
    }

    private void ReplaceAt(IReadOnlyList<int> path, PaneNode replacement)
    {
        if (path.Count == 0)
        {
            _root = replacement;
            return;
        }
        var parent = NodeAt(path.Take(path.Count - 1).ToList());
        parent.ChildrenMut[path[^1]] = replacement;
    }

    // ---- normalize ----

    /// <summary>
    /// Collapses the tree to canonical shape: empty containers are dropped; a single-child split is replaced by its child (which inherits the slot
    /// size); a same-axis split child is spliced into its parent; active indices are clamped; the root is kept a split for <see cref="RootKind.Split"/>.
    /// Idempotent.
    /// </summary>
    public void Normalize() => NormalizeReporting();

    internal bool NormalizeReporting() => RunNormalizePasses().AnyChange;

    internal int NormalizePassCountForTest() => RunNormalizePasses().Passes;

    private (int Passes, bool AnyChange) RunNormalizePasses()
    {
        var passes = 0;
        var changed = true;
        var anyChange = false;
        while (changed && passes < MaxNormalizePasses)
        {
            changed = false;
            NormalizeNode(_root, ref changed);
            CollapseRoot(ref changed);
            anyChange |= changed;
            passes++;
        }
        return (passes, anyChange);
    }

    /// <summary>Whether the tree satisfies every structural invariant.</summary>
    public bool IsNormalized()
    {
        var ok = true;
        var rootId = _root.Id;
        _root.Walk(node =>
        {
            if (node.IsSplit)
            {
                ok &= node.Children.Count == node.Sizes.Count;
                if (node.Id != rootId) ok &= node.Children.Count > 1;   // the root may legitimately be empty or single-child
                ok &= !node.Children.Any(c => c.IsSplit && c.Axis == node.Axis);
            }
            else
            {
                ok &= node.Panels.Count == 0 || node.ActiveIndex < node.Panels.Count;
                if (node.Id != rootId) ok &= node.Panels.Count > 0;
            }
        });
        return ok;
    }

    private static void NormalizeNode(PaneNode node, ref bool changed)
    {
        if (!node.IsSplit)
        {
            var clamped = Math.Min(node.ActiveIndex, Math.Max(0, node.Panels.Count - 1));
            if (node.ActiveIndex != clamped)
            {
                node.ActiveIndex = clamped;
                changed = true;
            }
            return;
        }

        var axis = node.Axis;
        var children = node.ChildrenMut;
        var sizes = node.SizesMut;
        foreach (var child in children)
        {
            NormalizeNode(child, ref changed);
        }

        // Rule 1: drop empty children.
        for (var ix = 0; ix < children.Count;)
        {
            if (IsEmptyContainer(children[ix]))
            {
                children.RemoveAt(ix);
                sizes.RemoveAt(ix);
                changed = true;
            }
            else
            {
                ix++;
            }
        }

        // Rule 2: a single-child split child is replaced by its child, which inherits the slot size the split occupied.
        for (var ix = 0; ix < children.Count; ix++)
        {
            if (children[ix].IsSplit && children[ix].Children.Count == 1)
            {
                children[ix] = children[ix].ChildrenMut[0];
                changed = true;
            }
        }

        // Rule 3: splice same-axis nesting.
        for (var ix = 0; ix < children.Count;)
        {
            if (!(children[ix].IsSplit && children[ix].Axis == axis))
            {
                ix++;
                continue;
            }
            var inner = children[ix].ChildrenMut.ToList();
            var innerSizes = DistributeSlot(sizes[ix], children[ix].SizesMut.ToList());
            children.RemoveAt(ix);
            sizes.RemoveAt(ix);
            children.InsertRange(ix, inner);
            sizes.InsertRange(ix, innerSizes);
            ix += inner.Count;
            changed = true;
        }
    }

    /// <summary>
    /// Spreads an outer slot size across the inner sizes that replace it. Unconstrained outer: inner sizes pass through. Fixed outer and every
    /// inner size known (and total &gt; 0): scaled to fill the slot. Otherwise the slot is dropped.
    /// </summary>
    private static List<float?> DistributeSlot(float? slot, List<float?> inner)
    {
        if (slot is not { } s)
        {
            return inner;
        }
        float total = 0f;
        foreach (var size in inner)
        {
            if (size is not { } v) return inner;   // one unknown size makes the total unknown
            total += v;
        }
        if (total > 0f)
        {
            return inner.Select(size => size is { } v ? (float?)(v * (s / total)) : null).ToList();
        }
        return inner;
    }

    private static bool IsEmptyContainer(PaneNode node) => node.IsSplit ? node.Children.Count == 0 : node.Panels.Count == 0;

    /// <summary>Rule 5: a RootKind.Any tree lets a single-child split root collapse into its child.</summary>
    private void CollapseRoot(ref bool changed)
    {
        if (RootKind == RootKind.Split)
        {
            return;
        }
        if (_root.IsSplit && _root.Children.Count == 1)
        {
            _root = _root.Children[0].Clone();
            changed = true;
        }
    }

    // ---- test/builder helpers (Rust: #[cfg(test)] push_*_for_test) ----

    internal NodeId PushTabsForTest(NodeId parent, IEnumerable<PanelId> panels) => PushSizedTabsForTest(parent, panels, null);

    internal NodeId PushSizedTabsForTest(NodeId parent, IEnumerable<PanelId> panels, float? size)
    {
        var id = NextNodeId();
        var node = NodeAt(PathOf(parent) ?? throw new InvalidOperationException("parent must exist"));
        if (!node.IsSplit) throw new InvalidOperationException("parent must be a split");
        node.ChildrenMut.Add(new PaneNode(id, panels.ToList(), 0));
        node.SizesMut.Add(size);
        return id;
    }

    internal NodeId PushSplitForTest(NodeId parent, Axis axis, float? size)
    {
        var id = NextNodeId();
        var node = NodeAt(PathOf(parent) ?? throw new InvalidOperationException("parent must exist"));
        if (!node.IsSplit) throw new InvalidOperationException("parent must be a split");
        node.ChildrenMut.Add(new PaneNode(id, axis, new List<PaneNode>(), new List<float?>()));
        node.SizesMut.Add(size);
        return id;
    }

    internal NodeId SetRootSplitForTest(Axis axis)
    {
        var id = NextNodeId();
        _root = new PaneNode(id, axis, new List<PaneNode>(), new List<float?>());
        return id;
    }

    internal void SetRootAxisForTest(Axis axis)
    {
        if (_root.IsSplit) _root.Axis = axis;
    }

    internal NodeId SetRootTabsForTest(IEnumerable<PanelId> panels, int activeIndex)
    {
        var id = NextNodeId();
        _root = new PaneNode(id, panels.ToList(), activeIndex);
        return id;
    }
}
