// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Functions;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Functions;

/// <summary>
/// Tests of the 13 P1 text functions (T16.21.05, spec 16 FR-CHM-308, section 6.11.8): each formula is parsed and evaluated through the formula
/// evaluator with the library's own function bindings. Expected values are worked out by hand from the table of section 6.11.8, the number-to-text
/// rule of section 6.11.3.1, the text-to-number rules of section 6.11.7 and the format rules of section 6.13.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-308")]
public sealed class TextFunctionTests
{
    // Sheet1: A1 "Hello World", A2 1234.5, A3 TRUE, A4 empty, A5 "  a   b  ", A6 "ABC", A7 #N/A, A8 an emoji (two code units) and "x",
    // A9 "5" (text), A10 "a", a tab and "  b", A11 a no-break space, "x" and a no-break space.
    private static ChartWorkbook NewBook(ChartWorkbookOptions? options = null)
    {
        var book = new ChartWorkbook(options ?? ChartWorkbookOptions.Default);
        Worksheet sheet = book.AddWorksheet("Sheet1");
        sheet.Store.SetValue(0, 0, CellValue.FromText("Hello World"));
        sheet.Store.SetValue(1, 0, CellValue.FromNumber(1234.5));
        sheet.Store.SetValue(2, 0, CellValue.FromBoolean(true));
        sheet.Store.SetValue(4, 0, CellValue.FromText("  a   b  "));
        sheet.Store.SetValue(5, 0, CellValue.FromText("ABC"));
        sheet.Store.SetValue(6, 0, CellValue.FromError(CellError.NA));
        sheet.Store.SetValue(7, 0, CellValue.FromText("\U0001F600x"));
        sheet.Store.SetValue(8, 0, CellValue.FromText("5"));
        sheet.Store.SetValue(9, 0, CellValue.FromText("a\t  b"));
        sheet.Store.SetValue(10, 0, CellValue.FromText("\u00A0x\u00A0"));
        return book;
    }

    // The formula cell is J20 (row 19, column 9), which lines up with none of the cells of the layout.
    private static CellValue Eval(string formula, ChartWorkbookOptions? options = null)
    {
        ChartWorkbook book = NewBook(options);
        var evaluator = new FormulaEvaluator(new ReferenceResolver(book, book.Worksheets[0]), (19, 9), new FunctionDispatcher(new FunctionContext()));
        return evaluator.EvaluateResult(FormulaParser.Parse(formula, FormulaParseContext.CellFormula, book.Options));
    }

    private static void AssertNumber(double expected, string formula, ChartWorkbookOptions? options = null)
    {
        CellValue value = Eval(formula, options);
        Assert.AreEqual(CellValueKind.Number, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Number, formula);
    }

    private static void AssertText(string expected, string formula, ChartWorkbookOptions? options = null)
    {
        CellValue value = Eval(formula, options);
        Assert.AreEqual(CellValueKind.Text, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Text, formula);
    }

    private static void AssertError(CellError expected, string formula)
    {
        CellValue value = Eval(formula);
        Assert.AreEqual(CellValueKind.Error, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Error, formula);
    }

