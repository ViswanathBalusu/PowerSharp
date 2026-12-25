// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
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

/// <summary>The fallbacks of zooms (T15.11.04), for applications that do not know them.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-163")]
[Requirement("SR-MED-063")]
[Requirement("SR-MED-064")]
public sealed class ZoomFallbackTests
{
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace s_r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly Rect2D s_bounds = new(new Point2D(new Length(10), new Length(20)), new Size2D(new Length(3048000), new Length(1714500)));

    private static XElement Fallback(byte[] saved, int index = 0)
    {
        return ObjectDecks.Xml(saved, ObjectDecks.Slide1).Descendants(XName.Get("Fallback", Mc)).ElementAt(index).Elements().Single();
    }

    // The file name of the slide that each picture jumps to.
    private static string Jumps(byte[] saved, XElement fallback)
    {
        XElement relationships = ObjectDecks.Xml(saved, ObjectDecks.Slide1Relationships);
        return string.Join(' ', fallback.DescendantsAndSelf(s_p + "pic").Select(picture =>
        {
            XElement click = picture.Descendants(s_a + "hlinkClick").Single();
            Assert.AreEqual("ppaction://hlinksldjump", click.Attribute("action")!.Value);
            string target = relationships.Elements().Single(element => element.Attribute("Id")!.Value == click.Attribute(s_r + "id")!.Value).Attribute("Target")!.Value;
            return target[(target.LastIndexOf('/') + 1)..];
        }));
    }

    [TestMethod]
    public void SummaryZoom_HasAGroupWithAPictureThatJumpsForEachSection()
    {
        Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        SummaryZoomFrame zoom = shapes.AddSummaryZoom([.. presentation.Sections], s_bounds);
        zoom.AltText = "All parts";
        zoom.Items[0].Title = "Start";
        zoom.Items[0].Description = "The start";
        zoom.Items[1].Bounds = new Rect2D(new Point2D(new Length(5), new Length(6)), new Size2D(new Length(7), new Length(8)));
        zoom.Items[1].Image = new PictureFill(new Blip(presentation.Images.Add(ObjectDecks.Png).Reference), null, new StretchMode(null));
        _ = shapes.AddSummaryZoom([presentation.Sections[1]], s_bounds);

        byte[] saved = ObjectDecks.Save(presentation);

        XElement group = Fallback(saved);
        Assert.AreEqual(s_p + "grpSp", group.Name);
        Assert.AreEqual("slide1.xml slide2.xml", Jumps(saved, group));
        Assert.AreEqual("slide2.xml", Jumps(saved, Fallback(saved, 1)));
        XElement own = group.Element(s_p + "nvGrpSpPr")!.Element(s_p + "cNvPr")!;
        Assert.AreEqual((zoom.Id.ToString(CultureInfo.InvariantCulture), zoom.Name, "All parts"), (own.Attribute("id")!.Value, own.Attribute("name")!.Value, own.Attribute("descr")!.Value));
        Assert.AreEqual("10 20 3048000 1714500 0 0 3048000 1714500", string.Join(' ', group.Element(s_p + "grpSpPr")!.Descendants().Attributes().Select(static attribute => attribute.Value)));
        XElement[] pictures = [.. group.Elements(s_p + "pic")];
        Assert.AreEqual(("Start", "The start"), (pictures[0].Descendants(s_p + "cNvPr").Single().Attribute("name")!.Value, pictures[0].Descendants(s_p + "cNvPr").Single().Attribute("descr")!.Value));
        Assert.AreEqual(presentation.Sections[1].Name, pictures[1].Descendants(s_p + "cNvPr").Single().Attribute("name")!.Value);
        Assert.AreEqual("5 6 7 8", string.Join(' ', pictures[1].Descendants(s_a + "xfrm").Single().Descendants().Attributes().Select(static attribute => attribute.Value)));
        Assert.IsNotNull(pictures[1].Descendants(s_a + "blip").Single().Attribute(s_r + "embed"));
        string[] ids = [.. ObjectDecks.Xml(saved, ObjectDecks.Slide1).Descendants(XName.Get("Fallback", Mc)).Descendants(s_p + "cNvPr").Select(static element => element.Attribute("id")!.Value)];
        Assert.HasCount(5, ids.Distinct());
    }

    [TestMethod]
    public void EditedZoom_GetsAFallbackThatJumpsToTheNewTarget()
    {
        Presentation created = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        ShapeCollection shapes = created.Slides[0].Shapes.Shapes;
        shapes.AddSlideZoom(created.Slides[1], s_bounds).Name = "Slide";
        shapes.AddSectionZoom(created.Sections[1], s_bounds).Name = "Section";
        shapes.AddSummaryZoom([created.Sections[1]], s_bounds).Name = "Summary";
        var sink = new CollectingDiagnosticsSink();
        Presentation presentation = ObjectDecks.Load(ObjectDecks.Save(created));
        ShapeCollection read = presentation.Slides[0].Shapes.Shapes;
        read.OfType<SlideZoomFrame>().Single().Target = presentation.Slides[2];
        read.OfType<SectionZoomFrame>().Single().Target = presentation.Sections[0];
        read.OfType<SummaryZoomFrame>().Single().Items[0].Target = presentation.Sections[0];

        byte[] saved = ObjectDecks.Save(presentation);

        Assert.AreEqual("slide3.xml slide1.xml slide1.xml", string.Join(' ', Jumps(saved, Fallback(saved)), Jumps(saved, Fallback(saved, 1)), Jumps(saved, Fallback(saved, 2))));
        Assert.AreEqual("Slide Section Summary", string.Join(' ', Enumerable.Range(0, 3).Select(index => Fallback(saved, index).Descendants(s_p + "cNvPr").First().Attribute("name")!.Value)));
        _ = ObjectDecks.Load(saved, sink);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void ZoomOfARemovedSlide_KeepsItsPictureWithoutAJump()
    {
        Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        SlideZoomFrame zoom = presentation.Slides[0].Shapes.Shapes.AddSlideZoom(presentation.Slides[2], s_bounds);
        zoom.Image = new PictureFill(new Blip(presentation.Images.Add(ObjectDecks.Png).Reference), null, new StretchMode(null));
        presentation.Slides.RemoveAt(2);

        XElement picture = Fallback(ObjectDecks.Save(presentation));

        Assert.IsEmpty(picture.Descendants(s_a + "hlinkClick"));
        Assert.IsNotNull(picture.Descendants(s_a + "blip").Single().Attribute(s_r + "embed"));
    }
}
