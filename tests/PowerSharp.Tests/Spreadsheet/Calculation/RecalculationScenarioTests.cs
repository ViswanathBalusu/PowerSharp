// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Calculation;
using PowerSharp.Spreadsheet.Functions;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Testing;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheet.Calculation;

/// <summary>
/// The scenario suite of the recalculation engine and the tests of its error model (T16.22.08, spec 16 TR-CHM-012, FR-CHM-322, FR-CHM-323): a small
/// model recalculated through dependency ordering, incremental updates, both settings of the circular-reference policy, volatile functions with a
/// fixed <c>TimeProvider</c> and determinism; the nine errors that evaluation produces, their file literals and their propagation; <c>#GETTING_DATA</c>
/// read and kept but never produced; NaN, infinities and negative zero; and the exception policy, which ends in an audit that loads workbooks of every
/// shape of the corpus and checks that no exception escapes. Every expected value is worked out by hand from the formulas and the spec tables.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-CHM-012")]
[Requirement("FR-CHM-322")]
[Requirement("FR-CHM-323")]
public sealed class RecalculationScenarioTests
{
    private const string MainNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string StrictNamespace = "http://purl.oclc.org/ooxml/spreadsheetml/main";

    // 2024-01-15 is serial 45306 in the 1900 date system.
    private const double January15 = 45306;

    private static readonly (string Literal, CellError Error)[] s_errors =
    [
        ("#NULL!", CellError.Null),
        ("#DIV/0!", CellError.Div0),
        ("#VALUE!", CellError.Value),
        ("#REF!", CellError.Ref),
        ("#NAME?", CellError.Name),
        ("#NUM!", CellError.Num),
        ("#N/A", CellError.NA),
        ("#GETTING_DATA", CellError.GettingData),
        ("#SPILL!", CellError.Spill),
        ("#CALC!", CellError.Calc),
    ];

