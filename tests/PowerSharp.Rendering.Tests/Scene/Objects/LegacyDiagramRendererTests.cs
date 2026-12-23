// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Commands;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Rendering.Tests.Scene.Objects;

/// <summary>Legacy diagrams as their converted group (T15.15.07, RR-MED-006, FR-MED-154).</summary>
[TestClass]
public sealed class LegacyDiagramRendererTests
{
    private const string Diagram =
        "<v:group id=\"_x0000_s1026\" editas=\"orgchart\" coordsize=\"4000,2000\"><v:rect style=\"left:0;top:0;width:4000;height:2000\"><v:textbox><div>Text</div></v:textbox></v:rect></v:group>";

    [TestMethod]
    public void Diagram_DrawsItsShapesAndText_AndLeavesThePresentation()
    {
        using Presentation presentation = ObjectDecks.Load(Deck(Diagram));
        long version = presentation.Version;
        int count = presentation.Slides[0].Shapes.Shapes.Count;

        using var session = RenderSession.Create(presentation);
        ScenePage page = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);

        Assert.Contains("Text", TestSceneEnvironment.Text(page));
        Assert.IsGreaterThan(0, ObjectTestScene.Count(page, Opcode.FillPath) + ObjectTestScene.Count(page, Opcode.StrokePath));
        Assert.AreEqual((version, count), (presentation.Version, presentation.Slides[0].Shapes.Shapes.Count));
    }

    [TestMethod]
    public void NothingToConvert_DrawsNothingAndReports()
    {
        var sink = new PowerSharp.Testing.Diagnostics.RecordingDiagnosticsSink();
        using Presentation presentation = ObjectDecks.Load(Deck("<v:group id=\"_x0000_s1026\" editas=\"venn\"/>"));

        using var session = RenderSession.Create(presentation, new RenderOptions { Diagnostics = sink });
        _ = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);

        sink.AssertCount("PS1507", 1);
    }

    private static byte[] Deck(string diagram)
    {
        const string Frame =
            "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"5\" name=\"Chart of the team\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"1000000\" y=\"2000000\"/><a:ext cx=\"4000000\" cy=\"2000000\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/compatibility\">"
            + "<com:legacyDrawing xmlns:com=\"http://schemas.openxmlformats.org/drawingml/2006/compatibility\" spid=\"_x0000_s1026\"/></a:graphicData></a:graphic></p:graphicFrame>";
        string drawing = "<xml xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:o=\"urn:schemas-microsoft-com:office:office\">" + diagram + "</xml>";
        return ObjectDecks.WithShapes(
            ObjectDecks.Plain(out _, out _),
            Frame,
            ObjectDecks.Relationship("rIdVml", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/vmlDrawing", "../drawings/vmlDrawing1.vml"),
            ("ppt/drawings/vmlDrawing1.vml", "application/vnd.openxmlformats-officedocument.vmlDrawing", System.Text.Encoding.UTF8.GetBytes(drawing)));
    }
}
