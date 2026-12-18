// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Functions;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Functions;

/// <summary>
/// Tests of the 10 P1 logical and information functions (T16.21.05, spec 16 FR-CHM-308, sections 6.11.8 and 6.12.7): each formula is parsed and
/// evaluated through the formula evaluator with the library's own function bindings. Unsupported functions leave a trace in the log, so the tests
/// use them to show which arguments were evaluated.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-308")]
public sealed class InformationFunctionTests
{
    // Sheet1: A1 5, A2 "text", A3 TRUE, A4 empty, A5 "" (empty text), A6 #N/A, A7 #DIV/0!, A8 10, A9 20.
    private static ChartWorkbook NewBook()
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default);
        Worksheet sheet = book.AddWorksheet("Sheet1");
        sheet.Store.SetValue(0, 0, CellValue.FromNumber(5));
        sheet.Store.SetValue(1, 0, CellValue.FromText("text"));
        sheet.Store.SetValue(2, 0, CellValue.FromBoolean(true));
        sheet.Store.SetValue(4, 0, CellValue.FromText(string.Empty));
        sheet.Store.SetValue(5, 0, CellValue.FromError(CellError.NA));
        sheet.Store.SetValue(6, 0, CellValue.FromError(CellError.Div0));
        sheet.Store.SetValue(7, 0, CellValue.FromNumber(10));
        sheet.Store.SetValue(8, 0, CellValue.FromNumber(20));
        return book;
    }

    // The formula cell is J20 (row 19, column 9) unless a test says otherwise: it lines up with none of the cells of the layout.
    private static CellValue Eval(string formula, int row = 19, UnsupportedFunctionLog? log = null)
    {
        ChartWorkbook book = NewBook();
        var evaluator = new FormulaEvaluator(new ReferenceResolver(book, book.Worksheets[0]), (row, 9), new FunctionDispatcher(new FunctionContext(log)));
        return evaluator.EvaluateResult(FormulaParser.Parse(formula, FormulaParseContext.CellFormula, book.Options));
    }

    private static void AssertNumber(double expected, string formula, int row = 19)
    {
        CellValue value = Eval(formula, row);
        Assert.AreEqual(CellValueKind.Number, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Number, formula);
    }

    private static void AssertText(string expected, string formula)
    {
        CellValue value = Eval(formula);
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
    public void Register_BindsTheTenLogicalAndInformationFunctions()
    {
        var bindings = new FunctionBindings();
        InformationFunctions.Register(bindings);

        for (FormulaFunctionId id = FormulaFunctionId.IfError; id <= FormulaFunctionId.Na; id++)
        {
            Assert.IsNotNull(bindings.Get(id), id.ToString());
            Assert.IsNotNull(FunctionBindings.Default.Get(id), id.ToString());
        }

        Assert.IsNull(bindings.Get(FormulaFunctionId.Text), "only the logical and information functions are bound by Register");
        Assert.Throws<ArgumentNullException>(() => InformationFunctions.Register(null!));
    }

    [TestMethod]
    [DataRow("IFERROR(1)")]
    [DataRow("IFNA(1,2,3)")]
    [DataRow("ISBLANK()")]
    [DataRow("ISNUMBER(1,2)")]
    [DataRow("ISERR()")]
    [DataRow("NA(1)")]
    public void ArgumentCountsOutsideTheTableAreValueErrors(string formula)
    {
        AssertError(CellError.Value, formula);
    }

    [TestMethod]
    public void TheFunctionsAreNotReportedAsUnsupported()
    {
        var log = new UnsupportedFunctionLog(null);

        Eval("IFERROR(IFNA(A6,1),2)+ISNUMBER(A1)*1+ISBLANK(A4)*1", log: log);

        Assert.IsEmpty(log.Met);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // IFERROR.

    [TestMethod]
    [DataRow("IFERROR(A1,99)", 5d)]
    [DataRow("IFERROR(A6,99)", 99d)]
    [DataRow("IFERROR(A7,0)", 0d)]
    [DataRow("IFERROR(1/0,7)", 7d)]
    [DataRow("IFERROR(A6,A1)", 5d)]
    [DataRow("IFERROR(A6,)", 0d)]
    [DataRow("IFERROR(A4,9)", 0d)]
    [DataRow("IFERROR(#REF!,3)", 3d)]
    [DataRow("IFERROR(IFERROR(A6,A7),4)", 4d)]
    [DataRow("IFERROR(VALUE(\"x\"),VALUE(\"3\"))", 3d)]
    public void IfError_ReturnsTheValueOrTheFallback(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void IfError_ReturnsTextBooleansAndErrorsOfTheFallbackAsTheyAre()
    {
        AssertText("x", "IFERROR(A6,\"x\")");
        AssertText("text", "IFERROR(A2,\"x\")");
        AssertBoolean(true, "IFERROR(A3,FALSE)");
        AssertError(CellError.Div0, "IFERROR(A6,A7)");
        AssertError(CellError.NA, "IFERROR(NA(),NA())");
    }

    [TestMethod]
    public void IfError_ARangeThatImplicitIntersectionCanReduceStaysAReference()
    {
        // In row 8, A8:A9 reduces to A8 (10), which is no error, so the range itself is the result and SUM reads both cells.
        AssertNumber(30, "SUM(IFERROR(A8:A9,0))", 7);
        AssertNumber(0, "SUM(IFERROR(A8:A9,0))");
    }

    [TestMethod]
    public void IfError_EvaluatesTheFallbackOnlyWhenTheValueIsAnError()
    {
        var kept = new UnsupportedFunctionLog(null);
        var taken = new UnsupportedFunctionLog(null);

        Eval("IFERROR(A1,WEBSERVICE(\"x\"))", log: kept);
        Eval("IFERROR(A6,WEBSERVICE(\"x\"))", log: taken);

        Assert.IsEmpty(kept.Met, "the fallback is not evaluated when the value is no error");
        Assert.AreEqual("WEBSERVICE", string.Join(",", taken.Met));
        AssertNumber(5, "IFERROR(A1,1/0)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // IFNA.

    [TestMethod]
    [DataRow("IFNA(A1,99)", 5d)]
    [DataRow("IFNA(A6,99)", 99d)]
    [DataRow("IFNA(NA(),0)", 0d)]
    [DataRow("IFNA(A6,)", 0d)]
    [DataRow("IFNA(A8,1)", 10d)]
    [DataRow("IFNA(IFNA(A6,A6),4)", 4d)]
    public void IfNa_CatchesOnlyNotAvailable(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void IfNa_OtherErrorsPassThrough()
    {
        AssertError(CellError.Div0, "IFNA(A7,99)");
        AssertError(CellError.Value, "IFNA(1+\"x\",99)");
        AssertError(CellError.Ref, "IFNA(#REF!,99)");
        AssertError(CellError.Div0, "IFNA(IFNA(A7,3),4)");
        AssertText("fallback", "IFNA(A6,\"fallback\")");
    }

    [TestMethod]
    public void IfNa_EvaluatesTheFallbackOnlyWhenTheValueIsNotAvailable()
    {
        var other = new UnsupportedFunctionLog(null);
        var notAvailable = new UnsupportedFunctionLog(null);

        Eval("IFNA(A7,WEBSERVICE(\"x\"))", log: other);
        Eval("IFNA(A6,WEBSERVICE(\"x\"))", log: notAvailable);

        Assert.IsEmpty(other.Met, "the fallback is not evaluated for an error that is not #N/A");
        Assert.AreEqual("WEBSERVICE", string.Join(",", notAvailable.Met));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // The type tests.

    [TestMethod]
    [DataRow("ISBLANK(A4)", true)]
    [DataRow("ISBLANK(A5)", false)]
    [DataRow("ISBLANK(A1)", false)]
    [DataRow("ISBLANK(A6)", false)]
    [DataRow("ISBLANK(\"\")", false)]
    [DataRow("ISBLANK(B1)", true)]
    [DataRow("ISBLANK(A3)", false)]
    public void IsBlank_IsTrueOnlyForAnEmptyCell(string formula, bool expected)
    {
        AssertBoolean(expected, formula);
    }

    [TestMethod]
    [DataRow("ISNUMBER(A1)", true)]
    [DataRow("ISNUMBER(5)", true)]
    [DataRow("ISNUMBER(\"5\")", false)]
    [DataRow("ISNUMBER(A3)", false)]
    [DataRow("ISNUMBER(A4)", false)]
    [DataRow("ISNUMBER(A6)", false)]
    [DataRow("ISNUMBER(NA())", false)]
    public void IsNumber_TestsTheTypeWithoutCoercion(string formula, bool expected)
    {
        AssertBoolean(expected, formula);
    }

    [TestMethod]
    [DataRow("ISTEXT(A2)", true)]
    [DataRow("ISTEXT(A5)", true)]
    [DataRow("ISTEXT(\"1\")", true)]
    [DataRow("ISTEXT(A1)", false)]
    [DataRow("ISTEXT(A4)", false)]
    [DataRow("ISTEXT(A6)", false)]
    [DataRow("ISTEXT(A3)", false)]
    public void IsText_TestsTheTypeWithoutCoercion(string formula, bool expected)
    {
        AssertBoolean(expected, formula);
    }

    [TestMethod]
    [DataRow("ISLOGICAL(A3)", true)]
    [DataRow("ISLOGICAL(TRUE)", true)]
    [DataRow("ISLOGICAL(1>2)", true)]
    [DataRow("ISLOGICAL(1)", false)]
    [DataRow("ISLOGICAL(\"TRUE\")", false)]
    [DataRow("ISLOGICAL(A4)", false)]
    [DataRow("ISLOGICAL(A6)", false)]
    public void IsLogical_TestsTheTypeWithoutCoercion(string formula, bool expected)
    {
        AssertBoolean(expected, formula);
    }

    [TestMethod]
    [DataRow("ISERROR(A6)", true)]
    [DataRow("ISERROR(A7)", true)]
    [DataRow("ISERROR(1/0)", true)]
    [DataRow("ISERROR(#REF!)", true)]
    [DataRow("ISERROR(A1)", false)]
    [DataRow("ISERROR(A2)", false)]
    [DataRow("ISERROR(A4)", false)]
    public void IsError_IsTrueForEveryError(string formula, bool expected)
    {
        AssertBoolean(expected, formula);
    }

    [TestMethod]
    [DataRow("ISERR(A6)", false)]
    [DataRow("ISERR(A7)", true)]
    [DataRow("ISERR(#VALUE!)", true)]
    [DataRow("ISERR(NA())", false)]
    [DataRow("ISERR(A1)", false)]
    [DataRow("ISERR(#REF!)", true)]
    public void IsErr_IsTrueForEveryErrorButNotAvailable(string formula, bool expected)
    {
        AssertBoolean(expected, formula);
    }

    [TestMethod]
    [DataRow("ISNA(A6)", true)]
    [DataRow("ISNA(A7)", false)]
    [DataRow("ISNA(NA())", true)]
    [DataRow("ISNA(A1)", false)]
    [DataRow("ISNA(#N/A)", true)]
    [DataRow("ISNA(\"#N/A\")", false)]
    public void IsNa_IsTrueOnlyForNotAvailable(string formula, bool expected)
    {
        AssertBoolean(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // NA.

    [TestMethod]
    public void Na_GivesNotAvailable()
    {
        AssertError(CellError.NA, "NA()");
        AssertError(CellError.NA, "1+NA()");
        AssertError(CellError.NA, "SUM(1,NA())");
        AssertText("ok", "IFERROR(NA(),\"ok\")");
    }
}
