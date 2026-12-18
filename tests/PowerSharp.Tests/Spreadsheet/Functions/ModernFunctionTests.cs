// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Functions;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Functions;

/// <summary>
/// Tests of the 12 P2 modern-Excel functions, of the element-wise lifting of dynamic-array formulas and of structured references (T16.21.08, spec 16
/// FR-CHM-311 and FR-CHM-312, sections 6.11.8 and 6.12.7). Each formula is parsed and evaluated through the formula evaluator with the library's own
/// function bindings. Expected values are worked out by hand from the layout below and the tables of the spec.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-311")]
[Requirement("FR-CHM-312")]
public sealed class ModernFunctionTests
{
    // Sheet1 (row numbers one-based as in a formula):
    //   A1:A5  10 20 30 40 50               B1:B5  apple, Banana, cherry, date, elder
    //   C1:C5  3 1 2 1 3                    D1:D5  x y x z y
    //   E1:E5  TRUE FALSE TRUE FALSE TRUE   F1:F3  1, (empty), 3        G1  #DIV/0!
    //   H1:J4  table Sales (name Table1): header Region, Units, Price; rows North 5 2 / South 3 4 / East 8 1
    //   L1:M4  table Stock: header Item, Qty; rows p 1 / q 2; totals row Total 3
    private static ChartWorkbook NewBook(ChartWorkbookOptions? options = null)
    {
        var book = new ChartWorkbook(options ?? ChartWorkbookOptions.Default);
        Worksheet sheet = book.AddWorksheet("Sheet1");
        string[] words = ["apple", "Banana", "cherry", "date", "elder"];
        double[] small = [3, 1, 2, 1, 3];
        string[] letters = ["x", "y", "x", "z", "y"];
        for (int row = 0; row < 5; row++)
        {
            sheet.Store.SetValue(row, 0, CellValue.FromNumber((row + 1) * 10));
            sheet.Store.SetValue(row, 1, CellValue.FromText(words[row]));
            sheet.Store.SetValue(row, 2, CellValue.FromNumber(small[row]));
            sheet.Store.SetValue(row, 3, CellValue.FromText(letters[row]));
            sheet.Store.SetValue(row, 4, CellValue.FromBoolean(row % 2 == 0));
        }

        sheet.Store.SetValue(0, 5, CellValue.FromNumber(1));
        sheet.Store.SetValue(2, 5, CellValue.FromNumber(3));
        sheet.Store.SetValue(0, 6, CellValue.FromError(CellError.Div0));

        string[] regions = ["North", "South", "East"];
        double[] units = [5, 3, 8];
        double[] prices = [2, 4, 1];
        sheet.Store.SetValue(0, 7, CellValue.FromText("Region"));
        sheet.Store.SetValue(0, 8, CellValue.FromText("Units"));
        sheet.Store.SetValue(0, 9, CellValue.FromText("Price"));
        for (int i = 0; i < 3; i++)
        {
            sheet.Store.SetValue(i + 1, 7, CellValue.FromText(regions[i]));
            sheet.Store.SetValue(i + 1, 8, CellValue.FromNumber(units[i]));
            sheet.Store.SetValue(i + 1, 9, CellValue.FromNumber(prices[i]));
        }

        sheet.AddTable(new SpreadsheetTable("Table1", "Sales", Range(0, 7, 3, 9), 1, 0, ["Region", "Units", "Price"]));

        sheet.Store.SetValue(0, 11, CellValue.FromText("Item"));
        sheet.Store.SetValue(0, 12, CellValue.FromText("Qty"));
        sheet.Store.SetValue(1, 11, CellValue.FromText("p"));
        sheet.Store.SetValue(1, 12, CellValue.FromNumber(1));
        sheet.Store.SetValue(2, 11, CellValue.FromText("q"));
        sheet.Store.SetValue(2, 12, CellValue.FromNumber(2));
        sheet.Store.SetValue(3, 11, CellValue.FromText("Total"));
        sheet.Store.SetValue(3, 12, CellValue.FromNumber(3));
        sheet.AddTable(new SpreadsheetTable("Stock", "Stock", Range(0, 11, 3, 12), 1, 1, ["Item", "Qty"]));
        return book;
    }

    private static CellRange Range(int firstRow, int firstColumn, int lastRow, int lastColumn)
    {
        return new CellRange(new CellReference(firstRow, firstColumn, true, true, null), new CellReference(lastRow, lastColumn, true, true, null));
    }

    private static FormulaEvaluator NewEvaluator(ChartWorkbook book, bool dynamic, int row, int column, FunctionBindings? bindings = null, UnsupportedFunctionLog? log = null)
    {
        var dispatcher = new FunctionDispatcher(new FunctionContext(log), bindings);
        return new FormulaEvaluator(new ReferenceResolver(book, book.Worksheets[0]), (row, column), dispatcher) { DynamicArrays = dynamic };
    }

