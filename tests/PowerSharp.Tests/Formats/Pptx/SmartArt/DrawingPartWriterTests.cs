// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Primitives;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-SMA-100")]
[Requirement("SR-SMA-101")]
[Requirement("SR-SMA-105")]
[Requirement("SR-SMA-107")]
[Requirement("FR-SMA-206")]
public sealed class DrawingPartWriterTests
{
    private const string Namespaces = " xmlns:dsp=\"" + SmartArtDeck.Dsp + "\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:x=\"urn:test:x\"";
    private const string Header = "<dsp:nvGrpSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvGrpSpPr/></dsp:nvGrpSpPr><dsp:grpSpPr/>";
    private const string Text = "<dsp:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>Alpha</a:t></a:r></a:p></dsp:txBody>";
    private const string Group = "<dsp:grpSp><dsp:nvGrpSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvGrpSpPr/></dsp:nvGrpSpPr><dsp:grpSpPr><a:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"200\" cy=\"200\"/><a:chOff x=\"0\" y=\"0\"/>"
        + "<a:chExt cx=\"100\" cy=\"100\"/></a:xfrm></dsp:grpSpPr>";

    [TestMethod]
    public void GeneratedDrawing_HasTheFormOfPowerPoint()
    {
        var text = new TextBody();
        text.SetText("Alpha");
        var transform = new DeclaredTransform(new Point2D(new Length(1), new Length(2)), new Size2D(new Length(3), new Length(4)), null, null, null);
        var properties = new SmartArtShapeProperties { Transform = transform };
        properties.Format.Fill = Fill.None;
        var drawing = new SmartArtDrawing(
        [
            new SmartArtDrawingShape("{A}", string.Empty, properties, new ShapeStyleReference(), text, transform),
            new SmartArtDrawingShape("{B}", string.Empty),
        ]);

        XElement written = Write(drawing);

        XNamespace dsp = SmartArtDeck.Dsp;
        Assert.AreEqual(dsp + "drawing", written.Name);
        XElement tree = written.Elements().Single();
        Assert.AreEqual("nvGrpSpPr grpSpPr sp sp", Names(tree));
        Assert.AreEqual("<nvGrpSpPr><cNvPr id=\"0\" name=\"\" /><cNvGrpSpPr /></nvGrpSpPr>", Plain(tree.Elements().First()));
        Assert.AreEqual("<grpSpPr />", Plain(tree.Elements().ElementAt(1)));
        XElement shape = tree.Elements(dsp + "sp").First();
        Assert.AreEqual("{A}", shape.Attribute("modelId")!.Value);
        Assert.AreEqual("nvSpPr spPr style txBody txXfrm", Names(shape));
        Assert.AreEqual("<nvSpPr><cNvPr id=\"0\" name=\"\" /><cNvSpPr /></nvSpPr>", Plain(shape.Elements().First()));
        Assert.AreEqual("<spPr><xfrm><off x=\"1\" y=\"2\" /><ext cx=\"3\" cy=\"4\" /></xfrm><noFill /></spPr>", Plain(shape.Element(dsp + "spPr")!));
        Assert.AreEqual("<txXfrm><off x=\"1\" y=\"2\" /><ext cx=\"3\" cy=\"4\" /></txXfrm>", Plain(shape.Element(dsp + "txXfrm")!));
        Assert.AreEqual("nvSpPr spPr", Names(tree.Elements(dsp + "sp").Last()));
    }

