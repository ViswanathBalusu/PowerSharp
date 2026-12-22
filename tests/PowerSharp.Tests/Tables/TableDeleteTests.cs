// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.History;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;
using FormatSource = PowerSharp.Tables.FormatSource;

namespace PowerSharp.Tests.Tables;

/// <summary>Deleting rows and columns (FR-TBL-105, FR-TBL-106), and random sequences of all structural edits with undo and redo (FR-TBL-110).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-105")]
[Requirement("FR-TBL-106")]
[Requirement("FR-TBL-110")]
public sealed class TableDeleteTests
{
    [TestMethod]
    public void DeleteRows_OriginRow_MovesTheOriginWithItsText()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 4, 3);
        Merge(table, 1, 0, 3, 2);
        TableCell origin = table[1, 0];

        AssertOneStep(presentation, table, () => table.DeleteRows(1, 1));

        Assert.HasCount(3, table.Rows);
        Assert.AreEqual(new TableRange(1, 0, 2, 2), table.GetMergeArea(2, 1));
        Assert.AreSame(origin, table[1, 0]);
        Assert.AreEqual("1,0", CellText(table[1, 0]));
        Assert.AreEqual("1,2", "1," + 2);
        Assert.AreEqual("2,2", CellText(table[1, 2]));
    }

    [TestMethod]
    public void DeleteRows_Bottom_ShrinksTheArea_ToOneCell()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 3, 2);
        Merge(table, 0, 0, 3, 1);

        table.DeleteRows(1, 2);

        Assert.HasCount(1, table.Rows);
        Assert.IsNull(table.GetMergeArea(0, 0));
        Assert.AreEqual(1, table[0, 0].RowSpan);
        AssertInvariants(table);
    }

    [TestMethod]
    public void DeleteRows_WholeMergeAreas_WidensTheRange()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 5, 2);
        Merge(table, 1, 0, 2, 1);
        Merge(table, 2, 1, 2, 1);

        AssertOneStep(presentation, table, () => table.DeleteRows(2, 1, new DeleteOptions { WholeMergeAreas = true }));

        // Row 2 touches the first area (rows 1 and 2) and that of rows 2 and 3: rows 1 to 3 go.
        Assert.HasCount(2, table.Rows);
        Assert.AreEqual("0,0", CellText(table[0, 0]));
        Assert.AreEqual("4,0", CellText(table[1, 0]));
    }

    [TestMethod]
    public void DeleteColumns_OriginColumn_NarrowsTheTableAndMovesTheOrigin()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 2, 4);
        Merge(table, 0, 1, 2, 3);

        AssertOneStep(presentation, table, () => table.DeleteColumns(1, 2));

        CollectionAssert.AreEqual(new long[] { 1000, 1003 }, table.Columns.Select(static c => c.Width.Emu).ToArray());
        Assert.AreEqual(new TableRange(0, 1, 2, 1), table.GetMergeArea(1, 1));
        Assert.AreEqual("0,1", CellText(table[0, 1]));
    }

    [TestMethod]
    public void Delete_Everything_Fails_AndChangesNothing()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 2, 2);
        Merge(table, 0, 0, 2, 2);
        string before = Describe(table);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => table.DeleteRows(0, 2));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => table.DeleteColumns(0, 1, new DeleteOptions { WholeMergeAreas = true }));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.DeleteRows(1, 2));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.DeleteColumns(2, 1));

        Assert.AreEqual(before, Describe(table));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    public void RandomEdits_KeepTheInvariants_AndUndoRedoRestoreEveryState(int seed)
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 4, 4);
        Merge(table, 0, 0, 2, 2);
        Merge(table, 2, 1, 2, 3);
        var random = new Random(seed);
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);
        var states = new List<string> { Describe(table) };
        for (int step = 0; step < 30; step++)
        {
            Edit(table, random);
            AssertInvariants(table);
            string state = Describe(table);
            if (state != states[^1])
            {
                states.Add(state);
            }
        }

        for (int i = states.Count - 2; i >= 0; i--)
        {
            Assert.IsNotNull(history.Undo());
            Assert.AreEqual(states[i], Describe(table), "undo to state " + i);
            AssertInvariants(table);
        }

        for (int i = 1; i < states.Count; i++)
        {
            Assert.IsNotNull(history.Redo());
            Assert.AreEqual(states[i], Describe(table), "redo to state " + i);
            AssertInvariants(table);
        }
    }

    private static void Edit(Table table, Random random)
    {
        int rows = table.Rows.Count;
        int columns = table.Columns.Count;
        bool small = rows * columns < 60;
        var options = new DeleteOptions { WholeMergeAreas = random.Next(2) == 0 };
        switch (random.Next(9))
        {
            case 0 when small:
                _ = table.InsertRows(random.Next(rows + 1), 1 + random.Next(2), (FormatSource)random.Next(3));
                break;
            case 1 when small:
                _ = table.InsertColumns(random.Next(columns + 1), 1 + random.Next(2), (FormatSource)random.Next(3));
                break;
            case 2 when rows > 2:
                int row = random.Next(rows - 1);
                TryDelete(() => table.DeleteRows(row, 1 + random.Next(Math.Min(2, rows - row - 1)), options));
                break;
            case 3 when columns > 2:
                int column = random.Next(columns - 1);
                TryDelete(() => table.DeleteColumns(column, 1 + random.Next(Math.Min(2, columns - column - 1)), options));
                break;
            case 4 when small:
                _ = table.CloneRows(random.Next(rows), 1, random.Next(rows + 1));
                break;
            case 5 when small:
                _ = table.CloneColumns(random.Next(columns), 1, random.Next(columns + 1));
                break;
            case 6:
                table.DistributeColumns(0, columns);
                break;
            default:
                int top = random.Next(rows);
                int left = random.Next(columns);
                var range = new TableRange(top, left, 1 + random.Next(rows - top), 1 + random.Next(columns - left));
                if (range.CellCount > 1 && MergeMap.Build(table).Areas.All(a => !a.IntersectsWith(range) || range.Contains(a)))
                {
                    MergeMap.SetArea(table, range);
                }

                break;
        }
    }

    // With whole areas a range can widen to the whole table, which is refused.
    private static void TryDelete(Action delete)
    {
        try
        {
            delete();
        }
        catch (InvalidOperationException)
        {
        }
    }
}