    private static ChartWorkbook NewBook(CalculationMode mode = CalculationMode.Manual, bool throwOnCycle = true, params string[] sheets)
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default with { Calculation = mode, ThrowOnCircularReference = throwOnCycle });
        foreach (string name in sheets.Length == 0 ? ["Sheet1"] : sheets)
        {
            book.AddWorksheet(name);
        }

        return book;
    }

    private static void Formula(ChartWorkbook book, string cell, string formula)
    {
        book.GetCell(cell).SetFormula(formula);
    }

    // The stored value, read without the first-read evaluation.
    private static CellValue Stored(ChartWorkbook book, string cell)
    {
        Cell at = book.GetCell(cell);
        return at.Worksheet.Store.TryGet(at.Row, at.Column, out CellRecord record) ? record.Value : default;
    }

    private static CellValue Number(double value)
    {
        return CellValue.FromNumber(value);
    }

    private static CellValue Error(CellError error)
    {
        return CellValue.FromError(error);
    }

    private static string Joined(IEnumerable<string> items)
    {
        return string.Join(' ', items);
    }

    // ------------------------------------------------------------------ the model of the scenarios

    // Data holds units (A) and prices (B); Calc computes the net, the tax at the defined name TaxRate (0.25) and the gross; Summary reads them. The
    // formulas are set from the last dependant to the first precedent, and the name last, so that no order of setting helps the evaluation.
    private static ChartWorkbook BuildModel(bool reversed)
    {
        ChartWorkbook book = NewBook(CalculationMode.Manual, true, "Data", "Calc", "Summary");
        double[] units = [10, 20, 30, 40];
        double[] prices = [2.5, 4, 1.5, 3];
        for (int i = 0; i < 4; i++)
        {
            book.GetCell("Data!A" + (i + 1)).SetValue(units[i]);
            book.GetCell("Data!B" + (i + 1)).SetValue(prices[i]);
        }

        (string Cell, string Text)[] formulas =
        [
            ("Calc!A1", "SUMPRODUCT(Data!A1:A4,Data!B1:B4)"),
            ("Calc!A2", "Calc!A1*TaxRate"),
            ("Calc!A3", "Calc!A1+Calc!A2"),
            ("Summary!A1", "IF(Calc!A3>300,\"high\",\"low\")"),
            ("Summary!A2", "ROUND(Calc!A3/Data!A1,0)"),
            ("Summary!A3", "Summary!A1&\"-\"&Summary!A2"),
        ];
        if (reversed)
        {
            Array.Reverse(formulas);
        }

        foreach ((string cell, string text) in formulas)
        {
            Formula(book, cell, text);
        }

        _ = book.AddDefinedName("TaxRate", "0.25");
        return book;
    }

    private static readonly string[] s_modelCells = ["Calc!A1", "Calc!A2", "Calc!A3", "Summary!A1", "Summary!A2", "Summary!A3"];

    // ------------------------------------------------------------------ dependency ordering

    [TestMethod]
    public void Ordering_FormulasSetFromDependantToPrecedent_EvaluateInDependencyOrder()
    {
        ChartWorkbook book = BuildModel(reversed: true);

        RecalculationResult result = book.Recalculate();

        // 10 * 2.5 + 20 * 4 + 30 * 1.5 + 40 * 3 = 25 + 80 + 45 + 120 = 270; tax 270 * 0.25 = 67.5; gross 337.5; 337.5 / 10 = 33.75 rounds to 34.
        Assert.AreEqual(Number(270), Stored(book, "Calc!A1"));
        Assert.AreEqual(Number(67.5), Stored(book, "Calc!A2"));
        Assert.AreEqual(Number(337.5), Stored(book, "Calc!A3"));
        Assert.AreEqual(CellValue.FromText("high"), Stored(book, "Summary!A1"));
        Assert.AreEqual(Number(34), Stored(book, "Summary!A2"));
        Assert.AreEqual(CellValue.FromText("high-34"), Stored(book, "Summary!A3"));
        Assert.AreEqual(6, result.EvaluatedCells);
        Assert.AreEqual(6, result.ChangedCells);
        Assert.AreEqual(0, result.ErrorCells);
        Assert.AreEqual("Calc!A1 Calc!A2 Calc!A3 Summary!A1 Summary!A2 Summary!A3", Joined(result.ChangedCellReferences));
        Assert.IsEmpty(result.Cycles);
        Assert.IsEmpty(result.UnsupportedFunctions);
    }

    [TestMethod]
    public void Ordering_FirstReadOfAFormulaCell_EvaluatesItsPrecedentsFirst()
    {
        // OnRefresh evaluates a formula cell without a cached value when it is first read, whatever the order of the reads.
        ChartWorkbook book = NewBook(CalculationMode.OnRefresh);
        book.GetCell("A1").SetValue(3d);
        Formula(book, "C1", "B1*10");
        Formula(book, "B1", "A1+1");

        Assert.AreEqual(Number(40), book.GetCell("C1").Value);
        Assert.AreEqual(Number(4), book.GetCell("B1").Value);
    }

    // ------------------------------------------------------------------ incremental updates

    [TestMethod]
    public void Incremental_EachEditEvaluatesOnlyWhatReadsIt_AndMatchesAFullRecalculationInTheEnd()
    {
        ChartWorkbook book = BuildModel(reversed: false);
        _ = book.Recalculate();

        // 22 units at 4: 25 + 88 + 45 + 120 = 278; tax 69.5; gross 347.5; 34.75 rounds to 35. Summary!A1 stays "high".
        book.GetCell("Data!A2").SetValue(22d);
        RecalculationResult first = book.Recalculate();
        Assert.AreEqual(6, first.EvaluatedCells);
        Assert.AreEqual("Calc!A1 Calc!A2 Calc!A3 Summary!A2 Summary!A3", Joined(first.ChangedCellReferences));
        Assert.AreEqual(Number(347.5), Stored(book, "Calc!A3"));
        Assert.AreEqual(Number(35), Stored(book, "Summary!A2"));

        // Price 1 for the 40 units: 25 + 88 + 45 + 40 = 198; tax 49.5; gross 247.5 is not above 300: "low"; 24.75 rounds to 25.
        book.GetCell("Data!B4").SetValue(1d);
        RecalculationResult second = book.Recalculate();
        Assert.AreEqual(6, second.EvaluatedCells);
        Assert.AreEqual(6, second.ChangedCells);
        Assert.AreEqual(CellValue.FromText("low-25"), Stored(book, "Summary!A3"));

        // A cell that nothing reads evaluates nothing.
        book.GetCell("Data!C1").SetValue(99d);
        RecalculationResult third = book.Recalculate();
        Assert.AreEqual(0, third.EvaluatedCells);
        Assert.AreEqual(0, third.ChangedCells);

        // Zero units in the first row: 0 + 88 + 45 + 40 = 173; tax 43.25; gross 216.25; dividing by Data!A1 = 0 is #DIV/0!, which the text formula carries on.
        book.GetCell("Data!A1").SetValue(0d);
        RecalculationResult fourth = book.Recalculate();
        Assert.AreEqual(Error(CellError.Div0), Stored(book, "Summary!A2"));
        Assert.AreEqual(Error(CellError.Div0), Stored(book, "Summary!A3"));
        Assert.AreEqual(Number(216.25), Stored(book, "Calc!A3"));
        Assert.AreEqual(2, fourth.ErrorCells);

        // 5 units: 12.5 + 88 + 45 + 40 = 185.5; tax 46.375; gross 231.875; 231.875 / 5 = 46.375 rounds to 46. The errors are gone.
        book.GetCell("Data!A1").SetValue(5d);
        RecalculationResult fifth = book.Recalculate();
        Assert.AreEqual(0, fifth.ErrorCells);
        Assert.AreEqual(Number(185.5), Stored(book, "Calc!A1"));
        Assert.AreEqual(Number(46.375), Stored(book, "Calc!A2"));
        Assert.AreEqual(Number(231.875), Stored(book, "Calc!A3"));
        Assert.AreEqual(Number(46), Stored(book, "Summary!A2"));
        Assert.AreEqual(CellValue.FromText("low-46"), Stored(book, "Summary!A3"));

        // The same inputs in a new workbook, recalculated in full, give the same values.
        ChartWorkbook twin = BuildModel(reversed: true);
        twin.GetCell("Data!A1").SetValue(5d);
        twin.GetCell("Data!A2").SetValue(22d);
        twin.GetCell("Data!B4").SetValue(1d);
        _ = twin.Recalculate(new RecalculationOptions { Full = true });
        foreach (string cell in s_modelCells)
        {
            Assert.AreEqual(Stored(twin, cell), Stored(book, cell), cell);
        }
    }

    [TestMethod]
    public void Incremental_ASecondRecalculationWithoutEdits_EvaluatesNothing()
    {
        ChartWorkbook book = BuildModel(reversed: false);
        _ = book.Recalculate();

        RecalculationResult again = book.Recalculate();

        Assert.AreEqual(0, again.EvaluatedCells);
        Assert.AreEqual(0, again.ChangedCells);
        Assert.IsEmpty(again.ChangedCellReferences);
    }

    // ------------------------------------------------------------------ circular references, both settings

    [TestMethod]
    public void Circular_ThrowOnCircularReference_ThrowsBeforeAnythingChanges()
    {
        ChartWorkbook book = NewBook(CalculationMode.Manual, throwOnCycle: true);
        Formula(book, "A1", "B1+1");
        Formula(book, "B1", "A1+1");
        Formula(book, "C1", "2*3");

        FormulaCircularReferenceException exception = Assert.ThrowsExactly<FormulaCircularReferenceException>(() => book.Recalculate());

        Assert.AreEqual("Sheet1!A1 Sheet1!B1", Joined(exception.Cycle));
        Assert.AreEqual("Sheet1!A1", exception.CellReference);
        Assert.AreEqual("PS1611", exception.Code.Value);
        Assert.IsTrue(Stored(book, "C1").IsEmpty, "The cell outside the cycle was not evaluated either.");

        // Breaking the cycle makes the same workbook recalculate: B1 = 5, A1 = 6, C1 = 6.
        Formula(book, "B1", "5");
        RecalculationResult result = book.Recalculate();
        Assert.IsEmpty(result.Cycles);
        Assert.AreEqual(Number(6), Stored(book, "A1"));
        Assert.AreEqual(Number(6), Stored(book, "C1"));
    }

    [TestMethod]
    public void Circular_NotThrown_KeepsTheCyclesCachedValuesEvaluatesTheRestAndReportsPs1611OnceThroughTheWorkbooksDiagnostics()
    {
        // A1 = B1+1 (cached 4) and B1 = A1*2 (cached 9) form a cycle; C1 = A1+B1 reads it; D1 stands apart.
        string sheet =
            "<worksheet xmlns=\"" + MainNamespace + "\"><sheetData><row r=\"1\">"
            + "<c r=\"A1\"><f>B1+1</f><v>4</v></c><c r=\"B1\"><f>A1*2</f><v>9</v></c><c r=\"C1\"><f>A1+B1</f><v>0</v></c><c r=\"D1\"><f>2*3</f></c>"
            + "</row></sheetData></worksheet>";
        var sink = new CollectingDiagnosticsSink();
        using Loaded loaded = Load(WorkbookTestPackages.Package(worksheetBytes: WorkbookTestPackages.Utf8(sheet)), sink, ChartWorkbookOptions.Default with { ThrowOnCircularReference = false });
        ChartWorkbook book = loaded.Book;

        RecalculationResult first = book.Recalculate(new RecalculationOptions { Full = true });
        RecalculationResult second = book.Recalculate(new RecalculationOptions { Full = true });

        Assert.AreEqual("Sheet1!A1 Sheet1!B1", Joined(first.Cycles.Single().Cells));
        Assert.AreEqual(Number(4), Stored(book, "A1"));
        Assert.AreEqual(Number(9), Stored(book, "B1"));
        Assert.AreEqual(Number(13), Stored(book, "C1"));
        Assert.AreEqual(Number(6), Stored(book, "D1"));
        Assert.HasCount(1, second.Cycles);
        Assert.AreEqual(1, sink.Diagnostics.Count(static diagnostic => diagnostic.Code.Value == "PS1611"), "Reported once per cycle in the operation's diagnostics.");
    }

    [TestMethod]
    public void Circular_TheCallOverridesTheWorkbooksSetting()
    {
        ChartWorkbook throwing = NewBook(CalculationMode.Manual, throwOnCycle: true);
        Formula(throwing, "A1", "A1+1");
        RecalculationResult kept = throwing.Recalculate(new RecalculationOptions { ThrowOnCircularReference = false });
        Assert.AreEqual("Sheet1!A1", Joined(kept.Cycles.Single().Cells));
        Assert.AreEqual(Number(0), Stored(throwing, "A1"), "A cycle without a cached value is fixed at 0, as Excel shows.");

        ChartWorkbook lenient = NewBook(CalculationMode.Manual, throwOnCycle: false);
        Formula(lenient, "A1", "A1+1");
        _ = Assert.ThrowsExactly<FormulaCircularReferenceException>(() => lenient.Recalculate(new RecalculationOptions { ThrowOnCircularReference = true }));
    }

    // ------------------------------------------------------------------ volatile functions with a fixed TimeProvider

    [TestMethod]
    public void Volatile_ByDefaultNothingIsEvaluatedAndNoClockIsRead_AndWithTheOptionTheFixedClockIsUsed()
    {
        ChartWorkbook book = NewBook(CalculationMode.Manual, true, "Data", "Other");
        book.TimeProvider = new FailingClock();
        string[] cells = ["Data!A1", "Data!B1", "Data!C1", "Data!D1", "Data!E1"];
        string[] formulas = ["RAND()", "TODAY()", "NOW()", "B1+1", "INT(C1*24)"];
        for (int i = 0; i < cells.Length; i++)
        {
            book.GetCell(cells[i]).SetValue(-1d);
            Formula(book, cells[i], formulas[i]);
        }

        // By default the cells keep their cached values, and the clock that fails the test is not read.
        RecalculationResult kept = book.Recalculate(new RecalculationOptions { Full = true, Time = new FailingClock() });
        Assert.AreEqual(0, kept.EvaluatedCells);
        foreach (string cell in cells)
        {
            Assert.AreEqual(Number(-1), Stored(book, cell), cell);
        }

        // 2024-01-15 06:00 UTC: TODAY is 45306, NOW 45306.25, D1 45307 and E1 = INT(45306.25 * 24) = 1087350; RAND is the generator's value for
        // (sheet 0, row 0, column 0, call 0) with seed 2024, computed outside PowerSharp.
        var clock = new FixedClock(new DateTimeOffset(2024, 1, 15, 6, 0, 0, TimeSpan.Zero));
        _ = book.Recalculate(new RecalculationOptions { IncludeVolatile = true, Time = clock, RandomSeed = 2024 });
        Assert.AreEqual(Number(0.23011702022018832), Stored(book, "Data!A1"));
        Assert.AreEqual(Number(January15), Stored(book, "Data!B1"));
        Assert.AreEqual(Number(January15 + 0.25), Stored(book, "Data!C1"));
        Assert.AreEqual(Number(January15 + 1), Stored(book, "Data!D1"));
        Assert.AreEqual(Number(1_087_350), Stored(book, "Data!E1"));

        // A later clock moves TODAY and NOW and what reads them; RAND depends on the seed and the cell only.
        var later = new FixedClock(new DateTimeOffset(2024, 1, 16, 18, 0, 0, TimeSpan.Zero));
        _ = book.Recalculate(new RecalculationOptions { IncludeVolatile = true, Time = later, RandomSeed = 2024 });
        Assert.AreEqual(Number(0.23011702022018832), Stored(book, "Data!A1"));
        Assert.AreEqual(Number(January15 + 1), Stored(book, "Data!B1"));
        Assert.AreEqual(Number(January15 + 1.75), Stored(book, "Data!C1"));
        Assert.AreEqual(Number(January15 + 2), Stored(book, "Data!D1"));
        Assert.AreEqual(Number(1_087_386), Stored(book, "Data!E1"), "INT(45307.75 * 24) = 1087368 + 18.");
    }

    // ------------------------------------------------------------------ determinism

    [TestMethod]
    public void Determinism_TheOrderOfSettingFormulasAndTheKindOfRecalculationDoNotChangeTheResult()
    {
        ChartWorkbook forward = BuildModel(reversed: false);
        ChartWorkbook backward = BuildModel(reversed: true);

        RecalculationResult forwardResult = forward.Recalculate();
        RecalculationResult backwardResult = backward.Recalculate(new RecalculationOptions { Full = true });

        foreach (string cell in s_modelCells)
        {
            Assert.AreEqual(Stored(forward, cell), Stored(backward, cell), cell);
        }

        Assert.AreEqual(forwardResult.EvaluatedCells, backwardResult.EvaluatedCells);
        Assert.AreEqual(Joined(forwardResult.ChangedCellReferences), Joined(backwardResult.ChangedCellReferences));
        Assert.AreEqual(forwardResult.ErrorCells, backwardResult.ErrorCells);
    }

    [TestMethod]
    public void Determinism_TheSameWorkbookAndOptionsGiveTheSameRandomNumbers()
    {
        static ChartWorkbook Build()
        {
            ChartWorkbook book = NewBook(CalculationMode.Manual, true, "Data");
            Formula(book, "A1", "RAND()");
            Formula(book, "B1", "RANDBETWEEN(1,6)+RAND()");
            Formula(book, "C1", "A1+B1");
            return book;
        }

        ChartWorkbook one = Build();
        ChartWorkbook two = Build();
        var options = new RecalculationOptions { Full = true, RandomSeed = 7 };

        _ = one.Recalculate(options);
        _ = two.Recalculate(options);
        _ = two.Recalculate(options with { RandomSeed = 8 });
        _ = two.Recalculate(options);

        foreach (string cell in (string[])["Data!A1", "Data!B1", "Data!C1"])
        {
            Assert.AreEqual(CellValueKind.Number, Stored(one, cell).Kind, cell);
            Assert.AreEqual(Stored(one, cell), Stored(two, cell), cell);
        }
    }

    // ------------------------------------------------------------------ the error model: the nine errors that evaluation produces

    [TestMethod]
    [DataRow("A1:A2 C1:C2", CellError.Null)]
    [DataRow("1/0", CellError.Div0)]
    [DataRow("MOD(5,0)", CellError.Div0)]
    [DataRow("AVERAGE(Z1:Z3)", CellError.Div0)]
    [DataRow("\"a\"+1", CellError.Value)]
    [DataRow("A3*2", CellError.Value)]
    [DataRow("REPT(\"ab\",20000)", CellError.Value)]
    [DataRow("#REF!+1", CellError.Ref)]
    [DataRow("INDEX(A1:A2,5)", CellError.Ref)]
    [DataRow("NoSuchName+1", CellError.Name)]
    [DataRow("INDIRECT(\"A1\")", CellError.Name)]
    [DataRow("SQRT(-1)", CellError.Num)]
    [DataRow("LN(0)", CellError.Num)]
    [DataRow("1E308*10", CellError.Num)]
    [DataRow("-1E308*10", CellError.Num)]
    [DataRow("POWER(10,400)", CellError.Num)]
    [DataRow("EXP(1000)", CellError.Num)]
    [DataRow("NA()", CellError.NA)]
    [DataRow("MATCH(99,A1:A2,0)", CellError.NA)]
    [DataRow("SEQUENCE(0)", CellError.Calc)]
    [DataRow("FILTER(A1:A2,A1:A2>100)", CellError.Calc)]
    public void Evaluation_ProducesEachOfTheErrorsOfTheTable(string formula, CellError expected)
    {
        ChartWorkbook book = InputBook();
        Formula(book, "H1", formula);

        RecalculationResult result = book.Recalculate();

        Assert.AreEqual(Error(expected), Stored(book, "H1"), formula);
        Assert.AreEqual(1, result.ErrorCells);
    }

    [TestMethod]
    public void Evaluation_ASpillThatIsBlockedGivesSpillAndTheCellsStayAsTheyWere()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A2").SetValue(5d);
        Formula(book, "A1", "SEQUENCE(3)");

        _ = book.Recalculate();

        Assert.AreEqual(Error(CellError.Spill), Stored(book, "A1"));
        Assert.AreEqual(Number(5), Stored(book, "A2"));
        Assert.IsTrue(Stored(book, "A3").IsEmpty);
    }

    [TestMethod]
    public void Evaluation_TheNineProducibleErrorsAreAllOfTheErrorsButGettingData()
    {
        CellError[] producible = [.. Enum.GetValues<CellError>().Where(ErrorPolicy.IsProducible)];

        CollectionAssert.AreEquivalent(
            new[] { CellError.Null, CellError.Div0, CellError.Value, CellError.Ref, CellError.Name, CellError.Num, CellError.NA, CellError.Spill, CellError.Calc },
            producible);
        Assert.IsFalse(ErrorPolicy.IsProducible(CellError.GettingData));
        Assert.IsFalse(ErrorPolicy.IsProducible((CellError)99));
    }

    // ------------------------------------------------------------------ literals

    [TestMethod]
    public void Literals_EachErrorHasItsFileLiteral_AndTheTableIsInTheOrderOfTheEnum()
    {
        Assert.AreEqual(10, ErrorPolicy.Count);
        Assert.HasCount(10, Enum.GetValues<CellError>());
        foreach ((string literal, CellError error) in s_errors)
        {
            Assert.AreEqual(literal, ErrorPolicy.Literal(error), error.ToString());
            Assert.AreEqual(literal, WorkbookPackageWriter.ErrorLiteral(Error(error)), error.ToString());
            Assert.IsTrue(ErrorPolicy.TryParse(literal, StringComparison.Ordinal, out CellError parsed), literal);
            Assert.AreEqual(error, parsed, literal);
            Assert.AreEqual(Error(error), WorksheetReader.ErrorValue(literal), literal);
        }
    }

    [TestMethod]
    public void Literals_TheFileFormatIsCaseSensitive_FormulaTextAndCriteriaAreNot_AndOtherTextIsNotAnError()
    {
        Assert.IsFalse(ErrorPolicy.TryParse("#n/a", StringComparison.Ordinal, out _));
        Assert.IsTrue(ErrorPolicy.TryParse("#n/a", StringComparison.OrdinalIgnoreCase, out CellError error));
        Assert.AreEqual(CellError.NA, error);
        Assert.IsFalse(ErrorPolicy.TryParse("#N/A ", StringComparison.Ordinal, out _), "The literal must be the whole text.");
        Assert.IsFalse(ErrorPolicy.TryParse("#NAME", StringComparison.Ordinal, out _));
        Assert.IsFalse(ErrorPolicy.TryParse(string.Empty, StringComparison.Ordinal, out _));
        Assert.IsTrue(ErrorPolicy.TryMatchPrefix("#REF!+1", StringComparison.Ordinal, out int length, out error));
        Assert.AreEqual(5, length);
        Assert.AreEqual(CellError.Ref, error);
        Assert.IsFalse(ErrorPolicy.TryMatchPrefix("#REFERENCE", StringComparison.Ordinal, out _, out _));

        // An error that the model does not know loads as #VALUE! and keeps its literal, which is written back as it was (FR-CHM-272).
        CellValue unknown = WorksheetReader.ErrorValue("#BOGUS!");
        Assert.AreEqual(CellError.Value, unknown.Error);
        Assert.AreEqual("#BOGUS!", WorkbookPackageWriter.ErrorLiteral(unknown));
    }

    [TestMethod]
    public void Literals_ErrorsThatEvaluationProducesAreWrittenToAFileAndReadBackAsTheSameErrors()
    {
        // One formula per error that the table lists, in A1:A9 of the template workbook; A8 is blocked by A9 (SEQUENCE(2) spills into it).
        (string Formula, CellError Error)[] cases =
        [
            ("A10:A11 C10:C11", CellError.Null),
            ("1/0", CellError.Div0),
            ("\"a\"+1", CellError.Value),
            ("#REF!+1", CellError.Ref),
            ("NoSuchName+1", CellError.Name),
            ("SQRT(-1)", CellError.Num),
            ("NA()", CellError.NA),
            ("SEQUENCE(2)", CellError.Spill),
            ("SEQUENCE(0)", CellError.Calc),
        ];
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default with { Calculation = CalculationMode.Manual });
        for (int i = 0; i < cases.Length; i++)
        {
            Formula(book, "Sheet1!A" + (i + 1), cases[i].Formula);
        }

        // SEQUENCE(2) at A8 needs A9 empty; A9 holds a formula, so A8 is #SPILL!.
        _ = book.Recalculate();
        byte[] bytes;
        using (var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink())))
        {
            bytes = WorkbookPackageWriter.WriteNew(book, scope);
        }

        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        XDocument sheet;
        using (Stream entry = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open())
        {
            sheet = XDocument.Load(entry);
        }

        XNamespace main = MainNamespace;
        for (int i = 0; i < cases.Length; i++)
        {
            XElement cell = sheet.Descendants(main + "c").Single(c => (string?)c.Attribute("r") == "A" + (i + 1));
            Assert.AreEqual("e", (string?)cell.Attribute("t"), cases[i].Formula);
            Assert.AreEqual(ErrorPolicy.Literal(cases[i].Error), (string?)cell.Element(main + "v"), cases[i].Formula);
        }

        using var readScope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        ChartWorkbook back = WorkbookPackageReader.Read(new MemoryStream(bytes), ChartWorkbookOptions.Default, readScope).Workbook!;
        for (int i = 0; i < cases.Length; i++)
        {
            Assert.AreEqual(Error(cases[i].Error), back.GetCell("Sheet1!A" + (i + 1)).Value, cases[i].Formula);
        }
    }

    // ------------------------------------------------------------------ propagation: the first error met in evaluation order

    [TestMethod]
    [DataRow("P1+P2", CellError.NA)]
    [DataRow("P2+P1", CellError.Div0)]
    [DataRow("P3+P2+P1", CellError.Num)]
    [DataRow("P1&P2", CellError.NA)]
    [DataRow("P2*P3", CellError.Div0)]
    [DataRow("P1>P2", CellError.NA)]
    [DataRow("-P3", CellError.Num)]
    [DataRow("SUM(P2,P1)", CellError.Div0)]
    [DataRow("SUM(P1:P3)", CellError.NA)]
    [DataRow("MAX(P3,P1)", CellError.Num)]
    [DataRow("AND(P2,P1)", CellError.Div0)]
    [DataRow("IF(TRUE,P2,P1)", CellError.Div0)]
    [DataRow("IF(P3,P1,P2)", CellError.Num)]
    [DataRow("ROUND(P2,P1)", CellError.Div0)]
    [DataRow("IFNA(P2,8)", CellError.Div0)]
    public void Propagation_AnOperationWithSeveralErrorOperandsGivesTheFirstOneMet(string formula, CellError expected)
    {
        ChartWorkbook book = NewBook();
        Formula(book, "P1", "NA()");
        Formula(book, "P2", "1/0");
        Formula(book, "P3", "SQRT(-1)");
        Formula(book, "H1", formula);

        _ = book.Recalculate();

        Assert.AreEqual(Error(expected), Stored(book, "H1"), formula);
    }

    [TestMethod]
    [DataRow("IFERROR(P1,7)", 7d)]
    [DataRow("IFERROR(P2,7)", 7d)]
    [DataRow("IFNA(P1,8)", 8d)]
    public void Propagation_FunctionsThatCatchErrorsStopThem(string formula, double expected)
    {
        ChartWorkbook book = NewBook();
        Formula(book, "P1", "NA()");
        Formula(book, "P2", "1/0");
        Formula(book, "H1", formula);

        _ = book.Recalculate();

        Assert.AreEqual(Number(expected), Stored(book, "H1"), formula);
    }

    [TestMethod]
    [DataRow("ISERROR(P3)", true)]
    [DataRow("ISERR(P1)", false)]
    [DataRow("ISNA(P1)", true)]
    [DataRow("ISNA(P2)", false)]
    public void Propagation_TheErrorTestsAnswerAboutTheError(string formula, bool expected)
    {
        ChartWorkbook book = NewBook();
        Formula(book, "P1", "NA()");
        Formula(book, "P2", "1/0");
        Formula(book, "P3", "SQRT(-1)");
        Formula(book, "H1", formula);

        _ = book.Recalculate();

        Assert.AreEqual(CellValue.FromBoolean(expected), Stored(book, "H1"), formula);
    }

    // ------------------------------------------------------------------ #GETTING_DATA is read and kept, never produced

    [TestMethod]
    public void GettingData_IsKeptFromTheFileAndPropagatedByFormulas_AndWrittenBackAsItWas()
    {
        string sheet =
            "<worksheet xmlns=\"" + MainNamespace + "\"><sheetData><row r=\"1\">"
            + "<c r=\"A1\" t=\"e\"><v>#GETTING_DATA</v></c>"
            + "<c r=\"B1\"><f>A1</f></c><c r=\"C1\"><f>A1+1</f></c><c r=\"D1\"><f>ISERROR(A1)</f></c><c r=\"E1\"><f>ISNA(A1)</f></c>"
            + "<c r=\"F1\"><f>IFERROR(A1,5)</f></c><c r=\"G1\"><f>SUM(A1,2)</f></c>"
            + "</row></sheetData></worksheet>";
        var sink = new CollectingDiagnosticsSink();
        using Loaded loaded = Load(WorkbookTestPackages.Package(worksheetBytes: WorkbookTestPackages.Utf8(sheet)), sink);
        ChartWorkbook book = loaded.Book;

        _ = book.Recalculate(new RecalculationOptions { Full = true });

        Assert.AreEqual(Error(CellError.GettingData), Stored(book, "A1"));
        Assert.AreEqual(Error(CellError.GettingData), Stored(book, "B1"));
        Assert.AreEqual(Error(CellError.GettingData), Stored(book, "C1"));
        Assert.AreEqual(CellValue.FromBoolean(true), Stored(book, "D1"));
        Assert.AreEqual(CellValue.FromBoolean(false), Stored(book, "E1"));
        Assert.AreEqual(Number(5), Stored(book, "F1"));
        Assert.AreEqual(Error(CellError.GettingData), Stored(book, "G1"));
        Assert.AreEqual("#GETTING_DATA", WorkbookPackageWriter.ErrorLiteral(Stored(book, "A1")));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)] // All cases: every function over every combination of up to three operands, more than 15,000 formulas.
    public void GettingData_NoFunctionOfTheTableAndNoOperatorProducesItOrAnythingThatBreaksTheRulesOfTheValues()
    {
        // Every function over every combination of up to three operands of an alphabet that has numbers, text, a Boolean, a blank cell, a range and an
        // error: the evaluation never throws, never makes #GETTING_DATA, and gives only finite numbers (negative zero as zero) and texts of at most
        // 32,767 code units (FR-CHM-322).
        string[] alphabet = ["0", "-1.5", "\"x\"", "TRUE", "In!E1", "In!D1:D3", "#N/A"];
        var book = new ChartWorkbook(ChartWorkbookOptions.Default with { Calculation = CalculationMode.Manual });
        book.AddWorksheet("In");
        book.AddWorksheet("F");
        book.GetCell("In!D1").SetValue(1d);
        book.GetCell("In!D2").SetValue(2d);
        book.GetCell("In!D3").SetValue(3d);

        var texts = new List<string>();
        for (int id = 0; id < FunctionTable.Count; id++)
        {
            FunctionDescriptor descriptor = FunctionTable.Describe((FormulaFunctionId)id);
            for (int arity = descriptor.MinArguments; arity <= Math.Min(descriptor.MaxArguments, 3); arity++)
            {
                if (!descriptor.AcceptsArgumentCount(arity))
                {
                    continue;
                }

                int combinations = (int)Math.Pow(alphabet.Length, arity);
                for (int combination = 0; combination < combinations; combination++)
                {
                    string[] arguments = new string[arity];
                    int rest = combination;
                    for (int position = 0; position < arity; position++)
                    {
                        arguments[position] = alphabet[rest % alphabet.Length];
                        rest /= alphabet.Length;
                    }

                    string text = descriptor.Name + "(" + string.Join(',', arguments) + ")";
                    try
                    {
                        book.GetCell(1, texts.Count, 0).SetFormula(text);
                        texts.Add(text);
                    }
                    catch (FormulaSyntaxException)
                    {
                        // A caller error: the text is not a valid call of the function, such as LET without a name.
                    }
                }
            }
        }

        Assert.IsGreaterThan(15_000, texts.Count);
        _ = book.Recalculate(new RecalculationOptions { Full = true, Time = new FixedClock(new DateTimeOffset(2024, 1, 15, 6, 0, 0, TimeSpan.Zero)), RandomSeed = 3 });

        var violations = new List<string>();
        for (int i = 0; i < texts.Count; i++)
        {
            CellValue value = Stored(book, "F!A" + (i + 1));
            switch (value.Kind)
            {
                case CellValueKind.Error when !ErrorPolicy.IsProducible(value.Error):
                    violations.Add(texts[i] + " produced " + ErrorPolicy.Literal(value.Error));
                    break;
                case CellValueKind.Number when !double.IsFinite(value.Number) || BitConverter.DoubleToInt64Bits(value.Number) == long.MinValue:
                    violations.Add(texts[i] + " produced the number with the bits " + BitConverter.DoubleToInt64Bits(value.Number));
                    break;
                case CellValueKind.Text when value.Text!.Length > 32_767:
                    violations.Add(texts[i] + " produced a text of " + value.Text.Length + " code units");
                    break;
                default:
                    break;
            }
        }

        Assert.IsEmpty(violations, string.Join('\n', violations.Take(10)));
    }

    // ------------------------------------------------------------------ numbers: NaN, infinities and negative zero

    [TestMethod]
    public void Normalize_NotANumberAndInfinitiesAreNumErrorsAndNegativeZeroIsZero()
    {
        Assert.AreEqual(Error(CellError.Num), ErrorPolicy.Normalize(Number(double.NaN)));
        Assert.AreEqual(Error(CellError.Num), ErrorPolicy.Normalize(Number(double.PositiveInfinity)));
        Assert.AreEqual(Error(CellError.Num), ErrorPolicy.Normalize(Number(double.NegativeInfinity)));

        CellValue zero = ErrorPolicy.Normalize(Number(-0d));
        Assert.AreEqual(CellValueKind.Number, zero.Kind);
        Assert.AreEqual(0L, BitConverter.DoubleToInt64Bits(zero.Number), "Positive zero has all bits clear.");
        Assert.AreEqual(Number(1.5), ErrorPolicy.Normalize(Number(1.5)));
        Assert.AreEqual(Number(-1.5), ErrorPolicy.Normalize(Number(-1.5)));
        Assert.AreEqual(Number(double.Epsilon), ErrorPolicy.Normalize(Number(double.Epsilon)));
    }

    [TestMethod]
    public void Normalize_TextOfMoreThan32767CodeUnitsIsValueAndOtherValuesAreUnchanged()
    {
        var longest = CellValue.FromText(new string('x', 32_767));
        Assert.AreEqual(longest, ErrorPolicy.Normalize(longest));
        Assert.AreEqual(Error(CellError.Value), ErrorPolicy.Normalize(CellValue.FromText(new string('x', 32_768))));
        Assert.AreEqual(CellValue.Empty, ErrorPolicy.Normalize(CellValue.Empty));
        Assert.AreEqual(CellValue.FromBoolean(true), ErrorPolicy.Normalize(CellValue.FromBoolean(true)));
        Assert.AreEqual(Error(CellError.GettingData), ErrorPolicy.Normalize(Error(CellError.GettingData)), "A kept error stays what it is.");
    }

    [TestMethod]
    [DataRow("0*-1")]
    [DataRow("-0")]
    [DataRow("ROUND(-0.4,0)")]
    [DataRow("TRUNC(-0.5)")]
    [DataRow("-1*0")]
    [DataRow("SUM(-0,0)*-1")]
    public void Evaluation_NegativeZeroIsStoredAsZero(string formula)
    {
        ChartWorkbook book = NewBook();
        Formula(book, "H1", formula);

        _ = book.Recalculate();

        CellValue value = Stored(book, "H1");
        Assert.AreEqual(CellValueKind.Number, value.Kind, formula);
        Assert.AreEqual(0L, BitConverter.DoubleToInt64Bits(value.Number), formula);
    }

    // ------------------------------------------------------------------ exceptions: caller errors and the circular-reference policy only

    [TestMethod]
    public void Exceptions_CallerErrorsThrowTheFourSubclassesWithTheirDataAndTheAffectedCell()
    {
        ChartWorkbook book = NewBook();

        FormulaSyntaxException syntax = Assert.ThrowsExactly<FormulaSyntaxException>(() => book.GetCell("B2").SetFormula("1+*2"));
        Assert.AreEqual(2, syntax.Position);
        Assert.AreEqual("Sheet1!B2", syntax.CellReference);
        Assert.AreEqual("PS1620", syntax.Code.Value);

        UnsupportedCellValueException nan = Assert.ThrowsExactly<UnsupportedCellValueException>(() => book.GetCell("C3").SetValue(double.NaN));
        Assert.AreEqual(typeof(double), nan.ValueType);
        Assert.AreEqual("Sheet1!C3", nan.CellReference);
        UnsupportedCellValueException other = Assert.ThrowsExactly<UnsupportedCellValueException>(() => book.GetCell("C3").SetValue(new object()));
        Assert.AreEqual(typeof(object), other.ValueType);
        UnsupportedCellValueException longText = Assert.ThrowsExactly<UnsupportedCellValueException>(() => book.GetCell("C3").SetValue(new string('x', 32_768)));
        Assert.AreEqual(typeof(string), longText.ValueType);
        Assert.IsTrue(Stored(book, "C3").IsEmpty, "The cell is unchanged.");

        _ = Assert.ThrowsExactly<InvalidCellReferenceException>(() => book.GetCell("A0"));
        _ = Assert.ThrowsExactly<InvalidCellReferenceException>(() => book.GetCell("XFE1"));

        Formula(book, "A1", "A1");
        FormulaCircularReferenceException cycle = Assert.ThrowsExactly<FormulaCircularReferenceException>(() => book.Recalculate());
        Assert.AreEqual("Sheet1!A1", cycle.CellReference);
        Assert.IsInstanceOfType<ChartWorkbookException>(syntax);
        Assert.IsInstanceOfType<ChartWorkbookException>(nan);
        Assert.IsInstanceOfType<ChartWorkbookException>(cycle);
    }

    [TestMethod]
    public void Exceptions_ACancelledRecalculationThrowsTheCallersCancellationAndChangesNothing()
    {
        ChartWorkbook book = BuildModel(reversed: false);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => book.Recalculate(ct: cancelled.Token));

        foreach (string cell in s_modelCells)
        {
            Assert.IsTrue(Stored(book, cell).IsEmpty, cell);
        }
    }

    [TestMethod]
    public void Exceptions_ProblemsInALoadedFileAreDiagnosticsAndTheCellsKeepTheirCachedValues()
    {
        var sink = new CollectingDiagnosticsSink();
        using Loaded loaded = Load(HostilePackage(MainNamespace), sink, ChartWorkbookOptions.Default with { ThrowOnCircularReference = false });
        ChartWorkbook book = loaded.Book;

        RecalculationResult result = book.Recalculate(new RecalculationOptions { Full = true });

        // The formula text that does not parse keeps its cached value and is reported with PS1620 naming the cell; so is the name that does not parse.
        Assert.AreEqual(Number(3), Stored(book, "A1"));
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS1620" && d.Arguments.Contains(new KeyValuePair<string, string>("cell", "Sheet1!A1"))), "PS1620 for A1.");
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS1620" && d.Arguments.Contains(new KeyValuePair<string, string>("cell", "name Bad"))), "PS1620 for the name.");

        // A function outside the supported set keeps the cached value, is listed in the result and is reported with PS1610.
        Assert.AreEqual(Number(4), Stored(book, "A2"));
        Assert.Contains("INDIRECT", result.UnsupportedFunctions);
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS1610"), "PS1610.");

        // Circular references are reported with PS1611 and not thrown.
        Assert.IsGreaterThan(0, result.Cycles.Count);
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS1611"), "PS1611.");

        // Errors of the file are values: #GETTING_DATA kept and propagated, an unknown literal kept as it was, and the errors of evaluation.
        Assert.AreEqual(Error(CellError.GettingData), Stored(book, "A4"));
        Assert.AreEqual(Error(CellError.GettingData), Stored(book, "A6"));
        Assert.AreEqual(CellError.Value, Stored(book, "A5").Error);
        Assert.AreEqual("#BOGUS!", Stored(book, "A5").Text);
        Assert.AreEqual(Error(CellError.Name), Stored(book, "A7"));
        Assert.AreEqual(Error(CellError.Div0), Stored(book, "A9"));
        Assert.AreEqual(Error(CellError.Value), Stored(book, "A23"));
        Assert.AreEqual(Error(CellError.Num), Stored(book, "A24"));
    }

    [TestMethod]
    public void Exceptions_AuditOfTheFixtureWorkbooks_NoExceptionEscapesOtherThanTheCircularReferencePolicy()
    {
        (string Name, byte[] Bytes)[] fixtures =
        [
            ("default", WorkbookTestPackages.Package(worksheetBytes: HostileSheet(MainNamespace), definedNames: HostileNames)),
            ("strict", WorkbookTestPackages.Package(strict: true, worksheetBytes: HostileSheet(StrictNamespace))),
            ("xlsm-with-vba", WorkbookTestPackages.Package(WorkbookTestPackages.XlsmMain, withVba: true, worksheetBytes: HostileSheet(MainNamespace))),
            ("xltx-template", WorkbookTestPackages.Package(WorkbookTestPackages.XltxMain, worksheetBytes: HostileSheet(MainNamespace))),
            ("hidden-sheets", WorkbookTestPackages.Package(sheets: [new TestSheet("Visible"), new TestSheet("Hidden", State: "hidden"), new TestSheet("Very", State: "veryHidden")], worksheetBytes: HostileSheet(MainNamespace))),
            ("chart-sheet", WorkbookTestPackages.Package(sheets: [new TestSheet("Data"), new TestSheet("Chart1", Kind: "chartsheet")])),
            ("defined-names-scoped", WorkbookTestPackages.Package(
                sheets: [new TestSheet("One"), new TestSheet("Two")],
                definedNames: "<definedName name=\"Local\" localSheetId=\"1\">Two!$A$1</definedName><definedName name=\"Global\">One!$A$1+Local</definedName>",
                worksheetBytes: HostileSheet(MainNamespace))),
            ("iterate-on", WorkbookTestPackages.Package(calcPr: "iterate=\"1\" iterateCount=\"100\"", worksheetBytes: HostileSheet(MainNamespace))),
            ("date-1904", WorkbookTestPackages.Package(workbookAttributes: "date1904=\"1\"", worksheetBytes: HostileSheet(MainNamespace))),
            ("xlsb-binary", WorkbookTestPackages.BinaryWorkbook()),
            ("legacy-biff", WorkbookTestPackages.CompoundFileWith(("Workbook", [0x09, 0x08, 0x08, 0x00]), ("SummaryInformation", [1]))),
            ("ole-package-wrapper", WorkbookTestPackages.CompoundFileWith(("Package", WorkbookTestPackages.Package(worksheetBytes: HostileSheet(MainNamespace))), ("\u0001Ole", [1, 2, 3]))),
            ("empty-workbook", WorkbookTestPackages.PackageWithWorkbookXml("<workbook xmlns=\"" + MainNamespace + "\"/>")),
            ("damaged", [0x50, 0x4B, 0x03, 0x04, 0xFF, 0xFF, 0xFF, 0xFF]),
        ];

        int loadedCount = 0;
        foreach ((string name, byte[] bytes) in fixtures)
        {
            foreach (bool throwOnCycle in (bool[])[true, false])
            {
                var sink = new CollectingDiagnosticsSink();
                using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
                WorkbookReadResult read = WorkbookPackageReader.Read(new MemorySource(bytes), ChartWorkbookOptions.Default with { ThrowOnCircularReference = throwOnCycle }, scope);
                if (read.Workbook is not { } book)
                {
                    Assert.AreNotEqual(WorkbookReadStatus.Loaded, read.Status, name);
                    continue;
                }

                loadedCount++;
                AuditWorkbook(name, book, throwOnCycle);
            }
        }

        Assert.IsGreaterThan(10, loadedCount, "Most fixtures load.");
    }

    // Recalculates, reads, calculates and explains every cell of a workbook, in the ways a caller can; only the circular-reference policy may throw.
    private static void AuditWorkbook(string name, ChartWorkbook book, bool throwOnCycle)
    {
        try
        {
            _ = book.Recalculate(new RecalculationOptions { Full = true, Time = new FixedClock(new DateTimeOffset(2024, 1, 15, 6, 0, 0, TimeSpan.Zero)) });
        }
        catch (FormulaCircularReferenceException) when (throwOnCycle)
        {
            // The policy: thrown for a loaded workbook with a cycle, and then recalculated without throwing.
            _ = book.Recalculate(new RecalculationOptions { Full = true, ThrowOnCircularReference = false });
        }

        foreach (Worksheet sheet in book.Worksheets)
        {
            foreach (StoredCell stored in sheet.Store.GetOrdered().ToArray())
            {
                Cell cell = book.GetCell(sheet.Index, stored.Row, stored.Column);
                CellValue value = cell.Value;
                Assert.IsTrue(Enum.IsDefined(value.Kind), name);
                try
                {
                    _ = cell.Calculate();
                }
                catch (FormulaCircularReferenceException) when (throwOnCycle)
                {
                    // The policy.
                }

                _ = cell.Explain();
                _ = cell.Formula;
                _ = cell.FormulaR1C1;
            }
        }

        _ = book.Recalculate(new RecalculationOptions { ThrowOnCircularReference = false });
    }

    // ------------------------------------------------------------------ helpers

    // The inputs that the table of errors reads: A1 = 4, A2 = 9, A3 = "x".
    private static ChartWorkbook InputBook()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetValue(4d);
        book.GetCell("A2").SetValue(9d);
        book.GetCell("A3").SetValue("x");
        return book;
    }

    private const string HostileNames =
        "<definedName name=\"Bad\">SUM(</definedName>"
        + "<definedName name=\"Loop\">Loop+1</definedName>"
        + "<definedName name=\"Macro\" function=\"1\" vbProcedure=\"1\">Sheet1!$A$1</definedName>";

    private static byte[] HostilePackage(string ns)
    {
        return WorkbookTestPackages.Package(strict: ns == StrictNamespace, definedNames: HostileNames, worksheetBytes: HostileSheet(ns));
    }

    // A worksheet of everything that a loaded file can get wrong: text that does not parse, unsupported functions, cycles, kept and unknown errors,
    // names that do not parse or loop, a shared formula without its anchor, values that contradict their types, and results out of range.
    private static byte[] HostileSheet(string ns)
    {
        string[] cells =
        [
            "<c r=\"A1\"><f>SUM(</f><v>3</v></c>",
            "<c r=\"A2\"><f>INDIRECT(\"A1\")</f><v>4</v></c>",
            "<c r=\"A3\"><f>A3+1</f></c>",
            "<c r=\"A4\" t=\"e\"><v>#GETTING_DATA</v></c>",
            "<c r=\"A5\" t=\"e\"><v>#BOGUS!</v></c>",
            "<c r=\"A6\"><f>A4+1</f></c>",
            "<c r=\"A7\"><f>NoSuchName*2</f></c>",
            "<c r=\"A8\"><f>Sheet9!A1</f></c>",
            "<c r=\"A9\"><f>1/0</f></c>",
            "<c r=\"A10\"><f>SUM(A1:A9)</f></c>",
            "<c r=\"A11\"><f>FILTER(A1:A5,A1:A5&gt;100)</f></c>",
            "<c r=\"A12\"><f t=\"shared\" si=\"0\"/></c>",
            "<c r=\"A13\"><f t=\"array\" ref=\"A13:B14\">{1,2}+1</f></c>",
            "<c r=\"A15\" t=\"b\"><v>2</v></c>",
            "<c r=\"A16\" t=\"s\"><v>99</v></c>",
            "<c r=\"A17\"><f>Bad+1</f></c>",
            "<c r=\"A18\"><f>Loop*2</f></c>",
            "<c r=\"A19\"><f>Macro</f></c>",
            "<c r=\"A20\"><f>A21</f></c>",
            "<c r=\"A21\"><f>A20</f></c>",
            "<c r=\"A22\"><f>SUM(A:A)</f></c>",
            "<c r=\"A23\"><f>REPT(\"x\",40000)</f></c>",
            "<c r=\"A24\"><f>1E308*10</f></c>",
            "<c r=\"A25\"><f>_xlfn.CONCAT(A9,\"x\")</f></c>",
            "<c r=\"A26\"><f>LET(x,1,x+1)</f></c>",
            "<c r=\"A27\"><f>SUM(Sheet9!A1:A3)</f></c>",
        ];
        var text = new System.Text.StringBuilder();
        text.Append("<worksheet xmlns=\"").Append(ns).Append("\"><sheetData>");
        foreach (string cell in cells)
        {
            int start = cell.IndexOf("r=\"A", StringComparison.Ordinal) + 4;
            string row = cell[start..cell.IndexOf('"', start)];
            text.Append("<row r=\"").Append(row).Append("\">").Append(cell).Append("</row>");
        }

        text.Append("</sheetData></worksheet>");
        return WorkbookTestPackages.Utf8(text.ToString());
    }

    private static Loaded Load(byte[] bytes, CollectingDiagnosticsSink sink, ChartWorkbookOptions? options = null)
    {
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        WorkbookReadResult result = WorkbookPackageReader.Read(new MemorySource(bytes), options ?? ChartWorkbookOptions.Default, scope);
        Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
        return new Loaded(scope, result.Workbook!);
    }

    /// <summary>A workbook that was read in an operation scope, which stays open while the workbook is used.</summary>
    private sealed class Loaded(OperationScope scope, ChartWorkbook book) : IDisposable
    {
        public ChartWorkbook Book { get; } = book;

        public void Dispose()
        {
            scope.Dispose();
        }
    }

    /// <summary>A clock that fails the test when it is read.</summary>
    private sealed class FailingClock : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => throw new AssertFailedException("The time zone was read.");

        public override DateTimeOffset GetUtcNow()
        {
            throw new AssertFailedException("The clock was read.");
        }

        public override long GetTimestamp()
        {
            throw new AssertFailedException("The timestamp was read.");
        }
    }

    /// <summary>A UTC clock that always gives the same instant.</summary>
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }

    /// <summary>A blob source over bytes, which the workbook reopens when it loads a worksheet.</summary>
    private sealed class MemorySource(byte[] bytes) : IBlobSource
    {
        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(bytes, writable: false);
        }
    }
}
