// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

/// <summary>What stays of a diagram whose frame was removed.</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-SMA-244")]
public sealed class PartCleanupTests
{
    private const string Type = "application/vnd.openxmlformats-officedocument.drawingml.";
    private const string Image = RepairDeck.R + "/image";
    private const string Picture = "<dsp:sp modelId=\"5\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr><a:blipFill><a:blip r:embed=\"rId1\"/><a:stretch/></a:blipFill></dsp:spPr></dsp:sp>";
    private const string OwnPicture = "<dsp:sp modelId=\"6\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr><a:blipFill><a:blip r:embed=\"rId2\"/><a:stretch/></a:blipFill></dsp:spPr></dsp:sp>";

    [TestMethod]
    [DataRow(0, "colors2 data2 drawing2 layout2 quickStyle2", false)]
    [DataRow(1, "colors1 data1 drawing1 layout1 quickStyle1", true)]
    public void RemovedFrame_TakesItsPartsAndItsOwnImage_AndLeavesTheSharedOne(int removed, string left, bool hasOwnImage)
    {
        using Presentation presentation = TwoDiagrams().Load();
        SmartArtFrame[] frames = [.. presentation.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>()];
        Assert.HasCount(2, frames);
        _ = presentation.Slides[0].Shapes.Shapes.Remove(frames[removed]);

        var saved = SavedDeck.Save(presentation);

        Assert.AreEqual((string.Empty, left), (saved.Codes, saved.Diagrams));
        Assert.IsTrue(saved.Has("ppt/media/image1.png"));
        Assert.AreEqual(hasOwnImage, saved.Has("ppt/media/image2.png"));
        Assert.AreEqual(5, saved.Relationships("ppt/slides/slide1.xml").Values.Count(static relationship => relationship.Target.Contains("/diagrams/", System.StringComparison.Ordinal)));
    }

    [TestMethod]
    public void WithoutFrames_NoPartIsLeft()
    {
        using Presentation presentation = TwoDiagrams().Load();
        foreach (SmartArtFrame frame in presentation.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().ToArray())
        {
            _ = presentation.Slides[0].Shapes.Shapes.Remove(frame);
        }

        var saved = SavedDeck.Save(presentation);

        Assert.AreEqual((string.Empty, string.Empty), (saved.Codes, saved.Diagrams));
        Assert.IsFalse(saved.Has("ppt/media/image1.png") || saved.Has("ppt/media/image2.png"));
    }

    // Both drawings show the first image; that of the first diagram shows the second one as well.
    private static SmartArtDeck TwoDiagrams()
    {
        return new SmartArtDeck
        {
            Shapes = Picture + OwnPicture,
            MoreShapes = SmartArtDeck.Frame("r:dm=\"rId41\" r:lo=\"rId42\" r:qs=\"rId43\" r:cs=\"rId44\"", 8),
            Relate = static (_, drawing) =>
            {
                _ = drawing.AddRelationship(Image, "../media/image1.png", id: "rId1");
                _ = drawing.AddRelationship(Image, "../media/image2.png", id: "rId2");
            },
            MoreParts = static (builder, page) =>
            {
                const string Root = " xmlns:dgm=\"" + SmartArtDeck.Dgm + "\" xmlns:dsp=\"" + SmartArtDeck.Dsp + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\"";
                _ = builder.AddPart(
                    "/ppt/diagrams/data2.xml",
                    Type + "diagramData+xml",
                    "<dgm:dataModel" + Root + "><dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/></dgm:ptLst>" + SmartArtDeck.Link.Replace("rId35", "rId45", System.StringComparison.Ordinal) + "</dgm:dataModel>");
                _ = builder.AddPart("/ppt/diagrams/layout2.xml", Type + "diagramLayout+xml", "<dgm:layoutDef" + Root + "/>");
                _ = builder.AddPart("/ppt/diagrams/quickStyle2.xml", Type + "diagramStyle+xml", "<dgm:styleDef" + Root + "/>");
                _ = builder.AddPart("/ppt/diagrams/colors2.xml", Type + "diagramColors+xml", "<dgm:colorsDef" + Root + "/>");
                var drawing = new OpcPart(
                    "/ppt/diagrams/drawing2.xml",
                    "application/vnd.ms-office.drawingml.diagramDrawing+xml",
                    "<dsp:drawing" + Root + "><dsp:spTree><dsp:nvGrpSpPr/><dsp:grpSpPr/>" + Picture + "</dsp:spTree></dsp:drawing>");
                _ = drawing.AddRelationship(Image, "../media/image1.png", id: "rId1");
                _ = builder.AddPart(drawing);
                _ = builder.AddPart("/ppt/media/image2.png", "image/png", SmartArtDeck.Png(2));
                _ = page.AddRelationship(RepairDeck.R + "/diagramData", "../diagrams/data2.xml", id: "rId41");
                _ = page.AddRelationship(RepairDeck.R + "/diagramLayout", "../diagrams/layout2.xml", id: "rId42");
                _ = page.AddRelationship(RepairDeck.R + "/diagramQuickStyle", "../diagrams/quickStyle2.xml", id: "rId43");
                _ = page.AddRelationship(RepairDeck.R + "/diagramColors", "../diagrams/colors2.xml", id: "rId44");
                _ = page.AddRelationship(SmartArtDeck.DrawingRelationship, "../diagrams/drawing2.xml", id: "rId45");
            },
        };
    }
}
