// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Rendering.Tables;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Docs;

/// <summary>Compiles and runs the code of <c>docs/guides/tables.md</c> (T13.18.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TablesGuideSnippets
{
    [TestMethod]
    public void TheCodeOfTheGuide_IsTheCodeThatRunsHere()
    {
        GuideDocument.AssertCompiled("tables.md", "TablesGuideSnippets.cs");
        GuideDocument.AssertLinks("tables.md");
    }

    [TestMethod]
    public void TheProgramOfTheGuide_Runs()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        Run(presentation);
    }

    private static void Run(Presentation presentation)
    {
        // Creation: rows, columns and a built-in style.
        Table table = presentation.Slides[0].Shapes.Shapes.AddTable(3, 3, BuiltInTableStyle.MediumStyle2Accent1);
        table.SetText(0, 0, "Region");
        table.SetText(1, 0, "North");

        // Styles and regions: the options say which parts of the style show.
        table.Options = table.Options with { FirstRow = true, BandedRows = true, LastColumn = true };
        EffectiveCellFormat header = table.GetEffectiveCellFormat(0, 0);

        // Merges: the origin keeps the text, the covered cells stay in the grid.
        _ = table.MergeCells(new TableRange(2, 0, 1, 3));
        TableRange? area = table.GetMergeArea(2, 1);
        _ = table.UnmergeCells(2, 0);

        // Row growth: a row height is a minimum, and the layout gives what is drawn.
        table.Rows[1].Height = Length.FromPoints(20);
        table.SetText(1, 1, "a long text that does not fit on one line of its column");
        TableLayout layout = TableLayoutEngine.Layout(table);
        Length drawn = layout.EffectiveRowHeights[1];

        // Auto-fit: columns to their content, then the text to a height.
        ColumnFitResult columns = TableAutoFit.AutoFitColumns(table);
        TextShrinkResult shrunk = TableAutoFit.ShrinkTextToFit(table, Length.FromPoints(200));

        Assert.IsNotNull(header.Fill.Value);
        Assert.IsNotNull(area);
        Assert.IsGreaterThan(20, drawn.ToPoints());
        Assert.IsEmpty(columns.OverflowingCells);
        Assert.IsTrue(shrunk.Fits);
    }
}
