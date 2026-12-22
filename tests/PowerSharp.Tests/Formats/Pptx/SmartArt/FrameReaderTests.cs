// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SMA-001")]
[Requirement("SR-SMA-002")]
[Requirement("SR-SMA-005")]
public sealed class FrameReaderTests
{
    [TestMethod]
    public void Frame_IsASmartArtFrame_WithItsPropertiesAndDiagram()
    {
        var deck = new SmartArtDeck();
        using Presentation presentation = deck.Load();
        SmartArtFrame frame = SmartArtDeck.FrameOf(presentation);

        Assert.AreEqual((7u, "Diagram", "alt"), (frame.Id, frame.Name, frame.AltText));
        Assert.AreEqual(3000, frame.DeclaredTransform!.Extent!.Value.Width.Emu);
        Assert.HasCount(1, frame.Preserved);
        Assert.HasCount(4, frame.Diagram.Data.Points);
        Assert.AreEqual("1", frame.Diagram.Nodes[0].ModelId);
        Assert.AreEqual(SmartArtDrawingState.Fresh, frame.Diagram.DrawingState);
        Assert.HasCount(1, frame.Diagram.Drawing!.Shapes);
        Assert.AreEqual(string.Empty, deck.SmartArtCodes);
    }

    [TestMethod]
    public void NamespacesOfTheParts_AreNotReportedAsForeign()
    {
        var deck = new SmartArtDeck { Data = "<dgm:ptLst/>" + SmartArtDeck.Link };
        using Presentation presentation = deck.Load();

        Assert.IsFalse(deck.Diagnostics.Any(static diagnostic => diagnostic.Message.Contains("diagram", StringComparison.Ordinal)));
        Assert.IsFalse(deck.Diagnostics.Any(static diagnostic => diagnostic.Location?.PartName == "/ppt/diagrams/drawing1.xml"));
    }

    [TestMethod]
    [DataRow("r:dm=\"rId31\" r:lo=\"rId32\" r:qs=\"rId33\"", DisplayName = "missing attribute")]
    [DataRow("r:dm=\"rId31\" r:lo=\"rId32\" r:qs=\"rId33\" r:cs=\"rId99\"", DisplayName = "missing relationship")]
    [DataRow("r:dm=\"rId32\" r:lo=\"rId31\" r:qs=\"rId33\" r:cs=\"rId34\"", DisplayName = "wrong relationship type")]
    public void BadRelationships_KeepTheFrameOpaque(string relIds)
    {
        AssertOpaque(new SmartArtDeck { RelIds = relIds }, "PS1801");
    }

    [TestMethod]
    public void WrongContentType_KeepsTheFrameOpaque()
    {
        AssertOpaque(new SmartArtDeck { DataType = "application/xml" }, "PS1801");
    }

    [TestMethod]
    [DataRow("<dgm:dataModel xmlns:dgm=\"http://schemas.openxmlformats.org/drawingml/2006/diagram\"><dgm:ptLst>", DisplayName = "not well-formed")]
    [DataRow("<other/>", DisplayName = "wrong root")]
    public void UnreadableData_KeepsTheFrameOpaque(string xml)
    {
        AssertOpaque(new SmartArtDeck { DataXml = xml }, "PS1801");
    }

