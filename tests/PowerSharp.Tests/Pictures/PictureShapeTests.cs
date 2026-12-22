// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Pictures;

/// <summary>T14.09.02: aspect crop, crop to shape and the resets (FR-IMG-113 to FR-IMG-115).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-113")]
[Requirement("FR-IMG-114")]
[Requirement("FR-IMG-115")]
public sealed class PictureShapeTests
{
    [TestMethod]
    public void CropToAspectRatio_Narrower_KeepsTheHeightAndTheCentre()
    {
        using var deck = PictureDeck.Create();
        PictureFrame frame = deck.Shapes.AddPicture(deck.Image(400, 200), PictureDeck.Box(1_000, 2_000, 400_000, 200_000), PictureFit.Stretch);

        frame.CropToAspectRatio(1);

        Assert.AreEqual((101_000L, 2_000L, 200_000L, 200_000L), PictureDeck.FrameOf(frame));
        Assert.AreEqual((25_000, 0, 25_000, 0), PictureDeck.CropOf(frame));
    }

    [TestMethod]
    public void CropToAspectRatio_Wider_KeepsTheWidthAndTheCentre()
    {
        using var deck = PictureDeck.Create();
        PictureFrame frame = deck.Shapes.AddPicture(deck.Image(400, 200), PictureDeck.Box(0, 0, 400_000, 200_000), PictureFit.Stretch);

        frame.CropToAspectRatio(4);

        Assert.AreEqual((0L, 50_000L, 400_000L, 100_000L), PictureDeck.FrameOf(frame));
        Assert.AreEqual((0, 25_000, 0, 25_000), PictureDeck.CropOf(frame));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.CropToAspectRatio(0));
    }

    [TestMethod]
    public void CropToShape_ReplacesTheGeometryAndKeepsTheCrop()
    {
        using var deck = PictureDeck.Create();
        PictureFrame frame = deck.Shapes.AddPicture(deck.Image(400, 200), PictureDeck.Box(0, 0, 100_000, 100_000), PictureFit.Cover);

        frame.CropToShape(PresetShape.Ellipse);

        Assert.AreEqual(PresetGeometry.Create(PresetShape.Ellipse), frame.DeclaredGeometry);
        Assert.AreEqual((25_000, 0, 25_000, 0), PictureDeck.CropOf(frame));
        frame.ResetCrop();
        Assert.IsNull(frame.Fill.SourceRect);
    }

    [TestMethod]
    [DataRow(ResetSizeMode.NaturalSize, 2_000 * PictureDeck.Px, 2_000 * PictureDeck.Px)]
    [DataRow(ResetSizeMode.NaturalSizeFitToSlide, 6_858_000L, 6_858_000L)]
    [DataRow(ResetSizeMode.KeepWidth, 100_000L, 100_000L)]
    [DataRow(ResetSizeMode.KeepHeight, 300_000L, 300_000L)]
    public void ResetSize_SizesTheVisiblePart_AtTheSameCorner(ResetSizeMode mode, long width, long height)
    {
        using var deck = PictureDeck.Create();
        PictureFrame frame = deck.Shapes.AddPicture(deck.Image(4_000, 2_000), PictureDeck.Box(10, 20, 100_000, 300_000), PictureFit.Stretch);
        frame.SetCrop(new CropInsets(new Ratio(50_000), Ratio.Zero, Ratio.Zero, Ratio.Zero));

        frame.ResetSize(mode);

        Assert.AreEqual((10L, 20L, width, height), PictureDeck.FrameOf(frame));
    }
}
