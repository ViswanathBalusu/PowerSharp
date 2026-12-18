// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Formulas;

/// <summary>
/// Tests of the R1C1 notation (T16.20.06, spec 16 FR-CHM-314, section 6.11.1): <c>Cell.FormulaR1C1</c> and <c>Cell.SetFormulaR1C1</c> for every
/// reference form (absolute, relative, the cell itself, whole rows and columns and their ranges, sheet prefixes), the round trip between A1 and
/// R1C1 text, the words that are not references (functions such as <c>ROUND</c> and <c>LOG10</c>, names, strings, error literals, numbers with
/// exponents, quoted worksheet names), and the errors for a reference outside the grid, A1 text, <c>$</c> and invalid formulas, whose positions are
/// offsets in the R1C1 text. Every expected text is worked out by hand: in <c>C5</c> (row 4, column 2 when zero-based) the cell <c>A1</c> is four rows
/// up and two columns left, <c>R[-4]C[-2]</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-314")]
public sealed class R1C1Tests
{
    // A1 text and its R1C1 text for a formula in C5. The A1 text is already in the normal form, so it is also what the R1C1 text reads back as.
    private static readonly (string A1, string R1C1)[] s_inC5 =
    [
        // Cells: relative, absolute, mixed, the cell itself, the corners of the grid.
        ("A1", "R[-4]C[-2]"),
        ("$A$1", "R1C1"),
        ("C5", "RC"),
        ("D$7", "R7C[1]"),
        ("$B6", "R[1]C2"),
        ("$C$5", "R5C3"),
        ("XFD1048576", "R[1048571]C[16381]"),
        ("$XFD$1048576", "R1048576C16384"),

        // Ranges and operators.
        ("SUM(B2:B4)", "SUM(R[-3]C[-1]:R[-1]C[-1])"),
        ("$A$1:$B$2", "R1C1:R2C2"),
        ("A1 B2", "R[-4]C[-2] R[-3]C[-1]"),
        ("(A1,B2)", "(R[-4]C[-2],R[-3]C[-1])"),
        ("A1#", "R[-4]C[-2]#"),
        ("-A1%+B2^2", "-R[-4]C[-2]%+R[-3]C[-1]^2"),

        // Worksheet prefixes are as in A1.
        ("Sheet1!B2", "Sheet1!R[-3]C[-1]"),
        ("'My sheet'!$B$2:$C$3", "'My sheet'!R2C2:R3C3"),
        ("Sheet1:Sheet3!A1", "Sheet1:Sheet3!R[-4]C[-2]"),
        ("[1]Sheet1!A1", "[1]Sheet1!R[-4]C[-2]"),
        ("'It''s'!A1", "'It''s'!R[-4]C[-2]"),

        // Whole rows.
        ("5:5", "R"),
        ("7:7", "R[2]"),
        ("$2:$2", "R2"),
        ("2:5", "R[-3]:R"),
        ("$2:$5", "R2:R5"),
        ("3:$5", "R[-2]:R5"),
        ("Sheet1!$2:$2", "Sheet1!R2"),

        // Whole columns.
        ("C:C", "C"),
        ("D:D", "C[1]"),
        ("$A:$A", "C1"),
        ("A:C", "C[-2]:C"),
        ("$A:$C", "C1:C3"),
        ("'My sheet'!B:B", "'My sheet'!C[-1]"),

        // Words and literals that are not references.
        ("IF(A1>0,\"A1 R1C1\",Sales)", "IF(R[-4]C[-2]>0,\"A1 R1C1\",Sales)"),
        ("ROUND(A1,2)+LOG10(B2)", "ROUND(R[-4]C[-2],2)+LOG10(R[-3]C[-1])"),
        ("IFERROR(A1,#N/A)+#REF!", "IFERROR(R[-4]C[-2],#N/A)+#REF!"),
        ("1E5+A1+.5+2E-3", "1E5+R[-4]C[-2]+.5+2E-3"),
        ("SUM({1,2;3,4})+A1", "SUM({1,2;3,4})+R[-4]C[-2]"),
        ("Table1[Col]+A1", "Table1[Col]+R[-4]C[-2]"),
        ("Rate*Cost+Rc1x", "Rate*Cost+Rc1x"),
    ];

    private static ChartWorkbook NewBook(ChartWorkbookOptions? options = null, params string[] sheets)
    {
        var book = new ChartWorkbook(options ?? ChartWorkbookOptions.Default);
        foreach (string name in sheets.Length == 0 ? ["Sheet1"] : sheets)
        {
            book.AddWorksheet(name);
        }

        return book;
    }

