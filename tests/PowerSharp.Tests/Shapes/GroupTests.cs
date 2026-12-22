// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;
using static PowerSharp.Tests.Shapes.ShapeEdits;

namespace PowerSharp.Tests.Shapes;

/// <summary>Tests of <see cref="ShapeTree.Group"/> (T09.09.01, FR-SHP-200, FR-SHP-201, FR-SHP-202, FR-SHP-208): the frame, the z position, the identity and each rejection.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-200")]
[Requirement("FR-SHP-201")]
[Requirement("FR-SHP-202")]
[Requirement("FR-SHP-208")]
[Requirement("IR-SHP-010")]
public sealed class GroupTests
{
    private static ShapeCollection Root(ShapeDeck deck)
    {
        return deck.Slide.Shapes.Shapes;
    }

    [TestMethod]
    public void TheGroup_IsWhereTheFrontmostMemberWas_WithTheUnionOfTheRotatedBounds()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        AutoShape a = AddBox(Root(deck), "a", Full(100, 100, 200, 100));
        AutoShape between = AddBox(Root(deck), "between", Full(0, 0, 10, 10));

        // A quarter turn about (500, 300) makes 400 x 100 cover 450..550 by 100..500.
        AutoShape b = AddBox(Root(deck), "b", Full(300, 250, 400, 100, degrees: 90));
        AutoShape front = AddBox(Root(deck), "front", Full(0, 0, 10, 10));
        Connector connector = Glue(Root(deck), a, b);
        Comment comment = CommentOn(deck, b);
        (uint A, uint B) ids = (a.Id, b.Id);
        (DeclaredTransform A, DeclaredTransform B) frames = (a.Transform!, b.Transform!);
        GroupShape group = null!;

        AssertOneReversibleStep(deck, () => group = deck.Slide.Shapes.Group([b, a]), () =>
        {
            CollectionAssert.AreEqual(new Shape[] { between, group, front, connector }, Root(deck).ToArray());
            CollectionAssert.AreEqual(new Shape[] { a, b }, group.Shapes.ToArray(), "The order is that of the slide, not of the list.");
            Assert.AreEqual(new DeclaredGroupTransform(At(100, 100), Sized(450, 400), At(100, 100), Sized(450, 400), null, null, null), group.Transform);
            Assert.AreEqual(ids, (a.Id, b.Id));
            Assert.AreEqual(frames, (a.Transform!, b.Transform!));
            Assert.AreEqual(7u, group.Id, "1 is the root and 2 to 6 are the shapes.");
            Assert.AreEqual("Group 6", group.Name);
            Assert.IsNotNull(group.CreationId);
            Assert.AreEqual(new ConnectionEnd(b.Id, 2), connector.End);
            Assert.AreEqual(new ShapeAnchor(b.Id, null), comment.Anchor);
        });
    }

    [TestMethod]
    public void ShapesInAGroup_AreGroupedInsideIt()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        GroupShape outer = AddGroup(Root(deck), new DeclaredGroupTransform(At(1000, 0), Sized(400, 400), At(0, 0), Sized(200, 100), Degrees(45), true, false));
        AutoShape a = AddBox(outer.Shapes, "a", Full(0, 0, 20, 20));
        AutoShape b = AddBox(outer.Shapes, "b", Full(80, 30, 20, 20));
        (double X, double Y)[] corners = Corners(b);

        AssertOneReversibleStep(deck, () => deck.Slide.Shapes.Group([a, b]), () =>
        {
            var inner = (GroupShape)outer.Shapes.Single();
            Assert.AreEqual(At(0, 0), inner.Transform!.Offset);
            Assert.AreEqual(Sized(100, 50), inner.Transform.Extent);
            AssertSamePlace(corners, b, 1e-6, "b");
            Assert.AreSame(outer, inner.ParentGroup, "The outer group is not removed though all its shapes left it.");
        });
    }

    [TestMethod]
    public void TwoLinesInOneRow_GiveAGroupWithoutHeight()
    {
        var deck = new ShapeDeck();
        Connector a = Root(deck).AddLine(At(0, 50), At(100, 50));
        Connector b = Root(deck).AddLine(At(200, 50), At(300, 50));

        GroupShape group = deck.Slide.Shapes.Group([a, b]);

        Assert.AreEqual(new DeclaredGroupTransform(At(0, 50), Sized(300, 0), At(0, 50), Sized(300, 0), null, null, null), group.Transform);
    }

    [TestMethod]
    public void TheName_ComesFromTheNamingOptions()
    {
        var deck = new ShapeDeck();
        deck.Presentation.ShapeNaming = new ShapeNamingOptions { Group = "Gruppe" };
        AutoShape a = AddBox(Root(deck), "a", Full(0, 0, 10, 10));
        AutoShape b = AddBox(Root(deck), "b", Full(0, 0, 10, 10));

        Assert.AreEqual("Gruppe 3", deck.Slide.Shapes.Group([a, b]).Name);
        Assert.AreNotEqual(ShapeNamingOptions.Default, deck.Presentation.ShapeNaming);
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new ShapeNamingOptions { Group = " " });
    }

    [TestMethod]
    public void WhatCannotBeGrouped_IsRefused_AndChangesNothing()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        AutoShape a = AddBox(Root(deck), "a", Full(0, 0, 10, 10));
        AutoShape b = AddBox(Root(deck), "b", Full(0, 0, 10, 10));
        GroupShape group = AddGroup(Root(deck), new DeclaredGroupTransform(At(0, 0), Sized(10, 10), At(0, 0), Sized(10, 10), null, null, null));
        AutoShape inside = AddBox(group.Shapes, "inside", Full(0, 0, 10, 10));
        AutoShape title = Add(deck.Slide, new AutoShape(), PlaceholderType.Title, Full(0, 0, 10, 10));
        AutoShape elsewhere = AddBox(deck.Layout.Shapes.Shapes, "elsewhere", Full(0, 0, 10, 10));
        long version = deck.Presentation.Version;

        AssertRefused("placeholder", a, title);
        AssertRefused("different parents", a, inside);
        AssertRefused("different parents", inside, group);
        AssertRefused("not in", a, elsewhere);
        AssertRefused("not in", a, new AutoShape());
        AssertRefused("twice", a, a);
        AssertRefused("two or more", a);
        AssertRefused("two or more");
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => deck.Slide.Shapes.Group(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => deck.Slide.Shapes.Group([a, null!]));

        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.HasCount(4, Root(deck));
        Assert.IsNotNull(b.Parent);

        void AssertRefused(string reason, params Shape[] shapes)
        {
            ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => deck.Slide.Shapes.Group(shapes));
            Assert.Contains(reason, exception.Message);
        }
    }
}
