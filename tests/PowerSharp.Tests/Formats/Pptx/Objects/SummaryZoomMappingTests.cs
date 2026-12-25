// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Objects;

/// <summary>Summary zooms (T15.11.03). The markup follows the schema of [MS-PPTX] section 5.10.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MED-062")]
[Requirement("FR-MED-162")]
[Requirement("SR-MED-064")]
public sealed class SummaryZoomMappingTests
{
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Psuz = "http://schemas.microsoft.com/office/powerpoint/2016/summaryzoom";
    private const string P166 = "http://schemas.microsoft.com/office/powerpoint/2016/6/main";
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_z = Psuz;
    private static readonly XNamespace s_c = P166;
    private static readonly Rect2D s_bounds = Bounds(10, 20, 8000000, 4000000);

    private static Rect2D Bounds(long x, long y, long width, long height)
    {
        return new Rect2D(new Point2D(new Length(x), new Length(y)), new Size2D(new Length(width), new Length(height)));
    }

    private static string Item(Guid section, string attributes, string properties, string id, int x)
    {
        return $"<psuz:summaryZmObj sectionId=\"{section.ToString("B").ToUpperInvariant()}\"{attributes}><psuz:zmPr id=\"{id}\"{properties}><p166:blipFill xmlns:p166=\"{P166}\"><a:blip r:embed=\"rIdZoom\"/><a:stretch><a:fillRect/></a:stretch></p166:blipFill>"
            + $"<p166:spPr xmlns:p166=\"{P166}\"><a:xfrm><a:off x=\"{x}\" y=\"200\"/><a:ext cx=\"3000\" cy=\"1700\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom><a:ln w=\"3175\"/></p166:spPr></psuz:zmPr><psuz:extLst><p:ext uri=\"{id}\"/></psuz:extLst></psuz:summaryZmObj>";
    }

    private static byte[] Deck(Guid? first = null, Guid? second = null, string layout = "gridLayout")
    {
        byte[] plain = ObjectDecks.Plain(out _, out _);
        Guid[] sections = [.. ObjectDecks.Load(plain).Sections.Select(static section => section.Id)];
        string items = Item(first ?? sections[0], " title=\"One\" descr=\"The &lt;first&gt;\" offsetFactorX=\"1500\" scaleFactorX=\"90000\"", " returnToParent=\"0\" imageType=\"cover\" transitionDur=\"1500\" showBg=\"0\"", "{00000000-0000-0000-0000-00000000000A}", 100)
            + Item(second ?? sections[1], string.Empty, string.Empty, "{00000000-0000-0000-0000-00000000000B}", 4000);
        string shape = $"<mc:AlternateContent xmlns:mc=\"{Mc}\"><mc:Choice xmlns:psuz=\"{Psuz}\" Requires=\"psuz\"><p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"4\" name=\"Summary Zoom 3\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"1000\" y=\"2000\"/><a:ext cx=\"8000\" cy=\"4000\"/></p:xfrm>"
            + $"<a:graphic><a:graphicData uri=\"{Psuz}\"><psuz:summaryZm>{items}<psuz:{layout}/><psuz:extLst><p:ext uri=\"{"{"}C{"}"}\"/></psuz:extLst></psuz:summaryZm></a:graphicData></a:graphic></p:graphicFrame></mc:Choice><mc:Fallback><p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"4\" name=\"Summary Zoom 3\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:grpSp></mc:Fallback></mc:AlternateContent>";
        return ObjectDecks.WithShapes(
            plain,
            shape,
            ObjectDecks.Relationship("rIdZoom", ObjectDecks.ImageType, "../media/zoom1.png"),
            ("ppt/media/zoom1.png", "image/png", ObjectDecks.Png));
    }

    private static SummaryZoomFrame Zoom(Presentation presentation, int slide = 0)
    {
        return presentation.Slides[slide].Shapes.Shapes.OfType<SummaryZoomFrame>().Single();
    }

    private static XElement Summary(byte[] deck)
    {
        return ObjectDecks.Xml(deck, ObjectDecks.Slide1).Descendants(s_z + "summaryZm").Single();
    }

    private static void AssertSameBlock(byte[] expected, byte[] actual)
    {
        var name = XName.Get("AlternateContent", Mc);
        Assert.AreEqual(ObjectDecks.Canonical(expected, ObjectDecks.Slide1, name), ObjectDecks.Canonical(actual, ObjectDecks.Slide1, name));
    }

