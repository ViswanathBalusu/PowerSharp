// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Conformance.DocumentModel;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Formats.Pptx;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.SmartArt;

/// <summary>
/// Every deck of the corpus that has a diagram comes back without a semantic difference (T18.01.02, TR-SMA-002): with its parts copied, and with the graphic frame and the five parts
/// written from the model. The files are those of the manifests, so a deck that is added there is covered from then on.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-SMA-002")]
[Requirement("FR-SMA-008")]
public sealed partial class SmartArtRoundTripTests
{
    private static readonly XNamespace s_dgm = "http://schemas.openxmlformats.org/drawingml/2006/diagram";

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    /// <summary>The manifest ID of each deck with a diagram.</summary>
    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("format:pptx and part:/ppt/diagrams/data#.xml and not hostile and not malformed").Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void CopiedParts_HaveNoSemanticDifference(string id)
    {
        Run(id, forceRewrite: false);
    }

    [TestMethod]
    [Requirement("FR-SMA-010")]
    [Requirement("FR-PPTX-067")]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void PartsWrittenFromTheModel_HaveNoSemanticDifference_AndTheSameModelIds(string id)
    {
        byte[] input = Run(id, forceRewrite: true);

        SortedDictionary<string, string> before = ModelIds(input);
        SortedDictionary<string, string> after = ModelIds(Save(FixtureRoundTrip.Load(input), forceRewrite: true));
        Assert.IsNotEmpty(before);
        Assert.AreSequenceEqual(before.Keys.ToArray(), after.Keys.ToArray());
        foreach ((string part, string ids) in before)
        {
            // Character by character: PowerPoint keeps the letter case of a GUID, and so does PowerSharp.
            Assert.AreEqual(ids, after[part], id + " " + part);
        }
    }

    /// <summary>What the corpus covers. The count grows with it; TR-SMA-002 asks for 300 diagrams over 60 layouts at the end of S18.27.</summary>
    [TestMethod]
    public void Corpus_HasDiagramsWithADrawingAndAllDefinitions()
    {
        CorpusFile[] decks = [.. Files().Select(CorpusApi.Default.Get).Where(static file => file.IsCached)];
        if (decks.Length == 0)
        {
            Assert.Inconclusive("The corpus holds no deck with a diagram; run: " + CorpusApi.FetchCommand);
        }

        int diagrams = 0;
        var layouts = new HashSet<string>(StringComparer.Ordinal);
        foreach (CorpusFile deck in decks)
        {
            using Presentation presentation = FixtureRoundTrip.Load(deck.ReadAllBytes());
            foreach (SmartArtFrame frame in presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<SmartArtFrame>())
            {
                diagrams++;
                Assert.IsTrue(frame.Diagram.Definitions is { Layout: not null, QuickStyle: not null, Colors: not null }, deck.Id);
                _ = layouts.Add(frame.Diagram.Definitions!.Layout!.UniqueId);
            }
        }

        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{diagrams} diagrams with {layouts.Count} layouts in {decks.Length} decks"));
        Assert.IsGreaterThan(0, diagrams);
    }

    /// <summary>The harness sees a single point that a save changes.</summary>
    [TestMethod]
    public void ChangedPoint_IsFound()
    {
        RoundTripFileResult Check(Func<byte[], byte[]> change)
        {
            IRoundTripSubject subject = RoundTripSubject.Create(
                "pptx",
                FixtureRoundTrip.Load,
                (presentation, output) => output.Write(change(Save(presentation, forceRewrite: true))));
            return new RoundTripHarness(subject, PptxNormalizations.Profile).RunFile("changed-point", SmartArtDecks.Build());
        }

        Assert.AreEqual(RoundTripOutcome.Passed, Check(static package => package).Outcome);

        RoundTripFileResult result = Check(static package => SmartArtDecks.Change(package, "ppt/diagrams/data1.xml", static data =>
            data.Descendants(s_dgm + "pt").First(static point => (string?)point.Attribute("type") == "parTrans").SetAttributeValue("type", "sibTrans")));
        Assert.AreEqual(RoundTripOutcome.Failed, result.Outcome);
        Assert.IsTrue(result.Failures.Any(static failure => failure.Part == "/ppt/diagrams/data1.xml" && failure.Expected == "parTrans" && failure.Actual == "sibTrans"), string.Join('\n', result.Failures));
    }

    internal static byte[] Save(Presentation presentation, bool forceRewrite)
    {
        return FixtureRoundTrip.Save(presentation, new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = forceRewrite } });
    }

    private byte[] Run(string id, bool forceRewrite)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        byte[] input = file.ReadAllBytes();
        IRoundTripSubject subject = RoundTripSubject.Create("pptx", FixtureRoundTrip.Load, (presentation, output) => output.Write(Save(presentation, forceRewrite)));
        RoundTripFileResult result = new RoundTripHarness(subject, PptxNormalizations.Profile).RunFile(id, input);

        TestContext.WriteLine(id + ": accepted " + string.Join(' ', result.AcceptedCounts.Keys));
        Assert.AreEqual(RoundTripOutcome.Passed, result.Outcome, id + " " + result.SkipReason + "\n" + string.Join('\n', result.Failures.Take(20)));
        return input;
    }

    // The attributes of each data and drawing part that hold a model ID, in the order of the part.
    private static SortedDictionary<string, string> ModelIds(byte[] package)
    {
        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => PartName().IsMatch(entry.FullName)))
        {
            using Stream stream = entry.Open();
            found.Add(entry.FullName, string.Join('\n', XDocument.Load(stream).Descendants().Attributes()
                .Where(static attribute => attribute.Name.LocalName is "modelId" or "cxnId" or "srcId" or "destId" or "parTransId" or "sibTransId" or "presId" or "presAssocID")
                .GroupBy(static attribute => attribute.Parent)
                .Select(static element => string.Join(' ', element.Select(static attribute => attribute.Name.LocalName + "=" + attribute.Value).Order(StringComparer.Ordinal)))));
        }

        return found;
    }

    [GeneratedRegex(@"^ppt/diagrams/(data|drawing)\d+\.xml$", RegexOptions.CultureInvariant)]
    private static partial Regex PartName();
}
