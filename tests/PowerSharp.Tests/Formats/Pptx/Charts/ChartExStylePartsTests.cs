// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The style part and the color style part, without which PowerPoint does not open an extended chart.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-006")]
[Requirement("SR-CHM-092")]
public sealed class ChartExStylePartsTests
{
    private const string Office = "http://schemas.microsoft.com/office/2011/relationships/";
    private static readonly XNamespace s_cs = "http://schemas.microsoft.com/office/drawing/2012/chartStyle";

    private static byte[] SaveEdited(ChartDeck deck)
    {
        Presentation presentation = deck.Load();
        ((WaterfallSettings)ChartDeck.FrameOf(presentation).Chart.Series.Single().Extended!).ShowConnectorLines = false;
        return ChartDeck.Save(presentation);
    }

    private static XElement Part(byte[] package, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        using Stream part = zip.GetEntry(name)!.Open();
        return XElement.Load(part);
    }

    private static string Relationships(byte[] package)
    {
        return string.Join(' ', Part(package, "ppt/charts/_rels/chartEx1.xml.rels").Elements().Select(static item => item.Attribute("Id")!.Value + "=" + item.Attribute("Type")!.Value[Office.Length..] + ">" + item.Attribute("Target")!.Value));
    }

    [TestMethod]
    public void AChangedChart_GetsThePartsThatItLacks()
    {
        byte[] saved = SaveEdited(ChartExText.Deck(ChartExText.Space(ChartExText.Series("waterfall"))));
        Assert.AreEqual("rId1=chartStyle>style1.xml rId2=chartColorStyle>colors1.xml", Relationships(saved));

        // The entries of cs:chartStyle, all of which PowerPoint wants except the callout.
        const string Expected = "axisTitle categoryAxis chartArea dataLabel dataLabelCallout dataPoint dataPoint3D dataPointLine dataPointMarker dataPointWireframe dataTable downBar dropLine errorBar floor gridlineMajor gridlineMinor"
            + " hiLoLine leaderLine legend plotArea plotArea3D seriesAxis seriesLine title trendline trendlineLabel upBar valueAxis wall";
        XElement style = Part(saved, "ppt/charts/style1.xml");
        Assert.AreEqual(s_cs + "chartStyle", style.Name);
        Assert.AreEqual(Expected, string.Join(' ', style.Elements().Select(static entry => entry.Name.LocalName)));
        Assert.IsTrue(style.Elements().All(static entry => string.Join(' ', entry.Elements().Select(static item => item.Name.LocalName)).StartsWith("lnRef fillRef effectRef fontRef", StringComparison.Ordinal)));

        XElement colors = Part(saved, "ppt/charts/colors1.xml");
        Assert.AreEqual((s_cs + "colorStyle", "cycle", 6), (colors.Name, colors.Attribute("meth")!.Value, colors.Elements().Count()));
        XElement types = Part(saved, "[Content_Types].xml");
        Assert.AreEqual(
            "application/vnd.ms-office.chartcolorstyle+xml application/vnd.ms-office.chartstyle+xml",
            string.Join(' ', types.Elements().Where(static item => item.Attribute("PartName")?.Value is "/ppt/charts/style1.xml" or "/ppt/charts/colors1.xml").Select(static item => item.Attribute("ContentType")!.Value).Order(StringComparer.Ordinal)));
    }

