// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;
using static PowerSharp.Tests.Shapes.ShapeEdits;

namespace PowerSharp.Tests.Shapes;

/// <summary>Tests of <see cref="Shape.MoveTo"/> (T09.08.08, FR-SHP-012, FR-SHP-259): the place on the slide, the identity, what refers to the shape, and the refusals.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-012")]
[Requirement("FR-SHP-259")]
public sealed class ShapeMoveToTests
{
    private static ShapeCollection Root(ShapeDeck deck)
    {
        return deck.Slide.Shapes.Shapes;
    }

    // Turned, flipped and scaled by 2 and 0.5.
    private static GroupShape AddTurnedGroup(ShapeCollection shapes)
    {
        GroupShape group = AddGroup(shapes, new DeclaredGroupTransform(At(1_000_000, 500_000), Sized(4_000_000, 1_000_000), At(100, 200), Sized(2_000_000, 2_000_000), Degrees(30), true, false));
        _ = AddBox(group.Shapes, "filler", Full(100, 200, 2_000_000, 2_000_000));
        return group;
    }

    [TestMethod]
    public void ARotatedShape_GoesIntoAFlippedScaledGroupAndBack_WithoutMovingOnTheSlide()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        GroupShape group = AddTurnedGroup(Root(deck));
        AutoShape shape = AddBox(Root(deck), "s", Full(3_000_000, 2_000_000, 800_000, 400_000, degrees: 50, flipV: true));
        (double X, double Y)[] corners = Corners(shape);
        uint id = shape.Id;

        AssertOneReversibleStep(deck, () => shape.MoveTo(group.Shapes, 0), () =>
        {
            Assert.AreSame(group, shape.ParentGroup);
            Assert.AreEqual(0, shape.ZIndex);
            Assert.AreEqual(id, shape.Id);
            AssertSamePlace(corners, shape, 2, "in the group");

            // By hand: 30 - 50 = -20 degrees in a group with one flip; the flips combine; the size is divided by the scales.
            DeclaredTransform inside = shape.Transform!;
            Assert.AreEqual(Degrees(340), inside.Rotation);
            Assert.IsTrue(inside.FlipHorizontal);
            Assert.IsTrue(inside.FlipVertical);
            Assert.AreEqual(Sized(400_000, 800_000), inside.Extent);
        });

        shape.MoveTo(Root(deck), 1);

