// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Objects;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MED-060")]
[Requirement("SR-MED-061")]
[Requirement("SR-MED-063")]
[Requirement("SR-MED-064")]
public sealed class ZoomMappingTests
{
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Pslz = "http://schemas.microsoft.com/office/powerpoint/2016/slidezoom";
    private const string Psez = "http://schemas.microsoft.com/office/powerpoint/2016/sectionzoom";
    private const string P166 = "http://schemas.microsoft.com/office/powerpoint/2016/6/main";
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";

    private static readonly Rect2D s_bounds = new(new Point2D(new Length(10), new Length(20)), new Size2D(new Length(3048000), new Length(1714500)));

    private static byte[] Deck(bool isSection, string attributes, string extra = "", string? target = null)
    {
        byte[] plain = ObjectDecks.Plain(out Guid section, out uint slideId);
        string prefix = isSection ? "psez" : "pslz";
        string root = isSection ? "sectionZm" : "sldZm";
        string id = target ?? (isSection ? section.ToString("B").ToUpperInvariant() : slideId.ToString(CultureInfo.InvariantCulture));
        string shape = $"""
            <mc:AlternateContent xmlns:mc="{Mc}"><mc:Choice xmlns:{prefix}="{(isSection ? Psez : Pslz)}" Requires="{prefix}"><p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id="4" name="Zoom 3"/><p:cNvGraphicFramePr><a:graphicFrameLocks noChangeAspect="1"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x="1000" y="2000"/><a:ext cx="3048000" cy="1714500"/></p:xfrm><a:graphic><a:graphicData uri="{(isSection ? Psez : Pslz)}"><{prefix}:{root}><{prefix}:{root}Obj {(isSection ? "sectionId" : "sldId")}="{id}"{(isSection ? string.Empty : " cId=\"77\"")}><{prefix}:zmPr id="{"{"}9B0AD8E5-0A5B-4C4B-8B50-1D7D2B9E0A11{"}"}"{attributes}><p166:blipFill xmlns:p166="{P166}"><a:blip r:embed="rIdZoom"/><a:stretch><a:fillRect/></a:stretch></p166:blipFill><p166:spPr xmlns:p166="{P166}"><a:xfrm><a:off x="0" y="0"/><a:ext cx="3048000" cy="1714500"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:ln w="3175"><a:solidFill><a:prstClr val="ltGray"/></a:solidFill></a:ln>{extra}</p166:spPr></{prefix}:zmPr></{prefix}:{root}Obj></{prefix}:{root}></a:graphicData></a:graphic></p:graphicFrame></mc:Choice><mc:Fallback><p:pic><p:nvPicPr><p:cNvPr id="4" name="Zoom 3"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed="rIdZoom"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr><a:xfrm><a:off x="1000" y="2000"/><a:ext cx="3048000" cy="1714500"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></p:spPr></p:pic></mc:Fallback></mc:AlternateContent>
            """;
        return ObjectDecks.WithShapes(
            plain,
            shape,
            ObjectDecks.Relationship("rIdZoom", ObjectDecks.ImageType, "../media/zoom1.png"),
            ("ppt/media/zoom1.png", "image/png", ObjectDecks.Png));
    }

    [TestMethod]
    public void SlideZoom_IsReadWithItsOptionsImageAndOutline()
    {
        Presentation presentation = ObjectDecks.Load(Deck(false, " returnToParent=\"0\" imageType=\"cover\" transitionDur=\"1500\" showBg=\"0\""));

        SlideZoomFrame zoom = presentation.Slides[0].Shapes.Shapes.OfType<SlideZoomFrame>().Single();

        Assert.AreSame(presentation.Slides[1], zoom.Target);
        Assert.AreEqual("Zoom 3", zoom.Name);
        Assert.AreEqual(4u, zoom.Id);
        Assert.IsFalse(zoom.ReturnToParent);
        Assert.IsFalse(zoom.ShowBackground);
        Assert.AreEqual(ZoomImageKind.Cover, zoom.ImageKind);
        Assert.AreEqual(TimeSpan.FromSeconds(1.5), zoom.TransitionDuration);
        Assert.IsNotNull(zoom.Image?.Blip.Image);
        Assert.AreEqual(3175L, zoom.FrameFormat.Line!.Width!.Value.Emu);
        Assert.IsNull(zoom.FrameFormat.Fill);
    }

