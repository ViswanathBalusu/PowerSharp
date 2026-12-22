// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Export.Pdf.Tests.Profiles;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Export.Pdf.Tests.EndToEnd;

/// <summary>S27.15 and S27.16 end to end: a deck of the corpus becomes a file that meets the standard it claims, or no file.</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
public sealed class CorpusProfileTests
{
    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    // All profiles for a run by hand; the normal run has the strictest level that does not depend on the content of each part.
    private static string[] Profiles => (Environment.GetEnvironmentVariable("POWERSHARP_PDF_PROFILES") ?? "pdfa-1b,pdfa-2u").Split(',');

    [TestMethod]
    [DynamicData(nameof(CorpusExportTests.Files), typeof(CorpusExportTests))]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void SaveAsPdf_DeckOfTheCorpusWithAProfile_MeetsItOrFails(string id)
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
            if (presentation.Slides.Count == 0)
            {
                Assert.Inconclusive(id + " has no slides.");
            }

            foreach (string profile in Profiles)
            {
                Check(presentation, id, profile);
            }
        }
    }

    private void Check(Presentation presentation, string id, string profile)
    {
        var compliance = PdfCompliance.Parse(profile);
        bool needsMeaning = compliance.PdfUa != PdfUaPart.None || compliance.PdfA is PdfAPart.A1a or PdfAPart.A2a or PdfAPart.A3a;
        var options = new PdfExportOptions
        {
            Compliance = compliance,

            // What the author of a deck has to give where the deck does not.
            Metadata = needsMeaning ? new PdfMetadataOptions { Language = "en", Title = id } : new PdfMetadataOptions(),
            Pages = ExportPageSelection.All with { IncludeHidden = true },
            Compression = new PdfCompressionOptions { ObjectStreams = false },
            Images = new PdfImageOptions { SufficientResolution = 96, RasterIslandDpi = 96 },
            Runtime = new ExportRuntimeOptions { MaxDegreeOfParallelism = 4 },
        };
        using var output = new MemoryStream();
        try
        {
            _ = presentation.SaveAsPdf(output, options, TestContext.CancellationToken);
        }
        catch (PdfExportException exception) when (needsMeaning && exception.Code.ToString() is "PS2701" or "PS2728" or "PS2729")
        {
            // The deck does not have what the standard asks of its author, or the tags of its content do not exist yet.
            TestContext.WriteLine(id + " " + profile + ": " + exception.Message);
            return;
        }

        byte[] pdf = output.ToArray();
        ReachabilityReport report = ReachabilityCheck.Analyze(pdf);
        Assert.IsTrue(report.IsClean, id + ": unreachable " + string.Join(' ', report.Unreachable) + ", missing " + string.Join(' ', report.Missing));
        if (compliance.PdfA != PdfAPart.None)
        {
            string level = compliance.PdfA.ToString();
            ProfileFile.AssertPdfA(pdf, level[1] - '0', level[2..].ToUpperInvariant());
        }

        if (compliance.PdfUa != PdfUaPart.None)
        {
            ProfileFile.AssertPdfUa1(pdf);
        }

        TestContext.WriteLine(id + " " + profile + ": written");
        if (Environment.GetEnvironmentVariable("POWERSHARP_PDF_OUT") is { Length: > 0 } directory)
        {
            File.WriteAllBytes(Path.Combine(directory, id.Replace('/', '_') + "." + profile + ".pdf"), pdf);
        }
    }
}
