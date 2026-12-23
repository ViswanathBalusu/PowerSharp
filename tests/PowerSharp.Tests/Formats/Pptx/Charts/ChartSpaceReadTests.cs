// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Values;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The chart space, the style block and the repairs of its structure (T16.05.01 to T16.05.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-020")]
[Requirement("SR-CHM-021")]
[Requirement("SR-CHM-022")]
[Requirement("SR-CHM-023")]
[Requirement("SR-CHM-025")]
[Requirement("SR-CHM-130")]
public sealed class ChartSpaceReadTests
{
    private const string Pie = "<c:chart><c:plotArea><c:pieChart>" + ChartDeck.Series + "</c:pieChart></c:plotArea></c:chart>";

    private static string Values(Chart chart)
    {
        return $"{chart.Date1904} {chart.RoundedCorners} {chart.AutoTitleDeleted} {chart.PlotVisibleOnly} {chart.DisplayBlanksAs} {chart.ShowDataLabelsOverMaximum} {chart.EditingLanguage ?? "-"} {chart.Style.Number}";
    }

    [TestMethod]
    public void AbsentElements_HaveTheDefaultsOfOffice()
    {
        var deck = new ChartDeck { Space = Pie };
        Chart chart = deck.LoadChart();

        Assert.AreEqual("False True True True Zero True - 2", Values(chart));
        Assert.IsNull(chart.Protection);
        Assert.IsNull(chart.ColorMapOverride);
        Assert.AreEqual((ChartDataSourceKind.None, ChartType.Pie, true, string.Empty), (chart.Data.SourceKind, chart.Type, chart.IsReadable, deck.Codes));
    }

    [TestMethod]
    [DataRow(null, "True True True True Zero True de-DE 5")]
    [DataRow("12.0000", "False False False False Zero False de-DE 5")]
    [DataRow("16.0000", "True True True True Zero True de-DE 5")]
    public void ElementsWithoutAValue_HaveTheDefaultOfTheSchema(string? appVersion, string expected)
    {
        var deck = new ChartDeck
        {
            AppVersion = appVersion,
            Space = "<c:date1904/><c:lang val=\"de-DE\"/><c:roundedCorners/><c:style val=\"5\"/><c:chart><c:autoTitleDeleted/><c:plotArea><c:pieChart/></c:plotArea><c:plotVisOnly/><c:dispBlanksAs/><c:showDLblsOverMax/></c:chart>",
        };
        Assert.AreEqual(expected, Values(deck.LoadChart()));
    }

    [TestMethod]
    public void ProtectionColorsAndFormat_AreRead()
    {
        var deck = new ChartDeck
        {
            Space = "<c:clrMapOvr bg1=\"dk1\" tx1=\"lt1\" bg2=\"dk2\" tx2=\"lt2\" accent1=\"accent2\" accent2=\"accent1\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>"
                + "<c:pivotSource><c:name>p</c:name><c:fmtId val=\"0\"/></c:pivotSource><c:protection><c:data val=\"1\"/><c:selection val=\"0\"/></c:protection>" + Pie
                + "<c:spPr><a:noFill/></c:spPr><c:txPr><a:bodyPr/><a:p/></c:txPr><c:printSettings/>",
        };
        Chart chart = deck.LoadChart();

        Assert.AreEqual(new ChartProtection { Data = true }, chart.Protection);
        Assert.IsNotNull(chart.ColorMapOverride);
        Assert.IsTrue(chart.IsPivotChart);
        Assert.IsInstanceOfType<PowerSharp.Formatting.NoFill>(chart.Format.Fill);
        Assert.AreEqual("clrMapOvr protection chart spPr txPr", string.Join(' ', chart.ReadChildren));
        Assert.HasCount(2, chart.Preserved);
        Assert.IsTrue(chart.KeptChildren.ContainsKey("chart"));
    }

