// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SMA-032")]
[Requirement("FR-SMA-031")]
public sealed class DataPartRelationshipTests
{
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    [TestMethod]
    public void PictureOfAPresentationPoint_IsAnImageThatTheFrameUses()
    {
        SmartArtDiagram diagram = Load("<a:blip r:embed=\"rId1\"/>", out Presentation presentation);
        using (presentation)
        {
            Blip blip = BlipOf(diagram);
            Assert.AreEqual("/ppt/media/image1.png", blip.Image!.Value.PartName);
            Assert.AreSame(diagram.Parent, presentation.Images.GetUsages(presentation.Images.Single()).Single().Node);
        }
    }

    [TestMethod]
    public void LinkedPicture_StaysALink()
    {
        SmartArtDiagram diagram = Load("<a:blip r:link=\"rId2\"/>", out Presentation presentation);
        using (presentation)
        {
            Blip blip = BlipOf(diagram);
            Assert.IsNull(blip.Image);
            Assert.AreEqual("https://example.com/a.png", blip.Link!.ToString());
        }
    }

    [TestMethod]
    public void MissingImage_IsReported_AndTheDiagramIsRead()
    {
        SmartArtDeck deck = Deck("<a:blip r:embed=\"rId9\"/>");
        SmartArtDiagram diagram = deck.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            Assert.IsNull(BlipOf(diagram).Image);
            Assert.IsTrue(deck.Diagnostics.Any(static diagnostic => diagnostic.Location?.PartName == "/ppt/diagrams/data1.xml"));
            Assert.AreEqual(string.Empty, deck.SmartArtCodes);
        }
    }

    [TestMethod]
    public void HyperlinkInNodeText_ResolvesThroughTheDataPart()
    {
        SmartArtDiagram diagram = Load("<a:blip r:embed=\"rId1\"/>", out Presentation presentation);
        using (presentation)
        {
            var run = (PowerSharp.RichText.Run)diagram.Data.Points[2].TextBody!.Paragraphs[0].Items[0];
            Assert.AreEqual("https://example.com/", run.Properties.ClickHyperlink!.Url);
        }
    }

    private static Blip BlipOf(SmartArtDiagram diagram)
    {
        return ((PictureFill)diagram.Data.Points[1].ShapeProperties!.Fill!).Blip;
    }

    private static SmartArtDiagram Load(string blip, out Presentation presentation)
    {
        return Deck(blip).LoadDiagram(out presentation);
    }

    private static SmartArtDeck Deck(string blip)
    {
        return new SmartArtDeck
        {
            Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"1\" type=\"pres\"><dgm:prSet presName=\"image\"/><dgm:spPr><a:blipFill>" + blip + "<a:stretch/></a:blipFill></dgm:spPr></dgm:pt>"
                + "<dgm:pt modelId=\"2\"><dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr><a:hlinkClick r:id=\"rId3\"/></a:rPr><a:t>go</a:t></a:r></a:p></dgm:t></dgm:pt>"
                + "<dgm:pt modelId=\"4\" type=\"parTrans\" cxnId=\"3\"/><dgm:pt modelId=\"5\" type=\"sibTrans\" cxnId=\"3\"/></dgm:ptLst>"
                + "<dgm:cxnLst><dgm:cxn modelId=\"3\" srcId=\"0\" destId=\"2\" srcOrd=\"0\" destOrd=\"0\" parTransId=\"4\" sibTransId=\"5\"/></dgm:cxnLst>",
            Relate = static (data, _) =>
            {
                _ = data.AddRelationship(R + "image", "../media/image1.png", id: "rId1");
                _ = data.AddRelationship(R + "image", "https://example.com/a.png", OpcTargetMode.External, "rId2");
                _ = data.AddRelationship(R + "hyperlink", "https://example.com/", OpcTargetMode.External, "rId3");
            },
        };
    }
}
