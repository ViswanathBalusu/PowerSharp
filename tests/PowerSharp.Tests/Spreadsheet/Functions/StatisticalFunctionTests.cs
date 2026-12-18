// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Functions;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Functions;

/// <summary>
/// Tests of the 15 P1 statistical functions (T16.21.03, spec 16 FR-CHM-307, section 6.11.8): each formula is parsed and evaluated through the
/// formula evaluator with the library's own function bindings. Expected values come from an independent calculation (Python's statistics module and
/// numpy's linear percentile, which is the inclusive method of the table), never from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-307")]
public sealed class StatisticalFunctionTests
{
    // Sheet1: A1:A8 2, 4, 4, 4, 5, 5, 7, 9; B1:B5 1, 2, 3, 4, 10; C1:C6 1, "x", TRUE, empty, 3, "5"; D1:D3 3, 1, 2; E1:E2 #N/A, 1;
    // F1:F4 5, 5, 3, 1.
    private static ChartWorkbook NewBook()
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default);
        Worksheet sheet = book.AddWorksheet("Sheet1");
        double[] a = [2, 4, 4, 4, 5, 5, 7, 9];
        for (int row = 0; row < a.Length; row++)
        {
            sheet.Store.SetValue(row, 0, CellValue.FromNumber(a[row]));
        }

        double[] b = [1, 2, 3, 4, 10];
        for (int row = 0; row < b.Length; row++)
        {
            sheet.Store.SetValue(row, 1, CellValue.FromNumber(b[row]));
        }

        sheet.Store.SetValue(0, 2, CellValue.FromNumber(1));
        sheet.Store.SetValue(1, 2, CellValue.FromText("x"));
        sheet.Store.SetValue(2, 2, CellValue.FromBoolean(true));
        sheet.Store.SetValue(4, 2, CellValue.FromNumber(3));
        sheet.Store.SetValue(5, 2, CellValue.FromText("5"));
        double[] d = [3, 1, 2];
        for (int row = 0; row < d.Length; row++)
        {
            sheet.Store.SetValue(row, 3, CellValue.FromNumber(d[row]));
        }

        sheet.Store.SetValue(0, 4, CellValue.FromError(CellError.NA));
        sheet.Store.SetValue(1, 4, CellValue.FromNumber(1));
        double[] f = [5, 5, 3, 1];
        for (int row = 0; row < f.Length; row++)
        {
            sheet.Store.SetValue(row, 5, CellValue.FromNumber(f[row]));
        }

        return book;
    }

    // The formula cell is J20 (row 19, column 9): it lines up with none of the ranges of the layout.
    private static CellValue Eval(string formula, UnsupportedFunctionLog? log = null)
    {
        ChartWorkbook book = NewBook();
        var evaluator = new FormulaEvaluator(new ReferenceResolver(book, book.Worksheets[0]), (19, 9), new FunctionDispatcher(new FunctionContext(log)));
        return evaluator.EvaluateResult(FormulaParser.Parse(formula, FormulaParseContext.CellFormula, book.Options));
    }

    private static void AssertNumber(double expected, string formula)
    {
        CellValue value = Eval(formula);
        Assert.AreEqual(CellValueKind.Number, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Number, formula);
    }

    private static void AssertNear(double expected, string formula)
    {
        CellValue value = Eval(formula);
        Assert.AreEqual(CellValueKind.Number, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Number, Math.Abs(expected) * 1e-14, formula);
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
    public void Register_BindsTheFifteenP1StatisticalFunctions()
    {
        for (FormulaFunctionId id = FormulaFunctionId.Median; id <= FormulaFunctionId.QuartileInc; id++)
        {
            Assert.IsNotNull(FunctionBindings.Default.Get(id), id.ToString());
        }

        var bindings = new FunctionBindings();
        StatisticalFunctions.Register(bindings);
        Assert.IsNotNull(bindings.Get(FormulaFunctionId.Quartile));
        Assert.IsNull(bindings.Get(FormulaFunctionId.Sum), "only the statistical functions are bound by Register");
        Assert.IsNull(bindings.Get(FormulaFunctionId.SumProduct));
        Assert.Throws<ArgumentNullException>(() => StatisticalFunctions.Register(null!));
    }

    [TestMethod]
    public void StatisticalFunctions_AreNotReportedAsUnsupported()
    {
        var log = new UnsupportedFunctionLog(null);

        CellValue value = Eval("MEDIAN(D1:D3)+LARGE(D1:D3,1)+STDEV.P(1,1)+PERCENTILE.INC(D1:D3,0)", log);

        Assert.AreEqual(6d, value.Number);
        Assert.IsEmpty(log.Met);
    }

    [TestMethod]
    [DataRow("MEDIAN()")]
    [DataRow("LARGE(D1:D3)")]
    [DataRow("SMALL(D1:D3,1,2)")]
    [DataRow("RANK(1)")]
    [DataRow("RANK.EQ(1,D1:D3,0,1)")]
    [DataRow("PERCENTILE(D1:D3)")]
    [DataRow("QUARTILE.INC(D1:D3)")]
    public void ArgumentCountsOutsideTheRangeAreValueErrors(string formula)
    {
        AssertError(CellError.Value, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // MEDIAN.

    [TestMethod]
    [DataRow("MEDIAN(A1:A8)", 4.5d)]
    [DataRow("MEDIAN(B1:B5)", 3d)]
    [DataRow("MEDIAN(D1:D3)", 2d)]
    [DataRow("MEDIAN(1,2)", 1.5d)]
    [DataRow("MEDIAN(C1:C6)", 2d)]
    [DataRow("MEDIAN(\"3\",TRUE)", 2d)]
    [DataRow("MEDIAN(5)", 5d)]
    [DataRow("MEDIAN(D1:D3,B1:B5)", 2.5d)]
    [DataRow("MEDIAN({9,1;5,\"x\"})", 5d)]
    [DataRow("MEDIAN(-1,-3)", -2d)]
    public void Median_IsTheMiddleValueOrTheMeanOfTheTwoMiddleValues(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("MEDIAN(C2:C4)", CellError.Num)]
    [DataRow("MEDIAN(\"x\")", CellError.Value)]
    [DataRow("MEDIAN(E1:E2)", CellError.NA)]
    [DataRow("MEDIAN(1,#DIV/0!)", CellError.Div0)]
    public void Median_NeedsNumbersAndPropagatesErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // The standard deviations and the variances.

    [TestMethod]
    [DataRow("STDEV(A1:A8)", 2.138089935299395d)]
    [DataRow("STDEV.S(A1:A8)", 2.138089935299395d)]
    [DataRow("STDEV.P(A1:A8)", 2d)]
    [DataRow("VAR(A1:A8)", 4.571428571428571d)]
    [DataRow("VAR.S(A1:A8)", 4.571428571428571d)]
    [DataRow("VAR.P(A1:A8)", 4d)]
    [DataRow("STDEV(1,2,3,4)", 1.2909944487358056d)]
    [DataRow("STDEV.P(1,2,3,4)", 1.118033988749895d)]
    [DataRow("VAR(1,2,3,4)", 1.6666666666666667d)]
    [DataRow("STDEV(D1:D3,10)", 4.08248290463863d)]
    [DataRow("VAR.P(10,20,35)", 105.55555555555556d)]
    [DataRow("VAR(2,4)", 2d)]
    [DataRow("VAR.P(2,4)", 1d)]
    [DataRow("STDEV.P(C1:C6)", 1d)]
    public void StandardDeviationsAndVariances_UseTheirDivisors(string formula, double expected)
    {
        AssertNear(expected, formula);
    }

    [TestMethod]
    public void Variances_UseTwoPassesSoALargeCommonOffsetIsHarmless()
    {
        // The deviations from the mean 1,000,000,010 are -6, -3, 3 and 6: the sum of squares is 90.
        AssertNumber(30d, "VAR(1000000004,1000000007,1000000013,1000000016)");
        AssertNumber(22.5d, "VAR.P(1000000004,1000000007,1000000013,1000000016)");
        AssertNear(Math.Sqrt(30d), "STDEV.S(1000000004,1000000007,1000000013,1000000016)");
        AssertNumber(0d, "VAR.P(1E15,1E15,1E15)");
    }

    [TestMethod]
    [DataRow("STDEV(1)", CellError.Div0)]
    [DataRow("STDEV.S(C2:C4)", CellError.Div0)]
    [DataRow("VAR(5)", CellError.Div0)]
    [DataRow("VAR.S(B1)", CellError.Div0)]
    [DataRow("STDEV.P(C2:C4)", CellError.Div0)]
    [DataRow("VAR.P(C2:C4)", CellError.Div0)]
    [DataRow("VAR(\"x\",1,2)", CellError.Value)]
    [DataRow("STDEV(E1:E2)", CellError.NA)]
    [DataRow("VAR.P(1,#NUM!)", CellError.Num)]
    [DataRow("STDEV(1E308,-1E308)", CellError.Num)]
    public void Deviations_NeedEnoughValuesAndPropagateErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    public void OneValueHasNoPopulationDeviation()
    {
        AssertNumber(0d, "STDEV.P(7)");
        AssertNumber(0d, "VAR.P(B1)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // LARGE and SMALL.

    [TestMethod]
    [DataRow("LARGE(A1:A8,1)", 9d)]
    [DataRow("LARGE(A1:A8,2)", 7d)]
    [DataRow("LARGE(A1:A8,3)", 5d)]
    [DataRow("LARGE(A1:A8,8)", 2d)]
    [DataRow("LARGE(D1:D3,1)", 3d)]
    [DataRow("LARGE(D1:D3,3)", 1d)]
    [DataRow("LARGE(D1:D3,\"2\")", 2d)]
    [DataRow("LARGE(C1:C6,2)", 1d)]
    [DataRow("LARGE({5,1;3,4},2)", 4d)]
    [DataRow("LARGE(D1:D3,1.5)", 2d)]
    [DataRow("LARGE(D1:D3,1.01)", 2d)]
    [DataRow("LARGE(D1:D3,2.99)", 1d)]
    [DataRow("LARGE(7,1)", 7d)]
    public void Large_GivesTheKthLargestNumber(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("SMALL(A1:A8,1)", 2d)]
    [DataRow("SMALL(A1:A8,2)", 4d)]
    [DataRow("SMALL(A1:A8,4)", 4d)]
    [DataRow("SMALL(A1:A8,5)", 5d)]
    [DataRow("SMALL(A1:A8,8)", 9d)]
    [DataRow("SMALL(D1:D3,1)", 1d)]
    [DataRow("SMALL(D1:D3,3)", 3d)]
    [DataRow("SMALL(C1:C6,2)", 3d)]
    [DataRow("SMALL(D1:D3,1.5)", 2d)]
    [DataRow("SMALL(D1:D3,2.5)", 3d)]
    [DataRow("SMALL({5,1;3,4},\"1\")", 1d)]
    public void Small_GivesTheKthSmallestNumber(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("LARGE(A1:A8,9)", CellError.Num)]
    [DataRow("LARGE(A1:A8,0)", CellError.Num)]
    [DataRow("LARGE(A1:A8,-1)", CellError.Num)]
    [DataRow("LARGE(D1:D3,0.5)", CellError.Num)]
    [DataRow("LARGE(D1:D3,3.0001)", CellError.Num)]
    [DataRow("LARGE(C2:C4,1)", CellError.Num)]
    [DataRow("SMALL(D1:D3,4)", CellError.Num)]
    [DataRow("SMALL(D1:D3,0)", CellError.Num)]
    [DataRow("SMALL(D1:D3,0.3)", CellError.Num)]
    [DataRow("SMALL(C2:C4,1)", CellError.Num)]
    [DataRow("LARGE(D1:D3,\"x\")", CellError.Value)]
    [DataRow("SMALL(E1:E2,1)", CellError.NA)]
    [DataRow("LARGE(E1:E2,#DIV/0!)", CellError.NA)]
    [DataRow("SMALL(D1:D3,#DIV/0!)", CellError.Div0)]
    [DataRow("LARGE(D1:D3,1E300)", CellError.Num)]
    public void LargeAndSmall_GiveNumForAnInvalidPosition(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    public void RoundK_RoundsANonIntegerUp()
    {
        Assert.AreEqual(2d, StatisticalFunctions.RoundK(1.2d));
        Assert.AreEqual(2d, StatisticalFunctions.RoundK(2d));
        Assert.AreEqual(3d, StatisticalFunctions.RoundK(2.000001d));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // RANK and RANK.EQ.

    [TestMethod]
    [DataRow("RANK(3,D1:D3)", 1d)]
    [DataRow("RANK(2,D1:D3)", 2d)]
    [DataRow("RANK(1,D1:D3)", 3d)]
    [DataRow("RANK(1,D1:D3,1)", 1d)]
    [DataRow("RANK(3,D1:D3,1)", 3d)]
    [DataRow("RANK(3,D1:D3,0)", 1d)]
    [DataRow("RANK(3,D1:D3,5)", 3d)]
    [DataRow("RANK(\"3\",D1:D3)", 1d)]
    [DataRow("RANK(5,F1:F4)", 1d)]
    [DataRow("RANK(3,F1:F4)", 3d)]
    [DataRow("RANK(1,F1:F4)", 4d)]
    [DataRow("RANK(1,F1:F4,1)", 1d)]
    [DataRow("RANK(3,F1:F4,1)", 2d)]
    [DataRow("RANK(5,F1:F4,1)", 3d)]
    [DataRow("RANK(3,C1:C6)", 1d)]
    [DataRow("RANK(1,C1:C6)", 2d)]
    [DataRow("RANK(4,{5,4;4,1})", 2d)]
    [DataRow("RANK(2,2)", 1d)]
    public void Rank_IsTheBestRankOfTies(string formula, double expected)
    {
        AssertNumber(expected, formula);
        AssertNumber(expected, formula.Replace("RANK(", "RANK.EQ(", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("RANK(5,D1:D3)", CellError.NA)]
    [DataRow("RANK(3,C2:C4)", CellError.NA)]
    [DataRow("RANK(#DIV/0!,D1:D3)", CellError.Div0)]
    [DataRow("RANK(\"x\",D1:D3)", CellError.Value)]
    [DataRow("RANK(1,E1:E2)", CellError.NA)]
    [DataRow("RANK(1,D1:D3,#NUM!)", CellError.Num)]
    [DataRow("RANK(1,D1:D3,\"x\")", CellError.Value)]
    public void Rank_IsNotAvailableWhenTheNumberIsNotInTheReference(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // PERCENTILE and QUARTILE.

    [TestMethod]
    [DataRow("PERCENTILE(B1:B5,0)", 1d)]
    [DataRow("PERCENTILE(B1:B5,0.1)", 1.4d)]
    [DataRow("PERCENTILE(B1:B5,0.25)", 2d)]
    [DataRow("PERCENTILE(B1:B5,0.5)", 3d)]
    [DataRow("PERCENTILE(B1:B5,0.75)", 4d)]
    [DataRow("PERCENTILE(B1:B5,0.9)", 7.6d)]
    [DataRow("PERCENTILE(B1:B5,1)", 10d)]
    [DataRow("PERCENTILE(B1:B5,\"0.5\")", 3d)]
    [DataRow("PERCENTILE(A1:A8,0.3)", 4d)]
    [DataRow("PERCENTILE(A1:A8,0.1)", 3.4d)]
    [DataRow("PERCENTILE(A1:A8,0.9)", 7.6d)]
    [DataRow("PERCENTILE(D1:D3,0.5)", 2d)]
    [DataRow("PERCENTILE(C1:C6,0.5)", 2d)]
    [DataRow("PERCENTILE({1,2,3,4},0.5)", 2.5d)]
    [DataRow("PERCENTILE(5,0.3)", 5d)]
    public void PercentileInc_InterpolatesBetweenTheSortedNumbers(string formula, double expected)
    {
        AssertNear(expected, formula);
        AssertNear(expected, formula.Replace("PERCENTILE(", "PERCENTILE.INC(", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("PERCENTILE(B1:B5,1.1)", CellError.Num)]
    [DataRow("PERCENTILE(B1:B5,-0.1)", CellError.Num)]
    [DataRow("PERCENTILE(C2:C4,0.5)", CellError.Num)]
    [DataRow("PERCENTILE(C2:C4,2)", CellError.Num)]
    [DataRow("PERCENTILE(E1:E2,0.5)", CellError.NA)]
    [DataRow("PERCENTILE(B1:B5,#DIV/0!)", CellError.Div0)]
    [DataRow("PERCENTILE(E1:E2,#DIV/0!)", CellError.NA)]
    [DataRow("PERCENTILE(B1:B5,\"x\")", CellError.Value)]
    public void PercentileInc_NeedsAFractionAndNumbers(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    [DataRow("QUARTILE(B1:B5,0)", 1d)]
    [DataRow("QUARTILE(B1:B5,1)", 2d)]
    [DataRow("QUARTILE(B1:B5,2)", 3d)]
    [DataRow("QUARTILE(B1:B5,3)", 4d)]
    [DataRow("QUARTILE(B1:B5,4)", 10d)]
    [DataRow("QUARTILE(B1:B5,2.9)", 3d)]
    [DataRow("QUARTILE(B1:B5,4.5)", 10d)]
    [DataRow("QUARTILE(B1:B5,-0.5)", 1d)]
    [DataRow("QUARTILE(A1:A8,1)", 4d)]
    [DataRow("QUARTILE(A1:A8,3)", 5.5d)]
    [DataRow("QUARTILE(D1:D3,\"2\")", 2d)]
    public void QuartileInc_IsThePercentileOfAQuarter(string formula, double expected)
    {
        AssertNear(expected, formula);
        AssertNear(expected, formula.Replace("QUARTILE(", "QUARTILE.INC(", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("QUARTILE(B1:B5,5)", CellError.Num)]
    [DataRow("QUARTILE(B1:B5,-1)", CellError.Num)]
    [DataRow("QUARTILE(B1:B5,-1.5)", CellError.Num)]
    [DataRow("QUARTILE(C2:C4,1)", CellError.Num)]
    [DataRow("QUARTILE(E1:E2,1)", CellError.NA)]
    [DataRow("QUARTILE(B1:B5,\"x\")", CellError.Value)]
    public void QuartileInc_NeedsAQuartNoMoreThanFour(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // The helpers.

    [TestMethod]
    public void Variance_UsesTheMeanFirstAndReportsTooFewValuesAsNaN()
    {
        Assert.AreEqual(4d, StatisticalFunctions.Variance([2, 4, 4, 4, 5, 5, 7, 9], false));
        Assert.AreEqual(32d / 7d, StatisticalFunctions.Variance([2, 4, 4, 4, 5, 5, 7, 9], true));
        Assert.AreEqual(0d, StatisticalFunctions.Variance([3d], false));
        Assert.IsTrue(double.IsNaN(StatisticalFunctions.Variance([3d], true)));
        Assert.IsTrue(double.IsNaN(StatisticalFunctions.Variance([], false)));
        Assert.Throws<ArgumentNullException>(() => StatisticalFunctions.Variance(null!, true));
    }

    [TestMethod]
    public void PercentileInclusive_ChecksItsArguments()
    {
        Assert.AreEqual(2.5d, StatisticalFunctions.PercentileInclusive([1d, 2d, 3d, 4d], 0.5d));
        Assert.AreEqual(4d, StatisticalFunctions.PercentileInclusive([1d, 2d, 3d, 4d], 1d));
        Assert.Throws<ArgumentNullException>(() => StatisticalFunctions.PercentileInclusive(null!, 0.5d));
        Assert.Throws<ArgumentOutOfRangeException>(() => StatisticalFunctions.PercentileInclusive([], 0.5d));
        Assert.Throws<ArgumentOutOfRangeException>(() => StatisticalFunctions.PercentileInclusive([1d], -0.1d));
        Assert.Throws<ArgumentOutOfRangeException>(() => StatisticalFunctions.PercentileInclusive([1d], 1.1d));
    }
}
