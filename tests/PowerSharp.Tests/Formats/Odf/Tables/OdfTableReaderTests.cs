// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Tables;

namespace PowerSharp.Tests.Formats.Odf.Tables;

/// <summary>Tests of tables in frames: grid, repeats, spans and repairs (T23.09.01, FR-ODP-230 to FR-ODP-233).</summary>
[TestClass]
public sealed class OdfTableReaderTests
{
    [TestMethod]
    public void Read_ColumnsRowsAndCells_WithTheirSizes()
    {
        using var run = new OdfReadRun();

        Table table = OdfTableRun.Read(run, OdfTableRun.Frame(
            "<table:table-column table:style-name=\"co1\" table:number-columns-repeated=\"2\"/><table:table-column table:style-name=\"co2\"/>"
            + "<table:table-row table:style-name=\"ro1\">" + OdfTableRun.Cell("a") + OdfTableRun.Cell("b") + OdfTableRun.Cell("c") + "</table:table-row>"
            + "<table:table-row table:style-name=\"ro2\">" + OdfTableRun.Cell("d") + OdfTableRun.Cell("e") + OdfTableRun.Cell("f") + "</table:table-row>",
            "table:name=\"Prices\""));

        Assert.AreEqual("a|b|c / d|e|f", OdfTableRun.Texts(table));
        CollectionAssert.AreEqual(new[] { OdfReadRun.Cm(3), OdfReadRun.Cm(3), OdfReadRun.Cm(6) }, table.Columns.Select(static c => c.Width.Emu).ToArray());
        CollectionAssert.AreEqual(new[] { OdfReadRun.Cm(2), OdfReadRun.Cm(4) }, table.Rows.Select(static r => r.Height.Emu).ToArray());
        Assert.AreEqual((OdfReadRun.Cm(1), OdfReadRun.Cm(2), OdfReadRun.Cm(12), OdfReadRun.Cm(6)), OdfReadRun.Box(table));
        Assert.AreEqual("Prices", table.Name);
        Assert.IsEmpty(run.ShapeCodes);
    }

    [TestMethod]
    public void Read_RepeatedCellsAndRows_AreCopies()
    {
        using var run = new OdfReadRun();

        Table table = OdfTableRun.Read(run, OdfTableRun.Frame(
            "<table:table-column table:number-columns-repeated=\"3\"/>"
            + "<table:table-row table:number-rows-repeated=\"2\">" + OdfTableRun.Cell("x", "table:number-columns-repeated=\"2\"") + OdfTableRun.Cell("y") + "</table:table-row>"));

        Assert.AreEqual("x|x|y / x|x|y", OdfTableRun.Texts(table));

        // No size is given: the frame is shared out.
        CollectionAssert.AreEqual(new[] { OdfReadRun.Cm(4), OdfReadRun.Cm(4), OdfReadRun.Cm(4) }, table.Columns.Select(static c => c.Width.Emu).ToArray());
        CollectionAssert.AreEqual(new[] { OdfReadRun.Cm(3), OdfReadRun.Cm(3) }, table.Rows.Select(static r => r.Height.Emu).ToArray());
    }

    [TestMethod]
    public void Read_Spans_AreMergedAreas()
    {
        using var run = new OdfReadRun();

        Table table = OdfTableRun.Read(run, OdfTableRun.Frame(
            "<table:table-column table:number-columns-repeated=\"3\"/>"
            + "<table:table-row>" + OdfTableRun.Cell("a") + OdfTableRun.Cell("m", "table:number-columns-spanned=\"2\" table:number-rows-spanned=\"2\"") + "<table:covered-table-cell/></table:table-row>"
            + "<table:table-row>" + OdfTableRun.Cell("b") + "<table:covered-table-cell table:number-columns-repeated=\"2\"/></table:table-row>"));

        Assert.AreEqual("a|m|* / b|*|*", OdfTableRun.Texts(table));
        Assert.AreEqual((2, 2), (table[0, 1].RowSpan, table[0, 1].ColumnSpan));
        Assert.IsEmpty(run.ShapeCodes);
    }

    [TestMethod]
    public void Read_RaggedRows_ArePaddedAndReported()
    {
        using var run = new OdfReadRun();

        Table table = OdfTableRun.Read(run, OdfTableRun.Frame(
            "<table:table-column table:number-columns-repeated=\"2\"/>"
            + "<table:table-row>" + OdfTableRun.Cell("a") + "</table:table-row><table:table-row>" + OdfTableRun.Cell("b") + OdfTableRun.Cell("c") + OdfTableRun.Cell("d") + "</table:table-row>"));

        Assert.AreEqual((2, 3), (table.Rows.Count, table.Columns.Count));
        Assert.AreEqual("a|| / b|c|d", OdfTableRun.Texts(table));
        Assert.AreEqual(1, run.Count("PS2327"));
    }

    [TestMethod]
    public void Read_SpansThatLeaveTheGridOrOverlap_AreCutAndReported()
    {
        using var run = new OdfReadRun();

        Table table = OdfTableRun.Read(run, OdfTableRun.Frame(
            "<table:table-column table:number-columns-repeated=\"2\"/>"
            + "<table:table-row>" + OdfTableRun.Cell("a", "table:number-rows-spanned=\"2\"") + OdfTableRun.Cell("b", "table:number-columns-spanned=\"9\" table:number-rows-spanned=\"9\"") + "</table:table-row>"
            + "<table:table-row>" + OdfTableRun.Cell("c", "table:number-columns-spanned=\"2\"") + "<table:covered-table-cell/></table:table-row>"));

        Assert.AreEqual((2, 1), (table[0, 0].RowSpan, table[0, 0].ColumnSpan));
        Assert.AreEqual((2, 1), (table[0, 1].RowSpan, table[0, 1].ColumnSpan));
        Assert.AreEqual(1, run.Count("PS2327"));
    }

