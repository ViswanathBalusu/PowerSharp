// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Limits;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

/// <summary>Which diagram parts a save copies and which it writes (spec 18 section 6.9).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-SMA-008")]
[Requirement("FR-SMA-204")]
[Requirement("FR-SMA-206")]
[Requirement("FR-SMA-406")]
[Requirement("SR-SMA-125")]
public sealed class VerbatimCopyTests
{
    private const string TextShape = "<dsp:sp modelId=\"5\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr/><dsp:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>Alpha</a:t></a:r></a:p></dsp:txBody></dsp:sp>";

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UneditedDiagram_IsCopied_WhenItsPageIsWritten(bool readAll)
    {
        var deck = new SmartArtDeck { Shapes = TextShape };
        using Presentation presentation = deck.Load();
        SmartArtFrame frame = SmartArtDeck.FrameOf(presentation);
        frame.Name = "Renamed";
        if (readAll)
        {
            _ = (frame.Diagram.Drawing!.Shapes[0].Text!.GetPlainText(), frame.Diagram.Definitions!.Layout, frame.Diagram.Nodes[0].Text.GetPlainText(), frame.Diagram.Background.Fill);
        }

        var saved = SavedDeck.Save(presentation);

        Assert.AreEqual((string.Empty, string.Empty), (saved.Codes, saved.Changed(new SavedDeck(deck.Build()))));
        DrawingRelationshipTests.AssertLinked(saved);
    }

    [TestMethod]
    public void EditedDiagram_HasANewDataPart_AndNoDrawing()
    {
        var deck = new SmartArtDeck();
        using Presentation presentation = deck.Load();
        SmartArtDiagram diagram = SmartArtDeck.FrameOf(presentation).Diagram;
        diagram.Nodes[0].Text.SetText("Edited");
        diagram.AddNode().Text.SetText("Added");
        diagram.Background.Fill = Fill.None;

        var saved = SavedDeck.Save(presentation);

        Assert.AreEqual("PS1806", saved.Codes);
        StringAssert.StartsWith(saved.Reported[0].Message, "1 ", StringComparison.Ordinal);
        Assert.AreEqual("data1 drawing1", saved.Changed(new SavedDeck(deck.Build())));
        using Presentation again = PageRoundTrip.Load(saved.Package);
        SmartArtDiagram read = SmartArtDeck.FrameOf(again).Diagram;
        Assert.AreEqual("Edited Added", string.Join(' ', read.Nodes.Select(static node => node.Text.GetPlainText())));
        Assert.AreEqual(Fill.None, read.Background.Fill);
        Assert.AreEqual(SmartArtDrawingState.Absent, read.DrawingState);
        Assert.AreEqual(string.Empty, SavedDeck.Save(again).Codes);
    }

    [TestMethod]
    public void EditTakenBack_LeavesEveryPartAsItWas()
    {
        var deck = new SmartArtDeck();
        using Presentation presentation = deck.Load();
        SmartArtDiagram diagram = SmartArtDeck.FrameOf(presentation).Diagram;
        diagram.Background.Fill = Fill.None;
        diagram.Background.Fill = null;
        Assert.AreEqual(SmartArtDrawingState.Stale, diagram.DrawingState);

        var saved = SavedDeck.Save(presentation);

        Assert.AreEqual((string.Empty, string.Empty), (saved.Codes, saved.Changed(new SavedDeck(deck.Build()))));
    }

    [TestMethod]
    public void RepairedDiagram_HasANewDataPart_AndKeepsItsDrawing()
    {
        // No node leads to the second point, so the repair adds a connection (FR-SMA-402).
        var deck = new SmartArtDeck { Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"1\"/><dgm:pt modelId=\"9\"/>" + SmartArtDeck.Transitions + "</dgm:ptLst><dgm:cxnLst>" + SmartArtDeck.Connection + "</dgm:cxnLst>" + SmartArtDeck.Link };
        using Presentation presentation = deck.Load();
        Assert.Contains("PS1802", deck.SmartArtCodes);

        var saved = SavedDeck.Save(presentation);

        Assert.AreEqual((string.Empty, "data1"), (saved.Codes, saved.Changed(new SavedDeck(deck.Build()))));
        Assert.HasCount(2, saved.Xml("ppt/diagrams/data1.xml").Descendants().Where(static element => element.Name.LocalName == "cxn").ToArray());
        DrawingRelationshipTests.AssertLinked(saved);
    }

    [TestMethod]
    public void EditedShapesOfTheDrawing_AreWritten()
    {
        var deck = new SmartArtDeck { Shapes = TextShape };
        using Presentation presentation = deck.Load();
        SmartArtDeck.FrameOf(presentation).Diagram.Drawing!.Shapes[0].Text!.SetText("Beta");

        var saved = SavedDeck.Save(presentation);

        Assert.AreEqual((string.Empty, "drawing1"), (saved.Codes, saved.Changed(new SavedDeck(deck.Build()))));
        Assert.AreEqual("Beta", saved.Xml("ppt/diagrams/drawing1.xml").Value);
        DrawingRelationshipTests.AssertLinked(saved);
    }