    // The formula cell is J20 (row 19, column 9) unless a test says otherwise: it lines up with none of the ranges of the layout.
    private static string Eval(string formula, bool dynamic = true, int row = 19, int column = 9, ChartWorkbook? book = null, FunctionBindings? bindings = null)
    {
        book ??= NewBook();
        FormulaEvaluator evaluator = NewEvaluator(book, dynamic, row, column, bindings);
        FormulaExpression expression = FormulaParser.Parse(formula, FormulaParseContext.CellFormula, book.Options);
        return dynamic ? Describe(evaluator.EvaluateArrayResult(expression)) : Describe(evaluator.EvaluateResult(expression));
    }

    private static void Check(string expected, string formula, bool dynamic = true, int row = 19, int column = 9)
    {
        Assert.AreEqual(expected, Eval(formula, dynamic, row, column), formula);
    }

    // Writes a value as a formula would: numbers invariant, text quoted, arrays with ',' between columns and ';' between rows.
    private static string Describe(FormulaValue value)
    {
        if (value.Kind != FormulaValueKind.Array)
        {
            return Describe(value.Scalar);
        }

        FormulaArrayConstant array = value.Array!;
        var builder = new StringBuilder("{");
        for (int row = 0; row < array.Rows; row++)
        {
            if (row > 0)
            {
                builder.Append(';');
            }

            for (int column = 0; column < array.Columns; column++)
            {
                if (column > 0)
                {
                    builder.Append(',');
                }

                builder.Append(Describe(array.Get(row, column)));
            }
        }

        return builder.Append('}').ToString();
    }

