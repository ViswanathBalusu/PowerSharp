// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

/// <summary>Until T18.07.04 writes the data part of an edited diagram, the save reports every edit that it loses (PS1816).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-SMA-204")]
public sealed class UnwrittenEditTests
{
    [TestMethod]
    public void EditedDiagram_IsReportedOnce_WithItsSlideAndShape()
    {
        using Presentation presentation = new SmartArtDeck().Load();
        SmartArtDiagram diagram = SmartArtDeck.FrameOf(presentation).Diagram;
        diagram.Nodes[0].Text.SetText("Lost");
        diagram.Background.Fill = Fill.None;

        Diagnostic reported = Save(presentation).Single();

        string slide = presentation.Slides[0].Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.AreEqual(DiagnosticSeverity.Warning, reported.Severity);
        Assert.AreEqual(DiagnosticCategory.DataLoss, reported.Category);
        StringAssert.Contains(reported.Message, slide, StringComparison.Ordinal);
        StringAssert.Contains(reported.Message, "shape:7", StringComparison.Ordinal);
    }

    [TestMethod]
    public void UneditedDiagram_IsNotReported_WhenItsPageChanges()
    {
        using Presentation presentation = new SmartArtDeck
        {
            Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"1\"><dgm:prSet><dgm:presLayoutVars><dgm:dir/></dgm:presLayoutVars></dgm:prSet><dgm:spPr><a:noFill/></dgm:spPr>"
                + "<dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr><a:hlinkClick r:id=\"rId1\"/></a:rPr><a:t>Link</a:t></a:r></a:p></dgm:t></dgm:pt></dgm:ptLst>"
                + "<dgm:cxnLst><dgm:cxn modelId=\"2\" srcId=\"0\" destId=\"1\" srcOrd=\"0\" destOrd=\"0\"/></dgm:cxnLst>" + SmartArtDeck.Link,
            Relate = static (data, _) => data.AddRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink", "https://example.com/", OpcTargetMode.External, "rId1"),
        }.Load();
        SmartArtFrame frame = SmartArtDeck.FrameOf(presentation);
        SmartArtNode node = frame.Diagram.Nodes[0];
        _ = (node.Text.GetPlainText(), node.Key, node.Picture, frame.Diagram.Document.Text.Paragraphs.Count, frame.Diagram.Background.Fill);
        frame.Name = "Renamed";

        Assert.IsEmpty(Save(presentation));
    }

    [TestMethod]
    public void EditTakenBack_IsNotReported()
    {
        using Presentation presentation = new SmartArtDeck().Load();
        SmartArtDiagram diagram = SmartArtDeck.FrameOf(presentation).Diagram;
        diagram.Background.Fill = Fill.None;
        diagram.Background.Fill = null;

        Assert.IsEmpty(Save(presentation));
    }

    [TestMethod]
    public void Clone_IsReported_OnlyWhenItWasEdited()
    {
        using Presentation presentation = new SmartArtDeck
        {
            Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"1\"><dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>Text</a:t></a:r></a:p></dgm:t></dgm:pt></dgm:ptLst>"
                + "<dgm:cxnLst><dgm:cxn modelId=\"2\" srcId=\"0\" destId=\"1\" srcOrd=\"0\" destOrd=\"0\"/></dgm:cxnLst>" + SmartArtDeck.Link,
        }.Load();
        var clone = (SmartArtFrame)presentation.Slides[0].Shapes.Shapes.InsertClone(1, SmartArtDeck.FrameOf(presentation));
        Assert.IsEmpty(Save(presentation));

        clone.Diagram.Nodes[0].Text.SetText("Lost");

        StringAssert.Contains(Save(presentation).Single().Message, "shape:" + clone.Id, StringComparison.Ordinal);
    }

    private static Diagnostic[] Save(Presentation presentation)
    {
        var sink = new CollectingDiagnosticsSink();
        presentation.Save(Stream.Null, DocumentFormat.Pptx, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        return [.. sink.Diagnostics.Where(static diagnostic => diagnostic.Code.ToString() == "PS1816")];
    }
}
