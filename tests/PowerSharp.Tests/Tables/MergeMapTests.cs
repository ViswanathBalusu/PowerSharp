// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Transactions;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>
/// Tests of the merge representation (T13.01.02): the areas of spec 13 section 3.2 (rectangles with one origin and continuation flags by place), the lookup from
/// every covered position (FR-TBL-021), the damaged markup, and the map staying right through undo, redo, rollback and rows and columns that come and go inside
/// a <see cref="ChangeBatch"/> (FR-TBL-020, FR-TBL-029).
/// </summary>
/// <remarks>
/// The expected values come from the invariants of section 3.2 written out in the tests (the flags of a cell by its place in the area), not from the map.
/// The public merge and split operations are later tasks (S13.06); the tests merge through the internal map the way those operations will.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-020")]
[Requirement("FR-TBL-021")]
[Requirement("FR-TBL-029")]
[Requirement("IR-TBL-007")]
[Requirement("IR-TBL-003")]
public sealed class MergeMapTests
{
    // ---- Fixtures ----

    private static Table NewTable(int rows, int columns)
    {
        var widths = new Length[columns];
        Array.Fill(widths, new Length(1000));
        var heights = new Length[rows];
        Array.Fill(heights, new Length(500));
        return new Table(widths, heights);
    }

    private static Table AddTable(Presentation presentation, int rows, int columns)
    {
        Table table = NewTable(rows, columns);
        AddSlide(presentation).Shapes.Shapes.Add(table);
        return table;
    }

    private static void Merge(Table table, int row, int column, int rowSpan, int columnSpan)
    {
        MergeMap.SetArea(table, new TableRange(row, column, rowSpan, columnSpan));
    }

    // What every cell must declare when it lies at (r, c) of an area: the invariants of spec 13 section 3.2, written out.
    private static void AssertAreaMarkup(Table table, TableRange area)
    {
        for (int r = area.Row; r <= area.LastRow; r++)
        {
            for (int c = area.Column; c <= area.LastColumn; c++)
            {
                TableCell cell = table[r, c];
                bool origin = r == area.Row && c == area.Column;
                Assert.AreEqual(origin, cell.IsMergeOrigin, "origin r" + r + "c" + c);
                Assert.AreEqual(c > area.Column, cell.IsHorizontalContinuation, "hMerge r" + r + "c" + c);
                Assert.AreEqual(r > area.Row, cell.IsVerticalContinuation, "vMerge r" + r + "c" + c);
                Assert.AreEqual(origin ? area.RowSpan : 1, cell.RowSpan, "rowSpan r" + r + "c" + c);
                Assert.AreEqual(origin ? area.ColumnSpan : 1, cell.ColumnSpan, "gridSpan r" + r + "c" + c);
                Assert.AreSame(table[area.Row, area.Column], cell.MergeOrigin, "origin of r" + r + "c" + c);
                Assert.AreEqual(area, table.GetMergeArea(r, c), "area of r" + r + "c" + c);
            }
        }
    }

    // Every position that no area covers is a plain cell.
    private static void AssertPlain(Table table, params TableRange[] areas)
    {
        for (int r = 0; r < table.Rows.Count; r++)
        {
            for (int c = 0; c < table.Columns.Count; c++)
            {
                if (areas.Any(area => area.Contains(r, c)))
                {
                    continue;
                }

                TableCell cell = table[r, c];
                Assert.IsNull(table.GetMergeArea(r, c), "area of r" + r + "c" + c);
                Assert.IsFalse(cell.IsMergeOrigin);
                Assert.IsFalse(cell.IsHorizontalContinuation);
                Assert.IsFalse(cell.IsVerticalContinuation);
                Assert.AreEqual(1, cell.RowSpan);
                Assert.AreEqual(1, cell.ColumnSpan);
                Assert.AreSame(cell, cell.MergeOrigin);
            }
        }
    }

    // The positions of every merge state of the table, as text: the dump that a rollback and an undo must bring back.
    private static string Markup(Table table)
    {
        var builder = new System.Text.StringBuilder();
        for (int r = 0; r < table.Rows.Count; r++)
        {
            for (int c = 0; c < table.Columns.Count; c++)
            {
                TableCell cell = table[r, c];
                builder.Append(cell.RowSpan).Append('x').Append(cell.ColumnSpan).Append(cell.IsHorizontalContinuation ? 'h' : '-').Append(cell.IsVerticalContinuation ? 'v' : '-').Append(' ');
            }

            builder.Append('|');
        }

        return builder.ToString();
    }

