// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of the references of ranges to read (T31.26.02, FR-IMP-412, FR-IMP-413).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CellReferenceTests
{
    private const string Names =
        "<definedName name=\"Sales\">Data!$B$2:$C$3</definedName><definedName name=\"Local\" localSheetId=\"1\">'Q1 ''Data'''!$A$1</definedName>"
        + "<definedName name=\"Again\">Sales</definedName><definedName name=\"Loop\">Loop</definedName><definedName name=\"Rate\">0.19</definedName>"
        + "<definedName name=\"Two\">Data!$A$1,Data!$B$2</definedName><definedName name=\"Gone\">Data!#REF!</definedName>"
        + "<definedName name=\"Both\" localSheetId=\"1\">'Q1 ''Data'''!$B$2</definedName><definedName name=\"Both\">Data!$C$3</definedName>";

    private const string Cells =
        "<sheetData><row r=\"2\"><c r=\"B2\"><v>1</v></c><c r=\"C2\"><v>2</v></c></row><row r=\"4\"><c r=\"D4\"><v>3</v></c></row></sheetData>";

    [TestMethod]
    [Requirement("FR-IMP-412")]
    [DataRow("B2", "Data!B2")]
    [DataRow("b2", "Data!B2")]
    [DataRow("=$B$2", "Data!B2")]
    [DataRow("Data!$A1:B$2", "Data!A1:B2")]
    [DataRow("C5:A1", "Data!A1:C5")]
    [DataRow("DATA!A1:C5", "Data!A1:C5")]
    [DataRow("'Q1 ''Data'''!A1:B2", "'Q1 ''Data'''!A1:B2")]
    [DataRow("'q1 ''data'''!A1", "'Q1 ''Data'''!A1")]
    [DataRow("XFD1048576", "Data!XFD1048576")]
    [DataRow("Sales", "Data!B2:C3")]
    [DataRow("sales", "Data!B2:C3")]
    [DataRow("Again", "Data!B2:C3")]
    [DataRow("Local", "'Q1 ''Data'''!A1")]
    [DataRow("'Q1 ''Data'''!Local", "'Q1 ''Data'''!A1")]
    [DataRow("Both", "Data!C3")]
    [DataRow("'Q1 ''Data'''!Both", "'Q1 ''Data'''!B2")]
    public void GetRange_ResolvesEachForm(string reference, string expected)
    {
        using Workbook workbook = Open(null);

        Assert.AreEqual(expected, workbook.GetRange(reference).ToString());
    }

    [TestMethod]
    [Requirement("FR-IMP-412")]
    [DataRow("A:C", "Data!B2:C4")]
    [DataRow("$C:$D", "Data!C2:D4")]
    [DataRow("1:3", "Data!B2:D3")]
    [DataRow("Data!4:4", "Data!B4:D4")]
    public void GetRange_WholeRowsAndColumns_EndWithTheCellsInUse(string reference, string expected)
    {
        WorkbookOpenOptions options = SheetPackages.Collect(out CollectingDiagnosticsSink sink);
        using Workbook workbook = Open(options);

        Assert.AreEqual(expected, workbook.GetRange(reference).ToString());
        Assert.AreEqual("PS3157", SheetPackages.Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-IMP-412")]
    public void GetRange_WholeColumnsWithNothingInUse_HaveNoCells()
    {
        using Workbook workbook = Open(null);
        WorkbookRange outside = workbook.GetRange("F:G");
        WorkbookRange empty = workbook.GetRange("'Q1 ''Data'''!A:A");

        Assert.IsEmpty(outside.Cells);
        Assert.IsNull(outside.Start);
        Assert.IsNull(outside.End);
        Assert.IsEmpty(empty.Cells);
        Assert.AreEqual("'Q1 ''Data'''", empty.ToString());
    }

    [TestMethod]
    [Requirement("FR-IMP-412")]
    [DataRow("A1:B2,D4", "more than one area")]
    [DataRow("(A1,B2)", "more than one area")]
    [DataRow("Two", "more than one area")]
    [DataRow("Other!A1", "no worksheet named 'Other'")]
    [DataRow("Unknown", "no defined name 'Unknown'")]
    [DataRow("Loop", "does not refer to cells")]
    [DataRow("Rate", "does not refer to cells")]
    [DataRow("Gone", "does not refer to cells")]
    [DataRow("A0", "")]
    [DataRow("A1048577", "")]
    [DataRow("XFE1", "")]
    [DataRow("A1:", "")]
    [DataRow("1:B2", "")]
    [DataRow("'Q1 'Data'!A1", "")]
    [DataRow("", "")]
    [DataRow("[Book2]Sheet1!A1", "")]
    public void GetRange_InvalidText_Throws(string reference, string reason)
    {
        using Workbook workbook = Open(null);
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => workbook.GetRange(reference));

        Assert.AreEqual("reference", error.ParamName);
        StringAssert.Contains(error.Message, reason);
    }

    [TestMethod]
    [Requirement("FR-IMP-413")]
    public void GetCell_NeedsOneCellOfTheSheet()
    {
        using Workbook workbook = Open(null);
        WorkbookSheet data = workbook.Worksheets[0];

        Assert.AreEqual(1, workbook.GetCell("Data!$B$2").Value.Number);
        Assert.AreEqual("B2", data.GetCell("$B$2").Name);
        Assert.AreEqual(data.Name, data.GetCell(1, 1).Sheet);
        Assert.ThrowsExactly<ArgumentException>(() => workbook.GetCell("A1:B2"));
        Assert.ThrowsExactly<ArgumentException>(() => data.GetCell("'Q1 ''Data'''!B2"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => data.GetCell(-1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => data.GetCell(0, 16_384));
        Assert.ThrowsExactly<ArgumentNullException>(() => workbook.GetRange(null!));
        Assert.AreEqual("[-1,0]", new CellAddress(-1, 0).ToString());
        Assert.AreEqual("AA10", new CellAddress(9, 26).ToString());
    }

    private static Workbook Open(WorkbookOpenOptions? options)
    {
        return SheetPackages.Open(
            WorkbookTestPackages.Package(
                sheets: [new TestSheet("Data"), new TestSheet("Q1 'Data'")],
                definedNames: Names,
                worksheetParts: [SheetPackages.Sheet(Cells), SheetPackages.Sheet("<sheetData/>")]),
            options);
    }
}
