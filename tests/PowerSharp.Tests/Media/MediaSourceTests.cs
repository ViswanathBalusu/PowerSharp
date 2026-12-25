// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Media;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-020")]
[Requirement("FR-MED-021")]
[Requirement("FR-MED-022")]
[Requirement("FR-MED-028")]
[Requirement("FR-MED-029")]
public sealed class MediaSourceTests
{
    private static readonly byte[] s_bytes = [1, 2, 3, 4];
    private static readonly AudioCdRange s_range = new(2, TimeSpan.FromSeconds(5), 3, TimeSpan.FromSeconds(70));

    [TestMethod]
    [DataRow("film.mp4")]
    [DataRow("..\\media\\My film.mp4")]
    [DataRow("file:///C:/media/a%20b.mov")]
    [DataRow("https://EXAMPLE.com/a?b=c d")]
    public void ALink_KeepsItsTargetAsWritten(string target)
    {
        using Presentation presentation = NewDeck(out ShapeCollection shapes);
        var frame = new VideoFrame(new LinkedMedia(new Uri(target, UriKind.RelativeOrAbsolute)));
        shapes.AttachLast(frame);

        Assert.AreEqual(target, ((LinkedMedia)frame.Source).Target.OriginalString);
        Assert.IsEmpty(presentation.Media);
    }

    [TestMethod]
    public void Links_AreEqualWhenTheyAreWrittenAlike()
    {
        Assert.AreEqual(new LinkedMedia(new Uri("https://example.com/a")), new LinkedMedia(new Uri("https://example.com/a")));
        Assert.AreNotEqual(new LinkedMedia(new Uri("https://example.com/a")), new LinkedMedia(new Uri("https://EXAMPLE.com/a")));
    }

    [TestMethod]
    public void Switching_BetweenEmbeddedAndLinked_ReplacesTheSourceAndIsUndone()
    {
        using Presentation presentation = NewDeck(out ShapeCollection shapes);
        MediaAsset asset = presentation.Media.Add(s_bytes, "video/mp4");
        var frame = new VideoFrame(new EmbeddedMedia(asset)) { Trim = new MediaTrim(TimeSpan.FromSeconds(1), default) };
        shapes.AttachLast(frame);
        Assert.AreEqual(0, presentation.Media.RemoveUnused(), "The frame uses the asset.");
        long version = presentation.Version;

        frame.Source = new LinkedMedia(new Uri("film.mp4", UriKind.Relative));

        Assert.AreNotEqual(version, presentation.Version);
        Assert.AreEqual(TimeSpan.FromSeconds(1), frame.Trim.Start);
        Assert.AreEqual(1, presentation.Media.RemoveUnused(), "Nothing uses the asset any more.");

        frame.Source = new EmbeddedMedia(presentation.Media.Add(s_bytes, "video/mp4"));
        Assert.AreEqual(0, presentation.Media.RemoveUnused());
    }

    [TestMethod]
    public void AVideo_IsEmbeddedOrLinked_AndASoundCanBeAnything()
    {
        using Presentation presentation = NewDeck(out _);
        MediaAsset wave = presentation.Media.Add(s_bytes, "audio/wav");
        MediaAsset film = presentation.Media.Add(new byte[] { 9 }, "video/mp4");
        var video = new VideoFrame(new EmbeddedMedia(film));
        var audio = new AudioFrame(new EmbeddedWave(wave, "ding.wav"));

        _ = Assert.ThrowsExactly<ArgumentException>(() => video.Source = new CdAudio(s_range));
        _ = Assert.ThrowsExactly<ArgumentException>(() => video.Source = new EmbeddedWave(wave, null));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new EmbeddedWave(film, null));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => video.Source = null!);
        Assert.AreSame(film, ((EmbeddedMedia)video.Source).Asset);

        Assert.AreEqual("ding.wav", ((EmbeddedWave)audio.Source).Name);
        audio.Source = new EmbeddedMedia(wave);
        audio.Source = new LinkedMedia(new Uri("a.mp3", UriKind.Relative));
        audio.Source = new CdAudio(s_range);
        Assert.AreEqual(s_range, audio.CdRange);
    }

    [TestMethod]
    public void CdRange_IsTheRangeOfTheSource()
    {
        var frame = new AudioFrame(new LinkedMedia(new Uri("a.mp3", UriKind.Relative)));
        Assert.IsNull(frame.CdRange);
        frame.CdRange = null;
        Assert.IsInstanceOfType<LinkedMedia>(frame.Source);

        frame.CdRange = s_range;

        Assert.AreEqual(new CdAudio(s_range), frame.Source);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => frame.CdRange = null);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.CdRange = s_range with { StartTrack = 256 });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.CdRange = s_range with { EndTrack = -1 });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.CdRange = s_range with { EndTime = TimeSpan.FromMilliseconds(1_500) });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.CdRange = s_range with { StartTime = TimeSpan.FromSeconds(-1) });
    }

    [TestMethod]
    public void AnAssetOfAnotherPresentation_IsRefused_AndAnImportBringsIt()
    {
        using Presentation source = NewDeck(out ShapeCollection from);
        using Presentation target = NewDeck(out ShapeCollection to);
        var frame = new AudioFrame(new EmbeddedWave(source.Media.Add(s_bytes, "audio/wav"), "ding"));
        from.AttachLast(frame);
        var own = new AudioFrame(new CdAudio(s_range));
        to.AttachLast(own);

        _ = Assert.ThrowsExactly<ArgumentException>(() => own.Source = frame.Source);

        AudioFrame clone = to.InsertClone(0, frame);
        var wave = (EmbeddedWave)clone.Source;
        Assert.AreSame(target.Media.Single(), wave.Asset);
        Assert.AreEqual("ding", wave.Name);
        Assert.AreEqual(((EmbeddedWave)frame.Source).Asset.Data, wave.Asset.Data);
    }

    [TestMethod]
    public void AClone_HasTheSameSource()
    {
        using Presentation presentation = NewDeck(out ShapeCollection shapes);
        var frame = new VideoFrame(new EmbeddedMedia(presentation.Media.Add(s_bytes, "video/mp4")));
        shapes.AttachLast(frame);

        Assert.AreEqual(frame.Source, shapes.InsertClone(0, frame).Source);
        Assert.HasCount(1, presentation.Media);
    }

    private static Presentation NewDeck(out ShapeCollection shapes)
    {
        var presentation = Presentation.Create();
        shapes = presentation.Slides.Add(presentation.Layouts[0]).Shapes.Shapes;
        return presentation;
    }
}
