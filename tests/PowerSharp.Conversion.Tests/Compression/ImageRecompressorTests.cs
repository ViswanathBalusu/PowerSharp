// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Compression;

/// <summary>Fewer pixels, other codecs and the reasons why an image stays as it is (T34.04.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ImageRecompressorTests
{
    private static readonly string[] s_reasons =
    [
        "An image was not compressed: it is a vector image.",
        "An image was not compressed: it is small.",
        "An image was not compressed: it has no more pixels than it needs.",
        "An image was not compressed: it is the fallback or the original of another image.",
    ];

    [TestMethod]
    [Requirement("FR-LOW-062")]
    [Requirement("FR-LOW-068")]
    public void LargeImage_GetsThePixelsThatItNeeds()
    {
        using Presentation deck = CompressionDecks.Create();
        PresentationImage image = deck.Images.Add(CompressionDecks.Png(600, 600));
        PictureFrame frame = CompressionDecks.Add(deck.Slides[0], image, CompressionDecks.Inches(0, 0, 1, 1));

        ImageCompressionReport report = PresentationCompressor.CompressImages(deck, new ImageCompressionOptions(TargetDpi: 150));

        PresentationImage now = Assert.ContainsSingle(deck.Images);
        Assert.AreEqual((150, 150, ImageFormat.Png), (now.Info.PixelWidth, now.Info.PixelHeight, now.Info.Format));
        Assert.AreEqual(BlipCompression.Screen, frame.Fill.Blip.Compression);
        ImageCompressionItem item = Assert.ContainsSingle(report.Images);
        Assert.AreEqual((600, 150, true, false, false), (item.PixelWidthBefore, item.PixelWidthAfter, item.IsDownsampled, item.IsCropped, item.IsConverted));
        Assert.AreEqual(now.ByteLength, item.BytesAfter);
        Assert.AreEqual((item.BytesBefore, item.BytesAfter, 1), (report.BytesBefore, report.BytesAfter, report.DownsampledImages));

        using Presentation again = CompressionDecks.Reload(deck);
        Assert.AreEqual(150, Assert.ContainsSingle(again.Images).Info.PixelWidth);
    }

    [TestMethod]
    [Requirement("FR-LOW-062")]
    [DataRow(110, 110)]
    [DataRow(111, 100)]
    public void Image_KeepsUpToATenthMoreThanItNeeds(int pixels, int expected)
    {
        using Presentation deck = CompressionDecks.Create();
        _ = CompressionDecks.Add(deck.Slides[0], deck.Images.Add(CompressionDecks.Png(pixels, pixels)), CompressionDecks.Inches(0, 0, 1, 1));

        _ = PresentationCompressor.CompressImages(deck, new ImageCompressionOptions(TargetDpi: 100, MinBytes: 0));

        Assert.AreEqual(expected, deck.Images[0].Info.PixelWidth);
    }

    [TestMethod]
    [Requirement("FR-LOW-062")]
    public void Jpeg_StaysJpeg_AndTheLargestUseCounts()
    {
        using Presentation deck = CompressionDecks.Create();
        PresentationImage image = deck.Images.Add(CompressionDecks.Jpeg(800, 800));
        _ = CompressionDecks.Add(deck.Slides[0], image, CompressionDecks.Inches(0, 0, 1, 1));
        _ = CompressionDecks.Add(deck.Slides[0], image, CompressionDecks.Inches(0, 0, 3, 3));

        _ = PresentationCompressor.CompressImages(deck, new ImageCompressionOptions(TargetDpi: 100));

        ImageInfo info = Assert.ContainsSingle(deck.Images).Info;
        Assert.AreEqual((300, ImageFormat.Jpeg), (info.PixelWidth, info.Format));
    }

    [TestMethod]
    [Requirement("FR-LOW-064")]
    public void OpaquePng_BecomesJpeg_WhenAsked_AndATransparentOneDoesNot()
    {
        using Presentation deck = CompressionDecks.Create();
        _ = CompressionDecks.Add(deck.Slides[0], deck.Images.Add(CompressionDecks.Png(200, 200)), CompressionDecks.Inches(0, 0, 1, 1));
        _ = CompressionDecks.Add(deck.Slides[0], deck.Images.Add(CompressionDecks.Png(200, 200, alpha: 200)), CompressionDecks.Inches(1, 0, 1, 1));

        ImageCompressionReport report = PresentationCompressor.CompressImages(deck, new ImageCompressionOptions(ConvertOpaquePngToJpeg: true));

        Assert.IsTrue(Assert.ContainsSingle(report.Images).IsConverted);
        CollectionAssert.AreEquivalent(new[] { ImageFormat.Jpeg, ImageFormat.Png }, deck.Images.Select(static image => image.Info.Format).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LOW-065")]
    public void Images_ThatStay_AreReportedWithTheReason()
    {
        using Presentation deck = CompressionDecks.Create();
        Slide slide = deck.Slides[0];
        byte[] svg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><rect width=\"10\" height=\"10\"/></svg>");
        _ = CompressionDecks.Add(slide, deck.Images.Add(svg), CompressionDecks.Inches(0, 0, 1, 1));
        _ = CompressionDecks.Add(slide, deck.Images.Add(CompressionDecks.Png(30, 30)), CompressionDecks.Inches(0, 0, 1, 1));
        _ = CompressionDecks.Add(slide, deck.Images.Add(CompressionDecks.Png(300, 300)), CompressionDecks.Inches(0, 0, 3, 3));
        PresentationImage fallback = deck.Images.Add(CompressionDecks.Png(700, 700));
        PictureFrame both = CompressionDecks.Add(slide, fallback, CompressionDecks.Inches(0, 0, 1, 1));
        both.Fill = both.Fill with { Blip = both.Fill.Blip with { SvgImage = deck.Images[0].Reference } };
        var sink = new CollectingDiagnosticsSink();

        CompressionReport report = PresentationCompressor.Compress(deck, new CompressionOptions { Diagnostics = sink });

        Assert.IsEmpty(report.Images.Images);
        string[] messages = [.. sink.Diagnostics.Where(static diagnostic => diagnostic.Code.ToString() == "PS3402").Select(static diagnostic => diagnostic.Message)];
        CollectionAssert.AreEquivalent(
            s_reasons,
            messages);
    }

    [TestMethod]
    [Requirement("FR-LOW-062")]
    public void Scope_LeavesImagesAloneThatOtherSlidesUse()
    {
        using Presentation deck = CompressionDecks.Create();
        Slide second = deck.Slides.Add(deck.Masters[0].Layouts[0]);
        PresentationImage shared = deck.Images.Add(CompressionDecks.Png(500, 500));
        PresentationImage own = deck.Images.Add(CompressionDecks.Png(501, 501));
        _ = CompressionDecks.Add(deck.Slides[0], shared, CompressionDecks.Inches(0, 0, 1, 1));
        _ = CompressionDecks.Add(second, shared, CompressionDecks.Inches(0, 0, 1, 1));
        _ = CompressionDecks.Add(second, own, CompressionDecks.Inches(0, 0, 1, 1));

        ImageCompressionReport report = PresentationCompressor.CompressImages(deck, new ImageCompressionOptions(Scope: [second]));

        Assert.AreSame(own, Assert.ContainsSingle(report.Images).Image);
        Assert.IsTrue(deck.Images.Contains(shared));
    }

    [TestMethod]
    [Requirement("FR-LOW-062")]
    public void CancelledCompression_ChangesNothing()
    {
        using Presentation deck = CompressionDecks.Create();
        PresentationImage image = deck.Images.Add(CompressionDecks.Png(600, 600));
        _ = CompressionDecks.Add(deck.Slides[0], image, CompressionDecks.Inches(0, 0, 1, 1));

        _ = Assert.Throws<OperationCanceledException>(() => PresentationCompressor.CompressImages(deck, null, new CancellationToken(canceled: true)));

        Assert.AreSame(image, Assert.ContainsSingle(deck.Images));
    }
}
