// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The expected lists are one-off literals of single tests.
#pragma warning disable CA1861

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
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
/// Tests of structural edits and reference rewriting (T16.20.07, spec 16 FR-CHM-278, FR-CHM-277, FR-CHM-273): inserts and deletes of rows and
/// columns before, inside and after ranges, the shrinking of ranges at their edges, <c>#REF!</c> for removed cells, three-dimensional and external
/// references, whole rows and columns, shared-formula groups, arrays, tables, defined names, hidden flags and styles, a fake reference holder that
/// stands in for a chart, worksheet renames, and the rewrite of a restructured worksheet part. Every expected text is worked out by hand from the
/// rules of FR-CHM-278: inserting two rows at row 3 (zero-based 2) moves <c>A3</c> to <c>A5</c> and widens <c>A2:A5</c> to <c>A2:A7</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-278")]
[Requirement("FR-CHM-277")]
[Requirement("FR-CHM-273")]
public sealed class ReferenceRewriterTests
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private static readonly XNamespace s_main = Main;

    private static ChartWorkbook NewBook(params string[] sheets)
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default);
        foreach (string name in sheets)
        {
            book.AddWorksheet(name);
        }

        return book;
    }

    private static Worksheet Sheet(ChartWorkbook book, string name)
    {
        return book.Worksheets.Single(sheet => sheet.Name == name);
    }

    private static void Edit(Worksheet sheet, string kind, int index, int count)
    {
        switch (kind)
        {
            case "InsertRows":
                sheet.InsertRows(index, count);
                break;
            case "DeleteRows":
                sheet.DeleteRows(index, count);
                break;
            case "InsertColumns":
                sheet.InsertColumns(index, count);
                break;
            case "DeleteColumns":
                sheet.DeleteColumns(index, count);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    private sealed class Holder(params string[] references) : IWorkbookReferenceHolder
    {
        public string[] References { get; } = references;

        public List<ReferenceRewriter> Calls { get; } = [];

        public void RewriteReferences(ReferenceRewriter rewriter)
        {
            Calls.Add(rewriter);
            for (int i = 0; i < References.Length; i++)
            {
                References[i] = rewriter.RewriteChartReference(References[i]);
            }
        }
    }

    private sealed class Listener : IWorkbookChangeListener
    {
        public List<string> Events { get; } = [];

        public void OnCellChanged(Worksheet worksheet, int row, int column, WorkbookCellChange change)
        {
            Events.Add("cell " + worksheet.Name + " " + row + "," + column + " " + change);
        }

        public void OnWorksheetCleared(Worksheet worksheet)
        {
        }

        public void OnWorksheetAdded(Worksheet worksheet)
        {
        }

        public void OnWorksheetRenamed(Worksheet worksheet, string oldName)
        {
            Events.Add("renamed " + oldName + " " + worksheet.Name);
        }

        public void OnDefinedNameChanged(DefinedName name, bool added)
        {
            Events.Add((added ? "added " : "removed ") + name.Name + " " + name.Formula);
        }

        public void OnWorksheetStructureChanged(Worksheet worksheet, WorksheetStructureEdit edit)
        {
            Events.Add("structure " + worksheet.Name + " " + edit.IsColumns + " " + edit.Index + " " + edit.Count + " " + edit.IsInsert);
        }
    }

    // ------------------------------------------------------------------ the movement of rows and spans

    [TestMethod]
    [DataRow(true, 0, 1, 0, 1)]
    [DataRow(true, 1, 3, 1, 5)]
    [DataRow(true, 2, 3, 4, 5)]
    [DataRow(false, 0, 1, 0, 1)]
    [DataRow(false, 1, 2, 1, 1)]
    [DataRow(false, 3, 6, 2, 4)]
    [DataRow(false, 1, 5, 1, 3)]
    [DataRow(false, 4, 6, 2, 4)]
    public void TryMapSpan_TwoRowsAtRowIndexTwo_MovesGrowsAndShrinks(bool insert, int first, int last, int expectedFirst, int expectedLast)
    {
        var edit = new WorksheetStructureEdit(IsColumns: false, Index: 2, Count: 2, IsInsert: insert);

        Assert.IsTrue(edit.TryMapSpan(ref first, ref last));

        Assert.AreEqual(expectedFirst, first);
        Assert.AreEqual(expectedLast, last);
    }

    [TestMethod]
    public void TryMapSpan_SpanInsideTheDeletion_IsGone()
    {
        var edit = new WorksheetStructureEdit(IsColumns: false, Index: 2, Count: 2, IsInsert: false);
        int first = 2;
        int last = 3;

        Assert.IsFalse(edit.TryMapSpan(ref first, ref last));
        Assert.AreEqual(-1, edit.Map(3));
        Assert.AreEqual(2, edit.Map(4));
    }

    [TestMethod]
    public void TryMapSpan_InsertAtTheEdgeOfTheGrid_KeepsTheLastRowAndLosesPushedCells()
    {
        var edit = new WorksheetStructureEdit(IsColumns: false, Index: 0, Count: 3, IsInsert: true);
        int first = 5;
        int last = 1_048_575;

        Assert.IsTrue(edit.TryMapSpan(ref first, ref last));

        Assert.AreEqual(8, first);
        Assert.AreEqual(1_048_575, last);
        Assert.AreEqual(-1, edit.Map(1_048_574));
        first = 1_048_574;
        last = 1_048_575;
        Assert.IsFalse(edit.TryMapSpan(ref first, ref last));
    }

    [TestMethod]
    public void MapRangeList_MovesKeepsAndDrops()
    {
        WorksheetStructureEdit[] insert = [new(IsColumns: false, 0, 1, IsInsert: true)];
        WorksheetStructureEdit[] delete = [new(IsColumns: false, 1, 2, IsInsert: false)];
        const string Unchanged = "A1:B1";

        Assert.AreEqual("A2:B3 D6", ReferenceRewriter.MapRangeList("A1:B2 D5", insert));
        Assert.AreEqual("C7", ReferenceRewriter.MapRangeList("A2:A3 C9", delete));
        Assert.IsNull(ReferenceRewriter.MapRangeList("A2:B3", delete));
        Assert.AreSame(Unchanged, ReferenceRewriter.MapRangeList(Unchanged, delete));
    }

    // ------------------------------------------------------------------ formulas that name the edited worksheet

    [TestMethod]
    [DataRow("SUM(Data!A2:A5)", "InsertRows", 0, 1, "SUM(Data!A3:A6)")]
    [DataRow("SUM(Data!A2:A5)", "InsertRows", 1, 1, "SUM(Data!A3:A6)")]
    [DataRow("SUM(Data!A2:A5)", "InsertRows", 2, 2, "SUM(Data!A2:A7)")]
    [DataRow("SUM(Data!A2:A5)", "InsertRows", 4, 1, "SUM(Data!A2:A6)")]
    [DataRow("SUM(Data!A2:A5)", "InsertRows", 5, 3, "SUM(Data!A2:A5)")]
    [DataRow("Data!$B$3*Data!B$3+Data!$B3", "InsertRows", 1, 2, "Data!$B$5*Data!B$5+Data!$B5")]
    [DataRow("SUM(Data!3:5)", "InsertRows", 0, 1, "SUM(Data!4:6)")]
    [DataRow("SUM(Data!B:C)", "InsertRows", 0, 5, "SUM(Data!B:C)")]
    [DataRow("SUM(Data!A5:A2)", "InsertRows", 2, 1, "SUM(Data!A6:A2)")]
    [DataRow("Other!A2+'Data'!A2", "InsertRows", 0, 1, "Other!A2+'Data'!A3")]
    [DataRow("data!a2 +  data!a1", "InsertRows", 1, 1, "data!A3 +  data!a1")]
    [DataRow("SUM(Data!A2:A5)", "DeleteRows", 0, 1, "SUM(Data!A1:A4)")]
    [DataRow("SUM(Data!A2:A5)", "DeleteRows", 1, 2, "SUM(Data!A2:A3)")]
    [DataRow("SUM(Data!A2:A5)", "DeleteRows", 3, 5, "SUM(Data!A2:A3)")]
    [DataRow("SUM(Data!A2:A5)", "DeleteRows", 2, 1, "SUM(Data!A2:A4)")]
    [DataRow("SUM(Data!A2:A5)", "DeleteRows", 1, 4, "SUM(Data!#REF!)")]
    [DataRow("Data!B3*2", "DeleteRows", 2, 1, "Data!#REF!*2")]
    [DataRow("Data!B3*2", "DeleteRows", 0, 1, "Data!B2*2")]
    [DataRow("SUM(Data!2:4)", "DeleteRows", 1, 3, "SUM(Data!#REF!)")]
    [DataRow("SUM(Data!B:B)", "DeleteRows", 0, 3, "SUM(Data!B:B)")]
    [DataRow("SUM(Data!B1:D1)", "InsertColumns", 2, 1, "SUM(Data!B1:E1)")]
    [DataRow("SUM(Data!B:C)", "InsertColumns", 0, 1, "SUM(Data!C:D)")]
    [DataRow("Data!$A$1", "InsertColumns", 0, 2, "Data!$C$1")]
    [DataRow("SUM(Data!1:2)", "InsertColumns", 0, 2, "SUM(Data!1:2)")]
    [DataRow("SUM(Data!B1:D1)", "DeleteColumns", 1, 1, "SUM(Data!B1:C1)")]
    [DataRow("SUM(Data!B:B)", "DeleteColumns", 1, 1, "SUM(Data!#REF!)")]
    [DataRow("Data!C5", "DeleteColumns", 0, 2, "Data!A5")]
    [DataRow("SUM(Data:Other!A2)", "InsertRows", 0, 1, "SUM(Data:Other!A2)")]
    [DataRow("[1]Data!A2", "InsertRows", 0, 1, "[1]Data!A2")]
    [DataRow("A2+Data!A2", "InsertRows", 0, 1, "A2+Data!A3")]
    [DataRow("SUM(Data!A3#)", "DeleteRows", 2, 1, "SUM(Data!#REF!)")]
    [DataRow("\"Data!A2\"&Data!A2", "InsertRows", 0, 1, "\"Data!A2\"&Data!A3")]
    public void Edit_FormulaOnAnotherSheet_IsRewrittenAsExcelDoes(string formula, string kind, int index, int count, string expected)
    {
        ChartWorkbook book = NewBook("Data", "Calc", "Other");
        Cell cell = Sheet(book, "Calc")[0, 0];
        cell.SetFormula(formula);

        Edit(Sheet(book, "Data"), kind, index, count);

        Assert.AreEqual(expected, cell.Formula);
    }

    [TestMethod]
    public void Edit_FormulaThatTheEditDoesNotTouch_KeepsItsTextInstance()
    {
        ChartWorkbook book = NewBook("Data", "Calc");
        Cell cell = Sheet(book, "Calc")[0, 0];
        cell.SetFormula("SUM(Data!A1:A3)+Calc!B9");
        Sheet(book, "Calc").Store.TryGet(0, 0, out CellRecord before);

        Sheet(book, "Data").InsertRows(10, 1);

        Sheet(book, "Calc").Store.TryGet(0, 0, out CellRecord after);
        Assert.AreSame(before.Formula, after.Formula);
    }

    [TestMethod]
    public void InsertRows_OwnFormulas_MoveWithTheirCellsAndFollowTheirReferences()
    {
        ChartWorkbook book = NewBook("Data");
        Worksheet data = Sheet(book, "Data");
        data[0, 0].SetValue(10d);
        data[1, 0].SetValue(20d);
        data[2, 0].SetValue(30d);
        data[4, 1].SetFormula("SUM(A1:A3)+A3");

        data.InsertRows(1, 1);

        Assert.AreEqual(10d, data[0, 0].Value.Number);
        Assert.AreEqual(CellValueKind.Empty, data[1, 0].Value.Kind);
        Assert.AreEqual(20d, data[2, 0].Value.Number);
        Assert.AreEqual(30d, data[3, 0].Value.Number);
        Assert.IsNull(data[4, 1].Formula);
        Assert.AreEqual("SUM(A1:A4)+A4", data[5, 1].Formula);
    }

    [TestMethod]
    public void DeleteColumns_OwnFormulas_MoveLeftAndLoseDeletedReferences()
    {
        ChartWorkbook book = NewBook("Data");
        Worksheet data = Sheet(book, "Data");
        data[0, 1].SetValue(2d);
        data[0, 3].SetFormula("B1*C1+SUM(A1:C1)");

        data.DeleteColumns(1, 1);

        Assert.AreEqual(CellValueKind.Empty, data[0, 1].Value.Kind);
        Assert.IsNull(data[0, 3].Formula);
        Assert.AreEqual("#REF!*B1+SUM(A1:B1)", data[0, 2].Formula);
    }

    // ------------------------------------------------------------------ defined names, holders and listeners

    [TestMethod]
    public void InsertRows_DefinedNames_AreRewrittenAndFloatingNamesStay()
    {
        ChartWorkbook book = NewBook("Data", "Calc");
        book.AddDefinedName("Sales", "Data!$B$2:$B$5");
        book.AddDefinedName("Local", "Data!$A$1", localSheetIndex: 1);
        book.AddDefinedName("Floating", "A1+1");
        var listener = new Listener();
        book.AddChangeListener(listener);

        Sheet(book, "Data").InsertRows(0, 1);

        CollectionAssert.AreEqual(
            new[] { "Sales Data!$B$3:$B$6 ", "Local Data!$A$2 1", "Floating A1+1 " },
            book.DefinedNames.Select(name => name.Name + " " + name.Formula + " " + name.LocalSheetIndex).ToArray());
        CollectionAssert.AreEqual(
            new[]
            {
                "removed Sales Data!$B$2:$B$5", "added Sales Data!$B$3:$B$6", "removed Local Data!$A$1", "added Local Data!$A$2",
                "structure Data False 0 1 True",
            },
            listener.Events);
    }

    [TestMethod]
    public void InsertRows_Listeners_HearTheStructureAndTheFormulasOfOtherSheets()
    {
        ChartWorkbook book = NewBook("Data", "Calc");
        Sheet(book, "Calc")[2, 3].SetFormula("Data!A5");
        Sheet(book, "Data")[0, 0].SetFormula("A5");
        var listener = new Listener();
        book.AddChangeListener(listener);

        Sheet(book, "Data").InsertColumns(0, 1);

        CollectionAssert.AreEqual(new[] { "cell Calc 2,3 Formula", "structure Data True 0 1 True" }, listener.Events);
    }

    [TestMethod]
    public void InsertRows_ReferenceHolder_RewritesChartReferences()
    {
        ChartWorkbook book = NewBook("Data", "Calc");
        book.AddDefinedName("Sales", "Data!$B$2:$B$5");
        var holder = new Holder("Data!$B$2:$B$5", "$A$2:$A$5", "(Data!$B$2,Data!$B$4:$B$6)", "Data!Sales", "Calc!$A$2", "junk (((");
        book.AddReferenceHolder(holder);

        Sheet(book, "Data").InsertRows(0, 1);

        CollectionAssert.AreEqual(
            new[] { "Data!$B$3:$B$6", "$A$3:$A$6", "(Data!$B$3,Data!$B$5:$B$7)", "Data!Sales", "Calc!$A$2", "junk (((" },
            holder.References);
        Assert.AreEqual(1, holder.Calls.Count);
        Assert.AreEqual(new WorksheetStructureEdit(IsColumns: false, 0, 1, IsInsert: true), holder.Calls[0].Edit);
    }

    [TestMethod]
    public void DeleteRows_ReferenceHolder_UnqualifiedReferenceOnAnotherFirstSheet_Stays()
    {
        ChartWorkbook book = NewBook("Calc", "Data");
        var holder = new Holder("$A$2:$A$5", "Data!$A$2:$A$5");
        book.AddReferenceHolder(holder);
        Assert.IsTrue(book.RemoveReferenceHolder(holder));
        book.AddReferenceHolder(holder);

        Sheet(book, "Data").DeleteRows(0, 2);

        CollectionAssert.AreEqual(new[] { "$A$2:$A$5", "Data!$A$1:$A$3" }, holder.References);
    }

    // ------------------------------------------------------------------ shared groups, arrays and the grid

    private static void PutSharedGroup(Worksheet sheet, int firstRow, int column, int rows, string anchorText)
    {
        sheet.Store.Put(firstRow, column, new CellRecord
        {
            Formula = anchorText,
            FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Shared, SharedIndex = 0, Range = new GridRange(firstRow, column, firstRow + rows - 1, column) },
        });
        for (int row = firstRow + 1; row < firstRow + rows; row++)
        {
            sheet.Store.Put(row, column, new CellRecord { FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Shared, SharedIndex = 0 } });
        }
    }

    [TestMethod]
    public void InsertRows_SharedGroupOnTheEditedSheet_IsExpandedFirst()
    {
        ChartWorkbook book = NewBook("Data");
        Worksheet data = Sheet(book, "Data");
        PutSharedGroup(data, 0, 1, 3, "A1*2");

        data.InsertRows(1, 1);

        Assert.AreEqual("A1*2", data[0, 1].Formula);
        Assert.IsNull(data[1, 1].Formula);
        Assert.AreEqual("A3*2", data[2, 1].Formula);
        Assert.AreEqual("A4*2", data[3, 1].Formula);
        foreach (int row in new[] { 0, 2, 3 })
        {
            Assert.IsTrue(data.Store.TryGet(row, 1, out CellRecord record));
            Assert.IsNull(record.FormulaDetails, "row " + row);
        }
    }

    [TestMethod]
    public void InsertRows_SharedGroupOnAnotherSheet_IsExpandedOnlyWhenItChanges()
    {
        ChartWorkbook book = NewBook("Data", "Calc");
        Worksheet calc = Sheet(book, "Calc");
        PutSharedGroup(calc, 0, 2, 2, "Data!A1+1");

        Sheet(book, "Data").InsertRows(5, 1);

        Assert.IsTrue(calc.Store.TryGet(1, 2, out CellRecord untouched));
        Assert.IsNull(untouched.Formula);
        Assert.AreEqual(CellFormulaKind.Shared, untouched.FormulaDetails!.Kind);

        Sheet(book, "Data").InsertRows(1, 1);

        Assert.AreEqual("Data!A1+1", calc[0, 2].Formula);
        Assert.AreEqual("Data!A3+1", calc[1, 2].Formula);
        Assert.IsTrue(calc.Store.TryGet(1, 2, out CellRecord expanded));
        Assert.IsNull(expanded.FormulaDetails);
    }

    [TestMethod]
    public void Edit_ThroughPartOfAnArrayFormula_IsRefusedAndAWholeArrayMoves()
    {
        ChartWorkbook book = NewBook("Data");
        Worksheet data = Sheet(book, "Data");
        data.Store.Put(1, 1, new CellRecord
        {
            Formula = "A2:A4*2",
            FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Array, Range = new GridRange(1, 1, 3, 1) },
        });

        Assert.ThrowsExactly<InvalidOperationException>(() => data.InsertRows(2, 1));
        Assert.ThrowsExactly<InvalidOperationException>(() => data.DeleteRows(2, 1));
        Assert.AreEqual("A2:A4*2", data[1, 1].Formula);

        data.InsertRows(1, 1);

        Assert.AreEqual("A3:A5*2", data[2, 1].Formula);
        Assert.IsTrue(data.Store.TryGet(2, 1, out CellRecord record));
        Assert.AreEqual(new GridRange(2, 1, 4, 1), record.FormulaDetails!.Range);

        data.DeleteRows(2, 3);
        Assert.AreEqual(0, data.Store.Count);
    }

    [TestMethod]
    public void InsertRows_CellAtTheBottomOfTheGrid_IsRefusedAndNothingChanges()
    {
        ChartWorkbook book = NewBook("Data", "Calc");
        Worksheet data = Sheet(book, "Data");
        data[1_048_575, 0].SetValue(1d);
        Sheet(book, "Calc")[0, 0].SetFormula("Data!A1");

        Assert.ThrowsExactly<InvalidOperationException>(() => data.InsertRows(0, 1));

        Assert.AreEqual(1d, data[1_048_575, 0].Value.Number);
        Assert.AreEqual("Data!A1", Sheet(book, "Calc")[0, 0].Formula);
    }

    [TestMethod]
    public void Edit_ArgumentsOutsideTheGrid_Throw()
    {
        Worksheet data = NewBook("Data").Worksheets[0];

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => data.InsertRows(0, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => data.InsertRows(-1, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => data.DeleteRows(1_048_575, 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => data.InsertColumns(16_384, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => data.DeleteColumns(0, 16_385));
    }

    [TestMethod]
    public void Edit_HiddenFlagsAndStyles_MoveWithTheirRowsAndColumns()
    {
        Worksheet data = NewBook("Data").Worksheets[0];
        data.SetRowHidden(3, true);
        data.AddRowStyle(3, 5);
        data.SetColumnHidden(2, true);
        data.AddColumnStyle(new ColumnStyleSpan(1, 3, 7));

        data.InsertRows(1, 2);
        data.InsertColumns(2, 1);

        Assert.IsFalse(data.IsRowHidden(3));
        Assert.IsTrue(data.IsRowHidden(5));
        Assert.AreEqual(5, data.RowStyles[5]);
        Assert.IsFalse(data.RowStyles.ContainsKey(3));
        Assert.IsFalse(data.IsColumnHidden(2));
        Assert.IsTrue(data.IsColumnHidden(3));
        Assert.AreEqual(new ColumnStyleSpan(1, 4, 7), data.ColumnStyles.Single());

        data.DeleteRows(5, 1);
        data.DeleteColumns(1, 4);

        Assert.IsFalse(data.IsRowHidden(5));
        Assert.AreEqual(0, data.RowStyles.Count);
        Assert.IsFalse(data.IsColumnHidden(3));
        Assert.AreEqual(0, data.ColumnStyles.Count);
    }

    // ------------------------------------------------------------------ tables

    private static Worksheet TableSheet(out ChartWorkbook book)
    {
        book = NewBook("Data");
        Worksheet data = book.Worksheets[0];
        var range = new CellRange(new CellReference(0, 0, false, false, "Data"), new CellReference(3, 2, false, false, "Data"));
        data.AddTable(new SpreadsheetTable("Table1", "Table1", range, 1, 0, ["Name", "Q1", "Q2"]));
        data[0, 0].SetValue("Name");
        data[0, 1].SetValue("Q1");
        data[0, 2].SetValue("Q2");
        return data;
    }

    private static string Describe(SpreadsheetTable table)
    {
        CellRange range = table.Range;
        return range.Start.Sheet + " " + range.Start.Row + "," + range.Start.Column + ":" + range.End.Row + "," + range.End.Column
            + " h" + table.HeaderRowCount + " t" + table.TotalsRowCount + " " + string.Join("|", table.Columns);
    }

    [TestMethod]
    [DataRow("InsertRows", 2, 1, "Data 0,0:4,2 h1 t0 Name|Q1|Q2")]
    [DataRow("InsertRows", 0, 2, "Data 2,0:5,2 h1 t0 Name|Q1|Q2")]
    [DataRow("DeleteRows", 0, 1, "Data 0,0:2,2 h0 t0 Name|Q1|Q2")]
    [DataRow("DeleteRows", 2, 1, "Data 0,0:2,2 h1 t0 Name|Q1|Q2")]
    [DataRow("InsertColumns", 1, 1, "Data 0,0:3,3 h1 t0 Name|Column1|Q1|Q2")]
    [DataRow("InsertColumns", 0, 2, "Data 0,2:3,4 h1 t0 Name|Q1|Q2")]
    [DataRow("DeleteColumns", 1, 1, "Data 0,0:3,1 h1 t0 Name|Q2")]
    public void Edit_Table_MovesGrowsAndShrinks(string kind, int index, int count, string expected)
    {
        Worksheet data = TableSheet(out _);

        Edit(data, kind, index, count);

        Assert.AreEqual(expected, Describe(data.Tables.Single()));
    }

    [TestMethod]
    public void InsertColumns_InsideATable_NamesTheNewColumnsInTheHeader()
    {
        Worksheet data = TableSheet(out _);

        data.InsertColumns(2, 2);

        Assert.AreEqual("Data 0,0:3,4 h1 t0 Name|Q1|Column1|Column2|Q2", Describe(data.Tables.Single()));
        Assert.AreEqual("Column1", data[0, 2].Value.Text);
        Assert.AreEqual("Column2", data[0, 3].Value.Text);
        Assert.AreEqual("Q2", data[0, 4].Value.Text);
    }

    [TestMethod]
    public void DeleteRows_EveryRowOfATable_RemovesIt()
    {
        Worksheet data = TableSheet(out _);

        data.DeleteRows(0, 4);

        Assert.AreEqual(0, data.Tables.Count);
    }

    // ------------------------------------------------------------------ renames (FR-CHM-277)

    [TestMethod]
    public void Rename_RewritesFormulasNamesHoldersAndTables()
    {
        Worksheet data = TableSheet(out ChartWorkbook book);
        Worksheet calc = book.AddWorksheet("Calc");
        calc[0, 0].SetFormula("Data!A1+'Data'!B2+SUM(Data:Calc!C3)+[1]Data!A1+data!A1");
        data[5, 5].SetFormula("A1+Data!A1");
        book.AddDefinedName("Sales", "Data!$B$2:$B$5");
        var holder = new Holder("Data!$B$2:$B$5", "Calc!$A$1");
        book.AddReferenceHolder(holder);
        var listener = new Listener();
        book.AddChangeListener(listener);

        data.Name = "Q1 data";

        Assert.AreEqual("'Q1 data'!A1+'Q1 data'!B2+SUM('Q1 data:Calc'!C3)+[1]Data!A1+'Q1 data'!A1", calc[0, 0].Formula);
        Assert.AreEqual("A1+'Q1 data'!A1", data[5, 5].Formula);
        Assert.AreEqual("'Q1 data'!$B$2:$B$5", book.DefinedNames.Single().Formula);
        CollectionAssert.AreEqual(new[] { "'Q1 data'!$B$2:$B$5", "Calc!$A$1" }, holder.References);
        Assert.AreEqual("Q1 data", data.Tables.Single().Range.Start.Sheet);
        Assert.AreEqual("Q1 data", data.Tables.Single().Range.End.Sheet);
        Assert.AreEqual("Data", holder.Calls.Single().OldName);
        Assert.AreEqual("renamed Data Q1 data", listener.Events[0]);
        CollectionAssert.Contains(listener.Events, "cell Calc 0,0 Formula");
        CollectionAssert.Contains(listener.Events, "cell Q1 data 5,5 Formula");
        CollectionAssert.Contains(listener.Events, "added Sales 'Q1 data'!$B$2:$B$5");
    }

    [TestMethod]
    [DataRow("It's", "'It''s'!A1")]
    [DataRow("Sales2", "Sales2!A1")]
    [DataRow("A1", "'A1'!A1")]
    public void Rename_QuotesTheNewNameWhenItNeedsIt(string newName, string expected)
    {
        ChartWorkbook book = NewBook("Data", "Calc");
        Sheet(book, "Calc")[0, 0].SetFormula("'Data'!A1");

        Sheet(book, "Data").Name = newName;

        Assert.AreEqual(expected, Sheet(book, "Calc")[0, 0].Formula);
    }

    // ------------------------------------------------------------------ the written part of a restructured worksheet

    private static byte[] RestructureWorkbook()
    {
        string sheet =
            "<worksheet xmlns=\"" + Main + "\">"
            + "<dimension ref=\"A1:B5\"/>"
            + "<cols><col min=\"1\" max=\"1\" width=\"12\" customWidth=\"1\"/><col min=\"3\" max=\"4\" width=\"0\" hidden=\"1\" customWidth=\"1\"/></cols>"
            + "<sheetData>"
            + "<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>"
            + "<row r=\"2\" ht=\"30\" customHeight=\"1\"><c r=\"A2\"><v>2</v></c><c r=\"B2\"><f>A2*2</f><v>4</v></c></row>"
            + "<row r=\"3\"><c r=\"A3\"><v>3</v></c></row>"
            + "<row r=\"5\"><c r=\"A5\"><v>5</v></c></row>"
            + "</sheetData>"
            + "<mergeCells count=\"2\"><mergeCell ref=\"A3:B3\"/><mergeCell ref=\"C5:D6\"/></mergeCells>"
            + "<conditionalFormatting sqref=\"A1:A5\"><cfRule type=\"expression\" priority=\"1\"><formula>A1&gt;A$5</formula></cfRule></conditionalFormatting>"
            + "<dataValidations count=\"1\"><dataValidation type=\"whole\" sqref=\"B3\"><formula1>A5</formula1></dataValidation></dataValidations>"
            + "<hyperlinks><hyperlink ref=\"A5\" location=\"Data!A1\" display=\"x\"/><hyperlink ref=\"A3\" location=\"Data!A1\"/></hyperlinks>"
            + "<pageMargins left=\"0.7\" right=\"0.7\" top=\"0.75\" bottom=\"0.75\" header=\"0.3\" footer=\"0.3\"/>"
            + "</worksheet>";
        string definedNames = "<definedName name=\"Sales\">Data!$A$2:$A$5</definedName>";
        return WorkbookTestPackages.Package(sheets: [new TestSheet("Data")], definedNames: definedNames, worksheetParts: [WorkbookTestPackages.Utf8(sheet)]);
    }

    private static XElement Part(byte[] package, string name)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using Stream stream = archive.GetEntry(name)!.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return XElement.Parse(reader.ReadToEnd());
    }

    [TestMethod]
    public void Write_RestructuredWorksheet_MovesRowsRangesAndRules()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        WorkbookReadResult result = WorkbookPackageReader.Read(new MemoryStream(RestructureWorkbook()), ChartWorkbookOptions.Default, scope);
        ChartWorkbook book = result.Workbook!;
        Worksheet data = book.Worksheets[0];

        data.DeleteRows(2, 1);
        data.InsertColumns(2, 1);

        Assert.AreEqual("Data!$A$2:$A$4", book.DefinedNames.Single().Formula);
        Assert.IsTrue(WorkbookPackageWriter.IsModified(book));
        byte[] written;
        using (var save = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink())))
        {
            written = WorkbookPackageWriter.Write(book, save);
        }

        XElement root = Part(written, "xl/worksheets/sheet1.xml");
        CollectionAssert.AreEqual(
            new[] { "1 ", "2 30", "4 " },
            root.Element(s_main + "sheetData")!.Elements(s_main + "row").Select(row => (string)row.Attribute("r")! + " " + (string?)row.Attribute("ht")).ToArray());
        CollectionAssert.AreEqual(
            new[] { "A1 1", "A2 2", "B2 4 A2*2", "A4 5" },
            root.Descendants(s_main + "c").Select(c => ((string)c.Attribute("r")! + " " + (string?)c.Element(s_main + "v") + " " + (string?)c.Element(s_main + "f")).TrimEnd()).ToArray());
        CollectionAssert.AreEqual(
            new[] { "1-1 ", "4-5 1" },
            root.Element(s_main + "cols")!.Elements(s_main + "col").Select(col => (string)col.Attribute("min")! + "-" + (string)col.Attribute("max")! + " " + (string?)col.Attribute("hidden")).ToArray());
        XElement merges = root.Element(s_main + "mergeCells")!;
        Assert.AreEqual("1", (string?)merges.Attribute("count"));
        Assert.AreEqual("D4:E5", (string?)merges.Element(s_main + "mergeCell")!.Attribute("ref"));
        XElement conditional = root.Element(s_main + "conditionalFormatting")!;
        Assert.AreEqual("A1:A4", (string?)conditional.Attribute("sqref"));
        Assert.AreEqual("A1>A$4", conditional.Descendants(s_main + "formula").Single().Value);
        Assert.IsNull(root.Element(s_main + "dataValidations"));
        Assert.AreEqual("A4", (string?)root.Element(s_main + "hyperlinks")!.Elements(s_main + "hyperlink").Single().Attribute("ref"));
        Assert.IsNotNull(root.Element(s_main + "pageMargins"));

        XElement workbook = Part(written, "xl/workbook.xml");
        Assert.AreEqual("Data!$A$2:$A$4", workbook.Descendants(s_main + "definedName").Single().Value);

        WorkbookReadResult back = WorkbookPackageReader.Read(new MemoryStream(written), ChartWorkbookOptions.Default, scope);
        Worksheet reread = back.Workbook!.Worksheets[0];
        Assert.AreEqual(5d, reread[3, 0].Value.Number);
        Assert.AreEqual("A2*2", reread[1, 1].Formula);
        Assert.IsTrue(reread.IsColumnHidden(3));
        Assert.IsFalse(reread.IsColumnHidden(2));
    }
}