    [TestMethod]
    [DataRow("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "xlsx", WorkbookFormat.Xlsx)]
    [DataRow("application/vnd.ms-excel.sheet.binary.macroEnabled.12", "xlsb", WorkbookFormat.Xlsb)]
    public void EmbeddedWorkbook_IsFound(string contentType, string extension, WorkbookFormat format)
    {
        var deck = new ChartDeck
        {
            Space = Pie + "<c:externalData r:id=\"rId1\"><c:autoUpdate val=\"1\"/></c:externalData>",
            More = (builder, slide, chart) =>
            {
                _ = builder.AddPart("/ppt/embeddings/book1." + extension, contentType, "no workbook");
                _ = chart.AddRelationship(RepairDeck.R + "/package", "../embeddings/book1." + extension, id: "rId1");
            },
        };
        ChartData data = deck.LoadChart().Data;
        Assert.AreEqual((ChartDataSourceKind.EmbeddedWorkbook, format, true, null), (data.SourceKind, data.WorkbookFormat, data.AutoUpdate, data.ExternalWorkbook?.ToString()));
    }

    [TestMethod]
    [DataRow("<mc:AlternateContent><mc:Choice Requires=\"c14\" xmlns:c14=\"" + ChartDeck.C14 + "\"><c14:style val=\"126\"/></mc:Choice><mc:Fallback><c:style val=\"26\"/></mc:Fallback></mc:AlternateContent>", 26, "")]
    [DataRow("<mc:AlternateContent><mc:Choice Requires=\"c14\" xmlns:c14=\"" + ChartDeck.C14 + "\"><c14:style val=\"140\"/></mc:Choice><mc:Fallback><c:style val=\"7\"/></mc:Fallback></mc:AlternateContent>", 40, "")]
    [DataRow("<mc:AlternateContent><mc:Choice Requires=\"x\"><x:style/></mc:Choice><mc:Fallback><c:style val=\"9\"/></mc:Fallback></mc:AlternateContent>", 9, "")]
    [DataRow("<mc:AlternateContent><mc:Choice Requires=\"c14\" xmlns:c14=\"" + ChartDeck.C14 + "\"><c14:style val=\"126\"/></mc:Choice><mc:Fallback><c:style xmlns:c=\"http://purl.oclc.org/ooxml/drawingml/chart\" val=\"26\"/></mc:Fallback></mc:AlternateContent>", 26, "")]
    [DataRow("<c:style val=\"33\"/>", 33, "")]
    [DataRow("<c:style val=\"200\"/>", 2, "PS1618")]
    [DataRow("<c:style val=\"x\"/>", 2, "PS1618")]
    public void Style_ComesFromTheBlockOrTheElement(string style, int expected, string codes)
    {
        var deck = new ChartDeck { Space = style + Pie };
        Chart chart = deck.LoadChart();
        Assert.AreEqual((expected, codes), (chart.Style.Number, deck.Codes));
        Assert.AreEqual(style.Contains("x:style", System.StringComparison.Ordinal) ? 1 : 0, chart.Preserved.Count);
    }

    [TestMethod]
    [DataRow("<c:date1904 val=\"0\"/>", false, "PS1601")]
    [DataRow("<c:chart/>", true, "PS1602")]
    [DataRow("<c:chart><c:plotArea/></c:chart>", true, "PS1602")]
    public void IncompleteChart_IsEmpty_AndIsSavedAsItIs(string space, bool isReadable, string codes)
    {
        var deck = new ChartDeck { Space = space };
        byte[] package = deck.Build();
        Presentation presentation = deck.Load();
        Chart chart = ChartDeck.FrameOf(presentation).Chart;

        Assert.AreEqual((isReadable, ChartType.Unknown, 0, codes), (chart.IsReadable, chart.Type, chart.PlotArea.Groups.Count, deck.Codes));
        presentation.Slides[0].Name = "edited";
        CollectionAssert.AreEqual(ChartDeck.Bytes(package, "ppt/charts/chart1.xml"), ChartDeck.Bytes(ChartDeck.Save(presentation), "ppt/charts/chart1.xml"));
    }

    [TestMethod]
    public void PrintSettingsAndItsDrawing_AreKeptWhenTheChartIsWritten()
    {
        var deck = new ChartDeck
        {
            Space = Pie + "<c:printSettings><c:headerFooter/><c:legacyDrawingHF r:id=\"rId5\"/></c:printSettings>",
            More = (builder, slide, chart) =>
            {
                _ = builder.AddPart("/ppt/drawings/vmlDrawing1.vml", "application/vnd.openxmlformats-officedocument.vmlDrawing", "<xml/>");
                _ = chart.AddRelationship(RepairDeck.R + "/vmlDrawing", "../drawings/vmlDrawing1.vml", id: "rId5");
            },
        };
        Presentation presentation = deck.Load();
        Chart chart = ChartDeck.FrameOf(presentation).Chart;
        chart.RoundedCorners = !chart.RoundedCorners;
        byte[] saved = ChartDeck.Save(presentation);

        Assert.Contains("legacyDrawingHF r:id=\"rId5\"", ChartDeck.Text(saved, "ppt/charts/chart1.xml"));
        Assert.Contains("vmlDrawing1.vml", ChartDeck.Text(saved, "ppt/charts/_rels/chart1.xml.rels"));
    }

    [TestMethod]
    [Requirement("FR-CHM-410")]
    public void ShapeProperties_KeepWhatAChartHasNoUseFor()
    {
        var deck = new ChartDeck { Space = Pie + "<c:spPr bwMode=\"auto\"><a:xfrm/><a:solidFill><a:schemeClr val=\"bg1\"/></a:solidFill><a:ln w=\"9525\"><a:noFill/></a:ln><a:effectLst/><a:sp3d/></c:spPr>" };
        ChartElementFormat format = deck.LoadChart().Format;
        Assert.AreEqual(9525L, format.Line!.Width!.Value.Emu);
        Assert.IsNotNull(format.Shape3D);
        Assert.AreEqual(2, format.Shape.Preserved.Count);
    }
}
