// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Tables;

/// <summary>The grid, the text and the formatting of a table that is a group of shapes in the file (T22.17.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TableGroupReaderTests
{
    // One master unit is 1587.5 EMU.
    private const long HundredUnits = 158750;

    [TestMethod]
    [Requirement("FR-PPT-300")]
    [Requirement("FR-PPT-301")]
    public void Group_OfThreeRowsAndFourColumns_BecomesATable()
    {
        Table table = TableRecords.Read(TableRecords.Group(1000, 600, [100, 200, 300], TableRecords.Grid([100, 200, 300, 400], [100, 200, 300])));

        Assert.HasCount(3, table.Rows);
        Assert.HasCount(4, table.Columns);
        Assert.AreEqual("1 2 3 4", string.Join(' ', table.Columns.Select(static column => column.Width.Emu / HundredUnits)));
        Assert.AreEqual("1 2 3", string.Join(' ', table.Rows.Select(static row => row.Height.Emu / HundredUnits)));
        Assert.AreEqual(HundredUnits, table.DeclaredTransform!.Offset!.Value.X.Emu);
        Assert.AreEqual(2 * HundredUnits, table.DeclaredTransform.Offset.Value.Y.Emu);
        Assert.AreEqual(10 * HundredUnits, table.DeclaredTransform.Extent!.Value.Width.Emu);
        Assert.IsFalse(table.Rows.SelectMany(static row => row.Cells).Any(static cell => cell.MergeState.IsContinuation));
    }

    [TestMethod]
    [Requirement("FR-PPT-300")]
    public void Edges_OneUnitApart_AreOneEdge()
    {
        Table table = TableRecords.Read(TableRecords.Group(
            400,
            200,
            [100, 100],
            TableRecords.Cell(3001, 0, 0, 200, 100),
            TableRecords.Cell(3002, 201, 0, 400, 101),
            TableRecords.Cell(3003, 0, 101, 201, 200),
            TableRecords.Cell(3004, 200, 100, 400, 200)));

        Assert.HasCount(2, table.Rows);
        Assert.HasCount(2, table.Columns);
        Assert.AreEqual(2 * HundredUnits, table.Columns[0].Width.Emu);
    }

    [TestMethod]
    [Requirement("FR-PPT-300")]
    public void CellsThatOverlap_StayAGroup_AndAreReported()
    {
        var fixture = F.Load(TableRecords.Group(400, 100, [100], TableRecords.Cell(3001, 0, 0, 300, 100), TableRecords.Cell(3002, 200, 0, 400, 100)));

        Assert.HasCount(2, ((GroupShape)fixture.Shapes.Single()).Shapes);
        Assert.AreEqual("PS2225", string.Join(' ', fixture.Codes));
    }

    [TestMethod]
    [Requirement("FR-PPT-300")]
    public void GridWithAHole_AndNestedGroup_StayGroups()
    {
        var hole = F.Load(TableRecords.Group(400, 200, [100, 100], TableRecords.Cell(3001, 0, 0, 200, 100), TableRecords.Cell(3002, 200, 100, 400, 200)));
        var nested = F.Load(TableRecords.Group(400, 100, [100], TableRecords.Cell(3001, 0, 0, 400, 100), PptRecords.Container(0xF003, 0, F.ShapeRecord(0, 3010, F.GroupFlag, []))));

        foreach (F fixture in (F[])[hole, nested])
        {
            _ = Assert.IsInstanceOfType<GroupShape>(fixture.Shapes.Single());
            Assert.AreEqual("PS2225", string.Join(' ', fixture.Codes));
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-301")]
    public void Rows_ThatOnlyMergedCellsCross_ComeFromTheStatedHeights()
    {
        Table table = TableRecords.Read(TableRecords.Group(400, 300, [100, 100, 100], TableRecords.Cell(3001, 0, 0, 200, 300), TableRecords.Cell(3002, 200, 0, 400, 300)));

        Assert.HasCount(3, table.Rows);
        Assert.AreEqual(new TableRange(0, 0, 3, 1), table.GetMergeArea(2, 0));
        Assert.AreEqual(new TableRange(0, 1, 3, 1), table.GetMergeArea(0, 1));
    }

    [TestMethod]
    [Requirement("FR-PPT-303")]
    public void Cells_HaveTheFillAndTheTextBoxOfTheirShapes()
    {
        Table table = TableRecords.Read(TableRecords.Group(
            400,
            100,
            [100],
            TableRecords.Cell(3001, 0, 0, 200, 100, null, (0x0081, 12700), (0x0082, 25400), (0x0083, 38100), (0x0084, 50800), (0x0087, 1), (0x0181, 0x000000FF), (0x01BF, 0x00100010)),
            TableRecords.Cell(3002, 200, 0, 400, 100, null, (0x0088, 2), (0x01BF, 0x00100000))));

        CellFormat first = table[0, 0].Format;
        Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(255, 0, 0)), first.Fill);
        Assert.AreEqual((12700L, 25400L, 38100L, 50800L), (first.MarginLeft!.Value.Emu, first.MarginTop!.Value.Emu, first.MarginRight!.Value.Emu, first.MarginBottom!.Value.Emu));
        Assert.AreEqual(TextAnchor.Center, first.Anchor);
        Assert.IsNull(table[0, 1].Format.Fill);
        Assert.AreEqual(VerticalTextKind.Vertical270, table[0, 1].Format.Vertical);
    }
}
