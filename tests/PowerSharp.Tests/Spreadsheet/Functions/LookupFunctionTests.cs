// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Functions;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Functions;

/// <summary>
/// Tests of the nine P1 lookup and reference functions (T16.21.07, spec 16 FR-CHM-310, section 6.11.8): each formula is parsed and evaluated through
/// the formula evaluator with the library's own function bindings. Expected values are worked out by hand from the table of section 6.11.8 and, for
/// approximate matching on unsorted data, by stepping the binary search that the remarks of <c>LookupFunctions</c> define.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-310")]
public sealed class LookupFunctionTests
{
    // Sheet1 (columns A to U; row numbers are one-based as in a formula):
    //   A1:A5  10 20 30 40 50 (ascending)         B1:B5  apple, Banana, cherry, date, elder (ascending text)
    //   C1:C5  5 4 3 2 1 (descending)             D1:D5  30 10 50 20 40 (unsorted)
    //   F1:F5  10, empty, 30, "x", 50             H1:I4  1/"one", 3/"three", 5/"five", 7/(empty)
    //   M1:P3  10 20 30 40 / w x y z / 1 2 3 4    R1:R3  FALSE, TRUE, TRUE      U1  #DIV/0!
    private static ChartWorkbook NewBook()
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default);
        Worksheet sheet = book.AddWorksheet("Sheet1");
        string[] words = ["apple", "Banana", "cherry", "date", "elder"];
        double[] unsorted = [30, 10, 50, 20, 40];
        for (int row = 0; row < 5; row++)
        {
            sheet.Store.SetValue(row, 0, CellValue.FromNumber((row + 1) * 10));
            sheet.Store.SetValue(row, 1, CellValue.FromText(words[row]));
            sheet.Store.SetValue(row, 2, CellValue.FromNumber(5 - row));
            sheet.Store.SetValue(row, 3, CellValue.FromNumber(unsorted[row]));
        }

        sheet.Store.SetValue(0, 5, CellValue.FromNumber(10));
        sheet.Store.SetValue(2, 5, CellValue.FromNumber(30));
        sheet.Store.SetValue(3, 5, CellValue.FromText("x"));
        sheet.Store.SetValue(4, 5, CellValue.FromNumber(50));
        string[] names = ["one", "three", "five"];
        for (int row = 0; row < 4; row++)
        {
            sheet.Store.SetValue(row, 7, CellValue.FromNumber((row * 2) + 1));
            if (row < 3)
            {
                sheet.Store.SetValue(row, 8, CellValue.FromText(names[row]));
            }
        }

        for (int column = 0; column < 4; column++)
        {
            sheet.Store.SetValue(0, 12 + column, CellValue.FromNumber((column + 1) * 10));
            sheet.Store.SetValue(1, 12 + column, CellValue.FromText("wxyz"[column].ToString()));
            sheet.Store.SetValue(2, 12 + column, CellValue.FromNumber(column + 1));
        }

        sheet.Store.SetValue(0, 17, CellValue.FromBoolean(false));
        sheet.Store.SetValue(1, 17, CellValue.FromBoolean(true));
        sheet.Store.SetValue(2, 17, CellValue.FromBoolean(true));
        sheet.Store.SetValue(0, 20, CellValue.FromError(CellError.Div0));
        return book;
    }

    // The formula cell is J20 (row 19, column 9) unless a test says otherwise: it lines up with none of the ranges of the layout.
    private static CellValue Eval(string formula, int row = 19, int column = 9, UnsupportedFunctionLog? log = null, bool hasCell = true)
    {
        ChartWorkbook book = NewBook();
        var context = new FunctionContext(log);
        (int Row, int Column)? cell = hasCell ? (row, column) : null;
        var evaluator = new FormulaEvaluator(new ReferenceResolver(book, book.Worksheets[0]), cell, new FunctionDispatcher(context));
        return evaluator.EvaluateResult(FormulaParser.Parse(formula, FormulaParseContext.CellFormula, book.Options));
    }

    private static void AssertNumber(double expected, string formula)
    {
        CellValue value = Eval(formula);
        Assert.AreEqual(CellValueKind.Number, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Number, formula);
    }

    private static void AssertText(string expected, string formula)
    {
        CellValue value = Eval(formula);
        Assert.AreEqual(CellValueKind.Text, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Text, formula);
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
    public void Register_BindsTheNineLookupFunctions()
    {
        for (FormulaFunctionId id = FormulaFunctionId.Index; id <= FormulaFunctionId.Columns; id++)
        {
            Assert.IsNotNull(FunctionBindings.Default.Get(id), id.ToString());
        }

        var bindings = new FunctionBindings();
        LookupFunctions.Register(bindings);
        Assert.IsNotNull(bindings.Get(FormulaFunctionId.Choose));
        Assert.IsNull(bindings.Get(FormulaFunctionId.Sum), "only the lookup functions are bound by Register");
        Assert.Throws<ArgumentNullException>(() => LookupFunctions.Register(null!));
    }

    [TestMethod]
    public void LookupFunctions_AreNotReportedAsUnsupported()
    {
        var log = new UnsupportedFunctionLog(null);

        CellValue value = Eval("INDEX(A1:A5,2)+MATCH(30,A1:A5,0)+ROWS(A1:A5)", log: log);

        Assert.AreEqual(28d, value.Number);
        Assert.IsEmpty(log.Met);
    }

    [TestMethod]
    [DataRow("INDEX(A1:A5)")]
    [DataRow("INDEX(A1:A5,1,1,1,1)")]
    [DataRow("MATCH(1)")]
    [DataRow("MATCH(1,A1:A5,0,0)")]
    [DataRow("VLOOKUP(1,A1:B5)")]
    [DataRow("VLOOKUP(1,A1:B5,2,TRUE,1)")]
    [DataRow("HLOOKUP(1,A1:B5)")]
    [DataRow("CHOOSE(1)")]
    [DataRow("ROW(A1,A2)")]
    [DataRow("COLUMN(A1,A2)")]
    [DataRow("ROWS()")]
    [DataRow("COLUMNS(A1,A2)")]
    public void ArgumentCountsOutsideTheRangeAreValueErrors(string formula)
    {
        AssertError(CellError.Value, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // INDEX.

    [TestMethod]
    [DataRow("INDEX(A1:A5,3)", 30d)]
    [DataRow("INDEX(A1:D5,2,4)", 10d)]
    [DataRow("INDEX(A1:D5,5,3)", 1d)]
    [DataRow("INDEX(M1:P1,3)", 30d)]
    [DataRow("INDEX(M1:P3,3,2)", 2d)]
    [DataRow("INDEX(A1:A5,2.9)", 20d)]
    [DataRow("INDEX(A:A,4)", 40d)]
    [DataRow("INDEX({1,2;3,4},2,1)", 3d)]
    [DataRow("INDEX({1,2;3,4},2,2)", 4d)]
    [DataRow("INDEX({5,6,7},2)", 6d)]
    [DataRow("INDEX({5,6,7},1,3)", 7d)]
    [DataRow("INDEX(7,1,1)", 7d)]
    [DataRow("INDEX((A1:A2,C1:C3),2,1,2)", 4d)]
    [DataRow("INDEX((A1:A2,C1:C3),2,1,1)", 20d)]
    [DataRow("INDEX((A1:A2,C1:C3),1,1)", 10d)]
    public void Index_ReadsOneElement(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void Index_ReadsTextAndEmptyElements()
    {
        AssertText("Banana", "INDEX(B1:B5,2)");
        AssertText("x", "INDEX(F1:F5,4)");

        // An empty cell stays empty through the reference: concatenation sees empty text, the result of a cell reads as 0.
        AssertText("|", "INDEX(F1:F5,2)&\"|\"");
        AssertNumber(0, "INDEX(F1:F5,2)");
    }

    [TestMethod]
    [DataRow("SUM(A1:INDEX(A:A,3))", 60d)]
    [DataRow("SUM(INDEX(A1:A5,2):INDEX(A1:A5,4))", 90d)]
    [DataRow("SUM(INDEX(A1:D5,0,1))", 150d)]
    [DataRow("SUM(INDEX(A1:D5,2,0))", 34d)]
    [DataRow("COUNT(INDEX(A:A,0))", 5d)]
    [DataRow("SUM(INDEX(A1:D5,0,0))", 315d)]
    [DataRow("ROW(INDEX(A1:A5,4))", 4d)]
    [DataRow("COLUMN(INDEX(M1:P1,3))", 15d)]
    [DataRow("ROWS(INDEX(A1:D5,0,2))", 5d)]
    [DataRow("COLUMNS(INDEX(A1:D5,2,0))", 4d)]
    [DataRow("SUM(INDEX(C1:C5,2):C5)", 10d)]
    public void Index_ReturnsAReferenceForAReferenceArgument(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("SUM(INDEX({1,2;3,4},0,2))", 6d)]
    [DataRow("SUM(INDEX({1,2;3,4},2,0))", 7d)]
    [DataRow("ROWS(INDEX({1,2;3,4},0,1))", 2d)]
    [DataRow("COLUMNS(INDEX({1,2;3,4},1,0))", 2d)]
    public void Index_ReturnsAnArrayForAnArrayArgument(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("INDEX(A1:A5,6)", CellError.Ref)]
    [DataRow("INDEX(A1:D5,1,5)", CellError.Ref)]
    [DataRow("INDEX(M1:P1,5)", CellError.Ref)]
    [DataRow("INDEX(A1:A5,1,1,2)", CellError.Ref)]
    [DataRow("INDEX(A1:A5,1,1,0)", CellError.Ref)]
    [DataRow("INDEX({1,2},1,3)", CellError.Ref)]
    [DataRow("INDEX(5,2,1)", CellError.Ref)]
    [DataRow("INDEX(A1:A5,-1)", CellError.Value)]
    [DataRow("INDEX(A1:A5,1,-1)", CellError.Value)]
    [DataRow("INDEX(A1:A5,\"x\")", CellError.Value)]
    [DataRow("INDEX(U1,1)", CellError.Div0)]
    [DataRow("INDEX(A1:A5,U1)", CellError.Div0)]
    [DataRow("INDEX(#N/A,1)", CellError.NA)]
    public void Index_ReportsErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // MATCH.

    [TestMethod]
    [DataRow("MATCH(30,A1:A5,0)", 3d)]
    [DataRow("MATCH(50,A1:A5,0)", 5d)]
    [DataRow("MATCH(30,M1:P1,0)", 3d)]
    [DataRow("MATCH(40,A:A,0)", 4d)]
    [DataRow("MATCH(2,{1,2,3},0)", 2d)]
    [DataRow("MATCH(0,{1,0,2},0)", 2d)]
    [DataRow("MATCH(Z1,{1,0,2},0)", 2d)]
    [DataRow("MATCH(3,{1;2;3},0)", 3d)]
    [DataRow("MATCH(30,A1:A5,)", 3d)]
    [DataRow("MATCH(TRUE,R1:R3,0)", 2d)]
    [DataRow("MATCH(FALSE,R1:R3,0)", 1d)]
    [DataRow("MATCH(30.0000000000000001,A1:A5,0)", 3d)]
    public void Match_ExactMatchOfNumbersAndBooleans(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("MATCH(\"cherry\",B1:B5,0)", 3d)]
    [DataRow("MATCH(\"BANANA\",B1:B5,0)", 2d)]
    [DataRow("MATCH(\"c*\",B1:B5,0)", 3d)]
    [DataRow("MATCH(\"?ate\",B1:B5,0)", 4d)]
    [DataRow("MATCH(\"*an*\",B1:B5,0)", 2d)]
    [DataRow("MATCH(\"*\",B1:B5,0)", 1d)]
    [DataRow("MATCH(\"E?DER\",B1:B5,0)", 5d)]
    public void Match_ExactMatchOfTextUsesWildcards(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("MATCH(\"zzz\",B1:B5,0)")]
    [DataRow("MATCH(\"~*\",B1:B5,0)")]
    [DataRow("MATCH(\"c~*\",B1:B5,0)")]
    [DataRow("MATCH(\"10\",A1:A5,0)")]
    [DataRow("MATCH(10,B1:B5,0)")]
    [DataRow("MATCH(25,A1:A5,0)")]
    [DataRow("MATCH(Z1,A1:A5,0)")]
    [DataRow("MATCH(TRUE,A1:A5,0)")]
    [DataRow("MATCH(30,U1,0)")]
    [DataRow("MATCH(30,A1:D5,0)")]
    public void Match_NotFoundIsNotAvailable(string formula)
    {
        AssertError(CellError.NA, formula);
    }

    [TestMethod]
    [DataRow("MATCH(35,A1:A5,1)", 3d)]
    [DataRow("MATCH(35,A1:A5)", 3d)]
    [DataRow("MATCH(30,A1:A5,1)", 3d)]
    [DataRow("MATCH(60,A1:A5,1)", 5d)]
    [DataRow("MATCH(10,A1:A5,2)", 1d)]
    [DataRow("MATCH(35,A:A,1)", 3d)]
    [DataRow("MATCH(35,M1:P1,1)", 3d)]
    [DataRow("MATCH(\"c\",B1:B5,1)", 2d)]
    [DataRow("MATCH(\"cherry\",B1:B5,1)", 3d)]
    [DataRow("MATCH(3.5,C1:C5,-1)", 2d)]
    [DataRow("MATCH(3,C1:C5,-1)", 3d)]
    [DataRow("MATCH(0,C1:C5,-1)", 5d)]
    [DataRow("MATCH(3.5,C1:C5,-2)", 2d)]
    [DataRow("MATCH(2,{1;2;2;3},1)", 3d)]
    public void Match_ApproximateMatchOnSortedData(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("MATCH(5,A1:A5,1)")]
    [DataRow("MATCH(6,C1:C5,-1)")]
    [DataRow("MATCH(\"a\",B1:B5,1)")]
    [DataRow("MATCH(\"x\",A1:A5,1)")]
    public void Match_ApproximateMatchWithoutCandidateIsNotAvailable(string formula)
    {
        AssertError(CellError.NA, formula);
    }

    [TestMethod]
    [DataRow("MATCH(35,D1:D5,1)", 2d)]
    [DataRow("MATCH(45,D1:D5,1)", 2d)]
    [DataRow("MATCH(60,D1:D5,1)", 5d)]
    [DataRow("MATCH(15,D1:D5,-1)", 5d)]
    public void Match_ApproximateMatchOnUnsortedDataIsDeterministic(string formula, double expected)
    {
        // D1:D5 is 30, 10, 50, 20, 40; stepping the search by hand: for 35 and 45 the middle is 50 (too large, go left), then 30 (a candidate) and
        // 10 (a candidate, the last one), so the position is 2; for 60 every middle (50, 20, 40) is a candidate and the search ends on position
        // 5; for 15 in descending order a candidate is at least 15, and the middles 50, 20 and 40 are all candidates, so it ends on position 5.
        AssertNumber(expected, formula);
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void Match_ApproximateMatchOnUnsortedDataCanMissAValue()
    {
        // 25 is between 20 and 30, but the search goes left at the middle 50 and then at 30, so it finds no candidate: #N/A, as on every run.
        AssertError(CellError.NA, "MATCH(25,D1:D5,1)");
        AssertError(CellError.NA, "MATCH(25,D1:D5,1)");
    }

    [TestMethod]
    [DataRow("MATCH(35,F1:F5,1)", 3d)]
    [DataRow("MATCH(50,F1:F5,1)", 5d)]
    [DataRow("MATCH(20,F1:F5,1)", 1d)]
    [DataRow("MATCH(35,F1:F6,1)", 3d)]
    public void Match_ApproximateMatchSkipsEmptyCellsAndOtherTypes(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void Match_ApproximateMatchOfTheSmallestIsNotAvailable()
    {
        AssertError(CellError.NA, "MATCH(5,F1:F5,1)");
    }

    [TestMethod]
    [DataRow("MATCH(U1,A1:A5,0)", CellError.Div0)]
    [DataRow("MATCH(30,A1:A5,\"x\")", CellError.Value)]
    [DataRow("MATCH(30,A1:A5,U1)", CellError.Div0)]
    [DataRow("MATCH(30,(A1:A2,A4:A5),0)", CellError.Value)]
    [DataRow("MATCH(#REF!,A1:A5,0)", CellError.Ref)]
    public void Match_ReportsErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // VLOOKUP.

    [TestMethod]
    [DataRow("VLOOKUP(40,A1:C5,3,FALSE)", 2d)]
    [DataRow("VLOOKUP(35,A1:C5,3)", 3d)]
    [DataRow("VLOOKUP(35,A1:C5,3,TRUE)", 3d)]
    [DataRow("VLOOKUP(30,A1:D5,4,0)", 50d)]
    [DataRow("VLOOKUP(60,A1:C5,3,TRUE)", 1d)]
    [DataRow("VLOOKUP(3,H1:I4,1,)", 3d)]
    [DataRow("VLOOKUP(35,D1:D5,1)", 10d)]
    [DataRow("VLOOKUP(2,{1,10;2,20;2,30;3,40},2)", 30d)]
    [DataRow("VLOOKUP(2,{1,10;2,20;2,30;3,40},2,FALSE)", 20d)]
    [DataRow("VLOOKUP(\"c*\",B1:C5,2,FALSE)", 3d)]
    [DataRow("VLOOKUP(\"DATE\",B1:D5,3,0)", 20d)]
    [DataRow("VLOOKUP(40,A:C,3,FALSE)", 2d)]
    public void VLookup_ReturnsTheValueOfTheMatchingRow(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("VLOOKUP(30,A1:B5,2,FALSE)", "cherry")]
    [DataRow("VLOOKUP(35,A1:B5,2)", "cherry")]
    [DataRow("VLOOKUP(4,H1:I4,2,TRUE)", "three")]
    [DataRow("VLOOKUP(3,H1:I4,2,)", "three")]
    [DataRow("VLOOKUP(3,H1:I4,2.9,FALSE)", "three")]
    [DataRow("VLOOKUP(40,A:B,2,FALSE)", "date")]
    [DataRow("VLOOKUP(7,H1:I4,2,FALSE)&\"x\"", "x")]
    public void VLookup_ReturnsTextAndEmptyValues(string formula, string expected)
    {
        AssertText(expected, formula);
    }

    [TestMethod]
    [DataRow("VLOOKUP(5,A1:B5,2)", CellError.NA)]
    [DataRow("VLOOKUP(25,A1:B5,2,FALSE)", CellError.NA)]
    [DataRow("VLOOKUP(4,H1:I4,2,)", CellError.NA)]
    [DataRow("VLOOKUP(\"zz\",B1:C5,2,FALSE)", CellError.NA)]
    [DataRow("VLOOKUP(30,A1:B5,3,FALSE)", CellError.Ref)]
    [DataRow("VLOOKUP(99,A1:B5,3,FALSE)", CellError.Ref)]
    [DataRow("VLOOKUP(30,A1:B5,0,FALSE)", CellError.Value)]
    [DataRow("VLOOKUP(99,A1:B5,0.5,FALSE)", CellError.Value)]
    [DataRow("VLOOKUP(30,A1:B5,\"x\",FALSE)", CellError.Value)]
    [DataRow("VLOOKUP(30,A1:B5,2,\"x\")", CellError.Value)]
    [DataRow("VLOOKUP(U1,A1:B5,2,FALSE)", CellError.Div0)]
    [DataRow("VLOOKUP(30,U1,1,FALSE)", CellError.NA)]
    [DataRow("VLOOKUP(40.7,A1:C5,3.9,FALSE)", CellError.NA)]
    [DataRow("VLOOKUP(30,(A1:B2,A4:B5),2,FALSE)", CellError.Value)]
    public void VLookup_ReportsErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // HLOOKUP.

    [TestMethod]
    [DataRow("HLOOKUP(30,M1:P3,3,FALSE)", 3d)]
    [DataRow("HLOOKUP(35,M1:P3,3)", 3d)]
    [DataRow("HLOOKUP(35,M1:P3,1,TRUE)", 30d)]
    [DataRow("HLOOKUP(40,M1:P3,1,0)", 40d)]
    [DataRow("HLOOKUP(99,M1:P3,3,TRUE)", 4d)]
    [DataRow("HLOOKUP(\"b\",{\"a\",\"b\",\"c\";1,2,3},2,FALSE)", 2d)]
    [DataRow("HLOOKUP(20,M1:P3,3.5,FALSE)", 2d)]
    public void HLookup_ReturnsTheValueOfTheMatchingColumn(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("HLOOKUP(30,M1:P3,2,FALSE)", "y")]
    [DataRow("HLOOKUP(25,M1:P3,2)", "x")]
    [DataRow("HLOOKUP(10,M1:P3,2,TRUE)", "w")]
    public void HLookup_ReturnsText(string formula, string expected)
    {
        AssertText(expected, formula);
    }

    [TestMethod]
    [DataRow("HLOOKUP(5,M1:P3,2)", CellError.NA)]
    [DataRow("HLOOKUP(25,M1:P3,2,FALSE)", CellError.NA)]
    [DataRow("HLOOKUP(30,M1:P3,4,FALSE)", CellError.Ref)]
    [DataRow("HLOOKUP(30,M1:P3,0,FALSE)", CellError.Value)]
    [DataRow("HLOOKUP(U1,M1:P3,2,FALSE)", CellError.Div0)]
    [DataRow("HLOOKUP(30,M1:P3,\"x\")", CellError.Value)]
    public void HLookup_ReportsErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // CHOOSE.

    [TestMethod]
    [DataRow("CHOOSE(1,10,20,30)", 10d)]
    [DataRow("CHOOSE(3,10,20,30)", 30d)]
    [DataRow("CHOOSE(2.9,10,20,30)", 20d)]
    [DataRow("CHOOSE(\"2\",10,20,30)", 20d)]
    [DataRow("CHOOSE(2,1,)", 0d)]
    [DataRow("SUM(CHOOSE(2,A1:A2,A3:A5))", 120d)]
    [DataRow("SUM(CHOOSE(1,A1:A2,A3:A5))", 30d)]
    [DataRow("SUM(CHOOSE(2,A1:A2,A3:A5):A5)", 120d)]
    [DataRow("CHOOSE(1,5,1/0)", 5d)]
    public void Choose_ReturnsTheChosenValue(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void Choose_ReturnsTextAndReferences()
    {
        AssertText("b", "CHOOSE(2,\"a\",\"b\",\"c\")");
        AssertNumber(2, "ROW(CHOOSE(2,A1,A2,A3))");
        AssertNumber(3, "COLUMN(CHOOSE(2,A1,C1,E1))");
    }

    [TestMethod]
    [DataRow("CHOOSE(0,1,2)", CellError.Value)]
    [DataRow("CHOOSE(-1,1,2)", CellError.Value)]
    [DataRow("CHOOSE(3,1,2)", CellError.Value)]
    [DataRow("CHOOSE(0.9,1,2)", CellError.Value)]
    [DataRow("CHOOSE(\"x\",1,2)", CellError.Value)]
    [DataRow("CHOOSE(U1,1,2)", CellError.Div0)]
    [DataRow("CHOOSE(1,#N/A,2)", CellError.NA)]
    public void Choose_ReportsErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    public void Choose_EvaluatesOnlyTheChosenValue()
    {
        // An unsupported function is recorded when its call is evaluated, so the log shows which arguments were evaluated.
        var untouched = new UnsupportedFunctionLog(null);
        Assert.AreEqual(5d, Eval("CHOOSE(1,5,NOSUCHFUNCTION(1),NOSUCHFUNCTION(2))", log: untouched).Number);
        Assert.IsEmpty(untouched.Met);

        var chosen = new UnsupportedFunctionLog(null);
        CellValue value = Eval("CHOOSE(2,5,NOSUCHFUNCTION(1),NOSUCHFUNCTION(2))", log: chosen);
        Assert.AreEqual(CellValueKind.Error, value.Kind);
        Assert.AreEqual(1, chosen.Met.Count);
        Assert.AreEqual("NOSUCHFUNCTION", chosen.Met[0]);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // ROW, COLUMN, ROWS and COLUMNS.

    [TestMethod]
    [DataRow("ROW()", 20d)]
    [DataRow("COLUMN()", 10d)]
    [DataRow("ROW(C7)", 7d)]
    [DataRow("COLUMN(C7)", 3d)]
    [DataRow("ROW(B2:D4)", 2d)]
    [DataRow("COLUMN(B2:D4)", 2d)]
    [DataRow("ROW(A:A)", 1d)]
    [DataRow("COLUMN(C:D)", 3d)]
    [DataRow("ROW(5:6)", 5d)]
    [DataRow("COLUMN(5:6)", 1d)]
    [DataRow("ROW((B2:B3,D5))", 2d)]
    [DataRow("COLUMN((D5,B2:B3))", 4d)]
    [DataRow("ROW($A$9)", 9d)]
    [DataRow("COLUMN(XFD1)", 16384d)]
    [DataRow("ROW(Sheet1!B3)+COLUMN(Sheet1!B3)", 5d)]
    public void RowAndColumn_ReadTheReferenceOrTheFormulaCell(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void RowAndColumn_WithoutArgumentUseTheFormulaCell()
    {
        Assert.AreEqual(5d, Eval("ROW()", row: 4, column: 2).Number);
        Assert.AreEqual(3d, Eval("COLUMN()", row: 4, column: 2).Number);
        Assert.AreEqual(1d, Eval("ROW()", row: 0, column: 0).Number);
        Assert.AreEqual(1d, Eval("COLUMN()", row: 0, column: 0).Number);
    }

    [TestMethod]
    public void RowAndColumn_WithoutAFormulaCellAreValueErrors()
    {
        Assert.AreEqual(CellError.Value, Eval("ROW()", hasCell: false).Error);
        Assert.AreEqual(CellError.Value, Eval("COLUMN()", hasCell: false).Error);

        // A reference needs no formula cell.
        Assert.AreEqual(7d, Eval("ROW(C7)", hasCell: false).Number);
    }

    [TestMethod]
    [DataRow("ROW(5)", CellError.Value)]
    [DataRow("COLUMN(\"A\")", CellError.Value)]
    [DataRow("ROW({1,2})", CellError.Value)]
    [DataRow("ROW(#REF!)", CellError.Ref)]
    [DataRow("COLUMN(#N/A)", CellError.NA)]
    [DataRow("ROW(U1+1)", CellError.Div0)]
    public void RowAndColumn_ReportErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }

    [TestMethod]
    [DataRow("ROWS(A1:A5)", 5d)]
    [DataRow("ROWS(A1:D5)", 5d)]
    [DataRow("ROWS(A1:D1)", 1d)]
    [DataRow("ROWS(A:A)", 1048576d)]
    [DataRow("ROWS(3:5)", 3d)]
    [DataRow("ROWS({1,2,3;4,5,6})", 2d)]
    [DataRow("ROWS({1,2,3})", 1d)]
    [DataRow("ROWS(5)", 1d)]
    [DataRow("ROWS(U1)", 1d)]
    [DataRow("ROWS(\"text\")", 1d)]
    [DataRow("ROWS((A1:A3,C1:C9))", 3d)]
    [DataRow("COLUMNS(A1:D5)", 4d)]
    [DataRow("COLUMNS(A1:A5)", 1d)]
    [DataRow("COLUMNS(A:C)", 3d)]
    [DataRow("COLUMNS(1:1)", 16384d)]
    [DataRow("COLUMNS({1,2,3;4,5,6})", 3d)]
    [DataRow("COLUMNS({1;2})", 1d)]
    [DataRow("COLUMNS(5)", 1d)]
    [DataRow("ROWS(A1:A5)*COLUMNS(M1:P3)", 20d)]
    public void RowsAndColumns_CountTheRowsAndColumns(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("ROWS(#REF!)", CellError.Ref)]
    [DataRow("COLUMNS(#N/A)", CellError.NA)]
    public void RowsAndColumns_ReportErrors(string formula, CellError expected)
    {
        AssertError(expected, formula);
    }
}
