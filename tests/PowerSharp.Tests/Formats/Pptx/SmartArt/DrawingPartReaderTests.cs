// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SMA-100")]
[Requirement("SR-SMA-101")]
[Requirement("SR-SMA-103")]
[Requirement("SR-SMA-104")]
[Requirement("SR-SMA-105")]
[Requirement("SR-SMA-106")]
public sealed class DrawingPartReaderTests
{
    [TestMethod]
    public void Shape_HasAllItsParts()
    {
        SmartArtDrawing drawing = Load(
            "<dsp:sp modelId=\"{11111111-0000-0000-0000-000000000000}\" x:more=\"1\"><dsp:nvSpPr><dsp:cNvPr id=\"3\" name=\"R&amp;D\"/><dsp:cNvSpPr/></dsp:nvSpPr>"
            + "<dsp:spPr>" + Xfrm(10, 20, 30, 40) + "<a:prstGeom prst=\"roundRect\"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></dsp:spPr>"
            + "<dsp:style><a:lnRef idx=\"2\"/><a:fillRef idx=\"1\"/><a:effectRef idx=\"0\"/><a:fontRef idx=\"minor\"/></dsp:style>"
            + "<dsp:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>Alpha</a:t></a:r></a:p></dsp:txBody>"
            + "<dsp:txXfrm rot=\"5400000\"><a:off x=\"11\" y=\"21\"/><a:ext cx=\"28\" cy=\"38\"/></dsp:txXfrm><dsp:extLst><a:ext uri=\"urn:x\"><x:e/></a:ext></dsp:extLst></dsp:sp>"
            + "<x:between/><dsp:sp modelId=\"2\"/>");

        SmartArtDrawingShape shape = drawing.Shapes[0];
        Assert.AreEqual(("{11111111-0000-0000-0000-000000000000}", "R&D"), (shape.ModelId, shape.Name));
        Assert.AreEqual("10,20,30,40,", Describe(shape.Transform));
        Assert.AreEqual("11,21,28,38,90", Describe(shape.TextTransform));
        Assert.IsInstanceOfType<PresetGeometry>(shape.Geometry);
        Assert.IsInstanceOfType<SolidFill>(shape.Properties.Fill);
        Assert.AreEqual(2, shape.Style!.Line.Index);
        Assert.AreEqual("Alpha", shape.Text!.GetPlainText());
        Assert.HasCount(2, shape.Preserved);
        Assert.HasCount(2, drawing.Shapes);
        Assert.AreEqual(string.Empty, drawing.Shapes[1].Name);
        Assert.AreEqual("nvGrpSpPr grpSpPr", string.Join(' ', drawing.GroupProperties!.Select(static payload => payload.LocalName)));
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), drawing.Preserved.Single().Anchor);
    }

    [TestMethod]
    public void NestedGroups_AreFlattened_InTheCoordinatesOfTheFrame_AndKept()
    {
        // The outer group doubles its child space and moves it to (100, 200); the inner one halves it again and adds (10, 0) in the space of the outer one.
        SmartArtDrawing drawing = Load(
            Shape("a", Xfrm(1, 1, 1, 1))
            + "<dsp:grpSp><dsp:nvGrpSpPr/><dsp:grpSpPr>" + Group(100, 200, 200, 200, 0, 0, 100, 100) + "</dsp:grpSpPr>"
            + Shape("b", Xfrm(10, 20, 30, 40), "<dsp:txXfrm><a:off x=\"12\" y=\"22\"/><a:ext cx=\"26\" cy=\"36\"/></dsp:txXfrm>")
            + "<dsp:grpSp><dsp:grpSpPr>" + Group(10, 0, 50, 50, 0, 0, 100, 100) + "</dsp:grpSpPr>" + Shape("c", Xfrm(20, 40, 60, 20)) + "</dsp:grpSp></dsp:grpSp>"
            + Shape("d", string.Empty));

        Assert.AreEqual("a b c d", string.Join(' ', drawing.Shapes.Select(static shape => shape.ModelId)));
        Assert.AreEqual("120,240,60,80,", Describe(drawing.Shapes[1].Transform));
        Assert.AreEqual("124,244,52,72,", Describe(drawing.Shapes[1].TextTransform));
        Assert.AreEqual("140,240,60,20,", Describe(drawing.Shapes[2].Transform));
        Assert.IsNull(drawing.Shapes[3].Transform);
        PreservedPayload group = drawing.Preserved.Single();
        Assert.AreEqual(("grpSp", PreservedAnchor.BeforeChild(1)), (group.LocalName, group.Anchor));
        Assert.Contains("modelId=\"c\"", group.Text!);
    }

    [TestMethod]
    [DataRow("rot=\"5400000\"", "", "75,15,10,20,90")]
    [DataRow("flipH=\"1\"", "", "70,10,10,20,,H")]
    [DataRow("flipH=\"1\"", "rot=\"5400000\"", "70,10,10,20,270,H")]
    public void TurnedAndMirroredGroups_TurnTheirShapes(string group, string shape, string expected)
    {
        // The group is 100 wide and 100 high at (0, 0) with a child space of the same size. The shape is centered at (25, 20), which a quarter turn about (50, 50) takes to (80, 25) and a mirror to (75, 20).
        SmartArtDrawing drawing = Load(
            "<dsp:grpSp><dsp:grpSpPr>" + Group(0, 0, 100, 100, 0, 0, 100, 100).Replace("<a:xfrm", "<a:xfrm " + group, System.StringComparison.Ordinal) + "</dsp:grpSpPr>"
            + Shape("a", Xfrm(20, 10, 10, 20).Replace("<a:xfrm", "<a:xfrm " + shape, System.StringComparison.Ordinal)) + "</dsp:grpSp>");

        Assert.AreEqual(expected, Describe(drawing.Shapes[0].Transform));
    }

    [TestMethod]
    public void ImageFill_ResolvesThroughTheDrawingPart()
    {
        var deck = new SmartArtDeck
        {
            Shapes = Shape("1", "<a:blipFill><a:blip r:embed=\"rId1\"/><a:stretch/></a:blipFill>"),
            Relate = static (_, drawing) => drawing.AddRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/image", "../media/image1.png", id: "rId1"),
        };
        SmartArtDiagram diagram = deck.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            var fill = (PictureFill)diagram.Drawing!.Shapes[0].Properties.Fill!;
            Assert.AreEqual("/ppt/media/image1.png", fill.Blip.Image!.Value.PartName);
        }
    }

    private static string Shape(string id, string properties, string more = "")
    {
        return "<dsp:sp modelId=\"" + id + "\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr>" + properties + "</dsp:spPr>" + more + "</dsp:sp>";
    }

    private static string Xfrm(int x, int y, int width, int height)
    {
        return "<a:xfrm><a:off x=\"" + x + "\" y=\"" + y + "\"/><a:ext cx=\"" + width + "\" cy=\"" + height + "\"/></a:xfrm>";
    }

    private static string Group(int x, int y, int width, int height, int childX, int childY, int childWidth, int childHeight)
    {
        return Xfrm(x, y, width, height).Replace("</a:xfrm>", "<a:chOff x=\"" + childX + "\" y=\"" + childY + "\"/><a:chExt cx=\"" + childWidth + "\" cy=\"" + childHeight + "\"/></a:xfrm>", System.StringComparison.Ordinal);
    }

    private static string Describe(PowerSharp.Shapes.DeclaredTransform? transform)
    {
        Point2D offset = transform!.Offset!.Value;
        Size2D extent = transform.Extent!.Value;
        return System.FormattableString.Invariant($"{offset.X.Emu},{offset.Y.Emu},{extent.Width.Emu},{extent.Height.Emu},{transform.Rotation?.Degrees}")
            + (transform.FlipHorizontal == true ? ",H" : string.Empty) + (transform.FlipVertical == true ? ",V" : string.Empty);
    }

    private static SmartArtDrawing Load(string shapes)
    {
        SmartArtDiagram diagram = new SmartArtDeck { Shapes = shapes }.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            return diagram.Drawing!;
        }
    }
}