    [TestMethod]
    public void SectionZoom_IsReadWithTheDefaultsOfTheSchema()
    {
        Presentation presentation = ObjectDecks.Load(Deck(true, string.Empty));

        SectionZoomFrame zoom = presentation.Slides[0].Shapes.Shapes.OfType<SectionZoomFrame>().Single();

        Assert.AreSame(presentation.Sections[1], zoom.Target);
        Assert.IsTrue(zoom.ReturnToParent, "returnToParent is true when it is absent.");
        Assert.IsTrue(zoom.ShowBackground);
        Assert.AreEqual(ZoomImageKind.Preview, zoom.ImageKind);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UneditedZoom_IsWrittenAsItWas_WhenItsSlideChanges(bool isSection)
    {
        byte[] deck = Deck(isSection, " foo:bar=\"1\" xmlns:foo=\"urn:foo\"", "<a:extLst><a:ext uri=\"{X}\"><q:z xmlns:q=\"urn:q\"/></a:ext></a:extLst>");
        Presentation presentation = ObjectDecks.Load(deck);
        _ = presentation.Slides[0].Shapes.Shapes.AddTextBox(s_bounds, "new");

        byte[] saved = ObjectDecks.Save(presentation);

        AssertSameBlock(deck, saved);
    }

    [TestMethod]
    public void EditedZoom_ChangesOnlyWhatWasEdited()
    {
        byte[] deck = Deck(false, string.Empty, "<a:extLst><a:ext uri=\"{X}\"/></a:extLst>");
        Presentation presentation = ObjectDecks.Load(deck);
        SlideZoomFrame zoom = presentation.Slides[0].Shapes.Shapes.OfType<SlideZoomFrame>().Single();
        zoom.Target = presentation.Slides[2];
        zoom.ReturnToParent = false;
        zoom.FrameFormat.Fill = new SolidFill(ColorSpec.FromSrgb(1, 2, 3));

        byte[] saved = ObjectDecks.Save(presentation);

        XElement data = Data(saved);
        XElement target = data.Descendants(XName.Get("sldZmObj", Pslz)).Single();
        Assert.AreEqual(presentation.Slides[2].Id.ToString(CultureInfo.InvariantCulture), target.Attribute("sldId")!.Value);
        Assert.AreEqual(presentation.Slides[2].CreationId?.ToString(CultureInfo.InvariantCulture), target.Attribute("cId")?.Value);
        XElement properties = target.Element(XName.Get("zmPr", Pslz))!;
        Assert.AreEqual("0", properties.Attribute("returnToParent")!.Value);
        Assert.IsNull(properties.Attribute("transitionDur"), "An absent duration stays absent.");
        Assert.AreEqual("{9B0AD8E5-0A5B-4C4B-8B50-1D7D2B9E0A11}", properties.Attribute("id")!.Value);
        Assert.AreEqual("rIdZoom", properties.Descendants(s_a + "blip").Single().Attribute(XName.Get("embed", "http://schemas.openxmlformats.org/officeDocument/2006/relationships"))!.Value);
        IEnumerable<string> children = properties.Element(XName.Get("spPr", P166))!.Elements().Select(static e => e.Name.LocalName);
        Assert.AreEqual("xfrm prstGeom solidFill ln extLst", string.Join(' ', children));
        SlideZoomFrame again = ObjectDecks.Load(saved).Slides[0].Shapes.Shapes.OfType<SlideZoomFrame>().Single();
        Assert.IsInstanceOfType<SolidFill>(again.FrameFormat.Fill);
        Assert.AreEqual(presentation.Slides[2].Id, again.Target.Id);
    }

    [TestMethod]
    public void ResizedZoom_RepeatsItsSizeInside()
    {
        Presentation presentation = ObjectDecks.Load(Deck(false, string.Empty));
        Shape zoom = presentation.Slides[0].Shapes.Shapes.OfType<SlideZoomFrame>().Single();
        zoom.Transform = zoom.Transform! with { Extent = new Size2D(new Length(500), new Length(600)) };

        XElement extent = Data(ObjectDecks.Save(presentation)).Descendants(s_a + "ext").First();

        Assert.AreEqual("500", extent.Attribute("cx")!.Value);
        Assert.AreEqual("600", extent.Attribute("cy")!.Value);
    }

    [TestMethod]
    [DataRow(false, "99999")]
    [DataRow(false, "x")]
    [DataRow(true, "{00000000-0000-0000-0000-000000000001}")]
    public void ZoomWithoutTarget_StaysAsItIs_AndIsReported(bool isSection, string target)
    {
        byte[] deck = Deck(isSection, string.Empty, target: target);

        var sink = new CollectingDiagnosticsSink();
        Presentation presentation = ObjectDecks.Load(deck, sink);

        _ = Assert.ContainsSingle(presentation.Slides[0].Shapes.Shapes.OfType<UnknownGraphicFrame>());
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.ToString() == "PS1508"));
        presentation.Slides[0].Shapes.Shapes.AddTextBox(s_bounds, "new");
        byte[] saved = ObjectDecks.Save(presentation);
        AssertSameBlock(deck, saved);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NewZoom_IsWrittenWithAFallbackThatJumps_AndReadAgain(bool isSection)
    {
        Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        ZoomFrame zoom = isSection ? shapes.AddSectionZoom(presentation.Sections[1], s_bounds) : shapes.AddSlideZoom(presentation.Slides[1], s_bounds);
        zoom.Image = new PictureFill(new Blip(presentation.Images.Add(ObjectDecks.Png).Reference), null, new StretchMode(null));
        zoom.TransitionDuration = TimeSpan.FromMilliseconds(250);

        byte[] saved = ObjectDecks.Save(presentation);

        CollectionAssert.AreEqual(saved, ObjectDecks.Save(presentation), "The identifier is the same in every save.");
        XElement block = ObjectDecks.Xml(saved, ObjectDecks.Slide1).Descendants(XName.Get("AlternateContent", Mc)).Single();
        Assert.AreEqual(isSection ? "psez" : "pslz", block.Element(XName.Get("Choice", Mc))!.Attribute("Requires")!.Value);
        XElement picture = block.Element(XName.Get("Fallback", Mc))!.Element(s_p + "pic")!;
        XElement click = picture.Descendants(s_a + "hlinkClick").Single();
        Assert.AreEqual("ppaction://hlinksldjump", click.Attribute("action")!.Value);
        string relationship = click.Attribute(XName.Get("id", "http://schemas.openxmlformats.org/officeDocument/2006/relationships"))!.Value;
        XElement jump = ObjectDecks.Xml(saved, ObjectDecks.Slide1Relationships).Elements().Single(e => e.Attribute("Id")!.Value == relationship);
        StringAssert.EndsWith(jump.Attribute("Target")!.Value, "slide2.xml");
        Assert.IsTrue(Guid.TryParseExact(block.Descendants().Single(static e => e.Name.LocalName == "zmPr").Attribute("id")!.Value, "B", out _));

        Presentation again = ObjectDecks.Load(saved);
        ZoomFrame read = again.Slides[0].Shapes.Shapes.OfType<ZoomFrame>().Single();
        Assert.AreSame<object>(isSection ? again.Sections[1] : again.Slides[1], read is SectionZoomFrame section ? section.Target : ((SlideZoomFrame)read).Target);
        Assert.IsFalse(read.ReturnToParent);
        Assert.AreEqual(TimeSpan.FromMilliseconds(250), read.TransitionDuration);
        Assert.IsNotNull(read.Image?.Blip.Image);
        Assert.AreEqual(s_bounds.Size, read.Transform!.Extent);
    }

