// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Animation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of the time node hierarchy, the child and sub node lists and the sequence properties (T20.04.02, FR-ANI-003, FR-ANI-004,
/// FR-ANI-005, FR-ANI-007, IR-ANI-002, IR-ANI-004, chapter 20 section 3.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-003")]
[Requirement("FR-ANI-004")]
[Requirement("FR-ANI-005")]
[Requirement("FR-ANI-007")]
[Requirement("IR-ANI-002")]
[Requirement("IR-ANI-004")]
public sealed class TimeNodeTreeTests
{
    private static readonly Type[] s_containerTypes = [typeof(ParallelTimeNode), typeof(SequenceTimeNode), typeof(ExclusiveTimeNode)];

    private static readonly string[] s_previousActionNames = ["None", "SkipTimed"];

    private static readonly string[] s_nextActionNames = ["None", "Seek"];

    // Reads a list through its public contract, as a caller that only knows IReadOnlyList<TimeNode> does.
    private static IReadOnlyList<TimeNode> Upcast(IReadOnlyList<TimeNode> list)
    {
        return list;
    }

    // ---- Hierarchy ----

    [TestMethod]
    public void Containers_AreSealedTimeNodesAndModelNodes()
    {
        foreach (Type type in s_containerTypes)
        {
            Assert.IsTrue(type.IsSealed, type.Name);
            Assert.IsTrue(typeof(TimeNode).IsAssignableFrom(type), type.Name);
            Assert.IsTrue(typeof(ModelNode).IsAssignableFrom(type), type.Name);
        }

        Type[] others = [typeof(TimeNode), typeof(TimeNodeList)];
        Assert.AreEqual(1, others.Count(t => t.IsAbstract), "TimeNode is the only abstract type.");
        Assert.AreEqual(1, others.Count(t => t.IsSealed), "TimeNodeList is the only sealed one.");
    }

    [TestMethod]
    public void TimeNode_CannotBeDerivedFromOutsideTheLibrary()
    {
        ConstructorInfo[] constructors = typeof(TimeNode).GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        Assert.AreEqual(1, constructors.Length);
        Assert.IsFalse(constructors[0].IsPublic);
        Assert.IsFalse(constructors[0].IsFamily);
    }

    [TestMethod]
    public void NewContainer_IsDetachedAndEmpty()
    {
        foreach (TimeNode node in new TimeNode[] { new ParallelTimeNode(), new SequenceTimeNode(), new ExclusiveTimeNode() })
        {
            Assert.IsNull(node.Parent, node.GetType().Name);
            Assert.IsNull(node.Presentation, node.GetType().Name);
            Assert.AreEqual(0, node.Children.Count, node.GetType().Name);
            Assert.AreEqual(0, node.SubNodes.Count, node.GetType().Name);
            Assert.IsTrue(node.IsContainer, node.GetType().Name);
        }
    }

    [TestMethod]
    public void Lists_AreStablePerNode()
    {
        var node = new ParallelTimeNode();

        TimeNodeList children = node.Children;
        TimeNodeList subNodes = node.SubNodes;

        Assert.AreSame(children, node.Children);
        Assert.AreSame(subNodes, node.SubNodes);
        Assert.AreNotSame(node.Children, node.SubNodes);
        Assert.AreSame(node, node.Children.Owner);
        Assert.AreSame(node, node.SubNodes.Owner);
    }

    [TestMethod]
    public void Lists_ImplementReadOnlyListOfTimeNode()
    {
        var node = new SequenceTimeNode();
        var first = new ParallelTimeNode();
        var second = new ExclusiveTimeNode();

        node.Children.Add(first);
        node.Children.Add(second);

        IReadOnlyList<TimeNode> list = Upcast(node.Children);
        Assert.AreEqual(2, list.Count);
        Assert.AreSame(first, list[0]);
        Assert.AreSame(second, list[1]);
        CollectionAssert.AreEqual(new TimeNode[] { first, second }, list.ToArray());
        Assert.AreEqual(1, node.Children.IndexOf(second));
        Assert.IsTrue(node.Children.Contains(first));
    }

