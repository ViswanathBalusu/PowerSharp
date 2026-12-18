// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Functions;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Functions;

/// <summary>
/// Tests of the 17 P1 math functions (T16.21.03, spec 16 FR-CHM-305, section 6.11.8): each formula is parsed and evaluated through the formula
/// evaluator with the library's own function bindings. Expected values are worked out by hand from the table of section 6.11.8 and checked with an
/// independent calculation (Python's decimal and math modules), never taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-305")]
public sealed class MathFunctionTests
{
    // Sheet1: B1 1, B2 "text", B3 TRUE, B4 empty, B5 4, B6 "7", B7 "" (empty text), D1:D3 10, 20, 30, G1:G3 1, 2, 3, H1:H3 4, 5, 6,
    // I1:I3 "a", 2, TRUE, K1:K3 #DIV/0!, 1, 1. Sheet2: B1 100.
    private static ChartWorkbook NewBook(ChartWorkbookOptions? options = null)
    {
        var book = new ChartWorkbook(options ?? ChartWorkbookOptions.Default);
        Worksheet sheet = book.AddWorksheet("Sheet1");
        Worksheet other = book.AddWorksheet("Sheet2");
        sheet.Store.SetValue(0, 1, CellValue.FromNumber(1));
        sheet.Store.SetValue(1, 1, CellValue.FromText("text"));
        sheet.Store.SetValue(2, 1, CellValue.FromBoolean(true));
        sheet.Store.SetValue(4, 1, CellValue.FromNumber(4));
        sheet.Store.SetValue(5, 1, CellValue.FromText("7"));
        sheet.Store.SetValue(6, 1, CellValue.FromText(string.Empty));
        for (int row = 0; row < 3; row++)
        {
            sheet.Store.SetValue(row, 3, CellValue.FromNumber((row + 1) * 10));
            sheet.Store.SetValue(row, 6, CellValue.FromNumber(row + 1));
            sheet.Store.SetValue(row, 7, CellValue.FromNumber(row + 4));
        }

        sheet.Store.SetValue(0, 8, CellValue.FromText("a"));
        sheet.Store.SetValue(1, 8, CellValue.FromNumber(2));
        sheet.Store.SetValue(2, 8, CellValue.FromBoolean(true));
        sheet.Store.SetValue(0, 10, CellValue.FromError(CellError.Div0));
        sheet.Store.SetValue(1, 10, CellValue.FromNumber(1));
        sheet.Store.SetValue(2, 10, CellValue.FromNumber(1));
        other.Store.SetValue(0, 1, CellValue.FromNumber(100));
        return book;
    }

