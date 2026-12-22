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
[Requirement("FR-TBL-415")]
public sealed class SplitCellOperationTests
{
    [TestMethod]
    public void Splits_AndReportsTheNewCells()
    {
        (Presentation deck, Table table) = Deck();

        ApplyResult result = Kit.Apply(deck, new SplitCellOperation { Target = Ref(table[1, 1]), Columns = 2 }).Applied().Result;

        Assert.HasCount(4, table.Columns);
        Assert.HasCount(1, result.Operations[0].Created);
        Assert.AreEqual(Ref(table[1, 2]), result.Operations[0].Created[0].ToString());
        deck.Dispose();
        _ = Run(t => new SplitCellOperation { Target = Ref(t[0, 0]), Columns = 2, Rows = 2 });
    }

    [TestMethod]
    public void Invalid_IsReported()
    {
        (Presentation deck, Table table) = Deck();

        _ = Fails(deck, new SplitCellOperation { Target = Ref(table[0, 0]), Columns = 0 }, "PSA1306");
        _ = Fails(deck, new SplitCellOperation { Target = Ref(table[0, 0]), Rows = 101 }, "PSA1306");
        OpError error = Fails(deck, new SplitCellOperation { Target = Ref(table), Columns = 2 }, "PSA1307");
        StringAssert.Contains(error.Message, "Table", StringComparison.OrdinalIgnoreCase);
        deck.Dispose();
    }
}
