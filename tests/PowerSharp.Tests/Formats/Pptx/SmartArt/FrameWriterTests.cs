// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

/// <summary>Diagrams that no file has: the parts, their names and content types, the relationships and <c>dgm:relIds</c>.</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-SMA-003")]
[Requirement("SR-SMA-004")]
[Requirement("SR-SMA-120")]
[Requirement("SR-SMA-121")]
[Requirement("SR-SMA-124")]
public sealed class FrameWriterTests
{
    private const string Type = "application/vnd.openxmlformats-officedocument.drawingml.";
    private static readonly XNamespace s_dgm = SmartArtDeck.Dgm;
    private static readonly XNamespace s_r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    [TestMethod]
    public void TwoDiagramsOnOneSlide_HaveOneNumberEach()
    {
        using var presentation = Presentation.Create();
        ShapeCollection shapes = presentation.Slides.Add(presentation.Masters[0].Layouts[6]).Shapes.Shapes;
        AddFrame(shapes, "First", withDrawing: true);
        AddFrame(shapes, "Second", withDrawing: true);

        var saved = SavedDeck.Save(presentation);

        Assert.AreEqual(string.Empty, saved.Codes);
        Assert.AreEqual("colors1 colors2 data1 data2 drawing1 drawing2 layout1 layout2 quickStyle1 quickStyle2", saved.Diagrams);
        XElement[] ids = [.. saved.Xml("ppt/slides/slide1.xml").Descendants(s_dgm + "relIds")];
        Assert.HasCount(2, ids);
        for (int i = 0; i < ids.Length; i++)
        {
            string number = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.AreEqual(SmartArtDeck.Dgm, ids[i].Parent!.Attribute("uri")!.Value);
            Assert.AreEqual("dm lo qs cs", string.Join(' ', ids[i].Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).Select(static attribute => attribute.Name.LocalName)));
            foreach ((string attribute, string kind, string part, string content) in new[]
            {
                ("dm", "diagramData", "data", "diagramData+xml"),
                ("lo", "diagramLayout", "layout", "diagramLayout+xml"),
                ("qs", "diagramQuickStyle", "quickStyle", "diagramStyle+xml"),
                ("cs", "diagramColors", "colors", "diagramColors+xml"),
            })
            {
                Assert.AreEqual((kind, "../diagrams/" + part + number + ".xml"), saved.Relationships("ppt/slides/slide1.xml")[ids[i].Attribute(s_r + attribute)!.Value]);
                Assert.AreEqual(Type + content, saved.Override("ppt/diagrams/" + part + number + ".xml"));
            }

            Assert.AreEqual("application/vnd.ms-office.drawingml.diagramDrawing+xml", saved.Override("ppt/diagrams/drawing" + number + ".xml"));
            string link = saved.Xml("ppt/diagrams/data" + number + ".xml").Descendants().Single(static element => element.Name.LocalName == "dataModelExt").Attribute("relId")!.Value;
            Assert.AreEqual(("diagramDrawing", "../diagrams/drawing" + number + ".xml"), saved.Relationships("ppt/slides/slide1.xml")[link]);
        }

        Assert.IsTrue(saved.Package.AsSpan().SequenceEqual(SavedDeck.Save(presentation).Package));
        using Presentation again = PageRoundTrip.Load(saved.Package);
        SmartArtFrame[] frames = [.. again.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>()];
        Assert.AreEqual("First Second", string.Join(' ', frames.Select(static frame => frame.Diagram.Nodes[0].Text.GetPlainText())));
        Assert.AreEqual("urn:test:layout", frames[0].Diagram.Definitions!.Layout!.UniqueId);
        Assert.AreEqual("urn:test:style", frames[0].Diagram.Definitions!.QuickStyle!.UniqueId);
        Assert.AreEqual("urn:test:colors", frames[0].Diagram.Definitions!.Colors!.UniqueId);
        Assert.AreEqual(SmartArtDrawingState.Fresh, frames[1].Diagram.DrawingState);
    }

    [TestMethod]
    public void NumberThatOneOfTheFamiliesUses_IsSkipped()
    {
        var deck = new SmartArtDeck();
        using Presentation presentation = deck.Load();
        AddFrame(presentation.Slides[0].Shapes.Shapes, "New", withDrawing: false);

        var saved = SavedDeck.Save(presentation);

        Assert.AreEqual("PS1806", saved.Codes);
        Assert.AreEqual("colors1 colors2 data1 data2 drawing1 layout1 layout2 quickStyle1 quickStyle2", saved.Diagrams);
        Assert.IsEmpty(saved.Xml("ppt/diagrams/data2.xml").Descendants().Where(static element => element.Name.LocalName == "dataModelExt"));
        Assert.AreEqual(string.Empty, new SavedDeck(deck.Build()).Changed(saved).Replace("colors2 data2 layout2 quickStyle2", string.Empty, System.StringComparison.Ordinal));
    }

    [TestMethod]
    public void DiagramsOnALayoutAndAMaster_AreWrittenAndRead()
    {
        using var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];
        SlideLayout layout = master.Layouts[0];
        AddFrame(master.Shapes.Shapes, "Master", withDrawing: true);
        AddFrame(layout.Shapes.Shapes, "Layout", withDrawing: false);

        var saved = SavedDeck.Save(presentation);

        Assert.AreEqual("PS1806", saved.Codes);
        using Presentation again = PageRoundTrip.Load(saved.Package);
        Assert.AreEqual("Master", again.Masters[0].Shapes.Shapes.OfType<SmartArtFrame>().Single().Diagram.Nodes[0].Text.GetPlainText());
        Assert.AreEqual("Layout", again.Masters[0].Layouts[0].Shapes.Shapes.OfType<SmartArtFrame>().Single().Diagram.Nodes[0].Text.GetPlainText());
    }

    private static void AddFrame(ShapeCollection shapes, string text, bool withDrawing)
    {
        var frame = new SmartArtFrame();
        shapes.AttachLast(frame);
        SmartArtDiagram diagram = frame.Diagram;
        diagram.Data.PointList.Items.AttachLast(new SmartArtPoint("0", PointType.Document));
        diagram.AddNode().Text.SetText(text);
        var layout = new LayoutDefinition(new LayoutNode { Name = "row" }) { UniqueId = "urn:test:layout" };
        var style = new QuickStyleDefinition { UniqueId = "urn:test:style" };
        var colors = new ColorsDefinition { UniqueId = "urn:test:colors", Labels = [new ColorStyleLabel { Name = "node1", Fill = new ColorList(ColorApplicationMethod.Repeat, HueDirection.Clockwise, [ColorSpec.FromScheme(SchemeColor.Accent1)]) }] };
        diagram.Definitions = new SmartArtDefinitions(() => layout, () => style, () => colors);
        diagram.Load(withDrawing ? new SmartArtDrawing([new SmartArtDrawingShape("5", string.Empty)]) : null);
    }
}
