// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Tables;
using PowerSharp.Primitives;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.Tables.TableOps;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Agent.Operations.Tables;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-413")]
public sealed class DeleteOperationTests
{
    [TestMethod]
    public void DeleteRows_AndColumns()
    {
        (_, Table rows) = Run(t => new DeleteRowsOperation { Target = Ref(t), Index = 1 });
        (_, Table columns) = Run(t => new DeleteColumnsOperation { Target = Ref(t), Index = 0, Count = 2 });

        Assert.HasCount(2, rows.Rows);
        Assert.AreEqual("2,0", CellText(rows[1, 0]));
        Assert.HasCount(1, columns.Columns);
        Assert.AreEqual("0,2", CellText(columns[0, 0]));
    }

    [TestMethod]
    public void DeleteRows_WholeMergeAreas()
    {
        (_, Table table) = Run(t => new DeleteRowsOperation { Target = Ref(t), Index = 1, WholeMergeAreas = true }, t => Merge(t, 0, 0, 2, 1), rows: 4);

        Assert.HasCount(2, table.Rows);
        Assert.AreEqual("2,0", CellText(table[0, 0]));
    }

    [TestMethod]
    public void DeletingEverything_IsRefused()
    {
        (Presentation deck, Table table) = Deck();
        Merge(table, 0, 0, 3, 1);
        string target = Ref(table);

        _ = Fails(deck, new DeleteRowsOperation { Target = target, Index = 0, Count = 3 }, "PSA1304");
        _ = Fails(deck, new DeleteRowsOperation { Target = target, Index = 1, WholeMergeAreas = true }, "PSA1304");
        _ = Fails(deck, new DeleteColumnsOperation { Target = target, Index = 0, Count = 3 }, "PSA1304");
        _ = Fails(deck, new DeleteColumnsOperation { Target = target, Index = 2, Count = 2 }, "PSA1301");
        deck.Dispose();
    }
}