    [TestMethod]
    public void ClonedZoom_OnAnotherSlide_KeepsItsPicture()
    {
        Presentation presentation = ObjectDecks.Load(Deck(false, string.Empty));
        ZoomFrame copy = presentation.Slides[2].Shapes.Shapes.InsertClone(0, presentation.Slides[0].Shapes.Shapes.OfType<SlideZoomFrame>().Single());

        byte[] saved = ObjectDecks.Save(presentation);

        Presentation again = ObjectDecks.Load(saved);
        ZoomFrame zoom = again.Slides[2].Shapes.Shapes.OfType<ZoomFrame>().Single();
        Assert.AreEqual(copy.Name, zoom.Name);
        Assert.IsNotNull(zoom.Image?.Blip.Image);
    }

    [TestMethod]
    [DataRow("1500", 1500d)]
    [DataRow("1.5s", 1500d)]
    [DataRow("2min", 120000d)]
    [DataRow("1h", 3600000d)]
    [DataRow("250ms", 250d)]
    [DataRow("3000\u00B5s", 3d)]
    [DataRow("5000000ns", 5d)]
    public void TimeOffset_IsReadInEveryUnit(string text, double milliseconds)
    {
        Assert.IsTrue(ZoomMapping.TryParseTimeOffset(text, out TimeSpan value));
        Assert.AreEqual(TimeSpan.FromMilliseconds(milliseconds), value);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("-1")]
    [DataRow("ms")]
    [DataRow("indefinite")]
    [DataRow("99999999999999999999h")]
    public void TimeOffset_RefusesWhatIsNoTime(string? text)
    {
        Assert.IsFalse(ZoomMapping.TryParseTimeOffset(text, out _));
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    public void DeckSavedByPowerPoint_HasBothZooms_AndTheyStayAsTheyWere()
    {
        byte[] deck = ObjectDecks.Fixture("zoom-slide-section");
        Presentation presentation = ObjectDecks.Load(deck);

        ZoomFrame[] zooms = [.. presentation.Slides[0].Shapes.Shapes.OfType<ZoomFrame>()];

        Assert.AreSame(presentation.Slides[1], ((SlideZoomFrame)zooms[0]).Target);
        Assert.AreSame(presentation.Sections[1], ((SectionZoomFrame)zooms[1]).Target);
        Assert.AreEqual(TimeSpan.FromSeconds(1.5), zooms[1].TransitionDuration);
        _ = presentation.Slides[0].Shapes.Shapes.AddTextBox(s_bounds, "new");
        AssertSameBlock(deck, ObjectDecks.Save(presentation));
    }

    private static void AssertSameBlock(byte[] expected, byte[] actual)
    {
        var name = XName.Get("AlternateContent", Mc);
        Assert.AreEqual(ObjectDecks.Canonical(expected, ObjectDecks.Slide1, name), ObjectDecks.Canonical(actual, ObjectDecks.Slide1, name));
    }

    private static XElement Data(byte[] saved)
    {
        return ObjectDecks.Xml(saved, ObjectDecks.Slide1).Descendants(s_a + "graphicData").Single();
    }
}
