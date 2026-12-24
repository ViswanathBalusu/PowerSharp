// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHR-053")]
public sealed class ChartExLabelAdapterTests
{
    private static PlacedDataLabels Place(ChartTestDeck deck, Chart chart)
    {
        ChartFamilyContext context = ExtendedTestChart.NewContext(deck, chart);
        return PlacedDataLabels.Create(context, context.Group.Renderer!.Locate(context)!);
    }

    private static string Texts(Chart chart)
    {
        return string.Join('|', ChartRenderInputBuilder.Build(chart).Groups[0].Series[0].Labels!.Labels.Select(static label => label.Text.Text));
    }

    private static Chart AddWaterfall(ChartTestDeck deck, DataLabelPosition? position)
    {
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Waterfall, [10, 10], ExtendedTestChart.Level("a,b"));
        chart.PlotArea.Axes.Single(static axis => axis.Role == AxisRole.PrimaryValue).Scaling = new AxisScaling(Minimum: 0, Maximum: 40);
        DataLabelSettings labels = chart.Series[0].GetOrCreateDataLabels();
        (labels.ShowValue, labels.ShowCategoryName, labels.Separator) = (true, true, ": ");
        labels.LoadPosition(position);
        return chart;
    }

    [TestMethod]
    public void Compose_Waterfall_HasNamesValuesAndSeparator()
    {
        using var deck = new ChartTestDeck();

        Assert.AreEqual("a: 10|b: 10", Texts(AddWaterfall(deck, null)));
    }

    // The first bar is 60 points high and ends at 210, the lower edge of the plot area is at 270.
    [TestMethod]
    [DataRow(null, 150, 210)]
    [DataRow(DataLabelPosition.OutsideEnd, 150, 210)]
    [DataRow(DataLabelPosition.InsideEnd, 210, 240)]
    [DataRow(DataLabelPosition.Center, 235, 245)]
    [DataRow(DataLabelPosition.InsideBase, 240, 270)]
    public void Place_Waterfall_IsAtItsPosition(DataLabelPosition? position, double top, double bottom)
    {
        using var deck = new ChartTestDeck();

        ChartRect label = Place(deck, AddWaterfall(deck, position)).Labels[0].Text.Bounds;

        Assert.AreEqual(150, label.CenterX, 0.01);
        Assert.IsTrue(label.CenterY > top && label.CenterY < bottom, label.ToString());
    }

    [TestMethod]
    public void Place_UnknownPosition_IsReported()
    {
        using var deck = new ChartTestDeck();
        _ = AddWaterfall(deck, DataLabelPosition.BestFit);

        _ = deck.Build();

        deck.Sink.AssertCodes("PS1704");
    }

    // The labels of these layouts have one place; a file may name it, and PS1704 tells that another one is not followed.
    [TestMethod]
    [DataRow(ChartType.Treemap, DataLabelPosition.InsideEnd)]
    [DataRow(ChartType.Sunburst, DataLabelPosition.Center)]
    [DataRow(ChartType.Funnel, DataLabelPosition.Center)]
    [DataRow(ChartType.BoxAndWhisker, DataLabelPosition.Right)]
    public void Place_LayoutWithOnePlace_ReportsOthers(ChartType type, DataLabelPosition home)
    {
        string? usual = null;
        foreach (DataLabelPosition? position in Enum.GetValues<DataLabelPosition>().Cast<DataLabelPosition?>().Prepend(null))
        {
            using var deck = new ChartTestDeck();
            Chart chart = ExtendedTestChart.Add(deck, type, [3, 2, 1, 4], ExtendedTestChart.Level("a,b,c,d"));
            DataLabelSettings settings = chart.Series[0].GetOrCreateDataLabels();
            settings.ShowValue = true;
            settings.LoadPosition(position);

            string items = string.Join('\n', Families.FamilyTestChart.List(deck.Build()));

            Assert.AreEqual(usual ??= items, items, $"{position}");
            deck.Sink.AssertCodes(position is null || position == home ? [] : ["PS1704"]);
        }
    }

    [TestMethod]
    public void Compose_LabelOfAPoint_ReplacesThatOfTheSeries()
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Funnel, [3, 2, 1], ExtendedTestChart.Level("a,b,c"));
        chart.Series[0].GetOrCreateDataLabels().ShowValue = true;
        chart.Series[0].Points[1].GetOrCreateLabel().ShowCategoryName = true;
        chart.Series[0].Points[2].GetOrCreateLabel().IsDeleted = true;

        string texts = Texts(chart);

        StringAssert.StartsWith(texts, "3|b");
        Assert.AreEqual(1, texts.Count(static character => character == '|'));
    }

    [TestMethod]
    public void Place_Funnel_IsInTheMiddleOfTheBar()
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Funnel, [3, 2, 1], ExtendedTestChart.Level("a,b,c"));
        chart.Series[0].GetOrCreateDataLabels().ShowValue = true;

        PlacedDataLabels labels = Place(deck, chart);

        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(250, labels.Labels[i].Text.Bounds.CenterX, 0.01);
            Assert.AreEqual(30 + (80 * (i + 0.5)), labels.Labels[i].Text.Bounds.CenterY, 0.01);
        }
    }

    [TestMethod]
    public void Compose_Treemap_NamesBranchesAndLeaves()
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Treemap, [2, 1, 1], ExtendedTestChart.Level("a,b,c"), ExtendedTestChart.Level("P,,Q"), ExtendedTestChart.Level("X,,Y"));
        ((TreemapSettings)chart.Series[0].Extended!).ParentLabelLayout = ParentLabelLayout.Banner;
        DataLabelSettings labels = chart.Series[0].GetOrCreateDataLabels();
        labels.ShowCategoryName = true;

        // The middle level has no labels.
        Assert.AreEqual("X|a|b|Y|c", Texts(chart));
        (labels.ShowValue, labels.Separator) = (true, " = ");
        StringAssert.Contains(Texts(chart), "a = 2");
    }

    [TestMethod]
    [DataRow(ChartType.Treemap)]
    [DataRow(ChartType.Sunburst)]
    public void Layout_Hierarchy_HasTheLabelsOfItsLeaves(ChartType type)
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, type, [2, 1, 1], ExtendedTestChart.Level("a,b,c"), ExtendedTestChart.Level("P,,Q"));
        chart.Series[0].GetOrCreateDataLabels().ShowCategoryName = true;

        ChartLayout layout = deck.GetLayout(chart);

        ChartTestDeck.AssertItems("a|b|c", layout.Series[0].Points.Select(static point => point.Label!.Text.Text));
        foreach (DataPointLayout point in layout.Series[0].Points)
        {
            ChartBox label = point.Label!.Text.Bounds;
            Assert.IsTrue(label.X >= point.Bounds.X && label.Y >= point.Bounds.Y && label.Right <= point.Bounds.Right && label.Bottom <= point.Bounds.Bottom, $"{label} is not in {point.Bounds}");
            Assert.IsTrue(point.Label is { EffectivePosition: null, IsManual: false, HasLeaderLine: false, Overlaps: false });
        }

        Assert.IsTrue(deck.GetLayout(chart, new ChartLayoutOptions { IncludeLabels = false }).Series[0].Points.All(static point => point.Label is null));
    }

    // Two lines of 132 points do not fit one above the other in the 240 points of the plot area.
    [TestMethod]
    [DataRow(10, false)]
    [DataRow(110, true)]
    public void Layout_NameOfABranchOverItsLeaf_CoversTheLabel(double size, bool overlaps)
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Treemap, [1], ExtendedTestChart.Level("a"), ExtendedTestChart.Level("P"));
        DataLabelSettings labels = chart.Series[0].GetOrCreateDataLabels();
        labels.ShowCategoryName = true;
        labels.TextFormat.DefaultRun.Size = PowerSharp.Primitives.Length.FromPoints(size);

        Assert.AreEqual(overlaps, deck.GetLayout(chart).Series[0].Points[0].Label!.Overlaps);
    }

    [TestMethod]
    public void Adapt_FormatOfAPoint_FillsItsBar()
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Funnel, [3, 2, 1], ExtendedTestChart.Level("a,b,c"));
        chart.Series[0].Points[1].GetOrCreateFormat().Format.Fill = ChartTestDeck.Solid(9);

        PlottedSeries series = ChartRenderInputBuilder.Build(chart).Groups[0].Series[0];

        Assert.AreEqual(ChartTestDeck.Solid(9), ChartFormatCache.Resolve(series, 1).Style.Fill);
        Assert.AreNotEqual(ChartTestDeck.Solid(9), ChartFormatCache.Resolve(series, 0).Style.Fill);
    }
}
