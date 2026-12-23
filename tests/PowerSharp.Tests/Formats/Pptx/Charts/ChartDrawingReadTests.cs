// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The chart drawing part (T16.15.01). The fixtures of the backlog (corpus/charts/mapping/usershapes) are built here: decks never go into git.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-110")]
[Requirement("SR-CHM-003")]
public sealed class ChartDrawingReadTests
{
    private const string Cdr = "http://schemas.openxmlformats.org/drawingml/2006/chartDrawing";
    private const string From = "<cdr:from><cdr:x>0.25</cdr:x><cdr:y>0.5</cdr:y></cdr:from>";
    private const string To = "<cdr:to><cdr:x>0.75</cdr:x><cdr:y>1</cdr:y></cdr:to>";
    private const string Properties = "<cdr:spPr><a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></cdr:spPr>";
    private const string TextBox = "<cdr:sp macro=\"\" textlink=\"\"><cdr:nvSpPr><cdr:cNvPr id=\"2\" name=\"Note\"/><cdr:cNvSpPr txBox=\"1\"/></cdr:nvSpPr>" + Properties
        + "<cdr:txBody><a:bodyPr/><a:p><a:r><a:t>Peak</a:t></a:r></a:p></cdr:txBody></cdr:sp>";
    private const string Connector = "<cdr:cxnSp macro=\"\"><cdr:nvCxnSpPr><cdr:cNvPr id=\"3\" name=\"Line\"/><cdr:cNvCxnSpPr/></cdr:nvCxnSpPr>" + Properties + "</cdr:cxnSp>";
    private const string Picture = "<cdr:pic><cdr:nvPicPr><cdr:cNvPr id=\"4\" name=\"Logo\"/><cdr:cNvPicPr/></cdr:nvPicPr><cdr:blipFill><a:blip r:embed=\"rId1\"/><a:stretch><a:fillRect/></a:stretch></cdr:blipFill>" + Properties + "</cdr:pic>";
    private const string Group = "<cdr:grpSp><cdr:nvGrpSpPr><cdr:cNvPr id=\"5\" name=\"Pair\"/><cdr:cNvGrpSpPr/></cdr:nvGrpSpPr><cdr:grpSpPr/>" + TextBox + Connector + "</cdr:grpSp>";

    private static string Relative(string shape, string from = From, string to = To)
    {
        return "<cdr:relSizeAnchor>" + from + to + shape + "</cdr:relSizeAnchor>";
    }

    private static ChartDeck Deck(string anchors)
    {
        return new ChartDeck
        {
            Space = "<c:chart><c:plotArea><c:pieChart>" + ChartDeck.Series + "</c:pieChart></c:plotArea></c:chart><c:userShapes r:id=\"rId2\"/>",
            More = (builder, slide, chart) =>
            {
                var drawing = new PowerSharp.Testing.Builders.OpcPart(
                    "/ppt/drawings/drawing1.xml",
                    "application/vnd.openxmlformats-officedocument.drawingml.chartshapes+xml",
                    "<c:userShapes xmlns:c=\"" + ChartDeck.C + "\" xmlns:cdr=\"" + Cdr + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\">" + anchors + "</c:userShapes>");
                _ = builder.AddPart(drawing);
                _ = builder.AddPart("/ppt/media/image7.png", "image/png", Objects.ObjectDecks.Png.ToArray());
                _ = drawing.AddRelationship(RepairDeck.R + "/image", "../media/image7.png", id: "rId1");
                _ = chart.AddRelationship(RepairDeck.R + "/chartUserShapes", "../drawings/drawing1.xml", id: "rId2");
            },
        };
    }

    [TestMethod]
    public void RelativeTextBox_IsAnAutoShapeWithItsAnchorAndText()
    {
        ChartDeck deck = Deck(Relative(TextBox));
        ChartUserShapes shapes = deck.LoadChart().UserShapes!;
        var shape = (AutoShape)shapes.Shapes.Single();
        Assert.AreEqual(("Note", "Peak"), (shape.Name, shape.TextBody!.Paragraphs[0].Runs.First().Text));
        Assert.AreEqual(new ChartShapeAnchor(ChartShapeAnchorKind.RelativeSize, 0.25, 0.5, 0.75, 1, null, null), shapes.GetAnchor(shape));
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    public void AbsolutePicture_HasItsImageAndSize()
    {
        ChartDeck deck = Deck("<cdr:absSizeAnchor>" + From + "<cdr:ext cx=\"12700\" cy=\"25400\"/>" + Picture + "</cdr:absSizeAnchor>");
        ChartUserShapes shapes = deck.LoadChart().UserShapes!;
        var picture = (PictureFrame)shapes.Shapes.Single();
        Assert.IsNotNull(picture.Image);
        Assert.AreEqual(new ChartShapeAnchor(ChartShapeAnchorKind.AbsoluteSize, 0.25, 0.5, null, null, new Length(12700), new Length(25400)), shapes.GetAnchor(picture));
    }

    [TestMethod]
    public void GroupAndConnector_KeepTheirKinds_InDocumentOrder()
    {
        ChartDeck deck = Deck(Relative(Group) + "<cdr:other/>" + Relative(Connector));
        ShapeCollection shapes = deck.LoadChart().UserShapes!.Shapes;
        Assert.AreEqual("GroupShape Connector", string.Join(' ', shapes.Select(static shape => shape.GetType().Name)));
        Assert.HasCount(2, ((GroupShape)shapes[0]).Shapes);
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    public void FractionOutOfRange_IsClamped_AndAnEmptyAnchorIsDropped()
    {
        ChartDeck deck = Deck(Relative(TextBox, "<cdr:from><cdr:x>-1</cdr:x><cdr:y>2</cdr:y></cdr:from>") + Relative(string.Empty));
        ChartUserShapes shapes = deck.LoadChart().UserShapes!;
        ChartShapeAnchor anchor = shapes.GetAnchor(shapes.Shapes.Single());
        Assert.AreEqual((0d, 1d), (anchor.FromX, anchor.FromY));
        Assert.Contains("PS1602", deck.Codes);
    }

    [TestMethod]
    public void SaveOfAChangedChart_CopiesTheDrawingPart()
    {
        ChartDeck deck = Deck(Relative(TextBox) + Relative(Picture));
        byte[] package = deck.Build();
        Presentation presentation = deck.Load();
        Chart chart = ChartDeck.FrameOf(presentation).Chart;
        chart.RoundedCorners = !chart.RoundedCorners;

        byte[] saved = ChartDeck.Save(presentation);

        CollectionAssert.AreEqual(ChartDeck.Bytes(package, "ppt/drawings/drawing1.xml"), ChartDeck.Bytes(saved, "ppt/drawings/drawing1.xml"));
        Assert.Contains("userShapes r:id=\"rId2\"", ChartDeck.Text(saved, "ppt/charts/chart1.xml"));
        Assert.HasCount(2, ChartDeck.FrameOf(PageRoundTrip.Load(saved, new LoadOptions())).Chart.UserShapes!.Shapes);
    }
}
