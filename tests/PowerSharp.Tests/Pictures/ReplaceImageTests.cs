// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Pictures;

/// <summary>T14.09.03: the relative scale and replacing the image (FR-IMG-116, FR-IMG-117).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-116")]
[Requirement("FR-IMG-117")]
public sealed class ReplaceImageTests
{
    [TestMethod]
    public void SetRelativeScale_KeepsTheCornerAndScalesTheVisiblePart()
    {
        using var deck = PictureDeck.Create();
        PictureFrame frame = deck.Shapes.AddPicture(deck.Image(400, 200), PictureDeck.Box(10, 20, 100, 100), PictureFit.Stretch);
        frame.SetCrop(new CropInsets(new Ratio(25_000), Ratio.Zero, new Ratio(25_000), Ratio.Zero));

        frame.SetRelativeScale(new ScaleFactors(new Ratio(50_000), new Ratio(200_000)));

        Assert.AreEqual((10L, 20L, 100 * PictureDeck.Px, 400 * PictureDeck.Px), PictureDeck.FrameOf(frame));
        Assert.AreEqual(new ScaleFactors(new Ratio(50_000), new Ratio(200_000)), frame.RelativeScale);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.SetRelativeScale(new ScaleFactors(Ratio.Zero, Ratio.One)));
    }

    [TestMethod]
    [DataRow(ReplaceImageFit.Cover, 0, 25_000, 0, 25_000)]
    [DataRow(ReplaceImageFit.Contain, -50_000, 0, -50_000, 0)]
    [DataRow(ReplaceImageFit.Stretch, 0, 0, 0, 0)]
    [DataRow(ReplaceImageFit.KeepCrop, 10_000, 0, 0, 0)]
    public void ReplaceImage_TakesTheFrameAsAsked(ReplaceImageFit fit, int left, int top, int right, int bottom)
    {
        using var deck = PictureDeck.Create();
        PictureFrame frame = deck.Shapes.AddPicture(deck.Image(100, 100), PictureDeck.Box(5, 6, 500_000, 500_000), PictureFit.Stretch);
        frame.SetCrop(new CropInsets(new Ratio(10_000), Ratio.Zero, Ratio.Zero, Ratio.Zero));
        ImageReference tall = deck.Image(200, 400);
        long version = deck.Presentation.Version;

        frame.ReplaceImage(tall, new ReplaceImageOptions { Fit = fit });

        Assert.AreEqual(tall, frame.Image);
        Assert.AreEqual((left, top, right, bottom), PictureDeck.CropOf(frame));
        Assert.AreEqual((5L, 6L, 500_000L, 500_000L), PictureDeck.FrameOf(frame));
        Assert.AreEqual(version + 1, deck.Presentation.Version);
    }

    [TestMethod]
    public void ReplaceImage_DropsTheLinkAndRefusesAForeignImage()
    {
        using var deck = PictureDeck.Create();
        using var other = PictureDeck.Create();
        PictureFrame frame = deck.Shapes.AddPicture(deck.Image(100, 100));
        frame.SetLink(new Uri("cat.png", UriKind.Relative));

        _ = Assert.ThrowsExactly<ArgumentException>(() => frame.ReplaceImage(other.Image(7, 7)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => frame.ReplaceImage(default));
        Assert.IsNotNull(frame.Fill.Blip.Link);
        frame.ReplaceImage(deck.Image(200, 200));

        Assert.IsNull(frame.Fill.Blip.Link);
    }
}
