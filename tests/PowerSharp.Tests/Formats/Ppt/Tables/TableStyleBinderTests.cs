// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Tables;

/// <summary>Tables from PowerPoint keep their table style (T22.17.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TableStyleBinderTests
{
    [TestMethod]
    [Requirement("FR-PPT-302")]
    [TestCategory(TestCategories.Integration)]
    public void TableOfPowerPoint_HasItsStyleAndHardlyAnyDirectFormatting()
    {
        Table[] tables = [.. PptCorpus.Load("ppt-round-trip").Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<Table>()];

        Assert.IsNotEmpty(tables);
        foreach (Table table in tables)
        {
            Assert.IsNotInstanceOfType<NoTableStyle>(table.Style);
            Assert.IsFalse(table.Rows.SelectMany(static row => row.Cells).Any(static cell => cell.FormatOrNull is { } format && (format.Fill is not null || format.BorderLeft is not null)));
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-302")]
    public void Bind_TakesOutWhatTheStyleSays_AndKeepsWhatDiffers()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        Table styled = slide.Shapes.Shapes.AddTable(3, 2);
        Table flat = slide.Shapes.Shapes.AddTable(3, 2);
        Flatten(styled, flat);
        flat[1, 1].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(1, 200, 3));

        Assert.IsTrue(TableStyleBinder.Bind(flat, styled));

        Assert.AreEqual(styled.Style, flat.Style);
        Assert.AreEqual(styled.Options, flat.Options);
        foreach (TableCell cell in flat.Rows.SelectMany(static row => row.Cells))
        {
            bool isChanged = (cell.RowIndex, cell.ColumnIndex) == (1, 1);
            Assert.AreEqual(isChanged ? Fill.Solid(ColorSpec.FromSrgb(1, 200, 3)) : null, cell.FormatOrNull?.Fill);
            Assert.IsNull(cell.FormatOrNull?.BorderLeft);
            Assert.IsNull(cell.FormatOrNull?.BorderTop);
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-302")]
    public void Bind_KeepsCellsWithoutFillAndLine()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        Table styled = slide.Shapes.Shapes.AddTable(2, 2);
        Table flat = slide.Shapes.Shapes.AddTable(2, 2);
        flat.Style = new NoTableStyle();

        Assert.IsTrue(TableStyleBinder.Bind(flat, styled));

        EffectiveCellFormat format = flat.GetEffectiveCellFormat(0, 0);
        _ = Assert.IsInstanceOfType<NoFill>(format.Fill.Value);
        Assert.IsTrue(format.BorderBottom.Value?.Fill is null or NoFill);
    }

    [TestMethod]
    [Requirement("FR-PPT-302")]
    public void Bind_OfAStyleThatNobodyDefines_LeavesTheTable()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        Table styled = slide.Shapes.Shapes.AddTable(2, 2);
        Table flat = slide.Shapes.Shapes.AddTable(2, 2);
        styled.Style = new TableStyleIdReference(new Guid("11111111-2222-3333-4444-555555555555"));
        flat.Style = new NoTableStyle();

        Assert.IsFalse(TableStyleBinder.Bind(flat, styled));
        _ = Assert.IsInstanceOfType<NoTableStyle>(flat.Style);
    }

    // What a binary file has of a styled table: the formats in effect.
    private static void Flatten(Table styled, Table flat)
    {
        EffectiveCellFormat[] formats = [.. styled.Rows.SelectMany(static row => row.Cells).Select(cell => styled.GetEffectiveCellFormat(cell.RowIndex, cell.ColumnIndex))];
        flat.Style = new NoTableStyle();
        int next = 0;
        foreach (TableCell cell in flat.Rows.SelectMany(static row => row.Cells))
        {
            EffectiveCellFormat format = formats[next++];
            cell.Format.Fill = format.Fill.Value;
            cell.Format.BorderLeft = format.BorderLeft.Value;
            cell.Format.BorderTop = format.BorderTop.Value;
            cell.Format.BorderRight = format.BorderRight.Value;
            cell.Format.BorderBottom = format.BorderBottom.Value;
        }
    }
}
