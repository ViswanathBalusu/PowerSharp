// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Formats.Pptx.Media;

/// <summary>Media whose part or relationship is missing (T15.02.05, FR-MED-032).</summary>
[TestClass]
public sealed class MissingMediaTests
{
    [TestMethod]
    [DataRow("", "rIdV", DisplayName = "no relationship")]
    [DataRow("../media/gone.mp4", "../media/gone.mp4", DisplayName = "no part")]
    public void TheFrame_KeepsItsPicture_AndIsReported(string target, string text)
    {
        byte[] deck = MediaDecks.Deck("<a:videoFile r:link=\"rIdV\"/>", target.Length == 0 ? string.Empty : ObjectDecks.Relationship("rIdV", MediaDecks.Video, target));

        MediaFrame frame = MediaDecks.Read(deck, out string[] codes);

        Assert.Contains("PS1501", codes);
        Assert.AreEqual(text, Assert.IsInstanceOfType<MissingMedia>(frame.Source).Target);
        Assert.IsNotNull(((PictureFill)frame.Fill!).Blip.Image);
        Assert.Contains("videoFile", ObjectDecks.Text(ObjectDecks.Save(frame.Presentation!), ObjectDecks.Slide1));
    }

    [TestMethod]
    public void TheOtherElement_GivesTheMedia()
    {
        byte[] deck = MediaDecks.Deck(
            "<a:videoFile r:link=\"rIdV\"/>" + MediaDecks.Office("r:embed=\"rIdGone\""),
            ObjectDecks.Relationship("rIdV", MediaDecks.Video, "../media/film9.mp4"),
            ("ppt/media/film9.mp4", "video/mp4", MediaDecks.Film));

        MediaFrame frame = MediaDecks.Read(deck, out string[] codes);

        Assert.Contains("PS1501", codes);
        _ = Assert.IsInstanceOfType<EmbeddedMedia>(frame.Source);
    }

    [TestMethod]
    public void MissingMedia_CanBeReplaced_ButNotSet()
    {
        MediaFrame frame = MediaDecks.Read(MediaDecks.Deck("<a:videoFile r:link=\"rIdV\"/>", string.Empty), out _);
        Presentation presentation = frame.Presentation!;

        _ = Assert.Throws<ArgumentException>(() => frame.Source = new MissingMedia("other"));
        frame.Source = new EmbeddedMedia(presentation.Media.Add(MediaDecks.Film, "video/mp4"));

        MediaFrame again = MediaDecks.Read(ObjectDecks.Save(presentation), out string[] codes);
        Assert.IsEmpty(codes);
        CollectionAssert.AreEqual(MediaDecks.Film, MediaDecks.Bytes(again));
    }
}