    [TestMethod]
    [DataRow(false, DisplayName = "read on first access")]
    [DataRow(true, DisplayName = "read with the page")]
    public void UnreadableDrawing_LeavesADiagramWithoutDrawing(bool hasRelationship)
    {
        var deck = new SmartArtDeck { DrawingXml = "<dsp:drawing xmlns:dsp=\"" + SmartArtDeck.Dsp + "\">" };
        if (hasRelationship)
        {
            deck.Relate = static (_, drawing) => _ = drawing.AddRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/image", "../media/image1.png", id: "rId1");
        }

        SmartArtDiagram diagram = deck.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            Assert.AreEqual(hasRelationship ? "PS1801" : string.Empty, deck.SmartArtCodes);
            Assert.IsNull(diagram.Drawing);
            Assert.IsNull(diagram.Drawing);
            Assert.AreEqual("PS1801", deck.SmartArtCodes);
            Assert.AreEqual(SmartArtDrawingState.Absent, diagram.DrawingState);
            Assert.HasCount(1, diagram.Nodes);
        }
    }

    [TestMethod]
    [DataRow(1, SmartArtDrawingState.Fresh)]
    [DataRow(2, SmartArtDrawingState.Absent)]
    [DataRow(0, SmartArtDrawingState.Absent)]
    public void Drawing_IsFoundWithoutTheExtension_WhenItIsTheOnlyOne(int drawings, SmartArtDrawingState expected)
    {
        using Presentation presentation = new SmartArtDeck { Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/></dgm:ptLst>", Drawings = drawings }.Load();

        Assert.AreEqual(expected, SmartArtDeck.FrameOf(presentation).Diagram.DrawingState);
    }

    [TestMethod]
    public void Drawing_ThatAnotherDiagramNames_IsNotTaken()
    {
        const string Other = "<dgm:dataModel xmlns:dgm=\"" + SmartArtDeck.Dgm + "\"><dgm:ptLst/></dgm:dataModel>";
        var deck = new SmartArtDeck
        {
            MoreShapes = SmartArtDeck.Frame("r:dm=\"rId41\" r:lo=\"rId32\" r:qs=\"rId33\" r:cs=\"rId34\"", 8),
            MoreParts = static (builder, page) =>
            {
                _ = builder.AddPart("/ppt/diagrams/data2.xml", "application/vnd.openxmlformats-officedocument.drawingml.diagramData+xml", Other);
                _ = page.AddRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/diagramData", "../diagrams/data2.xml", id: "rId41");
            },
        };
        using Presentation presentation = deck.Load();

        Assert.AreEqual(SmartArtDrawingState.Fresh, SmartArtDeck.FrameOf(presentation).Diagram.DrawingState);
        Assert.AreEqual(SmartArtDrawingState.Absent, ((SmartArtFrame)presentation.Slides[0].Shapes.Shapes[1]).Diagram.DrawingState);
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    public void ChangedSlide_KeepsTheDiagram()
    {
        using Presentation presentation = new SmartArtDeck().Load();
        SmartArtDeck.FrameOf(presentation).Name = "Renamed";

        using Presentation again = SmartArtDeck.Reload(presentation);
        SmartArtFrame frame = SmartArtDeck.FrameOf(again);

        Assert.AreEqual("Renamed", frame.Name);
        Assert.HasCount(1, frame.Preserved);
        Assert.HasCount(4, frame.Diagram.Data.Points);
        Assert.AreEqual(SmartArtDrawingState.Fresh, frame.Diagram.DrawingState);
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    public void ClonedSlideAndFrame_KeepTheDiagram()
    {
        using Presentation presentation = new SmartArtDeck().Load();
        Slide slide = presentation.Slides[0];
        _ = slide.Shapes.Shapes.InsertClone(1, SmartArtDeck.FrameOf(presentation));

        using Presentation again = SmartArtDeck.Reload(presentation);

        Assert.HasCount(4, ((SmartArtFrame)again.Slides[0].Shapes.Shapes[1]).Diagram.Data.Points);
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    public void DeckSavedByPowerPoint_IsReadWhole()
    {
        var sink = new CollectingDiagnosticsSink();
        using Presentation presentation = PageRoundTrip.Load(ObjectDecks.Fixture("smartart-row"), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        SmartArtDiagram diagram = SmartArtDeck.FrameOf(presentation).Diagram;

        Assert.IsEmpty(sink.Diagnostics);
        Assert.AreEqual("Alpha Beta Gamma", string.Join(' ', diagram.Nodes.Select(static node => node.Text.GetPlainText())));
        Assert.AreEqual("2976 2032992 4063007", string.Join(' ', diagram.Nodes.Select(static node => node.GetDrawingShapes().Single().Transform!.Offset!.Value.X.Emu)));
        Assert.IsTrue(diagram.Nodes.All(static node => node.ParentTransition is not null && node.SiblingTransition is not null));
        Assert.IsFalse(diagram.Data.Points.Any(static point => point.HasPreserved));
        Assert.IsEmpty(SmartArtInvariants.Check(diagram));
    }

    private static void AssertOpaque(SmartArtDeck deck, string code)
    {
        using Presentation presentation = deck.Load();
        var frame = (UnknownGraphicFrame)presentation.Slides[0].Shapes.Shapes[0];

        Assert.AreEqual("Diagram", frame.Name);
        Assert.Contains("relIds", frame.GraphicData.Text!);
        Assert.AreEqual(code, deck.SmartArtCodes);
    }
}
