// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Formulas;

/// <summary>
/// Tests of the operators, coercion and comparison (T16.20.08, spec 16 FR-CHM-303 and FR-CHM-322, sections 6.11.2, 6.11.3, 6.11.3.1, 6.11.4,
/// 6.11.7 and 6.12.7): every operator, each cell of the coercion table, number to text, text to number with the culture, comparison ordering,
/// 15-digit equality, error precedence, implicit intersection and the seams for functions and cell values. Expected numbers come from C#
/// arithmetic on the same operands or from the worked examples of the spec; serials of dates are day counts computed with <see cref="DateTime"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-303")]
[Requirement("FR-CHM-322")]
public sealed class FormulaEvaluatorTests
{
    // Sheet1: A1 10, A2 "5", A3 TRUE, A4 empty, A5 #N/A, A6 32,767 'a', A7 empty; B1:B5 1..5 ten times; row 10 A10:E10 100..104.
    // Sheet2: B1:B5 hold 1000 + row.
    private static ChartWorkbook NewBook(ChartWorkbookOptions? options = null)
    {
        var book = new ChartWorkbook(options ?? ChartWorkbookOptions.Default);
        Worksheet sheet = book.AddWorksheet("Sheet1");
        Worksheet other = book.AddWorksheet("Sheet2");
        sheet.Store.SetValue(0, 0, CellValue.FromNumber(10));
        sheet.Store.SetValue(1, 0, CellValue.FromText("5"));
        sheet.Store.SetValue(2, 0, CellValue.FromBoolean(true));
        sheet.Store.SetValue(4, 0, CellValue.FromError(CellError.NA));
        sheet.Store.SetValue(5, 0, CellValue.FromText(new string('a', 32_767)));
        for (int row = 0; row < 5; row++)
        {
            sheet.Store.SetValue(row, 1, CellValue.FromNumber((row + 1) * 10));
            other.Store.SetValue(row, 1, CellValue.FromNumber(1000 + row + 1));
        }

        for (int column = 0; column < 5; column++)
        {
            sheet.Store.SetValue(9, column, CellValue.FromNumber(100 + column));
        }

        return book;
    }

    private static FormulaEvaluator Evaluator(ChartWorkbook book, (int Row, int Column)? cell, IFormulaFunctions? functions = null, IFormulaCellValues? cells = null)
    {
        return new FormulaEvaluator(new ReferenceResolver(book, book.Worksheets[0]), cell, functions, cells);
    }

    // The formula sits in J20 (row 19, column 9) unless a test says otherwise.
    private static CellValue Eval(string formula, ChartWorkbook? book = null, (int Row, int Column)? cell = null, IFormulaFunctions? functions = null)
    {
        book ??= NewBook();
        FormulaExpression tree = FormulaParser.Parse(formula, FormulaParseContext.CellFormula, book.Options);
        return Evaluator(book, cell ?? (19, 9), functions).EvaluateResult(tree);
    }

    private static void AssertNumber(double expected, string formula, ChartWorkbook? book = null, (int Row, int Column)? cell = null)
    {
        CellValue value = Eval(formula, book, cell);
        Assert.AreEqual(CellValueKind.Number, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Number, formula);
    }

    private static void AssertText(string expected, string formula, ChartWorkbook? book = null)
    {
        CellValue value = Eval(formula, book);
        Assert.AreEqual(CellValueKind.Text, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Text, formula);
    }

    private static void AssertBoolean(bool expected, string formula, ChartWorkbook? book = null)
    {
        CellValue value = Eval(formula, book);
        Assert.AreEqual(CellValueKind.Boolean, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Boolean, formula);
    }

    private static void AssertError(CellError expected, string formula, ChartWorkbook? book = null, (int Row, int Column)? cell = null, IFormulaFunctions? functions = null)
    {
        CellValue value = Eval(formula, book, cell, functions);
        Assert.AreEqual(CellValueKind.Error, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Error, formula);
    }

    private static double Serial(int year, int month, int day)
    {
        return (new DateTime(year, month, day) - new DateTime(1899, 12, 30)).TotalDays;
    }

    private static double? Convert(string text, NumberFormatCulture? culture = null, DateSystem system = DateSystem.Excel1900)
    {
        return TextToNumber.TryConvert(text, culture ?? NumberFormatCulture.Invariant, system, out double value) ? value : null;
    }

    private sealed class StubFunctions : IFormulaFunctions
    {
        public FormulaValue Call(FormulaFunctionCallExpression call, FormulaEvaluator evaluator)
        {
            switch (call.Name.ToUpperInvariant())
            {
                case "PICK":
                    // A function that returns a reference, as INDEX does: B2 of the formula's worksheet.
                    FormulaExpression b2 = FormulaParser.Parse("B2");
                    return evaluator.References.TryResolve(b2, out ReferenceValue? reference)
                        ? FormulaValue.FromReference(reference)
                        : FormulaValue.FromError(CellError.Ref);
                case "SEVEN":
                    return FormulaValue.FromScalar(CellValue.FromNumber(7));
                case "CELLS":
                    // Counts the cells of its argument, evaluated without reduction.
                    FormulaValue argument = evaluator.Evaluate(call.Arguments[0]);
                    return argument.IsError
                        ? argument
                        : FormulaValue.FromScalar(CellValue.FromNumber(argument.Kind == FormulaValueKind.Reference ? argument.Reference!.GetCellCount(false) : 1));
                default:
                    return FormulaValue.FromError(CellError.Name);
            }
        }
    }

    private sealed class FixedCells(CellValue value) : IFormulaCellValues
    {
        public int Reads { get; private set; }

        public CellValue Read(Worksheet sheet, int row, int column)
        {
            Reads++;
            return value;
        }
    }

