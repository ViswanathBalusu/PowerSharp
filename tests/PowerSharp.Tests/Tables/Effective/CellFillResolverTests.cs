// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.Effective.TableStyleFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Tables.Effective;

/// <summary>Cell fills and the table background (FR-TBL-082, FR-TBL-086).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-082")]
[Requirement("FR-TBL-086")]
public sealed class CellFillResolverTests
{
    [TestMethod]
    public void Fill_IsDirect_ThenTheHighestRegion_ThenNone()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 3, 2, new TableOptions { FirstRow = true });
        style[TableRegion.WholeTable] = Part(fill: 10);
        style[TableRegion.FirstRow] = Part(fill: 20);
        table[1, 1].Format.Fill = Fill.Solid(Color(30));

        EffectiveCellFormat header = table.GetEffectiveCellFormat(0, 0);
        EffectiveCellFormat direct = table.GetEffectiveCellFormat(1, 1);

        Assert.AreEqual((byte?)20, Gray(header.Fill));
        Assert.AreEqual(TableRegion.FirstRow, header.Fill.SourceRegion);
        Assert.AreEqual(SourceLevel.ListStyle, header.Fill.Source);
        Assert.AreEqual((byte?)10, Gray(table.GetEffectiveCellFormat(2, 0).Fill));
        Assert.AreEqual((byte?)30, Gray(direct.Fill));
        Assert.AreEqual(SourceLevel.Declared, direct.Fill.Source);

        table.Style = new NoTableStyle();
        Assert.AreEqual(Fill.None, table.GetEffectiveCellFormat(0, 0).Fill.Value);
        Assert.AreEqual(SourceLevel.BuiltInDefault, table.GetEffectiveCellFormat(0, 0).Fill.Source);
    }

    [TestMethod]
    public void MergeArea_HasTheFillOfItsOrigin()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 3, 2, new TableOptions { FirstRow = true });
        style[TableRegion.WholeTable] = Part(fill: 10);
        style[TableRegion.FirstRow] = Part(fill: 20);
        Merge(table, 0, 0, 3, 1);

        Assert.AreEqual((byte?)20, Gray(table.GetEffectiveCellFormat(2, 0).Fill));
        Assert.AreEqual((byte?)10, Gray(table.GetEffectiveCellFormat(2, 1).Fill));
    }

    // Measured in PowerPoint 16.0.
    [TestMethod]
    public void FirstRowAndFirstColumn_AreAboveTheLastOnes_AndCornersFollowThem()
    {
        using Presentation presentation = NewPresentation();
        var all = new TableOptions { FirstRow = true, LastRow = true, FirstColumn = true, LastColumn = true };
        (Table row, TableStyle style) = TableStyleFixtures.Add(presentation, 1, 3, all);
        (Table column, TableStyle other) = TableStyleFixtures.Add(presentation, 3, 1, all);
        foreach (TableStyle each in new[] { style, other })
        {
            each[TableRegion.FirstRow] = Part(fill: 1);
            each[TableRegion.LastRow] = Part(fill: 2);
            each[TableRegion.FirstColumn] = Part(fill: 3);
            each[TableRegion.LastColumn] = Part(fill: 4);
        }

        Assert.AreEqual((byte?)1, Gray(row.GetEffectiveCellFormat(0, 1).Fill));
        Assert.AreEqual((byte?)3, Gray(column.GetEffectiveCellFormat(1, 0).Fill));

        style[TableRegion.NorthWestCell] = Part(fill: 5);
        style[TableRegion.SouthWestCell] = Part(fill: 6);
        style[TableRegion.NorthEastCell] = Part(fill: 7);
        style[TableRegion.SouthEastCell] = Part(fill: 8);
        other[TableRegion.NorthWestCell] = Part(fill: 5);
        other[TableRegion.NorthEastCell] = Part(fill: 7);
        other[TableRegion.SouthWestCell] = Part(fill: 6);
        other[TableRegion.SouthEastCell] = Part(fill: 8);

        Assert.AreEqual((byte?)5, Gray(row.GetEffectiveCellFormat(0, 0).Fill));
        Assert.AreEqual((byte?)7, Gray(row.GetEffectiveCellFormat(0, 2).Fill));
        Assert.AreEqual((byte?)5, Gray(column.GetEffectiveCellFormat(0, 0).Fill));
        Assert.AreEqual((byte?)6, Gray(column.GetEffectiveCellFormat(2, 0).Fill));
    }

    [TestMethod]
    public void MergeArea_ReachingTheLastRow_HasItsFillAndText()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 4, 2, new TableOptions { LastRow = true });
        style[TableRegion.WholeTable] = Part(fill: 10);
        style[TableRegion.LastRow] = Part(fill: 20, text: new TableCellTextStyle(OnOffStyle.On, null, null, Color(21)));
        Merge(table, 1, 0, 3, 1);

        EffectiveCellFormat origin = table.GetEffectiveCellFormat(1, 0);

        Assert.AreEqual((byte?)20, Gray(origin.Fill));
        Assert.AreEqual(true, origin.Text.Bold.Value);
        Assert.AreEqual(Color(21), origin.Text.Color.Value);
        Assert.AreEqual((byte?)10, Gray(table.GetEffectiveCellFormat(1, 1).Fill));
    }

    [TestMethod]
    public void Background_CombinesTheStyleAndTheTable()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 1, 1);
        style.Background = new TableBackgroundStyle(new DirectStyledFill(Fill.Solid(Color(40))), null);

        Assert.AreEqual((byte?)40, Gray(table.GetEffectiveTableFormat().Background));

        table.Background = Fill.None;
        Assert.AreEqual((byte?)40, Gray(table.GetEffectiveTableFormat().Background));

        table.Background = Fill.Solid(Color(50));
        EffectiveTableFormat format = table.GetEffectiveTableFormat();
        Assert.AreEqual((byte?)50, Gray(format.Background));
        Assert.AreEqual((byte?)40, Gray(format.StyleBackground));
        Assert.AreEqual(EffectList.Empty, format.Effects.Value);
    }
}
