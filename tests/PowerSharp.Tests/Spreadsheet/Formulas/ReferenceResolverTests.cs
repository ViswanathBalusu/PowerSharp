// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Formulas;

/// <summary>
/// Tests of the reference resolution (T16.20.03, spec 16 FR-CHM-301, sections 6.11.2 and 6.11.10): A1 cells and ranges, whole columns and rows with
/// the clipping to the used range, worksheet prefixes, three-dimensional references over the worksheets in workbook order, intersections with
/// <c>#NULL!</c>, unions, the range operator, <c>#REF!</c>, spill references, references into other workbooks, names through a resolver, and the
/// four chart reference forms with their cell order. The expected rectangles and cell orders are worked out by hand from the spec; the
/// rectangles are described in A1 text by a formatter of this file, not by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-301")]
public sealed class ReferenceResolverTests
{
    private static readonly string[] s_askedSales = ["Sales", "Sales", "Missing", "Sales"];
    private static readonly string[] s_askedPrefixed = ["prefixed:Sales", "prefixed:Sales"];

    private sealed class MapNames(Dictionary<string, string> definitions) : IReferenceNameResolver
    {
        public List<string> Asked { get; } = [];

        public ReferenceValue? Resolve(FormulaNameExpression name, ReferenceResolver resolver)
        {
            Asked.Add((name.Sheet is null ? string.Empty : "prefixed:") + name.Name);
            return definitions.TryGetValue(name.Name, out string? text) && resolver.TryResolveChartReference(text, out ReferenceValue? value) ? value : null;
        }
    }

    private sealed class RecordingExternal(ReferenceValue answer) : IExternalReferenceResolver
    {
        public List<ExternalReference> Asked { get; } = [];

        public ReferenceValue Resolve(ExternalReference reference)
        {
            Asked.Add(reference);
            return answer;
        }
    }

