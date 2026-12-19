// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Reflection;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Transactions;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>
/// Tests of the table, column, row and cell model (T13.01.01): creation, indexes, the option flags, and the grid invariant of spec 13 section 3.2 (exactly one cell
/// per row and column), also after a refused change, a rollback, an undo and a redo.
/// </summary>
/// <remarks>
/// The structural methods of the table are later tasks (S13.05). The tests that change the grid use the internal collections the way those methods will: the change of
/// a column and of one cell per row inside one <see cref="ChangeBatch"/>.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-TBL-001")]
[Requirement("IR-TBL-002")]
[Requirement("IR-TBL-003")]
[Requirement("IR-TBL-007")]
[Requirement("FR-TBL-001")]
[Requirement("FR-TBL-002")]
[Requirement("FR-TBL-003")]
public sealed class TableModelTests
{
    private const string TableUri = "http://schemas.openxmlformats.org/drawingml/2006/table";
    private const string StrictTableUri = "http://purl.oclc.org/ooxml/drawingml/table";
    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string StrictDrawingMl = "http://purl.oclc.org/ooxml/drawingml/main";

    // ST_PositiveCoordinate of ECMA-376 Part 1, 20.1.10.42.
    private const long MaxCoordinate = 27273042316900;

    // ---- Fixtures ----

    private static Length Emu(long value)
    {
        return new Length(value);
    }

    private static Length[] Lengths(int count, long first)
    {
        var lengths = new Length[count];
        for (int i = 0; i < count; i++)
        {
            lengths[i] = Emu(first + i);
        }

        return lengths;
    }

    private static Table NewTable(int rows, int columns)
    {
        return new Table(Lengths(columns, 1000), Lengths(rows, 500));
    }

    private static Table AddTable(Presentation presentation, int rows, int columns)
    {
        Table table = NewTable(rows, columns);
        AddSlide(presentation).Shapes.Shapes.Add(table);
        return table;
    }

