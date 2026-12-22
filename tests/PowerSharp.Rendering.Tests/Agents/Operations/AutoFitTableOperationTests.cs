// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Tables;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Tables;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agents.Operations;

/// <summary>The operation <c>autoFitTable</c> with the layout services of rendering (FR-TBL-420).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-420")]
public sealed class AutoFitTableOperationTests
{
    private static ApplyOptions Options(TableTestDeck deck)
    {
        return new ApplyOptions { Lint = false, Layout = new LayoutServices { TableFit = new TableFitService(deck.Fonts) } };
    }

    private static ApplyResult Apply(TableTestDeck deck, Table table, TableAutoFitMode mode, double? maxHeight = null)
    {
        var operation = new AutoFitTableOperation
        {
            Target = ElementRef.Of(table).ToString(),
            Mode = mode,
            MaxHeight = maxHeight is { } points ? LengthJson.FromLength(Length.FromPoints(points)) : null,
        };
        ApplyResult result = new OperationEngine(OperationRegistry.Core).Apply(deck.Presentation, [operation], Options(deck));
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        return result;
    }

    [TestMethod]
    public void Columns_FollowTheContent_AsOneUndoStep()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 100], [40]);
        _ = TableTestDeck.Write(table[0, 0], "ab");
        _ = TableTestDeck.Write(table[0, 1], "abcdefghij abcdefghij");
        PresentationHistory history = deck.Presentation.EnableHistory(HistoryOptions.Default);

        _ = Apply(deck, table, TableAutoFitMode.Columns);

        Assert.IsTrue(table.Columns[1].Width > table.Columns[0].Width);
        Assert.AreEqual(Length.FromPoints(200), table.Columns[0].Width + table.Columns[1].Width);
        Assert.IsNotNull(history.Undo());
        Assert.AreEqual(Length.FromPoints(100), table.Columns[0].Width);
    }

    [TestMethod]
    public void Columns_AWordWiderThanItsCell_IsListed()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([50], [40]);
        _ = TableTestDeck.Write(table[0, 0], new string('a', 30));

        ApplyResult result = Apply(deck, table, TableAutoFitMode.Columns);

        Assert.AreEqual("PSA1312", result.Operations[0].Diagnostics.Single().Code);
    }

    [TestMethod]
    public void ShrinkText_MakesTheTableFit_OrSaysSo()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100], [10, 10]);
        _ = TableTestDeck.Write(table[0, 0], "ab");
        _ = TableTestDeck.Write(table[1, 0], "cd");

        Assert.HasCount(0, Apply(deck, table, TableAutoFitMode.ShrinkText, maxHeight: 55).Operations[0].Diagnostics);
        Assert.IsTrue(table[0, 0].TextBody!.Paragraphs[0].Runs.Single().Properties.Size < Length.FromPoints(20));
        Assert.AreEqual("PSA1312", Apply(deck, table, TableAutoFitMode.Both, maxHeight: 10).Operations[0].Diagnostics.Single().Code);
    }
}