    [TestMethod]
    public void TimeNodeList_ExposesNoSettersAndNoCollectionReplacement()
    {
        Assert.IsNull(typeof(TimeNode).GetProperty("Children", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.SetMethod);
        Assert.IsNull(typeof(TimeNode).GetProperty("SubNodes", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.SetMethod);
        Assert.IsNull(typeof(TimeNodeList).GetProperty("Item")!.SetMethod);
    }

    // ---- Attach ----

    [TestMethod]
    public void Add_AttachesTheNodeToTheOwnerAndAppends()
    {
        var root = new ParallelTimeNode();
        var a = new SequenceTimeNode();
        var b = new ParallelTimeNode();

        root.Children.Add(a);
        root.Children.Add(b);

        Assert.AreSame(root, a.Parent);
        Assert.AreSame(root, b.Parent);
        Assert.AreEqual(0, root.Children.IndexOf(a));
        Assert.AreEqual(1, root.Children.IndexOf(b));
        Assert.AreEqual(0, root.SubNodes.Count);
    }

    [TestMethod]
    public void Insert_PlacesTheNodeAtThePosition()
    {
        var root = new SequenceTimeNode();
        var a = new ParallelTimeNode();
        var b = new ParallelTimeNode();
        var c = new ParallelTimeNode();
        root.Children.Add(a);
        root.Children.Add(c);

        root.Children.Insert(1, b);

        CollectionAssert.AreEqual(new TimeNode[] { a, b, c }, root.Children.ToArray());
        root.Children.Insert(0, new ExclusiveTimeNode());
        root.Children.Insert(root.Children.Count, new ExclusiveTimeNode());
        Assert.AreEqual(5, root.Children.Count);
        Assert.IsInstanceOfType<ExclusiveTimeNode>(root.Children[0]);
        Assert.IsInstanceOfType<ExclusiveTimeNode>(root.Children[4]);
    }

    [TestMethod]
    public void Insert_OutOfRange_ThrowsAndChangesNothing()
    {
        var root = new ParallelTimeNode();
        var child = new ParallelTimeNode();
        root.Children.Add(new ParallelTimeNode());

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => root.Children.Insert(-1, child));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => root.Children.Insert(2, child));
        Assert.AreEqual(1, root.Children.Count);
        Assert.IsNull(child.Parent);
    }

