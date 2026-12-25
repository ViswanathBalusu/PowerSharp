// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Colors;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Charts;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of the caches and the colors of imported charts (T31.27.07, FR-IMP-457, FR-IMP-458).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ChartThemeTests
{
    private static readonly string[] s_theme = ["111111", "EEEEEE", "222222", "DDDDDD", "A10000", "A20000", "A30000", "A40000", "A50000", "A60000", "B10000", "B20000"];

    private const string Scheme = "<c:spPr><a:solidFill><a:schemeClr val=\"accent2\"><a:lumMod val=\"50000\"/></a:schemeClr></a:solidFill><a:ln><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill></a:ln></c:spPr>";
    private const string Text = "<c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr><a:solidFill><a:schemeClr val=\"bg2\"/></a:solidFill><a:latin typeface=\"+mn-lt\"/></a:defRPr></a:pPr><a:endParaRPr lang=\"en-US\"/></a:p></c:txPr>";

    private static XElement Import(ThemeColorPolicy policy, out Chart chart, string shape = Scheme, byte[]? source = null)
    {
        using Workbook workbook = SheetPackages.Open(source ?? DrawingPackages.OneChart(DrawingPackages.BarChart(shape: shape, after: Text), parts: SheetPackages.Theme(s_theme)));
        using var host = new ImportHost();
        ColorScheme colors = host.Presentation.Masters[0].Theme.Colors;
        colors[ThemeColorSlot.Accent1] = ColorSpec.FromSrgb(new Rgb24(0, 0, 0xC1));
        colors[ThemeColorSlot.Accent2] = ColorSpec.FromSrgb(new Rgb24(0, 0, 0xC2));
        _ = ChartImportTests.Import(host, workbook, new WorkbookChartImportOptions { ThemeColors = policy });
        byte[] deck = host.Save();
        chart = ChartDeck.FrameOf(Presentation.Load(new MemoryStream(deck))).Chart;
        return ImportHost.Part(deck, ChartWorkbooks.ChartPart(deck));
    }

    private static Rgb24 SeriesColor(Chart chart)
    {
        EffectiveChart effective = chart.GetEffective();
        var fill = (PowerSharp.Formatting.SolidFill)effective.Series[0].Format.Fill.Value;
        ColorF color = ColorResolver.Resolve(fill.Color, effective.Theme!);
        return new Rgb24((byte)Math.Round(color.R * 255), (byte)Math.Round(color.G * 255), (byte)Math.Round(color.B * 255));
    }

    [TestMethod]
    [Requirement("FR-IMP-458")]
    public void TheThemeOfThePresentation_ColorsTheChart()
    {
        XElement saved = Import(ThemeColorPolicy.UseDestinationTheme, out Chart chart);
        string[] expected = ["accent2", "tx1", "bg2"];
        CollectionAssert.AreEquivalent(expected, saved.Descendants(ImportHost.A + "schemeClr").Select(static color => (string?)color.Attribute("val")).ToArray());
        Assert.AreEqual("+mn-lt", (string?)saved.Descendants(ImportHost.A + "latin").Single().Attribute("typeface"));
        Assert.IsNull(chart.ThemeOverride);
        Assert.AreEqual(0, SeriesColor(chart).R);

        // Without a color of its own a series has the first accent.
        _ = Import(ThemeColorPolicy.UseDestinationTheme, out Chart automatic, shape: string.Empty);
        Assert.AreEqual(new Rgb24(0, 0, 0xC1), SeriesColor(automatic));
    }

    [TestMethod]
    [Requirement("FR-IMP-458")]
    public void TheThemeOfTheWorkbook_IsWrittenIntoTheChart()
    {
        XElement saved = Import(ThemeColorPolicy.KeepSourceColors, out Chart chart);
        Assert.IsFalse(saved.Descendants(ImportHost.A + "schemeClr").Any());
        string[] expected = ["A20000", "111111", "DDDDDD"];
        CollectionAssert.AreEquivalent(expected, saved.Descendants(ImportHost.A + "srgbClr").Select(static color => (string?)color.Attribute("val")).ToArray());
        Assert.AreEqual("50000", (string?)saved.Descendants(ImportHost.A + "lumMod").Single().Attribute("val"));
        Assert.AreEqual("Test Minor", (string?)saved.Descendants(ImportHost.A + "latin").Single().Attribute("typeface"));
        Assert.AreEqual((0, 0), (SeriesColor(chart).G, SeriesColor(chart).B));

        _ = Import(ThemeColorPolicy.KeepSourceColors, out Chart automatic, shape: string.Empty);
        Assert.IsNotNull(automatic.ThemeOverride);
        Assert.AreEqual(new Rgb24(0xA1, 0, 0), SeriesColor(automatic));
    }

    [TestMethod]
    [Requirement("FR-IMP-458")]
    public void StylesOfUserShapes_BecomeFormatting()
    {
        using Workbook workbook = SheetPackages.Open(ChartImportTests.WithUserShapes(SheetPackages.Theme(s_theme)));
        using var host = new ImportHost();
        _ = ChartImportTests.Import(host, workbook, new WorkbookChartImportOptions { ThemeColors = ThemeColorPolicy.KeepSourceColors });
        byte[] deck = host.Save();
        XElement drawing = ImportHost.Part(deck, ImportHost.Names(deck, "ppt/drawings/drawing").Single());

        Assert.IsFalse(drawing.Descendants().Any(static element => element.Name.LocalName == "style" || element.Name.LocalName == "schemeClr"));
        XElement shape = drawing.Descendants().Single(static element => element.Name.LocalName == "spPr");
        Assert.AreEqual("A20000", (string?)shape.Element(ImportHost.A + "solidFill")!.Elements().Single().Attribute("val"));
        Assert.AreEqual("A10000", (string?)shape.Element(ImportHost.A + "ln")!.Descendants(ImportHost.A + "srgbClr").Single().Attribute("val"));
        XElement run = drawing.Descendants(ImportHost.A + "rPr").Single();
        Assert.AreEqual("EEEEEE", (string?)run.Descendants(ImportHost.A + "srgbClr").Single().Attribute("val"));
        Assert.AreEqual("Test Minor", (string?)run.Element(ImportHost.A + "latin")!.Attribute("typeface"));
    }

    [TestMethod]
    [Requirement("FR-IMP-457")]
    public void Caches_AreThoseOfTheCells_UnlessTheyAreKept()
    {
        // The chart was saved with 10 20 30, and the cells have other values and a format.
        const string Rows = "<sheetData><row r=\"1\"><c r=\"B1\" t=\"str\"><v>Sum</v></c></row><row r=\"2\"><c r=\"A2\" t=\"str\"><v>x</v></c><c r=\"B2\" s=\"1\"><v>1.5</v></c></row>"
            + "<row r=\"3\"><c r=\"A3\" t=\"str\"><v>y</v></c></row><row r=\"4\"><c r=\"A4\" t=\"str\"><v>z</v></c><c r=\"B4\" s=\"1\"><f>B2*2</f><v>3</v></c></row></sheetData>";
        byte[] source = DrawingPackages.OneChart(DrawingPackages.BarChart(), Rows, parts: SheetPackages.Styles("<cellXfs><xf/><xf numFmtId=\"2\"/></cellXfs>"));
        using Workbook workbook = SheetPackages.Open(source);
        using var host = new ImportHost();
        Chart chart = ChartImportTests.Import(host, workbook).Chart.Chart;
        ChartSeries series = chart.Series.Single();
        Assert.AreEqual("Sum", series.GetEffectiveName());
        Assert.AreEqual("0.00", series.Values.FormatCode);
        Assert.AreEqual((1.5, ChartValueKind.Blank, 3d), (series.Values.GetValue(0, 0).Number, series.Values.GetValue(1, 0).Kind, series.Values.GetValue(2, 0).Number));
        Assert.AreEqual("y", series.Categories.GetValue(1, 0).Text);

        Chart kept = ChartImportTests.Import(host, workbook, new WorkbookChartImportOptions { RefreshCaches = false }).Chart.Chart;
        Assert.AreEqual("Amount", kept.Series.Single().GetEffectiveName());
        byte[] deck = host.Save();
        XElement[] charts = [.. ImportHost.Names(deck, "ppt/charts/chart").Select(name => ImportHost.Part(deck, name))];
        string[] expected = ["1.5 3", "10 20 30"];
        CollectionAssert.AreEquivalent(expected, charts.Select(static part => string.Join(' ', ChartImportTests.Values(part))).ToArray());
    }
}
