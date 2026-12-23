// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Calculation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Calculation;

/// <summary>
/// Tests of the dependency graph of the formula engine (T16.22.01, spec 16 FR-CHM-320, section 6.12.2): precedents found statically in the syntax
/// tree (cells, ranges, whole columns and rows, 3-D references, names through their nodes, structured references, spill references, the reference
/// arguments of reference-returning expressions), the hash map and interval index behind the dependants of a cell, edge updates after formula,
/// name, table, structural and spill edits, and the cost of a whole-column reference. Expected precedents are worked out by hand from the formulas;
/// a relative reference in a name is an offset from <c>A1</c>, so <c>Sheet1!B1</c> used in <c>C5</c> is <c>D5</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-320")]
public sealed class DependencyGraphTests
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

    private static void Formula(ChartWorkbook book, string cell, string formula)
    {
        book.GetCell(cell).SetFormula(formula);
    }

    private static string Letters(int column)
    {
        var letters = new StringBuilder();
        for (int value = column + 1; value > 0; value = (value - 1) / 26)
        {
            letters.Insert(0, (char)('A' + ((value - 1) % 26)));
        }

        return letters.ToString();
    }

    private static string CellText(Worksheet sheet, int row, int column)
    {
        return sheet.Name + "!" + Letters(column) + (row + 1).ToString(CultureInfo.InvariantCulture);
    }

    private static string RangeText(SheetRange range)
    {
        GridRange area = range.Range;
        return CellText(range.Sheet, area.FirstRow, area.FirstColumn) + ":" + Letters(area.LastColumn) + (area.LastRow + 1).ToString(CultureInfo.InvariantCulture);
    }

    private static string Nodes(IEnumerable<DependencyNode> nodes)
    {
        return string.Join(" ", nodes.Select(node => node.ToString()));
    }

    private static DependencyNode Node(DependencyGraph graph, ChartWorkbook book, string cell)
    {
        Cell at = book.GetCell(cell);
        Assert.IsTrue(graph.TryGetCellNode(at.Worksheet, at.Row, at.Column, out DependencyNode? node), cell);
        return node;
    }

    private static DependencyNode NameNode(DependencyGraph graph, ChartWorkbook book, string name)
    {
        DefinedName defined = book.DefinedNames.Single(candidate => candidate.Name == name);
        Assert.IsTrue(graph.TryGetNameNode(defined, out DependencyNode? node), name);
        return node;
    }

    private static string Cells(DependencyNode node)
    {
        return string.Join(" ", node.PrecedentCells.Select(cell => CellText(cell.Sheet, cell.Row, cell.Column)));
    }

    private static string Ranges(DependencyNode node)
    {
        return string.Join(" ", node.PrecedentRanges.Select(RangeText));
    }

    private static string Dependants(DependencyGraph graph, ChartWorkbook book, string cell)
    {
        Cell at = book.GetCell(cell);
        return Nodes(graph.GetCellDependants(at.Worksheet, at.Row, at.Column));
    }

    // ------------------------------------------------------------------ whole columns and rows

    [TestMethod]
    public void WholeColumn_CellInsideTheColumn_FindsTheFormulaAsDependant()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "Sheet1!B1", "SUM(A:A)");
        Formula(book, "Sheet1!C1", "A5*2");
        Formula(book, "Sheet1!D1", "1+1");
        var graph = new DependencyGraph(book);

        Assert.AreEqual("Sheet1!B1", Dependants(graph, book, "Sheet1!A1000"));
        Assert.AreEqual("Sheet1!B1", Dependants(graph, book, "Sheet1!A1048576"), "The last row of the grid is in the column.");
        Assert.AreEqual("Sheet1!B1 Sheet1!C1", Dependants(graph, book, "Sheet1!A5"));
        Assert.AreEqual(string.Empty, Dependants(graph, book, "Sheet1!B5"));
        Assert.AreEqual("Sheet1!A1:A1048576", Ranges(Node(graph, book, "Sheet1!B1")));
    }

    [TestMethod]
    public void WholeColumn_OneMillionRows_CostOneIndexEntry()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "Sheet1!B1", "SUM(A:A)");
        Formula(book, "Sheet1!C1", "SUM($2:$2)");
        var graph = new DependencyGraph(book);

        long before = GC.GetAllocatedBytesForCurrentThread();
        graph.EnsureBuilt();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(2, graph.RangeEntryCount, "One entry for A:A and one for 2:2, not one per cell.");
        Assert.AreEqual(0, graph.SingleCellEntryCount);

        // 1,048,576 cells of 8 bytes each would be 8 MiB; the graph of two formulas stays far below one.
        Assert.IsTrue(allocated < 1_048_576, "Allocated " + allocated.ToString(CultureInfo.InvariantCulture) + " bytes.");
        Assert.AreEqual("Sheet1!C1", Dependants(graph, book, "Sheet1!XFD2"));
        Assert.AreEqual("Sheet1!B1 Sheet1!C1", Dependants(graph, book, "Sheet1!A2"));
    }

    // ------------------------------------------------------------------ edges and edits

    [TestMethod]
    public void FormulaEdit_ReplacesTheOldEdgesWithTheNewOnes()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "Sheet1!B1", "A1+A2");
        Formula(book, "Sheet1!B2", "SUM(A1:A3)");
        var graph = new DependencyGraph(book);
        Assert.AreEqual("Sheet1!B1 Sheet1!B2", Dependants(graph, book, "Sheet1!A1"));
        int id = Node(graph, book, "Sheet1!B1").Id;

        Formula(book, "Sheet1!B1", "A3*2");
        Assert.AreEqual("Sheet1!B2", Dependants(graph, book, "Sheet1!A1"));
        Assert.AreEqual("Sheet1!B1 Sheet1!B2", Dependants(graph, book, "Sheet1!A3"));
        Assert.AreEqual(id, Node(graph, book, "Sheet1!B1").Id, "A cell keeps the number of its node across a formula edit.");

        Formula(book, "Sheet1!B2", "SUM(C1:C9)");
        Assert.AreEqual("Sheet1!B1", Dependants(graph, book, "Sheet1!A3"));
        Assert.AreEqual("Sheet1!B2", Dependants(graph, book, "Sheet1!C4"));
        Assert.AreEqual(1, graph.RangeEntryCount, "The old range A1:A3 left the interval index.");

        book.GetCell("Sheet1!B1").SetValue(5d);
        Assert.IsFalse(graph.TryGetCellNode(book.Worksheets[0], 0, 1, out _), "A value replaces the formula and its node.");
        Assert.AreEqual(string.Empty, Dependants(graph, book, "Sheet1!A3"));
        Assert.AreEqual(0, graph.SingleCellEntryCount);
    }

    [TestMethod]
    public void Precedents_AreTheFormulaNodesInsideTheRangesInSheetRowColumnOrder()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");
        Formula(book, "Sheet1!A3", "1");
        Formula(book, "Sheet1!A1", "2");
        Formula(book, "Sheet1!A20", "3");
        Formula(book, "Sheet2!A1", "4");
        Formula(book, "Sheet1!C1", "SUM(A1:A10)+Sheet2!A1+B7");
        var graph = new DependencyGraph(book);

        DependencyNode c1 = Node(graph, book, "Sheet1!C1");
        Assert.AreEqual("Sheet1!A1 Sheet1!A3 Sheet2!A1", Nodes(graph.GetPrecedents(c1)), "A20 lies outside A1:A10 and B7 holds no formula.");
        Assert.AreEqual("Sheet1!B7 Sheet2!A1", Cells(c1));
        Assert.AreEqual("Sheet1!A1:A10", Ranges(c1));
        Assert.AreEqual("Sheet1!C1", Nodes(graph.GetDependants(Node(graph, book, "Sheet1!A3"))));
        Assert.AreEqual("Sheet1!A1 Sheet1!C1 Sheet1!A3 Sheet1!A20 Sheet2!A1", Nodes(graph.GetNodes()), "Row before column.");
    }

    [TestMethod]
    public void Nodes_FollowEveryEdit()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");
        Formula(book, "Sheet1!A2", "1");
        var graph = new DependencyGraph(book);
        Assert.AreEqual("Sheet1!A2", Nodes(graph.GetNodes()));
        Assert.AreSame(graph.GetNodes(), graph.GetNodes(), "Nothing changed, so nothing is sorted again.");

        Formula(book, "Sheet1!A1", "A2");
        Assert.AreEqual("Sheet1!A1 Sheet1!A2", Nodes(graph.GetNodes()));
        Formula(book, "Sheet1!A2", "2");
        Assert.AreEqual("2", Node(graph, book, "Sheet1!A2").FormulaText);
        Assert.AreSame(Node(graph, book, "Sheet1!A2"), graph.GetNodes()[1], "The node of the new formula, not that of the old one.");
        _ = book.AddDefinedName("Rate", "Sheet1!$A$1");
        Assert.AreEqual("Sheet1!A1 Sheet1!A2 Rate", Nodes(graph.GetNodes()));
        book.GetCell("Sheet1!A2").SetValue(3d);
        Assert.AreEqual("Sheet1!A1 Rate", Nodes(graph.GetNodes()));
        _ = book.AddWorksheet("Sheet3");
        Formula(book, "Sheet3!A1", "1");
        Assert.AreEqual("Sheet1!A1 Sheet3!A1 Rate", Nodes(graph.GetNodes()));
    }

    [TestMethod]
    public void SelfReference_IsAPrecedentOfItself()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "Sheet1!A1", "A1+1");
        Formula(book, "Sheet1!B1", "SUM(A1:B2)");
        var graph = new DependencyGraph(book);

        Assert.AreEqual("Sheet1!A1", Nodes(graph.GetPrecedents(Node(graph, book, "Sheet1!A1"))));
        Assert.AreEqual("Sheet1!A1 Sheet1!B1", Nodes(graph.GetPrecedents(Node(graph, book, "Sheet1!B1"))));
    }

    [TestMethod]
    public void ThreeDimensionalReference_IsOneAreaPerWorksheet()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2", "Sheet3", "Sheet4");
        Formula(book, "Sheet4!A1", "SUM(Sheet1:Sheet3!B2)+SUM(Sheet2:Sheet3!A1:B2)");
        var graph = new DependencyGraph(book);

        DependencyNode node = Node(graph, book, "Sheet4!A1");
        Assert.AreEqual("Sheet1!B2 Sheet2!B2 Sheet3!B2", Cells(node));
        Assert.AreEqual("Sheet2!A1:B2 Sheet3!A1:B2", Ranges(node));
        Assert.AreEqual("Sheet4!A1", Dependants(graph, book, "Sheet3!A2"));
        Assert.AreEqual(string.Empty, Dependants(graph, book, "Sheet1!A2"));
    }

    // ------------------------------------------------------------------ names

    [TestMethod]
    public void Name_IsANodeBetweenTheFormulaAndTheCells()
    {
        ChartWorkbook book = NewBook();
        book.AddDefinedName("Rate", "Sheet1!$A$1");
        Formula(book, "Sheet1!B1", "Rate*2");
        Formula(book, "Sheet1!A1", "Rate+1");
        var graph = new DependencyGraph(book);

        DependencyNode rate = NameNode(graph, book, "Rate");
        DependencyNode a1 = Node(graph, book, "Sheet1!A1");
        Assert.AreEqual("Sheet1!A1", Cells(rate));
        Assert.AreEqual(string.Empty, Cells(Node(graph, book, "Sheet1!B1")), "The cell reaches A1 through the name's node only.");
        Assert.AreEqual("Rate", string.Join(" ", Node(graph, book, "Sheet1!B1").PrecedentNames.Select(name => name.Name)));
        Assert.AreEqual("Rate", Dependants(graph, book, "Sheet1!A1"));
        Assert.AreEqual("Sheet1!A1 Sheet1!B1", Nodes(graph.GetDependants(rate)));
        Assert.AreEqual("Rate", Nodes(graph.GetPrecedents(a1)), "A1 = Rate + 1 with Rate = A1 is a cycle through the name.");
        Assert.AreEqual("Sheet1!A1", Nodes(graph.GetPrecedents(rate)));
        Assert.AreEqual("Sheet1!A1 Sheet1!B1 Rate", Nodes(graph.GetNodes()), "Names sort after cells.");
    }

    [TestMethod]
    public void Name_RelativeAndUnqualifiedReferences_ArePrecedentsOfTheCellThatUsesTheName()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");
        book.AddDefinedName("Right", "Sheet1!B1");
        book.AddDefinedName("Corner", "$A$1");
        book.AddDefinedName("Both", "Right+Corner");
        Formula(book, "Sheet1!C5", "Right");
        Formula(book, "Sheet2!B2", "Corner");
        Formula(book, "Sheet2!C3", "Both");
        var graph = new DependencyGraph(book);

        // B1 is one column right of A1, so in C5 it is D5; in C3 it is D3.
        Assert.AreEqual("Sheet1!D5", Cells(Node(graph, book, "Sheet1!C5")));
        Assert.AreEqual(string.Empty, Cells(NameNode(graph, book, "Right")));
        Assert.AreEqual("Sheet2!A1", Cells(Node(graph, book, "Sheet2!B2")), "An unqualified reference of a workbook name addresses the formula's worksheet.");
        Assert.AreEqual("Sheet1!D3 Sheet2!A1", Cells(Node(graph, book, "Sheet2!C3")));
        Assert.AreEqual("Corner Right", string.Join(" ", NameNode(graph, book, "Both").PrecedentNames.Select(name => name.Name)));
        Assert.AreEqual("Sheet2!C3", Dependants(graph, book, "Sheet1!D3"));
    }

    [TestMethod]
    public void Name_AddedOrRemovedLater_UpdatesTheFormulasThatLookItUp()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "Sheet1!B1", "Later*2");
        var graph = new DependencyGraph(book);
        Assert.AreEqual(0, Node(graph, book, "Sheet1!B1").PrecedentNames.Count);

        DefinedName later = book.AddDefinedName("Later", "Sheet1!$C$1");
        Assert.AreEqual("Later", Nodes(graph.GetPrecedents(Node(graph, book, "Sheet1!B1"))));
        Assert.AreEqual("Later", Dependants(graph, book, "Sheet1!C1"));

        book.RemoveDefinedName(later);
        Assert.AreEqual(string.Empty, Nodes(graph.GetPrecedents(Node(graph, book, "Sheet1!B1"))));
        Assert.AreEqual(string.Empty, Dependants(graph, book, "Sheet1!C1"));
        Assert.IsFalse(graph.TryGetNameNode(later, out _));
    }

    // ------------------------------------------------------------------ structured, spill and reference-returning expressions

    [TestMethod]
    public void StructuredReference_FollowsTheCurrentRangeOfItsTable()
    {
        ChartWorkbook book = NewBook();
        Worksheet sheet = book.Worksheets[0];
        var table = new SpreadsheetTable("Sales", "Sales", Area(sheet, 0, 0, 3, 1), 1, 0, ["Region", "Amount"]);
        sheet.AddTable(table);
        Formula(book, "Sheet1!D1", "SUM(Sales[Amount])");
        var graph = new DependencyGraph(book);
        Assert.AreEqual("Sheet1!B2:B4", Ranges(Node(graph, book, "Sheet1!D1")));

        var grown = new SpreadsheetTable("Sales", "Sales", Area(sheet, 0, 0, 5, 1), 1, 0, ["Region", "Amount"]);
        sheet.ReplaceTable(table, grown);
        graph.UpdateTable(grown);
        Assert.AreEqual("Sheet1!B2:B6", Ranges(Node(graph, book, "Sheet1!D1")));
        Assert.AreEqual("Sheet1!D1", Dependants(graph, book, "Sheet1!B6"));
    }

    [TestMethod]
    public void SpillReference_DependsOnTheAnchorAndItsSpillRange()
    {
        ChartWorkbook book = NewBook();
        Worksheet sheet = book.Worksheets[0];
        PutDynamicAnchor(sheet, 0, 0, "SEQUENCE(3)", new GridRange(0, 0, 2, 0));
        Formula(book, "Sheet1!C1", "SUM(A1#)");
        Formula(book, "Sheet1!D1", "A2*10");
        var graph = new DependencyGraph(book);

        DependencyNode anchor = Node(graph, book, "Sheet1!A1");
        DependencyNode c1 = Node(graph, book, "Sheet1!C1");
        Assert.AreEqual(DependencyNodeFlags.DynamicArray, anchor.Flags);
        Assert.AreEqual(DependencyNodeFlags.SpillReference, c1.Flags & DependencyNodeFlags.SpillReference);
        Assert.AreEqual("Sheet1!A1", Cells(c1));
        Assert.AreEqual("Sheet1!A1:A3", Ranges(c1));
        Assert.AreEqual("Sheet1!A1", Nodes(graph.GetPrecedents(Node(graph, book, "Sheet1!D1"))), "A2 is written by the anchor A1.");
        Assert.AreEqual("Sheet1!C1 Sheet1!D1", Nodes(graph.GetDependants(anchor)));

        PutDynamicAnchor(sheet, 0, 0, "SEQUENCE(5)", new GridRange(0, 0, 4, 0));
        graph.UpdateSpillRange(sheet, 0, 0);
        Assert.AreEqual("Sheet1!A1:A5", Ranges(Node(graph, book, "Sheet1!C1")));
        Assert.AreEqual("Sheet1!A1", Nodes(graph.GetPrecedents(Node(graph, book, "Sheet1!D1"))));
    }

    [TestMethod]
    public void RangeOperatorWithAFunctionOperand_CoversEveryCellBetweenItsReferences()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "Sheet1!E1", "SUM(A1:INDEX(C:C,5))");
        Formula(book, "Sheet1!E2", "INDEX(G1:H9,2,2)");
        var graph = new DependencyGraph(book);

        // INDEX(C:C,5) can be any cell of C, so A1:INDEX(…) lies inside A1:C1048576, which holds B7.
        Assert.AreEqual("Sheet1!E1", Dependants(graph, book, "Sheet1!B7"));
        Assert.AreEqual("Sheet1!A1:C1048576 Sheet1!C1:C1048576", Ranges(Node(graph, book, "Sheet1!E1")));
        Assert.AreEqual("Sheet1!G1:H9", Ranges(Node(graph, book, "Sheet1!E2")));
    }

    [TestMethod]
    public void Flags_MarkVolatileAndRunTimeReferences()
    {
        ChartWorkbook book = NewBook();
        Formula(book, "Sheet1!A1", "RAND()+1");
        Formula(book, "Sheet1!A2", "INDIRECT(\"B1\")");
        Formula(book, "Sheet1!A3", "SUM(OFFSET(B1,1,1,2,2))");
        Formula(book, "Sheet1!A4", "A1*2");
        var graph = new DependencyGraph(book);

        Assert.AreEqual(DependencyNodeFlags.Volatile, Node(graph, book, "Sheet1!A1").Flags);
        Assert.AreEqual(DependencyNodeFlags.IndirectReference, Node(graph, book, "Sheet1!A2").Flags);
        Assert.AreEqual(DependencyNodeFlags.IndirectReference, Node(graph, book, "Sheet1!A3").Flags);
        Assert.AreEqual("Sheet1!B1", Cells(Node(graph, book, "Sheet1!A3")), "The reference argument of OFFSET is a precedent.");
        Assert.AreEqual(DependencyNodeFlags.None, Node(graph, book, "Sheet1!A4").Flags, "Volatility is the dirty marker's to propagate.");
    }

    // ------------------------------------------------------------------ stored formulas

    [TestMethod]
    public void SharedFormula_MembersTakeTheMovedTextOfTheirAnchor()
    {
        ChartWorkbook book = NewBook();
        Worksheet sheet = book.Worksheets[0];
        sheet.Store.Put(0, 1, new CellRecord { Formula = "A1*2", FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Shared, SharedIndex = 0, Range = new GridRange(0, 1, 2, 1) } });
        sheet.Store.Put(1, 1, new CellRecord { FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Shared, SharedIndex = 0 } });
        sheet.Store.Put(2, 1, new CellRecord { FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Shared, SharedIndex = 0 } });
        sheet.Store.Put(3, 1, new CellRecord { Formula = "SUM(", Value = CellValue.FromNumber(7) });
        var graph = new DependencyGraph(book);

        Assert.AreEqual("Sheet1!A2", Cells(Node(graph, book, "Sheet1!B2")));
        Assert.AreEqual("Sheet1!A3", Cells(Node(graph, book, "Sheet1!B3")));
        Assert.AreEqual(DependencyNodeFlags.Unparsed, Node(graph, book, "Sheet1!B4").Flags);
        Assert.AreEqual(0, Node(graph, book, "Sheet1!B4").PrecedentCells.Count);
    }

    // ------------------------------------------------------------------ structural edits and life cycle

    [TestMethod]
    public void StructuralEdit_RebuildsTheEdgesOfTheMovedFormulas()
    {
        ChartWorkbook book = NewBook("Sheet1", "Sheet2");
        Formula(book, "Sheet1!B1", "SUM(A1:A3)");
        Formula(book, "Sheet2!A1", "Sheet1!A2");
        var graph = new DependencyGraph(book);
        graph.EnsureBuilt();

        book.Worksheets[0].InsertRows(0, 1);
        Assert.AreEqual("Sheet1!B2", Dependants(graph, book, "Sheet1!A4"));
        Assert.AreEqual(string.Empty, Dependants(graph, book, "Sheet1!A1"));
        Assert.AreEqual("Sheet1!B2 Sheet2!A1", Dependants(graph, book, "Sheet1!A3"), "Sheet2!A1 now reads Sheet1!A3.");
        Assert.IsFalse(graph.TryGetCellNode(book.Worksheets[0], 0, 1, out _));
    }

    [TestMethod]
    public void ClearAndNewWorksheet_RemoveNodesAndRebuildOnNextUse()
    {
        ChartWorkbook book = NewBook("Sheet1");
        Formula(book, "Sheet1!B1", "Data!A1+A1");
        var graph = new DependencyGraph(book);
        Assert.AreEqual("Sheet1!A1", Cells(Node(graph, book, "Sheet1!B1")), "A worksheet that does not exist is #REF! and has no cells.");

        book.AddWorksheet("Data");
        Assert.IsFalse(graph.IsBuilt);
        Assert.AreEqual("Sheet1!A1 Data!A1", Cells(Node(graph, book, "Sheet1!B1")), "Cells sort by worksheet index, and Data comes after Sheet1.");

        book.Clear(0);
        Assert.AreEqual(0, graph.NodeCount);
        Assert.AreEqual(string.Empty, Dependants(graph, book, "Sheet1!A1"));
        graph.Detach();
    }

    [TestMethod]
    public void Determinism_SameWorkbookGivesTheSameGraph()
    {
        string Describe()
        {
            ChartWorkbook book = NewBook("Sheet1", "Sheet2");
            book.AddDefinedName("Total", "SUM(Sheet1!$A$1:$A$9)");
            book.AddDefinedName("Base", "Sheet2!$B$2");
            Formula(book, "Sheet2!C3", "Total+Base");
            Formula(book, "Sheet1!B1", "SUM(A:A,2:2)*Base");
            Formula(book, "Sheet1!A2", "Sheet2!C3");
            var graph = new DependencyGraph(book);
            var text = new StringBuilder();
            foreach (DependencyNode node in graph.GetNodes())
            {
                text.Append(node).Append(" <- ").Append(Nodes(graph.GetPrecedents(node))).Append(" | ").Append(Cells(node)).Append(" | ").Append(Ranges(node)).Append('\n');
            }

            return text.ToString();
        }

        string first = Describe();
        Assert.AreEqual(first, Describe());
        Assert.AreEqual(
            "Sheet1!B1 <- Sheet1!A2 Base |  | Sheet1!A1:A1048576 Sheet1!A2:XFD2\n"
            + "Sheet1!A2 <- Sheet2!C3 | Sheet2!C3 | \n"
            + "Sheet2!C3 <- Base Total |  | \n"
            + "Base <-  | Sheet2!B2 | \n"
            + "Total <- Sheet1!A2 |  | Sheet1!A1:A9\n",
            first);
    }

    // ------------------------------------------------------------------ interval index

    [TestMethod]
    public void IntervalIndex_AgreesWithABruteForceScan_AfterAddsAndRemoves()
    {
        var random = new Random(1620);
        var index = new RangeIntervalIndex();
        var stored = new List<(GridRange Range, int Owner)>();
        for (int i = 0; i < 600; i++)
        {
            GridRange range = RandomRange(random, i);
            Assert.IsTrue(index.Add(range, i));
            stored.Add((range, i));
        }

        Assert.IsFalse(index.Add(stored[0].Range, stored[0].Owner), "A rectangle is stored once per owner.");
        for (int i = 0; i < stored.Count; i += 3)
        {
            Assert.IsTrue(index.Remove(stored[i].Range, stored[i].Owner));
        }

        stored = [.. stored.Where((_, i) => i % 3 != 0)];
        Assert.IsFalse(index.Remove(new GridRange(0, 0, 0, 0), 99_999));
        Assert.AreEqual(stored.Count, index.Count);
        for (int probe = 0; probe < 400; probe++)
        {
            int row = probe % 4 == 0 ? random.Next(SpreadsheetGridRows) : random.Next(64);
            int column = probe % 5 == 0 ? random.Next(SpreadsheetGridColumns) : random.Next(64);
            var found = new List<int>();
            index.FindContaining(row, column, found);
            string expected = string.Join(",", stored.Where(entry => Holds(entry.Range, row, column)).Select(entry => entry.Owner).Order());
            Assert.AreEqual(expected, string.Join(",", found.Order()), "cell " + row.ToString(CultureInfo.InvariantCulture) + "," + column.ToString(CultureInfo.InvariantCulture));

            GridRange query = RandomRange(random, probe);
            found.Clear();
            index.FindOverlapping(query, found);
            expected = string.Join(",", stored.Where(entry => Meets(entry.Range, query)).Select(entry => entry.Owner).Order());
            Assert.AreEqual(expected, string.Join(",", found.Order()));
        }
    }

    private const int SpreadsheetGridRows = 1_048_576;
    private const int SpreadsheetGridColumns = 16_384;

    // Small rectangles near A1, whole columns, whole rows and the whole grid, in turn.
    private static GridRange RandomRange(Random random, int i)
    {
        switch (i % 4)
        {
            case 0:
                int column = random.Next(64);
                return new GridRange(0, column, SpreadsheetGridRows - 1, column + random.Next(3));
            case 1:
                int row = random.Next(64);
                return new GridRange(row, 0, row + random.Next(3), SpreadsheetGridColumns - 1);
            case 2 when i % 40 == 2:
                return new GridRange(0, 0, SpreadsheetGridRows - 1, SpreadsheetGridColumns - 1);
            default:
                int top = random.Next(64);
                int left = random.Next(64);
                return new GridRange(top, left, top + random.Next(20), left + random.Next(20));
        }
    }

    private static bool Holds(GridRange range, int row, int column)
    {
        return row >= range.FirstRow && row <= range.LastRow && column >= range.FirstColumn && column <= range.LastColumn;
    }

    private static bool Meets(GridRange a, GridRange b)
    {
        return a.FirstRow <= b.LastRow && b.FirstRow <= a.LastRow && a.FirstColumn <= b.LastColumn && b.FirstColumn <= a.LastColumn;
    }
    private static CellRange Area(Worksheet sheet, int firstRow, int firstColumn, int lastRow, int lastColumn)
    {
        return new CellRange(
            new CellReference(firstRow, firstColumn, RowAbsolute: true, ColumnAbsolute: true, sheet.Name),
            new CellReference(lastRow, lastColumn, RowAbsolute: true, ColumnAbsolute: true, sheet.Name));
    }

    private static void PutDynamicAnchor(Worksheet sheet, int row, int column, string formula, GridRange range)
    {
        sheet.Store.Put(row, column, new CellRecord
        {
            Formula = formula,
            Value = CellValue.FromNumber(1),
            FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Array, IsDynamicArray = true, Range = range },
        });
    }
}
