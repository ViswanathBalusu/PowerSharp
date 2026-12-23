// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Media;

/// <summary>
/// The round trip of the corpus decks with media, OLE objects, ActiveX controls, zooms, ink and 3D models (T15.21.02, TR-MED-001): each is loaded,
/// written part by part and compared with the input, so that the markup of the objects shows no semantic difference.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-MED-001")]
public sealed class MediaObjectRoundTripTests
{
    private static readonly string[] s_formats = ["pptx", "pptm", "potx", "potm", "ppsx", "ppsm"];

    private static readonly string[] s_contentTypes = ["ct:video/", "ct:audio/", "ct:model/", "ct:application/inkml", "ct:application/vnd.ms-office.activeX", "oleObject"];

    private static readonly string[] s_names = ["media", "ole", "activex", "zoom", "ink", "model3d", "recording", "cameo"];

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    /// <summary>The decks of the PPTX family whose parts or name say that they hold media or objects.</summary>
    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("not hostile and not malformed")
            .Where(static file => s_formats.Contains(file.Format, StringComparer.Ordinal)
                && (file.Tags.Any(static tag => s_contentTypes.Any(type => tag.Contains(type, StringComparison.OrdinalIgnoreCase)))
                    || file.Id.Split('/', '-').Any(static word => s_names.Contains(word, StringComparer.Ordinal))))
            .Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void SaveWritingEveryPart_ADeckWithMediaOrObjects_HasNoSemanticDifference(string id)
    {
        PowerSharp.Testing.Corpus.CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        var options = new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } };
        IRoundTripSubject subject = RoundTripSubject.Create(
            file.Format,
            static input => Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx }),
            (presentation, output) => presentation.Save(output, presentation.SourceFormat ?? DocumentFormat.Pptx, options));
        RoundTripFileResult result = new RoundTripHarness(subject, PptxNormalizations.Profile).RunFile(id, file.ReadAllBytes());

        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{id}: {result.Outcome}, {result.Failures.Count} differences"));
        if (KnownIssueList.Load(CorpusApi.Default.RepositoryRoot).Suppresses("roundtrip-pptx", result))
        {
            Assert.Inconclusive("A known issue: " + id);
        }

        string report = string.Join(Environment.NewLine, result.Failures.Take(20).Select(static failure => failure.Part + "  " + failure));
        Assert.AreEqual(RoundTripOutcome.Passed, result.Outcome, id + " " + result.SkipReason + Environment.NewLine + report);
    }
}
