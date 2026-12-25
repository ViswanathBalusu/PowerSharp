// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of the view of a workbook and of ranges (T31.26.08, FR-IMP-424, FR-IMP-426).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class WorkbookViewTests
{
    // Three thousand whole rows are 49 million cells, of which the worksheet has one.
    [TestMethod]
    [Requirement("FR-IMP-426")]
    [Requirement("FR-IMP-500")]
    public void ALargeRangeWithLittleInIt_TakesLittleMemory()
    {
        using Workbook workbook = SheetPackages.Open("<cols><col min=\"3\" max=\"3\" style=\"1\"/></cols>" + TableRefreshTests.LastCell, null, null, null, SheetPackages.Styles("<cellXfs><xf/><xf/></cellXfs>"));
        _ = workbook.GetCell("A1");
        long before = GC.GetAllocatedBytesForCurrentThread();
        WorkbookRange range = workbook.GetRange("A1:XFD3000");
        long used = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsLessThan(2_000_000, used);
        Assert.AreEqual(3000 * 16384, range.Cells.Count);
        Assert.AreEqual("first", range[0, 0].FormattedText);
        Assert.AreEqual(("C2", 1, CellValueKind.Empty), (range[1, 2].Name, range[1, 2].StyleIndex, range[1, 2].Value.Kind));
        Assert.AreEqual("XFD3000", range[2999, 16383].Name);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => range.Cells[3000 * 16384]);
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => workbook.GetRange("A1:XFD1048576"));
    }

    [TestMethod]
    [Requirement("FR-IMP-424")]
    public void Describe_ListsSheetsChartsNamesAndTables()
    {
        using Workbook table = SheetPackages.Open(TablePackages.WithTable());
        using Workbook chart = SheetPackages.Open(DrawingPackages.Package(
            [new TestSheet("Data"), new TestSheet("Figure", "chartsheet", "hidden")],
            [DrawingPackages.Rows(1, 2, 3), string.Empty],
            [[new TestChart("Chart 1", DrawingPackages.TwoCells(3, 1, 9, 15), DrawingPackages.BarChart())], [new TestChart("Big", DrawingPackages.Absolute(0, 0, 1, 1), DrawingPackages.BarChart())]]));

        Assert.AreEqual(
            "{\"sheets\":[{\"name\":\"Data\",\"kind\":\"worksheet\",\"visibility\":\"visible\",\"usedRange\":\"B2:D6\",\"rowCount\":5,\"columnCount\":3,\"charts\":[]}],"
            + "\"definedNames\":[{\"name\":\"Local\",\"scope\":\"Data\",\"reference\":\"Data!$B$2\",\"hidden\":false}],"
            + "\"tables\":[{\"name\":\"Table1\",\"range\":\"Data!B2:D6\",\"hasHeaderRow\":true}]}",
            table.Describe().ToJson());
        Assert.AreEqual(
            "{\"sheets\":[{\"name\":\"Data\",\"kind\":\"worksheet\",\"visibility\":\"visible\",\"usedRange\":\"A1:B4\",\"rowCount\":4,\"columnCount\":2,"
            + "\"charts\":[{\"index\":0,\"name\":\"Chart 1\",\"kind\":\"bar\",\"anchorRange\":\"D2:J16\"}]},"
            + "{\"name\":\"Figure\",\"kind\":\"chartSheet\",\"visibility\":\"hidden\",\"usedRange\":null,\"rowCount\":0,\"columnCount\":0,"
            + "\"charts\":[{\"index\":0,\"name\":\"Big\",\"kind\":\"bar\",\"anchorRange\":null}]}],\"definedNames\":[],\"tables\":[]}",
            chart.Describe().ToJson());
        Assert.AreEqual(chart.Describe().ToJson(), chart.Describe().ToJson());
    }

    [TestMethod]
    [Requirement("FR-IMP-426")]
    public void GetRange_ListsTheCellsRowByRow()
    {
        using Workbook workbook = SheetPackages.Open(DrawingPackages.Package([new TestSheet("Data")], [DrawingPackages.Rows(1, 2)], [[]]));
        WorkbookRange range = workbook.GetRange("A1:C2");

        Assert.AreEqual("Name|Amount||c1|1|", string.Join('|', range.Cells.Select(static cell => cell.FormattedText)));
        Assert.AreEqual("A1 B1 C1 A2 B2 C2", string.Join(' ', range.Cells.Select(static cell => cell.Name)));
        Assert.AreEqual("1", range[1, 1].FormattedText);
        Assert.AreEqual(new CellAddress(0, 0), range.Start);
        Assert.AreEqual(new CellAddress(1, 2), range.End);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => range[2, 0]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => range[0, 3]);
    }

    [TestMethod]
    [Requirement("FR-IMP-436")]
    public void GetRange_UsesTheCultureOnlyWhenItIsAsked()
    {
        var culture = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        using Workbook workbook = SheetPackages.Open(
            "<sheetData><row r=\"1\"><c r=\"A1\" s=\"1\"><v>1234.5</v></c></row></sheetData>", null, null, null, SheetPackages.Styles("<cellXfs><xf/><xf numFmtId=\"4\"/></cellXfs>"));

        Assert.AreEqual("1,234.50", workbook.GetRange("A1").Cells[0].FormattedText);
        Assert.AreEqual("1.234,50", workbook.GetRange("A1", new RangeReadOptions { Culture = culture }).Cells[0].FormattedText);
        Assert.AreEqual("1,234.50", workbook.GetCell("A1").FormattedText);
    }
}
