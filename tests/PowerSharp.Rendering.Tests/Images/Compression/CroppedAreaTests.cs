// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Images.Compression;

/// <summary>Deleting cropped areas (T14.17.02, FR-IMG-133, FR-IMG-134).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-133")]
[Requirement("FR-IMG-134")]
public sealed class CroppedAreaTests
{
    private static readonly RelativeRect s_middle = new(new Ratio(25_000), Ratio.Zero, new Ratio(25_000), Ratio.Zero);

    [TestMethod]
    public void DeleteCroppedAreas_KeepsTheRenderedPixelsAndOtherUses()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(200, 100));
        PictureFrame cropped = deck.Picture(image, 100 * CompressionDeck.Px, 100 * CompressionDeck.Px, s_middle);
        PictureFrame whole = deck.Picture(image, 200 * CompressionDeck.Px, 100 * CompressionDeck.Px);
        byte[] before = Render(deck.Slide);

        Assert.IsTrue(cropped.DeleteCroppedAreas());

        CollectionAssert.AreEqual(before, Render(deck.Slide));
        PresentationImage smaller = deck.ImageOf(cropped);
        Assert.AreEqual((100, 100), (smaller.Info.PixelWidth, smaller.Info.PixelHeight));
        Assert.IsNull(cropped.Fill.SourceRect);
        Assert.AreSame(image, deck.ImageOf(whole));
    }

    [TestMethod]
    public void DeleteCroppedAreas_KeepsNegativeParts()
    {
        using var deck = new CompressionDeck();
        var crop = new RelativeRect(new Ratio(50_000), new Ratio(-25_000), Ratio.Zero, Ratio.Zero);
        PictureFrame frame = deck.Picture(deck.Add(CompressionDeck.Png(200, 100)), CompressionDeck.Inch, CompressionDeck.Inch, crop);

        Assert.IsTrue(frame.DeleteCroppedAreas());

        Assert.AreEqual(100, deck.ImageOf(frame).Info.PixelWidth);
        Assert.AreEqual(0, frame.Fill.SourceRect!.Value.Left.Units);
        Assert.AreEqual(-25_000, frame.Fill.SourceRect!.Value.Top.Units);
    }

    [TestMethod]
    public void DeleteCroppedAreas_LeavesLockedPicturesAndAbsentServiceThrows()
    {
        using var deck = new CompressionDeck();
        PictureFrame frame = deck.Picture(deck.Add(CompressionDeck.Png(20, 10)), CompressionDeck.Inch, CompressionDeck.Inch, s_middle);

        _ = Assert.ThrowsExactly<Primitives.Diagnostics.FeatureNotSupportedException>(() => frame.DeleteCroppedAreas(LayoutServices.None));
        frame.Locks = frame.Locks with { NoCrop = true };
        Assert.IsFalse(frame.DeleteCroppedAreas());
        Assert.AreEqual(s_middle, frame.Fill.SourceRect);
    }

    private static byte[] Render(Slide slide)
    {
        using RenderedImage image = slide.RenderToImage();
        using var output = new MemoryStream();
        image.Save(output);
        return output.ToArray();
    }
}
