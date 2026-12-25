// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Conversion.Tests.Queries;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FormatDispatchTests
{
    public static IEnumerable<object[]> Formats => Enum.GetValues<ExportFormat>().Select(static format => new object[] { format });

    [TestMethod]
    [Requirement("FR-LOW-005")]
    [DynamicData(nameof(Formats))]
    public void EveryFormat_IsWrittenByItsWriter(ExportFormat format)
    {
        using Presentation presentation = Deck(slides: 2);
        var output = new MemoryExportOutput();
        var target = new DispatchTarget(output, "deck" + ExportFormats.GetDefaultExtension(format), DiagnosticsSinks.Null)
        {
            NameOf = (_, position) => $"slide{position}{ExportFormats.GetDefaultExtension(format)}",
        };
        DispatchResult result = FormatDispatch.Write(presentation, format, [1, 2], target, new ConvertOptions(), CancellationToken.None);

        Assert.AreEqual(2, result.PageCount, format.ToString());
        byte[][] files = [.. output.Files.Select(static file => file.Value.ToArray())];
        int expected = ExportFormats.GetKind(format) == ExportFormatKind.PerSlide ? 2 : 1;
        Assert.IsGreaterThanOrEqualTo(expected, files.Length, format.ToString());
        Assert.IsTrue(StartsAsItsFormat(format, files[0]), format.ToString());
        if (ExportFormats.GetKind(format) == ExportFormatKind.Document)
        {
            using var loaded = Presentation.Load(new MemoryStream(files[0], writable: false));

            // A slide show and a template of the binary format differ from a presentation in the name of the file only.
            DocumentFormat expectedFormat = format is ExportFormat.Pps or ExportFormat.Pot ? DocumentFormat.Ppt : ExportFormats.ToDocumentFormat(format);
            Assert.AreEqual(expectedFormat, loaded.SourceFormat);
            Assert.HasCount(2, loaded.Slides);
            Assert.Contains("text of slide 2", TextFormatters.ToPlainText([.. PresentationText.Extract(loaded).Slides]));
        }
    }

    [TestMethod]
    [DataRow(ExportFormat.Ppt)]
    [DataRow(ExportFormat.Odp)]
    [Requirement("FR-LOW-005")]
    public void AChart_InAFormatWithoutCharts_IsALossThatIsSaid(ExportFormat format)
    {
        using Presentation presentation = Deck(slides: 2);
        _ = presentation.Slides[1].Shapes.Shapes.AddChart(
            ChartType.Funnel, new Rect2D(Length.FromCentimeters(2), Length.FromCentimeters(6), Length.FromCentimeters(8), Length.FromCentimeters(5)));
        var output = new MemoryExportOutput();
        var sink = new CollectingDiagnosticsSink();

        _ = FormatDispatch.Write(presentation, format, [2], new DispatchTarget(output, "a" + ExportFormats.GetDefaultExtension(format), sink), new ConvertOptions { Slides = SlideSelection.Range(2, 2) }, CancellationToken.None);

        using var loaded = Presentation.Load(new MemoryStream(output.Files.Single().Value.ToArray(), writable: false));
        Assert.HasCount(1, loaded.Slides);
        if (format == ExportFormat.Ppt)
        {
            Assert.HasCount(1, loaded.Slides[0].Shapes.Shapes.OfType<PictureFrame>());
        }

        Assert.IsTrue(sink.Diagnostics.Any(diagnostic => diagnostic.Code.ToString() == (format == ExportFormat.Ppt ? "PS2245" : "PS2348")), string.Join('\n', sink.Diagnostics));
    }

    [TestMethod]
    [Requirement("FR-LOW-023")]
    public void HiddenSlides_StayInDocuments_AndAreLeftOutElsewhere()
    {
        using Presentation presentation = Deck(slides: 3);
        presentation.Slides[1].Hidden = true;
        var options = new ConvertOptions();

        CollectionAssert.AreEqual((int[])[1, 2, 3], FormatDispatch.Select(presentation, ExportFormat.Pptx, options).ToArray());
        CollectionAssert.AreEqual((int[])[1, 3], FormatDispatch.Select(presentation, ExportFormat.Pdf, options).ToArray());
        CollectionAssert.AreEqual((int[])[1, 3], FormatDispatch.Select(presentation, ExportFormat.Text, options).ToArray());
        CollectionAssert.AreEqual((int[])[1, 2, 3], FormatDispatch.Select(presentation, ExportFormat.Png, options with { IncludeHidden = true }).ToArray());
        CollectionAssert.AreEqual((int[])[3], FormatDispatch.Select(presentation, ExportFormat.Pptx, options with { Slides = SlideSelection.Range(3, null) }).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LOW-023")]
    public void TheSelection_ReachesMarkdownAndText()
    {
        using Presentation presentation = Deck(slides: 3);
        presentation.Slides[1].Hidden = true;

        Assert.AreEqual("slide 2 slide 3", Texts(ExportFormat.Markdown, 2, 3));
        Assert.AreEqual("slide 1", Texts(ExportFormat.Markdown, 1));
        Assert.AreEqual("slide 2", Texts(ExportFormat.Text, 2));

        string Texts(ExportFormat format, params int[] positions)
        {
            var output = new MemoryExportOutput();
            _ = FormatDispatch.Write(presentation, format, positions, new DispatchTarget(output, "a.md", DiagnosticsSinks.Null), new ConvertOptions(), CancellationToken.None);
            string text = Encoding.UTF8.GetString(output.Files.Single().Value.ToArray());
            return string.Join(' ', Enumerable.Range(1, 3).Select(static n => "slide " + n).Where(name => text.Contains("text of " + name, StringComparison.Ordinal)));
        }
    }

    [TestMethod]
    [Requirement("FR-LOW-023")]
    public void WithoutASlide_AFormatWithPagesIsRefused()
    {
        using Presentation presentation = Deck(slides: 1);
        var target = new DispatchTarget(new MemoryExportOutput(), "a.pdf", DiagnosticsSinks.Null);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => FormatDispatch.Write(presentation, ExportFormat.Pdf, [], target, new ConvertOptions(), CancellationToken.None));
    }

    internal static Presentation Deck(int slides)
    {
        (Presentation presentation, Slide first) = QueryDeck.Blank();
        _ = QueryDeck.Text(first, "text of slide 1", 100_000, 100_000);
        for (int i = 2; i <= slides; i++)
        {
            Slide slide = QueryDeck.AddSlide(presentation);
            _ = QueryDeck.Text(slide, "text of slide " + i, 100_000, 100_000);
        }

        return presentation;
    }

    private static bool StartsAsItsFormat(ExportFormat format, byte[] bytes)
    {
        string text = Encoding.Latin1.GetString(bytes, 0, Math.Min(bytes.Length, 4096));
        return format switch
        {
            ExportFormat.PptxFlatXml => text.Contains("pkg:package", StringComparison.Ordinal),
            ExportFormat.Odp => text.StartsWith("PK", StringComparison.Ordinal) && text[30..].StartsWith("mimetypeapplication/vnd.oasis.opendocument.presentationPK", StringComparison.Ordinal),
            ExportFormat.Otp => text.StartsWith("PK", StringComparison.Ordinal) && text[30..].StartsWith("mimetypeapplication/vnd.oasis.opendocument.presentation-templatePK", StringComparison.Ordinal),
            ExportFormat.Fodp => text.Contains("<office:document ", StringComparison.Ordinal) && text.Contains("application/vnd.oasis.opendocument.presentation\"", StringComparison.Ordinal),
            ExportFormat.Pdf => text.StartsWith("%PDF-", StringComparison.Ordinal),
            ExportFormat.Xps => Entries(bytes).Any(static name => name.EndsWith(".fdseq", StringComparison.OrdinalIgnoreCase)),
            ExportFormat.Tiff or ExportFormat.TiffPerSlide => text.StartsWith("II*\0", StringComparison.Ordinal),
            ExportFormat.Gif or ExportFormat.GifPerSlide => text.StartsWith("GIF89a", StringComparison.Ordinal),
            ExportFormat.Html or ExportFormat.Html5 => text.StartsWith("<!DOCTYPE html>", StringComparison.OrdinalIgnoreCase),
            ExportFormat.Markdown => text.StartsWith("# ", StringComparison.Ordinal),
            ExportFormat.Xaml => text.Contains("<Canvas", StringComparison.Ordinal),
            ExportFormat.Png => text.StartsWith("\u0089PNG", StringComparison.Ordinal),
            ExportFormat.Jpeg => text.StartsWith("\u00FF\u00D8", StringComparison.Ordinal),
            ExportFormat.Bmp => text.StartsWith("BM", StringComparison.Ordinal),
            ExportFormat.Svg => text.Contains("<svg", StringComparison.Ordinal),
            ExportFormat.Emf => text.StartsWith("\u0001\0\0\0", StringComparison.Ordinal),
            ExportFormat.Text => text.Contains("text of slide 1", StringComparison.Ordinal),
            ExportFormat.Ppt or ExportFormat.Pps or ExportFormat.Pot => bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0]),
            _ => Entries(bytes).Contains("ppt/presentation.xml"),
        };
    }

    private static string[] Entries(byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        return [.. zip.Entries.Select(static entry => entry.FullName)];
    }
}
