// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Transactions;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the removal of shapes with what refers to them (T09.08.05, FR-SHP-186, FR-SHP-207, FR-SHP-255, FR-SHP-256): connectors that were glued to them, comments that were anchored to them, and the registered listeners,
/// for single shapes, groups and whole collections. Each removal is one version step and one undo step, and undo and rollback bring everything back.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-186")]
[Requirement("FR-SHP-207")]
[Requirement("FR-SHP-255")]
[Requirement("FR-SHP-256")]
public sealed class RemoveShapeTests
{
    private static ShapeCollection Root(ShapeDeck deck)
    {
        return deck.Slide.Shapes.Shapes;
    }

    private static AutoShape AddBox(ShapeCollection shapes, string name)
    {
        AutoShape shape = shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 100, 100));
        shape.Name = name;
        return shape;
    }

    private static Connector Glue(ShapeCollection shapes, Shape? start, Shape? end)
    {
        Connector connector = shapes.AddLine(At(10, 20), At(30, 5));
        connector.Start = start is null ? null : new ConnectionEnd(start.Id, 1);
        connector.End = end is null ? null : new ConnectionEnd(end.Id, 2);
        return connector;
    }

    private static Comment CommentOn(ShapeDeck deck, Shape shape)
    {
        CommentAuthor author = deck.Presentation.CommentAuthors.FindByName("Ada") ?? deck.Presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = deck.Slide.Comments.Add(author, "text", new CommentOptions { Storage = CommentStorage.Modern });
        comment.Anchor = new ShapeAnchor(shape.Id, null);
        return comment;
    }

    // Runs a removal and checks that it is one version step, one change of the given kind and one undo step, and that undo, redo and the rollback of a transaction restore the deck exactly.
    private static void AssertOneReversibleStep(ShapeDeck deck, ChangeKind kind, Action remove, Action check)
    {
        PresentationHistory history = deck.Presentation.History!;
        var dump = new ModelStateDump();
        string before = dump.Dump(deck.Presentation);
        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            remove();
            check();
            transaction.Rollback();
        }

        ModelStateDump.AssertSame(before, dump.Dump(deck.Presentation), "rolled back");
        long version = deck.Presentation.Version;
        int sets = history.ChangeSets.Count;
        var changes = new List<PresentationChange>();
        deck.Presentation.VersionStamp.Changed += changes.Add;

        remove();

        deck.Presentation.VersionStamp.Changed -= changes.Add;
        check();
        Assert.AreEqual(1, changes.Count, "One change: " + string.Join(", ", changes.Select(static change => change.Kind)));
        Assert.AreEqual(kind, changes[0].Kind);
        Assert.AreEqual(deck.Presentation.Version, changes[0].Version);
        Assert.IsGreaterThan(version, deck.Presentation.Version);
        Assert.AreEqual(sets + 1, history.ChangeSets.Count);
        string after = dump.Dump(deck.Presentation);
        _ = history.Undo();
        ModelStateDump.AssertSame(before, dump.Dump(deck.Presentation), "undone");
        _ = history.Redo();
        ModelStateDump.AssertSame(after, dump.Dump(deck.Presentation), "redone");
        check();
        _ = history.Undo();
        ModelStateDump.AssertSame(before, dump.Dump(deck.Presentation), "undone again");
    }

    [TestMethod]
    public void ARemovalThatNothingRefersTo_IsOneRemoveChange()
    {
        var deck = new ShapeDeck();
        AutoShape a = AddBox(Root(deck), "a");
        AutoShape b = AddBox(Root(deck), "b");
        long version = deck.Presentation.Version;
        var changes = new List<PresentationChange>();
        deck.Presentation.VersionStamp.Changed += changes.Add;

        Assert.IsTrue(Root(deck).Remove(b));
        Assert.IsFalse(Root(deck).Remove(b));
        Root(deck).RemoveAt(0);
        Root(deck).Clear();

        Assert.AreEqual(version + 2, deck.Presentation.Version);
        CollectionAssert.AreEqual(new[] { ChangeKind.Remove, ChangeKind.Remove }, changes.Select(static change => change.Kind).ToArray());
        Assert.AreSame(b, changes[0].Node);
        Assert.AreEqual(1, changes[0].Index);
        Assert.AreSame(deck.Slide.Shapes, changes[0].Scope);
        Assert.AreSame(a, changes[1].Node);
        Assert.IsNull(a.Parent);
        Assert.AreEqual(2u, a.Id, "A removed shape keeps its ID.");
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Root(deck).RemoveAt(0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Root(deck).RemoveAt(-1));
    }

    [TestMethod]
    public void TheConnectorsOfTheShape_GetAFreeEndAndStayWhereTheyAre()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        AutoShape a = AddBox(Root(deck), "a");
        AutoShape b = AddBox(Root(deck), "b");
        Connector both = Glue(Root(deck), a, b);
        Connector loop = Glue(Root(deck), a, a);
        Connector other = Glue(Root(deck), b, null);
        var group = new GroupShape();
        Root(deck).Add(group);
        Connector nested = Glue(group.Shapes, b, a);
        DeclaredTransform frame = both.Transform!;

        AssertOneReversibleStep(deck, ChangeKind.Remove, () => Root(deck).Remove(a), () =>
        {
            Assert.IsNull(both.Start);
            Assert.AreEqual(new ConnectionEnd(b.Id, 2), both.End);
            Assert.IsNull(loop.Start);
            Assert.IsNull(loop.End);
            Assert.AreEqual(new ConnectionEnd(b.Id, 1), other.Start);
            Assert.AreEqual(new ConnectionEnd(b.Id, 1), nested.Start);
            Assert.IsNull(nested.End);
            Assert.AreEqual(frame, both.Transform);
            Assert.AreEqual(PresetShape.Line, ((PresetGeometry)both.Geometry).Preset);
        });

        Assert.AreEqual(new ConnectionEnd(a.Id, 1), both.Start, "after undo");
    }

    [TestMethod]
    public void RemovingAGroup_FreesTheConnectorsOutsideAndKeepsThoseInside()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        AutoShape outside = AddBox(Root(deck), "outside");
        var group = new GroupShape();
        Root(deck).Add(group);
        var inner = new GroupShape();
        group.Shapes.Add(inner);
        AutoShape deep = AddBox(inner.Shapes, "deep");
        Connector within = Glue(group.Shapes, deep, deep);
        Connector between = Glue(Root(deck), outside, deep);

        AssertOneReversibleStep(deck, ChangeKind.Remove, () => Root(deck).Remove(group), () =>
        {
            Assert.AreEqual(new ConnectionEnd(outside.Id, 1), between.Start);
            Assert.IsNull(between.End);
            Assert.AreEqual(new ConnectionEnd(deep.Id, 1), within.Start);
            Assert.AreEqual(new ConnectionEnd(deep.Id, 2), within.End);
            Assert.AreSame(inner, deep.ParentGroup, "The group goes as a whole.");
        });

        _ = Root(deck).Remove(group);
        Root(deck).Add(group);
        Assert.AreEqual(new ConnectionEnd(deep.Id, 1), within.Start, "The group comes back with its connectors in place.");
    }

    [TestMethod]
    public void RemovingTheLastChild_RemovesTheEmptiedGroupsInTheSameStep()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        AutoShape first = AddBox(Root(deck), "first");
        var outer = new GroupShape();
        Root(deck).Add(outer);
        var inner = new GroupShape();
        outer.Shapes.Add(inner);
        AutoShape last = AddBox(inner.Shapes, "last");
        Connector line = Glue(Root(deck), first, last);
        Comment comment = CommentOn(deck, last);

        AssertOneReversibleStep(deck, ChangeKind.Remove, () => inner.Shapes.Remove(last), () =>
        {
            CollectionAssert.AreEqual(new Shape[] { first, line }, Root(deck).ToArray());
            Assert.IsNull(line.End);
            Assert.IsInstanceOfType<SlideAnchor>(comment.Anchor);
            Assert.IsNull(last.Parent);
            Assert.IsNull(inner.Parent);
            Assert.IsNull(outer.Parent);
        });

        AssertOneReversibleStep(deck, ChangeKind.Remove, inner.Shapes.Clear, () => Assert.IsNull(line.End));
    }

    [TestMethod]
    public void Clear_IsOneChange_WithConnectorsInOtherPlacesFreed()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        AutoShape a = AddBox(Root(deck), "a");
        Connector line = Glue(Root(deck), a, null);
        Comment comment = CommentOn(deck, a);

        AssertOneReversibleStep(deck, ChangeKind.Clear, Root(deck).Clear, () =>
        {
            Assert.AreEqual(0, Root(deck).Count);
            Assert.IsInstanceOfType<SlideAnchor>(comment.Anchor);
            Assert.AreEqual(new ConnectionEnd(a.Id, 1), line.Start, "The connector went too.");
        });
    }

    [TestMethod]
    public void TheComments_GoToTheSlideInTheSameStep()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        AutoShape a = AddBox(Root(deck), "a");
        AutoShape b = AddBox(Root(deck), "b");
        Comment[] comments = [CommentOn(deck, a), CommentOn(deck, a), CommentOn(deck, b)];

        AssertOneReversibleStep(deck, ChangeKind.Remove, () => Root(deck).Remove(a), () =>
        {
            Assert.IsInstanceOfType<SlideAnchor>(comments[0].Anchor);
            Assert.IsInstanceOfType<SlideAnchor>(comments[1].Anchor);
            Assert.AreEqual(new ShapeAnchor(b.Id, null), comments[2].Anchor);
        });
    }

    [TestMethod]
    public void Listeners_AreToldOfEveryShapeBeforeItLeaves_AndTheirChangesAreInTheSameStep()
    {
        var deck = new ShapeDeck();
        AutoShape witness = AddBox(Root(deck), "witness");
        var outer = new GroupShape { Name = "outer" };
        Root(deck).Add(outer);
        AutoShape first = AddBox(outer.Shapes, "first");
        var inner = new GroupShape { Name = "inner" };
        outer.Shapes.Add(inner);
        _ = AddBox(inner.Shapes, "deep");
        var listener = new Listener(witness);
        deck.Presentation.RegisterShapeRemovalListener(listener);
        deck.Presentation.RegisterShapeRemovalListener(listener);

        _ = outer.Shapes.Remove(first);
        Assert.AreEqual("first", string.Join(", ", listener.Names));

        listener.Names.Clear();
        inner.Shapes.RemoveAt(0);
        Assert.AreEqual("outer, inner, deep", string.Join(", ", listener.Names), "The groups that are left empty go too.");
        _ = deck.Presentation.History!.Undo();

        listener.Names.Clear();
        witness.AltText = string.Empty;
        int sets = deck.Presentation.History.ChangeSets.Count;
        _ = Root(deck).Remove(outer);
        Assert.AreEqual("outer, inner, deep", string.Join(", ", listener.Names));
        Assert.AreEqual("without outer, inner, deep", witness.AltText);
        Assert.AreEqual(sets + 1, deck.Presentation.History.ChangeSets.Count, "What the listener changes is part of the removal.");

        _ = deck.Presentation.History.Undo();
        Assert.AreEqual(string.Empty, witness.AltText);
        Assert.AreSame(deck.Slide.Shapes, outer.Tree);
        _ = deck.Presentation.History.Redo();
        Assert.AreEqual("without outer, inner, deep", witness.AltText);
        Assert.AreEqual("outer, inner, deep", string.Join(", ", listener.Names), "Undo and redo do not ask again.");
    }

    [TestMethod]
    public void InAGroupThatIsInNoTree_ConnectorsAreFreedAndNobodyIsTold()
    {
        var deck = new ShapeDeck();
        var group = new GroupShape();
        Root(deck).Add(group);
        AutoShape a = AddBox(group.Shapes, "a");
        Connector line = Glue(group.Shapes, a, null);
        var listener = new Listener(a);
        _ = Root(deck).Remove(group);
        deck.Presentation.RegisterShapeRemovalListener(listener);

        Assert.IsTrue(group.Shapes.Remove(a));
        Assert.IsNull(line.Start);
        group.Shapes.Clear();

        Assert.AreEqual(0, group.Shapes.Count, "A group in no collection may be empty.");
        Assert.AreEqual(0, listener.Names.Count);
    }

    // Writes what it was told into the alternative text of another shape, as a chapter that cleans up its references changes the model.
    private sealed class Listener(AutoShape witness) : IShapeRemovalListener
    {
        public List<string> Names { get; } = [];

        public void OnShapeRemoving(ShapeTree tree, Shape shape)
        {
            Assert.AreSame(tree, shape.Tree);
            Assert.AreSame(shape, tree.FindById(shape.Id));
            Names.Add(shape.Name);
            witness.AltText = string.IsNullOrEmpty(witness.AltText) ? "without " + shape.Name : witness.AltText + ", " + shape.Name;
        }
    }
}
