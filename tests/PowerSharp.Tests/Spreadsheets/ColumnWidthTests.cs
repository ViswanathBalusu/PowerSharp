// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>
/// Tests of sizes and hidden rows and columns (T31.26.04, FR-IMP-418, FR-IMP-419, spec 31 section 6.11). The expected pixels follow from the formula and the example of
/// ECMA-376-1:2016 section 18.3.1.13.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColumnWidthTests
{
    private const double PointsPerPixel = 0.75;

    [TestMethod]
    [Requirement("FR-IMP-419")]
    [DataRow(8.7109375, 7, 61)] // Eight characters of the example of the standard with the padding of 5 pixels.
    [DataRow(9.140625, 7, 64)]
    [DataRow(10.7109375, 7, 75)]
    [DataRow(1, 7, 7)]
    [DataRow(0, 7, 0)]
    [DataRow(255, 7, 1785)]
    [DataRow(8.88671875, 9, 80)]
    public void ColumnWidth_FollowsTheFormula(double characters, int digitWidth, int pixels)
    {
        Assert.AreEqual(pixels, ColumnWidths.ToPixels(characters, digitWidth));
        using Workbook workbook = SheetPackages.Open(
            "<cols><col min=\"2\" max=\"3\" width=\"" + characters.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "\" customWidth=\"1\"/></cols><sheetData/>",
            new WorkbookOpenOptions { MaximumDigitWidth = digitWidth });
        WorkbookSheet sheet = workbook.Worksheets[0];
        Assert.AreEqual(pixels * PointsPerPixel, sheet.GetColumnWidth(1).ToPoints(), 1e-9);
        Assert.AreEqual(sheet.GetColumnWidth(1), sheet.GetColumnWidth(2));
        Assert.AreEqual(((8 * digitWidth) + 5) * PointsPerPixel, sheet.GetColumnWidth(0).ToPoints(), 1e-9);
    }

    [TestMethod]
    [Requirement("FR-IMP-419")]
    public void Defaults_ComeFromTheSheetFormat()
    {
        using Workbook own = SheetPackages.Open("<sheetFormatPr baseColWidth=\"10\" defaultColWidth=\"10.7109375\" defaultRowHeight=\"20\"/><sheetData><row r=\"2\" ht=\"33.5\" customHeight=\"1\"/></sheetData>");
        using Workbook characters = SheetPackages.Open("<sheetFormatPr baseColWidth=\"10\" defaultRowHeight=\"12.75\"/><sheetData/>");
        using Workbook none = SheetPackages.Open("<sheetData/>");

        Assert.AreEqual(75 * PointsPerPixel, own.Worksheets[0].GetColumnWidth(5).ToPoints(), 1e-9);
        Assert.AreEqual(20, own.Worksheets[0].GetRowHeight(0).ToPoints(), 1e-9);
        Assert.AreEqual(33.5, own.Worksheets[0].GetRowHeight(1).ToPoints(), 1e-9);
        Assert.AreEqual(75 * PointsPerPixel, characters.Worksheets[0].GetColumnWidth(0).ToPoints(), 1e-9);
        Assert.AreEqual(12.75, characters.Worksheets[0].GetRowHeight(7).ToPoints(), 1e-9);
        Assert.AreEqual(15, none.Worksheets[0].GetRowHeight(0).ToPoints(), 1e-9);
        Assert.AreEqual(61 * PointsPerPixel, none.Worksheets[0].GetColumnWidth(0).ToPoints(), 1e-9);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => none.Worksheets[0].GetColumnWidth(16_384));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => none.Worksheets[0].GetRowHeight(-1));
    }

    [TestMethod]
    [Requirement("FR-IMP-418")]
    public void HiddenRowsAndColumns_AreReportedWithTheReason()
    {
        using Workbook workbook = SheetPackages.Open(
            "<cols><col min=\"2\" max=\"2\" width=\"9\" hidden=\"1\"/><col min=\"3\" max=\"4\" width=\"9\" hidden=\"1\" outlineLevel=\"1\"/><col min=\"5\" max=\"5\" width=\"9\" collapsed=\"1\"/></cols>"
            + "<sheetData><row r=\"1\"><c r=\"A1\"><v>1</v></c><c r=\"B1\"><v>2</v></c><c r=\"E1\"><v>5</v></c></row><row r=\"2\" hidden=\"1\"><c r=\"A2\"><v>12</v></c></row>"
            + "<row r=\"3\" hidden=\"1\" outlineLevel=\"2\"/><row r=\"4\" collapsed=\"1\"><c r=\"A4\"><v>14</v></c></row><row r=\"6\" hidden=\"1\"/></sheetData><autoFilter ref=\"A1:E2\"/>");
        WorkbookSheet sheet = workbook.Worksheets[0];

        Assert.AreEqual("01110", string.Concat(Enumerable.Range(0, 5).Select(i => sheet.IsColumnHidden(i) ? '1' : '0')));
        Assert.AreEqual("011001", string.Concat(Enumerable.Range(0, 6).Select(i => sheet.IsRowHidden(i) ? '1' : '0')));
        Assert.IsTrue(sheet.Rows[1].Filtered);
        Assert.IsFalse(sheet.Rows[5].Filtered);
        Assert.AreEqual((2, false), (sheet.Rows[2].OutlineLevel, sheet.Rows[2].Collapsed));
        Assert.IsTrue(sheet.Rows[3].Collapsed);
        Assert.IsTrue(sheet.Columns[4].Collapsed);
        Assert.AreEqual(1, sheet.Columns[2].OutlineLevel);

        WorkbookRange shown = workbook.GetRange("A1:E4", new RangeReadOptions { IncludeHidden = false });
        int[] expected = [0, 3];
        CollectionAssert.AreEqual(expected, shown.Rows.ToArray());
        int[] expected2 = [0, 4];
        CollectionAssert.AreEqual(expected2, shown.Columns.ToArray());
        Assert.AreEqual("1|5|14|", string.Join('|', shown.Cells.Select(static cell => cell.FormattedText)));
        Assert.AreEqual(20, workbook.GetRange("A1:E4").Cells.Count);
    }

    [TestMethod]
    [Requirement("FR-IMP-418")]
    public void HiddenByDefault_HidesTheRowsThatTheFileDoesNotList()
    {
        using Workbook workbook = SheetPackages.Open("<sheetFormatPr defaultRowHeight=\"15\" zeroHeight=\"1\"/><sheetData><row r=\"2\"><c r=\"A2\"><v>1</v></c></row></sheetData>");
        WorkbookSheet sheet = workbook.Worksheets[0];

        Assert.IsTrue(sheet.IsRowHidden(0));
        Assert.IsFalse(sheet.IsRowHidden(1));
        Assert.IsTrue(sheet.IsRowHidden(1_048_575));
        Assert.AreEqual(15, sheet.Rows.OffsetOf(1_048_575).ToPoints(), 1e-9);
    }

    [TestMethod]
    [Requirement("FR-IMP-419")]
    public void Offsets_AreTheSumOfTheSizesThatAreShown()
    {
        using Workbook workbook = SheetPackages.Open(
            "<cols><col min=\"1\" max=\"1\" width=\"9.140625\"/><col min=\"3\" max=\"3\" width=\"20\" hidden=\"1\"/></cols><sheetData><row r=\"2\" ht=\"30\"/><row r=\"4\" hidden=\"1\"/></sheetData>");
        WorkbookSheet sheet = workbook.Worksheets[0];

        int[] expected = [0, 64, 125, 125, 186];
        CollectionAssert.AreEqual(expected, Enumerable.Range(0, 5).Select(i => (int)Math.Round(sheet.Columns.OffsetOf(i).ToPoints() / PointsPerPixel)).ToArray());
        CollectionAssert.AreEqual(new[] { 0d, 15, 45, 60, 60, 75 }, Enumerable.Range(0, 6).Select(i => sheet.Rows.OffsetOf(i).ToPoints()).ToArray());
    }
}
