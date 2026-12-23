// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Import.Pdf.Tests.Fixtures.TaggedFile;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Tables;

/// <summary>Tests of the tables of the structure (T31.21.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-333")]
public sealed class TaggedTableTests
{
    private static readonly PdfImportOptions s_options = new() { DetectTables = true };

    // The cells of the only table by rows; merged ones only once, with their spans.
    private static string Describe(Slide slide)
    {
        Table table = slide.Shapes.Shapes.OfType<Table>().Single();
        return string.Join('|', Enumerable.Range(0, table.Rows.Count).Select(row => string.Join(' ', Enumerable.Range(0, table.Columns.Count).Select(column => table[row, column])
            .Where(static cell => !cell.IsHorizontalContinuation && !cell.IsVerticalContinuation).Select(static cell => (cell.TextBody?.GetPlainText() is { Length: > 0 } text ? text : "_") + (cell.RowSpan * cell.ColumnSpan > 1 ? $"[{cell.RowSpan}x{cell.ColumnSpan}]" : string.Empty)))));
    }

    private static string Cells(params (double X, double Y, string Text)[] cells)
    {
        return string.Concat(cells.Select(static (cell, i) => Show(i, cell.X, cell.Y, cell.Text)));
    }

    [TestMethod]
    public void RowsAndCells_AreATable()
    {
        byte[] file = Create(
            Cells((10, 200, "a"), (100, 200, "b"), (10, 180, "c"), (100, 180, "d")) + Show(4, 10, 250, "before") + Show(5, 10, 100, "after"),
            E("Document", E("P", 4), E("Table", E("THead", E("TR", E("TH", 0), E("TH", 1))), E("TBody", E("TR", E("TH", 2), E("TD", 3)))), E("P", 5)));
        using var presentation = Presentation.Create();
        Slide slide = ImportFile(presentation, file, s_options).Slides[0];
        Assert.AreEqual("TextBox Table TextBox", string.Join(' ', slide.Shapes.Shapes.Select(static shape => shape.Name.Split(' ')[0])));
        Assert.AreEqual("a b|c d", Describe(slide));
        Table table = slide.Shapes.Shapes.OfType<Table>().Single();
        Assert.IsTrue(table.Options is { FirstRow: true, FirstColumn: true });
    }

    [TestMethod]
    public void Spans_BecomeMergedCells()
    {
        const string Wide = "/A << /O /Table /ColSpan 2 >>";
        const string High = "/A << /O /Table /RowSpan 2 >>";
        byte[] file = Create(
            Cells((10, 200, "a wide heading here"), (10, 180, "b"), (100, 180, "c"), (100, 160, "d")),
            E("Table", E("TR", E("TH", 0) with { Entries = Wide }), E("TR", E("TD", 1) with { Entries = High }, E("TD", 2)), E("TR", E("TD", 3))));
        using var presentation = Presentation.Create();
        Assert.AreEqual("a wide heading here[1x2]|b[2x1] c|d", Describe(ImportFile(presentation, file, s_options).Slides[0]));
    }

    [TestMethod]
    public void EmptyAndMissingCells_HaveTheirPlace()
    {
        byte[] file = Create(Cells((10, 200, "a"), (200, 200, "c"), (10, 180, "d")), E("Table", E("TR", E("TD", 0), E("TD"), E("TD", 1)), E("TR", E("TD", 2))));
        using var presentation = Presentation.Create();
        Assert.AreEqual("a _ c|d _ _", Describe(ImportFile(presentation, file, s_options).Slides[0]));
    }

    [TestMethod]
    public void RulesAtTheCells_BecomeTheirBorders()
    {
        const string Rules = "2 w 1 0 0 RG 5 190 m 150 190 l S ";
        byte[] file = Create(Rules + Cells((10, 200, "a"), (100, 200, "b"), (10, 175, "c"), (100, 175, "d")), E("Table", E("TR", E("TD", 0), E("TD", 1)), E("TR", E("TD", 2), E("TD", 3))));
        using var presentation = Presentation.Create();
        Slide slide = ImportFile(presentation, file, s_options).Slides[0];
        Table table = slide.Shapes.Shapes.OfType<Table>().Single();
        Assert.HasCount(1, slide.Shapes.Shapes, "The line is not a shape of its own.");
        Assert.AreEqual(2, table[0, 0].Format.BorderBottom!.Width!.Value.ToPoints());
        Assert.IsNull(table[0, 0].Format.BorderTop);
        Assert.AreEqual(110, (table.GetEffectiveFrame().Value.Y + table.Rows[0].Height).ToPoints(), 0.01);
    }

    [TestMethod]
    public void TextThatIsNotInRowsAndColumns_StaysText()
    {
        byte[] file = Create(Cells((100, 200, "a"), (10, 200, "b"), (10, 180, "c"), (100, 180, "d")), E("Table", E("TR", E("TD", 0), E("TD", 1)), E("TR", E("TD", 2), E("TD", 3))));
        using var presentation = Presentation.Create();
        Slide slide = ImportFile(presentation, file, s_options).Slides[0];
        Assert.IsEmpty(slide.Shapes.Shapes.OfType<Table>());
        Assert.AreEqual("abcd", string.Concat(Texts(slide).Where(char.IsLetter)));
    }

    [TestMethod]
    [DataRow("/A << /O /Table /ColSpan 2000000000 /RowSpan 2000000000 >>")]
    [DataRow("/A << /O /Table /ColSpan -5 /RowSpan 0 >>")]
    public void SpansWithoutMeasure_AreCut(string entries)
    {
        byte[] file = Create(Cells((10, 200, "a"), (10, 180, "b")), E("Table", E("TR", E("TD", 0) with { Entries = entries }), E("TR", E("TD", 1))));
        using var presentation = Presentation.Create();
        Assert.AreEqual("ab", string.Concat(ImportFile(presentation, file, s_options).Slides[0].Shapes.Shapes.SelectMany(static shape => shape is Table table
            ? string.Concat(table.Rows.SelectMany(static row => row.Cells).Select(static cell => cell.TextBody?.GetPlainText())) : ((PowerSharp.Shapes.AutoShape)shape).TextBody!.GetPlainText()!).Where(char.IsLetter)));
    }

    [TestMethod]
    public void WithoutTheOption_ItIsText()
    {
        byte[] file = Create(Cells((10, 200, "a"), (100, 200, "b"), (10, 180, "c"), (100, 180, "d")), E("Table", E("TR", E("TD", 0), E("TD", 1)), E("TR", E("TD", 2), E("TD", 3))));
        using var presentation = Presentation.Create();
        Assert.IsEmpty(ImportFile(presentation, file).Slides[0].Shapes.Shapes.OfType<Table>());
    }
}
