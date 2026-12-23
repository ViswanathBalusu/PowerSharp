// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;
using FormatSource = PowerSharp.Tables.FormatSource;

namespace PowerSharp.Tests.Tables;

/// <summary>Inserting rows and columns (FR-TBL-102 to FR-TBL-104), with merged areas that cross the insertion point. Expected values are written out by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-102")]
[Requirement("FR-TBL-103")]
[Requirement("FR-TBL-104")]
[Requirement("FR-TBL-110")]
public sealed class TableInsertTests
{
    private static readonly Fill s_red = Fill.Solid(ColorSpec.FromSrgb(0xFF, 0x00, 0x00));

    [TestMethod]
    public void InsertRows_Before_CopiesHeightFormatAndTextDefaults()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 3, 2);
        table[1, 0].Format.Fill = s_red;
        table[1, 0].Format.Anchor = TextAnchor.Bottom;
        table[1, 0].TextBody!.Paragraphs[0].Properties.Alignment = TextAlignment.Center;
        table[1, 0].TextBody!.Paragraphs[0].EndProperties.Size = Length.FromPoints(30);

        AssertOneStep(presentation, table, () => _ = table.InsertRows(2, 2));

        Assert.HasCount(5, table.Rows);
        for (int r = 2; r <= 3; r++)
        {
            Assert.AreEqual(501, table.Rows[r].Height.Emu);
            Assert.AreEqual(s_red, table[r, 0].Format.Fill);
            Assert.AreEqual(TextAnchor.Bottom, table[r, 0].Format.Anchor);
            Assert.AreEqual(string.Empty, CellText(table[r, 0]));
            Assert.AreEqual(TextAlignment.Center, table[r, 0].TextBody!.Paragraphs[0].Properties.Alignment);
            Assert.AreEqual(Length.FromPoints(30), table[r, 0].TextBody!.Paragraphs[0].EndProperties.Size);
            Assert.IsNull(table[r, 1].Format.Fill);
        }

        Assert.AreEqual("2,0", CellText(table[4, 0]));
    }

    [TestMethod]
    [DataRow(FormatSource.Before, 1, 500L)]
    [DataRow(FormatSource.After, 1, 501L)]
    [DataRow(FormatSource.None, 1, 370_840L)]
    [DataRow(FormatSource.Before, 0, 500L)]
    [DataRow(FormatSource.After, 3, 502L)]
    public void InsertRows_TakesTheHeightOfTheSource(FormatSource source, int index, long height)
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 3, 2);

        TableRow row = table.InsertRows(index, 1, source)[0];

        Assert.AreSame(row, table.Rows[index]);
        Assert.AreEqual(height, row.Height.Emu);
    }

    [TestMethod]
    public void InsertRows_InsideAVerticalArea_GrowsIt_AndOutsideDoesNot()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 4, 3);
        Merge(table, 1, 0, 2, 2);

        AssertOneStep(presentation, table, () => _ = table.InsertRows(2, 2));

        Assert.AreEqual(new TableRange(1, 0, 4, 2), table.GetMergeArea(3, 1));
        Assert.IsTrue(table[2, 0].IsVerticalContinuation);
        Assert.IsTrue(table[2, 1].IsVerticalContinuation && table[2, 1].IsHorizontalContinuation);
        Assert.IsNull(table.GetMergeArea(2, 2));
        _ = table.InsertRows(1, 1);
        Assert.AreEqual(new TableRange(2, 0, 4, 2), table.GetMergeArea(2, 0));
        _ = table.InsertRows(6, 1);
        Assert.AreEqual(new TableRange(2, 0, 4, 2), table.GetMergeArea(5, 0));
        AssertInvariants(table);
    }

    [TestMethod]
    public void InsertColumns_CopiesTheWidth_ExtendsHorizontalAreas_AndWidensTheTable()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 3, 3);
        Merge(table, 0, 0, 1, 3);
        table[1, 1].Format.Fill = s_red;

        AssertOneStep(presentation, table, () => _ = table.InsertColumns(2, 1, keepTableWidth: false));

        CollectionAssert.AreEqual(new long[] { 1000, 1001, 1001, 1002 }, table.Columns.Select(static c => c.Width.Emu).ToArray());
        Assert.AreEqual(new TableRange(0, 0, 1, 4), table.GetMergeArea(0, 2));
        Assert.AreEqual(s_red, table[1, 2].Format.Fill);
        Assert.AreEqual(string.Empty, CellText(table[1, 2]));
        Assert.AreEqual("1,2", CellText(table[1, 3]));
    }

    [TestMethod]
    public void InsertColumns_None_TakesTheAverageWidth()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 1, 3);

        TableColumn column = table.InsertColumns(0, 1, FormatSource.None, keepTableWidth: false)[0];

        Assert.AreEqual(1001, column.Width.Emu);
    }

    [TestMethod]
    public void InsertColumns_KeepsTheWidthOfTheTable_AllColumnsInProportion()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 2, 3);
        table.Columns[0].Width = new Length(3000);
        table.Columns[1].Width = new Length(1000);
        table.Columns[2].Width = new Length(1000);

        AssertOneStep(presentation, table, () => _ = table.InsertColumns(3, 1));

        // 3000, 1000, 1000 and 1000 are 6000 for 5000: the grid lines 3000, 4000, 5000 and 6000 come to 2500, 3333, 4167 and 5000.
        CollectionAssert.AreEqual(new long[] { 2500, 833, 834, 833 }, table.Columns.Select(static c => c.Width.Emu).ToArray());
    }

    // The widths that PowerPoint 16.0 wrote for "insert columns to the left" of the third of these columns (corpus/tables/editing).
    [TestMethod]
    public void InsertColumns_GivesTheWidthsOfPowerPoint()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 1, 3);
        table.Columns[0].Width = new Length(1_270_000);
        table.Columns[1].Width = new Length(1_524_000);
        table.Columns[2].Width = new Length(1_270_000);

        _ = table.InsertColumns(2, 1, FormatSource.After);

        CollectionAssert.AreEqual(new long[] { 967_619, 1_161_143, 967_619, 967_619 }, table.Columns.Select(static c => c.Width.Emu).ToArray());
    }

    [TestMethod]
    public void Insert_BadArguments_Throw()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 2, 2);

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.InsertRows(3, 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.InsertRows(-1, 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.InsertColumns(0, 0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.InsertColumns(0, 1, (FormatSource)7));
        ResourceLimitExceededException limit = Assert.ThrowsExactly<ResourceLimitExceededException>(() => table.InsertRows(0, 50_000));
        Assert.IsNotNull(limit);
        Assert.HasCount(2, table.Rows);
    }
}