    // ------------------------------------------------------------------ operators

    [TestMethod]
    public void ArithmeticOperators_FollowBinary64()
    {
        AssertNumber(3, "1+2");
        AssertNumber(-2, "5-7");
        AssertNumber(12, "3*4");
        AssertNumber(3.5, "7/2");
        AssertNumber(1024, "2^10");
        AssertNumber(0.5, "50%");
        AssertNumber(-10, "-A1");
        AssertNumber(0.1 + 0.2, "0.1+0.2");
        AssertNumber(1 - 0.9 - 0.1, "1-0.9-0.1");
        Assert.AreNotEqual(0d, Eval("1-0.9-0.1").Number, "no rounding-residue adjustment (section 6.12.7)");
        AssertNumber(2d / 3d, "2/3");
        AssertNumber(-8, "(-2)^3");
        AssertNumber(Math.Pow(2, 0.5), "2^0.5");
        AssertNumber(0.25, "2^-2");
    }

    [TestMethod]
    public void Precedence_AndLeftAssociativity_AreThoseOfTheTable()
    {
        AssertNumber(4, "-2^2");
        AssertNumber(64, "2^3^2");
        AssertNumber(7, "1+2*3");
        AssertNumber(9, "(1+2)*3");
        AssertNumber(2 * 0.03, "2*3%");
        AssertNumber(-0.05, "-5%");
        AssertNumber(1, "8/4/2");
        AssertNumber(-4, "1-2-3");
        AssertText("33", "1+2&3");
        AssertBoolean(false, "1&2=12");
        AssertBoolean(true, "1&2=\"12\"");
        AssertBoolean(true, "1+1=2");
    }

    [TestMethod]
    public void UnaryPlus_IsTheIdentity()
    {
        AssertText("5", "+A2");
        AssertText("a", "+\"a\"");
        AssertNumber(10, "+A1");
        AssertBoolean(true, "+A3");
    }

    [TestMethod]
    public void Division_ByZero_IsDiv0()
    {
        AssertError(CellError.Div0, "1/0");
        AssertError(CellError.Div0, "1/A4");
        AssertError(CellError.Div0, "0/0");
        AssertError(CellError.Div0, "1/\"0\"");
    }

    [TestMethod]
    public void Power_FollowsThePowerFunction()
    {
        AssertError(CellError.Num, "0^0");
        AssertError(CellError.Div0, "0^-1");
        AssertError(CellError.Num, "(-8)^(1/3)");
        AssertNumber(0, "0^2");
        AssertNumber(1, "5^0");
        AssertError(CellError.Num, "10^400");
    }

    [TestMethod]
    public void NonFiniteResults_AreNum_AndNegativeZeroIsZero()
    {
        AssertError(CellError.Num, "1E308*10");
        AssertError(CellError.Num, "-1E308-1E308");
        Assert.AreEqual(CellError.Num, Coercion.NumberResult(double.NaN).Error);
        Assert.AreEqual(CellError.Num, Coercion.NumberResult(double.PositiveInfinity).Error);
        Assert.AreEqual(CellError.Num, Coercion.NumberResult(double.NegativeInfinity).Error);

        foreach (string formula in new[] { "-0", "0*-1", "-A4", "-(1-1)", "0/-5" })
        {
            CellValue value = Eval(formula);
            Assert.AreEqual(CellValueKind.Number, value.Kind, formula);
            Assert.AreEqual(0L, BitConverter.DoubleToInt64Bits(value.Number), formula + " is positive zero");
        }

        Assert.AreEqual(0L, BitConverter.DoubleToInt64Bits(Coercion.NumberResult(-0d).Number));
    }

    [TestMethod]
    public void Concatenation_JoinsText_UpToTheLimit()
    {
        AssertText("ab", "\"a\"&\"b\"");
        AssertText("10x", "A1&\"x\"");
        AssertText(new string('a', 32_767), "A6&\"\"");
        AssertText(new string('a', 32_767), "A6&A4");
        AssertError(CellError.Value, "A6&\"b\"");
        AssertError(CellError.Value, "\"b\"&A6");
    }

    [TestMethod]
    public void Comparisons_GiveBooleans()
    {
        AssertBoolean(true, "1=1");
        AssertBoolean(false, "1<>1");
        AssertBoolean(true, "1<2");
        AssertBoolean(true, "2<=2");
        AssertBoolean(false, "1>2");
        AssertBoolean(true, "2>=2");
        AssertBoolean(false, "3<=2");
        AssertBoolean(true, "A1>B1-1");
    }

    // ------------------------------------------------------------------ coercion (section 6.11.3)

    [TestMethod]
    public void Coercion_OfNumbers()
    {
        var number = CellValue.FromNumber(2.5);
        Assert.AreEqual(number, Coercion.ToNumber(number, NumberFormatCulture.Invariant, DateSystem.Excel1900));
        Assert.AreEqual(CellValue.FromText("2.5"), Coercion.ToText(number));
        Assert.AreEqual(CellValue.FromBoolean(true), Coercion.ToBoolean(number));
        Assert.AreEqual(CellValue.FromBoolean(false), Coercion.ToBoolean(CellValue.FromNumber(0)));
        Assert.AreEqual(CellValue.FromBoolean(true), Coercion.ToBoolean(CellValue.FromNumber(-0.001)));
        AssertNumber(11, "A1+1");
        AssertText("10", "A1&\"\"");
    }

