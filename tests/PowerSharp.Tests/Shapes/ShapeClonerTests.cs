// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Themes;
using static PowerSharp.Tests.Shapes.ShapeDeck;
using static PowerSharp.Tests.Shapes.ShapeEdits;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the clone of a shape within a presentation (T09.08.06, FR-SHP-253, spec 09 section 6.15): IDs, connector ends, images, pages and placeholders. What a clone copies is compared kind by kind in
/// <see cref="ShapeCloneXmlTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-253")]
[Requirement("FR-SHP-024")]
[Requirement("FR-SHP-257")]
public sealed class ShapeClonerTests
{
    private static ShapeCollection Root(ShapeDeck deck)
    {
        return deck.Slide.Shapes.Shapes;
    }

    private static byte[] Png(int width)
    {
        byte[] bytes = new byte[8 + 25 + 12];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), width);
        bytes[24] = 8;
        bytes[25] = 6;
        "IEND"u8.CopyTo(bytes.AsSpan(37));
        return bytes;
    }

    private static Slide AddSlide(ShapeDeck deck)
    {
        var slide = new Slide(deck.Presentation);
        deck.Presentation.PageIds.AssignNewId(slide);
        deck.Presentation.Slides.AttachLast(slide);
        return slide;
    }

    [TestMethod]
    public void TheStyleOfAShape_IsCopiedAndIndependent()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        AutoShape source = AddBox(Root(deck), "a", Full(0, 0, 10, 10));
        source.Style = new ShapeStyleReference { Fill = new StyleMatrixReference(3, null), Line = new StyleMatrixReference(2, null) };

        AutoShape clone = Root(deck).InsertClone(1, source);

        Assert.IsNotNull(clone.Style);
        Assert.AreNotSame(source.Style, clone.Style);
        Assert.AreEqual(source.Style.Fill, clone.Style.Fill);
        Assert.AreEqual(source.Style.Line, clone.Style.Line);
        clone.Style.Fill = new StyleMatrixReference(1, null);
        Assert.AreEqual(3, source.Style.Fill.Index);
    }

    [TestMethod]
    public void AGroupWithConnectedShapesAndAPicture_IsCopiedWhole()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        AutoShape outside = AddBox(Root(deck), "outside", Full(0, 0, 10, 10));
        GroupShape group = AddGroup(Root(deck), new DeclaredGroupTransform(At(10, 20), Sized(300, 400), At(1, 2), Sized(30, 40), Degrees(30), true, null));
        group.Name = "g";
        AutoShape a = AddBox(group.Shapes, "a", Full(0, 0, 10, 10));
        AutoShape b = AddBox(group.Shapes, "b", Full(20, 20, 10, 10));
        Connector within = Glue(group.Shapes, a, b);
        Connector leaving = Glue(group.Shapes, outside, b);
        PresentationImage image = deck.Presentation.Images.Add(Png(7));
        var picture = new PictureFrame { Name = "p", Fill = new PictureFill(new Blip(image.Reference)), DeclaredTransform = Full(0, 0, 5, 5) };
        group.Shapes.Add(picture);
        Comment comment = CommentOn(deck, a);
        Guid?[] creationIds = [.. deck.Slide.Shapes.Descendants().Select(static shape => shape.CreationId)];
        GroupShape clone = null!;

        AssertOneReversibleStep(deck, () => clone = Root(deck).InsertClone(1, group, At(1000, 2000)), () =>
        {
            CollectionAssert.AreEqual(new Shape[] { outside, clone, group }, Root(deck).ToArray());

            // Depth first after the highest ID in use, 8.
            Shape[] copies = [clone, .. clone.Shapes];
            CollectionAssert.AreEqual(new uint[] { 9, 10, 11, 12, 13, 14 }, copies.Select(static shape => shape.Id).ToArray());
            CollectionAssert.AreEqual(new[] { "g", "a", "b", within.Name, leaving.Name, "p" }, copies.Select(static shape => shape.Name).ToArray());
            Assert.AreEqual(group.Transform! with { Offset = At(1000, 2000) }, clone.Transform);

            var copyOfWithin = (Connector)copies[3];
            Assert.AreEqual(new ConnectionEnd(10, 1), copyOfWithin.Start);
            Assert.AreEqual(new ConnectionEnd(11, 2), copyOfWithin.End);
            var copyOfLeaving = (Connector)copies[4];
            Assert.IsNull(copyOfLeaving.Start, "The shape outside was not copied.");
            Assert.AreEqual(new ConnectionEnd(11, 2), copyOfLeaving.End);
            Assert.AreEqual(new ConnectionEnd(a.Id, 1), within.Start, "The original stays.");
            Assert.AreEqual(new ConnectionEnd(outside.Id, 1), leaving.Start);

            Assert.AreEqual(image.Reference, ((PictureFrame)copies[5]).Fill!.Blip.Image);

            Assert.IsTrue(copies.All(static shape => shape.CreationId is not null));
            Assert.IsFalse(copies.Any(shape => creationIds.Contains(shape.CreationId)));
            Assert.AreEqual(new ShapeAnchor(a.Id, null), comment.Anchor);
        });

        // Outside the comparison of the state, because the question fills a cache.
        Assert.HasCount(1, deck.Presentation.Images, "One image, used twice.");
        Assert.HasCount(2, deck.Presentation.Images.GetUsages(image));
    }

    [TestMethod]
    public void TheClone_SharesNoStateWithTheOriginal()
    {
        var deck = new ShapeDeck();
        AutoShape original = Root(deck).AddTextBox(Box(0, 0, 100, 100), "text");

        AutoShape clone = Root(deck).InsertClone(1, original);
        clone.TextBody!.Paragraphs[0].Items.OfType<PowerSharp.RichText.Run>().Single().Properties.Bold = true;
        clone.Transform = new DeclaredTransform(At(7, 7), null, null, null, null);
        clone.Format.Fill = null;

        Assert.IsNull(original.TextBody!.Paragraphs[0].Items.OfType<PowerSharp.RichText.Run>().Single().Properties.Bold);
        Assert.AreEqual(At(0, 0), original.Transform!.Offset);
        Assert.IsNotNull(original.Format.Fill);
        Assert.IsTrue(clone.IsTextBox);
    }

    [TestMethod]
    public void ARemovedShape_CanBeCloned()
    {
        var deck = new ShapeDeck();
        AutoShape original = AddBox(Root(deck), "a", Full(1, 2, 3, 4));
        _ = Root(deck).Remove(original);

        AutoShape clone = Root(deck).InsertClone(0, original);

        Assert.AreEqual("a", clone.Name);
        Assert.AreEqual(3u, clone.Id);
        Assert.IsNull(original.Parent);
    }

    [TestMethod]
    public void OnALayout_TheCloneIsUserDrawnAndNoPlaceholder()
    {
        var deck = new ShapeDeck();
        AutoShape title = Add(deck.Layout, new AutoShape(), PlaceholderType.Title, Full(10, 20, 30, 40));

        AutoShape onSlide = Root(deck).InsertClone(0, title);
        AutoShape onLayout = deck.Layout.Shapes.Shapes.InsertClone(1, title);

        Assert.AreEqual(PlaceholderType.Title, onSlide.Placeholder!.Value.Type);
        Assert.IsNull(onLayout.Placeholder);
        Assert.IsTrue(onLayout.IsUserDrawn);
        Assert.AreEqual(Frame(10, 20, 30, 40), onLayout.GetEffectiveFrame().Value);
    }

    [TestMethod]
    public void ContentThatRefersToAPartOfItsPage_IsCopiedOnItsPage_AndElsewhereOnlyWithAMapping()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        Slide second = AddSlide(deck);
        AutoShape original = AddBox(Root(deck), "a", Full(0, 0, 10, 10));
        const string Xml = "<e xmlns=\"urn:x\" xmlns:r=\"urn:r\" r:id=\"rId7\"/>";
        original.Preserved.Add(PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), "urn:x", "e", Xml, relationshipReferences: [new PreservedRelationshipReference("rId7", Xml.IndexOf("rId7", StringComparison.Ordinal), 4)]));

        Assert.AreEqual(Xml, Root(deck).InsertClone(1, original).Preserved.Single(static p => p.LocalName == "e").Text);
        long version = deck.Presentation.Version;
        InvalidOperationException refused = Assert.ThrowsExactly<InvalidOperationException>(() => second.Shapes.Shapes.InsertClone(0, original));
        Assert.Contains("rId7", refused.Message);
        Assert.AreEqual(version, deck.Presentation.Version);

        var listener = new Listener(second);
        deck.Presentation.RegisterShapeCloneListener(listener);
        AutoShape clone = second.Shapes.Shapes.InsertClone(0, original);

        Assert.AreEqual(Xml.Replace("rId7", "rId12", StringComparison.Ordinal), clone.Preserved.Single(static p => p.LocalName == "e").Text);
        Assert.AreSame(original, listener.Nodes[0].Source);
        Assert.AreSame(clone, listener.Nodes[0].Clone);
        Assert.Contains((original.TextBody!.Paragraphs[0].EndProperties, clone.TextBody!.Paragraphs[0].EndProperties), listener.Nodes);
    }

    [TestMethod]
    public void WhatCannotBeCloned_IsRefused_AndChangesNothing()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        AutoShape shape = AddBox(Root(deck), "a", Full(0, 0, 10, 10));
        AutoShape foreign = AddBox(new ShapeDeck().Slide.Shapes.Shapes, "f", Full(0, 0, 10, 10));
        long version = deck.Presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => Root(deck).InsertClone<Shape>(0, null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Root(deck).InsertClone(2, shape));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Root(deck).InsertClone(-1, shape));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Root(deck).InsertClone(0, shape, At(long.MaxValue, 0)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Root(deck).InsertClone(0, foreign));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => new GroupShape().Shapes.InsertClone(0, shape));

        Assert.AreEqual(version, deck.Presentation.Version);
    }

    private sealed class Listener(SlideBase target) : IShapeCloneListener
    {
        public List<(ModelNode Source, ModelNode Clone)> Nodes { get; } = [];

        public string? MapRelationship(SlideBase? source, SlideBase? targetPage, string relationshipId)
        {
            return ReferenceEquals(targetPage, target) && relationshipId == "rId7" ? "rId12" : null;
        }

        public void OnNodeCloned(ModelNode source, ModelNode clone)
        {
            Nodes.Add((source, clone));
        }
    }
}
