// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.Tests.Formats.Odf.Tables;

/// <summary>Tests of the styles of cells: borders, padding, alignment, direction, fill and text (T23.09.02, FR-ODP-234).</summary>
[TestClass]
public sealed class OdfCellStyleMapperTests
{
    // 1 pt is 12,700 EMU, 1 cm is 360,000, 1 in is 914,400.
    [TestMethod]
    [DataRow("1pt solid #ff0000", null, 12700L, null, CompoundLine.Single, "FF0000")]
    [DataRow("0.06pt solid #000000", null, 762L, null, CompoundLine.Single, "000000")]
    [DataRow("#00ff00 2pt dashed", null, 25400L, PresetLineDash.Dash, CompoundLine.Single, "00FF00")]
    [DataRow("dotted 0.1cm #0000ff", null, 36000L, PresetLineDash.SystemDot, CompoundLine.Single, "0000FF")]
    [DataRow("2pt dash-dot #123456", null, 25400L, PresetLineDash.DashDot, CompoundLine.Single, "123456")]
    [DataRow("2pt dash-dot-dot #123456", null, 25400L, PresetLineDash.LargeDashDotDot, CompoundLine.Single, "123456")]
    [DataRow("2pt fine-dashed #123456", null, 25400L, PresetLineDash.SystemDash, CompoundLine.Single, "123456")]
    [DataRow("3pt double #800080", null, 38100L, null, CompoundLine.Double, "800080")]
    [DataRow("3pt double #800080", "0.05cm 0.08cm 0.05cm", 64800L, null, CompoundLine.Double, "800080")]
    public void TryParseBorder_ReadsWidthStyleAndColorInAnyOrder(string text, string? widths, long width, PresetLineDash? dash, CompoundLine compound, string color)
    {
        Assert.IsTrue(OdfCellStyleMapper.TryParseBorder(text, widths, out LineProperties line));

        Assert.AreEqual(width, line.Width!.Value.Emu);
        Assert.AreEqual(dash, (line.Dash as PresetDash)?.Value is PresetLineDash.Solid ? null : (line.Dash as PresetDash)?.Value);
        Assert.AreEqual(compound, line.Compound ?? CompoundLine.Single);
        Assert.AreEqual(OdfTableRun.Rgb(color), ((SolidFill)line.Fill!).Color.Srgb);
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("hidden")]
    [DataRow("0cm solid #000000")]
    public void TryParseBorder_NoLine_HasNoFill(string text)
    {
        Assert.IsTrue(OdfCellStyleMapper.TryParseBorder(text, null, out LineProperties line));

        Assert.IsInstanceOfType<NoFill>(line.Fill);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("1pt wobbly #000000")]
    [DataRow("1pt 2pt solid #000000")]
    [DataRow("1pt solid #00000g")]
    public void TryParseBorder_Garbage_IsRefused(string text)
    {
        Assert.IsFalse(OdfCellStyleMapper.TryParseBorder(text, null, out _));
    }

    [TestMethod]
    public void Read_PaddingAlignmentAndFill_InTheFormOfTheStandard()
    {
        using var run = new OdfReadRun();

        CellFormat format = ReadCell(run, "<style:table-cell-properties fo:padding=\"0.1cm\" fo:padding-left=\"0.5cm\" style:vertical-align=\"bottom\" fo:background-color=\"#ffcc00\"/>");

        Assert.AreEqual((OdfReadRun.Cm(0.5), OdfReadRun.Cm(0.1), OdfReadRun.Cm(0.1), OdfReadRun.Cm(0.1)), (format.MarginLeft!.Value.Emu, format.MarginTop!.Value.Emu, format.MarginRight!.Value.Emu, format.MarginBottom!.Value.Emu));
        Assert.AreEqual(TextAnchor.Bottom, format.Anchor);
        Assert.AreEqual(OdfTableRun.Rgb("FFCC00"), ((SolidFill)format.Fill!).Color.Srgb);
    }

    [TestMethod]
    public void Read_PaddingAlignmentAndFill_InTheFormOfLibreOffice()
    {
        using var run = new OdfReadRun();

        CellFormat format = ReadCell(
            run,
            "<loext:graphic-properties draw:fill=\"solid\" draw:fill-color=\"#336699\" draw:opacity=\"40%\" draw:textarea-vertical-align=\"middle\" fo:padding-top=\"0.2cm\" fo:padding-bottom=\"0.3cm\" fo:padding-left=\"0.4cm\" fo:padding-right=\"0.5cm\"/>"
            + "<style:paragraph-properties fo:border-left=\"1pt solid #ff0000\" fo:border-right=\"none\"/>");

        Assert.AreEqual(TextAnchor.Center, format.Anchor);
        Assert.AreEqual((OdfReadRun.Cm(0.4), OdfReadRun.Cm(0.2)), (format.MarginLeft!.Value.Emu, format.MarginTop!.Value.Emu));
        var fill = (SolidFill)format.Fill!;
        Assert.AreEqual(OdfTableRun.Rgb("336699"), fill.Color.Srgb);
        Assert.HasCount(1, fill.Color.Transforms);
        Assert.AreEqual(12700, format.BorderLeft!.Width!.Value.Emu);
    }

