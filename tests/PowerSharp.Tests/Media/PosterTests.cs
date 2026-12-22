// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Media;

/// <summary>Posters and icons (T15.06.04, FR-MED-082, FR-MED-083).</summary>
[TestClass]
public sealed class PosterTests
{
    [TestMethod]
    public void AFrameWithoutAPoster_RendersThePlaceholder_UntilItGetsOne()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(4), Length.FromInches(2));
        VideoFrame video = presentation.Slides[0].Shapes.Shapes.AddVideo(new byte[] { 1 }, bounds, "video/mp4");
        AudioFrame sound = presentation.Slides[0].Shapes.Shapes.AddAudio(new byte[] { 2 }, bounds, "audio/mpeg");
        Assert.IsTrue(video.RendersPlaceholder);
        Assert.IsTrue(sound.RendersPlaceholder);

        ImageReference poster = presentation.Images.Add(ObjectDecks.Png).Reference;
        video.SetPoster(poster);

        Assert.IsFalse(video.RendersPlaceholder);
        Assert.AreEqual(poster.Id, video.Image!.Value.Id);
        using Presentation again = ObjectDecks.Load(ObjectDecks.Save(presentation));
        Assert.IsFalse(again.Slides[0].Shapes.Shapes.OfType<VideoFrame>().Single().RendersPlaceholder);
        Assert.IsTrue(again.Slides[0].Shapes.Shapes.OfType<AudioFrame>().Single().RendersPlaceholder);
    }

    [TestMethod]
    public void AnImageOfNoPresentation_IsRefused()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(4), Length.FromInches(2));
        VideoFrame video = presentation.Slides[0].Shapes.Shapes.AddVideo(new byte[] { 1 }, bounds, "video/mp4");

        _ = Assert.ThrowsExactly<ArgumentException>(() => video.SetPoster(default));
    }
}
