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
[Requirement("FR-TBL-414")]
public sealed class MergeCellsOperationTests
{
    [TestMethod]
    public void Range_MergesAndReturnsTheOrigin()
    {
        (_, Table table) = Run(t => new MergeCellsOperation { Target = Ref(t), Range = new CellRangeJson { Row = 0, Column = 0, ColumnSpan = 2 } });

        Assert.AreEqual("0,0|0,1", CellText(table[0, 0]));
        Assert.AreEqual(new TableRange(0, 0, 1, 2), table.GetMergeArea(0, 1));
    }

    [TestMethod]
    public void FromTo_WithSplitting_AndKeepOrigin()
    {
        (_, Table table) = Run(
            t => new MergeCellsOperation { Target = Ref(t), From = Ref(t[2, 1]), To = Ref(t[0, 0]), AllowSplitting = true, Text = MergeTextMode.KeepOrigin },
            t => Merge(t, 2, 1, 1, 2));

        Assert.AreEqual(new TableRange(0, 0, 3, 3), table.GetMergeArea(1, 1));
        Assert.AreEqual("0,0", CellText(table[0, 0]));
    }

    [TestMethod]
    public void Invalid_IsReported()
    {
        (Presentation deck, Table table) = Deck();
        Merge(table, 0, 1, 2, 2);
        string target = Ref(table);

        OpError overlap = Fails(deck, new MergeCellsOperation { Target = target, Range = new CellRangeJson { Row = 0, Column = 0, ColumnSpan = 2 } }, "PSA1302");
        StringAssert.Contains(overlap.Hint, "allowSplitting", StringComparison.Ordinal);
        _ = Fails(deck, new MergeCellsOperation { Target = target, Range = new CellRangeJson { Row = 0, Column = 0 } }, "PSA1308");
        _ = Fails(deck, new MergeCellsOperation { Target = target }, "PSA1308");
        _ = Fails(deck, new MergeCellsOperation { Target = target, Range = new CellRangeJson { Row = 0, Column = 0, ColumnSpan = 9 } }, "PSA1301");
        deck.Dispose();
    }
}
