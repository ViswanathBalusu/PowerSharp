// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Images.Compression;

/// <summary><c>CompressImages</c> and the save-time path (T14.17.04, FR-IMG-130, FR-IMG-132, FR-IMG-136, TR-IMG-016).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-130")]
[Requirement("FR-IMG-132")]
[Requirement("FR-IMG-136")]
[Requirement("TR-IMG-016")]
public sealed class CompressImagesTests
{
    private static readonly RelativeRect s_middle = new(new Ratio(25_000), Ratio.Zero, new Ratio(25_000), Ratio.Zero);

    [TestMethod]
    public void CompressImages_ReportsBytesAndPixels()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(800, 400));
        PictureFrame frame = deck.Picture(image, 2 * CompressionDeck.Inch, CompressionDeck.Inch);
        long version = deck.Presentation.Version;

        CompressionReport report = deck.Presentation.CompressImages(new PictureCompressionOptions(PictureResolution.Ppi96));

        CompressedImageReport one = report.Images.Single();
        Assert.AreSame(image, one.Image);
        Assert.AreEqual((800, 400, 192, 96, 0), (one.PixelWidthBefore, one.PixelHeightBefore, one.PixelWidthAfter, one.PixelHeightAfter, one.CroppedPictures));
        Assert.AreEqual(image.ByteLength, one.BytesBefore);
        Assert.AreEqual(deck.ImageOf(frame).ByteLength, one.BytesAfter);
        Assert.AreEqual((one.BytesBefore, one.BytesAfter), (report.BytesBefore, report.BytesAfter));
        Assert.AreEqual(version + 1, deck.Presentation.Version);
    }

    [TestMethod]
    public void Save_CompressesTheFileAndNotThePresentation()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(800, 400));
        PictureFrame frame = deck.Picture(image, 2 * CompressionDeck.Inch, CompressionDeck.Inch);
        long version = deck.Presentation.Version;

        byte[] saved = deck.Save(new PictureCompressionOptions(PictureResolution.Ppi96), RenderingLayoutServices.Default);

        Assert.AreSame(image, deck.ImageOf(frame));
        Assert.AreEqual(version, deck.Presentation.Version);
        using var reopened = Presentation.Load(saved);
        PresentationImage written = reopened.Images.Single();
        Assert.AreEqual(192, written.Info.PixelWidth);
        Assert.AreEqual(BlipCompression.Email, ((PictureFrame)reopened.Slides[0].Shapes.Shapes[0]).Fill.Blip.Compression);
    }

    [TestMethod]
    public void Save_DeletesCroppedAreasInTheFileOnly()
    {
        using var deck = new CompressionDeck();
        byte[] original = CompressionDeck.Png(200, 100);
        PictureFrame frame = deck.Picture(deck.Add(original), 100 * CompressionDeck.Px, 100 * CompressionDeck.Px, s_middle);

        byte[] saved = deck.Save(new PictureCompressionOptions(), RenderingLayoutServices.Default);

        Assert.AreEqual(s_middle, frame.Fill.SourceRect);
        Assert.AreEqual(200, deck.ImageOf(frame).Info.PixelWidth);
        using var reopened = Presentation.Load(saved);
        var written = (PictureFrame)reopened.Slides[0].Shapes.Shapes[0];
        Assert.IsNull(written.Fill.SourceRect);
        Assert.AreEqual(100, reopened.Images.Single().Info.PixelWidth);
        using var package = new ZipArchive(new MemoryStream(saved));
        Assert.IsFalse(package.Entries.Any(entry => entry.Length == original.Length), "The hidden pixels are not in the file.");

        // A second save of the loaded file, whose slide is otherwise unchanged, is compressed too.
        reopened.Images.Single().ReadAllBytes();
    }

    [TestMethod]
    public void Save_KeepsTheCropWhenCroppedCopiesWouldAddToTheFile()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(200, 100));
        _ = deck.Picture(image, 100 * CompressionDeck.Px, 100 * CompressionDeck.Px, s_middle);
        _ = deck.Picture(image, 200 * CompressionDeck.Px, 100 * CompressionDeck.Px);

        byte[] saved = deck.Save(new PictureCompressionOptions(), RenderingLayoutServices.Default);

        using var reopened = Presentation.Load(saved);
        Assert.AreEqual(200, reopened.Images.Single().Info.PixelWidth);
        Assert.AreEqual(s_middle, ((PictureFrame)reopened.Slides[0].Shapes.Shapes[0]).Fill.SourceRect);
    }

    [TestMethod]
    public void Save_CompressesAFileThatWasLoaded()
    {
        byte[] first;
        using (var deck = new CompressionDeck())
        {
            _ = deck.Picture(deck.Add(CompressionDeck.Png(200, 100)), 100 * CompressionDeck.Px, 100 * CompressionDeck.Px, s_middle);
            first = deck.Save(null, LayoutServices.None);
        }

        using var loaded = Presentation.Load(first);
        using var output = new MemoryStream();
        var options = new SaveOptions { Layout = RenderingLayoutServices.Default, Pptx = new PptxSaveOptions { PictureCompression = new PictureCompressionOptions() } };
        loaded.Save(output, DocumentFormat.Pptx, options);

        using var reopened = Presentation.Load(output.ToArray());
        Assert.IsNull(((PictureFrame)reopened.Slides[0].Shapes.Shapes[0]).Fill.SourceRect);
        Assert.AreEqual(100, reopened.Images.Single().Info.PixelWidth);
    }

    [TestMethod]
    public void WithoutTheService_TheApiThrowsAndASaveReportsPS1420()
    {
        using var deck = new CompressionDeck();
        _ = deck.Picture(deck.Add(CompressionDeck.Png(800, 400)), CompressionDeck.Inch, CompressionDeck.Inch);
        var sink = new CollectingDiagnosticsSink();

        FeatureNotSupportedException thrown = Assert.ThrowsExactly<FeatureNotSupportedException>(() => deck.Presentation.CompressImages(services: LayoutServices.None));
        byte[] saved = deck.Save(new PictureCompressionOptions(), LayoutServices.None, new DiagnosticsOptions { Sink = sink });

        StringAssert.Contains(thrown.Message, "PowerSharp.Rendering", StringComparison.Ordinal);
        Assert.AreEqual("PS1420", sink.Diagnostics.Single().Code.ToString());
        using var reopened = Presentation.Load(saved);
        Assert.AreEqual(800, reopened.Images.Single().Info.PixelWidth);
    }
}
