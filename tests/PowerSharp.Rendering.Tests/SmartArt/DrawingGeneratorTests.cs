// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt;

/// <summary>The drawing that the layout service makes (T18.22.01).</summary>
[TestClass]
[Requirement("FR-SMA-200")]
[Requirement("FR-SMA-201")]
[Requirement("FR-SMA-203")]
[Requirement("SR-SMA-107")]
public sealed class DrawingGeneratorTests
{
    private const string A = SmartArtTestDeck.A;
    private const string Dsp = SmartArtTestDeck.Dsp;

    // The form of PowerPoint 16.0 build 20625 for the same diagram (docs/smartart/engine-notes.md); the line is that of the theme of a new presentation.
    private const string FirstShape = """
        <dsp:sp modelId="M" xmlns:dsp="http://schemas.microsoft.com/office/drawing/2008/diagram" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
          <dsp:nvSpPr><dsp:cNvPr id="0" name="" /><dsp:cNvSpPr /></dsp:nvSpPr>
          <dsp:spPr>
            <a:xfrm><a:off x="5358" y="1551583" /><a:ext cx="1601391" cy="960834" /></a:xfrm>
            <a:prstGeom prst="roundRect"><a:avLst><a:gd name="adj" fmla="val 10000" /></a:avLst></a:prstGeom>
            <a:solidFill><a:schemeClr val="accent1" /></a:solidFill>
            <a:ln w="15875" cap="flat" cmpd="sng" algn="ctr"><a:solidFill><a:schemeClr val="lt1" /></a:solidFill><a:prstDash val="solid" /><a:round /></a:ln>
            <a:effectLst />
          </dsp:spPr>
          <dsp:style>
            <a:lnRef idx="2"><a:scrgbClr r="0" g="0" b="0" /></a:lnRef>
            <a:fillRef idx="1"><a:scrgbClr r="0" g="0" b="0" /></a:fillRef>
            <a:effectRef idx="0"><a:scrgbClr r="0" g="0" b="0" /></a:effectRef>
            <a:fontRef idx="minor"><a:schemeClr val="lt1" /></a:fontRef>
          </dsp:style>
          <dsp:txBody>
            <a:bodyPr spcFirstLastPara="0" vert="horz" wrap="square" lIns="148590" tIns="148590" rIns="148590" bIns="148590" numCol="1" spcCol="1270" anchor="ctr" anchorCtr="0"><a:noAutofit /></a:bodyPr>
            <a:lstStyle />
            <a:p>
              <a:pPr marL="0" lvl="0" indent="0" algn="ctr" defTabSz="1733550"><a:lnSpc><a:spcPct val="90000" /></a:lnSpc><a:spcBef><a:spcPct val="0" /></a:spcBef><a:spcAft><a:spcPct val="35000" /></a:spcAft><a:buNone /></a:pPr>
              <a:r><a:rPr sz="3900" kern="1200" /><a:t>Alpha</a:t></a:r>
            </a:p>
          </dsp:txBody>
          <dsp:txXfrm><a:off x="33500" y="1579725" /><a:ext cx="1545107" cy="904550" /></dsp:txXfrm>
        </dsp:sp>
        """;

    [TestMethod]
    public void BasicProcess_HasTheFormOfPowerPoint()
    {
        using var deck = new SmartArtTestDeck();

        XElement drawing = deck.Save().Xml("ppt/diagrams/drawing1.xml");

        XElement[] shapes = [.. drawing.Descendants(Dsp + "sp")];
        Assert.AreSequenceEqual(
            ["roundRect:Alpha", "rightArrow:", "roundRect:Beta", "rightArrow:", "roundRect:Gamma"],
            shapes.Select(static shape => shape.Descendants(A + "prstGeom").Single().Attribute("prst")!.Value + ":" + string.Concat(shape.Descendants(A + "t").Select(static text => text.Value))).ToArray());
        shapes[0].SetAttributeValue("modelId", "M");
        Assert.AreEqual(Normalize(XElement.Parse(FirstShape)), Normalize(shapes[0]));

        // The arrow: the tint of the colors definition, no line, no text.
        Assert.AreEqual("60000", shapes[1].Element(Dsp + "spPr")!.Element(A + "solidFill")!.Descendants(A + "tint").Single().Attribute("val")!.Value);
        Assert.IsNotNull(shapes[1].Descendants(A + "ln").Single().Element(A + "noFill"));
        Assert.IsNull(shapes[1].Element(Dsp + "txBody"));
    }

