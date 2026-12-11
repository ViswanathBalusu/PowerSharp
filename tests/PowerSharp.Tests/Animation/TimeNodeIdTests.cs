// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of the time node IDs and the lookup by ID (T20.04.04, FR-ANI-006, FR-ANI-008, IR-ARC-011, chapter 20 section 3.11
/// invariant 1).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-006")]
[Requirement("FR-ANI-008")]
public sealed class TimeNodeIdTests
{
    // ---- The allocator ----

    [TestMethod]
    public void Allocator_StartsAtOne_AndCountsUp()
    {
        var allocator = new TimeNodeIdAllocator();

        Assert.IsNull(allocator.Highest);
        Assert.AreEqual(1u, allocator.Allocate());
        Assert.AreEqual(2u, allocator.Allocate());
        Assert.AreEqual(3u, allocator.Allocate());
        Assert.AreEqual(3u, allocator.Highest);
        Assert.AreEqual(3, allocator.Count);
    }

    [TestMethod]
    public void Allocator_ReservedIds_KeepTheirValue_AndNewIdsStartAboveTheMaximum()
    {
        var allocator = new TimeNodeIdAllocator();

        Assert.IsTrue(allocator.TryReserve(5));
        Assert.IsTrue(allocator.TryReserve(2));
        Assert.IsTrue(allocator.TryReserve(0), "ID 0 is valid in the schema and is reserved as read.");

        Assert.IsTrue(allocator.IsUsed(5));
        Assert.IsFalse(allocator.IsUsed(3));
        Assert.AreEqual(6u, allocator.Allocate(), "Gaps below the maximum are never filled.");
        Assert.AreEqual(7u, allocator.Allocate());
    }

    [TestMethod]
    public void Allocator_ReservingAUsedId_Fails()
    {
        var allocator = new TimeNodeIdAllocator();
        uint allocated = allocator.Allocate();

        Assert.IsFalse(allocator.TryReserve(allocated));
        Assert.IsTrue(allocator.TryReserve(allocated + 10));
        Assert.IsFalse(allocator.TryReserve(allocated + 10));
        Assert.AreEqual(2, allocator.Count);
    }

    [TestMethod]
    public void Allocator_AfterTheLargestId_TakesTheLowestUnused()
    {
        var allocator = new TimeNodeIdAllocator();
        Assert.IsTrue(allocator.TryReserve(uint.MaxValue));
        Assert.IsTrue(allocator.TryReserve(1));

        Assert.AreEqual(0u, allocator.Allocate());
        Assert.AreEqual(2u, allocator.Allocate());
    }

    // ---- IDs of nodes (FR-ANI-006) ----

    [TestMethod]
    public void NewNodes_HaveNoIdUntilTheyJoinATiming()
    {
        var root = new ParallelTimeNode();
        var child = new SequenceTimeNode();

        root.Children.Add(child);

        Assert.AreEqual(0u, root.Timing.Id);
        Assert.AreEqual(0u, child.Timing.Id);
        Assert.IsFalse(root.Timing.HasId);
    }

