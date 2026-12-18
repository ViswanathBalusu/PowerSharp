// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Testing;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheet.Calculation;

/// <summary>
/// Tests of the spill algorithm and dynamic-array anchors (T16.22.06, spec 16 FR-CHM-312, sections 6.12.4 step 6, 6.12.7 and 6.12.8): a 1 × 1
/// result staying in its cell, each case that blocks a spill (the edge of the grid, values, formulas, another spill range, a table, a merged range,
/// a direct edit of a spilled cell), shrinking and growing spills, chained anchors, spill references in formulas, names and chart references, the
/// limit of the follow-up passes, and <c>SetFormula</c> creating a dynamic-array formula. Expected values are worked out by hand from the formulas.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-312")]
public sealed class SpillTests
{
    private static readonly CellValue s_spill = CellValue.FromError(CellError.Spill);
    private static readonly string[] s_watched = ["A1", "B3", "D1", "E3"];

    private static ChartWorkbook NewBook()
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default with { Calculation = CalculationMode.Manual });
        _ = book.AddWorksheet("Sheet1");
        return book;
    }

    private static CellValue Stored(ChartWorkbook book, string cell)
    {
        Cell at = book.GetCell(cell);
        return at.Worksheet.Store.TryGet(at.Row, at.Column, out CellRecord record) ? record.Value : default;
    }

    private static CellFormulaDetails? Details(ChartWorkbook book, string cell)
    {
        Cell at = book.GetCell(cell);
        return at.Worksheet.Store.TryGet(at.Row, at.Column, out CellRecord record) ? record.FormulaDetails : null;
    }

    private static CellValue Number(double value)
    {
        return CellValue.FromNumber(value);
    }

    private static void AssertColumn(ChartWorkbook book, string column, int firstRow, params double[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            string cell = column + (firstRow + i).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.AreEqual(Number(values[i]), Stored(book, cell), cell);
        }
    }

    private static string Blocks(ReferenceValue value)
    {
        return string.Join(' ', value.Blocks.Select(static b => b.FirstRow + "," + b.FirstColumn + ":" + b.LastRow + "," + b.LastColumn));
    }

    // ------------------------------------------------------------------ placing results

    [TestMethod]
    public void SetFormula_WithAResultOfMoreThanOneCell_CreatesADynamicArrayFormulaThatSpills()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetFormula("SEQUENCE(3)");

        RecalculationResult result = book.Recalculate();

        AssertColumn(book, "A", 1, 1, 2, 3);
        CellFormulaDetails details = Details(book, "A1")!;
        Assert.AreEqual(CellFormulaKind.Array, details.Kind);
        Assert.IsTrue(details.IsDynamicArray);
        Assert.AreEqual(new GridRange(0, 0, 2, 0), details.Range);
        Assert.AreEqual("SEQUENCE(3)", book.GetCell("A1").Formula);
        Assert.IsNull(Details(book, "A2"), "A spilled cell holds a value, not a formula.");
        Assert.AreEqual("Sheet1!A1 Sheet1!A2 Sheet1!A3", string.Join(' ', result.ChangedCellReferences));
    }

    [TestMethod]
    public void SetFormula_WithAOneByOneResult_StaysANormalFormulaInItsCell()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetFormula("SEQUENCE(1)");
        book.GetCell("B1").SetFormula("SUM(1,2)");

        _ = book.Recalculate();

        Assert.AreEqual(Number(1), Stored(book, "A1"));
        Assert.AreEqual(Number(3), Stored(book, "B1"));
        Assert.AreNotEqual(CellFormulaKind.Array, Details(book, "A1")!.Kind);
        Assert.IsFalse(Details(book, "A1")!.IsDynamicArray);
        Assert.IsFalse(book.GetCell("A2").Worksheet.Store.TryGet(1, 0, out _), "Nothing spills.");
    }

    [TestMethod]
    public void SetFormula_ReferringToARange_SpillsItInsteadOfIntersecting()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetValue(1d);
        book.GetCell("A2").SetValue(2d);
        book.GetCell("C5").SetFormula("A1:A2*10");

        _ = book.Recalculate();

        AssertColumn(book, "C", 5, 10, 20);
    }

    [TestMethod]
    public void DynamicArrayAnchor_WithAOneByOneResult_KeepsTheAnchorAsItsSpillRange()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("B1").SetValue(3d);
        book.GetCell("A1").SetFormula("SEQUENCE(B1)");
        _ = book.Recalculate();

        book.GetCell("B1").SetValue(1d);
        _ = book.Recalculate();

        Assert.AreEqual(Number(1), Stored(book, "A1"));
        Assert.AreEqual(default, Stored(book, "A2"));
        Assert.AreEqual(default, Stored(book, "A3"));
        Assert.AreEqual(new GridRange(0, 0, 0, 0), Details(book, "A1")!.Range);
        Assert.IsTrue(Details(book, "A1")!.IsDynamicArray, "An anchor stays an anchor.");
    }

    // ------------------------------------------------------------------ blocking

    [TestMethod]
    public void Spill_PastTheLastRow_IsBlocked()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1048575").SetFormula("SEQUENCE(3)");

        _ = book.Recalculate();

        Assert.AreEqual(s_spill, Stored(book, "A1048575"));
        Assert.AreEqual(default, Stored(book, "A1048576"));
    }

    [TestMethod]
    public void Spill_PastTheLastColumn_IsBlocked()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("XFD1").SetFormula("SEQUENCE(1,2)");

        _ = book.Recalculate();

        Assert.AreEqual(s_spill, Stored(book, "XFD1"));
    }

    [TestMethod]
    public void Spill_OverAValue_IsBlockedAndTheValueStays()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A3").SetValue("x");
        book.GetCell("A1").SetFormula("SEQUENCE(3)");

        _ = book.Recalculate();

        Assert.AreEqual(s_spill, Stored(book, "A1"));
        Assert.AreEqual(default, Stored(book, "A2"));
        Assert.AreEqual(CellValue.FromText("x"), Stored(book, "A3"));
        Assert.AreEqual(new GridRange(0, 0, 0, 0), Details(book, "A1")!.Range);
    }

    [TestMethod]
    public void Spill_OverAFormula_IsBlocked()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("B2").SetFormula("1+1");
        book.GetCell("A2").SetFormula("SEQUENCE(1,3)");

        _ = book.Recalculate();

        Assert.AreEqual(s_spill, Stored(book, "A2"));
        Assert.AreEqual(Number(2), Stored(book, "B2"));
    }

    [TestMethod]
    public void Spill_OverAnotherSpillRange_IsBlocked()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("C1").SetFormula("SEQUENCE(3)");
        _ = book.Recalculate();

        book.GetCell("A2").SetFormula("SEQUENCE(1,3)");
        _ = book.Recalculate();

        Assert.AreEqual(s_spill, Stored(book, "A2"), "A2:C2 meets C2, a cell of the spill range of C1.");
        Assert.AreEqual(default, Stored(book, "B2"));
        AssertColumn(book, "C", 1, 1, 2, 3);
    }

    [TestMethod]
    public void Spill_OverALegacyArrayRange_IsBlocked()
    {
        const string SheetXml =
            "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>"
            + "<row r=\"2\"><c r=\"C2\"><f t=\"array\" ref=\"C2:C3\">1</f></c></row>"
            + "</sheetData></worksheet>";
        using OperationScope scope = NewScope();
        ChartWorkbook book = Load(scope, SheetXml);
        book.GetCell("A3").SetFormula("SEQUENCE(1,3)");

        _ = book.Recalculate();

        Assert.AreEqual(s_spill, Stored(book, "A3"));
        Assert.AreEqual(Number(1), Stored(book, "C3"));
    }

    [TestMethod]
    public void Spill_OverATable_IsBlocked()
    {
        ChartWorkbook book = NewBook();
        Worksheet sheet = book.Worksheets[0];
        _ = NewWorkbookTemplate.AddDataTable(sheet, 0, 2, 3, 3); // C1:D4, header row 1; C3 is an empty data cell.
        book.GetCell("A3").SetFormula("SEQUENCE(1,3)");

        _ = book.Recalculate();

        Assert.AreEqual(s_spill, Stored(book, "A3"));
        Assert.AreEqual(default, Stored(book, "B3"));
    }

    [TestMethod]
    public void Spill_OverAMergedRange_IsBlocked()
    {
        ChartWorkbook book = NewBook();
        book.Worksheets[0].AddMergedRange(new GridRange(2, 0, 2, 1)); // A3:B3
        book.GetCell("A1").SetFormula("SEQUENCE(3)");

        _ = book.Recalculate();

        Assert.AreEqual(s_spill, Stored(book, "A1"));
    }

    [TestMethod]
    public void Spill_OverAMergedRangeOfALoadedWorksheet_IsBlocked()
    {
        const string SheetXml =
            "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData/>"
            + "<mergeCells count=\"1\"><mergeCell ref=\"B4:C5\"/></mergeCells></worksheet>";
        using OperationScope scope = NewScope();
        ChartWorkbook book = Load(scope, SheetXml);
        book.GetCell("A5").SetFormula("SEQUENCE(1,2)");
        book.GetCell("A1").SetFormula("SEQUENCE(1,2)");

        _ = book.Recalculate();

        Assert.AreEqual(new GridRange(3, 1, 4, 2), book.Worksheets[0].MergedRanges.Single());
        Assert.AreEqual(s_spill, Stored(book, "A5"));
        Assert.AreEqual(Number(2), Stored(book, "B1"), "A1:B1 meets nothing.");
    }

    [TestMethod]
    public void DirectEditOfASpilledCell_BlocksTheSpillAtTheNextRecalculation_AndClearingItSpillsAgain()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetFormula("SEQUENCE(3)");
        _ = book.Recalculate();

        book.GetCell("A2").SetValue(9d);
        Assert.AreEqual(Number(9), Stored(book, "A2"), "The edit is stored at once.");
        _ = book.Recalculate();

        Assert.AreEqual(s_spill, Stored(book, "A1"));
        Assert.AreEqual(Number(9), Stored(book, "A2"), "The edited value stays.");
        Assert.AreEqual(default, Stored(book, "A3"), "The rest of the previous spill range is emptied.");

        book.GetCell("A2").SetValue((string?)null);
        _ = book.Recalculate();

        AssertColumn(book, "A", 1, 1, 2, 3);
    }

    [TestMethod]
    public void BlockedSpill_SpillsWhenTheBlockingValueIsRemoved()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("B3").SetValue(5d);
        book.GetCell("B1").SetFormula("SEQUENCE(3)");
        _ = book.Recalculate();
        Assert.AreEqual(s_spill, Stored(book, "B1"));

        book.GetCell("B3").SetValue((string?)null);
        _ = book.Recalculate();

        AssertColumn(book, "B", 1, 1, 2, 3);
    }

    // ------------------------------------------------------------------ shrinking, growing, replacing

    [TestMethod]
    public void Spill_ThatShrinks_EmptiesTheCellsItLeaves()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("B1").SetValue(4d);
        book.GetCell("A1").SetFormula("SEQUENCE(B1)");
        _ = book.Recalculate();
        AssertColumn(book, "A", 1, 1, 2, 3, 4);

        book.GetCell("B1").SetValue(2d);
        _ = book.Recalculate();

        AssertColumn(book, "A", 1, 1, 2);
        Assert.AreEqual(default, Stored(book, "A3"));
        Assert.AreEqual(default, Stored(book, "A4"));
        Assert.AreEqual(new GridRange(0, 0, 1, 0), Details(book, "A1")!.Range);
    }

    [TestMethod]
    public void Spill_ThatGrows_FillsTheNewCells()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("B1").SetValue(2d);
        book.GetCell("A1").SetFormula("SEQUENCE(B1)");
        _ = book.Recalculate();

        book.GetCell("B1").SetValue(5d);
        _ = book.Recalculate();

        AssertColumn(book, "A", 1, 1, 2, 3, 4, 5);
        Assert.AreEqual(new GridRange(0, 0, 4, 0), Details(book, "A1")!.Range);
    }

    [TestMethod]
    public void ReplacingTheFormulaOfAnAnchor_EmptiesItsSpillRange()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetFormula("SEQUENCE(3)");
        _ = book.Recalculate();

        book.GetCell("A1").SetValue(7d);

        Assert.AreEqual(Number(7), Stored(book, "A1"));
        Assert.AreEqual(default, Stored(book, "A2"));
        Assert.AreEqual(default, Stored(book, "A3"));
    }

    [TestMethod]
    public void LoadedAnchor_ThatShrinks_UpdatesItsRange()
    {
        const string SheetXml =
            "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>"
            + "<row r=\"1\"><c r=\"A1\" cm=\"1\"><f t=\"array\" ref=\"A1:A3\">_xlfn.SEQUENCE(B1)</f><v>1</v></c><c r=\"B1\"><v>3</v></c></row>"
            + "<row r=\"2\"><c r=\"A2\"><v>2</v></c></row><row r=\"3\"><c r=\"A3\"><v>3</v></c></row>"
            + "</sheetData></worksheet>";
        using OperationScope scope = NewScope();
        ChartWorkbook book = Load(scope, SheetXml, withMetadata: true);
        Assert.IsTrue(Details(book, "A1")!.IsDynamicArray);

        book.GetCell("B1").SetValue(1d);
        _ = book.Recalculate();

        Assert.AreEqual(Number(1), Stored(book, "A1"));
        Assert.AreEqual(default, Stored(book, "A2"));
        Assert.AreEqual(default, Stored(book, "A3"));
        Assert.AreEqual(new GridRange(0, 0, 0, 0), Details(book, "A1")!.Range);
        Assert.AreEqual(1, Details(book, "A1")!.MetadataIndex, "The cm attribute is kept.");
    }

    // ------------------------------------------------------------------ chains and references

    [TestMethod]
    public void ChainedAnchors_FollowTheSpillRangeTheyRead()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("B1").SetValue(3d);
        book.GetCell("A1").SetFormula("SEQUENCE(B1)");
        book.GetCell("C1").SetFormula("A1#*10");
        book.GetCell("D1").SetFormula("SUM(C1#)");
        _ = book.Recalculate();
        AssertColumn(book, "C", 1, 10, 20, 30);
        Assert.AreEqual(Number(60), Stored(book, "D1"));

        book.GetCell("B1").SetValue(2d);
        _ = book.Recalculate();

        AssertColumn(book, "C", 1, 10, 20);
        Assert.AreEqual(default, Stored(book, "C3"));
        Assert.AreEqual(Number(30), Stored(book, "D1"));

        book.GetCell("B1").SetValue(4d);
        _ = book.Recalculate();

        AssertColumn(book, "C", 1, 10, 20, 30, 40);
        Assert.AreEqual(Number(100), Stored(book, "D1"));
    }

    [TestMethod]
    public void FormulaReadingANewlySpilledCell_IsEvaluatedInAFollowUpPass()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("B1").SetValue(2d);
        book.GetCell("A1").SetFormula("SEQUENCE(B1)");
        book.GetCell("E1").SetFormula("A4+100");
        _ = book.Recalculate();
        Assert.AreEqual(Number(100), Stored(book, "E1"));

        book.GetCell("B1").SetValue(4d);
        RecalculationResult result = book.Recalculate();

        Assert.AreEqual(Number(104), Stored(book, "E1"));
        Assert.AreEqual(2, result.EvaluatedCells, "A1, then E1 in the follow-up pass.");
    }

    [TestMethod]
    public void SpillReference_InFormulasNamesAndChartReferences_ResolvesToTheCurrentSpillRange()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("B1").SetValue(3d);
        book.GetCell("A1").SetFormula("SEQUENCE(B1)");
        _ = book.AddDefinedName("Seq", "Sheet1!$A$1#");
        book.GetCell("C1").SetFormula("SUM(A1#)");
        book.GetCell("C2").SetFormula("SUM(Seq)");
        book.GetCell("C3").SetFormula("ROWS(_xlfn.ANCHORARRAY(A1))");
        _ = book.Recalculate();

        Assert.AreEqual(Number(6), Stored(book, "C1"));
        Assert.AreEqual(Number(6), Stored(book, "C2"));
        Assert.AreEqual(Number(3), Stored(book, "C3"));
        ReferenceResolver resolver = new DefinedNameResolver(book).CreateReferenceResolver();
        Assert.IsTrue(resolver.TryResolveChartReference("Sheet1!$A$1#", out ReferenceValue? chart));
        Assert.AreEqual("0,0:2,0", Blocks(chart));
        Assert.IsTrue(resolver.TryResolveChartReference("Sheet1!Seq", out ReferenceValue? named));
        Assert.AreEqual("0,0:2,0", Blocks(named));

        book.GetCell("B1").SetValue(5d);
        _ = book.Recalculate();

        Assert.AreEqual(Number(15), Stored(book, "C1"));
        Assert.AreEqual(Number(15), Stored(book, "C2"));
        Assert.AreEqual(Number(5), Stored(book, "C3"));
        Assert.IsTrue(new DefinedNameResolver(book).CreateReferenceResolver().TryResolveChartReference("Sheet1!$A$1#", out ReferenceValue? grown));
        Assert.AreEqual("0,0:4,0", Blocks(grown));
    }

    [TestMethod]
    public void SpillReference_ToABlockedAnchor_IsSpillError()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A2").SetValue(1d);
        book.GetCell("A1").SetFormula("SEQUENCE(3)");
        book.GetCell("C1").SetFormula("SUM(A1#)");

        _ = book.Recalculate();

        Assert.AreEqual(s_spill, Stored(book, "A1"));
        Assert.AreEqual(s_spill, Stored(book, "C1"));
    }

    [TestMethod]
    public void SpillReference_ToACellThatIsNoAnchor_IsRefError()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetValue(1d);
        book.GetCell("C1").SetFormula("SUM(A1#)");

        _ = book.Recalculate();

        Assert.AreEqual(CellValue.FromError(CellError.Ref), Stored(book, "C1"));
    }

    // ------------------------------------------------------------------ follow-up passes

    [TestMethod]
    public void FollowUpPasses_StopAfterTheAnchorCountPlusOne_AndTheAnchorsStillChangingAreSpillErrors()
    {
        // Each anchor's size depends on the other's spill: they grow by one per pass and never settle.
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetFormula("SEQUENCE(2+COUNT(C2:C9))");
        book.GetCell("C1").SetFormula("SEQUENCE(1+COUNT(A2:A9))");

        _ = book.Recalculate();

        Assert.AreEqual(s_spill, Stored(book, "A1"));
        Assert.AreEqual(s_spill, Stored(book, "C1"));
        for (int row = 2; row <= 9; row++)
        {
            Assert.AreEqual(default, Stored(book, "A" + row), "A" + row);
            Assert.AreEqual(default, Stored(book, "C" + row), "C" + row);
        }
    }

    [TestMethod]
    public void Spill_IsDeterministic()
    {
        string[] Run()
        {
            ChartWorkbook book = NewBook();
            book.GetCell("B1").SetValue(3d);
            book.GetCell("A1").SetFormula("SEQUENCE(B1,2)");
            book.GetCell("D1").SetFormula("A1#+1");
            book.GetCell("A3").SetValue(1d);
            _ = book.Recalculate();
            book.GetCell("A3").SetValue((string?)null);
            RecalculationResult result = book.Recalculate();
            return [.. result.ChangedCellReferences, .. s_watched.Select(c => Stored(book, c).ToString())];
        }

        CollectionAssert.AreEqual(Run(), Run());
    }

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
    }

    // The scope stays open while the test runs: worksheets load on first use.
    private static ChartWorkbook Load(OperationScope scope, string sheetXml, bool withMetadata = false)
    {
        const string Metadata =
            "<metadata xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:xda=\"http://schemas.microsoft.com/office/spreadsheetml/2017/dynamicarray\">"
            + "<metadataTypes count=\"1\"><metadataType name=\"XLDAPR\" minSupportedVersion=\"120000\"/></metadataTypes>"
            + "<futureMetadata name=\"XLDAPR\" count=\"1\"><bk><extLst><ext uri=\"{bdbb8cdc-fa1e-496e-a857-3c3f30c029c3}\">"
            + "<xda:dynamicArrayProperties fDynamic=\"1\" fCollapsed=\"0\"/></ext></extLst></bk></futureMetadata>"
            + "<cellMetadata count=\"1\"><bk><rc t=\"1\" v=\"0\"/></bk></cellMetadata></metadata>";
        TestWorkbookPart[]? parts = withMetadata
            ? [new TestWorkbookPart("metadata.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheetMetadata+xml", "sheetMetadata", WorkbookTestPackages.Utf8(Metadata))]
            : null;
        byte[] bytes = WorkbookTestPackages.Package(worksheetParts: [WorkbookTestPackages.Utf8(sheetXml)], extraParts: parts);
        WorkbookReadResult result = WorkbookPackageReader.Read(new MemoryStream(bytes), ChartWorkbookOptions.Default with { Calculation = CalculationMode.Manual }, scope);
        Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
        return result.Workbook!;
    }
}