    private static string Describe(CellValue value)
    {
        return value.Kind switch
        {
            CellValueKind.Number => value.Number.ToString("R", CultureInfo.InvariantCulture),
            CellValueKind.Text => "\"" + value.Text + "\"",
            CellValueKind.Boolean => value.Boolean ? "TRUE" : "FALSE",
            CellValueKind.Error => value.Error switch
            {
                CellError.Null => "#NULL!",
                CellError.Div0 => "#DIV/0!",
                CellError.Value => "#VALUE!",
                CellError.Ref => "#REF!",
                CellError.Name => "#NAME?",
                CellError.Num => "#NUM!",
                CellError.NA => "#N/A",
                CellError.Spill => "#SPILL!",
                CellError.Calc => "#CALC!",
                _ => "#GETTING_DATA",
            },
            _ => "empty",
        };
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Registration.

    [TestMethod]
    public void Register_BindsTheTwelveP2Functions()
    {
        for (FormulaFunctionId id = FormulaFunctionId.XLookup; id <= FormulaFunctionId.Unique; id++)
        {
            Assert.IsNotNull(FunctionBindings.Default.Get(id), id.ToString());
        }

        var bindings = new FunctionBindings();
        ModernFunctions.Register(bindings);
        Assert.IsNotNull(bindings.Get(FormulaFunctionId.Let));
        Assert.IsNull(bindings.Get(FormulaFunctionId.Sum), "only the P2 functions are bound by Register");
        Assert.Throws<ArgumentNullException>(() => ModernFunctions.Register(null!));
    }

    [TestMethod]
    public void P2Functions_AreNotReportedAsUnsupported()
    {
        var log = new UnsupportedFunctionLog(null);
        ChartWorkbook book = NewBook();
        FormulaEvaluator evaluator = NewEvaluator(book, true, 19, 9, log: log);
        string[] formulas =
        [
            "_xlfn.XLOOKUP(1,A1:A5,B1:B5)", "_xlfn.XMATCH(1,A1:A5)", "_xlfn.IFS(TRUE,1)", "_xlfn.SWITCH(1,1,2)", "_xlfn.MAXIFS(A1:A5,C1:C5,1)",
            "_xlfn.MINIFS(A1:A5,C1:C5,1)", "_xlfn.TEXTJOIN(\",\",TRUE,1)", "_xlfn.LET(_xlpm.x,1,_xlpm.x)", "_xlfn.SEQUENCE(2)",
            "_xlfn._xlws.FILTER(A1:A5,C1:C5=1)", "_xlfn._xlws.SORT(A1:A5)", "_xlfn.UNIQUE(C1:C5)",
        ];
        foreach (string formula in formulas)
        {
            evaluator.EvaluateArrayResult(FormulaParser.Parse(formula, FormulaParseContext.CellFormula, book.Options));
        }

        Assert.AreEqual(0, log.Met.Count, string.Join(",", log.Met));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // XLOOKUP.

    [TestMethod]
    [DataRow("XLOOKUP(30,A1:A5,B1:B5)", "\"cherry\"")]
    [DataRow("XLOOKUP(\"BANANA\",B1:B5,A1:A5)", "20")]
    [DataRow("XLOOKUP(35,A1:A5,B1:B5)", "#N/A")]
    [DataRow("XLOOKUP(35,A1:A5,B1:B5,\"none\")", "\"none\"")]
    [DataRow("XLOOKUP(35,A1:A5,B1:B5,,-1)", "\"cherry\"")]
    [DataRow("XLOOKUP(35,A1:A5,B1:B5,,1)", "\"date\"")]
    [DataRow("XLOOKUP(\"ch*\",B1:B5,A1:A5,,2)", "30")]
    [DataRow("XLOOKUP(\"ch*\",B1:B5,A1:A5)", "#N/A")]
    [DataRow("XLOOKUP(3,C1:C5,A1:A5)", "10")]
    [DataRow("XLOOKUP(3,C1:C5,A1:A5,,0,-1)", "50")]
    [DataRow("XLOOKUP(40,A1:A5,B1:B5,,0,2)", "\"date\"")]
    [DataRow("XLOOKUP(45,A1:A5,B1:B5,,-1,2)", "\"date\"")]
    [DataRow("XLOOKUP(45,A1:A5,B1:B5,,1,2)", "\"elder\"")]
    [DataRow("XLOOKUP(2,{1,2,3},{\"a\",\"b\",\"c\"})", "\"b\"")]
    [DataRow("XLOOKUP(20,A1:A5,A1:C5)", "{20,\"Banana\",1}")]
    [DataRow("XLOOKUP(\"20\",A1:A5,B1:B5)", "#N/A")]
    public void XLookup_FindsByTheMatchAndSearchModes(string formula, string expected)
    {
        Check(expected, formula);
    }

    [TestMethod]
    public void XLookup_ReturnsAReference_WhenItsReturnArrayIsOne()
    {
        Check("90", "SUM(XLOOKUP(20,A1:A5,A1:A5):XLOOKUP(40,A1:A5,A1:A5))", dynamic: false);
        Check("7", "SUM(XLOOKUP(\"South\",H2:H4,I2:J4))", dynamic: false);
    }

    [TestMethod]
    [DataRow("XLOOKUP(1,A1:B5,A1:A5)")]
    [DataRow("XLOOKUP(10,A1:A5,A1:A4)")]
    [DataRow("XLOOKUP(10,A1:A5,A1:A5,,3)")]
    [DataRow("XLOOKUP(10,A1:A5,A1:A5,,0,0)")]
    [DataRow("XLOOKUP(\"a*\",B1:B5,A1:A5,,2,2)")]
    [DataRow("XLOOKUP(10,(A1:A2,A4:A5),A1:A4)")]
    public void XLookup_WrongShapesAndModes_AreValueErrors(string formula)
    {
        Check("#VALUE!", formula);
    }

    [TestMethod]
    public void XLookup_ErrorArguments_Propagate()
    {
        Check("#DIV/0!", "XLOOKUP(G1,A1:A5,B1:B5)");
        Check("#DIV/0!", "XLOOKUP(1,A1:A5,B1:B5,,G1)");
        Check("#N/A", "XLOOKUP(1,A1:A5,B1:B5,NA())");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // XMATCH.

    [TestMethod]
    [DataRow("XMATCH(30,A1:A5)", "3")]
    [DataRow("XMATCH(\"date\",B1:B5)", "4")]
    [DataRow("XMATCH(1,C1:C5)", "2")]
    [DataRow("XMATCH(1,C1:C5,0,-1)", "4")]
    [DataRow("XMATCH(25,A1:A5,1)", "3")]
    [DataRow("XMATCH(25,A1:A5,-1)", "2")]
    [DataRow("XMATCH(99,A1:A5)", "#N/A")]
    [DataRow("XMATCH(2,{5,4,3,2,1},0,-2)", "4")]
    [DataRow("XMATCH(2.5,{5,4,3,2,1},-1,-2)", "4")]
    [DataRow("XMATCH(2.5,{5,4,3,2,1},1,-2)", "3")]
    [DataRow("XMATCH(\"?an*\",B1:B5,2)", "2")]
    [DataRow("XMATCH(1,A1:B2)", "#VALUE!")]
    public void XMatch_GivesTheOneBasedPosition(string formula, string expected)
    {
        Check(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // IFS and SWITCH.

    [TestMethod]
    [DataRow("IFS(A1>20,\"big\",A1>5,\"mid\")", "\"mid\"")]
    [DataRow("IFS(A3>20,\"big\",A3>5,\"mid\")", "\"big\"")]
    [DataRow("IFS(FALSE,1)", "#N/A")]
    [DataRow("IFS(FALSE,G1,TRUE,2)", "2")]
    [DataRow("IFS(TRUE,)", "0")]
    [DataRow("IFS(\"x\",1)", "#VALUE!")]
    [DataRow("IFS(G1,1)", "#DIV/0!")]
    [DataRow("IFS(1,\"one\")", "\"one\"")]
    public void Ifs_GivesTheValueOfTheFirstTrueTest(string formula, string expected)
    {
        Check(expected, formula);
    }

    [TestMethod]
    public void Ifs_EvaluatesOnlyTheArgumentsItReaches()
    {
        int calls = 0;
        FunctionBindings bindings = CountingPi(() => calls++);
        Assert.AreEqual("1", Eval("IFS(TRUE,1,PI(),PI())", bindings: bindings));
        Assert.AreEqual(0, calls);
        Assert.AreEqual("3", Eval("IFS(FALSE,1,TRUE,PI())", bindings: bindings));
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public void Ifs_WithAnArrayTest_IsEvaluatedElementByElement()
    {
        Check("{\"n\";\"y\";\"y\"}", "IFS(A1:A3>15,\"y\",TRUE,\"n\")");
        Check("{\"low\";20;\"hi\"}", "IFS(A1:A3<15,\"low\",A1:A3>25,\"hi\",TRUE,A1:A3)");
        Check("{#N/A;1}", "IFS({FALSE;TRUE},1)");
    }

    [TestMethod]
    [DataRow("SWITCH(2,1,\"one\",2,\"two\")", "\"two\"")]
    [DataRow("SWITCH(3,1,\"one\",2,\"two\",\"other\")", "\"other\"")]
    [DataRow("SWITCH(3,1,\"one\")", "#N/A")]
    [DataRow("SWITCH(\"B\",\"a\",1,\"b\",2)", "2")]
    [DataRow("SWITCH(1,\"1\",\"text\",1,\"num\")", "\"num\"")]
    [DataRow("SWITCH(G1,1,2)", "#DIV/0!")]
    [DataRow("SWITCH(1,G1,2,1,3)", "#DIV/0!")]
    [DataRow("SWITCH(1,1,G1,2,3)", "#DIV/0!")]
    [DataRow("SWITCH(2,1,G1,2,3)", "3")]
    [DataRow("SWITCH(F2,0,\"zero\")", "\"zero\"")]
    public void Switch_GivesTheResultOfTheFirstEqualValue(string formula, string expected)
    {
        Check(expected, formula);
    }

    [TestMethod]
    public void Switch_LiftsOverAnArrayExpression()
    {
        Check("{\"many\";\"one\";\"two\"}", "SWITCH(C1:C3,1,\"one\",2,\"two\",\"many\")");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // MAXIFS and MINIFS.

    [TestMethod]
    [DataRow("MAXIFS(A1:A5,D1:D5,\"x\")", "30")]
    [DataRow("MINIFS(A1:A5,D1:D5,\"y\")", "20")]
    [DataRow("MAXIFS(A1:A5,D1:D5,\"q\")", "0")]
    [DataRow("MINIFS(A1:A5,D1:D5,\"q\")", "0")]
    [DataRow("MINIFS(A1:A5,D1:D5,\"<>x\",C1:C5,\">1\")", "50")]
    [DataRow("MAXIFS(A1:A5,E1:E5,TRUE)", "50")]
    [DataRow("MINIFS(A:A,C:C,1)", "20")]
    [DataRow("MAXIFS(A1:A5,D1:D4,\"x\")", "#VALUE!")]
    [DataRow("MAXIFS(G1:G2,C1:C2,3)", "#DIV/0!")]
    [DataRow("MAXIFS(B1:B5,C1:C5,3)", "0")]
    public void MaxIfsAndMinIfs_TakeTheExtremeOfTheMatchingNumbers(string formula, string expected)
    {
        Check(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // TEXTJOIN.

    [TestMethod]
    [DataRow("TEXTJOIN(\", \",TRUE,B1:B3)", "\"apple, Banana, cherry\"")]
    [DataRow("TEXTJOIN(\"-\",FALSE,F1:F3)", "\"1--3\"")]
    [DataRow("TEXTJOIN(\"-\",TRUE,F1:F3)", "\"1-3\"")]
    [DataRow("TEXTJOIN({\"+\",\"*\"},TRUE,1,2,3,4)", "\"1+2*3+4\"")]
    [DataRow("TEXTJOIN(\"\",TRUE,\"a\",TRUE,1.5)", "\"aTRUE1.5\"")]
    [DataRow("TEXTJOIN(\",\",FALSE,\"a\",,\"b\")", "\"a,,b\"")]
    [DataRow("TEXTJOIN(\",\",TRUE,{1,2;3,4})", "\"1,2,3,4\"")]
    [DataRow("TEXTJOIN(\",\",TRUE,A:A)", "\"10,20,30,40,50\"")]
    [DataRow("TEXTJOIN(\",\",TRUE,G1)", "#DIV/0!")]
    [DataRow("TEXTJOIN(G1,TRUE,1)", "#DIV/0!")]
    [DataRow("TEXTJOIN(\",\",TRUE,REPT(\"a\",20000),REPT(\"b\",20000))", "#VALUE!")]
    [DataRow("TEXTJOIN(\",\",FALSE,A:A)", "#VALUE!")]
    public void TextJoin_JoinsWithTheDelimiters(string formula, string expected)
    {
        Check(expected, formula);
    }

    [TestMethod]
    public void TextJoin_EvaluatesItsTextsInArrayMode_EvenInALegacyFormula()
    {
        Check("\"cherry,date,elder\"", "TEXTJOIN(\",\",TRUE,IF(A1:A5>25,B1:B5,\"\"))", dynamic: false);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // LET.

    [TestMethod]
    [DataRow("LET(x,2,x*3)", "6")]
    [DataRow("LET(x,2,y,x+1,x*y)", "6")]
    [DataRow("_xlfn.LET(_xlpm.x,5,_xlpm.x+1)", "6")]
    [DataRow("_xlfn.LET(_xlpm.x,5,x+1)", "6")]
    [DataRow("LET(x,A1:A3,SUM(x))", "60")]
    [DataRow("LET(a,1,LET(a,a+1,a))", "2")]
    [DataRow("LET(a,1,LET(b,2,a+b))+LET(d,3,d)", "6")]
    [DataRow("LET(1,2,3)", "#VALUE!")]
    [DataRow("LET(x,1,x,2,x)", "#VALUE!")]
    [DataRow("LET(Sheet1!x,1,2)", "#VALUE!")]
    [DataRow("LET(x,{1,2,3},x*2)", "{2,4,6}")]
    public void Let_BindsNamesInOrder(string formula, string expected)
    {
        Check(expected, formula);
    }

    [TestMethod]
    public void Let_EvaluatesEachValueOnce_AndItsNamesDoNotLeak()
    {
        int calls = 0;
        FunctionBindings bindings = CountingPi(() => calls++);
        Assert.AreEqual("9", Eval("LET(p,PI(),p+p+p)", bindings: bindings));
        Assert.AreEqual(1, calls);
        Check("#NAME?", "LET(x,1,x)+x");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // SEQUENCE.

    [TestMethod]
    [DataRow("SEQUENCE(3)", "{1;2;3}")]
    [DataRow("SEQUENCE(2,3,10,5)", "{10,15,20;25,30,35}")]
    [DataRow("SEQUENCE(1,3)", "{1,2,3}")]
    [DataRow("SEQUENCE(2,,0,0.5)", "{0;0.5}")]
    [DataRow("SEQUENCE(2.9)", "{1;2}")]
    [DataRow("SEQUENCE(1)", "1")]
    [DataRow("SEQUENCE(0)", "#CALC!")]
    [DataRow("SEQUENCE(2,-1)", "#CALC!")]
    [DataRow("SEQUENCE(\"x\")", "#VALUE!")]
    [DataRow("SEQUENCE(G1)", "#DIV/0!")]
    [DataRow("SEQUENCE(2000,1000)", "#VALUE!")]
    public void Sequence_BuildsRowMajorNumbers(string formula, string expected)
    {
        Check(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // FILTER.

    [TestMethod]
    [DataRow("FILTER(A1:A5,A1:A5>25)", "{30;40;50}")]
    [DataRow("FILTER(A1:B5,D1:D5=\"x\")", "{10,\"apple\";30,\"cherry\"}")]
    [DataRow("FILTER(A1:A5,E1:E5)", "{10;30;50}")]
    [DataRow("FILTER(A1:A5,C1:C5-1)", "{10;30;50}")]
    [DataRow("FILTER(A1:C1,{1,0,1})", "{10,3}")]
    [DataRow("FILTER(A1:A5,A1:A5>100)", "#CALC!")]
    [DataRow("FILTER(A1:A5,A1:A5>100,\"none\")", "\"none\"")]
    [DataRow("FILTER(A1:A5,{1;0})", "#VALUE!")]
    [DataRow("FILTER(A1:A5,B1:B5)", "#VALUE!")]
    [DataRow("FILTER(A1:A2,{1;#N/A})", "#N/A")]
    [DataRow("FILTER(G1,TRUE)", "#DIV/0!")]
    [DataRow("FILTER(A1:A5,F1:F5)", "{10;30}")]
    public void Filter_KeepsTheIncludedRowsOrColumns(string formula, string expected)
    {
        Check(expected, formula);
    }

    [TestMethod]
    public void Filter_EvaluatesItsArgumentsInArrayMode_EvenInALegacyFormula()
    {
        // J20 lines up with none of the ranges, so the comparison could not be reduced by implicit intersection.
        ChartWorkbook book = NewBook();
        FormulaEvaluator evaluator = NewEvaluator(book, false, 19, 9);
        FormulaValue value = evaluator.Evaluate(FormulaParser.Parse("FILTER(A1:A5,A1:A5>25)", FormulaParseContext.CellFormula, book.Options));
        Assert.AreEqual("{30;40;50}", Describe(value));
        Assert.AreEqual("30", Describe(evaluator.EvaluateResult(FormulaParser.Parse("FILTER(A1:A5,A1:A5>25)", FormulaParseContext.CellFormula, book.Options))));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // SORT.

    [TestMethod]
    [DataRow("SORT(C1:C5)", "{1;1;2;3;3}")]
    [DataRow("SORT(C1:C5,1,-1)", "{3;3;2;1;1}")]
    [DataRow("SORT(A1:C5,3,-1)", "{10,\"apple\",3;50,\"elder\",3;30,\"cherry\",2;20,\"Banana\",1;40,\"date\",1}")]
    [DataRow("SORT(A1:C5,3)", "{20,\"Banana\",1;40,\"date\",1;30,\"cherry\",2;10,\"apple\",3;50,\"elder\",3}")]
    [DataRow("SORT({3,1,2},1,1,TRUE)", "{1,2,3}")]
    [DataRow("SORT(B1:B5,,-1)", "{\"elder\";\"date\";\"cherry\";\"Banana\";\"apple\"}")]
    [DataRow("SORT({\"b\";1;TRUE;\"a\";#N/A})", "{1;\"a\";\"b\";TRUE;#N/A}")]
    [DataRow("SORT({\"b\";1;TRUE;\"a\";#N/A},1,-1)", "{#N/A;TRUE;\"b\";\"a\";1}")]
    [DataRow("SORT(F1:F3)", "{1;3;0}")]
    [DataRow("SORT(F1:F3,1,-1)", "{3;1;0}")]
    [DataRow("SORT(A1:A5,2)", "#VALUE!")]
    [DataRow("SORT(A1:A5,1,0)", "#VALUE!")]
    [DataRow("SORT(A:A)", "#VALUE!")]
    public void Sort_IsAStableSortByOneRowOrColumn(string formula, string expected)
    {
        Check(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // UNIQUE.

    [TestMethod]
    [DataRow("UNIQUE(D1:D5)", "{\"x\";\"y\";\"z\"}")]
    [DataRow("UNIQUE(C1:C5)", "{3;1;2}")]
    [DataRow("UNIQUE(C1:C5,FALSE,TRUE)", "2")]
    [DataRow("UNIQUE({\"a\",\"A\",\"b\"},TRUE)", "{\"a\",\"b\"}")]
    [DataRow("UNIQUE({1,\"a\";1,\"A\";2,\"a\"})", "{1,\"a\";2,\"a\"}")]
    [DataRow("UNIQUE({1,\"a\";1,\"A\";2,\"a\"},FALSE,TRUE)", "{2,\"a\"}")]
    [DataRow("UNIQUE({0.1;0.1000000000000001;1})", "{0.1;1}")]
    [DataRow("UNIQUE({1;\"1\";TRUE})", "{1;\"1\";TRUE}")]
    [DataRow("UNIQUE({1;1},FALSE,TRUE)", "#CALC!")]
    [DataRow("UNIQUE(G1)", "#DIV/0!")]
    public void Unique_KeepsDistinctRowsOrColumnsInFirstOccurrenceOrder(string formula, string expected)
    {
        Check(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Lifting of operators: broadcasting and #N/A padding.

    [TestMethod]
    [DataRow("A1:A3*2", "{20;40;60}")]
    [DataRow("A1:A3+{1,2}", "{11,12;21,22;31,32}")]
    [DataRow("{1,2,3}+{10;20}", "{11,12,13;21,22,23}")]
    [DataRow("{1,2}+{1,2,3}", "{2,4,#N/A}")]
    [DataRow("{1;2;3}*{1,2;3,4}", "{1,2;6,8;#N/A,#N/A}")]
    [DataRow("-A1:A2", "{-10;-20}")]
    [DataRow("A1:A2%", "{0.1;0.2}")]
    [DataRow("A1:A3>15", "{FALSE;TRUE;TRUE}")]
    [DataRow("B1:B2&\"!\"", "{\"apple!\";\"Banana!\"}")]
    [DataRow("1/{1,0}", "{1,#DIV/0!}")]
    [DataRow("A1:A2+G1", "{#DIV/0!;#DIV/0!}")]
    [DataRow("(A1:A2,B1:B2)+1", "#VALUE!")]
    [DataRow("F1:F3+0", "{1;0;3}")]
    [DataRow("A1:A2", "{10;20}")]
    [DataRow("F2", "0")]
    public void Operators_AreLiftedElementWise_InDynamicArrayFormulas(string formula, string expected)
    {
        Check(expected, formula);
    }

    [TestMethod]
    public void Operators_UseImplicitIntersection_InLegacyFormulas()
    {
        Check("#VALUE!", "A1:A3*2", dynamic: false);
        Check("40", "A1:A3*2", dynamic: false, row: 1);
        Check("2", "{1,2}+{1,2,3}", dynamic: false);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Lifting of functions.

    [TestMethod]
    [DataRow("ABS(-A1:A2)", "{10;20}")]
    [DataRow("LEN(B1:B3)", "{5;6;6}")]
    [DataRow("CONCATENATE(B1:B2,\"-\",A1:A2)", "{\"apple-10\";\"Banana-20\"}")]
    [DataRow("ROUND({1.25,2.35},1)", "{1.3,2.4}")]
    [DataRow("IF(A1:A3>15,\"big\",\"small\")", "{\"small\";\"big\";\"big\"}")]
    [DataRow("IF({TRUE;FALSE},{1;2},{3;4})", "{1;4}")]
    [DataRow("IFERROR(1/{1,0,2},\"x\")", "{1,\"x\",0.5}")]
    [DataRow("INDEX(A1:C5,{1;3},1)", "{10;30}")]
    [DataRow("INDEX(A1:C5,{1;3},0)", "{#CALC!;#CALC!}")]
    [DataRow("ROW(A1:A3)", "{1;2;3}")]
    [DataRow("COLUMN(B1:D1)", "{2,3,4}")]
    [DataRow("ROW(B2)", "2")]
    [DataRow("SUMIF(D1:D5,{\"x\",\"y\"},A1:A5)", "{40,70}")]
    [DataRow("COUNTIF(C1:C5,{1;3})", "{2;2}")]
    [DataRow("ISBLANK(F1:F3)", "{FALSE;TRUE;FALSE}")]
    [DataRow("SUM(A1:A3*{1;2;3})", "140")]
    [DataRow("SUM(LEN(B1:B5))", "26")]
    [DataRow("CHOOSE({1,2},\"a\",\"b\")", "{\"a\",\"b\"}")]
    public void ScalarFunctions_AreLiftedElementWise_InDynamicArrayFormulas(string formula, string expected)
    {
        Check(expected, formula);
    }

    [TestMethod]
    public void ScalarFunctions_KeepLegacySemantics_InLegacyFormulas()
    {
        Check("#VALUE!", "LEN(B1:B3)", dynamic: false);
        Check("6", "LEN(B1:B3)", dynamic: false, row: 1);
        Check("\"applebanana\"", "CONCATENATE(B1:B3,LOWER(B2))", dynamic: false, row: 0);
        Check("1", "ROW(A1:A3)", dynamic: false);
    }

    [TestMethod]
    public void LiftedFunctions_EvaluateASharedLazyArgumentOnce()
    {
        int calls = 0;
        FunctionBindings bindings = CountingPi(() => calls++);
        Assert.AreEqual("{3;3;0}", Eval("IF({1;2;0},PI(),0)", bindings: bindings));
        Assert.AreEqual(1, calls);
        Assert.AreEqual("{0;0}", Eval("IF({0;0},PI(),0)", bindings: bindings));
        Assert.AreEqual(1, calls, "a branch that no element selects is not evaluated");
    }

    [TestMethod]
    public void Arrays_LargerThanMaxCells_AreValueErrors()
    {
        ChartWorkbook book = NewBook(ChartWorkbookOptions.Default with { MaxCells = 100 });
        Assert.AreEqual("#VALUE!", Eval("SEQUENCE(20,10)", book: book));
        Assert.AreEqual("#VALUE!", Eval("SEQUENCE(1,101)+1", book: book));
        Assert.AreEqual("#VALUE!", Eval("A1:A200*1", book: book));
        Assert.AreEqual("#VALUE!", Eval("ROW(A1:A101)", book: book));
        Assert.AreEqual("{1;2}", Eval("SEQUENCE(2)", book: book));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // @ (_xlfn.SINGLE) and the spill reference (_xlfn.ANCHORARRAY).

    [TestMethod]
    public void ImplicitIntersection_ReducesInDynamicArrayFormulas()
    {
        Check("30", "@A1:A5", row: 2);
        Check("20", "_xlfn.SINGLE(A1:A5)", row: 1);
        Check("#VALUE!", "_xlfn.SINGLE(A1:A5)");
        Check("#VALUE!", "_xlfn.SINGLE(A1,A2)");
        Check("{21;41}", "_xlfn.SINGLE(A1:A5)+{1;21}", row: 1);
        Check("10", "_xlfn.SINGLE({10,20})");
    }

    [TestMethod]
    public void SpillReference_OfACellThatIsNoAnchor_IsRefError()
    {
        Check("#REF!", "_xlfn.ANCHORARRAY(A1)");
        Check("#REF!", "SUM(A1#)");
        Check("#VALUE!", "_xlfn.ANCHORARRAY()");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Structured references.

    [TestMethod]
    [DataRow("SUM(Sales[Units])", "16")]
    [DataRow("SUM(sales[UNITS])", "16")]
    [DataRow("SUM(Table1[Units])", "16")]
    [DataRow("ROWS(Sales[#All])", "4")]
    [DataRow("COLUMNS(Sales[#All])", "3")]
    [DataRow("ROWS(Sales[#Data])", "3")]
    [DataRow("ROWS(Sales[])", "3")]
    [DataRow("INDEX(Sales[#Headers],1,2)", "\"Units\"")]
    [DataRow("INDEX(Stock[#Totals],1,2)", "3")]
    [DataRow("ROWS(Stock[[#Headers],[#Data]])", "3")]
    [DataRow("ROWS(Stock[[#Data],[#Totals]])", "3")]
    [DataRow("ROWS(Stock[])", "2")]
    [DataRow("SUM(Stock[[#All],[Qty]])", "6")]
    [DataRow("SUM(Sales[[Units]:[Price]])", "23")]
    [DataRow("SUM(Sales[[Price]:[Units]])", "23")]
    [DataRow("SUM(Sales[[#Data], [Units]:[Price]])", "23")]
    [DataRow("Sales[Units]*2", "{10;6;16}")]
    [DataRow("COLUMN(Sales[Price])", "10")]
    [DataRow("Sales[#Totals]", "#REF!")]
    [DataRow("Sales[Nope]", "#REF!")]
    [DataRow("Sales[[#Headers],[#Totals]]", "#REF!")]
    [DataRow("Sales[[#This Row],[#Data]]", "#REF!")]
    [DataRow("Sales[#Bogus]", "#REF!")]
    [DataRow("Nope[Units]", "#NAME?")]
    [DataRow("Sales[@Units]", "#VALUE!")]
    [DataRow("[@Units]", "#VALUE!")]
    public void StructuredReferences_ResolveToTheRangesOfTheirTable(string formula, string expected)
    {
        Check(expected, formula);
    }

    [TestMethod]
    public void StructuredReferences_ThisRow_TakesTheDataRowOfTheFormulaCell()
    {
        // K3 is outside the table, on its second data row (South 3 4); J3 is inside it.
        Check("3", "Sales[@Units]", row: 2, column: 10);
        Check("4", "Sales[[#This Row],[Price]]", row: 2, column: 10);
        Check("3", "[@Units]", row: 2, column: 9);
        Check("\"South\"", "[@[Region]]", row: 2, column: 9);
        Check("3", "COLUMNS([@])", row: 2, column: 9);
        Check("#VALUE!", "Sales[@Units]", row: 0, column: 10);
        Check("#VALUE!", "Stock[@Qty]", row: 3, column: 13);
    }

    [TestMethod]
    public void StructuredReferences_NeedAFormulaCellForThisRow()
    {
        ChartWorkbook book = NewBook();
        var evaluator = new FormulaEvaluator(new ReferenceResolver(book, book.Worksheets[0]), null, new FunctionDispatcher(new FunctionContext()));
        Assert.AreEqual("#VALUE!", Describe(evaluator.EvaluateResult(FormulaParser.Parse("Sales[@Units]", FormulaParseContext.CellFormula, book.Options))));
        Assert.AreEqual("16", Describe(evaluator.EvaluateResult(FormulaParser.Parse("SUM(Sales[Units])", FormulaParseContext.CellFormula, book.Options))));
    }

    [TestMethod]
    public void StructuredReferences_SpecifiersAreRead_WithEscapes()
    {
        Assert.IsTrue(StructuredReferences.TryParse("[[#This Row],[It''s]]", out StructuredSpecifier one));
        Assert.AreEqual(new StructuredSpecifier(StructuredItems.ThisRow, "It's", null), one);
        Assert.IsTrue(StructuredReferences.TryParse("[@[Col A]]", out StructuredSpecifier two));
        Assert.AreEqual(new StructuredSpecifier(StructuredItems.ThisRow, "Col A", null), two);
        Assert.IsTrue(StructuredReferences.TryParse("[a'#b]", out StructuredSpecifier three));
        Assert.AreEqual(new StructuredSpecifier(StructuredItems.None, "a#b", null), three);
        Assert.IsTrue(StructuredReferences.TryParse("[[x'[1']]:[y]]", out StructuredSpecifier four));
        Assert.AreEqual(new StructuredSpecifier(StructuredItems.None, "x[1]", "y"), four);
        Assert.IsTrue(StructuredReferences.TryParse("[[#headers], [#DATA]]", out StructuredSpecifier five));
        Assert.AreEqual(new StructuredSpecifier(StructuredItems.Headers | StructuredItems.Data, null, null), five);

        Assert.IsFalse(StructuredReferences.TryParse("[[a],[b]]", out _));
        Assert.IsFalse(StructuredReferences.TryParse("[[a]:]", out _));
        Assert.IsFalse(StructuredReferences.TryParse("[[a] [b]]", out _));
        Assert.IsFalse(StructuredReferences.TryParse("[#Bogus]", out _));
        Assert.IsFalse(StructuredReferences.TryParse("Units", out _));
    }

    [TestMethod]
    public void StructuredReferences_FindTablesByDisplayNameThenName()
    {
        ChartWorkbook book = NewBook();
        Assert.IsTrue(StructuredReferences.TryFindTable(book, "SALES", out Worksheet? sheet, out SpreadsheetTable? table));
        Assert.AreSame(book.Worksheets[0], sheet);
        Assert.AreEqual("Table1", table!.Name);
        Assert.IsTrue(StructuredReferences.TryFindTable(book, "table1", out _, out SpreadsheetTable? byName));
        Assert.AreSame(table, byName);
        Assert.IsFalse(StructuredReferences.TryFindTable(book, "Nope", out _, out _));
    }

    // PI counts its calls and returns 3; the P0 functions keep their implementations.
    private static FunctionBindings CountingPi(Action onCall)
    {
        var bindings = new FunctionBindings();
        CoreFunctions.Register(bindings);
        MathFunctions.Register(bindings);
        ModernFunctions.Register(bindings);
        bindings.Set(FormulaFunctionId.Pi, _ =>
        {
            onCall();
            return FormulaValue.FromScalar(CellValue.FromNumber(3));
        });
        return bindings;
    }
}
