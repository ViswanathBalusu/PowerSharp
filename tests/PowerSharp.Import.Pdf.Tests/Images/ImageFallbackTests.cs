// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Images;

/// <summary>Tests of <see cref="ImageFallbacks"/> (T31.09.06): images that are too large, and images that cannot be decoded.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-168")]
[Requirement("FR-IMP-169")]
public sealed class ImageFallbackTests
{
    [TestMethod]
    [DataRow(10, 10, 100, 1)]
    [DataRow(10, 10, 99, 2)]
    [DataRow(10, 10, 25, 2)]
    [DataRow(10, 10, 24, 3)]
    [DataRow(5, 5, 4, 3)]
    [DataRow(1, 1000, 10, 100)]
    [DataRow(10, 10, 1, 10)]
    public void TheFactor_IsTheSmallestThatFits(int width, int height, int most, int expected)
    {
        Assert.AreEqual(expected, ImageFallbacks.ReductionFactor(width, height, most));
    }

    [TestMethod]
    public void TheLargestSizes_HaveAFactor()
    {
        int factor = ImageFallbacks.ReductionFactor(int.MaxValue, int.MaxValue, 100);
        Assert.IsLessThanOrEqualTo(100, (long)ImageFallbacks.Reduce(int.MaxValue, factor) * ImageFallbacks.Reduce(int.MaxValue, factor));
        Assert.IsGreaterThan(100, (long)ImageFallbacks.Reduce(int.MaxValue, factor - 1) * ImageFallbacks.Reduce(int.MaxValue, factor - 1));
    }

    [TestMethod]
    public void LargeImages_AreAveraged()
    {
        // 4 by 3 pixels to 2 by 2: the last row stands alone.
        using var run = new PdfImageRun(
            "/I5 Do", new PdfImportLimits { MaxImagePixels = 4 }, ("<< /Subtype /Image /Width 4 /Height 3 /ColorSpace /DeviceGray /BitsPerComponent 8 >>", [0, 100, 200, 200, 100, 200, 200, 200, 10, 20, 30, 40]));
        Assert.AreEqual("646464FF C8C8C8FF/0F0F0FFF 232323FF", run.Pixels(run.Store()));
        run.Content.AssertReported(("PS3119", 1));
    }

    [TestMethod]
    public void TransparentPixels_AreLeftOutOfTheAverage()
    {
        using var run = new PdfImageRun(
            "/I5 Do", new PdfImportLimits { MaxImagePixels = 2 }, ("<< /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 /Mask [255 255] >>", [100, 255, 255, 255]));
        Assert.AreEqual("64646440", run.Pixels(run.Store()));
    }

    [TestMethod]
    public void AnOversizedImage_NeedsLittleMemory()
    {
        // 64 million pixels in 8 million bytes; as pixels they would need 192 million bytes.
        const int Side = 8000;
        using var run = new PdfImageRun(
            "/I5 Do", new PdfImportLimits { MaxImagePixels = 1_000_000 }, ($"<< /Subtype /Image /Width {Side} /Height {Side} /ColorSpace /DeviceGray /BitsPerComponent 1 >>", new byte[Side * Side / 8]));
        ImageMark mark = run.Mark();
        long before = GC.GetAllocatedBytesForCurrentThread();
        StoredImage image = run.Images.Store(mark)!;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual((1000, 1000), (image.Width, image.Height));
        Assert.IsLessThan(64_000_000, allocated, "Everything that was allocated, which is more than the peak.");
        run.Content.AssertReported(("PS3119", 1));
    }

    [TestMethod]
    [DataRow("/Width 2 /Height 2 /BitsPerComponent 8 /ColorSpace /DeviceRGB /Filter /DCTDecode", 1)]
    [DataRow("/Width 2 /Height 2 /BitsPerComponent 8 /ColorSpace /DeviceRGB /Filter /JPXDecode", 1)]
    [DataRow("/Width 2 /Height 2 /BitsPerComponent 1 /ColorSpace /DeviceGray /Filter /JBIG2Decode", 1)]
    [DataRow("/Width 2 /Height 2 /BitsPerComponent 8 /ColorSpace /DeviceRGB /Filter /Unknown", 0)]
    [DataRow("/Width 2 /Height 2 /BitsPerComponent 3 /ColorSpace /DeviceRGB", 0)]
    [DataRow("/Width 2 /Height 2 /BitsPerComponent 8 /ColorSpace /Unknown", 0)]
    [DataRow("/Width -2 /Height 2 /BitsPerComponent 8 /ColorSpace /DeviceGray", 0)]
    [DataRow("/Width 2147483647 /Height 2147483647 /BitsPerComponent 8 /ColorSpace /DeviceGray", 0)]
    [DataRow("/Height 2 /ImageMask true", 0)]
    public void UndecodableImages_BecomePlaceholders(string entries, int damaged)
    {
        using var run = new PdfImageRun("30 0 0 20 5 6 cm /I5 Do", null, ($"<< /Subtype /Image {entries} >>", "garbage"u8.ToArray()));
        PlacedImage picture = run.Images.Place(run.Mark(), new PdfMatrix(1, 0, 0, -1, 0, 100))!;
        Assert.AreEqual((true, ImageFormat.Png, "Image could not be imported"), (picture.Image.IsPlaceholder, picture.Image.Format, picture.Image.AlternateText));
        Assert.AreEqual("808080FF", run.Pixels(picture.Image));
        Assert.AreEqual((5.0, 74.0, 30.0, 20.0), (picture.Placement.X, picture.Placement.Y, picture.Placement.Width, picture.Placement.Height), "The same bounds.");
        Assert.AreEqual(1, run.Content.Document.Count("PS3113"));
        Assert.AreEqual(damaged, run.Content.Document.Count("PS3106"));
    }

    [TestMethod]
    public void EachPlaceholder_IsReported()
    {
        using var run = new PdfImageRun("/I5 Do /I5 Do 1 0 1 1 0 0 cm /I5 Do", null, ("<< /Subtype /Image >>", []));
        PlacedImage[] pictures = [.. Enumerable.Range(0, 3).Select(index => run.Images.Place(run.Mark(index), PdfMatrix.Identity)!)];
        Assert.IsTrue(Array.TrueForAll(pictures, static picture => picture.Image.IsPlaceholder));
        Assert.AreEqual(1, run.Blobs.Count);
        run.Content.AssertReported(("PS3113", 3));
    }

    [TestMethod]
    public void MissingData_CountsAsDecoded()
    {
        // One row of 1000 for a height of 100,000: 300 million bytes of pixels from 1000 bytes.
        var limits = new PdfImportLimits { MaxTotalDecodedBytes = 10_000_000 };
        using var run = new PdfImageRun("/I5 Do", limits, ("<< /Subtype /Image /Width 1000 /Height 100000 /ColorSpace /DeviceGray /BitsPerComponent 8 >>", new byte[1000]));
        _ = Assert.ThrowsExactly<Primitives.Diagnostics.ResourceLimitExceededException>(() => run.Images.Store(run.Mark()));
    }
}
