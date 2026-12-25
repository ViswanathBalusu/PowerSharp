// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Ppt;

/// <summary>
/// Loss accounting of PPTX to PPT and back (T22.26.05, TR-PPT-005) over the PPTX files of the corpus. The elements of a deck are counted before and after: what became fewer has to be in the
/// report that the planner made before the save. The report of the save is the one of the preview.
/// </summary>
/// <remarks>
/// The file has a DrawingML copy of what the binary records cannot say (FR-PPT-353), and with it a feature that the report calls dropped can come back. So each deck is saved twice, with
/// the round-trip records and without them; without them nothing that is dropped may be there again.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-PPT-005")]
public sealed class PptxDowngradeTests
{
    // An element that the census counts, and the feature keys (or their starts) of the losses that explain fewer of them.
    private static readonly (string Element, string[] Features)[] s_elements =
    [
        ("slides", []),
        ("hidden slides", []),
        ("masters", []),
        ("notes", []),
        ("sections", ["section"]),
        ("comments", ["comment"]),
        ("transitions", ["transition"]),
        ("animations", ["animation"]),
        ("hyperlinks", ["hyperlink"]),
        ("charts", ["chart"]),
        ("diagrams", ["smartArt"]),
        ("tables", ["table"]),
        ("OLE objects", ["ole", "chart"]),
        ("media", ["media"]),
        ("ink", ["ink"]),
        ("zooms", ["zoom"]),
        ("3D models", ["model3D"]),
        ("pictures", ["picture", "image"]),
        ("connectors", ["connector", "line"]),
        ("characters", ["smartArt", "math", "comment", "text", "field", "placeholder", "table.coveredText"]),
    ];

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("format:pptx and not hostile and not malformed").Select(static file => file.Id);
    }

    public static IEnumerable<(string Id, bool RoundTripRecords)> Saves()
    {
        return Files().SelectMany(static id => new[] { (id, true), (id, false) });
    }

    [TestMethod]
    [DynamicData(nameof(Saves))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void EveryElementThatIsLost_IsInThePlannedReport(string id, bool roundTripRecords)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the corpus cache.");
        }

        using var source = Presentation.Load(file.ReadAllBytes(), new LoadOptions { Format = DocumentFormat.Pptx });
        Dictionary<string, int> before = Count(source);
        ConversionReport planned = PptConversion.Preview(source, DocumentFormat.Ppt, new PptSaveOptions { WriteRoundTripRecords = roundTripRecords });
        var collector = new ConversionReportCollector();
        using var ppt = new MemoryStream();
        source.Save(ppt, DocumentFormat.Ppt, new SaveOptions { Ppt = new PptSaveOptions { WriteRoundTripRecords = roundTripRecords, ReportCollector = collector } });
        Assert.AreEqual(planned.ToJson(), collector.Report!.ToJson(), "The save reports what the preview planned.");

        using var middle = Presentation.Load(ppt.ToArray(), new LoadOptions { Format = DocumentFormat.Ppt });
        using var output = new MemoryStream();
        middle.Save(output, DocumentFormat.Pptx);
        using var result = Presentation.Load(output.ToArray(), new LoadOptions { Format = DocumentFormat.Pptx });
        Dictionary<string, int> after = Count(result);

        string[] features = [.. planned.Losses.Select(static loss => loss.Feature)];
        List<string> failures = [];
        foreach ((string element, string[] explaining) in s_elements)
        {
            if (after[element] < before[element] && !explaining.Any(start => features.Any(feature => IsPartOf(feature, start))))
            {
                failures.Add(string.Create(CultureInfo.InvariantCulture, $"{element}: {before[element]} became {after[element]} without a loss in the report"));
            }
        }

        // What was dropped is not planned again, because it is no longer there.
        ConversionReport second = PptConversion.Preview(result, DocumentFormat.Ppt, new PptSaveOptions { WriteRoundTripRecords = false });
        failures.AddRange(planned.Losses.Where(loss => !roundTripRecords && loss.Kind == ConversionLossKind.Dropped && second.Losses.Any(other => other.Kind == ConversionLossKind.Dropped && other.Code == loss.Code && other.Feature == loss.Feature))
            .Select(static loss => loss.Code + " " + loss.Feature + " is reported as dropped and is still there"));

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, [.. failures, "The report: " + string.Join(", ", planned.Losses.Select(static loss => loss.Code + " " + loss.Feature + " " + loss.Kind))]));
    }

    private static bool IsPartOf(string feature, string start)
    {
        return feature.Equals(start, StringComparison.OrdinalIgnoreCase) || feature.StartsWith(start + ".", StringComparison.OrdinalIgnoreCase);
    }

    private static Dictionary<string, int> Count(Presentation presentation)
    {
        Shape[] shapes = [.. presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants())];
        return new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["slides"] = presentation.Slides.Count,
            ["hidden slides"] = presentation.Slides.Count(static slide => slide.Hidden),
            ["masters"] = presentation.Masters.Count,
            ["notes"] = presentation.Slides.Count(static slide => slide.Notes is { } notes && !string.IsNullOrWhiteSpace(notes.Text)),
            ["sections"] = presentation.Sections.Count,
            ["comments"] = presentation.Slides.Sum(static slide => slide.Comments.Count),
            ["transitions"] = presentation.Slides.Count(static slide => slide.Transition is not null),
            ["animations"] = presentation.Slides.Count(static slide => slide.Timing is not null),
            ["hyperlinks"] = presentation.Slides.Sum(static slide => slide.Hyperlinks.Count()),
            ["charts"] = shapes.OfType<ChartFrame>().Count(),
            ["diagrams"] = shapes.OfType<SmartArtFrame>().Count(),
            ["tables"] = shapes.OfType<Table>().Count(),
            ["OLE objects"] = shapes.OfType<OleObjectFrame>().Count(),
            ["media"] = shapes.OfType<MediaFrame>().Count(),
            ["ink"] = shapes.OfType<InkShape>().Count(),
            ["zooms"] = shapes.Count(static shape => shape is ZoomFrame or SummaryZoomFrame),
            ["3D models"] = shapes.OfType<Model3DFrame>().Count(),
            ["pictures"] = shapes.Count(static shape => shape is PictureFrame and not MediaFrame),
            ["connectors"] = shapes.OfType<Connector>().Count(),
            ["characters"] = shapes.OfType<AutoShape>().Sum(static shape => CountCharacters(shape.TextBody))
                + shapes.OfType<Table>().Sum(static table => table.Rows.Sum(static row => row.Cells.Sum(static cell => CountCharacters(cell.TextBody)))),
        };
    }

    // Without the fields: a PPTX says what one showed at the last save, and a PPT does not, so its length can differ.
    private static int CountCharacters(TextBody? body)
    {
        return body?.Paragraphs.Sum(static paragraph => paragraph.Runs.Sum(static run => run.Text.Count(static c => !char.IsWhiteSpace(c)))) ?? 0;
    }
}
