// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Calculation;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Testing;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheet.Calculation;

/// <summary>
/// Tests of circular references (T16.22.04, spec 16 FR-CHM-321, sections 6.12.4 step 4 and 6.12.5): self-references, two- and five-cell cycles, a
/// cycle through a defined name, the choice and rotation of the reported cycle, both settings of <c>ThrowOnCircularReference</c>, PS1611 once per
/// cycle, the cached-value fallback and a workbook that requests iterative calculation. The expected cycles are worked out by hand by walking the
/// rules of section 6.12.5 over the formulas.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-321")]
public sealed class CycleTests
{
    private const string MainNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private static ChartWorkbook NewBook(bool throwOnCycle = true, params string[] sheets)
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default with { Calculation = CalculationMode.Manual, ThrowOnCircularReference = throwOnCycle });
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

    // A formula with a cached value: the value is set first, and setting the formula keeps it.
    private static void Cached(ChartWorkbook book, string cell, double cached, string formula)
    {
        book.GetCell(cell).SetValue(cached);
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

    private static string CycleOf(ChartWorkbook book)
    {
        return Joined(Assert.ThrowsExactly<FormulaCircularReferenceException>(() => book.Recalculate(new RecalculationOptions { Full = true })).Cycle);
    }

    // ------------------------------------------------------------------ which cycle is reported

    [TestMethod]
    public void SelfReference_IsACycleOfOneCell()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "B2", "B2+1");

        Assert.AreEqual("Sheet1!B2", CycleOf(book));
    }

    [TestMethod]
    public void SelfReferenceThroughARange_IsACycleOfOneCell()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "A3", "SUM(A1:A5)");

        Assert.AreEqual("Sheet1!A3", CycleOf(book));
    }

    [TestMethod]
    public void TwoCellCycle_StartsAtTheCellThatSortsFirst()
    {
        // Set in the reverse order: the report does not depend on it.
        ChartWorkbook book = NewBook();
        Formula(book, "C3", "B2*2");
        Formula(book, "B2", "C3+1");

        Assert.AreEqual("Sheet1!B2 Sheet1!C3", CycleOf(book));
    }

    [TestMethod]
    public void FiveCellCycle_ListsEachCellBeforeTheCellItsFormulaReads()
    {
        // A1 -> C1 -> E1 -> B1 -> D1 -> A1: each entry's formula refers to the next, the last to the first.
        ChartWorkbook book = NewBook();
        Formula(book, "A1", "C1+1");
        Formula(book, "B1", "D1+1");
        Formula(book, "C1", "E1+1");
        Formula(book, "D1", "A1+1");
        Formula(book, "E1", "B1+1");

        Assert.AreEqual("Sheet1!A1 Sheet1!C1 Sheet1!E1 Sheet1!B1 Sheet1!D1", CycleOf(book));
    }

    [TestMethod]
    public void CycleThroughADefinedName_ListsTheNameByItsName()
    {
        // B2 reads the name Loop, whose reference reads B2. Cells sort before names, so the cycle starts at B2.
        ChartWorkbook book = NewBook();
        _ = book.AddDefinedName("Loop", "Sheet1!$B$2");
        Formula(book, "B2", "Loop+1");

        Assert.AreEqual("Sheet1!B2 Loop", CycleOf(book));
    }

    [TestMethod]
    public void Cycle_IsRotatedToStartAtItsCellThatSortsFirst()
    {
        // One component {A1, B1, C1, D1}: A1 -> C1 -> D1 -> A1 and B1 <-> C1. The walk starts at A1, the node that sorts first, and steps to the
        // first precedent inside the component: A1 -> C1 -> B1 (C1 reads B1 before D1) -> C1, which repeats. The loop is C1, B1; rotated, B1, C1.
        ChartWorkbook book = NewBook();
        Formula(book, "A1", "C1");
        Formula(book, "B1", "C1");
        Formula(book, "C1", "B1+D1");
        Formula(book, "D1", "A1");

        Assert.AreEqual("Sheet1!B1 Sheet1!C1", CycleOf(book));
    }

    [TestMethod]
    public void Cycle_AcrossWorksheets_UsesQuotedWorksheetQualifiedReferencesWithoutDollars()
    {
        ChartWorkbook book = NewBook(true, "Sheet1", "Q1 data");
        Formula(book, "'Q1 data'!B2", "Sheet1!$C$3+1");
        Formula(book, "Sheet1!C3", "'Q1 data'!$B$2*2");

        Assert.AreEqual("Sheet1!C3 'Q1 data'!B2", CycleOf(book));
    }

    [TestMethod]
    public void CellThatReadsACycle_IsNotInTheReportedCycle()
    {
        ChartWorkbook book = NewBook(throwOnCycle: false);
        Formula(book, "A1", "B1+C1");                 // reads the cycle, but is not part of it
        Formula(book, "B1", "C1+1");
        Formula(book, "C1", "B1+1");

        RecalculationResult result = book.Recalculate();

        Assert.HasCount(1, result.Cycles);
        Assert.AreEqual("Sheet1!B1 Sheet1!C1", Joined(result.Cycles[0].Cells));
        Assert.AreEqual(Number(0), Stored(book, "A1"), "A1 is evaluated over the fixed values 0 and 0.");
        Assert.AreEqual(1, result.EvaluatedCells);
    }

    // ------------------------------------------------------------------ ThrowOnCircularReference

    [TestMethod]
    public void Throw_LeavesEveryValueUnchanged()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "A1", "1+1");                   // sorts first and would evaluate first
        Cached(book, "B1", 7, "C1+1");
        Formula(book, "C1", "B1+1");
        Formula(book, "D1", "2*3");

        FormulaCircularReferenceException exception = Assert.ThrowsExactly<FormulaCircularReferenceException>(() => book.Recalculate());

        Assert.AreEqual("Sheet1!B1 Sheet1!C1", Joined(exception.Cycle));
        Assert.AreEqual("PS1611", exception.Code.Value);
        Assert.IsTrue(Stored(book, "A1").IsEmpty);
        Assert.AreEqual(Number(7), Stored(book, "B1"));
        Assert.IsTrue(Stored(book, "C1").IsEmpty);
        Assert.IsTrue(Stored(book, "D1").IsEmpty);
    }

    [TestMethod]
    public void Throw_ReportsTheErrorBeforeThrowing()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "A1", "A1");
        var sink = new CollectingDiagnosticsSink();
        var recalculator = new Recalculator(book, new DiagnosticsReporter(sink));

        _ = Assert.ThrowsExactly<FormulaCircularReferenceException>(() => recalculator.Recalculate(new RecalculationOptions(), CalculationTrigger.Recalculate, CancellationToken.None));

        Diagnostic reported = sink.Diagnostics.Single();
        Assert.AreEqual("PS1611", reported.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, reported.Severity);
    }

    [TestMethod]
    [DataRow(true, null, true)]
    [DataRow(false, null, false)]
    [DataRow(true, false, false)]
    [DataRow(false, true, true)]
    public void Setting_TheCallOverridesTheWorkbook(bool workbookThrows, bool? callThrows, bool expectThrow)
    {
        ChartWorkbook book = NewBook(workbookThrows);
        Formula(book, "A1", "B1");
        Formula(book, "B1", "A1");
        var options = new RecalculationOptions { ThrowOnCircularReference = callThrows };

        if (expectThrow)
        {
            _ = Assert.ThrowsExactly<FormulaCircularReferenceException>(() => book.Recalculate(options));
            Assert.IsTrue(Stored(book, "A1").IsEmpty);
        }
        else
        {
            RecalculationResult result = book.Recalculate(options);
            Assert.AreEqual("Sheet1!A1 Sheet1!B1", Joined(result.Cycles.Single().Cells));
            Assert.AreEqual(Number(0), Stored(book, "A1"));
        }
    }

    [TestMethod]
    public void CellCalculate_ThrowsForACycleAmongItsPrecedents()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "A1", "B1+1");
        Formula(book, "B1", "C1+1");
        Formula(book, "C1", "B1+1");

        FormulaCircularReferenceException exception = Assert.ThrowsExactly<FormulaCircularReferenceException>(() => book.GetCell("A1").Calculate());

        Assert.AreEqual("Sheet1!B1 Sheet1!C1", Joined(exception.Cycle));
        Assert.IsTrue(Stored(book, "A1").IsEmpty);
    }

    // ------------------------------------------------------------------ not thrown: PS1611 and the cached values

    [TestMethod]
    public void NotThrown_ReportsPs1611OncePerCycleAndEvaluatesTheRest()
    {
        ChartWorkbook book = NewBook(throwOnCycle: false);
        Formula(book, "A1", "B1");
        Formula(book, "B1", "A1");
        Formula(book, "C1", "C1*2");
        Formula(book, "D1", "10/4");
        var sink = new CollectingDiagnosticsSink();
        var recalculator = new Recalculator(book, new DiagnosticsReporter(sink));

        RecalculationResult first = recalculator.Recalculate(new RecalculationOptions { Full = true }, CalculationTrigger.Recalculate, CancellationToken.None);
        RecalculationResult second = recalculator.Recalculate(new RecalculationOptions { Full = true }, CalculationTrigger.Recalculate, CancellationToken.None);

        Assert.AreEqual("Sheet1!A1 Sheet1!B1|Sheet1!C1", string.Join('|', first.Cycles.Select(static cycle => Joined(cycle.Cells))));
        Assert.AreEqual("Sheet1!A1 Sheet1!B1|Sheet1!C1", string.Join('|', second.Cycles.Select(static cycle => Joined(cycle.Cells))));
        Diagnostic[] reported = [.. sink.Diagnostics];
        Assert.HasCount(2, reported, "One PS1611 per cycle, however often the cycle is found.");
        Assert.IsTrue(reported.All(static diagnostic => diagnostic.Code.Value == "PS1611" && diagnostic.Severity == DiagnosticSeverity.Warning));
        Assert.AreEqual(Number(2.5), Stored(book, "D1"));
    }

    [TestMethod]
    public void NotThrown_CellsOfTheCycleKeepTheirCachedValuesOrZero()
    {
        ChartWorkbook book = NewBook(throwOnCycle: false);
        Cached(book, "A1", 4, "B1+1");                // cached 4: kept
        Formula(book, "B1", "C1+1");                  // no cached value: 0
        book.GetCell("C1").SetValue("text");
        Formula(book, "C1", "A1&\"!\"");              // cached text: kept
        Formula(book, "D1", "A1+B1");                 // reads the fixed values: 4 + 0

        RecalculationResult result = book.Recalculate(new RecalculationOptions { Full = true });

        Assert.AreEqual("Sheet1!A1 Sheet1!B1 Sheet1!C1", Joined(result.Cycles.Single().Cells));
        Assert.AreEqual(Number(4), Stored(book, "A1"));
        Assert.AreEqual(Number(0), Stored(book, "B1"));
        Assert.AreEqual(CellValue.FromText("text"), Stored(book, "C1"));
        Assert.AreEqual(Number(4), Stored(book, "D1"));
        Assert.AreEqual(1, result.EvaluatedCells, "Only D1 is evaluated.");
    }

    [TestMethod]
    public void NotThrown_CycleThroughADefinedName_KeepsTheCellsCachedValue()
    {
        ChartWorkbook book = NewBook(throwOnCycle: false);
        _ = book.AddDefinedName("Loop", "Sheet1!$B$2*2");
        Cached(book, "B2", 3, "Loop+1");
        Formula(book, "C2", "Loop");                  // reads the name over the fixed B2: 3 * 2

        RecalculationResult result = book.Recalculate(new RecalculationOptions { Full = true });

        Assert.AreEqual("Sheet1!B2 Loop", Joined(result.Cycles.Single().Cells));
        Assert.AreEqual(Number(3), Stored(book, "B2"));
        Assert.AreEqual(Number(6), Stored(book, "C2"));
    }

    // ------------------------------------------------------------------ iterative calculation

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WorkbookRequestingIterativeCalculation_FollowsTheSamePolicy(bool throwOnCycle)
    {
        // A1 = B1+1 (cached 4) and B1 = A1*2 (cached 9) form a cycle; C1 = A1+B1. Iteration is not performed: PS1623 at load, then the policy.
        string sheet =
            "<worksheet xmlns=\"" + MainNamespace + "\"><sheetData><row r=\"1\">"
            + "<c r=\"A1\"><f>B1+1</f><v>4</v></c><c r=\"B1\"><f>A1*2</f><v>9</v></c><c r=\"C1\"><f>A1+B1</f><v>0</v></c>"
            + "</row></sheetData></worksheet>";
        byte[] bytes = WorkbookTestPackages.Package(calcPr: "iterate=\"1\" iterateCount=\"100\"", worksheetBytes: WorkbookTestPackages.Utf8(sheet));
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        ChartWorkbook book = WorkbookPackageReader.Read(new MemorySource(bytes), ChartWorkbookOptions.Default with { ThrowOnCircularReference = throwOnCycle }, scope).Workbook!;
        _ = book.Worksheets[0].Store;                     // loads the worksheet

        Assert.AreEqual("PS1623", sink.Diagnostics.Single().Code.Value);
        var options = new RecalculationOptions { Full = true };
        if (throwOnCycle)
        {
            FormulaCircularReferenceException exception = Assert.ThrowsExactly<FormulaCircularReferenceException>(() => book.Recalculate(options));
            Assert.AreEqual("Sheet1!A1 Sheet1!B1", Joined(exception.Cycle));
            Assert.AreEqual(Number(0), Stored(book, "C1"));
        }
        else
        {
            RecalculationResult result = book.Recalculate(options);
            Assert.AreEqual("Sheet1!A1 Sheet1!B1", Joined(result.Cycles.Single().Cells));
            Assert.AreEqual(Number(4), Stored(book, "A1"));
            Assert.AreEqual(Number(9), Stored(book, "B1"));
            Assert.AreEqual(Number(13), Stored(book, "C1"));
        }
    }

    // ------------------------------------------------------------------ the reporter itself

    [TestMethod]
    public void FixedValue_IsTheCachedValueOrZero()
    {
        Assert.AreEqual(Number(0), CycleReporter.FixedValue(default));
        Assert.AreEqual(Number(5), CycleReporter.FixedValue(Number(5)));
        Assert.AreEqual(CellValue.FromError(CellError.Div0), CycleReporter.FixedValue(CellValue.FromError(CellError.Div0)));
    }

    /// <summary>A blob source over bytes, which the workbook reopens when it loads a worksheet.</summary>
    private sealed class MemorySource(byte[] bytes) : IBlobSource
    {
        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(bytes, writable: false);
        }
    }
}