    [TestMethod]
    public void Shapes_NameThePresentationPointsOfTheNodes()
    {
        using var deck = new SmartArtTestDeck();

        SmartArtDrawing drawing = deck.Draw();

        Assert.IsTrue(drawing.Shapes.All(shape => deck.Diagram.Data.FindPoint(shape.ModelId)?.Type == PointType.Presentation));
        Assert.AreSequenceEqual(deck.Diagram.Nodes.ToArray(), drawing.Shapes.Select(static shape => shape.Node).OfType<SmartArtNode>().ToArray());
    }

    [TestMethod]
    public void ThemeChange_RecolorsTheDrawing()
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.RefreshDrawing(deck.Service);
        Fill fill = deck.Diagram.Drawing!.Shapes[0].Properties.Fill!;

        deck.Presentation.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromSrgb(1, 2, 3);
        Fill now = deck.Draw().Shapes[0].Properties.Fill!;

        // The same scheme color, which the theme gives another value.
        Assert.AreEqual(new SolidFill(ColorSpec.FromScheme(SchemeColor.Accent1)), fill);
        Assert.AreEqual(fill, now);
        Assert.AreEqual(ColorSpec.FromSrgb(1, 2, 3), deck.Slide.GetEffectiveTheme().Colors.Accent1);
    }

    [TestMethod]
    public void Colors_AreSchemeColorsWithOffsets()
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.SetColorStyle(SmartArtColorStyle.GradientRangeAccent1);

        SmartArtDrawingShape[] shapes = [.. deck.Draw().Shapes.Where(static shape => shape.Text is not null)];

        // From the first color of the range to the last; the shapes between have offsets.
        ColorSpec[] colors = [.. shapes.Select(static shape => ((SolidFill)shape.Properties.Fill!).Color)];
        Assert.IsTrue(colors.All(static color => color is { Scheme: SchemeColor.Accent1 }), string.Join(' ', colors.AsEnumerable()));
        Assert.HasCount(3, colors.Distinct());
        Assert.IsTrue(colors[1].Transforms.Any(static transform => transform.Kind == ColorTransformKind.LuminanceOffset));
    }

    [TestMethod]
    public void FormattingOfTheUser_Wins()
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.Nodes[1].Format.Primary.Fill = new SolidFill(ColorSpec.FromSrgb(255, 0, 0));

        SmartArtDrawingShape[] shapes = [.. deck.Draw().Shapes.Where(static shape => shape.Text is not null)];

        Assert.AreEqual(new SolidFill(ColorSpec.FromSrgb(255, 0, 0)), shapes[1].Properties.Fill);
        Assert.AreEqual(new SolidFill(ColorSpec.FromScheme(SchemeColor.Accent1)), shapes[2].Properties.Fill);
    }

    [TestMethod]
    public void ContainerWithAShape_ShowsItsText()
    {
        using var diagram = new TestDiagram(
            """
            <layoutNode name="root"><alg type="lin"/><forEach axis="ch" ptType="node"><layoutNode name="box"><alg type="composite"/><shape type="rect"/><presOf axis="self"/>
            <constrLst><constr type="primFontSz" val="17"/></constrLst><layoutNode name="hidden"><alg type="sp"/><shape type="rect" hideGeom="1"/><presOf axis="self"/></layoutNode></layoutNode></forEach></layoutNode>
            """,
            TestDiagram.Nodes(1));

        SmartArtDrawing drawing = new Rendering.SmartArt.SmartArtLayoutService(diagram.Fonts).Layout(diagram.Frame, new SmartArtLayoutRequest(), CancellationToken.None).Drawing;

        // PowerPoint draws the text of a container with a size of its own; a hidden one of a shape without the text algorithm is not drawn.
        SmartArtDrawingShape box = drawing.Shapes.Single();
        Assert.AreEqual("A", box.Text!.GetPlainText());
        Assert.AreEqual(Length.FromPoints(17), box.Text.Paragraphs[0].Runs.Single().Properties.Size);
    }

    [TestMethod]
    public void FlippedShape_KeepsItsFlips()
    {
        using var deck = new SmartArtTestDeck();
        SmartArtPoint point = deck.Diagram.Data.FindPoint(deck.Draw().Shapes[0].ModelId)!;
        point.PropertySet!.CustomPlacement = new PointCustomPlacement { FlipHorizontal = true, Angle = 30 * 60_000 };

        DeclaredTransform transform = deck.Draw().Shapes[0].Transform!;

        Assert.AreEqual((true, null, 30d), (transform.FlipHorizontal, transform.FlipVertical, transform.Rotation!.Value.Degrees));
    }

    private static string Normalize(XElement element)
    {
        var copy = new XElement(element);
        copy.DescendantsAndSelf().Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        copy.DescendantNodes().OfType<XText>().Where(static text => string.IsNullOrWhiteSpace(text.Value)).Remove();
        return copy.ToString();
    }
}