    [TestMethod]
    public void Coercion_OfText()
    {
        Assert.AreEqual(CellValue.FromNumber(5), Coercion.ToNumber(CellValue.FromText("5"), NumberFormatCulture.Invariant, DateSystem.Excel1900));
        Assert.AreEqual(CellValue.FromError(CellError.Value), Coercion.ToNumber(CellValue.FromText("abc"), NumberFormatCulture.Invariant, DateSystem.Excel1900));
        Assert.AreEqual(CellValue.FromText("s"), Coercion.ToText(CellValue.FromText("s")));
        Assert.AreEqual(CellValue.FromBoolean(true), Coercion.ToBoolean(CellValue.FromText("true")));
        Assert.AreEqual(CellValue.FromBoolean(true), Coercion.ToBoolean(CellValue.FromText("TRUE")));
        Assert.AreEqual(CellValue.FromBoolean(false), Coercion.ToBoolean(CellValue.FromText("False")));
        Assert.AreEqual(CellValue.FromError(CellError.Value), Coercion.ToBoolean(CellValue.FromText("yes")));
        Assert.AreEqual(CellValue.FromError(CellError.Value), Coercion.ToBoolean(CellValue.FromText("1")));
        AssertNumber(6, "A2+1");
        AssertNumber(6, "\"2\"*\"3\"");
        AssertNumber(8, "\"2\"^\"3\"");
        AssertNumber(-5, "-A2");
        AssertNumber(0.05, "A2%");
        AssertError(CellError.Value, "\"abc\"+1");
        AssertError(CellError.Value, "\"\"+1");
        AssertError(CellError.Value, "1-\"x\"");
    }

    [TestMethod]
    public void Coercion_OfBooleans()
    {
        Assert.AreEqual(CellValue.FromNumber(1), Coercion.ToNumber(CellValue.FromBoolean(true), NumberFormatCulture.Invariant, DateSystem.Excel1900));
        Assert.AreEqual(CellValue.FromNumber(0), Coercion.ToNumber(CellValue.FromBoolean(false), NumberFormatCulture.Invariant, DateSystem.Excel1900));
        Assert.AreEqual(CellValue.FromText("TRUE"), Coercion.ToText(CellValue.FromBoolean(true)));
        Assert.AreEqual(CellValue.FromText("FALSE"), Coercion.ToText(CellValue.FromBoolean(false)));
        Assert.AreEqual(CellValue.FromBoolean(false), Coercion.ToBoolean(CellValue.FromBoolean(false)));
        AssertNumber(2, "TRUE+1");
        AssertNumber(0, "FALSE*5");
        AssertNumber(11, "A3+A1");
        AssertText("TRUE", "A3&\"\"");
        AssertText("FALSE1", "FALSE&1");
    }

    [TestMethod]
    public void Coercion_OfEmptyCells()
    {
        Assert.AreEqual(CellValue.FromNumber(0), Coercion.ToNumber(CellValue.Empty, NumberFormatCulture.Invariant, DateSystem.Excel1900));
        Assert.AreEqual(CellValue.FromText(string.Empty), Coercion.ToText(CellValue.Empty));
        Assert.AreEqual(CellValue.FromBoolean(false), Coercion.ToBoolean(CellValue.Empty));
        AssertNumber(1, "A4+1");
        AssertText("x", "A4&\"x\"");
        AssertNumber(0, "A4", cell: null);

        ChartWorkbook book = NewBook();
        FormulaExpression tree = FormulaParser.Parse("A4");
        Assert.IsTrue(Evaluator(book, (19, 9)).EvaluateScalar(tree).IsEmpty, "an argument keeps the empty value");
        Assert.AreEqual(CellValue.FromNumber(0), Evaluator(book, (19, 9)).EvaluateResult(tree), "a formula result shows 0");
    }

    [TestMethod]
    public void Coercion_OfErrors_GivesTheError()
    {
        var error = CellValue.FromError(CellError.NA);
        Assert.AreEqual(error, Coercion.ToNumber(error, NumberFormatCulture.Invariant, DateSystem.Excel1900));
        Assert.AreEqual(error, Coercion.ToText(error));
        Assert.AreEqual(error, Coercion.ToBoolean(error));
        AssertError(CellError.NA, "A5+1");
        AssertError(CellError.NA, "A5&\"\"");
        AssertError(CellError.NA, "-A5");
        AssertError(CellError.NA, "A5%");
        AssertError(CellError.NA, "A5=1");
    }

    [TestMethod]
    public void Coercion_OfMultiCellReferences_UsesImplicitIntersection()
    {
        // B1:B5 is one column: the cell in the formula's row.
        AssertNumber(21, "B1:B5+1", cell: (1, 9));
        AssertNumber(51, "B1:B5+1", cell: (4, 9));
        AssertError(CellError.Value, "B1:B5+1", cell: (19, 9));
        AssertNumber(1004, "Sheet2!B1:B5+1", cell: (2, 9));

        // A10:E10 is one row: the cell in the formula's column.
        AssertNumber(102, "A10:E10", cell: (30, 2));
        AssertError(CellError.Value, "A10:E10", cell: (30, 7));

        // Whole columns and rows intersect as well.
        AssertNumber(30, "B:B", cell: (2, 9));
        AssertNumber(103, "10:10*1", cell: (40, 3));

        // Two dimensions, several areas, three dimensions, no formula cell.
        AssertError(CellError.Value, "A1:B5+0", cell: (1, 0));
        AssertError(CellError.Value, "(B1,B2)+0", cell: (1, 9));
        AssertError(CellError.Value, "Sheet1:Sheet2!B2+0", cell: (1, 9));
        CellValue noCell = Evaluator(NewBook(), null).EvaluateResult(FormulaParser.Parse("B1:B5+1"));
        Assert.AreEqual(CellValue.FromError(CellError.Value), noCell);
        Assert.AreEqual(CellValue.FromNumber(11), Evaluator(NewBook(), null).EvaluateResult(FormulaParser.Parse("B1+1")));

        // An array gives its top-left element.
        AssertNumber(4, "{3,4;5,6}+1");
        AssertText("x", "{\"x\",2}&\"\"");
    }

