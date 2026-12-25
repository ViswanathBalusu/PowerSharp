// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>A workbook with a table, written as XML text.</summary>
internal static class TablePackages
{
    /// <summary>The worksheet Data with Table1 in B2:D6: the columns Region, Amount and Note, a header row, three rows of data and a totals row.</summary>
    internal static byte[] WithTable()
    {
        const string Rows = "<sheetData><row r=\"2\"><c r=\"B2\" t=\"str\"><v>Region</v></c><c r=\"C2\" t=\"str\"><v>Amount</v></c><c r=\"D2\" t=\"str\"><v>Note</v></c></row>"
            + "<row r=\"3\"><c r=\"C3\"><v>1</v></c></row><row r=\"6\"><c r=\"C6\"><v>6</v></c></row></sheetData><tableParts count=\"1\"><tablePart r:id=\"rId1\"/></tableParts>";
        const string Table = "<table xmlns=\"" + SheetPackages.Main + "\" id=\"1\" name=\"Table1\" displayName=\"Table1\" ref=\"B2:D6\" totalsRowCount=\"1\"><autoFilter ref=\"B2:D5\"/>"
            + "<tableColumns count=\"3\"><tableColumn id=\"1\" name=\"Region\"/><tableColumn id=\"2\" name=\"Amount\"/><tableColumn id=\"3\" name=\"Note\"/></tableColumns></table>";
        const string Links = "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"" + SheetPackages.Relationships
            + "/table\" Target=\"../tables/table1.xml\"/></Relationships>";
        return WorkbookTestPackages.Package(
            sheets: [new TestSheet("Data")],
            definedNames: "<definedName name=\"Local\" localSheetId=\"0\">Data!$B$2</definedName>",
            worksheetBytes: SheetPackages.Sheet(Rows),
            extraEntries:
            [
                new TestPackageEntry("xl/tables/table1.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml", WorkbookTestPackages.Utf8(Table)),
                new TestPackageEntry("xl/worksheets/_rels/sheet1.xml.rels", null, WorkbookTestPackages.Utf8(Links)),
            ]);
    }
}
