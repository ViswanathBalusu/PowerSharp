// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Benchmarks.Tables;
using PowerSharp.Primitives;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Tables;

/// <summary>Concurrent readers of one table (spec 13, NFR-TBL-006), and a dry run of the table benchmarks (TR-TBL-013).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-TBL-006")]
public sealed class TableConcurrencyTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void EightThreads_ResolveAndLayOutAlike()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([80, 80, 80, 80], [40, 40, 40, 40, 40, 40]);
        table.Style = new BuiltInTableStyleReference(BuiltInTableStyle.MediumStyle2Accent1);
        table.Options = table.Options with { FirstRow = true, BandedRows = true };
        _ = table.MergeCells(new TableRange(1, 1, 2, 2));
        _ = TableTestDeck.Write(table[0, 0], "one two three four");
        string[] results = new string[8];

        Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = results.Length }, i => results[i] = Read(table, deck));

        string alone = Read(table, deck);
        CollectionAssert.AreEqual(Enumerable.Repeat(alone, results.Length).ToArray(), results);
    }

    [TestMethod]
    public void TheBenchmarks_Run()
    {
        TableMappingResult mapping = TableMappingBenchmarks.Measure(warmup: 0, iterations: 1);
        TableLayoutResult layout = TableLayoutBenchmarks.Measure(warmup: 0, iterations: 1);
        double scene = TableSceneBenchmarks.Measure(warmup: 0, iterations: 1);

        TestContext.WriteLine($"{mapping} {layout} scene {scene}");
        Assert.IsGreaterThan(0, layout.Layout);
    }

    private static string Read(Table table, TableTestDeck deck)
    {
        var text = new StringBuilder();
        for (int r = 0; r < table.Rows.Count; r++)
        {
            for (int c = 0; c < table.Columns.Count; c++)
            {
                _ = text.Append(table.GetEffectiveCellFormat(r, c).Fill.Value);
            }
        }

        foreach (Length height in deck.Layout(table).EffectiveRowHeights)
        {
            _ = text.Append(' ').Append(height.Emu);
        }

        return text.ToString();
    }
}
