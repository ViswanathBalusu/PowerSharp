// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Testing;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheet.Formulas;

/// <summary>
/// Tests of the defined-name resolution (T16.20.04, spec 16 FR-CHM-302, sections 6.11 and 6.11.10): sheet scope before workbook scope with
/// <c>Sheet1!Name</c> and <c>[0]!Name</c>, names that hold references, constants and formulas, relative references as offsets from <c>A1</c> applied
/// to the formula cell (two cells using one name, mixed markers, whole columns and rows, the wrap at the edge of the grid), undefined names,
/// macro names read from a file, names that do not parse, and cycles through names. The expected rectangles are worked out by hand from the spec:
/// a relative <c>B2</c> is one row and one column from <c>A1</c>, so in <c>C5</c> it is <c>D6</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-302")]
public sealed class DefinedNameTests
{
    private static ChartWorkbook NewBook(params string[] sheets)
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default);
        foreach (string name in sheets.Length == 0 ? ["Sheet1"] : sheets)
        {
            book.AddWorksheet(name);
        }

        return book;
    }

    private static ReferenceValue Resolve(ChartWorkbook book, string text, string sheet = "Sheet1", string cell = "A1", Action<IReadOnlyList<DefinedName>>? onCycle = null, DiagnosticsReporter? diagnostics = null)
    {
        Cell at = book.GetCell(sheet + "!" + cell);
        var names = new DefinedNameResolver(book, at.Worksheet, at.Row, at.Column, diagnostics, onCycle);
        FormulaExpression tree = FormulaParser.Parse(text, FormulaParseContext.DefinedName, ChartWorkbookOptions.Default);
        Assert.IsTrue(names.CreateReferenceResolver().TryResolve(tree, out ReferenceValue? value), text);
        return value;
    }

    private static string ColumnLetters(int column)
    {
        var letters = new StringBuilder();
        for (int value = column + 1; value > 0; value = (value - 1) / 26)
        {
            letters.Insert(0, (char)('A' + ((value - 1) % 26)));
        }

        return letters.ToString();
    }

    private static string CellText(int row, int column)
    {
        return ColumnLetters(column) + (row + 1).ToString(CultureInfo.InvariantCulture);
    }

    // "Sheet1!B2:C3", or "Sheet1!B2" for one cell.
    private static string Describe(ReferenceBlock block)
    {
        string first = CellText(block.FirstRow, block.FirstColumn);
        return block.Sheet.Name + "!" + (block.CellCount == 1 ? first : first + ":" + CellText(block.LastRow, block.LastColumn));
    }

    private static string Blocks(ReferenceValue value)
    {
        Assert.AreEqual(ReferenceValueKind.Blocks, value.Kind, value.Kind == ReferenceValueKind.Error ? value.Error.ToString() : null);
        return string.Join(" ", value.Blocks.Select(Describe));
    }

    private static void AssertError(CellError expected, ReferenceValue value)
    {
        Assert.AreEqual(ReferenceValueKind.Error, value.Kind);
        Assert.AreEqual(expected, value.Error);
    }

    private static DefinedNameDefinition Find(ChartWorkbook book, string name, string sheet = "Sheet1", string cell = "A1")
    {
        Cell at = book.GetCell(sheet + "!" + cell);
        var names = new DefinedNameResolver(book, at.Worksheet, at.Row, at.Column);
        var expression = (FormulaNameExpression)FormulaParser.Parse(name, FormulaParseContext.DefinedName, ChartWorkbookOptions.Default);
        DefinedNameDefinition? definition = names.Find(expression, names.CreateReferenceResolver(), out _);
        Assert.IsNotNull(definition, name);
        return definition;
    }

    // ------------------------------------------------------------------ scope

    [TestMethod]
    public void Scope_SheetNameBeatsWorkbookName_FromTheWorksheetOfTheFormula()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");
        book.AddDefinedName("Sales", "Sheet1!$A$1:$A$3");
        book.AddDefinedName("Sales", "Sheet2!$B$1", localSheetIndex: 1);

        Assert.AreEqual("Sheet1!A1:A3", Blocks(Resolve(book, "Sales", "Sheet1")));
        Assert.AreEqual("Sheet2!B1", Blocks(Resolve(book, "Sales", "Sheet2")));
        Assert.AreEqual("Sheet2!B1", Blocks(Resolve(book, "sALES", "Sheet2")), "Names compare without regard to case.");
    }

    [TestMethod]
    public void Scope_WorkbookQualifiedAndSheetQualifiedNames_PickTheirScope()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");
        book.AddDefinedName("Sales", "Sheet1!$A$1:$A$3");
        book.AddDefinedName("Sales", "Sheet2!$B$1", localSheetIndex: 1);
        book.AddDefinedName("OnlyGlobal", "Sheet1!$C$1");

        Assert.AreEqual("Sheet1!A1:A3", Blocks(Resolve(book, "[0]!Sales", "Sheet2")));
        Assert.AreEqual("Sheet2!B1", Blocks(Resolve(book, "Sheet2!Sales", "Sheet1")));
        Assert.AreEqual("Sheet1!A1:A3", Blocks(Resolve(book, "Sheet1!Sales", "Sheet2")), "Sheet1 has no name of its own, so the workbook name applies.");
        Assert.AreEqual("Sheet1!C1", Blocks(Resolve(book, "Sheet2!OnlyGlobal", "Sheet1")));
        AssertError(CellError.Ref, Resolve(book, "Nowhere!Sales"));
        AssertError(CellError.Name, Resolve(book, "[0]!Nothing"));
    }

    [TestMethod]
    public void Scope_ChartReferenceForms_ResolveUnqualifiedSheetQualifiedAndWorkbookQualifiedNames()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");
        book.AddDefinedName("Sales", "Sheet1!$B$2:$B$4");
        book.AddDefinedName("Sales", "Sheet2!$C$1:$C$2", localSheetIndex: 1);
        var names = new DefinedNameResolver(book);
        ReferenceResolver resolver = names.CreateReferenceResolver();

        Assert.IsTrue(resolver.TryResolveChartReference("Sales", out ReferenceValue? plain));
        Assert.AreEqual("Sheet1!B2:B4", Blocks(plain));
        Assert.IsTrue(resolver.TryResolveChartReference("Sheet2!Sales", out ReferenceValue? local));
        Assert.AreEqual("Sheet2!C1:C2", Blocks(local));
        Assert.IsTrue(resolver.TryResolveChartReference("[0]!Sales", out ReferenceValue? workbook));
        Assert.AreEqual("Sheet1!B2:B4", Blocks(workbook));
        Assert.AreEqual("Sheet1!B2,Sheet1!B3,Sheet1!B4", string.Join(",", workbook.EnumerateCells(clipToUsedRange: true).Select(cell => cell.Sheet.Name + "!" + CellText(cell.Row, cell.Column))));
    }

    [TestMethod]
    public void Scope_UnqualifiedReferenceInsideAName_AddressesTheScopeSheetOrTheSheetOfTheFormula()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");
        book.AddDefinedName("Here", "$B$2");
        book.AddDefinedName("Local", "$C$3", localSheetIndex: 1);

        Assert.AreEqual("Sheet1!B2", Blocks(Resolve(book, "Here", "Sheet1")));
        Assert.AreEqual("Sheet2!B2", Blocks(Resolve(book, "Here", "Sheet2")));
        Assert.AreEqual("Sheet2!C3", Blocks(Resolve(book, "Local", "Sheet2")));
        AssertError(CellError.Name, Resolve(book, "Local", "Sheet1"));
    }

    // ------------------------------------------------------------------ relative references

    [TestMethod]
    public void RelativeName_UsedInTwoCells_MeansTwoCells()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Diagonal", "Sheet1!B2");

        // B2 is one row and one column from A1.
        Assert.AreEqual("Sheet1!D6", Blocks(Resolve(book, "Diagonal", cell: "C5")));
        Assert.AreEqual("Sheet1!F11", Blocks(Resolve(book, "Diagonal", cell: "E10")));
        Assert.AreEqual("Sheet1!B2", Blocks(Resolve(book, "Diagonal", cell: "A1")));
    }

    [TestMethod]
    public void RelativeName_AbsoluteMarkersAndMixedRanges_MoveOnlyTheRelativeCoordinates()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Fixed", "Sheet1!$B$2");
        book.AddDefinedName("Mixed", "Sheet1!$B2:C$3");
        book.AddDefinedName("Column", "Sheet1!B:B");
        book.AddDefinedName("Rows", "Sheet1!2:3");
        book.AddDefinedName("FixedColumn", "Sheet1!$B:$C");

        Assert.AreEqual("Sheet1!B2", Blocks(Resolve(book, "Fixed", cell: "C5")));

        // $B2 gives column B and row 2 + 4 = 6; C$3 gives column C + 2 = E and row 3: columns B to E, rows 3 to 6.
        Assert.AreEqual("Sheet1!B3:E6", Blocks(Resolve(book, "Mixed", cell: "C5")));
        Assert.AreEqual("Sheet1!D1:D1048576", Blocks(Resolve(book, "Column", cell: "C5")));
        Assert.AreEqual("Sheet1!A6:XFD7", Blocks(Resolve(book, "Rows", cell: "C5")));
        Assert.AreEqual("Sheet1!B1:C1048576", Blocks(Resolve(book, "FixedColumn", cell: "C5")));
    }

    [TestMethod]
    public void RelativeName_ReferenceAboveAndLeftOfTheCell_WrapsAroundTheGridAsStoredByExcel()
    {
        ChartWorkbook book = NewBook();

        // Sheet1!XFD1048576 is one row and one column back from A1, which in C5 is B4.
        book.AddDefinedName("UpLeft", "Sheet1!XFD1048576");

        Assert.AreEqual("Sheet1!B4", Blocks(Resolve(book, "UpLeft", cell: "C5")));
        Assert.AreEqual("Sheet1!XFD1048576", Blocks(Resolve(book, "UpLeft", cell: "A1")));
    }

    [TestMethod]
    public void RelativeName_InAChartReference_HasNoFormulaCellAndMovesNothing()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Diagonal", "Sheet1!B2");

        Assert.IsTrue(new DefinedNameResolver(book).CreateReferenceResolver().TryResolveChartReference("Sheet1!Diagonal", out ReferenceValue? value));

        Assert.AreEqual("Sheet1!B2", Blocks(value));
    }

    [TestMethod]
    public void NameThatPointsToAnotherName_IsRelativeToTheFormulaCellOnce()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Inner", "Sheet1!B2");
        book.AddDefinedName("Outer", "Inner");

        // The offset of Inner is applied once, to the cell, and not again for the name that refers to it.
        Assert.AreEqual("Sheet1!D6", Blocks(Resolve(book, "Outer", cell: "C5")));
    }

    // ------------------------------------------------------------------ constants and formulas

    [TestMethod]
    public void Constants_AreFoundWithTheirKindAndTheirTree_AndAreNotReferences()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Rate", "0.25");
        book.AddDefinedName("Greeting", "\"hi\"");
        book.AddDefinedName("Neg", "-1");
        book.AddDefinedName("Pct", "50%");
        book.AddDefinedName("Grid", "{1,2;3,4}");
        book.AddDefinedName("Flag", "TRUE");
        book.AddDefinedName("Missing", "#N/A");

        foreach ((string name, string tree) in new[] { ("Rate", "0.25"), ("Greeting", "\"hi\""), ("Neg", "(neg 1)"), ("Pct", "(% 50)"), ("Grid", "{1,2;3,4}"), ("Flag", "TRUE"), ("Missing", "#N/A") })
        {
            DefinedNameDefinition definition = Find(book, name);
            Assert.AreEqual(DefinedNameKind.Constant, definition.Kind, name);
            Assert.IsNotNull(definition.Expression, name);
            if (name != "Grid")
            {
                Assert.AreEqual(tree, definition.Expression.ToString(), name);
            }

            AssertError(CellError.Value, Resolve(book, name));
        }
    }

    [TestMethod]
    public void Formulas_AreFoundWithTheirKind_AndTheirReferencesAreReadRelativeToTheFormulaCell()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Total", "SUM(Sheet1!A1:A3)");
        book.AddDefinedName("Plus", "Sheet1!A1+1");

        DefinedNameDefinition total = Find(book, "Total", cell: "C5");
        Assert.AreEqual(DefinedNameKind.Formula, total.Kind);
        Assert.AreEqual(DefinedNameKind.Formula, Find(book, "Plus").Kind);
        AssertError(CellError.Value, Resolve(book, "Total"));

        // A1:A3 is the rectangle of offsets 0 to 2 rows from A1: in C5 the evaluation reads C5:C7, through the resolver of the definition.
        var call = (FormulaFunctionCallExpression)total.Expression!;
        Assert.IsTrue(total.Resolver.TryResolve(call.Arguments[0], out ReferenceValue? argument));
        Assert.AreEqual("Sheet1!C5:C7", Blocks(argument));
    }

    [TestMethod]
    public void Aliases_HaveTheKindOfTheNameAtTheEndOfTheChain()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Rate", "0.25");
        book.AddDefinedName("Sales", "Sheet1!$A$1");
        book.AddDefinedName("Total", "SUM(Sheet1!A1:A3)");
        book.AddDefinedName("AliasOfRate", "Rate");
        book.AddDefinedName("ChainToRate", "(AliasOfRate)");
        book.AddDefinedName("AliasOfSales", "Sales");
        book.AddDefinedName("AliasOfTotal", "Total");
        book.AddDefinedName("AliasOfNothing", "Nothing");

        Assert.AreEqual(DefinedNameKind.Constant, Find(book, "AliasOfRate").Kind);
        Assert.AreEqual(DefinedNameKind.Constant, Find(book, "ChainToRate").Kind);
        Assert.AreEqual(DefinedNameKind.Reference, Find(book, "AliasOfSales").Kind);
        Assert.AreEqual(DefinedNameKind.Formula, Find(book, "AliasOfTotal").Kind);
        Assert.AreEqual(DefinedNameKind.Reference, Find(book, "AliasOfNothing").Kind);
        Assert.AreEqual("Sheet1!A1", Blocks(Resolve(book, "AliasOfSales")));
        AssertError(CellError.Value, Resolve(book, "ChainToRate"));
        AssertError(CellError.Name, Resolve(book, "AliasOfNothing"));
    }

    [TestMethod]
    public void ReferenceNames_AreUnionsRangesAndIntersectionsOfReferences()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Two", "(Sheet1!$B$2,Sheet1!$B$4:$B$6)");
        book.AddDefinedName("Both", "Sheet1!$A$1:$C$3 Sheet1!$B$2:$D$4");

        Assert.AreEqual(DefinedNameKind.Reference, Find(book, "Two").Kind);
        Assert.AreEqual("Sheet1!B2 Sheet1!B4:B6", Blocks(Resolve(book, "Two")));
        Assert.AreEqual("Sheet1!B2:C3", Blocks(Resolve(book, "Both")));
    }

    // ------------------------------------------------------------------ undefined, macro and unparsable names

    [TestMethod]
    public void UndefinedName_GivesNameError()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Known", "Sheet1!$A$1");

        AssertError(CellError.Name, Resolve(book, "Unknown"));
        AssertError(CellError.Name, Resolve(book, "Sheet1!Unknown"));

        var names = new DefinedNameResolver(book);
        var unknown = (FormulaNameExpression)FormulaParser.Parse("Unknown", FormulaParseContext.DefinedName, ChartWorkbookOptions.Default);
        Assert.IsNull(names.Resolve(unknown, names.CreateReferenceResolver()));
        Assert.IsNull(names.Find(unknown, names.CreateReferenceResolver(), out CellError error));
        Assert.AreEqual(CellError.Name, error);
    }

    [TestMethod]
    public void MacroName_IsUnsupported_GivesNameErrorAndPS1610OncePerName()
    {
        ChartWorkbook book = NewBook();
        book.AppendDefinedName(new DefinedName("RunIt", "Sheet1!$A$1", null, false) { IsMacro = true });
        book.AddDefinedName("Plain", "Sheet1!$A$1");
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        AssertError(CellError.Name, Resolve(book, "RunIt", diagnostics: reporter));
        AssertError(CellError.Name, Resolve(book, "runit", diagnostics: reporter));
        Assert.AreEqual("Sheet1!A1", Blocks(Resolve(book, "Plain", diagnostics: reporter)));

        Assert.AreEqual(DefinedNameKind.Unsupported, Find(book, "RunIt").Kind);
        Assert.IsNull(Find(book, "RunIt").Expression);
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS1610", diagnostic.Code.Value);
        Assert.Contains(new KeyValuePair<string, string>("function", "RunIt"), diagnostic.Arguments);
    }

    [TestMethod]
    public void NameThatDoesNotParse_IsUnsupportedAndReportedWithPS1620()
    {
        ChartWorkbook book = NewBook();
        book.AppendDefinedName(new DefinedName("Broken", "SUM(1,", null, false));
        var sink = new CollectingDiagnosticsSink();

        AssertError(CellError.Name, Resolve(book, "Broken", diagnostics: new DiagnosticsReporter(sink)));

        Assert.AreEqual(DefinedNameKind.Unsupported, Find(book, "Broken").Kind);
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS1620", diagnostic.Code.Value);
        Assert.Contains(new KeyValuePair<string, string>("position", "3"), diagnostic.Arguments);
    }

    [TestMethod]
    public void Reader_MarksNamesWithFunctionOrXlmAsMacroNames()
    {
        byte[] package = WorkbookTestPackages.Package(
            definedNames:
                "<definedName name=\"FromFunction\" function=\"1\">Sheet1!$A$1</definedName>"
                + "<definedName name=\"FromXlm\" xlm=\"true\">Sheet1!$A$1</definedName>"
                + "<definedName name=\"Both\" function=\"1\" xlm=\"1\">Sheet1!$A$1</definedName>"
                + "<definedName name=\"Off\" function=\"0\" xlm=\"false\">Sheet1!$A$1</definedName>"
                + "<definedName name=\"Ordinary\" vbProcedure=\"1\">Sheet1!$A$1</definedName>");
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));

        ChartWorkbook book = WorkbookPackageReader.Read(new MemorySource(package), ChartWorkbookOptions.Default, scope).Workbook!;

        Assert.AreEqual("True,True,True,False,False", string.Join(",", book.DefinedNames.Select(static name => name.IsMacro)));
        AssertError(CellError.Name, Resolve(book, "FromFunction"));
        AssertError(CellError.Name, Resolve(book, "FromXlm"));
        Assert.AreEqual("Sheet1!A1", Blocks(Resolve(book, "Off")));
        Assert.IsEmpty(sink.Diagnostics);
    }

    // ------------------------------------------------------------------ cycles

    [TestMethod]
    public void TwoNamesThatReachEachOther_AreHandedToTheCycleCallbackAndEndWithRefError()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("A", "B");
        book.AddDefinedName("B", "A");
        var cycles = new List<string[]>();

        ReferenceValue value = Resolve(book, "A", onCycle: chain => cycles.Add([.. chain.Select(static name => name.Name)]));

        AssertError(CellError.Ref, value);
        Assert.HasCount(1, cycles);
        Assert.AreEqual("A>B", string.Join(">", cycles[0]));
    }

    [TestMethod]
    public void NameThatReachesItself_AndALongerChain_AreCycles()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Self", "Self");
        book.AddDefinedName("One", "Two");
        book.AddDefinedName("Two", "Three");
        book.AddDefinedName("Three", "(Two)");
        var cycles = new List<string[]>();

        AssertError(CellError.Ref, Resolve(book, "Self", onCycle: chain => cycles.Add([.. chain.Select(static name => name.Name)])));
        AssertError(CellError.Ref, Resolve(book, "One", onCycle: chain => cycles.Add([.. chain.Select(static name => name.Name)])));

        Assert.HasCount(2, cycles);
        Assert.AreEqual("Self", string.Join(">", cycles[0]));

        // One leads into the cycle of Two and Three, which is the part that is reported.
        Assert.AreEqual("Two>Three", string.Join(">", cycles[1]));
    }

    [TestMethod]
    public void NamesThatDoNotReachThemselves_AreNotCyclesEvenWhenUsedTwice()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Leaf", "Sheet1!$A$1");
        book.AddDefinedName("Left", "Leaf");
        book.AddDefinedName("Right", "Leaf");
        book.AddDefinedName("Top", "(Left,Right)");
        int cycles = 0;

        ReferenceValue value = Resolve(book, "Top", onCycle: _ => cycles++);

        Assert.AreEqual("Sheet1!A1 Sheet1!A1", Blocks(value));
        Assert.AreEqual(0, cycles);
    }

    [TestMethod]
    public void TryEnter_RefusesANameThatIsBeingResolvedAndLeaveReleasesIt()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Total", "SUM(Sheet1!A1:A3)");
        book.AddDefinedName("Other", "SUM(Total)");
        var chains = new List<string>();
        var names = new DefinedNameResolver(book, onCycle: chain => chains.Add(string.Join(">", chain.Select(static name => name.Name))));
        ReferenceResolver resolver = names.CreateReferenceResolver();
        DefinedNameDefinition total = names.Find(Name("Total"), resolver, out _)!;
        DefinedNameDefinition other = names.Find(Name("Other"), resolver, out _)!;

        Assert.IsTrue(names.TryEnter(total));
        Assert.IsTrue(names.TryEnter(other));
        Assert.IsFalse(names.TryEnter(total));
        names.Leave(other);
        names.Leave(total);
        Assert.IsTrue(names.TryEnter(total));

        Assert.HasCount(1, chains);
        Assert.AreEqual("Total>Other", chains[0]);
    }

    // ------------------------------------------------------------------ evaluation in the context of the formula cell

    private static CellValue Evaluate(ChartWorkbook book, string name, string cell = "A1")
    {
        Cell at = book.GetCell(cell);
        var names = new DefinedNameResolver(book, at.Worksheet, at.Row, at.Column);
        ReferenceResolver resolver = names.CreateReferenceResolver();
        FormulaValue value = names.EvaluateName(Name(name), resolver);
        return new FormulaEvaluator(resolver, (at.Row, at.Column)).ToScalar(value);
    }

    [TestMethod]
    public void EvaluateName_ConstantsAndFormulas_AreEvaluatedRelativeToTheFormulaCell()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Rate", "0.25");
        book.AddDefinedName("Greeting", "\"hi\"");
        book.AddDefinedName("Doubled", "2*6");

        // XFD1 is one column back from A1: the cell to the left of the formula cell.
        book.AddDefinedName("LeftPlusOne", "Sheet1!XFD1+1");
        book.GetCell("C3").SetValue(41d);
        book.GetCell("E10").SetValue(7d);

        Assert.AreEqual(0.25d, Evaluate(book, "Rate").Number);
        Assert.AreEqual("hi", Evaluate(book, "Greeting").Text);
        Assert.AreEqual(12d, Evaluate(book, "Doubled").Number);
        Assert.AreEqual(42d, Evaluate(book, "LeftPlusOne", "D3").Number);
        Assert.AreEqual(8d, Evaluate(book, "LeftPlusOne", "F10").Number);
    }

    [TestMethod]
    public void EvaluateName_ReferencesUndefinedMacroAndCycles_GiveTheirValues()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Sales", "Sheet1!$A$1:$A$2");
        book.AddDefinedName("A", "B");
        book.AddDefinedName("B", "A");
        book.AppendDefinedName(new DefinedName("RunIt", "1", null, false) { IsMacro = true });
        Cell at = book.GetCell("C5");
        var names = new DefinedNameResolver(book, at.Worksheet, at.Row, at.Column);
        ReferenceResolver resolver = names.CreateReferenceResolver();

        FormulaValue sales = names.EvaluateName(Name("Sales"), resolver);

        Assert.AreEqual(FormulaValueKind.Reference, sales.Kind);
        Assert.AreEqual("Sheet1!A1:A2", Blocks(sales.Reference!));
        Assert.AreEqual(CellError.Name, names.EvaluateName(Name("Unknown"), resolver).Error);
        Assert.AreEqual(CellError.Name, names.EvaluateName(Name("RunIt"), resolver).Error);
        Assert.AreEqual(CellError.Ref, names.EvaluateName(Name("Nowhere!Sales"), resolver).Error);
        Assert.AreEqual(CellError.Ref, names.EvaluateName(Name("A"), resolver).Error);
        Assert.ThrowsExactly<ArgumentNullException>(() => names.EvaluateName(null!, resolver));
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        ChartWorkbook book = NewBook();
        var names = new DefinedNameResolver(book);

        Assert.ThrowsExactly<ArgumentNullException>(() => new DefinedNameResolver(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DefinedNameResolver(book, null, row: 1_048_576));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DefinedNameResolver(book, null, column: 16_384));
        Assert.ThrowsExactly<ArgumentNullException>(() => names.Find(null!, names.CreateReferenceResolver(), out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => names.Find(Name("X"), null!, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => names.TryEnter(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => names.Leave(null!));
    }

    private static FormulaNameExpression Name(string text)
    {
        return (FormulaNameExpression)FormulaParser.Parse(text, FormulaParseContext.DefinedName, ChartWorkbookOptions.Default);
    }

    private sealed class MemorySource(byte[] bytes) : IBlobSource
    {
        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(bytes, writable: false);
        }
    }
}
