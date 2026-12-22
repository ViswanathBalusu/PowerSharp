// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Transactions;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the identity that a new shape gets when it joins a tree (T09.29.03, FR-SHP-024, FR-SHP-026): the creation ID, which follows from the seed of the deck and the shape ID, and the user-drawn flag on layouts and
/// masters; that shapes of a file and placeholders keep what they have; and that undo takes both back with the shape.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-024")]
[Requirement("FR-SHP-026")]
public sealed class NewShapeIdentityTests
{
    private static readonly Guid s_seed = new("3c7a1d52-90be-4c86-9a31-5f2e6d7b8c90");
    private static readonly InkTrace s_trace = new(
        null,
        new InkBrush(null, ColorSpec.FromSrgb(0, 0, 0), new Length(18_000), new Length(18_000), InkTip.Ellipse, Ratio.Zero, false, false, false, true, InkEffect.None, null),
        [new InkPoint(new Length(1_000), new Length(2_000), null, null), new InkPoint(new Length(5_000), new Length(6_000), null, null)],
        null,
        null);

    private static readonly Guid s_other = new("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");

    // UUIDs version 5 (RFC 9562 section 5.5) of the seed and "shapeCreationId:2" to "shapeCreationId:6", computed outside of the library.
    private static readonly Guid[] s_expected =
    [
        new("9c00b06e-4e09-5b8a-87a7-a421861018fa"),
        new("932a02d7-48f0-5602-b21b-1125762529d6"),
        new("2853a5aa-d322-51b8-b7b1-121e4e3fb449"),
        new("ff9e688a-fba4-5aa5-8234-fedb424f3b9a"),
        new("dba0d7b7-dc21-5a4b-b1fe-826b55ee1e6f"),
    ];

    private static Guid Expected(uint id)
    {
        return s_expected[(int)id - 2];
    }

    private static AutoShape FromFile(uint id, Guid? creationId = null, bool userDrawn = false)
    {
        var shape = new AutoShape { IsFromFile = true, CreationId = creationId, IsUserDrawn = userDrawn };
        shape.SetIdFromFile(id);
        return shape;
    }

    [TestMethod]
    public void EveryFactory_GivesACreationIdThatFollowsFromTheSeedAndTheId()
    {
        var deck = new ShapeDeck();
        ShapeCollection shapes = deck.Slide.Shapes.Shapes;
        InkShape ink = shapes.AddInk([s_trace]);
        Shape[] made =
        [
            ink,
            shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 1, 1)),
            shapes.AddTextBox(Box(0, 0, 1, 1)),
            shapes.AddLine(At(0, 0), At(1, 1)),
        ];

        Assert.AreEqual("Ink 1", ink.Name);
        foreach (Shape shape in made)
        {
            Assert.AreEqual(Expected(shape.Id), shape.CreationId, shape.Name);
            Assert.IsFalse(shape.IsUserDrawn, shape.Name);
        }

        Assert.AreEqual(4, made.Select(static shape => shape.CreationId).Distinct().Count());
    }

    [TestMethod]
    public void OnLayoutsAndMasters_NewShapesAreUserDrawn()
    {
        var deck = new ShapeDeck();
        foreach (SlideBase page in new SlideBase[] { deck.Layout, deck.Master })
        {
            ShapeCollection shapes = page.Shapes.Shapes;
            Assert.IsTrue(shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 1, 1)).IsUserDrawn);
            Assert.IsTrue(shapes.AddTextBox(Box(0, 0, 1, 1)).IsUserDrawn);
            Assert.IsTrue(shapes.AddLine(At(0, 0), At(1, 1)).IsUserDrawn);
        }

        var group = new GroupShape();
        AutoShape inside = group.Shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 1, 1));
        deck.Layout.Shapes.Shapes.Add(group);
        Assert.IsTrue(group.IsUserDrawn);
        Assert.IsTrue(inside.IsUserDrawn);
        Assert.AreEqual(Expected(group.Id), group.CreationId);
        Assert.AreEqual(Expected(inside.Id), inside.CreationId);
    }

    [TestMethod]
    public void APlaceholderOfALayout_IsNotUserDrawn()
    {
        var deck = new ShapeDeck();

        AutoShape title = ShapeDeck.Add(deck.Layout, new AutoShape(), PlaceholderType.Title);

        Assert.IsFalse(title.IsUserDrawn);
        Assert.AreEqual(Expected(title.Id), title.CreationId);
    }

    [TestMethod]
    public void AShapeOfAFile_KeepsItsCreationIdAndFlag_OrStaysWithout()
    {
        var deck = new ShapeDeck();
        AutoShape with = FromFile(7, s_other, userDrawn: true);
        AutoShape without = FromFile(8);

        deck.Slide.Shapes.Shapes.Add(with);
        deck.Layout.Shapes.Shapes.Add(without);

        Assert.AreEqual(7u, with.Id);
        Assert.AreEqual(s_other, with.CreationId);
        Assert.IsTrue(with.IsUserDrawn);
        Assert.AreEqual(8u, without.Id);
        Assert.IsNull(without.CreationId);
        Assert.IsFalse(without.IsUserDrawn);
    }

    [TestMethod]
    public void AShapeThatMoves_KeepsItsCreationId_AndIsMarkedWhenItComesToALayout()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        ShapeCollection slide = deck.Slide.Shapes.Shapes;
        AutoShape file = FromFile(7);
        slide.Add(file);
        AutoShape made = slide.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 1, 1));
        Guid? creation = made.CreationId;
        _ = slide.Remove(made);
        slide.Add(made);
        Assert.AreEqual(creation, made.CreationId);
        Assert.IsFalse(made.IsUserDrawn);

        var dump = new ModelStateDump();
        string before = dump.Dump(deck.Presentation);
        using (deck.Presentation.History!.BeginChangeSet("move"))
        {
            _ = slide.Remove(made);
            _ = slide.Remove(file);
            deck.Layout.Shapes.Shapes.Add(made);
            deck.Layout.Shapes.Shapes.Add(file);
        }

        Assert.AreEqual(creation, made.CreationId);
        Assert.IsNull(file.CreationId, "The shape is not new.");
        Assert.IsTrue(made.IsUserDrawn);
        Assert.IsTrue(file.IsUserDrawn);

        _ = deck.Presentation.History.Undo();
        Assert.IsFalse(made.IsUserDrawn);
        ModelStateDump.AssertSame(before, dump.Dump(deck.Presentation));
    }

    [TestMethod]
    public void UndoAndRedo_RestoreBoth()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        var dump = new ModelStateDump();
        string before = dump.Dump(deck.Presentation);

        AutoShape shape = deck.Layout.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 1, 1));
        string after = dump.Dump(deck.Presentation);

        _ = deck.Presentation.History!.Undo();
        ModelStateDump.AssertSame(before, dump.Dump(deck.Presentation));
        _ = deck.Presentation.History.Redo();
        ModelStateDump.AssertSame(after, dump.Dump(deck.Presentation));
        Assert.AreEqual(Expected(2), shape.CreationId);
        Assert.IsTrue(shape.IsUserDrawn);
    }

    [TestMethod]
    public void TheSameDeckBuiltTwice_HasTheSameCreationIds_AlsoAfterARollback()
    {
        var first = new ShapeDeck();
        var second = new ShapeDeck();
        using (var transaction = DeckTransaction.Begin(second.Presentation))
        {
            _ = second.Slide.Shapes.Shapes.AddTextBox(Box(0, 0, 1, 1));
            transaction.Rollback();
        }

        Assert.AreEqual(
            first.Slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 1, 1)).CreationId,
            second.Slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 1, 1)).CreationId);
    }
}