    [TestMethod]
    [DataRow("<dsp:drawing xmlns:dsp=\"" + SmartArtDeck.Dsp + "\"><dsp:spTree>")]
    [DataRow("<other/>")]
    public void UnreadableDrawing_IsCopied_UntilTheDiagramIsEdited(string xml)
    {
        var deck = new SmartArtDeck { DrawingXml = xml };
        using Presentation presentation = deck.Load();
        SmartArtFrame frame = SmartArtDeck.FrameOf(presentation);
        Assert.IsNull(frame.Diagram.Drawing);
        frame.Name = "Renamed";

        var unedited = SavedDeck.Save(presentation);
        Assert.AreEqual((string.Empty, string.Empty), (unedited.Codes, unedited.Changed(new SavedDeck(deck.Build()))));

        frame.Diagram.Nodes[0].Text.SetText("Edited");

        var edited = SavedDeck.Save(presentation);
        Assert.AreEqual(("PS1806", "colors1 data1 layout1 quickStyle1"), (edited.Codes, edited.Diagrams));
    }

    [TestMethod]
    public void DrawingOverTheLimit_IsCopied_UntilTheDiagramIsEdited()
    {
        var deck = new SmartArtDeck { Shapes = TextShape + TextShape + TextShape };
        using Presentation presentation = deck.Load(new LoadOptions { Limits = new ResourceLimits { MaxShapesPerSlide = 2 } });
        SmartArtFrame frame = SmartArtDeck.FrameOf(presentation);
        Assert.IsNull(frame.Diagram.Drawing);
        frame.Name = "Renamed";
        Assert.AreEqual(string.Empty, SavedDeck.Save(presentation).Changed(new SavedDeck(deck.Build())));

        frame.Diagram.Nodes[0].Text.SetText("Edited");

        Assert.AreEqual("colors1 data1 layout1 quickStyle1", SavedDeck.Save(presentation).Diagrams);
    }

    [TestMethod]
    public void UnknownPartsOfTheDataPart_AreKept()
    {
        var deck = new SmartArtDeck
        {
            Relate = static (data, _) => data.AddRelationship("urn:test:more", "more1.xml", id: "rId9"),
            MoreParts = static (builder, _) => builder.AddPart("/ppt/diagrams/more1.xml", "application/x-more+xml", "<more/>"),
        };
        using Presentation presentation = deck.Load();
        SmartArtDeck.FrameOf(presentation).Diagram.Nodes[0].Text.SetText("Edited");

        var saved = SavedDeck.Save(presentation);

        Assert.AreEqual(("urn:test:more", "more1.xml"), saved.Relationships("ppt/diagrams/data1.xml")["rId9"]);
        Assert.AreEqual("data1 drawing1", saved.Changed(new SavedDeck(deck.Build())));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void EditedOriginalOrClone_LeavesTheOtherAsItWas(bool editsClone)
    {
        var deck = new SmartArtDeck { Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"1\"><dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>Alpha</a:t></a:r></a:p></dgm:t></dgm:pt>" + SmartArtDeck.Transitions + "</dgm:ptLst><dgm:cxnLst>" + SmartArtDeck.Connection + "</dgm:cxnLst>" + SmartArtDeck.Link };
        using Presentation presentation = deck.Load();
        SmartArtFrame original = SmartArtDeck.FrameOf(presentation);
        var clone = (SmartArtFrame)presentation.Slides[0].Shapes.Shapes.InsertClone(1, original);
        (editsClone ? clone : original).Diagram.Nodes[0].Text.SetText("Edited");

        var saved = SavedDeck.Save(presentation);

        Assert.AreEqual("PS1806", saved.Codes);
        using Presentation again = PageRoundTrip.Load(saved.Package);
        SmartArtFrame[] frames = [.. again.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>()];
        Assert.AreEqual(editsClone ? "Alpha Edited" : "Edited Alpha", string.Join(' ', frames.Select(static frame => frame.Diagram.Nodes[0].Text.GetPlainText())));
        Assert.AreEqual(editsClone ? "Fresh Absent" : "Absent Fresh", string.Join(' ', frames.Select(static frame => frame.Diagram.DrawingState)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FrameThatMovedToAnotherSlide_KeepsItsDrawing(bool isEdited)
    {
        using Presentation presentation = new SmartArtDeck { Shapes = TextShape }.Load();
        SmartArtFrame frame = SmartArtDeck.FrameOf(presentation);
        frame.MoveTo(presentation.Slides[1].Shapes.Shapes, 0);
        if (isEdited)
        {
            frame.Diagram.Drawing!.Shapes[0].Text!.SetText("Beta");
        }

        using Presentation again = PageRoundTrip.Load(SavedDeck.Save(presentation).Package);

        Assert.IsEmpty(again.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>());
        SmartArtDiagram read = again.Slides[1].Shapes.Shapes.OfType<SmartArtFrame>().Single().Diagram;
        Assert.AreEqual(isEdited ? "Beta" : "Alpha", read.Drawing!.Shapes[0].Text!.GetPlainText());
    }

    [TestMethod]
    public void FrameOfAnotherPresentation_IsWrittenWithItsEdits()
    {
        using Presentation source = new SmartArtDeck { Shapes = TextShape }.Load();
        using Presentation target = PageRoundTrip.Load(new RepairDeck().Build().Build());
        var copy = (SmartArtFrame)target.Slides[0].Shapes.Shapes.InsertClone(0, SmartArtDeck.FrameOf(source));
        Assert.AreEqual(string.Empty, SavedDeck.Save(target).Codes);
        copy.Diagram.Nodes[0].Text.SetText("Edited");

        var saved = SavedDeck.Save(target);

        Assert.AreEqual(("PS1806", "colors1 data1 layout1 quickStyle1"), (saved.Codes, saved.Diagrams));
        using Presentation again = PageRoundTrip.Load(saved.Package);
        Assert.AreEqual("Edited", again.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Single().Diagram.Nodes[0].Text.GetPlainText());
    }
}
