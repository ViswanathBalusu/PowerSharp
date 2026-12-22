// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.RichText;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-024")]
[Requirement("FR-SMA-028")]
[Requirement("FR-SMA-030")]
public sealed class NodeTextTests
{
    private const string Paragraphs = "<dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>One</a:t></a:r></a:p><a:p><a:r><a:t>Two</a:t></a:r></a:p></dgm:t>";
    private const string Transition = "<dgm:spPr><a:noFill/></dgm:spPr><dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>then</a:t></a:r></a:p></dgm:t>";

    [TestMethod]
    public void Text_IsTheBodyOfThePoint()
    {
        SmartArtDiagram diagram = Load(out Presentation presentation);
        using (presentation)
        {
            SmartArtNode node = diagram.Nodes[0];

            Assert.AreSame(node.Point.TextBody, node.Text);
            Assert.AreEqual("One|Two", string.Join('|', node.Text.Paragraphs.Select(static paragraph => ((Run)paragraph.Items[0]).Text)));
        }
    }

    [TestMethod]
    public void MissingText_IsAnEmptyBody_AndReadingItAddsNothing()
    {
        SmartArtDiagram diagram = Load(out Presentation presentation);
        using (presentation)
        {
            SmartArtNode node = diagram.Nodes[1];
            long version = presentation.Version;

            TextBody text = node.Text;
            Assert.AreEqual(string.Empty, text.GetPlainText());
            Assert.AreSame(text, node.Text);
            Assert.IsNull(node.Point.TextBody);
            Assert.IsNull(diagram.Copy().Nodes[1].Point.TextBody);
            Assert.AreEqual(version, presentation.Version);
            Assert.AreEqual(SmartArtDrawingState.Fresh, diagram.DrawingState);
        }
    }

    [TestMethod]
    public void ChangingAnEmptyBody_AddsTheText_AndMakesTheDrawingStale()
    {
        SmartArtDiagram diagram = Load(out Presentation presentation);
        using (presentation)
        {
            SmartArtNode node = diagram.Nodes[1];
            TextBody text = node.Text;

            text.SetText("New");

            Assert.AreSame(text, node.Point.TextBody);
            Assert.AreEqual("New", node.Text.GetPlainText());
            Assert.AreEqual(SmartArtDrawingState.Stale, diagram.DrawingState);
        }
    }

    [TestMethod]
    public void RolledBackText_LeavesThePointWithout()
    {
        SmartArtDiagram diagram = Load(out Presentation presentation);
        using (presentation)
        {
            SmartArtNode node = diagram.Nodes[1];
            using (var transaction = DeckTransaction.Begin(presentation))
            {
                node.Text.SetText("New");
                transaction.Rollback();
            }

            Assert.IsNull(node.Point.TextBody);
            Assert.AreEqual(string.Empty, node.Text.GetPlainText());
            Assert.AreEqual(SmartArtDrawingState.Fresh, diagram.DrawingState);
            node.Text.SetText("Again");
            Assert.AreEqual("Again", node.Point.TextBody!.GetPlainText());
        }
    }

    [TestMethod]
    public void ChangingARun_MakesTheDrawingStale()
    {
        SmartArtDiagram diagram = Load(out Presentation presentation);
        using (presentation)
        {
            ((Run)diagram.Nodes[0].Text.Paragraphs[1].Items[0]).Text = "Changed";

            Assert.AreEqual(SmartArtDrawingState.Stale, diagram.DrawingState);
        }
    }

    [TestMethod]
    public void Transitions_ShowTheirTextAndFormatting()
    {
        SmartArtDiagram diagram = Load(out Presentation presentation);
        using (presentation)
        {
            SmartArtTransition sibling = diagram.Nodes[0].SiblingTransition!;

            Assert.AreEqual("11", sibling.ModelId);
            Assert.AreEqual("then", sibling.Text.GetPlainText());
            Assert.IsInstanceOfType<PowerSharp.Formatting.NoFill>(sibling.ShapeProperties!.Fill);
            Assert.AreSame(sibling, diagram.Nodes[0].SiblingTransition);
            Assert.AreEqual("10", diagram.Nodes[0].ParentTransition!.ModelId);
            Assert.AreEqual(string.Empty, diagram.Nodes[0].ParentTransition!.Text.GetPlainText());
            Assert.AreEqual(string.Empty, diagram.Nodes[1].SiblingTransition!.Text.GetPlainText(), "The load creates what a connection lacks.");
            Assert.IsNull(diagram.Document.ParentTransition);
        }
    }

    [TestMethod]
    public void Picture_IsTheFillOfThePresentationPointOfTheNode()
    {
        SmartArtDiagram diagram = Load(out Presentation presentation);
        using (presentation)
        {
            SmartArtNodePicture picture = diagram.Nodes[0].Picture!;

            Assert.AreEqual(("imgNode", "/ppt/media/image1.png"), (picture.PresentationName, picture.Image!.Value.PartName));
            Assert.IsNull(diagram.Nodes[1].Picture);
        }
    }

    // Node 1 has two paragraphs, both transitions and a picture; node 2 has nothing.
    private static SmartArtDiagram Load(out Presentation presentation)
    {
        return new SmartArtDeck
        {
            Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"1\">" + Paragraphs + "</dgm:pt><dgm:pt modelId=\"2\"/>"
                + "<dgm:pt modelId=\"10\" type=\"parTrans\" cxnId=\"5\"/><dgm:pt modelId=\"11\" type=\"sibTrans\" cxnId=\"5\">" + Transition + "</dgm:pt>"
                + "<dgm:pt modelId=\"20\" type=\"pres\"><dgm:prSet presAssocID=\"1\" presName=\"textNode\"/><dgm:spPr/></dgm:pt>"
                + "<dgm:pt modelId=\"21\" type=\"pres\"><dgm:prSet presAssocID=\"1\" presName=\"imgNode\"/><dgm:spPr><a:blipFill><a:blip r:embed=\"rId1\"/><a:stretch/></a:blipFill></dgm:spPr></dgm:pt>"
                + "</dgm:ptLst><dgm:cxnLst><dgm:cxn modelId=\"5\" srcId=\"0\" destId=\"1\" srcOrd=\"0\" destOrd=\"0\" parTransId=\"10\" sibTransId=\"11\"/>"
                + "<dgm:cxn modelId=\"6\" srcId=\"0\" destId=\"2\" srcOrd=\"1\" destOrd=\"0\"/></dgm:cxnLst>" + SmartArtDeck.Link,
            Relate = static (data, _) => data.AddRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/image", "../media/image1.png", id: "rId1"),
        }.LoadDiagram(out presentation);
    }
}
