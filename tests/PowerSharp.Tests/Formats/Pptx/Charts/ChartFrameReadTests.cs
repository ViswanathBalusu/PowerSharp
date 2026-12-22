// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Shapes;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The frames of charts, the parts that they lead to, and what a save makes of them (T16.04.03, T16.04.04, T16.04.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-001")]
[Requirement("SR-CHM-002")]
[Requirement("SR-CHM-007")]
[Requirement("SR-CHM-010")]
[Requirement("SR-CHM-011")]
[Requirement("FR-CHM-415")]
public sealed class ChartFrameReadTests
{
    private const string ChartPart = "ppt/charts/chart1.xml";

    [TestMethod]
    public void Frame_HasItsProperties_AndReadsTheChartWhenAskedFor()
    {
        var deck = new ChartDeck { PlotArea = string.Empty };
        ChartFrame frame = ChartDeck.FrameOf(deck.Load());

        // The empty plot area is reported when the part is read, not before.
        Assert.AreEqual((ChartKind.Classic, 7u, "Chart", "alt"), (frame.ChartKind, (uint)frame.Id, frame.Name, frame.AltText));
        Assert.AreEqual(string.Empty, deck.Codes);
        Assert.AreSame(frame, frame.Chart.Frame);
        Assert.AreEqual("PS1602", deck.Codes);
        Assert.IsFalse(frame.Chart.IsChanged);
    }

    [TestMethod]
    [DataRow("../charts/missing.xml", ChartDeck.ChartType, "/chart")]
    [DataRow("../charts/chart1.xml", "application/xml", "/chart")]
    [DataRow("../charts/chart1.xml", ChartDeck.ChartType, "/image")]
    public void FrameWithoutAChartPart_IsUnknown_AndIsKept(string target, string type, string relationship)
    {
        var deck = new ChartDeck { Target = target, Type = type, Relationship = RepairDeck.R + relationship };
        Presentation presentation = deck.Load();

        _ = Assert.IsInstanceOfType<UnknownGraphicFrame>(presentation.Slides[0].Shapes.Shapes.Single());
        Assert.AreEqual("PS1601", deck.Codes);
        presentation.Slides[0].Name = "edited";
        Assert.HasCount(1, ChartDeck.Slide(ChartDeck.Save(presentation)).Descendants(XName.Get("chart", ChartDeck.C)));
    }

