// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Data;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts;

/// <summary>New charts of every type on a slide (T16.18.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-230")]
[Requirement("FR-CHM-231")]
public sealed class AddChartTests
{
    private static readonly Rect2D s_bounds = new(Length.FromPoints(40), Length.FromPoints(50), Length.FromPoints(400), Length.FromPoints(300));

    public static IEnumerable<object[]> Types => ChartTypes.All.Where(static type => type is not (ChartType.Combination or ChartType.Unknown)).Select(static type => new object[] { type });

    [TestMethod]
    [DynamicData(nameof(Types))]
    public void EveryType_IsTheSameAfterASave(ChartType type)
    {
        Presentation presentation = NewDeck();
        ChartFrame frame = presentation.Slides[0].Shapes.Shapes.AddChart(type, s_bounds);
        NewChartData sample = ChartSampleData.Get(type);
        Assert.AreEqual(type, frame.Chart.Type);
        Assert.HasCount(sample.Series.Count, frame.Chart.Series);

        byte[] file = ChartDeck.Save(presentation);
        ChartFrame again = ChartDeck.FrameOf(Presentation.Load(new MemoryStream(file)));

        Chart chart = again.Chart;
        Assert.AreEqual(type, chart.Type);
        Assert.AreEqual(s_bounds, again.GetSlideBounds(BoundsKind.Frame));
        Assert.AreEqual((DataCharts.Refs(frame.Chart), DataCharts.Values(frame.Chart)), (DataCharts.Refs(chart), DataCharts.Values(chart)));
        for (int index = 0; index < sample.Series.Count; index++)
        {
            CollectionAssert.AreEqual(sample.Series[index].Values.ToArray(), Points(DataCharts.MainOf(chart.Series[index])));
            AssertCacheIsThatOfTheCells(chart, chart.Series[index]);
        }

        // The table covers the whole data, the empty corner included (section 6.8).
        Worksheet sheet = chart.Data.GetWorkbook().Worksheets[0];
        CellRange table = sheet.Tables.Single().Range;
        int columns = (sample.Levels?.Count ?? (sample.Dates is null && sample.XValues is null ? 0 : 1)) + (sample.Series.Count * (type is ChartType.Bubble or ChartType.BubbleWith3D ? 2 : 1));
        Assert.AreEqual((0, 0, sample.Series[0].Values.Count, columns - 1), (table.Start.Row, table.Start.Column, table.End.Row, table.End.Column));

        // SR-CHM-005
        string part = chart.Kind == ChartKind.Extended ? "ppt/charts/chartEx1.xml" : "ppt/charts/chart1.xml";
        using var zip = new ZipArchive(new MemoryStream(file));
        Assert.IsNotNull(zip.GetEntry(part));
        Assert.IsNotNull(zip.GetEntry("ppt/embeddings/Microsoft_Excel_Worksheet.xlsx"));
    }

    [TestMethod]
    [DynamicData(nameof(Types))]
    public void EveryType_IsOneStep(ChartType type)
    {
        Presentation presentation = NewDeck();
        long version = presentation.Version;

        ChartFrame frame = presentation.Slides[0].Shapes.Shapes.AddChart(type, s_bounds);

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreEqual("Chart " + (frame.Id - 1), frame.Name);
        presentation.History!.Undo();
        Assert.IsEmpty(presentation.Slides[0].Shapes.Shapes);
        presentation.History!.Redo();
        Assert.AreEqual(type, ((ChartFrame)presentation.Slides[0].Shapes.Shapes.Single()).Chart.Type);
    }