        AssertSamePlace(corners, shape, 2, "back on the slide");
        Assert.AreEqual(Degrees(50), shape.Transform!.Rotation);
        Assert.IsFalse(shape.Transform.FlipHorizontal);
        Assert.IsTrue(shape.Transform.FlipVertical);
        Assert.AreEqual(1, shape.ZIndex);
    }

    [TestMethod]
    public void AShape_KeepsItsPlace_BetweenNestedGroupsWithDifferentScales()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        GroupShape outer = AddTurnedGroup(Root(deck));
        GroupShape inner = AddGroup(outer.Shapes, new DeclaredGroupTransform(At(300_000, 400_000), Sized(900_000, 600_000), At(0, 0), Sized(300_000, 300_000), Degrees(70), false, true));
        _ = AddBox(inner.Shapes, "keep", Full(0, 0, 300_000, 300_000));
        AutoShape shape = AddBox(inner.Shapes, "s", Full(50_000, 60_000, 70_000, 110_000, degrees: 15));
        GroupShape child = AddGroup(inner.Shapes, new DeclaredGroupTransform(At(10_000, 20_000), Sized(100_000, 90_000), At(5, 6), Sized(50_000, 30_000), Degrees(20), true, true));
        AutoShape deep = AddBox(child.Shapes, "deep", Full(10_000, 5_000, 20_000, 10_000, degrees: 33, flipH: true));
        (double X, double Y)[] shapeCorners = Corners(shape);
        (double X, double Y)[] deepCorners = Corners(deep);

        shape.MoveTo(outer.Shapes, 0);
        child.MoveTo(Root(deck), 1);

        AssertSamePlace(shapeCorners, shape, 4, "into the outer group");
        AssertSamePlace(deepCorners, deep, 4, "inside a group that moved");
        Assert.AreEqual(At(5, 6), child.Transform!.ChildOffset, "A group keeps its child space.");
        Assert.AreEqual(Sized(50_000, 30_000), child.Transform.ChildExtent);
    }

    [TestMethod]
    public void WhatRefersToTheShape_StaysInTheSameTree()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        GroupShape group = AddTurnedGroup(Root(deck));
        AutoShape a = AddBox(Root(deck), "a", Full(0, 0, 100, 100));
        AutoShape b = AddBox(Root(deck), "b", Full(500, 0, 100, 100));
        Connector connector = Glue(Root(deck), a, b);
        Comment comment = CommentOn(deck, a);
        a.ClickAction = Hyperlink.ToUrl("https://example.com/");
        var listener = new Listener();
        deck.Presentation.RegisterShapeRemovalListener(listener);

        AssertOneReversibleStep(deck, () => a.MoveTo(group.Shapes, 1), () =>
        {
            Assert.AreEqual(new ConnectionEnd(a.Id, 1), connector.Start);
            Assert.AreEqual(new ConnectionEnd(b.Id, 2), connector.End);
            Assert.AreEqual(new ShapeAnchor(a.Id, null), comment.Anchor);
            Assert.IsNotNull(a.ClickAction);
        });

        Assert.IsEmpty(listener.Removed);
    }

    [TestMethod]
    public void AGroupThatIsLeftEmpty_IsRemovedWithTheGroupsAroundIt()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        GroupShape outer = AddGroup(Root(deck), new DeclaredGroupTransform(At(0, 0), Sized(100, 100), At(0, 0), Sized(100, 100), null, null, null));
        GroupShape inner = AddGroup(outer.Shapes, outer.DeclaredGroupTransform!);
        AutoShape only = AddBox(inner.Shapes, "only", new DeclaredTransform(At(10, 20), Sized(30, 40), null, null, null));

        AssertOneReversibleStep(deck, () => only.MoveTo(Root(deck), 1), () =>
        {
            Assert.AreSame(only, Root(deck).Single());
            Assert.IsNull(outer.Parent);
            Assert.AreEqual(new DeclaredTransform(At(10, 20), Sized(30, 40), null, null, null), only.Transform, "The same frame stays as it was declared.");
        });
    }

    [TestMethod]
    public void AnotherPage_GivesANewId_AndCleansUpTheOldPage()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        var second = new Slide(deck.Presentation);
        deck.Presentation.PageIds.AssignNewId(second);
        deck.Presentation.Slides.AttachLast(second);
        _ = second.Comments;
        _ = AddBox(second.Shapes.Shapes, "x", Full(0, 0, 10, 10));
        _ = AddBox(second.Shapes.Shapes, "y", Full(0, 0, 10, 10));
        AutoShape outside = AddBox(Root(deck), "outside", Full(0, 0, 10, 10));
        GroupShape group = AddTurnedGroup(Root(deck));
        AutoShape a = AddBox(group.Shapes, "a", Full(0, 0, 100, 100, degrees: 10));
        Connector within = Glue(group.Shapes, a, outside);
        Connector left = Glue(Root(deck), outside, a);
        Comment comment = CommentOn(deck, a);
        (double X, double Y)[] corners = Corners(a);

        AssertOneReversibleStep(deck, () => group.MoveTo(second.Shapes.Shapes, 1), () =>
        {
            Assert.AreSame(second.Shapes, group.Tree);
            uint[] ids = [.. second.Shapes.Descendants().Select(static shape => shape.Id)];
            CollectionAssert.AllItemsAreUnique(ids);
            CollectionAssert.AreEquivalent(new uint[] { 2, 3, 4, 5, 6, 7 }, ids, "IDs of the new tree.");
            Assert.AreEqual(new ConnectionEnd(a.Id, 1), within.Start, "Both are on the new page.");
            Assert.IsNull(within.End);
            Assert.AreEqual(new ConnectionEnd(outside.Id, 1), left.Start);
            Assert.IsNull(left.End);
            Assert.IsInstanceOfType<SlideAnchor>(comment.Anchor);
            AssertSamePlace(corners, a, 1, "on the other page");
        });

        // Not registered before, because the state that is compared has the listeners in it.
        var listener = new Listener();
        deck.Presentation.RegisterShapeRemovalListener(listener);
        group.MoveTo(Root(deck), 0);
        Assert.Contains(a, listener.Removed);
    }

    [TestMethod]
    public void TheSameCollection_OnlyChangesTheOrder()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        AutoShape a = AddBox(Root(deck), "a", Full(0, 0, 100, 100));
        AutoShape b = AddBox(Root(deck), "b", Full(0, 0, 100, 100));

        AssertOneReversibleStep(deck, () => a.MoveTo(Root(deck), 1), () => CollectionAssert.AreEqual(new Shape[] { b, a }, Root(deck).ToArray()));
        long version = deck.Presentation.Version;
        a.MoveTo(Root(deck), 1);

        Assert.AreEqual(version, deck.Presentation.Version);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => a.MoveTo(Root(deck), 2));
    }

    [TestMethod]
    public void WhatCannotMove_IsRefused_AndChangesNothing()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        GroupShape group = AddTurnedGroup(Root(deck));
        GroupShape inner = AddGroup(group.Shapes, group.DeclaredGroupTransform!);
        AutoShape title = Add(deck.Slide, new AutoShape(), PlaceholderType.Title, Full(0, 0, 10, 10));
        AutoShape a = AddBox(Root(deck), "a", Full(0, 0, 100, 100));
        AutoShape bound = AddBox(Root(deck), "bound", Full(0, 0, 100, 100));
        bound.Preserved.Add(PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), "urn:x", "e", "<e xmlns=\"urn:x\" xmlns:r=\"urn:r\" r:id=\"rId7\"/>", relationshipReferences: [new PreservedRelationshipReference("rId7", 39, 4)]));
        var second = new Slide(deck.Presentation);
        deck.Presentation.PageIds.AssignNewId(second);
        deck.Presentation.Slides.AttachLast(second);
        var foreign = new ShapeDeck();
        long version = deck.Presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentException>(() => group.MoveTo(group.Shapes, 0));
        _ = Assert.ThrowsExactly<ArgumentException>(() => group.MoveTo(inner.Shapes, 0));
        _ = Assert.ThrowsExactly<ArgumentException>(() => title.MoveTo(group.Shapes, 0));
        _ = Assert.ThrowsExactly<ArgumentException>(() => a.MoveTo(foreign.Slide.Shapes.Shapes, 0));
        _ = Assert.ThrowsExactly<ArgumentException>(() => a.MoveTo(new GroupShape().Shapes, 0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => a.MoveTo(group.Shapes, 3));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => a.MoveTo(group.Shapes, -1));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => a.MoveTo(null!, 0));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => new AutoShape().MoveTo(Root(deck), 0));
        InvalidOperationException refused = Assert.ThrowsExactly<InvalidOperationException>(() => bound.MoveTo(second.Shapes.Shapes, 0));

        Assert.Contains("rId7", refused.Message);
        Assert.AreEqual(version, deck.Presentation.Version);
        bound.MoveTo(group.Shapes, 0);
        Assert.AreSame(group, bound.ParentGroup, "On its page it can move.");
    }

    private sealed class Listener : IShapeRemovalListener
    {
        public List<Shape> Removed { get; } = [];

        public void OnShapeRemoving(ShapeTree tree, Shape shape)
        {
            Removed.Add(shape);
        }
    }
}
