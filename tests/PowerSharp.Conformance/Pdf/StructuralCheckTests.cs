// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf;
using PowerSharp.Import.Pdf;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Pdf;

/// <summary>
/// The structure of exported files read by two others than the writer (T27.24.04, spec 27 TR-PDF-003): <c>qpdf --check</c>, and the parser of the
/// PDF import, which must open the file without a repair, find every page and report no fault.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-PDF-003")]
public sealed class StructuralCheckTests
{
    private static readonly Dictionary<string, PdfExportOptions> s_forms = new(StringComparer.Ordinal)
    {
        ["1.7 packed"] = new PdfExportOptions(),
        ["1.4 classic"] = new PdfExportOptions { Compliance = PdfCompliance.Pdf14 },
        ["2.0 packed"] = new PdfExportOptions { Compliance = PdfCompliance.Pdf20 },
        ["2.0 classic"] = new PdfExportOptions { Compliance = PdfCompliance.Pdf20, Compression = new PdfCompressionOptions { ObjectStreams = false } },
        ["PDF/A-1b"] = new PdfExportOptions { Compliance = PdfCompliance.PdfA1b },
        ["PDF/A-2b"] = new PdfExportOptions { Compliance = PdfCompliance.PdfA2b },
        ["PDF/A-3a with PDF/UA-1"] = new PdfExportOptions { Compliance = PdfCompliance.Parse("pdfa-3a+pdfua-1") },
    };

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<string> Forms => s_forms.Keys;

    public static IEnumerable<string> Files()
    {
        return VeraPdfTests.Files();
    }

    [TestMethod]
    [DynamicData(nameof(Forms))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void BuiltDeck_InEveryForm_IsReadByQpdfAndTheImport(string form)
    {
        using Presentation deck = PdfUaTests.RichDeck();

        Check(deck, s_forms[form], form);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void DeckOfTheCorpus_IsReadByQpdfAndTheImport(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        Presentation presentation;
        try
        {
            presentation = Presentation.Load(file.ReadAllBytes());
        }
        catch (Exception exception) when (exception is NotSupportedException or PowerSharpException)
        {
            Assert.Inconclusive(id + " cannot be loaded yet: " + exception.Message);
            return;
        }

        using (presentation)
        {
            if (presentation.Slides.Count == 0)
            {
                Assert.Inconclusive(id + " has no slides.");
            }

            Check(presentation, s_forms["1.7 packed"], id);
            Check(presentation, s_forms["2.0 classic"], id);
        }
    }

    // The control: a file whose cross-reference offsets are wrong is reported by both readers.
    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void DamagedFile_IsReportedByBothReaders()
    {
        using Presentation deck = PdfUaTests.RichDeck();
        byte[] file = Export(deck, s_forms["2.0 classic"], out _);
        byte[] shifted = [.. file.AsSpan(0, 9), .. "%shift\n"u8, .. file.AsSpan(9)];

        Assert.IsTrue(Read(shifted, out _).Repaired);
        Assert.IsNotNull(Qpdf.Check(shifted));
    }

    private void Check(Presentation deck, PdfExportOptions options, string name)
    {
        byte[] file = Export(deck, options, out int pages);

        PdfSourceInfo info = Read(file, out IReadOnlyList<Diagnostic> faults);
        Assert.IsFalse(info.Repaired, name + " was repaired.");
        Assert.AreEqual(pages, info.PageCount, name);
        Assert.IsEmpty(faults, name + ": " + string.Join("; ", faults.Take(5).Select(static fault => fault.Code + " " + fault.Message)));
        if (Qpdf.IsAvailable)
        {
            Assert.IsNull(Qpdf.Check(file), name);
        }
        else
        {
            TestContext.WriteLine("qpdf is not installed: only the parser of the import read the file.");
        }
    }

    private byte[] Export(Presentation deck, PdfExportOptions options, out int pages)
    {
        using var output = new MemoryStream();
        PdfExportResult result = deck.SaveAsPdf(
            output,
            options with
            {
                Pages = ExportPageSelection.All with { IncludeHidden = true },
                Metadata = new PdfMetadataOptions { Title = "Structure", Language = "en-US" },
                Images = new PdfImageOptions { SufficientResolution = 96, RasterIslandDpi = 96 },
            },
            TestContext.CancellationToken);
        pages = result.Summary.PageCount;
        return output.ToArray();
    }

    internal static PdfSourceInfo Read(byte[] file, out IReadOnlyList<Diagnostic> faults)
    {
        var sink = new CollectingDiagnosticsSink();
        PdfSourceInfo info = PdfImporter.Inspect(new MemoryStream(file, writable: false), new PdfInspectOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        faults = [.. sink.Diagnostics.Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)];
        return info;
    }
}
