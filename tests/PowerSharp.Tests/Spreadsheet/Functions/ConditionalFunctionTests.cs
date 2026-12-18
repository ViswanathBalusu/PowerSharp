// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Functions;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Functions;

/// <summary>
/// Tests of the 7 P1 conditional functions (T16.21.04, spec 16 FR-CHM-306, sections 6.11.6 and 6.11.8): each formula is parsed and evaluated through
/// the formula evaluator with the library's own function bindings. Expected values are counted by hand from the layout below and the criteria rules
/// of section 6.11.6.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-306")]
public sealed class ConditionalFunctionTests
{
    private const int GridRows = 1_048_576;
    private const int GridLastRow = GridRows - 1;
    private const int GridLastColumn = 16_383;

    // Sheet1 (rows 1 to 8):
    //   A: apple, Banana, cherry, apple pie, Apple, (empty), a*b, axb
    //   B: 10, 20, 30, 40, "5" (text), (empty), TRUE, 100
    //   C: 1, 2, 1, 2, 1, 2, 1, 2
    //   D: the serials of 2021-01-01 to 2021-01-05 (44197 to 44201) in rows 1 to 5
    //   E: #N/A, 5, #DIV/0!, 7
    //   F: "" (empty text), (empty), "x", "", 0
    // Sheet2: A1 100 and the last cell of the grid 7.
    private static ChartWorkbook NewBook()
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default);
        Worksheet sheet = book.AddWorksheet("Sheet1");
        Worksheet other = book.AddWorksheet("Sheet2");
        string?[] names = ["apple", "Banana", "cherry", "apple pie", "Apple", null, "a*b", "axb"];
        for (int row = 0; row < names.Length; row++)
        {
            if (names[row] is { } name)
            {
                sheet.Store.SetValue(row, 0, CellValue.FromText(name));
            }

            sheet.Store.SetValue(row, 2, CellValue.FromNumber((row % 2) + 1));
        }

        sheet.Store.SetValue(0, 1, CellValue.FromNumber(10));
        sheet.Store.SetValue(1, 1, CellValue.FromNumber(20));
        sheet.Store.SetValue(2, 1, CellValue.FromNumber(30));
        sheet.Store.SetValue(3, 1, CellValue.FromNumber(40));
        sheet.Store.SetValue(4, 1, CellValue.FromText("5"));
        sheet.Store.SetValue(6, 1, CellValue.FromBoolean(true));
        sheet.Store.SetValue(7, 1, CellValue.FromNumber(100));
        for (int row = 0; row < 5; row++)
        {
            sheet.Store.SetValue(row, 3, CellValue.FromNumber(44197 + row));
        }

        sheet.Store.SetValue(0, 4, CellValue.FromError(CellError.NA));
        sheet.Store.SetValue(1, 4, CellValue.FromNumber(5));
        sheet.Store.SetValue(2, 4, CellValue.FromError(CellError.Div0));
        sheet.Store.SetValue(3, 4, CellValue.FromNumber(7));
        sheet.Store.SetValue(0, 5, CellValue.FromText(string.Empty));
        sheet.Store.SetValue(2, 5, CellValue.FromText("x"));
        sheet.Store.SetValue(3, 5, CellValue.FromText(string.Empty));
        sheet.Store.SetValue(4, 5, CellValue.FromNumber(0));
        other.Store.SetValue(0, 0, CellValue.FromNumber(100));
        other.Store.SetValue(GridLastRow, GridLastColumn, CellValue.FromNumber(7));
        return book;
    }

    // The formula cell is J20 (row 19, column 9), which lines up with none of the ranges of the layout.
    private static CellValue Eval(string formula, UnsupportedFunctionLog? log = null)
    {
        ChartWorkbook book = NewBook();
        var context = new FunctionContext(log);
        var evaluator = new FormulaEvaluator(new ReferenceResolver(book, book.Worksheets[0]), (19, 9), new FunctionDispatcher(context));
        return evaluator.EvaluateResult(FormulaParser.Parse(formula, FormulaParseContext.CellFormula, book.Options));
    }

    private static void AssertNumber(double expected, string formula)
    {
        CellValue value = Eval(formula);
        Assert.AreEqual(CellValueKind.Number, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Number, formula);
    }

    private static void AssertError(CellError expected, string formula)
    {
        CellValue value = Eval(formula);
        Assert.AreEqual(CellValueKind.Error, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Error, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Registration.

    [TestMethod]
    public void Register_BindsTheSevenConditionalFunctions()
    {
        var bindings = new FunctionBindings();
        ConditionalFunctions.Register(bindings);

        for (FormulaFunctionId id = FormulaFunctionId.SumIf; id <= FormulaFunctionId.CountBlank; id++)
        {
            Assert.IsNotNull(bindings.Get(id), id.ToString());
            Assert.IsNotNull(FunctionBindings.Default.Get(id), id.ToString());
        }

        Assert.IsNull(bindings.Get(FormulaFunctionId.Sum), "only the conditional functions are bound by Register");
        Assert.Throws<ArgumentNullException>(() => ConditionalFunctions.Register(null!));
    }

    [TestMethod]
    public void ConditionalFunctions_AreNotReportedAsUnsupported()
    {
        var log = new UnsupportedFunctionLog(null);

        CellValue value = Eval("COUNTIF(C1:C8,1)+COUNTBLANK(B1:B8)", log);

        Assert.AreEqual(5d, value.Number);
        Assert.IsEmpty(log.Met);
    }

    [TestMethod]
    [DataRow("COUNTIF(A1:A8)")]
    [DataRow("COUNTIF(A1:A8,1,2)")]
    [DataRow("SUMIF(A1:A8)")]
    [DataRow("SUMIFS(B1:B8,A1:A8)")]
    [DataRow("COUNTIFS(A1:A8)")]
    [DataRow("COUNTIFS(A1:A8,1,C1:C8)")]
    [DataRow("COUNTBLANK(A1:A8,A1:A8)")]
    public void ArgumentCountsOutsideTheTableAreValueErrors(string formula)
    {
        AssertError(CellError.Value, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // COUNTIF.

    [TestMethod]
    [DataRow("COUNTIF(A1:A8,\"apple\")", 2d)]
    [DataRow("COUNTIF(A1:A8,\"APPLE\")", 2d)]
    [DataRow("COUNTIF(A1:A8,\"=apple\")", 2d)]
    [DataRow("COUNTIF(A1:A8,\"apple*\")", 3d)]
    [DataRow("COUNTIF(A1:A8,\"*e\")", 3d)]
    [DataRow("COUNTIF(A1:A8,\"?herry\")", 1d)]
    [DataRow("COUNTIF(A1:A8,\"a?b\")", 2d)]
    [DataRow("COUNTIF(A1:A8,\"a~*b\")", 1d)]
    [DataRow("COUNTIF(A1:A8,\"<>apple\")", 6d)]
    [DataRow("COUNTIF(A1:A8,\">b\")", 2d)]
    public void CountIf_MatchesTextWithOperatorsAndWildcards(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("COUNTIF(B1:B8,\">15\")", 4d)]
    [DataRow("COUNTIF(B1:B8,\"<=20\")", 2d)]
    [DataRow("COUNTIF(B1:B8,\">=\"&B2)", 4d)]
    [DataRow("COUNTIF(B1:B8,40)", 1d)]
    [DataRow("COUNTIF(B1:B8,5)", 0d)]
    [DataRow("COUNTIF(B1:B8,\"5\")", 1d)]
    [DataRow("COUNTIF(B1:B8,TRUE)", 1d)]
    [DataRow("COUNTIF(F1:F8,)", 1d)]
    public void CountIf_MatchesNumbersAndBooleans(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("COUNTIF(D1:D8,\">2021-01-03\")", 2d)]
    [DataRow("COUNTIF(D1:D8,\"2021-01-02\")", 1d)]
    [DataRow("COUNTIF(D1:D8,\"<\"&44199)", 2d)]
    public void CountIf_ReadsDatesAsSerials(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("COUNTIF(F1:F8,\"\")", 6d)]
    [DataRow("COUNTIF(B1:B8,\"=\")", 1d)]
    [DataRow("COUNTIF(B1:B8,\"<>\")", 7d)]
    [DataRow("COUNTIF(A:A,\"\")", 1_048_569d)]
    [DataRow("COUNTIF(A:A,\"<>\")", 7d)]
    [DataRow("COUNTIF(E1:E4,\"#N/A\")", 1d)]
    [DataRow("COUNTIF(E1:E4,#N/A)", 1d)]
    [DataRow("COUNTIF(E1:E4,\">0\")", 2d)]
    public void CountIf_TreatsBlanksAndErrorsByRule5AndRule1(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void CountIf_NonRangeArguments_AreErrors()
    {
        AssertError(CellError.Value, "COUNTIF(5,1)");
        AssertError(CellError.Value, "COUNTIF({1,2,3},1)");
        AssertError(CellError.Value, "COUNTIF((A1:A3,C1:C3),1)");
        AssertError(CellError.Ref, "COUNTIF(#REF!,1)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // SUMIF.

    [TestMethod]
    [DataRow("SUMIF(A1:A8,\"apple\",B1:B8)", 10d)]
    [DataRow("SUMIF(A1:A5,\"apple*\",B1:B5)", 50d)]
    [DataRow("SUMIF(B1:B8,\">15\")", 190d)]
    [DataRow("SUMIF(C1:C8,2,B1:B8)", 160d)]
    [DataRow("SUMIF(A1:A8,\"<>apple\",B1:B8)", 190d)]
    [DataRow("SUMIF(C:C,1,B:B)", 40d)]
    [DataRow("SUMIF(C1:C4,1,)", 2d)]
    [DataRow("SUMIF(E1:E4,\">0\")", 12d)]
    [DataRow("SUMIF(D1:D8,\">2021-01-03\",B1:B8)", 40d)]
    public void SumIf_SumsTheNumbersOfTheMatchingPositions(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("SUMIF(A1:A3,\"apple\",B2)", 20d)]
    [DataRow("SUMIF(A1:A3,\"cherry\",B2:B2)", 40d)]
    [DataRow("SUMIF(A1:A3,\"cherry\",B1:B8)", 30d)]
    [DataRow("SUMIF(A1:B2,\"Banana\",C1)", 2d)]
    public void SumIf_SizesTheSumRangeFromItsTopLeftCell(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void SumIf_ASumCellThatMeetsTheCriteriaAndHoldsAnError_GivesTheError()
    {
        AssertError(CellError.NA, "SUMIF(C1:C4,1,E1:E4)");
        AssertNumber(12, "SUMIF(C1:C4,2,E1:E4)");
        AssertNumber(7, "SUMIF(A1:A8,\"Banana\",E3:E10)");
    }

    [TestMethod]
    public void SumIf_ReadsOnlyTheStoredCellsOfAHugeRange()
    {
        AssertNumber(107, "SUMIF(Sheet2!A1:XFD1048576,\">0\")");
        AssertNumber(7, "SUMIF(Sheet2!A1:XFD1048576,\"<10\")");
        AssertNumber(2, "COUNTIF(Sheet2!A1:XFD1048576,\">0\")");
        AssertNumber(((long)GridRows * (GridLastColumn + 1)) - 2, "COUNTIF(Sheet2!A1:XFD1048576,\"\")");
    }

    [TestMethod]
    public void SumIf_NonRangeArguments_AreErrors()
    {
        AssertError(CellError.Value, "SUMIF(5,1)");
        AssertError(CellError.Value, "SUMIF(A1:A3,\"a\",5)");
        AssertError(CellError.Div0, "SUMIF(A1:A3,\"a\",#DIV/0!)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // SUMIFS.

    [TestMethod]
    [DataRow("SUMIFS(B1:B8,C1:C8,2,A1:A8,\"<>apple\")", 160d)]
    [DataRow("SUMIFS(B1:B5,A1:A5,\"apple*\",C1:C5,1)", 10d)]
    [DataRow("SUMIFS(B1:B5,C1:C5,\">=2\")", 60d)]
    [DataRow("SUMIFS(B1:B8,E1:E8,\"<>\")", 100d)]
    [DataRow("SUMIFS(B1:B8,A1:A8,\"APPLE\")", 10d)]
    [DataRow("SUMIFS(B:B,C:C,2)", 160d)]
    [DataRow("SUMIFS(B1:B8,D1:D8,\">=2021-01-02\",D1:D8,\"<2021-01-05\")", 90d)]
    public void SumIfs_SumsThePositionsThatMeetEveryCriterion(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("SUMIFS(B1:B5,A1:A4,\"x\")")]
    [DataRow("SUMIFS(B1:B4,A1:B2,\"x\")")]
    [DataRow("SUMIFS(B1:B4,A1:A4,\"x\",C1:C3,1)")]
    [DataRow("SUMIFS(B1:B3,5,1)")]
    [DataRow("SUMIFS(5,A1:A3,\"x\")")]
    public void SumIfs_DifferentlyShapedOrNonRangeArguments_AreValueErrors(string formula)
    {
        AssertError(CellError.Value, formula);
    }

    [TestMethod]
    public void SumIfs_ASumCellThatMeetsTheCriteriaAndHoldsAnError_GivesTheError()
    {
        AssertError(CellError.NA, "SUMIFS(E1:E4,C1:C4,1)");
        AssertNumber(12, "SUMIFS(E1:E4,C1:C4,2)");
        AssertError(CellError.Ref, "SUMIFS(B1:B3,#REF!,1)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // COUNTIFS.

    [TestMethod]
    [DataRow("COUNTIFS(A1:A8,\"apple*\",C1:C8,1)", 2d)]
    [DataRow("COUNTIFS(C1:C8,1)", 4d)]
    [DataRow("COUNTIFS(B1:B8,\">15\",C1:C8,2)", 3d)]
    [DataRow("COUNTIFS(A1:A8,\"a*\")", 5d)]
    [DataRow("COUNTIFS(D1:D8,\">=2021-01-02\",D1:D8,\"<2021-01-05\")", 3d)]
    [DataRow("COUNTIFS(A:A,\"apple\",C:C,1)", 2d)]
    [DataRow("COUNTIFS(A1:A8,\"zzz\",C1:C8,1)", 0d)]
    public void CountIfs_CountsThePositionsThatMeetEveryCriterion(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("COUNTIFS(A1:A8,\"\",C1:C8,2)", 1d)]
    [DataRow("COUNTIFS(F1:F8,\"\",A1:A8,\"\")", 1d)]
    [DataRow("COUNTIFS(A:A,\"\",F:F,\"\")", 1_048_569d)]
    [DataRow("COUNTIFS(A:A,\"\",C:C,1)", 0d)]
    public void CountIfs_CountsPositionsThatHoldNothingWhenEveryCriterionAcceptsEmpty(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("COUNTIFS(A1:A4,\"a\",B1:B5,1)")]
    [DataRow("COUNTIFS(A1:B2,\"a\",C1:C4,1)")]
    [DataRow("COUNTIFS(A1:A4,\"a\",4,1)")]
    public void CountIfs_DifferentlyShapedRanges_AreValueErrors(string formula)
    {
        AssertError(CellError.Value, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // AVERAGEIF.

    [TestMethod]
    [DataRow("AVERAGEIF(C1:C8,1,B1:B8)", 20d)]
    [DataRow("AVERAGEIF(B1:B8,\">15\")", 47.5d)]
    [DataRow("AVERAGEIF(A1:A3,\"cherry\",B1)", 30d)]
    [DataRow("AVERAGEIF(C1:C4,2,E1:E4)", 6d)]
    [DataRow("AVERAGEIF(A1:A8,\"apple\",B1:B8)", 10d)]
    public void AverageIf_AveragesTheNumbersOfTheMatchingPositions(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void AverageIf_WithoutNumbersToAverage_IsDivisionByZero()
    {
        AssertError(CellError.Div0, "AVERAGEIF(A1:A8,\"zzz\",B1:B8)");
        AssertError(CellError.Div0, "AVERAGEIF(A1:A8,\"Banana\",F1:F8)");
        AssertError(CellError.Div0, "AVERAGEIF(F1:F8,\"x\")");
    }

    [TestMethod]
    public void AverageIf_ErrorsInMatchingCellsAndNonRanges_AreErrors()
    {
        AssertError(CellError.NA, "AVERAGEIF(C1:C4,1,E1:E4)");
        AssertError(CellError.Value, "AVERAGEIF(5,1)");
        AssertError(CellError.Value, "AVERAGEIF(A1:A3,1,7)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // AVERAGEIFS.

    [TestMethod]
    [DataRow("AVERAGEIFS(B1:B8,C1:C8,2,A1:A8,\"<>apple\")", 160d / 3)]
    [DataRow("AVERAGEIFS(B1:B8,A1:A8,\"apple*\",C1:C8,1)", 10d)]
    [DataRow("AVERAGEIFS(B1:B8,D1:D8,\">=2021-01-02\",D1:D8,\"<2021-01-05\")", 30d)]
    [DataRow("AVERAGEIFS(B:B,C:C,2)", 160d / 3)]
    public void AverageIfs_AveragesThePositionsThatMeetEveryCriterion(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void AverageIfs_WithoutMatchesShapeErrorsAndErrorCells_GiveTheirErrors()
    {
        AssertError(CellError.Div0, "AVERAGEIFS(B1:B3,C1:C3,5)");
        AssertError(CellError.Value, "AVERAGEIFS(B1:B3,C1:C2,1)");
        AssertError(CellError.NA, "AVERAGEIFS(E1:E4,C1:C4,1)");
        AssertNumber(6, "AVERAGEIFS(E1:E4,C1:C4,2)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // COUNTBLANK.

    [TestMethod]
    [DataRow("COUNTBLANK(F1:F5)", 3d)]
    [DataRow("COUNTBLANK(F1:F8)", 6d)]
    [DataRow("COUNTBLANK(B1:B8)", 1d)]
    [DataRow("COUNTBLANK(A1:B2)", 0d)]
    [DataRow("COUNTBLANK(A:A)", 1_048_569d)]
    [DataRow("COUNTBLANK(Sheet2!A1:XFD1048576)", 17_179_869_182d)]
    public void CountBlank_CountsEmptyCellsAndEmptyText(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void CountBlank_NonRanges_AreErrors()
    {
        AssertError(CellError.Value, "COUNTBLANK(5)");
        AssertError(CellError.Value, "COUNTBLANK(\"\")");
        AssertError(CellError.Value, "COUNTBLANK((A1:A3,C1:C3))");
        AssertError(CellError.Ref, "COUNTBLANK(#REF!)");
    }
}
