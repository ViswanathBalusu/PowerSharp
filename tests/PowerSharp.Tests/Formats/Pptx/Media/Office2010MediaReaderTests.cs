// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Formats.Pptx.Media;

/// <summary><c>p14:media</c> (T15.02.02, SR-MED-006 to SR-MED-009).</summary>
[TestClass]
public sealed class Office2010MediaReaderTests
{
    [TestMethod]
    public void TrimFadeAndBookmarks_AreRead()
    {
        MediaFrame frame = MediaDecks.Read(
            MediaDecks.Embedded("<p14:trim st=\"1000\" end=\"1013.9455\"/><p14:fade in=\"250\" out=\"500\"/><p14:bmkLst><p14:bmk name=\"B\" time=\"2500.5\"/><p14:bmk name=\"A\" time=\"1500\"/></p14:bmkLst>"),
            out string[] codes);

        Assert.IsEmpty(codes);
        Assert.AreEqual(new MediaTrim(TimeSpan.FromTicks(10_000_000), TimeSpan.FromTicks(10_139_455)), frame.Trim);
        Assert.AreEqual(new MediaFade(TimeSpan.FromTicks(2_500_000), TimeSpan.FromTicks(5_000_000)), frame.Fade);
        CollectionAssert.AreEqual(new[] { new MediaBookmark("A", TimeSpan.FromTicks(15_000_000)), new MediaBookmark("B", TimeSpan.FromTicks(25_005_000)) }, frame.Bookmarks.ToArray());
    }

    [TestMethod]
    public void ThePlaceholderOfPowerPoint_IsNoDisagreement()
    {
        byte[] deck = MediaDecks.Deck(
            "<a:videoFile r:link=\"rIdV\"/>" + MediaDecks.Office("r:embed=\"rIdM\""),
            ObjectDecks.Relationship("rIdV", MediaDecks.Video, "NULL", isExternal: true) + ObjectDecks.Relationship("rIdM", MediaDecks.Media, "../media/film9.mp4"),
            ("ppt/media/film9.mp4", "video/mp4", MediaDecks.Film));

        MediaFrame frame = MediaDecks.Read(deck, out string[] codes);

        Assert.IsEmpty(codes);
        _ = Assert.IsInstanceOfType<EmbeddedMedia>(frame.Source);
    }

    [TestMethod]
    public void ADisagreement_GivesTheNewerElement_AndIsReported()
    {
        byte[] deck = MediaDecks.Deck(
            "<a:videoFile r:link=\"rIdV\"/>" + MediaDecks.Office("r:embed=\"rIdM\""),
            ObjectDecks.Relationship("rIdV", MediaDecks.Video, "https://example.com/other.mp4", isExternal: true) + ObjectDecks.Relationship("rIdM", MediaDecks.Media, "../media/film9.mp4"),
            ("ppt/media/film9.mp4", "video/mp4", MediaDecks.Film));

        MediaFrame frame = MediaDecks.Read(deck, out string[] codes);

        Assert.AreEqual("PS1502", codes.Single());
        _ = Assert.IsInstanceOfType<EmbeddedMedia>(frame.Source);
    }

    [TestMethod]
    [DataRow("https://example.com/a.mp3", MediaKind.Audio)]
    [DataRow("https://example.com/a.mp4", MediaKind.Video)]
    public void TheElementAlone_IsMedia_AndALinkIsALink(string target, MediaKind kind)
    {
        MediaFrame frame = MediaDecks.Read(MediaDecks.Deck(MediaDecks.Office("r:link=\"rIdM\""), ObjectDecks.Relationship("rIdM", MediaDecks.Media, target, isExternal: true)), out string[] codes);

        Assert.IsEmpty(codes);
        Assert.AreEqual(kind, frame.MediaKind);
        Assert.AreEqual(target, ((LinkedMedia)frame.Source).Target.OriginalString);
    }

    [TestMethod]
    public void TimesThatAreNone_AreLeftOut_Reported_AndKept()
    {
        byte[] deck = MediaDecks.Embedded("<p14:trim st=\"-5\" end=\"x\"/><p14:bmkLst><p14:bmk name=\"A\" time=\"1e300\"/><p14:bmk name=\"B\" time=\"7\"/></p14:bmkLst>");

        MediaFrame frame = MediaDecks.Read(deck, out string[] codes);

        Assert.AreEqual(default, frame.Trim);
        Assert.AreEqual("B", frame.Bookmarks.Single().Name);
        Assert.IsNotEmpty(codes);
        frame.Fade = new MediaFade(TimeSpan.FromSeconds(1), default);
        string slide = ObjectDecks.Text(ObjectDecks.Save(frame.Presentation!), ObjectDecks.Slide1);
        Assert.Contains("time=\"1e300\"", slide);
        Assert.Contains("st=\"-5\"", slide);
    }
}
