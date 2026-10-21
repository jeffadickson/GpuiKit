using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// One-to-one with the #[test] fns in dock/layout/tree.rs (2), edit.rs (13) and normalize.rs (11).
public class PaneTreeTests
{
    private static PanelId P(ulong n) => PanelId.FromU64(n);

    private static (PaneTree Tree, NodeId Tabs) TreeWithOneGroup()
    {
        var tree = new PaneTree(RootKind.Split);
        var tabs = tree.PushTabsForTest(tree.Root.Id, new[] { P(1) });
        tree.Normalize();
        return (tree, tabs);
    }

    // ---- tree.rs ----

    [Fact]
    public void AFreshSplitRootTreeHasNoPanels()
    {
        var tree = new PaneTree(RootKind.Split);
        Assert.True(tree.Root.IsSplit);
        Assert.Empty(tree.Root.Children);
        Assert.Empty(tree.Panels());
    }

    [Fact]
    public void NodeIdsAreUniqueAndResolvable()
    {
        var tree = new PaneTree(RootKind.Split);
        var tabs = tree.PushTabsForTest(tree.Root.Id, new[] { P(1) });
        Assert.NotEqual(tabs, tree.Root.Id);
        Assert.NotNull(tree.FindNode(tabs));
        Assert.Equal(tabs, tree.FindPanelNode(P(1)));
    }

    // ---- edit.rs ----

    [Fact]
    public void InsertingIntoATabGroupAppendsAndCanActivate()
    {
        var (tree, tabs) = TreeWithOneGroup();
        var result = tree.InsertPanel(P(2), new InsertTarget.Tabs(tabs, null, true));

        Assert.True(result.Changed);
        var node = tree.FindNode(tabs)!;
        Assert.Equal(new[] { P(1), P(2) }, node.Panels);
        Assert.Equal(1, node.ActiveIndex);   // the inserted panel becomes the displayed one
    }

    [Fact]
    public void ABackgroundInsertLeavesTheActivePanelAlone()
    {
        var (tree, tabs) = TreeWithOneGroup();
        var result = tree.InsertPanel(P(2), new InsertTarget.Tabs(tabs, null, false));

        Assert.True(result.Changed);
        var node = tree.FindNode(tabs)!;
        Assert.Equal(new[] { P(1), P(2) }, node.Panels);
        Assert.Equal(0, node.ActiveIndex);   // the displayed panel is left alone
    }

    [Fact]
    public void RemovingTheLastPanelCollapsesTheGroupAndReportsIt()
    {
        var (tree, tabs) = TreeWithOneGroup();
        var result = tree.RemovePanel(P(1));

        Assert.True(result.Changed);
        Assert.False(tree.ContainsPanel(P(1)));
        Assert.Null(tree.FindNode(tabs));    // its empty group collapsed
        Assert.True(tree.Root.IsSplit);
        Assert.Empty(tree.Root.Children);
    }

    [Fact]
    public void SplittingCreatesASiblingGroupOnTheRequestedSide()
    {
        var (tree, tabs) = TreeWithOneGroup();
        var result = tree.Split(tabs, P(2), Placement.Right, 240f);

        Assert.True(result.Changed);
        var root = tree.Root;
        Assert.Equal(Axis.Horizontal, root.Axis);
        Assert.Equal(2, root.Children.Count);
        Assert.Equal(240f, root.Sizes[1]);
        Assert.Equal(new[] { P(1) }, root.Children[0].Panels);
        Assert.Equal(new[] { P(2) }, root.Children[1].Panels);
    }

    [Fact]
    public void SplittingLeftPutsTheNewGroupFirst()
    {
        var (tree, tabs) = TreeWithOneGroup();
        tree.Split(tabs, P(2), Placement.Left, null);
        Assert.Equal(new[] { P(2) }, tree.Root.Children[0].Panels);
    }

    [Fact]
    public void SplittingAcrossTheParentAxisNestsANewSplit()
    {
        var (tree, tabs) = TreeWithOneGroup();
        tree.PushTabsForTest(tree.Root.Id, new[] { P(9) });
        tree.Normalize();

        tree.Split(tabs, P(2), Placement.Bottom, null);

        var root = tree.Root;
        Assert.Equal(Axis.Horizontal, root.Axis);
        var inner = root.Children[0];
        Assert.True(inner.IsSplit, "the split target is wrapped in a vertical split");
        Assert.Equal(Axis.Vertical, inner.Axis);
        Assert.Equal(2, inner.Children.Count);
        // Bottom puts the new group after the original target.
        Assert.Equal(new[] { P(1) }, inner.Children[0].Panels);
        Assert.Equal(new[] { P(2) }, inner.Children[1].Panels);
    }

