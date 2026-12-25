// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Formats.Ppt;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Ppt;

/// <summary>
/// The round trip PPTX to PPT to PPTX of the corpus with the private tag of PowerSharp (T22.23.03, FR-PPT-370, TR-PPT-005): with
/// <see cref="PptSaveOptions.PreserveDowngradedOoxml"/> nothing may be lost, so no loss of the conversion report explains a difference.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-PPT-370")]
[Requirement("TR-PPT-005")]
public sealed class LosslessPptRoundTripTests
{
    private const string Rule = "PPT-LOSSLESS";
    private const int ShownFindings = 60;

    // The binary format counts in 1/576 inch, so each edge of a frame may move by half of it, and its size by one.
    private const long ToleranceEmu = 1588;

    // What is still lost, with the number of the differences. A deck of the list that has another number of them, or none, fails.
    private static readonly Dictionary<string, (int Count, string Cause)> s_open = new(StringComparer.Ordinal)
    {
        ["team-authored/powerpoint-media-player"] = (1, "a control without data becomes its picture, and the tag has shapes only, so the control does not come back"),
        ["team-authored/theme-components-libreoffice"] = (16, "the master has no title and no body, so the content master does not say which shapes of its layout are behind which placeholders"),
    };

    /// <summary>Gets or sets the context of the running test.</summary>
    public required TestContext TestContext { get; set; }

    /// <summary>The manifest ID of each PPTX file that a consumer opens without a repair.</summary>
    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("format:pptx and not hostile and not malformed").Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void DeckOfTheCorpus_ThroughPptWithTheTag_ComesBack(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        byte[] input = file.ReadAllBytes();
        using var source = Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx });
        byte[] output = ThroughPpt(source);
        using var result = Presentation.Load(output, new LoadOptions { Format = DocumentFormat.Pptx });
        var comparison = new PresentationComparison(Rule, ToleranceEmu, [], new Dictionary<string, string[]>(), []);

        comparison.Compare(source, result);

        var report = new RoundTripFileResult(
            id,
            comparison.Failures.Count == 0 ? RoundTripOutcome.Passed : RoundTripOutcome.Failed,
            comparison.Failures,
            [],
            new Dictionary<string, int>(),
            false,
            null);
        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{id}: {comparison.Failures.Count} differences"));
        WriteReport(id, report);
        if (s_open.TryGetValue(id, out (int Count, string Cause) open))
        {
            Assert.HasCount(open.Count, comparison.Failures, "The list of open differences is not right any more:\n" + string.Join("\n", comparison.Failures.Take(ShownFindings)));
            Assert.Inconclusive("Known failure: " + open.Cause);
        }

        Assert.AreEqual(RoundTripOutcome.Passed, report.Outcome, $"{id}: {comparison.Failures.Count} differences:\n{string.Join("\n", comparison.Failures.Take(ShownFindings))}");
    }

    private static byte[] ThroughPpt(Presentation source)
    {
        using var ppt = new MemoryStream();
        source.Save(ppt, DocumentFormat.Ppt, new SaveOptions { Ppt = new PptSaveOptions { PreserveDowngradedOoxml = true } });
        ppt.Position = 0;
        using var loaded = Presentation.Load(ppt, new LoadOptions { Format = DocumentFormat.Ppt });
        using var pptx = new MemoryStream();
        loaded.Save(pptx, DocumentFormat.Pptx);
        return pptx.ToArray();
    }

    private void WriteReport(string id, RoundTripFileResult report)
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "reports", "ppt-lossless", string.Concat(id.Select(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' ? c : '_')));
        DiffReportWriter.Write(folder, "ppt", [report]);
        TestContext.AddResultFile(Path.Combine(folder, "differences.json"));
    }
}
