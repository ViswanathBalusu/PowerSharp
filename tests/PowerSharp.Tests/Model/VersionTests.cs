using PowerSharp.Testing;

namespace PowerSharp.Tests.Model;

/// <summary>Tests of the presentation version stamp and the change feed (T01.04.03, FR-ARC-031, spec 01 section 6.3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ARC-031")]
public sealed class VersionTests
{
    // ---- Fixtures ----

    private static (Presentation Presentation, TestNodeCollection Pages, TestNode Page) NewAttachedPage()
    {
        var presentation = new Presentation();
        var pages = new TestNodeCollection(presentation);
        TestNode page = pages.Add(new TestNode("page"));
        return (presentation, pages, page);
    }

    // ---- Start ----

    [TestMethod]
    public void Version_NewPresentation_IsZero()
    {
        var presentation = new Presentation();

        Assert.AreEqual(0L, presentation.Version);
    }

    // ---- Each mutation path increments exactly once ----

    [TestMethod]
    public void Add_ToPresentationCollection_IncrementsOnce()
    {
        var presentation = new Presentation();
        var pages = new TestNodeCollection(presentation);

        pages.Add(new TestNode("page"));

        Assert.AreEqual(1L, presentation.Version);
    }

    [TestMethod]
    public void Add_ToNestedNodeCollection_IncrementsOnce()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        long before = presentation.Version;

        page.Children.Add(new TestNode("child"));

        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void Insert_AtIndex_IncrementsOnce()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        page.Children.Add(new TestNode("a"));
        long before = presentation.Version;

        page.Children.Insert(0, new TestNode("b"));

        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void Remove_Member_IncrementsOnce()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        TestNode child = page.Children.Add(new TestNode("a"));
        long before = presentation.Version;

        bool removed = page.Children.Remove(child);

        Assert.IsTrue(removed);
        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void RemoveAt_ValidIndex_IncrementsOnce()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        page.Children.Add(new TestNode("a"));
        long before = presentation.Version;

        page.Children.RemoveAt(0);

        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void Move_ToOtherIndex_IncrementsOnce()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        page.Children.Add(new TestNode("a"));
        page.Children.Add(new TestNode("b"));
        page.Children.Add(new TestNode("c"));
        long before = presentation.Version;

        bool moved = page.Children.Move(0, 2);

        Assert.IsTrue(moved);
        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void Clear_SeveralItems_IncrementsOnceNotPerItem()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        page.Children.Add(new TestNode("a"));
        page.Children.Add(new TestNode("b"));
        page.Children.Add(new TestNode("c"));
        long before = presentation.Version;

        page.Children.Clear();

        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void SetSlot_FillReplaceAndEmpty_EachIncrementsOnce()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        long version = presentation.Version;

        page.SetSlot(new TestNode("first"));
        Assert.AreEqual(version + 1, presentation.Version);
        version = presentation.Version;

        page.SetSlot(new TestNode("second"));
        Assert.AreEqual(version + 1, presentation.Version);
        version = presentation.Version;