    [TestMethod]
    public void ImplicitIntersectionOperator_ReducesToOneCell()
    {
        AssertNumber(20, "@B1:B5", cell: (1, 9));
        AssertError(CellError.Value, "@B1:B5", cell: (8, 9));
        AssertNumber(3, "@{3,4}");

        // @ keeps a reference, so a function still sees a cell.
        Assert.AreEqual(CellValue.FromNumber(1), Eval("CELLS(@B1:B5)", cell: (1, 9), functions: new StubFunctions()));
        Assert.AreEqual(CellValue.FromNumber(5), Eval("CELLS(B1:B5)", cell: (1, 9), functions: new StubFunctions()));
    }

    // ------------------------------------------------------------------ number to text (section 6.11.3.1)

    [TestMethod]
    public void NumberToText_FollowsTheSpecExamples()
    {
        AssertText("0.333333333333333", "1/3&\"\"");
        AssertText("1E+15", "10^15&\"\"");
        AssertText("100000000000000", "10^14&\"\"");
        AssertText("0.3", "0.1+0.2&\"\"");
        AssertText("1.4142135623731", "2^0.5&\"\"");
        AssertText("-1.5", "-1.5&\"\"");
    }

    [TestMethod]
    [DataRow(0d, "0")]
    [DataRow(-0d, "0")]
    [DataRow(1d, "1")]
    [DataRow(-42d, "-42")]
    [DataRow(1e-9, "0.000000001")]
    [DataRow(1e-10, "1E-10")]
    [DataRow(1.5e-10, "1.5E-10")]
    [DataRow(123456789012345d, "123456789012345")]
    [DataRow(999999999999999d, "999999999999999")]
    [DataRow(9999999999999999d, "1E+16")]
    [DataRow(123456789012345678d, "1.23456789012346E+17")]
    [DataRow(1e100, "1E+100")]
    [DataRow(-2.5e-200, "-2.5E-200")]
    [DataRow(1.7976931348623157e308, "1.79769313486232E+308")]
    [DataRow(4.9406564584124654e-324, "4.94065645841247E-324")]
    [DataRow(0.1, "0.1")]
    [DataRow(12345.678, "12345.678")]
    [DataRow(0.000123456789012345678, "0.000123456789012346")]
    public void NumberToText_RoundsTo15Digits(double number, string expected)
    {
        Assert.AreEqual(expected, Coercion.NumberToText(number));
    }

    // ------------------------------------------------------------------ text to number (section 6.11.7)

    [TestMethod]
    public void TextToNumber_ReadsNumbers()
    {
        Assert.AreEqual(12d, Convert(" 12 "));
        Assert.AreEqual(1234.5, Convert("1,234.5"));
        Assert.AreEqual(1234567d, Convert("1,234,567"));
        Assert.AreEqual(-5d, Convert("(5)"));
        Assert.AreEqual(-5d, Convert("-$5"));
        Assert.AreEqual(5d, Convert("+5"));
        Assert.AreEqual(5d, Convert("$5"));
        Assert.AreEqual(5d, Convert("5$"));
        Assert.AreEqual(-1234.5, Convert("($1,234.50)"));
        Assert.AreEqual(0.5, Convert("50%"));
        Assert.AreEqual(0.011, Convert("1.1%"));
        Assert.AreEqual(1000d, Convert("1E3"));
        Assert.AreEqual(0.01, Convert("1e-2"));
        Assert.AreEqual(1.5e10, Convert("1.5E+10"));
        Assert.AreEqual(0.5, Convert(".5"));
        Assert.AreEqual(5d, Convert("5."));
        Assert.AreEqual(0.1, Convert("0.1"));
        Assert.AreEqual(0.3, Convert("0.3"));
        Assert.AreEqual(0L, BitConverter.DoubleToInt64Bits(Convert("-0")!.Value));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("abc")]
    [DataRow("1,23")]
    [DataRow("1,2345")]
    [DataRow("12,34,567")]
    [DataRow(",123")]
    [DataRow("$-5")]
    [DataRow("(-5)")]
    [DataRow("()")]
    [DataRow("-")]
    [DataRow("$")]
    [DataRow(".")]
    [DataRow("1E")]
    [DataRow("E5")]
    [DataRow("1E400")]
    [DataRow("5 $")]
    [DataRow("\t5")]
    [DataRow("5%%")]
    [DataRow("1.2.3")]
    public void TextToNumber_RejectsOtherText(string text)
    {
        Assert.IsNull(Convert(text), text);
    }

    [TestMethod]
    public void TextToNumber_ReadsTimes()
    {
        Assert.AreEqual(750d / 1440d, Convert("12:30"));
        Assert.AreEqual(0.75, Convert("18:00"));
        Assert.AreEqual(3723500d / 86400000d, Convert("1:02:03.5"));
        Assert.AreEqual(3723123d / 86400000d, Convert("1:02:03.123"));
        Assert.AreEqual(0.75, Convert("6:00 PM"));
        Assert.AreEqual(0.75, Convert("6:00 pm"));
        Assert.AreEqual(0.25, Convert("6:00 AM"));
        Assert.AreEqual(0d, Convert("12:00 AM"));
        Assert.AreEqual(0.5, Convert("12:00 PM"));
        Assert.IsNull(Convert("13:00 PM"));
        Assert.IsNull(Convert("24:00"));
        Assert.IsNull(Convert("12:60"));
        Assert.IsNull(Convert("12:5"));
        Assert.IsNull(Convert("1:02:03.1234"));
        Assert.IsNull(Convert("6:00PM"));
    }