    [Fact]
    public void SplittingTopAcrossTheParentAxisPutsTheNewGroupFirst()
    {
        var (tree, tabs) = TreeWithOneGroup();
        tree.PushTabsForTest(tree.Root.Id, new[] { P(9) });
        tree.Normalize();

        tree.Split(tabs, P(2), Placement.Top, null);

        var inner = tree.Root.Children[0];
        Assert.True(inner.IsSplit);
        Assert.Equal(Axis.Vertical, inner.Axis);
        Assert.Equal(2, inner.Children.Count);
        Assert.Equal(new[] { P(2) }, inner.Children[0].Panels);   // the new group lands first, above
        Assert.Equal(new[] { P(1) }, inner.Children[1].Panels);   // the original target moves second
    }

    [Fact]
    public void TheSplitTargetKeepsItsNodeIdSoItsEntitySurvives()
    {
        var (tree, tabs) = TreeWithOneGroup();
        tree.Split(tabs, P(2), Placement.Right, null);
        Assert.NotNull(tree.FindNode(tabs));
    }

    [Fact]
    public void MovingAPanelBetweenGroupsPreservesItsIdentity()
    {
        var (tree, tabs) = TreeWithOneGroup();
        Assert.True(tree.Split(tabs, P(2), Placement.Right, null).Changed);
        var other = tree.FindPanelNode(P(2))!.Value;

        var result = tree.MovePanel(P(1), new InsertTarget.Tabs(other, null, true));

        Assert.True(result.Changed);
        Assert.Equal(new[] { P(2), P(1) }, tree.Panels());   // a move is not a removal
        Assert.Null(tree.FindNode(tabs));                    // the emptied group collapses
    }

    [Fact]
    public void ANoOpEditReportsNoChange()
    {
        var (tree, tabs) = TreeWithOneGroup();
        Assert.False(tree.SetActive(tabs, 0).Changed);
    }

    [Fact]
    public void SetSizesReplacesAMatchingLengthVector()
    {
        var (tree, tabs) = TreeWithOneGroup();
        tree.Split(tabs, P(2), Placement.Right, null);
        var result = tree.SetSizes(tree.Root.Id, new float?[] { 100f, 200f });
        Assert.True(result.Changed);
        Assert.Equal(new float?[] { 100f, 200f }, tree.Root.Sizes);
    }

    [Fact]
    public void SetSizesIgnoresAMismatchedLengthVector()
    {
        var (tree, tabs) = TreeWithOneGroup();
        tree.Split(tabs, P(2), Placement.Right, null);
        var before = tree.Root.Sizes.ToArray();

        var result = tree.SetSizes(tree.Root.Id, new float?[] { 10f, 20f, 30f });   // the split has 2 children

        Assert.False(result.Changed);
        Assert.Equal(before, tree.Root.Sizes);
    }

    [Fact]
    public void EveryEditLeavesTheTreeNormalized()
    {
        var (tree, tabs) = TreeWithOneGroup();
        tree.Split(tabs, P(2), Placement.Bottom, null);
        tree.InsertPanel(P(3), new InsertTarget.Tabs(tabs, null, false));
        tree.RemovePanel(P(2));
        tree.RemovePanel(P(3));
        Assert.True(tree.IsNormalized());
    }

    // ---- normalize.rs ----

    [Fact]
    public void EmptyTabGroupsAreDropped()
    {
        var tree = new PaneTree(RootKind.Split);
        var root = tree.Root.Id;
        tree.PushTabsForTest(root, Array.Empty<PanelId>());
        tree.PushTabsForTest(root, new[] { P(1) });

        tree.Normalize();

        Assert.True(tree.Root.IsSplit);
        Assert.Single(tree.Root.Children);
        Assert.Equal(new[] { P(1) }, tree.Panels());
    }

    [Fact]
    public void ASingleChildSplitIsReplacedByItsChildKeepingTheChildId()
    {
        var tree = new PaneTree(RootKind.Any);
        var outer = tree.SetRootSplitForTest(Axis.Horizontal);
        var inner = tree.PushSplitForTest(outer, Axis.Vertical, 120f);
        var tabs = tree.PushTabsForTest(inner, new[] { P(1) });

        tree.Normalize();

        Assert.Equal(tabs, tree.Root.Id);   // child keeps its own NodeId
        Assert.Null(tree.FindNode(inner));
    }

