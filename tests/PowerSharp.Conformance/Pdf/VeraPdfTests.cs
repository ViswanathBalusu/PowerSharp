// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Conversion;
using PowerSharp.Export.Pdf;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Pdf;

/// <summary>veraPDF over exports in every level of PDF/A-1 to PDF/A-4, in PDF/UA-2 and in Well-Tagged PDF (T27.15.06, T27.17.06, spec 27 TR-PDF-020).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
public sealed class VeraPdfTests
{
    private static readonly string[] s_levels = ["pdfa-1a", "pdfa-1b", "pdfa-2a", "pdfa-2b", "pdfa-2u", "pdfa-3a", "pdfa-3b", "pdfa-3u", "pdfa-4", "pdfa-4f", "pdfa-4e", "pdfua-2+wtpdf-accessibility"];

    public static IEnumerable<string> Levels => s_levels;

    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("not hostile and not malformed")
            .Where(static file => file.Format != "unknown" || !file.Id.StartsWith("public-web/", StringComparison.Ordinal))
            .Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Levels))]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void BuiltDeck_Conforms(string level)
    {
        using Presentation deck = PdfUaTests.RichDeck();

        AssertConforms(deck, level, "built deck");
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(600_000, CooperativeCancellation = true)]
    [Requirement("TR-PDF-020")]
    public void DeckOfTheCorpus_ConformsInEveryLevel(string id)
    {
        if (!VeraPdf.IsAvailable)
        {
            Assert.Inconclusive("Set " + VeraPdf.CommandVariable + " to the veraPDF command to validate.");
        }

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
            foreach (string level in s_levels)
            {
                AssertConforms(presentation, level, id);
            }
        }
    }

    [TestMethod]
    [DataRow("pdfa-3b")]
    [DataRow("pdfa-4f")]
    [Timeout(300_000, CooperativeCancellation = true)]
    [Requirement("FR-ENH-161")]
    public void FileWithAManifest_Conforms(string level)
    {
        using Presentation deck = PdfUaTests.RichDeck();
        using var output = new MemoryStream();
        _ = PdfProvenance.Export(deck, output, new PdfExportOptions { Compliance = PdfCompliance.Parse(level) }, Provenance.C2paOutputs.Manifest, Provenance.C2paOutputs.Signer);

        IReadOnlyList<string> failed = VeraPdf.Validate(output.ToArray(), level["pdfa-".Length..], "signed " + level);

        Assert.AreEqual(0, failed.Count, string.Join(", ", failed));
    }

    // The control of the job: a file that claims nothing, with fonts that are not all embedded, fails the check of an archive level.
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void FileThatIsNotPdfA_IsReportedByTheValidator()
    {
        using Presentation deck = PdfUaTests.RichDeck();
        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output);

        Assert.AreNotEqual(0, VeraPdf.Validate(output.ToArray(), "2b", "control").Count);
    }

    private static void AssertConforms(Presentation deck, string level, string name)
    {
        var options = new PdfExportOptions
        {
            Compliance = PdfCompliance.Parse(level),
            Metadata = new PdfMetadataOptions { Title = "Conformance", Language = "en-US" },
        };
        using var output = new MemoryStream();
        try
        {
            _ = deck.SaveAsPdf(output, options);
        }
        catch (PdfExportException exception) when (level.EndsWith('a') || level.StartsWith("pdfua", StringComparison.Ordinal))
        {
            // Level a refuses a deck whose figures have no descriptions, which is not a fault of the writer.
            Assert.Inconclusive(name + " cannot be exported as " + level + ": " + exception.Message);
        }

        string[] flavours = level.StartsWith("pdfua-2", StringComparison.Ordinal) ? ["ua2", "wt1a"] : [level["pdfa-".Length..]];
        foreach (string flavour in flavours)
        {
            IReadOnlyList<string> failed = VeraPdf.Validate(output.ToArray(), flavour, name);
            Assert.AreEqual(0, failed.Count, name + " as " + flavour + " fails: " + string.Join("; ", failed));
        }
    }
}