    [TestMethod]
    public void TextToNumber_ReadsDates()
    {
        double serial = Serial(2023, 1, 2);
        Assert.AreEqual(44928d, serial, "independent check of the day count");
        Assert.AreEqual(serial, Convert("2023-01-02"));
        Assert.AreEqual(serial, Convert("1/2/2023"));
        Assert.AreEqual(serial, Convert("01/02/2023"));
        Assert.AreEqual(serial, Convert("2 Jan 2023"));
        Assert.AreEqual(serial, Convert("2 January 2023"));
        Assert.AreEqual(serial, Convert("2-Jan-2023"));
        Assert.AreEqual(serial, Convert("Jan 2, 2023"));
        Assert.AreEqual(serial, Convert("january 2, 2023"));
        Assert.AreEqual(serial + 0.75, Convert("1/2/2023 6:00 PM"));
        Assert.AreEqual(serial + 0.5, Convert("2023-01-02 12:00"));
        Assert.AreEqual(1d, Convert("1/1/1900"));
        Assert.AreEqual(59d, Convert("2/28/1900"));
        Assert.AreEqual(60d, Convert("2/29/1900"), "the day kept by the 1900 system");
        Assert.AreEqual(61d, Convert("3/1/1900"));
        Assert.AreEqual(2958465d, Convert("12/31/9999"));
        Assert.IsNull(Convert("12/31/1899"));
        Assert.IsNull(Convert("2/30/2023"));
        Assert.IsNull(Convert("13/1/2023"));
        Assert.IsNull(Convert("1/2/23"), "a yyyy pattern needs four digits");
        Assert.IsNull(Convert("1/2/2023 25:00"));
        Assert.IsNull(Convert("2 Foo 2023"));

        Assert.AreEqual(1d, Convert("1/2/1904", system: DateSystem.Excel1904));
        Assert.AreEqual(serial - 1462, Convert("1/2/2023", system: DateSystem.Excel1904));
        Assert.IsNull(Convert("12/31/1903", system: DateSystem.Excel1904));
        Assert.IsNull(Convert("2/29/1900", system: DateSystem.Excel1904));
    }

    [TestMethod]
    public void TextToNumber_UsesTheFormatCulture()
    {
        var culture = new NumberFormatCulture
        {
            DecimalSeparator = ",",
            GroupSeparator = ".",
            CurrencySymbol = "€",
            ShortDatePattern = "dd.mm.yy",
            AMDesignator = "vorm.",
            PMDesignator = "nachm.",
            MonthNames = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"],
            AbbreviatedMonthNames = ["Jan", "Feb", "Mär", "Apr", "Mai", "Jun", "Jul", "Aug", "Sep", "Okt", "Nov", "Dez"],
        };

        Assert.AreEqual(1234.5, Convert("1.234,5", culture));
        Assert.AreEqual(1.5, Convert("1,5", culture));
        Assert.AreEqual(-3d, Convert("-3€", culture));
        Assert.AreEqual(0.025, Convert("2,5%", culture));
        Assert.IsNull(Convert("1,234.5", culture));
        Assert.IsNull(Convert("$5", culture));
        Assert.AreEqual(0.75, Convert("6:00 nachm.", culture));
        Assert.AreEqual(Serial(2023, 1, 2), Convert("02.01.23", culture), "yy: 00 to 29 are 2000 to 2029");
        Assert.AreEqual(Serial(1999, 1, 2), Convert("2.1.99", culture), "yy: 30 to 99 are 1930 to 1999");
        Assert.AreEqual(Serial(2023, 3, 2), Convert("2 März 2023", culture));
        Assert.AreEqual(Serial(2023, 3, 2), Convert("2-mär-2023", culture));
        Assert.IsNull(Convert("1/2/2023", culture), "the invariant short date is not the culture's");

        ChartWorkbook book = NewBook(ChartWorkbookOptions.Default with { FormatCulture = culture });
        AssertNumber(1235.5, "\"1.234,5\"+1", book);
        AssertError(CellError.Value, "\"1,234.5\"+1", book);
        AssertText("1.5", "1.5&\"\"", book);
    }

    // ------------------------------------------------------------------ comparison (section 6.11.4)

    [TestMethod]
    public void Comparison_OrdersNumbersBeforeTextBeforeBooleans()
    {
        AssertBoolean(true, "1<\"a\"");
        AssertBoolean(true, "99999<\"\"");
        AssertBoolean(true, "\"zzz\"<FALSE");
        AssertBoolean(true, "1E300<TRUE");
        AssertBoolean(true, "TRUE>1");
        AssertBoolean(false, "1=\"1\"");
        AssertBoolean(true, "1<>\"1\"");
        AssertBoolean(false, "1=TRUE");
        AssertBoolean(false, "\"TRUE\"=TRUE");
        AssertBoolean(true, "FALSE<TRUE");
        AssertBoolean(false, "TRUE<FALSE");
        AssertBoolean(true, "TRUE=TRUE");
        AssertBoolean(true, "A2>A1", null);
    }

    [TestMethod]
    public void Comparison_OfText_IsCaseInsensitive()
    {
        AssertBoolean(true, "\"abc\"=\"ABC\"");
        AssertBoolean(true, "\"a\"<\"B\"");
        AssertBoolean(true, "\"b\">\"A\"");
        AssertBoolean(true, "\"ab\"<\"abc\"");
        AssertBoolean(true, "\"\"<\"a\"");
        AssertBoolean(true, "\"Straße\"=\"STRAßE\"");
        AssertBoolean(true, "\"é\"=\"É\"");

        Assert.AreEqual(0, ValueComparer.CompareText("Ωmega", "ωMEGA"));
        Assert.IsTrue(ValueComparer.CompareText("a", "_") < 0, "code-unit order after upper-casing: 'A' (65) before '_' (95)");
        Assert.IsTrue(ValueComparer.CompareText("Z", "a") > 0, "'Z' (90) after 'A' (65)");
    }