    // PowerPoint draws nothing of data whose entry has no fill. The lines are those that PowerSharp draws too.
    [TestMethod]
    [DataRow(ChartType.Treemap, "19050 bg1")]
    [DataRow(ChartType.Sunburst, "19050 bg1")]
    [DataRow(ChartType.Histogram, "9525 bg1")]
    [DataRow(ChartType.Pareto, "9525 bg1")]
    [DataRow(ChartType.BoxAndWhisker, "9525 phClr")]
    [DataRow(ChartType.Waterfall, "")]
    [DataRow(ChartType.Funnel, "")]
    public void TheStyleOfANewChart_FillsItsData(ChartType type, string line)
    {
        var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.Name == "Blank"));
        Chart chart = presentation.Slides[0].Shapes.Shapes.AddChart(type, new Rect2D(Length.Zero, Length.Zero, Length.FromPoints(400), Length.FromPoints(300))).Chart;
        XElement style = Part(ChartDeck.Save(presentation), "ppt/charts/style1.xml");
        XElement data = style.Element(s_cs + "dataPoint")!;
        Assert.AreEqual(("1", "auto"), (data.Element(s_cs + "fillRef")!.Attribute("idx")!.Value, data.Element(s_cs + "fillRef")!.Elements().Single().Attribute("val")!.Value));
        Assert.AreEqual(line, string.Join(' ', data.Elements(s_cs + "spPr").Elements().Select(static item => item.Attribute("w")!.Value + " " + item.Descendants().Single(static color => color.Name.LocalName == "schemeClr").Attribute("val")!.Value)));

        EffectiveShapeFormat format = chart.GetEffective().Series[0].Format;
        Assert.AreEqual(line.Length > 0, format.Line.Fill.Value is not NoFill);
        Assert.AreEqual("Accent1", (format.Fill.Value as SolidFill)?.Color.Scheme.ToString());
        Assert.AreEqual("1862 1330 1197 1197", string.Join(' ', ((string[])["title", "axisTitle", "valueAxis", "dataLabel"]).Select(name => style.Element(s_cs + name)!.Element(s_cs + "defRPr")!.Attribute("sz")!.Value)));
        Assert.AreEqual(11.97, chart.GetEffective().Text.Size.ToPoints(), 1e-9);
    }

    [TestMethod]
    public void AStylePartThatTheChartHas_Stays()
    {
        const string Own = "<cs:chartStyle xmlns:cs=\"http://schemas.microsoft.com/office/drawing/2012/chartStyle\" id=\"395\"/>";
        ChartDeck deck = ChartExText.Deck(ChartExText.Space(ChartExText.Series("waterfall")));
        Action<OpcBuilder, OpcPart, OpcPart>? more = deck.More;
        deck.More = (builder, slide, chart) =>
        {
            more?.Invoke(builder, slide, chart);
            _ = builder.AddPart("/ppt/charts/style1.xml", "application/vnd.ms-office.chartstyle+xml", Own);
            _ = chart.AddRelationship(Office + "chartStyle", "style1.xml", id: "rId5");
        };
        byte[] saved = SaveEdited(deck);
        Assert.AreEqual("395", Part(saved, "ppt/charts/style1.xml").Attribute("id")!.Value);
        Assert.AreEqual("colors1.xml style1.xml", string.Join(' ', Relationships(saved).Split(' ').Select(static item => item[(item.IndexOf('>') + 1)..]).Order(StringComparer.Ordinal)));
    }

    [TestMethod]
    public void AnUnchangedOrClassicChart_GetsNoParts()
    {
        Presentation presentation = ChartExText.Deck(ChartExText.Space(ChartExText.Series("waterfall"))).Load();
        presentation.Slides[0].Name = "edited";
        Assert.DoesNotContain("style", ChartDeck.Parts(ChartDeck.Save(presentation), "ppt/charts/"));

        presentation = new ChartDeck().Load();
        ChartDeck.FrameOf(presentation).Chart.PlotVisibleOnly = !ChartDeck.FrameOf(presentation).Chart.PlotVisibleOnly;
        Assert.DoesNotContain("style", ChartDeck.Parts(ChartDeck.Save(presentation), "ppt/charts/"));
    }

    [TestMethod]
    public void EverySave_GivesTheSameBytes_AndASecondOneAddsNothing()
    {
        ChartDeck deck = ChartExText.Deck(ChartExText.Space(ChartExText.Series("waterfall")));
        byte[] first = SaveEdited(deck);
        CollectionAssert.AreEqual(first, SaveEdited(deck));

        Presentation again = PageRoundTrip.Load(first);
        ((WaterfallSettings)ChartDeck.FrameOf(again).Chart.Series.Single().Extended!).ShowConnectorLines = true;
        byte[] second = ChartDeck.Save(again);
        Assert.AreEqual(Relationships(first), Relationships(second));
        Assert.AreEqual(ChartDeck.Parts(first, "ppt/charts/"), ChartDeck.Parts(second, "ppt/charts/"));
    }

    [TestMethod]
    [DataRow("autoUpdate", "1", true)]
    [DataRow("cx:autoUpdate", "1", true)]
    [DataRow("cx:autoUpdate", "0", false)]
    public void AutoUpdate_IsReadWithAndWithoutItsNamespace_AndWrittenWithIt(string name, string value, bool expected)
    {
        ChartDeck deck = ChartExText.Deck(ChartExText.Space(ChartExText.Series("waterfall")).Replace("<cx:chartData>", "<cx:chartData><cx:externalData r:id=\"rId9\" " + name + "=\"" + value + "\"/>", StringComparison.Ordinal));
        Chart chart = deck.LoadChart();
        Assert.AreEqual(expected, chart.Data.AutoUpdate);
        Assert.Contains("<cx:externalData r:id=\"rId3\" cx:autoUpdate=\"" + value + "\"/>", ChartWriting.Plain(XElement.Parse(ChartWriting.Write(chart, "rId3"))));
    }
}
