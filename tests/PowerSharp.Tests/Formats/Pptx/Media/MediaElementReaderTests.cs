// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Formats.Pptx.Media;

/// <summary>The legacy media elements (T15.02.01, SR-MED-001 to SR-MED-005).</summary>
[TestClass]
public sealed class MediaElementReaderTests
{
    [TestMethod]
    [DataRow("videoFile", MediaDecks.Video, "video/mp4", "film9.mp4", MediaKind.Video)]
    [DataRow("quickTimeFile", MediaDecks.Video, "video/quicktime", "film9.mov", MediaKind.Video)]
    [DataRow("audioFile", MediaDecks.Audio, "audio/mpeg", "film9.mp3", MediaKind.Audio)]
    public void AnInternalRelationship_IsEmbeddedMedia(string element, string type, string contentType, string file, MediaKind kind)
    {
        byte[] deck = MediaDecks.Deck($"<a:{element} r:link=\"rIdV\"/>", ObjectDecks.Relationship("rIdV", type, "../media/" + file), ("ppt/media/" + file, contentType, MediaDecks.Film));

        MediaFrame frame = MediaDecks.Read(deck, out string[] codes);

        Assert.IsEmpty(codes);
        Assert.AreEqual(kind, frame.MediaKind);
        MediaAsset asset = Assert.IsInstanceOfType<EmbeddedMedia>(frame.Source).Asset;
        Assert.AreEqual(contentType, asset.ContentType);
        CollectionAssert.AreEqual(MediaDecks.Film, MediaDecks.Bytes(frame));
    }

    [TestMethod]
    [DataRow("https://example.com/a%20b.mp4")]
    [DataRow("file:///C:\\films\\one.mp4")]
    [DataRow("films/one.mp4")]
    public void AnExternalRelationship_IsALink(string target)
    {
        MediaFrame frame = MediaDecks.Read(MediaDecks.Deck("<a:videoFile r:link=\"rIdV\"/>", ObjectDecks.Relationship("rIdV", MediaDecks.Video, target, isExternal: true)), out string[] codes);

        Assert.IsEmpty(codes);
        Assert.AreEqual(target, Assert.IsInstanceOfType<LinkedMedia>(frame.Source).Target.OriginalString);
    }

    [TestMethod]
    public void AWave_HasItsName()
    {
        byte[] deck = MediaDecks.Deck("<a:wavAudioFile r:embed=\"rIdV\" name=\"chime.wav\"/>", ObjectDecks.Relationship("rIdV", MediaDecks.Audio, "../media/chime9.wav"), ("ppt/media/chime9.wav", "audio/wav", MediaDecks.Film));

        MediaFrame frame = MediaDecks.Read(deck, out string[] codes);

        Assert.IsEmpty(codes);
        Assert.AreEqual("chime.wav", Assert.IsInstanceOfType<EmbeddedWave>(frame.Source).Name);
        _ = Assert.IsInstanceOfType<AudioFrame>(frame);
    }

    [TestMethod]
    public void ACd_HasItsRange()
    {
        MediaFrame frame = MediaDecks.Read(MediaDecks.Deck("<a:audioCd><a:st track=\"2\" time=\"5\"/><a:end track=\"3\" time=\"70\"/></a:audioCd>", string.Empty), out string[] codes);

        Assert.IsEmpty(codes);
        Assert.AreEqual(new AudioCdRange(2, TimeSpan.FromSeconds(5), 3, TimeSpan.FromSeconds(70)), Assert.IsInstanceOfType<CdAudio>(frame.Source).Range);
    }

    [TestMethod]
    public void TheRestOfThePicture_IsReadAsForAnyPicture()
    {
        using Presentation presentation = ObjectDecks.Load(MediaDecks.Embedded());
        MediaFrame frame = MediaDecks.Frame(presentation);

        Assert.AreEqual((77u, "Film", "A film"), (frame.Id, frame.Name, frame.AltText));
        Assert.AreEqual(new Point2D(new(100), new(200)), frame.Transform!.Offset);
        Assert.AreEqual(new Size2D(new(3000), new(4000)), frame.Transform.Extent);
        Assert.AreEqual(Hyperlink.StartStopMedia, frame.ClickAction);
        Assert.IsTrue(frame.Locks.NoChangeAspect);
        Assert.IsNotNull(((PictureFill)frame.Fill!).Blip.Image);
    }

    [TestMethod]
    public void AFrameThatNobodyChanged_IsWrittenAsItWasRead()
    {
        byte[] deck = MediaDecks.Embedded("<p14:trim st=\"1000.50\"/><p14:extLst><p14:ext uri=\"{0}\"/></p14:extLst>");
        using Presentation presentation = ObjectDecks.Load(deck);
        _ = MediaDecks.Frame(presentation).Source;

        byte[] saved = ObjectDecks.Save(presentation);

        var picture = System.Xml.Linq.XName.Get("pic", "http://schemas.openxmlformats.org/presentationml/2006/main");
        Assert.AreEqual(ObjectDecks.Canonical(deck, ObjectDecks.Slide1, picture), ObjectDecks.Canonical(saved, ObjectDecks.Slide1, picture));
        CollectionAssert.AreEqual(MediaDecks.Film, ObjectDecks.Part(saved, "ppt/media/film9.mp4"));
    }
}