    // The formula cell is J20 (row 19, column 9): it lines up with none of the ranges of the layout.
    private static CellValue Eval(string formula, FunctionContext? context = null, ChartWorkbookOptions? options = null)
    {
        ChartWorkbook book = NewBook(options);
        var evaluator = new FormulaEvaluator(new ReferenceResolver(book, book.Worksheets[0]), (19, 9), new FunctionDispatcher(context ?? new FunctionContext()));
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

    // The numbers u that a fake generator hands out, in order, and how many were drawn.
    private sealed class FakeRandom(params double[] values) : IFormulaRandomSource
    {
        private int _drawn;

        internal int Drawn => _drawn;

        public double Next()
        {
            return values[_drawn++];
        }
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Registration.

    [TestMethod]
    public void Register_BindsTheSeventeenP1MathFunctions()
    {
        for (FormulaFunctionId id = FormulaFunctionId.RoundUp; id <= FormulaFunctionId.RandBetween; id++)
        {
            Assert.IsNotNull(FunctionBindings.Default.Get(id), id.ToString());
        }

        var bindings = new FunctionBindings();
        MathFunctions.Register(bindings);
        Assert.IsNotNull(bindings.Get(FormulaFunctionId.SumProduct));
        Assert.IsNull(bindings.Get(FormulaFunctionId.Sum), "only the math functions are bound by Register");
        Assert.IsNull(bindings.Get(FormulaFunctionId.Median));
        Assert.Throws<ArgumentNullException>(() => MathFunctions.Register(null!));
    }

    [TestMethod]
    public void MathFunctions_AreNotReportedAsUnsupported()
    {
        var log = new UnsupportedFunctionLog(null);

        CellValue value = Eval("ROUNDUP(1.2,0)+SQRT(4)+PI()*0", new FunctionContext(log));

        Assert.AreEqual(4d, value.Number);
        Assert.IsEmpty(log.Met);
    }

    [TestMethod]
    [DataRow("ROUNDUP(1)")]
    [DataRow("ROUNDDOWN(1,2,3)")]
    [DataRow("INT()")]
    [DataRow("TRUNC(1,2,3)")]
    [DataRow("MOD(1)")]
    [DataRow("LOG(1,2,3)")]
    [DataRow("PI(1)")]
    [DataRow("RAND(1)")]
    [DataRow("RANDBETWEEN(1)")]
    public void ArgumentCountsOutsideTheRangeAreValueErrors(string formula)
    {
        AssertError(CellError.Value, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // ROUNDUP, ROUNDDOWN, INT, TRUNC and SIGN.

    [TestMethod]
    [DataRow("ROUNDUP(3.2,0)", 4d)]
    [DataRow("ROUNDUP(76.9,0)", 77d)]
    [DataRow("ROUNDUP(3.14159,3)", 3.142d)]
    [DataRow("ROUNDUP(-3.14159,1)", -3.2d)]
    [DataRow("ROUNDUP(31415.92654,-2)", 31500d)]
    [DataRow("ROUNDUP(2.5,0)", 3d)]
    [DataRow("ROUNDUP(9.99,1)", 10d)]
    [DataRow("ROUNDUP(0.001,2)", 0.01d)]
    [DataRow("ROUNDUP(-0.001,2)", -0.01d)]
    [DataRow("ROUNDUP(5,-3)", 1000d)]
    [DataRow("ROUNDUP(0,2)", 0d)]
    [DataRow("ROUNDUP(2.675,2)", 2.68d)]
    [DataRow("ROUNDUP(0.1+0.2,1)", 0.3d)]
    [DataRow("ROUNDUP(12.5,1.9)", 12.5d)]
    [DataRow("ROUNDUP(\"1.21\",1)", 1.3d)]
    [DataRow("ROUNDUP(D1,-1)", 10d)]
    [DataRow("ROUNDUP(TRUE,2)", 1d)]
    public void RoundUp_RoundsAwayFromZeroOnTheFifteenDigitValue(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("ROUNDDOWN(3.7,0)", 3d)]
    [DataRow("ROUNDDOWN(-3.7,0)", -3d)]
    [DataRow("ROUNDDOWN(3.14159,3)", 3.141d)]
    [DataRow("ROUNDDOWN(-3.14159,1)", -3.1d)]
    [DataRow("ROUNDDOWN(31415.92654,-2)", 31400d)]
    [DataRow("ROUNDDOWN(0.0009,2)", 0d)]
    [DataRow("ROUNDDOWN(-0.0009,2)", 0d)]
    [DataRow("ROUNDDOWN(0.1+0.2,16)", 0.3d)]
    [DataRow("ROUNDDOWN(2.9999999999999996,0)", 3d)]
    [DataRow("ROUNDDOWN(5.5,-1)", 0d)]
    [DataRow("ROUNDDOWN(99.99,1.5)", 99.9d)]
    [DataRow("ROUNDDOWN(\"7.89\",1)", 7.8d)]
    public void RoundDown_RoundsTowardZeroOnTheFifteenDigitValue(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("ROUNDUP(#N/A,1)", CellError.NA)]
    [DataRow("ROUNDUP(1,#DIV/0!)", CellError.Div0)]
    [DataRow("ROUNDDOWN(\"abc\",1)", CellError.Value)]
    [DataRow("ROUNDDOWN(1,\"x\")", CellError.Value)]
    [DataRow("ROUNDUP(1.5E308,-308)", CellError.Num)]
    [DataRow("ROUNDUP(#N/A,#NUM!)", CellError.NA)]
    public void RoundUpAndRoundDown_PropagateErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    [DataRow("INT(8.9)", 8d)]
    [DataRow("INT(-8.9)", -9d)]
    [DataRow("INT(5)", 5d)]
    [DataRow("INT(-0.5)", -1d)]
    [DataRow("INT(\"7.5\")", 7d)]
    [DataRow("INT(TRUE)", 1d)]
    [DataRow("INT(B4)", 0d)]
    [DataRow("INT(D1/3)", 3d)]
    public void Int_FloorsToTheLargestIntegerNotAboveTheNumber(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("INT(\"a\")", CellError.Value)]
    [DataRow("INT(#REF!)", CellError.Ref)]
    [DataRow("INT(B2)", CellError.Value)]
    public void Int_ReportsErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    [DataRow("TRUNC(8.9)", 8d)]
    [DataRow("TRUNC(-8.9)", -8d)]
    [DataRow("TRUNC(3.14159,3)", 3.141d)]
    [DataRow("TRUNC(123.456,-1)", 120d)]
    [DataRow("TRUNC(-0.5)", 0d)]
    [DataRow("TRUNC(8.9,)", 8d)]
    [DataRow("TRUNC(PI(),4)", 3.1415d)]
    [DataRow("TRUNC(0.1+0.2,1)", 0.3d)]
    [DataRow("TRUNC(2.9999999999999996)", 3d)]
    public void Trunc_TruncatesTowardZeroAtTheDigits(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("TRUNC(\"x\")", CellError.Value)]
    [DataRow("TRUNC(1,#N/A)", CellError.NA)]
    [DataRow("TRUNC(#NUM!,#N/A)", CellError.Num)]
    public void Trunc_ReportsErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    [DataRow("SIGN(5)", 1d)]
    [DataRow("SIGN(-2.5)", -1d)]
    [DataRow("SIGN(0)", 0d)]
    [DataRow("SIGN(-0)", 0d)]
    [DataRow("SIGN(\"-3\")", -1d)]
    [DataRow("SIGN(B4)", 0d)]
    public void Sign_GivesMinusOneZeroOrOne(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void Sign_ReportsErrors()
    {
        AssertError(CellError.Value, "SIGN(\"x\")");
        AssertError(CellError.NA, "SIGN(#N/A)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // MOD.

    [TestMethod]
    [DataRow("MOD(3,2)", 1d)]
    [DataRow("MOD(-3,2)", 1d)]
    [DataRow("MOD(3,-2)", -1d)]
    [DataRow("MOD(-3,-2)", -1d)]
    [DataRow("MOD(5.5,2)", 1.5d)]
    [DataRow("MOD(10,3)", 1d)]
    [DataRow("MOD(-1,3)", 2d)]
    [DataRow("MOD(4,2)", 0d)]
    [DataRow("MOD(0,5)", 0d)]
    [DataRow("MOD(2,5)", 2d)]
    [DataRow("MOD(-2,5)", 3d)]
    [DataRow("MOD(\"7\",TRUE)", 0d)]
    [DataRow("MOD(1E15,7)", 6d)]
    public void Mod_HasTheSignOfTheDivisor(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("MOD(1,0)", CellError.Div0)]
    [DataRow("MOD(0,0)", CellError.Div0)]
    [DataRow("MOD(1,B4)", CellError.Div0)]
    [DataRow("MOD(#N/A,0)", CellError.NA)]
    [DataRow("MOD(1,#NUM!)", CellError.Num)]
    [DataRow("MOD(\"x\",1)", CellError.Value)]
    public void Mod_GivesDivisionByZeroAndPropagatesErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // POWER, SQRT, EXP, LN, LOG, LOG10 and PI.

    [TestMethod]
    [DataRow("POWER(2,10)", 1024d)]
    [DataRow("POWER(2,-1)", 0.5d)]
    [DataRow("POWER(-2,3)", -8d)]
    [DataRow("POWER(4,0.5)", 2d)]
    [DataRow("POWER(0,3)", 0d)]
    [DataRow("POWER(7,0)", 1d)]
    [DataRow("POWER(\"3\",2)", 9d)]
    [DataRow("POWER(G2,H2)", 32d)]
    public void Power_RaisesTheNumber(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("POWER(0,0)", CellError.Num)]
    [DataRow("POWER(-8,0.5)", CellError.Num)]
    [DataRow("POWER(0,-1)", CellError.Div0)]
    [DataRow("POWER(10,400)", CellError.Num)]
    [DataRow("POWER(#N/A,#DIV/0!)", CellError.NA)]
    [DataRow("POWER(2,\"x\")", CellError.Value)]
    public void Power_GivesTheErrorsOfTheOperator(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    public void Power_AgreesWithTheCaretOperator()
    {
        foreach (string pair in new[] { "2,10", "0,0", "-8,0.5", "0,-1", "10,400", "-2,3" })
        {
            CellValue function = Eval("POWER(" + pair + ")");
            CellValue caret = Eval("(" + pair.Replace(",", ")^(", StringComparison.Ordinal) + ")");
            Assert.AreEqual(caret, function, pair);
        }
    }

    [TestMethod]
    [DataRow("SQRT(16)", 4d)]
    [DataRow("SQRT(2)", 1.4142135623730951d)]
    [DataRow("SQRT(0)", 0d)]
    [DataRow("SQRT(0.25)", 0.5d)]
    [DataRow("SQRT(\"9\")", 3d)]
    public void Sqrt_GivesTheSquareRoot(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("SQRT(-1)", CellError.Num)]
    [DataRow("SQRT(-0.0001)", CellError.Num)]
    [DataRow("SQRT(#N/A)", CellError.NA)]
    [DataRow("SQRT(\"x\")", CellError.Value)]
    public void Sqrt_RejectsNegativeNumbersAndPropagatesErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    [DataRow("EXP(0)", 1d)]
    [DataRow("EXP(1)", 2.718281828459045d)]
    [DataRow("EXP(-1)", 0.36787944117144233d)]
    [DataRow("EXP(2)", 7.38905609893065d)]
    [DataRow("EXP(LN(5))", 5d)]
    public void Exp_RaisesETo(string formula, double expected)
    {
        AssertNear(expected, formula);
    }

    [TestMethod]
    [DataRow("EXP(710)", CellError.Num)]
    [DataRow("EXP(1000)", CellError.Num)]
    [DataRow("EXP(\"x\")", CellError.Value)]
    [DataRow("EXP(#DIV/0!)", CellError.Div0)]
    public void Exp_ReportsOverflowAndErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    [DataRow("LN(1)", 0d)]
    [DataRow("LN(10)", 2.302585092994046d)]
    [DataRow("LN(2.718281828459045)", 1d)]
    [DataRow("LN(0.5)", -0.6931471805599453d)]
    public void Ln_GivesTheNaturalLogarithm(string formula, double expected)
    {
        if (expected == 0d)
        {
            AssertNumber(0d, formula);
        }
        else
        {
            AssertNear(expected, formula);
        }
    }

    [TestMethod]
    [DataRow("LN(0)", CellError.Num)]
    [DataRow("LN(-1)", CellError.Num)]
    [DataRow("LN(#N/A)", CellError.NA)]
    [DataRow("LN(\"x\")", CellError.Value)]
    public void Ln_RejectsNumbersNotAboveZero(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    [DataRow("LOG(100)", 2d)]
    [DataRow("LOG(1000)", 3d)]
    [DataRow("LOG(8,2)", 3d)]
    [DataRow("LOG(81,3)", 4d)]
    [DataRow("LOG(0.01)", -2d)]
    [DataRow("LOG(2.718281828459045,2.718281828459045)", 1d)]
    [DataRow("LOG(10,100)", 0.5d)]
    public void Log_GivesTheLogarithmInTheBase(string formula, double expected)
    {
        AssertNear(expected, formula);
    }

    [TestMethod]
    public void Log_OfOneIsZero()
    {
        AssertNumber(0d, "LOG(1)");
        AssertNumber(0d, "LOG(1,7)");
    }

    [TestMethod]
    [DataRow("LOG(0)", CellError.Num)]
    [DataRow("LOG(-5)", CellError.Num)]
    [DataRow("LOG(10,0)", CellError.Num)]
    [DataRow("LOG(10,-2)", CellError.Num)]
    [DataRow("LOG(8,)", CellError.Num)]
    [DataRow("LOG(10,1)", CellError.Div0)]
    [DataRow("LOG(0,1)", CellError.Num)]
    [DataRow("LOG(#N/A,0)", CellError.NA)]
    [DataRow("LOG(10,\"x\")", CellError.Value)]
    public void Log_ChecksTheDomainBeforeTheBase(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    [DataRow("LOG10(1000)", 3d)]
    [DataRow("LOG10(0.001)", -3d)]
    [DataRow("LOG10(1)", 0d)]
    [DataRow("LOG10(2)", 0.3010299956639812d)]
    public void Log10_GivesTheCommonLogarithm(string formula, double expected)
    {
        if (expected == 0d)
        {
            AssertNumber(0d, formula);
        }
        else
        {
            AssertNear(expected, formula);
        }
    }

    [TestMethod]
    [DataRow("LOG10(0)", CellError.Num)]
    [DataRow("LOG10(-1)", CellError.Num)]
    [DataRow("LOG10(#REF!)", CellError.Ref)]
    public void Log10_RejectsNumbersNotAboveZero(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    public void Pi_IsTheBinary64ValueNearestPi()
    {
        AssertNumber(3.141592653589793d, "PI()");
        AssertNumber(6.283185307179586d, "2*PI()");
        AssertNumber(3.1416d, "ROUND(PI(),4)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // PRODUCT.

    [TestMethod]
    [DataRow("PRODUCT(2,3,4)", 24d)]
    [DataRow("PRODUCT(G1:G3,2)", 12d)]
    [DataRow("PRODUCT(D1:D3)", 6000d)]
    [DataRow("PRODUCT(B1:B7)", 4d)]
    [DataRow("PRODUCT(B2:B4)", 0d)]
    [DataRow("PRODUCT(\"3\",TRUE,2)", 6d)]
    [DataRow("PRODUCT(5,)", 0d)]
    [DataRow("PRODUCT(D1:D3,G1:G3,H1:H3)", 4320000d)]
    [DataRow("PRODUCT({1,2;3,\"x\"})", 6d)]
    [DataRow("PRODUCT(-1,-1)", 1d)]
    public void Product_MultipliesTheNumbersOfSection6115(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("PRODUCT(\"abc\")", CellError.Value)]
    [DataRow("PRODUCT(1,#N/A)", CellError.NA)]
    [DataRow("PRODUCT(K1:K3)", CellError.Div0)]
    [DataRow("PRODUCT(1E200,1E200)", CellError.Num)]
    public void Product_PropagatesErrorsAndOverflow(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // SUMPRODUCT.

    [TestMethod]
    [DataRow("SUMPRODUCT(G1:G3,H1:H3)", 32d)]
    [DataRow("SUMPRODUCT(G1:G3)", 6d)]
    [DataRow("SUMPRODUCT(G1:G3,G1:G3,G1:G3)", 36d)]
    [DataRow("SUMPRODUCT(G1:G3,I1:I3)", 4d)]
    [DataRow("SUMPRODUCT({1,2;3,4},{5,6;7,8})", 70d)]
    [DataRow("SUMPRODUCT({1,2,3})", 6d)]
    [DataRow("SUMPRODUCT(G:G,H:H)", 32d)]
    [DataRow("SUMPRODUCT(G1:G5,H1:H5)", 32d)]
    [DataRow("SUMPRODUCT(2,3)", 6d)]
    [DataRow("SUMPRODUCT(G1:G3,{4;5;6})", 32d)]
    [DataRow("SUMPRODUCT(B1:B7,B1:B7)", 17d)]
    [DataRow("SUMPRODUCT(\"a\",3)", 0d)]
    [DataRow("SUMPRODUCT(Sheet2!B1:B2,Sheet2!B1:B2)", 10000d)]
    public void SumProduct_SumsTheElementWiseProducts(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("SUMPRODUCT(G1:G3,H1:H2)", CellError.Value)]
    [DataRow("SUMPRODUCT(G1:G3,H1:J1)", CellError.Value)]
    [DataRow("SUMPRODUCT({1,2},{1,2,3})", CellError.Value)]
    [DataRow("SUMPRODUCT(G1:G3,K1:K3)", CellError.Div0)]
    [DataRow("SUMPRODUCT(K1:K3,G1:G3)", CellError.Div0)]
    [DataRow("SUMPRODUCT({1,#N/A},{1,#NUM!})", CellError.NA)]
    [DataRow("SUMPRODUCT(#REF!,G1:G3)", CellError.Ref)]
    [DataRow("SUMPRODUCT(G1:G3,[1]Sheet1!A1:A3)", CellError.Name)]
    [DataRow("SUMPRODUCT(G1:G3,2)", CellError.Value)]
    [DataRow("SUMPRODUCT((G1:G3,H1:H3))", CellError.Value)]
    [DataRow("SUMPRODUCT(1E200,{1E200})", CellError.Num)]
    public void SumProduct_RejectsDifferentShapesAndPropagatesErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    public void SumProduct_ReadsMoreThanMaxCellsPositionsAsAValueError()
    {
        var options = new ChartWorkbookOptions { MaxCells = 2 };

        Assert.AreEqual(CellError.Value, Eval("SUMPRODUCT(G1:G3,H1:H3)", options: options).Error);
        Assert.AreEqual(5d, Eval("SUMPRODUCT(G1:G2,G1:G2)", options: options).Number);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // RAND and RANDBETWEEN.

    [TestMethod]
    public void Rand_GivesTheNumbersOfTheRandomSourceInOrder()
    {
        var source = new FakeRandom(0.25d, 0.5d, 0.125d);
        var context = new FunctionContext { RandomSource = source };

        Assert.AreEqual(0.25d, Eval("RAND()", context).Number);
        Assert.AreEqual(0.5d + 0.125d, Eval("RAND()+RAND()", context).Number);
        Assert.AreEqual(3, source.Drawn);
    }

    [TestMethod]
    public void Rand_DrawsOnlyWhenTheCallIsEvaluated()
    {
        var source = new FakeRandom(0.75d);
        var context = new FunctionContext { RandomSource = source };

        Assert.AreEqual(1d, Eval("IF(FALSE,RAND(),1)", context).Number);
        Assert.AreEqual(0, source.Drawn);
        Assert.AreEqual(0.75d, Eval("IF(TRUE,RAND(),1)", context).Number);
        Assert.AreEqual(1, source.Drawn);
    }

    [TestMethod]
    [DataRow(0d, "RANDBETWEEN(1,6)", 1d)]
    [DataRow(0.5d, "RANDBETWEEN(1,6)", 4d)]
    [DataRow(0.9999999999999999d, "RANDBETWEEN(1,6)", 6d)]
    [DataRow(0.5d, "RANDBETWEEN(-3,3)", 0d)]
    [DataRow(0.5d, "RANDBETWEEN(1.2,3.8)", 3d)]
    [DataRow(0.99d, "RANDBETWEEN(1.2,3.8)", 3d)]
    [DataRow(0d, "RANDBETWEEN(1.2,3.8)", 2d)]
    [DataRow(0.7d, "RANDBETWEEN(5,5)", 5d)]
    [DataRow(0.5d, "RANDBETWEEN(\"10\",TRUE+19)", 15d)]
    [DataRow(0.5d, "RANDBETWEEN(-10.5,-1.5)", -6d)]
    public void RandBetween_GivesBottomPlusTheFloorOfUTimesTheSpan(double u, string formula, double expected)
    {
        var context = new FunctionContext { RandomSource = new FakeRandom(u) };

        CellValue value = Eval(formula, context);

        Assert.AreEqual(CellValueKind.Number, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Number, formula);
    }

    [TestMethod]
    [DataRow("RANDBETWEEN(5,1)", CellError.Num)]
    [DataRow("RANDBETWEEN(1.5,1.9)", CellError.Num)]
    [DataRow("RANDBETWEEN(#N/A,1)", CellError.NA)]
    [DataRow("RANDBETWEEN(1,#DIV/0!)", CellError.Div0)]
    [DataRow("RANDBETWEEN(\"x\",1)", CellError.Value)]
    public void RandBetween_GivesErrorsAndStillDrawsOnce(string formula, CellError expected)
    {
        var source = new FakeRandom(0.5d, 0.5d);
        var context = new FunctionContext { RandomSource = source };

        CellValue value = Eval(formula, context);

        Assert.AreEqual(CellValueKind.Error, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Error, formula);
        Assert.AreEqual(1, source.Drawn, "the call position of later calls must not depend on the result");
    }

    [TestMethod]
    public void RandBetween_NestedCallsDrawInEvaluationOrder()
    {
        // The inner call is evaluated first (k = 0, u = 0.5: 10 + floor(0.5 * 1) = 10), then the outer one (k = 1, u = 0.25: 1 + floor(0.25 * 10) = 3).
        var source = new FakeRandom(0.5d, 0.25d);
        var context = new FunctionContext { RandomSource = source };

        Assert.AreEqual(3d, Eval("RANDBETWEEN(1,RANDBETWEEN(10,10))", context).Number);
        Assert.AreEqual(2, source.Drawn);
    }

    [TestMethod]
    public void RandAndRandBetween_WithoutARandomSourceAreHandledAsUnsupported()
    {
        var log = new UnsupportedFunctionLog(null);
        var context = new FunctionContext(log, CellValue.FromNumber(7d));

        CellValue rand = Eval("RAND()", context);
        CellValue between = Eval("RANDBETWEEN(1,6)", context);

        Assert.AreEqual(CellError.Name, rand.Error);
        Assert.AreEqual(CellError.Name, between.Error);
        Assert.IsTrue(context.UnsupportedMet);
        Assert.AreEqual(7d, context.ResolveResult(rand).Number, "the cell keeps its cached value");
        Assert.AreEqual("RAND,RANDBETWEEN", string.Join(",", log.Met));
    }

    [TestMethod]
    public void RandAndRandBetween_AreMarkedVolatileInTheTable()
    {
        Assert.IsTrue(FunctionTable.Describe(FormulaFunctionId.Rand).IsVolatile);
        Assert.IsTrue(FunctionTable.Describe(FormulaFunctionId.RandBetween).IsVolatile);
        Assert.IsFalse(FunctionTable.Describe(FormulaFunctionId.Pi).IsVolatile);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // The rounding helper.

    [TestMethod]
    [DataRow(2.675d, 2, true, 2.68d)]
    [DataRow(2.675d, 2, false, 2.67d)]
    [DataRow(-2.675d, 2, true, -2.68d)]
    [DataRow(-2.675d, 2, false, -2.67d)]
    [DataRow(123456789012345d, -3, true, 123456789013000d)]
    [DataRow(1234.5678d, 10, true, 1234.5678d)]
    [DataRow(1234.5678d, int.MaxValue, false, 1234.5678d)]
    [DataRow(1234.5678d, int.MinValue, true, double.PositiveInfinity)]
    [DataRow(1234.5678d, int.MinValue, false, 0d)]
    [DataRow(0d, 3, true, 0d)]
    public void RoundDirected_WorksOnTheDecimalDigits(double number, int places, bool away, double expected)
    {
        Assert.AreEqual(expected, MathFunctions.RoundDirected(number, places, away));
    }
}