    private static string? R1C1Of(string a1, string cell = "C5")
    {
        ChartWorkbook book = NewBook();
        Cell target = book.GetCell(cell);
        target.StoreFormula(a1);
        return target.FormulaR1C1;
    }

    private static string A1Of(string r1c1, string cell = "C5")
    {
        ChartWorkbook book = NewBook();
        Cell target = book.GetCell(cell);
        target.SetFormulaR1C1(r1c1);
        return target.Formula!;
    }

    private static FormulaSyntaxException Rejected(string r1c1, string cell = "C5", ChartWorkbookOptions? options = null)
    {
        ChartWorkbook book = NewBook(options);
        Cell target = book.GetCell(cell);
        return Assert.ThrowsExactly<FormulaSyntaxException>(() => target.SetFormulaR1C1(r1c1), r1c1);
    }

    // ------------------------------------------------------------------ A1 to R1C1

    [TestMethod]
    public void FormulaR1C1_EveryReferenceForm_IsRelativeToTheCell()
    {
        foreach ((string a1, string r1c1) in s_inC5)
        {
            Assert.AreEqual(r1c1, R1C1Of(a1), a1);
        }
    }

    [TestMethod]
    public void FormulaR1C1_InTheFirstCell_HasOffsetsFromA1()
    {
        Assert.AreEqual("RC", R1C1Of("A1", "A1"));
        Assert.AreEqual("R[1]C[1]", R1C1Of("B2", "A1"));
        Assert.AreEqual("R1C1", R1C1Of("$A$1", "A1"));
        Assert.AreEqual("R[1048575]C[16383]", R1C1Of("XFD1048576", "A1"));
        Assert.AreEqual("R[-1048575]C[-16383]", R1C1Of("A1", "XFD1048576"));
        Assert.AreEqual("R", R1C1Of("1:1", "A1"));
        Assert.AreEqual("C[16383]", R1C1Of("XFD:XFD", "A1"));
    }

    [TestMethod]
    public void FormulaR1C1_KeepsTextAndCaseOutsideReferences_AndNormalizesReferences()
    {
        Assert.AreEqual("sum(R[-4]C[-2], RC[-1])", R1C1Of("sum(a1, b5)"));
        Assert.AreEqual("R[-4]C[-2]\n+ R[1]C", R1C1Of("a1\n+ c6"));
    }

    [TestMethod]
    public void FormulaR1C1_ShowsTheFormulaWithoutFuturePrefixes_AsFormulaDoes()
    {
        ChartWorkbook book = NewBook();
        Cell cell = book.GetCell("C1");
        cell.StoreFormula("_xlfn.CONCAT(A1,B1)");

        Assert.AreEqual("CONCAT(A1,B1)", cell.Formula);
        Assert.AreEqual("CONCAT(RC[-2],RC[-1])", cell.FormulaR1C1);
    }

    [TestMethod]
    public void FormulaR1C1_WithoutAFormulaOrWithTextThatDoesNotTokenize_IsNull()
    {
        ChartWorkbook book = NewBook();
        Cell plain = book.GetCell("A1");
        plain.SetValue(4d);
        Cell broken = book.GetCell("A2");
        broken.StoreFormula("SUM(\"unterminated");

        Assert.IsNull(book.GetCell("B1").FormulaR1C1);
        Assert.IsNull(plain.FormulaR1C1);
        Assert.AreEqual("SUM(\"unterminated", broken.Formula);
        Assert.IsNull(broken.FormulaR1C1);
    }

    [TestMethod]
    public void Formatter_ChecksItsArguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => R1C1Formatter.TryFormat(null!, 0, 0, null, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => R1C1Formatter.TryFormat("A1", 1_048_576, 0, null, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => R1C1Formatter.TryFormat("A1", 0, -1, null, out _));
    }

    // ------------------------------------------------------------------ R1C1 to A1

    [TestMethod]
    public void SetFormulaR1C1_EveryReferenceForm_StoresTheA1Text()
    {
        foreach ((string a1, string r1c1) in s_inC5)
        {
            Assert.AreEqual(a1, A1Of(r1c1), r1c1);
        }
    }

    [TestMethod]
    public void SetFormulaR1C1_RoundTripsThroughFormulaR1C1()
    {
        foreach ((string a1, _) in s_inC5)
        {
            ChartWorkbook book = NewBook();
            Cell first = book.GetCell("C5");
            first.StoreFormula(a1);
            Cell second = book.GetCell("C5");

            second.SetFormulaR1C1(first.FormulaR1C1!);

            Assert.AreEqual(a1, second.Formula, a1);
        }

        // The same text means other cells in another cell.
        ChartWorkbook other = NewBook();
        other.GetCell("C5").StoreFormula("SUM(B2:B4)+$A$1");
        string r1c1 = other.GetCell("C5").FormulaR1C1!;
        other.GetCell("E8").SetFormulaR1C1(r1c1);
        Assert.AreEqual("SUM(D5:D7)+$A$1", other.GetCell("E8").Formula);
    }

