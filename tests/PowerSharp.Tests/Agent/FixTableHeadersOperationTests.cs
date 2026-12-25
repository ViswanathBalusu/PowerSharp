// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Accessibility;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Accessibility.Fixtures.AccessibilityDeckBuilder;

namespace PowerSharp.Tests.AgentInterface;

/// <summary><c>fixTableHeaders</c> (T40.28.03) and what makes a first row a header.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-222")]
[Requirement("FR-ENH-900")]
public sealed class FixTableHeadersOperationTests
{
    private static readonly string[][] s_sales = [["Region", "Sales"], ["North", "1"], ["South", "2"], ["Total", "3"]];

    [TestMethod]
    [DataRow("bold")]
    [DataRow("fontSize")]
    [DataRow("fill")]
    public void AFirstRowWithItsOwnLook_BecomesTheHeader(string difference)
    {
        using Presentation deck = NewDeck(out Slide slide);
        Table table = AddTable(slide, s_sales);
        Style(table, 0, difference);
        Assert.AreEqual("fixTableHeaders", FindingsOf(deck, "PSL3812").Single().SuggestedOps.Single().Op);

        ApplyResult result = Apply(deck, new FixTableHeadersOperation());

        Assert.IsTrue(table.Options.FirstRow);
        Assert.IsEmpty(FindingsOf(deck, "PSL3812"));
        JsonElement entry = Data(result).GetProperty("changed").EnumerateArray().Single();
        Assert.AreEqual(Ref(table), entry.GetProperty("ref").GetString());
        Assert.AreEqual(difference, entry.GetProperty("distinctBy").EnumerateArray().Single().GetString());
        CollectionAssert.AreEqual(new[] { Ref(table) }, result.Operations[0].Changed.Select(static reference => reference.ToString()).ToArray());
    }

    [TestMethod]
    [DataRow("uniform")]
    [DataRow("emptyFirstRow")]
    [DataRow("noBody")]
    public void AFirstRowThatSaysNothing_IsLeftAloneAndReported(string reason)
    {
        using Presentation deck = NewDeck(out Slide slide);
        Table table = AddTable(slide, reason switch
        {
            "emptyFirstRow" => [["", ""], ["North", "1"]],
            "noBody" => [["Region", "Sales"], ["", ""]],
            _ => s_sales,
        });
        Assert.IsEmpty(FindingsOf(deck, "PSL3812").Single().SuggestedOps);

        ApplyResult result = Apply(deck, new FixTableHeadersOperation { Targets = [Ref(slide)] });

        Assert.IsFalse(table.Options.FirstRow);
        JsonElement entry = Data(result).GetProperty("undecided").EnumerateArray().Single();
        Assert.AreEqual((Ref(table), reason), (entry.GetProperty("ref").GetString(), entry.GetProperty("reason").GetString()));
        Assert.IsEmpty(result.Operations[0].Changed);
    }

    // A total that is bold like the header takes nothing from it. A fill in another row does: rows are striped by hand.
    [TestMethod]
    [DataRow("bold", 3, true)]
    [DataRow("bold", 1, false)]
    [DataRow("fill", 2, false)]
    public void AnotherRowWithTheSameLook_CountsByWhatAndWhere(string difference, int row, bool isHeader)
    {
        using Presentation deck = NewDeck(out Slide slide);
        Table table = AddTable(slide, s_sales);
        Style(table, 0, difference);
        Style(table, row, difference);

        _ = Apply(deck, new FixTableHeadersOperation());

        Assert.AreEqual(isHeader, table.Options.FirstRow);
    }

    [TestMethod]
    public void ABoldFirstCellOrColumn_IsNoHeaderRow()
    {
        using Presentation deck = NewDeck(out Slide slide);
        Table cell = AddTable(slide, s_sales);
        Runs(cell, 0).First().Properties.Bold = true;
        Table column = AddTable(slide, s_sales);
        for (int row = 0; row < 4; row++)
        {
            Runs(column, row).First().Properties.Bold = true;
        }

        _ = Apply(deck, new FixTableHeadersOperation());

        Assert.IsFalse(cell.Options.FirstRow);
        Assert.IsFalse(column.Options.FirstRow);
    }

    // The bands of the style color the first row too when the table has no header row.
    [TestMethod]
    public void TheBandsOfTheTableStyle_AreNoHeader()
    {
        using Presentation deck = NewDeck(out Slide slide);
        Table table = AddTable(slide, [["Region", "Sales"], ["North", "1"]]);
        table.Options = table.Options with { BandedRows = true };

        _ = Apply(deck, new FixTableHeadersOperation());

        Assert.IsFalse(table.Options.FirstRow);
    }

    [TestMethod]
    public void OnlyTheTargets_AreLookedAt()
    {
        using Presentation deck = NewDeck(out Slide slide);
        Table first = AddTable(slide, s_sales);
        Table second = AddTable(slide, s_sales);
        Style(first, 0, "bold");
        Style(second, 0, "bold");

        ApplyResult result = Apply(deck, new FixTableHeadersOperation { Targets = [Ref(second)] });

        Assert.IsFalse(first.Options.FirstRow);
        Assert.IsTrue(second.Options.FirstRow);
        Assert.AreEqual(1, Data(result).GetProperty("changedCount").GetInt32());
        Assert.AreEqual(ApplyStatus.Rejected, deck.Apply([new FixTableHeadersOperation { Targets = ["slide:999"] }]).Status);
    }

    private static void Style(Table table, int row, string difference)
    {
        switch (difference)
        {
            case "bold":
                foreach (Run run in Runs(table, row))
                {
                    run.Properties.Bold = true;
                }

                break;
            case "fontSize":
                foreach (Run run in Runs(table, row))
                {
                    run.Properties.Size = Length.FromPoints(28);
                }

                break;
            case "fill":
                foreach (TableCell cell in table.Rows[row].Cells)
                {
                    cell.Format.Fill = new SolidFill(ColorSpec.FromSrgb(10, 20, 120));
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(difference));
        }
    }
}