        page.SetSlot(null);
        Assert.AreEqual(version + 1, presentation.Version);
    }

    [TestMethod]
    public void PropertySetter_NewValue_IncrementsOnce()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        long before = presentation.Version;

        page.Value = 7;

        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void PropertySetter_OnDeeplyNestedNode_IncrementsPresentationOnce()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        TestNode leaf = page.Children.Add(new TestNode("group")).Children.Add(new TestNode("leaf"));
        long before = presentation.Version;

        leaf.Value = 3;

        Assert.AreEqual(before + 1, presentation.Version);
    }

    // ---- Reads and no-ops do not increment ----

    [TestMethod]
    public void Reads_OfTreeAndCollections_DoNotIncrement()
    {
        (Presentation presentation, TestNodeCollection pages, TestNode page) = NewAttachedPage();
        TestNode child = page.Children.Add(new TestNode("child"));
        page.SetSlot(new TestNode("slot"));
        page.Value = 1;
        long before = presentation.Version;

        _ = page.Parent;
        _ = child.Parent;
        _ = child.Presentation;
        _ = page.Value;
        _ = page.Slot;
        _ = page.Children.Count;
        _ = page.Children[0];
        _ = page.Children.IndexOf(child);
        _ = page.Children.Contains(child);
        _ = page.Children.ToArray();
        _ = pages.Count;
        _ = child.FindAncestor<TestNode>();
        _ = presentation.Version;

        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void NoOpMutations_DoNotIncrement()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        TestNode child = page.Children.Add(new TestNode("a"));
        TestNode slotted = new("slotted");
        page.SetSlot(slotted);
        page.Value = 5;
        long before = presentation.Version;

        bool removedStranger = page.Children.Remove(new TestNode("stranger"));
        bool movedSame = page.Children.Move(0, 0);
        bool slotSame = page.SetSlot(slotted);
        page.Value = 5;
        new TestNode("empty").Children.Clear();
        TestNode other = new("other");
        page.Children.Remove(other);

        Assert.IsFalse(removedStranger);
        Assert.IsFalse(movedSame);
        Assert.IsFalse(slotSame);
        Assert.AreSame(page, child.Parent);
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void Clear_EmptyCollection_DoesNotIncrement()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        long before = presentation.Version;

        page.Children.Clear();

        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void FailedMutations_ThrowAndDoNotIncrement()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        TestNode child = page.Children.Add(new TestNode("a"));
        TestNode foreign = new TestNode("foreign").Children.Add(new TestNode("owned"));
        long before = presentation.Version;

        Assert.ThrowsExactly<InvalidOperationException>(() => page.Children.Add(child));
        Assert.ThrowsExactly<InvalidOperationException>(() => page.Children.Add(foreign));
        Assert.ThrowsExactly<InvalidOperationException>(() => page.SetSlot(foreign));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => page.Children.Insert(5, new TestNode("late")));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => page.Children.RemoveAt(5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => page.Children.Move(0, 5));
        Assert.ThrowsExactly<ArgumentNullException>(() => page.Children.Add(null!));

        Assert.AreEqual(before, presentation.Version);
    }

    // ---- Detached nodes have no version ----

    [TestMethod]
    public void Mutation_OfDetachedSubtree_DoesNotIncrementAnyPresentation()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        TestNode removed = page.Children.Add(new TestNode("removed"));
        page.Children.Remove(removed);
        long before = presentation.Version;

        removed.Value = 9;
        removed.Children.Add(new TestNode("grandchild"));
        removed.SetSlot(new TestNode("slot"));

        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void Mutation_OfSubtreeBuiltBeforeInsertion_CountsOnlyTheInsertion()
    {
        var presentation = new Presentation();
        var pages = new TestNodeCollection(presentation);
        var page = new TestNode("page");
        page.Children.Add(new TestNode("a"));
        page.Children.Add(new TestNode("b"));
        page.Value = 4;
        Assert.AreEqual(0L, presentation.Version);

        pages.Add(page);

        Assert.AreEqual(1L, presentation.Version);
    }

    [TestMethod]
    public void Adopt_DuringConstruction_IsNotAMutation()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        long before = presentation.Version;

        page.AdoptChild(new TestNode("fixed"));

        Assert.AreEqual(before, presentation.Version);
    }

    // ---- Monotonic ----

    [TestMethod]
    public void Version_ManyMutations_CountsEveryOneAndOnlyGrows()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        long previous = presentation.Version;
        long expected = previous;

        for (int i = 0; i < 20; i++)
        {
            TestNode node = page.Children.Add(new TestNode("n" + i));
            node.Value = i + 1;
            page.Children.Remove(node);
            expected += 3;

            Assert.IsGreaterThan(previous, presentation.Version);
            previous = presentation.Version;
        }

        Assert.AreEqual(expected, presentation.Version);
    }

    [TestMethod]
    public void Version_TwoPresentations_AreIndependent()
    {
        (Presentation first, _, TestNode firstPage) = NewAttachedPage();
        (Presentation second, _, _) = NewAttachedPage();
        long secondBefore = second.Version;

        firstPage.Value = 1;
        firstPage.Value = 2;

        Assert.AreEqual(secondBefore, second.Version);
        Assert.AreEqual(3L, first.Version);
    }

    // ---- Change feed ----

    [TestMethod]
    public void Changed_Insert_ReportsNodeScopeIndexAndVersion()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        List<PresentationChange> changes = Observe(presentation);
        page.Children.Add(new TestNode("a"));
        TestNode b = new("b");

        page.Children.Insert(0, b);

        Assert.HasCount(2, changes);
        PresentationChange change = changes[1];
        Assert.AreEqual(ChangeKind.Insert, change.Kind);
        Assert.AreSame(b, change.Node);
        Assert.AreSame(page, change.Scope);
        Assert.AreEqual(0, change.Index);
        Assert.AreEqual(presentation.Version, change.Version);
        Assert.AreEqual(changes[0].Version + 1, change.Version);
    }

    [TestMethod]
    public void Changed_InsertIntoPresentationCollection_ScopeIsThePresentation()
    {
        var presentation = new Presentation();
        var pages = new TestNodeCollection(presentation);
        List<PresentationChange> changes = Observe(presentation);
        TestNode page = new("page");

        pages.Add(page);

        Assert.HasCount(1, changes);
        Assert.AreSame(presentation, changes[0].Scope);
        Assert.AreSame(page, changes[0].Node);
    }

    [TestMethod]
    public void Changed_Remove_ReportsDetachedNodeAndFormerIndex()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        page.Children.Add(new TestNode("a"));
        TestNode b = page.Children.Add(new TestNode("b"));
        List<PresentationChange> changes = Observe(presentation);

        page.Children.Remove(b);

        PresentationChange change = Assert.ContainsSingle(changes);
        Assert.AreEqual(ChangeKind.Remove, change.Kind);
        Assert.AreSame(b, change.Node);
        Assert.AreSame(page, change.Scope);
        Assert.AreEqual(1, change.Index);
        Assert.IsNull(b.Parent);
    }

    [TestMethod]
    public void Changed_Move_ReportsBothIndexes()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        TestNode a = page.Children.Add(new TestNode("a"));
        page.Children.Add(new TestNode("b"));
        page.Children.Add(new TestNode("c"));
        List<PresentationChange> changes = Observe(presentation);

        page.Children.Move(0, 2);

        PresentationChange change = Assert.ContainsSingle(changes);
        Assert.AreEqual(ChangeKind.Move, change.Kind);
        Assert.AreSame(a, change.Node);
        Assert.AreEqual(2, change.Index);
        Assert.AreEqual(0, change.PreviousIndex);
    }

    [TestMethod]
    public void Changed_Clear_ReportsRemovedNodesInOrderWhenObserved()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        TestNode a = page.Children.Add(new TestNode("a"));
        TestNode b = page.Children.Add(new TestNode("b"));
        List<PresentationChange> changes = Observe(presentation);

        page.Children.Clear();

        PresentationChange change = Assert.ContainsSingle(changes);
        Assert.AreEqual(ChangeKind.Clear, change.Kind);
        Assert.IsNull(change.Node);
        Assert.AreSame(page, change.Scope);
        Assert.IsNotNull(change.Removed);
        CollectionAssert.AreEqual(new[] { a, b }, change.Removed.ToArray());
        Assert.IsNull(a.Parent);
    }

    [TestMethod]
    public void Changed_SlotChanges_ReportInsertReplaceAndRemove()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        List<PresentationChange> changes = Observe(presentation);
        TestNode first = new("first");
        TestNode second = new("second");

        page.SetSlot(first);
        page.SetSlot(second);
        page.SetSlot(null);

        Assert.HasCount(3, changes);
        Assert.AreEqual(ChangeKind.Insert, changes[0].Kind);
        Assert.AreSame(first, changes[0].Node);
        Assert.AreEqual(ChangeKind.Replace, changes[1].Kind);
        Assert.AreSame(second, changes[1].Node);
        Assert.AreSame(first, changes[1].Previous);
        Assert.AreEqual(ChangeKind.Remove, changes[2].Kind);
        Assert.AreSame(second, changes[2].Node);
        Assert.IsTrue(changes.All(c => ReferenceEquals(c.Scope, page)));
    }

    [TestMethod]
    public void Changed_Property_ReportsTheNodeAsNodeAndScope()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        TestNode leaf = page.Children.Add(new TestNode("leaf"));
        List<PresentationChange> changes = Observe(presentation);

        leaf.Value = 12;

        PresentationChange change = Assert.ContainsSingle(changes);
        Assert.AreEqual(ChangeKind.Property, change.Kind);
        Assert.AreSame(leaf, change.Node);
        Assert.AreSame(leaf, change.Scope);
        Assert.AreEqual(-1, change.Index);
    }

    [TestMethod]
    public void Changed_NoOpsAndReads_RaiseNothing()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        page.Children.Add(new TestNode("a"));
        List<PresentationChange> changes = Observe(presentation);

        page.Children.Move(0, 0);
        page.Children.Remove(new TestNode("stranger"));
        page.Value = 0;
        _ = page.Children.ToArray();

        Assert.IsEmpty(changes);
    }

    [TestMethod]
    public void Changed_UnsubscribedObserver_IsNotCalledAndHasNoObserversReported()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        PresentationVersion stamp = presentation.VersionStamp;
        var calls = new List<PresentationChange>();
        void Handler(PresentationChange change)
        {
            calls.Add(change);
        }

        stamp.Changed += Handler;
        Assert.IsTrue(stamp.HasObservers);
        page.Value = 1;
        stamp.Changed -= Handler;
        page.Value = 2;

        Assert.IsFalse(stamp.HasObservers);
        Assert.HasCount(1, calls);
    }

    [TestMethod]
    public void Changed_ClearWithoutObservers_StillIncrementsOnce()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();
        page.Children.Add(new TestNode("a"));
        long before = presentation.Version;

        page.Children.Clear();

        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void Find_DetachedNodeAndNull_ReturnsNull()
    {
        Assert.IsNull(PresentationVersion.Find(new TestNode("detached")));
        Assert.IsNull(PresentationVersion.Find(null));
    }

    [TestMethod]
    public void Find_AttachedNode_ReturnsThePresentationStamp()
    {
        (Presentation presentation, _, TestNode page) = NewAttachedPage();

        Assert.AreSame(presentation.VersionStamp, PresentationVersion.Find(page));
        Assert.AreSame(presentation.VersionStamp, PresentationVersion.Find(presentation));
    }

    private static List<PresentationChange> Observe(Presentation presentation)
    {
        var changes = new List<PresentationChange>();
        presentation.VersionStamp.Changed += changes.Add;
        return changes;
    }
}