    [TestMethod]
    public void SetFormulaR1C1_AcceptsLowerCasePlusSignsEqualsAndTheOtherForms()
    {
        Assert.AreEqual("$A$1", A1Of("r1c1"));
        Assert.AreEqual("C5", A1Of("rc"));
        Assert.AreEqual("C6", A1Of("R[+1]C"));
        Assert.AreEqual("D5", A1Of("=RC[1]"));
        Assert.AreEqual("A1", A1Of("R[-4]C[-2]"));
        Assert.AreEqual("XFD1048576", A1Of("R[1048571]C[16381]"));
        Assert.AreEqual("$XFD$1048576", A1Of("R1048576C16384"));
        Assert.AreEqual("C$5", A1Of("R5C[0]"));
    }

    [TestMethod]
    public void SetFormulaR1C1_WholeRowsAndColumns_BecomeRowAndColumnRanges()
    {
        Assert.AreEqual("5:5", A1Of("R"));
        Assert.AreEqual("7:7", A1Of("R[2]"));
        Assert.AreEqual("$2:$5", A1Of("R2:R5"));
        Assert.AreEqual("2:5", A1Of("R[-3]:R"));
        Assert.AreEqual("C:C", A1Of("C"));
        Assert.AreEqual("D:D", A1Of("C[1]"));
        Assert.AreEqual("$A:$C", A1Of("C1:C3"));
        Assert.AreEqual("A:C", A1Of("C[-2]:C"));
        Assert.AreEqual("SUM(C:C)", A1Of("SUM(C)"));
        Assert.AreEqual("SUM(1:1,$3:$3)", A1Of("SUM(R[-4],R3)"));
    }

    [TestMethod]
    public void SetFormulaR1C1_WordsThatAreNotReferences_AreCopied()
    {
        Assert.AreEqual("ROUND(C5,2)", A1Of("ROUND(RC,2)"));
        Assert.AreEqual("ROW(C6)+COLUMN()+RAND()", A1Of("ROW(R[1]C)+COLUMN()+RAND()"));
        Assert.AreEqual("LOG10(C5)", A1Of("LOG10(RC)"));
        Assert.AreEqual("'R1C1 sheet'!C5", A1Of("'R1C1 sheet'!RC"));
        Assert.AreEqual("1E5+C5+2E3+.5", A1Of("1E5+RC+2E3+.5"));
        Assert.AreEqual("IFERROR(C5,#N/A)&#REF!", A1Of("IFERROR(RC,#N/A)&#REF!"));
        Assert.AreEqual("\"R1C1\"&\"say \"\"RC\"\"\"", A1Of("\"R1C1\"&\"say \"\"RC\"\"\""));
        Assert.AreEqual("INDEX({\"R1C1}\",2},1)", A1Of("INDEX({\"R1C1}\",2},1)"));
        Assert.AreEqual("Rate*Cost+C5", A1Of("Rate*Cost+RC"));
        Assert.AreEqual("Table1[[#This Row],[R1C1]]+C5", A1Of("Table1[[#This Row],[R1C1]]+RC"));
        Assert.AreEqual("[1]Sheet1!C5", A1Of("[1]Sheet1!RC"));
        Assert.AreEqual("Sheet1:Sheet3!C5", A1Of("Sheet1:Sheet3!RC"));
        Assert.AreEqual("CONCAT(C5,\"x\")", A1Of("_xlfn.CONCAT(RC,\"x\")"), "Formula shows the text without the future-function prefix.");
        Assert.AreEqual("C5#", A1Of("RC#"));
    }

    [TestMethod]
    public void SetFormulaR1C1_StoresTheA1TextAndTellsTheWorkbookOnce()
    {
        ChartWorkbook book = NewBook();
        var changes = new List<(int Row, int Column)>();
        book.AddChangeListener(new Listener(changes));
        Cell cell = book.GetCell("C5");

        cell.SetFormulaR1C1("SUM(R[-3]C:R[-1]C)");
        cell.SetFormulaR1C1("=SUM(R[-3]C:R[-1]C)");
        cell.SetFormula("SUM(C2:C4)");

        Assert.AreEqual("SUM(C2:C4)", cell.Formula);
        Assert.AreEqual("SUM(R[-3]C:R[-1]C)", cell.FormulaR1C1);
        Assert.AreEqual("4,2", string.Join(";", changes.Select(static change => change.Row + "," + change.Column)));
    }