    [TestMethod]
    public void NullNode_IsRejected()
    {
        var root = new ParallelTimeNode();

        Assert.ThrowsExactly<ArgumentNullException>(() => root.Children.Add(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => root.Children.Insert(0, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => root.Children.Remove(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => root.SubNodes.Add(null!));
    }

    [TestMethod]
    public void SubNodes_AreASeparateListOwnedByTheSameNode()
    {
        var root = new ParallelTimeNode();
        var child = new ParallelTimeNode();
        var sub = new SequenceTimeNode();

        root.Children.Add(child);
        root.SubNodes.Add(sub);

        Assert.AreSame(root, child.Parent);
        Assert.AreSame(root, sub.Parent);
        Assert.AreEqual(1, root.Children.Count);
        Assert.AreEqual(1, root.SubNodes.Count);
        Assert.IsFalse(root.Children.Contains(sub));
        Assert.IsFalse(root.SubNodes.Contains(child));
    }

    [TestMethod]
    public void Nesting_BuildsATreeWithEveryParentLinked()
    {
        var root = new ParallelTimeNode();
        var sequence = new SequenceTimeNode();
        var click = new ParallelTimeNode();
        var effect = new ParallelTimeNode();

        root.Children.Add(sequence);
        sequence.Children.Add(click);
        click.Children.Add(effect);

        Assert.AreSame(click, effect.Parent);
        Assert.AreSame(sequence, click.Parent);
        Assert.AreSame(root, sequence.Parent);
        Assert.IsNull(root.Parent);
    }

    // ---- One-parent rule ----

    [TestMethod]
    public void Add_ToTheSameListTwice_Throws()
    {
        var root = new ParallelTimeNode();
        var child = new ParallelTimeNode();
        root.Children.Add(child);

        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() => root.Children.Add(child));

        StringAssert.Contains(ex.Message, "already");
        Assert.AreEqual(1, root.Children.Count);
        Assert.AreSame(root, child.Parent);
    }

    [TestMethod]
    public void Add_ToAnotherParent_ThrowsNamingTheOwner()
    {
        var first = new ParallelTimeNode();
        var second = new SequenceTimeNode();
        var child = new ExclusiveTimeNode();
        first.Children.Add(child);

        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() => second.Children.Add(child));

        StringAssert.Contains(ex.Message, nameof(ParallelTimeNode));
        Assert.AreEqual(0, second.Children.Count);
        Assert.AreSame(first, child.Parent);
        Assert.AreEqual(1, first.Children.Count);
    }

    [TestMethod]
    public void Add_FromTheChildListToTheSubNodeListOfTheSameParent_Throws()
    {
        var root = new ParallelTimeNode();
        var child = new ParallelTimeNode();
        root.Children.Add(child);

        Assert.ThrowsExactly<InvalidOperationException>(() => root.SubNodes.Add(child));

        Assert.AreEqual(0, root.SubNodes.Count);
        Assert.AreEqual(1, root.Children.Count);
    }

    [TestMethod]
    public void Add_TheNodeItself_Throws()
    {
        var node = new ParallelTimeNode();

        Assert.ThrowsExactly<InvalidOperationException>(() => node.Children.Add(node));
        Assert.AreEqual(0, node.Children.Count);
    }

    [TestMethod]
    public void Add_AnAncestor_ThrowsInsteadOfMakingACycle()
    {
        var root = new ParallelTimeNode();
        var middle = new SequenceTimeNode();
        var leaf = new ParallelTimeNode();
        root.Children.Add(middle);
        middle.Children.Add(leaf);

        // The root has no owner, so only the cycle check stands between it and its own descendant.
        Assert.ThrowsExactly<InvalidOperationException>(() => leaf.Children.Add(root));

        Assert.IsNull(root.Parent);
        Assert.AreEqual(0, leaf.Children.Count);
    }

    // ---- Detach ----

    [TestMethod]
    public void Remove_DetachesTheNodeAndKeepsItsSubtree()
    {
        var root = new ParallelTimeNode();
        var child = new SequenceTimeNode();
        var grandchild = new ParallelTimeNode();
        root.Children.Add(child);
        child.Children.Add(grandchild);

        bool removed = root.Children.Remove(child);

        Assert.IsTrue(removed);
        Assert.AreEqual(0, root.Children.Count);
        Assert.IsNull(child.Parent);
        Assert.AreEqual(1, child.Children.Count);
        Assert.AreSame(child, grandchild.Parent);
    }

    [TestMethod]
    public void Remove_OfANodeNotInTheList_ReturnsFalse()
    {
        var root = new ParallelTimeNode();
        var other = new ParallelTimeNode();
        var stranger = new ParallelTimeNode();
        other.Children.Add(stranger);
        root.Children.Add(new ParallelTimeNode());

        Assert.IsFalse(root.Children.Remove(stranger));
        Assert.IsFalse(root.Children.Remove(new ParallelTimeNode()));
        Assert.IsFalse(root.SubNodes.Remove(stranger));
        Assert.AreSame(other, stranger.Parent);
        Assert.AreEqual(1, root.Children.Count);
    }

    [TestMethod]
    public void Remove_FromTheWrongListOfTheSameParent_ReturnsFalse()
    {
        var root = new ParallelTimeNode();
        var child = new ParallelTimeNode();
        root.Children.Add(child);

        Assert.IsFalse(root.SubNodes.Remove(child));
        Assert.AreSame(root, child.Parent);
    }

    [TestMethod]
    public void RemovedNode_CanBeAddedToAnotherParent()
    {
        var first = new ParallelTimeNode();
        var second = new SequenceTimeNode();
        var child = new ExclusiveTimeNode();
        first.Children.Add(child);

        Assert.IsTrue(first.Children.Remove(child));
        second.Children.Add(child);

        Assert.AreSame(second, child.Parent);
        Assert.AreEqual(0, first.Children.Count);
        Assert.AreEqual(1, second.Children.Count);
    }

    // ---- Move ----

    [TestMethod]
    public void Move_ReordersAndKeepsTheOwner()
    {
        var root = new SequenceTimeNode();
        var a = new ParallelTimeNode();
        var b = new ParallelTimeNode();
        var c = new ParallelTimeNode();
        var d = new ParallelTimeNode();
        foreach (TimeNode node in new[] { a, b, c, d })
        {
            root.Children.Add(node);
        }

        root.Children.Move(0, 2);
        CollectionAssert.AreEqual(new TimeNode[] { b, c, a, d }, root.Children.ToArray());

        root.Children.Move(3, 0);
        CollectionAssert.AreEqual(new TimeNode[] { d, b, c, a }, root.Children.ToArray());

        root.Children.Move(1, 1);
        CollectionAssert.AreEqual(new TimeNode[] { d, b, c, a }, root.Children.ToArray());
        foreach (TimeNode node in root.Children)
        {
            Assert.AreSame(root, node.Parent);
        }
    }

    [TestMethod]
    public void Move_OutOfRange_Throws()
    {
        var root = new ParallelTimeNode();
        root.Children.Add(new ParallelTimeNode());
        root.Children.Add(new ParallelTimeNode());

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => root.Children.Move(-1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => root.Children.Move(0, 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => root.Children.Move(2, 0));
    }

    [TestMethod]
    public void Enumeration_WhileTheListChanges_Throws()
    {
        var root = new ParallelTimeNode();
        root.Children.Add(new ParallelTimeNode());
        root.Children.Add(new ParallelTimeNode());

        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            foreach (TimeNode node in root.Children)
            {
                root.Children.Remove(node);
            }
        });
    }

