// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Resources;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Media;

/// <summary>New audio and video frames (T15.02.04, FR-MED-031, IR-MED-003).</summary>
[TestClass]
public sealed class AddMediaTests
{
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace s_p14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private static readonly XNamespace s_r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly Rect2D s_bounds = new(Length.FromInches(1), Length.FromInches(1), Length.FromInches(4), Length.FromInches(2));

    [TestMethod]
    public void AVideo_HasTheMarkupOfPowerPoint()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        VideoFrame frame = presentation.Slides[0].Shapes.Shapes.AddVideo(new MemoryStream([1, 2, 3]), s_bounds, "video/mp4");

        XElement picture = Picture(ObjectDecks.Save(presentation));

        Assert.AreEqual(new Size2D(s_bounds.Width, s_bounds.Height), frame.Transform!.Extent);
        XElement click = picture.Descendants(s_a + "hlinkClick").Single();
        Assert.AreEqual("ppaction://media", click.Attribute("action")!.Value);
        Assert.AreEqual(string.Empty, click.Attribute(s_r + "id")!.Value);
        Assert.AreEqual("1", picture.Descendants(s_a + "picLocks").Single().Attribute("noChangeAspect")!.Value);
        Assert.IsNotNull(picture.Descendants(s_a + "videoFile").Single().Attribute(s_r + "link"));
        Assert.IsNotNull(picture.Descendants(s_p14 + "media").Single().Attribute(s_r + "embed"));
        Assert.AreEqual("{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}", picture.Descendants(s_p + "ext").Single().Attribute("uri")!.Value);
        Assert.IsNotNull(picture.Descendants(s_a + "blip").Single().Attribute(s_r + "embed"));
        Assert.IsNotNull(picture.Descendants(s_a + "stretch").Single().Element(s_a + "fillRect"));
        Assert.AreEqual("rect", picture.Descendants(s_a + "prstGeom").Single().Attribute("prst")!.Value);
    }

    [TestMethod]
    public void ASound_IsAnAudioFile()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        AudioFrame frame = presentation.Slides[0].Shapes.Shapes.AddAudio(new byte[] { 1, 2, 3 }, s_bounds, "audio/mpeg");

        XElement picture = Picture(ObjectDecks.Save(presentation));

        Assert.IsInstanceOfType<EmbeddedMedia>(frame.Source);
        Assert.HasCount(1, picture.Descendants(s_a + "audioFile"));
        Assert.HasCount(1, picture.Descendants(s_p14 + "media"));
    }

    [TestMethod]
    public void AGivenPoster_IsUsed_AndNoOtherImageIsAdded()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        ImageReference poster = presentation.Images.Add(ObjectDecks.Png).Reference;
        int images = presentation.Images.Count;

        VideoFrame frame = presentation.Slides[0].Shapes.Shapes.AddVideo(new LinkedMedia(new Uri("https://example.com/film.mp4")), s_bounds, poster);

        Assert.AreEqual(poster, ((PictureFill)frame.Fill!).Blip.Image);
        Assert.AreEqual(images, presentation.Images.Count);
        Assert.IsEmpty(presentation.Media);
    }

    [TestMethod]
    public void ALink_IsListedOnce_BeforeAndAfterASave()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        _ = presentation.Slides[0].Shapes.Shapes.AddVideo(new LinkedMedia(new Uri("https://example.com/film.mp4")), s_bounds);
        using Presentation again = ObjectDecks.Load(ObjectDecks.Save(presentation));

        Assert.HasCount(1, presentation.GetExternalResources().Where(static item => item.Kind == ResourceKind.Video));
        Assert.HasCount(1, again.GetExternalResources().Where(static item => item.Kind == ResourceKind.Video));
        Assert.AreEqual("https://example.com/film.mp4", again.GetExternalResources().First(static item => item.Kind == ResourceKind.Video).Target);
    }

    [TestMethod]
    public void DataOfTheOtherKind_AndForeignMedia_AreRefused_AndNothingIsAdded()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        using var other = Presentation.Create();
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        int count = shapes.Count;
        MediaAsset foreign = other.Media.Add(new byte[] { 1 }, "video/mp4");

        _ = Assert.Throws<ArgumentException>(() => shapes.AddVideo(new byte[] { 1 }, s_bounds, "audio/mpeg"));
        _ = Assert.Throws<ArgumentException>(() => shapes.AddAudio(new byte[] { 1 }, s_bounds, "video/mp4"));
        _ = Assert.Throws<ArgumentException>(() => shapes.AddVideo(new EmbeddedMedia(foreign), s_bounds));
        _ = Assert.Throws<ArgumentException>(() => shapes.AddVideo(new byte[] { 1 }, s_bounds, "video/mp4", default(ImageReference)));
        _ = Assert.Throws<ArgumentNullException>(() => shapes.AddVideo((Stream)null!, s_bounds));
        Assert.AreEqual(count, shapes.Count);
        Assert.IsEmpty(presentation.Media);
    }

    private static XElement Picture(byte[] package)
    {
        return ObjectDecks.Xml(package, ObjectDecks.Slide1).Descendants(s_p + "pic").Single();
    }
}