    [TestMethod]
    [DataRow("gridLayout", SummaryZoomLayout.Grid)]
    [DataRow("fixedLayout", SummaryZoomLayout.Fixed)]
    public void SummaryZoom_IsReadWithItsLayoutAndItems(string layout, SummaryZoomLayout expected)
    {
        Presentation presentation = ObjectDecks.Load(Deck(layout: layout));

        SummaryZoomFrame zoom = Zoom(presentation);

        Assert.AreEqual((expected, "Summary Zoom 3", 4u), (zoom.Layout, zoom.Name, zoom.Id));
        Assert.HasCount(2, zoom.Items);
        SummaryZoomItem first = zoom.Items[0];
        Assert.AreSame(presentation.Sections[0], first.Target);
        Assert.AreEqual(("One", "The <first>"), (first.Title, first.Description));
        Assert.AreEqual((false, false, ZoomImageKind.Cover, TimeSpan.FromSeconds(1.5)), (first.ReturnToParent, first.ShowBackground, first.ImageKind, first.TransitionDuration));
        Assert.AreEqual(Bounds(100, 200, 3000, 1700), first.Bounds);
        Assert.IsNotNull(first.Image?.Blip.Image);
        SummaryZoomItem second = zoom.Items[1];
        Assert.AreSame(presentation.Sections[1], second.Target);
        Assert.AreEqual<(string?, string?)>((null, null), (second.Title, second.Description));
        Assert.AreEqual((true, true, ZoomImageKind.Preview), (second.ReturnToParent, second.ShowBackground, second.ImageKind));
        Assert.AreEqual(1, presentation.Images.Count);
    }

    [TestMethod]
    public void UneditedZoom_IsWrittenAsItWas_WhenItsSlideChanges()
    {
        byte[] deck = Deck();
        Presentation presentation = ObjectDecks.Load(deck);
        _ = presentation.Slides[0].Shapes.Shapes.AddTextBox(s_bounds, "new");

        AssertSameBlock(deck, ObjectDecks.Save(presentation));
    }

    [TestMethod]
    public void EditedItem_ChangesOnlyWhatWasEdited()
    {
        Presentation presentation = ObjectDecks.Load(Deck());
        SummaryZoomFrame zoom = Zoom(presentation);
        zoom.Layout = SummaryZoomLayout.Fixed;
        zoom.Items[0].Title = null;
        zoom.Items[0].Bounds = Bounds(5, 6, 7, 8);
        zoom.Items[1].Description = "two";
        zoom.Items[1].ReturnToParent = false;

        byte[] saved = ObjectDecks.Save(presentation);

        XElement summary = Summary(saved);
        Assert.AreEqual("summaryZmObj summaryZmObj fixedLayout extLst", string.Join(' ', summary.Elements().Select(static element => element.Name.LocalName)));
        XElement[] items = [.. summary.Elements(s_z + "summaryZmObj")];
        Assert.IsNull(items[0].Attribute("title"));
        Assert.AreEqual("The <first>", items[0].Attribute("descr")!.Value);
        Assert.AreEqual("1500 90000", items[0].Attribute("offsetFactorX")!.Value + " " + items[0].Attribute("scaleFactorX")!.Value, "What the model does not hold stays.");
        XElement transform = items[0].Descendants(s_a + "xfrm").Single();
        Assert.AreEqual("5 6 7 8", string.Join(' ', transform.Descendants().Attributes().Select(static attribute => attribute.Value)));
        Assert.AreEqual("xfrm prstGeom ln", string.Join(' ', items[0].Descendants(s_c + "spPr").Single().Elements().Select(static element => element.Name.LocalName)));
        Assert.AreEqual("two", items[1].Attribute("descr")!.Value);
        XElement properties = items[1].Element(s_z + "zmPr")!;
        Assert.AreEqual("0", properties.Attribute("returnToParent")!.Value);
        Assert.AreEqual("{00000000-0000-0000-0000-00000000000B}", properties.Attribute("id")!.Value);
        Assert.IsNull(properties.Attribute("transitionDur"));
        SummaryZoomFrame again = Zoom(ObjectDecks.Load(saved));
        Assert.AreEqual((SummaryZoomLayout.Fixed, Bounds(5, 6, 7, 8), "two"), (again.Layout, again.Items[0].Bounds, again.Items[1].Description));
    }

