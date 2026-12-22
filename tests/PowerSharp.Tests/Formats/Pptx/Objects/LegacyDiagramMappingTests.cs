// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Objects;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Objects;

/// <summary>Legacy diagrams. PowerPoint 16.0 cannot make one, so the markup is written by hand after ECMA-376 Part 4.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-150")]
[Requirement("FR-MED-151")]
[Requirement("SR-MED-050")]
[Requirement("IR-MED-002")]
public sealed class LegacyDiagramMappingTests
{
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Vml = "ppt/drawings/vmlDrawing1.vml";

    internal static byte[] Deck(string diagram, byte[]? package = null)
    {
        const string Frame =
            "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"5\" name=\"Chart of the team\" descr=\"Who\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"1000000\" y=\"2000000\"/><a:ext cx=\"4000000\" cy=\"2000000\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/compatibility\">"
            + "<com:legacyDrawing xmlns:com=\"http://schemas.openxmlformats.org/drawingml/2006/compatibility\" spid=\"_x0000_s1026\"/></a:graphicData></a:graphic></p:graphicFrame>";
        const string Before = "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"Before\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
        const string After = "<p:sp><p:nvSpPr><p:cNvPr id=\"6\" name=\"After\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
        string drawing = "<xml xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:o=\"urn:schemas-microsoft-com:office:office\">" + diagram + "</xml>";
        return ObjectDecks.WithShapes(
            package ?? ObjectDecks.Plain(out _, out _),
            Before + Frame + After,
            ObjectDecks.Relationship("rIdVml", Office + "vmlDrawing", "../drawings/vmlDrawing1.vml"),
            (Vml, "application/vnd.openxmlformats-officedocument.vmlDrawing", Encoding.UTF8.GetBytes(drawing)));
    }

    [TestMethod]
    [DataRow("orgchart", LegacyDiagramKind.OrganizationChart)]
    [DataRow("cycle", LegacyDiagramKind.Cycle)]
    [DataRow("radial", LegacyDiagramKind.Radial)]
    [DataRow("stacked", LegacyDiagramKind.Pyramid)]
    [DataRow("venn", LegacyDiagramKind.Venn)]
    [DataRow("bullseye", LegacyDiagramKind.Target)]
    public void EditAs_GivesTheKind(string editAs, LegacyDiagramKind kind)
    {
        byte[] deck = Deck($"<v:group id=\"_x0000_s1026\" editas=\"{editAs}\"/>");

        LegacyDiagramFrame frame = ObjectDecks.Load(deck).Slides[0].Shapes.Shapes.OfType<LegacyDiagramFrame>().Single();

        Assert.AreEqual((kind, ShapeKind.LegacyDiagram, "Chart of the team"), (frame.DiagramKind, frame.Kind, frame.Name));
    }

    [TestMethod]
    public void CanvasAndUnrelatedShapes_StayUnknownFrames()
    {
        foreach (string drawing in new[] { "<v:group id=\"_x0000_s1026\" editas=\"canvas\"/>", "<v:rect id=\"_x0000_s1026\"/>", "<v:group id=\"other\" editas=\"venn\"/>", "<v:group id=\"_x0000_s1026\">" })
        {
            Presentation presentation = ObjectDecks.Load(Deck(drawing));

            Assert.IsEmpty(presentation.Slides[0].Shapes.Shapes.OfType<LegacyDiagramFrame>(), drawing);
            Assert.HasCount(1, presentation.Slides[0].Shapes.Shapes.OfType<UnknownGraphicFrame>(), drawing);
        }
    }

    [TestMethod]
    public void SaveWithAnotherEdit_KeepsTheFrameAndTheVmlPart()
    {
        byte[] deck = Deck("<v:group id=\"_x0000_s1026\" editas=\"venn\"><v:oval style=\"left:0;top:0;width:10;height:10\"/></v:group>");
        Presentation presentation = ObjectDecks.Load(deck);
        presentation.Slides[0].Shapes.Shapes[0].Name = "Renamed";

        byte[] saved = ObjectDecks.Save(presentation);

        var frame = XName.Get("graphicFrame", "http://schemas.openxmlformats.org/presentationml/2006/main");
        Assert.AreEqual(ObjectDecks.Canonical(deck, ObjectDecks.Slide1, frame), ObjectDecks.Canonical(saved, ObjectDecks.Slide1, frame));
        CollectionAssert.AreEqual(ObjectDecks.Part(deck, Vml), ObjectDecks.Part(saved, Vml));
    }
}