    private static ChartWorkbookOptions German()
    {
        return ChartWorkbookOptions.Default with { FormatCulture = NumberFormatCulture.FromLanguageTag("de-DE") };
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Registration.

    [TestMethod]
    public void Register_BindsTheThirteenTextFunctions()
    {
        var bindings = new FunctionBindings();
        TextFunctions.Register(bindings);

        for (FormulaFunctionId id = FormulaFunctionId.Text; id <= FormulaFunctionId.Rept; id++)
        {
            Assert.IsNotNull(bindings.Get(id), id.ToString());
            Assert.IsNotNull(FunctionBindings.Default.Get(id), id.ToString());
        }

        Assert.IsNull(bindings.Get(FormulaFunctionId.IfError), "only the text functions are bound by Register");
        Assert.Throws<ArgumentNullException>(() => TextFunctions.Register(null!));
    }

    [TestMethod]
    [DataRow("LEFT()")]
    [DataRow("LEFT(\"a\",1,2)")]
    [DataRow("MID(\"abc\",1)")]
    [DataRow("REPT(\"a\")")]
    [DataRow("TEXT(1)")]
    [DataRow("FIND(\"a\")")]
    [DataRow("SUBSTITUTE(\"a\",\"b\")")]
    [DataRow("LEN(\"a\",\"b\")")]
    public void ArgumentCountsOutsideTheTableAreValueErrors(string formula)
    {
        AssertError(CellError.Value, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // TEXT.

    [TestMethod]
    [DataRow("TEXT(1234.5,\"#,##0.00\")", "1,234.50")]
    [DataRow("TEXT(0.256,\"0.0%\")", "25.6%")]
    [DataRow("TEXT(44197,\"yyyy-mm-dd\")", "2021-01-01")]
    [DataRow("TEXT(-5,\"0;(0)\")", "(5)")]
    [DataRow("TEXT(0,\"0;-0;\"\"zero\"\"\")", "zero")]
    [DataRow("TEXT(1234.5,\"000000\")", "001235")]
    [DataRow("TEXT(0.5,\"h:mm AM/PM\")", "12:00 PM")]
    [DataRow("TEXT(1234.5,\"0.0E+00\")", "1.2E+03")]
    [DataRow("TEXT(A2,\"0.0\")", "1234.5")]
    public void Text_FormatsANumberByTheNumberFormatEngine(string formula, string expected)
    {
        AssertText(expected, formula);
    }

    [TestMethod]
    [DataRow("TEXT(1/3,\"General\")", "0.333333333")]
    [DataRow("TEXT(123456789012,\"General\")", "1.23457E+11")]
    [DataRow("TEXT(12345678901,\"General\")", "12345678901")]
    [DataRow("TEXT(0.00001,\"General\")", "0.00001")]
    public void Text_FormatsGeneralInCellMode(string formula, string expected)
    {
        AssertText(expected, formula);
    }

    [TestMethod]
    [DataRow("TEXT(A3,\"0\")", "TRUE")]
    [DataRow("TEXT(\"abc\",\"0\")", "abc")]
    [DataRow("TEXT(\"abc\",\"\"\"<\"\"@\"\">\"\"\")", "<abc>")]
    [DataRow("TEXT(\"12\",\"0.00\")", "12.00")]
    [DataRow("TEXT(A4,\"0.0\")", "0.0")]
    [DataRow("TEXT(5,\"\")", "")]
    public void Text_HandlesTextBooleansAndEmptyValues(string formula, string expected)
    {
        AssertText(expected, formula);
    }

    [TestMethod]
    public void Text_UsesTheFormatCultureForSeparators()
    {
        AssertText("1.234,50", "TEXT(1234.5,\"#,##0.00\")", German());
        AssertText("0,5", "TEXT(0.5,\"0.0\")", German());
        AssertText("1,234.50", "TEXT(1234.5,\"#,##0.00\")");
    }

    [TestMethod]
    public void Text_ErrorsAndInvalidFormatCodes_AreErrors()
    {
        AssertError(CellError.NA, "TEXT(A7,\"0\")");
        AssertError(CellError.NA, "TEXT(1,A7)");
        AssertError(CellError.Value, "TEXT(5,\"0;0;0;0;0\")");
        AssertError(CellError.Value, "TEXT(5,\"0.00\"\"\")");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // VALUE.

    [TestMethod]
    [DataRow("VALUE(\"1,234.5\")", 1234.5d)]
    [DataRow("VALUE(\"12%\")", 0.12d)]
    [DataRow("VALUE(\"(5)\")", -5d)]
    [DataRow("VALUE(\" 7 \")", 7d)]
    [DataRow("VALUE(\"1E3\")", 1000d)]
    [DataRow("VALUE(\"12:00\")", 0.5d)]
    [DataRow("VALUE(\"2021-01-01\")", 44197d)]
    [DataRow("VALUE(3)", 3d)]
    [DataRow("VALUE(A9)", 5d)]
    [DataRow("VALUE(A4)", 0d)]
    public void Value_ConvertsTextByTheTextToNumberRules(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void Value_ReadsTheNumbersOfTheFormatCulture()
    {
        AssertNumber(1.5, "VALUE(\"1,5\")", German());
        AssertNumber(1234.5, "VALUE(\"1.234,5\")", German());
    }

    [TestMethod]
    public void Value_TextThatIsNoNumberBooleansAndErrors_AreErrors()
    {
        AssertError(CellError.Value, "VALUE(\"abc\")");
        AssertError(CellError.Value, "VALUE(\"\")");
        AssertError(CellError.Value, "VALUE(A3)");
        AssertError(CellError.Value, "VALUE(A1)");
        AssertError(CellError.NA, "VALUE(A7)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // LEFT and RIGHT.

    [TestMethod]
    [DataRow("LEFT(A1,5)", "Hello")]
    [DataRow("LEFT(A1)", "H")]
    [DataRow("LEFT(\"abc\",10)", "abc")]
    [DataRow("LEFT(\"abc\",0)", "")]
    [DataRow("LEFT(\"abc\",)", "")]
    [DataRow("LEFT(12345,2)", "12")]
    [DataRow("LEFT(\"abc\",1.9)", "a")]
    [DataRow("LEFT(A3,2)", "TR")]
    [DataRow("LEFT(A4,2)", "")]
    public void Left_TakesTheFirstCodeUnits(string formula, string expected)
    {
        AssertText(expected, formula);
    }

    [TestMethod]
    [DataRow("RIGHT(A1,5)", "World")]
    [DataRow("RIGHT(A1)", "d")]
    [DataRow("RIGHT(\"abc\",10)", "abc")]
    [DataRow("RIGHT(\"abc\",0)", "")]
    [DataRow("RIGHT(1234.5,2)", ".5")]
    [DataRow("RIGHT(\"abc\",1.9)", "c")]
    public void Right_TakesTheLastCodeUnits(string formula, string expected)
    {
        AssertText(expected, formula);
    }

    [TestMethod]
    public void LeftAndRight_CountCodeUnitsAndCanCutASurrogatePair()
    {
        AssertText("\U0001F600", "LEFT(A8,2)");
        AssertText("\uD83D", "LEFT(A8,1)");
        AssertText("\uDE00x", "RIGHT(A8,2)");
    }

    [TestMethod]
    [DataRow("LEFT(\"abc\",-1)")]
    [DataRow("RIGHT(\"abc\",-1)")]
    [DataRow("LEFT(\"abc\",-0.5)")]
    [DataRow("RIGHT(\"abc\",\"x\")")]
    public void LeftAndRight_ANegativeOrNonNumericCount_IsAValueError(string formula)
    {
        AssertError(CellError.Value, formula);
    }

    [TestMethod]
    public void LeftAndRight_ErrorArgumentsAreTheResult()
    {
        AssertError(CellError.NA, "LEFT(A7,1)");
        AssertError(CellError.NA, "RIGHT(\"abc\",A7)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // MID.

    [TestMethod]
    [DataRow("MID(A1,7,5)", "World")]
    [DataRow("MID(\"abc\",2,100)", "bc")]
    [DataRow("MID(\"abc\",4,2)", "")]
    [DataRow("MID(\"abc\",3,0)", "")]
    [DataRow("MID(\"abcdef\",2.9,2.9)", "bc")]
    [DataRow("MID(12345,2,3)", "234")]
    [DataRow("MID(A8,3,1)", "x")]
    public void Mid_TakesCodeUnitsFromAPosition(string formula, string expected)
    {
        AssertText(expected, formula);
    }

    [TestMethod]
    [DataRow("MID(\"abc\",0,1)")]
    [DataRow("MID(\"abc\",0.5,1)")]
    [DataRow("MID(\"abc\",1,-1)")]
    [DataRow("MID(\"abc\",\"x\",1)")]
    public void Mid_ABadStartOrCount_IsAValueError(string formula)
    {
        AssertError(CellError.Value, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // LEN.

    [TestMethod]
    [DataRow("LEN(A1)", 11d)]
    [DataRow("LEN(A8)", 3d)]
    [DataRow("LEN(A2)", 6d)]
    [DataRow("LEN(A3)", 4d)]
    [DataRow("LEN(A4)", 0d)]
    [DataRow("LEN(\"\")", 0d)]
    [DataRow("LEN(REPT(\"a\",32767))", 32767d)]
    public void Len_CountsUtf16CodeUnits(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void Len_AnErrorArgumentIsTheResult()
    {
        AssertError(CellError.NA, "LEN(A7)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // FIND and SEARCH.

    [TestMethod]
    [DataRow("FIND(\"o\",A1)", 5d)]
    [DataRow("FIND(\"o\",A1,6)", 8d)]
    [DataRow("FIND(\"\",\"abc\")", 1d)]
    [DataRow("FIND(\"\",\"abc\",3)", 3d)]
    [DataRow("FIND(\"*\",\"a*b\")", 2d)]
    [DataRow("FIND(\"ab\",\"abab\",2)", 3d)]
    [DataRow("FIND(\"x\",A8)", 3d)]
    [DataRow("FIND(5,\"a5\")", 2d)]
    public void Find_FindsTheFirstCaseSensitiveOccurrence(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("FIND(\"O\",A1)")]
    [DataRow("FIND(\"x\",\"abc\")")]
    [DataRow("FIND(\"a\",\"abc\",4)")]
    [DataRow("FIND(\"a\",\"abc\",0)")]
    [DataRow("FIND(\"a?\",\"abc\")")]
    [DataRow("FIND(\"a\",\"abc\",\"x\")")]
    public void Find_NotFoundOrStartOutOfRange_IsAValueError(string formula)
    {
        AssertError(CellError.Value, formula);
    }

    [TestMethod]
    [DataRow("SEARCH(\"O\",A1)", 5d)]
    [DataRow("SEARCH(\"w*d\",A1)", 7d)]
    [DataRow("SEARCH(\"l?o\",A1)", 3d)]
    [DataRow("SEARCH(\"~*\",\"a*b\")", 2d)]
    [DataRow("SEARCH(\"~?\",\"what?\")", 5d)]
    [DataRow("SEARCH(\"*\",\"abc\")", 1d)]
    [DataRow("SEARCH(\"b*\",\"abcb\")", 2d)]
    [DataRow("SEARCH(\"L\",\"Hello\",4)", 4d)]
    [DataRow("SEARCH(\"\",\"abc\",2)", 2d)]
    [DataRow("SEARCH(\"a*c\",\"abcabc\")", 1d)]
    [DataRow("SEARCH(\"*c\",\"abc\",2)", 2d)]
    [DataRow("SEARCH(\"b~\",\"ab~\")", 2d)]
    public void Search_FindsTheFirstOccurrenceWithoutRegardToCaseAndWithWildcards(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("SEARCH(\"z\",\"abc\")")]
    [DataRow("SEARCH(\"l\",\"Hello\",5)")]
    [DataRow("SEARCH(\"a\",\"abc\",0)")]
    [DataRow("SEARCH(\"a\",\"abc\",4)")]
    [DataRow("SEARCH(\"x*\",\"abc\")")]
    public void Search_NotFoundOrStartOutOfRange_IsAValueError(string formula)
    {
        AssertError(CellError.Value, formula);
    }

    [TestMethod]
    public void Search_APatternThatCannotMatchALongTextEnds()
    {
        // Every start position would retry the stars over 30,000 letters; the step budget ends the search with the same error as "not found".
        AssertError(CellError.Value, "SEARCH(\"a\"&REPT(\"*a\",100)&\"b\",REPT(\"a\",30000))");
        AssertNumber(29900, "SEARCH(\"a\"&REPT(\"*a\",100),REPT(\"a\",30000),29900)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // UPPER and LOWER.

    [TestMethod]
    [DataRow("UPPER(A1)", "HELLO WORLD")]
    [DataRow("LOWER(A1)", "hello world")]
    [DataRow("UPPER(\"i\")", "I")]
    [DataRow("LOWER(\"I\")", "i")]
    [DataRow("UPPER(\"stra\u00DFe\")", "STRA\u00DFE")]
    [DataRow("LOWER(\"\u00C0\u00C9\")", "\u00E0\u00E9")]
    [DataRow("UPPER(1.5)", "1.5")]
    [DataRow("UPPER(A3)", "TRUE")]
    [DataRow("LOWER(A3)", "true")]
    [DataRow("UPPER(A4)", "")]
    public void UpperAndLower_MapCaseInvariantly(string formula, string expected)
    {
        AssertText(expected, formula);
    }

    [TestMethod]
    public void UpperAndLower_AnErrorArgumentIsTheResult()
    {
        AssertError(CellError.NA, "UPPER(A7)");
        AssertError(CellError.NA, "LOWER(A7)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // TRIM.

    [TestMethod]
    [DataRow("TRIM(A5)", "a b")]
    [DataRow("TRIM(\"a\")", "a")]
    [DataRow("TRIM(\"   \")", "")]
    [DataRow("TRIM(\"a  b   c\")", "a b c")]
    [DataRow("TRIM(A10)", "a\t b")]
    [DataRow("TRIM(A11)", "\u00A0x\u00A0")]
    [DataRow("TRIM(12)", "12")]
    public void Trim_RemovesSpacesOnlyAndReducesInnerRuns(string formula, string expected)
    {
        AssertText(expected, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // SUBSTITUTE.

    [TestMethod]
    [DataRow("SUBSTITUTE(\"banana\",\"a\",\"o\")", "bonono")]
    [DataRow("SUBSTITUTE(\"banana\",\"a\",\"o\",2)", "banona")]
    [DataRow("SUBSTITUTE(\"banana\",\"A\",\"o\")", "banana")]
    [DataRow("SUBSTITUTE(\"aaa\",\"aa\",\"b\")", "ba")]
    [DataRow("SUBSTITUTE(\"aaa\",\"aa\",\"b\",2)", "aaa")]
    [DataRow("SUBSTITUTE(\"abc\",\"\",\"x\")", "abc")]
    [DataRow("SUBSTITUTE(\"abc\",\"b\",\"\",1)", "ac")]
    [DataRow("SUBSTITUTE(123,2,\"x\")", "1x3")]
    [DataRow("SUBSTITUTE(\"abc\",\"c\",\"dd\",1.9)", "abdd")]
    [DataRow("SUBSTITUTE(\"abc\",\"b\",\"x\",5)", "abc")]
    [DataRow("SUBSTITUTE(A1,\"World\",\"There\")", "Hello There")]
    public void Substitute_ReplacesCaseSensitiveOccurrences(string formula, string expected)
    {
        AssertText(expected, formula);
    }

    [TestMethod]
    [DataRow("SUBSTITUTE(\"abc\",\"b\",\"x\",0)")]
    [DataRow("SUBSTITUTE(\"abc\",\"b\",\"x\",)")]
    [DataRow("SUBSTITUTE(\"abc\",\"b\",\"x\",-1)")]
    [DataRow("SUBSTITUTE(REPT(\"a\",20000),\"a\",\"bb\")")]
    public void Substitute_ABadInstanceOrATooLongResult_IsAValueError(string formula)
    {
        AssertError(CellError.Value, formula);
    }

    [TestMethod]
    public void Substitute_AnErrorArgumentIsTheResult()
    {
        AssertError(CellError.NA, "SUBSTITUTE(A7,\"a\",\"b\")");
        AssertError(CellError.NA, "SUBSTITUTE(\"a\",A7,\"b\")");
        AssertError(CellError.NA, "SUBSTITUTE(\"a\",\"a\",\"b\",A7)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // REPT.

    [TestMethod]
    [DataRow("REPT(\"ab\",3)", "ababab")]
    [DataRow("REPT(\"x\",0)", "")]
    [DataRow("REPT(\"\",5)", "")]
    [DataRow("REPT(\"\",1000000000)", "")]
    [DataRow("REPT(\"x\",2.9)", "xx")]
    [DataRow("REPT(5,2)", "55")]
    public void Rept_RepeatsATextATruncatedNumberOfTimes(string formula, string expected)
    {
        AssertText(expected, formula);
    }

    [TestMethod]
    public void Rept_StopsAtTheTextLimit()
    {
        AssertNumber(32766, "LEN(REPT(\"ab\",16383))");
        AssertNumber(32767, "LEN(REPT(\"a\",32767))");
        AssertError(CellError.Value, "REPT(\"ab\",16384)");
        AssertError(CellError.Value, "REPT(\"a\",32768)");
        AssertError(CellError.Value, "REPT(\"a\",1E+300)");
    }

    [TestMethod]
    [DataRow("REPT(\"x\",-1)")]
    [DataRow("REPT(\"x\",-0.5)")]
    [DataRow("REPT(\"x\",\"y\")")]
    public void Rept_ANegativeOrNonNumericCount_IsAValueError(string formula)
    {
        AssertError(CellError.Value, formula);
    }

    [TestMethod]
    public void Rept_AnErrorArgumentIsTheResult()
    {
        AssertError(CellError.NA, "REPT(A7,2)");
        AssertError(CellError.NA, "REPT(\"a\",A7)");
    }

    [TestMethod]
    public void TextResults_OverTheLimit_AreValueErrors()
    {
        // The text of 32,767 code units is the longest there is; doubling its 16,384 letters "a" takes it past the limit.
        AssertNumber(32767, "LEN(REPT(\"ab\",16383)&\"a\")");
        AssertError(CellError.Value, "SUBSTITUTE(REPT(\"ab\",16383)&\"a\",\"a\",\"aa\")");
    }
}
