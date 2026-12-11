// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Model;

/// <summary>Tests of the model node base and owned collections (T01.04.01, IR-ARC-010, spec 01 section 6.1).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-010")]
public sealed class ModelNodeTests
{
    // ---- Detached nodes ----

    [TestMethod]
    public void NewNode_NotInserted_HasNoParentAndNoPresentation()
    {
        var node = new TestNode("a");

        Assert.IsNull(node.Parent);
        Assert.IsNull(node.Presentation);
        Assert.IsFalse(node.IsAttached);
        Assert.IsNull(node.Owner);
    }

    // ---- Attach ----

    [TestMethod]
    public void Add_ToPresentationCollection_OwnedByPresentationWithoutParent()
    {
        var presentation = new Presentation();
        var pages = new TestNodeCollection(presentation);
        var page = new TestNode("page");

        pages.Add(page);

        Assert.IsNull(page.Parent);
        Assert.AreSame(presentation, page.Presentation);
        Assert.AreSame(presentation, page.Owner);
        Assert.IsTrue(page.IsAttached);
        Assert.AreSame(presentation, pages.Owner);
    }

    [TestMethod]
    public void Add_ToNodeCollection_SetsParent()
    {
        var parent = new TestNode("parent");
        var child = new TestNode("child");

        parent.Children.Add(child);

        Assert.AreSame(parent, child.Parent);
        Assert.AreSame(parent, child.Owner);
        Assert.IsNull(child.Presentation);
        Assert.AreSame(parent, parent.Children.Owner);
    }

    [TestMethod]
    public void AddAndInsert_SeveralItems_KeepOrderAndIndices()
    {
        var parent = new TestNode("parent");
        var a = new TestNode("a");
        var b = new TestNode("b");
        var c = new TestNode("c");
        var d = new TestNode("d");

        parent.Children.Add(b);
        parent.Children.Insert(0, a);
        parent.Children.Insert(2, d);
        parent.Children.Insert(2, c);

        CollectionAssert.AreEqual(new[] { a, b, c, d }, parent.Children.ToArray());
        Assert.HasCount(4, parent.Children);
        Assert.AreSame(c, parent.Children[2]);
        Assert.AreEqual(3, parent.Children.IndexOf(d));
        Assert.IsTrue(parent.Children.Contains(a));
    }