    private static ChartWorkbook NewBook(params string[] sheets)
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default);
        string[] names = sheets.Length == 0 ? ["Sheet1"] : sheets;
        foreach (string name in names)
        {
            book.AddWorksheet(name);
        }

        return book;
    }

    private static ReferenceValue Resolve(ChartWorkbook book, string text, Worksheet? sheet = null, IReferenceNameResolver? names = null, IExternalReferenceResolver? external = null)
    {
        FormulaExpression tree = FormulaParser.Parse(text, FormulaParseContext.DefinedName, ChartWorkbookOptions.Default);
        var resolver = new ReferenceResolver(book, sheet, names, external);
        Assert.IsTrue(resolver.TryResolve(tree, out ReferenceValue? value), text);
        return value;
    }

    private static bool IsNotAReference(ChartWorkbook book, string text)
    {
        FormulaExpression tree = FormulaParser.Parse(text, FormulaParseContext.DefinedName, ChartWorkbookOptions.Default);
        return !new ReferenceResolver(book).TryResolve(tree, out _);
    }

    private static ReferenceValue? Chart(ChartWorkbook book, string text, IReferenceNameResolver? names = null)
    {
        return new ReferenceResolver(book, null, names).TryResolveChartReference(text, out ReferenceValue? value) ? value : null;
    }

    private static string ColumnLetters(int column)
    {
        var letters = new StringBuilder();
        for (int value = column + 1; value > 0; value = (value - 1) / 26)
        {
            letters.Insert(0, (char)('A' + ((value - 1) % 26)));
        }

        return letters.ToString();
    }

    private static string Cell(int row, int column)
    {
        return ColumnLetters(column) + (row + 1).ToString(CultureInfo.InvariantCulture);
    }

    // "Sheet1!B2:C3", "Sheet1!B2" for one cell, "Sheet1!(empty)" for a block without cells.
    private static string Describe(ReferenceBlock block)
    {
        if (block.IsEmpty)
        {
            return block.Sheet.Name + "!(empty)";
        }

        string first = Cell(block.FirstRow, block.FirstColumn);
        return block.Sheet.Name + "!" + (block.CellCount == 1 ? first : first + ":" + Cell(block.LastRow, block.LastColumn));
    }

    private static string Blocks(ReferenceValue value, bool clip = false)
    {
        Assert.AreEqual(ReferenceValueKind.Blocks, value.Kind);
        return string.Join(" ", value.Blocks.Select(block => Describe(clip ? block.ClipToUsedRange() : block)));
    }

    private static string Cells(ReferenceValue value, bool clip = true, bool skipHidden = false)
    {
        return string.Join(",", value.EnumerateCells(clip, skipHidden).Select(cell => cell.Sheet.Name + "!" + Cell(cell.Row, cell.Column)));
    }

    private static void AssertError(CellError expected, ReferenceValue value, string? why = null)
    {
        Assert.AreEqual(ReferenceValueKind.Error, value.Kind, why);
        Assert.AreEqual(expected, value.Error, why);
        Assert.AreEqual(0, value.Blocks.Count);
        Assert.AreEqual(0L, value.GetCellCount(clipToUsedRange: false));
    }

    // ------------------------------------------------------------------ cells and ranges

    [TestMethod]
    public void Cells_WithAndWithoutDollarsAndPrefixes_ResolveToOneCell()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2", "My sheet");

        Assert.AreEqual("Sheet1!B2", Blocks(Resolve(book, "B2")));
        Assert.AreEqual("Sheet1!B2", Blocks(Resolve(book, "$B$2")));
        Assert.AreEqual("Sheet2!C3", Blocks(Resolve(book, "Sheet2!C3")));
        Assert.AreEqual("Sheet2!C3", Blocks(Resolve(book, "sheet2!$c$3")));
        Assert.AreEqual("My sheet!A1", Blocks(Resolve(book, "'My sheet'!A1")));
        Assert.AreEqual("Sheet1!XFD1048576", Blocks(Resolve(book, "XFD1048576")));
    }

    [TestMethod]
    public void Cells_WithoutPrefix_AddressTheWorksheetOfTheFormula()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");

        Assert.AreEqual("Sheet2!B2", Blocks(Resolve(book, "B2", book.Worksheets[1])));
        Assert.AreEqual("Sheet1!B2", Blocks(Resolve(book, "B2", book.Worksheets[0])));
        Assert.AreEqual("Sheet1!B2", Blocks(Resolve(book, "B2")), "no worksheet given: the first one");
    }

    [TestMethod]
    public void Ranges_AreNormalizedWhateverCornerIsFirst()
    {
        ChartWorkbook book = NewBook();

        Assert.AreEqual("Sheet1!A1:B3", Blocks(Resolve(book, "A1:B3")));
        Assert.AreEqual("Sheet1!A1:B3", Blocks(Resolve(book, "B3:A1")));
        Assert.AreEqual("Sheet1!C2:D5", Blocks(Resolve(book, "$D$2:C5")));
        Assert.AreEqual("Sheet1!A1", Blocks(Resolve(book, "A1:A1")));
    }

    [TestMethod]
    public void UnknownWorksheet_IsARefError()
    {
        ChartWorkbook book = NewBook("Sheet1");

        AssertError(CellError.Ref, Resolve(book, "Nope!A1"));
        AssertError(CellError.Ref, Resolve(book, "Nope!A1:B2"));
        AssertError(CellError.Ref, Resolve(book, "Nope!A:B"));
    }

    [TestMethod]
    public void WorkbookWithoutWorksheets_GivesARefErrorForAnUnqualifiedReference()
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default);

        AssertError(CellError.Ref, Resolve(book, "A1"));
        Assert.IsNull(new ReferenceResolver(book).CurrentSheet);
    }

    // ------------------------------------------------------------------ whole columns and rows

    [TestMethod]
    public void WholeColumnsAndRows_KeepTheFullGridAndAreClippedForEvaluation()
    {
        ChartWorkbook book = NewBook();
        Worksheet sheet = book.Worksheets[0];

        // Used range: rows 2 to 5 and columns B to C (A1 notation).
        sheet[1, 1].SetValue(1d);
        sheet[4, 2].SetValue(2d);

        ReferenceValue columns = Resolve(book, "A:D");
        Assert.AreEqual("Sheet1!A1:D1048576", Blocks(columns));
        Assert.AreEqual("Sheet1!B2:C5", Blocks(columns, clip: true));
        Assert.AreEqual(4194304L, columns.GetCellCount(clipToUsedRange: false));
        Assert.AreEqual(8L, columns.GetCellCount(clipToUsedRange: true));
        Assert.AreEqual("Sheet1!B2,Sheet1!C2,Sheet1!B3,Sheet1!C3,Sheet1!B4,Sheet1!C4,Sheet1!B5,Sheet1!C5", Cells(columns));

        ReferenceValue rows = Resolve(book, "$3:$4");
        Assert.AreEqual("Sheet1!A3:XFD4", Blocks(rows));
        Assert.AreEqual("Sheet1!B3:C4", Blocks(rows, clip: true));
        Assert.AreEqual("Sheet1!B3,Sheet1!C3,Sheet1!B4,Sheet1!C4", Cells(rows));
    }

    [TestMethod]
    public void WholeColumnsAndRows_InReverseOrder_AreNormalized()
    {
        ChartWorkbook book = NewBook();

        Assert.AreEqual("Sheet1!B1:D1048576", Blocks(Resolve(book, "D:B")));
        Assert.AreEqual("Sheet1!A2:XFD3", Blocks(Resolve(book, "3:2")));
    }

    [TestMethod]
    public void WholeColumn_OutsideTheUsedRange_HasNoCells()
    {
        ChartWorkbook book = NewBook();
        book.Worksheets[0][1, 1].SetValue(1d);

        ReferenceValue outside = Resolve(book, "A:A");
        Assert.AreEqual("Sheet1!(empty)", Blocks(outside, clip: true));
        Assert.AreEqual(0L, outside.GetCellCount(clipToUsedRange: true));
        Assert.AreEqual(string.Empty, Cells(outside));

        ReferenceValue emptySheet = Resolve(NewBook(), "A:C");
        Assert.AreEqual(0L, emptySheet.GetCellCount(clipToUsedRange: true));
        Assert.AreEqual(string.Empty, Cells(emptySheet));
    }

    [TestMethod]
    public void WholeColumnsOnAnotherWorksheet_AreClippedToThatWorksheet()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");
        book.Worksheets[0][0, 0].SetValue(1d);
        book.Worksheets[1][2, 3].SetValue(1d);

        Assert.AreEqual("Sheet2!D3", Blocks(Resolve(book, "Sheet2!A:D"), clip: true));
        Assert.AreEqual("Sheet1!A1", Blocks(Resolve(book, "A:D"), clip: true));
    }

    // ------------------------------------------------------------------ three-dimensional references

    [TestMethod]
    public void ThreeDimensionalReference_CoversTheWorksheetsInWorkbookOrder()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2", "Sheet3", "Sheet4");

        ReferenceValue value = Resolve(book, "Sheet1:Sheet3!A1");
        Assert.AreEqual("Sheet1!A1 Sheet2!A1 Sheet3!A1", Blocks(value));
        Assert.IsTrue(value.SpansWorksheets);
        Assert.AreEqual("Sheet2!B2:C3 Sheet3!B2:C3", Blocks(Resolve(book, "Sheet2:Sheet3!B2:C3")));
        Assert.AreEqual("Sheet2!B2 Sheet3!B2", Blocks(Resolve(book, "Sheet3:Sheet2!B2")), "the order of the two names does not matter");
        Assert.AreEqual("Sheet3!A1", Blocks(Resolve(book, "Sheet3:Sheet3!A1")));
        Assert.AreEqual("Sheet1!A1,Sheet2!A1,Sheet3!A1", Cells(value));
    }

    [TestMethod]
    public void ThreeDimensionalReference_FollowsTheOrderOfTheWorkbook()
    {
        // The model has no operation to move a worksheet; a workbook whose worksheets stand in another order stands for the reorder, because the
        // span is read from the order that the workbook has when the reference is resolved.
        ChartWorkbook original = NewBook("Sheet1", "Sheet2", "Sheet3");
        ChartWorkbook reordered = NewBook("Sheet1", "Sheet3", "Sheet2");
        ChartWorkbook movedFirst = NewBook("Sheet2", "Sheet3", "Sheet1");

        Assert.AreEqual("Sheet1!A1 Sheet2!A1 Sheet3!A1", Blocks(Resolve(original, "Sheet1:Sheet3!A1")));
        Assert.AreEqual("Sheet1!A1 Sheet3!A1", Blocks(Resolve(reordered, "Sheet1:Sheet3!A1")));
        Assert.AreEqual("Sheet3!A1 Sheet1!A1", Blocks(Resolve(movedFirst, "Sheet3:Sheet1!A1")));
        Assert.AreEqual("Sheet2!A1 Sheet3!A1 Sheet1!A1", Blocks(Resolve(movedFirst, "Sheet2:Sheet1!A1")));
        Assert.AreEqual("Sheet1!A1", Blocks(Resolve(movedFirst, "Sheet1:Sheet1!A1")));
    }

    [TestMethod]
    public void ThreeDimensionalReference_WithAnUnknownWorksheet_IsARefError()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");

        AssertError(CellError.Ref, Resolve(book, "Sheet1:Sheet9!A1"));
        AssertError(CellError.Ref, Resolve(book, "Sheet0:Sheet2!A1"));
    }

    [TestMethod]
    public void ThreeDimensionalReference_CannotBeJoinedOrSpanned()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2", "Sheet3");

        AssertError(CellError.Value, Resolve(book, "(Sheet1:Sheet2!A1,B1)"));
        AssertError(CellError.Value, Resolve(book, "Sheet1:Sheet2!A1:B2:C3"));
    }

    // ------------------------------------------------------------------ intersection

    [TestMethod]
    public void Intersection_IsTheCommonRectangle()
    {
        ChartWorkbook book = NewBook();

        Assert.AreEqual("Sheet1!B2:C3", Blocks(Resolve(book, "A1:C3 B2:D4")));
        Assert.AreEqual("Sheet1!B2", Blocks(Resolve(book, "A1:B2 B2:C3")));
        Assert.AreEqual("Sheet1!A3", Blocks(Resolve(book, "A:A 3:3")));
        Assert.AreEqual("Sheet1!B2:C3", Blocks(Resolve(book, "(A1:C3) (B2:D4)")));
        Assert.AreEqual("Sheet1!C3", Blocks(Resolve(book, "A1:C3 B2:D4 C3:E5")));
    }

    [TestMethod]
    public void Intersection_WithoutACommonCell_IsANullError()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");

        AssertError(CellError.Null, Resolve(book, "A1:A2 C1:C2"));
        AssertError(CellError.Null, Resolve(book, "A1 B1"));
        AssertError(CellError.Null, Resolve(book, "Sheet1!A1:B2 Sheet2!A1:B2"));
        AssertError(CellError.Null, Resolve(book, "A1:B2 C3:D4 A1"));
    }

    [TestMethod]
    public void Intersection_OfAMultiAreaReference_CutsEachAreaInOrder()
    {
        ChartWorkbook book = NewBook();

        // (A1:B2) cut by B1:D1 is B1; (D1:E2) cut by B1:D1 is D1.
        Assert.AreEqual("Sheet1!B1 Sheet1!D1", Blocks(Resolve(book, "(A1:B2,D1:E2) B1:D1")));
        Assert.AreEqual("Sheet1!D1", Blocks(Resolve(book, "(A1:A2,D1:E2) B1:D1")));
    }

    // ------------------------------------------------------------------ union and the range operator

    [TestMethod]
    public void Union_KeepsTheAreasInTheOrderOfTheText()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");

        Assert.AreEqual("Sheet1!A1 Sheet1!C1:C2", Blocks(Resolve(book, "(A1,C1:C2)")));
        Assert.AreEqual("Sheet1!C1:C2 Sheet1!A1 Sheet1!A1", Blocks(Resolve(book, "(C1:C2,A1,A1)")), "an area that is listed twice stays twice");
        Assert.AreEqual("Sheet2!A1 Sheet2!B1", Blocks(Resolve(book, "(Sheet2!A1,Sheet2!B1)")));
        Assert.AreEqual("Sheet1!A1 Sheet1!B1 Sheet1!C1", Blocks(Resolve(book, "(A1,B1),C1")));
    }

    [TestMethod]
    public void Union_AcrossWorksheets_IsAValueError()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");

        AssertError(CellError.Value, Resolve(book, "(Sheet1!A1,Sheet2!A1)"));
        AssertError(CellError.Value, Resolve(book, "(Sheet1!A1,Sheet1!B1,Sheet2!A1)"));
    }

    [TestMethod]
    public void Union_OfAThousandAreas_IsResolvedWithoutRecursion()
    {
        ChartWorkbook book = NewBook();
        string text = "(" + string.Join(",", Enumerable.Range(1, 999).Select(row => "A" + row.ToString(CultureInfo.InvariantCulture))) + ")";

        ReferenceValue value = Resolve(book, text);

        Assert.AreEqual(999, value.Blocks.Count);
        Assert.AreEqual("Sheet1!A1", Describe(value.Blocks[0]));
        Assert.AreEqual("Sheet1!A500", Describe(value.Blocks[499]));
        Assert.AreEqual("Sheet1!A999", Describe(value.Blocks[998]));
        Assert.AreEqual(999L, value.GetCellCount(clipToUsedRange: false));
    }

    [TestMethod]
    public void RangeOperator_GivesTheSmallestRectangleOfBothOperands()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");

        Assert.AreEqual("Sheet1!A1:C3", Blocks(Resolve(book, "A1:B2:C3")));
        Assert.AreEqual("Sheet1!A1:B2", Blocks(Resolve(book, "Sheet1!A1:'Sheet1'!B2")));
        Assert.AreEqual("Sheet2!A2:D5", Blocks(Resolve(book, "Sheet2!D2:'Sheet2'!A5")));
        Assert.AreEqual("Sheet1!A1:C3", Blocks(Resolve(book, "A1:(C3)")));
        Assert.AreEqual("Sheet1!A1:D4", Blocks(Resolve(book, "(A1,B2):(C3,D4)")));
    }

    [TestMethod]
    public void RangeOperator_AcrossWorksheets_IsAValueError()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");

        AssertError(CellError.Value, Resolve(book, "Sheet1!A1:'Sheet2'!B2"));
        AssertError(CellError.Value, Resolve(book, "A1:'Sheet2'!B2"));
    }

    // ------------------------------------------------------------------ #REF!, errors and what is not a reference

    [TestMethod]
    public void RefError_IsTheReferenceError()
    {
        ChartWorkbook book = NewBook();

        AssertError(CellError.Ref, Resolve(book, "#REF!"));
        AssertError(CellError.Ref, Resolve(book, "Sheet1!#REF!"));
        AssertError(CellError.Ref, Resolve(book, "#ref!"));
    }

    [TestMethod]
    public void ErrorOperands_ArePropagatedLeftFirst()
    {
        ChartWorkbook book = NewBook();

        AssertError(CellError.Ref, Resolve(book, "#REF!:A1"));
        AssertError(CellError.Ref, Resolve(book, "A1:'Nope'!B2"));
        AssertError(CellError.Ref, Resolve(book, "(Nope!A1,B1)"));
        AssertError(CellError.Ref, Resolve(book, "A1:A2 #REF!"));
        AssertError(CellError.Null, Resolve(book, "(A1 B1):'Nope'!A1"), "the left error wins");
    }

    [TestMethod]
    public void Expressions_ThatAreNoReference_AreReportedAsSuch()
    {
        ChartWorkbook book = NewBook();

        foreach (string text in new[] { "1", "\"A1\"", "TRUE", "#N/A", "A1+1", "-A1", "SUM(A1:A3)", "A1&B1", "{1,2}", "A1%", "(A1,2)", "A1:B2+C3", "Table1[Col]" })
        {
            Assert.IsTrue(IsNotAReference(book, text), text);
        }

        // A function that returns a reference, and a parameter of LET, are the evaluation's.
        Assert.IsTrue(IsNotAReference(book, "INDEX(A1:A5,2)"));
        Assert.IsTrue(IsNotAReference(book, "LET(x,1,_xlpm.x)"));
        Assert.IsTrue(new ReferenceResolver(book).TryResolve(FormulaParser.Parse("(A1)", FormulaParseContext.CellFormula), out _));
    }

    // ------------------------------------------------------------------ spill references

    [TestMethod]
    public void SpillReference_IsTheRangeOfTheDynamicArrayAnchor()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");
        Worksheet sheet = book.Worksheets[1];
        var anchor = new CellRecord
        {
            Value = CellValue.FromNumber(1d),
            Formula = "_xlfn.SEQUENCE(3)",
            FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Array, Range = new GridRange(1, 2, 3, 2), IsDynamicArray = true },
        };
        sheet.Store.Put(1, 2, in anchor);
        var legacy = new CellRecord
        {
            Value = CellValue.FromNumber(1d),
            Formula = "A1:A3",
            FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Array, Range = new GridRange(1, 4, 3, 4) },
        };
        sheet.Store.Put(1, 4, in legacy);

        Assert.AreEqual("Sheet2!C2:C4", Blocks(Resolve(book, "Sheet2!C2#")));
        Assert.AreEqual("Sheet2!C2:C4", Blocks(Resolve(book, "C2#", sheet)));
        AssertError(CellError.Ref, Resolve(book, "Sheet2!E2#"), "a legacy array formula spills nothing");
        AssertError(CellError.Ref, Resolve(book, "Sheet2!D2#"), "a cell without a formula");
    }

    // ------------------------------------------------------------------ other workbooks

    [TestMethod]
    public void ReferencesIntoAnotherWorkbook_AreRecognisedAndKeptForTheExternalLinkResolver()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");

        ReferenceValue cells = Resolve(book, "[1]Sheet1!$B$2:C4");
        Assert.AreEqual(ReferenceValueKind.External, cells.Kind);
        Assert.AreEqual(1, cells.External!.WorkbookIndex);
        Assert.AreEqual("Sheet1", cells.External.FirstSheet);
        Assert.IsNull(cells.External.LastSheet);
        Assert.IsNull(cells.External.Name);
        CollectionAssert.AreEqual(new[] { new GridRange(1, 1, 3, 2) }, cells.External.Areas.ToArray());
        Assert.AreEqual(0, cells.Blocks.Count);
        Assert.AreEqual(string.Empty, Cells(cells));

        ReferenceValue span = Resolve(book, "[2]Sheet1:Sheet3!C3");
        Assert.AreEqual(2, span.External!.WorkbookIndex);
        Assert.AreEqual("Sheet3", span.External.LastSheet);

        ReferenceValue name = Resolve(book, "[1]!Sales");
        Assert.AreEqual("Sales", name.External!.Name);
        Assert.IsNull(name.External.FirstSheet);
        Assert.AreEqual(0, name.External.Areas.Count);

        ReferenceValue columns = Resolve(book, "[3]Sheet1!A:B");
        Assert.AreEqual(new GridRange(0, 0, 1_048_575, 1), columns.External!.Areas[0]);
    }

    [TestMethod]
    public void ReferencesIntoAnotherWorkbook_AreHandedToTheResolverWhenThereIsOne()
    {
        ChartWorkbook book = NewBook("Sheet1");
        var answer = ReferenceValue.ForBlocks([new ReferenceBlock(book.Worksheets[0], 0, 0, 0, 0)]);
        var external = new RecordingExternal(answer);

        ReferenceValue value = Resolve(book, "[1]Sheet9!A1", null, null, external);

        Assert.AreSame(answer, value);
        Assert.AreEqual(1, external.Asked.Count);
        Assert.AreEqual("Sheet9", external.Asked[0].FirstSheet);

        // A reference into this workbook never goes to the resolver, and [0] is this workbook.
        Assert.AreEqual("Sheet1!B2", Blocks(Resolve(book, "[0]Sheet1!B2", null, null, external)));
        Assert.AreEqual("Sheet1!B2", Blocks(Resolve(book, "Sheet1!B2", null, null, external)));
        Assert.AreEqual(1, external.Asked.Count);
        _ = Resolve(book, "[2]!Name", null, null, external);
        Assert.AreEqual(2, external.Asked.Count);
        Assert.AreEqual("Name", external.Asked[1].Name);
    }

    [TestMethod]
    public void ReferencesIntoAnotherWorkbook_CannotBeCombined()
    {
        ChartWorkbook book = NewBook();

        AssertError(CellError.Value, Resolve(book, "([1]Sheet1!A1,B1)"));
        AssertError(CellError.Value, Resolve(book, "[1]Sheet1!A1 A1"));
        AssertError(CellError.Value, Resolve(book, "[1]Sheet1!A1:B2:C3"));
        AssertError(CellError.Value, Resolve(book, "[1]Sheet1!A1#"));
    }

    // ------------------------------------------------------------------ names

    [TestMethod]
    public void Names_AreUndefinedWithoutAResolverAndGoToItWhenThereIsOne()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");

        AssertError(CellError.Name, Resolve(book, "Sales"));

        var names = new MapNames(new Dictionary<string, string> { ["Sales"] = "Sheet2!$B$2:$B$4" });
        Assert.AreEqual("Sheet2!B2:B4", Blocks(Resolve(book, "Sales", null, names)));
        Assert.AreEqual("Sheet2!B2:B4 Sheet2!B3", Blocks(Resolve(book, "(Sales,Sheet2!B3)", null, names)));
        AssertError(CellError.Name, Resolve(book, "Missing", null, names));
        AssertError(CellError.Null, Resolve(book, "Sales Sheet2!C2", null, names));
        CollectionAssert.AreEqual(s_askedSales, names.Asked);
    }

    [TestMethod]
    public void Names_WithAWorksheetOrWorkbookPrefix_ReachTheResolverWithTheirPrefix()
    {
        ChartWorkbook book = NewBook("Sheet1");
        var names = new MapNames(new Dictionary<string, string> { ["Sales"] = "Sheet1!A1" });

        Assert.AreEqual("Sheet1!A1", Blocks(Resolve(book, "Sheet1!Sales", null, names)));
        Assert.AreEqual("Sheet1!A1", Blocks(Resolve(book, "[0]!Sales", null, names)));
        CollectionAssert.AreEqual(s_askedPrefixed, names.Asked);
    }

    // ------------------------------------------------------------------ chart references (section 6.11.10)

    [TestMethod]
    public void ChartReference_OfACellOrRange_ListsItsCellsInArea_Order()
    {
        ChartWorkbook book = NewBook("Sheet1", "Q1 data");

        Assert.AreEqual("Sheet1!B2,Sheet1!B3,Sheet1!B4,Sheet1!B5", Cells(Chart(book, "Sheet1!$B$2:$B$5")!));
        Assert.AreEqual("Sheet1!B2,Sheet1!B3,Sheet1!B4,Sheet1!B5", Cells(Chart(book, "Sheet1!$B$5:$B$2")!), "a one-column area is read top to bottom");
        Assert.AreEqual("Sheet1!A1,Sheet1!B1,Sheet1!C1,Sheet1!D1", Cells(Chart(book, "Sheet1!$D$1:$A$1")!), "a one-row area is read left to right");
        Assert.AreEqual("Q1 data!A2,Q1 data!A3,Q1 data!A4", Cells(Chart(book, "'Q1 data'!$A$2:$A$4")!));
        Assert.AreEqual("Sheet1!C7", Cells(Chart(book, "Sheet1!$C$7")!));
    }

    [TestMethod]
    public void ChartReference_WithoutAWorksheet_AddressesTheFirstWorksheet()
    {
        ChartWorkbook book = NewBook("First", "Second");

        Assert.AreEqual("First!A1,First!A2", Cells(Chart(book, "$A$1:$A$2")!));
        Assert.AreEqual("First!A1", Cells(Chart(book, "A1")!));
    }

    [TestMethod]
    public void ChartReference_OfATwoDimensionalArea_ReadsRowByRow()
    {
        ChartWorkbook book = NewBook();

        // Multi-level categories: one level per column or row, read row by row from the left (FR-CHM-341).
        Assert.AreEqual("Sheet1!A1,Sheet1!B1,Sheet1!C1,Sheet1!A2,Sheet1!B2,Sheet1!C2", Cells(Chart(book, "Sheet1!$A$1:$C$2")!));
    }

    [TestMethod]
    public void ChartReference_OfAUnion_TakesTheAreasInOrder()
    {
        ChartWorkbook book = NewBook();

        Assert.AreEqual("Sheet1!B2,Sheet1!B4,Sheet1!B5,Sheet1!B6", Cells(Chart(book, "(Sheet1!$B$2,Sheet1!$B$4:$B$6)")!));
        Assert.AreEqual("Sheet1!B4,Sheet1!B5,Sheet1!B6,Sheet1!B2", Cells(Chart(book, "(Sheet1!$B$4:$B$6,Sheet1!$B$2)")!), "area order, not cell order");
        Assert.AreEqual("Sheet1!B2,Sheet1!B3", Cells(Chart(book, "Sheet1!$B$2,Sheet1!$B$3")!), "a union at the top level of a chart reference");
        Assert.AreEqual("Sheet1!A1,Sheet1!B1,Sheet1!C1", Cells(Chart(book, "((Sheet1!A1,Sheet1!B1),Sheet1!C1)")!));
    }

    [TestMethod]
    public void ChartReference_OfAUnionOnTwoWorksheets_HasNoCells()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");

        ReferenceValue value = Chart(book, "(Sheet1!$B$2,Sheet2!$B$2)")!;

        AssertError(CellError.Value, value);
        Assert.AreEqual(string.Empty, Cells(value));
    }

    [TestMethod]
    public void ChartReference_OfWholeColumns_CoversTheUsedRangeOnly()
    {
        ChartWorkbook book = NewBook();
        book.Worksheets[0][0, 1].SetValue(1d);
        book.Worksheets[0][2, 1].SetValue(1d);

        ReferenceValue value = Chart(book, "Sheet1!$B:$B")!;

        Assert.AreEqual("Sheet1!B1,Sheet1!B2,Sheet1!B3", Cells(value));
        Assert.AreEqual(3L, value.GetCellCount(clipToUsedRange: true));
    }

    [TestMethod]
    public void ChartReference_OfADefinedName_GoesThroughTheNameResolver()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");
        var names = new MapNames(new Dictionary<string, string> { ["Sales"] = "Sheet2!$B$2:$B$3" });

        Assert.AreEqual("Sheet2!B2,Sheet2!B3", Cells(Chart(book, "Sales", names)!));
        Assert.AreEqual("Sheet2!B2,Sheet2!B3", Cells(Chart(book, "Sheet1!Sales", names)!));
        Assert.AreEqual("Sheet2!B2,Sheet2!B3", Cells(Chart(book, "[0]!Sales", names)!));
        AssertError(CellError.Name, Chart(book, "Undefined", names)!);
    }

    [TestMethod]
    public void ChartReference_OfASpillRange_ListsTheSpillCells()
    {
        ChartWorkbook book = NewBook();
        var anchor = new CellRecord
        {
            Value = CellValue.FromNumber(1d),
            Formula = "_xlfn.SEQUENCE(3)",
            FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Array, Range = new GridRange(1, 0, 3, 0), IsDynamicArray = true },
        };
        book.Worksheets[0].Store.Put(1, 0, in anchor);

        Assert.AreEqual("Sheet1!A2,Sheet1!A3,Sheet1!A4", Cells(Chart(book, "Sheet1!$A$2#")!));
    }

    [TestMethod]
    public void ChartReference_OfAnyOtherText_IsNotResolved()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");

        foreach (string text in new[] { string.Empty, "  ", "SUM(Sheet1!A1)", "Sheet1!A1+1", "Sheet1!A1:B2 C3", "Sheet1:Sheet2!A1", "\"text\"", "Sheet1!A1:'Sheet1'!B2", "1", "Sheet1!", "(Sheet1!A1", "{1,2}" })
        {
            Assert.IsNull(Chart(book, text), text);
        }
    }

    [TestMethod]
    public void ChartReference_OfAnotherWorkbook_IsKeptForTheExternalLinkResolver()
    {
        ChartWorkbook book = NewBook();

        ReferenceValue value = Chart(book, "[1]Sheet1!$A$2:$A$9")!;

        Assert.AreEqual(ReferenceValueKind.External, value.Kind);
        Assert.AreEqual(new GridRange(1, 0, 8, 0), value.External!.Areas[0]);
    }

    [TestMethod]
    public void ChartReference_AfterARename_ResolvesToTheWorksheetByItsNewName()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");
        book.Worksheets[1].Name = "Data";

        AssertError(CellError.Ref, Chart(book, "Sheet2!$A$1")!);
        Assert.AreEqual("Data!A1", Cells(Chart(book, "data!$A$1")!));
    }

    // ------------------------------------------------------------------ cells of a reference

    [TestMethod]
    public void EnumerateCells_CanLeaveOutHiddenRowsAndColumns()
    {
        ChartWorkbook book = NewBook();
        Worksheet sheet = book.Worksheets[0];
        sheet.SetRowHidden(1, hidden: true);
        sheet.SetColumnHidden(1, hidden: true);
        ReferenceValue value = Resolve(book, "A1:C3");

        Assert.AreEqual("Sheet1!A1,Sheet1!B1,Sheet1!C1,Sheet1!A2,Sheet1!B2,Sheet1!C2,Sheet1!A3,Sheet1!B3,Sheet1!C3", Cells(value, clip: false));
        Assert.AreEqual("Sheet1!A1,Sheet1!C1,Sheet1!A3,Sheet1!C3", Cells(value, clip: false, skipHidden: true));
    }

    [TestMethod]
    public void EnumerateCells_GiveHandlesOnTheCells()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");
        book.Worksheets[1][1, 0].SetValue(42d);

        ReferenceCell cell = Resolve(book, "Sheet2!A2").EnumerateCells(clipToUsedRange: false).Single();

        Assert.AreEqual(42d, cell.Cell.Value.Number);
        Assert.AreSame(book.Worksheets[1], cell.Sheet);
    }

    [TestMethod]
    public void GetCellCount_IsKnownBeforeAnyCellIsListed()
    {
        ChartWorkbook book = NewBook();

        Assert.AreEqual(17_179_869_184L, Resolve(book, "A1:XFD1048576").GetCellCount(clipToUsedRange: false));
        Assert.AreEqual(0L, Resolve(book, "A1:XFD1048576").GetCellCount(clipToUsedRange: true), "an empty worksheet has no used range");
        Assert.AreEqual(6L, Resolve(book, "(A1:B2,D1:D2)").GetCellCount(clipToUsedRange: false));
    }
}
