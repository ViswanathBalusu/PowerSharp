// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// Flat OPC through the model (T21.08.03, FR-PPTX-200, FR-PPTX-201): every file of the PPTX family that a consumer opens is loaded, saved as flat XML, loaded
/// from that and saved in its own variant, and the result is compared with the file under <see cref="PptxNormalizations.Profile"/>. That PowerPoint opens the
/// flat XML (FR-PPTX-202) is a manual record, docs/testing/manual/flat-opc.md.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-PPTX-200")]
[Requirement("FR-PPTX-201")]
public sealed class FlatOpcRoundTripTests
{
    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DynamicData(nameof(CorpusRoundTripTests.Files), typeof(CorpusRoundTripTests))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void ZipToFlatXmlToZip_FileOfTheCorpus_HasNoSemanticDifference(string id)
    {
        PowerSharp.Testing.Corpus.CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        DocumentFormat variant = Enum.Parse<DocumentFormat>(file.Format, ignoreCase: true);
        IRoundTripSubject subject = RoundTripSubject.Create(file.Format, ThroughFlatXml, (presentation, output) => presentation.Save(output, variant));
        RoundTripFileResult result = new RoundTripHarness(subject, PptxNormalizations.Profile).RunFile(id, file.ReadAllBytes());

        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{id}: {result.Outcome}, {result.Failures.Count} differences"));
        if (KnownIssueList.Load(CorpusApi.Default.RepositoryRoot).Suppresses("roundtrip-pptx", result))
        {
            Assert.Inconclusive("A known issue: " + id);
        }

        Assert.AreEqual(RoundTripOutcome.Passed, result.Outcome, id + " " + result.SkipReason + Environment.NewLine + string.Join(Environment.NewLine, result.Failures.Take(20)));
    }

    private static Presentation ThroughFlatXml(Stream input)
    {
        using var flat = new MemoryStream();
        using (var presentation = Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx }))
        {
            presentation.Save(flat, DocumentFormat.PptxFlatXml);
        }

        // The presentation reads its source while it lives, so the source is not the stream that is disposed here.
        var loaded = Presentation.Load(new MemoryStream(flat.ToArray(), writable: false), new LoadOptions { Format = DocumentFormat.PptxFlatXml });
        Assert.AreEqual(DocumentFormat.PptxFlatXml, loaded.SourceFormat);
        return loaded;
    }
}
