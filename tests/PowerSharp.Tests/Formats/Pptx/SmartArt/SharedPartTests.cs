// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

/// <summary>Diagram parts that several frames show: each frame has its own after a save (SR-SMA-006).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-SMA-006")]
public sealed class SharedPartTests
{
    private const string Type = "application/vnd.openxmlformats-officedocument.drawingml.";

    [TestMethod]
    public void SecondFrameOfAllParts_GetsCopies()
    {
        var deck = new SmartArtDeck { MoreShapes = SmartArtDeck.Frame(SmartArtDeck.Ids, 8) };
        using Presentation presentation = deck.Load();
        Assert.AreEqual("PS1815", deck.SmartArtCodes);

        byte[] saved = Save(presentation);

        Assert.AreEqual("colors 2 data 2 drawing 2 layout 2 quickStyle 2", CountParts(saved));
        AssertSound(saved, 2);
    }

    [TestMethod]
    public void OnlyTheSharedPart_IsCopied()
    {
        var deck = new SmartArtDeck
        {
            MoreShapes = SmartArtDeck.Frame("r:dm=\"rId41\" r:lo=\"rId32\" r:qs=\"rId43\" r:cs=\"rId44\"", 8),
            MoreParts = static (builder, page) =>
            {
                const string Root = " xmlns:dgm=\"" + SmartArtDeck.Dgm + "\"";
                _ = builder.AddPart("/ppt/diagrams/data2.xml", Type + "diagramData+xml", "<dgm:dataModel" + Root + "><dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/></dgm:ptLst></dgm:dataModel>");
                _ = builder.AddPart("/ppt/diagrams/quickStyle2.xml", Type + "diagramStyle+xml", "<dgm:styleDef" + Root + "/>");
                _ = builder.AddPart("/ppt/diagrams/colors2.xml", Type + "diagramColors+xml", "<dgm:colorsDef" + Root + "/>");
                _ = page.AddRelationship(RepairDeck.R + "/diagramData", "../diagrams/data2.xml", id: "rId41");
                _ = page.AddRelationship(RepairDeck.R + "/diagramQuickStyle", "../diagrams/quickStyle2.xml", id: "rId43");
                _ = page.AddRelationship(RepairDeck.R + "/diagramColors", "../diagrams/colors2.xml", id: "rId44");
            },
        };
        using Presentation presentation = deck.Load();
        Assert.AreEqual("PS1815", deck.SmartArtCodes);

        Assert.AreEqual("colors 2 data 2 drawing 1 layout 2 quickStyle 2", CountParts(Save(presentation)));
    }

    [TestMethod]
    public void FrameOfAnotherSlide_GetsCopies()
    {
        var deck = new SmartArtDeck
        {
            MoreParts = static (builder, page) =>
            {
                int index = builder.Parts.ToList().FindIndex(static part => part.PartName == RepairDeck.Slide2);
                OpcPart old = builder.Parts[index];
                var slide = new OpcPart(
                    RepairDeck.Slide2,
                    old.ContentType,
                    "<p:sld xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\" xmlns:x=\"urn:test:x\"><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/>"
                    + "<p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + SmartArtDeck.Frame(SmartArtDeck.Ids) + "</p:spTree></p:cSld></p:sld>");
                foreach (OpcRelationship relationship in old.Relationships.Concat(page.Relationships.Where(static relationship => relationship.Target.Contains("/diagrams/", StringComparison.Ordinal))))
                {
                    slide.Relationships.Add(relationship);
                }

                builder.Parts[index] = slide;
            },
        };
        using Presentation presentation = deck.Load();
        Assert.AreEqual("PS1815", deck.SmartArtCodes);

        byte[] saved = Save(presentation);

        Assert.AreEqual("colors 2 data 2 drawing 2 layout 2 quickStyle 2", CountParts(saved));
        AssertSound(saved, 2);
    }

    [TestMethod]
    public void Clone_HasItsOwnDrawing()
    {
        using Presentation presentation = new SmartArtDeck().Load();
        _ = presentation.Slides[0].Shapes.Shapes.InsertClone(1, SmartArtDeck.FrameOf(presentation));

        byte[] saved = Save(presentation);

        Assert.AreEqual("colors 2 data 2 drawing 2 layout 2 quickStyle 2", CountParts(saved));
        AssertSound(saved, 2);
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static string CountParts(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package));
        return string.Join(' ', zip.Entries
            .Where(static entry => entry.FullName.StartsWith("ppt/diagrams/", StringComparison.Ordinal) && entry.Name.EndsWith(".xml", StringComparison.Ordinal))
            .GroupBy(static entry => entry.Name[..^4].TrimEnd("0123456789".ToCharArray()))
            .OrderBy(static group => group.Key, StringComparer.Ordinal)
            .Select(static group => group.Key + " " + group.Count()));
    }

    // Every frame has its diagram with a fresh drawing, and nothing is shared any more.
    private static void AssertSound(byte[] package, int frames)
    {
        var sink = new CollectingDiagnosticsSink();
        using Presentation presentation = PageRoundTrip.Load(package, new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        SmartArtFrame[] found = [.. presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<SmartArtFrame>()];

        Assert.HasCount(frames, found);
        Assert.IsTrue(found.All(static frame => frame.Diagram.DrawingState == SmartArtDrawingState.Fresh && frame.Diagram.Nodes.Count == 1));
        Assert.IsFalse(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString().StartsWith("PS18", StringComparison.Ordinal)));
    }
}
