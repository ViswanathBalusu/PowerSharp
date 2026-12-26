// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.RichText;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests;

/// <summary>T27.03.04: the entry points.</summary>
[TestClass]
public sealed class PdfExportTests
{
    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void SaveAsPdf_WithoutOptions_WritesEverySlideAndLeavesThePresentationAlone()
    {
        using Presentation deck = TestDeck.Create(3);
        long version = deck.Version;
        using var output = new MemoryStream();
        PdfExportResult result = deck.SaveAsPdf(output);

        Assert.AreEqual(version, deck.Version);
        Assert.IsTrue(output.CanWrite);
        Assert.StartsWith("%PDF-1.7", TestDeck.ExportedPdfText(output.ToArray()));
        Assert.AreEqual("pdf", result.Summary.Format);
        Assert.AreEqual(3, result.Summary.PageCount);
        Assert.AreEqual(output.Length, result.Summary.BytesWritten);
        Assert.AreEqual(PdfCompliance.Pdf17, result.Compliance);
        Assert.AreEqual(16, result.FileId.Length);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-LYT-401")]
    public void SaveAsPdf_DeckLoadedWithAMemoryFont_IsWrittenWithIt_AndTheFontsOfTheOptionsWin()
    {
        using var created = Presentation.Create();
        _ = created.Slides.Add(created.Layouts[^1]).Shapes.Shapes.AddTextBox(TestDeck.Box(10, 10, 300, 40), "ABBA");
        using var stream = new MemoryStream();
        created.Save(stream, DocumentFormat.Pptx);
        using var deck = Presentation.Load(stream.ToArray(), new LoadOptions { Fonts = OnlyFont("Loaded") });

        string loaded = TestDeck.ExportedPdfText(TestDeck.Export(deck).File);
        string given = TestDeck.ExportedPdfText(TestDeck.Export(deck, TestDeck.Plain with { Rendering = new RenderOptions { Fonts = OnlyFont("Given") } }).File);

        Assert.Contains("+Loaded", loaded);
        Assert.Contains("+Given", given);
        Assert.DoesNotContain("+Loaded", given);
    }

    private static FontOptions OnlyFont(string family)
    {
        return new FontOptions
        {
            Sources = new FontSources { IncludeSystemFonts = false, MemoryFonts = [Fonts.SyntheticTrueTypeFont.Build(postScriptName: family, family: family)] },
            DefaultRegularFont = family,
        };
    }

    /// <summary>An EMF of a slide is drawn with paths, or as an image of 100 x 50 points at 144 DPI.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SaveAsPdf_MetafileOfASlide_IsVectorsOrPixels(bool asPixels)
    {
        using Presentation deck = TestDeck.Create(1);
        ImageReference picture = deck.Images.Add(TestMetafile.Create()).Reference;
        _ = deck.Slides[0].Shapes.Shapes.AddPicture(picture, TestDeck.Box(20, 30, 100, 50), PictureFit.Stretch);

        (byte[] file, _) = TestDeck.Export(deck, TestDeck.Plain with { Images = new PdfImageOptions { MetafilesAsPng = asPixels, MetafileRasterDpi = 144f } });

        Assert.AreEqual(asPixels, TestDeck.ExportedPdfText(file).Contains("/Subtype/Image/Width 200/Height 100", StringComparison.Ordinal));
    }

    [TestMethod]
    public void SaveAsPdf_PlainFile_HasNoBrokenReference()
    {
        using Presentation deck = TestDeck.Create(3);
        (byte[] file, _) = TestDeck.Export(deck);
        Assert.AreEqual(3, TestDeck.CountPages(file));
        ReachabilityCheck.AssertAllReachable(file);
    }

    [TestMethod]
    public void SaveAsPdf_StreamThatCannotSeek_GetsTheSameBytes()
    {
        using Presentation deck = TestDeck.Create(2);
        using var expected = new MemoryStream();
        _ = deck.SaveAsPdf(expected);
        using var target = new MemoryStream();
        using (var output = new RecordingStream(target))
        {
            _ = deck.SaveAsPdf(output);
        }

        CollectionAssert.AreEqual(expected.ToArray(), target.ToArray());
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(8)]
    public void SaveAsPdf_InParallel_GivesTheSameBytes(int degree)
    {
        using Presentation deck = TestDeck.Create(12);
        (byte[] sequential, _) = TestDeck.Export(deck, new PdfExportOptions());
        (byte[] parallel, _) = TestDeck.Export(deck, new PdfExportOptions { Runtime = new ExportRuntimeOptions { MaxDegreeOfParallelism = degree } });
        CollectionAssert.AreEqual(sequential, parallel);
    }

    [TestMethod]
    public async Task SaveAsPdfAsync_WritesTheSameBytesWithAsynchronousCallsOnly()
    {
        using Presentation deck = TestDeck.Create(3);
        (byte[] expected, _) = TestDeck.Export(deck, new PdfExportOptions());
        using var target = new MemoryStream();
        using var output = new RecordingStream(target);
        PdfExportResult result = await deck.SaveAsPdfAsync(output, ct: TestContext.CancellationToken);

        CollectionAssert.AreEqual(expected, target.ToArray());
        Assert.AreEqual(expected.Length, result.Summary.BytesWritten);
        Assert.AreEqual(0, output.SynchronousWrites);
        Assert.IsFalse(output.IsClosed);
    }

    [TestMethod]
    public async Task SaveAsPdfAsync_DoesNotHoldTheFileUntilTheEnd()
    {
        // Each page has more content than the buffer of 16 KiB that the writer has.
        using Presentation deck = TestDeck.Create(4);
        foreach (Slide slide in deck.Slides)
        {
            for (int i = 0; i < 600; i++)
            {
                _ = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestDeck.Box(i, i / 2.0, 20, 10));
            }
        }

        using var target = new MemoryStream();
        using var output = new RecordingStream(target);
        // The structure tree is written after the last page (FR-PDF-040), so it is left out here.
        PdfExportOptions options = TestDeck.Plain with { Accessibility = new PdfAccessibilityOptions { Tagged = false } };
        _ = await deck.SaveAsPdfAsync(output, options, TestContext.CancellationToken);
        Assert.IsGreaterThanOrEqualTo(4, output.AsynchronousWrites);
        Assert.IsLessThan(target.Length / 2, output.LargestWrite);
    }