    [TestMethod]
    public void RemovedAndAddedItems_LeaveTheOthersWithTheirContent()
    {
        Presentation presentation = ObjectDecks.Load(Deck());
        SummaryZoomFrame zoom = Zoom(presentation);
        zoom.RemoveItem(zoom.Items[0]);
        SummaryZoomItem added = zoom.AddItem(presentation.Sections[0]);
        added.Bounds = Bounds(1, 2, 3, 4);

        XElement[] items = [.. Summary(ObjectDecks.Save(presentation)).Elements(s_z + "summaryZmObj")];

        Assert.HasCount(2, items);
        Assert.IsNotNull(items[0].Element(s_z + "extLst"), "The item that stayed is the one of the file.");
        Assert.IsNotNull(items[1].Element(s_z + "extLst"), "An item for a section that had one in the file takes over what the file held for it.");
        Assert.AreEqual(presentation.Sections[0].Id, Guid.Parse(items[1].Attribute("sectionId")!.Value));
        Assert.AreEqual("blipFill spPr", string.Join(' ', items[1].Element(s_z + "zmPr")!.Elements().Select(static element => element.Name.LocalName)));
    }

    [TestMethod]
    public void ItemWithoutItsSection_IsReportedAndKept()
    {
        byte[] deck = Deck(first: new Guid(1, 0, 0, new byte[8]));
        var sink = new CollectingDiagnosticsSink();
        Presentation presentation = ObjectDecks.Load(deck, sink);
        SummaryZoomFrame zoom = Zoom(presentation);

        Assert.HasCount(1, zoom.Items);
        Assert.ContainsSingle(sink.Diagnostics.Where(static item => item.Code.ToString() == "PS1508"));
        zoom.Items[0].Title = "x";

        XElement[] items = [.. Summary(ObjectDecks.Save(presentation)).Elements(s_z + "summaryZmObj")];
        Assert.AreEqual("One x", string.Join(' ', items.Select(static item => item.Attribute("title")!.Value)));
    }

    [TestMethod]
    public void ZoomWithoutAnySection_StaysAsItIs()
    {
        byte[] deck = Deck(new Guid(1, 0, 0, new byte[8]), new Guid(2, 0, 0, new byte[8]));
        Presentation presentation = ObjectDecks.Load(deck);

        _ = Assert.ContainsSingle(presentation.Slides[0].Shapes.Shapes.OfType<UnknownGraphicFrame>());
        _ = presentation.Slides[0].Shapes.Shapes.AddTextBox(s_bounds, "new");
        AssertSameBlock(deck, ObjectDecks.Save(presentation));
    }

    [TestMethod]
    public void Clone_KeepsTheItemsAndTheirContent()
    {
        Presentation presentation = ObjectDecks.Load(Deck());
        SummaryZoomFrame copy = presentation.Slides[2].Shapes.Shapes.InsertClone(0, Zoom(presentation));
        copy.Items[1].Title = "copy";

        SummaryZoomFrame read = Zoom(ObjectDecks.Load(ObjectDecks.Save(presentation)), 2);

        Assert.AreEqual("One copy", string.Join(' ', read.Items.Select(static item => item.Title)));
        Assert.IsTrue(read.Items.All(static item => item.Image?.Blip.Image is not null));
    }

    [TestMethod]
    public void NewZoom_IsWrittenAndReadAgain()
    {
        Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        SummaryZoomFrame zoom = presentation.Slides[0].Shapes.Shapes.AddSummaryZoom([.. presentation.Sections], s_bounds);
        zoom.Items[0].Title = "First";
        zoom.Items[0].Bounds = Bounds(100, 200, 300, 400);
        zoom.Items[1].Image = new PictureFill(new Blip(presentation.Images.Add(ObjectDecks.Png).Reference), null, new StretchMode(null));

        byte[] saved = ObjectDecks.Save(presentation);

        CollectionAssert.AreEqual(saved, ObjectDecks.Save(presentation));
        XElement summary = Summary(saved);
        Guid[] ids = [.. summary.Descendants(s_z + "zmPr").Select(static element => Guid.ParseExact(element.Attribute("id")!.Value, "B"))];
        Assert.HasCount(2, ids.Distinct());
        Assert.AreEqual("gridLayout", summary.Elements().Last().Name.LocalName);
        Presentation again = ObjectDecks.Load(saved);
        SummaryZoomFrame read = Zoom(again);
        Assert.AreSame(again.Sections[1], read.Items[1].Target);
        Assert.AreEqual(("First", Bounds(100, 200, 300, 400)), (read.Items[0].Title, read.Items[0].Bounds));
        Assert.IsNotNull(read.Items[1].Image?.Blip.Image);
        Assert.AreEqual(s_bounds.Size, read.Transform!.Extent);
    }
}
