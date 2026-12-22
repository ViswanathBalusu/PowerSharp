// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Objects.Vml;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-152")]
public sealed class VmlToDrawingMlTests
{
    // The frame of the diagram is at 1,000,000 by 2,000,000 with 4,000,000 by 2,000,000; a unit of this group is 1,000 EMU.
    private static (GroupShape Group, CollectingDiagnosticsSink Sink) Convert(string children)
    {
        var sink = new CollectingDiagnosticsSink();
        Presentation presentation = ObjectDecks.Load(
            LegacyDiagramMappingTests.Deck("<v:group id=\"_x0000_s1026\" editas=\"orgchart\" coordorigin=\"100,100\" coordsize=\"4000,2000\">" + children + "</v:group>"),
            sink);
        LegacyDiagramFrame frame = presentation.Slides[0].Shapes.Shapes.OfType<LegacyDiagramFrame>().Single();
        return (frame.ConvertToGroup(), sink);
    }

    private static string Bounds(Shape shape)
    {
        DeclaredTransform transform = shape.Transform!;
        return $"{transform.Offset!.Value.X.Emu},{transform.Offset.Value.Y.Emu},{transform.Extent!.Value.Width.Emu},{transform.Extent.Value.Height.Emu}";
    }

    [TestMethod]
    public void ShapesOfTheSubset_BecomePresetsWithTheirColorsAndText()
    {
        (GroupShape group, CollectingDiagnosticsSink sink) = Convert(
            "<o:diagram v:ext=\"edit\"/>"
            + "<v:shapetype id=\"kind\" o:spt=\"4\"/>"
            + "<v:rect style=\"left:100;top:100;width:1000;height:500\" fillcolor=\"#ff0000\" strokecolor=\"blue\" strokeweight=\"2pt\">"
            + "<v:textbox><div style=\"text-align:center\">The <b>Boss</b></div><div>Second</div></v:textbox></v:rect>"
            + "<v:roundrect style=\"left:100;top:700;width:10;height:10\" filled=\"f\" stroked=\"f\"/>"
            + "<v:oval style=\"left:200;top:700;width:10;height:10\"/>"
            + "<v:shape type=\"#kind\" style=\"left:300;top:700;width:10;height:10\"/>"
            + "<v:shape type=\"#_x0000_t12\" style=\"left:400;top:700;width:10;height:10\"/>"
            + "<v:line from=\"100,100\" to=\"1100,1100\"/>");

        Assert.IsFalse(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS1507"));
        Assert.AreEqual("1000000,2000000,1000000,500000", Bounds(group.Shapes[0]));
        CollectionAssert.AreEqual(
            new[] { PresetShape.Rectangle, PresetShape.RoundRectangle, PresetShape.Ellipse, PresetShape.Diamond, PresetShape.Star5 },
            group.Shapes.OfType<AutoShape>().Select(static shape => ((PresetGeometry)shape.CurrentGeometry).Preset).ToArray());
        var first = (AutoShape)group.Shapes[0];
        Assert.AreEqual(Fill.Solid(ColorSpec.FromHex("FF0000")), first.Format.Fill);
        Assert.AreEqual(Fill.Solid(ColorSpec.FromHex("0000FF")), first.Format.Line!.Fill);
        Assert.AreEqual(25_400, first.Format.Line.Width!.Value.Emu);
        Assert.AreEqual(Fill.None, ((AutoShape)group.Shapes[1]).Format.Fill);
        Assert.AreEqual("The Boss|Second", string.Join('|', first.TextBody!.Paragraphs.Select(static paragraph => string.Concat(paragraph.Runs.Select(static run => run.Text)))));
        Assert.IsTrue(first.TextBody.Paragraphs[0].Runs.Last().Properties.Bold);
        Assert.HasCount(1, group.Shapes.OfType<Connector>());
    }

    [TestMethod]
    public void NestedGroupsPathsAndPolylines_AreMapped()
    {
        (GroupShape group, CollectingDiagnosticsSink sink) = Convert(
            "<v:group style=\"left:1100;top:100;width:1000;height:1000\" coordorigin=\"0,0\" coordsize=\"10,10\">"
            + "<v:rect style=\"left:5;top:5;width:5;height:5\"/></v:group>"
            + "<v:shape style=\"left:100;top:100;width:100;height:100\" coordsize=\"21600,21600\" path=\"m,l21600,,10800,21600xe\"/>"
            + "<v:polyline points=\"100,100 200,300 300,100\"/>");

        Assert.IsFalse(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS1507"));
        var nested = (GroupShape)group.Shapes[0];
        Assert.AreEqual("2500000,2500000,500000,500000", Bounds(nested.Shapes[0]));
        var path = (CustomGeometry)((AutoShape)group.Shapes[1]).CurrentGeometry;
        Assert.AreEqual(4, path.Paths[0].Commands.Count);
        Assert.AreEqual("1000000,2000000,200000,200000", Bounds(group.Shapes[2]));
    }

    [TestMethod]
    public void OtherVml_IsLeftOutWithPS1507()
    {
        (GroupShape group, CollectingDiagnosticsSink sink) = Convert(
            "<v:image style=\"left:100;top:100;width:10;height:10\"/><v:shape style=\"left:100;top:100;width:10;height:10\" path=\"qx1,1e\"/><v:rect style=\"left:100;top:100;width:10;height:10\"/>");

        Assert.HasCount(1, group.Shapes);
        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS1507"));
    }

    [TestMethod]
    public void DeepNesting_IsNotRecognized()
    {
        string deep = string.Concat(Enumerable.Repeat("<v:group>", 40)) + string.Concat(Enumerable.Repeat("</v:group>", 40));

        Presentation presentation = ObjectDecks.Load(LegacyDiagramMappingTests.Deck("<v:group id=\"_x0000_s1026\" editas=\"venn\">" + deep + "</v:group>"));

        Assert.IsEmpty(presentation.Slides[0].Shapes.Shapes.OfType<LegacyDiagramFrame>());
    }
}