    private static PreservedPayload TextBody(string text, string ns = DrawingMl)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            ns,
            "txBody",
            "<a:txBody xmlns:a=\"" + ns + "\"><a:p><a:r><a:t>" + text + "</a:t></a:r></a:p></a:txBody>",
            "a");
    }

    private static PreservedPayload Element(string localName, PreservedAnchor anchor)
    {
        return PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, anchor, "urn:test", localName, "<t:" + localName + " xmlns:t=\"urn:test\"/>", "t");
    }

    // The signature, an 8-bit RGBA IHDR and IEND; the sniffer does not check the CRCs.
    private static byte[] Png(int width)
    {
        byte[] bytes = new byte[45];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), 4);
        bytes[24] = 8;
        bytes[25] = 6;
        "IEND"u8.CopyTo(bytes.AsSpan(37));
        return bytes;
    }

    private static void InsertColumn(Table table, int index, Length width)
    {
        using var batch = ChangeBatch.Begin(table);
        table.Columns.AttachAt(index, new TableColumn(width));
        foreach (TableRow row in table.Rows)
        {
            row.CellList.AttachAt(index, new TableCell());
        }
    }

    private static void DeleteColumn(Table table, int index)
    {
        using var batch = ChangeBatch.Begin(table);
        _ = table.Columns.DetachAt(index);
        foreach (TableRow row in table.Rows)
        {
            _ = row.CellList.DetachAt(index);
        }
    }

    // Every position of the grid has one cell, and every way to reach a cell and every index agree on it.
    private static void AssertGrid(Table table, int rows, int columns)
    {
        Assert.HasCount(rows, table.Rows);
        Assert.HasCount(columns, table.Columns);
        var seen = new HashSet<TableCell>(ReferenceEqualityComparer.Instance);
        for (int c = 0; c < columns; c++)
        {
            Assert.AreEqual(c, table.Columns[c].Index);
            Assert.HasCount(rows, table.Columns[c].Cells);
        }

        for (int r = 0; r < rows; r++)
        {
            TableRow row = table.Rows[r];
            Assert.AreEqual(r, row.Index);
            Assert.AreSame(table, row.Parent);
            Assert.HasCount(columns, row.Cells);
            for (int c = 0; c < columns; c++)
            {
                TableCell cell = table[r, c];
                Assert.IsTrue(seen.Add(cell), "A cell is at two positions.");
                Assert.AreSame(cell, row.Cells[c]);
                Assert.AreSame(cell, table.Columns[c].Cells[r]);
                Assert.AreSame(row, cell.Parent);
                Assert.AreEqual(r, cell.RowIndex);
                Assert.AreEqual(c, cell.ColumnIndex);
            }
        }
    }

    // ---- Creation ----

    [TestMethod]
    public void NewTable_HasACellAtEveryPosition_AndDeclaresNothingElse()
    {
        var table = new Table([Emu(100), Emu(200), Emu(300)], [Emu(40), Emu(50)]);

        AssertGrid(table, 2, 3);
        CollectionAssert.AreEqual(new[] { Emu(100), Emu(200), Emu(300) }, table.Columns.Select(static column => column.Width).ToArray());
        CollectionAssert.AreEqual(new[] { Emu(40), Emu(50) }, table.Rows.Select(static row => row.Height).ToArray());
        Assert.AreEqual(default, table.Options);
        Assert.IsNull(table.Background);
        Assert.IsNull(table.Effects);
        Assert.IsNull(table.Columns[0].ColumnId);
        Assert.IsNull(table.Rows[0].RowId);
        Assert.IsNull(table[0, 0].CellId);
        Assert.IsNull(table[0, 0].PreservedTextBody);
        Assert.IsFalse(table[0, 0].HasPreserved);
    }

    [TestMethod]
    public void Table_IsAGraphicFrameOfTheTableKind()
    {
        Table table = NewTable(1, 1);

        Assert.IsInstanceOfType<GraphicFrame>(table);
        Assert.AreEqual(ShapeKind.Table, table.Kind);
        Assert.AreEqual(TableUri, table.GraphicDataUri);
        Assert.AreEqual(StrictTableUri, new Table(StrictTableUri).GraphicDataUri);
    }

    [TestMethod]
    public void Table_OnASlide_TakesPartInTheShapeTree()
    {
        using Presentation presentation = NewPresentation();

        Table table = AddTable(presentation, 2, 2);

        Assert.AreSame(table, Assert.ContainsSingle(presentation.Slides[0].Shapes.Descendants()));
        Assert.AreSame(presentation, table[1, 1].Presentation);
        Assert.AreSame(presentation, table.Columns[1].Presentation);
        AssertGrid(table, 2, 2);
    }

    [TestMethod]
    public void NewTable_RefusesAnEmptyGrid_AndInvalidSizes()
    {
        Assert.AreEqual("columnWidths", Assert.ThrowsExactly<ArgumentException>(() => new Table([], Lengths(1, 1))).ParamName);
        Assert.AreEqual("rowHeights", Assert.ThrowsExactly<ArgumentException>(() => new Table(Lengths(1, 1), [])).ParamName);
        Assert.AreEqual("columnWidths", Assert.ThrowsExactly<ArgumentNullException>(() => new Table(null!, Lengths(1, 1))).ParamName);
        Assert.AreEqual("rowHeights", Assert.ThrowsExactly<ArgumentNullException>(() => new Table(Lengths(1, 1), null!)).ParamName);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Table([Emu(-1)], Lengths(1, 1)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Table(Lengths(1, 1), [Emu(MaxCoordinate + 1)]));
    }

    [TestMethod]
    public void AReader_BuildsTheTable_ColumnsFirstThenRows()
    {
        var table = new Table();
        AssertGrid(table, 0, 0);

        table.Columns.AttachLastForRead(new TableColumn(Emu(10)) { ColumnId = 7 });
        table.Columns.AttachLastForRead(new TableColumn(Emu(20)) { ColumnId = uint.MaxValue });
        var row = new TableRow(Emu(30)) { RowId = 9 };
        row.CellList.AttachLastForRead(new TableCell { CellId = "first" });
        row.CellList.AttachLastForRead(new TableCell());
        table.Rows.AttachLastForRead(row);

        AssertGrid(table, 1, 2);
        Assert.AreEqual(7u, table.Columns[0].ColumnId);
        Assert.AreEqual(uint.MaxValue, table.Columns[1].ColumnId);
        Assert.AreEqual(9u, table.Rows[0].RowId);
        Assert.AreEqual("first", table[0, 0].CellId);
    }

    // ---- Indexes ----

    [TestMethod]
    [DataRow(-1, 0, "row")]
    [DataRow(2, 0, "row")]
    [DataRow(int.MaxValue, 0, "row")]
    [DataRow(0, -1, "column")]
    [DataRow(0, 3, "column")]
    [DataRow(1, int.MinValue, "column")]
    [DataRow(2, 3, "row")]
    public void Indexer_OutsideTheGrid_NamesTheWrongIndex(int row, int column, string parameter)
    {
        Table table = NewTable(2, 3);

        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table[row, column]);

        Assert.AreEqual(parameter, exception.ParamName);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(2)]
    public void TheLists_RefuseAnIndexOutsideThem(int index)
    {
        Table table = NewTable(2, 2);

        Assert.AreEqual("index", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.Rows[index]).ParamName);
        Assert.AreEqual("index", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.Columns[index]).ParamName);
        Assert.AreEqual("index", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.Rows[0].Cells[index]).ParamName);
        Assert.AreEqual("index", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.Columns[0].Cells[index]).ParamName);
    }

    [TestMethod]
    public void AnEmptyTable_HasNoValidIndex()
    {
        Assert.AreEqual("row", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Table()[0, 0]).ParamName);
    }

    [TestMethod]
    public void RemovedItems_HaveNoIndex_AndARowKeepsItsCells()
    {
        Table table = NewTable(2, 2);
        TableRow row = table.Rows[0];
        TableColumn column = table.Columns[1];
        TableCell cell = row.Cells[1];

        _ = table.Rows.DetachAt(0);
        DeleteColumn(table, 1);

        AssertGrid(table, 1, 1);
        Assert.AreEqual(-1, row.Index);
        Assert.AreEqual(-1, cell.RowIndex);
        Assert.AreEqual(1, cell.ColumnIndex);
        Assert.HasCount(2, row.Cells);
        Assert.AreEqual(-1, column.Index);
        Assert.IsEmpty(column.Cells);
        Assert.AreEqual("index", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => column.Cells[0]).ParamName);
        Assert.AreEqual(-1, new TableCell().ColumnIndex);
        Assert.AreEqual(-1, new TableCell().RowIndex);
    }

    [TestMethod]
    public void EveryStructuralEdit_KeepsTheIndexes()
    {
        Table table = NewTable(4, 4);

        _ = table.Rows.MoveItem(0, 3);
        AssertGrid(table, 4, 4);
        _ = table.Rows.MoveItem(2, 1);
        AssertGrid(table, 4, 4);
        table.Rows.AttachAt(1, new TableRow(Emu(1), 4));
        AssertGrid(table, 5, 4);
        table.Rows.AttachRangeAt(2, [new TableRow(Emu(2), 4), new TableRow(Emu(3), 4)]);
        AssertGrid(table, 7, 4);
        _ = table.Rows.ReplaceAt(3, new TableRow(Emu(4), 4));
        AssertGrid(table, 7, 4);
        InsertColumn(table, 0, Emu(5));
        AssertGrid(table, 7, 5);
        DeleteColumn(table, 2);
        AssertGrid(table, 7, 4);
        table.Rows.DetachAll();
        AssertGrid(table, 0, 4);
    }

    [TestMethod]
    public void ColumnCells_FollowTheTable_AndAnEnumerationDuringAChangeThrows()
    {
        Table table = NewTable(2, 2);
        IReadOnlyList<TableCell> cells = table.Columns[1].Cells;
        Assert.AreSame(cells, table.Columns[1].Cells);
        CollectionAssert.AreEqual(new[] { table[0, 1], table[1, 1] }, cells.ToArray());

        InsertColumn(table, 0, Emu(1));
        CollectionAssert.AreEqual(new[] { table[0, 2], table[1, 2] }, cells.ToArray());

        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            foreach (TableCell _ in cells)
            {
                InsertColumn(table, 0, Emu(1));
            }
        });
        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            foreach (TableCell _ in cells)
            {
                table.Rows.DetachAll();
            }
        });
    }

    // ---- Options, background and effects ----

    [TestMethod]
    [DataRow(nameof(TableOptions.FirstRow), 0)]
    [DataRow(nameof(TableOptions.FirstColumn), 1)]
    [DataRow(nameof(TableOptions.LastRow), 2)]
    [DataRow(nameof(TableOptions.LastColumn), 3)]
    [DataRow(nameof(TableOptions.BandedRows), 4)]
    [DataRow(nameof(TableOptions.BandedColumns), 5)]
    [DataRow(nameof(TableOptions.RightToLeft), 6)]
    public void EachOption_IsItsOwnFlag(string name, int position)
    {
        bool[] flags = new bool[7];
        flags[position] = true;
        var options = new TableOptions(flags[0], flags[1], flags[2], flags[3], flags[4], flags[5], flags[6]);
        Table table = NewTable(1, 1);

        table.Options = options;

        PropertyInfo[] on = typeof(TableOptions).GetProperties().Where(property => (bool)property.GetValue(table.Options)!).ToArray();
        Assert.AreEqual(name, Assert.ContainsSingle(on).Name);
        Assert.HasCount(7, typeof(TableOptions).GetProperties());
    }

    [TestMethod]
    public void SettingAProperty_IsOneChange_AndAnEqualValueIsNone()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 1, 1);

        void AssertOneChange(Action set)
        {
            long version = presentation.Version;
            set();
            Assert.AreEqual(version + 1, presentation.Version);
            set();
            Assert.AreEqual(version + 1, presentation.Version);
        }

        AssertOneChange(() => table.Options = new TableOptions { FirstRow = true, BandedRows = true });
        AssertOneChange(() => table.Background = Fill.None);
        AssertOneChange(() => table.Effects = EffectList.Empty);
        AssertOneChange(() => table.Columns[0].Width = Emu(123));
        AssertOneChange(() => table.Rows[0].Height = Emu(456));
        AssertOneChange(() => table.Columns[0].ColumnId = 1);
        AssertOneChange(() => table.Rows[0].RowId = 2);
        AssertOneChange(() => table[0, 0].CellId = "c");
        AssertOneChange(() => table.Background = null);
        Assert.AreSame(EffectList.Empty, table.Effects);
        Assert.IsNull(table.Background);
    }

    [TestMethod]
    public void ADeclaredNoFill_IsNotAnAbsentBackground()
    {
        Table table = NewTable(1, 1);

        table.Background = Fill.None;

        Assert.AreEqual(Fill.None, table.Background);
        Assert.IsNotNull(table.Background);
    }

    [TestMethod]
    [DataRow(-1L)]
    [DataRow(MaxCoordinate + 1)]
    public void WidthAndHeight_OutsideTheRange_ChangeNothing(long emu)
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 1, 1);
        long version = presentation.Version;

        Assert.AreEqual("value", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.Columns[0].Width = Emu(emu)).ParamName);
        Assert.AreEqual("value", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.Rows[0].Height = Emu(emu)).ParamName);

        Assert.AreEqual(Emu(1000), table.Columns[0].Width);
        Assert.AreEqual(Emu(500), table.Rows[0].Height);
        Assert.AreEqual(version, presentation.Version);
        table.Columns[0].Width = Emu(0);
        table.Rows[0].Height = Emu(MaxCoordinate);
        Assert.AreEqual(Emu(0), table.Columns[0].Width);
        Assert.AreEqual(Emu(MaxCoordinate), table.Rows[0].Height);
    }

    // An image that only a table uses must count as used, or the collection would let a caller remove it (FR-IMG-047, FR-IMG-048).
    [TestMethod]
    [Requirement("FR-IMG-047")]
    public void ImagesOfTheBackgroundAndTheEffects_AreUsesOfTheTable()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 1, 1);
        PresentationImage image = presentation.Images.Add(Png(3));
        PresentationImage other = presentation.Images.Add(Png(5));
        table.Background = new PictureFill(new Blip(image.Reference));
        var expected = new ImageUsage(table, ImageUsageKind.ShapeFill, ImageUsageRole.Image);

        Assert.AreEqual(expected, Assert.ContainsSingle(image.Usages));
        Assert.IsFalse(presentation.Images.Remove(image));

        table.Effects = EffectList.Empty with { FillOverlay = new FillOverlay(new PictureFill(new Blip(image.Reference)), BlendMode.Over) };
        Assert.HasCount(2, image.Usages);
        table.Background = null;
        Assert.AreEqual(expected, Assert.ContainsSingle(image.Usages));

        presentation.Images.ReplaceEverywhere(image, other);

        Assert.IsEmpty(image.Usages);
        Assert.AreEqual(expected, Assert.ContainsSingle(other.Usages));
        Assert.IsNull(table.Background);

        table.Background = new PictureFill(new Blip(other.Reference));
        presentation.Images.ReplaceEverywhere(other, image);
        Assert.HasCount(2, image.Usages);
        Assert.IsEmpty(other.Usages);
    }

    // ---- The grid invariant ----

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(3)]
    public void ARowOfAnotherLength_IsRefused_AndNothingChanges(int cells)
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 2, 2);
        var dump = new ModelStateDump();
        string before = dump.Dump(presentation);
        long version = presentation.Version;
        var row = new TableRow(Emu(1), cells);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => table.Rows.AttachLast(row));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => table.Rows.AttachLastForRead(row));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => table.Rows.AttachRangeAt(0, [new TableRow(Emu(1), 2), row]));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => table.Rows.ReplaceAt(0, row));

        ModelStateDump.AssertSame(before, dump.Dump(presentation));
        Assert.AreEqual(version, presentation.Version);
        Assert.IsNull(row.Parent);
        AssertGrid(table, 2, 2);
    }

    [TestMethod]
    public void ARowOfAnotherTable_IsRefused()
    {
        Table first = NewTable(2, 2);
        Table second = NewTable(2, 2);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => second.Rows.AttachLast(first.Rows[0]));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => second.Rows[0].CellList.AttachLast(first[0, 0]));

        AssertGrid(first, 2, 2);
        AssertGrid(second, 2, 2);
    }

    [TestMethod]
    public void AColumnEdit_IsOneChange()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 3, 2);
        long version = presentation.Version;

        InsertColumn(table, 1, Emu(9));
        Assert.AreEqual(version + 1, presentation.Version);
        DeleteColumn(table, 0);
        Assert.AreEqual(version + 2, presentation.Version);

        AssertGrid(table, 3, 2);
        Assert.AreEqual(Emu(9), table.Columns[0].Width);
    }

    [TestMethod]
    public void Rollback_RestoresTheGrid()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 3, 3);
        table[1, 1].PreservedTextBody = TextBody("kept");
        var dump = new ModelStateDump();
        string before = dump.Dump(presentation);

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            table.Options = new TableOptions { RightToLeft = true };
            table.Background = Fill.None;
            table.Effects = EffectList.Empty;
            table.Columns[2].Width = Emu(1);
            table.Rows[2].Height = Emu(2);
            table[2, 2].CellId = "x";
            table[1, 1].PreservedTextBody = TextBody("replaced");
            InsertColumn(table, 1, Emu(3));
            DeleteColumn(table, 0);
            _ = table.Rows.MoveItem(0, 2);
            _ = table.Rows.DetachAt(1);
            table.Rows.AttachAt(0, new TableRow(Emu(4), 3));
            _ = table.Rows.ReplaceAt(1, new TableRow(Emu(5), 3));
            AssertGrid(table, 3, 3);
            Assert.IsTrue(transaction.IsReversible);
            transaction.Rollback();
        }

        ModelStateDump.AssertSame(before, dump.Dump(presentation));
        AssertGrid(table, 3, 3);
    }

    // The row leaves after the column and before its own cells would: while the undo puts it back, its length is not the number of columns.
    [TestMethod]
    public void Rollback_OfARowRemovedInTheMiddleOfAColumnEdit_RestoresTheGrid()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 2, 2);
        var dump = new ModelStateDump();
        string before = dump.Dump(presentation);

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            using (ChangeBatch.Begin(table))
            {
                _ = table.Columns.DetachAt(0);
                _ = table.Rows.DetachAt(0);
                _ = table.Rows[0].CellList.DetachAt(0);
            }

            AssertGrid(table, 1, 1);
            transaction.Rollback();
        }

        ModelStateDump.AssertSame(before, dump.Dump(presentation));
        AssertGrid(table, 2, 2);
    }

    [TestMethod]
    public void UndoAndRedo_KeepTheGrid()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 2, 3);
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);
        (Action Edit, int Rows, int Columns)[] edits =
        [
            (() => InsertColumn(table, 1, Emu(7)), 2, 4),
            (() => DeleteColumn(table, 3), 2, 3),
            (() => table.Rows.AttachAt(1, new TableRow(Emu(8), 3)), 3, 3),
            (() => table.Rows.MoveItem(2, 0), 3, 3),
            (() => table.Rows.DetachAt(1), 2, 3),
            (() => table.Rows.ReplaceAt(0, new TableRow(Emu(9), 3)), 2, 3),
            (() => table.Rows.DetachAll(), 0, 3),
            (() => table.Options = new TableOptions { LastColumn = true }, 0, 3),
        ];
        var dump = new ModelStateDump();
        var states = new List<(string Dump, int Rows, int Columns)> { (dump.Dump(presentation), 2, 3) };
        foreach ((Action edit, int rows, int columns) in edits)
        {
            edit();
            AssertGrid(table, rows, columns);
            states.Add((dump.Dump(presentation), rows, columns));
        }

        for (int i = edits.Length - 1; i >= 0; i--)
        {
            Assert.IsNotNull(history.Undo());
            ModelStateDump.AssertSame(states[i].Dump, dump.Dump(presentation));
            AssertGrid(table, states[i].Rows, states[i].Columns);
        }

        for (int i = 1; i <= edits.Length; i++)
        {
            Assert.IsNotNull(history.Redo());
            ModelStateDump.AssertSame(states[i].Dump, dump.Dump(presentation));
            AssertGrid(table, states[i].Rows, states[i].Columns);
        }
    }

    // ---- Preserved content ----

    [TestMethod]
    public void TheTextBodyOfACell_IsKeptAsAPayload_AndReplacedAsOneChange()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 1, 2);
        TableCell cell = table[0, 0];
        PreservedPayload other = Element("other", PreservedAnchor.AfterChild(0));
        PreservedPayload first = TextBody("first");
        PreservedPayload second = TextBody("second", StrictDrawingMl);
        cell.Preserved.Add(other);
        cell.Preserved.Add(first);

        Assert.AreSame(first, cell.PreservedTextBody);
        Assert.IsNull(table[0, 1].PreservedTextBody);

        long version = presentation.Version;
        cell.PreservedTextBody = second;

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreSame(second, cell.PreservedTextBody);
        CollectionAssert.AreEquivalent(new[] { other, second }, cell.Preserved.ToArray());

        cell.PreservedTextBody = second;
        Assert.AreEqual(version + 1, presentation.Version);
        _ = Assert.ThrowsExactly<ArgumentException>(() => cell.PreservedTextBody = other);
        Assert.AreSame(second, cell.PreservedTextBody);

        cell.PreservedTextBody = null;
        Assert.IsNull(cell.PreservedTextBody);
        Assert.AreSame(other, Assert.ContainsSingle(cell.Preserved));
    }

    [TestMethod]
    public void AChangeOfTheGrid_MovesTheAnchorsOfTheRow_ButNotOfTheFrame()
    {
        Table table = NewTable(2, 2);
        var anchor = PreservedAnchor.AfterChild(1);
        table.Preserved.Add(Element("frame", anchor));
        table.Rows[0].Preserved.Add(Element("row", anchor));

        InsertColumn(table, 0, Emu(1));
        table.Rows.AttachAt(0, new TableRow(Emu(1), 3));

        Assert.AreEqual(anchor, table.Preserved[0].Anchor);
        Assert.AreEqual(PreservedAnchor.AfterChild(2), table.Rows[1].Preserved[0].Anchor);
    }

    // ---- API shape ----

    [TestMethod]
    public void TheGridTypes_HaveNoPublicConstructorsOrMutators()
    {
        Type[] types = [typeof(Table), typeof(TableColumn), typeof(TableRow), typeof(TableCell), typeof(TableColumnCollection), typeof(TableRowCollection)];
        string[] mutators = ["Add", "AddRange", "Insert", "InsertAt", "Remove", "RemoveAt", "Clear", "Move"];
        foreach (Type type in types)
        {
            Assert.IsTrue(type.IsPublic && type.IsSealed, type.Name);
            Assert.IsEmpty(type.GetConstructors(), type.Name);
            Assert.IsEmpty(type.GetMethods().Where(method => mutators.Contains(method.Name)).ToArray(), type.Name);
        }

        Assert.IsTrue(typeof(TableOptions).GetProperties().All(static property =>
            property.SetMethod!.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(System.Runtime.CompilerServices.IsExternalInit))));
    }

    [TestMethod]
    public void DiagnosticNames_GiveThePosition()
    {
        Table table = NewTable(2, 3);

        Assert.AreEqual("TableCell r1c2", table[1, 2].DiagnosticName);
        Assert.AreEqual("TableRow 1", table.Rows[1].DiagnosticName);
        Assert.AreEqual("TableColumn 2", table.Columns[2].DiagnosticName);
        Assert.AreEqual("TableCell", new TableCell().DiagnosticName);
        Assert.AreEqual("TableRow", new TableRow(default).DiagnosticName);
        Assert.AreEqual("TableColumn", new TableColumn(default).DiagnosticName);
    }
}
