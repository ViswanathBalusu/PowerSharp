// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.FuzzRegressions;

/// <summary>
/// Draws charts whose parts were damaged (T17.26.03, FR-CHR-186): numbers of any size, counts, places and views. A file may be refused with a <see cref="PowerSharpException"/>, and nothing else may escape. The nightly
/// fuzzing is the <c>chart-render</c> target of <c>fuzz/PowerSharp.Fuzz</c>; what it finds becomes a test here.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-CHR-032")]
[Requirement("FR-CHR-186")]
public sealed partial class ChartRenderReplayTests
{
    private const int Variants = 8;

    private static readonly string[] s_numbers = ["1E308", "-1E308", "5E-324", "0", "-1", "2147483647", "1E-300", "0.0001", "99999", "NaN", "360", "-0.5"];

    private static readonly ChartRenderLimits s_limits = new() { MaxPlottedPointsPerChart = 2_000, MaxSurfaceCells = 2_500, MaxHierarchyNodes = 1_000, MaxHistogramBins = 500, MaxDataLabels = 200 };

    // The numbers of a part are those in "val", "idx" and the like, and the texts of values.
    [GeneratedRegex("(?<=(val|ptCount|max|min|gapWidth|underflow|overflow)=\")-?[0-9.]+(?=\")|(?<=<(c:v|cx:pt idx=\"[0-9]+\"|cx:binSize|cx:binCount)>)-?[0-9.]+(?=<)")]
    private static partial Regex Numbers { get; }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(ChartType.ClusteredColumn)]
    [DataRow(ChartType.Column3D)]
    [DataRow(ChartType.LineWithMarkers)]
    [DataRow(ChartType.ScatterWithMarkers)]
    [DataRow(ChartType.Pie3D)]
    [DataRow(ChartType.Bubble)]
    [DataRow(ChartType.FilledRadar)]
    [DataRow(ChartType.Surface3D)]
    [DataRow(ChartType.Treemap)]
    [DataRow(ChartType.Histogram)]
    [DataRow(ChartType.BoxAndWhisker)]
    [DataRow(ChartType.Waterfall)]
    public void DamagedChart_IsDrawnOrRefused(ChartType type)
    {
        byte[] deck = CreateDeck(type, out string part, out string content);
        var random = new Random((int)type);
        int drawn = 0;
        for (int i = 0; i < Variants; i++)
        {
            string damaged = Numbers.Replace(content, match => random.Next(6) == 0 ? s_numbers[random.Next(s_numbers.Length)] : match.Value);
            try
            {
                Draw(ReplaceEntry(deck, part, damaged), type);
                drawn++;
            }
            catch (PowerSharpException)
            {
                // A refusal is a good answer.
            }
        }

        Assert.IsGreaterThan(0, drawn, "All were refused, so that nothing was tested.");
    }

    private static void Draw(byte[] deck, ChartType type)
    {
        using var presentation = Presentation.Load(new MemoryStream(deck));
        ChartFrame frame = presentation.Slides[0].Shapes.Descendants().OfType<ChartFrame>().Single();
        if (!frame.Chart.IsReadable)
        {
            return;
        }

        ChartLayout layout = frame.GetActualLayout(new ChartLayoutOptions { Limits = s_limits });
        Assert.IsLessThanOrEqualTo(s_limits.MaxDataLabels, layout.Series.Sum(static series => series.Points.Count(static point => point.Label is not null)), type.ToString());
        _ = new ChartSnapshotService().Render(frame, new ChartSnapshotRequest(ChartSnapshotFormat.Png) { Dpi = 36, Limits = s_limits });
    }

    private static byte[] CreateDeck(ChartType type, out string part, out string content)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        Chart chart = slide.Shapes.Shapes.AddChart(type, Tests.Text.FitTestDeck.Bounds(100, 50, 400, 300), ChartSampleData.Get(type)).Chart;
        _ = chart.SetTitle("Title");
        _ = chart.ShowLegend(LegendPosition.Right);
        chart.Series[0].GetOrCreateDataLabels().ShowValue = true;
        using var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx);
        byte[] deck = saved.ToArray();
        using var archive = new ZipArchive(new MemoryStream(deck), ZipArchiveMode.Read);
        ZipArchiveEntry entry = archive.Entries.First(static item => item.FullName.StartsWith("ppt/charts/chart", StringComparison.Ordinal) && item.FullName.EndsWith(".xml", StringComparison.Ordinal));
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        (part, content) = (entry.FullName, reader.ReadToEnd());
        return deck;
    }

    private static byte[] ReplaceEntry(byte[] deck, string part, string content)
    {
        using var output = new MemoryStream();
        output.Write(deck);
        using (var archive = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            archive.GetEntry(part)!.Delete();
            using Stream stream = archive.CreateEntry(part).Open();
            stream.Write(Encoding.UTF8.GetBytes(content));
        }

        return output.ToArray();
    }
}
