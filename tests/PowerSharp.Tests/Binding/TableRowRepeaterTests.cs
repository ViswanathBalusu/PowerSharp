// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Binding;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Binding.Fixtures;

namespace PowerSharp.Tests.Binding;

/// <summary>Rows that are repeated for the items of an array (T40.08.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-042")]
[Requirement("FR-ENH-052")]
public sealed class TableRowRepeaterTests
{
    private const string Data = """{ "sum": 6, "items": [ { "n": "a", "v": 1 }, { "n": "b", "v": 2 }, { "n": "c", "v": 3 } ], "none": [] }""";

    private static Table AddTable(Presentation deck, params string[][] rows)
    {
        Table table = deck.Slides[0].Shapes.Shapes.AddTable(rows.Length, rows[0].Length, BindingDecks.Box);
        for (int r = 0; r < rows.Length; r++)
        {
            for (int c = 0; c < rows[r].Length; c++)
            {
                table.SetText(r, c, rows[r][c]);
            }
        }

        return table;
    }

    private static string TextOf(Table table)
    {
        return string.Join(" ; ", table.Rows.Select(static row => string.Join('|', row.Cells.Select(static cell => BindingDecks.TextOf(cell.TextBody)))));
    }

    [TestMethod]
    public void ThreeItems_MakeThreeRowsBetweenTheOthers()
    {
        using Presentation deck = BindingDecks.Create();
        Table table = AddTable(deck, ["Name", "Value"], ["{{#each items}}{{n}}", "{{v}}{{#if @last}}!{{/if}}{{/each}}"], ["Sum", "{{sum}}"]);

        _ = BindingDecks.Bind(deck, Data);

        Assert.AreEqual("Name|Value ; a|1 ; b|2 ; c|3! ; Sum|6", TextOf(table));
    }

    [TestMethod]
    public void TagsInParagraphsOfTheirOwn_LeaveNoEmptyParagraph()
    {
        using Presentation deck = BindingDecks.Create();
        Table table = AddTable(deck, ["{{#each items}}\n{{n}}", "{{v}}\n{{/each}}"]);

        _ = BindingDecks.Bind(deck, Data);

        Assert.AreEqual("a|1 ; b|2 ; c|3", TextOf(table));
    }

    [TestMethod]
    public void ATableOfOneColumn_IsRepeatedByTheTagsOfOneCell()
    {
        using Presentation deck = BindingDecks.Create();
        Table table = AddTable(deck, ["{{#each items}}{{n}}{{/each}}"]);

        _ = BindingDecks.Bind(deck, Data);

        Assert.AreEqual("a ; b ; c", TextOf(table));
    }

    [TestMethod]
    public void ALoopInsideOfACell_DoesNotRepeatTheRow()
    {
        using Presentation deck = BindingDecks.Create();
        Table table = AddTable(deck, ["{{#each items}}{{n}}{{/each}}", "{{#each items}}{{v}}{{/each}}"]);

        _ = BindingDecks.Bind(deck, Data);

        Assert.AreEqual("abc|123", TextOf(table));
    }

    [TestMethod]
    public void NoItems_RemoveTheRow()
    {
        using Presentation deck = BindingDecks.Create();
        Table table = AddTable(deck, ["Name", "Value"], ["{{#each none}}{{n}}", "{{v}}{{/each}}"], ["Sum", "{{sum}}"]);

        _ = BindingDecks.Bind(deck, Data);

        Assert.AreEqual("Name|Value ; Sum|6", TextOf(table));
    }

    [TestMethod]
    public void NoItemsForTheOnlyRow_RemoveTheTable()
    {
        using Presentation deck = BindingDecks.Create();
        _ = AddTable(deck, ["{{#each none}}{{n}}", "{{v}}{{/each}}"]);

        _ = BindingDecks.Bind(deck, Data);

        Assert.IsEmpty(deck.Slides[0].Shapes.Shapes);
    }

    [TestMethod]
    public void HeightFormattingAndBandedStyle_AreKept()
    {
        using Presentation deck = BindingDecks.Create();
        Table table = AddTable(deck, ["Name", "Value"], ["{{#each items}}{{n}}", "{{v}}{{/each}}"]);
        table.Options = table.Options with { BandedRows = true };
        TableStyleReference? style = table.Style;
        var fill = new SolidFill(ColorSpec.FromSrgb(10, 20, 30));
        table.Rows[1].Height = Length.FromPoints(33);
        table.Rows[1].Cells[1].Format.Fill = fill;
        table.Rows[1].Cells[0].TextBody!.Paragraphs[0].Runs.First().Properties.Bold = true;

        _ = BindingDecks.Bind(deck, Data);

        Assert.IsTrue(table.Options.BandedRows);
        Assert.AreEqual(style, table.Style);
        foreach (TableRow row in table.Rows.Skip(1))
        {
            Assert.AreEqual(Length.FromPoints(33), row.Height);
            Assert.AreEqual(fill, row.Cells[1].Format.Fill);
            Assert.IsTrue(row.Cells[0].TextBody!.Paragraphs[0].Runs.Single().Properties.Bold);
        }
    }

    [TestMethod]
    public void MergedCellsOfTheTemplateRow_AreMergedInEveryRow()
    {
        using Presentation deck = BindingDecks.Create();
        Table table = AddTable(deck, ["1", "2", "3"], ["{{#each items}}{{n}}", "", "{{v}}{{/each}}"]);
        _ = table.MergeCells(new TableRange(1, 0, 1, 2));

        _ = BindingDecks.Bind(deck, Data);

        Assert.HasCount(4, table.Rows);
        foreach (TableRow row in table.Rows.Skip(1))
        {
            Assert.AreEqual(2, row.Cells[0].ColumnSpan);
            Assert.IsTrue(row.Cells[1].IsHorizontalContinuation);
        }

        Assert.AreEqual("a1 b2 c3", string.Join(' ', table.Rows.Skip(1).Select(static row => BindingDecks.TextOf(row.Cells[0].TextBody) + BindingDecks.TextOf(row.Cells[2].TextBody))));
    }

    [TestMethod]
    public void AnUnresolvedPath_LeavesTheRow()
    {
        using Presentation deck = BindingDecks.Create();
        Table table = AddTable(deck, ["{{#each missing}}{{sum}}", "{{v}}{{/each}}"]);

        BindResult result = BindingDecks.Bind(deck, Data);

        Assert.AreEqual("{{#each missing}}{{sum}}|{{v}}{{/each}}", TextOf(table));
        Assert.AreEqual("missing", result.UnresolvedPaths.Single().Path);
    }
}
