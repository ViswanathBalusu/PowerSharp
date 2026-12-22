// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx.Media;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Media;

/// <summary>Posters and the replacement of media (T15.01.06, FR-MED-026, FR-MED-027).</summary>
[TestClass]
public sealed class MediaReplaceTests
{
    [TestMethod]
    public void AReplacement_KeepsTheFrameAndThePoster_AndShortensTheTimes()
    {
        VideoFrame frame = NewVideo(out Presentation presentation);
        MediaAsset film = presentation.Media.Add(new byte[] { 5, 6, 7 }, "video/mp4");
        film.Duration = TimeSpan.FromSeconds(10);
        frame.Trim = new MediaTrim(TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(9));
        frame.Fade = new MediaFade(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(12));
        _ = frame.AddBookmark("Early", TimeSpan.FromSeconds(10));
        _ = frame.AddBookmark("Late", TimeSpan.FromSeconds(10.5));
        DeclaredTransform? bounds = frame.Transform;
        Fill? poster = frame.Fill;
        (uint id, string name) = (frame.Id, frame.Name);

        frame.Source = new EmbeddedMedia(film);

        Assert.AreEqual(bounds, frame.Transform);
        Assert.AreSame(poster, frame.Fill);
        Assert.AreEqual((id, name), (frame.Id, frame.Name));
        Assert.AreEqual(new MediaTrim(TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(6)), frame.Trim);
        Assert.AreEqual(new MediaFade(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10)), frame.Fade);
        Assert.AreEqual("Early", frame.Bookmarks.Single().Name);
    }

    [TestMethod]
    public void MediaOfUnknownLength_KeepsTheTimes()
    {
        VideoFrame frame = NewVideo(out Presentation presentation);
        frame.Trim = new MediaTrim(TimeSpan.FromHours(1), TimeSpan.Zero);
        _ = frame.AddBookmark("Late", TimeSpan.FromHours(2));

        frame.Source = new EmbeddedMedia(presentation.Media.Add(new byte[] { 5, 6, 7 }, "video/mp4"));

        Assert.AreEqual(TimeSpan.FromHours(1), frame.Trim.Start);
        Assert.HasCount(1, frame.Bookmarks);
    }

    [TestMethod]
    public void AReplacement_IsOneChangeToUndo()
    {
        VideoFrame frame = NewVideo(out Presentation presentation);
        MediaSource before = frame.Source;
        frame.Trim = new MediaTrim(TimeSpan.FromSeconds(4), TimeSpan.Zero);
        MediaAsset film = presentation.Media.Add(new byte[] { 5, 6, 7 }, "video/mp4");
        film.Duration = TimeSpan.FromSeconds(1);
        int steps = presentation.History!.ChangeSets.Count;

        frame.Source = new EmbeddedMedia(film);

        Assert.AreEqual(steps + 1, presentation.History!.ChangeSets.Count);
        _ = presentation.History.Undo();
        Assert.AreEqual(before, frame.Source);
        Assert.AreEqual(TimeSpan.FromSeconds(4), frame.Trim.Start);
    }

    [TestMethod]
    public void APoster_IsChangedThroughTheFill_AndTheMediaStays()
    {
        VideoFrame frame = NewVideo(out Presentation presentation);
        MediaSource source = frame.Source;
        ImageReference poster = presentation.Images.Add(ObjectDecks.Png).Reference;

        frame.Fill = new PictureFill(new Blip { Image = poster });

        Assert.AreEqual(source, frame.Source);
        using Presentation again = ObjectDecks.Load(ObjectDecks.Save(presentation));
        var read = (VideoFrame)again.Slides[0].Shapes.Shapes.Single(shape => shape is VideoFrame);
        Assert.AreEqual(poster, ((PictureFill)read.Fill!).Blip.Image);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, MediaDecks.Bytes(read));
    }

    private static VideoFrame NewVideo(out Presentation presentation)
    {
        presentation = Presentation.Load(new MemoryStream(ObjectDecks.Plain(out _, out _)), new LoadOptions { EnableHistory = true });
        return presentation.Slides[0].Shapes.Shapes.AddVideo(new byte[] { 1, 2, 3 }, new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(4), Length.FromInches(2)), "video/mp4");
    }
}