    [Fact]
    public void ACollapsingSplitHandsItsSlotSizeToTheChild()
    {
        var tree = new PaneTree(RootKind.Split);
        var root = tree.Root.Id;
        var inner = tree.PushSplitForTest(root, Axis.Vertical, 300f);
        tree.PushTabsForTest(inner, new[] { P(1) });
        tree.PushTabsForTest(root, new[] { P(2) });

        tree.Normalize();

        Assert.Equal(300f, tree.Root.Sizes[0]);   // the child inherits the collapsed split's slot
    }

    [Fact]
    public void SameAxisNestingIsSplicedIntoTheParent()
    {
        var tree = new PaneTree(RootKind.Split);
        tree.SetRootAxisForTest(Axis.Horizontal);
        var root = tree.Root.Id;
        tree.PushTabsForTest(root, new[] { P(1) });
        var inner = tree.PushSplitForTest(root, Axis.Horizontal, null);
        tree.PushTabsForTest(inner, new[] { P(2) });
        tree.PushTabsForTest(inner, new[] { P(3) });

        tree.Normalize();

        Assert.Equal(Axis.Horizontal, tree.Root.Axis);
        Assert.Equal(3, tree.Root.Children.Count);                    // the inner split's children are spliced in
        Assert.Equal(new[] { P(1), P(2), P(3) }, tree.Panels());      // order is preserved
    }

    [Fact]
    public void ActiveIndexIsClampedToThePanelCount()
    {
        var tree = new PaneTree(RootKind.Any);
        var tabs = tree.SetRootTabsForTest(new[] { P(1), P(2) }, 9);
        tree.Normalize();
        Assert.Equal(1, tree.FindNode(tabs)!.ActiveIndex);
    }

    [Fact]
    public void ASplitRootSurvivesBeingEmptied()
    {
        var tree = new PaneTree(RootKind.Split);
        tree.PushTabsForTest(tree.Root.Id, Array.Empty<PanelId>());
        tree.Normalize();
        Assert.True(tree.Root.IsSplit);        // the center must still serialize as a StackPanel when empty
        Assert.Empty(tree.Root.Children);
    }

    [Fact]
    public void ASameAxisSpliceWithOneUnknownInnerSizePassesThemThrough()
    {
        var tree = new PaneTree(RootKind.Split);
        var root = tree.Root.Id;
        var inner = tree.PushSplitForTest(root, Axis.Horizontal, 400f);
        tree.PushSizedTabsForTest(inner, new[] { P(1) }, 100f);
        tree.PushSizedTabsForTest(inner, new[] { P(2) }, null);

        tree.Normalize();

        // an unknown inner size leaves every sibling unscaled; the 400px slot they replaced constrains nothing
        Assert.Equal(new float?[] { 100f, null }, tree.Root.Sizes);
    }

    [Fact]
    public void RemovingAMiddleContainerLeavesItsSiblingsUntouched()
    {
        var tree = new PaneTree(RootKind.Split);
        var root = tree.Root.Id;
        tree.PushSizedTabsForTest(root, new[] { P(1) }, 400f);
        tree.PushSizedTabsForTest(root, Array.Empty<PanelId>(), 800f);
        tree.PushSizedTabsForTest(root, new[] { P(3) }, 400f);

        tree.Normalize();

        Assert.Equal(2, tree.Root.Children.Count);
        Assert.Equal(new float?[] { 400f, 400f }, tree.Root.Sizes);   // the 800px the empty group held is not handed to either
    }

    [Fact]
    public void NormalizeIsIdempotent()
    {
        var tree = new PaneTree(RootKind.Split);
        var root = tree.Root.Id;
        var inner = tree.PushSplitForTest(root, Axis.Horizontal, null);
        tree.PushTabsForTest(inner, new[] { P(1) });
        tree.PushTabsForTest(inner, Array.Empty<PanelId>());
        tree.PushTabsForTest(root, new[] { P(2) });

        tree.Normalize();
        var once = tree.Clone();
        tree.Normalize();

        Assert.True(once.StructurallyEquals(tree));
    }

    [Fact]
    public void SameAxisSpliceScalesInnerSizesToFillTheOuterSlot()
    {
        var tree = new PaneTree(RootKind.Split);
        var root = tree.Root.Id;
        var inner = tree.PushSplitForTest(root, Axis.Horizontal, 400f);
        tree.PushSizedTabsForTest(inner, new[] { P(1) }, 50f);
        tree.PushSizedTabsForTest(inner, new[] { P(2) }, 150f);

        tree.Normalize();

        Assert.Equal(new float?[] { 100f, 300f }, tree.Root.Sizes);   // outer/inner ratio is 400/200 = 2x, not its reverse
        Assert.Equal(400f, tree.Root.Sizes.Sum(s => s ?? 0f));
    }

