// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Changed user shapes of charts (T16.15.02). The chart frame of the deck is 3000 by 4000 EMU.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-111")]
public sealed class ChartDrawingRoundTripTests
{
    private const string Drawing = "ppt/drawings/drawing1.xml";
    private const string Chart1 = "ppt/charts/chart1.xml";

    private static readonly XNamespace s_cdr = "http://schemas.openxmlformats.org/drawingml/2006/chartDrawing";
    private static readonly XNamespace s_a = RepairDeck.A;

    private static string Sp(int id, string name, string text = "Peak", string transform = "<a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/>")
    {
        return "<cdr:sp macro=\"\" textlink=\"\"><cdr:nvSpPr><cdr:cNvPr id=\"" + id + "\" name=\"" + name + "\"/><cdr:cNvSpPr txBox=\"1\"/></cdr:nvSpPr><cdr:spPr><a:xfrm rot=\"60000\">" + transform
            + "</a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></cdr:spPr><cdr:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>" + text + "</a:t></a:r></a:p></cdr:txBody></cdr:sp>";
    }

    private static string Relative(string shape, double from = 0.25, double to = 0.75)
    {
        return FormattableString.Invariant($"<cdr:relSizeAnchor><cdr:from><cdr:x>{from}</cdr:x><cdr:y>{from}</cdr:y></cdr:from><cdr:to><cdr:x>{to}</cdr:x><cdr:y>{to}</cdr:y></cdr:to>") + shape + "</cdr:relSizeAnchor>";
    }

    private static string Absolute(string shape)
    {
        return "<cdr:absSizeAnchor><cdr:from><cdr:x>0.5</cdr:x><cdr:y>0.5</cdr:y></cdr:from><cdr:ext cx=\"700\" cy=\"800\"/>" + shape + "</cdr:absSizeAnchor>";
    }

    private static string Picture(int id)
    {
        return "<cdr:pic><cdr:nvPicPr><cdr:cNvPr id=\"" + id + "\" name=\"Logo\"><a:hlinkClick r:id=\"rId2\"/></cdr:cNvPr><cdr:cNvPicPr/></cdr:nvPicPr><cdr:blipFill><a:blip r:embed=\"rId1\"/><a:stretch><a:fillRect/></a:stretch></cdr:blipFill>"
            + "<cdr:spPr><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></cdr:spPr></cdr:pic>";
    }

    private static ChartDeck Deck(string content, bool hasPicture = false, Action<PowerSharp.Testing.Builders.OpcBuilder, PowerSharp.Testing.Builders.OpcPart, PowerSharp.Testing.Builders.OpcPart>? more = null)
    {
        return new ChartDeck
        {
            Space = "<c:chart><c:plotArea><c:pieChart>" + ChartDeck.Series + "</c:pieChart></c:plotArea></c:chart><c:userShapes r:id=\"rId2\"/>",
            More = (builder, slide, chart) =>
            {
                var drawing = new PowerSharp.Testing.Builders.OpcPart(
                    "/" + Drawing,
                    "application/vnd.openxmlformats-officedocument.drawingml.chartshapes+xml",
                    "<c:userShapes xmlns:c=\"" + ChartDeck.C + "\" xmlns:cdr=\"" + s_cdr + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\">" + content + "</c:userShapes>");
                _ = builder.AddPart(drawing);
                if (hasPicture)
                {
                    _ = builder.AddPart("/ppt/media/image7.png", "image/png", Objects.ObjectDecks.Png.ToArray());
                    _ = drawing.AddRelationship(RepairDeck.R + "/image", "../media/image7.png", id: "rId1");
                    _ = drawing.AddRelationship(RepairDeck.R + "/hyperlink", "https://example.com/a", PowerSharp.Testing.Builders.OpcTargetMode.External, "rId2");
                }

                _ = chart.AddRelationship(RepairDeck.R + "/chartUserShapes", "../drawings/drawing1.xml", id: "rId2");
                more?.Invoke(builder, slide, chart);
            },
        };
    }

    private static XElement[] Anchors(byte[] package, string part = Drawing)
    {
        return [.. XElement.Parse(ChartDeck.Text(package, part)).Elements()];
    }

