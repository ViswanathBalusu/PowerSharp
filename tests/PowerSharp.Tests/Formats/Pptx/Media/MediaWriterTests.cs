// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Media;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Formats.Pptx.Media;

/// <summary>The media elements that are written (T15.02.03, SR-MED-010 to SR-MED-012, FR-MED-006, FR-MED-028).</summary>
[TestClass]
public sealed class MediaWriterTests
{
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace s_p14 = MediaDecks.P14;
    private static readonly XNamespace s_r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly Rect2D s_bounds = new(new(0), new(0), new(1000), new(1000));

    [TestMethod]
    public void FramesOfOneAsset_ShareOnePart_WithBothRelationships()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        VideoFrame first = presentation.Slides[0].Shapes.Shapes.AddVideo(MediaDecks.Film, s_bounds, "video/mp4");
        _ = presentation.Slides[0].Shapes.Shapes.AddVideo(first.Source, s_bounds);
        _ = presentation.Slides[1].Shapes.Shapes.AddVideo(first.Source, s_bounds);

        byte[] saved = ObjectDecks.Save(presentation);

        Assert.AreEqual("ppt/media/media1.mp4", ObjectDecks.PartNames(saved).Single(static name => name.EndsWith(".mp4", StringComparison.Ordinal)));
        CollectionAssert.AreEqual(MediaDecks.Film, ObjectDecks.Part(saved, "ppt/media/media1.mp4"));
        Assert.Contains("video/mp4", ObjectDecks.Text(saved, "[Content_Types].xml"));
        foreach (XElement picture in ObjectDecks.Xml(saved, ObjectDecks.Slide1).Descendants(s_p + "pic"))
        {
            Assert.AreEqual((MediaDecks.Video, "../media/media1.mp4", null), Target(saved, picture.Descendants(s_a + "videoFile").Single().Attribute(s_r + "link")!.Value));
            Assert.AreEqual((MediaDecks.Media, "../media/media1.mp4", null), Target(saved, picture.Descendants(s_p14 + "media").Single().Attribute(s_r + "embed")!.Value));
        }
    }

    [TestMethod]
    public void NewTimes_AreWrittenInTheOrderOfTheSchema()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        VideoFrame frame = presentation.Slides[0].Shapes.Shapes.AddVideo(MediaDecks.Film, s_bounds, "video/mp4");
        _ = frame.AddBookmark("Bm A", TimeSpan.FromMilliseconds(1500));
        frame.Fade = new MediaFade(TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(500));
        frame.Trim = new MediaTrim(TimeSpan.FromSeconds(1), TimeSpan.FromTicks(10_139_455));

        // The children that PowerPoint 16.0 build 20625 wrote for these settings.
        Assert.AreEqual(
            "<trim st=1000 end=1013.9455></><fade in=250 out=500></><bmkLst><bmk name=Bm A time=1500></></>",
            Describe(ObjectDecks.Save(presentation)));
    }

    [TestMethod]
    public void AChangedTime_LeavesTheRestOfTheElement()
    {
        using Presentation presentation = ObjectDecks.Load(MediaDecks.Embedded(
            "<p14:trim st=\"1000.50\" end=\"20\"/><p14:bmkLst><p14:bmk name=\"A\" time=\"1500.0\"/><p14:bmk name=\"B\" time=\"9\"/></p14:bmkLst><p14:extLst><p14:ext uri=\"{X}\"/></p14:extLst>"));
        MediaFrame frame = MediaDecks.Frame(presentation);
        frame.Trim = frame.Trim with { End = TimeSpan.Zero };
        frame.Fade = new MediaFade(TimeSpan.Zero, TimeSpan.FromSeconds(2));
        frame.RemoveBookmark(frame.Bookmarks[0]);

        byte[] saved = ObjectDecks.Save(presentation);

        Assert.AreEqual("<trim st=1000.50></><fade out=2000></><bmkLst><bmk name=A time=1500.0></></><extLst><ext uri={X}></></>", Describe(saved));
        CollectionAssert.AreEqual(MediaDecks.Film, ObjectDecks.Part(saved, "ppt/media/film9.mp4"));
        MediaFrame again = MediaDecks.Read(saved, out string[] codes);
        Assert.IsEmpty(codes);
        Assert.AreEqual((frame.Trim, frame.Fade), (again.Trim, again.Fade));
    }

    [TestMethod]
    public void AReplacement_KeepsTheCaptions_AndTheOldPartGoes()
    {
        using Presentation presentation = ObjectDecks.Load(MediaDecks.Embedded("<p14:extLst><p14:ext uri=\"{X}\"/></p14:extLst>"));
        MediaFrame frame = MediaDecks.Frame(presentation);

        frame.Source = new EmbeddedMedia(presentation.Media.Add(new byte[] { 9, 9 }, "video/mp4"));
        byte[] saved = ObjectDecks.Save(presentation);

        Assert.AreEqual("<extLst><ext uri={X}></></>", Describe(saved));
        CollectionAssert.AreEqual(new byte[] { 9, 9 }, MediaDecks.Bytes(MediaDecks.Read(saved, out string[] codes)));
        Assert.IsEmpty(codes);
        Assert.DoesNotContain("ppt/media/film9.mp4", ObjectDecks.PartNames(saved));
    }

    [TestMethod]
    public void ALink_IsExternalInBothElements()
    {
        const string Address = "https://example.com/a%20b.mp4";
        using Presentation presentation = ObjectDecks.Load(MediaDecks.Embedded());
        MediaDecks.Frame(presentation).Source = new LinkedMedia(new Uri(Address));

        byte[] saved = ObjectDecks.Save(presentation);

        XElement picture = ObjectDecks.Xml(saved, ObjectDecks.Slide1).Descendants(s_p + "pic").Single();
        XElement media = picture.Descendants(s_p14 + "media").Single();
        Assert.IsNull(media.Attribute(s_r + "embed"));
        Assert.AreEqual((MediaDecks.Media, Address, "External"), Target(saved, media.Attribute(s_r + "link")!.Value));
        Assert.AreEqual((MediaDecks.Video, Address, "External"), Target(saved, picture.Descendants(s_a + "videoFile").Single().Attribute(s_r + "link")!.Value));
    }

    [TestMethod]
    public void AWaveAndACd_HaveTheirElements()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        var range = new AudioCdRange(1, TimeSpan.Zero, 2, TimeSpan.FromSeconds(30));
        _ = shapes.AddAudio(new EmbeddedWave(presentation.Media.Add(MediaDecks.Film, "audio/wav"), "chime"), s_bounds);
        _ = shapes.AddAudio(new CdAudio(range), s_bounds);

        byte[] saved = ObjectDecks.Save(presentation);

        XElement slide = ObjectDecks.Xml(saved, ObjectDecks.Slide1);
        Assert.IsEmpty(slide.Descendants(s_p14 + "media"));
        XElement wave = slide.Descendants(s_a + "wavAudioFile").Single();
        Assert.AreEqual("chime", wave.Attribute("name")!.Value);
        Assert.AreEqual(MediaDecks.Audio, Target(saved, wave.Attribute(s_r + "embed")!.Value).Type);
        Assert.AreEqual("30", slide.Descendants(s_a + "end").Single().Attribute("time")!.Value);
        using Presentation again = ObjectDecks.Load(saved);
        Assert.AreEqual(range, again.Slides[0].Shapes.Shapes.OfType<AudioFrame>().Select(static frame => frame.Source).OfType<CdAudio>().Single().Range);
    }

    // PowerPoint 16.0 build 20625 does not open a file in which a part is named by p14:media and is the sound of a:wavAudioFile or of a hyperlink.
    [TestMethod]
    public void ASoundAndMedia_WithTheSameBytes_HaveOnePartEach()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        MediaAsset asset = presentation.Media.Add(MediaDecks.Film, "audio/wav");
        _ = shapes.AddAudio(new EmbeddedMedia(asset), s_bounds);
        _ = shapes.AddAudio(new EmbeddedWave(asset, "chime"), s_bounds);
        AudioFrame clicked = shapes.AddAudio(new EmbeddedWave(asset, "chime"), s_bounds);
        clicked.ClickAction = Hyperlink.NextSlide with { Sound = HyperlinkSound.FromWav("chime", MediaDecks.Film) };

        byte[] first = ObjectDecks.Save(presentation);
        using Presentation again = ObjectDecks.Load(first);
        ShapeCollection read = again.Slides[0].Shapes.Shapes;
        MediaAsset sound = ((EmbeddedWave)read.OfType<AudioFrame>().First(static frame => frame.Source is EmbeddedWave).Source).Asset;
        _ = read.AddAudio(new EmbeddedMedia(sound), s_bounds);
        byte[] second = ObjectDecks.Save(again);

        foreach (byte[] saved in new[] { first, second })
        {
            ILookup<string, string> targets = ObjectDecks.Xml(saved, ObjectDecks.Slide1Relationships).Elements().ToLookup(static item => item.Attribute("Id")!.Value, static item => item.Attribute("Target")!.Value);
            XElement slide = ObjectDecks.Xml(saved, ObjectDecks.Slide1);
            string[] media = [.. slide.Descendants(s_p14 + "media").Select(item => targets[item.Attribute(s_r + "embed")!.Value].Single()).Distinct()];
            string[] sounds = [.. slide.Descendants().Where(static item => item.Name.LocalName is "wavAudioFile" or "snd").Select(item => targets[item.Attribute(s_r + "embed")!.Value].Single()).Distinct()];
            Assert.HasCount(1, media);
            Assert.HasCount(1, sounds);
            Assert.AreNotEqual(media[0], sounds[0]);
        }
    }

    [TestMethod]
    public void AWaveWithTimes_IsAnAudioFile_AndTheLostNameIsReported()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        AudioFrame frame = presentation.Slides[0].Shapes.Shapes.AddAudio(new EmbeddedWave(presentation.Media.Add(MediaDecks.Film, "audio/wav"), "chime"), s_bounds);
        using Presentation again = ObjectDecks.Load(ObjectDecks.Save(presentation));
        MediaDecks.Frame(again).Trim = new MediaTrim(TimeSpan.FromSeconds(1), TimeSpan.Zero);
        var sink = new CollectingDiagnosticsSink();
        using var output = new MemoryStream();

        again.Save(output, DocumentFormat.Pptx, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });

        XElement slide = ObjectDecks.Xml(output.ToArray(), ObjectDecks.Slide1);
        Assert.IsEmpty(slide.Descendants(s_a + "wavAudioFile"));
        Assert.HasCount(1, slide.Descendants(s_a + "audioFile"));
        Assert.AreEqual("<trim st=1000></>", Describe(output.ToArray()));
        Assert.Contains("PS0102", sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()));
        StringAssert.EndsWith(sink.Diagnostics.Single(static diagnostic => diagnostic.Code.Value == "PS0102").Message, ": MediaProperties EmbeddedWave.");
        Assert.AreEqual("chime", ((EmbeddedWave)frame.Source).Name);
    }

    [TestMethod]
    public void ACloneOnAnotherSlide_AndASecondSave_PlayTheSameMedia()
    {
        using Presentation presentation = ObjectDecks.Load(MediaDecks.Embedded("<p14:trim st=\"10\"/>"));
        MediaFrame clone = presentation.Slides[1].Shapes.Shapes.InsertClone(0, MediaDecks.Frame(presentation));
        clone.Trim = new MediaTrim(TimeSpan.FromMilliseconds(20), TimeSpan.Zero);

        _ = ObjectDecks.Save(presentation);
        using Presentation again = ObjectDecks.Load(ObjectDecks.Save(presentation));

        MediaFrame read = again.Slides[1].Shapes.Shapes.OfType<MediaFrame>().Single();
        Assert.AreEqual(TimeSpan.FromMilliseconds(20), read.Trim.Start);
        CollectionAssert.AreEqual(MediaDecks.Film, MediaDecks.Bytes(read));
        Assert.AreEqual(TimeSpan.FromMilliseconds(10), MediaDecks.Frame(again).Trim.Start);
    }

    [TestMethod]
    public void AFrameOfAnotherPresentation_BringsItsMedia()
    {
        using Presentation source = ObjectDecks.Load(MediaDecks.Embedded("<p14:trim st=\"10\"/>"));
        using Presentation target = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));

        _ = target.Slides[0].Shapes.Shapes.InsertClone(0, MediaDecks.Frame(source));

        MediaFrame read = MediaDecks.Read(ObjectDecks.Save(target), out string[] codes);
        Assert.IsEmpty(codes);
        CollectionAssert.AreEqual(MediaDecks.Film, MediaDecks.Bytes(read));
        Assert.AreEqual(TimeSpan.FromMilliseconds(10), read.Trim.Start);
    }

    [TestMethod]
    public void TheMarkupOfPowerPoint_HasTheSameElements()
    {
        byte[] theirs = ObjectDecks.Fixture("powerpoint-media-embedded");
        using Presentation reference = ObjectDecks.Load(theirs);
        MediaFrame read = reference.Slides[0].Shapes.Shapes.OfType<VideoFrame>().First();
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        VideoFrame frame = presentation.Slides[0].Shapes.Shapes.AddVideo(MediaDecks.Bytes(read), s_bounds, "video/mp4");
        frame.Trim = read.Trim;
        frame.Fade = read.Fade;
        foreach (MediaBookmark bookmark in read.Bookmarks)
        {
            _ = frame.AddBookmark(bookmark.Name, bookmark.Time);
        }

        byte[] ours = ObjectDecks.Save(presentation);

        Assert.AreEqual(Describe(theirs), Describe(ours));
        Assert.AreEqual(Shape(theirs), Shape(ours));
    }

    // The elements of p:nvPicPr in order, without the values.
    private static string Shape(byte[] package)
    {
        XElement picture = ObjectDecks.Xml(package, ObjectDecks.Slide1).Descendants(s_p + "pic").First(static element => element.Descendants(s_a + "videoFile").Any());
        return string.Join(' ', picture.Element(s_p + "nvPicPr")!.Element(s_p + "nvPr")!.Descendants().Select(static element => element.Name.LocalName));
    }

    private static (string Type, string Target, string? Mode) Target(byte[] package, string id)
    {
        XElement relationship = ObjectDecks.Xml(package, ObjectDecks.Slide1Relationships).Elements().Single(element => element.Attribute("Id")!.Value == id);
        return (relationship.Attribute("Type")!.Value, relationship.Attribute("Target")!.Value, relationship.Attribute("TargetMode")?.Value);
    }

    private static string Describe(byte[] package)
    {
        return string.Concat(ObjectDecks.Xml(package, ObjectDecks.Slide1).Descendants(s_p14 + "media").First().Elements().Select(Describe));
    }

    private static string Describe(XElement element)
    {
        return $"<{element.Name.LocalName}{string.Concat(element.Attributes().Where(static item => !item.IsNamespaceDeclaration).Select(static item => $" {item.Name.LocalName}={item.Value}"))}>{string.Concat(element.Elements().Select(Describe))}</>";
    }
}
