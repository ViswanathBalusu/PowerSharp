// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of the text of pages that are only pictures (T31.20.03). The recognizer of the tests knows its answer.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-229")]
public sealed class OcrTextLayerTests
{
    private const string Scan = "q 200 0 0 100 0 0 cm BI /W 1 /H 1 /BPC 8 /CS /G ID x EI Q ";

    private static PdfImportOptions Options(FakeRecognizer recognizer)
    {
        return new PdfImportOptions { TextRecognizer = recognizer, Rasterizer = ListRun.CreateRasterizer, TextGrouping = TextGrouping.Lines };
    }

    [TestMethod]
    [DataRow(PdfImportMode.Editable, "editable", null)]
    [DataRow(PdfImportMode.PictureWithText, "pictureWithText", null)]
    [DataRow(PdfImportMode.Auto, "pictureWithText", "imageOnly")]
    public void RecognizedLines_BecomeTransparentTextAtTheirPlace(PdfImportMode mode, string used, string? reason)
    {
        var recognizer = new FakeRecognizer(new RecognizedLine("Hello world", new RectangleF(20, 10, 60, 12)), new RecognizedLine("Second", new RectangleF(100, 60, 80, 20)));
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, PdfPagesFile.Create("/Lang (de-DE)", [(Scan, "")]), Options(recognizer) with { Mode = mode });
        ImportedUnitReport unit = result.Report.Units.Single();
        Assert.AreEqual((used, reason, 1, 2), (unit.ModeUsed, unit.FallbackReason, unit.Pictures, unit.TextBoxes));

        AutoShape[] boxes = [.. result.Slides[0].Shapes.Shapes.OfType<AutoShape>().OrderBy(static box => box.Transform!.Offset!.Value.Y.Emu)];
        Assert.AreSequenceEqual(["Hello world", "Second"], boxes.Select(static box => box.TextBody!.GetPlainText()));
        Assert.IsTrue(boxes.All(static box => PictureWithTextTests.IsTransparent(box.TextBody!.Paragraphs[0].Runs.OfType<Run>().First())));

        var first = PlacedRect.Of(boxes[0]);
        Assert.AreEqual(20, first.X, 1);
        Assert.AreEqual(60, first.Width, 6);
        Assert.AreEqual(16, first.Y + (first.Height / 2), 3);
        var second = PlacedRect.Of(boxes[1]);
        Assert.AreEqual(100, second.X, 1);
        Assert.AreEqual(70, second.Y + (second.Height / 2), 4);