    [TestMethod]
    public void Read_HeaderRowsAndGroups_AreRowsAndColumnsOfTheTable()
    {
        using var run = new OdfReadRun();

        Table table = OdfTableRun.Read(run, OdfTableRun.Frame(
            "<table:table-columns><table:table-column table:style-name=\"co1\"/></table:table-columns><table:table-column table:style-name=\"co2\"/>"
            + "<table:table-header-rows><table:table-row>" + OdfTableRun.Cell("h") + OdfTableRun.Cell("i") + "</table:table-row></table:table-header-rows>"
            + "<table:table-rows><table:table-row>" + OdfTableRun.Cell("a") + OdfTableRun.Cell("b") + "</table:table-row></table:table-rows>"));

        Assert.AreEqual("h|i / a|b", OdfTableRun.Texts(table));
        Assert.IsTrue(table.Options.FirstRow);
    }

    [TestMethod]
    public void Read_ParagraphsAndListsOfACell_AreItsText()
    {
        using var run = new OdfReadRun();

        Table table = OdfTableRun.Read(run, OdfTableRun.Frame(
            "<table:table-row><table:table-cell><text:p>one</text:p><text:list><text:list-item><text:p>two</text:p></text:list-item></text:list></table:table-cell></table:table-row>"));

        Assert.AreEqual("one+two", OdfTableRun.Texts(table));
    }

    [TestMethod]
    public void Read_AFrameWithoutASize_HasThatOfTheTable()
    {
        using var run = new OdfReadRun();

        Table table = OdfTableRun.Read(run, OdfTableRun.Frame(
            "<table:table-column table:style-name=\"co1\"/><table:table-row table:style-name=\"ro1\">" + OdfTableRun.Cell("a") + "</table:table-row>", size: string.Empty));

        Assert.AreEqual((OdfReadRun.Cm(1), OdfReadRun.Cm(2), OdfReadRun.Cm(3), OdfReadRun.Cm(2)), OdfReadRun.Box(table));
    }

    [TestMethod]
    public void Read_ThePreviewImageOfATable_IsNotKept()
    {
        using var run = new OdfReadRun();
        string frame = OdfTableRun.Frame("<table:table-row>" + OdfTableRun.Cell("a") + "</table:table-row>")
            .Replace("</draw:frame>", "<draw:image xlink:href=\"Pictures/TablePreview1.svm\"/></draw:frame>", StringComparison.Ordinal);

        Table table = OdfTableRun.Read(run, frame);

        Assert.IsEmpty(table.Preserved);
        Assert.IsEmpty(run.ShapeCodes);
    }

    [TestMethod]
    public void Read_RepeatsBeyondTheLimits_AreRefusedBeforeAnythingIsMade()
    {
        foreach (string rows in new[]
        {
            "<table:table-row table:number-rows-repeated=\"2000000000\"><table:table-cell/></table:table-row>",
            "<table:table-row><table:table-cell table:number-columns-repeated=\"2000000000\"/></table:table-row>",
            "<table:table-column table:number-columns-repeated=\"2000000000\"/><table:table-row><table:table-cell/></table:table-row>",
        })
        {
            using var run = new OdfReadRun();

            ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.ReadShapes(OdfTableRun.Frame(rows)));

            Assert.AreEqual("PS0511", error.Code.Value);
        }
    }

    [TestMethod]
    [DataRow(new long[] { 100, 300 }, 200L, new long[] { 50, 150 })]
    [DataRow(new long[] { 10, 10, 10 }, 100L, new long[] { 33, 33, 33 })]
    [DataRow(new long[] { 0, 0 }, 100L, new long[] { 0, 0 })]
    public void Fit_KeepsTheProportionsAndFillsTheFrame(long[] sizes, long total, long[] expected)
    {
        const long Scale = 1_000_000;

        Length[] fitted = OdfTableReader.Fit([.. sizes.Select(static size => new Length(size * Scale))], new Length(total * Scale));

        CollectionAssert.AreEqual(expected, fitted.Select(static size => (long)Math.Round(size.Emu / (double)Scale)).ToArray());
        Assert.AreEqual(sizes.Sum() == 0 ? 0 : total * Scale, fitted.Sum(static size => size.Emu));
    }

    [TestMethod]
    public void Read_TableStyle_GivesDirectionAndBackground()
    {
        using var run = new OdfReadRun();

        Table table = OdfTableRun.Read(
            run,
            OdfTableRun.Frame("<table:table-row>" + OdfTableRun.Cell("a") + "</table:table-row>", "table:style-name=\"ta1\""),
            "<style:style style:name=\"ta1\" style:family=\"table\"><style:table-properties style:writing-mode=\"rl-tb\" fo:background-color=\"#102030\"/></style:style>");

        Assert.IsTrue(table.Options.RightToLeft);
        Assert.AreEqual(OdfTableRun.Rgb("102030"), ((SolidFill)table.Background!).Color.Srgb);
    }
}
