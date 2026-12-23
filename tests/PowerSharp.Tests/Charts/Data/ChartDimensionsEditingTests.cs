// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Charts.Data;

/// <summary>The setters of the dimensions that only some kinds have, new points, and the data of extended charts (T16.17.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-253")]
[Requirement("FR-CHM-254")]
[Requirement("FR-CHM-221")]
public sealed class ChartDimensionsEditingTests
{
    public static IEnumerable<object[]> Types => ChartTypes.All.Where(static type => ChartPresets.Find(type) is not null).Select(static type => new object[] { type });

    [TestMethod]
    public void XValues_OfTheOnlySeries_ChangeInPlace()
    {
        Chart chart = DataCharts.New(ChartType.ScatterWithMarkers);

        chart.Series[0].SetXValues([10, null, 30]);
        chart.Series[0].SetYValues([1, 2, 3]);

        Assert.AreEqual("B1:A2:A4:B2:B4", DataCharts.Refs(chart));
        Assert.AreEqual("Column1 Y-Values / 10 1 / _ 2 / 30 3 / _ _", DataCharts.Cells(chart, 5, 2));
        Assert.AreEqual("10,_,30", DataCharts.Text(DataCharts.Reload(chart).Series[0].XValues));
    }

    [TestMethod]
    public void XValues_ThatSeriesShare_GetALineOfTheirOwn()
    {
        Chart chart = DataCharts.New(ChartType.ScatterWithMarkers, new NewChartData([new("One", [1, 2]), new("Two", [3, 4])]) { XValues = [5, 6] });

        chart.Series[1].SetXValues([7, 8]);

        Assert.AreEqual("B1:A2:A3:B2:B3 D1:C2:C3:D2:D3", DataCharts.Refs(chart));
        Assert.AreEqual("5,6", DataCharts.Labels(chart));
        Assert.AreEqual("7,8", DataCharts.Labels(chart, 1));
        Assert.AreEqual("5 1 7 3 / 6 2 8 4", DataCharts.Cells(chart, 3, 4)[(DataCharts.Cells(chart, 1, 4).Length + 3)..]);
    }

    [TestMethod]
    public void BubbleSizes_Change()
    {
        Chart chart = DataCharts.New(ChartType.Bubble);

        chart.Series[0].SetBubbleSizes([1, 2, 3.5]);

        Assert.AreEqual("B1:A2:A4:B2:B4:C2:C4", DataCharts.Refs(chart));
        Assert.AreEqual("1,2,3.5", DataCharts.Text(DataCharts.Reload(chart).Series[0].BubbleSizes!));
    }

    [TestMethod]
    [DataRow(ChartType.Treemap)]
    [DataRow(ChartType.Sunburst)]
    public void Sizes_ChangeAndGrow(ChartType type)
    {
        Chart chart = DataCharts.New(type, new NewChartData(["a", "b"], [new("Size", [1, 2])]));

        chart.Series[0].SetSizes([4, 5, 6]);

        Assert.AreEqual("B1:A2:A3:B2:B4", DataCharts.Refs(chart));
        Assert.AreEqual("4,5,6", DataCharts.Text(DataCharts.Reload(chart).Series[0].Sizes!));
        Assert.AreEqual(0, chart.Series[0].Values.PointCount);
        chart.Series[0].SetValues([7]);
        Assert.AreEqual("7", DataCharts.Text(chart.Series[0].Sizes!));
    }

    [TestMethod]
    public void ColorValuesAndEntities_OfAMap()
    {
        Chart chart = DataCharts.New(ChartType.RegionMap, new NewChartData(["Canada", "India"], [new("People", [1, 2])]));
        Assert.AreEqual("B1:A2:A3:B2:B3", DataCharts.Refs(chart));

        chart.Series[0].SetColorValues([3, 4]);
        chart.Series[0].SetEntityIds(["id1", null]);

        ChartSeries series = DataCharts.Reload(chart).Series[0];
        Assert.AreEqual("3,4", DataCharts.Text(series.ColorValues!));
        Assert.AreEqual("id1,_", DataCharts.Text(series.EntityIds!));
        Assert.AreEqual("Sheet1!$C$2:$C$3", series.EntityIds!.Formula);

        chart.Series[0].SetColorValues(["north", "south"]);

        Assert.AreEqual("north,south", DataCharts.Text(chart.Series[0].ColorValues!));
        Assert.IsFalse(DataCharts.Reload(chart).Series[0].ColorValues!.IsNumeric);
    }

