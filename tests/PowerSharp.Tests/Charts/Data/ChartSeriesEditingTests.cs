// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts.Data;

/// <summary>Adding, moving and removing of series, their names and values (T16.17.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-046")]
[Requirement("FR-CHM-049")]
[Requirement("FR-CHM-251")]
[Requirement("FR-CHM-252")]
public sealed class ChartSeriesEditingTests
{
    [TestMethod]
    public void AddSeries_TakesTheColumnBehindTheData_AndMovesFormulasAway()
    {
        Chart chart = DataCharts.Small();
        Worksheet sheet = chart.Data.GetWorkbook().Worksheets[0];
        sheet[1, 3].SetFormula("SUM(B2:C2)");

        ChartSeries added = chart.Data.AddSeries("West", [5, null, 7]);

        Assert.AreEqual((2, 2, ChartType.ClusteredColumn), (added.Index, added.Order, added.Type));
        Assert.AreEqual("B1:A2:A3:B2:B3 C1:A2:A3:C2:C3 D1:A2:A3:D2:D4", DataCharts.Refs(chart));
        Assert.AreEqual("North 1,2 / South 3,4 / West 5,_,7", DataCharts.Values(chart));
        Assert.AreEqual("SUM(B2:C2)", sheet[1, 4].Formula);
        SpreadsheetTable table = Assert.ContainsSingle(sheet.Tables);
        Assert.AreEqual((3, 3), (table.Range.End.Row, table.Range.End.Column));
        Assert.AreEqual("Column1 North South West", string.Join(' ', table.Columns));
    }

    [TestMethod]
    [Requirement("FR-CHM-283")]
    public void ResizedTable_IsReportedWhenTheChartIsSaved()
    {
        var sink = new CollectingDiagnosticsSink();
        var loaded = Presentation.Load(new System.IO.MemoryStream(ChartDeck.Save(DataCharts.Small().Presentation!)), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        _ = ChartDeck.FrameOf(loaded).Chart.Data.AddSeries("West", [5]);

        Chart again = ChartDeck.FrameOf(Presentation.Load(new System.IO.MemoryStream(ChartDeck.Save(loaded, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } })))).Chart;