    private static string Box(XElement anchor)
    {
        XElement transform = anchor.Descendants().First(static element => element.Name.LocalName == "xfrm");
        return string.Join(' ', transform.Element(s_a + "off")!.Attributes().Concat(transform.Element(s_a + "ext")!.Attributes()).Select(static one => one.Value));
    }

    private static string Names(byte[] package, string part = Drawing)
    {
        return string.Join(' ', XElement.Parse(ChartDeck.Text(package, part)).Descendants(s_cdr + "cNvPr").Select(static one => (string?)one.Attribute("id") + (string?)one.Attribute("name")));
    }

    private static ChartUserShapes Reload(byte[] package, int frame = 0)
    {
        return ChartDeck.FrameOf(PageRoundTrip.Load(package, new LoadOptions()), frame).Chart.UserShapes!;
    }

    private static string TextOf(Shape shape)
    {
        return ((AutoShape)shape).TextBody!.Paragraphs[0].Runs.First().Text;
    }

    [TestMethod]
    public void AChangedText_ChangesItsAnchorAlone_AndNoOtherPart()
    {
        ChartDeck deck = Deck("<!--one-->" + Relative(Sp(2, "A")) + "<cdr:other/>" + Relative(Sp(3, "B")));
        byte[] package = deck.Build();
        Presentation presentation = deck.Load();
        ChartUserShapes shapes = ChartDeck.FrameOf(presentation).Chart.UserShapes!;
        ((AutoShape)shapes.Shapes[1]).TextBody!.Paragraphs[0].Runs.First().Text = "Low";

        byte[] saved = ChartDeck.Save(presentation);

        CollectionAssert.AreEqual(ChartDeck.Bytes(package, Chart1), ChartDeck.Bytes(saved, Chart1));
        XElement[] before = Anchors(package);
        XElement[] after = Anchors(saved);
        Assert.HasCount(3, after);
        Assert.IsTrue(XNode.DeepEquals(before[0], after[0]));
        Assert.IsTrue(XNode.DeepEquals(before[1], after[1]));
        Assert.AreEqual("750 1000 1500 2000", Box(after[2]));
        Assert.AreEqual("Peak Low", string.Join(' ', Reload(saved).Shapes.Select(TextOf)));

        // Everything else of the shape is still there.
        after[2].Descendants(s_a + "off").Single().ReplaceWith(before[2].Descendants(s_a + "off").Single());
        after[2].Descendants(s_a + "ext").Single().ReplaceWith(before[2].Descendants(s_a + "ext").Single());
        after[2].Descendants(s_a + "t").Single().Value = "Peak";
        Assert.AreEqual(before[2].ToString(), after[2].ToString());
    }

    [TestMethod]
    public void AnUnchangedOrRestoredDrawing_IsCopied()
    {
        ChartDeck deck = Deck(Relative(Sp(2, "A")) + Absolute(Sp(3, "B")));
        byte[] package = deck.Build();
        Presentation presentation = deck.Load();
        ChartUserShapes shapes = ChartDeck.FrameOf(presentation).Chart.UserShapes!;
        ChartShapeAnchor anchor = shapes.GetAnchor(shapes.Shapes[0]);
        shapes.SetAnchor(shapes.Shapes[0], anchor with { FromX = 0 });
        shapes.SetAnchor(shapes.Shapes[0], anchor);
        shapes.Shapes.Move(0, 1);
        shapes.Shapes.Move(1, 0);
        presentation.Slides[0].Shapes.Descendants().First().Name = "Other";

        byte[] saved = ChartDeck.Save(presentation);

        CollectionAssert.AreEqual(ChartDeck.Bytes(package, Drawing), ChartDeck.Bytes(saved, Drawing));
        CollectionAssert.AreEqual(ChartDeck.Bytes(package, Chart1), ChartDeck.Bytes(saved, Chart1));
    }

