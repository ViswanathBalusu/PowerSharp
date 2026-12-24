// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>Tables become groups of cells and lines, and our reader makes the same table of them (T22.17.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TableGroupWriterTests
{
    [TestMethod]
    [Requirement("FR-PPT-362")]
    public void Table_IsReadBackWithTheSameGridTextAndFormat()
    {
        var presentation = Presentation.Create();
        Table table = AddTable(presentation, 3, 4);
        table[0, 0].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(10, 20, 30));
        table[1, 1].Format.Anchor = TextAnchor.Center;
        table[1, 1].Format.MarginLeft = Length.FromPoints(3);
        table[2, 3].Format.Vertical = VerticalTextKind.Vertical270;
        table[2, 0].Format.BorderBottom = new LineProperties(Length.FromPoints(3), fill: Fill.Solid(ColorSpec.FromSrgb(1, 2, 3)));

        AssertSame(table, Rewrite(presentation));
    }

    [TestMethod]
    [Requirement("FR-PPT-362")]
    [Requirement("FR-PPT-301")]
    public void MergedCells_AreReadBack()
    {
        var presentation = Presentation.Create();
        Table table = AddTable(presentation, 4, 4);
        _ = table.MergeCells(new TableRange(0, 0, 1, 3));
        _ = table.MergeCells(new TableRange(1, 1, 2, 2));
        _ = table.MergeCells(new TableRange(1, 3, 3, 1));

        AssertSame(table, Rewrite(presentation));
    }

    [TestMethod]
    [Requirement("FR-PPT-362")]
    public void Group_HasTheTableFlag_TheHeights_AndTheCellsBeforeTheLines()
    {
        var presentation = Presentation.Create();
        _ = AddTable(presentation, 2, 2);
        var written = WrittenPpt.Write(presentation, new PptSaveOptions { WriteRoundTripRecords = false });

        WrittenRecord group = written.Slides[^1].All.Last(static record => record.Type == RecordType.OfficeArtSpgrContainer);
        WrittenRecord[] shapes = group.Children;
        Assert.AreEqual(1, shapes[1][RecordType.OfficeArtFSP].Instance);
        int[] types = [.. shapes.Skip(1).Select(static shape => shape[RecordType.OfficeArtFSP].Instance)];
        CollectionAssert.AreEqual(types.OrderBy(static type => type).ToArray(), types);
        Assert.AreEqual(4, types.Count(static type => type == 1), string.Join(' ', types));
        Assert.IsTrue(types.Skip(4).All(static type => type == 20));
        Assert.IsTrue(shapes.Skip(1).Take(4).All(static shape => shape.Has(RecordType.OfficeArtClientTextbox)));
    }

    [TestMethod]
    [Requirement("FR-PPT-362")]
    public void TableStyle_WithoutRoundTripRecords_IsReported()
    {
        var presentation = Presentation.Create();
        _ = AddTable(presentation, 2, 2);

        ConversionReport without = PptConversionPlanner.Default.Plan(presentation, new PptSaveOptions { WriteRoundTripRecords = false }, DocumentFormat.Ppt).Report;
        ConversionReport with = PptConversionPlanner.Default.Plan(presentation, new PptSaveOptions(), DocumentFormat.Ppt).Report;

        ConversionLoss loss = without.Losses.Single(static loss => loss.Code == "PS2249");
        Assert.AreEqual((ConversionLossKind.Flattened, LossSeverity.Info, "table.style"), (loss.Kind, loss.Severity, loss.Feature));
        Assert.IsFalse(with.Losses.Any(static loss => loss.Code == "PS2249"));
    }

    [TestMethod]
    [Requirement("FR-PPT-302")]
    [TestCategory(TestCategories.Integration)]
    public void TableOfPowerPoint_IsReadBackEqual()
    {
        Presentation original = PptCorpus.Load("ppt-round-trip");
        Table[] tables = [.. original.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<Table>()];
        Assert.IsNotEmpty(tables);

        var written = WrittenPpt.Write(original);
        Table[] again = [.. written.Presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<Table>()];

        Assert.HasCount(tables.Length, again);
        for (int i = 0; i < tables.Length; i++)
        {
            AssertSame(tables[i], again[i]);
        }
    }

    internal static void AssertSame(Table expected, Table actual)
    {
        Assert.HasCount(expected.Rows.Count, actual.Rows);
        Assert.HasCount(expected.Columns.Count, actual.Columns);
        for (int i = 0; i < expected.Columns.Count; i++)
        {
            Assert.AreEqual(expected.Columns[i].Width.Emu, actual.Columns[i].Width.Emu, 1600, $"column {i}");
        }

        for (int row = 0; row < expected.Rows.Count; row++)
        {
            Assert.AreEqual(expected.Rows[row].Height.Emu, actual.Rows[row].Height.Emu, 1600, $"row {row}");
            for (int column = 0; column < expected.Columns.Count; column++)
            {
                string place = $"cell {row}, {column}";
                Assert.AreEqual(expected.GetMergeArea(row, column), actual.GetMergeArea(row, column), place);
                Assert.AreEqual(TextOf(expected[row, column]), TextOf(actual[row, column]), place);
                Assert.AreEqual(Describe(expected, row, column), Describe(actual, row, column), place);
            }
        }
    }

    private static string Describe(Table table, int row, int column)
    {
        if (table[row, column].MergeState.IsContinuation)
        {
            return string.Empty;
        }

        EffectiveCellFormat format = table.GetEffectiveCellFormat(row, column);
        return string.Join(
            " | ",
            Of(format.Fill.Value),
            Of(format.BorderLeft.Value),
            Of(format.BorderTop.Value),
            Of(format.BorderRight.Value),
            Of(format.BorderBottom.Value),
            format.Anchor.Value,
            format.Vertical.Value,
            format.MarginLeft.Value.Emu,
            format.MarginTop.Value.Emu);

        string Of(object? value)
        {
            EffectiveTheme theme = TableStyleResolver.PageOf(table)!.GetEffectiveTheme();
            return value switch
            {
                SolidFill solid => Quantization.ToRgb24(theme.Resolve(solid.Color)).ToString()!,
                LineProperties { Fill: SolidFill } line => line.Width?.Emu + " " + Of(line.Fill),
                _ => "none",
            };
        }
    }

    private static string TextOf(TableCell cell)
    {
        return string.Join('\r', cell.TextBody?.Paragraphs.Select(static paragraph => string.Concat(paragraph.Items.OfType<Run>().Select(static run => run.Text))) ?? []);
    }

    private static Table AddTable(Presentation presentation, int rows, int columns)
    {
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        Table table = slide.Shapes.Shapes.AddTable(rows, columns);
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                _ = table[row, column].EnsureTextBody().Paragraphs[0].AppendRun($"Cell {row} {column}");
            }
        }

        return table;
    }

    private static Table Rewrite(Presentation presentation)
    {
        var written = WrittenPpt.Write(presentation, new PptSaveOptions { WriteRoundTripRecords = false });
        Assert.IsFalse(written.ReadCodes.Contains("PS2225"), string.Join('\n', written.ReadMessages));
        return written.Presentation.Slides[0].Shapes.Descendants().OfType<Table>().Single();
    }
}