    // ---- Leaf nodes (FR-ANI-005) ----

    [TestMethod]
    public void Leaf_RejectsChildren_AndStaysEmpty()
    {
        var leaf = new LeafTimeNode();
        var child = new ParallelTimeNode();

        Assert.IsFalse(leaf.IsContainer);
        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() => leaf.Children.Add(child));

        StringAssert.Contains(ex.Message, nameof(LeafTimeNode));
        StringAssert.Contains(ex.Message, "only time containers");
        Assert.ThrowsExactly<InvalidOperationException>(() => leaf.Children.Insert(0, child));
        Assert.AreEqual(0, leaf.Children.Count);
        Assert.IsNull(child.Parent, "A rejected node stays detached and can be used elsewhere.");
        new ParallelTimeNode().Children.Add(child);
    }

    [TestMethod]
    public void Leaf_CanBeAChildOfAContainer()
    {
        var root = new ParallelTimeNode();
        var leaf = new LeafTimeNode();

        root.Children.Add(leaf);

        Assert.AreSame(root, leaf.Parent);
        Assert.AreEqual(0, leaf.Children.Count);
    }

    [TestMethod]
    public void Leaf_AcceptsSubNodes()
    {
        var leaf = new LeafTimeNode();
        var sub = new ParallelTimeNode();

        leaf.SubNodes.Add(sub);

        Assert.AreSame(leaf, sub.Parent);
        Assert.AreEqual(1, leaf.SubNodes.Count);
    }

    [TestMethod]
    public void Containers_AcceptAnyKindOfChild()
    {
        foreach (TimeNode container in new TimeNode[] { new ParallelTimeNode(), new SequenceTimeNode(), new ExclusiveTimeNode() })
        {
            container.Children.Add(new ParallelTimeNode());
            container.Children.Add(new SequenceTimeNode());
            container.Children.Add(new ExclusiveTimeNode());
            container.Children.Add(new LeafTimeNode());

            Assert.AreEqual(4, container.Children.Count, container.GetType().Name);
        }
    }

    // ---- Preserved content anchors ----

    [TestMethod]
    public void PreservedAnchors_FollowChildrenThenSubNodes()
    {
        var root = new ParallelTimeNode();
        root.Children.Add(new ParallelTimeNode());
        root.SubNodes.Add(new ParallelTimeNode());

        Assert.AreEqual(0, root.PreservedChildBase(root.Children));
        Assert.AreEqual(1, root.PreservedChildBase(root.SubNodes));

        root.Children.Add(new ParallelTimeNode());

        Assert.AreEqual(2, root.PreservedChildBase(root.SubNodes));
    }

    [TestMethod]
    public void PreservedAnchors_ShiftWhenAChildIsInsertedOrRemoved()
    {
        var root = new SequenceTimeNode();
        root.Children.Add(new ParallelTimeNode());
        root.Children.Add(new ParallelTimeNode());
        root.Preserved.Add(PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(1),
            "urn:test:x",
            "ext",
            "<x:ext xmlns:x=\"urn:test:x\"/>",
            "x"));

        root.Children.Insert(0, new ParallelTimeNode());
        Assert.AreEqual(PreservedAnchor.BeforeChild(2), root.Preserved[0].Anchor);

        root.Children.Move(0, 2);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), root.Preserved[0].Anchor);

        root.Children.Remove(root.Children[0]);
        Assert.AreEqual(PreservedAnchor.BeforeChild(0), root.Preserved[0].Anchor);
    }

    // ---- Sequence properties (FR-ANI-007) ----

    [TestMethod]
    public void Sequence_NewNode_HasNoDeclaredAttributes()
    {
        var sequence = new SequenceTimeNode();

        Assert.IsNull(sequence.Concurrent);
        Assert.IsNull(sequence.PreviousAction);
        Assert.IsNull(sequence.NextAction);
    }

    [TestMethod]
    public void Sequence_Concurrent_KeepsDeclaredDefaultAndNullRemoves()
    {
        var sequence = new SequenceTimeNode();

        sequence.Concurrent = true;
        Assert.AreEqual(true, sequence.Concurrent);

        sequence.Concurrent = false;
        Assert.AreEqual(false, sequence.Concurrent, "False is the schema default and stays declared.");

        sequence.Concurrent = null;
        Assert.IsNull(sequence.Concurrent);
    }

    [TestMethod]
    public void Sequence_PreviousAction_AcceptsTheTwoActions()
    {
        var sequence = new SequenceTimeNode();

        sequence.PreviousAction = PreviousAction.SkipTimed;
        Assert.AreEqual(PreviousAction.SkipTimed, sequence.PreviousAction);

        sequence.PreviousAction = PreviousAction.None;
        Assert.AreEqual(PreviousAction.None, sequence.PreviousAction, "None stays declared.");

        sequence.PreviousAction = null;
        Assert.IsNull(sequence.PreviousAction);
    }

    [TestMethod]
    public void Sequence_NextAction_AcceptsTheTwoActions()
    {
        var sequence = new SequenceTimeNode();

        sequence.NextAction = NextAction.Seek;
        Assert.AreEqual(NextAction.Seek, sequence.NextAction);

        sequence.NextAction = NextAction.None;
        Assert.AreEqual(NextAction.None, sequence.NextAction, "None stays declared.");

        sequence.NextAction = null;
        Assert.IsNull(sequence.NextAction);
    }

    [TestMethod]
    public void Sequence_UndefinedActions_AreRejectedAndKeepTheValue()
    {
        var sequence = new SequenceTimeNode { PreviousAction = PreviousAction.SkipTimed, NextAction = NextAction.Seek };

        Assert.AreEqual("value", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sequence.PreviousAction = (PreviousAction)7).ParamName);
        Assert.AreEqual("value", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sequence.NextAction = (NextAction)(-1)).ParamName);
        Assert.AreEqual(PreviousAction.SkipTimed, sequence.PreviousAction);
        Assert.AreEqual(NextAction.Seek, sequence.NextAction);
    }

    [TestMethod]
    public void Enums_HaveExactlyTheMembersOfTheSchema()
    {
        CollectionAssert.AreEqual(s_previousActionNames, Enum.GetNames<PreviousAction>());
        CollectionAssert.AreEqual(s_nextActionNames, Enum.GetNames<NextAction>());
    }

    /// <summary>A leaf time node standing in for the behaviors and the media node, which later tasks add.</summary>
    private sealed class LeafTimeNode : TimeNode
    {
        public LeafTimeNode()
            : base(isContainer: false)
        {
        }
    }
}
