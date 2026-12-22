// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Pptx;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>
/// The round trip of the PPTX files of the corpus through <see cref="Presentation.Load(Stream, LoadOptions?)"/> and <c>Presentation.Save</c>. It ends as inconclusive while the library
/// answers with a <c>FeatureNotSupportedException</c>, and compares without a change here as soon as it loads and saves whole packages.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-TST-090")]
[Requirement("FR-TST-093")]
public sealed class PptxRoundTripTests
{
    private static readonly IRoundTripSubject s_pptx = RoundTripSubject.Create(
        "pptx",
        static input => Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx }),
        static (presentation, output) => presentation.Save(output, DocumentFormat.Pptx));

    /// <summary>The manifest ID of each PPTX file that a consumer opens without a repair. The round-trip subset has no members yet, so a query selects them.</summary>
    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("format:pptx and not hostile and not malformed").Select(static f => f.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void LoadAndSave_FileOfTheCorpus_ChangesNothing(string id)
    {
        RoundTripReport report = new RoundTripHarness(s_pptx, PptxNormalizations.Profile).RunIds([id]);
        var known = KnownIssueList.Load(CorpusApi.Default.RepositoryRoot);
        IReadOnlyList<KnownIssue> expired = known.Expired("roundtrip-pptx");
        Assert.IsEmpty(expired, "Expired known issues: " + string.Join(", ", expired.Select(static i => i.Id + " " + i.Issue)));
        if (known.Suppresses("roundtrip-pptx", report.Results[0]))
        {
            Assert.Inconclusive("A known issue. " + report);
        }

        report.AssertSucceeded();
    }
}
