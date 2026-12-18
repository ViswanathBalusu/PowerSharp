// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Calculation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Calculation;

/// <summary>
/// Tests of the calculation modes and the dirty marks of the formula engine (T16.22.02, spec 16 FR-CHM-320, sections 6.12.1 and 6.12.3): the mode
/// table, the first read of a formula cell without a cached value, the incremental recalculation after a cell edit in <c>OnEdit</c>, and the dirty
/// sets after value, formula, number-format, clear, table, rename, name, structural and new-worksheet edits. Expected dirty sets are worked out by
/// hand from the formulas. The recalculator is T16.22.03's; a recording calculator stands in for it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-320")]
public sealed class CalculationModeTests
{
    private static readonly CalculationMode[] s_modes = [CalculationMode.Manual, CalculationMode.OnRefresh, CalculationMode.OnEdit];

    private static ChartWorkbook NewBook(CalculationMode mode = CalculationMode.OnRefresh, params string[] sheets)
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default with { Calculation = mode });
        foreach (string name in sheets.Length == 0 ? ["Sheet1"] : sheets)
        {
            book.AddWorksheet(name);
        }

        return book;
    }

    private static void Formula(ChartWorkbook book, string cell, string formula)
    {
        book.GetCell(cell).SetFormula(formula);
    }

    private static string Dirty(ChartWorkbook book)
    {
        return string.Join(" ", book.Calculation.Dirty.GetDirtyNodes().Select(node => node.ToString()));
    }

    // Starts from a clean slate: the graph is built and nothing is dirty or changed.
    private static void Settle(ChartWorkbook book)
    {
        book.Calculation.Graph.EnsureBuilt();
        book.Calculation.Dirty.ClearAll();
    }

    private static CellRange Area(Worksheet sheet, int firstRow, int firstColumn, int lastRow, int lastColumn)
    {
        return new CellRange(
            new CellReference(firstRow, firstColumn, RowAbsolute: true, ColumnAbsolute: true, sheet.Name),
            new CellReference(lastRow, lastColumn, RowAbsolute: true, ColumnAbsolute: true, sheet.Name));
    }

    // ------------------------------------------------------------------ the mode table

    [TestMethod]
    public void ModeTable_EvaluatesAsSection6121States()
    {
        // Rows: Recalculate, CellCalculate, ChartRefresh, SaveRefresh, DataEdit, CellEdit, FirstRead. Columns: Manual, OnRefresh, OnEdit.
        bool[,] expected =
        {
            { true, true, true },
            { true, true, true },
            { false, true, true },
            { false, true, true },
            { false, true, true },
            { false, false, true },
            { false, true, true },
        };
        CalculationTrigger[] triggers =
        [
            CalculationTrigger.Recalculate, CalculationTrigger.CellCalculate, CalculationTrigger.ChartRefresh, CalculationTrigger.SaveRefresh,
            CalculationTrigger.DataEdit, CalculationTrigger.CellEdit, CalculationTrigger.FirstRead,
        ];

        for (int t = 0; t < triggers.Length; t++)
        {
            for (int m = 0; m < s_modes.Length; m++)
            {
                Assert.AreEqual(expected[t, m], CalculationModes.Evaluates(s_modes[m], triggers[t]), s_modes[m] + " at " + triggers[t]);
            }
        }

        Assert.IsTrue(CalculationModes.ReadsUncachedFormulaAsEmpty(CalculationMode.Manual));
        Assert.IsFalse(CalculationModes.ReadsUncachedFormulaAsEmpty(CalculationMode.OnRefresh));
        Assert.IsFalse(CalculationModes.ReadsUncachedFormulaAsEmpty(CalculationMode.OnEdit));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CalculationModes.Evaluates((CalculationMode)7, CalculationTrigger.Recalculate));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CalculationModes.Evaluates(CalculationMode.Manual, (CalculationTrigger)99));
    }

    [TestMethod]
    public void RefreshTriggers_RunTheCalculatorOnlyWhenTheModeSaysSo()
    {
        foreach (CalculationMode mode in s_modes)
        {
            ChartWorkbook book = NewBook(mode);
            var calculator = new RecordingCalculator();
            book.Calculation.Calculator = calculator;

            bool ran = book.Calculation.RecalculateFor(CalculationTrigger.ChartRefresh);
            Assert.AreEqual(mode != CalculationMode.Manual, ran, mode.ToString());
            Assert.AreEqual(ran ? "Recalculate:ChartRefresh" : string.Empty, calculator.Log, mode.ToString());
            Assert.IsTrue(book.Calculation.RecalculateFor(CalculationTrigger.Recalculate), "An explicit recalculation runs in " + mode);
        }

        ChartWorkbook noCalculator = NewBook(CalculationMode.OnEdit);
        noCalculator.Calculation.Calculator = null;
        Assert.IsFalse(noCalculator.Calculation.RecalculateFor(CalculationTrigger.ChartRefresh), "Nothing runs before a calculator is registered.");
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => noCalculator.Calculation.RecalculateFor(CalculationTrigger.FirstRead));
    }

    // ------------------------------------------------------------------ edits in each mode

    [TestMethod]
    public void CellEdit_RecalculatesIncrementallyOnlyInOnEdit()
    {
        foreach (CalculationMode mode in s_modes)
        {
            ChartWorkbook book = NewBook(mode);
            var calculator = new RecordingCalculator();
            book.Calculation.Calculator = calculator;
            Cell a1 = book.GetCell("A1");

            a1.SetValue(5d);
            book.GetCell("B1").SetFormula("A1*2");
            a1.SetNumberFormat("0.00");

            string expected = mode == CalculationMode.OnEdit ? "Recalculate:CellEdit Recalculate:CellEdit" : string.Empty;
            Assert.AreEqual(expected, calculator.Log, mode + ": a value and a formula edit each recalculate; a number format does not.");
        }
    }

    [TestMethod]
    public void CellEdit_InsideACalculator_NeitherNestsNorMarksDirty()
    {
        ChartWorkbook book = NewBook(CalculationMode.OnEdit);
        Formula(book, "B1", "A1*2");
        Settle(book);
        var calculator = new RecordingCalculator { OnRecalculate = () => book.GetCell("A1").SetValue(9d) };
        book.Calculation.Calculator = calculator;

        book.GetCell("C1").SetValue(1d);

        Assert.AreEqual("Recalculate:CellEdit", calculator.Log, "The edit the calculator made runs no calculator inside it.");
        Assert.AreEqual(string.Empty, Dirty(book), "Values a calculator commits mark nothing dirty.");
        Assert.IsFalse(book.Calculation.Dirty.IsSuspended);
        Assert.IsFalse(book.Calculation.IsCalculating);
    }

    // ------------------------------------------------------------------ first read

    [TestMethod]
    public void FirstRead_EvaluatesAFormulaWithoutCachedValue_ExceptInManual()
    {
        foreach (CalculationMode mode in s_modes)
        {
            ChartWorkbook book = NewBook(mode);
            book.Calculation.Calculator = null;
            Formula(book, "B1", "A1+1");
            var calculator = new RecordingCalculator { Result = CellValue.FromNumber(42) };
            book.Calculation.Calculator = calculator;
            Cell b1 = book.GetCell("B1");

            CellValue first = b1.Value;
            CellValue second = b1.Value;

            if (mode == CalculationMode.Manual)
            {
                Assert.IsTrue(first.IsEmpty, "Manual reads a formula without a cached value as empty.");
                Assert.AreEqual(string.Empty, calculator.Log);
            }
            else
            {
                Assert.AreEqual(CellValue.FromNumber(42), first, mode.ToString());
                Assert.AreEqual(CellValue.FromNumber(42), second, "The value was committed.");
                Assert.AreEqual("Calculate:Sheet1!B1", calculator.Log, mode + ": evaluated once, on the first read.");
            }
        }
    }

    [TestMethod]
    public void FirstRead_LeavesCachedValuesConstantsAndDataTablesAlone()
    {
        ChartWorkbook book = NewBook(CalculationMode.OnRefresh);
        Worksheet sheet = book.Worksheets[0];
        sheet.Store.Put(0, 0, new CellRecord { Formula = "1+1", Value = CellValue.FromNumber(2) });
        sheet.Store.Put(1, 0, new CellRecord { Value = CellValue.FromText("x") });
        sheet.Store.Put(2, 0, new CellRecord { Formula = "TABLE(,B1)", FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.DataTable } });
        sheet.Store.Put(3, 0, new CellRecord { FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Shared, SharedIndex = 0 } });
        var calculator = new RecordingCalculator { Result = CellValue.FromNumber(1) };
        book.Calculation.Calculator = calculator;

        Assert.AreEqual(CellValue.FromNumber(2), book.GetCell("A1").Value);
        Assert.AreEqual(CellValue.FromText("x"), book.GetCell("A2").Value);
        Assert.IsTrue(book.GetCell("A3").Value.IsEmpty, "A data-table formula is a constant.");
        Assert.IsTrue(book.GetCell("A9").Value.IsEmpty, "A cell that was never set.");
        Assert.AreEqual(string.Empty, calculator.Log);

        Assert.AreEqual(CellValue.FromNumber(1), book.GetCell("A4").Value, "A member of a shared group is a formula cell.");
        Assert.AreEqual("Calculate:Sheet1!A4", calculator.Log);
    }

    [TestMethod]
    public void FirstRead_WithoutACalculator_ReadsAsEmpty()
    {
        ChartWorkbook book = NewBook(CalculationMode.OnEdit);
        book.Calculation.Calculator = null;
        Formula(book, "B1", "A1+1");
        Assert.IsTrue(book.GetCell("B1").Value.IsEmpty);
    }

    // ------------------------------------------------------------------ dirty marks after edits

    [TestMethod]
    public void ValueEdit_MarksTheCellChangedAndEveryTransitiveDependantDirty()
    {
        ChartWorkbook book = NewBook(CalculationMode.OnRefresh, "Sheet1", "Sheet2");
        Formula(book, "Sheet1!B1", "A1*2");
        Formula(book, "Sheet1!C1", "B1+1");
        Formula(book, "Sheet1!D1", "5*5");
        Formula(book, "Sheet1!E1", "SUM(A:A)");
        Formula(book, "Sheet2!A1", "Sheet1!C1");
        Formula(book, "Sheet2!A2", "Sheet1!A2");
        Settle(book);

        book.GetCell("Sheet1!A1").SetValue(3d);

        Assert.AreEqual("Sheet1!B1 Sheet1!C1 Sheet1!E1 Sheet2!A1", Dirty(book));
        Assert.IsTrue(book.Calculation.Dirty.IsChanged(book.Worksheets[0], 0, 0));
        Assert.IsFalse(book.Calculation.Dirty.IsChanged(book.Worksheets[0], 0, 1), "A dependant is dirty, not changed.");
        Assert.IsTrue(book.Calculation.Dirty.IsDirty(book.Worksheets[1], 0, 0));
        Assert.IsFalse(book.Calculation.Dirty.IsDirty(book.Worksheets[0], 0, 3));
        Assert.IsFalse(book.Calculation.Dirty.IsDirty(book.Worksheets[0], 0, 0), "A constant is never dirty.");
    }

    [TestMethod]
    public void FormulaEdit_MarksTheCellItselfAndItsDependantsDirty()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "B1", "A1*2");
        Formula(book, "C1", "B1+1");
        Formula(book, "D1", "7");
        Settle(book);

        Formula(book, "B1", "A2*3");
        Assert.AreEqual("Sheet1!B1 Sheet1!C1", Dirty(book));

        book.Calculation.Dirty.ClearAll();
        book.GetCell("B1").SetValue(1d);
        Assert.AreEqual("Sheet1!C1", Dirty(book), "A formula replaced by a value is no longer a node, but its dependants are dirty.");

        book.Calculation.Dirty.ClearAll();
        Formula(book, "B1", "A3");
        Assert.AreEqual("Sheet1!B1 Sheet1!C1", Dirty(book), "The cell holds a formula again.");
    }

    [TestMethod]
    public void NumberFormatEdit_MarksNothing()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "B1", "A1*2");
        Settle(book);

        book.GetCell("A1").SetNumberFormat("0.00");
        book.GetCell("B1").SetNumberFormat("0%");

        Assert.AreEqual(string.Empty, Dirty(book));
        Assert.IsFalse(book.Calculation.Dirty.IsChanged(book.Worksheets[0], 0, 0));
    }

    [TestMethod]
    public void Walk_DiamondAndLongChain_VisitEachNodeOnce()
    {
        ChartWorkbook book = NewBook();

        // A diamond: B1 and C1 read A1, D1 reads both, E1 reads D1.
        Formula(book, "B1", "A1");
        Formula(book, "C1", "A1*2");
        Formula(book, "D1", "B1+C1");
        Formula(book, "E1", "D1");

        // A chain of 10,000 cells, each reading the one above: the walk keeps a queue, not the call stack.
        const int Chain = 10_000;
        Worksheet sheet = book.Worksheets[0];
        for (int row = 1; row < Chain; row++)
        {
            sheet[row, 6].SetFormula("G" + row.ToString(System.Globalization.CultureInfo.InvariantCulture) + "+1");
        }

        Settle(book);
        book.GetCell("A1").SetValue(1d);
        book.GetCell("G1").SetValue(1d);

        DependencyNode[] dirty = book.Calculation.Dirty.GetDirtyNodes();
        Assert.AreEqual(4 + (Chain - 1), dirty.Length);
        Assert.AreEqual(dirty.Length, dirty.Distinct().Count(), "Each node is dirty once.");
        Assert.AreEqual("Sheet1!B1 Sheet1!C1 Sheet1!D1 Sheet1!E1 Sheet1!G2", string.Join(" ", dirty.Take(5).Select(node => node.ToString())));
        Assert.AreEqual("Sheet1!G10000", dirty[^1].ToString());
    }

    [TestMethod]
    public void ClearWorksheet_MarksTheFormulasThatReadItDirty()
    {
        ChartWorkbook book = NewBook(CalculationMode.OnRefresh, "Sheet1", "Sheet2");
        Formula(book, "Sheet1!B1", "A1");
        Formula(book, "Sheet2!A1", "Sheet1!C5");
        Formula(book, "Sheet2!A2", "A1+1");
        Formula(book, "Sheet2!A3", "1");
        Settle(book);
        Formula(book, "Sheet1!B2", "B1");

        book.Clear(0);

        Assert.AreEqual("Sheet2!A1 Sheet2!A2", Dirty(book), "The formulas of the cleared worksheet are gone; those that read it are dirty.");
    }

    [TestMethod]
    public void TableResize_MarksTheFormulasThatUseTheTableDirty()
    {
        ChartWorkbook book = NewBook();
        Worksheet sheet = book.Worksheets[0];
        var table = new SpreadsheetTable("Sales", "Sales", Area(sheet, 0, 0, 3, 1), 1, 0, ["Region", "Amount"]);
        sheet.AddTable(table);
        Formula(book, "D1", "SUM(Sales[Amount])");
        Formula(book, "E1", "D1/2");
        Formula(book, "F1", "SUM(B2:B4)");
        Settle(book);

        var grown = new SpreadsheetTable("Sales", "Sales", Area(sheet, 0, 0, 5, 1), 1, 0, ["Region", "Amount"]);
        sheet.ReplaceTable(table, grown);
        book.Calculation.Dirty.MarkTableChanged(grown);

        Assert.AreEqual("Sheet1!D1 Sheet1!E1", Dirty(book), "F1 reads the old range by address, not through the table.");
        Assert.AreEqual("Sheet1!D1", string.Join(" ", book.Calculation.Graph.GetCellDependants(sheet, 5, 1).Select(node => node.ToString())), "The graph follows the new range.");
    }

    [TestMethod]
    public void SheetRename_MarksTheFormulasThatReferToTheWorksheetDirty()
    {
        ChartWorkbook book = NewBook(CalculationMode.OnRefresh, "Sheet1", "Sheet2");
        Formula(book, "Sheet1!A1", "Sheet2!B1*2");
        Formula(book, "Sheet1!A2", "Data!B1");
        Formula(book, "Sheet1!A3", "7*2");
        Formula(book, "Sheet1!A4", "A2+1");
        Formula(book, "Sheet1!A5", "B1");
        Settle(book);

        book.Worksheets[1].Name = "Data";

        // A1 was rewritten to Data!B1; A2 named no worksheet before and now names the renamed one; A4 reads A2.
        Assert.AreEqual("Data!B1*2", book.GetCell("Sheet1!A1").Formula);
        Assert.AreEqual("Sheet1!A1 Sheet1!A2 Sheet1!A4", Dirty(book));
    }

    [TestMethod]
    public void NewWorksheet_MarksTheFormulasThatNowResolveToItDirty()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "A1", "New!A1+1");
        Formula(book, "A2", "A1");
        Formula(book, "A3", "B1");
        Settle(book);

        _ = book.AddWorksheet("New");

        Assert.AreEqual("Sheet1!A1 Sheet1!A2", Dirty(book));
    }

    [TestMethod]
    public void DefinedNameChange_MarksTheFormulasThatLookItUpDirty()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "B1", "Rate*2");
        Formula(book, "C1", "B1+1");
        Formula(book, "D1", "A1*3");
        Settle(book);

        DefinedName rate = book.AddDefinedName("Rate", "Sheet1!$A$1");
        Assert.AreEqual("Sheet1!B1 Sheet1!C1 Rate", Dirty(book), "The new name and the formulas that look up its text.");
        Assert.IsTrue(book.Calculation.Dirty.IsDirty(rate));

        book.Calculation.Dirty.ClearAll();
        book.GetCell("A1").SetValue(2d);
        Assert.AreEqual("Sheet1!B1 Sheet1!C1 Sheet1!D1 Rate", Dirty(book), "A1 reaches B1 through the name's node.");

        book.Calculation.Dirty.ClearAll();
        book.RemoveDefinedName(rate);
        Assert.AreEqual("Sheet1!B1 Sheet1!C1", Dirty(book));
        Assert.IsFalse(book.Calculation.Dirty.IsDirty(rate));
    }

    [TestMethod]
    public void StructuralEdit_MarksTheWorksheetsFormulasAndTheirReadersDirty()
    {
        ChartWorkbook book = NewBook(CalculationMode.OnRefresh, "Sheet1", "Sheet2");
        Formula(book, "Sheet1!A1", "SUM(B1:B10)");
        Formula(book, "Sheet1!C20", "Sheet2!A9");
        Formula(book, "Sheet2!B1", "Sheet1!B3");
        Formula(book, "Sheet2!B2", "SUM(Sheet1!D:D)");
        Formula(book, "Sheet2!B3", "SUM(Sheet1!E1:E1)");
        Formula(book, "Sheet2!B4", "B3+1");
        Settle(book);
        book.GetCell("Sheet1!B5").SetValue(4d);
        book.Calculation.Dirty.ClearAll();
        book.GetCell("Sheet1!B5").SetValue(5d);

        book.Worksheets[0].DeleteRows(1, 1);

        // Every formula of Sheet1 (moved: C20 is C19); Sheet2!B1 was rewritten to Sheet1!B2; Sheet2!B2 reads a column whose cells moved up.
        // Sheet2!B3 reads row 1 only, above the edit, and B4 reads B3.
        Assert.AreEqual("Sheet1!A1 Sheet1!C19 Sheet2!B1 Sheet2!B2", Dirty(book));
        Assert.IsTrue(book.Calculation.Dirty.IsChanged(book.Worksheets[0], 3, 1), "The changed cell B5 moved to B4.");
        Assert.IsFalse(book.Calculation.Dirty.IsChanged(book.Worksheets[0], 4, 1));
    }

    [TestMethod]
    public void MarkAllAndClear_FullRecalculationAndCellCalculate()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "B1", "A1");
        Formula(book, "C1", "B1");
        Formula(book, "D1", "C1");
        _ = book.AddDefinedName("Total", "SUM(Sheet1!$B$1:$C$1)");
        Settle(book);
        DirtyTracker dirty = book.Calculation.Dirty;

        dirty.MarkAllDirty();
        Assert.AreEqual("Sheet1!B1 Sheet1!C1 Sheet1!D1 Total", Dirty(book));
        Assert.AreEqual(4, dirty.DirtyCount);

        dirty.ClearAll();
        Assert.IsTrue(book.Calculation.Graph.TryGetCellNode(book.Worksheets[0], 0, 1, out DependencyNode? b1));
        dirty.MarkDependantsDirty(b1);
        Assert.AreEqual("Sheet1!C1 Sheet1!D1 Total", Dirty(book), "Cell.Calculate marks the dependants, not the cell it committed.");

        Assert.IsTrue(book.Calculation.Graph.TryGetCellNode(book.Worksheets[0], 0, 2, out DependencyNode? c1));
        dirty.ClearDirty(c1);
        Assert.IsFalse(dirty.IsDirty(c1));
        Assert.AreEqual("Sheet1!D1 Total", Dirty(book));
    }

    [TestMethod]
    public void Suspended_CellEditsMarkNothing()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "B1", "A1");
        Settle(book);
        DirtyTracker dirty = book.Calculation.Dirty;

        dirty.Suspend();
        book.GetCell("A1").SetValue(1d);
        dirty.Resume();
        Assert.AreEqual(string.Empty, Dirty(book));

        book.GetCell("A1").SetValue(2d);
        Assert.AreEqual("Sheet1!B1", Dirty(book));
    }

    private sealed class RecordingCalculator : IWorkbookCalculator
    {
        private readonly List<string> _log = [];

        internal CellValue Result { get; init; } = CellValue.FromNumber(0);

        internal Action? OnRecalculate { get; init; }

        internal string Log => string.Join(" ", _log);

        public void Recalculate(CalculationTrigger trigger)
        {
            _log.Add("Recalculate:" + trigger);
            OnRecalculate?.Invoke();
        }

        public CellValue Calculate(Worksheet sheet, int row, int column)
        {
            _log.Add("Calculate:" + sheet.Name + "!" + (char)('A' + column) + (row + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            sheet.Store.SetValue(row, column, Result);
            return Result;
        }
    }
}