    [TestMethod]
    public void SeveralCharts_HaveOwnIdsAndParts()
    {
        Presentation presentation = NewDeck();
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        ChartFrame first = shapes.AddChart(ChartType.Pie, s_bounds);
        ChartFrame second = shapes.AddChart(ChartType.Funnel, s_bounds);
        ChartFrame back = shapes.InsertChart(0, ChartType.Line, s_bounds);
        ChartFrame last = shapes.AddChart(ChartType.Waterfall, s_bounds);

        Assert.AreEqual(4, shapes.Select(static shape => shape.Id).Distinct().Count());
        Assert.AreSame(back, shapes[0]);
        Assert.AreSame(first, shapes[1]);
        Assert.AreSame(second, shapes[2]);
        Assert.AreSame(last, shapes[3]);
        using var zip = new ZipArchive(new MemoryStream(ChartDeck.Save(presentation)));
        string[] charts = [.. zip.Entries.Select(static entry => entry.FullName).Where(static name => name.StartsWith("ppt/charts/chart", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
        Assert.AreEqual("ppt/charts/chart1.xml ppt/charts/chart2.xml ppt/charts/chartEx1.xml ppt/charts/chartEx2.xml", string.Join(" ", charts));
        Assert.HasCount(4, zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/embeddings/Microsoft_Excel_Worksheet", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void OwnData_IsUsed()
    {
        Presentation presentation = NewDeck();
        Chart chart = presentation.Slides[0].Shapes.Shapes.AddChart(ChartType.StackedBar, s_bounds, new NewChartData(["Q1", "Q2"], [new("North", [1, null]), new("South", [3, 4])])).Chart;

        Assert.AreEqual("B1:A2:A3:B2:B3 C1:A2:A3:C2:C3", DataCharts.Refs(chart));
        Assert.AreEqual("North 1,_ / South 3,4", DataCharts.Values(chart));
        Assert.AreEqual("Q1,Q2", DataCharts.Labels(chart));
        Assert.AreEqual(LegendPosition.Bottom, chart.Legend?.Position);
    }

    [TestMethod]
    public void DataThatDoesNotFit_AddsNothing()
    {
        Presentation presentation = NewDeck();
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        long version = presentation.Version;
        NewChartData one = new(["a"], [new("One", [1])]);

        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddChart(ChartType.Combination, s_bounds));
        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddChart(ChartType.Unknown, s_bounds));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shapes.AddChart((ChartType)999, s_bounds));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shapes.AddChart(ChartType.Pie, new Rect2D(Length.Zero, Length.Zero, new Length(-1), Length.Zero)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shapes.InsertChart(1, ChartType.Pie, s_bounds));
        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddChart(ChartType.HighLowClose, s_bounds, one));
        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddChart(ChartType.ScatterWithMarkers, s_bounds, one));
        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddChart(ChartType.Bubble, s_bounds, new NewChartData([new("One", [1])]) { XValues = [1] }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddChart(ChartType.Line, s_bounds, one with { XValues = [1] }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddChart(ChartType.Treemap, s_bounds, new NewChartData([new("One", [1])])));
        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddChart(ChartType.Line, s_bounds, new NewChartData([new("One", [double.NaN])])));

        Assert.AreEqual(version, presentation.Version);
        Assert.IsEmpty(shapes);
    }

    [TestMethod]
    [Requirement("FR-CHM-237")]
    [DataRow(ChartType.Histogram, "Category Bottom 0, Value Left")]
    [DataRow(ChartType.Pareto, "Category Bottom 0, Value Left, Value Right")]
    [DataRow(ChartType.BoxAndWhisker, "Category Bottom 50, Value Left")]
    [DataRow(ChartType.Waterfall, "Category Bottom 50, Value Left")]
    [DataRow(ChartType.Funnel, "Category Left 6")]
    [DataRow(ChartType.Treemap, "")]
    [DataRow(ChartType.Sunburst, "")]
    [DataRow(ChartType.RegionMap, "")]
    public void AxesOfExtendedTypes(ChartType type, string expected)
    {
        Chart chart = NewDeck().Slides[0].Shapes.Shapes.AddChart(type, s_bounds).Chart;

        Assert.AreEqual(expected, string.Join(", ", chart.PlotArea.Axes.Select(static axis => axis.Kind + " " + axis.Position + (axis.CategoryGapWidth is { } gap ? " " + gap : ""))));
    }

    private static Presentation NewDeck()
    {
        var presentation = Presentation.Create(new CreateOptions { EnableHistory = true });
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.Name == "Blank"));
        return presentation;
    }

    private static double?[] Points(ChartValues values)
    {
        return [.. Enumerable.Range(0, values.PointCount).Select(index => values[index] is { Kind: ChartValueKind.Number, Number: var number } ? number : (double?)null)];
    }

    private static void AssertCacheIsThatOfTheCells(Chart chart, ChartSeries series)
    {
        ChartValues values = DataCharts.MainOf(series);
        DataBlock block = DataBlock.Parse(values.Formula)!.Value;
        Worksheet sheet = chart.Data.GetWorkbook().Worksheets[0];
        CollectionAssert.AreEqual(Enumerable.Range(block.FirstRow, block.LastRow - block.FirstRow + 1).Select(row => (double?)sheet[row, block.FirstColumn].Value.Number).ToArray(), Points(values));
        Assert.AreEqual(sheet[block.FirstRow - 1, block.FirstColumn].Value.Text, series.Name.PlainText);
    }
}