    [TestMethod]
    [DataRow("style:rotation-angle=\"90\"", VerticalTextKind.Vertical270)]
    [DataRow("style:rotation-angle=\"270\"", VerticalTextKind.Vertical)]
    [DataRow("style:writing-mode=\"tb-rl\"", VerticalTextKind.EastAsianVertical)]
    public void Read_Direction_OfTheText(string attributes, VerticalTextKind expected)
    {
        using var run = new OdfReadRun();

        Assert.AreEqual(expected, ReadCell(run, "<style:table-cell-properties " + attributes + "/>").Vertical);
    }

    [TestMethod]
    public void Read_BorderOfASharedEdge_IsTheWiderOne()
    {
        using var run = new OdfReadRun();

        Table table = OdfTableRun.Read(
            run,
            OdfTableRun.Frame("<table:table-row>" + OdfTableRun.Cell("a", "table:style-name=\"a\"") + OdfTableRun.Cell("b", "table:style-name=\"b\"") + "</table:table-row>"),
            OdfTableRun.CellStyle("a", "<style:table-cell-properties fo:border=\"1pt solid #ff0000\"/>") + OdfTableRun.CellStyle("b", "<style:table-cell-properties fo:border=\"3pt solid #0000ff\"/>"));

        Assert.AreEqual(38100, table.GetEffectiveCellFormat(0, 0).BorderRight.Value!.Width!.Value.Emu);
        Assert.AreEqual(38100, table.GetEffectiveCellFormat(0, 1).BorderLeft.Value!.Width!.Value.Emu);
        Assert.AreEqual(12700, table.GetEffectiveCellFormat(0, 0).BorderLeft.Value!.Width!.Value.Emu);
    }

    [TestMethod]
    public void Read_TextOfACell_HasTheTextPropertiesOfItsStyle()
    {
        using var run = new OdfReadRun();

        Table table = OdfTableRun.Read(
            run,
            OdfTableRun.Frame("<table:table-row>" + OdfTableRun.Cell("a", "table:style-name=\"a\"") + "</table:table-row>"),
            OdfTableRun.CellStyle("a", "<style:paragraph-properties fo:text-align=\"center\"/><style:text-properties fo:font-size=\"20pt\" fo:font-weight=\"bold\" fo:color=\"#102030\"/>"));

        Paragraph paragraph = table[0, 0].TextBody!.Paragraphs[0];
        RunProperties text = paragraph.Runs.First().Properties;
        Assert.AreEqual(TextAlignment.Center, paragraph.Properties.Alignment);
        Assert.AreEqual(Length.FromPoints(20), text.Size);
        Assert.IsTrue(text.Bold);
        Assert.AreEqual(OdfTableRun.Rgb("102030"), ((SolidFill)text.Fill!).Color.Srgb);
    }

    [TestMethod]
    public void Read_DefaultCellStyleOfRowAndColumn_CountWhereTheCellHasNone()
    {
        using var run = new OdfReadRun();
        string automatic = string.Concat(new[] { ("c", "110000"), ("r", "220000"), ("x", "330000") }.Select(static s => OdfTableRun.CellStyle(s.Item1, "<style:table-cell-properties fo:background-color=\"#" + s.Item2 + "\"/>")));

        Table table = OdfTableRun.Read(
            run,
            OdfTableRun.Frame(
                "<table:table-column table:default-cell-style-name=\"c\"/><table:table-column/>"
                + "<table:table-row table:default-cell-style-name=\"r\">" + OdfTableRun.Cell("a", "table:style-name=\"x\"") + OdfTableRun.Cell("b") + "</table:table-row>"
                + "<table:table-row>" + OdfTableRun.Cell("c") + OdfTableRun.Cell("d") + "</table:table-row>"),
            automatic);

        Assert.AreEqual("330000 220000 110000", string.Join(' ', new[] { table[0, 0], table[0, 1], table[1, 0] }.Select(static cell => ((SolidFill)cell.Format.Fill!).Color.Srgb.ToHex())));
    }

    private static CellFormat ReadCell(OdfReadRun run, string properties)
    {
        return OdfTableRun.Read(
            run, OdfTableRun.Frame("<table:table-row>" + OdfTableRun.Cell("a", "table:style-name=\"ce1\"") + "</table:table-row>"), OdfTableRun.CellStyle("ce1", properties))[0, 0].Format;
    }
}
