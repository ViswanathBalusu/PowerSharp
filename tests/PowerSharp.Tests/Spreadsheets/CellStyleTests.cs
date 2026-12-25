// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of the look of cells (T31.26.05, FR-IMP-421, FR-IMP-422).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CellStyleTests
{
    private static readonly Rgb24 s_automatic = new(1, 2, 3);

    private static readonly string[] s_theme = ["000001", "FFFFFE", "000002", "FFFFFD", "A10000", "A20000", "A30000", "A40000", "A50000", "A60000", "B10000", "B20000"];

    [TestMethod]
    [Requirement("FR-IMP-421")]
    public void Styles_ResolveWhatTheFormatRefersTo()
    {
        using Workbook workbook = SheetPackages.Open(
            "<cols><col min=\"3\" max=\"3\" width=\"9\" style=\"2\"/></cols><sheetData><row r=\"1\"><c r=\"A1\" s=\"1\"><v>1</v></c><c r=\"B1\"/></row><row r=\"2\" s=\"1\" customFormat=\"1\"/></sheetData>",
            null, null, null, SheetPackages.Styles(
                "<fonts><font><sz val=\"11\"/><name val=\"Base\"/><scheme val=\"minor\"/></font>"
                + "<font><b/><i val=\"0\"/><strike val=\"true\"/><u/><sz val=\"9.5\"/><color theme=\"1\"/><name val=\"Other\"/><vertAlign val=\"subscript\"/></font></fonts>"
                + "<fills><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"80FF0000\"/><bgColor indexed=\"64\"/></patternFill></fill>"
                + "<fill><gradientFill degree=\"90\"><stop position=\"0\"><color rgb=\"FF00FF00\"/></stop><stop position=\"1\"><color auto=\"1\"/></stop></gradientFill></fill></fills>"
                + "<borders><border><left/><right/><top/><bottom/><diagonal/></border>"
                + "<border diagonalUp=\"1\"><left style=\"thin\"><color auto=\"1\"/></left><end style=\"double\"/><top style=\"none\"/><diagonal style=\"hair\"/></border></borders>"
                + "<cellXfs><xf/><xf numFmtId=\"2\" fontId=\"1\" fillId=\"1\" borderId=\"1\" applyFont=\"0\" applyFill=\"0\"><alignment horizontal=\"center\" vertical=\"top\" wrapText=\"1\" indent=\"2\" textRotation=\"90\" readingOrder=\"2\"/><protection hidden=\"1\"/></xf>"
                + "<xf fillId=\"2\" fontId=\"77\"/></cellXfs>"));
        CellStyleTable styles = workbook.Styles;
        CellStyle style = styles[workbook.GetCell("A1").StyleIndex];

        Assert.AreEqual("1.00", workbook.GetCell("A1").FormattedText);
        Assert.AreEqual(new CellFont { Name = "Base", Size = 11, Scheme = CellFontScheme.Minor }, styles.DefaultFont);
        Assert.AreEqual(
            new CellFont
            {
                Name = "Other",
                Size = 9.5,
                Bold = true,
                Strikethrough = true,
                Underline = CellUnderline.Single,
                Script = CellScript.Subscript,
                Color = new WorkbookColor(WorkbookColorKind.Theme, default, 1, 0),
            },
            style.Font);
        Assert.AreEqual(
            new CellFill("solid", new WorkbookColor(WorkbookColorKind.Rgb, new Rgb24(255, 0, 0), 0, 0), new WorkbookColor(WorkbookColorKind.Indexed, default, 64, 0), null), style.Fill);
        Assert.AreEqual(
            new CellBorder { Left = new CellBorderLine("thin", default), Right = new CellBorderLine("double", default), Diagonal = new CellBorderLine("hair", default), DiagonalUp = true },
            style.Border);
        Assert.AreEqual(
            new CellAlignment { Horizontal = "center", Vertical = "top", WrapText = true, Indent = 2, TextRotation = 90, ReadingOrder = 2 }, style.Alignment);

        CellStyle gradient = styles[workbook.Worksheets[0].StyleOf(0, 2)];
        Assert.AreEqual(90, gradient.Fill.Gradient!.Degree);
        CollectionAssert.AreEqual(new[] { 0d, 1 }, gradient.Fill.Gradient.Stops.Select(static stop => stop.Position).ToArray());
        Assert.AreEqual(CellFont.Default, gradient.Font);

        // A cell without a record has the format of its row, and that of its column when the row has none.
        Assert.AreEqual(1, workbook.GetCell("C2").StyleIndex);
        Assert.AreEqual(2, workbook.GetCell("C3").StyleIndex);
        Assert.AreEqual(0, workbook.GetCell("D3").StyleIndex);
        Assert.AreEqual(CellStyle.Default, styles[99]);
    }

    [TestMethod]
    [Requirement("FR-IMP-422")]
    [DataRow(0, "FFFFFE")] // lt1
    [DataRow(1, "000001")] // dk1
    [DataRow(2, "FFFFFD")] // lt2
    [DataRow(3, "000002")] // dk2
    [DataRow(4, "A10000")]
    [DataRow(9, "A60000")]
    [DataRow(10, "B10000")]
    [DataRow(11, "B20000")]
    [DataRow(12, "010203")]
    public void ThemeColors_CountTheLightColorFirst(int index, string expected)
    {
        using Workbook workbook = SheetPackages.Open("<sheetData/>", null, null, null, SheetPackages.Theme(s_theme));

        Assert.AreEqual(expected, Hex(workbook.Palette.Resolve(new WorkbookColor(WorkbookColorKind.Theme, default, index, 0), s_automatic)));
    }

    [TestMethod]
    [Requirement("FR-IMP-422")]
    [DataRow("4F81BD", 0d, "4F81BD")]
    [DataRow("000000", 0.5, "808080")]
    [DataRow("FFFFFF", -0.5, "808080")]
    [DataRow("FFFFFF", -1d, "000000")]
    [DataRow("4F81BD", 1d, "FFFFFF")]
    [DataRow("FF0000", 0.5, "FF8080")]
    [DataRow("FF0000", -0.5, "800000")]
    [DataRow("00FF00", 0.8, "CCFFCC")]
    [DataRow("00FF00", 7d, "FFFFFF")]
    public void Tint_ScalesTheLuminance(string color, double tint, string expected)
    {
        Assert.IsTrue(Rgb24.TryParseHex(color, out Rgb24 rgb));

        Assert.AreEqual(expected, Hex(WorkbookPalette.ApplyTint(rgb, tint)));
    }

    [TestMethod]
    [Requirement("FR-IMP-422")]
    public void IndexedColors_ComeFromThePaletteOfTheWorkbook()
    {
        using Workbook standard = SheetPackages.Open("<sheetData/>");
        using Workbook own = SheetPackages.Open(
            "<sheetData/>", null, null, null, SheetPackages.Styles("<colors><indexedColors><rgbColor rgb=\"00123456\"/><rgbColor rgb=\"00654321\"/></indexedColors></colors>"));

        int[] indexes = [0, 2, 8, 23, 63, 64, 65, 81];
        string[] expected = ["000000", "FF0000", "000000", "808080", "333333", "000000", "FFFFFF", "010203"];
        CollectionAssert.AreEqual(expected, indexes.Select(i => Hex(Indexed(standard, i))).ToArray());
        Assert.AreEqual("123456", Hex(Indexed(own, 0)));
        Assert.AreEqual("654321", Hex(Indexed(own, 1)));
        Assert.AreEqual("010203", Hex(standard.Palette.Resolve(default, s_automatic)));
    }

    private static Rgb24 Indexed(Workbook workbook, int index)
    {
        return workbook.Palette.Resolve(new WorkbookColor(WorkbookColorKind.Indexed, default, index, 0), s_automatic);
    }

    private static string Hex(Rgb24 color)
    {
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{color.R:X2}{color.G:X2}{color.B:X2}");
    }
}