    [TestMethod]
    public void AResizedFrame_MovesRelativeShapes_AndKeepsAbsoluteSizes()
    {
        ChartDeck deck = Deck(Relative(Sp(2, "A")) + Absolute(Sp(3, "B")));
        Presentation presentation = deck.Load();
        ChartFrame frame = ChartDeck.FrameOf(presentation);
        ChartUserShapes shapes = frame.Chart.UserShapes!;
        frame.Transform = new DeclaredTransform(null, new Size2D(new Length(6000), new Length(2000)), null, null, null);

        byte[] saved = ChartDeck.Save(presentation);

        Assert.AreEqual("1500 500 3000 1000|3000 1000 700 800", string.Join('|', Anchors(saved).Select(Box)));
        Assert.AreEqual(new ChartShapeAnchor(ChartShapeAnchorKind.AbsoluteSize, 0.5, 0.5, null, null, new Length(700), new Length(800)), shapes.GetAnchor(shapes.Shapes[1]));
        ChartUserShapes again = Reload(saved);
        Assert.AreEqual(shapes.GetAnchor(shapes.Shapes[0]), again.GetAnchor(again.Shapes[0]));
    }

    [TestMethod]
    public void ANewShape_GetsARelativeAnchorAndAFreeId()
    {
        ChartDeck deck = Deck(Relative(Sp(9, "A")));
        Presentation presentation = deck.Load();
        ChartUserShapes shapes = ChartDeck.FrameOf(presentation).Chart.UserShapes!;
        AutoShape added = shapes.Shapes.AddTextBox(new Rect2D(new Length(300), new Length(400), new Length(600), new Length(800)), "New");
        ChartShapeAnchor anchor = shapes.GetAnchor(added);
        Assert.AreEqual((ChartShapeAnchorKind.RelativeSize, 0.1, 0.1, 0.3, 0.3), (anchor.Kind, anchor.FromX, anchor.FromY, anchor.ToX, anchor.ToY));

        byte[] saved = ChartDeck.Save(presentation);

        Snapshot.Match(Anchors(saved)[1].ToString(), "xml");
        Assert.AreEqual("9A 10" + added.Name, Names(saved));
        ChartUserShapes again = Reload(saved);
        Assert.AreEqual((anchor, "New"), (again.GetAnchor(again.Shapes[1]), TextOf(again.Shapes[1])));
    }

    [TestMethod]
    public void AnchorsCanBeSet_AndUndone()
    {
        ChartDeck deck = Deck(Relative(Sp(2, "A")) + Relative(Sp(3, "B")));
        using var presentation = Presentation.Load(new MemoryStream(deck.Build()), new LoadOptions { EnableHistory = true });
        ChartUserShapes shapes = ChartDeck.FrameOf(presentation).Chart.UserShapes!;
        ChartShapeAnchor before = shapes.GetAnchor(shapes.Shapes[0]);
        var anchor = new ChartShapeAnchor(ChartShapeAnchorKind.AbsoluteSize, 0.1, 0.2, null, null, new Length(30), new Length(40));
        Assert.AreNotEqual(before, anchor);
        shapes.SetAnchor(shapes.Shapes[0], anchor);

        byte[] saved = ChartDeck.Save(presentation);

        XElement first = Anchors(saved)[0];
        Assert.AreEqual("absSizeAnchor: from ext sp", first.Name.LocalName + ": " + string.Join(' ', first.Elements().Select(static one => one.Name.LocalName)));
        Assert.AreEqual("300 800 30 40", Box(first));
        ChartUserShapes again = Reload(saved);
        Assert.AreEqual(anchor, again.GetAnchor(again.Shapes[0]));

        presentation.History!.Undo();
        Assert.AreEqual(before, shapes.GetAnchor(shapes.Shapes[0]));
    }

    [TestMethod]
    public void APreservedRelationship_OfACopiedShape_LeadsToItsTarget()
    {
        // The save does not know the extension, whose image has to stay one of the copy.
        string svg = "<a:extLst><a:ext uri=\"{96DAC541-7B7A-43D3-8B79-37D633B846F1}\"><x:thing xmlns:x=\"urn:test:x\" r:embed=\"rId1\"/></a:ext></a:extLst>";
        ChartDeck deck = Deck(Relative(Picture(2).Replace("<a:blip r:embed=\"rId1\"/>", "<a:blip r:embed=\"rId1\">" + svg + "</a:blip>", StringComparison.Ordinal)), hasPicture: true);
        Presentation presentation = deck.Load();
        ChartDeck.FrameOf(presentation).Chart.UserShapes!.Shapes[0].Name = "Changed";
        _ = presentation.Slides.AddClone(presentation.Slides[0]);

        byte[] saved = ChartDeck.Save(presentation);

        foreach (string part in new[] { Drawing, "ppt/drawings/drawing2.xml" })
        {
            string[] ids = [.. XElement.Parse(ChartDeck.Text(saved, part)).Descendants().Attributes(XName.Get("embed", RepairDeck.R)).Select(static one => one.Value).Distinct()];
            string relationships = ChartDeck.Text(saved, part.Replace("drawings/", "drawings/_rels/", StringComparison.Ordinal) + ".rels");
            Assert.IsNotEmpty(ids);
            foreach (string id in ids)
            {
                Assert.Contains("Id=\"" + id + "\"", relationships);
            }
        }
    }

