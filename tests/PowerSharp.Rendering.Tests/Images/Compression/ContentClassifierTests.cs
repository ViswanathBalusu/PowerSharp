// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Images.Compression;

/// <summary>T14.29.03: the content classifier and the choice of the format, with a photograph and a screenshot made here (spec 14 section 6.5.4), and the lossless crop of T14.29.04 in a deck.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-137")]
public sealed class ContentClassifierTests
{
    // Light that changes everywhere, with the grain of a sensor.
    private static RasterImage Photo(int width, int height, PixelFormat format = PixelFormat.Rgb24)
    {
        using RasterImage smooth = NearDuplicateTests.Photo(width, height, 2, 0.8);
        var image = RasterImage.Create(width, height, format);
        int step = format.GetBytesPerPixel();
        uint state = 7;
        for (int y = 0; y < height; y++)
        {
            Span<byte> source = smooth.GetRowSpan(y);
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                for (int c = 0; c < 3; c++)
                {
                    state = (state * 1103515245) + 12345;
                    row[(x * step) + c] = (byte)Math.Clamp(source[(x * 3) + c] + (int)((state >> 24) % 9) - 4, 0, 255);
                }

                if (step == 4)
                {
                    row[(x * step) + 3] = 255;
                }
            }
        }

        return image;
    }

    // A window with a bar, a side panel and lines of text.
    private static RasterImage Screenshot(int width, int height)
    {
        var image = RasterImage.Create(width, height, PixelFormat.Rgb24);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                (int red, int green, int blue) = y < 24 ? (32, 60, 120) : x < width / 5 ? (240, 240, 244) : (255, 255, 255);
                if (y > 40 && y % 18 < 9 && x % 7 < 4 && ((x / 7 * 31) + (y / 18 * 17)) % 5 != 0)
                {
                    (red, green, blue) = (40, 40, 40);
                }

                row[x * 3] = (byte)red;
                row[(x * 3) + 1] = (byte)green;
                row[(x * 3) + 2] = (byte)blue;
            }
        }

        return image;
    }

    [TestMethod]
    [DataRow(800, 600)]
    [DataRow(200, 150)]
    public void IsGraphic_TellsAScreenshotFromAPhoto(int width, int height)
    {
        using RasterImage photo = Photo(width, height);
        using RasterImage screenshot = Screenshot(width, height);

        Assert.IsFalse(ContentClassifier.IsGraphic(photo, CancellationToken.None));
        Assert.IsTrue(ContentClassifier.IsGraphic(screenshot, CancellationToken.None));
    }

    [TestMethod]
    public void CompressImages_ContentAware_ChoosesTheFormat()
    {
        using var deck = new CompressionDeck();
        using RasterImage photo = Photo(400, 300);
        using RasterImage screenshot = Screenshot(400, 300);
        PictureFrame photoAsPng = deck.Picture(deck.Add(CompressionDeck.Encode(photo, new PngEncoderOptions())), 4 * CompressionDeck.Inch, 3 * CompressionDeck.Inch);
        PictureFrame shotAsJpeg = deck.Picture(deck.Add(CompressionDeck.Encode(screenshot, new JpegEncoderOptions(95))), 4 * CompressionDeck.Inch, 3 * CompressionDeck.Inch);
        PictureFrame photoAsJpeg = deck.Picture(deck.Add(CompressionDeck.Encode(photo, new JpegEncoderOptions(97))), 4 * CompressionDeck.Inch, 3 * CompressionDeck.Inch);
        PictureFrame shotAsPng = deck.Picture(deck.Add(CompressionDeck.Encode(screenshot, new PngEncoderOptions())), 4 * CompressionDeck.Inch, 3 * CompressionDeck.Inch);
        PresentationImage[] kept = [deck.ImageOf(photoAsJpeg), deck.ImageOf(shotAsPng)];

        // 100 pixels per inch are below the target, so nothing is scaled.
        Assert.IsEmpty(deck.Presentation.CompressImages().Images);
        CompressionReport report = deck.Presentation.CompressImages(new PictureCompressionOptions { ContentAware = true });

        Assert.HasCount(2, report.Images);
        Assert.IsTrue(report.Images.All(static image => image.BytesAfter * 10 <= image.BytesBefore * 9));
        Assert.AreEqual(ImageFormat.Jpeg, deck.ImageOf(photoAsPng).Format);
        Assert.AreEqual(ImageFormat.Png, deck.ImageOf(shotAsJpeg).Format);
        CollectionAssert.AreEqual(kept, new[] { deck.ImageOf(photoAsJpeg), deck.ImageOf(shotAsPng) }, "An image in the format that suits it is not encoded again.");
        Assert.AreEqual((400, 300), (deck.ImageOf(photoAsPng).Info.PixelWidth, deck.ImageOf(photoAsPng).Info.PixelHeight));
    }

    [TestMethod]
    public void CompressImages_ContentAware_ScaledPhotoBecomesJpegUnlessItHasAlpha()
    {
        using var deck = new CompressionDeck();
        using RasterImage opaque = Photo(800, 600, PixelFormat.Rgba32);
        using RasterImage translucent = Photo(800, 600, PixelFormat.Rgba32);
        translucent.GetRowSpan(300)[403] = 100;
        PictureFrame first = deck.Picture(deck.Add(CompressionDeck.Encode(opaque, new PngEncoderOptions())), CompressionDeck.Inch, CompressionDeck.Inch * 3 / 4);
        PictureFrame second = deck.Picture(deck.Add(CompressionDeck.Encode(translucent, new PngEncoderOptions())), CompressionDeck.Inch, CompressionDeck.Inch * 3 / 4);

        _ = deck.Presentation.CompressImages(new PictureCompressionOptions { ContentAware = true });

        Assert.AreEqual((ImageFormat.Jpeg, 220), (deck.ImageOf(first).Format, deck.ImageOf(first).Info.PixelWidth));
        Assert.AreEqual((ImageFormat.Png, 220), (deck.ImageOf(second).Format, deck.ImageOf(second).Info.PixelWidth));
    }

    [TestMethod]
    [Requirement("FR-IMG-138")]
    public void DeleteCroppedAreas_OfAJpeg_KeepsThePixelsAndLeavesTheRestOfTheBlocksCropped()
    {
        using var deck = new CompressionDeck();
        using RasterImage photo = Photo(400, 300);
        byte[] file = CompressionDeck.Encode(photo, new JpegEncoderOptions(90));
        PresentationImage image = deck.Add(file);

        // The visible region is 100 to 300 by 60 to 210 pixels; the blocks around it go from 96 to 304 and from 48 to 224.
        var crop = new RelativeRect(Ratio.FromFraction(0.25), Ratio.FromFraction(0.2), Ratio.FromFraction(0.25), Ratio.FromFraction(0.3));
        PictureFrame single = deck.Picture(image, 2 * CompressionDeck.Inch, 3 * CompressionDeck.Inch / 2, crop);
        PictureFrame padded = deck.Picture(image, 2 * CompressionDeck.Inch, 3 * CompressionDeck.Inch / 2, crop with { Right = Ratio.FromFraction(-0.1) });

        Assert.IsTrue(single.DeleteCroppedAreas());
        CompressionReport report = deck.Presentation.CompressImages(new PictureCompressionOptions(CustomPpi: 1200, Resolution: PictureResolution.Custom));

        using var whole = RasterImage.Decode(file);
        foreach ((PictureFrame frame, int width) in new[] { (single, 208), (padded, 304) })
        {
            using var part = RasterImage.Decode(deck.ImageOf(frame).ReadAllBytes().Span);
            Assert.AreEqual((width, 176), (part.Width, part.Height));
            for (int y = 60; y < 210; y++)
            {
                Assert.IsTrue(whole.GetRowSpan(y).Slice(300, 600).SequenceEqual(part.GetRowSpan(y - 48).Slice(12, 600)), $"row {y}");
            }

            RelativeRect rest = frame.Fill.SourceRect!.Value;
            Assert.AreEqual(4.0 / width, rest.Left.ToFraction(), 1e-5);
            Assert.AreEqual(12.0 / 176, rest.Top.ToFraction(), 1e-5);
            Assert.AreEqual(14.0 / 176, rest.Bottom.ToFraction(), 1e-5);
        }

        Assert.AreEqual(4.0 / 208, single.Fill.SourceRect!.Value.Right.ToFraction(), 1e-5);
        Assert.AreEqual(-40.0 / 304, padded.Fill.SourceRect!.Value.Right.ToFraction(), 1e-5);
        Assert.HasCount(1, report.Images);

        // Nothing is left to cut off, so another run does not encode the pixels again.
        PresentationImage[] images = [deck.ImageOf(single), deck.ImageOf(padded)];
        Assert.IsFalse(single.DeleteCroppedAreas());
        Assert.IsEmpty(deck.Presentation.CompressImages(new PictureCompressionOptions(CustomPpi: 1200, Resolution: PictureResolution.Custom)).Images);
        CollectionAssert.AreEqual(images, new[] { deck.ImageOf(single), deck.ImageOf(padded) });
    }
}
