// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Formulas;

/// <summary>
/// Tests of the formula tokenizer (T16.20.01, spec 16 FR-CHM-300 and FR-CHM-301, section 6.11.1): every token form, the offsets of the tokens
/// and of the first error, the limits on length and nesting, and the invariants that hold for any text. The expected kinds, offsets, rows,
/// columns and values are literals worked out by hand from the spec table, not values read from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FormulaTokenizerTests
{
    private static FormulaToken[] Tokens(string text, ChartWorkbookOptions? options = null)
    {
        return FormulaTokenizer.Tokenize(text, options);
    }

    private static FormulaToken Single(string text)
    {
        FormulaToken[] tokens = Tokens(text);
        Assert.HasCount(2, tokens, text);
        Assert.AreEqual(FormulaTokenKind.End, tokens[1].Kind, text);
        return tokens[0];
    }

    private static FormulaTokenKind[] Kinds(string text)
    {
        return [.. Tokens(text).Where(static token => token.Kind != FormulaTokenKind.End).Select(static token => token.Kind)];
    }

    private static FormulaSyntaxException Rejected(string text, ChartWorkbookOptions? options = null)
    {
        return Assert.ThrowsExactly<FormulaSyntaxException>(() => FormulaTokenizer.Tokenize(text, options), text);
    }

    private static void AssertRejectedAt(string text, int position)
    {
        FormulaSyntaxException exception = Rejected(text);
        Assert.AreEqual(position, exception.Position, text);
    }

    // ------------------------------------------------------------------ numbers

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [DataRow("0", 0d)]
    [DataRow("12", 12d)]
    [DataRow("1.5", 1.5d)]
    [DataRow(".5", 0.5d)]
    [DataRow("1.", 1d)]
    [DataRow("0.1", 0.1d)]
    [DataRow("1E5", 100000d)]
    [DataRow("1e5", 100000d)]
    [DataRow("1e-3", 0.001d)]
    [DataRow("2.5E+2", 250d)]
    [DataRow("123456789012", 123456789012d)]
    public void Number_ReadsDigitsPointAndExponent(string text, double expected)
    {
        FormulaToken token = Single(text);

        Assert.AreEqual(FormulaTokenKind.Number, token.Kind);
        Assert.AreEqual(expected, token.Number);
        Assert.AreEqual(0, token.Start);
        Assert.AreEqual(text.Length, token.Length);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Number_SignIsAUnaryOperatorAndAnExponentNeedsDigits()
    {
        Assert.IsTrue(Kinds("-2^2").SequenceEqual([FormulaTokenKind.Minus, FormulaTokenKind.Number, FormulaTokenKind.Power, FormulaTokenKind.Number]));
        Assert.IsTrue(Kinds("+1").SequenceEqual([FormulaTokenKind.Plus, FormulaTokenKind.Number]));

        // "1E" has no exponent digits, so the E is a name that the parser will reject.
        FormulaToken[] tokens = Tokens("1E");
        Assert.AreEqual(FormulaTokenKind.Number, tokens[0].Kind);
        Assert.AreEqual(1, tokens[0].Length);
        Assert.AreEqual(FormulaTokenKind.Name, tokens[1].Kind);
        Assert.AreEqual("E", tokens[1].Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Number_IsInvariantUnderAnyCulture()
    {
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            // A culture that reads "," as the decimal point and "." as the group separator, as de-DE does (the host may lack the real culture data).
            var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            comma.NumberFormat.NumberDecimalSeparator = ",";
            comma.NumberFormat.NumberGroupSeparator = ".";
            CultureInfo.CurrentCulture = comma;

            FormulaToken[] tokens = Tokens("1.5+2,5");

            // '.' is the decimal point and ',' is a separator, whatever the culture says.
            Assert.IsTrue(tokens.Select(static token => token.Kind).SequenceEqual(
                [FormulaTokenKind.Number, FormulaTokenKind.Plus, FormulaTokenKind.Number, FormulaTokenKind.Comma, FormulaTokenKind.Number, FormulaTokenKind.End]));
            Assert.AreEqual(1.5d, tokens[0].Number);
            Assert.AreEqual(2d, tokens[2].Number);
            Assert.AreEqual(5d, tokens[4].Number);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Number_TooLargeIsAnErrorAtItsFirstCharacter()
    {
        AssertRejectedAt("1E999", 0);
        AssertRejectedAt("2+1E999", 2);
    }

    // ------------------------------------------------------------------ strings

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [DataRow("\"abc\"", "abc", 5)]
    [DataRow("\"\"", "", 2)]
    [DataRow("\"a\"\"b\"", "a\"b", 6)]
    [DataRow("\"say \"\"hi\"\"\"", "say \"hi\"", 12)]
    [DataRow("\"a,b;c(d)\"", "a,b;c(d)", 10)]
    public void String_ReadsDoubledQuotes(string text, string expected, int length)
    {
        FormulaToken token = Single(text);

        Assert.AreEqual(FormulaTokenKind.String, token.Kind);
        Assert.AreEqual(expected, token.Text);
        Assert.AreEqual(length, token.Length);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void String_OfExactly255CharactersIsRead()
    {
        string content = new('x', 255);

        FormulaToken token = Single("\"" + content + "\"");

        Assert.AreEqual(content, token.Text);
        Assert.AreEqual(257, token.Length);

        // A doubled quote is one character.
        FormulaToken doubled = Single("\"" + new string('x', 254) + "\"\"\"");
        Assert.AreEqual(255, doubled.Text!.Length);
        Assert.AreEqual(258, doubled.Length);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void String_Of256CharactersIsAnErrorAtTheCharacterOver()
    {
        // The 256th character is the one at offset 256 (the quote is at 0).
        AssertRejectedAt("\"" + new string('x', 256) + "\"", 256);

        // A doubled quote that would be the 256th character is flagged at its first quote.
        AssertRejectedAt("\"" + new string('x', 255) + "\"\"\"", 256);
        AssertRejectedAt("1+\"" + new string('x', 256) + "\"", 258);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void String_NotClosedIsAnErrorAtItsOpeningQuote()
    {
        AssertRejectedAt("\"abc", 0);
        AssertRejectedAt("1+\"abc", 2);
        AssertRejectedAt("\"abc\"\"", 0);
    }

    // ------------------------------------------------------------------ Booleans

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [DataRow("TRUE", true)]
    [DataRow("true", true)]
    [DataRow("True", true)]
    [DataRow("FALSE", false)]
    [DataRow("false", false)]
    [DataRow("fAlSe", false)]
    public void Boolean_IsReadInAnyCase(string text, bool expected)
    {
        FormulaToken token = Single(text);

        Assert.AreEqual(FormulaTokenKind.Boolean, token.Kind);
        Assert.AreEqual(expected, token.Boolean);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Boolean_FollowedByAParenthesisIsAFunctionCall()
    {
        FormulaToken[] tokens = Tokens("TRUE()");

        Assert.AreEqual(FormulaTokenKind.Function, tokens[0].Kind);
        Assert.AreEqual("TRUE", tokens[0].Text);
        Assert.AreEqual(FormulaTokenKind.LeftParenthesis, tokens[1].Kind);
        Assert.AreEqual(FormulaTokenKind.RightParenthesis, tokens[2].Kind);
        Assert.AreEqual(FormulaTokenKind.Function, Tokens("false(")[0].Kind);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [DataRow("TRUEX")]
    [DataRow("TRUE.A")]
    [DataRow("FALSE_1")]
    public void Boolean_ThatIsPartOfALongerWordIsAName(string text)
    {
        FormulaToken token = Single(text);

        Assert.AreEqual(FormulaTokenKind.Name, token.Kind);
        Assert.AreEqual(text, token.Text);
    }

    // ------------------------------------------------------------------ error constants

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [DataRow("#NULL!", CellError.Null)]
    [DataRow("#DIV/0!", CellError.Div0)]
    [DataRow("#VALUE!", CellError.Value)]
    [DataRow("#REF!", CellError.Ref)]
    [DataRow("#NAME?", CellError.Name)]
    [DataRow("#NUM!", CellError.Num)]
    [DataRow("#N/A", CellError.NA)]
    [DataRow("#GETTING_DATA", CellError.GettingData)]
    [DataRow("#SPILL!", CellError.Spill)]
    [DataRow("#CALC!", CellError.Calc)]
    [DataRow("#null!", CellError.Null)]
    [DataRow("#Div/0!", CellError.Div0)]
    [DataRow("#n/a", CellError.NA)]
    [DataRow("#getting_data", CellError.GettingData)]
    public void Error_ReadsTheTenConstantsInAnyCase(string text, CellError expected)
    {
        FormulaToken token = Single(text);

        Assert.AreEqual(FormulaTokenKind.Error, token.Kind);
        Assert.AreEqual(expected, token.Error);
        Assert.AreEqual(text.Length, token.Length);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Error_UnknownConstantIsAnErrorAtTheHash()
    {
        AssertRejectedAt("#", 0);
        AssertRejectedAt("#FOO!", 0);
        AssertRejectedAt("1+#NAM", 2);
        AssertRejectedAt("#NULL", 0);
    }

    // ------------------------------------------------------------------ array constants

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void ArrayConstant_ReadsRowsAndColumns()
    {
        FormulaToken token = Single("{1,2;3,4}");

        Assert.AreEqual(FormulaTokenKind.ArrayConstant, token.Kind);
        Assert.AreEqual(9, token.Length);
        FormulaArrayConstant array = token.Array!;
        Assert.AreEqual(2, array.Rows);
        Assert.AreEqual(2, array.Columns);
        Assert.AreEqual(1d, array.Get(0, 0).Number);
        Assert.AreEqual(2d, array.Get(0, 1).Number);
        Assert.AreEqual(3d, array.Get(1, 0).Number);
        Assert.AreEqual(4d, array.Get(1, 1).Number);
        Assert.HasCount(4, array.Values);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void ArrayConstant_HoldsNumbersStringsBooleansAndErrors()
    {
        FormulaArrayConstant array = Single("{\"a\"\"b\",TRUE,#N/A,-1.5,false,-.5E1}").Array!;

        Assert.AreEqual(1, array.Rows);
        Assert.AreEqual(6, array.Columns);
        Assert.AreEqual(CellValueKind.Text, array.Get(0, 0).Kind);
        Assert.AreEqual("a\"b", array.Get(0, 0).Text);
        Assert.AreEqual(CellValueKind.Boolean, array.Get(0, 1).Kind);
        Assert.IsTrue(array.Get(0, 1).Boolean);
        Assert.AreEqual(CellValueKind.Error, array.Get(0, 2).Kind);
        Assert.AreEqual(CellError.NA, array.Get(0, 2).Error);
        Assert.AreEqual(-1.5d, array.Get(0, 3).Number);
        Assert.IsFalse(array.Get(0, 4).Boolean);
        Assert.AreEqual(-5d, array.Get(0, 5).Number);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void ArrayConstant_AllowsWhiteSpaceBetweenValuesAndSingleColumns()
    {
        FormulaToken spaced = Single("{ 1 , 2 ;\r\n 3 , 4 }");
        Assert.AreEqual(2, spaced.Array!.Rows);
        Assert.AreEqual(2, spaced.Array.Columns);
        Assert.AreEqual(4d, spaced.Array.Get(1, 1).Number);

        FormulaArrayConstant column = Single("{1;2;3}").Array!;
        Assert.AreEqual(3, column.Rows);
        Assert.AreEqual(1, column.Columns);
        Assert.AreEqual(3d, column.Get(2, 0).Number);

        Assert.AreEqual(1, Single("{1}").Array!.Rows);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void ArrayConstant_GetOutsideTheArrayThrows()
    {
        FormulaArrayConstant array = Single("{1,2}").Array!;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => array.Get(1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => array.Get(0, 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => array.Get(-1, 0));
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void ArrayConstant_RowsOfUnequalLengthAreAnErrorAtTheFirstOffendingCharacter()
    {
        // A short row is flagged at the ';' or '}' that ends it; a long row at its first extra value.
        AssertRejectedAt("{1,2;3}", 6);
        AssertRejectedAt("{1,2;3,4,5}", 9);
        AssertRejectedAt("{1;2,3}", 5);
        AssertRejectedAt("{1,2,3;4,5}", 10);
        AssertRejectedAt("{1,2;}", 5);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void ArrayConstant_RejectsReferencesNestingEmptyAndNotClosed()
    {
        AssertRejectedAt("{A1}", 1);
        AssertRejectedAt("{{1}}", 1);
        AssertRejectedAt("{}", 1);
        AssertRejectedAt("{1,,2}", 3);
        AssertRejectedAt("{1 2}", 3);
        AssertRejectedAt("{+1}", 1);
        AssertRejectedAt("{SUM(1)}", 1);
        AssertRejectedAt("{1,2", 0);
        AssertRejectedAt("{\"a}", 1);
        AssertRejectedAt("{#FOO}", 1);
        AssertRejectedAt("{1;}", 3);
        AssertRejectedAt("{TRUE(),1}", 1);
    }

    // ------------------------------------------------------------------ cells

    [TestMethod]
    [Requirement("FR-CHM-301")]
    [DataRow("A1", 0, 0, false, false)]
    [DataRow("$A$1", 0, 0, true, true)]
    [DataRow("$A1", 0, 0, false, true)]
    [DataRow("A$1", 0, 0, true, false)]
    [DataRow("b2", 1, 1, false, false)]
    [DataRow("Z1", 0, 25, false, false)]
    [DataRow("AA1", 0, 26, false, false)]
    [DataRow("AAA1", 0, 702, false, false)]
    [DataRow("XFD1", 0, 16383, false, false)]
    [DataRow("xfd1048576", 1048575, 16383, false, false)]
    [DataRow("$XFD$1048576", 1048575, 16383, true, true)]
    [DataRow("A01", 0, 0, false, false)]
    [DataRow("RC2", 1, 470, false, false)]
    public void Cell_ReadsColumnRowAndDollarMarkers(string text, int row, int column, bool rowAbsolute, bool columnAbsolute)
    {
        FormulaToken token = Single(text);

        Assert.AreEqual(FormulaTokenKind.Cell, token.Kind);
        Assert.AreEqual(row, token.Row);
        Assert.AreEqual(column, token.Column);
        Assert.AreEqual(rowAbsolute, token.RowAbsolute);
        Assert.AreEqual(columnAbsolute, token.ColumnAbsolute);
        Assert.AreEqual(text.Length, token.Length);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    [DataRow("XFE1")]
    [DataRow("XFE1048576")]
    [DataRow("A1048577")]
    [DataRow("A0")]
    [DataRow("ABCD1")]
    [DataRow("A99999999999")]
    [DataRow("Q1_Sales")]
    [DataRow("A1B")]
    [DataRow("A1.5")]
    public void Cell_LookalikeOutsideTheGridOrWithMoreCharactersIsAName(string text)
    {
        FormulaToken token = Single(text);

        Assert.AreEqual(FormulaTokenKind.Name, token.Kind);
        Assert.AreEqual(text, token.Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Cell_WithADollarOutsideTheGridIsAnErrorAtItsStart()
    {
        AssertRejectedAt("$XFE$1", 0);
        AssertRejectedAt("$A$1048577", 0);
        AssertRejectedAt("A$0", 0);
        AssertRejectedAt("1+$XFE1", 2);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Cell_ThatIsAlsoAFunctionNameIsAFunction()
    {
        FormulaToken[] tokens = Tokens("LOG10(1)");

        Assert.AreEqual(FormulaTokenKind.Function, tokens[0].Kind);
        Assert.AreEqual("LOG10", tokens[0].Text);
        Assert.AreEqual(5, tokens[0].Length);
        Assert.AreEqual(FormulaTokenKind.LeftParenthesis, tokens[1].Kind);
        Assert.AreEqual(5, tokens[1].Start);
        Assert.AreEqual(FormulaTokenKind.Function, Tokens("A1(")[0].Kind);
        Assert.AreEqual("ATAN2", Tokens("ATAN2(1,1)")[0].Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Cell_DollarWithoutAReferenceIsAnError()
    {
        AssertRejectedAt("$", 0);
        AssertRejectedAt("$5", 0);
        AssertRejectedAt("A1+$", 3);
        AssertRejectedAt("$A", 0);
        AssertRejectedAt("$$A$1", 0);
    }

    // ------------------------------------------------------------------ column and row ranges

    [TestMethod]
    [Requirement("FR-CHM-301")]
    [DataRow("A:C", 0, 2, false, false)]
    [DataRow("$A:$C", 0, 2, true, true)]
    [DataRow("A:$C", 0, 2, false, true)]
    [DataRow("c:a", 2, 0, false, false)]
    [DataRow("XFD:A", 16383, 0, false, false)]
    [DataRow("AB:AC", 27, 28, false, false)]
    public void ColumnRange_IsOneTokenInTheOrderWritten(string text, int start, int end, bool startAbsolute, bool endAbsolute)
    {
        FormulaToken token = Single(text);

        Assert.AreEqual(FormulaTokenKind.ColumnRange, token.Kind);
        Assert.AreEqual(start, token.RangeStart);
        Assert.AreEqual(end, token.RangeEnd);
        Assert.AreEqual(startAbsolute, token.RangeStartAbsolute);
        Assert.AreEqual(endAbsolute, token.RangeEndAbsolute);
        Assert.AreEqual(text.Length, token.Length);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    [DataRow("1:3", 0, 2, false, false)]
    [DataRow("$1:$3", 0, 2, true, true)]
    [DataRow("$1:3", 0, 2, true, false)]
    [DataRow("5:2", 4, 1, false, false)]
    [DataRow("1:1048576", 0, 1048575, false, false)]
    public void RowRange_IsOneTokenInTheOrderWritten(string text, int start, int end, bool startAbsolute, bool endAbsolute)
    {
        FormulaToken token = Single(text);

        Assert.AreEqual(FormulaTokenKind.RowRange, token.Kind);
        Assert.AreEqual(start, token.RangeStart);
        Assert.AreEqual(end, token.RangeEnd);
        Assert.AreEqual(startAbsolute, token.RangeStartAbsolute);
        Assert.AreEqual(endAbsolute, token.RangeEndAbsolute);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Range_OfCellsIsTwoCellsAndAColon()
    {
        FormulaToken[] tokens = Tokens("A1:B2");

        Assert.IsTrue(tokens.Select(static token => token.Kind).SequenceEqual(
            [FormulaTokenKind.Cell, FormulaTokenKind.Colon, FormulaTokenKind.Cell, FormulaTokenKind.End]));
        Assert.AreEqual(2, tokens[1].Start);
        Assert.AreEqual(3, tokens[2].Start);
        Assert.AreEqual(1, tokens[2].Row);
        Assert.AreEqual(1, tokens[2].Column);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Range_OutsideTheGridIsOperandsAndAColon()
    {
        Assert.IsTrue(Kinds("XFE:XFF").SequenceEqual([FormulaTokenKind.Name, FormulaTokenKind.Colon, FormulaTokenKind.Name]));
        Assert.IsTrue(Kinds("1:1048577").SequenceEqual([FormulaTokenKind.Number, FormulaTokenKind.Colon, FormulaTokenKind.Number]));
        Assert.IsTrue(Kinds("0:3").SequenceEqual([FormulaTokenKind.Number, FormulaTokenKind.Colon, FormulaTokenKind.Number]));
        Assert.IsTrue(Kinds("A:A1").SequenceEqual([FormulaTokenKind.Name, FormulaTokenKind.Colon, FormulaTokenKind.Cell]));
        Assert.IsTrue(Kinds("1:2.5").SequenceEqual([FormulaTokenKind.Number, FormulaTokenKind.Colon, FormulaTokenKind.Number]));
        Assert.AreEqual(FormulaTokenKind.ColumnRange, Tokens("SUM(A:C)")[2].Kind);
        Assert.AreEqual(FormulaTokenKind.RowRange, Tokens("SUM(1:3)")[2].Kind);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Range_WithADollarOutsideTheGridIsAnError()
    {
        AssertRejectedAt("$XFE:$XFF", 0);
        AssertRejectedAt("$1:$1048577", 0);
        AssertRejectedAt("2+A:$XFE", 2);
    }

    // ------------------------------------------------------------------ worksheet prefixes

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void SheetPrefix_UnquotedAndQuoted()
    {
        FormulaToken[] plain = Tokens("Sheet1!A1");
        Assert.AreEqual(FormulaTokenKind.SheetPrefix, plain[0].Kind);
        Assert.AreEqual(7, plain[0].Length);
        Assert.AreEqual("Sheet1", plain[0].SheetPrefix!.FirstSheet);
        Assert.IsNull(plain[0].SheetPrefix!.LastSheet);
        Assert.IsNull(plain[0].SheetPrefix!.WorkbookIndex);
        Assert.AreEqual(FormulaTokenKind.Cell, plain[1].Kind);
        Assert.AreEqual(7, plain[1].Start);

        FormulaToken[] quoted = Tokens("'My Sheet'!A1");
        Assert.AreEqual(11, quoted[0].Length);
        Assert.AreEqual("My Sheet", quoted[0].SheetPrefix!.FirstSheet);

        FormulaToken[] doubled = Tokens("'It''s'!B2");
        Assert.AreEqual(8, doubled[0].Length);
        Assert.AreEqual("It's", doubled[0].SheetPrefix!.FirstSheet);
        Assert.AreEqual(FormulaTokenKind.Cell, doubled[1].Kind);

        Assert.AreEqual("a.b_1", Tokens("a.b_1!A1")[0].SheetPrefix!.FirstSheet);
        Assert.AreEqual("A1", Tokens("A1!B2")[0].SheetPrefix!.FirstSheet);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void SheetPrefix_ThreeDimensional()
    {
        FormulaToken plain = Tokens("Sheet1:Sheet3!A1")[0];
        Assert.AreEqual(14, plain.Length);
        Assert.AreEqual("Sheet1", plain.SheetPrefix!.FirstSheet);
        Assert.AreEqual("Sheet3", plain.SheetPrefix.LastSheet);

        FormulaToken quoted = Tokens("'Sheet 1:Sheet 3'!A1")[0];
        Assert.AreEqual(18, quoted.Length);
        Assert.AreEqual("Sheet 1", quoted.SheetPrefix!.FirstSheet);
        Assert.AreEqual("Sheet 3", quoted.SheetPrefix.LastSheet);

        // A:C is a range of columns until a '!' follows it.
        Assert.AreEqual(FormulaTokenKind.ColumnRange, Tokens("A:C")[0].Kind);
        Assert.AreEqual(FormulaTokenKind.SheetPrefix, Tokens("A:C!D1")[0].Kind);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void SheetPrefix_ExternalWorkbook()
    {
        FormulaToken plain = Tokens("[1]Sheet1!A1")[0];
        Assert.AreEqual(10, plain.Length);
        Assert.AreEqual(1, plain.SheetPrefix!.WorkbookIndex);
        Assert.AreEqual("Sheet1", plain.SheetPrefix.FirstSheet);

        FormulaToken threeD = Tokens("[12]Sheet1:Sheet3!A1")[0];
        Assert.AreEqual(12, threeD.SheetPrefix!.WorkbookIndex);
        Assert.AreEqual("Sheet1", threeD.SheetPrefix.FirstSheet);
        Assert.AreEqual("Sheet3", threeD.SheetPrefix.LastSheet);

        FormulaToken quoted = Tokens("'[1]Sheet 1'!A1")[0];
        Assert.AreEqual(1, quoted.SheetPrefix!.WorkbookIndex);
        Assert.AreEqual("Sheet 1", quoted.SheetPrefix.FirstSheet);
        Assert.AreEqual(13, quoted.Length);

        FormulaToken[] workbookName = Tokens("[0]!Name");
        Assert.AreEqual(FormulaTokenKind.SheetPrefix, workbookName[0].Kind);
        Assert.AreEqual(4, workbookName[0].Length);
        Assert.AreEqual(0, workbookName[0].SheetPrefix!.WorkbookIndex);
        Assert.IsNull(workbookName[0].SheetPrefix!.FirstSheet);
        Assert.AreEqual(FormulaTokenKind.Name, workbookName[1].Kind);
        Assert.AreEqual("Name", workbookName[1].Text);
        Assert.AreEqual(2, Tokens("[2]!Rate")[0].SheetPrefix!.WorkbookIndex);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void SheetPrefix_BeforeAnErrorAReferenceAndAStructuredReference()
    {
        Assert.IsTrue(Kinds("Sheet1!#REF!").SequenceEqual([FormulaTokenKind.SheetPrefix, FormulaTokenKind.Error]));
        Assert.IsTrue(Kinds("Sheet1!A1:B2").SequenceEqual([FormulaTokenKind.SheetPrefix, FormulaTokenKind.Cell, FormulaTokenKind.Colon, FormulaTokenKind.Cell]));
        Assert.IsTrue(Kinds("Sheet1!A:C").SequenceEqual([FormulaTokenKind.SheetPrefix, FormulaTokenKind.ColumnRange]));
        Assert.IsTrue(Kinds("Sheet1!Table1[Col]").SequenceEqual([FormulaTokenKind.SheetPrefix, FormulaTokenKind.StructuredReference]));
        Assert.IsTrue(Kinds("Sheet1!").SequenceEqual([FormulaTokenKind.SheetPrefix]));
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void SheetPrefix_Errors()
    {
        AssertRejectedAt("'Sheet1'A1", 8);
        AssertRejectedAt("'Sheet1'", 8);
        AssertRejectedAt("''!A1", 0);
        AssertRejectedAt("'abc", 0);
        AssertRejectedAt("1+'abc", 2);
        AssertRejectedAt("'a:b:c'!A1", 0);
        AssertRejectedAt("'a:'!A1", 0);
        AssertRejectedAt("'[x]a'!A1", 0);
        AssertRejectedAt("'[0123456789]a'!A1", 0);

        // A name with a backslash is not a worksheet name unquoted, so the '!' is unexpected.
        AssertRejectedAt("a\\b!A1", 3);
        AssertRejectedAt("!A1", 0);
    }

    // ------------------------------------------------------------------ names

    [TestMethod]
    [Requirement("FR-CHM-301")]
    [DataRow("Total")]
    [DataRow("_x")]
    [DataRow("\\a")]
    [DataRow("a.b")]
    [DataRow("a\\b.c_d9")]
    [DataRow("Überschrift")]
    [DataRow("Rate")]
    [DataRow("Cat")]
    [DataRow("RX")]
    [DataRow("C1x")]
    [DataRow("A")]
    public void Name_ReadsLettersDigitsUnderscoreDotAndBackslash(string text)
    {
        FormulaToken token = Single(text);

        Assert.AreEqual(FormulaTokenKind.Name, token.Kind);
        Assert.AreEqual(text, token.Text);
        Assert.AreEqual(FormulaPrefix.None, token.Prefix);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Name_OfUpTo255CharactersIsRead()
    {
        string name = new('a', 255);

        Assert.AreEqual(name, Single(name).Text);
        AssertRejectedAt(name + "a", 255);
        AssertRejectedAt("1+" + new string('a', 256), 257);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    [DataRow("R")]
    [DataRow("C")]
    [DataRow("r")]
    [DataRow("c")]
    [DataRow("RC")]
    [DataRow("rc")]
    [DataRow("R1C1")]
    [DataRow("r1c1")]
    [DataRow("R3C")]
    [DataRow("R0")]
    [DataRow("R1048577")]
    public void Name_ThatReadsAsAnR1C1ReferenceIsNotAName(string text)
    {
        AssertRejectedAt(text, 0);
        AssertRejectedAt("1+" + text, 2);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Name_ThatIsOnlyRAndCAsAFunctionIsNotAName()
    {
        AssertRejectedAt("R(1)", 0);
        AssertRejectedAt("C(1)", 0);
    }

    // ------------------------------------------------------------------ functions and prefixes

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Function_IsANameFollowedByAParenthesis()
    {
        FormulaToken[] tokens = Tokens("SUM(A1,2)");

        Assert.IsTrue(tokens.Select(static token => token.Kind).SequenceEqual(
        [
            FormulaTokenKind.Function,
            FormulaTokenKind.LeftParenthesis,
            FormulaTokenKind.Cell,
            FormulaTokenKind.Comma,
            FormulaTokenKind.Number,
            FormulaTokenKind.RightParenthesis,
            FormulaTokenKind.End,
        ]));
        Assert.AreEqual("SUM", tokens[0].Text);
        Assert.AreEqual(3, tokens[0].Length);
        Assert.AreEqual(3, tokens[1].Start);
        Assert.AreEqual(8, tokens[5].Start);
        Assert.AreEqual(9, tokens[6].Start);

        // A space before the parenthesis makes a name and a (possible) intersection.
        Assert.IsTrue(Kinds("SUM (1)").SequenceEqual(
            [FormulaTokenKind.Name, FormulaTokenKind.Whitespace, FormulaTokenKind.LeftParenthesis, FormulaTokenKind.Number, FormulaTokenKind.RightParenthesis]));
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Function_NamesMayHaveDots()
    {
        Assert.AreEqual("STDEV.S", Tokens("STDEV.S(A1)")[0].Text);
        Assert.AreEqual("PERCENTILE.INC", Tokens("PERCENTILE.INC(A1,1)")[0].Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [DataRow("_xlfn.XLOOKUP(", "Function", "Future", "XLOOKUP", 13)]
    [DataRow("_XLFN.xlookup(", "Function", "Future", "xlookup", 13)]
    [DataRow("_xlfn._xlws.FILTER(", "Function", "FutureWorksheet", "FILTER", 18)]
    [DataRow("_XlFn._XlWs.sort(", "Function", "FutureWorksheet", "sort", 16)]
    [DataRow("_xlpm.x", "Name", "Parameter", "x", 7)]
    [DataRow("_XLPM.Total", "Name", "Parameter", "Total", 11)]
    [DataRow("_xlfn.LOG10(", "Function", "Future", "LOG10", 11)]
    [DataRow("_xlfn.", "Name", "None", "_xlfn.", 6)]
    [DataRow("_xlpm.1", "Name", "None", "_xlpm.1", 7)]
    [DataRow("xlfn.SUM(", "Function", "None", "xlfn.SUM", 8)]
    public void Prefix_IsReadInAnyCaseAndTakenOffTheText(string text, string kind, string prefix, string name, int length)
    {
        FormulaToken token = Tokens(text)[0];

        Assert.AreEqual(kind, token.Kind.ToString());
        Assert.AreEqual(prefix, token.Prefix.ToString());
        Assert.AreEqual(name, token.Text);
        Assert.AreEqual(0, token.Start);
        Assert.AreEqual(length, token.Length);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Prefix_OnAnR1C1TextIsNotAName()
    {
        AssertRejectedAt("_xlfn.R1C1(1)", 0);
        AssertRejectedAt("_xlpm.C", 0);
    }

    // ------------------------------------------------------------------ structured references

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [DataRow("Table1[Column]", "Table1", "[Column]")]
    [DataRow("Table1[#All]", "Table1", "[#All]")]
    [DataRow("Table1[[#This Row],[Column]]", "Table1", "[[#This Row],[Column]]")]
    [DataRow("Table1[[Col1]:[Col3]]", "Table1", "[[Col1]:[Col3]]")]
    [DataRow("Table1[Sales Amount]", "Table1", "[Sales Amount]")]
    [DataRow("Table1[Col'[x']]", "Table1", "[Col'[x']]")]
    [DataRow("Table1[It'']", "Table1", "[It'']")]
    [DataRow("[@Col]", null, "[@Col]")]
    [DataRow("[[#This Row],[Col]]", null, "[[#This Row],[Col]]")]
    [DataRow("[1]", null, "[1]")]
    public void StructuredReference_IsOneTokenWithItsTableAndSpecifier(string text, string? table, string specifier)
    {
        FormulaToken token = Single(text);

        Assert.AreEqual(FormulaTokenKind.StructuredReference, token.Kind);
        Assert.AreEqual(table, token.StructuredReference!.TableName);
        Assert.AreEqual(specifier, token.StructuredReference.Specifier);
        Assert.AreEqual(text.Length, token.Length);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void StructuredReference_InsideACall()
    {
        FormulaToken[] tokens = Tokens("SUM(Table1[Sales])*2");

        Assert.IsTrue(tokens.Select(static token => token.Kind).SequenceEqual(
        [
            FormulaTokenKind.Function,
            FormulaTokenKind.LeftParenthesis,
            FormulaTokenKind.StructuredReference,
            FormulaTokenKind.RightParenthesis,
            FormulaTokenKind.Multiply,
            FormulaTokenKind.Number,
            FormulaTokenKind.End,
        ]));
        Assert.AreEqual(4, tokens[2].Start);
        Assert.AreEqual(13, tokens[2].Length);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void StructuredReference_Errors()
    {
        AssertRejectedAt("Table1[Col", 6);
        AssertRejectedAt("Table1[[Col]", 6);
        AssertRejectedAt("Table1[[[a]]]", 8);
        AssertRejectedAt("[A", 0);
        AssertRejectedAt("Table1[Col'", 6);
        AssertRejectedAt("[1]Sheet1", 0);
    }

    // ------------------------------------------------------------------ spill, implicit intersection, white space

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Spill_FollowsAReference()
    {
        Assert.IsTrue(Kinds("A1#").SequenceEqual([FormulaTokenKind.Cell, FormulaTokenKind.Spill]));
        Assert.IsTrue(Kinds("Sheet1!$A$1#").SequenceEqual([FormulaTokenKind.SheetPrefix, FormulaTokenKind.Cell, FormulaTokenKind.Spill]));
        Assert.IsTrue(Kinds("Data#").SequenceEqual([FormulaTokenKind.Name, FormulaTokenKind.Spill]));
        Assert.IsTrue(Kinds("Table1[Col]#").SequenceEqual([FormulaTokenKind.StructuredReference, FormulaTokenKind.Spill]));
        Assert.IsTrue(Kinds("(A1)#").SequenceEqual(
            [FormulaTokenKind.LeftParenthesis, FormulaTokenKind.Cell, FormulaTokenKind.RightParenthesis, FormulaTokenKind.Spill]));
        Assert.AreEqual(2, Tokens("A1#")[1].Start);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Spill_ElsewhereIsAnError()
    {
        AssertRejectedAt("1#", 1);
        AssertRejectedAt("+#", 1);
        AssertRejectedAt("A1 #", 3);
        AssertRejectedAt("\"a\"#", 3);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void ImplicitIntersection_IsAnOperatorToken()
    {
        FormulaToken[] tokens = Tokens("@A1:B2");

        Assert.IsTrue(tokens.Select(static token => token.Kind).SequenceEqual(
            [FormulaTokenKind.At, FormulaTokenKind.Cell, FormulaTokenKind.Colon, FormulaTokenKind.Cell, FormulaTokenKind.End]));
        Assert.AreEqual(0, tokens[0].Start);
        Assert.AreEqual(1, tokens[0].Length);
        Assert.AreEqual(1, tokens[1].Start);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void WhiteSpace_IsKeptAsTokensForTheIntersectionOperator()
    {
        FormulaToken[] tokens = Tokens("A1 B1");
        Assert.IsTrue(tokens.Select(static token => token.Kind).SequenceEqual(
            [FormulaTokenKind.Cell, FormulaTokenKind.Whitespace, FormulaTokenKind.Cell, FormulaTokenKind.End]));
        Assert.AreEqual(2, tokens[1].Start);
        Assert.AreEqual(1, tokens[1].Length);
        Assert.AreEqual(3, tokens[2].Start);

        FormulaToken[] mixed = Tokens("A1 \r\n B1");
        Assert.AreEqual(FormulaTokenKind.Whitespace, mixed[1].Kind);
        Assert.AreEqual(2, mixed[1].Start);
        Assert.AreEqual(4, mixed[1].Length);
        Assert.AreEqual(6, mixed[2].Start);

        Assert.IsTrue(Kinds("  1  ").SequenceEqual([FormulaTokenKind.Whitespace, FormulaTokenKind.Number, FormulaTokenKind.Whitespace]));
        Assert.AreEqual(" ", Tokens("A1 B1")[1].Slice("A1 B1").ToString());
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void WhiteSpace_OtherThanSpaceCarriageReturnAndLineFeedIsAnError()
    {
        AssertRejectedAt("A1\tB1", 2);
        AssertRejectedAt("A1\u00A0B1", 2);
        AssertRejectedAt("\u2003A1", 0);
    }

    // ------------------------------------------------------------------ operators and punctuation

    [TestMethod]
    [Requirement("FR-CHM-303")]
    public void Operators_AreOneTokenEach()
    {
        FormulaToken[] tokens = Tokens("+-*/^&%=<><=>=:,()<>");

        FormulaTokenKind[] expected =
        [
            FormulaTokenKind.Plus,
            FormulaTokenKind.Minus,
            FormulaTokenKind.Multiply,
            FormulaTokenKind.Divide,
            FormulaTokenKind.Power,
            FormulaTokenKind.Concatenate,
            FormulaTokenKind.Percent,
            FormulaTokenKind.Equal,
            FormulaTokenKind.NotEqual,
            FormulaTokenKind.LessOrEqual,
            FormulaTokenKind.GreaterOrEqual,
            FormulaTokenKind.Colon,
            FormulaTokenKind.Comma,
            FormulaTokenKind.LeftParenthesis,
            FormulaTokenKind.RightParenthesis,
            FormulaTokenKind.NotEqual,
            FormulaTokenKind.End,
        ];
        Assert.IsTrue(tokens.Select(static token => token.Kind).SequenceEqual(expected));
        Assert.AreEqual(2, tokens[8].Length);
        Assert.AreEqual(8, tokens[8].Start);
        Assert.AreEqual(2, tokens[9].Length);
        Assert.AreEqual(2, tokens[10].Length);
        Assert.AreEqual(1, tokens[7].Length);
    }

    [TestMethod]
    [Requirement("FR-CHM-303")]
    public void Operators_SingleLessAndGreaterAreNotEqualPairs()
    {
        Assert.IsTrue(Kinds("1<2").SequenceEqual([FormulaTokenKind.Number, FormulaTokenKind.Less, FormulaTokenKind.Number]));
        Assert.IsTrue(Kinds("1>2").SequenceEqual([FormulaTokenKind.Number, FormulaTokenKind.Greater, FormulaTokenKind.Number]));
        Assert.IsTrue(Kinds("1< >2").SequenceEqual(
            [FormulaTokenKind.Number, FormulaTokenKind.Less, FormulaTokenKind.Whitespace, FormulaTokenKind.Greater, FormulaTokenKind.Number]));
        Assert.IsTrue(Kinds("1<").SequenceEqual([FormulaTokenKind.Number, FormulaTokenKind.Less]));
        Assert.IsTrue(Kinds("1>").SequenceEqual([FormulaTokenKind.Number, FormulaTokenKind.Greater]));
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Unexpected_CharactersAreErrorsAtTheirOffset()
    {
        AssertRejectedAt("1;2", 1);
        AssertRejectedAt("1+?", 2);
        AssertRejectedAt("~", 0);
        AssertRejectedAt("A1~", 2);
        AssertRejectedAt("1+.", 2);
        AssertRejectedAt("SUM(1)}", 6);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Unexpected_CharacterIsSanitizedInTheMessage()
    {
        FormulaSyntaxException control = Rejected("1+\u0007");
        Assert.AreEqual(2, control.Position);
        Assert.DoesNotContain("\u0007", control.Message);

        FormulaSyntaxException pair = Rejected("1+\uD83D\uDE00");
        Assert.AreEqual(2, pair.Position);
    }

    // ------------------------------------------------------------------ whole formulas

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [Requirement("FR-CHM-301")]
    public void Formula_OffsetsAreZeroBased()
    {
        FormulaToken[] tokens = Tokens("SUM(Sheet1!$B$2:$B$5)");

        FormulaTokenKind[] kinds =
        [
            FormulaTokenKind.Function,
            FormulaTokenKind.LeftParenthesis,
            FormulaTokenKind.SheetPrefix,
            FormulaTokenKind.Cell,
            FormulaTokenKind.Colon,
            FormulaTokenKind.Cell,
            FormulaTokenKind.RightParenthesis,
            FormulaTokenKind.End,
        ];
        int[] starts = [0, 3, 4, 11, 15, 16, 20, 21];
        int[] lengths = [3, 1, 7, 4, 1, 4, 1, 0];
        Assert.IsTrue(tokens.Select(static token => token.Kind).SequenceEqual(kinds));
        Assert.IsTrue(tokens.Select(static token => token.Start).SequenceEqual(starts));
        Assert.IsTrue(tokens.Select(static token => token.Length).SequenceEqual(lengths));
        Assert.AreEqual(4, tokens[5].Row);
        Assert.AreEqual(1, tokens[5].Column);
        Assert.IsTrue(tokens[5].RowAbsolute && tokens[5].ColumnAbsolute);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Formula_MixesEveryForm()
    {
        FormulaTokenKind[] expected =
        [
            FormulaTokenKind.Function,
            FormulaTokenKind.LeftParenthesis,
            FormulaTokenKind.Cell,
            FormulaTokenKind.GreaterOrEqual,
            FormulaTokenKind.Number,
            FormulaTokenKind.Comma,
            FormulaTokenKind.String,
            FormulaTokenKind.Comma,
            FormulaTokenKind.Error,
            FormulaTokenKind.RightParenthesis,
            FormulaTokenKind.Concatenate,
            FormulaTokenKind.Function,
            FormulaTokenKind.LeftParenthesis,
            FormulaTokenKind.Name,
            FormulaTokenKind.Comma,
            FormulaTokenKind.ArrayConstant,
            FormulaTokenKind.RightParenthesis,
            FormulaTokenKind.Percent,
        ];

        Assert.IsTrue(Kinds("IF(A1>=10,\"high\",#N/A)&TEXT(Rate,{1,2})%").SequenceEqual(expected));
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Formula_UnionAndIntersectionStayOperators()
    {
        Assert.IsTrue(Kinds("SUM((A1,C1))").SequenceEqual(
        [
            FormulaTokenKind.Function,
            FormulaTokenKind.LeftParenthesis,
            FormulaTokenKind.LeftParenthesis,
            FormulaTokenKind.Cell,
            FormulaTokenKind.Comma,
            FormulaTokenKind.Cell,
            FormulaTokenKind.RightParenthesis,
            FormulaTokenKind.RightParenthesis,
        ]));
        Assert.IsTrue(Kinds("A1:B3 B2:C4").SequenceEqual(
        [
            FormulaTokenKind.Cell,
            FormulaTokenKind.Colon,
            FormulaTokenKind.Cell,
            FormulaTokenKind.Whitespace,
            FormulaTokenKind.Cell,
            FormulaTokenKind.Colon,
            FormulaTokenKind.Cell,
        ]));
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Formula_EmptyTextIsOnlyTheEndToken()
    {
        FormulaToken[] tokens = Tokens(string.Empty);

        Assert.HasCount(1, tokens);
        Assert.AreEqual(FormulaTokenKind.End, tokens[0].Kind);
        Assert.AreEqual(0, tokens[0].Start);
        Assert.AreEqual(0, tokens[0].Length);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Token_SliceGivesTheTextAsWritten()
    {
        const string Text = "_xlfn.XLOOKUP(\"a\"\"b\",'My Sheet'!$A:$C,{1,2})";
        FormulaToken[] tokens = Tokens(Text);

        string[] slices = [.. tokens.Select(token => token.Slice(Text).ToString())];

        Assert.IsTrue(slices.SequenceEqual(["_xlfn.XLOOKUP", "(", "\"a\"\"b\"", ",", "'My Sheet'!", "$A:$C", ",", "{1,2}", ")", string.Empty]));
        Assert.ThrowsExactly<ArgumentNullException>(() => tokens[0].Slice(null!));
    }

    // ------------------------------------------------------------------ the exception and the non-throwing form

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Tokenize_ThrowsFormulaSyntaxExceptionWithPositionCellAndCode()
    {
        var sink = new CollectingDiagnosticsSink();
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(sink), CancellationToken.None);

        FormulaSyntaxException exception = Assert.ThrowsExactly<FormulaSyntaxException>(
            () => FormulaTokenizer.Tokenize("1+~", null, budget, "Sheet1!B2"));

        Assert.AreEqual(2, exception.Position);
        Assert.AreEqual("Sheet1!B2", exception.CellReference);
        Assert.AreEqual("PS1620", exception.Code.Value);
        Assert.Contains("position 2", exception.Message);
        Assert.Contains("(cell Sheet1!B2)", exception.Message);
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("PS1620", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void TryTokenize_ReportsTheFirstErrorWithoutThrowing()
    {
        bool ok = FormulaTokenizer.TryTokenize("1+~+\"x", null, null, out FormulaToken[]? tokens, out int position, out string? reason);

        Assert.IsFalse(ok);
        Assert.IsNull(tokens);
        Assert.AreEqual(2, position);
        Assert.IsFalse(string.IsNullOrEmpty(reason));
        Assert.DoesNotContain("\n", reason);

        Assert.IsTrue(FormulaTokenizer.TryTokenize("1+2", null, null, out FormulaToken[]? good, out _, out string? noReason));
        Assert.HasCount(4, good);
        Assert.IsNull(noReason);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Tokenize_NullTextThrows()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => FormulaTokenizer.Tokenize(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => FormulaTokenizer.TryTokenize(null!, null, null, out _, out _, out _));
    }

    // ------------------------------------------------------------------ limits

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Limit_TextLongerThanMaxFormulaLengthIsRejectedAtTheFirstCharacterOver()
    {
        var options = new ChartWorkbookOptions { MaxFormulaLength = 5 };

        Assert.HasCount(6, Tokens("1+1+1", options));

        FormulaSyntaxException exception = Rejected("1+1+1+", options);
        Assert.AreEqual(5, exception.Position);
        Assert.Contains("MaxFormulaLength", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Limit_DefaultLengthIs8192AndEveryTokenHasACharacter()
    {
        string atLimit = new('+', 8192);

        FormulaToken[] tokens = Tokens(atLimit);

        // One token per character, plus the end token: the count is bounded by the length.
        Assert.HasCount(8193, tokens);
        AssertRejectedAt(atLimit + "+", 8192);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Limit_NestingDeeperThanMaxEvaluationDepthIsRejectedAtTheParenthesis()
    {
        var options = new ChartWorkbookOptions { MaxEvaluationDepth = 3 };

        Assert.HasCount(8, Tokens("(((1)))", options));
        Assert.AreEqual(3, Rejected("((((1))))", options).Position);
        Assert.AreEqual(15, Rejected("SUM(SUM(SUM(SUM(1))))", options).Position);
        Assert.Contains("MaxEvaluationDepth", Rejected("((((1))))", options).Message);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Limit_DepthFallsWhenParenthesesCloseAndIgnoresUnmatchedClosers()
    {
        var one = new ChartWorkbookOptions { MaxEvaluationDepth = 1 };
        Assert.IsNotEmpty(Tokens("(1)(1)(1)(1)", one));

        var two = new ChartWorkbookOptions { MaxEvaluationDepth = 2 };
        Assert.IsNotEmpty(Tokens(")))((1)", two));
        Assert.AreEqual(5, Rejected(")))(((1)", two).Position);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Limit_DefaultDepthIs256()
    {
        string ok = new string('(', 256) + "1" + new string(')', 256);
        string deep = new string('(', 257) + "1" + new string(')', 257);

        Assert.HasCount(514, Tokens(ok));
        Assert.AreEqual(256, Rejected(deep).Position);
    }

    [TestMethod]
    [Requirement("FR-CHM-325")]
    public void Limit_MaxFormulaDepthOfTheBudgetIsAResourceLimit()
    {
        var sink = new CollectingDiagnosticsSink();
        using var budget = new ResourceBudget(new ResourceLimits { MaxFormulaDepth = 2 }, new DiagnosticsReporter(sink), CancellationToken.None);

        Assert.HasCount(6, FormulaTokenizer.Tokenize("((1))", null, budget));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => FormulaTokenizer.Tokenize("(((1)))", null, budget));
        Assert.AreEqual(LimitIds.MaxFormulaDepth, exception.LimitId);
        Assert.AreEqual(2L, exception.ConfiguredValue);
        Assert.AreEqual(3L, exception.ObservedValue);
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("PS0511", sink.Diagnostics[0].Code.Value);

        // The non-throwing form still fails a resource limit loudly: it is the operation's limit, not the formula's fault.
        Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => FormulaTokenizer.TryTokenize("(((1)))", null, budget, out _, out _, out _));
    }

    [TestMethod]
    [Requirement("FR-CHM-325")]
    public void Limit_WhenBothLimitsFailAtOnceTheFormulaLimitSpeaks()
    {
        var sink = new CollectingDiagnosticsSink();
        using var budget = new ResourceBudget(new ResourceLimits { MaxFormulaDepth = 2 }, new DiagnosticsReporter(sink), CancellationToken.None);
        var options = new ChartWorkbookOptions { MaxEvaluationDepth = 2 };

        FormulaSyntaxException exception = Assert.ThrowsExactly<FormulaSyntaxException>(
            () => FormulaTokenizer.Tokenize("(((1)))", options, budget));

        Assert.AreEqual(2, exception.Position);
    }

    [TestMethod]
    [Requirement("FR-CHM-325")]
    public void Limit_CancellationIsObservedWhileScanning()
    {
        using var source = new CancellationTokenSource();
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), source.Token);
        string text = new('+', 4000);

        Assert.HasCount(4001, FormulaTokenizer.Tokenize(text, null, budget));

        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => FormulaTokenizer.Tokenize(text, null, budget));
    }

    // ------------------------------------------------------------------ invariants for any text

    private static void AssertWellFormed(string text)
    {
        bool ok = FormulaTokenizer.TryTokenize(text, null, null, out FormulaToken[]? tokens, out int position, out string? reason);
        if (!ok)
        {
            Assert.IsNull(tokens, text);
            Assert.IsGreaterThanOrEqualTo(0, position, text);
            Assert.IsLessThanOrEqualTo(text.Length, position, text);
            Assert.IsFalse(string.IsNullOrEmpty(reason), text);
            Assert.DoesNotContain("\n", reason, text);
            Assert.DoesNotContain("\r", reason, text);
            return;
        }

        Assert.IsNotNull(tokens, text);
        Assert.IsLessThanOrEqualTo(text.Length + 1, tokens.Length, text);
        int covered = 0;
        for (int i = 0; i < tokens.Length - 1; i++)
        {
            Assert.AreEqual(covered, tokens[i].Start, text);
            Assert.IsGreaterThan(0, tokens[i].Length, text);
            Assert.AreNotEqual(FormulaTokenKind.End, tokens[i].Kind, text);
            covered = tokens[i].End;
        }

        Assert.AreEqual(text.Length, covered, text);
        Assert.AreEqual(FormulaTokenKind.End, tokens[^1].Kind, text);
        Assert.AreEqual(text.Length, tokens[^1].Start, text);
        Assert.AreEqual(0, tokens[^1].Length, text);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Invariants_EveryPrefixOfEveryFormIsEitherTokensThatCoverTheTextOrAnErrorInsideIt()
    {
        string[] forms =
        [
            "IF(A1>=10,\"hi\"\"x\",#N/A)&_xlfn._xlws.SORT(Sheet1:Sheet3!$A$1:B2,{1,2;3,4},-1.5E+3)%",
            "SUM('My ''Sheet'!A:C,[1]Sheet1!1:3,[0]!Name,Table1[[#This Row],[Col'[x']]])#",
            "@A1:B2 C3 _xlpm.x LOG10(R1C1) XFE1 $XFE$1 'a:b'!A1 [2]Q:Z!A1 {\"a\"",
            "A1+\u00FC\u00E4*\uD83D\uDE00 \t #REF!;{}",
        ];
        foreach (string form in forms)
        {
            for (int length = 0; length <= form.Length; length++)
            {
                AssertWellFormed(form[..length]);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Invariants_RandomTextNeverThrowsAndNeverLeavesTheText()
    {
        const string Alphabet = "AaBbCcRrXxFfDd019$.:;,!#@'\"{}[]()+-*/^&%=<> \r\n\t_\\?EeTtUu_xlfn";
        var random = new Random(16_2001);
        for (int round = 0; round < 4000; round++)
        {
            int length = random.Next(0, 40);
            char[] chars = new char[length];
            for (int i = 0; i < length; i++)
            {
                chars[i] = Alphabet[random.Next(Alphabet.Length)];
            }

            AssertWellFormed(new string(chars));
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Invariants_HostileInputsAreLinearAndBounded()
    {
        string[] hostile =
        [
            new string('a', 8192),
            new string('1', 8192),
            new string('"', 8192),
            new string('\'', 8192),
            new string('[', 8192),
            new string('{', 8192),
            new string('$', 8192),
            new string(':', 8192),
            string.Concat(Enumerable.Repeat("a:", 4096)),
            string.Concat(Enumerable.Repeat("A1:", 2730)),
            string.Concat(Enumerable.Repeat("1:", 4096)),
            "{" + string.Concat(Enumerable.Repeat("1,", 4000)) + "1}",
            "Table1[" + string.Concat(Enumerable.Repeat("'", 8000)),
        ];
        foreach (string text in hostile)
        {
            AssertWellFormed(text);
        }
    }
}
