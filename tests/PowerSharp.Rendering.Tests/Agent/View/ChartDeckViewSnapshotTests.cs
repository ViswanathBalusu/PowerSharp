// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Rendering.Tests.Charts.ChartEx;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Rendering.Tests.Agent.View;

/// <summary><c>chart.layout</c> of a new chart of every family as it is published, at the levels Layout and Style (T17.24.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-CHR-035")]
public sealed class ChartDeckViewSnapshotTests
{
    private static readonly Lazy<JsonSchemaValidator> s_schema = new(static () =>
    {
        Assert.IsTrue(AgentSchemas.TryGetText("deck-view", out string? text));
        return JsonSchemaValidator.Create(JsonElement.Parse(text));
    });

    private static readonly double?[] s_values = [4, 7, 3, 9, 5];

    private static readonly double?[] s_others = [6, 2, 8, 4, 7];

    /// <summary>Gets a type of every family.</summary>
    public static IEnumerable<object[]> Families()
    {
        foreach (ChartType type in new[]
        {
            ChartType.ClusteredColumn, ChartType.StackedBar, ChartType.Column3D, ChartType.LineWithMarkers, ChartType.Line3D, ChartType.StackedArea, ChartType.Area3D, ChartType.Pie,
            ChartType.Pie3D, ChartType.PieOfPie, ChartType.Doughnut, ChartType.RadarWithMarkers, ChartType.ScatterWithMarkers, ChartType.Bubble, ChartType.HighLowClose, ChartType.Contour,
            ChartType.Surface3D, ChartType.Treemap, ChartType.Sunburst, ChartType.Histogram, ChartType.Pareto, ChartType.BoxAndWhisker, ChartType.Waterfall, ChartType.Funnel, ChartType.RegionMap,
        })
        {
            yield return [type, DetailLevel.Layout];
            yield return [type, DetailLevel.Style];
        }
    }

    [TestMethod]
    [DynamicData(nameof(Families))]
    public void Layout_OfEveryFamily_IsAsPublished(ChartType type, DetailLevel detail)
    {
        using var deck = new ChartTestDeck();
        Chart chart = type is ChartType.Treemap or ChartType.Sunburst
            ? ExtendedTestChart.AddWhole(deck, type, [new NewChartSeries("Size", s_values)], ExtendedTestChart.Level("a,b,c,d,e"), ExtendedTestChart.Level("P,,Q,,"))
            : type is ChartType.ScatterWithMarkers or ChartType.Bubble
            ? deck.Slide.Shapes.Shapes.AddChart(type, Text.FitTestDeck.Bounds(100, 50, 500, 300), new NewChartData(CreateSeries(type)) { XValues = [1, 2, 4, 5, 7] }).Chart
            : ExtendedTestChart.AddWhole(deck, type, CreateSeries(type), ExtendedTestChart.Level("a,b,c,d,e"));
        _ = chart.SetTitle("Title");
        using var measurement = new LayoutMeasurement(null, deck.Fonts);

        DeckView view = deck.Presentation.Describe(new DescribeOptions(detail) { Layout = new RenderingLayoutProvider(measurement) });

        Assert.AreEqual(string.Empty, string.Join('\n', s_schema.Value.Validate(JsonElement.Parse(view.ToJson())).Violations));
        Snapshot.Match(ChartViewDeck.Parse(view).GetProperty("layout").GetRawText(), $"{type}.{detail}", ".json");
    }

    private static NewChartSeries[] CreateSeries(ChartType type)
    {
        NewChartSeries first = new("First", s_values);
        NewChartSeries second = new("Second", s_others);
        return type switch
        {
            ChartType.HighLowClose => [new("High", [9, 8, 9, 9, 8]), new("Low", [2, 1, 3, 4, 2]), new("Close", [5, 6, 4, 8, 3])],
            ChartType.Pie or ChartType.Pie3D or ChartType.PieOfPie or ChartType.Histogram or ChartType.Pareto or ChartType.Waterfall or ChartType.Funnel or ChartType.RegionMap => [first],
            ChartType.Bubble => [first with { Sizes = s_others }],
            _ => [first, second],
        };
    }
}