    [TestMethod]
    [DataRow("<dsp:sp modelId=\"1\" x:more=\"1\"><dsp:nvSpPr><dsp:cNvPr id=\"3\" name=\"R&amp;D\" descr=\"d\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr bwMode=\"gray\"><a:xfrm rot=\"60000\"><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm><a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 10000\"/></a:avLst></a:prstGeom><a:solidFill><a:schemeClr val=\"accent1\"><a:hueOff val=\"0\"/></a:schemeClr></a:solidFill></dsp:spPr><dsp:style><a:lnRef idx=\"2\"><a:scrgbClr r=\"0\" g=\"0\" b=\"0\"/></a:lnRef><a:fillRef idx=\"1\"/><a:effectRef idx=\"0\"/><a:fontRef idx=\"minor\"/></dsp:style>" + Text + "<dsp:txXfrm rot=\"5400000\" x:kept=\"1\"><a:off x=\"11\" y=\"21\"/><a:ext cx=\"28\" cy=\"38\"/></dsp:txXfrm><x:last/><dsp:extLst><a:ext uri=\"urn:x\"><x:e/></a:ext></dsp:extLst></dsp:sp>")]
    [DataRow("<x:first/><dsp:sp modelId=\"1\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr/></dsp:sp>" + Group + "<dsp:sp modelId=\"2\"><dsp:nvSpPr/><dsp:spPr/></dsp:sp><dsp:sp modelId=\"3\"><dsp:nvSpPr/><dsp:spPr/></dsp:sp></dsp:grpSp><x:between/><dsp:sp modelId=\"4\"><dsp:nvSpPr/><dsp:spPr/></dsp:sp>" + Group + "</dsp:grpSp><dsp:extLst><a:ext uri=\"urn:x\"><x:e/></a:ext></dsp:extLst>")]
    public void DrawingThatWasRead_IsWrittenAsItWas(string shapes)
    {
        string part = "<dsp:drawing" + Namespaces + " x:root=\"1\"><dsp:spTree>" + Header + shapes + "</dsp:spTree><x:after/></dsp:drawing>";
        SmartArtDiagram diagram = new SmartArtDeck { DrawingXml = part }.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            SmartArtDrawing drawing = diagram.Drawing!;
            Assert.AreEqual(DataModelWriterTests.Normalize(XElement.Parse(part)), DataModelWriterTests.Normalize(Write(drawing, DrawingPartWriter.GetShapeHashes(drawing, ResourceLimits.Server))));
        }
    }

    [TestMethod]
    public void EditedShapeOfAGroup_StandsAlone_WhereTheModelHasIt()
    {
        const string InGroup = "<a:xfrm><a:off x=\"10\" y=\"20\"/><a:ext cx=\"30\" cy=\"40\"/></a:xfrm>";
        string shapes = Group + "<dsp:sp modelId=\"1\"><dsp:nvSpPr/><dsp:spPr>" + InGroup + "</dsp:spPr>" + Text + "</dsp:sp></dsp:grpSp>" + Group + "<dsp:sp modelId=\"2\"><dsp:nvSpPr/><dsp:spPr>" + InGroup + "</dsp:spPr></dsp:sp></dsp:grpSp>";
        SmartArtDiagram diagram = new SmartArtDeck { Shapes = shapes }.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            SmartArtDrawing drawing = diagram.Drawing!;
            ImmutableArray<UInt128> read = DrawingPartWriter.GetShapeHashes(drawing, ResourceLimits.Server);
            drawing.Shapes[0].Text!.SetText("Beta");

            XElement tree = Write(drawing, read).Elements().Single();

            Assert.AreEqual("nvGrpSpPr grpSpPr sp grpSp", Names(tree));
            XElement shape = tree.Elements().ElementAt(2);
            Assert.AreEqual("Beta", shape.Value);

            // The group doubles its child space and moves it to (100, 200).
            Assert.AreEqual("<xfrm><off x=\"120\" y=\"240\" /><ext cx=\"60\" cy=\"80\" /></xfrm>", Plain(shape.Descendants().Single(static element => element.Name.LocalName == "xfrm")));
        }
    }

    [TestMethod]
    public void ShapeHashes_TellTheShapeThatWasEdited()
    {
        const string Shape = "<dsp:sp modelId=\"1\"><dsp:nvSpPr/><dsp:spPr/>" + Text + "</dsp:sp>";
        SmartArtDiagram diagram = new SmartArtDeck { Shapes = Shape + Shape }.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            SmartArtDrawing drawing = diagram.Drawing!;
            ImmutableArray<UInt128> read = DrawingPartWriter.GetShapeHashes(drawing, ResourceLimits.Server);
            Assert.AreEqual(read[0], read[1]);
            Assert.IsTrue(read.SequenceEqual(DrawingPartWriter.GetShapeHashes(drawing.Copy(), ResourceLimits.Server)));

            drawing.Shapes[1].Text!.SetText("Beta");

            ImmutableArray<UInt128> edited = DrawingPartWriter.GetShapeHashes(drawing, ResourceLimits.Server);
            Assert.AreEqual(read[0], edited[0]);
            Assert.AreNotEqual(read[1], edited[1]);
        }
    }

    internal static XElement Write(SmartArtDrawing drawing, ImmutableArray<UInt128>? read = null)
    {
        using var output = new MemoryStream();
        using (var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null)))
        using (var writer = new PptxXmlWriter(output, scope, "/ppt/diagrams/drawing1.xml"))
        {
            DrawingPartWriter.Write(writer, drawing, read ?? [], CanonicalNodeWriter.ImageHost.Instance, TextBodyWriter.CanonicalHyperlinkHost.Instance);
            writer.Complete();
        }

        output.Position = 0;
        return XElement.Load(output);
    }

    private static string Names(XElement element)
    {
        return string.Join(' ', element.Elements().Select(static child => child.Name.LocalName));
    }

    // The element without namespaces.
    private static string Plain(XElement element)
    {
        return Strip(element).ToString(System.Xml.Linq.SaveOptions.DisableFormatting);

        static XElement Strip(XElement element)
        {
            return new XElement(element.Name.LocalName, element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration), element.Elements().Select(Strip));
        }
    }
}