    [TestMethod]
    public void Comparison_OfEmpty_TakesTheTypeOfTheOtherOperand()
    {
        AssertBoolean(true, "A4=0");
        AssertBoolean(true, "A4=\"\"");
        AssertBoolean(true, "A4=FALSE");
        AssertBoolean(true, "A4=A7");
        AssertBoolean(true, "A4<1");
        AssertBoolean(true, "A4>-1");
        AssertBoolean(true, "A4<\"a\"");
        AssertBoolean(true, "A4<TRUE");
        AssertBoolean(false, "A4<>0");
        AssertBoolean(true, "0=A4");
    }

    [TestMethod]
    public void Comparison_OfNumbers_IsEqualTo15SignificantDigits()
    {
        Assert.AreNotEqual(0.3, Eval("0.1+0.2").Number, "the binary64 sum is not 0.3");
        AssertBoolean(true, "0.1+0.2=0.3");
        AssertBoolean(false, "0.1+0.2<>0.3");
        AssertBoolean(false, "0.1+0.2>0.3");
        AssertBoolean(true, "0.1+0.2>=0.3");
        AssertBoolean(true, "1=1+1E-15");
        AssertBoolean(false, "1<1+1E-15");
        AssertBoolean(false, "1=1+1E-14");
        AssertBoolean(true, "1<1+1E-14");
        AssertBoolean(true, "123456789012345678=123456789012345600");
        AssertBoolean(false, "123456789012345678=123456789012340000");
        AssertBoolean(true, "-1<1");
        AssertBoolean(false, "1E-300=-1E-300");

        Assert.AreEqual(0, ValueComparer.CompareNumbers(1.0000000000000002, 1));
        Assert.AreEqual(-1, ValueComparer.CompareNumbers(-2, 1));
        Assert.AreEqual(1, ValueComparer.CompareNumbers(2, 1.9999999999999));
    }

    [TestMethod]
    public void Comparison_IsATotalOrder_ForSorting()
    {
        CellValue[] ordered =
        [
            CellValue.FromNumber(-1), CellValue.FromNumber(0), CellValue.FromNumber(1e300), CellValue.FromText(string.Empty),
            CellValue.FromText("a"), CellValue.FromText("B"), CellValue.FromBoolean(false), CellValue.FromBoolean(true),
            CellValue.FromError(CellError.Null), CellValue.FromError(CellError.NA),
        ];
        for (int i = 0; i < ordered.Length; i++)
        {
            for (int j = 0; j < ordered.Length; j++)
            {
                Assert.AreEqual(i.CompareTo(j), Math.Sign(ValueComparer.Compare(ordered[i], ordered[j])), ordered[i] + " vs " + ordered[j]);
            }
        }

        Assert.IsTrue(ValueComparer.AreEqual(CellValue.Empty, CellValue.Empty));
        Assert.IsTrue(ValueComparer.AreEqual(CellValue.Empty, CellValue.FromNumber(0)));
        Assert.IsTrue(ValueComparer.AreEqual(CellValue.FromText(string.Empty), CellValue.Empty));
    }

    // ------------------------------------------------------------------ errors (FR-CHM-322)

    [TestMethod]
    public void Errors_TheFirstInEvaluationOrderWins()
    {
        AssertError(CellError.NA, "A5+1/0");
        AssertError(CellError.Div0, "1/0+A5");
        AssertError(CellError.NA, "#N/A+#DIV/0!");
        AssertError(CellError.Div0, "#DIV/0!*#N/A");
        AssertError(CellError.NA, "(A5+1)*(1/0)");
        AssertError(CellError.Div0, "(1/0)^A5");
        AssertError(CellError.NA, "A5&#REF!");
        AssertError(CellError.Ref, "#REF!=#N/A");
        AssertError(CellError.Div0, "1=#DIV/0!");
        AssertError(CellError.Num, "#NUM!<A5");
        AssertError(CellError.NA, "\"a\"+A5", null);
        AssertError(CellError.Value, "\"a\"+\"b\"");
        AssertError(CellError.Value, "\"a\"/0", null);
        AssertError(CellError.Div0, "1/0&\"x\"");
        AssertError(CellError.Calc, "#CALC!");
        AssertError(CellError.Spill, "-#SPILL!");
        AssertError(CellError.GettingData, "#GETTING_DATA%");
        AssertError(CellError.Null, "#NULL!");
    }

    [TestMethod]
    public void ReferenceErrors_Propagate()
    {
        AssertError(CellError.Ref, "#REF!+1");
        AssertError(CellError.Ref, "Sheet1!#REF!*2");
        AssertError(CellError.Ref, "Missing!A1+1");
        AssertError(CellError.Null, "A1:A2 B1:B2");
        AssertError(CellError.Null, "(A1:A2 B1:B2)+1");
        AssertNumber(30, "B1:B5 A3:C3");
        AssertError(CellError.Ref, "A1#");
        AssertError(CellError.Name, "Undefined+1");
        AssertError(CellError.Name, "[1]Sheet1!A1+1");
        AssertError(CellError.Name, "SUM(1)", functions: null);
        AssertError(CellError.Name, "Table1[Column]");
    }