    [TestMethod]
    public void AWrongAnchorOrShape_IsRefused()
    {
        ChartDeck deck = Deck(Relative(Sp(2, "A")));
        Presentation presentation = deck.Load();
        ChartUserShapes shapes = ChartDeck.FrameOf(presentation).Chart.UserShapes!;
        Shape shape = shapes.Shapes[0];
        ChartShapeAnchor good = shapes.GetAnchor(shape);
        foreach (ChartShapeAnchor bad in new[] { good with { FromX = -0.1 }, good with { ToY = double.NaN }, good with { ToX = null }, good with { Width = new Length(1) }, good with { Kind = ChartShapeAnchorKind.AbsoluteSize } })
        {
            _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.SetAnchor(shape, bad));
        }

        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.SetAnchor(presentation.Slides[0].Shapes.Shapes[0], good));
        _ = shapes.Shapes.Remove(shape);
        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.GetAnchor(shape));
    }

    [TestMethod]
    public void RemovedAndMovedShapes_KeepTheOrderOfTheModel()
    {
        ChartDeck deck = Deck(Relative(Sp(2, "A")) + Relative(Sp(3, "B")) + "<cdr:other/>" + Relative(Sp(4, "C")) + Relative(Sp(5, "D")));
        Presentation presentation = deck.Load();
        ChartUserShapes shapes = ChartDeck.FrameOf(presentation).Chart.UserShapes!;
        _ = shapes.Shapes.Remove(shapes.Shapes[1]);
        shapes.Shapes.Move(2, 0);

        byte[] saved = ChartDeck.Save(presentation);

        Assert.AreEqual("5D 2A 4C", Names(saved));
        Assert.HasCount(4, Anchors(saved));
        while (shapes.Shapes.Count > 0)
        {
            _ = shapes.Shapes.Remove(shapes.Shapes[0]);
        }

        Assert.AreEqual("other", Anchors(ChartDeck.Save(presentation)).Single().Name.LocalName);
    }

    [TestMethod]
    public void APictureAndALink_KeepTheirRelationships_AndANewLinkGetsOne()
    {
        ChartDeck deck = Deck(Relative(Picture(2)) + Relative(Sp(3, "B")), hasPicture: true);
        Presentation presentation = deck.Load();
        ChartUserShapes shapes = ChartDeck.FrameOf(presentation).Chart.UserShapes!;
        shapes.Shapes[0].Name = "Changed";
        shapes.Shapes[1].ClickAction = Hyperlink.ToUrl("https://example.com/b");

        byte[] saved = ChartDeck.Save(presentation);

        Assert.AreEqual("image7.png", ChartDeck.Parts(saved, "ppt/media/"));
        ChartUserShapes again = Reload(saved);
        Assert.AreEqual("Changed", again.Shapes[0].Name);
        Assert.IsNotNull(((PictureFrame)again.Shapes[0]).Image);
        Assert.AreEqual("https://example.com/a https://example.com/b", string.Join(' ', again.Shapes.Select(static shape => shape.ClickAction!.Url)));
        Assert.Contains("r:embed=\"rId1\"", ChartDeck.Text(saved, Drawing));
    }

    [TestMethod]
    public void ACopyOfASlide_HasTheChanges_InADrawingOfItsOwn()
    {
        ChartDeck deck = Deck(Relative(Picture(2)) + Relative(Sp(3, "B")), hasPicture: true);
        Presentation presentation = deck.Load();
        ChartUserShapes shapes = ChartDeck.FrameOf(presentation).Chart.UserShapes!;
        shapes.Shapes[0].Name = "Changed";
        _ = shapes.Shapes.AddTextBox(new Rect2D(new Length(300), new Length(400), new Length(600), new Length(800)), "New");
        _ = presentation.Slides.AddClone(presentation.Slides[0]);
        shapes.Shapes[1].Name = "Later";

        byte[] saved = ChartDeck.Save(presentation);

        Assert.AreEqual("drawing1.xml drawing2.xml", ChartDeck.Parts(saved, "ppt/drawings/"));
        ChartUserShapes[] again = [.. PageRoundTrip.Load(saved, new LoadOptions()).Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<ChartFrame>().Select(static frame => frame.Chart.UserShapes!)];
        Assert.AreEqual("Changed Later TextBox 3|Changed B TextBox 3", string.Join('|', again.Select(static one => string.Join(' ', one.Shapes.Select(static shape => shape.Name)))));
        Assert.IsNotNull(((PictureFrame)again[1].Shapes[0]).Image);
    }

    [TestMethod]
    public void ASlideInAnotherPresentation_HasTheChangedShapes()
    {
        ChartDeck deck = Deck(Relative(Picture(2)) + Relative(Sp(3, "B")), hasPicture: true);
        using var target = Presentation.Create();
        using (Presentation presentation = deck.Load())
        {
            ChartDeck.FrameOf(presentation).Chart.UserShapes!.Shapes[0].Name = "Changed";
            _ = target.Slides.AddClone(presentation.Slides[0]);
        }

        byte[] saved = ChartDeck.Save(target);
        ChartUserShapes again = PageRoundTrip.Load(saved, new LoadOptions()).Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<ChartFrame>().Single().Chart.UserShapes!;
        Assert.AreEqual("Changed B", string.Join(' ', again.Shapes.Select(static shape => shape.Name)));
        Assert.IsNotNull(((PictureFrame)again.Shapes[0]).Image);
        Assert.AreEqual("https://example.com/a", again.Shapes[0].ClickAction!.Url);
    }

    [TestMethod]
    [Requirement("SR-CHM-007")]
    public void ASharedDrawing_IsSplit_WhenOneChartChangesIt()
    {
        ChartDeck deck = Deck(Relative(Sp(2, "A")), more: static (builder, slide, chart) =>
        {
            var second = new PowerSharp.Testing.Builders.OpcPart("/ppt/charts/chart2.xml", ChartDeck.ChartType, chart.Xml!);
            _ = builder.AddPart(second);
            _ = second.AddRelationship(RepairDeck.R + "/chartUserShapes", "../drawings/drawing1.xml", id: "rId2");
            _ = slide.AddRelationship(RepairDeck.R + "/chart", "../charts/chart2.xml", id: "rId41");
        });
        deck.Shapes = ChartDeck.Frame() + ChartDeck.Frame(8, "rId41");
        byte[] package = deck.Build();
        Presentation presentation = deck.Load();
        ChartDeck.FrameOf(presentation, 0).Chart.UserShapes!.Shapes[0].Name = "Changed";

        byte[] saved = ChartDeck.Save(presentation);

        CollectionAssert.AreEqual(ChartDeck.Bytes(package, Drawing), ChartDeck.Bytes(saved, Drawing));
        CollectionAssert.AreEqual(ChartDeck.Bytes(package, "ppt/charts/chart2.xml"), ChartDeck.Bytes(saved, "ppt/charts/chart2.xml"));
        Assert.AreEqual(("Changed", "A"), (Reload(saved).Shapes[0].Name, Reload(saved, 1).Shapes[0].Name));
    }

    [TestMethod]
    public void AnObjectThatADrawingCannotHold_IsRefused()
    {
        ChartDeck deck = Deck(Relative(Sp(2, "A")));
        Presentation presentation = deck.Load();
        _ = ChartDeck.FrameOf(presentation).Chart.UserShapes!.Shapes.AddChart(ChartType.Pie, new Rect2D(default, default, new Length(10), new Length(10)));

        _ = Assert.Throws<InvalidOperationException>(() => ChartDeck.Save(presentation, new SaveOptions()));
    }
}