    private static PreservedPayload TextBody(string text)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            "http://schemas.openxmlformats.org/drawingml/2006/main",
            "txBody",
            "<a:txBody xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><a:p><a:r><a:t>" + text + "</a:t></a:r></a:p></a:txBody>",
            "a");
    }

    private static void SetRaw(Table table, int row, int column, int rowSpan, int columnSpan, bool horizontal, bool vertical)
    {
        _ = table[row, column].SetMergeState(new CellMergeState(rowSpan, columnSpan, horizontal, vertical));
    }

    private static void InsertColumn(Table table, int index)
    {
        table.Columns.AttachAt(index, new TableColumn(new Length(1000)));
        foreach (TableRow row in table.Rows)
        {
            row.CellList.AttachAt(index, new TableCell());
        }
    }

    private static void DeleteColumn(Table table, int index)
    {
        _ = table.Columns.DetachAt(index);
        foreach (TableRow row in table.Rows)
        {
            _ = row.CellList.DetachAt(index);
        }
    }

    // ---- TableRange ----

    [TestMethod]
    public void TableRange_KeepsItsMembers_AndIsAValue()
    {
        var range = new TableRange(2, 3, 4, 5);

        (int row, int column, int rowSpan, int columnSpan) = range;

        Assert.AreEqual((2, 3, 4, 5), (row, column, rowSpan, columnSpan));
        Assert.AreEqual((2, 3, 4, 5), (range.Row, range.Column, range.RowSpan, range.ColumnSpan));
        Assert.AreEqual(5, range.LastRow);
        Assert.AreEqual(7, range.LastColumn);
        Assert.AreEqual(20L, range.CellCount);
        Assert.AreEqual(new TableRange(2, 3, 4, 5), range);
        Assert.AreNotEqual(new TableRange(2, 3, 4, 6), range);
        Assert.AreEqual(new TableRange(2, 3, 4, 5).GetHashCode(), range.GetHashCode());
        Assert.AreEqual(int.MaxValue - 1, new TableRange(int.MaxValue - 1, 0, 1, 1).Row);
    }

    [TestMethod]
    [DataRow(-1, 0, 1, 1, "row")]
    [DataRow(0, -1, 1, 1, "column")]
    [DataRow(0, 0, 0, 1, "rowSpan")]
    [DataRow(0, 0, 1, 0, "columnSpan")]
    [DataRow(0, 0, -3, 1, "rowSpan")]
    [DataRow(1, 0, int.MaxValue, 1, "rowSpan")]
    [DataRow(0, 2, 1, int.MaxValue, "columnSpan")]
    public void TableRange_RefusesWhatNoTableCanHave_NamingTheParameter(int row, int column, int rowSpan, int columnSpan, string parameter)
    {
        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TableRange(row, column, rowSpan, columnSpan));

        Assert.AreEqual(parameter, exception.ParamName);
    }

    [TestMethod]
    public void TableRange_Contains_AndIntersects()
    {
        var range = new TableRange(1, 1, 2, 3);

        Assert.IsTrue(range.Contains(1, 1));
        Assert.IsTrue(range.Contains(2, 3));
        Assert.IsFalse(range.Contains(0, 1));
        Assert.IsFalse(range.Contains(3, 1));
        Assert.IsFalse(range.Contains(1, 0));
        Assert.IsFalse(range.Contains(1, 4));
        Assert.IsTrue(range.Contains(range));
        Assert.IsTrue(range.Contains(new TableRange(2, 2, 1, 2)));
        Assert.IsFalse(range.Contains(new TableRange(0, 1, 2, 3)));
        Assert.IsFalse(range.Contains(new TableRange(1, 1, 3, 3)));
        Assert.IsTrue(range.IntersectsWith(new TableRange(2, 3, 5, 5)));
        Assert.IsTrue(new TableRange(2, 3, 5, 5).IntersectsWith(range));
        Assert.IsFalse(range.IntersectsWith(new TableRange(3, 1, 1, 1)));
        Assert.IsFalse(range.IntersectsWith(new TableRange(1, 4, 1, 1)));
        Assert.IsFalse(range.IntersectsWith(new TableRange(0, 0, 1, 9)));
    }

    [TestMethod]
    public void TheDefaultRange_CoversNothing()
    {
        TableRange none = default;

        Assert.IsFalse(none.Contains(0, 0));
        Assert.IsFalse(none.Contains(none));
        Assert.IsFalse(new TableRange(0, 0, 3, 3).Contains(none));
        Assert.IsFalse(none.IntersectsWith(new TableRange(0, 0, 3, 3)));
        Assert.IsFalse(new TableRange(0, 0, 3, 3).IntersectsWith(none));
        Assert.AreEqual(0L, none.CellCount);
    }

    // ---- Areas ----

    [TestMethod]
    [DataRow(1, 4, 0, 1)]
    [DataRow(2, 3, 1, 0)]
    public void ARowArea_HasTheOriginAndHorizontalContinuations(int rows, int columns, int row, int column)
    {
        Table table = NewTable(4, 5);
        var area = new TableRange(row, column, rows, columns);

        Merge(table, area.Row, area.Column, area.RowSpan, area.ColumnSpan);

        AssertAreaMarkup(table, area);
        AssertPlain(table, area);
    }

    [TestMethod]
    public void AOneByNArea_OnlyHasHorizontalContinuations()
    {
        Table table = NewTable(3, 5);

        Merge(table, 1, 1, 1, 4);

        AssertAreaMarkup(table, new TableRange(1, 1, 1, 4));
        for (int c = 2; c <= 4; c++)
        {
            Assert.IsTrue(table[1, c].IsHorizontalContinuation);
            Assert.IsFalse(table[1, c].IsVerticalContinuation);
        }

        AssertPlain(table, new TableRange(1, 1, 1, 4));
    }

    [TestMethod]
    public void ANByOneArea_OnlyHasVerticalContinuations()
    {
        Table table = NewTable(5, 3);

        Merge(table, 1, 2, 4, 1);

        AssertAreaMarkup(table, new TableRange(1, 2, 4, 1));
        for (int r = 2; r <= 4; r++)
        {
            Assert.IsTrue(table[r, 2].IsVerticalContinuation);
            Assert.IsFalse(table[r, 2].IsHorizontalContinuation);
        }

        AssertPlain(table, new TableRange(1, 2, 4, 1));
    }

    [TestMethod]
    public void ANByMArea_HasContinuationsInBothDirectionsInsideTheOriginRowAndColumn()
    {
        Table table = NewTable(5, 6);

        Merge(table, 1, 2, 3, 4);

        var area = new TableRange(1, 2, 3, 4);
        AssertAreaMarkup(table, area);
        AssertPlain(table, area);
        Assert.IsTrue(table[2, 3].IsHorizontalContinuation && table[2, 3].IsVerticalContinuation);
        Assert.IsTrue(table[1, 3].IsHorizontalContinuation && !table[1, 3].IsVerticalContinuation);
        Assert.IsTrue(!table[2, 2].IsHorizontalContinuation && table[2, 2].IsVerticalContinuation);
    }

    [TestMethod]
    public void TheWholeGrid_AndTheLastCorner_AreAreas()
    {
        Table whole = NewTable(3, 4);
        Merge(whole, 0, 0, 3, 4);
        AssertAreaMarkup(whole, new TableRange(0, 0, 3, 4));

        Table corner = NewTable(3, 4);
        Merge(corner, 1, 2, 2, 2);
        AssertAreaMarkup(corner, new TableRange(1, 2, 2, 2));
        AssertPlain(corner, new TableRange(1, 2, 2, 2));
    }

    [TestMethod]
    public void NeighbouringAreas_AreSeparate()
    {
        Table table = NewTable(4, 6);
        var left = new TableRange(0, 0, 2, 3);
        var right = new TableRange(0, 3, 2, 3);
        var below = new TableRange(2, 0, 2, 6);

        Merge(table, left.Row, left.Column, left.RowSpan, left.ColumnSpan);
        Merge(table, right.Row, right.Column, right.RowSpan, right.ColumnSpan);
        Merge(table, below.Row, below.Column, below.RowSpan, below.ColumnSpan);

        AssertAreaMarkup(table, left);
        AssertAreaMarkup(table, right);
        AssertAreaMarkup(table, below);
        var map = MergeMap.Build(table);
        Assert.IsTrue(map.IsConsistent);
        CollectionAssert.AreEqual(new[] { left, right, below }, map.Areas.ToArray());
    }

    [TestMethod]
    public void TheLookup_FromEveryPosition_AgreesWithAnIndependentGrid()
    {
        Table table = NewTable(6, 7);
        TableRange[] areas = [new(0, 0, 1, 7), new(1, 0, 3, 1), new(1, 1, 2, 2), new(1, 5, 4, 2), new(5, 2, 1, 3)];
        foreach (TableRange area in areas)
        {
            Merge(table, area.Row, area.Column, area.RowSpan, area.ColumnSpan);
        }

        // The expected area of each position, painted without the map.
        var expected = new TableRange?[6, 7];
        foreach (TableRange area in areas)
        {
            for (int r = area.Row; r <= area.LastRow; r++)
            {
                for (int c = area.Column; c <= area.LastColumn; c++)
                {
                    Assert.IsNull(expected[r, c], "The test areas overlap.");
                    expected[r, c] = area;
                }
            }
        }

        var map = MergeMap.Build(table);
        for (int r = 0; r < 6; r++)
        {
            for (int c = 0; c < 7; c++)
            {
                Assert.AreEqual(expected[r, c], table.GetMergeArea(r, c), "GetMergeArea r" + r + "c" + c);
                Assert.AreEqual(expected[r, c], map.AreaAt(r, c), "AreaAt r" + r + "c" + c);
                Assert.AreEqual(expected[r, c], MergeMap.Find(table, r, c), "Find r" + r + "c" + c);
            }
        }

        Assert.IsTrue(map.IsConsistent);
        Assert.AreEqual(6, map.RowCount);
        Assert.AreEqual(7, map.ColumnCount);
        CollectionAssert.AreEqual(new TableRange[] { new(0, 0, 1, 7), new(1, 0, 3, 1), new(1, 1, 2, 2), new(1, 5, 4, 2), new(5, 2, 1, 3) }, map.Areas.ToArray());
    }

    [TestMethod]
    [DataRow(-1, 0, "row")]
    [DataRow(3, 0, "row")]
    [DataRow(0, -1, "column")]
    [DataRow(0, 4, "column")]
    [DataRow(int.MaxValue, 0, "row")]
    public void GetMergeArea_OutsideTheGrid_NamesTheWrongIndex(int row, int column, string parameter)
    {
        Table table = NewTable(3, 4);

        Assert.AreEqual(parameter, Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.GetMergeArea(row, column)).ParamName);
        Assert.AreEqual(parameter, Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MergeMap.Build(table).AreaAt(row, column)).ParamName);
        Assert.AreEqual("row", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Table().GetMergeArea(0, 0)).ParamName);
    }

    [TestMethod]
    public void ANewTable_HasNoAreas()
    {
        Table table = NewTable(3, 3);

        AssertPlain(table);
        var map = MergeMap.Build(table);
        Assert.IsEmpty(map.Areas);
        Assert.IsTrue(map.IsConsistent);
        Assert.AreEqual(default(CellMergeState), table[0, 0].MergeState);
        Assert.IsEmpty(MergeMap.Build(new Table()).Areas);
    }

    // ---- What a merge touches ----

    [TestMethod]
    public void AMerge_KeepsTheFormatAndTheTextOfEveryCell()
    {
        Table table = NewTable(3, 3);
        var area = new TableRange(0, 0, 2, 2);
        for (int r = 0; r < 2; r++)
        {
            for (int c = 0; c < 2; c++)
            {
                table[r, c].Format.Fill = Fill.Solid(ColorSpec.FromSrgb((byte)(0x10 * (r + 1)), (byte)(0x20 * (c + 1)), 0x30));
                table[r, c].Format.MarginLeft = new Length(100 + (r * 2) + c);
                table[r, c].CellId = "c" + r + c;
                table[r, c].PreservedTextBody = TextBody("t" + r + c);
            }
        }

        string before = FormatsOf(table);

        Merge(table, area.Row, area.Column, area.RowSpan, area.ColumnSpan);
        Assert.AreEqual(before, FormatsOf(table));
        AssertAreaMarkup(table, area);

        Assert.AreEqual(area, MergeMap.ClearArea(table, 1, 1));
        Assert.AreEqual(before, FormatsOf(table));
        AssertPlain(table);
    }

    private static string FormatsOf(Table table)
    {
        return string.Join(
            ';',
            table.Rows.SelectMany(static row => row.Cells).Select(static cell => cell.Format.Fill + "/" + cell.Format.MarginLeft + "/" + cell.CellId + "/" + (cell.PreservedTextBody?.GetHashCode() ?? 0)));
    }

    [TestMethod]
    public void TheContinuationFlag_HidesTheDeclaredSpans_ButTheMapKeepsThem()
    {
        Table table = NewTable(3, 3);

        SetRaw(table, 0, 1, 2, 3, horizontal: true, vertical: false);

        Assert.AreEqual(1, table[0, 1].RowSpan);
        Assert.AreEqual(1, table[0, 1].ColumnSpan);
        Assert.AreEqual(2, table[0, 1].MergeState.RowSpan);
        Assert.AreEqual(3, table[0, 1].MergeState.ColumnSpan);
        Assert.IsFalse(table[0, 1].IsMergeOrigin);
    }

    [TestMethod]
    public void AMergeState_RefusesSpansBelowOne()
    {
        Assert.AreEqual("rowSpan", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CellMergeState(0, 1, false, false)).ParamName);
        Assert.AreEqual("columnSpan", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CellMergeState(1, -1, false, false)).ParamName);
        Assert.AreEqual(int.MaxValue, new CellMergeState(int.MaxValue, int.MaxValue, false, false).RowSpan);
        Assert.AreEqual(1, default(CellMergeState).RowSpan);
        Assert.AreEqual(1, default(CellMergeState).ColumnSpan);
    }

    // ---- Merge and unmerge ----

    [TestMethod]
    public void SetArea_AbsorbsTheAreasInsideTheRange()
    {
        Table table = NewTable(4, 4);
        Merge(table, 1, 1, 1, 2);
        Merge(table, 2, 2, 2, 1);

        Merge(table, 0, 0, 4, 4);

        AssertAreaMarkup(table, new TableRange(0, 0, 4, 4));
        Assert.HasCount(1, MergeMap.Build(table).Areas);
    }

    [TestMethod]
    public void SetArea_AroundASmallerArea_KeepsTheMapConsistent()
    {
        Table table = NewTable(4, 4);
        Merge(table, 1, 1, 2, 2);

        Merge(table, 1, 1, 3, 3);

        AssertAreaMarkup(table, new TableRange(1, 1, 3, 3));
        Assert.IsTrue(MergeMap.Build(table).IsConsistent);
        AssertPlain(table, new TableRange(1, 1, 3, 3));
    }

    [TestMethod]
    [DataRow(0, 0, 2, 2, 1, 1, 2, 2)]
    [DataRow(1, 1, 2, 2, 0, 0, 2, 2)]
    [DataRow(0, 0, 1, 4, 0, 3, 3, 1)]
    [DataRow(0, 1, 4, 1, 1, 0, 1, 4)]
    [DataRow(0, 0, 3, 3, 1, 1, 1, 2)]
    public void SetArea_ThatPartlyOverlapsAnArea_IsRefused_AndNothingChanges(int r1, int c1, int h1, int w1, int r2, int c2, int h2, int w2)
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 4, 4);
        Merge(table, r1, c1, h1, w1);
        string markup = Markup(table);
        long version = presentation.Version;
        var dump = new ModelStateDump();
        string before = dump.Dump(presentation);

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => Merge(table, r2, c2, h2, w2));

        StringAssert.Contains(exception.Message, "overlaps the merged area at row " + r1 + ", column " + c1, StringComparison.Ordinal);
        Assert.AreEqual(markup, Markup(table));
        Assert.AreEqual(version, presentation.Version);
        ModelStateDump.AssertSame(before, dump.Dump(presentation));
    }

    [TestMethod]
    public void SetArea_ThatTouchesOnlyTheBorderOfAnArea_IsNotAnOverlap()
    {
        Table table = NewTable(4, 4);
        Merge(table, 0, 0, 2, 2);

        Merge(table, 0, 2, 2, 2);
        Merge(table, 2, 0, 2, 4);

        AssertAreaMarkup(table, new TableRange(0, 0, 2, 2));
        AssertAreaMarkup(table, new TableRange(0, 2, 2, 2));
        AssertAreaMarkup(table, new TableRange(2, 0, 2, 4));
    }

    [TestMethod]
    public void SetArea_RefusesARangeOutsideTheGridOrOfOneCell()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 3, 3);
        long version = presentation.Version;

        Assert.AreEqual("range", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Merge(table, 2, 0, 2, 2)).ParamName);
        Assert.AreEqual("range", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Merge(table, 0, 2, 2, 2)).ParamName);
        Assert.AreEqual("range", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Merge(table, 1, 1, 1, 1)).ParamName);
        Assert.AreEqual("range", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MergeMap.SetArea(table, default)).ParamName);
        Assert.AreEqual("table", Assert.ThrowsExactly<ArgumentNullException>(() => MergeMap.SetArea(null!, new TableRange(0, 0, 2, 2))).ParamName);

        Assert.AreEqual(version, presentation.Version);
        AssertPlain(table);
    }

    [TestMethod]
    public void ClearArea_ReturnsTheArea_FromAnyPositionOfIt_AndIgnoresPlainCells()
    {
        Table table = NewTable(4, 4);
        Merge(table, 1, 1, 2, 3);

        Assert.IsNull(MergeMap.ClearArea(table, 0, 0));
        Assert.IsNull(MergeMap.ClearArea(table, 9, 9));
        Assert.AreEqual(new TableRange(1, 1, 2, 3), MergeMap.ClearArea(table, 2, 3));

        AssertPlain(table);
        Assert.IsNull(MergeMap.ClearArea(table, 2, 3));
    }

    [TestMethod]
    public void AMerge_IsOneChange_AndTheSameMergeAgainIsNone()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 5, 5);
        long version = presentation.Version;

        Merge(table, 0, 0, 5, 5);
        Assert.AreEqual(version + 1, presentation.Version);

        Merge(table, 0, 0, 5, 5);
        Assert.AreEqual(version + 1, presentation.Version);

        _ = MergeMap.ClearArea(table, 0, 0);
        Assert.AreEqual(version + 2, presentation.Version);
    }

    // ---- Undo, redo and rollback ----

    [TestMethod]
    public void Rollback_RestoresTheMerges()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 4, 4);
        Merge(table, 0, 0, 2, 2);
        string markup = Markup(table);
        var dump = new ModelStateDump();
        string before = dump.Dump(presentation);

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            _ = MergeMap.ClearArea(table, 0, 0);
            Merge(table, 1, 0, 3, 4);
            Merge(table, 0, 0, 1, 4);
            Assert.AreNotEqual(markup, Markup(table));
            Assert.IsTrue(transaction.IsReversible);
            transaction.Rollback();
        }

        Assert.AreEqual(markup, Markup(table));
        ModelStateDump.AssertSame(before, dump.Dump(presentation));
        AssertAreaMarkup(table, new TableRange(0, 0, 2, 2));
        AssertPlain(table, new TableRange(0, 0, 2, 2));
    }

    [TestMethod]
    public void UndoAndRedo_KeepTheMapRight()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 4, 5);
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);
        (Action Edit, TableRange[] Areas)[] edits =
        [
            (() => Merge(table, 0, 0, 1, 5), [new(0, 0, 1, 5)]),
            (() => Merge(table, 1, 0, 3, 2), [new(0, 0, 1, 5), new(1, 0, 3, 2)]),
            (() => Merge(table, 1, 3, 2, 2), [new(0, 0, 1, 5), new(1, 0, 3, 2), new(1, 3, 2, 2)]),
            (() => MergeMap.ClearArea(table, 2, 1), [new(0, 0, 1, 5), new(1, 3, 2, 2)]),
            (() => Merge(table, 0, 0, 4, 5), [new(0, 0, 4, 5)]),
        ];
        var states = new List<(string Markup, TableRange[] Areas)> { (Markup(table), []) };
        foreach ((Action edit, TableRange[] areas) in edits)
        {
            edit();
            AssertMap(table, areas);
            states.Add((Markup(table), areas));
        }

        for (int i = edits.Length - 1; i >= 0; i--)
        {
            Assert.IsNotNull(history.Undo());
            Assert.AreEqual(states[i].Markup, Markup(table));
            AssertMap(table, states[i].Areas);
        }

        for (int i = 1; i <= edits.Length; i++)
        {
            Assert.IsNotNull(history.Redo());
            Assert.AreEqual(states[i].Markup, Markup(table));
            AssertMap(table, states[i].Areas);
        }
    }

    private static void AssertMap(Table table, TableRange[] areas)
    {
        foreach (TableRange area in areas)
        {
            AssertAreaMarkup(table, area);
        }

        AssertPlain(table, areas);
        var map = MergeMap.Build(table);
        Assert.IsTrue(map.IsConsistent);
        CollectionAssert.AreEqual(areas, map.Areas.ToArray());
    }

    // ---- Rows and columns that come and go ----

    [TestMethod]
    public void AColumnInsertedInsideAnArea_WithItsSpansExtendedInTheSameBatch_KeepsTheMapRight()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 3, 4);
        Merge(table, 0, 1, 2, 2);
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);
        string before = Markup(table);
        long version = presentation.Version;

        using (ChangeBatch.Begin(table))
        {
            InsertColumn(table, 2);

            // The grid is complete again, the area is not: the lookups say so instead of guessing.
            Assert.IsFalse(MergeMap.Build(table).IsConsistent);
            Assert.IsNull(table.GetMergeArea(0, 1));

            // What the insert operation does: the area grows by one column and the new cells continue it.
            Merge(table, 0, 1, 2, 3);
        }

        Assert.AreEqual(version + 1, presentation.Version);
        AssertAreaMarkup(table, new TableRange(0, 1, 2, 3));
        AssertPlain(table, new TableRange(0, 1, 2, 3));
        Assert.IsTrue(MergeMap.Build(table).IsConsistent);

        Assert.IsNotNull(history.Undo());
        Assert.AreEqual(before, Markup(table));
        AssertAreaMarkup(table, new TableRange(0, 1, 2, 2));
        Assert.IsTrue(MergeMap.Build(table).IsConsistent);

        Assert.IsNotNull(history.Redo());
        AssertAreaMarkup(table, new TableRange(0, 1, 2, 3));
    }

    [TestMethod]
    public void AColumnDeletedFromAnArea_KeepsTheMapRightWhenTheSpansFollow()
    {
        Table table = NewTable(3, 5);
        Merge(table, 1, 2, 2, 3);

        // The area loses its last column: the cells go, the origin and the spans are rewritten by the delete operation.
        using (ChangeBatch.Begin(table))
        {
            DeleteColumn(table, 4);
            Assert.IsNull(table.GetMergeArea(1, 2));
            Merge(table, 1, 2, 2, 2);
        }

        AssertAreaMarkup(table, new TableRange(1, 2, 2, 2));
        AssertPlain(table, new TableRange(1, 2, 2, 2));

        // A column to the left of the area moves the whole area with it.
        InsertColumn(table, 0);
        AssertAreaMarkup(table, new TableRange(1, 3, 2, 2));
        DeleteColumn(table, 0);
        AssertAreaMarkup(table, new TableRange(1, 2, 2, 2));
    }

    [TestMethod]
    public void ARowMovedWithItsCells_TakesItsAreaPartsAlong()
    {
        Table table = NewTable(4, 3);
        Merge(table, 2, 0, 1, 3);

        _ = table.Rows.MoveItem(2, 0);

        AssertAreaMarkup(table, new TableRange(0, 0, 1, 3));
        AssertPlain(table, new TableRange(0, 0, 1, 3));
    }

    [TestMethod]
    public void AHalfEditedGrid_NeverMakesALookupThrow()
    {
        Table table = NewTable(3, 3);
        Merge(table, 0, 0, 3, 3);

        using (ChangeBatch.Begin(table))
        {
            // The column is there, its cells are not: the grid is shorter than the columns for a moment.
            table.Columns.AttachAt(3, new TableColumn(new Length(1)));

            Assert.IsNull(MergeMap.Find(table, 1, 3));
            Assert.AreEqual(new TableRange(0, 0, 3, 3), table.GetMergeArea(2, 2));
            Assert.IsTrue(MergeMap.Build(table).IsConsistent);
            Assert.AreSame(table[0, 0], table[2, 2].MergeOrigin);

            // A row that arrives with all its cells does not matter to the areas above it.
            table.Rows.AttachLastForRead(new TableRow(new Length(1), 4));
            Assert.AreEqual(new TableRange(0, 0, 3, 3), table.GetMergeArea(2, 2));
            _ = table.Rows.DetachAt(3);
            _ = table.Columns.DetachAt(3);

            // The columns went but the area still spans them: the area is broken, and the lookups say "not merged".
            _ = table.Columns.DetachAt(2);
            Assert.IsNull(MergeMap.Find(table, 0, 0));
            var map = MergeMap.Build(table);
            Assert.IsFalse(map.IsConsistent);
            Assert.AreEqual(MergeIssueKind.SpanBeyondGrid, map.Issues[0].Kind);
        }
    }

    [TestMethod]
    public void ACellOutsideATable_IsItsOwnOrigin()
    {
        var cell = new TableCell();
        _ = cell.SetMergeState(new CellMergeState(1, 1, true, true));
        Table table = NewTable(2, 2);
        Merge(table, 0, 0, 2, 2);
        TableRow detached = table.Rows.DetachAt(1);

        Assert.AreSame(cell, cell.MergeOrigin);
        Assert.IsTrue(detached.Cells[1].IsHorizontalContinuation);
        Assert.AreSame(detached.Cells[1], detached.Cells[1].MergeOrigin);
        Assert.AreEqual(-1, detached.Cells[1].RowIndex);
    }

    // ---- Damaged markup ----

    [TestMethod]
    public void ASpanBeyondTheGrid_IsNotAnArea_AndIsReported()
    {
        Table table = NewTable(3, 3);
        SetRaw(table, 1, 1, 1, 3, false, false);
        SetRaw(table, 0, 2, 4, 1, false, false);

        var map = MergeMap.Build(table);

        Assert.IsNull(table.GetMergeArea(1, 1));
        Assert.IsNull(table.GetMergeArea(0, 2));
        Assert.IsEmpty(map.Areas);
        CollectionAssert.AreEqual(
            new[] { new MergeIssue(0, 2, MergeIssueKind.SpanBeyondGrid), new MergeIssue(1, 1, MergeIssueKind.SpanBeyondGrid) },
            map.Issues.ToArray());
        Assert.IsFalse(map.IsConsistent);

        // The origin still declares its span (the repair on read clamps it); the continuation flags are not touched.
        Assert.AreEqual(3, table[1, 1].ColumnSpan);
        Assert.IsTrue(table[1, 1].IsMergeOrigin);
    }

    [TestMethod]
    public void ACoveredCellWithoutItsFlag_IsReportedAsMissing()
    {
        Table table = NewTable(3, 3);
        SetRaw(table, 0, 0, 2, 2, false, false);
        SetRaw(table, 0, 1, 1, 1, true, false);
        SetRaw(table, 1, 0, 1, 1, false, true);

        var map = MergeMap.Build(table);

        Assert.IsNull(table.GetMergeArea(0, 0));
        Assert.IsNull(table.GetMergeArea(0, 1));
        MergeIssue issue = map.Issues[0];
        Assert.AreEqual(new MergeIssue(1, 1, MergeIssueKind.MissingContinuationFlag), issue);
        CollectionAssert.Contains(map.Issues.ToArray(), new MergeIssue(0, 1, MergeIssueKind.OrphanContinuation));
        CollectionAssert.Contains(map.Issues.ToArray(), new MergeIssue(1, 0, MergeIssueKind.OrphanContinuation));

        // Giving the cell its flags makes the area whole: nothing else is wrong.
        SetRaw(table, 1, 1, 1, 1, true, true);
        Assert.IsTrue(MergeMap.Build(table).IsConsistent);
        Assert.AreEqual(new TableRange(0, 0, 2, 2), table.GetMergeArea(1, 1));
    }

    [TestMethod]
    public void AnOverlap_IsReportedAtTheCellThatBelongsToTheOtherArea()
    {
        Table table = NewTable(3, 4);
        Merge(table, 0, 0, 2, 2);
        Merge(table, 0, 2, 2, 2);

        // The first origin now claims a column of the second area.
        SetRaw(table, 0, 0, 2, 3, false, false);

        var map = MergeMap.Build(table);

        Assert.AreEqual(new MergeIssue(0, 2, MergeIssueKind.Overlap), map.Issues[0]);
        Assert.IsNull(table.GetMergeArea(0, 0));
        Assert.AreEqual(new TableRange(0, 2, 2, 2), table.GetMergeArea(1, 3));
        CollectionAssert.AreEqual(new[] { new TableRange(0, 2, 2, 2) }, map.Areas.ToArray());

        // Two origins that cover each other's origin cell.
        Table crossing = NewTable(3, 3);
        SetRaw(crossing, 1, 1, 1, 2, false, false);
        SetRaw(crossing, 0, 1, 2, 1, false, false);
        var crossed = MergeMap.Build(crossing);
        Assert.IsEmpty(crossed.Areas);
        Assert.AreEqual(new MergeIssue(1, 1, MergeIssueKind.Overlap), crossed.Issues[0]);
        Assert.AreEqual(new MergeIssue(1, 2, MergeIssueKind.MissingContinuationFlag), crossed.Issues[1]);
        Assert.IsNull(crossing.GetMergeArea(0, 1));
        Assert.IsNull(crossing.GetMergeArea(1, 1));
    }

    [TestMethod]
    public void AContinuationNoAreaCovers_IsAnOrphan_AndAnOrdinaryCellForTheLookup()
    {
        Table table = NewTable(3, 3);
        SetRaw(table, 1, 1, 1, 1, true, false);
        SetRaw(table, 2, 2, 1, 1, true, true);

        var map = MergeMap.Build(table);

        CollectionAssert.AreEqual(
            new[] { new MergeIssue(1, 1, MergeIssueKind.OrphanContinuation), new MergeIssue(2, 2, MergeIssueKind.OrphanContinuation) },
            map.Issues.ToArray());
        Assert.IsNull(table.GetMergeArea(1, 1));
        Assert.IsNull(table.GetMergeArea(2, 2));
        Assert.AreSame(table[1, 1], table[1, 1].MergeOrigin);
        Assert.AreSame(table[2, 2], table[2, 2].MergeOrigin);
    }

    // The same rule written as a plain scan, on random grids of random states: the snapshot and the single lookup must give what it gives.
    [TestMethod]
    public void SnapshotAndLookup_AgreeWithAPlainScan_OnRandomMarkup()
    {
        var random = new Random(13013);
        for (int round = 0; round < 300; round++)
        {
            int rows = random.Next(1, 6);
            int columns = random.Next(1, 6);
            Table table = NewTable(rows, columns);
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    int kind = random.Next(6);
                    int rowSpan = kind == 0 ? random.Next(1, 4) : 1;
                    int columnSpan = kind == 0 ? random.Next(1, 4) : 1;
                    SetRaw(table, r, c, rowSpan, columnSpan, kind == 1 || kind == 3, kind == 2 || kind == 3);
                }
            }

            var expected = new TableRange?[rows, columns];
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    TableCell origin = table[r, c];
                    if (origin.IsHorizontalContinuation || origin.IsVerticalContinuation || (origin.RowSpan == 1 && origin.ColumnSpan == 1))
                    {
                        continue;
                    }

                    bool fits = r + origin.RowSpan <= rows && c + origin.ColumnSpan <= columns;
                    bool exact = fits;
                    for (int rr = r; fits && rr < r + origin.RowSpan; rr++)
                    {
                        for (int cc = c; cc < c + origin.ColumnSpan; cc++)
                        {
                            bool isOrigin = rr == r && cc == c;
                            exact &= isOrigin || (table[rr, cc].IsHorizontalContinuation == (cc > c) && table[rr, cc].IsVerticalContinuation == (rr > r));
                        }
                    }

                    if (!exact)
                    {
                        continue;
                    }

                    var area = new TableRange(r, c, origin.RowSpan, origin.ColumnSpan);
                    for (int rr = r; rr <= area.LastRow; rr++)
                    {
                        for (int cc = c; cc <= area.LastColumn; cc++)
                        {
                            expected[rr, cc] ??= area;
                        }
                    }
                }
            }

            var map = MergeMap.Build(table);
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    Assert.AreEqual(expected[r, c], map.AreaAt(r, c), "round " + round + " AreaAt r" + r + "c" + c);
                    Assert.AreEqual(expected[r, c], table.GetMergeArea(r, c), "round " + round + " GetMergeArea r" + r + "c" + c);
                }
            }

            // Every flagged cell that no area covers is an orphan; a table without any defect has none.
            int orphans = map.Issues.Count(static issue => issue.Kind == MergeIssueKind.OrphanContinuation);
            int flagged = table.Rows.SelectMany(static row => row.Cells).Count(static cell => cell.IsHorizontalContinuation || cell.IsVerticalContinuation);
            int covered = 0;
            foreach (TableRange area in map.Areas)
            {
                covered += (int)area.CellCount - 1;
            }

            Assert.AreEqual(flagged - covered, orphans, "round " + round + " orphans");
        }
    }

    // ---- Merge state and the model ----

    [TestMethod]
    public void TheMergeState_IsOneJournaledChange_AndIsRolledBack()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 2, 2);
        var dump = new ModelStateDump();
        string before = dump.Dump(presentation);
        long version = presentation.Version;

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            Assert.IsTrue(table[0, 0].SetMergeState(new CellMergeState(2, 2, false, false)));
            Assert.IsFalse(table[0, 0].SetMergeState(new CellMergeState(2, 2, false, false)));
            Assert.AreEqual(version + 1, presentation.Version);
            transaction.Rollback();
        }

        ModelStateDump.AssertSame(before, dump.Dump(presentation));
        Assert.IsFalse(table[0, 0].IsMergeOrigin);
    }

    [TestMethod]
    public void TheMergeTypes_AreValuesAndInternalMachinery_WithNoPublicOperationYet()
    {
        Assert.IsTrue(typeof(TableRange).IsValueType);
        Assert.IsTrue(typeof(TableRange).IsPublic);
        Assert.IsTrue(typeof(MergeMap).IsSealed);
        Assert.IsFalse(typeof(MergeMap).IsPublic);
        Assert.IsFalse(typeof(Table).GetMethods().Any(static method => method.Name is "MergeCells" or "SplitCell" or "SplitCellAt" or "Unmerge"));
    }
}
