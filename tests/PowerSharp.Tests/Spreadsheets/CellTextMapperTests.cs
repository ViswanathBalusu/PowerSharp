// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of the text, fonts and alignment of imported cells in the saved XML (T31.27.02, FR-IMP-441, FR-IMP-442, SR-IMP-105, SR-IMP-106, SR-IMP-114).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CellTextMapperTests
{
    private const string Fonts = "<fonts><font><sz val=\"11\"/><name val=\"Base\"/></font></fonts>";
    private const string Number = "<c r=\"A1\" s=\"1\"><v>5</v></c>";

    private static readonly XNamespace s_a = ImportHost.A;

    private static Workbook Aligned(string alignment, string cell = Number, WorkbookOpenOptions? options = null)
    {
        return SheetPackages.Open("<sheetData><row r=\"1\">" + cell + "</row></sheetData>", options, null, null, SheetPackages.Styles(
            Fonts + "<cellXfs><xf/><xf><alignment " + alignment + "/></xf></cellXfs>"));
    }

    [TestMethod]
    [Requirement("SR-IMP-105")]
    [DataRow("left", "l")]
    [DataRow("fill", "l")]
    [DataRow("center", "ctr")]
    [DataRow("centerContinuous", "ctr")]
    [DataRow("right", "r")]
    [DataRow("justify", "just")]
    [DataRow("distributed", "dist")]
    [DataRow("general", "r")]
    public void HorizontalAlignment_IsSaved(string horizontal, string expected)
    {
        using Workbook workbook = Aligned("horizontal=\"" + horizontal + "\"");
        Assert.AreEqual(expected, (string?)ImportHost.Cell(workbook).Descendants(s_a + "pPr").Single().Attribute("algn"));
    }

    [TestMethod]
    [Requirement("FR-IMP-442")]
    [DataRow("<c r=\"A1\"><v>5</v></c>", "r")]
    [DataRow("<c r=\"A1\" t=\"b\"><v>1</v></c>", "ctr")]
    [DataRow("<c r=\"A1\" t=\"e\"><v>#N/A</v></c>", "ctr")]
    [DataRow("<c r=\"A1\" t=\"str\"><v>5</v></c>", "l")]
    public void GeneralAlignment_FollowsTheKindOfValue(string cell, string expected)
    {
        using Workbook workbook = Aligned("vertical=\"bottom\"", cell);
        Assert.AreEqual(expected, (string?)ImportHost.Cell(workbook).Descendants(s_a + "pPr").Single().Attribute("algn"));
    }

    [TestMethod]
    [Requirement("SR-IMP-105")]
    [DataRow("top", "t")]
    [DataRow("center", "ctr")]
    [DataRow("bottom", "b")]
    [DataRow("justify", "t")]
    [DataRow("distributed", "t")]
    public void VerticalAlignment_IsSaved(string vertical, string expected)
    {
        using Workbook workbook = Aligned("vertical=\"" + vertical + "\"");
        Assert.AreEqual(expected, (string?)ImportHost.Cell(workbook).Element(s_a + "tcPr")!.Attribute("anchor") ?? "t");
    }

    [TestMethod]
    [Requirement("SR-IMP-106")]
    [DataRow(0, null, "")]
    [DataRow(90, "vert270", "")]
    [DataRow(180, "vert", "")]
    [DataRow(255, "wordArtVert", "")]
    [DataRow(45, null, "PS3155")]
    [DataRow(135, null, "PS3155")]
    public void Rotation_IsSaved(int rotation, string? expected, string codes)
    {
        using Workbook workbook = Aligned("textRotation=\"" + rotation.ToString(CultureInfo.InvariantCulture) + "\"", options: SheetPackages.Collect(out CollectingDiagnosticsSink sink));
        Assert.AreEqual(expected, (string?)ImportHost.Cell(workbook).Element(s_a + "tcPr")!.Attribute("vert"));
        Assert.AreEqual(codes, SheetPackages.Codes(sink));
    }

    [TestMethod]
    [Requirement("SR-IMP-105")]
    [Requirement("SR-IMP-114")]
    public void IndentDirectionAndMargins_AreSaved()
    {
        using Workbook workbook = Aligned("horizontal=\"left\" indent=\"2\" readingOrder=\"2\"");
        XElement cell = ImportHost.Cell(workbook);
        XElement paragraph = cell.Descendants(s_a + "pPr").Single();
        XElement properties = cell.Element(s_a + "tcPr")!;

        Assert.AreEqual("228600", (string?)paragraph.Attribute("marL"));
        Assert.AreEqual("1", (string?)paragraph.Attribute("rtl"));
        string[] sides = ["marL", "marR", "marT", "marB"];
        string[] expected = ["45720", "45720", "0", "0"];
        CollectionAssert.AreEqual(expected, sides.Select(name => (string?)properties.Attribute(name)).ToArray());
    }

    [TestMethod]
    [Requirement("FR-IMP-441")]
    [DataRow("<b/>", "b", "1")]
    [DataRow("<i/>", "i", "1")]
    [DataRow("<u/>", "u", "sng")]
    [DataRow("<u val=\"double\"/>", "u", "dbl")]
    [DataRow("<u val=\"singleAccounting\"/>", "u", "sng")]
    [DataRow("<u val=\"doubleAccounting\"/>", "u", "dbl")]
    [DataRow("<strike/>", "strike", "sngStrike")]
    [DataRow("<vertAlign val=\"superscript\"/>", "baseline", "30000")]
    [DataRow("<vertAlign val=\"subscript\"/>", "baseline", "-25000")]
    [DataRow("<sz val=\"9.5\"/>", "sz", "950")]
    public void FontProperties_AreSaved(string font, string attribute, string expected)
    {
        using Workbook workbook = SheetPackages.Open("<sheetData><row r=\"1\"><c r=\"A1\" s=\"1\"><v>5</v></c></row></sheetData>", null, null, null, SheetPackages.Styles(
            "<fonts><font><sz val=\"11\"/><name val=\"Base\"/></font><font>" + font + "<name val=\"Own\"/><color rgb=\"FF123456\"/></font></fonts><cellXfs><xf/><xf fontId=\"1\"/></cellXfs>"));
        XElement run = ImportHost.Cell(workbook).Descendants(s_a + "rPr").Single();

        Assert.AreEqual(expected, (string?)run.Attribute(attribute));
        Assert.AreEqual("123456", (string?)run.Element(s_a + "solidFill")!.Element(s_a + "srgbClr")!.Attribute("val"));
        Assert.AreEqual("Own", (string?)run.Element(s_a + "latin")!.Attribute("typeface"));
    }

    [TestMethod]
    [Requirement("FR-IMP-441")]
    public void TextIsFormatted_AndKeepsItsRunsAndLines()
    {
        using Workbook workbook = SheetPackages.Open(
            "<sheetData><row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\" s=\"1\"><v>-1234.5</v></c></row></sheetData>", null, null, null,
            SheetPackages.Strings("<si><r><t xml:space=\"preserve\">Plain </t></r><r><rPr><b/><sz val=\"14\"/><color rgb=\"FFFF0000\"/><rFont val=\"Other\"/></rPr><t>bold&#10;next</t></r></si>"),
            SheetPackages.Styles("<numFmts><numFmt numFmtId=\"164\" formatCode=\"#,##0.00;[Red]\\(#,##0.00\\)\"/></numFmts>" + Fonts + "<cellXfs><xf/><xf numFmtId=\"164\"/></cellXfs>"));
        using var host = new ImportHost();
        _ = host.Table(workbook, "A1:B1");
        XElement[] cells = [.. host.SavedFrame().Descendants(s_a + "tc")];

        string[] expected = ["Plain ", "bold", "next"];
        CollectionAssert.AreEqual(expected, cells[0].Descendants(s_a + "t").Select(static text => text.Value).ToArray());
        string[] expected2 = ["r", "r", "br", "r"];
        CollectionAssert.AreEqual(expected2, cells[0].Descendants(s_a + "p").Single().Elements().Select(static element => element.Name.LocalName).Where(static name => name is "r" or "br").ToArray());
        XElement[] runs = [.. cells[0].Descendants(s_a + "r").Elements(s_a + "rPr")];
        string[] expected3 = ["1100", "1400", "1400"];
        CollectionAssert.AreEqual(expected3, runs.Select(static run => (string?)run.Attribute("sz")).ToArray());
        string[] expected4 = ["Base", "Other", "Other"];
        CollectionAssert.AreEqual(expected4, runs.Select(static run => (string?)run.Element(s_a + "latin")!.Attribute("typeface")).ToArray());

        Assert.AreEqual("(1,234.50)", cells[1].Descendants(s_a + "t").Single().Value);
        Assert.AreEqual("FF0000", (string?)cells[1].Descendants(s_a + "srgbClr").First().Attribute("val"));
    }

    [TestMethod]
    [Requirement("FR-IMP-441")]
    public void TheCulture_ChoosesTheSeparators()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        using Workbook workbook = SheetPackages.Open("<sheetData><row r=\"1\"><c r=\"A1\" s=\"1\"><v>1234.5</v></c></row></sheetData>", null, null, null, SheetPackages.Styles(
            Fonts + "<cellXfs><xf/><xf numFmtId=\"4\"/></cellXfs>"));
        Assert.AreEqual("1,234.50", ImportHost.Cell(workbook).Descendants(s_a + "t").Single().Value);
        Assert.AreEqual("1.234,50", ImportHost.Cell(workbook, new WorkbookTableImportOptions { Culture = culture }).Descendants(s_a + "t").Single().Value);
    }
}
