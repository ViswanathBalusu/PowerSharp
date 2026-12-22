// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// The M1 corpus round trip (T21.16.02, TR-PPTX-002): every file of the PPTX family that a consumer opens is loaded and saved in its own variant, once copying
/// the unchanged parts and once writing every part again (FR-PPTX-067), and compared with the input under <see cref="PptxNormalizations.Profile"/>. A failure
/// is reported with the file, the part and the place in it. The nightly job runs it over the whole cache; a file that is not cached is inconclusive.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-PPTX-002")]
public sealed class CorpusRoundTripTests
{
    private static readonly string[] s_formats = ["pptx", "pptm", "potx", "potm", "ppsx", "ppsm"];

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    /// <summary>The manifest ID of each file of the PPTX family that is neither hostile nor malformed.</summary>
    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("not hostile and not malformed").Where(static f => s_formats.Contains(f.Format, StringComparer.Ordinal)).Select(static f => f.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void SaveWritingEveryPart_FileOfTheCorpus_HasNoSemanticDifference(string id)
    {
        Run(id, forceRewrite: true);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void SaveWithoutEdits_FileOfTheCorpus_HasNoSemanticDifference(string id)
    {
        Run(id, forceRewrite: false);
    }

    private void Run(string id, bool forceRewrite)
    {
        PowerSharp.Testing.Corpus.CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        var options = new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = forceRewrite } };
        IRoundTripSubject subject = RoundTripSubject.Create(
            file.Format,
            static input => Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx }),
            (presentation, output) => presentation.Save(output, presentation.SourceFormat ?? DocumentFormat.Pptx, options));
        RoundTripFileResult result = new RoundTripHarness(subject, PptxNormalizations.Profile).RunFile(id, file.ReadAllBytes());

        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{id}: {result.Outcome}, {result.Failures.Count} differences; accepted {string.Join(' ', result.AcceptedCounts.Keys)}"));
        var known = KnownIssueList.Load(CorpusApi.Default.RepositoryRoot);
        if (known.Suppresses("roundtrip-pptx", result))
        {
            Assert.Inconclusive("A known issue: " + id);
        }

        // Per file and part, the first differences of each.
        string report = string.Join(
            Environment.NewLine,
            result.Failures.GroupBy(static f => f.Part, StringComparer.Ordinal).Select(static part =>
                part.Key + " (" + part.Count().ToString(CultureInfo.InvariantCulture) + ")" + Environment.NewLine
                + string.Join(Environment.NewLine, part.Take(6).Select(static f => "  " + f))));
        Assert.AreEqual(RoundTripOutcome.Passed, result.Outcome, id + " " + result.SkipReason + Environment.NewLine + report);
    }
}