    [TestMethod]
    public void Path_ReplacesTheFileWhenTheExportIsComplete()
    {
        using Presentation deck = TestDeck.Create(1);
        using var directory = new TemporaryDirectory();
        string path = Path.Combine(directory.Path, "deck.pdf");
        File.WriteAllText(path, "old");
        PdfExportResult result = deck.SaveAsPdf(path);

        Assert.AreEqual(result.Summary.BytesWritten, new FileInfo(path).Length);
        Assert.HasCount(1, Directory.GetFiles(directory.Path));
    }

    [TestMethod]
    public void Path_FailedExport_LeavesTheOldFileAndNoOther()
    {
        using Presentation deck = TestDeck.Create(3);
        using var directory = new TemporaryDirectory();
        string path = Path.Combine(directory.Path, "deck.pdf");
        File.WriteAllText(path, "old");

        // Cancelled when the second page is written, after the first bytes are in the temporary file.
        using var source = new CancellationTokenSource();
        int filesDuringExport = 0;
        var progress = new CallbackProgress(value =>
        {
            if (value is { Phase: ExportProgress.WritePhase, PagesDone: 2 })
            {
                filesDuringExport = Directory.GetFiles(directory.Path).Length;
                source.Cancel();
            }
        });
        _ = Assert.Throws<OperationCanceledException>(
            () => deck.SaveAsPdf(path, new PdfExportOptions { Runtime = new ExportRuntimeOptions { Progress = progress } }, source.Token));

        Assert.AreEqual(2, filesDuringExport);
        Assert.HasCount(1, Directory.GetFiles(directory.Path));
        Assert.AreEqual("old", File.ReadAllText(path));
    }

