// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Charts.Data;
using PowerSharp.Tests.Charts.Model;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Which chart parts a save writes, and which it copies (T16.06.05).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-CHM-136")]
[Requirement("FR-CHM-414")]
[Requirement("FR-ARC-050")]
public sealed class ChartSaveIntegrationTests
{
    private const string ChartPart = "ppt/charts/chart1.xml";
    private const string ColorPart = "ppt/charts/colors1.xml";
    private const string DrawingPart = "ppt/drawings/drawing1.xml";
    private const string ThemePart = "ppt/theme/themeOverride1.xml";

    private static readonly string[] s_everyPart =
        [ChartPart, "ppt/embeddings/book1.xlsx", "ppt/charts/other1.xml", "ppt/charts/style1.xml", "ppt/media/image1.png", ColorPart, DrawingPart, ThemePart];

    /// <summary>A chart with a workbook, a style part, an image and a part that nobody knows.</summary>
    internal static ChartDeck WithParts(string? shapes = null)
    {
        return new ChartDeck
        {
            Shapes = shapes ?? ChartDeck.Frame(),
            Space = "<c:chart><c:plotArea><c:pieChart>" + ChartDeck.Series + "</c:pieChart></c:plotArea></c:chart><c:spPr><a:blipFill><a:blip r:embed=\"rId4\"/><a:stretch/></a:blipFill></c:spPr>"
                + "<c:externalData r:id=\"rId1\"><c:autoUpdate val=\"0\"/></c:externalData>",
            More = static (builder, slide, chart) =>
            {
                _ = builder.AddPart("/ppt/embeddings/book1.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "book");
                _ = chart.AddRelationship(RepairDeck.R + "/package", "../embeddings/book1.xlsx", id: "rId1");
                _ = builder.AddPart("/ppt/charts/other1.xml", "application/x-other+xml", "<other/>");
                _ = chart.AddRelationship("urn:other", "other1.xml", id: "rId2");
                _ = builder.AddPart("/ppt/charts/style1.xml", "application/vnd.ms-office.chartstyle+xml", "<cs:chartStyle xmlns:cs=\"http://schemas.microsoft.com/office/drawing/2012/chartStyle\" id=\"201\"/>");
                _ = chart.AddRelationship("http://schemas.microsoft.com/office/2011/relationships/chartStyle", "style1.xml", id: "rId3");
                _ = builder.AddPart("/ppt/media/image1.png", "image/png", Objects.ObjectDecks.Png.ToArray());
                _ = chart.AddRelationship(RepairDeck.R + "/image", "../media/image1.png", id: "rId4");
            },
        };
    }

    /// <summary>The same with a color style part, a drawing and a theme override too.</summary>
    private static ChartDeck WithEveryPart()
    {
        ChartDeck deck = WithParts();
        deck.Space += "<c:userShapes r:id=\"rId7\"/>";
        Action<OpcBuilder, OpcPart, OpcPart> more = deck.More!;
        deck.More = (builder, slide, chart) =>
        {
            more(builder, slide, chart);
            const string Slots = "dk1 lt1 dk2 lt2 accent1 accent2 accent3 accent4 accent5 accent6 hlink folHlink";
            string colors = string.Concat(Slots.Split(' ').Select(static name => "<a:" + name + "><a:srgbClr val=\"112233\"/></a:" + name + ">"));
            _ = builder.AddPart("/" + ColorPart, "application/vnd.ms-office.chartcolorstyle+xml", StyleDecks.Colors);
            _ = chart.AddRelationship("http://schemas.microsoft.com/office/2011/relationships/chartColorStyle", "colors1.xml", id: "rId5");
            _ = builder.AddPart("/" + ThemePart, "application/vnd.openxmlformats-officedocument.themeOverride+xml", "<a:themeOverride xmlns:a=\"" + RepairDeck.A + "\"><!--kept--><a:clrScheme name=\"Own\">" + colors + "</a:clrScheme></a:themeOverride>");
            _ = chart.AddRelationship(RepairDeck.R + "/themeOverride", "../theme/themeOverride1.xml", id: "rId6");
            _ = builder.AddPart("/" + DrawingPart, "application/vnd.openxmlformats-officedocument.drawingml.chartshapes+xml", "<c:userShapes xmlns:c=\"" + ChartDeck.C + "\"><!--kept--></c:userShapes>");
            _ = chart.AddRelationship(RepairDeck.R + "/chartUserShapes", "../drawings/drawing1.xml", id: "rId7");
        };
        return deck;
    }

    private static void AssertSameBytes(byte[] expected, byte[] actual, params string[] parts)
    {
        foreach (string part in parts)
        {
            CollectionAssert.AreEqual(ChartDeck.Bytes(expected, part), ChartDeck.Bytes(actual, part), part);
        }
    }

    [TestMethod]
    public void UntouchedChart_IsNeverRead_AndKeepsItsBytes()
    {
        var deck = new ChartDeck { PlotArea = string.Empty };
        byte[] package = deck.Build();
        Presentation presentation = deck.Load();
        presentation.Slides[0].Name = "edited";

        byte[] saved = ChartDeck.Save(presentation);

        // The empty plot area would be reported by a read.
        Assert.AreEqual(string.Empty, deck.Codes);
        Assert.IsNull(ChartDeck.FrameOf(presentation).ChartIfRead);
        CollectionAssert.AreEqual(ChartDeck.Bytes(package, ChartPart), ChartDeck.Bytes(saved, ChartPart));
    }

    [TestMethod]
    public void ReadChart_KeepsTheBytesOfAllItsParts()
    {
        ChartDeck deck = WithEveryPart();
        byte[] package = deck.Build();
        Presentation presentation = deck.Load();
        Chart chart = ChartDeck.FrameOf(presentation).Chart;

        // Reading everything that is read on demand changes nothing either.
        _ = (chart.StylePart, chart.ColorStylePart, chart.UserShapes!.Shapes.Count, chart.ThemeOverride!.Colors, chart.GetEffective());
        presentation.Slides[0].Name = "edited";

        AssertSameBytes(package, ChartDeck.Save(presentation), s_everyPart);
    }

    [TestMethod]
    public void OpenedWorkbook_ThatIsNotEdited_KeepsItsBytes_AndThoseOfTheChart()
    {
        byte[] package = ChartDeck.Save(DataCharts.Small().Presentation!);
        Presentation presentation = PageRoundTrip.Load(package);
        Chart chart = ChartDeck.FrameOf(presentation).Chart;
        Assert.AreEqual(3, chart.Data.GetWorkbook().Worksheets[0][1, 2].Value.Number);
        presentation.Slides[0].Name = "edited";

        byte[] saved = ChartDeck.Save(presentation);

        string workbook = "ppt/embeddings/" + ChartDeck.Parts(package, "ppt/embeddings/");
        AssertSameBytes(package, saved, ChartPart, workbook, "ppt/charts/style1.xml", "ppt/charts/colors1.xml");
    }

    [TestMethod]
    public void MovedFrame_ChangesTheSlideAndNoChartPart()
    {
        ChartDeck deck = WithEveryPart();
        byte[] package = deck.Build();
        Presentation presentation = deck.Load();
        ChartFrame frame = ChartDeck.FrameOf(presentation);
        frame.Transform = frame.Transform! with { Offset = new Point2D(new Length(12700), new Length(200)) };

        byte[] saved = ChartDeck.Save(presentation);

        Assert.Contains("<a:off x=\"12700\" y=\"200\"", ChartDeck.Text(saved, "ppt/slides/slide1.xml"));
        Assert.IsFalse(PowerSharp.Formats.Pptx.Charts.ChartDirtyTracker.IsChanged(frame));
        AssertSameBytes(package, saved, s_everyPart);
    }

    [TestMethod]
    public void StaleCache_IsRefreshedInTheChartPart_AndTheStylePartsKeepTheirBytes()
    {
        byte[] package = ChartDeck.Save(DataCharts.Small().Presentation!);
        Presentation presentation = PageRoundTrip.Load(package);
        ChartDeck.FrameOf(presentation).Chart.Data.GetWorkbook().Worksheets[0][1, 1].SetValue(10.0);

        byte[] saved = ChartDeck.Save(presentation);

        // Nothing but a cell was edited: the chart part changes because the save refreshes the cache (T16.23.03).
        Assert.Contains("<c:v>10</c:v>", ChartDeck.Text(saved, ChartPart));
        AssertSameBytes(package, saved, "ppt/charts/style1.xml", "ppt/charts/colors1.xml");
        Chart again = ChartDeck.FrameOf(PageRoundTrip.Load(saved)).Chart;
        Assert.AreEqual(("North 10,2 / South 3,4", 10d), (DataCharts.Values(again), again.Data.GetWorkbook().Worksheets[0][1, 1].Value.Number));
    }

    [TestMethod]
    public void EditedCellThatTheChartDoesNotShow_ChangesTheWorkbook()
    {
        byte[] package = ChartDeck.Save(DataCharts.Small().Presentation!);
        Presentation presentation = PageRoundTrip.Load(package);
        ChartDeck.FrameOf(presentation).Chart.Data.GetWorkbook().Worksheets[0][8, 6].SetValue(5.0);

        byte[] saved = ChartDeck.Save(presentation);

        AssertSameBytes(package, saved, ChartPart, "ppt/charts/style1.xml", "ppt/charts/colors1.xml");
        Chart again = ChartDeck.FrameOf(PageRoundTrip.Load(saved)).Chart;
        Assert.AreEqual(("North 1,2 / South 3,4", 5d), (DataCharts.Values(again), again.Data.GetWorkbook().Worksheets[0][8, 6].Value.Number));
    }

    [TestMethod]
    public void ExtendedChart_IsCopiedUntilItChanges_AndThenWritten()
    {
        const string Part = "ppt/charts/chartEx1.xml";
        ChartDeck deck = ChartExText.Deck(ChartExText.Space(ChartExText.Series("waterfall")));
        byte[] package = deck.Build();
        Presentation presentation = deck.Load();
        var settings = (WaterfallSettings)ChartDeck.FrameOf(presentation).Chart.Series.Single().Extended!;
        presentation.Slides[0].Name = "edited";

        AssertSameBytes(package, ChartDeck.Save(presentation), Part, "ppt/media/image1.png");

        settings.ShowConnectorLines = !settings.ShowConnectorLines;
        byte[] saved = ChartDeck.Save(presentation);

        CollectionAssert.AreNotEqual(ChartDeck.Bytes(package, Part), ChartDeck.Bytes(saved, Part));
        Assert.AreEqual(settings.ShowConnectorLines, ((WaterfallSettings)ChartDeck.FrameOf(PageRoundTrip.Load(saved)).Chart.Series.Single().Extended!).ShowConnectorLines);
    }

    [TestMethod]
    public void ChangedChart_IsWritten_AndItsOtherPartsKeepTheirBytes()
    {
        ChartDeck deck = WithParts();
        byte[] package = deck.Build();
        Presentation presentation = deck.Load();
        ChartDeck.FrameOf(presentation).Chart.RoundedCorners = false;

        byte[] saved = ChartDeck.Save(presentation);

        Assert.Contains("<c:roundedCorners val=\"0\" />", ChartDeck.Text(saved, ChartPart));
        Assert.AreEqual(ChartDeck.Parts(package, "ppt/"), ChartDeck.Parts(saved, "ppt/"));
        foreach (string part in new[] { "ppt/embeddings/book1.xlsx", "ppt/charts/style1.xml", "ppt/charts/other1.xml", "ppt/media/image1.png" })
        {
            CollectionAssert.AreEqual(ChartDeck.Bytes(package, part), ChartDeck.Bytes(saved, part), part);
        }

        Chart again = ChartDeck.FrameOf(PageRoundTrip.Load(saved)).Chart;
        Assert.AreEqual((false, 1, ChartDataSourceKind.EmbeddedWorkbook), (again.RoundedCorners, again.Series.Count, again.Data.SourceKind));
        Assert.IsInstanceOfType<PowerSharp.Formatting.PictureFill>(again.Format.Fill);
    }

    [TestMethod]
    public void RemovedWorkbook_LosesItsRelationshipAndPart()
    {
        Presentation presentation = WithParts().Load();
        Chart chart = ChartDeck.FrameOf(presentation).Chart;
        chart.Data.Load(ChartDataSourceKind.None, null, null, autoUpdate: false);
        chart.RoundedCorners = false;

        byte[] saved = ChartDeck.Save(presentation);

        Assert.DoesNotContain("externalData", ChartDeck.Text(saved, ChartPart));
        Assert.AreEqual(string.Empty, ChartDeck.Parts(saved, "ppt/embeddings/"));
    }

    [TestMethod]
    public void NewChart_GetsAPart()
    {
        Presentation presentation = new ChartDeck().Load();
        Chart chart = ChartFixtures.NewChart();
        _ = chart.AddGroup(new PieChartGroup(false)).AddSeries(0);
        presentation.Slides[0].Shapes.Shapes.Add(chart.Frame);

        byte[] saved = ChartDeck.Save(presentation);

        Assert.AreEqual("chart1.xml chart2.xml colors1.xml style1.xml", ChartDeck.Parts(saved, "ppt/charts/"));
        Presentation again = PageRoundTrip.Load(saved);
        Assert.AreEqual((ChartType.ClusteredColumn, ChartType.Pie), (ChartDeck.FrameOf(again).Chart.Type, ChartDeck.FrameOf(again, 1).Chart.Type));
    }

    [TestMethod]
    public void SecondSave_AfterAnotherEdit_HasBoth()
    {
        Presentation presentation = WithParts().Load();
        Chart chart = ChartDeck.FrameOf(presentation).Chart;
        chart.RoundedCorners = false;
        _ = ChartDeck.Save(presentation);
        chart.PlotVisibleOnly = false;

        Chart again = ChartDeck.FrameOf(PageRoundTrip.Load(ChartDeck.Save(presentation))).Chart;
        Assert.AreEqual((false, false), (again.RoundedCorners, again.PlotVisibleOnly));
    }
}
