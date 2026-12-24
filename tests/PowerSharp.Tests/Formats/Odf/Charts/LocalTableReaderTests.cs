// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formats.Odf.Charts;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LocalTableReaderTests
{
    private const string Row = "<table:table-row>";
    private const string RowEnd = "</table:table-row>";

    [TestMethod]
    [DataRow("local-table.$B$2:.$B$5", 1, 1, 4, 1)]
    [DataRow("local-table.B2:.C5", 1, 1, 4, 2)]
    [DataRow("local-table.$A$1", 0, 0, 0, 0)]
    [DataRow("'local-table'.$AA$10:'local-table'.$AB$12", 9, 26, 11, 27)]
    [Requirement("FR-ODP-272")]
    public void ParseList_OneRange_GivesRowsAndColumns(string text, int firstRow, int firstColumn, int lastRow, int lastColumn)
    {
        IReadOnlyList<LocalRange>? ranges = LocalRange.ParseList(text);

        Assert.IsNotNull(ranges);
        Assert.HasCount(1, ranges);
        Assert.AreEqual((firstRow, firstColumn, lastRow, lastColumn), (ranges[0].FirstRow, ranges[0].FirstColumn, ranges[0].LastRow, ranges[0].LastColumn));
        Assert.AreEqual("local-table", ranges[0].Table);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("local-table.$2$B")]
    [DataRow("1 2 3")]
    [Requirement("FR-ODP-272")]
    public void ParseList_NoAddress_GivesNull(string? text)
    {
        Assert.IsNull(LocalRange.ParseList(text));
    }

    [TestMethod]
    [Requirement("FR-ODP-270")]
    [Requirement("FR-ODP-272")]
    public void Chart_WithHeaderRowAndColumn_HasNamesCategoriesAndValues()
    {
        using var run = OdfChartRun.Plot("bar");

        IReadOnlyList<ChartSeries> series = run.Chart.Series;
        CollectionAssert.AreEqual((string[])["S1", "S2"], series.Select(static item => item.GetEffectiveName()).ToArray());
        CollectionAssert.AreEqual((string[])["A", "B", "C"], OdfChartRun.Texts(series[1].Categories));
        CollectionAssert.AreEqual((double?[])[1, 2, 3], OdfChartRun.Numbers(series[0].Values));
        CollectionAssert.AreEqual((double?[])[11, 12, 13], OdfChartRun.Numbers(series[1].Values));
        ShapeFrame frame = run.Shape.GetEffectiveFrame().Value;
        Assert.AreEqual((360_000L, 720_000L, 1_440_000L, 1_080_000L), (frame.X.Emu, frame.Y.Emu, frame.Width.Emu, frame.Height.Emu));
        Assert.IsEmpty(run.Read.ShapeCodes);
    }

    [TestMethod]
    [Requirement("FR-ODP-272")]
    public void Chart_Loaded_KeepsItsDataInAWorkbook()
    {
        using var run = OdfChartRun.Plot("line");

        Assert.IsTrue(run.Chart.Data.HasWorkbook);
        Worksheet sheet = run.Chart.Data.GetWorkbook().Worksheets[0];
        Assert.AreEqual("S2", sheet[0, 2].Value.Text);
        Assert.AreEqual(13d, sheet[3, 2].Value.Number);

        // An edit of the workbook reaches the chart, as in one that was made here.
        sheet[1, 1].SetValue(42);
        _ = run.Chart.Data.Refresh();
        Assert.AreEqual(42d, run.Chart.Series[0].Values[0].Number);
    }

    [TestMethod]
    [Requirement("FR-ODP-272")]
    public void Table_EveryValueType_IsRead()
    {
        string cells = Cell("float", "office:value=\"1.5\"") + Cell("percentage", "office:value=\"0.25\"") + Cell("currency", "office:value=\"9.99\" office:currency=\"EUR\"")
            + Cell("date", "office:date-value=\"2026-01-04\"") + Cell("time", "office:time-value=\"PT12H\"") + Cell("boolean", "office:boolean-value=\"true\"")
            + Cell("string", string.Empty, "text") + "<table:table-cell/>";
        using OdfChartRun run = Read("<table:table table:name=\"local-table\"><table:table-rows>" + Row + "<table:table-cell/><table:table-cell office:value-type=\"string\"><text:p>N</text:p></table:table-cell>" + RowEnd
            + string.Concat(cells.Split('#', StringSplitOptions.RemoveEmptyEntries).Select(static cell => Row + "<table:table-cell/>" + cell + RowEnd)) + "</table:table-rows></table:table>", 9);

        double?[] values = OdfChartRun.Numbers(run.Chart.Series[0].Values);
        Assert.AreEqual(1.5, values[0]);
        Assert.AreEqual(0.25, values[1]);
        Assert.AreEqual(9.99, values[2]);
        Assert.AreEqual(46026d, values[3]);
        Assert.AreEqual(0.5, values[4]);
        Assert.AreEqual(0d, values[6], "a chart draws a text as zero (spec 16)");
        Assert.HasCount(7, values, "the empty cell at the end is no point");
    }

    [TestMethod]
    [Requirement("FR-ODP-272")]
    public void Table_RepeatedCellsAndRows_AreExpanded()
    {
        using OdfChartRun run = Read(
            "<table:table table:name=\"local-table\"><table:table-rows>" + Row + "<table:table-cell table:number-columns-repeated=\"2\"/>" + RowEnd
            + "<table:table-row table:number-rows-repeated=\"3\"><table:table-cell/>" + Cell("float", "office:value=\"7\"").TrimEnd('#') + RowEnd + "</table:table-rows></table:table>",
            4);

        CollectionAssert.AreEqual((double?[])[7, 7, 7], OdfChartRun.Numbers(run.Chart.Series[0].Values));
    }

    [TestMethod]
    [Requirement("FR-ODP-272")]
    public void Chart_WithAddressesOfAnotherTable_TakesTheColumnsInTheirOrder()
    {
        using var run = OdfChartRun.Open(
            "chart:class=\"chart:bar\"",
            "<chart:plot-area><chart:series chart:values-cell-range-address=\"Sheet7.$K$2:.$K$4\"/><chart:series chart:values-cell-range-address=\"Sheet7.$L$2:.$L$4\"/></chart:plot-area>" + OdfChartRun.Table(2));

        CollectionAssert.AreEqual((double?[])[11, 12, 13], OdfChartRun.Numbers(run.Chart.Series[1].Values));
        Assert.AreEqual("S2", run.Chart.Series[1].GetEffectiveName());
        Assert.IsGreaterThan(0, run.Read.Count("PS2325"));
    }

    [TestMethod]
    [Requirement("FR-ODP-279")]
    public void Chart_Damaged_IsItsPicture()
    {
        using var run = OdfChartRun.Open("chart:class=\"chart:bar\"", "<chart:plot-area><chart:series/>");

        Assert.IsInstanceOfType<PictureFrame>(run.Shape);
        Assert.AreEqual(1, run.Read.Count("PS2318"));
    }

    private static string Cell(string type, string value, string text = "")
    {
        return "<table:table-cell office:value-type=\"" + type + "\" " + value + "><text:p>" + text + "</text:p></table:table-cell>#";
    }

    private static OdfChartRun Read(string table, int rows)
    {
        return OdfChartRun.Open("chart:class=\"chart:bar\"", "<chart:plot-area><chart:series chart:values-cell-range-address=\"local-table.$B$2:.$B$" + rows + "\" chart:label-cell-address=\"local-table.$B$1\"/></chart:plot-area>" + table);
    }
}