    [TestMethod]
    public void ReferenceOperators_AcceptReferencesFromFunctions()
    {
        var functions = new StubFunctions();
        Assert.AreEqual(CellValue.FromNumber(4), Eval("CELLS(A1:PICK())", functions: functions));
        Assert.AreEqual(CellValue.FromNumber(6), Eval("CELLS(PICK():C4)", functions: functions));
        Assert.AreEqual(CellValue.FromNumber(20), Eval("PICK()", functions: functions));
        Assert.AreEqual(CellValue.FromNumber(27), Eval("PICK()+SEVEN()", functions: functions));
        Assert.AreEqual(CellValue.FromError(CellError.Value), Eval("CELLS(A1:SEVEN())", functions: functions));
        Assert.AreEqual(CellValue.FromError(CellError.Name), Eval("CELLS(A1:NOPE())", functions: functions));
        Assert.AreEqual(CellValue.FromError(CellError.Value), Eval("CELLS(A1:(Sheet2!B2))", functions: functions), "operands on two worksheets");
    }

    [TestMethod]
    public void CellValues_ComeFromTheSeam_WhenGiven()
    {
        var cells = new FixedCells(CellValue.FromNumber(42));
        FormulaEvaluator evaluator = Evaluator(NewBook(), (19, 9), cells: cells);
        Assert.AreEqual(CellValue.FromNumber(43), evaluator.EvaluateResult(FormulaParser.Parse("A1+1")));
        Assert.AreEqual(CellValue.FromNumber(84), evaluator.EvaluateResult(FormulaParser.Parse("A4+Sheet2!Z9")));
        Assert.AreEqual(3, cells.Reads);
    }

    [TestMethod]
    public void LongOperatorChains_DoNotRecurse()
    {
        // 4,000 additions build a left spine as deep as the chain; the walk keeps its own stack.
        string formula = "1" + string.Concat(Enumerable.Repeat("+1", 4_000));
        AssertNumber(4_001, formula);
    }

    // ------------------------------------------------------------------ defined names (T16.20.09, FR-CHM-302)

    private static FormulaEvaluator NameEvaluator(ChartWorkbook book, string cell, Action<IReadOnlyList<DefinedName>>? onCycle = null, IFormulaFunctions? functions = null, IFormulaCellValues? cells = null)
    {
        Cell at = book.GetCell(cell);
        var names = new DefinedNameResolver(book, at.Worksheet, at.Row, at.Column, null, onCycle);
        return new FormulaEvaluator(names.CreateReferenceResolver(), (at.Row, at.Column), functions, cells);
    }

    private static CellValue EvalName(ChartWorkbook book, string formula, string cell = "Sheet1!J20", Action<IReadOnlyList<DefinedName>>? onCycle = null, IFormulaFunctions? functions = null)
    {
        return NameEvaluator(book, cell, onCycle, functions).EvaluateResult(FormulaParser.Parse(formula, FormulaParseContext.CellFormula, book.Options));
    }

    [TestMethod]
    public void Names_Constants_GiveTheirValues()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Rate", "0.25");
        book.AddDefinedName("Greeting", "\"hi\"");
        book.AddDefinedName("Neg", "-4");
        book.AddDefinedName("Pct", "50%");
        book.AddDefinedName("Flag", "TRUE");
        book.AddDefinedName("Grid", "{1,2;3,4}");
        book.AddDefinedName("Oops", "#DIV/0!");

        Assert.AreEqual(CellValue.FromNumber(1), EvalName(book, "Rate*4"));
        Assert.AreEqual(CellValue.FromText("hi!"), EvalName(book, "Greeting&\"!\""));
        Assert.AreEqual(CellValue.FromNumber(-4), EvalName(book, "Neg"));
        Assert.AreEqual(CellValue.FromNumber(1.5), EvalName(book, "Pct+1"));
        Assert.AreEqual(CellValue.FromBoolean(true), EvalName(book, "Flag"));
        Assert.AreEqual(CellValue.FromError(CellError.Div0), EvalName(book, "Oops+1"));
        Assert.AreEqual(CellValue.FromNumber(1), EvalName(book, "Grid"), "an array constant reduces to its top-left element");

