// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>A token budget cuts tables by whole rows (T13.12.03, FR-TBL-432).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-432")]
public sealed class TableTruncationTests
{
    private static Presentation Deck(int slides, int rows)
    {
        var deck = Presentation.Create();
        for (int s = 0; s < slides; s++)
        {
            Table table = deck.Slides.Add(deck.Masters[0].Layouts[6]).Shapes.Shapes.AddTable(rows, 3);
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    table.SetText(r, c, "cell " + r + "," + c);
                }
            }

            _ = table.MergeCells(new TableRange(0, 0, 1, 2), new MergeOptions { Text = MergeTextMode.KeepOrigin });
            _ = table.MergeCells(new TableRange(rows - 2, 0, 2, 1), new MergeOptions { Text = MergeTextMode.KeepOrigin });
        }

        return deck;
    }

    private static List<DeckViewNode> Tables(Presentation deck, int? budget)
    {
        DeckView view = deck.Describe(new DescribeOptions { MaxTokens = budget });
        if (budget is { } tokens)
        {
            Assert.IsLessThanOrEqualTo(tokens, HeuristicTokenEstimator.Default.Count(view.ToJson()));
        }

        return [.. view.Deck["slides"].AsArray().Select(static slide => slide.AsNode()).Where(static slide => slide.TryGetField("shapes", out _))
            .SelectMany(static slide => slide["shapes"].AsArray()).Select(static shape => shape.AsNode()).Where(static shape => shape.TryGetField("table", out _))];
    }

    [TestMethod]
    public void OnlyWholeLeadingRowsStay_AndTheNodeSaysSo()
    {
        using Presentation deck = Deck(1, 60);
        IReadOnlyList<DeckViewValue> all = Tables(deck, null).Single()["table"].AsObject()["cells"].AsArray();
        Assert.HasCount(60, all);

        DeckViewNode node = Tables(deck, 700).Single();

        Assert.IsTrue(node["truncated"].AsBoolean());
        DeckViewObject table = node["table"].AsObject();
        IReadOnlyList<DeckViewValue> kept = table["cells"].AsArray();
        Assert.IsGreaterThan(5, kept.Count);
        Assert.IsLessThan(60, kept.Count);
        CollectionAssert.AreEqual(all.Take(kept.Count).Select(static row => row.ToString()).ToArray(), kept.Select(static row => row.ToString()).ToArray());
        Assert.AreEqual(60, table["rows"].AsInteger());
        Assert.AreEqual(0, table["merges"].AsArray().Single().AsObject()["row"].AsInteger());
    }

    [TestMethod]
    public void ALargerBudget_NeverGivesFewerRows_AndAFittingTableIsWhole()
    {
        using Presentation deck = Deck(1, 40);
        int before = 0;
        foreach (int budget in new[] { 400, 600, 800, 1000 })
        {
            int rows = Tables(deck, budget).Sum(static node => node["table"].AsObject()["cells"].AsArray().Count);
            Assert.IsGreaterThanOrEqualTo(before, rows);
            before = rows;
        }

        DeckViewNode whole = Tables(deck, 100_000).Single();
        Assert.IsFalse(whole.TryGetField("truncated", out _));
        Assert.HasCount(2, whole["table"].AsObject()["merges"].AsArray());
    }

    [TestMethod]
    public void TheSlidesShareTheRoom()
    {
        using Presentation deck = Deck(3, 60);

        int[] rows = [.. Tables(deck, 1500).Select(static node => node["table"].AsObject()["cells"].AsArray().Count)];

        Assert.HasCount(3, rows);
        Assert.IsGreaterThan(0, rows.Min());
        Assert.IsLessThanOrEqualTo(rows.Min() + 4, rows.Max());
        Assert.AreEqual(deck.Describe(new DescribeOptions { MaxTokens = 1500 }).ToJson(), deck.Describe(new DescribeOptions { MaxTokens = 1500 }).ToJson());
    }
}
