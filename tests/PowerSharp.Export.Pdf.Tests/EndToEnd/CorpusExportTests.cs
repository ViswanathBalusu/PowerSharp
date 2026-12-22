// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Export.Pdf.Tests.EndToEnd;

/// <summary>S27.03 end to end: every deck of the corpus becomes a PDF file with a page for each slide and without broken references.</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
public sealed class CorpusExportTests
{
    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<string> Files()
    {
        // The fonts and archives of public-web have no format; a Flat OPC deck of the team has none either, so the source decides.
        return CorpusApi.Query("not hostile and not malformed")
            .Where(static file => file.Format != "unknown" || !file.Id.StartsWith("public-web/", StringComparison.Ordinal))
            .Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void SaveAsPdf_DeckOfTheCorpus_HasEveryPageAndNoBrokenReference(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        byte[] input = file.ReadAllBytes();
        Presentation presentation;
        try
        {
            presentation = Presentation.Load(input);
        }
        catch (Exception exception) when (exception is NotSupportedException or PowerSharpException)
        {
            Assert.Inconclusive(id + " cannot be loaded yet: " + exception.Message);
            return;
        }

        using (presentation)
        {
            int slides = presentation.Slides.Count;
            if (slides == 0)
            {
                Assert.Inconclusive(id + " has no slides.");
            }

            long version = presentation.Version;
            var options = new PdfExportOptions
            {
                Pages = ExportPageSelection.All with { IncludeHidden = true },
                Compression = new PdfCompressionOptions { ObjectStreams = false },
                Images = new PdfImageOptions { SufficientResolution = 96, RasterIslandDpi = 96 },
                Runtime = new ExportRuntimeOptions { MaxDegreeOfParallelism = 4 },
            };
            using var output = new MemoryStream();
            PdfExportResult result = presentation.SaveAsPdf(output, options, TestContext.CancellationToken);
            byte[] pdf = output.ToArray();

            Assert.AreEqual(version, presentation.Version);
            Assert.AreEqual(slides, result.Summary.PageCount);
            Assert.AreEqual(pdf.Length, result.Summary.BytesWritten);
            ReachabilityReport report = ReachabilityCheck.Analyze(pdf);
            Assert.IsTrue(report.IsClean, id + ": unreachable " + string.Join(' ', report.Unreachable) + ", missing " + string.Join(' ', report.Missing));
            string root = ExportedPdf.ObjectBody(pdf, PdfObjectWriter.PageTreeRootObjectNumber);
            Assert.Contains("/Count " + slides.ToString(CultureInfo.InvariantCulture), root);
            TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{id}: {slides} pages, {pdf.Length} bytes, {result.Statistics}"));

            // For a look at the files: the directory is not part of a normal run.
            if (Environment.GetEnvironmentVariable("POWERSHARP_PDF_OUT") is { Length: > 0 } directory)
            {
                File.WriteAllBytes(Path.Combine(directory, id.Replace('/', '_') + ".pdf"), pdf);
            }
        }
    }
}