        Assert.Contains("PS1622", sink.Diagnostics.Select(static item => item.Code.ToString()).ToArray());
        Assert.AreEqual(3, again.Data.GetWorkbook().Worksheets[0].Tables[0].Range.End.Column);
    }

    [TestMethod]
    public void InsertSeries_TakesTheColumnOfTheOneThere_AndTheSmallestFreeIndex()
    {
        Chart chart = DataCharts.Small();
        chart.Data.RemoveSeries(chart.Series[0]);

        ChartSeries added = chart.Data.InsertSeries(0, "First", [8, 9]);

        Assert.AreEqual((0, 0), (added.Index, added.Order));
        Assert.AreEqual("C1:A2:A3:C2:C3 D1:A2:A3:D2:D3", DataCharts.Refs(chart));
        Assert.AreEqual("First 8,9 / South 3,4", DataCharts.Values(chart));
        Assert.AreEqual("0 1", string.Join(' ', chart.Series.Select(static series => series.Order)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => chart.Data.InsertSeries(3, "x", [1]));
    }

    [TestMethod]
    public void AddSeries_InRows_AndForBubbles()
    {
        Chart rows = DataCharts.Small();
        rows.Data.SwitchRowColumn();
        _ = rows.Data.AddSeries("c", [5, 6]);
        Assert.AreEqual("A2:B1:C1:B2:C2 A3:B1:C1:B3:C3 A4:B1:C1:B4:C4", DataCharts.Refs(rows));
        Assert.AreEqual("Column1 North South / a 1 3 / b 2 4 / c 5 6", DataCharts.Cells(rows, 4, 3));

        Chart bubbles = DataCharts.New(ChartType.Bubble);
        ChartSeries added = bubbles.Data.AddSeries("More", [1, 2, 3]);
        Assert.AreEqual("B1:A2:A4:B2:B4:C2:C4 D1:A2:A4:D2:D4:E2:E4", DataCharts.Refs(bubbles));
        Assert.AreEqual("1,1,1", DataCharts.Text(added.BubbleSizes!));
        Assert.AreEqual("Sheet1!$A$1:$E$4", bubbles.Data.GetDataRange());
    }

    [TestMethod]
    public void AddSeries_OfAnotherType_MakesACombination()
    {
        Chart chart = DataCharts.Small();
        ChartSeries line = chart.Data.AddSeries("Trend", [2, 3], ChartType.Line);

        Assert.AreEqual((ChartType.Line, ChartType.Combination, 2), (line.Type, chart.Type, chart.PlotArea.Groups.Count));
        Assert.AreEqual("Sheet1!$A$1:$D$3", chart.Data.GetDataRange());
        _ = Assert.ThrowsExactly<ChartCombinationException>(() => chart.Data.AddSeries("Slice", [1], ChartType.Pie));
        Assert.HasCount(3, chart.Series);
    }

    [TestMethod]
    [Requirement("FR-CHM-255")]
    public void AddSeries_ToLiterals_IsLiteral()
    {
        Chart chart = DataCharts.Literal();
        ChartSeries added = chart.Data.AddSeries("South", [3, null]);

        Assert.AreEqual((ChartValueSource.NumberLiterals, ChartTextKind.Literal), (added.Values.Source, added.Name.Kind));
        Assert.AreEqual("a,b", DataCharts.Labels(chart, 1));
        chart.Series[0].SetValues([4]);
        chart.Series[0].SetName("N");
        Assert.AreEqual("N 4 / South 3,_", DataCharts.Values(chart));
        Assert.IsFalse(chart.Data.HasWorkbook);
    }

    [TestMethod]
    public void AddSeries_ToAnEmptyChart_MakesAWorkbook()
    {
        Chart chart = DataCharts.Empty();
        _ = chart.Data.AddSeries("Only", [1, 2]);
        chart.Data.Categories.Set(["a", "b"]);

        Assert.AreEqual("B1:A2:A3:B2:B3", DataCharts.Refs(chart));
        Assert.AreEqual("Column1 Only / a 1 / b 2", DataCharts.Cells(DataCharts.Reload(chart), 3, 2));
        Assert.HasCount(2, chart.PlotArea.Axes);
    }

    [TestMethod]
    public void NumberThatIsNotFinite_IsRefused()
    {
        Chart chart = DataCharts.Small();
        _ = Assert.ThrowsExactly<ArgumentException>(() => chart.Data.AddSeries("x", [double.NaN]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => chart.Series[0].SetValues([double.PositiveInfinity]));
        Assert.AreEqual("North 1,2 / South 3,4", DataCharts.Values(chart));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RemoveSeries_TakesItsParts_AndTheCellsOnlyWhenAsked(bool clearCells)
    {
        Chart chart = DataCharts.Small();
        ChartSeries north = chart.Series[0];
        _ = north.AddTrendline(TrendlineType.Linear);
        _ = north.SetErrorBars(ErrorBarDirection.Y, ErrorBarValueType.Fixed, 1);
        north.Points[0].GetOrCreateFormat().InvertIfNegative = true;

        chart.Data.RemoveSeries(north, clearCells);

        Assert.AreEqual("South 3,4", DataCharts.Values(chart));
        Assert.AreEqual((1, 0), (chart.Series[0].Index, chart.Series[0].Order));
        Assert.AreEqual(clearCells ? "Column1 South _ / a 3 _ / b 4 _" : "Column1 North South / a 1 3 / b 2 4", DataCharts.Cells(chart, 3, 3));
        Assert.AreEqual(clearCells ? "B1:A2:A3:B2:B3" : "C1:A2:A3:C2:C3", DataCharts.Refs(chart));
        string written = ChartWriting.Write(chart);
        foreach (string element in new[] { "c:trendline", "c:errBars", "c:dPt" })
        {
            Assert.DoesNotContain(element, written);
        }
    }

    [TestMethod]
    public void RemoveSeries_KeepsAColumnThatAnotherOneUses()
    {
        Chart chart = DataCharts.Small();
        chart.Series[1].Values.SetReference("Sheet1!$B$2:$B$3");
        chart.Data.RemoveSeries(chart.Series[0], clearCells: true);
        Assert.AreEqual("South 1,2", DataCharts.Values(chart));
        _ = Assert.ThrowsExactly<ArgumentException>(() => chart.Data.RemoveSeries(DataCharts.Small().Series[0]));
    }

    [TestMethod]
    public void MoveSeries_ChangesTheOrderOnly()
    {
        Chart chart = DataCharts.New();
        chart.Data.MoveSeries(chart.Series[2], 0);

        Assert.AreEqual("Series 3 Series 1 Series 2", string.Join(' ', chart.Series.Select(static series => series.Name.PlainText)));
        Assert.AreEqual("2 0 1", string.Join(' ', chart.Series.Select(static series => series.Index)));
        Assert.AreEqual("0 1 2", string.Join(' ', chart.Series.Select(static series => series.Order)));
        Assert.StartsWith("D1:A2:A5:D2:D5", DataCharts.Refs(chart));
    }

    [TestMethod]
    [Requirement("FR-CHM-151")]
    public void LegendOverrides_StayWithTheirSeries()
    {
        Chart chart = DataCharts.New();
        chart.Legend!.HideEntry(1);

        chart.Data.MoveSeries(chart.Series[1], 2);
        Assert.AreEqual("Series 2", Hidden(chart));
        _ = chart.Data.InsertSeries(0, "New", [1]);
        Assert.AreEqual("Series 2", Hidden(chart));
        chart.Data.RemoveSeries(chart.Series[1]);
        Assert.AreEqual("Series 2", Hidden(chart));
        chart.Data.RemoveSeries(chart.Series.Single(static series => series.Name.PlainText == "Series 2"));
        Assert.AreEqual(string.Empty, Hidden(chart));
        Assert.IsEmpty(chart.Legend.OverrideList.All);
    }

    [TestMethod]
    public void SetName_WritesTheHeaderCellAndTheTableColumn()
    {
        Chart chart = DataCharts.Small();
        chart.Series[1].SetName("Süd");
        Assert.AreEqual("North 1,2 / Süd 3,4", DataCharts.Values(chart));
        Assert.AreEqual("Süd", chart.Data.GetWorkbook().Worksheets[0].Tables[0].Columns[2]);
    }

    [TestMethod]
    public void SetValues_GrowsAndShrinks_AndKeepsCellsBelow()
    {
        Chart chart = DataCharts.Small();
        Worksheet sheet = chart.Data.GetWorkbook().Worksheets[0];
        sheet[3, 1].SetFormula("SUM(B2:B3)");

        chart.Series[0].SetValues([1, null, 3]);

        Assert.AreEqual("B1:A2:A3:B2:B4 C1:A2:A3:C2:C3", DataCharts.Refs(chart));
        Assert.AreEqual("North 1,_,3 / South 3,4", DataCharts.Values(chart));
        Assert.IsNotNull(sheet[4, 1].Formula);

        chart.Series[0].SetValues([9]);
        Assert.AreEqual("B1:A2:A3:B2 C1:A2:A3:C2:C3", DataCharts.Refs(chart));
        Assert.AreEqual("Column1 North South / a 9 3 / b _ 4", DataCharts.Cells(chart, 3, 3));
    }

    [TestMethod]
    public void SetValues_OfAUnion_NeedsTheSameNumber()
    {
        Chart chart = DataCharts.Small();
        chart.Series[0].Values.SetReference("(Sheet1!$B$2,Sheet1!$C$3)");
        chart.Series[0].SetValues([7, 8]);
        Assert.AreEqual("Column1 North South / a 7 3 / b 2 8", DataCharts.Cells(chart, 3, 3));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => chart.Series[0].SetValues([1]));
    }

    private static string Hidden(Chart chart)
    {
        return string.Join(' ', chart.Legend!.GetEntries().Where(static entry => entry.IsDeleted).Select(static entry => entry.Text));
    }
}
