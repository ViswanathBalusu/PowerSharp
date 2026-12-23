// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Tables;

/// <summary>The structure tags of tables (spec 13, RR-TBL-015).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-TBL-015")]
public sealed class TableStructureTaggerTests
{
    [TestMethod]
    public void WithAHeaderRow_ItsCellsAreTH_AndSpansAreAttributes()
    {
        Assert.AreEqual(
            """
            Table
              Artifact Layout
              TR
                TH scope="Column" columns="2"
                  P lang="en-US" [ab]
              TR
                TD rows="2"
                  P lang="en-US" [cd]
                TD
                  P lang="en-US" [ef]
              TR
                TD
            """.ReplaceLineEndings("\n") + "\n",
            Tree(firstRow: true));
    }

    [TestMethod]
    public void WithoutTheFlag_EveryCellIsTD()
    {
        Assert.AreEqual(
            """
            Table
              Artifact Layout
              TR
                TD columns="2"
                  P lang="en-US" [ab]
              TR
                TD rows="2"
                  P lang="en-US" [cd]
                TD
                  P lang="en-US" [ef]
              TR
                TD
            """.ReplaceLineEndings("\n") + "\n",
            Tree(firstRow: false));
    }

    private static string Tree(bool firstRow)
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([60, 60], [40, 40, 40]);
        _ = table.MergeCells(new TableRange(0, 0, 1, 2));
        _ = table.MergeCells(new TableRange(1, 0, 2, 1));
        _ = TableTestDeck.Write(table[0, 0], "ab");
        _ = TableTestDeck.Write(table[1, 0], "cd");
        _ = TableTestDeck.Write(table[1, 1], "ef");
        table.Options = table.Options with { FirstRow = firstRow };

        string tree = StructureDump.Of(TableDrawing.Build(deck, options: new RenderOptions { Structure = StructureMode.Tagged }).DisplayList, text: true, attributes: true);
        int start = tree.IndexOf("Table", StringComparison.Ordinal);
        int indent = start - (tree.LastIndexOf('\n', start) + 1);
        string[] lines = tree[(start - indent)..].Split('\n', StringSplitOptions.RemoveEmptyEntries);
        IEnumerable<string> block = lines.Take(1).Concat(lines.Skip(1).TakeWhile(line => line.Length > indent && line.AsSpan(0, indent + 1).IsWhiteSpace()));
        return string.Concat(block.Select(line => line[indent..] + "\n")).Replace("Table title=\"\"", "Table", StringComparison.Ordinal);
    }
}