    [TestMethod]
    public void Root_GetsIdOne_AndNodesAddedLaterGetTheNextIds()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);
        var first = new SequenceTimeNode();
        var second = new ParallelTimeNode();
        var sub = new ExclusiveTimeNode();

        root.Children.Add(first);
        root.Children.Add(second);
        first.SubNodes.Add(sub);

        Assert.AreEqual(1u, root.Timing.Id);
        Assert.AreEqual(2u, first.Timing.Id);
        Assert.AreEqual(3u, second.Timing.Id);
        Assert.AreEqual(4u, sub.Timing.Id);
    }

    [TestMethod]
    public void AddedSubtree_GetsIdsInDocumentOrder()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);
        var group = new ParallelTimeNode();
        var firstChild = new ParallelTimeNode();
        var nested = new ParallelTimeNode();
        var secondChild = new ParallelTimeNode();
        var sub = new ParallelTimeNode();
        group.Children.Add(firstChild);
        firstChild.Children.Add(nested);
        group.Children.Add(secondChild);
        group.SubNodes.Add(sub);

        root.Children.Add(group);

        Assert.AreEqual(2u, group.Timing.Id);
        Assert.AreEqual(3u, firstChild.Timing.Id);
        Assert.AreEqual(4u, nested.Timing.Id);
        Assert.AreEqual(5u, secondChild.Timing.Id);
        Assert.AreEqual(6u, sub.Timing.Id, "Sub nodes follow the children, as in p:cTn.");
    }

    [TestMethod]
    public void FileIds_AreReservedAndKept_AndNewIdsStartAboveTheMaximum()
    {
        var root = new ParallelTimeNode();
        var first = new SequenceTimeNode();
        var second = new ParallelTimeNode();
        root.Timing.SetFileId(1);
        first.Timing.SetFileId(40);
        second.Timing.SetFileId(7);
        root.Children.Add(first);
        root.Children.Add(second);
        var timing = new SlideTiming();

        timing.SetRoot(root);

        Assert.AreEqual(1u, root.Timing.Id);
        Assert.AreEqual(40u, first.Timing.Id);
        Assert.AreEqual(7u, second.Timing.Id);
        Assert.IsTrue(timing.NodeIds.IsUsed(40));
        Assert.IsTrue(timing.NodeIds.IsUsed(7));
        Assert.IsFalse(timing.NodeIds.IsUsed(8));
        var added = new ParallelTimeNode();
        root.Children.Add(added);
        Assert.AreEqual(41u, added.Timing.Id);
    }

    [TestMethod]
    public void FileIds_InsideASubtreeWithNewNodes_AreReservedBeforeNewIdsAreAllocated()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);
        var group = new ParallelTimeNode();
        var fresh = new ParallelTimeNode();
        var read = new ParallelTimeNode();
        read.Timing.SetFileId(2);
        group.Children.Add(fresh);
        group.Children.Add(read);

        root.Children.Add(group);

        Assert.AreEqual(2u, read.Timing.Id, "An ID from a file is never taken by a new node of the same subtree.");
        Assert.AreEqual(3u, group.Timing.Id);
        Assert.AreEqual(4u, fresh.Timing.Id);
    }

    [TestMethod]
    public void DuplicateFileId_IsRenumberedAboveTheMaximum_AndKeepsTheFirst()
    {
        var root = new ParallelTimeNode();
        var first = new ParallelTimeNode();
        var duplicate = new ParallelTimeNode();
        root.Timing.SetFileId(5);
        first.Timing.SetFileId(9);
        duplicate.Timing.SetFileId(9);
        root.Children.Add(first);
        root.Children.Add(duplicate);

        new SlideTiming().SetRoot(root);

        Assert.AreEqual(9u, first.Timing.Id);
        Assert.AreEqual(10u, duplicate.Timing.Id);
    }

    [TestMethod]
    public void FileId_UsedInTheTimingAlready_IsRenumbered_WhenANodeFromElsewhereJoins()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);
        var stranger = new ParallelTimeNode();
        stranger.Timing.SetFileId(1);

        root.Children.Add(stranger);

        Assert.AreEqual(2u, stranger.Timing.Id, "ID 1 belongs to the root.");
    }

    [TestMethod]
    public void SetFileId_OnANodeOfATiming_Throws()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);

        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() => root.Timing.SetFileId(99));

        StringAssert.Contains(ex.Message, "allocates the IDs");
        Assert.AreEqual(1u, root.Timing.Id);
    }

    // ---- No reuse (FR-ANI-006) ----

    [TestMethod]
    public void RemovedNodes_IdsAreNeverReused()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);
        var first = new ParallelTimeNode();
        var second = new ParallelTimeNode();
        root.Children.Add(first);
        root.Children.Add(second);
        Assert.AreEqual(3u, second.Timing.Id);

        Assert.IsTrue(root.Children.Remove(second));
        var replacement = new ParallelTimeNode();
        root.Children.Add(replacement);

        Assert.AreEqual(4u, replacement.Timing.Id, "ID 3 stays reserved after its node was removed.");
        Assert.IsTrue(timing.NodeIds.IsUsed(3));
    }

    [TestMethod]
    public void RemovedLargestNode_DoesNotLowerTheNextId()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);
        var last = new ParallelTimeNode();
        root.Children.Add(last);
        root.Children.Remove(last);

        var next = new ParallelTimeNode();
        root.Children.Add(next);

        Assert.AreEqual(3u, next.Timing.Id);
    }

    [TestMethod]
    public void ReaddedNode_KeepsItsId()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);
        var node = new ParallelTimeNode();
        root.Children.Add(node);
        uint id = node.Timing.Id;
        var other = new ParallelTimeNode();
        root.Children.Add(other);

        root.Children.Remove(node);
        root.Children.Insert(0, node);

        Assert.AreEqual(id, node.Timing.Id);
        Assert.AreEqual(3u, other.Timing.Id);
        Assert.AreSame(node, timing.FindNode(id));
        Assert.AreSame(other, timing.FindNode(3));
    }

    [TestMethod]
    public void MovedNode_KeepsItsId_WhenItMovesWithinTheTiming()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);
        var left = new ParallelTimeNode();
        var right = new ParallelTimeNode();
        var node = new ParallelTimeNode();
        root.Children.Add(left);
        root.Children.Add(right);
        left.Children.Add(node);
        uint id = node.Timing.Id;

        left.Children.Remove(node);
        right.Children.Add(node);

        Assert.AreEqual(id, node.Timing.Id);
        Assert.AreSame(node, timing.FindNode(id));
    }

    [TestMethod]
    public void ReplacedRoot_KeepsTheIdsOfTheOldTreeReserved()
    {
        var timing = new SlideTiming();
        var oldRoot = new ParallelTimeNode();
        timing.SetRoot(oldRoot);
        oldRoot.Children.Add(new ParallelTimeNode());
        var newRoot = new ParallelTimeNode();

        timing.SetRoot(newRoot);

        Assert.AreEqual(3u, newRoot.Timing.Id);
        Assert.IsNull(oldRoot.Parent);
        Assert.IsNull(timing.FindNode(1), "The old tree is no longer in the timing.");
        Assert.AreSame(newRoot, timing.FindNode(3));
    }

    // ---- Determinism ----

    [TestMethod]
    public void SameEdits_GiveTheSameIds()
    {
        string first = Build();
        string second = Build();

        Assert.AreEqual(first, second);
        Assert.AreEqual("1,2,3,4,6,7", first);

        static string Build()
        {
            var timing = new SlideTiming();
            var root = new ParallelTimeNode();
            timing.SetRoot(root);
            var a = new SequenceTimeNode();
            var b = new ParallelTimeNode();
            var c = new ParallelTimeNode();
            var d = new ExclusiveTimeNode();
            var e = new ParallelTimeNode();
            root.Children.Add(a);
            a.Children.Add(b);
            b.Children.Add(c);
            root.Children.Add(d);
            root.Children.Remove(d);
            root.Children.Add(e);
            c.SubNodes.Add(new ParallelTimeNode());
            return string.Join(",", new TimeNode[] { root, a, b, c, e }.Select(n => n.Timing.Id).Append(c.SubNodes[0].Timing.Id));
        }
    }

    // ---- Lookup (FR-ANI-008) ----

    [TestMethod]
    public void FindNode_FindsEveryNodeOfTheTree()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);
        var child = new SequenceTimeNode();
        var grandchild = new ParallelTimeNode();
        var sub = new ExclusiveTimeNode();
        root.Children.Add(child);
        child.Children.Add(grandchild);
        child.SubNodes.Add(sub);

        Assert.AreSame(root, timing.FindNode(root.Timing.Id));
        Assert.AreSame(child, timing.FindNode(child.Timing.Id));
        Assert.AreSame(grandchild, timing.FindNode(grandchild.Timing.Id));
        Assert.AreSame(sub, timing.FindNode(sub.Timing.Id));
    }

    [TestMethod]
    public void FindNode_UnknownId_ReturnsNull()
    {
        var timing = new SlideTiming();

        Assert.IsNull(timing.FindNode(1), "A timing without a root has no nodes.");
        timing.SetRoot(new ParallelTimeNode());

        Assert.IsNull(timing.FindNode(0));
        Assert.IsNull(timing.FindNode(2));
        Assert.IsNull(timing.FindNode(uint.MaxValue));
    }

    [TestMethod]
    public void FindNode_AfterRemoval_NoLongerFindsTheNode()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);
        var group = new ParallelTimeNode();
        var inner = new ParallelTimeNode();
        group.Children.Add(inner);
        root.Children.Add(group);
        Assert.AreSame(inner, timing.FindNode(inner.Timing.Id), "The first call builds the index.");

        root.Children.Remove(group);

        Assert.IsNull(timing.FindNode(group.Timing.Id));
        Assert.IsNull(timing.FindNode(inner.Timing.Id), "The whole removed subtree leaves the index.");
        Assert.AreSame(root, timing.FindNode(root.Timing.Id));
    }

    [TestMethod]
    public void FindNode_AfterAddition_FindsTheNewNode()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);
        Assert.IsNull(timing.FindNode(2));

        var added = new ParallelTimeNode();
        root.Children.Add(added);

        Assert.AreSame(added, timing.FindNode(2));
    }

    [TestMethod]
    public void FindNode_AfterAdditionToADetachedSubtree_FindsItOnceTheSubtreeJoins()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);
        var group = new ParallelTimeNode();
        var inner = new ParallelTimeNode();
        group.Children.Add(inner);
        Assert.IsNull(timing.FindNode(2));

        root.Children.Add(group);
        var late = new ParallelTimeNode();
        group.Children.Add(late);

        Assert.AreSame(group, timing.FindNode(2));
        Assert.AreSame(inner, timing.FindNode(3));
        Assert.AreSame(late, timing.FindNode(4));
    }

    [TestMethod]
    public void FindNode_AfterReorder_StillFindsEveryNode()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);
        var a = new ParallelTimeNode();
        var b = new ParallelTimeNode();
        root.Children.Add(a);
        root.Children.Add(b);
        Assert.AreSame(b, timing.FindNode(3));

        root.Children.Move(1, 0);

        Assert.AreSame(a, timing.FindNode(2));
        Assert.AreSame(b, timing.FindNode(3));
    }

    [TestMethod]
    public void FindNode_IsStableBetweenMutations()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);
        root.Children.Add(new ParallelTimeNode());

        TimeNode? first = timing.FindNode(2);
        TimeNode? second = timing.FindNode(2);

        Assert.IsNotNull(first);
        Assert.AreSame(first, second);
    }

    [TestMethod]
    public void FindNode_UsesTheFileIds()
    {
        var root = new ParallelTimeNode();
        var child = new SequenceTimeNode();
        root.Timing.SetFileId(1);
        child.Timing.SetFileId(1000);
        root.Children.Add(child);
        var timing = new SlideTiming();

        timing.SetRoot(root);

        Assert.AreSame(child, timing.FindNode(1000));
        Assert.IsNull(timing.FindNode(2));
    }

    // ---- The root slot ----

    [TestMethod]
    public void SetRoot_OfOwnedNode_ThrowsAndChangesNothing()
    {
        var timing = new SlideTiming();
        var other = new SlideTiming();
        var root = new ParallelTimeNode();
        other.SetRoot(root);

        Assert.ThrowsExactly<InvalidOperationException>(() => timing.SetRoot(root));

        Assert.IsNull(timing.RootOrNull);
        Assert.AreSame(root, other.RootOrNull);
        Assert.AreEqual(1u, root.Timing.Id);
        Assert.AreEqual(0, timing.NodeIds.Count);
    }

    [TestMethod]
    public void SetRoot_Null_EmptiesTheTiming()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);
        Assert.AreSame(root, timing.FindNode(1));

        timing.SetRoot(null);

        Assert.IsNull(timing.RootOrNull);
        Assert.IsNull(root.Parent);
        Assert.IsNull(timing.FindNode(1));
    }

    [TestMethod]
    public void NewTiming_HasNoPublicConstructor()
    {
        Assert.AreEqual(0, typeof(SlideTiming).GetConstructors().Length);
        Assert.IsTrue(typeof(SlideTiming).IsSealed);
    }
}
