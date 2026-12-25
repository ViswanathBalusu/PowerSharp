// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Themes;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.Effective.TableStyleFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Tables.Effective;

/// <summary>The effective snapshots, their cache and their invalidation (FR-TBL-087, FR-TBL-088, IR-TBL-006).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-087")]
[Requirement("FR-TBL-088")]
[Requirement("IR-TBL-006")]
public sealed class TableFormatCacheTests
{
    [TestMethod]
    public void Snapshots_AreShared_UntilTheTableOrTheStyleChanges()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 2, 2);
        style[TableRegion.WholeTable] = Part(fill: 10);

        EffectiveCellFormat first = table.GetEffectiveCellFormat(0, 0);
        Assert.AreSame(first, table.GetEffectiveCellFormat(0, 0));
        Assert.AreSame(table.GetEffectiveTableFormat(), table.GetEffectiveTableFormat());

        style[TableRegion.WholeTable] = Part(fill: 11);
        Assert.AreEqual((byte?)11, Gray(table.GetEffectiveCellFormat(0, 0).Fill));
        Assert.AreEqual((byte?)10, Gray(first.Fill));

        table[0, 0].Format.Fill = Fill.Solid(Color(12));
        Assert.AreEqual((byte?)12, Gray(table.GetEffectiveCellFormat(0, 0).Fill));

        table.Options = new TableOptions { FirstRow = true };
        CollectionAssert.Contains(new System.Collections.Generic.List<TableRegion>(table.GetEffectiveCellFormat(0, 0).Regions), TableRegion.FirstRow);
    }

    [TestMethod]
    public void ThemeChanges_InvalidateTheSnapshots()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 1, 1);
        style[TableRegion.WholeTable] = new TableStylePart(null, new TableCellStyle(null, new ReferencedStyledFill(1, Color(5)), null));
        (SlideMaster master, SlideLayout layout) = AddMasterAndLayout(presentation);
        ((Slide)TableStyleResolver.PageOf(table)!).Layout = layout;
        var theme = new Theme();
        theme.Formats.SetFillStyle(0, Fill.Solid(Color(98)));
        master.Theme = theme;
        EffectiveCellFormat before = table.GetEffectiveCellFormat(0, 0);

        master.Theme!.Formats.SetFillStyle(0, Fill.Solid(Color(99)));

        Assert.AreEqual((byte?)98, Gray(before.Fill));
        Assert.AreEqual((byte?)99, Gray(table.GetEffectiveCellFormat(0, 0).Fill));
    }

    [TestMethod]
    public void RegionFormat_IsTheRegionOverTheWholeTable()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 3, 2);
        style[TableRegion.WholeTable] = Part(Borders(10), fill: 10);
        style[TableRegion.Band2Vertical] = Part(fill: 20);

        EffectiveRegionFormat band = table.GetEffectiveRegionFormat(TableRegion.Band2Vertical, 1);

        Assert.AreEqual((byte?)20, Gray(band.Fill));
        Assert.AreEqual(Styled(10), band.Borders.Left);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.GetEffectiveRegionFormat(TableRegion.FirstRow, 3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.GetEffectiveRegionFormat((TableRegion)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.GetEffectiveCellFormat(3, 0));
    }
}