        // The page has 200 by 100 points, and 300 pixels for each inch.
        Assert.AreEqual((new SizeF(200, 100), "de-DE", 1), (recognizer.Size, recognizer.Language, recognizer.Calls));
        using var page = RasterImage.Decode(recognizer.Page);
        Assert.AreEqual((833, 417), (page.Width, page.Height));
    }

    [TestMethod]
    [DataRow(90)]
    [DataRow(180)]
    [DataRow(270)]
    public void ATurnedPage_IsRecognizedUpright(int rotation)
    {
        var recognizer = new FakeRecognizer(new RecognizedLine("Hello", new RectangleF(20, 10, 30, 12)));
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, PdfPagesFile.Create(string.Empty, [(Scan, $"/Rotate {rotation}")]), Options(recognizer));
        Assert.AreEqual(rotation == 180 ? new SizeF(200, 100) : new SizeF(100, 200), recognizer.Size);
        AutoShape box = result.Slides[0].Shapes.Shapes.OfType<AutoShape>().Single();
        Assert.AreEqual("Hello", box.TextBody!.GetPlainText());
        var frame = PlacedRect.Of(box);
        Assert.AreEqual(20, frame.X, 1.5);
        Assert.AreEqual(16, frame.Y + (frame.Height / 2), 3);
        Assert.AreEqual(0, (box.Transform!.Rotation ?? default).Degrees, 0.01);
    }

    [TestMethod]
    [DataRow("q 90 0 0 100 0 0 cm BI /W 1 /H 1 /BPC 8 /CS /G ID x EI Q", DisplayName = "A small image")]
    [DataRow(Scan + "BT /F 10 Tf 3 Tr 10 10 Td (A) Tj ET", DisplayName = "Text that was recognized before")]
    [DataRow("0 0 200 100 re f", DisplayName = "A drawing")]
    public void OtherPages_AreNotRecognized(string content)
    {
        var recognizer = new FakeRecognizer(new RecognizedLine("Hello", new RectangleF(20, 10, 30, 12)));
        using var presentation = Presentation.Create();
        _ = PdfImporter.ImportPages(
            presentation, PdfPagesFile.Create(string.Empty, [(content, "/Resources << /Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >>")]), Options(recognizer));
        Assert.AreEqual(0, recognizer.Calls);
    }

    [TestMethod]
    public void AnswersThatMakeNoSense_AreLeftOut()
    {
        var recognizer = new FakeRecognizer(
            new RecognizedLine(" \r\n\u0001", new RectangleF(0, 0, 9, 9)),
            new RecognizedLine(null!, new RectangleF(0, 0, 9, 9)),
            null!,
            new RecognizedLine("NaN", new RectangleF(float.NaN, 0, 9, 9)),
            new RecognizedLine("Flat", new RectangleF(0, 0, 9, 0)),
            new RecognizedLine("Far", new RectangleF(1e9f, 1e9f, 9, 9)),
            new RecognizedLine("\u4F60\u597D \u0645 e\u0301", new RectangleF(20, 10, 50, 12)));
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, PdfPagesFile.Create(Scan), Options(recognizer));
        Assert.IsTrue(result.Slides[0].Shapes.Shapes.OfType<AutoShape>().Any(static box => box.TextBody!.GetPlainText().Contains("\u4F60\u597D", StringComparison.Ordinal)));

        recognizer.Lines = null;
        Assert.AreEqual(0, PdfImporter.ImportPages(presentation, PdfPagesFile.Create(Scan), Options(recognizer)).Report.Units[0].TextBoxes);
    }

    [TestMethod]
    public void TheText_IsLimited()
    {
        var recognizer = new FakeRecognizer(new RecognizedLine("Hello", new RectangleF(20, 10, 30, 12)), new RecognizedLine(new string('a', 50), new RectangleF(20, 40, 150, 12)));
        using var presentation = Presentation.Create();
        PdfImportOptions options = Options(recognizer);
        PdfImportResult result = PdfImporter.ImportPages(presentation, PdfPagesFile.Create(Scan), options with { Limits = options.Limits with { MaxGlyphsPerPage = 20 } });
        Assert.AreEqual((1, 1), (result.Report.Units[0].TextBoxes, result.Report.DiagnosticCounts["PS3119"]));
    }

    [TestMethod]
    public void ARecognizerThatFails_LeavesThePresentationAsItWas()
    {
        var recognizer = new FakeRecognizer() { Failure = new InvalidOperationException("No model.") };
        using var presentation = Presentation.Create();
        InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() => PdfImporter.ImportPages(presentation, PdfPagesFile.Create(Scan), Options(recognizer)));
        Assert.AreSame(recognizer.Failure, thrown);
        Assert.IsEmpty(presentation.Slides);
    }

    // A recognizer that continues on the thread that called it would wait for this thread for ever.
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void AThreadWithAContext_IsNotBlocked()
    {
        var recognizer = new FakeRecognizer(new RecognizedLine("Hello", new RectangleF(20, 10, 30, 12))) { IsSlow = true };
        SynchronizationContext? before = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(new DeafContext());
            using var presentation = Presentation.Create();
            Assert.AreEqual(1, PdfImporter.ImportPages(presentation, PdfPagesFile.Create(Scan), Options(recognizer)).Report.Units[0].TextBoxes);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    private readonly record struct PlacedRect(double X, double Y, double Width, double Height)
    {
        public static PlacedRect Of(Shape shape)
        {
            (Point2D offset, Size2D extent) = (shape.Transform!.Offset!.Value, shape.Transform.Extent!.Value);
            return new PlacedRect(offset.X.Emu / 12_700.0, offset.Y.Emu / 12_700.0, extent.Width.Emu / 12_700.0, extent.Height.Emu / 12_700.0);
        }
    }

    // Never runs what it gets.
    private sealed class DeafContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
        }
    }

    private sealed class FakeRecognizer(params RecognizedLine[] lines) : ITextRecognizer
    {
        public IReadOnlyList<RecognizedLine>? Lines { get; set; } = lines;

        public Exception? Failure { get; init; }

        public bool IsSlow { get; init; }

        public int Calls { get; private set; }

        public byte[] Page { get; private set; } = [];

        public SizeF Size { get; private set; }

        public string? Language { get; private set; }

        public async ValueTask<IReadOnlyList<RecognizedLine>> RecognizeAsync(ReadOnlyMemory<byte> pagePng, SizeF pageSizePoints, string? languageHint, CancellationToken ct)
        {
            (Calls, Page, Size, Language) = (Calls + 1, pagePng.ToArray(), pageSizePoints, languageHint);
            if (IsSlow)
            {
                await Task.Yield();
            }

            return Failure is null ? Lines! : throw Failure;
        }
    }
}
