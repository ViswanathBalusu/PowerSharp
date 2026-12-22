// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>Merging cells (FR-TBL-023, FR-TBL-025).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-023")]
[Requirement("FR-TBL-025")]
public sealed class TableMergeTests
{
    [TestMethod]
    public void MergeCells_SetsSpansAndFlags_AsOneStep()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 4, 4);

        AssertOneStep(presentation, table, () => Assert.AreSame(table[1, 1], table.MergeCells(new TableRange(1, 1, 2, 3))));

        Assert.AreEqual((2, 3), (table[1, 1].RowSpan, table[1, 1].ColumnSpan));
        Assert.IsTrue(table[1, 3].IsHorizontalContinuation && !table[1, 3].IsVerticalContinuation);
        Assert.IsTrue(table[2, 1].IsVerticalContinuation && !table[2, 1].IsHorizontalContinuation);
        Assert.IsTrue(table[2, 2].IsHorizontalContinuation && table[2, 2].IsVerticalContinuation);
        Assert.AreEqual(new TableRange(1, 1, 2, 3), table.GetMergeArea(2, 3));
    }

    [TestMethod]
    public void MergeCells_AbsorbsContainedAreas()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 3, 3);
        _ = table.MergeCells(new TableRange(0, 0, 1, 2));

        _ = table.MergeCells(new TableRange(0, 0, 2, 2));

        Assert.AreEqual(new TableRange(0, 0, 2, 2), table.GetMergeArea(1, 1));
        AssertInvariants(table);
    }

    [TestMethod]
    public void MergeCells_PartialOverlap_FailsAndChangesNothing()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 3, 3);
        _ = table.MergeCells(new TableRange(0, 1, 2, 2));
        string before = Describe(table);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => table.MergeCells(new TableRange(0, 0, 1, 2)));

        Assert.AreEqual(before, Describe(table));
    }

    [TestMethod]
    public void MergeCells_AllowSplitting_UnmergesFirst()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 3, 3);
        _ = table.MergeCells(new TableRange(0, 1, 2, 2));

        AssertOneStep(presentation, table, () => table.MergeCells(new TableRange(0, 0, 1, 2), new MergeOptions { AllowSplitting = true }));

        Assert.AreEqual(new TableRange(0, 0, 1, 2), table.GetMergeArea(0, 1));
        Assert.IsNull(table.GetMergeArea(1, 2));
    }

    [TestMethod]
    [DataRow(0, 0, 1, 1)]
    [DataRow(0, 0, 4, 1)]
    [DataRow(1, 2, 1, 2)]
    public void MergeCells_InvalidRange_Throws(int row, int column, int rowSpan, int columnSpan)
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 3, 3);

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.MergeCells(new TableRange(row, column, rowSpan, columnSpan)));
    }
}
