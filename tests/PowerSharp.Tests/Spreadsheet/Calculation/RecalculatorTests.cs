// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Progress;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Calculation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Calculation;

/// <summary>
/// Tests of the recalculation algorithm (T16.22.03, spec 16 FR-CHM-320, FR-CHM-325, FR-CHM-326, section 6.12.4): dependency order, incremental and
/// full recalculation giving the same values, a 100,000-cell chain, cancellation and exceptions leaving every value unchanged, edits that recalculate
/// their dependants through the calculation service, and deterministic results. Expected values are worked out by hand from the formulas.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-320")]
[Requirement("FR-CHM-325")]
[Requirement("FR-CHM-326")]
public sealed class RecalculatorTests
{
    private static ChartWorkbook NewBook(CalculationMode mode = CalculationMode.OnRefresh, bool throwOnCycle = true, params string[] sheets)
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default with { Calculation = mode, ThrowOnCircularReference = throwOnCycle });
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

    // The stored value, read without the first-read evaluation.
    private static CellValue Stored(ChartWorkbook book, string cell)
    {
        Cell at = book.GetCell(cell);
        return at.Worksheet.Store.TryGet(at.Row, at.Column, out CellRecord record) ? record.Value : default;
    }

    private static string Joined(IEnumerable<string> items)
    {
        return string.Join(' ', items);
    }

    private static CellValue Number(double value)
    {
        return CellValue.FromNumber(value);
    }

    // ------------------------------------------------------------------ ordering

    [TestMethod]
    public void Recalculate_EvaluatesInDependencyOrder_WhateverTheCellOrder()
    {
        // The formulas are set, and sort, against their dependencies: each reads a cell that sorts after it, across worksheets.
        ChartWorkbook book = NewBook(CalculationMode.Manual, true, "Sheet1", "Sheet2");
        book.GetCell("Sheet2!Z99").SetValue(4d);
        Formula(book, "Sheet1!A1", "Sheet1!B1+Sheet2!A1");   // 9 + 8 = 17
        Formula(book, "Sheet1!B1", "Sheet2!A1+1");           // 8 + 1 = 9
        Formula(book, "Sheet2!A1", "Sheet2!B1*2");           // 4 * 2 = 8
        Formula(book, "Sheet2!B1", "Total");                 // 4
        _ = book.AddDefinedName("Total", "Sheet2!$Z$99");

        RecalculationResult result = book.Recalculate();

        Assert.AreEqual(Number(17), Stored(book, "Sheet1!A1"));
        Assert.AreEqual(Number(9), Stored(book, "Sheet1!B1"));
        Assert.AreEqual(Number(8), Stored(book, "Sheet2!A1"));
        Assert.AreEqual(Number(4), Stored(book, "Sheet2!B1"));
        Assert.AreEqual(4, result.EvaluatedCells);
        Assert.AreEqual(4, result.ChangedCells);
        Assert.AreEqual("Sheet1!A1 Sheet1!B1 Sheet2!A1 Sheet2!B1", Joined(result.ChangedCellReferences), "Sheet, row and column order.");
        Assert.IsFalse(result.ChangedCellReferencesTruncated);
        Assert.IsEmpty(result.Cycles);
        Assert.IsEmpty(result.UnsupportedFunctions);
    }

    [TestMethod]
    public void Recalculate_AfterAFormulaChanged_EvaluatesTheNewOne()
    {
        ChartWorkbook book = NewBook(CalculationMode.Manual);
        book.GetCell("A1").SetValue(3d);
        Formula(book, "B1", "A1*2");
        _ = book.Recalculate();
        Assert.AreEqual(Number(6), Stored(book, "B1"));

        Formula(book, "B1", "(A1+1)^2");
        _ = book.Recalculate();
        Assert.AreEqual(Number(16), Stored(book, "B1"));
        _ = book.Recalculate(new RecalculationOptions { Full = true });
        Assert.AreEqual(Number(16), Stored(book, "B1"));
    }

    [TestMethod]
    public void Recalculate_Incremental_EvaluatesOnlyDirtyCellsAndTheirDependants()
    {
        ChartWorkbook book = NewBook(CalculationMode.Manual);
        book.GetCell("A1").SetValue(1d);
        book.GetCell("A2").SetValue(10d);
        Formula(book, "B1", "A1*2");
        Formula(book, "C1", "B1+1");
        Formula(book, "B2", "A2*3");
        _ = book.Recalculate();

        book.GetCell("A1").SetValue(5d);
        RecalculationResult result = book.Recalculate();

        Assert.AreEqual(2, result.EvaluatedCells, "B1 and C1; B2 reads nothing that changed.");
        Assert.AreEqual("Sheet1!B1 Sheet1!C1", Joined(result.ChangedCellReferences));
        Assert.AreEqual(Number(10), Stored(book, "B1"));
        Assert.AreEqual(Number(11), Stored(book, "C1"));
        Assert.AreEqual(Number(30), Stored(book, "B2"));
        Assert.AreEqual(0, book.Calculation.Dirty.DirtyCount, "Nothing is dirty after a completed recalculation.");
    }

    [TestMethod]
    public void Recalculate_IncrementalAndFull_GiveIdenticalValues()
    {
        string[] cells = ["B1", "B2", "B3", "C1", "C2", "D1", "E1"];
        ChartWorkbook incremental = BuildModel();
        _ = incremental.Recalculate();
        incremental.GetCell("A2").SetValue(-4d);
        incremental.GetCell("A3").SetValue("7");
        _ = incremental.Recalculate();

        ChartWorkbook full = BuildModel();
        full.GetCell("A2").SetValue(-4d);
        full.GetCell("A3").SetValue("7");
        RecalculationResult fullResult = full.Recalculate(new RecalculationOptions { Full = true });

        foreach (string cell in cells)
        {
            Assert.AreEqual(Stored(full, cell), Stored(incremental, cell), cell);
        }

        // A1=2, A2=-4, A3="7": B1=4, B2=-8, B3=14, C1=SUM(B1:B3)=10, C2=IF(C1>5,"big","small")="big", D1=C1/(A2+4) is #DIV/0!, E1=IFERROR(D1,0)=0.
        Assert.AreEqual(Number(10), Stored(full, "C1"));
        Assert.AreEqual(CellValue.FromText("big"), Stored(full, "C2"));
        Assert.AreEqual(CellValue.FromError(CellError.Div0), Stored(full, "D1"));
        Assert.AreEqual(Number(0), Stored(full, "E1"));
        Assert.AreEqual(7, fullResult.EvaluatedCells);
        Assert.AreEqual(1, fullResult.ErrorCells);

        // A full recalculation after an incremental one changes nothing.
        RecalculationResult again = incremental.Recalculate(new RecalculationOptions { Full = true });
        Assert.AreEqual(7, again.EvaluatedCells);
        Assert.AreEqual(0, again.ChangedCells);

        static ChartWorkbook BuildModel()
        {
            ChartWorkbook book = NewBook(CalculationMode.Manual);
            book.GetCell("A1").SetValue(2d);
            book.GetCell("A2").SetValue(3d);
            book.GetCell("A3").SetValue(1d);
            Formula(book, "B1", "A1*2");
            Formula(book, "B2", "A2*2");
            Formula(book, "B3", "A3*2");
            Formula(book, "C1", "SUM(B1:B3)");
            Formula(book, "C2", "IF(C1>5,\"big\",\"small\")");
            Formula(book, "D1", "C1/(A2+4)");
            Formula(book, "E1", "IFERROR(D1,0)");
            return book;
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Recalculate_LongChain_DoesNotOverflowTheStack()
    {
        const int Length = 100_000;
        ChartWorkbook book = NewBook(CalculationMode.Manual);
        Worksheet sheet = book.Worksheets[0];
        book.GetCell("A1").SetValue(1d);
        for (int row = 1; row < Length; row++)
        {
            // A(n+1) = A(n) + 1, written bottom-up so that no formula is set after the cells it reads.
            sheet[Length - row, 0].SetFormula("A" + (Length - row).ToString(System.Globalization.CultureInfo.InvariantCulture) + "+1");
        }

        RecalculationResult result = book.Recalculate();

        Assert.AreEqual(Length - 1, result.EvaluatedCells);
        Assert.AreEqual(Number(Length), sheet[Length - 1, 0].Value);
        Assert.AreEqual(Number(50_000), sheet[49_999, 0].Value);
        Assert.HasCount(1_000, result.ChangedCellReferences);
        Assert.IsTrue(result.ChangedCellReferencesTruncated);
        Assert.AreEqual("Sheet1!A2", result.ChangedCellReferences[0]);
        Assert.AreEqual("Sheet1!A1001", result.ChangedCellReferences[^1]);

        // An edit at the head of the chain goes all the way through incrementally.
        book.GetCell("A1").SetValue(-1d);
        _ = book.Recalculate();
        Assert.AreEqual(Number(Length - 2), sheet[Length - 1, 0].Value);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void CellCalculate_LongChainWithoutCachedValues_EvaluatesIteratively()
    {
        const int Length = 100_000;
        ChartWorkbook book = NewBook(CalculationMode.OnRefresh);
        Worksheet sheet = book.Worksheets[0];
        book.GetCell("A1").SetValue(0.5);
        for (int row = 1; row < Length; row++)
        {
            sheet[row, 0].SetFormula("A" + row.ToString(System.Globalization.CultureInfo.InvariantCulture) + "+1");
        }

        // The first read of the last cell evaluates the whole chain of cells without cached values.
        Assert.AreEqual(Number(Length - 0.5), sheet[Length - 1, 0].Value);
        Assert.AreEqual(Number(1.5), Stored(book, "A2"));
    }

    // ------------------------------------------------------------------ commit only on completion

    [TestMethod]
    public void Recalculate_Cancelled_LeavesEveryValueUnchanged()
    {
        const int Length = 3_000;
        ChartWorkbook book = NewBook(CalculationMode.Manual);
        Worksheet sheet = book.Worksheets[0];
        sheet[0, 0].SetValue(1d);
        for (int row = 1; row < Length; row++)
        {
            sheet[row, 0].SetFormula("A" + row.ToString(System.Globalization.CultureInfo.InvariantCulture) + "*1+1");
        }

        _ = book.Recalculate();
        sheet[0, 0].SetValue(100d);
        using var cancellation = new CancellationTokenSource();
        var reports = new List<ProgressInfo>();
        var progress = new SynchronousProgress(info =>
        {
            // Cancelled at the first report after the start; the next check, 1,024 evaluations later, stops the run.
            reports.Add(info);
            if (info.Completed > 0)
            {
                cancellation.Cancel();
            }
        });

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => book.Recalculate(new RecalculationOptions { Progress = progress }, cancellation.Token));

        for (int row = 1; row < Length; row++)
        {
            Assert.AreEqual(Number(row + 1), sheet[row, 0].Value, "Row " + row);
        }

        Assert.HasCount(2, reports, "The start and the report after 1,024 evaluations; the check after 2,048 throws.");
        Assert.AreEqual(1_024, reports[1].Completed);

        // The marks survive, so the next recalculation does the work.
        RecalculationResult result = book.Recalculate();
        Assert.AreEqual(Length - 1, result.EvaluatedCells);
        Assert.AreEqual(Number(100 + Length - 1), sheet[Length - 1, 0].Value);
    }

    [TestMethod]
    public void Recalculate_CancelledBeforeTheStart_ThrowsAndChangesNothing()
    {
        ChartWorkbook book = NewBook(CalculationMode.Manual);
        Formula(book, "A1", "1+1");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => book.Recalculate(ct: cancellation.Token));
        Assert.IsTrue(Stored(book, "A1").IsEmpty);
    }

    [TestMethod]
    public void Recalculate_CircularReference_ThrowsBeforeAnyValueIsWritten()
    {
        ChartWorkbook book = NewBook(CalculationMode.Manual);
        Formula(book, "A1", "1+1");                   // sorts first and evaluates first, but nothing may be written
        Formula(book, "C3", "D4+1");
        Formula(book, "D4", "C3*2");

        FormulaCircularReferenceException exception = Assert.ThrowsExactly<FormulaCircularReferenceException>(() => book.Recalculate());

        Assert.AreEqual("Sheet1!C3 Sheet1!D4", Joined(exception.Cycle));
        Assert.IsTrue(Stored(book, "A1").IsEmpty, "Nothing was committed.");
        Assert.IsTrue(Stored(book, "C3").IsEmpty);
    }

    [TestMethod]
    public void Recalculate_CircularReferenceNotThrown_KeepsCachedValuesAndEvaluatesTheRest()
    {
        ChartWorkbook book = NewBook(CalculationMode.Manual, throwOnCycle: false);
        book.GetCell("C3").SetValue(5d);
        Formula(book, "C3", "D4+1");                  // cached 5
        Formula(book, "D4", "C3*2");                  // no cached value: 0
        Formula(book, "E5", "C3+D4");                 // reads the fixed values: 5 + 0
        Formula(book, "F6", "F6+1");                  // refers to itself

        RecalculationResult result = book.Recalculate();

        Assert.AreEqual(Number(5), Stored(book, "C3"));
        Assert.AreEqual(Number(0), Stored(book, "D4"));
        Assert.AreEqual(Number(5), Stored(book, "E5"));
        Assert.AreEqual(Number(0), Stored(book, "F6"));
        Assert.HasCount(2, result.Cycles);
        Assert.AreEqual("Sheet1!C3 Sheet1!D4", Joined(result.Cycles[0].Cells));
        Assert.AreEqual("Sheet1!F6", Joined(result.Cycles[1].Cells));
        Assert.AreEqual(1, result.EvaluatedCells, "Only E5 is evaluated; the cells of the cycles keep their values.");
    }

    // ------------------------------------------------------------------ the calculation service

    [TestMethod]
    public void OnEdit_ValueEdit_RecalculatesItsDependants()
    {
        ChartWorkbook book = NewBook(CalculationMode.OnEdit);
        book.GetCell("A1").SetValue(2d);
        Formula(book, "B1", "A1*10");
        Formula(book, "C1", "B1+A1");
        Assert.AreEqual(Number(22), Stored(book, "C1"), "Each formula edit evaluated.");

        book.GetCell("A1").SetValue(3d);

        Assert.AreEqual(Number(30), Stored(book, "B1"));
        Assert.AreEqual(Number(33), Stored(book, "C1"));
        Assert.AreEqual(0, book.Calculation.Dirty.DirtyCount);
    }

    [TestMethod]
    public void DataEdit_RecalculatesItsDependants_ExceptInManual()
    {
        foreach (CalculationMode mode in new[] { CalculationMode.Manual, CalculationMode.OnRefresh })
        {
            ChartWorkbook book = NewBook(mode);
            book.GetCell("A1").SetValue(2d);
            Formula(book, "B1", "A1*10");
            _ = book.Recalculate();

            // What the data API of a chart does (T16.17.01): edit the cells, then ask the calculation service before rewriting caches.
            book.GetCell("A1").SetValue(4d);
            bool ran = book.Calculation.RecalculateFor(CalculationTrigger.DataEdit);

            Assert.AreEqual(mode != CalculationMode.Manual, ran, mode.ToString());
            Assert.AreEqual(Number(mode == CalculationMode.Manual ? 20 : 40), Stored(book, "B1"), mode.ToString());
        }
    }

    [TestMethod]
    public void FirstRead_EvaluatesExceptInManual()
    {
        ChartWorkbook onRefresh = NewBook(CalculationMode.OnRefresh);
        onRefresh.GetCell("A1").SetValue(6d);
        Formula(onRefresh, "B1", "A1/4");
        Assert.AreEqual(Number(1.5), onRefresh.GetCell("B1").Value);
        Assert.AreEqual(Number(1.5), Stored(onRefresh, "B1"), "The value is committed.");

        ChartWorkbook manual = NewBook(CalculationMode.Manual);
        manual.GetCell("A1").SetValue(6d);
        Formula(manual, "B1", "A1/4");
        Assert.IsTrue(manual.GetCell("B1").Value.IsEmpty);
        Assert.AreEqual(Number(1.5), manual.GetCell("B1").Calculate(), "Calculate evaluates in every mode.");
        Assert.AreEqual(Number(1.5), manual.GetCell("B1").Value);
    }

    [TestMethod]
    public void CellCalculate_EvaluatesTheCellAndItsDirtyPrecedentsOnly()
    {
        ChartWorkbook book = NewBook(CalculationMode.Manual);
        book.GetCell("A1").SetValue(1d);
        Formula(book, "B1", "A1+1");
        Formula(book, "C1", "B1+1");
        Formula(book, "D1", "C1+1");
        Formula(book, "Z9", "100");
        _ = book.Recalculate();
        book.GetCell("A1").SetValue(10d);
        Formula(book, "Z9", "200");

        Assert.AreEqual(Number(12), book.GetCell("C1").Calculate());

        Assert.AreEqual(Number(11), Stored(book, "B1"));
        Assert.AreEqual(Number(4), Stored(book, "D1"), "A dependant is not evaluated ...");
        Assert.IsTrue(book.Calculation.Dirty.IsDirty(book.Worksheets[0], 0, 3), "... and stays dirty.");
        Assert.AreEqual(Number(100), Stored(book, "Z9"), "An unrelated dirty cell is left alone.");
        Assert.IsFalse(book.Calculation.Dirty.IsDirty(book.Worksheets[0], 0, 1));
        Assert.AreEqual(Number(10), book.GetCell("A1").Calculate(), "A constant returns its value.");
    }

    [TestMethod]
    public void UnsupportedFunction_KeepsTheCachedValueAndIsListed()
    {
        ChartWorkbook book = NewBook(CalculationMode.Manual);
        book.GetCell("A1").SetValue(7d);
        Formula(book, "A1", "WEBSERVICE(\"http://example.invalid\")");
        Formula(book, "B1", "A1+1");
        Formula(book, "C1", "_xlfn.STOCKHISTORY(\"X\",1)");

        RecalculationResult result = book.Recalculate();

        Assert.AreEqual(Number(7), Stored(book, "A1"), "The cached value is kept.");
        Assert.AreEqual(Number(8), Stored(book, "B1"));
        Assert.AreEqual(CellValue.FromError(CellError.Name), Stored(book, "C1"), "Without a cached value the call is #NAME?.");
        Assert.AreEqual("STOCKHISTORY WEBSERVICE", Joined(result.UnsupportedFunctions));
    }

    [TestMethod]
    public void VolatileCells_KeepTheirCachedValuesUnlessIncluded()
    {
        ChartWorkbook book = NewBook(CalculationMode.Manual);
        book.GetCell("A1").SetValue(5d);
        Formula(book, "A1", "TODAY()");               // cached 5
        book.GetCell("B1").SetValue(6d);
        Formula(book, "B1", "A1+1");                  // depends on a volatile cell: cached 6
        Formula(book, "C1", "2*3");

        RecalculationResult kept = book.Recalculate(new RecalculationOptions { Full = true });
        Assert.AreEqual(Number(5), Stored(book, "A1"));
        Assert.AreEqual(Number(6), Stored(book, "B1"));
        Assert.AreEqual(Number(6), Stored(book, "C1"));
        Assert.AreEqual(1, kept.EvaluatedCells);

        // 2024-01-15 is serial 45306 in the 1900 date system.
        var clock = new FixedClock(new DateTimeOffset(2024, 1, 15, 9, 30, 0, TimeSpan.Zero));
        _ = book.Recalculate(new RecalculationOptions { IncludeVolatile = true, Time = clock });
        Assert.AreEqual(Number(45306), Stored(book, "A1"));
        Assert.AreEqual(Number(45307), Stored(book, "B1"));
    }

    [TestMethod]
    public void SharedAndLegacyArrayFormulas_AreEvaluated()
    {
        ChartWorkbook book = NewBook(CalculationMode.Manual);
        Worksheet sheet = book.Worksheets[0];
        for (int row = 0; row < 3; row++)
        {
            sheet[row, 0].SetValue(row + 1d);
        }

        // B1:B3 share A1*2; D1:D3 hold the legacy array formula {=A1:A3*10}.
        sheet.Store.Put(0, 1, new CellRecord { Formula = "A1*2", FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Shared, SharedIndex = 0, Range = new GridRange(0, 1, 2, 1) } });
        sheet.Store.Put(1, 1, new CellRecord { FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Shared, SharedIndex = 0 } });
        sheet.Store.Put(2, 1, new CellRecord { FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Shared, SharedIndex = 0 } });
        sheet.Store.Put(0, 3, new CellRecord { Formula = "A1:A3*10", FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Array, Range = new GridRange(0, 3, 3, 3) } });
        Formula(book, "E1", "SUM(D1:D3)+B3");

        _ = book.Recalculate();

        Assert.AreEqual(Number(2), Stored(book, "B1"));
        Assert.AreEqual(Number(4), Stored(book, "B2"));
        Assert.AreEqual(Number(6), Stored(book, "B3"));
        Assert.AreEqual(Number(10), Stored(book, "D1"));
        Assert.AreEqual(Number(20), Stored(book, "D2"));
        Assert.AreEqual(Number(30), Stored(book, "D3"));
        Assert.AreEqual(CellValue.FromError(CellError.NA), Stored(book, "D4"), "A position outside the array is #N/A.");
        Assert.AreEqual(Number(66), Stored(book, "E1"));
    }

    // ------------------------------------------------------------------ results and progress

    [TestMethod]
    public void Result_IsIdenticalForIdenticalWorkbooks()
    {
        RecalculationResult first = Build().Recalculate(new RecalculationOptions { Full = true });
        RecalculationResult second = Build().Recalculate(new RecalculationOptions { Full = true });

        Assert.AreEqual(first.EvaluatedCells, second.EvaluatedCells);
        Assert.AreEqual(first.ChangedCells, second.ChangedCells);
        Assert.AreEqual(first.ErrorCells, second.ErrorCells);
        CollectionAssert.AreEqual(first.ChangedCellReferences.ToArray(), second.ChangedCellReferences.ToArray());
        Assert.AreEqual(first.ChangedCellReferencesTruncated, second.ChangedCellReferencesTruncated);
        Assert.HasCount(first.Cycles.Count, second.Cycles);
        for (int i = 0; i < first.Cycles.Count; i++)
        {
            CollectionAssert.AreEqual(first.Cycles[i].Cells.ToArray(), second.Cycles[i].Cells.ToArray());
        }

        CollectionAssert.AreEqual(first.UnsupportedFunctions.ToArray(), second.UnsupportedFunctions.ToArray());

        // 1,204 cells changed (1,200 ROW()*2, the two errors and the two cells of the cycle, fixed at 0): listed are the first 1,000 in sheet, row
        // and column order.
        Assert.AreEqual(1_204, first.ChangedCells);
        Assert.IsTrue(first.ChangedCellReferencesTruncated);
        Assert.HasCount(1_000, first.ChangedCellReferences);
        Assert.AreEqual("'Q1 data'!B1", first.ChangedCellReferences[0]);
        Assert.AreEqual("'Q1 data'!B1000", first.ChangedCellReferences[999]);
        Assert.AreEqual(2, first.ErrorCells, "#DIV/0! and #NAME?.");
        Assert.HasCount(1, first.Cycles);
        Assert.AreEqual("WEBSERVICE", Joined(first.UnsupportedFunctions));

        static ChartWorkbook Build()
        {
            ChartWorkbook book = NewBook(CalculationMode.Manual, false, "Q1 data", "Sheet2");
            Worksheet sheet = book.Worksheets[0];
            for (int row = 0; row < 1_200; row++)
            {
                sheet[row, 1].SetFormula("ROW()*2");
            }

            Formula(book, "Sheet2!A1", "1/0");
            Formula(book, "Sheet2!B1", "WEBSERVICE(\"x\")");
            Formula(book, "Sheet2!C1", "C2");
            Formula(book, "Sheet2!C2", "C1");
            return book;
        }
    }

    [TestMethod]
    public void Progress_StartsAtZeroEndsAtOneAndNeverDecreases()
    {
        ChartWorkbook book = NewBook(CalculationMode.Manual);
        Worksheet sheet = book.Worksheets[0];
        for (int row = 0; row < 2_500; row++)
        {
            sheet[row, 0].SetFormula("1+1");
        }

        var reports = new List<ProgressInfo>();
        _ = book.Recalculate(new RecalculationOptions { Progress = new SynchronousProgress(reports.Add) });

        Assert.HasCount(4, reports, "0, 1,024, 2,048 and the end.");
        Assert.AreEqual(0d, reports[0].Fraction);
        Assert.AreEqual(1d, reports[^1].Fraction);
        Assert.AreEqual(2_500, reports[^1].Completed);
        Assert.AreEqual(2_500L, reports[0].Total);
        Assert.IsTrue(reports.All(report => report.Unit == ProgressUnit.Items));
        for (int i = 1; i < reports.Count; i++)
        {
            Assert.IsGreaterThanOrEqualTo(reports[i - 1].Fraction, reports[i].Fraction);
        }
    }

    [TestMethod]
    public void Recalculate_InsideARecalculation_IsRefused()
    {
        ChartWorkbook book = NewBook(CalculationMode.Manual);
        Formula(book, "A1", "1+1");
        InvalidOperationException? refused = null;
        book.AddChangeListener(new CallbackListener(() =>
        {
            try
            {
                _ = book.Recalculate();
            }
            catch (InvalidOperationException exception)
            {
                refused = exception;
            }
        }));

        _ = book.Recalculate();

        Assert.IsNotNull(refused);
        Assert.AreEqual(Number(2), Stored(book, "A1"));
    }

    /// <summary>An <see cref="IProgress{T}"/> that reports on the caller's thread, unlike <see cref="Progress{T}"/>.</summary>
    private sealed class SynchronousProgress(Action<ProgressInfo> onReport) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            onReport(value);
        }
    }

    /// <summary>A clock that always gives the same instant, in UTC.</summary>
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }

    /// <summary>A change listener that runs a callback for every cell change.</summary>
    private sealed class CallbackListener(Action onCellChanged) : IWorkbookChangeListener
    {
        public void OnCellChanged(Worksheet worksheet, int row, int column, WorkbookCellChange change)
        {
            onCellChanged();
        }

        public void OnWorksheetCleared(Worksheet worksheet)
        {
        }

        public void OnWorksheetAdded(Worksheet worksheet)
        {
        }

        public void OnWorksheetRenamed(Worksheet worksheet, string oldName)
        {
        }

        public void OnDefinedNameChanged(DefinedName name, bool added)
        {
        }
    }
}
