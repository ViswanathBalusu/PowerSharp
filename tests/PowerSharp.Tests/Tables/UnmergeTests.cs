// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;
using static PowerSharp.Tests.Tables.TableSplitTests;

namespace PowerSharp.Tests.Tables;

/// <summary>
/// Unmerging (FR-TBL-028) and borders set on cells and merged areas (FR-TBL-048). The cells that get a border are those that PowerPoint 16.0 build 20625 wrote,
/// with the covered cells along the edge of an area added.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-028")]
[Requirement("FR-TBL-048")]
public sealed class UnmergeTests
{
    [TestMethod]
    public void Unmerge_KeepsTheText_AndGivesTheOriginsDefaultsAndFormatting()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 2, 2);
        _ = table.MergeCells(new TableRange(0, 0, 2, 2));
        table[0, 0].Format.Fill = new SolidFill(ColorSpec.FromSrgb(255, 0, 0));
        table[1, 1].Format.Fill = new SolidFill(ColorSpec.FromSrgb(0, 255, 0));
        Paragraph last = table[0, 0].TextBody!.Paragraphs[^1];
        last.Properties.Alignment = TextAlignment.Center;
        last.EndProperties.Size = Length.FromPoints(12);

        AssertOneStep(presentation, table, () => Assert.HasCount(4, table.UnmergeCells(1, 1)));

        Assert.IsNull(table.GetMergeArea(0, 0));
        Assert.AreEqual("0,0|0,1|1,0|1,1", CellText(table[0, 0]));
        Paragraph empty = table[1, 1].TextBody!.Paragraphs.Single();
        Assert.AreEqual(TextAlignment.Center, empty.Properties.Alignment);
        Assert.AreEqual(Length.FromPoints(12), empty.EndProperties.Size);
        Assert.AreEqual(table[0, 0].Format.Fill, table[1, 1].Format.Fill);
    }

    [TestMethod]
    public void Unmerge_AnUnmergedCell_ChangesNothing()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 2, 2);
        long version = presentation.Version;

        Assert.AreSame(table[1, 0], table.UnmergeCells(1, 0).Single());

        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Border_OfACell_GoesToBothSidesOfTheEdge_AsOneStep()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 3, 3);
        LineProperties line = Line(4);

        AssertOneStep(presentation, table, () => table[1, 1].Format.BorderTop = line);

        Assert.AreEqual(line, table[1, 1].Format.BorderTop);
        Assert.AreEqual(line, table[0, 1].Format.BorderBottom);
        table[1, 1].Format.BorderLeft = line;
        Assert.AreEqual(line, table[1, 0].Format.BorderRight);
        table[1, 1].Format.BorderTop = null;
        Assert.IsNull(table[0, 1].Format.BorderBottom);
    }

    // A 2 x 2 area at (1, 1) of a 4 x 4 table.
    [TestMethod]
    public void Border_OfAMergedArea_SetsTheWholeSide()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 4, 4);
        _ = table.MergeCells(new TableRange(1, 1, 2, 2));
        LineProperties line = Line(4);

        AssertOneStep(presentation, table, () => table[1, 1].Format.BorderRight = line);

        Assert.AreEqual(line, table[1, 1].Format.BorderRight);
        Assert.AreEqual(line, table[1, 2].Format.BorderRight);
        Assert.AreEqual(line, table[2, 2].Format.BorderRight);
        Assert.AreEqual(line, table[1, 3].Format.BorderLeft);
        Assert.AreEqual(line, table[2, 3].Format.BorderLeft);
        Assert.IsNull(table[2, 1].Format.BorderRight);
        Assert.AreEqual(line, table.GetEffectiveCellFormat(2, 2).BorderRight.Value);
    }

    // A border beside the second row of an area does not reach the origin, which PowerPoint would draw along the first row.
    [TestMethod]
    public void Border_BesideAnArea_ReachesTheOriginOnlyInItsRow()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 3, 2);
        _ = table.MergeCells(new TableRange(0, 0, 2, 1));
        LineProperties lower = Line(4);
        LineProperties upper = Line(6);

        table[1, 1].Format.BorderLeft = lower;
        Assert.IsNull(table[0, 0].Format.BorderRight);
        Assert.AreEqual(lower, table[1, 0].Format.BorderRight);
        Assert.AreEqual(lower, table.GetEffectiveCellFormat(1, 1).BorderLeft.Value);

        table[0, 1].Format.BorderLeft = upper;
        Assert.AreEqual(upper, table[0, 0].Format.BorderRight);
    }

    [TestMethod]
    public void ClearDirectFormatting_RemovesBothSides()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 2, 1);
        table[1, 0].Format.BorderTop = Line(4);

        table.ClearDirectFormatting(new TableRange(1, 0, 1, 1));

        Assert.IsNull(table[0, 0].Format.BorderBottom);
        Assert.IsNull(table[1, 0].Format.BorderTop);
    }
}
