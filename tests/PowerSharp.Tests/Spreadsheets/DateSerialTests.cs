// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of dates in the cells of a workbook (T31.26.03, FR-IMP-417, SR-IMP-114); the serials themselves are tested with the number formats.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DateSerialTests
{
    [TestMethod]
    [Requirement("FR-IMP-417")]
    [DataRow(DateSystem.Excel1900, 1d, "1900-01-01T00:00:00")]
    [DataRow(DateSystem.Excel1900, 59d, "1900-02-28T00:00:00")]
    [DataRow(DateSystem.Excel1900, 61d, "1900-03-01T00:00:00")]
    [DataRow(DateSystem.Excel1900, 45_351.5, "2024-02-29T12:00:00")]
    [DataRow(DateSystem.Excel1900, 2_958_465d, "9999-12-31T00:00:00")]
    [DataRow(DateSystem.Excel1904, 0d, "1904-01-01T00:00:00")]
    [DataRow(DateSystem.Excel1904, 1d, "1904-01-02T00:00:00")]
    [DataRow(DateSystem.Excel1904, 60d, "1904-03-01T00:00:00")]
    [DataRow(DateSystem.Excel1900, 60d, null)]
    [DataRow(DateSystem.Excel1900, -1d, null)]
    [DataRow(DateSystem.Excel1900, 2_958_466d, null)]
    [DataRow(DateSystem.Excel1904, -0.5, null)]
    public void AsDateTime_FollowsTheDateSystem(DateSystem system, double serial, string? expected)
    {
        DateTime? date = CellValue.FromNumber(serial).AsDateTime(system);

        Assert.AreEqual(expected, date?.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
        Assert.IsNull(CellValue.FromText("1").AsDateTime(system));
        Assert.IsNull(CellValue.Empty.AsDateTime(system));
    }

    [TestMethod]
    [Requirement("FR-IMP-417")]
    [DataRow(false, "2/29/1900|1/1/1900 6:00|2958466")]
    [DataRow(true, "3/1/1904|1/2/1904 6:00|2958466")]
    public void FormattedText_FollowsTheDateSystemOfTheWorkbook(bool is1904, string expected)
    {
        using Workbook workbook = SheetPackages.Open(
            "<sheetData><row r=\"1\"><c r=\"A1\" s=\"1\"><v>60</v></c><c r=\"B1\" s=\"2\"><v>1.25</v></c><c r=\"C1\"><v>2958466</v></c></row></sheetData>",
            null,
            is1904 ? "date1904=\"1\"" : null,
            null,
            SheetPackages.Styles("<cellXfs><xf numFmtId=\"0\"/><xf numFmtId=\"14\"/><xf numFmtId=\"22\"/></cellXfs>"));

        Assert.AreEqual(expected, string.Join('|', workbook.GetRange("A1:C1").Cells.Select(static cell => cell.FormattedText)));
    }
}
