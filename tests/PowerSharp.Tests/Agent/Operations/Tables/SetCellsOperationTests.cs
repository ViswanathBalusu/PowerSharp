// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Tables;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.Tables.TableOps;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Agent.Operations.Tables;

/// <summary>The operation <c>setCells</c> (spec 13 section 12.3, FR-TBL-411).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-411")]
public sealed class SetCellsOperationTests
{
    private static CellValueJson V(string text)
    {
        return new CellValueJson { Text = text };
    }

    private static string Texts(Table table)
    {
        return string.Join(" / ", table.Rows.Select(static row => string.Join(' ', row.Cells.Select(CellText))));
    }

    [TestMethod]
    public void ABlock_IsWrittenFromTheStart_AndNullLeavesTheCell()
    {
        (Presentation deck, Table table) = Run(t => new SetCellsOperation { Target = Ref(t), Start = new CellPositionJson { Row = 1, Column = 1 }, Values = [[V("a"), V("b")], [null, V("c")]] });

        Assert.AreEqual("0,0 0,1 0,2 / 1,0 a b / 2,0 2,1 c", Texts(table));
        deck.Dispose();
    }

    [TestMethod]
    public void ACellRef_IsTheStart()
    {
        (Presentation deck, Table table) = Run(t => new SetCellsOperation { Target = Ref(t[0, 2]), Values = [[V("a")]], ExpectText = "0,2" });

        Assert.AreEqual("a", CellText(table[0, 2]));
        deck.Dispose();
    }

    [TestMethod]
    public void TextKeepsTheFormattingOfTheCell()
    {
        (Presentation deck, Table table) = Run(
            t => new SetCellsOperation { Target = Ref(t), Values = [[V("a")]] },
            static t => t[0, 0].TextBody!.Paragraphs[0].Runs.Single().Properties.Bold = true);

        Assert.IsTrue(table[0, 0].TextBody!.Paragraphs[0].Runs.Single().Properties.Bold);
        deck.Dispose();
    }

    [TestMethod]
    public void Extend_AddsRowsAndColumns()
    {
        (Presentation deck, Table table) = Run(t => new SetCellsOperation { Target = Ref(t), Start = new CellPositionJson { Row = 2, Column = 1 }, Values = [[V("a")], [V("b"), V("c")]], Extend = true }, rows: 2, columns: 2);

        Assert.AreEqual("0,0 0,1  / 1,0 1,1  /  a  /  b c", Texts(table));
        deck.Dispose();
    }

    [TestMethod]
    public void Wrong_IsReported()
    {
        (Presentation deck, Table table) = Deck(2, 2);
        Merge(table, 0, 0, 1, 2);
        string target = Ref(table);
        var one = new SetCellsOperation { Target = target, Values = [[V("a")]] };

        OpError exceeded = Fails(deck, one with { Values = [[V("a")], [V("b")], [V("c")]] }, "PSA1303");
        StringAssert.Contains(exceeded.Hint, "extend", System.StringComparison.Ordinal);
        _ = Fails(deck, one with { Start = new CellPositionJson { Row = 5, Column = 0 } }, "PSA1301");
        _ = Fails(deck, one with { Start = new CellPositionJson { Row = -1, Column = 0 }, Extend = true }, "PSA1301");
        _ = Fails(deck, one with { Values = [[null, V("lost")]] }, "PSA1301");
        _ = Fails(deck, one with { ExpectText = "other" }, "PSA3802");
        _ = Fails(deck, one with { Values = [] }, "PSA3805");
        _ = Fails(deck, one with { Target = Ref(table[1, 1]), Start = new CellPositionJson { Row = 0, Column = 0 } }, "PSA3805");
        _ = Fails(deck, one with { Start = new CellPositionJson { Row = 2_000_000, Column = 0 }, Extend = true }, "PSA1309");
        deck.Dispose();
    }
}
