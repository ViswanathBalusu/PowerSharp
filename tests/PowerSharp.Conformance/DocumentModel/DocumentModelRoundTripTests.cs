// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.DocumentModel;

/// <summary>
/// The document model round trip of the corpus (T07.24.03, TR-DOM-014): every deck is loaded, the model of chapter 07 is read and every
/// slide is touched so that its writers run, and the saved package has no semantic difference. <see cref="PptxRoundTripTests"/> compares
/// the same files saved without a change; the normalizations are the documented ones of both.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-DOM-014")]
public sealed class DocumentModelRoundTripTests
{
    private static readonly IRoundTripSubject s_touched = RoundTripSubject.Create(
        "pptx",
        FixtureRoundTrip.Load,
        static (presentation, output) =>
        {
            _ = presentation.Layouts.Count;
            _ = presentation.EnumerateComments().Count();
            _ = presentation.Hyperlinks.Count();
            _ = presentation.Properties.Core.Title;
            foreach (Slide slide in presentation.Slides)
            {
                _ = slide.GetTitle();
                string? name = slide.Name;
                slide.Name = "touched";
                slide.Name = name;
            }

            presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Statistics = StatisticsPolicy.Preserve });
        });

    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("format:pptx and not hostile and not malformed").Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void LoadTouchAndSave_FileOfTheCorpus_KeepsTheDocumentModel(string id)
    {
        RoundTripReport report = new RoundTripHarness(s_touched, PptxNormalizations.Profile).RunIds([id]);
        var known = KnownIssueList.Load(CorpusApi.Default.RepositoryRoot);
        if (known.Suppresses("roundtrip-pptx", report.Results[0]))
        {
            Assert.Inconclusive("A known issue. " + report);
        }

        report.AssertSucceeded();
    }
}
