// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet;

/// <summary>
/// Tests of the core types of the workbook model (T16.19.01, spec 16 sections 3.15, 3.19 and 6.11): sparse storage and zero-based indices of
/// worksheets and cells, the exceptions of FR-CHM-323, the options of IR-CHM-005 with the defaults of section 3.19, and the registration of the
/// diagnostic codes of section 8.1. The expected values are the literals of the spec chapter, not values read from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SpreadsheetModelTests
{
    private const int LastRow = 1_048_575;
    private const int LastColumn = 16_383;

    private static Worksheet NewSheet(string name = "Sheet1")
    {
        var workbook = new ChartWorkbook(ChartWorkbookOptions.Default);
        return workbook.AppendWorksheet(name);
    }

    // ------------------------------------------------------------------ sparse storage

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void Cell_AnywhereInTheGrid_IsAHandleThatAllocatesNoStorage()
    {
        Worksheet sheet = NewSheet();

        Cell far = sheet[LastRow, LastColumn];
        Cell near = sheet[0, 0];

        // Reading every member of a handle is not a reason to store anything.
        Assert.AreEqual(CellValueKind.Empty, far.Value.Kind);
        Assert.IsNull(far.Formula);
        Assert.AreEqual("General", far.NumberFormatCode);
        Assert.AreEqual(0, far.BuiltInNumberFormatId);
        Assert.IsFalse(far.IsHidden);
        Assert.AreEqual(CellValueKind.Empty, near.Value.Kind);
        Assert.AreEqual(0, sheet.Store.Count);
        Assert.IsNull(sheet.UsedRange);
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void Cell_Handles_AreCheapEnoughToTakeAMillion()
    {
        Worksheet sheet = NewSheet();

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1_000_000; i++)
        {
            _ = sheet[i % 1000, i % 100];
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // A handle is a 32-byte object; a million of them are the only allocation, and the store holds nothing.
        Assert.IsLessThan(64_000_000L, allocated);
        Assert.AreEqual(0, sheet.Store.Count);
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void Store_SettingOneFarCell_HoldsExactlyOneRecord()
    {
        Worksheet sheet = NewSheet();

        sheet[LastRow, LastColumn].StoreValue(CellValue.FromNumber(42.5));

        Assert.AreEqual(1, sheet.Store.Count);
        Assert.AreEqual(42.5, sheet[LastRow, LastColumn].Value.Number);
        Assert.AreEqual(CellValueKind.Number, sheet[LastRow, LastColumn].Value.Kind);
        Assert.AreEqual(CellValueKind.Empty, sheet[LastRow, LastColumn - 1].Value.Kind);
        Assert.AreEqual(CellValueKind.Empty, sheet[LastRow - 1, LastColumn].Value.Kind);
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void Store_FormulaAlone_TakesARecordAndKeepsItsText()
    {
        Worksheet sheet = NewSheet();

        sheet[2, 1].StoreFormula("SUM(A1:A2)");

        Assert.AreEqual(1, sheet.Store.Count);
        Assert.AreEqual("SUM(A1:A2)", sheet[2, 1].Formula);
        Assert.IsTrue(sheet.Store.TryGet(2, 1, out CellRecord stored) && stored.Value.IsEmpty, "No cached value is stored; a read would evaluate the formula.");
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void Store_FormulaCell_KeepsTheCachedValueAndTheFormulaTogether()
    {
        Worksheet sheet = NewSheet();
        Cell cell = sheet[0, 0];

        cell.StoreFormula("1+2");
        cell.StoreValue(CellValue.FromNumber(3));
        cell.StoreValue(CellValue.FromNumber(4));

        Assert.AreEqual("1+2", cell.Formula);
        Assert.AreEqual(4d, cell.Value.Number);
        Assert.AreEqual(1, sheet.Store.Count);

        cell.StoreFormula(null);

        Assert.IsNull(cell.Formula);
        Assert.AreEqual(4d, cell.Value.Number);
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void Store_EmptyValueOnABlankCell_AllocatesNothing()
    {
        Worksheet sheet = NewSheet();

        sheet[5, 5].StoreValue(CellValue.Empty);
        sheet[6, 6].StoreNumberFormat(null, null);
        sheet[7, 7].StoreNumberFormat("General", 0);
        sheet[8, 8].StoreNumberFormat("General", null);
        sheet[9, 9].StoreFormula(null);

        Assert.AreEqual(0, sheet.Store.Count);
        Assert.IsNull(sheet.UsedRange);
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void Store_ClearingTheLastPart_RemovesTheRecord()
    {
        Worksheet sheet = NewSheet();
        Cell cell = sheet[3, 3];
        cell.StoreValue(CellValue.FromText("x"));
        cell.StoreNumberFormat("0.00", 2);
        Assert.AreEqual(1, sheet.Store.Count);

        cell.StoreValue(CellValue.Empty);
        Assert.AreEqual(1, sheet.Store.Count, "The number format keeps the record.");

        cell.StoreNumberFormat(null, null);
        Assert.AreEqual(0, sheet.Store.Count);
        Assert.IsNull(sheet.UsedRange);
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void Store_Remove_DropsValueFormulaAndFormat()
    {
        Worksheet sheet = NewSheet();
        Cell cell = sheet[1, 1];
        cell.StoreFormula("A1");
        cell.StoreValue(CellValue.FromBoolean(true));
        cell.StoreNumberFormat("0%", 9);

        cell.StoreClear();

        Assert.AreEqual(0, sheet.Store.Count);
        Assert.IsNull(cell.Formula);
        Assert.AreEqual(CellValueKind.Empty, cell.Value.Kind);
        Assert.AreEqual("General", cell.NumberFormatCode);
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void UsedRange_IsTheBoundingBoxOfStoredCells_AndShrinksWhenTheEdgeIsCleared()
    {
        Worksheet sheet = NewSheet("Data");
        sheet[4, 2].StoreValue(CellValue.FromNumber(1));
        sheet[1, 7].StoreValue(CellValue.FromText("a"));
        sheet[9, 3].StoreNumberFormat("0.0", 165);

        CellRange? range = sheet.UsedRange;

        Assert.IsNotNull(range);
        Assert.AreEqual(new CellReference(1, 2, false, false, "Data"), range.Value.Start);
        Assert.AreEqual(new CellReference(9, 7, false, false, "Data"), range.Value.End);

        sheet[9, 3].StoreClear();
        sheet[1, 7].StoreClear();

        range = sheet.UsedRange;
        Assert.IsNotNull(range);
        Assert.AreEqual(new CellReference(4, 2, false, false, "Data"), range.Value.Start);
        Assert.AreEqual(new CellReference(4, 2, false, false, "Data"), range.Value.End);
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void UsedRange_OfASingleCellAtTheCorner_IsThatCell()
    {
        Worksheet sheet = NewSheet();
        sheet[LastRow, LastColumn].StoreValue(CellValue.FromNumber(1));

        CellRange? range = sheet.UsedRange;

        Assert.IsNotNull(range);
        Assert.AreEqual(LastRow, range.Value.Start.Row);
        Assert.AreEqual(LastColumn, range.Value.End.Column);
    }

    // ------------------------------------------------------------------ number formats

    [TestMethod]
    [Requirement("FR-CHM-274")]
    public void NumberFormat_DefaultsToGeneralWithBuiltInId0_AndKeepsWhatItWasGiven()
    {
        Worksheet sheet = NewSheet();

        sheet[0, 0].StoreNumberFormat("0.00", 2);
        sheet[0, 1].StoreNumberFormat("[$-409]d-mmm", null);

        Assert.AreEqual("0.00", sheet[0, 0].NumberFormatCode);
        Assert.AreEqual(2, sheet[0, 0].BuiltInNumberFormatId);
        Assert.AreEqual("[$-409]d-mmm", sheet[0, 1].NumberFormatCode);
        Assert.IsNull(sheet[0, 1].BuiltInNumberFormatId);
        Assert.AreEqual("General", sheet[0, 2].NumberFormatCode);
        Assert.AreEqual(0, sheet[0, 2].BuiltInNumberFormatId);
    }

    // ------------------------------------------------------------------ indices, handles and hidden

    [TestMethod]
    [Requirement("IR-CHM-003")]
    [DataRow(-1, 0)]
    [DataRow(0, -1)]
    [DataRow(1_048_576, 0)]
    [DataRow(0, 16_384)]
    public void Indexer_OutsideTheGrid_ThrowsArgumentOutOfRange(int row, int column)
    {
        Worksheet sheet = NewSheet();

        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sheet[row, column]);

        Assert.AreEqual(row is < 0 or >= 1_048_576 ? "row" : "column", exception.ParamName);
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void Cell_ExposesZeroBasedIndicesAndItsWorksheet()
    {
        Worksheet sheet = NewSheet();

        Cell cell = sheet[LastRow, 0];

        Assert.AreSame(sheet, cell.Worksheet);
        Assert.AreEqual(LastRow, cell.Row);
        Assert.AreEqual(0, cell.Column);
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void Cell_Equality_IsTheSameCellOfTheSameWorksheet()
    {
        var workbook = new ChartWorkbook(ChartWorkbookOptions.Default);
        Worksheet first = workbook.AppendWorksheet("A");
        Worksheet second = workbook.AppendWorksheet("B");

        Assert.AreEqual(first[3, 4], first[3, 4]);
        Assert.AreEqual(first[3, 4].GetHashCode(), first[3, 4].GetHashCode());
        Assert.AreNotEqual(first[3, 4], first[4, 3]);
        Assert.AreNotEqual(first[3, 4], second[3, 4]);
        Assert.IsFalse(first[3, 4].Equals((object?)null));
        Assert.IsFalse(first[3, 4].Equals(new object()));
    }

    [TestMethod]
    [Requirement("FR-CHM-274")]
    public void Hidden_RowsAndColumns_DriveTheQueriesAndCellIsHidden()
    {
        Worksheet sheet = NewSheet();
        sheet.SetRowHidden(2, true);
        sheet.SetColumnHidden(5, true);

        Assert.IsTrue(sheet.IsRowHidden(2));
        Assert.IsFalse(sheet.IsRowHidden(3));
        Assert.IsTrue(sheet.IsColumnHidden(5));
        Assert.IsFalse(sheet.IsColumnHidden(4));
        Assert.IsTrue(sheet[2, 0].IsHidden);
        Assert.IsTrue(sheet[0, 5].IsHidden);
        Assert.IsTrue(sheet[2, 5].IsHidden);
        Assert.IsFalse(sheet[3, 4].IsHidden);

        sheet.SetRowHidden(2, false);

        Assert.IsFalse(sheet.IsRowHidden(2));
        Assert.IsFalse(sheet[2, 0].IsHidden);
        Assert.AreEqual(0, sheet.Store.Count, "Hidden flags take no cell storage.");
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void Hidden_OutsideTheGrid_ThrowsArgumentOutOfRange()
    {
        Worksheet sheet = NewSheet();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sheet.IsRowHidden(1_048_576));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sheet.IsColumnHidden(-1));
    }

    // ------------------------------------------------------------------ workbook, worksheets, names and tables

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void Workbook_KeepsWorksheetsInOrderWithTheirIndices()
    {
        var workbook = new ChartWorkbook(ChartWorkbookOptions.Default);

        Worksheet one = workbook.AppendWorksheet("Zeta");
        Worksheet two = workbook.AppendWorksheet("Alpha");

        Worksheet[] expected1 = [one, two];
        CollectionAssert.AreEqual(expected1, workbook.Worksheets.ToArray());
        Assert.AreEqual(0, one.Index);
        Assert.AreEqual(1, two.Index);
        Assert.AreEqual("Alpha", two.Name);
        Assert.AreSame(workbook, two.Workbook);
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void Workbook_Defaults_AreTheEmpty1900Workbook()
    {
        var workbook = new ChartWorkbook(ChartWorkbookOptions.Default);

        Assert.AreEqual(DateSystem.Excel1900, workbook.DateSystem);
        Assert.IsEmpty(workbook.Worksheets);
        Assert.IsEmpty(workbook.DefinedNames);
        Assert.AreSame(ChartWorkbookOptions.Default, workbook.Options);
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void Workbook_DateSystem_ChangesWithoutTouchingValues_AndRejectsUndefinedMembers()
    {
        var workbook = new ChartWorkbook(ChartWorkbookOptions.Default);
        Worksheet sheet = workbook.AppendWorksheet("S");
        sheet[0, 0].StoreValue(CellValue.FromNumber(44927));

        workbook.DateSystem = DateSystem.Excel1904;

        Assert.AreEqual(DateSystem.Excel1904, workbook.DateSystem);
        Assert.AreEqual(44927d, sheet[0, 0].Value.Number);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => workbook.DateSystem = (DateSystem)7);
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void Workbook_DefinedNames_KeepOrderScopeAndHiddenFlag()
    {
        var workbook = new ChartWorkbook(ChartWorkbookOptions.Default);
        workbook.AppendWorksheet("Sheet1");

        workbook.AppendDefinedName(new DefinedName("Sales", "Sheet1!$A$1:$A$9", null, false));
        workbook.AppendDefinedName(new DefinedName("_xlnm.Print_Area", "Sheet1!$A$1:$C$3", 0, true));

        Assert.HasCount(2, workbook.DefinedNames);
        Assert.AreEqual("Sales", workbook.DefinedNames[0].Name);
        Assert.IsNull(workbook.DefinedNames[0].LocalSheetIndex);
        Assert.AreEqual("_xlnm.Print_Area", workbook.DefinedNames[1].Name);
        Assert.AreEqual(0, workbook.DefinedNames[1].LocalSheetIndex);
        Assert.IsTrue(workbook.DefinedNames[1].Hidden);
        Assert.AreEqual(new DefinedName("Sales", "Sheet1!$A$1:$A$9", null, false), workbook.DefinedNames[0]);
    }

    [TestMethod]
    [Requirement("FR-CHM-274")]
    public void Table_HoldsItsPartsAndCopiesTheColumns()
    {
        Worksheet sheet = NewSheet();
        var range = new CellRange(new CellReference(0, 0, false, false, null), new CellReference(4, 2, false, false, null));
        var columns = new List<string> { "Region", "Q1", "Q2" };

        var table = new SpreadsheetTable("Table1", "Table1", range, 1, 0, columns);
        sheet.AddTable(table);
        columns[0] = "changed";

        Assert.AreSame(table, sheet.Tables.Single());
        Assert.AreEqual("Table1", table.Name);
        Assert.AreEqual("Table1", table.DisplayName);
        Assert.AreEqual(range, table.Range);
        Assert.AreEqual(1, table.HeaderRowCount);
        Assert.AreEqual(0, table.TotalsRowCount);
        string[] expected2 = ["Region", "Q1", "Q2"];
        CollectionAssert.AreEqual(expected2, table.Columns.ToArray());
    }

    [TestMethod]
    [Requirement("FR-CHM-274")]
    [DataRow(-1, 0)]
    [DataRow(2, 0)]
    [DataRow(0, -1)]
    [DataRow(0, 2)]
    public void Table_HeaderOrTotalsRowCountOutsideZeroOrOne_Throws(int header, int totals)
    {
        var range = new CellRange(new CellReference(0, 0, false, false, null), new CellReference(4, 2, false, false, null));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SpreadsheetTable("T", "T", range, header, totals, ["A"]));
    }

    // ------------------------------------------------------------------ cell values

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void CellValue_Default_IsEmpty_AndFactoriesSetOnlyTheirKind()
    {
        Assert.AreEqual(CellValueKind.Empty, default(CellValue).Kind);
        Assert.IsTrue(CellValue.Empty.IsEmpty);
        Assert.AreEqual(new CellValue(CellValueKind.Number, 2.5, null, false, CellError.Null), CellValue.FromNumber(2.5));
        Assert.AreEqual(new CellValue(CellValueKind.Text, 0, "t", false, CellError.Null), CellValue.FromText("t"));
        Assert.AreEqual(new CellValue(CellValueKind.Boolean, 0, null, true, CellError.Null), CellValue.FromBoolean(true));
        Assert.AreEqual(new CellValue(CellValueKind.Error, 0, null, false, CellError.Div0), CellValue.FromError(CellError.Div0));
        Assert.AreEqual(string.Empty, CellValue.FromText(string.Empty).Text);
        Assert.IsFalse(CellValue.FromText(string.Empty).IsEmpty);
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void CellValue_Factories_RejectNullTextAndUndefinedErrors()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => CellValue.FromText(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CellValue.FromError((CellError)10));
    }

    [TestMethod]
    [Requirement("IR-CHM-003")]
    public void CellError_HasTheTenValuesOfTheSpecInOrder()
    {
        string[] names = [.. Enum.GetNames<CellError>()];

        string[] expected3 = ["Null", "Div0", "Value", "Ref", "Name", "Num", "NA", "GettingData", "Spill", "Calc"];
        CollectionAssert.AreEqual(expected3, names);
        string[] expected4 = ["Empty", "Number", "Text", "Boolean", "Error"];
        CollectionAssert.AreEqual(expected4, Enum.GetNames<CellValueKind>());
    }

    // ------------------------------------------------------------------ exceptions

    [TestMethod]
    [Requirement("FR-CHM-323")]
    [Requirement("IR-CHM-004")]
    public void Exceptions_DeriveFromChartWorkbookException_AndFromPowerSharpException()
    {
        Assert.IsTrue(typeof(PowerSharpException).IsAssignableFrom(typeof(ChartWorkbookException)));
        foreach (Type type in new[] { typeof(FormulaSyntaxException), typeof(InvalidCellReferenceException), typeof(UnsupportedCellValueException), typeof(FormulaCircularReferenceException) })
        {
            Assert.AreSame(typeof(ChartWorkbookException), type.BaseType, type.Name);
            Assert.IsTrue(type.IsSealed, type.Name);
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-323")]
    public void FormulaSyntaxException_CarriesPositionCellAndCodePS1620()
    {
        var exception = new FormulaSyntaxException(7, "unexpected ')'", "Sheet1!B2");

        Assert.AreEqual(7, exception.Position);
        Assert.AreEqual("Sheet1!B2", exception.CellReference);
        Assert.AreEqual("PS1620", exception.Code.Value);
        Assert.AreEqual("Invalid formula at position 7: unexpected ')'. (cell Sheet1!B2)", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-CHM-323")]
    public void FormulaSyntaxException_WithoutACell_HasNoCellReference()
    {
        var exception = new FormulaSyntaxException(0, "empty formula");

        Assert.IsNull(exception.CellReference);
        Assert.AreEqual("Invalid formula at position 0: empty formula.", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-CHM-323")]
    public void FormulaSyntaxException_InvalidArguments_AreRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FormulaSyntaxException(-1, "x"));
        Assert.ThrowsExactly<ArgumentException>(() => new FormulaSyntaxException(0, string.Empty));
        Assert.ThrowsExactly<ArgumentNullException>(() => new FormulaSyntaxException(0, null!));
    }

    [TestMethod]
    [Requirement("FR-CHM-323")]
    public void InvalidCellReferenceException_NamesTheTextAndEscapesControlCharacters()
    {
        var exception = new InvalidCellReferenceException("XFE1\n", "the column is beyond XFD", "Sheet1!A1");

        Assert.AreEqual("PS1602", exception.Code.Value);
        Assert.AreEqual("Sheet1!A1", exception.CellReference);
        Assert.AreEqual("Invalid cell reference 'XFE1\\u000A': the column is beyond XFD. (cell Sheet1!A1)", exception.Message);
        Assert.IsFalse(exception.Message.Contains('\n', StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-CHM-323")]
    public void InvalidCellReferenceException_TruncatesLongDocumentText()
    {
        string text = new('A', 200);

        var exception = new InvalidCellReferenceException(text, "not a reference");

        Assert.IsNull(exception.CellReference);
        Assert.Contains(new string('A', 64) + "…", exception.Message);
        Assert.DoesNotContain(new string('A', 65), exception.Message);
    }

    [TestMethod]
    [Requirement("FR-CHM-323")]
    public void UnsupportedCellValueException_CarriesTheValueType()
    {
        var exception = new UnsupportedCellValueException(typeof(Guid), "only numbers, text, Booleans and dates can be stored", "S!C3");

        Assert.AreEqual(typeof(Guid), exception.ValueType);
        Assert.AreEqual("S!C3", exception.CellReference);
        Assert.AreEqual("PS1602", exception.Code.Value);
        Assert.AreEqual("The cell cannot hold a value of type System.Guid: only numbers, text, Booleans and dates can be stored. (cell S!C3)", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-CHM-323")]
    public void UnsupportedCellValueException_WithoutAType_StillSaysWhy()
    {
        var exception = new UnsupportedCellValueException(null, "NaN is not a number a cell can hold");

        Assert.IsNull(exception.ValueType);
        Assert.IsNull(exception.CellReference);
        Assert.AreEqual("The cell cannot hold this value: NaN is not a number a cell can hold.", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-CHM-323")]
    [Requirement("FR-CHM-321")]
    public void FormulaCircularReferenceException_CarriesTheCycleAndTakesItsFirstCellByDefault()
    {
        var exception = new FormulaCircularReferenceException(["Sheet1!A1", "Sheet1!B1", "Sheet1!C1"]);

        string[] expected5 = ["Sheet1!A1", "Sheet1!B1", "Sheet1!C1"];
        CollectionAssert.AreEqual(expected5, exception.Cycle.ToArray());
        Assert.AreEqual("Sheet1!A1", exception.CellReference);
        Assert.AreEqual("PS1611", exception.Code.Value);
        Assert.AreEqual("Circular reference through 3 cell(s): Sheet1!A1 -> Sheet1!B1 -> Sheet1!C1 -> Sheet1!A1.", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-CHM-321")]
    public void FormulaCircularReferenceException_CopiesTheCycle_AndAcceptsAnExplicitCell()
    {
        var cycle = new List<string> { "S!A1" };

        var exception = new FormulaCircularReferenceException(cycle, "S!Z9");
        cycle[0] = "changed";
        cycle.Add("more");

        string[] expected6 = ["S!A1"];
        CollectionAssert.AreEqual(expected6, exception.Cycle.ToArray());
        Assert.AreEqual("S!Z9", exception.CellReference);
        Assert.AreEqual("Circular reference through 1 cell(s): S!A1 -> S!A1.", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-CHM-321")]
    public void FormulaCircularReferenceException_LongCycle_ListsEightCellsAndCountsAll()
    {
        string[] cycle = [.. Enumerable.Range(1, 12).Select(static row => "S!A" + row)];

        var exception = new FormulaCircularReferenceException(cycle);

        Assert.AreEqual(12, exception.Cycle.Count);
        Assert.AreEqual("Circular reference through 12 cell(s): S!A1 -> S!A2 -> S!A3 -> S!A4 -> S!A5 -> S!A6 -> S!A7 -> S!A8 -> ….", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-CHM-321")]
    public void FormulaCircularReferenceException_EmptyOrNullCycle_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new FormulaCircularReferenceException(null!));
        Assert.ThrowsExactly<ArgumentException>(() => new FormulaCircularReferenceException([]));
        Assert.ThrowsExactly<ArgumentException>(() => new FormulaCircularReferenceException(["S!A1", null!]));
    }

    [TestMethod]
    [Requirement("IR-CHM-004")]
    public void ChartWorkbookException_Base_CarriesCodeCellAndLocation()
    {
        var location = new DiagnosticLocation(PartName: "/xl/workbook.xml");
        var inner = new InvalidOperationException("inner");

        var exception = new ChartWorkbookException(DiagnosticCode.Parse("PS1620"), "text", "S!A1", location, inner);

        Assert.AreEqual("S!A1", exception.CellReference);
        Assert.AreSame(location, exception.Location);
        Assert.AreSame(inner, exception.InnerException);
        Assert.ThrowsExactly<ArgumentException>(() => new ChartWorkbookException(default, "text"));
    }

    // ------------------------------------------------------------------ options

    [TestMethod]
    [Requirement("IR-CHM-005")]
    public void Options_Defaults_AreThoseOfSection319()
    {
        var options = new ChartWorkbookOptions();

        Assert.IsTrue(options.RecoverWorkbookFromCache);
        Assert.AreSame(NumberFormatCulture.Invariant, options.FormatCulture);
        Assert.AreEqual(CalculationMode.OnRefresh, options.Calculation);
        Assert.IsFalse(options.RecalculateVolatileFunctions);
        Assert.IsTrue(options.ThrowOnCircularReference);
        Assert.AreEqual(1_000_000, options.MaxCells);
        Assert.AreEqual(8_192, options.MaxFormulaLength);
        Assert.AreEqual(256, options.MaxEvaluationDepth);
        Assert.AreEqual(options, ChartWorkbookOptions.Default);
    }

    [TestMethod]
    [Requirement("IR-CHM-005")]
    public void Options_IsAnImmutableSealedRecord()
    {
        Type type = typeof(ChartWorkbookOptions);

        Assert.IsTrue(type.IsSealed);
        Assert.IsNotNull(type.GetMethod("<Clone>$"), "A record has the clone method.");
        foreach (System.Reflection.PropertyInfo property in type.GetProperties().Where(static p => p.Name != "EqualityContract" && p.GetSetMethod() is not null))
        {
            System.Reflection.MethodInfo setter = property.SetMethod!;
            Assert.IsTrue(setter.ReturnParameter.GetRequiredCustomModifiers().Any(static m => m.FullName == "System.Runtime.CompilerServices.IsExternalInit"), property.Name + " has a setter that is not init-only.");
        }
    }

    [TestMethod]
    [Requirement("IR-CHM-005")]
    public void Options_WithExpression_ChangesACopy()
    {
        ChartWorkbookOptions changed = ChartWorkbookOptions.Default with { MaxCells = 10, Calculation = CalculationMode.OnEdit, ThrowOnCircularReference = false };

        Assert.AreEqual(10, changed.MaxCells);
        Assert.AreEqual(CalculationMode.OnEdit, changed.Calculation);
        Assert.IsFalse(changed.ThrowOnCircularReference);
        Assert.AreEqual(1_000_000, ChartWorkbookOptions.Default.MaxCells);
        Assert.AreNotEqual(ChartWorkbookOptions.Default, changed);
    }

    [TestMethod]
    [Requirement("IR-CHM-005")]
    [DataRow(nameof(ChartWorkbookOptions.MaxCells), 0)]
    [DataRow(nameof(ChartWorkbookOptions.MaxCells), -5)]
    [DataRow(nameof(ChartWorkbookOptions.MaxFormulaLength), 0)]
    [DataRow(nameof(ChartWorkbookOptions.MaxEvaluationDepth), 0)]
    [DataRow(nameof(ChartWorkbookOptions.Calculation), 3)]
    [DataRow(nameof(ChartWorkbookOptions.Calculation), -1)]
    public void Options_InvalidValue_IsRejectedWhenSet(string property, int value)
    {
        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
        {
            _ = property switch
            {
                nameof(ChartWorkbookOptions.MaxCells) => new ChartWorkbookOptions { MaxCells = value },
                nameof(ChartWorkbookOptions.MaxFormulaLength) => new ChartWorkbookOptions { MaxFormulaLength = value },
                nameof(ChartWorkbookOptions.MaxEvaluationDepth) => new ChartWorkbookOptions { MaxEvaluationDepth = value },
                _ => new ChartWorkbookOptions { Calculation = (CalculationMode)value },
            };
        });

        Assert.AreEqual(property, exception.ParamName);
    }

    [TestMethod]
    [Requirement("IR-CHM-005")]
    public void Options_InvalidValueInAWithExpression_IsRejectedToo()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ChartWorkbookOptions.Default with { MaxEvaluationDepth = 0 });
        Assert.ThrowsExactly<ArgumentNullException>(() => ChartWorkbookOptions.Default with { FormatCulture = null! });
    }

    [TestMethod]
    [Requirement("IR-CHM-005")]
    public void Options_SmallestValidLimits_AreAccepted()
    {
        var options = new ChartWorkbookOptions { MaxCells = 1, MaxFormulaLength = 1, MaxEvaluationDepth = 1, Calculation = CalculationMode.Manual };

        Assert.AreEqual(1, options.MaxCells);
        Assert.AreEqual(1, options.MaxFormulaLength);
        Assert.AreEqual(1, options.MaxEvaluationDepth);
        Assert.AreEqual(CalculationMode.Manual, options.Calculation);
    }

    [TestMethod]
    [Requirement("IR-CHM-005")]
    public void LoadAndCreateOptions_ComposeTheChartOptions_AndRejectNull()
    {
        Assert.AreSame(ChartWorkbookOptions.Default, new LoadOptions().Charts);
        Assert.AreSame(ChartWorkbookOptions.Default, new CreateOptions().Charts);

        var custom = new ChartWorkbookOptions { MaxCells = 5 };
        Assert.AreSame(custom, (new LoadOptions { Charts = custom }).Charts);
        Assert.AreSame(custom, (new CreateOptions { Charts = custom }).Charts);

        ArgumentException load = Assert.ThrowsExactly<ArgumentException>(() => new LoadOptions { Charts = null! }.Validate());
        ArgumentException create = Assert.ThrowsExactly<ArgumentException>(() => new CreateOptions { Charts = null! }.Validate());
        Assert.AreEqual("Charts", load.ParamName);
        Assert.AreEqual("Charts", create.ParamName);
        new LoadOptions { Charts = custom }.Validate();
        new CreateOptions { Charts = custom }.Validate();
    }

    // ------------------------------------------------------------------ diagnostic codes

    [TestMethod]
    [Requirement("FR-CHM-313")]
    [Requirement("FR-CHM-321")]
    [Requirement("FR-CHM-274")]
    [Requirement("FR-CHM-273")]
    [Requirement("FR-CHM-283")]
    [Requirement("FR-CHM-271")]
    [DataRow("PS1610", "UnsupportedFunction", DiagnosticSeverity.Warning)]
    [DataRow("PS1611", "CircularReference", DiagnosticSeverity.Warning)]
    [DataRow("PS1614", "InvalidNumberFormat", DiagnosticSeverity.Warning)]
    [DataRow("PS1620", "FormulaParseFailedOnLoad", DiagnosticSeverity.Warning)]
    [DataRow("PS1622", "TableRangeAdjusted", DiagnosticSeverity.Info)]
    [DataRow("PS1623", "IterativeCalculationIgnored", DiagnosticSeverity.Warning)]
    public void Codes_OfTheWorkbookModel_AreRegisteredWithTheSeverityOfSection81(string code, string name, DiagnosticSeverity severity)
    {
        var parsed = DiagnosticCode.Parse(code);

        Assert.IsTrue(CodeCatalog.TryGet(parsed, out CodeInfo? info));
        Assert.AreEqual(name, info.Name);
        Assert.AreEqual(DiagnosticCodeKind.Diagnostic, info.Kind);
        Assert.AreEqual(16, info.Chapter);
        Assert.AreEqual(severity, info.Severity);
        Assert.IsFalse(info.IsRetired);

        DiagnosticDescriptor descriptor = SpreadsheetDiagnostics.Descriptors.Single(d => d.Code == parsed);
        Assert.AreEqual(name, descriptor.Name);
        Assert.AreEqual(severity, descriptor.DefaultSeverity);
    }

    [TestMethod]
    [Requirement("FR-CHM-323")]
    public void Codes_Descriptors_AreTheSixOfTheTaskInNumberOrder()
    {
        string[] codes = [.. SpreadsheetDiagnostics.Descriptors.Select(static d => d.Code.Value)];

        string[] expected7 = ["PS1610", "PS1611", "PS1614", "PS1620", "PS1622", "PS1623"];
        CollectionAssert.AreEqual(expected7, codes);
        Assert.AreEqual("PS1610", SpreadsheetDiagnostics.UnsupportedFunction.Code.Value);
        Assert.AreEqual("PS1611", SpreadsheetDiagnostics.CircularReference.Code.Value);
        Assert.AreEqual("PS1614", SpreadsheetDiagnostics.InvalidNumberFormat.Code.Value);
        Assert.AreEqual("PS1620", SpreadsheetDiagnostics.FormulaParseFailedOnLoad.Code.Value);
        Assert.AreEqual("PS1622", SpreadsheetDiagnostics.TableRangeAdjusted.Code.Value);
        Assert.AreEqual("PS1623", SpreadsheetDiagnostics.IterativeCalculationIgnored.Code.Value);
    }

    [TestMethod]
    [Requirement("IR-CHM-004")]
    public void Codes_OfTheExceptions_AreRegistered()
    {
        ChartWorkbookException[] exceptions =
        [
            new FormulaSyntaxException(0, "x"),
            new InvalidCellReferenceException("A", "x"),
            new UnsupportedCellValueException(null, "x"),
            new FormulaCircularReferenceException(["S!A1"]),
        ];

        foreach (ChartWorkbookException exception in exceptions)
        {
            Assert.IsTrue(CodeCatalog.TryGet(exception.Code, out CodeInfo? info), exception.GetType().Name);
            Assert.AreEqual(16, info.Chapter, exception.GetType().Name);
        }
    }
}
