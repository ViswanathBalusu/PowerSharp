// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>How the parts of a chart are found, and when they are read (T16.04.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-002")]
[Requirement("SR-CHM-003")]
[Requirement("FR-CHM-906")]
public sealed class ChartPartResolverTests
{
    private const string Sheet = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string Space = "<c:chart><c:plotArea><c:pieChart>" + ChartDeck.Series + "</c:pieChart></c:plotArea></c:chart>";

    private static ChartDeck WithWorkbook()
    {
        return new ChartDeck
        {
            Space = Space + "<c:externalData r:id=\"rId1\"/>",
            More = static (builder, slide, chart) =>
            {
                _ = builder.AddPart("/ppt/embeddings/book1.xlsx", Sheet, "the bytes of a workbook");
                _ = chart.AddRelationship(RepairDeck.R + "/package", "../embeddings/book1.xlsx", id: "rId1");
            },
        };
    }

    [TestMethod]
    public void ChartIsReadOnAccess_AndTheWorkbookNotAtAll()
    {
        // XML parts have no counter: a read of the chart is seen by its model, and by the report of a damaged part (below).
        using Presentation presentation = WithWorkbook().Load();
        ChartFrame frame = ChartDeck.FrameOf(presentation);
        Assert.IsNull(frame.ChartIfRead);
        Assert.AreEqual(0L, presentation.Blobs.Metrics.TotalBytesRead);

        Assert.AreEqual((1, ChartDataSourceKind.EmbeddedWorkbook), (frame.Chart.Series.Count, frame.Chart.Data.SourceKind));
        Assert.AreEqual(0L, presentation.Blobs.Metrics.TotalBytesRead);
    }

    [TestMethod]
    [DataRow("../charts/missing.xml", ChartDeck.ChartType, "/chart", DisplayName = "missing part")]
    [DataRow("../charts/chart1.xml", "application/xml", "/chart", DisplayName = "wrong content type")]
    [DataRow("../charts/chart1.xml", ChartDeck.ChartExType, "/chart", DisplayName = "content type of the other family")]
    [DataRow("../charts/chart1.xml", ChartDeck.ChartType, "/image", DisplayName = "wrong relationship type")]
    public void FrameWithoutAChartPart_IsReportedOnce_AndAnExistingPartIsKept(string target, string type, string relationship)
    {
        var deck = new ChartDeck { Target = target, Type = type, Relationship = RepairDeck.R + relationship };
        Presentation presentation = deck.Load();

        _ = Assert.IsInstanceOfType<UnknownGraphicFrame>(presentation.Slides[0].Shapes.Shapes.Single());
        Assert.AreEqual("PS1601", deck.Codes);
        Assert.AreEqual(RepairDeck.Slide1, deck.Diagnostics.Single(static diagnostic => diagnostic.Code.ToString() == "PS1601").Location!.PartName);
        presentation.Slides[0].Name = "edited";
        Assert.AreEqual(target.Contains("missing", StringComparison.Ordinal) ? string.Empty : "chart1.xml", ChartDeck.Parts(ChartDeck.Save(presentation), "ppt/charts/"));
    }

    [TestMethod]
    [DataRow("<c:chartSpace xmlns:c=\"" + ChartDeck.C + "\"><c:chart>", DisplayName = "not well-formed")]
    [DataRow("<other/>", DisplayName = "another root")]
    public void DamagedPart_IsReportedWhenItIsRead(string xml)
    {
        var deck = new ChartDeck { Xml = xml };
        ChartFrame frame = ChartDeck.FrameOf(deck.Load());
        Assert.AreEqual(string.Empty, deck.Codes);

        Assert.IsFalse(frame.Chart.IsReadable);
        Assert.AreEqual("PS1601", deck.Codes);
        Assert.AreEqual("/ppt/charts/chart1.xml", deck.Diagnostics.Single(static diagnostic => diagnostic.Code.ToString() == "PS1601").Location!.PartName);
    }

    [TestMethod]
    [DataRow("http://schemas.microsoft.com/office/2011/relationships/chartStyle", "PS1601")]
    [DataRow("urn:unknown", "")]
    public void MissingRelatedPart_IsReported_AndTheChartIsRead(string relationship, string codes)
    {
        var deck = new ChartDeck { Space = Space, More = (builder, slide, chart) => chart.AddRelationship(relationship, "gone.xml", id: "rId3") };
        Chart chart = deck.LoadChart();
        Assert.AreEqual((true, 1, codes), (chart.IsReadable, chart.Series.Count, deck.Codes));
    }

    [TestMethod]
    [DataRow("sldMaster", RepairDeck.Master1)]
    [DataRow("sldLayout", RepairDeck.Layout1)]
    [DataRow("notes", RepairDeck.Notes1)]
    [DataRow("notesMaster", RepairDeck.NotesMaster1)]
    [DataRow("handoutMaster", RepairDeck.HandoutMaster1)]
    public void ChartsOfOtherPages_AreFound_AndSaved(string root, string part)
    {
        // The deck writes its pages without shapes; the frame goes into the tree of the page.
        OpcBuilder plain = new RepairDeck().Build();
        string xml = Encoding.UTF8.GetString(plain.Parts.Single(item => item.PartName == part).Data);
        Assert.Contains("<p:" + root, xml);
        xml = xml.Replace("</p:spTree>", ChartDeck.Frame().Replace("<p:graphicFrame>", "<p:graphicFrame xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\">", StringComparison.Ordinal) + "</p:spTree>", StringComparison.Ordinal);
        OpcBuilder builder = new RepairDeck().With(part, xml).Build();
        _ = builder.Parts.Single(item => item.PartName == part).AddRelationship(RepairDeck.R + "/chart", "../charts/chart1.xml", id: "rId40");
        _ = builder.AddPart("/ppt/charts/chart1.xml", ChartDeck.ChartType, "<c:chartSpace xmlns:c=\"" + ChartDeck.C + "\">" + Space + "</c:chartSpace>");
        Presentation presentation = PageRoundTrip.Load(builder.Build());

        ChartFrame frame = Find(presentation);
        Assert.AreEqual(1, frame.Chart.Series.Count);
        frame.Chart.RoundedCorners = false;
        Assert.IsFalse(Find(PageRoundTrip.Load(ChartDeck.Save(presentation))).Chart.RoundedCorners);

        ChartFrame Find(Presentation deck)
        {
            return PageRoundTrip.PagesOf(deck).Single(page => page.Value.Part.Name.Value == part).Key.Shapes.Descendants().OfType<ChartFrame>().Single();
        }
    }
}
