// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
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

        Assert.AreEqual("chart1.xml chart2.xml", ChartDeck.Parts(saved, "ppt/charts/"));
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

    [TestMethod]
    public void ChangedExtendedChart_IsRefused()
    {
        Presentation presentation = ChartDeck.Extended().Load();
        ChartDeck.FrameOf(presentation).Chart.Format.Fill = new PowerSharp.Formatting.NoFill();
        Assert.Contains("S16.14", Assert.ThrowsExactly<FeatureNotSupportedException>(() => ChartDeck.Save(presentation)).Message);
    }
}
