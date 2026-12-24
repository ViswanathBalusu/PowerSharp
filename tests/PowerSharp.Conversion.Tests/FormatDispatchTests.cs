// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Conversion.Tests.Queries;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FormatDispatchTests
{
    [TestMethod]
    [Requirement("FR-LOW-005")]
    public void EveryFormat_IsWrittenByItsWriter_OrNamesThePackageThatWillWriteIt()
    {
        using Presentation presentation = Deck(slides: 2);
        foreach (ExportFormat format in Enum.GetValues<ExportFormat>())
        {
            var output = new MemoryExportOutput();
            var target = new DispatchTarget(output, "deck" + ExportFormats.GetDefaultExtension(format), DiagnosticsSinks.Null)
            {
                NameOf = (_, position) => $"slide{position}{ExportFormats.GetDefaultExtension(format)}",
            };
            try
            {
                DispatchResult result = FormatDispatch.Write(presentation, format, [1, 2], target, new ConvertOptions(), CancellationToken.None);

                Assert.AreEqual(2, result.PageCount, format.ToString());
                byte[][] files = [.. output.Files.Select(static file => file.Value.ToArray())];
                int expected = ExportFormats.GetKind(format) == ExportFormatKind.PerSlide ? 2 : 1;
                Assert.IsGreaterThanOrEqualTo(expected, files.Length, format.ToString());
                Assert.IsTrue(StartsAsItsFormat(format, files[0]), format.ToString());
            }
            catch (FeatureNotSupportedException exception)
            {
                Assert.IsTrue(format is ExportFormat.Ppt or ExportFormat.Pps or ExportFormat.Pot, format + ": " + exception.Message);
                Assert.Contains("The package PowerSharp cannot write the format " + format, exception.Message);
            }
        }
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
            _ => Entries(bytes).Contains("ppt/presentation.xml"),
        };
    }

    private static string[] Entries(byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        return [.. zip.Entries.Select(static entry => entry.FullName)];
    }
}
