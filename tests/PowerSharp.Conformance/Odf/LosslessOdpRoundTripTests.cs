// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Transitions;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Odf;

/// <summary>
/// The round trip PPTX to ODP to PPTX of the corpus with the markers of PowerSharp (T23.19.03, spec 23 TR-ODP-005): masters, layouts, sections, slides and shapes come back, and what
/// is not as it was has a loss in the conversion report for the same element.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-ODP-005")]
[Requirement("FR-ODP-412")]
public sealed class LosslessOdpRoundTripTests
{
    private const string Rule = "ODP-LOSSLESS";
    private const int ShownFindings = 60;

    // ODF writes lengths in millimetres with a limited number of digits, so a frame may move by this much: 0.02 mm.
    private const long ToleranceEmu = 720;

    // An object that is written as something else: whatever is different about the element follows from it.
    private static readonly string[] s_replaced = ["PS2347", "PS2348", "PS2349", "PS2359"];

    // The losses that explain a difference of an aspect: a code, or a code with a feature. An aspect that is not here has to come back unless the object was replaced.
    private static readonly Dictionary<string, string[]> s_explains = new(StringComparer.Ordinal)
    {
        ["sections"] = ["PS2352"],
        ["comments"] = ["PS2353"],
        ["transition"] = ["PS2355"],
        ["effects"] = ["PS2354"],
        ["placeholder"] = ["PS2360"],
        ["click action"] = ["PS2361"],
        ["rotation"] = ["PS2366", "PS2305:table.rotation"],
        ["text"] = ["PS2325", "PS2326", "PS2346"],
        ["table text"] = ["PS2325", "PS2326", "PS2346"],
        ["notes"] = ["PS2325", "PS2326", "PS2346"],
        ["fill"] = ["PS2343", "PS2344"],
        ["chart"] = ["PS2325:chart.contour", "PS2325:chart.wireframe", "PS2325:chart.combination", "PS2325:chart.class", "PS2325:chart.bubble3D"],
        ["kind"] = ["PS2305:shape.textBox", "PS2350:media.source"],
        ["unused layout"] = ["PS2305:layout.unused"],
        ["masters"] = ["PS2305:master.unused"],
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
    public void DeckOfTheCorpus_ComesBackOrIsReported(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        using var source = Presentation.Load(file.ReadAllBytes(), new LoadOptions { Format = DocumentFormat.Pptx });
        var options = new SaveOptions { Odp = new OdpSaveOptions { Extensions = OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip } };
        var comparison = new PresentationComparison(Rule, ToleranceEmu, OdfConversionPlanner.ListLosses(source, options, DocumentFormat.Odp, TestContext.CancellationToken), s_explains, s_replaced);
        using Presentation result = ThroughOdp(source, options);

        comparison.Compare(source, result);

        var report = new RoundTripFileResult(
            id,
            comparison.Failures.Count == 0 ? RoundTripOutcome.Passed : RoundTripOutcome.Failed,
            comparison.Failures,
            comparison.Accepted,
            comparison.Accepted.GroupBy(static finding => finding.AcceptedByRule!, StringComparer.Ordinal).ToDictionary(static group => group.Key, static group => group.Count(), StringComparer.Ordinal),
            false,
            null);
        WriteReport(id, report);
        Assert.AreEqual(RoundTripOutcome.Passed, report.Outcome, $"{id}: {comparison.Failures.Count} differences without a loss:\n{string.Join("\n", comparison.Failures.Take(ShownFindings))}");
    }

    private static Presentation ThroughOdp(Presentation source, SaveOptions options)
    {
        using var odp = new MemoryStream();
        source.Save(odp, DocumentFormat.Odp, options);
        odp.Position = 0;
        using var loaded = Presentation.Load(odp);
        using var pptx = new MemoryStream();
        loaded.Save(pptx, DocumentFormat.Pptx);
        return Presentation.Load(pptx.ToArray());
    }

    private void WriteReport(string id, RoundTripFileResult report)
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "reports", "odp-lossless", string.Concat(id.Select(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' ? c : '_')));
        DiffReportWriter.Write(folder, "odp", [report, report with { Id = id + " (reported losses)", Failures = report.Accepted }]);
        TestContext.AddResultFile(Path.Combine(folder, "differences.json"));
    }
}
