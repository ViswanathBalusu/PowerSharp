// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

/// <summary>The relationships of a drawing part, and <c>dsp:dataModelExt</c>, which is there exactly when the drawing is.</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-SMA-210")]
[Requirement("SR-SMA-122")]
public sealed class DrawingRelationshipTests
{
    private const string Image = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string Drawing = "ppt/diagrams/drawing1.xml";
    private const string Data = "ppt/diagrams/data1.xml";
    private const string Slide = "ppt/slides/slide1.xml";
    private static readonly XNamespace s_dsp = SmartArtDeck.Dsp;
    private static readonly XNamespace s_r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    // Two shapes of a picture layout: one with a picture and one with text.
    private const string Shapes = "<dsp:sp modelId=\"5\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr><a:blipFill><a:blip r:embed=\"rId4\"/><a:stretch/></a:blipFill></dsp:spPr></dsp:sp>"
        + "<dsp:sp modelId=\"6\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr/><dsp:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>Alpha</a:t></a:r></a:p></dsp:txBody></dsp:sp>";

    [TestMethod]
    public void EditedDrawing_KeepsTheRelationshipsOfItsImages()
    {
        using Presentation presentation = PictureDeck().Load();
        SmartArtFrame frame = SmartArtDeck.FrameOf(presentation);
        frame.Diagram.Drawing!.Shapes[1].Text!.SetText("Beta");

        var saved = SavedDeck.Save(presentation);

        Assert.AreEqual(string.Empty, saved.Codes);
        Assert.AreEqual(("image", "../media/image1.png"), saved.Relationships(Drawing).Single(static pair => pair.Key == "rId4").Value);
        Assert.AreEqual("rId4", saved.Xml(Drawing).Descendants().Single(static element => element.Name.LocalName == "blip").Attribute(s_r + "embed")!.Value);
        Assert.AreEqual("Beta", saved.Xml(Drawing).Value);
        Assert.AreEqual("drawing1", saved.Changed(new SavedDeck(PictureDeck().Build())));
        AssertLinked(saved);
        using Presentation again = PageRoundTrip.Load(saved.Package);
        SmartArtDrawing drawing = SmartArtDeck.FrameOf(again).Diagram.Drawing!;
        Assert.AreEqual("/ppt/media/image1.png", ((PictureFill)drawing.Shapes[0].Properties.Fill!).Blip.Image!.Value.PartName);
    }

    [TestMethod]
    public void ImageThatNoShapeShowsAnyMore_HasNoRelationship()
    {
        using Presentation presentation = PictureDeck().Load();
        SmartArtDrawing drawing = SmartArtDeck.FrameOf(presentation).Diagram.Drawing!;
        drawing.Shapes[0].Properties.Format.Fill = Fill.None;

        var saved = SavedDeck.Save(presentation);

        Assert.IsEmpty(saved.Relationships(Drawing));
        Assert.IsFalse(saved.Has("ppt/media/image1.png"));
    }

    [TestMethod]
    public void StaleDrawing_IsLeftOut_WithItsRelationshipAndExtension()
    {
        using Presentation presentation = PictureDeck().Load();
        SmartArtDeck.FrameOf(presentation).Diagram.Nodes[0].Text.SetText("Edited");

        var saved = SavedDeck.Save(presentation);

        Assert.AreEqual("PS1806", saved.Codes);
        Assert.AreEqual("colors1 data1 layout1 quickStyle1", saved.Diagrams);
        Assert.IsFalse(saved.Relationships(Slide).Values.Any(static relationship => relationship.Type == "diagramDrawing"));
        Assert.IsEmpty(saved.Xml(Data).Descendants(s_dsp + "dataModelExt"));
        Assert.IsFalse(saved.Has("ppt/media/image1.png"));
    }

    // The page has a relationship to the drawing, and the data part names it.
    internal static void AssertLinked(SavedDeck saved)
    {
        XElement link = saved.Xml(Data).Descendants(s_dsp + "dataModelExt").Single();
        Assert.AreEqual("http://schemas.openxmlformats.org/drawingml/2006/diagram", link.Attribute("minVer")!.Value);
        Assert.AreEqual(("diagramDrawing", "../diagrams/drawing1.xml"), saved.Relationships(Slide)[link.Attribute("relId")!.Value]);
    }

    private static SmartArtDeck PictureDeck()
    {
        return new SmartArtDeck { Shapes = Shapes, Relate = static (_, drawing) => drawing.AddRelationship(Image, "../media/image1.png", id: "rId4") };
    }
}
