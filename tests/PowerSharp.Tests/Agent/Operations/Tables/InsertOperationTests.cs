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
[Requirement("FR-TBL-412")]
public sealed class InsertOperationTests
{
    [TestMethod]
    public void InsertRows_WithValues()
    {
        (_, Table table) = Run(t => new InsertRowsOperation
        {
            Target = Ref(t),
            Index = 1,
            Count = 2,
            Values = [[new CellValueJson { Text = "a" }, null, new CellValueJson { Text = "c" }]],
        });

        Assert.HasCount(5, table.Rows);
        Assert.AreEqual("a", CellText(table[1, 0]));
        Assert.AreEqual("", CellText(table[1, 1]));
        Assert.AreEqual("c", CellText(table[1, 2]));
        Assert.AreEqual(500, table.Rows[1].Height.Emu);
    }

    [TestMethod]
    public void InsertRows_FormatFromBelow_CopiesThatRow()
    {
        (_, Table table) = Run(t => new InsertRowsOperation { Target = Ref(t), Index = 1, FormatFrom = RowFormatSource.Below });

        Assert.AreEqual(501, table.Rows[1].Height.Emu);
    }

    [TestMethod]
    public void InsertColumns_KeepsTheTableWidth()
    {
        (_, Table table) = Run(t => new InsertColumnsOperation
        {
            Target = Ref(t),
            Index = 3,
            Width = LengthJson.FromEmu(603),
            KeepTableWidth = true,
            Values = [[new CellValueJson { Text = "x" }]],
        });

        CollectionAssert.AreEqual(new long[] { 799, 800, 801, 603 }, table.Columns.Select(static c => c.Width.Emu).ToArray());
        Assert.AreEqual("x", CellText(table[0, 3]));
    }

    [TestMethod]
    public void Invalid_IsReported()
    {
        (Presentation deck, Table table) = Deck();
        string target = Ref(table);

        _ = Fails(deck, new InsertRowsOperation { Target = target, Index = 4 }, "PSA1301");
        _ = Fails(deck, new InsertRowsOperation { Target = target, Index = 0, Values = [[null], [null]] }, "PSA1301");
        _ = Fails(deck, new InsertColumnsOperation { Target = target, Index = 0, Width = LengthJson.FromEmu(4000), KeepTableWidth = true }, "PSA1310");
        _ = Fails(deck, new InsertColumnsOperation { Target = Ref(table[0, 0]), Index = 0 }, "PSA1307");
        deck.Dispose();
    }

    [TestMethod]
    public void Json_Insert_AcceptsStringsAndParagraphs()
    {
        (Presentation deck, Table table) = Deck(1, 2);

        _ = Kit.ApplyJson(deck, "{\"ops\":[{\"op\":\"insertRows\",\"target\":\"" + Ref(table) + "\",\"index\":1,\"formatFrom\":\"above\",\"values\":[[\"q\",{\"paragraphs\":[{\"text\":\"one\"},{\"text\":\"two\"}]}]]}]}").Applied();

        Assert.AreEqual("q", CellText(table[1, 0]));
        Assert.AreEqual("one|two", CellText(table[1, 1]));
        deck.Dispose();
    }
}
