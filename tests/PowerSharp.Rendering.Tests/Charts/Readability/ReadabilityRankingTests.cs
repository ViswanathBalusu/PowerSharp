// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Readability;

/// <summary>Scores the pairs of corpus/charts/readability (T17.32.06). Its README says where their order comes from: from how they were made, not yet from reviewers.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-CHR-041")]
public sealed class ReadabilityRankingTests
{
    // Hues that differ in lightness too, as with a color vision deficiency.
    private static readonly uint[] s_far = [0x0B4F8A, 0xF2A900, 0x8ECBF0];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void EasierCharts_NeverHaveLowerScores()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(FindRoot(), "corpus", "charts", "readability", "pairs.json")));
        JsonElement[] pairs = [.. file.RootElement.GetProperty("pairs").EnumerateArray()];
        Assert.IsGreaterThanOrEqualTo(100, pairs.Length);

        using var deck = new ChartTestDeck();
        var scores = new Dictionary<string, int>(StringComparer.Ordinal);
        int Score(JsonElement chart)
        {
            string key = chart.GetRawText();
            if (!scores.TryGetValue(key, out int score))
            {
                Chart built = Build(deck, chart);
                score = ChartReadability.Evaluate(deck.GetLayout(built)).Score;
                _ = deck.Slide.Shapes.Shapes.Remove(built.Frame);
                scores.Add(key, score);
            }

            return score;
        }

        (string Id, int Gain)[] results = [.. pairs.Select(pair => (pair.GetProperty("id").GetString()!, Score(pair.GetProperty("better")) - Score(pair.GetProperty("worse"))))];
        string[] equal = [.. results.Where(static item => item.Gain == 0).Select(static item => item.Id)];
        string[] reversed = [.. results.Where(static item => item.Gain < 0).Select(static item => item.Id)];
        double agreement = 1 - ((double)(equal.Length + reversed.Length) / pairs.Length);
        string summary = string.Create(CultureInfo.InvariantCulture, $"{agreement:P1} of {pairs.Length} pairs; equal: {string.Join(", ", equal)}; reversed: {string.Join(", ", reversed)}");
        TestContext.WriteLine(summary);

        Assert.IsEmpty(reversed, "More of a fault never makes a chart easier to read.");
        if (file.RootElement.GetProperty("reviewers").GetArrayLength() < 2)
        {
            Assert.Inconclusive("The 80 % of TR-CHR-041 are asked of a ranking by two reviewers, which there is not yet. " + summary);
        }

        Assert.IsGreaterThanOrEqualTo(0.8, agreement, summary);
    }

    private static Chart Build(ChartTestDeck deck, JsonElement spec)
    {
        int Number(string name, int otherwise)
        {
            return spec.TryGetProperty(name, out JsonElement value) ? value.GetInt32() : otherwise;
        }

        string? Text(string name)
        {
            return spec.TryGetProperty(name, out JsonElement value) ? value.GetString() : null;
        }

        ChartType type = Enum.Parse<ChartType>(Text("type")!, ignoreCase: true);
        int points = Number("points", 0);
        int length = Number("nameLength", 3);
        string?[] names = [.. Enumerable.Range(1, points).Select(i => i.ToString(CultureInfo.InvariantCulture).PadLeft(Math.Max(3, length), 'n'))];
        NewChartSeries[] series = [.. Enumerable.Range(0, Number("series", 1)).Select(i => new NewChartSeries("Series " + i, [.. Enumerable.Range(0, points).Select(point => (double?)(10 + ((point * 7) % 13) + (i * 3)))]))];
        Chart chart = deck.Slide.Shapes.Shapes.AddChart(type, PowerSharp.Rendering.Tests.Text.FitTestDeck.Bounds(20, 20, Number("width", 0), Number("height", 0)), new NewChartData(series) { Levels = [names] }).Chart;
        chart.RemoveTitle();
        chart.HideLegend();
        chart.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 255, 255));

        // The colors are judged where they are the difference; else many series would lose for them in both charts.
        for (int i = 0; i < chart.Series.Count; i++)
        {
            uint color = Text("colors") switch
            {
                "near" => 0x305070u + ((uint)i * 0x060606),
                "same" => 0x305070,
                _ => s_far[i % s_far.Length],
            };
            SolidFill fill = new(ColorSpec.FromSrgb((byte)(color >> 16), (byte)(color >> 8), (byte)color));
            if (type == ChartType.LineWithMarkers)
            {
                chart.Series[i].Format.Line = new LineProperties { Fill = fill };
            }
            else
            {
                chart.Series[i].Format.Fill = fill;
            }
        }

        string pale = Text("textColor") ?? "#000000";
        uint shown = uint.Parse(pale.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        List<ChartTextFormat> formats = [.. chart.PlotArea.Axes.Select(static axis => axis.TextFormat)];
        if (Text("legend") is not null)
        {
            formats.Add(chart.ShowLegend(LegendPosition.Right).TextFormat);
        }

        if (Number("labels", 0) is > 0 and var fields)
        {
            DataLabelSettings labels = chart.PlotArea.Groups[0].GetOrCreateDataLabels();
            (labels.ShowValue, labels.ShowCategoryName, labels.ShowSeriesName) = (true, fields > 1, fields > 2);
            formats.Add(labels.TextFormat);
        }

        foreach (ChartTextFormat format in formats)
        {
            format.DefaultRun.Size = Length.FromPoints(Number("textSize", 10));
            format.DefaultRun.Fill = Fill.Solid(ColorSpec.FromSrgb((byte)(shown >> 16), (byte)(shown >> 8), (byte)shown));
        }

        if (spec.TryGetProperty("plotShare", out JsonElement share))
        {
            double side = Math.Sqrt(share.GetDouble());
            chart.PlotArea.Layout = new ManualLayout(LayoutTarget.Inner, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Factor, LayoutMode.Factor, (1 - side) / 2, (1 - side) / 2, side, side);
        }

        return chart;
    }

    private static string FindRoot()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "PowerSharp.slnx")))
        {
            root = Path.GetDirectoryName(root) ?? throw new AssertFailedException("The repository was not found.");
        }

        return root;
    }
}