    // ------------------------------------------------------------------ errors

    [TestMethod]
    public void SetFormulaR1C1_ReferenceOutsideTheGrid_ThrowsAtTheStartOfTheReference()
    {
        (string Text, int Position)[] cases =
        [
            ("R[-5]C", 0),
            ("SUM(R[-5]C)", 4),
            ("RC[-3]", 0),
            ("R1C1+R0C1", 5),
            ("R1C0", 0),
            ("R1048577C1", 0),
            ("R1C16385", 0),
            ("R[1048572]C", 0),
            ("R[0]C[16382]", 0),
            ("R99999999999C1", 0),
            ("R[-5]", 0),
            ("C[-3]", 0),
            ("C0", 0),
            ("R1048577", 0),
            ("1+R[-5]:R", 2),
        ];

        foreach ((string text, int position) in cases)
        {
            ChartWorkbook book = NewBook();
            Cell cell = book.GetCell("C5");
            cell.SetFormula("1+1");

            FormulaSyntaxException exception = Assert.ThrowsExactly<FormulaSyntaxException>(() => cell.SetFormulaR1C1(text), text);

            Assert.AreEqual(position, exception.Position, text);
            Assert.AreEqual("1+1", cell.Formula, "The cell is unchanged after " + text);
        }
    }

    [TestMethod]
    public void SetFormulaR1C1_A1TextAndDollarSigns_AreRefused()
    {
        (string Text, int Position)[] cases =
        [
            ("B2", 0),
            ("SUM(A1)", 4),
            ("RC+XFD1048576", 3),
            ("$A$1", 0),
            ("R1C1+$B", 5),
            ("RC$", 2),
        ];

        foreach ((string text, int position) in cases)
        {
            Assert.AreEqual(position, Rejected(text).Position, text);
        }

        // A word that only looks like a cell when it is a function or a worksheet name is not refused.
        Assert.AreEqual("LOG10(C5)", A1Of("LOG10(RC)"));
        Assert.AreEqual("Q1!C5", A1Of("Q1!RC"));
    }

    [TestMethod]
    public void SetFormulaR1C1_InvalidFormulas_ReportThePositionInTheR1C1Text()
    {
        // The A1 text of the first part is shorter than the R1C1 text, so a position taken from the A1 text would be wrong.
        Assert.AreEqual(10, Rejected("R[-1]C[-1])").Position);
        Assert.AreEqual(11, Rejected("R[-1]C[-1]+").Position, "A missing operand is found at the end of the text.");
        Assert.AreEqual(3, Rejected("SUM(R[-1]C[-1]").Position, "An unclosed parenthesis is reported at its offset.");
        Assert.AreEqual(0, Rejected(string.Empty).Position);
        Assert.AreEqual(2, Rejected("RC)").Position);
    }

    [TestMethod]
    public void SetFormulaR1C1_TextLongerThanMaxFormulaLength_ThrowsAtTheLimit()
    {
        var options = new ChartWorkbookOptions { MaxFormulaLength = 10 };

        Assert.AreEqual(10, Rejected("RC+RC+RC+RC", options: options).Position);
        ChartWorkbook book = NewBook(options);
        book.GetCell("C5").SetFormulaR1C1("RC+RC+RC");
        Assert.AreEqual("C5+C5+C5", book.GetCell("C5").Formula);

        // The limit applies to the A1 text too: R+R fits in 6 characters but 5:5+5:5 does not, and the position is that of the second R.
        Assert.AreEqual(2, Rejected("R+R", options: new ChartWorkbookOptions { MaxFormulaLength = 6 }).Position);
    }

    [TestMethod]
    public void SetFormulaR1C1_ArgumentsAreChecked()
    {
        ChartWorkbook book = NewBook();

        Assert.ThrowsExactly<ArgumentNullException>(() => book.GetCell("A1").SetFormulaR1C1(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => R1C1Reader.ToA1(null!, 0, 0, null, null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => R1C1Reader.ToA1("RC", -1, 0, null, null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => R1C1Reader.ToA1("RC", 0, 16_384, null, null));
    }

    private sealed class Listener(List<(int Row, int Column)> changes) : IWorkbookChangeListener
    {
        public void OnCellChanged(Worksheet worksheet, int row, int column, WorkbookCellChange change)
        {
            changes.Add((row, column));
        }

        public void OnWorksheetCleared(Worksheet worksheet)
        {
        }

        public void OnWorksheetAdded(Worksheet worksheet)
        {
        }

        public void OnWorksheetRenamed(Worksheet worksheet, string oldName)
        {
        }

        public void OnDefinedNameChanged(DefinedName name, bool added)
        {
        }
    }
}
