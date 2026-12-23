// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Import.Pdf.Conversion.Tables;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Tests.Conversion.Text;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Tables;

/// <summary>Pages with a table of three columns, 100 points wide each, and three rows, 20 points high each, whose first corner is at (100, 100).</summary>
internal static class TablePage
{
    public static readonly TextConversionOptions Options = new() { DetectTables = true };

    public static readonly string[] Texts = ["Name", "First", "Second", "north", "12", "7", "south", "3", "45"];

    /// <summary>Draws all lines of the grid.</summary>
    public static TextPage Grid(this TextPage page, double width = 1)
    {
        for (int i = 0; i < 4; i++)
        {
            _ = page.Line(100, 100 + (20 * i), 400, 100 + (20 * i), width).Line(100 + (100 * i), 100, 100 + (100 * i), 160, width);
        }

        return page;
    }

    /// <summary>Writes a text into each cell, 5 points from its left side; empty ones stay empty.</summary>
    public static TextPage Cells(this TextPage page, params string[] texts)
    {
        for (int i = 0; i < texts.Length; i++)
        {
            if (texts[i].Length != 0)
            {
                _ = page.Text(105 + (100 * (i % 3)), 113 + (20 * (i / 3)), 10, texts[i]);
            }
        }

        return page;
    }

    public static IReadOnlyList<Rule> Rules(this TextPage page)
    {
        return RuleCollector.Collect(RuleCollector.FindPaths(page.Marks, TextPage.ToSlide));
    }

    public static IReadOnlyList<DetectedGrid> Grids(this TextPage page, long maxCells = 10_000, long budget = WorkBudget.DefaultTotal)
    {
        return new GridBuilder(maxCells, new WorkBudget(page.Guard, budget)).Build(page.Rules());
    }
}
