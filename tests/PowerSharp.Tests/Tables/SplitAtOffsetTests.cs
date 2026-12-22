// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;
using static PowerSharp.Tests.Tables.TableSplitTests;

namespace PowerSharp.Tests.Tables;

/// <summary>Splitting cells at an offset (FR-TBL-027).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-027")]
public sealed class SplitAtOffsetTests
{
    [TestMethod]
    public void SplitCellAt_Horizontal_InsertsOneColumn()
    {
        using Presentation presentation = NewPresentation();
        Table table = Sized(presentation, [1000, 3000], 2);

        AssertOneStep(presentation, table, () => Assert.HasCount(2, table.SplitCellAt(0, 1, new Length(500), null)));

        CollectionAssert.AreEqual(new long[] { 1000, 500, 2500 }, table.Columns.Select(static c => c.Width.Emu).ToArray());
        Assert.IsNull(table.GetMergeArea(0, 1));
        Assert.AreEqual(new TableRange(1, 1, 1, 2), table.GetMergeArea(1, 2));
    }

    [TestMethod]
    public void SplitCellAt_Both_GivesFourCells()
    {
        using Presentation presentation = NewPresentation();
        Table table = Sized(presentation, [1000], 1);

        Assert.HasCount(4, table.SplitCellAt(0, 0, new Length(400), new Length(100_000)));

        CollectionAssert.AreEqual(new long[] { 400, 600 }, table.Columns.Select(static c => c.Width.Emu).ToArray());
        CollectionAssert.AreEqual(new long[] { 100_000, 408_000 }, table.Rows.Select(static r => r.Height.Emu).ToArray());
    }

    [TestMethod]
    public void SplitCellAt_AnExistingLine_SplitsTheAreaThere()
    {
        using Presentation presentation = NewPresentation();
        Table table = Sized(presentation, [1000, 2000, 3000], 1);
        _ = table.MergeCells(new TableRange(0, 0, 1, 3));

        _ = table.SplitCellAt(0, 0, new Length(3000), null);

        Assert.HasCount(3, table.Columns);
        Assert.AreEqual(new TableRange(0, 0, 1, 2), table.GetMergeArea(0, 1));
        Assert.IsNull(table.GetMergeArea(0, 2));
    }

    [TestMethod]
    public void SplitCellAt_OutsideTheCell_Throws()
    {
        using Presentation presentation = NewPresentation();
        Table table = Sized(presentation, [1000], 1);

        _ = Assert.ThrowsExactly<ArgumentException>(() => table.SplitCellAt(0, 0, null, null));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.SplitCellAt(0, 0, new Length(1000), null));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.SplitCellAt(0, 0, null, Length.Zero));
    }
}
