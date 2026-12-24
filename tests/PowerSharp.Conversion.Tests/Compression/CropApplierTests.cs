// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Conversion.Tests.Compression;

/// <summary>What every use crops away goes, and what is seen stays the same (T34.04.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CropApplierTests
{
    [TestMethod]
    [Requirement("FR-LOW-063")]
    public void OneUse_LeavesItsRegion_WithTheSamePixels()
    {
        using Presentation deck = CompressionDecks.Create();
        RgbaImage source = CompressionDecks.Noise(400, 200);
        PictureFrame frame = CompressionDecks.Add(
            deck.Slides[0], deck.Images.Add(TestPng.Write(source)), CompressionDecks.Inches(0, 0, 2, 2), CompressionDecks.Crop(25, 10, 25, 40));

        ImageCompressionItem item = Assert.ContainsSingle(PresentationCompressor.CompressImages(deck).Images);

        Assert.AreEqual((200, 100, true, false), (item.PixelWidthAfter, item.PixelHeightAfter, item.IsCropped, item.IsDownsampled));
        Assert.IsNull(frame.Fill.SourceRect);
        RgbaImage now = TestPng.Read(Assert.ContainsSingle(deck.Images).ReadAllBytes().Span);
        CollectionAssert.AreEqual(source.Crop(100, 20, 200, 100).Pixels, now.Pixels);
    }

    [TestMethod]
    [Requirement("FR-LOW-063")]
    public void SeveralUses_LeaveTheUnion_AndEachSeesTheSameRegion()
    {
        using Presentation deck = CompressionDecks.Create();
        PresentationImage image = deck.Images.Add(CompressionDecks.Png(1000, 1000));
        RelativeRect[] crops = [CompressionDecks.Crop(10, 20, 50, 50), CompressionDecks.Crop(33.3, 33.3, 20, 12.5), CompressionDecks.Crop(40, 40, 20.07, 20)];
        PictureFrame[] frames = [.. crops.Select(crop => CompressionDecks.Add(deck.Slides[0], image, CompressionDecks.Inches(0, 0, 9, 9), crop))];
        (double, double, double, double)[] before = [.. frames.Select(frame => Seen(frame, 1000, 1000, 0, 0))];

        ImageCompressionItem item = Assert.ContainsSingle(PresentationCompressor.CompressImages(deck, new ImageCompressionOptions(TargetDpi: 1200)).Images);

        Assert.AreEqual((700, 675), (item.PixelWidthAfter, item.PixelHeightAfter));
        for (int i = 0; i < frames.Length; i++)
        {
            (double left, double top, double right, double bottom) = Seen(frames[i], 700, 675, 100, 200);
            Assert.AreEqual(before[i].Item1, left, 0.02);
            Assert.AreEqual(before[i].Item2, top, 0.02);
            Assert.AreEqual(before[i].Item3, right, 0.02);
            Assert.AreEqual(before[i].Item4, bottom, 0.02);
        }
    }

    [TestMethod]
    [Requirement("FR-LOW-063")]
    public void UseWithoutACrop_KeepsTheWholeImage()
    {
        using Presentation deck = CompressionDecks.Create();
        PresentationImage image = deck.Images.Add(CompressionDecks.Png(400, 400));
        _ = CompressionDecks.Add(deck.Slides[0], image, CompressionDecks.Inches(0, 0, 9, 9), CompressionDecks.Crop(50, 0, 0, 0));
        _ = CompressionDecks.Add(deck.Slides[0], image, CompressionDecks.Inches(0, 0, 9, 9));

        Assert.IsEmpty(PresentationCompressor.CompressImages(deck).Images);
        Assert.AreSame(image, Assert.ContainsSingle(deck.Images));
    }

    [TestMethod]
    [Requirement("FR-LOW-063")]
    public void CropAndResolution_GoTogether()
    {
        using Presentation deck = CompressionDecks.Create();
        PictureFrame frame = CompressionDecks.Add(
            deck.Slides[0], deck.Images.Add(CompressionDecks.Png(800, 800)), CompressionDecks.Inches(0, 0, 1, 1), CompressionDecks.Crop(0, 0, 50, 50));

        ImageCompressionItem item = Assert.ContainsSingle(PresentationCompressor.CompressImages(deck, new ImageCompressionOptions(TargetDpi: 100)).Images);

        Assert.AreEqual((100, 100, true, true), (item.PixelWidthAfter, item.PixelHeightAfter, item.IsCropped, item.IsDownsampled));
        Assert.IsNull(frame.Fill.SourceRect);
    }

    [TestMethod]
    [Requirement("FR-LOW-063")]
    public void Crops_StayWhenAskedOrLocked()
    {
        using Presentation deck = CompressionDecks.Create();
        PictureFrame frame = CompressionDecks.Add(
            deck.Slides[0], deck.Images.Add(CompressionDecks.Png(400, 400)), CompressionDecks.Inches(0, 0, 9, 9), CompressionDecks.Crop(50, 0, 0, 0));

        Assert.IsEmpty(PresentationCompressor.CompressImages(deck, new ImageCompressionOptions(DeleteCroppedAreas: false)).Images);
        frame.Locks = frame.Locks with { NoCrop = true };
        Assert.IsEmpty(PresentationCompressor.CompressImages(deck).Images);
        frame.Locks = frame.Locks with { NoCrop = false };
        Assert.HasCount(1, PresentationCompressor.CompressImages(deck).Images);
    }

    // The region of the first image in its pixels that a frame shows, for an image that starts at an offset of it.
    private static (double Left, double Top, double Right, double Bottom) Seen(PictureFrame frame, int width, int height, int x, int y)
    {
        RelativeRect crop = frame.Fill.SourceRect ?? RelativeRect.None;
        return (
            x + (width * Part(crop.Left)),
            y + (height * Part(crop.Top)),
            x + (width * (1 - Part(crop.Right))),
            y + (height * (1 - Part(crop.Bottom))));
    }

    private static double Part(Ratio ratio)
    {
        return ratio.Units / (double)Ratio.UnitsPerWhole;
    }
}