    [TestMethod]
    public async Task Cancellation_LeavesTheStreamOpen()
    {
        using Presentation deck = TestDeck.Create(2);
        using var output = new MemoryStream();
        var cancelled = new CancellationToken(canceled: true);
        _ = Assert.Throws<OperationCanceledException>(() => deck.SaveAsPdf(output, ct: cancelled));
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await deck.SaveAsPdfAsync(output, ct: cancelled));
        Assert.AreEqual(0, output.Length);
        Assert.IsTrue(output.CanWrite);
    }

    [TestMethod]
    public void Progress_IsReportedForEveryPageAndOnceForTheEnd()
    {
        using Presentation deck = TestDeck.Create(2);
        var seen = new List<string>();
        var progress = new CallbackProgress(value => seen.Add(value.Phase + value.PagesDone + "/" + value.PageCount));
        _ = TestDeck.Export(deck, new PdfExportOptions { Runtime = new ExportRuntimeOptions { Progress = progress } });
        Assert.AreEqual("scene1/2 write1/2 scene2/2 write2/2 fonts2/2 finish2/2", string.Join(' ', seen));
    }

    [TestMethod]
    public void Slide_IsThePageOfTheDeckWithOnlyThatSlide()
    {
        using Presentation deck = TestDeck.Create(3);
        (byte[] expected, _) = TestDeck.Export(deck, TestDeck.Plain with { Pages = ExportPageSelection.FromPositions(2) });
        using var output = new MemoryStream();
        PdfExportResult result = deck.Slides[1].SaveAsPdf(output, TestDeck.Plain);

        Assert.AreEqual(1, result.Summary.PageCount);
        CollectionAssert.AreEqual(expected, output.ToArray());
    }

    [TestMethod]
    public void Slide_ThatIsHidden_IsExported()
    {
        using Presentation deck = TestDeck.Create(2);
        deck.Slides[1].Hidden = true;
        using var output = new MemoryStream();
        Assert.AreEqual(1, deck.Slides[1].SaveAsPdf(output).Summary.PageCount);
    }

    [TestMethod]
    public void Slide_DropsLinksToOtherSlides()
    {
        using Presentation deck = TestDeck.Create(4);
        ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        shapes[^1].ClickAction = Hyperlink.ToSlide(deck.Slides[2]);
        Run run = ((AutoShape)shapes[^2]).TextBody!.Paragraphs[0].Runs.First();
        run.Properties.ClickHyperlink = Hyperlink.ToSlide(deck.Slides[1]);

        using var output = new MemoryStream();
        PdfExportResult alone = deck.Slides[0].SaveAsPdf(output);
        IEnumerable<string?> targets = Of(alone, "PS2721").Select(static item => item.Arguments.Single(static argument => argument.Key == "target").Value).Order(StringComparer.Ordinal);
        Assert.AreEqual("2 3", string.Join(' ', targets));
        Assert.IsTrue(Of(alone, "PS2721").All(static item => item.Severity == DiagnosticSeverity.Info));

        // With the slides that the links name, nothing is dropped; with one of them, one link is.
        Assert.IsEmpty(Of(TestDeck.Export(deck).Result, "PS2721"));
        PdfExportOptions some = new() { Pages = ExportPageSelection.FromPositions(1, 3) };
        Assert.HasCount(1, Of(TestDeck.Export(deck, some).Result, "PS2721"));
        Assert.IsEmpty(Of(TestDeck.Export(deck, some with { Navigation = new PdfNavigationOptions { Links = false } }).Result, "PS2721"));
    }

    [TestMethod]
    [DataRow("pdf-1.4", "%PDF-1.4")]
    [DataRow("pdf-1.5", "%PDF-1.5")]
    [DataRow("pdf-2.0", "%PDF-2.0")]
    public void Version_IsThatOfTheOptions(string compliance, string header)
    {
        using Presentation deck = TestDeck.Create(1);
        (byte[] file, PdfExportResult result) = TestDeck.Export(deck, new PdfExportOptions { Compliance = PdfCompliance.Parse(compliance) });
        Assert.StartsWith(header, TestDeck.ExportedPdfText(file));
        Assert.AreEqual(compliance, result.Compliance.ToString());
    }

    [TestMethod]
    public void Encryption_RaisesTheVersionOfTheResult()
    {
        using Presentation deck = TestDeck.Create(1);
        using var password = SecretValue.FromChars("secret-word");
        (byte[] file, PdfExportResult result) = TestDeck.Export(
            deck,
            TestDeck.Plain with { Compliance = PdfCompliance.Pdf14, Encryption = new PdfEncryptionOptions { UserPassword = password } });

        string text = TestDeck.ExportedPdfText(file);
        Assert.StartsWith("%PDF-1.7", text);
        Assert.Contains("/Encrypt ", text);
        Assert.AreEqual(PdfVersion.Pdf17, result.Compliance.Version);
        Assert.HasCount(1, Adjusted(result, "Version"));
        Assert.IsFalse(result.Summary.Diagnostics.Any(static item => item.Message.Contains("secret-word", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Metadata_ComesFromTheDeckAndTheOptions()
    {
        using Presentation deck = TestDeck.Create(1);
        deck.Properties.Core.Title = "Deck title";
        deck.Properties.Core.Subject = "Deck subject";
        (byte[] file, _) = TestDeck.Export(deck, TestDeck.Plain with { Metadata = new PdfMetadataOptions { Title = "Own title", Language = "de-DE" } });

        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains("/Title(Own title)", text);
        Assert.Contains("/Subject(Deck subject)", text);
        Assert.Contains("/Lang(de-DE)", text);
        Assert.Contains("/DisplayDocTitle true", text);
        Assert.Contains("/Type/Metadata/Subtype/XML", text);
        Assert.DoesNotContain("Deck title", text);

        (file, _) = TestDeck.Export(deck, TestDeck.Plain with { Metadata = new PdfMetadataOptions { WriteXmp = false } });
        Assert.DoesNotContain("/Type/Metadata", TestDeck.ExportedPdfText(file));
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        using Presentation deck = TestDeck.Create(1);
        using var closed = new MemoryStream();
        closed.Dispose();
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ((Presentation)null!).SaveAsPdf(Stream.Null));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ((Slide)null!).SaveAsPdf(Stream.Null));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => deck.SaveAsPdf((Stream)null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => deck.SaveAsPdf((string)null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => deck.SaveAsPdf(closed));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PdfExport.ResolveProfile(null!));
        _ = Assert.Throws<ArgumentException>(() => new PdfPageExporter(new PdfExportOptions { Images = new PdfImageOptions { JpegQuality = 0 } }));
    }

    [TestMethod]
    public async Task PageExporter_WritesTheSameFile()
    {
        using Presentation deck = TestDeck.Create(2);
        (byte[] expected, _) = TestDeck.Export(deck);
        var exporter = new PdfPageExporter(TestDeck.Plain);
        _ = Assert.IsInstanceOfType<IPageExporter>(exporter);
        Assert.AreEqual("pdf", exporter.Format);
        using var synchronous = new MemoryStream();
        exporter.Export(deck, synchronous);
        using var asynchronous = new MemoryStream();
        await exporter.ExportAsync(deck, asynchronous, TestContext.CancellationToken);
        CollectionAssert.AreEqual(expected, synchronous.ToArray());
        CollectionAssert.AreEqual(expected, asynchronous.ToArray());
    }

    internal static List<Diagnostic> Of(PdfExportResult result, string code)
    {
        return [.. result.Summary.Diagnostics.Where(item => item.Code.ToString() == code)];
    }

    internal static List<Diagnostic> Adjusted(PdfExportResult result, string setting)
    {
        return [.. Of(result, "PS2702").Where(item => item.Arguments.Any(argument => argument.Key == "setting" && argument.Value == setting))];
    }

    private sealed class CallbackProgress(Action<ExportProgress> callback) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value)
        {
            callback(value);
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("powersharp-pdf-").FullName;

        public void Dispose()
        {
            Directory.Delete(Path, recursive: true);
        }
    }

    private sealed class RecordingStream(MemoryStream target) : Stream
    {
        public int SynchronousWrites { get; private set; }

        public int AsynchronousWrites { get; private set; }

        public int LargestWrite { get; private set; }

        public bool IsClosed { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
            SynchronousWrites++;
        }

        public override Task FlushAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            SynchronousWrites++;
            target.Write(buffer, offset, count);
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            AsynchronousWrites++;
            LargestWrite = Math.Max(LargestWrite, buffer.Length);
            target.Write(buffer.Span);
            return ValueTask.CompletedTask;
        }

        protected override void Dispose(bool disposing)
        {
            IsClosed = true;
            base.Dispose(disposing);
        }
    }
}