    [Fact]
    public void NormalizeConvergesWithinTwoPassesOnAnAdversarialTree()
    {
        // root(H) -> D(V) -> A(H) -> { empty, B(V) -> C(V) -> [leaf1, leaf2] }
        var tree = new PaneTree(RootKind.Any);
        var root = tree.Root.Id;
        var d = tree.PushSplitForTest(root, Axis.Vertical, null);
        var a = tree.PushSplitForTest(d, Axis.Horizontal, null);
        tree.PushTabsForTest(a, Array.Empty<PanelId>());
        var b = tree.PushSplitForTest(a, Axis.Vertical, null);
        var c = tree.PushSplitForTest(b, Axis.Vertical, null);
        tree.PushTabsForTest(c, new[] { P(1) });
        tree.PushTabsForTest(c, new[] { P(2) });

        var passes = tree.NormalizePassCountForTest();

        Assert.True(passes <= 2, $"expected the fixpoint within 2 passes, took {passes}");
        Assert.True(tree.IsNormalized());
        Assert.Equal(new[] { P(1), P(2) }, tree.Panels());   // every panel survives the collapse, in order
    }

    // ---- Extra ----

    [Fact]
    public void NodeIdsAreUniqueAcrossTrees()
    {
        var a = new PaneTree(RootKind.Split);
        var b = new PaneTree(RootKind.Split);
        Assert.NotEqual(a.Root.Id, b.Root.Id);
        Assert.Empty(a.NodeIds().Intersect(b.NodeIds()));
    }

    [Fact]
    public void SplittingNextToANeighbourHalvesItsSlotUnlessASizeIsNamed()
    {
        var tree = new PaneTree(RootKind.Split);
        var root = tree.Root.Id;
        var left = tree.PushSizedTabsForTest(root, new[] { P(1) }, 400f);
        tree.PushSizedTabsForTest(root, new[] { P(2) }, 200f);

        tree.Split(left, P(3), Placement.Right, null);
        Assert.Equal(new float?[] { 200f, 200f, 200f }, tree.Root.Sizes);   // the neighbour's 400 was halved

        var tree2 = new PaneTree(RootKind.Split);
        var l2 = tree2.PushSizedTabsForTest(tree2.Root.Id, new[] { P(1) }, 400f);
        tree2.PushSizedTabsForTest(tree2.Root.Id, new[] { P(2) }, 200f);
        tree2.Split(l2, P(3), Placement.Right, 90f);
        Assert.Equal(new float?[] { 400f, 90f, 200f }, tree2.Root.Sizes);   // a named size leaves the neighbour alone
    }

    [Fact]
    public void RemovingAPanelBeforeTheActiveOneKeepsTheSameTabActive()
    {
        var tree = new PaneTree(RootKind.Any);
        var tabs = tree.SetRootTabsForTest(new[] { P(1), P(2), P(3) }, 2);
        tree.RemovePanel(P(1));
        var node = tree.FindNode(tabs)!;
        Assert.Equal(new[] { P(2), P(3) }, node.Panels);
        Assert.Equal(1, node.ActiveIndex);
    }

    [Fact]
    public void InsertingBeforeTheActivePanelKeepsItDisplayed()
    {
        var (tree, tabs) = TreeWithOneGroup();
        tree.InsertPanel(P(2), new InsertTarget.Tabs(tabs, 0, false));
        var node = tree.FindNode(tabs)!;
        Assert.Equal(new[] { P(2), P(1) }, node.Panels);
        Assert.Equal(1, node.ActiveIndex);
    }

    [Fact]
    public void StaleTargetsAreNoOps()
    {
        var (tree, _) = TreeWithOneGroup();
        var stale = new NodeId(999_999);
        Assert.False(tree.InsertPanel(P(5), new InsertTarget.Tabs(stale)).Changed);
        Assert.False(tree.Split(stale, P(5), Placement.Right, null).Changed);
        Assert.False(tree.RemovePanel(P(404)).Changed);
        Assert.False(tree.SetActive(stale, 0).Changed);
        Assert.False(tree.SetSizes(stale, new float?[] { 1f }).Changed);
    }

    [Fact]
    public void AdoptMeasuredSizesFillsKnownSlotsAndIgnoresZeros()
    {
        var tree = new PaneTree(RootKind.Split);
        var root = tree.Root.Id;
        tree.PushSizedTabsForTest(root, new[] { P(1) }, 10f);
        tree.PushSizedTabsForTest(root, new[] { P(2) }, null);
        tree.AdoptMeasuredSizes(new Dictionary<NodeId, IReadOnlyList<float>> { [root] = new float[] { 0f, 250f } });
        Assert.Equal(new float?[] { 10f, 250f }, tree.Root.Sizes);
    }
}
