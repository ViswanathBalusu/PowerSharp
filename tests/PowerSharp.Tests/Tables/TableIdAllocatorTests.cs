// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>Identifiers of new rows and columns (FR-TBL-005).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-005")]
public sealed class TableIdAllocatorTests
{
    [TestMethod]
    public void NewRowsAndColumns_GetTheSameIdentifiersForTheSameSeedAndEdits()
    {
        (uint?[] Rows, uint?[] Columns) Run()
        {
            using Presentation presentation = NewPresentation();
            Table table = Add(presentation, 2, 2);
            _ = table.InsertRows(1, 3);
            _ = table.InsertColumns(2, 2);
            _ = table.CloneRows(0, 2, 0);
            return (table.Rows.Select(static r => r.RowId).ToArray(), table.Columns.Select(static c => c.ColumnId).ToArray());
        }

        (uint?[] rows, uint?[] columns) = Run();
        (uint?[] rows2, uint?[] columns2) = Run();

        CollectionAssert.AreEqual(rows, rows2);
        CollectionAssert.AreEqual(columns, columns2);
        uint?[] newRows = rows.Where(static id => id is not null).ToArray();
        Assert.HasCount(5, newRows);
        Assert.AreEqual(5, newRows.Distinct().Count());
        Assert.AreEqual(2, columns.Where(static id => id is not null).Distinct().Count());
    }

    [TestMethod]
    public void Next_SkipsIdentifiersInUse_AndDependsOnSeed()
    {
        var seed = new Guid("11111111-2222-3333-4444-555555555555");
        uint first = new TableIdAllocator(seed, "rowId", []).Next();

        Assert.AreNotEqual(0u, first);
        Assert.AreEqual(first, new TableIdAllocator(seed, "rowId", []).Next());
        Assert.AreNotEqual(first, new TableIdAllocator(Guid.Empty, "rowId", []).Next());
        Assert.AreNotEqual(first, new TableIdAllocator(seed, "colId", []).Next());
        var used = new TableIdAllocator(seed, "rowId", [first]);
        Assert.AreNotEqual(first, used.Next());
    }
}