        FormulaValue grid = NameEvaluator(book, "Sheet1!J20").Evaluate(FormulaParser.Parse("Grid", FormulaParseContext.CellFormula, book.Options));
        Assert.AreEqual(FormulaValueKind.Array, grid.Kind);
        Assert.AreEqual(CellValue.FromNumber(4), grid.Array!.Get(1, 1));
    }

    [TestMethod]
    public void Names_Formulas_AreEvaluatedRelativeToTheFormulaCell()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Rate", "0.5");
        book.AddDefinedName("Total", "Sheet1!$A$1*2+Rate");
        book.AddDefinedName("Chained", "Total&\"!\"");
        book.AddDefinedName("LeftPlusOne", "Sheet1!XFD1+1");
        book.AddDefinedName("Seven", "SEVEN()+1");
        book.GetCell("Sheet1!I20").SetValue(41d);
        book.GetCell("Sheet1!C3").SetValue(5d);

        Assert.AreEqual(CellValue.FromNumber(20.5), EvalName(book, "Total"));
        Assert.AreEqual(CellValue.FromText("20.5!"), EvalName(book, "Chained"));

        // The relative reference of the name is an offset from A1 moved to the formula cell: the cell to its left.
        Assert.AreEqual(CellValue.FromNumber(42), EvalName(book, "LeftPlusOne"));
        Assert.AreEqual(CellValue.FromNumber(6), EvalName(book, "LeftPlusOne", "Sheet1!D3"));

        // The function table of the evaluator reaches the formula of a name.
        Assert.AreEqual(CellValue.FromNumber(8), EvalName(book, "Seven", functions: new StubFunctions()));
        Assert.AreEqual(CellValue.FromError(CellError.Name), EvalName(book, "Seven"));
    }

    [TestMethod]
    public void Names_Formulas_ReadCellsThroughTheSeam()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Plus", "Sheet1!$A$1+1");
        var cells = new FixedCells(CellValue.FromNumber(99));

        CellValue value = NameEvaluator(book, "Sheet1!J20", cells: cells).EvaluateResult(FormulaParser.Parse("Plus"));

        Assert.AreEqual(CellValue.FromNumber(100), value);
        Assert.AreEqual(1, cells.Reads);
    }

    [TestMethod]
    public void Names_OfReferences_StayReferences()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Sales", "Sheet1!$B$1:$B$5");
        book.AddDefinedName("Alias", "Sales");
        book.AddDefinedName("Here", "Sheet1!B1");
        FormulaExpression sales = FormulaParser.Parse("Sales", FormulaParseContext.CellFormula, book.Options);

        FormulaValue value = NameEvaluator(book, "Sheet1!J2").Evaluate(sales);

        Assert.AreEqual(FormulaValueKind.Reference, value.Kind);
        Assert.AreEqual(5, value.Reference!.GetCellCount(false));
        Assert.AreEqual(CellValue.FromNumber(5), EvalName(book, "CELLS(Sales)", functions: new StubFunctions()));
        Assert.AreEqual(CellValue.FromNumber(5), EvalName(book, "CELLS(Alias)", functions: new StubFunctions()));

        // Implicit intersection with the formula's row: J2 meets B2, J4 meets B4.
        Assert.AreEqual(CellValue.FromNumber(20), EvalName(book, "Sales", "Sheet1!J2"));
        Assert.AreEqual(CellValue.FromNumber(40), EvalName(book, "Alias+0", "Sheet1!J4"));
        Assert.AreEqual(CellValue.FromError(CellError.Value), EvalName(book, "Sales", "Sheet1!J20"));

        // A relative name moves with the cell: B1 is one column from A1, so seen from J2 it is K2.
        book.GetCell("Sheet1!K2").SetValue(77d);
        Assert.AreEqual(CellValue.FromNumber(10), EvalName(book, "Here", "Sheet1!A1"));
        Assert.AreEqual(CellValue.FromNumber(77), EvalName(book, "Here", "Sheet1!J2"));
    }

    [TestMethod]
    public void Names_SheetScope_BeatsWorkbookScope()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Rate", "1");
        book.AddDefinedName("Rate", "2", localSheetIndex: 1);
        book.AddDefinedName("Sales", "Sheet1!$B$1");
        book.AddDefinedName("Sales", "Sheet2!$B$1", localSheetIndex: 1);
        book.AddDefinedName("OnlyGlobal", "3+0");

        Assert.AreEqual(CellValue.FromNumber(1), EvalName(book, "Rate", "Sheet1!J20"));
        Assert.AreEqual(CellValue.FromNumber(2), EvalName(book, "Rate", "Sheet2!J20"));
        Assert.AreEqual(CellValue.FromNumber(10), EvalName(book, "Sales", "Sheet1!A20"));
        Assert.AreEqual(CellValue.FromNumber(1001), EvalName(book, "Sales", "Sheet2!A20"));
        Assert.AreEqual(CellValue.FromNumber(3), EvalName(book, "OnlyGlobal", "Sheet2!A20"));

        // A worksheet prefix picks that worksheet's names; the workbook's names are the fallback.
        Assert.AreEqual(CellValue.FromNumber(2), EvalName(book, "Sheet2!Rate", "Sheet1!J20"));
        Assert.AreEqual(CellValue.FromNumber(1001), EvalName(book, "Sheet2!Sales", "Sheet1!A20"));
        Assert.AreEqual(CellValue.FromNumber(3), EvalName(book, "Sheet2!OnlyGlobal", "Sheet1!A20"));
        Assert.AreEqual(CellValue.FromNumber(1), EvalName(book, "[0]!Rate", "Sheet2!J20"), "[0]! is the workbook scope");
    }

    [TestMethod]
    public void Names_Cycles_GiveRefAndReachTheCycleHook()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Self", "Self+1");
        book.AddDefinedName("First", "Second+1");
        book.AddDefinedName("Second", "First+1");
        var chains = new List<string>();
        Action<IReadOnlyList<DefinedName>> onCycle = chain => chains.Add(string.Join(">", chain.Select(n => n.Name)));

        Assert.AreEqual(CellValue.FromError(CellError.Ref), EvalName(book, "Self", onCycle: onCycle));
        Assert.AreEqual(CellValue.FromError(CellError.Ref), EvalName(book, "First*2", onCycle: onCycle));

        Assert.HasCount(2, chains);
        Assert.AreEqual("Self", chains[0]);
        Assert.AreEqual("First>Second", chains[1]);
        Assert.AreEqual(CellValue.FromError(CellError.Ref), EvalName(book, "Self"), "no hook is fine");
    }

    [TestMethod]
    public void Names_UndefinedMacroUnknownSheetAndNoResolver_GiveErrors()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Rate", "0.25");
        book.AppendDefinedName(new DefinedName("RunIt", "1", null, false) { IsMacro = true });
        book.AddDefinedName("Broken", "1+");

        Assert.AreEqual(CellValue.FromError(CellError.Name), EvalName(book, "Missing+1"));
        Assert.AreEqual(CellValue.FromError(CellError.Name), EvalName(book, "RunIt"));
        Assert.AreEqual(CellValue.FromError(CellError.Name), EvalName(book, "Broken"));
        Assert.AreEqual(CellValue.FromError(CellError.Ref), EvalName(book, "Nowhere!Rate"));

        // An evaluator without a name resolver knows no names.
        Assert.AreEqual(CellValue.FromError(CellError.Name), Eval("Rate", book));

        // A name of another workbook goes to the reference resolver, which hands it on: #NAME? without an external-link resolver.
        Assert.AreEqual(CellValue.FromError(CellError.Name), EvalName(book, "[1]!Rate"));
    }
}
