// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Export.Pdf.Tests;

/// <summary>T27.03.06: the registered codes, the statistics and the report of what is not applied.</summary>
[TestClass]
public sealed partial class PdfDiagnosticsTests
{
    private static readonly ResourceBudget s_budget = new(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);

    [TestMethod]
    public void Registry_HasEveryCodeOfTheSpecWithItsSeverity()
    {
        string spec = File.ReadAllText(Path.Combine(Corpus.Default.RepositoryRoot, "docs", "spec", "27-pdf-export.md"));
        var expected = RowPattern().Matches(spec).ToDictionary(static row => row.Groups[1].Value, static row => row.Groups[2].Value, StringComparer.Ordinal);
        Assert.HasCount(38, expected);
        var registered = typeof(DiagnosticDescriptors)
            .GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Select(static field => field.GetValue(null))
            .OfType<DiagnosticDescriptor>()
            .ToDictionary(static descriptor => descriptor.Code.ToString(), static descriptor => descriptor, StringComparer.Ordinal);
        foreach ((string code, string severity) in expected)
        {
            Assert.IsTrue(registered.TryGetValue(code, out DiagnosticDescriptor? descriptor), code);
            Assert.AreEqual(severity, descriptor.DefaultSeverity.ToString().ToLowerInvariant(), code);
            Assert.IsFalse(string.IsNullOrWhiteSpace(descriptor.MessageTemplate.ToString()), code);
        }
    }

    [TestMethod]
    public void Exception_CarriesTheCode()
    {
        Assert.AreEqual("PS2703", new PdfExportException(DiagnosticCode.Parse("PS2703"), "Too large.").Code.ToString());
    }

    [TestMethod]
    public void Statistics_OfTextAndShapes()
    {
        using Presentation deck = TestDeck.Create(2);
        PdfExportStatistics statistics = TestDeck.Export(deck).Result.Statistics;

        // Two slides with a text box each in the one body font of the default theme, and nothing else that is counted.
        Assert.AreEqual(new PdfExportStatistics(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, statistics.FormXObjects, 0, 0, 0, 0), statistics);
    }

    [TestMethod]
    public void OptionsThatAreNotAppliedYet_AreReportedOnce()
    {
        using Presentation deck = TestDeck.Create(2);
        PdfExportResult result = TestDeck.Export(
            deck,
            new PdfExportOptions
            {
                PagePerBuildStep = true,
                Navigation = new PdfNavigationOptions { NamedDestinations = true, PageTransitions = true, CommentsAsAnnotations = true, PageMode = PdfPageMode.UseOutlines },
                Attachments = new PdfAttachmentOptions { EmbedOleData = true, FileAttachmentAnnotations = true },
            }).Result;
        string[] settings =
        [
            "Tagged", "Outlines", "PageLabels", "Links", "NamedDestinations", "PageMode", "PageTransitions", "CommentsAsAnnotations", "PagePerBuildStep",
            "EmbedOleData", "FileAttachmentAnnotations",
        ];
        CollectionAssert.AreEquivalent(settings, PdfExportTests.Of(result, "PS2702").Select(static item => item.Arguments.Single(static argument => argument.Key == "setting").Value).ToArray());

        // Without them and without text there is nothing to say.
        using Presentation plain = TestDeck.Create(1);
        plain.Slides[0].Shapes.Shapes.RemoveAt(plain.Slides[0].Shapes.Shapes.Count - 2);
        PdfExportResult quiet = TestDeck.Export(
            plain,
            new PdfExportOptions
            {
                Navigation = new PdfNavigationOptions { Outlines = PdfOutlineMode.None, PageLabels = false, Links = false },
                Accessibility = new PdfAccessibilityOptions { Tagged = false },
            }).Result;
        Assert.IsEmpty(PdfExportTests.Of(quiet, "PS2702"));
    }

    [TestMethod]
    public void Diagnostics_GoToTheSinkOfTheCallerToo()
    {
        using Presentation deck = TestDeck.Create(1);
        var sink = new CollectingDiagnosticsSink();
        PdfExportResult result = TestDeck.Export(deck, new PdfExportOptions { Runtime = new Rendering.Export.ExportRuntimeOptions { Diagnostics = sink } }).Result;
        Assert.IsGreaterThan(0, result.Summary.Diagnostics.Count);
        Assert.HasCount(result.Summary.Diagnostics.Count, sink.Diagnostics);
    }

