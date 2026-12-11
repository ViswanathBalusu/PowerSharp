// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Cells;

/// <summary>
/// Tests of the A1 reference text of the workbook model (T16.19.02, spec 16 FR-CHM-275 and FR-CHM-301, sections 6.11.1 and 6.11.10): cells with
/// <c>$</c> markers, ranges, whole columns and rows, worksheet prefixes, unions, defined names, the grid bounds, the quoting of worksheet names
/// and every error case. The expected rows, columns and texts are literals worked out by hand from the spec, not values read from the code
/// under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CellReferenceTests
{
    private const int LastRow = 1_048_575;
    private const int LastColumn = 16_383;

    private static CellReference At(int row, int column, bool rowAbsolute = false, bool columnAbsolute = false, string? sheet = null)
    {
        return new CellReference(row, column, rowAbsolute, columnAbsolute, sheet);
    }

    private static ReferenceArea OnlyArea(string text)
    {
        ParsedReference parsed = CellReferenceReader.Parse(text);
        Assert.AreEqual(ReferenceKind.Area, parsed.Kind, text);
        Assert.HasCount(1, parsed.Areas, text);
        return parsed.Areas[0];
    }

    private static InvalidCellReferenceException Rejected(string text)
    {
        return Assert.ThrowsExactly<InvalidCellReferenceException>(() => CellReferenceReader.Parse(text), text);
    }

    // ------------------------------------------------------------------ cells

    [TestMethod]
    [Requirement("FR-CHM-275")]
    [Requirement("FR-CHM-301")]
    [DataRow("A1", 0, 0, false, false)]
    [DataRow("$A$1", 0, 0, true, true)]
    [DataRow("$A1", 0, 0, false, true)]
    [DataRow("A$1", 0, 0, true, false)]
    [DataRow("B2", 1, 1, false, false)]
    [DataRow("$C$4", 3, 2, true, true)]
    [DataRow("c$4", 3, 2, true, false)]
    [DataRow("Z10", 9, 25, false, false)]
    [DataRow("AA1", 0, 26, false, false)]
    [DataRow("AZ1", 0, 51, false, false)]
    [DataRow("BA1", 0, 52, false, false)]
    [DataRow("ZZ1", 0, 701, false, false)]
    [DataRow("AAA1", 0, 702, false, false)]
    [DataRow("Q1", 0, 16, false, false)]
    [DataRow("xfd1048576", LastRow, LastColumn, false, false)]
    [DataRow("$XFD$1048576", LastRow, LastColumn, true, true)]
    [DataRow("XFD1", 0, LastColumn, false, false)]
    [DataRow("A1048576", LastRow, 0, false, false)]
    [DataRow("A0001", 0, 0, false, false)]
    public void Parse_Cell_GivesZeroBasedRowAndColumnWithTheMarkers(string text, int row, int column, bool rowAbsolute, bool columnAbsolute)
    {
        ReferenceArea area = OnlyArea(text);

        Assert.AreEqual(ReferenceAreaKind.Cell, area.Kind);
        CellReference expected = At(row, column, rowAbsolute, columnAbsolute);
        Assert.AreEqual(expected, area.Range.Start);
        Assert.AreEqual(expected, area.Range.End);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Parse_Cell_IsASingleCellOnlyForACell()
    {
        Assert.IsTrue(CellReferenceReader.Parse("Sheet1!B2").TryGetSingleCell(out CellReference cell));
        Assert.AreEqual(At(1, 1, sheet: "Sheet1"), cell);
        Assert.IsFalse(CellReferenceReader.Parse("B2:C3").TryGetSingleCell(out _));
        Assert.IsFalse(CellReferenceReader.Parse("Sales").TryGetSingleCell(out _));
        Assert.IsFalse(CellReferenceReader.Parse("(B2)").TryGetSingleCell(out _));
    }

    // ------------------------------------------------------------------ ranges, whole columns and rows

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Parse_Range_KeepsTheMarkersOfEachCorner()
    {
        ReferenceArea area = OnlyArea("$B$2:C5");

        Assert.AreEqual(ReferenceAreaKind.Range, area.Kind);
        Assert.AreEqual(At(1, 1, rowAbsolute: true, columnAbsolute: true), area.Range.Start);
        Assert.AreEqual(At(4, 2), area.Range.End);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Parse_RangeNamedBottomRightFirst_StartsAtTheTopLeft()
    {
        // Each coordinate keeps the marker that was written with it.
        ReferenceArea area = OnlyArea("C$5:$B2");

        Assert.AreEqual(At(1, 1, rowAbsolute: false, columnAbsolute: true), area.Range.Start);
        Assert.AreEqual(At(4, 2, rowAbsolute: true, columnAbsolute: false), area.Range.End);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Parse_RangeWithTwoCornersOnOneRowAndColumn_IsOneCellRange()
    {
        ReferenceArea area = OnlyArea("D4:D4");

        Assert.AreEqual(ReferenceAreaKind.Range, area.Kind);
        Assert.AreEqual(area.Range.Start, area.Range.End);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Parse_WholeColumns_RunFromTheFirstToTheLastRow()
    {
        ReferenceArea area = OnlyArea("$A:C");

        Assert.AreEqual(ReferenceAreaKind.Columns, area.Kind);
        Assert.AreEqual(At(0, 0, columnAbsolute: true), area.Range.Start);
        Assert.AreEqual(At(LastRow, 2), area.Range.End);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Parse_WholeColumnsNamedRightToLeft_AreOrdered()
    {
        ReferenceArea area = OnlyArea("xfd:b");

        Assert.AreEqual(At(0, 1), area.Range.Start);
        Assert.AreEqual(At(LastRow, LastColumn), area.Range.End);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Parse_WholeRows_RunFromTheFirstToTheLastColumn()
    {
        ReferenceArea area = OnlyArea("1:$3");

        Assert.AreEqual(ReferenceAreaKind.Rows, area.Kind);
        Assert.AreEqual(At(0, 0), area.Range.Start);
        Assert.AreEqual(At(2, LastColumn, rowAbsolute: true), area.Range.End);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Parse_WholeRowsAtTheEdgesOfTheGrid()
    {
        ReferenceArea area = OnlyArea("1048576:1");

        Assert.AreEqual(At(0, 0), area.Range.Start);
        Assert.AreEqual(At(LastRow, LastColumn), area.Range.End);
    }

    // ------------------------------------------------------------------ worksheet prefixes

    [TestMethod]
    [Requirement("FR-CHM-275")]
    [Requirement("FR-CHM-301")]
    [DataRow("Sheet1!$B$2:$B$5", "Sheet1")]
    [DataRow("'Q1 data'!$A$2:$A$9", "Q1 data")]
    [DataRow("'It''s'!A1:A2", "It's")]
    [DataRow("'''a'''!A1:A2", "'a'")]
    [DataRow("'Sheet1'!A1:A2", "Sheet1")]
    [DataRow("'a:b'!A1:A2", "a:b")]
    [DataRow("Data_2024.v2!A1:A2", "Data_2024.v2")]
    [DataRow("'Ünï'!A1:A2", "Ünï")]
    [DataRow("Ünï!A1:A2", "Ünï")]
    public void Parse_SheetPrefix_QualifiesBothCorners(string text, string sheet)
    {
        ReferenceArea area = OnlyArea(text);

        Assert.AreEqual(sheet, area.Range.Start.Sheet);
        Assert.AreEqual(sheet, area.Range.End.Sheet);
        Assert.AreEqual(sheet, CellReferenceReader.Parse(text).Sheet);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Parse_NoSheetPrefix_LeavesTheSheetNull()
    {
        Assert.IsNull(OnlyArea("A1:B2").Range.Start.Sheet);
        Assert.IsNull(CellReferenceReader.Parse("A1:B2").Sheet);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Parse_WholeColumnsAndRowsWithSheets()
    {
        Assert.AreEqual("S", OnlyArea("S!A:B").Range.End.Sheet);
        Assert.AreEqual("S t", OnlyArea("'S t'!2:4").Range.End.Sheet);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Parse_SheetRepeatedAfterTheColon_IsAcceptedWhenItIsTheSameSheet()
    {
        Assert.AreEqual(At(1, 1, sheet: "Sheet1"), OnlyArea("Sheet1!A1:sheet1!B2").Range.End);
        Assert.AreEqual(At(1, 1, sheet: "Q1 data"), OnlyArea("'Q1 data'!A1:'q1 DATA'!B2").Range.End);
        Assert.AreEqual(At(LastRow, 2, sheet: "S"), OnlyArea("S!A:S!C").Range.End);
        Assert.AreEqual(At(3, LastColumn, sheet: "S"), OnlyArea("S!1:S!4").Range.End);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Parse_SheetNameCase_IsKeptAsWritten()
    {
        Assert.AreEqual("sHeEt1", CellReferenceReader.Parse("sHeEt1!A1").Sheet);
    }

    // ------------------------------------------------------------------ unions

    [TestMethod]
    [Requirement("FR-CHM-275")]
    [Requirement("FR-CHM-301")]
    public void Parse_Union_KeepsTheAreasInOrder()
    {
        ParsedReference parsed = CellReferenceReader.Parse("(Sheet1!$B$2,Sheet1!$B$4:$B$6)");

        Assert.AreEqual(ReferenceKind.Union, parsed.Kind);
        Assert.AreEqual("Sheet1", parsed.Sheet);
        Assert.HasCount(2, parsed.Areas);
        Assert.AreEqual(ReferenceAreaKind.Cell, parsed.Areas[0].Kind);
        Assert.AreEqual(At(1, 1, true, true, "Sheet1"), parsed.Areas[0].Range.Start);
        Assert.AreEqual(ReferenceAreaKind.Range, parsed.Areas[1].Kind);
        Assert.AreEqual(At(3, 1, true, true, "Sheet1"), parsed.Areas[1].Range.Start);
        Assert.AreEqual(At(5, 1, true, true, "Sheet1"), parsed.Areas[1].Range.End);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Parse_UnionWithSpacesAndMixedShapes_IsRead()
    {
        ParsedReference parsed = CellReferenceReader.Parse("  ( A1 , C:D ,  3:4 ) ");

        Assert.AreEqual(ReferenceKind.Union, parsed.Kind);
        Assert.IsNull(parsed.Sheet);
        Assert.HasCount(3, parsed.Areas);
        Assert.AreEqual(ReferenceAreaKind.Cell, parsed.Areas[0].Kind);
        Assert.AreEqual(ReferenceAreaKind.Columns, parsed.Areas[1].Kind);
        Assert.AreEqual(ReferenceAreaKind.Rows, parsed.Areas[2].Kind);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Parse_UnionSheetsAreMatchedWithOrdinalCaseFolding()
    {
        ParsedReference parsed = CellReferenceReader.Parse("('Q1 data'!A1,'q1 DATA'!B2)");

        Assert.AreEqual("Q1 data", parsed.Sheet);
        Assert.HasCount(2, parsed.Areas);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Parse_ParenthesizedSingleArea_IsAUnionOfOne()
    {
        ParsedReference parsed = CellReferenceReader.Parse("(Sheet1!A1:B2)");

        Assert.AreEqual(ReferenceKind.Union, parsed.Kind);
        Assert.HasCount(1, parsed.Areas);
    }

    // ------------------------------------------------------------------ names and #REF!

    [TestMethod]
    [Requirement("FR-CHM-275")]
    [Requirement("FR-CHM-301")]
    [DataRow("Sales")]
    [DataRow("_x")]
    [DataRow("a.b_c")]
    [DataRow("\\path")]
    [DataRow("Sales2020")]
    [DataRow("Ünï")]
    [DataRow("TRUE")]
    [DataRow("A")]
    [DataRow("XFE1")]
    [DataRow("XFD1048577")]
    [DataRow("A0")]
    [DataRow("ABCD1")]
    [DataRow("A1.5")]
    [DataRow("A1B")]
    [DataRow("RX")]
    public void Parse_NameOrNameLikeToken_IsAName(string text)
    {
        ParsedReference parsed = CellReferenceReader.Parse(text);

        Assert.AreEqual(ReferenceKind.Name, parsed.Kind);
        Assert.AreEqual(text, parsed.Name);
        Assert.IsNull(parsed.Sheet);
        Assert.IsFalse(parsed.WorkbookQualified);
        Assert.IsEmpty(parsed.Areas);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Parse_SheetQualifiedName_KeepsTheSheet()
    {
        ParsedReference parsed = CellReferenceReader.Parse("'Q1 data'!Sales");

        Assert.AreEqual(ReferenceKind.Name, parsed.Kind);
        Assert.AreEqual("Sales", parsed.Name);
        Assert.AreEqual("Q1 data", parsed.Sheet);
        Assert.IsFalse(parsed.WorkbookQualified);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Parse_WorkbookQualifiedName_IsMarked()
    {
        ParsedReference parsed = CellReferenceReader.Parse("[0]!Sales");

        Assert.AreEqual(ReferenceKind.Name, parsed.Kind);
        Assert.AreEqual("Sales", parsed.Name);
        Assert.IsNull(parsed.Sheet);
        Assert.IsTrue(parsed.WorkbookQualified);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Parse_NameWithTheLongestLength_IsAName()
    {
        string name = "n" + new string('x', 254);

        Assert.AreEqual(name, CellReferenceReader.Parse(name).Name);
        Rejected(name + "x");
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    [DataRow("#REF!", null)]
    [DataRow("#ref!", null)]
    [DataRow("Sheet1!#REF!", "Sheet1")]
    [DataRow("'My sheet'!#Ref!", "My sheet")]
    public void Parse_RefError_IsTheDeletedReference(string text, string? sheet)
    {
        ParsedReference parsed = CellReferenceReader.Parse(text);

        Assert.AreEqual(ReferenceKind.Deleted, parsed.Kind);
        Assert.AreEqual(sheet, parsed.Sheet);
        Assert.IsEmpty(parsed.Areas);
        Assert.IsNull(parsed.Name);
    }

    // ------------------------------------------------------------------ errors

    [TestMethod]
    [Requirement("FR-CHM-275")]
    [Requirement("FR-CHM-301")]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("A1:")]
    [DataRow(":A1")]
    [DataRow("A1:B")]
    [DataRow("A1:2")]
    [DataRow("A:5")]
    [DataRow("A:B2")]
    [DataRow("1:B")]
    [DataRow("1:")]
    [DataRow("A1,B1")]
    [DataRow("A1 B1")]
    [DataRow("$")]
    [DataRow("$A")]
    [DataRow("1A")]
    [DataRow("A-1")]
    [DataRow("A1#")]
    [DataRow("A1(")]
    [DataRow("SUM(A1)")]
    [DataRow("=A1")]
    [DataRow("A1)")]
    [DataRow("(A1")]
    [DataRow("()")]
    [DataRow("(,)")]
    [DataRow("(A1,)")]
    [DataRow("(A1 B1)")]
    [DataRow("((A1))")]
    [DataRow("Sheet1!")]
    [DataRow("'Sheet1'")]
    [DataRow("'Sheet1'A1")]
    [DataRow("'Sheet1!A1")]
    [DataRow("'it''s!A1")]
    [DataRow("''!A1")]
    [DataRow("Sheet-1!A1")]
    [DataRow("Sheet1!!A1")]
    [DataRow("Sheet1!A1:Sheet2!B2")]
    [DataRow("A1:Sheet1!B2")]
    [DataRow("Sheet1:Sheet3!A1")]
    [DataRow("'a'!A1:'b'!B2")]
    [DataRow("[1]Sheet1!A1")]
    [DataRow("[0]Sheet1!A1")]
    [DataRow("[0]!A1")]
    [DataRow("[0]!R1C1")]
    [DataRow("[0]!")]
    [DataRow("Sales:Total")]
    [DataRow("Sales:A1")]
    [DataRow("A1:Sales")]
    [DataRow("(Sheet1!Sales)")]
    [DataRow("(#REF!)")]
    [DataRow("(A1,Sheet1!B1)")]
    [DataRow("(Sheet1!A1,Sheet2!B1)")]
    [DataRow("(Sheet1!A1,[0]!B1)")]
    public void Parse_MalformedText_ThrowsInvalidCellReference(string text)
    {
        InvalidCellReferenceException exception = Rejected(text);

        Assert.IsNull(exception.CellReference);
        Assert.IsTrue(exception.Message.Contains("Invalid cell reference '" + text + "'", StringComparison.Ordinal), exception.Message);
        Assert.IsFalse(CellReferenceReader.TryParse(text, out ParsedReference? result, out string? reason));
        Assert.IsNull(result);
        Assert.IsFalse(string.IsNullOrEmpty(reason));
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    [Requirement("FR-CHM-301")]
    [DataRow("R")]
    [DataRow("C")]
    [DataRow("r")]
    [DataRow("RC")]
    [DataRow("rc")]
    [DataRow("R1C1")]
    [DataRow("r12c34")]
    [DataRow("R3C")]
    [DataRow("Sheet1!R1C1")]
    public void Parse_R1C1Text_IsNotAName(string text)
    {
        Rejected(text);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Parse_R1C1LookalikesThatAreA1Cells_AreCells()
    {
        // R1 is column R (the 18th), C5 is column C, and RC2 is column RC (18 * 26 + 3 = 471st).
        Assert.AreEqual(At(0, 17), OnlyArea("R1").Range.Start);
        Assert.AreEqual(At(4, 2), OnlyArea("C5").Range.Start);
        Assert.AreEqual(At(1, 470), OnlyArea("RC2").Range.Start);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    [Requirement("FR-CHM-301")]
    [DataRow("$XFE$1")]
    [DataRow("$XFE1")]
    [DataRow("XFE$1")]
    [DataRow("$A$1048577")]
    [DataRow("A$0")]
    [DataRow("A1:XFE5")]
    [DataRow("XFE5:A1")]
    [DataRow("A1:A1048577")]
    [DataRow("A0:A5")]
    [DataRow("XFE:XFF")]
    [DataRow("A:XFE")]
    [DataRow("0:3")]
    [DataRow("1:1048577")]
    [DataRow("2000000000:1")]
    [DataRow("99999999999999999999:1")]
    [DataRow("Sheet1!XFE5:A1")]
    [DataRow("(A1,XFE1:A1)")]
    public void Parse_OutsideTheGrid_ThrowsInvalidCellReference(string text)
    {
        InvalidCellReferenceException exception = Rejected(text);

        Assert.IsTrue(exception.Message.Contains("outside the grid", StringComparison.Ordinal), exception.Message);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Parse_TextOver8192Characters_IsRejectedBeforeItIsRead()
    {
        string longest = "A1" + new string(' ', 8_190);
        string tooLong = longest + " ";

        Assert.AreEqual(8_192, longest.Length);
        Assert.AreEqual(ReferenceKind.Area, CellReferenceReader.Parse(longest).Kind);
        InvalidCellReferenceException exception = Rejected(tooLong);
        Assert.IsTrue(exception.Message.Contains("longer than 8,192", StringComparison.Ordinal), exception.Message);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Parse_LongUnion_IsReadWithoutRecursion()
    {
        var text = new StringBuilder("(");
        for (int i = 0; i < 2_000; i++)
        {
            text.Append(i == 0 ? "A1" : ",A1");
        }

        text.Append(')');
        Assert.IsLessThan(8_193, text.Length);

        Assert.HasCount(2_000, CellReferenceReader.Parse(text.ToString()).Areas);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Parse_Null_ThrowsArgumentNull()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => CellReferenceReader.Parse(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => CellReferenceReader.TryParse(null!, out _, out _));
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Parse_ExceptionText_IsSanitizedForTheMessage()
    {
        InvalidCellReferenceException exception = Rejected("A1\nB\u0001");

        Assert.IsFalse(exception.Message.Contains('\n', StringComparison.Ordinal));
        Assert.IsFalse(exception.Message.Contains('\u0001', StringComparison.Ordinal));
        Assert.AreEqual("PS1602", exception.Code.Value);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Parse_Failure_IsReportedBeforeItIsThrown()
    {
        var delivered = new List<Diagnostic>();
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Callback(diagnostic =>
        {
            delivered.Add(diagnostic);
            return DiagnosticAction.Continue;
        }));

        InvalidCellReferenceException exception = Assert.ThrowsExactly<InvalidCellReferenceException>(() => CellReferenceReader.Parse("A1:", reporter));

        Assert.HasCount(1, delivered);
        Assert.AreEqual("PS1602", delivered[0].Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, delivered[0].Severity);
        Assert.AreEqual(exception.Message, delivered[0].Message);
    }

    // ------------------------------------------------------------------ formatting

    [TestMethod]
    [Requirement("FR-CHM-301")]
    [DataRow(0, "A")]
    [DataRow(1, "B")]
    [DataRow(25, "Z")]
    [DataRow(26, "AA")]
    [DataRow(27, "AB")]
    [DataRow(51, "AZ")]
    [DataRow(52, "BA")]
    [DataRow(701, "ZZ")]
    [DataRow(702, "AAA")]
    [DataRow(703, "AAB")]
    [DataRow(16_383, "XFD")]
    public void ColumnName_GivesTheLettersOfTheColumn(int column, string letters)
    {
        Assert.AreEqual(letters, CellReferenceFormatter.ColumnName(column));
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void ColumnName_AgreesWithAnIndependentBaseTwentySixConversionForEveryColumn()
    {
        for (int column = 0; column <= LastColumn; column++)
        {
            // Bijective base 26 written the other way round: one letter for 1 to 26, two for 27 to 702, three for 703 to 16,384.
            int number = column + 1;
            string expected = number <= 26
                ? ((char)('A' + number - 1)).ToString()
                : number <= 702
                    ? new string([(char)('A' + ((number - 27) / 26)), (char)('A' + ((number - 27) % 26))])
                    : new string([(char)('A' + ((number - 703) / 676)), (char)('A' + (((number - 703) / 26) % 26)), (char)('A' + ((number - 703) % 26))]);
            Assert.AreEqual(expected, CellReferenceFormatter.ColumnName(column), $"column {column}");
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void ColumnName_OutsideTheGrid_ThrowsArgumentOutOfRange()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CellReferenceFormatter.ColumnName(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CellReferenceFormatter.ColumnName(16_384));
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Format_Cell_WritesTheMarkersAndTheSheet()
    {
        Assert.AreEqual("A1", CellReferenceFormatter.Format(At(0, 0)));
        Assert.AreEqual("$B$2", CellReferenceFormatter.Format(At(1, 1, true, true)));
        Assert.AreEqual("$B2", CellReferenceFormatter.Format(At(1, 1, false, true)));
        Assert.AreEqual("B$2", CellReferenceFormatter.Format(At(1, 1, true, false)));
        Assert.AreEqual("XFD1048576", CellReferenceFormatter.Format(At(LastRow, LastColumn)));
        Assert.AreEqual("Sheet1!C3", CellReferenceFormatter.Format(At(2, 2, sheet: "Sheet1")));
        Assert.AreEqual("'My sheet'!C3", CellReferenceFormatter.Format(At(2, 2, sheet: "My sheet")));
        Assert.AreEqual("'Q1'!C3", CellReferenceFormatter.Format(At(2, 2, sheet: "Q1")));
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void Format_CellOutsideTheGrid_ThrowsArgumentOutOfRange()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CellReferenceFormatter.Format(At(-1, 0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CellReferenceFormatter.Format(At(0, -1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CellReferenceFormatter.Format(At(1_048_576, 0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CellReferenceFormatter.Format(At(0, 16_384)));
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Format_Range_QualifiesOnceWithTheSheetOfItsStart()
    {
        var range = new CellRange(At(1, 1, true, true, "Sheet1"), At(4, 1, true, true, "Other"));

        Assert.AreEqual("Sheet1!$B$2:$B$5", CellReferenceFormatter.Format(range));
        Assert.AreEqual("A1:A1", CellReferenceFormatter.Format(new CellRange(At(0, 0), At(0, 0))));
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Format_UsedRangeOfAWorksheet_IsQualified()
    {
        var workbook = new ChartWorkbook(ChartWorkbookOptions.Default);
        Worksheet sheet = workbook.AppendWorksheet("Q1 data");
        sheet[1, 1].StoreValue(CellValue.FromNumber(1.0));
        sheet[3, 4].StoreValue(CellValue.FromNumber(2.0));

        Assert.AreEqual("'Q1 data'!B2:E4", CellReferenceFormatter.Format(sheet.UsedRange!.Value));
    }

    // Texts in the form that Excel writes them: reading and writing them again gives the same text.
    [TestMethod]
    [Requirement("FR-CHM-275")]
    [Requirement("FR-CHM-301")]
    [DataRow("A1")]
    [DataRow("$A$1")]
    [DataRow("Sheet1!$B$2:$B$5")]
    [DataRow("'Q1 data'!$A$2:$A$9")]
    [DataRow("'Q1'!A1")]
    [DataRow("'It''s'!A1:A2")]
    [DataRow("A:C")]
    [DataRow("$A:$C")]
    [DataRow("1:3")]
    [DataRow("$1:$3")]
    [DataRow("Sheet1!A:B")]
    [DataRow("Sheet1!1:2")]
    [DataRow("(Sheet1!$B$2,Sheet1!$B$4:$B$6)")]
    [DataRow("(A1,C:D,3:4)")]
    [DataRow("Sales")]
    [DataRow("Sheet1!Sales")]
    [DataRow("'My sheet'!Sales")]
    [DataRow("[0]!Sales")]
    [DataRow("XFE1")]
    [DataRow("#REF!")]
    [DataRow("Sheet1!#REF!")]
    public void Format_ParsedText_RoundTrips(string text)
    {
        Assert.AreEqual(text, CellReferenceFormatter.Format(CellReferenceReader.Parse(text)));
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Format_ParsedText_NormalizesWhatItDoesNotNeedToKeep()
    {
        Assert.AreEqual("A1", CellReferenceFormatter.Format(CellReferenceReader.Parse("a1")));
        Assert.AreEqual("B2:C5", CellReferenceFormatter.Format(CellReferenceReader.Parse("c5:b2")));
        Assert.AreEqual("Sheet1!A1", CellReferenceFormatter.Format(CellReferenceReader.Parse("'Sheet1'!A1")));
        Assert.AreEqual("Sheet1!A1:B2", CellReferenceFormatter.Format(CellReferenceReader.Parse("Sheet1!A1:sheet1!B2")));
        Assert.AreEqual("(A1,B2)", CellReferenceFormatter.Format(CellReferenceReader.Parse(" ( A1 , B2 ) ")));
        Assert.AreEqual("#REF!", CellReferenceFormatter.Format(CellReferenceReader.Parse("#ref!")));
        Assert.AreEqual("XFD1048576", CellReferenceFormatter.Format(CellReferenceReader.Parse("xfd1048576")));
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Format_EveryColumnAndEdgeRows_ReadBackAsTheSameCell()
    {
        for (int column = 0; column <= LastColumn; column++)
        {
            foreach (int row in new[] { 0, 9, LastRow })
            {
                CellReference cell = At(row, column, rowAbsolute: column % 2 == 0, columnAbsolute: row % 2 == 0);
                string text = CellReferenceFormatter.Format(cell);

                Assert.AreEqual(cell, OnlyArea(text).Range.Start, text);
            }
        }
    }

    // ------------------------------------------------------------------ worksheet name quoting

    [TestMethod]
    [Requirement("FR-CHM-301")]
    [DataRow("Sheet1")]
    [DataRow("Data")]
    [DataRow("Data_2024")]
    [DataRow("a.b")]
    [DataRow("_x")]
    [DataRow("x_")]
    [DataRow("Ünï")]
    [DataRow("ABC")]
    [DataRow("Sheet12345")]
    [DataRow("A.B1")]
    [DataRow("Ra")]
    [DataRow("RCx")]
    [DataRow("XFE1")]
    [DataRow("ABCD1")]
    [DataRow("A0")]
    [DataRow("XFD1048577")]
    public void SheetNameQuoting_NameOfLettersDigitsUnderscoreAndDot_IsUnquoted(string name)
    {
        Assert.IsFalse(SheetNameQuoting.RequiresQuotes(name));
        Assert.AreEqual(name, SheetNameQuoting.Format(name));
        Assert.AreEqual("'" + name + "'", SheetNameQuoting.Quote(name));
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    [DataRow("", "''")]
    [DataRow("Q1", "'Q1'")]
    [DataRow("q1", "'q1'")]
    [DataRow("A1", "'A1'")]
    [DataRow("Tab1", "'Tab1'")]
    [DataRow("XFD1048576", "'XFD1048576'")]
    [DataRow("R", "'R'")]
    [DataRow("c", "'c'")]
    [DataRow("RC", "'RC'")]
    [DataRow("R1", "'R1'")]
    [DataRow("C5", "'C5'")]
    [DataRow("R1C1", "'R1C1'")]
    [DataRow("r12c34", "'r12c34'")]
    [DataRow("Q1 data", "'Q1 data'")]
    [DataRow("1Sheet", "'1Sheet'")]
    [DataRow("2024", "'2024'")]
    [DataRow(".a", "'.a'")]
    [DataRow("My-Sheet", "'My-Sheet'")]
    [DataRow("a+b", "'a+b'")]
    [DataRow("a!b", "'a!b'")]
    [DataRow("a,b", "'a,b'")]
    [DataRow("a(b)", "'a(b)'")]
    [DataRow("a$b", "'a$b'")]
    [DataRow("a\\b", "'a\\b'")]
    [DataRow("It's", "'It''s'")]
    [DataRow("'", "''''")]
    [DataRow("'a'", "'''a'''")]
    [DataRow("a''b", "'a''''b'")]
    [DataRow(" x", "' x'")]
    [DataRow("x ", "'x '")]
    public void SheetNameQuoting_OtherNames_AreQuotedWithDoubledApostrophes(string name, string quoted)
    {
        Assert.IsTrue(SheetNameQuoting.RequiresQuotes(name));
        Assert.AreEqual(quoted, SheetNameQuoting.Format(name));
        Assert.AreEqual(quoted, SheetNameQuoting.Quote(name));
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    [Requirement("FR-CHM-301")]
    [DataRow("Sheet1")]
    [DataRow("Q1")]
    [DataRow("R1C1")]
    [DataRow("Q1 data")]
    [DataRow("It's")]
    [DataRow("O'Brien''s")]
    [DataRow("'")]
    [DataRow("''")]
    [DataRow("a!b")]
    [DataRow("a:b")]
    [DataRow("a,b(c)")]
    [DataRow("Ünï code")]
    [DataRow("XFE1")]
    [DataRow("1")]
    [DataRow(".")]
    [DataRow("a$b")]
    public void SheetNameQuoting_NameInAReference_ReadsBackAsTheSameName(string name)
    {
        string text = SheetNameQuoting.Format(name) + "!$B$2:C5";

        ReferenceArea area = OnlyArea(text);

        Assert.AreEqual(name, area.Range.Start.Sheet, text);
        Assert.AreEqual(name, area.Range.End.Sheet, text);
        Assert.AreEqual(text, CellReferenceFormatter.Format(area));
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void SheetNameQuoting_Null_ThrowsArgumentNull()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => SheetNameQuoting.RequiresQuotes(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => SheetNameQuoting.Quote(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => SheetNameQuoting.Format(null!));
    }

    // ------------------------------------------------------------------ robustness

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void TryParse_ArbitraryText_NeverThrowsAndWhatItReadsIsStable()
    {
        const string Alphabet = "AaXRCrc0129$:!'()[], .#\\_é-";
        var random = new Random(20261211);
        int read = 0;
        for (int i = 0; i < 20_000; i++)
        {
            int length = random.Next(0, 14);
            var builder = new StringBuilder(length);
            for (int k = 0; k < length; k++)
            {
                builder.Append(Alphabet[random.Next(Alphabet.Length)]);
            }

            string text = builder.ToString();
            if (CellReferenceReader.TryParse(text, out ParsedReference? parsed, out _))
            {
                read++;

                // Writing what was read and reading it again gives the same text, so nothing was lost or invented.
                string written = CellReferenceFormatter.Format(parsed);
                Assert.IsTrue(CellReferenceReader.TryParse(written, out ParsedReference? again, out _), $"'{text}' wrote '{written}'");
                Assert.AreEqual(written, CellReferenceFormatter.Format(again), text);
            }
        }

        Assert.IsGreaterThan(100, read, "The generator must reach valid references too.");
    }
}
