// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Testing;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheet.Cells;

/// <summary>
/// Tests of the cell editing API of the workbook model (T16.19.06, spec 16 FR-CHM-258, FR-CHM-275, FR-CHM-276, FR-CHM-277): <c>GetCell</c> and
/// <c>GetCells</c> by A1 text and by index, every type that <c>SetValue</c> takes and the date formats it sets, every exception, the rules of
/// worksheet and defined names, <c>Clear</c> keeping the tables, and the notifications to the change listener. The expected serials, orders and
/// texts are worked out by hand from the spec (2024-03-15 is serial 45,366 in the 1900 system because 2024-01-01 is 45,292 and January and
/// February have 31 and 29 days before the 14 days of March), not read from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CellEditingTests
{
    private const int LastRow = 1_048_575;
    private const int LastColumn = 16_383;

    private sealed class Recorder : IWorkbookChangeListener
    {
        public List<string> Events { get; } = [];

        public void OnCellChanged(Worksheet worksheet, int row, int column, WorkbookCellChange change)
        {
            Events.Add(FormattableString.Invariant($"cell {worksheet.Name}!{row},{column} {change}"));
        }

        public void OnWorksheetCleared(Worksheet worksheet)
        {
            Events.Add("cleared " + worksheet.Name);
        }

        public void OnWorksheetAdded(Worksheet worksheet)
        {
            Events.Add("added " + worksheet.Name);
        }

        public void OnWorksheetRenamed(Worksheet worksheet, string oldName)
        {
            Events.Add("renamed " + oldName + " to " + worksheet.Name);
        }

        public void OnDefinedNameChanged(DefinedName name, bool added)
        {
            Events.Add((added ? "name added " : "name removed ") + name.Name);
        }
    }

    private sealed class MemorySource(byte[] bytes) : IBlobSource
    {
        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(bytes, writable: false);
        }
    }

    private static ChartWorkbook NewBook(ChartWorkbookOptions? options = null, params string[] sheets)
    {
        var book = new ChartWorkbook(options ?? ChartWorkbookOptions.Default);
        foreach (string name in sheets)
        {
            book.AddWorksheet(name);
        }

        return book;
    }

    private static ChartWorkbook TwoSheets()
    {
        return NewBook(null, "Sheet1", "Sheet2");
    }

    private static (int Row, int Column)[] Positions(IReadOnlyList<Cell> cells)
    {
        return [.. cells.Select(static cell => (cell.Row, cell.Column))];
    }

    // ------------------------------------------------------------------ value types

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_Double_StoresABinary64NumberAndKeepsGeneral()
    {
        Cell cell = TwoSheets().GetCell("B2");

        cell.SetValue(2.5);

        Assert.AreEqual(CellValueKind.Number, cell.Value.Kind);
        Assert.AreEqual(2.5, cell.Value.Number);
        Assert.AreEqual("General", cell.NumberFormatCode);
        Assert.AreEqual(0, cell.BuiltInNumberFormatId);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_NegativeZero_IsStoredAsZero()
    {
        Cell cell = TwoSheets().GetCell("A1");

        cell.SetValue(-0.0);

        Assert.AreEqual(0d, cell.Value.Number);
        Assert.IsFalse(double.IsNegative(cell.Value.Number));
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_IntLongAndDecimalObjects_AreStoredAsBinary64Numbers()
    {
        ChartWorkbook book = TwoSheets();

        book.GetCell("A1").SetValue((object)7);
        book.GetCell("A2").SetValue((object)(1L << 40));
        book.GetCell("A3").SetValue((object)1.25m);
        book.GetCell("A4").SetValue((object)9_007_199_254_740_993L);
        book.GetCell("A5").SetValue((object)2.5);
        book.GetCell("A6").SetValue(5);

        Assert.AreEqual(7d, book.GetCell("A1").Value.Number);
        Assert.AreEqual(1_099_511_627_776d, book.GetCell("A2").Value.Number);
        Assert.AreEqual(1.25d, book.GetCell("A3").Value.Number);

        // 2^53 + 1 is not a binary64 number; it rounds to even, which is 2^53.
        Assert.AreEqual(9_007_199_254_740_992d, book.GetCell("A4").Value.Number);
        Assert.AreEqual(2.5d, book.GetCell("A5").Value.Number);
        Assert.AreEqual(5d, book.GetCell("A6").Value.Number);
        Assert.IsTrue(Enumerable.Range(1, 6).All(row => book.GetCell("A" + row.ToString(CultureInfo.InvariantCulture)).Value.Kind == CellValueKind.Number));
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_Text_StoresTextIncludingEmptyAndTheLongestAllowed()
    {
        ChartWorkbook book = TwoSheets();
        string longest = new('x', 32_767);

        book.GetCell("A1").SetValue("hello");
        book.GetCell("A2").SetValue(string.Empty);
        book.GetCell("A3").SetValue(longest);
        book.GetCell("A4").SetValue((object)"via object");

        Assert.AreEqual(CellValueKind.Text, book.GetCell("A1").Value.Kind);
        Assert.AreEqual("hello", book.GetCell("A1").Value.Text);
        Assert.AreEqual(CellValueKind.Text, book.GetCell("A2").Value.Kind);
        Assert.AreEqual(string.Empty, book.GetCell("A2").Value.Text);
        Assert.AreEqual(32_767, book.GetCell("A3").Value.Text!.Length);
        Assert.AreEqual("via object", book.GetCell("A4").Value.Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_Boolean_StoresABoolean()
    {
        Cell cell = TwoSheets().GetCell("C3");

        cell.SetValue(true);
        Assert.AreEqual(CellValueKind.Boolean, cell.Value.Kind);
        Assert.IsTrue(cell.Value.Boolean);

        cell.SetValue((object)false);
        Assert.AreEqual(CellValueKind.Boolean, cell.Value.Kind);
        Assert.IsFalse(cell.Value.Boolean);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_Null_EmptiesTheCellAndRemovesItsRecordWhenNothingElseIsSet()
    {
        ChartWorkbook book = TwoSheets();
        Worksheet sheet = book.Worksheets[0];
        sheet[1, 1].SetValue("text");
        Assert.AreEqual(1, sheet.Store.Count);

        sheet[1, 1].SetValue((string?)null);

        Assert.AreEqual(CellValueKind.Empty, sheet[1, 1].Value.Kind);
        Assert.AreEqual(0, sheet.Store.Count);
        Assert.IsNull(sheet.UsedRange);

        sheet[2, 2].SetValue("x");
        sheet[2, 2].SetNumberFormat("0.00");
        sheet[2, 2].SetValue((object?)null);

        // The number format is not a value: it stays, and so does the record.
        Assert.AreEqual(CellValueKind.Empty, sheet[2, 2].Value.Kind);
        Assert.AreEqual("0.00", sheet[2, 2].NumberFormatCode);
        Assert.AreEqual(1, sheet.Store.Count);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_Value_RemovesTheFormula()
    {
        Worksheet sheet = TwoSheets().Worksheets[0];
        sheet[0, 0].StoreFormula("SUM(B1:B2)");
        sheet[0, 0].StoreValue(CellValue.FromNumber(3));
        Assert.AreEqual("SUM(B1:B2)", sheet[0, 0].Formula);

        sheet[0, 0].SetValue(3d);

        Assert.IsNull(sheet[0, 0].Formula);
        Assert.AreEqual(3d, sheet[0, 0].Value.Number);

        sheet[1, 0].StoreFormula("A1");
        sheet[1, 0].SetValue((string?)null);

        Assert.IsNull(sheet[1, 0].Formula);
        Assert.AreEqual(CellValueKind.Empty, sheet[1, 0].Value.Kind);
        Assert.IsFalse(sheet.Store.TryGet(1, 0, out _));
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_Value_RemovesTheDetailsOfASharedFormulaAndTheLinkToItsSharedString()
    {
        Worksheet sheet = TwoSheets().Worksheets[0];
        sheet.Store.Put(
            0,
            0,
            new CellRecord
            {
                Value = CellValue.FromText("old"),
                Formula = "B1",
                FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Shared, SharedIndex = 0 },
                SharedStringIndexPlusOne = 4,
            });

        sheet[0, 0].SetValue("new");

        Assert.IsTrue(sheet.Store.TryGet(0, 0, out CellRecord record));
        Assert.IsNull(record.FormulaDetails);
        Assert.IsNull(record.Formula);
        Assert.AreEqual(0, record.SharedStringIndexPlusOne);
        Assert.AreEqual("new", record.Value.Text);
    }

    // ------------------------------------------------------------------ dates

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_DateTime_StoresTheSerialAndSetsFormat14OrFormat22OnAGeneralCell()
    {
        ChartWorkbook book = TwoSheets();

        book.GetCell("A1").SetValue(new DateTime(2024, 3, 15));
        book.GetCell("A2").SetValue(new DateTime(2024, 3, 15, 12, 0, 0));
        book.GetCell("A3").SetValue(new DateTime(2024, 3, 15, 18, 0, 0));

        Assert.AreEqual(45_366d, book.GetCell("A1").Value.Number);
        Assert.AreEqual(14, book.GetCell("A1").BuiltInNumberFormatId);
        Assert.AreEqual("m/d/yyyy", book.GetCell("A1").NumberFormatCode);
        Assert.AreEqual(45_366.5d, book.GetCell("A2").Value.Number);
        Assert.AreEqual(22, book.GetCell("A2").BuiltInNumberFormatId);
        Assert.AreEqual("m/d/yyyy h:mm", book.GetCell("A2").NumberFormatCode);
        Assert.AreEqual(45_366.75d, book.GetCell("A3").Value.Number);
        Assert.AreEqual(22, book.GetCell("A3").BuiltInNumberFormatId);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_DateOnly_StoresAWholeSerialWithFormat14()
    {
        Cell cell = TwoSheets().GetCell("A1");

        cell.SetValue((object)new DateOnly(2024, 3, 15));

        Assert.AreEqual(45_366d, cell.Value.Number);
        Assert.AreEqual(CellValueKind.Number, cell.Value.Kind);
        Assert.AreEqual(14, cell.BuiltInNumberFormatId);
        Assert.AreEqual("m/d/yyyy", cell.NumberFormatCode);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_Dates_FollowTheDateSystemOfTheWorkbook()
    {
        ChartWorkbook book = TwoSheets();
        book.DateSystem = DateSystem.Excel1904;

        book.GetCell("A1").SetValue(new DateTime(2024, 3, 15));
        book.GetCell("A2").SetValue((object)new DateOnly(1904, 1, 1));

        // The 1904 system counts from 1904-01-01 as 0, 1,462 days after the 1900 system's serial of the same day.
        Assert.AreEqual(43_904d, book.GetCell("A1").Value.Number);
        Assert.AreEqual(0d, book.GetCell("A2").Value.Number);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_DateTime_UsesTheClockComponentsWhateverTheKind()
    {
        ChartWorkbook book = TwoSheets();

        book.GetCell("A1").SetValue(new DateTime(2024, 3, 15, 6, 0, 0, DateTimeKind.Utc));
        book.GetCell("A2").SetValue(new DateTime(2024, 3, 15, 6, 0, 0, DateTimeKind.Local));
        book.GetCell("A3").SetValue(new DateTime(2024, 3, 15, 6, 0, 0, DateTimeKind.Unspecified));

        Assert.AreEqual(45_366.25d, book.GetCell("A1").Value.Number);
        Assert.AreEqual(45_366.25d, book.GetCell("A2").Value.Number);
        Assert.AreEqual(45_366.25d, book.GetCell("A3").Value.Number);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_Date_KeepsAFormatThatIsNotGeneral()
    {
        ChartWorkbook book = TwoSheets();
        Cell cell = book.GetCell("A1");
        cell.SetNumberFormat("0.00");

        cell.SetValue(new DateTime(2024, 3, 15));

        Assert.AreEqual(45_366d, cell.Value.Number);
        Assert.AreEqual("0.00", cell.NumberFormatCode);
        Assert.AreEqual(2, cell.BuiltInNumberFormatId);

        Cell second = book.GetCell("A2");
        second.SetValue(new DateTime(2024, 3, 15, 12, 0, 0));
        second.SetValue(new DateTime(2024, 3, 16));

        // The first date made the cell a date-and-time cell, and the second does not change a format that is no longer General.
        Assert.AreEqual(22, second.BuiltInNumberFormatId);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_Date_UsesTheDateFormatOfTheFormatCultureOfTheWorkbook()
    {
        NumberFormatCulture culture = NumberFormatCulture.Invariant with { ShortDatePattern = "d/m/yyyy" };
        ChartWorkbook book = NewBook(new ChartWorkbookOptions { FormatCulture = culture }, "Sheet1");

        book.GetCell("A1").SetValue(new DateTime(2024, 3, 15));

        Assert.AreEqual(14, book.GetCell("A1").BuiltInNumberFormatId);
        Assert.AreEqual("d/m/yyyy", book.GetCell("A1").NumberFormatCode);
    }

    // ------------------------------------------------------------------ exceptions

    [TestMethod]
    [Requirement("FR-CHM-276")]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void SetValue_NaNOrInfinity_ThrowsAndLeavesTheCellUnchanged(double bad)
    {
        ChartWorkbook book = TwoSheets();
        Cell cell = book.GetCell("Sheet2!B2");
        cell.SetValue("before");

        UnsupportedCellValueException error = Assert.ThrowsExactly<UnsupportedCellValueException>(() => cell.SetValue(bad));
        UnsupportedCellValueException viaObject = Assert.ThrowsExactly<UnsupportedCellValueException>(() => cell.SetValue((object)bad));

        Assert.AreEqual(typeof(double), error.ValueType);
        Assert.AreEqual(typeof(double), viaObject.ValueType);
        Assert.AreEqual("Sheet2!B2", error.CellReference);
        Assert.AreEqual("before", cell.Value.Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_TextOver32767CodeUnits_ThrowsAndLeavesTheCellUnchanged()
    {
        Cell cell = TwoSheets().GetCell("A1");
        cell.SetValue(12d);

        UnsupportedCellValueException error = Assert.ThrowsExactly<UnsupportedCellValueException>(() => cell.SetValue(new string('x', 32_768)));

        Assert.AreEqual(typeof(string), error.ValueType);
        Assert.AreEqual("Sheet1!A1", error.CellReference);
        Assert.AreEqual(12d, cell.Value.Number);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_DateWithoutASerial_ThrowsAndLeavesTheCellAndItsFormulaUnchanged()
    {
        ChartWorkbook book = TwoSheets();
        Cell cell = book.GetCell("A1");
        cell.StoreFormula("1+1");
        cell.StoreValue(CellValue.FromNumber(2));

        UnsupportedCellValueException early = Assert.ThrowsExactly<UnsupportedCellValueException>(() => cell.SetValue(DateTime.MinValue));
        UnsupportedCellValueException onlyDate = Assert.ThrowsExactly<UnsupportedCellValueException>(() => cell.SetValue((object)DateOnly.MinValue));
        book.DateSystem = DateSystem.Excel1904;
        UnsupportedCellValueException before1904 = Assert.ThrowsExactly<UnsupportedCellValueException>(() => cell.SetValue(new DateTime(1903, 12, 31)));

        Assert.AreEqual(typeof(DateTime), early.ValueType);
        Assert.AreEqual(typeof(DateOnly), onlyDate.ValueType);
        Assert.AreEqual(typeof(DateTime), before1904.ValueType);
        Assert.AreEqual("1+1", cell.Formula);
        Assert.AreEqual(2d, cell.Value.Number);
        Assert.AreEqual("General", cell.NumberFormatCode);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetValue_OtherTypes_ThrowWithTheTypeOfTheValue()
    {
        Cell cell = TwoSheets().GetCell("A1");
        cell.SetValue(true);
        object[] others = [1.5f, (short)1, (byte)1, 'c', new object(), Guid.Empty, CellError.Div0, CellValue.FromNumber(1), new[] { 1 }, TimeSpan.Zero, uint.MaxValue];

        foreach (object other in others)
        {
            UnsupportedCellValueException error = Assert.ThrowsExactly<UnsupportedCellValueException>(() => cell.SetValue(other), other.GetType().Name);
            Assert.AreEqual(other.GetType(), error.ValueType);
            Assert.AreEqual("Sheet1!A1", error.CellReference);
        }

        Assert.IsTrue(cell.Value.Boolean);
        Assert.AreEqual(CellValueKind.Boolean, cell.Value.Kind);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void UnsupportedCellValueException_QuotesTheWorksheetNameInTheCellReference()
    {
        ChartWorkbook book = NewBook(null, "My sheet");

        UnsupportedCellValueException error = Assert.ThrowsExactly<UnsupportedCellValueException>(() => book.GetCell("'My sheet'!$C$4").SetValue(double.NaN));

        Assert.AreEqual("'My sheet'!C4", error.CellReference);
    }

    // ------------------------------------------------------------------ number formats

    [TestMethod]
    [Requirement("FR-CHM-276")]
    [DataRow("0", 1)]
    [DataRow("0.00", 2)]
    [DataRow("#,##0", 3)]
    [DataRow("0%", 9)]
    [DataRow("m/d/yyyy", 14)]
    [DataRow("h:mm:ss", 21)]
    [DataRow("@", 49)]
    public void SetNumberFormat_BuiltInCode_GivesTheBuiltInId(string code, int id)
    {
        Cell cell = TwoSheets().GetCell("A1");

        cell.SetNumberFormat(code);

        Assert.AreEqual(code, cell.NumberFormatCode);
        Assert.AreEqual(id, cell.BuiltInNumberFormatId);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    [DataRow("0.000")]
    [DataRow("yyyy-mm-dd")]
    [DataRow("0.0\"x\"")]
    [DataRow("[Red]0.00;[Blue]-0.00")]
    public void SetNumberFormat_CustomCode_IsStoredVerbatimWithoutAnId(string code)
    {
        Cell cell = TwoSheets().GetCell("A1");

        cell.SetNumberFormat(code);

        Assert.AreEqual(code, cell.NumberFormatCode);
        Assert.IsNull(cell.BuiltInNumberFormatId);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetNumberFormat_General_RemovesTheFormatAndTheRecordWhenNothingElseIsSet()
    {
        Worksheet sheet = TwoSheets().Worksheets[0];
        sheet[0, 0].SetNumberFormat("0.00");
        Assert.AreEqual(1, sheet.Store.Count);

        sheet[0, 0].SetNumberFormat("General");

        Assert.AreEqual("General", sheet[0, 0].NumberFormatCode);
        Assert.AreEqual(0, sheet[0, 0].BuiltInNumberFormatId);
        Assert.AreEqual(0, sheet.Store.Count);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    [DataRow("0.0\"x")]
    [DataRow("[Foo]0")]
    [DataRow("0;0;0;@;0")]
    public void SetNumberFormat_CodeThatDoesNotParse_ThrowsAndLeavesTheFormatUnchanged(string code)
    {
        Cell cell = TwoSheets().GetCell("A1");
        cell.SetNumberFormat("0.00");

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => cell.SetNumberFormat(code));

        Assert.AreEqual("formatCode", error.ParamName);
        Assert.AreEqual("0.00", cell.NumberFormatCode);
        Assert.AreEqual(2, cell.BuiltInNumberFormatId);
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void SetNumberFormat_NullOrEmpty_Throws()
    {
        Cell cell = TwoSheets().GetCell("A1");

        Assert.ThrowsExactly<ArgumentNullException>(() => cell.SetNumberFormat(null!));
        Assert.ThrowsExactly<ArgumentException>(() => cell.SetNumberFormat(string.Empty));
        Assert.AreEqual("General", cell.NumberFormatCode);
    }

    // ------------------------------------------------------------------ GetCell

    [TestMethod]
    [Requirement("FR-CHM-275")]
    [Requirement("FR-CHM-258")]
    [DataRow("B2", "Sheet1", 1, 1)]
    [DataRow("$B$2", "Sheet1", 1, 1)]
    [DataRow("b$2", "Sheet1", 1, 1)]
    [DataRow("Sheet2!C3", "Sheet2", 2, 2)]
    [DataRow("sheet2!c3", "Sheet2", 2, 2)]
    [DataRow("SHEET2!$C$3", "Sheet2", 2, 2)]
    [DataRow("'Sheet2'!C3", "Sheet2", 2, 2)]
    [DataRow("'My sheet'!$B$2", "My sheet", 1, 1)]
    [DataRow("'MY SHEET'!B2", "My sheet", 1, 1)]
    [DataRow("'it''s'!A1", "it's", 0, 0)]
    [DataRow("Sheet1!XFD1048576", "Sheet1", LastRow, LastColumn)]
    public void GetCell_A1Text_AddressesTheCellWithZeroBasedIndices(string text, string sheet, int row, int column)
    {
        ChartWorkbook book = NewBook(null, "Sheet1", "Sheet2", "My sheet", "it's");

        Cell cell = book.GetCell(text);

        Assert.AreEqual(sheet, cell.Worksheet.Name);
        Assert.AreEqual(row, cell.Row);
        Assert.AreEqual(column, cell.Column);
        Assert.IsTrue(ReferenceEquals(book.Worksheets[cell.Worksheet.Index], cell.Worksheet));
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void GetCell_WithoutAPrefix_AddressesTheFirstWorksheetAndTheHandleTakesNoRoom()
    {
        ChartWorkbook book = TwoSheets();

        Cell cell = book.GetCell("C3");

        Assert.AreEqual("Sheet1", cell.Worksheet.Name);
        Assert.AreEqual(0, book.Worksheets[0].Store.Count);
        Assert.AreEqual(book.GetCell("C3"), cell);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void GetCell_DefinedNameOfOneCell_AddressesThatCell()
    {
        ChartWorkbook book = TwoSheets();
        book.AddDefinedName("Total", "Sheet2!$B$2");
        book.AddDefinedName("Local", "$D$4", localSheetIndex: 1);
        book.AddDefinedName("Alias", "Total");
        book.AddDefinedName("Block", "Sheet1!A1:B2");

        Cell total = book.GetCell("total");
        Cell qualifiedByWorkbook = book.GetCell("[0]!TOTAL");
        Cell local = book.GetCell("Sheet2!Local");
        Cell alias = book.GetCell("Alias");

        Assert.AreEqual("Sheet2", total.Worksheet.Name);
        Assert.AreEqual((1, 1), (total.Row, total.Column));
        Assert.AreEqual(total, qualifiedByWorkbook);
        Assert.AreEqual("Sheet2", local.Worksheet.Name);
        Assert.AreEqual((3, 3), (local.Row, local.Column));
        Assert.AreEqual(total, alias);

        // A name that is local to the second worksheet is not found from the first, which is where an unprefixed name starts.
        Assert.ThrowsExactly<InvalidCellReferenceException>(() => book.GetCell("Local"));
        Assert.ThrowsExactly<InvalidCellReferenceException>(() => book.GetCell("Block"));
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void GetCell_ASheetScopedNameWinsOverAWorkbookScopedNameOfTheSameText()
    {
        ChartWorkbook book = TwoSheets();
        book.AddDefinedName("Pick", "Sheet2!$A$1");
        book.AddDefinedName("pick", "Sheet2!$A$2", localSheetIndex: 0);

        Assert.AreEqual(1, book.GetCell("Pick").Row);
        Assert.AreEqual(0, book.GetCell("Sheet2!Pick").Row);
        Assert.AreEqual(0, book.GetCell("[0]!Pick").Row);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    [DataRow("")]
    [DataRow("A")]
    [DataRow("A1:")]
    [DataRow("1A")]
    [DataRow("A0")]
    [DataRow("XFD1048577")]
    [DataRow("XFE1")]
    [DataRow("$XFE$1")]
    [DataRow("NoSuchSheet!A1")]
    [DataRow("'No such'!A1")]
    [DataRow("NoSuchName")]
    [DataRow("A1:B2")]
    [DataRow("A:A")]
    [DataRow("1:1")]
    [DataRow("(A1,B2)")]
    [DataRow("#REF!")]
    [DataRow("Sheet1!A1!B2")]
    public void GetCell_BadText_ThrowsWithTheTextInTheCellReference(string text)
    {
        ChartWorkbook book = TwoSheets();

        InvalidCellReferenceException error = Assert.ThrowsExactly<InvalidCellReferenceException>(() => book.GetCell(text), text);

        Assert.AreEqual(text, error.CellReference);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void GetCell_NullOrAWorkbookWithoutWorksheets_Throws()
    {
        var empty = new ChartWorkbook(ChartWorkbookOptions.Default);

        Assert.ThrowsExactly<ArgumentNullException>(() => empty.GetCell(null!));
        InvalidCellReferenceException error = Assert.ThrowsExactly<InvalidCellReferenceException>(() => empty.GetCell("A1"));
        Assert.AreEqual("A1", error.CellReference);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void GetCell_NameThatRefersToDeletedCellsOrToAConstantOrToItself_Throws()
    {
        ChartWorkbook book = TwoSheets();
        book.AddDefinedName("Gone", "#REF!");
        book.AddDefinedName("Constant", "42");
        book.AddDefinedName("Loop", "Loop");
        book.AddDefinedName("Calc", "Sheet1!A1+1");

        foreach (string text in new[] { "Gone", "Constant", "Loop", "Calc" })
        {
            InvalidCellReferenceException error = Assert.ThrowsExactly<InvalidCellReferenceException>(() => book.GetCell(text), text);
            Assert.AreEqual(text, error.CellReference);
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    [Requirement("FR-CHM-258")]
    public void GetCell_ByIndex_AddressesTheCellAndRejectsIndicesOutsideTheGrid()
    {
        ChartWorkbook book = TwoSheets();

        Cell cell = book.GetCell(1, 5, 6);

        Assert.AreEqual("Sheet2", cell.Worksheet.Name);
        Assert.AreEqual((5, 6), (cell.Row, cell.Column));
        Assert.AreEqual(LastRow, book.GetCell(0, LastRow, 0).Row);
        Assert.AreEqual(LastColumn, book.GetCell(0, 0, LastColumn).Column);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => book.GetCell(-1, 0, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => book.GetCell(2, 0, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => book.GetCell(0, -1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => book.GetCell(0, LastRow + 1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => book.GetCell(0, 0, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => book.GetCell(0, 0, LastColumn + 1));
    }

    // ------------------------------------------------------------------ GetCells

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void GetCells_Range_ReturnsTheCellsRowByRow()
    {
        ChartWorkbook book = TwoSheets();

        IReadOnlyList<Cell> cells = book.GetCells("A1:C2");

        CollectionAssert.AreEqual(new[] { (0, 0), (0, 1), (0, 2), (1, 0), (1, 1), (1, 2) }, Positions(cells));
        Assert.IsTrue(cells.All(static cell => cell.Worksheet.Name == "Sheet1"));
        Assert.AreEqual(0, book.Worksheets[0].Store.Count);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void GetCells_SingleCellRangeOnAnotherWorksheetAndAReversedRange_AreOrderedTopLeftFirst()
    {
        ChartWorkbook book = TwoSheets();

        IReadOnlyList<Cell> single = book.GetCells("Sheet2!$B$3");
        IReadOnlyList<Cell> reversed = book.GetCells("Sheet2!B2:A1");

        CollectionAssert.AreEqual(new[] { (2, 1) }, Positions(single));
        Assert.AreEqual("Sheet2", single[0].Worksheet.Name);
        CollectionAssert.AreEqual(new[] { (0, 0), (0, 1), (1, 0), (1, 1) }, Positions(reversed));
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void GetCells_Union_ReturnsTheAreasInTheOrderOfTheText()
    {
        ChartWorkbook book = TwoSheets();

        IReadOnlyList<Cell> cells = book.GetCells("(Sheet2!C1:C2,Sheet2!A1:A2)");
        IReadOnlyList<Cell> plain = book.GetCells("(C1:C2,A1:A2,C1)");

        CollectionAssert.AreEqual(new[] { (0, 2), (1, 2), (0, 0), (1, 0) }, Positions(cells));
        Assert.IsTrue(cells.All(static cell => cell.Worksheet.Name == "Sheet2"));
        CollectionAssert.AreEqual(new[] { (0, 2), (1, 2), (0, 0), (1, 0), (0, 2) }, Positions(plain));
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void GetCells_WholeColumnsAndRows_AreClippedToTheUsedRange()
    {
        ChartWorkbook book = TwoSheets();
        Worksheet sheet = book.Worksheets[0];
        sheet[1, 0].SetValue(1d);
        sheet[2, 1].SetValue(2d);
        sheet[4, 1].SetValue(3d);
        sheet[3, 2].SetValue(4d);

        // The used range is A2:C5, which is rows 1 to 4 and columns 0 to 2.
        IReadOnlyList<Cell> column = book.GetCells("B:B");
        IReadOnlyList<Cell> columns = book.GetCells("A:B");
        IReadOnlyList<Cell> rows = book.GetCells("3:4");
        IReadOnlyList<Cell> beyond = book.GetCells("E:F");
        IReadOnlyList<Cell> above = book.GetCells("1:1");

        CollectionAssert.AreEqual(new[] { (1, 1), (2, 1), (3, 1), (4, 1) }, Positions(column));
        CollectionAssert.AreEqual(new[] { (1, 0), (1, 1), (2, 0), (2, 1), (3, 0), (3, 1), (4, 0), (4, 1) }, Positions(columns));
        CollectionAssert.AreEqual(new[] { (2, 0), (2, 1), (2, 2), (3, 0), (3, 1), (3, 2) }, Positions(rows));
        Assert.IsEmpty(beyond);
        Assert.IsEmpty(above);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void GetCells_WholeColumnOfAnEmptyWorksheet_IsEmpty()
    {
        ChartWorkbook book = TwoSheets();

        Assert.IsEmpty(book.GetCells("A:A"));
        Assert.IsEmpty(book.GetCells("Sheet2!1:3"));
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void GetCells_SkipHidden_LeavesOutHiddenRowsAndColumns()
    {
        ChartWorkbook book = TwoSheets();
        Worksheet sheet = book.Worksheets[0];
        sheet.SetRowHidden(1, true);
        sheet.SetColumnHidden(1, true);

        IReadOnlyList<Cell> all = book.GetCells("A1:C3");
        IReadOnlyList<Cell> visible = book.GetCells("A1:C3", skipHidden: true);

        Assert.HasCount(9, all);
        CollectionAssert.AreEqual(new[] { (0, 0), (0, 2), (2, 0), (2, 2) }, Positions(visible));
        Assert.IsTrue(visible.All(static cell => !cell.IsHidden));
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    public void GetCells_DefinedName_ReturnsTheCellsOfItsRange()
    {
        ChartWorkbook book = TwoSheets();
        book.AddDefinedName("Block", "Sheet2!$A$1:$B$2");
        book.AddDefinedName("Pair", "(Sheet2!$A$1,Sheet2!$C$1)");

        IReadOnlyList<Cell> block = book.GetCells("Block");
        IReadOnlyList<Cell> pair = book.GetCells("Pair");

        CollectionAssert.AreEqual(new[] { (0, 0), (0, 1), (1, 0), (1, 1) }, Positions(block));
        Assert.IsTrue(block.All(static cell => cell.Worksheet.Name == "Sheet2"));
        CollectionAssert.AreEqual(new[] { (0, 0), (0, 2) }, Positions(pair));
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    [Requirement("FR-CHM-901")]
    public void GetCells_MoreCellsThanMaxCells_ThrowsBeforeAllocatingTheAnswer()
    {
        ChartWorkbook small = NewBook(new ChartWorkbookOptions { MaxCells = 10 }, "Sheet1");
        ChartWorkbook normal = TwoSheets();

        Assert.HasCount(10, small.GetCells("A1:J1"));
        InvalidCellReferenceException tooMany = Assert.ThrowsExactly<InvalidCellReferenceException>(() => small.GetCells("A1:C4"));
        InvalidCellReferenceException wholeGrid = Assert.ThrowsExactly<InvalidCellReferenceException>(() => normal.GetCells("A1:XFD1048576"));
        InvalidCellReferenceException sumOfAreas = Assert.ThrowsExactly<InvalidCellReferenceException>(() => small.GetCells("(A1:A6,B1:B6)"));

        Assert.AreEqual("A1:C4", tooMany.CellReference);
        Assert.AreEqual("A1:XFD1048576", wholeGrid.CellReference);
        Assert.AreEqual("(A1:A6,B1:B6)", sumOfAreas.CellReference);
    }

    [TestMethod]
    [Requirement("FR-CHM-275")]
    [DataRow("")]
    [DataRow("A1:")]
    [DataRow("Nope!A1:B2")]
    [DataRow("Nope")]
    [DataRow("A1:XFE1")]
    [DataRow("#REF!")]
    public void GetCells_BadText_ThrowsWithTheTextInTheCellReference(string text)
    {
        ChartWorkbook book = TwoSheets();

        InvalidCellReferenceException error = Assert.ThrowsExactly<InvalidCellReferenceException>(() => book.GetCells(text), text);

        Assert.AreEqual(text, error.CellReference);
        Assert.ThrowsExactly<ArgumentNullException>(() => book.GetCells(null!));
    }

    // ------------------------------------------------------------------ worksheet names

    [TestMethod]
    [Requirement("FR-CHM-277")]
    public void AddWorksheet_ValidName_AppendsAnEmptyWorksheetWithTheNextIndex()
    {
        ChartWorkbook book = NewBook(null, "Sheet1");

        Worksheet added = book.AddWorksheet("Data 2");

        Assert.HasCount(2, book.Worksheets);
        Assert.IsTrue(ReferenceEquals(added, book.Worksheets[1]));
        Assert.AreEqual("Data 2", added.Name);
        Assert.AreEqual(1, added.Index);
        Assert.IsNull(added.UsedRange);
    }

    [TestMethod]
    [Requirement("FR-CHM-277")]
    [DataRow("a")]
    [DataRow("Sheet 1")]
    [DataRow(" padded ")]
    [DataRow("it's")]
    [DataRow("a'b'c")]
    [DataRow("Ünï€ode")]
    [DataRow("1234567890123456789012345678901")]
    [DataRow("A1")]
    [DataRow("a.b-c_d(e)")]
    public void AddWorksheet_NamesThatFollowTheRules_AreAccepted(string name)
    {
        ChartWorkbook book = NewBook(null, "Sheet1");

        Assert.AreEqual(name, book.AddWorksheet(name).Name);
    }

    [TestMethod]
    [Requirement("FR-CHM-277")]
    [DataRow("")]
    [DataRow("12345678901234567890123456789012")]
    [DataRow("a:b")]
    [DataRow("a\\b")]
    [DataRow("a/b")]
    [DataRow("a?b")]
    [DataRow("a*b")]
    [DataRow("a[b")]
    [DataRow("a]b")]
    [DataRow("'a")]
    [DataRow("a'")]
    [DataRow("'")]
    [DataRow("''")]
    [DataRow("sheet1")]
    [DataRow("SHEET1")]
    public void AddWorksheet_NamesThatBreakARule_ThrowAndAddNothing(string name)
    {
        ChartWorkbook book = NewBook(null, "Sheet1");

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => book.AddWorksheet(name));

        Assert.AreEqual("name", error.ParamName);
        Assert.HasCount(1, book.Worksheets);
    }

    [TestMethod]
    [Requirement("FR-CHM-277")]
    public void AddWorksheet_NullName_Throws()
    {
        ChartWorkbook book = NewBook(null, "Sheet1");

        Assert.ThrowsExactly<ArgumentNullException>(() => book.AddWorksheet(null!));
    }

    [TestMethod]
    [Requirement("FR-CHM-277")]
    public void AddWorksheet_UniquenessIsOrdinalWithoutCase()
    {
        ChartWorkbook book = NewBook(null, "Äb");

        Assert.ThrowsExactly<ArgumentException>(() => book.AddWorksheet("äb"));

        // Ordinal comparison does not fold the sharp s into SS, as a culture-aware comparison would.
        Assert.AreEqual("Straße", book.AddWorksheet("Straße").Name);
        Assert.AreEqual("STRASSE", book.AddWorksheet("STRASSE").Name);
    }

    [TestMethod]
    [Requirement("FR-CHM-277")]
    public void WorksheetName_Set_AppliesTheSameRulesAndKeepsTheOldNameOnFailure()
    {
        ChartWorkbook book = NewBook(null, "Sheet1", "Sheet2");
        Worksheet sheet = book.Worksheets[0];

        sheet.Name = "Data";
        Assert.AreEqual("Data", sheet.Name);
        Assert.AreEqual("Data", book.GetCell("Data!A1").Worksheet.Name);

        foreach (string bad in new[] { string.Empty, "SHEET2", "x/y", "'x", "x'", new string('n', 32) })
        {
            ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => sheet.Name = bad, bad);
            Assert.AreEqual("Name", error.ParamName);
        }

        Assert.ThrowsExactly<ArgumentNullException>(() => sheet.Name = null!);
        Assert.AreEqual("Data", sheet.Name);
    }

    [TestMethod]
    [Requirement("FR-CHM-277")]
    public void WorksheetName_Set_AllowsAChangeOfCaseOnlyAndTheSameName()
    {
        ChartWorkbook book = NewBook(null, "Sheet1");
        var recorder = new Recorder();
        book.AddChangeListener(recorder);

        book.Worksheets[0].Name = "SHEET1";
        book.Worksheets[0].Name = "SHEET1";

        Assert.AreEqual("SHEET1", book.Worksheets[0].Name);
        Assert.AreEqual("renamed Sheet1 to SHEET1", string.Join("|", recorder.Events));
    }

    // ------------------------------------------------------------------ defined names

    [TestMethod]
    [Requirement("FR-CHM-277")]
    public void AddDefinedName_ValidNames_AreAddedInOrderWithTheirScope()
    {
        ChartWorkbook book = TwoSheets();

        DefinedName total = book.AddDefinedName("Total", "Sheet1!$A$1:$A$3");
        DefinedName local = book.AddDefinedName("Total", "Sheet2!$B$1", localSheetIndex: 1);
        DefinedName constant = book.AddDefinedName("Rate", "=0.25");

        Assert.HasCount(3, book.DefinedNames);
        Assert.IsTrue(ReferenceEquals(total, book.DefinedNames[0]));
        Assert.IsTrue(ReferenceEquals(local, book.DefinedNames[1]));
        Assert.IsTrue(ReferenceEquals(constant, book.DefinedNames[2]));
        Assert.AreEqual(new DefinedName("Total", "Sheet1!$A$1:$A$3", null, false), total);
        Assert.AreEqual(1, local.LocalSheetIndex);
        Assert.IsFalse(local.Hidden);
        Assert.AreEqual("0.25", constant.Formula);
    }

    [TestMethod]
    [Requirement("FR-CHM-277")]
    [DataRow("Total")]
    [DataRow("_x")]
    [DataRow("\\x")]
    [DataRow("a.b")]
    [DataRow("a1b")]
    [DataRow("_xlnm.Print_Area")]
    [DataRow("Rate")]
    [DataRow("XFE1")]
    [DataRow("XFD1048577")]
    [DataRow("ABCD1")]
    [DataRow("Ünï")]
    public void AddDefinedName_NamesThatFollowTheRules_AreAccepted(string name)
    {
        ChartWorkbook book = TwoSheets();

        Assert.AreEqual(name, book.AddDefinedName(name, "Sheet1!A1").Name);
    }

    [TestMethod]
    [Requirement("FR-CHM-277")]
    [DataRow("")]
    [DataRow("1abc")]
    [DataRow("A1")]
    [DataRow("a1")]
    [DataRow("$A$1")]
    [DataRow("XFD1048576")]
    [DataRow("R")]
    [DataRow("r")]
    [DataRow("C")]
    [DataRow("c")]
    [DataRow("R1")]
    [DataRow("C5")]
    [DataRow("RC")]
    [DataRow("R1C1")]
    [DataRow("r12c34")]
    [DataRow("RC2")]
    [DataRow("R3C")]
    [DataRow("R1C")]
    [DataRow("Row1")]
    [DataRow("a b")]
    [DataRow("a-b")]
    [DataRow("a$")]
    [DataRow("a!b")]
    [DataRow(".a")]
    [DataRow("1")]
    public void AddDefinedName_NamesThatBreakARule_ThrowAndAddNothing(string name)
    {
        ChartWorkbook book = TwoSheets();

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => book.AddDefinedName(name, "Sheet1!A1"), name);

        Assert.AreEqual("name", error.ParamName);
        Assert.IsEmpty(book.DefinedNames);
    }

    [TestMethod]
    [Requirement("FR-CHM-277")]
    public void AddDefinedName_NameLength_IsLimitedTo255Characters()
    {
        ChartWorkbook book = TwoSheets();

        Assert.AreEqual(255, book.AddDefinedName(new string('n', 255), "Sheet1!A1").Name.Length);
        Assert.ThrowsExactly<ArgumentException>(() => book.AddDefinedName(new string('n', 256), "Sheet1!A1"));
    }

    [TestMethod]
    [Requirement("FR-CHM-277")]
    public void AddDefinedName_Duplicates_AreRejectedPerScopeWithoutCase()
    {
        ChartWorkbook book = TwoSheets();
        book.AddDefinedName("Total", "Sheet1!A1");
        book.AddDefinedName("Total", "Sheet1!A1", 0);
        book.AddDefinedName("Total", "Sheet1!A1", 1);

        ArgumentException workbookScope = Assert.ThrowsExactly<ArgumentException>(() => book.AddDefinedName("TOTAL", "Sheet1!B1"));
        Assert.ThrowsExactly<ArgumentException>(() => book.AddDefinedName("total", "Sheet1!B1", 0));
        Assert.ThrowsExactly<ArgumentException>(() => book.AddDefinedName("total", "Sheet1!B1", 1));

        Assert.AreEqual("name", workbookScope.ParamName);
        Assert.HasCount(3, book.DefinedNames);
    }

    [TestMethod]
    [Requirement("FR-CHM-277")]
    public void AddDefinedName_BadArguments_Throw()
    {
        ChartWorkbook book = NewBook(new ChartWorkbookOptions { MaxFormulaLength = 20 }, "Sheet1");

        Assert.ThrowsExactly<ArgumentNullException>(() => book.AddDefinedName(null!, "A1"));
        Assert.ThrowsExactly<ArgumentNullException>(() => book.AddDefinedName("X", null!));
        Assert.ThrowsExactly<ArgumentException>(() => book.AddDefinedName("X", string.Empty));
        Assert.ThrowsExactly<ArgumentException>(() => book.AddDefinedName("X", "="));
        Assert.ThrowsExactly<ArgumentException>(() => book.AddDefinedName("X", "  "));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => book.AddDefinedName("X", "A1", 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => book.AddDefinedName("X", "A1", -1));
        FormulaSyntaxException tooLong = Assert.ThrowsExactly<FormulaSyntaxException>(() => book.AddDefinedName("X", new string('1', 21)));
        Assert.AreEqual(20, tooLong.Position);
        Assert.AreEqual(20, book.AddDefinedName("Y", new string('1', 20)).Formula.Length);
        Assert.HasCount(1, book.DefinedNames);
    }

    [TestMethod]
    [Requirement("FR-CHM-277")]
    public void RemoveDefinedName_RemovesTheNameAndRejectsOneThatIsNotInTheWorkbook()
    {
        ChartWorkbook book = TwoSheets();
        DefinedName first = book.AddDefinedName("A_", "Sheet1!A1");
        DefinedName second = book.AddDefinedName("B_", "Sheet1!A2");

        book.RemoveDefinedName(first);

        Assert.HasCount(1, book.DefinedNames);
        Assert.IsTrue(ReferenceEquals(second, book.DefinedNames[0]));
        Assert.ThrowsExactly<ArgumentException>(() => book.RemoveDefinedName(first));
        Assert.ThrowsExactly<ArgumentException>(() => book.RemoveDefinedName(new DefinedName("Other", "Sheet1!A1", null, false)));
        Assert.ThrowsExactly<ArgumentNullException>(() => book.RemoveDefinedName(null!));
        Assert.AreEqual("a_", book.AddDefinedName("a_", "Sheet1!A3").Name);
    }

    // ------------------------------------------------------------------ Clear

    [TestMethod]
    [Requirement("FR-CHM-277")]
    public void Clear_RemovesEveryCellOfTheWorksheetAndKeepsTheWorksheetItsTablesAndOtherWorksheets()
    {
        ChartWorkbook book = TwoSheets();
        Worksheet sheet = book.Worksheets[0];
        Worksheet other = book.Worksheets[1];
        sheet[0, 0].SetValue("name");
        sheet[1, 0].SetValue(1d);
        sheet[1, 1].SetNumberFormat("0.00");
        sheet[5, 5].StoreFormula("A1");
        sheet.AddRowStyle(3, 7);
        sheet.AddColumnStyle(new ColumnStyleSpan(2, 2, 4));
        sheet.SetRowHidden(2, true);
        sheet.AddTable(new SpreadsheetTable("Table1", "Table1", new CellRange(new CellReference(0, 0, false, false, "Sheet1"), new CellReference(1, 1, false, false, "Sheet1")), 1, 0, ["a", "b"]));
        other[0, 0].SetValue("kept");

        book.Clear(0);

        Assert.AreEqual(0, sheet.Store.Count);
        Assert.IsNull(sheet.UsedRange);
        Assert.AreEqual(CellValueKind.Empty, sheet[0, 0].Value.Kind);
        Assert.IsNull(sheet[5, 5].Formula);
        Assert.AreEqual("General", sheet[1, 1].NumberFormatCode);
        Assert.IsEmpty(sheet.RowStyles);
        Assert.IsEmpty(sheet.ColumnStyles);
        Assert.HasCount(1, sheet.Tables);
        Assert.AreEqual("Table1", sheet.Tables[0].Name);
        Assert.IsTrue(sheet.IsRowHidden(2));
        Assert.HasCount(2, book.Worksheets);
        Assert.IsTrue(ReferenceEquals(sheet, book.Worksheets[0]));
        Assert.AreEqual("kept", other[0, 0].Value.Text);

        // The worksheet is usable again.
        sheet[0, 0].SetValue(2d);
        Assert.AreEqual(2d, book.GetCell("A1").Value.Number);
    }

    [TestMethod]
    [Requirement("FR-CHM-277")]
    public void Clear_IndexOutsideTheWorkbook_Throws()
    {
        ChartWorkbook book = TwoSheets();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => book.Clear(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => book.Clear(2));
    }

    [TestMethod]
    [Requirement("FR-CHM-277")]
    [Requirement("FR-CHM-270")]
    public void Clear_OnAWorksheetThatWasNotParsedYet_ParsesItFirstSoThatHiddenRowsAndTablesStay()
    {
        byte[] sheet = WorkbookTestPackages.Utf8(
            "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>"
            + "<row r=\"2\" hidden=\"1\"><c r=\"B2\"><v>5</v></c></row><row r=\"3\"><c r=\"A3\" t=\"str\"><v>x</v></c></row></sheetData></worksheet>");
        byte[] package = WorkbookTestPackages.Package(worksheetParts: [sheet]);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        WorkbookReadResult result = WorkbookPackageReader.Read(new MemorySource(package), ChartWorkbookOptions.Default, scope);
        ChartWorkbook book = result.Workbook!;
        Worksheet loaded = book.Worksheets[0];
        Assert.IsTrue(loaded.IsPending);

        book.Clear(0);

        Assert.IsFalse(loaded.IsPending);
        Assert.AreEqual(0, loaded.Store.Count);
        Assert.IsTrue(loaded.IsRowHidden(1));
        Assert.AreEqual(CellValueKind.Empty, book.GetCell("B2").Value.Kind);
    }

    // ------------------------------------------------------------------ notifications

    [TestMethod]
    [Requirement("FR-CHM-277")]
    [Requirement("FR-CHM-276")]
    public void Listener_IsToldOfEveryEditThatChangesSomething()
    {
        ChartWorkbook book = NewBook(null, "Sheet1");
        var recorder = new Recorder();
        book.AddChangeListener(recorder);

        book.AddWorksheet("Sheet2");
        book.Worksheets[1].Name = "Data";
        book.GetCell("Sheet1!B2").SetValue(1d);
        book.GetCell("Sheet1!B2").SetNumberFormat("0.00");
        book.GetCell("Sheet1!C3").SetValue(new DateTime(2024, 3, 15));
        DefinedName name = book.AddDefinedName("Total", "Sheet1!B2");
        book.RemoveDefinedName(name);
        book.Clear(0);

        Assert.AreEqual("added Sheet2|renamed Sheet2 to Data|cell Sheet1!1,1 Value|cell Sheet1!1,1 NumberFormat|cell Sheet1!2,2 Value, NumberFormat|name added Total|name removed Total|cleared Sheet1", string.Join("|", recorder.Events));
    }

    [TestMethod]
    [Requirement("FR-CHM-276")]
    public void Listener_IsNotToldOfAnEditThatChangesNothingAndNotAfterItIsRemoved()
    {
        ChartWorkbook book = NewBook(null, "Sheet1");
        var recorder = new Recorder();
        book.AddChangeListener(recorder);
        Cell cell = book.GetCell("A1");
        cell.SetValue("x");
        cell.SetNumberFormat("0.00");
        recorder.Events.Clear();

        cell.SetValue("x");
        cell.SetNumberFormat("0.00");
        book.GetCell("B1").SetValue((string?)null);
        Assert.ThrowsExactly<UnsupportedCellValueException>(() => cell.SetValue(double.NaN));
        Assert.ThrowsExactly<ArgumentException>(() => cell.SetNumberFormat("0.0\"x"));

        Assert.IsEmpty(recorder.Events);

        // A value that replaces a formula with the same cached value still changes the cell: the formula goes.
        cell.StoreFormula("1+1");
        cell.StoreValue(CellValue.FromText("x"));
        cell.SetValue("x");
        Assert.AreEqual("cell Sheet1!0,0 Formula", string.Join("|", recorder.Events));

        Assert.IsTrue(book.RemoveChangeListener(recorder));
        Assert.IsFalse(book.RemoveChangeListener(recorder));
        recorder.Events.Clear();
        cell.SetValue("y");
        Assert.IsEmpty(recorder.Events);
    }
}
