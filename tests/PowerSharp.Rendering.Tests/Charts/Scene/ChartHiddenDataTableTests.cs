// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Text;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Scene;

/// <summary>The data of a chart as a table that is read out but not seen (T17.31.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-196")]
[Requirement("FR-CHR-197")]
public sealed class ChartHiddenDataTableTests
{
    private static RenderOptions Options(HiddenDataTableMode mode, StructureMode structure = StructureMode.Tagged, int cells = 2_000)
    {
        return new RenderOptions
        {
            Structure = structure,
            Charts = new ChartRenderOptions { Accessibility = new ChartAccessibilityOptions { DataTable = mode, MaxDataTableCells = cells, UseSummaryAltText = false } },
        };
    }

    // Only the roles, with the scopes of the headers.
    private static string[] Tree(ScenePage page)
    {
        return StructureDump.Of(page.DisplayList).Split('\n', StringSplitOptions.RemoveEmptyEntries).SkipWhile(static line => !line.Contains("Figure", StringComparison.Ordinal)).ToArray();
    }

    [TestMethod]
    public void Table_FollowsTheFigure_WithHeadersOfColumnsAndRows()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2, points: 3);

        string[] tree = Tree(deck.Build(Options(HiddenDataTableMode.Auto)));

        ChartSummaryTable table = chart.CreateSummary().Table;
        Assert.HasCount(4, table.Header);
        Assert.AreEqual(1 + 1 + (3 * (1 + 4)), tree.Length, string.Join('\n', tree));
        Assert.Contains("Figure", tree[0]);
        Assert.StartsWith("Table", tree[1].TrimStart());
        Assert.AreEqual(4 + 2, tree.Count(static line => line.TrimStart().StartsWith("TH", StringComparison.Ordinal)));
        Assert.AreEqual(2 * 3, tree.Count(static line => line.TrimStart().StartsWith("TD", StringComparison.Ordinal)));

        // The depth of a cell is two below that of the table, and the table is a sibling of the figure.
        static int Depth(string line)
        {
            return line.Length - line.TrimStart().Length;
        }

        Assert.AreEqual(Depth(tree[0]), Depth(tree[1]));
        Assert.AreEqual(Depth(tree[1]) + 4, Depth(tree[3]));
    }

    [TestMethod]
    public void Texts_AreThoseOfTheSummary_WithoutAnyPaint()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2, points: 3);

        DisplayList without = deck.Build(Options(HiddenDataTableMode.Off)).DisplayList;
        ScenePage page = deck.Build(Options(HiddenDataTableMode.Auto));

        List<string> added = [.. Runs(page.DisplayList).Skip(Runs(without).Count()).Select(static run => { Assert.IsTrue(run.IsInvisible, run.Text); return run.Text; })];
        ChartSummaryTable table = chart.CreateSummary().Table;
        CollectionAssert.AreEqual(table.Header.Concat(table.Rows.SelectMany(static row => row)).Where(static text => text.Length > 0).ToArray(), added);

        // The metrics of the page know nothing of it.
        Assert.HasCount(deck.Build(Options(HiddenDataTableMode.Off)).Texts.Count, page.Texts);
    }

    [TestMethod]
    [DataRow(HiddenDataTableMode.Off, StructureMode.Tagged, false)]
    [DataRow(HiddenDataTableMode.Auto, StructureMode.None, false)]
    [DataRow(HiddenDataTableMode.Auto, StructureMode.Tagged, true)]
    [DataRow(HiddenDataTableMode.Always, StructureMode.None, true)]
    [DataRow(HiddenDataTableMode.Always, StructureMode.Tagged, true)]
    public void Mode_DecidesWhetherThereIsATable(HiddenDataTableMode mode, StructureMode structure, bool expected)
    {
        using var deck = new ChartTestDeck();
        _ = deck.AddColumns();

        Assert.AreEqual(expected, StructureDump.Of(deck.Build(Options(mode, structure)).DisplayList).Contains("Table", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow(HiddenDataTableMode.Auto)]
    [DataRow(HiddenDataTableMode.Always)]
    public void Decorative_HasNoTable(HiddenDataTableMode mode)
    {
        using var deck = new ChartTestDeck();
        deck.AddColumns().Frame.IsDecorative = true;

        Assert.DoesNotContain("Table", StructureDump.Of(deck.Build(Options(mode)).DisplayList));
    }

    // 2 series of 10 points are 3 rows. 12 cells are 3 rows of a name and 3 values, so that 2 x 7 values are left out.
    [TestMethod]
    public void MaxDataTableCells_CutsTheTable_AndTheLastRowCountsTheRest()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2, points: 10);

        ScenePage page = deck.Build(Options(HiddenDataTableMode.Auto, cells: 12));

        string[] tree = Tree(page);
        Assert.AreEqual(4, tree.Count(static line => line.TrimStart().StartsWith("TR", StringComparison.Ordinal)));
        Assert.AreEqual(12 + 1, tree.Count(static line => line.TrimStart().StartsWith("TH", StringComparison.Ordinal) || line.TrimStart().StartsWith("TD", StringComparison.Ordinal)));
        Assert.AreEqual("14 more values", Runs(page.DisplayList).Last().Text);
        Assert.AreEqual(14, ChartHiddenDataTable.Create(chart, 12).Omitted);
        Assert.AreEqual(0, ChartHiddenDataTable.Create(chart, 33).Omitted);
    }

    private static IEnumerable<(string Text, bool IsInvisible)> Runs(DisplayList list)
    {
        foreach (Command command in list.Commands.ToArray())
        {
            if (command.Opcode == Opcode.DrawGlyphRun)
            {
                DrawGlyphRunView view = command.AsDrawGlyphRun(list.Payloads);
                yield return (((GlyphRun)list.Resources.GlyphRuns[view.GlyphRun]).SourceText, view.FillPaint is null && view.StrokePaint is null);
            }
        }
    }
}