    // A picture of 400 x 200 pixels on a page of 200 x 100 points.
    [TestMethod]
    [DataRow(null, 100f, 50f, 400, 200, 0)] // no limit: the pixels of the source
    [DataRow(144f, 100f, 50f, 200, 100, 1)] // 100 points at 144 dpi are 200 pixels
    [DataRow(288f, 100f, 50f, 400, 200, 0)] // exactly enough
    [DataRow(270f, 100f, 50f, 400, 200, 0)] // 375 pixels suffice, but 400 are less than 1.1 times as many
    [DataRow(300f, 200f, 100f, 400, 200, 0)] // never more than the source
    public void Picture_IsReducedToTheResolution(float? resolution, float width, float height, int expectedWidth, int expectedHeight, int reduced)
    {
        var materializer = new SolidMaterializer(alpha: 255);
        (byte[] file, int images, int downsampled) = WritePicture(materializer, resolution, new System.Numerics.Matrix3x2(width, 0, 0, height, 0, 0), new RectangleF(0, 0, 1, 1), 1f);

        Assert.AreEqual(new Size2I(expectedWidth, expectedHeight), materializer.Requested.Single());
        Assert.AreEqual(1, images);
        Assert.AreEqual(reduced, downsampled);
        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains("/Subtype/Image/Width " + expectedWidth + "/Height " + expectedHeight + "/ColorSpace/DeviceRGB/BitsPerComponent 8", text);
        Assert.DoesNotContain("/SMask", text);
        PowerSharp.Export.Pdf.Writer.ReachabilityCheck.AssertAllReachable(file);
    }

    [TestMethod]
    public void Picture_WithOpacityAndASourceRectangle_IsClippedAndScaled()
    {
        var materializer = new SolidMaterializer(alpha: 128);
        (byte[] file, _, _) = WritePicture(materializer, null, new System.Numerics.Matrix3x2(100, 0, 0, 50, 10, 20), new RectangleF(0.5f, 0, 0.5f, 1), 0.5f);

        // The right half of the picture fills 100 x 50 points at (10, 20): the whole picture is 200 points wide and starts at -90. The first row
        // of the image is at the top, so the matrix has its origin at the bottom (y = 70) and a negative height.
        string content = ExportedPdf.ContentStreams(file).Single();
        Assert.Contains("/GS1 gs\n", content);
        Assert.Contains("10 20 100 50 re\nW\nn\n", content);
        Assert.Contains("200 0 0 -50 -90 70 cm\n/Im1 Do\n", content);
        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains("/ca 0.5", text);
        Assert.Contains("/SMask ", text);
        Assert.Contains("/Group<</S/Transparency", text);
    }

    private static (byte[] File, int Images, int Downsampled) WritePicture(SolidMaterializer materializer, float? resolution, System.Numerics.Matrix3x2 transform, RectangleF source, float opacity)
    {
        var builder = new DisplayListBuilder(new SizeF(200, 100));
        ImageId image = builder.AddImage(ImageResource.CreateRaster(Primitives.Blobs.BlobId.Compute([1]), ImageFormat.Png, new Size2I(400, 200), 96f, 96f, ImageColorSpace.Srgb));
        builder.DrawImage(image, transform, source, opacity: opacity);
        using var output = new MemoryStream();
        using var writer = new PdfDocumentWriter(output, ExportedPdf.PlainClassic with { ImageMaterializer = materializer, ImageResolution = resolution });
        writer.BeginDocument(DocumentInfo.Default);
        writer.RenderPage(builder.Build(), CancellationToken.None);
        writer.EndDocument();
        return (output.ToArray(), writer.Images!.ImageCount, writer.Images.DownsampledCount);
    }

    [GeneratedRegex(@"^\| (PS27\d\d) \| (error|warning|info) \|", RegexOptions.Multiline)]
    private static partial Regex RowPattern();

    // Gives every picture the size that is asked for, in one premultiplied gray.
    private sealed class SolidMaterializer(byte alpha) : IImageMaterializer
    {
        public List<Size2I> Requested { get; } = [];

        public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
        {
            Requested.Add(targetPixelSize);
            int stride = targetPixelSize.Width * 4;
            RentedBuffer<byte> pixels = s_budget.Buffers.Rent<byte>(stride * targetPixelSize.Height);
            for (int i = 0; i < stride * targetPixelSize.Height; i += 4)
            {
                pixels.Span[i] = pixels.Span[i + 1] = pixels.Span[i + 2] = (byte)(alpha / 2);
                pixels.Span[i + 3] = alpha;
            }

            return new MaterializedImage(pixels, targetPixelSize, stride);
        }
    }
}