    [TestMethod]
    [Requirement("FR-CHM-255")]
    public void LiteralData_StaysLiteral()
    {
        Chart chart = DataCharts.Literal();
        ChartSeries series = chart.Series[0];

        ChartDataPoint point = series.AddPoint("c", 3);

        Assert.AreEqual((2, 3d), (point.Index, point.Value.Number));
        Assert.AreEqual((ChartValueSource.StringLiterals, "a,b,c"), (series.Categories.Source, DataCharts.Labels(chart)));
        Assert.AreEqual((ChartValueSource.NumberLiterals, "1,2,3"), (series.Values.Source, DataCharts.Text(series.Values)));
        Assert.AreEqual(ChartDataSourceKind.None, chart.Data.SourceKind);
    }

    [TestMethod]
    public void ADimension_ThatTheKindDoesNotHave_IsRefused()
    {
        ChartSeries column = DataCharts.New().Series[0];
        ChartSeries scatter = DataCharts.New(ChartType.ScatterWithMarkers).Series[0];

        Assert.Contains("ClusteredColumn has no X values", Assert.ThrowsExactly<InvalidOperationException>(() => column.SetXValues([1])).Message);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => column.SetYValues([1]));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => scatter.SetBubbleSizes([1]));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => column.SetSizes([1]));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => column.SetColorValues([1]));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => column.SetEntityIds(["x"]));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => scatter.AddPoint("a", 1));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => scatter.AddPoint(1, 2, 3));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => column.AddPoint(1d, 2d));
        _ = Assert.ThrowsExactly<ArgumentException>(() => scatter.AddPoint(double.NaN, 2));
    }

    [TestMethod]
    public void ErrorBars_TakeTheirAmountsFromCells()
    {
        Chart chart = DataCharts.Small();
        ErrorBars bars = chart.Series[0].SetErrorBars(ErrorBarDirection.Y, ErrorBarValueType.Fixed, 1);

        bars.SetCustomReferences("=Sheet1!$C$2:$C$3", null);

        Assert.AreEqual((ErrorBarValueType.Custom, "Sheet1!$C$2:$C$3", null), (bars.ValueType, bars.Plus!.Formula, bars.Minus));
        Assert.AreEqual("3,4", DataCharts.Text(bars.Plus));
        chart.Series[1].SetValues([8, 9]);
        Assert.AreEqual("8,9", DataCharts.Text(DataCharts.Reload(chart).Series[0].ErrorBars[0].Plus!));

        _ = Assert.ThrowsExactly<FormulaSyntaxException>(() => bars.SetCustomReferences(null, "1+"));
        Assert.AreEqual("8,9", DataCharts.Text(bars.Plus));
    }

    [TestMethod]
    [DynamicData(nameof(Types))]
    public void APoint_IsAddedToEveryKind(ChartType type)
    {
        Chart chart = DataCharts.New(type);
        ChartSeries series = chart.Series[0];
        int count = series.PointCount;
        int others = chart.Series.Count - 1;

        ChartDataPoint point = ChartTypes.GetTraits(type) switch
        {
            { UsesBubbleSizes: true } => series.AddPoint(9, 8, 7),
            { UsesXValues: true } => series.AddPoint(9, 8),
            { UsesCategories: false } => series.AddPoint(8),
            _ when type is ChartType.Treemap or ChartType.Sunburst => series.AddPoint(["Branch 2", "Stem 4", "New"], 8),
            _ => series.AddPoint("New", 8),
        };

        Assert.AreEqual(count, point.Index);
        Assert.IsNotNull(chart.Data.GetDataRange());
        Chart again = DataCharts.Reload(chart);
        Assert.AreEqual((DataCharts.Refs(chart), DataCharts.Values(chart)), (DataCharts.Refs(again), DataCharts.Values(again)));
        Assert.AreEqual(count + 1, again.Series[0].PointCount);
        Assert.EndsWith(",8", DataCharts.Text(DataCharts.MainOf(again.Series[0])));
        Assert.AreEqual(others, again.Series.Skip(1).Count(item => DataCharts.Text(DataCharts.MainOf(item)).EndsWith(",_", StringComparison.Ordinal)));
        if (ChartTypes.GetTraits(type).UsesCategories)
        {
            Assert.EndsWith("New", DataCharts.Labels(again).Replace("<_", "", StringComparison.Ordinal));
        }

        CellRange table = again.Data.GetWorkbook().Worksheets[0].Tables[0].Range;
        Assert.AreEqual(count + 1, table.End.Row);
    }

    [TestMethod]
    public void Paths_JoinTheBranchBefore_AndCanEndEarly()
    {
        Chart chart = DataCharts.New(ChartType.Treemap, new NewChartData([new("Size", [1])]) { Levels = [["a"], ["P"]] });
        Assert.AreEqual("C1:A2:B2:C2", DataCharts.Refs(chart));

        _ = chart.Series[0].AddPoint(["P", "b"], 2);
        _ = chart.Series[0].AddPoint(["Q", "b"], 3);
        _ = chart.Series[0].AddPoint(["R"], 4);

        Assert.AreEqual("P a 1 / _ b 2 / Q b 3 / R _ 4", DataCharts.Cells(chart, 5, 3)[(DataCharts.Cells(chart, 1, 3).Length + 3)..]);
        Assert.AreEqual("a<P,b<_,b<Q,_<R", DataCharts.Labels(DataCharts.Reload(chart)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => chart.Series[0].AddPoint(["1", "2", "3"], 4));
        _ = Assert.ThrowsExactly<ArgumentException>(() => chart.Series[0].AddPoint([], 4));
    }

    [TestMethod]
    public void TheSubtotalsOfAWaterfall_MoveWithTheirPoints()
    {
        Chart chart = DataCharts.New(ChartType.Waterfall);
        var settings = (WaterfallSettings)chart.Series[0].Extended!;
        settings.SetSubtotal(4, true);

        chart.Data.Categories.Insert(1, "Between");
        Assert.AreEqual("5", string.Join(",", settings.Subtotals));
        chart.Data.Categories.RemoveAt(0);
        Assert.AreEqual("4", string.Join(",", settings.Subtotals));
        _ = chart.Series[0].AddPoint("Total", 100);

        Assert.AreEqual("4", string.Join(",", ((WaterfallSettings)DataCharts.Reload(chart).Series[0].Extended!).Subtotals));
        chart.Data.Categories.RemoveAt(4);
        Assert.IsEmpty(settings.Subtotals);
    }

    [TestMethod]
    public void ExtendedCharts_HaveTheSameEditsAsOthers()
    {
        Chart chart = DataCharts.New(ChartType.BoxAndWhisker, new NewChartData(["a", "a"], [new("One", [1, 2])]));

        ChartSeries two = chart.Data.AddSeries("Two", [3, 4]);
        two.SetName("Second");
        chart.Data.Categories.Set(["b", "c"]);
        Assert.AreEqual("Column1 One Second / b 1 3 / c 2 4", DataCharts.Cells(chart, 3, 3));
        Assert.AreEqual("Sheet1!$A$1:$C$3", chart.Data.GetDataRange());
        chart.Data.RemoveSeries(chart.Series[0], clearCells: true);

        Assert.AreEqual("B1:A2:A3:B2:B3", DataCharts.Refs(DataCharts.Reload(chart)));
        Assert.AreEqual("Second 3,4", DataCharts.Values(DataCharts.Reload(chart)));
        _ = Assert.ThrowsExactly<ChartCombinationException>(() => chart.Data.AddSeries("Three", [1], ChartType.Funnel));
        chart.Data.RemoveSeries(chart.Series[0]);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => chart.Data.AddSeries("Three", [1]));
        Assert.AreEqual(ChartType.BoxAndWhisker, chart.Data.AddSeries("Three", [1], ChartType.BoxAndWhisker).Type);
    }

    [TestMethod]
    public void DataRange_OfAHierarchy_HasTheSizesInTheLastColumn()
    {
        Chart chart = DataCharts.New(ChartType.Sunburst);
        Assert.AreEqual("Sheet1!$A$1:$D$7", chart.Data.GetDataRange());

        chart.Data.SetDataRange("Sheet1!$B$1:$D$5");

        Assert.AreEqual("D1:B2:C5:D2:D5", DataCharts.Refs(chart));
        Assert.AreEqual("Leaf 1<Stem 1,Leaf 2<_,Leaf 3<Stem 2,Leaf 4<Stem 3", DataCharts.Labels(chart));
        _ = Assert.ThrowsExactly<InvalidOperationException>(chart.Data.SwitchRowColumn);
    }

    [TestMethod]
    public void DataRange_OfAHistogram_HasNoCategories_UnlessTheyAreTexts()
    {
        Chart chart = DataCharts.New(ChartType.Pareto);
        Assert.AreEqual("A1::A2:A13", DataCharts.Refs(chart));

        chart.Data.Categories.Set(["x", "y"]);
        Assert.AreEqual("B1:A2:A3:B2:B13", DataCharts.Refs(chart));
        chart.Data.SetDataRange("Sheet1!$A$1:$B$4");
        Assert.AreEqual("B1:A2:A4:B2:B4", DataCharts.Refs(chart));
        chart.Data.SetDataRange("Sheet1!$B$1:$B$4");

        Assert.AreEqual("B1::B2:B4", DataCharts.Refs(chart));
    }

    [TestMethod]
    public void APoint_IsOneStep()
    {
        Chart chart = DataCharts.Small();
        long version = chart.Presentation!.Version;

        _ = chart.Series[1].AddPoint("c", 9);

        Assert.AreEqual("Column1 North South / a 1 3 / b 2 4 / c _ 9", DataCharts.Cells(chart, 4, 3));
        Assert.AreEqual(version + 1, chart.Presentation.Version);
        chart.Presentation.History!.Undo();
        Assert.AreEqual("North 1,2 / South 3,4", DataCharts.Values(chart));
    }
}