    [TestMethod]
    public void Insert_IndexOutOfRange_ThrowsAndLeavesNodeDetached()
    {
        var parent = new TestNode("parent");
        var node = new TestNode("n");

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => parent.Children.Insert(1, node));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => parent.Children.Insert(-1, node));

        Assert.IsNull(node.Owner);
        Assert.IsEmpty(parent.Children);
    }

    [TestMethod]
    public void Add_Null_ThrowsArgumentNullException()
    {
        var parent = new TestNode("parent");

        Assert.ThrowsExactly<ArgumentNullException>(() => parent.Children.Add(null!));
    }

    // ---- Presentation propagation ----

    [TestMethod]
    public void Presentation_NestedNodes_PropagatesThroughEveryLevel()
    {
        var presentation = new Presentation();
        var pages = new TestNodeCollection(presentation);
        TestNode page = pages.Add(new TestNode("page"));
        TestNode group = page.Children.Add(new TestNode("group"));
        TestNode leaf = group.Children.Add(new TestNode("leaf"));
        var slotted = new TestNode("slotted");
        leaf.SetSlot(slotted);

        Assert.AreSame(presentation, group.Presentation);
        Assert.AreSame(presentation, leaf.Presentation);
        Assert.AreSame(presentation, slotted.Presentation);
        Assert.AreSame(leaf, slotted.Parent);
    }

    [TestMethod]
    public void Presentation_SubtreeBuiltDetachedThenInserted_AppearsOnDescendants()
    {
        var presentation = new Presentation();
        var pages = new TestNodeCollection(presentation);
        var page = new TestNode("page");
        TestNode leaf = page.Children.Add(new TestNode("group")).Children.Add(new TestNode("leaf"));
        Assert.IsNull(leaf.Presentation);

        pages.Add(page);

        Assert.AreSame(presentation, leaf.Presentation);
    }

    [TestMethod]
    public void Presentation_AncestorRemoved_DescendantsLoseItButKeepTheirParents()
    {
        var presentation = new Presentation();
        var pages = new TestNodeCollection(presentation);
        TestNode page = pages.Add(new TestNode("page"));
        TestNode group = page.Children.Add(new TestNode("group"));
        TestNode leaf = group.Children.Add(new TestNode("leaf"));

        page.Children.Remove(group);

        Assert.IsNull(group.Parent);
        Assert.IsNull(group.Presentation);
        Assert.AreSame(group, leaf.Parent);
        Assert.IsNull(leaf.Presentation);
    }

    [TestMethod]
    public void FindAncestor_NestedNode_ReturnsNearestOfTypeExcludingSelf()
    {
        var root = new TestNode("root");
        TestNode middle = root.Children.Add(new TestNode("middle"));
        TestNode leaf = middle.Children.Add(new TestNode("leaf"));

        Assert.AreSame(middle, leaf.FindAncestor<TestNode>());
        Assert.IsNull(root.FindAncestor<TestNode>());
    }

    // ---- Detach ----

    [TestMethod]
    public void Remove_Member_DetachesAndShiftsFollowingItems()
    {
        var parent = new TestNode("parent");
        TestNode a = parent.Children.Add(new TestNode("a"));
        TestNode b = parent.Children.Add(new TestNode("b"));
        TestNode c = parent.Children.Add(new TestNode("c"));

        bool removed = parent.Children.Remove(b);

        Assert.IsTrue(removed);
        Assert.IsNull(b.Parent);
        Assert.IsFalse(b.IsAttached);
        CollectionAssert.AreEqual(new[] { a, c }, parent.Children.ToArray());
        Assert.AreEqual(-1, parent.Children.IndexOf(b));
        Assert.IsFalse(parent.Children.Contains(b));
    }

    [TestMethod]
    public void Remove_NodeOwnedByAnotherCollection_ReturnsFalseAndLeavesItAttached()
    {
        var first = new TestNode("first");
        var second = new TestNode("second");
        TestNode node = first.Children.Add(new TestNode("n"));

        Assert.IsFalse(second.Children.Remove(node));
        Assert.IsFalse(second.Children.Remove(new TestNode("detached")));

        Assert.AreSame(first, node.Parent);
        Assert.AreEqual(-1, second.Children.IndexOf(node));
    }

    [TestMethod]
    public void RemoveAt_ValidIndex_ReturnsDetachedItem()
    {
        var parent = new TestNode("parent");
        TestNode a = parent.Children.Add(new TestNode("a"));
        TestNode b = parent.Children.Add(new TestNode("b"));

        TestNode removed = parent.Children.RemoveAt(0);

        Assert.AreSame(a, removed);
        Assert.IsNull(a.Parent);
        CollectionAssert.AreEqual(new[] { b }, parent.Children.ToArray());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => parent.Children.RemoveAt(1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => parent.Children.RemoveAt(-1));
    }

    [TestMethod]
    public void Clear_SeveralItems_DetachesEveryItem()
    {
        var presentation = new Presentation();
        var pages = new TestNodeCollection(presentation);
        TestNode a = pages.Add(new TestNode("a"));
        TestNode b = pages.Add(new TestNode("b"));

        pages.Clear();

        Assert.IsEmpty(pages);
        Assert.IsNull(a.Presentation);
        Assert.IsNull(b.Owner);
    }

    // ---- Move ----

    [TestMethod]
    public void Move_Forward_ItemEndsAtTargetIndexAndKeepsParent()
    {
        var parent = new TestNode("parent");
        TestNode a = parent.Children.Add(new TestNode("a"));
        TestNode b = parent.Children.Add(new TestNode("b"));
        TestNode c = parent.Children.Add(new TestNode("c"));
        TestNode d = parent.Children.Add(new TestNode("d"));

        bool moved = parent.Children.Move(0, 2);

        Assert.IsTrue(moved);
        CollectionAssert.AreEqual(new[] { b, c, a, d }, parent.Children.ToArray());
        Assert.AreSame(parent, a.Parent);
    }

    [TestMethod]
    public void Move_Backward_ItemEndsAtTargetIndex()
    {
        var parent = new TestNode("parent");
        TestNode a = parent.Children.Add(new TestNode("a"));
        TestNode b = parent.Children.Add(new TestNode("b"));
        TestNode c = parent.Children.Add(new TestNode("c"));

        parent.Children.Move(2, 0);

        CollectionAssert.AreEqual(new[] { c, a, b }, parent.Children.ToArray());
    }

    [TestMethod]
    public void Move_SameIndex_ReturnsFalseAndKeepsOrder()
    {
        var parent = new TestNode("parent");
        TestNode a = parent.Children.Add(new TestNode("a"));
        TestNode b = parent.Children.Add(new TestNode("b"));

        Assert.IsFalse(parent.Children.Move(1, 1));
        CollectionAssert.AreEqual(new[] { a, b }, parent.Children.ToArray());
    }

    [TestMethod]
    public void Move_IndexOutOfRange_Throws()
    {
        var parent = new TestNode("parent");
        parent.Children.Add(new TestNode("a"));
        parent.Children.Add(new TestNode("b"));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => parent.Children.Move(0, 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => parent.Children.Move(2, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => parent.Children.Move(-1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => parent.Children.Move(0, -1));
    }

    [TestMethod]
    public void RemoveThenInsert_AnotherParent_MovesNodeBetweenParents()
    {
        var presentation = new Presentation();
        var pages = new TestNodeCollection(presentation);
        TestNode first = pages.Add(new TestNode("first"));
        TestNode second = pages.Add(new TestNode("second"));
        TestNode node = first.Children.Add(new TestNode("n"));

        first.Children.Remove(node);
        second.Children.Insert(0, node);

        Assert.AreSame(second, node.Parent);
        Assert.AreSame(presentation, node.Presentation);
        Assert.IsEmpty(first.Children);
        Assert.AreSame(node, second.Children[0]);
    }

    // ---- Double attach and cycles ----

    [TestMethod]
    public void Add_NodeOwnedByAnotherParent_ThrowsNamingTheOwnerAndChangesNothing()
    {
        var first = new TestNode("first");
        var second = new TestNode("second");
        TestNode node = first.Children.Add(new TestNode("n"));

        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() => second.Children.Add(node));

        Assert.Contains("TestNode 'first'", ex.Message);
        Assert.Contains("TestNode 'n'", ex.Message);
        Assert.Contains("TestNode 'second'", ex.Message);
        Assert.AreSame(first, node.Parent);
        Assert.IsEmpty(second.Children);
        Assert.HasCount(1, first.Children);
    }

    [TestMethod]
    public void Insert_NodeAlreadyInSameCollection_ThrowsAndKeepsSingleEntry()
    {
        var parent = new TestNode("parent");
        TestNode node = parent.Children.Add(new TestNode("n"));

        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() => parent.Children.Insert(0, node));

        Assert.Contains("already owned by TestNode 'parent'", ex.Message);
        Assert.HasCount(1, parent.Children);
    }

    [TestMethod]
    public void Add_NodeOwnedByAnotherPresentation_ThrowsNamingThePresentation()
    {
        var source = new TestNodeCollection(new Presentation());
        var target = new TestNodeCollection(new Presentation());
        TestNode page = source.Add(new TestNode("page"));

        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() => target.Add(page));

        Assert.Contains("owned by the presentation", ex.Message);
        Assert.IsEmpty(target);
    }

    [TestMethod]
    public void Add_NodeIntoItsOwnCollection_ThrowsCycle()
    {
        var node = new TestNode("n");

        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() => node.Children.Add(node));

        Assert.Contains("cycle", ex.Message);
        Assert.IsNull(node.Owner);
    }

    [TestMethod]
    public void Add_NodeIntoDescendantCollection_ThrowsCycle()
    {
        var root = new TestNode("root");
        TestNode middle = root.Children.Add(new TestNode("middle"));
        TestNode leaf = middle.Children.Add(new TestNode("leaf"));

        Assert.ThrowsExactly<InvalidOperationException>(() => leaf.Children.Add(root));
        Assert.IsNull(root.Owner);
        Assert.IsEmpty(leaf.Children);
    }

    // ---- Single-child slots ----

    [TestMethod]
    public void SetChild_ReplaceValue_AttachesNewAndDetachesOld()
    {
        var owner = new TestNode("owner");
        var first = new TestNode("first");
        var second = new TestNode("second");

        Assert.IsTrue(owner.SetSlot(first));
        Assert.IsTrue(owner.SetSlot(second));

        Assert.AreSame(second, owner.Slot);
        Assert.AreSame(owner, second.Parent);
        Assert.IsNull(first.Parent);
    }

    [TestMethod]
    public void SetChild_SameValueOrNull_ReportsWhetherItChanged()
    {
        var owner = new TestNode("owner");
        var child = new TestNode("child");
        owner.SetSlot(child);

        Assert.IsFalse(owner.SetSlot(child));
        Assert.AreSame(owner, child.Parent);
        Assert.IsTrue(owner.SetSlot(null));
        Assert.IsNull(owner.Slot);
        Assert.IsNull(child.Parent);
        Assert.IsFalse(owner.SetSlot(null));
    }

    [TestMethod]
    public void SetChild_NodeOwnedElsewhere_ThrowsAndKeepsOldValue()
    {
        var owner = new TestNode("owner");
        var other = new TestNode("other");
        var current = new TestNode("current");
        TestNode foreign = other.Children.Add(new TestNode("foreign"));
        owner.SetSlot(current);

        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() => owner.SetSlot(foreign));

        Assert.Contains("TestNode 'other'", ex.Message);
        Assert.AreSame(current, owner.Slot);
        Assert.AreSame(owner, current.Parent);
        Assert.AreSame(other, foreign.Parent);
    }

    [TestMethod]
    public void Adopt_DetachedChild_AttachesIt()
    {
        var owner = new TestNode("owner");
        var child = new TestNode("child");

        TestNode adopted = owner.AdoptChild(child);

        Assert.AreSame(child, adopted);
        Assert.AreSame(owner, child.Parent);
        Assert.ThrowsExactly<InvalidOperationException>(() => new TestNode("x").AdoptChild(child));
        Assert.ThrowsExactly<ArgumentNullException>(() => owner.AdoptChild(null!));
    }

    // ---- Enumeration ----

    [TestMethod]
    public void GetEnumerator_AllInterfaces_YieldItemsInOrder()
    {
        var parent = new TestNode("parent");
        TestNode a = parent.Children.Add(new TestNode("a"));
        TestNode b = parent.Children.Add(new TestNode("b"));

        var viaStruct = new List<TestNode>();
        foreach (TestNode node in parent.Children)
        {
            viaStruct.Add(node);
        }

        IReadOnlyList<TestNode> readOnly = parent.Children;
        var viaNonGeneric = new List<object>();
        foreach (object node in (IEnumerable)readOnly)
        {
            viaNonGeneric.Add(node);
        }

        CollectionAssert.AreEqual(new[] { a, b }, viaStruct);
        CollectionAssert.AreEqual(new[] { a, b }, readOnly.ToList());
        CollectionAssert.AreEqual(new object[] { a, b }, viaNonGeneric);
    }

    [TestMethod]
    public void GetEnumerator_CollectionChangedDuringEnumeration_Throws()
    {
        var parent = new TestNode("parent");
        parent.Children.Add(new TestNode("a"));
        parent.Children.Add(new TestNode("b"));

        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            foreach (TestNode node in parent.Children)
            {
                parent.Children.Add(new TestNode("late"));
            }
        });
    }

    [TestMethod]
    public void Reset_AfterEnumeration_StartsAgain()
    {
        var parent = new TestNode("parent");
        TestNode a = parent.Children.Add(new TestNode("a"));
        IEnumerator<TestNode> enumerator = ((IEnumerable<TestNode>)parent.Children).GetEnumerator();

        Assert.IsTrue(enumerator.MoveNext());
        Assert.IsFalse(enumerator.MoveNext());
        enumerator.Reset();

        Assert.IsTrue(enumerator.MoveNext());
        Assert.AreSame(a, enumerator.Current);
        enumerator.Dispose();
    }

    [TestMethod]
    public void IndexOf_Null_ThrowsArgumentNullException()
    {
        var parent = new TestNode("parent");

        Assert.ThrowsExactly<ArgumentNullException>(() => parent.Children.IndexOf(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => parent.Children.Contains(null!));
    }

    // ---- Public shape (API3, API4) ----

    [TestMethod]
    public void PublicShape_BaseTypes_AreAbstractWithoutPublicConstructors()
    {
        Assert.IsTrue(typeof(ModelNode).IsAbstract);
        Assert.IsEmpty(typeof(ModelNode).GetConstructors());
        Assert.IsTrue(typeof(ModelCollection<>).IsAbstract);
        Assert.IsEmpty(typeof(ModelCollection<>).GetConstructors());
        Assert.IsTrue(typeof(IReadOnlyList<TestNode>).IsAssignableFrom(typeof(ModelCollection<TestNode>)));
        Assert.IsTrue(typeof(Presentation).IsSealed);
        Assert.IsEmpty(typeof(Presentation).GetConstructors());
    }
}