    [TestMethod]
    [Requirement("FR-CHM-905")]
    [DataRow("<c:chartSpace xmlns:c=\"" + ChartDeck.C + "\"><c:chart>")]
    [DataRow("<other/>")]
    [DataRow("<!DOCTYPE x [<!ENTITY e \"1\">]><c:chartSpace xmlns:c=\"" + ChartDeck.C + "\"><c:chart/></c:chartSpace>")]
    public void DamagedPart_GivesAnEmptyChart_AndIsKept(string xml)
    {
        var deck = new ChartDeck { Xml = xml };
        byte[] package = deck.Build();
        Presentation presentation = deck.Load();
        Chart chart = ChartDeck.FrameOf(presentation).Chart;

        Assert.AreEqual((false, 0, "PS1601"), (chart.IsReadable, chart.Series.Count, deck.Codes));
        presentation.Slides[0].Name = "edited";
        CollectionAssert.AreEqual(ChartDeck.Bytes(package, ChartPart), ChartDeck.Bytes(ChartDeck.Save(presentation), ChartPart));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UnchangedChart_IsSavedByteForByte(bool isRead)
    {
        var deck = new ChartDeck
        {
            More = static (builder, slide, chart) =>
            {
                _ = builder.AddPart("/ppt/embeddings/book1.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "book");
                _ = chart.AddRelationship(RepairDeck.R + "/package", "../embeddings/book1.xlsx", id: "rId1");
                _ = builder.AddPart("/ppt/charts/other1.xml", "application/x-other+xml", "<other/>");
                _ = chart.AddRelationship("urn:other", "other1.xml", id: "rId2");
            },
        };
        byte[] package = deck.Build();
        Presentation presentation = deck.Load();
        ChartFrame frame = ChartDeck.FrameOf(presentation);
        _ = isRead ? frame.Chart.Series.Count : 0;
        frame.Name = "Renamed";

        byte[] saved = ChartDeck.Save(presentation);

        CollectionAssert.AreEqual(ChartDeck.Bytes(package, ChartPart), ChartDeck.Bytes(saved, ChartPart));
        Assert.AreEqual(("chart1.xml other1.xml", "book1.xlsx"), (ChartDeck.Parts(saved, "ppt/charts/"), ChartDeck.Parts(saved, "ppt/embeddings/")));
        ChartFrame again = ChartDeck.FrameOf(PageRoundTrip.Load(saved));
        Assert.AreEqual(("Renamed", ChartType.ClusteredColumn), (again.Name, again.Chart.Type));
    }

    [TestMethod]
    public void EditedAndRemovedChart_LeavesNoPart()
    {
        Presentation removed = new ChartDeck().Load();
        ChartFrame frame = ChartDeck.FrameOf(removed);
        frame.Chart.RoundedCorners = false;
        _ = removed.Slides[0].Shapes.Shapes.Remove(frame);
        Assert.AreEqual(string.Empty, ChartDeck.Parts(ChartDeck.Save(removed), "ppt/charts/"));
    }

    [TestMethod]
    public void FramesWithOnePart_HaveSeparateCharts_AndKeepThePartShared()
    {
        var deck = new ChartDeck { Shapes = ChartDeck.Frame() + ChartDeck.Frame(8) };
        Presentation presentation = deck.Load();
        ChartFrame first = ChartDeck.FrameOf(presentation);

        Assert.AreNotSame(first.Chart, ChartDeck.FrameOf(presentation, 1).Chart);
        first.Name = "edited";
        byte[] saved = ChartDeck.Save(presentation);
        Assert.AreEqual("chart1.xml", ChartDeck.Parts(saved, "ppt/charts/"));
        Assert.HasCount(1, ChartDeck.Slide(saved).Descendants(XName.Get("chart", ChartDeck.C)).Select(static chart => chart.Attribute(XName.Get("id", RepairDeck.R))!.Value).Distinct());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DuplicatedFrame_HasAChartOfItsOwn(bool isRead)
    {
        Presentation presentation = new ChartDeck().Load();
        ChartFrame original = ChartDeck.FrameOf(presentation);
        _ = isRead ? original.Chart.Series.Count : 0;

        _ = ShapeOps.Kit.Apply(presentation, new DuplicateShapeOperation { Target = ElementRef.Of(original).ToString() }).Applied();
        ChartFrame frame = ChartDeck.FrameOf(presentation, 1);

        Assert.AreNotSame(original.Chart, frame.Chart);
        Assert.AreEqual((1, ChartType.ClusteredColumn), (frame.Chart.Series.Count, frame.Chart.Type));
        Presentation saved = PageRoundTrip.Load(ChartDeck.Save(presentation));
        Assert.AreEqual(2, saved.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<ChartFrame>().Count(static item => item.Chart.Series.Count == 1));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ImportedFrame_BringsItsPartsToTheOtherPresentation(bool isRead)
    {
        var deck = new ChartDeck
        {
            More = static (builder, slide, chart) =>
            {
                _ = builder.AddPart("/ppt/embeddings/book1.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "book");
                _ = chart.AddRelationship(RepairDeck.R + "/package", "../embeddings/book1.xlsx", id: "rId1");
            },
        };
        byte[] package = deck.Build();
        Presentation source = deck.Load();
        ChartFrame original = ChartDeck.FrameOf(source);
        _ = isRead ? original.Chart.Series.Count : 0;
        Presentation target = PageRoundTrip.Load(new RepairDeck().Build().Build());

        _ = target.Slides[0].Shapes.Shapes.InsertClone(target.Slides[0].Shapes.Shapes.Count, original);
        source.Dispose();

        byte[] saved = ChartDeck.Save(target);
        CollectionAssert.AreEqual(ChartDeck.Bytes(package, ChartPart), ChartDeck.Bytes(saved, ChartPart));
        Assert.AreEqual("book1.xlsx", ChartDeck.Parts(saved, "ppt/embeddings/"));
        Assert.AreEqual(ChartType.ClusteredColumn, ChartDeck.FrameOf(PageRoundTrip.Load(saved)).Chart.Type);
    }

    [TestMethod]
    [Requirement("SR-CHM-085")]
    [DataRow("cx1", ChartDeck.Cx1)]
    [DataRow("cx2", "http://schemas.microsoft.com/office/drawing/2015/10/21/chartex")]
    [DataRow("cx4", "http://schemas.microsoft.com/office/drawing/2016/5/10/chartex")]
    public void ExtendedChart_IsReadFromItsBlock_AndIsKept(string prefix, string namespaceUri)
    {
        var deck = ChartDeck.Extended("sunburst", "<cx:title><cx:tx><cx:txData><cx:v>Sales</cx:v></cx:txData></cx:tx></cx:title>", ChartDeck.Block(ChartDeck.PictureFallback(), prefix, namespaceUri));
        byte[] package = deck.Build();
        Presentation presentation = deck.Load();
        ChartFrame frame = ChartDeck.FrameOf(presentation);

        Assert.AreEqual((ChartKind.Extended, ChartType.Sunburst, "Sales"), (frame.ChartKind, frame.Chart.Type, frame.Chart.GetEffectiveTitle()));
        presentation.Slides[0].Name = "edited";
        byte[] saved = ChartDeck.Save(presentation);
        CollectionAssert.AreEqual(ChartDeck.Bytes(package, "ppt/charts/chartEx1.xml"), ChartDeck.Bytes(saved, "ppt/charts/chartEx1.xml"));
        XElement choice = ChartDeck.Slide(saved).Descendants(XName.Get("Choice", ChartDeck.Mc)).Single();
        Assert.AreEqual(namespaceUri, choice.GetNamespaceOfPrefix(choice.Attribute("Requires")!.Value)!.NamespaceName);
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    public void BlockOfAnUnknownNamespace_ShowsItsFallback()
    {
        var deck = ChartDeck.Extended(shapes: ChartDeck.Block(ChartDeck.PictureFallback(), "cx99", "urn:chartex:99"));
        Presentation presentation = deck.Load();
        Assert.IsEmpty(presentation.Slides[0].Shapes.Descendants().OfType<ChartFrame>());
        presentation.Slides[0].Name = "edited";
        Assert.HasCount(1, ChartDeck.Slide(ChartDeck.Save(presentation)).Descendants(XName.Get("chart", ChartDeck.Cx)));
    }
}
