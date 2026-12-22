// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt;

/// <summary>The links between the shapes of the cached drawing and the nodes (T18.06.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-029")]
public sealed class DrawingLinkerTests
{
    // Node 1 has the presentation points 11 and 12, node 2 has 21, and 90 is a presentation point that no node has.
    private const string Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"1\"/><dgm:pt modelId=\"2\"/>"
        + "<dgm:pt modelId=\"11\" type=\"pres\"/><dgm:pt modelId=\"12\" type=\"pres\"/><dgm:pt modelId=\"21\" type=\"pres\"/><dgm:pt modelId=\"90\" type=\"pres\"/></dgm:ptLst><dgm:cxnLst>"
        + "<dgm:cxn modelId=\"5\" srcId=\"0\" destId=\"1\" srcOrd=\"0\" destOrd=\"0\"/><dgm:cxn modelId=\"6\" srcId=\"0\" destId=\"2\" srcOrd=\"1\" destOrd=\"0\"/>"
        + "<dgm:cxn modelId=\"7\" type=\"presOf\" srcId=\"1\" destId=\"12\" srcOrd=\"0\" destOrd=\"0\"/><dgm:cxn modelId=\"8\" type=\"presOf\" srcId=\"1\" destId=\"11\" srcOrd=\"1\" destOrd=\"0\"/>"
        + "<dgm:cxn modelId=\"9\" type=\"presOf\" srcId=\"2\" destId=\"21\" srcOrd=\"0\" destOrd=\"0\"/></dgm:cxnLst>";

    [TestMethod]
    public void Shapes_LeadToTheirPresentationPointAndNode()
    {
        SmartArtDiagram diagram = Load(out Presentation presentation, "11", "90", "21", "77", "12");
        using (presentation)
        {
            SmartArtDrawingShape[] shapes = [.. diagram.Drawing!.Shapes];

            Assert.AreEqual("11 90 21 - 12", string.Join(' ', shapes.Select(shape => DrawingLinker.FindPresentationPoint(diagram.Data, shape)?.ModelId ?? "-")));
            Assert.AreEqual("1 - 2 - 1", string.Join(' ', shapes.Select(static shape => shape.Node?.ModelId ?? "-")));
        }
    }

    [TestMethod]
    public void NodeWithSeveralShapes_HasThemInZOrder_AlsoWhenStale()
    {
        SmartArtDiagram diagram = Load(out Presentation presentation, "11", "90", "21", "77", "12", "11");
        using (presentation)
        {
            Assert.AreEqual("11 12 11", ShapesOf(diagram, 0));

            diagram.Nodes[1].Text.SetText("Edited");

            Assert.AreEqual(SmartArtDrawingState.Stale, diagram.DrawingState);
            Assert.AreEqual("11 12 11", ShapesOf(diagram, 0));
            Assert.AreEqual("21", ShapesOf(diagram, 1));
            Assert.AreSame(diagram.Nodes[0], diagram.Nodes[0].GetDrawingShapes()[1].Node);
        }
    }

    private static string ShapesOf(SmartArtDiagram diagram, int node)
    {
        return string.Join(' ', diagram.Nodes[node].GetDrawingShapes().Select(static shape => shape.ModelId));
    }

    private static SmartArtDiagram Load(out Presentation presentation, params string[] shapes)
    {
        string xml = string.Concat(shapes.Select(static id => "<dsp:sp modelId=\"" + id + "\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr/></dsp:sp>"));
        return new SmartArtDeck { Data = Data, Shapes = xml }.LoadDiagram(out presentation);
    }
}
