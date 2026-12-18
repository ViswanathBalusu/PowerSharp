// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Functions;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Functions;

/// <summary>
/// Tests of the 16 P0 functions (T16.21.02, spec 16 FR-CHM-304, section 6.11.8): each formula is parsed and evaluated through the formula evaluator
/// with the library's own function bindings. Expected values are worked out by hand from the tables of sections 6.11.5 and 6.11.8: in the layout
/// below, B1:B7 holds the numbers 1 and 4 (so SUM is 5 and COUNT is 2), text, a Boolean, an empty cell and empty text (so COUNTA is 6).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-304")]
public sealed class CoreFunctionTests
{
    private const int LongTextHead = 20_000;
    private const int LongTextTail = 12_767;

    // Sheet1: B1 1, B2 "text", B3 TRUE, B4 empty, B5 4, B6 "7", B7 "" (empty text), C1 #DIV/0!, D1:D3 10, 20, 30, E1:E3 1, 2, 3,
    // G1 20,000 times "a", G2 12,767 times "b", G3 "c". Sheet2: B1 100.
    private static ChartWorkbook NewBook()
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default);
        Worksheet sheet = book.AddWorksheet("Sheet1");
        Worksheet other = book.AddWorksheet("Sheet2");
        sheet.Store.SetValue(0, 1, CellValue.FromNumber(1));
        sheet.Store.SetValue(1, 1, CellValue.FromText("text"));
        sheet.Store.SetValue(2, 1, CellValue.FromBoolean(true));
        sheet.Store.SetValue(4, 1, CellValue.FromNumber(4));
        sheet.Store.SetValue(5, 1, CellValue.FromText("7"));
        sheet.Store.SetValue(6, 1, CellValue.FromText(string.Empty));
        sheet.Store.SetValue(0, 2, CellValue.FromError(CellError.Div0));
        for (int row = 0; row < 3; row++)
        {
            sheet.Store.SetValue(row, 3, CellValue.FromNumber((row + 1) * 10));
            sheet.Store.SetValue(row, 4, CellValue.FromNumber(row + 1));
        }

        sheet.Store.SetValue(0, 6, CellValue.FromText(new string('a', LongTextHead)));
        sheet.Store.SetValue(1, 6, CellValue.FromText(new string('b', LongTextTail)));
        sheet.Store.SetValue(2, 6, CellValue.FromText("c"));
        other.Store.SetValue(0, 1, CellValue.FromNumber(100));
        return book;
    }

    // The formula cell is J20 (row 19, column 9) unless a test says otherwise: it lines up with none of the ranges of the layout.
    private static CellValue Eval(string formula, int row = 19, int column = 9, UnsupportedFunctionLog? log = null)
    {
        ChartWorkbook book = NewBook();
        var context = new FunctionContext(log);
        var evaluator = new FormulaEvaluator(new ReferenceResolver(book, book.Worksheets[0]), (row, column), new FunctionDispatcher(context));
        return evaluator.EvaluateResult(FormulaParser.Parse(formula, FormulaParseContext.CellFormula, book.Options));
    }

    private static void AssertNumber(double expected, string formula)
    {
        CellValue value = Eval(formula);
        Assert.AreEqual(CellValueKind.Number, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Number, formula);
    }

    private static void AssertText(string expected, string formula, int row = 19, int column = 9)
    {
        CellValue value = Eval(formula, row, column);
        Assert.AreEqual(CellValueKind.Text, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Text, formula);
    }

    private static void AssertBoolean(bool expected, string formula)
    {
        CellValue value = Eval(formula);
        Assert.AreEqual(CellValueKind.Boolean, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Boolean, formula);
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
    public void Register_BindsTheSixteenP0Functions()
    {
        for (FormulaFunctionId id = FormulaFunctionId.Sum; id <= FormulaFunctionId.False; id++)
        {
            Assert.IsNotNull(FunctionBindings.Default.Get(id), id.ToString());
        }

        var bindings = new FunctionBindings();
        CoreFunctions.Register(bindings);
        Assert.IsNotNull(bindings.Get(FormulaFunctionId.Concatenate));
        Assert.IsNull(bindings.Get(FormulaFunctionId.Median), "only the P0 functions are bound by Register");
        Assert.Throws<ArgumentNullException>(() => CoreFunctions.Register(null!));
    }

    [TestMethod]
    public void P0Functions_AreNotReportedAsUnsupported()
    {
        var log = new UnsupportedFunctionLog(null);

        CellValue value = Eval("SUM(1,2)+COUNT(B1)", log: log);

        Assert.AreEqual(4d, value.Number);
        Assert.IsEmpty(log.Met);
    }

    [TestMethod]
    public void TheFunctionNameIsMatchedInAnyCaseAndWithAFuturePrefix()
    {
        AssertNumber(3, "sum(1,2)");
        AssertText("ab", "_xlfn.CONCAT(\"a\",\"b\")");
        AssertText("ab", "Concat(\"a\",\"b\")");
    }

    [TestMethod]
    public void ArgumentCountsOutsideTheRangeAreValueErrors()
    {
        AssertError(CellError.Value, "ROUND(1)");
        AssertError(CellError.Value, "ROUND(1,2,3)");
        AssertError(CellError.Value, "ABS(1,2)");
        AssertError(CellError.Value, "NOT(TRUE,FALSE)");
        AssertError(CellError.Value, "TRUE(1)");
        AssertError(CellError.Value, "IF(TRUE,1,2,3)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // SUM.

    [TestMethod]
    [DataRow("SUM(D1:D3)", 60d)]
    [DataRow("SUM(D1:D3,E1:E3)", 66d)]
    [DataRow("SUM(B1:B7)", 5d)]
    [DataRow("SUM(1,\"3\",TRUE)", 5d)]
    [DataRow("SUM(1,)", 1d)]
    [DataRow("SUM(,)", 0d)]
    [DataRow("SUM(B2:B4)", 0d)]
    [DataRow("SUM({1,2;3,\"x\"})", 6d)]
    [DataRow("SUM(D:D)", 60d)]
    [DataRow("SUM(Sheet2!B1,B1)", 101d)]
    [DataRow("SUM(0.1,0.2)", 0.30000000000000004d)]
    [DataRow("SUM(\"1,000\",1)", 1001d)]
    [DataRow("SUM(IF(TRUE,D1:D3,0))", 60d)]
    [DataRow("SUM(D1:D3)*2", 120d)]
    [DataRow("SUM(-1,1)", 0d)]
    public void Sum_AddsTheNumbersOfSection6115(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("SUM(\"abc\")", CellError.Value)]
    [DataRow("SUM(1,\"abc\")", CellError.Value)]
    [DataRow("SUM(\"\")", CellError.Value)]
    [DataRow("SUM(C1)", CellError.Div0)]
    [DataRow("SUM(B1:C1)", CellError.Div0)]
    [DataRow("SUM(1,#N/A)", CellError.NA)]
    [DataRow("SUM(#N/A,#DIV/0!)", CellError.NA)]
    [DataRow("SUM({1,#NUM!})", CellError.Num)]
    [DataRow("SUM(1E308,1E308)", CellError.Num)]
    public void Sum_PropagatesErrorsAndRejectsTextThatDoesNotConvert(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // AVERAGE.

    [TestMethod]
    [DataRow("AVERAGE(D1:D3)", 20d)]
    [DataRow("AVERAGE(B1:B7)", 2.5d)]
    [DataRow("AVERAGE(1,)", 0.5d)]
    [DataRow("AVERAGE(TRUE,3)", 2d)]
    [DataRow("AVERAGE(D1:D3,\"10\")", 17.5d)]
    [DataRow("AVERAGE({1,2;3,4})", 2.5d)]
    [DataRow("AVERAGE(5)", 5d)]
    public void Average_DividesTheSumByTheCount(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("AVERAGE(B2:B4)", CellError.Div0)]
    [DataRow("AVERAGE(Sheet2!C1:C3)", CellError.Div0)]
    [DataRow("AVERAGE(\"x\")", CellError.Value)]
    [DataRow("AVERAGE(1,#N/A)", CellError.NA)]
    [DataRow("AVERAGE(B1:C1)", CellError.Div0)]
    public void Average_GivesDivisionByZeroWithoutNumbers_AndPropagatesErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // MIN and MAX.

    [TestMethod]
    [DataRow("MIN(D1:D3)", 10d)]
    [DataRow("MIN(-5,D1:D3)", -5d)]
    [DataRow("MIN(TRUE,5)", 1d)]
    [DataRow("MIN(B1:B7,\"2\")", 1d)]
    [DataRow("MIN(B2:B4)", 0d)]
    [DataRow("MIN(5,)", 0d)]
    [DataRow("MIN({3,-2;8,0.5})", -2d)]
    [DataRow("MIN(7)", 7d)]
    public void Min_FindsTheSmallestNumber_AndIsZeroWithoutNumbers(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("MAX(D1:D3)", 30d)]
    [DataRow("MAX(-5,-3)", -3d)]
    [DataRow("MAX(B1:B3,0.5)", 1d)]
    [DataRow("MAX(B1:B7,\"9\")", 9d)]
    [DataRow("MAX(B2:B4)", 0d)]
    [DataRow("MAX(-5,)", 0d)]
    [DataRow("MAX({3,-2;8,0.5})", 8d)]
    [DataRow("MAX(7)", 7d)]
    public void Max_FindsTheLargestNumber_AndIsZeroWithoutNumbers(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("MIN(1,#N/A)", CellError.NA)]
    [DataRow("MAX(1,#N/A)", CellError.NA)]
    [DataRow("MIN(\"x\")", CellError.Value)]
    [DataRow("MAX(\"x\")", CellError.Value)]
    [DataRow("MIN(B1:C1)", CellError.Div0)]
    [DataRow("MAX(C1,5)", CellError.Div0)]
    public void MinAndMax_PropagateErrors_AndRejectTextThatDoesNotConvert(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // COUNT and COUNTA.

    [TestMethod]
    [DataRow("COUNT(B1:B7)", 2d)]
    [DataRow("COUNT(B1:C1)", 1d)]
    [DataRow("COUNT(1,\"3\",\"x\",TRUE,#N/A)", 3d)]
    [DataRow("COUNT(1,)", 1d)]
    [DataRow("COUNT({1,\"a\",TRUE,2})", 2d)]
    [DataRow("COUNT(D1:D3,E1:E3)", 6d)]
    [DataRow("COUNT(Sheet2!B1:B3)", 1d)]
    [DataRow("COUNT(B4)", 0d)]
    [DataRow("COUNT(\"1/2/2024\")", 1d)]
    public void Count_CountsNumbersBySection6115(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("COUNTA(B1:B7)", 6d)]
    [DataRow("COUNTA(B1:C1)", 2d)]
    [DataRow("COUNTA(1,\"\",TRUE,#N/A)", 4d)]
    [DataRow("COUNTA(1,)", 1d)]
    [DataRow("COUNTA(B4)", 0d)]
    [DataRow("COUNTA({1,\"a\"})", 2d)]
    [DataRow("COUNTA(B:B)", 6d)]
    [DataRow("COUNTA(A:A)", 0d)]
    [DataRow("COUNTA(,)", 0d)]
    public void CountA_CountsNonEmptyValuesBySection6115(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // IF.

    [TestMethod]
    [DataRow("IF(TRUE,1,2)", 1d)]
    [DataRow("IF(FALSE,1,2)", 2d)]
    [DataRow("IF(2,10,20)", 10d)]
    [DataRow("IF(0,10,20)", 20d)]
    [DataRow("IF(B4,1,2)", 2d)]
    [DataRow("IF(B3,1,2)", 1d)]
    [DataRow("IF(\"TRUE\",1,2)", 1d)]
    [DataRow("IF(\"false\",1,2)", 2d)]
    [DataRow("IF(TRUE,,2)", 0d)]
    [DataRow("IF(FALSE,1,)", 0d)]
    [DataRow("IF(TRUE,B4,2)", 0d)]
    [DataRow("IF(D1>5,D2,0)", 20d)]
    [DataRow("IF(TRUE,1,2)+IF(FALSE,1,2)", 3d)]
    public void If_ChoosesTheBranchOfTheCoercedTest(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void If_WithTwoArguments_GivesFalseForAFalseTest_AndWithOneArgumentTheTest()
    {
        AssertBoolean(false, "IF(FALSE,1)");
        AssertBoolean(false, "IF(0,\"yes\")");
        AssertBoolean(true, "IF(TRUE)");
        AssertBoolean(false, "IF(FALSE)");
        AssertBoolean(true, "IF(5)");
    }

    [TestMethod]
    public void If_ReturnsTheChosenBranchAsItIs()
    {
        AssertText("y", "IF(TRUE,\"y\",\"n\")");
        AssertText("n", "IF(FALSE,\"y\",\"n\")");
        AssertBoolean(true, "IF(1=1,TRUE,FALSE)");
        AssertError(CellError.NA, "IF(TRUE,#N/A,1)");
        AssertNumber(60, "SUM(IF(TRUE,D1:D3,E1:E3))");
        AssertNumber(6, "SUM(IF(FALSE,D1:D3,E1:E3))");
    }

    [TestMethod]
    [DataRow("IF(\"yes\",1,2)", CellError.Value)]
    [DataRow("IF(C1,1,2)", CellError.Div0)]
    [DataRow("IF(#N/A,1,2)", CellError.NA)]
    [DataRow("IF(B2,1,2)", CellError.Value)]
    [DataRow("IF(TRUE,1/0,2)", CellError.Div0)]
    public void If_PropagatesTheErrorOfTheTestOrTheChosenBranch(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    public void If_EvaluatesOnlyTheBranchItChooses()
    {
        // A call of an unsupported function leaves a trace in the log, so the log shows which branches were evaluated.
        var untaken = new UnsupportedFunctionLog(null);
        Eval("IF(TRUE,1,WEBSERVICE(\"x\"))", log: untaken);
        Assert.IsEmpty(untaken.Met);

        var otherUntaken = new UnsupportedFunctionLog(null);
        Eval("IF(FALSE,WEBSERVICE(\"x\"),1)", log: otherUntaken);
        Assert.IsEmpty(otherUntaken.Met);

        var taken = new UnsupportedFunctionLog(null);
        Eval("IF(FALSE,1,WEBSERVICE(\"x\"))", log: taken);
        Assert.AreEqual("WEBSERVICE", string.Join(",", taken.Met));

        var test = new UnsupportedFunctionLog(null);
        Eval("IF(WEBSERVICE(\"x\"),1,2)", log: test);
        Assert.AreEqual("WEBSERVICE", string.Join(",", test.Met));
    }

    [TestMethod]
    public void AndOr_EvaluateEveryArgument()
    {
        var and = new UnsupportedFunctionLog(null);
        Eval("AND(FALSE,WEBSERVICE(\"x\"))", log: and);
        Assert.AreEqual("WEBSERVICE", string.Join(",", and.Met), "AND does not short-circuit");

        var or = new UnsupportedFunctionLog(null);
        Eval("OR(TRUE,WEBSERVICE(\"x\"))", log: or);
        Assert.AreEqual("WEBSERVICE", string.Join(",", or.Met), "OR does not short-circuit");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // AND, OR and NOT.

    [TestMethod]
    [DataRow("AND(TRUE,1,TRUE)", true)]
    [DataRow("AND(TRUE,0)", false)]
    [DataRow("AND(B1:B3)", true)]
    [DataRow("AND(B1:B3,D1:D3)", true)]
    [DataRow("AND(\"TRUE\",TRUE)", true)]
    [DataRow("AND(\"false\",TRUE)", false)]
    [DataRow("AND(TRUE,)", false)]
    [DataRow("AND(B2,TRUE)", true)]
    [DataRow("AND({1,0;1,1})", false)]
    [DataRow("AND({1,\"x\";1,1})", true)]
    [DataRow("AND(2<3,3<4)", true)]
    [DataRow("AND(0.5)", true)]
    public void And_IsTrueWhenEveryUsableValueIsTrue(string formula, bool expected)
    {
        AssertBoolean(expected, formula);
    }

    [TestMethod]
    [DataRow("OR(FALSE,0)", false)]
    [DataRow("OR(FALSE,2)", true)]
    [DataRow("OR(B2:B4)", true)]
    [DataRow("OR(\"false\")", false)]
    [DataRow("OR(\"TRUE\")", true)]
    [DataRow("OR({0,0;0,1})", true)]
    [DataRow("OR(,)", false)]
    [DataRow("OR(FALSE,B2,B4)", false)]
    public void Or_IsTrueWhenAnyUsableValueIsTrue(string formula, bool expected)
    {
        AssertBoolean(expected, formula);
    }

    [TestMethod]
    [DataRow("AND(B2)", CellError.Value)]
    [DataRow("AND(B4)", CellError.Value)]
    [DataRow("AND(B2:B2,B4:B4)", CellError.Value)]
    [DataRow("AND(\"yes\")", CellError.Value)]
    [DataRow("AND(TRUE,C1)", CellError.Div0)]
    [DataRow("AND(#N/A,C1)", CellError.NA)]
    [DataRow("AND({1,#NUM!})", CellError.Num)]
    [DataRow("OR(B2,B4)", CellError.Value)]
    [DataRow("OR(\"x\",TRUE)", CellError.Value)]
    [DataRow("OR(FALSE,#N/A)", CellError.NA)]
    [DataRow("OR(B1:C1)", CellError.Div0)]
    [DataRow("OR(A1:A3)", CellError.Value)]
    public void AndOr_GiveValueErrorWithoutUsableValues_AndPropagateErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    [DataRow("NOT(TRUE)", false)]
    [DataRow("NOT(FALSE)", true)]
    [DataRow("NOT(0)", true)]
    [DataRow("NOT(5)", false)]
    [DataRow("NOT(\"true\")", false)]
    [DataRow("NOT(\"FALSE\")", true)]
    [DataRow("NOT(B4)", true)]
    [DataRow("NOT(B3)", false)]
    [DataRow("NOT(1>2)", true)]
    public void Not_NegatesTheCoercedBoolean(string formula, bool expected)
    {
        AssertBoolean(expected, formula);
    }

    [TestMethod]
    [DataRow("NOT(\"x\")", CellError.Value)]
    [DataRow("NOT(B2)", CellError.Value)]
    [DataRow("NOT(C1)", CellError.Div0)]
    [DataRow("NOT(#N/A)", CellError.NA)]
    public void Not_PropagatesErrorsAndRejectsOtherText(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // ROUND.

    [TestMethod]
    [DataRow("ROUND(2.675,2)", 2.68d)]
    [DataRow("ROUND(-2.675,2)", -2.68d)]
    [DataRow("ROUND(1.005,2)", 1.01d)]
    [DataRow("ROUND(0.285,2)", 0.29d)]
    [DataRow("ROUND(0.15,1)", 0.2d)]
    [DataRow("ROUND(0.005,2)", 0.01d)]
    [DataRow("ROUND(2.5,0)", 3d)]
    [DataRow("ROUND(-2.5,0)", -3d)]
    [DataRow("ROUND(0.5,0)", 1d)]
    [DataRow("ROUND(0.4,0)", 0d)]
    [DataRow("ROUND(1234.5678,2)", 1234.57d)]
    [DataRow("ROUND(1234.5678,-2)", 1200d)]
    [DataRow("ROUND(1250,-2)", 1300d)]
    [DataRow("ROUND(-1250,-2)", -1300d)]
    [DataRow("ROUND(5,-1)", 10d)]
    [DataRow("ROUND(4.4,-1)", 0d)]
    [DataRow("ROUND(99.995,2)", 100d)]
    [DataRow("ROUND(999999999999999,-1)", 1e15d)]
    [DataRow("ROUND(0.000123456,5)", 0.00012d)]
    [DataRow("ROUND(1E-20,2)", 0d)]
    [DataRow("ROUND(0.1+0.2,20)", 0.3d)]
    [DataRow("ROUND(7,2)", 7d)]
    [DataRow("ROUND(0,3)", 0d)]
    public void Round_RoundsTheFifteenDigitDecimalValueHalfAwayFromZero(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("ROUND(2.5,0.9)", 3d)]
    [DataRow("ROUND(1.2345,2.9)", 1.23d)]
    [DataRow("ROUND(1234.5,-1.5)", 1230d)]
    [DataRow("ROUND(2.5,1E10)", 2.5d)]
    [DataRow("ROUND(2.5,-1E10)", 0d)]
    [DataRow("ROUND(1.5,\"0\")", 2d)]
    [DataRow("ROUND(TRUE,0)", 1d)]
    [DataRow("ROUND(B4,2)", 0d)]
    [DataRow("ROUND(\"3.14159\",3)", 3.142d)]
    public void Round_TruncatesNumDigitsAndCoercesItsArguments(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("ROUND(\"a\",1)", CellError.Value)]
    [DataRow("ROUND(1,\"b\")", CellError.Value)]
    [DataRow("ROUND(C1,1)", CellError.Div0)]
    [DataRow("ROUND(1,#N/A)", CellError.NA)]
    [DataRow("ROUND(#N/A,#DIV/0!)", CellError.NA)]
    [DataRow("ROUND(1.7976931348623157E308,-308)", CellError.Num)]
    public void Round_PropagatesErrors_AndGivesNumWhenTheResultIsOutOfRange(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    public void Round_NeverGivesNegativeZero()
    {
        CellValue value = Eval("ROUND(-0.4,0)");

        Assert.AreEqual(0d, value.Number);
        Assert.IsFalse(double.IsNegative(value.Number));
    }

    [TestMethod]
    [DataRow(2.675, 2, 2.68d)]
    [DataRow(-2.675, 2, -2.68d)]
    [DataRow(1234.5678, -3, 1000d)]
    [DataRow(1234.5678, int.MaxValue, 1234.5678d)]
    [DataRow(1234.5678, int.MinValue, 0d)]
    [DataRow(-0.0, 2, 0d)]
    [DataRow(8.5, 0, 9d)]
    [DataRow(-8.5, 0, -9d)]
    public void RoundToPlaces_RoundsHalfAwayFromZeroOnTheDecimalValue(double number, int places, double expected)
    {
        double rounded = CoreFunctions.RoundToPlaces(number, places);

        Assert.AreEqual(expected, rounded);
        Assert.IsFalse(double.IsNegative(rounded) && rounded == 0d, "no negative zero");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // ABS.

    [TestMethod]
    [DataRow("ABS(-3)", 3d)]
    [DataRow("ABS(3)", 3d)]
    [DataRow("ABS(0)", 0d)]
    [DataRow("ABS(-2.5)", 2.5d)]
    [DataRow("ABS(\"-2.5\")", 2.5d)]
    [DataRow("ABS(TRUE)", 1d)]
    [DataRow("ABS(B4)", 0d)]
    [DataRow("ABS(B1-B5)", 3d)]
    [DataRow("ABS(-D1)", 10d)]
    [DataRow("ABS(-1E300)", 1e300d)]
    public void Abs_GivesTheAbsoluteValue(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("ABS(\"x\")", CellError.Value)]
    [DataRow("ABS(B2)", CellError.Value)]
    [DataRow("ABS(C1)", CellError.Div0)]
    [DataRow("ABS(#N/A)", CellError.NA)]
    public void Abs_PropagatesErrorsAndRejectsText(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // CONCAT and CONCATENATE.

    [TestMethod]
    [DataRow("CONCAT(\"a\",\"b\",1,TRUE)", "ab1TRUE")]
    [DataRow("CONCAT(B1:B7)", "1textTRUE47")]
    [DataRow("CONCAT(D1:D3,E1:E3)", "102030123")]
    [DataRow("CONCAT(\"a\",)", "a")]
    [DataRow("CONCAT({\"x\",\"y\";\"z\",1})", "xyz1")]
    [DataRow("CONCAT(1/3)", "0.333333333333333")]
    [DataRow("CONCAT(B4,\"-\",B4)", "-")]
    [DataRow("CONCAT(Sheet2!B1,B1)", "1001")]
    [DataRow("CONCAT(1E+15,\"|\",0.5)", "1E+15|0.5")]
    [DataRow("CONCAT(\"\")", "")]
    public void Concat_JoinsEveryValueInRowMajorOrder(string formula, string expected)
    {
        AssertText(expected, formula);
    }

    [TestMethod]
    [DataRow("CONCAT(B1:C1)", CellError.Div0)]
    [DataRow("CONCAT(\"a\",#N/A)", CellError.NA)]
    [DataRow("CONCAT({1,#NUM!})", CellError.Num)]
    [DataRow("CONCAT(#N/A,C1)", CellError.NA)]
    [DataRow("CONCAT(G1:G3)", CellError.Value)]
    [DataRow("CONCAT(G1,G2,\"c\")", CellError.Value)]
    [DataRow("CONCAT(G1,G1)", CellError.Value)]
    public void Concat_PropagatesErrors_AndGivesValueErrorOver32767CodeUnits(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    public void Concat_AllowsExactly32767CodeUnits()
    {
        CellValue value = Eval("CONCAT(G1:G2)");

        Assert.AreEqual(CellValueKind.Text, value.Kind);
        Assert.AreEqual(32_767, value.Text!.Length);
        Assert.AreEqual(new string('a', LongTextHead) + new string('b', LongTextTail), value.Text);
    }

    [TestMethod]
    [DataRow("CONCATENATE(\"a\",\"b\",1)", "ab1")]
    [DataRow("CONCATENATE(B1,B2,B3)", "1textTRUE")]
    [DataRow("CONCATENATE(B4,\"x\")", "x")]
    [DataRow("CONCATENATE(\"a\",)", "a")]
    [DataRow("CONCATENATE({\"p\",\"q\"},\"!\")", "p!")]
    [DataRow("CONCATENATE(0.1+0.2)", "0.3")]
    [DataRow("CONCATENATE(TRUE,FALSE)", "TRUEFALSE")]
    [DataRow("CONCATENATE(Sheet2!B1,\"%\")", "100%")]
    public void Concatenate_JoinsTheTextOfTheArguments(string formula, string expected)
    {
        AssertText(expected, formula);
    }

    [TestMethod]
    public void Concatenate_IntersectsAMultiCellRangeWithTheFormulaCell()
    {
        // D1:D3 is a column: a formula in row 2 reads D2, and one in row 10 has no cell to read.
        AssertText("20", "CONCATENATE(D1:D3)", row: 1, column: 9);
        AssertText("x10", "CONCATENATE(\"x\",D1:D3)", row: 0, column: 9);
        CellValue none = Eval("CONCATENATE(D1:D3)", row: 9, column: 9);
        Assert.AreEqual(CellError.Value, none.Error);

        // B1:E1 is a row: a formula in column B reads B1.
        AssertText("1", "CONCATENATE(B1:E1)", row: 5, column: 1);
    }

    [TestMethod]
    [DataRow("CONCATENATE(C1,\"x\")", CellError.Div0)]
    [DataRow("CONCATENATE(\"a\",#N/A,#DIV/0!)", CellError.NA)]
    [DataRow("CONCATENATE(G1,G2,\"c\")", CellError.Value)]
    [DataRow("CONCATENATE(G1,G1)", CellError.Value)]
    public void Concatenate_PropagatesErrors_AndGivesValueErrorOver32767CodeUnits(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    public void Concatenate_AllowsExactly32767CodeUnits()
    {
        CellValue value = Eval("CONCATENATE(G1,G2)");

        Assert.AreEqual(CellValueKind.Text, value.Kind);
        Assert.AreEqual(32_767, value.Text!.Length);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // TRUE and FALSE.

    [TestMethod]
    public void TrueAndFalse_AreFunctionsWithoutArguments()
    {
        AssertBoolean(true, "TRUE()");
        AssertBoolean(false, "FALSE()");
        AssertBoolean(false, "AND(TRUE(),FALSE())");
        AssertBoolean(true, "OR(TRUE(),FALSE())");
        AssertBoolean(true, "NOT(FALSE())");
        AssertNumber(2, "TRUE()+1");
        AssertText("y", "IF(TRUE(),\"y\",\"n\")");
        AssertText("n", "IF(FALSE(),\"y\",\"n\")");
        AssertText("TRUEFALSE", "CONCAT(TRUE(),FALSE())");
    }

    [TestMethod]
    public void TrueAndFalse_RejectArguments()
    {
        AssertError(CellError.Value, "TRUE(1)");
        AssertError(CellError.Value, "FALSE(0)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Several functions together.

    [TestMethod]
    public void Functions_NestAndComposeThroughTheEvaluator()
    {
        AssertNumber(3, "ROUND(AVERAGE(D1:D3)/ABS(-6),0)");
        AssertNumber(2, "IF(AND(COUNT(B1:B7)=2,COUNTA(B1:B7)=6),MAX(1,2),MIN(8,9))");
        AssertText("5 of 6", "CONCATENATE(SUM(B1:B7),\" of \",COUNTA(B1:B7))");
        AssertBoolean(true, "NOT(OR(COUNT(B2:B4)>0,SUM(B2:B4)<>0))");
        AssertNumber(31, "SUM(IF(B1:B1>0,D1:D3,0),1)-SUM(30)");
    }
}
