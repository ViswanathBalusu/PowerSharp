// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Pictures;

/// <summary>T14.09.05: inserting into empty placeholders (FR-IMG-119), as PowerPoint 16.0 build 20625 writes it apart from the ID and name, which the requirement keeps.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-119")]
public sealed class PlaceholderInsertionTests
{
    [TestMethod]
    public void InsertPicture_IntoAPicturePlaceholder_KeepsItsIdentityAndCrops()
    {
        using var deck = PictureDeck.Create();
        AutoShape holder = deck.Placeholder(PlaceholderType.Picture, PictureDeck.Box(100, 200, 600_000, 500_000));
        uint id = holder.Id;
        int index = holder.ZIndex;
        long version = deck.Presentation.Version;

        PictureFrame frame = deck.Shapes.InsertPicture(holder, deck.Image(400, 200));

        Assert.AreEqual(version + 1, deck.Presentation.Version);
        Assert.AreEqual(id, frame.Id);
        Assert.AreEqual("Holder 5", frame.Name);
        Assert.AreEqual(index, frame.ZIndex);
        Assert.AreEqual(new Placeholder(PlaceholderType.Picture, 1), frame.Placeholder);
        Assert.IsNull(frame.Transform);
        Assert.IsNull(frame.DeclaredGeometry);
        Assert.AreEqual((100L, 200L, 600_000L, 500_000L), PictureDeck.FrameOf(frame));
        Assert.AreEqual((20_000, 0, 20_000, 0), PictureDeck.CropOf(frame));
        Assert.AreEqual(new PictureLocks(NoGrouping: true, NoChangeAspect: true), frame.Locks);
        Assert.HasCount(1, deck.Shapes);
    }

    // Measured: the srcRect that PowerPoint 16.0 build 20625 writes into the placeholder of its "Picture with Caption" layout.
    [TestMethod]
    [DataRow(400, 200, 18_339, 0)]
    [DataRow(200, 400, 0, 30_260)]
    public void InsertPicture_CropsAsPowerPointDoes(int width, int height, int sides, int ends)
    {
        using var deck = PictureDeck.Create();
        AutoShape holder = deck.Placeholder(PlaceholderType.Picture, PictureDeck.Box(5_183_188, 987_425, 6_172_200, 4_873_625));

        PictureFrame frame = deck.Shapes.InsertPicture(holder, deck.Image(width, height));

        Assert.AreEqual((sides, ends, sides, ends), PictureDeck.CropOf(frame));
    }

    [TestMethod]
    [DataRow(PlaceholderType.Object)]
    [DataRow(PlaceholderType.Body)]
    public void InsertPicture_IntoAContentPlaceholder_ContainsTheImage(PlaceholderType type)
    {
        using var deck = PictureDeck.Create();
        AutoShape holder = deck.Placeholder(type, PictureDeck.Box(100, 200, 600_000, 500_000));

        PictureFrame frame = deck.Shapes.InsertPicture(holder, deck.Image(400, 200));

        Assert.AreEqual((100L, 100_200L, 600_000L, 300_000L), PictureDeck.FrameOf(frame));
        Assert.IsNull(frame.Fill.SourceRect);
    }

    [TestMethod]
    public void InsertPicture_RefusesAFilledPlaceholderAndOtherShapes()
    {
        using var deck = PictureDeck.Create();
        AutoShape holder = deck.Placeholder(PlaceholderType.Picture, PictureDeck.Box(0, 0, 10, 10));
        _ = holder.EnsureTextBody().Paragraphs[0].AppendRun("text");
        ImageReference image = deck.Image(4, 4);
        long version = deck.Presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentException>(() => deck.Shapes.InsertPicture(holder, image));
        _ = Assert.ThrowsExactly<ArgumentException>(() => deck.Shapes.InsertPicture(new AutoShape(), image));
        Assert.AreEqual(version, deck.Presentation.Version);
    }
}
