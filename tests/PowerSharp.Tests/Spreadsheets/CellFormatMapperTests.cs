// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of fills, borders, merges and headers of imported tables (T31.27.03, FR-IMP-443 to FR-IMP-447, SR-IMP-107, SR-IMP-108).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CellFormatMapperTests
{
    private const string Fonts = "<fonts><font><sz val=\"11\"/><name val=\"Base\"/></font><font><b/><sz val=\"11\"/><name val=\"Base\"/></font></fonts>";
    private const string NoFill = "<fill><patternFill patternType=\"none\"/></fill>";
    private const string NoBorder = "<border><left/><right/><top/><bottom/><diagonal/></border>";

    private static readonly XNamespace s_a = ImportHost.A;

    private static Workbook Styled(string fill, string border, string rows = "<row r=\"1\"><c r=\"A1\" s=\"1\"><v>5</v></c></row>", string after = "", WorkbookOpenOptions? options = null, string formats = "")
    {
        return SheetPackages.Open("<sheetData>" + rows + "</sheetData>" + after, options, null, null, SheetPackages.Styles(
            Fonts + "<fills>" + NoFill + fill + "</fills><borders>" + NoBorder + border + "</borders><cellXfs><xf/><xf fillId=\"1\" borderId=\"1\"/>" + formats + "</cellXfs>"));
    }

    [TestMethod]
    [Requirement("FR-IMP-444")]
    [Requirement("SR-IMP-107")]
    [DataRow("hair", 3175, "sysDot", "sng", "")]
    [DataRow("thin", 9525, "solid", "sng", "")]
    [DataRow("medium", 19050, "solid", "sng", "")]
    [DataRow("thick", 28575, "solid", "sng", "")]
    [DataRow("dashed", 9525, "dash", "sng", "")]
    [DataRow("dotted", 9525, "sysDot", "sng", "")]
    [DataRow("double", 28575, "solid", "dbl", "")]
    [DataRow("mediumDashed", 19050, "dash", "sng", "")]
    [DataRow("dashDot", 9525, "dashDot", "sng", "")]
    [DataRow("mediumDashDot", 19050, "dashDot", "sng", "")]
    [DataRow("dashDotDot", 9525, "sysDashDotDot", "sng", "")]
    [DataRow("mediumDashDotDot", 19050, "sysDashDotDot", "sng", "")]
    [DataRow("slantDashDot", 19050, "dashDot", "sng", "PS3156")]
    public void BorderStyles_AreSavedByTheTable(string style, int width, string dash, string compound, string codes)
    {
        string line = " style=\"" + style + "\"><color rgb=\"FF00AA11\"/></";
        using Workbook workbook = Styled(
            NoFill, "<border diagonalUp=\"1\" diagonalDown=\"1\"><left" + line + "left><right" + line + "right><top" + line + "top><bottom" + line + "bottom><diagonal" + line + "diagonal></border>",
            options: SheetPackages.Collect(out CollectingDiagnosticsSink sink));
        XElement properties = ImportHost.Cell(workbook).Element(s_a + "tcPr")!;
        foreach (string name in new[] { "lnL", "lnR", "lnT", "lnB", "lnTlToBr", "lnBlToTr" })
        {
            XElement saved = properties.Element(s_a + name)!;
            Assert.AreEqual(width, (int?)saved.Attribute("w"), name);
            Assert.AreEqual(compound, (string?)saved.Attribute("cmpd") ?? "sng", name);
            Assert.AreEqual(dash, (string?)saved.Element(s_a + "prstDash")?.Attribute("val") ?? "solid", name);
            Assert.AreEqual("00AA11", (string?)saved.Element(s_a + "solidFill")!.Element(s_a + "srgbClr")!.Attribute("val"), name);
        }

        Assert.AreEqual(codes, SheetPackages.Codes(sink));
    }

    [TestMethod]
    [Requirement("SR-IMP-107")]
    public void WithoutBorders_LinesAreSwitchedOff()
    {
        using Workbook workbook = Styled(NoFill, NoBorder);
        XElement properties = ImportHost.Cell(workbook).Element(s_a + "tcPr")!;
        foreach (string name in new[] { "lnL", "lnR", "lnT", "lnB" })
        {
            Assert.IsNotNull(properties.Element(s_a + name)!.Element(s_a + "noFill"), name);
        }

        Assert.IsNull(properties.Element(s_a + "lnTlToBr"));
        Assert.IsNotNull(properties.Element(s_a + "noFill"));
    }

    [TestMethod]
    [Requirement("FR-IMP-443")]
    [Requirement("SR-IMP-108")]
    [DataRow("gray0625", "pct5")]
    [DataRow("gray125", "pct10")]
    [DataRow("lightGray", "pct25")]
    [DataRow("mediumGray", "pct50")]
    [DataRow("darkGray", "pct75")]
    [DataRow("lightHorizontal", "ltHorz")]
    [DataRow("lightVertical", "ltVert")]
    [DataRow("lightDown", "ltDnDiag")]
    [DataRow("lightUp", "ltUpDiag")]
    [DataRow("darkHorizontal", "dkHorz")]
    [DataRow("darkVertical", "dkVert")]
    [DataRow("darkDown", "dkDnDiag")]
    [DataRow("darkUp", "dkUpDiag")]
    [DataRow("darkGrid", "smCheck")]
    [DataRow("darkTrellis", "trellis")]
    [DataRow("lightGrid", "smGrid")]
    [DataRow("lightTrellis", "smCheck")]
    public void Patterns_AreSavedByTheTable(string pattern, string expected)
    {
        using Workbook workbook = Styled("<fill><patternFill patternType=\"" + pattern + "\"><fgColor rgb=\"FF010203\"/><bgColor rgb=\"FF040506\"/></patternFill></fill>", NoBorder);
        XElement fill = ImportHost.Cell(workbook).Element(s_a + "tcPr")!.Element(s_a + "pattFill")!;
        Assert.AreEqual(expected, (string?)fill.Attribute("prst"));
        Assert.AreEqual("010203", (string?)fill.Element(s_a + "fgClr")!.Element(s_a + "srgbClr")!.Attribute("val"));
        Assert.AreEqual("040506", (string?)fill.Element(s_a + "bgClr")!.Element(s_a + "srgbClr")!.Attribute("val"));
    }

    [TestMethod]
    [Requirement("FR-IMP-443")]
    public void SolidAndGradientFills_AreSaved()
    {
        using Workbook solid = Styled("<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF010203\"/><bgColor indexed=\"64\"/></patternFill></fill>", NoBorder);
        Assert.AreEqual("010203", (string?)ImportHost.Cell(solid).Element(s_a + "tcPr")!.Element(s_a + "solidFill")!.Element(s_a + "srgbClr")!.Attribute("val"));

        using Workbook gradient = Styled(
            "<fill><gradientFill degree=\"90\"><stop position=\"0\"><color rgb=\"FF010203\"/></stop><stop position=\"0.4\"><color rgb=\"FF040506\"/></stop><stop position=\"1\"><color rgb=\"FF070809\"/></stop></gradientFill></fill>",
            NoBorder);
        XElement fill = ImportHost.Cell(gradient).Element(s_a + "tcPr")!.Element(s_a + "gradFill")!;
        Assert.AreEqual("5400000", (string?)fill.Element(s_a + "lin")!.Attribute("ang"));
        string[] expected = ["0", "40000", "100000"];
        CollectionAssert.AreEqual(expected, fill.Descendants(s_a + "gs").Select(static stop => (string?)stop.Attribute("pos")).ToArray());
        string[] expected2 = ["010203", "040506", "070809"];
        CollectionAssert.AreEqual(expected2, fill.Descendants(s_a + "srgbClr").Select(static color => (string?)color.Attribute("val")).ToArray());
    }

    [TestMethod]
    [Requirement("FR-IMP-444")]
    [Requirement("FR-IMP-445")]
    public void AMergedRange_IsClipped_AndHasTheBordersOfItsOuterCells()
    {
        // B2:D4 is merged; its text is in B2, and the right border is on D3 only as Excel writes it on every outer cell.
        const string Rows = "<row r=\"2\"><c r=\"B2\" t=\"str\"><v>Merged</v></c><c r=\"D2\" s=\"1\"/></row><row r=\"4\"><c r=\"D4\" s=\"1\"/><c r=\"E4\"><v>9</v></c></row>";
        using Workbook workbook = Styled(NoFill, "<border><left/><right style=\"thick\"/><top/><bottom/><diagonal/></border>", Rows, "<mergeCells count=\"1\"><mergeCell ref=\"B2:D4\"/></mergeCells>");
        using var host = new ImportHost();
        Table table = host.Table(workbook, "A1:E4");
        Assert.AreEqual((3, 3), (table[1, 1].RowSpan, table[1, 1].ColumnSpan));
        Assert.AreEqual("Merged", table[1, 1].TextBody!.GetPlainText());
        Assert.AreEqual(28_575, table[1, 1].Format.BorderRight!.Width!.Value.Emu);

        // Only a corner of it is imported: the text of the first cell of the whole range is shown there.
        Table corner = host.Table(workbook, "C3:E4");
        Assert.AreEqual((2, 2), (corner[0, 0].RowSpan, corner[0, 0].ColumnSpan));
        Assert.AreEqual("Merged", corner[0, 0].TextBody!.GetPlainText());
        Assert.AreEqual("9", corner[1, 2].TextBody!.GetPlainText());
        XElement first = host.Save() is { } saved ? ImportHost.Part(saved, "ppt/slides/slide1.xml").Descendants(s_a + "tbl").Last().Descendants(s_a + "tc").First() : null!;
        Assert.AreEqual("2", (string?)first.Attribute("rowSpan"));
        Assert.AreEqual("2", (string?)first.Attribute("gridSpan"));
    }

    [TestMethod]
    [Requirement("FR-IMP-444")]
    public void WhereTwoCellsHaveALine_TheStrongerOneShows()
    {
        const string Rows = "<row r=\"1\"><c r=\"A1\" s=\"1\"/><c r=\"B1\" s=\"2\"/></row>";
        using Workbook workbook = SheetPackages.Open("<sheetData>" + Rows + "</sheetData>", null, null, null, SheetPackages.Styles(
            Fonts + "<borders>" + NoBorder + "<border><right style=\"thin\"/></border><border><left style=\"medium\"/></border></borders><cellXfs><xf/><xf borderId=\"1\"/><xf borderId=\"2\"/></cellXfs>"));
        using var host = new ImportHost();
        Table table = host.Table(workbook, "A1:B1");
        Assert.AreEqual(19_050, table[0, 0].Format.BorderRight!.Width!.Value.Emu);
        Assert.AreEqual(19_050, table[0, 1].Format.BorderLeft!.Width!.Value.Emu);
    }

    [TestMethod]
    [Requirement("FR-IMP-446")]
    [DataRow("2", "0", true)]
    [DataRow("3", "0", true)]
    [DataRow("0", "0", false)]
    [DataRow("2", "2", false)]
    [DataRow("3", "3", false)]
    public void TheHeaderRow_IsFoundByItsLook(string first, string second, bool expected)
    {
        string rows = "<row r=\"1\"><c r=\"A1\" s=\"" + first + "\"><v>1</v></c></row><row r=\"2\"><c r=\"A2\" s=\"" + second + "\"><v>2</v></c></row>";
        using Workbook workbook = Styled(NoFill, "<border><bottom style=\"thin\"/></border>", rows, formats: "<xf fontId=\"1\"/><xf borderId=\"1\"/>");
        using var host = new ImportHost();
        Assert.AreEqual(expected, host.Table(workbook, "A1:A2").Options.FirstRow);
        Assert.AreEqual(!expected, host.Table(workbook, "A1:A2", new WorkbookTableImportOptions { FirstRowIsHeader = !expected }).Options.FirstRow);
    }

    [TestMethod]
    [Requirement("FR-IMP-447")]
    public void WithoutCellStyles_TheTableHasAStyleOfThePresentation()
    {
        using Workbook workbook = Styled("<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF010203\"/></patternFill></fill>", NoBorder, formats: "<xf numFmtId=\"10\" fontId=\"1\"/>", rows: "<row r=\"1\"><c r=\"A1\" s=\"2\"><v>0.5</v></c></row>");
        using var host = new ImportHost();
        Table standard = host.Table(workbook, "A1", new WorkbookTableImportOptions { ApplyCellStyles = false });
        var style = new BuiltInTableStyleReference(BuiltInTableStyle.LightStyle1);
        Table chosen = host.Table(workbook, "A1", new WorkbookTableImportOptions { ApplyCellStyles = false, TableStyle = style });

        Assert.AreEqual(host.Shapes.AddTable(1, 1).Style, standard.Style);
        Assert.AreEqual(style, chosen.Style);
        Assert.AreEqual("50.00%", standard[0, 0].TextBody!.GetPlainText());
        Assert.IsNull(standard[0, 0].Format.Fill);
        Assert.IsNull(standard[0, 0].TextBody!.Paragraphs[0].Runs.First().Properties.Bold);
    }

    [TestMethod]
    [Requirement("FR-IMP-443")]
    public void ConditionalFormatting_IsReportedOnce()
    {
        using Workbook workbook = Styled(
            NoFill, NoBorder, after: "<conditionalFormatting sqref=\"A1\"><cfRule type=\"cellIs\" dxfId=\"0\" priority=\"1\" operator=\"greaterThan\"><formula>1</formula></cfRule></conditionalFormatting>",
            options: SheetPackages.Collect(out CollectingDiagnosticsSink sink));
        using var host = new ImportHost();
        WorkbookTableImportResult result = WorkbookImporter.ImportTable(host.Shapes, workbook, "A1");
        Assert.AreEqual("PS3152", SheetPackages.Codes(sink));
        Assert.AreEqual(1, result.Report.DiagnosticCounts["PS3152"]);
    }
}
