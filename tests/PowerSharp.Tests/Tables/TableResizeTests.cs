// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>Distributing sizes and cloning rows and columns (FR-TBL-107, FR-TBL-109, FR-TBL-112).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-107")]
[Requirement("FR-TBL-109")]
[Requirement("FR-TBL-112")]
public sealed class TableResizeTests
{
    private static readonly Fill s_red = Fill.Solid(ColorSpec.FromSrgb(0xFF, 0x00, 0x00));

    [TestMethod]
    public void Distribute_KeepsTheSum_AndTheLastTakesTheRemainder()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 3, 4);
        table.Columns[1].Width = new Length(10);
        table.Columns[2].Width = new Length(20);
        table.Columns[3].Width = new Length(34);

        AssertOneStep(presentation, table, () => table.DistributeColumns(1, 3));

        CollectionAssert.AreEqual(new long[] { 1000, 21, 21, 22 }, table.Columns.Select(static c => c.Width.Emu).ToArray());
        table.DistributeRows(0, 3);
        CollectionAssert.AreEqual(new long[] { 501, 501, 501 }, table.Rows.Select(static r => r.Height.Emu).ToArray());
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.DistributeRows(1, 3));
    }

    [TestMethod]
    public void SizeSetters_DoNotMoveTheFrame()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 2, 2);
        var transform = new DeclaredTransform(new Point2D(new Length(123), new Length(456)), null, null, null, null);
        table.Transform = transform;

        table.Columns[0].Width = new Length(9000);
        table.Rows[0].Height = new Length(9000);

        Assert.AreEqual(transform, table.Transform);
    }

    [TestMethod]
    public void CloneRows_CopiesTextFormatAndAreas()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 3, 3);
        Merge(table, 1, 0, 1, 2);
        table[1, 0].Format.Fill = s_red;
        table[1, 2].TextBody!.Paragraphs[0].Properties.Alignment = TextAlignment.Right;

        AssertOneStep(presentation, table, () => _ = table.CloneRows(1, 1, 3));

        Assert.HasCount(4, table.Rows);
        Assert.AreEqual(501, table.Rows[3].Height.Emu);
        Assert.AreEqual(new TableRange(3, 0, 1, 2), table.GetMergeArea(3, 1));
        Assert.AreEqual("1,0", CellText(table[3, 0]));
        Assert.AreEqual(s_red, table[3, 0].Format.Fill);
        Assert.AreEqual(TextAlignment.Right, table[3, 2].TextBody!.Paragraphs[0].Properties.Alignment);
        Assert.AreNotSame(table[1, 2].TextBody, table[3, 2].TextBody);
        _ = table[3, 2].TextBody!.Paragraphs[0].AppendRun("x");
        Assert.AreEqual("1,2", CellText(table[1, 2]));
    }

    [TestMethod]
    public void CloneColumns_InsideAnArea_GrowsIt_AndLeavesTheCoveredCopiesEmpty()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 2, 3);
        Merge(table, 0, 0, 1, 3);

        AssertOneStep(presentation, table, () => _ = table.CloneColumns(2, 1, 1));

        Assert.AreEqual(new TableRange(0, 0, 1, 4), table.GetMergeArea(0, 1));
        Assert.AreEqual(string.Empty, CellText(table[0, 1]));
        Assert.AreEqual("1,2", CellText(table[1, 1]));
        CollectionAssert.AreEqual(new long[] { 1000, 1002, 1001, 1002 }, table.Columns.Select(static c => c.Width.Emu).ToArray());
    }

    [TestMethod]
    public void CloneRows_PartOfAVerticalArea_BecomesAnAreaOfItsOwn()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 4, 2);
        Merge(table, 0, 0, 3, 1);

        _ = table.CloneRows(1, 2, 4);

        Assert.AreEqual(new TableRange(4, 0, 2, 1), table.GetMergeArea(5, 0));
        AssertInvariants(table);
    }
}
